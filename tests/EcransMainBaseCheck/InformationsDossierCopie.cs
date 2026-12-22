using System.Globalization;
using System.IO;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using RigV3Desktop;
using RigV3Desktop.Pont;

// « Informations du dossier » face à la copie de RIG_DEV (le mode d'emploi est en tête d'InformationsDossier.cs).
internal sealed partial class BancInformations
{
    private sealed record DonneesDev(string Serveur, string Copie, string BaseV3, string Greffe);

    private static readonly string[] Temoins = ["2014B01417", "2026A00932", "2022B00004", "2022B00003", "1990B00687"];

    private static async Task<(DonneesDev Donnees, Func<string, string> Connexion)> DonneesAsync()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var d = JsonSerializer.Deserialize<DonneesDev>(
            await File.ReadAllTextAsync(JeuDeDev.Fichier), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        return (d, nomBase => new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { DataSource = d.Serveur, InitialCatalog = nomBase }.ConnectionString);
    }

    // Écrit à part de la lecture : le rattachement de chaque table, en sous-requêtes, d'après la purge d'un dossier de RIG v2 (DedalTools\DossierRCS.cs:70-166).
    private const string Etab = "SELECT ETBLS_ID_ETBLS FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @d", Branche = $"SELECT BRACT_ID_ANACT FROM dbo.BRANCHE_ACTIVITE WHERE BRACT_ID_ETBLS IN ({Etab})",
        Dirig = "SELECT DRGNT_ID_DRGNT FROM dbo.DIRIGEANT WHERE DRGNT_ID_DSRCS = @d", Pm = "SELECT INSPM_ID_INSPM FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS = @d", Pp = "SELECT INSPP_ID_INSPP FROM dbo.INSCRIT_PP WHERE INSPP_ID_DSRCS = @d",
        Tns = $"TNS_ID_INSPP IN ({Pp}) OR TNS_ID_DRGPP IN (SELECT DRGPP_ID_DRGPP FROM dbo.DIRIGEANT_PP WHERE DRGPP_ID_DRGNT IN ({Dirig}))",
        Loi = $"LOI56_ID_LOI56 IN (SELECT ETBLS_ID_LOI56 FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @d) OR LOI56_ID_ANACT IN ({Branche})",
        Mutation = $"(MTFND_ID_MTFND IN (SELECT ETBLS_ID_MTFND FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @d) OR MTFND_ID_ANACT IN ({Branche})) AND ISNULL(MTFND_MONTANT, 0) <> -1",
        DeLaMention = "FROM dbo.MENTION_OBSERVATION WHERE MNTOB_ID_DSRCS = @d",
        // Le texte d'une mention est dans la mention (rcs.Mention, lot 18 du plan-ed72ac5b) : sa ligne porte le numero de la mention, plus celui du texte ; une MENTION_SPECIAL vide n'a rien a montrer.
        SaMention = "SELECT TOP (1) m.MNTOB_ID_MNOBS FROM dbo.MENTION_OBSERVATION AS m WHERE m";

