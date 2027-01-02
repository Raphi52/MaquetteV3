using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using RigV3Desktop;
using RigV3Desktop.Pont;
using RigV3Desktop.Pont.EcransGeneres;
using RigV3.Contrats.EcransGeneres;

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
// Les ecrans que seule la recherche ouvrait sont retires de la V3 le 03/12/2026 (MenuAccueil.Retires) : servis ou ecartes par
// decision ecrite, les procedures restent couvertes.
Exiger(codesAtteignables.Count + MenuAccueil.Retires.Count >= 150 && !codesAtteignables.Any(MenuAccueil.Retires.Contains),
    $"les operations et les autres chemins exposent les procedures, le reste est retire par decision ({codesAtteignables.Count} codes : {codesMenu.Count} dans " +
    $"{operations.Count} operations, {horsOperations.Count} hors operation ; {MenuAccueil.Retires.Count} retires)");
Exiger(operations.Count >= 8 && operations.All(m => m.Sous is [{ Titre: "" }]),
    $"{operations.Count} operations du terrain au menu, une liste chacune, {codesMenu.Count} ecrans");
var codesReunis = MenuAccueil.Toutes.Select(e => e.Code).Where(c => c.StartsWith("SYNTHESE_", StringComparison.Ordinal) || c == "PROC_CREANCE").ToList();
Exiger(codesReunis.Count == 0,
    "aucun ecran reuni par geste ne reste (SYNTHESE_*, l'ecran des creances PROC_CREANCE) : retires avec le catalogue"
    + (codesReunis.Count == 0 ? "" : $" ({string.Join(", ", codesReunis)})"));

// L'aiguillage monte le descripteur par sa branche par defaut, et seulement la ; ouvert par le geste d'un autre ecran (lot 19 du
// plan-0b5d53ce : ResultatGeste.Ouvrir, « Envoyer au VGED »), il est remonte a neuf par la cle de l'ouverture et recoit sa fiche ; ouvert
// par une entree du menu a groupe (plan-2e5c5f29, lot 1 : EntreeMenu.Groupe), par la cle de ce groupe, et il recoit le groupe ; ouvert depuis
// un dossier (conv-3132, « Toutes les actions »), par la cle de ce dossier, et il le recoit.
Exiger(aiguillage.Contains("import { EcranGenere } from '../ecrans/EcranGenere'")
       && aiguillage.Contains("if (ecran.descripteur)")
       && aiguillage.Contains("return <EcranGenere key={`${ecran.ouverture ? `${proc.code}#${ecran.ouverture.numero}` : proc.code}${ecran.groupe ? `@${ecran.groupe.numero}` : ''}${cle ? `=${cle}` : ''}`}")
       && aiguillage.Contains("descripteur={ecran.descripteur}")
       && aiguillage.Contains("ouverture={ecran.ouverture ?? null}")
       && aiguillage.Contains("groupe={ecran.groupe?.groupe ?? null} dossier={dossier}")
       && aiguillage.Contains("const dossier = ecran.dossier?.vise === false ? null : ecran.dossier")
       && aiguillage.Contains("ouvrir={(o) => plan('ouvrirEcran', o)}"),
    "l'aiguillage monte EcranGenere avec le descripteur porte par la procedure, la fiche de son ouverture, le groupe de son entree et le dossier d'ou il vient");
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

// LE MENU EN ACCORDEON (03/12/2026, conv-2312) : chaque operation se deplie sur ses ecrans, chacun s'ouvre dans SON onglet.
// L'ecran « DCA » qui les reunissait en sous-onglets (02/12/2026) est retire.
// Un ecran est dans une seule operation SANS groupe : son entree sans groupe le nomme et donne sa pastille quand il est ouvert d'ailleurs.
// Ses autres entrees (plan-2e5c5f29, lot 1 : « Ordonnances du juge-commissaire ») l'ouvrent sur un GROUPE de son descripteur, chacune le sien
// dans son operation -- un groupe inconnu ouvrirait une liste vide.
var dansDeux = operations.SelectMany(m => m.Ecrans).Where(e => e.Groupe is null).GroupBy(e => e.Code).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
Exiger(dansDeux.Count == 0, "un ecran est dans une seule operation sans groupe (sa pastille d'onglet est celle de son operation)"
    + (dansDeux.Count == 0 ? "" : $" (deux operations : {string.Join(", ", dansDeux)})"));
var groupesFaux = operations.SelectMany(m => m.Ecrans.Where(e => e.Groupe is not null).Select(e => (m.Titre, Entree: e)))
    .Where(x => CatalogueGenere.Descripteur(x.Entree.Code) is not { } d || !d.Groupes.Contains(x.Entree.Groupe!)
                || !operations.Any(m => m.Ecrans.Any(e => e.Code == x.Entree.Code && e.Groupe is null)))
    .Select(x => $"{x.Titre} › {x.Entree.Libelle} ({x.Entree.Code}, « {x.Entree.Groupe} »)").ToList();
Exiger(groupesFaux.Count == 0 && operations.Any(m => m.Ecrans.Any(e => e.Groupe is not null)),
    "une entree a groupe ouvre un ecran genere sur un groupe de son descripteur, et l'ecran a son entree sans groupe"
    + (groupesFaux.Count == 0 ? "" : $" (fautives : {string.Join(" ; ", groupesFaux)})"));
Exiger(MenuAccueil.VerbeDe("PROC_MJUD")?.Titre == "Affaires" && MenuAccueil.Toutes.First(e => e.Code == "PROC_MJUD").Groupe is null,
    "un ecran que plusieurs operations rangent prend, ouvert d'ailleurs, le nom et la pastille de son entree sans groupe (« Modifier une instance », Affaires)");
// La liste des ecrans de Jarvitel (outil « ecrans ») nomme l'ecran par la meme entree, et garde toutes ses operations.
var mjudJarvitel = OutilsJarvitelBase.TousLesEcrans().SingleOrDefault(e => e.Code == "PROC_MJUD");
// Lot 3 du plan-2e5c5f29 : « Procédures collectives » ouvre desormais l'ecran par lot PROC_ORDOJC a la place ; « Injonctions de payer » garde son entree.
Exiger(mjudJarvitel is { Titre: "Modifier une instance", Operations: ["Affaires", ..] } && mjudJarvitel.Operations.Contains("Injonctions de payer"),
    $"Jarvitel nomme PROC_MJUD par son entree sans groupe (« {mjudJarvitel?.Titre} » ; operations {string.Join(", ", mjudJarvitel?.Operations ?? [])})");
Exiger(MenuAccueil.VerbeDe("PROC_MMA")?.Titre == "Endettement" && MenuAccueil.VerbeDe("PROC_DCA_RELANCE")?.Titre == "DCA"
       && !MenuAccueil.Toutes.Any(e => e.Code.StartsWith("OPERATION_", StringComparison.Ordinal)),
    "un ecran porte la pastille de son operation, et aucune operation n'a plus d'ecran a elle (OPERATION_*)");
Exiger(!File.Exists(Path.Combine(racine, "web", "src", "ecrans", "EcranOnglets.tsx")) && !aiguillage.Contains("reunis")
       && !planTravailVue.Contains("Reunis"),
    "plus de barre de sous-onglets sous les onglets du haut : EcranOnglets et la vue des ecrans reunis sont retires");
