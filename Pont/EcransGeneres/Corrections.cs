namespace RigV3Desktop.Pont.EcransGeneres;

// « SUPPRIMER UNE AFFAIRE, UNE PROCÉDURE… » et « CORRIGER OU RATTACHER » (PROC_XXAFF, PROC_XLIENPC ; plan-30d57fd7, lot 10, 31/12/2026) : les gestes rares, deux écrans pour tous les processus de
// RIG v2 qui font la même chose -- choisir l'objet, voir ce qui sera touché, dire pourquoi, confirmer. Le groupe est la sorte d'objet ; la fiche ne porte que ce que cet objet a.
// SOURCES : RIG\DLL\Processus\PROC_XXAFF, PROC_XLIEN ; VB6\Bin Ult\ULT_CANCIAN_JUD (ULT_KNOTSUPPC, ULT_KNOTSUPPRV, ULT_KNOTSUPMES) ; docs/reconstruction/couverture-v2/gestes-rares-lot10.md.
// Serveur : LecteurSuppressions.cs, SuppressionEnCascade.cs, EcrivainSuppressions.cs ; LecteurCorrections.cs, EcrivainCorrections.cs.
//
// Les lignes sont une démonstration ANONYME (noms fictifs).
public sealed class DomaineCorrections : IDomaineEcrans
{
    private static MarcheEcran Marche(string titre, string consigne, params ChampEcran[] champs) => new(titre, consigne, false, champs);

    private static LigneEcran Ligne(string groupe, string nom, string precisions, string etat = "AFaire") => new(nom, precisions, groupe, etat, []);

    private static EtatEcran[] Etats(string aFaire, string fait) => [.. EtatsEcran.Trois(aFaire, "En cours", fait), new EtatEcran("EnAttente", "Verrouillée", "en-attente")];

    private static MarcheEcran Enregistre => Marche("Ce que le greffe a enregistré", "L'objet choisi, tel qu'il est aujourd'hui.", Champ.Tableau("Caractéristiques"), Champ.Tableau("Parties"));

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_XXAFF", Titre = "Supprimer une affaire, une procédure…", Sujet = "objets à supprimer", Forme = FormeEcran.Operation, FicheAuxConsequences = true,
            Recherche = "Rechercher un numéro, un nom…", Criteres = ["Numéro", "Nom"], Colonnes = ["Objet", "Nature"], Valider = "Supprimer", Rang = 4,
            Etats = Etats("À supprimer", "Supprimée"), Groupes = ["Affaires", "Procédures collectives", "Préventions", "Mesures", "Relances"],
            Sections =
            [
                Marche("Suppression", "Pour ce qui a été saisi par erreur. Ce qui est facturé, encaissé, numérisé ou inscrit au répertoire ne se supprime pas. Tout ce qui disparaît est gardé au journal, avec votre motif.",
                    Champ.Requis("Motif"), Champ.Case("Libérer le numéro"), Champ.Tableau("Ce qui l'empêche"), Champ.Tableau("Ce qui disparaît"), Champ.Tableau("Numéros à libérer"), Champ.Tableau("Ce qui reste")),
                Enregistre,
            ],
            Lignes =
            [
                Ligne("Affaires", "Alpha Services SARL c/ Bêta Industrie", "Affaire 2026J00123 · Fond · du 12/01/2026"),
                Ligne("Affaires", "Gamma Conseil c/ Delta Négoce", "Affaire 2026R00017 · Référé · du 03/02/2026 · tenue par la demande D2600100017", "EnAttente"),
                Ligne("Procédures collectives", "Epsilon Transports", "Procédure 2026RJ0012 · du 21/01/2026"),
                Ligne("Préventions", "Zêta Bois SARL", "Prévention 2026PR0008 · du 05/02/2026"),
                Ligne("Mesures", "Alpha Services SARL c/ Bêta Industrie", "Mesure 2026E00003 · Expertise, affaire 2026J00123 · du 20/02/2026"),
                Ligne("Relances", "Delta Négoce", "Relance 1 de dépôt des comptes · du 11/03/2026"),
            ],
        },
        new DescripteurEcran
        {
            Code = "PROC_XLIENPC", Titre = "Corriger ou rattacher", Sujet = "objets à corriger", Forme = FormeEcran.Operation, FicheAuxConsequences = true,
            Recherche = "Rechercher un numéro, un nom… ou taper en entier le numéro à libérer", Criteres = ["Numéro", "Nom"], Colonnes = ["Objet", "Rattachement"], Valider = "Corriger", Rang = 4,
            Etats = Etats("À corriger", "Corrigée"), Groupes = ["Affaires", "Dépôts", "Paraphes", "Numéros"],
            Sections =
            [
                Marche("Correction", "Changez ce qui est faux, dites pourquoi, puis confirmez. L'ancienne valeur et votre motif restent au journal. Une affaire : videz « Procédure ou prévention » pour retirer son lien. Un numéro libéré est redonné à la prochaine saisie de sa série.",
                    Champ.Requis("Motif"), "Procédure ou prévention", Champ.Tableau("Au nom de ses parties"), "Dossier du dépôt", "Exercice du dépôt", Champ.Tableau("Exercices du dossier"),
                    "Livre", Champ.Nombre("Nombre de pages"), Champ.Nombre("Premier numéro"), Champ.Nombre("Dernier numéro"), Champ.Date("Date du paraphe"), "Auteur du paraphe", "Désignation",
                    Champ.Case("Supprimer ce paraphe"), Champ.Case("Libérer le numéro") with { VisibleSi = "Supprimer ce paraphe" }, Champ.Tableau("Ce qui l'empêche")),
                Enregistre,
            ],
            Lignes =
            [
                Ligne("Affaires", "Alpha Services SARL c/ Bêta Industrie", "Affaire 2026J00123 · sans procédure ni prévention · du 12/01/2026"),
                Ligne("Affaires", "Epsilon Transports", "Affaire 2026J00140 · liée à la procédure 2026RJ0012 · du 21/01/2026"),
                Ligne("Dépôts", "Gamma Conseil SARL", "Dépôt B2026/000123 · dossier 2019B00045 · exercice clos le 31/12/2024 · du 09/02/2026"),
                Ligne("Dépôts", "Delta Négoce", "Dépôt A2026/000321 · dossier 2015B00102 · du 11/02/2026"),
                Ligne("Paraphes", "Zêta Bois SARL", "Paraphe 2600018 · registre des assemblées générales · du 14/01/2026"),
                Ligne("Numéros", "F26/000123", "Formalité · à libérer"),
            ],
        },
    ];
}
