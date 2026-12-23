using RigV3.Outils.Copie;

namespace RigV3.Repetition;

/// <summary>
/// LES TEMOINS DU LOT 21 du plan-9ec7f16d (23/12/2026) : ce que RIG v2 a ecrit pour les cas que les lots 2 et 3 laissaient « partiel », choisis par leur FORME
/// (un filtre joue sur RIG_DEV, SELECT seul) et non par un numero -- les plus recents d'abord. A rejouer dans la V3 et comparer colonne par colonne
/// (« rejouer-audience », « rejouer-formalite »). « Editions d'origine » : creees le jour de la validation (RIG_DEV porte aussi des editions refaites en
/// novembre 2026 sur d'anciennes demandes, sans impression ni groupe).
/// </summary>
internal static class TemoinsPetitsEcarts
{
    private const string EditionsDuJour = "JOIN dbo.DEMANDE_EDITION e ON e.DMNED_ID_DMND = d.DMND_ID_DMND AND e.DMNED_DATE_CREATION < DATEADD(day, 1, d.DMND_DATE_VALIDATION)";

    private static string Demandes(string code, string jointure, string filtre, int n) =>
        $"SELECT x.id FROM (SELECT TOP ({n}) d.DMND_ID_DMND AS id FROM dbo.DEMANDE d {jointure} WHERE d.DMND_CODE_PROSS = '{code}' AND d.DMND_ETAT_DEMANDE = 'V' " +
        $"AND d.DMND_DATE_VALIDATION >= '20250101' AND {filtre} GROUP BY d.DMND_ID_DMND ORDER BY d.DMND_ID_DMND DESC) x";

    internal static CasCopie[] Tous() =>
    [
        // Les suites d'un resultat d'audience : courriers recommandes, calendrier, courriers aux avocats, envoi de plusieurs affaires.
        .. Judiciaires("resultat d'audience, recommande", Demandes("MJUDS", EditionsDuJour, "CAST(e.DMNED_PARAMETRE_GENERATION AS varchar(400)) LIKE '%LRAR%'", 4)),
        .. Judiciaires("resultat d'audience, calendrier", Demandes("MJUDS", EditionsDuJour, "e.DMNED_CODE_PROCESSUS = 'EDIT_CAL'", 4)),
        .. Judiciaires("resultat d'audience, avocats", Demandes("MJUDS", EditionsDuJour, "e.DMNED_CODE_ENTITE_DESTINATAIRE LIKE 'PART_AV%' AND e.DMNED_CODE_PROCESSUS <> 'EDIT_CAL'", 5)),
        new("resultat d'audience, plusieurs affaires : DEMANDE", "DEMANDE", "DMND_CODE_PROSS = 'MJUDS' AND DMND_NOM = 'MJUDS multi instances' AND DMND_ETAT_DEMANDE = 'V'", 5),
        // Les deux envois en masse du 24/03/2026 en entier (11 h 45 et 14 h 15) : portent-ils une demande « MJUDS multi instances » de plus ?
        new("resultat d'audience, envois du 24/03/2026 : DEMANDE", "DEMANDE", "DMND_CODE_PROSS = 'MJUDS' AND (DMND_ID_DMND BETWEEN 7029165 AND 7029200 OR DMND_ID_DMND BETWEEN 7029560 AND 7029605)", 120),
        // Les tarifs en entier : sans leur correspondance de periode, une affaire de 2025 se facturait au tarif de 2018.
        new("tarifs : ARTICLE", "ARTICLE", "1 = 1", 20000),
        new("tarifs : ARTICLE_COMPOSITION", "ARTICLE_COMPOSITION", "1 = 1", 40000),
        new("tarifs : ARTICLE_CORRESP", "ARTICLE_CORRESP", "1 = 1", 20000),
        // Une ordonnance dont l'evenement a un deposant saisi a la main (son code n'en porte pas), et celles que l'etape Réclamation a tenues.
        .. Judiciaires("ordonnance, deposant saisi", Demandes("OPE",
            "JOIN dbo.INSTANCE i ON i.INSTN_ID_AFFRE = d.DMND_ID_AFFRE JOIN dbo.EVENEMENT_PROCEDURE v ON v.EVNPR_ID_INSTN = i.INSTN_ID_INSTN JOIN dbo.CODE_EVE_PRO c ON c.R_CODEEVEPRO_VALEUR = v.EVNPR_CODE_EVE_PRO",
            "v.EVNPR_NOM_DEPOSANT_GED IS NOT NULL AND c.R_CODEEVEPRO_NOM_DEPOSANT_GED IS NULL", 5)),
        .. Judiciaires("ordonnance reclamee", "SELECT x.id FROM (SELECT TOP (8) d.DMND_ID_DMND AS id FROM dbo.DEMANDE d JOIN dbo.EVENEMENT_ATTENDU a ON a.EVNAT_ID_DMND = d.DMND_ID_DMND " +
            "WHERE d.DMND_CODE_PROSS IN ('OPE', 'OPE_TRIDIG') GROUP BY d.DMND_ID_DMND ORDER BY d.DMND_ID_DMND DESC) x"),
        // Les injonctions de payer du Tribunal digital refusees : avec ou sans affaire.
        .. Judiciaires("injonction du Tribunal digital refusee", "SELECT x.id FROM (SELECT TOP (8) d.DMND_ID_DMND AS id FROM dbo.DEMANDE d WHERE d.DMND_CODE_PROSS = 'IPE_TRIDIG' AND d.DMND_ETAT_DEMANDE = 'O' " +
            "ORDER BY d.DMND_ID_DMND DESC) x"),
        // Les publicites en attente traitees avec toutes leurs editions (minute, grosses, copies, expeditions, lettres).
        .. Judiciaires("publicites en attente", Demandes("EPENATTENTE", EditionsDuJour, "e.DMNED_TYPE_GENERATION LIKE '%REDA%'", 6)),
        .. Judiciaires("changement de juge-commissaire", Demandes("CHJCM", EditionsDuJour, "1 = 1", 3)),
        new("audiences modifiees ou supprimees : DEMANDE", "DEMANDE", "DMND_CODE_PROSS IN ('GESTAUD', 'GESTDATE', 'GJUGE') AND DMND_ETAT_DEMANDE = 'V'", 30),
        // Les formalites : transferts, EIRL, etablissements secondaires qui ne sont pas une creation.
        .. Formalites("transfert de societe", Demandes("B1_T", "", "1 = 1", 6)),
        .. Formalites("transfert de societe civile", Demandes("D1_T", "", "1 = 1", 4)),
        .. Formalites("transfert de commercant", Demandes("A1_T", "", "1 = 1", 4)),
        .. Formalites("EIRL", Demandes("I1", "", "1 = 1", 2)),
        .. Formalites("etablissement secondaire", $"SELECT x.id FROM (SELECT d.DMND_ID_DMND AS id, ROW_NUMBER() OVER (PARTITION BY v.EVNRC_CODE_EVENEMENT_RCS ORDER BY d.DMND_ID_DMND DESC) AS k " +
            "FROM dbo.DEMANDE d JOIN dbo.EVENEMENT_RCS v ON v.EVNRC_ID_ACTRC = d.DMND_ID_ACTRC WHERE d.DMND_CODE_PROSS = 'B2' AND d.DMND_ETAT_DEMANDE = 'V' AND d.DMND_DATE_VALIDATION >= '20250101' " +
            "AND v.EVNRC_CODE_EVENEMENT_RCS IN ('ISACB', 'ISLGB', 'IEPCB', 'IEPAB', 'IEPLG', 'OETSA', 'OETSL')) x WHERE x.k <= 3"),
    ];