string[] endettement = [DomaineGed.Endettement];

foreach (var d in descripteurs)
{
    var defauts = new List<string>();
    // Un ecran ecrit que l'utilisateur a fait retirer du menu (MenuAccueil.Retires : « Comptes des agents », lot 26) n'a pas de libelle a comparer ; ni au menu ni retire, il est introuvable.
    if (!libelleDuCode.TryGetValue(d.Code, out var libelle)) { if (!MenuAccueil.Retires.Contains(d.Code)) defauts.Add("son code n'est ni une entree du menu ni un ecran retire (MenuAccueil.Retires)"); }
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

// Les ecrans de l'ancien verbe OUVRIR (creer une affaire, enregistrer un depot). PROC_CJUDINFOG a quitte le menu (voir DomaineOuvrir) ;
// PROC_NF, PROC_JOIN et PROC_CORDJRCS sont retires de la V3 le 03/12/2026 (Pont/MenuAccueil.cs, Retires).
var ouvrir = new[] { "PROC_XAFF", "PROC_NPC", "PROC_IPE", "PROC_MESIN", "PROC_DAS", "PROC_DEP", "PROC_DEPPCM", "PROC_DASBEN" };
Exiger(ouvrir.All(parCode.ContainsKey),
    $"les huit ecrans pour creer une affaire ou enregistrer un depot sont generiques ({ouvrir.Count(parCode.ContainsKey)}/{ouvrir.Length})");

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

// ============================================================ 7. CHAQUE ECRAN DANS SON ONGLET, LE MENU EN ACCORDEON

// Le chemin de l'utilisateur, joue sur la session comme la page le remonte (SessionPlanTravail.Agir) : un ecran range dans une
// operation, cherche par son nom ou deplie au menu, s'ouvre dans SON onglet. Bac a sable : JAMAIS l'etat reel de l'utilisateur.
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
    Exiger(Proc() is { Code: "PROC_DCA_RELANCE", Ecran.Descripteur.Code: "PROC_DCA_RELANCE" },
        $"« Relances comptes annuels » cherchee s'ouvre dans son propre onglet, avec son ecran ({Proc()?.Code})");
    Agir("ouvrirCode", "PROC_DCA_INJ");
    Exiger(Proc() is { Code: "PROC_DCA_INJ" } && session.Vue().Onglets?.Count(o => o.Code is "PROC_DCA_RELANCE" or "PROC_DCA_INJ") == 2
           && session.Vue().Onglets!.Where(o => o.Code.StartsWith("PROC_DCA_", StringComparison.Ordinal)).All(o => o.Verbe?.Titre == "DCA"),
        "deux ecrans de « DCA » font deux onglets du haut, chacun a la pastille de l'operation");

    // L'ACCORDEON : la tete de l'operation la deplie, ses ecrans apparaissent, un clic sur l'un l'ouvre dans son onglet.
    void Accueil(string geste, object? valeur = null) => session.SurGesteAccueil(new GesteIle(geste, JsonSerializer.SerializeToElement(valeur)));
    MomentVue? Moment(string titre) => session.Vue().Accueil?.Menu.Moments.FirstOrDefault(m => m.Titre == titre);
    var dca = operations.First(m => m.Titre == "DCA");
    Exiger(Moment("DCA") is { Ouvert: false, Ecrans: [], Actif: true }, "repliee, « DCA » ne montre aucun ecran, mais sa tete dit qu'un des siens est montre");
    Accueil("moment", "DCA");
    Exiger(Moment("DCA") is { Ouvert: true } m1 && m1.Ecrans.Select(e => e.Code).SequenceEqual(dca.Ecrans.Select(e => e.Code))
           && m1.Ecrans.Single(e => e.Actif).Code == "PROC_DCA_INJ",
        $"depliee, « DCA » montre ses {dca.Ecrans.Length} ecrans dans l'ordre du menu, l'ecran montre marque ({string.Join(", ", Moment("DCA")?.Ecrans.Select(e => e.Libelle) ?? [])})");
    Accueil("ouvrir", "PROC_DCA");
    Exiger(Proc() is { Code: "PROC_DCA" } && Moment("DCA")!.Ecrans.Single(e => e.Actif).Code == "PROC_DCA",
        $"un clic sur « Comptes annuels » l'ouvre dans son onglet ({Proc()?.Code})");
    Accueil("moment", "DCA");
    Exiger(Moment("DCA") is { Ouvert: false, Ecrans: [] }, "un second clic sur la tete replie « DCA »");
    // Menu reduit sur le rail : le clic sur une pastille deploie le menu ET l'operation.
    Accueil("menu");
    Accueil("moment", "DCA");
    Exiger(session.Vue().Accueil is { MenuReduit: false } && Moment("DCA") is { Ouvert: true },
        "sur le rail, un clic sur la pastille deploie le menu et l'operation");

    // Le metier : l'endettement ne voit, dans « DCA », que les relances et les injonctions, et ne voit pas « Audiences ».
    session.SurGesteAccueil(new GesteIle("login", JsonSerializer.SerializeToElement("mdupuis")));
    var ecransEndettement = Moment("DCA")?.Ecrans.Select(e => e.Code).ToArray() ?? [];
    Exiger(ecransEndettement.SequenceEqual(dca.Ecrans.Select(e => e.Code).Where(c => PerimetreProfil.Visible(c, endettement)))
           && ecransEndettement.Length is > 0 && ecransEndettement.Length < dca.Ecrans.Length && Moment("Audiences") is null,
        $"l'agent de l'endettement ne voit dans « DCA » que les ecrans de son metier ({string.Join(", ", ecransEndettement)}), et pas « Audiences »");
    session.SurGesteAccueil(new GesteIle("login", JsonSerializer.SerializeToElement(JeuDemo.Comptes[0].Login)));

    // UN GESTE OUVRE UN AUTRE ECRAN (lot 19 du plan-0b5d53ce : ResultatGeste.Ouvrir, « Envoyer au VGED ») : la page le demande par
    // « ouvrirEcran » ; l'onglet de l'ecran s'ouvre et sa vue porte la fiche a ouvrir (groupe, id, nom), avec un numero neuf a chaque
    // ouverture (l'ecran est remonte a neuf). Jumeaux : un code sans descripteur, ou une fiche sans identifiant, n'ouvre rien ; un ecran
    // ouvert d'ailleurs n'a pas d'ouverture.
    var versLaFiche = new { code = "PROC_VDOSSIER", groupe = "Dossier RCS", id = "D-100101", nom = "Dossier 2020 B 10101" };
    Agir("ouvrirEcran", versLaFiche);
    var premiere = Proc()?.Ecran.Ouverture;
    Exiger(Proc() is { Code: "PROC_VDOSSIER", Ecran.Descripteur.Code: "PROC_VDOSSIER" }
           && premiere is { Groupe: "Dossier RCS", Id: "D-100101", Nom: "Dossier 2020 B 10101" }
           && session.Vue().Onglets?.Any(o => o.Code == "PROC_VDOSSIER") == true,
        $"« ouvrirEcran » ouvre l'onglet « Dossier RCS » sur la fiche D-100101 ({Proc()?.Code}, fiche « {premiere?.Id} »)");
    Agir("ouvrirEcran", versLaFiche);
    Exiger(Proc()?.Ecran.Ouverture is { Id: "D-100101" } seconde && seconde.Numero > premiere!.Numero,
        "rouvert par un autre geste sur la meme fiche, l'ecran recoit une ouverture neuve (il repart de sa fiche)");
    Agir("ouvrirCode", "PROC_MMA");
    Agir("ouvrirEcran", new { code = "PROC_INCONNU_LOT19", groupe = "X", id = "1", nom = "X" });
    Exiger(Proc() is { Code: "PROC_MMA", Ecran.Ouverture: null },
        $"jumeau : un code sans descripteur n'ouvre rien, et un ecran ouvert par son code n'a pas d'ouverture ({Proc()?.Code})");
    Agir("ouvrirEcran", new { code = "PROC_VDOSSIER", groupe = "Dossier RCS", id = "", nom = "Dossier" });
    Exiger(Proc() is { Code: "PROC_MMA" }, $"jumeau : une fiche sans identifiant n'ouvre rien ({Proc()?.Code})");

    // UNE ENTREE A GROUPE (plan-2e5c5f29, lot 1 ; EntreeMenu.Groupe) : « Ordonnances d'injonction de payer » d'« Injonctions de payer » ouvre
    // « Modifier une instance » filtre sur « Injonctions de payer », sous son libelle et la pastille de son operation, et seule elle s'allume au
    // menu. Rouverte par la meme entree, l'ecran garde son etat (meme numero) ; par une autre entree a groupe, il repart sur l'autre groupe.
    // Jumeaux : ouvert d'ailleurs (son code) ou par son entree sans groupe, l'ecran entier, « Modifier une instance », pastille « Affaires ».
    // Lot 3 du plan-2e5c5f29 : « Ordonnances du juge-commissaire » de « Procédures collectives », premiere entree a groupe de ce controle, ouvre
    // desormais l'ecran par lot PROC_ORDOJC (huit ecrans au plus, il prend sa place) : le controle passe sur l'injonction de payer, et l'entree
    // du juge-commissaire est controlee sur son nouvel ecran (ci-dessous).
    string? Onglet(string champ) => session.Vue().Onglets?.SingleOrDefault(o => o.Code == "PROC_MJUD") is { } o
        ? champ == "libelle" ? o.Libelle : o.Verbe?.Titre : null;
    Accueil("moment", "Injonctions de payer");
    Accueil("ouvrir", new { code = "PROC_MJUD", operation = "Injonctions de payer" });
    var groupeIp = Proc()?.Ecran.Groupe;
    Exiger(Proc() is { Code: "PROC_MJUD", Ecran.Descripteur.Code: "PROC_MJUD" } && groupeIp is { Groupe: "Injonctions de payer" }
           && Onglet("libelle") == "Ordonnances d'injonction de payer" && Onglet("verbe") == "Injonctions de payer"
           && Moment("Injonctions de payer")!.Ecrans.SingleOrDefault(e => e.Actif) is { Libelle: "Ordonnances d'injonction de payer", Groupe: "Injonctions de payer" }
           && Moment("Affaires") is { Actif: false } && Moment("DCA") is { Actif: false },
        $"« Ordonnances d'injonction de payer » ouvre « Modifier une instance » sur « {groupeIp?.Groupe} », onglet « {Onglet("libelle")} », pastille « {Onglet("verbe")} »");
    Accueil("ouvrir", new { code = "PROC_MJUD", operation = "Injonctions de payer" });
    Exiger(Proc()?.Ecran.Groupe is { } memeIp && memeIp == groupeIp, "rouverte par la meme entree, l'ecran garde son etat (meme groupe, meme numero)");
    Accueil("ouvrir", new { code = "PROC_MJUD", operation = "DCA" });
    Exiger(Proc()?.Ecran.Groupe is { Groupe: "Ordonnances présidentielles" } op && op.Numero > groupeIp!.Numero
           && Onglet("libelle") == "Ordonnances présidentielles" && Onglet("verbe") == "DCA",
        $"« Ordonnances présidentielles » du DCA repart sur son groupe, pastille « {Onglet("verbe")} »");
    Agir("ouvrirCode", "PROC_MJUD");
    Exiger(Proc() is { Code: "PROC_MJUD", Ecran.Groupe: null } && Onglet("libelle") == "Modifier une instance" && Onglet("verbe") == "Affaires",
        $"jumeau : ouvert d'ailleurs (son code), l'ecran entier, « {Onglet("libelle")} », pastille « {Onglet("verbe")} » (pas le DCA)");
    Accueil("ouvrir", new { code = "PROC_MJUD", operation = "Injonctions de payer" });
    Accueil("ouvrir", new { code = "PROC_MJUD", operation = "Affaires" });
    Exiger(Proc() is { Code: "PROC_MJUD", Ecran.Groupe: null } && Onglet("libelle") == "Modifier une instance" && Onglet("verbe") == "Affaires"
           && Moment("Injonctions de payer") is { Actif: false },
        "jumeau : son entree sans groupe (« Affaires ») l'ouvre entier, et « Injonctions de payer » ne s'allume plus");
    // « Ordonnances du juge-commissaire » de « Procédures collectives » ouvre l'ecran par lot (lot 3 du plan-2e5c5f29), sous la pastille de son
    // operation, et seule elle s'allume au menu.
    Accueil("moment", "Procédures collectives");
    Accueil("ouvrir", new { code = "PROC_ORDOJC", operation = "Procédures collectives" });
    var ongletJc = session.Vue().Onglets?.SingleOrDefault(o => o.Code == "PROC_ORDOJC");
    Exiger(Proc() is { Code: "PROC_ORDOJC", Ecran.Descripteur.Code: "PROC_ORDOJC", Ecran.Groupe: null }
           && ongletJc is { Libelle: "Ordonnances du juge-commissaire", Verbe.Titre: "Procédures collectives" }
           && Moment("Procédures collectives")!.Ecrans.SingleOrDefault(e => e.Actif) is { Libelle: "Ordonnances du juge-commissaire", Groupe: null },
        $"« Ordonnances du juge-commissaire » ouvre l'ecran par lot PROC_ORDOJC ({Proc()?.Code}), onglet « {ongletJc?.Libelle} », pastille « {ongletJc?.Verbe?.Titre} »");

    // Un ecran genere s'ouvre seul, par son code ou par la recherche.
    Agir("ouvrirCode", "PROC_MMA");
    Exiger(Proc() is { Code: "PROC_MMA", Ecran.Descripteur.Code: "PROC_MMA" },
        $"« Mentions en marge » ouvert par son code montre son propre ecran ({Proc()?.Code})");
    Agir("paletteOuvrir");
    Agir("paletteTexte", "Diligences RCS");
    Agir("paletteAller", new { nature = "ecran", cle = "PROC_MDIL" });
    Exiger(Proc() is { Code: "PROC_MDIL" },
        $"« Diligences RCS » cherche ouvre son propre ecran ({Proc()?.Code})");

    // La fiche des touches (Pont/EcranCorrespondances.cs, EcranV3De) : une touche s'essaie dans l'ecran de sa procedure, et
    // l'aide « ? » de cet ecran la montre.
    var touchePreparation = EcranCorrespondances.Fiche.FirstOrDefault(l => l.EcranV2 == "Préparation d'audience");
    Exiger(touchePreparation is { EcranV3: "PROC_PREAUD" } && EcranCorrespondances.DeLEcran("PROC_PREAUD").Contains(touchePreparation),
        $"la touche de « Préparation d'audience » s'essaie dans SON ecran, et l'aide « ? » de l'ecran la montre (ecran {touchePreparation?.EcranV3 ?? "aucun"})");
    Agir("ouvrirCode", touchePreparation?.EcranV3);
    Exiger(Proc() is { Code: "PROC_PREAUD" }, $"« Essayer » la touche de la preparation d'audience ouvre son ecran ({Proc()?.Code})");
    Exiger(EcranCorrespondances.EcranV3De("PROC_FCLIENT") == "PROC_FCLIENT",
        $"une procedure hors operation s'essaie dans son propre ecran (PROC_FCLIENT : {EcranCorrespondances.EcranV3De("PROC_FCLIENT")})");
    // Un ecran retire de la V3 le 03/12/2026 : ses touches sont « supprimees », avec la raison, et ne s'essaient nulle part. (L'exemple
    // etait le « Journal de caisse », remis au menu par le lot 22 du plan-0b5d53ce le 09/12/2026 : les « Rejets des Kbis XML » restent retires.)
    var toucheCaisse = EcranCorrespondances.Fiche.FirstOrDefault(l => l.EcranV2 == "Rejets des Kbis XML");
    Exiger(toucheCaisse is { EcranV3: null, Statut: StatutsCorrespondance.Supprimee, Explication: EcranCorrespondances.RaisonRetire },
        $"la touche des « Rejets des Kbis XML », ecran retire, est supprimee avec sa raison ({toucheCaisse?.Statut} : {toucheCaisse?.Explication})");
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
    return s.Titre is "Filtres" or "Recherche" || (s.Obligatoire && saisis.Count > 0 && saisis.All(d.Criteres.Contains));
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
    // Les etats de « Tout cocher » (plan-9ec7f16d : PROC_RSURV laisse les « À vérifier » decoches) : une File seule les lit, chacun est un de ses etats.
    if (d.EtatsToutCocher.Length > 0 && d.Forme != FormeEcran.File)
        defauts.Add($"etats de « Tout cocher » sur une forme {d.Forme} : seule une File les lit");
    foreach (var e in d.EtatsToutCocher.Where(e => d.Etats.All(x => x.Code != e)))
        defauts.Add($"etat « {e} » de « Tout cocher » absent des etats de l'ecran");
    // Une étape dont chaque champ vide a sa valeur d'office ne se dit pas obligatoire : la page refusait l'ordonnance laissée au type du code affaire (lot 34 du plan-9ec7f16d).
    foreach (var m in d.Marches.Where(m => m.Obligatoire && m.Consigne.Contains("Type vide : celui du code affaire", StringComparison.Ordinal)))
        defauts.Add($"etape « {m.Titre} » obligatoire alors que sa consigne admet le type vide");
    // Le champ dont la valeur commune coche les lignes suivantes (PROC_ORDOSIGN : la date de decision) est une saisie de la ligne, que seule une File montre.
    if (d.CocherSuivantesDeMeme.Length > 0 && (d.Forme != FormeEcran.File || d.SaisiesDeLigne.All(c => c.Libelle != d.CocherSuivantesDeMeme)))
        defauts.Add($"« {d.CocherSuivantesDeMeme} » coche les lignes suivantes sans etre une saisie de ligne d'une File");
    // Les groupes qu'un geste declare (lot 6 du plan-2e5c5f29 : « Facturer les ordonnances » ne vise que les ordonnances a facturer) : une
    // File seule les lit (FormeFile.tsx) ; chaque geste nomme est un geste de l'ecran, chaque groupe un de ses groupes -- sinon le geste
    // resterait grise sur toutes les lignes.
    if (d.GroupesGestes.Count > 0 && d.Forme != FormeEcran.File)
        defauts.Add($"groupes declares par geste sur une forme {d.Forme} : seule une File les lit");
    foreach (var (g, groupes) in d.GroupesGestes)
    {
        if (!d.Gestes.Contains(g)) defauts.Add($"groupes declares du geste « {g} », absent des gestes de l'ecran");
        if (groupes.Length == 0) defauts.Add($"le geste « {g} » declare une liste de groupes vide : aucune ligne ne se cocherait");
        foreach (var x in groupes.Where(x => !d.Groupes.Contains(x)))
            defauts.Add($"groupe « {x} » du geste « {g} » absent des groupes de l'ecran");
    }
    // Les questions de RIG v2 avant un geste (lot 6 du plan « Copie de dev de RIG v3 enrichie » : « Annuler » un travail d'impression,
    // « Vider » une file PaperCut) : une File les pose (FormeFile.tsx), une Fiche depuis le 01/01/2027 (FormeFiche.tsx), et un Etat depuis le lot 16 du plan-0b5d53ce (FormeEtat.tsx : les
    // favoris de « Requêtes métier ») ; chacune vise un geste de l'ecran, et ne cite que « {lignes} » ou une saisie de l'action -- une
    // autre cle ne se remplirait jamais et la question ne se poserait pas.
    if (d.Confirmations.Count > 0 && d.Forme is not (FormeEcran.File or FormeEcran.Etat or FormeEcran.Fiche))
        defauts.Add($"questions declarees par geste sur une forme {d.Forme} : seules une File, un Etat et une Fiche les posent");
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
    // Le champ dont la valeur montre ou exige des etapes (RegleSelon) : un champ de l'ecran, sinon aucune regle ne s'appliquerait jamais.
    if (d.RegleSelon is { } selon && !d.Marches.Any(s => s.Champs.Any(c => $"{s.Titre} › {c.Libelle}" == selon)))
        defauts.Add($"la regle de saisie depend de « {selon} », pas un champ de l'ecran");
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
        case FormeEcran.File or FormeEcran.Consultation or FormeEcran.Fiche or FormeEcran.Operation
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
    // Une liste a ses valeurs, ecrites ici ou lues dans la base du greffe (ListeDeCodes : les actes qui radient, les motifs) ; un autre champ n'en a pas.
    foreach (var c in d.Colonnes.Concat(d.Parametres).Concat(d.Parties.Concat(d.Resultat).SelectMany(s => s.Champs)))
        if (c.Type == TypeChamp.Liste ? c.Options.Length == 0 && string.IsNullOrEmpty(c.ListeDeCodes) : c.Options.Length > 0)
            defauts.Add($"le champ « {c.Libelle} » : une liste a ses valeurs, et seule une liste en a");
    if (defauts.Count == 0)
        Exiger(true, $"{d.Code} : forme {d.Forme}");
    foreach (var defaut in defauts) Exiger(false, $"{d.Code} : {defaut}");
}

