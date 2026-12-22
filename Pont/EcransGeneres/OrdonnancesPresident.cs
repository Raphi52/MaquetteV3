namespace RigV3Desktop.Pont.EcransGeneres;

// « NOUVELLE ORDONNANCE PRÉSIDENTIELLE » (PROC_OPE, lot 2 du plan-9ec7f16d, 22/12/2026) : la requête au président saisie une à une, ou reçue du
// Tribunal digital. Étapes de PROC_OPE.Designer.cs (:26-38) : Instance, Demandeur, Préparation de la décision obligatoires ; Défendeur et
// Intervenant facultatifs. Serveur : LecteurOrdonnancesPresident.cs, EcrivainOrdonnancePresident.cs (sources, mesures RIG_DEV, non repris).
public sealed class DomaineOrdonnancesPresident : IDomaineEcrans
{
    /// <summary>Les champs d'une partie (OPE_PARTIE), au mot près d'EtapesInstanceV2 ; le SIREN d'un dossier RCS donne la civilité et la désignation.</summary>
    private static ChampEcran[] Partie() =>
    [
        "Civilité", "Désignation", "N° de Siren", "Adresse", "Code postal", "Ville", "Avocat postulant", "Références de l'avocat",
        "Courriel", "Téléphone/SMS", Champ.Liste("Copie de la décision", "Oui", "Non"), Champ.Zone("Autres parties"),
    ];

    private const string RegleParties = " Un SIREN connu du registre relie la partie à son dossier et donne sa civilité, sa désignation et son adresse. « Autres parties » : une par ligne, « civilité ; désignation ; SIREN ; adresse ; code postal ; ville ; avocat ».";

    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_OPE", Titre = "Nouvelle ordonnance présidentielle", Sujet = "requêtes au président",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une demande, un rôle, un demandeur…",
            Criteres = ["Demandeur", "Défendeur", "Date de la demande"],
            Valider = "Enregistrer l'ordonnance",
            Etats = [.. EtatsEcran.Trois("À saisir", "En cours", "Enregistrée"), new EtatEcran("EnAttente", "En attente du tribunal", "en-attente"),
                     new EtatEcran("Rejetee", "Refusée", "rejetee")],
            Groupes = ["Saisie directe", "Tribunal digital"],
            // Par lot : une requête par ligne (les reports d'assemblée, OPRAG, arrivent en série), le code affaire et la décision en commun.
            ChampsParLigne = ["Demandeur › Civilité", "Demandeur › Désignation", "Demandeur › N° de Siren", "Demandeur › Avocat postulant"],
            Marches =
            [
                Marche("Instance", "Codes affaire d'ordonnance du président, hors procédure collective. Nature et acte vides : ceux du code affaire. Le rôle, le répertoire général et le dossier judiciaire sont attribués à l'enregistrement. « Demande Tribunal digital » (son numéro) reprend une requête reçue ; sa réponse se donne à l'étape Tribunal digital.", true,
                    Champ.Requis("Code affaire"), "Nature affaire", "Nature particulière de l'affaire", "Acte de saisine", Champ.Date("Date de l'acte").Requis(),
                    Champ.Date("Saisine tribunal").Requis(), "Note sur l'affaire", "Demande Tribunal digital"),
                Marche("Demandeur", "Obligatoire. L'avocat (son abrégé) le représente ; il devient le client proposé de la facture, sinon c'est le demandeur." + RegleParties, true, Partie()),
                Marche("Défendeur", "Seulement si l'ordonnance vise quelqu'un ; obligatoire pour certains codes affaire. Copie de la décision : oui d'office s'il a un avocat." + RegleParties, false, Partie()),
                Marche("Intervenant", "Facultatif." + RegleParties, false, Partie()),
                Marche("Décision", "Décision préparée dès la saisie. Type vide : celui du code affaire ; il doit être de ceux que le code affaire permet. Juge et greffier par leur abrégé ; date prévue vide : aujourd'hui. L'ordonnance part en file d'édition, non imprimée si le juge signe en dématérialisé.", true,
                    "Type de décision", "Juge", "Greffier", Champ.Date("Date prévue"), "Sens général", "Copies facturées aux intervenants", "Pièce numérisée"),
                Marche("Événements", "Ceux de création du code affaire (NOP et OPPIECES) sont enregistrés du jour, d'office. À ajouter : un par ligne, le code puis « = » et la date (vide : aujourd'hui). Pièce numérisée : Oui (par défaut) met le code-barre de la pièce en file d'édition.", false,
                    Champ.Zone("Événements survenus"), Champ.Liste("Pièce numérisée", "Oui", "Non")),
                Marche("Tribunal digital", "Pour une requête reçue du tribunal digital : Accepter (par défaut) ou Refuser, avec le motif. Un refus ne crée pas d'instance. La réponse est posée dans la base ; rien n'est envoyé d'ici.", false,
                    Champ.Liste("Réponse", "Accepter", "Refuser"), "Type de rejet", Champ.Zone("Motif du rejet")),
                Marche("Facturation", "OPREQ (OPREQDAS si l'ordonnance se dépose au registre), puis OPREQSUP par copie au-delà de la première ; OPREQREFUS pour une requête du tribunal digital refusée. Client vide : l'avocat du demandeur, sinon le demandeur (le défendeur pour une saisine d'office). Articles saisis : ils remplacent ceux proposés.", false,
                    Champ.Liste("Mode de facturation", "Facturer", "Tarifer", "Ne pas facturer"), "Client à facturer", "Client d'expédition", Champ.Zone("Articles"),
                    "Références client", "À l'attention de", "Mode de paiement", Champ.Montant("Montant encaissé"), "N° de titre", "Banque", "Payeur"),
            ],
            Lignes =
            [
                Ligne("Alpha Services SARL", "Rôle 2026OP00101 · OPRAG · saisine du 02/03/2026", "Saisie directe", "Validee", 0, 1, 4),
                Ligne("Gamma Conseil SARL # Delta Transports SAS", "Rôle 2026OP00102 · OPAUT · saisine du 03/03/2026 · interrompue", "Saisie directe", "EnCours", 0, 1, 2),
                Ligne("Demande D2600000103", "demande D2600000103", "Saisie directe", "AFaire"),
                Ligne("Epsilon Habitat SARL # Zêta Commerce SAS", "Rôle 2026OP00104 · OPNMA · saisine du 04/03/2026", "Tribunal digital", "Validee", 0, 1, 2, 4),
                Ligne("Requête au président du tribunal", "demande D2600000105", "Tribunal digital", "EnAttente"),
                Ligne("Lambda Pêche SARL", "demande D2600000106", "Tribunal digital", "Rejetee"),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}
