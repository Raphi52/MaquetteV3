using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using RigV3.Temoins;

// ============================================================
// BANC DES REPONSES TEMOINS (lot 13 du plan plan-ed72ac5b, 21/12/2026) : le changement de base ne change AUCUNE reponse du serveur.
//
//   A. Les regles, sans base : ce qui est neutralise et ce qui ne l'est pas ; une difference dit sa route, sa cle et son champ ; un ecart voulu
//      passe s'il est inscrit dans temoins.md, et y devient une faute quand il ne sert plus ou qu'il couvre plus que prevu. Chaque refus a son
//      jumeau accepte.
//   B. Le rejeu : les temoins du jour (le code de reference sur la base figee, enregistres maintenant s'ils manquent), puis le code d'ici sur la
//      meme base : migrations nouvelles, import des domaines nouveaux, vrai serveur sur un port libre, chaque reponse comparee.
//
// VERT (code 0) : toutes les reponses identiques, ou expliquees par un ecart inscrit. ROUGE (code 1) sinon : la route, la cle et le champ ici, les
// valeurs avant et apres dans un fichier HORS du depot (%LOCALAPPDATA%\RigV3\temoins), jamais a l'ecran : ce sont des donnees de personnes.
// Les reponses en erreur dans le temoin sont listees a part, jamais comptees comme vertes.
//
// LANCER : .\tests.ps1 Temoins (3 minutes, 7 au premier banc du jour). RIGV3_TEMOINS_REGLES=1 : la partie A seule.
// ============================================================

Console.OutputEncoding = Encoding.UTF8;
var echecs = 0;
void Exiger(bool ok, string quoi)
{
    Console.WriteLine($"{(ok ? "OK    " : "ECHEC ")}: {quoi}");
    if (!ok) echecs++;
}

// ============================================================ A. LES REGLES

var debut = DateTime.Now;
Cles.Regle[] neutralises = [new("GET /essai/*", "jeton", "tiré au hasard à chaque appel")], ordreLibre = [new("GET /essai/libre", "lignes[]", "aucun ORDER BY")];
var norme = new Normalisation(debut, [("rigv3_banc_TemoinsV3_1", "<base V3>")], neutralises);
JsonNode? Lire(string json, string route = "GET /essai/liste") => norme.Reponse(route, "application/json", Encoding.UTF8.GetBytes(json));
string Forme(string json, string route = "GET /essai/liste") => Lire(json, route)!.ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
Reponse Rep(string json, string route = "GET /essai/liste", int statut = 200) => new(route, route, "numero=1", "/", null, statut, statut >= 400 ? "refus" : null, Lire(json, route), 0);
IReadOnlyList<Difference> Differences(string avant, string apres, string route = "GET /essai/liste") => Comparaison.Comparer(Rep(avant, route), Rep(apres, route), ordreLibre);

var maintenant = debut.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff", CultureInfo.InvariantCulture);
Exiger(Forme($$"""{"lu":"{{maintenant}}","pied":"Page 1 - {{debut:dd/MM/yyyy}} - {{debut:HH:mm:ss}}"}""") == $$"""{"lu":"{{Normalisation.Instant}}","pied":"Page 1 - {{Normalisation.Instant}}"}""",
    "l'heure de l'appel est neutralisée, en ISO comme écrite dans une page");
var autres = $$"""{"jour":"{{debut:yyyy-MM-dd}}","hier":"{{debut.AddDays(-1):yyyy-MM-dd'T'HH:mm:ss}}","acte":"12/03/2019 10:15"}""";
Exiger(Forme(autres) == autres, "jumeau : la date du jour seule, une heure de la veille et une date d'acte restent comparées");
Exiger(Forme("""{"base":"rigv3_banc_TemoinsV3_1","jeton":"a1"}""") == $$"""{"base":"<base V3>","jeton":"{{Normalisation.Neutralise}}"}""", "le nom de la base du passage et un champ nommé dans cles.json sont neutralisés");
Exiger(Differences("""{"jeton":"a"}""", """{"jeton":"b"}""").Count == 0 && Differences("""{"autre":"a"}""", """{"autre":"b"}""").Count == 1, "jumeau : le même changement sur un champ non nommé se voit");

const string trois = """{"lignes":[{"id":"1","nom":"A","ville":"X"},{"id":"2","nom":"B","ville":"Y"},{"id":"3","nom":"C","ville":"Z"}]}""";
Exiger(Differences(trois, trois).Count == 0, "deux réponses identiques : aucune différence");
Exiger(Differences(trois, trois.Replace("\"B\"", "\"Y\"").Replace("\"ville\":\"Y\"", "\"ville\":\"B\"")) is [{ Route: "GET /essai/liste", Cle: "numero=1", Champ: "lignes[].nom", Endroit: "lignes[id=2].nom" }, { Champ: "lignes[].ville" }],
    "deux colonnes échangées : la route, la clé et les deux champs sont nommés, sur la bonne ligne");
