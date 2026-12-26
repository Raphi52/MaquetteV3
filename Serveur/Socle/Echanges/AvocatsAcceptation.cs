using System.Globalization;
using Microsoft.Data.SqlClient;
using PdfSharp.Pdf.IO;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Ged;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// CE QUI SUIT L'ACCEPTATION D'UN ENROLEMENT D'AVOCAT : l'evenement d'enrolement, son placet, la facture et l'assignation classee au dossier numerique (lot 29 du
/// plan-9ec7f16d, 25/12/2026). AcceptationEnrolement.cs cree l'affaire et appelle ce fichier ; aucun ecrivain n'est refait ici : l'evenement (EvenementsProcedureV2),
/// ses editions (EditionsEvenement), les articles, le client et la facture (FacturationV2), la GED du greffe (GedGreffe).
///
/// SOURCE (RIG v2) : PROC_CJUD.cs:644-710 (InitCJUDINFOG), :712-731 (RefreshFacturationCJUD), :1330-1441 (controles, mise en GED) ; OPE_INSTANCE.cs:510-530
/// (ChargerCodeEveProCrea) ; Rig_Etape_Facture\OPE_FACTU_GESTCOM.cs:618-790 (PositionnerCombo : l'avocat du premier demandeur) et :880-905 (le mode, d'apres le client) ;
/// DocumentOcerise.OCRDiffere (Divers\DocumentOcerise.cs:319-368) puis VIDIGED_INDEX.
/// MESURE sur les 509 enrolements acceptes depuis 2025 (RIG_DEV, 25/12/2026) :
///   - l'evenement de creation du code affaire (NGFWEB, NGRWEB, NGFRJ...), survenu le jour meme, porte l'assignation : 509 sur 509, nature ASS ; RIG v2 refuse de valider sans lui.
///     Deposant : RIG v2 propose le postulant (OPE_GESTION_DOC_GED.cs:446-477), l'agent choisit l'avocat qui a fait la demande (504 sur 509) : la V3 le propose, l'agent le change ;
///   - 88 enrolements sur 509 ont plusieurs PDF (jusqu'a 17) : RIG v2 les reunit en un seul, dans l'ordre de reception (OPE_CJUDINFOG.UltButtonVisuPiece_ButtonClick) ;
///   - l'edition de la facture va a l'AVOCAT (son nom, son numero source, son adresse), meme quand le client facture est son cabinet (OPE_FACTU_GESTCOM.cs:1477-1500) ;
///   - un placet par affaire (509) ; aucune audience ni aucun code inconnu du greffe ;
///   - le code affaire est change par l'agent dans 30 cas : la plateforme ne transmet que « fond » ou « refere », jamais l'assignation en redressement ou en liquidation ;
///   - le client facture : le compte que l'avocat a donne pour payer (199 fois sur 232 paiements par compte), sinon son avocat ;
///   - les articles : au-dela de deux parties, et pour une procedure collective, le greffe n'a pas d'article a l'evenement ; l'agent ajoute « N parties » (JGT3, JGT4,
///     JGTX, REFX) : c'est ce que la V3 propose, l'agent le change ;
///   - une « Demande de provision » demandee en meme temps dans 136 cas.
/// ECARTS NOMMES : l'assignation est rangee telle que l'avocat l'a transmise, sans la reconnaissance de texte que RIG v2 lui applique la nuit ; elle va dans la GED du greffe
/// (v2.GED_RIG, retrouvee par son GUID) et non dans VidiGED. Des PDF que la bibliotheque ne sait pas reunir sont classes un par un : aucun n'est perdu. L'assignation d'un enrolement que RIG v2 a recu avant la bascule est restee dans sa base EDI : l'agent le lit.
/// </summary>
internal static class AvocatsAcceptation
{
    /// <summary>L'assignation dans la nomenclature d'Infogreffe (VIDIGED_PARAMETRAGE.VGPRM_EXPERIAN), et le type d'instance des procedures collectives, du fond et des referes.</summary>
    private const string AssignationInfogreffe = "AS", ProcedureCollective = "08", Fond = "07", Refere = "09";

