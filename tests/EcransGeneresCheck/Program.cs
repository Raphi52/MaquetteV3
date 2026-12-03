using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using RigV3Desktop;
using RigV3Desktop.Pont;
using RigV3Desktop.Pont.EcransGeneres;

// Banc des ECRANS GENERIQUES (lot 1 du plan « les 125 ecrans manquants du menu, au style
// Commandes web »). Ce que la compilation ne dit pas, et que ce banc verifie :
//   1. chaque descripteur est FONDE et sain : son code est une entree du menu, son titre le
//      libelle de cette entree, il porte les trois etats qui recoivent les gestes, 6 a 15 lignes
//      anonymes coherentes avec leurs marches, et aucun code interne (PROC_) n'est affiche ;
//   2. il est ATTEIGNABLE : l'aiguillage le monte (branche par defaut), aucun cas de l'aiguillage
//      ne le doublonne, sa teinte et ses icones ont leur classe dans rig-accueil.css, et il sort
//      en JSON aux noms que web/src lit ;
//   3. le verbe OUVRIR a ses onze ecrans (PROC_CJUDINFOG retire du menu, voir la section 3) ;
//   4. STRICT : aucune entree du menu n'est sans ecran NI descripteur, hors les exceptions
//      nommees en section 3 (chacune porte sa raison ; une exception perimee est rouge) ;
//   5. STRICT : un descripteur VIDE est rouge (ni colonne, ni ligne de demonstration, ni action) ;
//   6. le MENU DES OPERATIONS (02/12/2026, conv-2292) : le catalogue par gestes et ses ECRANS REUNIS (24 et
//      25/11/2026) sont retires ; chaque ecran d'une operation est celui d'une seule procedure, les ecrans
//      qu'aucune operation ne range s'ouvrent par la recherche (MenuAccueil.HorsOperations) ;
//   7. l'ECRAN D'UNE OPERATION (« DCA ») : chaque procedure y garde SON ecran, un onglet chacune ; ouverte par
//      son code (la recherche), elle mene a l'operation, sur SON onglet ;
//   8. LES FORMES (25/11/2026, plan « RIG v3 100 % fonctionnel », lot 1) : tout descripteur a une forme ; seules Saisie
//      et Operation ont des etapes ; une Fiche a des champs editables ; un Referentiel a des colonnes ; un Etat, des
//      parametres et des colonnes ;
//   9. LES CHAMPS EN ROUGE (03/12/2026, lot 1 du plan-0b5d53ce) : un champ exige se saisit ; tout champ qu'un ecrivain refuse
//      vide dans ses jeux est exige dans le descripteur (l'ecran le met en rouge AVANT l'envoi) ; les formes Saisie, Fiche et
//      File montrent les erreurs sur leurs champs et leurs lignes.

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}
void Note(string quoi) => Console.WriteLine("NOTE : " + quoi);

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
string Lire(string relatif) => File.ReadAllText(Path.Combine(racine, relatif));
var aiguillage = Lire("web/src/plan/Aiguillage.tsx");
var ecranGenere = Lire("web/src/ecrans/EcranGenere.tsx");
// Les formes (25/11/2026) : EcranGenere.tsx aiguille, formes/commun.tsx porte les etats et le refus des gestes.
var formesCommun = Lire("web/src/ecrans/formes/commun.tsx");
var planTravailVue = Lire("Pont/PlanTravailVue.cs");
var css = Lire("wwwroot/rig-accueil.css");
// Les teintes 2, 3, 6, 7 vivent dans rig-ecrans-generes.css (la reference ne se modifie pas) ;
// elles ne comptent que si index.html lie ce fichier.
var cssGenere = Lire("wwwroot/rig-ecrans-generes.css");
var cssGenereLie = Regex.IsMatch(Lire("wwwroot/index.html"), @"href=""rig-ecrans-generes\.css""");

// ============================================================ 1. LE MENU ET L'AIGUILLAGE

var entrees = MenuAccueil.Moments.SelectMany(m => m.Sous).SelectMany(s => s.Entrees).ToList();
var codesMenu = entrees.Select(e => e.Code).Distinct().ToList();
// Le menu n'a plus que les OPERATIONS du terrain (02/12/2026, conv-2292) : le catalogue par gestes et ses ecrans reunis sont
// retires. Les ecrans qu'aucune operation ne range s'ouvrent par la recherche (MenuAccueil.HorsOperations).
var operations = MenuAccueil.Moments.ToList();
var horsOperations = MenuAccueil.HorsOperations.Select(e => e.Code).ToList();
var codesAtteignables = codesMenu.Concat(horsOperations).Distinct().ToList();
var libelleDuCode = MenuAccueil.Toutes.GroupBy(e => e.Code).ToDictionary(g => g.Key, g => g.First().Libelle);
var casAiguillage = Regex.Matches(aiguillage, @"case '([A-Z_0-9]+)':").Select(m => m.Groups[1].Value).ToHashSet();
Exiger(codesAtteignables.Count >= 150,
    $"les operations et la recherche exposent les procedures ({codesAtteignables.Count} codes : {codesMenu.Count} dans {operations.Count} operations, {horsOperations.Count} hors operation)");
Exiger(operations.Count >= 8 && operations.All(m => m.Sous is [{ Titre: "" }]) && entrees.All(e => e.Membres.Length == 0),
    $"{operations.Count} operations du terrain au menu, une liste chacune, {codesMenu.Count} ecrans d'une seule procedure");
var codesReunis = MenuAccueil.Toutes.Select(e => e.Code).Where(c => c.StartsWith("SYNTHESE_", StringComparison.Ordinal) || c == "PROC_CREANCE").ToList();
Exiger(codesReunis.Count == 0,
    "aucun ecran reuni par geste ne reste (SYNTHESE_*, l'ecran des creances PROC_CREANCE) : retires avec le catalogue"
    + (codesReunis.Count == 0 ? "" : $" ({string.Join(", ", codesReunis)})"));

// L'aiguillage monte le descripteur par sa branche par defaut, et seulement la.
Exiger(aiguillage.Contains("import { EcranGenere } from '../ecrans/EcranGenere'")
       && aiguillage.Contains("if (ecran.descripteur) return <EcranGenere key={proc.code} descripteur={ecran.descripteur} />"),
    "l'aiguillage monte EcranGenere avec le descripteur porte par la procedure");
// Les trois etats qui portent les gestes ont le meme nom cote ecran et cote descripteur.
foreach (var etat in new[] { "AFaire", "EnCours", "Validee" })
    Exiger(formesCommun.Contains($"'{etat}'"), $"les formes (formes/commun.tsx) connaissent l'etat « {etat} » que portent les descripteurs");
// La vue de procedure porte le descripteur.
Exiger(planTravailVue.Contains("CatalogueGenere.Descripteur(p.Code)"),
    "la vue de procedure (Pont/PlanTravailVue.cs) porte le descripteur de la procedure ouverte");

// ============================================================ 2. LES DESCRIPTEURS

var descripteurs = CatalogueGenere.Tous.OrderBy(d => d.Code, StringComparer.Ordinal).ToList();
var parCode = descripteurs.ToDictionary(d => d.Code);
Note($"{descripteurs.Count} descripteur(s) decouvert(s) par reflexion : {string.Join(", ", descripteurs.Select(d => d.Code))}");

// L'ECRAN D'UNE OPERATION (02/12/2026) : un onglet « DCA » qui reunit EN ONGLETS les ecrans de l'operation, dans
// l'ordre du menu. Une procedure qu'elle range y mene (relances DCA, Mentions en marge).
var vues = MenuAccueil.VuesDesOperations;
var defautsVues = operations.Where(m => vues.FirstOrDefault(v => v.Code == m.Ecran) is not { } v
        || v.Libelle != m.Titre || !v.Membres.Select(x => x.Code).SequenceEqual(m.Sous.SelectMany(s => s.Entrees).Select(e => e.Code)))
    .Select(m => m.Titre).ToList();
