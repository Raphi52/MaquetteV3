using System.Text.RegularExpressions;

// Garde-fou du MENU DES OPERATIONS.
//
// Le menu de gauche ne range plus les ecrans par MODULE de RIG v2 (RCS,
// Judiciaire, Documents...) ni par GESTE (« Ouvrir », « Modifier », retire le
// 02/12/2026) mais par OPERATION du terrain (« DCA », « Audiences ») : une liste
// chacune, les ecrans qui la servent. Les ecrans portes qu'aucune operation ne
// range sont listes a part (MenuAccueil.HorsOperations) : hors du menu, la
// recherche les trouve. Les deux listes couvrent les procedures de RIG v2.
//
// Deux choses se perdent toutes seules quand on ajoute une entree a la main,
// et ce banc les retient :
//
//  1. LE BRUIT TECHNIQUE. Les sources v2 contiennent des bacs a sable
//     (PROC_DEMO, PROC_DEV*, PROC_TESTNLH), des outils de developpeur
//     (PROC_DEBUG_CONTROLS), des lanceurs (*_EXE), des outils de migration
//     et des procedures explicitement obsoletes (PROC_VGED, remplacee par
//     PROC_VDOSSIER ; PROC_MJUDS). Aucune n'a sa place devant un greffier.
//
//  2. LA TAILLE DES OPERATIONS. Une operation se lit d'un coup d'oeil, ses
//     ecrans sont les onglets de sa vue : en dessous de trois elle ne merite pas
//     son menu ; au-dela de huit, l'oeil balaye au lieu de lire et on retombe
//     sur la liste a rallonge d'avant.
//
// Trois controles de coherence viennent avec : la teinte de chaque operation
// existe bien dans le CSS, un code n'apparait pas deux fois dans la meme
// operation, et chaque code est atteste par les sources de RIG v2 quand celles-ci
// sont accessibles depuis ce poste (sinon ce controle-la est simplement
// annonce comme non joue -- il ne doit pas rendre le banc rouge sur une
// machine qui n'a pas le depot v2).

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
// Le catalogue du menu a quitte Home.razor pour Pont/MenuAccueil.cs (lot 1 du
// passage a React, 19/11/2026) : le menu est rendu par web/src/accueil/Menu.tsx,
// son etat vit dans Pont/Accueil.cs. Memes regles, lues a la nouvelle adresse.
// Le plan de travail (lot 2) : le @code de Home.razor vit dans Pont/PlanTravail.cs.
var home = Path.Combine(racine, "Pont", "PlanTravail.cs");
var catalogue = Path.Combine(racine, "Pont", "MenuAccueil.cs");
var session = Path.Combine(racine, "Pont", "Accueil.cs");
var css = Path.Combine(racine, "wwwroot", "rig-accueil.css");

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}
void Info(string quoi) => Console.WriteLine("NOTE : " + quoi);

Exiger(File.Exists(home), "Pont/PlanTravail.cs (le plan de travail) est trouve");
Exiger(File.Exists(catalogue), "Pont/MenuAccueil.cs (le catalogue du menu) est trouve");
Exiger(File.Exists(session), "Pont/Accueil.cs (l'etat du menu) est trouve");
Exiger(File.Exists(css), "rig-accueil.css est trouve");
if (echecs.Count > 0) { Bilan(); return 1; }

var texte = File.ReadAllText(catalogue);

// Un SEUL catalogue : le menu de l'accueil (la session) et les aiguillages du
// plan de travail (Home.razor, motif d'un ecran a venir) lisent le meme tableau.
Exiger(File.ReadAllText(home).Contains("Moments = Pont.MenuAccueil.Moments;"),
    "le plan de travail relit le catalogue du menu, sans en tenir une copie");
Exiger(System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(session), @"MenuAccueil\.Moments").Count >= 1,
    "la session de l'accueil construit le menu depuis ce catalogue");
Exiger(!File.ReadAllText(home).Contains("private readonly Moment[] Moments ="),
    "le plan de travail ne declare pas son propre tableau des gestes");

// ---- Lecture du tableau Moments ----------------------------------------
var debut = texte.IndexOf("public static readonly MomentMenu[] Moments =", StringComparison.Ordinal);
Exiger(debut >= 0, "le tableau des gestes est trouve dans Pont/MenuAccueil.cs");
if (debut < 0) { Bilan(); return 1; }

var fin = texte.IndexOf("\n    ];", debut, StringComparison.Ordinal);
Exiger(fin > debut, "le tableau des gestes est correctement ferme");
if (fin <= debut) { Bilan(); return 1; }

var bloc = texte[debut..fin];

// Le tableau est ecrit a indentation fixe : une operation a 8 espaces, sa liste
// 12, un ecran 16. On lit ligne a ligne plutot que par expression unique :
// le message d'echec peut alors nommer l'operation fautive.
var gestes = new List<(string Titre, string Teinte, List<(string Verbe, List<(string Libelle, string Code)> Entrees)> Verbes)>();

var reGeste = new Regex(@"^        new\(""([^""]+)"", ""([a-z]+)"", ""[^""]*"",\s*$");
var reVerbe = new Regex(@"^            new\(""([^""]*)"",\s*$");
// Un ecran : libelle, detail, code, puis un GROUPE facultatif (EntreeMenu.Groupe, plan-2e5c5f29 lot 1 : « Ordonnances du juge-commissaire »
// ouvre PROC_MJUD sur « Juge-commissaire »). fix-ok: cause mesuree le 21/12/2026 -- l'expression sans 4e argument ignorait EN SILENCE les
// entrees a groupe (lu : DCA 5, DBE 7, Procedures collectives 7 au lieu de 6, 8, 8) ; une ligne d'ecran illisible est desormais un echec.
// Le code : PROC_* de RIG v2, ou un ecran fait main de la V3 (OUVERTURE_DOSSIER, « Ouvrir un dossier ») -- celui-ci n'etait pas compte avant.
var reEntree = new Regex(@"^                new\(""([^""]+)"",\s*""[^""]*"",\s*""((?:PROC_)?[A-Z][A-Z0-9_]+)""(?:,\s*""([^""]+)"")?\),?\s*$");
var illisibles = new List<string>();

