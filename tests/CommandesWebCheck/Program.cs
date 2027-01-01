using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using RigV3Desktop;
using RigV3Desktop.Pont;

// Banc de l'ecran « Traitement des commandes » (PROC_COMMANDES_WEB), porte de
// NeoRIG (D:\RIG-V3) dans la maquette le 18/11/2026.
//
// Ce que la compilation ne dit pas, et que ce banc verifie :
//   1. les REGLES portees (filtre, groupes, rapprochement, delivrance,
//      transitions, enveloppe, saisie au guichet, adresse) rendent ce que
//      NeoRIG rend sur le jeu d'exemple ;
//   2. l'ecran est ATTEIGNABLE (aiguillage, menu, catalogue, perimetre) ;
//   3. il SUIT LES THEMES : aucune couleur en dur dans ses styles, et chaque
//      classe qu'il pose a sa regle ;
//   4. ses libelles sont ceux de NeoRIG (si D:\RIG-V3 est lisible d'ici) ;
//   5. depuis le portage React (19/11/2026), ses GESTES joues par le pont
//      (Pont/EcranCommandesWeb.cs, comme React les envoie) rendent ce que
//      TraitementCommandes calcule sur un jeu temoin : le pont delegue, il ne
//      recopie pas.

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}
void Note(string quoi) => Console.WriteLine("NOTE : " + quoi);

var racine = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));

// RIGV3_CW_SEUL=requisitions, recherche-requi, guichet, types, infogreffe, volume, consultation, jarvitel ou requisitions-copie (BaseRequisitionsCopie.cs) : cette partie seule, pour travailler dessus (le banc entier prend plus de cinq minutes).
if (Environment.GetEnvironmentVariable("RIGV3_CW_SEUL") is { Length: > 0 } seul)
{
    if (seul == "requisitions-copie") return await BancRequisitions.RejouerLaCopieAsync(racine);
    if (seul is "tirage-LPLURI" or "tirage-LDEC") return await BancRequisitions.RejouerLaCopieAsync(racine, seul["tirage-".Length..]);
    if (seul == "recherche-requi") await BancRequisitions.ChercherCommeRigAsync(Exiger, Note, 60);
    else if (seul == "guichet") await BancGuichet.JouerAsync(Exiger, racine);
    else if (seul == "volume") await BancVolume.JouerAsync(Exiger, racine);
    else if (seul == "consultation") await BancConsultation.JouerAsync(Exiger, racine);
    else if (seul == "jarvitel") await BancJarvitel.JouerAsync(Exiger, racine);
    else if (seul == "types") await BancTypesRecus.JouerAsync(Exiger, Note);
    else if (seul == "infogreffe") await BancReceptionInfogreffe.JouerAsync(Exiger, Note, racine);
    else await BancRequisitions.JouerAsync(Exiger, Note, racine);
    return echecs.Count == 0 ? 0 : 1;
}

// ============================================================ 1. REGLES

// --- Le jeu et la liste a l'ouverture : « À traiter », groupe par type.
var jeu = TraitementCommandes.JeuDemoCommandes();
Exiger(jeu.Count == 11, $"le jeu d'exemple porte 11 commandes (lu : {jeu.Count})");
var v2 = JeuDemo.CommandesWeb();
Exiger(Enumerable.Range(0, 4).All(i => jeu[i].Reference == v2[i].Numero
        && jeu[i].Siren == TraitementCommandes.Chiffres(v2[i].Siren)),
    "les 4 premieres sont les commandes des requisitions : memes numeros, memes SIREN (une seule verite)");

// Le tableau « À traiter » (maquette validee le 03/12/2026, plan « Commandes web : automate de traitement », lot 2) : les commandes
// a traiter ET la rejetee, la plus ancienne d'abord.
var aTraiter = TraitementCommandes.Ordonner(TraitementCommandes.Filtrer(jeu, TraitementCommandes.CriteresParDefaut()), TableauCommandes.ATraiter);
Exiger(aTraiter.Count == 9 && aTraiter.Count(c => c.Etat == EtatCommande.Rejetee) == 1 && aTraiter.All(c => c.Etat is EtatCommande.ATraiter or EtatCommande.Rejetee),
    $"a l'ouverture, le tableau « À traiter » : les 8 commandes a traiter et la rejetee ({aTraiter.Count})");
Exiger(aTraiter.Select(c => c.Date).SequenceEqual(aTraiter.Select(c => c.Date).Order()) && aTraiter[0].Reference == "IG-90601",
    "« À traiter » : la plus ancienne d'abord (la rejetee IG-90601 du 01/09)");
Exiger(new[] { FamilleCommande.EtatEndettement, FamilleCommande.EtatEndettementNonInscrit, FamilleCommande.EtatEndettementRequisition,
               FamilleCommande.Faillite, FamilleCommande.NonOpposition }.Select(f => TraitementCommandes.RangGroupe(TraitementCommandes.Groupe(f)))
           .SequenceEqual(new[] { 1, 1, 1, 4, 5 }),
    "rangs de couleur 1, 4, 5 comme NeoRIG ; les variantes non-inscrit et requisition prennent celle de l'etat d'endettement");
var validees = TraitementCommandes.JeuDemoCommandes();
validees.Single(c => c.Id == 1).Etat = EtatCommande.Validee;
validees.Single(c => c.Id == 1).DateTraitement = new DateTime(2026, 9, 3);
Exiger(TraitementCommandes.Ordonner(validees.Where(c => c.Etat == EtatCommande.Validee), TableauCommandes.Validee).Select(c => c.Id).SequenceEqual([1, 10]),
    "« Validée » : la plus recemment traitee d'abord (sa date de traitement, sinon sa date de commande)");

var tous = TraitementCommandes.CriteresParDefaut() with { Tableau = null };
Exiger(TraitementCommandes.Filtrer(jeu, tous).Count == 11, "sans tableau choisi, toutes les commandes");
Exiger(TraitementCommandes.Filtrer(jeu, tous with { Siren = "812 445" }).Count == 2, "filtre SIREN par chiffres, espaces ignores");
Exiger(TraitementCommandes.Filtrer(jeu, tous with { Reference = "ig-908" }).Count == 2, "filtre n° de commande, casse ignoree");
Exiger(TraitementCommandes.Filtrer(jeu, tous with { Famille = FamilleCommande.Faillite }).Count == 3, "filtre par type");
Exiger(TraitementCommandes.Filtrer(jeu, tous with { Du = new DateTime(2026, 9, 7), Au = new DateTime(2026, 9, 8) }).Count == 4,
    "filtre par periode, bornes comprises");
Exiger(TraitementCommandes.Resumer(TraitementCommandes.CriteresParDefaut()) == "Toutes · À traiter",
    "la loupe resume les criteres : « Toutes · À traiter »");
// La cle des criteres : la meme periode un an plus tot a le meme resume (jour/mois), pas la meme cle -- l'ecran y lit un filtre, et
// aucune pastille ne luit (web/src/ecrans/EcranCommandesWeb.test.tsx, « un an plus tot »).
var decembre = TraitementCommandes.CriteresParDefaut() with { Du = new DateTime(2026, 12, 1), Au = new DateTime(2026, 12, 31) };
var decembreAvant = decembre with { Du = new DateTime(2025, 12, 1), Au = new DateTime(2025, 12, 31) };
Exiger(TraitementCommandes.Resumer(decembre) == TraitementCommandes.Resumer(decembreAvant)
       && TraitementCommandes.Cle(decembre) != TraitementCommandes.Cle(decembreAvant)
       && TraitementCommandes.Cle(decembre) == TraitementCommandes.Cle(decembre with { }),
    "la cle des criteres garde l'annee que le resume perd ; memes criteres, meme cle");

// --- Les tuiles choisissent un TABLEAU (maquette validee le 03/12/2026) : toujours les quatre.
var onglets = TraitementCommandes.Onglets(jeu, TraitementCommandes.CriteresParDefaut());
var lusOnglets = string.Join(", ", onglets.Select(o => $"{TraitementCommandes.Libelle(o.Tableau)} {o.Nombre}"));
Exiger(lusOnglets == "À traiter 9, Mise en attente 1, Validée 1, Commandes manuelles 0",
    $"tuiles a l'ouverture : quatre tableaux et leur compte, la rejetee dans « À traiter » (lu : {lusOnglets})");
var ongletsFiltres = TraitementCommandes.Onglets(jeu, TraitementCommandes.CriteresParDefaut() with { Famille = FamilleCommande.NonOpposition });
Exiger(ongletsFiltres.Select(o => o.Nombre).SequenceEqual(new[] { 2, 1, 0, 0 }),
    "les comptes des tuiles suivent les autres criteres (type non-opposition : 2, 1, 0, 0)");
var avecSaisie = TraitementCommandes.JeuDemoCommandes();
var saisieGuichet = TraitementCommandes.NouvelleSaisie(avecSaisie);
Exiger(TraitementCommandes.Onglets(avecSaisie, TraitementCommandes.CriteresParDefaut()).LastOrDefault() == (TableauCommandes.Manuelles, 1)
       && TraitementCommandes.Tableau(saisieGuichet) == TableauCommandes.Manuelles,
    "une saisie au guichet (origine MAN) compte sous « Commandes manuelles », et seulement la");
saisieGuichet.Etat = EtatCommande.Validee;
Exiger(TraitementCommandes.Tableau(saisieGuichet) == TableauCommandes.Manuelles, "… validee, elle y reste : aucune commande manuelle n'est dans « Validée »");
var surRejetees = TraitementCommandes.SurOnglet(TraitementCommandes.CriteresParDefaut() with { Siren = "999" }, TableauCommandes.ATraiter);
Exiger(surRejetees.Tableau == TableauCommandes.ATraiter && surRejetees.Siren == "999"
        && TraitementCommandes.Filtrer(jeu, surRejetees).Single().Reference == "IG-90601",
    "une tuile remplace le tableau et garde les autres criteres");
var etiquettes = TraitementCommandes.Familles(jeu, TraitementCommandes.CriteresParDefaut() with { Famille = FamilleCommande.Faillite });
Exiger(etiquettes.Select(f => f.Nombre).SequenceEqual(new[] { 3, 1, 1, 2, 2 }),
    $"les etiquettes de famille comptent le tableau, sans la famille posee (lu : {string.Join(", ", etiquettes.Select(f => f.Nombre))})");
// La CAUSE d'un passage rate (maquette validee le 03/12/2026), deduite de sa raison -- mot pour mot, les manques de
// Metier/EscalierCommande.cs, interne a l'application -- et, pour la marche du dossier, du nombre de dossiers trouves ; un refus du
// serveur reste tel quel.
const string debiteurNonRetenu = "Retenez le débiteur dans le rapprochement pour rattacher la commande.";
const string dossierNonRetenu = "Sélectionnez le dossier concerné pour rattacher le certificat.";
const string sansTypeCoche = "Cochez un type de certificat pour lancer le contrôle de délivrance.";
const string aucunCertificat = "Aucun certificat n'est délivrable : la commande doit être rejetée.";
const string refusServeur = "La commande a déjà été traitée sur un autre poste.";
Exiger(TraitementCommandes.CauseAutomate(debiteurNonRetenu, 0) == "Aucun débiteur trouvé"
       && TraitementCommandes.CauseAutomate(debiteurNonRetenu, 2) == "Plusieurs débiteurs possibles"
       && TraitementCommandes.CauseAutomate(dossierNonRetenu, 0) == "Dossier du certificat introuvable"
       && TraitementCommandes.CauseAutomate(dossierNonRetenu, 3) == "Plusieurs dossiers possibles pour le certificat"
       && TraitementCommandes.CauseAutomate(sansTypeCoche, 1) == "Type de non-opposition à choisir"
       && TraitementCommandes.CauseAutomate(aucunCertificat, 1) == "Aucun certificat délivrable"
       && TraitementCommandes.CauseAutomate(refusServeur, 1) == refusServeur,
    "cause d'un passage rate : aucun / plusieurs debiteurs, dossier du certificat introuvable, type de non-opposition, aucun certificat ; "
    + "un refus du serveur tel quel");
Exiger(!TraitementCommandes.RechercheAffinee(TraitementCommandes.CriteresParDefaut())
        && TraitementCommandes.RechercheAffinee(TraitementCommandes.CriteresParDefaut() with { Reference = "IG" }),
    "la pastille « Rechercher » ne s'allume que pour un critere au-dela de l'onglet");

var c5 = jeu.Single(c => c.Id == 5);
Exiger(TraitementCommandes.LigneReference(c5) == "N° IG-90812 · 07/09/2026 · Infogreffe · CABINET FIDAL AMIENS",
    $"ligne sous le nom dans le panneau (lu : {TraitementCommandes.LigneReference(c5)})");
