using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Echanges;

// Le Kbis XML complet (KbisXml.cs) face a celui que RIG v2 a garde dans KBIS_XML.
//
// RIG_DEV garde le XML des derniers Kbis composes depuis le 20/03/2026 (les plus anciens sont en GED). Le banc TIRE AU SORT des dossiers non modifies depuis leur Kbis (ordre par empreinte du numero : le meme tirage a
// chaque passage), recopie leurs lignes dans une base jetable sous les noms de la V3, et compare le texte entier. « RIGV3_KBIS_TOUS=1 » : tous les dossiers.
internal static partial class BancInfogreffe
{
    private const int TiragesKbis = 100;

    private const string ColonnesAdresseV2 = "SELECT ADRBS_ID_ADRBS AS Id, ADRBS_PRE_ADRESSE AS PreAdresse, ADRBS_NUM_VOIE AS NumeroVoie, ADRBS_COMPLEMENT_NO AS ComplementNumero, ADRBS_TYPE_VOIE AS TypeVoie, ADRBS_NOM_VOIE AS NomVoie, " +
        "ADRBS_BOITE_POSTALE AS BoitePostale, ADRBS_SUITE_ADRESSE AS SuiteAdresse, ADRBS_CODE_POSTAL AS CodePostal, ADRBS_LOCALITE_POSTALE AS Localite, ADRBS_CEDEX AS Cedex, ADRBS_PAYS AS Pays, ADRBS_CODE_INSEE AS CodeInsee FROM dbo.ADRESSE_BASE";

    private static async Task KbisAsync(SqlConnection rig)
    {
        var tous = Environment.GetEnvironmentVariable("RIGV3_KBIS_TOUS") == "1";
        await using var jetable = await BaseJetable.CreerAsync("InfogreffeKbis");
        await using var bg = new SqlConnection(jetable.Connexion);
        await bg.OpenAsync();
        var kbis = await KbisTiresAsync(rig, tous ? 100000 : TiragesKbis);
        await RemplirKbisAsync(rig, bg, string.Join(',', kbis.Select(k => (int)k[1]!)));
        // Les Kbis du 24/03/2026 sont ceux de la production (greffe 3801, transmis a Infogreffe) ; les suivants sortent d'un poste d'essai qui signe « 9995 », nomme « . » dans tous ses Kbis.
        await Sql(bg, "UPDATE ref.Greffe SET Ville = '.' WHERE Code = '9995'");
        var listes = await ListesKbis.LireAsync(bg, default);
        var (identiques, anciens, ecarts) = (0, 0, new List<(int Id, string Quoi)>());
        foreach (var k in kbis)
        {
            var id = (int)k[1]!;
            var attendu = (string)k[2]!;
            var rendu = ComposeurKbisXml.TexteDeBase(ComposeurKbisXml.Composer((await DossierKbis.LireAsync(bg, id, default))!, listes, Regex.Match(attendu, "<Greffe>([^<]+)</Greffe>").Groups[1].Value, new ReglagesKbis()));
            // L'ordre des trois espaces de noms de la racine depend de l'ordinateur qui compose, pas du dossier.
            static string Corps(string xml) => xml[(xml.IndexOf("<VersionSchema>", StringComparison.Ordinal))..].TrimEnd();
            if (Corps(attendu) == Corps(rendu)) identiques++;
            else if (Corps(attendu) == Corps(rendu = AvantRegleDeDiffusion(attendu, rendu))) anciens++;
            else ecarts.Add((id, EcartKbis(attendu, rendu)));
            if (Environment.GetEnvironmentVariable("RIGV3_KBIS_ECARTS") is { Length: > 0 } dossier && Corps(attendu) != Corps(rendu))
            {
                Directory.CreateDirectory(dossier);
                await File.WriteAllTextAsync(Path.Combine(dossier, id + ".v2.xml"), attendu);
                await File.WriteAllTextAsync(Path.Combine(dossier, id + ".v3.xml"), rendu);
            }
        }
        foreach (var g in ecarts.GroupBy(e => Regex.Replace(e.Quoi, " « .*", "")).OrderByDescending(g => g.Count()).Take(25)) Console.WriteLine($"INFO  : Kbis, écart sur {g.Count()} dossier(s) : {g.First().Quoi} (dossiers {string.Join(", ", g.Take(4).Select(e => e.Id))})");
        Exiger(identiques + anciens >= kbis.Count * 0.9, $"Kbis XML complet : {identiques + anciens}/{kbis.Count} dossiers tirés au sort rendus caractère pour caractère comme RIG v2, dont {anciens} composés par une version d'avant la règle des dépôts confidentiels");
    }

