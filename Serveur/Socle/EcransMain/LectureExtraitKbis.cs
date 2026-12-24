using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;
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

    public bool Morale => Dossier.N("IdInscritMoral") is not null;
    public bool Physique => Dossier.N("IdInscritPhysique") is not null;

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
    public bool SiegeEtranger => Dossier.T("SiegeEtranger") switch
    {
        "1" => true,
        "2" => Siege is { } s && (s.T("Greffe") == "9999" || (s.N("IdAdresse") is { } a && Adresses.TryGetValue(a, out var lieu) && lieu.T("Pays") != "FRA")),
        _ => false,
    };

    /// <summary>Ceux que RIG v2 transmet (DossierRCS.cs:1050-1062) : un seul par numéro Infogreffe, le vivant s'il existe, sinon le dernier
    /// supprimé ; le siège, puis le principal, puis les autres dans leur ordre.</summary>
    public IEnumerable<Rangee> Transmis => Dossier.T("TypeRcs").StartsWith('I') ? [] : Etablissements
        .Where(e => e.T("TypeAdresse") is not ("SPP" or "ASP" or "APA" or "AAPA") && !e.T("TypeAdresse").StartsWith('X') && !e.T("TypeAdresse").Contains("NQ", StringComparison.Ordinal))
        .GroupBy(e => e.N("NumeroInfogreffe") is { } n and not 0 ? n : -e.N("Id"))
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
/// liste pour chacune de ses lignes : 1,5 à 3,9 s à froid pour rcs.Entourage (87 127 lignes), 0,6 à 0,8 s pour rcs.OrigineFonds, au
/// volume de RIG_DEV (plan-000b8029, lot 10, 18/12/2026). Chaque liste y cherche donc par son index, et UNION réunit les identifiants :
/// les mêmes lignes, une fois chacune. « IS NOT NULL » devant une liste n'écarte rien (IN ne retient jamais NULL), mais il le dit à SQL
/// Server : sans lui, une colonne presque toujours vide (la branche d'un entourage ou d'une mutation) lui faisait compter 12 000 lignes par branche,
/// et il parcourait toute la table au lieu d'y chercher (2 592 pages lues contre 80). rcs.OrigineFonds et rcs.ConditionExercice
/// (moins de 6 000 lignes, sans index) gardent le OR, comme rcs.SituationMatrimoniale, dont la seconde condition (= @commercant) se cherche.
/// </summary>
internal static class LectureExtraitKbis
{
    /// <summary>Les identifiants d'une liste, passée en un seul paramètre ; une liste vide ne retient rien.</summary>
    private static string Dans(string parametre) => $"(SELECT CONVERT(int, NULLIF(x.value, '')) FROM STRING_SPLIT({parametre}, ',') AS x)";

    /// <summary>Une personne physique, aux mêmes noms quelle que soit sa table <paramref name="t"/>.</summary>
    internal static string Personne(string t, string patronyme, string prenoms, string nomUsage, string pseudonyme, string naissance, string annee, string lieu,
                                    string arrondissement, string adresse) => $"""
        {t}.{patronyme} AS Patronyme, {t}.{prenoms} AS Prenoms, {t}.{nomUsage} AS NomUsage, {pseudonyme} AS Pseudonyme,
               {t}.{naissance} AS Naissance, {annee} AS AnneeNaissance, {t}.{lieu} AS LieuNaissance, dpn.Code AS DepartementNaissance,
               {t}.{arrondissement} AS ArrondissementNaissance, pyn.CodeInfogreffe AS CodePaysNaissance, pyn.LibelleDeveloppe AS PaysNaissance,
               nat.CodeInfogreffe AS CodeNationalite, nat.LibelleMajuscule AS Nationalite, {adresse} AS IdAdresse
        """;

    /// <summary>Le pseudonyme de RIG v2 (DossierXml.cs:95) : son prénom seul n'en est pas un.</summary>
    internal static string Pseudonyme(string nom, string prenom) => $"CASE WHEN ISNULL({nom}, '') <> '' THEN CONCAT({nom}, ' ', {prenom}) END";

    internal static string JointuresPersonne(string t, string departement, string pays, string nationalite) => $"""
        LEFT JOIN ref.Departement AS dpn ON dpn.Code = {t}.{departement}
        LEFT JOIN ref.Pays AS pyn ON pyn.Code = {t}.{pays}
        LEFT JOIN ref.Nationalite AS nat ON nat.Code = {t}.{nationalite}
        """;

