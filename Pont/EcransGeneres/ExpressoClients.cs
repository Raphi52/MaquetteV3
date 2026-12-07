using System.Globalization;

namespace RigV3Desktop.Pont.EcransGeneres;

// LES CLIENTS ET LES TIERS PAYEURS DE L'EXPRESSO (plan-0b5d53ce, lot 21, « Expresso 2/6 », 04/12/2026, choix de l'utilisateur du 03/12 :
// l'Expresso EN ENTIER). Source faisant foi : le programme VB6 Expresso, D:\RigApplication\Source\VB6\Exe\Rig\RIG_Factu_Expresso
// (menu : frmLeft.frm, Case « PAYEURLISTE » -> frmPayeurListe, « CLIDIVERS », « CLIGESTION », « CLIRELEVE »...).
// Ecrans de ce fichier : PROC_GCLIENT (liste des clients en compte, lecture), PROC_GESTTIERSPAYEURS (tiers payeurs) et PROC_RELCLI (relevé de compte, repris de l'ancien code retiré le 03/12 :
// EcrivainRelevesClients.cs, LecteurRelevesClients.cs). Lecteur des tiers payeurs : LecteurClientsExpresso.cs ; geste : EcrivainTiersPayeursExpresso.cs.
// Rangés au menu par Pont/MenuAccueil.cs (opération « Clients en compte »), sinon le ménage du 03/12 les retire.
// fix-ok: cause mesuree le 04/12/2026 : l'insertion du descripteur du releve (awk) l'avait placee avant la liste des descripteurs, le fichier
// ne compilait pas dans l'ordre voulu ; reconstruit, puis compiler.ps1 = 0 et EcransGeneresBaseCheck vert (jeux PROC_RELCLI, PROC_GESTTIERSPAYEURS).
// Supprimer les clients cochés (PROC_GCLIENT) : écrit par EcrivainClientsExpresso.cs. Abaisser le niveau de relance des factures cochées
// (PROC_FIMP, frmRelFacImp) : LecteurRelancesFactures.cs et EcrivainRelancesFactures.cs. NON FAITS dans ce lot : les mots de passe et
// l'impression de la liste ; le « Relancer » de PROC_FIMP (lettres, historique) ; les clients divers, les mandataires, les avocats, les
// trop-perçus et les provisions (copie run-216721c949aa-1). La balance, les étiquettes et l'évolution du solde sont à l'autre copie du
// lot 21 (run-1700035da4de-1, attribution du chef). Le compte rendu du lot dit ce qui reste.
//
// Les lignes d'exemple sont ANONYMES (noms fictifs) : la base du greffe les remplace quand le lecteur répond.
public sealed class DomaineExpressoClients : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            // frmListeClients.frm (« Charger », ChargeList :842-930) : les clients en compte, par statut et type de compte, puis par critère.
            // La liste s'ouvre vide (CmdCharger_Click :300-302). Lecteur : LecteurClientsEnCompte (LecteurClientsExpresso.cs).
            Code = "PROC_GCLIENT", Titre = "Clients en compte", Sujet = "clients en compte",
            // « Supprimer les clients cochés » (cmdSupprimer_Click :566-699) : écrit par EcrivainClientsExpresso.cs, tous les clients cochés
            // ensemble, chaque refus en rouge sur sa ligne. La fiche d'un client se lit et se modifie dans « Fiche client » (PROC_FCLIENT) :
            // une File n'ouvre pas de fiche sur une ligne.
            Forme = FormeEcran.File,
            Recherche = "Rechercher un client par son abrégé…",
            Criteres = ["Compte", "Intitulé", "Statut", "Type de compte"],
            Valider = "Supprimer les clients cochés",
            // frmListeClients.frm:662 : la question avant la suppression ; {lignes} cite les clients cochés.
            Confirmations = new Dictionary<string, string> { ["Supprimer les clients cochés"] = "Vous êtes sur le point de supprimer {lignes}. Confirmez-vous la suppression ?" },
            Rang = 2,
            Etats = EtatsEcran.Trois("Bloqué", "En sommeil", "Actif"),
            Groupes = ["Clients en compte"],
            Lignes = [],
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
            ],
        },
        new DescripteurEcran
        {
            Code = "PROC_RELCLI", Titre = "Releve de compte", Sujet = "comptes clients",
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
            // frmRelFacImp.frm : « Charger » (la liste, #LA :2538-2557 ; le reste dû, imputation :2714-2810) et l'abaissement du niveau
            // (m_DecrementerNiveau :1262-1325). La liste s'ouvre vide. Lecteur : LecteurRelancesFactures.cs ; écrivain : EcrivainRelancesFactures.cs.
            // NON REPRIS : « Relancer » (lettres de relance, éditions Crystal) et l'historique des relances : voir le compte rendu du lot 21.
            Code = "PROC_FIMP", Titre = "Relance des factures impayées", Sujet = "factures impayées",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une facture ou un client…",
            Criteres = ["Niveau de relance", "Client", "Numéros de facture", "Montant minimum", "Montant maximum", "Date de début", "Date de fin"],
            Valider = "Abaisser le niveau de relance des factures cochées",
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
                    "(par défaut : EXPRESSO_RELANCE, sinon GRPAR_ROMPU, sinon 0 €) et maximum du reste dû d'un client. Une recherche par numéro ignore les autres " +
                    "critères. Rien n'est lu avant Rechercher.", true, "Niveau de relance", "Client", "Montant minimum", "Montant maximum", "Période"),
                Marche("Sélection", "Les factures à abaisser se cochent. Une nouvelle recherche remet la sélection à zéro.", true,
                    "Case à cocher", "Facture", "Restant dû"),
                Marche("Abaissement", "Chaque facture cochée passe au niveau inférieur (1 vers 0, 2 vers 1, 3 vers 2). Une facture au niveau 0 est refusée " +
                    "en rouge ; tant qu'une ligne est refusée, rien n'est écrit. Les lettres de relance ne sont pas produites par cet écran.", false, "Niveau"),
            ],
            Lignes = [],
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