Exiger(TraitementCommandes.Precisions(c5) == "IG-90812 · 07/09 · 812 445 906", $"seconde ligne de la liste (lu : {TraitementCommandes.Precisions(c5)})");
Exiger(TraitementCommandes.Titre(c5) == "État d'endettement · N° IG-90812", "titre de l'en-tete : type · N°");
Exiger(TraitementCommandes.SousTitre(c5) == "07/09/2026 · Infogreffe", "sous-titre : date · origine");

// --- Rapprochement
var transnord = TraitementCommandes.RechercherPour(jeu.Single(c => c.Id == 2));
Exiger(transnord.Entites.Count == 2, "TRANSNORD : deux dossiers pour un SIREN, donc pas de rapprochement direct");
Exiger(!TraitementCommandes.EstRapprochementDirect(jeu.Single(c => c.Id == 2)), "… et pas de pastille verte");
var billards = TraitementCommandes.RechercherPour(jeu.Single(c => c.Id == 1));
Exiger(billards.Entites.Count == 1 && billards.Entites[0].Lignes.Count == 2,
    "AMIENS BILLARDS : un seul dossier, avec son siege et son etablissement");
Exiger(TraitementCommandes.EstRapprochementDirect(jeu.Single(c => c.Id == 1)), "… donc rapprochement direct");
Exiger(TraitementCommandes.Rechercher("", "eric").Entites.Select(e => e.Designation).SequenceEqual(new[] { "MARTIN Eric (EURL)" }),
    "recherche par raison sociale, accents et casse ignores");
Exiger(TraitementCommandes.Rechercher("", "RIC").Entites.Count == 0, "un mot cherche doit COMMENCER un mot de la designation");
var pasSiren = TraitementCommandes.Rechercher("12AB", "");
Exiger(pasSiren.Entites.Count == 0 && pasSiren.Message == "« 12AB » n'est pas un SIREN (9 chiffres au plus) : il n'est pas utilisé.",
    "un SIREN non numerique est refuse avec le message de NeoRIG");
var inconnu = TraitementCommandes.Rechercher("999888777", "DUVAL TRANSPORTS");
Exiger(inconnu.Entites.Count == 0 && inconnu.Message!.StartsWith("Aucun dossier RCS ni non-inscrit ne correspond"),
    "rien trouve : la creation du non-inscrit se fait dans RIG V2");

// LA VRAISEMBLANCE d'un dossier (Metier/VraisemblanceDossier.cs, demande du 17/12/2026 : « un champ qui propose la valeur la plus
// probable ») : ce qui classe les propositions du champ. Mesure sur la copie de dev : 140 des 150 commandes que l'automate rate ont un
// SIREN absent du greffe, et le nom le plus ressemblant y est une AUTRE societe (« LIFE 01 » / « LIFE 01 INVEST »). L'entree qui ferait
// echouer : un homonyme au SIREN different annonce « Probable » -- un certificat partirait sur la mauvaise societe.
Vraisemblance Vr(string siren, string nom, string sirenLu, string nomLu, bool radie = false, string gestion = "", string gestionLue = "2020B1")
    => VraisemblanceDossier.Evaluer(siren, nom, gestion, sirenLu, nomLu, gestionLue, radie);
var exact = Vr("318552007", "TRANSNORD SA", "318 552 007", "TRANSNORD SA");
var inverse = Vr("318550207", "Transnord", "318552007", "TRANSNORD SA");
var chiffre = Vr("318552008", "TRANSNORD", "318552007", "TRANSNORD SA");
var homonyme = Vr("843922113", "LIFE 01", "882875149", "LIFE 01 INVEST");
var memeNom = Vr("843922113", "LIFE 01", "882875149", "LIFE 01");
var sansSiren = Vr("", "GARAGE DU DRAC", "318552007", "SARL GARAGE DU DRAC");
Exiger(exact is { Pourcent: 100, Niveau: "Très probable", Conseil: null } && exact.Indices.All(i => i.Sorte == SorteIndice.Pareil),
    $"vraisemblance : meme SIREN et meme nom, 100 % ({exact.Pourcent} {exact.Niveau})");
Exiger(inverse.Probable && chiffre.Probable && inverse.Pourcent < exact.Pourcent
       && inverse.Indices[0] is { Texte: "SIREN à deux chiffres inversés", Sorte: SorteIndice.Proche }
       && chiffre.Indices[0] is { Texte: "SIREN à un chiffre près", Sorte: SorteIndice.Proche },
    $"vraisemblance : SIREN a un chiffre pres ou inverse et meme nom, probable, la raison dite ({inverse.Pourcent} « {inverse.Indices[0].Texte} », {chiffre.Pourcent})");
Exiger(new[] { homonyme, memeNom }.All(v => !v.Probable && v.Niveau == "À vérifier" && v.Indices[0] is { Texte: "SIREN différent", Sorte: SorteIndice.Different }
                                            && v.Conseil == "SIREN différent : sans doute une autre société."),
    $"vraisemblance : un homonyme au SIREN different n'est JAMAIS probable, meme au nom identique ({homonyme.Pourcent}, {memeNom.Pourcent})");
Exiger(sansSiren.Probable && sansSiren.Pourcent < 85 && sansSiren.Conseil == "Aucun SIREN à comparer : vérifiez l'adresse avant de retenir.",
    $"vraisemblance : sans SIREN recu, le nom seul fait un dossier probable, jamais « très probable » ({sansSiren.Pourcent})");
Exiger(Vr("318552007", "TRANSNORD SA", "318552007", "TRANSNORD SA", radie: true) is { Pourcent: 90 } radie && radie.Indices[^1].Texte == "Radié"
       && Vr("", "", "318552007", "SCI DU PARC", gestion: "2020 b 1") is { Probable: true, Indices: [{ Texte: "Même n° de gestion" }] },
    "vraisemblance : un dossier radie passe apres l'actif ; le n° de gestion recu designe son dossier");
Exiger(VraisemblanceDossier.SirenValide("318552007") && !VraisemblanceDossier.SirenValide("318552008") && !VraisemblanceDossier.SirenValide("31855200"),
    "cle du SIREN (Luhn) : un chiffre faux se voit sans chercher le dossier");
Exiger(VraisemblanceDossier.SirensProches("318552007") is { Count: > 80 } proches && proches.Contains("318550207") && !proches.Contains("318552007")
       && VraisemblanceDossier.SirensProches("18552007").Contains("018552007"),
    "SIREN proches : un chiffre change, deux voisins inverses, un chiffre perdu (le zero de tete) ; jamais lui-meme");
Exiger(VraisemblanceDossier.Ressemblance("Société Transports du Drac", "TRANSPORTS DU DRAC SARL") == 1
       && VraisemblanceDossier.Ressemblance("BOULANGERIE VERCORS", "GARAGE OISANS") < .3
       && VraisemblanceDossier.Ressemblance("FONCIERE SAINTEX", "FONCIÈRE SAINT-EX") is > .6 and < 1,
    "noms : les formes sociales et les articles ne comptent pas, une graphie voisine ressemble, deux noms etrangers non");
Exiger(TraitementCommandes.SousTypeDuProduit("CNO-RC") == SousTypeCno.ReductionCapital && TraitementCommandes.SousTypeDuProduit("cno-tup ") == SousTypeCno.TransmissionUniverselle
       && TraitementCommandes.SousTypeDuProduit("CNO-FS") == SousTypeCno.FusionScission && TraitementCommandes.SousTypeDuProduit("CNO-IP") == SousTypeCno.InjonctionDePayer
       && TraitementCommandes.SousTypeDuProduit("ET-CP") is null,
    "type de non-opposition : le code produit recu le nomme, comme NéoRIG (Certificats.cs:31-34)");

var entiteBillards = billards.Entites[0];
Exiger(TraitementCommandes.LignesVisibles(entiteBillards, false, false).Select(l => l.Nature).SequenceEqual(new[] { TraitementCommandes.NatureSiege }),
    "R1/R4 : par defaut, le siege seul");
Exiger(TraitementCommandes.LignesVisibles(entiteBillards, false, true).Count == 2, "R3 : « Tous les établissements » montre l'etablissement");
var b2 = TraitementCommandes.Entites.Single(e => e.Gestion == "004155");
Exiger(TraitementCommandes.LignesVisibles(b2, false, false).Count == 1, "R3 bis : un dossier sans siege montre ses etablissements d'office");
var ni = TraitementCommandes.Entites.Single(e => e.NonInscrit);
Exiger(TraitementCommandes.LignesVisibles(ni, false, false).Count == 0 && TraitementCommandes.LignesVisibles(ni, true, false).Count == 1,
    "R2 : les lignes debiteur n'apparaissent qu'avec « Tous les débiteurs »");
Exiger(TraitementCommandes.ResumeRapprochement(transnord.Entites, 2) == "2 ligne(s) · 2 PM · 0 NI", "resume du rapprochement (R7)");

var martin = TraitementCommandes.Entites.Single(e => e.Designation == "MARTIN Eric (EURL)");
Exiger(TraitementCommandes.Ecarts(jeu.Single(c => c.Id == 9), martin).SequenceEqual(new[] { "Raison sociale reçu : MARTIN ERIC ≠ MARTIN Eric (EURL)" }),
    "l'ecart de raison sociale est signale sur la cible retenue");
Exiger(TraitementCommandes.Ecarts(jeu.Single(c => c.Id == 1), entiteBillards).Count == 0, "aucun ecart quand tout concorde");
// Les marques de la « Correspondance » du debiteur : les memes comparaisons que les ecarts.
Exiger(TraitementCommandes.RaisonConcorde(jeu.Single(c => c.Id == 9), martin) == false
       && TraitementCommandes.SirenConcorde(jeu.Single(c => c.Id == 9), martin) is null
       && TraitementCommandes.SirenConcorde(jeu.Single(c => c.Id == 1), entiteBillards) == true
       && TraitementCommandes.RaisonConcorde(jeu.Single(c => c.Id == 1), entiteBillards) == true,
    "concordances : raison sociale differente (MARTIN), rien a comparer sans SIREN connu, tout concorde (AMIENS BILLARDS)");
// Le n° de gestion reçu (certificat de non-faillite SCI DU PARC, n° 6) face a celui du dossier.
var failliteParc = jeu.Single(c => c.Id == 6);
var dossierParc = TraitementCommandes.Entites.Single(e => e.Gestion == "004176");
Exiger(TraitementCommandes.GestionConcorde(failliteParc, dossierParc) == true
       && TraitementCommandes.GestionConcorde(failliteParc, entiteBillards) == false
       && TraitementCommandes.GestionConcorde(jeu.Single(c => c.Id == 1), entiteBillards) is null
       && TraitementCommandes.Ecarts(failliteParc, dossierParc).Count == 0
       && TraitementCommandes.Ecarts(failliteParc, entiteBillards).Last() == "N° de gestion reçu : 004176 ≠ 2026B01067",
    "n° de gestion : 004176 concorde avec son dossier, ecart « N° de gestion reçu : 004176 ≠ 2026B01067 » sinon, rien a comparer sans n° reçu");

// --- Controle de delivrance (DelivranceNonOpposition.Evaluer)
var batipro = TraitementCommandes.ControlerNonOpposition(jeu.Single(c => c.Id == 3));
Exiger(batipro.Issue == IssueDelivrance.Delivrance && batipro.Jours == 56 && TraitementCommandes.Delai(batipro) == "56 j ≥ 31 j",
    $"BATIPRO : formalite du 15/07, 56 j ≥ 31 j, delivrance (lu : {batipro.Issue} {batipro.Jours})");
var chenes = TraitementCommandes.ControlerNonOpposition(jeu.Single(c => c.Id == 7));
Exiger(chenes.Issue == IssueDelivrance.Reserve && TraitementCommandes.Delai(chenes) == "15 j < 31 j"
        && chenes.Motif == "Le délai depuis la dernière formalité n'est pas écoulé.",
    "LES TROIS CHENES : 15 j < 31 j, reserve « délai pas écoulé »");
var dt = TraitementCommandes.DateTravail;
Exiger(TraitementCommandes.ControlerNonOpposition(dt, dt, "", "", false, null).Motif == "Certificat non délivré : la commande ne porte ni SIREN ni n° d'affaire.",
    "ni SIREN ni n° d'affaire : refus, evalue en premier");
Exiger(TraitementCommandes.ControlerNonOpposition(dt, dt.AddDays(1), "1", null, true, dt).Issue == IssueDelivrance.Rejet,
    "commande datee apres la date de travail : refus");
Exiger(TraitementCommandes.ControlerNonOpposition(dt, dt, "123456789", null, false, null).Motif
        == "Certificat non délivré : aucune entreprise ne correspond au SIREN 123456789 de la commande.",
    "entreprise introuvable : refus qui cite le SIREN");
Exiger(TraitementCommandes.ControlerNonOpposition(dt, dt, "1", null, true, null).Issue == IssueDelivrance.Reserve,
    "aucune formalite : reserve, pas refus");
