using System.IO;   // un projet WPF n'importe pas System.IO d'office.
using System.Reflection;
using System.Text.Json;
using RigV3.Contrats.Socle;
using RigV3Desktop;
using RigV3Desktop.Pont;
using RigV3Desktop.Pont.EcransGeneres;

// « TOUTES LES ACTIONS » DU DOSSIER (conv-3132, 23/12/2026 : « que la vue du dossier soit centrale et pouvoir faire toutes les actions depuis
// cette vue, sans repasser par l'accueil et les boutons de la bottom barre »).
//
//   1. rien ne manque : chaque ecran de l'accueil est au panneau ou dans la barre d'actions, une seule fois ;
//   2. la regle « cet ecran s'ouvre sur ce dossier » (Pont/EcranSurDossier.cs), par nature d'affaire, chaque cas avec son jumeau ;
//   3. les gestes : ouvrir un ecran pour le dossier, y revenir, fermer ; un ecran qui ne designe pas un dossier, une entree a groupe, un refus.
// La page : web/src/plan/ToutesActions.test.tsx, web/src/ecrans/formes/OuvertSurLeDossier.test.tsx. Les affaires judiciaires du greffe : DossierReelCheck.

Console.OutputEncoding = System.Text.Encoding.UTF8;
var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

// Bac a sable : JAMAIS l'etat reel de l'utilisateur.
var etat = Path.Combine(Path.GetTempPath(), "rigv3-toutes-actions-" + Guid.NewGuid().ToString("N") + ".json");
Environment.SetEnvironmentVariable("RIGV3_ETAT", etat);
try
{
    // ---- 1 et 3. La page d'un dossier RCS de la demonstration.
    var s = new SessionPlanTravail(null, null) { BaseDuGreffe = () => (null, null) };
    s.Initialiser();
    void Faire(string geste, object? valeur = null) => s.Agir(geste, JsonSerializer.SerializeToElement(valeur));
    ToutesActionsVue? Panneau() => s.Vue().Dossier?.ToutesActions;
    EcranActionVue Ecran(string operation, string code) => Panneau()!.Groupes.Single(g => g.Nom == operation).Ecrans.Single(e => e.Code == code);
    void Choisir(string operation, string code) => Faire("ecranDuDossier", new { Operation = operation, Code = code });

    Faire("toutesActionsOuvrir");
    Faire("ouvrirNumero", "004176");
    Exiger(s.Vue().Dossier is { ToutesActions: null, Actions.Length: 5 }, "la page du dossier s'ouvre sans le panneau, meme demande avant qu'une affaire soit ouverte");
    Faire("toutesActionsOuvrir");
    var montres = Panneau()!.Groupes.SelectMany(g => g.Ecrans.Select(e => (g.Nom, e.Code))).ToArray();
    var barre = ActionsDossier.Pour(DomaineGed.Rcs).Select(a => a.Ecran).OfType<string>().ToHashSet();
    var attendus = MenuAccueil.Moments.SelectMany(m => m.Ecrans.Select(e => (Nom: m.Titre, e.Code)))
        .Concat(MenuAccueil.HorsOperations.Select(e => (Nom: SessionPlanTravail.AutresEcrans, e.Code))).Where(x => !barre.Contains(x.Code)).ToArray();
    Exiger(attendus.Length > 150 && montres.SequenceEqual(attendus),
        $"rien ne manque : les {attendus.Length} entrees de l'accueil (operations de la barre du bas, puis hors operation) sont au panneau, dans l'ordre du menu, sauf les {barre.Count} ecrans deja dans la barre d'actions");
    Exiger(Ecran("DCA", "PROC_DCA") is { SurLeDossier: true, Refus: null, Nom: "Comptes annuels" } && !Ecran("Plan et exercices", "PROC_CPTPLAN").SurLeDossier
           && !Ecran("DCA", "PROC_MJUD").SurLeDossier,
        "« Comptes annuels » s'ouvre sur le dossier ; « Plan comptable » et l'entree a groupe « Ordonnances présidentielles », non");

    // Une saisie qui a le champ du dossier.
    Choisir("DCA", "PROC_DCA");
    Exiger(s.Vue() is { Dossier: null, Proc: { Code: "PROC_DCA", Ecran.Dossier: { Numero: "004176", Vise: true, Champ: "Dossier RCS › Numéro de gestion" } } },
        "l'ecran s'ouvre dans son onglet pour le dossier, avec le champ de sa saisie qui recoit le numero");
    Faire("retourDossier");
    Exiger(s.Vue() is { Proc: null, Dossier: { Numero: "004176", ToutesActions: null } }, "« ← Dossier » y ramene, le panneau ferme");

    // Un ecran qui ne designe pas un dossier : entier, avec le meme retour.
    Faire("toutesActionsOuvrir");
    Choisir("Plan et exercices", "PROC_CPTPLAN");
    Exiger(s.Vue().Proc is { Code: "PROC_CPTPLAN", Ecran.Dossier: { Numero: "004176", Vise: false, Champ: null } }, "un ecran qui ne designe pas un dossier s'ouvre entier, il en garde le retour");
    Faire("ongletFermer", "PROC_CPTPLAN");
    Exiger(s.Vue() is { Proc: null, Dossier.Numero: "004176" }, "fermer son onglet ramene au dossier, pas a l'accueil");

    // Une entree a groupe garde son groupe, son nom et la pastille de son operation ; le numero du dossier ne vide pas sa liste.
    Faire("toutesActionsOuvrir");
    Choisir("DCA", "PROC_MJUD");
    Exiger(s.Vue().Proc is { Code: "PROC_MJUD", Libelle: "Ordonnances présidentielles", Ecran: { Groupe.Groupe: "Ordonnances présidentielles", Dossier.Vise: false } }
           && s.Vue().Onglets!.Single(o => o.Code == "PROC_MJUD").Verbe is { Titre: "DCA" },
        "une entree a groupe s'ouvre comme depuis la barre du bas : filtree sur son groupe, sous l'operation « DCA »");

    // Ouvert ensuite de l'accueil, le meme ecran redevient general.
    Faire("ouvrirCode", "PROC_DCA");
    Exiger(s.Vue().Proc is { Code: "PROC_DCA", Ecran.Dossier: null }, "jumeau : rouvert d'ailleurs, l'ecran est general");

    // Le panneau se ferme par son geste, et en quittant l'affaire.
    Faire("ouvrirNumero", "004176");
    Faire("toutesActionsOuvrir");
    Faire("toutesActionsFermer");
    Exiger(Panneau() is null, "« Fermer » ferme le panneau, l'affaire reste");
    Faire("toutesActionsOuvrir");
    Faire("accueil");
    _ = s.Vue();
    Faire("ouvrirNumero", "004176");
    Exiger(Panneau() is null, "l'affaire quittee pour l'accueil puis retrouvee ne remontre pas le panneau");
    var inconnu = false;
    try { Choisir("DCA", "PROC_INVENTEE"); } catch (InvalidOperationException) { inconnu = true; }
    Exiger(inconnu && s.Vue().Dossier is not null, "un code hors du menu est une erreur franche");

    // ---- TRA-019 : l'ecran que l'agent n'a pas le droit d'ouvrir, grise au panneau ET dans la barre, ne s'ouvre d'aucun des deux.
    var accueil = (SessionAccueil)typeof(SessionPlanTravail).GetField("Accueil", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(s)!;
    typeof(DonneesAccueil).GetProperty(nameof(DonneesAccueil.SourceDroits))!.SetValue(accueil.Donnees, (Func<string[], Task<LectureEcranMain<DroitsDuMenu>>>)(codes =>
        Task.FromResult(new LectureEcranMain<DroitsDuMenu>("serveur", null, "3801", new DroitsDuMenu([.. codes.Select(c => new FonctionMenu(c, true, c is not ("PROC_DCA" or "PROC_FACTURE")))])))));
    accueil.Donnees.Relever(["PROC_DCA", "PROC_FACTURE", "PROC_MDIL"]).GetAwaiter().GetResult();
    Faire("toutesActionsOuvrir");
    var refus = DroitsDuMenu.Refus("PROC_DCA");
    var factures = s.Vue().Dossier!.Actions.SelectMany(v => v.Actions).Single(a => a.Code == "factures");
    Exiger(Ecran("DCA", "PROC_DCA").Refus == refus && Ecran("Dossiers RCS", "PROC_MDIL").Refus is null && factures.Refus == DroitsDuMenu.Refus("PROC_FACTURE"),
        $"un ecran interdit porte le refus de RIG v2, au panneau comme dans la barre (« {refus} »)");
    Choisir("DCA", "PROC_DCA");
    Exiger(s.Vue() is { Proc: null, Dossier.ToutesActions: not null, AvisOnglets: var avis } && avis == refus, "son clic ne l'ouvre pas, la page dit pourquoi et reste au panneau");
    Faire("actionDossier", "factures");
    Exiger(s.Vue() is { Proc: null, Dossier: not null, AvisOnglets: var avisBarre } && avisBarre == DroitsDuMenu.Refus("PROC_FACTURE"), "depuis la barre aussi");

    // Un ecran ouvert pour un dossier, puis SORTI dans sa fenetre : il le garde -- sa saisie est rangee par dossier, elle y paraitrait perdue --, sans retour.
    Faire("toutesActionsOuvrir");
    Choisir("Dossiers RCS", "PROC_MB1");
    var ecranSorti = new SessionPlanTravail(null, null, modeFenetreVue: true, vueInitiale: "PROC_MB1") { BaseDuGreffe = () => (null, null) };
    ecranSorti.Initialiser();
    Exiger(ecranSorti.Vue().Proc is { Code: "PROC_MB1", Ecran.Dossier: { Numero: "004176", Vise: true, Sortie: true, Champ: "Dossier RCS › Numéro de gestion" } }
           && s.Vue().Proc?.Ecran.Dossier is { Sortie: false }, "un ecran ouvert pour un dossier le garde dans la fenetre de son onglet sorti");
    Faire("retourDossier");

    // La fenetre d'un onglet sorti n'a ni onglets ni accueil ou ouvrir un ecran.
    var sortie = new SessionPlanTravail(null, null, modeFenetreVue: true, vueInitiale: "AFFAIRE:004176") { BaseDuGreffe = () => (null, null) };
    sortie.Initialiser();
    sortie.Agir("toutesActionsOuvrir", JsonSerializer.SerializeToElement<object?>(null));
    Exiger(sortie.Vue().Dossier is { Sortie: true, ToutesActions: null }, "la fenetre d'un onglet sorti n'ouvre pas le panneau");
}
finally
{
    try { File.Delete(etat); } catch (IOException) { }
}

// ---- 2. La regle, par nature d'affaire. Mesure sur la copie de dev le 23/12/2026 : ces ecrans rendent les lignes du dossier cherche par son numero.
string[] De(NatureDossier n) => [.. MenuAccueil.Toutes.Where(e => EcranSurDossier.Vise(e.Code, n)).Select(e => e.Code).Distinct()];
void Regle(NatureDossier n, string nom, string[] oui, string[] non)
{
    var vises = De(n);
    var manquent = oui.Except(vises).ToArray();
    var deTrop = non.Intersect(vises).ToArray();
    Exiger(manquent.Length == 0 && deTrop.Length == 0, $"{nom} : {vises.Length} ecrans s'ouvrent dessus (manquent : {string.Join(", ", manquent)} ; de trop : {string.Join(", ", deTrop)})");
}
Regle(NatureDossier.Rcs, "un dossier RCS",
    ["PROC_DCA", "PROC_BE", "PROC_VCHIFFRES", "PROC_MDIL", "PROC_XEX", "PROC_RCS_RAPP", "PROC_DCA_RELANCE", "PROC_XACTION", "PROC_MB1", "PROC_DASBEN", "PROC_DEMANDE", "PROC_FACTURE"],
    ["PROC_IMMAT", "PROC_IMMATPP", "PROC_SURV", "PROC_COMPO", "PROC_CPTPLAN", "PROC_EDNOTIF", "PROC_MJUD", "PROC_MPC", "PROC_FNIG", "PROC_CJUD"]);
Regle(NatureDossier.Instance, "une instance",
    ["PROC_MJUD", "PROC_XAFF", "PROC_VJUD", "PROC_ORDOSIGN", "PROC_CJUD", "PROC_GEDJUD", "PROC_FACTURE"],
    ["PROC_MPC", "PROC_PREAUD", "PROC_COMPO", "PROC_DCA", "PROC_MB1", "PROC_DEMANDE", "PROC_OPE"]);
Regle(NatureDossier.ProcedureCollective, "une procedure collective",
    ["PROC_MPC", "PROC_CREANCESREEDIT", "PROC_MODCREANCE", "PROC_RELCPTEPC", "PROC_CHM", "PROC_DEP", "PROC_CREANCEPC", "PROC_PAYEURAFFECT", "PROC_VJUD"],
    ["PROC_NPC", "PROC_CPTEMANDATAIRE", "PROC_RELVEBOD", "PROC_XAFF", "PROC_DCA"]);
Regle(NatureDossier.Inscription, "une inscription d'endettement", ["PROC_MMA", "PROC_FACTURE"], ["PROC_VDOSSIER", "PROC_CJUD", "PROC_DEMANDE", "PROC_MJUD"]);
Exiger(De(NatureDossier.Aucune).Length == 0, "un numero que la base ne connait pas : aucun");
Exiger((EcranSurDossier.Champ("PROC_DAS", NatureDossier.Rcs), EcranSurDossier.Champ("PROC_DASBEN", NatureDossier.Rcs), EcranSurDossier.Champ("PROC_DEP", NatureDossier.ProcedureCollective),
        EcranSurDossier.Champ("PROC_IMMAT", NatureDossier.Rcs), EcranSurDossier.Champ("PROC_DCA", NatureDossier.ProcedureCollective), EcranSurDossier.Champ("PROC_BE", NatureDossier.Rcs))
       == ("Dossier › N° de gestion ou de non-inscrit", "Entreprise › Entreprise", "Procédure › Numéro de procédure", null, null, null),
    "le champ d'une saisie : par son libelle, ou par la consigne de son etape ; aucun pour une immatriculation, une autre nature, une fiche" + (EcranSurDossier.Champ("PROC_IMMAT", NatureDossier.Rcs) is { } champ ? $" (rendu pour l'immatriculation : {champ})" : ""));
var champsFaux = CatalogueGenere.Tous.SelectMany(d => new[] { NatureDossier.Rcs, NatureDossier.ProcedureCollective }
    .Select(n => (d, Cle: EcranSurDossier.Champ(d.Code, n))).Where(x => x.Cle is not null && !d.Marches.SelectMany(m => m.Champs.Select(c => $"{m.Titre} › {c.Libelle}")).Contains(x.Cle)));
Exiger(!champsFaux.Any(), "chaque champ rendu existe dans la saisie de son ecran");

Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "ToutesActionsCheck : tout est vert." : $"ToutesActionsCheck : {echecs.Count} echec(s).");
return echecs.Count == 0 ? 0 : 1;