    private const string EvenementProvision = "PROVISION";

    /// <summary>VGIDX_ORIGINE des 491 assignations classees par RIG v2 depuis 2025 : les recherches de la GED s'en servent.</summary>
    internal const string Origine = "DocumentOcerise_VIDI_OCR";

    internal const string ModeSansFacture = "Ne pas facturer";

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>La piece jointe de l'avocat, telle que la V3 l'a recue.</summary>
    internal sealed record Assignation(string Nom, byte[] Contenu);

    /// <summary>AmiAsposePdf.Height rend la page par defaut d'Aspose, pas celle du document : 842 sur les 491 assignations classees par RIG v2 depuis 2025.</summary>
    private const int HauteurPdf = 842;

    /// <summary>Le deposant de la piece ; son abrege tel qu'au greffe (RIG v2 en garde les espaces de fin dans le libelle).</summary>
    internal sealed record Deposant(int Id, string Abrege);

    /// <summary>Ce qui sera ecrit apres l'affaire, controle et propose AVANT toute ecriture. <paramref name="Client"/> null : aucun avocat ni compte, le client se tire des parties.</summary>
    internal sealed record Prevu(IReadOnlyList<string> Evenements, string Porteur, string Nature, Deposant Avocat, FacturationV2.ClientChoisi? Client, string Mode,
                                 IReadOnlyList<FacturationV2.ArticleDemande> Articles, bool Provision, FacturationV2.AvocatFacture? AvocatFacture);

    internal sealed class Impossible(string motif) : Exception(motif);

