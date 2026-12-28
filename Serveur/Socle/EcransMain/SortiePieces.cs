using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.EnvoiDocuments;
using RigV3.Serveur.Socle.Impression;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// IMPRIMER ET ENVOYER PAR MAIL LES PIÈCES D'UN DOSSIER DU GREFFE (24/12/2026, conv-3132) : ce que RIG v2 fait depuis l'arbre de PROC_VDOSSIER.
///
/// COMME RIG v2 : une demande VGED (« Impression du document … », Nodes\Document.cs:104-126 ; « Impression des … (N document(s)) », Nodes\Folder.cs:75-82 ;
/// « Envoi par courriel d'un dépôt : … », OPE_VGED.cs:2662-2666), validée aussitôt, sans dossier rattaché ; une édition « EMISSION_SIMPLE » par pièce, déjà
/// produite (Document.Print, :131-203). Imprimer : l'imprimante logique choisie, jamais « BROUILLON » (:97-100). Envoyer : une édition par pièce ET par
/// destinataire, au modèle, à l'objet et au texte saisis (OPE_VGED.cs:2667-2690), donc un courriel par destinataire, toutes ses pièces dedans
/// (EditionLot2EmettreMails groupe par destinataire, objet et texte).
///
/// CE QUI SORT passe par ce qui existe : l'impression d'un groupe en un seul envoi (ImprimeurGroupes, SED-005) et l'envoi des documents d'édition
/// (EnvoiDesDocuments, SED-008) -- donc l'imprimante simulée et la boîte de dépôt hors production, la retenue PaperCut, la trace et « Relancer l'envoi ».
///
/// ÉCARTS NOMMÉS : chaque édition a SA copie du PDF dans la GED (une page pivotée dans « Documents produits » réécrit le fichier de l'édition : partagé, il
/// changerait la pièce d'origine) ; RIG v2 imprime une édition de l'historique sans demande (DocIEditionVged.Print), ici toute pièce en a une ; le modèle de
/// courriel est obligatoire (sans lui RIG v2 n'a pas d'expéditeur, et l'envoi échoue) ; une impression impossible n'écrit rien, au lieu d'un groupe en
/// erreur que l'écran des lots ne montrerait pas (il n'a pas de lot).
/// </summary>
internal static partial class SortiePieces
{
    /// <summary>Le nom de l'écran au journal des gestes.</summary>
    internal const string Ecran = "Dossier du greffe";

    private const string Demande = "VGED", Brouillon = "BROUILLON", BaliseLiens = "$PieceJointe$";

    /// <summary>Les largeurs de RIG_DEV : DMNED_EMAIL_SUJET et DMEEE_SUJET, DMNED_EMAIL_CORPS et DMEEE_CORPS.</summary>
    private const int SujetAuPlus = 200, CorpsAuPlus = 4000;

    internal const string SansPiece = "Aucune pièce choisie : rien ne sort.", SansImprimante = "Choisissez une imprimante.",
                          SansModele = "Choisissez un modèle de courriel : il donne l'expéditeur.", SansDestinataire = "Saisissez au moins un destinataire.";

    /// <summary>Une pièce lue, en PDF.</summary>
    internal sealed record Lue(string Libelle, byte[] Pdf);

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Balise();

    // ================= Ce que l'agent peut choisir =================

