namespace RigV3.Contrats.Socle;

// LES COURRIERS ET LES ETIQUETTES D'UN DOSSIER (TRA-013 et TRA-014, lot 9 du plan-78e3a1ea « Reconstruction de RIG -- phase 3 », 20/12/2026,
// fil chef conv-892). Le serveur : Serveur/Socle/Courriers (ModuleCourriers.cs). Chaque document sort du moteur commun des documents du lot 1
// (Serveur/Socle/Editions/MoteurEditions.cs). Mode d'emploi : docs/reconstruction/transverse-courriers.md.

/// <summary>Les adresses des courriers et des etiquettes d'un greffe.</summary>
public static class RoutesCourriers
{
    /// <summary>
    /// GET <c>?entite=&amp;id=</c> : les courriers que l'agent peut ecrire a partir de ce dossier (<see cref="CourriersProposes"/>) -- pour une
    /// affaire judiciaire, les modeles ACTIFS de edi.CourrierJudiciaire de son type d'entite (le « Type de courrier » de
    /// OPE_COURRIER_RECLAMATION, filtre par SetFiltreEntite) ; pour un dossier RCS, le courrier divers COURRIER_DIV de PROC_COURRIER. Un
    /// courrier que la V3 ne sait pas produire y est, avec son motif (<see cref="ModeleCourrierLu.NonProduit"/>). 404 dossier absent.
    /// </summary>
    public const string Modeles = "/socle/greffes/{greffe}/courriers/modeles";

    /// <summary>
    /// POST, corps <see cref="DemandeCourrier"/> : ECRIRE le courrier -- la demande <see cref="ProcessusCourrier"/> close, rattachee au dossier
    /// (lot 24 : comme PROC_COURRIER de RIG v2), l'edition du modele posee sur elle (v2.DEMANDE_EDITION, son parametre d'edition) avec son
    /// destinataire, son canal (<see cref="CanalCourrier"/> ou <see cref="CanalCourriel"/> et son modele de courriel) et, pour le courrier
    /// libre, le texte saisi, puis son document produit en PDF par le moteur commun (GED_RIG). Rend un ResultatGeste : Editions[0].IdEdition
    /// ouvre le document (RoutesEcransGeneres.DocumentEdition). 422 refus (rien d'ecrit), 403 sans la fonction de RIG v2
    /// (<see cref="FonctionLibre"/> ou <see cref="FonctionType"/>).
    /// </summary>
    public const string Ecrire = "/socle/greffes/{greffe}/courriers";

    /// <summary>
    /// POST, corps <see cref="DemandeEtiquettes"/> : la PLANCHE D'ETIQUETTES en PDF (<see cref="PlancheEtiquettes"/>) -- des instances (une
    /// etiquette par partie, la vue CR_SE_Etiquette de RIG v2) ou des declarations inscrites au RCS un jour donne (une etiquette par
    /// inscription). Une lecture : rien n'est ecrit, comme l'etat Crystal que RIG v2 montre a l'ecran. 422 rien a etiqueter, 403 sans la
    /// fonction (<see cref="FonctionEtiquettesInstances"/> ou <see cref="FonctionEtiquettesDeclarations"/>).
    /// </summary>
    public const string Etiquettes = "/socle/greffes/{greffe}/etiquettes";

    /// <summary>« Edition - Courrier vide » de RIG v2 : le courrier LIBRE (185 comptes de RIG_DEV la portent, 20/12/2026).</summary>
    public const string FonctionLibre = "COURRIER";

    /// <summary>« Edition - Courriers divers » de RIG v2 : un courrier TYPE (le modele d'un courrier divers).</summary>
    public const string FonctionType = "COURRIER_D";

    /// <summary>« Editer registres et etiquettes du judiciaire » de RIG v2 : les etiquettes des instances.</summary>
    public const string FonctionEtiquettesInstances = "JREG";

    /// <summary>« Edition des etiquettes des inscriptions du RCS » de RIG v2 (RETIQ1) : les etiquettes des declarations.</summary>
    public const string FonctionEtiquettesDeclarations = "RETIQ1";

    /// <summary>Les natures d'etiquettes.</summary>
    public const string NatureInstances = "instances", NatureDeclarations = "declarations";

    /// <summary>Au plus autant d'instances par planche (RIG v2 : la selection de l'ecran des registres).</summary>
    public const int InstancesAuPlus = 200;

