using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Import;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// L'ENVOI DU SOIR À EXPERIAN ET SON COMPTE RENDU (lot 28 du plan-30d57fd7, Serveur/Socle/Echanges/EnvoiExperian.cs et RejetsExperian.cs) : « EchangesCheck --envoi-experian [n] ».
// n vrais débiteurs de RIG_DEV tirés au sort (240 par défaut), toutes leurs inscriptions, et 24 vrais lots de surveillance ; puis autant de Lyon (RIG_RECETTE). La base V3 est remplie par l'import lui-même. Le code de
// RIG v2 2026.6.6, compilé tel quel (OracleV2/OracleExperian.proj), et la V3 font le même soir : fichier, flux et états comparés.
internal static partial class BancDemat
{
    private static readonly string[] VuesExperian = ["Infogreffe_Segment_AA_PS", "Infogreffe_Segment_PS", "InfoGreffe_ListeDebiteurs"];
    private static readonly string[] FonctionsExperian = ["InfoGreffe_ControleNumeroSIREN", "InfoGreffe_FormatMontant", "InfoGreffe_ReadCodeTypeInscription", "InfoGreffe_FormatNumeroInscription", "InfoGreffe_ReadCodePays",
        "InfoGreffe_ReadCodeSynonymeFormeJuridique", "InfoGreffe_ReadCodeTitreCodeActe", "InfoGreffe_ReadLibelleTitreCodeActe", "Infogreffe_Return_CodeGreffeDebiteurGagePartsSociales"];

