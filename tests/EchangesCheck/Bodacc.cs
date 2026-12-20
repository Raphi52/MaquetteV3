using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Schema;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// Section « ANNONCES BODACC » du banc des echanges (lot 6 du plan-e9308773, 19/12/2026) : l'envoi des annonces a la DILA (EDI BODACC_A,
// BODACC_B, BODACC_PCL, BODACC_C) refait par la V3 (Serveur/Socle/Echanges/BodaccAnnonces.cs), compare au code de RIG v2 joue sur les
// MEMES annonces reelles.
//
//   1. LE TEMOIN V2 (OracleV2\OracleBodacc.proj) : Bodacc{A,B,Pcl,C}EdiSortant.cs, leurs enveloppes Xsd\*.cs, les classes generees des
//      schemas DILA, AmiSerialisation.cs et RigXml.cs, compiles tels quels (net48) sur un socle qui ne remplace que la plomberie ;
//   2. LES ANNONCES : celles de la copie de dev (copie de RIG_DEV, %LOCALAPPDATA%\RigV3\donnees-dev.json ou RIGV3_DONNEES_DEV) qui ont
//      leur XML (BDCCR_FLUX_XML) : les plus recentes de chaque famille (immatriculation, modification, radiation, depot des comptes),
//      de chaque type d'annonce (annonce « C », rectificatif « M », sans type) et de chaque etat -- copiees telles quelles, avec leurs
//      bordereaux, actions, dossiers, inscriptions et types, dans deux mondes jetables : la V2 (base EDI + bases RIG, schema dbo) et la
//      V3 (base commune + bases V3, migrations du depot) ; le greffe 6901 recoit une copie des modifications et radiations (fichier
//      multi-greffe). La copie n'a AUCUN bordereau de procedure collective : un bordereau A_PCL est fabrique au format de PROC_ENV_BOD ;
//   3. le temoin V2 extrait et construit ; la V3 fait de meme PAR SA PLANIFICATION (charges « extraire » puis « construire ») ;
//   4. comparaison, 0 ecart attendu : chaque fichier (nom, etat, type, CONTENU du zip : nom et octets du XML), chaque flux (etat,
//      greffe, ligne, reference, octets, fichier, erreur), chaque annonce et chaque bordereau (etats, date et flux de transmission) ;
//      la date d'emission (a la seconde), l'heure de transmission et les dates de la soiree s'ecrivent « {emission} », « {transmission} »,
//      « {du soir} » (la V2 tourne a l'heure reelle, la V3 a l'heure de la soiree jouee, 21:01 puis 21:06) ; le texte d'une erreur
//      de validation, celui du runtime (.NET Framework en francais, .NET 10 en anglais), s'ecrit « {erreur de schema ligne n} » ;
//   5. ce que les fichiers doivent etre, sans la V2 : valides par le schema DILA, un avis par annonce extraite ; un second passage ne
//      refait rien ; l'activation par greffe ; aucun envoi.
internal static class BancBodacc
{
    private const string G1 = "3801", G2 = "6901", Inactif = "7501";
    private const int DernierFichierV2 = 13405718;   // MAX(FICSOR_ID_FICSOR) de EDI_GREFFE_2025 (SQL-DEV\DEV), lu le 19/12/2026 (Program.cs)
    private static readonly string[] Tables = ["BODACC", "BORDEREAU", "TYPE_BODACC", "INSCRIPTION_RCS"];

