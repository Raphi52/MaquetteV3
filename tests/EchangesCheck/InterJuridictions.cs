using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Echanges;

// L'INTERCONNEXION DES JURIDICTIONS (lot 18 du plan-30d57fd7, Serveur/Socle/Echanges/InterJuridictions*.cs) : « EchangesCheck --interjct [extraction] [n] ».
// De vrais cas du greffe 3801 tirés au sort dans RIG_DEV (RIGV3_GRAINE rejoue le tirage) : RIG v2, compilé tel quel (OracleV2/OracleInterjct.proj), les extrait d'une copie locale de leurs lignes ; la V3 les
// extrait de ses tables neuves, remplies depuis la même copie par les règles de l'import. Le flux, le fichier et les marques laissées en base sont comparés. Un cas ne se nomme que par son identifiant.
internal static partial class BancDemat
{
    /// <summary>Le sort : « {0} » la graine, « {1} » le numéro de la ligne.</summary>
    private const string Tirage = "HASHBYTES('SHA1', CONCAT(N'{0}', {1}))";

    /// <summary>Ce qu'une extraction compare : son nom au témoin, les lignes que RIG v2 trouverait à envoyer (numéro, choix), les tables copiées avec leurs lignes (« @cas » : les numéros tirés), et les marques laissées en base,
    /// lues à l'identique des deux côtés (une colonne « cas » vide : la marque est à tous).</summary>
    private sealed record EssaiInterjct(string Nom, string Numero, string AEnvoyer, (string Table, string Filtre)[] Lignes, (string Quoi, string V2, string V3)[] Marques,
        string? Preparer = null, string RigV3 = "RigId");

    private static IReadOnlyList<EssaiInterjct> EssaisInterjct =>
    [
        new("AFFAIRE", "INSTN_ID_INSTN", "dbo.INSTANCE WHERE INSTN_NATURE_AFFAIRE NOT IN ('X', '') AND INSTN_TYPE_INSTANCE IN ('07', '08', '09', 'JC', 'RP', 'IP') AND INSTN_TOP_EXPERIAN = 0",
            [.. LignesInstance("INSTN_ID_INSTN IN (@cas)")],
            [
                ("affaire", "SELECT INSTN_ID_INSTN cas, CONCAT(INSTN_TOP_EXPERIAN, '|', CONVERT(date, INSTN_DATE_EXPERIAN), '|', CONVERT(date, INSTN_DATE_MAJ_INFOG)) v FROM dbo.INSTANCE", "SELECT INSTN_ID_INSTN cas, CONCAT(INSTN_TOP_EXPERIAN, '|', CONVERT(date, INSTN_DATE_EXPERIAN), '|', CONVERT(date, INSTN_DATE_MAJ_INFOG)) v FROM jeu.InstanceV2"),
                ("historique", $"SELECT EXPHC_INSTN_ID_INSTN cas, {Historique} v FROM dbo.EXPERIAN_HISTO_CENTRALISATION", $"SELECT EXPHC_INSTN_ID_INSTN cas, {Historique} v FROM v2.EXPERIAN_HISTO_CENTRALISATION"),
                ("ordre des parties", "SELECT PRT_ID_INSTN cas, CONCAT(PRT_ID_PRT, '=', PRT_NUM_ORDRE) v FROM dbo.PARTIE", "SELECT PRT_ID_INSTN cas, CONCAT(PRT_ID_PRT, '=', PRT_NUM_ORDRE) v FROM jeu.PartieNommeeV2"),
                ("audiences", "SELECT NULL cas, CONCAT(AUDNC_ID_ADNC, '=', AUDNC_TOP_DIFFUSION) v FROM dbo.AUDIENCE_CABINET", "SELECT NULL cas, CONCAT(Id, '=', EstDiffusee) v FROM pcol.Audience"),
                .. ListesMarquees,
            ]),
        new("AUDIENCE", "AUDNC_ID_ADNC", "dbo.AUDIENCE_CABINET WHERE AUDNC_TOP_DIFFUSION = 0",
            [
                ("AUDIENCE_CABINET", "AUDNC_ID_ADNC IN (@cas)"), ("COMPOSITION", "CMPST_ID_ADNC IN (@cas)"), ("SIEGER", "SGR_ID_CMAUD IN (SELECT CMPST_ID_CMAUD FROM dbo.COMPOSITION WHERE CMPST_ID_ADNC IN (@cas))"),
            ],
            [
                ("audience", "SELECT AUDNC_ID_ADNC cas, CONCAT(AUDNC_TOP_DIFFUSION, '|', CONVERT(date, AUDNC_DATE_DIFFUSION)) v FROM dbo.AUDIENCE_CABINET", "SELECT Id cas, CONCAT(EstDiffusee, '|', CONVERT(date, DiffuseeLe)) v FROM pcol.Audience"),
                .. ListesMarquees,
            ]),
        new("AFFAIRE_PC", "PRCLL_ID_PRCLL", "dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_EXTERIEUR = 0 AND PRCLL_TOP_EXPERIAN = 0 AND COALESCE(PRCLL_DATE_TRAITEMENT_SORTIE_CRISE, PRCLL_DATE_RETABL_PROF, PRCLL_DATE_SAUVEGARDE, PRCLL_DATE_OUVERTURE) <= GETDATE()",
            [.. LignesSuivies("PROCEDURE_COLLECTIVE", "PRCLL", "@cas")], [MarquesSuivies("PROCEDURE_COLLECTIVE", "PRCLL"), .. ListesMarquees]),
        new("AFFAIRE_PRV", "PREVE_ID_PREVE", "dbo.PREVENTION WHERE PREVE_TOP_EXPERIAN = 0 AND COALESCE(PREVE_DATE_OUVERTURE, PREVE_DATE_SOLUTION) <= GETDATE()",
            [.. LignesSuivies("PREVENTION", "PREVE", "@cas")], [MarquesSuivies("PREVENTION", "PREVE"), .. ListesMarquees]),
        // Un dépôt attend le départ de sa procédure : 2 seulement des 486 à envoyer de RIG_DEV sont dans ce cas. La copie dit les procédures parties, comme après le premier fichier du soir.
        new("AFFAIRE_DEP", "DPTPC_ID_DPTPC", """
            dbo.DEPOT_PC JOIN dbo.EVENEMENT_PROCEDURE ON EVNPR_ID_EVNPR = DPTPC_ID_EVNPR JOIN dbo.PROCEDURE_COLLECTIVE ON PRCLL_ID_PRCLL = EVNPR_ID_PRCLL
            WHERE DPTPC_CATEGORIE_DEPOT IS NOT NULL AND DPTPC_NUM_DEPOT IS NOT NULL AND DPTPC_DATE <= GETDATE() AND DPTPC_TOP_EXPERIAN = 0 AND PRCLL_NUM_PC IS NOT NULL
            """,
            [.. LignesDepot("PROCEDURE_COLLECTIVE", "PRCLL")], [MarquesSuivies("DEPOT_PC", "DPTPC"), .. ListesMarquees], "UPDATE dbo.PROCEDURE_COLLECTIVE SET PRCLL_DATE_EXPERIAN = '20240101' WHERE PRCLL_DATE_EXPERIAN IS NULL"),
        // Aucune prévention n'est jamais partie (InterJuridictions.Extractions) : ses dépôts attendraient toujours. La copie les dit parties.
        new("AFFAIRE_DPR", "DPTPC_ID_DPTPC", """
            dbo.DEPOT_PC JOIN dbo.EVENEMENT_PROCEDURE ON EVNPR_ID_EVNPR = DPTPC_ID_EVNPR JOIN dbo.PREVENTION ON PREVE_ID_PREVE = EVNPR_ID_PREVE
            WHERE DPTPC_CATEGORIE_DEPOT IS NOT NULL AND DPTPC_NUM_DEPOT IS NOT NULL AND DPTPC_DATE <= GETDATE() AND PREVE_NUM_PRV IS NOT NULL
            """,
            [.. LignesDepot("PREVENTION", "PREVE")], [MarquesSuivies("DEPOT_PC", "DPTPC"), .. ListesMarquees], "UPDATE dbo.PREVENTION SET PREVE_DATE_EXPERIAN = '20240101'; UPDATE dbo.DEPOT_PC SET DPTPC_TOP_EXPERIAN = 0"),
        // Les 207 audiences supprimées du greffe sont déjà parties : la copie remet celles tirées à envoyer.
        new("AUDIENC_SUP", "AUDNCS_ID_AUDNCS", "dbo.AUDIENCE_CABINET_SUPPRIMEE", [("AUDIENCE_CABINET_SUPPRIMEE", "AUDNCS_ID_AUDNCS IN (@cas)")],
            [
                ("suppression", "SELECT AUDNCS_ID_AUDNCS cas, CONCAT(AUDNCS_TOP_DIFFUSION, '|', CONVERT(date, AUDNCS_DATE_DIFFUSION)) v FROM dbo.AUDIENCE_CABINET_SUPPRIMEE",
                    "SELECT l.IdV2 cas, CONCAT(ISNULL(e.EstEnvoye, 0), '|', CONVERT(date, e.EnvoyeLe)) v FROM soc.LigneSupprimee l LEFT JOIN edi.EnvoiListe e ON e.Liste = 'AUDIENCE_CABINET_SUPPRIMEE' AND e.CodeGreffe = CONVERT(nvarchar(20), l.IdLigne)"),
                .. ListesMarquees,
            ], "UPDATE dbo.AUDIENCE_CABINET_SUPPRIMEE SET AUDNCS_TOP_DIFFUSION = 0", "(SELECT MAX(l.IdV2) FROM soc.LigneSupprimee l WHERE l.IdLigne = RigId)"),
        // Un seul flux ; un cas est un code. Huit codes de RIG_DEV attendent leur envoi : la copie en remet huit de chaque liste, tirés au sort.
        new("PARAJUD", "1", "(SELECT 1 un) x", [], [.. ListesMarquees],
            string.Join("; ", ListesSuivies.Select(l => $"UPDATE dbo.{l.Table} SET {l.Prefixe}_TOP_EXPERIAN = 0 WHERE {l.Code} IN (SELECT TOP (8) {l.Code} FROM dbo.{l.Table} ORDER BY {string.Format(CultureInfo.InvariantCulture, Tirage, "@graine", l.Code)})"))),
    ];

