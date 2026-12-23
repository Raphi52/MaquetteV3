namespace RigV3.Contrats.Socle;

// LES LISTES DE REFERENCE COMMUNES A TOUS LES DOMAINES (lot 4 du plan « Reconstruction de RIG — phase 3 », plan-78e3a1ea, 18/12/2026) :
// TRA-022 (tenir les listes), TRA-023 (saisir une adresse et une identite avec les listes postales et d'etat civil), TRA-024 (creer un
// code judiciaire en reprenant un code existant), SED-019 (les referentiels communs que lisent les editions et les statistiques).
// Le serveur : Serveur/Socle/References/ ; l'ecran : web/src/composants/SaisieAdresse.tsx (Pont/ReferencesCommunes.cs).
// Mode d'emploi : docs/reconstruction/transverse-references.md.

/// <summary>Les adresses des listes de reference, dans la base V3 du greffe de l'adresse (l'agent y est juge admis).</summary>
public static class RoutesReferences
{
    /// <summary>POST (sans corps) : chaque liste du catalogue, reprise ou non dans la base du greffe (<see cref="CatalogueReferentiels"/>).</summary>
    public const string Catalogue = "/socle/greffes/{greffe}/references/catalogue";

    /// <summary>POST <see cref="ListeDemandee"/> : les valeurs d'une liste (<see cref="ListeReference"/>).</summary>
    public const string Liste = "/socle/greffes/{greffe}/references/liste";

    /// <summary>POST <see cref="CommunesDemandees"/> : la liste postale d'un code postal (<see cref="CommunesTrouvees"/>).</summary>
    public const string Communes = "/socle/greffes/{greffe}/references/communes";

    /// <summary>POST <see cref="SaisieAdresseIdentite"/> : une adresse et une identite controlees (<see cref="AdresseControlee"/>).</summary>
    public const string Controler = "/socle/greffes/{greffe}/references/adresse";

    /// <summary>POST <see cref="ValeurATenir"/> : creer, modifier ou supprimer une valeur (<see cref="ReferenceTenue"/>) ; 403 sans la
    /// fonction <see cref="FonctionTenir"/>, 422 sur un refus de RIG v2.</summary>
    public const string Tenir = "/socle/greffes/{greffe}/references/tenir";

    /// <summary>POST <see cref="CodeADupliquer"/> : un code judiciaire neuf, copie d'un code existant (<see cref="ReferenceTenue"/>).</summary>
    public const string Dupliquer = "/socle/greffes/{greffe}/references/dupliquer";

    public static string Pour(string route, string greffe) => route.Replace("{greffe}", Uri.EscapeDataString(greffe));

    /// <summary>La fonction de RIG v2 qui tient les tables de reference : le code processus de PROC_GTABREF (PROC_TABREF.cs:10).</summary>
    public const string FonctionTenir = "GTABREF";

    /// <summary>Le pays d'une adresse francaise dans RIG v2 (frmSaisieAdresseRig.cs:131, :665-669 : un pays vide devient « FRA »).</summary>
    public const string France = "FRA";

    /// <summary>La marque de RIG v2 devant le libelle d'une valeur hors saisie (FactoryHelper.cs:6-8).</summary>
    public const string NonSaisissable = "(! Non saisissable) ";
}

/// <summary>Les noms des listes du catalogue (Serveur/Socle/References/CatalogueReferences.cs).</summary>
public static class ListesReference
{
    public const string Civilites = "civilites";
    public const string Pays = "pays";
    public const string Nationalites = "nationalites";
    public const string TypesVoie = "typesVoie";
    public const string Departements = "departements";
    public const string EtatsPc = "etatsPc";
    public const string TypesDepotAjmj = "typesDepotAjmj";
}

/// <summary>Une liste a lire.</summary>
/// <param name="Liste">Son nom (<see cref="ListesReference"/>).</param>
/// <param name="Texte">Facultatif : ne garder que les valeurs dont le code ou le libelle le porte (sans casse ni accents).</param>
/// <param name="AvecNonSaisissables">Faux (une saisie) : les seules valeurs utilisables en saisie, par libelle, comme les listes de
/// RIG v2 (RigChargerPays, RigChargerTypeVoie) ; vrai (tenir la liste) : toutes, par code, marquees « (! Non saisissable) » hors saisie
/// (FactoryHelper.TEXTE_REQUETE_VALEUR).</param>
public sealed record ListeDemandee(string Liste, string? Texte = null, bool AvecNonSaisissables = false);

/// <summary>Les formes d'une valeur que les editions impriment (colonnes *_EDIT des tables de RIG v2) ; null : la table ne la porte pas.</summary>
public sealed record FormesEdition(string? Abrege, string? Simplifie, string? Developpe, string? Majuscule);

/// <summary>Une valeur d'une liste.</summary>
/// <param name="Affichage">Le libelle comme RIG v2 l'affiche dans une liste a tenir : precede de « (! Non saisissable) » hors saisie.</param>
public sealed record ValeurReference(string Code, string Libelle, bool Saisissable, string Affichage)
{
    /// <summary>Ses formes d'edition (SED-019).</summary>
    public FormesEdition? Edition { get; init; }

