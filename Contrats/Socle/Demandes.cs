namespace RigV3.Contrats.Socle;

// LE TRAITEMENT D'UNE DEMANDE (plan « Reconstruction de RIG — phase 3 », lot 2 : TRA-001, TRA-002, TRA-021 ; mode d'emploi :
// docs/reconstruction/transverse-demandes.md). Le serveur le publie (Serveur/Socle/Demandes/ModuleDemandes.cs) ; l'ecran
// « Demandes » le lit et l'ecrit par son pont (Pont/EcranDemandesBase.cs, web/src/ecrans/EcranDemandes.tsx), la saisie guidee
// interrompt par lui (web/src/plan/Etapes.tsx). La recherche des demandes reste RoutesEcransMain.Demandes (LectureDemandes.cs).
//
// SOURCES V2 (D:\RigApplication\Source, et les processus en base RIG_DEV : MODELE_PROCESSUS, ADAPTATEUR_ETAPE / _OPERATION / _ULT) :
//   - « Modifier » (OPE_RESULTATS.cs:386-391) = processus MDEMANDE « Modifier une demande », operation M_DMD ; ses regles :
//     ULT_CTRETADMD.cls (etats permis, processus en lecture seule) et ULT_CTRMDMODIF.cs (demande modifiee depuis l'ouverture) ;
//   - « Rapport » (OPE_RESULTATS.cs:399-404) = RAP_DEM « Visualiser le rapport general d'une demande », operation AFF_RAPP (LIGNE_RAPP_GENE) ;
//   - CTRLACT « Controle d'activite d'un greffe », operations PARCTRL et ACTIVITE (ULT_NBACTIVITE.cls, ULT_CTRLACT.cls) ;
//   - « Traiter » (OPE_RESULTATS.cs:380-385) = FormRigClientAccueil.Accueil.cs:216-249 (_ReprendreProcessus) ; « Interrompre » =
//     Processus.moteur.cs:1447-1494 (InterrompreGenerer, Interrompre) et Demande.cs:736-789 (Cloturer).

/// <summary>Les adresses du traitement d'une demande, dans la base V3 du greffe <c>{greffe}</c> (403 : agent non admis).</summary>
public static class RoutesSocleDemandes
{
    /// <summary>POST <see cref="DemandeVisee"/> -> <see cref="FicheDemande"/> : la fiche a corriger (TRA-001). 404 : demande absente.</summary>
    public const string Fiche = "/socle/greffes/{greffe}/demandes/fiche";

    /// <summary>POST <see cref="CorrectionDemande"/> -> <see cref="ResultatDemande"/> (422 : le refus de RIG v2, rien d'ecrit). Fonction
    /// <see cref="FonctionModifier"/>.</summary>
    public const string Corriger = "/socle/greffes/{greffe}/demandes/corriger";

    /// <summary>POST <see cref="DemandeVisee"/> -> <see cref="HistoriqueDemande"/> : le rapport general (TRA-002). Fonction
    /// <see cref="FonctionRapport"/>.</summary>
    public const string Historique = "/socle/greffes/{greffe}/demandes/historique";

    /// <summary>POST <see cref="RechercheActivite"/> -> <see cref="ActiviteAgents"/> : le controle d'activite (TRA-002). Fonction
    /// <see cref="FonctionActivite"/>.</summary>
    public const string Activite = "/socle/greffes/{greffe}/demandes/activite";

    /// <summary>POST <see cref="InterruptionDemande"/> -> <see cref="ResultatDemande"/> (422 : refus) : interrompre (TRA-021). Fonction : le
    /// processus de la demande (DMND_CODE_PROSS).</summary>
    public const string Interrompre = "/socle/greffes/{greffe}/demandes/interrompre";

    /// <summary>POST <see cref="DemandeVisee"/> -> <see cref="RepriseDemande"/> (422 : refus) : reprendre la ou on l'a laissee (TRA-021).
    /// Fonction : le processus de la demande (DMND_CODE_PROSS) ; une demande arrivee se qualifie par <see cref="FonctionModifier"/>.</summary>
    public const string Reprendre = "/socle/greffes/{greffe}/demandes/reprendre";