    private static (string, string, string) MarquesSuivies(string table, string p)
    {
        var sql = $"SELECT {p}_ID_{p} cas, CONCAT({p}_TOP_EXPERIAN, '|', CONVERT(date, {p}_DATE_EXPERIAN)) v FROM ";
        if (table == "DEPOT_PC") return ("envoi", sql + "dbo.DEPOT_PC", "SELECT Id cas, CONCAT(EstEnvoyeExperian, '|', CONVERT(date, EnvoyeExperianLe)) v FROM pcol.DepotProcedure");
        return ("envoi", sql + "dbo." + table, table == "PROCEDURE_COLLECTIVE" ? "SELECT Id cas, CONCAT(EstEnvoyeeExperian, '|', CONVERT(date, EnvoyeeExperianLe)) v FROM pcol.ProcedureCollective" : sql + "v2." + table);
    }

    /// <summary>Les procédures (ou les préventions) de <paramref name="cas"/>, leurs organes, leur débiteur et leurs adresses.</summary>
    private static IEnumerable<(string, string)> LignesSuivies(string table, string p, string cas)
    {
        var (du, dossiers, reperes) = ($"FROM dbo.{table} WHERE {p}_ID_{p} IN ({cas})", $"SELECT {p}_ID_DSRCS FROM dbo.{table} WHERE {p}_ID_{p} IN ({cas})", $"SELECT {p}_ID_RPRTR FROM dbo.{table} WHERE {p}_ID_{p} IN ({cas})");
        var (juges, gerants) = ($"SELECT ETJCM_ID_JUG FROM dbo.ETRE_JUGE_COMM WHERE ETJCM_ID_{p} IN ({cas})", $"SELECT GRRPC_ID_MNDPC FROM dbo.GERER_PC WHERE GRRPC_ID_{p} IN ({cas})");
        yield return (table, $"{p}_ID_{p} IN ({cas})");
        yield return ("INSTANCE", $"INSTN_ID_{p} IN ({cas})");
        yield return ("INSTANCE_JUGE", $"JUGIN_ID_INSTN IN (SELECT INSTN_ID_INSTN FROM dbo.INSTANCE WHERE INSTN_ID_{p} IN ({cas}))");
        yield return ("ETRE_JUGE_COMM", $"ETJCM_ID_{p} IN ({cas})");
        yield return ("GERER_PC", $"GRRPC_ID_{p} IN ({cas})");
        yield return ("MANDATAIRE_PC", $"MNDPC_ID_MNDPC IN ({gerants})");
        yield return ("INTERVENANT_PC", p == "PRCLL" ? $"INTRP_ID_PRCLL IN ({cas})" : "1 = 0");
        foreach (var (enfant, prefixe) in new[] { ("ENTOURAGE_PC", "ERGPC"), ("ETABLISSEMENT_PC", "ETBPC"), ("CHIFFRES_PC", "CHFPC"), ("EVENEMENT_PROCEDURE", "EVNPR") }) yield return (enfant, $"{prefixe}_ID_{p} IN ({cas})");
        yield return ("BODACC", p == "PRCLL" ? $"BDCCR_ID_EVNPR IN (SELECT EVNPR_ID_EVNPR FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_PRCLL IN ({cas}))" : "1 = 0");
        yield return ("ELEMENT_ACTIF", p == "PRCLL" ? $"ELMAC_ID_PRCLL IN ({cas})" : "1 = 0");
        // Lues par RIG v2 seul, qui n'en écrit rien dans le flux.
        yield return ("CREANCE_PC", p == "PRCLL" ? $"CRNPC_ID_PRCLL IN ({cas})" : "1 = 0");
        yield return ("DEBITEUR_AUTRE", p == "PRCLL" ? $"DBTAT_ID_PRCLL IN ({cas})" : "1 = 0");
        yield return ("DIRIGEANT_PC", $"DRGPC_ID_{p} IN ({cas})");
        yield return ("CODE_GREFFE", "1 = 1");
        yield return ("DESTINATAIRE_INSTITUTIONNEL", "1 = 1");
        yield return ("MONNAIE", "1 = 1");
        yield return ("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiers})");
        yield return ("INSCRIT_PM", $"INSPM_ID_DSRCS IN ({dossiers})");
        yield return ("INSCRIT_PP", $"INSPP_ID_DSRCS IN ({dossiers})");
        yield return ("NON_INSCRIT", $"NINSC_ID_NINSC IN (SELECT {p}_ID_NINSC {du})");
        yield return ("ENTREPRISE", $"ENTRP_ID_RPRTR IN ({reperes} UNION SELECT DSSRC_ID_RPRTR FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS IN ({dossiers}))");
        yield return ("ADRESSE_BASE", $"""
            ADRBS_ID_ADRBS IN (SELECT {p}_ID_ADRBS {du} UNION SELECT JUG_ID_ADRBS FROM dbo.JUGE WHERE JUG_ID_JUG IN ({juges}) UNION SELECT MNDPC_ID_ADRBS FROM dbo.MANDATAIRE_PC WHERE MNDPC_ID_MNDPC IN ({gerants})
              UNION SELECT ERGPC_ID_ADRBS FROM dbo.ENTOURAGE_PC WHERE ERGPC_ID_{p} IN ({cas}){(p == "PRCLL" ? $" UNION SELECT INTRP_ID_ADRBS FROM dbo.INTERVENANT_PC WHERE INTRP_ID_PRCLL IN ({cas})" : "")})
            """);
    }