    private static CasCopie[] Judiciaires(string nom, string demandes)
    {
        var instances = $"SELECT i.INSTN_ID_INSTN FROM dbo.INSTANCE i JOIN dbo.DEMANDE d ON d.DMND_ID_AFFRE = i.INSTN_ID_AFFRE WHERE d.DMND_ID_DMND IN ({demandes})";
        (string Table, string Filtre, int Lignes)[] tables =
        [
            ("DEMANDE", $"DMND_ID_DMND IN ({demandes})", 20),
            ("DOSSIER_DEMANDE", $"DSSDM_ID_DMND IN ({demandes})", 100),
            ("DEMANDE_EDITION", $"DMNED_ID_DMND IN ({demandes})", 300),
            ("INSTANCE", $"INSTN_ID_INSTN IN ({instances})", 40),
            ("APPEL_AFFAIRE", $"APPAF_ID_INSTN IN ({instances})", 200),
            ("DECISION_JUDICIAIRE", $"DCJDC_ID_INSTN IN ({instances})", 100),
            ("ETAPE_CALENDRIER", $"ETPCA_ID_INSTN IN ({instances})", 100),
            ("EVENEMENT_ATTENDU", $"EVNAT_ID_DMND IN ({demandes})", 40),
            ("DEMAT_TRIBUNAL_DIGITAL_CREFO", $"DTDCREFO_ID_DMND IN ({demandes})", 40),
            ("FACTURE", $"FACTU_NUM_DEMANDE IN (SELECT d.DMND_NUM_DEMANDE FROM dbo.DEMANDE d WHERE d.DMND_ID_DMND IN ({demandes}))", 20),
        ];
        return [.. tables.Select(t => new CasCopie($"{nom} : {t.Table}", t.Table, t.Filtre, t.Lignes))];
    }

    private static CasCopie[] Formalites(string nom, string demandes)
    {
        var dossiers = $"SELECT d.DMND_ID_DSRCS FROM dbo.DEMANDE d WHERE d.DMND_ID_DMND IN ({demandes})";
        var actions = $"SELECT d.DMND_ID_ACTRC FROM dbo.DEMANDE d WHERE d.DMND_ID_DMND IN ({demandes})";
        var numeros = $"SELECT d.DMND_NUM_DEMANDE FROM dbo.DEMANDE d WHERE d.DMND_ID_DMND IN ({demandes})";
        return
        [
            new($"{nom} : DEMANDE", "DEMANDE", $"DMND_ID_DMND IN ({demandes})", 40),
            new($"{nom} : DOSSIER_RCS", "DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiers})", 40),
            new($"{nom} : CASIER_JUDICIAIRE", "CASIER_JUDICIAIRE", $"CSRJD_ID_ACTRC IN ({actions})", 100),
            new($"{nom} : BODACC_RCS_XML", "BODACC_RCS_XML", $"BDCRCX_ID_BDCRC IN (SELECT a.ACTRC_ID_BDCRC FROM dbo.ACTION_RCS a WHERE a.ACTRC_ID_ACTRC IN ({actions}))", 40),
            new($"{nom} : FACTURE", "FACTURE", $"FACTU_NUM_DEMANDE IN ({numeros})", 40),
            new($"{nom} : ARTICLE_UTILISE", "ARTICLE_UTILISE", $"ARTUT_NUM_DEMANDE IN ({numeros})", 400),
            new($"{nom} : LIGNE_EDITION", "LIGNE_EDITION", $"LGEDT_ID_DMND IN ({demandes})", 400),
            .. PreparationDonneesDev.DossierEntier().Select(c => c with
            {
                Nom = c.Nom.Replace("dossier des taches", nom, StringComparison.Ordinal), Filtre = c.Filtre.Replace(GrappeCopie.Marque, dossiers, StringComparison.Ordinal),
            }),
        ];
    }
}