    public static async Task JouerAsync(string racine, string sourcesV2, string dossierTemoin, Action<bool, string> exiger)
    {
        Console.WriteLine();
        Console.WriteLine("--- Annonces BODACC (lot 6 du plan-e9308773) : immatriculations, modifications, radiations, procédures collectives, dépôts des comptes");
        void Exiger(bool ok, string quoi) => exiger(ok, "BODACC : " + quoi);

        // --- 0. Le temoin V2, les schemas DILA et la copie de dev.
        var sortieTemoin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-bodacc") + Path.DirectorySeparatorChar;
        var (codeConstruction, journalConstruction) = await Lancer("dotnet", ["build", Path.Combine(dossierTemoin, "OracleBodacc.proj"), "--nologo", "-v:q",
                                                                              $"-p:OutputPath={sortieTemoin}", $"-p:SourcesV2={sourcesV2}"]);
        var exeTemoin = Path.Combine(sortieTemoin, "OracleBodacc.exe");
        Exiger(codeConstruction == 0 && File.Exists(exeTemoin),
            $"le temoin V2 se construit depuis les sources V2 non modifiees (Bodacc{{A,B,Pcl,C}}EdiSortant, Xsd, classes des schemas, AmiSerialisation, RigXml){(codeConstruction == 0 ? "" : " : " + Dernieres(journalConstruction))}");
        if (codeConstruction != 0) return;
        var dossierSchemas = Environment.GetEnvironmentVariable("RIGV2_SCHEMAS_BODACC") is { Length: > 0 } ds ? ds : AnnoncesBodacc.DossierSchemasParDefaut;
        Exiger(AnnoncesBodacc.Familles.All(f => File.Exists(Path.Combine(dossierSchemas, f.Schema))),
            $"les schemas DILA de la V2 sont lisibles ({dossierSchemas} ; RIGV2_SCHEMAS_BODACC pour un autre dossier)");
        var fichierDonnees = Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is { Length: > 0 } f0 ? f0
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        Exiger(File.Exists(fichierDonnees), $"la copie de dev est decrite ({fichierDonnees} ; RIGV3_DONNEES_DEV pour un autre fichier)");
        if (!File.Exists(fichierDonnees)) return;
        var donnees = JsonNode.Parse(await File.ReadAllTextAsync(fichierDonnees))!.AsObject();
        var serveurCopie = (string)donnees["serveur"]!;
        string Connexion(string baseCopie)
        {
            var b = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
            if (!string.Equals(b.DataSource, serveurCopie, StringComparison.OrdinalIgnoreCase)) b = new SqlConnectionStringBuilder(BaseJetable.ServeurDeveloppement) { DataSource = serveurCopie };
            b.InitialCatalog = baseCopie;
            return b.ConnectionString;
        }
        var copieV2 = Connexion((string)donnees["copie"]!);
        var copieV3 = Connexion((string)donnees["baseV3"]!);

        // --- 1. Les annonces : les deux plus recentes de chaque famille, type d'annonce et paire d'etats (annonce, bordereau).
        var choisies = await Lignes(copieV2, """
            WITH a AS (
                SELECT b.BDCCR_ID_BDCRC AS Id, ISNULL(b.BDCCR_TYPE_ANNONCE, '-') AS TypeAnnonce, ISNULL(b.BDCCR_ETAT_XML, '-') AS EtatAnnonce,
                       ISNULL(r.BRDRC_ETAT_XML, '-') AS EtatBordereau, r.BRDRC_TYPE_BODACC AS TypeBordereau,
                       CASE WHEN r.BRDRC_TYPE_BODACC IN ('A', 'AU', 'AP', 'AUI', 'ANU', 'AUIP') THEN 'immatriculation'
                            WHEN r.BRDRC_TYPE_BODACC IN ('B', 'BR', 'B_R') THEN CASE WHEN b.BDCCR_FLUX_XML LIKE '%<radiationAuRCS%' THEN 'radiation' ELSE 'modification' END
                            WHEN r.BRDRC_TYPE_BODACC = 'C' THEN 'dépôt des comptes' ELSE 'autre (' + r.BRDRC_TYPE_BODACC + ')' END AS Famille
                FROM BODACC AS b JOIN BORDEREAU AS r ON r.BRDRC_ID_BRDRC = b.BDCCR_ID_BRDRC
                WHERE b.BDCCR_FLUX_XML IS NOT NULL),
            r AS (SELECT *, ROW_NUMBER() OVER (PARTITION BY Famille, TypeAnnonce, EtatAnnonce, EtatBordereau ORDER BY Id DESC) AS Rang FROM a)
            SELECT Id, Famille, TypeAnnonce, EtatAnnonce, EtatBordereau, TypeBordereau, Rang FROM r
            WHERE Rang <= 2 OR (Rang <= 4 AND Famille IN ('modification', 'radiation') AND TypeAnnonce = 'C') ORDER BY Id;
            """);
        // Le greffe 6901 recoit les 3e et 4e modifications et radiations : d'autres annonces que celles du 3801 (la contrainte « clefUnique »
        // des schemas DILA refuse deux fois le meme identifiantClient dans un fichier).
        var choisiesG2 = choisies.Where(c => Convert.ToInt64(c[6], CultureInfo.InvariantCulture) > 2).ToList();
        choisies = [.. choisies.Where(c => Convert.ToInt64(c[6], CultureInfo.InvariantCulture) <= 2)];
        var familles = choisies.GroupBy(c => (string)c[1]).ToDictionary(g => g.Key, g => g.Count());
        Console.WriteLine("    annonces de la copie : " + string.Join(", ", familles.Select(p => p.Key + " " + p.Value)));
        Exiger(new[] { "immatriculation", "modification", "radiation", "dépôt des comptes" }.All(familles.ContainsKey),
            $"les quatre familles RCS sont dans la copie de dev, avec leur XML ({choisies.Count} annonces retenues)");
        if (choisies.Count == 0) return;
        var ids = string.Join(",", choisies.Select(c => (int)c[0]));
        var idsG2 = string.Join(",", choisiesG2.Select(c => (int)c[0]));
        var restes = Convert.ToInt32(await Scalaire(copieV2, """
            SELECT COUNT(*) FROM BODACC AS b JOIN BORDEREAU AS r ON r.BRDRC_ID_BRDRC = b.BDCCR_ID_BRDRC
            WHERE r.BRDRC_ETAT_XML = '3' AND b.BDCCR_ETAT_XML = '1' AND r.BRDRC_TYPE_BODACC IN ('A', 'AU', 'AP', 'AUI', 'ANU', 'AUIP', 'B', 'BR', 'B_R', 'C');
            """), CultureInfo.InvariantCulture);
        Console.WriteLine($"    constat : {restes} annonces de la copie ont un bordereau envoye (« 3 ») et sont encore « a envoyer » (BDCCR_ETAT_XML = 1) : l'ancien pipeline ne les a pas closes, la regle de la V2 les renverrait");

        // --- 2. Les deux mondes.
        var instance = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()).DataSource;
        var authentification = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        authentification.Remove("Data Source");
        await using var v2Edi = await BaseJetable.CreerAsync("BodaccV2Edi");
        await using var v2G1 = await BaseJetable.CreerAsync("BodaccV2G" + G1);
        await using var v2G2 = await BaseJetable.CreerAsync("BodaccV2G" + G2);
        await using var commune = await BaseJetable.CreerAsync("BodaccV3Commune");
        await using var v3G1 = await BaseJetable.CreerAsync("BodaccV3G" + G1);
        await using var v3G2 = await BaseJetable.CreerAsync("BodaccV3G" + G2);
        var migrations = Path.Combine(racine, "Base", "migrations");
        foreach (var b in new[] { commune, v3G1, v3G2 }) await Migrateur.AppliquerAsync(b.Connexion, migrations);
        await Sql(v2Edi.Connexion, $"""
            CREATE TABLE dbo.FLUX_SORTANT (FLUSOR_ID_FLUSOR int IDENTITY(1, 1) NOT NULL PRIMARY KEY, FLUSOR_CODE_EDI varchar(20) NOT NULL,
                FLUSOR_CODE_GREFFE char(4) NOT NULL, FLUSOR_ETAT int NOT NULL, FLUSOR_FLUX varbinary(max) NULL, FLUSOR_FLUX_TYPE varchar(3) NULL,
                FLUSOR_RIG_ID int NULL, FLUSOR_REFERENCE varchar(1024) NULL, FLUSOR_ID_FICSOR int NULL, FLUSOR_DATE_CREATION datetime NOT NULL,
                FLUSOR_DATE_FICHIER datetime NULL, FLUSOR_ERREUR varchar(max) NULL);
            CREATE TABLE dbo.FICHIER_SORTANT (FICSOR_ID_FICSOR int IDENTITY({DernierFichierV2 + 1}, 1) NOT NULL PRIMARY KEY, FICSOR_CODE_EDI varchar(20) NOT NULL,
                FICSOR_ETAT int NOT NULL, FICSOR_FICHIER varbinary(max) NULL, FICSOR_NOM_FICHIER varchar(128) NULL, FICSOR_FICHIER_TYPE varchar(3) NULL,
                FICSOR_DATE_CREATION datetime NOT NULL, FICSOR_ERREUR varchar(max) NULL, FICSOR_IDF_CFT varchar(128) NULL);
            """);
        foreach (var (v2, v3, liste) in new[] { (v2G1, v3G1, ids), (v2G2, v3G2, idsG2) })
        {
            // Les tables de la V2, structure et lignes de la copie V2 (dbo) ; dans la V3, la structure de la copie V3 (v2.*) et les MEMES lignes.
            foreach (var t in Tables.Append("ACTION_RCS").Append("DOSSIER_RCS")) await CopierStructure(copieV2, "dbo." + t, v2.Connexion, "dbo." + t);
            foreach (var t in Tables) await CopierStructure(copieV3, "v2." + t, v3.Connexion, "v2." + t);
            if (liste.Length == 0) continue;
            var filtres = new Dictionary<string, string>
            {
                ["BODACC"] = $"BDCCR_ID_BDCRC IN ({liste})",
                ["BORDEREAU"] = $"BRDRC_ID_BRDRC IN (SELECT BDCCR_ID_BRDRC FROM BODACC WHERE BDCCR_ID_BDCRC IN ({liste}))",
                ["TYPE_BODACC"] = "1 = 1",
                ["INSCRIPTION_RCS"] = $"INSRC_ID_INSRC IN (SELECT ACTRC_ID_INSRC FROM ACTION_RCS WHERE ACTRC_ID_BDCRC IN ({liste}))",
            };
            foreach (var t in Tables)
            {
                await CopierLignes(copieV2, "dbo." + t, v2.Connexion, "dbo." + t, filtres[t]);
                await CopierLignes(copieV2, "dbo." + t, v3.Connexion, "v2." + t, filtres[t]);
            }
            await CopierLignes(copieV2, "dbo.ACTION_RCS", v2.Connexion, "dbo.ACTION_RCS", $"ACTRC_ID_BDCRC IN ({liste})");
            await CopierLignes(copieV2, "dbo.DOSSIER_RCS", v2.Connexion, "dbo.DOSSIER_RCS", $"DSSRC_ID_DSRCS IN (SELECT ACTRC_ID_DSRCS FROM ACTION_RCS WHERE ACTRC_ID_BDCRC IN ({liste}))");
            await CopierLignes(copieV3, "rec.ActionRegistre", v3.Connexion, "rec.ActionRegistre", $"IdAnnonceBodacc IN ({liste})");
            await CopierLignes(copieV3, "rec.DossierRcs", v3.Connexion, "rec.DossierRcs", $"Id IN (SELECT IdDossier FROM rec.ActionRegistre WHERE IdAnnonceBodacc IN ({liste}))");
        }
        // Le bordereau de procedures collectives, au format de PROC_ENV_BOD (OPE_A_ENVOYER.cs:135, :381-420 : BRDRC_DONNEES_XML = le
        // document « <listeAvis> ... </listeAvis> » entier) : valide (« 2 »), pas encore transmis. Et un bordereau A_PCL deja transmis.
        const string DonneesPcl = "<listeAvis>\r\n  <annonce>\r\n    <identifiantClient>3801PCL0001</identifiantClient>\r\n  </annonce>\r\n</listeAvis>";
        foreach (var (b, schema) in new[] { (v2G1, "dbo"), (v3G1, "v2") })
            await Sql(b.Connexion, $"""
                SET IDENTITY_INSERT {schema}.BORDEREAU ON;
                INSERT INTO {schema}.BORDEREAU (BRDRC_ID_BRDRC, BRDRC_ID_DMND, BRDRC_NUMERO_BORDEREAU, BRDRC_TYPE_BODACC, BRDRC_NOMBRE, BRDRC_DONNEES_XML, BRDRC_ETAT_XML, BRDRC_ID_TRANSMISSION_XML)
                VALUES (990001, 0, 'PCLBANC1', 'A_PCL', 1, @x, '2', NULL), (990002, 0, 'PCLBANC2', 'A_PCL', 1, @x, '2', 4242);
                SET IDENTITY_INSERT {schema}.BORDEREAU OFF;
                """, ("@x", DonneesPcl));