    private static IEnumerable<(string, string)> LignesDepot(string table, string p)
    {
        const string deposes = "FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR IN (SELECT DPTPC_ID_EVNPR FROM dbo.DEPOT_PC WHERE DPTPC_ID_DPTPC IN (@cas))";
        return LignesSuivies(table, p, $"SELECT EVNPR_ID_{p} {deposes}").Select(l => l.Item1 != "MANDATAIRE_PC" ? l
                : (l.Item1, l.Item2 + $" OR MNDPC_ID_MNDPC IN (SELECT EVNPR_ID_DEPOSANT_GED {deposes} AND EVNPR_TYPE_DEPOSANT_GED IN ('MANDATAIRE_PC', 'ADMINISTRATEUR'))"))
            .Append(("DEPOT_PC", "DPTPC_ID_DPTPC IN (@cas)")).Append(("MANDATAIRE", $"MNDTR_ID_MNDTR IN (SELECT EVNPR_ID_DEPOSANT_GED {deposes} AND EVNPR_TYPE_DEPOSANT_GED = 'MANDATAIRE')"));
    }

    /// <summary>Les codes d'un flux de listes : « bloc code » et tout ce qui en est dit.</summary>
    private static Dictionary<string, string> Codes(object? flux)
    {
        using var lu = new MemoryStream((byte[])flux!);
        return System.Xml.Linq.XDocument.Load(lu).Root!.Elements().SelectMany(b => b.Elements().Select(e => (b.Name.LocalName, e))).ToDictionary(x => $"{x.LocalName} {x.e.Elements().ElementAt(1).Value}", x => x.e.ToString(), StringComparer.Ordinal);
    }

    private const string Historique = "CONCAT(EXPHC_NUM_HISTO, '|', EXPHC_REFERENCE, '|', EXPHC_APPAF_ID_APPAF, '|', EXPHC_DCJDC_ID_DCJDC)";

