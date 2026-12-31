namespace RigV3Desktop.Pont.EcransGeneres;

// « SUPPRIMER UNE INSCRIPTION », « TRANSFÉRER DES INSCRIPTIONS », « RENOUVELER LE PRIVILÈGE DU TRÉSOR » (PROC_XXINS, PROC_TRA_INS, PROC_RENTP ; plan-502d009e, lot 5, 30/12/2026) : trois
// opérations sur des inscriptions d'endettement qui existent déjà. L'agent choisit, voit l'inscription entière et ce qui change, puis confirme.
// SOURCE : D:\RigApplication\Source\RIG\DLL\Processus\Inscriptions\PROC_XXINS\PROC_XXINS.cs ; VB6\Bin Ult\ULT_SROYER\ULT_SROYER_INS\ULT_9TRA_INS.cls ; Inscription.cs:1365-1418.
// Serveur : LecteurGestesInscriptions.cs (listes et fiches), EcrivainSuppressionInscription.cs, EcrivainTransfertInscriptions.cs, EcrivainRenouvellementTresor.cs.
//
// Les lignes sont une démonstration ANONYME (noms fictifs).
public sealed class DomaineGestesInscriptions : IDomaineEcrans
{
    private static MarcheEcran Marche(string titre, string consigne, params ChampEcran[] champs) => new(titre, consigne, false, champs);

    /// <summary>L'inscription entière, en lecture : la fiche ne porte que les listes que l'inscription a.</summary>
    private static MarcheEcran[] Contenu =>
    [
        Marche("L'inscription", "Ce que le registre porte aujourd'hui.", Champ.Tableau("Caractéristiques")),
        Marche("Débiteurs et créanciers", "Les personnes que l'inscription nomme.", Champ.Tableau("Débiteurs"), Champ.Tableau("Créanciers"), Champ.Tableau("Acteurs")),
        Marche("Garantie", "Ce qui est donné en garantie.", Champ.Tableau("Biens concernés"), Champ.Tableau("Parts nanties"), Champ.Tableau("Warrant")),
        Marche("Actes et mentions", "Ce qui a été inscrit depuis.", Champ.Tableau("Actes d'endettement"), Champ.Tableau("Mentions marginales"), Champ.Tableau("Radiation"), Champ.Tableau("Commentaires")),
    ];

    private static readonly string[] Criteres = ["Numéro d'inscription", "Débiteur", "SIREN du débiteur", "Numéro de gestion", "Créancier"];

