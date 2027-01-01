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
        // Les dossiers transmis a Infogreffe et ses retours (lot 16 du plan-9ec7f16d, InfogreffeTransmissions.cs).
        services.AddSingleton<EchangesInfogreffe>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<EchangesInfogreffe>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<EchangesInfogreffe>());
        // Les commandes passees sur le site web du greffe (lot 16 du plan-9ec7f16d, SiteWebCommandes.cs).
        services.AddSingleton<ReceptionSiteWeb>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<ReceptionSiteWeb>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<ReceptionSiteWeb>());
        // Les avocats, RPVA / RPJC (lot 17 du plan-9ec7f16d, AvocatsRpva.cs).
        services.AddSingleton<EchangeAvocats>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<EchangeAvocats>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<EchangeAvocats>());
        // Les saisines du Tribunal digital (lot 17 du plan-9ec7f16d, TribunalDigital.cs).
        services.AddSingleton<EchangeTribunalDigital>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<EchangeTribunalDigital>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<EchangeTribunalDigital>());
        // Les annonces legales des procedures (lot 17 du plan-9ec7f16d, AnnoncesLegales.cs).
        services.AddSingleton<EchangeAnnoncesLegales>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<EchangeAnnoncesLegales>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<EchangeAnnoncesLegales>());
        // Les interdits de gerer et le casier judiciaire (lot 17 du plan-9ec7f16d, InterditsDeGerer.cs, CasierJudiciaireNational.cs).
        services.AddSingleton<IConnecteurFnig, Fnig.ConnecteurFnig>();
        services.AddSingleton<EchangeFnig>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<EchangeFnig>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<EchangeFnig>());
        services.AddSingleton<EchangeInterdictionsEchues>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<EchangeInterdictionsEchues>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<EchangeInterdictionsEchues>());
        services.AddSingleton<EchangeCasierJudiciaire>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<EchangeCasierJudiciaire>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<EchangeCasierJudiciaire>());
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
        // Lot 14 du plan-9ec7f16d : la Banque de France judiciaire et ses correctifs, les retours BODACC, les mentions d'office, le transport.
        Planifier<EnvoiAvisJudiciairesBanqueDeFrance>(services);
        Planifier<CorrectionsAvisBanqueDeFrance>(services);
        Planifier<ReceptionRetoursBodacc>(services);
        Planifier<MentionsOfficeAutomatiques>(services);
        Planifier<EnvoiParTransport>(services);
        // Lot 15 du plan-9ec7f16d : validations, refus et réclamations à l'INPI, éteints par défaut (InpiReponses.cs).
        Planifier<InpiReponses>(services);
        // Lot 15 : les liasses REGENT du greffe, un fichier par organisme le soir, éteintes par défaut (LiassesRegentEnvoi.cs).
        Planifier<LiassesRegentEnvoi>(services);
        // Lot 15 : mentions, radiations et levées d'office envoyées à l'INPI, éteintes par défaut (InpiOffice.cs).
        Planifier<InpiOffice>(services);
        // Lot 15 : le portail des divergences, lu et répondu, éteint par défaut (DivergencesPortail.cs).
        Planifier<DivergencesPortail>(services);
        // Lot 19 du plan-30d57fd7 : les hypothèques maritimes au portail des sûretés mobilières, éteintes par défaut (HypothequesMaritimes.cs).
        Planifier<HypothequesMaritimes>(services);
        // Lot 19 du plan-30d57fd7 : les notifications des registres européens (BRIS), éteintes par défaut (RegistresEuropeens.cs).
        services.AddSingleton<EchangeRegistresEuropeens>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<EchangeRegistresEuropeens>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<EchangeRegistresEuropeens>());
        // Lot 20 du plan-30d57fd7 : les dépôts au coffre-fort électronique, éteints par défaut (CoffreFortDepots.cs, CoffreFortRetours.cs).
        services.AddSingleton<EchangeCoffreFort>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<EchangeCoffreFort>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<EchangeCoffreFort>());
        // Lot 15 : les inscriptions et le PDF de leur liasse pour l'INPI, éteintes par défaut (InpiInscriptions.cs).
        Planifier<EnvoiInscriptionsInpi>(services);
        // Lot 6 du plan-30d57fd7 : inscriptions en masse et surveillances reçues par fichier, réponse préparée, éteintes par défaut (InscriptionsRecues.cs).
        Planifier<EchangeInscriptions>(services);
        // Lot 17 du plan-30d57fd7 : la réponse aux organismes de surveillance, éteinte par défaut (ReponseSurveillances.cs).
        Planifier<EchangeReponseSurveillances>(services);
        // Lot 28 du plan-30d57fd7 : les nantissements et les surveillances envoyés chaque soir à Experian, et ses rejets, éteints par défaut (EnvoiExperian.cs, RejetsExperian.cs).
        Planifier<EchangeEnvoiExperian>(services);
        Planifier<EchangeRejetsExperian>(services);
        // Lot 17 du plan-30d57fd7 : l'observatoire statistique du Conseil national des greffes, éteint par défaut (ObservatoireActivite.cs).
        Planifier<EchangeObservatoire>(services);
        // Lot 6 du plan-30d57fd7 : les dépôts reçus rangés dans la GED du dossier, éteint par défaut (ArchivageDepotsRecus.cs).
        Planifier<EchangeArchivageDepots>(services);
        // Lot 6 du plan-30d57fd7 : les chiffres clés des comptes annuels reçus d'Infogreffe, éteints par défaut (ChiffresClesRecus.cs).
        Planifier<EchangeChiffresCles>(services);
        // Lot 6 du plan-30d57fd7 : le registre national des gels des avoirs, téléchargé la nuit, éteint par défaut (GelAvoirsRecu.cs).
        Planifier<EchangeGelAvoirs>(services);
        // Lot 31 : la demande de contrôle d'une pièce au lecteur automatique d'Amitel, éteinte par défaut (DemandesControlePieces.cs).
        Planifier<DemandesControlePieces>(services);
        // Lot 31 : la lecture du coffre-fort où les mandataires déposent, éteinte par défaut (CoffreMandataires.cs).
        Planifier<CoffreMandataires>(services);
        // Lot 30 du plan-9ec7f16d : les liasses rejetees par l'INSEE et sa liste annuelle des micro-entrepreneurs, eteints par defaut (InseeRejetsLiasses.cs, InseeListeAnnuelle.cs).
        Planifier<EchangeInsee>(services);
        Planifier<EchangeSiteWeb>(services);
        // Transport eteint : personne ne lit d'accuse, une annonce deposee attend sans etre confirmee (EnvoiAnnoncesBodacc).
        if (ReglagesTransport.Depuis(configuration).Actif) services.AddSingleton<ILecteurResultatsCft, LecteurAccusesTransport>();
    }

    private static void Planifier<T>(IServiceCollection services) where T : EchangePlanifie
    {
        services.AddSingleton<T>();
        services.AddSingleton<ITraitementDeFond>(sp => sp.GetRequiredService<T>());
        services.AddSingleton<ITachePlanifiee>(sp => sp.GetRequiredService<T>());
    }

    // La consultation des interdits de gerer par « Vérifier » (Fnig\ConsultationFnig.cs) : eteinte tant que son reglage est vide.
    public void Brancher(IEndpointRouteBuilder routes) => Fnig.ConsultationFnig.Service = new(routes.ServiceProvider.GetRequiredService<IConfiguration>());
}