Exiger(Differences(trois, trois.Replace("""{"id":"2","nom":"B","ville":"Y"},""", "")) is [{ Champ: "lignes[]", Endroit: "lignes[id=2]", Nature: "ligne absente" }], "une ligne perdue : elle seule est nommée, pas toutes celles qui la suivent");
Exiger(Differences(trois, trois.Replace("\"id\":\"1\"", "\"id\":1")).Count > 0, "un identifiant qui passe de texte à nombre se voit");
const string envers = """{"lignes":[{"id":"3","nom":"C","ville":"Z"},{"id":"2","nom":"B","ville":"Y"},{"id":"1","nom":"A","ville":"X"}]}""";
Exiger(Differences(trois, envers) is [{ Champ: Comparaison.Ordre + "lignes[]" }], "les mêmes lignes dans un autre ordre : l'ordre seul est nommé");
Exiger(Differences(trois, envers, "GET /essai/libre").Count == 0 && Differences(trois, envers.Replace("\"B\"", "\"b\""), "GET /essai/libre") is [{ Champ: "lignes[].nom" }],
    "jumeau : une liste déclarée sans ordre garanti accepte l'autre ordre, pas une autre valeur");
Exiger(Comparaison.Comparer(Rep(trois), Rep("{}", statut: 500), []) is [{ Champ: Comparaison.Statut }], "une lecture qui tombe en erreur se voit");
Exiger(Differences("""{"rangs":[["a","b"],["c","d"]]}""", """{"rangs":[["a","b"],["c","e"]]}""") is [{ Champ: "rangs[][]", Endroit: "rangs[1][1]" }], "une cellule d'un tableau sans identifiant est nommée par son rang");

Exiger(Rep("""{"lignes":[],"total":0,"motif":"aucune date"}""").Vide && Rep("[]").Vide && Rep("""{"numero":"1","flux":[]}""").Vide && Rep("""{"lignes":[],"bases":["DEPOT"]}""").Vide
       && !Rep("""{"lignes":[],"demandes":[{"id":4}]}""").Vide && !Rep(trois).Vide && !Rep("""{"numero":"1","nom":"A","flux":[]}""").Vide,
    "une réponse sans donnée est reconnue (liste vide, ou la clé seule) ; jumeau : une ligne ou un nom suffit à la compter");

string Tableau(string lignes) => $"# Titre\n\n{Comparaison.TitreEcarts}\n\n| Route | Clé | Champ | Au plus | Raison | Lot |\n|---|---|---|---|---|---|\n{lignes}\n\n## Suite\n\n| a | b |\n";
var changee = Differences(trois, trois.Replace("\"B\"", "\"b\""));
(int Reste, int Fautes) Trier(string ligne) { var t = Comparaison.Trier(changee, Comparaison.LireEcarts(Tableau(ligne))); return (t.NonInscrites.Count, t.Fautes.Count); }
Exiger(Trier("") == (1, 0), "un écart non inscrit reste : rouge");
Exiger(Trier("| `GET /essai/liste` | `*` | `lignes[].nom` | 1 | casse corrigée | lot 0 |") == (0, 0), "jumeau : inscrit avec sa raison et son lot, il passe");
Exiger(Trier("| `GET /essai/liste` | `*` | `lignes[].ville` | 1 | rien | lot 0 |") == (1, 1), "un écart inscrit qui ne correspond à rien est refusé : à retirer");
var deux = Differences(trois, trois.Replace("\"B\"", "\"b\"").Replace("\"C\"", "\"c\""));
Exiger(Comparaison.Trier(deux, Comparaison.LireEcarts(Tableau("| `GET /essai/liste` | `*` | `lignes[].nom` | 1 | casse corrigée | lot 0 |"))) is { NonInscrites.Count: 2, Fautes.Count: 1 },
    "un écart inscrit pour une valeur n'en couvre pas deux : la régression d'après ne se cache pas derrière lui");
bool Refuse(string ligne) { try { Comparaison.LireEcarts(Tableau(ligne)); return false; } catch (ErreurTemoins) { return true; } }
Exiger(Refuse("| `GET /essai/liste` | `*` | `lignes[].nom` | 1 |  | lot 0 |") && Refuse("| `GET /essai/*` | `*` | `lignes[].nom` | 1 | tout | lot 0 |"), "un écart sans raison, ou qui viserait plusieurs routes, est refusé");