    /// <summary>Les derniers Kbis des dossiers non modifies depuis, au sort.</summary>
    private static Task<List<object?[]>> KbisTiresAsync(SqlConnection rig, int combien) => Lignes(rig, $"""
        SELECT TOP ({combien}) k.KBIS_ID_KBIS, k.KBIS_ID_DSRCS, k.KBIS_XML FROM dbo.KBIS_XML AS k JOIN dbo.DOSSIER_RCS AS d ON d.DSSRC_ID_DSRCS = k.KBIS_ID_DSRCS
        WHERE k.KBIS_IS_LAST = 1 AND k.KBIS_XML IS NOT NULL AND (d.DSSRC_DATE_MAJ IS NULL OR d.DSSRC_DATE_MAJ <= DATEADD(minute, 2, k.KBIS_DATE_GENERATION))
        ORDER BY HASHBYTES('MD5', CONVERT(varchar(20), k.KBIS_ID_DSRCS))
        """);

    /// <summary>
    /// RIG v2 dit « non diffusable » un depot d'actes confidentiel depuis le 25/05/2026 (RigMetier, PR 472, fiche 826) ; la production du 24/03/2026 et des postes non mis a jour le disaient encore
    /// diffusable. La V3 suit la regle d'aujourd'hui. Seul ce mot est remis comme avant, seulement pour un depot que la V3 dit confidentiel et que ce Kbis-la disait diffusable ; tout le reste se compare.
    /// </summary>
    private static string AvantRegleDeDiffusion(string attendu, string rendu)
    {
        const string depot = @"<NumeroDepot>(?<n>[^<]+)</NumeroDepot>(?<suite>\s*(?:<IdentifiantDeclarationAffectationPatrimoine>[^<]*</IdentifiantDeclarationAffectationPatrimoine>\s*)?<Diffusable>)";
        var diffusables = Regex.Matches(attendu, depot + "true<").Select(m => m.Groups["n"].Value).ToHashSet();
        return Regex.Replace(rendu, depot + "false<", m => diffusables.Contains(m.Groups["n"].Value) ? m.Value[..^"false<".Length] + "true<" : m.Value);
    }

    /// <summary>Le premier endroit ou deux Kbis different : son chemin ; jamais une valeur qui nomme quelqu'un.</summary>
    private static string EcartKbis(string attendu, string rendu)
    {
        static List<(string Chemin, string Valeur)> Noeuds(string xml) => [.. XDocument.Parse(xml).Descendants().Select(e => (string.Join('/', e.AncestorsAndSelf().Reverse().Skip(1).Select(a => a.Name.LocalName)), e.HasElements ? "" : e.Value))];
        var (a, r) = (Noeuds(attendu), Noeuds(rendu));
        for (var i = 0; i < Math.Max(a.Count, r.Count); i++)
        {
            var (x, y) = (a.ElementAtOrDefault(i), r.ElementAtOrDefault(i));
            if (x != y) return x.Chemin != y.Chemin ? $"V2 {x.Chemin ?? "(fin)"}, V3 {y.Chemin ?? "(fin)"}" : $"{x.Chemin}{(Regex.IsMatch(x.Chemin, "Nom|Prenom|Ligne|Denomination|Naissance|Texte") ? $" « {x.Valeur.Length} et {y.Valeur.Length} caractères »" : $" « {x.Valeur} » et « {y.Valeur} »")}";
        }
        return "mise en forme du texte";
    }

