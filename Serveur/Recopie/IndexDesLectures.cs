using System.Diagnostics;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Recopie;

// ============================================================
// LES INDEX QUE DEMANDENT LES LECTURES DE L'ACCUEIL ET DE LA PAGE DU DOSSIER (plan-000b8029, lot 8, 18/12/2026).
//
// Le transfert copie chaque table v2.X telle quelle avec sa SEULE cle primaire (CopieTelleQuelle.Ddl) : les index de RIG v2
// ne suivent pas. Une lecture par une colonne de lien (DMND_ID_DSRCS, ACTDP_ID_DPTRC...) parcourait donc toute la table :
// invisible sur la copie de dev (200 lignes par table), 34 s pour les alertes de l'accueil sur RIG_DEV entier en parcours
// force, au-dela de LectureAlertes.DelaiTotal (25 s) : les dernieres alertes sortaient « non comptees ».
//
// Chaque index ci-dessous sert une lecture NOMMEE (Serveur/Socle/EcransMain : LectureAlertes, LectureTaches, LectureDossier,
// LectureExtraitKbis, LectureInformationsDossier, LecturePiecesDossier, LectureDossierJudiciaire ; LecteurKbisInterne) et
// reprend l'index de RIG v2 de meme cle, cite par son nom (sys.indexes de RIG_DEV, SQL-DEV\DEV, lu le 18/12/2026). Une table
// de moins de 10 000 lignes dans RIG_DEV n'en recoit pas : la parcourir coute moins que l'index a chaque ecriture de la
// recopie (REPRESENTANT_PM, BRANCHE_ACTIVITE, LOI_1956, TNS, MENTION_SPECIAL, AFFECTATION_PATRIMOINE...). Les fiches
// reprises (rec.*) ont les leurs dans leurs migrations (REC-012_fiches-partagees, REC-015, REC-012_index-lectures).
//
// POSE : a la fin d'un transfert neuf, apres le chargement des lignes (IndexDesLecturesTransfert, apres les tables), et sur
// une base deja transferee (PreparationDonneesDev.MettreAJourAsync pour les bases de dev) : PoserAsync. Rejouable : un index
// deja la (meme nom, ou un index dont les colonnes commencent par les memes, avec le meme filtre) n'est pas refait ; un
// second passage n'ecrit rien. Une table ou une colonne absente (base partielle d'un banc) est sautee et dite.
// Nom : IX_<table>_<premiere colonne>, celui de GardeAffaires.Index : la garde des affaires, posee plus tard sur v2.DEMANDE,
// trouve IX_DEMANDE_DMND_ID_DSRCS deja la et ne le double pas.
// Mesure (base au volume de RIG_DEV, « EcransMainBaseCheck.exe volume ») : docs/reconstruction/recopie.md, « Les index des lectures ».
// ============================================================

/// <summary>Un index d'une table v2.X que lit une lecture de l'accueil ou de la page du dossier.</summary>
/// <param name="Table">La table de RIG v2, copiee dans v2.<paramref name="Table"/>.</param>
/// <param name="Cles">Les colonnes de la cle, dans l'ordre.</param>
/// <param name="RigV2">L'index de RIG v2 de meme cle (sys.indexes de RIG_DEV).</param>
/// <param name="Lectures">Les lectures qui le cherchent ou le joignent.</param>
public sealed record IndexLecture(string Table, string[] Cles, string RigV2, string Lectures)
{
    /// <summary>Colonnes incluses (la lecture n'a plus a relire la ligne).</summary>
    public string[] Inclus { get; init; } = [];

    /// <summary>Filtre de l'index, en SQL (« [X] IS NOT NULL ») ; null : toutes les lignes.</summary>
    public string? Filtre { get; init; }

    public string NomTable => $"v2.{Sql.Q(Table)}";
    public string Nom => $"IX_{Table}_{Cles[0]}";

    public string Ddl => $"CREATE INDEX {Sql.Q(Nom)} ON {NomTable} ({string.Join(", ", Cles.Select(Sql.Q))})" +
                         (Inclus.Length > 0 ? $" INCLUDE ({string.Join(", ", Inclus.Select(Sql.Q))})" : "") +
                         (Filtre is null ? "" : $" WHERE {Filtre}") + ";";
}