Exiger(vues.Length == operations.Count && defautsVues.Count == 0
       && vues.All(v => v.Code.StartsWith("OPERATION_", StringComparison.Ordinal)) && vues.Select(v => v.Code).Distinct().Count() == vues.Length,
    $"chaque operation a SON ecran en onglets, a son nom, ses ecrans dans l'ordre du menu ({string.Join(", ", vues.Select(v => $"{v.Libelle} : {v.Membres.Length}"))})"
    + (defautsVues.Count == 0 ? "" : $" ; en defaut : {string.Join(", ", defautsVues)}"));
// Un ecran dans deux operations ouvrirait toujours la premiere ; un code d'operation ne se confond avec aucun ecran.
var dansDeux = vues.SelectMany(v => v.Membres).GroupBy(m => m.Code).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
Exiger(dansDeux.Count == 0 && !vues.Any(v => codesAtteignables.Contains(v.Code) || CatalogueGenere.Descripteur(v.Code) is not null),
    "un ecran est dans une seule operation, le code d'une operation n'est celui d'aucun ecran"
    + (dansDeux.Count == 0 ? "" : $" (deux operations : {string.Join(", ", dansDeux)})"));
Exiger(MenuAccueil.SyntheseDe("PROC_MMA")?.Code == "OPERATION_FORMALITES" && MenuAccueil.VerbeDe("PROC_MMA")?.Titre == "Formalités"
       && MenuAccueil.SyntheseDe("PROC_DCA_RELANCE")?.Code == "OPERATION_DCA" && MenuAccueil.VerbeDe("PROC_DCA_RELANCE")?.Titre == "DCA"
       && MenuAccueil.VerbeDe("OPERATION_DCA")?.Titre == "DCA" && CatalogueEcrans.Nom("OPERATION_DCA") == "DCA",
    $"une procedure rangee par une operation mene a l'ecran de l'operation (Mentions en marge : {MenuAccueil.SyntheseDe("PROC_MMA")?.Code}, relances DCA : {MenuAccueil.SyntheseDe("PROC_DCA_RELANCE")?.Code}) ; cet ecran porte la pastille et le nom de l'operation");
// Le metier : l'ecran d'une operation est visible s'il garde au moins un onglet pour l'agent.
string[] endettement = [DomaineGed.Endettement];
Exiger(MenuAccueil.Visible("OPERATION_DCA", endettement) && !MenuAccueil.Visible("OPERATION_AUDIENCES", endettement)
       && MenuAccueil.Visible("OPERATION_AUDIENCES", [DomaineGed.Judiciaire]) && MenuAccueil.Visible("PROC_FACTURE", endettement),
    "l'endettement voit l'operation DCA (ses relances et injonctions), pas Audiences ; un ecran transverse reste visible de tous");

foreach (var d in descripteurs)
{
    var defauts = new List<string>();
    if (!libelleDuCode.TryGetValue(d.Code, out var libelle)) defauts.Add("son code n'est pas une entree du menu");
    else if (d.Titre != libelle) defauts.Add($"son titre « {d.Titre} » n'est pas le libelle du menu « {libelle} »");
    if (casAiguillage.Contains(d.Code)) defauts.Add("un cas de l'aiguillage le doublonne : le descripteur serait mort");

    var etats = d.Etats.Select(e => e.Code).ToHashSet();
    foreach (var etat in new[] { "AFaire", "EnCours", "Validee" })
        if (!etats.Contains(etat)) defauts.Add($"l'etat « {etat} » manque (il porte les gestes)");
    foreach (var etat in d.Etats)
        if (!Regex.IsMatch(css, $@"\.rig-tcw__icone--{Regex.Escape(etat.Icone)}\b"))
            defauts.Add($"l'icone « {etat.Icone} » de « {etat.Libelle} » n'a pas de classe dans rig-accueil.css");
    var classeRang = $@"\.rig-tcw__rang-{d.Rang}\s*\{{";
    if (!Regex.IsMatch(css, classeRang) && !(cssGenereLie && Regex.IsMatch(cssGenere, classeRang)))
        defauts.Add($"la teinte {d.Rang} n'a pas de classe rig-tcw__rang-{d.Rang} dans rig-accueil.css ni dans rig-ecrans-generes.css (lie par index.html)");

    // Un descripteur VIDE ne se rend pas : il lui faut des colonnes (les criteres affiches en tete
    // de grille, cf. Surveiller.cs), des lignes de demonstration et des actions (etapes + bouton final).
    if (d.Criteres.Length == 0 || d.Criteres.Any(c => string.IsNullOrWhiteSpace(c)))
        defauts.Add("aucune colonne : la grille n'affiche aucun critere");
    // fix-ok: cause mesuree (25/11/2026, capture de Raphael sur « Corriger une affaire ») -- cette regle exigeait des
    // marches de TOUT descripteur (« aucune action : pas d'etape a franchir ») : le banc imposait l'escalier partout.
    // Un descripteur a maintenant des parties (etapes d'une Saisie, sections des autres formes) ; la forme, section 8.
    if (d.Parties.Length == 0 || string.IsNullOrWhiteSpace(d.Valider))
        defauts.Add("aucune partie (ni etape ni section), ou pas de bouton final");
    if (d.Groupes.Length == 0) defauts.Add("aucun groupe");
    if (d.Lignes.Length == 0) defauts.Add("aucune ligne de demonstration");
    else if (d.Lignes.Length < 6 || d.Lignes.Length > 15)
        defauts.Add($"{d.Lignes.Length} lignes de demonstration (6 a 15 attendues)");
    var obligatoires = Enumerable.Range(0, d.Parties.Length).Where(k => d.Parties[k].Obligatoire).ToList();
    foreach (var l in d.Lignes)
    {
        if (!d.Groupes.Contains(l.Groupe)) defauts.Add($"la ligne « {l.Nom} » est dans le groupe absent « {l.Groupe} »");
        if (!etats.Contains(l.Etat)) defauts.Add($"la ligne « {l.Nom} » est dans l'etat absent « {l.Etat} »");
        if (l.Faites.Any(k => k < 0 || k >= d.Parties.Length) || l.Faites.Distinct().Count() != l.Faites.Length)
            defauts.Add($"la ligne « {l.Nom} » franchit une partie hors de l'ecran, ou deux fois la meme");
        if (l.Valeurs.Length > d.Colonnes.Length)
            defauts.Add($"la ligne « {l.Nom} » a {l.Valeurs.Length} cellules pour {d.Colonnes.Length} colonnes");
        // Une ligne est coherente avec ses ETAPES : c'est ce que le bouton final d'une Saisie suppose. Les sections d'une
        // autre forme ne se franchissent pas -- la fiche s'ouvre entiere, aucune forme ne lit Faites (lot 1, 25/11/2026) :
        // retirer la recherche d'une fiche laissait « en cours sans marche » des lignes dont elle etait la seule faite.
        if (d.Marches.Length == 0) continue;
        if (l.Etat == "AFaire" && l.Faites.Length > 0)
            defauts.Add($"la ligne « {l.Nom} » est a faire et a pourtant des marches franchies");
        if (l.Etat == "EnCours" && l.Faites.Length == 0)
            defauts.Add($"la ligne « {l.Nom} » est en cours sans aucune marche franchie");
        if (l.Etat == "Validee" && !obligatoires.All(k => l.Faites.Contains(k)))
            defauts.Add($"la ligne « {l.Nom} » est validee sans toutes ses marches obligatoires");
    }

    // Rien d'interne n'atteint l'ecran : ni titre, ni libelle, ni texte de ligne ou de marche.
    var textes = new List<string> { d.Titre, d.Sujet, d.Recherche, d.Valider }
        .Concat(d.Criteres).Concat(d.Groupes).Concat(d.Etats.Select(e => e.Libelle)).Concat(d.Gestes)
        .Concat(d.Parties.Concat(d.Resultat).SelectMany(m => new[] { m.Titre, m.Consigne }.Concat(m.Champs.SelectMany(c => c.Options.Prepend(c.Libelle)))))
        .Concat(d.Colonnes.Concat(d.Parametres).SelectMany(c => c.Options.Prepend(c.Libelle)))
        .Concat(d.Lignes.SelectMany(l => new[] { l.Nom, l.Precisions }.Concat(l.Valeurs)));
    if (textes.Any(t => t.Contains("PROC_"))) defauts.Add("un code interne (PROC_) est affiche a l'ecran");

    if (defauts.Count == 0)
        Exiger(true, $"{d.Code} ({d.Titre}) : sain, forme {d.Forme}, {d.Lignes.Length} lignes, {d.Marches.Length} etapes, {d.Sections.Length} sections, {d.Groupes.Length} groupes");
    foreach (var defaut in defauts) Exiger(false, $"{d.Code} : {defaut}");
}

