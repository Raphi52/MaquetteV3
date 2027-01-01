using RigV3.Outils.Copie;

namespace RigV3.Repetition;

/// <summary>
/// LES DEMANDES DU GUICHET AVEC LEUR AFFAIRE ENTIERE (lot 7 du plan-9ec7f16d, 23/12/2026), pour les rejouer (avoir, lettre recommandee, paraphes) : les
/// demandes de l'affaire, leurs factures (celle que l'avoir annule), leurs articles, leurs reglements, le client et ses adresses, les editions et leurs
/// destinataires, les paraphes. LETTRE_RECOMMANDEE n'a pas de cle primaire (la copie la refuse) : le rejeu la lit dans la base V2. Ce que <see cref="DemandesEntieres"/> ne prend pas : il part du dossier RCS.
/// </summary>
public static partial class PreparationDonneesDev
{
    internal static CasCopie[] AffairesEntieres(IReadOnlyCollection<int> demandes)
    {
        var ids = string.Join(", ", demandes.Order());
        var affaires = $"SELECT DMND_ID_AFFRE FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({ids}) AND DMND_ID_AFFRE IS NOT NULL";
        var numeros = $"SELECT DMND_NUM_DEMANDE FROM dbo.DEMANDE WHERE DMND_ID_AFFRE IN ({affaires})";
        var clients = $"SELECT FACTU_ID_CLIEN FROM dbo.FACTURE WHERE FACTU_NUM_DEMANDE IN ({numeros}) UNION SELECT X_EXPRM_ID_CLIEN FROM dbo.EXPRIMER WHERE X_EXPRM_ID_DMND IN ({ids}) AND X_EXPRM_ID_CLIEN IS NOT NULL";
        (string Table, string Filtre)[] tables =
        [
            ("AFFAIRE", $"AFFRE_ID_AFFRE IN ({affaires})"),
            ("DEMANDE", $"DMND_ID_AFFRE IN ({affaires})"),
            ("FACTURE", $"FACTU_NUM_DEMANDE IN ({numeros})"),
            ("ARTICLE_UTILISE", $"ARTUT_ID_AFFRE IN ({affaires})"),
            ("VENTILATION", $"VENTI_ID_AFFRE IN ({affaires})"),
            ("CLIENT", $"CLIEN_ID_CLIEN IN ({clients})"),
            ("CLIENT_ADRESSE", $"CLIAD_ID_CLIEN IN ({clients})"),
            ("EXPRIMER", $"X_EXPRM_ID_DMND IN ({ids})"),
            ("LIGNE_EDITION", $"LGEDT_ID_DMND IN ({ids}) OR LGEDT_CODE_MODELE_DOC LIKE 'FACT%' AND LGEDT_ID_DMND IN (SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_ID_AFFRE IN ({affaires}))"),
            ("DEMANDE_EDITION", $"DMNED_ID_DMND IN ({ids})"),
            ("DOSSIER_DEMANDE", $"DSSDM_ID_DMND IN ({ids})"),
            ("PARAPHE", $"PRPH_ID_DMND IN ({ids})"),
            ("LISTE_PARAPHES", $"LSTPR_ID_DMND IN ({ids})"),
        ];
        return [.. tables.Select(t => new CasCopie($"affaires a rejouer : {t.Table}", t.Table, t.Filtre, 100_000))];
    }

    /// <summary>
    /// DES DEMANDES JUDICIAIRES A REJOUER (lot 25 du plan-9ec7f16d, 24/12/2026) : les demandes nommees, leurs editions et les entites de leurs sequenceurs
    /// (instance 2J, procedure 2P, prevention 2R, mesure 2F...), avec le document REDA de chaque decision et ses destinataires divers, que rien n'y relie par une cle.
    /// </summary>
    internal static CasCopie[] DemandesJudiciaires(IReadOnlyCollection<int> demandes) => [.. DemandesDuGreffe(demandes), .. RetoursDeRecommandes(demandes), .. RelancesEtTresor(demandes)];