// Les ecrans de la reception du lot (critere du chef) : chacun a la forme de sa fonction.
string[] corrigerUneAffaire = ["PROC_MJUD", "PROC_MPC"];
Exiger(corrigerUneAffaire.All(c => parCode.GetValueOrDefault(c) is { Forme: FormeEcran.Fiche } fiche
           && fiche.Sections.SelectMany(s => s.Champs).Any(ch => ch.Type is TypeChamp.Texte or TypeChamp.Date or TypeChamp.Liste or TypeChamp.Case)),
    "corriger une affaire judiciaire (instance, PC) : des Fiches, chacune a des champs editables");
string[] relances = ["PROC_DCA_RELANCE", "PROC_DCA_INJ", "PROC_DBE_RELANCE", "PROC_DBE_INJ", "PROC_SRBE_RAPPEL"];
Exiger(relances.All(c => parCode.GetValueOrDefault(c) is { Forme: FormeEcran.File }),
    "les relances et les injonctions (comptes annuels, beneficiaires, RBE) sont des Files de travail");
// Les deux formes tranchees par le chef apres le controle final du lot 1 (25/11/2026), d'apres leur fiche RIG v2 :
// « Mesure provisoire » modifie une mesure qui EXISTE (proc_mesin.md:19, :177, :211).
Exiger(parCode.GetValueOrDefault("PROC_MESIN") is { Forme: FormeEcran.Fiche, Marches.Length: 0 } mesin
       && mesin.Sections.SelectMany(s => s.Champs).Any(c => c.Type != TypeChamp.Tableau),
    "« Mesure provisoire » est une Fiche (modifier une mesure existante) : des champs editables, aucune etape");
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
        // Une DECISION (« Réclamation ou refus › Décision » remplie) n'exige rien avant l'envoi d'une Saisie (FormeSaisie.tsx, lot 11 du
        // plan-0b5d53ce) : RIG v2 reclame, refuse ou met en attente a toute etape ; l'ecrivain met en rouge ce qui lui manque.
        if (typeEcran == "Creer" && saisies.Contains("Réclamation ou refus › Décision")) manque.Clear();
        // fix-ok: mesure le 04/12/2026 (lot 25, msg-c2e4667a du chef) -- la scene 13 de PROC_NPC.gestes (notification refusee, sans nom de
        // l'affaire) etait comptee « bloquee a l'ecran » alors que FormeSaisie.tsx (decisionPrise) l'envoie. REFUSER une notification CFEC
        // (« Notification CFEC › Décision » = Refuser, et elle seule : PROC_NPC.cs:158-164, DoValider → Refuser sans valider l'etape)
        // n'exige rien avant l'envoi ; toute autre decision garde ses champs exiges (jumeaux : blocs 25-26 de PROC_NPC.gestes).
        var refusNotification = lignesBloc.Any(l => l.StartsWith("valeur:", StringComparison.Ordinal)
            && l["valeur:".Length..].Split(" = ", 2) is [var cle, var valeur] && cle.Trim() == "Notification CFEC › Décision" && valeur.Trim() == "Refuser");
        if (typeEcran == "Creer" && refusNotification) manque.Clear();
        // fix-ok: mesure le 04/12/2026 (lot 11, 3e reprise) -- le bloc 21 de PROC_IMMAT.gestes (D2611001013 sur son seul numero et le client)
        // etait compte « bloque a l'ecran » alors que SaisieParLot.tsx l'envoie (test « deux demandes de l'INPI validées d'un coup », vert).
        // Une ligne PAR LOT qui porte son objet repris (DescripteurEcran.RepriseParLigne : la demande recue de l'INPI) part sans les champs
        // exiges (SaisieParLot.tsx, reprend ; lot 11 du plan-0b5d53ce) : l'ecrivain prend ceux de l'objet, et met en rouge ce qui lui manque.
        if (typeEcran == "Creer" && d.ParLot && d.RepriseParLigne is { } reprise && saisies.Contains(reprise)) manque.Clear();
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
    Exiger(source.Contains("useErreurs()") && source.Contains("ref={rouges.racine}")
           // La Fiche y ajoute les choix a trancher apres une reprise (entreTemps.tsx, conv-3074) : les erreurs du geste restent transmises.
           && (source.Contains("erreurs={rouges.erreurs}") || source.Contains("erreurs={{ ...rouges.erreurs")),
        $"la forme {forme} met ses erreurs en rouge sur les champs (et les lignes) et amene l'agent a la premiere (useErreurs)");
}
Exiger(formesCommun.Contains("'aria-invalid': true") && formesCommun.Contains("'EcranGenere.Verifier'") && formesCommun.Contains("controlesPasses"),
    "le socle des formes marque un champ en erreur (aria-invalid, son message dessous) et sait « Vérifier » sans rien ecrire");
