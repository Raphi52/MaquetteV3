using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Repetition;

/// <summary>
/// REJOUER LES RELANCES DES SURVEILLANCES DE RIG v2 DANS LA V3 (lot 10 du plan-9ec7f16d, 23/12/2026), sur le jeu a soi que « surveillances » a complete (JeuDeSurveillances.cs) :
///   1. RECULER : la copie de RIG_DEV est dupliquee telle quelle (« _avant »), puis elle et la base V3 reviennent a la veille des relances de 2025-2026 : relances
///      retirees, diligences closes, exercices relances rendus a leur etat, et tout ce qui est passe sur ces dossiers DEPUIS leur relance (depot, radiation, cessation,
///      dissolution, procedure, prevention, demande en attente) defait. Le registre de la V3 se reimporte ensuite de la copie ;
///   2. COMPARER LES LISTES : pour chaque surveillance, la requete de RIG v2 (SqlSelect de la nature et son filtre) jouee sur la copie en base V2, contre la liste de la V3 ;
///      puis, temoin independant de notre lecture du code, les dossiers que RIG v2 a VRAIMENT relances : la liste de la V3 doit tous les proposer ;
///   3. REJOUER les demandes tirees au sort par l'ecran « Relances des surveillances », et comparer chaque ligne ecrite a celle de RIG v2.
/// Rien n'est ecrit dans RIG_DEV ni dans le jeu partage. La sortie porte de vrais noms : elle ne se commite pas.
/// </summary>
internal static partial class RejouerFormalite
{
    private const string NaturesRelancees = "'SDCA', 'SAGREM', 'SPERT', 'SDEADPM', 'SDIVBE47', 'SDUREE', 'SASSOSCI', 'SRCAP', 'S123-130'";

    // Les dossiers relances et la date de la relance a rejouer : celle de la demande tiree au sort, sinon la premiere.
    private const string DossiersRelances = """
        IF OBJECT_ID('tempdb..#d') IS NOT NULL DROP TABLE #d;
        WITH d AS (
            SELECT DMND_ID_DMND AS Id, DMND_ID_DSRCS AS Dossier, CONVERT(date, DMND_DATE_CREATION) AS Le,
                   CASE WHEN n > 0 THEN SUBSTRING(DMND_TEXTE_PARAMETRE, n + 16, CHARINDEX(CHAR(59), DMND_TEXTE_PARAMETRE + CHAR(59), n) - n - 16) END AS Nature
            FROM {AVANT}.dbo.DEMANDE CROSS APPLY (SELECT CHARINDEX('NatureDiligence=', DMND_TEXTE_PARAMETRE) AS n) AS x
            WHERE DMND_CODE_PROSS = 'RSURV' AND DMND_DATE_CREATION >= '20250101' AND DMND_ID_DMND_MERE IS NOT NULL AND DMND_ID_DSRCS IS NOT NULL AND DMND_ETAT_DEMANDE = 'V'
        ), r AS (SELECT *, ROW_NUMBER() OVER (PARTITION BY Nature ORDER BY HASHBYTES('SHA2_256', CONCAT('lot10-', Id))) AS Rang FROM d)
        SELECT Dossier, Le, Nature INTO #d FROM (SELECT Dossier, Le, Nature, ROW_NUMBER() OVER (PARTITION BY Dossier ORDER BY CASE WHEN Rang <= 20 THEN 0 ELSE 1 END, Le) AS n FROM r) AS x WHERE n = 1;
        """;

    // Les tables que le registre neuf n'a pas prises : defaites dans la copie (dbo) et dans la base V3 (v2).
    private const string DefaireDepuis = """
        {PROCEDURES}
        UPDATE p SET PREVE_ID_DSRCS = NULL FROM {S}.PREVENTION AS p JOIN #d AS d ON d.Dossier = p.PREVE_ID_DSRCS WHERE p.PREVE_DATE_CLOTURE IS NULL;
        UPDATE q SET DMND_ETAT_DEMANDE = 'S', DMND_EN_COURS = 0 FROM {S}.DEMANDE AS q JOIN #d AS d ON d.Dossier = q.DMND_ID_DSRCS WHERE q.DMND_DATE_CREATION >= d.Le AND q.DMND_ETAT_DEMANDE IN ('Q', 'W', 'I', 'N');
        """;

    private static string ProceduresDefaites(string schema) => schema == "dbo"
        ? "UPDATE p SET PRCLL_ID_DSRCS = NULL FROM dbo.PROCEDURE_COLLECTIVE AS p JOIN #d AS d ON d.Dossier = p.PRCLL_ID_DSRCS WHERE COALESCE(p.PRCLL_DATE_OUVERTURE, p.PRCLL_DATE_SAUVEGARDE, p.PRCLL_DATE_SOLUTION, '99991231') >= d.Le;"
        : "UPDATE p SET IdDossier = NULL FROM pcol.ProcedureCollective AS p JOIN #d AS d ON d.Dossier = p.IdDossier WHERE COALESCE(p.DateOuverture, p.DateSauvegarde, p.DateSolution, '99991231') >= d.Le;";

