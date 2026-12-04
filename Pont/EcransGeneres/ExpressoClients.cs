using System.Globalization;

namespace RigV3Desktop.Pont.EcransGeneres;

// LES CLIENTS ET LES TIERS PAYEURS DE L'EXPRESSO (plan-0b5d53ce, lot 21, « Expresso 2/6 », 04/12/2026, choix de l'utilisateur du 03/12 :
// l'Expresso EN ENTIER). Source faisant foi : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso
// (menu : frmLeft.frm, Case « PAYEURLISTE » -> frmPayeurListe, « CLIDIVERS », « CLIGESTION », « CLIRELEVE »...).
// Ecrans de ce fichier : PROC_GCLIENT (liste des clients en compte, lecture), PROC_GESTTIERSPAYEURS (tiers payeurs) et PROC_RELCLI (relevé de compte, repris de l'ancien code retiré le 03/12 :
// EcrivainRelevesClients.cs, LecteurRelevesClients.cs). Lecteur des tiers payeurs : LecteurClientsExpresso.cs ; geste : EcrivainTiersPayeursExpresso.cs.
// Ajoutés au même lot (copie run-1700035da4de-1, répartition du chef conv-687) : PROC_CLIBALANCE (balance, LecteurBalanceClients.cs, EcrivainBalanceClients.cs),
// PROC_CLIETIQUETTE (étiquettes, LecteurEtiquettesClients.cs, EcrivainEtiquettesClients.cs), PROC_CLIEVOLSOLDE (évolution du CA, LecteurEvolutionSoldeClients.cs,
// EcrivainEvolutionSoldeClients.cs) et PROC_CLILISTE (liste imprimée, LecteurListeClients.cs, EcrivainListeClients.cs). Les autres fenêtres du lot 21
// (relance, clients divers, mandataires, avocats, trop-perçus, provisions) sont dans l'autre copie (répartition du chef, msg-6afbb1ff).
// Rangés au menu par Pont/MenuAccueil.cs (opération « Clients en compte »), sinon le ménage du 03/12 les retire.
// fix-ok: cause mesuree le 04/12/2026 : l'insertion du descripteur du releve (awk) l'avait placee avant la liste des descripteurs, le fichier
// ne compilait pas dans l'ordre voulu ; reconstruit, puis compiler.ps1 = 0 et EcransGeneresBaseCheck vert (jeux PROC_RELCLI, PROC_GESTTIERSPAYEURS).
// Supprimer les clients cochés (PROC_GCLIENT) : écrit par EcrivainClientsExpresso.cs. NON FAIT, NOMMÉ : « Générer les mots de passe » (PROC_GCLIENT) :
// la V3 ne garde aucun mot de passe (SOC-001 CA08, docs/reconstruction/recopie.md:762) ; l'écrire serait une décision de sécurité, à prendre par l'utilisateur.
//
// Les lignes d'exemple sont ANONYMES (noms fictifs) : la base du greffe les remplace quand le lecteur répond.
// fix-ok: cause mesurée par tests/EcransGeneresCheck le 04/12/2026 (lot 21) : le titre d'un descripteur doit être le libellé de son entrée de
// menu (PROC_GCLIENT « Liste des clients », PROC_RELCLI « Relevé de compte ») ; une File doit avoir des sections et une ligne de démonstration ;
// le geste d'une question de confirmation doit être dans Gestes (PROC_GCLIENT) ; 6 à 15 lignes de démonstration (PROC_GESTTIERSPAYEURS, 3 lues).
public sealed class DomaineExpressoClients : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            // frmListeClients.frm (« Charger », ChargeList :842-930) : les clients en compte, par statut et type de compte, puis par critère.
            // La liste s'ouvre vide (CmdCharger_Click :300-302). Lecteur : LecteurClientsEnCompte (LecteurClientsExpresso.cs).
            // Titre = le libellé de l'entrée du menu (« Liste des clients », Pont/MenuAccueil.cs, opération « Clients en compte »).
            Code = "PROC_GCLIENT", Titre = "Liste des clients", Sujet = "clients en compte",
            // « Supprimer les clients cochés » (cmdSupprimer_Click :566-699) : écrit par EcrivainClientsExpresso.cs, tous les clients cochés
            // ensemble, chaque refus en rouge sur sa ligne. La fiche d'un client se lit et se modifie dans « Fiche client » (PROC_FCLIENT) :
            // une File n'ouvre pas de fiche sur une ligne.
            Forme = FormeEcran.File,
            Recherche = "Rechercher un client par son abrégé…",
            Criteres = ["Compte", "Intitulé", "Statut", "Type de compte"],
            Valider = "Supprimer les clients cochés",
            // Le geste nommé : sans lui dans Gestes, sa question de confirmation n'a pas de geste (EcransGeneresCheck).
            Gestes = ["Supprimer les clients cochés"],
            // frmListeClients.frm:662 : la question avant la suppression ; {lignes} cite les clients cochés.
            Confirmations = new Dictionary<string, string> { ["Supprimer les clients cochés"] = "Vous êtes sur le point de supprimer {lignes}. Confirmez-vous la suppression ?" },
            Rang = 2,
            Etats = EtatsEcran.Trois("Bloqué", "En sommeil", "Actif"),
            Groupes = ["Clients en compte"],
            // Une File a ses sections : ce qui se coche, ce qui refuse une suppression (VB6 :591-648), ce qu'elle supprime (:669-697).
            Sections =
            [
                Marche("Sélection", "Les clients se cochent dans la liste. Seul un compte PC se supprime (frmListeClients.frm:591) ; « Nouveau » et « Ouvrir » se font dans « Fiche client ».", true,
                    "Case à cocher", "Compte", "Intitulé"),
                Marche("Refus avant suppression", "Un client coché est refusé, en rouge et avec son motif, s'il a une facture, un encaissement, une procédure collective, une prévention ou un répertoire (:599-648). Une seule ligne refusée et rien n'est supprimé.", false,
                    "Motif du refus"),
                Marche("Suppression", "Supprimer les clients cochés : leurs adresses, leurs contacts et leurs soldes, puis le client (:669-697). Une confirmation précède (:662).", false,
                    "Confirmation"),
            ],
            Lignes =
            [
                Ligne("Client démo 1", "compte standard · actif", "Clients en compte", "Validee", 0, 1),
                Ligne("Client démo 2", "compte PC · avec une facture", "Clients en compte", "EnCours", 0),
                Ligne("Client démo 3", "compte PC · prévention liée", "Clients en compte", "EnCours", 0, 1),
                Ligne("Client démo 4", "compte PC · sans lien", "Clients en compte", "AFaire"),
                Ligne("Client démo 5", "compte PC · sommeil", "Clients en compte", "AFaire"),
                Ligne("Client démo 6", "compte standard · actif", "Clients en compte", "Validee", 0, 1, 2),
            ],
        },
        new DescripteurEcran
        {
            // frmPayeurListe.frm (la liste, ChargeList :156-184) et frmPayeurFiche.frm (la fiche : Ajouter « Nouveau », Modifier, Supprimer).
            Code = "PROC_GESTTIERSPAYEURS", Titre = "Tiers payeurs", Sujet = "tiers payeurs",
            Forme = FormeEcran.Referentiel,
            Recherche = "Rechercher un tiers payeur, un abrégé, une ville…",
            Criteres = ["Abrégé", "Désignation", "Ville"],
            Valider = "Valider", // frmPayeurFiche.frm, bouton « Valider » (CmdValider_Click :317).
            Rang = 1,
            Etats = EtatsEcran.Trois("Sans désignation", "Adresse à compléter", "Enregistré"),
            Groupes = ["Tiers payeurs"],
            Colonnes = ["Abrégé", "Désignation", "Mandataire PC", "Adresse", "Complément", "Code postal", "Ville", "Courriel"],
            // La fiche d'une ligne (frmPayeurFiche.frm) : ses champs portent les libellés des colonnes, au mot près ; Utilisations se lit seulement.
            Sections =
            [
                new MarcheEcran("Identité", "L'abrégé est obligatoire, 10 caractères au plus, unique parmi tous les payeurs. Le nom est obligatoire. " +
                    "L'abrégé TPG ne se modifie pas. Le mandataire PC se désigne par son abrégé ; vide : aucun.", true,
                    ["Abrégé", "Désignation", "Mandataire PC"]),
                new MarcheEcran("Adresse", "La voie, le complément, le code postal, la ville et le courriel. Le code postal s'écrit comme saisi : " +
                    "la ville ne se déduit pas de lui.", false,
                    ["Adresse", "Complément", "Code postal", "Ville", "Courriel"]),
                new MarcheEcran("Utilisations", "Lu, non modifiable : une suppression est refusée tant que le payeur est lié à une ventilation, " +
                    "une facture, une procédure collective ou une prévention.", false,
                    [Champ.Nombre("Ventilations"), Champ.Nombre("Factures")]),
            ],
            Lignes =
            [
                new LigneEcran("Tiers Alpha", "abrégé ALPHA · 75001 Paris", "Tiers payeurs", "Validee", []),
                new LigneEcran("Tiers Bêta", "abrégé BETA · adresse à compléter", "Tiers payeurs", "EnCours", []),
                new LigneEcran("Tiers Gamma", "abrégé GAMMA · 69001 Lyon · mandataire PC MAND1", "Tiers payeurs", "Validee", []),
                new LigneEcran("Tiers Delta", "abrégé DELTA · 13001 Marseille", "Tiers payeurs", "Validee", []),
                new LigneEcran("Tiers Epsilon", "abrégé EPSILON · adresse à compléter", "Tiers payeurs", "EnCours", []),
                new LigneEcran("Tiers Zêta", "abrégé ZETA · 33000 Bordeaux · courriel", "Tiers payeurs", "Validee", []),
            ],
        },
        new DescripteurEcran
        {
            Code = "PROC_RELCLI", Titre = "Relevé de compte", Sujet = "comptes clients",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un client, un compte…",
            Criteres = ["Statut du compte (actifs par défaut)", "Type de compte (standard et greffes par défaut)", "Solde minimum (seuil du greffe)"],
            // La période de l'étape Édition (OPE_EDITION.cs:96-97, :120, :126) part avec le geste : vide, le mois précédent, comme
            // RIG v2 la pose à l'ouverture (EcrivainRelevesClients, lot 12).
            // Les cases de « Options du relevé » (OPE_EDITION.cs, _opeOptions) : décochées, elles valent les défauts de RIG v2 (un envoi
            // par mail se coche ; « Inclure les créditeurs sans mouvement » est coché par défaut dans la V2, donc décoché ici il exclut).
            Parametres = [Champ.Date("Date de début"), Champ.Date("Date de fin"), Champ.Case("Envoi par mail si possible"),
                          Champ.Case("Inclure les créditeurs sans mouvement"), Champ.Case("Exclure les soldés en fin de période")],
            // Action citée par la fiche (proc_relcli.md) : « valider les soldes mensuels » (PROC_RELCLI.DoValider, :161-251), suivie des relevés
            // des comptes cochés (base.DoValider, PROC_RELCLI.cs:538 : DoGenererLesEditions).
            Valider = "Valider les soldes",
            Rang = 6,
            Etats = EtatsEcran.Trois("À éditer", "Relevé édité", "Soldes validés"),
            Groupes = ["Standard", "Greffes"],
            Sections =
            [
                Marche("Critères", "Statut, type de compte et solde minimum, celui du greffe par défaut. Rien n'est calculé avant Rechercher.", true,
                    "Statut", "Type de compte", "Solde minimum"),
                Marche("Sélection", "Les comptes à valider se cochent. Une nouvelle recherche remet la sélection à zéro.", true,
                    "Case à cocher", "Client", "Compte"),
                Marche("Validation des soldes", "Demande le droit comptable (EXPCOMPTA). Écarte d'abord les comptes qui ne remplissent pas les critères du relevé, puis complète les soldes antérieurs des comptes cochés restants ; si la période est achevée, un solde par mois pour TOUS les comptes actifs, jamais au-delà de la première pièce non comptabilisée, nommée dans l'avertissement. Une période dont la fin précède le début est refusée, le champ « Date de début » en rouge.", true,
                    "Droit comptable", "Pièce bloquante", "Soldes mensuels"),
                Marche("Relevés édités", "Une demande d'édition par compte retenu, comme RIG v2 : par courriel si l'adresse est valide, l'option cochée et le modèle RELCLI présent ; sinon pour impression. La V3 pose les demandes ; le PDF est rendu par le service d'édition.", false,
                    "Pour impression", "Par courriel", "Écarté"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", $"Compte actif · solde débiteur {Euros(184_000)}", "Standard", "Validee", 0, 1, 2, 3),
                Ligne("Bêta Industrie SAS", $"Compte actif · solde débiteur {Euros(73_215)}", "Standard", "EnCours", 0, 1),
                Ligne("Gamma Conseil SARL", "Compte actif · pièce non comptabilisée le 14/03/2026", "Standard", "EnCours", 0, 1, 2),
                Ligne("Compte greffe 01", $"Compte actif · solde {Euros(51_200)}", "Greffes", "AFaire"),
                Ligne("Epsilon Habitat SARL", "Sous le seuil du greffe", "Standard", "AFaire"),
                Ligne("Zêta Commerce SAS", $"Compte actif · solde débiteur {Euros(90_000)}", "Standard", "AFaire"),
                Ligne("Compte greffe 02", $"Compte actif · solde {Euros(221_580)}", "Greffes", "Validee", 0, 1, 2, 3),
            ],
        },
        new DescripteurEcran
        {
            // frmBalanceClients.frm (CLIBALANCE, et CLIBALANCEW pour les comptes WEB) : la balance des comptes de la période, au mot près des
            // colonnes de l'état (Expresso_BalanceClient.rpt). Lecteur : LecteurBalanceClients.cs ; « Visualiser » : EcrivainBalanceClients.cs.
            // Titre = le libellé de l'entrée du menu (« Balance des clients », Pont/MenuAccueil.cs, opération « Clients en compte »).
            Code = "PROC_CLIBALANCE", Titre = "Balance des clients", Sujet = "balance des clients",
            Forme = FormeEcran.Etat,
            Recherche = "Rechercher un client de la balance…",
            // Les critères de la fenêtre, au libellé près : la période (dtpDebut, dtpFin : Form_Load :986-992), la population (les cinq options),
            // la case « Compte attente inclus » (chkAttente, décochée), « PV inclus » (chkPV, cochée : une liste, pour que son défaut soit « PV
            // inclus »), « En sommeil inclus » (chkSommeil, décochée), et les soldes (chkNonSoldees cochée par défaut, chkNonSoldeesPeriode).
            Criteres = ["Période", "Population", "Compte d'attente inclus", "Encaissements PV", "En sommeil inclus", "Soldes"],
            Parametres = [Champ.Periode("Période"),
                          Champ.Liste("Population", "Comptes standard", "Comptes PC", "Comptes WEB", "Comptes greffes", "Clients divers"),
                          Champ.Case("Compte d'attente inclus"), Champ.Liste("Encaissements PV", "PV inclus", "PV exclus"),
                          Champ.Case("En sommeil inclus"),
                          Champ.Liste("Soldes", "Non soldées uniquement", "Non soldées ou soldées durant la période", "Tous les soldes")],
            // Les colonnes de l'état, dans l'ordre de Expresso_BalanceClient.rpt (PRIX_HT, BODACC, INPI, AUTRES, TVA, TOTAL_TTC, TOTAL_PROV,
            // SOLDE_DEBIT, SOLDE_CREDIT, SOLDE_PREC, SOLDE_FIN_DEBIT, SOLDE_FIN_CREDIT).
            Colonnes = ["Client", Champ.Montant("Prix HT"), Champ.Montant("BODACC"), Champ.Montant("INPI"), Champ.Montant("Autres"),
                        Champ.Montant("TVA"), Champ.Montant("Total TTC"), Champ.Montant("Provision"), Champ.Montant("Débit"), Champ.Montant("Crédit"),
                        Champ.Montant("Solde précédent"), Champ.Montant("Solde fin débit"), Champ.Montant("Solde fin crédit")],
            Gestes = ["Visualiser"],
            Valider = "Visualiser",
            Rang = 6,
            Etats = EtatsEcran.Trois("Débiteur", "Créditeur", "Soldé"),
            Groupes = ["Comptes standard", "Comptes PC", "Comptes WEB", "Comptes greffes", "Clients divers"],
            Sections =
            [
                Marche("Critères généraux", "La période : du jour de début au jour de fin (l'année en cours jusqu'à aujourd'hui par défaut ; une fin qui précède le début " +
                    "est refusée, le champ « Période » en rouge). La population, puis les cases de la fenêtre : compte d'attente, PV, sommeil et soldes.", true,
                    "Période", "Population", "Compte d'attente inclus", "Encaissements PV", "En sommeil inclus", "Soldes"),
                Marche("Visualiser", "Visualiser pose la balance dans la file des éditions, comme RIG v2 l'affiche en état Crystal (Expresso_BalanceClient.rpt). " +
                    "Aucune ligne : « Aucun élément trouvé », rien n'est posé.", true,
                    Champ.Nombre("Clients"), Champ.Montant("Total TTC")),
            ],
            Lignes =
            [
                Ligne("ALPHA", "débiteur 1 200,00 € · TTC 1 200,00 €", "Comptes standard", "AFaire", []) with { Valeurs = ["ALPHA", "1000.00", "0.00", "0.00", "0.00", "200.00", "1200.00", "0.00", "1200.00", "0.00", "0.00", "1200.00", "0.00"] },
                Ligne("BETA", "débiteur 550,00 € · TTC 600,00 € · provision 250,00 €", "Comptes standard", "AFaire", []) with { Valeurs = ["BETA", "500.00", "0.00", "0.00", "0.00", "100.00", "600.00", "250.00", "350.00", "0.00", "-200.00", "550.00", "0.00"] },
                Ligne("EPSILON", "créditeur 80,00 € · provision 80,00 €", "Comptes standard", "EnCours", []) with { Valeurs = ["EPSILON", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "80.00", "0.00", "80.00", "0.00", "0.00", "80.00"] },
                Ligne("GAMMA", "créditeur 300,00 € · sans mouvement", "Comptes standard", "EnCours", []) with { Valeurs = ["GAMMA", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "300.00", "0.00", "300.00"] },
                Ligne("ZETA", "débiteur 50,00 € · sans mouvement", "Comptes standard", "AFaire", []) with { Valeurs = ["ZETA", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "-50.00", "50.00", "0.00"] },
                Ligne("Compte PC 01", "débiteur 2 000,00 € · TTC 2 000,00 €", "Comptes PC", "AFaire", []) with { Valeurs = ["PCOMPTE01", "1666.67", "0.00", "0.00", "0.00", "333.33", "2000.00", "0.00", "2000.00", "0.00", "0.00", "2000.00", "0.00"] },
            ],
        },
        new DescripteurEcran
        {
            // frmClientEtiquettes.frm (CLIETIQUETTE) : les clients en compte actifs, hors compte PC, a cocher ; « Visualiser » pose leurs etiquettes
            // (deux par ligne, adresse par defaut). Lecteur : LecteurEtiquettesClients.cs ; geste : EcrivainEtiquettesClients.cs.
            // Titre = le libelle de l'entree du menu (« Étiquettes clients », Pont/MenuAccueil.cs, opération « Clients en compte »).
            Code = "PROC_CLIETIQUETTE", Titre = "Étiquettes clients", Sujet = "étiquettes des clients",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un client en compte…",
            // Le filtre « Abrégé » n'est pas une option de la fenêtre VB6 (elle liste tout) : c'est un filtre d'affichage ajouté par la V3, pour que
            // la grille ait un critère (EcransGeneresCheck). La liste à l'ouverture reste complète, comme frmClientEtiquettes.frm:386-389.
            Criteres = ["Abrégé"],
            Valider = "Visualiser",
            Gestes = ["Visualiser"],
            Rang = 2,
            Etats = EtatsEcran.Trois("Sans adresse par défaut", "En cours", "Adresse par défaut"),
            Groupes = ["Clients en compte"],
            Sections =
            [
                Marche("Sélection", "Les clients se cochent dans la liste ; « Sélectionner tout » et « Désélectionner tout » la remplissent. Une étiquette par client, " +
                    "deux par ligne (frmClientEtiquettes.frm:294-321). Seuls les clients en compte actifs, hors compte PC, sont listés.", true,
                    "Case à cocher", "Client"),
                Marche("Visualiser", "Visualiser pose les étiquettes dans la file des éditions, comme RIG v2 les affiche en état Crystal " +
                    "(Expresso_ClientEtiquette.rpt). Aucun client coché : « Aucun élément trouvé », rien n'est posé.", true,
                    Champ.Nombre("Étiquettes")),
            ],
            Lignes =
            [
                Ligne("Client démo 1", "compte standard · adresse par défaut", "Clients en compte", "Validee", []),
                Ligne("Client démo 2", "compte standard · adresse par défaut", "Clients en compte", "Validee", []),
                Ligne("Client démo 3", "compte standard · sans adresse par défaut", "Clients en compte", "AFaire", []),
                Ligne("Client démo 4", "compte standard · adresse par défaut", "Clients en compte", "Validee", []),
                Ligne("Client démo 5", "compte standard · sans adresse par défaut", "Clients en compte", "AFaire", []),
                Ligne("Client démo 6", "compte standard · adresse par défaut", "Clients en compte", "Validee", []),
            ],
        },
        new DescripteurEcran
        {
            // frmClientEvolSolde.frm (« Evolution du CA des clients », CLIEVOLSOLDE, et CLIEVOLSOLDEW pour les comptes WEB) : le TTC des articles de
            // chaque client, par mois, sur la période (du 1er jour du mois de début au dernier du mois de fin). Lecteur : LecteurEvolutionSoldeClients.cs ;
            // « Visualiser » : EcrivainEvolutionSoldeClients.cs. Titre = le libellé de l'entrée du menu (Pont/MenuAccueil.cs).
            Code = "PROC_CLIEVOLSOLDE", Titre = "Évolution du CA des clients", Sujet = "chiffre d'affaires des clients",
            Forme = FormeEcran.Etat,
            Recherche = "Rechercher un client de l'évolution…",
            Criteres = ["Période", "Population"],
            // Les deux critères de la fenêtre (dtpDebut, dtpFin : Form_Load :326-327 ; optStd, optPC, optWEB : les options cachées de la fenêtre).
            Parametres = [Champ.Periode("Période"), Champ.Liste("Population", "Comptes standard", "Comptes PC", "Comptes WEB")],
            Colonnes = ["Client", "Mois", Champ.Montant("Total TTC")],
            Gestes = ["Visualiser"],
            Valider = "Visualiser",
            Rang = 6,
            Etats = EtatsEcran.Trois("À éditer", "En cours", "Calculé"),
            Groupes = ["Comptes standard", "Comptes PC", "Comptes WEB"],
            Sections =
            [
                Marche("Critères généraux", "La période : du 1er jour du mois de début au dernier jour du mois de fin (l'année en cours jusqu'au mois en cours par défaut). " +
                    "Une fin qui précède le début est refusée, le champ « Période » en rouge. La population : comptes standard (sans les articles WEB ni les " +
                    "articles sans code), comptes PC, ou comptes WEB (articles WEB).", true,
                    "Période", "Population"),
                Marche("Visualiser", "Visualiser pose l'état dans la file des éditions, comme RIG v2 l'affiche en état Crystal (Expresso_ClientEvolSolde.rpt). " +
                    "Aucune ligne : « Aucun élément trouvé », rien n'est posé.", true,
                    Champ.Nombre("Lignes"), Champ.Montant("Total TTC")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "abrégé ALPHA · mois 01/2026 · TTC 150,00 €", "Comptes standard", "Validee", []) with { Valeurs = ["ALPHA", "01/2026", "150.00"] },
                Ligne("Alpha Services SARL", "abrégé ALPHA · mois 02/2026 · TTC 620,00 €", "Comptes standard", "Validee", []) with { Valeurs = ["ALPHA", "02/2026", "620.00"] },
                Ligne("Bêta Industrie SAS", "abrégé BETA · mois 01/2026 · TTC 900,00 €", "Comptes standard", "Validee", []) with { Valeurs = ["BETA", "01/2026", "900.00"] },
                Ligne("Compte PC 01", "abrégé PC01 · mois 01/2026 · TTC 300,00 €", "Comptes PC", "Validee", []) with { Valeurs = ["PC01", "01/2026", "300.00"] },
                Ligne("Compte WEB 01", "abrégé WEB01 · mois 02/2026 · TTC 80,00 €", "Comptes WEB", "Validee", []) with { Valeurs = ["WEB01", "02/2026", "80.00"] },
                Ligne("Gamma Conseil SARL", "abrégé GAMMA · mois 02/2026 · TTC 45,00 €", "Comptes standard", "Validee", []) with { Valeurs = ["GAMMA", "02/2026", "45.00"] },
            ],
        },
        new DescripteurEcran
        {
            // frmEditionListeClient.frm (CLILISTE) : la liste des clients en compte à imprimer, par groupe, statut, type de compte et tri, avec ou sans
            // adresses (cmdImprimer_Click :438-522). Lecteur : LecteurListeClients.cs ; « Visualiser » : EcrivainListeClients.cs.
            // Titre = le libellé de l'entrée du menu (« Édition de la liste des clients », Pont/MenuAccueil.cs, opération « Clients en compte »).
            // fix-ok: cause mesurée le 04/12/2026 (lot 21) : la liste imprimée n'avait aucun écran ; frmEditionListeClient (CLILISTE) est ajouté ici.
            Code = "PROC_CLILISTE", Titre = "Édition de la liste des clients", Sujet = "liste des clients à imprimer",
            Forme = FormeEcran.Etat,
            Recherche = "Rechercher un client de la liste…",
            // Les critères de la fenêtre, au libellé près : les groupes (cases cochées dans la fenêtre : ici un champ, écart nommé dans LecteurListeClients.cs),
            // le statut (chkActif, chkEnSommeil), le type de compte (chkCltStd, chkCltPC, chkWeb), le tri (optCompte à optGroupe), les adresses (chkAvecAdresse).
            Criteres = ["Groupes de clients", "Statut", "Type de compte", "Tri", "Adresses"],
            Parametres = [Champ.Texte("Groupes de clients"),
                          Champ.Liste("Statut", "Actifs", "En sommeil", "Actifs et en sommeil"),
                          Champ.Liste("Type de compte", "Standard et PC", "Standard", "PC", "WEB", "Standard et WEB", "PC et WEB", "Tous les types"),
                          Champ.Liste("Tri", "Numéro de compte", "Abrégé", "Nom", "Groupe"),
                          Champ.Liste("Adresses", "Avec adresses", "Sans adresse")],
            Colonnes = ["Compte", "Abrégé", "Nom", "Groupe", "Statut", "Adresse"],
            Gestes = ["Visualiser"],
            Valider = "Visualiser",
            Rang = 6,
            Etats = EtatsEcran.Trois("À éditer", "En cours", "Calculé"),
            Groupes = ["Clients en compte"],
            Sections =
            [
                Marche("Critères généraux", "Les groupes : leurs codes séparés par des virgules ; vide, tous les groupes. Un code inconnu est refusé, le champ " +
                    "« Groupes de clients » en rouge. Le statut, le type de compte, le tri et les adresses se choisissent dans leurs listes : le premier choix " +
                    "est celui de la fenêtre à l'ouverture (Actifs, Standard et PC, Numéro de compte, Avec adresses).", true,
                    "Groupes de clients", "Statut", "Type de compte", "Tri", "Adresses"),
                Marche("Visualiser", "Visualiser pose la liste dans la file des éditions, comme RIG v2 l'affiche en état Crystal (Expresso_ListeClients.rpt, ou " +
                    "Expresso_ListeClientsAdresse.rpt avec les adresses, une ligne par adresse). Avec les adresses, un client sans adresse ne s'imprime pas. " +
                    "Aucune ligne : « Aucun élément trouvé », rien n'est posé.", true,
                    Champ.Nombre("Lignes")),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "compte 41100101 · Actif", "Clients en compte", "AFaire", []) with { Valeurs = ["41100101", "ALPHA", "Alpha Services SARL", "Standard", "Actif", "1 rue de la Paix 75001 Paris"] },
                Ligne("Bêta Industrie SAS", "compte 41100102 · Actif", "Clients en compte", "AFaire", []) with { Valeurs = ["41100102", "BETA", "Bêta Industrie SAS", "Standard", "Actif", "8 avenue Foch 69006 Lyon"] },
                Ligne("Compte PC 01", "compte 41100199 · Actif", "Clients en compte", "AFaire", []) with { Valeurs = ["41100199", "PC01", "Compte PC 01", "PC", "Actif", ""] },
                Ligne("Compte WEB 01", "compte 41100300 · En sommeil", "Clients en compte", "AFaire", []) with { Valeurs = ["41100300", "WEB01", "Compte WEB 01", "WEB", "En sommeil", "3 rue du Web 33000 Bordeaux"] },
                Ligne("Gamma Conseil SARL", "compte 41100103 · Actif", "Clients en compte", "AFaire", []) with { Valeurs = ["41100103", "GAMMA", "Gamma Conseil SARL", "Standard", "Actif", ""] },
                Ligne("Delta Négoce", "compte 41100104 · Bloqué", "Clients en compte", "AFaire", []) with { Valeurs = ["41100104", "DELTA", "Delta Négoce", "Standard", "Bloqué", "13001 Marseille"] },
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);

    /// Un montant tenu en centimes entiers (125000 = 1 250,00 €), affiché comme web/src/format.ts
    /// (euros) : espace fine insécable U+202F pour les milliers, virgule pour les centimes.
    private static string Euros(long centimes)
    {
        var signe = centimes < 0 ? "-" : "";
        var entiers = (Math.Abs(centimes) / 100).ToString("N0", CultureInfo.InvariantCulture).Replace(',', ' ');
        return $"{signe}{entiers},{Math.Abs(centimes) % 100:00} €";
    }
}
