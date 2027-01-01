namespace RigV3.Bancs;

/// <summary>
/// LES NOTIFICATIONS AUX AUTRES GREFFES DANS UN JEU (lot 8 du plan-ed72ac5b, 01/01/2027 ; EDI-030), sous les noms et les types de RIG v2, a lire comme a ecrire : celles du registre, les judiciaires, ce
/// qu'annonce une notification du registre, et leurs types. Leur numero est l'Identifiant de la table neuve : une notification du registre et une judiciaire peuvent avoir le meme. Un type, un greffe ou un
/// code d'evenement absent de sa liste y entre. L'action ou la procedure se pose AVANT sa notification ; un autre lien vers une ligne absente reste vide.
/// </summary>
internal static partial class LiensDuJeu
{
    private static (string V2, string Vue)[] LesNotifications =>
    [
        ("v2.TYPE_NOTIFICATION_RCS_XML", "jeu.NotificationObjetV2"), ("v2.NOTIFICATION_RCS_XML", "jeu.NotificationRegistreV2"), ("v2.NOTIFICATION_JUD_XML", "jeu.NotificationJudiciaireV2"),
    ];

    private static (string, string, string, string) SiPresent(string v2, string v3, string table) => (v2, $"f.{v3}", v3, $"(SELECT x.Id FROM {table} AS x WHERE x.Id = i.{v2})");

    private static string TypesEtGreffes(string prefixe) => $"""
        INSERT INTO edi.TypeNotification (Code, EstActif) SELECT DISTINCT RTRIM(i.{prefixe}TYPE_NOTIFICATION), 0 FROM inserted AS i WHERE NOT EXISTS (SELECT 1 FROM edi.TypeNotification AS t WHERE t.Code = RTRIM(i.{prefixe}TYPE_NOTIFICATION));
        INSERT INTO ref.Greffe (Code) SELECT DISTINCT i.{prefixe}CODE_GREFFE FROM inserted AS i WHERE NOT EXISTS (SELECT 1 FROM ref.Greffe AS g WHERE g.Code = i.{prefixe}CODE_GREFFE);
        """;

    private const string Supprimee = "(SELECT x.Id FROM edi.NotificationGreffe AS x WHERE x.Domaine = N'Judiciaire' AND x.Identifiant = i.NTFJUDXML_ID_NTFJUDXML_SUPPR)";

    private static string NumeroDuDossier(string genre, string colonne) => $"(SELECT d.{colonne} FROM rcs.Dossier AS d WHERE d.Id = f.IdDossier AND d.Genre = N'{genre}')";