foreach (var ligne in bloc.Split('\n'))
{
    var l = ligne.TrimEnd('\r');
    if (l.StartsWith("                new(", StringComparison.Ordinal) && !reEntree.IsMatch(l)) illisibles.Add(l.Trim());

    var g = reGeste.Match(l);
    if (g.Success)
    {
        gestes.Add((g.Groups[1].Value, g.Groups[2].Value, new()));
        continue;
    }

    var v = reVerbe.Match(l);
    if (v.Success && gestes.Count > 0)
    {
        gestes[^1].Verbes.Add((v.Groups[1].Value, new()));
        continue;
    }

    var e = reEntree.Match(l);
    if (e.Success && gestes.Count > 0 && gestes[^1].Verbes.Count > 0)
        gestes[^1].Verbes[^1].Entrees.Add((e.Groups[1].Value, e.Groups[2].Value));
}

Exiger(gestes.Count >= 10, $"le menu porte les operations du terrain (lu : {gestes.Count})");
Exiger(illisibles.Count == 0, "chaque ligne d'ecran du tableau se lit (libelle, detail, code, groupe facultatif)"
    + (illisibles.Count == 0 ? "" : $" -- illisibles : {string.Join(" / ", illisibles)}"));

// ---- Les ecrans hors operation : une entree par ligne, a 8 espaces ------
var debutHors = texte.IndexOf("public static readonly EntreeMenu[] HorsOperations =", StringComparison.Ordinal);
Exiger(debutHors >= 0, "la liste des ecrans hors operation est trouvee dans Pont/MenuAccueil.cs");
var finHors = debutHors < 0 ? -1 : texte.IndexOf("\n    ];", debutHors, StringComparison.Ordinal);
var reHors = new Regex(@"^        new\(""([^""]+)"",\s*""[^""]*"",\s*""(PROC_[A-Z0-9_]+)""\),?\s*$");
var horsOperations = finHors < 0 ? new List<(string Libelle, string Code)>()
    : texte[debutHors..finHors].Split('\n')
        .Select(x => reHors.Match(x.TrimEnd('\r'))).Where(m => m.Success)
        .Select(m => (Libelle: m.Groups[1].Value, Code: m.Groups[2].Value)).ToList();

// ---- Les ecrans RETIRES de la V3 (03/12/2026) : un code par ligne, a 8 espaces ------
var debutRetires = texte.IndexOf("public static readonly IReadOnlySet<string> Retires =", StringComparison.Ordinal);
Exiger(debutRetires >= 0, "la liste des ecrans retires est trouvee dans Pont/MenuAccueil.cs");
var finRetires = debutRetires < 0 ? -1 : texte.IndexOf("\n    };", debutRetires, StringComparison.Ordinal);
var retires = finRetires < 0 ? new HashSet<string>()
    : Regex.Matches(texte[debutRetires..finRetires], @"^        ""(PROC_[A-Z0-9_]+)"",", RegexOptions.Multiline)
        .Select(m => m.Groups[1].Value).ToHashSet();

var toutesEntrees = gestes.SelectMany(g => g.Verbes).SelectMany(v => v.Entrees).ToList();
var toutesProcedures = toutesEntrees.Concat(horsOperations).ToList();
// Le catalogue v2 est couvert par les operations, les ecrans hors operation ET les ecrans retires de la V3 : un ecran de la V2
// est servi, ou ecarte par une decision ecrite (Pont/MenuAccueil.cs, Retires), jamais oublie.
var couverts = toutesProcedures.Select(x => x.Code).Concat(retires).Distinct().Count();
Exiger(couverts >= 150,
    $"le menu, la liste hors operation et les ecrans retires couvrent largement le catalogue v2 (lu : {toutesEntrees.Count} ecrans "
    + $"d'operation, {horsOperations.Count} hors operation, {retires.Count} retires, {couverts} procedures distinctes)");
var retiresEncoreOuverts = toutesProcedures.Where(x => retires.Contains(x.Code)).Select(x => x.Code).Distinct().ToList();
Exiger(retiresEncoreOuverts.Count == 0,
    "un ecran retire n'est ni au menu ni hors operation"
    + (retiresEncoreOuverts.Count == 0 ? "" : $" ({string.Join(", ", retiresEncoreOuverts)})"));
var horsEtDedans = horsOperations.Where(h => toutesEntrees.Any(e => e.Code == h.Code)).Select(h => h.Code).ToList();
Exiger(horsEtDedans.Count == 0,
    "un ecran range dans une operation n'est pas aussi liste hors operation"
    + (horsEtDedans.Count == 0 ? "" : $" ({string.Join(", ", horsEtDedans)})"));

// ---- 1. Aucun code technique ni obsolete --------------------------------
// Chaque motif dit POURQUOI le code n'a rien a faire dans le menu : le
// message d'echec se lit sans ouvrir les sources v2.
var interdits = new (string Motif, string Pourquoi)[]
{
    (@"^PROC_DEMO",            "bac a sable de demonstration du moteur"),
    (@"^PROC_DEV(_|$)",        "bac a sable de developpeur"),
    (@"^PROC_DEBUG",           "outil de debogage des controles"),
    (@"^PROC_TESTNLH$",        "canevas de test sans logique metier"),
    (@"_EXE$",                 "lanceur technique, pas un ecran"),
    (@"^PROC_VGED$",           "obsolete : remplacee par PROC_VDOSSIER"),
    (@"^PROC_MJUDS$",          "marquee OBSOLETE dans les sources v2"),
    (@"^PROC_CORRESP",         "outil de migration des correspondances"),
    (@"^PROC_COMPARE_TABLE$",  "outil de comparaison technique"),
    (@"^PROC_BATCH$",          "traitement de fond, sans ecran"),
    (@"^PROC_PILOTE_",         "pilote de service technique"),
    (@"^PROC_4D$",             "passerelle technique"),
    (@"^PROC_MENU$",           "le menu lui-meme"),
    (@"^PROC_SOUS_MENU$",      "le menu lui-meme"),
    (@"^PROC_EXPLOIT$",        "outil d'exploitation, hors poste greffier"),
};

