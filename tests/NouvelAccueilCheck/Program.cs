using System.IO;
using System.Text.Json;
using RigV3Desktop;
using RigV3Desktop.Pont;

// Banc du NOUVEL ACCUEIL (conv-2630, 16/12/2026) : Pont/NouvelAccueil.cs range en cartes ce que l'accueil releve deja.
//
//  1. Le catalogue : chaque alerte a un nom court, et mene a un ecran qui existe ; deux cartes voisines ne se confondent pas.
//  2. La vue : les familles comptent EXACTEMENT les alertes relevees, un ecran porte les alertes dont il est la destination.
//  3. Le choix de l'accueil : nouveau par defaut, l'ancien par un geste, retenu dans accueil.json et dans les preferences.
//
//  NouvelAccueilCheck.exe --vue <fichier> : ecrit aussi la vue de l'application en JSON (ce que la page recoit), pour
//  regarder l'accueil dans un navigateur, sans la fenetre.

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK    " : "ECHEC ") + ": " + quoi);
    if (!ok) echecs.Add(quoi);
}

// ============================================================ 1. LE CATALOGUE

var types = CatalogueAlertes.Types;
var sansNom = types.Where(t => t.Code is not null && NouvelAccueil.NomCourt(t) is null).Select(t => t.Code).ToArray();
Exiger(sansNom.Length == 0, $"chaque alerte du catalogue a un nom court ({string.Join(", ", sansNom)})");
var trop = types.Select(NouvelAccueil.NomCourt).Where(n => n is { Length: > 24 }).ToArray();
Exiger(trop.Length == 0, $"un nom court tient sur une ligne de carte, 24 caracteres au plus ({string.Join(", ", trop)})");
var doublons = types.Where(t => t.Code is not null).GroupBy(t => (t.Categorie, NouvelAccueil.NomCourt(t))).Where(g => g.Count() > 1).Select(g => g.Key.Item2).ToArray();
Exiger(doublons.Length == 0, $"deux alertes d'une meme famille n'ont pas le meme nom court ({string.Join(", ", doublons)})");

// Les alertes menaient a l'ecran le plus proche quand le leur n'existait pas encore ; il existe, elles y vont.
string CibleDe(int code) => types.Single(t => t.Code == code).Cible;
Exiger(CibleDe(236) == "PROC_DAS" && CibleDe(37) == "PROC_VNOTIF" && CibleDe(59) == "PROC_DCA_RELANCE" && CibleDe(212) == "PROC_REJETS_BILANS"
       && CibleDe(185) == "PROC_ACTREJ" && CibleDe(210) == "PROC_DBEN_ALERT" && CibleDe(CatalogueAlertes.CodeReprisesAValider) == "PROC_REPRIPM",
    "une alerte mene a SON ecran : actes deposes, notifications, relances DCA, bilans en rejet, actes rejetes, divergences, reprises");

Exiger(NouvelAccueil.DetailCourt("004155 - Depot d actes - TRANSNORD SA - signalé il y a 14 j") == "TRANSNORD SA, signalé il y a 14 j"
       && NouvelAccueil.DetailCourt("la plus ancienne : J+11 - Depot de bilan - TRANSNORD SA") == "la plus ancienne : J+11, TRANSNORD SA"
       && NouvelAccueil.DetailCourt("le plus ancien signalé il y a 2 j - traitement en lot") == "le plus ancien signalé il y a 2 j"
       && NouvelAccueil.DetailCourt("page 3 illisible") == "page 3 illisible" && NouvelAccueil.DetailCourt("004176 - M. DURAND") == "004176 - M. DURAND",
    "le detail d'une tache garde la societe et l'attente, et rien d'autre");

// ============================================================ 2 et 3. LA SESSION, dans un bac a sable : JAMAIS l'etat reel de l'utilisateur