// Les onze ecrans de l'ancien verbe OUVRIR (creer une affaire, enregistrer un depot). PROC_CJUDINFOG a quitte le menu (voir DomaineOuvrir).
var ouvrir = new[] { "PROC_XAFF", "PROC_NF", "PROC_NPC", "PROC_IPE", "PROC_MESIN", "PROC_JOIN",
                     "PROC_CORDJRCS", "PROC_DAS", "PROC_DEP", "PROC_DEPPCM", "PROC_DASBEN" };
Exiger(ouvrir.All(parCode.ContainsKey),
    $"les onze ecrans pour creer une affaire ou enregistrer un depot sont generiques ({ouvrir.Count(parCode.ContainsKey)}/{ouvrir.Length})");

// Ce que web/src lit : les noms camelCase du descripteur, tels que la vue les envoie.
if (descripteurs.Count > 0)
{
    var json = JsonSerializer.Serialize(descripteurs[0], new JsonSerializerOptions(JsonSerializerDefaults.Web));
    foreach (var cle in new[] { "code", "titre", "sujet", "recherche", "criteres", "valider", "rang", "etats",
                                "groupes", "marches", "lignes", "icone", "obligatoire", "faites",
                                "forme", "sections", "colonnes", "parametres", "gestes", "objetUnique", "resultat", "libelle", "type", "options", "valeurs" })
        Exiger(json.Contains($"\"{cle}\":"), $"le descripteur sort en JSON avec la cle « {cle} »");
    // La forme et le type d'un champ sortent en TEXTE (les noms que web/src/plan/types.ts attend), pas en nombre.
    Exiger(Regex.IsMatch(json, "\"forme\":\"" + descripteurs[0].Forme + "\"") && Regex.IsMatch(json, "\"type\":\"[A-Z][a-z]+\""),
        $"la forme et le type des champs sortent en texte (« forme »:« {descripteurs[0].Forme} »)");
}

// ============================================================ 3. ZERO ENTREE SANS ECRAN (strict)
// fix-ok: cause mesuree (main, 23/11) — le banc etait VERT avec 2 entrees du menu sans ecran
// (PROC_CJUDINFOG, PROC_PARAM_LISTEEXCEL), seulement NOTEES, et ne controlait aucun descripteur vide.
// La regle est une assertion maintenant.

// Les entrees du menu qu'on ne porte PAS encore, a dessein. Chacune garde sa raison : tant qu'elle
// est au menu sans ecran, elle est toleree. Une exception qui ne sert plus (le code n'est plus au
// menu, ou il a enfin son ecran) est ROUGE : il faut la retirer de cette liste.
// PROC_PARAM_LISTEEXCEL en est sorti le 28/11/2026 (lot 2 du plan-f4fb097f) : sa fonction est dans le programme client
// RIG_CLIENT_PARAM_LISTEEXCEL, que la fiche RIG v2 n'avait pas lu ; il a son descripteur (Pont/EcransGeneres/Configurer.cs).
var exceptions = new Dictionary<string, string>();
foreach (var (code, raison) in exceptions)
    Exiger(codesAtteignables.Contains(code) && !casAiguillage.Contains(code) && !parCode.ContainsKey(code),
        $"exception {code} perimee : elle n'est plus au menu sans ecran, la retirer de la liste ({raison})");

// Retire du menu le 2026-11-23 par decision de l'utilisateur (fiche RIG v2 « OBSOLETE », supprimee le
// 22/11/2018, factorisee dans PROC_CJUD) : ni au menu, ni en descripteur. S'il revenait, c'est rouge.
const string retire = "PROC_CJUDINFOG";
Exiger(!codesAtteignables.Contains(retire), $"{retire} (obsolete, factorise dans PROC_CJUD) n'est ni au menu ni a la recherche");
Exiger(!parCode.ContainsKey(retire), $"{retire} n'a pas de descripteur : il ne revient pas");

// Chaque ecran des operations et hors operation a un cas de l'aiguillage ou un descripteur.
var sansEcran = codesAtteignables.Where(c => !casAiguillage.Contains(c) && !parCode.ContainsKey(c)).ToList();
var tolerees = 0;
foreach (var code in sansEcran)
{
    if (exceptions.ContainsKey(code))
    {
        tolerees++;
        Note($"{code} sans ecran, tolere : {exceptions[code]}");
    }
    else Exiger(false, $"{code} ({libelleDuCode[code]}) : ecran d'une operation ou hors operation sans ecran ni descripteur");
}

// ============================================================ 7. L'ECRAN D'UNE OPERATION, EN ONGLETS
// fix-ok: cause mesuree (25/11/2026, conv-2147) -- un ecran fait a la main n'a pas de descripteur : les ecrans en onglets ont
// leurs propres regles ici. Depuis le 02/12/2026, seules les operations du terrain reunissent des ecrans en onglets.

// L'aiguillage les monte AVANT son switch (un ecran d'operation n'a pas de cas a lui), la vue de procedure porte leurs onglets.
var avantSwitch = aiguillage.IndexOf("if (ecran.reunis)", StringComparison.Ordinal);
Exiger(aiguillage.Contains("import { EcranOnglets } from '../ecrans/EcranOnglets'") && avantSwitch >= 0
       && avantSwitch < aiguillage.IndexOf("switch (proc.code)", StringComparison.Ordinal) && aiguillage.Contains("<EcranOnglets "),
    "l'aiguillage monte EcranOnglets pour l'ecran d'une operation, avant d'aiguiller par code");
Exiger(planTravailVue.Contains("VueOngletsReunis(p.Code)"), "la vue de procedure (Pont/PlanTravailVue.cs) porte les onglets de l'operation");

foreach (var e in MenuAccueil.VuesDesOperations)
{
    var defauts = new List<string>();
    if (e.Membres.Length < 2) defauts.Add("une operation a au moins deux onglets");
    if (parCode.ContainsKey(e.Code)) defauts.Add("il a un descripteur de liste : ses onglets seraient morts");
    if (casAiguillage.Contains(e.Code)) defauts.Add("un cas de l'aiguillage le doublonne : ses onglets seraient morts");
    // Chaque onglet monte l'ecran de SA procedure : fait a la main (un cas de l'aiguillage), ou generique (son descripteur).
    foreach (var m in e.Membres.Where(m => !casAiguillage.Contains(m.Code) && !parCode.ContainsKey(m.Code)))
        defauts.Add($"l'onglet {m.Code} ({m.Libelle}) n'a pas d'ecran a monter");
    if (defauts.Count == 0)
        Exiger(true, $"{e.Code} ({e.Libelle}) : {e.Membres.Length} onglets ({string.Join(", ", e.Membres.Select(m => m.Libelle))})");
    foreach (var defaut in defauts) Exiger(false, $"{e.Code} : {defaut}");
}