    /// <summary>Le code du courrier libre dans edi.CourrierJudiciaire (COUJU_CODE de RIG_DEV : « Courrier libre », parametre COURR_LIBRE).</summary>
    public const string CodeLibre = "COU_LIBRE";

    /// <summary>Le code du courrier divers d'un dossier RCS : le parametre d'edition COURRIER_DIV de PROC_COURRIER.</summary>
    public const string CodeCourrierDiversRcs = "COURRIER_DIV";

    /// <summary>Le « Courrier vide » d'un dossier RCS (processus COURRIER de RIG v2, edition ECOURRIER_1) : l'en-tete, l'adresse du dossier, ses references, la formule et le sceau ; l'agent en ecrit
    /// le corps dans Word.</summary>
    public const string CodeCourrierVide = "ECOURRIER_1_IMP";

    /// <summary>Ce que l'agent peut retirer du courrier vide, coche au depart comme dans RIG v2 (etape RCOURRIE du processus COURRIER, avec ses libelles) ; <see cref="DemandeCourrier.Sans"/> nomme les decoches.</summary>
    public static readonly ElementCourrierVide[] ElementsCourrierVide =
        [new("villeDate", "Ville, le Date"), new("greffier", "Le Greffier du Tribunal..."), new("politesse", "Veuillez agréer..."), new("sceau", "Sceau")];

    /// <summary>Les entites dont la V3 ecrit les courriers (<see cref="DemandeCourrier.Entite"/>) : les codes d'entite source de RIG v2.</summary>
    public const string EntiteInstance = "INSTANCE", EntiteProcedureCollective = "PROC_COLL", EntiteDossierRcs = "DOSSIER_RCS";

    /// <summary>Le code processus de la demande d'un courrier : PROC_COURRIER de RIG v2 la cree au code COURRIER, pour le courrier vide comme
    /// pour le courrier divers (MetierCodeProcessus, PROC_COURRIER.Designer.cs:91).</summary>
    public const string ProcessusCourrier = "COURRIER";

    /// <summary>Les canaux d'un courrier (<see cref="DemandeCourrier.Canal"/>), ceux que le tableau d'edition lot 2 de RIG v2 propose a la
    /// validation : imprime et poste, ou envoye par courriel (DMNED_ENVOI_PAR_MAIL, son adresse et son modele de courriel).</summary>
    public const string CanalCourrier = "courrier", CanalCourriel = "courriel";

    /// <summary>L'envoi recommande de PROC_COURRIER (RIG v2 du 2026.6.6, OPE_ENVOI.cs) : l'imprime de La Poste avec (LRAR) ou sans (LR) accuse, edite avec le courrier ; ou la
    /// lettre recommandee qu'Amitel poste elle-meme (mode d'envoi 64 et la file des recommandes du parametre d'edition), si le greffe l'a (<see cref="CourriersProposes.EnvoiAmitel"/>).</summary>
    public const string CanalLrar = "lrar", CanalLr = "lr", CanalLrarAmitel = "lrar-amitel";

    /// <summary>L'adresse de <see cref="Modeles"/> pour ce dossier.</summary>
    public static string ModelesPour(string greffe, string entite, string id)
        => Modeles.Replace("{greffe}", Uri.EscapeDataString(greffe)) + $"?entite={Uri.EscapeDataString(entite)}&id={Uri.EscapeDataString(id)}";

    /// <summary>L'adresse de <see cref="Ecrire"/>.</summary>
    public static string EcrirePour(string greffe) => Ecrire.Replace("{greffe}", Uri.EscapeDataString(greffe));