    // La forme juridique et le greffe d'une personne morale, aux mêmes noms quelle que soit sa table.
    private const string Morale = """
        fju.CodeInfogreffe AS CodeForme, fju.LibelleDeveloppe AS Forme,
               grf.Code AS Greffe, grf.CodeInfogreffe AS CodeGreffe, grf.Ville AS VilleGreffe
        """;

    private static string JointuresMorale(string t, string forme, string greffe) => $"""
        LEFT JOIN ref.FormeJuridique AS fju ON fju.Code = {t}.{forme}
        LEFT JOIN ref.Greffe AS grf ON grf.Code = {t}.{greffe}
        """;

    private const string RequeteGreffe = """
        SELECT g.Code AS Greffe, g.CodeInfogreffe AS CodeGreffe, g.NomGreffe AS NomGreffe, g.Ville AS VilleGreffe,
               g.NumeroVoie AS NumeroVoie, g.ComplementNumero AS ComplementNumero, tv.Libelle AS Voie,
               g.NomVoie AS NomVoie, g.BoitePostale AS BoitePostale, g.SuiteAdresse AS SuiteAdresse,
               g.CodePostal AS CodePostal, g.LocalitePostale AS Localite, g.Cedex AS Cedex,
               (SELECT TOP (1) i.CodeGreffePourAdresse FROM ref.InformationGreffe AS i) AS Ressort
        FROM ref.Greffe AS g
        LEFT JOIN ref.TypeVoie AS tv ON tv.Code = g.TypeVoie
        WHERE g.Code = @greffe
        """;

    // Le pouvoir d'engager la societe, au code Infogreffe (ENGAGE_STE de RIG v2, liste fermee de quatre codes ; « X », inconnu, ne se dit pas) : celui d'une personne physique.
    private static readonly string RequeteDirigeants = $"""
        SELECT d.Id, d.Ordre, d.EstAdresseOccultee AS Occultee, d.EstPhysique, fct.CodeInfogreffe AS CodeFonction, fct.LibelleDeveloppe AS Fonction,
               CASE WHEN d.EstPhysique = 1 THEN CASE d.EngagementSociete WHEN 'C' THEN 'CONJOINTEMENT' WHEN 'N' THEN 'NON' WHEN 'S' THEN 'SEUL' END END AS Pouvoir,
               CASE WHEN ISNULL(d.TypeConjoint, '') <> '' THEN d.IdSituationMatrimoniale END AS IdConjoint, d.TexteRepresentation,
               {Personne("d", "Patronyme", "Prenoms", "NomUsage", Pseudonyme("d.Pseudonyme", "d.PrenomPseudonyme"), "DateNaissance", "d.NaissanceNonControlee", "LieuNaissance",
                         "ArrondissementNaissance", "d.IdAdresse")},
               d.Denomination, d.Sigle, d.EstAssocieUnique AS AssocieUnique, d.Siren, {Morale}
        FROM rcs.DirigeantNomme AS d
        LEFT JOIN rcs.FonctionDirigeant AS fct ON fct.Code = d.Fonction
        {JointuresPersonne("d", "DepartementNaissance", "PaysNaissance", "Nationalite")}
        {JointuresMorale("d", "FormeJuridique", "CodeGreffe")}
        WHERE d.IdDossier = @id AND d.EstSupprime = 0
        ORDER BY d.Ordre, d.Id
        """;

    private static readonly string RequeteRepresentants = $"""
        SELECT r.IdDirigeant, r.EstAdresseOccultee AS Occultee, ISNULL(cv.EstToujoursPersonneMorale, 0) AS EstMorale,
               {Personne("r", "Patronyme", "Prenoms", "NomUsage", "NULL", "DateNaissance", "NULL", "LieuNaissance", "ArrondissementNaissance", "r.IdAdresse")},
               r.Denomination, r.Siren, {Morale}
        FROM rcs.Dirigeant AS d
        INNER JOIN rcs.RepresentantNomme AS r ON r.IdDirigeant = d.Id
        LEFT JOIN ref.Civilite AS cv ON cv.Code = r.Civilite
        {JointuresPersonne("r", "DepartementNaissance", "PaysNaissance", "Nationalite")}
        {JointuresMorale("r", "FormeJuridique", "CodeGreffe")}
        WHERE d.IdDossier = @id AND d.EstSupprime = 0 AND r.EstSupprime = 0
        ORDER BY r.Ordre, r.Id
        """;

