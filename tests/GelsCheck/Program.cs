using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;
using GelsCheck;
using RigV3Desktop.Pont;

// Banc des SONDES DE GEL (Pont/SondeGels.cs, conv-2907) : on ne relit pas le code, on FIGE un vrai fil d'interface
// (un Dispatcher WPF sur son fil STA, comme celui de l'application), puis on relit gels.jsonl :
//   1. un calcul declare (le CPU brule)            -> le gel porte son nom et la cause « boucle-tenue » ;
//   2. une attente declaree (Thread.Sleep)          -> la cause « entree-sortie-bloquante » ;
//   3. la SUITE d'une methode async, non declaree   -> nommee par le Dispatcher : « Travaux.SuiteLourdeAsync (suite) » ;
//   4. un geste lourd par le PONT (Repartiteur)     -> « racine:lourd », et son appel unitaire « io:racine:lourd » ;
//   5. un gel de plus de 5 s                        -> le temoin « gel-en-cours » est ecrit PENDANT le gel ;
//   6. un DispatcherTimer bloque                   -> le nom du gestionnaire Tick ;
// puis les taches longues de la page arrivent par le pont (« SondeGels.Page ») sous « renderer:<fonction> ».

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

// --- 0. La cause, sur des chiffres
Exiger(SondeGels.Classer(1000, 800, 0) == "boucle-tenue", "cause : 800 ms de CPU sur 1 s de gel = notre code calculait");
Exiger(SondeGels.Classer(1000, 30, 20) == "entree-sortie-bloquante", "cause : ni CPU ni retard du fil de garde = l'interface attendait");
Exiger(SondeGels.Classer(1000, 30, 900) == "process-prive-de-cpu", "cause : le fil de garde aussi en retard = la machine etait saturee");

// --- 0 bis. Les noms generes par le compilateur, ramenes a ceux du code
Exiger(SondeGels.NomDeMethode("<ChargerAsync>d__12") == "ChargerAsync", "nom : machine async -> ChargerAsync");
Exiger(SondeGels.NomDeMethode("<Brancher>b__3_0") == "Brancher", "nom : lambda -> la methode qui la porte");
Exiger(SondeGels.NomDeMethode("<<Main>$>g__Envoyer|0_5") == "Envoyer", "nom : fonction locale -> Envoyer");
Exiger(SondeGels.NomDeMethode("<<Main>$>b__0_3") == "Main", "nom : lambda du programme principal -> Main (jamais « <Main »)");
Exiger(SondeGels.NomDeMethode("Pousser") == "Pousser", "nom : une methode ordinaire reste telle quelle");

// --- 0 ter. Une tache longue de la page nommee par ce qui coute, pas par le moteur de React
Exiger(SondeGels.NomDeTache("rangerWidgets", "BUTTON.onclick", "FACT") == "rangerWidgets", "page : une fonction de l'application nomme la tache");
Exiger(SondeGels.NomDeTache("performWorkUntilDeadline", "MessagePort.onmessage", "PROC_MDIL") == "PROC_MDIL (React)",
    "page : l'ordonnanceur de React ne nomme rien -- l'ecran affiche prend sa place");
Exiger(SondeGels.NomDeTache(null, null, "Application") == "Application", "page : sans script, l'ecran affiche");
Exiger(SondeGels.NomDeTache(null, "IMG.onload", null) == "IMG.onload", "page : sans script ni ecran, ce qui a lance la tache");

