using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Outils.Copie;
using RigV3.Serveur.Import;

namespace RigV3.Repetition;

/// <summary>
/// LES RELANCES ET INJONCTIONS DES SURVEILLANCES DE RIG v2, DANS UN JEU DE DEV A SOI (lot 10 du plan-9ec7f16d, 23/12/2026) : toutes les demandes RSURV (relances) et
/// ISURV (injonctions) nees depuis le 01/01/2025, et les reglages des surveillances en entier -- la copie partagee n'en garde que 200 lignes, et il lui manque les
/// requetes de recherche (SqlSelect) de la plupart des natures --, puis les dossiers relances, en entier. C'est ce qui permet de COMPTER ce qui passe vraiment par
/// PROC_RSURV et PROC_ISURV, par nature et numero de relance, puis de TIRER AU SORT les demandes a rejouer (<see cref="Tirage"/> : meme tirage a chaque appel).
/// </summary>
public static partial class JeuDeCopie
{
    private static CasCopie[] Surveillances() =>
    [
        new("surveillances : NATURE_DILIGENCE_PARAM", "NATURE_DILIGENCE_PARAM", "1 = 1", 10_000),
        new("surveillances : NATURE_DILIGENCE_GROUPE_PARAM", "NATURE_DILIGENCE_GROUPE_PARAM", "1 = 1", 10_000),
        new("surveillances : NATURE_DILIGENCE_INDICATEURS", "NATURE_DILIGENCE_INDICATEURS", "1 = 1", 10_000),
        new("surveillances : DEMANDE", "DEMANDE", "DMND_CODE_PROSS IN ('RSURV', 'ISURV') AND DMND_DATE_CREATION >= '20250101'", 100_000),
        // Une injonction = une relance qui porte son instance (type « I<nature> ») : c'est elle qui dit la nature enjointe, le lot ne la nomme pas.
        new("surveillances : RELANCE_RCS des injonctions", "RELANCE_RCS", "RLCRC_ID_INSTN IS NOT NULL AND RLCRC_DATE_RELANCE >= '20250101'", 100_000),
    ];

    // Les relances par nature et les injonctions par type, chacune avec son rang au tirage (le hachage de son identifiant).
    private const string Rangs = """
        WITH d AS (
            SELECT DMND_ID_DMND AS Id, DMND_ID_DSRCS AS Dossier, DMND_ETAT_DEMANDE AS Etat, YEAR(DMND_DATE_CREATION) AS An,
                   CASE WHEN n > 0 THEN SUBSTRING(DMND_TEXTE_PARAMETRE, n + 16, CHARINDEX(CHAR(59), DMND_TEXTE_PARAMETRE + CHAR(59), n) - n - 16) ELSE '?' END AS Nature,
                   CASE WHEN r > 0 THEN SUBSTRING(DMND_TEXTE_PARAMETRE, r + 11, 1) ELSE '' END AS Relance
            FROM dbo.DEMANDE CROSS APPLY (SELECT CHARINDEX('NatureDiligence=', DMND_TEXTE_PARAMETRE) AS n, CHARINDEX('NumRelance=', DMND_TEXTE_PARAMETRE) AS r) AS x
            WHERE DMND_CODE_PROSS = 'RSURV' AND DMND_DATE_CREATION >= '20250101' AND DMND_ID_DMND_MERE IS NOT NULL
        ), r AS (SELECT *, ROW_NUMBER() OVER (PARTITION BY Nature, Relance ORDER BY HASHBYTES('SHA2_256', CONCAT('lot10-', Id))) AS Rang FROM d),
        i AS (SELECT x.RLCRC_ID_RLCRC AS Id, x.RLCRC_ID_INSTN AS Instance, x.RLCRC_TYPE_RELANCE AS Nature, YEAR(x.RLCRC_DATE_RELANCE) AS An, a.ACTRC_ID_DSRCS AS Dossier,
                     ROW_NUMBER() OVER (PARTITION BY x.RLCRC_TYPE_RELANCE ORDER BY HASHBYTES('SHA2_256', CONCAT('lot10-', x.RLCRC_ID_RLCRC))) AS Rang
              FROM dbo.RELANCE_RCS AS x JOIN dbo.DILIGENCE_RCS AS g ON g.DLGRC_ID_DLGRC = x.RLCRC_ID_DLGRC JOIN dbo.ACTION_RCS AS a ON a.ACTRC_ID_ACTRC = g.DLGRC_ID_ACTRC
              WHERE x.RLCRC_ID_INSTN IS NOT NULL AND x.RLCRC_DATE_RELANCE >= '20250101')

        """;