    /// <summary>POST <see cref="DemandeVisee"/> -> <see cref="LiassesDemande"/> : la liasse XML de la demande (etape X_EDI, « fichiers EDI »), pour « Corriger »
    /// comme pour « Modifier ». Fonction : celle de la fiche (<see cref="DemandeVisee.Correction"/>).</summary>
    public const string Liasses = "/socle/greffes/{greffe}/demandes/liasses";

    /// <summary>« Modifier une demande » (PROCESSUS_ET_FONCTIONALITE de RIG_DEV, PROCVB6).</summary>
    public const string FonctionModifier = "MDEMANDE";

    /// <summary>« Modification d'une demande » (PROCVB6), la CORRECTION : plus de champs que « Modifier », et les etats qu'elle seule rouvre
    /// (lot 4 du plan-9ec7f16d, 23/12/2026 ; Serveur/Socle/Demandes/CorrectionDemandeV2.cs).</summary>
    public const string FonctionCorriger = "XDEMANDE";

    /// <summary>« Visualiser le rapport general d'une demande » (PROCVB6).</summary>
    public const string FonctionRapport = "RAP_DEM";

    /// <summary>« Controle d'activite d'un greffe » (PROCVB6).</summary>
    public const string FonctionActivite = "CTRLACT";

    /// <summary>Au-dela de tant de lignes, RIG v2 cache le bouton « CONTROLER ACTIVITE » (ULT_NBACTIVITE.cls : NB &gt; 600) : la V3 rend
    /// le nombre et aucune ligne.</summary>
    public const int PlafondActivite = 600;