    /// <summary>
    /// LES RETOURS DE RECOMMANDES (RETOURLRAR, lot 24 du plan-30d57fd7) : la demande ne porte aucun lien (DOSSIER_DEMANDE vide), elle nomme son pli dans ses numeros (« EDT...;2025OP01210 »).
    /// Le pli, son suivi, les editions postees sous ce numero avec leur evenement et leur affaire, la relance et la diligence de l'injonction.
    /// </summary>
    private static CasCopie[] RetoursDeRecommandes(IReadOnlyCollection<int> demandes)
    {
        // CHAR(59), le point-virgule : LectureV2.ExigerLecture refuse une requete qui en contient un.
        var plis = $"SELECT LEFT(d.DMND_LES_NUMEROS, CHARINDEX(CHAR(59), d.DMND_LES_NUMEROS) - 1) FROM dbo.DEMANDE AS d WHERE d.DMND_CODE_PROSS = 'RETOURLRAR' AND CHARINDEX(CHAR(59), d.DMND_LES_NUMEROS) > 1 AND d.DMND_ID_DMND IN ({string.Join(", ", demandes.Order())})";
        var editions = $"SELECT x.DMNED_ID_DMNED FROM dbo.DEMANDE_EDITION AS x WHERE x.DMNED_NUM_LRAR IN ({plis})";
        var roles = $"SELECT i.INSTN_ID_INSTN FROM dbo.INSTANCE AS i WHERE i.INSTN_NUM_ROLE IN (SELECT d.DMND_NUM_INDICATIF FROM dbo.DEMANDE AS d WHERE d.DMND_CODE_PROSS = 'RETOURLRAR' AND d.DMND_ID_DMND IN ({string.Join(", ", demandes)}))";
        (string Table, string Filtre)[] tables =
        [
            ("LRAR_INFOS", $"LRARI_NUM_LRAR IN ({plis})"), ("LRAR_DEMAT", $"LRDMT_NUM_LRAR IN ({plis})"), ("PARAM_LRAR_INFOS", "1 = 1"), ("DEMANDE_EDITION", $"DMNED_NUM_LRAR IN ({plis})"),
            ("INSTANCE", $"INSTN_ID_INSTN IN ({roles})"), ("EVENEMENT_PROCEDURE", $"EVNPR_ID_INSTN IN ({roles})"), ("DECISION_JUDICIAIRE", $"DCJDC_ID_INSTN IN ({roles})"),
            ("DILIGENCE_RCS", $"DLGRC_ID_DLGRC IN (SELECT r.RLCRC_ID_DLGRC FROM dbo.RELANCE_RCS AS r WHERE r.RLCRC_ID_INSTN IN ({roles}))"), ("RELANCE_RCS", $"RLCRC_ID_INSTN IN ({roles})"),
            ("EXERCICE", $"EXRCC_ID_DLGRC IN (SELECT r.RLCRC_ID_DLGRC FROM dbo.RELANCE_RCS AS r WHERE r.RLCRC_ID_INSTN IN ({roles}))"),
        ];
        return [.. AffairesDesEditions("retours de recommandes", editions, 20), .. tables.Select(t => new CasCopie($"retours de recommandes : {t.Table}", t.Table, t.Filtre, 100_000))];
    }