        // Le jour du passage, lu UNE seule fois, juste avant la premiere date posee : la veille ci-dessous, la soiree de la V3 (21:00 heure du
        // greffe), le nom attendu des fichiers et la comparaison des dates en partent (le temoin V2 joue la sienne dans les secondes qui suivent,
        // a l'heure reelle). Relu a chaque comparaison (corrige au lot 14 du plan-e9308773), un passage qui franchissait minuit cherchait la
        // soiree jouee au jour suivant et rougissait sans defaut (contre-epreuve : « aujourd'hui » force au lendemain a la comparaison).
        var aujourdhui = DateTime.Today;

        // Flux deja la dans la base EDI : l'essai en erreur d'une annonce d'immatriculation (repris, pas double), un flux d'un greffe
        // inactif, un flux d'un autre EDI.
        var veille = aujourdhui.AddDays(-1).AddHours(21);
        var reprise = choisies.First(c => (string)c[1] == "immatriculation" && (string)c[2] == "C");
        var fluxAnciens = new (string Edi, string Greffe, int Etat, string Texte, int RigId, string? Erreur)[]
        {
            (AnnoncesBodacc.A.CodeEdi, G1, EtatsFluxSortant.ErreurExtraction, "<essai/>", (int)reprise[0], "Erreur d'extraction de la veille"),
            (AnnoncesBodacc.A.CodeEdi, Inactif, EtatsFluxSortant.Extrait, "<inactif/>", 750101, null),
            ("BDF_RCS", G1, EtatsFluxSortant.Extrait, "AVIS RCS", 380199, null),
        };
        foreach (var f in fluxAnciens)
        {
            var octets = Encoding.UTF8.GetBytes(f.Texte);
            await Sql(v2Edi.Connexion, """
                INSERT INTO dbo.FLUX_SORTANT (FLUSOR_CODE_EDI, FLUSOR_CODE_GREFFE, FLUSOR_ETAT, FLUSOR_FLUX, FLUSOR_FLUX_TYPE, FLUSOR_RIG_ID, FLUSOR_REFERENCE, FLUSOR_DATE_CREATION, FLUSOR_ERREUR)
                VALUES (@edi, @g, @e, @f, 'XML', @r, 'ancien', @d, @err);
                """, ("@edi", f.Edi), ("@g", f.Greffe), ("@e", f.Etat), ("@f", octets), ("@r", f.RigId), ("@d", veille), ("@err", f.Erreur));
            await Sql(commune.Connexion, """
                INSERT INTO edi.FluxSortant (CodeEdi, CodeGreffe, Etat, Flux, Type, RigId, Reference, CreeLe, Erreur)
                VALUES (@edi, @g, @e, @f, 'XML', @r, 'ancien', @d, @err);
                """, ("@edi", f.Edi), ("@g", f.Greffe), ("@e", f.Etat), ("@f", octets), ("@r", f.RigId), ("@d", veille), ("@err", f.Erreur));
        }
        foreach (var (code, nomBase) in new[] { (G1, v3G1.Nom), (G2, v3G2.Nom), (Inactif, BaseJetable.Prefixe + "inexistante") })
            await Sql(commune.Connexion, """
                INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
                VALUES (@c, @n, @s, @v2, @v3, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
                """, ("@c", code), ("@n", "Greffe " + code + " du banc"), ("@s", instance), ("@v2", "RIG_BANC_" + code), ("@v3", nomBase));
        Console.WriteLine($"    bases : {v2Edi.Nom}, {v2G1.Nom}, {v2G2.Nom} (V2) ; {commune.Nom}, {v3G1.Nom}, {v3G2.Nom} (V3)");

