namespace RigV3.Contrats.EcransMain;

// « Edition des maquettes » (PROC_EDIT_MAQUETTE, web/src/ecrans/EcranMaquettesEdition.tsx), écran fait main lu dans la base du greffe
// (plan « RIG v3 100 % fonctionnel », lot 15, 27/11/2026 ; marche du lot 17). Le lecteur : Serveur/Socle/EcransMain/LectureMaquettesEdition.cs.

/// <summary>L'adresse de la lecture : GET, les maquettes du greffe et leurs paramètres d'édition (<see cref="MaquettesLues"/>).</summary>
public static class RoutesMaquettesEdition
{
    public const string Maquettes = "/ecrans-main/{greffe}/maquettes-edition";

    /// <summary>
    /// POST un geste sur UN paramètre d'édition (<c>RigV3.Contrats.EcransGeneres.GesteEcran</c>, Ids = [son code]) : Enregistrer ses
    /// champs changés ou le Supprimer, comme les boutons Valider et Supprimer d'OPE_PARAM_EDT_MAJ de RIG v2 ; rend un
    /// <c>ResultatGeste</c> (422 : le refus de RIG v2). L'écriture : Serveur/Socle/EcransMain/EcritureParametresEdition.cs.
    /// </summary>
    public const string Parametre = "/ecrans-main/{greffe}/maquettes-edition/parametre";
}

/// <summary>
/// Une table liée à un paramètre d'édition, comme la liste « Tables liées » de RIG v2 (TableLiee.GetTableLiee,
/// PROC_EDIT_MAQUETTE\Classe\TableLiee.cs:94-111) : son code, son libellé et le TYPE de la table qui la porte (« CODE EVE PRO »,
/// « TYPE DECISION », « VIDIGED PARAMETRAGE », « ULT DE PROCESSUS », « COURRIER JUDICIAIRE »).
/// </summary>
public sealed record TableLieeLue(string Code, string Libelle, string Type);

/// <summary>
/// Un paramètre d'édition de RIG v2 (une ligne de PARAMETRE_EDITION), avec les champs que montre OPE_PARAM_EDT_MAJ : code et libellé,
/// code processus, nature, imprimante, papier, les quatre lots, exemplaires, cases (recto-verso, agrafage, afficher avant impression,
/// lecture seule, impression, garder l'édition en lot 1), type de génération et requête SQL ; puis ses tables liées.
/// </summary>
public sealed record ParametreEditionLu(string Code, string Libelle, string CodeProcessus, string NatureEdition, string Imprimante,
    string TypePapier, string Lot, string LotLrar, string LotIlrar, string LotSubstitution, int? NombreExemplaires, bool RectoVerso,
    bool Agrafage, bool AfficherAvantImpression, bool LectureSeule, bool Impression, bool GarderEditionLot1, string TypeGeneration,
    string RequeteSql, TableLieeLue[] TablesLiees)
{
    /// <summary>Le code entité source (PRMED_CODE_ENTITE_SOURCE, liste ComboBoxCodeEntiteSource d'OPE_PARAM_EDT_MAJ).</summary>
    public string CodeEntiteSource { get; init; } = "";

    /// <summary>
    /// Les « Autres paramètres » de RIG v2 (OPE_PARAM_EDT_MAJ.cs:180-207) : les clés du XML PRMED_LISTE hors des champs du formulaire,
    /// une « CLE=valeur » par ligne.
    /// </summary>
    public string AutresParametres { get; init; } = "";
}

/// <summary>
/// Un choix d'une liste de RIG v2 (Ult_ComboBox : VALEUR, LIBELLE, SAISIE). <see cref="Saisissable"/> faux : la valeur se montre quand la
/// base la porte, elle ne se choisit pas (SAISIE = 0).
/// </summary>
public sealed record ChoixListe(string Valeur, string Libelle, bool Saisissable = true);

/// <summary>Un type de papier d'une imprimante (TAG_POSTSCRIPT, ULT_COMBO_TYPE_PAPIER.GetTypePapierByImprimante, :40-58).</summary>
public sealed record PapierImprimante(string Imprimante, string Papier);

/// <summary>
/// Les listes du formulaire d'un paramètre d'édition, lues dans la base du greffe comme celles d'OPE_PARAM_EDT_MAJ de RIG v2
/// (Rig_Ult_Metier\COMBO\EDITION) : imprimantes, types de papier (par imprimante, et sans imprimante), lots (Lot, LRAR, ILRAR ; ceux du lot
/// de substitution, sans les files d'Amitel), natures, codes processus, codes entité source. Leur lecture :
/// Serveur/Socle/EcransMain/LectureMaquettesEdition.cs.
/// </summary>
public sealed record ListesParametreEdition(ChoixListe[] Imprimantes, PapierImprimante[] PapiersParImprimante, ChoixListe[] PapiersSansImprimante,
    ChoixListe[] Lots, ChoixListe[] LotsSubstitution, ChoixListe[] Natures, ChoixListe[] Processus, ChoixListe[] Entites)
{
    public static readonly ListesParametreEdition Aucune = new([], [], [], [], [], [], [], []);
}

/// <summary>
/// Une maquette de RIG v2 (une ligne de MAQUETTE) : les colonnes de la liste d'OPE_MAQUETTE (code, libellé, type :
/// OPE_MAQUETTE.cs:692-694), le format de son document (MQTT_EXTENSION), l'entête au format plieuse, et ses paramètres d'édition
/// (Maquette.LstParametreEdition, PRMED_CODE_MAQUETTE = son code).
/// </summary>
public sealed record MaquetteLue(string Code, string Libelle, string Type, string Extension, bool EnteteFormatPlieuse,
    ParametreEditionLu[] Parametres);

/// <summary>Les maquettes lues, dans l'ordre du code, et leur total.</summary>
public sealed record MaquettesLues(MaquetteLue[] Lignes, int Total)
{
    /// <summary>Vrai : l'agent est d'Amitel. RIG v2 ne lui ouvre qu'à lui Supprimer un paramètre d'édition (enableSupp,
    /// OPE_PARAM_EDT_MAJ.cs:111) et la case « Garder l'édition en lot 1 » d'une fusion RIG (:140-141).</summary>
    public bool AgentAmitel { get; init; }

    /// <summary>Les listes du formulaire d'un paramètre d'édition (<see cref="ListesParametreEdition"/>).</summary>
    public ListesParametreEdition Listes { get; init; } = ListesParametreEdition.Aucune;
}
