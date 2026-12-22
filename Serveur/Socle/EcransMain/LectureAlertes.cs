using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>Une alerte et ce qu'elle compte : « SELECT COUNT(*) » suivi de <paramref name="Depuis"/>.</summary>
/// <param name="Code">DESCRIPTION_ALERTE.DESCALRT_ID, le code de CatalogueAlertes.Types (Metier/AlertesGreffe.cs).</param>
public sealed record RequeteAlerte(int Code, string Depuis)
{
    /// <summary>Les seuls greffes où RIG v2 montre cette alerte (DESCALRT_GREFFE) ; vide : tous.</summary>
    public string[] Greffes { get; init; } = [];
}

/// <summary>
/// Les comptes de l'accueil : combien de dossiers attendent sous chaque alerte du greffe. LECTURE SEULE (LectureV2).
///
/// SOURCE (ancien RIG) : le service d'alertes compte « SELECT COUNT(*) AS NB » suivi de COMMUN_RIG.dbo.DESCRIPTION_ALERTE.
/// DESCALRT_REQUETE_SQL_COMPTEUR (Outils\Exe\SERVICES\ServiceAlertes\METIER\GestionnaireAlertes\GestionnaireAlertes.cs:397-402), lu le
/// 17/12/2026. Ces textes sont gardés tels quels dans tests/EcransMainBaseCheck/Jeux/alertes-rigv2.json ; chaque requête d'ici est la
/// sienne, aux noms de la base V3 (Serveur/Recopie/FichesV3.cs), et « EcransMainBaseCheck.exe alertes-copie » les compare sur la copie.
///
/// GREFFES : DESCALRT_GREFFE (codes séparés par « ; », vide = tous) limite une alerte, et RIG v2 ne la montre pas ailleurs (:243-253).
///
/// PAS COMPTÉES ICI : 30 (« XXXX »), 35 et 216 (« 1234 »). Aucun greffe ne porte ces codes, elles sont éteintes partout. 216 a d'ailleurs la
/// requête de 270, et 35 contient 279 : les compter ferait payer deux fois le même dossier dans le total.
///
/// DOMAINE : 33, 251 et 252 ne gardent que les traitements du registre, par soc.Fonction.Domaine (PROCF_DOMAINE, SOC-024). RIG v2 lit un
/// domaine vide comme 1, « non défini » : ni lui ni un traitement absent du catalogue n'est compté.
///
/// PANNES : chaque requête a <see cref="Delai"/>, toutes ensemble <see cref="DelaiTotal"/>. Celle qui échoue ou traîne rend un compte
/// null, et les suivantes sont lues quand même.
///
/// INDEX : chaque colonne que ces requêtes cherchent ou joignent hors clé primaire a son index dans la base V3, posé à la fin du transfert
/// (Serveur/Recopie/IndexDesLectures.cs, qui nomme pour chacun ses alertes). Une requête qui lit une colonne neuve l'y ajoute : sans lui, elle
/// parcourt la table entière sur la base d'un greffe, ce que la copie de dev (200 lignes par table) ne montre pas.
/// </summary>
public static class LectureAlertes
{
    /// <summary>L'accueil attend une réponse trente secondes (ClientServeur). Sur RIG_DEV entier, les requêtes de RIG v2 prennent 5,9 s avec ses
    /// index et 34 s en parcours complet forcé (17/12/2026). La base V3 a, depuis le lot 8 du plan-000b8029, les index que ces requêtes demandent
    /// (IndexDesLectures.cs) : à froid, au volume de RIG_DEV, toutes les alertes de 3801 en 2,7 s, la plus longue (212) en 0,6 s ; sans eux, 22,3 s,
    /// et 25 s avec 9 alertes non comptées sur une base aux lignes moins bien réparties (« EcransMainBaseCheck.exe volume », 18/12/2026,
    /// recopie.md « Les index des lectures »).</summary>
    public static readonly TimeSpan Delai = TimeSpan.FromSeconds(12), DelaiTotal = TimeSpan.FromSeconds(25);

    /// <summary>L'essai du guichet d'arrivée numérisé (235, 236, 243, 245).</summary>
    private static readonly string[] GreffesArrivee = ["9995", "9999", "9871"];