var posterieure = TraitementCommandes.ControlerNonOpposition(dt, dt, "1", null, true, dt.AddDays(3));
Exiger(posterieure.Issue == IssueDelivrance.Reserve && TraitementCommandes.Delai(posterieure) == "formalité postérieure",
    "formalite posterieure a la date de travail : reserve, sans delai negatif");

// --- Certificats de la famille faillite
var transnordSiege = TraitementCommandes.Entites.Single(e => e.Gestion == "004151");
var motifPc = TraitementCommandes.MotifBlocage(CertificatFaillite.NonFaillite, transnordSiege);
Exiger(motifPc == "Bloqué — procédure collective en cours et diffusable" && TraitementCommandes.OuvreLaBasculeFaillite(motifPc),
    "procedure collective : non-faillite bloquee, et la bascule « certificat de faillite » s'ouvre");
var motifRadie = TraitementCommandes.MotifBlocage(CertificatFaillite.NonFaillite, martin);
Exiger(motifRadie == "Bloqué — dossier radié" && !TraitementCommandes.OuvreLaBasculeFaillite(motifRadie),
    "dossier radie : refus, mais pas de bascule (le motif n'etablit pas la procedure)");
Exiger(TraitementCommandes.MotifBlocage(CertificatFaillite.NonRcs, entiteBillards) is not null
        && TraitementCommandes.MotifBlocage(CertificatFaillite.NonRcs, ni) is null,
    "non RCS : refuse a un dossier RCS, permis a un non-inscrit");
Exiger(TraitementCommandes.MotifBlocage(CertificatFaillite.NonFaillite, TraitementCommandes.Entites.Single(e => e.Gestion == "004176")) is null,
    "SCI DU PARC : non-faillite delivrable");

// --- Documents edites
var aucun = new Dictionary<CertificatFaillite, int>();
var c1 = jeu.Single(c => c.Id == 1);
Exiger(TraitementCommandes.Documents(c1, 0, 1, aucun, false, [], 0, false).Select(d => d.Document)
        .SequenceEqual(new[] { "Lettre d'accompagnement" }), "endettement sans type coche : la lettre seule");
Exiger(TraitementCommandes.Documents(c1, 4, 2, aucun, false, [], 0, false)[0] == new DocumentEdite("État d'endettement", "Sécurisé", 2, "types cochés"),
    "endettement : un etat securise, quantite commune aux types coches");
var faillite = TraitementCommandes.Documents(jeu.Single(c => c.Id == 2), 0, 0,
    new Dictionary<CertificatFaillite, int> { [CertificatFaillite.NonFaillite] = 1 }, true, [], 0, false);
Exiger(faillite[0] == new DocumentEdite("Certificat de faillite", "Sécurisé", 1, "délivré à la place du certificat de non-faillite"),
    "bascule cochee : le certificat de faillite remplace la non-faillite");
var cno = TraitementCommandes.Documents(jeu.Single(c => c.Id == 3), 0, 0, aucun, false,
    [SousTypeCno.ReductionCapital, SousTypeCno.InjonctionDePayer], 1, false);
Exiger(cno.Count == 2 && cno[0].Document == "Certificat de non-opposition (réduction de capital)",
    "non-opposition : CNO-IP n'est jamais edite ici");
Exiger(TraitementCommandes.Documents(jeu.Single(c => c.Id == 3), 0, 0, aucun, false, [SousTypeCno.ReductionCapital], 1, true)[0].Document
        == "Certificat d'opposition", "opposition formee : le certificat d'opposition remplace les non-oppositions");

// --- Transitions
Exiger(TraitementCommandes.Refus(c1, ActionCommande.Rejeter, "  ") == "Motif obligatoire pour un rejet.", "rejet sans motif : refuse");
Exiger(TraitementCommandes.Refus(c1, ActionCommande.Rejeter, new string('x', 501)) is not null, "motif de plus de 500 caracteres : refuse, jamais tronque");
Exiger(TraitementCommandes.Refus(c1, ActionCommande.MettreEnAttente, "") is null, "mise en attente : motif facultatif");
Exiger(TraitementCommandes.Refus(jeu.Single(c => c.Id == 7), ActionCommande.MettreEnAttente, "") is not null
        && TraitementCommandes.Refus(jeu.Single(c => c.Id == 7), ActionCommande.Valider, null) is null,
    "en attente : se valide ou se rejette, ne se remet pas en attente");
Exiger(TraitementCommandes.Refus(jeu.Single(c => c.Id == 10), ActionCommande.Valider, null) == "Cette commande est déjà traitée : aucune action possible.",
    "commande validee : consultation seule");

var ordre = aTraiter.Where(c => !c.EstTraitee).ToList();
Exiger(TraitementCommandes.Suivante(ordre, ordre[0])?.Id == ordre[1].Id, "apres un traitement, la suivante de la liste s'ouvre");
Exiger(TraitementCommandes.Suivante(ordre, ordre[^1]) is null, "apres la derniere, plus rien : « C'était la dernière commande de la liste. »");

var rejet = TraitementCommandes.Appliquer(jeu, c1, ActionCommande.Rejeter, " Doublon ", []);
Exiger(c1.Etat == EtatCommande.Rejetee && c1.Motif == "Doublon" && rejet == "Commande CW-2026-000412 rejetée.",
    "rejet : etat, motif nettoye, message de NeoRIG");

// --- Enveloppe : deux commandes du meme numero partent ensemble.
var c6 = jeu.Single(c => c.Id == 6);
var docs5 = TraitementCommandes.Documents(c5, 2, 1, aucun, false, [], 0, false);
var m5 = TraitementCommandes.Appliquer(jeu, c5, ActionCommande.Valider, null, docs5, "immobilier@fidal-amiens.fr");
Exiger(c5.Etat == EtatCommande.Validee && c5.EnvoiGroupeEnAttente
        && m5.Contains("Ils partiront dans la même enveloppe qu'une autre commande de ce numéro, encore à traiter.")
        && m5.EndsWith("Les documents partiront aussi par mail à immobilier@fidal-amiens.fr."),
    "valider la 1re de l'enveloppe : documents retenus, en attente de l'autre, mail annonce");
Exiger(TraitementCommandes.Filtrer(jeu, tous with { EnAttenteEnvoi = true }).Single().Id == 5, "« Validées en attente d'envoi » la retrouve");
Exiger(TraitementCommandes.EtatEnveloppe(TraitementCommandes.Enveloppe(jeu, c5)) == "1 à traiter avant l'envoi.", "l'enveloppe dit ce qui la retient");
var m6 = TraitementCommandes.Appliquer(jeu, c6, ActionCommande.Valider, null,
    TraitementCommandes.Documents(c6, 0, 0, new Dictionary<CertificatFaillite, int> { [CertificatFaillite.NonFaillite] = 1 }, false, [], 0, false));
Exiger(m6.EndsWith("Enveloppe envoyée : 2 commandes éditées ensemble.") && !c5.EnvoiGroupeEnAttente,
    "valider la derniere fait partir toute l'enveloppe");
Exiger(TraitementCommandes.EtatEnveloppe(TraitementCommandes.Enveloppe(jeu, c5)).StartsWith("Enveloppe envoyée"), "l'enveloppe se dit envoyee");

var jeu2 = TraitementCommandes.JeuDemoCommandes();
var c5b = jeu2.Single(c => c.Id == 5);
TraitementCommandes.Appliquer(jeu2, c5b, ActionCommande.Valider, null, docs5);
Exiger(TraitementCommandes.EnvoyerSansAttendre(jeu2, c5b) == "Enveloppe envoyée : 1 commande éditée." && !c5b.EnvoiGroupeEnAttente,
    "« Envoyer sans attendre » fait partir les validees sans attendre les autres");
Exiger(jeu2.Single(c => c.Id == 1).Etat == EtatCommande.ATraiter, "un jeu neuf a chaque ouverture : rien ne survit a la fermeture");

// --- Saisie au guichet
var saisie = TraitementCommandes.NouvelleSaisie(jeu2);
Exiger(saisie.Reference == "MAN-0001" && saisie.Etat == EtatCommande.SaisieManuelle && saisie.Origine == OrigineCommande.Guichet,
    "nouvelle commande au guichet : MAN-0001, en saisie");
Exiger(TraitementCommandes.Refus(saisie, ActionCommande.Valider, null) is not null, "une saisie non enregistree ne se valide pas");
Exiger(TraitementCommandes.EnregistrerSaisie(saisie) == "Saisissez une raison sociale ou un SIREN.", "enregistrer a vide : refuse");
saisie.Denomination = "BATIPRO SARL";
Exiger(TraitementCommandes.EnregistrerSaisie(saisie) == "Saisissez le nom du requérant.", "sans requerant : refuse");
saisie.Requerant = "M. DURAND";
Exiger(TraitementCommandes.EnregistrerSaisie(saisie) is null && saisie.Etat == EtatCommande.ATraiter, "saisie complete : la commande passe a traiter");
Exiger(TraitementCommandes.Documents(saisie, 1, 1, aucun, false, [], 0, false).Any(d => d.Document == "Facture"),
    "une commande du guichet porte sa facture");
Exiger(TraitementCommandes.NouvelleSaisie(jeu2).Reference == "MAN-0002", "la suivante prend MAN-0002");

// --- Coordonnees du destinataire
Exiger(TraitementCommandes.ControlerAdresse(jeu.Single(c => c.Id == 9).AdresseLivraison, "").Any(a => a.StartsWith("Ligne de plus de 34 caractères")),
    "une ligne de plus de 34 caracteres est signalee (la plieuse la couperait)");
Exiger(TraitementCommandes.ControlerAdresse(["a", "b", "c", "d", "e", "f", "g"], "").Any(a => a.Contains("7 lignes")), "plus de 6 lignes : signale");
Exiger(TraitementCommandes.ControlerAdresse(["a"], "Suisse").Any(a => a.Contains("hors de l'Union européenne")), "hors UE : signale");
Exiger(TraitementCommandes.ControlerAdresse(["BANQUE DU NORD", "80000 AMIENS"], "France").Count == 0, "une adresse correcte passe");

// --- Perimetre
Exiger(PerimetreProfil.Reserve(TraitementCommandes.CodeEcran).OrderBy(x => x).SequenceEqual(new[] { DomaineGed.Endettement, DomaineGed.Rcs }.OrderBy(x => x)),
    "perimetre : le RCS et l'endettement");

// ============================================================ 2. ATTEIGNABLE

// PORTAGE EN REACT (lot 2, 19/11/2026). L'ecran tenait en UN fichier .razor
// (balisage + @code). Il a ete coupe en trois : la coquille .razor qui montait
// l'ile React (retiree avec Blazor le 19/11/2026), web/src/ecrans/EcranCommandesWeb.tsx (le BALISAGE) et
// Pont/EcranCommandesWeb.cs (l'ETAT et les appels aux regles, l'ancien @code
// deplace tel quel dans SessionCommandesWeb). « ecran » designe donc desormais
// le .tsx ET le pont : ce que le .razor contenait a lui seul. Une regle de mise
// en page se lit dans le .tsx, un appel de regle dans le pont. La section 5 est
// neuve : elle JOUE les gestes par le pont et compare a TraitementCommandes.
// Lot 2 du passage a React (19/11/2026) : l'aiguillage est web/src/plan/Aiguillage.tsx,
// le catalogue vit dans Pont/PlanTravail.cs (le @code de Home.razor).
// Le catalogue des ecrans vit dans Pont/CatalogueEcrans.cs depuis le 20/11/2026 (sorti de
// PlanTravail.cs, lot 6 du plan « Vue du dossier ») : il est lu avec lui.
var home = File.ReadAllText(Path.Combine(racine, "Pont/PlanTravail.cs")) + Environment.NewLine + File.ReadAllText(Path.Combine(racine, "Pont/CatalogueEcrans.cs"));
var aiguillage = File.ReadAllText(Path.Combine(racine, "web/src/plan/Aiguillage.tsx"));
var ecranChemin = Path.Combine(racine, "Components/Ecrans/EcranCommandesWeb.razor");
var tsxChemin = Path.Combine(racine, "web/src/ecrans/EcranCommandesWeb.tsx");
var pontChemin = Path.Combine(racine, "Pont/EcranCommandesWeb.cs");
// Blazor est retire depuis le 19/11/2026 : plus de coquille .razor, l'ecran est React.
Exiger(!File.Exists(ecranChemin), "plus de coquille EcranCommandesWeb.razor : l'ecran est le .tsx");
Exiger(File.Exists(tsxChemin) && File.Exists(pontChemin), "l'ecran React EcranCommandesWeb.tsx et son pont Pont/EcranCommandesWeb.cs existent");
var tsx = File.Exists(tsxChemin) ? File.ReadAllText(tsxChemin) : string.Empty;
var pont = File.Exists(pontChemin) ? File.ReadAllText(pontChemin) : string.Empty;
// Le tableau, ses etiquettes et ses statistiques vivent dans leur composant (lot 2 du plan « Commandes web : automate de traitement » :
// commandesWeb/Tableaux.tsx) : leurs libelles en font partie.
var tableauxChemin = Path.Combine(racine, "web/src/ecrans/commandesWeb/Tableaux.tsx");
var ecran = tsx + "\n" + pont + "\n" + File.ReadAllText(Path.Combine(racine, "web/src/ecrans/commandesWeb/Consultation.tsx"))
            + "\n" + File.ReadAllText(Path.Combine(racine, "web/src/ecrans/commandesWeb/Decisions.tsx"))
            + "\n" + File.ReadAllText(Path.Combine(racine, "web/src/ecrans/commandesWeb/Coordonnees.tsx"))
            + "\n" + (File.Exists(tableauxChemin) ? File.ReadAllText(tableauxChemin) : string.Empty);