foreach (var (libelle, code) in toutesProcedures.DistinctBy(x => x.Code))
    foreach (var (motif, pourquoi) in interdits)
        if (Regex.IsMatch(code, motif))
            Exiger(false, $"« {libelle} » ({code}) n'entre pas dans le menu : {pourquoi}");

Exiger(true, "aucun code technique ni obsolete dans le menu");

// ---- 2. Chaque operation garde entre 3 et 8 ecrans -----------------------
foreach (var geste in gestes)
{
    Exiger(geste.Verbes.Count > 0, $"l'operation « {geste.Titre} » porte une liste d'ecrans");

    foreach (var (verbe, entrees) in geste.Verbes)
    {
        var nom = verbe.Length > 0 ? $"{geste.Titre} / {verbe}" : geste.Titre;
        Exiger(entrees.Count is >= 3 and <= 8,
            $"« {nom} » garde entre 3 et 8 ecrans (lu : {entrees.Count})");

        var double_ = entrees.GroupBy(x => x.Code).FirstOrDefault(gr => gr.Count() > 1);
        Exiger(double_ is null,
            $"« {nom} » ne repete pas deux fois le meme ecran"
            + (double_ is null ? "" : $" (repete : {double_.Key})"));
    }
}

// ---- 3. Coherence : teintes, libelles ----------------------------------
var feuille = File.ReadAllText(css);
foreach (var teinte in gestes.Select(g => g.Teinte).Distinct())
    Exiger(feuille.Contains($".rig-menu__groupe--{teinte}", StringComparison.Ordinal),
        $"la couleur de l'operation « {teinte} » est definie dans rig-accueil.css");

foreach (var (libelle, code) in toutesProcedures)
    Exiger(!libelle.Contains("PROC_", StringComparison.Ordinal),
        $"le libelle de {code} ne montre pas le code interne");

// ---- 4. Chaque code est atteste par RIG v2 (si le depot est la) ---------
// Les fiches de reference de RIG v2 font foi. Trois procedures n'ont pas de
// fiche mais bien un dossier de sources (Source/.../PROC_xxx) : elles sont
// nommees ici, pour que l'exception reste visible au lieu d'affaiblir le
// controle.
// PROC_ACTUALITES est NEUVE : les actualites n'existent pas dans
// RIG v2 (verifie : aucun fichier proc_bulletin*.md dans les fiches), donc
// aucune fiche ne peut l'attester.
// PROC_COMMANDES_WEB est NEUVE aussi : c'est l'ecran « Traitement des
// commandes » de NeoRIG (D:\RIG-V3, CommandesWebViewModel) ; la V2 traitait
// les commandes web depuis PROC_REQUI, sans procedure a elles.
// PROC_TOUCHES (« Ancienne touche, nouvelle touche », SOC-027) est NEUVE : la fiche
// qui fait correspondre les raccourcis de la V2 a ceux de la V3 n'existe pas dans la V2.
// PROC_PREMIERS_PAS (« Premiers pas », SOC-026 CA06) est NEUVE (lot 17 de la reconstruction) : la V2 n'a pas d'aide a la
// premiere ouverture. PROC_FICHES_CONFLIT (REC-004) est NEUVE : l'ancien logiciel n'a pas de recopie.
// PROC_IMMAT (« Immatriculation d'une société », plan-0b5d53ce lot 11) saisit le processus B1_C, une formalite du MOTEUR VB6 de RIG v2
// (PROCESSUS_ET_FONCTIONALITE.PROCF_TYPE = PROCVB6) : ni dossier PROC_* ni fiche proc_*.md, son modele est MODELE_PROCESSUS (Pont/EcransGeneres/Formalites.cs).
// PROC_CINS (« Saisir une inscription », plan-0b5d53ce lot 13) existe dans RIG v2 sans fiche : ses sources sont
// D:\RigApplication\Source\RIG\DLL\Processus\Inscriptions\PROC_CINS (et PROC_CINSM pour la saisie en masse, meme ecran).
// PROC_MB1 (« Modification d'une société », plan-0b5d53ce lot 32) saisit le processus MB1, formalite du MOTEUR VB6 comme B1_C (MODELE_PROCESSUS 1181
// de RIG_DEV, 44 etapes) : ni dossier PROC_* ni fiche proc_*.md (Pont/EcransGeneres/Formalites.cs).
// PROC_PARAMETRES (« Paramètres », demande du 09/12/2026) est NEUVE : RIG v2 reglait le scanner par defaut dans la fiche de l'agent
// (UTLST_SCANNER_DEFAUT, OPE_EDITION_UTILISATEUR.cs:329), pas dans un ecran a lui (Pont/EcranParametres.cs).
// PROC_IMMATPP (« Immatriculation d'un commerçant », plan-0b5d53ce lot 29) saisit le processus A1_C, formalite du MOTEUR VB6 comme B1_C
// (MODELE_PROCESSUS 875 de RIG_DEV, 35 etapes) : ni dossier PROC_* ni fiche proc_*.md (Pont/EcransGeneres/Formalites.cs).
// PROC_IMMATSEC (« Immatriculation secondaire d'une société », plan-0b5d53ce lot 34) saisit le processus B2, formalite du MOTEUR VB6 comme B1_C
// (MODELE_PROCESSUS 967 de RIG_DEV, 28 etapes) : ni dossier PROC_* ni fiche proc_*.md (Pont/EcransGeneres/Formalites.cs).
// PROC_VISIBILITE_RECHERCHE (« Qui voit quoi », plan-d1422f81 lot 4, 10/12/2026) est NEUVE : RIG v2 ne cherche pas dans les autres greffes
// (Pont/EcranVisibiliteRecherche.cs).
// PROC_RECOMMANDES (« Lettres recommandées », plan-78e3a1ea lot 8, 20/12/2026) est NEUVE : elle reunit PROC_JLR, PROC_BORDLRAR, PROC_RETOURLRAR et
// PROC_TraitementNpai, quatre ecrans de RIG v2 (Pont/EcranRecommandes.cs).
// PROC_DOCUMENTS_PRODUITS (« Documents produits », plan-78e3a1ea lot 12, 20/12/2026) est NEUVE : la « File des éditions » de RIG v2 (PROC_POOLEDITION,
// retiree le 03/12/2026) reprise pour les documents produits, avec la visionneuse qui fait pivoter les pages (Pont/EcranDocumentsProduits.cs).
// PROC_IMPRESSIONS (« Impressions », plan-78e3a1ea lot 13, 21/12/2026) est NEUVE : elle reunit PROC_EDT_DIFF (imprimer une file), PROC_RELANCELOT,
// PROC_IMP_WIN et PROC_PAPERCUT (ces trois retires le 03/12/2026), leurs regles au serveur (Pont/EcranImpressions.cs).
// PROC_ORDOJC (« Ordonnances du juge-commissaire », plan-2e5c5f29 lot 3, 21/12/2026) est NEUVE : RIG v2 rend ces ordonnances une a une par PROC_MJUD
// (43 % des MJUD depuis 2025) ; la V3 les rend en serie (Pont/EcransGeneres/OrdonnancesJugeCommissaire.cs).
// PROC_MODELES_COURRIERS (« Modèles de courriers », 21/12/2026, conv-3050) est NEUVE : RIG v2 faisait modifier le texte des
// maquettes dans Word (web/src/ecrans/EcranModelesCourriers.tsx).
var sansFiche = new[] { "PROC_LISTE_DELIBERES", "PROC_REQUI", "PROC_ACTUALITES", "PROC_COMMANDES_WEB",
                        "PROC_TOUCHES", "PROC_FICHES_CONFLIT", "PROC_PREMIERS_PAS", "PROC_IMMAT", "PROC_CINS", "PROC_MB1", "PROC_IMMATPP", "PROC_PARAMETRES",
                        "PROC_IMMATSEC", "PROC_VISIBILITE_RECHERCHE", "PROC_RECOMMANDES", "PROC_DOCUMENTS_PRODUITS",
                        "PROC_IMPRESSIONS", "PROC_ORDOJC", "PROC_MODELES_COURRIERS" };

