namespace RigV3.Contrats.Socle;

// LES REGLAGES DU GREFFE ET SES DATES DE TRAVAIL (plan « Reconstruction de RIG — phase 3 », lot 5 : TRA-017, TRA-020, TRA-025 ; mode
// d'emploi : docs/reconstruction/transverse-reglages.md). Le serveur les publie (Serveur/Socle/Reglages/ModuleReglages.cs).
//
// SOURCES V2 (D:\RigApplication\Source) :
//   - TRA-017, les dates de travail : PROC_GESTDATE (RIG\DLL\Processus\PROC_GESTDATE : ETP_CATEGORIE.cs, OPE_DATE_TRAVAIL.cs) et leur
//     lecture par les traitements, DateTravail.GetDateByCodeDateTravail (Outils\DLL\RigMetier\Divers\DateTravail.cs:63-80) ;
//   - TRA-020, les reglages de traitement propres a chaque greffe : la colonne GRF_PARAM_TEST de la ligne du greffe dans
//     COMMUN_RIG.dbo.GREFFE (« ParamTest », RigGreffe.cs:507-612, liste « CLE=valeur;... » d'AmiSystem.ListeParametre), saisie par
//     l'outil d'exploitation PROC_GREFFE (OPE_EDITER_GREFFE.cs:56) ;
//   - TRA-025, la description du greffe : INFO_GREFFE, CODE_GREFFE et TYPE_GREFFE (RigGreffe.ParametresInfoGreffe, :1719-1744 ; le
//     tribunal, :1700), PARAM_EDITIONS (RigGreffe.ParamEdition, :1587-1715) et les rubriques des demandes en ligne
//     (WEB_PARAMETRAGE de type TYPE_WEB, SousOPE_INTERNET.cs:23-26, rattachees aux natures d'affaire par R_NATUREAFFA_TYPE_WEB).

/// <summary>
/// Les adresses des reglages du greffe. <c>{greffe}</c> : route DU GREFFE, l'agent est juge dans la base V3 de ce greffe (404 greffe
/// inconnu, 503 base muette, sans repli). <c>{code}</c> : route COMMUNE (les reglages de traitement vivent dans la ligne commune du
/// greffe, <c>soc.GreffeInfoV2</c>, comme la V2 dans COMMUN_RIG.dbo.GREFFE). Toutes exigent un agent admis ; une modification s'ecrit
/// au journal des gestes dans sa transaction.
/// </summary>
public static class RoutesReglages
{
    /// <summary>GET -> <see cref="DatesTravailGreffe"/> : les dates de travail ACTIVES du greffe (TRA-017).</summary>
    public const string DatesTravail = "/socle/greffes/{greffe}/dates-travail";

    /// <summary>PUT <see cref="SaisieDateTravail"/> -> <see cref="ResultatDateTravail"/> : modifier une date de travail (TRA-017). Fonction
    /// <see cref="FonctionDatesTravail"/> (403 sans elle) ; 404 code inconnu ou inactif ; 422 le refus de RIG v2, rien d'ecrit.</summary>
    public const string DateTravail = "/socle/greffes/{greffe}/dates-travail/{date}";

    /// <summary>GET -> <see cref="ReglagesTraitementGreffe"/> : les reglages de traitement de ce greffe (TRA-020).</summary>
    public const string Traitement = "/socle/greffes/{code}/traitement";

    /// <summary>PUT <see cref="SaisieReglageTraitement"/> -> <see cref="ReglagesTraitementGreffe"/> : poser ou retirer un reglage de
    /// traitement de ce greffe (TRA-020). Droit de modifier le greffe (403) ; 400 une valeur que la liste ne peut pas garder.</summary>
    public const string ReglageTraitement = "/socle/greffes/{code}/traitement/{reglage}";

    /// <summary>GET -> <see cref="DescriptionGreffe"/> : le tribunal, les reglages d'edition et les demandes en ligne du greffe (TRA-025).</summary>
    public const string Description = "/socle/greffes/{greffe}/description";