    internal static async Task<ChoixSortiePieces> ChoixAsync(SqlConnection cn, bool estAmitel, CancellationToken ct)
    {
        var imprimantes = new List<string>();
        await using (var cmd = new SqlCommand("""
            SELECT IMPED_NOM_LOGIQUE FROM v2.IMPRIMANTE_EDITION
            WHERE LTRIM(RTRIM(ISNULL(IMPED_NOM_PHYSIQUE, ''))) <> '' AND UPPER(IMPED_NOM_LOGIQUE) <> @b AND (@a = 1 OR ISNULL(IMPED_ONLY_AMITEL, 0) = 0)
            ORDER BY IMPED_NOM_LOGIQUE
            """, cn))
        {
            cmd.Parameters.AddWithValue("@b", Brouillon);
            cmd.Parameters.AddWithValue("@a", estAmitel);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) imprimantes.Add(r.GetString(0).Trim());
        }
        var textes = new Dictionary<string, (string Sujet, string Corps, bool Html)>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand("SELECT Type, Sujet, Corps, CorpsHtml FROM soc.ModeleMessage", cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) textes[r.GetString(0).Trim()] = (r.GetString(1).Trim(), r.GetString(2), r.GetBoolean(3));
        // Ceux que le tableau des éditions propose, s'ils sont dans la messagerie : c'est elle que l'envoi lit.
        var modeles = (await LecteurEditionsAttente.ModelesCourrielAsync(cn, estAmitel, ct)).Where(m => textes.ContainsKey(m.Type))
            .Select(m => (m, t: textes[m.Type])).Select(x => new ModeleCourrielPiece(x.m.Type, x.m.Libelle, x.t.Sujet, ALire(x.t.Corps, x.t.Html), x.t.Html));
        return new([.. imprimantes], [.. modeles]);
    }

    /// <summary>Le texte d'un modèle comme l'agent le lit : « | » y est un saut de ligne ; la place des liens et les balises n'y sont pas.</summary>
    private static string ALire(string corps, bool html)
    {
        var texte = corps.Replace(BaliseLiens, "", StringComparison.OrdinalIgnoreCase).Replace("|", "\n", StringComparison.Ordinal);
        return (html ? WebUtility.HtmlDecode(Balise().Replace(texte, " ")) : texte).Trim();
    }

    // ================= Les fichiers =================

    /// <summary>Les pièces en PDF, et pourquoi les autres ne sortent pas. Lues avant le geste : une édition jamais ouverte se fabrique à sa lecture.</summary>
    internal static async Task<(List<Lue> Lues, List<string> Absentes)> LireAsync(SqlConnection cn, PieceASortir[]? pieces, DateTime maintenant, CancellationToken ct)
    {
        var (lues, absentes) = (new List<Lue>(), new List<string>());
        foreach (var p in pieces ?? [])
        {
            var document = p.Edition is { } edition ? await EditionsV2.DocumentAsync(cn, edition, maintenant, ct)
                : p.Numerisee is { } guid ? await PiecesNumerisees.DocumentAsync(cn, guid, ct) : null;
            var (pdf, motif) = document?.Contenu is { } contenu ? await ImprimeurGroupes.EnPdfAsync(contenu, document.Nom, ct)
                : (null, document?.Motif ?? "son fichier n'est pas dans la base du greffe.");
            if (pdf is not null) lues.Add(new(p.Libelle, pdf));
            else absentes.Add($"« {p.Libelle} » : {motif}");
        }
        return (lues, absentes);
    }

    /// <summary>« Document '…' introuvable ou inaccessible. » de RIG v2, avec la raison.</summary>
    private static IssueGeste Introuvables(List<string> absentes)
        => IssueGeste.Refuser(absentes.Count == 0 ? SansPiece : $"Rien ne sort. {string.Join(" ", absentes.Take(5))}{(absentes.Count > 5 ? $" Et {absentes.Count - 5} autres." : "")}");

    private static string Restees(List<string> absentes)
        => absentes.Count == 0 ? "" : $" {(absentes.Count == 1 ? "Une pièce n'est pas sortie" : $"{absentes.Count} pièces ne sont pas sorties")}. {string.Join(" ", absentes.Take(5))}";

    /// <summary>L'édition d'une pièce : déjà produite, à elle seule (Document.Print de RIG v2).</summary>
    private static Task<int> EditionAsync(GesteEnCours geste, int demande, string libelle, string document, string? imprimante, Dictionary<string, object?> autres, CancellationToken ct)
        => EditionsV2.DemandeEditionAsync(geste, demande, EditionsV2.SansParametre(libelle, "EMISSION_SIMPLE"), libelle.Length > 255 ? libelle[..255] : libelle, null, null, null,
            imprimante, ct, new Dictionary<string, object?>(autres, StringComparer.OrdinalIgnoreCase) { ["DMNED_NUM_DOCUMENT_EDITION"] = document });

    // ================= Imprimer =================

    internal static async Task<IssueGeste> ImprimerAsync(GesteEnCours geste, string greffe, ImpressionPieces demande, List<Lue> lues, List<string> absentes,
                                                         ImprimeurGroupes.Contexte contexte, CancellationToken ct)
    {
        var choisie = (demande.Imprimante ?? "").Trim();
        if (choisie.Length == 0) return IssueGeste.Refuser(SansImprimante);
        if (choisie.Equals(Brouillon, StringComparison.OrdinalIgnoreCase))
            return IssueGeste.Refuser($"Impossible d'imprimer sur '{choisie}'. Merci de sélectionner une autre imprimante.");
        if (demande.Exemplaires is < 1 or > 99) return IssueGeste.Refuser("Le nombre d'exemplaires va de 1 à 99.");
        var (imprimante, _, inconnue) = await ImprimeurGroupes.ImprimanteAsync(geste, choisie, ct);
        if (inconnue is not null) return IssueGeste.Refuser(inconnue);
        if (!geste.Agent.EstAmitel)
        {
            await using var r = await geste.LireAsync("SELECT COUNT(*) FROM v2.IMPRIMANTE_EDITION WHERE IMPED_NOM_LOGIQUE = @i AND IMPED_ONLY_AMITEL = 1", ct, new SqlParameter("@i", imprimante));
            if (await r.ReadAsync(ct) && r.GetInt32(0) > 0) return IssueGeste.Refuser(LecteurEditionsAttente.ImprimanteReserveeAmitel);
        }
        if (lues.Count == 0) return Introuvables(absentes);

        var nom = lues.Count == 1 ? $"Impression du document {demande.Objet}" : $"Impression des {demande.Objet} ({lues.Count} document(s))";
        var (id, numero, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, Demande, nom, ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        var groupe = Guid.NewGuid().ToString().ToUpperInvariant();
        await geste.EcrireAsync("""
            INSERT INTO v2.GROUPE_IMPRESSION (GPIMP_NUM_GROUPE, GPIMP_DATE_DEBUT, GPIMP_NOM_IMPRIMANTE, GPIMP_PHASE_TRAITEMENT) VALUES (@g, @d, @i, @p)
            """, ct, new SqlParameter("@g", groupe), new SqlParameter("@d", geste.Maintenant), new SqlParameter("@i", imprimante), new SqlParameter("@p", PhasesImpression.Pret));
        for (var i = 0; i < lues.Count; i++)
            await EditionAsync(geste, id, lues[i].Libelle, await EditionsV2.RangerPdfAsync(geste, lues[i].Pdf, ct), imprimante, new()
            {
                ["DMNED_PHASE_TRAITEMENT"] = PhasesImpression.Pret, ["DMNED_ETAT_EMISSION"] = PhasesImpression.Pret, ["DMNED_NOMBRE_EXEMPLAIRE"] = (short)demande.Exemplaires,
                ["DMNED_NUM_GROUPE"] = groupe, ["DMNED_NUM_ORDRE_GROUPE"] = i + 1,
            }, ct);
        var envoi = await ImprimeurGroupes.ImprimerAsync(geste, greffe, groupe, tout: false, contexte, ct);
        if (!envoi.Imprime) return IssueGeste.Refuser(envoi.Motif ?? "L'impression a échoué.");

        var trace = new TraceGeste("demande", ImprimeurGroupes.Borne($"la demande {numero} : {nom}", 120), Texte(id), "a cree", null,
            new { Imprimante = imprimante, demande.Exemplaires, Pieces = lues.Select(l => l.Libelle) });
        var quoi = lues.Count == 1 ? $"« {lues[0].Libelle} »" : $"{lues.Count} pièces";
        var pages = $"{envoi.Pages} page{(envoi.Pages > 1 ? "s" : "")}";
        var ou = envoi.Retenue
            ? $"retenu sur « {envoi.Physique} » (PaperCut), {pages} : libérez l'impression devant l'imprimante."
            : $"imprimé sur « {envoi.Logique} » ({envoi.Physique}, {contexte.Imprimante.Nature}), {pages}.";
        return new IssueGeste.Fait($"{quoi} : {ou}{Restees(absentes)}", [trace, .. envoi.Traces], [Texte(id)]) { Avertissement = absentes.Count > 0 };
    }

    // ================= Envoyer par mail =================

    /// <summary>Un destinataire et les éditions de son courriel.</summary>
    internal sealed record Courriel(string Adresse, int[] Editions);

    /// <summary>Écrit la demande et ses éditions, un lot par destinataire dans <paramref name="courriels"/> ; ils partent une fois le geste validé
    /// (<see cref="PartirAsync"/>).</summary>
    internal static async Task<IssueGeste> PreparerAsync(GesteEnCours geste, EnvoiPieces demande, List<Lue> lues, List<string> absentes, List<Courriel> courriels, CancellationToken ct)
    {
        // Des points-virgules, des virgules ou des lignes : une adresse chacune (OPE_EMAIL.ListeDestinataires).
        var adresses = (demande.Destinataires ?? "").Split([';', ',', '\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                                                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (adresses.Length == 0) return IssueGeste.Refuser(SansDestinataire);
        var listes = await EnvoiDesDocuments.ListesAsync(geste.Base, geste.Transaction, ct);
        var fausses = adresses.Where(a => ReglesEnvoi.RemplacerListes(a, listes) is var vraies && (vraies.Length == 0 || ReglesEnvoi.Invalides(vraies).Count > 0)).ToArray();
        if (fausses.Length > 0) return IssueGeste.Refuser(MessagesEnvoiDocuments.AdressesInvalides(fausses));
        var type = (demande.Modele ?? "").Trim();
        if (type.Length == 0) return IssueGeste.Refuser(SansModele);
        if (await EnvoiDesDocuments.ModeleAsync(geste.Base, geste.Transaction, type, ct) is not { } modele) return IssueGeste.Refuser(MessagesEnvoiDocuments.ModeleInconnu(type));
        // Un modèle mis en forme garde son texte ; dans un texte simple, « | » est le saut de ligne des courriels de RIG v2. Un texte de l'agent, ou d'un modèle à
        // variables, va dans l'édition ; sinon elle le laisse au modèle.
        string Rempli(string? saisi, string duModele, bool html)
        {
            var texte = string.IsNullOrWhiteSpace(saisi) ? duModele : saisi.Trim();
            var valeurs = new[] { demande.Numero ?? "", demande.Nom ?? "" }.Concat(lues.Select(l => l.Libelle)).Select(v => html ? WebUtility.HtmlEncode(v) : v).ToArray();
            var rempli = VariablesCourriel.Remplir(texte, valeurs[0], valeurs[1], valeurs[2..]);
            return rempli == duModele ? "" : rempli;
        }
        var sujet = Rempli(demande.Sujet, modele.Sujet, false).Trim();
        var corps = Rempli(modele.CorpsHtml ? null : demande.Corps?.Trim().ReplaceLineEndings("|"), modele.Corps, modele.CorpsHtml);
        if (sujet.Length > SujetAuPlus) return IssueGeste.Refuser($"L'objet a {sujet.Length} caractères : {SujetAuPlus} au plus.");
        if (corps.Length > CorpsAuPlus) return IssueGeste.Refuser($"Le texte a {corps.Length} caractères : {CorpsAuPlus} au plus.");
        if (lues.Count == 0) return Introuvables(absentes);

        var nom = $"Envoi par courriel d'un dépôt : {demande.Objet}";
        var (id, numero, refus) = await EditionsV2.DemandeProcessusValideeAsync(geste, Demande, nom, ct);
        if (refus is not null) return IssueGeste.Refuser(refus);
        var documents = new List<string>();
        foreach (var l in lues) documents.Add(await EditionsV2.RangerPdfAsync(geste, l.Pdf, ct));
        foreach (var adresse in adresses)
        {
            var editions = new List<int>();
            for (var i = 0; i < lues.Count; i++)
                editions.Add(await EditionAsync(geste, id, lues[i].Libelle, documents[i], null, new()
                {
                    ["DMNED_PHASE_TRAITEMENT"] = PhasesImpression.Emis, ["DMNED_IMPRESSION"] = false, ["DMNED_ENVOI_PAR_MAIL"] = true, ["DMNED_EMAIL_TYPE"] = modele.Type,
                    ["DMNED_EMAIL_SUJET"] = sujet.Length > 0 ? sujet : null, ["DMNED_EMAIL_CORPS"] = corps.Length > 0 ? corps : null,
                    ["DMNED_ADRESSE_MAIL_DESTINATAIRE"] = adresse, ["DMNED_DESIGNATION_DESTINATAIRE"] = adresse,
                }, ct));
            courriels.Add(new(adresse, [.. editions]));
        }
        var trace = new TraceGeste("demande", ImprimeurGroupes.Borne($"la demande {numero} : {nom}", 120), Texte(id), "a cree", null,
            new { Destinataires = adresses, Modele = modele.Type, Pieces = lues.Select(l => l.Libelle) });
        return new IssueGeste.Fait(Restees(absentes), [trace], [Texte(id)]) { Avertissement = absentes.Count > 0 };
    }

    /// <summary>Les courriels d'un geste validé partent, un par destinataire. L'un en échec n'arrête pas les autres : il reste en erreur dans « Documents
    /// produits », d'où il se relance.</summary>
    internal static async Task<ResultatGeste> PartirAsync(EnvoiDesDocuments envoi, SqlConnection cn, string greffe, Appelant agent, ResultatGeste prepare, List<Courriel> courriels,
                                                          int pieces, DateTime maintenant, CancellationToken ct)
    {
        var (partis, echecs) = (new List<IssueEnvoi>(), new List<string>());
        foreach (var c in courriels)
        {
            var issue = await envoi.EnvoyerEnsembleAsync(cn, greffe, agent, c.Editions, maintenant, ct);
            if (issue.Parti) partis.Add(issue);
            else echecs.Add($"{c.Adresse} : {issue.Erreur?.TrimEnd('.', ' ')}.");
        }
        var message = "";
        if (partis.Count > 0)
            message = $"{(pieces == 1 ? "La pièce est partie" : $"{pieces} pièces sont parties")} par courriel à {string.Join(", ", partis.Select(p => p.Destinataires))}"
                    + (partis[0].FichierDepot is { } depot ? $" (hors production : rangé dans la boîte de dépôt, {depot})." : ".");
        if (echecs.Count > 0) message += $"{(message.Length > 0 ? " " : "")}Non parti : {string.Join(" ", echecs)} Corrigez puis relancez-le dans « Documents produits ».";
        return prepare with { Message = message + prepare.Message, Avertissement = prepare.Avertissement || echecs.Count > 0 };
    }

    private static string Texte(int id) => id.ToString(CultureInfo.InvariantCulture);
}