    private static readonly (string Table, string Prefixe, string Cle, string Condition)[] TablesV2 =
    [
        ("DOSSIER_RCS", "DSSRC", "DSSRC_ID_DSRCS", "DSSRC_ID_DSRCS = @d"), ("INSCRIT_PM", "INSPM", "INSPM_ID_INSPM", "INSPM_ID_DSRCS = @d"), ("INSCRIT_PP", "INSPP", "INSPP_ID_INSPP", "INSPP_ID_DSRCS = @d"),
        ("ETABLISSEMENT", "ETBLS", "ETBLS_ID_ETBLS", "ETBLS_ID_DSRCS = @d"), ("DIRIGEANT", "DRGNT", "DRGNT_ID_DRGNT", "DRGNT_ID_DSRCS = @d"), ("MENTION_OBSERVATION", "MNTOB", "MNTOB_ID_MNOBS", "MNTOB_ID_DSRCS = @d"),
        ("EXERCICE", "EXRCC", "EXRCC_ID_EXRCC", "EXRCC_ID_DSRCS = @d"), ("HORS_RESSORT", "HRRSS", "HRRSS_ID_HRRSS", "HRRSS_ID_DSRCS = @d"), ("AFFECTATION_PATRIMOINE", "AFFPA", "AFFPA_ID_AFFPA", "AFFPA_ID_DSRCS = @d"),
        ("BENEFICIAIRE_EFFECTIF", "BENEF", "BENEF_ID_BENEF", "BENEF_ID_DSRCS = @d"), ("NOTE_DOSSIER_RCS", "NDSRC", "NDSRC_ID_NDSRC_", "NDSRC_ID_DSRCS = @d"), ("CONTRAT_APPUI", "COAPP", "COAPP_ID_COAPP", "COAPP_ID_DSRCS = @d"),
        ("BRANCHE_ACTIVITE", "BRACT", "BRACT_ID_ANACT", $"BRACT_ID_ETBLS IN ({Etab})"),
        ("ACTIVITE", "ACTVT", "ACTVT_ID_ACTVT", $"ACTVT_ID_DSRCS = @d OR ACTVT_ID_ACTVT IN (SELECT ETBLS_ID_ACTVT FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS = @d) OR ACTVT_ID_ACTVT IN (SELECT BRACT_ID_ACTVT FROM dbo.BRANCHE_ACTIVITE WHERE BRACT_ID_ETBLS IN ({Etab}))"),
        ("ACTIVITE_CONDITIONS_EXERCICE", "ACTCE", "ACTCE_ID_ACTCE", $"ACTCE_ID_ETBLS IN ({Etab}) OR ACTCE_ID_ANACT IN ({Branche})"), ("LOI_1956", "LOI56", "LOI56_ID_LOI56", Loi), ("MUTATION_FONDS", "MTFND", "MTFND_ID_MTFND", Mutation),
        ("ENTOURAGE", "ENTRG", "ENTRG_ID_ENTRG", $"ENTRG_ID_INSPM IN ({Pm}) OR ENTRG_ID_ETBLS IN ({Etab}) OR ENTRG_ID_ANACT IN ({Branche}) OR ENTRG_ID_ENTRG IN (SELECT LOI56_ID_ENTRG FROM dbo.LOI_1956 WHERE {Loi}) OR ENTRG_ID_ENTRG IN (SELECT MTFND_ID_ENTRG FROM dbo.MUTATION_FONDS WHERE {Mutation})"),
        ("DIRIGEANT_PP", "DRGPP", "DRGPP_ID_DRGPP", $"DRGPP_ID_DRGNT IN ({Dirig})"), ("DIRIGEANT_PM", "DRGPM", "DRGPM_ID_DRGPM", $"DRGPM_ID_DRGNT IN ({Dirig})"),
        ("REPRESENTANT_PM", "RPPM", "RPPM_ID_RPPM", $"RPPM_ID_DRGPM IN (SELECT DRGPM_ID_DRGPM FROM dbo.DIRIGEANT_PM WHERE DRGPM_ID_DRGNT IN ({Dirig}))"), ("CAPITAL", "CPTL", "CPTL_ID_CPTL", $"CPTL_ID_INSPM IN ({Pm})"),
        ("INSAISISSABILITE", "INSAI", "INSAI_ID_INSAI", $"INSAI_ID_INSPP IN ({Pp})"),
        ("SITUATION_MATRIMO", "MTRMN", "MTRMN_ID_MTRMN", $"MTRMN_ID_INSPP IN ({Pp}) OR MTRMN_ID_MTRMN IN (SELECT DRGPP_ID_MTRMN FROM dbo.DIRIGEANT_PP WHERE DRGPP_ID_DRGNT IN ({Dirig}))"),
        ("TNS", "TNS", "TNS_ID_TNS", Tns), ("TNS_BENEFICIAIRE", "TNSBE", "TNSBE_ID_TNSBE", $"TNSBE_ID_TNS IN (SELECT TNS_ID_TNS FROM dbo.TNS WHERE {Tns})"),
        ("OBSERVATION_RCS", "OBSRC", $"({SaMention}.MNTOB_ID_OBSRC = x.OBSRC_ID_OBSRC)", $"OBSRC_ID_OBSRC IN (SELECT MNTOB_ID_OBSRC {DeLaMention})"), ("OFFICE_PC", "OFFPC", $"({SaMention}.MNTOB_ID_OFFPC = x.OFFPC_ID_OFFPC)", $"OFFPC_ID_OFFPC IN (SELECT MNTOB_ID_OFFPC {DeLaMention})"),
        ("OFFICE_AUTRE", "OFFAU", $"({SaMention}.MNTOB_ID_OFFAU = x.OFFAU_ID_OFFAU)", $"OFFAU_ID_OFFAU IN (SELECT MNTOB_ID_OFFAU {DeLaMention})"), ("MENTION_SPECIAL", "MNTSP", "MNTSP_ID_MNOBS", $"MNTSP_ID_MNOBS IN (SELECT MNTOB_ID_MNOBS {DeLaMention}) AND COALESCE(CONVERT(int, MNTSP_JUGEMENT_EN_DATE_DU), MNTSP_DUREE_INTERDICTION) IS NOT NULL"),
        ("BEN_EFFEC_MODAL_CTRL", "BENMC", "BENMC_ID_BENMC", "BENMC_ID_BENEF IN (SELECT BENEF_ID_BENEF FROM dbo.BENEFICIAIRE_EFFECTIF WHERE BENEF_ID_DSRCS = @d)"),
    ];

