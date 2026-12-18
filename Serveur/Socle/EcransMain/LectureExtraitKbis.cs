using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>Une ligne lue, gardée après la lecture : une colonne absente de la table lue est vide, comme une colonne sans valeur.</summary>
internal sealed class Rangee(Dictionary<string, object> colonnes)
{
    public static readonly Rangee Vide = new([]);

    public string T(string colonne) => colonnes.TryGetValue(colonne, out var v) ? (v as string ?? Convert.ToString(v, CultureInfo.InvariantCulture) ?? "").Trim() : "";
    public DateTime? D(string colonne) => colonnes.GetValueOrDefault(colonne) as DateTime?;
    public bool B(string colonne) => colonnes.GetValueOrDefault(colonne) is true;
    public int? N(string colonne) => colonnes.TryGetValue(colonne, out var v) ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null;
    public decimal? M(string colonne) => colonnes.TryGetValue(colonne, out var v) ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : null;

    public static async Task<List<Rangee>> ToutesAsync(SqlConnection baseGreffe, string sql, CancellationToken ct, params SqlParameter[] p)
    {
        var lues = new List<Rangee>();
        await using var r = await LectureV2.LireAsync(baseGreffe, sql, ct, p);
        while (await r.ReadAsync(ct))
            lues.Add(new Rangee(Enumerable.Range(0, r.FieldCount).Where(i => !r.IsDBNull(i)).ToDictionary(r.GetName, r.GetValue, StringComparer.Ordinal)));
        return lues;
    }
}

/// <summary>Les tables de RIG v2 dont l'extrait Kbis d'UN dossier est fait, lues une fois chacune.</summary>
internal sealed class TablesExtrait
{
    /// <summary>Le dossier, son inscrit, son capital et son activité (la ligne de LectureDossier.cs).</summary>
    public required Rangee Dossier { get; init; }
    /// <summary>Le greffe de la base (CODE_GREFFE).</summary>
    public required Rangee Greffe { get; init; }
    /// <summary>TOUS les établissements du dossier, supprimés compris : un ancien siège d'un autre ressort dit le transfert.</summary>
    public required List<Rangee> Etablissements { get; init; }
    /// <summary>Les dirigeants vivants, dans l'ordre de RIG v2 (DRGNT_NUM_ORDRE).</summary>
    public List<Rangee> Dirigeants { get; init; } = [];
    public List<Rangee> Representants { get; init; } = [];
    public List<Rangee> Conjoints { get; init; } = [];
    public List<Rangee> Branches { get; init; } = [];
    public List<Rangee> Mutations { get; init; } = [];
    public List<Rangee> Locations { get; init; } = [];
    public List<Rangee> Entourages { get; init; } = [];
    public List<Rangee> Conditions { get; init; } = [];
    public List<Rangee> Transferts { get; init; } = [];
    public List<Rangee> HorsRessort { get; init; } = [];
    public List<Rangee> Mentions { get; init; } = [];
    public List<Rangee> Domaines { get; init; } = [];
    public List<Rangee> Patrimoines { get; init; } = [];
    /// <summary>La dernière clôture d'un exercice de type 1 (le premier exercice statutaire).</summary>
    public DateTime? PremiereCloture { get; init; }
    /// <summary>Les adresses par leur identifiant. Une adresse OCCULTÉE n'y est jamais.</summary>
    public required IReadOnlyDictionary<int, Rangee> Adresses { get; init; }
    public required ILookup<string, Rangee> Communes { get; init; }

    public bool Morale => Dossier.N("INSPM_ID_INSPM") is not null;
    public bool Physique => Dossier.N("INSPP_ID_INSPP") is not null;

    /// <summary>Un établissement sans greffe, ou du greffe qui tient les adresses de cette base (CODE_GREFFE.isRessort).</summary>
    public bool DansLeRessort(Rangee e) => e.T("Greffe").Length == 0 || e.T("Greffe") == Greffe.T("Ressort");
    /// <summary>Dans le ressort d'un autre greffe français (CODE_GREFFE.isHorsRessort) : « 9999 » est l'étranger.</summary>
    public bool HorsDuRessort(Rangee e) => !DansLeRessort(e) && e.T("Greffe") != "9999";

    /// <summary>Le siège vivant d'une société (DossierRCS.cs:909).</summary>
    public Rangee? Siege => Morale ? Etablissements.FirstOrDefault(e => !e.B("Supprime") && e.T("TypeAdresse") is "SPM" or "HRM") : null;

    /// <summary>Le premier établissement vivant du ressort (DossierRCS.cs:934-950) ; HRM n'en est jamais un.</summary>
    public Rangee? Premier => Etablissements
        .Where(e => !e.B("Supprime") && DansLeRessort(e) && e.T("TypeAdresse") is "EPP" or "EPM" or "ESM" or "APA" or "EC" or "SPM")
        .OrderBy(e => e.T("TypeAdresse") switch { "EC" => 2, "SPM" => 3, _ => 1 }).ThenBy(e => e.N("Ordre")).FirstOrDefault();

    /// <summary>InscritPM.IsSiegeEtranger (InscritPM.cs:124-137) : la forme juridique l'a toujours (1), ou parfois (2) quand le siège est au greffe
    /// « 9999 » ou hors de France.</summary>
    public bool SiegeEtranger => Dossier.T("R_FORMEJURID_SIEGE_ETRANGER") switch
    {
        "1" => true,
        "2" => Siege is { } s && (s.T("Greffe") == "9999" || (s.N("IdAdresse") is { } a && Adresses.TryGetValue(a, out var lieu) && lieu.T("Pays") != "FRA")),
        _ => false,
    };