/// <summary>Ce que la pose a fait : les index crees, ceux deja la, ceux d'une table ou d'une colonne absente.</summary>
public sealed record BilanIndexLectures(IReadOnlyList<string> Crees, IReadOnlyList<string> DejaLa, IReadOnlyList<string> Absents, long DureeMs)
{
    public string Detail => $"{Crees.Count} index pose(s) en {DureeMs / 1000.0:0.0} s, {DejaLa.Count} deja la" +
                            (Absents.Count > 0 ? $", {Absents.Count} sans sa table ou sa colonne ({string.Join(", ", Absents)})" : "");
}

public static class IndexDesLectures
{
    private static IndexLecture I(string table, string[] cles, string rigV2, string lectures) => new(table, cles, rigV2, lectures);

    private const string Dossier = "page du dossier (LectureDossier, LectureExtraitKbis, LectureInformationsDossier)";
    private const string Pieces = "pieces du dossier (LecturePiecesDossier)";
    private const string Judiciaire = "dossier judiciaire (LectureDossierJudiciaire)";

    /// <summary>Les index, par lecture. En commentaire : les lignes de la table dans RIG_DEV le 18/12/2026 (sys.partitions).</summary>
    public static readonly IndexLecture[] Tous =
    [
        // ---- La page du dossier : les lignes d'un dossier, ou d'une ligne du dossier.
        I("INSCRIT_PM", ["INSPM_ID_DSRCS"], "IDX_INSPM_ID_DSRCS", Dossier + " ; alertes 55, 165, 279"),               // 133 238
        I("INSCRIT_PP", ["INSPP_ID_DSRCS"], "IDX_INSPP_ID_DSRCS", Dossier + " ; alertes 55, 165, 279"),               // 77 635
        I("CAPITAL", ["CPTL_ID_INSPM"], "IDX_CPTL_ID_INSPM", Dossier),                                                // 120 982
        I("ACTIVITE", ["ACTVT_ID_DSRCS"], "IDX_ACTVT_ID_DSRCS", Dossier),                                             // 449 248
        I("ETABLISSEMENT", ["ETBLS_ID_DSRCS"], "IDX_ETBLS_ID_DSRCS", Dossier),                                        // 509 182
        I("DIRIGEANT", ["DRGNT_ID_DSRCS"], "IDX_DRGNT_ID_DSRCS", Dossier),                                            // 367 522
        I("DIRIGEANT_PP", ["DRGPP_ID_DRGNT"], "IDX_DRGPP_ID_DRGNT", Dossier),                                         // 328 324
        I("DIRIGEANT_PM", ["DRGPM_ID_DRGNT"], "IDX_DRGPM_ID_DRGNT", Dossier),                                         // 39 200
        I("SITUATION_MATRIMO", ["MTRMN_ID_INSPP"], "IDX_MTRMN_ID_INSPP", Dossier),                                    // 26 467
        I("MUTATION_FONDS", ["MTFND_ID_ANACT"], "IDX_MTFND_ID_ANACT", Dossier),                                       // 36 141
        I("ENTOURAGE", ["ENTRG_ID_ETBLS"], "IDX_ENTRG_ID_ETBLS", Dossier),                                            // 87 127
        I("ENTOURAGE", ["ENTRG_ID_ANACT"], "IDX_ENTRG_ID_ANACT", Dossier),
        I("ENTOURAGE", ["ENTRG_ID_INSPM"], "IDX_ENTRG_ID_INSPM", Dossier),
        I("EVENEMENT_RCS", ["EVNRC_ID_ACTRC"], "IDX_EVNRC_ID_ACTRC", Dossier + " (transfert du siege)"),              // 1 587 558
        I("HORS_RESSORT", ["HRRSS_ID_DSRCS"], "IDX_HRRSS_ID_DSRCS", Dossier),                                         // 15 627
        I("MENTION_OBSERVATION", ["MNTOB_ID_DSRCS", "MNTOB_CODE_MENTION"], "IDX_MNTOB_ID_DSRCS_MNTOB_CODE_MENTION",
          Dossier + " ; alertes 165, 279"),                                                                           // 880 644
        I("EXERCICE", ["EXRCC_ID_DSRCS"], "IDX_EXRCC_ID_DSRCS", Dossier),                                             // 648 368
        I("BENEFICIAIRE_EFFECTIF", ["BENEF_ID_DSRCS"], "IDX_BENEF_ID_DSRCS", Dossier),                                // 74 535
        I("BEN_EFFEC_MODAL_CTRL", ["BENMC_ID_BENEF"], "IDX_BENMC_ID_BENEF", Dossier),                                 // 74 535
        I("NOTE_DOSSIER_RCS", ["NDSRC_ID_DSRCS"], "IDX_NDSRC_ID_DSRCS", Dossier),                                     // 24 313
        I("COMMUNE", ["R_COMMUNE_COMMUNE"], "IDX_R_COMMUNE_COMMUNE", Dossier + " (lieu de naissance)"),               // 39 817
        // Les demandes du dossier ; meme nom que GardeAffaires.Index, qui ne le refait pas. LecteurKbisInterne y compte les Kbis delivres.
        I("DEMANDE", ["DMND_ID_DSRCS", "DMND_ETAT_DEMANDE", "DMND_CODE_PROSS"], "IDX_DMND_ID_DSRCS", Pieces + ", Kbis delivres"), // 5 082 237

        // ---- Les pieces du dossier.
        I("DEMANDE", ["DMND_ID_ACTRC"], "IDX_DMND_ID_ACTRC", Pieces),
        I("DEMANDE", ["DMND_ID_INSCR"], "IDX_DMND_ID_INSCR", Pieces),
        I("ACTE_DEPOSE", ["ACTDP_ID_DPTRC"], "IDX_ACTDP_ID_DPTRC", Pieces + " ; alertes 55, 185, 212, 213"),          // 1 923 351
        I("ACTION_RCS_GED_ANNEXES", ["ACRGA_ID_ACTRC"], "IDX_ACTION_RCS_GED_ANNEXES", Pieces),                        // 22 727
        I("PASSAGE_CFE_GED_ANNEXES", ["PSSDT_ID_PSSCF"], "IDX_PSSDT_ID_PSSCF_PSSGC_ID_PSSCF", Pieces),                // 20 611
        I("DEMANDE_EDITION", ["DMNED_ID_DMND"], "IFK_DMNED_ID_DMND", Pieces),                                         // 4 304 141
        I("LIGNE_EDITION", ["LGEDT_ID_DMND"], "IDX_LGEDT_ID_DMND", Pieces),                                           // 6 648 638
        I("DEBITEUR_END", ["DBEND_ID_RPRTR", "DBEND_ID_INSCR"], "IDX_DBEND_ID_RPRTR_DBEND_ID_INSCR", Pieces),         // 265 186
        I("DEBITEUR_END", ["DBEND_ID_INSCR"], "IDX_DBEND_ID_INSCR", Judiciaire),
        I("FORMALITE_ENDETTEMENT", ["FMEDT_ID_INSCR"], "IDX_FMEDT_ID_INSCR", Pieces + ", " + Judiciaire),             // 230 891
        I("FORMALITE_ENDETTEMENT", ["FMEDT_ID_MNMRG"], "IDX_FMEDT_ID_MNMRG", Pieces + ", " + Judiciaire),
        I("FORMALITE_ENDETTEMENT", ["FMEDT_ID_RDTTL"], "IDX_FMEDT_ID_RDTTL", Pieces + ", " + Judiciaire),
        I("MENTION_MARGINALE", ["MNMRG_ID_INSCR"], "IDX_MNMRG_ID_INSCR", Pieces + ", " + Judiciaire),                 // 11 256
        I("RADIATION_TOTALE", ["RDTTL_ID_INSCR"], "IDX_RDTTL_ID_INSCR", Pieces + ", " + Judiciaire),                  // 25 655

        // ---- Les modeles de courriers : le nombre de courriers et les dernieres editions de chacun (conv-3072).
        I("DEMANDE_EDITION", ["DMNED_CODE_MAQUETTE"], "IDX_DMNED_CODE_MAQUETTE", "modeles de courriers (MoteurModelesHtml.ListerAsync, EditionsDuModeleAsync)"),

        // ---- Le dossier judiciaire : procedure collective, instance, inscription.
        I("PROCEDURE_COLLECTIVE", ["PRCLL_NUM_PC"], "IDX_PRCLL_NUM_PC", Judiciaire),                                  // 28 423
        I("INSTANCE", ["INSTN_NUM_ROLE"], "IDX_INSTN_NUM_ROLE", Judiciaire),                                          // 494 996
        I("INSTANCE", ["INSTN_ID_PRCLL"], "IDX_INSTN_ID_PRCLL", Judiciaire),
        I("ETRE_JUGE_COMM", ["ETJCM_ID_PRCLL"], "IDX_ETJCM_ID_PRCLL", Judiciaire),                                    // 62 992
        I("GERER_PC", ["GRRPC_ID_PRCLL"], "IDX_GRRPC_ID_PRCLL", Judiciaire),                                          // 51 125
        I("DECISION_JUDICIAIRE", ["DCJDC_ID_INSTN"], "IDX_DCJDC_ID_INSTN", Judiciaire),                               // 446 653
        I("EVENEMENT_PROCEDURE", ["EVNPR_ID_PRCLL"], "IDX_EVNPR_ID_PRCLL", Judiciaire),                               // 1 678 740
        I("EVENEMENT_PROCEDURE", ["EVNPR_ID_INSTN"], "IDX_EVNPR_ID_INSTN", Judiciaire),
        I("VIDIGED_INDEX", ["VGIDX_ID_ENTITE"], "IDX_VGIDX_ID_ENTITE", Judiciaire),                                   // 270 821
        I("DOSSIER_DEMANDE", ["DSSDM_VALEUR_SEQUENCEUR", "DSSDM_CODE_SEQUENCEUR"], "IDX_DSSDM_VALEUR_SEQUENCEUR_DSSDM_CODE_SEQUENCEUR", Judiciaire),
        I("PARTIE", ["PRT_ID_INSTN"], "IDX_PRT_ID_INSTN", Judiciaire),                                                // 1 047 798
        I("CREANCIER", ["CREND_ID_INSCR"], "IDX_CREND_ID_INSCR", Judiciaire),                                         // 261 761

        // ---- Les taches de l'agent (LectureTaches) : les siennes depuis un an, celles de personne depuis 90 jours. RIG v2 a deux index,
        // IDX_DMND_ID_UTLST et IDX_DMND_DATE_CREATION ; la lecture cherche les deux ensemble : une cle composee. Par l'agent seul, les
        // 208 009 demandes sans agent de RIG_DEV (106 de moins de 90 jours, 18/12/2026) seraient relues une a une.
        I("DEMANDE", ["DMND_ID_UTLST", "DMND_DATE_CREATION"], "IDX_DMND_ID_UTLST et IDX_DMND_DATE_CREATION", "taches de l'agent (LectureTaches)"),

        // ---- Les alertes de l'accueil (LectureAlertes) : leurs etats et leurs liens a la demande.
        I("DEMANDE", ["DMND_ETAT_DEMANDE", "DMND_CODE_PROSS"], "IDX_DMND_ETAT_DEMANDE", "alertes 33, 36, 37, 38, 181, 191, 217, 223, 251, 261, 270, 282")
            with { Inclus = ["DMND_ID_ACTRC"] },
        I("DEMAT_LIASSE_CFE", ["DMTLCF_ID_DMND"], "IDX_DMTLCF_ID_DMND", "alertes 217, 270"),                         // 185 567
        I("DEMAT_CREFO_PJ", ["DMCOPJ_ID_DMTLCF"], "IDX_DEMAT_CREFO_PJ_DMCOPJ_ID_DMTLCF", "alertes 235, 243, 245"),    // 1 233 193
        I("DEMAT_CREFO_PJ", ["DMCOPJ_ID_DMTDAS"], "IDX_DEMAT_CREFO_PJ_DMCOPJ_ID_DMTDAS", "alerte 236"),
        I("DEMAT_DAS", ["DMTDAS_ID_DMND"], "IDX_DMTDAS_ID_DMND", "alertes 181, 236, 261, 282"),                       // 16 557
        I("EVENEMENT_ATTENDU", ["EVNAT_ID_DMND"], "IDX_EVNAT_ID_DMND", "alertes 59, 181, 217, 245"),                  // 273 604
        I("EVENEMENT_ATTENDU_DETAIL", ["EVATDT_ID_EVNAT"], "IDX_EVATDT_ID_EVNAT_EVNAT_ID_EVNAT", "alertes 59, 181, 217, 245"), // 272 373
        I("DEMAT_MAJFO", ["MAJFO_ID_DMND"], "IDX_MAJFO_ID_DMND", "alertes 181, 217"),                                 // 293 705
        I("DEMAT_MAJFO_DCA", ["MAJFO_ID_DMND"], "IX_DEMAT_MAJFO_DCA_ID_DMND", "alerte 59"),                           // 118 777
        I("LIGNE_RAPP_GENE", ["LRPGN_ID_DMND"], "IDX_LRPGN_ID_DMND", "alerte 33"),                                    // 5 073 594
        I("ACTE_DEPOSE", ["ACTDP_CMDWEB_FLUX_ID"], "IDX_CMDWEB_EN_COURS (meme filtre)", "alerte 190")
            with { Filtre = "[ACTDP_CMDWEB_FLUX_ID] IS NOT NULL" },
        I("ACTE_DEPOSE", ["ACTDP_EDI_INFOGREFFE_Etat_GEIDE"], "IDX_ACTDP_EDI_INFOGREFFE_Etat_GEIDE", "alerte 185"),
        I("ACTE_DEPOSE", ["ACTDP_SAISIE_BILAN_CODEREJET"], "IDX_ACTDP_SAISIE_BILAN_CODEREJET", "alerte 55"),
        I("BODACC", ["BDCCR_ETAT_BODACC"], "IDX_BDCCR_ETAT_BODACC", "alerte 31"),                                     // 738 894
        I("BODACC", ["BDCCR_CONTROLE_QUALITE_VERIFIE", "BDCCR_DATE_PUBLICITE", "BDCCR_CONTROLE_QUALITE"], "IDX_BODACC_POUR_ALERTE", "alerte 127")
            with { Inclus = ["BDCCR_TYPE_BODACC"] },
        I("KBIS_XML", ["KBIS_CATEGORIE_ERREUR"], "IDX_KBIS_ERREUR (meme filtre)", "alerte 32")                        // 1 335 602
            with { Filtre = "[KBIS_IS_LAST] = (1) AND [KBIS_LIBELLE_ERREUR] IS NOT NULL" },
    ];

