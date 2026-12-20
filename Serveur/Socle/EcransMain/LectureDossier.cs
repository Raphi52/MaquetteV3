using System.Data;
using System.Globalization;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// Un dossier RCS par son NUMÉRO DE GESTION : l'identité du bandeau de la page et les champs de son extrait Kbis. LECTURE SEULE
/// (LectureV2). Dans la base V3 : DOSSIER_RCS = rec.DossierRcs, ENTREPRISE = rec.Entreprise, ADRESSE_BASE = rec.Adresse
/// (Serveur/Recopie/FichesV3.cs) ; les autres tables, v2.* telles quelles.
///
/// SOURCE (ancien RIG ; RigMetier = D:\RigApplication\Source\Outils\DLL\RigMetier) : PROC_VDOSSIER, dont la grille des dossiers
/// (OPE_SELECT_DOSSIERRCS.cs:15-22, proc_vdossier.md:381-384) montre numéro, SIREN, immatriculation, radiation, désignation et adresse.
///   - L'INSCRIT (_Dossier\DossierRCS.cs:686-747) : personne morale si INSCRIT_PM a une ligne du dossier, sinon personne physique par
///     INSCRIT_PP. Plusieurs lignes : la plus récente, comme l'extrait (LecteurKbisInterne).
///   - LA DÉSIGNATION (DossierRCS.cs:619) : INSPM_DENOMINATION_USAGE (InscritPM.cs:143) ; d'une personne physique, le nom d'usage, sinon
///     le patronyme, puis le prénom d'usage, sinon les prénoms d'état civil (Divers\Metier.cs:329-355). Sans inscrit : la fiche
///     rec.Entreprise (LecteurKbisInterne.Designation).
///   - L'ADRESSE : celle de l'ÉTABLISSEMENT RÉFÉRENT (DossierRCS.cs:874-893, la même règle que DestinataireDossierV2, qui ne se lit que
///     dans un geste d'écriture) : personne morale de type 1 -> le siège (SPM ou HRM non supprimé), sauf siège étranger
///     (InscritPM.cs:124-137) ; type 2, agent commercial, personne physique ou siège étranger -> le premier établissement du ressort
///     (:934-950). Écrite comme AdresseBase.ReturnAdresseCompleteMinouMaj (ADRESSE\AdresseBase.cs:928-992) : sur une ligne, la voie en
///     toutes lettres.
///   - L'EXTRAIT KBIS : lu par LectureExtraitKbis.cs, composé comme RIG v2 (ComposeurExtraitKbis.cs), mis en lignes par la feuille nationale
///     (FeuilleNationaleKbis.cs). En tête : le greffe de la BASE ouverte (TableRef\CODE_GREFFE.cs:241-345 : nom, ville, adresse), jamais celui du
///     siège, et le registre que dit la lettre du numéro (DossierRCS.cs:2960-2967 : AC, RSAC ; I, RSEIRL ; sinon RCS).
/// </summary>
public static class LectureDossier
{
    // L'inscrit : la personne morale si le dossier en a une, sinon la personne physique (DossierRCS.cs:686-747). Les colonnes de l'extrait
    // (CodeForme, Forme, Patronyme, Naissance...) portent les memes noms que dans LectureExtraitKbis.
    private static readonly string Requete = $"""
        SELECT TOP (1) s.Id, s.NumeroGestion, s.TypeRcs, s.Siren, s.DateImmatriculation, s.NumeroAnterieur, s.DateCessation, s.DateRadiation, s.DateMaj,
               s.DatePremiereImmatriculation, s.ProvisoirementSans, s.Euid,
               {LecteurKbisInterne.Designation} AS NomEntreprise, COALESCE(fj.R_FORMEJURID_LIBELLE_ECRAN, NULLIF(pm.INSPM_FORME_JURIDIQUE_UTI, ''), e.FormeJuridique) AS FormeEcran,
               fj.R_FORMEJURID_SIEGE_ETRANGER, fj.R_FORMEJURID_INFOGREFFE AS CodeForme, fj.R_FORMEJURID_DEVELOPPE_EDIT AS Forme, cv.R_CIVILITE_LIBELLE_ECRAN,
               pm.INSPM_ID_INSPM, pm.INSPM_DENOMINATION_USAGE, pm.INSPM_SIGLE AS Sigle, pm.INSPM_NOM_COMMERCIAL, pm.INSPM_ASSOCIE_UNIQUE, pm.INSPM_EXPIRATION_PM,
               pm.INSPM_ABSENCE_DUREE, pm.INSPM_CODE_DUREE_SOCIETE, dur.R_CODEDUREES_DEVELOPPE_EDIT AS Duree, pm.INSPM_CLOTURE_STATUTAIRE, pm.INSPM_CARENCE_DIRI,
               pm.INSPM_ECO_SOCI_SOLI, pm.INSPM_SOCI_A_MISSION,
               cp.CPTL_MONTANT, cp.CPTL_MINIMUM_STATUTAIRE, cp.CPTL_VARIABLE, mo.R_MONNAIE_INFOGREFFE AS CodeMonnaie, mo.R_MONNAIE_LIBELLE_1MAJ AS Monnaie,
               ac.ACTVT_ACTIVITE_DECLAREE,
               pp.INSPP_ID_INSPP, pp.INSPP_PRENOM_USAGE, pp.INSPP_NOM_COMMERCIAL, pp.INSPP_FORAIN, pp.INSPP_CONJOINT_COLLABO, pp.INSPP_CONJOINT_SALARIE,
               {LectureExtraitKbis.Personne("pp", "INSPP_PATRONYME", "INSPP_PRENOMS_ETAT_CIVIL", "INSPP_NOM_USAGE", LectureExtraitKbis.Pseudonyme("pp.INSPP_PSEUDONYME", "pp.INSPP_PRENOM_PSEUDO"),
                         "INSPP_DATE_NAISSANCE", "pp.INSPP_DATE_NAISSANCE_NC", "INSPP_LIEU_NAISSANCE", "INSPP_ARROND_NAISSANCE", "pp.INSPP_ID_ADRBS")}
        FROM rec.DossierRcs AS s
        LEFT JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        OUTER APPLY (SELECT TOP (1) p.* FROM v2.INSCRIT_PM AS p WHERE p.INSPM_ID_DSRCS = s.Id ORDER BY p.INSPM_ID_INSPM DESC) AS pm
        OUTER APPLY (SELECT TOP (1) p.* FROM v2.INSCRIT_PP AS p WHERE p.INSPP_ID_DSRCS = s.Id AND pm.INSPM_ID_INSPM IS NULL ORDER BY p.INSPP_ID_INSPP DESC) AS pp
        OUTER APPLY (SELECT TOP (1) c.* FROM v2.CAPITAL AS c WHERE c.CPTL_ID_INSPM = pm.INSPM_ID_INSPM ORDER BY c.CPTL_DATE_EFFET DESC, c.CPTL_ID_CPTL DESC) AS cp
        OUTER APPLY (SELECT TOP (1) t.* FROM v2.ACTIVITE AS t WHERE t.ACTVT_ID_DSRCS = s.Id ORDER BY t.ACTVT_ID_ACTVT) AS ac
        LEFT JOIN v2.MONNAIE AS mo ON mo.R_MONNAIE_VALEUR = cp.CPTL_MONNAIE
        LEFT JOIN v2.CODE_DUREE_SOCIETE AS dur ON dur.R_CODEDUREES_VALEUR = pm.INSPM_CODE_DUREE_SOCIETE
        LEFT JOIN v2.FORME_JURIDIQUE_UTI AS fj ON fj.R_FORMEJURID_VALEUR = COALESCE(NULLIF(pm.INSPM_FORME_JURIDIQUE_UTI, ''), e.FormeJuridique)
        LEFT JOIN v2.CIVILITE AS cv ON cv.R_CIVILITE_VALEUR = CASE WHEN pm.INSPM_ID_INSPM IS NOT NULL THEN 'PM' ELSE pp.INSPP_CIVILITE END
        {LectureExtraitKbis.JointuresPersonne("pp", "INSPP_DEPARTEMENT_NAISS", "INSPP_PAYS", "INSPP_NATIONALITE")}
        WHERE s.NumeroGestion = @numero
        ORDER BY s.Id DESC
        """;