    private static readonly string RequeteConjoints = $"""
        SELECT m.Id, m.IdDossier, m.EstAdresseOccultee AS Occultee,
               {Personne("m", "Patronyme", "Prenoms", "NomUsage", "NULL", "DateNaissance", "m.NaissanceNonControlee", "LieuNaissance", "ArrondissementNaissance", "m.IdAdresse")}
        FROM rcs.SituationNommee AS m
        {JointuresPersonne("m", "DepartementNaissance", "PaysNaissance", "Nationalite")}
        WHERE m.Id IN {Dans("@ids")} OR m.IdDossier = @commercant
        ORDER BY m.Id
        """;

    // Ce qu'un etablissement et une branche d'activite ont en commun, aux memes noms.
    private static string Exploitation(string t, string origine, string exploitation) => $"""
        LEFT JOIN rcs.TypeOrigineFonds AS ofd ON ofd.Code = {t}.{origine}
        LEFT JOIN rcs.ModeExploitation AS mex ON mex.Code = {t}.{exploitation}
        """;

    private const string ColonnesExploitation = """
        ofd.CodeInfogreffe AS CodeOrigine, ofd.LibelleDeveloppe AS Origine,
               mex.CodeInfogreffe AS CodeExploitation, mex.LibelleDeveloppe AS Exploitation
        """;

    private static readonly string RequeteEtablissements = $"""
        SELECT et.Id AS Id, et.TypeAdresse AS TypeAdresse, et.Ordre AS Ordre, et.EstSupprime AS Supprime, et.NumeroInfogreffe,
               et.IdAdresse AS IdAdresse, et.DateDebut AS Debut, et.NomCommercial AS NomCommercial, et.Enseigne AS Enseigne,
               et.StatutLocal, et.Domiciliataire, et.SirenDomiciliataire, gd.CodeInfogreffe AS CodeGreffeDomiciliation, gd.Ville AS VilleDomiciliation,
               et.TexteOrigine AS TexteOrigine, et.TexteExploitation AS TexteExploitation, {Import.Etablissements.MutationDe("et")} AS IdMutation, {Import.Etablissements.LocationDe("et")} AS IdLocation,
               et.EstEnAttentePiece AS AttentePiece, {Import.Etablissements.NomDomaineDe("et")} AS NomDomaine, et.EstCommercial, et.Categorie, et.IdActionFermeture, et.EstAmbulant,
               et.NumeroEtranger, et.LieuEtranger, et.CodeRegistreEtranger,
               et.CodeGreffe AS Greffe, gr.CodeInfogreffe AS CodeGreffe, gr.Ville AS VilleGreffe,
               ac.Id AS IdActivite, ac.ActiviteDeclaree AS Activite, ac.EstAmbulante AS Ambulante, ac.EstSaisonniere AS Saisonniere,
               {ColonnesExploitation}
        FROM rcs.Etablissement AS et
        LEFT JOIN rcs.Activite AS ac ON {EtablissementsRcs.DeLEtablissement("ac", "et")}
        LEFT JOIN ref.Greffe AS gr ON gr.Code = et.CodeGreffe
        LEFT JOIN ref.Greffe AS gd ON gd.Code = et.GreffeDomiciliataire
        {Exploitation("et", "OrigineFonds", "ModeExploitation")}
        WHERE et.IdDossier = @id
        ORDER BY et.Id
        """;

    private static readonly string RequeteBranches = $"""
        SELECT b.Id AS Id, b.IdEtablissement AS IdEtablissement, b.Enseigne AS Enseigne, b.ActiviteDeclaree AS Activite,
               b.EstAmbulante AS Ambulante, b.EstSaisonniere AS Saisonniere, b.DateDebut AS Debut, b.EstEnAttentePiece AS AttentePiece,
               {ColonnesExploitation}
        FROM rcs.Etablissement AS et
        INNER JOIN rcs.Activite AS b ON b.IdEtablissement = et.Id AND b.Niveau = N'Branche'
        {Exploitation("b", "OrigineFonds", "ModeExploitation")}
        WHERE et.IdDossier = @id AND b.EstSupprimee = 0 AND ISNULL(b.TypeAdresse, '') <> 'NQ'
        ORDER BY b.Ordre, b.Id
        """;