    /// <summary>Ceux que RIG v2 transmet (DossierRCS.cs:1050-1062) : un seul par numéro Infogreffe, le vivant s'il existe, sinon le dernier
    /// supprimé ; le siège, puis le principal, puis les autres dans leur ordre.</summary>
    public IEnumerable<Rangee> Transmis => Dossier.T("TypeRcs").StartsWith('I') ? [] : Etablissements
        .Where(e => e.T("TypeAdresse") is not ("SPP" or "ASP" or "APA" or "AAPA") && !e.T("TypeAdresse").StartsWith('X') && !e.T("TypeAdresse").Contains("NQ", StringComparison.Ordinal))
        .GroupBy(e => e.N("ETBLS_NUM_INFOGREFFE") is { } n and not 0 ? n : -e.N("Id"))
        .Select(g => g.OrderBy(e => (e.B("Supprime") ? 2 : 0) + (e.T("TypeAdresse") is "SPM" or "ASM" ? 1 : 2)).ThenByDescending(e => e.N("Id")).First())
        .OrderBy(e => (e.B("Supprime") ? 100000 : 0) + e.T("TypeAdresse") switch
        {
            "SPM" or "ASM" or "HRM" or "AHRM" => 1,
            "EC" or "AEC" or "APS" or "AAPS" => (e.N("Ordre") ?? 0) + 2,
            _ => 2,
        });
}

/// <summary>
/// Les lectures de l'EXTRAIT KBIS d'un dossier RCS (plan-000b8029, lot 9, 17/12/2026). LECTURE SEULE (LectureV2). Ce fichier ne fait que
/// lire ; ComposeurExtraitKbis.cs en fait la composition de RIG v2, et FeuilleNationaleKbis.cs les lignes imprimées.
///
/// SOURCE (ancien RIG ; RigMetier = D:\RigApplication\Source\Outils\DLL\RigMetier) : DossierRCS.GetKbisXmlDossier (_Dossier\DossierRCS.cs:2790),
/// dont chaque collection a sa requête, reprise ici avec son filtre et son ordre :
///   - dirigeants DossierRCS.cs:1231-1250 ; représentants permanents Dirigeant\DirigeantPM.cs:56-64 (RPPM_SUPPRIME = 0, RPPM_NUM_ORDRE) ;
///     conjoint d'un dirigeant DirigeantPP.cs:226 (DRGPP_ID_MTRMN et DRGPP_TYPE_CONJOINT), d'un inscrit InscritPP.cs:250 ;
///   - établissements DossierRCS.cs:1034-1072 (choisis par ComposeurExtraitKbis) ; branches Etablissement\Etablissement.cs:267 ; mutation de
///     fonds Etablissement.cs:295 et BrancheActivite.cs:106 (MTFND_MONTANT &lt;&gt; -1) ; location-gérance Etablissement.cs:322, BrancheActivite.cs:133 ;
///     entourages Etablissement.cs:376-380, BrancheActivite.cs:194-197 et celui de la mutation ou de la location (MTFND_ID_ENTRG, LOI56_ID_ENTRG) ;
///     conditions d'exercice ActiviteConditionsExercice.cs:43-48 ; date d'un transfert Etablissement.cs:921-929 ;
///   - hors ressort DossierRCS.cs:1094 ; mentions :1389 (ni diffusable ni diffusable à l'historique : jamais), leur texte Mention\MentionObservation.cs:272 ;
///   - noms de domaine _Dossier\InscritPM.cs:340 ; affectations de patrimoine DossierRCS.cs:1309 ; exercices :1338.
/// Les libellés sont ceux que RIG v2 envoie au Kbis (propriétés CodeKBisXml / LibelleKBisXml de TableRef\*.cs : R_xxx_INFOGREFFE et
/// R_xxx_DEVELOPPE_EDIT, ou R_xxx_LIBELLE_1MAJ pour la monnaie et la nationalité).
///
/// ADRESSES OCCULTÉES (DRGNT_ADRESSE_OCCULTEE, RPPM_ADRESSE_OCCULTEE, MTRMN_ADRESSE_OCCULTEE) : l'adresse n'est pas même lue
/// (<see cref="Adressables"/>), donc rien en aval ne peut la montrer. Le conjoint d'un dirigeant occulté l'est avec lui : il a son domicile,
/// que RIG v2 tait quand il est le même.
///
/// INDEX : chaque colonne jointe hors clé primaire a le sien (Serveur/Recopie/IndexDesLectures.cs). PLUSIEURS LISTES : une ligne nommée par
/// l'une OU l'autre (« x IN liste1 OR y IN liste2 ») ne se cherche pas ainsi ; SQL Server parcourt alors toute la table et redécoupe chaque
/// liste pour chacune de ses lignes : 1,5 à 3,9 s à froid pour v2.ENTOURAGE (87 127 lignes), 0,6 à 0,8 s pour v2.MUTATION_FONDS, au
/// volume de RIG_DEV (plan-000b8029, lot 10, 18/12/2026). Chaque liste y cherche donc par son index, et UNION réunit les identifiants :
/// les mêmes lignes, une fois chacune. « IS NOT NULL » devant une liste n'écarte rien (IN ne retient jamais NULL), mais il le dit à SQL
/// Server : sans lui, une colonne presque toujours vide (ENTRG_ID_ANACT, MTFND_ID_ANACT) lui faisait compter 12 000 lignes par branche,
/// et il parcourait toute la table au lieu d'y chercher (2 592 pages lues contre 80). v2.LOI_1956 et v2.ACTIVITE_CONDITIONS_EXERCICE
/// (moins de 6 000 lignes, sans index) gardent le OR, comme v2.SITUATION_MATRIMO, dont la seconde condition (= @inscrit) se cherche.
/// </summary>
internal static class LectureExtraitKbis
{
    /// <summary>Les identifiants d'une liste, passée en un seul paramètre ; une liste vide ne retient rien.</summary>
    private static string Dans(string parametre) => $"(SELECT CONVERT(int, NULLIF(x.value, '')) FROM STRING_SPLIT({parametre}, ',') AS x)";