    /// <summary>
    /// LES RELANCES DE FACTURES (FIMP, avec --affaires : l'affaire porte la facture relancee et ses frais) ET LES DEMANDES AU TRESOR (OTPG), lot 25 du plan-30d57fd7 : l'historique des
    /// relances ; le compte entier de chaque procedure demandee (ses factures, ses reglements), ses acteurs, et la demande au Tresor. Une reedition ne nomme ses procedures que dans son nom.
    /// </summary>
    private static CasCopie[] RelancesEtTresor(IReadOnlyCollection<int> demandes)
    {
        var ids = string.Join(", ", demandes.Order());
        var relancees = $"SELECT f.FACTU_NUMERO_FACTURE FROM dbo.FACTURE AS f JOIN dbo.DEMANDE AS n ON n.DMND_NUM_DEMANDE = f.FACTU_NUM_DEMANDE WHERE n.DMND_ID_AFFRE IN (SELECT DMND_ID_AFFRE FROM dbo.DEMANDE WHERE DMND_CODE_PROSS = 'FIMP' AND DMND_ID_AFFRE IS NOT NULL AND DMND_ID_DMND IN ({ids}))";
        var procedures = $"SELECT TRY_CONVERT(int, s.DSSDM_VALEUR_SEQUENCEUR) FROM dbo.DOSSIER_DEMANDE AS s JOIN dbo.DEMANDE AS n ON n.DMND_ID_DMND = s.DSSDM_ID_DMND AND n.DMND_CODE_PROSS = 'OTPG' WHERE s.DSSDM_CODE_SEQUENCEUR = '2P' AND s.DSSDM_ID_DMND IN ({ids}) "
            + $"UNION SELECT p.PRCLL_ID_PRCLL FROM dbo.DEMANDE AS n JOIN dbo.PROCEDURE_COLLECTIVE AS p ON n.DMND_NOM LIKE CONCAT('% ', RTRIM(p.PRCLL_NUM_PC), '%') WHERE n.DMND_CODE_PROSS = 'OTPG' AND n.DMND_ID_DMND_MERE IS NULL AND p.PRCLL_NUM_PC LIKE '[12]%' AND n.DMND_ID_DMND IN ({ids})";
        // Les comptes des releves (GPC) ; un detail de comptes ne nomme les siens que dans son document : ceux des dix details de RIG_DEV du 29 et du 30/11/2026 suivent.
        var releves = $"SELECT c.CLIEN_ID_CLIEN FROM dbo.CLIENT AS c JOIN dbo.DEMANDE_EDITION AS e ON e.DMNED_REFERENCE_DESTINATAIRE = c.CLIEN_ABREGE JOIN dbo.DEMANDE AS n ON n.DMND_ID_DMND = e.DMNED_ID_DMND AND n.DMND_CODE_PROSS = 'GPC' WHERE n.DMND_ID_DMND IN ({ids}) "
            + $"UNION SELECT c.CLIEN_ID_CLIEN FROM dbo.CLIENT AS c WHERE c.CLIEN_ABREGE IN ('25RJ0347', '25RJ0348', '24RJ0736', '27200820') AND EXISTS (SELECT 1 FROM dbo.DEMANDE AS n WHERE n.DMND_CODE_PROSS = 'GPC' AND n.DMND_ID_DMND IN ({ids}))";
        procedures += $" UNION SELECT r.PRCLL_ID_PRCLL FROM dbo.PROCEDURE_COLLECTIVE AS r WHERE r.PRCLL_ID_CLIEN IN ({releves})";
        var clients = $"SELECT PRCLL_ID_CLIEN FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL IN ({procedures}) UNION {releves}";
        var factures = $"SELECT FACTU_NUMERO_FACTURE FROM dbo.FACTURE WHERE FACTU_ID_CLIEN IN ({clients})";
        var demandesTresor = $"SELECT TPGDT_ID_TPGDT FROM dbo.TPG_DEMANDE_TRESOR WHERE TPGDT_ID_DMND_MERE IN ({ids})";
        (string Table, string Filtre)[] tables =
        [
            ("FIMP_RELANCE_FACTURE", $"FRLFA_NUMERO_FACTURE IN ({relancees})"),
            ("PROCEDURE_COLLECTIVE", $"PRCLL_ID_PRCLL IN ({procedures})"), ("CLIENT", $"CLIEN_ID_CLIEN IN ({clients})"), ("CLIENT_ADRESSE", $"CLIAD_ID_CLIEN IN ({clients})"),
            ("FACTURE", $"FACTU_ID_CLIEN IN ({clients})"), ("DEMANDE", $"DMND_NUM_DEMANDE IN (SELECT FACTU_NUM_DEMANDE FROM dbo.FACTURE WHERE FACTU_ID_CLIEN IN ({clients}))"),
            ("ARTICLE_UTILISE", $"ARTUT_NUMERO_FACTURE IN ({factures})"), ("VENTILATION", $"VENTI_ID_CLIEN IN ({clients})"),
            .. new[] { ("DIRIGEANT_PC", "DRGPC"), ("GERER_PC", "GRRPC"), ("ETRE_JUGE_COMM", "ETJCM") }.Select(t => (t.Item1, $"{t.Item2}_ID_PRCLL IN ({procedures})")),
            ("INSTANCE", $"INSTN_ID_PRCLL IN ({procedures})"), ("DECISION_JUDICIAIRE", $"DCJDC_ID_INSTN IN (SELECT i.INSTN_ID_INSTN FROM dbo.INSTANCE AS i WHERE i.INSTN_ID_PRCLL IN ({procedures}))"),
            ("TPG_DEMANDE_TRESOR", $"TPGDT_ID_TPGDT IN ({demandesTresor})"), ("TPG_ORDONNANCE", $"TPGOR_ID_TPGDT IN ({demandesTresor})"),
        ];
        return [.. tables.Select(t => new CasCopie($"relances et Tresor : {t.Table}", t.Table, t.Filtre, 100_000))];
    }