    private static LigneEcran Ligne(string nom, string precisions, string etat = "AFaire") => new(nom, precisions, "Inscriptions", etat, []);

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_XXINS", Titre = "Supprimer une inscription", Sujet = "inscriptions", Forme = FormeEcran.Operation, FicheAuxConsequences = true,
            Recherche = "Rechercher un numéro d'inscription, un débiteur, un créancier…", Criteres = Criteres, Colonnes = DomaineInscriptionsExistantes.Colonnes, Valider = "Supprimer", Rang = 4,
            Etats = EtatsEcran.Trois("En vigueur", "Périmée ou radiée", "Supprimée"), Groupes = ["Inscriptions"],
            Sections =
            [
                Marche("Suppression", "Pour une inscription saisie par erreur : elle quitte le registre avec tout ce qu'elle porte. Une inscription éteinte ne se supprime pas, elle se radie. Le numéro libéré est redonné à la prochaine inscription du même type.",
                    Champ.Case("Libérer le numéro d'inscription"), Champ.Tableau("Ce qui disparaît"), Champ.Tableau("Ce qui reste")),
                .. Contenu,
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "Inscription 2026C000401 · Crédit-bail · du 12/01/2026 · Bailleur du Nord"),
                Ligne("Bêta Industrie SAS", "Inscription 2024G000118 · Gage · du 03/05/2024 · Banque Exemple"),
                Ligne("Gamma Conseil SARL", "Inscription 2023L000077 · Location · du 21/09/2023 · Loueur Exemple"),
                Ligne("Delta Négoce", "Inscription 2018C000032 · Crédit-bail · du 14/02/2018 · radiée le 02/03/2021", "EnCours"),
                Ligne("Epsilon Transports", "Inscription 2025T000019 · Privilège du trésor · du 08/07/2025"),
                Ligne("Zêta Bois SARL", "Inscription 2025S000204 · Privilège de la sécurité sociale · du 17/11/2025"),
            ],
        },
        new DescripteurEcran
        {
            Code = "PROC_TRA_INS", Titre = "Transférer des inscriptions", Sujet = "inscriptions", Forme = FormeEcran.Operation, FicheAuxConsequences = true,
            Recherche = "Rechercher le débiteur de départ : son nom, son SIREN, son numéro de gestion…", Criteres = Criteres, Colonnes = DomaineInscriptionsExistantes.Colonnes, Valider = "Transférer", Rang = 5,
            Etats = EtatsEcran.Trois("En vigueur", "Périmée ou radiée", "Transférée"), Groupes = ["Inscriptions"],
            Sections =
            [
                Marche("Transfert", "Cochez les inscriptions d'un seul débiteur, puis désignez celui qui les reçoit : son numéro de gestion, son SIREN ou son nom exact. « Vérifier » dit qui a été reconnu. Le nom écrit sur chaque inscription ne change pas. Si une seule inscription ne peut pas passer, aucune n'est transférée.",
                    Champ.Requis("Débiteur d'arrivée")),
                .. Contenu,
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "Inscription 2026C000401 · Crédit-bail · du 12/01/2026 · Bailleur du Nord"),
                Ligne("Alpha Services SARL", "Inscription 2025C000988 · Crédit-bail · du 30/10/2025 · Bailleur du Nord"),
                Ligne("Alpha Services SARL", "Inscription 2024L000310 · Location · du 11/06/2024 · Loueur Exemple"),
                Ligne("Alpha Services SARL", "Inscription 2017G000054 · Gage · du 19/01/2017 · radiée le 04/04/2022", "EnCours"),
                Ligne("Bêta Industrie SAS", "Inscription 2024G000118 · Gage · du 03/05/2024 · Banque Exemple"),
                Ligne("Gamma Conseil SARL", "Inscription 2023L000077 · Location · du 21/09/2023 · Loueur Exemple"),
            ],
        },
        new DescripteurEcran
        {
            Code = "PROC_RENTP", Titre = "Renouveler le privilège du Trésor", Sujet = "inscriptions du Trésor à renouveler", Forme = FormeEcran.Operation, FicheAuxConsequences = true,
            Recherche = "Rechercher le débiteur : son nom, son SIREN, son numéro de gestion…", Criteres = Criteres, Colonnes = DomaineInscriptionsExistantes.Colonnes, Valider = "Renouveler", Rang = 1,
            Etats = EtatsEcran.Trois("À renouveler", "Péremption dans les trois mois", "Renouvelée"), Groupes = ["Inscriptions"],
            Sections =
            [
                Marche("Inscription", "La nouvelle inscription, remplie d'après l'ancienne. Date vide : la date de travail des inscriptions. L'ancienne est radiée ce jour-là et une mention en marge relie les deux.",
                    Champ.Date("Date d'inscription")),
                Marche("Créance", "Le montant garanti par la nouvelle inscription.", Champ.Montant("Montant total"), Champ.Date("Date d'expiration")),
                Marche("Créancier", "Le comptable public qui demande le renouvellement.",
                    "Nom du créancier", "SIREN du créancier", "Adresse du créancier", "Code postal", "Ville", "Domicile élu"),
                Marche("Facturation", "Client vide : le créancier. Articles vides : l'article du renouvellement ; « Vérifier » les calcule et les pose ici.",
                    Champ.Client("Client à facturer"), Champ.Client("Client d'expédition"), Champ.Zone("Articles"), Champ.Case("Facturer les frais postaux")),
                Marche("Éditions", "La lettre d'envoi, le récépissé, la facture et le bordereau de numérisation partent dans la file des éditions, sauf ceux que vous cochez.",
                    Champ.Case("Sans lettre d'envoi"), Champ.Case("Sans récépissé"), Champ.Case("Sans bordereau de numérisation"), Champ.Case("Sans facture")),
                .. Contenu,
            ],
            Lignes =
            [
                Ligne("Epsilon Transports", "Inscription 2025T000019 · du 08/07/2025 · jusqu'au 08/07/2029"),
                Ligne("Epsilon Transports", "Inscription 2024T000112 · du 02/02/2024 · jusqu'au 02/02/2028"),
                Ligne("Epsilon Transports", "Inscription 2023T000004 · du 05/01/2023 · jusqu'au 05/01/2027", "EnCours"),
                Ligne("Bêta Industrie SAS", "Inscription 2024T000090 · du 16/01/2024 · jusqu'au 16/01/2028"),
                Ligne("Delta Négoce", "Inscription 2023T000021 · du 20/02/2023 · jusqu'au 20/02/2027", "EnCours"),
                Ligne("Zêta Bois SARL", "Inscription 2025T000007 · du 11/03/2025 · jusqu'au 11/03/2029"),
            ],
        },
    ];
}
