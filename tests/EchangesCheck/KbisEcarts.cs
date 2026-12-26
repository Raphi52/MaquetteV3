using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Echanges;

// CE QUI A CHANGE ENTRE DEUX KBIS (Serveur\Socle\Echanges\KbisEcarts.cs, registre des corrections internes ; lot 39 du plan-9ec7f16d) face au code de RIG v2 compile tel quel (OracleV2\OracleKbisEcarts.proj).
// RIG_DEV n'a le texte que des derniers Kbis (les precedents sont en GED) : le banc prend tous ces vrais Kbis et compare
//   1. chacun au suivant du meme type de personne : deux societes differentes, donc un ecart sur presque chaque champ ;
//   2. chacun a lui-meme retouche au hasard (graine figee) : une valeur changee, un element retire, un element double -- ce que fait une correction interne.
// Contre-epreuve : une denomination changee se voit. « EchangesCheck --kbis-ecarts ».
internal static class BancKbisEcarts
{
    internal static async Task JouerAsync(string racine, string sourcesV2, Action<bool, string> exiger)
    {
        var travail = Path.Combine(Path.GetTempPath(), "kbis-ecarts-" + Guid.NewGuid().ToString("N")[..8]);
        var (decoupe, paires, temoin) = (Path.Combine(travail, "v2"), Path.Combine(travail, "paires"), Path.Combine(travail, "temoin") + Path.DirectorySeparatorChar);
        Directory.CreateDirectory(decoupe);
        Directory.CreateDirectory(paires);
        try
        {
            await DecouperAsync(Path.Combine(sourcesV2, "Outils", "DLL", "RigMetier", "KBisXml"), decoupe);
            var (construit, dit) = await Lancer("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleKbisEcarts.proj"), "--nologo", "-v:q", $"-p:OutputPath={temoin}", $"-p:SourcesV2={sourcesV2}", $"-p:Decoupe={decoupe}");
            exiger(construit == 0, "la comparaison de Kbis de RIG v2 se compile telle quelle" + (construit == 0 ? "" : " : " + dit[..Math.Min(dit.Length, 1500)]));
            if (construit != 0) return;

            var kbis = await VraisKbisAsync();
            var n = 0;
            void Poser(string avant, string apres) { n++; File.WriteAllText(Path.Combine(paires, $"{n}.avant.xml"), avant); File.WriteAllText(Path.Combine(paires, $"{n}.apres.xml"), apres); }
            foreach (var type in kbis.GroupBy(k => k.Contains("<PersonneMorale>", StringComparison.Ordinal)))
                foreach (var (a, b) in type.Zip(type.Skip(1))) Poser(a, b);
            var croisees = n;
            var hasard = new Random(39);
            foreach (var k in kbis) for (var i = 0; i < 6; i++) Poser(k, Retoucher(k, hasard));
            var (joue, erreurs) = await Lancer(temoin + "OracleKbisEcarts.exe", paires);
            exiger(joue == 0, $"RIG v2 compare {n} paires de vrais Kbis ({kbis.Count} Kbis){(joue == 0 ? "" : " : " + erreurs)}");

            var (pareilles, vides, arrets, premiers) = (0, 0, new List<string>(), new List<string>());
            for (var i = 1; i <= n; i++)
            {
                string Lu(string suffixe) => File.ReadAllText(Path.Combine(paires, i + suffixe));
                var (v2, v3) = (Lu(".v2.txt"), KbisEcarts.Comparer(Lu(".avant.xml"), Lu(".apres.xml")));
                if (v2.StartsWith("!!", StringComparison.Ordinal)) { arrets.Add(v2[2..]); continue; }
                if (v2 == v3) { pareilles++; if (v2.Length == 0) vides++; }
                else if (premiers.Count < 12) premiers.Add($"{(i <= croisees ? "croisée" : "retouchée")} {i} : {PremierEcart(v2, v3)}");
            }
            foreach (var g in arrets.GroupBy(a => a).OrderByDescending(g => g.Count()).Take(8)) Console.WriteLine($"INFO  : RIG v2 s'arrête sur {g.Count()} paire(s), le dossier disparaît de son registre ; la V3 dit l'écart ({g.Key})");
            foreach (var p in premiers) Console.WriteLine("INFO  : écart, paire " + p);
            exiger(pareilles == n - arrets.Count && pareilles > vides, $"corrections entre deux Kbis : {pareilles}/{n - arrets.Count} paires caractère pour caractère comme RIG v2 (dont {vides} sans changement ; {arrets.Count} où RIG v2 s'arrête)");
            var societe = kbis.First(k => k.Contains("<Denomination>", StringComparison.Ordinal));
            exiger(KbisEcarts.Comparer(societe, Regex.Replace(societe, "(<Identification>\\s*(?:<[^>]+>[^<]*</[^>]+>\\s*)*?<Denomination>)[^<]+", "$1CONTRE EPREUVE")).Contains("CONTRE EPREUVE", StringComparison.Ordinal), "contre-épreuve : une dénomination changée se voit");
        }
        finally { if (Environment.GetEnvironmentVariable("RIGV3_BANC_GARDER") is null) try { Directory.Delete(travail, true); } catch (IOException) { } else Console.WriteLine("INFO  : gardé dans " + travail); }
    }

    /// <summary>Les classes a comparer, sans la composition du Kbis qui les precede ; et la fin de KbisXml.Diff (le tri par section), dans une methode a elle.</summary>
    private static async Task DecouperAsync(string kbisXml, string ou)
    {
        async Task<string> Lire(string f) => await File.ReadAllTextAsync(Path.Combine(kbisXml, f), Encoding.UTF8);
        const string usings = "using System; using System.Collections.Generic; using System.Linq; using System.Text; using System.Text.RegularExpressions; using RIG.TOOLS; using RIG.METIER; using RIG.METIER.KBisXml;\n";
        var dossier = await Lire("DossierXml.cs");
        await File.WriteAllTextAsync(Path.Combine(ou, "DossierXml.cs"), usings + "namespace RIG.METIER.KBisXml {\n#region Decoupe\n" + dossier[dossier.IndexOf("public partial class DossierType", StringComparison.Ordinal)..]);
        var diff = await Lire("KbisXmlDiff.cs");
        await File.WriteAllTextAsync(Path.Combine(ou, "KbisXmlDiff.cs"), usings + "namespace RIG.METIER {\npublic class KbisXmlDiff {\n" + diff[diff.IndexOf("internal static bool IsValeursDifferentes", StringComparison.Ordinal)..]);
        var kbis = await Lire("KbisXml.cs");
        await File.WriteAllTextAsync(Path.Combine(ou, "KbisXml.cs"), usings + "namespace RIG.METIER {\npublic static class KbisXmlTemoin {\npublic static string Diff(DossierType type1, DossierType type2) {\nstring diff;\n" + kbis[kbis.IndexOf("// inversion du diff.", StringComparison.Ordinal)..]);
    }

    private static async Task<List<string>> VraisKbisAsync()
    {
        await using var rig = new SqlConnection("Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;Application Name=RigV3.Bancs");
        await rig.OpenAsync();
        await using var cmd = new SqlCommand("SELECT KBIS_XML FROM dbo.KBIS_XML WHERE KBIS_XML IS NOT NULL AND KBIS_XML LIKE '%<PersonneRCS>%' ORDER BY HASHBYTES('MD5', CONVERT(varchar(20), KBIS_ID_KBIS))", rig) { CommandTimeout = 300 };
        await using var r = await cmd.ExecuteReaderAsync();
        var lus = new List<string>();
        while (await r.ReadAsync()) lus.Add(r.GetString(0));
        return lus;
    }

    /// <summary>Une correction au hasard dans la partie que le registre compare (Extrait) : 1 a 3 valeurs changees, elements retires ou doubles sous un autre numero.</summary>
    private static string Retoucher(string kbis, Random hasard)
    {
        var x = XDocument.Parse(kbis, LoadOptions.PreserveWhitespace);
        var extrait = x.Root!.Elements().First(e => e.Name.LocalName == "Extrait");
        for (var i = hasard.Next(1, 4); i > 0; i--)
        {
            var tous = extrait.Descendants().ToList();
            var e = tous[hasard.Next(tous.Count)];
            var repete = tous.Where(t => t.Name.LocalName is "Etablissement" or "Observation" or "Representant" or "ActiviteFonds" or "Intervenant").ToList();
            switch (hasard.Next(4))
            {
                case 0 when !e.HasElements && e.Value.Length > 0: e.Value = Autre(e.Value, hasard); break;
                case 1 when e.Name.LocalName is not ("NumeroChrono" or "Date" or "Numero"): e.Remove(); break;
                case 2 when repete.Count > 0:
                    var r = repete[hasard.Next(repete.Count)];
                    var double_ = new XElement(r);
                    if (double_.Elements().FirstOrDefault(n => n.Name.LocalName == "NumeroChrono") is { } numero) numero.Value = "99";
                    r.AddAfterSelf(double_);
                    break;
                default:
                    var feuilles = tous.Where(t => !t.HasElements && t.Value.Length > 0).ToList();
                    var f = feuilles[hasard.Next(feuilles.Count)];
                    f.Value = Autre(f.Value, hasard);
                    break;
            }
        }
        return x.Root.ToString(SaveOptions.DisableFormatting);
    }

    private static string Autre(string v, Random hasard) => v switch
    {
        "true" => "false", "false" => "true",
        _ when Regex.IsMatch(v, @"^\d{4}-\d\d-\d\d") => "2019-0" + hasard.Next(1, 10) + "-17" + v[10..],
        _ when Regex.IsMatch(v, @"^\d+$") => (long.Parse(v) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ when Regex.IsMatch(v, @"^--\d\d-\d\d$") => "--06-30",
        _ => hasard.Next(3) switch { 0 => v + " bis", 1 => v.ToUpperInvariant(), _ => v.Replace("e", "é", StringComparison.Ordinal) + " l'autre" },
    };

    private static string PremierEcart(string a, string b)
    {
        static string[] Morceaux(string s) => s.Split("</section>");
        var (x, y) = (Morceaux(a), Morceaux(b));
        for (var i = 0; i < Math.Max(x.Length, y.Length); i++)
            if (x.ElementAtOrDefault(i) != y.ElementAtOrDefault(i)) return $"\n    V2 {x.ElementAtOrDefault(i)?[..Math.Min(600, x[i].Length)]}\n    V3 {y.ElementAtOrDefault(i)?[..Math.Min(600, y[i].Length)]}";
        return "";
    }

    private static async Task<(int Code, string Dit)> Lancer(string programme, params string[] arguments)
    {
        var info = new System.Diagnostics.ProcessStartInfo(programme) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(info)!;
        var (o, e) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
        await p.WaitForExitAsync();
        return (p.ExitCode, await o + await e);
    }
}