    /// <summary>Une personne physique, aux mêmes noms quelle que soit sa table <paramref name="t"/>.</summary>
    internal static string Personne(string t, string patronyme, string prenoms, string nomUsage, string pseudonyme, string naissance, string annee, string lieu,
                                    string arrondissement, string adresse) => $"""
        {t}.{patronyme} AS Patronyme, {t}.{prenoms} AS Prenoms, {t}.{nomUsage} AS NomUsage, {pseudonyme} AS Pseudonyme,
               {t}.{naissance} AS Naissance, {annee} AS AnneeNaissance, {t}.{lieu} AS LieuNaissance, dpn.R_DEPARTEMEN_VALEUR AS DepartementNaissance,
               {t}.{arrondissement} AS ArrondissementNaissance, pyn.R_PAYS_INFOGREFFE AS CodePaysNaissance, pyn.R_PAYS_DEVELOPPE_EDIT AS PaysNaissance,
               nat.R_NATIONALIT_INFOGREFFE AS CodeNationalite, nat.R_NATIONALIT_LIBELLE_1MAJ AS Nationalite, {adresse} AS IdAdresse
        """;

    /// <summary>Le pseudonyme de RIG v2 (DossierXml.cs:95) : son prénom seul n'en est pas un.</summary>
    internal static string Pseudonyme(string nom, string prenom) => $"CASE WHEN ISNULL({nom}, '') <> '' THEN CONCAT({nom}, ' ', {prenom}) END";

    internal static string JointuresPersonne(string t, string departement, string pays, string nationalite) => $"""
        LEFT JOIN v2.DEPARTEMENT AS dpn ON dpn.R_DEPARTEMEN_VALEUR = {t}.{departement}
        LEFT JOIN v2.PAYS AS pyn ON pyn.R_PAYS_VALEUR = {t}.{pays}
        LEFT JOIN v2.NATIONALITE AS nat ON nat.R_NATIONALIT_VALEUR = {t}.{nationalite}
        """;

    // La forme juridique et le greffe d'une personne morale, aux mêmes noms quelle que soit sa table.
    private const string Morale = """
        fju.R_FORMEJURID_INFOGREFFE AS CodeForme, fju.R_FORMEJURID_DEVELOPPE_EDIT AS Forme,
               grf.R_CODEGREFFE_VALEUR AS Greffe, grf.R_CODEGREFFE_INFOGREFFE AS CodeGreffe, grf.R_CODEGREFFE_VILLE AS VilleGreffe
        """;

    private static string JointuresMorale(string t, string forme, string greffe) => $"""
        LEFT JOIN v2.FORME_JURIDIQUE_UTI AS fju ON fju.R_FORMEJURID_VALEUR = {t}.{forme}
        LEFT JOIN v2.CODE_GREFFE AS grf ON grf.R_CODEGREFFE_VALEUR = {t}.{greffe}
        """;

    private const string RequeteGreffe = """
        SELECT g.R_CODEGREFFE_VALEUR AS Greffe, g.R_CODEGREFFE_INFOGREFFE AS CodeGreffe, g.R_CODEGREFFE_NOM_GREFFE AS NomGreffe, g.R_CODEGREFFE_VILLE AS VilleGreffe,
               g.R_CODEGREFFE_NUM_VOIE AS NumeroVoie, g.R_CODEGREFFE_COMPLEMENT_NO AS ComplementNumero, tv.R_TYPEVOIE_LIBELLE_ECRAN AS Voie,
               g.R_CODEGREFFE_NOM_VOIE AS NomVoie, g.R_CODEGREFFE_BOITE_POSTALE AS BoitePostale, g.R_CODEGREFFE_SUITE_ADRESSE AS SuiteAdresse,
               g.R_CODEGREFFE_CODE_POSTAL AS CodePostal, g.R_CODEGREFFE_LOCALITE_POSTALE AS Localite, g.R_CODEGREFFE_CEDEX AS Cedex,
               (SELECT TOP (1) i.CODE_GREFFE_POURADRESSE FROM v2.INFO_GREFFE AS i) AS Ressort
        FROM v2.CODE_GREFFE AS g
        LEFT JOIN v2.TYPE_VOIE AS tv ON tv.R_TYPEVOIE_VALEUR = g.R_CODEGREFFE_TYPE_VOIE
        WHERE g.R_CODEGREFFE_VALEUR = @greffe
        """;

    private static readonly string RequeteDirigeants = $"""
        SELECT d.DRGNT_ID_DRGNT, d.DRGNT_NUM_ORDRE, d.DRGNT_ADRESSE_OCCULTEE AS Occultee, pp.DRGPP_ID_DRGPP, pm.DRGPM_ID_DRGPM,
               fct.R_FONCTIONDI_INFOGREFFE AS CodeFonction, fct.R_FONCTIONDI_DEVELOPPE_EDIT AS Fonction, eng.R_ENGAGE_STE_INFOGREFFE AS Pouvoir,
               CASE WHEN ISNULL(pp.DRGPP_TYPE_CONJOINT, '') <> '' THEN pp.DRGPP_ID_MTRMN END AS IdConjoint, pp.DRGPP_TEXTE_RPPP, pm.DRGPM_TEXTE_RPPM,
               {Personne("pp", "DRGPP_PATRONYME", "DRGPP_PRENOMS_ETAT_CIVIL", "DRGPP_NOM_USAGE", Pseudonyme("pp.DRGPP_PSEUDONYME", "pp.DRGPP_PRENOM_PSEUDO"), "DRGPP_DATE_NAISSANCE",
                         "pp.DRGPP_DATE_NAISSANCE_NC", "DRGPP_LIEU_NAISSANCE", "DRGPP_ARROND_NAISSANCE", "d.DRGNT_ID_ADRBS")},
               pm.DRGPM_DENOMINATION_USAGE AS Denomination, pm.DRGPM_SIGLE AS Sigle, pm.DRGPM_ASSOCIE_UNIQUE AS AssocieUnique, pm.DRGPM_NUM_SIREN AS Siren,
               {Morale}
        FROM v2.DIRIGEANT AS d
        LEFT JOIN v2.DIRIGEANT_PP AS pp ON pp.DRGPP_ID_DRGNT = d.DRGNT_ID_DRGNT
        LEFT JOIN v2.DIRIGEANT_PM AS pm ON pm.DRGPM_ID_DRGNT = d.DRGNT_ID_DRGNT
        LEFT JOIN v2.FONCTION_DIRIGEANT AS fct ON fct.R_FONCTIONDI_VALEUR = d.DRGNT_FONCTION_DIRIGEANT
        LEFT JOIN v2.ENGAGE_STE AS eng ON eng.R_ENGAGE_STE_VALEUR = pp.DRGPP_ENGAGE_STE
        {JointuresPersonne("pp", "DRGPP_DEPARTEMENT_NAISS", "DRGPP_PAYS", "DRGPP_NATIONALITE")}
        {JointuresMorale("pm", "DRGPM_FORME_JURIDIQUE_UTI", "DRGPM_CODE_GREFFE")}
        WHERE d.DRGNT_ID_DSRCS = @id AND d.DRGNT_SUPPRIME = 0
        ORDER BY d.DRGNT_NUM_ORDRE, d.DRGNT_ID_DRGNT
        """;

