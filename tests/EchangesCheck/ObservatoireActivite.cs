using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Echanges;

// L'OBSERVATOIRE STATISTIQUE (lot 17 du plan-30d57fd7, Serveur/Socle/Echanges/ObservatoireActivite.cs) : « EchangesCheck --observatoire ».
// Six mois tirés au sort du greffe 3801 (RIG_DEV), puis deux de ces mois pour Lyon (RIG_RECETTE) et Saint-Étienne (copie de qualification) : la V3, sur ses tables neuves, contre le code de RIG v2 compilé tel quel
// (OracleV2/OracleObsCng.proj) qui lit les vraies bases. Chaque flux et chaque fichier sont comparés à l'octet.
// « --observatoire-temoin » joue le seul témoin, base d'essai éteinte ; RIGV3_TEMOIN_OBSERVATOIRE nomme son dossier, que « --observatoire » relit le même jour.
internal static partial class BancDemat
{
    private const string SchemasObservatoire = @"\\ged2\Schema_RIG_XSD$\";

    private static readonly (string Greffe, string Source)[] AutresGreffes =
    [
        ("6901", new SqlConnectionStringBuilder(RigDev) { InitialCatalog = "RIG_RECETTE" }.ConnectionString),
        ("4202", new SqlConnectionStringBuilder(RigDev) { DataSource = "DEVBD5", InitialCatalog = "RIG_ST_ETIENNE_QUALIF" }.ConnectionString),
    ];

    /// <summary>La chaîne au vocabulaire du .NET Framework : le serveur, la base, l'identité Windows.</summary>
    private static string ParIntegration(string cn) => new SqlConnectionStringBuilder(cn) is var c ? $"Data Source={c.DataSource};Initial Catalog={c.InitialCatalog};Integrated Security=True;TrustServerCertificate=True" : cn;

