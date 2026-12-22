namespace RigV3.Contrats.Socle;

// LES AFFAIRES DU GREFFE (plan « Reconstruction de RIG — phase 3 », lot 7 : TRA-006, TRA-007, TRA-008 ; mode d'emploi :
// docs/reconstruction/transverse-affaires.md). Le serveur le publie (Serveur/Socle/Affaires/ModuleAffaires.cs) ; l'ecran « Demandes »
// rattache une demande par son pont (Pont/EcranRechAffairesBase.cs, web/src/ecrans/affaires/RechercheAffaire.tsx), l'ecran « Dossiers
// verrouilles » libere les affaires (Pont/EcranVerrousBase.cs, web/src/ecrans/EcranVerrous.tsx), la palette Ctrl K cherche les dossiers,
// affaires et instances (web/src/composants/Palette.tsx).
//
// SOURCES V2 (D:\RigApplication\Source) :
//   - TRA-006 « Recherche Affaire » : processus RECHAFF (RIG\DLL\Processus\PROC_RECHAFF : OPE_CRITERES.SearchQuery :30-125, OPE_RESULTATS
//     .LoadData :46-67, PROC_RECHAFF.DoValider :33-66), et la fenetre de deplacement qu'il remplace (VB6\Bin Client\RIG_Client_FactGfx\
//     frmFusion.frm : criteres, plafond, Fusionner :1175-1322) ;
//   - TRA-007 « Liberation d'affaire » : processus LIBAFFAIRE (PROC_LIBAFFAIRE, OPE_LISTAFFAIRE.cs:41-86) et Expresso FrmLibereAffaire.frm ;
//   - TRA-008 : les types d'un numero (MetierProcDemande._IsNumeroDossier, Numero.GetTypesNumero) et « Envoyer vers VGED »
//     (PROC_DEMANDE\RESULTATS\OPE_RESULTATS.cs:1031-1110), qui ouvre ce que porte le numero : dossier RCS, procedure collective, instance.

/// <summary>Les adresses des affaires, dans la base V3 du greffe <c>{greffe}</c> (403 : agent non admis ou sans la fonction).</summary>
public static class RoutesSocleAffaires
{
    /// <summary>POST <see cref="CriteresAffaire"/> -> <see cref="AffairesTrouvees"/> (TRA-006). Fonction <see cref="FonctionRecherche"/>.
    /// 422 : aucun critere, ou un critere illisible.</summary>
    public const string Rechercher = "/socle/greffes/{greffe}/affaires/rechercher";

    /// <summary>POST <see cref="RattachementDemande"/> -> ResultatGeste (TRA-006) ; 422 : le refus de RIG v2, rien d'ecrit. Fonction
    /// <see cref="FonctionRecherche"/> ; une affaire liee a l'INPI exige aussi <see cref="FonctionInpi"/>.</summary>
    public const string Rattacher = "/socle/greffes/{greffe}/affaires/rattacher";

    /// <summary>POST (corps vide) -> <see cref="AffairesVerrouillees"/> : les affaires qu'un agent tient (TRA-007). Sans fonction, comme la
    /// liste des dossiers verrouilles.</summary>
    public const string Verrouillees = "/socle/greffes/{greffe}/affaires/verrouillees";

    /// <summary>POST <see cref="LiberationAffaires"/> -> ResultatGeste (TRA-007) ; 422 : rien a liberer. Fonction <see cref="FonctionLiberer"/>.</summary>
    public const string Liberer = "/socle/greffes/{greffe}/affaires/liberer";

    /// <summary>POST <see cref="TexteCherche"/> -> <see cref="DossiersTrouves"/> : ce que porte un numero ou un nom tape dans la palette
    /// (TRA-008). Sans fonction, comme la palette.</summary>
    public const string Trouver = "/socle/greffes/{greffe}/affaires/trouver";

    /// <summary>« Recherche Affaire » (PROCESSUS_ET_FONCTIONALITE de RIG_DEV : RECHAFF, DLL).</summary>
    public const string FonctionRecherche = "RECHAFF";

    /// <summary>« Libération d'affaire » (RIG_DEV : LIBAFFAIRE, DLL).</summary>
    public const string FonctionLiberer = "LIBAFFAIRE";

    /// <summary>Deplacer une demande d'une affaire liee a l'INPI (frmFusion.frm:1194, VerifierHabilitationEnSQL("EXPCOMPTA")).</summary>
    public const string FonctionInpi = "EXPCOMPTA";