    /// <summary>Les listes de codes des Kbis, dans une base neuve.</summary>
    private static async Task RemplirListesKbisAsync(SqlConnection rig, SqlConnection bg)
    {
        foreach (var schema in new[] { "ref", "rcs", "edi", "v2" }) await Sql(bg, $"CREATE SCHEMA {schema}");
        foreach (var table in new[] { "PAYS", "NATIONALITE", "CIVILITE", "FORME_JURIDIQUE_UTI", "CODE_GREFFE", "TYPE_GREFFE", "TYPE_VOIE", "DEPARTEMENT", "MONNAIE", "CODE_NAF", "CODE_APE", "COMMUNE", "INFO_GREFFE", "TYPE_ADRESSE", "FONCTION_DIRIGEANT",
                     "CODE_DUREE_SOCIETE", "CODE_MENTION", "CODE_EVENEMENT_RCS", "ABREGE_PIECE", "CATEGORIE_DEPOT", "DIVERGENCE_REFERENCE", "ORIGINE_FONDS", "MODE_EXPLOITATION", "ROLE_ENTOURAGE", "DESTINATION_ETBLS_CFE", "TYPE_REGISTRE", "MODE_ARRIVEE" })
            await RecopierAsync(rig, ModeleNeuf.DeV2(table)!.SourceV2, bg, ModeleNeuf.DeV2(table)!.Cible);
        await RecopierAsync(rig, "SELECT * FROM dbo.JOURNAL_ANNONCES", bg, "edi.JournalAnnonces");
        // La copie met tout texte en nvarchar(max) : trier les communes demandait 427 Mo d'un coup au serveur partage (369 disponibles le 25/12/2026), la lecture expirait et faisait attendre les autres.
        foreach (var colonne in new[] { "Nom", "NomMinuscule", "CodePostal", "CodeInsee", "CodeGreffe", "Departement" }) await Sql(bg, $"ALTER TABLE ref.Commune ALTER COLUMN {colonne} nvarchar(100) NULL");
    }