    private const string RequeteAdresses = """
        SELECT a.Id, a.TypeSpecial, a.ValeurSpecial, a.PreAdresse, a.NumeroVoie, a.ComplementNumero, tv.R_TYPEVOIE_LIBELLE_ECRAN AS Voie, a.NomVoie,
               a.BoitePostale, a.SuiteAdresse, a.CodePostal, a.Localite, a.Cedex, a.Pays, py.R_PAYS_LIBELLE_ECRAN AS LibellePays
        FROM rec.Adresse AS a
        LEFT JOIN v2.TYPE_VOIE AS tv ON tv.R_TYPEVOIE_VALEUR = a.TypeVoie
        LEFT JOIN v2.PAYS AS py ON py.R_PAYS_VALEUR = a.Pays
        WHERE a.Id IN (/*ids*/)
        """;

    /// <summary>Le dossier RCS <paramref name="numero"/> (blancs retirés) de la base du greffe <paramref name="greffe"/> ; null si aucun ne
    /// le porte. Le numéro part en varchar, le type de rec.DossierRcs.NumeroGestion : en nvarchar (le défaut d'une chaîne), SQL Server
    /// convertissait chaque numéro de la table et parcourait tout IX_DossierRcs_NumeroGestion (210 873 lignes au volume de RIG_DEV) au lieu
    /// d'y chercher le sien (plan-000b8029, lot 10).</summary>
    public static async Task<DossierLu?> LireAsync(SqlConnection baseGreffe, string greffe, string numero, CancellationToken ct)
    {
        if (await DossierAsync(baseGreffe, numero, ct) is not { } r) return null;
        var t = await LectureExtraitKbis.LireAsync(baseGreffe, greffe, r, ct);
        string Premier(string a, string b) => r.T(a) is { Length: > 0 } v ? v : r.T(b);
        var nom = t.Morale ? r.T("INSPM_DENOMINATION_USAGE") : $"{Premier("NomUsage", "Patronyme")} {Premier("INSPP_PRENOM_USAGE", "Prenoms")}".Trim();
        var type = r.T("TypeRcs");
        var referent = (t.Morale && type != "AC" && type.EndsWith('1') && !t.SiegeEtranger ? t.Siege : t.Premier)?.N("IdAdresse");
        var adresse = referent is { } a && (await AdressesAsync(baseGreffe, [a], ct)).TryGetValue(a, out var lue) ? lue.Texte : "";
        var registre = string.Concat(r.T("NumeroGestion").Where(char.IsAsciiLetter)) switch { "AC" => "RSAC", "I" => "RSEIRL", _ => "RCS" };
        return new DossierLu(r.N("Id")!.Value, r.T("NumeroGestion"), r.T("Siren"), nom.Length > 0 ? nom : r.T("NomEntreprise"), t.Physique,
            new IdentiteDossierLue(r.T("FormeEcran"), r.T("Sigle"), Premier("INSPM_NOM_COMMERCIAL", "INSPP_NOM_COMMERCIAL"), r.T("R_CIVILITE_LIBELLE_ECRAN"), adresse, r.T("NumeroAnterieur"),
                r.D("DateImmatriculation"), r.D("DateCessation"), r.D("DateRadiation"), r.D("DateMaj")),
            new RegistreLu(new GreffeLu(t.Greffe.T("NomGreffe"), t.Greffe.T("VilleGreffe"), Ligne(t.Greffe.T)), registre, type.EndsWith('2')),
            FeuilleNationaleKbis.Rubriques(ComposeurExtraitKbis.Composer(t), DateTime.Today));
    }