var blocRouge = cssGenere[Math.Max(0, cssGenere.IndexOf("LES CHAMPS EN ROUGE", StringComparison.Ordinal))..];
Exiger(cssGenere.Contains("LES CHAMPS EN ROUGE") && blocRouge.Contains("var(--rig-erreur)") && !Regex.IsMatch(blocRouge, @"#[0-9a-fA-F]{3,8}\b|rgba?\("),
    "le rouge des champs, sections et lignes est la variable du theme --rig-erreur (rig-ecrans-generes.css), aucune couleur en dur");

// « Suivi des injonctions de payer » (PROC_IPSUIVI) saisit les dates des actes d'UNE injonction de payer, retrouvee par son « N° IP »
// (OPE_IPSUIVI.Designer.cs:389) : le Detail OPE fait foi (proc_ipsuivi.md:161), role reel :173. Le haut de la fiche (dix
// etats, prise en charge, cloture) n'existe pas dans le code : rangee en File d'apres lui, elle est une Fiche (controle
// final du lot 1, 25/11/2026).
Exiger(parCode.GetValueOrDefault("PROC_IPSUIVI") is { Forme: FormeEcran.Fiche, Marches.Length: 0, Criteres: ["N° IP"] } ipsuivi
       && ipsuivi.Sections.SelectMany(s => s.Champs).Count(c => c.Type == TypeChamp.Date) >= 5,
    "« Suivi des injonctions de payer » est une Fiche sur UNE injonction de payer (son N° IP) : les dates des actes, aucune etape");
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
// 10. LE MODE PAR LOT (03/12/2026, lot 2 du plan-0b5d53ce) : une Saisie se fait aussi par lot, sauf si son descripteur le refuse. Ses
// champs PAR LIGNE (ChampsParLigne, sinon la premiere etape) sont des champs SAISISSABLES de ses etapes : une cle fausse ferait une
// colonne que l'ecrivain ne lit pas. Hors d'une Saisie, aucun champ par ligne (rien ne les montrerait). L'ecran Saisie offre le mode
// (FormeSaisie.tsx monte SaisieParLot), qui envoie le lot au pont (EcranGenere.Lot).
var saisiesParLot = descripteurs.Where(d => d.Forme == FormeEcran.Saisie && d.ParLot).ToList();
foreach (var d in descripteurs)
{
    var saisissables = d.Marches.SelectMany(m => m.Champs.Where(c => c.Type != TypeChamp.Tableau).Select(c => (Cle: $"{m.Titre} › {c.Libelle}", Etape: m))).ToList();
    var parLigne = d.ChampsParLigne.Length > 0
        ? d.ChampsParLigne
        : [.. saisissables.Where(x => x.Etape == d.Marches.FirstOrDefault()).Select(x => x.Cle)];
    if (d.Forme != FormeEcran.Saisie)
        Exiger(d.ChampsParLigne.Length == 0, $"{d.Code} : champs par ligne sur une forme {d.Forme} (seule une Saisie se fait par lot)");
    else if (d.ParLot)
        Exiger(parLigne.Length > 0 && parLigne.All(cle => saisissables.Any(x => x.Cle == cle)),
            $"{d.Code} : par lot, ses champs par ligne sont des champs saisissables de ses etapes ({string.Join(", ", parLigne)})");
    // Le champ de REPRISE (lot 11 du plan-0b5d53ce) : un champ par ligne d'une Saisie par lot, sinon il ne designerait rien.
    if (d.RepriseParLigne is { } reprise)
        Exiger(d.Forme == FormeEcran.Saisie && d.ParLot && parLigne.Contains(reprise),
            $"{d.Code} : le champ de reprise « {reprise} » est un champ par ligne d'une Saisie par lot ({string.Join(", ", parLigne)})");
}
Exiger(descripteurs.Any(d => d.Code == "PROC_IMMAT" && d.RepriseParLigne == "Demande reçue › N° de la demande"),
    "PROC_IMMAT : par lot, une ligne qui porte sa demande reçue la reprend (RepriseParLigne)");