    /// <summary>CATEGORIE, le type d'une demande : DMND_ID_CTGR garde le numéro de RIG v2, rec.TypeDemande a les siens
    /// (TypesDemande.cs) ; la correspondance passe de l'un à l'autre.</summary>
    private const string TypeDeLaDemande = """
        INNER JOIN (SELECT c.IdV2, t.Reference, a.Reference AS Activite
                    FROM rec.Correspondance AS c
                    INNER JOIN rec.TypeDemande AS t ON t.Id = TRY_CONVERT(int, c.IdV3)
                    LEFT JOIN rec.TypeDemande AS a ON a.Id = t.IdActivite
                    WHERE c.TableV2 = N'CATEGORIE' AND c.TableV3 = N'rec.TypeDemande') AS genre ON genre.IdV2 = CONVERT(nvarchar(200), d.DMND_ID_CTGR)
        """;

    private const string FormaliteImr = "(genre.Activite IN ('IMMAT', 'MODIF', 'RADIA', 'RADINS') OR genre.Reference IN ('IMMAT', 'MODIF', 'RADIA', 'RADINS'))";

    /// <summary>La demande est arrivée par le guichet, et une de ses pièces au moins est dans la GED.</summary>
    private const string LiasseNumerisee = """
        EXISTS (SELECT 1 FROM v2.DEMAT_LIASSE_CFE AS l INNER JOIN v2.DEMAT_CREFO_PJ AS p ON p.DMCOPJ_ID_DMTLCF = l.DMTLCF_ID_DMTLCF
                WHERE l.DMTLCF_ID_DMND = d.DMND_ID_DMND AND l.DMTLCF_ORIGINE = 'ARRIVEE' AND p.DMCOPJ_GUID_GED_RIG IS NOT NULL)
        """;

    /// <summary>La dernière relance de la demande : une réponse du déclarant (MAJFO_SENS = 'E') compte à partir d'elle.</summary>
    private const string DerniereRelance = """
        (SELECT MAX(EVATDT_DATE_TRAITEMENT) FROM v2.EVENEMENT_ATTENDU INNER JOIN v2.EVENEMENT_ATTENDU_DETAIL ON EVATDT_ID_EVNAT = EVNAT_ID_EVNAT
         WHERE EVNAT_ID_DMND = d.DMND_ID_DMND)
        """;

    /// <summary>Les dossiers et leurs mentions : une ligne par mention, comme dans RIG v2. Les inscrits n'y filtrent rien, mais un dossier
    /// qui en a deux y compte deux fois : leurs jointures restent.</summary>
    private const string DossiersEtMentions = """
        FROM v2.INSCRIT_PM RIGHT OUTER JOIN rec.DossierRcs AS s ON INSPM_ID_DSRCS = s.Id
        LEFT OUTER JOIN v2.MENTION_OBSERVATION ON MNTOB_ID_DSRCS = s.Id LEFT OUTER JOIN v2.INSCRIT_PP ON INSPP_ID_DSRCS = s.Id
        """;

    /// <summary>Les dépôts d'actes du guichet unique (émetteur J0001), reconnus à la première lettre de leur liaison.</summary>
    private static string DepotInpi(char lettre) => $"""
        FROM v2.DEMANDE AS d
        WHERE EXISTS (SELECT 1 FROM v2.DEMAT_DAS WHERE DMTDAS_ID_DMND = d.DMND_ID_DMND AND DMTDAS_CODE_EMETTEUR = 'J0001')
          AND d.DMND_ETAT_DEMANDE IN ('A', 'Q') AND d.DMND_NUM_LIAISON LIKE '{lettre}%'
        """;