// Le CODE du .tsx, sans ses commentaires (son en-tete cite Metier/TraitementCommandes.cs).
var codeTsx = Regex.Replace(tsx, @"/\*[\s\S]*?\*/|//[^\n]*", "");
// Depuis le lot 2 du plan « Vue du dossier » (20/11/2026), l'ecran recoit en plus,
// FACULTATIF, le contexte de l'affaire d'ou on l'ouvre : il se monte toujours sans
// parametre obligatoire, et l'aiguillage le monte a la cle de cette affaire.
Exiger(Regex.IsMatch(tsx, @"export function EcranCommandesWeb\(\{ dossier = null \}: ProprietesEcranCommandesWeb\)")
       && Regex.IsMatch(tsx, @"export interface ProprietesEcranCommandesWeb \{\s*(?:/\*\*[^\n]*\*/\s*)?dossier\?: ContexteDossierVue \| null\s*\}"),
    "l'ecran React se monte sans parametre obligatoire, comme sa coquille le faisait (seul dossier?, l'affaire d'ou on l'ouvre)");
Exiger(Regex.IsMatch(aiguillage, @"case\s+'PROC_COMMANDES_WEB'\s*:(?:\s*//[^\n]*)*\s*return <EcranCommandesWeb key=\{cle\} dossier=\{dossier\} />"),
    "le plan de travail aiguille PROC_COMMANDES_WEB vers <EcranCommandesWeb />, avec le contexte de l'affaire");
// Le catalogue du menu de gauche vit dans Pont/MenuAccueil.cs depuis le lot 1 du
// passage a React (19/11/2026) : l'entree s'y lit, au meme format.
var menuAccueil = File.ReadAllText(Path.Combine(racine, "Pont/MenuAccueil.cs"));
Exiger(Regex.IsMatch(menuAccueil, @"new\(""Commandes web"",\s*""[^""]+"",\s*""PROC_COMMANDES_WEB""\)"), "le menu « Recevoir » porte l'entree « Commandes web »");
Exiger(!Regex.IsMatch(home, @"new\(""Commandes web"",\s*""[^""]+"",\s*""PROC_COMMANDES_WEB""\)"), "le plan de travail ne tient pas de copie de l'entree de menu");
Exiger(Regex.IsMatch(home, @"new\(""PROC_COMMANDES_WEB"",\s*""Commandes web""\)"), "le catalogue connait l'ecran");
// (Le « sujet Affaires » qui le rangeait dans le bandeau des ecrans voisins a ete
// retire avec ce bandeau, de tous les ecrans, le 19/11/2026 — conv-2010.)
Exiger(pont.Contains("TraitementCommandes.JeuDemoCommandes()") && pont.Contains("TraitementCommandes.Appliquer(")
        && pont.Contains("TraitementCommandes.ControlerNonOpposition(")
        && !codeTsx.Contains("TraitementCommandes") && !Regex.IsMatch(codeTsx, @"\bMath\.|new Date\(|\.sort\("),
    "l'ecran joue les regles de Metier/TraitementCommandes.cs, il n'en a pas de copie");
Exiger(tsx.Contains("'EcranCommandesWeb.Ouvrir'") && tsx.Contains("'EcranCommandesWeb.Agir'") && tsx.Contains("'EcranCommandesWeb.Fermer'")
        && pont.Contains("[JSInvokable(\"EcranCommandesWeb.Ouvrir\")]") && pont.Contains("[JSInvokable(\"EcranCommandesWeb.Agir\")]")
        && pont.Contains("[JSInvokable(\"EcranCommandesWeb.Fermer\")]"),
    "l'ecran React appelle les trois methodes de SON pont, et le pont les expose");
// La mise en page choisie au /draft du 19/11/2026 (« Proue », qui remplace la
// « Boite de tri » du 18/11) : la barre des listes (BarreListe.tsx) EN HAUT, une tuile chiffree
// (.rig-chiffre, grand rond et anneau) par onglet d'etat, puis la liste et le
// panneau A COTE ; decisions dans l'ordre de la maquette. En React, le panneau est
// le composant <Panneau>, pose dans la scene APRES la liste ; c'est lui qui porte
// rig-tcw__panneau. L'en-tete date + compte « à traiter » (.rig-proue) qui
// surmontait la recherche a ete retire (conv-2010) : il prenait de la place.
// Habit « Commande ouverte » (maquette 6 du /draft du 18/12/2026, conv-2786) : les tuiles deviennent les PASTILLES d'un bandeau
// (.rig-tcw__bandeau, jamais .rig-tcw__barre) avec l'automate au bout, et les familles (<Etiquettes>) descendent sous la scene.
Exiger(!codeTsx.Contains("rig-proue") && !codeTsx.Contains("rig-tcw__barre") && !pont.Contains("Proue(")
        && pont.Contains("TraitementCommandes.Onglets(") && pont.Contains("TraitementCommandes.Ordonner(") && tsx.Contains("geste('Basculer', 'RechercheOuverte')")
        // ({} : ce qui reste d'un commentaire JSX une fois les commentaires otes)
        && Regex.IsMatch(codeTsx, @"<div className=""rig-tcw""[^>]*>\s*(\{\}\s*)?<BarreListe\b")
        && Regex.IsMatch(tsx, @"<BarreListe\b[\s\S]*rig-tcw__bandeau[\s\S]*rig-tcw__tuiles[\s\S]*<Automate\b[\s\S]*rig-tcw__scene[\s\S]*rig-tcw__liste[\s\S]*<Tableau\b[\s\S]*<Panneau\b[\s\S]*<Etiquettes\b")
        && Regex.IsMatch(tsx, @"function\s+Tuile\b[\s\S]*?'rig-tcw__tuile', `rig-tcw__tuile--\$\{t\.etat\}`[\s\S]*?rig-tcw__tuile-nombre[\s\S]*?\{t\.nombre\}")
        && Regex.IsMatch(tsx, @"function\s+Panneau\b[\s\S]*?className=""rig-tcw__panneau rig-panneau"""),
    "mise en page « Proue », habit « Commande ouverte » : la barre en haut (sans en-tete au-dessus), le bandeau d'une pastille par tableau et de l'automate, le tableau et le panneau a cote, les familles en bas");
// Une tuile est un FILTRE : son clic remonte « ChoisirOnglet » avec son etat ; la
// barre remonte chaque frappe (« FiltrerRapide »). Le filtre est dans le pont.
Exiger(codeTsx.Contains("geste('ChoisirOnglet', t.etat)") && codeTsx.Contains("geste('FiltrerRapide', texte)")
        && pont.Contains("case \"FiltrerRapide\":") && !codeTsx.Contains("Deposer") && !pont.Contains("Deposer"),
    "les tuiles choisissent le tableau par « ChoisirOnglet », la barre filtre par « FiltrerRapide » ; plus aucun glisser-deposer");
var decisions = new[] { ">Rejeter…<", ">Mettre en attente…<", ">Valider<" }.Select(l => tsx.IndexOf(l, StringComparison.Ordinal)).ToList();
Exiger(decisions.All(i => i > 0) && decisions.SequenceEqual(decisions.Order()),
    "decisions dans l'ordre de la maquette : Rejeter…, Mettre en attente…, Valider");

// ============================================================ 3. THEMES

var css = File.ReadAllText(Path.Combine(racine, "wwwroot/rig-accueil.css"));
// Les commentaires retires d'abord : le selecteur lu s'etend jusqu'a l'accolade d'avant, et un commentaire qui cite rig-tcw
// au-dessus d'une regle d'un autre ecran la comptait parmi celles-ci (.rig-vged__entete et son --rig-vged-arrondi, jeton du
// dossier ouvert : « inconnu de la charte », 19/12/2026, plan-206476cf, lot 5).
var reglesTcw = Regex.Matches(Regex.Replace(css, @"/\*[\s\S]*?\*/", ""), @"([^{}]*rig-tcw[^{}]*)\{([^{}]*)\}")
    .Select(m => (Selecteur: m.Groups[1].Value.Trim(), Corps: m.Groups[2].Value)).ToList();
Exiger(reglesTcw.Count > 50, $"les styles de l'ecran sont dans rig-accueil.css ({reglesTcw.Count} regles)");
var enDur = reglesTcw.Where(r => Regex.IsMatch(r.Corps, @"#[0-9A-Fa-f]{3,8}\b|\brgba?\(|\bhsla?\(")).Select(r => r.Selecteur).ToList();
Exiger(enDur.Count == 0, "aucune couleur en dur : l'ecran suit les cinq themes"
    + (enDur.Count == 0 ? "" : " — en dur : " + string.Join(", ", enDur.Take(5))));
var jetons = reglesTcw.SelectMany(r => Regex.Matches(r.Corps, @"var\((--rig-[a-z0-9-]+)\)").Select(m => m.Groups[1].Value)).Distinct().ToList();
// La charte et sa feuille des panneaux (rig-panneaux.css, 19/12/2026, plan-206476cf : la matiere choisie a cote du theme).
var charte = File.ReadAllText(Path.Combine(racine, "wwwroot/rig-charte.css")) + File.ReadAllText(Path.Combine(racine, "wwwroot/rig-panneaux.css"));
// Ou par l'ecran lui-meme, dans ses propres regles : le halo de ses panneaux (--rig-panneau-halo, plan-206476cf, lot 5) est
// declare sur eux, expres hors de la portee (EcranCommandesWeb.test.tsx). Le banc le disait « inconnu » (lot 6, 19/12/2026) ;
// un jeton declare nulle part reste refuse.
var declares = reglesTcw.SelectMany(r => Regex.Matches(r.Corps, @"(--rig-[a-z0-9-]+)\s*:").Select(m => m.Groups[1].Value)).ToHashSet();
var inconnus = jetons.Where(j => !declares.Contains(j) && !Regex.IsMatch(charte, Regex.Escape(j) + @"\s*:")).ToList();
Exiger(inconnus.Count == 0, "chaque jeton employe est defini par la charte (et sa feuille des panneaux) ou par l'ecran"
    + (inconnus.Count == 0 ? "" : " — inconnus : " + string.Join(", ", inconnus)));

var classes = Regex.Matches(ecran, @"rig-tcw(?:__[a-z0-9-]+)?").Select(m => m.Value)
    .Where(c => !c.EndsWith('-')).Distinct().ToList();
var sansRegle = classes.Where(c => !Regex.IsMatch(css, @"\." + Regex.Escape(c) + @"(?![a-z0-9_-])")).ToList();
Exiger(sansRegle.Count == 0, $"chaque classe posee par l'ecran a sa regle ({classes.Count} classes)"
    + (sansRegle.Count == 0 ? "" : " — sans regle : " + string.Join(", ", sansRegle)));
var variantes = Enum.GetValues<EtatCommande>().Select(e => "rig-tcw__icone--" + TraitementCommandes.IconeEtat(e))
    .Concat(new[] { 1, 4, 5 }.Select(r => "rig-tcw__rang-" + r))
    .Concat(new[] { "succes", "info", "avertissement", "erreur" }.Select(s => "rig-tcw__message--" + s));
var variantesSansRegle = variantes.Where(v => !css.Contains("." + v + " ", StringComparison.Ordinal)).ToList();
Exiger(variantesSansRegle.Count == 0, "les classes composees (etat, rang, message) ont toutes leur regle"
    + (variantesSansRegle.Count == 0 ? "" : " — manque : " + string.Join(", ", variantesSansRegle)));

// ============================================================ 4. LIBELLES DE NeoRIG

