using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3Desktop;
using RigV3Desktop.Pont;

// Banc du NOUVEL ACCUEIL (conv-2630, 16/12/2026) : Pont/NouvelAccueil.cs range en cartes ce que l'accueil releve deja.
//
//  1. Le catalogue : chaque alerte a un nom court, et mene a un ecran qui existe ; deux cartes voisines ne se confondent pas.
//  2. La vue : les familles comptent EXACTEMENT les alertes relevees, un ecran porte les alertes dont il est la destination.
//  3. Le choix de l'accueil : nouveau par defaut, l'ancien par un geste, retenu dans accueil.json et dans les preferences.
//  4. Les widgets (Pont/WidgetsAccueil.cs) : ce que chacun lit, la grille retenue, les droits, et quand la base est relue.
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

// Les alertes que RIG v2 ouvre dans la liste des demandes (DESCRIPTION_ALERTE.DESCALRT_PROCESSUS vide, lu le 23/12/2026 : 243, 282, 217, 33, et 287 pour
// les regularisations d'occultation) y menent ; les deux « en reclamations » a creer sont une part de la 33. La 190 ouvre ACTREJ_CMDWEB.
string[] auxDemandes = ["DAS : Formalités IMR à numériser", "Formalités d'occultation d'adresse", "Régularisations", "Régularisations d'occultation d'adresse",
                        "En réclamations > 15 jours", "Notifications en réclamations > 15 jours", "DAS en réclamations > 15 jours"];