    /// <summary>Un etat de procedure collective : son regime pour les statistiques (R_PCETAT_REGIME_PC_STATS, SED-019).</summary>
    public string? RegimeStatistiques { get; init; }
}

/// <summary>Les valeurs d'une liste ; <paramref name="Message"/> dit pourquoi il n'y en a pas (liste non reprise dans la base).</summary>
public sealed record ListeReference(string Liste, string Libelle, ValeurReference[] Valeurs, string? Message);

/// <summary>Une liste du catalogue et sa reprise dans la base du greffe (SED-019).</summary>
/// <param name="Table">La table de RIG v2 d'ou vient la liste (CIVILITE, PC_ETAT...).</param>
/// <param name="Repris">Ses valeurs sont dans la base du greffe : une liste de ref, remplie par l'import ; une table encore lue dans le
/// schema v2 (PC_ETAT, DEMAT_CFEC_AJMJ_TYPE_DEPOT), presente.</param>
/// <param name="Tenue">Qui la tient : « équipe Amitel », « greffe » ou « greffe, en modification seule ».</param>
public sealed record ReferentielRepris(string Liste, string Libelle, string Table, bool Repris, int Valeurs, int Saisissables, string Tenue);

public sealed record CatalogueReferentiels(ReferentielRepris[] Listes);

/// <summary>La liste postale demandee.</summary>
/// <param name="CodePostal">Le debut du code postal (deux caracteres au moins, frmSaisieAdresseRig.cs:143).</param>
/// <param name="Pays">Vide ou « FRA » : la liste postale ; un autre pays n'en a pas.</param>
/// <param name="RessortSeulement">Les seules communes du ressort du greffe (TypeSaisie.eRessortSeulement, :145-146).</param>
public sealed record CommunesDemandees(string? CodePostal, string? Pays = null, bool RessortSeulement = false);

/// <summary>Une commune de la liste postale, affichee « NOM (CODE POSTAL) » comme RigChargerCodePostal.</summary>
public sealed record CommuneReference(string Nom, string CodePostal, string Insee, string Departement, string Affichage);

public sealed record CommunesTrouvees(CommuneReference[] Communes, string? Message);

/// <summary>Une adresse saisie (les champs de frmSaisieAdresseRig : pays, numero et son complement, type de voie, voie, complement
/// d'adresse, boite postale, code postal, commune, cedex).</summary>
public sealed record AdresseSaisie(string? Pays = null, string? Numero = null, string? ComplementNumero = null, string? TypeVoie = null,
                                   string? Voie = null, string? Complement = null, string? BoitePostale = null, string? CodePostal = null,
                                   string? Commune = null, string? Cedex = null);

/// <summary>Une identite saisie (OPE_IDENTITE de PROC_BE : civilite, nom, prenoms, naissance, nationalite).</summary>
/// <param name="DateNaissance">aaaa-mm-jj.</param>
public sealed record IdentiteSaisie(string? Civilite = null, string? Nom = null, string? Prenoms = null, string? DateNaissance = null,
                                    string? PaysNaissance = null, string? DepartementNaissance = null, string? CommuneNaissance = null,
                                    string? Nationalite = null);

/// <summary>Ce qu'un ecran fait controler : une adresse, une identite, ou les deux.</summary>
public sealed record SaisieAdresseIdentite(AdresseSaisie? Adresse, IdentiteSaisie? Identite = null, bool RessortSeulement = false);

/// <summary>Un champ refuse et le message a afficher dessous ; <paramref name="Champ"/> = le nom du champ du contrat (« Commune »…).</summary>
public sealed record ErreurSaisieReference(string Champ, string Message);

/// <summary>Le controle : <paramref name="Adresse"/> mise en forme (pays par defaut, commune en majuscules et code INSEE) et ses lignes
/// telles que RIG v2 les imprime (frmSaisieAdresseRig.Adresse, :166-225).</summary>
public sealed record AdresseControlee(bool Valide, ErreurSaisieReference[] Erreurs, AdresseSaisie? Adresse, string[] Lignes, string? CodeInsee);

/// <summary>Un geste sur une valeur d'une liste : creer (<paramref name="Creer"/>), supprimer (<paramref name="Supprimer"/>) ou, sinon,
/// modifier ce qui est donne (libelle, utilisable en saisie, regime des statistiques d'un etat de procedure collective).</summary>
public sealed record ValeurATenir(string Liste, string Code, string? Libelle = null, bool? Saisissable = null, string? RegimeStatistiques = null,
                                  bool Creer = false, bool Supprimer = false);

/// <summary>Un code neuf <paramref name="Code"/>, copie de <paramref name="Source"/> (OPE_TABLE_REF_BUTTONS_BAR._Dupliquer) ; sans
/// libelle, celui de la source.</summary>
public sealed record CodeADupliquer(string Liste, string Source, string Code, string? Libelle = null);

/// <summary>L'issue d'un geste : fait ou refuse, son message, la valeur telle qu'elle est apres.</summary>
public sealed record ReferenceTenue(bool Fait, string Message, ValeurReference? Valeur);
