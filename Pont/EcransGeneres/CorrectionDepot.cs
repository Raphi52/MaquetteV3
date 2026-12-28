namespace RigV3Desktop.Pont.EcransGeneres;

// LES CORRECTIONS D'UN DEPOT DU REGISTRE (lot 4 du plan-30d57fd7, 28/12/2026, conv-3231) : PROC_XDAS et PROC_XDCA, deux processus VB6 (MODELE_PROCESSUS 1503 et 1506 de RIG_DEV), sans
// fiche proc_*.md. Les champs, dans l'ordre de leurs etapes, au mot pres de Serveur/Socle/EcransGeneres/DepotCorrigeV2.cs ; ce que la correction ecrit : EcrivainCorrectionDepot.cs.
public sealed class DomaineCorrectionDepot : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        Ecran("PROC_XDAS", "Correction d'un dépôt d'actes", "dépôts d'actes",
        [
            Marche("Actes", "Les actes du dépôt : corrigez une ligne, retirez-la, ajoutez-en une. Un acte déjà à l'INPI ne se retire plus.", Actes()),
            Marche("Évènements", "Les évènements de la formalité.",
                Champ.ListeEditable("Évènements de la formalité", "Ordre", "Évènement", "Date d'effet", "Objet du dépôt (oui ou non)", "Texte")),
            Marche("Dépôt", "« Non transmis à l'INPI » vaut pour tous les actes du dépôt.", "N° de dépôt", Champ.Requis("Date du dépôt"), "Catégorie de dépôt",
                Champ.Case("Dépôt gratuit à l'INPI"), Champ.Case("Non transmis à l'INPI"), Champ.Case("Saisie simplifiée")),
            Marche("Éditions", "Les documents préparés par la correction. Cochez ceux à imprimer.", Champ.Case("Imprimer le certificat de dépôt"), Champ.Case("Imprimer l'extrait Kbis"),
                Champ.Case("Imprimer le bordereau de numérisation"), Champ.Case("Imprimer la page de publicité"), Champ.Case("Différer l'impression")),
        ],
        [
            Ligne("BOULANGERIE DE L'EXEMPLE", "Dépôt A2026/000101 du 04/12/2026 · dossier 2020 B 00101 · formalité F26/000101 · 3 actes", 0, "AFaire"),
            Ligne("GARAGE DU MODÈLE", "Dépôt A2026/000102 du 03/12/2026 · dossier 2018 B 00102 · 1 acte · corrigé le 04/12/2026", 0, "Validee"),
            Ligne("SCI DES ESSAIS", "Dépôt A2026/000103 du 01/12/2026 · dossier 2015 D 00103 · 2 actes", 1, "AFaire"),
            Ligne("SAS DU TÉMOIN", "Dépôt A2026/000107 du 30/11/2026 · dossier 2021 B 00107 · formalité F26/000107 · 1 acte", 0, "AFaire"),
            Ligne("ATELIER D'ESSAI", "Dépôt A2026/000108 du 29/11/2026 · dossier 2022 B 00108 · 2 actes", 1, "AFaire"),
            Ligne("FERME DE DÉMONSTRATION", "Dépôt A2026/000109 du 28/11/2026 · dossier 2017 D 00109 · 1 acte · corrigé le 30/11/2026", 1, "Validee"),
        ]),
        Ecran("PROC_XDCA", "Correction d'un dépôt de comptes", "dépôts de comptes",
        [
            Marche("Exercice", "L'exercice déposé : clôture, puis assemblée, puis dépôt.", Champ.Requis("Date de clôture"), Champ.Date("Date limite d'assemblée"), Champ.Date("Date limite de dépôt"),
                Champ.Requis("Type d'exercice"), Champ.Case("Dérogation à la clôture"), Champ.Case("Comptes non approuvés"), Champ.Case("Assemblée prorogée")),
            Marche("Actes", "Les pièces des comptes : le bilan (BILA) est obligatoire. Une pièce déjà à l'INPI ne se retire plus.", Actes()),
            Marche("Dépôt", "Une seule des trois cases. Elle ajoute ou retire la déclaration qui va avec.", "N° de dépôt", Champ.Requis("Date du dépôt"), "Catégorie de dépôt",
                Champ.Case("Comptes confidentiels"), Champ.Case("Résultat confidentiel"), Champ.Case("Présentation simplifiée")),
            Marche("Chiffres des comptes", "Les chiffres du bilan, avec leur monnaie.", "Monnaie", Champ.Montant("Total de l'actif"), Champ.Montant("Chiffre d'affaires"), Champ.Montant("Résultat net"),
                Champ.Montant("Capital social"), Champ.Montant("Capitaux propres"), Champ.Montant("Autres fonds propres"), Champ.Texte("Salariés"), Champ.Texte("Durée du bilan en mois")),
            Marche("Arrivée", "La date d'arrivée de la formalité.", Champ.Requis("Date d'arrivée")),
            Marche("Éditions", "Les documents préparés par la correction. Cochez ceux à imprimer.", Champ.Case("Imprimer le certificat de dépôt"), Champ.Case("Imprimer l'extrait Kbis"),
                Champ.Case("Imprimer le bordereau de numérisation"), Champ.Case("Imprimer le second bordereau"), Champ.Case("Imprimer la page de publicité"), Champ.Case("Différer l'impression")),
        ],
        [
            Ligne("TRANSPORTS FICTIFS", "Dépôt B2026/000104 du 04/12/2026 · exercice clos le 31/12/2025 · dossier 2018 B 00104 · 2 actes", 0, "AFaire"),
            Ligne("MENUISERIE TÉMOIN", "Dépôt B2026/000105 du 02/12/2026 · exercice clos le 30/06/2026 · dossier 2026 B 00105 · 3 actes · corrigé le 04/12/2026", 0, "Validee"),
            Ligne("CONSEIL ÉCHANTILLON", "Dépôt B2026/000106 du 01/12/2026 · exercice clos le 31/12/2025 · dossier 2015 B 00106 · 2 actes", 1, "AFaire"),
            Ligne("LIBRAIRIE DU BANC", "Dépôt B2026/000110 du 30/11/2026 · exercice clos le 31/12/2025 · dossier 2019 B 00110 · 1 acte", 0, "AFaire"),
            Ligne("CHARPENTES MODÈLES", "Dépôt B2026/000111 du 29/11/2026 · exercice clos le 31/03/2026 · dossier 2012 B 00111 · 4 actes", 1, "AFaire"),
            Ligne("OPTIQUE DE L'ESSAI", "Dépôt B2026/000112 du 28/11/2026 · exercice clos le 31/12/2025 · dossier 2023 B 00112 · 2 actes · corrigé le 30/11/2026", 1, "Validee"),
        ]),
    ];

    private static readonly string[] _groupes = ["Pas encore à l'INPI", "Des pièces sont à l'INPI"];

    // RIG v2 corrige un depot a la fois.
    private static DescripteurEcran Ecran(string code, string titre, string sujet, MarcheEcran[] sections, LigneEcran[] lignes) => new()
    {
        Code = code, Titre = titre, Sujet = sujet, Forme = FormeEcran.Fiche, Recherche = "Rechercher une entreprise, un n° de dépôt, une demande…",
        Criteres = ["N° de dépôt", "Dossier ou dénomination", "N° de la demande"], Valider = "Enregistrer", ParLot = false, Rang = 7,
        Etats = EtatsEcran.Trois("À corriger", "En cours", "Corrigé"), Groupes = _groupes, Sections = sections, Lignes = lignes,
    };

    private static ChampEcran Actes() => Champ.ListeEditable("Actes déposés", "Ordre", "Pièce", "Date de l'acte", "Description", "Nombre d'exemplaires", "Forme de la pièce", "Nature de l'acte", "Pages",
        "Commandable (oui ou non)");

    private static MarcheEcran Marche(string titre, string consigne, params ChampEcran[] champs) => Champ.AvecCodes(new MarcheEcran(titre, consigne, titre is "Actes", champs));

    private static LigneEcran Ligne(string nom, string precisions, int groupe, string etat) => new(nom, precisions, _groupes[groupe], etat, []);
}
