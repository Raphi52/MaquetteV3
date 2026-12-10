using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using RigV3.RechercheNationale;

// ============================================================
// BANC DE LA RECHERCHE NATIONALE (plan-d1422f81, lot 1, 10/12/2026). Mode d'emploi : docs/recherche-nationale.md.
//
// Rejoue, contre l'index rig-national du moteur local (charge par recherche-nationale.ps1), des recherches TIREES DES
// TROIS BASES (fiches reelles de RIG_DEV, RIG_RECETTE et RIG_ST_ETIENNE_QUALIF, lues le 10/12/2026), chacune ecrite
// comme un agent la taperait : accent manquant, mots inverses, debut de mot, une faute, SIREN ou numero avec espaces,
// « St » pour « Saint ». La requete est celle de l'outil et de la route du serveur (AnalyseurIndex.Requete).
//
// VERT (0) : pour CHAQUE recherche, la fiche attendue est dans les 3 premiers resultats -- elle, ou une fiche IDENTIQUE
// (meme greffe, meme type, meme libelle) : les bases portent des doublons legitimes (un dirigeant inscrit dans plusieurs
// dossiers, deux etablissements a la meme enseigne). Le banc dit lequel des deux il a trouve. Un etablissement au nom de
// l'entreprise attendue ne compte PAS pour elle : le type fait partie de l'attendu.
// ROUGE (1) : au moins une ne l'est pas, ou la fiche attendue n'est plus dans l'index.
// 3 : moteur injoignable ou index absent -- lancer .\recherche-nationale.ps1.
// Option --markdown : ecrit aussi le tableau des resultats (celui de docs/recherche-nationale.md).
// ============================================================

Console.OutputEncoding = Encoding.UTF8;
var markdown = args.Contains("--markdown");
var url = new Uri(Environment.GetEnvironmentVariable("RIGV3_RECHERCHE_URL") ?? "http://127.0.0.1:9200/");
using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = url, Timeout = TimeSpan.FromSeconds(30) };

// Le jeu : (nature de la souplesse, texte tape, fiche attendue). Les fiches attendues sont des lignes reelles : leur
// libelle d'origine est relu dans l'index et affiche a cote.
Cas[] jeu =
[
    // RIG_DEV (greffe de Grenoble)
    new("accent manquant", "SCI Generations de Fondaumiere", "DEV-ENTREPRISE-183385"),
    new("accent manquant", "union generale des achats de sante", "DEV-ENTREPRISE-193504"),
    new("mots inverses", "Ludovic Troesch", "DEV-ENTREPRISE-192567"),
    // « camisul mich » seul rend d'abord CAMISULI MICHEL (DEV-ENTREPRISE-88656), autre fiche de la meme personne, plus courte :
    // la recherche ajoute le debut du troisieme prenom pour viser « CAMISULI Michel Christophe ».
    new("debut de mot", "camisul mich christ", "DEV-ENTREPRISE-81983"),
    new("SIREN avec espaces", "421 760 612", "DEV-ENTREPRISE-93692"),
    new("St = Saint", "boucherie de st robert", "DEV-ETABLISSEMENT-230020"),
    new("une faute", "compagnie de saint hugin", "DEV-ENTREPRISE-153480"),
    new("accent manquant, mots inverses", "stephane girollet", "DEV-DIRIGEANT-228652"),
    new("numero avec espaces", "2020 OR 01152", "DEV-DOSSIER_JUDICIAIRE-6199"),
    // RIG_RECETTE
    new("accent manquant", "cabinet d'orthodontie du cedre", "RECETTE-ENTREPRISE-520787"),
    new("mots inverses, accent manquant", "therese brylinski", "RECETTE-DIRIGEANT-396904"),
    new("une faute", "rognart myriame", "RECETTE-DIRIGEANT-707475"),
    new("SIREN avec espaces", "922 091 145", "RECETTE-ENTREPRISE-550433"),
    new("St = Saint", "buron de st pierre", "RECETTE-ENTREPRISE-444619"),
    new("debut de mot, accent manquant", "aphe consul", "RECETTE-ENTREPRISE-526890"),
    // L'entreprise « DETTINGER ET FILS » passe devant le dossier judiciaire « La société DETTINGER ET FILS » (libelle plus long).
    new("mots inverses", "fils dettinger", "RECETTE-ENTREPRISE-162567"),
    // RIG_ST_ETIENNE_QUALIF
    new("accent manquant", "servissimmo drome ardeche", "ST_ETIENNE_QUALIF-ENTREPRISE-75329"),
    new("St = Saint", "manufacture de st etienne", "ST_ETIENNE_QUALIF-ENTREPRISE-95278"),
    new("mots inverses", "muriel santoro", "ST_ETIENNE_QUALIF-ENTREPRISE-20023"),
    new("une faute", "pourtoyen georges", "ST_ETIENNE_QUALIF-ENTREPRISE-2975"),
    // « imprim forez » seul rend d'abord « IMPRIMERIE DU FOREZ », ou « forez » est un mot entier : bonne reponse aussi.
    new("debut de mot", "imprim forezi", "ST_ETIENNE_QUALIF-ETABLISSEMENT-47253"),
    new("SIREN avec espaces", "517 528 204", "ST_ETIENNE_QUALIF-ENTREPRISE-65715"),
    new("une faute", "imprimerie foresienne", "ST_ETIENNE_QUALIF-ETABLISSEMENT-47253"),
    new("accent manquant, une faute", "frederique bonifase", "ST_ETIENNE_QUALIF-DIRIGEANT-215211"),
    new("ponctuation ignoree", "S.O.A saint etienne", "ST_ETIENNE_QUALIF-ENTREPRISE-48652"),
];

