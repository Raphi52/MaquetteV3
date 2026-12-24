using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Une ligne lue pour le Kbis XML, sans rien y retoucher : les blancs d'une saisie partent chez Infogreffe comme RIG v2 les envoie.</summary>
internal sealed class LigneKbis(Dictionary<string, object> colonnes)
{
    public string T(string c) => colonnes.TryGetValue(c, out var v) ? v as string ?? Convert.ToString(v, CultureInfo.InvariantCulture)! : "";
    /// <summary>DBString.ValeurNullable : un texte vide ne s'ecrit pas.</summary>
    public string? Plein(string c) => T(c) is { Length: > 0 } v ? v : null;
    public DateTime? D(string c) => colonnes.GetValueOrDefault(c) as DateTime?;
    public bool B(string c) => colonnes.GetValueOrDefault(c) is true;
    public int? N(string c) => colonnes.TryGetValue(c, out var v) ? Convert.ToInt32(v, CultureInfo.InvariantCulture) : null;
    public decimal? M(string c) => colonnes.TryGetValue(c, out var v) ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : null;

    public static async Task<List<LigneKbis>> LireAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 120 };
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var lues = new List<LigneKbis>();
        while (await r.ReadAsync(ct))
            lues.Add(new LigneKbis(Enumerable.Range(0, r.FieldCount).Where(i => !r.IsDBNull(i)).ToDictionary(r.GetName, r.GetValue, StringComparer.Ordinal)));
        return lues;
    }
}

/// <summary>Un code d'une liste, comme Infogreffe le recoit : TableRef\*.cs, proprietes CodeKBisXml et LibelleKBisXml. <paramref name="Plus"/> : la donnee propre a la liste.</summary>
internal sealed record CodeKbis(string Code, string Infogreffe, string Libelle, LigneKbis Plus);

/// <summary>Les listes de codes du Kbis XML, lues une fois pour tous les dossiers d'un passage.</summary>
internal sealed class ListesKbis
{
    private readonly Dictionary<string, Dictionary<string, CodeKbis>> listes = [];
    private ILookup<string, LigneKbis> communes = Array.Empty<LigneKbis>().ToLookup(_ => "");
    private Dictionary<string, LigneKbis> communesParInsee = [];

    /// <summary>Le greffe qui tient les adresses de la base (INFO_GREFFE.CODE_GREFFE_POURADRESSE).</summary>
    public string Ressort { get; private set; } = "";

    public CodeKbis? this[string liste, string code] => code.Length == 0 ? null : listes[liste].GetValueOrDefault(code.TrimEnd());