    public static async Task EnvoiExperianAsync(string racine, string sourcesV2, Action<bool, string> exiger, int nombre)
    {
        var bin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-experian") + Path.DirectorySeparatorChar;
        var (code, dit) = await LancerRecues("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleExperian.proj"), "--nologo", "-v:q", $"-p:OutputPath={bin}", $"-p:SourcesV2={sourcesV2}");
        exiger(code == 0, "témoin : tout EdiSerpent de RIG v2 2026.6.6 (envoi et compte rendu) compilé tel quel" + (code == 0 ? "" : " : " + dit[..Math.Min(1500, dit.Length)]));
        if (code != 0) return;
        // Un tirage neuf à chaque passage ; RIGV3_GRAINE le rejoue.
        var graine = Environment.GetEnvironmentVariable("RIGV3_GRAINE") is { Length: > 0 } g ? g : Guid.NewGuid().ToString("N")[..8];
        // RIGV3_GREFFE n'en joue qu'un. Un greffe en panne ne cache pas le résultat de l'autre.
        foreach (var (greffe, source) in new[] { ("3801", RigDev), ("6901", new SqlConnectionStringBuilder(RigDev) { InitialCatalog = "RIG_RECETTE" }.ConnectionString) })
        {
            if (Environment.GetEnvironmentVariable("RIGV3_GREFFE") is { Length: > 0 } seul && seul != greffe) continue;
            try { await SoirExperianAsync(racine, sourcesV2, bin, greffe, source, graine, nombre, exiger); }
            catch (Exception e) when (e is SqlException or InvalidOperationException) { exiger(false, $"Experian {greffe} (graine {graine}) : essai interrompu : {e}"); }
        }
    }

    private static async Task SoirExperianAsync(string racine, string sourcesV2, string bin, string greffe, string source, string graine, int nombre, Action<bool, string> exigerTout)
    {
        void Exiger(bool ok, string quoi) => exigerTout(ok, $"Experian {greffe} : {quoi}");
        await using var commune = await BaseJetable.CreerAsync("ExperianEdi");
        await using var neuve = await BaseJetable.CreerAsync("ExperianGreffe");
        await using var temoin = await BaseJetable.CreerAsync("ExperianTemoin");
        var (cxEdi, cn, v2) = (commune.Connexion, neuve.Connexion, temoin.Connexion);
        foreach (var b in new[] { commune, neuve }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));

        await ExtraireExperianAsync(source, v2, sourcesV2, greffe, graine, nombre);
        var rapport = await MoteurImport.ImporterAsync(new OptionsImport(v2, cn));
        // D'autres colonnes de RIG_RECETTE sans règle d'import sortent selon le tirage : vidées, nommées, et l'import rejoué (lot 44, comme celles d'ExtraireExperianAsync).
        for (var essai = 0; essai < 3 && source != RigDev && rapport.Etat != "Fini"; essai++)
        {
            var inconnues = rapport.Ecarts.Select(e => Regex.Match(e.Texte, @"(\w+)\.(\w+) porte \d+ valeur\(s\) et n'est ni reprise")).ToList();
            if (inconnues.Count == 0 || inconnues.Any(m => !m.Success)) break;
            foreach (var m in inconnues) await Jouer(v2, $"UPDATE dbo.[{m.Groups[1].Value}] SET [{m.Groups[2].Value}] = NULL");
            Console.WriteLine($"  colonnes sans règle d'import, vidées : {string.Join(", ", inconnues.Select(m => m.Value.Split(' ')[0]).Distinct())}");
            rapport = await MoteurImport.ImporterAsync(new OptionsImport(v2, cn) { Refaire = true });
        }
        Exiger(rapport.Etat == "Fini", "la base V3 remplie par l'import" + (rapport.Etat == "Fini" ? $" ({rapport.Tables.Sum(t => t.Ecrites)} lignes)" : " : " + rapport.Motif?[..Math.Min(1500, rapport.Motif.Length)] + "\n" + string.Join("\n", rapport.Ecarts.Take(15).Select(e => "    " + e.Texte).Concat(rapport.Rejets.Take(15).Select(r => "    " + r)))));
        if (rapport.Etat != "Fini") return;

        var sortie = Directory.CreateTempSubdirectory("rigv3-experian-").FullName;
        try
        {
            async Task<(int Code, string Dit)> Temoin(params string[] ordre) => await LancerRecues(bin + "OracleExperian.exe", [v2.Replace("Trust Server Certificate", "TrustServerCertificate"), greffe, .. ordre]);
            string Ansi(byte[] o) => FluxSortants.Ansi.GetString(o);
            async Task<string> SoirV2()
            {
                var (code, dit) = await Temoin("envoyer", sortie);
                Exiger(code == 0 && dit.Contains("graves=0"), "le soir de RIG v2 joué" + (code == 0 && dit.Contains("graves=0") ? $" ({dit.Trim()})" : " : " + dit[..Math.Min(2500, dit.Length)]));
                return Ansi((byte[]?)await Scalaire(v2, "SELECT TOP (1) FICSOR_FICHIER FROM dbo.FICHIER_SORTANT ORDER BY FICSOR_ID_FICSOR DESC") ?? []);
            }
            var fichierV2 = await SoirV2();
            if (fichierV2.Length == 0) return;
            // Le mot de passe de transmission est dans le code de RIG v2 : lu dans son fichier, jamais écrit ici.
            var reglages = new EnvoiExperian.Reglages(fichierV2[67..75], "GR0", Path.Combine(sortie, "v3"), 0);

            await using var edi = new SqlConnection(cxEdi);
            await edi.OpenAsync();
            await using var bg = new SqlConnection(cn);
            await bg.OpenAsync();
            async Task<SqlConnection> Ouvrir(CancellationToken ct) { var c = new SqlConnection(cxEdi); await c.OpenAsync(ct); return c; }
            async Task<(string Fichier, IReadOnlyList<string> Erreurs)> SoirV3(DateTime? le = null)
            {
                var (nom, erreurs) = await EnvoiExperian.EmettreAsync(edi, bg, greffe, reglages, Ouvrir, () => le ?? DateTime.Now, default);
                return (Ansi(await File.ReadAllBytesAsync(Path.Combine(reglages.Dossier!, "INTERGR0", nom))), erreurs);
            }

            // La garde : des numéros que rien ne relie à un débiteur partiraient tous comme disparus.
            await Jouer(cn, "SELECT * INTO dbo.Gardes FROM edi.DebiteurExperian; DELETE FROM edi.DebiteurExperian");
            var refus = await Refus(() => SoirV3());
            Exiger(refus.Contains("aucun débiteur n'est relié") && await Combien(cxEdi, "edi.FluxSortant") == 0, $"une base sans lien entre débiteurs et numéros est refusée, rien n'est écrit ({refus[..Math.Min(90, refus.Length)]}…)");
            await Jouer(cn, "SET IDENTITY_INSERT edi.DebiteurExperian ON; DECLARE @c nvarchar(max) = (SELECT STRING_AGG(QUOTENAME(name), ',') FROM sys.columns WHERE object_id = OBJECT_ID('edi.DebiteurExperian') AND is_computed = 0); " +
                "DECLARE @s nvarchar(max) = CONCAT('SET IDENTITY_INSERT edi.DebiteurExperian ON; INSERT INTO edi.DebiteurExperian (', @c, ') SELECT ', @c, ' FROM dbo.Gardes'); SET IDENTITY_INSERT edi.DebiteurExperian OFF; EXEC (@s); DROP TABLE dbo.Gardes");

            var (fichierV3, erreurs) = await SoirV3();
            async Task<Dictionary<int, string>> Etats(string cx, string sql) => (await Lignes(cx, sql)).ToDictionary(l => (int)l["i"]!, l => ((string)l["e"]!).Trim());
            Task<Dictionary<int, string>> EtatsV2() => Etats(v2, "SELECT INEDT_ID_INSCR i, INEDT_ETAT_TRANSMISSION e FROM dbo.INSCRIPTION WHERE INEDT_ETAT_TRANSMISSION <> ''");
            Task<Dictionary<int, string>> EtatsV3() => Etats(cn, "SELECT IdSurete i, Etat e FROM rcs.EnvoiExperian");
            string Differences(Dictionary<int, string> a, Dictionary<int, string> b) => string.Join(", ", a.Keys.Union(b.Keys).Where(k => a.GetValueOrDefault(k) != b.GetValueOrDefault(k)).Take(8).Select(k => $"{k} : V2 {a.GetValueOrDefault(k)}, V3 {b.GetValueOrDefault(k)}"));
            // L'année et le mois d'un fichier joué à minuit : les deux sont du même jour, ou le banc se rejoue.
            var (nDossiers, nSegments, nLots) = (Regex.Matches(fichierV2, "\n0102").Count, Regex.Matches(fichierV2, "\n0103.{28}PS").Count, Regex.Matches(fichierV2, "\n0601").Count);
            if (Environment.GetEnvironmentVariable("RIGV3_ECARTS") is { Length: > 0 } ecarts) { await File.WriteAllTextAsync(Path.Combine(ecarts, $"v2-{greffe}.txt"), fichierV2); await File.WriteAllTextAsync(Path.Combine(ecarts, $"v3-{greffe}.txt"), fichierV3); }
            Exiger(erreurs.Count == 0 && nDossiers >= Math.Min(nombre, 200) && nLots >= 20 && Ranger(fichierV3) == Ranger(fichierV2),
                $"{nDossiers} débiteurs tirés au sort (graine {graine}), {nSegments} inscriptions, {nLots} lots de surveillance, enveloppe, compteurs et numéro d'envoi : {fichierV3.Length} octets égaux au code de RIG v2, à l'ordre des surveillances d'un lot près" +
                (Ranger(fichierV3) == Ranger(fichierV2) ? "" : " -- ÉCART : " + EcartsExperian(Ranger(fichierV2), Ranger(fichierV3))) + string.Join(" ; ", erreurs.Take(3)));
            var (e2, e3) = (await EtatsV2(), await EtatsV3());
            string Compte(Dictionary<int, string> e) => string.Join(" ", e.GroupBy(x => x.Value).OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Count()}"));
            Exiger(Differences(e2, e3) == "" && new[] { "F", "G", "MZ" }.All(e3.ContainsValue), $"états après l'envoi égaux, inscription par inscription ({Compte(e3)})" + Differences(e2, e3));
            async Task<string> Numeros(string cx, string sql) => string.Join(",", (await Lignes(cx, sql)).Select(l => $"{l["n"]}{(l["d"] is null ? "" : "*")}"));
            Exiger(await Numeros(v2, "SELECT DEB_TRSCOD_ID_TRSCOD n, DEB_TRSCOD_DATE_TRANS_ORPHELIN d FROM dbo.DEBITEUR_TRANSCOD_NUMDEB ORDER BY 1") == await Numeros(cn, "SELECT Id n, OrphelinEnvoyeLe d FROM edi.SocieteSurveillee ORDER BY 1"),
                "numéros des nouveaux débiteurs et débiteurs disparus égaux");
            const string fluxV2 = "SELECT FLUSOR_REFERENCE r, FLUSOR_ETAT e, FLUSOR_FLUX f FROM dbo.FLUX_SORTANT ORDER BY FLUSOR_ID_FLUSOR", fluxV3 = "SELECT Reference r, Etat e, Flux f FROM edi.FluxSortant ORDER BY Id";
            async Task<string> Flux(string cx, string sql) => string.Join("\n", (await Lignes(cx, sql)).Select(l => $"{l["r"]}|{l["e"]}|{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(FluxSortants.Ansi.GetBytes(Ranger(Ansi((byte[]?)l["f"] ?? [])))))}"));
            // La référence d'un orphelin et d'un débiteur porte le numéro Experian des deux côtés.
            Exiger(await Flux(v2, fluxV2) == await Flux(cxEdi, fluxV3), "flux égaux un à un : référence, état, contenu");

            // Le lendemain : la V2 et la V3 rejouées, ce qui a changé seul repart.
            var (bis2, bis3) = (await SoirV2(), (await SoirV3()).Fichier);
            Exiger(bis2 == bis3 && Differences(await EtatsV2(), await EtatsV3()) == "", $"second passage égal : {Regex.Matches(bis3, "\n0102").Count} dossier(s), {Regex.Matches(bis3, "\n0601").Count} lot" + (bis2 == bis3 ? "" : " -- " + EcartsExperian(bis2, bis3)));

            await ComptesRendusAsync(cxEdi, cn, v2, edi, bg, greffe, fichierV3, sortie, Temoin, Exiger);
            await CoupureExperianAsync(cxEdi, cn, edi, bg, greffe, reglages, Ouvrir, SoirV3, Exiger);
            await SaisieExperianAsync(cn, bg, SoirV3, Exiger);
            await EteintsExperianAsync(cxEdi, greffe, Exiger);
        }
        finally { Directory.Delete(sortie, true); }
    }

    private static async Task<string> Refus(Func<Task> geste)
    {
        try { await geste(); return ""; }
        catch (InvalidOperationException e) { return e.Message; }
    }

    /// <summary>Les premières lignes qui diffèrent, sans leur texte : le type d'enregistrement, et la rubrique où elles se séparent.</summary>
    private static string EcartsExperian(string v2, string v3)
    {
        string Rubriques(string f) => Regex.Replace(f, "\n0141", "");
        var (a, b) = (v2.Split('\n'), v3.Split('\n'));
        var differentes = Enumerable.Range(0, Math.Min(a.Length, b.Length)).Where(i => a[i] != b[i]).ToList();
        if (differentes.Count == 0) return $"{a.Length} lignes, {b.Length} en V3";
        var (x, y) = (Rubriques(v2), Rubriques(v3));
        var ici = Enumerable.Range(0, Math.Min(x.Length, y.Length)).First(i => x[i] != y[i]);
        string Autour(string t) => Regex.Replace(t[Math.Max(0, ici - 24)..Math.Min(t.Length, ici + 30)], "[a-z]", "x").ReplaceLineEndings("¶");
        return $"{differentes.Count} ligne(s) différentes sur {a.Length} / {b.Length} ; la première, {differentes[0] + 1} : V2 « {Autour(x)} » / V3 « {Autour(y)} »";
    }

    // ===================================================================== Le compte rendu

    /// <summary>Un compte rendu d'Experian fabriqué sur ce qui vient de partir : une ligne refusée prise dans de vrais segments, deux dossiers inconnus, une erreur sans ligne.</summary>
    private static async Task ComptesRendusAsync(string cxEdi, string cn, string v2, SqlConnection edi, SqlConnection bg, string greffe, string envoye, string sortie, Func<string[], Task<(int Code, string Dit)>> temoin, Action<bool, string> exiger)
    {
        var jour = DateTime.Now.ToString("yyyyMMdd");
        var lignes = envoye.Split('\n');
        var compteRendu = new List<string> { $"0300{jour}51{new string(' ', 61)}00001" };
        string Erreur(string dossier, string segment, string rubrique, string code, string libelle) => $"0351{jour}51{greffe}NAN{dossier}  M{segment}      {rubrique,-2}{code} {libelle}";
        var rang = 0;
        for (var i = 0; i < lignes.Length; i++)
        {
            if (!lignes[i].StartsWith("0103", StringComparison.Ordinal) || rang++ % 11 != 0) continue;
            var (dossier, segment) = (lignes[i].Substring(21, 8), lignes[i].Substring(32, 2));
            compteRendu.Add($"0302{jour}51{greffe}NAN{dossier}  M");
            compteRendu.Add(Erreur(dossier, segment, segment == "AA" ? "BM" : "IQ", "07", "RUBRIQUE OBLIGATOIRE ABSENTE OU ERRONÉE").TrimEnd());
            compteRendu.Add(lignes[i + 1 + rang % 2]);
        }
        compteRendu.Add($"0302{jour}51{greffe}NAN99999999  M");
        compteRendu.Add(Erreur("99999999", "AA", "BM", "12", new string('X', 120)));
        compteRendu.Add(Erreur(lignes.First(l => l.StartsWith("0102", StringComparison.Ordinal)).Substring(21, 8), "PS", "", "31", ""));
        var chemin = Path.Combine(sortie, "INTERRM.TXT");
        var octets = FluxSortants.Ansi.GetBytes(string.Join("\r\n", compteRendu) + "\r\n");
        await File.WriteAllBytesAsync(chemin, octets);
        var (code, dit) = await temoin(["recevoir", chemin]);
        var (pris, messages) = await RejetsExperian.RecevoirAsync(edi, "INTERRM.TXT", octets, chemin, [greffe], DateTime.Now, default);
        var erreurs = await RejetsExperian.IntegrerAsync(edi, bg, greffe, () => DateTime.Now, default);
        static string Plat(Dictionary<string, object?> l) => string.Join("|", l.Values.Select(Texte));
        var deV2 = (await Lignes(v2, "SELECT RJSRP_ID_TRSCOD a, RJSRP_ID_INSCR b, RJSRP_NUMERO_ENVOI c, RJSRP_DATE_ENVOI d, RJSRP_DATE_COMPTE_RENDU e, RJSRP_TYPE_SEGMENT f, NULLIF(RJSRP_CODE_RUBRIQUE, '') g, RJSRP_CODE_ERREUR h, NULLIF(RJSRP_LIBELLE_ERREUR, '') i, NULLIF(RTRIM(RJSRP_LIGNE_REJETEE), '') j, RJSRP_ETAT_TRAITEMENT k FROM dbo.REJET_SERPENT ORDER BY RJSRP_ID_RJSRP")).ConvertAll(Plat);
        var deV3 = (await Lignes(cn, "SELECT IdSocieteSurveillee a, IdSurete b, NumeroEnvoi c, EnvoyeLe d, CompteRenduLe e, TypeSegment f, NULLIF(CodeRubrique, '') g, CodeErreur h, NULLIF(LibelleErreur, '') i, NULLIF(RTRIM(LigneRejetee), '') j, CASE WHEN EstTraite = 1 THEN 'T' ELSE 'A' END k FROM edi.RejetExperian ORDER BY Id")).ConvertAll(Plat);
        var rattaches = Convert.ToInt32(await Scalaire(cn, "SELECT COUNT(*) FROM edi.RejetExperian WHERE IdSurete IS NOT NULL"));
        exiger(code == 0 && pris && erreurs.Count == 0 && deV2.Count > 20 && deV2.SequenceEqual(deV3) && rattaches > 5,
            $"compte rendu INTERRM : {deV3.Count} rejets lus comme RIG v2, {rattaches} rattachés à leur inscription ({dit.Trim()[..Math.Min(80, dit.Trim().Length)]})" +
            (deV2.SequenceEqual(deV3) ? "" : $" -- V2 {deV2.Count}, {deV2.Zip(deV3).Count(x => x.First != x.Second)} différents") + string.Join(" ; ", messages.Concat(erreurs).Take(3)));
        var encore = await RejetsExperian.RecevoirAsync(edi, "INTERRM.TXT", octets, chemin, [greffe], DateTime.Now, default);
        await Jouer(cxEdi, "UPDATE edi.FluxEntrant SET Etat = (SELECT MIN(Etat) FROM edi.FluxEntrant) WHERE CodeEdi = 'SERPENT_RETOUR'");
        await RejetsExperian.IntegrerAsync(edi, bg, greffe, () => DateTime.Now, default);
        exiger(!encore.Pris && await Combien(cn, "edi.RejetExperian") == deV3.Count, "compte rendu redéposé, puis rangé une seconde fois : aucun rejet en double");
        var illisible = await RejetsExperian.RecevoirAsync(edi, "AUTRE.TXT", "0351 seul\r\n"u8.ToArray(), null, [greffe], DateTime.Now, default);
        exiger(!illisible.Pris && illisible.Messages.Count == 1, $"un fichier qui n'est pas un compte rendu est refusé et le dit ({string.Join(" ", illisible.Messages)})");
    }

    // ===================================================================== La coupure, la saisie, l'échange éteint

    private static async Task CoupureExperianAsync(string cxEdi, string cn, SqlConnection edi, SqlConnection bg, string greffe, EnvoiExperian.Reglages reglages, Func<CancellationToken, Task<SqlConnection>> ouvrir,
        Func<DateTime?, Task<(string Fichier, IReadOnlyList<string> Erreurs)>> soir, Action<bool, string> exiger)
    {
        // Trois débiteurs à transmettre ; le fichier ne peut pas s'écrire : tout reste en attente, rien n'est perdu.
        await Jouer(cn, "UPDATE rcs.EnvoiExperian SET Etat = N'M' WHERE IdSurete IN (SELECT TOP (3) e.IdSurete FROM rcs.EnvoiExperian AS e JOIN rcs.PartieSurete AS p ON p.IdSurete = e.IdSurete JOIN edi.DebiteurExperian AS d ON d.IdPartieSurete = p.Id WHERE e.Etat = N'G' ORDER BY e.IdSurete DESC)");
        var (flux, fichiers) = (await Combien(cxEdi, "edi.FluxSortant"), await Combien(cxEdi, "edi.FichierSortant"));
        var occupe = Path.Combine(Path.GetDirectoryName(reglages.Dossier!)!, "occupe");
        await File.WriteAllTextAsync(occupe, "");
        var coupe = false;
        try { await EnvoiExperian.EmettreAsync(edi, bg, greffe, reglages with { Dossier = occupe }, ouvrir, () => DateTime.Now, default); }
        catch (IOException) { coupe = true; }
        var enAttente = await Combien(cxEdi, "edi.FluxSortant") - flux;
        exiger(coupe && enAttente > 0 && await Combien(cxEdi, "edi.FichierSortant") == fichiers, $"coupure avant le fichier : {enAttente} dossier(s) gardés en attente, aucun fichier inscrit");
        // Coupé entre les deux bases : les flux sont écrits, les inscriptions sont restées à transmettre.
        await Jouer(cn, "UPDATE rcs.EnvoiExperian SET Etat = N'M' WHERE ChangeLe >= DATEADD(second, -60, SYSDATETIME()) AND Etat = N'G' AND IdSurete IN (SELECT TOP (1) IdSurete FROM rcs.EnvoiExperian WHERE Etat = N'G' ORDER BY ChangeLe DESC, IdSurete DESC)");
        var (reprise, _) = await soir(DateTime.Now.AddDays(1));
        var numeros = Regex.Matches(reprise, "\n0102.{17}(.{8})").Select(m => m.Groups[1].Value).ToList();
        exiger(numeros.Count == enAttente && numeros.Distinct().Count() == numeros.Count && await Combien(cxEdi, "edi.FluxSortant") == flux + enAttente && reprise.Split('\n').Where(l => l.StartsWith("010", StringComparison.Ordinal)).All(l => l.Substring(4, 8) == DateTime.Now.AddDays(1).ToString("yyyyMMdd")),
            $"reprise le lendemain : les {numeros.Count} dossier(s) partent une fois, à la date du nouveau fichier, sans doublon");
    }

    private static async Task SaisieExperianAsync(string cn, SqlConnection bg, Func<DateTime?, Task<(string Fichier, IReadOnlyList<string> Erreurs)>> soir, Action<bool, string> exiger)
    {
        // La veille : une inscription du jour même attend, comme dans RIG v2, que toutes celles de ce jour soient saisies.
        var modele = (await Lignes(cn, "SELECT TOP (1) u.Id, u.TypeSurete, u.NumeroInscription, p.Id Partie, d.IdSocieteSurveillee Numero FROM rcs.Surete AS u JOIN rcs.EnvoiExperian AS e ON e.IdSurete = u.Id JOIN rcs.PartieSurete AS p ON p.IdSurete = u.Id AND p.Qualite = N'Debiteur' JOIN edi.DebiteurExperian AS d ON d.IdPartieSurete = p.Id JOIN edi.SocieteSurveillee AS s ON s.Id = d.IdSocieteSurveillee AND s.OrphelinEnvoyeLe IS NULL WHERE e.Etat = N'G' ORDER BY u.Id DESC")).Single();
        var numero = Convert.ToInt32(modele["Numero"]).ToString("00000000");
        // « 2026C099901 » part sous la forme d'Experian : le type, « 26 », « 99901 ».
        var saisi = "2026" + ((string)modele["NumeroInscription"]!)[4..^6] + "099901";
        async Task<int> GesteAsync(Func<GesteEnCours, Task<int>> faire)
        {
            await using var tx = (SqlTransaction)await bg.BeginTransactionAsync();
            var g = new GesteEnCours(bg, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()), new Appelant(1, "banc", "Banc", false, false, false), DateTime.Now, new DistributeurNumeros());
            var id = await faire(g);
            await tx.CommitAsync();
            return id;
        }
        var neuve = await GesteAsync(async g =>
        {
            var id = await EcrivainInscriptionsEndettement.EcrireInscriptionAsync(g, new((string)modele["TypeSurete"]!, saisi, "", DateTime.Today.AddDays(-1), DateTime.Today.AddYears(5), DateTime.Today.AddYears(5), true), default);
            await g.EcrireAsync("INSERT INTO rcs.PartieSurete (IdSurete, Qualite, Ordre, IdIdentite, IdAdresse, CodeGreffe) SELECT @i, Qualite, 1, IdIdentite, IdAdresse, CodeGreffe FROM rcs.PartieSurete WHERE Id = @p", default, new SqlParameter("@i", id), new SqlParameter("@p", modele["Partie"]));
            return id;
        });
        async Task<string?> Etat(int id) => (string?)await Scalaire(cn, $"SELECT Etat FROM rcs.EnvoiExperian WHERE IdSurete = {id}");
        var avant = await Etat(neuve);
        var (fichier, _) = await soir(DateTime.Now.AddDays(2));
        var dossiers = Regex.Matches(fichier, "\n0102.{17}(.{8})").Select(m => m.Groups[1].Value).ToList();
        exiger(avant == "M" && dossiers.Count(d => d == numero) == 1 && fichier.Replace("\n0141", "").Contains("2699901") && await Etat(neuve) == "G", $"un nantissement saisi dans la V3 part au passage suivant, sous le numéro que son débiteur avait déjà ({avant} puis {await Etat(neuve)})");
        await GesteAsync(async g => { await SuretesRcs.ToucherAsync(g, neuve, default); return 0; });
        var modifie = await Etat(neuve);
        var suivant = (await soir(DateTime.Now.AddDays(3))).Fichier;
        exiger(modifie == "M" && Regex.Matches(suivant, "\n0102.{17}" + numero).Count == 1 && await Etat(neuve) == "G", "modifié ensuite, il repart");
    }

    private static async Task EteintsExperianAsync(string cxEdi, string greffe, Action<bool, string> exiger)
    {
        var vide = new ConfigurationBuilder().Build();
        var (baseRig, supervision) = (new BaseRig(cxEdi), new ReglagesSupervision());
        var (catalogue, journal) = (new CatalogueGreffes(baseRig, vide), new JournalErreurs(baseRig, Microsoft.Extensions.Logging.Abstractions.NullLogger<JournalErreurs>.Instance));
        EchangePlanifie[] echanges = [new EchangeEnvoiExperian(catalogue, baseRig, journal, supervision, vide), new EchangeRejetsExperian(catalogue, baseRig, journal, supervision, vide)];
        var avant = await Combien(cxEdi, "edi.FichierSortant");
        foreach (var (e, charge) in echanges.Zip([EchangeEnvoiExperian.ChargeEmettre, EchangeRejetsExperian.ChargeRecevoir])) await e.TraiterAsync(new ElementFile(1, e.Nom, greffe, charge, 0), default);
        exiger(echanges.All(e => !e.EstActif(greffe)) && await Combien(cxEdi, "edi.FichierSortant") == avant, "éteints par défaut, l'envoi comme le compte rendu : aucun greffe actif sans réglage, rien n'est écrit");
    }

    // ===================================================================== Les données d'essai

    /// <summary>
    /// Une base de RIG v2 réduite : toutes ses tables, vides, ses listes de codes entières, puis les débiteurs tirés au sort avec toutes leurs inscriptions et ce qu'elles nomment. Un lien vers une ligne qui n'y est pas est vidé.
    /// Ensuite les cas du soir : à transmettre, en erreur, débiteurs sans numéro, disparus, mentions trop longues, inscription du jour.
    /// </summary>
    private static async Task ExtraireExperianAsync(string source, string v2, string sourcesV2, string greffe, string graine, int nombre)
    {
        // La structure est celle de RIG_DEV : RIG_RECETTE, plus ancienne, n'a pas toutes les tables que l'import lit. Une colonne qu'elle n'a pas reste vide.
        var presentes = (await Lignes(source, "SELECT CONCAT(t.name, '.', c.name) c FROM sys.tables t JOIN sys.columns c ON c.object_id = t.object_id WHERE t.schema_id = SCHEMA_ID('dbo')")).Select(l => (string)l["c"]!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var tablesDeLaSource = presentes.Select(c => c[..c.IndexOf('.')]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var colonnes = await Lignes(RigDev, "SELECT t.name t, c.name n, TYPE_NAME(c.system_type_id) y, c.max_length l, c.precision p, c.scale s, c.is_identity i, c.is_nullable nul FROM sys.tables t JOIN sys.columns c ON c.object_id = t.object_id WHERE t.schema_id = SCHEMA_ID('dbo') AND c.is_computed = 0 ORDER BY t.name, c.column_id");
        static string Type(Dictionary<string, object?> c)
        {
            var (t, l) = ((string)c["y"]!, Convert.ToInt32(c["l"]));
            return t switch { "varchar" or "char" or "varbinary" or "binary" => $"{t}({(l == -1 ? "max" : l)})", "nvarchar" or "nchar" => $"{t}({(l == -1 ? "max" : l / 2)})", "decimal" or "numeric" => $"{t}({c["p"]}, {c["s"]})", "datetime2" or "time" => $"{t}({c["s"]})", _ => t };
        }
        // Celles que le témoin réduit à ce qu'il lit sont créées plus bas.
        HashSet<string> duTemoin = new(StringComparer.OrdinalIgnoreCase) { "transmission", "TRANSMISSION_INTERGR0", "FLUX_SORTANT", "FICHIER_SORTANT", "FICHIER_ENTRANT", "FLUX_ENTRANT" };
        colonnes.RemoveAll(c => duTemoin.Contains((string)c["t"]!));
        foreach (var lot in colonnes.GroupBy(c => (string)c["t"]!).Chunk(100))
            await Jouer(v2, string.Join("\n", lot.Select(t => $"CREATE TABLE dbo.[{t.Key}] ({string.Join(", ", t.Select(c => $"[{c["n"]}] {Type(c)}{((bool)c["i"]! ? " IDENTITY(1, 1)" : "")}{((bool)c["nul"]! || !(bool)c["i"]! && !presentes.Contains($"{t.Key}.{c["n"]}") ? " NULL" : " NOT NULL")}"))});")));
        var connues = colonnes.Select(c => (string)c["t"]!).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Les listes de codes, entières.
        var copiees = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        async Task Copier(string table, string filtre)
        {
            var depart = System.Diagnostics.Stopwatch.StartNew();
            copiees.Add(table);
            if (!tablesDeLaSource.Contains(table)) return;
            await CopierLignes(source, v2, "dbo." + table, filtre);
            if (depart.ElapsedMilliseconds > 5000) Console.WriteLine($"  {table} copiée en {depart.ElapsedMilliseconds / 1000} s");
        }
        foreach (var liste in DomainesImport.Decouvrir().SelectMany(d => d.Tables).Where(t => t.Cible.StartsWith("ref.", StringComparison.Ordinal) || t.Origine!.Colonnes.Any(c => c.V3 == "Code") && t.Liens.Count == 0).Select(t => t.Origine!.Table).Where(connues.Contains).Distinct(StringComparer.OrdinalIgnoreCase))
            await Copier(liste, "1 = 1");

        // Pansement d'essai : 14 colonnes (et ENTRP_CODE_APE plus bas) remplies dans RIG_RECETTE seule, que Serpent ne lit pas et que l'import refuse faute de règle. Le lot 44 les reprend ou les écarte à l'import ; retirer alors ces lignes.
        foreach (var (t, c) in new[] { ("CALENDRIER", "R_CALENDRIER_EXHAUSTIF_EDIT"), ("CIVILITE", "R_CIVILITE_VALEUR_NFEAI_RECEP"), ("CODE_SITUATION", "R_CODESITUAT_VALEUR_NFEAI_EMIS"), ("CODE_SITUATION", "R_CODESITUAT_VALEUR_NFEAI_RECEP"),
            ("MONNAIE", "R_MONNAIE_ABREGE_FRANCAIS"), ("QUALIF_PROFESSION", "R_QUALIFPROF_EXHAUSTIF_EDIT"), ("SENS_DATE_ENTOURAGE", "R_SENSDATEEN_EXHAUSTIF_EDIT"),
            ("CATEGORIE_DEPOT", "R_CATEGORIED_TEXTES_LEGAUX"), ("CODE_CABINET", "R_CODECABINE_EXHAUSTIF_EDIT"), ("SECTION", "R_SECTION_EXHAUSTIF_EDIT"), ("TYPE_AUD_CAB", "R_TYPEAUDCAB_EXHAUSTIF_EDIT"),
            ("JOURNAL_ANNONCES", "R_JOURNALANN_AGORA"), ("JOURNAL_ANNONCES", "R_JOURNALANN_EXHAUSTIF_EDIT"), ("JOURNAL_ANNONCES", "R_JOURNALANN_GAGI") }) await Jouer(v2, $"ALTER TABLE dbo.{t} DROP COLUMN IF EXISTS {c}");

        async Task<string> Ids(string cx, string sql) => string.Join(",", (await Lignes(cx, sql)).Select(l => l.Values.First()).Where(v => v is not null).Append(0).Distinct());
        // Le tirage : surtout des débiteurs dont une inscription court encore, une part de tous, une part qui a des mentions en marge.
        string Tires(int n, string condition) => $"SELECT TOP ({n}) t.DEB_TRSCOD_ID_TRSCOD i FROM dbo.DEBITEUR_TRANSCOD_NUMDEB t WHERE EXISTS (SELECT 1 FROM dbo.DEBITEUR_END d JOIN dbo.INSCRIPTION n ON n.INEDT_ID_INSCR = d.DBEND_ID_INSCR JOIN dbo.ENTREPRISE e ON e.ENTRP_ID_RPRTR = d.DBEND_ID_RPRTR " +
            $"WHERE d.DBEND_ID_RPRTR = t.DEB_TRSCOD_ID_ENTRP AND d.DBEND_ID_ADRBS = t.DEB_TRSCOD_ID_ADRBS {condition}) ORDER BY HASHBYTES('SHA1', CONCAT('{graine}', t.DEB_TRSCOD_ID_TRSCOD))";
        var tires = string.Join(",", (await Ids(source, Tires(nombre * 6 / 10, "AND n.INEDT_DATE_PEREMPTION > GETDATE()"))).Split(',').Concat((await Ids(source, Tires(nombre * 2 / 10, ""))).Split(','))
            .Concat((await Ids(source, Tires(nombre * 2 / 10 + 20, "AND EXISTS (SELECT 1 FROM dbo.MENTION_MARGINALE m WHERE m.MNMRG_ID_INSCR = n.INEDT_ID_INSCR)"))).Split(',')).Distinct());
        var inscriptions = await Ids(source, $"SELECT DISTINCT d.DBEND_ID_INSCR FROM dbo.DEBITEUR_TRANSCOD_NUMDEB t JOIN dbo.DEBITEUR_END d ON d.DBEND_ID_RPRTR = t.DEB_TRSCOD_ID_ENTRP AND d.DBEND_ID_ADRBS = t.DEB_TRSCOD_ID_ADRBS WHERE t.DEB_TRSCOD_ID_TRSCOD IN ({tires})");

        Console.WriteLine($"  {DateTime.Now:HH:mm:ss} listes copiées, {tires.Split(',').Length} débiteurs et {inscriptions.Split(',').Length} inscriptions tirés dans {greffe}");
        await Copier("INSCRIPTION", $"INEDT_ID_INSCR IN ({inscriptions})");
        foreach (var (t, c) in new[] { ("DEBITEUR_END", "DBEND_ID_INSCR"), ("CREANCIER", "CREND_ID_INSCR"), ("WARRANT", "WARRAN_ID_INSCR"), ("ACTE_ENDETTEMENT", "ACEND_ID_INSCR"), ("MENTION_MARGINALE", "MNMRG_ID_INSCR"), ("RADIATION_TOTALE", "RDTTL_ID_INSCR"),
            ("FORMALITE_ENDETTEMENT", "FMEDT_ID_INSCR"), ("BIEN_CONCERNE", "BNCNC_ID_INSCR"), ("ACTEUR_INSCRIPTION", "ACTINS_ID_INSCR") }) await Copier(t, $"{c} IN ({inscriptions})");
        async Task Suivre(string table, string cle, string depuis) => await Copier(table, $"{cle} IN ({await Ids(v2, depuis)})");
        await Suivre("CREANCE_END", "CNEND_ID_CNEND", "SELECT INEDT_ID_CNEND FROM dbo.INSCRIPTION");
        await Suivre("BATEAU", "BTEAU_ID_BTEAU", "SELECT INEDT_ID_BTEAU FROM dbo.INSCRIPTION");
        await Suivre("COPROPRIETE_BATEAU", "COPBT_ID_COPBT", "SELECT DBEND_ID_COPBT FROM dbo.DEBITEUR_END");
        await Suivre("EMETTRICE", "EMTTC_ID_EMTTR", "SELECT DBEND_ID_EMTTR FROM dbo.DEBITEUR_END");
        await Suivre("ENTREPRISE", "ENTRP_ID_RPRTR", "SELECT DBEND_ID_RPRTR FROM dbo.DEBITEUR_END");
        await Suivre("CREANCIER_REPERTO", "CRRPR_ID_CRRPR", "SELECT CREND_ID_CRRPR FROM dbo.CREANCIER");
        await Suivre("DOMICILE_ELU", "DMCEL_ID_DMCEL", "SELECT CREND_ID_DMCEL FROM dbo.CREANCIER");
        await Suivre("PARTS_NANTIES", "PRTNA_ID_BNCNC", "SELECT BNCNC_ID_BNCNC FROM dbo.BIEN_CONCERNE");
        await Copier("DEBITEUR_TRANSCOD_NUMDEB", $"DEB_TRSCOD_ID_TRSCOD IN ({await Ids(source, $"SELECT t.DEB_TRSCOD_ID_TRSCOD FROM dbo.DEBITEUR_TRANSCOD_NUMDEB t JOIN dbo.DEBITEUR_END d ON d.DBEND_ID_RPRTR = t.DEB_TRSCOD_ID_ENTRP AND d.DBEND_ID_ADRBS = t.DEB_TRSCOD_ID_ADRBS WHERE d.DBEND_ID_INSCR IN ({inscriptions})")}) " +
            $"OR DEB_TRSCOD_ID_TRSCOD IN (SELECT TOP (12) o.DEB_TRSCOD_ID_TRSCOD FROM dbo.DEBITEUR_TRANSCOD_NUMDEB o WHERE o.DEB_TRSCOD_DATE_TRANS_ORPHELIN IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.ENTREPRISE e WHERE e.ENTRP_ID_RPRTR = o.DEB_TRSCOD_ID_ENTRP) ORDER BY HASHBYTES('SHA1', CONCAT('{graine}', o.DEB_TRSCOD_ID_TRSCOD)))");
        var lots = await Ids(source, $"SELECT TOP (24) ISLOT_ID_ISLOT FROM dbo.EDI_IS_LOT ORDER BY HASHBYTES('SHA1', CONCAT('{graine}', ISLOT_ID_ISLOT))");
        await Copier("EDI_IS_LOT", $"ISLOT_ID_ISLOT IN ({lots})");
        await Copier("EDI_IS_DEBITEUR", $"ISDEB_ID_ISLOT IN ({lots})");

        var liens = await Lignes(RigDev, "SELECT OBJECT_NAME(f.parent_object_id) t, COL_NAME(k.parent_object_id, k.parent_column_id) c, OBJECT_NAME(f.referenced_object_id) v, COL_NAME(k.referenced_object_id, k.referenced_column_id) r, COLUMNPROPERTY(k.parent_object_id, COL_NAME(k.parent_object_id, k.parent_column_id), 'AllowsNull') nul FROM sys.foreign_keys f JOIN sys.foreign_key_columns k ON k.constraint_object_id = f.object_id");
        // RIG v2 ne déclare pas tous ses liens vers ADRESSE_BASE : le nom de la colonne les dit aussi.
        var adresses = string.Join(" UNION ", liens.Where(l => (string)l["v"]! == "ADRESSE_BASE" && copiees.Contains((string)l["t"]!)).Select(l => $"SELECT [{l["c"]}] FROM dbo.[{l["t"]}]").Concat(
            colonnes.Where(c => copiees.Contains((string)c["t"]!) && (string)c["y"]! == "int" && ((string)c["n"]!).Contains("_ID_ADRBS", StringComparison.OrdinalIgnoreCase)).Select(c => $"SELECT [{c["n"]}] FROM dbo.[{c["t"]}]")).Distinct());
        foreach (var lot in (await Ids(v2, adresses)).Split(',').Chunk(4000)) await Copier("ADRESSE_BASE", $"ADRBS_ID_ADRBS IN ({string.Join(",", lot)})");
        await Jouer(v2, string.Join("\n", liens.Where(l => l["nul"] is 1 && copiees.Contains((string)l["t"]!)).Select(l => $"UPDATE x SET [{l["c"]}] = NULL FROM dbo.[{l["t"]}] AS x WHERE x.[{l["c"]}] IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.[{l["v"]}] AS y WHERE y.[{l["r"]}] = x.[{l["c"]}]);")));

        // Les index de RIG_DEV : sans eux, les vues de RIG v2 croisent des tables entières à chaque dossier (plus de quinze minutes pour deux cents débiteurs).
        var index = await Lignes(RigDev, "SELECT OBJECT_NAME(i.object_id) t, i.index_id n, i.type_desc y, i.is_unique u, STRING_AGG(CASE WHEN k.is_included_column = 0 THEN CONCAT('[', COL_NAME(k.object_id, k.column_id), ']', CASE WHEN k.is_descending_key = 1 THEN ' DESC' END) END, ', ') WITHIN GROUP (ORDER BY k.key_ordinal) c " +
            "FROM sys.indexes i JOIN sys.index_columns k ON k.object_id = i.object_id AND k.index_id = i.index_id WHERE i.type IN (1, 2) AND i.is_disabled = 0 AND i.has_filter = 0 AND OBJECTPROPERTY(i.object_id, 'IsUserTable') = 1 GROUP BY i.object_id, i.index_id, i.type_desc, i.is_unique ORDER BY i.index_id");
        foreach (var i in index.Where(i => copiees.Contains((string)i["t"]!) && i["c"] is string))
            await Jouer(v2, $"CREATE {(i["y"] is "CLUSTERED" ? "CLUSTERED" : "")} INDEX [IX_{i["t"]}_{i["n"]}] ON dbo.[{i["t"]}] ({i["c"]})");

        // Les cas du soir.
        await Jouer(v2, $"""
            UPDATE dbo.INSCRIPTION SET INEDT_ETAT_TRANSMISSION = 'M' WHERE INEDT_ID_INSCR % 7 <> 0;
            UPDATE dbo.INSCRIPTION SET INEDT_ETAT_TRANSMISSION = 'MZ' WHERE INEDT_ID_INSCR IN (SELECT TOP (9) INEDT_ID_INSCR FROM dbo.INSCRIPTION ORDER BY HASHBYTES('SHA1', CONCAT('{graine}z', INEDT_ID_INSCR)));
            UPDATE dbo.INSCRIPTION SET INEDT_ETAT_TRANSMISSION = 'MT' WHERE INEDT_ID_INSCR IN (SELECT TOP (9) INEDT_ID_INSCR FROM dbo.INSCRIPTION ORDER BY HASHBYTES('SHA1', CONCAT('{graine}t', INEDT_ID_INSCR)));
            DELETE FROM dbo.DEBITEUR_TRANSCOD_NUMDEB WHERE DEB_TRSCOD_ID_TRSCOD IN (SELECT TOP (14) DEB_TRSCOD_ID_TRSCOD FROM dbo.DEBITEUR_TRANSCOD_NUMDEB WHERE DEB_TRSCOD_DATE_TRANS_ORPHELIN IS NULL ORDER BY HASHBYTES('SHA1', CONCAT('{graine}d', DEB_TRSCOD_ID_TRSCOD)));
            UPDATE dbo.DEBITEUR_TRANSCOD_NUMDEB SET DEB_TRSCOD_DATE_TRANS_ORPHELIN = NULL WHERE DEB_TRSCOD_ID_TRSCOD IN (SELECT TOP (8) DEB_TRSCOD_ID_TRSCOD FROM dbo.DEBITEUR_TRANSCOD_NUMDEB WHERE DEB_TRSCOD_DATE_TRANS_ORPHELIN IS NOT NULL ORDER BY DEB_TRSCOD_ID_TRSCOD);
            UPDATE dbo.INSCRIPTION SET INEDT_DATE_INSCRIPTION = CONVERT(date, GETDATE()) WHERE INEDT_ID_INSCR IN (SELECT TOP (4) INEDT_ID_INSCR FROM dbo.INSCRIPTION ORDER BY HASHBYTES('SHA1', CONCAT('{graine}j', INEDT_ID_INSCR)));
            UPDATE dbo.MENTION_MARGINALE SET MNMRG_TEXTE_MENTION = REPLICATE('MAINLEVEE PARTIELLE DES BIENS DE LA LISTE ', 89) WHERE MNMRG_ID_MNMRG IN (SELECT TOP (3) m.MNMRG_ID_MNMRG FROM dbo.MENTION_MARGINALE m JOIN dbo.INSCRIPTION i ON i.INEDT_ID_INSCR = m.MNMRG_ID_INSCR
                WHERE i.INEDT_DATE_PEREMPTION > GETDATE() AND NOT EXISTS (SELECT 1 FROM dbo.MENTION_MARGINALE a WHERE a.MNMRG_ID_INSCR = m.MNMRG_ID_INSCR AND a.MNMRG_ID_MNMRG <> m.MNMRG_ID_MNMRG) AND NOT EXISTS (SELECT 1 FROM dbo.RADIATION_TOTALE r WHERE r.RDTTL_ID_INSCR = i.INEDT_ID_INSCR) ORDER BY HASHBYTES('SHA1', CONCAT('{graine}m', m.MNMRG_ID_MNMRG)));
            UPDATE dbo.MENTION_MARGINALE SET MNMRG_TEXTE_MENTION = REPLICATE('MAINLEVEE PARTIELLE DES BIENS DE LA LISTE ', 110) WHERE MNMRG_ID_MNMRG IN (SELECT TOP (2) m.MNMRG_ID_MNMRG FROM dbo.MENTION_MARGINALE m JOIN dbo.INSCRIPTION i ON i.INEDT_ID_INSCR = m.MNMRG_ID_INSCR
                WHERE i.INEDT_DATE_PEREMPTION > GETDATE() AND EXISTS (SELECT 1 FROM dbo.MENTION_MARGINALE a WHERE a.MNMRG_ID_INSCR = m.MNMRG_ID_INSCR AND a.MNMRG_ID_MNMRG <> m.MNMRG_ID_MNMRG) AND NOT EXISTS (SELECT 1 FROM dbo.RADIATION_TOTALE r WHERE r.RDTTL_ID_INSCR = i.INEDT_ID_INSCR) ORDER BY HASHBYTES('SHA1', CONCAT('{graine}l', m.MNMRG_ID_MNMRG)));
            UPDATE dbo.EDI_IS_LOT SET ISLOT_ETAT_TRAITEMENT = 'V', ISLOT_DATE_CLOTURE = NULL;
            UPDATE dbo.ENTREPRISE SET ENTRP_CODE_APE = NULL;
            -- Écart voulu : l'import écrit un code comme sa liste (« Av » devient « AV », environ 160 adresses de RIG_DEV). La base témoin aussi.
            UPDATE a SET ADRBS_TYPE_VOIE = v.R_TYPEVOIE_VALEUR FROM dbo.ADRESSE_BASE a JOIN dbo.TYPE_VOIE v ON v.R_TYPEVOIE_VALEUR = a.ADRBS_TYPE_VOIE;
            UPDATE dbo.info_greffe SET code_greffe = '{greffe}';
            """);

        // Les programmes de la base : ceux de la version 2026.6.6.
        string Script(params string[] chemin) => Regex.Split(File.ReadAllText(Path.Combine([sourcesV2, "BaseDeDonnées", "RigDatabase", "dbo", .. chemin]) + ".sql"), @"(?im)^\s*(?:GO\b|(?=GRANT ))\s*").First(l => l.Contains("CREATE ", StringComparison.OrdinalIgnoreCase));
        await Jouer(v2, "IF COL_LENGTH('dbo.CREANCE_END', 'CNEND_DEPLACABLE_CHOSES_FONGIBLES') IS NULL ALTER TABLE dbo.CREANCE_END ADD CNEND_DEPLACABLE_CHOSES_FONGIBLES bit NOT NULL DEFAULT 0");
        foreach (var f in FonctionsExperian) await Jouer(v2, Script("Functions", f));
        foreach (var v in VuesExperian) await Jouer(v2, Script("Views", v));
        foreach (var p in new[] { "EdiIsSelectionLot", "EdiIsSelectionDebiteur" }) await Jouer(v2, Script("Stored Procedures", p));
        if (!connues.Contains("REJET_SERPENT")) await Jouer(v2, Regex.Replace(Regex.Match(Script("Tables", "REJET_SERPENT"), @"CREATE TABLE.*?\n\);", RegexOptions.Singleline).Value, @",\s*CONSTRAINT \[FK_[^\n]*?\)(?=,|\s*\r?\n\))", ""));
        await Jouer(v2, $"CREATE PROCEDURE dbo.ChargerGreffeParPartenaire @CodePartenaire varchar(50) AS SELECT '{greffe}' AS [code greffe], 'b' AS [base sql], 's' AS [serveur sql]");
        await Jouer(v2, """
            CREATE TABLE dbo.transmission (trans_id int IDENTITY PRIMARY KEY, trans_code_greffe varchar(4), trans_nom_fichier varchar(300));
            CREATE TABLE dbo.TRANSMISSION_INTERGR0 (numero int IDENTITY PRIMARY KEY, TRANS_ID_TRANS int);
            CREATE TABLE dbo.FLUX_SORTANT (FLUSOR_ID_FLUSOR int IDENTITY PRIMARY KEY, FLUSOR_CODE_EDI varchar(50), FLUSOR_CODE_GREFFE varchar(4), FLUSOR_FLUX_TYPE varchar(10), FLUSOR_ERREUR varchar(max), FLUSOR_REFERENCE varchar(250), FLUSOR_RIG_ID int, FLUSOR_ETAT int,
                FLUSOR_ID_FICSOR int, FLUSOR_DATE_CREATION datetime, FLUSOR_DATE_FICHIER datetime, FLUSOR_FLUX varbinary(max));
            CREATE TABLE dbo.FICHIER_SORTANT (FICSOR_ID_FICSOR int IDENTITY PRIMARY KEY, FICSOR_ETAT int, FICSOR_CODE_EDI varchar(50), FICSOR_FICHIER_TYPE varchar(10), FICSOR_IDF_CFT varchar(50), FICSOR_NOM_FICHIER varchar(300), FICSOR_FICHIER varbinary(max));
            CREATE TABLE dbo.FICHIER_ENTRANT (FICENT_ID_FICENT int IDENTITY PRIMARY KEY, FICENT_ETAT int, FICENT_NOM_FICHIER varchar(300), FICENT_ERREUR varchar(1000), FICENT_DATE_TRAITEMENT datetime, FICENT_FICHIER varbinary(max));
            CREATE TABLE dbo.FLUX_ENTRANT (FLUENT_ID_FLUENT int IDENTITY PRIMARY KEY, FLUENT_ID_FICENT int, FLUENT_ETAT int, FLUENT_RIG_ID int, FLUENT_CODE_GREFFE varchar(4), FLUENT_REFERENCE varchar(250), FLUENT_ERREUR varchar(1000), FLUENT_DATE_RIG datetime, FLUENT_FLUX varbinary(max));
            """);
    }
}