// La source est NéoRIG A JOUR, la version serveur (origin/dev de D:\RIG-V3, plan-d8defb72) : la copie de travail de l'utilisateur peut
// etre en retard (mesure le 03/12/2026 : « Envoyer aussi par mail » y est encore, origin/dev l'a remplace par le mail par document).
var resx = @"D:\RIG-V3\src\RIG.Presentation.ViewModels\Resources\Rcs\CommandesWeb\Libelles.resx";
static string? ResxAJour()
{
    try
    {
        using var git = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git",
            ["-C", @"D:\RIG-V3", "show", "origin/dev:src/RIG.Presentation.ViewModels/Resources/Rcs/CommandesWeb/Libelles.resx"])
            { RedirectStandardOutput = true, StandardOutputEncoding = System.Text.Encoding.UTF8, UseShellExecute = false, CreateNoWindow = true });
        var texte = git!.StandardOutput.ReadToEnd();
        git.WaitForExit();
        return git.ExitCode == 0 && texte.Length > 0 ? texte : null;
    }
    catch (System.ComponentModel.Win32Exception) { return null; }
}
var texteResx = ResxAJour() ?? (File.Exists(resx) ? File.ReadAllText(resx) : null);
if (texteResx is not null)
{
    var valeurs = Regex.Matches(texteResx, @"<value>(.*?)</value>", RegexOptions.Singleline)
        .Select(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Value)).ToHashSet();
    var libelles = new[]
    {
        "Nouvelle commande saisie au guichet", "Rapprochement direct",
        "Coordonnées du destinataire", "Kbis", "État de synthèse", "Kbis hors ressort", "Synthèse RNE",
        "Mettre en attente…", "Rejeter…", "Valider", "Confirmer le rejet", "Confirmer la mise en attente",
        "Motif du rejet", "Motif de la mise en attente (facultatif)", "Saisir le motif…", "Date de travail",
        "Validées en attente d'envoi", "Tous les débiteurs", "Tous les établissements", "Types d'inscription commandés",
        "Contrôle de délivrance", "Type de certificat de non-opposition", "Données reçues",
        "Ce qui a été envoyé", "Aucune commande ne correspond aux critères.",
        "Délivrer le certificat de faillite", "Délivrer le certificat d'opposition", "Enregistrer la saisie", "Annuler la commande",
        // « Tout replier » n'y est pas : l'accordeon (conv-2024) replie ses groupes un a un.
        "Envoyer sans attendre", "Aperçu de l'enveloppe", "Enregistrer l'adresse", "Revenir à l'adresse reçue",
        "Informations saisies", "Certificats", "Dossier concerné", "Retenir", "Tout cocher",
    };
    // NéoRIG A JOUR n'a plus ces libelles (origin/dev lu le 03/12/2026, lot 2 du plan-d8defb72) : l'ecran les affiche encore, leurs
    // zones sont a reprendre par les lots qui les portent (3 : saisie au guichet ; 6 : adresse et enveloppe ; 9 : controle final). Dits
    // en note, nommes, tant qu'ils restent a l'ecran ; le reste de la liste est exige.
    string[] aReprendre = ["Date de travail", "Enregistrer la saisie", "Aperçu de l'enveloppe", "Informations saisies", "Tout cocher"];
    var depasses = aReprendre.Where(l => !valeurs.Contains(l)).ToList();
    if (depasses.Count > 0) Note("libelles de l'ecran que NéoRIG a jour n'a plus (a reprendre, lots 3, 6 et 9) : " + string.Join(" | ", depasses));
    var absentsResx = libelles.Where(l => !valeurs.Contains(l) && !aReprendre.Contains(l)).ToList();
    Exiger(absentsResx.Count == 0, $"les {libelles.Length} libelles de l'ecran sont ceux de Libelles.resx de NeoRIG"
        + (absentsResx.Count == 0 ? "" : " — absents de NeoRIG : " + string.Join(" | ", absentsResx)));
    var absentsEcran = libelles.Where(l => !ecran.Contains(l, StringComparison.Ordinal)).ToList();
    Exiger(absentsEcran.Count == 0, "… et l'ecran les affiche tels quels"
        + (absentsEcran.Count == 0 ? "" : " — absents de l'ecran : " + string.Join(" | ", absentsEcran)));
    var enums = Enum.GetValues<EtatCommande>().Select(TraitementCommandes.Libelle)
        .Concat(Enum.GetValues<FamilleCommande>().Select(TraitementCommandes.Libelle))
        .Concat(Enum.GetValues<SousTypeCno>().Select(TraitementCommandes.Libelle))
        .Concat(Enum.GetValues<CertificatFaillite>().Select(TraitementCommandes.Libelle)).ToList();
    var enumsAbsents = enums.Where(l => !valeurs.Contains(l)).ToList();
    Exiger(enumsAbsents.Count == 0, "les libelles d'etat, de type, de sous-type et de certificat sont ceux de NeoRIG"
        + (enumsAbsents.Count == 0 ? "" : " — absents : " + string.Join(" | ", enumsAbsents)));
}
else
{
    Note("D:\\RIG-V3 n'est pas lisible depuis ce poste : la fidelite des libelles a NeoRIG n'est pas jouee.");
}
// La marche « Édition » ne reprend plus la zone de NéoRIG (demande du 10/12/2026, conv-2445 : « faut pas que ça reprenne NéoRIG [...] on
// a un bloc édition dans la vue d'un dossier ») : elle monte le panneau Éditions de la vue du dossier (plan/Editions.tsx), `integre`.
{
    string[] zoneNeoRig = ["Appliquer à tous", "— courrier seul —", "Modèle du mail", "Adresse par défaut", "Garder par défaut", "EditionDocuments"];
    var restesNeoRig = zoneNeoRig.Where(l => ecran.Contains(l, StringComparison.Ordinal)).ToList();
    // Même balise, quel que soit l'ordre des attributs. La fonction actionsPiece contient
    // elle-même du JSX : ne pas confondre sa flèche ou ses boutons avec la fin du panneau.
    // EcranCommandesWeb.test.tsx vérifie le montage dans la 3e marche et clique « Voir ».
    var panneauIntegre = Regex.Matches(codeTsx, @"<EditionsDossier\b(?:[^<>]|(?<==)>)*")
        .Any(m => Regex.IsMatch(m.Value, @"\sintegre(?=\s|/|$)") &&
                  m.Value.Contains("editions={pied.edition.editions}") && m.Value.Contains("plan={agirPiece}") &&
                  Regex.IsMatch(m.Value, @"\sactionsPiece=\{\s*\w+\s*=>"));
    Exiger(restesNeoRig.Count == 0 && panneauIntegre,
        "la marche « Édition » monte le panneau Éditions du dossier, sans rien de la zone NéoRIG"
        + (restesNeoRig.Count == 0 ? "" : " — encore là : " + string.Join(" | ", restesNeoRig)));
}

// ============================================================ 5. GESTES JOUES PAR LE PONT
// EcranCommandesWeb.Agir(session, geste, valeur) est l'appel que fait React a
// chaque clic ou frappe. Chaque vue rendue est comparee a ce que
// TraitementCommandes calcule lui-meme sur un jeu TEMOIN, traite en parallele.

var temoin = TraitementCommandes.JeuDemoCommandes();
var defaut = TraitementCommandes.CriteresParDefaut();
List<CommandeRecue> OrdreTemoin(CriteresCommandes cr) =>
    TraitementCommandes.Ordonner(TraitementCommandes.Filtrer(temoin, cr), cr.Tableau ?? TableauCommandes.ATraiter);
List<int> Ids(CriteresCommandes cr) => OrdreTemoin(cr).Select(c => c.Id).ToList();
string OngletsTemoin(TableauCommandes actif) => string.Join(", ", TraitementCommandes.Onglets(temoin, defaut)
    .Select(o => $"{TraitementCommandes.Libelle(o.Tableau)} {o.Nombre}{(o.Tableau == actif ? "*" : "")}"));

var vue = await EcranCommandesWeb.Ouvrir();
VueCommandesWeb Geste(string geste, object? valeur = null) =>
    vue = EcranCommandesWeb.Agir(vue.Session, geste, JsonSerializer.SerializeToElement(valeur));
// Proue : une tuile = un tableau (maquette validee le 03/12/2026), que les etiquettes de famille filtrent.
string OngletsLus() => string.Join(", ", vue.Tuiles.Select(o => $"{o.Libelle} {o.Nombre}{(o.Actif ? "*" : "")}"));
LigneCw[] LignesLues() => vue.Lignes;
IEnumerable<int> IdsLus() => LignesLues().Select(l => l.Id);
string? OngletActif() => vue.Tuiles.SingleOrDefault(o => o.Actif)?.Etat;

var aTraiterOuverture = vue.Tuiles.Single(o => o.Etat == "ATraiter");
Exiger(vue.Tableau == "ATraiter" && aTraiterOuverture is { Nombre: 9, Detail: "dont 1 rejetée(s)" }
       && OngletsLus() == OngletsTemoin(TableauCommandes.ATraiter),
    $"joue : a l'ouverture, le tableau « À traiter » (8 a traiter et la rejetee), sa tuile active (lu : {OngletsLus()})");
Exiger(IdsLus().SequenceEqual(Ids(defaut))
       && LignesLues().All(l => l.Precisions == TraitementCommandes.Precisions(temoin.Single(c => c.Id == l.Id))
                           && l.Direct == TraitementCommandes.EstRapprochementDirect(temoin.Single(c => c.Id == l.Id))
                           && l.Reference == temoin.Single(c => c.Id == l.Id).Reference
                           && l.Date == temoin.Single(c => c.Id == l.Id).Date.ToString("dd/MM/yyyy")),
    "joue : le tableau suit l'ordre de Ordonner ; date, reference, precisions et pastilles sont celles de TraitementCommandes");
// Sans base, aucun passage de l'automate : chaque commande a traiter « pas encore passée », la rejetee son motif ; statistiques a zero.
Exiger(LignesLues().All(l => temoin.Single(c => c.Id == l.Id) is var c
                             && (c.Etat == EtatCommande.Rejetee ? l is { SorteRaison: "rejet" } && l.Raison == TraitementCommandes.RaisonRejet(c)
                                                                : l is { Raison: TraitementCommandes.PasEncorePassee, SorteRaison: "attente" }))
       && vue.Statistiques is { Reussies: 0, Ratees: 0, Taux: 0, NonPassees: 8, Raisons.Length: 0 },
    "joue : « À traiter » sans automate — chaque commande « pas encore passée », la rejetee son motif, statistiques a zero");
// Les etiquettes de famille : « Toutes » puis chaque famille, comptees dans le tableau ; une etiquette filtre, la meme la retire.
Exiger(vue.Etiquettes.Select(e => (e.Famille, e.Nombre)).SequenceEqual(
           [("", Ids(defaut).Count), .. TraitementCommandes.Familles(temoin, defaut).Select(f => (f.Famille.ToString(), f.Nombre))])
       && vue.Etiquettes.Single(e => e.Active).Famille == "",
    $"joue : les etiquettes de famille, « Toutes » active, comptent le tableau (lu : {string.Join(", ", vue.Etiquettes.Select(e => $"{e.Libelle} {e.Nombre}"))})");
Geste("ChoisirFamille", "NonOpposition");
var surOpposition = defaut with { Famille = FamilleCommande.NonOpposition };
Exiger(IdsLus().SequenceEqual(Ids(surOpposition)) && LignesLues().Length is > 0 and < 9
       && vue.Etiquettes.Single(e => e.Active).Famille == "NonOpposition" && vue.Recherche.Famille == "NonOpposition"
       && OngletsLus() == string.Join(", ", TraitementCommandes.Onglets(temoin, surOpposition)
              .Select(o => $"{TraitementCommandes.Libelle(o.Tableau)} {o.Nombre}{(o.Tableau == TableauCommandes.ATraiter ? "*" : "")}")),
    $"joue : l'etiquette « Non-opposition » filtre le tableau ({LignesLues().Length} ligne(s) sur 9) et recompte les tuiles");
Geste("ChoisirFamille", "NonOpposition");
Exiger(IdsLus().SequenceEqual(Ids(defaut)) && vue.Etiquettes.Single(e => e.Active).Famille == "" && vue.Recherche.Famille == "",
    "joue : la meme etiquette une seconde fois retire le filtre");
// « Lancer l'automate » sans base : rien n'est confie, le message le dit, la liste ne bouge pas.
Geste("LancerAutomate");
Exiger(vue.Message is { Texte: SessionCommandesWeb.SansAutomate, Severite: "info" } && IdsLus().SequenceEqual(Ids(defaut)),
    "joue : « Lancer l'automate » sans base le dit, rien ne change");
// L'interrupteur « Automate » n'existe pas sans base (aucun reglage du greffe a lire) ; son geste, joue quand meme, le dit.
Exiger(vue.AutomateAllume is null, "joue : sans base, pas d'interrupteur « Automate »");
Geste("BasculerAutomate", true);
Exiger(vue.Message is { Texte: SessionCommandesWeb.SansAutomate, Severite: "info" } && vue.AutomateAllume is null && IdsLus().SequenceEqual(Ids(defaut)),
    "joue : « BasculerAutomate » sans base le dit, rien ne change");