var cles = Cles.Lire();
var routes = await Passage.RoutesSansBaseAsync(cles);
var declarees = cles.Parametres.Keys.Concat(cles.Recherches.Keys).Concat(cles.Ecartees.Keys).Concat(cles.Ecritures).ToList();
Exiger(routes.Count(r => r.Lecture) > 80 && routes.Any(r => r is { Modele: "GET /ecrans-main/{greffe}/bodacc", Raison: null }), $"les routes viennent du serveur : {routes.Count}, dont {routes.Count(r => r.Lecture)} de lecture");
Exiger(cles.Familles.Values.Sum(f => f.Length) >= 30 && cles.Familles.Values.SelectMany(f => f).All(c => c.Pourquoi.Length > 0) && cles.Ecartees.Values.All(r => r.Length > 0),
    $"l'échantillon : {cles.Familles.Values.Sum(f => f.Length)} clés dans {cles.Familles.Count} familles, chacune avec sa raison ; chaque route écartée aussi");
foreach (var inconnue in Decouverte.RecherchesInconnues(cles)) Console.WriteLine($"INFO  : cles.json (ecrans) demande un critère que le serveur ne cherche plus : {inconnue}");
foreach (var inconnue in declarees.Where(d => routes.All(r => r.Modele != d))) Console.WriteLine($"INFO  : cles.json nomme une route que le serveur ne publie plus : {inconnue}");
foreach (var r in routes.Where(r => r.Lecture && r.Raison?.Contains("cles.json", StringComparison.Ordinal) == true)) Console.WriteLine($"INFO  : route sans témoin, à classer : {r.Modele} ({r.Raison})");

if (Environment.GetEnvironmentVariable("RIGV3_TEMOINS_REGLES") == "1" || echecs > 0) return Conclure("les règles seules");

// ============================================================ B. LE REJEU

try
{
    var v = await Rejeu.VerifierAsync(l => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {l}"));
    Console.WriteLine();
    Console.WriteLine($"Témoins du {v.Temoins.EnTete.Jour}, code de référence {Reference.LireCommit()[..8]} : {Couverture.Phrase(v.Temoins)}");
    Console.WriteLine($"Rejeu : migrations nouvelles {(v.Passage.MigrationsJouees.Count == 0 ? "aucune" : string.Join(", ", v.Passage.MigrationsJouees))} ; import {v.Passage.Import} ; " +
                      $"bases {v.Passage.DureeBases.TotalSeconds:0} s, appels {v.Passage.DureeAppels.TotalSeconds:0} s, en tout {v.Duree.TotalMinutes:0.0} min");
    if (v.EnErreur.Count > 0)
    {
        Console.WriteLine($"À PART : {v.EnErreur.Count} réponse(s) en erreur dans le témoin, qui ne prouvent rien et ne comptent pas comme vertes :");
        foreach (var g in v.EnErreur.GroupBy(r => (r.Route, r.Statut))) Console.WriteLine($"  {g.Key.Route} | {string.Join(", ", g.Select(r => r.Cle).Take(4))}{(g.Count() > 4 ? "..." : "")} : {g.Key.Statut}, {g.Count()} fois");
    }
    var vides = Couverture.Lignes(v.Temoins, ecrans: true).Where(l => l.Etat == "toujours vide").Select(l => l.Route.Replace("GET /ecrans-generes/{greffe}/PROC_", "PROC_", StringComparison.Ordinal).Replace("/lignes", "", StringComparison.Ordinal)).ToList();
    Console.WriteLine($"À PART : {v.Temoins.Reponses.Count(r => r.Vide)} réponse(s) sans aucune donnée, dont la comparaison ne prouve que « reste vide ». Toujours vides : {string.Join(", ", vides)}");
    if (v.Expliquees.Count > 0) Console.WriteLine($"{v.Expliquees.Count} valeur(s) changée(s) et voulue(s), {v.Inscrits.Count} écart(s) inscrit(s) dans temoins.md");
    Exiger(v.NonInscrites.Count == 0, v.NonInscrites.Count == 0 ? $"{v.Comparees} réponses identiques à celles du code de référence, dont {v.Comparees - v.Temoins.Reponses.Count(r => r.Vide)} avec des données"
        : $"{v.NonInscrites.Count} valeur(s) changée(s) sans écart inscrit (route | clé | champ) ; valeurs avant et après : {v.Details}{Environment.NewLine}{Rejeu.Resumer(v.NonInscrites)}");
    Exiger(v.Fautes.Count == 0, v.Fautes.Count == 0 ? $"écarts inscrits : {v.Inscrits.Count}, aucun inutile" : string.Join(Environment.NewLine, v.Fautes));
    return Conclure($"{v.Comparees} réponses comparées");
}
catch (ErreurTemoins e)
{
    Exiger(false, e.Message);
    return Conclure("arrêté");
}

int Conclure(string quoi)
{
    Console.WriteLine();
    Console.WriteLine(echecs == 0 ? $"TemoinsCheck : vert, {quoi}." : $"TemoinsCheck : {echecs} échec(s), {quoi}.");
    return echecs == 0 ? 0 : 1;
}