    private const string Reculer = $$"""
        UPDATE p SET INSPM_DATE_DISSOLUTION = NULL, INSPM_DATE_FORMALITE_DISSOLUTION = NULL FROM dbo.INSCRIT_PM AS p JOIN #d AS d ON d.Dossier = p.INSPM_ID_DSRCS WHERE p.INSPM_DATE_FORMALITE_DISSOLUTION >= d.Le;
        UPDATE v SET DIVER_STATUS = 0 FROM dbo.DIVERGENCE AS v JOIN #d AS d ON d.Dossier = v.DIVER_ID_DSRCS WHERE d.Nature = 'SDIVBE47' AND v.DIVER_DATE_TRAITEMENT >= d.Le;
        SELECT r.RLCRC_ID_RLCRC AS Relance, g.DLGRC_ID_DLGRC AS Diligence, g.DLGRC_ID_ACTRC AS Action, g.DLGRC_NATURE_DILIGENCE AS Nature INTO #r
        FROM dbo.RELANCE_RCS AS r JOIN dbo.DILIGENCE_RCS AS g ON g.DLGRC_ID_DLGRC = r.RLCRC_ID_DLGRC JOIN dbo.ACTION_RCS AS a ON a.ACTRC_ID_ACTRC = g.DLGRC_ID_ACTRC JOIN #d AS d ON d.Dossier = a.ACTRC_ID_DSRCS
        WHERE r.RLCRC_DATE_RELANCE >= d.Le AND (r.RLCRC_NUM_ORDRE = 1 OR g.DLGRC_NATURE_DILIGENCE LIKE 'SDIVBE%') AND g.DLGRC_NATURE_DILIGENCE IN ({{NaturesRelancees}});
        UPDATE e SET EXRCC_ID_DLGRC = NULL, EXRCC_ETAT_DCA = '00', EXRCC_DATE_RELANCE = NULL, EXRCC_DEPOSE = 0, EXRCC_NON_APPROBATION_COMPTES = 0, EXRCC_ID_DMND_RECLA = NULL FROM dbo.EXERCICE AS e WHERE e.EXRCC_ID_DLGRC IN (SELECT Diligence FROM #r);
        DELETE FROM dbo.RELANCE_RCS WHERE RLCRC_ID_DLGRC IN (SELECT Diligence FROM #r WHERE Nature NOT LIKE 'SDIVBE%') OR RLCRC_ID_RLCRC IN (SELECT Relance FROM #r);
        UPDATE dbo.DILIGENCE_RCS SET DLGRC_ETAT_DILIGENCE = CASE WHEN DLGRC_NATURE_DILIGENCE LIKE 'SDIVBE%' THEN '1' ELSE '9' END, DLGRC_ETAT_RELANCE = '2', DLGRC_DATE_REGULARISATION = NULL WHERE DLGRC_ID_DLGRC IN (SELECT Diligence FROM #r);
        -- L'action que la relance a creee (son arrivee est du jour) ; une action plus ancienne reste, RIG v2 la reprend.
        UPDATE a SET ACTRC_ETAT_ACTION = '1' FROM dbo.ACTION_RCS AS a JOIN #d AS d ON d.Dossier = a.ACTRC_ID_DSRCS WHERE a.ACTRC_ID_ACTRC IN (SELECT Action FROM #r WHERE Nature NOT LIKE 'SDIVBE%') AND a.ACTRC_DATE_ARRIVEE >= d.Le;
        UPDATE e SET EXRCC_DEPOSE = 0 FROM dbo.EXERCICE AS e JOIN #d AS d ON d.Dossier = e.EXRCC_ID_DSRCS WHERE EXISTS (SELECT 1 FROM dbo.DEPOT_RCS AS p WHERE p.DPTRC_ID_EXRCC = e.EXRCC_ID_EXRCC AND p.DPTRC_DATE >= d.Le);
        UPDATE e SET EXRCC_ID_DLGRC = NULL, EXRCC_ETAT_DCA = '00', EXRCC_DEPOSE = 0, EXRCC_NON_APPROBATION_COMPTES = 0, EXRCC_ID_DMND_RECLA = NULL FROM dbo.EXERCICE AS e WHERE e.EXRCC_ID_EXRCC IN (
            SELECT TRY_CONVERT(int, x.value) FROM {AVANT}.dbo.DEMANDE AS q JOIN #d AS d ON d.Dossier = q.DMND_ID_DSRCS CROSS APPLY (SELECT CHARINDEX('LstIdExer=', q.DMND_TEXTE_PARAMETRE) AS n) AS p
            CROSS APPLY STRING_SPLIT(SUBSTRING(q.DMND_TEXTE_PARAMETRE, p.n + 10, CHARINDEX(CHAR(59), q.DMND_TEXTE_PARAMETRE + CHAR(59), p.n) - p.n - 10), ',') AS x
            WHERE p.n > 0 AND q.DMND_CODE_PROSS = 'RSURV' AND q.DMND_ID_DMND_MERE IS NOT NULL AND CONVERT(date, q.DMND_DATE_CREATION) = d.Le);
        UPDATE e SET EXRCC_LIMITE_DEPOT = CONVERT(date, DATEADD(YEAR, 1, GETDATE())) FROM dbo.EXERCICE AS e JOIN #d AS d ON d.Dossier = e.EXRCC_ID_DSRCS WHERE e.EXRCC_LIMITE_DEPOT >= DATEADD(DAY, -15, d.Le) AND d.Nature = 'SDCA'
            AND NOT EXISTS (SELECT 1 FROM {AVANT}.dbo.DEMANDE AS q WHERE q.DMND_ID_DSRCS = d.Dossier AND q.DMND_CODE_PROSS = 'RSURV' AND CONVERT(date, q.DMND_DATE_CREATION) = d.Le AND CHARINDEX(CONCAT(',', e.EXRCC_ID_EXRCC, ','), REPLACE(q.DMND_TEXTE_PARAMETRE, 'LstIdExer=', ',')) > 0);
        DELETE x FROM dbo.MENTION_SPECIAL AS x JOIN dbo.MENTION_OBSERVATION AS m ON m.MNTOB_ID_MNOBS = x.MNTSP_ID_MNOBS JOIN #d AS d ON d.Dossier = m.MNTOB_ID_DSRCS WHERE m.MNTOB_DATE_MENTION >= d.Le;
        DELETE m FROM dbo.MENTION_OBSERVATION AS m JOIN #d AS d ON d.Dossier = m.MNTOB_ID_DSRCS WHERE m.MNTOB_DATE_MENTION >= d.Le;
        UPDATE s SET DSSRC_DATE_RADIATION = NULL, DSSRC_ETAT_DOSSIER = '1' FROM dbo.DOSSIER_RCS AS s JOIN #d AS d ON d.Dossier = s.DSSRC_ID_DSRCS WHERE s.DSSRC_DATE_RADIATION >= d.Le;
        UPDATE s SET DSSRC_DATE_CESSATION = NULL, DSSRC_DATE_FORMALITE_CESS = NULL FROM dbo.DOSSIER_RCS AS s JOIN #d AS d ON d.Dossier = s.DSSRC_ID_DSRCS WHERE s.DSSRC_DATE_FORMALITE_CESS >= d.Le;
        UPDATE m SET MNTOB_DIFFUSABLE = 1 FROM dbo.MENTION_OBSERVATION AS m JOIN #d AS d ON d.Dossier = m.MNTOB_ID_DSRCS WHERE d.Nature = 'SAGREM' AND m.MNTOB_CODE_MENTION IN ('AAAAC', 'ASCS') AND m.MNTOB_DATE_MENTION < d.Le;
        """;