    /// <summary>La fonction de RIG v2 qui modifie les dates de travail : le processus GESTDATE (PROC_GESTDATE.cs:11-14).</summary>
    public const string FonctionDatesTravail = "GESTDATE";

    /// <summary>L'adresse d'une route pour un greffe (et une date de travail ou un reglage) donnes.</summary>
    public static string Pour(string route, string greffe, string? cle = null)
        => route.Replace("{greffe}", Uri.EscapeDataString(greffe))
                .Replace("{code}", Uri.EscapeDataString(greffe))
                .Replace("{date}", Uri.EscapeDataString(cle ?? ""))
                .Replace("{reglage}", Uri.EscapeDataString(cle ?? ""));
}

// ============================================================ TRA-017 : les dates de travail et de fraicheur

/// <summary>Une date de travail du greffe (une ligne de DATE_TRAVAIL), telle que l'ecran de RIG v2 la montre, plus ce qu'un traitement
/// en lit aujourd'hui (<paramref name="TravailEnVigueur"/>, <paramref name="FraicheurEnVigueur"/>).</summary>
/// <param name="Code">DTTRV_CODE_DATE_TRAVAIL (« WINS », « DATW »...).</param>
/// <param name="Controlee">WINS ou DATW : les seuls codes dont RIG v2 controle les dates (OPE_DATE_TRAVAIL.cs:79-80).</param>
/// <param name="Etat">« À jour », « Date à corriger » (date de travail future d'un code controle) ou « Fraîcheur à vérifier ».</param>
public sealed record DateTravailGreffe(
    string Code,
    string Libelle,
    DateTime DateTravail,
    DateTime? DateFraicheur,
    bool Automatique,
    bool FraicheurAutomatique,
    DateTime? AncienneDateTravail,
    DateTime TravailEnVigueur,
    DateTime FraicheurEnVigueur,
    bool Controlee,
    string Etat);

/// <summary>Les dates de travail actives du greffe, par code, et si l'agent peut les modifier (fonction GESTDATE).</summary>
public sealed record DatesTravailGreffe(string Greffe, DateTravailGreffe[] Dates, bool PeutModifier);

/// <summary>
/// La saisie d'une date de travail : chaque valeur absente (null) reste telle qu'elle est. Les dates s'ecrivent « 2026-12-18 » ou
/// « 18/12/2026 ». Le code et le libelle ne se modifient pas (titre du bloc de RIG v2) ; l'ancienne date non plus (RIG v2 l'ecrit).
/// </summary>
/// <param name="DateFraicheur">« » (vide) efface la date de fraicheur, comme RIG v2 la laisse vide.</param>
/// <param name="Ecran">L'ecran d'ou part le geste, pour le journal des gestes ; null sans ecran.</param>
public sealed record SaisieDateTravail(
    string? DateTravail = null,
    string? DateFraicheur = null,
    bool? Automatique = null,
    bool? FraicheurAutomatique = null,
    string? Ecran = null);

/// <summary>Le compte rendu d'une modification : fait ou refuse, le message de RIG v2 (le nom de sa demande, « Mise à jour ... »),
/// l'avertissement non bloquant (fraicheur future) et la date relue apres le geste.</summary>
public sealed record ResultatDateTravail(bool Fait, string Message, string? Avertissement, DateTravailGreffe? Date);

// ============================================================ TRA-020 : les reglages de traitement propres a chaque greffe

