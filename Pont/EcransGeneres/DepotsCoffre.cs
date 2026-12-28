namespace RigV3Desktop.Pont.EcransGeneres;

// LES DOCUMENTS DU COFFRE-FORT DES MANDATAIRES (lot 7 du plan-9ec7f16d, 23/12/2026) : PROC_DCOFFRE de RIG v2, 1 264 documents acceptés et 95 refusés par le greffe depuis 2025.
// Ce que l'écran écrit : Serveur/Socle/EcransGeneres/EcrivainDepotsCoffre.cs ; ses lignes : LecteurDepotsCoffre.cs. Un document accepté est un dépôt : ses étapes sont celles de « Dépôts
// d'événement PC » (PROC_DEP), les mêmes que RIG v2 reprend. Les lignes ci-dessous sont une démonstration ANONYME.
public sealed class DomaineDepotsCoffre : IDomaineEcrans
{
    public IEnumerable<DescripteurEcran> Ecrans() =>
    [
        new DescripteurEcran
        {
            Code = "PROC_DCOFFRE", Titre = "Dépôts reçus au coffre-fort", Sujet = "documents reçus",
            Forme = FormeEcran.Saisie, DocumentAConsulter = true,
            Recherche = "Rechercher un document, une procédure, un mandataire…",
            Criteres = ["Procédure", "Mandataire déposant", "Date de réception"],
            Valider = "Enregistrer le dépôt",
            Rang = 1,
            Etats = [.. EtatsEcran.Trois("À traiter", "En cours", "Accepté"), new EtatEcran("Rejetee", "Refusé", "rejetee")],
            Groupes = ["À traiter", "Traités"],
            Marches =
            [
                new MarcheEcran("Document reçu", "Le numéro de la demande suffit : la procédure, l'événement et les dates se remplissent à partir du document. Consultez-le avant de l'accepter ou de le refuser.", true,
                    [Champ.Requis("N° de la demande"), Champ.Case("Document consulté"), Champ.Date("Date du dépôt"), "Nature du document"]),
                // Les étapes du dépôt sur une procédure ou une prévention, les mêmes champs (EcrivainDepotsEvenementPc.DeposerAsync).
                .. new DomaineOuvrir().Ecrans().Single(e => e.Code == "PROC_DEP").Marches,
                new MarcheEcran("Réclamation ou refus", "Décision vide : le document est accepté. Refusé, rien n'est déposé : la demande est classée avec son motif. Aucun courriel ne part au mandataire, prévenez-le.", false,
                    [Champ.Liste("Décision", "Refuser le document"), Champ.Zone("Motif du refus")]),
            ],
            ChampsParLigne = ["Document reçu › N° de la demande", "Document reçu › Document consulté", "Procédure › Numéro de procédure", "Événement survenu › Code de l'événement", "Événement survenu › Date",
                              "Événement survenu › Déposant de la pièce numérisée"],
            Lignes =
            [
                new LigneEcran("2026RJ101 réception dépôt coffre : rapport_audience.pdf, ALPES MENUISERIE", "Demande D2606100641 · procédure 2026RJ0101 · Rapport du mandataire judiciaire · reçu le 02/03/2026", "À traiter", "AFaire", []),
                new LigneEcran("2025RJ288 réception dépôt coffre : liste_des_creanciers.pdf, ISÈRE CONSEIL", "Demande D2606100642 · procédure 2025RJ0288 · Liste des créanciers · reçu le 02/03/2026", "À traiter", "AFaire", []),
                new LigneEcran("2026RJ044 réception dépôt coffre : projet_de_plan.pdf, CHARTREUSE BOIS", "Demande D2606100650 · procédure 2026RJ0044 · Projet de plan · reçu le 02/03/2026", "À traiter", "AFaire", []),
                new LigneEcran("2024RJ310 réception dépôt coffre : crfm.pdf, BELLEDONNE SERVICES", "Demande D2606100651 · procédure 2024RJ0310 · Compte rendu de fin de mission · reçu le 02/03/2026", "À traiter", "AFaire", []),
                new LigneEcran("VERCORS TRANSPORTS : 2025RJ201 réception dépôt coffre : pv.pdf", "Demande D2605800112 · procédure 2025RJ0201 · reçu le 27/02/2026 · accepté", "Traités", "Validee", [0, 1, 3]),
                new LigneEcran("REJET (document illisible) 2025RJ177 réception dépôt coffre : scan.pdf", "Demande D2605700098 · procédure 2025RJ0177 · reçu le 26/02/2026 · refusé", "Traités", "Rejetee", [0]),
            ],
        },
    ];
}