    private static readonly (string Nom, string Sql)[] Requetes =
    [
        ("Pays", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleDeveloppe AS Libelle, EstCee FROM ref.Pays"),
        ("Nationalite", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleMajuscule AS Libelle FROM ref.Nationalite"),
        ("Civilite", "SELECT Code, CodeInfogreffe AS Infogreffe, EstToujoursPersonnePhysique, EstToujoursPersonneMorale, EstSexeMasculin, EstSexeFeminin FROM ref.Civilite"),
        ("Forme", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleDeveloppe AS Libelle, TypeBeneficiaire, SiegeEtranger FROM ref.FormeJuridique"),
        ("Greffe", "SELECT g.Code, g.CodeInfogreffe AS Infogreffe, g.Ville AS Libelle, t.NomTribunalMinuscule AS Tribunal FROM ref.Greffe AS g LEFT JOIN ref.TypeGreffe AS t ON t.Code = g.TypeGreffe"),
        ("Voie", "SELECT Code, Libelle FROM ref.TypeVoie"),
        ("Departement", "SELECT Code, Code AS Infogreffe FROM ref.Departement"),
        ("Monnaie", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleMajuscule AS Libelle FROM ref.Monnaie"),
        ("Naf", "SELECT Code, Code AS Infogreffe, LibelleDeveloppe AS Libelle FROM ref.CodeNaf"),
        ("Ape", "SELECT Code, Code AS Infogreffe, LibelleDeveloppe AS Libelle FROM ref.CodeApe"),
        ("Fonction", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleDeveloppe AS Libelle FROM rcs.FonctionDirigeant"),
        ("Duree", "SELECT Code, LibelleDeveloppe AS Libelle FROM rcs.DureeSociete"),
        ("Mention", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleDeveloppe AS Libelle, AgregatInfogreffe FROM rcs.TypeMention"),
        ("Evenement", "SELECT Code, CodeInfogreffe AS Infogreffe, LibelleDeveloppe AS Libelle, DecisionInfogreffe, ActivitesCompatibles FROM rcs.TypeEvenementRegistre"),
        ("Acte", "SELECT Code, CodeInfogreffe AS Infogreffe, EstConfidentielRne FROM rcs.TypeActe"),
        ("Depot", "SELECT Code, EstComptesAnnuels FROM rcs.CategorieDepot"),
        ("Divergence", "SELECT Code, Code AS Infogreffe, Libelle FROM rcs.TypeDivergence"),
        ("Origine", "SELECT R_ORIGINEFON_VALEUR AS Code, R_ORIGINEFON_INFOGREFFE AS Infogreffe, R_ORIGINEFON_DEVELOPPE_EDIT AS Libelle FROM v2.ORIGINE_FONDS"),
        ("Exploitation", "SELECT R_MODEEXPLOI_VALEUR AS Code, R_MODEEXPLOI_INFOGREFFE AS Infogreffe, R_MODEEXPLOI_DEVELOPPE_EDIT AS Libelle FROM v2.MODE_EXPLOITATION"),
        ("Role", "SELECT R_ROLEENTOUR_VALEUR AS Code, R_ROLEENTOUR_INFOGREFFE AS Infogreffe, R_ROLEENTOUR_DEVELOPPE_EDIT AS Libelle FROM v2.ROLE_ENTOURAGE"),
        ("Journal", "SELECT R_JOURNALANN_VALEUR AS Code, R_JOURNALANN_DEVELOPPE_EDIT AS Libelle FROM v2.JOURNAL_ANNONCES"),
        ("Fermeture", "SELECT R_DESTINATIO_VALEUR AS Code, R_DESTINATIO_INFOGREFFE AS Infogreffe, R_DESTINATIO_INFOGREFFE_LIB AS Libelle FROM v2.DESTINATION_ETBLS_CFE"),
        ("Arrivee", "SELECT R_MODEARRIVE_VALEUR AS Code, R_MODEARRIVE_INFOGREFFE AS Infogreffe FROM v2.MODE_ARRIVEE"),
        ("Registre", "SELECT R_TYPEREGIST_VALEUR AS Code, R_TYPEREGIST_INFOGREFFE AS Infogreffe FROM v2.TYPE_REGISTRE"),
    ];

    public static async Task<ListesKbis> LireAsync(SqlConnection cn, CancellationToken ct)
    {
        var lues = new ListesKbis();
        foreach (var (nom, sql) in Requetes)
        {
            var codes = new Dictionary<string, CodeKbis>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in await LigneKbis.LireAsync(cn, null, sql, ct)) codes.TryAdd(l.T("Code").TrimEnd(), new CodeKbis(l.T("Code"), l.T("Infogreffe"), l.T("Libelle"), l));
            lues.listes[nom] = codes;
        }
        var toutes = await LigneKbis.LireAsync(cn, null, "SELECT Nom, NomMinuscule, CodePostal, CodeInsee, CodeGreffe, Departement FROM ref.Commune ORDER BY CASE WHEN EstPerime = 0 THEN 1 ELSE 2 END, Id", ct);
        lues.communes = toutes.ToLookup(c => c.T("Nom").TrimEnd(), StringComparer.OrdinalIgnoreCase);
        lues.communesParInsee = toutes.GroupBy(c => c.T("CodeInsee")).ToDictionary(g => g.Key, g => g.First());
        lues.Ressort = (await LigneKbis.LireAsync(cn, null, "SELECT TOP (1) CodeGreffePourAdresse FROM ref.InformationGreffe", ct)).FirstOrDefault()?.T("CodeGreffePourAdresse") ?? "";
        return lues;
    }

    /// <summary>TYPE_GREFFE.GetTypeGreffeByCodeGreffe : « Tribunal de Commerce », sauf la ou la justice a un autre nom.</summary>
    public string Tribunal(string greffe) => this["Greffe", greffe]?.Plus.Plein("Tribunal") ?? "Tribunal de Commerce";

    public LigneKbis? CommuneParInsee(string insee) => communesParInsee.GetValueOrDefault(insee);

    /// <summary>COMMUNE.GetCommuneMin : le nom en minuscules accentuees, dans son departement ou celui de son code postal ; a defaut, une majuscule a chaque mot.</summary>
    public string NomMinuscule(string nom, string departement, string codePostal)
    {
        if (nom.Length == 0) return "";
        var (dpt, cp) = (departement.Trim(), codePostal.Trim());
        cp = cp.Length >= 3 && cp[..2] is "97" or "98" ? cp[..3] : cp.Length >= 2 ? cp[..2] : cp;
        var trouvee = communes[EcransMain.LectureExtraitKbis.NomDeCommune(nom).TrimEnd()]
            .FirstOrDefault(c => dpt.Length > 0 ? c.T("Departement").TrimEnd() == dpt : c.T("CodePostal").StartsWith(cp, StringComparison.Ordinal));
        return trouvee?.T("NomMinuscule") ?? EcransMain.ComposeurExtraitKbis.Majuscules(nom);
    }

    /// <summary>COMMUNE.GetCOMMUNE(nom, pays, departement, arrondissement) : le code INSEE d'une commune de naissance ; null hors de France ou si le nom est ambigu.</summary>
    public string? InseeNaissance(string nom, string pays, string departement, string arrondissement)
    {
        if (nom.Length == 0 || pays is not ("FRA" or "")) return null;
        nom = SansAccent(nom.Replace('-', ' ').Replace('\'', ' ').Trim());
        nom = nom.StartsWith("ST ", StringComparison.Ordinal) ? "SAINT " + nom[3..] : nom.StartsWith("STE ", StringComparison.Ordinal) ? "SAINTE " + nom[4..] : nom;
        var maximum = 0;
        foreach (var (ville, combien) in new[] { ("PARIS", 20), ("LYON", 9), ("MARSEILLE", 16) })
        {
            if (nom.Length > ville.Length + 1 && nom.StartsWith(ville + " ", StringComparison.OrdinalIgnoreCase) && char.IsAsciiDigit(nom[ville.Length + 1])) (arrondissement, nom) = (nom[(ville.Length + 1)..].Trim(), ville);
            if (nom.Equals(ville, StringComparison.OrdinalIgnoreCase)) maximum = combien;
        }
        var ardt = "";
        if (maximum > 0)
        {
            var chiffres = new string([.. arrondissement.SkipWhile(c => !char.IsAsciiDigit(c)).TakeWhile(char.IsAsciiDigit)]);
            ardt = chiffres.Length == 0 || !int.TryParse(chiffres, out var n) || n == 0 || n > maximum ? "01" : chiffres.PadLeft(2, '0');
        }
        if (string.IsNullOrWhiteSpace(departement)) return communes[nom].ToList() is [var seule] ? seule.Plein("CodeInsee") : null;
        return communes[nom].FirstOrDefault(c => c.T(departement.Length == 2 ? "CodeInsee" : "CodePostal").StartsWith(departement, StringComparison.OrdinalIgnoreCase)
            && (ardt.Length == 0 || c.T("CodePostal").TrimEnd().EndsWith(ardt, StringComparison.Ordinal)))?.Plein("CodeInsee");
    }

    private static string SansAccent(string nom)
        => new([.. nom.Replace("œ", "oe").Replace("Œ", "oe").Normalize(System.Text.NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)]);
}

/// <summary>Les lignes d'un dossier dont son Kbis XML complet est fait (KbisXml.cs), chaque collection avec le filtre et l'ordre de RIG v2 (DossierRCS.cs:1000-1420).</summary>
internal sealed partial class DossierKbis
{
    public required LigneKbis Dossier { get; init; }
    public LigneKbis? Morale { get; init; }
    public LigneKbis? Physique { get; init; }
    public LigneKbis? Activite { get; init; }
    public List<LigneKbis> Etablissements { get; init; } = [];
    public List<LigneKbis> Activites { get; init; } = [];
    public List<LigneKbis> Branches { get; init; } = [];
    public List<LigneKbis> Mutations { get; init; } = [];
    public List<LigneKbis> Locations { get; init; } = [];
    public List<LigneKbis> Entourages { get; init; } = [];
    public List<LigneKbis> Conditions { get; init; } = [];
    public List<LigneKbis> HorsRessort { get; init; } = [];
    public List<LigneKbis> Dirigeants { get; init; } = [];
    public List<LigneKbis> Representants { get; init; } = [];
    public List<LigneKbis> Situations { get; init; } = [];
    public List<LigneKbis> Domaines { get; init; } = [];
    public List<LigneKbis> Patrimoines { get; init; } = [];
    public List<LigneKbis> Beneficiaires { get; init; } = [];
    public List<LigneKbis> Mentions { get; init; } = [];
    public List<LigneKbis> Actions { get; init; } = [];
    public List<LigneKbis> Evenements { get; init; } = [];
    public List<LigneKbis> Depots { get; init; } = [];
    public List<LigneKbis> Actes { get; init; } = [];
    public List<LigneKbis> Exercices { get; init; } = [];
    public List<LigneKbis> Divergences { get; init; } = [];
    public List<LigneKbis> Signalements { get; init; } = [];
    public required IReadOnlyDictionary<int, LigneKbis> Adresses { get; init; }

    private const string Dans = "(SELECT CONVERT(int, NULLIF(x.value, '')) FROM STRING_SPLIT(@ids, ',') AS x)", DuDossier = "SELECT e.ETBLS_ID_ETBLS FROM v2.ETABLISSEMENT AS e WHERE e.ETBLS_ID_DSRCS = @id",
        DesBranches = "SELECT b.BRACT_ID_ANACT FROM v2.BRANCHE_ACTIVITE AS b JOIN v2.ETABLISSEMENT AS e ON e.ETBLS_ID_ETBLS = b.BRACT_ID_ETBLS WHERE e.ETBLS_ID_DSRCS = @id",
        DesActions = "SELECT a.Id FROM rcs.Action AS a WHERE a.IdDossier = @id", DesDepots = "SELECT a.IdDepot FROM rcs.Action AS a WHERE a.IdDossier = @id AND a.IdDepot IS NOT NULL";

    private const string ColonnesAdresse = "Id, PreAdresse, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, BoitePostale, SuiteAdresse, CodePostal, Localite, Cedex, Pays, CodeInsee";

    /// <summary>Les colonnes d'une mutation de fonds et d'une location-gerance, aux memes noms.</summary>
    private static string Fonds(string prefixe, string cle, string plus) => $"""
        SELECT f.{prefixe}_{cle} AS Id, f.{prefixe}_ID_ANACT AS IdBranche, f.{prefixe}_ID_ENTRG AS IdEntourage, f.{prefixe}_TEXTE_ACTE AS TexteActe, f.{prefixe}_JOURNAL_ANNONCES AS Journal,
               f.{prefixe}_DATE_JAL_1 AS Parution, f.{prefixe}_LIEN_DATES_JAL AS Lien, f.{prefixe}_DATE_JAL_2 AS Seconde, {plus}
        """;

    public static async Task<DossierKbis?> LireAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        Task<List<LigneKbis>> Lire(string sql, IEnumerable<int?>? ids = null)
            => LigneKbis.LireAsync(cn, null, sql, ct, ids is null ? [("@id", id)] : [("@id", id), ("@ids", string.Join(',', ids.OfType<int>().Distinct()))]);
        if ((await Lire("""
            SELECT Id, TypeRcs, NumeroGestion, NumeroAnterieur, Siren, EstSirenProvisoire, DateImmatriculation, DatePremiereImmatriculation, DateRadiation, DateCessation, DateDebutActivite,
                   EstSansActivite, EstAutoEntrepreneur, EstEirl, Euid FROM rcs.Dossier WHERE Id = @id AND Genre = N'Rcs'
            """)).FirstOrDefault() is not { } dossier) return null;
        var type = dossier.T("TypeRcs");
        var type1 = type == "AC" || type.EndsWith('1');
        var morale = (await Lire("""
            SELECT m.IdInscrit, m.Denomination, m.Sigle, m.FormeJuridique, m.EstAssocieUnique, m.EstSansDuree, m.DureeSociete, m.DateExpiration, m.ClotureStatutaire, m.DateDissolution, m.EstSansDirigeant,
                   m.EstEconomieSociale, m.EstMission, m.DateEffetMission, m.EstCapitalVariable, m.MontantCapital, m.MonnaieCapital, m.CapitalMinimum, d.DateAgrement
            FROM rcs.InscritMoral AS m JOIN rcs.DossierMorale AS d ON d.IdDossier = m.IdDossier WHERE m.IdDossier = @id
            """)).FirstOrDefault();
        var physique = morale is not null ? null : (await Lire("""
            SELECT Patronyme, Prenoms, NomUsage, Pseudonyme, PrenomPseudonyme, DateNaissance, NaissanceNonControlee AS AnneeNaissance, LieuNaissance, DepartementNaissance AS Departement,
                   ArrondissementNaissance AS Arrondissement, PaysNaissance AS PaysNaissance, PaysNaissance AS PaysCommune, Nationalite, Civilite, IdAdresseDomicile AS IdAdresse, EstForain, EstConjointCollaborateur,
                   EstConjointSalarie FROM rcs.InscritPhysique WHERE IdDossier = @id
            """)).FirstOrDefault();

        var etablissements = await Lire("""
            SELECT ETBLS_ID_ETBLS AS Id, ETBLS_TYPE_ADRESSE AS TypeAdresse, ETBLS_NUM_ORDRE AS Ordre, ETBLS_SUPPRIME AS Supprime, ETBLS_NUM_INFOGREFFE AS Numero, ETBLS_CODE_GREFFE AS Greffe,
                   ETBLS_ID_ADRBS AS IdAdresse, ETBLS_ID_ACTVT AS IdActivite, ETBLS_NIC AS Nic, ETBLS_DATE_DEBUT AS Debut, ETBLS_SUPPRIM_DATE_FIN AS Fin, ETBLS_DESTINATION_ETBLS_CFE AS MotifFermeture,
                   ETBLS_NOM_COMMERCIAL AS NomCommercial, ETBLS_ENSEIGNE AS Enseigne, ETBLS_STATUT_LOCAL AS StatutLocal, ETBLS_DOMICILIATAIRE AS Domiciliataire, ETBLS_SIREN_DOMICI AS SirenDomiciliataire,
                   ETBLS_CODE_GREFFE_2 AS GreffeDomiciliataire, ETBLS_ORIGINE_FONDS AS Origine, ETBLS_TEXTE_ORIGINE AS TexteOrigine, ETBLS_MODE_EXPLOITATION AS Exploitation,
                   ETBLS_TEXTE_EXPLOITATION AS TexteExploitation, ETBLS_ID_MTFND AS IdMutation, ETBLS_ID_LOI56 AS IdLocation, ETBLS_ATTENTE_PIECE AS AttentePiece, ETBLS_NOM_DOMAINE AS NomDomaine,
                   ETBLS_COMMERCIAL AS EstCommercial, ETBLS_CATEGORIE_ETBLS_CFE AS Categorie, ETBLS_ID_ACTRC AS IdAction, ETBLS_ID_ACTRC_FIN AS IdActionFin, ETBLS_AMBULANT AS EstAmbulant,
                   ETBLS_NUM_GESTION AS NumeroGestion, ETBLS_NUM_ETRANGER AS NumeroEtranger, ETBLS_LIEU_ETRANGER AS LieuEtranger, ETBLS_CODE_REGISTRE_BRIS AS RegistreEtranger, ETBLS_EUID AS Euid,
                   ETBLS_LIBELLE_REGISTRE_BRIS AS LibelleRegistre, ETBLS_CODE_LANGUE_REGISTRE_BRIS AS LangueRegistre, ETBLS_LIBELLE_DENO_BRIS AS LibelleDenomination,
                   ETBLS_CODE_LANGUE_DENO_BRIS AS LangueDenomination, ETBLS_FORM_JURIDIQUE_UTI_BRIS AS FormeBris
            FROM v2.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @id ORDER BY ETBLS_NUM_ORDRE, ETBLS_TYPE_ADRESSE DESC
            """);
        var branches = await Lire("""
            SELECT b.BRACT_ID_ANACT AS Id, b.BRACT_ID_ETBLS AS IdEtablissement, b.BRACT_ENSEIGNE AS Enseigne, b.BRACT_PARTIE_ACTIVITE AS Activite, b.BRACT_ACTIVITE_AMBULANTE AS Ambulante,
                   b.BRACT_SAISONNIERE AS Saisonniere, b.BRACT_PERMANENTE AS Permanente, b.BRACT_DATE_DEBUT AS Debut, b.BRACT_ATTENTE_PIECE AS AttentePiece, b.BRACT_ORIGINE_FONDS AS Origine,
                   b.BRACT_MODE_EXPLOITATION AS Exploitation
            FROM v2.BRANCHE_ACTIVITE AS b JOIN v2.ETABLISSEMENT AS e ON e.ETBLS_ID_ETBLS = b.BRACT_ID_ETBLS
            WHERE e.ETBLS_ID_DSRCS = @id AND b.BRACT_SUPPRIME = 0 AND ISNULL(b.BRACT_TYPE_ADRESSE, '') <> 'NQ' ORDER BY b.BRACT_NUM_ORDRE
            """);
        var mutations = await Lire($"{Fonds("MTFND", "ID_MTFND", "f.MTFND_ELECTION_DOMICILE AS Election")} FROM v2.MUTATION_FONDS AS f WHERE f.MTFND_MONTANT <> -1 AND f.MTFND_ID_MTFND IN {Dans} " +
            $"UNION ALL {Fonds("MTFND", "ID_MTFND", "f.MTFND_ELECTION_DOMICILE AS Election")} FROM v2.MUTATION_FONDS AS f WHERE f.MTFND_MONTANT <> -1 AND f.MTFND_ID_ANACT IS NOT NULL AND f.MTFND_ID_ANACT IN ({DesBranches})",
            etablissements.Select(e => e.N("IdMutation")));
        const string bail = "f.LOI56_DATE_EFFET AS Effet, f.LOI56_DATE_EXPIRATION AS Expiration, f.LOI56_TACITE_RECONDUC AS Tacite, f.LOI56_TEXTE_DEROGATION AS Derogation";
        var locations = await Lire($"{Fonds("LOI56", "ID_LOI56", bail)} FROM v2.LOI_1956 AS f WHERE f.LOI56_ID_LOI56 IN {Dans} UNION ALL {Fonds("LOI56", "ID_LOI56", bail)} FROM v2.LOI_1956 AS f WHERE f.LOI56_ID_ANACT IN ({DesBranches})",
            etablissements.Select(e => e.N("IdLocation")));
        // Propre : celui d'un etablissement ou d'une branche, vivant et nomme ; Bris : celui d'une transformation transfrontaliere (MentionObservation._LoadEntourages).
        var entourages = await Lire($"""
            SELECT e.ENTRG_ID_ENTRG AS Id, e.ENTRG_ID_ETBLS AS IdEtablissement, e.ENTRG_ID_ANACT AS IdBranche, e.ENTRG_ROLE_ENTOURAGE AS Role, e.ENTRG_CIVILITE AS Civilite, e.ENTRG_PATRONYME AS Patronyme,
                   e.ENTRG_PRENOMS AS Prenoms, e.ENTRG_NOM_USAGE AS NomUsage, e.ENTRG_DATE_NAISSANCE AS DateNaissance, e.ENTRG_LIEU_NAISSANCE AS LieuNaissance, e.ENTRG_DEPARTEMENT_NAISS AS Departement,
                   e.ENTRG_ARROND_NAISSANCE AS Arrondissement, e.ENTRG_PAYS AS PaysNaissance, e.ENTRG_PAYS AS PaysCommune, e.ENTRG_NATIONALITE AS Nationalite, e.ENTRG_ID_ADRBS AS IdAdresse,
                   e.ENTRG_DENOMINATION AS Denomination, e.ENTRG_SIGLE AS Sigle, e.ENTRG_FORME_JURIDIQUE_UTI AS FormeJuridique, e.ENTRG_NUM_SIREN AS Siren, e.ENTRG_CODE_GREFFE AS Greffe,
                   e.ENTRG_NUM_ETRANGER AS NumeroEtranger, e.ENTRG_LIEU_ETRANGER AS LieuEtranger, e.ENTRG_CODE_REGISTRE_BRIS AS RegistreEtranger, e.ENTRG_EUID AS Euid,
                   e.ENTRG_LIBELLE_REGISTRE_BRIS AS LibelleRegistre, e.ENTRG_CODE_LANGUE_REGISTRE_BRIS AS LangueRegistre, e.ENTRG_LIBELLE_DENO_BRIS AS LibelleDenomination,
                   e.ENTRG_CODE_LANGUE_DENO_BRIS AS LangueDenomination, e.ENTRG_FORM_JURIDIQUE_UTI_BRIS AS FormeBris, e.ENTRG_TEXTE_ENTOURAGE AS Complement, e.ENTRG_SENS_DATE_ENTOURAGE AS SensDate,
                   e.ENTRG_DATE_ENTOURAGE AS DateEntourage,
                   CONVERT(bit, CASE WHEN e.ENTRG_SUPPRIME = 0 AND (ISNULL(CONVERT(varchar(30), e.ENTRG_DENOMINATION), '') <> '' OR ISNULL(e.ENTRG_PATRONYME, '') <> '' OR ISNULL(e.ENTRG_NOM_USAGE, '') <> '') THEN 1 ELSE 0 END) AS Propre,
                   CONVERT(bit, CASE WHEN e.ENTRG_SUPPRIME = 0 AND e.ENTRG_ROLE_ENTOURAGE = 'FU' AND (e.ENTRG_ID_INSPM = @inscrit OR e.ENTRG_ID_ETBLS IN (SELECT x.ETBLS_ID_ETBLS FROM v2.ETABLISSEMENT AS x
                       WHERE x.ETBLS_ID_DSRCS = @id AND x.ETBLS_TYPE_ADRESSE IN ('EPM', 'AEPM'))) THEN 1 ELSE 0 END) AS Bris
            FROM (SELECT x.ENTRG_ID_ENTRG AS Id FROM v2.ENTOURAGE AS x WHERE x.ENTRG_ID_ETBLS IS NOT NULL AND x.ENTRG_ID_ETBLS IN ({DuDossier})
                  UNION SELECT x.ENTRG_ID_ENTRG FROM v2.ENTOURAGE AS x WHERE x.ENTRG_ID_ANACT IS NOT NULL AND x.ENTRG_ID_ANACT IN ({DesBranches})
                  UNION SELECT x.ENTRG_ID_ENTRG FROM v2.ENTOURAGE AS x WHERE x.ENTRG_ID_INSPM IS NOT NULL AND x.ENTRG_ID_INSPM = @inscrit
                  UNION SELECT i.Id FROM {Dans} AS i (Id)) AS k
            JOIN v2.ENTOURAGE AS e ON e.ENTRG_ID_ENTRG = k.Id ORDER BY e.ENTRG_NUM_ORDRE
            """.Replace("@inscrit", (morale?.N("IdInscrit") ?? -1).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal), mutations.Concat(locations).Select(m => m.N("IdEntourage")));
        var horsRessort = await Lire("""
            SELECT HRRSS_NUM_INFOGREFFE AS Numero, HRRSS_TYPE_RCS AS TypeRcs, HRRSS_SUPPRIME AS Supprime, HRRSS_ID_ADRBS AS IdAdresse, HRRSS_CODE_GREFFE AS Greffe, HRRSS_PAYS AS Pays, HRRSS_ACTIVITE AS Activite,
                   HRRSS_NUM_ETRANGER AS NumeroEtranger, HRRSS_LIEU_REGISTRE AS LieuRegistre, HRRSS_CODE_REGISTRE_BRIS AS RegistreEtranger, HRRSS_EUID AS Euid, HRRSS_LIBELLE_REGISTRE_BRIS AS LibelleRegistre,
                   HRRSS_CODE_LANGUE_REGISTRE_BRIS AS LangueRegistre, HRRSS_LIBELLE_DENO_BRIS AS LibelleDenomination, HRRSS_CODE_LANGUE_DENO_BRIS AS LangueDenomination
            FROM v2.HORS_RESSORT WHERE HRRSS_ID_DSRCS = @id ORDER BY HRRSS_NUM_ORDRE
            """);
        const string etatCivil = "Patronyme, Prenoms, NomUsage, DateNaissance, LieuNaissance, DepartementNaissance AS Departement, PaysNaissance, Nationalite, Civilite, IdAdresse";
        var dirigeants = !type1 ? [] : await Lire($"""
            SELECT Id, Ordre, NumeroInfogreffe AS Numero, IdAction, EstPhysique, EstSupprime, EstAdresseOccultee, Fonction, DateEntree, DateFin, EngagementSociete, TypeConjoint, IdSituationMatrimoniale,
                   TexteRepresentation, ArrondissementNaissance AS Arrondissement, PaysNaissance AS PaysCommune, NaissanceNonControlee AS AnneeNaissance, Pseudonyme, PrenomPseudonyme, Denomination, Sigle,
                   FormeJuridique, EstAssocieUnique, Siren, CodeGreffe AS Greffe, {etatCivil}
            FROM rcs.DirigeantNomme WHERE IdDossier = @id ORDER BY Ordre
            """);
        var representants = dirigeants.Count == 0 ? [] : await Lire($"""
            SELECT Id, IdDirigeant, EstAdresseOccultee, ArrondissementNaissance AS Arrondissement, PaysNaissance AS PaysCommune, Denomination, FormeJuridique, Siren, CodeGreffe AS Greffe, {etatCivil}
            FROM rcs.RepresentantNomme WHERE EstSupprime = 0 AND IdDirigeant IN (SELECT g.Id FROM rcs.Dirigeant AS g WHERE g.IdDossier = @id) ORDER BY Ordre
            """);
        var situations = await Lire($"""
            SELECT Id, IdDossier, EstAdresseOccultee, ArrondissementNaissance AS Arrondissement, PaysSituation AS PaysCommune, NaissanceNonControlee AS AnneeNaissance, {etatCivil}
            FROM rcs.SituationNommee WHERE IdDossier = @id OR Id IN {Dans} ORDER BY Id
            """, dirigeants.Select(d => d.N("IdSituationMatrimoniale")));
        var beneficiaires = !type1 ? [] : await Lire($"""
            SELECT Id, DateEffet, NaissanceNonControlee AS AnneeNaissance, PaysNaissance AS PaysCommune, PartCapital, PartVotes, CapitalDirect, CapitalDirectPlein, CapitalDirectNu, CapitalIndivision,
                   CapitalIndivisionPlein, CapitalIndivisionNu, CapitalSociete, CapitalSocietePlein, CapitalSocieteNu, VotesDirect, VotesDirectPlein, VotesDirectNu, VotesDirectUsufruit, VotesIndivision,
                   VotesIndivisionPlein, VotesIndivisionNu, VotesIndivisionUsufruit, VotesIndirect, VotesSociete, VotesSocietePlein, VotesSocieteNu, VotesSocieteUsufruit, PartPlacement, PartPlacementDirecte,
                   PartPlacementIndirecte, EstTitulaire, AVocation, PeutNommer, ParAutreMoyen, EstRepresentantLegal, DecideEnAssemblee, EstGestionDeleguee, DenominationGestion, SirenGestion, CodeGreffe,
                   IdAdresseGestion, {etatCivil}
            FROM rcs.BeneficiaireNomme WHERE IdDossier = @id AND EstSupprime = 0 ORDER BY Id
            """);
        var patrimoines = await Lire("""
            SELECT AFFPA_NUM_INFOGREFFE AS Numero, AFFPA_NUM_ORDRE AS Ordre, AFFPA_DENOMINATION AS Denomination, AFFPA_OBJET AS Objet, AFFPA_DATE_CLOTURE AS Cloture, AFFPA_REGISTRE_IMMAT AS Registre,
                   AFFPA_LIEU_REGISTRE AS LieuRegistre, AFFPA_NUM_DEPOT_INITIAL AS NumeroDepot, AFFPA_DATE_DEPOT_INITIAL AS DateDepot, AFFPA_OPPOSABILITE AS Opposabilite, AFFPA_DATE_RENONCEMENT AS Renoncement,
                   AFFPA_ID_ADRBS AS IdAdresse, AFFPA_ID_ACTRC AS IdAction, AFFPA_ID_ACTRC_FIN AS IdActionFin
            FROM v2.AFFECTATION_PATRIMOINE WHERE AFFPA_ID_DSRCS = @id ORDER BY AFFPA_DATE_DEPOT_INITIAL
            """);
        return new DossierKbis
        {
            Dossier = dossier, Morale = morale, Physique = physique, Etablissements = etablissements, Branches = branches, Mutations = mutations, Locations = locations, Entourages = entourages,
            HorsRessort = horsRessort, Dirigeants = dirigeants, Representants = representants, Situations = situations, Beneficiaires = beneficiaires, Patrimoines = patrimoines,
            Activite = !type1 ? null : (await Lire("SELECT ACTVT_ACTIVITE_DECLAREE AS Activite, ACTVT_CODE_NAF AS Naf, ACTVT_CODE_APE AS Ape FROM v2.ACTIVITE WHERE ACTVT_ID_DSRCS = @id")).FirstOrDefault(),
            Activites = await Lire($"""
                SELECT ACTVT_ID_ACTVT AS Id, ACTVT_ACTIVITE_DECLAREE AS Activite, ACTVT_ACTIVITE_AMBULANTE AS Ambulante, ACTVT_SAISONNIERE AS Saisonniere, ACTVT_PERMANENTE AS Permanente, ACTVT_CODE_NAF AS Naf,
                       ACTVT_CODE_APE AS Ape FROM v2.ACTIVITE WHERE ACTVT_ID_ACTVT IN {Dans}
                """, etablissements.Select(e => e.N("IdActivite"))),
            Conditions = await Lire($"""
                SELECT ACTCE_ID_ETBLS AS IdEtablissement, ACTCE_ID_ANACT AS IdBranche, ACTCE_AUTORITE AS Autorite, ACTCE_DATE_DELIVRANCE AS Delivrance, ACTCE_DATE_ECHEANCE AS Echeance
                FROM v2.ACTIVITE_CONDITIONS_EXERCICE WHERE ACTCE_ID_ETBLS IN ({DuDossier}) OR ACTCE_ID_ANACT IN ({DesBranches}) ORDER BY ACTCE_ID_ACTCE
                """),
            Domaines = morale is null ? [] : await Lire($"""
                SELECT NODOMPM_NOMDOMAINE AS Nom FROM v2.NOMDOMAINE_PM WHERE NODOMPM_ID_INSPM IN {Dans} AND ISNULL(NODOMPM_NOMDOMAINE, '') <> '' AND ISNULL(NODOMPM_ETAT, '') <> 'Supprime' ORDER BY NODOMPM_NOMDOMAINE
                """, [morale.N("IdInscrit")]),
            Mentions = await Lire("""
                SELECT Id, IdAction, Ordre, NumeroInfogreffe AS Numero, TypeMention, EstDiffusable, EstDiffusableHistorique, NumeroMention, DateMention, Texte
                FROM rcs.Mention WHERE IdDossier = @id AND NOT (EstDiffusable = 0 AND EstDiffusableHistorique = 0) ORDER BY Ordre, Id
                """),
            Actions = await Lire("""
                SELECT a.Id, a.IdDepot, a.IdInscriptionRegistre, i.NumeroChrono, i.DateFormalite, i.EstEnvoyeeInpi, i.Id AS IdInscription, p.PSSGC_ID_PSSCF AS IdPassage, p.PSSGC_NUM_LIAISON AS Liasse,
                       p.PSSGC_NUM_LIAISON_OLD AS AncienneLiasse
                FROM rcs.Action AS a LEFT JOIN rcs.InscriptionRegistre AS i ON i.Id = a.IdInscriptionRegistre LEFT JOIN v2.PASSAGE_CFE AS p ON p.PSSGC_ID_PSSCF = a.IdPassageCfe
                WHERE a.IdDossier = @id ORDER BY i.DateFormalite, i.NumeroChrono
                """),
            Evenements = await Lire($"SELECT Id, IdAction, TypeEvenement, DateEffet, Texte FROM rcs.EvenementRegistre WHERE IdAction IN ({DesActions}) ORDER BY Ordre"),
            Depots = await Lire($"""
                SELECT d.Id, a.Id AS IdAction, d.IdExercice, d.NumeroDepot, d.DateDepot, d.CategorieDepot, d.EstEnvoyeInpi, d.NumeroDepotAnnule, d.NumeroDepotRemplace, d.EstConfidentiel, d.EstResultatConfidentiel,
                       d.EstPresentationSimplifiee,
                       (SELECT TOP (1) v.ARRV_MODE_ARRIVEE FROM v2.ARRIVEE AS v JOIN v2.DEMANDE AS m ON m.DMND_ID_ARRV = v.ARRV_ID_ARRV WHERE m.DMND_ID_ACTRC = a.Id ORDER BY m.DMND_ID_DMND) AS ModeArrivee
                FROM rcs.Depot AS d JOIN rcs.Action AS a ON a.IdDepot = d.Id WHERE a.IdDossier = @id ORDER BY d.DateDepot, d.NumeroDepot
                """),
            Actes = await Lire($"SELECT Id, IdDepot, Ordre, TypeActe, DateActe, EstSansDocument, NumeroInfogreffe AS Numero FROM rcs.ActeDepose WHERE IdDepot IN ({DesDepots}) ORDER BY Ordre"),
            Exercices = await Lire("""
                SELECT Id, DateCloture, TypeExercice, Duree, DateLimiteAssemblee, Monnaie, NombreSalaries, ChiffreAffaires, Resultat FROM rcs.Exercice WHERE IdDossier = @id ORDER BY DateCloture
                """),
            Divergences = await Lire("SELECT Id, IdAction, CreeLe FROM rcs.Divergence WHERE IdDossier = @id ORDER BY Id"),
            Signalements = await Lire($"""
                SELECT v.Id AS IdDivergence, v.CreeLe, d.TypeDivergence, d.IdBeneficiaireEffectif FROM rcs.Divergence AS v JOIN rcs.DivergenceDetail AS d ON d.IdDivergence = v.Id
                WHERE v.IdAction IN ({DesActions}) AND v.Statut = 0 ORDER BY v.Id, d.Id
                """),
            Adresses = (await Lire($"""
                SELECT {ColonnesAdresse} FROM rcs.Adresse WHERE Id IN {Dans}
                """, new[] { physique }.OfType<LigneKbis>().Concat(etablissements).Concat(entourages).Concat(horsRessort).Concat(dirigeants).Concat(representants).Concat(situations).Concat(beneficiaires).Concat(patrimoines)
                .SelectMany(l => new[] { l.N("IdAdresse"), l.N("IdAdresseGestion") }))).ToDictionary(a => a.N("Id")!.Value),
        };
    }

    // ================================================================================================= les numeros d'Infogreffe

    /// <summary>
    /// MajNumInfogreffe (DossierXml.cs, Etablissement.cs, EtablissementsHorsRessort.cs) : une ligne neuve prend le numero suivant, et le garde ; Infogreffe la reconnait par lui d'un Kbis a l'autre.
    /// Un etablissement qui remplace le precedent prend le sien. Une ligne « ancienne » non supprimee l'est ici, comme RIG v2.
    /// </summary>
    public static async Task NumeroterAsync(SqlConnection cn, SqlTransaction tx, int id, CancellationToken ct)
    {
        static string Suite(string table, string colonne, string dossier, string cle, string dossiers) => $"""
            UPDATE x SET {colonne} = x.Suivant FROM (SELECT t.{colonne}, ROW_NUMBER() OVER (PARTITION BY t.{dossier} ORDER BY t.{cle})
                + ISNULL((SELECT MAX(m.{colonne}) FROM {table} AS m WHERE m.{dossier} = t.{dossier}), 0) AS Suivant FROM {table} AS t WHERE t.{colonne} IS NULL AND t.{dossier} IN ({dossiers})) AS x;
            """;
        const string maximum = "(SELECT MAX(m.n) FROM (SELECT ISNULL(MAX(e.ETBLS_NUM_INFOGREFFE), 0) AS n FROM v2.ETABLISSEMENT AS e WHERE e.ETBLS_ID_DSRCS = @id UNION ALL SELECT ISNULL(MAX(h.HRRSS_NUM_INFOGREFFE), 0) FROM v2.HORS_RESSORT AS h WHERE h.HRRSS_ID_DSRCS = @id) AS m)";
        static string Etablissement(string filtre) => $"""
            UPDATE x SET ETBLS_NUM_INFOGREFFE = x.Suivant FROM (SELECT ETBLS_NUM_INFOGREFFE, ROW_NUMBER() OVER (ORDER BY ETBLS_ID_ETBLS) + {maximum} AS Suivant
                FROM v2.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @id AND ISNULL(ETBLS_NUM_INFOGREFFE, 0) = 0{filtre}) AS x;
            """;
        await using var cmd = new SqlCommand($"""
            {Suite("v2.AFFECTATION_PATRIMOINE", "AFFPA_NUM_INFOGREFFE", "AFFPA_ID_DSRCS", "AFFPA_ID_AFFPA", "@id")}
            {Suite("rcs.Dirigeant", "NumeroInfogreffe", "IdDossier", "Id", "@id")}
            {Suite("rcs.Mention", "NumeroInfogreffe", "IdDossier", "Id", "@id")}
            {Suite("rcs.ActeDepose", "NumeroInfogreffe", "IdDepot", "Id", DesDepots)}
            UPDATE e SET ETBLS_SUPPRIME = 1 FROM v2.ETABLISSEMENT AS e JOIN ref.TypeAdresse AS t ON t.Code = e.ETBLS_TYPE_ADRESSE AND t.EstAncienEtablissement = 1 WHERE e.ETBLS_SUPPRIME = 0 AND e.ETBLS_ID_DSRCS = @id;
            UPDATE v2.ETABLISSEMENT SET ETBLS_NUM_INFOGREFFE = -1 WHERE ETBLS_ID_DSRCS = @id AND ISNULL(ETBLS_NUM_INFOGREFFE, 0) = 0
                AND (ETBLS_TYPE_ADRESSE IN ('SPP', 'ASP') OR ETBLS_TYPE_ADRESSE LIKE 'X%' OR ETBLS_TYPE_ADRESSE LIKE '%NQ%');
            {Etablissement(" AND ETBLS_SUPPRIME = 1")}
            UPDATE e SET ETBLS_NUM_INFOGREFFE = p.ETBLS_NUM_INFOGREFFE FROM v2.ETABLISSEMENT AS e JOIN v2.ETABLISSEMENT AS p ON p.ETBLS_ID_DSRCS = e.ETBLS_ID_DSRCS AND p.ETBLS_ID_ACTRC_FIN = e.ETBLS_ID_ACTRC
                AND (p.ETBLS_TYPE_ADRESSE = 'A' + e.ETBLS_TYPE_ADRESSE OR (e.ETBLS_TYPE_ADRESSE = 'SPM' AND p.ETBLS_TYPE_ADRESSE = 'AHRM')
                     OR (e.ETBLS_TYPE_ADRESSE = 'HRM' AND p.ETBLS_TYPE_ADRESSE = 'ASM') OR (e.ETBLS_TYPE_ADRESSE = 'EPM' AND p.ETBLS_TYPE_ADRESSE = 'AESM') OR (e.ETBLS_TYPE_ADRESSE = 'ESM' AND p.ETBLS_TYPE_ADRESSE = 'AEPM'))
                WHERE e.ETBLS_ID_DSRCS = @id AND ISNULL(e.ETBLS_NUM_INFOGREFFE, 0) = 0;
            {Etablissement("")}
            UPDATE x SET HRRSS_NUM_INFOGREFFE = x.Suivant FROM (SELECT HRRSS_NUM_INFOGREFFE, ROW_NUMBER() OVER (ORDER BY HRRSS_ID_HRRSS) + {maximum} AS Suivant
                FROM v2.HORS_RESSORT WHERE HRRSS_ID_DSRCS = @id AND ISNULL(HRRSS_NUM_INFOGREFFE, 0) = 0) AS x;
            """, cn, tx) { CommandTimeout = 120 };
        cmd.Parameters.AddWithValue("@id", id);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
