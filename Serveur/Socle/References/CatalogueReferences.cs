using RigV3.Contrats.Socle;

namespace RigV3.Serveur.Socle.References;

/// <summary>Qui tient une liste (TRA-022, « à recaler sur le carnet » : docs/reconstruction/transverse-references.md).</summary>
internal enum TenueListe
{
    /// <summary>Une liste commune a tous les greffes (civilites, pays...) : RIG v2 ne l'ouvre dans aucun ecran de greffe, l'equipe Amitel
    /// la tient (ses colonnes R_*_AMITEL, RigBaseGreffe\GREFFE\CIVILITE.cs) ; la V3 n'en laisse la modification qu'a un agent d'Amitel.</summary>
    Amitel,

    /// <summary>Une table que « Tables de reference » de RIG v2 cree, duplique, modifie et supprime (PC_ETAT : FactoryHelper.cs:66-109).</summary>
    Greffe,

    /// <summary>Une table que RIG v2 ne fait que modifier (DEMAT_CFEC_AJMJ_TYPE_DEPOT : OPE_AFFICHE_REF_CFEC_AJMJ_TYPE_DEPOT.cs:31-33).</summary>
    ModificationSeule,
}

/// <summary>
/// Une liste de reference : sa table de RIG v2 (<paramref name="Table"/>, le nom qui la designe a l'ecran et au journal des gestes), la table
/// de la base V3 qui porte ses valeurs (<paramref name="Source"/>), les longueurs de son code et de son libelle (classes generees de RIG v2,
/// RigBaseGreffe\GREFFE\&lt;TABLE&gt;.cs), qui la tient, et ses colonnes d'edition (SED-019).
/// SES COLONNES. Une liste de codes au modele cible (schema ref, REF-002_modele-cible.sql : lot 40 du plan-78e3a1ea, 22/12/2026) a la forme
/// unique Code, Libelle, EstActif (« utilisable en saisie » de RIG v2, ReglesReferentiels.cs) et ses libelles d'edition. Une table qui n'a pas
/// encore de table neuve (les etats de PC et les types de depot AJMJ : domaines « procedures collectives » et « editions et echanges »,
/// docs/reconstruction/modele-v3/inventaire.md) reste lue dans le schema v2, ses colonnes nommees par leur prefixe V2 (<see cref="PrefixeV2"/> :
/// « R_PCETAT » -> R_PCETAT_VALEUR, _LIBELLE_ECRAN, _UTILISABLE_SAISIE).
/// </summary>
internal sealed record ListeRef(string Nom, string Libelle, string Table, string Source, int LongueurCode, int LongueurLibelle, TenueListe Tenue)
{
    /// <summary>Le prefixe des colonnes d'une table lue dans le schema v2 ; null pour une liste de codes de ref.</summary>
    public string? PrefixeV2 { get; init; }

    public bool EstRef => PrefixeV2 is null;

    public string Valeur => PrefixeV2 is { } p ? $"{p}_VALEUR" : "Code";
    public string LibelleEcran => PrefixeV2 is { } p ? $"{p}_LIBELLE_ECRAN" : "Libelle";
    public string Saisie => PrefixeV2 is { } p ? $"{p}_UTILISABLE_SAISIE" : "EstActif";

    /// <summary>L'historique d'une valeur, quand sa table V2 le porte (SousOPE_HISTORIQUE de RIG v2). Une liste de ref n'en a pas : la V3
    /// journalise ses gestes dans soc.Journal (EcartsDeListe.Suivi).</summary>
    public string? DateModif => PrefixeV2 is { } p ? $"{p}_DATE_MODIF" : null;
    public string? AuteurModif => PrefixeV2 is { } p ? $"{p}_AUTEUR_MODIF" : null;

    /// <summary>SED-019 : les colonnes des formes d'edition (abrege, simplifie, developpe, majuscule) ; null : la liste n'a pas cette forme.</summary>
    public string? Abrege { get; init; }
    public string? Simplifie { get; init; }
    public string? Developpe { get; init; }
    public string? Majuscule { get; init; }

    public string TexteTenue => Tenue switch
    {
        TenueListe.Amitel => "équipe Amitel",
        TenueListe.Greffe => "greffe",
        _ => "greffe, en modification seule",
    };
}