    /// <summary>La composition de l'extrait Kbis du dossier <paramref name="numero"/> (ComposeurExtraitKbis), lue comme <see cref="LireAsync"/> : le
    /// Kbis imprimé la met en page (Serveur/Socle/Editions/Kbis.cs). Null si aucun dossier ne porte ce numéro.</summary>
    internal static async Task<XElement?> CompositionAsync(SqlConnection baseGreffe, string greffe, string numero, CancellationToken ct)
        => await DossierAsync(baseGreffe, numero, ct) is { } r ? ComposeurExtraitKbis.Composer(await LectureExtraitKbis.LireAsync(baseGreffe, greffe, r, ct)) : null;

    private static async Task<Rangee?> DossierAsync(SqlConnection baseGreffe, string numero, CancellationToken ct)
    {
        var parNumero = new SqlParameter("@numero", SqlDbType.VarChar) { Value = CriteresConsultation.Numero(numero) };
        return (await Rangee.ToutesAsync(baseGreffe, Requete, ct, parNumero)).FirstOrDefault();
    }

    /// <summary>Ces adresses, sur une ligne, et leur pays. « Informations du dossier » lit les siennes ici : une adresse s'écrit de la même façon
    /// dans le bandeau, sur l'extrait et dans la fiche.</summary>
    internal static async Task<Dictionary<int, (string Texte, string Pays)>> AdressesAsync(SqlConnection baseGreffe, IEnumerable<int?> ids, CancellationToken ct, SqlTransaction? transaction = null)
    {
        var lues = new Dictionary<int, (string, string)>();
        var cles = ids.OfType<int>().Distinct().ToArray();
        if (cles.Length == 0) return lues;
        await using var r = await LectureV2.LireAsync(baseGreffe, transaction, RequeteAdresses.Replace("/*ids*/", string.Join(", ", cles), StringComparison.Ordinal), ct);
        while (await r.ReadAsync(ct)) lues[Convert.ToInt32(r["Id"], CultureInfo.InvariantCulture)] = (Ligne(c => FormeLigne.Texte(r, c).Trim()), FormeLigne.Texte(r, "Pays").Trim());
        return lues;
    }

    private static string Joindre(params string[] morceaux) => string.Join(" ", morceaux.Where(x => x.Length > 0));

    /// <summary>L'adresse des colonnes lues, sur une ligne : l'ordre et les mots de AdresseBase.ReturnAdresseCompleteMinouMaj.</summary>
    /// <param name="T">Le texte d'une colonne, vide si elle n'est pas lue.</param>
    private static string Ligne(Func<string, string> T)
    {
        var special = T("TypeSpecial") switch { "T" => "Toque", "C" => "Case", "B" => "Boîte Greffe", "O" => "Boîte Ordre", _ => "" };
        if (special.Length > 0 && T("ValeurSpecial").Length > 0) special += " n° " + T("ValeurSpecial");
        var cedex = T("Cedex") switch { "" => "", "." => "CEDEX", var n => "CEDEX " + n };
        return Joindre(special, T("PreAdresse"), T("NumeroVoie"), T("ComplementNumero"), T("Voie"), T("NomVoie"),
                       T("BoitePostale") is { Length: > 0 } bp ? "BP " + bp : "", T("SuiteAdresse"), T("CodePostal"), T("Localite"), cedex,
                       T("Pays") is "" or "FRA" ? "" : T("LibellePays"));
    }
}