// Le chemin de l'utilisateur, joue sur la session comme la page le remonte (SessionPlanTravail.Agir) : un ecran range dans une
// operation, cherche par son nom, ouvre l'operation sur SON onglet. Bac a sable : JAMAIS l'etat reel de l'utilisateur.
var etatAvant = Environment.GetEnvironmentVariable("RIGV3_ETAT");
var etatBanc = Path.Combine(Path.GetTempPath(), "rigv3-ecransgeneres-" + Guid.NewGuid().ToString("N") + ".json");
Environment.SetEnvironmentVariable("RIGV3_ETAT", etatBanc);
try
{
    var session = new SessionPlanTravail(null, null);
    session.Initialiser();
    void Agir(string geste, object? valeur = null) => session.Agir(geste, JsonSerializer.SerializeToElement(valeur));
    ProcVue? Proc() => session.Vue().Proc;

    Agir("paletteOuvrir");
    Agir("paletteTexte", "Relances comptes annuels");
    Exiger(session.Vue().Palette?.Ecrans.FirstOrDefault() is { Code: "PROC_DCA_RELANCE" },
        "la recherche trouve « Relances comptes annuels » par son nom, en tete des ecrans");
    Agir("paletteAller", new { nature = "ecran", cle = "PROC_DCA_RELANCE" });
    Exiger(Proc() is { Code: "OPERATION_DCA", Libelle: "DCA" } p && p.Ecran.Descripteur is null && p.Ecran.Reunis is { Actif: "PROC_DCA_RELANCE" },
        $"« Relances comptes annuels » cherchee ouvre l'operation DCA, onglet des relances actif ({Proc()?.Code}, {Proc()?.Ecran.Reunis?.Actif})");
    Exiger(session.Vue().Onglets?.Count(o => o.Code is "OPERATION_DCA" or "PROC_DCA_RELANCE") == 1,
        "un seul onglet du haut pour l'operation, pas un par procedure");

    // Un onglet choisi dans l'ecran est retenu ; un code qui n'est pas un onglet est ignore.
    Agir("ongletReuni", "PROC_DCA_INJ");
    Exiger(Proc()?.Ecran.Reunis?.Actif == "PROC_DCA_INJ", "un onglet choisi dans l'ecran reste montre quand il est redessine");
    Agir("ongletReuni", "PROC_MMA");
    Exiger(Proc()?.Ecran.Reunis?.Actif == "PROC_DCA_INJ", "un code hors des onglets ne change pas l'onglet montre");

    // Un ecran hors operation s'ouvre seul : son descripteur, aucun onglet.
    Agir("ouvrirCode", "PROC_MDJUD");
    Exiger(Proc() is { Code: "PROC_MDJUD", Ecran: { Reunis: null, Descripteur.Code: "PROC_MDJUD" } },
        $"un ecran hors operation (Mots directeurs) s'ouvre seul, avec son descripteur ({Proc()?.Code})");
    // L'ECRAN D'UNE OPERATION : son entree du menu l'ouvre sur le premier onglet, chaque onglet generique avec SON descripteur.
    Agir("ouvrirCode", "OPERATION_DCA");
    var dca = MenuAccueil.VueOperation("OPERATION_DCA")!;
    Exiger(Proc() is { Code: "OPERATION_DCA", Libelle: "DCA", Ecran: { Descripteur: null, Reunis: { } o } }
           && o.Actif == "PROC_DCA_INJ" && o.Onglets.Select(x => x.Code).SequenceEqual(dca.Membres.Select(m => m.Code))
           && o.Onglets.First(x => x.Code == "PROC_DCA_RELANCE").Descripteur?.Code == "PROC_DCA_RELANCE",
        $"l'operation « DCA » ouvre UN ecran, ses {dca.Membres.Length} ecrans en onglets, sur le dernier choisi ({string.Join(", ", Proc()?.Ecran.Reunis?.Onglets.Select(x => x.Libelle) ?? [])})");
    // Une procedure qu'elle range, ouverte par son code (favori, onglet retenu, palette), y mene sur SON onglet.
    Agir("ouvrirCode", "PROC_DCA_RELANCE");
    Exiger(Proc() is { Code: "OPERATION_DCA", Ecran.Reunis.Actif: "PROC_DCA_RELANCE" }
           && session.Vue().Onglets?.Count(x => x.Code is "OPERATION_DCA" or "PROC_DCA_RELANCE") == 1,
        $"« Relances comptes annuels » ouvre l'ecran DCA sur son onglet, sans second onglet du haut ({Proc()?.Code}, {Proc()?.Ecran.Reunis?.Actif})");
    // « Coffre-fort », onglet de l'operation « Suivis » : l'onglet choisi y reste montre.
    Agir("ouvrirCode", "OPERATION_SUIVIS");
    Agir("ongletReuni", "PROC_COFFRE_FORT");
    Exiger(Proc() is { Code: "OPERATION_SUIVIS", Ecran.Reunis.Actif: "PROC_COFFRE_FORT" },
        $"« Coffre-fort » choisi dans « Suivis » y reste montre ({Proc()?.Ecran.Reunis?.Actif})");
    // Le metier : l'endettement ne voit, dans « DCA », que les relances et les injonctions.
    session.SurGesteAccueil(new GesteIle("login", JsonSerializer.SerializeToElement("mdupuis")));
    Agir("ouvrirCode", "OPERATION_DCA");
    var ongletsEndettement = Proc()?.Ecran.Reunis?.Onglets.Select(x => x.Code).ToArray() ?? [];
    Exiger(ongletsEndettement.SequenceEqual(dca.Membres.Select(m => m.Code).Where(c => PerimetreProfil.Visible(c, [DomaineGed.Endettement])))
           && ongletsEndettement.Length is > 0 && ongletsEndettement.Length < dca.Membres.Length,
        $"l'agent de l'endettement ne voit dans « DCA » que les onglets de son metier ({string.Join(", ", ongletsEndettement)})");
    session.SurGesteAccueil(new GesteIle("login", JsonSerializer.SerializeToElement(JeuDemo.Comptes[0].Login)));

    // Les ecrans des anciens « Journaux et lettrage » et « Paiements » (reunis en onglets par leurs formes jusqu'au 02/12/2026)
    // s'ouvrent seuls, par leur code ou par la recherche.
    Agir("ouvrirCode", "PROC_JLR");
    Exiger(Proc() is { Code: "PROC_JLR", Ecran: { Reunis: null, Descripteur.Code: "PROC_JLR" } },
        $"« Livre de repertoire » ouvert par son code montre son propre ecran ({Proc()?.Code})");
    Agir("paletteOuvrir");
    Agir("paletteTexte", "Tiers payeurs");
    Agir("paletteAller", new { nature = "ecran", cle = "PROC_GESTTIERSPAYEURS" });
    Exiger(Proc() is { Code: "PROC_GESTTIERSPAYEURS", Ecran.Reunis: null },
        $"« Tiers payeurs » cherche ouvre son propre ecran ({Proc()?.Code})");

    // La fiche des touches (Pont/EcranCorrespondances.cs, EcranV3De) : une touche s'essaie dans l'ecran de sa procedure, et
    // l'aide « ? » de cet ecran la montre.
    var toucheCaisse = EcranCorrespondances.Fiche.FirstOrDefault(l => l.EcranV2 == "Journal de caisse");
    Exiger(toucheCaisse is { EcranV3: "PROC_JCAISSE" } && EcranCorrespondances.DeLEcran("PROC_JCAISSE").Contains(toucheCaisse),
        $"la touche du « Journal de caisse » s'essaie dans SON ecran, et l'aide « ? » de l'ecran la montre (ecran {toucheCaisse?.EcranV3 ?? "aucun"})");
    Agir("ouvrirCode", toucheCaisse?.EcranV3);
    Exiger(Proc() is { Code: "PROC_JCAISSE" }, $"« Essayer » la touche du journal de caisse ouvre son ecran ({Proc()?.Code})");
    Exiger(EcranCorrespondances.EcranV3De("PROC_REJETSKBISXML") == "PROC_REJETSKBISXML",
        $"une procedure hors operation s'essaie dans son propre ecran (PROC_REJETSKBISXML : {EcranCorrespondances.EcranV3De("PROC_REJETSKBISXML")})");
    Exiger(EcranCorrespondances.EcranV3De("PROC_ACTRET") == "PROC_ACTRET",
        $"rangee par l'operation DAS, la retention d'actes s'essaie dans son propre ecran (PROC_ACTRET : {EcranCorrespondances.EcranV3De("PROC_ACTRET")})");
}
finally
{
    Environment.SetEnvironmentVariable("RIGV3_ETAT", etatAvant);
    try { File.Delete(etatBanc); } catch (IOException) { }
}