    /// <summary>Les mois du tirage (RIGV3_GRAINE le rejoue) : six de 2023 et 2024, les seuls que les trois bases remplissent toutes ; les deux premiers pour les trois greffes.</summary>
    private static (string Graine, DateTime[] Mois) TirerLesMois()
    {
        var graine = Environment.GetEnvironmentVariable("RIGV3_GRAINE") is { Length: > 0 } g ? g : Guid.NewGuid().ToString("N")[..8];
        return (graine, [.. Enumerable.Range(0, 24).Select(i => new DateTime(2023, 1, 1).AddMonths(i))
            .OrderBy(m => Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(graine + m.ToString("yyyyMM", CultureInfo.InvariantCulture))))).Take(6)]);
    }

    private static string EnClair(IEnumerable<DateTime> mois) => string.Join(";", mois.Select(m => m.ToString("MM/yyyy", CultureInfo.InvariantCulture)));

    /// <summary>Le témoin : « seul » (3801, six mois) et « ensemble » (Lyon et Saint-Étienne, deux mois). Déjà joué dans <paramref name="dossier"/>, il est relu.</summary>
    public static async Task<bool> TemoinObservatoireAsync(string racine, string sourcesV2, Action<bool, string> exiger, string dossier, string schema)
    {
        var (graine, mois) = TirerLesMois();
        var bin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-observatoire") + Path.DirectorySeparatorChar;
        var (code, dit) = await LancerRecues("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleObsCng.proj"), "--nologo", "-v:q", $"-p:OutputPath={bin}", $"-p:SourcesV2={sourcesV2}");
        static string Chaine(string greffe, string cn) => $"{greffe}={ParIntegration(cn)}";
        foreach (var (nom, lesMois, greffes) in new[] { ("seul", EnClair(mois), new[] { Chaine(Greffe, RigDev) }), ("ensemble", EnClair(mois.Take(2)), [.. AutresGreffes.Select(a => Chaine(a.Greffe, a.Source))]) })
        {
            var sortie = Directory.CreateDirectory(Path.Combine(dossier, graine, nom)).FullName;
            if (code != 0 || File.Exists(Path.Combine(sortie, "fini.txt"))) continue;
            (code, dit) = await LancerRecues(bin + "OracleObsCng.exe", [sortie, schema, lesMois, .. greffes]);
            if (code == 0) await File.WriteAllTextAsync(Path.Combine(sortie, "fini.txt"), dit);
        }
        exiger(code == 0, $"témoin : l'observatoire de RIG v2 (extraction, chiffres, fichier) compilé tel quel et joué sur {EnClair(mois)} (graine {graine})" + (code == 0 ? "" : " : " + dit[..Math.Min(1500, dit.Length)]));
        return code == 0;
    }

    public static async Task ObservatoireAsync(string racine, string sourcesV2, Action<bool, string> exiger, bool temoinSeul = false)
    {
        var schema = SchemasObservatoire + "activite2026_09.xsd";
        if (!File.Exists(schema)) { exiger(false, $"observatoire : le schéma {schema} n'est pas lisible d'ici"); return; }
        var garde = Environment.GetEnvironmentVariable("RIGV3_TEMOIN_OBSERVATOIRE");
        var dossier = garde is { Length: > 0 } ? garde : Directory.CreateTempSubdirectory("rigv3-obs-").FullName;
        try
        {
            if (!await TemoinObservatoireAsync(racine, sourcesV2, exiger, dossier, schema) || temoinSeul) return;
            var (graine, mois) = TirerLesMois();
            await using var commune = await BaseJetable.CreerAsync("ObsEdi");
            await Migrateur.AppliquerAsync(commune.Connexion, Path.Combine(racine, "Base", "migrations"));
            connexionObservatoire = commune.Connexion;
            await using var edi = new SqlConnection(commune.Connexion);
            await edi.OpenAsync();
            var sortie = Directory.CreateDirectory(Path.Combine(dossier, graine, "v3-" + Guid.NewGuid().ToString("N")[..6])).FullName;

            await ExtraireEtComparerAsync(racine, exiger, edi, Greffe, RigDev, mois, schema, Path.Combine(dossier, graine, "seul"));
            await ConstruireEtComparerAsync(exiger, edi, [Greffe], schema, sortie, Path.Combine(dossier, graine, "seul"), 6);
            foreach (var (greffe, source) in AutresGreffes) await ExtraireEtComparerAsync(racine, exiger, edi, greffe, source, [.. mois.Take(2)], schema, Path.Combine(dossier, graine, "ensemble"));
            await ConstruireEtComparerAsync(exiger, edi, [.. AutresGreffes.Select(a => a.Greffe)], schema, sortie, Path.Combine(dossier, graine, "ensemble"), 2);
            await AccuseAsync(racine, exiger, edi, sortie);
        }
        finally { if (garde is not { Length: > 0 }) Directory.Delete(dossier, true); }
    }

    /// <summary>La base commune d'essai : une connexion ouverte ne rend plus son mot de passe.</summary>
    private static string connexionObservatoire = "";

    private static async Task ExtraireEtComparerAsync(string racine, Action<bool, string> exiger, SqlConnection edi, string greffe, string source, DateTime[] mois, string schema, string temoin)
    {
        await using var bg = await BaseJetable.CreerAsync("Obs" + greffe);
        await Migrateur.AppliquerAsync(bg.Connexion, Path.Combine(racine, "Base", "migrations"));
        await ChargerObservatoireAsync(bg.Connexion, source, greffe, mois);
        await using var cn = new SqlConnection(bg.Connexion);
        await cn.OpenAsync();

        // Le jour du témoin : la date d'extraction est dans le document.
        var jour = File.GetLastWriteTime(Path.Combine(temoin, "fini.txt"));
        var depart = System.Diagnostics.Stopwatch.StartNew();
        var (extraits, erreurs) = await ObservatoireActivite.ExtraireAsync(edi, cn, greffe, mois, schema, () => jour, default);
        var duree = depart.Elapsed.TotalSeconds;
        var (egaux, chiffres, pleins, ecarts) = (0, 0, 0, new List<string>());
        foreach (var m in mois)
        {
            var v2 = await File.ReadAllBytesAsync(Path.Combine(temoin, $"flux_{greffe}_{m.ToString("MMyyyy", CultureInfo.InvariantCulture)}.xml"));
            var v3 = (byte[])(await Lignes(connexionObservatoire, $"SELECT Flux FROM edi.FluxSortant WHERE CodeEdi = 'OBS_CNG' AND CodeGreffe = '{greffe}' AND RigId = {m.Year * 100 + m.Month}")).Single()["Flux"]!;
            if (v2.AsSpan().SequenceEqual(v3)) egaux++;
            Dictionary<string, string> Chiffres(byte[] xml) => XDocument.Load(new MemoryStream(xml)).Root!.Element("greffe")!.Elements().SelectMany(p => p.Elements().Select(e => ($"{p.Name}/{e.Name}", e.Value))).ToDictionary(c => c.Item1, c => c.Value);
            var (c2, c3) = (Chiffres(v2), Chiffres(v3));
            chiffres += c2.Count;
            pleins += c2.Values.Count(v => v.Length > 0 && v != "0");
            ecarts.AddRange(c2.Keys.Union(c3.Keys).Where(k => c2.GetValueOrDefault(k) != c3.GetValueOrDefault(k)).Select(k => $"{m:MM/yyyy} {k} : V2 « {c2.GetValueOrDefault(k) ?? "absent"} », V3 « {c3.GetValueOrDefault(k) ?? "absent"} »"));
        }
        exiger(extraits == mois.Length && egaux == mois.Length, $"observatoire {greffe} : {egaux} mois sur {mois.Length} identiques à l'octet au code de RIG v2 ({EnClair(mois)} ; {chiffres} valeurs, dont {pleins} ni vides ni nulles ; {duree:0} s)"
            + (ecarts.Count == 0 ? "" : $" -- {ecarts.Count} ÉCARTS : " + string.Join(" ; ", ecarts.Take(60))));
        var valides = Convert.ToInt32(await Scalaire(connexionObservatoire, $"SELECT COUNT(*) FROM edi.FluxSortant WHERE CodeEdi = 'OBS_CNG' AND CodeGreffe = '{greffe}' AND Etat = {EtatsFluxSortant.Extrait} AND Erreur IS NULL"), CultureInfo.InvariantCulture);
        exiger(valides == mois.Length, $"observatoire {greffe} : {valides} documents valides au schéma du partenaire" + (valides == mois.Length ? "" : " : " + string.Join(" ; ", erreurs.Take(5))));
        // RIG v2 laisse vide, sans le dire, le chiffre d'une requête en échec ; la V3 le dit. Une requête qui échoue chez les deux est un défaut du greffe, pas de la V3.
        var echecs = erreurs.Where(e => e.Contains("a échoué", StringComparison.Ordinal)).ToList();
        var echecsV2 = Regex.Matches(await File.ReadAllTextAsync(Path.Combine(temoin, "fini.txt")), @"(?m)^LOG ").Count;
        exiger(echecs.Count == 0 || echecsV2 > 0, $"observatoire {greffe} : {echecs.Count} requête en échec" + (echecs.Count == 0 ? "" : $" ({echecsV2} au journal de RIG v2) : " + string.Join(" ; ", echecs.Distinct().Take(8))));

        var second = await ObservatoireActivite.ExtraireAsync(edi, cn, greffe, mois, schema, () => jour, default);
        exiger(second.Extraits == 0, $"observatoire {greffe} : extrait une seconde fois le même jour, aucun doublon");
    }

    private static async Task ConstruireEtComparerAsync(Action<bool, string> exiger, SqlConnection edi, string[] greffes, string schema, string sortie, string temoin, int attendus)
    {
        var jour = File.GetLastWriteTime(Path.Combine(temoin, "fini.txt"));
        var (noms, erreurs) = await ObservatoireActivite.ConstruireAsync(edi, greffes, schema, sortie, ObservatoireActivite.IdfCftParDefaut, () => jour, default);
        var v2 = Directory.GetFiles(temoin, "OBS_CNG_*.xml").Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal).ToList();
        var pareils = noms.Count(n => File.Exists(Path.Combine(temoin, n)) && File.ReadAllBytes(Path.Combine(temoin, n)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(sortie, n))));
        exiger(erreurs.Count == 0 && noms.Count == attendus && noms.Order(StringComparer.Ordinal).SequenceEqual(v2) && pareils == attendus,
            $"observatoire {string.Join(" et ", greffes)} : {pareils} fichiers sur {attendus}, noms et octets de RIG v2" + (pareils == attendus ? "" : $" -- V2 {string.Join(" ", v2)} ; V3 {string.Join(" ", noms)} ; {string.Join(" ; ", erreurs.Take(3))}"));
        var second = await ObservatoireActivite.ConstruireAsync(edi, greffes, schema, sortie, ObservatoireActivite.IdfCftParDefaut, () => jour, default);
        exiger(second.Noms.Count == 0, $"observatoire {string.Join(" et ", greffes)} : construit une seconde fois, aucun fichier de plus");
    }

    /// <summary>L'accusé du partenaire : le même fichier lu par le code de RIG v2 et par la V3.</summary>
    private static async Task AccuseAsync(string racine, Action<bool, string> exiger, SqlConnection edi, string dossier)
    {
        var programme = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-observatoire", "OracleObsCng.exe");
        static string Accuse(string code, string message, string rejets) => $"""
            <?xml version="1.0" encoding="utf-8"?>
            <argreffe><coderetour><code_retour>{code}</code_retour><message>{message}</message></coderetour>{rejets}</argreffe>
            """;
        static string Rejet(string greffe, int mois) => $"<liste_rejets><greffe><id_greffe>{greffe}</id_greffe><mois>{mois}</mois><annee>2026</annee><code_rejet>3</code_rejet></greffe></liste_rejets>";
        foreach (var (nom, contenu, quoi) in new[]
        {
            ("accuse-bon.xml", Accuse("0", "", ""), "sans rejet"), ("accuse-rejets.xml", Accuse("0", "", Rejet("3801", 5) + Rejet("0101", 11)), "deux greffes rejetés"),
            ("accuse-erreur.xml", Accuse("2", "schéma refusé", ""), "fichier refusé"),
        })
        {
            var chemin = Path.Combine(dossier, nom);
            await File.WriteAllTextAsync(chemin, contenu);
            var (_, v2) = await LancerRecues(programme, "accuse", chemin);
            var (pris, _) = await ObservatoireActivite.RecevoirAccuseAsync(edi, nom, await File.ReadAllBytesAsync(chemin), chemin, DateTime.Now, default);
            var fichier = (await Lignes(connexionObservatoire, "SELECT TOP (1) Id, Etat, Erreur FROM edi.FichierEntrant WHERE CodeEdi = 'OBS_CNG' ORDER BY Id DESC")).Single();
            var flux = await Lignes(connexionObservatoire, $"SELECT CONCAT(CodeGreffe, '|', Etat, '|', Reference, '|', Erreur) l FROM edi.FluxEntrant WHERE IdFichier = {fichier["Id"]} ORDER BY Id");
            static string Plat(string texte) => Regex.Replace(texte, @"\s+", " ").Trim();
            var v3 = Plat($"{pris}|{fichier["Etat"]}|{fichier["Erreur"]} {string.Join(" ", flux.Select(f => f["l"]))}");
            exiger(v3 == Plat(v2), $"observatoire : accusé « {quoi} » lu comme RIG v2" + (v3 == Plat(v2) ? "" : $" -- V2 {Plat(v2)} ; V3 {v3}"));
            var avant = await Combien(connexionObservatoire, "edi.FichierEntrant");
            var second = await ObservatoireActivite.RecevoirAccuseAsync(edi, nom, await File.ReadAllBytesAsync(chemin), chemin, DateTime.Now, default);
            exiger(!second.Pris && avant == await Combien(connexionObservatoire, "edi.FichierEntrant"), $"observatoire : accusé « {quoi} » relu, pas repris");
        }
    }

    // ---------------------------------------------------------------------------------------------------- Les données d'essai

    /// <summary>
    /// Une base du modèle neuf remplie de ce que les requêtes lisent pour ces mois. Les tables neuves passent par les règles de l'import elles-mêmes ; les tables encore dans v2, par leurs seules colonnes que les requêtes
    /// nomment. Une ligne oubliée ici ne peut que faire un écart.
    /// </summary>
    private static async Task ChargerObservatoireAsync(string cn, string source, string greffe, DateTime[] mois)
    {
        sourceRegent = source;
        await LiensDuJeu.SuspendreAsync(cn);
        // Lyon a trois numéros de gestion portés par deux dossiers (1962A01157, 1985AC0059, 2013B00025) : l'import en juge, ce banc ne compare que les chiffres, et RIG v2 compte les deux.
        await Jouer(cn, "DECLARE @s nvarchar(max) = (SELECT STRING_AGG(CONCAT(CAST(N'ALTER INDEX ' AS nvarchar(max)), QUOTENAME(i.name), N' ON ', QUOTENAME(OBJECT_SCHEMA_NAME(i.object_id)), N'.', QUOTENAME(OBJECT_NAME(i.object_id)), N' DISABLE;'), N' ') " +
            "FROM sys.indexes i JOIN sys.tables t ON t.object_id = i.object_id WHERE SCHEMA_NAME(t.schema_id) IN (N'rcs', N'pcol') AND i.is_unique = 1 AND i.is_primary_key = 0 AND i.is_unique_constraint = 0 AND i.type = 2); EXEC (@s)");
        await Jouer(cn, "ALTER TABLE rcs.DemandeObjet NOCHECK CONSTRAINT ALL");
        await StructureV2Async(cn, ["CNG_REQUETES"]);
        await VerserAsync(cn, "jeu.RequeteStatistiqueV2", "SELECT CNGR_ID_CNGR, CNGR_ELEMENT, CNGR_NUM_ORDRE, CNGR_IS_REQUETE, CNGR_REQUETE_SQL FROM dbo.CNG_REQUETES WHERE CNGR_ELEMENT IS NOT NULL");
        var mots = Regex.Matches(string.Join("\n", (await Lignes(source, "SELECT CNGR_REQUETE_SQL s FROM dbo.CNG_REQUETES WHERE CNGR_IS_REQUETE = 1")).Select(l => l["s"])).ToUpperInvariant(), @"[A-Z_][A-Z0-9_]+").Select(m => m.Value).ToHashSet();

        string Dans(string colonne) => "(" + string.Join(" OR ", mois.Select(m => $"({colonne} >= '{m:yyyyMMdd}' AND {colonne} < '{m.AddMonths(1):yyyyMMdd}')")) + ")";
        var inscrites = $"SELECT INSRC_ID_INSRC FROM dbo.INSCRIPTION_RCS WHERE {Dans("INSRC_DATE_FORMALITE")}";
        var liasses = $"SELECT DMTLCF_ID_DMND FROM dbo.DEMAT_LIASSE_CFE WHERE {Dans("DMTLCF_DATE_RECEP_EDI")}";
        var actions = $"SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS WHERE {Dans("ACTRC_DATE_ARRIVEE")} UNION SELECT ACTRC_ID_ACTRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_INSRC IN ({inscrites}) " +
            $"UNION SELECT DMND_ID_ACTRC FROM dbo.DEMANDE WHERE DMND_ID_ACTRC IS NOT NULL AND DMND_ID_DMND IN ({liasses})";
        var formalites = $"SELECT FMEDT_ID_FMEDT FROM dbo.FORMALITE_ENDETTEMENT JOIN dbo.MENTION_MARGINALE ON MNMRG_ID_MNMRG = FMEDT_ID_MNMRG WHERE {Dans("MNMRG_DATE")}";
        var demandes = $"SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_ID_ACTRC IN ({actions}) UNION SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_ID_FMEDT IN ({formalites}) UNION {liasses} " +
            $"UNION SELECT LGEDT_ID_DMND FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_DMND IS NOT NULL AND {Dans("LGEDT_DATE_EDT")}";
        var demat = $"SELECT DMTLCF_ID_DMTLCF FROM dbo.DEMAT_LIASSE_CFE WHERE DMTLCF_ID_DMND IN ({demandes})";

        async Task Regle(IReglesImport domaine, string cible, string table, string? filtre = null)
            => await VerserRegleAsync(cn, domaine.Tables.Single(t => t.Cible == cible && (t.TableV2 ?? t.Origine!.Table) == table), filtre, mots);
        await Regle(new ReglesReferentiels(), "ref.Greffe", "CODE_GREFFE", $"Code = '{greffe}'");
        var audiences = new ReglesAudiences();
        foreach (var (cible, table) in new[] { ("pcol.Chambre", "CHAMBRE"), ("pcol.Section", "SECTION"), ("pcol.Cabinet", "CODE_CABINET"), ("pcol.Audience", "AUDIENCE_CABINET"), ("pcol.AppelAffaire", "APPEL_AFFAIRE") }) await Regle(audiences, cible, table);
        var procedures = new ReglesProcedures();
        foreach (var (cible, table) in new[] { ("pcol.MotifCloture", "CODE_CLOTURE"), ("pcol.TypeActeProcedure", "CODE_ACTE_PROCE"), ("pcol.TypeEvenement", "CODE_EVE_PRO"), ("pcol.ProcedureCollective", "PROCEDURE_COLLECTIVE") }) await Regle(procedures, cible, table);
        await Regle(procedures, "pcol.Evenement", "EVENEMENT_PROCEDURE", Dans("DateEvenement"));
        var registre = new ReglesRegistre();
        await Regle(registre, "rcs.Dossier", "DOSSIER_RCS");
        await Regle(registre, "rcs.InscriptionRegistre", "INSCRIPTION_RCS", $"Id IN ({inscrites} UNION SELECT ACTRC_ID_INSRC FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({actions}))");
        await Regle(registre, "rcs.Action", "ACTION_RCS", $"Id IN ({actions})");
        await Regle(registre, "rcs.EvenementRegistre", "EVENEMENT_RCS", $"IdAction IN ({actions})");
        await Regle(registre, "rcs.Depot", "DEPOT_RCS", Dans("DateDepot"));
        await Regle(registre, "rcs.ActeDepose", "ACTE_DEPOSE", $"IdDepot IN (SELECT DPTRC_ID_DPTRC FROM dbo.DEPOT_RCS WHERE {Dans("DPTRC_DATE")})");
        await Regle(new ReglesPassages(), "rcs.PassageCfe", "PASSAGE_CFE", $"Id IN (SELECT ACTRC_ID_PSSCF FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({actions}))");
        // Leurs numéros d'abord : filtrer la règle sur ses deux actions relit toute la table à chaque ligne (plus de cinq minutes à Lyon).
        var etablissements = string.Join(",", (await Lignes(source, $"SELECT ETBLS_ID_ETBLS i FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_ACTRC IN ({actions}) UNION SELECT ETBLS_ID_ETBLS FROM dbo.ETABLISSEMENT WHERE ETBLS_ID_ACTRC_FIN IN ({actions}) UNION SELECT 0")).Select(l => l["i"]));
        await Regle(new ReglesEtablissements(), "rcs.Etablissement", "ETABLISSEMENT", $"Id IN ({etablissements})");
        // L'identité de chaque dossier, vide : l'inscrit s'y rattache, et aucune requête ne la lit.
        await Jouer(cn, "UPDATE rcs.Dossier SET IdIdentite = Id WHERE IdIdentite IS NULL; SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) SELECT DISTINCT IdIdentite, N'Morale' FROM rcs.Dossier; SET IDENTITY_INSERT rcs.Personne OFF; " +
            "SET IDENTITY_INSERT rcs.Identite ON; INSERT INTO rcs.Identite (Id, IdPersonne, EstCourante) SELECT DISTINCT IdIdentite, IdIdentite, 1 FROM rcs.Dossier; SET IDENTITY_INSERT rcs.Identite OFF;");
        await BancBodacc.CopierSelection(source, cn, "jeu.InscritMoral", $"SELECT INSPM_ID_DSRCS IdDossier, INSPM_ID_INSPM IdInscrit, INSPM_FORME_JURIDIQUE_UTI FormeJuridique FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS IN (SELECT ACTRC_ID_DSRCS FROM dbo.ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({actions}))");

        await Regle(new ReglesDemandes(), "rcs.Demande", "DEMANDE", $"Id IN ({demandes})");
        foreach (var (nature, colonne, v2) in new[] { ("Dossier", "IdDossier", "DMND_ID_DSRCS"), ("Action", "IdAction", "DMND_ID_ACTRC"), ("FormaliteSurete", "IdFormaliteSurete", "DMND_ID_FMEDT") })
            await VerserCompleteAsync(cn, "rcs.DemandeObjet", $"SELECT DMND_ID_DMND IdDemande, N'{nature}' Nature, N'Principal' Role, {v2} {colonne}, N'DEMANDE:{nature}' TableV2, DMND_ID_DMND IdV2 FROM dbo.DEMANDE WHERE {v2} IS NOT NULL AND DMND_ID_DMND IN ({demandes})");
        await VerserCompleteAsync(cn, "rcs.DemandePassage", $"SELECT s.* FROM (SELECT LRPGN_ID_LRPGN Id, LRPGN_ID_DMND IdDemande, LRPGN_ETAT_DEMANDE_SORTIE {ModeleNeuf.DeV2("LIGNE_RAPP_GENE")!.ColonneV3("LRPGN_ETAT_DEMANDE_SORTIE")} FROM dbo.LIGNE_RAPP_GENE) s WHERE IdDemande IN ({demandes})");

        await Regle(new ReglesCommandes(), "rcs.Commande", "COMMANDE", Dans("CommandeeLe"));

        // Les sûretés : une mention ou une radiation sans formalité a sa ligne à elle, comme après l'import ; ici, son numéro V2 décalé.
        const string mention = "ISNULL((SELECT MAX(f.FMEDT_ID_FMEDT) FROM dbo.FORMALITE_ENDETTEMENT f WHERE f.FMEDT_ID_MNMRG = {0}), 500000000 + {0})", radiation = "ISNULL((SELECT MAX(f.FMEDT_ID_FMEDT) FROM dbo.FORMALITE_ENDETTEMENT f WHERE f.FMEDT_ID_RDTTL = {0}), 1000000000 + {0})";
        await Regle(new ReglesSuretes(), "rcs.Surete", "INSCRIPTION");
        await Regle(new ReglesSuretes(), "rcs.FormaliteSurete", "FORMALITE_ENDETTEMENT", $"Id IN (SELECT FMEDT_ID_FMEDT FROM dbo.FORMALITE_ENDETTEMENT LEFT JOIN dbo.MENTION_MARGINALE ON MNMRG_ID_MNMRG = FMEDT_ID_MNMRG LEFT JOIN dbo.RADIATION_TOTALE ON RDTTL_ID_RDTTL = FMEDT_ID_RDTTL WHERE {Dans("MNMRG_DATE")} OR {Dans("RDTTL_DATE_RADIATION")})");
        await VerserCompleteAsync(cn, "rcs.FormaliteSurete", $"SELECT 500000000 + MNMRG_ID_MNMRG Id, N'Mention' Nature, MNMRG_ID_INSCR IdSurete, MNMRG_DATE DateEffet, 1 Ordre, N'MENTION_MARGINALE' TableV2, MNMRG_ID_MNMRG IdV2 FROM dbo.MENTION_MARGINALE WHERE {Dans("MNMRG_DATE")} AND NOT EXISTS (SELECT 1 FROM dbo.FORMALITE_ENDETTEMENT WHERE FMEDT_ID_MNMRG = MNMRG_ID_MNMRG)");
        await VerserCompleteAsync(cn, "rcs.FormaliteSurete", $"SELECT 1000000000 + RDTTL_ID_RDTTL Id, N'Radiation' Nature, RDTTL_ID_INSCR IdSurete, RDTTL_DATE_RADIATION DateEffet, 1 Ordre, N'RADIATION_TOTALE' TableV2, RDTTL_ID_RDTTL IdV2 FROM dbo.RADIATION_TOTALE WHERE {Dans("RDTTL_DATE_RADIATION")} AND NOT EXISTS (SELECT 1 FROM dbo.FORMALITE_ENDETTEMENT WHERE FMEDT_ID_RDTTL = RDTTL_ID_RDTTL)");
        await VerserCompleteAsync(cn, "rcs.ActeSurete", $"SELECT ACEND_ID_ACEND Id, ACEND_ID_INSCR IdSurete, ACEND_CODE_ACTE_END TypeActe, CASE WHEN ACEND_ID_RDTTL IS NOT NULL THEN {string.Format(CultureInfo.InvariantCulture, radiation, "ACEND_ID_RDTTL")} WHEN ACEND_ID_MNMRG IS NOT NULL THEN {string.Format(CultureInfo.InvariantCulture, mention, "ACEND_ID_MNMRG")} END IdFormalite FROM dbo.ACTE_ENDETTEMENT WHERE ACEND_ID_RDTTL IN (SELECT RDTTL_ID_RDTTL FROM dbo.RADIATION_TOTALE WHERE {Dans("RDTTL_DATE_RADIATION")})");

        // Les tables encore dans v2 : entières, sauf les plus grosses.
        var filtres = new Dictionary<string, string>
        {
            ["LIGNE_EDITION"] = Dans("LGEDT_DATE_EDT"), ["DEMAT_LIASSE_CFE"] = $"DMTLCF_ID_DMND IN ({demandes}) OR {Dans("DMTLCF_DATE_RECEP_EDI")}",
            ["DEMAT_CREFO_PJ"] = $"DMCOPJ_ID_DMTLCF IN ({demat})",
        };
        var tables = (await Lignes(source, "SELECT t.name t, c.name c FROM sys.tables t JOIN sys.columns c ON c.object_id = t.object_id WHERE t.schema_id = SCHEMA_ID('dbo') ORDER BY t.name, c.column_id"))
            .Where(l => mots.Contains(((string)l["t"]!).ToUpperInvariant()) && mots.Contains(((string)l["c"]!).ToUpperInvariant())).GroupBy(l => (string)l["t"]!).ToList();
        // Chaque greffe a ses propres requêtes : une table reprise qu'elles nomment et que ce banc ne remplit pas doit se voir ici, pas dans un chiffre vide.
        string[] remplies = ["CODE_GREFFE", "CHAMBRE", "SECTION", "CODE_CABINET", "AUDIENCE_CABINET", "APPEL_AFFAIRE", "DOSSIER_RCS", "INSCRIPTION_RCS", "ACTION_RCS", "EVENEMENT_RCS", "DEPOT_RCS", "ACTE_DEPOSE", "PASSAGE_CFE",
            "ETABLISSEMENT", "INSCRIT_PM", "DEMANDE", "LIGNE_RAPP_GENE", "COMMANDE", "INSCRIPTION", "FORMALITE_ENDETTEMENT", "MENTION_MARGINALE", "RADIATION_TOTALE", "ACTE_ENDETTEMENT",
            "CODE_CLOTURE", "CODE_ACTE_PROCE", "CODE_EVE_PRO", "PROCEDURE_COLLECTIVE", "EVENEMENT_PROCEDURE"];
        var oubliees = tables.Select(t => t.Key.ToUpperInvariant()).Where(t => ModeleNeuf.DeV2(t) is not null).Except(remplies).ToList();
        if (oubliees.Count > 0) throw new InvalidOperationException($"observatoire {greffe} : tables nommées par les requêtes et non chargées : {string.Join(", ", oubliees)}");
        foreach (var t in tables.Where(t => ModeleNeuf.DeV2(t.Key) is null))
        {
            await StructureV2Async(cn, [t.Key]);
            await VerserAsync(cn, "v2." + t.Key, $"SELECT {string.Join(", ", t.Select(c => $"[{c["c"]}]"))} FROM dbo.[{t.Key}] WHERE {filtres.GetValueOrDefault(t.Key, "1 = 1")}");
        }
        await Jouer(cn, "UPDATE STATISTICS rcs.Dossier; UPDATE STATISTICS rcs.Action; UPDATE STATISTICS rcs.InscriptionRegistre;");
    }

    /// <summary>Les lignes d'une règle de l'import qui passent <paramref name="filtre"/> (noms neufs), réduites aux colonnes que les requêtes nomment, que la table exige, ou qui disent quelles lignes se montrent (DateFormalite).</summary>
    private static async Task VerserRegleAsync(string cn, TableImport regle, string? filtre, HashSet<string> mots)
    {
        var origine = System.Text.RegularExpressions.Regex.Replace(regle.Source, @"\sORDER BY [\w, ]+$", "", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(5)); // un tri final n'a pas sa place dans une sous-requête
        var exigees = await ExigeesAsync(cn, regle.Cible);
        var lues = regle.Origine!.Colonnes.Where(c => c.V2.Length == 0 || c.V3 is "Id" or "DateFormalite" or "Code" or "Genre" or "Ville" or "Departement" || mots.Contains(c.V2.ToUpperInvariant()) || exigees.ContainsKey(c.V3)).Select(c => c.V3).Distinct().ToList();
        // Un lien qui change de table d'une ligne à l'autre s'écrit « TABLE|numéro » : le moteur de l'import le résout ; ici un dossier garde son numéro V2, un non-inscrit prend le sien, décalé.
        var selon = regle.Liens.Where(l => l.TableV2Visee == LienImport.SelonLaLigne).Select(l => l.Colonne).ToHashSet();
        var choix = string.Join(", ", lues.Select(c => selon.Contains(c) ? $"CAST(SUBSTRING({c}, CHARINDEX('|', {c}) + 1, 20) AS int) + CASE WHEN {c} LIKE 'DOSSIER[_]RCS|%' THEN 0 ELSE 1500000000 END {c}" : c));
        if (regle.TableV2 is { } t && await Scalaire(cn, $"SELECT COL_LENGTH('{regle.Cible}', 'TableV2')") is not (null or DBNull)) await VerserCompleteAsync(cn, regle.Cible, $"SELECT {choix}, N'{t}' TableV2 FROM ({origine}) AS s WHERE {filtre ?? "1 = 1"}");
        else await VerserCompleteAsync(cn, regle.Cible, $"SELECT {choix} FROM ({origine}) AS s WHERE {filtre ?? "1 = 1"}");
    }

    /// <summary>Verse <paramref name="sql"/> ; une colonne que la table exige et que la source ne donne pas (aucune requête ne la lit) prend une valeur neutre.</summary>
    private static async Task VerserCompleteAsync(string cn, string cible, string sql)
    {
        var exigees = await ExigeesAsync(cn, cible);
        var colonnes = new List<string>();
        await using (var source = await OuvrirSourceAsync(sql))
        {
            await using var cmd = new SqlCommand($"SELECT TOP (0) * FROM ({sql}) AS q", source);
            await using var r = await cmd.ExecuteReaderAsync();
            for (var i = 0; i < r.FieldCount; i++)
            {
                exigees.Remove(r.GetName(i));
                // La copie en masse ne convertit pas « money » en « decimal ».
                colonnes.Add(r.GetDataTypeName(i) is "money" or "smallmoney" ? $"CAST(q.[{r.GetName(i)}] AS decimal(19, 4)) AS [{r.GetName(i)}]" : $"q.[{r.GetName(i)}]");
            }
        }
        await VerserAsync(cn, cible, $"SELECT {string.Join(", ", colonnes.Concat(exigees.Select(e => $"{e.Value} AS {e.Key}")))} FROM ({sql}) AS q");
    }

    private static async Task<Dictionary<string, string>> ExigeesAsync(string cn, string cible)
        => (await Lignes(cn, $"SELECT c.name n, t.name t FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id WHERE c.object_id = OBJECT_ID('{cible}') AND c.is_nullable = 0 AND c.default_object_id = 0 AND c.is_identity = 0 AND c.is_computed = 0 AND t.name <> 'timestamp'"))
            .ToDictionary(l => (string)l["n"]!, l => (string)l["t"]! switch { "nvarchar" or "varchar" or "char" or "nchar" => "N''", "date" or "datetime2" or "datetime" => "CAST('19000101' AS datetime)", "uniqueidentifier" => "NEWID()", _ => "0" }, StringComparer.OrdinalIgnoreCase);
}