    // La parution d'une mutation de fonds et celle d'une location-gerance, aux memes noms. Les mutations nommees par un etablissement
    // ou par une branche : chaque liste cherche par son index, puis UNION (voir PLUSIEURS LISTES, en tete).
    private static readonly string RequeteMutations = $"""
        SELECT m.Id AS Id, m.IdActivite AS IdBranche, m.IdEntourage AS IdEntourage, m.TexteActe AS TexteActe, j.R_JOURNALANN_DEVELOPPE_EDIT AS Journal,
               m.DateAnnonce AS Parution, m.LienAnnonces AS LienParution, m.DateSecondeAnnonce AS Parution2
        FROM (SELECT i.Id FROM {Dans("@ids")} AS i (Id)
              UNION SELECT b.Id FROM rcs.OrigineFonds AS b WHERE b.Nature = N'Mutation' AND b.IdActivite IN {Dans("@branches")}) AS k
        INNER JOIN rcs.OrigineFonds AS m ON m.Id = k.Id
        LEFT JOIN v2.JOURNAL_ANNONCES AS j ON j.R_JOURNALANN_VALEUR = m.JournalAnnonces
        WHERE m.Montant <> -1
        ORDER BY m.Id
        """;

    private static readonly string RequeteLocations = $"""
        SELECT l.Id AS Id, l.IdActivite AS IdBranche, l.IdEntourage AS IdEntourage, l.TexteActe AS TexteActe, j.R_JOURNALANN_DEVELOPPE_EDIT AS Journal,
               l.DateAnnonce AS Parution, l.LienAnnonces AS LienParution, l.DateSecondeAnnonce AS Parution2,
               l.DateEffet AS Effet, l.DateExpiration AS Expiration, l.EstTaciteReconduction AS Tacite, l.TexteDerogation AS Derogation
        FROM rcs.OrigineFonds AS l
        LEFT JOIN v2.JOURNAL_ANNONCES AS j ON j.R_JOURNALANN_VALEUR = l.JournalAnnonces
        WHERE l.Id IN {Dans("@ids")}
              OR l.Nature = N'LocationGerance' AND l.IdActivite IN {Dans("@branches")}
        ORDER BY l.Id
        """;

    // Propre : l'entourage est celui d'un etablissement ou d'une branche (vivant, et nomme) ; sinon celui que nomme une mutation ou une location.
    // Les trois listes cherchent chacune par son index (IX_Entourage_Etablissement, IX_Entourage_Activite, la cle), puis UNION (voir PLUSIEURS LISTES, en tete).
    private static readonly string RequeteEntourages = $"""
        SELECT e.Id, CASE WHEN e.IdActivite IS NULL THEN e.IdEtablissement END AS IdEtablissement, e.IdActivite AS IdBranche, e.Role AS Role,
               ro.CodeInfogreffe AS CodeRole, ro.LibelleDeveloppe AS LibelleRole, e.Texte AS Complement,
               ISNULL(cv.EstToujoursPersonnePhysique, 0) AS EstPhysique,
               CASE WHEN e.EstSupprime = 0 AND (ISNULL(CONVERT(varchar(30), e.Denomination), '') <> '' OR ISNULL(e.Patronyme, '') <> '' OR ISNULL(e.NomUsage, '') <> '')
                    THEN CONVERT(bit, 1) ELSE CONVERT(bit, 0) END AS Propre,
               {Personne("e", "Patronyme", "Prenoms", "NomUsage", "NULL", "DateNaissance", "NULL", "LieuNaissance",
                         "ArrondissementNaissance", "e.IdAdresse")},
               e.Denomination AS Denomination, e.Sigle AS Sigle, e.Siren AS Siren, e.NumeroEtranger AS NumeroEtranger,
               e.LieuEtranger AS LieuEtranger, e.CodeRegistreEtranger AS RegistreEtranger, {Morale}
        FROM (SELECT x.Id AS Id FROM rcs.EntourageNomme AS x WHERE x.IdActivite IS NULL AND x.IdEtablissement IN {Dans("@etablissements")}
              UNION SELECT x.Id FROM rcs.EntourageNomme AS x WHERE x.IdActivite IS NOT NULL AND x.IdActivite IN {Dans("@branches")}
              UNION SELECT i.Id FROM {Dans("@ids")} AS i (Id)) AS k
        INNER JOIN rcs.EntourageNomme AS e ON e.Id = k.Id
        LEFT JOIN rcs.RoleEntourage AS ro ON ro.Code = e.Role
        LEFT JOIN ref.Civilite AS cv ON cv.Code = e.Civilite
        {JointuresPersonne("e", "DepartementNaissance", "PaysNaissance", "Nationalite")}
        {JointuresMorale("e", "FormeJuridique", "CodeGreffe")}
        ORDER BY e.Ordre, e.Id
        """;