    /// <summary>Les alertes comptées, dans l'ordre du catalogue de l'accueil.</summary>
    public static readonly RequeteAlerte[] Requetes =
    [
        // ---- Arrivées
        new(243, $"""
            FROM v2.DEMANDE AS d {TypeDeLaDemande}
            WHERE d.DMND_ETAT_DEMANDE IN ('Q', 'A')
              AND EXISTS (SELECT 1 FROM v2.DEMAT_LIASSE_CFE WHERE DMTLCF_ID_DMND = d.DMND_ID_DMND AND DMTLCF_ORIGINE = 'ARRIVEE')
              AND NOT EXISTS (SELECT 1 FROM v2.DEMAT_LIASSE_CFE INNER JOIN v2.DEMAT_CREFO_PJ ON DMCOPJ_ID_DMTLCF = DMTLCF_ID_DMTLCF WHERE DMTLCF_ID_DMND = d.DMND_ID_DMND)
            """) { Greffes = GreffesArrivee },
        new(236, """
            FROM v2.DEMANDE AS d
            WHERE d.DMND_ETAT_DEMANDE = 'Q' AND EXISTS (SELECT 1 FROM v2.DEMAT_DAS INNER JOIN v2.DEMAT_CREFO_PJ ON DMCOPJ_ID_DMTDAS = DMTDAS_ID_DMTDAS
                WHERE DMTDAS_ID_DMND = d.DMND_ID_DMND AND DMTDAS_CODE_EMETTEUR = 'ARRIVEE' AND DMCOPJ_GUID_GED_RIG IS NOT NULL)
            """) { Greffes = GreffesArrivee },
        // Une ligne par motif pas encore survenu des événements attendus qui ont reçu une réponse, comme dans RIG v2.
        new(245, $"""
            FROM v2.DEMANDE AS d {TypeDeLaDemande}
            INNER JOIN v2.EVENEMENT_ATTENDU ON EVNAT_ID_DMND = d.DMND_ID_DMND INNER JOIN v2.MOTIF_EVENEMENT ON MTFEV_ID_EVNAT = EVNAT_ID_EVNAT
            WHERE d.DMND_ETAT_DEMANDE = 'N' AND MTFEV_ETAT_SURVENU = 0 AND {LiasseNumerisee} AND {FormaliteImr}
              AND EXISTS (SELECT 1 FROM v2.EVENEMENT_ATTENDU_DETAIL WHERE EVATDT_ID_EVNAT = EVNAT_ID_EVNAT AND EVATDT_DATE_RECEPTION IS NOT NULL)
            """) { Greffes = GreffesArrivee },
        new(235, $"FROM v2.DEMANDE AS d {TypeDeLaDemande} WHERE d.DMND_ETAT_DEMANDE IN ('Q', 'A') AND {LiasseNumerisee} AND {FormaliteImr}") { Greffes = GreffesArrivee },

        // ---- Formalités
        new(270, """
            FROM v2.DEMANDE AS d
            WHERE d.DMND_ETAT_DEMANDE IN ('A', 'Q') AND EXISTS (SELECT 1 FROM v2.DEMAT_LIASSE_CFE WHERE DMTLCF_ID_DMND = d.DMND_ID_DMND AND DMTLCF_NUM_LIAISON_EMETTEUR LIKE 'J%')
            """),
        new(282, DepotInpi('B')),
        new(217, $"""
            FROM v2.DEMANDE AS d
            WHERE d.DMND_ETAT_DEMANDE IN ('W', 'I', 'N') AND EXISTS (SELECT 1 FROM v2.DEMAT_MAJFO INNER JOIN v2.DEMAT_LIASSE_CFE
                    ON DMTLCF_ID_DMTLCF = MAJFO_ID_DMTLCF AND DMTLCF_ID_DMND_PJ IS NULL AND DMTLCF_NUM_LIAISON_EMETTEUR LIKE 'J%'
                WHERE MAJFO_ID_DMND = d.DMND_ID_DMND AND MAJFO_SENS = 'E' AND MAJFO_DATE_CREATION >= {DerniereRelance})
            """),
        // Payées sur le site du greffe : le registre seul (2 exactement), une fois par demande.
        new(251, """
            FROM v2.DEMANDE AS d LEFT OUTER JOIN soc.Fonction AS f ON f.Code = d.DMND_CODE_PROSS
            WHERE d.DMND_ETAT_DEMANDE IN ('W', 'I', 'N') AND ISNULL(f.Domaine, 1) = 2
              AND EXISTS (SELECT 1 FROM v2.TRANSACTION_BANQUE WHERE TRSCT_ID_DMND = d.DMND_ID_DMND AND TRSCT_RESULTAT_TRSCT = N'00000')
            """),
        // La dernière ligne du rapport général finie il y a plus de quinze jours : une fois par demande, même si deux lignes ont cette heure.
        new(33, """
            FROM v2.DEMANDE AS d INNER JOIN soc.Fonction AS f ON f.Code = d.DMND_CODE_PROSS
            WHERE d.DMND_ETAT_DEMANDE = 'N' AND (ISNULL(f.Domaine, 1) & 2) > 0
              AND (SELECT MAX(LRPGN_HEURE_FIN) FROM v2.LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = d.DMND_ID_DMND) < DATEADD(DAY, -15, CONVERT(date, GETDATE()))
            """),
        new(231, """
            FROM v2.AVISIR INNER JOIN rec.DossierRcs AS s ON s.Siren = AVSIR_SIREN
            WHERE AVSIR_DATERECU >= '2020-01-01' AND AVSIR_EVENEMENT LIKE '%90P%' AND AVSIR_INHIBE_EVENEMENT = 0
              AND s.DateRadiation IS NULL AND s.TypeRcs <> 'AC' AND s.DateImmatriculation < AVSIR_DATERECU
            """),
        new(165, $"""
            {DossiersEtMentions}
            WHERE s.DateRadiation IS NULL AND MNTOB_CODE_MENTION IN ('AAAAC', 'ASCS') AND MNTOB_DIFFUSABLE = 1
              AND (MNTOB_DATE_MENTION < DATEADD(D, -25, CONVERT(date, GETDATE())) OR MNTOB_DATE_MENTION IS NULL)
            """),

        // ---- Notifications
        new(37, "FROM v2.DEMANDE INNER JOIN v2.DEMAT_NOTIF ON DMND_ID_DMND = DMTNTF_ID_DMND WHERE DMND_ETAT_DEMANDE IN ('Q', 'A')"),
        new(63, "FROM v2.NOTIFICATION_RCS_XML WHERE NTFXML_ETAT_TRAITMENT IN ('5', '8', '9')"),
        new(191, "FROM v2.DEMANDE INNER JOIN v2.BRIS_NOTIF ON DMND_ID_DMND = BRSNTF_ID_DMND WHERE BRSNTF_ETAT_TRAITEMENT = '1' AND DMND_ETAT_DEMANDE IN ('Q', 'A')"),

        // ---- DAS (dépôts d'actes)
        new(261, DepotInpi('A')),
        new(181, $"""
            FROM v2.DEMANDE AS d
            WHERE d.DMND_ETAT_DEMANDE IN ('W', 'I', 'N') AND EXISTS (SELECT 1 FROM v2.DEMAT_MAJFO INNER JOIN v2.DEMAT_DAS ON DMTDAS_ID_DMTDAS = MAJFO_ID_DMTDAS
                WHERE MAJFO_ID_DMND = d.DMND_ID_DMND AND MAJFO_SENS = 'E' AND MAJFO_DATE_CREATION >= {DerniereRelance})
            """),
        new(190, "FROM v2.ACTE_DEPOSE WHERE ACTDP_CMDWEB_FLUX_ID IS NOT NULL"),
        new(213, """
            FROM v2.DEPOT_RCS INNER JOIN v2.CATEGORIE_DEPOT ON R_CATEGORIED_VALEUR = DPTRC_CATEGORIE_DEPOT AND ISNULL(R_CATEGORIED_COMPTES_ANNUEL, 0) = 0
            INNER JOIN v2.ACTE_DEPOSE ON ACTDP_ID_DPTRC = DPTRC_ID_DPTRC INNER JOIN rec.ActionRegistre AS r ON r.IdDepot = DPTRC_ID_DPTRC
            WHERE DPTRC_DATE BETWEEN '2014-01-01' AND DATEADD(DAY, -2, CONVERT(date, GETDATE())) AND ACTDP_GUID_VIDIGED IS NULL AND ACTDP_SANS_DOCUMENT = 0
            """),

        // ---- DCA (comptes annuels)
        new(36, "FROM v2.DEMANDE WHERE DMND_ETAT_DEMANDE = 'Q' AND DMND_CODE_PROSS = 'DCADEMAT'"),
        new(59, $"""
            FROM v2.DEMANDE AS d
            WHERE d.DMND_ETAT_DEMANDE IN ('W', 'I', 'N') AND EXISTS (SELECT 1 FROM v2.DEMAT_MAJFO_DCA WHERE MAJFO_ID_DMND = d.DMND_ID_DMND AND MAJFO_SENS = 'E'
                AND CAST(SWITCHOFFSET(CAST(MAJFO_DATE_CREATION AS datetime2) AT TIME ZONE 'Romance Standard Time', DATEPART(TZOFFSET, SYSDATETIMEOFFSET())) AS datetime) >= {DerniereRelance})
            """),
        new(55, """
            FROM rec.DossierRcs AS s LEFT OUTER JOIN v2.INSCRIT_PM ON INSPM_ID_DSRCS = s.Id LEFT OUTER JOIN v2.INSCRIT_PP ON INSPP_ID_DSRCS = s.Id
            INNER JOIN rec.ActionRegistre AS r ON r.IdDossier = s.Id INNER JOIN v2.DEPOT_RCS ON DPTRC_ID_DPTRC = r.IdDepot
            INNER JOIN v2.ACTE_DEPOSE ON ACTDP_ID_DPTRC = DPTRC_ID_DPTRC INNER JOIN v2.EXERCICE ON EXRCC_ID_EXRCC = DPTRC_ID_EXRCC
            WHERE ACTDP_SAISIE_BILAN_CODEREJET IN ('3', '7', '10', '16', '17', 'C7', 'D7', 'E7')
              AND CONVERT(date, ACTDP_SAISIE_BILAN_DATESAISIETERMINEE) >= CONVERT(datetime, (SELECT Valeur FROM soc.Reglage WHERE Code = 'VDCAREJ_DATE_DEBUT'), 101)
            """),
        // La vue ViewDcaEnAnomalie de RIG v2 (OBJECT_DEFINITION sur la copie de RIG_DEV, lu le 17/12/2026), une fois par dossier et numéro de dépôt : le bilan
        // manque ou n'est pas numérisé ; la déclaration de confidentialité, le compte de résultat, le bilan simplifié ou la déclaration de présentation
        // simplifiée manque, n'est pas numérisé, ou est en trop. Une pièce absente n'a pas de document : les deux premiers cas se lisent ensemble.
        new(212, """
            FROM (SELECT DISTINCT s.Id, d.DPTRC_NUM_DEPOT
                  FROM rec.DossierRcs AS s
                  INNER JOIN rec.ActionRegistre AS r ON r.IdDossier = s.Id
                  INNER JOIN v2.DEPOT_RCS AS d ON d.DPTRC_ID_DPTRC = r.IdDepot AND d.DPTRC_NUM_DEPOT_REMPLACE IS NULL
                  INNER JOIN v2.EXERCICE ON EXRCC_ID_EXRCC = d.DPTRC_ID_EXRCC
                  INNER JOIN v2.CATEGORIE_DEPOT ON R_CATEGORIED_VALEUR = d.DPTRC_CATEGORIE_DEPOT AND R_CATEGORIED_COMPTES_ANNUEL = 1
                  LEFT JOIN v2.ACTE_DEPOSE AS bilan ON bilan.ACTDP_ID_DPTRC = d.DPTRC_ID_DPTRC AND bilan.ACTDP_ABREGE_PIECE IN ('BILA', 'DAPCPT', 'DCEIRLAG', 'DCEIRLRM')
                  LEFT JOIN v2.ACTE_DEPOSE AS confi ON confi.ACTDP_ID_DPTRC = d.DPTRC_ID_DPTRC AND confi.ACTDP_ABREGE_PIECE = 'CONFI'
                  LEFT JOIN v2.ACTE_DEPOSE AS resul ON resul.ACTDP_ID_DPTRC = d.DPTRC_ID_DPTRC AND resul.ACTDP_ABREGE_PIECE = 'RESUL'
                  LEFT JOIN v2.ACTE_DEPOSE AS bilas ON bilas.ACTDP_ID_DPTRC = d.DPTRC_ID_DPTRC AND bilas.ACTDP_ABREGE_PIECE = 'BILAS'
                  LEFT JOIN v2.ACTE_DEPOSE AS simpl ON simpl.ACTDP_ID_DPTRC = d.DPTRC_ID_DPTRC AND simpl.ACTDP_ABREGE_PIECE = 'SIMPL'
                  WHERE d.DPTRC_DATE BETWEEN '2014-01-01' AND DATEADD(DAY, -2, CONVERT(date, GETDATE()))
                    AND EXISTS (SELECT 1 FROM v2.ACTE_DEPOSE AS avec WHERE avec.ACTDP_ID_DPTRC = d.DPTRC_ID_DPTRC AND avec.ACTDP_SANS_DOCUMENT = 0)
                    AND (bilan.ACTDP_GUID_VIDIGED IS NULL
                         OR ((d.DPTRC_DIFFUSABILITE_CONFIDENTIELLE = 1 OR d.DPTRC_RESULTAT_CONFIDENTIEL = 1) AND confi.ACTDP_GUID_VIDIGED IS NULL)
                         OR (d.DPTRC_DIFFUSABILITE_CONFIDENTIELLE = 0 AND d.DPTRC_RESULTAT_CONFIDENTIEL = 0 AND confi.ACTDP_ID_ACDPS IS NOT NULL)
                         OR (d.DPTRC_RESULTAT_CONFIDENTIEL = 1 AND resul.ACTDP_GUID_VIDIGED IS NULL)
                         OR (d.DPTRC_RESULTAT_CONFIDENTIEL = 0 AND resul.ACTDP_ID_ACDPS IS NOT NULL)
                         OR (d.DPTRC_PRESENTATION_SIMPLIFIEE = 1 AND (bilas.ACTDP_GUID_VIDIGED IS NULL OR simpl.ACTDP_GUID_VIDIGED IS NULL))
                         OR (d.DPTRC_PRESENTATION_SIMPLIFIEE = 0 AND (bilas.ACTDP_ID_ACDPS IS NOT NULL OR simpl.ACTDP_ID_ACDPS IS NOT NULL)))) AS anomalies
            """),

        // ---- Corrections
        new(185, """
            FROM v2.ACTE_DEPOSE INNER JOIN v2.DEPOT_RCS ON ACTDP_ID_DPTRC = DPTRC_ID_DPTRC
            INNER JOIN rec.ActionRegistre AS r ON r.IdDepot = DPTRC_ID_DPTRC INNER JOIN rec.DossierRcs AS s ON s.Id = r.IdDossier
            WHERE ACTDP_EDI_INFOGREFFE_Etat_GEIDE = '9'
            """),
        new(31, "FROM v2.BODACC WHERE BDCCR_ETAT_BODACC = '9' AND BDCCR_ID_EVNPR IS NULL"),
        new(32, "FROM v2.KBIS_XML WHERE KBIS_LIBELLE_ERREUR IS NOT NULL AND KBIS_IS_LAST = 1 AND KBIS_CATEGORIE_ERREUR <> 'I' AND KBIS_CATEGORIE_ERREUR <> 'H'"),
        new(127, """
            FROM v2.BODACC INNER JOIN v2.TYPE_BODACC ON BDCCR_TYPE_BODACC = R_TYPEBODACC_VALEUR
            WHERE BDCCR_CONTROLE_QUALITE IS NOT NULL AND BDCCR_CONTROLE_QUALITE_VERIFIE = 0 AND BDCCR_DATE_PUBLICITE >= CONVERT(datetime, '2008-01-01 00:00:00', 102)
              AND BDCCR_DATE_PUBLICITE <= CONVERT(datetime, CAST(CAST(GETDATE() AS date) AS varchar) + ' 23:59:59', 102)
              AND R_TYPEBODACC_BORDEREAU IN ('AP', 'ANU', 'AU', 'B', 'BR', 'C')
            """),
        new(223, "FROM v2.DEMANDE WHERE DMND_ETAT_DEMANDE = 'Q' AND DMND_CODE_PROSS = 'REPRIPM' AND EXISTS (SELECT 1 FROM v2.RBE_DATA AS b WHERE b.idDmnd = DMND_ID_DMND)"),

        // ---- Surveillances
        new(279, $"""
            {DossiersEtMentions}
            INNER JOIN rec.ActionRegistre AS r ON r.Id = MNTOB_ID_ACTRC INNER JOIN v2.PASSAGE_CFE ON PSSGC_ID_PSSCF = r.IdPassageCfe
            WHERE s.DateRadiation IS NULL AND MNTOB_CODE_MENTION IN ('AIRM', 'ASCS2') AND MNTOB_DIFFUSABLE = 1
              AND (MNTOB_DATE_MENTION < DATEADD(D, -30, CONVERT(date, GETDATE())) OR MNTOB_DATE_MENTION IS NULL)
            """),
        new(210, """
            FROM v2.DIVERGENCE INNER JOIN rec.DossierRcs AS s ON s.Id = DIVER_ID_DSRCS
            WHERE s.DateRadiation IS NULL AND DIVER_STATUS = 0
              AND DIVER_DATE_CREATION < DATEADD(mm, CONVERT(int, (SELECT Valeur FROM soc.Reglage WHERE Code = 'CWMOIS')), CAST(GETDATE() AS date))
            """) { Greffes = ["9999"] },

        // ---- Divers
        // Les demandes interrompues d'un traitement que le menu de RIG v2 range dans l'onglet RCS.
        new(38, """
            FROM v2.DEMANDE AS d
            WHERE d.DMND_ETAT_DEMANDE = 'I' AND EXISTS (SELECT 1 FROM soc.Fonction AS fo
                INNER JOIN ref.MenuSousMenuProcessus AS msp ON msp.CodeProcessus = fo.Code INNER JOIN ref.MenuSousMenu AS ms ON ms.Code = msp.CodeSousMenu
                INNER JOIN ref.MenuOngletSousMenu AS mos ON mos.CodeSousMenu = ms.Code INNER JOIN ref.MenuOnglet AS mo ON mo.Code = mos.CodeOnglet
                WHERE fo.Code = d.DMND_CODE_PROSS AND mo.Code = 'RCS')
            """),
        // Un par courriel en erreur : jamais parti, ou parti puis relancé sans être à renvoyer.
        new(252, """
            FROM v2.DEMANDE_EDITION_EMAIL INNER JOIN v2.DEMANDE_EDITION ON DMNED_ID_DMNED = DMEEE_ID_DMNED
            LEFT OUTER JOIN v2.DEMANDE ON DMND_ID_DMND = DMNED_ID_DMND LEFT OUTER JOIN soc.Fonction AS f ON f.Code = DMND_CODE_PROSS
            WHERE (ISNULL(f.Domaine, 1) & 2) > 0 AND DMEEE_ERREUR IS NOT NULL AND DMNED_PHASE_TRAITEMENT IN ('P', 'E')
              AND ((DMEEE_DATE_ENVOI IS NULL AND DMNED_ID_EMAIL_ENVOYE IS NULL)
                   OR (DMEEE_DATE_ENVOI IS NOT NULL AND EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION_EMAIL_RETRY WHERE DMEER_ID_DMEEE = DMEEE_ID_DMEEE AND DMEER_DATE_ENVOI IS NULL AND DMEER_IS_A_RENVOYER = 0)))
            """)
    ];