    /// <summary>L'adresse de <see cref="Etiquettes"/>.</summary>
    public static string EtiquettesPour(string greffe) => Etiquettes.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>Les courriers d'un dossier : son entite et son numero lisible, puis les modeles proposes.</summary>
/// <param name="Entite">L'entite source de RIG v2 : INSTANCE, PROC_COLL, PREVENTION, MESURE ou DOSSIER_RCS.</param>
/// <param name="Dossier">Le numero et le nom du dossier, tels que le courrier les reprend.</param>
/// <param name="ModelesCourriel">Les modeles de courriel du greffe que le canal <see cref="RoutesCourriers.CanalCourriel"/> propose (lot 24) :
/// ceux du tableau des editions (LecteurEditionsAttente.ModelesCourrielAsync, sans ceux reserves a Amitel pour un autre agent).</param>
public sealed record CourriersProposes(string Entite, string IdSource, string Dossier, ModeleCourrierLu[] Modeles,
                                       ModeleCourrielEdition[]? ModelesCourriel = null)
{
    /// <summary>Le reglage MODE_ENVOI_LRAR_ACTIF du greffe : Amitel poste ses lettres recommandees (<see cref="RoutesCourriers.CanalLrarAmitel"/>).</summary>
    public bool EnvoiAmitel { get; init; }
}

/// <summary>Un courrier qu'on peut ecrire a partir du dossier.</summary>
/// <param name="Code">COUJU_CODE (ou COURRIER_DIV pour un dossier RCS).</param>
/// <param name="Libelle">COUJU_LIBELLE : ce que la liste propose, et le titre du document.</param>
/// <param name="Parametre">Le parametre d'edition (COUJU_CODE_PRMED).</param>
/// <param name="AvecDestinataire">COUJU_WITH_DEST : un destinataire est exige ; sinon le courrier va au « Document interne ».</param>
/// <param name="Libre">Le courrier libre : son texte est saisi par l'agent.</param>
/// <param name="NonProduit">Null : la V3 le produit ; sinon pourquoi elle ne le produit pas (parametre ou maquette absents, maquette non Word,
/// donnees de l'entite non composees).</param>
/// <param name="Neuf">Un courrier cree dans l'application (ecran « Modèles de courriers », edi.ModeleCourrier) : sans parametre d'edition, fabrique par le moteur des
/// modeles RIG .html avec les donnees du dossier.</param>
public sealed record ModeleCourrierLu(string Code, string Libelle, string Parametre, bool AvecDestinataire, bool Libre, string? NonProduit, bool Neuf = false);

/// <summary>Le courrier a ecrire.</summary>
/// <param name="Entite">L'entite source du dossier (<see cref="CourriersProposes.Entite"/>).</param>
/// <param name="IdSource">Son identifiant dans la base du greffe (INSTN_ID_INSTN, PRCLL_ID_PRCLL, rcs.Dossier.Id...).</param>
/// <param name="Modele">Le code du modele (<see cref="ModeleCourrierLu.Code"/>).</param>
/// <param name="Destinataire">Sa designation (exigee si le modele a un destinataire).</param>
/// <param name="Adresse">Son adresse, une ligne par ligne (« \n ») : exigee avec un destinataire.</param>
/// <param name="Texte">Le corps du courrier libre (exige pour lui, ignore pour un courrier type).</param>
/// <param name="Canal"><see cref="RoutesCourriers.CanalCourrier"/> (null : celui-ci) ou <see cref="RoutesCourriers.CanalCourriel"/> -- alors
/// <paramref name="Courriel"/> (les adresses, separees par « ; ») et <paramref name="ModeleCourriel"/> (un type de v2.EMAIL_MODEL) sont exiges,
/// par les regles du tableau des editions de RIG v2.</param>
public sealed record DemandeCourrier(string Entite, string IdSource, string Modele, string? Destinataire = null, string? Adresse = null,
                                     string? Texte = null, string? Canal = null, string? Courriel = null, string? ModeleCourriel = null)
{
    /// <summary>Le courrier vide : les <see cref="RoutesCourriers.ElementsCourrierVide"/> que l'agent a decoches.</summary>
    public string[]? Sans { get; init; }

    /// <summary>Les autres courriers a editer avec lui, au meme destinataire et par le meme envoi, sur la meme demande (les cases de PROC_COURRIER) : leurs codes.</summary>
    public string[]? Avec { get; init; }
}

/// <summary>Une case du courrier vide : son code et son libelle.</summary>
public sealed record ElementCourrierVide(string Code, string Libelle);

/// <summary>Les etiquettes a editer.</summary>
/// <param name="Nature"><see cref="RoutesCourriers.NatureInstances"/> ou <see cref="RoutesCourriers.NatureDeclarations"/>.</param>
/// <param name="Instances">Les instances (INSTN_ID_INSTN) pour la nature « instances ».</param>
/// <param name="Jour">Le jour des formalites (aaaa-mm-jj) pour la nature « declarations » : la date de travail de RETIQ1.</param>
public sealed record DemandeEtiquettes(string Nature, int[]? Instances = null, string? Jour = null);

/// <summary>La planche produite : son nom de fichier, le PDF, le nombre d'etiquettes et de pages.</summary>
public sealed record PlancheEtiquettes(string Fichier, byte[] Pdf, int Etiquettes, int Pages);
