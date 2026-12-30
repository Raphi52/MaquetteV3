using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES NOTIFICATIONS DES REGISTRES EUROPEENS, BRIS (lot 19 du plan-30d57fd7, 31/12/2026).
//
// SOURCE (RIG v2) : Edi\DLL\EdiMetier\EdiBris (EdiBrisEdiEntrant, EdiBrisReponseEdiSortant, BrisEnfor, BrisRefor) ; ce que l'agent fait :
// ULT_RCS_ADMIN_NET, ULT_BRISNTF_V (voir le document) et ULT_9BRISNOTIF (valider ou reserver = traite, retourner = rejet et son motif).
//   1. RECEVOIR : une archive ENFOR devient un flux, le XML du registre, son document et le document de synthese (SyntheseBris.cs) ;
//   2. INTEGRER : le document range en GED, l'affaire « Formalité BRIS via EDI », sa demande ARRIVEE reliee au dossier, la ligne BRIS_NOTIF ;
//   3. REPONDRE : la demande validee, reservee ou refusee donne la reponse REFOR. RIG v2 l'ecrit dans l'etape de fin de chaque procedure ; ici
//      l'etat de la demande la dit, comme pour l'archivage des depots recus : aucune procedure n'a de geste de plus.
//   4. Les accuses : ARGEN pour ce qui est recu (le socle des echanges), ARGEN et CTGEN recus pour nos reponses (SaisinesTribunalDigital.AccuseAsync).
// NON REPRIS : le nom de la societe demande au service SearchLed de BRIS pour un changement d'identifiant (3 messages en deux ans) ; la demande porte l'EUID.
// ============================================================

/// <summary>Ce qui vient de la base EDI de RIG v2 : le destinataire (EXTELIA_PLATEFORME_TYPE, BRIS), le partenaire CFT (EDI_SORTANT), les schemas, les codes des greffes.</summary>
public sealed record ReglagesBris(string Destinataire, string? IdfCft, string DossierSchemas, IReadOnlyDictionary<string, GreffeInfogreffe> Greffes)
{
    public const string Plateforme = "BRIS", VersionReponse = "V2020.01";
}

public static class RegistresEuropeens
{
    public const string CodeRecu = "BRIS", CodeReponse = "BRIS_REPONSE", CodeAccuse = "BRIS_AR", CodeCompteRendu = "BRIS_CT";

    /// <summary>BRSNTF_ETAT_TRAITEMENT : integre, traite par le greffe, repondu ; 8 : la reponse ne suit pas son schema.</summary>
    public const string EtatIntegre = "1", EtatTraite = "2", EtatEnvoye = "3", EtatErreurEnvoi = "8";

    private const string TraiteOk = "TRAITE_OK", Rejet = "REJET_AUTRE";

    /// <summary>Une notification : le libelle de sa demande, son schema quand la plateforme n'en a qu'un, et si elle est de la premiere version de BRIS.</summary>
    private sealed record Formalite(string Libelle, string? Schema, bool PremiereVersion = false);

    private static readonly Dictionary<string, Formalite> Formalites = new()
    {
        ["REGISTER_BRANCH"] = new("Immatriculation d'une succursale", @"V3\BR-RegisterBranchNotificationTemplate.xsd"), ["UPDATE_BRANCH"] = new("Mise à jour d'une succursale", @"V3\BR-UpdateBranchNotificationTemplate.xsd"),
        ["CLOSE_BRANCH"] = new("Radiation d'une succursale", @"V3\BR-CloseBranchNotificationTemplate.xsd"), ["UPDATE_PARENT_COMP"] = new("Evènement sur le siège", null),
        ["CROSS_BORDER_MERGER"] = new("Fusion Transfrontalière", "BR-CrossBorderMergerReceptionNotificationRequest.xsd", true),
        ["BRANCH_DISCLOSURE"] = new("Evènement sur le siège d'une société dans un état membre", "BR-BranchDisclosureReceptionNotificationRequest.xsd", true),
        ["CHANGE_COMPANY_EUID"] = new("Modification de l'EUID du siège d'une société dans un état membre", "BR-ChangeCompanyEUIDNotificationTemplate.xsd", true),
    };

    // ================================================================================================= 1. RECEVOIR