    /// <summary>Les pieces de l'enrolement <paramref name="id"/> dans la base commune, dans l'ordre de reception (FluxEntrant._LoadPiecesJointesEntrants) ; vide si la V3 ne l'a pas recu.</summary>
    internal static async Task<IReadOnlyList<Assignation>> PiecesRecuesAsync(SqlConnection commune, string greffe, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT p.Nom, p.Contenu FROM edi.PieceJointeEntrant AS p WHERE p.Contenu IS NOT NULL
               AND p.IdFlux = (SELECT TOP (1) x.Id FROM edi.FluxEntrant AS x WHERE x.CodeEdi IN (@edi, @site) AND x.CodeGreffe = @g AND x.RigId = @r AND x.Etat = @integre ORDER BY x.Id DESC)
            ORDER BY p.Id
            """, commune);
        cmd.Parameters.AddWithValue("@edi", FamilleRpva.Enrolement.CodeEdi);
        cmd.Parameters.AddWithValue("@site", EnrolementsSiteWeb.CodeEdi);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.AddWithValue("@r", id);
        cmd.Parameters.AddWithValue("@integre", EtatsFluxEntrant.Integre);
        var pieces = new List<Assignation>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) pieces.Add(new Assignation(r.IsDBNull(0) ? "assignation.pdf" : r.GetString(0), (byte[])r[1]));
        return pieces;
    }

    /// <summary>AmiAsposePdf.MergeFiles : plusieurs PDF n'en font qu'un, dans leur ordre. Une piece qui n'est pas un PDF lisible : toutes restent separees, aucune ne se perd.</summary>
    internal static IReadOnlyList<Assignation> Reunir(IReadOnlyList<Assignation> pieces, ILogger journal)
    {
        if (pieces.Count < 2) return pieces;
        try { return [new Assignation(pieces[0].Nom, DematComptesAnnuels.AssemblerPdf([.. pieces.Select(p => p.Contenu)]))]; }
        // PDFsharp leve une Exception nue sur un PDF abime ou protege.
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            journal.LogWarning(e, "Pièces d'un avocat : {Nombre} fichiers non réunis, l'un est illisible ; classés séparément", pieces.Count);
            return pieces;
        }
    }

    // ================================================================================================= AVANT D'ECRIRE

    /// <summary>Prevoit l'evenement, le client, le mode et les articles, d'apres le flux et ce que l'agent a saisi ; <paramref name="parties"/> : leur qualite (D, F) et leur
    /// designation, le premier demandeur d'abord. Lecture seule.</summary>
    internal static async Task<Prevu> PrevoirAsync(GesteEnCours geste, CreationV2.CodeAffaire code, string nature, string acte, IReadOnlyList<(string Qualite, string Designation)> parties,
        IReadOnlyList<int> avocats, string? compte, string cnbf, DateTime reference, CancellationToken ct)
    {
        string Saisi(string champ) => (geste.Valeur(TraitementEnrolement.Section, champ) ?? "").Trim();
        var natureGed = await TexteAsync(geste, "SELECT TOP (1) VGPRM_CODE FROM v2.VIDIGED_PARAMETRAGE WHERE VGPRM_TYPE = 'NATURE_DOC' AND VGPRM_EXPERIAN = @c ORDER BY VGPRM_ID_VGPRM", AssignationInfogreffe, ct)
            ?? throw new Impossible("Aucune nature de document du greffe n'est réglée sur l'assignation d'Infogreffe (AS) : elle ne peut pas être classée au dossier numérique.");
        var evenements = (await TexteAsync(geste, "SELECT R_CODEAFFAIR_CODE_EVE_PRO_CREA FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = @c", code.Valeur, ct) ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        string? porteur = null;
        foreach (var e in evenements)
            if (await TexteAsync(geste, "SELECT R_CODEEVEPRO_NATURE_DOC_GED FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = @c", e, ct) == natureGed) { porteur = e; break; }
        if (porteur is null)
            throw new Impossible($"Pour classer l'assignation au dossier numérique, le code affaire {code.Valeur} doit créer un événement dont la pièce est une assignation (nature {natureGed}).");
        var avocat = Saisi(TraitementEnrolement.Deposant) is { Length: > 0 } deposant
            ? await DeposantLuAsync(geste, "MNDTR_ACTIF = 1 AND MNDTR_ABREGE = @v", deposant, ct) ?? throw new Impossible($"« {deposant} » n'est pas l'abrégé d'un mandataire actif du greffe : l'assignation n'a pas de déposant.")
            : await DeposantLuAsync(geste, "MNDTR_ABREGE IS NOT NULL AND MNDTR_ACTIF = 1 AND MNDTR_NUMERO_CNBF = @v", cnbf, ct)
              ?? (avocats.Count == 0 ? null : await DeposantLuAsync(geste, "MNDTR_ID_MNDTR = @v", avocats[0], ct))
              ?? throw new Impossible("L'avocat de la demande n'est pas un mandataire actif du greffe : l'assignation n'a pas de déposant.");

        FacturationV2.ClientChoisi? client = null;
        if (Saisi(TraitementEnrolement.Client) is { Length: > 0 } abrege)
        {
            var (choisi, refus) = await FacturationV2.ClientSaisiAsync(geste, FacturationV2.ChampClient, abrege, ct);
            client = choisi ?? throw new Impossible(((IssueGeste.Refus)refus!).Motif);
        }
        if (client is null && !string.IsNullOrWhiteSpace(compte) && (await FacturationV2.ClientSaisiAsync(geste, FacturationV2.ChampClient, compte.Trim(), ct)).Client is { Type: "C" } duCompte) client = duCompte;
        for (var i = 0; client is null && i < avocats.Count; i++) client = (await FacturationV2.MandataireAsync(geste, avocats[i], ct))?.Client;
        FacturationV2.AvocatFacture? avocatFacture = null;
        for (var i = 0; client is not null && avocatFacture is null && i < avocats.Count; i++) avocatFacture = await FacturationV2.AvocatFactureAsync(geste, avocats[i], client, ct);

        var mode = Saisi(TraitementEnrolement.Mode);
        if (mode.Length == 0) mode = await ModeAsync(geste, code, client, ct);
        if (mode is not (FacturationV2.ModeFacturer or FacturationV2.ModeTarifer or ModeSansFacture)) throw new Impossible($"« {mode} » n'est pas un mode de facturation de la liste.");
        var articles = new List<FacturationV2.ArticleDemande>();
        if (mode != ModeSansFacture)
        {
            if (Saisi(TraitementEnrolement.Articles) is { Length: > 0 } texte)
            {
                var (saisis, illisible) = FacturationV2.ArticlesSaisis(texte);
                articles = saisis ?? throw new Impossible($"« {TraitementEnrolement.Articles} » : {illisible}");
            }
            else articles = await ArticlesAsync(geste, code, nature, acte, evenements, parties, ct);
            var nom = CreationV2.NomCourant(parties.First(p => p.Qualite == "D").Designation, parties.First(p => p.Qualite == "F").Designation);
            if (articles.Count > 0 && articles[0].Commentaire is null) articles[0] = articles[0] with { Commentaire = nom };
        }
        var provision = Saisi(TraitementEnrolement.Provision) is "1" or "Oui" or "true";

        // « Vérifier » : ce qui sera ecrit, que l'agent relit et change avant de valider.
        geste.Proposer(TraitementEnrolement.Section, TraitementEnrolement.CodeAffaire, code.Valeur);
        geste.Proposer(TraitementEnrolement.Section, TraitementEnrolement.Mode, mode);
        geste.Proposer(TraitementEnrolement.Section, TraitementEnrolement.Deposant, avocat.Abrege.Trim());
        geste.Proposer(TraitementEnrolement.Section, TraitementEnrolement.Client, client is { Id: not null } ? client.Abrege : "");
        var qui = client is null ? "les parties" : client.Id is not null ? $"{client.Nom} ({client.Abrege})" : $"{client.Nom} (nouveau client divers)";
        if (articles.Count > 0 && client is not null)
        {
            var (lignes, _, motif) = await FacturationV2.LignesInstanceAsync(geste, articles, client, reference, ct);
            if (motif is not null) throw new Impossible($"Facturation : {motif}.");
            geste.Proposer(TraitementEnrolement.Section, TraitementEnrolement.Articles, string.Join("\n", lignes.Select(FacturationV2.Proposee)));
            geste.Calculer($"{(mode == FacturationV2.ModeFacturer ? "Facture" : "Frais tarifés")} de {CriteresConsultation.Euros(lignes.Sum(l => l.Ttc))} TTC pour {qui}.");
        }
        else geste.Proposer(TraitementEnrolement.Section, TraitementEnrolement.Articles, string.Join("\n", articles.Select(a => a.Quantite == 1 ? a.Code : $"{a.Code} x {a.Quantite}")));
        return new Prevu(evenements, porteur, natureGed, avocat, client, mode, articles, provision, avocatFacture);
    }

    /// <summary>OPE_FACTU_GESTCOM (:880-905) : le mode du reglage de l'enrolement, d'apres le client (en compte ou divers) ; une assignation en procedure collective a le sien.</summary>
    private static async Task<string> ModeAsync(GesteEnCours geste, CreationV2.CodeAffaire code, FacturationV2.ClientChoisi? client, CancellationToken ct)
    {
        var prefixe = code.TypeInstance != ProcedureCollective ? "CJUD" : code.IsoActe == "01" ? "CJUD_PC_ASSIGNATION" : "CJUD_PC_AUTRES";
        return (await FacturationV2.ReglageAsync(geste, $"{prefixe}_TYPE_FACTURATION_CLIENT_{(client?.Type == "C" ? "EN_COMPTE" : "DIVERS")}", ct))?.Trim() switch
        {
            "F" => FacturationV2.ModeFacturer, "R" => ModeSansFacture, _ => FacturationV2.ModeTarifer,
        };
    }

    /// <summary>Les articles des evenements (CEP_ARTICLE) ; la ou le greffe n'en a pas regle, ceux que ses agents ajoutent (en-tete), si ses tarifs les connaissent.</summary>
    private static async Task<List<FacturationV2.ArticleDemande>> ArticlesAsync(GesteEnCours geste, CreationV2.CodeAffaire code, string nature, string acte, IReadOnlyList<string> evenements,
        IReadOnlyList<(string Qualite, string Designation)> parties, CancellationToken ct)
    {
        var instance = new EditionsEvenementV2.Instance(0, "", null, nature, code.NatAffPart, acte) { PcOuPrevention = false, Exterieure = false };
        var articles = new List<FacturationV2.ArticleDemande>();
        foreach (var e in evenements)
        {
            var (lus, refus) = await FacturationV2.ArticlesEvenementPrevuAsync(geste, instance, parties, e, null, ct);
            articles.AddRange(lus ?? throw new Impossible(refus ?? "Les articles de l'événement ne se lisent pas."));
        }
        var n = parties.Count;
        if (code.TypeInstance == Refere) return [.. articles.Select(a => a.Code == "REFX" && n > 2 ? a with { Quantite = n - 2 } : a)];
        if (articles.Count > 0 || code.TypeInstance is not (Fond or ProcedureCollective)) return articles;
        foreach (var (article, quantite) in n switch { <= 2 => new[] { ("JGT", 1) }, 3 => [("JGT3", 1)], 4 => [("JGT4", 1)], _ => [("JGT4", 1), ("JGTX", n - 4)] })
            if (await ArticlesTarifaires.ArticleAsync(geste, article, ct) is not null) articles.Add(new(article, quantite));
        return articles;
    }

    private static async Task<Deposant?> DeposantLuAsync(GesteEnCours geste, string condition, object valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT TOP (1) MNDTR_ID_MNDTR, ISNULL(MNDTR_ABREGE, '') FROM v2.MANDATAIRE WHERE {condition} ORDER BY MNDTR_ID_MNDTR DESC", ct, new SqlParameter("@v", valeur));
        return await r.ReadAsync(ct) ? new Deposant(r.GetInt32(0), r.GetString(1)) : null;
    }

    private static async Task<string?> TexteAsync(GesteEnCours geste, string sql, string cle, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@c", cle));
        return await r.ReadAsync(ct) && r[0] is string t && t.Trim().Length > 0 ? t.Trim() : null;
    }

    // ================================================================================================= APRES L'AFFAIRE

    /// <summary>Ecrit l'evenement et ses editions, la provision demandee, la facture et son edition, puis classe l'assignation. Rend ce que l'agent lit et les lignes du journal.</summary>
    internal static async Task<(string Message, IReadOnlyList<TraceGeste> Traces)> EcrireAsync(GesteEnCours geste, Prevu p, CreationV2.InstanceCreee instance, CreationV2.DemandeCreee demande,
        DateTime saisine, DateTime recueLe, IReadOnlyList<Assignation> pieces, ILogger journal, CancellationToken ct)
    {
        var (dits, traces) = (new List<string>(), new List<TraceGeste>());
        var bilans = new List<EditionsEvenement.Bilan>();
        int? idPorteur = null;
        foreach (var code in p.Provision ? [.. p.Evenements, EvenementProvision] : p.Evenements)
        {
            var ecrit = await EvenementsProcedureV2.SurvenuAsync(geste, instance.Id, code, geste.Maintenant.Date, avecFutur: true, ct);
            if (code == p.Porteur && idPorteur is null)
            {
                idPorteur = ecrit.IdSurvenu;
                await geste.EcrireAsync("""
                    UPDATE v2.EVENEMENT_PROCEDURE SET EVNPR_AVEC_PIECE_NUMERISE = 1, EVNPR_NATURE_DOC_GED = @n, EVNPR_TYPE_DEPOSANT_GED = 'MANDATAIRE', EVNPR_ID_DEPOSANT_GED = @a, EVNPR_NOM_DEPOSANT_GED = NULL
                    WHERE EVNPR_ID_EVNPR = @e
                    """, ct, new SqlParameter("@n", p.Nature), new SqlParameter("@a", p.Avocat.Id), new SqlParameter("@e", ecrit.IdSurvenu));
            }
            bilans.Add(await EditionsEvenement.CreerAsync(geste, demande.Id, demande.Numero, ecrit.IdSurvenu, ct));
        }
        dits.Add(EditionsEvenement.Message(bilans).Trim(' ', ';', '.'));

        if (p.Articles.Count > 0)
        {
            var client = p.Client ?? (await FacturationV2.ClientInstanceAsync(geste, instance.Id, ct)).Client;
            if (client is null) dits.Add("pas de facture : aucune partie n'a d'adresse");
            else
            {
                var tarifer = p.Mode == FacturationV2.ModeTarifer;
                var (facture, cree, motif) = await FacturationV2.FacturerInstanceAsync(geste, tarifer, demande.IdAffaire, new FacturationV2.DemandeAFacturer(demande.Id, demande.Numero, demande.IdAffaire),
                    p.Articles, client, saisine, instance.NumRole, "", ct);
                if (facture is null) throw new Impossible($"Facturation : {motif ?? "rien n'est facturé"}.");
                dits.Add(facture.Message());
                traces.AddRange(facture.Traces(cree, demande.Numero));
                if (facture.Facture is { } f) await FacturationV2.EditionFactureInstanceAsync(geste, instance.Id, demande.Id, demande.Numero, f.Numero, cree ?? client.Id, client, ct, instance.NomCourant, avocat: p.AvocatFacture);
            }
        }

        if (pieces.Count == 0) dits.Add("l'assignation n'est pas dans la base de la V3 (enrôlement reçu par RIG v2) : elle reste à classer au dossier numérique");
        else
        {
            var libelle = $"{instance.NumRole}-{p.Nature}-{p.Avocat.Abrege}-{recueLe.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)}";
            var aClasser = Reunir(pieces, journal);
            foreach (var piece in aClasser)
            {
                var (id, lisible) = await ClasserAsync(geste, p, instance.Id, idPorteur!.Value, libelle, recueLe, piece, journal, ct);
                if (!lisible) dits.Add($"« {piece.Nom} » ne se lit pas comme un PDF : classé tel que reçu, à vérifier");
                traces.Add(new TraceGeste(GedGreffe.Famille, $"l'assignation {libelle}", id.ToString(CultureInfo.InvariantCulture), "a cree", null, new { Affaire = instance.NumRole, Fichier = piece.Nom, piece.Contenu.Length, Pieces = pieces.Count }));
            }
            dits.Add(pieces.Count == 1 ? "assignation classée au dossier numérique"
                : aClasser.Count == 1 ? $"assignation classée au dossier numérique ({pieces.Count} pièces reçues, réunies en une)"
                : $"{pieces.Count} pièces reçues, classées une par une au dossier numérique (un fichier illisible empêche de les réunir)");
        }
        var texte = string.Join(" ; ", dits.Where(d => d.Length > 0));
        return (texte.Length == 0 ? "" : char.ToUpper(texte[0], Francais) + texte[1..] + ".", traces);
    }

    /// <summary>GedJud et DocumentOcerise : l'archive, l'index de la GED judiciaire lie a l'evenement, l'historique.</summary>
    private static async Task<(int Id, bool Lisible)> ClasserAsync(GesteEnCours geste, Prevu p, int idInstance, int idEvenement, string libelle, DateTime recueLe, Assignation a, ILogger journal, CancellationToken ct)
    {
        var guid = Guid.NewGuid();
        var numero = guid.ToString("D").ToUpperInvariant();
        var extension = Path.GetExtension(a.Nom).TrimStart('.').ToLowerInvariant() is { Length: > 0 } x ? x : "pdf";
        var (pages, debut, fin) = Mesurer(a.Contenu, extension, journal);
        await CreationV2.InsererAsync(geste, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
        {
            ["GDRG_NUM_DOCUMENT"] = numero, ["GDRG_EXTENSION"] = extension, ["GDRG_FICHIER"] = GedGreffe.Archive($"{numero}.{extension}", a.Contenu), ["GDRG_NOM_FICHIER"] = $"{numero}.{extension}",
            ["GDRG_REFERENCE"] = GedGreffe.ReferenceIndex, ["GDRG_LOGIN_NT_ARCHIVAGE"] = GedGreffe.Borne(geste.Agent.CompteWindows, 50), ["GDRG_DATE_ARCHIVAGE"] = geste.Maintenant, ["GDRG_GUID_VIDIGED"] = guid,
        }, ct);
        var id = await GedGreffe.ClasserAsync(geste, numero, libelle, extension, pages, a.Contenu.Length, EntitesGed.Instance, idInstance, p.Nature, Origine, ct)
                 ?? throw new Impossible("La base du greffe n'a pas de GED judiciaire : l'assignation ne peut pas être classée.");
        await geste.EcrireAsync("""
            UPDATE v2.VIDIGED_INDEX SET VGIDX_DATE_RECEPTION = @le, VGIDX_TYPE_DEPOSANT = 'MANDATAIRE', VGIDX_ID_DEPOSANT = @a, VGIDX_NOM_DEPOSANT = @nom, VGIDX_ID_EVNPR = @e,
                   VGIDX_HAUTEUR_DOCUMENT_DEBUT = @debut, VGIDX_HAUTEUR_DOCUMENT = @fin WHERE VGIDX_ID_VGIDX = @i
            """, ct, new SqlParameter("@le", recueLe), new SqlParameter("@a", p.Avocat.Id), new SqlParameter("@nom", p.Avocat.Abrege.Trim()), new SqlParameter("@e", idEvenement),
            new SqlParameter("@debut", (object?)debut ?? DBNull.Value), new SqlParameter("@fin", (object?)fin ?? DBNull.Value), new SqlParameter("@i", id));
        if (await GedGreffe.RangerAsync(geste, numero, libelle, pages, OriginesGed.Recu, GedGreffe.ReferenceIndex, id, EntitesGed.Instance, idInstance, recueLe, ct) is null)
            throw new InvalidOperationException("L'assignation n'est pas rangée dans la GED du greffe.");
        return (id, extension != "pdf" || pages is not null);
    }

    /// <summary>Le nombre de pages et la hauteur (<see cref="HauteurPdf"/>) ; un PDF que la bibliotheque ne lit pas est classe quand meme, sans ces mesures : ecrit au journal, et dit a l'agent.</summary>
    internal static (int? Pages, int? Debut, int? Fin) Mesurer(byte[] contenu, string extension, ILogger journal)
    {
        if (extension != "pdf") return (null, null, null);
        try
        {
            using var pdf = PdfReader.Open(new MemoryStream(contenu), PdfDocumentOpenMode.Import);
            return (pdf.PageCount, HauteurPdf, HauteurPdf);
        }
        // PDFsharp leve une Exception nue sur un PDF tronque (« StartXRef ») : la piece de l'avocat est classee telle qu'elle est, l'affaire est creee.
        catch (Exception e) when (e is not OutOfMemoryException) 
        {
            journal.LogWarning(e, "Assignation d'un avocat : PDF illisible ({Taille} octets), classé sans son nombre de pages", contenu.Length);
            return (null, null, null);
        }
    }
}