// ============================================================ 8. LES FORMES (plan « RIG v3 100 % fonctionnel », lot 1, 25/11/2026)
// Chaque ecran a l'interface de sa fonction (Descripteur.cs, FormeEcran) au lieu d'un escalier unique. Ce que la
// compilation ne dit pas : la forme est la bonne pour ce que l'ecran porte, et l'ecran sait la monter.

var formesReact = Enum.GetValues<FormeEcran>();
foreach (var f in formesReact)
{
    var fichier = $"web/src/ecrans/formes/Forme{f}.tsx";
    Exiger(File.Exists(Path.Combine(racine, fichier)) && Lire(fichier).Contains($"export function Forme{f}(")
           && ecranGenere.Contains($"case '{f}': return <Forme{f} "),
        $"la forme {f} a son composant ({fichier}) et l'aiguilleur EcranGenere.tsx le monte");
}
// L'escalier n'existe plus : ni « Terminer l'etape », ni compteur n/m sur un bouton final, dans aucune forme.
var sourcesFormes = Directory.GetFiles(Path.Combine(racine, "web/src/ecrans/formes"), "*.tsx").Where(p => !p.EndsWith(".test.tsx"))
    .Select(File.ReadAllText).Append(ecranGenere).ToList();
Exiger(sourcesFormes.All(s => !s.Contains("Terminer l’étape") && !s.Contains("Terminer l'étape") && !s.Contains("rig-tcw__valider-compte")),
    "aucune forme ne pose l'escalier (« Terminer l'etape », Valider n/m)");
// Tout geste sans ecrivain le dit : la phrase exacte, posee une fois, que chaque forme reprend.
Exiger(formesCommun.Contains("export const DEMONSTRATION = 'Démonstration : rien n’est enregistré'"),
    "les gestes disent « Demonstration : rien n'est enregistre » tant qu'aucun ecrivain n'existe (formes/commun.tsx)");

// La section qui refait la recherche de RIG v2 : titree comme elle, ou OBLIGATOIRE et faite des seuls criteres de l'ecran
// (l'escalier ne passait pas sans avoir retrouve l'objet). fix-ok: mesure (banc rouge, 11 echecs) -- sans « obligatoire »,
// la regle prenait pour une recherche « Banques et modes » de PROC_PARAMEXPRESSO, facultative : l'association des modes de
// paiement a leur banque, qu'on modifie (proc_paramexpresso.md:6, MODE_PAIEMENT_BANQUE), dont l'ecran a tire ses criteres.
static bool RefaitLaRecherche(DescripteurEcran d, MarcheEcran s)
{
    var saisis = s.Champs.Where(c => c.Type != TypeChamp.Tableau).Select(c => c.Libelle).ToList();
    return s.Titre is "Critères" or "Recherche" || (s.Obligatoire && saisis.Count > 0 && saisis.All(d.Criteres.Contains));
}

