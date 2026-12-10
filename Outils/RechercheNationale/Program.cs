using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using RigV3.RechercheNationale;

// ============================================================
// L'INDEX NATIONAL DU PILOTE (plan-d1422f81, lot 1, 2026-12-10). Mode d'emploi : docs/recherche-nationale.md.
//
//   RigV3.RechercheNationale charger [--url http://127.0.0.1:9200] [--refaire] [--lot 5000] [--envois 3] [--rapport <fichier.json>]
//       cree l'index rig-national et y charge les cinq tables de RIG_DEV, RIG_RECETTE (SQL-DEV\DEV) et
//       RIG_ST_ETIENNE_QUALIF (DEVBD5), lues en SELECT seul ; compare les fiches de l'index aux COUNT SQL.
//       Deja charge (meme version, comptes justes) : rien n'est refait, les comptes sont relus. --refaire : recharge.
//       Rapport : %LOCALAPPDATA%\RigV3\recherche-nationale\chargement.json par defaut.
//   RigV3.RechercheNationale chercher --texte "<recherche>" [--taille 10] [--greffes DEV,RECETTE] [--url ...]
//       la recherche telle que la route du serveur la fera (AnalyseurIndex.Requete), resultats et temps de reponse.
// Code de sortie : charger 0 index complet et juste, 1 comptes faux ou echec ; chercher 0 ; 2 commande mal formee ;
// 3 refuse (moteur hors du poste, source de production).
// ============================================================

Console.OutputEncoding = Encoding.UTF8;
var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
for (var i = 1; i < args.Length; i++)
{
    if (!args[i].StartsWith("--", StringComparison.Ordinal)) { Console.Error.WriteLine($"option inattendue : {args[i]}"); return 2; }
    o[args[i][2..]] = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : "";
}
string? Opt(string n) => o.GetValueOrDefault(n);
var url = new Uri(Opt("url") ?? "http://127.0.0.1:9200/");

switch (args.FirstOrDefault())
{
    case "charger":
    {
        var rapportFichier = Opt("rapport") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "recherche-nationale", "chargement.json");
        try
        {
            var r = await ChargementIndex.ChargerAsync(new OptionsChargement
            {
                Url = url,
                Refaire = o.ContainsKey("refaire"),
                TailleLot = Opt("lot") is { } l ? int.Parse(l, CultureInfo.InvariantCulture) : 5_000,
                Envois = Opt("envois") is { } e ? int.Parse(e, CultureInfo.InvariantCulture) : 3,
            });
            Directory.CreateDirectory(Path.GetDirectoryName(rapportFichier)!);
            await File.WriteAllTextAsync(rapportFichier, JsonSerializer.Serialize(r, ChargementIndex.Json));
            Console.WriteLine();
            Console.WriteLine(ChargementIndex.EnTexte(r));
            Console.WriteLine($"Rapport : {rapportFichier}");
            Console.WriteLine(r.Juste ? $"Index {AnalyseurIndex.Index} complet : {r.FichesIndexees:N0} fiches, egales aux COUNT SQL (hors prevention)."
                                      : $"Index {AnalyseurIndex.Index} FAUX : les fiches de l'index ne sont pas egales aux COUNT SQL (tableau ci-dessus).");
            return r.Juste ? 0 : 1;
        }
        catch (RefusChargement e) { Console.Error.WriteLine(e.Message); return 3; }
        catch (Exception e) when (e is InvalidOperationException or HttpRequestException or Microsoft.Data.SqlClient.SqlException or TaskCanceledException)
        {
            Console.Error.WriteLine($"Chargement arrete : {e.Message}");
            return 1;
        }
    }
    case "chercher" when Opt("texte") is { Length: > 0 } texte:
    {
        if (!url.IsLoopback) { Console.Error.WriteLine($"Refuse : le moteur {url} n'est pas sur ce poste."); return 3; }
        using var http = ChargementIndex.Client(url, TimeSpan.FromSeconds(30));
        var taille = Opt("taille") is { } t ? int.Parse(t, CultureInfo.InvariantCulture) : 10;
        var greffes = Opt("greffes")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var chrono = Stopwatch.StartNew();
        using var rep = await http.PostAsync($"{AnalyseurIndex.Index}/_search",
            new StringContent(AnalyseurIndex.Requete(texte, taille, greffes), Encoding.UTF8, "application/json"));
        var corps = await rep.Content.ReadAsStringAsync();
        var ms = chrono.Elapsed.TotalMilliseconds;
        if (!rep.IsSuccessStatusCode) { Console.Error.WriteLine($"HTTP {(int)rep.StatusCode} {corps}"); return 1; }
        using var doc = JsonDocument.Parse(corps);
        var total = doc.RootElement.GetProperty("hits").GetProperty("total");
        Console.WriteLine($"« {texte} » : {total.GetProperty("value").GetInt64():N0}{(total.GetProperty("relation").GetString() == "gte" ? "+" : "")} resultats, " +
                          $"{ms:N0} ms (moteur {doc.RootElement.GetProperty("took").GetInt32()} ms)");
        foreach (var x in AnalyseurIndex.Lire(doc.RootElement))
            Console.WriteLine($"  {x.Correspondance,-10} {x.Score,9:N1}  {x.Id,-34} {x.Libelle} | SIREN {x.Siren} | n {x.Numero} | {x.CodePostal} {x.Ville}");
        return 0;
    }
    default:
        Console.Error.WriteLine("Usage : RigV3.RechercheNationale charger [--url http://127.0.0.1:9200] [--refaire] [--lot 5000] [--envois 3] [--rapport <fichier>]");
        Console.Error.WriteLine("        RigV3.RechercheNationale chercher --texte \"<recherche>\" [--taille 10] [--greffes DEV,RECETTE]");
        return 2;
}
