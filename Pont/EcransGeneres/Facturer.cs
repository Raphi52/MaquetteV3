using System.Globalization;

namespace RigV3Desktop.Pont.EcransGeneres;

// LE VERBE FACTURER du menu (Facturer, Encaisser, Tenir les comptes, Creances), plus
// « Édition interne d'un Kbis » (verbe Terminer, teinte 3), rangee ici a la demande du lot 6 du plan.
// Chaque descripteur reprend sa fiche RIG v2 (Documentation\reference\proc\proc_<code>.md) :
// les etapes deviennent les marches, les regles les consignes, les controles les messages.
// La section « Detail OPE » fait foi : quand elle contredit le corps de la fiche, c'est elle
// qui est reprise. Le titre reste le libelle du menu (le banc l'exige). Quand le menu, le code
// et la fiche ne disent pas la meme chose, l'ecart est ecrit au commentaire du descripteur :
// il reste a trancher par le chef. Les lignes sont une demonstration ANONYME (noms fictifs).
public sealed class DomaineFacturer : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        // Lot 12 (27/11/2026) : la liste, la fiche et le geste de la base, LecteurModificationCreance.cs et
        // EcrivainModificationCreance.cs. Source : PROC_INTEGCREANCE\MODCREA\ -- la PC choisie et verrouillée
        // (PROC_MODCREANCE.cs:46-61), l'onglet Admissions : une ligne par créance PC, ses montants admis modifiables dans la
        // grille (OPE_ADMISSIONS_DGV_MODCREANCE.cs:146-264, :428-441), VALIDER les enregistre (:559-584). La V3 ouvre la fiche
        // de la ligne. Les onglets Contestations et Défauts de réponse sont des instances : non repris ici.
        new DescripteurEcran
        {
            Code = "PROC_MODCREANCE", Titre = "Modifier une créance", Sujet = "créances admises",
            Forme = FormeEcran.Fiche,
            Recherche = "Rechercher une procédure, un numéro, un créancier…",
            // Critères de la recherche de PC (OPE_RECHERCHE_PC, proc_modcreance.md « Requêtes SQL »).
            Criteres = ["Numéro de la procédure", "Nom de l'affaire"],
            // Bouton cité par la fiche (proc_modcreance.md) : « Valider -> Sauvegarder ».
            Valider = "Valider",
            Rang = 6,
            // Une créance admise se modifie ; la PC tenue par une autre demande s'ouvre en lecture seule (PROC_MODCREANCE.cs:56-60).
            // La liste lue porte « Admise » (AFaire) ou « Verrouillée par un autre » ; la fiche ouverte se saisit puis s'enregistre.
            Etats = [.. EtatsEcran.Trois("Admise", "En saisie", "Modifiée"), new EtatEcran("EnAttente", "Verrouillée par un autre", "en-attente")],
            Groupes = ["Admissions"],
            Sections =
            [
                Marche("Procédure collective", "La procédure de la créance. Si une autre demande la tient, un avertissement la nomme et la fiche s'ouvre en lecture seule.", true,
                    "Numéro", "Nom de l'affaire", Champ.Date("Date d'ouverture")),
                Marche("Créance", "Le créancier et la créance admise, en lecture.", true,
                    "Créancier", "N° SIREN", "N° d'ordre", "Etat", "Nature"),
                Marche("Montants admis", "Les montants de la grille Admissions de RIG v2 : seuls ceux qui changent sont enregistrés ; une case vidée efface le montant.", true,
                    Champ.Montant("Privilégié échu"), Champ.Montant("Privilégié non échu"), Champ.Montant("Privilégié provisionnel"),
                    Champ.Montant("Chirographaire échu"), Champ.Montant("Chirographaire non échu"), Champ.Montant("Chirographaire provisionnel"),
                    Champ.Montant("Super privilégié"), Champ.Montant("Rejeté")),
            ],
            Lignes =
            [
                Ligne("PC 2026/0101, créance n° 1", $"Alpha Services SARL · ALPHA SERVICES · admis {Euros(320_000)}", "Admissions", "AFaire"),
                Ligne("PC 2026/0101, créance n° 2", $"Bêta Industrie SAS · ALPHA SERVICES · admis {Euros(158_000)} · rejeté {Euros(20_000)}", "Admissions", "AFaire"),
                Ligne("PC 2026/0102, créance n° 1", $"Gamma Conseil SARL · BETA INDUSTRIE · admis {Euros(98_000)} · verrouillée par une autre demande", "Admissions", "EnAttente"),
                Ligne("PC 2026/0107, créance n° 1", $"Delta Transports SAS · DELTA TRANSPORTS · admis {Euros(41_000)}", "Admissions", "AFaire"),
                Ligne("PC 2026/0107, créance n° 2", $"Epsilon Habitat SARL · DELTA TRANSPORTS · admis {Euros(12_500)} · rejeté {Euros(2_500)}", "Admissions", "AFaire"),
                Ligne("PC 2026/0111, créance n° 1", $"Zêta Commerce SAS · EPSILON HABITAT · admis {Euros(230_000)}", "Admissions", "AFaire"),
            ],
        },

        // Lot 12 (27/11/2026) : la liste et le geste de la base, LecteurIntegrationCreances (EcrivainIntegrationCreances.cs) ;
        // l'intégration d'une créance : CreancesPcV2.cs. La fiche a un « Rôle » barré qui renvoie au Détail OPE : le rôle repris
        // est celui du Détail (proc_integcreance.md). La V3 intègre les admissions ; ce qui crée une instance est nommé.
        new DescripteurEcran
        {
            Code = "PROC_INTEGCREANCE", Titre = "Intégrer des créances", Sujet = "créances à intégrer",
            Forme = FormeEcran.File,
            Recherche = "Rechercher une créance, un créancier, un numéro de procédure…",
            Criteres = ["Nature : admission, contestation ou défaut de réponse", "Procédure collective (une seule par intégration)", "Fichier de créances"],
            // Bouton cité par la fiche (proc_integcreance.md, Boutons) : INTEGRER_SELECTIONNEES.
            Valider = "Intégrer les créances sélectionnées",
            Rang = 6,
            // Lot 8 du plan-0b5d53ce (03/12/2026) : l'import du fichier (« Importer un nouveau fichier », sans ligne cochée, le fichier
            // choisi sur le poste) et « Supprimer » un fichier importé (menu de la grille des fichiers, OPE_INTEGRER_INTEGCREANCE.cs:398-424,
            // sa question :405-408) -- EcrivainIntegrationCreances.cs, ImportFichierCreances.cs.
            Gestes = ["Intégrer les créances sélectionnées", "Saisir l'audience", "Supprimer le fichier"],
            GesteAjout = "Importer un nouveau fichier",
            // Lot 27 (plan-0b5d53ce) : « Saisir l'audience » ecrit sur chaque contestation cochee son cabinet, son heure, son type de classement et son
            // lieu (ContestationsCreancesV2.SaisirAudienceAsync, par creance, comme RIG v2) ; « Intégrer » lit cette audience sur la creance. Le juge,
            // le greffier et la date prevue du defaut sont communs a la selection (la transitoire n'a pas de colonne pour eux). Le fichier : l'import.
            Parametres = [Champ.Fichier("Fichier de créances"), Champ.Date("Date du cabinet"), "Cabinet", "Heure d'appel", "Type de classement",
                          "Lieu de l'audience", Champ.Date("Date de l'acte introductif (pour les contestations)"),
                          Champ.Liste("Convocation du débiteur", "Le débiteur et son dirigeant", "Le débiteur seul", "Le dirigeant seul"),
                          Champ.Liste("Convocation du créancier", "Le créancier et son mandataire", "Le créancier seul", "Le mandataire seul"), Champ.Case("Sans aucune édition"), Champ.Case("Intégrer malgré une civilité ND"), "Juge", "Greffier", Champ.Date("Date prévue")],
            Confirmations = new Dictionary<string, string>
            {
                ["Supprimer le fichier"] = "Les créances en attente du fichier de : {lignes} seront supprimées.",
            },
            // Une créance en attente ; en erreur (CRTRA_NATURE_ERREUR), elle se ré-intègre ; intégrée, elle sort de la liste. Les trois états restent
            // (EcransGeneresCheck : AFaire, EnCours, Validee sur chaque écran). RESTE (07/12/2026, chef du plan-0b5d53ce) : la tuile « Intégrée » vaut
            // toujours 0 (LecteurIntegrationCreances ne rend que AFaire ou EnCours ; capture du lot 27 : « Intégrée 0 sur 5 »). Le lot 27 l'avait
            // retirée (70ba6ca), ce qui rougissait EcransGeneresCheck ; à trancher dans le socle des tuiles d'une File, pas écran par écran.
            Etats = EtatsEcran.Trois("À intégrer", "En erreur", "Intégrée"),
            Groupes = ["Admissions", "Contestations", "Défauts de réponse"],
            Sections =
            [
                Marche("Import du fichier", "Un fichier de créances, venu d'un cabinet de mandataires (formats Walzack, OGMI, Billioud, Realisme, Cip). Choisissez-le dans « Fichier de créances », puis « Importer un nouveau fichier » : ses créances attendent leur intégration, ses statistiques s'affichent. « Supprimer le fichier » ignore les créances en attente du fichier des lignes cochées.", true,
                    "Fichier", "Procédure collective"),
                Marche("Intégration", "Créance par créance : la créance PC et son créancier dans la PC. Une erreur sur une créance n'arrête pas les autres : elle est notée sur la créance. Contestation : la date et le code du cabinet, l'heure, le type de classement et le lieu, et la date de l'acte introductif quand le fichier ne la porte pas (saisis à côté de la liste) ; défaut de réponse : le juge, le greffier et la date prévue. Elles créent l'instance avec ses parties, son appel, ses évènements et leurs convocations, la facture (contestation) et la décision (défaut).", true,
                    "Nature", "Erreur"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", $"PC 2026/0101 · admis {Euros(320_000)} · saisie le 12/03/2026 · à intégrer", "Admissions", "AFaire"),
                Ligne("Bêta Industrie SAS", $"PC 2026/0109 · admis {Euros(1_580_000)} · saisie le 12/03/2026 · erreur : PC absente en base", "Admissions", "EnCours"),
                Ligne("Gamma Conseil SARL", $"PC 2026/0101 · rejeté {Euros(98_000)} · saisie le 13/03/2026 · à intégrer", "Contestations", "AFaire"),
                Ligne("Epsilon Habitat SARL", $"PC 2026/0101 · aucun montant admis · saisie le 14/03/2026 · à intégrer", "Défauts de réponse", "AFaire"),
                Ligne("Zêta Commerce SAS", $"PC 2026/0102 · admis {Euros(125_000)} · saisie le 15/03/2026 · à intégrer", "Admissions", "AFaire"),
                Ligne("Êta Boulangerie SARL", $"PC 2026/0102 · admis {Euros(62_000)} · saisie le 15/03/2026 · à intégrer", "Admissions", "AFaire"),
            ],
        },

        // Le menu de RIG v2 disait « Extinction RCS », mais la fiche décrit l'édition interne d'un
        // extrait Kbis, sans clôture ni radiation (Détail OPE, MetierDescription). Décision de
        // l'utilisateur (24/11/2026) : l'entrée et l'écran prennent le nom de ce que fait la
        // procédure. Teinte 3 = verbe Terminer.
        new DescripteurEcran
        {
            Code = "PROC_XEX", Titre = "Édition interne d'un Kbis", Sujet = "dossiers RCS",
            Forme = FormeEcran.Operation,
            // UN dossier, désigné par son numéro de gestion (le seul critère, ETP_RCS sans numéro d'identification) : lu dans la
            // base (LecteurKbisInterne.cs, lot 13) ; « Éditer le Kbis » valide la demande XEX du dossier (EcrivainKbisInterne.cs).
            ObjetUnique = true,
            Recherche = "Rechercher un dossier RCS, un numéro de gestion…",
            Criteres = ["Numéro de gestion du dossier RCS"],
            // Action citée par la fiche (proc_xex.md, Détail OPE) : « Edition interne d'un Kbis ».
            Valider = "Éditer le Kbis",
            Rang = 3,
            // États : un dossier sans ou avec Kbis interne déjà édité (ses demandes XEX). Aucun n'est « traité » : RIG v2 valide autant
            // de demandes XEX qu'on édite de Kbis (RIG_DEV, lu le 27/11/2026) -- « Kbis édité » ne fige donc aucune ligne lue.
            Etats = EtatsEcran.Trois("Aucun Kbis interne", "Kbis interne déjà édité", "Kbis édité"),
            Groupes = ["Dossiers RCS"],
            Sections =
            [
                Marche("Dossier RCS", "Recherche par numéro de gestion ; le numéro d'identification n'est pas admis ici. Un dossier doit être choisi avant de valider.", true,
                    "Numéro de gestion", "Désignation"),
                Marche("Demande", "Renseignée à partir du dossier choisi : désignation, numéro de gestion, identifiant interne. Pas de saisie ; la date est toujours celle du jour.", false,
                    "Désignation", "Numéro de gestion", "Identifiant interne"),
                // Ce que l'extrait imprime, lu dans la base (LecteurKbisInterne.cs) ; l'écran le dessine en extrait Kbis (ApercuKbis).
                Marche("Extrait Kbis", "L'extrait du dossier choisi, mise en page nationale : identité, capital, siège, premier dirigeant, première activité. Lu dans la base, sans saisie.", false,
                    "SIREN", "Code greffe", Champ.Date("Date d'immatriculation"), "Dénomination", "Forme juridique", Champ.Montant("Capital"),
                    Champ.Case("Capital variable"), "Monnaie", "Adresse du siège", Champ.Date("Date de début"), "Origine du fonds",
                    "Mode d'exploitation", "Qualité du dirigeant", Champ.Date("Entrée en fonction"), "SIREN du dirigeant",
                    Champ.Zone("Activité"), Champ.Date("Début d'activité"), "Code NAF", Champ.Case("Personne physique")),
            ],
            ApercuKbis = "Extrait Kbis",
            // Le nom d'une ligne est le numéro de gestion : c'est lui qu'on saisit (opération sur UN objet).
            Lignes =
            [
                Ligne("2026B00601", "Alpha Services SARL · 1 Kbis interne, le dernier le 03/03/2026", "Dossiers RCS", "EnCours"),
                Ligne("2026B00602", "Bêta Industrie SAS · aucun Kbis interne édité", "Dossiers RCS", "AFaire"),
                Ligne("2026B00603", "Gamma Conseil SARL · aucun Kbis interne édité", "Dossiers RCS", "AFaire"),
                Ligne("2026B00604", "Delta Transports SAS · 2 Kbis internes, le dernier le 10/03/2026", "Dossiers RCS", "EnCours"),
                Ligne("2026B00605", "Epsilon Habitat SARL · aucun Kbis interne édité", "Dossiers RCS", "AFaire"),
                Ligne("2026B00606", "Zêta Commerce SAS · 1 Kbis interne, le dernier le 16/03/2026", "Dossiers RCS", "EnCours"),
                Ligne("2026B00607", "Êta Boulangerie SARL · aucun Kbis interne édité", "Dossiers RCS", "AFaire"),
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