var ParForme = descripteurs.GroupBy(d => d.Forme).ToDictionary(g => g.Key, g => g.Count());
Note("formes des ecrans d'une procedure : " + string.Join(", ", ParForme.OrderBy(p => p.Key).Select(p => $"{p.Key} {p.Value}")));
foreach (var d in descripteurs)
{
    var defauts = new List<string>();
    if (!Enum.IsDefined(d.Forme)) defauts.Add($"forme inconnue ({(int)d.Forme})");
    // Seule une Saisie (et une Operation, en trois temps au plus) a des ETAPES : les autres posent des sections.
    if (d.Marches.Length > 0 && d.Forme is not (FormeEcran.Saisie or FormeEcran.Operation))
        defauts.Add($"forme {d.Forme} avec {d.Marches.Length} etapes : seules Saisie et Operation ont des etapes");
    if (d.Forme == FormeEcran.Operation && d.Marches.Length > 3) defauts.Add($"une Operation a {d.Marches.Length} etapes (3 au plus)");
    if (d.Marches.Length > 0 && d.Sections.Length > 0) defauts.Add("des etapes ET des sections : l'un ou l'autre");
    // Un seul objet, RECU par la fiche RIG v2, ne vaut que pour une Operation (PROC_IA et sa liasse) : une file se traite
    // en lot. Il se designe par son numero, dans le SEUL critere de l'ecran -- aucune liste ou le choisir (controle final
    // du lot 1, 25/11/2026 : la liasse de PROC_IA se cochait dans une liste de sept).
    if (d.ObjetUnique && d.Forme != FormeEcran.Operation) defauts.Add($"objet unique sur une forme {d.Forme} : seule une Operation en a");
    if (d.ObjetUnique && d.Criteres.Length != 1)
        defauts.Add($"objet unique designe par {d.Criteres.Length} criteres : un seul, son numero (la fiche RIG v2 le recoit)");
    // Le resultat du geste (2e temps, apres lui) n'existe que pour une operation sur un objet unique.
    if (d.Resultat.Length > 0 && !d.ObjetUnique) defauts.Add("un resultat apres le geste hors d'une Operation sur un objet unique");
    // Sans ajout ou sans suppression V2 (lot 14 : Dates de travail, Cabinets) : seule la grille d'un Referentiel les offre.
    if ((!d.Ajout || !d.Suppression) && d.Forme != FormeEcran.Referentiel)
        defauts.Add($"ajout ou suppression retire sur une forme {d.Forme} : seule la grille d'un Referentiel les offre");
    // « Dupliquer » et les sections saisies sous une ligne neuve (lot 14 : Tables de reference) : la grille d'un Referentiel seule ;
    // chaque groupe nomme est un groupe de l'ecran, chaque section une de ses sections (sinon la ligne neuve n'en montre aucune).
    if ((d.Duplication || d.SectionsAjout.Count > 0) && d.Forme != FormeEcran.Referentiel)
        defauts.Add($"duplication ou sections d'ajout sur une forme {d.Forme} : seule la grille d'un Referentiel les offre");
    foreach (var (g, titres) in d.SectionsAjout)
    {
        if (!d.Groupes.Contains(g)) defauts.Add($"sections d'ajout du groupe « {g} », absent des groupes de l'ecran");
        foreach (var t in titres.Where(t => d.Sections.All(s => s.Titre != t)))
            defauts.Add($"section d'ajout « {t} » ({g}) absente des sections de l'ecran");
    }
    // Les sections d'une ligne par groupe et les groupes en modification seule (lot 14, 2e reprise : Tables de reference) : la
    // grille d'un Referentiel seule ; chaque groupe et chaque section nommes existent (sinon la ligne ouverte n'en montre aucune).
    if ((d.SectionsParGroupe.Count > 0 || d.GroupesModificationSeule.Length > 0) && d.Forme != FormeEcran.Referentiel)
        defauts.Add($"sections par groupe ou groupes en modification seule sur une forme {d.Forme} : seule la grille d'un Referentiel les offre");
    foreach (var (g, titres) in d.SectionsParGroupe)
    {
        if (!d.Groupes.Contains(g)) defauts.Add($"sections du groupe « {g} », absent des groupes de l'ecran");
        foreach (var t in titres.Where(t => d.Sections.All(s => s.Titre != t)))
            defauts.Add($"section « {t} » du groupe « {g} » absente des sections de l'ecran");
    }
    foreach (var g in d.GroupesModificationSeule.Where(g => !d.Groupes.Contains(g)))
        defauts.Add($"groupe en modification seule « {g} », absent des groupes de l'ecran");
    // Les etats qu'un geste declare (lot 16 : « Désactiver » une demande FNIG envoyee) : une File seule les lit (FormeFile.tsx) ;
    // chaque geste nomme est un geste de l'ecran, chaque etat un de ses etats (sinon aucune ligne ne se coche pour lui).
    if (d.EtatsGestes.Count > 0 && d.Forme != FormeEcran.File)
        defauts.Add($"etats declares par geste sur une forme {d.Forme} : seule une File les lit");
    foreach (var (g, etats) in d.EtatsGestes)
    {
        if (!d.Gestes.Contains(g)) defauts.Add($"etats declares du geste « {g} », absent des gestes de l'ecran");
        if (etats.Length == 0) defauts.Add($"le geste « {g} » declare une liste d'etats vide : aucune ligne ne se cocherait");
        foreach (var e in etats.Where(e => d.Etats.All(x => x.Code != e)))
            defauts.Add($"etat « {e} » du geste « {g} » absent des etats de l'ecran");
    }
    // Les questions de RIG v2 avant un geste (lot 6 du plan « Copie de dev de RIG v3 enrichie » : « Annuler » un travail d'impression,
    // « Vider » une file PaperCut) : une File seule les pose (FormeFile.tsx) ; chacune vise un geste de l'ecran, et ne cite que
    // « {lignes} » ou une saisie de l'action -- une autre cle ne se remplirait jamais et la question ne se poserait pas.
    if (d.Confirmations.Count > 0 && d.Forme != FormeEcran.File)
        defauts.Add($"questions declarees par geste sur une forme {d.Forme} : seule une File les pose");
    foreach (var (g, question) in d.Confirmations)
    {
        if (!d.Gestes.Contains(g)) defauts.Add($"question du geste « {g} », absent des gestes de l'ecran");
        foreach (var cle in Regex.Matches(question, @"\{([^}]+)\}").Select(m => m.Groups[1].Value))
            if (cle != "lignes" && d.Parametres.All(c => c.Libelle != cle))
                defauts.Add($"la question du geste « {g} » cite « {cle} », ni « lignes » ni une saisie de l'action");
    }
    // Les regles d'affichage d'un champ (lot 14, 4e reprise : un etat de PC dans Tables de reference) : chacune nomme une CASE de sa
    // section, autre que lui (sinon la grille ne lit aucune case : le champ resterait masque, ou jamais bloque). fix-ok: une regle
    // qui nomme autre chose qu'une case de sa section est un champ masque pour toujours -- banc rouge sur une regle « Régime » injectee.
    foreach (var s in d.Marches.Concat(d.Sections))
        foreach (var c in s.Champs)
            foreach (var (regle, cible) in new[] { ("visible si", c.VisibleSi), ("bloque si", c.BloqueSi) })
                if (cible is not null && (cible == c.Libelle || !s.Champs.Any(x => x.Libelle == cible && x.Type == TypeChamp.Case)))
                    defauts.Add($"champ « {c.Libelle} » ({s.Titre}) {regle} « {cible} » : pas une case de sa section");
    // L'exclusion (lot 14, 5e reprise) : posee sur une CASE, elle nomme d'autres cases de sa section (sinon rien ne se decoche).
    foreach (var s in d.Marches.Concat(d.Sections))
        foreach (var c in s.Champs.Where(c => c.Exclut is { Length: > 0 }))
        {
            if (c.Type != TypeChamp.Case) defauts.Add($"champ « {c.Libelle} » ({s.Titre}) exclut d'autres cases sans etre une case");
            foreach (var cible in c.Exclut!.Where(x => x == c.Libelle || !s.Champs.Any(y => y.Libelle == x && y.Type == TypeChamp.Case)))
                defauts.Add($"champ « {c.Libelle} » ({s.Titre}) exclut « {cible} » : pas une autre case de sa section");
        }
    switch (d.Forme)
    {
        case FormeEcran.Saisie when d.Marches.Length == 0:
            defauts.Add("une Saisie sans etape"); break;
        case FormeEcran.Fiche when !d.Sections.SelectMany(s => s.Champs).Any(c => c.Type != TypeChamp.Tableau):
            defauts.Add("une Fiche sans champ editable (texte, date, liste, case...)"); break;
        case FormeEcran.Referentiel when d.Colonnes.Length == 0:
            defauts.Add("un Referentiel sans colonne"); break;
        case FormeEcran.Etat when d.Colonnes.Length == 0 || d.Parametres.Length == 0:
            defauts.Add("un Etat sans parametre ou sans colonne"); break;
        case FormeEcran.Audience when d.Parametres.Length == 0:
            defauts.Add("une Audience sans choix de l'audience (parametres)"); break;
        case FormeEcran.File or FormeEcran.Consultation or FormeEcran.Fiche or FormeEcran.Document or FormeEcran.Operation
            when d.Sections.Length == 0:
            defauts.Add($"une forme {d.Forme} sans section"); break;
    }
    // Une Fiche ou une Consultation s'ouvre sur un objet que la liste a DEJA retrouve (panneau des criteres, resultats) :
    // aucune section n'y refait la recherche de RIG v2 -- titree « Criteres » ou « Recherche », ou dont tous les champs
    // saisis sont des criteres de l'ecran. Sinon la fiche redemande l'objet ouvert (« Corriger une affaire » montrait
    // une section « Instance » : numero de role et nom courant, vides ; controle final du lot 1, 25/11/2026).
    if (d.Forme is FormeEcran.Fiche or FormeEcran.Consultation)
        foreach (var s in d.Sections.Where(s => RefaitLaRecherche(d, s)))
            defauts.Add($"la section « {s.Titre} » refait la recherche que la liste a deja faite (criteres : {string.Join(", ", d.Criteres)})");
    // Une liste n'a ses valeurs que pour les colonnes : jamais plus.
    foreach (var c in d.Colonnes.Concat(d.Parametres).Concat(d.Parties.Concat(d.Resultat).SelectMany(s => s.Champs)))
        if ((c.Type == TypeChamp.Liste) != (c.Options.Length > 0))
            defauts.Add($"le champ « {c.Libelle} » : une liste a ses valeurs, et seule une liste en a");
    if (defauts.Count == 0)
        Exiger(true, $"{d.Code} : forme {d.Forme}");
    foreach (var defaut in defauts) Exiger(false, $"{d.Code} : {defaut}");
}

// Les ecrans de la reception du lot (critere du chef) : chacun a la forme de sa fonction.
string[] corrigerUneAffaire = ["PROC_MJUD", "PROC_MPC", "PROC_MDJUD", "PROC_MODIF_REPER", "PROC_PARTIES"];
Exiger(corrigerUneAffaire.All(c => parCode.GetValueOrDefault(c) is { Forme: FormeEcran.Fiche } fiche
           && fiche.Sections.SelectMany(s => s.Champs).Any(ch => ch.Type is TypeChamp.Texte or TypeChamp.Date or TypeChamp.Liste or TypeChamp.Case)),
    "corriger une affaire judiciaire (instance, PC, mots directeurs, repertoire, parties) : des Fiches, chacune a des champs editables");
string[] relances = ["PROC_DCA_RELANCE", "PROC_DCA_INJ", "PROC_DBE_RELANCE", "PROC_DBE_INJ", "PROC_SRBE_RAPPEL", "PROC_ROFSURVEILLANCES"];
Exiger(relances.All(c => parCode.GetValueOrDefault(c) is { Forme: FormeEcran.File }),
    "les relances et les injonctions (comptes annuels, beneficiaires, RBE, radiations d'office) sont des Files de travail");
Exiger(parCode.GetValueOrDefault("PROC_GESTMODEPAIEMENT") is { Forme: FormeEcran.Referentiel, Colonnes.Length: > 0 },
    "« Modes de paiement » est un Referentiel (grille)");
Exiger(parCode.GetValueOrDefault("PROC_JCAISSE") is { Forme: FormeEcran.Etat } jc
       && jc.Parametres.Any(p => p.Type == TypeChamp.Periode) && jc.Colonnes.Any(c => c.Type == TypeChamp.Montant)
       && jc.Lignes.All(l => l.Valeurs.Length == jc.Colonnes.Length),
    "« Journal de caisse » est un Etat : une periode, une colonne montant a totaliser, ses cellules d'exemple");