    /// <summary>Inscrit un fichier recu et son flux. Rend le refus (null : pris, ou deja recu). Rien n'est ecrit dans la base du greffe.</summary>
    public static async Task<string?> RecevoirAsync(SqlConnection commune, ReglagesBris reglages, string nom, byte[] contenu, string? origine, DateTime maintenant, CancellationToken ct)
    {
        var decode = MessagesExtelia.Decoder(nom);
        var codeEdi = decode?.Type switch { "ENFOR" => CodeRecu, "ARGEN" => CodeAccuse, "CTGEN" => CodeCompteRendu, _ => null };
        if (decode is null || codeEdi is null || decode.Plateforme != ReglagesBris.Plateforme) return "ce nom n'est pas celui d'un fichier de BRIS (types ENFOR, ARGEN et CTGEN attendus)";
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        if (await MessagesExtelia.DejaRecuAsync(commune, tx, codeEdi, contenu, ct) is not null) return null;
        var idFichier = await FluxEntrants.InscrireFichierAsync(commune, tx, codeEdi, nom, codeEdi == CodeRecu ? "ZIP" : "XML", contenu, EtatsFichierEntrant.Recu, maintenant, origine, null, null, ct);
        string? erreur = null, nomTechnique = null;
        byte[]? technique = null;
        await tx.SaveAsync("flux", ct);
        try
        {
            var greffe = MessagesExtelia.Greffe(decode, reglages.Greffes) ?? throw new InvalidDataException($"Impossible de récupérer le code greffe dans le nom fichier entrant d'id {idFichier}");
            if (codeEdi == CodeRecu) (technique, nomTechnique) = await NotificationRecueAsync(commune, tx, idFichier, greffe, nom, contenu, reglages, maintenant, ct);
            else
            {
                if (MessagesExtelia.Valider(contenu, Path.Combine(reglages.DossierSchemas, "EdiFluxGenerique", codeEdi == CodeAccuse ? "argen.xsd" : "ctgen.xsd")) is { } invalide)
                    throw new InvalidDataException("Erreur lors de la vérification du Xsd, " + invalide);
                await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, codeEdi, greffe, "XML", contenu, null, MessagesExtelia.Valeur(MessagesExtelia.Lire(contenu).DocumentElement, "nomFichierRecu"), maintenant, ct);
            }
        }
        catch (Exception e) when (e is InvalidDataException or XmlException or IOException)
        {
            await tx.RollbackAsync("flux", ct);
            erreur = e.Message;
        }
        await FluxEntrants.FinirFichierAsync(commune, tx, idFichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur, maintenant, technique, nomTechnique, ct);
        await tx.CommitAsync(ct);
        return erreur;
    }

    /// <summary>TraiterFichier : le flux est garde meme quand une piece manque ou que la notification est illisible ; il dit alors son erreur et n'est pas integre.</summary>
    private static async Task<(byte[] Technique, string Nom)> NotificationRecueAsync(SqlConnection commune, SqlTransaction tx, int idFichier, string greffe, string nomFichier, byte[] contenu, ReglagesBris reglages,
                                                                                     DateTime le, CancellationToken ct)
    {
        using var zip = new ZipArchive(new MemoryStream(contenu), ZipArchiveMode.Read);
        var entree = MessagesExtelia.XmlTechnique(zip) ?? throw new InvalidDataException($"Erreur de lecture du fichier zip {nomFichier}");
        var technique = MessagesExtelia.Octets(entree);
        EnvoiBris envoi;
        try { envoi = Lire<EnvoiBris>(technique); }
        catch (InvalidOperationException e) { throw new InvalidDataException($"Impossible de charger le xml {entree.Name} : {e.InnerException?.Message ?? e.Message}"); }
        var f = envoi.formalite ?? throw new InvalidDataException($"Impossible de charger le xml {entree.Name} : la formalité est absente");
        var connue = Formalites.GetValueOrDefault(f.typeFormalite ?? "");
        var octets = Ecrire(envoi);
        var reference = $"IdBris={f.messageId};TypeFormalite={(connue is null ? "<type de formalité inconnu>" : f.typeFormalite)}";
        var idFlux = await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, CodeRecu, greffe, "XML", octets, null, reference, le, ct);
        string? erreur = null;
        if (MessagesExtelia.Valider(octets, Path.Combine(reglages.DossierSchemas, "Bris", "bris_enfor.xsd")) is { } invalide) erreur = "Erreur durant l'enregistrement du xml dans le flux entrant : " + invalide;
        else
        {
            async Task<string?> Piece(string? nom, string type, string referencePiece)
            {
                if (string.IsNullOrEmpty(nom)) return "Le nom du fichier à créer en pièce jointe est manquant.";
                if (zip.GetEntry(nom) is not { } e) return $"Impossible de trouver la pièce jointe {nom} dans le fichier ZIP";
                await FluxEntrants.AjouterPieceAsync(commune, tx, idFlux, nom, type, referencePiece, MessagesExtelia.Octets(e), le, ct);
                return null;
            }
            if (await Piece(f.xmlBris, "XML", "Xml BRIS") is { } sansXml) erreur = $"Erreur durant la création de la pièce jointe {f.xmlBris} : {sansXml}";
            if (f.pieceJointe is { } p)
            {
                var type = p.formatFichier is "XML" or "PDF" or "TXT" or "ZIP" or "JPG" ? p.formatFichier : "NONE";
                if (await Piece(p.fichierPieceJointe, type, "Document BRIS") is { } sansPiece) erreur = $"Erreur durant la création de la pièce jointe {f.xmlBris} : {sansPiece}";
                if (type == "NONE") erreur = $"Le type de la pièce jointe {p.fichierPieceJointe} n'est pas géré : {p.formatFichier}";
            }
            if (connue is { PremiereVersion: false })
                try
                {
                    var entreeXml = (string.IsNullOrEmpty(f.xmlBris) ? null : zip.GetEntry(f.xmlBris)) ?? throw new InvalidOperationException($"Impossible de trouver la pièce jointe {f.xmlBris} dans le fichier ZIP");
                    var xml = MessagesExtelia.Octets(entreeXml);
                    if (Invalide(xml, f.typeFormalite!, reglages) is { } illisible) throw new InvalidOperationException("Impossible de désérialisé la notification BRIS : " + illisible);
                    var doc = MessagesExtelia.Lire(xml);
                    if (SyntheseBris.Notification(doc) is { Type: "UPDATE_PARENT_COMP" } n && SyntheseBris.ChangementSiege(n.Noeud) is var (siege, _))
                        await FluxEntrants.ModifierFluxAsync(commune, tx, idFlux, null, reference + ";TypeNotifSiege=" + siege.Reference, null, ct);
                    byte[] pdf;
                    try { var (sousTitre, lignes) = SyntheseBris.Rediger(doc); pdf = SyntheseBris.Pdf(sousTitre, lignes, le); }
                    catch (Exception e) when (e is InvalidOperationException or FormatException) { throw new InvalidOperationException("Impossible de générer le document de synthèse à partir du Xml Bris : " + e.Message); }
                    await FluxEntrants.AjouterPieceAsync(commune, tx, idFlux, "DocSyntheseBris.pdf", "PDF", "Document de synthèse", pdf, le, ct);
                }
                catch (InvalidOperationException e) { erreur = "Erreur durant la création de la pièce jointe Document de synthèse : " + e.Message; }
        }
        if (erreur is not null) await FluxEntrants.ModifierFluxAsync(commune, tx, idFlux, EtatsFluxEntrant.ErreurIntegration, null, erreur, ct);
        return (technique, entree.Name);
    }

    /// <summary>GetBRGenericNotification et ses sœurs : pourquoi la notification ne se lit pas, null si elle suit son schema.</summary>
    internal static string? Invalide(byte[] xml, string type, ReglagesBris reglages)
    {
        if (!Formalites.TryGetValue(type, out var f)) return $"Impossible de déterminer le nom du schema validateur à appliquer au Xml car le type formalité '{type}' n'est pas connu";
        var schema = f.Schema;
        if (schema is null)
        {
            // Un evenement sur le siege : le schema est celui du seul modele que le texte nomme, hors des liens.
            const string debut = "Impossible de déterminer le nom du schema validateur à appliquer au Xml";
            var texte = Encoding.UTF8.GetString(xml);
            var nommes = SyntheseBris.Sieges.Where(s => texte.Replace("/" + s.Noeud, "", StringComparison.Ordinal).Contains(s.Noeud, StringComparison.Ordinal)).ToList();
            if (nommes.Count == 0) return debut + " - Le fichier Xml ne contient aucun type de notification siège connu";
            if (nommes.Count > 1) return $"{debut} - Le fichier Xml contient plusieurs types de notification siège : {string.Join(",", nommes.Select(s => "SchemaValidateur" + s.Code["Is".Length..]))}";
            schema = $@"V3\BR-{nommes[0].Noeud}.xsd";
        }
        return MessagesExtelia.Valider(xml, Path.Combine(reglages.DossierSchemas, "Bris", schema)) is { } invalide ? $"Problème lors de la validation du schéma XML ({invalide})" : null;
    }

    // ================================================================================================= 2. INTEGRER

    private static readonly string[] CodesAIntegrer = [CodeRecu, CodeAccuse, CodeCompteRendu];

    public static async Task<bool> FluxAIntegrerAsync(SqlConnection commune, string greffe, CancellationToken ct)
    {
        foreach (var code in CodesAIntegrer)
            if (await FluxEntrants.FluxAIntegrerAsync(commune, code, greffe, ct)) return true;
        return false;
    }

    /// <summary>Integre tous les flux recus du greffe, un par un, chacun tout ou rien. Un flux refuse garde son erreur ; les autres passent.</summary>
    public static async Task<BilanRpva> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, ReglagesBris reglages, DistributeurNumeros numeros, Func<DateTime> maintenant, CancellationToken ct)
    {
        var (integres, erreurs, aDire) = (0, 0, new List<string>());
        foreach (var code in CodesAIntegrer)
            foreach (var flux in await FluxEntrants.AIntegrerAsync(commune, code, greffe, ct))
            {
                ct.ThrowIfCancellationRequested();
                var le = maintenant();
                (int? ligne, string? erreur, var reference) = (null, null, flux.Reference ?? "");
                await using (var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct))
                {
                    try
                    {
                        var geste = MessagesExtelia.Geste(baseGreffe, tx, le, numeros);
                        if (code != CodeRecu) await SaisinesTribunalDigital.AccuseAsync(commune, geste, flux, aDire, ct, CodeReponse, "BRIS");
                        else
                        {
                            (ligne, var suite) = await NotificationAsync(commune, geste, flux, reglages, ct);
                            reference += suite;
                        }
                        await tx.CommitAsync(ct);
                    }
                    catch (Exception e) when (e is SqlException or InvalidOperationException or InvalidDataException or XmlException or FormatException)
                    {
                        await tx.RollbackAsync(CancellationToken.None);
                        (ligne, erreur, reference) = (null, e.Message, flux.Reference ?? "");
                    }
                }
                await FluxEntrants.FinirFluxAsync(commune, flux.Id, erreur is null ? EtatsFluxEntrant.Integre : EtatsFluxEntrant.ErreurIntegration, ligne, reference, erreur, le, ct);
                if (erreur is null) integres++;
                else { erreurs++; aDire.Add($"{code}, flux entrant {flux.Id} : {erreur}"); }
            }
        return new BilanRpva(integres, erreurs, aDire);
    }

    /// <summary>IntegrerRig : le document en GED, l'affaire, la demande et la ligne BRIS_NOTIF. Rend cette ligne et la suite de la reference.</summary>
    private static async Task<(int Ligne, string Suite)> NotificationAsync(SqlConnection commune, GesteEnCours g, FluxEntrantAIntegrer flux, ReglagesBris reglages, CancellationToken ct)
    {
        var f = Lire<EnvoiBris>(flux.Flux ?? []).formalite ?? throw new InvalidOperationException("la formalité est absente du flux");
        var type = f.typeFormalite ?? "";
        if (await NotificationConnueAsync(g, f.messageId ?? "", ct) is var (connue, demandeConnue, guidConnu))
        {
            // Integree, mais l'etat du flux n'a pas pu etre note (panne entre les deux bases) : aucun autre flux ne porte cette ligne.
            await using var cmd = new SqlCommand("SELECT COUNT(*) FROM edi.FluxEntrant WHERE CodeEdi = @c AND CodeGreffe = @g AND Reference LIKE @r AND Id <> @f", commune);
            cmd.Parameters.AddWithValue("@c", CodeRecu);
            cmd.Parameters.AddWithValue("@g", flux.CodeGreffe);
            cmd.Parameters.AddWithValue("@r", $"IdBris={f.messageId};%");
            cmd.Parameters.AddWithValue("@f", flux.Id);
            if (Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 0 && demandeConnue is not null) return (connue, $";Demande={demandeConnue};GuidPDF={guidConnu}");
            throw new InvalidOperationException($"Greffe {flux.CodeGreffe} : L'identifiant Bris n°{f.messageId} a déjà été intégré dans la notification Bris d'id {connue}");
        }
        if (!Formalites.TryGetValue(type, out var formalite)) throw new InvalidOperationException($"Le type de formalité « {type} » n'est pas connu");
        var xml = flux.Pieces.FirstOrDefault(p => p.Type == "XML")?.Contenu ?? throw new InvalidOperationException("Le Xml BRIS est absent du flux");
        if (Invalide(xml, type, reglages) is { } illisible)
            throw new InvalidOperationException(formalite.PremiereVersion ? $"{type} ({illisible})" : "Impossible de désérialiser la notification BRIS : " + illisible);
        var doc = MessagesExtelia.Lire(xml);

        // La societe : son EUID donne le dossier, son nom celui de la demande quand le greffe n'a pas le dossier.
        var (nom, euid, complement) = ("", "", "");
        Dossier? dossier = null;
        byte[] pdf;
        if (formalite.PremiereVersion)
        {
            var racine = doc.DocumentElement!;
            if (type == "CHANGE_COMPANY_EUID") { euid = Texte(racine, "FormerCompanyEUID"); dossier = await DossierAsync(g, euid, ct); }
            else
                // Une fusion : la premiere societe absorbee que le greffe connait.
                foreach (XmlElement societe in racine.GetElementsByTagName(type == "BRANCH_DISCLOSURE" ? "DisclosureCompany" : "MergingCompany", "*"))
                {
                    (nom, euid) = (Texte(societe, "CompanyName"), Texte(societe, "CompanyEUID"));
                    if ((dossier = await DossierAsync(g, euid, ct)) is not null) break;
                }
            pdf = SyntheseBris.PdfPremiereVersion(doc, Path.Combine(reglages.DossierSchemas, "Bris", "BrisFromXMLPreformatPDF.xsl"));
        }
        else
        {
            var (recu, notification) = SyntheseBris.Notification(doc) ?? ("<type de formalité inconnu>", doc.DocumentElement!);
            if (recu != type) throw new InvalidOperationException($"Le type de formalité reçu '{recu}' ne correspond pas à celui indiqué dans le xml technique ENFOR '{type}'");
            var societe = SyntheseBris.E(notification, "CompanyData") ?? throw new InvalidOperationException($"La rubrique {Rubriques[type]} de la notification ne contient aucun donnée sur la société : CompanyData est introuvable ou vide");
            if (type != "UPDATE_PARENT_COMP") nom = SyntheseBris.E(societe, "Name")?.InnerText ?? "";
            else complement = SyntheseBris.ChangementSiege(notification)?.Siege.Libelle ?? "";
            euid = SyntheseBris.E(societe, "CompanyEUID")?.InnerText ?? "";
            dossier = await DossierAsync(g, euid, ct);
            pdf = DematComptesAnnuels.AssemblerPdf([.. flux.Pieces.Where(p => p.Type == "PDF").OrderByDescending(p => p.Nom, StringComparer.CurrentCulture).Select(p => p.Contenu)]);
        }

        var qui = string.IsNullOrEmpty(dossier?.Nom) ? nom : dossier.Nom;
        var titre = $"Notification BRIS - {formalite.Libelle}{(complement.Length > 0 ? " - " + complement : "")}{(string.IsNullOrWhiteSpace(qui) ? "" : " - " + qui)} - EUID : {euid}";
        var demande = await MessagesExtelia.DemandeAsync(g, "ARRIVEE", "Formalité BRIS via EDI", titre, "AUT", ct, "A");
        if (dossier is not null)
        {
            await g.EcrireAsync("UPDATE rcs.Demande SET NumeroIndicatif = @n WHERE Id = @d", ct, new SqlParameter("@n", dossier.NumeroGestion), new SqlParameter("@d", demande.Id));
            await DemandesRcs.LierAsync(g, demande.Id, ct, ("IdDossier", dossier.Id));
        }
        var piece = await ArchivageDepotsRecus.RangerPdfAsync(g, pdf, "DEPOT", formalite.PremiereVersion ? "Notification BRIS" : "Document de synthèse BRIS", f.messageId ?? "", demande.Id, dossier?.Id, g.Maintenant, ct);
        var ligne = await g.InsererAsync("v2.BRIS_NOTIF", "BRSNTF_ID_BRSNTF", new Dictionary<string, object?>
        {
            ["BRSNTF_DATE_CREATION"] = g.Maintenant, ["BRSNTF_ETAT_TRAITEMENT"] = EtatIntegre, ["BRSNTF_IDENTIFIANT_BRIS"] = f.messageId, ["BRSNTF_TYPE_FORMALITE"] = type,
            ["BRSNTF_GUID_BRIS_PDF"] = piece.Guid, ["BRSNTF_ID_DMND"] = demande.Id,
        }, ct);
        return (ligne, $";Demande={demande.Numero};GuidPDF={piece.Guid:D}");
    }

    private static readonly Dictionary<string, string> Rubriques = new()
    {
        ["REGISTER_BRANCH"] = "RegistrerBranchTemplate", ["UPDATE_BRANCH"] = "UpdateBranchTemplate", ["CLOSE_BRANCH"] = "CloseBranchTemplate", ["UPDATE_PARENT_COMP"] = "UpdateParentCompanyNotificationTemplat",
    };

    private static string Texte(XmlElement parent, string nom) => parent.GetElementsByTagName(nom, "*").OfType<XmlElement>().FirstOrDefault()?.InnerText ?? "";

    private static async Task<(int Id, string? Demande, string Guid)?> NotificationConnueAsync(GesteEnCours g, string identifiant, CancellationToken ct)
    {
        await using var r = await g.LireAsync("""
            SELECT TOP (1) n.BRSNTF_ID_BRSNTF, d.NumeroDemande, CONVERT(varchar(40), n.BRSNTF_GUID_BRIS_PDF) FROM v2.BRIS_NOTIF AS n WITH (UPDLOCK, HOLDLOCK) LEFT JOIN rcs.Demande AS d ON d.Id = n.BRSNTF_ID_DMND
            WHERE n.BRSNTF_IDENTIFIANT_BRIS = @i ORDER BY n.BRSNTF_ID_BRSNTF
            """, ct, new SqlParameter("@i", identifiant));
        return await r.ReadAsync(ct) ? (r.GetInt32(0), r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2).ToLowerInvariant()) : null;
    }

    private sealed record Dossier(int Id, string NumeroGestion, string Nom);

    /// <summary>_FindDossierFromEuid : par le SIREN d'un EUID francais, sinon par l'EUID d'une succursale ; aucun dossier quand il y en a plusieurs. RIG v2 comptait deux fois un dossier dont deux etablissements portent le meme EUID, et ne le retenait pas.</summary>
    private static async Task<Dossier?> DossierAsync(GesteEnCours g, string euid, CancellationToken ct)
    {
        if (euid.Length == 0) return null;
        var siren = Siren(euid);
        await using var r = await g.LireAsync($"""
            SELECT TOP (2) d.Id, RTRIM(d.NumeroGestion), (SELECT TOP (1) m.Denomination FROM rcs.InscritMoral AS m WHERE m.IdDossier = d.Id),
                (SELECT TOP (1) CONCAT(RTRIM(p.Civilite), ' ', RTRIM(p.Prenom), ' ', RTRIM(p.NomUsage)) FROM rcs.InscritPhysique AS p WHERE p.IdDossier = d.Id)
            FROM rcs.Dossier AS d {(siren is null ? "WHERE d.DateRadiation IS NULL AND EXISTS (SELECT 1 FROM rcs.Etablissement AS e WHERE e.IdDossier = d.Id AND e.EstSupprime = 0 AND e.Euid = @v)" : "WHERE d.Siren = @v")} AND d.Genre = 'Rcs' ORDER BY d.Id
            """, ct, new SqlParameter("@v", siren ?? euid));
        Dossier? seul = null;
        while (await r.ReadAsync(ct))
        {
            if (seul is not null) return null;
            string S(int i) => r.IsDBNull(i) ? "" : r.GetString(i);
            seul = new Dossier(r.GetInt32(0), S(1), S(3).Length > 0 ? S(3) : S(2));
        }
        return seul;
    }

    /// <summary>_GetSirenFomrEuid : « FR » puis un chiffre, et neuf caracteres apres le premier point.</summary>
    private static string? Siren(string euid)
        => euid.Length > 3 && euid.StartsWith("FR", StringComparison.Ordinal) && char.IsAsciiDigit(euid[2]) && euid[(euid.IndexOf('.', StringComparison.Ordinal) + 1)..] is { Length: 9 } s ? s : null;

    // ================================================================================================= 3. REPONDRE

    /// <summary>Une notification que le greffe a traitee (demande validee ou reservee) ou refusee, ou deja marquee par RIG v2.</summary>
    private const string Dues = """
        FROM v2.BRIS_NOTIF AS n LEFT JOIN rcs.Demande AS d ON d.Id = n.BRSNTF_ID_DMND
        WHERE n.BRSNTF_ETAT_TRAITEMENT = '2' OR (n.BRSNTF_ETAT_TRAITEMENT = '1' AND d.Etat IN ('V', 'R', 'O'))
        """;

    public static async Task<bool> ReponsesDuesAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"SELECT TOP (1) 1 {Dues}", baseGreffe);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    /// <summary>Prepare la reponse de chaque notification traitee : le flux, puis son fichier, depose et NON ENVOYE.</summary>
    public static async Task<IReadOnlyList<FichierRpva>> RepondreAsync(SqlConnection commune, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, SqlConnection baseGreffe, string greffe,
        ReglagesBris reglages, string dossierSortie, Func<DateTime> maintenant, CancellationToken ct)
    {
        var codes = reglages.Greffes.TryGetValue(greffe, out var c) ? c : throw new InvalidOperationException($"Le greffe {greffe} n'a pas ses codes Extelia (Echanges:Bris:{greffe}:CodeClient, CodeAbonne).");
        // Ce que l'etape de fin de RIG v2 ecrit (ULT_9BRISNOTIF) : le code, et le motif du refus de la demande.
        await using (var cmd = new SqlCommand($"""
            UPDATE n SET BRSNTF_ETAT_TRAITEMENT = '2', BRSNTF_CODE_ETAT_TRAITEMENT = CASE d.Etat WHEN 'O' THEN '{Rejet}' ELSE '{TraiteOk}' END,
                BRSNTF_MOTIF_REJET = CASE d.Etat WHEN 'O' THEN (SELECT TOP (1) m.Texte FROM rcs.Reclamation AS r JOIN rcs.ReclamationMotif AS m ON m.IdReclamation = r.Id WHERE r.IdDemande = d.Id ORDER BY r.Id DESC, m.Ordre) END
            FROM v2.BRIS_NOTIF AS n JOIN rcs.Demande AS d ON d.Id = n.BRSNTF_ID_DMND WHERE n.BRSNTF_ETAT_TRAITEMENT = '1' AND d.Etat IN ('V', 'R', 'O')
            """, baseGreffe)) await cmd.ExecuteNonQueryAsync(ct);
        var dues = new List<(int Id, string Identifiant, string Code, string Motif)>();
        await using (var cmd = new SqlCommand("SELECT BRSNTF_ID_BRSNTF, BRSNTF_IDENTIFIANT_BRIS, BRSNTF_CODE_ETAT_TRAITEMENT, BRSNTF_MOTIF_REJET FROM v2.BRIS_NOTIF WHERE BRSNTF_ETAT_TRAITEMENT = '2' ORDER BY BRSNTF_ID_BRSNTF", baseGreffe))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) dues.Add((r.GetInt32(0), r[1] as string ?? "", r[2] as string ?? "", r[3] as string ?? ""));

        var fichiers = new List<FichierRpva>();
        foreach (var n in dues)
        {
            ct.ThrowIfCancellationRequested();
            var le = maintenant();
            var octets = Reponse(n.Identifiant, n.Code, n.Motif, codes.CodeClient + codes.CodeAbonne, reglages.Destinataire, le);
            var erreur = MessagesExtelia.Valider(octets, Path.Combine(reglages.DossierSchemas, "Bris", "bris_refor.xsd")) is { } invalide ? $"BRIS, réponse à la notification {n.Id} : {invalide}" : null;
            var numero = erreur is null ? await DepotsInpi.GenererNumeroTransmissionAsync(ouvrirCommune, "BRIS", greffe, ct) : 0;
            await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
            var idFlux = await FluxSortants.EcrireAsync(commune, tx, CodeReponse, greffe, n.Id, erreur is null ? EtatsFluxSortant.Extrait : EtatsFluxSortant.ErreurExtraction, octets, "XML",
                FluxEntrants.Couper(Reference(n.Identifiant, n.Code, n.Motif), FluxEntrants.LongueurReference), erreur, le, ct);
            (int? idFichier, string? nom, string? chemin) = (null, null, null);
            if (erreur is null)
            {
                nom = DepotsInpi.NomExtelia(codes.CodeClient, codes.CodeAbonne, numero, le, "REFOR", -1, ReglagesBris.Plateforme, "xml");
                idFichier = await FluxSortants.InscrireFichierAsync(commune, tx, CodeReponse, "XML", reglages.IdfCft, le, ct);
                Directory.CreateDirectory(dossierSortie);
                chemin = Path.Combine(dossierSortie, nom);
                await FluxSortants.FinirFichierAsync(commune, tx, idFichier.Value, nom, octets, chemin, [idFlux], le, ct);
                await File.WriteAllBytesAsync(chemin, octets, ct);
            }
            // L'etat du greffe avant la validation de la base commune, comme AvocatsRpva : une panne ici ne laisse ni fichier inscrit ni notification « repondue ».
            await using (var maj = new SqlCommand($"UPDATE v2.BRIS_NOTIF SET BRSNTF_ETAT_TRAITEMENT = @e WHERE BRSNTF_ID_BRSNTF = @id AND BRSNTF_ETAT_TRAITEMENT = '{EtatTraite}'", baseGreffe))
            {
                maj.Parameters.AddWithValue("@e", erreur is null ? EtatEnvoye : EtatErreurEnvoi);
                maj.Parameters.AddWithValue("@id", n.Id);
                await maj.ExecuteNonQueryAsync(ct);
            }
            await tx.CommitAsync(ct);
            fichiers.Add(new FichierRpva(n.Id, idFlux, idFichier, nom, chemin, erreur));
        }
        return fichiers;
    }

    /// <summary>La reference de la reponse ; « MotifRejet » y porte le code et non le motif, comme dans RIG v2.</summary>
    internal static string Reference(string identifiant, string code, string motif) => $"IdentifiantBris={identifiant};CodeEtatTraitement={code}" + (motif.Length > 0 ? $";MotifRejet={code}" : "");

    /// <summary>BrisRefor : le XML de la reponse, le meme dans le flux et dans le fichier.</summary>
    internal static byte[] Reponse(string identifiant, string code, string motif, string emetteur, string destinataire, DateTime le) => Ecrire(new ReponseBris
    {
        version = ReglagesBris.VersionReponse, emetteur = emetteur, destinataire = destinataire, dateHeureGenerationXml = le.ToString("s", CultureInfo.InvariantCulture),
        formalite = new FormaliteReponseBris { messageId = identifiant, codeEtatTraitement = code, commentaireEtatTraitement = motif.Length > 0 ? motif : null },
    });

    // ================================================================================================= LES XML DE LA PLATEFORME

    // AmiSerialisation.SerializeObjetToMemoryStream(objet, true, true, true) : XmlSerializer, declaration, retraits, UTF-8 sans BOM.
    private static readonly XmlWriterSettings Ecriture = new() { Indent = true, Encoding = new UTF8Encoding(false), NewLineChars = "\r\n" };

    internal static byte[] Ecrire<T>(T message)
    {
        using var ms = new MemoryStream();
        using (var xw = XmlWriter.Create(ms, Ecriture)) new XmlSerializer(typeof(T)).Serialize(xw, message);
        // .NET Framework declare « xsd » avant « xsi », .NET l'inverse.
        const string xsi = " xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"", xsd = " xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"";
        return Ecriture.Encoding.GetBytes(Ecriture.Encoding.GetString(ms.ToArray()).Replace(xsi + xsd, xsd + xsi, StringComparison.Ordinal));
    }

    internal static T Lire<T>(byte[] octets)
    {
        using var lecteur = XmlReader.Create(new MemoryStream(octets), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return (T)new XmlSerializer(typeof(T)).Deserialize(lecteur)!;
    }
}

