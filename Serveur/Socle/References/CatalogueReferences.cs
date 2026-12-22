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
/// Une liste de reference : sa table de RIG v2 (schema v2 de la base V3, transferee telle quelle : REC-001), le prefixe de ses colonnes
/// (« R_CIVILITE » : R_CIVILITE_VALEUR, _LIBELLE_ECRAN, _UTILISABLE_SAISIE), les longueurs de son code et de son libelle (classes
/// generees de RIG v2, RigBaseGreffe\GREFFE\&lt;TABLE&gt;.cs), qui la tient, et ses colonnes d'edition (SED-019).
/// </summary>
internal sealed record ListeRef(string Nom, string Libelle, string Table, string Prefixe, int LongueurCode, int LongueurLibelle, TenueListe Tenue,
                                string? Abrege = null, string? Simplifie = null, string? Developpe = null, string? Majuscule = null)
{
    public string Valeur => $"{Prefixe}_VALEUR";
    public string LibelleEcran => $"{Prefixe}_LIBELLE_ECRAN";
    public string Saisie => $"{Prefixe}_UTILISABLE_SAISIE";
    public string DateModif => $"{Prefixe}_DATE_MODIF";
    public string AuteurModif => $"{Prefixe}_AUTEUR_MODIF";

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
/// </summary>
internal static class CatalogueReferences
{
    public static IReadOnlyList<ListeRef> Listes { get; } =
    [
        new(ListesReference.Civilites, "Civilités", "CIVILITE", "R_CIVILITE", 7, 35, TenueListe.Amitel,
            Abrege: "R_CIVILITE_ABREGE_EDIT", Simplifie: "R_CIVILITE_SIMPLIFIE_EDIT", Developpe: "R_CIVILITE_DEVELOPPE_EDIT"),
        new(ListesReference.Pays, "Pays", "PAYS", "R_PAYS", 3, 32, TenueListe.Amitel,
            Abrege: "R_PAYS_ABREGE_FRANCAIS", Simplifie: "R_PAYS_SIMPLIFIE_EDIT", Developpe: "R_PAYS_DEVELOPPE_EDIT", Majuscule: "R_PAYS_MAJUSCULE_SANS_ACCENT"),
        new(ListesReference.Nationalites, "Nationalités", "NATIONALITE", "R_NATIONALIT", 35, 35, TenueListe.Amitel,
            Simplifie: "R_NATIONALIT_SIMPLIFIE_EDIT", Developpe: "R_NATIONALIT_DEVELOPPE_EDIT", Majuscule: "R_NATIONALIT_LIBELLE_1MAJ"),
        new(ListesReference.TypesVoie, "Types de voie", "TYPE_VOIE", "R_TYPEVOIE", 4, 35, TenueListe.Amitel,
            Abrege: "R_TYPEVOIE_ABREGE_EDIT", Simplifie: "R_TYPEVOIE_SIMPLIFIE_EDIT", Developpe: "R_TYPEVOIE_DEVELOPPE_EDIT"),
        new(ListesReference.Departements, "Départements", "DEPARTEMENT", "R_DEPARTEMEN", 3, 35, TenueListe.Amitel,
            Simplifie: "R_DEPARTEMEN_NOM_MINUSCULE", Majuscule: "R_DEPARTEMEN_NOM_MAJUSCULE"),
        // RigBaseGreffe\GREFFE\PC_ETAT.cs : R_PCETAT_VALEUR varchar(20), R_PCETAT_LIBELLE_ECRAN varchar(200).
        new(ListesReference.EtatsPc, "États de la procédure collective", "PC_ETAT", "R_PCETAT", 20, 200, TenueListe.Greffe),
        // DEMAT_CFEC_AJMJ_TYPE_DEPOT.cs : CFECAJTD_VALEUR varchar(10), CFECAJTD_LIBELLE_ECRAN varchar(500) -- prefixe sans « R_ ».
        new(ListesReference.TypesDepotAjmj, "Types des dépôts envoyés par les AJMJ", "DEMAT_CFEC_AJMJ_TYPE_DEPOT", "CFECAJTD", 10, 500,
            TenueListe.ModificationSeule),
    ];

    public static ListeRef? Trouver(string? nom)
        => Listes.FirstOrDefault(l => string.Equals(l.Nom, nom?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static string Inconnue(string? nom)
        => $"« {nom?.Trim()} » n'est pas une liste de référence de RIG ({string.Join(", ", Listes.Select(l => l.Nom))}).";

    public static string NonReprise(ListeRef l) => $"La liste « {l.Libelle} » ({l.Table}) n'est pas reprise dans la base de ce greffe.";
}