// Les deux formes tranchees par le chef apres le controle final du lot 1 (25/11/2026), d'apres leur fiche RIG v2 :
// « Mesure provisoire » modifie une mesure qui EXISTE (proc_mesin.md:19, :177, :211) ; « Analyse IA » lance l'analyse
// d'UNE liasse recue en parametre (proc_ia.md:192), en deux temps (:151-156) -- ni file, ni geste en lot.
Exiger(parCode.GetValueOrDefault("PROC_MESIN") is { Forme: FormeEcran.Fiche, Marches.Length: 0 } mesin
       && mesin.Sections.SelectMany(s => s.Champs).Any(c => c.Type != TypeChamp.Tableau),
    "« Mesure provisoire » est une Fiche (modifier une mesure existante) : des champs editables, aucune etape");
// Analyse IA : la liasse est RECUE (OPE_DOC_DEMAT.cs:818), d'abord le lancement -- rien a saisir avant, la V2 ne fait que
// confirmer (OPE_IA.cs:66) --, ensuite la restitution (Resultat), ou passent les champs verifies, la synthese et l'avis.
Exiger(parCode.GetValueOrDefault("PROC_IA") is { Forme: FormeEcran.Operation, ObjetUnique: true, Gestes.Length: 0, Criteres.Length: 1, Resultat.Length: > 0 } ia
       && ia.Sections.SelectMany(s => s.Champs).All(c => c.Type == TypeChamp.Tableau),
    "« Analyse IA » est une Operation sur UNE liasse recue par son numero : lancement (rien a saisir), puis resultat");
// Lot 12 (27/11/2026) : a l'ecran, Creer exige un champ rempli dans chaque etape obligatoire (web/src/ecrans/formes/commun.tsx,
// manquantes) -- le banc des gestes, qui poste au serveur, ne passe pas par ce controle. « Ajouter une creance » declarait
// obligatoire l'etape « Integration » et son champ « Erreur d'integration » : Creer refusait toujours (mesure sur le bureau cache).
// Les etapes obligatoires sont les controles d'OPE_CREANCE (PC, creancier, au moins un montant) ; l'integration se lit, sans champ.
Exiger(parCode.GetValueOrDefault("PROC_ADDCREANCE") is { Forme: FormeEcran.Saisie } ajout
       && ajout.Marches.Where(m => m.Obligatoire).Select(m => m.Titre).SequenceEqual(new[] { "Procédure collective", "Créancier", "Montants" })
       && ajout.Marches.Any(m => m.Titre == "Intégration" && !m.Obligatoire && !m.Champs.Any()),
    "« Ajouter une creance » : etapes obligatoires PC, creancier et montants (OPE_CREANCE) ; l'integration se lit, sans champ a saisir");
// Le jumeau, une Operation : le rejet ne fait saisir que ce que son ecrivain lit (EcrivainRejetsEncaissement : Destinataire, Motif).
Exiger(parCode.GetValueOrDefault("PROC_REJET") is { Forme: FormeEcran.Operation } rejet
       && rejet.Sections.Where(s => s.Champs.Any()).Select(s => s.Titre).SequenceEqual(new[] { "Destinataire", "Motif" }),
    "« Rejets d'encaissement » : seuls le destinataire et le motif se saisissent, le cheque choisi se lit sur sa ligne");