    public static string Pour(string route, string greffe) => route.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>Une demande designee par son numero (DMND_NUM_DEMANDE).</summary>
public sealed record DemandeVisee(string Numero)
{
    /// <summary>La fiche de « Corriger » (XDEMANDE) plutot que celle de « Modifier » : ses etats et ses champs propres.</summary>
    public bool Correction { get; init; }
}

/// <summary>Un etat que la demande peut prendre (ETAT_DEMANDE : valeur, libelle de l'ecran).</summary>
public sealed record EtatPossible(string Valeur, string Libelle);

/// <summary>
/// La fiche d'une demande, telle que « Modifier une demande » (M_DMD) la montre. <paramref name="EtatsPossibles"/> : les etats que
/// l'agent peut choisir, l'etat actuel compris (ULT_CTRETADMD.SQLEtatDemande, cas « M ») ; <paramref name="ProcessusModifiable"/> :
/// le traitement se change seulement si la demande est arrivee ou qualifiee (ChangementFocus : booLectureSeule) ;
/// <paramref name="Empreinte"/> : ce que la correction rend pour prouver qu'elle part de CETTE version (ULT_CTRMDMODIF) ;
/// <paramref name="SaisieGardee"/> : une saisie interrompue attend sa reprise (TRA-021).
/// </summary>
public sealed record FicheDemande(string Numero, string Nom, string Libelle, string LibelleEcran, string Dossier, string Liaison,
                                  string Processus, string ProcessusLibelle, string Etat, string EtatLibelle, bool EnCours, string EnCoursPar,
                                  string Agent, DateTime? Creation, DateTime? Validation, EtatPossible[] EtatsPossibles, bool ProcessusModifiable,
                                  bool PeutCorriger, string Empreinte, bool SaisieGardee)
{
    /// <summary>Les champs que seule « Corriger » montre (X_DMND) ; null dans la fiche de « Modifier ».</summary>
    public ChampsCorrection? Correction { get; init; }

    /// <summary>Les champs que seule « Modifier » montre (M_DMD et son etape 1DMDATT) ; null dans la fiche de « Corriger ».</summary>
    public ComplementModification? Modification { get; init; }
}

/// <summary>
/// Ce que « Modifier une demande » (MDEMANDE) montre en plus (lot 2 du plan-30d57fd7, 23/12/2026) : l'agent de la demande (soc.Compte.Id)
/// et ses choix ; la date d'arrivee au registre (ACTION_RCS.DATE_ARRIVEE), null sans action ; <paramref name="AuRegistre"/> : la demande a une action
/// ou en recevra une ; ses evenements attendus, avec les types et les motifs utilisables en saisie.
/// </summary>
public sealed record ComplementModification(int? Agent, ChoixActivite[] Agents, DateTime? ArriveeRegistre, bool AuRegistre, EvenementAttendu[] Evenements,
                                            ChoixActivite[] TypesEvenement, MotifPossible[] Motifs);

/// <summary>
/// Un evenement attendu de la demande (etape 1DMDATT : EVENEMENT_ATTENDU) : ce que le greffe attend du demandeur. <paramref name="Id"/> null : a creer.
/// <paramref name="Dossier"/> ne sert qu'aux types « CDA » et « VDA », <paramref name="Demande"/> qu'a « VDM » et « VDA » (ULT_R0EVA_1.cls).
/// </summary>
public sealed record EvenementAttendu(int? Id, string Type, bool Survenu, DateTime? Transmission, string? Dossier, string? Demande, SuiteAttendue[] Suites, MotifAttendu[] Motifs);

/// <summary>Une suite donnee a l'evenement (EVENEMENT_ATTENDU_DETAIL) : sa date et l'etat donne se lisent, la date de reception de la regularisation se saisit.</summary>
public sealed record SuiteAttendue(int Id, DateTime? Traitement, string Suite, DateTime? Reception);

/// <summary>Un motif de l'evenement (MOTIF_EVENEMENT). <paramref name="Id"/> null : a ajouter ; un texte vide prend le libelle developpe du code (ULT_3CDD.cls).</summary>
public sealed record MotifAttendu(int? Id, string Code, string? Texte);

/// <summary>Un motif utilisable en saisie (CODE_MOTIF) et le texte qu'il propose.</summary>
public sealed record MotifPossible(string Valeur, string Libelle, string Texte);

/// <summary>Un fichier de la liasse d'une demande dematerialisee, tel que recu.</summary>
public sealed record FichierLiasse(string Titre, string Contenu);

/// <summary>La liasse XML d'une demande ; <paramref name="Message"/> quand elle n'en a pas, ou ou en est la notification BRIS. <paramref name="Document"/> : le numero dans la GED de ce qu'elle a recu a la place (BRIS, lot 19 du plan-30d57fd7).</summary>
public sealed record LiassesDemande(FichierLiasse[] Fichiers, string? Message, string? Document = null);

/// <summary>
/// Les champs propres a « Corriger » (XDEMANDE, operation X_DMND) : les numeros (DMND_LES_NUMEROS), le poste (DMND_NOM_UTILISATEUR), les cases
/// « Demande saisie par arrivée », « Edition », « Demande en cours », et l'inhibition avec sa raison (DMND_INHIBEE, DMND_TEXTE_INHIBITEUR : une
/// demande interrompue, en attente ou en reclamation, reprise sans sa saisie). Dans une correction, null = inchange.
/// </summary>
public sealed record ChampsCorrection(string? LesNumeros, string? Poste, bool? ArriveeSaisie, bool? Edition, bool? EnCours, bool? Inhibee, string? RaisonInhibition);

/// <summary>
/// La correction d'une demande (TRA-001). Un champ null n'est pas touche ; une chaine vide l'efface. <paramref name="Empreinte"/> :
/// celle de la fiche lue (une demande modifiee depuis est refusee).
/// </summary>
public sealed record CorrectionDemande(string Numero, string Empreinte, string? Nom = null, string? Libelle = null, string? LibelleEcran = null,
                                       string? Dossier = null, string? Liaison = null, string? Processus = null, string? Etat = null)
{
    /// <summary>« Corriger » (XDEMANDE) et ses champs propres ; null : « Modifier » (MDEMANDE).</summary>
    public ChampsCorrection? Correction { get; init; }

    /// <summary>« Modifier » seulement : l'agent de la demande (soc.Compte.Id).</summary>
    public int? Agent { get; init; }

    /// <summary>« Modifier » seulement : la date d'arrivee au registre.</summary>
    public DateTime? ArriveeRegistre { get; init; }

    /// <summary>« Modifier » seulement : la case « Demande en cours » de M_DMD.</summary>
    public bool? EnCours { get; init; }

    /// <summary>« Modifier » seulement : TOUS les evenements attendus de la demande, tels qu'ils doivent rester. Un motif absent est retire ; un evenement absent
    /// ne l'est pas (RIG v2 ne supprime pas l'evenement).</summary>
    public EvenementAttendu[]? Evenements { get; init; }
}

/// <summary>Ce qu'un geste sur une demande a donne : <paramref name="Fait"/> faux = refuse, rien n'est ecrit ; la fiche relue apres.</summary>
public sealed record ResultatDemande(bool Fait, string Message)
{
    public FicheDemande? Fiche { get; init; }