    private static readonly string RequeteConditions = $"""
        SELECT CASE WHEN c.IdActivite IS NULL THEN c.IdEtablissement END AS IdEtablissement, c.IdActivite AS IdBranche, c.Autorite, c.DateDelivrance, c.DateEcheance
        FROM rcs.ConditionExercice AS c
        WHERE c.IdActivite IS NULL AND c.IdEtablissement IN {Dans("@etablissements")}
              OR c.IdActivite IN {Dans("@branches")}
        ORDER BY c.Id
        """;

    private static readonly string RequeteTransferts = $"""
        SELECT v.IdAction AS EVNRC_ID_ACTRC, v.DateEffet AS EVNRC_DATE_EFFET FROM rcs.EvenementRegistre AS v
        WHERE v.IdAction IN {Dans("@ids")} AND UPPER(v.Texte) LIKE '%TRANSFERT%'
        ORDER BY v.Id
        """;

    private const string RequeteHorsRessort = """
        SELECT h.TypeRcs AS TypeRcs, h.EstSupprimee AS Supprime, h.IdAdresse AS IdAdresse, h.Activite AS Activite, h.NumeroEtranger AS NumeroEtranger, h.LieuRegistre AS LieuRegistre, h.CodeRegistreEtranger AS CodeRegistreEtranger,
               h.CodeGreffe AS Greffe, g.CodeInfogreffe AS CodeGreffe, g.Ville AS VilleGreffe,
               p.CodeInfogreffe AS CodePays, p.LibelleDeveloppe AS Pays, ISNULL(p.EstCee, 0) AS Europe
        FROM rcs.ImmatriculationExterieure AS h
        LEFT JOIN ref.Greffe AS g ON g.Code = h.CodeGreffe
        LEFT JOIN ref.Pays AS p ON p.Code = h.Pays
        WHERE h.IdDossier = @id
        ORDER BY h.Ordre, h.Id
        """;

    private const string RequeteMentions = """
        SELECT m.Ordre AS MNTOB_NUM_ORDRE, m.EstDiffusable AS MNTOB_DIFFUSABLE, m.DateMention AS MNTOB_DATE_MENTION, m.NumeroMention AS MNTOB_NUM_MENTION, c.AgregatInfogreffe AS TypeAgrege,
               m.Texte
        FROM rcs.Mention AS m
        LEFT JOIN rcs.TypeMention AS c ON c.Code = m.TypeMention
        WHERE m.IdDossier = @id AND NOT (m.EstDiffusable = 0 AND m.EstDiffusableHistorique = 0)
        ORDER BY m.Ordre, m.Id
        """;

    private const string RequeteDomaines = """
        SELECT n.Nom FROM rcs.NomDomaine AS n
        WHERE n.IdDossier = @id AND n.IdEtablissement IS NULL AND ISNULL(n.Etat, '') <> 'Supprime'
        ORDER BY n.Nom
        """;

    private const string RequetePatrimoines = """
        SELECT a.Ordre AS Ordre, a.Denomination AS Denomination, a.Objet AS Objet, a.ClotureExercice AS ClotureExercice, a.DateRenoncement AS DateRenoncement, a.IdAdresse AS IdAdresse
        FROM rcs.PatrimoineAffecte AS a WHERE a.IdDossier = @id ORDER BY a.DateDepotInitial, a.Id
        """;

    private const string RequeteCloture = """
        SELECT MAX(x.DateCloture) AS Cloture FROM rcs.Exercice AS x WHERE x.IdDossier = @id AND x.TypeExercice = '1'
        """;

    private static readonly string RequeteAdresses = $"""
        SELECT a.Id, a.TypeSpecial, a.ValeurSpecial, a.PreAdresse, a.NumeroVoie, a.ComplementNumero, COALESCE(tv.Libelle, a.TypeVoie) AS Voie, a.NomVoie,
               a.BoitePostale, a.SuiteAdresse, a.CodePostal, a.Localite, a.Cedex, a.Pays, py.Libelle AS LibellePays,
               py.CodeInfogreffe AS CodePaysKbis, py.LibelleDeveloppe AS PaysKbis
        FROM rcs.Adresse AS a
        LEFT JOIN ref.TypeVoie AS tv ON tv.Code = a.TypeVoie
        LEFT JOIN ref.Pays AS py ON py.Code = a.Pays
        WHERE a.Id IN {Dans("@ids")}
        """;