    /// <summary>Les tables de référence, écrites une à une : la lecture, elle, les déduit du nom de la colonne.</summary>
    private static readonly Dictionary<string, string> References = """
        ACTIVITE_ORIGINE_CFE:ACTIVITEOR ASSURANCE_MALADIE_CFE:ASSURANCEM AUTRE_ACTIVITE_DEC_CFE:AUTREACTIV CATEGORIE_ETBLS_CFE:CATEGORIEE CHAMBRE_METIER:CHAMBREMET CIVILITE:CIVILITE CODE_APE:CODEAPE
        CODE_DUREE_SOCIETE:CODEDUREES CODE_GREFFE:CODEGREFFE CODE_INSAISISSABILITE:CODEINSAIS CODE_MENTION:CODEMENTIO CODE_NAF:CODENAF CODE_REGIME_MAT:CODEREGIME CODE_SITUATION:CODESITUAT
        DESTINATION_ETBLS_CFE:DESTINATIO ELECTION_DOMICILE:ELECTIONDO ENGAGE_STE:ENGAGE_STE ETAT_DCA:ETATDCA ETAT_DOSSIER:ETATDOSSIE ETAT_ETBLS_CFE:ETATETBLSC ETAT_HR:ETATHR FISCAL_DECLARATION_CFE:FISCALDECL
        FISCAL_FRANCHISE_TVA_CFE:FISCALFRAN FISCAL_OPTION_TVA_CFE:FISCALOPTI FONCTION_DIRIGEANT:FONCTIONDI FORME_JURIDIQUE_UTI:FORMEJURID JOURNAL_ANNONCES:JOURNALANN LIEN_DATES_JAL:LIENDATESJ
        LIEN_PARENTE_CFE:LIENPARENT LIEU_LIQUIDATION_CFE:LIEULIQUID MAINTENU_SUPPRIME:MAINTENUSU MODE_EXPLOITATION:MODEEXPLOI MODIF_DIRIGEANT_CFE:MODIFDIRIG MONNAIE:MONNAIE MOTIF_IMMAT:MOTIFIMMAT
        NATIONALITE:NATIONALIT NATURE_ACTE:NATUREACTE NATURE_ACTIVITES:NATUREACTI ORIGINE_FONDS:ORIGINEFON PAYS:PAYS PRINCIPALE:PRINCIPALE REGIME_ASSURANCE_CFE:REGIMEASSU ROLE_ENTOURAGE:ROLEENTOUR
        SENS_DATE_ENTOURAGE:SENSDATEEN STATUT_LOCAL:STATUTLOCA TYPE_ADRESSE:TYPEADRESS TYPE_COLLEGIAL:TYPECOLLEG TYPE_EXERCICE:TYPEEXERCI TYPE_RCS:TYPERCS
        """.Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(':')).ToDictionary(x => x[0], x => x[1]);

    /// <summary>Des dossiers qui ont une ligne dans chaque table, par le chemin le plus court : quatre par table, les plus récents.</summary>
    private const string DossiersParTable = """
        SELECT DISTINCT s.DSSRC_NUM_GESTION FROM (SELECT x.T, x.D, DENSE_RANK() OVER (PARTITION BY x.T ORDER BY x.D DESC) AS Rang FROM (
            SELECT 'PM' AS T, INSPM_ID_DSRCS AS D FROM dbo.INSCRIT_PM UNION ALL SELECT 'PP', INSPP_ID_DSRCS FROM dbo.INSCRIT_PP UNION ALL SELECT 'DIR', DRGNT_ID_DSRCS FROM dbo.DIRIGEANT
            UNION ALL SELECT 'MNT', MNTOB_ID_DSRCS FROM dbo.MENTION_OBSERVATION UNION ALL SELECT 'EXE', EXRCC_ID_DSRCS FROM dbo.EXERCICE UNION ALL SELECT 'HR', HRRSS_ID_DSRCS FROM dbo.HORS_RESSORT
            UNION ALL SELECT 'AFF', AFFPA_ID_DSRCS FROM dbo.AFFECTATION_PATRIMOINE UNION ALL SELECT 'BEN', BENEF_ID_DSRCS FROM dbo.BENEFICIAIRE_EFFECTIF UNION ALL SELECT 'NOTE', NDSRC_ID_DSRCS FROM dbo.NOTE_DOSSIER_RCS
            UNION ALL SELECT 'APPUI', COAPP_ID_DSRCS FROM dbo.CONTRAT_APPUI UNION ALL SELECT 'LOI', ETBLS_ID_DSRCS FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_LOI56 IS NOT NULL
            UNION ALL SELECT 'MUT', ETBLS_ID_DSRCS FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_MTFND IS NOT NULL
            UNION ALL SELECT 'BR', e.ETBLS_ID_DSRCS FROM dbo.ETABLISSEMENT AS e JOIN dbo.BRANCHE_ACTIVITE ON BRACT_ID_ETBLS = e.ETBLS_ID_ETBLS
            UNION ALL SELECT 'BRLOI', e.ETBLS_ID_DSRCS FROM dbo.ETABLISSEMENT AS e JOIN dbo.BRANCHE_ACTIVITE ON BRACT_ID_ETBLS = e.ETBLS_ID_ETBLS JOIN dbo.LOI_1956 ON LOI56_ID_ANACT = BRACT_ID_ANACT
            UNION ALL SELECT 'BRMUT', e.ETBLS_ID_DSRCS FROM dbo.ETABLISSEMENT AS e JOIN dbo.BRANCHE_ACTIVITE ON BRACT_ID_ETBLS = e.ETBLS_ID_ETBLS JOIN dbo.MUTATION_FONDS ON MTFND_ID_ANACT = BRACT_ID_ANACT
            UNION ALL SELECT 'COND', e.ETBLS_ID_DSRCS FROM dbo.ETABLISSEMENT AS e JOIN dbo.ACTIVITE_CONDITIONS_EXERCICE ON ACTCE_ID_ETBLS = e.ETBLS_ID_ETBLS
            UNION ALL SELECT 'ENTETB', e.ETBLS_ID_DSRCS FROM dbo.ETABLISSEMENT AS e JOIN dbo.ENTOURAGE ON ENTRG_ID_ETBLS = e.ETBLS_ID_ETBLS
            UNION ALL SELECT 'ENTPM', INSPM_ID_DSRCS FROM dbo.INSCRIT_PM JOIN dbo.ENTOURAGE ON ENTRG_ID_INSPM = INSPM_ID_INSPM
            UNION ALL SELECT 'REP', DRGNT_ID_DSRCS FROM dbo.DIRIGEANT JOIN dbo.DIRIGEANT_PM ON DRGPM_ID_DRGNT = DRGNT_ID_DRGNT JOIN dbo.REPRESENTANT_PM ON RPPM_ID_DRGPM = DRGPM_ID_DRGPM
            UNION ALL SELECT 'SITD', DRGNT_ID_DSRCS FROM dbo.DIRIGEANT JOIN dbo.DIRIGEANT_PP ON DRGPP_ID_DRGNT = DRGNT_ID_DRGNT WHERE DRGPP_ID_MTRMN IS NOT NULL
            UNION ALL SELECT 'TNSD', DRGNT_ID_DSRCS FROM dbo.DIRIGEANT JOIN dbo.DIRIGEANT_PP ON DRGPP_ID_DRGNT = DRGNT_ID_DRGNT JOIN dbo.TNS ON TNS_ID_DRGPP = DRGPP_ID_DRGPP
            UNION ALL SELECT 'SITP', INSPP_ID_DSRCS FROM dbo.INSCRIT_PP JOIN dbo.SITUATION_MATRIMO ON MTRMN_ID_INSPP = INSPP_ID_INSPP
            UNION ALL SELECT 'INS', INSPP_ID_DSRCS FROM dbo.INSCRIT_PP JOIN dbo.INSAISISSABILITE ON INSAI_ID_INSPP = INSPP_ID_INSPP
            UNION ALL SELECT 'TNSP', INSPP_ID_DSRCS FROM dbo.INSCRIT_PP JOIN dbo.TNS ON TNS_ID_INSPP = INSPP_ID_INSPP
            UNION ALL SELECT 'AYANT', INSPP_ID_DSRCS FROM dbo.INSCRIT_PP JOIN dbo.TNS ON TNS_ID_INSPP = INSPP_ID_INSPP JOIN dbo.TNS_BENEFICIAIRE ON TNSBE_ID_TNS = TNS_ID_TNS
            UNION ALL SELECT 'OPC', MNTOB_ID_DSRCS FROM dbo.MENTION_OBSERVATION WHERE MNTOB_ID_OFFPC IS NOT NULL UNION ALL SELECT 'OAU', MNTOB_ID_DSRCS FROM dbo.MENTION_OBSERVATION WHERE MNTOB_ID_OFFAU IS NOT NULL
            UNION ALL SELECT 'SPEC', MNTOB_ID_DSRCS FROM dbo.MENTION_OBSERVATION JOIN dbo.MENTION_SPECIAL ON MNTSP_ID_MNOBS = MNTOB_ID_MNOBS) AS x WHERE x.D IS NOT NULL) AS r
        JOIN dbo.DOSSIER_RCS AS s ON s.DSSRC_ID_DSRCS = r.D WHERE r.Rang <= 4
        """;

    /// <summary>L'expression SQL de ce que l'agent doit lire d'une colonne, d'après son type dans RIG v2.</summary>
    private static string Attendu(string colonne, string prefixe, string type)
    {
        var (x, nom) = ("x." + colonne, colonne[(prefixe.Length + 1)..].ToUpperInvariant());
        var sansRang = nom.EndsWith("_2", StringComparison.Ordinal) || nom.EndsWith("_3", StringComparison.Ordinal) ? nom[..^2] : nom;
        if (nom == "ID_ADRBS") return $"({BancDossier.AdresseV2.Replace("x.ETBLS_ID_ADRBS", x, StringComparison.Ordinal)})";
        if (type is "varchar" or "char" && References.TryGetValue(sansRang, out var abrege))
        {
            var libelle = $"(SELECT TOP (1) NULLIF(RTRIM(v.R_{abrege}_LIBELLE_ECRAN), '') FROM dbo.{sansRang} AS v WHERE v.R_{abrege}_VALEUR = {x})";
            return sansRang is "CODE_NAF" or "CODE_APE" or "CODE_GREFFE" ? $"{x} + ISNULL(N' — ' + {libelle}, N'')" : $"ISNULL(CONVERT(nvarchar(max), {libelle}), {x})";
        }
        return (nom, type) switch
        {
            ("TYPE_AFFILIATION_REGIME_VALEUR", _) => $"ISNULL(CONVERT(nvarchar(max), (SELECT v.R_TYPE_AFFILIATION_REGIME_LBELLE_ECRAN FROM dbo.TYPE_AFFILIATION_REGIME AS v WHERE v.R_TYPE_AFFILIATION_REGIME_VALEUR = {x})), {x})",
            ("SIREN" or "NUM_SIREN" or "SIREN_RESP" or "SIREN_DOMICI", _) => $"CASE WHEN LEN({x}) = 9 AND {x} NOT LIKE '%[^0-9]%' THEN STUFF(STUFF({x}, 7, 0, ' '), 4, 0, ' ') ELSE {x} END",
            ("CLOTURE_STATUTAIRE" or "DATE_CLOTURE", "varchar") => $"CASE WHEN {x} LIKE '[0-9][0-9][0-9][0-9]' THEN STUFF({x}, 3, 0, '/') ELSE {x} END",
            (_, "bit") => $"CASE {x} WHEN 1 THEN 'Oui' WHEN 0 THEN 'Non' END",
            (_, "datetime") => $"CONVERT(varchar(10), {x}, 103)",
            (_, "money") => $"FORMAT({x}, 'N2', 'fr-FR')",
            (_, "float") => $"FORMAT({x}, '#,##0.####', 'fr-FR')",
            _ => $"CONVERT(nvarchar(max), {x})",
        };
    }

    /// <summary>Les blancs de la saisie et ceux des milliers (insécables) ne sont pas un écart.</summary>
    private static string Serre(string texte) => string.Join(' ', texte.Split([' ', '\u00A0', '\u202F', '\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Les champs du tableau rendu : la table, la colonne, et la quantième de ses lignes (0 la première, -1 la dernière).</summary>
    private static readonly (string Dossier, string Table, string Colonne, int Ligne)[] Montres =
    [
        ("2014B01417", "DOSSIER_RCS", "SIREN", 0), ("2014B01417", "DOSSIER_RCS", "DATE_IMMAT", 0), ("2014B01417", "DOSSIER_RCS", "TYPE_RCS", 0), ("2014B01417", "INSCRIT_PM", "DENOMINATION_USAGE", 0),
        ("2014B01417", "INSCRIT_PM", "FORME_JURIDIQUE_UTI", 0), ("2014B01417", "CAPITAL", "MONTANT", 0), ("2014B01417", "ETABLISSEMENT", "ID_ADRBS", 0), ("2014B01417", "ETABLISSEMENT", "TYPE_ADRESSE", -1),
        ("2014B01417", "ACTIVITE", "CODE_NAF", 0), ("2014B01417", "DIRIGEANT", "FONCTION_DIRIGEANT", 0), ("2014B01417", "DIRIGEANT", "SUPPRIM_DATE_FIN", -1), ("2014B01417", "DIRIGEANT", "SUPPRIME", 20),
        ("2014B01417", "DIRIGEANT_PP", "PATRONYME", -1), ("2014B01417", "DIRIGEANT_PM", "DENOMINATION_USAGE", -1), ("2014B01417", "REPRESENTANT_PM", "PATRONYME", 0), ("2014B01417", "MENTION_OBSERVATION", "NUM_MENTION", -1),
        ("2014B01417", "MENTION_OBSERVATION", "DATE_MENTION", 10), ("2014B01417", "OBSERVATION_RCS", "TEXTE_MENTION", 3), ("2014B01417", "EXERCICE", "ETAT_DCA", 0), ("2014B01417", "EXERCICE", "DATE_CLOTURE", -1),
        ("2026A00932", "DOSSIER_RCS", "DATE_IMMAT", 0), ("2026A00932", "INSCRIT_PP", "PATRONYME", 0), ("2026A00932", "INSCRIT_PP", "DATE_NAISSANCE", 0), ("2026A00932", "INSCRIT_PP", "NATIONALITE", 0),
        ("2026A00932", "INSCRIT_PP", "ID_ADRBS", 0), ("2026A00932", "ETABLISSEMENT", "MODE_EXPLOITATION", 0), ("2026A00932", "ACTIVITE", "ACTIVITE_DECLAREE", -1),
    ];

    /// <param name="numeros">Les dossiers à comparer ; aucun : les témoins, puis quatre dossiers par table et par lien.</param>
    public static async Task<int> ComparerCopieAsync(string[] numeros)
    {
        var (d, connexion) = await DonneesAsync();
        await using var copie = await OuvrirAsync(connexion(d.Copie));
        await using var v3 = await OuvrirAsync(connexion(d.BaseV3));
        async Task<List<object[]>> Interroger(string sql, params (string Nom, object Valeur)[] p)
        {
            await using var cmd = new SqlCommand(sql, copie) { CommandTimeout = 60 };
            foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur);
            await using var r = await cmd.ExecuteReaderAsync();
            var lues = new List<object[]>();
            while (await r.ReadAsync()) { var l = new object[r.FieldCount]; r.GetValues(l); lues.Add(l); }
            return lues;
        }
        var types = (await Interroger("SELECT TABLE_NAME, COLUMN_NAME, DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = 'dbo'"))
            .ToDictionary(l => ((string)l[0], ((string)l[1]).ToUpperInvariant()), l => (Colonne: (string)l[1], Type: (string)l[2]));
        var absentes = new List<string>();
        var requetes = InformationsDossier.Sections.Select(s =>
        {
            var v2 = TablesV2.Single(t => t.Table == s.Table);
            absentes.AddRange(s.Champs.Where(c => !types.ContainsKey((s.Table, $"{v2.Prefixe}_{c.Colonne}"))).Select(c => $"{s.Table}.{v2.Prefixe}_{c.Colonne}"));
            var champs = s.Champs.Select(c => c.Colonne).Where(c => types.ContainsKey((s.Table, $"{v2.Prefixe}_{c}"))).ToArray();
            var valeurs = champs.Select(c => types[(s.Table, $"{v2.Prefixe}_{c}")]).Select(c => Attendu(c.Colonne, v2.Prefixe, c.Type));
            return (s.Table, Champs: champs, Sql: $"SELECT {(v2.Cle[0] == '(' ? v2.Cle : "x." + v2.Cle)}, {string.Join(", ", valeurs)} FROM dbo.{s.Table} AS x WHERE {v2.Condition}");
        }).ToArray();
        Console.WriteLine($"Greffe {d.Greffe}. RIG v2 : {d.Copie}. La fiche : {d.BaseV3}.\nColonnes de la fiche absentes de RIG v2 : {(absentes.Count == 0 ? "aucune" : string.Join(", ", absentes))}.");

        var dossiers = numeros.Length > 0 ? numeros.ToList() : Temoins.ToList();
        if (numeros.Length == 0) dossiers.AddRange((await Interroger(DossiersParTable)).Select(l => (string)l[0]));

        // Une ligne que RIG v2 n'a pas est un ecart, sauf si l'application l'a creee depuis la copie : le transfert ne lui a pas donne de correspondance.
        async Task<bool> NeeDansLaV3(string table, int ligne)
        {
            await using var cmd = new SqlCommand("SELECT COUNT(*) FROM rec.Correspondance WHERE TableV2 = @t AND IdV3 = @l", v3);
            cmd.Parameters.AddWithValue("@t", table);
            cmd.Parameters.AddWithValue("@l", ligne.ToString(CultureInfo.InvariantCulture));
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) == 0;
        }

        var (ecarts, nees, compares, lignesComparees, couverture, montres) = (new List<string>(), new List<string>(), 0, 0, new Dictionary<string, int>(), new List<string>());
        foreach (var numero in dossiers.Distinct())
        {
            if ((await Interroger("SELECT TOP (1) DSSRC_ID_DSRCS FROM dbo.DOSSIER_RCS WHERE DSSRC_NUM_GESTION = @n ORDER BY DSSRC_ID_DSRCS DESC", ("@n", numero))).FirstOrDefault() is not [int id]) { ecarts.Add($"{numero} : absent de RIG v2"); continue; }
            if (await LectureInformationsDossier.LireAsync(v3, numero, CancellationToken.None) is not { } lues) { ecarts.Add($"{numero} : absent de la fiche"); continue; }
            var (fiche, vue) = ToutLire(lues);
            var attendues = new Dictionary<(string Table, int Ligne, string Colonne), string>();
            foreach (var (table, champs, sql) in requetes)
            {
                var lignes = await Interroger(sql, ("@d", id));
                couverture[table] = couverture.GetValueOrDefault(table) + lignes.Count;
                lignesComparees += lignes.Count;
                foreach (var l in lignes) for (var i = 0; i < champs.Length; i++) attendues[(table is "OFFICE_PC" or "OFFICE_AUTRE" ? "OBSERVATION_RCS" : table, (int)l[0], champs[i])] = l[i + 1] is DBNull ? "" : Serre(Convert.ToString(l[i + 1], CultureInfo.InvariantCulture)!);
            }
            var deLaV3 = 0;
            foreach (var l in fiche.Where(f => !attendues.ContainsKey(f.Key)).GroupBy(f => (f.Key.Table, f.Key.Ligne)))
                if (await NeeDansLaV3(l.Key.Table, l.Key.Ligne)) { nees.Add($"{numero} {l.Key.Table}[{l.Key.Ligne}]"); deLaV3 += l.Count(f => f.Value.Length > 0); }
                else ecarts.Add($"{numero} {l.Key.Table}[{l.Key.Ligne}] : ligne que le SELECT n'a pas");
            ecarts.AddRange(attendues.Where(a => !fiche.TryGetValue(a.Key, out var v) || Serre(v) != a.Value)
                .Select(a => $"{numero} {a.Key.Table}[{a.Key.Ligne}].{a.Key.Colonne} : « {a.Value} » / « {fiche.GetValueOrDefault(a.Key, "(absent)")} »"));
            compares += attendues.Count;
            var remplies = attendues.Values.Count(v => v.Length > 0);
            if (vue.Remplissage!.Remplis != remplies + deLaV3) ecarts.Add($"{numero} : « Renseignés {vue.Remplissage.Remplis} », le SELECT a {remplies} valeurs, RIG V3 en a ajouté {deLaV3}");
            if (Temoins.Contains(numero))
            {
                int Lignes(string table) => lues.Blocs.Single(b => b.Table == table).Lignes.Length;
                Console.WriteLine($"{numero} : Renseignés {vue.Remplissage.Remplis} (SELECT : {remplies}{(deLaV3 > 0 ? $", plus {deLaV3} d'une ligne née dans RIG V3" : "")}), À saisir {vue.Remplissage.ASaisir}, {vue.Lignes} lignes ; {Lignes("DIRIGEANT")} dirigeants, {Lignes("ETABLISSEMENT")} établissements ; "
                    + string.Join(" · ", vue.Frise!.Pas.Select(p => $"{p.Titre} {p.Remplis}/{p.Total}{(p.Bloquants > 0 ? $" ({p.Bloquants} requis)" : "")}")));
                ecarts.AddRange(await FaceAuKbisAsync(v3, d.Greffe, numero, fiche));
            }
            foreach (var m in Montres.Where(m => m.Dossier == numero))
            {
                var lignes = lues.Blocs.Single(b => b.Table == m.Table).Lignes;
                if (lignes.Length == 0) { ecarts.Add($"{numero} {m.Table} : aucune ligne à montrer"); continue; }
                var ligne = lignes[m.Ligne < 0 ? lignes.Length + m.Ligne : Math.Min(m.Ligne, lignes.Length - 1)];
                var (v2, page) = (attendues.GetValueOrDefault((m.Table, ligne.Id, m.Colonne), "(absente)"), Serre(fiche[(m.Table, ligne.Id, m.Colonne)]));
                static string Coupe(string t) => t.Length > 70 ? t[..70] + "…" : t;
                montres.Add($"| {numero} | {m.Table}.{m.Colonne} | {(ligne.Nom.Length > 0 ? ligne.Nom : "—")} | {Coupe(v2)} | {Coupe(page)} | {(v2 == page ? "égal" : "ÉCART")} |");
            }
        }
        if (montres.Count > 0) Console.WriteLine($"\n| Dossier | Champ | Ligne | SELECT RIG v2 sur la copie | La fiche de RIG V3 | |\n|---|---|---|---|---|---|\n{string.Join('\n', montres)}");
        var sansLigne = couverture.Where(c => c.Value == 0).Select(c => c.Key).ToArray();
        Console.WriteLine($"\n{dossiers.Distinct().Count()} dossiers, {lignesComparees} lignes, {compares} champs comparés ; tables sans aucune ligne rattachée à un dossier dans la copie : {(sansLigne.Length == 0 ? "aucune" : string.Join(", ", sansLigne))}.\n"
            + (nees.Count == 0 ? "" : $"Lignes créées par RIG V3 depuis la copie, absentes de RIG v2 : {string.Join(", ", nees)}.\n")
            + (ecarts.Count == 0 ? "Aucun écart." : $"{ecarts.Count} ÉCART(S) :\n{string.Join('\n', ecarts.Take(40))}"));
        return ecarts.Count == 0 ? 0 : 1;
    }

    /// <summary>L'extrait Kbis et la fiche du même dossier ne se contredisent pas : chaque valeur imprimée est celle d'une ligne de la fiche. Chacun garde
    /// ses mots, ceux de RIG v2 : l'extrait imprime « Société par actions simplifiée » et « Grenoble » (R_..._DEVELOPPE_EDIT, NomMinuscule), la
    /// fiche montre « Sté par actions simplifiée » et « GRENOBLE » (R_..._LIBELLE_ECRAN, l'adresse saisie).</summary>
    private static async Task<List<string>> FaceAuKbisAsync(SqlConnection v3, string greffe, string numero, Dictionary<(string Table, int Ligne, string Colonne), string> fiche)
    {
        var kbis = ApercuKbisDossier.Vue((await LectureDossier.LireAsync(v3, greffe, numero, CancellationToken.None))!, greffe).Sections.SelectMany(s => s.Lignes).ToArray();
        // Le libellé d'écran d'un code et ce que l'extrait en imprime.
        var imprimes = new Dictionary<(string Colonne, string Ecran), string>();
        await using (var cmd = new SqlCommand("""
            SELECT 'FORME_JURIDIQUE_UTI', Libelle, LibelleDeveloppe FROM ref.FormeJuridique
            UNION ALL SELECT 'NATIONALITE', Libelle, LibelleMajuscule FROM ref.Nationalite
            """, v3))
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync())
                if (!r.IsDBNull(1) && !r.IsDBNull(2)) imprimes.TryAdd((r.GetString(0), Serre(r.GetString(1))), Serre(r.GetString(2)));
        (string Titre, string[] Tables, string Colonne)[] paires =
        [
            ("Date d'immatriculation", ["DOSSIER_RCS"], "DATE_IMMAT"), ("Dénomination ou raison sociale", ["INSCRIT_PM"], "DENOMINATION_USAGE"), ("Dénomination", ["DIRIGEANT_PM", "REPRESENTANT_PM"], "DENOMINATION_USAGE"),
            ("Nom, prénoms", ["INSCRIT_PP", "DIRIGEANT_PP", "REPRESENTANT_PM"], "PATRONYME"), ("Forme juridique", ["INSCRIT_PM", "DIRIGEANT_PM", "REPRESENTANT_PM"], "FORME_JURIDIQUE_UTI"),
            ("Adresse du siège", ["ETABLISSEMENT"], "ID_ADRBS"), ("Adresse de l'établissement", ["ETABLISSEMENT"], "ID_ADRBS"), ("Adresse", ["DIRIGEANT", "REPRESENTANT_PM"], "ID_ADRBS"),
            ("Domicile personnel", ["INSCRIT_PP", "DIRIGEANT", "REPRESENTANT_PM"], "ID_ADRBS"), ("Nationalité", ["INSCRIT_PP", "DIRIGEANT_PP", "REPRESENTANT_PM"], "NATIONALITE"),
            ("Nom commercial", ["ETABLISSEMENT"], "NOM_COMMERCIAL"), ("Activité(s) exercée(s)", ["ACTIVITE"], "ACTIVITE_DECLAREE"), ("Date de commencement d'activité", ["ETABLISSEMENT"], "DATE_DEBUT"),
            ("Mode d'exploitation", ["ETABLISSEMENT"], "MODE_EXPLOITATION"), ("Capital social", ["CAPITAL"], "MONTANT"),
        ];
        var (fautes, vus) = (new List<string>(), 0);
        foreach (var l in kbis)
            foreach (var p in paires.Where(p => p.Titre == l.Titre && l.Libelle.Length > 0))
            {
                vus++;
                var imprimee = Serre(l.Libelle);
                bool Meme(string valeur) => valeur.Length > 0 && p.Colonne switch
                {
                    "ID_ADRBS" => Adresse(valeur) == Adresse(imprimee),
                    "FORME_JURIDIQUE_UTI" => imprimes.GetValueOrDefault((p.Colonne, valeur)) is { } forme && (imprimee == forme || imprimee == forme + " (Société à associé unique)"),
                    "NATIONALITE" => imprimes.GetValueOrDefault((p.Colonne, valeur)) == imprimee,
                    "PATRONYME" => imprimee.StartsWith(valeur + " ", StringComparison.Ordinal),
                    "MONTANT" => imprimee.StartsWith(valeur, StringComparison.Ordinal),   // avec sa monnaie
                    _ => valeur == imprimee,
                };
                if (!fiche.Any(f => p.Tables.Contains(f.Key.Table) && f.Key.Colonne == p.Colonne && Meme(Serre(f.Value)))) fautes.Add($"{numero} : l'extrait imprime « {l.Titre} : {imprimee} », la fiche ne l'a pas ({string.Join(" ou ", p.Tables)}.{p.Colonne})");
            }
        Console.WriteLine($"{numero} : {vus} lignes de l'extrait Kbis cherchées dans la fiche, {fautes.Count} contredites.");
        return fautes;

        // « 38400 Saint-Martin-d'Hères » et « 38400 ST MARTIN D HERES » : la même commune, sans casse, accent, tiret ni apostrophe.
        static string Adresse(string texte)
        {
            var lettres = string.Concat(texte.Normalize(System.Text.NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                                                                                           .Select(c => char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : ' '));
            return string.Join(' ', lettres.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(m => m switch { "SAINT" => "ST", "SAINTE" => "STE", _ => m }));
        }
    }

    /// <summary>Les tables de la fiche, telles que la base V3 de développement les porte : la première partie de Jeux/informations-dossier.sql.</summary>
    public static async Task<int> EcrireTablesAsync()
    {
        var (d, connexion) = await DonneesAsync();
        await using var v3 = await OuvrirAsync(connexion(d.BaseV3));
        foreach (var table in TablesV2.Select(t => t.Table).Where(t => t != "DOSSIER_RCS"))
        {
            await using var cmd = new SqlCommand("""
                SELECT c.name, ty.name, c.max_length, CASE WHEN ic.column_id IS NULL THEN 0 ELSE 1 END FROM sys.columns AS c JOIN sys.types AS ty ON ty.user_type_id = c.user_type_id
                LEFT JOIN sys.indexes AS i ON i.object_id = c.object_id AND i.is_primary_key = 1 LEFT JOIN sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.column_id = c.column_id
                WHERE c.object_id = OBJECT_ID('v2.' + @t) ORDER BY c.column_id
                """, v3);
            cmd.Parameters.AddWithValue("@t", table);
            var colonnes = new List<string>();
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                colonnes.Add($"{r.GetString(0)} {r.GetString(1)}{(r.GetString(1) is "varchar" or "char" ? $"({(r.GetInt16(2) == -1 ? "max" : r.GetInt16(2))})" : "")}{(r.GetInt32(3) == 1 ? " NOT NULL PRIMARY KEY" : "")}");
            Console.WriteLine($"CREATE TABLE v2.{table} ({string.Join(", ", colonnes)});");
        }
        return 0;
    }
}