    /// <summary>Les lignes de RIG_DEV de ces dossiers, sous les noms de la V3 : les cartes de l'import pour les tables et les vues, la table V2 pour celles qui y sont encore.</summary>
    private static async Task RemplirKbisAsync(SqlConnection rig, SqlConnection bg, string dossiers)
    {
        await RemplirListesKbisAsync(rig, bg);

        const string actions = "SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({0})", depots = "SELECT ACTRC_ID_DPTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({0})",
            etablissements = "SELECT ETBLS_ID_ETBLS FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS IN ({0})", dirigeants = "SELECT DRGNT_ID_DRGNT FROM dbo.DIRIGEANT WHERE DRGNT_ID_DSRCS IN ({0})";
        string De(string sql) => string.Format(C, sql, dossiers);
        // Une table neuve qui reunit deux tables de RIG v2 : les deux lots, chacun sous ses colonnes.
        async Task UnirAsync(string cible, string premier, string second)
        {
            await RecopierAsync(rig, premier, bg, cible);
            await RecopierAsync(rig, second, bg, cible + "2");
            async Task<List<string>> NomsAsync(string table) => [.. (await Lignes(bg, $"SELECT name FROM sys.columns WHERE object_id = OBJECT_ID('{table}')")).Select(l => (string)l[0]!)];
            var noms = await NomsAsync(cible + "2");
            foreach (var absente in noms.Except(await NomsAsync(cible), StringComparer.OrdinalIgnoreCase))
                await Sql(bg, $"DECLARE @s nvarchar(300) = (SELECT CONCAT('ALTER TABLE {cible} ADD {absente} ', TYPE_NAME(user_type_id), CASE WHEN TYPE_NAME(user_type_id) = 'nvarchar' THEN '(max)' WHEN TYPE_NAME(user_type_id) = 'decimal' THEN '(18, 4)' END, ' NULL') FROM sys.columns WHERE object_id = OBJECT_ID('{cible}2') AND name = '{absente}'); EXEC (@s);");
            await Sql(bg, $"INSERT INTO {cible} ({string.Join(", ", noms)}) SELECT {string.Join(", ", noms)} FROM {cible}2; DROP TABLE {cible}2;");
        }
        foreach (var (table, filtre) in new[]
                 {
                     ("DOSSIER_RCS", "DSSRC_ID_DSRCS IN ({0})"), ("INSCRIT_PM", "INSPM_ID_DSRCS IN ({0})"), ("INSCRIT_PP", "INSPP_ID_DSRCS IN ({0})"), ("MENTION_OBSERVATION", "MNTOB_ID_DSRCS IN ({0})"), ("ACTION_RCS", "ACTRC_ID_DSRCS IN ({0})"),
                     ("INSCRIPTION_RCS", "INSRC_ID_INSRC IN (SELECT ACTRC_ID_INSRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({0}))"), ("EVENEMENT_RCS", $"EVNRC_ID_ACTRC IN ({actions})"), ("DEPOT_RCS", $"DPTRC_ID_DPTRC IN ({depots})"),
                     ("ACTE_DEPOSE", $"ACTDP_ID_DPTRC IN ({depots})"), ("EXERCICE", "EXRCC_ID_DSRCS IN ({0})"), ("DIVERGENCE", "DIVER_ID_DSRCS IN ({0})"), ("DIVERGENCE_DETAIL", "DIVDET_ID_DIVER IN (SELECT DIVER_ID_DIVER FROM dbo.DIVERGENCE WHERE DIVER_ID_DSRCS IN ({0}))"),
                     ("ETABLISSEMENT", "ETBLS_ID_DSRCS IN ({0})"), ("HORS_RESSORT", "HRRSS_ID_DSRCS IN ({0})"), ("AFFECTATION_PATRIMOINE", "AFFPA_ID_DSRCS IN ({0})"),
                     ("PASSAGE_CFE", "PSSGC_ID_PSSCF IN (SELECT ACTRC_ID_PSSCF FROM dbo.ACTION_RCS WHERE ACTRC_ID_DSRCS IN ({0}))"),
                 })
            await RecopierAsync(rig, $"{ModeleNeuf.DeV2(table)!.SourceV2} WHERE {De(filtre)}", bg, ModeleNeuf.DeV2(table)!.Cible);
        await RecopierAsync(rig, De("SELECT INSPM_ID_DSRCS AS IdDossier, INSPM_DATE_AGREMENT AS DateAgrement FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS IN ({0})"), bg, "rcs.DossierMorale");
        const string civil = "{1}_CIVILITE AS Civilite, {1}_PATRONYME AS Patronyme, {1}_PRENOMS_ETAT_CIVIL AS Prenoms, {1}_NOM_USAGE AS NomUsage, {1}_DATE_NAISSANCE AS DateNaissance, {1}_LIEU_NAISSANCE AS LieuNaissance, {1}_DEPARTEMENT_NAISS AS DepartementNaissance, {1}_ARROND_NAISSANCE AS ArrondissementNaissance, {1}_PAYS AS PaysNaissance, {1}_NATIONALITE AS Nationalite, ";
        string Civil(string prefixe) => civil.Replace("{1}", prefixe, StringComparison.Ordinal);
        await RecopierAsync(rig, De("SELECT DRGNT_ID_DRGNT AS Id, DRGNT_ID_DSRCS AS IdDossier, DRGNT_NUM_ORDRE AS Ordre, DRGNT_NUM_INFOGREFFE AS NumeroInfogreffe, DRGNT_ID_ACTRC AS IdAction, CONVERT(bit, CASE WHEN DRGPM_ID_DRGPM IS NULL THEN 1 ELSE 0 END) AS EstPhysique, " +
            "DRGNT_SUPPRIME AS EstSupprime, DRGNT_ADRESSE_OCCULTEE AS EstAdresseOccultee, DRGNT_FONCTION_DIRIGEANT AS Fonction, DRGNT_DATE_ENTREE AS DateEntree, DRGNT_SUPPRIM_DATE_FIN AS DateFin, " + Civil("DRGPP") +
            "COALESCE(DRGPM_ENGAGE_STE, DRGPP_ENGAGE_STE) AS EngagementSociete, DRGPP_TYPE_CONJOINT AS TypeConjoint, DRGPP_ID_MTRMN AS IdSituationMatrimoniale, COALESCE(DRGPM_TEXTE_RPPM, DRGPP_TEXTE_RPPP) AS TexteRepresentation, " +
            "DRGPP_DATE_NAISSANCE_NC AS NaissanceNonControlee, DRGPP_PSEUDONYME AS Pseudonyme, DRGPP_PRENOM_PSEUDO AS PrenomPseudonyme, DRGPM_DENOMINATION_USAGE AS Denomination, DRGPM_SIGLE AS Sigle, DRGPM_FORME_JURIDIQUE_UTI AS FormeJuridique, " +
            "ISNULL(DRGPM_ASSOCIE_UNIQUE, 0) AS EstAssocieUnique, DRGPM_NUM_SIREN AS Siren, DRGPM_CODE_GREFFE AS CodeGreffe, DRGNT_ID_ADRBS AS IdAdresse " +
            "FROM dbo.DIRIGEANT LEFT JOIN dbo.DIRIGEANT_PP ON DRGPP_ID_DRGNT = DRGNT_ID_DRGNT LEFT JOIN dbo.DIRIGEANT_PM ON DRGPM_ID_DRGNT = DRGNT_ID_DRGNT WHERE DRGNT_ID_DSRCS IN ({0})"), bg, "rcs.DirigeantNomme");
        await Sql(bg, "SELECT Id, IdDossier, NumeroInfogreffe INTO rcs.Dirigeant FROM rcs.DirigeantNomme");
        await RecopierAsync(rig, De("SELECT RPPM_ID_RPPM AS Id, DRGPM_ID_DRGNT AS IdDirigeant, RPPM_NUM_ORDRE AS Ordre, RPPM_SUPPRIME AS EstSupprime, RPPM_ADRESSE_OCCULTEE AS EstAdresseOccultee, " + Civil("RPPM") +
            "RPPM_DENOMINATION AS Denomination, RPPM_FORME_JURIDIQUE_UTI AS FormeJuridique, RPPM_NUM_SIREN AS Siren, RPPM_CODE_GREFFE AS CodeGreffe, RPPM_ID_ADRBS AS IdAdresse FROM dbo.REPRESENTANT_PM JOIN dbo.DIRIGEANT_PM ON DRGPM_ID_DRGPM = RPPM_ID_DRGPM " +
            $"WHERE DRGPM_ID_DRGNT IN ({dirigeants})"), bg, "rcs.RepresentantNomme");
        await RecopierAsync(rig, De("SELECT MTRMN_ID_MTRMN AS Id, INSPP_ID_DSRCS AS IdDossier, MTRMN_ADRESSE_OCCULTEE AS EstAdresseOccultee, MTRMN_CIVILITE AS Civilite, MTRMN_NOM_CONJOINT AS Patronyme, MTRMN_PRENOMS_CONJOINT AS Prenoms, " +
            "MTRMN_NOM_USAGE_CONJOINT AS NomUsage, MTRMN_DATE_NAISSANCE AS DateNaissance, MTRMN_DATE_NAISSANCE_NC AS NaissanceNonControlee, MTRMN_LIEU_NAISSANCE_CONJ AS LieuNaissance, MTRMN_DEPART_NAISS_CONJ AS DepartementNaissance, " +
            "MTRMN_ARROND_NAISS_CONJ AS ArrondissementNaissance, MTRMN_PAYS AS PaysSituation, MTRMN_PAYS_2 AS PaysNaissance, MTRMN_NATIONALITE AS Nationalite, MTRMN_ID_ADRBS AS IdAdresse FROM dbo.SITUATION_MATRIMO LEFT JOIN dbo.INSCRIT_PP ON INSPP_ID_INSPP = MTRMN_ID_INSPP " +
            $"WHERE INSPP_ID_DSRCS IN ({{0}}) OR MTRMN_ID_MTRMN IN (SELECT DRGPP_ID_MTRMN FROM dbo.DIRIGEANT_PP WHERE DRGPP_ID_DRGNT IN ({dirigeants}))"), bg, "rcs.SituationNommee");
        var parts = ReglesBeneficiaires.Parts.Select(p => $"CAST(BENMC_{p.V2} AS decimal(9, 4)) AS {p.V3}").Concat(ReglesBeneficiaires.Pouvoirs.Select(p => $"BENMC_{p.V2} AS {p.V3}"));
        await RecopierAsync(rig, $"{ModeleNeuf.DeV2("BENEFICIAIRE_EFFECTIF")!.SourceV2.Replace(" FROM ", $", {string.Join(", ", parts)}, BENMC_CODE_GREFFE AS CodeGreffe, BENMC_PLACOLL_DELEG AS EstGestionDeleguee, BENMC_DENOMINATION AS DenominationGestion, " +
            "BENMC_NUM_SIREN AS SirenGestion, BENMC_ID_ADRBS AS IdAdresseGestion FROM ", StringComparison.Ordinal)} LEFT JOIN dbo.BEN_EFFEC_MODAL_CTRL ON BENMC_ID_BENEF = BENEF_ID_BENEF WHERE BENEF_ID_DSRCS IN ({dossiers})", bg, "rcs.BeneficiaireNomme");