    /// <summary>Le compte par nature et numero de relance, et vingt demandes au plus de chacune, tirees au sort.</summary>
    private const string Tirage = Rangs + """
        SELECT 'RSURV' AS Processus, Nature, Relance, COUNT(*) AS Demandes, SUM(CASE WHEN Etat = 'V' THEN 1 ELSE 0 END) AS Validees, SUM(CASE WHEN An = 2026 THEN 1 ELSE 0 END) AS En2026,
               STRING_AGG(CASE WHEN Rang <= 20 THEN CONVERT(varchar(12), Id) END, ',') WITHIN GROUP (ORDER BY Rang) AS Tirees FROM r GROUP BY Nature, Relance
        UNION ALL
        SELECT 'ISURV', Nature, '', COUNT(*), COUNT(*), SUM(CASE WHEN An = 2026 THEN 1 ELSE 0 END),
               STRING_AGG(CASE WHEN Rang <= 20 THEN CONVERT(varchar(12), Instance) END, ',') WITHIN GROUP (ORDER BY Rang) FROM i GROUP BY Nature
        ORDER BY 1 DESC, 4 DESC
        """;

    /// <summary>
    /// Ce que la seconde passe copie, choisi dans la COPIE (qui a deja toutes les demandes et toutes les injonctions) et nomme par ses identifiants : la meme
    /// condition jouee dans RIG_DEV, table par table, tenait le serveur de dev plus de dix minutes (mesure du 23/12/2026).
    /// Dossiers : tous ceux des natures autres que SDCA, un SDCA sur quatre (le hachage du dossier), ceux des demandes et des injonctions tirees au sort.
    /// </summary>
    private const string Choix = Rangs + """
        SELECT 'dossier' AS Quoi, Dossier AS Id FROM r WHERE Dossier IS NOT NULL AND (Nature <> 'SDCA' OR Rang <= 20 OR ABS(CHECKSUM(CONVERT(varchar(12), Dossier))) % 4 = 0)
        UNION SELECT 'dossier', Dossier FROM i WHERE Rang <= 20 AND Dossier IS NOT NULL
        UNION SELECT 'demande', Id FROM r WHERE Rang <= 20
        UNION SELECT 'instance', Instance FROM i WHERE Rang <= 20
        """;

    /// <summary>
    /// Les dossiers choisis, en entier, les editions des relances tirees et les pieces des injonctions tirees. La recherche de RIG v2 lit une douzaine de tables par
    /// dossier (exercices, mentions, diligences, divergences, procedures...) : sans elles, sa liste et celle de la V3 seraient egales parce que vides.
    /// </summary>
    private static CasCopie[] DossiersChoisis(string dossiers, string demandes, string instances)
    {
        var actions = $"SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({dossiers})";
        var recommandes = $"SELECT DMNED_NUM_LRAR FROM dbo.DEMANDE_EDITION WHERE DMNED_ID_DMND IN ({demandes}) AND DMNED_NUM_LRAR IS NOT NULL";
        (string Table, string Filtre)[] enPlus =
        [
            ("DILIGENCE_RCS", $"DLGRC_ID_ACTRC IN ({actions})"), ("RELANCE_RCS", $"RLCRC_ID_DLGRC IN (SELECT DLGRC_ID_DLGRC FROM dbo.DILIGENCE_RCS WHERE DLGRC_ID_ACTRC IN ({actions}))"),
            ("DILIGENCE_RCS_EXCLUE", $"DLGEX_ID_DSRCS IN ({dossiers})"),
            ("DIVERGENCE", $"DIVER_ID_DSRCS IN ({dossiers})"), ("DIVERGENCE_DETAIL", $"DIVDET_ID_DIVER IN (SELECT DIVER_ID_DIVER FROM dbo.DIVERGENCE WHERE DIVER_ID_DSRCS IN ({dossiers}))"),
            ("PROCEDURE_COLLECTIVE", $"PRCLL_ID_DSRCS IN ({dossiers})"), ("PREVENTION", $"PREVE_ID_DSRCS IN ({dossiers})"),
            ("DEMANDE", $"DMND_ID_DSRCS IN ({dossiers}) AND DMND_ETAT_DEMANDE IN ('Q', 'W', 'I', 'N')"),
            ("DEMANDE_EDITION", $"DMNED_ID_DMND IN ({demandes})"), ("LIGNE_EDITION", $"LGEDT_ID_DMND IN ({demandes})"), ("LRAR_INFOS", $"LRARI_NUM_LRAR IN ({recommandes})"),
            ("INSTANCE", $"INSTN_ID_INSTN IN ({instances})"), ("PARTIE", $"PRT_ID_INSTN IN ({instances})"), ("CHEF_DEMANDE", $"CHFDM_ID_INSTN IN ({instances})"),
            ("DECISION_JUDICIAIRE", $"DCJDC_ID_INSTN IN ({instances})"), ("APPEL_AFFAIRE", $"APPAF_ID_INSTN IN ({instances})"), ("EVENEMENT_PROCEDURE", $"EVNPR_ID_INSTN IN ({instances})"),
        ];
        return
        [
            .. PreparationDonneesDev.DossierEntierDe(dossiers).Select(c => c with { Nom = "surveillances, dossiers : " + c.Table, Lignes = 5_000_000 }),
            .. enPlus.Select(t => new CasCopie("surveillances, dossiers : " + t.Table, t.Table, t.Filtre, 5_000_000)),
        ];
    }