// La meme regle pour TOUT jeu de gestes : le geste « fait » que le banc des gestes poste au serveur doit passer le controle que
// l'ecran fait avant de l'envoyer -- Confirmer d'une Operation sur la liste, Creer d'une Saisie : chaque section (ou etape)
// OBLIGATOIRE qui a un champ saisissable doit en avoir un rempli (web/src/ecrans/formes/commun.tsx, manquantes). Sinon le
// geste est vert au banc et impossible a l'ecran. Mesure le 29/11/2026 sur le bureau cache, donnees de dev (lot 7 du plan
// « copie de dev enrichie ») : « Changer le juge-commissaire » declarait obligatoire « Paramètres » (code affaire, mode de
// facturation), que le serveur prend dans les reglages du greffe (EcrivainChangementJuge.ParametresAsync) -- Valider
// refusait toujours « « Paramètres » est obligatoire ».
var jeuxDesGestes = Path.Combine(racine, "tests", "EcransGeneresBaseCheck", "Jeux");
var gestesBloquesAEcran = new List<string>();
var gestesControles = 0;
foreach (var fichierGestes in Directory.GetFiles(jeuxDesGestes, "*.gestes").Order(StringComparer.Ordinal))
{
    var code = Path.GetFileNameWithoutExtension(fichierGestes);
    if (!parCode.TryGetValue(code, out var d)) continue;
    // Le type que l'ecran envoie, et les parties qu'il controle (FormeOperation.tsx confirmer, FormeSaisie.tsx creer).
    var (typeEcran, parties) = d.Forme switch
    {
        FormeEcran.Operation when !d.ObjetUnique => ("Confirmer", d.Sections),
        FormeEcran.Saisie => ("Creer", d.Parties),
        _ => ("", Array.Empty<MarcheEcran>()),
    };
    if (typeEcran.Length == 0) continue;
    foreach (var bloc in Regex.Split(File.ReadAllText(fichierGestes), @"^---[ \t]*\r?$", RegexOptions.Multiline))
    {
        var lignesBloc = bloc.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList();
        var geste = lignesBloc.FirstOrDefault(l => l.StartsWith("geste:", StringComparison.Ordinal))?["geste:".Length..].Trim() ?? "";
        if (!lignesBloc.Contains("resultat: fait") || geste.Split(' ')[0] != typeEcran) continue;
        var saisies = lignesBloc.Where(l => l.StartsWith("valeur:", StringComparison.Ordinal)).Select(l => l["valeur:".Length..].Split(" = ", 2))
            .Where(p => p.Length == 2 && p[1].Trim().Length > 0).Select(p => p[0].Trim()).ToHashSet(StringComparer.Ordinal);
        var manque = parties.Where(s => s.Obligatoire && s.Champs.Any(c => c.Type != TypeChamp.Tableau)
                                        && !s.Champs.Any(c => c.Type != TypeChamp.Tableau && saisies.Contains($"{s.Titre} › {c.Libelle}")))
            .Select(s => s.Titre)
            // Une Saisie controle aussi chaque champ EXIGE (FormeSaisie.tsx, controlerSections ; lot 1 du plan-0b5d53ce).
            .Concat(typeEcran != "Creer" ? [] : parties.SelectMany(s => s.Champs.Where(c => c.Obligatoire && !saisies.Contains($"{s.Titre} › {c.Libelle}"))
                .Select(c => $"{s.Titre} › {c.Libelle}")))
            .ToList();
        gestesControles++;
        if (manque.Count > 0) gestesBloquesAEcran.Add($"{code} « {geste} » : « {string.Join(" », « ", manque)} » vide");
    }
}
Exiger(gestesControles > 0 && gestesBloquesAEcran.Count == 0,
    $"les {gestesControles} gestes « fait » des jeux (Confirmer d'une Operation, Creer d'une Saisie) passent le controle des sections " +
    $"obligatoires de leur ecran{(gestesBloquesAEcran.Count == 0 ? "" : " -- bloques a l'ecran : " + string.Join(" ; ", gestesBloquesAEcran))}");
// ============================================================ 9. LES CHAMPS EN ROUGE (lot 1 du plan-0b5d53ce, 03/12/2026)
// Ce que l'agent doit corriger se montre SUR le champ (web/src/ecrans/formes/commun.tsx) : un champ EXIGE (ChampEcran.Obligatoire) passe
// en rouge vide AVANT l'envoi (controleChamp), et un refus de l'ecrivain met ses champs et ses lignes en rouge (ResultatGeste.Erreurs).
// (a) Un champ exige se saisit : ni sous-liste (rien a remplir), ni case (decochee n'est pas « vide »).
var exigesInsaisissables = descripteurs.SelectMany(d => d.Parties.Concat(d.Resultat)
        .SelectMany(s => s.Champs.Where(c => c.Obligatoire && c.Type is TypeChamp.Tableau or TypeChamp.Case).Select(c => $"{d.Code} « {s.Titre} › {c.Libelle} »")))
    .Concat(descripteurs.SelectMany(d => d.Parametres.Where(c => c.Obligatoire && c.Type is TypeChamp.Tableau or TypeChamp.Case).Select(c => $"{d.Code} « {c.Libelle} »")))
    .ToList();
Exiger(exigesInsaisissables.Count == 0,
    "un champ exige se saisit (ni sous-liste ni case)" + (exigesInsaisissables.Count == 0 ? "" : " : " + string.Join(", ", exigesInsaisissables)));
// (b) Tout champ qu'un ecrivain refuse VIDE dans ses jeux (« erreur: <Section › Libelle> = « X » est obligatoire. », format en tete de
// tests/EcransGeneresBaseCheck/Program.cs) est exige dans le descripteur : sinon l'agent ne le voit rouge qu'apres l'aller-retour au
// serveur. Mesure a l'ajout : PROC_MMA (type et texte de la mention, decision : PROC_MMA.cs:34-40).
var obligatoiresDesJeux = 0;
var exigesAbsents = new List<string>();
foreach (var fichierGestes in Directory.GetFiles(jeuxDesGestes, "*.gestes").Order(StringComparer.Ordinal))
{
    var code = Path.GetFileNameWithoutExtension(fichierGestes);
    if (!parCode.TryGetValue(code, out var d)) continue;
    foreach (var ligne in File.ReadLines(fichierGestes).Select(l => l.Trim()))
    {
        var m = Regex.Match(ligne, @"^erreur:\s*(?<section>[^›]+?) › (?<libelle>[^=]+?) = « (?<nom>[^»]+) » est obligatoire\.$");
        if (!m.Success) continue;
        obligatoiresDesJeux++;
        var exige = d.Parties.Concat(d.Resultat).Where(s => s.Titre == m.Groups["section"].Value)
            .SelectMany(s => s.Champs).Any(c => c.Libelle == m.Groups["libelle"].Value && c.Obligatoire);
        if (!exige) exigesAbsents.Add($"{code} « {m.Groups["section"].Value} › {m.Groups["libelle"].Value} »");
    }
}
Exiger(obligatoiresDesJeux > 0 && exigesAbsents.Count == 0,
    $"les {obligatoiresDesJeux} champs que les ecrivains refusent vides dans leurs jeux sont exiges a l'ecran, en rouge avant l'envoi"
    + (exigesAbsents.Count == 0 ? "" : " -- non exiges : " + string.Join(", ", exigesAbsents.Distinct())));
Exiger(parCode.GetValueOrDefault("PROC_MMA")?.Sections.SelectMany(s => s.Champs).Where(c => c.Obligatoire).Select(c => c.Libelle)
           .SequenceEqual(["Type de mention", "Mention marginale", "Décision"]) == true,
    "« Mentions en marge » exige le type et le texte de la mention, et la decision ; la date reste facultative (date de travail)");
// (c) Les formes Saisie, Fiche et File montrent les erreurs sur leurs champs et leurs lignes, par le socle commun ; le rouge est la
// variable du theme (--rig-erreur, rig-charte.css), jamais une couleur en dur.
foreach (var forme in new[] { "Saisie", "Fiche", "File" })
{
    var source = Lire($"web/src/ecrans/formes/Forme{forme}.tsx");
    Exiger(source.Contains("useErreurs()") && source.Contains("ref={rouges.racine}") && source.Contains("erreurs={rouges.erreurs}"),
        $"la forme {forme} met ses erreurs en rouge sur les champs (et les lignes) et amene l'agent a la premiere (useErreurs)");
}
Exiger(formesCommun.Contains("'aria-invalid': true") && formesCommun.Contains("'EcranGenere.Verifier'") && formesCommun.Contains("controlesPasses"),
    "le socle des formes marque un champ en erreur (aria-invalid, son message dessous) et sait « Vérifier » sans rien ecrire");
var blocRouge = cssGenere[Math.Max(0, cssGenere.IndexOf("LES CHAMPS EN ROUGE", StringComparison.Ordinal))..];
Exiger(cssGenere.Contains("LES CHAMPS EN ROUGE") && blocRouge.Contains("var(--rig-erreur)") && !Regex.IsMatch(blocRouge, @"#[0-9a-fA-F]{3,8}\b|rgba?\("),
    "le rouge des champs, sections et lignes est la variable du theme --rig-erreur (rig-ecrans-generes.css), aucune couleur en dur");

// « Suivi des preventions » (PROC_IPSUIVI) saisit les dates des actes d'UNE injonction de payer, retrouvee par son « N° IP »
// (OPE_IPSUIVI.Designer.cs:389) : le Detail OPE fait foi (proc_ipsuivi.md:161), role reel :173. Le haut de la fiche (dix
// etats, prise en charge, cloture) n'existe pas dans le code : rangee en File d'apres lui, elle est une Fiche (controle
// final du lot 1, 25/11/2026).
Exiger(parCode.GetValueOrDefault("PROC_IPSUIVI") is { Forme: FormeEcran.Fiche, Marches.Length: 0, Criteres: ["N° IP"] } ipsuivi
       && ipsuivi.Sections.SelectMany(s => s.Champs).Count(c => c.Type == TypeChamp.Date) >= 5,
    "« Suivi des preventions » est une Fiche sur UNE injonction de payer (son N° IP) : les dates des actes, aucune etape");
// Une section est une PARTIE de l'objet ouvert, jamais la liste qui l'a trouve : chaque forme montre deja ses lignes (liste,
// tableau, file). Une section titree « Resultat(s) » repetait cette liste dans la fiche, ou dans le detail d'une ligne
// (controle final du lot 1, 25/11/2026 : Trouver.cs PROC_REGJUD, PROC_RECHENC, PROC_TARIFS, PROC_BEN, Surveiller.cs PROC_ACTREJ).
// Le jumeau accepte : une section qui nomme ce qu'elle porte (« Resultat par affaire » d'une audience, Surveiller.cs).
// fix-ok: mesure (banc rouge avant correctif, .autowin/tmp/eg-rouge.log) -- 8 sections titrees « Resultat(s) » dans
// 8 descripteurs (ACTREJ, BEN, CFENET_RET, RECHENC, REGJUD, REQUETES, TARIFS, VLETTRAGE) ; ce fichier n'est edite ici
// que pour cette regle (les controles MESIN et IA viennent du commit repris a54c0e4).
foreach (var d in descripteurs)
    foreach (var s in d.Parties.Where(s => s.Titre is "Résultat" or "Résultats"))
        Exiger(false, $"{d.Code} : la section « {s.Titre} » repete la liste que la forme {d.Forme} affiche deja");
Exiger(descripteurs.All(d => d.Parties.All(s => s.Titre is not ("Résultat" or "Résultats"))),
    "aucune section ne repete la liste de resultats de sa forme (titree « Resultat » ou « Resultats »)");
Exiger(descripteurs.Any(d => d.Parties.Any(s => s.Titre == "Résultat par affaire")),
    "une section qui nomme ce qu'elle porte (« Resultat par affaire ») reste admise");
// Le compte par operation du menu : ce que l'utilisateur voit, operation par operation.
foreach (var operation in MenuAccueil.Moments)
    Note($"operation {operation.Titre} : {descripteurs.Count(d => MenuAccueil.VerbeDe(d.Code)?.Titre == operation.Titre)} ecran(s) generique(s)");

var bilan = $"{descripteurs.Count} ecrans generiques, {codesMenu.Count(c => casAiguillage.Contains(c))} entrees portees par un ecran, {tolerees} tolerees (exceptions nommees)";
if (echecs.Count == 0)
{
    Console.WriteLine("VERT : aucune entree du menu sans ecran hors exceptions, descripteurs sains. " + bilan);
    return 0;
}
Console.WriteLine($"ROUGE : {echecs.Count} regle(s) non tenue(s). " + bilan);
foreach (var e in echecs) Console.WriteLine("  - " + e);
return 1;