#pragma warning disable IDE1006, CS8618 // les noms du XML de la plateforme (EdiClassXSD\BRIS\bris_enfor.cs, bris_refor.cs)

[XmlRoot("BRIS_ENFOR")]
public class EnvoiBris
{
    [XmlElement(DataType = "token")] public string? version;
    [XmlElement(DataType = "token")] public string? emetteur;
    [XmlElement(DataType = "token")] public string? destinataire;
    public DateTime dateHeureGenerationXml;
    [XmlElement(DataType = "token")] public string? commentaire;
    public FormaliteBris? formalite;
}

public class FormaliteBris
{
    public GreffeBris? greffeDestinataire;
    [XmlElement(DataType = "normalizedString")] public string? messageId;
    [XmlElement(DataType = "token")] public string? typeFormalite;
    [XmlElement(DataType = "token")] public string? xmlBris;
    public PieceBris? pieceJointe;
}

public class GreffeBris
{
    [XmlElement(DataType = "token")] public string? codeEdi;
    [XmlElement(DataType = "token")] public string? codeGreffe;
    [XmlElement(DataType = "token")] public string? codeSes;
    [XmlElement(DataType = "token")] public string? libelleGreffe;
    [XmlElement(DataType = "token")] public string? commentaire;
}

public class PieceBris
{
    [XmlElement(DataType = "token")] public string? fichierPieceJointe;
    [XmlElement(DataType = "token")] public string? formatFichier;
    public string? nomFichier;
    public string? referenceFichier;
}