    /// <summary>Le compte de chaque alerte que montre le greffe <paramref name="greffe"/>. <paramref name="rate"/> reçoit une alerte restée sans compte, et pourquoi.</summary>
    public static async Task<AlertesLues> LireAsync(SqlConnection baseGreffe, string greffe, CancellationToken ct, Action<int, Exception>? rate = null)
    {
        using var ensemble = CancellationTokenSource.CreateLinkedTokenSource(ct);
        ensemble.CancelAfter(DelaiTotal);
        var comptes = new List<CompteAlerte>();
        foreach (var r in Requetes.Where(r => r.Greffes.Length == 0 || r.Greffes.Contains(greffe, StringComparer.Ordinal)))
        {
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(ensemble.Token);
            limite.CancelAfter(Delai);
            int? nombre = null;
            try { nombre = await CompterAsync(baseGreffe, r.Depuis, limite.Token); }
            // Une requête manquée n'emporte pas les autres ; une connexion perdue, si : l'accueil dit alors que la base ne répond pas.
            catch (Exception e) when (e is SqlException or OperationCanceledException && !ct.IsCancellationRequested && baseGreffe.State == ConnectionState.Open) { rate?.Invoke(r.Code, e); }
            comptes.Add(new CompteAlerte(r.Code, nombre));
        }
        return new AlertesLues([.. comptes]) { CalculesLe = DateTime.UtcNow };
    }

    /// <summary>Ce que compte la requête <paramref name="depuis"/> (<see cref="RequeteAlerte.Depuis"/>).</summary>
    public static async Task<int> CompterAsync(SqlConnection baseGreffe, string depuis, CancellationToken ct)
        => Convert.ToInt32(await LectureV2.ValeurAsync(baseGreffe, "SELECT COUNT(*) " + depuis, ct), CultureInfo.InvariantCulture);
}