    private static CasCopie[] DemandesDuGreffe(IReadOnlyCollection<int> demandes)
    {
        var nommees = string.Join(", ", demandes.Order());
        // Une signature d'ordonnances (« Décisions rendues (n) ») vient avec les demandes de ses decisions (lot 36 du plan-9ec7f16d : une mere tiree sans ses filles ne se rejouait pas).
        var ids = $"SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({nommees}) OR (DMND_CODE_PROSS = 'ORDOSIGN' AND DMND_ID_DMND_MERE IN ({nommees}))";
        var instances = $"SELECT TRY_CONVERT(int, d.DSSDM_VALEUR_SEQUENCEUR) FROM dbo.DOSSIER_DEMANDE AS d WHERE d.DSSDM_CODE_SEQUENCEUR = '2J' AND d.DSSDM_ID_DMND IN ({ids})";
        var decisions = $"SELECT j.DCJDC_ID_DCJDC FROM dbo.DECISION_JUDICIAIRE AS j WHERE j.DCJDC_ID_INSTN IN ({instances})";
        var integrees = $"SELECT DMND_NUM_INDICATIF FROM dbo.DEMANDE WHERE DMND_CODE_PROSS = 'INTCREA' AND DMND_ID_DMND IN ({ids}) UNION SELECT LEFT(DMND_LES_NUMEROS, 10) FROM dbo.DEMANDE WHERE DMND_CODE_PROSS = 'INTCREA' AND DMND_ID_DMND IN ({ids})";
        var liens = "SELECT v.* FROM dbo.VIDIGED_DJ AS v JOIN dbo.VIDIGED_INDEX AS x ON x.VGIDX_GUID_DOCUMENT = v.VGDDJ_GUID_DOCUMENT AND x.VGIDX_DATE_RECEPTION >= '20250101' "
            + $"WHERE EXISTS (SELECT 1 FROM dbo.DEMANDE WHERE DMND_CODE_PROSS = 'GED_LIER_DJ' AND DMND_ID_DMND IN ({nommees}))";
        static IEnumerable<(string, string)> Acteurs(string procedures) => new[] { ("DIRIGEANT_PC", "DRGPC"), ("GERER_PC", "GRRPC"), ("ENTOURAGE_PC", "ERGPC"), ("INTERVENANT_PC", "INTRP"), ("ETRE_JUGE_COMM", "ETJCM") }
            .Select(t => (t.Item1, $"{t.Item2}_ID_PRCLL IN ({procedures})"));
        (string Table, string Filtre)[] tables =
        [
            // GED_LIER_DJ : la demande ne nomme rien, tout l'effet est VIDIGED_DJ : les liens des documents recus depuis 2025, avec le document, la decision et son instance (lot 11 du plan-30d57fd7).
            ("INSTANCE", $"INSTN_ID_INSTN IN (SELECT VGDDJ_ID_INSTN FROM ({liens}) AS l)"), ("DECISION_JUDICIAIRE", $"DCJDC_ID_DCJDC IN (SELECT VGDDJ_ID_DCJDC FROM ({liens}) AS l)"),
            ("VIDIGED_INDEX", $"VGIDX_GUID_DOCUMENT IN (SELECT VGDDJ_GUID_DOCUMENT FROM ({liens}) AS l)"), ("VIDIGED_DJ", $"VGDDJ_ID_VGDDJ IN (SELECT VGDDJ_ID_VGDDJ FROM ({liens}) AS l)"),
            ("DEMANDE_EDITION", $"DMNED_ID_DMND IN ({ids})"),
            // L'injonction d'une surveillance : sa relance et la nature de sa diligence decident du recto verso de la facture (OPE_LISTE_ORDONNANCES.cs:2811-2815, lot 36).
            ("DILIGENCE_RCS", $"DLGRC_ID_DLGRC IN (SELECT RLCRC_ID_DLGRC FROM dbo.RELANCE_RCS WHERE RLCRC_ID_INSTN IN ({instances}))"), ("RELANCE_RCS", $"RLCRC_ID_INSTN IN ({instances})"),
            // Les instances jointes : l'impression legale ecrit aussi a leurs parties (« PART_FJ »).
            ("INSTANCE", $"INSTN_ID_INSTN_INSTANCE_PRINCIPA IN ({instances})"),
            ("DECISION_JUDICIAIRE", $"DCJDC_ID_INSTN IN (SELECT f.INSTN_ID_INSTN FROM dbo.INSTANCE AS f WHERE f.INSTN_ID_INSTN_INSTANCE_PRINCIPA IN ({instances}))"),
            ("DOCUMENT_DOSSIER", $"DCMDS_CODE_ENTITE = 'REDA_DECI_JUD' AND DCMDS_VALEUR_ID_METIER IN ({decisions})"),
            ("DESTINATAIRE_DIVERS", $"DTDIV_ID_DCJDC IN ({decisions})"),
            ("MESURE", $"MSINS_ID_DCJDC IN ({decisions})"),
            // GEDJUD_EDITION : le document diffuse (son libelle est celui de l'edition), les natures de document et les tampons « copie conforme » du greffe.
            ("VIDIGED_INDEX", $"VGIDX_LIBELLE IN (SELECT DMNED_LIBELLE_DOCUMENT FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND IN (SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_CODE_PROSS = 'GEDJUD_EDITION' AND DMND_ID_DMND IN ({ids})))"),
            // ORDOSIGN : la piece numerisee de chaque decision, que la signature joint a ses courriers. INTCREA : la procedure que la demande nomme, sa creance recue et ses creances (lot 33 du plan-9ec7f16d).
            ("VIDIGED_INDEX", $"VGIDX_ID_DCJDC IN ({decisions})"),
            // La piece numerisee qu'une modification d'affaire a envoyee : elle nomme l'evenement que l'agent a ajoute (lot 38 du plan-9ec7f16d).
            ("VIDIGED_INDEX", $"VGIDX_ID_VGIDX IN (SELECT TRY_CONVERT(int, DMNED_VALEUR_ID_SOURCE) FROM dbo.DEMANDE_EDITION WHERE DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX' AND DMNED_ID_DMND IN ({ids}))"),
            ("PROCEDURE_COLLECTIVE", $"PRCLL_NUM_PC IN ({integrees})"), ("CREANCE_PC", $"CRNPC_ID_PRCLL IN (SELECT PRCLL_ID_PRCLL FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_NUM_PC IN ({integrees}))"),
            ("CREANCE_TRANSITOIRE", $"CRTRA_NUM_PC IN ({integrees})"),
            // Les acteurs de la procedure : la demande d'un LOT ne la lie pas (sans 2P), et sans son dirigeant la V3 ne pouvait pas le convoquer (6909990, lot 37 du plan-9ec7f16d).
            .. Acteurs($"SELECT PRCLL_ID_PRCLL FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_NUM_PC IN ({integrees})"),
            // La procedure d'une affaire modifiee : ses controleurs et ses dirigeants recoivent les courriers (6778899, lot 38 du plan-9ec7f16d). Deux lectures, jamais un « OR » : RIG_DEV y passait plus d'une heure.
            .. Acteurs($"SELECT i.INSTN_ID_PRCLL FROM dbo.INSTANCE AS i WHERE i.INSTN_ID_PRCLL IS NOT NULL AND i.INSTN_ID_INSTN IN ({instances})"),
            .. Acteurs($"SELECT TRY_CONVERT(int, d.DSSDM_VALEUR_SEQUENCEUR) FROM dbo.DOSSIER_DEMANDE AS d WHERE d.DSSDM_CODE_SEQUENCEUR = '2P' AND d.DSSDM_ID_DMND IN ({ids})"),
            // L'avocat a qui la demande a ecrit, meme s'il n'est plus celui de la partie (lot 38 du plan-9ec7f16d).
            ("MANDATAIRE", $"MNDTR_ID_MNDTR IN (SELECT TRY_CONVERT(int, DMNED_VALEUR_ID_DESTINATAIRE) FROM dbo.DEMANDE_EDITION WHERE DMNED_CODE_ENTITE_DESTINATAIRE LIKE 'PART[_]P%' AND DMNED_ID_DMND IN ({ids}))"),
            ("AUDIENCE_CABINET", $"AUDNC_ID_ADNC IN (SELECT CRTRA_ID_CAB FROM dbo.CREANCE_TRANSITOIRE WHERE CRTRA_ID_CAB IS NOT NULL AND CRTRA_NUM_PC IN ({integrees}))"),
            ("NOTE_PROCEDURE", $"NTPRC_ID_INSTN IN ({instances})"), ("REPONSE_DEFENDEUR", $"RPNDF_ID_INSTN IN ({instances})"),
            ("FACTURE", $"FACTU_NUM_DEMANDE IN (SELECT DMND_NUM_DEMANDE FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({ids}))"), ("ARTICLE_UTILISE", $"ARTUT_NUM_DEMANDE IN (SELECT DMND_NUM_DEMANDE FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({ids}))"),
            ("VIDIGED_PARAMETRAGE", "1 = 1"), ("VIDIGED_PARAMETRAGE_COPIE_CONFORME", "1 = 1"), ("JUGE", "1 = 1"),
        ];
        return [.. AffairesDesEditions("demandes judiciaires a rejouer", "0", 20, $"SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_ID_DMND IN ({ids})"), .. tables.Select(t => new CasCopie($"demandes judiciaires a rejouer : {t.Table}", t.Table, t.Filtre, 100_000))];
    }
}