    private static readonly string RequeteRepresentants = $"""
        SELECT r.RPPM_ID_DRGPM, r.RPPM_ADRESSE_OCCULTEE AS Occultee, ISNULL(cv.R_CIVILITE_TOUJOURS_PM, 0) AS EstMorale,
               {Personne("r", "RPPM_PATRONYME", "RPPM_PRENOMS_ETAT_CIVIL", "RPPM_NOM_USAGE", "NULL", "RPPM_DATE_NAISSANCE", "NULL", "RPPM_LIEU_NAISSANCE",
                         "RPPM_ARROND_NAISSANCE", "r.RPPM_ID_ADRBS")},
               r.RPPM_DENOMINATION AS Denomination, r.RPPM_NUM_SIREN AS Siren, {Morale}
        FROM v2.DIRIGEANT AS d
        INNER JOIN v2.DIRIGEANT_PM AS pm ON pm.DRGPM_ID_DRGNT = d.DRGNT_ID_DRGNT
        INNER JOIN v2.REPRESENTANT_PM AS r ON r.RPPM_ID_DRGPM = pm.DRGPM_ID_DRGPM
        LEFT JOIN v2.CIVILITE AS cv ON cv.R_CIVILITE_VALEUR = r.RPPM_CIVILITE
        {JointuresPersonne("r", "RPPM_DEPARTEMENT_NAISS", "RPPM_PAYS", "RPPM_NATIONALITE")}
        {JointuresMorale("r", "RPPM_FORME_JURIDIQUE_UTI", "RPPM_CODE_GREFFE")}
        WHERE d.DRGNT_ID_DSRCS = @id AND d.DRGNT_SUPPRIME = 0 AND r.RPPM_SUPPRIME = 0
        ORDER BY r.RPPM_NUM_ORDRE, r.RPPM_ID_RPPM
        """;

    private static readonly string RequeteConjoints = $"""
        SELECT m.MTRMN_ID_MTRMN, m.MTRMN_ID_INSPP, m.MTRMN_ADRESSE_OCCULTEE AS Occultee,
               {Personne("m", "MTRMN_NOM_CONJOINT", "MTRMN_PRENOMS_CONJOINT", "MTRMN_NOM_USAGE_CONJOINT", "NULL", "MTRMN_DATE_NAISSANCE", "m.MTRMN_DATE_NAISSANCE_NC",
                         "MTRMN_LIEU_NAISSANCE_CONJ", "MTRMN_ARROND_NAISS_CONJ", "m.MTRMN_ID_ADRBS")}
        FROM v2.SITUATION_MATRIMO AS m
        {JointuresPersonne("m", "MTRMN_DEPART_NAISS_CONJ", "MTRMN_PAYS_2", "MTRMN_NATIONALITE")}
        WHERE m.MTRMN_ID_MTRMN IN {Dans("@ids")} OR m.MTRMN_ID_INSPP = @inscrit
        ORDER BY m.MTRMN_ID_MTRMN
        """;

    // Ce qu'un etablissement et une branche d'activite ont en commun, aux memes noms.
    private static string Exploitation(string t, string origine, string exploitation) => $"""
        LEFT JOIN v2.ORIGINE_FONDS AS ofd ON ofd.R_ORIGINEFON_VALEUR = {t}.{origine}
        LEFT JOIN v2.MODE_EXPLOITATION AS mex ON mex.R_MODEEXPLOI_VALEUR = {t}.{exploitation}
        """;

    private const string ColonnesExploitation = """
        ofd.R_ORIGINEFON_INFOGREFFE AS CodeOrigine, ofd.R_ORIGINEFON_DEVELOPPE_EDIT AS Origine,
               mex.R_MODEEXPLOI_INFOGREFFE AS CodeExploitation, mex.R_MODEEXPLOI_DEVELOPPE_EDIT AS Exploitation
        """;