var etatAvant = Environment.GetEnvironmentVariable("RIGV3_ETAT");
var etatBanc = Path.Combine(Path.GetTempPath(), "rigv3-nouvelaccueil-" + Guid.NewGuid().ToString("N") + ".json");
Environment.SetEnvironmentVariable("RIGV3_ETAT", etatBanc);
try
{
    var plan = new SessionPlanTravail(null, null);
    plan.Initialiser();
    var accueil = new SessionAccueil(AccueilEtat.Charger());
    accueil.Initialiser();
    VuePlanAccueil Vue() => accueil.Vue(new ContexteAccueil(false, null)).Accueil;
    DemandeAccueil? Agir(string geste, object? valeur = null) => accueil.Agir(geste, JsonSerializer.SerializeToElement(valeur));

    Exiger(Vue().Nouveau is not null && plan.Vue().Accueil?.Nouveau is not null, "le nouvel accueil est celui qu'on voit a la premiere ouverture");
    var n = Vue().Nouveau!;

    var releve = accueil.Alertes.Where(a => a.Nombre > 0).ToArray();
    Exiger(n.Familles.Sum(f => f.Attentes.Sum(a => a.Nombre)) == releve.Sum(a => a.Nombre) && n.Familles.Sum(f => f.Attentes.Length) == releve.Length,
        $"les familles comptent toutes les alertes relevees, une fois chacune ({releve.Sum(a => a.Nombre)} dossiers, {releve.Length} types)");
    Exiger(n.Familles.SequenceEqual(n.Familles.OrderByDescending(f => f.Attentes.Sum(a => a.Nombre))) && n.Familles.All(f => f.Attentes.Length > 0),
        "la famille la plus chargee est en tete ; une famille vide n'a pas de carte");
    Exiger(n.Familles.All(f => f.Attentes.SequenceEqual(f.Attentes.OrderByDescending(a => a.Gravite).ThenByDescending(a => a.Nombre))) && n.Familles.SelectMany(f => f.Attentes).All(a => a.Gravite is >= 1 and <= 3),
        "dans une famille, ce qui se relance vient d'abord, puis ce qui se reprend, puis le reste");
    Exiger(n.Familles.SelectMany(f => f.Attentes).First(a => a.Id == "alerte-33").Gravite == 3 && n.Familles.SelectMany(f => f.Attentes).First(a => a.Id == "alerte-63").Gravite == 2,
        "un delai depasse se relance, un rejet se reprend");
    Exiger(n.Familles.All(f => f.Code != "corrections" || f.Attentes.All(a => a.Nom != "Reprises à valider")), "les reprises n'ont de carte que leur compte reel : sans serveur, aucune");

    var conflits = new AlerteGreffe(SessionAccueil.IdAlerteConflits, "3 fiche(s) modifiee(s) des deux cotes", "", "", EcranConflits.Code, "", CatalogueAlertes.Corrections, 3);
    Exiger(NouvelAccueil.Vue([conflits], [], [], _ => [], [], null, [], []).Familles.Single().Attentes.Single() is { Nom: "Fiches en conflit", Nombre: 3 },
        "les fiches en conflit, relevees par le serveur, ont aussi un nom court : le nombre n'y est pas ecrit deux fois");

    var ecrans = n.Operations.SelectMany(o => o.Ecrans).ToArray();
    Exiger(n.Operations.Length == MenuAccueil.Moments.Length && ecrans.Length == MenuAccueil.Moments.Sum(m => m.Ecrans.Length), $"toutes les operations du menu et leurs ecrans ({n.Operations.Length}, {ecrans.Length})");
    Exiger(ecrans.All(e => e.Attentes.Sum(a => a.Nombre) == releve.Where(a => a.Cible == e.Code).Sum(a => a.Nombre)) && ecrans.Single(e => e.Code == "PROC_DCA_RELANCE").Attentes.Single().Nom == "Régularisations",
        "un ecran porte les alertes dont il est la destination");
    Exiger(Agir("alerte", "alerte-59") is { Quoi: DemandeAccueil.OuvrirAlerte, Alerte.Cible: "PROC_DCA_RELANCE" }, "le clic sur un type en attente ouvre l'ecran qui le compte");

    // Chaque type en attente, clique pour de vrai : son ecran s'ouvre, et ce n'est jamais un ecran « a venir ».
    string[] faitsMain = [.. CatalogueEcrans.Familles.SelectMany(f => f.Ecrans).Select(e => e.Code)];
    var rates = n.Familles.SelectMany(f => f.Attentes).Where(t =>
    {
        plan.SurGesteAccueil(new GesteIle("alerte", JsonSerializer.SerializeToElement(t.Id)));
        var cible = accueil.Alertes.Single(x => x.Id == t.Id).Cible;
        var ouvert = plan.Vue().Proc;
        return ouvert?.Code != cible || (ouvert.Ecran.Descripteur is null && !faitsMain.Contains(cible));
    }).Select(t => t.Id).ToArray();
    Exiger(rates.Length == 0, $"chaque type en attente ouvre son ecran, aucun n'est a venir ({string.Join(", ", rates)})");

    Exiger(n.Favoris.Length == 0, "sans favori, pas de carte");
    Agir("favori", "PROC_DCA");
    Exiger(Vue().Nouveau!.Favoris.Single() is { Code: "PROC_DCA", Favori: true } && Vue().Nouveau!.Operations.SelectMany(o => o.Ecrans).Single(e => e.Code == "PROC_DCA").Favori, "un ecran etoile est dans les favoris, et garde son etoile dans son operation");
    Agir("favori", "PROC_DCA");

    Exiger(n.Taches.Select(t => t.Id).SequenceEqual(accueil.Taches.OrderByDescending(a => a.Gravite).ThenBy(a => a.Titre, StringComparer.OrdinalIgnoreCase).Select(a => a.Id)), $"les taches du jour, la plus grave en tete ({n.Taches.Length})");
    Exiger(n.Mesures.Length == 6 && n.Mesures[0].Libelle == "Dossiers traités" && Vue().Entete.Phrase.Traites == n.Mesures[0].Valeur, "les six mesures, nommees avec leurs accents, aux memes valeurs que la phrase du jour");
    Exiger(n.Equipe is { Length: > 0 }, "le greffier voit les derniers gestes de l'equipe");
    var autre = JeuDemo.Comptes.First(c => !JournalActions.VisiblePour(c));
    Agir("login", autre.Login);
    Exiger(Vue().Nouveau!.Equipe is null, $"un compte qui ne valide pas ({autre.Login}) ne les voit pas, et ne sait pas qu'ils existent");
    Agir("login", JeuDemo.Comptes[0].Login);

    // --- L'ancien accueil, garde a un clic
    Agir("ancienAccueil");
    Exiger(Vue().Nouveau is null && Vue().Tuiles.Length > 0 && Vue().Menu.Moments.Length > 0, "« Ancien accueil » rend le menu de gauche et les tuiles");
    Exiger(AccueilEtat.Charger().AncienAccueil && AccueilEtat.Preferences.Contains(nameof(AccueilEtat.AncienAccueil)), "le choix est retenu, et suit l'agent d'un poste a l'autre");
    var rouvert = new SessionAccueil(AccueilEtat.Charger());
    rouvert.Initialiser();
    Exiger(rouvert.Vue(new ContexteAccueil(false, null)).Accueil.Nouveau is null, "a la reouverture, l'agent retrouve l'ancien accueil");
    Agir("ancienAccueil");
    Exiger(Vue().Nouveau is not null && !AccueilEtat.Charger().AncienAccueil, "le meme geste ramene le nouveau");

    if (args is ["--vue", var fichier])
    {
        Agir("favori", "PROC_COMMANDES_WEB");
        Agir("panneauTuiles");
        var vue = plan.Vue();
        File.WriteAllText(fichier, JsonSerializer.Serialize(vue with { Accueil = Vue() }, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Console.WriteLine("vue ecrite : " + fichier);
    }
}
finally
{
    Environment.SetEnvironmentVariable("RIGV3_ETAT", etatAvant);
    if (File.Exists(etatBanc)) File.Delete(etatBanc);
}

Console.WriteLine(echecs.Count == 0 ? "\nTOUT EST VERT" : $"\n{echecs.Count} ECHEC(S)");
return echecs.Count == 0 ? 0 : 1;