var fiches = Path.GetFullPath(Path.Combine(RigV3.Bancs.SourcesV2.Dossier, "..", "Documentation", "reference", "proc"));
Console.WriteLine(RigV3.Bancs.SourcesV2.DuDossier);
// PROC_SURV (« Console des surveillances », Source\RIG\DLL\Processus\SURVEILLANCES\PROC_SURV), PROC_RNSURVDEMAT (PROC_RETOURLRAR lance avec
// DEMAT_SURVEILLANCES=1, PROCF_EXE_ARGUMENT de RIG_DEV) et PROC_CJRECT (processus VB6, MODELE_PROCESSUS 1000 de RIG_DEV) ont des sources
// mais pas de fiche : lot 14 du plan-0b5d53ce, Pont/EcransGeneres/Surveillances.cs.
sansFiche = [.. sansFiche, "PROC_SURV", "PROC_RNSURVDEMAT", "PROC_CJRECT"];
// PROC_XACTION (« Correction d'une formalité ») : un processus VB6 (MODELE_PROCESSUS 1499 de RIG_DEV), sans fiche. Lot 2 du plan-30d57fd7, Pont/EcransGeneres/CorrectionFormalite.cs.
sansFiche = [.. sansFiche, "PROC_XACTION"];
// PROC_SURV_PARAM (Source\RIG\DLL\Processus\SURVEILLANCES\PROC_SURV_PARAM) : des sources, pas de fiche. Lot 23 du plan-30d57fd7, Pont/EcransGeneres/ReglagesSurveillances.cs.
sansFiche = [.. sansFiche, "PROC_SURV_PARAM"];
// PROC_XDAS et PROC_XDCA : les corrections d'un dépôt, deux processus VB6 sans fiche (MODELE_PROCESSUS 1503 et 1506 de RIG_DEV). Lot 4 du plan-30d57fd7.
sansFiche = [.. sansFiche, "PROC_XDAS", "PROC_XDCA"];
// PROC_MA1 (« Modification d'un commerçant ») : MA1 et MAC, deux processus VB6 sans fiche, comme PROC_MB1. Même lot.
sansFiche = [.. sansFiche, "PROC_MA1"];
// PROC_ARTTVA (« Taux de TVA »), PROC_ARTGESTION2 (« Charges ») et PROC_PARAM (« Paramètres du greffe ») sont des outils du programme VB6
// Expresso (PROCESSUS_ET_FONCTIONALITE de RIG_DEV : PROCF_EXE = Rig_Factu_Expresso.exe ; Source\VB6\Exe\Rig\RIG_Factu_Expresso, frmTauxTva,
// frmListeCharges, FrmGreffeParametre) : des sources, pas de fiche. Lot 15 du plan-0b5d53ce, Pont/EcransGeneres/Expresso.cs. De meme
// PROC_GESTDROITSEXP (« Droits Expresso », fonction GESTDROITSEXP, PROCF_TYPE EXE ; frmDroitsGestion.frm) et PROC_ARTCAT (« Catégories
// d'articles », l'outil ARTCAT, frmArticleCatGestion.frm), PROC_ARTGROUPE (« Groupes d'articles », l'outil ARTGROUPE, frmGrArticle.frm) et
// PROC_ARTEDITTARIF (« Édition des tarifs », l'outil ARTEDITTARIF, frmEditionTarif.frm).
// fix-ok: ajout d'un code, pas un correctif -- chaque ecran Expresso range au menu par le lot 15 s'inscrit ici (son outil VB6 n'a pas de fiche).
sansFiche = [.. sansFiche, "PROC_ARTTVA", "PROC_ARTGESTION2", "PROC_PARAM", "PROC_GESTDROITSEXP", "PROC_ARTCAT", "PROC_ARTGROUPE", "PROC_ARTEDITTARIF"];
// fix-ok: cause mesurée au banc MenuGestesCheck (lot 21 du plan-0b5d53ce, 05/12/2026) : « Balance des clients » (PROC_CLIBALANCE) n'a pas de fiche
// (D:\RigApplication\Documentation\reference\proc\proc_clibalance.md absente) ; son outil VB6 est CLIBALANCE, frmBalanceClients.frm. Même cas que les outils du lot 15.
sansFiche = [.. sansFiche, "PROC_CLIBALANCE"];
// « Publicités en attente » (PROC_EPENATTENTE, lot 2 du plan-72560f4a, 19/12/2026) : un processus de RIG v2 SANS fiche (proc_epenattente.md absente) --
// Source\RIG\DLL\Processus\PROC_RETAUD\PROC_EPENATTENTE (code EPENATTENTE, PROC_EPENATTENTE.Designer.cs:42), lance par PROC_LIVAUD.cs:102-126, 9 331
// demandes EPENATTENTE dans RIG_DEV. Écran : Pont/EcransGeneres/Surveiller.cs.
sansFiche = [.. sansFiche, "PROC_EPENATTENTE"];
// « Rapprocher des entreprises » (PROC_RCS_RAPP, TRA-015, lot 10 du plan-78e3a1ea, 20/12/2026) : trois processus VB6 de RIG v2 SANS fiche
// (proc_rcs_rapp.md, proc_rcs_diss.md, proc_xentrep.md absentes) -- RCS_RAPP, RCS_DISS et XENTREP de PROCESSUS_ET_FONCTIONALITE (PROCVB6),
// ULT_RAPP_VERIF.cls, ULT_1RAPPROCHE.cls, ULT_9DISS.cls (VB6\Bin Ult\ULT_CMEUNIER\ULT_CMEUNIER_GENERIQ) et ULT_XENTREP.cls (ULT_JCORRADI_RCS).
// Écran : Pont/EcransGeneres/RapprocherEntreprises.cs.
sansFiche = [.. sansFiche, "PROC_RCS_RAPP"];
// fix-ok: cause mesurée au banc MenuGestesCheck (10/12/2026 : « Factures impayées (PROC_FIMP) existe bien dans RIG v2 » rouge) : fonction de RIG v2
// SANS fiche. PROCESSUS_ET_FONCTIONALITE de RIG_DEV (SQL-DEV\DEV) porte PROCF_CODE_PROC = FIMP, PROCF_TYPE = DLL, PROCF_DLL = PROC_FIMP.dll,
// « Relance des factures impayées » (outil VB6 d'Expresso : RELFACIMP, frmRelFacImp.frm) ; proc_fimp.md est absente des fiches. Le banc du
// lot 21 (09ebac55) ne l'a pas vu : sans le dossier des fiches, ce contrôle n'est pas joué. Écran : Pont/EcransGeneres/ExpressoClients.cs.
sansFiche = [.. sansFiche, "PROC_FIMP"];
// « Demandes d'ordonnance au Trésor » (PROC_ORDOTPG, lot 25 du plan-30d57fd7, 01/01/2027) : une DLL de RIG v2 2026.6.6 (RIG\DLL\Processus\PROC_ORDOTPG) SANS fiche
// proc_ordotpg.md. Écran : Pont/EcransGeneres/DemandesTresor.cs.
sansFiche = [.. sansFiche, "PROC_ORDOTPG"];
// fix-ok: même cause, mesurée au banc MenuGestesCheck (chef du plan-0b5d53ce, 08/12/2026, travail du lot 21 en 118b9d5a) : « Créances clients »
// (PROC_CREANCESCLI) n'a pas de fiche proc_creancescli.md ; c'est le menu Expresso CREANCESCLI (frmLeft.frm:919, :1319), frmRelFacImp.frm en mode « Creances ».
sansFiche = [.. sansFiche, "PROC_CREANCESCLI"];
// fix-ok: même cause, mesurée au banc MenuGestesCheck (chef du plan-0b5d53ce, 10/12/2026, signalée par le lot 22 sur main 1f6c83a4) : les éditions
// des clients du lot 40 n'ont pas de fiche proc_*.md ; ce sont les menus Expresso CLILISTE (frmLeft.frm:678-682, frmEditionListeClient.frm),
// CLIETIQUETTE (frmLeft.frm:691-693, frmClientEtiquettes.frm) et CLIEVOLSOLDEW (frmLeft.frm:1006-1008, frmClientEvolSolde.frm).
sansFiche = [.. sansFiche, "PROC_CLILISTE", "PROC_CLIETIQUETTE", "PROC_CLIEVOLSOLDE"];
// fix-ok: cause mesurée au banc MenuGestesCheck (lot 35 du plan-0b5d53ce, 08/12/2026) : « Reprise d'une personne morale » (PROC_REPRIPM,
// MODELE_PROCESSUS 1321 de RIG_DEV) n'a pas de fiche (D:\RigApplication\Documentation\reference\proc\proc_repripm.md absente, lue le 08/12/2026) ;
// sa source est D:\RigApplication\Source\Bin Ult Dot Net\ULT_CRIBAUD_NET\ULT_RBEHISTO.cs (Pont/EcransGeneres/FormalitesReprisePm.cs). Même cas que PROC_CLIBALANCE.
sansFiche = [.. sansFiche, "PROC_REPRIPM"];
// PROC_IMMATAC (« Immatriculation d'un agent commercial », lot 3 du plan-9ec7f16d, 22/12/2026) saisit le processus IAC, formalite du MOTEUR VB6 comme
// B1_C et A1_C (MODELE_PROCESSUS 1077, PROCF_VISIBLE_DANS_MENU) : ni DLL ni fiche.
sansFiche = [.. sansFiche, "PROC_IMMATAC"];
// Les inscriptions de sûretés (lot 11 du plan-9ec7f16d, 23/12/2026) : INS_M (« Inscriptions en masse », Source\RIG\DLL\Processus\PROC_INS_M), RAD_INS, REN et
// XINS (PROC_INSCRIPTIONS) sont des processus .NET de RIG v2 SANS fiche, comme CINS (Pont/EcransGeneres/InscriptionsMasse.cs et InscriptionsExistantes.cs).
sansFiche = [.. sansFiche, "PROC_INS_M", "PROC_RADINS", "PROC_REN", "PROC_XINS"];
// Leur recherche (lot 3 du plan-502d009e, 30/12/2026) : PROC_RECHERCHE_INSCRIPTIONS, processus .NET du même dossier, sans fiche lui non plus (Pont/EcransGeneres/RechercheInscriptions.cs).
sansFiche = [.. sansFiche, "PROC_RECHERCHE_INSCRIPTIONS"];
// XXINS (Source\RIG\DLL\Processus\Inscriptions\PROC_XXINS), TRA_INS et RENTP (moteur VB6, MODELE_PROCESSUS de RIG_DEV) non plus : plan-502d009e, lot 5, 30/12/2026 (Pont/EcransGeneres/GestesInscriptions.cs).
sansFiche = [.. sansFiche, "PROC_XXINS", "PROC_TRA_INS", "PROC_RENTP"];
// RSERP (Source\RIG\DLL\Processus\Inscriptions\PROC_RSERP, arrivé avec la version 2026.6) : ni fiche ni entrée de menu, son alerte l'ouvre (lot 28 du plan-30d57fd7, 01/01/2027 ; Pont/EcransGeneres/RejetsSerpent.cs).
sansFiche = [.. sansFiche, "PROC_RSERP"];
// Les gestes rares (lot 10 du plan-30d57fd7, 31/12/2026, Pont/EcransGeneres/Corrections.cs) : XXAFF et XLIENPC de RIG v2 n'ont pas de fiche d'ecran.
sansFiche = [.. sansFiche, "PROC_XXAFF", "PROC_XLIENPC"];
// PROC_RADIATION, PROC_ROF, PROC_MOF et PROC_EDI_MOF (« Radiations », lot 9 du plan-9ec7f16d, 23/12/2026) saisissent RA1, RB1, RB2, RD1, RADAC, ROF, RY, MOF,
// EDI_MOF et EDI_ROF, formalites du MOTEUR VB6 comme B1_C (MODELE_PROCESSUS de RIG_DEV) : ni DLL ni fiche (Pont/EcransGeneres/Radiations.cs).
sansFiche = [.. sansFiche, "PROC_RADIATION", "PROC_ROF", "PROC_MOF", "PROC_EDI_MOF"];
// Même cause (lot 22 du plan-0b5d53ce, 09/12/2026) : « Lettres-chèques groupées » (PROC_LCGROUPEES) n'a pas de fiche proc_lcgroupees.md ; c'est le
// menu Expresso LCGROUPEES (frmLeft.frm:759-762), frmLCGroupees.frm.
sansFiche = [.. sansFiche, "PROC_LCGROUPEES"];
// De même « Suivi des encaissements » (PROC_SUIVIENCAISS, menu Expresso SUIVIENCAISS, frmLeft.frm:972-975, frmSuiviEncaiss.frm) et « Chèques émis
// perdus » (PROC_ENCPERDUS, menu ENCPERDUS, frmLeft.frm:779-782, frmEncRemisRates.frm) : ni dossier PROC_* ni fiche proc_*.md.
sansFiche = [.. sansFiche, "PROC_SUIVIENCAISS", "PROC_ENCPERDUS"];
// De même « LC des clients en compte » (PROC_LCCLTCPTE, menu Expresso LCCLTCPTE, frmLeft.frm:775-778, frmLCCltComptes.frm).
sansFiche = [.. sansFiche, "PROC_LCCLTCPTE"];
// De même « Encaissements non utilisés » (PROC_NONUTIL, menu Expresso NONUTIL, frmLeft.frm:925-928, frm_EncmtNonUtilise.frm).
sansFiche = [.. sansFiche, "PROC_NONUTIL"];
// De même « État d'une affaire » (PROC_ETATAFFAIRE, frmEtatAffaire.frm, ouvert par MnuEtatAffaire de FrmGestionGene.frm:4261-4298 ; frmLeft.frm:472
// ne fait que le déclarer) : aucun menu Expresso ni fiche proc_*.md.
sansFiche = [.. sansFiche, "PROC_ETATAFFAIRE"];
// De même les écrans du lot 26 du plan-0b5d53ce (11/12/2026, Pont/EcransGeneres/ExpressoExpertises.cs) : des menus Expresso (frmLeft.frm:1322-1327 pour
// EXPERTCOMPTES, EXPERTERB, EXPERTBALANCE, GESTBANQEXP, EXPERTTRANSFERT ; BODACC :1320, RELVEBOD :410, EDIFIBEN :424, STATS :124, REGENLIGNE :119),
// des fenêtres VB6 (frmExpertComptes, frmExpertERB, frmExpertBalance, frmLstBanq/frmExpertBanque, frmExpertTransfert, frmBODACCGestion,
// FrmReleveBodacc, frmEDI_FIBEN, frmStatistiques, frmGenererLigneEdition) sans fiche proc_*.md (proc_fiben.md et proc_stat.md sont les écrans .NET
// PROC_FIBEN et PROC_STAT, retirés le 03/12/2026, que ceux-ci ne reprennent pas).
sansFiche = [.. sansFiche, "PROC_EXPERTCOMPTES", "PROC_EXPERTERB", "PROC_EXPERTBALANCE", "PROC_GESTBANQEXP", "PROC_EXPERTTRANSFERT", "PROC_BODACCGESTION",
             "PROC_RELVEBOD", "PROC_EDIFIBEN", "PROC_STATS", "PROC_REGENLIGNE"];