    private static readonly string RequeteEtablissements = $"""
        SELECT et.ETBLS_ID_ETBLS AS Id, et.ETBLS_TYPE_ADRESSE AS TypeAdresse, et.ETBLS_NUM_ORDRE AS Ordre, et.ETBLS_SUPPRIME AS Supprime, et.ETBLS_NUM_INFOGREFFE,
               et.ETBLS_ID_ADRBS AS IdAdresse, et.ETBLS_DATE_DEBUT AS Debut, et.ETBLS_NOM_COMMERCIAL AS NomCommercial, et.ETBLS_ENSEIGNE AS Enseigne,
               et.ETBLS_STATUT_LOCAL, et.ETBLS_DOMICILIATAIRE, et.ETBLS_SIREN_DOMICI, gd.R_CODEGREFFE_INFOGREFFE AS CodeGreffeDomiciliation, gd.R_CODEGREFFE_VILLE AS VilleDomiciliation,
               et.ETBLS_TEXTE_ORIGINE AS TexteOrigine, et.ETBLS_TEXTE_EXPLOITATION AS TexteExploitation, et.ETBLS_ID_MTFND AS IdMutation, et.ETBLS_ID_LOI56 AS IdLocation,
               et.ETBLS_ATTENTE_PIECE AS AttentePiece, et.ETBLS_NOM_DOMAINE, et.ETBLS_COMMERCIAL, et.ETBLS_CATEGORIE_ETBLS_CFE, et.ETBLS_ID_ACTRC_FIN, et.ETBLS_AMBULANT,
               et.ETBLS_NUM_ETRANGER, et.ETBLS_LIEU_ETRANGER, et.ETBLS_CODE_REGISTRE_BRIS,
               et.ETBLS_CODE_GREFFE AS Greffe, gr.R_CODEGREFFE_INFOGREFFE AS CodeGreffe, gr.R_CODEGREFFE_VILLE AS VilleGreffe,
               ac.ACTVT_ID_ACTVT AS IdActivite, ac.ACTVT_ACTIVITE_DECLAREE AS Activite, ac.ACTVT_ACTIVITE_AMBULANTE AS Ambulante, ac.ACTVT_SAISONNIERE AS Saisonniere,
               {ColonnesExploitation}
        FROM v2.ETABLISSEMENT AS et
        LEFT JOIN v2.ACTIVITE AS ac ON ac.ACTVT_ID_ACTVT = et.ETBLS_ID_ACTVT
        LEFT JOIN v2.CODE_GREFFE AS gr ON gr.R_CODEGREFFE_VALEUR = et.ETBLS_CODE_GREFFE
        LEFT JOIN v2.CODE_GREFFE AS gd ON gd.R_CODEGREFFE_VALEUR = et.ETBLS_CODE_GREFFE_2
        {Exploitation("et", "ETBLS_ORIGINE_FONDS", "ETBLS_MODE_EXPLOITATION")}
        WHERE et.ETBLS_ID_DSRCS = @id
        ORDER BY et.ETBLS_ID_ETBLS
        """;

    private static readonly string RequeteBranches = $"""
        SELECT b.BRACT_ID_ANACT AS Id, b.BRACT_ID_ETBLS AS IdEtablissement, b.BRACT_ENSEIGNE AS Enseigne, b.BRACT_PARTIE_ACTIVITE AS Activite,
               b.BRACT_ACTIVITE_AMBULANTE AS Ambulante, b.BRACT_SAISONNIERE AS Saisonniere, b.BRACT_DATE_DEBUT AS Debut, b.BRACT_ATTENTE_PIECE AS AttentePiece,
               {ColonnesExploitation}
        FROM v2.ETABLISSEMENT AS et
        INNER JOIN v2.BRANCHE_ACTIVITE AS b ON b.BRACT_ID_ETBLS = et.ETBLS_ID_ETBLS
        {Exploitation("b", "BRACT_ORIGINE_FONDS", "BRACT_MODE_EXPLOITATION")}
        WHERE et.ETBLS_ID_DSRCS = @id AND b.BRACT_SUPPRIME = 0 AND ISNULL(b.BRACT_TYPE_ADRESSE, '') <> 'NQ'
        ORDER BY b.BRACT_NUM_ORDRE, b.BRACT_ID_ANACT
        """;

    // La parution d'une mutation de fonds et celle d'une location-gerance, aux memes noms. Les mutations nommees par un etablissement
    // ou par une branche : chaque liste cherche par son index, puis UNION (voir PLUSIEURS LISTES, en tete).
    private static readonly string RequeteMutations = $"""
        SELECT m.MTFND_ID_MTFND AS Id, m.MTFND_ID_ANACT AS IdBranche, m.MTFND_ID_ENTRG AS IdEntourage, m.MTFND_TEXTE_ACTE AS TexteActe, j.R_JOURNALANN_DEVELOPPE_EDIT AS Journal,
               m.MTFND_DATE_JAL_1 AS Parution, m.MTFND_LIEN_DATES_JAL AS LienParution, m.MTFND_DATE_JAL_2 AS Parution2
        FROM (SELECT i.Id FROM {Dans("@ids")} AS i (Id)
              UNION SELECT b.MTFND_ID_MTFND FROM v2.MUTATION_FONDS AS b WHERE b.MTFND_ID_ANACT IS NOT NULL AND b.MTFND_ID_ANACT IN {Dans("@branches")}) AS k
        INNER JOIN v2.MUTATION_FONDS AS m ON m.MTFND_ID_MTFND = k.Id
        LEFT JOIN v2.JOURNAL_ANNONCES AS j ON j.R_JOURNALANN_VALEUR = m.MTFND_JOURNAL_ANNONCES
        WHERE m.MTFND_MONTANT <> -1
        ORDER BY m.MTFND_ID_MTFND
        """;

    private static readonly string RequeteLocations = $"""
        SELECT l.LOI56_ID_LOI56 AS Id, l.LOI56_ID_ANACT AS IdBranche, l.LOI56_ID_ENTRG AS IdEntourage, l.LOI56_TEXTE_ACTE AS TexteActe, j.R_JOURNALANN_DEVELOPPE_EDIT AS Journal,
               l.LOI56_DATE_JAL_1 AS Parution, l.LOI56_LIEN_DATES_JAL AS LienParution, l.LOI56_DATE_JAL_2 AS Parution2,
               l.LOI56_DATE_EFFET AS Effet, l.LOI56_DATE_EXPIRATION AS Expiration, l.LOI56_TACITE_RECONDUC AS Tacite, l.LOI56_TEXTE_DEROGATION AS Derogation
        FROM v2.LOI_1956 AS l
        LEFT JOIN v2.JOURNAL_ANNONCES AS j ON j.R_JOURNALANN_VALEUR = l.LOI56_JOURNAL_ANNONCES
        WHERE l.LOI56_ID_LOI56 IN {Dans("@ids")}
              OR l.LOI56_ID_ANACT IN {Dans("@branches")}
        ORDER BY l.LOI56_ID_LOI56
        """;