    private const string RequeteCommunes = """
        SELECT c.Nom AS Nom, c.NomMinuscule AS NomMinuscule, c.Departement AS Departement, c.CodePostal AS CodePostal
        FROM ref.Commune AS c WHERE c.Nom IN (SELECT x.value FROM STRING_SPLIT(@noms, '|') AS x)
        ORDER BY CASE WHEN c.EstPerime = 0 THEN 1 ELSE 2 END, c.Id
        """;

    /// <summary>Les tables de l'extrait du dossier <paramref name="dossier"/> (la ligne de LectureDossier.cs).</summary>
    public static async Task<TablesExtrait> LireAsync(SqlConnection baseGreffe, string greffe, Rangee dossier, CancellationToken ct)
    {
        var id = dossier.N("Id")!.Value;
        var type = dossier.T("TypeRcs");
        var type1 = type == "AC" || type.EndsWith('1');
        var inscritMoral = dossier.N("IdInscritMoral");
        var inscritPhysique = inscritMoral is null ? dossier.N("IdInscritPhysique") : null;
        Task<List<Rangee>> Lire(string sql, params SqlParameter[] p) => Rangee.ToutesAsync(baseGreffe, sql, ct, p);
        Task<List<Rangee>> DuDossier(string sql) => Lire(sql, new SqlParameter("@id", id));
        static SqlParameter Liste(string nom, IEnumerable<int?> ids) => new(nom, string.Join(',', ids.OfType<int>().Distinct()));

        var etablissements = await DuDossier(RequeteEtablissements);
        var dirigeants = inscritMoral is not null && type1 ? await DuDossier(RequeteDirigeants) : [];
        var representants = dirigeants.Any(d => !d.B("EstPhysique")) ? await DuDossier(RequeteRepresentants) : [];
        var conjoint = type1 && (dossier.B("EstConjointCollaborateur") || dossier.B("EstConjointSalarie")) ? inscritPhysique : null;
        var conjoints = conjoint is not null || dirigeants.Any(d => d.N("IdConjoint") is not null)
            ? await Lire(RequeteConjoints, Liste("@ids", dirigeants.Select(d => d.N("IdConjoint"))), new SqlParameter("@commercant", conjoint is null ? -1 : id)) : [];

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
        var fins = etablissements.Select(e => e.N("IdActionFermeture")).Where(f => f is not null).ToList();

        var horsRessort = await DuDossier(RequeteHorsRessort);
        var patrimoines = inscritPhysique is null ? [] : await DuDossier(RequetePatrimoines);
        // Le conjoint d'un dirigeant occulte l'est aussi : son domicile est le meme, et RIG v2 ne le tait que s'il peut les comparer.
        var conjointsOccultes = dirigeants.Where(d => d.B("Occultee")).Select(d => d.N("IdConjoint")).ToHashSet();
        var adressables = etablissements.Concat(horsRessort).Concat(patrimoines).Concat(entourages).Append(dossier)
            .Concat(Adressables(dirigeants)).Concat(Adressables(representants)).Concat(Adressables(conjoints).Where(c => !conjointsOccultes.Contains(c.N("Id"))));
        var adresses = (await Lire(RequeteAdresses, Liste("@ids", adressables.Select(r => r.N("IdAdresse"))))).ToDictionary(a => a.N("Id")!.Value);

        var noms = adresses.Values.Select(a => Ville(a)).Concat(new[] { dossier }.Concat(dirigeants).Concat(representants).Concat(conjoints).Concat(entourages).Select(p => p.T("LieuNaissance")))
            .Where(n => n.Length > 0).Select(NomDeCommune).Distinct(StringComparer.OrdinalIgnoreCase);
        return new TablesExtrait
        {
            Dossier = dossier, Greffe = (await Lire(RequeteGreffe, new SqlParameter("@greffe", greffe))).FirstOrDefault() ?? Rangee.Vide,
            Etablissements = etablissements, Dirigeants = dirigeants, Representants = representants, Conjoints = conjoints, Branches = branches, Mutations = mutations,
            Locations = locations, Entourages = entourages, Conditions = conditions, HorsRessort = horsRessort, Patrimoines = patrimoines, Adresses = adresses,
            Transferts = fins.Count > 0 ? await Lire(RequeteTransferts, Liste("@ids", fins)) : [], Mentions = await DuDossier(RequeteMentions),
            Domaines = inscritMoral is null ? [] : await DuDossier(RequeteDomaines),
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