// La reprise d'une personne morale (lot 35, 09/12/2026) : une reprise par DOSSIER. Sans ChampsParLigne, le lot ne prenait que la 1re etape
// (la demande) et rendait le dossier COMMUN au lot : trois dossiers sans demande ne pouvaient pas partir ensemble (mesure a l'ecran).
Exiger(descripteurs.Any(d => d.Code == "PROC_REPRIPM" && d.ChampsParLigne.Contains("Demande reçue › N° de la demande")
                             && d.ChampsParLigne.Contains("Dossier RCS › Numéro de gestion")),
    "PROC_REPRIPM : par lot, chaque ligne porte sa demande reçue OU son dossier (le dossier n'est jamais commun au lot)");
// Une reprise UNITAIRE depuis une demande reçue (bloc 1 de PROC_REPRIPM.gestes : la demande seule) : l'exception RepriseParLigne du controle
// des gestes bloques a l'ecran (plus bas) ne couvre que le mode par lot. Etape « Dossier RCS » exigee, l'ecran refusait « « Dossier RCS » est
// obligatoire » avant l'envoi (capture du 09/12/2026) ; l'ecrivain exige le dossier sans demande, son champ en rouge (refus 2 du jeu).
Exiger(descripteurs.Any(d => d.Code == "PROC_REPRIPM" && d.Marches.Any(m => m.Titre == "Demande reçue") && d.Marches.Any(m => m.Titre == "Dossier RCS")
                             && !d.Marches.Single(m => m.Titre == "Dossier RCS").Obligatoire),
    "PROC_REPRIPM : l'étape « Dossier RCS » n'est pas exigée à l'écran (une demande reçue porte son dossier ; l'écrivain l'exige sans demande)");
