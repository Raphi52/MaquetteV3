namespace RigV3Desktop.Pont;

// ============================================================
// LE CATALOGUE DES ECRANS PORTES DEPUIS RIG v2 : le code de chaque ecran et le nom
// que montre son onglet, par famille. Il n'est pas affiche tel quel : la session de
// la page (SessionPlanTravail.Groupes) s'en sert d'aiguillage, d'inventaire et de
// source des noms ; la palette et l'ecran Demandes y lisent le nom d'un ecran.
//
// Sorti de Pont/PlanTravail.cs le 20/11/2026 (plan « Vue du dossier », lot 6) : l'ecran
// Demandes nomme son traitement par l'ecran (« Depots judiciaires », pas PROC_DEPOTJUD),
// et lire ce nom dans la session faisait dependre Pont/EcranDemandes.cs de toute la
// session -- SaisieCheck et SimuEdiCheck, qui le compilent seul, ne compilaient plus.
// Ce fichier ne depend que du menu de l'accueil (Pont/MenuAccueil.cs).
// ============================================================

/// <summary>Un ecran du catalogue : son code et le nom de son onglet.</summary>
public sealed record EcranPorte(string Code, string Libelle);

/// <summary>Une famille d'ecrans (RCS, Judiciaire...) et son statut de portage.</summary>
public sealed record FamilleEcrans(string Code, string Libelle, string Statut, EcranPorte[] Ecrans);

public static class CatalogueEcrans
{
    public static readonly FamilleEcrans[] Familles =
    [
        new("RCS", "RCS", "action",
        [
            new("OUVERTURE_DOSSIER", "Ouverture d'un dossier RCS"),
            new("PROC_DEMANDE",   "Demandes"),
            new("PROC_REQUI",     "Requisitions - commande de documents"),
            new("PROC_COMMANDES_WEB", "Commandes web"),
            new("PROC_ARRIVEE",   "Arrivee du courrier"),
            new("PROC_ACTES_NUM", "Actes numerises"),
            new("PROC_CLOT",      "Cloture"),
            new("PROC_ARCHIRAD",  "Archivage / radiation"),
            new("BODACC",         "BODACC")
        ]),
        new("JUD", "Judiciaire", "attente",
        [
            new("PROC_DEPOTJUD",   "Depots judiciaires"),
            new("PROC_ACTEUR_JUD", "Acteurs"),
            new("PROC_CJUD",       "Consultation judiciaire"),
            new("PROC_AUDIENCE",   "Audiences"),
            new("PROC_GESTAUDS",   "Gestion des audiences"),
            new("PROC_GEDJUD",     "GED judiciaire"),
            new("PROC_REDA",       "Redaction d'une decision")
        ]),
        new("GED", "Documents", "ok",
        [
            new("PROC_DOC_DEMAT",        "Documents demateralises"),
            new("PROC_CONTROLE_VIDIGED", "Controle VidiGED"),
            new("PROC_COFFRE_FORT",      "Coffre-fort"),
            new("PROC_TELETRANS",        "Teletransmissions (EDI)"),
            // Ecran NEUF de la V3 (lot 8 du plan-78e3a1ea, TRA-009 a TRA-012) : saisir une lettre recommandee, le bordereau, les retours, les NPAI.
            new("PROC_RECOMMANDES",      "Lettres recommandées"),
            // Ecran NEUF de la V3 (lot 12 du plan-78e3a1ea, SED-003 et SED-013) : suivre, rééditer, supprimer, restaurer, voir et pivoter un document produit.
            new("PROC_DOCUMENTS_PRODUITS", "Documents produits"),
            // Ecran NEUF de la V3 (lot 13 du plan-78e3a1ea, SED-004 a SED-007) : files et lots d'impression, imprimantes du greffe, impressions retenues.
            new("PROC_IMPRESSIONS",        "Impressions"),
            // Ecran NEUF de la V3 (lot 37 du plan-78e3a1ea, TRA-014) : RETIQ1 de RIG v2, les etiquettes des declarations inscrites au RCS un jour.
            new("PROC_RETIQ1",             "Étiquettes des déclarations")
        ]),
        new("FAC", "Facturation", "ok",
        [
            new("PROC_FACTURE", "Factures"),
            new("PROC_ENCAISS", "Encaissements"),
            // PROC_CREANCE a quitte ce catalogue le 24/11/2026 (conv-2142) : ce n'est pas un ecran
            // porte mais l'ecran REUNI des creances (Pont/MenuAccueil.cs), comme dans RIG v2 ou
            // FORM_CREANCE n'etait qu'un conteneur.
            new("PROC_FCLIENT", "Fiches clients")
        ]),
        new("ADM", "Administration", "attente",
        [
            new("PROC_TOUCHES",       "Ancienne touche, nouvelle touche"),
            new("PROC_PREMIERS_PAS",  "Premiers pas"),
            new("PROC_ACTUALITES", "Actualites"),
            new("PROC_FICHES_CONFLIT", "Fiches en conflit"),
            new("PROC_TACHES_LOT",    "Taches en lot"),
            new("PROC_VERROUS",       "Dossiers verrouilles"),
            new("PROC_GESTEMAIL",     "Messagerie"),
            new("PROC_MODELES_COURRIERS", "Modèles de courriers"),
            new("PROC_PARAMETRES",    "Paramètres"),
            new("PROC_VISIBILITE_RECHERCHE", "Qui voit quoi")
        ])
    ];

    /// <summary>Le nom d'un ecran tel que son onglet l'affiche, sinon tel que le menu de
    /// l'accueil le nomme (une procedure reunie garde son nom) ; vide s'il n'est ni l'un ni l'autre. La palette et l'ecran
    /// Demandes lisent cette meme regle : jamais le code a l'ecran.</summary>
    public static string Nom(string code)
        => code.Length == 0 ? ""
         : Familles.SelectMany(f => f.Ecrans).FirstOrDefault(e => e.Code == code)?.Libelle
           ?? MenuAccueil.Toutes.FirstOrDefault(x => x.Code == code)?.Libelle
           ?? "";
}
