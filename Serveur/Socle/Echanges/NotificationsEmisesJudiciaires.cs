using System.Globalization;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES NOTIFICATIONS JUDICIAIRES EMISES ET NOS REPONSES AUX LEURS (NotificationSESJUD et NotificationXmlSES de RIG v2, lot 31 du plan-9ec7f16d) :
///   - l'annonce d'un evenement de procedure au greffe d'un etablissement exterieur (PCL), ou de sa suppression (PCS) : une ligne NOTIFICATION_JUD_XML
///     « à envoyer », le Kbis du debiteur inscrit et les lettres faites pour ce greffe ;
///   - la reponse a la notification judiciaire d'un autre greffe : une ligne DEMAT_NOTIF PCL ou PCS « à envoyer », le Kbis, la facture et le courrier.
/// Meme passage, meme zip, meme numerotation et memes reglages que les notifications du registre (<see cref="NotificationsEmises"/>).
/// </summary>
public sealed partial class NotificationsEmises
{
    // eEtatTraitement de RIG v2 (ETAT_TRAITMENT.cs) : cloturee sans envoi (10), erreur d'envoi (8).
    private const string Cloturee = "10", ErreurEnvoi = "8";

    private static bool EstReponse(string codeEdi) => codeEdi is NotificationsReponses.Rcs or NotificationsReponses.Judiciaire;

    /// <summary>
    /// NotificationsPCAExtraire et NotificationReponsePCAExtraire. « Attend » est la notification d'origine, encore « à envoyer », d'une suppression :
    /// RIG v2 l'aurait marquee envoyee des l'extraction ; ici la suppression part si l'origine a deja son zip, sinon les deux se cloturent sans envoi.
    /// </summary>
    private const string JudiciairesAPreparer = """
        SELECT @jud, n.NTFJUDXML_ID_NTFJUDXML, CONVERT(int, NULL) FROM v2.NOTIFICATION_JUD_XML n JOIN v2.EVENEMENT_PROCEDURE e ON e.EVNPR_ID_EVNPR = n.NTFJUDXML_ID_EVNPR
            WHERE n.NTFJUDXML_ETAT_TRAITMENT = @etat AND (e.EVNPR_MOF_ENREGISTRE = 1 OR ((n.NTFJUDXML_TYPE_NOTIFICATION = 'PCS' OR n.NTFJUDXML_ID_NINSC IS NOT NULL)
                AND n.NTFJUDXML_ID_NTFJUDXML_SUPPR IS NULL AND n.NTFJUDXML_DATE_GENERATION < DATEADD(day, -1, @maintenant) AND e.EVNPR_DATE < CAST(@maintenant AS date)))
        UNION SELECT @jud, s.NTFJUDXML_ID_NTFJUDXML, CASE WHEN o.NTFJUDXML_ETAT_TRAITMENT = @etat THEN o.NTFJUDXML_ID_NTFJUDXML END
            FROM v2.NOTIFICATION_JUD_XML s JOIN v2.NOTIFICATION_JUD_XML o ON o.NTFJUDXML_ID_NTFJUDXML = s.NTFJUDXML_ID_NTFJUDXML_SUPPR
            WHERE s.NTFJUDXML_ETAT_TRAITMENT = @etat AND ISNULL(s.NTFJUDXML_DATE_SUPRESSION, s.NTFJUDXML_DATE_GENERATION) < DATEADD(day, -1, @maintenant)
        UNION SELECT @repjud, d.DMTNTF_ID_DMTNTF, NULL FROM v2.DEMAT_NOTIF d WHERE d.DMTNTF_ETAT_TRAITEMENT = @etat AND d.DMTNTF_TYPE_NOTIF IN ('PCL', 'PCS')
            AND (EXISTS (SELECT 1 FROM v2.EDI_MOF m JOIN v2.EVENEMENT_PROCEDURE e ON e.EVNPR_ID_EVNPR = m.EDIMOF_ID_EVEPRO WHERE m.EDIMOF_ID_DMTNTF = d.DMTNTF_ID_DMTNTF AND e.EVNPR_MOF_ENREGISTRE = 1)
              OR (d.DMTNTF_DATE_TRAITEMENT_RIG < DATEADD(day, -1, @maintenant) AND NOT EXISTS (SELECT 1 FROM v2.EDI_MOF m WHERE m.EDIMOF_ID_DMTNTF = d.DMTNTF_ID_DMTNTF))
              OR EXISTS (SELECT 1 FROM v2.DEMANDE x WHERE x.DMND_ID_DMND = d.DMTNTF_ID_DMND AND (x.DMND_ETAT_DEMANDE = 'O' OR x.DMND_CODE_PROSS = 'MOF_PC')))
        ORDER BY 1, 2
        """;