Exiger(saisiesParLot.Count > 0 && saisiesParLot.Any(d => d.Code == "PROC_DCA"),
    $"les {saisiesParLot.Count} Saisies se font par lot par defaut, « Comptes annuels » comprise");
var formeSaisie = Lire("web/src/ecrans/formes/FormeSaisie.tsx");
var saisieParLot = Lire("web/src/ecrans/formes/SaisieParLot.tsx");
Exiger(formeSaisie.Contains("<SaisieParLot") && formeSaisie.Contains("d.parLot") && saisieParLot.Contains("'EcranGenere.Lot'"),
    "l'ecran Saisie offre le mode « Par lot » quand son descripteur l'accepte, et envoie le lot au pont (EcranGenere.Lot)");
{
    var json = JsonSerializer.Serialize(parCode["PROC_DCA"], new JsonSerializerOptions(JsonSerializerDefaults.Web));
    Exiger(json.Contains("\"parLot\":true") && json.Contains("\"champsParLigne\":[]"),
        "le descripteur sort en JSON avec « parLot » et « champsParLigne », les noms que web/src/plan/types.ts lit");
}

// ============================================================ 10. LA REPONSE PERDUE (lot 17 du plan-5c192605, 20/12/2026)
// « Publicités en attente » → « Traiter les publicités » sur 5 lignes : captures pub-resultat.png (178 en attente, TaskCanceledException,
// « Rien n'est enregistré ») puis pub-suite.png (173 en attente). Le pont affirmait qu'aucune ecriture n'avait eu lieu alors que la reponse
// etait seulement perdue (Pont/EcranGenere.cs, EnvoyerGesteAsync). Ici un TRANSPORT LOCAL CONTROLE (ServeurPublicitesBanc, en fin de fichier)
// joue le serveur : il ecrit les publicites puis, selon le cas, repond, se tait au-dela du delai du client (30 s + 2 s par ligne), ou refuse avant d'ecrire.
// Il refuse une publicite deja traitee, comme l'ecrivain (EcrivainPublicitesEnAttente, controle 1 ; bloc 8 de
// tests/EcransGeneresBaseCheck/Jeux/Apres/PROC_EPENATTENTE.gestes sur base jetable).
{
    const string greffeBanc = "9201", codePub = "PROC_EPENATTENTE", groupePub = "Publicités à traiter";
    var cinq = Enumerable.Range(1, 5).Select(i => $"P{i:000}").ToArray();
    GesteEcran Traiter(string[] ids) => new(TypeGeste.Agir, ids, new Dictionary<string, string>()) { Nom = "Traiter les publicités" };

    // 1. Réponse perdue APRES la validation : le serveur ecrit les 5, sa reponse n'arrive pas avant le delai du client.
    var srv = new ServeurPublicitesBanc(178) { Mode = "perte" };
    var client = new ClientServeur(new Uri("http://banc-publicites/"), srv);
    var debut = DateTime.Now;
    // 0. UN GESTE EN MASSE A LE TEMPS DE FINIR (reception du lot 37 du plan-9ec7f16d, 24/12/2026) : un lot de 149 contestations de creances s'integre en 53 s, et le client
    // n'attendait que 30 s quel que soit le nombre de lignes -- « Résultat inconnu » alors que tout etait ecrit. Joue pendant l'essai 1, qui attend deja son delai.
    var srvMasse = new ServeurPublicitesBanc(178) { Mode = "lent" };
    var masse = EcranGenere.GesteAsync(new ClientServeur(new Uri("http://banc-publicites/"), srvMasse), greffeBanc, codePub, groupePub,
        Traiter([.. Enumerable.Range(1, 149).Select(i => $"P{i:000}")]));
    // Les gestes sur plusieurs lignes que d'autres ecrans envoient eux-memes (production des documents, impressions, recommandes) : meme attente.
    ClientServeur Lent() => new(new Uri("http://banc-lent/"), new ServeurLentBanc());
    int[] dix = [.. Enumerable.Range(1, 10)];
    var produits = ProductionALaValidation.ProduireAsync(Lent(), greffeBanc, dix.Select(i => new RigV3.Contrats.Socle.EditionAttenteLue(
        i, null, "", "", null!, "", "C", "", false, "", "", null!, null!, null!, null!)));
    var ailleurs = Task.WhenAll(
        EcranImpressions.AgirAsync(Lent(), greffeBanc, new GesteImpressionsVue(EcranImpressions.MettreEnFile, Lot: "L", Ids: dix)),
        EcranImpressions.AgirAsync(Lent(), greffeBanc, new GesteImpressionsVue(EcranImpressions.Liberer, Imprimante: "I", Ids: dix)),
        EcranRecommandes.RetourAsync(Lent(), greffeBanc, new RetourVue([.. dix.Select(i => $"1A{i:000}")], null, null, true)),
        EcranRecommandes.BordereauAsync(Lent(), greffeBanc, null, dix));
    var abandon = Task.Run(async () =>
    {
        var chrono = System.Diagnostics.Stopwatch.StartNew();
        try { await Lent().LireAsync<ResultatGeste>("/muet"); return -1; }
        catch (TaskCanceledException) { return chrono.Elapsed.TotalSeconds; }
    });
    var perdue = await EcranGenere.GesteAsync(client, greffeBanc, codePub, groupePub, Traiter(cinq));
    var longue = await masse;
    Exiger(longue.Fait && !longue.Avertissement && longue.Message == "149 publicités traitées." && srvMasse is { Envois: 1, Ecritures: 1 },
        $"un geste sur 149 lignes qui repond apres 33 s rend son vrai resultat (« {longue.Message} »)");
    string[] rendus = [await produits ?? "", .. (await ailleurs).Select(r => r.Message)];
    Exiger(rendus.Length == 5 && rendus.All(m => m == ServeurLentBanc.Reponse),
        $"production, mise en file, liberation, retour et bordereau sur 10 lignes : la reponse apres 33 s arrive ({string.Join(" | ", rendus)})");
    Note($"reponse perdue : {srv.Envois} envoi, {srv.Ecritures} ecriture, {srv.EnAttente} en attente, {(DateTime.Now - debut).TotalSeconds:0} s, « {perdue.Message} »");
    Exiger(!perdue.Fait && perdue.Avertissement && perdue.Message.StartsWith("Résultat inconnu : ", StringComparison.Ordinal)
           && perdue.Message.Contains(EcranGenere.AVerifier) && !perdue.Message.Contains("Exception") && !perdue.Message.Contains("Réessayez")
           && !perdue.Message.Contains("Rien n'est enregistré"),
        "reponse perdue apres validation : « Résultat inconnu », a verifier (avertissement), jamais « Rien n'est enregistré » ni « Réessayez », sans nom d'erreur");
    Exiger(srv.Envois == 1 && srv.Ecritures == 1 && srv.EnAttente == 173,
        $"reponse perdue : le geste n'est envoye qu'UNE fois, aucune nouvelle tentative automatique ({srv.Envois} envoi, 173 en attente : {srv.EnAttente})");

    // 2. Relecture : la liste n'a plus les 5 publicites ecrites.
    srv.Mode = "succes";
    var relue = await EcranGenere.LignesAsync(client, greffeBanc, codePub);
    Exiger(relue.Mode == "base" && relue.Lignes.Length == 173 && !relue.Lignes.Any(l => cinq.Contains(l.Id)),
        $"relecture apres la perte : {relue.Lignes.Length} en attente, aucune des 5 cochees (le greffier voit qu'elles sont traitees)");

    // 3. Nouvelle tentative de l'agent sur les memes 5 : refusees (deja traitees), rien n'est ecrit une seconde fois.
    var reprise = await EcranGenere.GesteAsync(client, greffeBanc, codePub, groupePub, Traiter(cinq));
    Note($"nouvelle tentative : {srv.Envois} envois, {srv.Ecritures} ecriture, {srv.EnAttente} en attente, « {reprise.Message} »");
    Exiger(!reprise.Fait && !reprise.Avertissement && reprise.Message.Contains("déjà traitée") && srv.Ecritures == 1 && srv.EnAttente == 173,
        "nouvelle tentative apres relecture : le refus du serveur tel quel, aucune seconde ecriture (1 ecriture, 173 en attente)");

    // 4. Jumeaux : un vrai refus (422) reste un refus, sans avertissement ; un succes reste un succes.
    var srvRefus = new ServeurPublicitesBanc(178) { Mode = "refus" };
    var refusVrai = await EcranGenere.GesteAsync(new ClientServeur(new Uri("http://banc-publicites/"), srvRefus), greffeBanc, codePub, groupePub, Traiter(cinq));
    Exiger(!refusVrai.Fait && !refusVrai.Avertissement && refusVrai.Message == ServeurPublicitesBanc.MotifRefus && srvRefus.Ecritures == 0,
        "un vrai refus du serveur (422) garde son message de RIG v2, sans avertissement, rien d'ecrit");
    var srvSucces = new ServeurPublicitesBanc(178) { Mode = "succes" };
    var succes = await EcranGenere.GesteAsync(new ClientServeur(new Uri("http://banc-publicites/"), srvSucces), greffeBanc, codePub, groupePub, Traiter(cinq));
    Exiger(succes.Fait && !succes.Avertissement && succes.Message == "5 publicités traitées." && srvSucces.EnAttente == 173,
        "un succes reste un succes (5 traitees, 173 en attente)");

    // 5. Rien n'a pu etre joue : la connexion jamais etablie, ou un refus du serveur avant toute ecriture (503) -- « Rien n'est enregistré » reste vrai.
    foreach (var mode in new[] { "connexion", "503" })
    {
        var srvPanne = new ServeurPublicitesBanc(178) { Mode = mode };
        var panne = await EcranGenere.GesteAsync(new ClientServeur(new Uri("http://banc-publicites/"), srvPanne), greffeBanc, codePub, groupePub, Traiter(cinq));
        Exiger(!panne.Fait && !panne.Avertissement && panne.Message.StartsWith("Rien n'est enregistré : ", StringComparison.Ordinal) && srvPanne.Ecritures == 0,
            $"{mode} : rien n'a pu etre joue, « Rien n'est enregistré » ({panne.Message})");
    }
    // 6. Le pont ne re-essaie jamais seul, et l'attente suit la regle decidee par l'utilisateur le 28/12/2026 (conv-3092) : 30 s, plus 2 s par
    // ligne d'un geste, 10 min au plus. Un appel sans « delai » garde 30 s (essai 7).
    var pontSource = Lire("Pont/EcranGenere.cs");
    Exiger(!Regex.IsMatch(pontSource, @"\bfor\s*\(.*tentative|Retry|Polly"), "aucune nouvelle tentative automatique");
    double[] attentes = [.. new[] { -1, 0, 1, 5, 149, 285, 5000 }.Select(n => ClientServeur.DelaiDuGeste(n).TotalSeconds)];
    Exiger(ClientServeur.DelaiCourant.TotalSeconds == 30 && attentes.SequenceEqual([30, 30, 32, 40, 328, 600, 600]),
        $"l'attente d'un geste : 30 s, plus 2 s par ligne, 600 s au plus ({string.Join(", ", attentes)})");
    // 7. Une lecture, sans « delai » : le client abandonne toujours a 30 s (commence pendant l'essai 1).
    Exiger(await abandon is >= 29 and < 33, $"une lecture sans reponse s'arrete toujours a 30 s ({await abandon:0.0} s)");
}

