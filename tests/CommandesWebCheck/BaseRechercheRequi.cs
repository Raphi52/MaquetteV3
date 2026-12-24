using System.Diagnostics;
using System.IO;
using System.Text.Json;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;

// ============================================================ LA RECHERCHE DES RÉQUISITIONS FACE AU MOTEUR DE RIG v2 (lot 22 du plan-9ec7f16d, 23/12/2026)
// Sur la copie de RIG_DEV, chaque recherche se joue deux fois : la V3 (RechercheEntreprisesRequi.cs, qui lit les fiches) et la requête que le moteur de
// RIG v2 compose (CriteresEntreprise.cls, CreerRequeteSQLEtab2) sur SON index de mots, RIG_MOTS_DIRECTEURS_ENTRP. Mêmes fiches attendues, aucune perdue.
internal static partial class BancRequisitions
{
    /// <summary>Types de mot de l'index (Mots.cls, enuTypeMots) : la raison sociale et le dirigeant.</summary>
    private const int MotRaison = 2, MotDirigeant = 6;

    public static async Task ChercherCommeRigAsync(Action<bool, string> exiger, Action<string> note, int combien)
    {
        if (await OuvrirAsync() is not { } ouverte) { note("recherche des réquisitions comparée à RIG v2 : pas de copie de dev joignable"); return; }
        await using var _ = ouverte.Base;
        _cn = ouverte.Base;
        var v2 = JsonDocument.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json"))).RootElement.GetProperty("copie").GetString()!;
        Task<List<object[]>> V2(string sql, params (string, object?)[] p) => LireAsync(sql.Replace("dbo.", $"[{v2}].dbo.", StringComparison.Ordinal), p);
        if ((await V2("SELECT TOP (1) 1 FROM dbo.RIG_MOTS_DIRECTEURS_ENTRP")).Count == 0) { note("recherche des réquisitions : la copie n'a pas l'index de mots de RIG v2"); return; }

        // Les mots cherchés : ceux de l'index, d'un seul tenant, portés par peu de fiches, pris à intervalle régulier.
        async Task<string[]> Mots(int type, int combien) => [.. (await V2("""
            SELECT m FROM (SELECT m, ROW_NUMBER() OVER (ORDER BY m) AS n, COUNT(*) OVER () AS t FROM (SELECT MDENTRP_MOT AS m FROM dbo.RIG_MOTS_DIRECTEURS_ENTRP
                WHERE MDENTRP_TYPE_MOT = @t AND LEN(MDENTRP_MOT) BETWEEN 4 AND 11 AND MDENTRP_MOT NOT LIKE '%[^a-z]%' GROUP BY MDENTRP_MOT HAVING COUNT(DISTINCT MDENTRP_ID_RPRTR) <= 300) AS x) AS y
            WHERE n % (1 + t / @k) = 0
            """, ("@t", type), ("@k", combien))).Select(l => (string)l[0])];

        // Ce que RIG v2 trouve : les dossiers et les non-inscrits dont LE PLUS de mots répondent (RetournerFideliteSuivante), radiés compris.
        async Task<HashSet<string>> CommeRig(int type, string[] mots, bool phonetique, bool etendre)
        {
            string Mot(string m) => (phonetique, etendre) switch
            {
                (false, false) => $"MDENTRP_MOT = '{m}'", (false, true) => $"LEFT(MDENTRP_MOT, {m.Length}) = '{m}'",
                (true, false) => $"SOUNDEX(MDENTRP_MOT) = SOUNDEX('{m}')", _ => $"SOUNDEX(LEFT(MDENTRP_MOT, {m.Length})) = SOUNDEX('{m}')",
            };
            var nb = string.Join(" + ", mots.Select(m => $"MAX(CASE WHEN {Mot(m)} THEN 1 ELSE 0 END)"));
            return [.. (await V2($"""
                WITH t AS (SELECT MDENTRP_ID_RPRTR AS r, {nb} AS nb FROM dbo.RIG_MOTS_DIRECTEURS_ENTRP WHERE MDENTRP_TYPE_MOT = {type} AND ({string.Join(" OR ", mots.Select(Mot))}) GROUP BY MDENTRP_ID_RPRTR),
                     f AS (SELECT CONCAT('D', DSSRC_ID_DSRCS) AS f, nb FROM t JOIN dbo.DOSSIER_RCS ON DSSRC_ID_RPRTR = r UNION ALL SELECT CONCAT('N', NINSC_ID_NINSC), nb FROM t JOIN dbo.NON_INSCRIT ON NINSC_ID_RPRTR = r)
                SELECT f FROM f WHERE nb = (SELECT MAX(nb) FROM f)
                """)).Select(l => (string)l[0])];
        }

        var durees = new List<long>();
        async Task<(HashSet<string> Fiches, int Total)> V3(RechercheEntreprises r)
        {
            var montre = Stopwatch.StartNew();
            var lues = await LectureEntreprisesRequi.LireAsync(_cn, r, default);
            durees.Add(montre.ElapsedMilliseconds);
            return ([.. lues.Lignes.Select(e => (e.NonInscrit ? "N" : "D") + e.Id)], lues.Total);
        }
        static RechercheEntreprises Vide() => new("", "", "", "", "", "", true, 500) { Moteur = true, NonInscrits = true };

        // L'index de RIG v2 garde les mots d'un nom changé depuis, et ceux d'une autre fiche de la même personne : la fiche ne porte plus TOUS les mots
        // cherchés, là où RIG v2 indexe ce critère (Indexation.cls) : son nom, ses enseignes, le nom de ses procédures collectives ; ses dirigeants quand
        // c'est un dirigeant qu'on cherche. Un mot de deux ne suffit pas : « yves jean » excusait 12144, où Jean n'est plus dirigeant (24/12/2026).
        async Task<bool> PerimeeAsync(string fiche, RechercheEntreprises r)
        {
            var c = fiche[0] == 'D' ? "ID_DSRCS" : "ID_NINSC";
            var textes = await LireAsync($"""
                SELECT CONCAT(e.Denomination, ' ', e.Patronyme, ' ', e.Prenom, ' ', e.NomUsage, ' ', e.Sigle, ' ', e.ComplementDenomination) FROM {(fiche[0] == 'D' ? "rcs.Dossier" : "rcs.NonInscrit")} AS s JOIN rcs.Identite AS e ON e.Id = s.IdIdentite WHERE s.Id = @i
                UNION ALL SELECT CONCAT(Denomination, ' ', DenominationAbregee, ' ', Sigle, ' ', Enseigne, ' ', NomCommercial) FROM rcs.InscritMoral WHERE 'ID_DSRCS' = '{c}' AND IdDossier = @i
                UNION ALL SELECT CONCAT(t.Enseigne, ' ', t.NomCommercial) FROM rcs.Etablissement AS t JOIN rcs.Dossier AS o ON o.Id = t.IdDossier WHERE {(fiche[0] == 'D' ? "o.Id" : "o.NumeroNonInscrit")} = @i
                UNION ALL SELECT CONCAT(g.Patronyme, ' ', g.Prenoms, ' ', g.NomUsage, ' ', g.Pseudonyme, ' ', g.Denomination, ' ', g.Sigle) FROM rcs.DirigeantNomme AS g JOIN rcs.Dossier AS o ON o.Id = g.IdDossier
                          WHERE {(fiche[0] == 'D' ? "o.Id" : "o.NumeroNonInscrit")} = @i AND (g.EstPhysique = 0 OR @dirigeant = 1)
                UNION ALL SELECT p.PRCLL_NOM_AFFAIRE FROM v2.PROCEDURE_COLLECTIVE AS p JOIN rcs.Identite AS mp ON mp.Id = p.PRCLL_ID_RPRTR JOIN rcs.Identite AS mc ON mc.IdPersonne = mp.IdPersonne JOIN rcs.Dossier AS o ON o.IdIdentite = mc.Id
                          WHERE {(fiche[0] == 'D' ? "o.Id" : "o.NumeroNonInscrit")} = @i
                """, ("@i", int.Parse(fiche[1..])), ("@dirigeant", r.Dirigeant.Length > 0));
            var mots = textes.SelectMany(l => RechercheEntreprisesRequi.MotsDe((string)l[0]).Append(string.Concat(RechercheEntreprisesRequi.MotsDe((string)l[0])))).Where(m => m.Length > 0).ToHashSet();
            bool Porte(string m) => r.Phonetique ? mots.Any(x => Sonne(x) == Sonne(m)) : r.Etendre ? mots.Any(x => x.StartsWith(m, StringComparison.Ordinal)) : mots.Contains(m);
            return !RechercheEntreprisesRequi.MotsDe(r.RaisonSociale + " " + r.Dirigeant).All(Porte);
        }
        // SOUNDEX de SQL Server : la première lettre, puis trois chiffres.
        static string Sonne(string m)
        {
            static char Son(char c) => c switch { 'b' or 'f' or 'p' or 'v' => '1', 'c' or 'g' or 'j' or 'k' or 'q' or 's' or 'x' or 'z' => '2', 'd' or 't' => '3', 'l' => '4', 'm' or 'n' => '5', 'r' => '6', 'h' or 'w' => '-', _ => '0' };
            var (code, avant) = (m[0].ToString(), Son(m[0]));
            foreach (var c in m.Skip(1)) { var s = Son(c); if (s == '-') continue; if (s != '0' && s != avant && code.Length < 4) code += s; avant = s; }
            return code.PadRight(4, '0');
        }

        async Task Comparer(string quoi, IEnumerable<(string Dit, Func<Task<HashSet<string>>> Rig, RechercheEntreprises R)> recherches)
        {
            int jouees = 0, memes = 0, communes = 0;
            var perdues = new List<string>();
            int ajoutees = 0, perimees = 0;
            foreach (var (dit, rig, r) in recherches)
            {
                var attendues = await rig();
                if (attendues.Count is 0 or > 450) continue;
                var (lues, _) = await V3(r);
                jouees++;
                communes += attendues.Count(lues.Contains);
                ajoutees += lues.Count(f => !attendues.Contains(f));
                List<string> absentes = [.. attendues.Where(f => !lues.Contains(f))];
                if (absentes.Count == 0) { memes++; continue; }
                foreach (var f in absentes) { if (await PerimeeAsync(f, r)) perimees++; else perdues.Add($"{dit} : {f}"); }
            }
            exiger(jouees > 0 && perdues.Count == 0, $"réquisitions, {quoi} : les {communes} fiches que RIG v2 trouve en {jouees} recherches y sont, {memes} fois sur {jouees} ({ajoutees} en plus, {perimees} que l'index de RIG v2 garde sous un mot que la fiche ne porte plus"
                + (perdues.Count == 0 ? ")" : $") ; perdues : {string.Join(" ; ", perdues.Take(12))}"));
        }

        var raisons = await Mots(MotRaison, combien);
        var dirigeants = await Mots(MotDirigeant, combien);
        await Comparer("raison sociale", raisons.Select(m => (m, (Func<Task<HashSet<string>>>)(() => CommeRig(MotRaison, [m], false, false)), Vide() with { RaisonSociale = m })));
        await Comparer("dirigeant", dirigeants.Select(m => (m, (Func<Task<HashSet<string>>>)(() => CommeRig(MotDirigeant, [m], false, false)), Vide() with { Dirigeant = m })));
        await Comparer("phonétique", raisons.Take(25).Select(m => (m, (Func<Task<HashSet<string>>>)(() => CommeRig(MotRaison, [m], true, false)), Vide() with { RaisonSociale = m, Phonetique = true }))
            .Concat(dirigeants.Take(25).Select(m => (m, (Func<Task<HashSet<string>>>)(() => CommeRig(MotDirigeant, [m], true, false)), Vide() with { Dirigeant = m, Phonetique = true }))));
        await Comparer("étendre (le début du mot)", raisons.Where(m => m.Length > 5).Take(25).Select(m => m[..5])
            .Select(m => (m, (Func<Task<HashSet<string>>>)(() => CommeRig(MotRaison, [m], false, true)), Vide() with { RaisonSociale = m, Etendre = true })));

        // Le nom de la procédure collective (IndexEntrepriseFromID) : souvent l'enseigne ou l'ancien nom, que la fiche ne porte pas ailleurs.
        var procedures = (await V2($"""
            SELECT TOP ({combien}) MIN(MDENTRP_MOT) FROM dbo.RIG_MOTS_DIRECTEURS_ENTRP JOIN dbo.PROCEDURE_COLLECTIVE ON PRCLL_ID_RPRTR = MDENTRP_ID_RPRTR JOIN dbo.ENTREPRISE ON ENTRP_ID_RPRTR = MDENTRP_ID_RPRTR
            WHERE MDENTRP_TYPE_MOT = {MotRaison} AND LEN(MDENTRP_MOT) BETWEEN 5 AND 11 AND MDENTRP_MOT NOT LIKE '%[^a-z]%' AND MDENTRP_MOT NOT IN ('enseigne', 'commercial', 'exploitant', 'entreprise', 'societe')
              AND CONCAT(' ', REPLACE(PRCLL_NOM_AFFAIRE, '"', ' '), ' ') COLLATE SQL_Latin1_General_CP1_CI_AI LIKE '% ' + MDENTRP_MOT + ' %'
              AND CONCAT(ENTRP_DESIGNATION, ' ', ENTRP_PATRONYME, ' ', ENTRP_PRENOM, ' ', ENTRP_SIGLE, ' ', ENTRP_COMPLEMENT_DESIGN) COLLATE SQL_Latin1_General_CP1_CI_AI NOT LIKE '%' + MDENTRP_MOT + '%'
            GROUP BY PRCLL_ID_PRCLL ORDER BY PRCLL_ID_PRCLL DESC
            """)).Select(l => (string)l[0]).Distinct();
        await Comparer("nom d'une procédure collective", procedures.Select(m => (m, (Func<Task<HashSet<string>>>)(() => CommeRig(MotRaison, [m], false, false)), Vide() with { RaisonSociale = m })));

        // Deux mots d'une même fiche, dans l'ordre inverse : seules les fiches qui portent les deux.
        var paires = (await V2($"""
            SELECT TOP ({combien}) MIN(MDENTRP_MOT), MAX(MDENTRP_MOT) FROM dbo.RIG_MOTS_DIRECTEURS_ENTRP WHERE MDENTRP_TYPE_MOT = 6 AND LEN(MDENTRP_MOT) BETWEEN 4 AND 12 AND MDENTRP_MOT NOT LIKE '%[^a-z]%'
            GROUP BY MDENTRP_ID_RPRTR HAVING COUNT(DISTINCT MDENTRP_MOT) > 1 ORDER BY MDENTRP_ID_RPRTR
            """)).Select(l => ((string)l[0], (string)l[1]));
        await Comparer("dirigeant en deux mots", paires.Select(p => ($"{p.Item2} {p.Item1}", (Func<Task<HashSet<string>>>)(() => CommeRig(MotDirigeant, [p.Item2, p.Item1], false, false)), Vide() with { Dirigeant = $"{p.Item2} {p.Item1}" })));

        // Un établissement qui n'est pas le siège : son adresse suffit, et une activité s'y cherche.
        var secondaires = await V2($"""
            SELECT TOP ({combien}) ADRBS_NUM_VOIE, ADRBS_NOM_VOIE, ADRBS_CODE_POSTAL, ETBLS_ID_DSRCS, ISNULL(LEFT(ACTVT_ACTIVITE_DECLAREE, 12), '') FROM dbo.ETABLISSEMENT JOIN dbo.ADRESSE_BASE ON ADRBS_ID_ADRBS = ETBLS_ID_ADRBS
            JOIN dbo.DOSSIER_RCS ON DSSRC_ID_DSRCS = ETBLS_ID_DSRCS JOIN dbo.ENTREPRISE ON ENTRP_ID_RPRTR = DSSRC_ID_RPRTR LEFT JOIN dbo.ACTIVITE ON ACTVT_ID_ACTVT = ETBLS_ID_ACTVT
            WHERE ETBLS_SUPPRIME = 0 AND ADRBS_NUM_VOIE <> '' AND LEN(ADRBS_NOM_VOIE) > 4 AND ADRBS_NOM_VOIE NOT LIKE '%[^A-Z ]%' AND ETBLS_ID_ADRBS <> ISNULL(ENTRP_ID_ADRBS, 0)
            ORDER BY ETBLS_ID_ETBLS
            """);
        async Task<HashSet<string>> AdresseRig(object[] l, bool activite)
        {
            var voie = ((string)l[1]).Split(' ', StringSplitOptions.RemoveEmptyEntries).MaxBy(m => m.Length)!;
            var lieu = $"""
                JOIN dbo.ADRESSE_BASE ON ADRBS_ID_ADRBS = ETBLS_ID_ADRBS LEFT JOIN dbo.ACTIVITE ON ACTVT_ID_ACTVT = ETBLS_ID_ACTVT WHERE ETBLS_SUPPRIME = 0 AND ADRBS_CODE_POSTAL LIKE '%' + @c + '%'
                  AND (ADRBS_NUM_VOIE = @n OR ADRBS_NUM_VOIE LIKE '% ' + @n OR ADRBS_NUM_VOIE LIKE @n + ' %') AND ADRBS_NOM_VOIE COLLATE SQL_Latin1_General_CP1_CI_AI LIKE '%' + @v + '%'
                  {(activite ? "AND ACTVT_ACTIVITE_DECLAREE COLLATE SQL_Latin1_General_CP1_CI_AI LIKE '%' + @a + '%'" : "")}
                """;
            return [.. (await V2($"SELECT DISTINCT CONCAT('D', ETBLS_ID_DSRCS) FROM dbo.ETABLISSEMENT {lieu} AND ETBLS_ID_DSRCS IS NOT NULL UNION SELECT CONCAT('N', ETBLS_ID_NINSC) FROM dbo.ETABLISSEMENT {lieu} AND ETBLS_ID_NINSC IS NOT NULL",
                ("@c", l[2]), ("@n", l[0]), ("@v", voie), ("@a", l[4]))).Select(x => (string)x[0])];
        }
        RechercheEntreprises Lieu(object[] l) => Vide() with { NumVoie = (string)l[0], Adresse = ((string)l[1]).Split(' ', StringSplitOptions.RemoveEmptyEntries).MaxBy(m => m.Length)!, CodePostal = (string)l[2] };
        await Comparer("adresse d'un établissement secondaire", secondaires.Select(l => ($"{l[3]}", (Func<Task<HashSet<string>>>)(() => AdresseRig(l, false)), Lieu(l))));
        await Comparer("activité d'un établissement secondaire", secondaires.Where(l => ((string)l[4]).Length > 5).Select(l => ($"{l[3]}", (Func<Task<HashSet<string>>>)(() => AdresseRig(l, true)), Lieu(l) with { Activite = (string)l[4] })));
        note($"recherche des réquisitions sur la copie : {durees.Order().ElementAt(durees.Count / 2)} ms au milieu, {durees.Max()} ms au pire, en {durees.Count} recherches");
    }
}