        // --- 3. Le soir, des deux cotes.
        var dossierSortie = Path.Combine(Path.GetTempPath(), "EchangesBodacc_" + Guid.NewGuid().ToString("N")[..8]);
        var tmpTemoin = Path.Combine(Path.GetTempPath(), "EchangesBodacc_V2_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tmpTemoin);
        IConfiguration Config(params (string Cle, string? Valeur)[] cles)
        {
            var valeurs = new Dictionary<string, string?> { [CatalogueGreffes.CleAuthentification] = authentification.ConnectionString };
            foreach (var (cle, valeur) in cles) valeurs[cle] = valeur;
            return new ConfigurationBuilder().AddInMemoryCollection(valeurs).Build();
        }
        var configuration = Config((EnvoiAnnoncesBodacc.CleGreffes, $"{G1},{G2}"), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, dossierSortie),
                                   (EnvoiAnnoncesBodacc.CleSchemas, dossierSchemas));
        var baseCommune = new BaseRig(commune.Connexion);
        var catalogue = new CatalogueGreffes(baseCommune, configuration);
        var journal = new JournalErreurs(baseCommune, NullLogger<JournalErreurs>.Instance);
        // La V3 joue sa soiree a l'heure du greffe (21:01 pour extraire, 21:06 pour construire) ; la V2, a l'heure reelle.
        var horloge = new Horloge();
        var envoi = new EnvoiAnnoncesBodacc(catalogue, baseCommune, journal, new ReglagesSupervision(), configuration, NullLogger<EnvoiAnnoncesBodacc>.Instance, horloge);
        await using (var cn = await baseCommune.OuvrirAsync())
            await FluxSortants.ReprendreNumerotationAsync(cn, DernierFichierV2, CancellationToken.None);

        string[] ArgumentsTemoin() =>
        [
            "--edi", PourV2(v2Edi.Connexion), "--greffe", $"{G1}={PourV2(v2G1.Connexion)}", "--greffe", $"{G2}={PourV2(v2G2.Connexion)}",
            "--actifs", $"{G1},{G2}", "--tmp", tmpTemoin,
            .. AnnoncesBodacc.Familles.SelectMany(f => new[] { "--param", $"{f.CodeEdi}:SchemaValidateur={envoi.Schema(f).Validateur}",
                                                              "--param", $"{f.CodeEdi}:SchemaLocation={envoi.Schema(f).Localisation}" }),
        ];
        var debut = DateTime.Now.AddSeconds(-1);
        var (codeV2, sortieV2) = await Lancer(exeTemoin, ArgumentsTemoin());
        var resumeV2 = Regex.Match(sortieV2, @"extraits=(\d+) fichiers=(\d+)");
        Exiger(codeV2 == 0 && resumeV2.Success, $"le code V2 extrait et construit ({Resume(sortieV2)})");