var ailleurs = auxDemandes.Select(titre => types.Single(t => t.Titre == titre)).Where(t => t.Cible != "PROC_DEMANDE").Select(t => $"{t.Titre} -> {t.Cible}").ToArray();
Exiger(ailleurs.Length == 0, $"une alerte que RIG v2 ouvre dans la liste des demandes mene aux demandes ({string.Join(" ; ", ailleurs)})");
Exiger(CibleDe(190) == "PROC_ACTREJ_CMD_WEB", $"les commandes web en attente de numerisation menent aux actes web non transmis ({CibleDe(190)})");
// « Taches en lot » se joue sur la demonstration (Pont/EcranTachesLot.cs, JeuDemo) : aucun dossier du greffe ne s'y trouve.
var surLaDemo = types.Where(t => t.Cible == "PROC_TACHES_LOT").Select(t => t.Titre).ToArray();
Exiger(surLaDemo.Length == 0, $"aucune alerte du greffe n'ouvre un ecran de demonstration ({string.Join(" ; ", surLaDemo)})");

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
    var sousDossier = accueil.Vue(new ContexteAccueil(true, null)).Accueil;
    Exiger(sousDossier is { Nouveau.Widgets: not null, Tuiles.Length: 0 },
        "sous un dossier, la note et ses rappels restent disponibles sans calculer les tuiles de l'ancien accueil");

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

    // Le widget « Alertes » : le repli d'une categorie est celui de la tuile « A traiter », garde pour les deux accueils.
    var categorie = n.Familles[0].Categorie;
    Agir("repli", categorie);
    Exiger(Vue().Nouveau!.Familles.Where(f => f.Repliee).Select(f => f.Categorie).SequenceEqual([categorie]) && Vue().Nouveau!.Familles[0].Attentes.Length == n.Familles[0].Attentes.Length && new SessionAccueil(AccueilEtat.Charger()).Etat.CategoriesRepliees.ContainsValue(true),
        "une categorie d'alertes repliee le reste apres une relecture, et compte toujours ses dossiers");
    Agir("repli", categorie);
    Exiger(Vue().Nouveau!.Familles.All(f => !f.Repliee) && Vue().Nouveau!.Comptes == Vue().Comptes, "un second clic la deplie ; le widget lit les memes comptes que le total");

    var conflits = new AlerteGreffe(SessionAccueil.IdAlerteConflits, "3 fiche(s) modifiee(s) des deux cotes", "", "", EcranConflits.Code, "", CatalogueAlertes.Corrections, 3);
    Exiger(NouvelAccueil.Vue([conflits], [], _ => [], [], null, [], []).Familles.Single().Attentes.Single() is { Nom: "Fiches en conflit", Nombre: 3 },
        "les fiches en conflit, relevees par le serveur, ont aussi un nom court : le nombre n'y est pas ecrit deux fois");

    // ---- Les comptes du greffe (Pont/ComptesAlertes.cs) : en lecture, lus, en partie, en panne
    Exiger(Vue().Comptes is { Connus: true, Note: "exemple" }, "sans serveur, les comptes sont la demonstration, marquee « exemple »");
    var comptesLus = new TaskCompletionSource<LectureEcranMain<AlertesLues>>();
    var duGreffe = new SessionAccueil(AccueilEtat.Charger()) { SourceComptes = () => comptesLus.Task, SourceConflits = () => Task.FromResult<AlerteFichesEnConflit?>(null) };
    var prevenu = 0;
    (ComptesVue Dit, int Total, FamilleVue[] Familles) Montre() { var v = duGreffe.Vue(new ContexteAccueil(false, null)).Accueil; return (v.Comptes, v.Nouveau!.Familles.Sum(f => f.Attentes.Sum(a => a.Nombre)), v.Nouveau!.Familles); }
    void Releve(string mode, string? message, params CompteAlerte[] c) { comptesLus = new(); comptesLus.SetResult(new(mode, message, "3801", mode == "serveur" ? new AlertesLues(c) : null)); duGreffe.ReleverAlertes(); }
    duGreffe.ReleverAlertes();
    Exiger(Montre() is { Dit: { Connus: false, Note.Length: > 0 }, Total: 0, Familles.Length: 0 } && duGreffe.Vue(new ContexteAccueil(false, null)).Accueil is { Chiffres.Arrivees: null, Entete.Phrase.Arrivees: null },
        "tant que le serveur n'a pas repondu : aucun compte, aucun zero, et l'accueil dit qu'il lit");
    // Compter les notifications des comptes seuls, apres la fin de la lecture independante des widgets.
    await duGreffe.Widgets.Releve;
    duGreffe.Change += () => prevenu++;
    comptesLus.SetResult(new("serveur", null, "3801", new AlertesLues([new(213, 21), new(212, 26), new(38, 1), new(270, 0)])));
    await duGreffe.ReleveComptes;
    Exiger(Montre() is { Dit: { Connus: true, Note: null }, Total: 48 } lus && lus.Familles.SelectMany(f => f.Attentes).Select(a => (a.Nom, a.Nombre)).SequenceEqual([("Bilans non numérisés", 26), ("Actes non numérisés", 21), ("Demandes interrompues", 1)]) && prevenu == 1,
        "les comptes du greffe, et eux seuls : le total, la liste par famille ; la page est redessinee");
    Releve("serveur", null, new(213, 21), new(212, 26), new(38, 1), new(270, 0));
    Exiger(prevenu == 1, "des comptes inchanges ne redessinent pas la page");
    Releve("serveur", null, new(213, 21), new(212, null), new(38, 1));
    Exiger(Montre() is { Total: 22, Dit: { Connus: true, Note: "1 liste non comptée" } } partiels && partiels.Dit.Detail!.Contains("Bilans non numérisés", StringComparison.Ordinal), "une alerte que la base n'a pas comptee n'a pas de chiffre, et l'accueil la nomme");
    Releve("erreur", "Le serveur de RIG ne répond pas.");
    Exiger(Montre() is { Total: 22, Dit: { Connus: true, Detail: "Le serveur de RIG ne répond pas." } } anciens && anciens.Dit.Note!.StartsWith("comptés à ", StringComparison.Ordinal), $"le serveur ne repond plus : les derniers comptes restent, avec leur heure ({Montre().Dit.Note})");
    Releve("refuse", "Vous n'avez pas accès aux données du greffe 3801.");
    Exiger(Montre() is { Total: 0, Familles.Length: 0, Dit: { Connus: false, Note: "Dossiers en attente non comptés", Detail.Length: > 0 } }, "un acces retire, ou une panne des la premiere lecture : aucun compte, et le motif");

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

    Exiger(n.Mesures.Length == 6 && n.Mesures[0].Libelle == "Dossiers traités" && Vue().Entete.Phrase.Traites == n.Mesures[0].Valeur, "les six mesures, nommees avec leurs accents, aux memes valeurs que la phrase du jour");
    Exiger(n.Equipe is { Length: > 0 }, "le greffier voit les derniers gestes de l'equipe");
    var autre = JeuDemo.Comptes.First(c => !JournalActions.VisiblePour(c));
    Agir("login", autre.Login);
    Exiger(Vue().Nouveau!.Equipe is null, $"un compte qui ne valide pas ({autre.Login}) ne les voit pas, et ne sait pas qu'ils existent");
    Agir("login", JeuDemo.Comptes[0].Login);

    // ======================================================== 4. LES WIDGETS
    WidgetsVue Widgets() => Vue().Nouveau!.Widgets!;
    async Task<LecturesWidgets> LireWidgets()
    {
        Widgets();
        await accueil.Widgets.Releve;
        return Widgets().Lectures;
    }

    // Un fil dedie joue celui de la fenetre. Meme sans serveur, le calcul des six listes
    // ne doit pas s'executer sur ce fil pendant le dessin.
    var enFond = new WidgetsAccueil();
    var lecturesSurLaFenetre = 0;
    var controles = 0;
    var fenetre = new Thread(() =>
    {
        var ici = Thread.CurrentThread;
        enFond.Montrer(true, _ =>
        {
            controles++;
            if (Thread.CurrentThread == ici) lecturesSurLaFenetre++;
            return true;
        }, JeuDemo.Comptes[0].Signature);
    });
    fenetre.Start();
    fenetre.Join();
    await enFond.Releve;
    Exiger(controles > 0 && lecturesSurLaFenetre == 0 && enFond.Lectures.Taches?.Mode == "demo",
        "les six listes de l'accueil sont preparees hors du fil de la fenetre");
    void Refuse(string geste, object valeur, string quoi)
    {
        var avant = JsonSerializer.Serialize(Etat());
        var refuse = false;
        try { Agir(geste, valeur); } catch (InvalidOperationException) { refuse = true; }
        Exiger(refuse && JsonSerializer.Serialize(Etat()) == avant, quoi);
    }
    static GrilleAccueil Etat() => AccueilEtat.Charger().Grille;
    object Grille(string metier, params (string Id, int X, int Y, int L, int H)[] places) => new { metier, places = places.Select(p => new { id = p.Id, x = p.X, y = p.Y, l = p.L, h = p.H }) };

    var w = Widgets();
    var l = await LireWidgets();
    Exiger(w is { Metier: "responsable", Grille.Length: 0, Note: "", Rappel: "", Cochees.Length: 0 }, "a la premiere ouverture : la grille de depart du greffier, rien de range, rien de note");
    Exiger(new[] { l.Taches, l.Delais, l.Audiences, l.Ordonnances, l.Collegues, l.Arrivees }.All(x => x is { Mode: "demo", Message: null }), "sans serveur, les six widgets lus montrent la demonstration, et la disent");
    Exiger(l.Taches!.Total == JeuDemo.Demandes.Count(d => d.EnCours && d.Utilisateur == JeuDemo.Comptes[0].Signature) && l.Taches.Lignes.All(x => x.Id.Length > 0 && x.Detail.StartsWith("À traiter : ", StringComparison.Ordinal)) && l.Taches.Lignes[0].Repere == "4 j",
        $"les taches : les demandes en cours de l'agent, et de lui seul ({l.Taches.Total})");
    Exiger(l.Delais!.Lignes[0] is { Nom: "TRANSNORD SA", Repere: "+4 j", Gravite: 3, Numero: "004151" } && l.Delais.Lignes.Count(x => x.Gravite == 3) == JeuDemo.DemandesHorsDelai().Length && l.Delais.Total == JeuDemo.Demandes.Count(d => d.EnCours),
        $"les delais : le plus en retard d'abord, autant de retards que l'accueil en compte ({l.Delais.Total} demandes)");
    Exiger(l.Audiences is { Total: 0 } au && au.Lignes.Length == 3 && au.Lignes[0] is { Nom: "Procédure collective", Detail: "9 h, 1re chambre, 14 affaires", Repere: "15 sept.", Heure: null },
        "les audiences : aucune aujourd'hui, la prochaine avec sa date, son heure et ses affaires");
    Exiger(l.Ordonnances!.Total == l.Ordonnances.Lignes.Length && l.Ordonnances.Total > 0 && l.Ordonnances.Lignes.All(x => x.Detail.Length > 0 && !x.Detail.StartsWith("Rôle", StringComparison.Ordinal)), $"les ordonnances a signer, chacune avec son objet ({l.Ordonnances.Total})");
    Exiger(l.Collegues!.Lignes.Length > 0 && l.Collegues.Lignes.All(x => x.Detail != JeuDemo.Comptes[0].Signature && x.Numero is not null), $"les dossiers tenus par un AUTRE agent, jamais les siens ({l.Collegues.Total})");
    Exiger(l.Arrivees!.Total == JeuDemo.Arrivees.Count(a => a.Instant.Date == JeuDemo.Aujourdhui) && l.Arrivees.Heures.Sum() == l.Arrivees.Total && l.Arrivees.Lignes.Sum(x => x.Nombre) == l.Arrivees.Total && l.Arrivees.Total > 0,
        $"les arrivees du jour, par heure et par mode, une fois chacune ({l.Arrivees.Total})");

    // La grille de l'agent : retenue, et suivie d'un poste a l'autre.
    Agir("grille", Grille("tribunal", ("audiences", 0, 0, 6, 4), ("note", 6, 0, 6, 2)));
    Exiger(Widgets() is { Metier: "tribunal", Grille: [{ Id: "audiences", L: 6, H: 4 }, { Id: "note", X: 6 }] } && Etat().Places.Count == 2 && AccueilEtat.Preferences.Contains(nameof(AccueilEtat.Grille)), "la grille rangee est retenue, et suit l'agent d'un poste a l'autre");
    Refuse("grille", Grille("tribunal", ("audiences", 0, 0, 6, 4), ("note", 5, 0, 6, 2)), "deux widgets l'un sur l'autre : refuse, la grille d'avant reste");
    Refuse("grille", Grille("tribunal", ("audiences", 8, 0, 6, 4)), "un widget hors du cadre : refuse");
    Refuse("grille", Grille("tribunal", ("audiences", 0, 0, 1, 4)), "un widget trop etroit : refuse");
    Refuse("grille", Grille("tribunal", ("meteo", 0, 0, 4, 4)), "un widget inconnu : refuse");
    Refuse("grille", Grille("cuisine", ("note", 0, 0, 4, 4)), "un metier inconnu : refuse");
    Agir("grille", Grille("formalites"));
    Exiger(Widgets() is { Metier: "formalites", Grille.Length: 0 }, "repartir d'un metier : plus rien de range, la page reprend sa grille de depart");

    Agir("note", new { texte = "Rappeler Me Lefevre", rappel = "2026-12-17T16:00" });
    Exiger(Widgets() is { Note: "Rappeler Me Lefevre", Rappel: "2026-12-17T16:00" } && Etat() is { Note: "Rappeler Me Lefevre" }, "le pense-bete et son heure sont retenus");
    Refuse("note", new { texte = "x", rappel = "2026-12-17T25:99" }, "une heure qui n'existe pas : refuse");
    Agir("note", new { texte = new string('a', 3000), rappel = "" });
    Exiger(Widgets().Note.Length == GrilleAccueil.NoteAuPlus, "un texte colle trop long est coupe");

    var tache = l.Taches!.Lignes[0].Id;
    Agir("cocher", tache);
    Exiger(Widgets().Cochees.SequenceEqual([tache]) && Etat().CocheesLe(DateTime.Today.AddDays(1)).Length == 0, "une tache cochee le reste aujourd'hui, elle revient demain");
    Agir("cocher", tache);
    Exiger(Widgets().Cochees.Length == 0, "un second clic la decoche");

    // Les droits : un profil sans l'ecran n'a pas le widget.
    var registre = JeuDemo.Comptes.First(c => !PerimetreProfil.Visible("PROC_ORDOSIGN", c.Domaines));
    Agir("login", registre.Login);
    Exiger(await LireWidgets() is { Ordonnances: null, Audiences: null, Delais: not null }, $"un agent du registre ({registre.Login}) n'a ni ordonnances ni audiences");
    Agir("login", JeuDemo.Comptes[0].Login);
    Exiger((await LireWidgets()).Ordonnances is not null, "le greffier les retrouve");
    Exiger(WidgetsAccueil.MetierPropose("Service Judiciaire", registre) == "tribunal" && WidgetsAccueil.MetierPropose("Registre du Commerce et des sociétés", registre) == "formalites"
           && WidgetsAccueil.MetierPropose("Cabinet des Greffiers", registre) == "responsable" && WidgetsAccueil.MetierPropose("Amitel", registre) == "tribunal" && WidgetsAccueil.MetierPropose(null, registre) == "formalites",
        "la grille de depart suit le service de la fiche de l'agent (les services de RIG_DEV)");

    // Branche au serveur : des lignes de la forme de celles que rend la copie de RIG_DEV.
    var jour = DateTime.Today;
    DemandeLue Demande(string nom, string traitement, string dossier, int age) => new("D1", nom, dossier, "", "", traitement, "Libellé " + traitement, "Qualifiée", false, jour.AddDays(-age), null, "");
    var recues = new List<string>();
    LecturesWidgets Brancher(Func<string, object?> repondre)
    {
        recues.Clear();
        var serveur = new ClientServeur(new Uri("http://banc/"), new FauxServeur((route, corps) => { recues.Add(route + " " + corps); return repondre(route); }));
        return WidgetsAccueil.LireAsync(serveur, "3801", _ => true, "ADMIN").GetAwaiter().GetResult();
    }
    var s = Brancher(route => route switch
    {
        _ when route.EndsWith("/taches", StringComparison.Ordinal) => new TachesLues([
            new("D10", "SARL LANA", "2006B01930", "DCA", "Dépôt des comptes annuels", GestesTache.Relancer, jour.AddDays(-20)), new("D11", "CARROSSERIE DU PRE", "2022B3", "MB1", "Modification", GestesTache.Reprendre, jour.AddDays(-3)),
            new("D12", "D2632800089", "2026A00932", "REQUI", "Requisitions", GestesTache.Terminer, jour), new("D13", "OR'TEST", "", "CMD_WEB", "Commande infogreffe", GestesTache.Traiter, jour.AddDays(-1)), new("D14", "GALAUP", "", "IPIR", "Inscription", GestesTache.Traiter, jour.AddDays(-30)),
            new("D15", "BANQUE", "2023RJ0021", "INTCREA", "Créance", GestesTache.Prendre, jour.AddDays(-14)), new("D16", "MMA", "2024G1", "MMA", "Inscription", GestesTache.Prendre, jour.AddDays(-1))], 9),
        _ when route.EndsWith("/demandes", StringComparison.Ordinal) => new DemandesLues([Demande("SCI DU PARC", "B1_C", "2026B1", 2), Demande("D2632800086;D2632800087", "REQUI", "1990B00687", 23), Demande("Commande n° 61002", "CMD_WEB", "", 80), Demande("MARTIN EURL", "MMA", "", 7)], 4, [], [], []),
        _ when route.EndsWith("/audiences", StringComparison.Ordinal) => new AudiencesProgrammeesLues([new(jour, "10:15", "contentieux général", "Audience de mise en état", "", true, false, 1), new(jour.AddDays(1), "14:00", "Audience de référé", "2", "", true, false, 0)], 2, [], [], [], []),
        _ when route.EndsWith("/verrous", StringComparison.Ordinal) => new VerrousLus([new("2026B1", "K2 Innovation", "D3", "MB1", "En cours", "durand", jour), new("2026B2", "La mienne", "D4", "MB1", "En cours", "admin", jour)], 2),
        _ when route.EndsWith("/arrivees", StringComparison.Ordinal) => new ArriveesLues([new("A1", jour.AddHours(9), "PTT", "Poste", "", "", "", false, "", "", "", true, false), new("A2", jour.AddHours(9.5), "PTT", "Poste", "", "", "", false, "", "", "", true, false), new("A3", jour.AddHours(11), "EDI", "Edi", "", "", "", false, "", "", "", true, false)], 3, 0, []),
        _ => new { branchee = true, total = 2, lignes = new object[] {
            new { nom = "Juge Commissaire # GARAGE VIALLE", precisions = $"Rôle 2026OP1 · Ordonnance de caducité · prévue le {jour.AddDays(1):dd/MM/yyyy} · non numérisée", groupe = "OP", etat = "AFaire", faites = Array.Empty<string>(), id = "1", valeurs = Array.Empty<string>(), saisies = new { } },
            new { nom = "ALLIMAND", precisions = $"Rôle 2026OP2 · Injonction · prévue le {jour.AddDays(-1):dd/MM/yyyy}", groupe = "IP", etat = "AFaire", faites = Array.Empty<string>(), id = "2", valeurs = Array.Empty<string>(), saisies = new { } },
            new { nom = "DEJA SIGNEE", precisions = "Rôle 2026OP3 · Injonction", groupe = "IP", etat = "Validee", faites = Array.Empty<string>(), id = "3", valeurs = Array.Empty<string>(), saisies = new { } } } },
    });
    Exiger(new[] { s.Taches, s.Delais, s.Audiences, s.Ordonnances, s.Collegues, s.Arrivees }.All(x => x is { Mode: "serveur", Message: null }), "branches au serveur, les six widgets le disent : plus un seul exemple");
    Exiger(s.Taches!.Lignes.Select(x => (x.Id, x.Nom, x.Detail, x.Repere, x.Gravite, x.Numero, x.Ecran)).SequenceEqual([
            ("D14", "GALAUP", "À traiter : Inscription", "30 j", 3, (string?)null, (string?)null), ("D10", "SARL LANA", "À relancer : Dépôt des comptes annuels", "20 j", 3, "2006B01930", null),
            ("D11", "CARROSSERIE DU PRE", "À reprendre : Modification", "3 j", 2, "2022B3", null), ("D12", "Dossier 2026A00932", "À terminer : Requisitions", "ce jour", 2, "2026A00932", null),
            ("D13", "OR'TEST", "À traiter : Commande infogreffe", "1 j", 1, null, "PROC_COMMANDES_WEB"), ("D15", "BANQUE", "À prendre : Créance", "14 j", 2, "2023RJ0021", null), ("D16", "MMA", "À prendre : Inscription", "1 j", 1, "2024G1", null)]) && s.Taches.Total == 9,
        "les taches : ce qui presse d'abord, chacune avec le geste qu'elle attend ; celles de personne a la fin ; une commande web ouvre son ecran");
    Exiger(s.Delais!.Lignes.Select(x => (x.Nom, x.Repere, x.Gravite, x.Numero)).SequenceEqual([("Dossier 1990B00687", "+16 j", 3, (string?)"1990B00687"), ("MARTIN EURL", "ce soir", 2, null), ("SCI DU PARC", "5 j", 1, "2026B1")]) && s.Delais.Total == 3,
        "les delais : la plus en retard d'abord, sans les commandes web ; une demande sans nom prend celui de son dossier");
    Exiger(s.Audiences is { Total: 1 } && s.Audiences.Lignes[0] is { Nom: "Contentieux général", Detail: "Audience de mise en état, 1 affaire", Repere: "10 h 15", Heure: 10.25 } && s.Audiences.Lignes[1] is { Nom: "Référé", Detail: "14 h, 2 chambre", Repere: "demain", Heure: null },
        "les audiences : celle du jour a son heure sur la journee, celle de demain son jour");
    Exiger(s.Ordonnances!.Lignes.Select(x => (x.Nom, x.Detail, x.Repere, x.Gravite)).SequenceEqual([("ALLIMAND", "Injonction", "hier", 3), ("GARAGE VIALLE", "Ordonnance de caducité, Juge Commissaire", "demain", 1)]),
        "les ordonnances : la societe en tete, la date prevue la plus ancienne d'abord, sans celles deja signees");
    Exiger(s.Collegues!.Lignes.Single() is { Nom: "K2 Innovation", Detail: "durand", Repere: "ce jour" }, "mes propres dossiers ouverts ne sont pas ceux d'un collegue, quelle que soit la casse du compte");
    Exiger(s.Arrivees!.Heures[9] == 2 && s.Arrivees.Heures[11] == 1 && s.Arrivees.Lignes.Select(x => (x.Nom, x.Nombre)).SequenceEqual([("Poste", 2), ("Edi", 1)]), "les arrivees : par heure et par mode");
    Exiger(recues.Count == 6 && recues.Where(x => x.Contains("/arrivees", StringComparison.Ordinal)).All(x => x.Contains(jour.ToString("yyyy-MM-dd"), StringComparison.Ordinal)), "une lecture par widget ; les arrivees ne demandent que le jour");
    var panne = Brancher(route => route.EndsWith("/verrous", StringComparison.Ordinal) ? new VerrousLus([], 0) : null);
    Exiger(new[] { panne.Taches, panne.Delais, panne.Audiences, panne.Ordonnances, panne.Arrivees }.All(x => x is { Mode: "erreur", Message.Length: > 0, Lignes.Length: 0, Total: 0 }) && panne.Collegues is { Mode: "serveur" },
        "un serveur en panne : chaque widget dit le motif, sans jamais montrer un exemple a la place ; les autres restent");

    // Quand la base est relue : au premier dessin, au retour sur l'accueil, jamais sous un ecran ouvert.
    var lectures = 0;
    var reponse = new TaskCompletionSource<LecturesWidgets>();
    var dessins = 0;
    var lecteur = new WidgetsAccueil { Source = (_, _) => { lectures++; return reponse.Task; } };
    var branche = new SessionAccueil(AccueilEtat.Charger(), lecteur);
    branche.Change += () => dessins++;
    WidgetsVue Dessiner(bool recouvert) => branche.Vue(new ContexteAccueil(recouvert, null)).Accueil.Nouveau!.Widgets!;
    Dessiner(recouvert: true);
    Exiger(lectures == 0, "sous un ecran ouvert, l'accueil ne lit rien");
    Exiger(Dessiner(recouvert: false).Lectures.Delais is { Mode: "lecture" } && lectures == 1, "au premier dessin il lit, et dit qu'il lit");
    Dessiner(recouvert: false);
    Exiger(lectures == 1 && dessins == 0, "redessine pendant la lecture, il n'en lance pas une autre");
    reponse.SetResult(l);
    await lecteur.Releve;
    Exiger(dessins == 1 && Dessiner(recouvert: false).Lectures.Delais!.Total == l.Delais.Total && lectures == 1, "la lecture arrivee, l'accueil se redessine une fois");

    var ancienne = new TaskCompletionSource<LecturesWidgets>();
    var changement = new WidgetsAccueil { Source = (_, agent) => agent == "ancien" ? ancienne.Task : Task.FromResult(s) };
    changement.Montrer(true, _ => true, "ancien");
    var enAttente = changement.Releve;
    changement.Oublier();
    changement.Montrer(true, _ => true, "nouveau");
    Exiger(!ReferenceEquals(enAttente, changement.Releve), "la nouvelle lecture demarre sans attendre l'ancien agent");
    ancienne.SetResult(l);
    await enAttente;
    await changement.Releve;
    Exiger(ReferenceEquals(changement.Lectures, s), "une lecture terminee en retard ne remplace jamais les listes du nouvel agent");
    changement.Oublier();
    Exiger(changement.Lectures.Taches is { Mode: "lecture", Lignes.Length: 0 }, "changer d'agent efface les anciennes listes des le premier dessin");

    // --- L'ancien accueil, garde a un clic
    Agir("ancienAccueil");
    Exiger(Vue().Nouveau is null && Vue().Tuiles.Length > 0 && Vue().Menu.Moments.Length > 0, "« Ancien accueil » rend le menu de gauche et les tuiles");
    Exiger(AccueilEtat.Charger().AncienAccueil && AccueilEtat.Preferences.Contains(nameof(AccueilEtat.AncienAccueil)), "le choix est retenu, et suit l'agent d'un poste a l'autre");
    var rouvert = new SessionAccueil(AccueilEtat.Charger());
    rouvert.Initialiser();
    Exiger(rouvert.Vue(new ContexteAccueil(false, null)).Accueil.Nouveau is null, "a la reouverture, l'agent retrouve l'ancien accueil");
    Agir("ancienAccueil");
    Exiger(Vue().Nouveau is not null && !AccueilEtat.Charger().AncienAccueil, "le meme geste ramene le nouveau");

    // --- Les panneaux, choisis a cote du theme (conv-2845)
    Exiger(Vue().Nouveau!.Panneaux == "clair", "par defaut, les panneaux sont clairs, comme le theme");
    Agir("panneaux", "verre");
    Exiger(Vue().Nouveau!.Panneaux == "verre" && AccueilEtat.Charger().Panneaux == "verre"
           && AccueilEtat.Preferences.Contains(nameof(AccueilEtat.Panneaux)), "« Verre » est montre, retenu, et suit l'agent d'un poste a l'autre");
    Agir("panneaux", "plomb");
    Exiger(AccueilEtat.Charger().Panneaux == "clair", "un code inconnu revient aux panneaux par defaut");

    // --- Le fond uni, a la place de l'image du theme (conv-3321)
    Exiger(Vue().Nouveau!.FondUni == "", "par defaut, l'accueil a l'image de son theme");
    Agir("fondUni", "#1D4E89");
    Exiger(Vue().Nouveau!.FondUni == "#1d4e89" && AccueilEtat.Charger().FondUni == "#1d4e89"
           && AccueilEtat.Preferences.Contains(nameof(AccueilEtat.FondUni)), "la couleur choisie est montree, retenue, et suit l'agent d'un poste a l'autre");
    Agir("fondUni", "url(x)");
    Exiger(AccueilEtat.Charger().FondUni == "", "une couleur illisible rend l'image du theme");
    Agir("fondUni", "#1d4e89");
    Agir("theme", AccueilEtat.Charger().Theme);
    Exiger(AccueilEtat.Charger().FondUni == "", "choisir un theme, le meme compris, rend son image");

    // --- Le jeu d'icones, choisi dans la popup des themes (conv-3066)
    Exiger(Vue().Nouveau!.Icones == "or", "par defaut, l'accueil a ses objets d'or");
    Agir("icones", "encre");
    Exiger(Vue().Nouveau!.Icones == "encre" && AccueilEtat.Charger().Icones == "encre"
           && AccueilEtat.Preferences.Contains(nameof(AccueilEtat.Icones)), "« Encre et or » est montre, retenu, et suit l'agent d'un poste a l'autre");
    Agir("icones", "plomb");
    Exiger(AccueilEtat.Charger().Icones == "or", "un jeu inconnu revient aux objets d'or");

    // --- La taille des textes, a la jauge des reglages (conv-3058)
    Exiger(Vue().Nouveau!.TailleTextes == 100, "par defaut, les textes ont leur taille normale");
    Agir("tailleTextes", 80);
    Exiger(Vue().Nouveau!.TailleTextes == 80 && AccueilEtat.Charger().TailleTextes == 80
           && AccueilEtat.Preferences.Contains(nameof(AccueilEtat.TailleTextes)), "80 % est montre, retenu, et suit l'agent d'un poste a l'autre");
    Agir("tailleTextes", 5);
    Exiger(AccueilEtat.Charger().TailleTextes == 50, "une taille hors de la jauge s'arrete a son bout");
    Agir("tailleTextes", 100);

    // --- Au-dela de 120 %, la page entiere s'agrandit, dans la place de la fenetre (conv-3365)
    Exiger(PageWeb.Agrandissement(50, 1920, 1080) == 1 && PageWeb.Agrandissement(120, 1920, 1080) == 1, "jusqu'a 120 %, la page garde son echelle");
    Exiger(Math.Abs(PageWeb.Agrandissement(200, 1920, 1080) * 1.2 - 2) < 1e-9, "200 % sur un ecran courant : deux fois plus grand");
    Exiger(PageWeb.Agrandissement(200, 1366, 768) == 768 / 600.0 && PageWeb.Agrandissement(200, 800, 500) == 1, "une fenetre plus petite borne l'agrandissement, sans jamais rapetisser");

    // --- La taille des icones, a sa propre jauge (conv-3288)
    Exiger(Vue().Nouveau!.TailleIcones == 100, "par defaut, les icones ont leur taille normale");
    Agir("tailleIcones", 200);
    Exiger(Vue().Nouveau is { TailleIcones: 200, TailleTextes: 100 } && AccueilEtat.Charger().TailleIcones == 200
           && AccueilEtat.Preferences.Contains(nameof(AccueilEtat.TailleIcones)), "200 % est montre, retenu, suit l'agent d'un poste a l'autre, et laisse les textes a leur taille");
    Agir("tailleIcones", 500);
    Exiger(AccueilEtat.Charger().TailleIcones == 200, "une taille d'icones hors de la jauge s'arrete a son bout");
    Agir("tailleIcones", 100);

    if (args is ["--vue", var fichier])
    {
        Agir("favori", "PROC_COMMANDES_WEB");
        Agir("panneauTuiles");   // la page ne montre le panneau que sur demande (planche-fonds --reglages)
        // La grille de depart du tribunal, les favoris a la place des collegues : elle ne les montre pas, et gestes-vues.json regarde leurs icones.
        Agir("grille", Grille("tribunal", ("audiences", 0, 0, 4, 4), ("ordonnances", 4, 0, 4, 4), ("delais", 8, 0, 4, 2), ("taches", 8, 2, 4, 2),
            ("favoris", 0, 4, 4, 2), ("arrivees", 4, 4, 2, 2), ("actualites", 6, 4, 2, 2), ("note", 8, 4, 4, 2)));
        Agir("note", new { texte = "Rappeler Me Lefèvre, dossier SCI DU PARC", rappel = "" });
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

/// <summary>Le serveur vu du client : une reponse par route, null = 500.</summary>
internal sealed class FauxServeur(Func<string, string, object?> repondre) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage demande, CancellationToken ct)
    {
        var corps = demande.Content is null ? "" : await demande.Content.ReadAsStringAsync(ct);
        var reponse = repondre(demande.RequestUri!.AbsolutePath, corps);
        return reponse is null ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(reponse, new JsonSerializerOptions(JsonSerializerDefaults.Web)), Encoding.UTF8, "application/json") };
    }
}