[XmlRoot("BRIS_REFOR")]
public class ReponseBris
{
    [XmlElement(DataType = "token")] public string? version;
    [XmlElement(DataType = "token")] public string? emetteur;
    [XmlElement(DataType = "token")] public string? destinataire;
    public string? dateHeureGenerationXml;
    [XmlElement(DataType = "token")] public string? commentaire;
    public FormaliteReponseBris? formalite;
}

public class FormaliteReponseBris
{
    [XmlElement(DataType = "normalizedString")] public string? messageId;
    [XmlElement(DataType = "token")] public string? codeEtatTraitement;
    [XmlElement(DataType = "token")] public string? commentaireEtatTraitement;
}

#pragma warning restore IDE1006, CS8618

/// <summary>
/// LES NOTIFICATIONS BRIS AU FIL DE LA JOURNEE. ETEINT PAR DEFAUT (« Echanges:Bris:Greffes » vide). A remplir pour l'allumer, depuis la base EDI de RIG v2 : Greffes, DossierReception, DossierSchemas
/// (la racine du partage des schemas : Bris\bris_enfor.xsd, Bris\V3, EdiFluxGenerique\argen.xsd), Destinataire (EXTELIA_PLATEFORME_TYPE, BRIS), IdfCft, et par greffe « 3801:CodeClient », « 3801:CodeAbonne ».
/// </summary>
public sealed class EchangeRegistresEuropeens(CatalogueGreffes catalogue, BaseRig commune, DistributeurNumeros numeros, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration,
                                              ILogger<EchangeRegistresEuropeens> log) : EchangeJudiciaire(catalogue, commune, numeros, journal, supervision, configuration, log)
{
    public const string NomTraitement = "echanges-bris";

    public override string Nom => NomTraitement;
    protected override string Section => "Bris";

    protected override IReadOnlyDictionary<string, TypeFichierInfogreffe> Accuses => new Dictionary<string, TypeFichierInfogreffe>
    {
        [RegistresEuropeens.CodeRecu] = new(RegistresEuropeens.CodeAccuse, "ARGEN", ReglagesBris.Plateforme, "ARGENBRIS", Exige("Destinataire")),
    };

    private ReglagesBris Reglages() => new(Exige("Destinataire"), Reglage("IdfCft"), Exige("DossierSchemas"), CodesGreffes());

    protected override bool EstDuGreffe(string nomFichier, string greffe)
        => MessagesExtelia.Decoder(nomFichier) is not { } n || (MessagesExtelia.Greffe(n, CodesGreffes()) is not { } g || string.Equals(g, greffe, StringComparison.OrdinalIgnoreCase));

    protected override Task<bool> AIntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => RegistresEuropeens.FluxAIntegrerAsync(commune, greffe, ct);
    protected override Task<bool> APreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct) => RegistresEuropeens.ReponsesDuesAsync(baseGreffe, ct);

    protected override Task<string?> RecevoirAsync(SqlConnection commune, string greffe, string nom, byte[] contenu, string chemin, CancellationToken ct)
        => RegistresEuropeens.RecevoirAsync(commune, Reglages(), nom, contenu, chemin, DateTime.Now, ct);

    protected override async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        var bilan = await RegistresEuropeens.IntegrerAsync(commune, baseGreffe, greffe, Reglages(), Numeros, () => DateTime.Now, ct);
        if (bilan.Integres > 0) Log.LogInformation("BRIS, greffe {Greffe} : {Integres} notifications et accusés intégrés", greffe, bilan.Integres);
        return bilan.ADire;
    }

    protected override async Task<IReadOnlyList<string>> PreparerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        var fichiers = await RegistresEuropeens.RepondreAsync(commune, Commune.OuvrirAsync, baseGreffe, greffe, Reglages(), DossierSortie, () => DateTime.Now, ct);
        foreach (var f in fichiers.Where(f => f.Chemin is not null)) Log.LogInformation("BRIS : {Nom} construit, déposé dans {Chemin}, non envoyé", f.Nom, f.Chemin);
        return [.. fichiers.Where(f => f.Erreur is not null).Select(f => f.Erreur!)];
    }
}