    private static readonly Sous[] Notifications =
    [
        new("NotificationRegistreV2", "NotificationGreffe", "f.Domaine = N'Rcs'", "NTFXML_ID_NTFXML",
        [
            Valeur("NTFXML_ID_ACTRC", "IdAction"), Texte("NTFXML_TYPE_NOTIFICATION", "TypeNotification", "varchar(3)"), Texte("NTFXML_CODE_GREFFE", "CodeGreffe", "varchar(4)"), Texte("NTFXML_TYPE_DESTINATAIRE", "TypeDestinataire", "varchar(3)"),
            Texte("NTFXML_ETAT_TRAITMENT", "Etat", "varchar(2)"), Moment("NTFXML_DATE_GENERATION", "CreeLe"), Moment("NTFXML_DATE_ENVOI", "EnvoyeeLe"), Moment("NTFXML_DATE_RECEPTION", "RecueLe"), Moment("NTFXML_DATE_TRAITEMENT", "TraiteeLe"),
            ("NTFXML_TEXTE_MENTION", "CAST(f.Texte AS varchar(max))", "Texte", "i.NTFXML_TEXTE_MENTION"), Texte("NTFXML_LIBELLE_REJET", "Motif", "varchar(200)"),
            ("NTFXML_ID_ENCMT", "CASE f.Reglement WHEN N'AReglerEdi' THEN 0 WHEN N'Rejetee' THEN -1 WHEN N'Supprimee' THEN 1 WHEN N'Reglee' THEN f.IdEncaissement END", "Reglement",
                "CASE WHEN i.NTFXML_ID_ENCMT IS NULL THEN N'ARegler' WHEN i.NTFXML_ID_ENCMT = 0 THEN N'AReglerEdi' WHEN i.NTFXML_ID_ENCMT < 0 THEN N'Rejetee' WHEN i.NTFXML_ID_ENCMT = 1 THEN N'Supprimee' ELSE N'Reglee' END"),
        ], [("Domaine", "N'Rcs'"), ("IdEncaissement", "(SELECT e.Id FROM fac.Encaissement AS e WHERE e.Id = i.NTFXML_ID_ENCMT AND i.NTFXML_ID_ENCMT > 1)")], TypesEtGreffes("NTFXML_")) { Numero = "Identifiant" },

        new("NotificationJudiciaireV2", "NotificationGreffe", "f.Domaine = N'Judiciaire'", "NTFJUDXML_ID_NTFJUDXML",
        [
            SiPresent("NTFJUDXML_ID_DMND", "IdDemande", "rcs.Demande"), SiPresent("NTFJUDXML_ID_EVNPR", "IdEvenement", "pcol.Evenement"), Valeur("NTFJUDXML_ID_PRCLL", "IdProcedure"),
            ("NTFJUDXML_ID_DSRCS", NumeroDuDossier("Rcs", "Id"), "IdDossier", """
                COALESCE((SELECT d.Id FROM rcs.Dossier AS d WHERE d.Genre = N'Rcs' AND d.Id = i.NTFJUDXML_ID_DSRCS),
                    (SELECT MIN(d.Id) FROM rcs.Dossier AS d WHERE d.Genre = N'NonInscrit' AND d.NumeroNonInscrit = i.NTFJUDXML_ID_NINSC))
                """),
            Texte("NTFJUDXML_CODE_GREFFE", "CodeGreffe", "varchar(4)"), Texte("NTFJUDXML_TYPE_NOTIFICATION", "TypeNotification", "varchar(3)"), Texte("NTFJUDXML_TYPE_DESTINATAIRE", "TypeDestinataire", "varchar(3)"),
            Texte("NTFJUDXML_CODE_EVE_PRO", "TypeEvenement", "varchar(10)"), ("NTFJUDXML_TEXTE_NARRATIF", "CAST(f.Texte AS varchar(max))", "Texte", "i.NTFJUDXML_TEXTE_NARRATIF"), Texte("NTFJUDXML_COMMENTAIRE", "Commentaire"),
            Texte("NTFJUDXML_ETAT_TRAITMENT", "Etat", "varchar(5)"), Moment("NTFJUDXML_DATE_GENERATION", "CreeLe"), Moment("NTFJUDXML_DATE_ENVOI", "EnvoyeeLe"), Moment("NTFJUDXML_DATE_RECEPTION", "RecueLe"), Moment("NTFJUDXML_DATE_TRAITEMENT", "TraiteeLe"),
            Texte("NTFJUDXML_ERREUR", "Motif", "varchar(200)"), Texte("NTFJUDXML_AUTEUR_SUPPRESSION", "SupprimeePar", "varchar(100)"), Moment("NTFJUDXML_DATE_SUPRESSION", "SupprimeeLe"), Valeur("NTFJUDXML_ID_EVNPR_SUPPR", "NumeroEvenementSupprime"),
            ("NTFJUDXML_ID_NTFJUDXML_SUPPR", "(SELECT x.Identifiant FROM edi.NotificationGreffe AS x WHERE x.Id = f.IdNotificationSupprimee)", "IdNotificationSupprimee", Supprimee),
        ], [("Domaine", "N'Judiciaire'")], TypesEtGreffes("NTFJUDXML_") + TypesDEvenement("NTFJUDXML_CODE_EVE_PRO"), $", {NumeroDuDossier("NonInscrit", "NumeroNonInscrit")} AS NTFJUDXML_ID_NINSC, CAST(NULL AS int) AS NTFJUDXML_ID_AFFPA")
        {
            Numero = "Identifiant",
            // Une suppression posee en meme temps que celle qu'elle annule.
            Apres = $"UPDATE f SET IdNotificationSupprimee = {Supprimee} FROM edi.NotificationGreffe AS f JOIN #poses AS i ON f.Domaine = N'Judiciaire' AND f.Identifiant = i.NTFJUDXML_ID_NTFJUDXML WHERE i.NTFJUDXML_ID_NTFJUDXML_SUPPR IS NOT NULL;",
        },

        new("NotificationObjetV2", "NotificationObjet", "1 = 1", "TYPNXL_ID_TYPNXL",
        [
            ("TYPNXL_ID_NTFXML", "(SELECT x.Identifiant FROM edi.NotificationGreffe AS x WHERE x.Id = f.IdNotificationGreffe)", "IdNotificationGreffe", "(SELECT x.Id FROM edi.NotificationGreffe AS x WHERE x.Domaine = N'Rcs' AND x.Identifiant = i.TYPNXL_ID_NTFXML)"),
            Texte("TYPNXL_TYPE_NOTIFICATION_EDI", "Evenement", "varchar(3)"), Moment("TYPNXL_DATE_EFFET", "DateEffet"), Texte("NTFXML_TYPE_ETABLISSEMENT", "TypeEtablissement", "varchar(1)"), Texte("TYPNXL_SORT_ACTIVITE", "SortActivite", "varchar(1)"),
            Texte("TYPNXL_GREFFE_ETAB_ORIGINE", "GreffeOrigine", "varchar(4)"), SiPresent("TYPNXL_ID_ADRBS_ETAB_ORIGINE", "IdAdresseOrigine", "rcs.Adresse"),
        ], [], "INSERT INTO ref.Greffe (Code) SELECT DISTINCT i.TYPNXL_GREFFE_ETAB_ORIGINE FROM inserted AS i WHERE i.TYPNXL_GREFFE_ETAB_ORIGINE <> '' AND NOT EXISTS (SELECT 1 FROM ref.Greffe AS g WHERE g.Code = i.TYPNXL_GREFFE_ETAB_ORIGINE);"),
    ];
}