Geste("FermerMessage");
// Chaque tuile, CLIQUEE, montre son tableau dans l'ordre de Ordonner ; son nombre est celui du tableau, les statistiques ne sont
// que dans « À traiter », et les parts des anneaux font le tout.
var tuilesFausses = new List<string>();
foreach (var t in vue.Tuiles.ToList())
{
    Geste("ChoisirOnglet", t.Etat);
    var surTableau = TraitementCommandes.SurOnglet(defaut, Enum.Parse<TableauCommandes>(t.Etat));
    if (OngletActif() != t.Etat || vue.Tableau != t.Etat || !IdsLus().SequenceEqual(Ids(surTableau)) || LignesLues().Length != t.Nombre
        || vue.Panneau is not null || (vue.Statistiques is not null) != (t.Etat == "ATraiter"))
        tuilesFausses.Add(t.Etat);
}
Geste("ChoisirOnglet", "ATraiter");
Exiger(tuilesFausses.Count == 0 && vue.Tuiles.Sum(o => o.Part) is >= 99 and <= 101,
    $"joue : chaque tuile montre son tableau (Ordonner), les statistiques dans « À traiter » seul, et les anneaux font 100 % (fausses : "
    + string.Join(", ", tuilesFausses) + ")");

Geste("ChoisirOnglet", "Validee");
Exiger(OngletActif() == "Validee" && IdsLus().SequenceEqual(new[] { 10 }) && LignesLues()[0] is { ValideePar: "—", Raison: null },
    "joue : la tuile « Validée » ne montre que IG-90655, son agent inconnu de l'exemple (« — ») ; aucune raison");
// Choisir une commande d'un AUTRE tableau (un membre d'enveloppe) active sa tuile.
Geste("Choisir", 11);
Exiger(OngletActif() == "ATraiter" && vue.Panneau?.Id == 11 && vue.Panneau.Traitee is { Rejetee: true } && vue.Panneau.Raison is null
       && LignesLues().Single(l => l.Active).Id == 11,
    "joue : choisir la commande rejetee IG-90601 depuis « Validée » ouvre son panneau et active « À traiter », ou elle est en surbrillance");
Geste("FermerPanneau");

Geste("Basculer", "RechercheOuverte");
Geste("Texte", new { champ = "SirenCherche", valeur = "812 445" });
Geste("Rechercher");
var critSiren = defaut with { Siren = "812 445" };
Exiger(vue.RechercheOuverte && vue.RechercheAffinee && vue.ResumeCriteres == TraitementCommandes.Resumer(critSiren)
       && vue.CriteresAppliques == TraitementCommandes.Cle(critSiren)
       && IdsLus().SequenceEqual(Ids(critSiren)) && LignesLues().Length > 0,
    $"joue : la saisie d'un SIREN puis « Rechercher » filtre comme Filtrer (lu : {LignesLues().Length} ligne(s), « {vue.ResumeCriteres} »)");
Geste("Texte", new { champ = "SirenCherche", valeur = "" });
Geste("Rechercher");
Exiger(!vue.RechercheAffinee && IdsLus().SequenceEqual(Ids(defaut)), "joue : SIREN efface, la liste revient entiere");

var c1t = temoin.Single(c => c.Id == 1);
Geste("Choisir", 1);
Exiger(vue.Panneau is { } p1 && p1.Titre == TraitementCommandes.Titre(c1t) && p1.Reference == TraitementCommandes.LigneReference(c1t)
       && p1.Rapprochement is { Entites.Length: 1 } && !vue.RechercheOuverte && p1.Raison == TraitementCommandes.PasEncorePassee,
    "joue : choisir une commande ouvre son panneau (titre, reference, rapprochement de TraitementCommandes, la raison en tete) et replie la recherche");
// « Correspondance » du debiteur (/draft du 19/11/2026) : la commande face a chaque
// dossier trouve ; la recherche reste repliee tant qu'un dossier est trouve.
Exiger(vue.Panneau!.Rapprochement is { Debiteur: true, RechercheOuverte: false, Message: null } r1
       && r1.CommandeSiren == TraitementCommandes.FormaterSiren(c1t.Siren) && r1.CommandeRaison == c1t.Denomination
       && r1.Entites.Single() is { NbAdresses: 2, NbInscriptions: 17, SirenConcorde: true, RaisonConcorde: true,
                                    Ecarts.Length: 0, Lignes.Length: 1 },
    "correspondance : commande face au dossier (SIREN et raison sociale concordent, 2 adresses, 17 inscriptions), recherche repliee");
Geste("Basculer", "RechercheRapprochementOuverte");
Exiger(vue.Panneau!.Rapprochement!.RechercheOuverte, "correspondance : « Chercher un autre dossier » deplie la recherche");
Geste("Basculer", "RechercheRapprochementOuverte");
// La meme Correspondance pour le dossier concerne (non-opposition, faillite) : la
// faillite SCI DU PARC (n° 6) face a son dossier, recherche repliee ; et CHAQUE
// dossier trouve porte ses ecarts, meme non retenu (avant : seul le retenu).
var c6t = temoin.Single(c => c.Id == 6);
Geste("Choisir", 6);
Exiger(vue.Panneau!.Rapprochement is { Debiteur: false, Faillite: true, RechercheOuverte: false, Message: null } r6
       && r6.CommandeSiren == TraitementCommandes.FormaterSiren(c6t.Siren) && r6.CommandeRaison == c6t.Denomination
       && r6.CommandeGestion == "004176"
       && r6.Entites.Single() is { Gestion: "004176", SirenConcorde: true, RaisonConcorde: true, GestionConcorde: true,
                                    Ecarts.Length: 0, Retenue: false, Distinctions.Length: 0 },
    "correspondance : la faillite SCI DU PARC face au dossier 004176 (n° de gestion, SIREN et raison sociale concordent), recherche repliee");
Geste("Basculer", "RechercheRapprochementOuverte");
Exiger(vue.Panneau!.Rapprochement!.RechercheOuverte, "correspondance : le dossier concerne deplie aussi sa recherche");
Geste("Texte", new { champ = "RechSiren", valeur = "" });
Geste("Texte", new { champ = "RechRaison", valeur = "AMIENS BILLARDS" });
Geste("RelancerRapprochement");
var autres = vue.Panneau!.Rapprochement!.Entites;
Exiger(autres.Length == 1 && autres.All(e => !e.Retenue && e.RaisonConcorde == false && e.SirenConcorde == false
                                            && e.GestionConcorde == false
                                            && e.Ecarts.SequenceEqual(TraitementCommandes.Ecarts(c6t, TraitementCommandes.Entite(e.Cle)!))
                                            && e.Ecarts.Contains("Raison sociale reçu : SCI DU PARC ≠ AMIENS BILLARDS")
                                            && e.Ecarts.Contains("N° de gestion reçu : 004176 ≠ 2026B01067")),
    "correspondance : le dossier AMIENS BILLARDS trouve pour la faillite SCI DU PARC porte ses ecarts sans etre retenu (lu : "
    + string.Join(" ; ", autres.Select(e => $"{e.Cle}={string.Join("|", e.Ecarts)}")) + ")");
// Ce qui departage des dossiers trouves ne se montre que s'ils concordent TOUS :
// un dossier seul (SCI DU PARC, AMIENS BILLARDS) ou des dossiers en ecart (les deux
// TRANSNORD SA cherches pour la faillite SCI DU PARC) n'ont rien a departager.
Geste("Texte", new { champ = "RechRaison", valeur = "TRANSNORD" });
Geste("RelancerRapprochement");
var enEcart = vue.Panneau!.Rapprochement!.Entites;
Exiger(autres.Single().Distinctions.Length == 0
       && enEcart.Length == 2 && enEcart.All(e => e.Ecarts.Length > 0 && e.Distinctions.Length == 0 && e.Lignes.All(l => !l.Distingue)),
    "distinctions : rien a departager pour un dossier seul ni pour des dossiers en ecart (lu : "
    + string.Join(" ; ", enEcart.Select(e => $"{e.Cle}={string.Join("|", e.Distinctions)}")) + ")");
// La faillite TRANSNORD SA (n° 2) trouve 004151 (siege, BOVES) et 004155
// (etablissement, ABBEVILLE), sans ecart : chaque carte met en avant son n° de
// gestion et son adresse, pas le SIREN ni la raison sociale qu'ils partagent.
Geste("Choisir", 2);
var concordants = vue.Panneau!.Rapprochement!.Entites;
Exiger(concordants.Length == 2
       && concordants.All(e => e.Ecarts.Length == 0 && e.Distinctions.SequenceEqual(new[] { "gestion", "adresse" })
                               && e.Lignes.Length == 1 && e.Lignes.All(l => l.Distingue)),
    "distinctions : les deux dossiers TRANSNORD SA concordants se departagent par n° de gestion et adresse (lu : "
    + string.Join(" ; ", concordants.Select(e => $"{e.Cle}={string.Join("|", e.Distinctions)}")) + ")");
// Le face-a-face et le champ du dossier sans serveur (Pont/EcranCommandesWebPropositions.cs) : meme regle, sur le jeu d'exemple.
var rf = vue.Panneau!.Rapprochement!;
Exiger(rf.Face is { LienGestion: "absent", LienSiren: "pareil", LienRaison: "pareil", Ressemblance: 100 } && rf.Propositions.Length == 2
       && rf.Propositions[0] is { Marque: "Le plus probable" } && rf.Propositions[0].Cle == rf.Face.Dossier.Cle && rf.Face.Dossier.Distinctions.Length == 2
       && rf.Pourquoi == "2 dossiers répondent, un seul est attendu : c'est à vous de choisir.",
    $"face-a-face : TRANSNORD SA face a son dossier le plus vraisemblable, l'autre dans le champ (« {rf.Pourquoi} », {rf.Face?.Dossier.Cle})");
Geste("Comparer", rf.Propositions[1].Cle);
Exiger(vue.Panneau!.Rapprochement is { ARetenue: false, Face: { } change } && change.Dossier.Cle == rf.Propositions[1].Cle,
    "face-a-face : prendre l'autre dossier dans le champ le compare sans le retenir");
Geste("Proposer", "amiens bil");
Exiger(vue.Panneau!.Rapprochement is { TexteDossier: "amiens bil", Propositions: [{ Designation: "AMIENS BILLARDS", Marque: null }] } && vue.Panneau.Rapprochement.Face!.Dossier.Cle == rf.Propositions[1].Cle,
    "face-a-face : taper cherche d'autres dossiers, sans changer celui qu'on compare");
Geste("Proposer", "");
Exiger(vue.Panneau!.Rapprochement!.Propositions.Length == 2, "face-a-face : champ vide, les propositions de la commande reviennent");
Geste("Choisir", 1);
Geste("OuvrirBande", "Rejeter");
Exiger(vue.Panneau?.Pied?.Bande is { Rejet: true, ConfirmerRefuse: true }, "joue : la bande de rejet s'ouvre, confirmation fermee sans motif");
Geste("Decider", "Rejeter");
Exiger(vue.Message is { Texte: "Motif obligatoire pour un rejet.", Severite: "avertissement" } && vue.Panneau?.Id == 1,
    "joue : rejeter sans motif est refuse, la commande reste ouverte");
Geste("Texte", new { champ = "MotifSaisi", valeur = " Doublon " });
Exiger(vue.Panneau?.Pied?.Bande is { ConfirmerRefuse: false, MotifSaisi: " Doublon " }, "joue : le motif saisi ouvre la confirmation");
var suivante = TraitementCommandes.Suivante(OrdreTemoin(defaut), c1t);
var attenduRejet = TraitementCommandes.Appliquer(temoin, c1t, ActionCommande.Rejeter, " Doublon ", []);
Geste("Decider", "Rejeter");
Exiger(vue.Message is { Severite: "succes" } m1 && m1.Texte == attenduRejet && suivante is not null && vue.Panneau?.Id == suivante.Id,
    $"joue : avec un motif, le rejet passe (« {attenduRejet} ») et la suivante s'ouvre");
Exiger(OngletsLus() == OngletsTemoin(TableauCommandes.ATraiter) && IdsLus().SequenceEqual(Ids(defaut))
       && LignesLues().Single(l => l.Id == c1t.Id) is { SorteRaison: "rejet", Raison: "Rejetée : Doublon" },
    $"joue : la rejetee reste dans « À traiter », avec son motif (lu : {OngletsLus()})");

Geste("NouvelleCommande");
Exiger(vue.Panneau?.Saisie is not null && OngletActif() == "Manuelles"
       && vue.Message?.Texte.StartsWith("Commande MAN-0001 créée") == true,
    "joue : « Nouvelle commande saisie au guichet » ouvre la saisie MAN-0001 dans « Commandes manuelles »");
Geste("EnregistrerSaisie");
Exiger(vue.Message is { Texte: "Saisissez une raison sociale ou un SIREN.", Severite: "avertissement" },
    "joue : enregistrer une saisie vide est refuse");
Geste("ChoisirTypeSaisi", "Faillite");
Geste("Texte", new { champ = "Denomination", valeur = "BATIPRO SARL" });
Geste("Texte", new { champ = "Requerant", valeur = "M. DURAND" });
Exiger(vue.Panneau?.Saisie is { Famille: "Faillite", Denomination: "BATIPRO SARL", Requerant: "M. DURAND" },
    "joue : la saisie au guichet (type choisi, raison sociale, requerant) est retenue");