    /// <summary>Le plafond de la recherche quand l'agent n'en dit pas (frmFusion.frm, m_sldInitialiser : 50), et le plus grand (200).</summary>
    public const int PlafondParDefaut = 50, PlafondMaximum = 200;

    /// <summary>L'adresse de <paramref name="route"/> pour le greffe <paramref name="greffe"/>.</summary>
    public static string Pour(string route, string greffe) => route.Replace("{greffe}", Uri.EscapeDataString(greffe));
}

/// <summary>Les criteres de « Recherche Affaire » (OPE_CRITERES de RECHAFF) ; vide ou null = pas de critere.</summary>
/// <param name="Facture">« 123 » ou « 25-45 » : sans tiret, l'annee courante est ajoutee ; le chrono est complete a six chiffres.</param>
/// <param name="Client">Le nom (contient) ou l'abrege (egal) d'un client de l'affaire.</param>
/// <param name="Du">Affaire creee ce jour ou apres.</param>
/// <param name="Au">Affaire creee ce jour ou avant.</param>
/// <param name="Plafond">Au plus autant d'affaires (1 a 200 ; null : 50).</param>
public sealed record CriteresAffaire(string? Affaire = null, string? Demande = null, string? Facture = null, string? Titre = null,
                                     string? Payeur = null, string? Client = null, DateOnly? Du = null, DateOnly? Au = null, int? Plafond = null);

/// <summary>Une affaire trouvee (les colonnes de ULT_GRIDVIEW_RECHAFF).</summary>
/// <param name="Solde">Les ventilations moins les articles TTC (Affaire.GetSolde, Facture\Affaire.cs:318-336).</param>
/// <param name="TenuePar">L'agent qui la tient (AFFRE_ID_UTLST_EN_COURS), « NOM Prenom » ; null : libre.</param>
public sealed record AffaireTrouvee(int Id, string Libelle, DateTime? Creation, decimal Solde, string[] Demandes, string[] Factures, string? TenuePar);

/// <summary>Le resultat d'une recherche : les affaires, la plus recente d'abord, et ce que l'ecran en dit (« 3 affaires trouvées »).</summary>
public sealed record AffairesTrouvees(AffaireTrouvee[] Affaires, string Message);

/// <summary>Rattacher (deplacer) la demande <paramref name="Demande"/> a l'affaire <paramref name="Affaire"/>.</summary>
public sealed record RattachementDemande(string Demande, int Affaire);

/// <summary>Une affaire qu'un agent tient (OPE_LISTAFFAIRE) ; <paramref name="Demandes"/> : les demandes de l'affaire.</summary>
/// <param name="TenuePar">« CIVILITE PRENOM NOM » comme RIG v2 l'ecrit (OPE_LISTAFFAIRE.cs:54).</param>
/// <param name="Compte">Le compte Windows de cet agent (pour « Mon login »).</param>
public sealed record AffaireVerrouillee(int Id, string Libelle, string TenuePar, string Compte, string[] Demandes, DateTime? Creation);

/// <summary>Les affaires tenues, par numero ; <paramref name="Total"/> : avant le plafond.</summary>
public sealed record AffairesVerrouillees(AffaireVerrouillee[] Affaires, int Total);

/// <summary>Liberer les affaires <paramref name="Ids"/> (leurs numeros).</summary>
public sealed record LiberationAffaires(string[] Ids);

/// <summary>Ce que l'agent a tape dans la palette.</summary>
public sealed record TexteCherche(string Texte);

/// <summary>Ce qu'un texte tape porte dans la base du greffe (TRA-008).</summary>
/// <param name="Nature"><see cref="NaturesTrouvees"/> : « procedure-collective », « instance » ou « affaire ».</param>
/// <param name="Numero">Le numero tel que la base l'ecrit (n° de PC, n° de role, n° d'affaire).</param>
/// <param name="AOuvrir">Le numero qui ouvre sa page (celui d'un dossier, d'une PC ou d'une instance) ; null : rien a ouvrir.</param>
public sealed record DossierTrouve(string Nature, string Numero, string Nom, string Detail, string? AOuvrir);

/// <summary>Les elements trouves, par nature : procedures collectives, instances, puis affaires.</summary>
public sealed record DossiersTrouves(DossierTrouve[] Elements);

/// <summary>Les natures de <see cref="DossierTrouve"/>.</summary>
public static class NaturesTrouvees
{
    public const string ProcedureCollective = "procedure-collective", Instance = "instance", Affaire = "affaire";
}