// ============================================================ 11. UN ETAT SANS LIGNE (lot 18 du plan-9ec7f16d, 26/12/2026)
// RIG v2 edite un etat sur ses parametres, meme vide ; le pont repondait « Démonstration » sur une base branchee des qu'aucune ligne n'etait
// affichee (10 ecrans d'Etat rouges dans ParcoursCompletCheck). Jumeaux : une File sans ligne, et une ligne d'exemple (id blanc), restent la demonstration.
{
    GesteEcran Agir(params string[] ids) => new(TypeGeste.Agir, ids, new Dictionary<string, string>()) { Nom = "Traiter les publicités" };
    async Task<(ResultatGeste R, int Envois)> Jouer(string code, params string[] ids)
    {
        var srv = new ServeurPublicitesBanc(1) { Mode = "succes" };
        var r = await EcranGenere.GesteAsync(new ClientServeur(new Uri("http://banc-etat/"), srv), "9201", code, "", Agir(ids));
        return (r, srv.Envois);
    }
    var etat = await Jouer("PROC_STATS");
    Exiger(parCode["PROC_STATS"].Forme == FormeEcran.Etat && etat.Envois == 1 && !etat.R.SansEcrivain, $"un Etat sans ligne part au serveur ({etat.R.Message})");
    var etatExemple = await Jouer("PROC_STATS", "");
    Exiger(etatExemple.Envois == 0 && etatExemple.R.SansEcrivain, "un Etat sur une ligne d'exemple (id blanc) reste la demonstration");
    var file = await Jouer("PROC_EPENATTENTE");
    Exiger(file.Envois == 0 && file.R.SansEcrivain, "une File sans ligne cochee reste la demonstration");
}

