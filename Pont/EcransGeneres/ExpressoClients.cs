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
// HORS DE CE LOT (décision du chef, msg-91451abf, 05/12/2026), chacun à son lot :
//   - lot 40 : la liste imprimée des clients (CLILISTE, frmEditionListeClient), l'édition des étiquettes (CLIETIQUETTE, frmClientEtiquettes),
//     l'évolution du CA (CLIEVOLSOLDEW, frmClientEvolSolde) et les lettres de relance (« Lettre(s) de relance » de frmRelFacImp) ;
//   - un lot que le chef ajoutera à la réception : les clients divers (CLIDIVERS, frmGestClienDivers), la provision d'un compte (CLIPROVI,
//     FrmAddProviCliCmpte), les trop-perçus (TROPPERCU, frmGestTropPercus), les comptes mandataires (CPTEMANDATAIRE, frmCpteMandataires),
//     la centralisation des comptes avocats (CENTRAVOC, FrmCentralisationCOmpteAvocat) et la recherche d'avocat (frmRechAvocat) ;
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
                Marche("Identité", "Le prénom et le numéro SIREN.", false, Champ.Texte("Prénom"), Champ.Texte("SIREN")),
                // L'adresse PAR DÉFAUT (rec.ClientAdresse, ParDefaut = 1 : celle que prend la facture, EcritureFactures.cs:141).
                Marche("Adresse", "L'adresse par défaut, celle que prennent les factures du client. La ligne est obligatoire dès qu'une autre case de " +
                    "l'adresse est remplie, et une adresse existante ne se vide pas.", false,
                    Champ.Texte(RoutesClients.ChampLigneAdresse), Champ.Texte(RoutesClients.ChampComplementAdresse),
                    Champ.Texte(RoutesClients.ChampCodePostal), Champ.Texte(RoutesClients.ChampVille)),
                // La TOQUE et la BOÎTE GREFFE (rec.ClientAdresse, types T et B, ParDefaut = 0 ; frmClient.frm, lvwAdresse) : une par type, facultatives.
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
                    "autre client ; l'abrégé est ses 8 derniers caractères. Relié, le compte ne repasse pas en compte standard.", false,
                    Champ.Case("Compte PC"), Champ.Texte("N° de PC")),
                Marche("Communication", "Le courriel, le téléphone fixe et le portable.", false,
                    Champ.Texte("Courriel"), Champ.Texte("Téléphone"), Champ.Texte("Portable")),
                // Les CONTACTS (frmClient.frm, « Informations Contacts », lvwContacts ; rec.ClientContact) : une ligne par personne, un nom ou un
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
            // Le bouton « Édition » de la phase Saisie (PROC_RELCLI.cs:725) : les relevés des comptes cochés, sans solde (EcrivainRelevesClients).
            Gestes = ["Éditer les relevés"],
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
            // frmRelFacImp.frm : « Charger » (la liste, #LA :2538-2557 ; le reste dû, imputation :2714-2810) et l'abaissement du niveau
            // (m_DecrementerNiveau :1262-1325). La liste s'ouvre vide. Lecteur : LecteurRelancesFactures.cs ; écrivain : EcrivainRelancesFactures.cs.
            // NON REPRIS : « Relancer » (lettres de relance, éditions Crystal) : lot 40, décision du chef (msg-91451abf). Le VB6 n'écrit aucun
            // historique de relance (FIMP_RELANCE : aucune écriture, voir EcrivainRelancesFactures.cs).
            // fix-ok: cause MESUREE (décision du chef, msg-91451abf : les lettres de relance vont au lot 40 ; « le compte rendu du lot 21 » ne désignait aucun fichier).
            // fix-ok: cause mesurée (EcransGeneresCheck, 05/12/2026 : son titre n'est pas le libellé du menu « Factures impayées ») : le titre suit le menu.
            Code = "PROC_FIMP", Titre = "Factures impayées", Sujet = "factures impayées",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une facture ou un client…",
            Criteres = ["Niveau de relance", "Client", "Numéros de facture", "Montant minimum", "Montant maximum", "Date de début", "Date de fin",
                        "INPI", "Autres", "Utilisateur"],
            Valider = "Abaisser le niveau de relance des factures cochées",
            // fix-ok: cause mesurée (EcransGeneresCheck, 05/12/2026 : « question du geste … absent des gestes de l'ecran ») : la question vise un geste de Gestes.
            // Valider ne sert de geste que si Gestes est vide (web/src/ecrans/formes/commun.tsx, gestesDe) : même bouton, même route qu'avant.
            Gestes = ["Abaisser le niveau de relance des factures cochées"],
            // frmRelFacImp.frm:1358-1362 : la question avant l'abaissement ; {lignes} cite les factures cochées.
            Confirmations = new Dictionary<string, string>
            {
                ["Abaisser le niveau de relance des factures cochées"] = "Vous allez ramener {lignes} au niveau de relance précédent. Confirmez-vous ?",
            },
            Rang = 4,
            Etats = EtatsEcran.Trois("Jamais relancée", "Relancée", "Mise en demeure"),
            Groupes = ["Factures impayées"],
            Sections =
            [
                Marche("Critères", "Période de création des factures (par défaut : du 1er du mois à aujourd'hui), niveau de relance, client, montant minimum " +
                    "(par défaut : EXPRESSO_RELANCE, sinon GRPAR_ROMPU, sinon 0 €) et maximum du reste dû d'un client, utilisateur qui a créé la facture. " +
                    "« INPI » et « Autres » filtrent les affaires en attente de paiement INPI : vide ou « oui » = coché, « non » = décoché. Un numéro de " +
                    "moins de 9 caractères se complète (« 650 » devient 26-000650). Une recherche par numéro ignore seulement la période ; le niveau, " +
                    "le client, les montants, les types et l'utilisateur s'y appliquent. Rien n'est lu avant Rechercher.", true,
                    "Niveau de relance", "Client", "Montant minimum", "Montant maximum", "Période", "INPI", "Autres", "Utilisateur"),
                Marche("Sélection", "Les factures à abaisser se cochent. Une nouvelle recherche remet la sélection à zéro. Les listes imprimées " +
                    "de frmRelFacImp (liste totale, INPI, PE, récapitulatifs) ne sont pas encore portées.", true,
                    "Case à cocher", "Facture", "Restant dû"),
                Marche("Abaissement", "Chaque facture cochée passe au niveau inférieur (1 vers 0, 2 vers 1, 3 vers 2). Une facture au niveau 0 est refusée " +
                    "en rouge ; tant qu'une ligne est refusée, rien n'est écrit. Les lettres de relance ne sont pas produites par cet écran.", false, "Niveau"),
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
            // Lecteur : LecteurCreancesClientsDivers (LecteurRelancesFactures.cs). Aucun geste : rien n'est écrit.
            // Son seul geste, « Visualiser » (cmdImprimer, les listes Crystal), n'est pas porté : EcrivainCreancesClientsDivers le refuse en le disant.
            Code = "PROC_CREANCESCLI", Titre = "Créances clients", Sujet = "créances clients",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une facture ou un client…",
            Criteres = ["Niveau de relance", "Client", "Numéros de facture", "Montant minimum", "Montant maximum", "Date de début", "Date de fin",
                        "INPI", "Autres", "Utilisateur"],
            Valider = "Visualiser",
            Gestes = ["Visualiser"],
            Rang = 5,
            Etats = EtatsEcran.Trois("Jamais relancée", "Relancée", "Mise en demeure"),
            Groupes = ["Factures impayées"],
            Sections =
            [
                Marche("Critères", "Mode « créances » : les critères des factures impayées, sans abaissement ni lettres. Les ventilations ne comptent " +
                    "qu'à la date de fin de période. « INPI » et « Autres » : vide ou « oui » = coché, « non » = décoché. Rien n'est lu avant Rechercher.", true,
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
                Marche("Critères", "La période : du 1er du mois à aujourd'hui par défaut. La date de fin ne peut pas précéder la date de début. " +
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