var dossier = Path.Combine(Path.GetTempPath(), "rigv3-gels-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(dossier);
Environment.SetEnvironmentVariable("RIGV3_ETAT", Path.Combine(dossier, "accueil.json"));
var journal = Path.Combine(dossier, "gels.jsonl");

// Le fil d'interface du banc : un Dispatcher qui tourne, comme celui de MainWindow.
Dispatcher? ui = null;
using var pret = new ManualResetEventSlim();
var filUi = new Thread(() => { ui = Dispatcher.CurrentDispatcher; pret.Set(); Dispatcher.Run(); }) { IsBackground = true };
filUi.SetApartmentState(ApartmentState.STA);
filUi.Start();
pret.Wait();

string[] pendant = [];
try
{
    SondeGels.Demarrer(ui!, journal);
    Exiger(SondeGels.Journal == journal, "la sonde ecrit dans le journal demande");
    Thread.Sleep(400);

    ui!.Invoke(() => { using var _ = SondeGels.Operation("banc:calcul"); Travaux.Tourner(700); });
    Thread.Sleep(500);
    ui.Invoke(() => { using var _ = SondeGels.Operation("banc:attente"); Thread.Sleep(700); });
    Thread.Sleep(500);
    ui.Invoke(() => { _ = Travaux.SuiteLourdeAsync(); });
    Thread.Sleep(1300);

    // Meme chemin que la reprise a chaud de MainWindow. Le Dispatcher ne voit que le relais WPF.
    ui.Invoke(() =>
    {
        var minuteur = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
        minuteur.Tick += Travaux.AttendreMinuteur;
        minuteur.Start();
    });
    Thread.Sleep(1200);

    // Comme MainWindow, lancer la preparation depuis la fenetre, sonde active. Sinon le premier
    // appel d'ecran (ici SondeGels.Page) recense toutes les methodes sur le fil des clics.
    ui.Invoke(Repartiteur.PreparerAsync).GetAwaiter().GetResult();
    var postes = new List<string>();
    var pont = new Repartiteur(new RacineBanc(), json => { lock (postes) postes.Add(json); }, a => ui.BeginInvoke(a));
    void Envoyer(int numero, string nom, params object?[] args)
    {
        // WebView2 livre un message deja ecrit par la page.
        var message = JsonSerializer.Serialize(new { appel = numero, nom, args }, Repartiteur.Json);
        ui.Invoke(() => pont.Recevoir(message)).GetAwaiter().GetResult();
    }
    Envoyer(1, "Racine.Ouvrir");
    Envoyer(2, "Racine.Rappeler", "lourd", null);
    Thread.Sleep(500);
    Envoyer(3, "SondeGels.Page", new object[]
    {
        new[]
        {
            new { ts = "2026-12-19T10:00:00.000Z", dureeMs = 640, bloquantMs = 590, ile = "PlanTravail", ecran = "FACT",
                  scripts = new[] { new { fonction = "rangerWidgets", source = "Grille.tsx", invocateur = "BUTTON.onclick", dureeMs = 580 } } },
            new { ts = "2026-12-19T10:00:01.000Z", dureeMs = 120, bloquantMs = 70, ile = "PlanTravail", ecran = "FACT",
                  scripts = Array.Empty<object>().Select(_ => new { fonction = "", source = "", invocateur = "", dureeMs = 0 }).ToArray() },
        },
    });
    lock (postes)
        Exiger(postes.Any(p => p.Contains("\"reponse\":3") && !p.Contains("\"erreur\"")), "pont : « SondeGels.Page » est une methode connue du repartiteur");

    // Un gel de plus de 5 s : le temoin doit etre ecrit PENDANT, lu ici avant la fin du gel.
    var lecteur = Task.Run(() =>
    {
        Thread.Sleep(SondeGels.EnCoursMs + 900);
        SondeGels.Vider();
        pendant = File.ReadAllLines(journal);
    });
    ui.Invoke(() => { using var _ = SondeGels.Operation("banc:long"); Thread.Sleep(SondeGels.EnCoursMs + 1500); });
    lecteur.Wait();
    Thread.Sleep(400);
}
finally
{
    SondeGels.Arreter(ui!);
}

var lignes = File.ReadAllLines(journal).Select(l => JsonDocument.Parse(l).RootElement).ToList();
string Texte(JsonElement e, string nom) => e.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
int Ms(JsonElement e) => e.TryGetProperty("blocageMs", out var v) ? v.GetInt32() : -1;
JsonElement? Gel(string operation) => lignes.Cast<JsonElement?>().FirstOrDefault(l => Texte(l!.Value, "operation") == operation && Texte(l.Value, "temoin") == "");
Console.WriteLine($"--- {lignes.Count} lignes :");
foreach (var l in lignes) Console.WriteLine("     " + l.GetRawText());

Exiger(lignes.Count > 0 && Texte(lignes[0], "temoin") == "demarrage" && lignes[0].GetProperty("pid").GetInt32() == Environment.ProcessId,
    "la premiere ligne est le temoin de demarrage (un journal muet sans elle ne prouverait rien)");

var calcul = Gel("banc:calcul");
Exiger(calcul is { } c1 && Texte(c1, "cause") == "boucle-tenue" && Ms(c1) is >= 590 and <= 1500 && Texte(c1, "appelant") == "",
    $"1. calcul de 700 ms : gel nomme « banc:calcul », cause boucle-tenue, au plus une periode de moins ; sans le relais du Dispatcher en appelant ({calcul?.GetRawText()})");
Exiger(Gel("io:banc:calcul") is { } io1 && Ms(io1) >= 650, "1. le meme calcul est chronometre seul (« io:banc:calcul »)");

var attente = Gel("banc:attente");
Exiger(attente is { } a1 && Texte(a1, "cause") == "entree-sortie-bloquante" && Ms(a1) is >= 590 and <= 1500,
    $"2. attente de 700 ms : cause entree-sortie-bloquante ({attente?.GetRawText()})");

var suite = lignes.Cast<JsonElement?>().FirstOrDefault(l => Texte(l!.Value, "operation").Contains("SuiteLourdeAsync"));
Exiger(suite is { } s1 && Texte(s1, "operation") == "fil:Travaux.SuiteLourdeAsync (suite)" && Texte(s1, "cause") == "boucle-tenue"
       && Ms(s1) >= 490,
    $"3. la suite d'une methode async, non declaree, est nommee par le Dispatcher ({suite?.GetRawText()})");

var geste = Gel("racine:lourd");
Exiger(geste is { } g1 && Ms(g1) >= 390, $"4. un geste lourd remonte par le pont porte son nom (« racine:lourd ») ({geste?.GetRawText()})");
Exiger(Gel("io:racine:lourd") is not null, "4. et sa partie synchrone est chronometree seule (« io:racine:lourd »)");

var page = Gel("renderer:rangerWidgets");
Exiger(page is { } p1 && Ms(p1) == 640 && Texte(p1, "appelant") == "rangerWidgets @ Grille.tsx" && Texte(p1, "ecran") == "FACT"
       && Texte(p1, "ts") == "2026-12-19T10:00:00.0000000+00:00"
       && p1.GetProperty("scripts")[0].GetProperty("fonction").GetString() == "rangerWidgets",
    $"page : la tache longue est nommee par son script le plus long, avec l'ecran affiche ({page?.GetRawText()})");
Exiger(lignes.Count(l => Texte(l, "operation").StartsWith("renderer:")) == 1, "page : une tache sous le seuil (120 ms) ne s'ecrit pas");

var enCours = pendant.Select(l => JsonDocument.Parse(l).RootElement).FirstOrDefault(l => Texte(l, "temoin") == "gel-en-cours");
Exiger(enCours.ValueKind == JsonValueKind.Object && Texte(enCours, "operation") == "banc:long" && Ms(enCours) >= SondeGels.EnCoursMs,
    "5. un gel de plus de 5 s laisse une trace PENDANT qu'il dure (temoin « gel-en-cours »)");
Exiger(Gel("banc:long") is { } l1 && Ms(l1) >= SondeGels.EnCoursMs + 1000, "5. puis sa duree reelle quand le fil revient");

Exiger(Gel("fil:Travaux.AttendreMinuteur") is { } t && Ms(t) >= 490 && Texte(t, "cause") == "entree-sortie-bloquante",
    "6. l'attente du minuteur porte le nom de son gestionnaire Tick");

var inattendus = lignes.Where(l => Texte(l, "temoin") == "" && !Texte(l, "operation").StartsWith("io:")
        && Texte(l, "operation") != "fil:Travaux.AttendreMinuteur"
        && Texte(l, "operation") is not ("banc:calcul" or "banc:attente" or "racine:lourd" or "renderer:rangerWidgets" or "banc:long")
        && !Texte(l, "operation").Contains("SuiteLourdeAsync")).ToList();
Exiger(inattendus.Count == 0, $"aucun gel invente entre les blocages ({string.Join(" | ", inattendus.Select(l => l.GetRawText()))})");

try { Directory.Delete(dossier, recursive: true); } catch (IOException) { }
Console.WriteLine(echecs.Count == 0 ? "GelsCheck : VERT" : $"GelsCheck : ROUGE ({echecs.Count})");
return echecs.Count == 0 ? 0 : 1;

namespace GelsCheck
{
    internal static class Travaux
    {
        public static void AttendreMinuteur(object? sender, EventArgs e)
        {
            ((DispatcherTimer)sender!).Stop();
            Thread.Sleep(600);
        }

        public static void Tourner(int ms)
        {
            var chrono = Stopwatch.StartNew();
            var x = 0.0;
            while (chrono.ElapsedMilliseconds < ms) x += Math.Sqrt(x + 1);
            GC.KeepAlive(x);
        }

        /// <summary>Rend la main tout de suite, puis CALCULE sur le fil de l'interface apres son await : le cas des ecrans.</summary>
        public static async Task SuiteLourdeAsync()
        {
            await Task.Delay(50);
            Tourner(600);
        }
    }

    /// <summary>Une racine minimale : un geste « lourd » qui tient le fil 500 ms avant de rendre la main.</summary>
    internal sealed class RacineBanc : RacineWeb
    {
        public override string Composant => "Banc";
        public override string[] Rappels => ["lourd"];
        public override IReadOnlyDictionary<string, object?> Proprietes() => new Dictionary<string, object?>();
        public override Task Rappeler(string nom, JsonElement valeur)
        {
            if (nom == "lourd") Travaux.Tourner(500);
            return Task.CompletedTask;
        }
    }
}