    /// <summary>
    /// Avant de preparer : une notification et sa suppression, aucune encore en zip, sont cloturees sans envoi (UpdateNotificationANePasExtraire) ; une reponse
    /// dont l'evenement de procedure a ete supprime ne partira jamais, elle passe en erreur (NotificationReponsePCAMettreEnErreur).
    /// </summary>
    private static async Task CloturerSansEnvoiAsync(SqlConnection greffe, SqlConnection commune, string codeGreffe, CancellationToken ct)
    {
        var prets = await PretsAsync(commune, codeGreffe, ct);
        var paires = await LireAsync(greffe, """
            SELECT s.NTFJUDXML_ID_NTFJUDXML AS Suppression, o.NTFJUDXML_ID_NTFJUDXML AS Origine FROM v2.NOTIFICATION_JUD_XML s JOIN v2.NOTIFICATION_JUD_XML o ON o.NTFJUDXML_ID_NTFJUDXML = s.NTFJUDXML_ID_NTFJUDXML_SUPPR
            WHERE s.NTFJUDXML_ETAT_TRAITMENT = @id AND o.NTFJUDXML_ETAT_TRAITMENT = @id
            """, AEnvoyer, ct);
        foreach (var p in paires.Where(p => !prets.Contains((NotificationsGreffes.Judiciaire, (int)p["Origine"]!))))
        {
            await using var cmd = new SqlCommand("""
                UPDATE v2.NOTIFICATION_JUD_XML SET NTFJUDXML_ETAT_TRAITMENT = @etat, NTFJUDXML_ERREUR = CASE WHEN NTFJUDXML_ID_NTFJUDXML = @s
                    THEN 'Suppression évènement non envoyé car la notification d''origine n''avait pas été envoyée par EDI' ELSE 'Non envoyée car évènement supprimé avant l''envoi par EDI' END
                WHERE NTFJUDXML_ID_NTFJUDXML IN (@s, @o)
                """, greffe);
            cmd.Parameters.AddWithValue("@etat", Cloturee);
            cmd.Parameters.AddWithValue("@s", p["Suppression"]);
            cmd.Parameters.AddWithValue("@o", p["Origine"]);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        await using var perdues = new SqlCommand("""
            UPDATE d SET DMTNTF_ETAT_TRAITEMENT = @erreur, DMTNTF_MOTIF_REJET = 'Impossible d''envoyer la réponse de la notification du greffe extérieur car l''évènement de procédure à été supprimé. Veuillez contacter Amitel'
            FROM v2.DEMAT_NOTIF d WHERE d.DMTNTF_ETAT_TRAITEMENT = @etat AND EXISTS (SELECT 1 FROM v2.EDI_MOF m LEFT JOIN v2.EVENEMENT_PROCEDURE e ON e.EVNPR_ID_EVNPR = m.EDIMOF_ID_EVEPRO
                WHERE m.EDIMOF_ID_DMTNTF = d.DMTNTF_ID_DMTNTF AND e.EVNPR_ID_EVNPR IS NULL)
            """, greffe);
        perdues.Parameters.AddWithValue("@erreur", ErreurEnvoi);
        perdues.Parameters.AddWithValue("@etat", AEnvoyer);
        await perdues.ExecuteNonQueryAsync(ct);
    }

    // ------------------------------------------------------------------------------------------------ LES PIECES

    /// <summary>NotificationPCExtraireRig : le Kbis si le debiteur est inscrit ici, puis chaque lettre faite pour le greffe notifie.</summary>
    private static async Task<List<Piece>> PiecesJudiciairesAsync(SqlConnection greffe, int id, Func<string, Task<byte[]?>> kbis, CancellationToken ct)
    {
        var n = (await LireAsync(greffe, """
            SELECT n.NTFJUDXML_ID_DSRCS, n.NTFJUDXML_CODE_GREFFE, d.DMND_ID_DMND, r.NumeroGestion FROM v2.NOTIFICATION_JUD_XML n LEFT JOIN v2.DEMANDE d ON d.DMND_ID_DMND = n.NTFJUDXML_ID_DMND
            LEFT JOIN rcs.Dossier r ON r.Id = n.NTFJUDXML_ID_DSRCS WHERE n.NTFJUDXML_ID_NTFJUDXML = @id
            """, id, ct)).Single();
        if (n["DMND_ID_DMND"] is not int demande) throw new InvalidDataException("la demande de la notification est introuvable.");
        var pieces = new List<Piece>();
        if (n["NTFJUDXML_ID_DSRCS"] is int) pieces.Add(await KbisAsync(n["NumeroGestion"] as string, kbis));
        pieces.AddRange(await LettresAuGreffeAsync(greffe, demande, n["NTFJUDXML_CODE_GREFFE"] as string ?? "", "NOT", "Lettre de notification", ct));
        return pieces;
    }

    /// <summary>NotificationPCReponseExtraireRig : rien si la demande est refusee ; sinon le Kbis, la facture et le courrier au greffe emetteur.</summary>
    private static async Task<List<Piece>> PiecesReponseJudiciaireAsync(SqlConnection greffe, int id, bool refusee, Func<string, Task<byte[]?>> kbis, CancellationToken ct)
    {
        var pieces = new List<Piece>();
        if (refusee) return pieces;
        var n = (await LireAsync(greffe, """
            SELECT d.DMND_ID_DMND, n.DMTNTF_CODE_GREFFE_EMETTEUR, CASE WHEN EXISTS (SELECT 1 FROM v2.FACTURE f WHERE f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE) THEN 1 ELSE 0 END AS Facturee
            FROM v2.DEMAT_NOTIF n JOIN v2.DEMANDE d ON d.DMND_ID_DMND = n.DMTNTF_ID_DMND WHERE n.DMTNTF_ID_DMTNTF = @id
            """, id, ct)).Single();
        var demande = (int)n["DMND_ID_DMND"]!;
        if ((await DebiteurRepondsAsync(greffe, id, ct)).Gestion is { } gestion) pieces.Add(await KbisAsync(gestion, kbis));
        if ((int)n["Facturee"]! == 1)
        {
            var facture = (await LireAsync(greffe, "SELECT TOP (1) DMNED_NUM_DOCUMENT_EDITION FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMND = @id AND DMNED_CODE_PROCESSUS = 'FACT' ORDER BY DMNED_ID_DMNED", demande, ct)).FirstOrDefault()
                ?? throw new InvalidDataException("la demande est facturée, mais sa facture n'est pas à éditer.");
            pieces.Add(new("FA", "Facture", await PdfAsync(greffe, facture["DMNED_NUM_DOCUMENT_EDITION"] as string, "Facture", ct)));
        }
        pieces.AddRange(await LettresAuGreffeAsync(greffe, demande, NotificationsGreffes.GreffeEchange(n["DMTNTF_CODE_GREFFE_EMETTEUR"] as string ?? ""), "CO", "Courrier au greffe", ct));
        return pieces;
    }

    private static async Task<Piece> KbisAsync(string? gestion, Func<string, Task<byte[]?>> kbis)
        => new("KB", "Kbis", await kbis(gestion ?? throw new InvalidDataException("le dossier du débiteur est introuvable : pas de Kbis.")) ?? throw new InvalidDataException("le Kbis ne se compose pas."));

    // Les editions de la demande dont le destinataire est l'etablissement exterieur (« ETSEXT ») de ce greffe. Aucune : ce n'est pas une erreur. Pas finie : on attend.
    private static async Task<List<Piece>> LettresAuGreffeAsync(SqlConnection greffe, int demande, string codeGreffe, string type, string libelle, CancellationToken ct)
    {
        var pieces = new List<Piece>();
        foreach (var e in await LireAsync(greffe, $"""
            SELECT DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_NUM_DOCUMENT_EDITION FROM v2.DEMANDE_EDITION
            WHERE DMNED_ID_DMND = @id AND DMNED_CODE_ENTITE_DESTINATAIRE = 'ETSEXT' AND DMNED_VALEUR_ID_DESTINATAIRE = '{codeGreffe.Replace("'", "''")}' ORDER BY DMNED_ID_DMNED
            """, demande, ct))
        {
            if (e["DMNED_PHASE_TRAITEMENT"] is not ("E" or "P" or "PT")) throw new InvalidDataException($"l'édition {e["DMNED_ID_DMNED"]} n'est pas prête à être envoyée.");
            pieces.Add(new(type, libelle, await PdfAsync(greffe, e["DMNED_NUM_DOCUMENT_EDITION"] as string, libelle, ct)));
        }
        return pieces;
    }

    private static async Task<byte[]> PdfAsync(SqlConnection greffe, string? numero, string libelle, CancellationToken ct)
        => await DonneesEdition.FichierGedAsync(greffe, null, numero, ct) is { } pdf && FichierGed.Type(pdf) == "application/pdf" ? pdf : throw new InvalidDataException($"{libelle} : le document n'est pas encore produit en PDF.");

    // ------------------------------------------------------------------------------------------------ LA NOTIFICATION

    /// <summary>NotificationXmlSES.AddNotificationJUD : la notification <paramref name="id"/>, identifiee par son flux <paramref name="flux"/>.</summary>
    internal static async Task<(XElement Xml, string Reference)> NotificationJudiciaireAsync(SqlConnection greffe, string codeGreffe, int id, int flux, IReadOnlyList<(string Type, string Nom)> pieces, CancellationToken ct)
    {
        var n = (await LireAsync(greffe, """
            SELECT n.*, p.PRCLL_ID_PRCLL, p.PRCLL_NUM_PC, p.PRCLL_FORFAIT_FACTURE, COALESCE(p.PRCLL_DATE_RETABL_PROF, p.PRCLL_DATE_SAUVEGARDE, p.PRCLL_DATE_TRAITEMENT_SORTIE_CRISE, p.PRCLL_DATE_OUVERTURE) AS DateReference,
                e.EVNPR_ID_EVNPR, e.EVNPR_DATE, d.DMND_NUM_DEMANDE, c.R_CODEEVEPRO_VALEUR AS Evenement, c.R_CODEEVEPRO_NOTIF_GREFFE_EXTERIEUR AS ANotifier, c.R_CODEEVEPRO_AVEC_BODACC AS AvecBodacc,
                c.R_CODEEVEPRO_CODE_MENTION AS CodeMention, ce.R_CODEEVEPRO_VALEUR AS EvenementProcedure,
                CASE WHEN EXISTS (SELECT 1 FROM v2.ETABLISSEMENT_PC x WHERE x.ETBPC_ID_PRCLL = p.PRCLL_ID_PRCLL AND x.ETBPC_CODE_GREFFE = n.NTFJUDXML_CODE_GREFFE AND x.ETBPC_CODE_GREFFE <> @greffe AND x.ETBPC_TYPE_ADRESSE IS NOT NULL) THEN 1 ELSE 0 END AS AvecEtablissement
            FROM v2.NOTIFICATION_JUD_XML n LEFT JOIN v2.PROCEDURE_COLLECTIVE p ON p.PRCLL_ID_PRCLL = n.NTFJUDXML_ID_PRCLL LEFT JOIN v2.EVENEMENT_PROCEDURE e ON e.EVNPR_ID_EVNPR = n.NTFJUDXML_ID_EVNPR
            LEFT JOIN v2.DEMANDE d ON d.DMND_ID_DMND = n.NTFJUDXML_ID_DMND
            OUTER APPLY (SELECT TOP (1) * FROM v2.CODE_EVE_PRO k WHERE k.R_CODEEVEPRO_VALEUR IN (n.NTFJUDXML_CODE_EVE_PRO, CASE WHEN n.NTFJUDXML_CODE_EVE_PRO LIKE '%NI' THEN LEFT(n.NTFJUDXML_CODE_EVE_PRO, LEN(n.NTFJUDXML_CODE_EVE_PRO) - 2) + 'PP' END)
                ORDER BY CASE WHEN k.R_CODEEVEPRO_VALEUR = n.NTFJUDXML_CODE_EVE_PRO THEN 1 ELSE 0 END) c
            OUTER APPLY (SELECT TOP (1) k.R_CODEEVEPRO_VALEUR FROM v2.CODE_EVE_PRO k WHERE k.R_CODEEVEPRO_VALEUR IN (e.EVNPR_CODE_EVE_PRO, CASE WHEN e.EVNPR_CODE_EVE_PRO LIKE '%NI' THEN LEFT(e.EVNPR_CODE_EVE_PRO, LEN(e.EVNPR_CODE_EVE_PRO) - 2) + 'PP' END)
                ORDER BY CASE WHEN k.R_CODEEVEPRO_VALEUR = e.EVNPR_CODE_EVE_PRO THEN 1 ELSE 0 END) ce
            WHERE n.NTFJUDXML_ID_NTFJUDXML = @id
            """.Replace("@greffe", $"'{codeGreffe.Replace("'", "''")}'"), id, ct)).FirstOrDefault() ?? throw new InvalidDataException("la notification est introuvable.");
        bool Oui(string c) => n[c] is true;
        var destinataire = NotificationsGreffes.GreffeEchange((string)n["NTFJUDXML_CODE_GREFFE"]!);
        if (n["PRCLL_ID_PRCLL"] is null) throw new InvalidDataException("aucune procédure collective associée.");
        if (n["DMND_NUM_DEMANDE"] is not string demande) throw new InvalidDataException("la demande de la notification est introuvable.");
        var avecEvenement = n["NTFJUDXML_ID_EVNPR"] is not null;
        if (avecEvenement && n["EVNPR_ID_EVNPR"] is null) throw new InvalidDataException("l'évènement de procédure n'existe plus.");
        if ((int)n["AvecEtablissement"]! == 0) throw new InvalidDataException($"la procédure n'a pas d'établissement au greffe {n["NTFJUDXML_CODE_GREFFE"]}.");
        if (n["Evenement"] is not string evenement) throw new InvalidDataException("la notification n'a pas de type d'évènement connu.");
        if (avecEvenement && n["EvenementProcedure"] as string != evenement) throw new InvalidDataException("le type d'évènement de la notification n'est plus celui de la procédure.");
        if (n["DateReference"] is not DateTime reference) throw new InvalidDataException("la procédure collective n'a pas de date d'ouverture.");
        string? mention = null;
        if (avecEvenement)
        {
            if (!Oui("ANotifier")) throw new InvalidDataException($"l'évènement {evenement} ne se notifie pas à un autre greffe.");
            var code = n["CodeMention"] is string { Length: > 0 } c ? c : "OBSPC";
            mention = (await LireAsync(greffe, "SELECT CodeInfogreffe FROM rcs.TypeMention WHERE Code = @id", code, ct)).FirstOrDefault()?["CodeInfogreffe"] is string { Length: > 0 } m ? m
                : throw new InvalidDataException($"la mention {code} n'a pas de code Infogreffe.");
        }
        var le = Jour((DateTime)(avecEvenement ? n["EVNPR_DATE"] : n["NTFJUDXML_DATE_GENERATION"])!);
        var (debiteur, siren) = await DebiteurAsync(greffe, n["NTFJUDXML_ID_DSRCS"] as int?, n["NTFJUDXML_ID_NINSC"] as int?, n["NTFJUDXML_ID_AFFPA"] as int?, ct);
        var xml = new XElement("notification", new XElement("identificationNotification", new XElement("codeGreffeEmetteur", codeGreffe), new XElement("identifiant", flux), new XElement("codeGreffeDestinataire", destinataire)),
            new XElement("referenceFormalite", n["PRCLL_NUM_PC"] ?? ""), new XElement("typeDestinataire", n["NTFJUDXML_TYPE_DESTINATAIRE"]), new XElement("dateFormalite", le),
            new XElement("typeNotification", new XElement("evenement", n["NTFJUDXML_TYPE_NOTIFICATION"]), new XElement("dateEffet", le)),
            debiteur, mention is null ? null : new XElement("typeMention", mention),
            new XElement("typePcl", reference < new DateTime(1986, 1, 1) ? "LOI85" : Oui("PRCLL_FORFAIT_FACTURE") ? "FORFAIT" : "ACTE"),
            new XElement("texteMention", n["NTFJUDXML_TEXTE_NARRATIF"] ?? ""), Oui("AvecBodacc") ? new XElement("publicationJal", "") : null,
            Si("commentaire", n["NTFJUDXML_COMMENTAIRE"] as string, 500), Joints(pieces));
        return (xml, new ParametresV2().Fixer("GreffeDesti", destinataire).Fixer("TypeNotif", n["NTFJUDXML_TYPE_NOTIFICATION"] as string)
            .Fixer("IdGroupNotif", Convert.ToString(n["NTFJUDXML_ID_EVNPR"] ?? n["NTFJUDXML_ID_EVNPR_SUPPR"] ?? 0, CultureInfo.InvariantCulture)).Fixer("PC", n["PRCLL_NUM_PC"] as string ?? "")
            .Fixer("Demande", demande).Fixer("Siren", siren).ToString());
    }

    /// <summary>NotificationXmlSES._GetDossier : le debiteur, inscrit au registre ou non.</summary>
    private static async Task<(XElement Xml, string Siren)> DebiteurAsync(SqlConnection greffe, int? dossier, int? nonInscrit, int? patrimoine, CancellationToken ct)
    {
        var d = (dossier is { } idDossier ? await LireAsync(greffe, """
            SELECT r.Id AS IdDossier, r.NumeroGestion AS Numero, r.Siren, r.EstEirl, CONVERT(bit, CASE WHEN m.IdDossier IS NULL THEN 0 ELSE 1 END) AS EstMorale, ISNULL(m.Denomination, '') AS Denomination, m.Sigle, m.FormeJuridique,
                p.Patronyme, p.Prenoms, p.Prenom AS NomUsage, p.Pseudonyme, 1 AS Inscrit
            FROM rcs.Dossier r LEFT JOIN rcs.InscritMoral m ON m.IdDossier = r.Id LEFT JOIN rcs.InscritPhysique p ON p.IdDossier = r.Id WHERE r.Id = @id
            """, idDossier, ct) : nonInscrit is { } idNonInscrit ? await LireAsync(greffe, """
            SELECT IdDossier, Numero, Siren, CONVERT(bit, 0) AS EstEirl, EstMorale, Denomination, Sigle, FormeJuridique, Patronyme, Prenoms, NomUsage, NULL AS Pseudonyme, 0 AS Inscrit FROM rcs.NonInscrit WHERE Id = @id
            """, idNonInscrit, ct) : []).FirstOrDefault() ?? throw new InvalidDataException("aucun dossier ni non-inscrit associé.");
        var (id, numero, inscrit) = ((int)d["IdDossier"]!, d["Numero"], (int)d["Inscrit"]! == 1);
        // RIG v2 lit le patrimoine affecte de tout dossier, et refuse s'il ne sait pas lequel prendre.
        var patrimoines = inscrit ? await LireAsync(greffe, $"SELECT * FROM rcs.PatrimoineAffecte WHERE IdDossier = @id {(patrimoine is { } choisi ? $"AND ISNULL(IdV2, Id) = {choisi}" : "")} ORDER BY DateDepotInitial, Id", id, ct) : [];
        if (patrimoines.Count > 1) throw new InvalidDataException($"le dossier {numero} a plusieurs patrimoines affectés : lequel notifier ?");
        if (d["Siren"] is not string { Length: > 0 } siren) throw new InvalidDataException($"le dossier {numero} n'a pas de SIREN.");
        async Task<XElement> Adresse(string balise, string sql) => await AdresseAsync(greffe, balise, (await LireAsync(greffe, sql, id, ct)).FirstOrDefault()?["IdAdresse"], ct)
            ?? throw new InvalidDataException($"le dossier {numero} n'a pas d'adresse.");
        var xml = new XElement("dossier", new XElement("siren", siren));
        if (d["EstMorale"] is true)
        {
            var forme = (await LireAsync(greffe, "SELECT CodeInfogreffe FROM ref.FormeJuridique WHERE Code = @id", d["FormeJuridique"] ?? "", ct)).FirstOrDefault() ?? throw new InvalidDataException($"le dossier {numero} n'a pas de forme juridique.");
            xml.Add(new XElement("personneMorale", new XElement("denomination", d["Denomination"] ?? ""), Si("sigle", d["Sigle"] as string), new XElement("formeJuridique", forme["CodeInfogreffe"] ?? ""),
                await Adresse("adresseSiege", $"SELECT TOP (1) IdAdresse FROM rcs.Etablissement WHERE TypeAdresse IN ('SPM', 'HRM'{(inscrit ? "" : ", 'NQS'")}) AND EstSupprime = 0 AND IdDossier = @id{(inscrit ? "" : " ORDER BY Id DESC")}")));
            return (xml, siren);
        }
        if (d["Patronyme"] is null && inscrit) throw new InvalidDataException($"le dossier {numero} n'a pas d'inscrit.");
        if (!inscrit && string.IsNullOrEmpty(d["Prenoms"] as string)) throw new InvalidDataException($"le non-inscrit {numero} n'a pas de prénom.");
        // Pour un inscrit, RIG v2 ecrit son PRENOM usuel dans « nomUsage » (NotificationXmlSES.cs:414) : defaut reproduit, l'autre greffe le lit ainsi depuis toujours.
        xml.Add(new XElement("personnePhysique", new XElement("nom", d["Patronyme"] ?? ""), new XElement("prenoms", d["Prenoms"] ?? ""), Si("nomUsage", d["NomUsage"] as string),
            Si("pseudonyme", d["Pseudonyme"] as string), await Adresse("adresseEtablissement", $"""
                SELECT TOP (1) IdAdresse FROM rcs.Etablissement WHERE TypeAdresse IN ('EPP', 'EPM', 'ESM', 'APA', 'EC', {(inscrit ? "'SPM'" : "'NQ'")}) AND EstSupprime = 0
                AND (CodeGreffe IS NULL OR CodeGreffe = (SELECT CodeGreffePourAdresse FROM ref.InformationGreffe)) AND IdDossier = @id
                ORDER BY CASE WHEN TypeAdresse IN ('EPP', 'EPM', 'ESM', 'APA') THEN 1 WHEN TypeAdresse = 'EC' THEN 2 ELSE 3 END, Ordre
                """),
            d["EstEirl"] is true && patrimoines.SingleOrDefault() is { } eirl ? await EirlAsync(greffe, eirl, numero, ct) : null));
        return (xml, siren);
    }

    private static async Task<XElement> EirlAsync(SqlConnection greffe, Dictionary<string, object?> p, object? numero, CancellationToken ct)
    {
        var lieu = p["LieuRegistre"] is string { Length: 4 } code && (await LireAsync(greffe, "SELECT Code FROM ref.Greffe WHERE Code = @id", code, ct)).Count > 0 ? code : null;
        return new XElement("eirl", new XElement("denomination", p["Denomination"] ?? throw new InvalidDataException($"le patrimoine affecté du dossier {numero} n'a pas de dénomination.")), lieu is null ? null : new XElement("codeGreffe", lieu),
            p["DateDepotInitial"] is DateTime depot ? new XElement("dateDepot", Jour(depot)) : null, Si("numeroDepot", p["NumeroDepotInitial"] as string));
    }

    // ------------------------------------------------------------------------------------------------ LA REPONSE

    /// <summary>
    /// Le debiteur dont la reponse porte le Kbis : le dossier de la mention d'office nee de la notification, sinon celui de la demande, sinon celui de la procedure
    /// de la demande (« 2P »), tant qu'elle n'est pas etendue a un autre debiteur. Un non-inscrit n'a que son SIREN.
    /// </summary>
    private static async Task<(string? Gestion, string? Siren)> DebiteurRepondsAsync(SqlConnection greffe, int id, CancellationToken ct)
    {
        var mentions = await LireAsync(greffe, "SELECT EDIMOF_NUM_GESTION FROM v2.EDI_MOF WHERE EDIMOF_ID_DMTNTF = @id", id, ct);
        if (mentions.Count > 1) throw new InvalidDataException("plusieurs mentions d'office viennent de cette notification : quel dossier répondre ?");
        var gestion = mentions.SingleOrDefault()?["EDIMOF_NUM_GESTION"] as string;
        if (string.IsNullOrEmpty(gestion))
        {
            var d = (await LireAsync(greffe, """
                SELECT r.NumeroGestion, p.PRCLL_ID_PRCLL, p.PRCLL_NUM_PC, pr.NumeroGestion AS GestionPc, ni.Id AS NonInscrit, ni.Siren AS SirenNonInscrit, (SELECT COUNT(*) FROM v2.DEBITEUR_AUTRE a WHERE a.DBTAT_ID_PRCLL = p.PRCLL_ID_PRCLL) AS Autres
                FROM v2.DEMAT_NOTIF n JOIN v2.DEMANDE d ON d.DMND_ID_DMND = n.DMTNTF_ID_DMND LEFT JOIN rcs.Dossier r ON r.Id = d.DMND_ID_DSRCS
                OUTER APPLY (SELECT TOP (1) DSSDM_VALEUR_SEQUENCEUR AS Pc FROM v2.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = d.DMND_ID_DMND AND DSSDM_CODE_SEQUENCEUR = '2P' ORDER BY DSSDM_ID_DSSDM) s
                LEFT JOIN v2.PROCEDURE_COLLECTIVE p ON p.PRCLL_ID_PRCLL = TRY_CONVERT(int, s.Pc) LEFT JOIN rcs.Dossier pr ON pr.Id = p.PRCLL_ID_DSRCS LEFT JOIN rcs.NonInscrit ni ON ni.Id = p.PRCLL_ID_NINSC
                WHERE n.DMTNTF_ID_DMTNTF = @id
                """, id, ct)).FirstOrDefault() ?? throw new InvalidDataException("la demande de la notification est introuvable.");
            gestion = d["NumeroGestion"] as string;
            if (gestion is null)
            {
                if (d["PRCLL_ID_PRCLL"] is null) throw new InvalidDataException("ni dossier ni procédure collective associés à la demande.");
                if ((int)d["Autres"]! > 0) throw new InvalidDataException($"la procédure {d["PRCLL_NUM_PC"]} a d'autres débiteurs : lequel répondre ?");
                if (d["GestionPc"] is string pc) gestion = pc;
                else return d["NonInscrit"] is not null ? (null, d["SirenNonInscrit"] as string) : throw new InvalidDataException($"la procédure {d["PRCLL_NUM_PC"]} n'a ni dossier ni non-inscrit.");
            }
        }
        var siren = (await LireAsync(greffe, "SELECT Siren FROM rcs.Dossier WHERE NumeroGestion = @id", gestion, ct)).FirstOrDefault() ?? throw new InvalidDataException($"le dossier {gestion} est introuvable.");
        return (gestion, siren["Siren"] as string);
    }

    /// <summary>La reponse a une notification judiciaire : meme XML qu'au registre, et la reference en clair de RIG v2.</summary>
    internal static async Task<(XElement Xml, string Reference)> ReponseJudiciaireAsync(SqlConnection greffe, SqlConnection commune, SqlTransaction? tx, string codeGreffe, int id, bool refusee,
        IReadOnlyList<(string Type, string Nom)> pieces, CancellationToken ct)
    {
        var (xml, _) = await ReponseAsync(greffe, commune, tx, codeGreffe, id, refusee, pieces, ct, NotificationsGreffes.Judiciaire);
        var n = (await LireAsync(greffe, "SELECT n.*, d.DMND_NOM FROM v2.DEMAT_NOTIF n JOIN v2.DEMANDE d ON d.DMND_ID_DMND = n.DMTNTF_ID_DMND WHERE n.DMTNTF_ID_DMTNTF = @id", id, ct)).Single();
        var siren = refusee ? null : (await DebiteurRepondsAsync(greffe, id, ct)).Siren;
        return (xml, $"Greffe Destinataire : {NotificationsGreffes.GreffeEchange(n["DMTNTF_CODE_GREFFE_EMETTEUR"] as string ?? "")} / Type notif : {n["DMTNTF_TYPE_NOTIF"]} / Identifiant : {n["DMTNTF_IDENTIFIANT"]}"
            + $" / {(n["DMND_NOM"] as string ?? "").Replace("Notification ", "")} / Référence : {n["DMTNTF_REFERENCE_FORMALITE"]}{(refusee ? " / Notif refusée" : "")}{(string.IsNullOrEmpty(siren) ? "" : " / Siren : " + siren)}");
    }
}