    // Propre : l'entourage est celui d'un etablissement ou d'une branche (vivant, et nomme) ; sinon celui que nomme une mutation ou une location.
    // Les trois listes cherchent chacune par son index (IX_ENTOURAGE_ENTRG_ID_ETBLS, _ID_ANACT, la cle), puis UNION (voir PLUSIEURS LISTES, en tete).
    private static readonly string RequeteEntourages = $"""
        SELECT e.ENTRG_ID_ENTRG AS Id, e.ENTRG_ID_ETBLS AS IdEtablissement, e.ENTRG_ID_ANACT AS IdBranche, e.ENTRG_ROLE_ENTOURAGE AS Role,
               ro.R_ROLEENTOUR_INFOGREFFE AS CodeRole, ro.R_ROLEENTOUR_DEVELOPPE_EDIT AS LibelleRole, e.ENTRG_TEXTE_ENTOURAGE AS Complement,
               ISNULL(cv.R_CIVILITE_TOUJOURS_PP, 0) AS EstPhysique,
               CASE WHEN e.ENTRG_SUPPRIME = 0 AND (ISNULL(CONVERT(varchar(30), e.ENTRG_DENOMINATION), '') <> '' OR ISNULL(e.ENTRG_PATRONYME, '') <> '' OR ISNULL(e.ENTRG_NOM_USAGE, '') <> '')
                    THEN CONVERT(bit, 1) ELSE CONVERT(bit, 0) END AS Propre,
               {Personne("e", "ENTRG_PATRONYME", "ENTRG_PRENOMS", "ENTRG_NOM_USAGE", "NULL", "ENTRG_DATE_NAISSANCE", "NULL", "ENTRG_LIEU_NAISSANCE",
                         "ENTRG_ARROND_NAISSANCE", "e.ENTRG_ID_ADRBS")},
               e.ENTRG_DENOMINATION AS Denomination, e.ENTRG_SIGLE AS Sigle, e.ENTRG_NUM_SIREN AS Siren, e.ENTRG_NUM_ETRANGER AS NumeroEtranger,
               e.ENTRG_LIEU_ETRANGER AS LieuEtranger, e.ENTRG_CODE_REGISTRE_BRIS AS RegistreEtranger, {Morale}
        FROM (SELECT x.ENTRG_ID_ENTRG AS Id FROM v2.ENTOURAGE AS x WHERE x.ENTRG_ID_ETBLS IS NOT NULL AND x.ENTRG_ID_ETBLS IN {Dans("@etablissements")}
              UNION SELECT x.ENTRG_ID_ENTRG FROM v2.ENTOURAGE AS x WHERE x.ENTRG_ID_ANACT IS NOT NULL AND x.ENTRG_ID_ANACT IN {Dans("@branches")}
              UNION SELECT i.Id FROM {Dans("@ids")} AS i (Id)) AS k
        INNER JOIN v2.ENTOURAGE AS e ON e.ENTRG_ID_ENTRG = k.Id
        LEFT JOIN v2.ROLE_ENTOURAGE AS ro ON ro.R_ROLEENTOUR_VALEUR = e.ENTRG_ROLE_ENTOURAGE
        LEFT JOIN v2.CIVILITE AS cv ON cv.R_CIVILITE_VALEUR = e.ENTRG_CIVILITE
        {JointuresPersonne("e", "ENTRG_DEPARTEMENT_NAISS", "ENTRG_PAYS", "ENTRG_NATIONALITE")}
        {JointuresMorale("e", "ENTRG_FORME_JURIDIQUE_UTI", "ENTRG_CODE_GREFFE")}
        ORDER BY e.ENTRG_NUM_ORDRE, e.ENTRG_ID_ENTRG
        """;

    private static readonly string RequeteConditions = $"""
        SELECT c.ACTCE_ID_ETBLS AS IdEtablissement, c.ACTCE_ID_ANACT AS IdBranche, c.ACTCE_AUTORITE, c.ACTCE_DATE_DELIVRANCE, c.ACTCE_DATE_ECHEANCE
        FROM v2.ACTIVITE_CONDITIONS_EXERCICE AS c
        WHERE c.ACTCE_ID_ETBLS IN {Dans("@etablissements")}
              OR c.ACTCE_ID_ANACT IN {Dans("@branches")}
        ORDER BY c.ACTCE_ID_ACTCE
        """;

    private static readonly string RequeteTransferts = $"""
        SELECT v.EVNRC_ID_ACTRC, v.EVNRC_DATE_EFFET FROM v2.EVENEMENT_RCS AS v
        WHERE v.EVNRC_ID_ACTRC IN {Dans("@ids")} AND UPPER(v.EVNRC_TEXTE_EVENEMENT) LIKE '%TRANSFERT%'
        ORDER BY v.EVNRC_ID_EVNRC
        """;

    private const string RequeteHorsRessort = """
        SELECT h.HRRSS_TYPE_RCS, h.HRRSS_SUPPRIME AS Supprime, h.HRRSS_ID_ADRBS AS IdAdresse, h.HRRSS_ACTIVITE, h.HRRSS_NUM_ETRANGER, h.HRRSS_LIEU_REGISTRE, h.HRRSS_CODE_REGISTRE_BRIS,
               h.HRRSS_CODE_GREFFE AS Greffe, g.R_CODEGREFFE_INFOGREFFE AS CodeGreffe, g.R_CODEGREFFE_VILLE AS VilleGreffe,
               p.R_PAYS_INFOGREFFE AS CodePays, p.R_PAYS_DEVELOPPE_EDIT AS Pays, ISNULL(p.R_PAYS_CEE, 0) AS Europe
        FROM v2.HORS_RESSORT AS h
        LEFT JOIN v2.CODE_GREFFE AS g ON g.R_CODEGREFFE_VALEUR = h.HRRSS_CODE_GREFFE
        LEFT JOIN v2.PAYS AS p ON p.R_PAYS_VALEUR = h.HRRSS_PAYS
        WHERE h.HRRSS_ID_DSRCS = @id
        ORDER BY h.HRRSS_NUM_ORDRE, h.HRRSS_ID_HRRSS
        """;

