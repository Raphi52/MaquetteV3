namespace RigV3Desktop.Pont.EcransGeneres;

// Depuis le 22/12/2026 (lot 3 du plan-9ec7f16d), l'écran reprend TOUT ancien dossier : REPRIPM2 (personne morale secondaire : B2, C2, D2) et REPRIPP
// (personne physique : A1, I1) sont la même validation, que le type du dossier distingue ; REPRIPP2 (A2, I2) et REPRIAC (agent commercial) aussi, depuis le lot 11 du plan-30d57fd7. Son code reste PROC_REPRIPM (menu, droits, alerte 223).
//
// LA REPRISE D'UNE PERSONNE MORALE (plan-0b5d53ce « RIG V3 : tout ce que les greffes faisaient dans leurs procs », lot 35, 07/12/2026) :
// le processus REPRIPM de RIG v2 (MODELE_PROCESSUS 1321, « Reprendre un dossier personne morale 1 », non facturé), lancé depuis une demande
// de reprise à valider (alerte 223). Ce fichier porte son descripteur : Formalites.cs est plein (huit écrans) et « Dossiers RCS » le range
// (décision du lot 32). Le geste : Serveur/Socle/EcransGeneres/EcrivainReprisePm.cs ; les lignes : LecteurReprisePm.cs.
//
// Les lignes sont une démonstration ANONYME (noms fictifs).
public sealed class DomaineReprisePm : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_REPRIPM", Titre = "Reprise d'un ancien dossier", Sujet = "reprises d'anciens dossiers",
            Forme = FormeEcran.Saisie,
            Recherche = "Rechercher une demande de reprise, un numéro de gestion…",
            Criteres = ["N° de la demande", "Numéro de gestion du dossier RCS"],
            Valider = "Valider la reprise",
            Etats = EtatsEcran.Trois("À valider", "En cours", "Reprise validée"),
            Groupes = ["Reprises de personnes morales", "Reprises de personnes physiques"],
            // Par lot : chaque ligne porte SA demande reçue ou SON dossier (une reprise par dossier : le dossier n'est jamais commun au lot).
            // Une ligne qui porte le numéro de sa demande reçue part sans ressaisir le dossier ; l'écrivain le prend de la demande.
            ChampsParLigne = ["Demande reçue › N° de la demande", "Dossier RCS › Numéro de gestion"],
            RepriseParLigne = "Demande reçue › N° de la demande",
            Marches =
            [
                Marche("Demande reçue", "La reprise part d'une demande de reprise à valider (qualifiée) : saisissez son numéro (D…). Elle porte son dossier. "
                    + "Sans demande, la reprise se fait sur le dossier saisi ci-dessous.", false,
                    "N° de la demande"),
                // Pas « obligatoire » à l'écran : une demande reçue porte son dossier, et l'étape exigée bloquait cette reprise en saisie unitaire
                // (« « Dossier RCS » est obligatoire », capture du 09/12/2026). L'écrivain exige le dossier sans demande, son champ en rouge.
                Marche("Dossier RCS", "Le dossier à reprendre, par son numéro de gestion. Son type dit la reprise de RIG v2 : personne morale principale (B1, C1, D1), "
                    + "personne morale secondaire (B2, C2, D2), personne physique (A1, I1, A2, I2) ou agent commercial (AC). Exigé sans demande "
                    + "reçue ; une demande reçue porte le sien. Sa radiation est signalée, pas refusée, comme dans l'ancien RIG.", false,
                    "Numéro de gestion"),
                Marche("Éditions", "L'extrait Kbis part avec la reprise (deux pour une personne morale principale), et la lettre d'envoi aussi, sauf si vous cochez « Sans lettre d'envoi ».",
                    false, Champ.Case("Sans lettre d'envoi")),
            ],
            Lignes =
            [
                Ligne("Omicron Transports SARL", "Demande D2633900001 · dossier 2018 B 00101 · à valider depuis le 04/12/2026", "Reprises de personnes morales", "AFaire"),
                Ligne("Pi Conseil SAS", "Demande D2633900002 · dossier 2019 B 00202 · validée le 05/12/2026", "Reprises de personnes morales", "Validee", 1),
                Ligne("MOREL Julie", "Demande D2633900007 · dossier 2012 A 00707 · à valider depuis le 04/12/2026", "Reprises de personnes physiques", "AFaire"),
                Ligne("Sigma Holding SAS", "Demande D2633900003 · dossier 2017 B 00303 · à valider depuis le 03/12/2026", "Reprises de personnes morales", "AFaire"),
                Ligne("Theta Immobilier SCI", "Demande D2633900004 · dossier 2016 B 00404 · radié le 30/06/2020 · à valider depuis le 02/12/2026", "Reprises de personnes morales", "AFaire"),
                Ligne("Kappa Conseil SARL", "Demande D2633900005 · dossier 2015 B 00505 · demande reçue, dossier en cours", "Reprises de personnes morales", "EnCours", 0),
                Ligne("Lambda Services SAS", "Demande D2633900006 · dossier 2014 B 00606 · validée le 28/11/2026", "Reprises de personnes morales", "Validee", 0, 1),
            ],
        },
    ];

    private static MarcheEcran Marche(string titre, string consigne, bool obligatoire, params ChampEcran[] champs) =>
        new(titre, consigne, obligatoire, champs);

    private static LigneEcran Ligne(string nom, string precisions, string groupe, string etat, params int[] faites) =>
        new(nom, precisions, groupe, etat, faites);
}