// Le compte par operation du menu : ce que l'utilisateur voit, operation par operation.
foreach (var operation in MenuAccueil.Moments)
    Note($"operation {operation.Titre} : {descripteurs.Count(d => MenuAccueil.VerbeDe(d.Code)?.Titre == operation.Titre)} ecran(s) generique(s)");

var bilan = $"{descripteurs.Count} ecrans generiques, {codesMenu.Count(c => casAiguillage.Contains(c))} entrees portees par un ecran, {tolerees} tolerees (exceptions nommees)";
// Lot 37 du plan-9ec7f16d (24/12/2026) : toute demande validee porte sa date (ValidationDatee.cs).
ValidationDatee.Verifier(racine, Exiger);

// Lot 1 du plan-502d009e (30/12/2026) : les etapes et champs de l'endettement selon le type d'inscription, compares a RIG v2 (ReglesParType.cs).
ReglesParType.Controler(racine, CatalogueGenere.Descripteur("PROC_CINS")!, Exiger);

if (echecs.Count == 0)
{
    Console.WriteLine("VERT : aucune entree du menu sans ecran hors exceptions, descripteurs sains. " + bilan);
    return 0;
}
Console.WriteLine($"ROUGE : {echecs.Count} regle(s) non tenue(s). " + bilan);
foreach (var e in echecs) Console.WriteLine("  - " + e);
return 1;

/// <summary>
/// Le serveur des publicites en attente, JOUE PAR UN TRANSPORT LOCAL (section 10) : <see cref="EnAttente"/> publicites non traitees. Un POST
/// de geste : publicites deja traitees -> 422 (le refus de l'ecrivain) ; sinon, selon <see cref="Mode"/> : « succes » (ecrit, 200),
/// « perte » (ecrit, puis se tait jusqu'a ce que le client abandonne : sa reponse est perdue APRES la validation), « lent » (ecrit, repond
/// apres <see cref="ServeurLentBanc.Attente"/>), « refus » (422 avant
/// toute ecriture), « 503 » (base muette, avant toute ecriture), « connexion » (connexion refusee, rien d'envoye). Un GET : les lignes non traitees.
/// </summary>
sealed class ServeurPublicitesBanc(int total) : HttpMessageHandler
{
    public const string MotifRefus = "Cette publicité n'est pas rattachée à une procédure collective : RIG v2 ne la liste pas.";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly string[] toutes = [.. Enumerable.Range(1, total).Select(i => $"P{i:000}")];
    private readonly HashSet<string> traitees = [];
    public string Mode { get; set; } = "succes";
    public int Envois { get; private set; }
    public int Ecritures { get; private set; }
    public int EnAttente => toutes.Length - traitees.Count;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
    {
        if (requete.Method == HttpMethod.Get)
        {
            LigneLue[] lignes = [.. toutes.Where(i => !traitees.Contains(i)).Select(i => new LigneLue("Publicité", "", "Publicités à traiter", "AFaire", []) { Id = i })];
            return Repondre(HttpStatusCode.OK, new LignesEcran("PROC_EPENATTENTE", true, lignes, lignes.Length, 500));
        }
        Envois++;
        if (Mode == "connexion") throw new HttpRequestException(HttpRequestError.ConnectionError, "Connexion refusée (banc).");
        if (Mode == "503") return Repondre(HttpStatusCode.ServiceUnavailable, new { motif = "La base du greffe 9201 ne répond pas (banc)." });
        var geste = await requete.Content!.ReadFromJsonAsync<GesteEcran>(Json, ct);
        if (geste!.Ids.FirstOrDefault(traitees.Contains) is { } deja)
            return Repondre(HttpStatusCode.UnprocessableEntity, new ResultatGeste(false, $"La publicité {deja} est déjà traitée (le 20/12/2026)."));
        if (Mode == "refus") return Repondre(HttpStatusCode.UnprocessableEntity, new ResultatGeste(false, MotifRefus));
        traitees.UnionWith(geste.Ids);
        Ecritures++;
        // La transaction est validee ; la reponse ne part qu'apres le delai du client (30 s + 2 s par ligne), qui abandonne : TaskCanceledException.
        if (Mode == "perte") await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        if (Mode == "lent") await Task.Delay(ServeurLentBanc.Attente, ct);
        return Repondre(HttpStatusCode.OK, new ResultatGeste(true, $"{geste.Ids.Length} publicités traitées.") { Ids = geste.Ids });
    }

    private static HttpResponseMessage Repondre(HttpStatusCode code, object corps)
        => new(code) { Content = JsonContent.Create(corps, options: Json) };
}

/// <summary>Un serveur qui rend toujours le meme succes, mais apres <see cref="Attente"/> : plus que l'attente courante du client (30 s).</summary>
sealed class ServeurLentBanc : HttpMessageHandler
{
    public static readonly TimeSpan Attente = TimeSpan.FromSeconds(33);
    public const string Reponse = "Fait en 33 s.";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
    {
        // « /muet » ne repond pas : a 33 s, un poste charge de 3 s de retard rendait la reponse avant l'abandon des 30 s (rouge une fois sur deux le 01/01/2027).
        await Task.Delay(requete.RequestUri!.AbsolutePath == "/muet" ? TimeSpan.FromMinutes(5) : Attente, ct);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new ResultatGeste(true, Reponse)) };
    }
}
