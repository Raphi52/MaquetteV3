namespace RigV3Desktop.Pont.EcransGeneres;

// LA CORRECTION D'UNE FORMALITE DU REGISTRE (lot 2 du plan-30d57fd7, 23/12/2026, conv-3122) : PROC_XACTION, « Corriger toute information sur une formalité du registre du
// commerce », un processus VB6 (MODELE_PROCESSUS 1499 de RIG_DEV), sans fiche proc_xaction.md. Les champs, dans l'ordre de ses etapes, au mot pres de
// Serveur/Socle/EcransGeneres/FormaliteCorrigeeV2.cs ; ce que la correction ecrit et ce qui n'est pas repris : EcrivainCorrectionFormalite.cs.
public sealed class DomaineCorrectionFormalite : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_XACTION", Titre = "Correction d'une formalité", Sujet = "formalités du registre",
            Forme = FormeEcran.Fiche,
            Recherche = "Rechercher une entreprise, une demande, un n° de formalité…",
            Criteres = ["N° de la demande", "Dossier ou dénomination", "N° de formalité ou de dépôt"],
            Valider = "Enregistrer",
            // RIG v2 corrige une formalite a la fois (E_ENT_ACTR).
            ParLot = false,
            Rang = 7,
            Etats = EtatsEcran.Trois("À corriger", "En cours", "Corrigée"),
            Groupes = _groupes,
            Sections =
            [
                Marche("Demande", "La demande de la formalité. Son état et son traitement se corrigent par « Corriger la demande ».",
                    "N° de la demande", "Nom de la demande", "N° de dossier", "Libellé complet", "Libellé écran", "N° de liaison de la demande"),
                Marche("Action au registre", "La date et le numéro d'arrivée de la formalité.", Champ.Requis("Date d'arrivée"), "N° d'arrivée", "Traitement"),
                Marche("Évènements", "Les évènements de la formalité : corrigez une ligne, retirez-la, ajoutez-en une.",
                    Champ.ListeEditable("Évènements de la formalité", "Ordre", "Évènement", "Date d'effet", "Objet du dépôt (oui ou non)", "Texte")),
                Marche("Inscription au registre", "L'inscription de la formalité et son envoi à l'INPI.",
                    "N° de formalité", Champ.Requis("Type d'inscription"), "Date de la formalité", Champ.Case("Ne pas envoyer à l'INPI")),
                Marche("Passage CFE", "Par où la formalité est arrivée.",
                    Champ.Requis("Centre de formalités"), "Type de liasse", "N° de liaison", Champ.Date("Date du CFE"), Champ.Case("Passage direct"), Champ.Case("Chambre de commerce"),
                    Champ.Case("Chambre des métiers"), Champ.Case("Chambre d'agriculture")),
                Marche("Mentions", "Les mentions au registre que porte la formalité.",
                    Champ.ListeEditable("Mentions de la formalité", "Ordre", "Mention", "Date de la mention", "Diffusée dans l'historique (oui ou non)", "Texte")),
                Marche("Annonce BODACC", "Tant qu'elle n'est pas envoyée, l'annonce se corrige, se suspend ou se renvoie. Publiée, elle ne change plus : publiez un rectificatif ou une annulation. L'ancienne annonce est gardée.",
                    "Type d'annonce", "État de l'annonce", Champ.Requis("Nature de l'annonce"), "Tarif", Champ.Montant("Coût"), Champ.Case("Avis préalable"), Champ.Case("Avis préalable sur un non-inscrit"),
                    Champ.Case("Contrôle qualité vérifié"), "N° de parution", Champ.Texte("Motif du rejet"),
                    Champ.Liste("Envoi de l'annonce", "Suspendre l'envoi", "Renvoyer l'annonce"), Champ.Liste("Publier ensuite", "Un rectificatif", "Une annulation")),
                Marche("Texte de l'annonce", "Ce que le BODACC publie. Pour un rectificatif, corrigez ici : le texte corrigé va dans la nouvelle annonce.",
                    "Statut au registre", "Dénomination", Champ.Montant("Capital"), "Monnaie", Champ.Case("Capital variable"), "Patronyme", "Prénoms", "Nom d'usage", "Pseudonyme", "Nom commercial", "Sigle",
                    "Forme juridique", Champ.Zone("Activité déclarée"), "Qualité de l'établissement", "Date de début d'activité", "Date d'effet", Champ.Case("Radiation"), "Date de cessation d'activité",
                    "Date de clôture", "Origine du fonds", "Date de publication au journal", "Journal de publication", Champ.Zone("Oppositions"), Champ.Zone("Déclaration de créances"),
                    Champ.Zone("Descriptif des modifications"), "Catégorie", "Greffe", "Siège — voie", "Siège — code postal", "Siège — commune",
                    "Établissement — voie", "Établissement — code postal", "Établissement — commune",
                    Champ.ListeEditable("Personnes citées", "Type", "Texte", "SIREN", "N° de gestion", "Greffe", "Statut", "Non-inscrit (oui ou non)", "Société (oui ou non)", "Dénomination", "Patronyme", "Prénoms", "Nom d'usage")),
                Marche("Dépôt", "Le dépôt de la formalité. « Non transmis à l'INPI » vaut pour tous ses actes.",
                    "N° de dépôt", "Date du dépôt", "Catégorie de dépôt", Champ.Case("Dépôt gratuit à l'INPI"), Champ.Case("Non transmis à l'INPI")),
                Marche("Suppression", "Supprime la formalité entière, ou son seul dépôt, sans autre correction. Refusé si l'annonce est partie, si une pièce est à l'INPI ou si la formalité vient du guichet unique. Le numéro libéré ressert à la prochaine formalité.",
                    Champ.Case("Supprimer la formalité"), Champ.Case("Libérer le numéro de formalité") with { VisibleSi = "Supprimer la formalité" },
                    Champ.Case("Supprimer le dépôt"), Champ.Case("Libérer le numéro de dépôt")),
                Marche("Éditions", "Un extrait Kbis part dans la file des éditions à chaque correction, sauf si vous cochez cette case.", Champ.Case("Sans extrait Kbis")),
            ],
            // Des formalites aux noms et numeros inventes.
            Lignes =
            [
                Ligne("BOULANGERIE DE L'EXEMPLE", "Demande D2026000101 (MB1) · dossier 2020 B 00101 · formalité F26/000101 · validée le 04/12/2026 · annonce : à envoyer", 0, "AFaire"),
                Ligne("GARAGE DU MODÈLE", "Demande D2026000102 (B1_C) · dossier 2026 B 00102 · formalité F26/000102 · validée le 04/12/2026 · annonce : suspendue", 0, "AFaire"),
                Ligne("SCI DES ESSAIS", "Demande D2026000103 (D1) · dossier 2026 D 00103 · formalité F26/000103 · validée le 03/12/2026 · annonce : à envoyer · corrigée le 04/12/2026", 0, "Validee"),
                Ligne("TRANSPORTS FICTIFS", "Demande D2026000104 (MB1) · dossier 2018 B 00104 · formalité F26/000104 · validée le 27/11/2026 · annonce : publiée", 1, "AFaire"),
                Ligne("MENUISERIE TÉMOIN", "Demande D2026000105 (B1_C) · dossier 2026 B 00105 · formalité F26/000105 · validée le 25/11/2026 · annonce : publiée · corrigée le 02/12/2026", 1, "Validee"),
                Ligne("CONSEIL ÉCHANTILLON", "Demande D2026000106 (DAS) · dossier 2015 B 00106 · dépôt A2026/000106 · validée le 02/12/2026", 2, "AFaire"),
                Ligne("NÉGOCE D'ESSAI", "Demande D2026000107 (DAS) · dossier 2012 B 00107 · dépôt A2026/000107 · validée le 01/12/2026", 2, "AFaire"),
            ],
        },
    ];

    private static readonly string[] _groupes = ["Annonce pas encore envoyée", "Annonce envoyée", "Sans annonce"];

    private static MarcheEcran Marche(string titre, string consigne, params ChampEcran[] champs) => new(titre, consigne, titre is "Action au registre", champs);

    private static LigneEcran Ligne(string nom, string precisions, int groupe, string etat) => new(nom, precisions, _groupes[groupe], etat, []);
}