    /// <summary>Les affaires de <paramref name="affaires"/> et tout ce qui s'y rattache.</summary>
    private static IEnumerable<(string, string)> LignesInstance(string affaires)
    {
        const string appels = "SELECT APPAF_ID_CMAUD FROM dbo.APPEL_AFFAIRE WHERE APPAF_ID_INSTN IN (@affaires)", decisions = "SELECT DCJDC_ID_DCJDC FROM dbo.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN IN (@affaires)",
            avocats = "SELECT PRT_ID_MNDTR_POS FROM dbo.PARTIE WHERE PRT_ID_INSTN IN (@affaires) UNION SELECT PRT_ID_MNDTR_PLAI FROM dbo.PARTIE WHERE PRT_ID_INSTN IN (@affaires)";
        return new (string, string)[]
        {
            ("INSTANCE", "INSTN_ID_INSTN IN (@affaires) OR INSTN_ID_INSTN IN (SELECT INSTN_ID_INSTN_INSTANCE_PRINCIPA FROM dbo.INSTANCE WHERE INSTN_ID_INSTN IN (@affaires))"), ("PARTIE", "PRT_ID_INSTN IN (@affaires)"),
            ("APPEL_AFFAIRE", "APPAF_ID_INSTN IN (@affaires)"), ("DECISION_JUDICIAIRE", "DCJDC_ID_INSTN IN (@affaires)"), ("EXPERIAN_HISTO_CENTRALISATION", "EXPHC_INSTN_ID_INSTN IN (@affaires)"),
            ("AUDIENCE_CABINET", "AUDNC_ID_ADNC IN (SELECT APPAF_ID_ADNC FROM dbo.APPEL_AFFAIRE WHERE APPAF_ID_INSTN IN (@affaires))"), ("COMPOSITION", $"CMPST_ID_CMAUD IN ({appels})"), ("SIEGER", $"SGR_ID_CMAUD IN ({appels})"),
            ("ETAPE_CALENDRIER", "ETPCA_ID_INSTN IN (@affaires)"), ("INSTANCE_JUGE", "JUGIN_ID_INSTN IN (@affaires)"), ("PROCEDURE_COLLECTIVE", "PRCLL_ID_PRCLL IN (SELECT INSTN_ID_PRCLL FROM dbo.INSTANCE WHERE INSTN_ID_INSTN IN (@affaires))"),
            ("OODRIVE_DOCUMENT_SIGNE", $"OODDS_ID_DCJDC IN ({decisions})"), ("DECISION_JUDICIAIRE_OCCULTATIONS", $"DJOC_ID_DCJDC IN ({decisions})"),
            ("DECISION_JUDICIAIRE_OCCULTATIONS_MOTS", $"DJOM_ID_DJOC IN (SELECT DJOC_ID_DJOC FROM dbo.DECISION_JUDICIAIRE_OCCULTATIONS WHERE DJOC_ID_DCJDC IN ({decisions}))"), ("MANDATAIRE", $"MNDTR_ID_MNDTR IN ({avocats})"),
            ("ADRESSE_BASE", $"ADRBS_ID_ADRBS IN (SELECT PRT_ID_ADRBS FROM dbo.PARTIE WHERE PRT_ID_INSTN IN (@affaires) UNION SELECT MNDTR_ID_ADRBS FROM dbo.MANDATAIRE WHERE MNDTR_ID_MNDTR IN ({avocats}))"),
        }.Select(l => (l.Item1, l.Item2.Replace("@affaires", "SELECT INSTN_ID_INSTN FROM dbo.INSTANCE WHERE " + affaires, StringComparison.Ordinal)));
    }

    /// <summary>Les listes, copiées entières ; celles dont RIG v2 suit l'envoi, avec leur code et le préfixe de leurs colonnes.</summary>
    private static readonly (string Table, string Code, string Prefixe)[] ListesSuivies =
        [.. new[] { ("CHAMBRE", "R_CHAMBRE"), ("SECTION", "R_SECTION"), ("CODE_CABINET", "R_CODECABINE"), ("TYPE_AUD_CAB", "R_TYPEAUDCAB"), ("CODE_ACTE_PROCE", "R_CODEACTEPR"), ("NATURE_AFFAIRE", "R_NATUREAFFA"), ("CATEGORIE_DEPOT", "R_CATEGORIED"),
            ("TYPE_DECISION", "R_TYPEDECISI"), ("FORME_JURIDIQUE_UTI", "R_FORMEJURID"), ("CODE_PLUMITIF", "R_CODEPLUMIT"), ("TYPE_CLASSEMENT", "R_TYPECLASSE"), ("CALENDRIER", "R_CALENDRIER") }.Select(l => (l.Item1, l.Item2 + "_VALEUR", l.Item2)),
            ("GREFFIER_ASSERMENTE", "GRASS_ID_GRASS", "GRASS"), ("JUGE", "JUG_ID_JUG", "JUG"), ("PARQUETIER", "PRQTR_ID_PRQTR", "PRQTR")];

    private static readonly string[] AutresListes = ["PARAMETRAGE", "CIVILITE", "PAYS", "TYPE_VOIE", "CODE_AFFAIRE"];

    /// <summary>Copiées pour RIG v2, que l'extraction de la V3 ne lit pas.</summary>
    private static readonly string[] LuesParRigV2Seul = ["CREANCE_PC", "DEBITEUR_AUTRE", "DIRIGEANT_PC", "CODE_GREFFE", "DESTINATAIRE_INSTITUTIONNEL", "MONNAIE"];

    /// <summary>Un inscrit et un non-inscrit sont des vues : le vrai import traduit leurs numéros, ici jeu.* (Communs/LiensDuJeu.cs). Dans cet ordre.</summary>
    private static readonly string[] Inscrits = ["DOSSIER_RCS", "INSCRIT_PM", "INSCRIT_PP", "NON_INSCRIT"];

    private static IEnumerable<(string, string, string)> ListesMarquees => ListesSuivies.Select(l => ($"liste {l.Table}", $"SELECT NULL cas, RTRIM({l.Code}) v FROM dbo.{l.Table} WHERE {l.Prefixe}_TOP_EXPERIAN = 1",
        $"SELECT NULL cas, CodeGreffe v FROM edi.EnvoiListe WHERE Liste = N'{l.Table}' AND EstEnvoye = 1"));