        var paris = TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");
        DateTime Utc(int h, int m) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(aujourdhui.AddHours(h).AddMinutes(m), DateTimeKind.Unspecified), paris);
        var fiches = (await catalogue.ListerAsync()).ToDictionary(f => f.Code);
        async Task<string> Dues(string code, int h, int m) => string.Join(",", await envoi.ChargesDuesAsync(fiches[code], Utc(h, m), CancellationToken.None));
        Exiger(await Dues(G1, 20, 59) == "" && await Dues(G1, 21, 0) == EnvoiAnnoncesBodacc.ChargeExtraire && await Dues(Inactif, 21, 0) == "",
            "planification : rien a 20:59 heure du greffe ; a 21:00, « extraire » est du pour un greffe actif qui a des annonces ; jumeau : rien pour un greffe inactif");
        var element = 0L;
        async Task Traiter(string greffe, string charge)
            => await envoi.TraiterAsync(new ElementFile(++element, EnvoiAnnoncesBodacc.NomTraitement, greffe, charge, 0), CancellationToken.None);
        horloge.Utc = Utc(21, 1);
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeExtraire);
        await Traiter(G2, EnvoiAnnoncesBodacc.ChargeExtraire);
        var demain = (aujourdhui.AddDays(1) - aujourdhui).Days;
        Exiger(await Dues(G1, 21, 4) == "" && await Dues(G1, 21, 5) == EnvoiAnnoncesBodacc.ChargeConstruire && await Dues(G1, 6, 0) == ""
               && string.Join(",", await envoi.ChargesDuesAsync(fiches[G1], Utc(21, 0).AddDays(demain), CancellationToken.None)).StartsWith(EnvoiAnnoncesBodacc.ChargeExtraire, StringComparison.Ordinal),
            "planification : apres l'extraction, « construire » est du a 21:05, pas a 21:04 ni a 06:00 ; plus d'« extraire » ce soir (les annonces en erreur restent « a envoyer ») ; jumeau : le lendemain a 21:00, elles sont reprises, comme la V2");
        horloge.Utc = Utc(21, 6);
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire);
        await Traiter(G2, EnvoiAnnoncesBodacc.ChargeConstruire);
        var fin = DateTime.Now.AddSeconds(1);
        var journalV3 = await Lignes(commune.Connexion, $"SELECT Message FROM soc.ErreurTechnique WHERE Programme = 'traitement {EnvoiAnnoncesBodacc.NomTraitement}' ORDER BY 1;");
        foreach (var l in journalV3) Console.WriteLine("    journal V3 : " + ((string?)l[0] ?? "").Replace("\r\n", " / ")[..Math.Min(((string?)l[0] ?? "").Length, 400)]);
        foreach (var l in sortieV2.Split('\n').Where(l => l.StartsWith("LOG", StringComparison.Ordinal))) Console.WriteLine("    journal V2 : " + l.Trim()[..Math.Min(l.Trim().Length, 400)]);

        // --- 4. Comparaison des deux mondes.
        string Normaliser(string texte) => Regex.Replace(Regex.Replace(Regex.Replace(texte,
            @"<dateHeureEmission>(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d)</dateHeureEmission>", m => Dans(DateTime.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)) ? "<dateHeureEmission>{emission}</dateHeureEmission>" : m.Value),
            @"^\d\d/\d\d/\d{4} \d\d:\d\d:\d\d$", m => Dans(DateTime.ParseExact(m.Value, "dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture)) ? "{transmission}" : m.Value),
            @"RIG\.XML\.RigXml(\r\n - .*? \(ligne (\d+)\)(\r\n(?! - ).*)*)+", m => "{erreur de schema ligne " + string.Join(",", m.Groups[2].Captures.Select(c => c.Value)) + "}", RegexOptions.Singleline);
        // Une date de la soiree : celle de la V2 (l'heure reelle du banc) ou celle de la V3 (21:00 a 21:10, le soir joue, ou le lendemain), le jour
        // etant celui du debut du passage (aujourdhui), pas celui de la comparaison.
        bool Dans(DateTime t) => (t >= debut.AddSeconds(-1) && t <= fin) || (t.TimeOfDay >= new TimeSpan(21, 0, 0) && t.TimeOfDay <= new TimeSpan(21, 10, 0) && t.Date >= aujourdhui && t.Date <= aujourdhui.AddDays(1));
        string Cellule(object? v) => v switch
        {
            null => "NULL",
            byte[] o when o.Length > 2 && o[0] == 'P' && o[1] == 'K' => "zip[" + string.Join(" ; ", Entrees(o).Select(e => e.Nom + " : " + Normaliser(Encoding.UTF8.GetString(e.Octets)) + (e.Octets.Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }) ? " (BOM)" : ""))) + "]",
            byte[] o => Normaliser(Encoding.UTF8.GetString(o)),
            DateTime d => d > veille ? "{du soir}" : d.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
            var x => Normaliser(Convert.ToString(x, CultureInfo.InvariantCulture) ?? ""),
        };
        async Task<List<string>> Monde(string edi, string g1, string g2, bool v2)
        {
            var lignes = new List<string>();
            foreach (var l in await Lignes(edi, v2
                ? "SELECT 'fichier', FICSOR_ID_FICSOR, FICSOR_CODE_EDI, FICSOR_ETAT, FICSOR_NOM_FICHIER, FICSOR_FICHIER_TYPE, FICSOR_IDF_CFT, FICSOR_ERREUR, FICSOR_FICHIER FROM dbo.FICHIER_SORTANT ORDER BY 2;"
                : "SELECT 'fichier', Id, CodeEdi, Etat, Nom, Type, IdfCft, Erreur, Contenu FROM edi.FichierSortant ORDER BY 2;"))
                lignes.Add(string.Join(" | ", l.Select(Cellule)));
            foreach (var l in await Lignes(edi, v2
                ? "SELECT 'flux', FLUSOR_ID_FLUSOR, FLUSOR_CODE_EDI, RTRIM(FLUSOR_CODE_GREFFE), FLUSOR_ETAT, FLUSOR_RIG_ID, FLUSOR_REFERENCE, FLUSOR_FLUX_TYPE, FLUSOR_ID_FICSOR, FLUSOR_DATE_FICHIER, FLUSOR_DATE_CREATION, FLUSOR_ERREUR, FLUSOR_FLUX FROM dbo.FLUX_SORTANT ORDER BY 2;"
                : "SELECT 'flux', Id, CodeEdi, CodeGreffe, Etat, RigId, Reference, Type, IdFichier, FichierLe, CreeLe, Erreur, Flux FROM edi.FluxSortant ORDER BY 2;"))
                lignes.Add(string.Join(" | ", l.Select(Cellule)));
            var schema = v2 ? "dbo" : "v2";
            foreach (var (g, b) in new[] { (G1, g1), (G2, g2) })
            {
                foreach (var l in await Lignes(b, $"SELECT 'annonce {g}', BDCCR_ID_BDCRC, BDCCR_ETAT_XML FROM {schema}.BODACC ORDER BY 2;"))
                    lignes.Add(string.Join(" | ", l.Select(Cellule)));
                foreach (var l in await Lignes(b, $"SELECT 'bordereau {g}', BRDRC_ID_BRDRC, BRDRC_TYPE_BODACC, BRDRC_ETAT_XML, BRDRC_DATE_TRANSMISSION, BRDRC_ID_TRANSMISSION_XML FROM {schema}.BORDEREAU ORDER BY 2;"))
                    lignes.Add(string.Join(" | ", l.Select(Cellule)));
            }
            return lignes;
        }
        var mondeV2 = await Monde(v2Edi.Connexion, v2G1.Connexion, v2G2.Connexion, true);
        var mondeV3 = await Monde(commune.Connexion, v3G1.Connexion, v3G2.Connexion, false);
        var ecarts = Ecarts(mondeV2, mondeV3);
        var nFichiers = mondeV2.Count(l => l.StartsWith("fichier", StringComparison.Ordinal));
        var nFlux = mondeV2.Count(l => l.StartsWith("flux", StringComparison.Ordinal));
        Exiger(ecarts.Count == 0 && nFichiers > 0,
            $"V3 = V2 sur les memes annonces, 0 ecart : {nFichiers} fichiers (contenu du zip compris), {nFlux} flux, {choisies.Count + choisiesG2.Count} annonces et leurs bordereaux, colonne a colonne ({mondeV2.Count} lignes ; " +
            $"{(ecarts.Count == 0 ? "aucun ecart" : string.Join(" || ", ecarts.Take(3)))})");
        foreach (var ligne in mondeV3) Console.WriteLine("      " + (ligne.Length > 260 ? ligne[..260] + "…" : ligne));

        // Ce que chaque fichier doit etre, sans la V2 : nom, une entree XML valide par le schema, numero de transmission = numero du
        // fichier, l'emplacement du schema, un avis par flux integre ; depose tel quel ; les familles attendues ont leur fichier.
        var fichiersV3 = await Lignes(commune.Connexion, "SELECT Id, CodeEdi, Nom, Contenu, Chemin, (SELECT COUNT(*) FROM edi.FluxSortant AS f WHERE f.IdFichier = s.Id) FROM edi.FichierSortant AS s ORDER BY Id;");
        var controles = new List<string>();
        foreach (var l in fichiersV3)
        {
            var (id, code, nom, contenu, chemin, flux) = ((int)l[0]!, (string)l[1]!, (string)l[2]!, (byte[])l[3]!, (string?)l[4], (int)l[5]!);
            var f = AnnoncesBodacc.Familles.Single(x => x.CodeEdi == code);
            var entree = Entrees(contenu).Single();
            var xml = new XmlDocument();
            xml.Load(new MemoryStream(entree.Octets));
            var schemas = new XmlSchemaSet { XmlResolver = XmlResolver.FileSystemResolver };
            schemas.Add(null, Path.Combine(dossierSchemas, f.Schema));
            var invalide = "";
            xml.Schemas = schemas;
            xml.Validate((_, e) => invalide += e.Message);
            var avis = xml.DocumentElement!["listeAvis"]!.ChildNodes.Count;
            var attendu = f.PrefixeFichier + aujourdhui.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + id.ToString(CultureInfo.InvariantCulture)[^4..];
            var ok = nom == attendu + ".XML.zip" && entree.Nom == attendu + ".xml" && invalide == "" && xml.DocumentElement["numeroTransmission"]!.InnerText == id.ToString(CultureInfo.InvariantCulture)
                     && xml.DocumentElement.GetAttribute("noNamespaceSchemaLocation", "http://www.w3.org/2001/XMLSchema-instance") == f.Schema
                     && (f.ParBordereau || avis == flux) && chemin is not null && File.ReadAllBytes(chemin).SequenceEqual(contenu);
            controles.Add($"{nom} : {avis} avis, {flux} flux{(ok ? "" : " (ECHEC" + (invalide == "" ? "" : " : " + invalide) + ")")}");
            if (!ok) controles.Add("ECHEC");
        }
        Exiger(fichiersV3.Count > 0 && !controles.Contains("ECHEC") && Directory.GetFiles(dossierSortie).Length == fichiersV3.Count,
            $"chaque fichier, sans la V2 : IT<famille><aaaammjj><4 chiffres>.XML.zip, un XML valide par le schema DILA, numero = numero du fichier, un avis par flux, depose tel quel ({string.Join(" ; ", controles)})");
        var familleFichiers = fichiersV3.Select(l => (string)l[1]!).ToHashSet();
        Exiger(familleFichiers.SetEquals([AnnoncesBodacc.A.CodeEdi, AnnoncesBodacc.B.CodeEdi, AnnoncesBodacc.Pcl.CodeEdi, AnnoncesBodacc.C.CodeEdi]),
            $"un fichier par famille : immatriculations, modifications et radiations, procedures collectives, depots des comptes ({string.Join(", ", familleFichiers)})");
        var pcl = mondeV3.FirstOrDefault(l => l.StartsWith("fichier", StringComparison.Ordinal) && l.Contains(AnnoncesBodacc.Pcl.CodeEdi, StringComparison.Ordinal)) ?? "";
        var bordereauxPcl = mondeV3.Where(l => l.StartsWith($"bordereau {G1} | 99000", StringComparison.Ordinal)).ToList();
        Exiger(pcl.Contains("<listeAvis />", StringComparison.Ordinal) && bordereauxPcl.Count == 2 && bordereauxPcl[0].Contains("| 3 |", StringComparison.Ordinal)
               && bordereauxPcl[1].Contains("| 2 |", StringComparison.Ordinal),
            "CONSTAT (defaut de la V2, reproduit) : un bordereau A_PCL au format de PROC_ENV_BOD (« <listeAvis> » deja la) est enveloppe une 2e fois par BodaccPcl.AddAnnonce : 0 avis dans le fichier, bordereau marque « 3 » transmis ; jumeau : un A_PCL deja transmis n'est pas repris");

        // --- 5. Un second soir sans annonce nouvelle : les deux mondes ne refont que les annonces en erreur, et restent egaux.
        var (codeBis, sortieBis) = await Lancer(exeTemoin, ArgumentsTemoin());
        horloge.Utc = Utc(21, 1).AddDays(demain);
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeExtraire);
        await Traiter(G2, EnvoiAnnoncesBodacc.ChargeExtraire);
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire);
        fin = DateTime.Now.AddSeconds(1);
        var ecartsBis = Ecarts(await Monde(v2Edi.Connexion, v2G1.Connexion, v2G2.Connexion, true), await Monde(commune.Connexion, v3G1.Connexion, v3G2.Connexion, false));
        Exiger(codeBis == 0 && sortieBis.Contains("fichiers=0", StringComparison.Ordinal) && ecartsBis.Count == 0
               && (int)(await Scalaire(commune.Connexion, "SELECT COUNT(*) FROM edi.FichierSortant;"))! == fichiersV3.Count,
            $"second passage : aucun fichier de plus des deux cotes ({Resume(sortieBis)}), les annonces en erreur sont reprises sur leur flux, les deux mondes restent egaux ({ecartsBis.Count} ecart(s){(ecartsBis.Count == 0 ? "" : " : " + ecartsBis[0])})");

        // Les reglages : sans reglage, aucun greffe n'est actif ; actif sans dossier de sortie = refus au demarrage ; « * » les active tous.
        var parDefaut = new EnvoiAnnoncesBodacc(catalogue, baseCommune, journal, new ReglagesSupervision(), Config(), NullLogger<EnvoiAnnoncesBodacc>.Instance);
        Exception? sansDossier = null;
        try { _ = new EnvoiAnnoncesBodacc(catalogue, baseCommune, journal, new ReglagesSupervision(), Config((EnvoiAnnoncesBodacc.CleGreffes, "*")), NullLogger<EnvoiAnnoncesBodacc>.Instance); }
        catch (InvalidOperationException e) { sansDossier = e; }
        var tous = new EnvoiAnnoncesBodacc(catalogue, baseCommune, journal, new ReglagesSupervision(),
            Config((EnvoiAnnoncesBodacc.CleGreffes, "*"), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, dossierSortie)), NullLogger<EnvoiAnnoncesBodacc>.Instance);
        Exiger(!parDefaut.EstActif(G1) && (await parDefaut.ChargesDuesAsync(fiches[G1], Utc(21, 0), CancellationToken.None)).Count == 0
               && sansDossier?.Message.Contains(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, StringComparison.Ordinal) == true && tous.EstActif(Inactif)
               && parDefaut.Schema(AnnoncesBodacc.A) == new SchemaBodacc(Path.Combine(AnnoncesBodacc.DossierSchemasParDefaut, "Bodacc_RCI_ent_v180.xsd"), "Bodacc_RCI_ent_v180.xsd", ""),
            $"reglages : {EnvoiAnnoncesBodacc.CleGreffes} vide par defaut = rien ne part ; actif sans dossier de sortie = refus au demarrage ; jumeau « * » ; schemas de \\\\ged2 par defaut");

        try { Directory.Delete(dossierSortie, true); Directory.Delete(tmpTemoin, true); }
        catch (IOException e) { Console.WriteLine("Nettoyage incomplet : " + e.Message); }
    }

    // ------------------------------------------------------------------------------------------------------------------------
    /// <summary>L'heure que la V3 lit (TimeProvider) : celle de la soiree jouee, dans le fuseau du poste.</summary>
    private sealed class Horloge : TimeProvider
    {
        public DateTime Utc { get; set; } = DateTime.UtcNow;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Utc, DateTimeKind.Utc));
    }

    private static List<(string Nom, byte[] Octets)> Entrees(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        return [.. archive.Entries.Select(e => { using var s = e.Open(); using var ms = new MemoryStream(); s.CopyTo(ms); return (e.FullName, ms.ToArray()); })];
    }

    private static async Task Sql(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<object?> Scalaire(string connexion, string sql)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        var v = await cmd.ExecuteScalarAsync();
        return v is DBNull ? null : v;
    }

    private static async Task<List<object?[]>> Lignes(string connexion, string sql)
    {
        var lues = new List<object?[]>();
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var ligne = new object?[r.FieldCount];
            for (var i = 0; i < r.FieldCount; i++) ligne[i] = r.IsDBNull(i) ? null : r.GetValue(i);
            lues.Add(ligne);
        }
        return lues;
    }

    /// <summary>La table <paramref name="table"/> de <paramref name="source"/>, creee dans <paramref name="cible"/> sous le nom
    /// <paramref name="tableCible"/> : memes colonnes, memes types, identite comprise, sans contrainte.</summary>
    private static async Task CopierStructure(string source, string table, string cible, string tableCible)
    {
        var colonnes = await Lignes(source, $"""
            SELECT c.name, t.name, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity
            FROM sys.columns AS c JOIN sys.types AS t ON t.user_type_id = c.user_type_id WHERE c.object_id = OBJECT_ID('{table}') ORDER BY c.column_id
            """);
        if (colonnes.Count == 0) throw new InvalidOperationException($"{table} absente de la copie de dev");
        static string Type(object?[] c)
        {
            var t = (string)c[1]!;
            var l = Convert.ToInt32(c[2], CultureInfo.InvariantCulture);
            return t switch
            {
                "varchar" or "char" or "varbinary" or "binary" => $"{t}({(l == -1 ? "max" : l.ToString(CultureInfo.InvariantCulture))})",
                "nvarchar" or "nchar" => $"{t}({(l == -1 ? "max" : (l / 2).ToString(CultureInfo.InvariantCulture))})",
                "decimal" or "numeric" => $"{t}({c[3]}, {c[4]})",
                "datetime2" or "time" or "datetimeoffset" => $"{t}({c[4]})",
                _ => t,
            };
        }
        var definition = string.Join(", ", colonnes.Select(c => $"[{c[0]}] {Type(c)}{((bool)c[6]! ? " IDENTITY(1, 1)" : "")}{((bool)c[5]! ? " NULL" : " NOT NULL")}"));
        await Sql(cible, $"IF OBJECT_ID('{tableCible}', 'U') IS NULL CREATE TABLE {tableCible} ({definition});");
    }

    /// <summary>Les lignes de <paramref name="table"/> qui passent <paramref name="filtre"/>, copiees telles quelles (identite comprise) dans
    /// <paramref name="tableCible"/>, sur les colonnes communes.</summary>
    private static async Task CopierLignes(string source, string table, string cible, string tableCible, string filtre)
    {
        async Task<HashSet<string>> Colonnes(string cn, string t) => [.. (await Lignes(cn, $"SELECT name FROM sys.columns WHERE object_id = OBJECT_ID('{t}')")).Select(l => (string)l[0]!)];
        var communes = (await Colonnes(source, table)).Intersect(await Colonnes(cible, tableCible), StringComparer.OrdinalIgnoreCase).ToList();
        await using var cnSource = new SqlConnection(source);
        await cnSource.OpenAsync();
        await using var cmd = new SqlCommand($"SELECT {string.Join(", ", communes.Select(c => "[" + c + "]"))} FROM {table} WHERE {filtre}", cnSource) { CommandTimeout = 300 };
        await using var r = await cmd.ExecuteReaderAsync();
        await using var cnCible = new SqlConnection(cible);
        await cnCible.OpenAsync();
        using var copie = new SqlBulkCopy(cnCible, SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.KeepNulls, null) { DestinationTableName = tableCible, BulkCopyTimeout = 300 };
        foreach (var c in communes) copie.ColumnMappings.Add(c, c);
        await copie.WriteToServerAsync(r);
    }

    private static List<string> Ecarts(List<string> v2, List<string> v3)
    {
        var ecarts = new List<string>();
        for (var i = 0; i < Math.Max(v2.Count, v3.Count); i++)
        {
            var a = i < v2.Count ? v2[i] : "(absente)";
            var b = i < v3.Count ? v3[i] : "(absente)";
            if (a != b) ecarts.Add($"ligne {i + 1} : V2 « {Difference(a, b)} » / V3 « {Difference(b, a)} »");
        }
        return ecarts;
    }

    /// <summary>Le morceau d'une ligne a partir de sa premiere difference avec l'autre (les flux XML sont longs).</summary>
    private static string Difference(string a, string b)
    {
        var i = 0;
        while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
        var debut = Math.Max(0, i - 60);
        var morceau = a[debut..Math.Min(a.Length, i + 140)];
        return (debut > 0 ? "…" : "") + morceau.Replace("\r", "\\r").Replace("\n", "\\n");
    }

    private static async Task<(int Code, string Sortie)> Lancer(string exe, IEnumerable<string> arguments)
    {
        var info = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var p = Process.Start(info)!;
        var sortie = p.StandardOutput.ReadToEndAsync();
        var erreur = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        return (p.ExitCode, await sortie + await erreur);
    }

    /// <summary>Le temoin tourne sur System.Data.SqlClient (.NET Framework) : une chaine de connexion a l'ancienne.</summary>
    private static string PourV2(string connexion)
    {
        var b = new SqlConnectionStringBuilder(connexion);
        return $"Data Source={b.DataSource};Initial Catalog={b.InitialCatalog};"
             + (b.IntegratedSecurity ? "Integrated Security=True;" : $"User ID={b.UserID};Password={b.Password};") + "Encrypt=True;TrustServerCertificate=True";
    }

    private static string Resume(string sortie)
    {
        var lignes = sortie.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(" / ", lignes.Where(l => l.StartsWith("extraits=", StringComparison.Ordinal) || l.StartsWith("ECHEC", StringComparison.Ordinal)).Take(3));
    }

    private static string Dernieres(string sortie)
        => string.Join(" / ", sortie.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(3));
}