// De même « Vérification de la base » (PROC_VERIFBASE, menu Expresso VERIFBASE, frmLeft.frm:114, frmSupervisionBase.frm) et « Statistiques internes »
// (PROC_STATINTERNES, menu STATINTERNES, frmLeft.frm:448, frmStatInternes.frm) : ni dossier PROC_* ni fiche.
sansFiche = [.. sansFiche, "PROC_VERIFBASE", "PROC_STATINTERNES"];
// De même « Écritures des comptes d'expertises » (PROC_EXPERTECRITURES, lot 26) : les cadres et les menus de la gestion du compte d'une mesure
// (CLI_FACTURATIONrmMesureInstruction.frm), que le menu Expresso EXPERTCOMPTES ouvre : ni dossier PROC_* ni fiche.
sansFiche = [.. sansFiche, "PROC_EXPERTECRITURES"];
// De même les écrans du lot 24 (comptes des PC, créances, Trésor) : les menus Expresso PCENCAISS (frmPCEncaiss.frm), FACTPCMASSE et FACTPCMASSEACTE
// (frmFactPCEnMasse.frm), PAYEURAFFECT (frmAffectPyeurPC.frm), PCORDTRESOR (frmOrdonnanceTresor.frm), PCLENCAISS (frmPCListeEncaiss.frm) de frmLeft.frm:790-850,
// la gestion des PC demandées au TPG (menu GESTPCTPG, frmPCTPG.frm : PROC_PCTPG, dont le jeu se joue après celui de PCORDTRESOR), l'état des
// comptes PC (PCETAT, frmEtatCptPC.frm)
// et l'ajout d'une créance (frmCreanceNouvelle.frm) : ni dossier PROC_* ni fiche proc_*.md (lus le 10/12/2026). Pont/EcransGeneres/ExpressoPc.cs.
sansFiche = [.. sansFiche, "PROC_PCENCAISS", "PROC_FACTPCMASSE", "PROC_FACTPCMASSEACTE", "PROC_PAYEURAFFECT", "PROC_PCORDTRESOR", "PROC_CREANCEPC", "PROC_PCLENCAISS", "PROC_PCTPG", "PROC_PCETAT"];
// De même, le 10/12/2026 (lot 24, suite) : la gestion des comptes PC (frmReleveCptePC.frm), l'affectation des écritures (frmPCChangePyeur.frm), les
// écritures par tiers payeur (frmRecapPCPyeur.frm), la ventilation du coût (frmPCReppart.frm), le contrôle des créances en attente
// (frmCreanceControle.frm, frmCreanceConstestation.frm) et les créances intégrées d'une PC (frmCreancesReedit.frm) : des fenêtres VB6 d'Expresso,
// sans dossier PROC_* ni fiche proc_*.md. Pont/EcransGeneres/ExpressoPc.cs.
sansFiche = [.. sansFiche, "PROC_RELCPTEPC", "PROC_PCCHANGEPYEUR", "PROC_RECAPPCPYEUR", "PROC_PCREPART", "PROC_CREANCECTRL", "PROC_CREANCESREEDIT"];
// Et les lettres-chèques des notifications (frmEditionNotification.frm, menus Expresso EDNOTIF et EDNOTIFEDI, frmLeft.frm:764-773).
sansFiche = [.. sansFiche, "PROC_EDNOTIF"];
// De même les fenêtres clients du lot 45 du plan-0b5d53ce (11/12/2026, Pont/EcransGeneres/ExpressoClients.cs) : les menus Expresso CLIDIVERS
// (frmLeft.frm:684, frmGestClienDivers.frm), CLIPROVI (:578, FrmAddProviCliCmpte.frm), TROPPERCU (:754, frmGestTropPercus.frm), CPTEMANDATAIRE (:806,
// frmCpteMandataires.frm) et CENTRAVOC (:948, FrmCentralisationCOmpteAvocat.frm) : ni dossier PROC_* ni fiche proc_*.md (lus le 11/12/2026).
sansFiche = [.. sansFiche, "PROC_CLIDIVERS", "PROC_CLIPROVI", "PROC_TROPPERCU", "PROC_CPTEMANDATAIRE", "PROC_CENTRAVOC"];
// Et les onglets « Stats globales » et « Stats de création » de frmGestClienDivers.frm (SSTab1) avec l'export de sa liste : PROC_CLIDIVSTATS.
sansFiche = [.. sansFiche, "PROC_CLIDIVSTATS"];
// De même la comptabilité générale et la TVA d'Expresso (lot 23 du plan-0b5d53ce, 10/12/2026) : les menus « compta » de frmLeft.frm:1067-1133
// (CPTPLAN frmComptaPlan.frm, COMPTA_JOURNAUX frmComptaListeJournaux.frm, COMPTA_EXERCICE FrmComptaExercice1.frm, COMPTA_ECRITURES
// frmComptaEcritures.frm, PASSAGE_COMPTA FrmComptaPAssageEnCompta.frm, ETAT_RAPPROCHEMENT frmComptaRapproch.frm, EDITION frmComptaEdition.frm,
// CLOTJOURNAUX frmComptaClotureJournaux.frm, COMPTAFOURN frmComptaFournisseurs.frm), FIGER_EXP (:734-738, FrmComptabilisation.frm) et JTVA
// (:905-908, FrmEditionTVA.frm) : ni dossier PROC_* ni fiche proc_*.md.
sansFiche = [.. sansFiche, "PROC_CPTPLAN", "PROC_COMPTA_JOURNAUX", "PROC_COMPTA_EXERCICE", "PROC_COMPTA_ECRITURES", "PROC_PASSAGE_COMPTA",
             "PROC_ETAT_RAPPROCHEMENT", "PROC_COMPTA_EDIT", "PROC_CLOTJOURNAUX", "PROC_JTVA", "PROC_FIGER_EXP", "PROC_COMPTAFOURN"];