    /// <summary>Complete le jeu a soi, puis dit le compte et le tirage.</summary>
    public static async Task SurveillancesAsync(string fichier, string source, string? accord, TextWriter sortie, CancellationToken ct)
    {
        var jeu = PreparationDonneesDev.Lire(fichier) ?? throw new InvalidOperationException($"jeu a soi illisible : {fichier}");
        async Task CompleterAsync(CasCopie[] cas)
        {
            var bilan = await CompleterCopie.CompleterAsync(new OptionsCompleter
            {
                Source = source, Accord = accord, Copie = Chaine(jeu.Copie), BaseV3 = Chaine(jeu.BaseV3), Sortie = sortie, Elargir = new ElargissementCopie { Cas = cas },
            }, ct);
            foreach (var t in bilan?.Tables ?? []) sortie.WriteLine($"  {t.Table} : +{t.Copie} dans la copie, +{t.V3} dans la base V3");
            foreach (var n in bilan?.Notes ?? []) sortie.WriteLine("  note : " + n);
        }
        await CompleterAsync(Surveillances());
        await using var cn = new SqlConnection(Chaine(jeu.Copie));
        await cn.OpenAsync(ct);
        var choisis = new Dictionary<string, List<string>> { ["dossier"] = [], ["demande"] = [], ["instance"] = [] };
        await using (var choix = new SqlCommand(Choix, cn) { CommandTimeout = 0 })
        await using (var lu = await choix.ExecuteReaderAsync(ct))
            while (await lu.ReadAsync(ct)) choisis[lu.GetString(0)].Add(Convert.ToString(lu.GetValue(1), CultureInfo.InvariantCulture)!);
        sortie.WriteLine($"{choisis["dossier"].Count} dossiers, {choisis["demande"].Count} relances et {choisis["instance"].Count} injonctions choisis");
        await CompleterAsync(DossiersChoisis(string.Join(",", choisis["dossier"]), string.Join(",", choisis["demande"]), string.Join(",", choisis["instance"])));
        // Le registre au modele neuf (rcs.*) ne se complete pas ligne a ligne : son domaine se reimporte de la copie.
        var import = await MoteurImport.ImporterAsync(new OptionsImport(Chaine(jeu.Copie), Chaine(jeu.BaseV3)) { Refaire = true, Domaines = [Registre.Schema], Suivre = m => sortie.WriteLine("  import : " + m) }, ct);
        foreach (var e in import.Ecarts.Take(20)) sortie.WriteLine("  ecart : " + e.Texte);
        if (import.Etat != "Fini") throw new InvalidOperationException($"registre non reimporte ({import.Etat}) : {import.Motif}");

        await using var cmd = new SqlCommand(Tirage, cn) { CommandTimeout = 0 };
        await using var r = await cmd.ExecuteReaderAsync(ct);
        sortie.WriteLine("processus | nature | relance | depuis 2025 | validees | en 2026 | tirees au sort (demandes RSURV, instances ISURV)");
        while (await r.ReadAsync(ct)) sortie.WriteLine(string.Join(" | ", Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture))));
    }
}