Geste("EnregistrerSaisie");
Exiger(vue.Message is { Texte: "Commande MAN-0001 enregistrée.", Severite: "succes" } && OngletActif() == "Manuelles"
       && vue.Panneau is { Saisie: null, Nom: "BATIPRO SARL" } && LignesLues().Single(l => l.Active).Etat == "À traiter",
    "joue : la saisie complete est enregistree, passe « À traiter » et reste dans « Commandes manuelles »");
// Le temoin suit la meme saisie, par Metier directement.
var saisieTemoin = TraitementCommandes.NouvelleSaisie(temoin);
saisieTemoin.Famille = FamilleCommande.Faillite;
saisieTemoin.Denomination = "BATIPRO SARL";
saisieTemoin.Requerant = "M. DURAND";
Exiger(TraitementCommandes.EnregistrerSaisie(saisieTemoin) is null
       && IdsLus().SequenceEqual(Ids(defaut with { Tableau = TableauCommandes.Manuelles }))
       && vue.Tuiles.Single(t => t.Etat == "Manuelles").Nombre == 1,
    $"joue : la commande du guichet prend sa place dans « Commandes manuelles », comme Ordonner (lu : {string.Join(",", IdsLus())})");

Geste("OuvrirCoordonnees");
Geste("Adresse", new { cle = "Voie", valeur = new string('X', 40) });
Exiger(vue.Coordonnees is { } co1 && co1.Alertes.Any(a => a.StartsWith("Ligne de plus de 34 caractères")),
    "joue : une ligne d'adresse trop longue est signalee dans « Coordonnées du destinataire »");
Geste("FermerCoordonnees");
Exiger(vue.Coordonnees is null, "joue : « Fermer » referme les coordonnees");

// ---- L'ESCALIER (/draft du 19/11/2026, conv-1993, direction « Escalier ») : trois
// marches (dossier, choix, edition) qui sont les morceaux de la regle qui ferme
// Valider. Une session NEUVE : le jeu d'exemple tel qu'a l'ouverture.
EcranCommandesWeb.Fermer(vue.Session);
vue = await EcranCommandesWeb.Ouvrir();
// a) Pour chaque commande de la liste : le compte affiche AVANT de l'ouvrir est celui
//    de son escalier A L'OUVERTURE, et Valider se ferme sur le manque de la premiere
//    marche non faite, mot pour mot (une seule regle, pas deux qui divergent).
foreach (var ligne in LignesLues().Where(l => l.Avancement is not null).ToList())
{
    var avant = ligne.Avancement;
    Geste("Choisir", ligne.Id);
    var pe = vue.Panneau!;
    var faites = pe.Etapes.Count(e => e.Faite);
    var manque = pe.Etapes.FirstOrDefault(e => !e.Faite)?.Manque;
    Exiger(pe.Etapes.Length == 3 && avant == $"{faites}/3" && ligne.Prete == (faites == 3)
           && pe.Etapes.All(e => e.Faite == (e.Manque is null))
           && pe.Pied!.Blocage == manque && pe.Pied.Avancement == (manque is null ? "" : $"{faites} / 3"),
        $"escalier : {ligne.Nom} n° {ligne.Id} — liste « {avant} », marches {faites}/3, Valider fermé sur « {pe.Pied?.Blocage} »");
}
// b) SCI DU PARC (etat d'endettement, IG-90812) : le debiteur manque, types et edition sont prets.
Geste("Choisir", 5);
Exiger(vue.Panneau!.Etapes.Select(e => $"{e.Nom}|{e.Faite}|{e.Resume}").SequenceEqual(new[]
       {
           "Débiteur|False|", "Types d'inscription commandés|True|NP, Z · Qté 1", "Édition|True|Édition : 2 document(s)",
       })
       && vue.Panneau.Etapes[0].Manque == "Retenez le débiteur dans le rapprochement pour rattacher la commande."
       && LignesLues().Single(l => l.Id == 5).Avancement == "2/3" && !vue.Panneau.ChoixDeplie,
    "escalier : SCI DU PARC — Débiteur à faire, Types « NP, Z · Qté 1 » et Édition prêts, liste « 2/3 » (lu : "
    + string.Join(" ; ", vue.Panneau.Etapes.Select(e => $"{e.Nom}|{e.Faite}|{e.Resume}")) + ")");
// c) Une marche faite se replie ; « Modifier » la rouvre, et choisir une commande la replie.
Geste("Basculer", "ChoixDeplie");
Exiger(vue.Panneau!.ChoixDeplie, "escalier : « Modifier » rouvre la marche des types");
// d) Decocher tous les types : la marche du choix ET l'edition tombent, avec le motif de toujours.
Geste("CocherTous", false);
Exiger(vue.Panneau!.Etapes.Select(e => e.Faite).SequenceEqual(new[] { false, false, false })
       && vue.Panneau.Pied!.Blocage == "Retenez le débiteur dans le rapprochement pour rattacher la commande."
       && vue.Panneau.Etapes[1].Manque == "Cochez au moins un type d'inscription, avec une quantité."
       && LignesLues().Single(l => l.Id == 5).Avancement == "0/3",
    "escalier : sans type coché, Types et Édition passent à faire, et la liste le suit (« 0/3 »)");
Geste("CocherTous", true);
// e) Types coches mais quantite a zero : le choix est fait, il n'y a rien a editer.
Geste("Compteur", new { cible = "QuantiteInscriptions", sens = "valeur" });
Exiger(vue.Panneau!.Etapes.Select(e => e.Faite).SequenceEqual(new[] { false, true, false })
       && vue.Panneau.Etapes[2].Manque == "Cochez au moins un type d'inscription, avec une quantité.",
    "escalier : quantité à zéro — Types reste fait, l'Édition manque");
Geste("Compteur", new { cible = "QuantiteInscriptions", sens = "valeur" });
// f) Retenir le seul dossier trouve : les trois marches sont faites, Valider s'ouvre.
Geste("Retenir", vue.Panneau!.Rapprochement!.Entites.Single().Cle);
Exiger(vue.Panneau!.Etapes.All(e => e.Faite) && vue.Panneau.Etapes[0].Resume == "SCI DU PARC"
       && vue.Panneau.Pied!.Blocage is null && vue.Panneau.Pied.Avancement == ""
       && LignesLues().Single(l => l.Id == 5) is { Avancement: "3/3", Prete: true },
    "escalier : débiteur retenu — 3/3, Valider ouvert, la ligne passe « prête »");
Geste("Choisir", 6);
Exiger(!vue.Panneau!.ChoixDeplie && LignesLues().Single(l => l.Id == 5).Avancement == "3/3",
    "escalier : une autre commande s'ouvre repliée ; SCI DU PARC garde son dossier retenu dans la liste");
// g) Une commande traitee n'a ni marches ni compte.
Geste("ChoisirOnglet", "Validee");
Exiger(LignesLues().Length > 0 && LignesLues().All(l => l.Avancement is null && !l.Prete),
    "escalier : une commande traitée n'affiche aucun compte");

// ---- RECHERCHE EN PILULE (« Proue », /draft du 19/11/2026) : un seul champ,
// applique a chaque frappe, qui cherche dans la raison sociale, le n° de commande
// et le SIREN. Une session NEUVE, comparee a un jeu NEUF filtre par Metier
// directement (le temoin du haut a deja rejete IG-90601 et saisi MAN-0001).
EcranCommandesWeb.Fermer(vue.Session);
vue = await EcranCommandesWeb.Ouvrir();
var neuf = TraitementCommandes.JeuDemoCommandes();
List<int> IdsNeufs(CriteresCommandes cr) =>
    TraitementCommandes.Ordonner(TraitementCommandes.Filtrer(neuf, cr), cr.Tableau ?? TableauCommandes.ATraiter).Select(c => c.Id).ToList();
string TuilesNeuves(CriteresCommandes cr) => string.Join(", ", TraitementCommandes.Onglets(neuf, cr)
    .Select(o => $"{TraitementCommandes.Libelle(o.Tableau)} {o.Nombre}{(o.Tableau == TableauCommandes.ATraiter ? "*" : "")}"));
// a) Une raison sociale, sans la casse : la liste ET les tuiles se recomptent ; la
//    commande ouverte reste ouverte.
Geste("Choisir", 1);
Geste("FiltrerRapide", "parc");
var surParc = defaut with { Texte = "parc" };
Exiger(vue.Rapide == "parc" && IdsLus().SequenceEqual(IdsNeufs(surParc)) && LignesLues().Length > 0
       && LignesLues().All(l => l.Nom.Contains("PARC", StringComparison.Ordinal))
       && OngletsLus() == TuilesNeuves(surParc) && vue.Panneau?.Id == 1,
    $"pilule : « parc » ne garde que les PARC, recompte les tuiles et laisse la commande ouverte (lu : {string.Join(",", IdsLus())} | {OngletsLus()})");
// b) Un n° de commande, en minuscules.
Geste("FiltrerRapide", "ig-90812");
Exiger(IdsLus().SequenceEqual(IdsNeufs(defaut with { Texte = "ig-90812" })) && IdsLus().Contains(5),
    $"pilule : « ig-90812 » trouve la commande IG-90812 (lu : {string.Join(",", IdsLus())})");
// c) Un SIREN tape avec ses espaces.
var avecSiren = neuf.First(c => c.Etat == EtatCommande.ATraiter && c.Siren.Length == 9);
var sirenTape = $"{avecSiren.Siren[..3]} {avecSiren.Siren[3..6]}";
Geste("FiltrerRapide", sirenTape);
Exiger(IdsLus().SequenceEqual(IdsNeufs(defaut with { Texte = sirenTape })) && IdsLus().Contains(avecSiren.Id),
    $"pilule : « {sirenTape} » trouve {avecSiren.Denomination} par son SIREN (lu : {string.Join(",", IdsLus())})");
// d) La recherche detaillee garde le texte de la pilule ; l'effacer rend tout.
Geste("Rechercher");
var garde = vue.Rapide == sirenTape && IdsLus().SequenceEqual(IdsNeufs(defaut with { Texte = sirenTape }));
Geste("FiltrerRapide", "");
Exiger(garde && vue.Rapide == "" && IdsLus().SequenceEqual(IdsNeufs(defaut)) && OngletsLus() == TuilesNeuves(defaut),
    "pilule : « Rechercher » garde le texte de la pilule ; l'effacer rend la liste et les tuiles entieres");
// e) La regle seule : accents ignores ; un texte qui n'est pas fait de chiffres ne
//    cherche pas dans le SIREN.
var accent = new CommandeRecue { Denomination = "SOCIÉTÉ GÉNÉRALE", Reference = "IG-91004", Siren = "552120222" };
Exiger(TraitementCommandes.Correspond(accent, "societe gen") && TraitementCommandes.Correspond(accent, "552 120")
       && TraitementCommandes.Correspond(accent, "ig-910") && !TraitementCommandes.Correspond(accent, "X-55212")
       && TraitementCommandes.Correspond(accent, "  "),
    "pilule : « societe gen » trouve SOCIÉTÉ GÉNÉRALE, « 552 120 » son SIREN, et « X-55212 » ne le cherche pas dans le SIREN");
// f) La syntaxe de la loupe de NéoRIG (PR 1951 : LectureSaisieCommandesWeb.cs, commandes-web-loupe-saisie-unique.md ; lot 3 du
//    plan-d8defb72) : chaque terme exigé dans n'importe quel ordre, « + » sépare des éléments, "mots exacts" entiers et dans l'ordre,
//    le SIREN reconnu (groupes de 3, NIC ignoré, entre guillemets), le n° de suivi cherché ; « + "" » seul ne filtre rien.
var loupe = new CommandeRecue { Denomination = "JEAN-PAUL MARTIN BOULANGERIE", Reference = "UZSHT", NumeroSuivi = "14390194", Siren = "384087284" };
Exiger(TraitementCommandes.Correspond(loupe, "boulangerie + martin") && TraitementCommandes.Correspond(loupe, "martin jean")
       && TraitementCommandes.Correspond(loupe, "\"jean paul\"") && !TraitementCommandes.Correspond(loupe, "\"paul jean\"")
       && !TraitementCommandes.Correspond(loupe, "boulangerie + pizza") && TraitementCommandes.Correspond(loupe, "14390194")
       && TraitementCommandes.Correspond(loupe, "uzs") && TraitementCommandes.Correspond(loupe, "384 087 284 00012")
       && !TraitementCommandes.Correspond(loupe, "384087285") && TraitementCommandes.Correspond(loupe, "\"384 087 284\"")
       && TraitementCommandes.Correspond(loupe, " + \"\" "),
    "pilule, la syntaxe de NéoRIG : « boulangerie + martin » et « martin jean » (tous exigés, ordre libre), « \"jean paul\" » trouve JEAN-PAUL "
    + "mais pas « \"paul jean\" », le n° de suivi, le SIREN en groupes avec son NIC ou entre guillemets ; « + \"\" » ne filtre rien");
