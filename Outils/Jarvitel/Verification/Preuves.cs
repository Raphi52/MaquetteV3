using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RigV3.Verification;

internal record Instance(string Pilote, string Source, string Version);
internal record Preparation(string Pilote, string Suivi, int Revision, string Commit, string Controle,
    string Source, string Precedente, string IdPrecedente, DateTimeOffset CreeLe);
internal record Demande(string Essai, string Copie, Preparation Base);
internal record Mesure(string Commande, int Code, string Empreinte);
internal record Resultat(string Etat, string Pilote, string Suivi, int Revision, string Essai, string Commit,
    string Controle, string Source, string Changement, string Proposition, string Version, string Precedente,
    string? Servie, DateTimeOffset PrepareLe, IReadOnlyList<Mesure> Commandes);
internal record Enveloppe(string Preuve, Resultat Resultat);
internal sealed class Refus(string message) : Exception(message);

internal static class Preuve
{
    internal const string Composant = "web/src/composants/ListeModerne.tsx";
    internal const string Test = "web/src/composants/ListeModerne.test.tsx";
    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };
    internal static string Json(object valeur) => JsonSerializer.Serialize(valeur, Options);
    internal static T LireJson<T>(string texte) where T : class =>
        JsonSerializer.Deserialize<T>(texte, Options) ?? throw new Refus("Document absent.");
    internal static string Sha(string texte) => Sha(Encoding.UTF8.GetBytes(texte));
    internal static string Sha(byte[] octets) => Convert.ToHexStringLower(SHA256.HashData(octets));
    internal static void Exiger(bool vrai, string objet)
    {
        if (!vrai) throw new Refus(objet);
    }

    static string Ressource(string nom)
    {
        using var flux = typeof(Preuve).Assembly.GetManifestResourceStream(nom)!;
        using var lecteur = new StreamReader(flux);
        return lecteur.ReadToEnd();
    }

    internal static readonly string Reference = Ressource("liste");
    static readonly string TestWeb = Ressource("test");
    internal static readonly string Controle = Sha(File.ReadAllBytes(typeof(Preuve).Assembly.Location));

    // Le répertoire courant est celui du projet de confiance. Jamais de git, npm, script,
    // dépendance ou configuration chargés depuis la copie proposée par le modèle.
    internal static string Commit(bool verifierDepot = false, List<Mesure>? journal = null)
    {
        Exiger(File.Exists("RigV3Desktop.csproj") &&
               File.ReadAllText(Composant) == Reference && File.ReadAllText(Test) == TestWeb &&
               Sha(File.ReadAllBytes(typeof(Preuve).Assembly.Location)) == Controle,
               "Source, test ou vérificateur périmé.");
        var (code, sortie) = Executer("git", ".", ["rev-parse", "--verify", "HEAD"]);
        journal?.Add(new("git rev-parse --verify HEAD", code, Sha(sortie)));
        var commit = sortie.Trim();
        Exiger(code == 0 && Regex.IsMatch(commit, @"\A[a-f0-9]{40}\z"), "Révision Git indisponible.");
        if (verifierDepot)
        {
            foreach (var (chemin, attendu) in new[] { (Composant, Reference), (Test, TestWeb) })
            {
                var (lu, contenu) = Executer("git", ".", ["--no-lazy-fetch", "cat-file", "blob", commit + ":" + chemin]);
                Exiger(lu == 0 && contenu.ReplaceLineEndings("\n") == attendu.ReplaceLineEndings("\n"),
                    "Le composant ou le contrôle diffère de la révision Git.");
            }
        }
        return commit;
    }

    // Seuls les littéraux du format CSV sont variables. Même dans cette fonction,
    // aucun identifiant, appel, opérateur, commentaire ou caractère libre ne passe.
    static readonly Regex Litteraux = new(
        """/\[(?:"|;|,|\\r|\\n|\\t){1,8}\]/(?=\.test\(v\))|(?<=\.join\()'(?:;|,|\\r|\\n|\\t){1,2}'(?=\))|(?<=v\.replace\(/"/g, )'"{1,2}'(?=\))""",
        RegexOptions.CultureInvariant);

    static (string Corps, string Structure) Extraire(string texte)
    {
        int debut = texte.IndexOf("export function texteCsv(", StringComparison.Ordinal);
        int corps = debut < 0 ? -1 : texte.IndexOf('{', debut);
        int fin = corps < 0 ? -1 : texte.IndexOf("\n}", corps, StringComparison.Ordinal);
        Exiger(corps > 0 && fin > corps && !texte.Contains('\0'), "Fonction texteCsv absente ou invalide.");
        string fonction = texte[corps..(fin + 2)];
        Exiger(Litteraux.Count(fonction) == 4, "Littéraux CSV non autorisés.");
        return (fonction, texte[..corps] + Litteraux.Replace(fonction, "\0") + texte[(fin + 2)..]);
    }

    internal static string Construire(string source)
    {
        var (corps, structure) = Extraire(source);
        Exiger(structure == Extraire(Reference).Structure, "Changement hors des littéraux CSV.");
        // Les deux annotations TypeScript sont fixes et contrôlées avant extraction.
        corps = corps.Replace("(v: string) =>", "(v) =>", StringComparison.Ordinal);
        return $$"""
            <!doctype html>
            <html lang="fr"><head><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'">
            <title>RIG · Export CSV d’essai</title>
            <style>body{font:16px/1.5 system-ui;margin:3rem auto;max-width:42rem;padding:0 1rem}
            h1{font-size:1.55rem}button{font:inherit;padding:.4rem 1rem;cursor:pointer}
            pre{border-inline-start:3px solid;padding:.6rem 1rem;white-space:pre-wrap}</style></head>
            <body><small>RIG · Instance locale d’essai</small><h1>Export CSV de la liste</h1>
            <p>Une cellule contient deux lignes. L’export doit les garder entre guillemets.</p>
            <button type="button">Exporter</button><pre aria-live="polite"></pre>
            <script>
            function texteCsv(entetes, lignes) {{corps}}
            document.querySelector('button').onclick = () => {
              document.querySelector('pre').textContent =
                texteCsv(['N°','Libellé'], [['001','Ligne 1\nLigne 2'], ['002','Validé']])
            }
            </script></body></html>
            """;
    }

    // Le cas de non-régression de ListeModerne.test.tsx:214 est rejoué sur
    // chacune des trois pages, en plus de la sonde indépendante du bouton.
    const string Sonde = """""
        import { JSDOM } from 'jsdom'
        const {window} = new JSDOM(html, {runScripts:'dangerously'})
        const bouton = window.document.querySelector('button')
        bouton.click()
        const csv = window.document.querySelector('pre').textContent
        if (!csv || typeof window.texteCsv !== 'function') throw Error('Geste absent')
        const geste = csv === 'N°;Libellé\r\n001;"Ligne 1\nLigne 2"\r\n002;Validé'
        const autres = window.texteCsv(['N°', 'Libelle'], [['004176', 'Modification - SCI "DU" PARC'], ['1', 'a;b']])
          === 'N°;Libelle\r\n004176;"Modification - SCI ""DU"" PARC"\r\n1;"a;b"'
          && window.texteCsv(['Été'], []) === 'Été'
          && window.texteCsv(['A','B'], [['','a\rb'], ['a,b','"']]) === 'A;B\r\n;"a\rb"\r\na,b;""""'
        console.log(JSON.stringify({geste, autres, csv}))
        process.exitCode = geste ? (autres ? 0 : 11) : 10
        window.close()
        """"";

    internal static int Jouer(string etape, string page, List<Mesure> journal)
    {
        var (code, sortie) = Executer("node", "web", ["--input-type=module", "-"],
            "const html=" + Json(page) + "\n" + Sonde);
        journal.Add(new($"node --input-type=module - (Exporter et non-régressions, {etape})", code, Sha(sortie)));
        Exiger(code is 0 or 10 or 11, "Sonde interrompue (Node et jsdom de web requis).");
        using var doc = JsonDocument.Parse(sortie);
        var r = doc.RootElement;
        Exiger(r.GetProperty("geste").GetBoolean() == (code != 10)
            && (code != 0 || r.GetProperty("autres").GetBoolean()), "Résultat de sonde incohérent.");
        return code;
    }

    static (int Code, string Sortie) Executer(string outil, string dossier, string[] arguments, string? entree = null)
    {
        var info = new ProcessStartInfo(outil)
        {
            WorkingDirectory = Path.GetFullPath(dossier), UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        foreach (var nom in info.Environment.Keys.Where(k => k.StartsWith("NODE_", StringComparison.OrdinalIgnoreCase)
            || k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToArray()) info.Environment.Remove(nom);
        using var p = Process.Start(info) ?? throw new Refus("Sonde indisponible.");
        var sortie = p.StandardOutput.ReadToEndAsync();
        var erreur = p.StandardError.ReadToEndAsync();
        using var delai = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            if (entree != null)
                p.StandardInput.WriteAsync(entree.AsMemory(), delai.Token).GetAwaiter().GetResult();
            p.StandardInput.Close();
            p.WaitForExitAsync(delai.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) { throw new Refus("Délai de la sonde dépassé."); }
        finally { if (!p.HasExited) p.Kill(); }
        erreur.GetAwaiter().GetResult();
        return (p.ExitCode, sortie.GetAwaiter().GetResult());
    }
}