    private const string RequeteMentions = """
        SELECT m.MNTOB_NUM_ORDRE, m.MNTOB_DIFFUSABLE, m.MNTOB_DATE_MENTION, m.MNTOB_NUM_MENTION, c.R_CODEMENTIO_INFOGREFFE_AGREGE AS TypeAgrege,
               COALESCE(o.OBSRC_TEXTE_MENTION, pc.OFFPC_TEXTE_MENTION, au.OFFAU_TEXTE_MENTION) AS Texte
        FROM v2.MENTION_OBSERVATION AS m
        LEFT JOIN v2.CODE_MENTION AS c ON c.R_CODEMENTIO_VALEUR = m.MNTOB_CODE_MENTION
        LEFT JOIN v2.OBSERVATION_RCS AS o ON o.OBSRC_ID_OBSRC = m.MNTOB_ID_OBSRC
        LEFT JOIN v2.OFFICE_PC AS pc ON pc.OFFPC_ID_OFFPC = m.MNTOB_ID_OFFPC
        LEFT JOIN v2.OFFICE_AUTRE AS au ON au.OFFAU_ID_OFFAU = m.MNTOB_ID_OFFAU
        WHERE m.MNTOB_ID_DSRCS = @id AND NOT (m.MNTOB_DIFFUSABLE = 0 AND m.MNTOB_DIFFUSABLE_HISTO = 0)
        ORDER BY m.MNTOB_NUM_ORDRE, m.MNTOB_ID_MNOBS
        """;

    private const string RequeteDomaines = """
        SELECT n.NODOMPM_NOMDOMAINE AS Nom FROM v2.NOMDOMAINE_PM AS n
        WHERE n.NODOMPM_ID_INSPM = @inscrit AND ISNULL(n.NODOMPM_NOMDOMAINE, '') <> '' AND ISNULL(n.NODOMPM_ETAT, '') <> 'Supprime'
        ORDER BY n.NODOMPM_NOMDOMAINE
        """;

    private const string RequetePatrimoines = """
        SELECT a.AFFPA_NUM_ORDRE, a.AFFPA_DENOMINATION, a.AFFPA_OBJET, a.AFFPA_DATE_CLOTURE, a.AFFPA_DATE_RENONCEMENT, a.AFFPA_ID_ADRBS AS IdAdresse
        FROM v2.AFFECTATION_PATRIMOINE AS a WHERE a.AFFPA_ID_DSRCS = @id ORDER BY a.AFFPA_DATE_DEPOT_INITIAL, a.AFFPA_ID_AFFPA
        """;

    private const string RequeteCloture = """
        SELECT MAX(x.EXRCC_DATE_CLOTURE) AS Cloture FROM v2.EXERCICE AS x WHERE x.EXRCC_ID_DSRCS = @id AND x.EXRCC_TYPE_EXERCICE = '1'
        """;

    private static readonly string RequeteAdresses = $"""
        SELECT a.Id, a.TypeSpecial, a.ValeurSpecial, a.PreAdresse, a.NumeroVoie, a.ComplementNumero, COALESCE(tv.R_TYPEVOIE_LIBELLE_ECRAN, a.TypeVoie) AS Voie, a.NomVoie,
               a.BoitePostale, a.SuiteAdresse, a.CodePostal, a.Localite, a.Cedex, a.Pays, py.R_PAYS_LIBELLE_ECRAN AS LibellePays,
               py.R_PAYS_INFOGREFFE AS CodePaysKbis, py.R_PAYS_DEVELOPPE_EDIT AS PaysKbis
        FROM rec.Adresse AS a
        LEFT JOIN v2.TYPE_VOIE AS tv ON tv.R_TYPEVOIE_VALEUR = a.TypeVoie
        LEFT JOIN v2.PAYS AS py ON py.R_PAYS_VALEUR = a.Pays
        WHERE a.Id IN {Dans("@ids")}
        """;

    private const string RequeteCommunes = """
        SELECT c.R_COMMUNE_COMMUNE AS Nom, c.R_COMMUNE_COMMUNE_MIN AS NomMinuscule, c.R_COMMUNE_DEPARTEMENT AS Departement, c.R_COMMUNE_CODE_POSTAL AS CodePostal
        FROM v2.COMMUNE AS c WHERE c.R_COMMUNE_COMMUNE IN (SELECT x.value FROM STRING_SPLIT(@noms, '|') AS x)
        ORDER BY CASE WHEN c.R_COMMUNE_CODE_PERIME = 0 THEN 1 ELSE 2 END, c.R_COMMUNE_ID_COMMN
        """;

