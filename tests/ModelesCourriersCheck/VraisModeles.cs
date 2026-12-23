using System.Diagnostics;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Courriels;
using RigV3.Serveur.Socle.Editions;

namespace ModelesCourriersCheck;

// LES VRAIS MODELES du greffe (copie de dev du poste, en LECTURE SEULE) : le serveur et l'ecran les lisent pareil, et les ouvrir puis les enregistrer sans y
// toucher ne change rien. Les corps partent dans un dossier temporaire, supprime en sortie : ils portent des noms et des signatures de vraies personnes, ils
// n'entrent jamais dans le depot. L'ecran les relit par son propre code (web/src/ecrans/modelesCourriers/allerRetour.test.ts, variable RIGV3_MODELES).
internal static class VraisModeles
{
    /// <summary>La chaine de la base V3 de la copie de dev ; null si elle n'est pas sur ce poste.</summary>
    private static string? BaseDeDev()
    {
        var fichier = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        if (!File.Exists(fichier)) return null;
        using var d = JsonDocument.Parse(File.ReadAllText(fichier));
        string T(string cle) => d.RootElement.GetProperty(cle).GetString()!;
        // Le compte des bancs (BaseJetable), sur le serveur et la base de la copie.
        return new SqlConnectionStringBuilder(RigV3.Base.BaseJetable.ServeurDesBancs())
            { DataSource = T("serveur"), InitialCatalog = T("baseV3"), ConnectTimeout = 15, ApplicationIntent = ApplicationIntent.ReadOnly }.ConnectionString;
    }

    public static async Task JouerAsync(Action<bool, string> exiger)
    {
        Console.WriteLine();
        Console.WriteLine("--- Les vrais modeles de la copie de dev");
        if (BaseDeDev() is not { } chaine)
        {
            Console.WriteLine("SAUTE  la copie de dev n'est pas sur ce poste (.\\donnees-dev.ps1)");
            return;
        }
        var dossier = Directory.CreateTempSubdirectory("rigv3-modeles-").FullName;
        try
        {
            var rangs = new Dictionary<string, string[]>();
            int assainis = 0, ansi = 0, boiteux = 0;
            await using (var cn = new SqlConnection(chaine))
            {
                await cn.OpenAsync();
                foreach (var code in await CodesAsync(cn))
                {
                    if (await MoteurModelesHtml.ModeleAsync(cn, code, CancellationToken.None, MoteurModelesHtml.Origine) is not { } m) continue;
                    var corps = ModelesCourriers.Couper(m.Corps).Corps;
                    if (ReglesCourriels.Assainir(corps) != corps) assainis++;
                    if (ModelesCourriers.EnAnsi(corps) != corps) ansi++;
                    if (!ModelesCourriers.ReperesEntiers(corps)) boiteux++;
                    var nom = string.Concat(code.Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '~'));
                    await File.WriteAllTextAsync(Path.Combine(dossier, nom + ".html"), corps);
                    rangs[nom] = [.. ModelesCourriers.Paragraphes(corps).Select(p => new string([.. ModelesCourriers.Texte(corps[p.Debut..p.Fin]).Where(c => !char.IsWhiteSpace(c) && !char.IsControl(c))]))];
                }
            }
            await File.WriteAllTextAsync(Path.Combine(dossier, "paragraphes.json"), JsonSerializer.Serialize(rangs));
            Console.WriteLine($"       {rangs.Count} modeles lus, {rangs.Values.Sum(r => r.Length)} paragraphes, {boiteux} aux passages deja boiteux dans RIG v2");
            exiger(rangs.Count > 800, $"la copie de dev porte les modeles du greffe ({rangs.Count})");
            exiger(assainis == 0, $"le controle du contenu actif ne change aucun modele de RIG v2 ({assainis} changes)");
            exiger(ansi == 0, $"l'encodage des modeles ne change aucun d'eux ({ansi} changes)");
            // Sur un poste charge, vitest abandonne quand son processus de test met plus de 60 s a demarrer (« Failed to start … worker », mesure le 22/12/2026) : aucun test
            // n'a alors tourne, on le relance ; un test qui a tourne et echoue n'est pas rejoue.
            var (code0, sortie) = await VitestAsync(dossier);
            for (var essai = 1; essai < 4 && code0 != 0 && sortie.Contains("Timeout waiting for worker", StringComparison.Ordinal); essai++) (code0, sortie) = await VitestAsync(dossier);
            var bilan = Path.Combine(dossier, "aller-retour.txt");
            var texte = File.Exists(bilan) ? await File.ReadAllTextAsync(bilan) : sortie;
            exiger(code0 == 0, $"l'ecran ouvre et reecrit chaque modele a l'identique, et numerote ses paragraphes comme le serveur : {texte.Trim()}");
        }
        finally { Directory.Delete(dossier, true); }
    }

    private static async Task<List<string>> CodesAsync(SqlConnection cn)
    {
        await using var cmd = new SqlCommand("SELECT MQTT_CODE_MAQUETTE FROM v2.MAQUETTE WHERE MQTT_TYPE_MAQUETTE = 'RIG' ORDER BY MQTT_CODE_MAQUETTE", cn);
        var codes = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) codes.Add(r.GetString(0).Trim());
        return codes;
    }

    private static async Task<(int Code, string Sortie)> VitestAsync(string dossier)
    {
        var web = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../web"));
        var vitest = Path.Combine(web, "node_modules", "vitest", "vitest.mjs");
        if (!File.Exists(vitest)) return (1, $"vitest absent ({vitest}) : npm ci dans web/");
        var p = new ProcessStartInfo("node") { WorkingDirectory = web, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in new[] { vitest, "run", "src/ecrans/modelesCourriers/allerRetour.test.ts" }) p.ArgumentList.Add(a);
        p.Environment["RIGV3_MODELES"] = dossier;
        using var processus = Process.Start(p)!;
        var sortie = processus.StandardOutput.ReadToEndAsync();
        var erreurs = processus.StandardError.ReadToEndAsync();
        await processus.WaitForExitAsync();
        var tout = (await sortie + await erreurs).Trim();
        return (processus.ExitCode, tout.Length > 1500 ? tout[^1500..] : tout);
    }
}