        // Ce que RIG v2 pointait depuis l'etablissement (son activite, l'origine de son fonds, leur entourage) dit au modele neuf son dossier et son etablissement (registre.md § 8).
        const string lieux = "(SELECT ETBLS_ID_ETBLS AS IdEtablissement, ETBLS_ID_DSRCS AS IdDossier, ETBLS_ID_ACTVT AS Activite, ETBLS_ID_MTFND AS Mutation, ETBLS_ID_LOI56 AS Location FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_DSRCS IN ({0})) AS l";
        static string Colonnes(string table) => ModeleNeuf.DeV2(table)!.SourceV2.Split(" FROM ")[0]["SELECT ".Length..];
        const string branche = "SELECT BRACT_ID_ANACT AS Branche, l.IdEtablissement, l.IdDossier FROM dbo.BRANCHE_ACTIVITE JOIN " + lieux + " ON l.IdEtablissement = BRACT_ID_ETBLS";
        string DuFonds(string table, string prefixe, string cle) => $"(SELECT v.*, COALESCE(l.IdEtablissement, b.IdEtablissement) AS IdEtablissement, COALESCE(l.IdDossier, b.IdDossier) AS IdDossier FROM dbo.{table} AS v LEFT JOIN {lieux} ON l.{cle} = v.{prefixe} " +
            $"LEFT JOIN ({branche}) AS b ON b.Branche = v.{prefixe.Split('_')[0]}_ID_ANACT WHERE COALESCE(l.IdDossier, b.IdDossier) IS NOT NULL) AS o";
        string mutations = DuFonds("MUTATION_FONDS", "MTFND_ID_MTFND", "Mutation"), locations = DuFonds("LOI_1956", "LOI56_ID_LOI56", "Location");
        await UnirAsync("rcs.Activite", De($"SELECT {Colonnes("ACTIVITE").Replace("ACTVT_ID_DSRCS AS IdDossier", "COALESCE(l.IdDossier, ACTVT_ID_DSRCS) AS IdDossier", StringComparison.Ordinal)}, l.IdEtablissement FROM dbo.ACTIVITE LEFT JOIN {lieux} ON l.Activite = ACTVT_ID_ACTVT WHERE ACTVT_ID_DSRCS IN ({{0}}) OR l.IdDossier IS NOT NULL"),
            De($"SELECT {Colonnes("BRANCHE_ACTIVITE")}, l.IdDossier, N'Branche' AS Niveau FROM dbo.BRANCHE_ACTIVITE JOIN {lieux} ON l.IdEtablissement = BRACT_ID_ETBLS"));
        await UnirAsync("rcs.OrigineFonds", De($"SELECT {Colonnes("MUTATION_FONDS")}, IdEtablissement, N'Mutation' AS Nature FROM {mutations}"), De($"SELECT {Colonnes("LOI_1956")}, IdEtablissement, N'LocationGerance' AS Nature FROM {locations}"));
        await RecopierAsync(rig, De($"SELECT {Colonnes("ACTIVITE_CONDITIONS_EXERCICE").Replace("ACTCE_ID_ETBLS AS IdEtablissement", "COALESCE(ACTCE_ID_ETBLS, b.IdEtablissement) AS IdEtablissement", StringComparison.Ordinal)} FROM dbo.ACTIVITE_CONDITIONS_EXERCICE LEFT JOIN ({branche}) AS b ON b.Branche = ACTCE_ID_ANACT " +
            $"WHERE ACTCE_ID_ETBLS IN ({etablissements}) OR b.Branche IS NOT NULL"), bg, "rcs.ConditionExercice");
        await RecopierAsync(rig, De($"SELECT NODOMPM_NOMDOMAINE AS Nom, NODOMPM_ETAT AS Etat, INSPM_ID_DSRCS AS IdDossier, CAST(NULL AS int) AS IdEtablissement FROM dbo.NOMDOMAINE_PM JOIN dbo.INSCRIT_PM ON INSPM_ID_INSPM = NODOMPM_ID_INSPM WHERE NODOMPM_NOMDOMAINE <> '' AND INSPM_ID_DSRCS IN ({{0}}) " +
            "UNION ALL SELECT ETBLS_NOM_DOMAINE, NULL, ETBLS_ID_DSRCS, ETBLS_ID_ETBLS FROM dbo.ETABLISSEMENT WHERE ETBLS_NOM_DOMAINE <> '' AND ETBLS_ID_DSRCS IN ({0})"), bg, "rcs.NomDomaine");
        string Ids(List<int> lus) => string.Join(',', lus.Distinct().Prepend(-1));
        var entourage = Colonnes("ENTOURAGE").Replace("ENTRG_ID_INSPM AS IdDossier", "COALESCE(e.IdDossier, b.IdDossier, m.INSPM_ID_DSRCS, f.IdDossier) AS IdDossier", StringComparison.Ordinal)
            .Replace("ENTRG_ID_ETBLS AS IdEtablissement", "COALESCE(e.IdEtablissement, b.IdEtablissement) AS IdEtablissement", StringComparison.Ordinal);
        await RecopierAsync(rig, De($"SELECT {entourage} FROM dbo.ENTOURAGE LEFT JOIN {lieux.Replace(" AS l", " AS e", StringComparison.Ordinal)} ON e.IdEtablissement = ENTRG_ID_ETBLS LEFT JOIN ({branche}) AS b ON b.Branche = ENTRG_ID_ANACT " +
            "LEFT JOIN dbo.INSCRIT_PM AS m ON m.INSPM_ID_INSPM = ENTRG_ID_INSPM AND m.INSPM_ID_DSRCS IN ({0}) " +
            $"OUTER APPLY (SELECT TOP (1) x.IdDossier FROM (SELECT MTFND_ID_ENTRG AS Qui, IdDossier FROM {mutations} UNION ALL SELECT LOI56_ID_ENTRG, IdDossier FROM {locations}) AS x WHERE x.Qui = ENTRG_ID_ENTRG) AS f " +
            "WHERE COALESCE(e.IdDossier, b.IdDossier, m.INSPM_ID_DSRCS, f.IdDossier) IS NOT NULL"), bg, "rcs.EntourageNomme");
        await RecopierAsync(rig, De($"SELECT DMND_ID_DMND AS Id, DMND_ID_ACTRC AS IdAction, DMND_ID_ARRV AS IdArrivee, DMND_ID_DSRCS AS IdDossier, DMND_ETAT_DEMANDE AS Etat, DMND_DATE_VALIDATION AS ValideeLe, DMND_CODE_PROSS AS CodeFonction FROM dbo.DEMANDE WHERE DMND_ID_ACTRC IN ({actions})"), bg, "rcs.DemandeLiee");
        await RecopierAsync(rig, $"SELECT ARRV_ID_ARRV AS Id, ARRV_MODE_ARRIVEE AS ModeArrivee FROM dbo.ARRIVEE WHERE ARRV_ID_ARRV IN ({Ids(await Entiers(bg, "SELECT IdArrivee FROM rcs.DemandeLiee WHERE IdArrivee IS NOT NULL"))})", bg, "rcs.Arrivee");
        var adresses = Ids(await Entiers(bg, "SELECT IdAdresseDomicile FROM rcs.InscritPhysique UNION SELECT IdAdresse FROM rcs.DirigeantNomme UNION SELECT IdAdresse FROM rcs.RepresentantNomme UNION SELECT IdAdresse FROM rcs.SituationNommee UNION SELECT IdAdresse FROM rcs.BeneficiaireNomme UNION " +
            "SELECT IdAdresseGestion FROM rcs.BeneficiaireNomme UNION SELECT IdAdresse FROM rcs.Etablissement UNION SELECT IdAdresse FROM rcs.EntourageNomme UNION SELECT IdAdresse FROM rcs.ImmatriculationExterieure UNION SELECT IdAdresse FROM rcs.PatrimoineAffecte"));
        await RecopierAsync(rig, $"{ColonnesAdresseV2} WHERE ADRBS_ID_ADRBS IN ({adresses})", bg, "rcs.Adresse");
    }
}