    /// <summary>La base du jeu, ouverte sur le SQL Server des bancs ; refuse le jeu partage.</summary>
    private static (DonneesDev Jeu, Func<string, SqlConnection> Base) JeuASoi(string fichier)
    {
        if (Path.GetFullPath(fichier).Equals(Path.GetFullPath(PreparationDonneesDev.FichierParDefaut), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("--fichier doit nommer un jeu A SOI, pas celui de tous.");
        var jeu = PreparationDonneesDev.Lire(fichier) ?? throw new InvalidOperationException($"jeu a soi illisible : {fichier}");
        var chaine = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        BaseJetable.ExigerServeurLocal(chaine.ConnectionString);
        if (chaine.DataSource != jeu.Serveur) throw new InvalidOperationException($"le jeu est sur {jeu.Serveur}, RIGV3_SQL vise {chaine.DataSource}.");
        return (jeu, nom => new SqlConnection(new SqlConnectionStringBuilder(chaine.ConnectionString) { InitialCatalog = nom }.ConnectionString));
    }

    internal static async Task ReculerSurveillancesAsync(string fichier, TextWriter sortie)
    {
        var (jeu, ouvrir) = JeuASoi(fichier);
        var avant = jeu.Copie + "_avant";
        await JeuDeCopie.DupliquerSiAbsenteAsync(jeu.Copie, avant, CancellationToken.None);
        async Task JouerAsync(string nom, string schema, string sql)
        {
            await using var cn = ouvrir(nom);
            await cn.OpenAsync();
            foreach (var lot in new[] { DossiersRelances.Replace("{AVANT}", $"[{avant}]", StringComparison.Ordinal), DefaireDepuis.Replace("{S}", schema, StringComparison.Ordinal).Replace("{PROCEDURES}", ProceduresDefaites(schema), StringComparison.Ordinal), sql.Replace("{AVANT}", $"[{avant}]", StringComparison.Ordinal) }.Where(x => x.Length > 0))
            {
                await using var cmd = new SqlCommand(lot, cn) { CommandTimeout = 0 };
                sortie.WriteLine($"  {nom}, {schema} : {await cmd.ExecuteNonQueryAsync()} ligne(s) reculee(s)");
            }
        }
        await JouerAsync(jeu.Copie, "dbo", Reculer);
        await JouerAsync(jeu.BaseV3, "v2", "");
        var import = await MoteurImport.ImporterAsync(new OptionsImport(ouvrir(jeu.Copie).ConnectionString, ouvrir(jeu.BaseV3).ConnectionString) { Refaire = true, Domaines = [Registre.Schema] });
        if (import.Etat != "Fini") throw new InvalidOperationException($"registre non reimporte ({import.Etat}) : {import.Motif} {string.Join(" ; ", import.Ecarts.Take(5))}");
        sortie.WriteLine("recul fait, registre reimporte");
    }

    /// <summary>La liste de chaque surveillance : RIG v2 sur la copie, la V3 sur sa base ; puis les dossiers vraiment relances. 0 : aucune difference.</summary>
    internal static async Task<int> ComparerListesAsync(string fichier, TextWriter sortie)
    {
        var (jeu, ouvrir) = JeuASoi(fichier);
        await using var v2 = ouvrir(jeu.Copie);
        await using var v3 = ouvrir(jeu.BaseV3);
        await v2.OpenAsync();
        await v3.OpenAsync();
        var maintenant = DateTime.Now;
        var reels = (await LireAsync(v2, $"""
            SELECT DISTINCT DMND_ID_DSRCS AS Dossier, CASE WHEN n > 0 THEN SUBSTRING(DMND_TEXTE_PARAMETRE, n + 16, CHARINDEX(CHAR(59), DMND_TEXTE_PARAMETRE + CHAR(59), n) - n - 16) END AS Nature
            FROM [{jeu.Copie}_avant].dbo.DEMANDE CROSS APPLY (SELECT CHARINDEX('NatureDiligence=', DMND_TEXTE_PARAMETRE) AS n) AS x
            WHERE DMND_CODE_PROSS = 'RSURV' AND DMND_DATE_CREATION >= '20250101' AND DMND_ID_DMND_MERE IS NOT NULL AND DMND_ETAT_DEMANDE = 'V' AND EXISTS (SELECT 1 FROM dbo.DIRIGEANT WHERE DRGNT_ID_DSRCS = DMND_ID_DSRCS)
            """)).ToLookup(r => T(r, "Nature"), r => Convert.ToInt32(r["Dossier"], CultureInfo.InvariantCulture));
        var ecarts = 0;
        // SRCAP exige sa date de cloture (OPE_SRCAP) : cinq ans, des deux cotes.
        var depuis = maintenant.Date.AddYears(-5);
        sortie.WriteLine("processus | surveillance | RIG v2 | V3 | differences | relances par RIG v2 depuis 2025 | proposees par la V3 | cochees d'office | bloquees");
        foreach (var processus in new[] { RechercheSurveillancesV2.Relance, RechercheSurveillancesV2.Injonction })
            foreach (var s in (await ListeSurveillancesV2.SurveillancesAsync(RechercheSurveillancesV2.Dans(v3), default)).Where(s => LecteurSurveillancesDossiers.Traite(s, processus)))
            {
                var liste = await ListeSurveillancesV2.LireAsync(v3, null, maintenant, s, processus, 999_999, default, depuis);
                var v3Ids = liste.Lignes.Select(l => l.Trouve.IdDossier).ToHashSet();
                // La requete de RIG v2, mot pour mot, dans la copie de sa base ; une surveillance d'Infogreffe n'en a pas (son jeu de donnees se lit en code).
                HashSet<int>? v2Ids = null;
                if (!liste.Nature.IndicateursInfogreffe && RechercheSurveillancesV2.Sql(liste.Nature, RechercheSurveillancesV2.CriteresParDefaut(liste.Nature, processus, maintenant.Date, 999_999, depuis), processus,
                        processus == RechercheSurveillancesV2.Relance, maintenant, []) is { } sql)
                {
                    v2Ids = [];
                    await using var cmd = new SqlCommand("WITH " + sql.Resultats, v2) { CommandTimeout = 0 };
                    await using var r = await cmd.ExecuteReaderAsync();
                    while (await r.ReadAsync()) v2Ids.Add(Convert.ToInt32(r["DSSRC_ID_DSRCS"], CultureInfo.InvariantCulture));
                }
                // SRCAP : RIG v2 ne garde ensuite, en code, que NombreDCA bilans consecutifs sous la moitie du capital (NatureDiligence.parametre.cs:1359-1393) ; compte ici en SQL, sur la copie.
                if (v2Ids is not null && s.Nature == "SRCAP" && RechercheSurveillancesV2.NombreDca(liste.Nature) is { } nombre and not 1)
                    v2Ids.IntersectWith((await LireAsync(v2, """
                        WITH e AS (SELECT EXRCC_ID_DSRCS AS Dossier, CASE WHEN ISNULL(CHPSL_TOTAL_AUTRES_FONDS_PROPRES, 0) + ISNULL(CHPSL_TOTAL_CAPITAUX_PROPRES, 0) < ISNULL(CHPSL_CAPITAL_SOCIAL, 0) / 2 THEN 1 ELSE 0 END AS Sous,
                                          ROW_NUMBER() OVER (PARTITION BY EXRCC_ID_DSRCS ORDER BY EXRCC_DATE_CLOTURE DESC, EXRCC_ID_EXRCC) AS n
                                   FROM dbo.EXERCICE JOIN dbo.CHIFFRES_SEUILS ON CHPSL_ID_CHPSL = EXRCC_ID_CHPSL WHERE EXRCC_DEPOSE = 1 AND EXRCC_DATE_CLOTURE >= @depuis),
                             suite AS (SELECT Dossier, n - ROW_NUMBER() OVER (PARTITION BY Dossier ORDER BY n) AS Groupe FROM e WHERE Sous = 1)
                        SELECT DISTINCT Dossier FROM suite GROUP BY Dossier, Groupe HAVING COUNT(*) >= @nombre
                        """, ("@depuis", depuis), ("@nombre", nombre))).Select(r => Convert.ToInt32(r["Dossier"], CultureInfo.InvariantCulture)));
                var differences = v2Ids is null ? 0 : v2Ids.Except(v3Ids).Count() + v3Ids.Except(v2Ids).Count();
                ecarts += differences;
                var vraies = processus == RechercheSurveillancesV2.Relance ? reels[s.Nature].ToHashSet() : [];
                sortie.WriteLine($"{processus} | {s.Nature} | {(v2Ids is null ? liste.Refus is null ? "(donnees d'Infogreffe)" : "-" : v2Ids.Count)} | {v3Ids.Count} | {differences} | {vraies.Count} | {vraies.Count(v3Ids.Contains)} | {liste.Lignes.Count(l => l.CocheeDOffice)} | {liste.Lignes.Count(l => l.Blocage.Length > 0)}");
                if (differences > 0) sortie.WriteLine($"    RIG v2 seul : {string.Join(", ", v2Ids!.Except(v3Ids).Take(12))} ; V3 seule : {string.Join(", ", v3Ids.Except(v2Ids!).Take(12))}");
                if (vraies.Count == 0) continue;
                // Le jour de chaque vraie relance : « GETDATE() » de la requete vaut ce jour-la (une limite de depot, un delai echu, les N derniers exercices en dependent).
                var absents = new List<string>();
                foreach (var jour in (await LireAsync(v2, $"""
                    SELECT CONVERT(date, DMND_DATE_CREATION) AS Jour, DMND_ID_DSRCS AS Dossier FROM [{jeu.Copie}_avant].dbo.DEMANDE
                    WHERE DMND_CODE_PROSS = 'RSURV' AND DMND_DATE_CREATION >= '20250101' AND DMND_ID_DMND_MERE IS NOT NULL AND DMND_ETAT_DEMANDE = 'V' AND CONCAT(DMND_TEXTE_PARAMETRE, ';') LIKE @n
                    """, ("@n", $"%NatureDiligence={s.Nature};%"))).Where(r => vraies.Contains(Convert.ToInt32(r["Dossier"], CultureInfo.InvariantCulture))).GroupBy(r => (DateTime)r["Jour"]!))
                {
                    var date = $"CONVERT(datetime, '{jour.Key.AddHours(12):yyyy-MM-ddTHH:mm:ss}', 126)";
                    RechercheSurveillancesV2.Lecture ceJour = (sql, jeton, p) => RechercheSurveillancesV2.Dans(v3)(sql.Replace("GETDATE()", date, StringComparison.OrdinalIgnoreCase), jeton, p);
                    var proposes = (await RechercheSurveillancesV2.RechercherAsync(ceJour, jour.Key.AddHours(12), liste.Nature, processus, 999_999, default, jour.Key.AddYears(-5))).Dossiers.Select(t => t.IdDossier).ToHashSet();
                    absents.AddRange(jour.Select(r => Convert.ToInt32(r["Dossier"], CultureInfo.InvariantCulture)).Distinct().Where(x => !proposes.Contains(x)).Select(x => $"{x} ({jour.Key:dd/MM/yyyy})"));
                }
                sortie.WriteLine($"    au jour de chaque relance : {absents.Count} dossier(s) relance(s) par RIG v2 hors de la liste {(absents.Count == 0 ? "" : ": " + string.Join(", ", absents.Take(25)))}");
            }
        return ecarts == 0 ? 0 : 4;
    }

    // Les lignes d'une relance : la demande, l'action, la diligence, la relance N, les exercices, les editions et leur numero de recommande.
    private const string UneRelance = "RLCRC_NUM_ORDRE = @r AND CONVERT(date, RLCRC_DATE_RELANCE) = @j";
    private static readonly Table[] TablesRelance =
    [
        Meme("DEMANDE", "DMND_ID_DMND = @d", "DMND_ID_DMND"),
        Meme("ACTION_RCS", "ACTRC_ID_ACTRC = @a", "ACTRC_ID_ACTRC"),
        Meme("DILIGENCE_RCS", $"DLGRC_ID_ACTRC = @a AND DLGRC_NATURE_DILIGENCE = @n AND DLGRC_ID_DLGRC IN (SELECT RLCRC_ID_DLGRC FROM {{RELANCE_RCS}} WHERE {UneRelance})", "DLGRC_ID_DLGRC"),
        Meme("RELANCE_RCS", $"{UneRelance} AND RLCRC_ID_DLGRC IN (SELECT DLGRC_ID_DLGRC FROM {{DILIGENCE_RCS}} WHERE DLGRC_ID_ACTRC = @a AND DLGRC_NATURE_DILIGENCE = @n)", "RLCRC_ID_RLCRC"),
        Meme("EXERCICE", $"EXRCC_ID_DLGRC IN (SELECT DLGRC_ID_DLGRC FROM {{DILIGENCE_RCS}} WHERE DLGRC_ID_ACTRC = @a AND DLGRC_ID_DLGRC IN (SELECT RLCRC_ID_DLGRC FROM {{RELANCE_RCS}} WHERE {UneRelance}))", "EXRCC_DATE_CLOTURE"),
        Meme("DEMANDE_EDITION", "DMNED_ID_DMND = @d", "DMNED_ID_DMNED"),
        Meme("LRAR_INFOS", "LRARI_NUM_LRAR IN (SELECT DMNED_NUM_LRAR FROM {DEMANDE_EDITION} WHERE DMNED_ID_DMND = @d)", "LRARI_NUM_LRAR"),
    ];

    // Ce que RIG v2 a ecrit APRES la relance, sur les memes lignes : la suite de la surveillance, le depot des comptes, le service des editions, La Poste.
    private static bool PoseApresLaRelance(string colonne) => colonne is "DLGRC_ETAT_DILIGENCE" or "DLGRC_ETAT_RELANCE" or "DLGRC_DATE_REGULARISATION" or "DLGRC_ETAT_EDI" or "RLCRC_FACTURE" or "EXRCC_ETAT_DCA" or "EXRCC_DEPOSE"
        or "EXRCC_DATE_RELANCE" or "EXRCC_NON_APPROBATION_COMPTES" or "EXRCC_LIMITE_DEPOT" or "DMND_DATE_VALIDATION" or "DMND_DATE_MODIFICATION" or "LRARI_SMARTDATA" or "LRARI_MODE_TRAITEMENT"
        // L'agent, son imprimante et les fichiers que le service des editions range.
        or "DMNED_IMPRIMANTE" or "DMNED_UTILISATEUR" or "DMNED_INTERLOCUTEUR" or "DMNED_NUM_DOCUMENT_EDITION" or "DMNED_NUM_DOCUMENT_FLUX"
        || colonne.StartsWith("DMNED_PLIEUSE", StringComparison.Ordinal)
        || colonne.StartsWith("DMNED_PHASE", StringComparison.Ordinal) || colonne.StartsWith("DMNED_DATE", StringComparison.Ordinal) || colonne.StartsWith("DMNED_ETAT", StringComparison.Ordinal)
        || colonne.StartsWith("DMNED_NUM_GROUPE", StringComparison.Ordinal) || colonne.StartsWith("LRARI_DATE", StringComparison.Ordinal) || colonne.StartsWith("LRARI_TYPE_DATE", StringComparison.Ordinal);

    /// <summary>Rejoue vingt relances tirees au sort par surveillance (<paramref name="ids"/> : 0), ou celles nommees, et compare. 0 : aucun ecart.</summary>
    internal static async Task<int> RejouerSurveillancesAsync(IReadOnlyCollection<int> ids, Terrain terrain)
    {
        var (fichier, adresse, sortie) = (terrain.Jeu, terrain.Serveur, terrain.Sortie);
        var demandes = ids.Contains(0) ? null : string.Join(",", ids);
        var (jeu, ouvrir) = JeuASoi(fichier);
        await using var v2 = ouvrir(jeu.Copie + "_avant");
        await using var v3 = ouvrir(jeu.BaseV3);
        await v2.OpenAsync();
        await v3.OpenAsync();
        var tirees = await LireAsync(v2, $"""
            WITH d AS (SELECT q.*, CASE WHEN n > 0 THEN SUBSTRING(DMND_TEXTE_PARAMETRE, n + 16, CHARINDEX(CHAR(59), DMND_TEXTE_PARAMETRE + CHAR(59), n) - n - 16) END AS Nature,
                              CASE WHEN m > 0 THEN SUBSTRING(DMND_TEXTE_PARAMETRE, m + 11, 1) ELSE '1' END AS Relance
                       FROM dbo.DEMANDE AS q CROSS APPLY (SELECT CHARINDEX('NatureDiligence=', DMND_TEXTE_PARAMETRE) AS n, CHARINDEX('NumRelance=', DMND_TEXTE_PARAMETRE) AS m) AS x
                       WHERE DMND_CODE_PROSS = 'RSURV' AND DMND_DATE_CREATION >= '20250101' AND DMND_ID_DMND_MERE IS NOT NULL),
            r AS (SELECT *, ROW_NUMBER() OVER (PARTITION BY Nature, Relance ORDER BY HASHBYTES('SHA2_256', CONCAT('lot10-', DMND_ID_DMND))) AS Rang FROM d)
            SELECT * FROM r WHERE {(string.IsNullOrEmpty(demandes) ? "Rang <= 20" : $"DMND_ID_DMND IN ({demandes})")} ORDER BY Nature, Rang
            """);
        using var http = new HttpClient { BaseAddress = new Uri(adresse), Timeout = TimeSpan.FromMinutes(5) };
        http.DefaultRequestHeaders.Add("X-RigV3-Compte", jeu.Compte);
        var bilan = new SortedDictionary<string, (int Identiques, int Ecarts, int Hors)>(StringComparer.Ordinal);
        foreach (var d in tirees)
        {
            var nature = T(d, "Nature");
            var (b, idDemande) = (bilan.GetValueOrDefault(nature), T(d, "DMND_ID_DMND"));
            var debut = Convert.ToInt32((await LireAsync(v3, "SELECT ISNULL(MAX(DMND_ID_DMND), 0) AS n FROM {DEMANDE}")).Single()["n"], CultureInfo.InvariantCulture);
            var geste = new GesteEcran(TypeGeste.Agir, [$"{nature}:{T(d, "DMND_ID_DSRCS")}"], nature == "SRCAP"
                ? new Dictionary<string, string> { [LecteurSurveillancesDossiers.CritereCloture] = DateTime.Today.AddYears(-5).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) } : new Dictionary<string, string>()) { Nom = "Relancer" };
            var reponse = await http.PostAsJsonAsync(RoutesEcransGeneres.GestesPour(jeu.Greffe, "PROC_RSURV"), geste, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var texte = await reponse.Content.ReadAsStringAsync();
            var ecrite = (await LireAsync(v3, "SELECT TOP (1) * FROM {DEMANDE} WHERE DMND_ID_DMND > @i AND DMND_ID_DSRCS = @s AND DMND_CODE_PROSS = 'RSURV' ORDER BY DMND_ID_DMND", ("@i", debut), ("@s", d["DMND_ID_DSRCS"]))).SingleOrDefault();
            if (!reponse.IsSuccessStatusCode || ecrite is null)
            {
                sortie.WriteLine($"{nature} {idDemande} : NON REJOUEE, {(int)reponse.StatusCode} {texte}");
                bilan[nature] = b with { Hors = b.Hors + 1 };
                continue;
            }
            var ecarts = await ComparerRelanceAsync(v2, v3, d, ecrite, nature, sortie);
            sortie.WriteLine($"{nature} {idDemande} -> {T(ecrite, "DMND_NUM_DEMANDE")} : {ecarts} ecart(s)");
            bilan[nature] = ecarts == 0 ? b with { Identiques = b.Identiques + 1 } : b with { Ecarts = b.Ecarts + 1 };
        }
        sortie.WriteLine("surveillance | rejouees sans ecart | avec ecart | non rejouees");
        foreach (var (nature, b) in bilan) sortie.WriteLine($"{nature} | {b.Identiques} | {b.Ecarts} | {b.Hors}");
        return bilan.Values.All(b => b is { Ecarts: 0, Hors: 0 }) ? 0 : 4;
    }

    private static async Task<int> ComparerRelanceAsync(SqlConnection v2, SqlConnection v3, Dictionary<string, object?> d, Dictionary<string, object?> ecrite, string nature, TextWriter sortie)
    {
        var (jourV2, jourV3) = (Convert.ToDateTime(d["DMND_DATE_CREATION"], CultureInfo.InvariantCulture).Date, DateTime.Today);
        Task<List<Dictionary<string, object?>>> Lignes(SqlConnection cn, string requete, string ordre, Dictionary<string, object?> demande, DateTime jour) => LireAsync(cn, $"SELECT {requete} ORDER BY {ordre}",
            ("@d", demande["DMND_ID_DMND"]), ("@a", demande["DMND_ID_ACTRC"]), ("@n", nature), ("@r", T(d, "Relance")), ("@j", jour));
        // Une echeance se compare a son ecart du jour, en mois puis en jours (« Mois=1 », « Jour=15 »).
        static string Echeance(DateTime valeur, DateTime jour) => Enumerable.Range(0, 24).Where(m => jour.AddMonths(m) == valeur.Date).Select(m => $"JOUR+{m} mois").FirstOrDefault() ?? $"JOUR+{(valeur.Date - jour).Days} jours";
        var ecarts = 0;
        foreach (var t in TablesRelance)
        {
            var (avant, apres) = (await Lignes(v2, t.V2, t.Ordre, d, jourV2), await Lignes(v3, t.V3, t.Ordre, ecrite, jourV3));
            if (avant.Count != apres.Count) { ecarts++; sortie.WriteLine($"  ECART {t.Nom} : {avant.Count} ligne(s) en V2, {apres.Count} en V3"); }
            for (var i = 0; i < Math.Min(avant.Count, apres.Count); i++)
                foreach (var colonne in avant[i].Keys.Where(c => apres[i].ContainsKey(c) && !Ignoree(c) && !PoseApresLaRelance(c)))
                {
                    var (x, y) = (await NormaliserAsync(v2, "dbo", colonne, avant[i][colonne], jourV2), await NormaliserAsync(v3, "v3", colonne, apres[i][colonne], jourV3));
                    if (colonne == "RLCRC_DATE_LIMITE" && avant[i][colonne] is DateTime e2 && apres[i][colonne] is DateTime e3) (x, y) = (Echeance(e2, jourV2), Echeance(e3, jourV3));
                    // Le numero de diligence en fin de parametre : un identifiant ; RIG v2 ne l'ecrit que depuis 2026 (« -1 » un temps, faute d'etre encore sauve).
                    if (colonne == "DMND_TEXTE_PARAMETRE") (x, y) = (SansDiligence(x), SansDiligence(y));
                    // Les dates de cloture dans le nom d'une relance SDCA : la version de RIG v2 en service depuis 2026 les ecrit, les relances d'avant ne les portent pas.
                    if (colonne == "DMND_NOM" && !x.Contains("SDCA (", StringComparison.Ordinal)) y = System.Text.RegularExpressions.Regex.Replace(y, @"SDCA \([\d/,]+\) :", "SDCA :");
                    // Une action que la relance reprend (celle du signalement, celle d'une relance SDCA plus ancienne) : la meme des deux cotes, a sa vraie arrivee.
                    if (colonne is "ACTRC_DATE_ARRIVEE" or "ACTRC_NUM_ARRIVEE" && Convert.ToDateTime(d["DMND_DATE_CREATION"], CultureInfo.InvariantCulture).Date != (avant[i]["ACTRC_DATE_ARRIVEE"] as DateTime?)?.Date)
                        (x, y) = (Convert.ToString(avant[i][colonne], CultureInfo.InvariantCulture)!, Convert.ToString(apres[i][colonne], CultureInfo.InvariantCulture)!);
                    if (colonne == "DMNED_PARAMETRE_GENERATION") (x, y) = (Forme(x), Forme(y));
                    // « 8 » (courrier simple) : pose par RIG v2 tant que MODE_ENVOI_LRAR_ACTIF l'etait (jusqu'au 20/03/2026) ; ses relances depuis avril 2026 portent 0, comme la V3.
                    if (colonne == "DMNED_MODE_ENVOI" && x == "8") x = "";
                    if (colonne is "DMNED_NUM_LRAR" or "LRARI_NUM_LRAR") (x, y) = (Forme(x), Forme(y));
                    if (string.Equals(Blancs(x), Blancs(y), StringComparison.OrdinalIgnoreCase)) continue;
                    ecarts++;
                    sortie.WriteLine($"  ECART {t.Nom}[{i + 1}].{colonne} : V2 « {x} », V3 « {y} »");
                }
        }
        return ecarts;
    }

    private static string SansDiligence(string parametre) => System.Text.RegularExpressions.Regex.Replace(parametre, @";?IdDiligenceRcs=-?\d+", "");
}