    public static async Task InterJuridictionsAsync(string racine, string sourcesV2, Action<bool, string> exiger, string? seule = null, int combien = 60)
    {
        var graine = Environment.GetEnvironmentVariable("RIGV3_GRAINE") is { Length: > 0 } g ? g : Guid.NewGuid().ToString("N")[..8];
        if (seule == "SOIR") { await SoirInterjctAsync(racine, graine, combien, exiger); return; }
        var bin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-interjct") + Path.DirectorySeparatorChar;
        var (code, dit) = await LancerRecues("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleInterjct.proj"), "--nologo", "-v:q", $"-p:OutputPath={bin}", $"-p:SourcesV2={sourcesV2}");
        exiger(code == 0, "témoin : tout EdiINTERJCT de RIG v2 compilé tel quel" + (code == 0 ? "" : " : " + dit[..Math.Min(1500, dit.Length)]));
        if (code != 0) return;
        foreach (var essai in EssaisInterjct.Where(e => seule is null || e.Nom == seule)) await EssayerInterjctAsync(racine, bin, essai, graine, combien, exiger);
    }

    private static async Task EssayerInterjctAsync(string racine, string bin, EssaiInterjct essai, string graine, int combien, Action<bool, string> exiger)
    {
        var nom = "INTERJCT_" + essai.Nom;
        var tirage = TirageDe(essai, combien, graine);
        var ids = (await Lignes(RigDev, tirage)).Select(l => (int)l["id"]!).ToList();
        Console.WriteLine($"  {nom} : graine {graine}, {ids.Count} cas : {tirage}");

        // 1. Les lignes de ces cas, en local, avec les déclencheurs de RIG v2 qui touchent aux envois.
        await using var v2 = await BaseJetable.CreerAsync("InterjctV2");
        await CopierCasAsync(v2.Connexion, [(essai, string.Join(",", ids))], graine);

        // 2. La base V3, remplie depuis cette copie AVANT que le témoin n'y écrive.
        await using var v3 = await BaseJetable.CreerAsync("InterjctV3");
        await Migrateur.AppliquerAsync(v3.Connexion, Path.Combine(racine, "Base", "migrations"));
        await ChargerInterjctAsync(v3.Connexion, v2.Connexion, [.. essai.Lignes.Select(l => l.Table)]);

        // 3. RIG v2.
        var ordres = Path.Combine(bin, "ordres.txt");
        await File.WriteAllLinesAsync(ordres, ids.Order().Select(i => $"{essai.Nom} {i}").Append("FICHIER " + essai.Nom));
        var s = new SqlConnectionStringBuilder(v2.Connexion);
        Environment.SetEnvironmentVariable("RIGV3_TEMOIN_MDP", s.Password);
        var avant = await TablesVidesLuesAsync(v2.Connexion);
        var depuis = DateTime.UtcNow;
        var montre = System.Diagnostics.Stopwatch.StartNew();
        var (code, dit) = await LancerRecues(bin + "OracleInterjct.exe", s.DataSource, s.InitialCatalog, s.UserID, ordres);
        var reponses = dit.Split('\n').Select(l => l.Trim().Split('|', 3)).Where(l => l.Length > 1 && int.TryParse(l[0], out _)).ToList();
        // RIG v2 rend pour code de sortie la plus haute gravité de son journal : 9 ne dit pas un échec, ses lignes graves sont relues une à une.
        var graves = JournalInterjct(Path.Combine(bin, "journal"), depuis, [.. ListesSuivies.Select(l => l.Table), .. AutresListes, .. essai.Lignes.Any(l => l.Table == "CODE_GREFFE") ? ["CODE_GREFFE", "MONNAIE"] : Array.Empty<string>()]);
        foreach (var (quoi, n) in graves.Connues) Console.WriteLine($"  {nom} : journal de RIG v2, {n} x {quoi}");
        exiger(graves.Autres.Count == 0, $"{nom} : le journal de RIG v2 n'a aucune erreur inattendue ({graves.Connues.Values.Sum()} connues)" + string.Concat(graves.Autres.Take(5).Select(e => "\n    " + e)));
        exiger((code == 0 || code == 9 && graves.Connues.Count > 0) && reponses.Count == ids.Count + 1 && reponses.All(l => l[1] == "OK"), $"{nom} : RIG v2 a extrait {reponses.Count(l => l[1] == "OK")} lignes sur {ids.Count + 1} en {montre.Elapsed.TotalSeconds:0} s"
            + (code == 0 ? "" : $", code {code} : " + string.Join(" / ", dit.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !char.IsDigit(l[0])).Take(8)))
            + string.Concat(reponses.Where(l => l[1] != "OK").Take(3).Select(l => "\n    " + string.Join('|', l)[..Math.Min(900, string.Join('|', l).Length)])) + (reponses.Count == 0 ? dit[..Math.Min(2500, dit.Length)] : ""));
        await TablesOublieesAsync(v2.Connexion, nom, avant, exiger);

        // 4. La V3.
        await using var cn = new SqlConnection(v3.Connexion);
        await cn.OpenAsync();
        await using var commune = new SqlConnection(v3.Connexion);
        await commune.OpenAsync();
        var x = InterJuridictions.Extractions.Single(e => e.Code == nom);
        montre.Restart();
        var (nombre, erreurs) = await InterJuridictions.ExtraireAsync(commune, cn, Greffe, x, () => DateTime.Now, _ => { }, default);
        var fichier = await InterJuridictions.ConstruireAsync(commune, Greffe, x, null, erreurs, () => DateTime.Now, default);
        Console.WriteLine($"  {nom} : V3 {nombre} flux en {montre.Elapsed.TotalSeconds:0.0} s, {fichier}");
        exiger(!erreurs.Any(e => e.Contains("n'est pas extraite", StringComparison.Ordinal)), $"{nom} : aucune ligne en échec" + string.Concat(erreurs.Take(5).Select(e => "\n    " + e)));

        // 5. La comparaison.
        var fluxV2 = (await Lignes(v2.Connexion, "SELECT FLUSOR_RIG_ID i, FLUSOR_REFERENCE r, CAST(FLUSOR_FLUX AS varbinary(max)) x FROM dbo.FLUX_SORTANT")).ToDictionary(l => Convert.ToInt32(l["i"], CultureInfo.InvariantCulture));
        var fluxV3 = (await Lignes(v3.Connexion, $"SELECT {essai.RigV3} i, Reference r, Flux x FROM edi.FluxSortant WHERE CodeEdi = '{nom}'")).ToDictionary(l => (int)l["i"]!);
        var marques = new Dictionary<int, List<string>>();
        foreach (var (quoi, sqlV2, sqlV3) in essai.Marques)
        {
            async Task<HashSet<(int, string)>> Lire(string cx, string sql) => [.. (await Lignes(cx, sql)).Select(l => (l["cas"] as int? ?? -1, (string)l["v"]!))];
            var (la, ici) = (await Lire(v2.Connexion, sqlV2), await Lire(v3.Connexion, sqlV3));
            foreach (var (cas, v) in la.Except(ici)) (marques.TryGetValue(cas, out var m) ? m : marques[cas] = []).Add($"{quoi} : « {v} » chez RIG v2 seul");
            foreach (var (cas, v) in ici.Except(la)) (marques.TryGetValue(cas, out var m) ? m : marques[cas] = []).Add($"{quoi} : « {v} » en V3 seule");
        }
        var (ecarts, compares) = (new List<string>(), ids.Count);
        foreach (var id in ids.Order())
        {
            var dits = new List<string>(marques.GetValueOrDefault(id) ?? []);
            if (!fluxV3.TryGetValue(id, out var ici) | !fluxV2.TryGetValue(id, out var la)) { if (fluxV3.ContainsKey(id) != fluxV2.ContainsKey(id)) dits.Add(fluxV2.ContainsKey(id) ? "pas de flux en V3" : "un flux en V3 seule"); }
            else
            {
                if (essai.Nom == "PARAJUD")
                {
                    // Le sort des listes n'a pas d'ordre : les codes se comparent un à un.
                    var (codesV2, codesV3) = (Codes(la!["x"]), Codes(ici!["x"]));
                    compares = codesV2.Count;
                    foreach (var c in codesV2.Keys.Union(codesV3.Keys).Order(StringComparer.Ordinal))
                        if (codesV2.GetValueOrDefault(c) is var a && codesV3.GetValueOrDefault(c) is var b && a != b) ecarts.Add($"{c} : RIG v2 {a ?? "rien"} / V3 {b ?? "rien"}");
                }
                else if (!((byte[])la!["x"]!).AsSpan().SequenceEqual((byte[])ici!["x"]!)) dits.AddRange(EcartsDeTexte(Encoding.UTF8.GetString((byte[])la["x"]!), Encoding.UTF8.GetString((byte[])ici["x"]!)));
                if ((la["r"] as string ?? "") != (ici["r"] as string ?? "")) dits.Add($"référence : « {la["r"]} » / « {ici["r"]} »");
            }
            if (dits.Count > 0) ecarts.Add($"{id} : {string.Join("\n      ", dits.Take(12))}");
        }
        exiger(compares - ecarts.Count >= 0.9 * compares && compares >= Math.Min(30, combien), $"{nom} : {compares - ecarts.Count} cas sur {compares} sans écart (XML, référence, marques)" + string.Concat(ecarts.Take(12).Select(e => "\n    " + e)));
        exiger(!marques.ContainsKey(-1), $"{nom} : audiences et listes remises à envoyer comme RIG v2" + string.Concat((marques.GetValueOrDefault(-1) ?? []).Take(12).Select(e => "\n    " + e)));

        // Le fichier : la même mise en lignes, sur les flux de RIG v2 (un écart de flux est déjà compté).
        var texteV2 = FluxSortants.Ansi.GetString((byte[])(await Lignes(v2.Connexion, "SELECT CAST(FICSOR_FICHIER AS varbinary(max)) x FROM dbo.FICHIER_SORTANT")).Single()["x"]!);
        var refait = string.Concat((await Lignes(v2.Connexion, "SELECT CAST(FLUSOR_FLUX AS varbinary(max)) x FROM dbo.FLUX_SORTANT WHERE FLUSOR_ID_FICSOR IS NOT NULL ORDER BY FLUSOR_DATE_CREATION, FLUSOR_ID_FLUSOR")).Select(l => InterJuridictions.Lignes((byte[])l["x"]!)));
        refait = FluxSortants.Ansi.GetString(FluxSortants.Ansi.GetBytes(refait));
        exiger(refait == texteV2, $"{nom} : le fichier de RIG v2 ({texteV2.Length} caractères) refait à l'identique depuis ses flux" + string.Concat(EcartsDeTexte(texteV2, refait).Take(6).Select(e => "\n    " + e)));

        // 6. Le même soir, une seconde fois : ce qui reste à envoyer (une décision à venir) ne repart pas.
        var (encore, _) = await InterJuridictions.ExtraireAsync(commune, cn, Greffe, x, () => DateTime.Now, _ => { }, default);
        exiger(encore == 0 && await InterJuridictions.ConstruireAsync(commune, Greffe, x, null, [], () => DateTime.Now, default) is null, $"{nom} : rejoué, {encore} flux de plus");
    }

    /// <summary>Les lignes graves (au-dessus de 2) du journal que RIG v2 vient d'écrire. Connues : un code que la liste du greffe, copiée entière, n'a pas (donnée sale de RIG_DEV), et le courriel
    /// d'anomalie de saisie que RIG v2 voudrait envoyer (aucune adresse n'est copiée, et le témoin n'a pas de serveur de courriel).</summary>
    private static (SortedDictionary<string, int> Connues, List<string> Autres) JournalInterjct(string dossier, DateTime depuis, IReadOnlyCollection<string> listesEntieres)
    {
        var (connues, autres) = (new SortedDictionary<string, int>(StringComparer.Ordinal), new List<string>());
        foreach (var fichier in new DirectoryInfo(dossier).EnumerateFiles("*.txt").Where(f => f.LastWriteTimeUtc >= depuis))
            foreach (var e in System.Text.RegularExpressions.Regex.Split(File.ReadAllText(fichier.FullName, FluxSortants.Ansi), @"^(?=\d \[)", System.Text.RegularExpressions.RegexOptions.Multiline, TimeSpan.FromSeconds(20)).Where(e => e.Length > 2 && e[0] is > '2' and <= '9' && e[2] == '['))
            {
                var absente = System.Text.RegularExpressions.Regex.Match(e, "Valeur \"([^\"]*)\" inexistante dans la table de référence (\\w+)", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(5));
                var quoi = absente.Success && listesEntieres.Contains(absente.Groups[2].Value) ? $"code « {absente.Groups[1].Value} » absent de la liste {absente.Groups[2].Value}"
                    : e.Contains("[Support:SendMail", StringComparison.Ordinal) && e.Contains("Aucune adresses mails destinataire", StringComparison.Ordinal) ? "courriel d'anomalie de saisie, sans destinataire" : null;
                if (quoi is null) autres.Add(string.Join(" ", e.Split('\n').Take(3).Select(l => l.Trim()))[..Math.Min(400, string.Join(" ", e.Split('\n').Take(3).Select(l => l.Trim())).Length)]);
                else connues[quoi] = connues.GetValueOrDefault(quoi) + 1;
            }
        return (connues, autres);
    }

    /// <summary>Une copie locale des lignes de RIG_DEV que ces essais lisent (« Cas » : les numéros tirés), avec les listes du greffe et les déclencheurs de RIG v2 qui touchent aux envois.</summary>
    private static async Task CopierCasAsync(string cn, IReadOnlyList<(EssaiInterjct Essai, string Cas)> essais, string graine)
    {
        foreach (var source in new[] { RigDev, EdiDev, new SqlConnectionStringBuilder(RigDev) { InitialCatalog = "COMMUN_RIG" }.ConnectionString }) await StructureTemoinAsync(cn, source, null);
        // Trois tables de RIG v2 que SQL-DEV n'a pas, vides : la durée de vie des listes gardées en mémoire (chacune garde celle de son code), les erreurs déjà connues de son journal, et ses réglages communs
        // (les adresses de courriel du support en sont : rien ne peut partir).
        await Jouer(cn, "IF OBJECT_ID('dbo.PARAM_CACHE') IS NULL CREATE TABLE dbo.PARAM_CACHE (PCACHE_NOM_OBJECT varchar(80) NOT NULL, PCACHE_DUREE_DE_VIE int NOT NULL, PCACHE_DORELOAD bit NOT NULL); IF OBJECT_ID('dbo.LOG_RIG_ERREUR') IS NULL CREATE TABLE dbo.LOG_RIG_ERREUR ("
            + "LGERR_ID int IDENTITY(1, 1) PRIMARY KEY, LGERR_NAME varchar(500) NOT NULL DEFAULT '', LGERR_GREFFE varchar(20) NULL, LGERR_DESCRIPTION varchar(max) NULL, LGERR_DATE datetime NOT NULL DEFAULT GETDATE(), LGERR_DATE_CORRECTION datetime NULL, "
            + "LGERR_CORRECTEUR varchar(40) NULL, LGERR_COMMENTAIRE_CORRECTION varchar(500) NULL, LGERR_SERVEUR varchar(120) NULL, LGERR_PROG varchar(120) NULL, LGERR_STACK varchar(max) NULL); "
            + "IF OBJECT_ID('dbo.RIG_PARAMETRE') IS NULL CREATE TABLE dbo.RIG_PARAMETRE (PARAM_NOM varchar(100) NOT NULL, PARAM_CODE_GREFFE varchar(10) NULL, PARAM_VALEUR_STRING varchar(max) NULL, PARAM_VALEUR_TEXT varchar(max) NULL, PARAM_TYPE varchar(50) NULL)");
        var lignes = essais.SelectMany(e => e.Essai.Lignes.Select(l => (l.Table, Filtre: l.Filtre.Replace("@cas", e.Cas.Length > 0 ? e.Cas : "0", StringComparison.Ordinal)))).GroupBy(l => l.Table)
            .Select(t => (t.Key, string.Join(" OR ", t.Select(l => $"({l.Filtre})").Distinct())));
        var listes = ListesSuivies.Select(l => l.Table).Concat(AutresListes).ToList();
        foreach (var (table, filtre) in lignes.Where(l => !listes.Contains(l.Key)).Concat(listes.Select(t => (t, "1 = 1")))) await CopierLignes(RigDev, cn, "dbo." + table, filtre);
        await CopierLignes(EdiDev, cn, "dbo.EDI_SORTANT", "EDISOR_CODE_EDI LIKE 'INTERJCT%'");
        foreach (var (essai, _) in essais) if (essai.Preparer is { } preparer) await Jouer(cn, preparer.Replace("@graine", graine, StringComparison.Ordinal));
        foreach (var d in await Lignes(RigDev, "SELECT m.definition d FROM sys.triggers t JOIN sys.sql_modules m ON m.object_id = t.object_id WHERE t.is_disabled = 0 AND (m.definition LIKE '%TOP_EXPERIAN%' OR m.definition LIKE '%TOP_DIFFUSION%')"))
            await Jouer(cn, (string)d["d"]!);
    }

    private static string TirageDe(EssaiInterjct essai, int combien, string graine)
        => $"SELECT TOP ({combien}) {essai.Numero} id FROM {essai.AEnvoyer} ORDER BY {string.Format(CultureInfo.InvariantCulture, Tirage, graine, essai.Numero)}";

    private static IEnumerable<string> EcartsDeTexte(string la, string ici)
    {
        var (a, b) = (la.Split('\n'), ici.Split('\n'));
        if (a.Length != b.Length) yield return $"{a.Length} lignes chez RIG v2, {b.Length} en V3";
        for (var (i, dits) = (0, 0); i < Math.Min(a.Length, b.Length) && dits < 4; i++)
            if (a[i] != b[i]) { dits++; yield return $"ligne {i + 1} : RIG v2 {a[i].Trim()} / V3 {b[i].Trim()}"; }
    }

    /// <summary>Les tables vides de la copie, et combien de fois elles ont été lues (le remplissage de la V3 en lit aussi : seul l'écart compte).</summary>
    private static async Task<Dictionary<string, long>> TablesVidesLuesAsync(string cn) => (await Lignes(cn, """
        SELECT OBJECT_NAME(u.object_id) t, SUM(u.user_scans + u.user_seeks + u.user_lookups) n FROM sys.dm_db_index_usage_stats u JOIN sys.partitions p ON p.object_id = u.object_id AND p.index_id < 2
        WHERE u.database_id = DB_ID() AND u.user_scans + u.user_seeks + u.user_lookups > 0 GROUP BY u.object_id HAVING MAX(p.rows) = 0
        """)).ToDictionary(l => (string)l["t"]!, l => (long)l["n"]!);

    /// <summary>Une table que RIG v2 a lue, vide ici et pleine dans RIG_DEV, fausserait la comparaison sans se voir.</summary>
    private static async Task TablesOublieesAsync(string cn, string nom, Dictionary<string, long> avant, Action<bool, string> exiger)
    {
        var lues = (await TablesVidesLuesAsync(cn)).Where(l => l.Value > avant.GetValueOrDefault(l.Key)).Select(l => l.Key).ToList();
        if (lues.Count == 0) { exiger(true, $"{nom} : RIG v2 n'a lu aucune table vide"); return; }
        var pleines = (await Lignes(RigDev, $"SELECT t.name t, SUM(p.rows) n FROM sys.tables t JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id < 2 WHERE t.name IN ({string.Join(",", lues.Select(t => $"'{t}'"))}) GROUP BY t.name HAVING SUM(p.rows) > 0"))
            .Select(l => $"{l["t"]} ({l["n"]})").ToList();
        Console.WriteLine($"  {nom} : tables lues par RIG v2, vides ici et pleines à RIG_DEV : {string.Join(", ", pleines)}");
    }

    /// <summary>La base V3 depuis la copie : les tables neuves par les règles de l'import, celles encore dans v2 telles quelles.</summary>
    private static async Task ChargerInterjctAsync(string cn, string source, IReadOnlyCollection<string> lues)
    {
        sourceRegent = source;
        await LiensDuJeu.SuspendreAsync(cn);
        var mots = (await Lignes(source, "SELECT DISTINCT UPPER(c.name) c FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id")).Select(l => (string)l["c"]!).ToHashSet();
        var tables = lues.Concat(ListesSuivies.Select(l => l.Table)).Concat(AutresListes).Distinct().Except(LuesParRigV2Seul).Except(Inscrits).ToList();
        var regles = typeof(ReglesInterJuridictions).Assembly.GetTypes().Where(t => t is { IsAbstract: false, IsClass: true } && t.IsAssignableTo(typeof(IReglesImport)) && t.GetConstructor(Type.EmptyTypes) is not null)
            .SelectMany(t => ((IReglesImport)Activator.CreateInstance(t)!).Tables).Where(t => t.Origine is { } o && tables.Contains(o.Table)).ToList();
        // Un juge, un parquetier, un mandataire, un avocat ou une partie est un role et une identite : jeu.* pose les deux d'un coup, sous les noms de RIG v2 (Communs/LiensDuJeu.Organes.cs). Reste sa marque d'envoi.
        var roles = Organes.Roles.Concat(PartiesInstance.Roles).Where(r => tables.Contains(r.V2)).ToList();
        regles.RemoveAll(t => t.Cible != "edi.EnvoiListe" && roles.Any(r => r.V2 == t.Origine!.Table));
        // Une ligne supprimée garde le numéro de RIG v2, que sa règle donne hors de ses colonnes.
        foreach (var r in regles)
            if (r.TableV2 == "AUDIENCE_CABINET_SUPPRIMEE" && r.Cible == "soc.LigneSupprimee") await VerserCompleteAsync(cn, r.Cible, $"SELECT s.*, N'{r.TableV2}' TableV2 FROM ({r.Source}) AS s");
            else await VerserRegleAsync(cn, r, null, mots);
        foreach (var r in roles) await CopierLignes(source, cn, "dbo." + r.V2, "1 = 1", $"jeu.{r.V3}V2");
        foreach (var t in Inscrits.Where(lues.Contains)) await BancBanqueDeFrance.CopierAsync(source, null, cn, t, "1 = 1");
        // VerserRegleAsync vise un non-inscrit par son numéro de RIG v2 décalé ; jeu.NonInscrit lui en a donné un autre.
        await Jouer(cn, "UPDATE p SET IdDossier = d.Id FROM pcol.ProcedureCollective AS p JOIN rcs.Dossier AS d ON d.Genre = N'NonInscrit' AND d.IdV2 = p.IdDossier - 1500000000 WHERE p.IdDossier > 1500000000");
        // Un parquetier de même : la règle garde son numéro de RIG v2, jeu.ParquetierV2 l'a rangé sous un autre (Communs/LiensDuJeu.Organes.cs).
        foreach (var (cible, lien) in regles.SelectMany(r => r.Liens.Where(l => l.TableV2Visee == Organes.Parquetier.V2).Select(l => (r.Cible, l.Colonne))))
            await Jouer(cn, $"UPDATE x SET {lien} = q.Id FROM {cible} AS x JOIN pcol.Parquetier AS q ON q.Numero = x.{lien}");
        // Les réglages du greffe se reprennent hors des règles d'import (Reprise).
        foreach (var l in await Lignes(source, "SELECT PARAM_CODE c, MIN(PARAM_VALEUR) v FROM dbo.PARAMETRAGE WHERE PARAM_CODE = 'DJ_OCCULTATION_PAR_DEFAUT' GROUP BY PARAM_CODE"))
            await Jouer(cn, $"DELETE FROM soc.Reglage WHERE Code = N'{l["c"]}'; INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES (N'{l["c"]}', N'', N'{((string?)l["v"] ?? "").Replace("'", "''", StringComparison.Ordinal)}')");
        // Une table dont la seule reprise est le suivi des envois est encore lue dans v2.
        foreach (var t in tables.Where(t => t != "PARAMETRAGE" && !roles.Any(r => r.V2 == t) && !regles.Any(r => r.Origine!.Table == t && r.Cible != "edi.EnvoiListe")))
        {
            await StructureV2Async(cn, [t]);
            await CopierLignes(source, cn, "dbo." + t, "1 = 1", "v2." + t);
        }
        if (tables.Contains("EXPERIAN_HISTO_CENTRALISATION")) await Jouer(cn, "CREATE INDEX IX_Essai_Historique ON v2.EXPERIAN_HISTO_CENTRALISATION (EXPHC_INSTN_ID_INSTN)");
    }

    /// <summary>Les tables de RIG v2 telles que <paramref name="source"/> les définit (numéros automatiques et version de ligne compris), sans contrainte.</summary>
    private static async Task StructureTemoinAsync(string cn, string source, IReadOnlyCollection<string>? tables)
    {
        var colonnes = await Lignes(source, """
            SELECT t.name t, c.name c, y.name y, c.max_length l, c.precision p, c.scale s, c.is_identity i, c.is_nullable n FROM sys.tables t JOIN sys.columns c ON c.object_id = t.object_id JOIN sys.types y ON y.user_type_id = c.system_type_id
            WHERE t.schema_id = SCHEMA_ID('dbo') AND c.is_computed = 0 ORDER BY t.name, c.column_id
            """);
        var sql = new StringBuilder();
        foreach (var t in colonnes.GroupBy(c => (string)c["t"]!).Where(t => tables?.Contains(t.Key) ?? true))
        {
            string Type(Dictionary<string, object?> c) => (string)c["y"]! switch
            {
                "varchar" or "char" or "varbinary" or "binary" => $"{c["y"]}({((short)c["l"]! < 0 ? "max" : c["l"])})",
                "nvarchar" or "nchar" => $"{c["y"]}({((short)c["l"]! < 0 ? "max" : (short)c["l"]! / 2)})", "decimal" or "numeric" => $"decimal({c["p"]}, {c["s"]})", var autre => autre,
            };
            sql.Append($"IF OBJECT_ID('dbo.[{t.Key}]') IS NULL CREATE TABLE dbo.[{t.Key}] ({string.Join(", ", t.Select(c => $"[{c["c"]}] {Type(c)}{(c["i"] is true ? " IDENTITY(1, 1) PRIMARY KEY" : c["n"] is true || (string)c["y"]! == "timestamp" ? " " : " NOT NULL")}"))});\n");
        }
        await Jouer(cn, sql.ToString());
    }
}
