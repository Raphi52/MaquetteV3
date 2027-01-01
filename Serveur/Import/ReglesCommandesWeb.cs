namespace RigV3.Serveur.Import;

/// <summary>
/// LES COMMANDES WEB (lot 24 du plan-ed72ac5b, 01/01/2027). Base/migrations/EDI-025_commandes-web.sql ; explique : docs/reconstruction/modele-v3/echanges.md § 2.
/// Mesure sur RIG_DEV entier le 01/01/2027 (lecture seule) : 3 511 commandes, chacune avec sa demande, son adresse et son agent encore la.
/// </summary>
public sealed class ReglesCommandesWeb : IReglesImport
{
    public string Domaine => Recommandes.Schema;

    public IEnumerable<TableImport> Tables => [CommandesDuWeb.Commande.Regle()];
}

/// <summary>La carte des commandes web : l'import, et la reecriture du SQL.</summary>
public static class CommandesDuWeb
{
    public static readonly Recommandes.Table Commande = new("COMMANDE_WEB", "CommandeWeb", "CMDWB_ID_CMDWB",
    [
        ("CMDWB_ID_CMDWB", "Id"), ("CMDWB_ID_DMND", "IdDemande"), ("CMDWB_ID_FLUENT", "IdFluxEntrant"), ("CMDWB_CODE_GREFFE", "CodeGreffe"), ("CMDWB_ORIGINE", "Origine"), ("CMDWB_REFERENCE_COMMANDE", "Reference"),
        ("CMDWB_NUMERO_SUIVI", "NumeroSuivi"), ("CMDWB_DATE_COMMANDE", "CommandeeLe"), ("CMDWB_TYPE_MEDIA", "TypeMedia"), ("CMDWB_FAMILLE", "Famille"), ("CMDWB_TYPE_PRODUIT", "TypeProduit"),
        ("CMDWB_NB_EXEMPLAIRES", "NombreExemplaires"), ("CMDWB_COMMENTAIRE", "Commentaire"), ("CMDWB_SIREN", "Siren"), ("CMDWB_DENOMINATION", "Denomination"), ("CMDWB_NOM_REQUERANT", "NomRequerant"),
        ("CMDWB_ID_ADRBS", "IdAdresse"), ("CMDWB_ID_ADRBS_CORRIGEE", "IdAdresseCorrigee"), ("CMDWB_FLUX", "Flux"), ("CMDWB_ETAT", "Etat"), ("CMDWB_MOTIF", "Motif"), ("CMDWB_DATE_TRAITEMENT", "TraiteeLe"),
        ("CMDWB_DATE_REPONSE_EDI", "RepondueLe"), ("CMDWB_ID_UTLST", "IdCompte"), ("CMDWB_DATE_CREATION", "CreeLe"), ("CMDWB_DATE_MODIFICATION", "ModifieeLe"),
    ])
    {
        Liens = ["IdDemande", "IdAdresse", "IdAdresseCorrigee", "IdCompte"], Visees = new() { ["IdAdresse"] = "ADRESSE_BASE", ["IdAdresseCorrigee"] = "ADRESSE_BASE" },
        Jointure = Clients.AgentConnu("CMDWB_ID_UTLST"), Conversions = new() { ["CMDWB_ID_UTLST"] = Clients.SiConnu("agt", "l'agent, si RIG v2 l'a encore") },
        Ecartees = EcartsDeListe.Ecarter("CMDWB_", ("une redite de l'origine : vrai quand elle est SL, et jamais sinon", "SITE_LOCAL")),
        Rendues = new() { ["CMDWB_SITE_LOCAL"] = "CAST(CASE WHEN f.Origine = N'SL' THEN 1 ELSE 0 END AS bit)" },
    };
}
