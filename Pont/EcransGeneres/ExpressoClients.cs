using System.Globalization;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont.EcransGeneres;

// EXPRESSO, CLIENTS ET TIERS PAYEURS (lot 21 du plan-0b5d53ce, 05/12/2026). Source : Source\VB6\Exe\Rig\RIG_Factu_Expresso (menus
// frmLeft.frm:622-691 pour PAYEURLISTE et CLI*). Decision du chef (« Expresso EN ENTIER », 03/12/2026) : ces ecrans sont RANGES AU MENU
// (Pont/MenuAccueil.cs, groupe Expresso), donc le menage du 03/12 (4beff5fb) ne les retire pas.
// ETAT DE CE FICHIER -- ce qui est fait, prouve au banc (tests/EcransGeneresBaseCheck) : PROC_GCLIENT (clients en compte, CLIGESTION =
// frmListeClients + frmClient : liste, recherche, ajout, modification, champs en rouge ; EcrivainClientsExpresso.cs, LecteurClientsExpresso.cs),
// PROC_GESTTIERSPAYEURS (tiers payeurs, frmPayeurListe et frmPayeurFiche) et PROC_RELCLI (relevé de compte, CLIRELEVE).
// PROC_CLIBALANCE (balance des clients en compte, CLIBALANCE, type « Cptes standard » seul) : fait, LecteurBalanceClients.cs et
// EcrivainBalanceClients.cs. RESTE du lot 21 (non fait, voir le compte rendu) : la suppression d'un client et ses adresses/contacts (cmdSupprimer,
// lvwAdresse), la balance des autres types (CLIBALANCEW, comptes PC, greffes, divers), la relance par lot (RELFACIMP), et les fenetres
// CLIDIVERS, CLIETIQUETTE, CLILISTE, CLIEVOLSOLDE, CLIPROVI, TROPPERCU, CPTEMANDATAIRE, CENTRAVOC, RECHAVOCAT. Les lignes de demonstration sont
// ANONYMES ; branche sur la base du greffe, l'ecran lit la base.
public sealed class DomaineExpressoClients : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        // fix-ok: cause LUE (pas encore au banc) : une ligne de démonstration sans nom s'affichait vide ; le lecteur réel montre l'abrégé à la place
        // (LecteurClientsExpresso.Ligne), la démonstration suit ce cas (« EPSILON », sans nom).
        // Clients en compte (menu Expresso « Clients en compte », CLIGESTION = frmListeClients.frm, avec frmClient.frm pour la fiche). La liste :
        // LecteurClientsExpresso.cs ; Ajouter et Modifier : EcrivainClientsExpresso.cs, qui joue la fiche partagée (EcransMain/EcritureClients.cs :
        // mêmes tables, mêmes refus, un champ rouge par erreur). Suppression et adresses/contacts : NON REPRIS, voir le bandeau.
        new DescripteurEcran
        {
            Code = "PROC_GCLIENT", Titre = "Clients en compte", Sujet = "clients en compte",
            Forme = FormeEcran.Referentiel,
            // Les colonnes de la liste et les cellules de la ligne neuve : les obligatoires de RIG v2 (OPE_IDENTIFICATION : abrégé, nom, groupe,
            // état ; le numéro de compte, DoVerifier :150-152). La clé de chaque colonne est son libellé (RoutesClients.Champ*).
            Colonnes =
            [
                Champ.Requis(RoutesClients.ChampAbrege), Champ.Requis(RoutesClients.ChampNom), Champ.Requis(RoutesClients.ChampCompte),
                Champ.Requis(RoutesClients.ChampGroupe), Champ.Liste(RoutesClients.ChampEtat, "A", "B", "S").Requis(),
            ],
            Recherche = "Rechercher un client, un abrégé, un compte…",
            Criteres = [RoutesClients.ChampAbrege, RoutesClients.ChampNom, RoutesClients.ChampCompte],
            // Bouton final de la fiche (frmClient.frm, cmdValider).
            Valider = "Valider",
            Rang = 5,
            Etats = EtatsEcran.Trois("Sans nom", "Compte bloqué ou en sommeil", "Actif"),
            Groupes = ["Standard", "Compte PC"],
            // Pas de suppression (frmListeClients.frm:566, cmdSupprimer : NON REPRIS) ; pas de copie : une copie enverrait l'identifiant d'origine,
            // que EcritureClients lirait comme une MODIFICATION de ce client.
            Suppression = false,
            Duplication = false,
            // fix-ok: cause MESURÉE sur la capture de la ligne d'ajout (c3-ajouter) : les sections (Identité, Communication, Paramétrage, Informations)
            // n'y apparaissaient pas. FormeReferentiel.tsx:121-132 ne les montre à l'ajout que si SectionsAjout les donne pour le groupe, et sous la
            // ligne en saisie que si SectionsParGroupe les donne ; sans elles, la fiche ne se saisissait ni à la création ni à la modification.
            SectionsAjout = new Dictionary<string, string[]> { ["Standard"] = SectionsFiche, ["Compte PC"] = SectionsFiche },
            SectionsParGroupe = new Dictionary<string, string[]> { ["Standard"] = SectionsFiche, ["Compte PC"] = SectionsFiche },
            Sections =
            [
                new MarcheEcran("Identité", "Le prénom et le numéro SIREN.", false, [Champ.Texte("Prénom"), Champ.Texte("SIREN")]),
                new MarcheEcran("Communication", "Le courriel, le téléphone fixe et le portable.", false,
                    [Champ.Texte("Courriel"), Champ.Texte("Téléphone"), Champ.Texte("Portable")]),
                new MarcheEcran("Paramétrage", "Le mode de paiement (CH si vide), la provision du compte (un montant, « 1 500,00 » ou « 1500.00 ») et le relevé de factures.",
                    false, [Champ.Texte("Mode de paiement"), Champ.Montant("Provision"), Champ.Case("Relevé de factures")]),
                new MarcheEcran("Informations", "Le bloc-notes du client.", false, [Champ.Zone("Bloc-notes")]),
            ],
            // fix-ok: cause MESURÉE au banc EcransGeneresCheck (5 échecs, exit 1) : il exige 6 à 15 lignes de démonstration, et « faites » désigne
            // les SECTIONS (indices 0 à 3), pas les colonnes : [0..4] sortait de l'écran (« franchit une partie hors de l'écran »).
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
        // Tiers payeurs (menu Expresso « PAYEURLISTE », frmPayeurListe.frm + frmPayeurFiche.frm). Restauré de 4beff5fb^ (Configurer.cs) :
        // la grille et la fiche de la V2 (TiersPayeursRigDataGridView.cs ; OPE_TIERSPAYEURSDETAIL.cs:57-66) ; lignes : LecteurTiersPayeursExpresso.cs ;
        // gestes : EcrivainTiersPayeursExpresso.cs (champs rouges sur la colonne ou la section fautive).
        new DescripteurEcran
        {
            Code = "PROC_GESTTIERSPAYEURS", Titre = "Tiers payeurs", Sujet = "tiers payeurs",
            Forme = FormeEcran.Referentiel,
            // La grille et le detail de la V2 (TiersPayeursRigDataGridView.cs ; OPE_TIERSPAYEURSDETAIL.cs:57-66) : la liste ne montre que
            // les payeurs principaux (Payeur.GetPayeursPrincipaux), d'ou les groupes actifs / inactifs (PYEUR_IS_ACTIF), pas « autre payeur ».
            Colonnes = ["Abrégé", "Désignation", "Adresse", "Complément", "Code postal", "Ville", "Courriel", Champ.Case("Actif")],
            Recherche = "Rechercher un tiers payeur, un abrégé, une ville…",
            Criteres = ["Abrégé", "Désignation", "Ville"],
            // Bouton final cite par la fiche v2 : VALIDER (proc_gesttierspayeurs.md, Detail OPE)
            Valider = "Valider",
            Rang = 7,
            Etats = EtatsEcran.Trois("Sans désignation", "Adresse à compléter", "Enregistré"),
            Groupes = ["Actifs", "Inactifs"],
            Sections =
            [
                new MarcheEcran("Abrégé", "Obligatoire, 10 caractères au plus, unique : « L'abrégé saisi existe déjà ». « DEBITEUR » est réservé : « L'abrégé débiteur n'est pas valable ». Les abrégés ATTENTE et TPG ne se modifient pas.", true,
                    ["Abrégé"]),
                new MarcheEcran("Identité", "La désignation est obligatoire. Le mandataire PC rattaché se lit ici.", true,
                    ["Désignation", "Mandataire rattaché"]),
                new MarcheEcran("Adresse", "L'adresse, son complément, le code postal (nettoyé de ses caractères parasites), la ville et le courriel.", false,
                    ["Adresse", "Complément", "Code postal", "Ville", "Courriel"]),
                new MarcheEcran("Enregistrement", "Supprimer n'est possible que si le tiers payeur n'est lié ni à une ventilation ni à une facture : « Suppression impossible ».", true,
                    [Champ.Case("Actif"), "Utilisations"]),
            ],
            Lignes =
            [
                new LigneEcran("Tiers Alpha", "abrégé ALPHA · 75001 Paris", "Actifs", "Validee", [0, 1, 3]),
                new LigneEcran("Tiers Bêta", "abrégé BETA · adresse à compléter", "Actifs", "EnCours", [0, 1]),
                new LigneEcran("Tiers Gamma", "abrégé GAMMA · 69001 Lyon", "Actifs", "Validee", [0, 1, 2, 3]),
                new LigneEcran("Tiers Delta", "abrégé DELTA · adresse à compléter · inactif", "Inactifs", "EnCours", [0]),
                new LigneEcran("ÉPSILON", "abrégé ÉPSILON · sans désignation", "Actifs", "AFaire", []),
                new LigneEcran("Tiers Êta", "abrégé ETA · 13001 Marseille · inactif", "Inactifs", "Validee", [0, 1]),
            ],
        },
        // Relevé de compte (PROC_RELCLI, ancien RIG ; restauré au lot 21 du plan-0b5d53ce, 05/12/2026, depuis 4beff5fb^ Pont/EcransGeneres/Facturer.cs:53-88).
        new DescripteurEcran
        {
            Code = "PROC_RELCLI", Titre = "Relevé de compte", Sujet = "comptes clients",
            Forme = FormeEcran.File,
            Recherche = "Rechercher un client, un compte…",
            Criteres = ["Statut du compte (actifs par défaut)", "Type de compte (standard et greffes par défaut)", "Solde minimum (seuil du greffe)"],
            // La période de l'étape Édition (OPE_EDITION.cs:96-97, :120, :126) part avec le geste : vide, le mois précédent, comme
            // RIG v2 la pose à l'ouverture (EcrivainRelevesClients, lot 12).
            Parametres = [Champ.Date("Date de début"), Champ.Date("Date de fin")],
            // Action citée par la fiche (proc_relcli.md) : « valider les soldes mensuels » (PROC_RELCLI.DoValider, :161-251).
            Valider = "Valider les soldes",
            Rang = 6,
            Etats = EtatsEcran.Trois("À éditer", "Relevé édité", "Soldes validés"),
            Groupes = ["Standard", "Greffes"],
            Sections =
            [
                Marche("Critères", "Statut, type de compte et solde minimum, celui du greffe par défaut. Rien n'est calculé avant Rechercher.", true,
                    "Statut", "Type de compte", "Solde minimum"),
                Marche("Sélection", "Les clients à éditer se cochent. Une nouvelle recherche remet la sélection à zéro.", true,
                    "Case à cocher", "Client", "Compte"),
                Marche("Relevés", "Aperçu d'une ligne, ou édition en masse : envoi par e-mail si une adresse valide existe, sinon impression. Un aperçu est refusé si la fin de période précède son début.", true,
                    "Aperçu", "Édition", "Envoi par e-mail"),
                Marche("Validation des soldes", "Demande le droit comptable (EXPCOMPTA). Complète d'abord les soldes antérieurs des comptes cochés ; puis, si la période est achevée, un solde par mois pour TOUS les comptes actifs, jamais au-delà de la première pièce non comptabilisée, nommée dans l'avertissement. Les relevés eux-mêmes ne sont pas édités par la V3.", true,
                    "Droit comptable", "Pièce bloquante", "Soldes mensuels"),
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
        // Balance des clients en compte (menu Expresso « Balance des clients », CLIBALANCE = frmBalanceClients.frm, type « Cptes standard »
        // seul ; lot 21, 05/12/2026). Le calcul : LecteurBalanceClients.cs ; « Visualiser » pose l'etat dans la file des editions :
        // EcrivainBalanceClients.cs. Les autres types de la VB6 sont NON REPRIS (voir le bandeau du fichier).
        new DescripteurEcran
        {
            Code = "PROC_CLIBALANCE", Titre = "Balance des clients", Sujet = "clients en compte",
            Forme = FormeEcran.Etat,
            // Les criteres de frmBalanceClients.frm (designer, cmdImprimer_Click). Les cases « Exclure les paiements PV » et « Afficher les clients
            // soldés » sont l'INVERSE de chkPV et de chkNonSoldees : decochees (le defaut de la case), elles donnent le defaut de RIG v2.
            Parametres =
            [
                Champ.Date("Date de début"), Champ.Date("Date de fin"),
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
                "Date de début", "Date de fin", "Compte attente inclus", "En sommeil inclus", "Exclure les paiements PV",
                "Afficher les clients soldés", "Non soldées ou soldées durant la période",
            ],
            Valider = "Visualiser",
            Rang = 6,
            // Les tuiles : l'etat du solde a la fin de la periode (la balance de RIG v2 n'en a pas ; choix de la V3 pour la lecture).
            Etats = EtatsEcran.Trois("Débiteurs", "Créditeurs", "Soldés"),
            Groupes = ["Standard"],
            Sections =
            [
                Marche("Critères", "La période : du 1er du mois à aujourd'hui par défaut. La date de fin ne peut pas précéder la date de début.", true,
                    "Date de début", "Date de fin"),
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


    /// Les sections de la fiche client (PROC_GCLIENT) : titres de Sections, saisis à l'ajout et sous la ligne (voir SectionsAjout).
    private static readonly string[] SectionsFiche = ["Identité", "Communication", "Paramétrage", "Informations"];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);

    /// Un montant tenu en centimes entiers (125000 = 1 250,00 €), affiché comme web/src/format.ts
    /// (euros, deux décimales, séparateur de milliers fin).
    private static string Euros(long centimes)
    {
        var signe = centimes < 0 ? "-" : "";
        var entiers = (Math.Abs(centimes) / 100).ToString("N0", CultureInfo.InvariantCulture).Replace(',', ' ');
        return $"{signe}{entiers},{Math.Abs(centimes) % 100:00} €";
    }
}