// Le moteur et l'index.
try
{
    using var rep = await http.GetAsync($"{AnalyseurIndex.Index}/_count");
    if (rep.StatusCode == HttpStatusCode.NotFound) return Absent($"l'index {AnalyseurIndex.Index} n'existe pas");
    rep.EnsureSuccessStatusCode();
}
catch (HttpRequestException e) { return Absent($"le moteur {url} ne repond pas ({e.Message})"); }

// Une recherche a blanc d'abord : la premiere d'un index froid charge ses structures en memoire ; elle n'est pas notee.
await ChercherAsync("echauffement", 3);

var echecs = 0;
var lignes = new List<string>();
var temps = new List<double>();
foreach (var c in jeu)
{
    var attendu = await FicheAsync(c.Attendu);
    var (resultats, ms, took) = await ChercherAsync(c.Texte, 3);
    temps.Add(ms);
    // Le rang (1 a 3) de la fiche attendue, ou d'une fiche identique (meme greffe, type et libelle) ; 0 si aucune.
    var rang = 0;
    var identique = false;
    for (var i = 0; i < resultats.Count && rang == 0 && attendu is not null; i++)
    {
        var r = resultats[i];
        if (r.Id == c.Attendu) rang = i + 1;
        else if (r.Greffe == attendu.Greffe && r.Type == attendu.Type && r.Libelle == attendu.Libelle) { rang = i + 1; identique = true; }
    }
    var premier = resultats.FirstOrDefault();
    var ok = rang is >= 1 and <= 3;
    if (!ok) echecs++;
    var libelleAttendu = attendu is null ? "ABSENT DE L'INDEX" : $"{attendu.Libelle} [{attendu.Greffe}, {attendu.Type}]";
    var obtenu = premier is null ? "(aucun)" : $"{premier.Libelle} [{premier.Greffe}, {premier.Type}, {premier.Correspondance}]";
    var trouve = rang == 0 ? "absent des 3 premiers" : identique ? $"{rang} (fiche identique)" : rang.ToString(CultureInfo.InvariantCulture);
    Console.WriteLine($"{(ok ? "OK   " : "ECHEC")} {c.Nature,-32} « {c.Texte} » -> attendu {libelleAttendu} rang {trouve} ; 1er : {obtenu} ; {ms:N0} ms (moteur {took} ms)");
    lignes.Add($"| {c.Nature} | `{c.Texte}` | {libelleAttendu} | {obtenu} | {trouve} | {ms:N0} ms ({took} ms) |");
}

if (markdown)
{
    Console.WriteLine();
    Console.WriteLine("| Souplesse | Recherche tapee | Premier attendu | Premier obtenu (palier) | Rang de l'attendu | Temps (moteur) |");
    Console.WriteLine("|---|---|---|---|---:|---:|");
    foreach (var l in lignes) Console.WriteLine(l);
}

temps.Sort();
var mediane = temps[temps.Count / 2];
Console.WriteLine();
Console.WriteLine(echecs == 0
    ? $"Recherche nationale : {jeu.Length}/{jeu.Length} recherches avec l'attendu dans les 3 premiers ; temps median {mediane:N0} ms, max {temps[^1]:N0} ms."
    : $"Recherche nationale : {echecs} recherche(s) sur {jeu.Length} SANS l'attendu dans les 3 premiers ; temps median {mediane:N0} ms.");
return echecs == 0 ? 0 : 1;

async Task<(IReadOnlyList<AnalyseurIndex.Resultat> Resultats, double Ms, int Took)> ChercherAsync(string texte, int taille)
{
    var chrono = Stopwatch.StartNew();
    using var rep = await http.PostAsync($"{AnalyseurIndex.Index}/_search",
        new StringContent(AnalyseurIndex.Requete(texte, taille), Encoding.UTF8, "application/json"));
    var corps = await rep.Content.ReadAsStringAsync();
    var ms = chrono.Elapsed.TotalMilliseconds;
    if (!rep.IsSuccessStatusCode) throw new InvalidOperationException($"recherche « {texte} » : HTTP {(int)rep.StatusCode} {corps}");
    using var doc = JsonDocument.Parse(corps);
    return (AnalyseurIndex.Lire(doc.RootElement), ms, doc.RootElement.GetProperty("took").GetInt32());
}

// La fiche attendue telle que l'index la porte (greffe, type, libelle), ou null si elle n'y est pas.
async Task<Fiche?> FicheAsync(string id)
{
    using var rep = await http.GetAsync($"{AnalyseurIndex.Index}/_doc/{Uri.EscapeDataString(id)}");
    if (rep.StatusCode == HttpStatusCode.NotFound) return null;
    rep.EnsureSuccessStatusCode();
    using var doc = JsonDocument.Parse(await rep.Content.ReadAsStringAsync());
    var s = doc.RootElement.GetProperty("_source");
    return new Fiche(s.GetProperty("greffe").GetString()!, s.GetProperty("type").GetString()!, s.GetProperty("libelle").GetString()!);
}

static int Absent(string pourquoi)
{
    Console.WriteLine($"ECHEC recherche nationale : {pourquoi}. Lancer .\\recherche-nationale.ps1 (demarre le moteur et charge l'index).");
    return 3;
}

internal sealed record Cas(string Nature, string Texte, string Attendu);
internal sealed record Fiche(string Greffe, string Type, string Libelle);