    /// <summary>Les tables de l'extrait du dossier <paramref name="dossier"/> (la ligne de LectureDossier.cs).</summary>
    public static async Task<TablesExtrait> LireAsync(SqlConnection baseGreffe, string greffe, Rangee dossier, CancellationToken ct)
    {
        var id = dossier.N("Id")!.Value;
        var type = dossier.T("TypeRcs");
        var type1 = type == "AC" || type.EndsWith('1');
        var inscritMoral = dossier.N("INSPM_ID_INSPM");
        var inscritPhysique = inscritMoral is null ? dossier.N("INSPP_ID_INSPP") : null;
        Task<List<Rangee>> Lire(string sql, params SqlParameter[] p) => Rangee.ToutesAsync(baseGreffe, sql, ct, p);
        Task<List<Rangee>> DuDossier(string sql) => Lire(sql, new SqlParameter("@id", id));
        static SqlParameter Liste(string nom, IEnumerable<int?> ids) => new(nom, string.Join(',', ids.OfType<int>().Distinct()));

        var etablissements = await DuDossier(RequeteEtablissements);
        var dirigeants = inscritMoral is not null && type1 ? await DuDossier(RequeteDirigeants) : [];
        var representants = dirigeants.Any(d => d.N("DRGPM_ID_DRGPM") is not null) ? await DuDossier(RequeteRepresentants) : [];
        var conjoint = type1 && (dossier.B("INSPP_CONJOINT_COLLABO") || dossier.B("INSPP_CONJOINT_SALARIE")) ? inscritPhysique : null;
        var conjoints = conjoint is not null || dirigeants.Any(d => d.N("IdConjoint") is not null)
            ? await Lire(RequeteConjoints, Liste("@ids", dirigeants.Select(d => d.N("IdConjoint"))), new SqlParameter("@inscrit", conjoint ?? -1)) : [];

        var branches = etablissements.Count > 0 ? await DuDossier(RequeteBranches) : [];
        SqlParameter DesEtablissements() => Liste("@etablissements", etablissements.Select(e => e.N("Id")));
        SqlParameter DesBranches() => Liste("@branches", branches.Select(b => b.N("Id")));
        async Task<List<Rangee>> Fonds(string sql, string lien) => branches.Count > 0 || etablissements.Any(e => e.N(lien) is not null)
            ? await Lire(sql, Liste("@ids", etablissements.Select(e => e.N(lien))), DesBranches()) : [];
        var mutations = await Fonds(RequeteMutations, "IdMutation");
        var locations = await Fonds(RequeteLocations, "IdLocation");
        var entourages = etablissements.Count > 0
            ? await Lire(RequeteEntourages, DesEtablissements(), DesBranches(), Liste("@ids", mutations.Concat(locations).Select(m => m.N("IdEntourage")))) : [];
        var conditions = etablissements.Count > 0 ? await Lire(RequeteConditions, DesEtablissements(), DesBranches()) : [];
        var fins = etablissements.Select(e => e.N("ETBLS_ID_ACTRC_FIN")).Where(f => f is not null).ToList();

        var horsRessort = await DuDossier(RequeteHorsRessort);
        var patrimoines = inscritPhysique is null ? [] : await DuDossier(RequetePatrimoines);
        // Le conjoint d'un dirigeant occulte l'est aussi : son domicile est le meme, et RIG v2 ne le tait que s'il peut les comparer.
        var conjointsOccultes = dirigeants.Where(d => d.B("Occultee")).Select(d => d.N("IdConjoint")).ToHashSet();
        var adressables = etablissements.Concat(horsRessort).Concat(patrimoines).Concat(entourages).Append(dossier)
            .Concat(Adressables(dirigeants)).Concat(Adressables(representants)).Concat(Adressables(conjoints).Where(c => !conjointsOccultes.Contains(c.N("MTRMN_ID_MTRMN"))));
        var adresses = (await Lire(RequeteAdresses, Liste("@ids", adressables.Select(r => r.N("IdAdresse"))))).ToDictionary(a => a.N("Id")!.Value);

        var noms = adresses.Values.Select(a => Ville(a)).Concat(new[] { dossier }.Concat(dirigeants).Concat(representants).Concat(conjoints).Concat(entourages).Select(p => p.T("LieuNaissance")))
            .Where(n => n.Length > 0).Select(NomDeCommune).Distinct(StringComparer.OrdinalIgnoreCase);
        return new TablesExtrait
        {
            Dossier = dossier, Greffe = (await Lire(RequeteGreffe, new SqlParameter("@greffe", greffe))).FirstOrDefault() ?? Rangee.Vide,
            Etablissements = etablissements, Dirigeants = dirigeants, Representants = representants, Conjoints = conjoints, Branches = branches, Mutations = mutations,
            Locations = locations, Entourages = entourages, Conditions = conditions, HorsRessort = horsRessort, Patrimoines = patrimoines, Adresses = adresses,
            Transferts = fins.Count > 0 ? await Lire(RequeteTransferts, Liste("@ids", fins)) : [], Mentions = await DuDossier(RequeteMentions),
            Domaines = inscritMoral is null ? [] : await Lire(RequeteDomaines, new SqlParameter("@inscrit", inscritMoral)),
            PremiereCloture = inscritMoral is null || !type1 ? null : (await DuDossier(RequeteCloture))[0].D("Cloture"),
            Communes = (await Lire(RequeteCommunes, new SqlParameter("@noms", string.Join('|', noms)))).ToLookup(c => c.T("Nom"), StringComparer.OrdinalIgnoreCase),
        };
    }

    /// <summary>Les personnes dont l'adresse se lit : jamais celle qu'un agent a occultée (article R. 123-54-1 du code de commerce).</summary>
    private static IEnumerable<Rangee> Adressables(IEnumerable<Rangee> personnes) => personnes.Where(p => !p.B("Occultee"));

    /// <summary>« GRENOBLE CEDEX 1 », le bureau distributeur de RIG v2 (ADRESSE\AdresseBase.cs:879).</summary>
    public static string Ville(Rangee adresse)
        => adresse.T("Localite") + (adresse.T("Cedex") switch { "" => "", "." => " CEDEX", var n => " CEDEX " + n });

    /// <summary>Le nom d'une commune tel que la table COMMUNE l'écrit (TableRef\COMMUNE.cs:335-337) : ni tiret ni apostrophe, SAINT en entier.</summary>
    public static string NomDeCommune(string nom)
    {
        nom = nom.Replace('-', ' ').Replace('\'', ' ');
        return nom.StartsWith("ST ", StringComparison.Ordinal) ? "SAINT " + nom[3..] : nom.StartsWith("STE ", StringComparison.Ordinal) ? "SAINTE " + nom[4..] : nom;
    }
}