    /// <summary>Pose sur la base V3 <paramref name="connexionV3"/> chaque index qui lui manque. <paramref name="noter"/> recoit une ligne par
    /// index cree, avec sa duree.</summary>
    public static async Task<BilanIndexLectures> PoserAsync(string connexionV3, CancellationToken ct, Action<string>? noter = null)
    {
        var chrono = Stopwatch.StartNew();
        await using var cn = new SqlConnection(connexionV3);
        await cn.OpenAsync(ct);
        var (colonnes, existants) = await ExistantsAsync(cn, ct);
        List<string> crees = [], deja = [], absents = [];
        foreach (var i in Tous)
        {
            if (!colonnes.TryGetValue(i.Table, out var siennes))
            {
                absents.Add($"v2.{i.Table}");
                continue;
            }
            if (i.Cles.Concat(i.Inclus).FirstOrDefault(c => !siennes.Contains(c)) is { } manque)
            {
                absents.Add($"v2.{i.Table}.{manque}");
                continue;
            }
            if (existants.Any(x => string.Equals(x.Table, i.Table, StringComparison.OrdinalIgnoreCase) && Couvre(x, i)))
            {
                deja.Add(i.Nom);
                continue;
            }
            var duree = Stopwatch.StartNew();
            await using (var cmd = new SqlCommand(i.Ddl, cn) { CommandTimeout = 0 })
                await cmd.ExecuteNonQueryAsync(ct);
            existants.Add(new Existant(i.Table, i.Nom, [.. i.Cles], Normaliser(i.Filtre)));
            crees.Add(i.Nom);
            noter?.Invoke($"{i.Nom} pose en {duree.ElapsedMilliseconds} ms ({i.Lectures})");
        }
        return new BilanIndexLectures(crees, deja, absents, chrono.ElapsedMilliseconds);
    }