    /// <summary>Un avertissement qui n'empeche pas le geste (« la demande est indiquee en cours par ... », ULT_CTRMDMODIF).</summary>
    public string? Avertissement { get; init; }
}

/// <summary>Une ligne du rapport general (AFF_RAPP : LIGNE_RAPP_GENE), dans l'ordre des numeros.</summary>
/// <param name="EtatSortie">L'etat de la demande en sortie de la session ; vide tant qu'elle est ouverte.</param>
/// <param name="Poste">« Serveur/Utilisateur » de RIG v2 (LRPGN_SERVEUR_APPLI) : le poste et la session.</param>
/// <param name="Agent">L'agent (UTILISATEUR, repris dans soc.Compte) : « NOM Prenom ».</param>
public sealed record LigneHistorique(int Ligne, DateTime? Le, string EtatSortie, string EtatSortieLibelle, DateTime? Debut, DateTime? Fin,
                                     string Poste, string Agent);

/// <summary>Le rapport general d'une demande (TRA-002).</summary>
public sealed record HistoriqueDemande(string Numero, string Nom, string Etat, LigneHistorique[] Lignes);

/// <summary>
/// Les criteres du controle d'activite (PARCTRL) : la periode est obligatoire (Du et Au, sur LRPGN_DATE_EFFECTIVE) ; les autres
/// filtrent. <paramref name="Agent"/> : le compte Windows d'un agent du greffe, compare par NOM et PRENOM comme RIG v2 (deux fiches
/// UTILISATEUR d'une meme personne comptent ensemble) ; <paramref name="Processus"/> : le code du traitement ; <paramref name="Etat"/> :
/// la valeur d'etat de la demande ; <paramref name="Service"/> : le service de l'agent (soc.Service.Id) ; <paramref name="Dossier"/> :
/// le numero du dossier (DMND_NUM_INDICATIF).
/// </summary>
public sealed record RechercheActivite(DateOnly? Du, DateOnly? Au, string? Agent = null, string? Processus = null, string? Etat = null,
                                       int? Service = null, string? Dossier = null);

/// <summary>Une session d'un agent sur une demande (operation ACTIVITE).</summary>
public sealed record LigneActivite(string Agent, DateTime? Debut, DateTime? Fin, string Numero, string Processus, string Etat, string EtatLibelle,
                                   string Dossier, string Poste);

/// <summary>Un choix d'une liste de l'ecran (valeur, libelle).</summary>
public sealed record ChoixActivite(string Valeur, string Libelle);

/// <summary>
/// Le controle d'activite : le nombre de sessions trouvees et leurs lignes, par agent puis heure de debut (ULT_CTRLACT.cls) ;
/// au-dela de <see cref="RoutesSocleDemandes.PlafondActivite"/>, aucune ligne et <paramref name="Message"/> le dit. Les listes de
/// l'ecran : agents, services, etats.
/// </summary>
public sealed record ActiviteAgents(int Nombre, LigneActivite[] Lignes, string? Message, ChoixActivite[] Agents, ChoixActivite[] Services,
                                    ChoixActivite[] Etats);

/// <summary>
/// Interrompre la demande <paramref name="Numero"/> (TRA-021) : l'etape ou l'agent en est (<paramref name="Etape"/>, son rang dans la
/// saisie) et sa saisie (<paramref name="Saisie"/>, un texte JSON que le serveur garde tel quel, 1 Mo au plus) -- le DMND_INTERROMPU de RIG v2.
/// </summary>
public sealed record InterruptionDemande(string Numero, int Etape, string Saisie);

/// <summary>
/// La reprise d'une demande (TRA-021). Faite : la demande est en cours au nom de l'agent, et <paramref name="Etape"/> /
/// <paramref name="Saisie"/> rendent la saisie gardee a l'interruption (null : aucune, ou demande inhibee). <paramref name="AQualifier"/> :
/// une demande arrivee se qualifie d'abord (« Modifier une demande », _ReprendreProcessus).
/// </summary>
public sealed record RepriseDemande(bool Fait, string Message)
{
    public string Dossier { get; init; } = "";
    public string Processus { get; init; } = "";
    public int? Etape { get; init; }
    public string? Saisie { get; init; }
    public DateTime? InterrompueLe { get; init; }
    public bool AQualifier { get; init; }
}