// De même les fenêtres de la comptabilité reprises le 11/12/2026 (lot 23) : frmComptaEcritures (la reprise d'une pièce, PROC_COMPTA_PIECES),
// frmComptaModele (PROC_COMPTA_MODELES), frmComptaRecherche (PROC_COMPTA_RECHERCHE), frmComptaImport (PROC_COMPTA_IMPORT), frmComptaLCFournisseurs
// (PROC_COMPTA_LCFOURN) et FrmTraitement (menu MOULINETTEPC, frmLeft.frm:977-980, PROC_MOULINETTEPC) : ni dossier PROC_* ni fiche proc_*.md.
sansFiche = [.. sansFiche, "PROC_COMPTA_PIECES", "PROC_COMPTA_MODELES", "PROC_COMPTA_RECHERCHE", "PROC_COMPTA_IMPORT", "PROC_COMPTA_LCFOURN", "PROC_MOULINETTEPC"];
// « Ouvrir un dossier » (OUVERTURE_DOSSIER, Pont/CatalogueEcrans.cs) est un ecran fait main de la V3 (EcranOuvertureDossier.tsx ;
// docs/reconstruction/operations-terrain.md, Formalités) : pas un PROC de RIG v2. Compte par ce banc depuis le 21/12/2026 (plan-2e5c5f29, lot 1).
sansFiche = [.. sansFiche, "OUVERTURE_DOSSIER"];
// « Étiquettes des déclarations » (PROC_RETIQ1, TRA-014, plan-78e3a1ea lot 37, 22/12/2026) saisit le processus VB6 RETIQ1 de RIG v2 (« Edition des
// étiquettes des inscriptions du RCS », PROCF_TYPE PROCVB6, ULT_0CCETIQ.cls ; menu RCS, sous-menu ADMI_RCS de RIG_DEV) : ni dossier PROC_* ni fiche
// proc_retiq1.md (Pont/EcranEtiquettes.cs).
sansFiche = [.. sansFiche, "PROC_RETIQ1"];
// Le paraphe des livres : un processus du moteur VB6, sans fiche d'ecran (lot 7 du plan-9ec7f16d).
sansFiche = [.. sansFiche, "PROC_PARAPH", "PROC_DCOFFRE"];
// De même les registres du RCS, le certificat de parution et le retour des demandes de B2 (REGR, BODCP, TRCJNRET : PROCVB6 ; lot 24).
sansFiche = [.. sansFiche, "PROC_REGR", "PROC_BODCP", "PROC_TRCJNRET"];
// De même le registre des procédures collectives et l'avis préalable (LISTEPC, BOAP, lot 39).
sansFiche = [.. sansFiche, "PROC_LISTEPC", "PROC_BOAP"];
// Et les échéances des procédures collectives, et la notification à un autre greffe (SURVPC, NOTIF, lot 32 du plan-30d57fd7).
sansFiche = [.. sansFiche, "PROC_SURVPC", "PROC_NOTIF", "PROC_SSAC2A"];
// Les envois au BODACC (lot 26 du plan-30d57fd7, 01/01/2027, Pont/EcransGeneres/EnvoisBodacc.cs) : BORENV, BORCOR, TRANSBOD et XXBORENV en un écran.
sansFiche = [.. sansFiche, "PROC_BORENV"];
// « Rôles et droits » (lot 26, Pont/EcransGeneres/ComptesEtRoles.cs) : Outils\Exe\Processus\PROC_ROLE de RIG v2, menu GESTROLE.
sansFiche = [.. sansFiche, "PROC_ROLE"];
// « Relances des surveillances » et « Injonctions des surveillances » (lot 10 du plan-9ec7f16d, 23/12/2026) : SURVEILLANCES\PROC_RSURV\PROC_RSURV.cs et PROC_ISURV\PROC_ISURV.cs de
// RIG v2, menu V2 RSURV et ISURV ; leurs classes existent, sans fiche proc_*.md.
sansFiche = [.. sansFiche, "PROC_RSURV", "PROC_ISURV"];
// « Surveillances reçues » (INS_S, lot 6 du plan-30d57fd7) : processus VB6 du menu de RIG v2, RCS\Exe\Surveillance des inscriptions, sans fiche proc_ins_s.md ; 282 demandes depuis 2025 dans RIG_DEV.
sansFiche = [.. sansFiche, "PROC_INS_S"];
// L'état d'endettement, le registre des réquisitions et les statistiques des nantissements (ETAT_ENDETTEMENT, RRME, STATNANTI : PROCVB6 ; lot 8 du plan-502d009e).
sansFiche = [.. sansFiche, "PROC_ETATEND", "PROC_RRME", "PROC_STATNANTI"];

if (Directory.Exists(fiches))
{
    var connus = Directory.GetFiles(fiches, "*.md")
        .Select(f => Path.GetFileNameWithoutExtension(f).ToUpperInvariant())
        .ToHashSet();
    bool Atteste(string code) => connus.Contains(code) || sansFiche.Contains(code);

    foreach (var (libelle, code) in toutesProcedures.DistinctBy(x => x.Code))
        Exiger(Atteste(code), $"« {libelle} » ({code}) existe bien dans RIG v2");
}
else
{
    Info("les sources de RIG v2 ne sont pas accessibles depuis ce poste : "
       + "le controle « la procedure existe en v2 » n'est pas joue.");
}

return Bilan();

int Bilan()
{
    Console.WriteLine();
    if (echecs.Count == 0)
    {
        Console.WriteLine("VERT : le menu des operations tient ses regles.");
        return 0;
    }
    Console.WriteLine($"ROUGE : {echecs.Count} regle(s) du menu ne sont pas tenues.");
    foreach (var e in echecs) Console.WriteLine("  - " + e);
    return 1;
}