    private sealed record Existant(string Table, string Nom, List<string> Cles, string? Filtre);

    /// <summary>Un index deja la sert la lecture : meme nom, ou ses colonnes commencent par celles demandees, avec le meme filtre
    /// (des colonnes incluses demandees : seulement le meme nom, faute de les comparer).</summary>
    private static bool Couvre(Existant x, IndexLecture i)
        => string.Equals(x.Nom, i.Nom, StringComparison.OrdinalIgnoreCase)
           || (i.Inclus.Length == 0 && x.Cles.Count >= i.Cles.Length && x.Cles.Take(i.Cles.Length).SequenceEqual(i.Cles, StringComparer.OrdinalIgnoreCase)
               && x.Filtre == Normaliser(i.Filtre));

    /// <summary>Un filtre compare sans ses blancs, ses parentheses ni sa casse : sys.indexes le rend reecrit (« ([X] IS NOT NULL) »).</summary>
    private static string? Normaliser(string? filtre)
        => filtre is null ? null : new string([.. filtre.Where(c => !char.IsWhiteSpace(c) && c is not '(' and not ')').Select(char.ToUpperInvariant)]);

    private static async Task<(Dictionary<string, HashSet<string>> Colonnes, List<Existant> Index)> ExistantsAsync(SqlConnection cn, CancellationToken ct)
    {
        var liste = string.Join(", ", Tous.Select(i => i.Table).Distinct(StringComparer.OrdinalIgnoreCase).Select(Sql.Texte));
        var colonnes = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand($"""
            SELECT t.name, c.name FROM sys.tables AS t JOIN sys.columns AS c ON c.object_id = t.object_id
            WHERE t.schema_id = SCHEMA_ID('v2') AND t.name IN ({liste});
            """, cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                if (!colonnes.TryGetValue(r.GetString(0), out var c)) colonnes[r.GetString(0)] = c = new(StringComparer.OrdinalIgnoreCase);
                c.Add(r.GetString(1));
            }
        var index = new List<Existant>();
        await using (var cmd = new SqlCommand($"""
            SELECT t.name, i.name, i.filter_definition,
                   (SELECT STRING_AGG(c.name, ',') WITHIN GROUP (ORDER BY ic.key_ordinal) FROM sys.index_columns AS ic
                    JOIN sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                    WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal > 0)
            FROM sys.indexes AS i JOIN sys.tables AS t ON t.object_id = i.object_id
            WHERE t.schema_id = SCHEMA_ID('v2') AND t.name IN ({liste}) AND i.type IN (1, 2);
            """, cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                index.Add(new Existant(r.GetString(0), r.GetString(1), [.. (r.IsDBNull(3) ? "" : r.GetString(3)).Split(',', StringSplitOptions.RemoveEmptyEntries)],
                                       r.IsDBNull(2) ? null : Normaliser(r.GetString(2))));
        return (colonnes, index);
    }
}

/// <summary>La pose des index des lectures, dernier geste d'un transfert, apres les tables et leurs reprises : un index se construit
/// une fois sur les lignes chargees, au lieu d'etre tenu a chaque lot. Rejouee a chaque passage (un transfert repris la retrouve).</summary>
internal sealed class IndexDesLecturesTransfert : IRepriseTransfert
{
    public string Nom => "index des lectures";
    public string Story => "REC-001";
    public int Rang => 100;
    public bool ApresLesTables => true;
    public IEnumerable<RegleTable> Regles => [];

    public async Task<BilanRepriseTransfert> ExecuterAsync(ContexteReprise contexte, CancellationToken ct)
    {
        var b = await IndexDesLectures.PoserAsync(contexte.ConnexionV3, ct);
        return new BilanRepriseTransfert(b.Crees.Count == 0 && b.DejaLa.Count > 0, b.Detail, [], []);
    }
}