var deuxMots = neuf.First(c => c.Etat == EtatCommande.ATraiter && TraitementCommandes.Normaliser(c.Denomination).Split(' ').Length >= 2);
var motsDeux = TraitementCommandes.Normaliser(deuxMots.Denomination).Split(' ');
var aRebours = $"{motsDeux[^1].ToLowerInvariant()} + {motsDeux[0].ToLowerInvariant()}";
Geste("FiltrerRapide", aRebours);
Exiger(IdsLus().SequenceEqual(IdsNeufs(defaut with { Texte = aRebours })) && IdsLus().Contains(deuxMots.Id),
    $"pilule, par l'écran : « {aRebours} » trouve {deuxMots.Denomination} (les éléments à rebours) (lu : {string.Join(",", IdsLus())})");
Geste("FiltrerRapide", "");

var gesteInconnu = false;
try { Geste("GesteQuiNExistePas"); }
catch (ArgumentException) { gesteInconnu = true; }
Exiger(gesteInconnu, "un geste inconnu est une erreur franche, jamais ignore en silence");
var sessionCw = vue.Session;
EcranCommandesWeb.Fermer(sessionCw);
var fermee = false;
try { EcranCommandesWeb.Agir(sessionCw, "Rechercher", JsonSerializer.SerializeToElement<object?>(null)); }
catch (InvalidOperationException) { fermee = true; }
Exiger(fermee, "une session fermee ne repond plus");

// --- « CRÉER LE NON-INSCRIT… » SANS BASE (lot 3 du plan-0bad6f9f) : le non-inscrit est cree EN MEMOIRE, puis retenu. Le jeu d'exemple
// trouve un dossier a chacune de ses commandes : la session joue ici deux commandes que rien ne rattache, l'une avec l'adresse de l'entreprise
// lue dans son flux, l'autre sans. L'ENTREE QUI LE REND ROUGE : sans le geste, rien n'est retenu ; sans la confirmation, « Créer » partirait seul.
{
    CommandeRecue SansDossier(int id, string siren, string nom, RigV3.Contrats.EcransMain.AdresseEntreprise? adresse) => new()
    {
        Id = id, Reference = $"IG-NI-{id}", Date = new DateTime(2026, 9, 8, 9, 0, 0), Famille = FamilleCommande.EtatEndettement,
        Origine = OrigineCommande.Infogreffe, Etat = EtatCommande.ATraiter, Denomination = nom, Siren = siren, TypesRecus = ["SS"],
        AdresseEntreprise = adresse,
    };
    var session = EcranCommandesWeb.Sessions.Ouvrir(new SessionCommandesWeb(
        [SansDossier(901, "527700001", "ZEPHYR ATELIER", new("8 rue de l'Atelier", "80000", "AMIENS")), SansDossier(902, "741200005", "OPALE BOUTIQUE", null)],
        LectureEcransMain.Demo, null));
    VueCommandesWeb Joue(string geste, object? valeur = null) => EcranCommandesWeb.Agir(session, geste, JsonSerializer.SerializeToElement(valeur));
    var numero = $"{TraitementCommandes.DateTravail.Year}NI00001";
    var offerte = Joue("Choisir", 901);
    var sansConfirmation = Joue("CreerNonInscrit");
    var confirmee = Joue("OuvrirCreationNonInscrit");
    var annulee = Joue("AnnulerCreationNonInscrit");
    Joue("OuvrirCreationNonInscrit");
    var creeeDemo = Joue("CreerNonInscrit");
    Exiger(offerte.Panneau?.Rapprochement?.Creation is { Denomination: "ZEPHYR ATELIER", Siren: "527 700 001", Adresse: "8 rue de l'Atelier 80000 AMIENS", Motif: null, Ouverte: false }
           && sansConfirmation.Panneau?.Rapprochement is { ARetenue: false } && confirmee.Panneau?.Rapprochement?.Creation?.Ouverte == true
           && annulee.Panneau?.Rapprochement is { ARetenue: false, Creation.Ouverte: false }
           && creeeDemo.Message?.Texte == "Non-inscrit créé. Le non-inscrit créé est la cible du rattachement."
           && creeeDemo.Panneau?.Rapprochement is { ARetenue: true, RienNeCorrespond: false, Creation: null, Retenue: { Code: var code, Designation: "ZEPHYR ATELIER" } }
           && code == numero,
        $"joue sans base : « Créer le non-inscrit… » s'ouvre sur ce qu'il cree, Annuler ne retient rien, « Créer » cree {numero} en memoire et le retient, "
        + $"son numero dans la ligne retenue, pas dans le message de NéoRIG (message « {creeeDemo.Message?.Texte} », "
        + $"retenu « {creeeDemo.Panneau?.Rapprochement?.Retenue?.Code} »)");
    var sansAdresseDemo = Joue("Choisir", 902);
    var essaiDemo = Joue("OuvrirCreationNonInscrit");
    var forceDemo = Joue("CreerNonInscrit");
    Exiger(sansAdresseDemo.Panneau?.Rapprochement?.Creation is { Motif: RigV3.Contrats.EcransMain.NonInscritCree.AdresseRequise, Adresse: "—" }
           && essaiDemo.Message?.Texte == RigV3.Contrats.EcransMain.NonInscritCree.AdresseRequise && forceDemo.Panneau?.Rapprochement?.ARetenue == false,
        $"joue sans base : sans adresse de l'entreprise, le refus de NéoRIG en bulle, rien ne se cree (« {essaiDemo.Message?.Texte} »)");
    // Le message de la reprise (la route n'ecrit rien : un non-inscrit portait deja ce SIREN), et celui d'une creation sans SIREN : les
    // phrases de NéoRIG au mot pres (Libelles.resx:581-592, MessageDeCreation de ActionsNonInscritRapprochement.cs:182-187), sans numero.
    Exiger(SessionCommandesWeb.MessageCreation(new(1, "2020NI00002", Repris: true, PersonneMoraleSupposee: false))
               == "Non-inscrit déjà connu pour ce SIREN : il est repris, rien n'a été créé."
           && SessionCommandesWeb.MessageCreation(new(2, "2025NI00264", Repris: false, PersonneMoraleSupposee: true))
               == "Non-inscrit créé. Le non-inscrit créé est la cible du rattachement. "
                  + "Sans SIREN, le non-inscrit est enregistré comme personne morale : vérifiez ce point.",
        "les messages de NéoRIG : repris, ou cree et cible du rattachement ; sans SIREN, la phrase sur la personne morale");
    EcranCommandesWeb.Fermer(session);
}

// ============================================================ 6. REJETER EN BASE (BaseRejet.cs, lot 1 du plan-d8defb72)
// LE PROGRAMME FERME PUIS ROUVERT (plan-faba250a, lot 7), sans base : la commande ouverte et ce qui y est prepare reviennent.
{
    JsonElement Reprise(SaisieDeSession? saisie) => JsonSerializer.SerializeToElement(saisie ?? new(new { }), new JsonSerializerOptions(JsonSerializerDefaults.Web));
    var v = await EcranCommandesWeb.Ouvrir();
    VueCommandesWeb Joue(string geste, object? valeur = null) => v = EcranCommandesWeb.Agir(v.Session, geste, JsonSerializer.SerializeToElement(valeur));
    Exiger(v.Saisie is null, "reprise : ecran neuf, rien a garder");
    var ouverte = v.Lignes.First(l => TraitementCommandes.JeuDemoCommandes().First(c => c.Id == l.Id).Famille == FamilleCommande.EtatEndettement).Id;
    Exiger(Joue("Choisir", ouverte).Saisie is null, "reprise : ouvrir une commande n'est pas une saisie");
    var entite = v.Panneau!.Rapprochement!.Entites[0].Cle;
    Joue("Retenir", entite);
    var type = v.Panneau!.Types!.Items.First(i => !i.Regroupement).Code;
    Joue("CocherType", new { code = type, coche = false });
    Joue("Compteur", new { cible = "QuantiteInscriptions", sens = "plus" });
    Joue("OuvrirCoordonnees");
    Joue("Adresse", new { cle = "Voie", valeur = "12 rue Corrigee" });
    Joue("OuvrirBande", "MettreEnAttente");
    Joue("Texte", new { champ = "MotifSaisi", valeur = "piece attendue" });
    var avant = v;
    var gardee = Reprise(v.Saisie);
    EcranCommandesWeb.Fermer(v.Session);
    v = await EcranCommandesWeb.RouvrirAsync(null, null, gardee);
    Exiger(avant.Saisie is not null && v.Panneau?.Id == ouverte && v.Panneau.Rapprochement?.Retenue?.Code == avant.Panneau!.Rapprochement!.Retenue!.Code
           && v.Panneau.Types?.Quantite == 2 && v.Panneau.Types.Items.Single(i => i.Code == type).Coche == false
           && v.Panneau.Pied?.Bande is { MotifSaisi: "piece attendue", Rejet: false }
           && v.Coordonnees?.Champs.Single(c => c.Cle == "Voie").Valeur == "12 rue Corrigee" && Reprise(v.Saisie).GetRawText() == gardee.GetRawText(),
        $"reprise : la commande, son dossier, ses types, sa quantite, son motif et son adresse corrigee reviennent (lu : {v.Panneau?.Id}, {v.Panneau?.Rapprochement?.Retenue?.Designation})");
    var decidee = Joue("Decider", "MettreEnAttente");
    Exiger(decidee.Message?.Severite == "succes" && decidee.Saisie is null, "reprise : decidee, il n'y a plus rien a garder");
    EcranCommandesWeb.Fermer(v.Session);
    v = await EcranCommandesWeb.Ouvrir();
    Joue("NouvelleCommande");
    Joue("ChoisirTypeSaisi", "Faillite");
    Joue("Texte", new { champ = "Denomination", valeur = "SAISIE AU GUICHET" });
    gardee = Reprise(v.Saisie);
    EcranCommandesWeb.Fermer(v.Session);
    v = await EcranCommandesWeb.RouvrirAsync(null, null, gardee);
    Exiger(v.Panneau?.Saisie is { Famille: "Faillite", Denomination: "SAISIE AU GUICHET" }, "reprise : la commande saisie au guichet revient");
    EcranCommandesWeb.Fermer(v.Session);
}

await BancRejet.JouerAsync(Exiger, racine);

// ============================================================ 7. LES DOCUMENTS DE LA VALIDATION EN BASE (BaseDocuments.cs, lot 2 du plan-d8defb72)
await BancDocuments.JouerAsync(Exiger, racine);

// ============================================================ 8. L'AUTOMATE DES COMMANDES WEB EN BASE (BaseAutomate.cs, lot 1 du plan-e1519f1d)
await BancAutomate.JouerAsync(Exiger, racine);

// ============================================================ 9. LA SAISIE AU GUICHET EN BASE (BaseGuichet.cs, lot 3 du plan-d8defb72)
await BancGuichet.JouerAsync(Exiger, racine);
await BancAdresses.JouerAsync(Exiger, racine);
await BancEnveloppes.JouerAsync(Exiger, racine);
await BancVolume.JouerAsync(Exiger, racine); // 10. plus de commandes que le plafond de la liste (BaseVolume.cs, lot 4 du plan-e1519f1d)

// ============================================================ 11. CRÉER LE NON-INSCRIT D'UNE COMMANDE EN BASE (BaseCreationNonInscrit.cs, lot 2 du plan-0bad6f9f)
await BancCreationNonInscrit.JouerAsync(Exiger, racine);
await BancConsultation.JouerAsync(Exiger, racine);

// ============================================================ 12. LES OUTILS DES COMMANDES WEB DE JARVITEL EN BASE (BaseJarvitel.cs, lot 2 du plan-a1f4ec4b)
await BancJarvitel.JouerAsync(Exiger, racine);

// ============================================================ 13. LES RÉQUISITIONS COMPARÉES À RIG v2 (BaseRequisitions.cs, lot 1 du plan-9ec7f16d)
await BancRequisitions.JouerAsync(Exiger, Note, racine);
await BancRequisitions.ChercherCommeRigAsync(Exiger, Note, 12);

// ============================================================ 14. CHAQUE TYPE DE COMMANDE REÇU, JOUÉ SUR LA COPIE DE DEV (BaseTypesRecus.cs, même lot)
await BancTypesRecus.JouerAsync(Exiger, Note);

// ============================================================ 15. LES COMMANDES D'INFOGREFFE REÇUES SANS RIG v2 (BaseReceptionInfogreffe.cs, lot 20 du même plan)
await BancReceptionInfogreffe.JouerAsync(Exiger, Note, racine);

Console.WriteLine();
if (echecs.Count == 0)
{
    Console.WriteLine("VERT : l'ecran des commandes web tient ses regles.");
    return 0;
}
Console.WriteLine($"ROUGE : {echecs.Count} regle(s) non tenue(s).");
foreach (var e in echecs) Console.WriteLine("  - " + e);
return 1;