/// <summary>Un reglage de traitement du greffe (une cle de GRF_PARAM_TEST) : sa valeur ecrite, et ce que la regle de RIG v2 en tire.</summary>
/// <param name="Cle">La cle, ecrite comme dans la liste du greffe (ou comme RIG v2 la lit si elle est absente).</param>
/// <param name="Valeur">Le texte ecrit ; « » si la cle est absente (ListeParametre.GetParametre).</param>
/// <param name="Present">La cle est-elle dans la liste du greffe ?</param>
/// <param name="Actif">Ce que la fonction de RIG v2 en conclut (sa regle, <paramref name="Regle"/>) ; null pour une cle qu'aucune fonction ne lit.</param>
/// <param name="Regle">La regle de lecture, en clair (« actif si 1 », « actif sauf si 0 »...) ; null pour une cle inconnue.</param>
/// <param name="SourceV2">La ligne du code de RIG v2 qui la lit (fichier:ligne) ; null pour une cle inconnue.</param>
public sealed record ReglageTraitement(string Cle, string Libelle, string Valeur, bool Present, bool? Actif, string? Regle, string? SourceV2);

/// <summary>Les reglages de traitement d'un greffe : chaque reglage connu de RIG v2 (present ou non), puis chaque cle de la liste
/// qu'aucune fonction ne lit ; <paramref name="Liste"/>, le texte tel qu'il est garde.</summary>
public sealed record ReglagesTraitementGreffe(string Greffe, string Liste, ReglageTraitement[] Reglages, bool PeutModifier);

/// <summary>Nouvelle valeur d'un reglage de traitement ; null le retire de la liste (ListeParametre.DelParametre).</summary>
/// <param name="Ecran">L'ecran d'ou part le geste, pour le journal des gestes ; null sans ecran.</param>
public sealed record SaisieReglageTraitement(string? Valeur, string? Ecran = null);

// ============================================================ TRA-025 : decrire le greffe

/// <summary>Une valeur decrivant le greffe : sa table et sa colonne dans la base V3 du greffe (ref.* au modele cible REF-002, ou la copie v2.*
/// d'une table restee en v2), son texte (« » si vide).</summary>
public sealed record ValeurGreffe(string Table, string Colonne, string Libelle, string Valeur);

/// <summary>Le tribunal du greffe et son identite : ref.InformationGreffe (INFO_GREFFE, sans les comptes ni les mots de passe), la ligne
/// ref.Greffe du greffe (CODE_GREFFE) et son ref.TypeGreffe (TYPE_GREFFE), lues comme le moteur des documents les lit.</summary>
/// <param name="Nom">ref.Greffe.NomGreffe (R_CODEGREFFE_NOM_GREFFE) ; sinon le nom du catalogue.</param>
/// <param name="NomGreffe">« greffe du tribunal de commerce » (ref.TypeGreffe.NomGreffeMinuscule).</param>
/// <param name="NomTribunal">« tribunal de commerce » (ref.TypeGreffe.NomTribunalMinuscule).</param>
public sealed record TribunalGreffe(string Code, string Nom, string TypeGreffe, string NomGreffe, string NomTribunal, string Ville,
                                    ValeurGreffe[] Valeurs);

/// <summary>Les reglages d'edition du greffe : la ligne de PARAM_EDITIONS que le moteur des documents lit (la premiere, comme
/// RigGreffe.ParamEdition), colonne par colonne. <paramref name="Anomalie"/> : aucune ligne, ou plusieurs ; null sinon.</summary>
public sealed record ReglagesEdition(int Lignes, ValeurGreffe[] Valeurs, string? Anomalie);

/// <summary>Une rubrique des demandes en ligne du greffe (WEB_PARAMETRAGE, type TYPE_WEB) et les natures d'affaire qui s'y rangent.</summary>
public sealed record RubriqueEnLigne(string Code, string Libelle, string[] NaturesAffaire);

/// <summary>Le greffe decrit : son tribunal, ses reglages d'edition, ses demandes en ligne. <paramref name="Manques"/> : ce que la base
/// du greffe ne tient pas (table absente, ligne vide), en clair.</summary>
public sealed record DescriptionGreffe(string Greffe, TribunalGreffe Tribunal, ReglagesEdition Editions, RubriqueEnLigne[] DemandesEnLigne,
                                       string[] Manques);
