using System.Globalization;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont.EcransGeneres;

// LES CLIENTS ET LES TIERS PAYEURS DE L'EXPRESSO (lot 21 du plan-0b5d53ce, « Expresso 2/6 », 05/12/2026 ; choix de l'utilisateur du 03/12 :
// l'Expresso EN ENTIER). Source faisant foi : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso (menu :
// frmLeft.frm, Case « CLIGESTION », « CLIRELEVE », « CLIBALANCE », « RELFACIMP », « PAYEURLISTE »...). Rangés au menu
// (Pont/MenuAccueil.cs, opération « Clients », domaine comptabilité, lettre L), sinon le ménage du 03/12 les retire.
//
// Ecrans de ce fichier : PROC_GCLIENT (clients en compte : liste, ajout, modification, suppression), PROC_GESTTIERSPAYEURS (tiers
// payeurs, frmPayeurListe et frmPayeurFiche), PROC_RELCLI (relevé de compte, CLIRELEVE), PROC_FIMP (factures impayées : abaissement du
// niveau de relance par lot, frmRelFacImp) et PROC_CLIBALANCE (balance des clients en compte, CLIBALANCE).
// Lecteurs et écrivains : LecteurClientsExpresso.cs / EcrivainClientsExpresso.cs (clients), LecteurTiersPayeursExpresso.cs /
// EcrivainTiersPayeursExpresso.cs (tiers payeurs), LecteurRelevesClients.cs / EcrivainRelevesClients.cs (relevé), LecteurRelancesFactures.cs
// / EcrivainRelancesFactures.cs (relance), LecteurBalanceClients.cs / EcrivainBalanceClients.cs (balance).
//
// LOT 40 (« Expresso 2b », 09/12/2026) : la liste des clients (PROC_CLILISTE, CLILISTE, frmEditionListeClient), les étiquettes
// (PROC_CLIETIQUETTE, CLIETIQUETTE, frmClientEtiquettes), l'évolution du CA (PROC_CLIEVOLSOLDE, CLIEVOLSOLDEW, frmClientEvolSolde) -- rangées au
// menu dans l'opération « Éditions des clients » (« Clients » a déjà six écrans) -- et les lettres de relance de PROC_FIMP (« Lettres de relance »).
// Lecteurs : LecteurClientsExpresso.cs ; écrivains : EcrivainClientsExpresso.cs et EcrivainRelancesFactures.cs (les lettres).
// LOT 45 (« Expresso 2c », 11/12/2026, en fin de fichier) : les clients divers (CLIDIVERS, frmGestClienDivers), la provision d'un compte
//   (CLIPROVI, FrmAddProviCliCmpte), les trop-perçus (TROPPERCU, frmGestTropPercus), les comptes mandataires (CPTEMANDATAIRE, frmCpteMandataires)
//   et la centralisation des comptes avocats (CENTRAVOC, FrmCentralisationCOmpteAvocat). frmRechAvocat n'est pas un écran : c'est la boîte de
//   recherche (greffier assermenté, parquetier, mandataire ; SELECT seuls, :356-390) qu'ouvre la seule frmCreanceNouvelle.frm:755-758 (créances,
//   lot 24) ; elle n'écrit rien. frmClientEvolSolde est l'évolution du CA du lot 40 (PROC_CLIEVOLSOLDE, son seul bouton « Imprimer »).
// HORS DE CE LOT, chacun à son lot :
//   - lot 22 (encaissements) : « Passer en perte » de frmRelFacImp, qui crée un encaissement par facture (cmdSoldePerte_Click, :2071).
// Par lot des référentiels (clients, tiers payeurs) : fait à l'écran (ReferentielParLot.tsx), une ligne = un geste. La route /lots
// (Pont/EcranGenere.cs:106) n'accepte que Saisie et Audience : l'étendre aux référentiels est un choix du chef (décision à noter, plan plein).
// fix-ok: cause MESUREE (relecture du lot 21 : « un Référentiel n'a pas de mode par lot » était faux depuis be4c143 ; ReferentielParLot.tsx et son
// test le donnent, vitest src/ecrans 584 verts) ; menu : Pont/MenuAccueil.cs:239 (opération « Clients », lettre L), pas un groupe d'Expresso.
//
// Les lignes d'exemple sont ANONYMES (noms fictifs) : la base du greffe les remplace quand le lecteur répond.
public sealed class DomaineExpressoClients : IDomaineEcrans
{
    /// <summary>Les sections de la fiche d'un client en compte (EcritureClients.cs lit ses champs par libellé ; ClesFiche les range ici).</summary>
    // fix-ok: cause MESUREE (EcransGeneresBaseCheck, section 4 : chaque champ de la fiche doit figurer au descripteur, cf. LecteurClientsExpresso.cs:113) :
    // la fiche lit désormais les sections Toque et Boîte greffe (lot 21) ; le descripteur les déclare, ci-dessous.
    private static readonly string[] SectionsFiche = ["Identité", "Adresse", "Toque", "Boîte greffe", "Procédure", "Communication", "Contacts", "Paramétrage", "Informations"];

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        // Clients en compte : frmListeClients.frm (la liste, ChargeList :842-930 ; « Nouveau » cmdNouveau_Click :314-369 ; la suppression
        // cmdSupprimer_Click :566-699) et frmClient.frm (la fiche, cmdValider). Lecteur : LecteurClientsExpresso.cs ; gestes : EcrivainClientsExpresso.cs.
        // Ajouter et Modifier joueront la fiche partagée (EcritureClients.cs) : mêmes tables, mêmes refus, un champ rouge par erreur.
        new DescripteurEcran
        {
            Code = "PROC_GCLIENT", Titre = "Clients en compte", Sujet = "clients en compte",
            Forme = FormeEcran.Referentiel,
            // Les colonnes : les obligatoires de RIG v2 (OPE_IDENTIFICATION : abrégé, nom, groupe, état ; le numéro de compte, DoVerifier :150-152).
            // Clé de chaque colonne : son libellé (RoutesClients.Champ*), comme la fiche partagée la lit.
            Colonnes =
            [
                Champ.Requis(RoutesClients.ChampAbrege), Champ.Requis(RoutesClients.ChampNom), Champ.Requis(RoutesClients.ChampCompte),
                Champ.Requis(RoutesClients.ChampGroupe), Champ.Liste(RoutesClients.ChampEtat, "A", "B", "S").Requis(),
            ],
            Recherche = "Rechercher un client, un abrégé, un compte…",
            Criteres = [RoutesClients.ChampAbrege, RoutesClients.ChampNom, RoutesClients.ChampCompte],
            // Bouton final de la fiche (frmClient.frm, cmdValider).
            Valider = "Valider",
            Rang = 6,
            Etats = EtatsEcran.Trois("Sans nom", "Bloqué ou en sommeil", "Actif"),
            Groupes = ["Standard", "Compte PC"],
            // Une ligne neuve et une ligne ouverte montrent la fiche : ses quatre parties, pour un compte standard comme pour un compte PC.
            SectionsAjout = new Dictionary<string, string[]> { ["Standard"] = SectionsFiche, ["Compte PC"] = SectionsFiche },
            SectionsParGroupe = new Dictionary<string, string[]> { ["Standard"] = SectionsFiche, ["Compte PC"] = SectionsFiche },
            Sections =
            [
                // Les colonnes que frmClient.frm laisse changer (txtNomAbregeClt, txtIntituleClt, cboGroupeClient, cboStatut) : la fiche lue les rend
                // modifiables (LecteurClientsExpresso.LireFicheAsync), ce qui ouvre leurs cases dans la ligne (FormeReferentiel.champDeColonne) ;
                // le banc exige qu'un champ de la fiche soit déclaré dans sa section, comme PROC_ARTICLE déclare les siennes. Lot 54, 15/12/2026.
                Marche("Identité", "L'abrégé, le nom, le groupe et l'état du compte (ils se changent aussi dans la ligne), le prénom et le numéro SIREN. " +
                    "Le numéro de compte ne change plus une fois le client créé.", false,
                    Champ.Texte(RoutesClients.ChampAbrege), Champ.Texte(RoutesClients.ChampNom), Champ.Texte(RoutesClients.ChampGroupe),
                    Champ.Liste(RoutesClients.ChampEtat, "A", "B", "S"), Champ.Texte("Prénom"), Champ.Texte("SIREN")),
                // L'adresse PAR DÉFAUT (fac.AdresseDeClient, ParDefaut = 1 : celle que prend la facture, EcritureFactures.cs:141).
                Marche("Adresse", "L'adresse par défaut, celle que prennent les factures du client. La ligne est obligatoire dès qu'une autre case de " +
                    "l'adresse est remplie, et une adresse existante ne se vide pas.", false,
                    Champ.Texte(RoutesClients.ChampLigneAdresse), Champ.Texte(RoutesClients.ChampComplementAdresse),
                    Champ.Texte(RoutesClients.ChampCodePostal), Champ.Texte(RoutesClients.ChampVille)),
                // La TOQUE et la BOÎTE GREFFE (fac.AdresseDeClient, types T et B, ParDefaut = 0 ; frmClient.frm, lvwAdresse) : une par type, facultatives.
                // « Supprimer » retire l'adresse (cmdAdresse(2)) ; sans adresse à retirer, c'est un refus en rouge.
                Marche("Toque", "L'adresse de la toque, facultative. Si une case est remplie, la ligne l'est aussi. Cocher « Supprimer la toque » retire l'adresse.",
                    false, Champ.Texte(RoutesClients.ChampLigneToque), Champ.Texte(RoutesClients.ChampComplementToque),
                    Champ.Texte(RoutesClients.ChampCodePostalToque), Champ.Texte(RoutesClients.ChampVilleToque), Champ.Case(RoutesClients.ChampSupprimerToque)),
                Marche("Boîte greffe", "L'adresse de la boîte greffe, facultative. Mêmes règles que la toque : cocher « Supprimer la boîte greffe » la retire.",
                    false, Champ.Texte(RoutesClients.ChampLigneBoite), Champ.Texte(RoutesClients.ChampComplementBoite),
                    Champ.Texte(RoutesClients.ChampCodePostalBoite), Champ.Texte(RoutesClients.ChampVilleBoite), Champ.Case(RoutesClients.ChampSupprimerBoite)),
                // frmClient.frm : la case du compte PC et le numéro de la procédure (ou de la prévention, groupe PR) qu'il relie. Un compte PC
                // n'a pas de solde ; son abrégé est les 8 derniers caractères du numéro. Relié, il ne repasse pas en compte standard.
                Marche("Procédure", "Compte PC : une procédure collective, ou une prévention pour le groupe PR. Le numéro doit exister et n'être relié à aucun " +
                    "autre client ; l'abrégé est ses 8 derniers caractères. Relié, le compte ne repasse pas en compte standard ni WEB. Compte WEB : " +
                    "jamais en même temps qu'un compte PC (lot 45, chkWeb de frmClient.frm).", false,
                    Champ.Case("Compte PC"), Champ.Case("Compte WEB"), Champ.Texte("N° de PC")),
                Marche("Communication", "Le courriel, le téléphone fixe et le portable.", false,
                    Champ.Texte("Courriel"), Champ.Texte("Téléphone"), Champ.Texte("Portable")),
                // Les CONTACTS (frmClient.frm, « Informations Contacts », lvwContacts ; fac.ClientContact) : une ligne par personne, un nom ou un
                // prénom au moins. Ajout, correction et retrait dans la liste ; écrits par EcritureClients (LireContactsSaisisAsync). Lot 21, 07/12/2026.
                Marche("Contacts", "Les personnes à joindre chez le client. Une ligne par personne : un nom ou un prénom au moins ; une ligne retirée disparaît.",
                    false, Champ.ListeEditable(RoutesClients.ChampContacts, RoutesClients.ColonnesContacts)),
                Marche("Paramétrage", "Le mode de paiement (CH si vide), la provision du compte (un montant : « 1500,00 » ou « 1500.00 ») et le relevé de factures.",
                    false, Champ.Texte("Mode de paiement"), Champ.Montant("Provision"), Champ.Case("Relevé de factures")),
                Marche("Informations", "Le bloc-notes du client.", false, Champ.Zone("Bloc-notes")),
            ],
            // Lignes d'exemple (6 à 15), anonymes ; le lecteur réel les remplace.
            Lignes =
            [
                new LigneEcran("Client Alpha", "compte 41100001 · abrégé ALPHA · actif", "Standard", "Validee", [0, 1, 2, 3]),
                new LigneEcran("Client Bêta", "compte 41100002 · abrégé BETA · bloqué", "Standard", "EnCours", [0, 1]),
                new LigneEcran("Client Gamma", "compte 41100003 · abrégé GAMMA · compte PC · actif", "Compte PC", "Validee", [0, 1, 2, 3]),
                new LigneEcran("EPSILON", "compte 41100004 · sans nom", "Standard", "AFaire", [0]),
                new LigneEcran("Client Delta", "compte 41100005 · abrégé DELTA · actif", "Standard", "Validee", [0, 1, 2, 3]),
                new LigneEcran("Client Êta", "compte 41100006 · abrégé ETA · en sommeil", "Standard", "EnCours", [0, 1]),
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
                // fix-ok: cause mesurée (EcransGeneresCheck, 05/12/2026 : « 3 lignes de démonstration (6 a 15 attendues) ») : une ligne par état, de quoi tenir le seuil.
                new LigneEcran("Tiers Delta", "abrégé DELTA · sans désignation", "Tiers payeurs", "AFaire", []),
                new LigneEcran("Tiers Epsilon", "abrégé EPSILON · adresse à compléter", "Tiers payeurs", "EnCours", []),
                new LigneEcran("Tiers Zêta", "abrégé ZETA · 33000 Bordeaux", "Tiers payeurs", "Validee", []),
            ],
        },
        new DescripteurEcran
        {
            // fix-ok: cause mesurée (EcransGeneresCheck, 05/12/2026 : son titre « Releve de compte » n'est pas le libellé du menu « Relevé de compte ») : l'accent.
            Code = "PROC_RELCLI", Titre = "Relevé de compte", Sujet = "comptes clients",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un client, un compte…",
            // Sans critère : comptes actifs, standard et greffes, au seuil du greffe. « Client » : ce seul compte, quel que soit son type (lot 24, LecteurRelevesClients).
            Criteres = ["Statut du compte", "Type de compte", "Solde minimum", "Client"],
            // La période de l'étape Édition (OPE_EDITION.cs:96-97, :120, :126) part avec le geste : vide, le mois précédent, comme
            // RIG v2 la pose à l'ouverture (EcrivainRelevesClients, lot 12).
            // Les cases de « Options du relevé » (OPE_EDITION.cs, _opeOptions) : décochées, elles valent les défauts de RIG v2 (un envoi
            // par mail se coche ; « Inclure les créditeurs sans mouvement » est coché par défaut dans la V2, donc décoché ici il exclut).
            Parametres = [Champ.Date("Date de début"), Champ.Date("Date de fin"), Champ.Case("Envoi par mail si possible"),
                          Champ.Case("Inclure les créditeurs sans mouvement"), Champ.Case("Exclure les soldés en fin de période")],
            // Action citée par la fiche (proc_relcli.md) : « valider les soldes mensuels » (PROC_RELCLI.DoValider, :161-251), suivie des relevés
            // des comptes cochés (base.DoValider, PROC_RELCLI.cs:538 : DoGenererLesEditions).
            Valider = "Valider les soldes",
            // Le bouton « Édition » de la phase Saisie (PROC_RELCLI.cs:725) : les relevés des comptes cochés, sans solde (EcrivainRelevesClients).
            Gestes = ["Éditer les relevés"],
            Rang = 6,
            Etats = EtatsEcran.Trois("À éditer", "Relevé édité", "Soldes validés"),
            Groupes = ["Standard", "Greffes", "Divers", "Web"],
            Sections =
            [
                Marche("Filtres", "Statut (Actif, Clôturé, Bloqué, Tous), type de compte (Standard, Greffes, Divers, Web, Tous) et solde minimum, celui du greffe par défaut. Un client, par son abrégé ou son compte, se trouve quel que soit son type. Rien n'est calculé avant Rechercher.", true,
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
            // frmRelFacImp.frm : « Charger » (la liste, #LA :2538-2557 ; le reste dû, imputation :2714-2810) et l'abaissement du niveau
            // (m_DecrementerNiveau :1262-1325). La liste s'ouvre vide. Lecteur : LecteurRelancesFactures.cs ; écrivain : EcrivainRelancesFactures.cs.
            // Lettres, frais, historique, passage en perte : la campagne de RIG v2 2026.6.6 (lot 25 du plan-30d57fd7, CampagneRelancesFactures.cs).
            // fix-ok: cause mesurée (EcransGeneresCheck, 05/12/2026 : son titre n'est pas le libellé du menu « Factures impayées ») : le titre suit le menu.
            Code = "PROC_FIMP", Titre = "Factures impayées", Sujet = "factures impayées",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une facture ou un client…",
            Criteres = ["Niveau de relance", "Client", "Numéros de facture", "Montant minimum", "Montant maximum", "Date de début", "Date de fin",
                        "INPI", "Autres", "Utilisateur", "Factures de frais"],
            Valider = "Abaisser le niveau de relance des factures cochées",
            // fix-ok: cause mesurée (EcransGeneresCheck, 05/12/2026 : « question du geste … absent des gestes de l'ecran ») : la question vise un geste de Gestes.
            // Valider ne sert de geste que si Gestes est vide (web/src/ecrans/formes/commun.tsx, gestesDe) : même bouton, même route qu'avant.
            Gestes = ["Abaisser le niveau de relance des factures cochées", "Lettres de relance", "Passer en perte", "Rééditer la relance", "Historique des relances"],
            // Les lettres visent toute facture cochée, mise en demeure comprise : RIG v2 la laisse cocher et la refuse (« déjà relancée trois fois »,
            // frmRelFacImp.frm:1523-1531), la V3 la met en rouge.
            EtatsGestes = new Dictionary<string, string[]>
            {
                ["Lettres de relance"] = ["AFaire", "EnCours", "Validee"], ["Passer en perte"] = ["AFaire", "EnCours", "Validee"],
                ["Rééditer la relance"] = ["EnCours", "Validee"], ["Historique des relances"] = ["AFaire", "EnCours", "Validee"],
            },
            // Le nombre maximum d'articles imprimés par lettre (cboMaxArticles, 1 à 7 ; vide : 7, m_dtpInitialiser :2444-2446).
            Parametres = [Champ.Liste("Articles par lettre", "1", "2", "3", "4", "5", "6", "7"), Champ.Liste("Passage en perte ou profit", "Perte", "Profit")],
            // frmRelFacImp.frm:1358-1362 : la question avant l'abaissement ; {lignes} cite les factures cochées.
            Confirmations = new Dictionary<string, string>
            {
                ["Abaisser le niveau de relance des factures cochées"] = "Vous allez ramener {lignes} au niveau de relance précédent. Les frais de la relance annulée reçoivent un avoir. Confirmez-vous ?",
                ["Passer en perte"] = "Vous allez solder {lignes} par un encaissement de perte ou de profit. Confirmez-vous ?",
            },
            Rang = 4,
            Etats = EtatsEcran.Trois("Jamais relancée", "Relancée", "Mise en demeure"),
            Groupes = ["Factures impayées"],
            Sections =
            [
                Marche("Filtres", "Période de création des factures (par défaut : du 1er du mois à aujourd'hui), niveau de relance, client, montant minimum " +
                    "(par défaut : EXPRESSO_RELANCE, sinon GRPAR_ROMPU, sinon 0 €) et maximum du reste dû d'un client, utilisateur qui a créé la facture. " +
                    "« INPI » et « Autres » filtrent les affaires en attente de paiement INPI : vide ou « oui » = coché, « non » = décoché. Un numéro de " +
                    "moins de 9 caractères se complète (« 650 » devient 26-000650). Un numéro saisi est le seul critère : les autres sont ignorés. " +
                    "« Factures de frais » (non par défaut) affiche aussi les factures de frais de relance. Rien n'est lu avant Rechercher.", true,
                    "Niveau de relance", "Client", "Montant minimum", "Montant maximum", "Période", "INPI", "Autres", "Utilisateur", "Factures de frais"),
                Marche("Sélection", "Les factures à abaisser ou à relancer se cochent. Une nouvelle recherche remet la sélection à zéro. Les listes imprimées " +
                    "de frmRelFacImp (liste totale, INPI, PE, récapitulatifs) ne sont pas encore portées.", true,
                    "Case à cocher", "Facture", "Restant dû"),
                Marche("Abaissement", "Chaque facture cochée passe au niveau inférieur (1 vers 0, 2 vers 1, 3 vers 2). Une facture au niveau 0 est refusée " +
                    "en rouge ; les autres sont abaissées. La relance retirée passe à « annulée » dans l'historique, et ses frais encore dus reçoivent un avoir.", false, "Niveau"),
                Marche("Lettres de relance", "Une demande pour toute la sélection ; pour chaque facture cochée : sa lettre, la facture impayée (FIMP_JOINDRE_FACTURE) " +
                    "et les factures de frais encore dues, prêtes à imprimer, ou par courriel si FIMP_ENVOI_COURRIEL = O et si le client a une adresse (modèle FIMP_MODEL_EMAIL_DEFAUT). Les frais de la relance sont facturés si leur titre est coché dans " +
                    "FIMP_ARTICLES_TITRES_RELANCE. Chaque facture passe ensuite au niveau suivant, et la relance entre dans l'historique. Une facture déjà " +
                    "relancée trois fois, réglée depuis la recherche ou sans aucune adresse est refusée en rouge ; les autres partent.", false,
                    "Articles par lettre", "Lettres", "Niveau suivant"),
                Marche("Passage en perte, réédition, historique", "« Passer en perte » solde le reste dû de chaque facture cochée par un encaissement (perte ou profit, " +
                    "par défaut FIMP_MODE_PAIEMENT_PERTE), ventilé sur son affaire. « Rééditer la relance » rouvre les documents de la dernière relance. " +
                    "« Historique des relances » liste les relances de la facture, avec leurs frais et leurs avoirs.", false, "Passage en perte ou profit"),
            ],
            // fix-ok: cause mesurée (EcransGeneresCheck, 05/12/2026 : « aucune ligne de demonstration ») : huit exemples anonymes, un par combinaison d'état et de niveau.
            Lignes =
            [
                Ligne("Facture 01", $"client Alpha · restant dû {Euros(24_000)} · niveau 0", "Factures impayées", "AFaire"),
                Ligne("Facture 02", $"client Bêta · restant dû {Euros(118_050)} · niveau 1", "Factures impayées", "EnCours"),
                Ligne("Facture 03", $"client Gamma · restant dû {Euros(7_500)} · mise en demeure", "Factures impayées", "Validee"),
                Ligne("Facture 04", $"client Alpha · restant dû {Euros(9_640)} · niveau 0", "Factures impayées", "AFaire"),
                Ligne("Facture 05", $"client Delta · restant dû {Euros(241_000)} · niveau 2", "Factures impayées", "EnCours"),
                Ligne("Facture 06", $"client Epsilon · restant dû {Euros(3_839)} · niveau 0", "Factures impayées", "AFaire"),
                Ligne("Facture 07", $"client Zêta · restant dû {Euros(51_000)} · mise en demeure", "Factures impayées", "Validee"),
                Ligne("Facture 08", $"client Bêta · restant dû {Euros(62_000)} · niveau 1", "Factures impayées", "EnCours"),
            ],
        },

        new DescripteurEcran
        {
            // frmRelFacImp.frm en mode « Creances » (menu CREANCESCLI, frmLeft.frm:919-923 ; caption VB6 « Etat des créances - clients divers ») : la
            // liste des impayés SANS l'abaissement ni les lettres (cmdDecrementer, ChkLettres et chkMail masqués, Form_Activate :2198-2207).
            // Lecteur : LecteurCreancesClientsDivers (LecteurRelancesFactures.cs). Son seul geste, « Visualiser » (cmdImprimer), pose la liste choisie dans la
            // file des éditions (EcrivainCreancesClientsDivers) : son titre et ses restes dus sont ceux des critères, qui partent donc avec lui
            // (ParametresCherchent, lot 18 du plan-9ec7f16d, 26/12/2026).
            Code = "PROC_CREANCESCLI", Titre = "Créances clients", Sujet = "créances clients",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une facture ou un client…",
            Criteres = ["Niveau de relance", "Client", "Numéros de facture", "Montant minimum", "Montant maximum", "Date de début", "Date de fin",
                        "INPI", "Autres", "Utilisateur", "Factures de frais"],
            Parametres =
            [
                Champ.Liste("Liste à imprimer", "Liste complète", "Avec adresse clients", "Avec libellés articles", "Avec montants détaillés"),
                Champ.Liste("Niveau de relance", "Tous", "0", "1", "2", "3"), Champ.Texte("Client"), Champ.Texte("Numéros de facture"),
                Champ.Montant("Montant minimum"), Champ.Montant("Montant maximum"), Champ.Date("Date de début"), Champ.Date("Date de fin"),
                Champ.Liste("INPI", "oui", "non"), Champ.Liste("Autres", "oui", "non"), Champ.Texte("Utilisateur"),
            ],
            ParametresCherchent = true,
            EtatsGestes = new Dictionary<string, string[]> { ["Visualiser"] = ["AFaire", "EnCours", "Validee"] },
            Valider = "Visualiser",
            Gestes = ["Visualiser"],
            Rang = 5,
            Etats = EtatsEcran.Trois("Jamais relancée", "Relancée", "Mise en demeure"),
            Groupes = ["Factures impayées"],
            Sections =
            [
                Marche("Filtres", "Mode « créances » : les critères des factures impayées, sans abaissement ni lettres. Les ventilations ne comptent " +
                    "qu'à la date de fin de période. « INPI » et « Autres » : vide ou « oui » = coché, « non » = décoché. Rien n'est lu avant Rechercher. " +
                    "« Visualiser » place l'état dans la file des éditions : « Liste complète » (par défaut) porte toute la recherche, les autres listes les " +
                    "factures cochées.", true,
                    "Niveau de relance", "Client", "Montant minimum", "Montant maximum", "Période", "INPI", "Autres", "Utilisateur"),
            ],
            Lignes =
            [
                Ligne("Facture 01", $"client Alpha · restant dû {Euros(24_000)} · niveau 0", "Factures impayées", "AFaire"),
                Ligne("Facture 02", $"client Bêta · restant dû {Euros(118_050)} · niveau 1", "Factures impayées", "EnCours"),
                Ligne("Facture 03", $"client Gamma · restant dû {Euros(7_500)} · mise en demeure", "Factures impayées", "Validee"),
                Ligne("Facture 04", $"client Alpha · restant dû {Euros(9_640)} · niveau 0", "Factures impayées", "AFaire"),
                Ligne("Facture 05", $"client Delta · restant dû {Euros(241_000)} · niveau 2", "Factures impayées", "EnCours"),
                Ligne("Facture 06", $"client Epsilon · restant dû {Euros(3_839)} · niveau 0", "Factures impayées", "AFaire"),
                Ligne("Facture 07", $"client Zêta · restant dû {Euros(51_000)} · mise en demeure", "Factures impayées", "Validee"),
                Ligne("Facture 08", $"client Bêta · restant dû {Euros(62_000)} · niveau 1", "Factures impayées", "EnCours"),
            ],
        },

        // fix-ok: cause MESUREE (revue du lot 21 : « balance : les types WEB, PC, greffes et divers ne sont pas faits ») : le descripteur n'offrait aucun
        // paramètre de type, donc seul « Cptes standard » était atteignable ; les quatre autres types de frmBalanceClients.frm (:325-395, :771-916) ne
        // sortaient jamais. Ajouté : « Type de balance » (Champ.Liste), lu par LecteurBalanceClients.LireCriteres.
        // Balance des clients en compte (menu Expresso « Balance des clients », CLIBALANCE = frmBalanceClients.frm, ses cinq types : standard,
        // WEB, PC, greffes, divers ; lot 21, 05/12/2026). Le calcul : LecteurBalanceClients.cs ; « Visualiser » pose l'etat dans la file des
        // editions : EcrivainBalanceClients.cs.
        new DescripteurEcran
        {
            Code = "PROC_CLIBALANCE", Titre = "Balance des clients", Sujet = "clients en compte",
            Forme = FormeEcran.Etat,
            // Les criteres de frmBalanceClients.frm (designer, cmdImprimer_Click). Les cases « Exclure les paiements PV » et « Afficher les clients
            // soldés » sont l'INVERSE de chkPV et de chkNonSoldees : decochees (le defaut de la case), elles donnent le defaut de RIG v2.
            Parametres =
            [
                Champ.Date("Date de début"), Champ.Date("Date de fin"),
                Champ.Liste("Type de balance", "Cptes standard", "Cptes WEB", "Cptes PC", "Cptes Greffes", "Clts divers"),
                Champ.Case("Compte attente inclus"), Champ.Case("En sommeil inclus"), Champ.Case("Exclure les paiements PV"),
                Champ.Case("Afficher les clients soldés"), Champ.Case("Non soldées ou soldées durant la période"),
            ],
            // Les colonnes de la balance, dans l'ordre de frmBalanceClients (ABREGE_CLIEN, PRIX_HT ... SOLDE_FIN_CREDIT, :698).
            Colonnes =
            [
                "Abrégé", Champ.Montant("Prix HT"), Champ.Montant("BODACC"), Champ.Montant("INPI"), Champ.Montant("Autres"), Champ.Montant("TVA"),
                Champ.Montant("Total TTC"), Champ.Montant("Total provisions"), Champ.Montant("Solde débit"), Champ.Montant("Solde crédit"),
                Champ.Montant("Solde précédent"), Champ.Montant("Solde fin débit"), Champ.Montant("Solde fin crédit"),
            ],
            Gestes = ["Visualiser"],
            Recherche = "Rechercher un client, un abrégé…",
            Criteres =
            [
                "Date de début", "Date de fin", "Type de balance", "Compte attente inclus", "En sommeil inclus", "Exclure les paiements PV",
                "Afficher les clients soldés", "Non soldées ou soldées durant la période",
            ],
            Valider = "Visualiser",
            Rang = 6,
            // Les tuiles : l'etat du solde a la fin de la periode (la balance de RIG v2 n'en a pas ; choix de la V3 pour la lecture).
            Etats = EtatsEcran.Trois("Débiteurs", "Créditeurs", "Soldés"),
            Groupes = ["Standard"],
            Sections =
            [
                Marche("Filtres", "La période : du 1er du mois à aujourd'hui par défaut. La date de fin ne peut pas précéder la date de début. " +
                    "Le type de balance : Cptes standard par défaut ; WEB, PC, greffes ou clients divers (un seul à la fois).", true,
                    "Date de début", "Date de fin", "Type de balance"),
                Marche("Options", "Compte d'attente (99999999) et clients en sommeil : exclus par défaut. Paiements PV : inclus par défaut. Soldes nuls : écartés par défaut.",
                    false, "Compte attente inclus", "En sommeil inclus", "Exclure les paiements PV", "Afficher les clients soldés",
                    "Non soldées ou soldées durant la période"),
                Marche("Visualiser", "Visualiser place la balance dans la file des éditions, avec son nombre de clients et son total TTC.", true,
                    Champ.Nombre("Clients"), Champ.Montant("Total TTC")),
            ],
            // Lignes de demonstration (6 a 15) : des exemples, rien ne s'y ecrit. Leurs chiffres suivent la regle de frmBalanceClients : fin = precedent
            // + provisions - TTC (credit si positif, debit sinon) ; debit/credit de la periode = TTC - provisions.
            Lignes =
            [
                Ligne("ALPHA", "compte 41900001 · débiteur 1 200,00 €", "Standard", "AFaire", 0, 1) with
                    { Valeurs = ["ALPHA", "1000.00", "0.00", "0.00", "0.00", "200.00", "1200.00", "0.00", "1200.00", "0.00", "0.00", "1200.00", "0.00"] },
                Ligne("BETA", "compte 41900002 · créditeur 600,00 €", "Standard", "EnCours", 0) with
                    { Valeurs = ["BETA", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "500.00", "0.00", "500.00", "100.00", "0.00", "600.00"] },
                Ligne("GAMMA", "compte 41900003 · soldé", "Standard", "Validee", 0, 1, 2) with
                    { Valeurs = ["GAMMA", "300.00", "0.00", "0.00", "0.00", "60.00", "360.00", "360.00", "0.00", "0.00", "0.00", "0.00", "0.00"] },
                Ligne("DELTA", "compte 41900004 · créditeur 250,00 €", "Standard", "EnCours", 0) with
                    { Valeurs = ["DELTA", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "250.00", "0.00", "250.00"] },
                Ligne("EPSILON", "compte 41900005 · débiteur 80,00 €", "Standard", "AFaire", 0) with
                    { Valeurs = ["EPSILON", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "0.00", "-80.00", "80.00", "0.00"] },
                Ligne("ETA", "compte 41900006 · débiteur 400,00 €", "Standard", "AFaire", 0, 1) with
                    { Valeurs = ["ETA", "2000.00", "0.00", "0.00", "0.00", "400.00", "2400.00", "1000.00", "1400.00", "0.00", "1000.00", "400.00", "0.00"] },
            ],
        },

        // LISTE DES CLIENTS (lot 40, menu Expresso CLILISTE = frmEditionListeClient.frm). Critères, lignes : LecteurListeClientsExpresso et
        // CriteresListeClients (LecteurClientsExpresso.cs) ; « Visualiser » pose l'état dans la file des éditions : EcrivainListeClientsExpresso.
        new DescripteurEcran
        {
            Code = "PROC_CLILISTE", Titre = "Liste des clients", Sujet = "clients en compte",
            Forme = FormeEcran.Etat,
            // Les critères de la fenêtre VB6 : les groupes (cochés : tous à l'ouverture), le statut (« Actif »), le type (« Standard »), le tri
            // (« Compte ») et le type d'édition (« Avec adresse ») -- un choix vide vaut celui de la fenêtre à l'ouverture (Form_Load :563-634).
            Parametres =
            [
                Champ.Texte("Groupes de clients"), Champ.Liste("Statut", "Actif", "En sommeil", "Actif et en sommeil"),
                Champ.Liste("Type de clients", "Standard", "PC", "WEB", "Standard et PC", "Standard et WEB", "PC et WEB", "Standard, PC et WEB"),
                Champ.Liste("Tri", "Compte", "Abrégé", "Nom", "Groupe"), Champ.Liste("Type d'édition", "Avec adresse", "Sans adresse"),
            ],
            // Les colonnes de l'état : compte, abrégé, nom, groupe (m_PreparerRecordset :723), et l'adresse avec adresses (##LISTE_CLIENT_COMPTE).
            Colonnes = ["Compte", "Abrégé", "Nom", "Groupe", "Adresse", "Code postal", "Localité"],
            Gestes = ["Visualiser"],
            Recherche = "Rechercher un client, un abrégé, un compte…",
            Criteres = ["Groupes de clients", "Statut", "Type de clients", "Tri", "Type d'édition"],
            Valider = "Visualiser",
            Rang = 6,
            Etats = EtatsEcran.Trois("Sans nom", "En sommeil", "Actif"),
            Groupes = ["Standard", "Compte PC", "Compte WEB"],
            Sections =
            [
                Marche("Filtres", "Groupes : leurs codes séparés par des virgules (vide : tous les groupes). Statut « Actif » par défaut (tout sauf en " +
                    "sommeil), type « Standard » par défaut, tri par compte, avec adresse : une ligne par adresse du client, et seuls les clients qui ont " +
                    "une adresse. Un groupe inconnu est refusé en rouge.", true,
                    "Groupes de clients", "Statut", "Type de clients", "Tri", "Type d'édition"),
                Marche("Visualiser", "Visualiser place la liste entière dans la file des éditions, avec le titre de RIG v2 (« Liste des clients en compte- " +
                    "Actif - Triée par Numéro de compte client »). Sans ligne : « Aucun élément trouvé », rien n'est posé.", true,
                    Champ.Nombre("Clients"), Champ.Nombre("Lignes")),
            ],
            Lignes =
            [
                Ligne("Client Alpha", "compte 41100001 · abrégé ALPHA · Standard · 1 rue des Lilas 75001 Paris", "Standard", "Validee", 0, 1) with
                    { Valeurs = ["41100001", "ALPHA", "Client Alpha", "Standard", "1 rue des Lilas", "75001", "Paris"] },
                Ligne("Client Bêta", "compte 41100002 · abrégé BETA · Standard · 2 avenue Foch 69001 Lyon", "Standard", "Validee", 0, 1) with
                    { Valeurs = ["41100002", "BETA", "Client Bêta", "Standard", "2 avenue Foch", "69001", "Lyon"] },
                Ligne("Client Gamma", "compte 41100003 · abrégé GAMMA · Comptes PC · en sommeil", "Compte PC", "EnCours", 0) with
                    { Valeurs = ["41100003", "GAMMA", "Client Gamma", "Comptes PC", "3 quai Est", "33000", "Bordeaux"] },
                Ligne("DELTA", "compte 41100004 · abrégé DELTA · Standard", "Standard", "AFaire", 0) with
                    { Valeurs = ["41100004", "DELTA", "", "Standard", "4 place Nord", "59000", "Lille"] },
                Ligne("Client Epsilon", "compte 41100005 · abrégé EPSI · Comptes WEB · 5 cours Sud 13001 Marseille", "Compte WEB", "Validee", 0, 1) with
                    { Valeurs = ["41100005", "EPSI", "Client Epsilon", "Comptes WEB", "5 cours Sud", "13001", "Marseille"] },
                Ligne("Client Zêta", "compte 41100006 · abrégé ZETA · Standard · en sommeil", "Standard", "EnCours", 0) with
                    { Valeurs = ["41100006", "ZETA", "Client Zêta", "Standard", "6 rue Ouest", "44000", "Nantes"] },
            ],
        },

        // ÉTIQUETTES DES CLIENTS (lot 40, menu Expresso CLIETIQUETTE = frmClientEtiquettes.frm) : les clients en compte actifs hors PC, à cocher ;
        // « Visualiser » pose leurs étiquettes (deux par ligne) dans la file des éditions. Lecteur : LecteurEtiquettesClients ; écrivain :
        // EcrivainEtiquettesClients.
        new DescripteurEcran
        {
            Code = "PROC_CLIETIQUETTE", Titre = "Étiquettes des clients", Sujet = "clients en compte",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un client, un abrégé, un compte…",
            // Les colonnes de la liste VB6 (ChargeList :203-206), en critères : elles réduisent la liste ; seuls les clients cochés ont une étiquette.
            Criteres = [RoutesClients.ChampAbrege, RoutesClients.ChampNom, RoutesClients.ChampCompte],
            Valider = "Visualiser",
            Gestes = ["Visualiser"],
            // Toute ligne se coche : l'état de la ligne dit seulement ce que l'étiquette portera (RIG v2 imprime tout client coché).
            EtatsGestes = new Dictionary<string, string[]> { ["Visualiser"] = ["AFaire", "EnCours", "Validee"] },
            Rang = 3,
            Etats = EtatsEcran.Trois("Sans adresse", "Adresse à compléter", "Adresse par défaut"),
            Groupes = ["Clients en compte"],
            Sections =
            [
                Marche("Sélection", "Les clients en compte actifs, hors comptes PC, triés par abrégé (la liste de RIG v2). Cochez ceux dont il faut une " +
                    "étiquette ; « Sélectionner tout » coche toute la liste.", true, "Case à cocher", "Client", "Adresse"),
                Marche("Étiquettes", "Une étiquette par client coché : civilité, nom et prénom, puis l'adresse par défaut ; deux étiquettes par ligne, " +
                    "dans l'ordre de la liste. Sans adresse par défaut, l'étiquette n'a que le nom. Un client qui n'est plus actif est refusé en rouge.", false,
                    "Nom", "Adresse", "Code postal", "Ville"),
            ],
            Lignes =
            [
                Ligne("M. Alpha Jean", "compte 41100001 · abrégé ALPHA · 1 rue des Lilas 75001 Paris", "Clients en compte", "Validee"),
                Ligne("Mme Bêta Anne", "compte 41100002 · abrégé BETA · 2 avenue Foch 69001 Lyon", "Clients en compte", "Validee"),
                Ligne("Cabinet Gamma", "compte 41100003 · abrégé GAMMA · sans adresse par défaut", "Clients en compte", "AFaire"),
                Ligne("Étude Delta", "compte 41100004 · abrégé DELTA · 4 place Nord", "Clients en compte", "EnCours"),
                Ligne("SCP Epsilon", "compte 41100005 · abrégé EPSI · 5 cours Sud 13001 Marseille", "Clients en compte", "Validee"),
                Ligne("Maître Zêta", "compte 41100006 · abrégé ZETA · sans adresse par défaut", "Clients en compte", "AFaire"),
            ],
        },

        // ÉVOLUTION DU CA (lot 40, menu Expresso CLIEVOLSOLDEW = frmClientEvolSolde.frm, comptes WEB par défaut) : le CA par client et par mois.
        // Critères et lignes : LecteurEvolutionCaClients et CriteresEvolutionCa ; « Visualiser » : EcrivainEvolutionCaClients.
        new DescripteurEcran
        {
            Code = "PROC_CLIEVOLSOLDE", Titre = "Évolution du CA", Sujet = "clients en compte",
            Forme = FormeEcran.Etat,
            // La période (du 1er janvier au dernier jour du mois courant par défaut, Form_Load :322-329) et le type de comptes (optStd, optPC, optWEB ;
            // vide : WEB, comme le menu CLIEVOLSOLDEW, frmLeft.frm:1006-1011).
            Parametres = [Champ.Date("Date de début"), Champ.Date("Date de fin"), Champ.Liste("Type de comptes", "Comptes WEB", "Comptes standard", "Comptes PC")],
            // L'année en texte, pas en nombre : le pied de l'état additionne les colonnes Nombre et Montant, et un « Total année » n'a pas de sens
            // (capture du lot 40, 09/12/2026 : « Total année 6 078 » sous trois mois de 2026).
            Colonnes = ["Année", "Mois", "Abrégé", "Nom", Champ.Montant("CA du mois")],
            Gestes = ["Visualiser"],
            Recherche = "Rechercher un client, un abrégé…",
            Criteres = ["Date de début", "Date de fin", "Type de comptes"],
            Valider = "Visualiser",
            Rang = 6,
            Etats = EtatsEcran.Trois("CA négatif", "CA nul", "CA positif"),
            Groupes = ["Comptes WEB", "Comptes standard", "Comptes PC"],
            Sections =
            [
                Marche("Filtres", "La période : le début est ramené au 1er de son mois, la fin va jusqu'au dernier jour de son mois ; elle ne peut pas " +
                    "précéder le début. Le type de comptes : WEB par défaut, ou standard, ou PC.", true, "Date de début", "Date de fin", "Type de comptes"),
                Marche("Visualiser", "Visualiser place l'évolution dans la file des éditions : une ligne par client et par mois, le total des articles TTC " +
                    "facturés. Sans ligne : « Aucun élément trouvé ».", true, Champ.Nombre("Lignes"), Champ.Montant("Total TTC")),
            ],
            Lignes =
            [
                Ligne("ALPHA", "janvier 2026 · Client Alpha · 1 200,00 €", "Comptes WEB", "Validee", 0, 1) with
                    { Valeurs = ["2026", "01", "ALPHA", "Client Alpha", "1200.00"] },
                Ligne("BETA", "janvier 2026 · Client Bêta · 360,00 €", "Comptes WEB", "Validee", 0, 1) with
                    { Valeurs = ["2026", "01", "BETA", "Client Bêta", "360.00"] },
                Ligne("ALPHA", "février 2026 · Client Alpha · 0,00 €", "Comptes WEB", "EnCours", 0) with
                    { Valeurs = ["2026", "02", "ALPHA", "Client Alpha", "0.00"] },
                Ligne("GAMMA", "février 2026 · Client Gamma · -40,00 €", "Comptes WEB", "AFaire", 0) with
                    { Valeurs = ["2026", "02", "GAMMA", "Client Gamma", "-40.00"] },
                Ligne("BETA", "mars 2026 · Client Bêta · 75,00 €", "Comptes WEB", "Validee", 0, 1) with
                    { Valeurs = ["2026", "03", "BETA", "Client Bêta", "75.00"] },
                Ligne("DELTA", "mars 2026 · Client Delta · 410,00 €", "Comptes WEB", "Validee", 0, 1) with
                    { Valeurs = ["2026", "03", "DELTA", "Client Delta", "410.00"] },
            ],
        },

        // ---- LOT 45 (« Expresso 2c », 11/12/2026) : les fenêtres clients laissées par le lot 21. Lecteurs : LecteurClientsExpresso.cs (fin du
        // fichier) ; écrivains : EcrivainClientsExpresso.cs (fin du fichier). Sources : frmGestClienDivers.frm (CLIDIVERS), FrmAddProviCliCmpte.frm
        // (CLIPROVI, CLIPROVIW, CLIPROVILR), frmGestTropPercus.frm (TROPPERCU), frmCpteMandataires.frm (CPTEMANDATAIRE),
        // FrmCentralisationCOmpteAvocat.frm (CENTRAVOC) ; menus : frmLeft.frm:578, :684, :754, :806, :948, :1029.

        // CLIENTS DIVERS (frmGestClienDivers.frm) : la recherche (cmdRecherche_Click :2011-2154), la fiche et sa mise à jour (CmdMiseAjour_Click
        // :1889-2010), la fusion sur un client maître (cmdFusionner_Click :1589-1682, FusionClientDivers :3794-3889). La fenêtre s'ouvre vide.
        new DescripteurEcran
        {
            Code = "PROC_CLIDIVERS", Titre = "Clients divers", Sujet = "clients divers",
            Forme = FormeEcran.Referentiel,
            // Les colonnes de la fiche de RIG v2 (cbocivilite, txtNom, txtPrenom, chkCltActif) : la grille les saisit, au même libellé.
            Colonnes = [Champ.Texte("Civilité"), Champ.Requis("Nom"), Champ.Texte("Prénom"), Champ.Liste("Statut", "A", "S").Requis()],
            Recherche = "Rechercher un client divers : nom, prénom, abrégé…",
            // optContenant (vide : « commençant par »), cboStatut (vide : « Tous ») et la période de dernière modification (DtpDebut, DtpFin :
            // aujourd'hui par défaut), qui ne sert que sans texte (:2070-2073).
            Criteres = ["Contenant", "Statut", "Du", "Au"],
            Valider = "Mettre à jour",
            // Le menu de la ligne (cmdDetailUtilisation :2549-2696, MnuEtatClient :3309-3445) : un classeur et un document rendus au poste.
            Gestes = ["Détail des utilisations", "État général du client"],
            Rang = 6,
            Etats = EtatsEcran.Trois("Sans adresse", "En sommeil", "Actif"),
            Groupes = ["Clients divers"],
            Suppression = false,
            SectionsAjout = new Dictionary<string, string[]> { ["Clients divers"] = ["Adresse", "Identification", "Paramétrage"] },
            SectionsParGroupe = new Dictionary<string, string[]> { ["Clients divers"] = ["Adresse", "Identification", "Paramétrage", "Fusion", "Utilisation"] },
            Sections =
            [
                Marche("Adresse", "L'adresse par défaut du client : la ligne est obligatoire (« L'adresse ne peut pas être vide »).", true,
                    Champ.Requis("Adresse"), Champ.Texte("Complément"), Champ.Texte("Code postal"), Champ.Texte("Ville")),
                Marche("Identification", "Le courriel, le SIREN et la date de naissance (jj/mm/aaaa).", false,
                    Champ.Texte("E-mail"), Champ.Texte("SIREN"), Champ.Date("Date de naissance")),
                Marche("Paramétrage", "Client spécial : groupe DS et relevé de factures (chkSpecial).", false, Champ.Case("Client spécial")),
                Marche("Fusion", "L'abrégé du client maître : ce client y est fusionné (factures, encaissements, demandes...) puis supprimé, sans retour " +
                    "possible. Un nom très différent de celui du maître est refusé en rouge, sauf si la case est cochée.", false,
                    Champ.Texte("Client maître"), Champ.Case("Fusionner malgré des noms très différents")),
                Marche("Utilisation", "Lu, non modifiable (AfficherUtilisation :3125-3210).", false,
                    Champ.Nombre("Factures"), Champ.Nombre("Encaissements"), Champ.Nombre("Demandes tarifées"), Champ.Nombre("Clients d'expédition")),
            ],
            Lignes =
            [
                Ligne("M. Alpha Jean", "abrégé DI00000001 · 1 rue des Lilas 75001 Paris", "Clients divers", "Validee") with { Valeurs = ["M.", "ALPHA", "Jean", "A"] },
                Ligne("Mme Bêta Anne", "abrégé DI00000002 · 2 avenue Foch 69001 Lyon", "Clients divers", "Validee") with { Valeurs = ["MME", "BETA", "Anne", "A"] },
                Ligne("Cabinet Gamma", "abrégé DI00000003 · sans adresse", "Clients divers", "AFaire") with { Valeurs = ["PM", "CABINET GAMMA", "", "A"] },
                Ligne("Étude Delta", "abrégé DI00000004 · en sommeil", "Clients divers", "EnCours") with { Valeurs = ["PM", "ETUDE DELTA", "", "S"] },
                Ligne("M. Epsilon Paul", "abrégé DI00000005 · 5 cours Sud 13001 Marseille", "Clients divers", "Validee") with { Valeurs = ["M.", "EPSILON", "Paul", "A"] },
                Ligne("Société Zêta", "abrégé DI00000006 · en sommeil", "Clients divers", "EnCours") with { Valeurs = ["PM", "SOCIETE ZETA", "", "S"] },
            ],
        },

        // STATISTIQUES DES CLIENTS DIVERS (frmGestClienDivers.frm, onglets « Stats globales » et « Stats de création », et l'« Export excel » de la
        // liste) : les informations générales (cmdStats_Click :2527-2547), les doublons, les inutilisés et les clients sans mouvement
        // (cmdRechStats_Click :2154-2459) et leur fusion, suppression ou mise en sommeil (cmdFusionStats_Click :1683-1880), les créateurs
        // (CmdCharger_Click :1417-1447), l'export (cmdExporter_Click :1504-1578). Une liste à cocher : ses gestes partent sur les lignes cochées.
        new DescripteurEcran
        {
            Code = "PROC_CLIDIVSTATS", Titre = "Statistiques des clients divers", Sujet = "clients divers",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un client divers (nom, abrégé), un créateur…",
            Criteres = ["Liste", "Contenant", "Statut", "Du", "Au"],
            Valider = "Export excel",
            Gestes = ["Export excel", "Fusionner", "Supprimer", "Mettre en sommeil"],
            // « Raffraichir » du cadre « Informations générales » : sans ligne cochée.
            GesteAjout = "Informations générales",
            // Les questions de RIG v2, au mot près (cmdFusionStats_Click :1702, :1791, :1841).
            Confirmations = new Dictionary<string, string>
            {
                ["Fusionner"] = "Vous allez fusionner les clients cochés pour qu'il ne reste qu'un exemplaire de chaque ligne. ATTENTION : Cette opération est " +
                                "irréversible. Confirmez-vous cette opération ?",
                ["Supprimer"] = "Vous allez supprimer les clients inutilisés selectionnés. ATTENTION : Cette opération est irréversible. Confirmez-vous cette opération ?",
                ["Mettre en sommeil"] = "Vous allez mettre en sommeil les clients selectionnés. (Les clients et mouvements associés ne sont donc pas supprimés) " +
                                        "Confirmez-vous cette opération ?",
            },
            Rang = 3,
            Etats = EtatsEcran.Trois("À traiter", "En sommeil", "Lu seulement"),
            Groupes = ["Clients divers", "Doublons", "Inutilisés", "Sans mouvement", "Créateurs"],
            Sections =
            [
                Marche("Filtres", "Liste : « Clients divers » (vide : la recherche de l'écran « Clients divers », avec Contenant, Statut, Du et Au), " +
                    "« Doublons » (mêmes civilité, nom, prénom et adresse, sans casse ni accents), « Inutilisés » (aucune facture, aucun encaissement, " +
                    "aucune demande ne les cite), « Sans mouvement » (actifs, soldés, ni modifiés ni mouvementés depuis deux ans) ou « Créateurs » " +
                    "(les agents qui ont créé ou modifié des clients divers du « Du » au « Au »). Rien n'est lu avant Rechercher.", true,
                    "Liste", "Contenant", "Statut", "Du", "Au"),
                Marche("Gestes", "« Export excel » : le classeur des clients cochés (11 colonnes). « Fusionner » : chaque groupe de doublons coché " +
                    "garde son client le plus ancien, les autres y sont fusionnés puis supprimés. « Supprimer » : les clients inutilisés cochés. « Mettre en " +
                    "sommeil » : les clients sans mouvement cochés. Une ligne qui n'est pas de la bonne liste, ou qui a changé depuis la recherche, reste " +
                    "en rouge ; les autres sont traitées. « Informations générales » : le nombre de clients divers, dont actifs, et le dernier identifiant.",
                    false, "Export excel", "Fusionner", "Supprimer", "Mettre en sommeil", "Informations générales"),
            ],
            Lignes =
            [
                Ligne("M. ALPHA Jean", "1 rue des Lilas 75001 PARIS · 3 exemplaires", "Doublons", "AFaire"),
                Ligne("MME BETA Anne", "2 avenue Foch 69001 LYON · 2 exemplaires", "Doublons", "AFaire"),
                Ligne("M. GAMMA Paul", "abrégé DI00000003 · 5 cours Sud 13001 MARSEILLE · modifié le 02/03/2019", "Inutilisés", "AFaire"),
                Ligne("PM DELTA SARL", "abrégé DI00000004 · 8 place Nord 59000 LILLE · modifié le 10/01/2020 · dernier mouvement le 10/01/2020", "Sans mouvement", "AFaire"),
                Ligne("M. EPSILON Luc", "abrégé DI00000005 · 3 quai Est 33000 BORDEAUX · en sommeil", "Clients divers", "EnCours"),
                Ligne("M. AGENT Jean", "42 clients divers · total de la période : 57 · jagent", "Créateurs", "Validee"),
            ],
        },

        // PROVISIONNER UN COMPTE (FrmAddProviCliCmpte.frm) : le client (m_Controle_Client :528-619), puis l'affaire, l'arrivée, la demande FACT et
        // le lien EXPRIMER (AjoutProvision :234-405), et l'encaissement de la fenêtre de saisie (ULT_CLI_ENCMT_EVOL, enacm_AddEncmt).
        new DescripteurEcran
        {
            Code = "PROC_CLIPROVI", Titre = "Provisionner un compte", Sujet = "provisions des comptes",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une provision : client, abrégé, titre…",
            Criteres = ["Client", "Du", "Au"],
            Valider = "Enregistrer la provision",
            Rang = 5,
            Etats = EtatsEcran.Trois("À saisir", "Provision annulée", "Provision enregistrée"),
            Groupes = ["Comptes standard", "Comptes PC"],
            // Par lot : un client par ligne, son montant, son titre et son payeur (chaque client a son chèque).
            ChampsParLigne = ["Encaissement › Montant", "Encaissement › N° de titre", "Encaissement › Payeur"],
            Marches =
            [
                Marche("Client", "L'abrégé d'un client EN COMPTE (un numéro de PC se complète). Un client en sommeil est refusé ; un client bloqué " +
                    "l'est aussi, sauf si « Accepter un client bloqué » est cochée (la question de RIG v2).", true,
                    Champ.Requis("Client"), Champ.Case("Accepter un client bloqué")),
                Marche("Encaissement", "Le montant (obligatoire, non nul), le mode (celui du client, sinon CH), la date (aujourd'hui par défaut, ni " +
                    "future, ni avant la dernière TVA validée ou le dernier relevé du client), le payeur (obligatoire hors espèces), la banque, le " +
                    "titre et le commentaire.", true,
                    Champ.Montant("Montant").Requis(), Champ.Texte("Mode de paiement"), Champ.Date("Date d'encaissement"), Champ.Texte("Payeur"),
                    Champ.Texte("Banque"), Champ.Texte("N° de titre"), Champ.Texte("Commentaire")),
            ],
            Lignes =
            [
                Ligne("Provision de ALPHA", "compte 41100001 · 1 500,00 € · CH n° 0012345 · le 02/03/2026", "Comptes standard", "Validee", 0, 1),
                Ligne("Provision de BETA", "compte 41100002 · 800,00 € · VIR · le 05/03/2026", "Comptes standard", "Validee", 0, 1),
                Ligne("Provision de GAMMA", "compte 41100003 · saisie annulée", "Comptes standard", "EnCours", 0),
                Ligne("Provision de PC26001", "compte PC 26-000001 · 250,00 € · CH · le 10/03/2026", "Comptes PC", "Validee", 0, 1),
                Ligne("Provision de DELTA", "compte 41100005 · 2 000,00 € · CH n° 0045678 · le 12/03/2026", "Comptes standard", "Validee", 0, 1),
                Ligne("Provision de EPSILON", "compte 41100006 · 300,00 € · ES · le 14/03/2026", "Comptes standard", "Validee", 0, 1),
            ],
        },

        // TROP-PERÇUS (frmGestTropPercus.frm) : la liste (CmdCharger_Click :789-834, CalculerAffairesRemb :836-994, TraiterAffaire :996-1119), la
        // liste des remboursements (EditListeRemb :1300-1473), les lettres-chèques (EditLettreChq :1475-1885, Solde_Factures :2191-2309), le
        // virement (cmdImprimer_Click :1897-1956) et le passage en profit (cmdProfit_Click :1987-2113).
        new DescripteurEcran
        {
            Code = "PROC_TROPPERCU", Titre = "Trop-perçus", Sujet = "affaires à rembourser",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une affaire à rembourser…",
            Criteres = ["Du", "Au", "Toute la base", "Recherche étendue", "Numéros de facture", "Rompu", "Rompu maximum", "Services", "Utilisateur"],
            Valider = "Lettres-chèques",
            Gestes = ["Lettres-chèques", "Virement", "Liste des remboursements", "Passer en profit"],
            Parametres = [Champ.Texte("Banque de remboursement"), Champ.Texte("N° de la première lettre-chèque")],
            Confirmations = new Dictionary<string, string>
            {
                ["Lettres-chèques"] = "Vous êtes sur le point de lancer l'impression des lettres-chèques pour {lignes}. Voulez-vous continuer ?",
                ["Virement"] = "Vous allez générer des écritures de virement pour le remboursement de {lignes}. Voulez-vous continuer ?",
                ["Passer en profit"] = "Confirmez-vous le passage en profit des trop perçus de {lignes} ?",
            },
            Rang = 4,
            Etats = EtatsEcran.Trois("À rembourser", "Bénéficiaire à compléter", "Remboursé"),
            Groupes = ["Trop-perçus"],
            Sections =
            [
                Marche("Filtres", "La période (hier par défaut) porte sur les ventilations, et aussi sur les factures si « Recherche étendue » est " +
                    "cochée ; « Toute la base » l'ignore ; des numéros de facture (« 650 » devient 26-000650) l'ignorent aussi. Rompu : le trop-perçu " +
                    "minimum (EXPRESSO_REMBOURSEMENT, sinon GRPAR_ROMPU) ; « Rompu maximum » l'exclut au-delà. Services : ADM, ENDETT, LEGAL, JUDIC, " +
                    "PROCOLL, RCS (vide : tous). Utilisateur : le login de l'auteur de la dernière facture. Rien n'est lu avant Rechercher.", true,
                    "Période", "Rompu", "Services", "Utilisateur"),
                Marche("Remboursement", "Une lettre-chèque PAR affaire cochée, numérotée à partir du compteur de la banque (ou du numéro saisi), dans " +
                    "l'ordre du greffe (EXPRESSO_LC_ORDRE_NUM) ; ou un virement sans numéro. Chaque affaire reçoit un encaissement négatif et sa " +
                    "ventilation ; une affaire qui n'a plus de trop-perçu est refusée en rouge, les autres partent.", false,
                    "Banque de remboursement", "N° de la première lettre-chèque"),
                Marche("Passage en profit", "Un encaissement « Passage en profit automatique » du mode EXPRESSO_MODE_PAIEMENT_PROFIT, par affaire cochée.",
                    false, "Mode de profit"),
            ],
            Lignes =
            [
                Ligne("Affaire 101", "du 02/03/2026 · encaissé 150,00 € · facturé 120,00 € · à rembourser 30,00 € · M. ALPHA Jean", "Trop-perçus", "AFaire"),
                Ligne("Affaire 102", "du 03/03/2026 · encaissé 80,00 € · facturé 55,40 € · à rembourser 24,60 € · Mme BETA Anne", "Trop-perçus", "AFaire"),
                Ligne("Affaire 103", "du 04/03/2026 · encaissé 40,00 € · facturé 30,00 € · à rembourser 10,00 € · sans nom", "Trop-perçus", "EnCours"),
                Ligne("Affaire 104", "du 05/03/2026 · encaissé 300,00 € · facturé 250,00 € · à rembourser 50,00 € · SCP GAMMA", "Trop-perçus", "AFaire"),
                Ligne("Affaire 105", "du 06/03/2026 · encaissé 20,00 € · facturé 12,00 € · à rembourser 8,00 € · M. DELTA Paul", "Trop-perçus", "AFaire"),
                Ligne("Affaire 106", "du 07/03/2026 · encaissé 60,00 € · facturé 0,00 € · à rembourser 60,00 € · sans nom", "Trop-perçus", "EnCours"),
            ],
        },

        // COMPTES DES MANDATAIRES (frmCpteMandataires.frm) : la liste des tiers payeurs principaux et de leurs comptes PC (m_RemplirLsv :1088-1225),
        // « Imprimer » (cmdImprimer_Click :522-553, m_RemplirCrystal :555-847 : Expresso_CpteMandataire.rpt) et « Imprimer la sélection »
        // (cmdImpSelect_Click :885-1032, le tableau Word des payeurs cochés).
        new DescripteurEcran
        {
            Code = "PROC_CPTEMANDATAIRE", Titre = "Comptes des mandataires", Sujet = "tiers payeurs",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un tiers payeur…",
            Criteres = ["Arrêté au", "Clôture des PC"],
            Valider = "Imprimer",
            Gestes = ["Imprimer", "Imprimer la sélection"],
            // RIG v2 imprime le compte de tout payeur coché, quel que soit son solde (cmdImprimer_Click :522-553) : un payeur créditeur (Validee) se
            // coche aussi. Sans cette ligne, sa case restait grisée (capture du 11/12/2026, base de dev : TPG, seul payeur à comptes PC, créditeur).
            EtatsGestes = new Dictionary<string, string[]>
            {
                ["Imprimer"] = ["AFaire", "EnCours", "Validee"], ["Imprimer la sélection"] = ["AFaire", "EnCours", "Validee"],
            },
            Parametres = [Champ.Case("Avec lettre"), Champ.Case("Débiteurs seulement"), Champ.Case("Hors rompu"), Champ.Montant("Seuil")],
            Rang = 3,
            Etats = EtatsEcran.Trois("Débiteur", "Soldé", "Créditeur"),
            Groupes = ["Tiers payeurs"],
            Sections =
            [
                Marche("Filtres", "L'arrêté : le dernier jour du mois précédent par défaut. La clôture des PC : vide (toutes), « clôturées » ou « ouvertes ». " +
                    "Un payeur principal par ligne : ses comptes PC, le facturé, l'encaissé, le solde, les émoluments HT et les débours.", true,
                    "Arrêté au", "Clôture des PC"),
                Marche("Imprimer", "Le compte de chaque payeur coché (Expresso_CpteMandataire.rpt), un compte PC par ligne, dans la file des éditions. " +
                    "« Débiteurs seulement » ne garde que les comptes débiteurs ; « Hors rompu » écarte les soldes sous le rompu du greffe ; « Seuil » ne " +
                    "garde que les soldes sous le seuil.", true, "Avec lettre", "Débiteurs seulement", "Hors rompu", "Seuil"),
            ],
            Lignes =
            [
                Ligne("MAND1", "Maître Alpha · 3 comptes PC · facturé 1 200,00 € · encaissé 1 000,00 € · solde -200,00 €", "Tiers payeurs", "AFaire"),
                Ligne("MAND2", "SCP Bêta · 5 comptes PC · facturé 800,00 € · encaissé 800,00 € · solde 0,00 €", "Tiers payeurs", "EnCours"),
                Ligne("MAND3", "Maître Gamma · 2 comptes PC · facturé 150,00 € · encaissé 300,00 € · solde 150,00 €", "Tiers payeurs", "Validee"),
                Ligne("MAND4", "SELARL Delta · 1 compte PC · facturé 60,00 € · encaissé 0,00 € · solde -60,00 €", "Tiers payeurs", "AFaire"),
                Ligne("TPG", "Trésor public · 12 comptes PC · facturé 2 400,00 € · encaissé 2 400,00 € · solde 0,00 €", "Tiers payeurs", "EnCours"),
                Ligne("MAND5", "Maître Epsilon · 4 comptes PC · facturé 90,00 € · encaissé 120,00 € · solde 30,00 €", "Tiers payeurs", "Validee"),
            ],
        },

        // CENTRALISATION DES AVOCATS (FrmCentralisationCOmpteAvocat.frm) : le paramétrage (Form_Activate :905-993), « Valider la période »
        // (cmdValPer_Click :764-857 : le solde du compte central dans CLIENT_SOLDE), « Imprimer » le mois (cmdImprimer_Click :387-435,
        // m_Remplir_Crystal :437-598) et « Visualiser la période » (cmdVisuPeriode_Click :863-903, m_Remplir_Crystal_periode :600-762).
        new DescripteurEcran
        {
            Code = "PROC_CENTRAVOC", Titre = "Centralisation des avocats", Sujet = "factures des avocats",
            Forme = FormeEcran.Etat,
            Parametres = [Champ.Texte("Période"), Champ.Texte("Avocat"), Champ.Date("Du"), Champ.Date("Au"), Champ.Case("Détail par avocat")],
            Colonnes = ["Date", "Avocat", "Facture", "Libellé", Champ.Montant("Frais de greffe"), Champ.Montant("TVA"), Champ.Montant("Débours"), Champ.Montant("Total TTC")],
            Gestes = ["Valider la période", "Imprimer", "Visualiser la période"],
            Confirmations = new Dictionary<string, string> { ["Valider la période"] = "Vous êtes sur le point de valider le mois choisi. Confirmez-vous cette validation ?" },
            Recherche = "Rechercher une facture, un avocat…",
            Criteres = ["Période", "Avocat"],
            Valider = "Imprimer",
            Rang = 6,
            Etats = EtatsEcran.Trois("Encaissement", "Période ouverte", "Période validée"),
            Groupes = ["Avocats"],
            Sections =
            [
                Marche("Filtres", "La période : un mois (mm/aaaa), celui qui suit la dernière période validée par défaut. L'avocat : son abrégé (vide : " +
                    "tous les avocats, groupe AV, hors compte central GRPAR_CENTRALISATION_COMPTE).", true, "Période", "Avocat"),
                Marche("Valider la période", "Demande le droit comptable (EXPCOMPTA). Le mois doit être terminé, pas déjà validé, et le précédent " +
                    "validé ; le solde du compte central (dernier solde + provisions + encaissements des avocats - factures) s'écrit au 1er du mois suivant.",
                    false, "Droit comptable", "Solde"),
                Marche("Imprimer", "Le compte de centralisation du mois (ou, case cochée, le sous-compte de chaque avocat) dans la file des éditions ; " +
                    "« Visualiser la période » : du « Du » au « Au ».", true, "Période", "Du", "Au"),
            ],
            Lignes =
            [
                Ligne("Facture 26-000101", "le 02/03/2026 · AVALPHA · Maître Alpha · 120,00 € TTC", "Avocats", "EnCours") with
                    { Valeurs = ["02/03/2026", "AVALPHA", "26-000101", "Dépôt d'actes", "80.00", "16.00", "24.00", "120.00"] },
                Ligne("Facture 26-000102", "le 03/03/2026 · AVBETA · Maître Bêta · 60,00 € TTC", "Avocats", "EnCours") with
                    { Valeurs = ["03/03/2026", "AVBETA", "26-000102", "Extrait Kbis", "50.00", "10.00", "0.00", "60.00"] },
                Ligne("Facture 26-000103", "le 05/03/2026 · AVALPHA · Maître Alpha · 36,00 € TTC", "Avocats", "EnCours") with
                    { Valeurs = ["05/03/2026", "AVALPHA", "26-000103", "Copie", "30.00", "6.00", "0.00", "36.00"] },
                Ligne("Facture 26-000077", "le 12/02/2026 · AVGAMMA · Maître Gamma · 90,00 € TTC", "Avocats", "Validee") with
                    { Valeurs = ["12/02/2026", "AVGAMMA", "26-000077", "Dépôt d'actes", "60.00", "12.00", "18.00", "90.00"] },
                Ligne("Encaissement de AVDELTA", "le 09/03/2026 · AVDELTA · Maître Delta · Encaissement CH n°0001234 · 24,00 €", "Avocats", "AFaire") with
                    { Valeurs = ["09/03/2026", "AVDELTA", "", "Encaissement CH n°0001234", "0.00", "0.00", "0.00", "24.00"] },
                Ligne("Facture 26-000078", "le 20/02/2026 · AVBETA · Maître Bêta · 48,00 € TTC", "Avocats", "Validee") with
                    { Valeurs = ["20/02/2026", "AVBETA", "26-000078", "Extrait Kbis", "40.00", "8.00", "0.00", "48.00"] },
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);

    /// Un montant tenu en centimes entiers (125000 = 1 250,00 €), affiché comme web/src/format.ts (euros, deux décimales).
    private static string Euros(long centimes)
    {
        var signe = centimes < 0 ? "-" : "";
        var entiers = (Math.Abs(centimes) / 100).ToString("N0", CultureInfo.InvariantCulture).Replace(',', ' ');
        return $"{signe}{entiers},{Math.Abs(centimes) % 100:00} €";
    }
}
