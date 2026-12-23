using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// Les ECHANGES de la V3 avec l'exterieur (lot 3 du plan-72560f4a) : ce que l'automate EDI de la V2 (Edi\Exe\EdiAutomate) fait
/// pour chaque partenaire, refait dans la partie serveur, planifie par le planificateur de nuit (PlanificateurNocturne). Aucune
/// route : le suivi se lit dans la supervision (file des traitements, journal technique) et dans la base commune (edi.*).
/// Aujourd'hui : les avis RCS de la Banque de France (EnvoiAvisRcsBanqueDeFrance.cs). Couverture des autres echanges :
/// docs\reconstruction\couverture-v2\traitements.md.
/// </summary>
public sealed class ModuleEchanges : IModuleServeur
{
    public void Inscrire(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<EnvoiAvisRcsBanqueDeFrance>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<EnvoiAvisRcsBanqueDeFrance>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<EnvoiAvisRcsBanqueDeFrance>());
        // Les depots dematerialises recus : comptes annuels de l'INPI et controle des pieces (lot 8 du plan-e9308773, DematReception.cs).
        services.AddSingleton<DematReception>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<DematReception>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<DematReception>());
        services.AddSingleton<RetoursLrarLaPoste>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<RetoursLrarLaPoste>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<RetoursLrarLaPoste>());
        services.AddSingleton<EnvoiLrar>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<EnvoiLrar>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<EnvoiLrar>());
        // Les annonces BODACC vers la DILA (lot 6 du plan-e9308773, BodaccAnnonces.cs).
        services.AddSingleton<EnvoiAnnoncesBodacc>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<EnvoiAnnoncesBodacc>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<EnvoiAnnoncesBodacc>());
        // La transmission des depots a l'INPI (lot 7 du plan-e9308773, InpiImr.cs).
        services.AddSingleton<EnvoiDepotsInpi>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<EnvoiDepotsInpi>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<EnvoiDepotsInpi>());
        // Les commandes de documents d'Infogreffe, recues et servies sans RIG v2 (lot 20 du plan-9ec7f16d, InfogreffeCommandes.cs).
        services.AddSingleton<ReceptionCommandesInfogreffe>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<ReceptionCommandesInfogreffe>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<ReceptionCommandesInfogreffe>());
        // La recuperation des depots sur l'API de l'INPI et leur accuse (lot 15 du plan-9ec7f16d, InpiConnecteur.cs) : eteinte par defaut.
        services.AddSingleton<RecuperationInpi>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<RecuperationInpi>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<RecuperationInpi>());
        // Nos notifications aux autres greffes et nos reponses, preparees sans envoi (lot 15 du plan-9ec7f16d, NotificationsEmises.cs) : eteint par defaut.
        services.AddSingleton<NotificationsEmises>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<NotificationsEmises>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<NotificationsEmises>());
        // Les retours de l'INPI a nos depots transmis (lot 15 du plan-9ec7f16d, InpiRetours.cs) : eteint par defaut.
        services.AddSingleton<InpiRetours>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<InpiRetours>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<InpiRetours>());
    }

    public void Brancher(IEndpointRouteBuilder routes) { }
}