/// <summary>
/// LE CATALOGUE DES LISTES DE REFERENCE COMMUNES A TOUS LES DOMAINES (TRA-022). Les listes d'etat civil et postales que toute saisie
/// d'une personne ou d'une adresse lit (frmSaisieAdresseRig : RigChargerPays, RigChargerTypeVoie ; OPE_IDENTITE de PROC_BE : civilite,
/// pays, departement, nationalite), et les tables de code judiciaire que « Tables de reference » (PROC_GTABREF) ouvre
/// (OPE_SELECTION_TABLE.cs:17-27 : PC_ETAT, PC_ETAT_ZONE, DEMAT_CFEC_AJMJ_TYPE_DEPOT).
/// NON REPRIS (nommes dans la doc du lot) : les zones d'etat de PC (PC_ETAT_ZONE : neuf champs obligatoires a la creation et l'unicite
/// table / attribut, OPE_AFFICHE_SQLBASE_PC_ETAT_ZONE.cs:75-95) ; les tables codees mais desactivees dans RIG v2 (NATURE_AFFAIRE,
/// CODE_ACTE_PROCE, JOURNAL_ANNONCES, JURIDICTION_EXTERIEURE : en commentaire dans OPE_SELECTION_TABLE.cs:21-24).
/// LES FORMES D'EDITION de ref sont celles que l'import reprend (Serveur/Import/ReglesReferentiels.cs) : le simplifie d'un departement est son
/// nom en minuscules (NomMinuscule) ; RIG v2 avait aussi l'abrege francais d'un pays et le nom d'un departement en majuscules, que le modele
/// cible ecarte (« forme de libelle qu'aucun document de la V3 n'emploie », EcartsDeListe.FormeEdition) : la V3 ne les rend plus.
/// </summary>
internal static class CatalogueReferences
{
    public static IReadOnlyList<ListeRef> Listes { get; } =
    [
        DeRef(ListesReference.Civilites, "Civilités", "CIVILITE", "ref.Civilite", 7, 35),
        DeRef(ListesReference.Pays, "Pays", "PAYS", "ref.Pays", 3, 32, majuscule: "MajusculeSansAccent"),
        DeRef(ListesReference.Nationalites, "Nationalités", "NATIONALITE", "ref.Nationalite", 35, 35, majuscule: "LibelleMajuscule"),
        DeRef(ListesReference.TypesVoie, "Types de voie", "TYPE_VOIE", "ref.TypeVoie", 4, 35),
        DeRef(ListesReference.Departements, "Départements", "DEPARTEMENT", "ref.Departement", 3, 35, simplifie: "NomMinuscule"),
        // RigBaseGreffe\GREFFE\PC_ETAT.cs : R_PCETAT_VALEUR varchar(20), R_PCETAT_LIBELLE_ECRAN varchar(200).
        new(ListesReference.EtatsPc, "États de la procédure collective", "PC_ETAT", "v2.PC_ETAT", 20, 200, TenueListe.Greffe) { PrefixeV2 = "R_PCETAT" },
        // DEMAT_CFEC_AJMJ_TYPE_DEPOT.cs : CFECAJTD_VALEUR varchar(10), CFECAJTD_LIBELLE_ECRAN varchar(500) -- prefixe sans « R_ ».
        new(ListesReference.TypesDepotAjmj, "Types des dépôts envoyés par les AJMJ", "DEMAT_CFEC_AJMJ_TYPE_DEPOT", "v2.DEMAT_CFEC_AJMJ_TYPE_DEPOT", 10, 500,
            TenueListe.ModificationSeule) { PrefixeV2 = "CFECAJTD" },
    ];

    /// <summary>Une liste de codes de ref, tenue par l'equipe Amitel, avec les libelles d'edition de la forme unique (LibelleAbrege,
    /// LibelleEdition, LibelleDeveloppe) et, si sa table en a une, sa forme en majuscules.</summary>
    private static ListeRef DeRef(string nom, string libelle, string tableV2, string source, int longueurCode, int longueurLibelle,
                                  string simplifie = "LibelleEdition", string? majuscule = null)
        => new(nom, libelle, tableV2, source, longueurCode, longueurLibelle, TenueListe.Amitel)
        {
            Abrege = "LibelleAbrege", Simplifie = simplifie, Developpe = "LibelleDeveloppe", Majuscule = majuscule,
        };

    public static ListeRef? Trouver(string? nom)
        => Listes.FirstOrDefault(l => string.Equals(l.Nom, nom?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string Inconnue(string? nom)
        => $"« {nom?.Trim()} » n'est pas une liste de référence de RIG ({string.Join(", ", Listes.Select(l => l.Nom))}).";

    public static string NonReprise(ListeRef l) => $"La liste « {l.Libelle} » ({l.Table}) n'est pas reprise dans la base de ce greffe.";
}
