using System.Diagnostics;
using RigV3.Bancs;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Import;
using RigV3.Serveur;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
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
//      greffe, ligne, reference, octets, fichier, erreur). Etats de depot et transmission controles separement :
//      la V2 clot les annonces et les bordereaux des l'extraction, la V3 attend la confirmation du transport ;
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

    // Cas positif synthetique suivant Bodacc_PCL_ent_v230.xsd (annulation, DossierAnnulation_Type,
    // Facturation_Type, JugementAnnulation_Type, ReferenceParution_Type). Cas enveloppe teste en fin de banc.
    private const string Annulation = """
        <annulation><identifiantClient>3801PCL0001</identifiantClient>
        <dossier><numeroGreffe>3801</numeroGreffe><numeroDepartement>38</numeroDepartement>
        <tribunal><typeTribunal>Greffe du Tribunal de Commerce</typeTribunal><nomTribunal>de TEST</nomTribunal></tribunal>
        <personneMorale><denomination>BANC</denomination><inscriptionRCS><nonInscrit>N</nonInscrit></inscriptionRCS></personneMorale></dossier>
        <facturation><dateDepotAvis>2026-01-02</dateDepotAvis><montantTarif>0.00</montantTarif><devise>EUR</devise></facturation>
        <jugementAnnule><famille>Jugement de clôture</famille><nature>Jugement de clôture pour extinction du passif</nature></jugementAnnule>
        <parutionAvisPrecedent><nomPublication>BODACC A</nomPublication><numeroParution>20260001</numeroParution><dateParution>2026-01-01</dateParution><numeroAnnonce>1</numeroAnnonce></parutionAvisPrecedent></annulation>
        """;

    public static async Task JouerAsync(string racine, string sourcesV2, string dossierTemoin, Action<bool, string> exiger, bool migrationSeule = false)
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
        await VerifierMigrationAsync(Path.Combine(racine, "Base", "migrations"), exeTemoin, dossierSchemas, Exiger);
        if (migrationSeule) return;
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
            foreach (var t in Tables.Where(t => ModeleNeuf.DeV2(t) is null)) await CopierStructure(copieV3, "v2." + t, v3.Connexion, "v2." + t);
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
                if (ModeleNeuf.DeV2(t) is { } neuve && !EstEnVue(t)) await CopierNeuveAsync(copieV2, v3.Connexion, neuve, filtres[t]);
                else await CopierLignes(copieV2, "dbo." + t, v3.Connexion, "v2." + t, filtres[t]);
            }
            await CopierLignes(copieV2, "dbo.ACTION_RCS", v2.Connexion, "dbo.ACTION_RCS", $"ACTRC_ID_BDCRC IN ({liste})");
            await CopierLignes(copieV2, "dbo.DOSSIER_RCS", v2.Connexion, "dbo.DOSSIER_RCS", $"DSSRC_ID_DSRCS IN (SELECT ACTRC_ID_DSRCS FROM ACTION_RCS WHERE ACTRC_ID_BDCRC IN ({liste}))");
            await CopierLignes(copieV3, "rcs.Action", v3.Connexion, "rcs.Action", $"IdAnnonceBodacc IN ({liste})");
            await CopierLignes(copieV3, "rcs.Dossier", v3.Connexion, "rcs.Dossier", $"Id IN (SELECT IdDossier FROM rcs.Action WHERE IdAnnonceBodacc IN ({liste}))");
        }
        // Les anciens bordereaux doivent rester à 3. Avant de rejouer les exemples sur des bordereaux de test
        // distincts, passer les vrais états de la copie par la sélection de production.
        await using (var g = new SqlConnection(v3G1.Connexion))
        await using (var cn = new SqlConnection(commune.Connexion))
        {
            await g.OpenAsync();
            await cn.OpenAsync();
            // La copie peut porter un bordereau valide, pas encore transmis (judiciaire 26BB/0314 ; modifications, vu le 24/12/2026) : celui-la doit ressortir, lui seul.
            // Attendu lu dans la copie V2, famille par famille, avec la selection de la V2.
            foreach (var f in AnnoncesBodacc.Familles)
            {
                var types = string.Join(", ", f.TypesBordereau.Select(t => $"'{t}'"));
                var prets = (await Lignes(copieV2, $"SELECT COUNT(*) FROM BODACC JOIN BORDEREAU ON BRDRC_ID_BRDRC = BDCCR_ID_BRDRC WHERE BRDRC_ETAT_XML = '2' AND BRDRC_ID_TRANSMISSION_XML IS NULL AND BRDRC_TYPE_BODACC IN ({types}) AND BDCCR_ID_BDCRC IN ({ids}){(f.ParBordereau ? "" : " AND BDCCR_ETAT_XML = '1'")}")).Single()[0] is > 0;
                Exiger(await AnnoncesBodacc.AExtraireAsync(g, cn, f, G1, DateTime.Today, default) == prets,
                    $"{f.PrefixeFichier} : aucun bordereau envoyé de la copie ne ressort{(prets ? " (seul le bordereau validé et pas encore transmis est pris)" : "")}");
            }
        }
        foreach (var (b, schema) in new[] { (v2G1, "dbo"), (v2G2, "dbo"), (v3G1, "v2"), (v3G2, "v2") })
            await Sql(b.Connexion, $"""
                SET IDENTITY_INSERT {schema}.BORDEREAU ON;
                INSERT INTO {schema}.BORDEREAU (BRDRC_ID_BRDRC,BRDRC_ID_DMND,BRDRC_NUMERO_BORDEREAU,BRDRC_TYPE_BODACC,BRDRC_NOMBRE,BRDRC_ETAT_XML)
                SELECT 800000+r.BRDRC_ID_BRDRC,0,CONCAT('TEST',r.BRDRC_ID_BRDRC),r.BRDRC_TYPE_BODACC,COUNT(*),'2'
                FROM {schema}.BORDEREAU r JOIN {schema}.BODACC b ON b.BDCCR_ID_BRDRC=r.BRDRC_ID_BRDRC
                WHERE r.BRDRC_ETAT_XML='3' AND b.BDCCR_ETAT_XML='1'
                GROUP BY r.BRDRC_ID_BRDRC,r.BRDRC_TYPE_BODACC;
                SET IDENTITY_INSERT {schema}.BORDEREAU OFF;
                UPDATE {schema}.BODACC SET BDCCR_ID_BRDRC=800000+BDCCR_ID_BRDRC, BDCCR_NUM_BORDEREAU=CONCAT('TEST',BDCCR_ID_BRDRC)
                WHERE BDCCR_ETAT_XML='1' AND 800000+BDCCR_ID_BRDRC IN (SELECT BRDRC_ID_BRDRC FROM {schema}.BORDEREAU);
                """);

        // Les bordereaux B du second greffe sont historiques dans la copie. Rattacher un avis a
        // un bordereau neuf dans les deux mondes pour exercer sa vraie cloture apres confirmation.
        foreach (var (b, schema) in new[] { (v2G2, "dbo"), (v3G2, "v2") })
            await Sql(b.Connexion, $"""
                SET IDENTITY_INSERT {schema}.BORDEREAU ON;
                INSERT INTO {schema}.BORDEREAU (BRDRC_ID_BRDRC, BRDRC_ID_DMND, BRDRC_NUMERO_BORDEREAU, BRDRC_TYPE_BODACC, BRDRC_NOMBRE, BRDRC_ETAT_XML)
                VALUES (990004, 0, 'BBANC004', 'B', 1, '2');
                SET IDENTITY_INSERT {schema}.BORDEREAU OFF;
                UPDATE {schema}.BODACC SET BDCCR_ID_BRDRC = 990004
                WHERE BDCCR_ID_BDCRC = (SELECT MIN(BDCCR_ID_BDCRC) FROM {schema}.BODACC
                                        WHERE BDCCR_ETAT_XML = '1' AND BDCCR_TYPE_ANNONCE = 'C');
                IF @@ROWCOUNT <> 1 THROW 51000, 'Avis B absent du second greffe', 1;
                """);

        // Le bordereau de procedures collectives, au format de PROC_ENV_BOD (OPE_A_ENVOYER.cs:135, :381-420 : BRDRC_DONNEES_XML = le
        // document « <listeAvis> ... </listeAvis> » entier) : valide (« 2 »), pas encore transmis. Et un bordereau A_PCL deja transmis.
        const string DonneesPcl = "<listeAvis>\r\n  <annonce>\r\n    <identifiantClient>3801PCL0001</identifiantClient>\r\n  </annonce>\r\n</listeAvis>";
        // Cas positif synthetique suivant Bodacc_PCL_ent_v230.xsd (annulation, DossierAnnulation_Type,
        // Facturation_Type, JugementAnnulation_Type, ReferenceParution_Type). Cas enveloppe teste en fin de banc.
        const string Annulation = """
            <annulation><identifiantClient>3801PCL0001</identifiantClient>
            <dossier><numeroGreffe>3801</numeroGreffe><numeroDepartement>38</numeroDepartement>
            <tribunal><typeTribunal>Greffe du Tribunal de Commerce</typeTribunal><nomTribunal>de TEST</nomTribunal></tribunal>
            <personneMorale><denomination>BANC</denomination><inscriptionRCS><nonInscrit>N</nonInscrit></inscriptionRCS></personneMorale></dossier>
            <facturation><dateDepotAvis>2026-01-02</dateDepotAvis><montantTarif>0.00</montantTarif><devise>EUR</devise></facturation>
            <jugementAnnule><famille>Jugement de clôture</famille><nature>Jugement de clôture pour extinction du passif</nature></jugementAnnule>
            <parutionAvisPrecedent><nomPublication>BODACC A</nomPublication><numeroParution>20260001</numeroParution><dateParution>2026-01-01</dateParution><numeroAnnonce>1</numeroAnnonce></parutionAvisPrecedent></annulation>
            """;
        foreach (var (b, schema) in new[] { (v2G1, "dbo"), (v3G1, "v2") })
            await Sql(b.Connexion, $"""
                SET IDENTITY_INSERT {schema}.BORDEREAU ON;
                INSERT INTO {schema}.BORDEREAU (BRDRC_ID_BRDRC, BRDRC_ID_DMND, BRDRC_NUMERO_BORDEREAU, BRDRC_TYPE_BODACC, BRDRC_NOMBRE, BRDRC_DONNEES_XML, BRDRC_ETAT_XML, BRDRC_ID_TRANSMISSION_XML)
                VALUES (990001, 0, 'PCLBANC1', 'A_PCL', 1, @x, '2', NULL), (990002, 0, 'PCLBANC2', 'A_PCL', 1, @x, '2', 4242);
                SET IDENTITY_INSERT {schema}.BORDEREAU OFF;
                """, ("@x", Annulation));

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
            => await envoi.TraiterAsync(new ElementFile(Interlocked.Increment(ref element), EnvoiAnnoncesBodacc.NomTraitement, greffe, charge, 0), CancellationToken.None);
        async Task<string> EtatsGreffes()
        {
            var etats = new List<string>();
            foreach (var b in new[] { v3G1, v3G2 })
                foreach (var ligne in await Lignes(b.Connexion, """
                    SELECT 'A', BDCCR_ID_BDCRC, BDCCR_ETAT_XML, NULL, NULL FROM jeu.AnnonceV2
                    UNION ALL
                    SELECT 'B', BRDRC_ID_BRDRC, BRDRC_ETAT_XML, BRDRC_DATE_TRANSMISSION, BRDRC_ID_TRANSMISSION_XML FROM jeu.BordereauV2
                    ORDER BY 1, 2;
                    """))
                    etats.Add(string.Join("|", ligne.Select(v => v ?? "<null>")));
            return string.Join("\n", etats);
        }
        var initial = await EtatsGreffes();
        foreach (var b in new[] { v3G1, v3G2 })
            await Sql(b.Connexion, """
                SELECT BRDRC_ID_BRDRC AS Id, BRDRC_ETAT_XML AS Etat, BRDRC_DATE_TRANSMISSION AS TransmisLe,
                       BRDRC_ID_TRANSMISSION_XML AS IdFlux INTO dbo.AvantBanc FROM jeu.BordereauV2;
                """);
        horloge.Utc = Utc(21, 1);
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeExtraire);
        await Traiter(G2, EnvoiAnnoncesBodacc.ChargeExtraire);
        Exiger(await EtatsGreffes() == initial, "surete : extraction seule, aucun changement des annonces, bordereaux, dates ni transmissions");
        var demain = (aujourdhui.AddDays(1) - aujourdhui).Days;
        Exiger(await Dues(G1, 21, 4) == "" && await Dues(G1, 21, 5) == EnvoiAnnoncesBodacc.ChargeConstruire && await Dues(G1, 6, 0) == ""
               && string.Join(",", await envoi.ChargesDuesAsync(fiches[G1], Utc(21, 0).AddDays(demain), CancellationToken.None)).StartsWith(EnvoiAnnoncesBodacc.ChargeExtraire, StringComparison.Ordinal),
            "planification : apres l'extraction, « construire » est du a 21:05, pas a 21:04 ni a 06:00 ; plus d'« extraire » ce soir (les annonces en erreur restent « a envoyer ») ; jumeau : le lendemain a 21:00, elles sont reprises, comme la V2");
        horloge.Utc = Utc(21, 6);
        // Deux repertoires homonymes bloquent les vrais File.Move, apres validation SQL.
        // Une panne de la premiere famille ne doit pas priver les suivantes de leur fichier.
        var premier = Path.Combine(dossierSortie, $"ITRCI{aujourdhui:yyyyMMdd}{(DernierFichierV2 + 1) % 10000:D4}.XML.zip");
        var cible = Path.Combine(dossierSortie, $"ITDPC{aujourdhui:yyyyMMdd}{(DernierFichierV2 + 4) % 10000:D4}.XML.zip");
        Directory.CreateDirectory(premier);
        Directory.CreateDirectory(cible);
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire);
        Exiger((int)(await Scalaire(commune.Connexion, """
            SELECT COUNT(*) FROM edi.FichierSortant WHERE
                (CodeEdi IN ('BODACC_A','BODACC_C') AND Chemin IS NULL AND Etat = 1)
                OR (CodeEdi IN ('BODACC_B','BODACC_PCL') AND Chemin IS NOT NULL AND Etat = 2);
            """))! == 4 && Directory.GetFiles(dossierSortie).Length == 2 && await EtatsGreffes() == initial,
            "surete : panne de depot A et C isolee, B et PCL disponibles, aucune cloture");
        Directory.Delete(premier);
        var archives = await Lignes(commune.Connexion, "SELECT Id, Nom, Contenu, Chemin FROM edi.FichierSortant WHERE CodeEdi = 'BODACC_C';");
        Exiger(archives.Count == 1 && (string?)archives[0][1] == Path.GetFileName(cible) && archives[0][2] is byte[] && archives[0][3] is null
               && !File.Exists(cible) && await Dues(G1, 21, 6) == EnvoiAnnoncesBodacc.ChargeConstruire && await EtatsGreffes() == initial,
            "surete : renommage impossible apres validation SQL, archive durable sans chemin disponible, reprise planifiee, rien marque envoye");
        Directory.Delete(cible);
        await File.WriteAllTextAsync(cible, "autre fichier");
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire);
        Exiger(await File.ReadAllTextAsync(cible) == "autre fichier" && await EtatsGreffes() == initial,
            "surete : collision, le fichier different reste intact et aucun envoi");
        File.Delete(cible);
        // Panne symetrique : le renommage a reussi, la transaction qui constate le depot echoue.
        await Sql(commune.Connexion, """
            CREATE TRIGGER edi.PanneApresRenommage ON edi.FichierSortant AFTER UPDATE AS
            BEGIN IF UPDATE(Chemin) THROW 51000, 'Panne apres renommage', 1; END
            """);
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire);
        await Sql(commune.Connexion, "DROP TRIGGER edi.PanneApresRenommage;");
        Exiger(File.Exists(cible) && (int)(await Scalaire(commune.Connexion,
            "SELECT COUNT(*) FROM edi.FichierSortant WHERE CodeEdi = 'BODACC_C' AND Chemin IS NULL AND Etat = 1;"))! == 1
            && await EtatsGreffes() == initial, "surete : interruption apres renommage, aucun envoi ni faux depot en base");
        File.SetLastWriteTimeUtc(cible, DateTime.UnixEpoch);
        envoi = new EnvoiAnnoncesBodacc(catalogue, baseCommune, journal, new ReglagesSupervision(), configuration, NullLogger<EnvoiAnnoncesBodacc>.Instance, horloge);
        await Task.WhenAll(Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire), Traiter(G2, EnvoiAnnoncesBodacc.ChargeConstruire));
        Exiger(archives.Count == 1 && File.Exists(premier) && File.Exists(cible) && (await File.ReadAllBytesAsync(cible)).SequenceEqual((byte[])archives[0][2]!)
               && File.GetLastWriteTimeUtc(cible) == DateTime.UnixEpoch
               && Directory.GetFiles(dossierSortie).Length == 4 && await Dues(G1, 21, 6) == "",
            "surete : reprise concurrente apres redemarrage, un seul fichier C identique aux octets valides, aucune nouvelle extraction");
        Exiger(await EtatsGreffes() == initial, "surete : depot local seul, aucune annonce ni bordereau marque envoye");
        await using (var cn = await baseCommune.OuvrirAsync())
        await using (var g = await catalogue.OuvrirBaseV3Async(G1, CancellationToken.None))
        {
            var reprisePcl = await AnnoncesBodacc.ExtraireAsync(g, cn, G1, AnnoncesBodacc.Pcl,
                envoi.Schema(AnnoncesBodacc.Pcl), () => aujourdhui.AddDays(1), CancellationToken.None);
            Exiger(reprisePcl.AExtraire == 0 && reprisePcl.Extraits == 0 && reprisePcl.Erreurs.Count == 0,
                "surete : aucun retraitement du bordereau PCL en attente le lendemain");
        }
        var fin = DateTime.Now.AddSeconds(1);
        Exiger((int)(await Scalaire(commune.Connexion, "SELECT COUNT(*) FROM soc.ErreurTechnique WHERE Message LIKE '%ITDPC%';"))! >= 2,
            "surete : les deux pannes de depot sont visibles au journal");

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
        async Task<List<string>> Monde(string edi, string g1, string g2, bool v2, int? apresFichier = null)
        {
            var lignes = new List<string>();
            foreach (var l in await Lignes(edi, v2
                ? "SELECT 'fichier', FICSOR_ID_FICSOR, FICSOR_CODE_EDI, FICSOR_ETAT, FICSOR_NOM_FICHIER, FICSOR_FICHIER_TYPE, FICSOR_IDF_CFT, FICSOR_ERREUR, FICSOR_FICHIER FROM dbo.FICHIER_SORTANT ORDER BY 2;"
                : "SELECT 'fichier', Id, CodeEdi, Etat, Nom, Type, IdfCft, Erreur, Contenu FROM edi.FichierSortant ORDER BY 2;"))
            {
                if ((int)l[1]! <= apresFichier) continue;
                Exiger((int)l[3]! == (v2 ? 1 : 2), v2 ? "temoin V2 : construction seule" : "surete V3 : depot local, sans retour CFT");
                lignes.Add(string.Join(" | ", l.Where((_, i) => i != 3).Select(Cellule)));
            }
            foreach (var l in await Lignes(edi, v2
                ? "SELECT 'flux', FLUSOR_ID_FLUSOR, FLUSOR_CODE_EDI, RTRIM(FLUSOR_CODE_GREFFE), FLUSOR_ETAT, FLUSOR_RIG_ID, FLUSOR_REFERENCE, FLUSOR_FLUX_TYPE, FLUSOR_ID_FICSOR, FLUSOR_DATE_FICHIER, FLUSOR_DATE_CREATION, FLUSOR_ERREUR, FLUSOR_FLUX FROM dbo.FLUX_SORTANT ORDER BY 2;"
                : "SELECT 'flux', Id, CodeEdi, CodeGreffe, Etat, RigId, Reference, Type, IdFichier, FichierLe, CreeLe, Erreur, Flux FROM edi.FluxSortant ORDER BY 2;"))
                if (apresFichier is null || (int?)l[8] > apresFichier)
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
        static List<string> Edi(List<string> lignes) => lignes.Where(l => l.StartsWith("fichier |", StringComparison.Ordinal)
            || l.StartsWith("flux |", StringComparison.Ordinal)).ToList();
        var ecarts = Ecarts(Edi(mondeV2), Edi(mondeV3));
        var nFichiers = mondeV2.Count(l => l.StartsWith("fichier", StringComparison.Ordinal));
        var nFlux = mondeV2.Count(l => l.StartsWith("flux", StringComparison.Ordinal));
        Exiger(ecarts.Count == 0 && nFichiers > 0,
            $"V3 = V2 sur les memes annonces, 0 ecart : {nFichiers} fichiers (contenu du zip compris), {nFlux} flux, etats des greffes et depot controles separement (" +
            $"{(ecarts.Count == 0 ? "aucun ecart" : string.Join(" || ", ecarts.Take(3)))})");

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
            // Un flux judiciaire porte tout un bordereau : ses avis sont ceux que le bordereau annonce (BRDRC_NOMBRE), pas un par flux.
            var attendus = !f.ParBordereau ? flux : Convert.ToInt32(await Scalaire(v3G1.Connexion, "SELECT SUM(BRDRC_NOMBRE) FROM jeu.BordereauV2 WHERE BRDRC_ID_BRDRC IN (" +
                string.Join(",", (await Lignes(commune.Connexion, $"SELECT RigId FROM edi.FluxSortant WHERE IdFichier = {id}")).Select(x => x[0])) + ");"), CultureInfo.InvariantCulture);
            var attendu = f.PrefixeFichier + aujourdhui.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + id.ToString(CultureInfo.InvariantCulture)[^4..];
            var ok = nom == attendu + ".XML.zip" && entree.Nom == attendu + ".xml" && invalide == "" && xml.DocumentElement["numeroTransmission"]!.InnerText == id.ToString(CultureInfo.InvariantCulture)
                     && xml.DocumentElement.GetAttribute("noNamespaceSchemaLocation", "http://www.w3.org/2001/XMLSchema-instance") == f.Schema
                     && avis == attendus && avis > 0 && chemin is not null && File.Exists(chemin) && File.ReadAllBytes(chemin).SequenceEqual(contenu);
            controles.Add($"{nom} : {avis} avis, {flux} flux{(ok ? "" : " (ECHEC" + (invalide == "" ? "" : " : " + invalide) + ")")}");
            if (!ok) controles.Add("ECHEC");
        }
        Exiger(fichiersV3.Count > 0 && !controles.Contains("ECHEC") && Directory.GetFiles(dossierSortie).Length == fichiersV3.Count,
            $"chaque fichier, sans la V2 : IT<famille><aaaammjj><4 chiffres>.XML.zip, un XML valide par le schema DILA, numero = numero du fichier, un avis par flux (judiciaire : ceux du bordereau), depose tel quel ({string.Join(" ; ", controles)})");
        var familleFichiers = fichiersV3.Select(l => (string)l[1]!).ToHashSet();
        Exiger(familleFichiers.SetEquals([AnnoncesBodacc.A.CodeEdi, AnnoncesBodacc.B.CodeEdi, AnnoncesBodacc.Pcl.CodeEdi, AnnoncesBodacc.C.CodeEdi]),
            $"un fichier par famille : immatriculations, modifications et radiations, procedures collectives, depots des comptes ({string.Join(", ", familleFichiers)})");
        var pcl = mondeV3.FirstOrDefault(l => l.StartsWith("fichier", StringComparison.Ordinal) && l.Contains(AnnoncesBodacc.Pcl.CodeEdi, StringComparison.Ordinal)) ?? "";
        var bordereauxPcl = mondeV3.Where(l => l.StartsWith($"bordereau {G1} | 99000", StringComparison.Ordinal)).ToList();
        Exiger(pcl.Contains("<annulation>", StringComparison.Ordinal) && bordereauxPcl.Count == 2 && bordereauxPcl[0].Contains("| 2 |", StringComparison.Ordinal)
               && bordereauxPcl[1].Contains("| 2 |", StringComparison.Ordinal),
            "surete : PCL avec avis valide depose sans cloture, le bordereau deja transmis reste exclu");

        // --- 5. Un second soir sans annonce nouvelle : les deux mondes ne refont que les annonces en erreur, et restent egaux.
        var (codeBis, sortieBis) = await Lancer(exeTemoin, ArgumentsTemoin());
        horloge.Utc = Utc(21, 1).AddDays(demain);
        await Task.WhenAll(Traiter(G1, EnvoiAnnoncesBodacc.ChargeExtraire), Traiter(G1, EnvoiAnnoncesBodacc.ChargeExtraire));
        await Traiter(G2, EnvoiAnnoncesBodacc.ChargeExtraire);
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire);
        fin = DateTime.Now.AddSeconds(1);
        var ecartsBis = Ecarts(Edi(await Monde(v2Edi.Connexion, v2G1.Connexion, v2G2.Connexion, true)), Edi(await Monde(commune.Connexion, v3G1.Connexion, v3G2.Connexion, false)));
        Exiger(codeBis == 0 && sortieBis.Contains("fichiers=0", StringComparison.Ordinal) && ecartsBis.Count == 0
               && await EtatsGreffes() == initial
               && (int)(await Scalaire(commune.Connexion, "SELECT COUNT(*) FROM edi.FichierSortant;"))! == fichiersV3.Count,
            $"second passage : aucun fichier de plus des deux cotes ({Resume(sortieBis)}), les annonces en erreur sont reprises sur leur flux, les deux mondes restent egaux ({ecartsBis.Count} ecart(s){(ecartsBis.Count == 0 ? "" : " : " + ecartsBis[0])})");

        // --- 6. Le transport du banc fournit un retour deja observe. Aucune emission, aucun ecran
        // ne peut confirmer un simple numero de fichier. Repartir des ZIP relus dans la commune.
        var lecteur = new TransportBanc();
        var sansTransport = envoi;
        envoi = new EnvoiAnnoncesBodacc(catalogue, baseCommune, journal, new ReglagesSupervision(), configuration,
            NullLogger<EnvoiAnnoncesBodacc>.Instance, horloge, lecteur);
        var retours = fichiersV3.ToDictionary(l => (string)l[1]!, l => new ResultatEnvoiCft(
            (int)l[0]!, (string)l[1]!, (string)l[2]!, Convert.ToHexString(SHA256.HashData((byte[])l[3]!)),
            "CFT-BANC", "BANC-" + l[0], true, horloge.GetLocalNow().DateTime));
        const string confirmer = EnvoiAnnoncesBodacc.ChargeConfirmer;
        var retourB = retours[AnnoncesBodacc.B.CodeEdi];
        var retourPcl = retours[AnnoncesBodacc.Pcl.CodeEdi];
        async Task<int> Etat(int id) => (int)(await Scalaire(commune.Connexion, $"SELECT Etat FROM edi.FichierSortant WHERE Id = {id};"))!;
        async Task<int> Recus(BaseJetable b) => (int)(await Scalaire(b.Connexion, "SELECT COUNT(*) FROM edi.BodaccApplication;"))!;
        Exiger((await Dues(G1, 21, 6)).Contains(confirmer, StringComparison.Ordinal), "surete : lecture du retour planifiee avec transport");
        await Traiter(G1, confirmer);
        Exiger(lecteur.Lectures == 4 && await EtatsGreffes() == initial, "surete : sans retour, les quatre fichiers attendent");
        lecteur.Retours[retourB.IdFichier] = retourB;
        await Traiter(Inactif, confirmer);
        Exiger(lecteur.Lectures == 4 && await EtatsGreffes() == initial, "surete : aucune confirmation depuis un greffe inactif");
        await Sql(commune.Connexion, "UPDATE edi.FichierSortant SET Contenu = 0x00 WHERE Id = @id;", ("@id", retourB.IdFichier));
        await Traiter(G1, confirmer);
        Exiger(await Etat(retourB.IdFichier) == 2 && await EtatsGreffes() == initial,
            "surete : retour authentique refuse si le ZIP en base a change");
        await Sql(commune.Connexion, "UPDATE edi.FichierSortant SET Contenu = @zip WHERE Id = @id;",
            ("@id", retourB.IdFichier), ("@zip", fichiersV3.Single(l => (int)l[0]! == retourB.IdFichier)[3]));
        foreach (var mauvais in new[] {
            retourPcl, retourB with { CodeEdi = retourPcl.CodeEdi }, retourB with { Nom = retourPcl.Nom },
            retourB with { Sha256 = retourPcl.Sha256 }, retourB with { IdEnvoi = " " }, retourB with { InfosEnvoi = "" },
            retourB with { RecuLe = veille }, retourB with { RecuLe = retourB.RecuLe.AddDays(1) } })
        {
            lecteur.Retours[retourB.IdFichier] = mauvais;
            await Traiter(G1, confirmer);
            Exiger(await Etat(retourB.IdFichier) == 2 && await EtatsGreffes() == initial,
                "surete : retour absent, incomplet, hors date ou visant un autre fichier refuse");
        }
        lecteur.Retours[retourB.IdFichier] = retourB with { Resultat = false, IdEnvoi = "ECHEC-B" };
        await Traiter(G1, confirmer);
        await Traiter(G2, confirmer);
        Exiger(await Etat(retourB.IdFichier) == 8 && await EtatsGreffes() == initial && await Recus(v3G1) == 0 && await Recus(v3G2) == 0,
            "surete : echec CFT repete, aucun changement des annonces ni des bordereaux des deux greffes");

        // Une panne dans la base commune doit annuler le retour complet, avant tout changement des greffes.
        await Sql(commune.Connexion, """
            CREATE TRIGGER edi.PanneRetour ON edi.FichierSortant AFTER UPDATE AS
            BEGIN IF UPDATE(IdfCft) THROW 51000, 'Panne du retour', 1; END
            """);
        lecteur.Retours[retourB.IdFichier] = retourB;
        await Traiter(G1, confirmer);
        await Sql(commune.Connexion, "DROP TRIGGER edi.PanneRetour;");
        Exiger(await Etat(retourB.IdFichier) == 8 && await EtatsGreffes() == initial &&
            (int)(await Scalaire(commune.Connexion, "SELECT COUNT(*) FROM edi.BodaccTransmission WHERE ConfirmeLe IS NOT NULL;"))! == 0,
            "surete : panne en base commune, aucune confirmation partielle ni modification des greffes");

        // Le retour a ete enregistre et le premier greffe a valide. La mise a jour du second echoue.
        await Sql(v3G2.Connexion, """
            CREATE TRIGGER edi.PanneBanc ON edi.Annonce AFTER UPDATE AS
            BEGIN THROW 51000, 'Panne du second greffe', 1; END
            """);
        await Traiter(G1, confirmer);
        Exiger(await Etat(retourB.IdFichier) == 3 && await Recus(v3G1) == 1 && await Recus(v3G2) == 0
            && (int)(await Scalaire(commune.Connexion, "SELECT COUNT(*) FROM edi.BodaccTransmission WHERE Applique = 0 AND ConfirmeLe IS NOT NULL;"))! == 1,
            "surete : retour B durable, premier greffe valide, second annule, confirmation a reprendre");
        await Sql(v3G2.Connexion, "DROP TRIGGER edi.PanneBanc;");
        await Sql(v3G1.Connexion, """
            CREATE TRIGGER edi.RejeuInterdit ON edi.Annonce AFTER UPDATE AS
            BEGIN THROW 51000, 'Rejeu interdit', 1; END
            """);
        lecteur.Retours.Clear();
        var avecTransport = envoi;
        envoi = sansTransport;
        Exiger((await Dues(G2, 21, 6)).Contains(confirmer, StringComparison.Ordinal), "surete : reprise planifiee sans relire le retour CFT");
        await Task.WhenAll(Traiter(G1, confirmer), Traiter(G2, confirmer));
        Exiger(await Recus(v3G1) == 1 && await Recus(v3G2) == 1 && !(await Dues(G2, 21, 6)).Contains(confirmer, StringComparison.Ordinal)
            && (int)(await Scalaire(v3G1.Connexion, "SELECT COUNT(*) FROM jeu.BordereauV2 WHERE BRDRC_ID_BRDRC = 990001 AND BRDRC_ETAT_XML = '2';"))! == 1,
            "surete : reprise concurrente sans transport, uniquement le greffe manquant du fichier B, PCL inchange");
        await Sql(v3G1.Connexion, "DROP TRIGGER edi.RejeuInterdit;");
        envoi = avecTransport;
        var apresB = await EtatsGreffes();
        lecteur.Retours[retourPcl.IdFichier] = retourPcl with { IdEnvoi = retourB.IdEnvoi };
        await Traiter(G1, confirmer);
        Exiger(await Etat(retourPcl.IdFichier) == 2 && await EtatsGreffes() == apresB, "surete : identifiant CFT du fichier B refuse pour le PCL");
        foreach (var r in retours.Values) lecteur.Retours[r.IdFichier] = r;
        await Task.WhenAll(Traiter(G1, confirmer), Traiter(G1, confirmer));
        var apres = await EtatsGreffes();
        var lus = lecteur.Lectures;
        await Traiter(G1, confirmer);
        await Traiter(G2, confirmer);
        Exiger(lecteur.Lectures == lus && apres == await EtatsGreffes() && await Recus(v3G1) == 4 && await Recus(v3G2) == 1
            && (int)(await Scalaire(commune.Connexion, """
                SELECT COUNT(*) FROM edi.FichierSortant f JOIN edi.BodaccTransmission t ON t.IdFichier = f.Id
                WHERE f.Etat = 3 AND f.Erreur IS NULL AND f.IdfCft = 'CFT-BANC' AND t.Applique = 1
                  AND t.IdtCft = CONCAT('BANC-',f.Id) AND t.ConfirmeLe IS NOT NULL;
                """))! == 4,
            "surete : quatre retours CFT rattaches au bon fichier, cinq applications uniques, aucune relecture");
        var dateRetour = retourPcl.RecuLe.ToString("dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture);
        var fluxPcl = (int)(await Scalaire(commune.Connexion, $"SELECT Id FROM edi.FluxSortant WHERE IdFichier = {retourPcl.IdFichier} AND RigId = 990001;"))!;
        Exiger((int)(await Scalaire(v3G1.Connexion, $"""
            SELECT COUNT(*) FROM jeu.BordereauV2 WHERE
              (BRDRC_ID_BRDRC = 990001 AND BRDRC_ETAT_XML = '3' AND BRDRC_ID_TRANSMISSION_XML = {fluxPcl} AND BRDRC_DATE_TRANSMISSION = '{dateRetour}')
              OR (BRDRC_ID_BRDRC = 990002 AND BRDRC_ETAT_XML = '2' AND BRDRC_ID_TRANSMISSION_XML = 4242);
            """))! == 2, "surete : seul le bon bordereau PCL porte la date du retour et le numero du flux");
        foreach (var (v2, v3) in new[] { (v2G1, v3G1), (v2G2, v3G2) })
        {
            var annoncesV2 = await Lignes(v2.Connexion, "SELECT BDCCR_ID_BDCRC, BDCCR_ETAT_XML FROM dbo.BODACC ORDER BY 1;");
            var annoncesV3 = await Lignes(v3.Connexion, "SELECT BDCCR_ID_BDCRC, BDCCR_ETAT_XML FROM jeu.AnnonceV2 ORDER BY 1;");
            Exiger(annoncesV2.Count == annoncesV3.Count && annoncesV2.Zip(annoncesV3).All(pair => pair.First.SequenceEqual(pair.Second)),
                "surete : apres confirmation, memes annonces closes que la V2, y compris les refus d'extraction");
            // Verifier aussi les etats historiques, les bordereaux incomplets et le rattachement
            // a une annonce du bon greffe, independamment de la cloture prematuree du temoin.
            var greffe = v3 == v3G1 ? G1 : G2;
            var attendus = await Lignes(commune.Connexion, $"""
                SELECT IdFlux, IdBordereau FROM edi.BodaccSource WHERE CodeGreffe = '{greffe}' AND IdFichier IS NOT NULL;
                """);
            var bordereaux = await Lignes(v3.Connexion, """
                SELECT b.BRDRC_ID_BRDRC, a.Etat, a.TransmisLe, a.IdFlux,
                       b.BRDRC_ETAT_XML, b.BRDRC_DATE_TRANSMISSION, b.BRDRC_ID_TRANSMISSION_XML,
                       (SELECT COUNT(*) FROM jeu.AnnonceV2 WHERE BDCCR_ID_BRDRC = a.Id AND ISNULL(BDCCR_ETAT_XML,'') <> '2')
                FROM dbo.AvantBanc a JOIN jeu.BordereauV2 b ON a.Id = b.BRDRC_ID_BRDRC;
                """);
            var fermes = 0;
            var exacts = bordereaux.All(b =>
            {
                var flux = attendus.Where(l => Equals(l[1], b[0])).Select(l => (int)l[0]!).ToList();
                if (flux.Count == 0 || (string?)b[1] != "2" || b[3] is not null || (int)b[7]! > 0)
                    return b.Skip(1).Take(3).SequenceEqual(b.Skip(4).Take(3));
                fermes++;
                return (string?)b[4] == "3" && (string?)b[5] == dateRetour && flux.Contains(Convert.ToInt32(b[6], CultureInfo.InvariantCulture));
            });
            Exiger(exacts && fermes > 0, $"surete : {bordereaux.Count} bordereaux compares, {fermes} clos, date et flux du greffe, historique intact");
        }

        // Les témoins V2 datent leurs fichiers du jour. Restaurer ensuite la soirée du
        // lendemain pour les confirmations du transport déjà datées par ce scénario.
        var soireeTransport = horloge.Utc;
        // Nouveau dépôt par l'écrivain de l'écran, sans importer d'annonce, de XML ni de bordereau.
        envoi = sansTransport;
        var baseNeuve = v3G1.Connexion;
        foreach (var t in new[] { "AFFAIRE", "DEMANDE", "BODACC_RCS_XML", "BODACC_RCS_XML_DET", "DEPOT_RCS", "BODACC_CATEGORIE",
                                  "EVENEMENT_PROCEDURE", "PROCEDURE_COLLECTIVE", "INSCRIT_PM", "ETABLISSEMENT_PC", "PREVENTION", "DEBITEUR_AUTRE", "JURIDICTION_EXTERIEURE" })
            await CopierStructure(copieV3, "v2." + t, baseNeuve, "v2." + t);
        await CopierLignes(copieV2, "dbo.BODACC_CATEGORIE", baseNeuve, "jeu.CategorieAnnonceV2", "1 = 1");
        // Les referentiels du modele neuf (REF-001, que les migrations ont crees), dans l'ordre de leurs cles etrangeres.
        foreach (var t in new[] { "TypeGreffe", "Greffe", "FormeJuridique", "TypeVoie", "Departement", "Commune", "Pays" })
            await CopierLignes(copieV3, "ref." + t, baseNeuve, "ref." + t, "1 = 1");
        await Sql(baseNeuve, $"""
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut)
            VALUES ('RBOE', {aujourdhui.Year}, 'ALSC', 2, 'BB', '/', 4, 1), ('DMD', {aujourdhui.Year}, 'LAQC', 2, 'D', '', 5, 1);
            INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('BODACC_AUTO_URGENTS', 'x', 'O'), ('BODACC_AUTO_NON_URGENTS', 'x', 'QUOTIDIEN_J7'), ('BODACC_AUTO_DCA', 'x', 'QUOTIDIEN_J7'), ('BODACC_AUTO_CBC', 'x', 'QUOTIDIEN_J7');
            IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'ARRD') INSERT INTO num.Compteur (Type, Annee, Jour, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), 'LAQC', 2, 'A', 5, 1);
            INSERT INTO ref.Pays (Code) SELECT v.c FROM (VALUES ('FRA')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = v.c);
            INSERT INTO rcs.Adresse (CodePostal, Localite, Pays, EstInconnue) VALUES ('38000', 'GRENOBLE', 'FRA', 0);
            INSERT INTO rcs.Dossier (TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
            VALUES ('B1', '2026B99999', '123456789', '20210301', 'C', 0, SYSDATETIME(), '1', 0, 0, 0, 0, 0);
            DECLARE @dossier int = SCOPE_IDENTITY();
            INSERT INTO rcs.Depot (NumeroDepot, DateDepot, CategorieDepot, EstSaisieSimplifiee, EstEnvoyeInpi, EstGratuit, EstSansBodacc, EstConfidentiel, EstDispenseAnnexe, EstResultatConfidentiel)
            VALUES ('2026B99999', '20260319', 'B', 0, 1, 0, 0, 0, 0, 0);
            INSERT INTO rcs.Action (IdDepot, IdDossier, CodeProcessus, EtatAction)
            VALUES (SCOPE_IDENTITY(), @dossier, 'DCA', '2');
            """);
        var action = (int)(await Scalaire(baseNeuve, "SELECT MAX(Id) FROM rcs.Action;"))!;
        var adresse = (int)(await Scalaire(baseNeuve, "SELECT MAX(Id) FROM rcs.Adresse;"))!;
        var fichiersConfirmes = fichiersV3.Count;
        // fix-ok: l'envoi automatique réglé ci-dessus transmet aussi, comme RIG v2 (BodaccAutoService.ExecuterTransbod, « y compris ceux d'un BORENV manuel »), les bordereaux en
        // attente venus de la copie de dev ; le témoin V2, lui, ne joue que l'extraction. Ils sont donc dits transmis : la suite ne compare que les annonces neuves.
        // Le départ d'un bordereau en attente se prouve dans BodaccRedaction.cs.
        var anciens = (await Lignes(baseNeuve, $"SELECT r.Numero, r.TypeBordereau FROM edi.Bordereau AS r WHERE {BordereauxRegistre.DuRegistre} AND {BordereauxRegistre.NonTransmis} AND EXISTS (SELECT 1 FROM edi.Annonce AS b WHERE b.IdBordereau = r.Id);"))
            .Select(l => $"{l[1]} {l[0]}").ToList();
        await Sql(baseNeuve, $"UPDATE r SET Etat = '2' FROM edi.Bordereau AS r WHERE {BordereauxRegistre.DuRegistre} AND {BordereauxRegistre.NonTransmis};");
        Console.WriteLine($"    BODACC : {anciens.Count} ancien(s) bordereau(x) en attente dans la copie, tenus à part : {string.Join(", ", anciens)}");
        if (Environment.GetEnvironmentVariable("RIGV3_BODACC_REFERENCE") == "RIG_DEV")
        {
            var references = await CasReelsAsync(v2G1.Connexion, baseNeuve, aujourdhui, Exiger);
            horloge.Utc = Utc(21, 1);
            Exiger(await Dues(G1, 21, 1) == EnvoiAnnoncesBodacc.ChargeExtraire, "les annonces neuves déclenchent la préparation");
            await Traiter(G1, EnvoiAnnoncesBodacc.ChargeExtraire);
            foreach (var (id, (source, type, bord, attendu)) in references)
            {
                var prepares = await Lignes(baseNeuve, $"""
                    SELECT r.BRDRC_ID_BRDRC,r.BRDRC_NUMERO_BORDEREAU,r.BRDRC_TYPE_BODACC,r.BRDRC_NOMBRE,r.BRDRC_DONNEES_XML,
                           b.BDCCR_FLUX_XML,b.BDCCR_IDENTIFIANT_CLIENT,b.BDCCR_ETAT_BODACC,b.BDCCR_ETAT_XML,r.BRDRC_ETAT_XML,m.DMND_CODE_PROSS
                    FROM jeu.AnnonceV2 b JOIN jeu.BordereauV2 r ON r.BRDRC_ID_BRDRC=b.BDCCR_ID_BRDRC AND r.BRDRC_NUMERO_BORDEREAU=b.BDCCR_NUM_BORDEREAU
                    JOIN jeu.DemandeV2 m ON m.DMND_ID_DMND=r.BRDRC_ID_DMND WHERE b.BDCCR_ID_BDCRC={id}
                    """);
                var judiciaire = bord == "A_PCL";
                var famille = AnnoncesBodacc.Familles.Single(f => f.TypesBordereau.Contains(bord));
                Exiger(prepares.Count == 1, $"{famille.PrefixeFichier} : un bordereau par cas témoin");
                if (prepares.Count != 1) continue;
                var p = prepares.Single();
                var xml = XElement.Parse((string)p[judiciaire ? 4 : 5]!);   // le registre tient ses avis sur ses annonces, comme RIG v2
                var cree = judiciaire ? xml.Elements("annonce").Single() : xml;
                var temoin = XElement.Parse(attendu);
                var premierEcart = temoin.Descendants().Zip(cree.Descendants())
                    .FirstOrDefault(n => n.First.Name != n.Second.Name || (!n.First.HasElements && n.First.Value != n.Second.Value));
                Exiger(XNode.DeepEquals(temoin, cree) && (judiciaire ? xml.Name == "listeAvis" && XNode.DeepEquals(cree.Element("jugement"), XElement.Parse((string)p[5]!))
                    : XNode.DeepEquals(cree, XElement.Parse((string)p[5]!))),
                    $"{famille.PrefixeFichier} : XML et contenu du bordereau V2{(premierEcart.First is null ? "" : " écart " + premierEcart.First.Name)}");
                Exiger((string)p[2]! == bord && Convert.ToInt32(p[3]) == 1 && (string)p[7]! == "2" && (string)p[8]! == (judiciaire ? "2" : "1")
                    && (string)p[9]! == "2" && (string)p[10]! == (judiciaire ? "BORD_JUD" : "BORENV")
                    && Regex.IsMatch((string)p[1]!, @"^\d{2}BB/\d{4}$"), $"{famille.PrefixeFichier} : RBOE, demande, type, nombre et états après extraction");

                // Le témoin reçoit l'avis V2, les seules clés de la nouvelle saisie et le numéro de test.
                // Les fragments PCL de RIG_DEV lui évitent la double liste de PROC_ENV_BOD, contrôlée séparément.
                await Sql(v2G1.Connexion, """
                    SET IDENTITY_INSERT dbo.BORDEREAU ON;
                    INSERT INTO dbo.BORDEREAU (BRDRC_ID_BRDRC,BRDRC_ID_DMND,BRDRC_NUMERO_BORDEREAU,BRDRC_TYPE_BODACC,BRDRC_NOMBRE,BRDRC_DONNEES_XML,BRDRC_ETAT_XML)
                    VALUES (@b,0,@n,@bord,1,@xml,'2');
                    SET IDENTITY_INSERT dbo.BORDEREAU OFF;
                    SET IDENTITY_INSERT dbo.BODACC ON;
                    INSERT INTO dbo.BODACC (BDCCR_ID_BDCRC,BDCCR_ID_BRDRC,BDCCR_TYPE_BODACC,BDCCR_IDENTIFIANT_CLIENT,BDCCR_TYPE_ANNONCE,BDCCR_ETAT_XML,
                        BDCCR_FLUX_XML,BDCCR_BODACC_PREALABLE,BDCCR_ETAT_ELECT,BDCCR_AP_SUR_NI,BDCCR_CONTROLE_QUALITE_VERIFIE)
                    VALUES (@id,@b,@t,@client,'C',@etat,@avis,0,0,0,0);
                    SET IDENTITY_INSERT dbo.BODACC OFF;
                    UPDATE dbo.ACTION_RCS SET ACTRC_ID_BDCRC=@id WHERE ACTRC_ID_BDCRC=@source;
                    """, ("@id", id), ("@b", p[0]), ("@n", p[1]), ("@bord", bord), ("@t", type), ("@client", p[6]), ("@source", source),
                    ("@xml", attendu), ("@etat", judiciaire ? "2" : "1"), ("@avis", judiciaire ? temoin.Element("jugement")!.ToString() : attendu));
            }
            var avantDepot = await EtatsGreffes();
            var (codeReel, sortieReelle) = await Lancer(exeTemoin, ArgumentsTemoin());
            horloge.Utc = Utc(21, 6);
            await Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire);
            fin = DateTime.Now.AddSeconds(1);
            var seuil = DernierFichierV2 + fichiersConfirmes;
            var diffs = Ecarts(Edi(await Monde(v2Edi.Connexion, v2G1.Connexion, v2G2.Connexion, true, seuil)),
                               Edi(await Monde(commune.Connexion, baseNeuve, v3G2.Connexion, false, seuil)));
            var produits = await Lignes(commune.Connexion, $"SELECT CodeEdi,Chemin,Contenu,Id,Nom FROM edi.FichierSortant WHERE Id>{seuil};");
            Exiger(codeReel == 0 && sortieReelle.Contains("fichiers=4", StringComparison.Ordinal) && diffs.Count == 0 && produits.Count == 4,
                $"RCI RCM DPC PCL : 4 nouvelles enveloppes comparées au code V2, flux et états compris, {diffs.Count} écart(s){(diffs.Count == 0 ? "" : " : " + string.Join(" ; ", diffs.Take(6)) + $" ; {produits.Count} fichier(s), témoin : {Resume(sortieReelle)}")}");
            foreach (var f in AnnoncesBodacc.Familles)
            {
                var fichier = produits.SingleOrDefault(p => (string)p[0]! == f.CodeEdi);
                if (fichier?[1] is not string chemin) { Exiger(false, $"{f.PrefixeFichier} : dépôt absent"); continue; }
                var zip = File.ReadAllBytes(chemin);
                var document = new XmlDocument();
                document.Load(new MemoryStream(Entrees(zip).Single().Octets));
                document.Schemas.XmlResolver = XmlResolver.FileSystemResolver;
                document.Schemas.Add(null, envoi.Schema(f).Validateur);
                var erreurs = 0;
                document.Validate((_, _) => erreurs++);
                Exiger(zip.SequenceEqual((byte[])fichier[2]!) && erreurs == 0 && document.SelectNodes("/*/listeAvis/annonce")!.Count == 1,
                    $"{f.PrefixeFichier} : ZIP local, un avis neuf, XSD DILA, {erreurs} erreur(s), {document.SelectNodes("/*/listeAvis/annonce")!.Count} avis");
            }
            fichiersConfirmes += 4;
            await Traiter(G1, EnvoiAnnoncesBodacc.ChargeExtraire);
            await Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire);
            Exiger(await EtatsGreffes() == avantDepot && Directory.GetFiles(dossierSortie).Length == fichiersConfirmes &&
                (int)(await Scalaire(commune.Connexion, $"SELECT COUNT(*) FROM edi.FluxSortant WHERE IdFichier>{seuil};"))! == 4 &&
                (int)(await Scalaire(baseNeuve, "SELECT COUNT(*) FROM jeu.BordereauV2 WHERE BRDRC_ID_DMND>0 AND BRDRC_NUMERO_BORDEREAU LIKE '__BB/____' AND BRDRC_ID_BRDRC>990002"))! == 4,
                "second passage des quatre créations : 4 flux, bordereaux à 2, aucune transmission ni doublon");
            foreach (var p in produits)
            {
                var id = (int)p[3]!;
                lecteur.Retours[id] = new ResultatEnvoiCft(id, (string)p[0]!, (string)p[4]!,
                    Convert.ToHexString(SHA256.HashData((byte[])p[2]!)), "CFT-BANC", "BANC-" + id, true, horloge.GetLocalNow().DateTime);
            }
            envoi = avecTransport;
            await Traiter(G1, confirmer);
            foreach (var (id, (_, _, bord, _)) in references)
            {
                var etats = await Lignes(baseNeuve, $"""
                    SELECT b.BDCCR_ETAT_XML,r.BRDRC_ETAT_XML,r.BRDRC_ID_TRANSMISSION_XML FROM jeu.AnnonceV2 b
                    JOIN jeu.BordereauV2 r ON r.BRDRC_ID_BRDRC=b.BDCCR_ID_BRDRC WHERE b.BDCCR_ID_BDCRC={id}
                    """);
                var temoin = await Lignes(v2G1.Connexion, $"""
                    SELECT b.BDCCR_ETAT_XML,r.BRDRC_ETAT_XML,r.BRDRC_ID_TRANSMISSION_XML FROM dbo.BODACC b
                    JOIN dbo.BORDEREAU r ON r.BRDRC_ID_BRDRC=b.BDCCR_ID_BRDRC WHERE b.BDCCR_ID_BDCRC={id}
                    """);
                Exiger(etats.Count == 1 && temoin.Count == 1 && etats[0].SequenceEqual(temoin[0])
                    && etats[0] is ["2", "3", not null], $"{bord} : après confirmation simulée, mêmes états et numéro de flux que la V2");
            }
            envoi = sansTransport;
        }
        else Console.WriteLine("    BODACC : 0/4 comparaisons réelles, RIGV3_BODACC_REFERENCE=RIG_DEV requis pour les jouer.");
        Exiger(await Recus(v3G1) == fichiersConfirmes,
            $"un reçu par fichier confirmé pour le premier greffe ({fichiersConfirmes}), avant le dépôt DPC sans retour");
        int neuf;
        await using (var cn = new SqlConnection(baseNeuve))
        {
            await cn.OpenAsync();
            await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
            var geste = Saisie(cn, tx, aujourdhui);
            var depot = new BodaccV2.Annonce("C0331", 25, "EUR", "6", "1", "DCA", "B", "BANC & CIE", "AS", null, adresse, G1);
            neuf = await BodaccV2.EcrireAsync(geste, depot, action, new DateTime(2025, 12, 31), null, default);
            await tx.CommitAsync();
        }
        Exiger((int)(await Scalaire(baseNeuve, $"SELECT COUNT(*) FROM jeu.AnnonceV2 WHERE BDCCR_ID_BDCRC={neuf} AND BDCCR_ID_BRDRC IS NULL AND BDCCR_FLUX_XML IS NULL;"))! == 1,
            "saisie V3 : nouvelle annonce DPC sans XML et sans bordereau");
        horloge.Utc = Utc(21, 1);
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeExtraire);
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire);
        var crees = await Lignes(baseNeuve, $"""
            SELECT BDCCR_FLUX_XML, BRDRC_DONNEES_XML, BRDRC_TYPE_BODACC, BRDRC_NOMBRE, BDCCR_ETAT_XML, BRDRC_ETAT_XML
            FROM jeu.AnnonceV2 JOIN jeu.BordereauV2 ON BRDRC_ID_BRDRC=BDCCR_ID_BRDRC WHERE BDCCR_ID_BDCRC={neuf};
            """);
        Exiger(crees.Count == 1 && crees[0][0] is string avisNeuf && avisNeuf.Contains("BANC &amp; CIE", StringComparison.Ordinal)
            && crees[0][1] is null && (string?)crees[0][2] == "C" && Convert.ToInt32(crees[0][3]) == 1
            && (string?)crees[0][4] == "1" && (string?)crees[0][5] == "2" && Directory.GetFiles(dossierSortie).Length == fichiersConfirmes + 1,
            "DPC neuve : XML du depot, bordereau, etats et fichier local");
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeExtraire);
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire);
        Exiger((int)(await Scalaire(commune.Connexion, $"SELECT COUNT(*) FROM edi.FluxSortant WHERE CodeEdi='BODACC_C' AND RigId={neuf} AND IdFichier IS NOT NULL;"))! == 1
            && Directory.GetFiles(dossierSortie).Length == fichiersConfirmes + 1, "DPC neuve : second passage sans doublon");

        var avantRefus = fichiersConfirmes + 1; // La DPC du banc est déposée, sans confirmation.
        horloge.Utc = soireeTransport;
        envoi = avecTransport;
        // L'ancien exemple PROC_ENV_BOD est lu par la V2 comme zero avis. Sa vraie annonce
        // est invalide au regard du schema. Elle ne doit donc jamais etre transmise par la V3.
        foreach (var (b, schema) in new[] { (v2G1, "dbo"), (v3G1, "v2") })
            await Sql(b.Connexion, $"""
                SET IDENTITY_INSERT {schema}.BORDEREAU ON;
                INSERT INTO {schema}.BORDEREAU (BRDRC_ID_BRDRC, BRDRC_ID_DMND, BRDRC_NUMERO_BORDEREAU, BRDRC_TYPE_BODACC, BRDRC_NOMBRE, BRDRC_DONNEES_XML, BRDRC_ETAT_XML)
                VALUES (991003, 0, 'PCLBANC3', 'A_PCL', 1, @x, '2'),
                       (991004, 0, 'PCLVIDE', 'A_PCL', 0, '<listeAvis/>', '2');
                SET IDENTITY_INSERT {schema}.BORDEREAU OFF;
                """, ("@x", DonneesPcl));
        var (codePcl, _) = await Lancer(exeTemoin, ArgumentsTemoin());
        var vide = (byte[])(await Scalaire(v2Edi.Connexion, "SELECT TOP 1 FICSOR_FICHIER FROM dbo.FICHIER_SORTANT WHERE FICSOR_CODE_EDI = 'BODACC_PCL' ORDER BY FICSOR_ID_FICSOR DESC;"))!;
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeExtraire);
        await Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire);
        Exiger(codePcl == 0 && Encoding.UTF8.GetString(Entrees(vide).Single().Octets).Contains("<listeAvis />", StringComparison.Ordinal)
            && (int)(await Scalaire(v2G1.Connexion, "SELECT COUNT(*) FROM dbo.BORDEREAU WHERE BRDRC_ID_BRDRC IN (991003,991004) AND BRDRC_ETAT_XML='3';"))! == 2
            && (int)(await Scalaire(v3G1.Connexion, "SELECT COUNT(*) FROM jeu.BordereauV2 WHERE BRDRC_ID_BRDRC IN (991003,991004) AND BRDRC_ETAT_XML='2' AND BRDRC_ID_TRANSMISSION_XML IS NULL;"))! == 2
            && (int)(await Scalaire(commune.Connexion, "SELECT COUNT(*) FROM edi.FluxSortant WHERE RigId IN (991003,991004) AND Etat = 6 AND IdFichier IS NULL;"))! == 2
            && Directory.GetFiles(dossierSortie).Length == avantRefus, "surete : PCL liste imbriquée en V2 : zéro avis et clôture. V3 : liste vide et avis incomplet refusés, aucun ZIP");

        // PROC_ENV_BOD fournit une liste complete. Un seul flux doit porter les deux avis et
        // un remplacement, meme encore valide au regard du schema, ne vaut pas extraction.
        var deuxAvis = "<listeAvis>" + Annulation + Annulation.Replace("3801PCL0001", "3801PCL0002") + "</listeAvis>";
        await Sql(v3G1.Connexion, """
            INSERT INTO jeu.BordereauV2 (BRDRC_ID_BRDRC, BRDRC_ID_DMND, BRDRC_NUMERO_BORDEREAU, BRDRC_TYPE_BODACC, BRDRC_NOMBRE, BRDRC_DONNEES_XML, BRDRC_ETAT_XML)
            VALUES (991005, 0, 'PCLBANC5', 'A_PCL', 2, @x, '2');
            """, ("@x", deuxAvis));
        await Task.WhenAll(Traiter(G1, EnvoiAnnoncesBodacc.ChargeExtraire), Traiter(G1, EnvoiAnnoncesBodacc.ChargeExtraire));
        var extraitsPcl = await Lignes(commune.Connexion, "SELECT Id, Flux FROM edi.FluxSortant WHERE CodeEdi = 'BODACC_PCL' AND RigId = 991005 AND Etat = 1;");
        Exiger(extraitsPcl.Count == 1, "surete : deux extractions concurrentes du bordereau de deux avis, un seul flux PCL");
        if (extraitsPcl.Count == 1)
        {
            var extrait = (byte[])extraitsPcl[0][1]!;
            var substitut = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(extrait).Replace("3801PCL0002", "3801PCL0003"));
            const string changerFlux = "UPDATE edi.FluxSortant SET Flux = @xml WHERE Id = @id;";
            await Sql(commune.Connexion, changerFlux, ("@xml", substitut), ("@id", extraitsPcl[0][0]));
            await Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire);
            Exiger(!substitut.SequenceEqual(extrait) && Directory.GetFiles(dossierSortie).Length == avantRefus &&
                   (int)(await Scalaire(commune.Connexion, "SELECT COUNT(*) FROM edi.FluxSortant WHERE RigId = 991005 AND IdFichier IS NULL AND Etat = 1;"))! == 1,
                "surete : flux PCL substitue avant construction, aucun ZIP ni rattachement");
            await Sql(commune.Connexion, changerFlux, ("@xml", extrait), ("@id", extraitsPcl[0][0]));
            await Task.WhenAll(Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire), Traiter(G1, EnvoiAnnoncesBodacc.ChargeConstruire));
            var archive = (await Lignes(commune.Connexion, """
                SELECT a.Id, a.Nom, a.Contenu FROM edi.FichierSortant a JOIN edi.FluxSortant f ON f.IdFichier = a.Id
                WHERE f.CodeEdi = 'BODACC_PCL' AND f.RigId = 991005;
                """)).Single();
            var octets = (byte[])archive[2]!;
            var document = new XmlDocument();
            document.Load(new MemoryStream(Entrees(octets).Single().Octets));
            document.Schemas.XmlResolver = XmlResolver.FileSystemResolver;
            document.Schemas.Add(null, envoi.Schema(AnnoncesBodacc.Pcl).Validateur);
            document.Validate(null);
            Exiger(Directory.GetFiles(dossierSortie).Length == avantRefus + 1 && document.GetElementsByTagName("identifiantClient")
                .Cast<XmlElement>().Select(x => x.InnerText).SequenceEqual(["3801PCL0001", "3801PCL0002"]),
                "surete : reprise du flux d'origine, un seul ZIP PCL avec les deux bons avis valides");
            var nouveau = (int)archive[0]!;
            lecteur.Retours[nouveau] = retourPcl with { IdFichier = nouveau, Nom = (string)archive[1]!,
                Sha256 = Convert.ToHexString(SHA256.HashData(octets)), IdEnvoi = "BANC-" + nouveau };
            const string changerSource = "UPDATE jeu.BordereauV2 SET BRDRC_DONNEES_XML = @x WHERE BRDRC_ID_BRDRC = 991005;";
            await Sql(v3G1.Connexion, changerSource, ("@x", Annulation));
            await Traiter(G1, confirmer);
            Exiger(await Etat(nouveau) == 3 && await Recus(v3G1) == fichiersConfirmes &&
                (string?)await Scalaire(v3G1.Connexion, "SELECT BRDRC_ETAT_XML FROM jeu.BordereauV2 WHERE BRDRC_ID_BRDRC = 991005;") == "2",
                "surete : retour conserve mais bordereau modifie depuis l'extraction non clos");
            await Sql(v3G1.Connexion, changerSource, ("@x", deuxAvis));
            envoi = sansTransport;
            await Traiter(G1, confirmer);
            Exiger(await Recus(v3G1) == fichiersConfirmes + 1 && Equals(await Scalaire(v3G1.Connexion,
                "SELECT BRDRC_ID_TRANSMISSION_XML FROM jeu.BordereauV2 WHERE BRDRC_ID_BRDRC = 991005 AND BRDRC_ETAT_XML = '3';"), extraitsPcl[0][0]),
                "surete : seul le bordereau d'origine est clos a la reprise avec le flux des deux avis");
        }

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
    // Le même cas est joué par le banc complet et par --bodacc-migration, sans copie de données métier.
    public static Task MigrationAsync(string racine, string sourcesV2, Action<bool, string> exiger)
        => JouerAsync(racine, sourcesV2, Path.Combine(racine, "tests", "EchangesCheck", "OracleV2"), exiger, migrationSeule: true);

    private static async Task VerifierMigrationAsync(string migrations, string temoin, string schemas, Action<bool, string> exiger)
    {
        await using var commune = await BaseJetable.CreerAsync("BodaccAncien");
        await using var greffe = await BaseJetable.CreerAsync("BodaccGreffe");
        Console.WriteLine($"    Mise à jour BODACC : {commune.Nom}, {greffe.Nom}");
        var temporaire = Directory.CreateTempSubdirectory("BodaccMigration_");
        try
        {
            var avant = temporaire.CreateSubdirectory("avant").FullName;
            // L'ancienne V3 n'a ni les migrations BODACC, ni celles qui les suivent nommément (« -- apres:
            // EDI-001_bodacc-envois », SOC-008_noms-contraintes) : laissees seules, leur dependance serait inconnue.
            // Lire rend l'ordre de jeu : une dependance est toujours vue avant ce qui la suit.
            var plusTard = new HashSet<string>(StringComparer.Ordinal);
            bool Retiree(string apres) => plusTard.Contains(apres) || plusTard.Any(id => id.StartsWith(apres + "_", StringComparison.Ordinal));   // « EDI-900 » designe aussi EDI-900_regles-modele
            foreach (var m in Migrateur.Lire(migrations))
                if (m.Id.StartsWith("EDI-001_bodacc-", StringComparison.Ordinal) || m.Apres.Any(Retiree)) plusTard.Add(m.Id);
                else File.Copy(m.Chemin, Path.Combine(avant, Path.GetFileName(m.Chemin)));
            foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, avant);
            var c = commune.Connexion;
            var g = greffe.Connexion;
            // Présenter les noms V2 au vrai extracteur. Il écrit directement dans les tables de l'ancienne V3.
            await Sql(c, """
                CREATE VIEW dbo.FLUX_SORTANT AS SELECT Id FLUSOR_ID_FLUSOR, CodeEdi FLUSOR_CODE_EDI,
                  CodeGreffe FLUSOR_CODE_GREFFE, Etat FLUSOR_ETAT, Flux FLUSOR_FLUX, Type FLUSOR_FLUX_TYPE,
                  RigId FLUSOR_RIG_ID, Reference FLUSOR_REFERENCE, IdFichier FLUSOR_ID_FICSOR,
                  CreeLe FLUSOR_DATE_CREATION, FichierLe FLUSOR_DATE_FICHIER, Erreur FLUSOR_ERREUR FROM edi.FluxSortant;
                """);
            await Sql(g, """
                IF SCHEMA_ID('v2') IS NULL EXEC('CREATE SCHEMA v2');
                CREATE TABLE dbo.BORDEREAU (BRDRC_ID_BRDRC int PRIMARY KEY, BRDRC_NUMERO_BORDEREAU varchar(16),
                  BRDRC_TYPE_BODACC varchar(5), BRDRC_NOMBRE int, BRDRC_DONNEES_XML nvarchar(max),
                  BRDRC_ETAT_XML varchar(2), BRDRC_DATE_TRANSMISSION varchar(24), BRDRC_ID_TRANSMISSION_XML int);
                CREATE TABLE dbo.BODACC (BDCCR_ID_BDCRC int PRIMARY KEY, BDCCR_ID_BRDRC int, BDCCR_ETAT_XML varchar(2),
                  BDCCR_TYPE_BODACC varchar(5), BDCCR_ID_EVNPR int, BDCCR_ETAT_BODACC varchar(2), BDCCR_TYPE_ANNONCE char(1),
                  BDCCR_NUM_BORDEREAU varchar(16), BDCCR_DATE_ENVOI datetime, BDCCR_FLUX_XML nvarchar(max));
                """);
            Task Ajouter(int id, string table = "jeu.BordereauV2") => Sql(g, $"""
                INSERT {table} (BRDRC_ID_BRDRC, BRDRC_NUMERO_BORDEREAU, BRDRC_TYPE_BODACC, BRDRC_NOMBRE, BRDRC_DONNEES_XML, BRDRC_ETAT_XML, BRDRC_DATE_TRANSMISSION, BRDRC_ID_TRANSMISSION_XML)
                VALUES (@id, CONCAT('PCL',@id), 'A_PCL', 1, @xml, '2', NULL, NULL);
                """, ("@id", id), ("@xml", Annulation.Replace("3801PCL0001", $"3801PCL{id:0000}")));
            await Ajouter(1, "dbo.BORDEREAU");
            var f = AnnoncesBodacc.Pcl;
            var (code, sortie) = await Lancer(temoin, [
                "--edi", PourV2(c), "--greffe", $"{G1}={PourV2(g)}", "--actifs", G1, "--tmp", temporaire.FullName,
                "--param", $"{f.CodeEdi}:SchemaValidateur={Path.Combine(schemas, f.Schema)}",
                "--param", $"{f.CodeEdi}:SchemaLocation={f.Schema}", "--extraction-seule", "true"]);
            var ancien = await Lignes(c, """
                SELECT Id, Flux, Reference, CreeLe FROM edi.FluxSortant WHERE CodeEdi='BODACC_PCL' AND CodeGreffe='3801'
                  AND RigId=1 AND Etat=1 AND IdFichier IS NULL AND OBJECT_ID('edi.BodaccSource') IS NULL;
                """);
            bool extrait = code == 0 && ancien.Count == 1 && ancien[0][1] is byte[] { Length: > 0 }
                && Equals(await Scalaire(g, "SELECT BRDRC_ID_TRANSMISSION_XML FROM dbo.BORDEREAU WHERE BRDRC_ETAT_XML='3'"), ancien[0][0]);
            exiger(extrait, $"avant migration, extraction V2 réelle sans fichier ni table de sources (code {code}, {(extrait ? Resume(sortie) : Dernieres(sortie))})");
            if (!extrait) return;

            var rapport = await Migrateur.AppliquerAsync(c, migrations);
            await Migrateur.AppliquerAsync(g, migrations);
            // Ce que fait ensuite l'import : le bordereau de RIG v2 passe dans sa table neuve.
            await LiensDuJeu.DemandesDUnExtraitAsync(g);
            await Sql(g, "INSERT jeu.BordereauV2 (BRDRC_ID_BRDRC, BRDRC_NUMERO_BORDEREAU, BRDRC_TYPE_BODACC, BRDRC_NOMBRE, BRDRC_DONNEES_XML, BRDRC_ETAT_XML, BRDRC_DATE_TRANSMISSION, BRDRC_ID_TRANSMISSION_XML) SELECT * FROM dbo.BORDEREAU;");
            exiger(rapport.Jouees.Contains("EDI-001_bodacc-transmission") && (await Migrateur.AppliquerAsync(c, migrations)).Jouees.Count == 0,
                $"mise à jour par le migrateur et second passage sans réécriture ({string.Join(", ", rapport.Jouees)})");
            var serveur = new SqlConnectionStringBuilder(c);
            await Sql(c, """
                INSERT soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
                VALUES ('3801', 'Banc', @s, 'RIG_BANC', @g, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
                """, ("@s", serveur.DataSource), ("@g", greffe.Nom));
            serveur.Remove("Data Source");
            serveur.Remove("Initial Catalog");
            var depot = temporaire.CreateSubdirectory("depot").FullName;
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
                [CatalogueGreffes.CleAuthentification] = serveur.ConnectionString, [EnvoiAnnoncesBodacc.CleGreffes] = G1,
                [EnvoiAvisRcsBanqueDeFrance.CleDossierSortie] = depot, [EnvoiAnnoncesBodacc.CleSchemas] = schemas }).Build();
            var db = new BaseRig(c);
            var catalogue = new CatalogueGreffes(db, config);
            var lecteur = new TransportBanc();
            var heure = new Horloge { Utc = DateTime.UtcNow.Date.AddHours(21) };
            var envoi = new EnvoiAnnoncesBodacc(catalogue, db, new JournalErreurs(db, NullLogger<JournalErreurs>.Instance),
                new ReglagesSupervision(), config, NullLogger<EnvoiAnnoncesBodacc>.Instance, heure, lecteur);
            Task Traiter(string charge) => envoi.TraiterAsync(new ElementFile(1, envoi.Nom, G1, charge, 0), CancellationToken.None);
            const string extraire = EnvoiAnnoncesBodacc.ChargeExtraire, construire = EnvoiAnnoncesBodacc.ChargeConstruire,
                         confirmer = EnvoiAnnoncesBodacc.ChargeConfirmer;
            await Ajouter(2);
            var jour = heure.GetLocalNow().Date;
            await Sql(g, """
                INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_ID_DSRCS, PRCLL_NUM_PC) VALUES (1, NULL, 'PCL-BANC');
                INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_PRCLL, EVNPR_ID_PREVE, EVNPR_CODE_EVE_PRO, EVNPR_DATE) VALUES (1, 1, NULL, 'CLO', @prevue);
                INSERT soc.Reglage (Code, Libelle, Valeur) VALUES ('BODACC_JUD_DATE', 'Banc', CONVERT(varchar(10), @prevue, 103));
                """, ("@prevue", jour.AddDays(-3)));
            await Sql(g, """
                INSERT jeu.AnnonceV2 (BDCCR_ID_BDCRC, BDCCR_ID_BRDRC, BDCCR_ETAT_XML, BDCCR_ID_EVNPR, BDCCR_ETAT_BODACC,
                    BDCCR_TYPE_ANNONCE, BDCCR_NUM_BORDEREAU, BDCCR_DATE_ENVOI, BDCCR_NUMERO_ANNONCE, BDCCR_TEXTE_BODACC)
                VALUES (20, 2, '2', 1, '2', 'S', 'PCL2', @prevue, 20, 'Annulation de jugement - essai BODACC');
                """, ("@prevue", jour.AddDays(-3)));
            async Task VerifierLecture(string etape, bool transmis = false)
            {
                await using var cn = new SqlConnection(g);
                await cn.OpenAsync();
                var lignes = await LectureBodacc.LireAsync(cn, jour, CancellationToken.None);
                var a = lignes.Lignes.Single();
                DateTime? effective = transmis ? jour : null;
                exiger(lignes.Total == 1 && a.NumBord == "PCL2" && a.PrevueEnvoi == jour.AddDays(-3)
                    && a.Envoyee == transmis && a.Envoi == effective && a.Transmission == effective,
                    $"lecture PCL {etape}, prévue={a.PrevueEnvoi:dd/MM/yyyy}, envoi={a.Envoi:dd/MM/yyyy}, transmission={a.Transmission:dd/MM/yyyy}");
            }
            await VerifierLecture("après préparation");
            await Task.WhenAll(Traiter(extraire), Traiter(extraire));
            exiger(Equals(await Scalaire(c, "SELECT COUNT(*) FROM edi.BodaccSource WHERE RigId=2 AND IdFichier IS NULL"), 1),
                "deux extractions concurrentes, une seule nouvelle source PCL du même greffe");
            await Traiter(construire);
            var fichiers = await Lignes(c, """
                SELECT a.Id, a.Nom, a.Contenu FROM edi.FichierSortant a JOIN edi.BodaccTransmission t ON a.Id=t.IdFichier
                WHERE a.Etat=2 AND t.NombreFlux=1 AND t.DeposeLe IS NOT NULL AND t.ConfirmeLe IS NULL AND t.Applique=0;
                """);
            var diagnostic = await Scalaire(c, "SELECT TOP 1 Message FROM soc.ErreurTechnique WHERE Message LIKE '%BODACC_PCL%'");
            exiger(fichiers.Count == 1 && Directory.GetFiles(depot).Length == 1,
                $"nouveau ZIP PCL déposé une fois sans confirmation (fichiers={fichiers.Count}, journal={diagnostic})");
            if (fichiers.Count != 1) return;
            var (id, nom, octets) = ((int)fichiers[0][0]!, (string)fichiers[0][1]!, (byte[])fichiers[0][2]!);
            var xml = new XmlDocument();
            xml.Load(new MemoryStream(Entrees(octets).Single().Octets));
            xml.Schemas.XmlResolver = XmlResolver.FileSystemResolver;
            xml.Schemas.Add(null, envoi.Schema(f).Validateur);
            xml.Validate(null);
            exiger(xml.GetElementsByTagName("identifiantClient").Cast<XmlElement>().Select(x => x.InnerText).SequenceEqual(["3801PCL0002"])
                && File.ReadAllBytes(Path.Combine(depot, nom)).SequenceEqual(octets),
                $"seul le nouvel avis dans le ZIP DILA relu, SHA-256 {Convert.ToHexString(SHA256.HashData(octets))}");
            await Traiter(confirmer);
            await VerifierLecture("après dépôt sans retour");
            exiger(Equals(await Scalaire(g, "SELECT BRDRC_ETAT_XML FROM jeu.BordereauV2 WHERE BRDRC_ID_BRDRC=2"), "2")
                && Equals(await Scalaire(g, "SELECT COUNT(*) FROM edi.BodaccApplication"), 0), "sans retour le nouveau bordereau reste ouvert");
            var retour = new ResultatEnvoiCft(id, f.CodeEdi, nom, Convert.ToHexString(SHA256.HashData(octets)),
                "CFT-BANC", "BANC-2", true, heure.GetLocalNow().DateTime);
            lecteur.Retours[id] = retour with { Sha256 = new string('0', 64) };
            await Traiter(confirmer);
            exiger(Equals(await Scalaire(c, "SELECT COUNT(*) FROM edi.BodaccTransmission WHERE ConfirmeLe IS NOT NULL"), 0),
                "retour pour un autre contenu refusé");
            await VerifierLecture("après retour invalide");
            lecteur.Retours[id] = retour with { Resultat = false, IdEnvoi = "BANC-2-NON" };
            await Traiter(confirmer);
            await VerifierLecture("après retour négatif");
            await Traiter(extraire);
            await Traiter(construire);
            exiger(Equals(await Scalaire(c, "SELECT COUNT(*) FROM edi.FichierSortant WHERE Etat=8"), 1)
                && Directory.GetFiles(depot).Length == 1 && Equals(await Scalaire(g, "SELECT COUNT(*) FROM edi.BodaccApplication"), 0),
                "retour négatif enregistré sans réémission ni application");
            lecteur.Retours[id] = retour;
            await Sql(g, """
                CREATE TRIGGER edi.PanneApplication ON edi.BodaccEnvoi AFTER INSERT AS
                BEGIN THROW 51000, 'Application interrompue dans le greffe', 1; END
                """);
            await Traiter(confirmer);
            await Sql(g, "DROP TRIGGER edi.PanneApplication;");
            exiger(Equals(await Scalaire(c, "SELECT COUNT(*) FROM edi.BodaccTransmission WHERE ConfirmeLe IS NOT NULL AND Applique=0"), 1)
                && Equals(await Scalaire(g, "SELECT COUNT(*) FROM edi.BodaccApplication"), 0),
                "confirmation positive conservée sans reçu local si l'application échoue");
            await VerifierLecture("après retour positif non appliqué");
            lecteur.Retours.Remove(id);
            await Task.WhenAll(Traiter(confirmer), Traiter(confirmer));
            await VerifierLecture("après application du retour positif", transmis: true);
            await Traiter(extraire);
            await Traiter(construire);
            exiger(Equals(await Scalaire(g, "SELECT COUNT(*) FROM edi.BodaccApplication"), 1)
                && Equals(await Scalaire(g, "SELECT BRDRC_ETAT_XML FROM jeu.BordereauV2 WHERE BRDRC_ID_BRDRC=2"), "3")
                && Equals(await Scalaire(c, "SELECT COUNT(*) FROM edi.FichierSortant"), 1)
                && Directory.GetFiles(depot).Length == 1, "retour exact concurrent, un seul reçu et aucun redépôt");
            var conserve = (await Lignes(c, """
                SELECT Id, Flux, Reference, CreeLe FROM edi.FluxSortant WHERE RigId=1 AND Etat=1 AND IdFichier IS NULL
                  AND NOT EXISTS (SELECT 1 FROM edi.BodaccSource WHERE RigId=1);
                """)).Single();
            exiger(((byte[])conserve[1]!).SequenceEqual((byte[])ancien[0][1]!) && new[] { 0, 2, 3 }.All(i => Equals(conserve[i], ancien[0][i]))
                && Equals(await Scalaire(g, "SELECT BRDRC_ID_TRANSMISSION_XML FROM jeu.BordereauV2 WHERE BRDRC_ID_BRDRC=1 AND BRDRC_ETAT_XML='3'"), ancien[0][0]),
                "ancien XML, identifiant, référence, date et bordereau conservés sans source ni confirmation inventée");
            exiger(Equals(await Scalaire(c, "SELECT COUNT(*) FROM edi.BodaccEnAttenteDeReprise WHERE RigId=1 AND JustificatifNonEnvoi IS NULL"), 1)
                && Equals(await Scalaire(c, "SELECT COUNT(*) FROM soc.ErreurTechnique WHERE Message LIKE '%BODACC_PCL%3801%edi.BodaccEnAttenteDeReprise%'"), 3),
                "ancien cas visible à chacune des trois constructions (initiale, après refus et après confirmation)");
            var fiche = (await catalogue.ListerAsync()).Single();
            exiger(!(await envoi.ChargesDuesAsync(fiche, heure.Utc, CancellationToken.None)).Contains(construire),
                "un ancien flux seul ne relance pas une construction vide");

            // Simulation du rapprochement manuel sur le greffe jetable. Ni la seule restitution
            // du bordereau à l'état éligible ni un justificatif pour d'autres avis ne suffisent.
            await Sql(g, """
                UPDATE jeu.BordereauV2 SET BRDRC_ETAT_XML='2', BRDRC_ID_TRANSMISSION_XML=NULL, BRDRC_DATE_TRANSMISSION=NULL
                WHERE BRDRC_ID_BRDRC=1;
                """);
            await Traiter(extraire);
            exiger(Equals(await Scalaire(c, "SELECT COUNT(*) FROM edi.BodaccSource WHERE RigId=1"), 0),
                "ancien bordereau redevenu éligible sans preuve de non-envoi, aucune réextraction");
            await Sql(c, """
                UPDATE edi.BodaccAnterieur SET JustificatifNonEnvoi=N'Rapprochement synthétique 1'
                WHERE CodeEdi='BODACC_PCL' AND CodeGreffe='3801' AND RigId=1 AND IdFlux=@flux;
                """, ("@flux", ancien[0][0]));
            const string changer = "UPDATE jeu.BordereauV2 SET BRDRC_DONNEES_XML=@x WHERE BRDRC_ID_BRDRC=1;";
            await Sql(g, changer, ("@x", Annulation.Replace("3801PCL0001", "3801PCL9999")));
            await Traiter(extraire);
            exiger(Equals(await Scalaire(c, "SELECT COUNT(*) FROM edi.BodaccEnAttenteDeReprise WHERE RigId=1"), 1)
                && Equals(await Scalaire(c, "SELECT COUNT(*) FROM soc.ErreurTechnique WHERE Message LIKE '%Reprise BODACC refus%'"), 1)
                && Equals(await Scalaire(c, "SELECT COUNT(*) FROM edi.BodaccSource WHERE RigId=1"), 0),
                "avis remplacé malgré le justificatif, refus tracé et autorisation non consommée");
            await Sql(g, changer, ("@x", Annulation));
            await Task.WhenAll(Traiter(extraire), Traiter(extraire));
            await Task.WhenAll(Traiter(construire), Traiter(construire));
            var reprise = await Lignes(c, """
                SELECT h.IdFlux, h.Flux, t.NombreFlux FROM edi.BodaccAnterieur h
                JOIN edi.BodaccSource s ON s.IdFlux=h.IdFlux AND s.RigId=h.RigId
                JOIN edi.BodaccTransmission t ON t.IdFichier=s.IdFichier
                WHERE h.RigId=1 AND h.ReprisLe IS NOT NULL AND t.DeposeLe IS NOT NULL AND t.ConfirmeLe IS NULL;
                """);
            exiger(reprise.Count == 1 && Equals(reprise[0][0], ancien[0][0]) && ((byte[])reprise[0][1]!).SequenceEqual((byte[])ancien[0][1]!)
                && Equals(reprise[0][2], 1) && Directory.GetFiles(depot).Length == 2
                && Equals(await Scalaire(g, "SELECT BRDRC_ETAT_XML FROM jeu.BordereauV2 WHERE BRDRC_ID_BRDRC=1"), "2"),
                "après rapprochement, vraie réextraction du même avis, ancien XML conservé, un seul dépôt sans confirmation");

            // Une source moderne disparue ne devient pas une extraction historique, même datée d'avant la migration.
            await Ajouter(3);
            await Ajouter(4);
            await Traiter(extraire);
            await Sql(c, """
                UPDATE edi.FluxSortant SET CreeLe='20000101' WHERE RigId=3;
                SELECT * INTO dbo.SourceSauvee FROM edi.BodaccSource WHERE RigId=3;
                DELETE edi.BodaccSource WHERE RigId=3;
                """);
            async Task Refus(string cause)
            {
                var nb = await Scalaire(c, "SELECT COUNT(*) FROM soc.ErreurTechnique WHERE Message LIKE '%Flux BODACC manquant ou modifi%'");
                await Traiter(construire);
                exiger(Equals(await Scalaire(c, "SELECT COUNT(*) FROM soc.ErreurTechnique WHERE Message LIKE '%Flux BODACC manquant ou modifi%'"), (int)nb! + 1)
                    && Equals(await Scalaire(c, "SELECT COUNT(*) FROM edi.FluxSortant WHERE RigId IN (3,4) AND Etat=1 AND IdFichier IS NULL"), 2)
                    && Equals(await Scalaire(c, "SELECT COUNT(*) FROM edi.FichierSortant"), 2) && Directory.GetFiles(depot).Length == 2,
                    $"{cause} : composition refusée et journalisée, aucun fichier partiel");
            }
            await Refus("source moderne absente");
            await Sql(c, """
                INSERT edi.BodaccSource SELECT * FROM dbo.SourceSauvee;
                UPDATE edi.BodaccSource SET EmpreinteFlux=0x00 WHERE RigId=3;
                """);
            await Refus("empreinte moderne corrompue");
            await Sql(c, "UPDATE edi.BodaccSource SET EmpreinteFlux=(SELECT EmpreinteFlux FROM dbo.SourceSauvee) WHERE RigId=3;");
            var obstacle = Path.Combine(temporaire.FullName, "obstacle");
            File.WriteAllText(obstacle, "banc");
            await using (var cn = await db.OuvrirAsync())
            {
                bool panne = false;
                try { await AnnoncesBodacc.ConstruireAsync(cn, f, envoi.Schema(f), [G1], obstacle, () => heure.GetLocalNow().DateTime, CancellationToken.None); }
                catch (IOException) { panne = true; }
                exiger(panne && Equals(await Scalaire(c, "SELECT COUNT(*) FROM edi.BodaccTransmission WHERE NombreFlux=2 AND DeposeLe IS NULL"), 1),
                    "deux sources restaurées, panne après construction, un seul ZIP conservé en attente");
            }
            var archive = (await Lignes(c, """
                SELECT a.Id, a.Nom, a.Contenu FROM edi.BodaccTransmission t JOIN edi.FichierSortant a ON a.Id=t.IdFichier
                WHERE t.NombreFlux=2 AND t.DeposeLe IS NULL;
                """)).Single();
            var numero = (int)archive[0]!;
            var chemin = Path.Combine(depot, (string)archive[1]!);
            var zip = (byte[])archive[2]!;
            // fix-ok: la reprise d'un ZIP conservé après panne le déposait sans revérifier sa composition (source absente ou flux
            // altéré : traces=0, marqué=True, fichier=True, D:/Temp/conv-3008/preuves/echanges-rouge.log:60-65) ; le dépôt
            // revérifie désormais sources, flux, greffe et empreintes comme la confirmation (BodaccAnnonces.cs).
            async Task RefusDepot(string cause, bool dejaPresent = false)
            {
                var journal = $"SELECT COUNT(*) FROM soc.ErreurTechnique WHERE Message LIKE '%dépôt à reprendre%{numero}%'";
                var avant = (int)(await Scalaire(c, journal))!;
                await Traiter(construire);
                await Traiter(confirmer);
                var trace = (int)(await Scalaire(c, journal))! - avant;
                var intact = Equals(await Scalaire(c, $"""
                    SELECT COUNT(*) FROM edi.BodaccTransmission t JOIN edi.FichierSortant a ON a.Id=t.IdFichier
                    WHERE a.Id={numero} AND a.Etat=1 AND a.Chemin IS NULL AND t.DeposeLe IS NULL
                      AND t.ConfirmeLe IS NULL AND t.Applique=0 AND t.IdtCft IS NULL;
                    """), 1);
                exiger(trace == 1 && intact && File.Exists(chemin) == dejaPresent && Directory.GetFiles(depot).Length == (dejaPresent ? 3 : 2)
                    && (!dejaPresent || File.ReadAllBytes(chemin).SequenceEqual(zip))
                    && Equals(await Scalaire(g, "SELECT COUNT(*) FROM jeu.BordereauV2 WHERE BRDRC_ID_BRDRC IN (3,4) AND BRDRC_ETAT_XML='2' AND BRDRC_ID_TRANSMISSION_XML IS NULL"), 2)
                    && Equals(await Scalaire(g, "SELECT COUNT(*) FROM edi.BodaccApplication"), 1),
                    $"{cause} après panne : refus tracé, ni dépôt ni confirmation (traces={trace}, marqué={!intact}, fichier={File.Exists(chemin)})");
            }
            await Sql(c, """
                SELECT Id, Flux INTO dbo.FluxApresPanne FROM edi.FluxSortant WHERE RigId=4;
                UPDATE edi.FluxSortant SET Flux=0x01 WHERE RigId=4;
                """);
            await RefusDepot("flux altéré");
            await Sql(c, "UPDATE f SET Flux=s.Flux FROM edi.FluxSortant f JOIN dbo.FluxApresPanne s ON s.Id=f.Id;");
            await Sql(c, """
                SELECT * INTO dbo.SourceApresPanne FROM edi.BodaccSource WHERE RigId=3;
                DELETE edi.BodaccSource WHERE RigId=3;
                """);
            await RefusDepot("source absente");
            await Sql(c, "INSERT edi.BodaccSource SELECT * FROM dbo.SourceApresPanne;");
            await Sql(c, "UPDATE edi.BodaccSource SET IdBordereau=4 WHERE RigId=3;");
            await RefusDepot("bordereau PCL incohérent");
            await Sql(c, "UPDATE edi.BodaccSource SET IdBordereau=3 WHERE RigId=3;");
            await Sql(c, "UPDATE edi.BodaccTransmission SET NombreFlux=1 WHERE IdFichier=@id;", ("@id", numero));
            await RefusDepot("nombre de flux incohérent");
            await Sql(c, "UPDATE edi.BodaccTransmission SET NombreFlux=2 WHERE IdFichier=@id;", ("@id", numero));
            await Sql(c, "UPDATE edi.BodaccSource SET CodeGreffe='7501' WHERE RigId=4; UPDATE edi.FluxSortant SET CodeGreffe='7501' WHERE RigId=4;");
            await RefusDepot("greffe inactif");
            await Sql(c, "UPDATE edi.BodaccSource SET CodeGreffe=@g WHERE RigId=4; UPDATE edi.FluxSortant SET CodeGreffe=@g WHERE RigId=4;", ("@g", G1));
            await Sql(c, """
                INSERT edi.FluxSortant (CodeEdi,CodeGreffe,Etat,Flux,RigId,IdFichier,CreeLe)
                SELECT CodeEdi,CodeGreffe,Etat,Flux,45,IdFichier,CreeLe FROM edi.FluxSortant WHERE RigId=4;
                """);
            await RefusDepot("flux supplémentaire sans source");
            await Sql(c, "DELETE edi.FluxSortant WHERE RigId=45;");
            // Même contrôle après un renommage réussi dont le marquage n'a pas été validé.
            if (!File.Exists(chemin)) File.WriteAllBytes(chemin, zip);
            await Sql(c, "UPDATE edi.FluxSortant SET Etat=7 WHERE RigId=4;");
            await RefusDepot("flux sorti du fichier déjà présent", dejaPresent: true);
            await Sql(c, "UPDATE edi.FluxSortant SET Etat=2 WHERE RigId=4;");
            File.Move(chemin, Path.Combine(temporaire.FullName, "renommage.zip"));
            await Task.WhenAll(Traiter(construire), Traiter(construire));
            exiger(Directory.GetFiles(depot).Length == 3 && File.Exists(chemin) && File.ReadAllBytes(chemin).SequenceEqual(zip) && Equals(await Scalaire(c, """
                SELECT COUNT(*) FROM edi.BodaccTransmission t JOIN edi.FichierSortant a ON a.Id=t.IdFichier
                WHERE t.NombreFlux=2 AND t.DeposeLe IS NOT NULL AND t.ConfirmeLe IS NULL AND a.Etat=2
                  AND HASHBYTES('SHA2_256', a.Contenu)=t.Empreinte;
                """), 1), "reprise concurrente après panne, un seul dépôt des deux sources restaurées");
            lecteur.Retours[numero] = new ResultatEnvoiCft(numero, f.CodeEdi, (string)archive[1]!, Convert.ToHexString(SHA256.HashData(zip)),
                "CFT-BANC", "BANC-3-4", true, heure.GetLocalNow().DateTime);
            await Task.WhenAll(Traiter(confirmer), Traiter(confirmer));
            await Traiter(extraire);
            await Traiter(construire);
            exiger(Equals(await Scalaire(g, $"SELECT COUNT(*) FROM edi.BodaccApplication WHERE IdFichier={numero}"), 1)
                && Equals(await Scalaire(c, $"SELECT COUNT(*) FROM edi.BodaccTransmission WHERE IdFichier={numero} AND Applique=1 AND ConfirmeLe IS NOT NULL"), 1)
                && Equals(await Scalaire(g, "SELECT COUNT(*) FROM jeu.BordereauV2 WHERE BRDRC_ID_BRDRC IN (3,4) AND BRDRC_ETAT_XML='3' AND BRDRC_ID_TRANSMISSION_XML IS NOT NULL"), 2)
                && Directory.GetFiles(depot).Length == 3 && File.ReadAllBytes(chemin).SequenceEqual(zip),
                "après restauration, une seule confirmation des deux bordereaux et aucun second envoi");
        }
        finally { temporaire.Delete(recursive: true); }
    }

    private sealed class TransportBanc : ILecteurResultatsCft
    {
        public readonly Dictionary<int, ResultatEnvoiCft> Retours = [];
        public int Lectures;

        public Task<ResultatEnvoiCft?> LireAsync(int idFichier, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Interlocked.Increment(ref Lectures);
            return Task.FromResult(Retours.GetValueOrDefault(idFichier));
        }
    }

    /// <summary>L'heure que la V3 lit (TimeProvider) : celle de la soiree jouee, dans le fuseau du poste.</summary>
    // Témoin volontaire et en lecture seule. La petite archive de la répétition ne contient aucun A_PCL.
    // Les données des dossiers sont copiées séparément des XML, qui restent du seul côté du témoin.
    private static async Task<Dictionary<int, (int Source, string Type, string Bord, string Xml)>> CasReelsAsync(
        string v2, string v3, DateTime jour, Action<bool, string> exiger)
    {
        const string dev = @"Server=SQL-DEV\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly";
        const string rcs = "743448,743509,743404";
        const int pcl = 743432;
        const string dossiers = "SELECT ACTRC_ID_DSRCS FROM ACTION_RCS WHERE ACTRC_ID_BDCRC IN (" + rcs + ")";
        const string pc = "SELECT EVNPR_ID_PRCLL FROM EVENEMENT_PROCEDURE JOIN BODACC ON BDCCR_ID_EVNPR=EVNPR_ID_EVNPR WHERE BDCCR_ID_BDCRC=743432";
        const string dossierPc = "SELECT PRCLL_ID_DSRCS FROM PROCEDURE_COLLECTIVE WHERE PRCLL_ID_PRCLL IN (" + pc + ")";
        var references = new Dictionary<int, (int, string, string, string)>();
        await BancBanqueDeFrance.CopierAsync(dev, v2, v3, "DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiers} UNION {dossierPc})");
        await BancBanqueDeFrance.CopierAsync(dev, v2, v3, "INSCRIT_PM", $"INSPM_ID_DSRCS IN ({dossierPc})");
        await CopierLignes(dev, "dbo.ACTION_RCS", v2, "dbo.ACTION_RCS", $"ACTRC_ID_BDCRC IN ({rcs})");
        foreach (var (table, filtre) in new Dictionary<string, string>
        {
            ["INSCRIPTION_RCS"] = $"INSRC_ID_INSRC IN (SELECT ACTRC_ID_INSRC FROM ACTION_RCS WHERE ACTRC_ID_BDCRC IN ({rcs}))",
            ["DEPOT_RCS"] = "DPTRC_ID_DPTRC IN (SELECT ACTRC_ID_DPTRC FROM ACTION_RCS WHERE ACTRC_ID_BDCRC=743404)",
            ["EVENEMENT_PROCEDURE"] = $"EVNPR_ID_EVNPR IN (SELECT BDCCR_ID_EVNPR FROM BODACC WHERE BDCCR_ID_BDCRC={pcl})",
            ["PROCEDURE_COLLECTIVE"] = $"PRCLL_ID_PRCLL IN ({pc})",
            ["ETABLISSEMENT_PC"] = $"ETBPC_ID_PRCLL IN ({pc})"
        })
        {
            if (ModeleNeuf.DeV2(table) is { } neuve && !EstEnVue(table)) await CopierNeuveAsync(dev, v3, neuve, filtre);
            else await CopierLignes(dev, "dbo." + table, v3, "v2." + table, filtre);
            if (table == "INSCRIPTION_RCS") await CopierLignes(dev, "dbo." + table, v2, "dbo." + table, filtre);
        }
        await CopierSelection(dev, v3, "rcs.Adresse", $"""
            SELECT ADRBS_ID_ADRBS Id, ADRBS_NUM_VOIE NumeroVoie, ADRBS_COMPLEMENT_NO ComplementNumero, ADRBS_NOM_VOIE NomVoie,
                ADRBS_TYPE_VOIE TypeVoie, ADRBS_LOCALITE_POSTALE Localite, ADRBS_CODE_POSTAL CodePostal, ADRBS_PAYS Pays,
                ADRBS_PRE_ADRESSE PreAdresse, ADRBS_SUITE_ADRESSE SuiteAdresse, ADRBS_BOITE_POSTALE BoitePostale, ADRBS_CEDEX Cedex,
                CONVERT(bit,0) EstInconnue FROM ADRESSE_BASE
            WHERE ADRBS_ID_ADRBS IN (SELECT BDCRCX_ID_ADRBS_SP FROM BODACC_RCS_XML WHERE BDCRCX_ID_BDCRC IN ({rcs})
                UNION SELECT ETBPC_ID_ADRBS FROM ETABLISSEMENT_PC WHERE ETBPC_ID_PRCLL IN ({pc}))
            """);

        await using var cn = new SqlConnection(v3);
        await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        var geste = Saisie(cn, tx, jour);
        var ids = new Dictionary<int, int>();
        foreach (var l in await Lignes(dev, $"""
            SELECT b.BDCCR_ID_BDCRC, b.BDCCR_TYPE_BODACC, b.BDCCR_COUT_BODACC, b.BDCCR_MONNAIE, b.BDCCR_TARIF_BO_APPLIQUE,
                x.BDCRCX_BODACC_CATEGORIE,x.BDCRCX_STATUT_RCS,x.BDCRCX_DENOMINATION_USAGE,x.BDCRCX_FORME_JURIDIQUE_UTI,
                x.BDCRCX_SIGLE,x.BDCRCX_ID_ADRBS_SP,x.BDCRCX_CODE_GREFFE,x.BDCRCX_DESCRIPTIF,x.BDCRCX_MONTANT,
                x.BDCRCX_MONNAIE,x.BDCRCX_VARIABLE,x.BDCRCX_ACTIVITE_DECLAREE,x.BDCRCX_DATE_DEBUT_ACTIVITE,x.BDCRCX_DATE_CLOTURE,
                a.ACTRC_ID_DSRCS,a.ACTRC_DATE_ARRIVEE,a.ACTRC_CODE_PROSS,a.ACTRC_ID_INSRC,a.ACTRC_ID_DPTRC
            FROM BODACC b JOIN BODACC_RCS_XML x ON x.BDCRCX_ID_BDCRC=b.BDCCR_ID_BDCRC
            JOIN ACTION_RCS a ON a.ACTRC_ID_BDCRC=b.BDCCR_ID_BDCRC WHERE b.BDCCR_ID_BDCRC IN ({rcs}) ORDER BY 1
            """))
        {
            var source = (int)l[0]!;
            var action = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"]=l[19], ["DateArrivee"]=l[20], ["CodeProcessus"]=l[21], ["IdInscriptionRegistre"]=l[22],
                ["IdDepot"]=l[23], ["EtatAction"]="2"
            }, default);
            var annonce = new BodaccV2.Annonce((string)l[1]!, Convert.ToDouble(l[2]), (string?)l[3], (string?)l[4], "1",
                (string?)l[5], (string)l[6]!, (string?)l[7], (string?)l[8], (string?)l[9], (int?)l[10], (string?)l[11]);
            var admin = (await Lignes(dev, $"""
                SELECT BDCRCXD_ADMINISTRATION FROM BODACC_RCS_XML_DET JOIN BODACC_RCS_XML ON BDCRCX_ID_BDCRCX=BDCRCXD_ID_BDCRCX
                WHERE BDCRCX_ID_BDCRC={source} AND BDCRCXD_TYPE_DETAIL='DIRI' ORDER BY BDCRCXD_ID_BDCRCXD
                """)).Select(x => (string)x[0]!).ToList();
            ids[source] = annonce.Type[0] switch
            {
                'A' => await BodaccV2.EcrireImmatriculationAsync(geste, annonce, action,
                    new((decimal?)l[13], (string?)l[14], (bool)l[15]!, (string?)l[16], (DateTime?)l[17], admin), default, (string?)l[12]),
                'B' => await BodaccV2.EcrireModificationAsync(geste, annonce, action,
                    new((string)l[12]!, (decimal?)l[13], (string?)l[14], (bool)l[15]!, (int?)l[10], admin), default),
                'C' => await BodaccV2.EcrireAsync(geste, annonce, action, (DateTime?)l[18], (string?)l[12], default),
                _ => throw new InvalidDataException("Type RCS inattendu")
            };
        }
        var j = (await Lignes(dev, $"""
            SELECT b.BDCCR_TYPE_BODACC,b.BDCCR_TEXTE_BODACC,b.BDCCR_COUT_BODACC,b.BDCCR_MONNAIE,b.BDCCR_TARIF_BO_APPLIQUE,
                fa.CEBJU_LIBELLE,na.CEBJU_LIBELLE,p.PRCLL_ID_PRCLL,p.PRCLL_NUM_PC,ev.EVNPR_ID_EVNPR,ev.EVNPR_DATE,b.BDCCR_DATE_ENVOI
            FROM BODACC b JOIN TYPE_BODACC t ON t.R_TYPEBODACC_VALEUR=b.BDCCR_TYPE_BODACC
            JOIN CODE_EDI_BODACC_JUDICIAIRE fa ON fa.CEBJU_CODE=t.R_TYPEBODACC_FAMILLE_JUGEMENT
            JOIN CODE_EDI_BODACC_JUDICIAIRE na ON na.CEBJU_CODE=t.R_TYPEBODACC_NATURE_JUGEMENT
            JOIN EVENEMENT_PROCEDURE ev ON ev.EVNPR_ID_EVNPR=b.BDCCR_ID_EVNPR
            JOIN PROCEDURE_COLLECTIVE p ON p.PRCLL_ID_PRCLL=ev.EVNPR_ID_PRCLL WHERE b.BDCCR_ID_BDCRC={pcl}
            """)).Single();
        ids[pcl] = await DepotsPcV2.EcrireAnnonceEvenementAsync(Saisie(cn, tx, (DateTime)j[11]!),
            new((string)j[0]!, (string)j[1]!, Convert.ToDouble(j[2]), (string)j[3]!, (string)j[4]!, (string)j[5]!, (string)j[6]!, G1),
            new((int)j[7]!, (string)j[8]!, "", false), (int)j[9]!, (DateTime)j[10]!, false, default);
        await tx.CommitAsync();

        // Les XML historiques ne sont lus qu'après validation de la saisie. Seul l'identifiant de la nouvelle
        // annonce change (numéro V3 ou GUID du jugement). Pour chaque cas, isoler son avis du bordereau V2 réel.
        foreach (var l in await Lignes(dev, $"""
            SELECT b.BDCCR_ID_BDCRC,b.BDCCR_TYPE_BODACC,b.BDCCR_IDENTIFIANT_CLIENT,b.BDCCR_FLUX_XML,r.BRDRC_TYPE_BODACC,r.BRDRC_DONNEES_XML
            FROM BODACC b JOIN BORDEREAU r ON r.BRDRC_ID_BRDRC=b.BDCCR_ID_BRDRC WHERE b.BDCCR_ID_BDCRC IN ({rcs},{pcl})
            """))
        {
            var source = (int)l[0]!;
            var id = ids[source];
            var saisi = (await Lignes(v3, $"SELECT BDCCR_IDENTIFIANT_CLIENT,BDCCR_FLUX_XML,BDCCR_ID_BRDRC FROM jeu.AnnonceV2 WHERE BDCCR_ID_BDCRC={id}")).Single();
            var liste = XElement.Parse("<listeAvis>" + l[5] + "</listeAvis>");
            var avis = liste.Elements("annonce").Single(a => (string?)a.Element("identifiantClient") == (string)l[2]!);
            exiger(saisi[2] is null && (source == pcl
                ? XNode.DeepEquals(XElement.Parse((string)saisi[1]!), XElement.Parse((string)l[3]!))
                : saisi[1] is null && XNode.DeepEquals(avis, XElement.Parse((string)l[3]!))),
                $"{l[4]} : saisie indépendante et avis retrouvé dans le bordereau V2");
            avis.Element("identifiantClient")!.Value = (string)saisi[0]!;
            references.Add(id, (source, (string)l[1]!, (string)l[4]!, avis.ToString(SaveOptions.DisableFormatting)));
        }
        exiger(references.Count == 4, "quatre témoins réels RIG_DEV, dont une procédure collective");
        return references;
    }

    private static GesteEnCours Saisie(SqlConnection cn, SqlTransaction tx, DateTime date) =>
        new(cn, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
            new Appelant(0, "banc", "banc", false, false, false), date, new DistributeurNumeros());

    private sealed class Horloge : TimeProvider
    {
        public DateTime Utc { get; set; } = DateTime.UtcNow;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Utc, DateTimeKind.Utc));
    }

    internal static List<(string Nom, byte[] Octets)> Entrees(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        return [.. archive.Entries.Select(e => { using var s = e.Open(); using var ms = new MemoryStream(); s.CopyTo(ms); return (e.FullName, ms.ToArray()); })];
    }

    internal static Task Sql(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        sql = Ici(connexion, sql);
        return LiensDuJeu.PoserAsync(connexion, sql, () => Jouer(connexion, sql, p));
    }

    /// <summary>Un jeu ecrit une seule fois pour les deux versions (« {schema}.BODACC ») : sur une base du banc, les tables de RIG v2 du modele neuf sont leurs vues ; une copie restauree des donnees de dev (BasesDuPassage) n'a que les tables.</summary>
    internal static string Ici(string connexion, string sql)
        => new SqlConnectionStringBuilder(connexion).InitialCatalog is var nom && nom.StartsWith("rigv3_banc_", StringComparison.Ordinal) && !nom.StartsWith("rigv3_banc_DonneesDev", StringComparison.Ordinal) ? LiensDuJeu.SurLesVues(sql) : sql;

    private static async Task Jouer(string connexion, string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    internal static async Task<object?> Scalaire(string connexion, string sql)
    {
        sql = Ici(connexion, sql);
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 300 };
        var v = await cmd.ExecuteScalarAsync();
        return v is DBNull ? null : v;
    }

    internal static async Task<List<object?[]>> Lignes(string connexion, string sql)
    {
        sql = Ici(connexion, sql);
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
    internal static async Task CopierStructure(string source, string table, string cible, string tableCible)
    {
        if (LiensDuJeu.CibleDe(tableCible) != tableCible) { await LiensDuJeu.DemandesDUnExtraitAsync(cible); return; }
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
    internal static async Task CopierLignes(string source, string table, string cible, string tableCible, string filtre)
    {
        if (LiensDuJeu.CibleDe(tableCible) is var vue && vue != tableCible) { tableCible = vue; await LiensDuJeu.DemandesDUnExtraitAsync(cible); }
        async Task<HashSet<string>> Colonnes(string cn, string t) => [.. (await Lignes(cn, $"SELECT name FROM sys.columns WHERE object_id = OBJECT_ID('{t}') AND is_computed = 0")).Select(l => (string)l[0]!)];   // une colonne calculee (rcs.Dossier.NumeroNonInscrit) ne s'ecrit pas
        var communes = (await Colonnes(source, table)).Intersect(await Colonnes(cible, tableCible), StringComparer.OrdinalIgnoreCase).ToList();
        // Un montant « money » de RIG v2 range dans une colonne decimal du modele neuf : la copie en masse refuse la conversion, la requete la fait.
        async Task<HashSet<string>> DeType(string cn, string t, string type) => [.. (await Lignes(cn, $"SELECT name FROM sys.columns WHERE object_id = OBJECT_ID('{t}') AND TYPE_NAME(system_type_id) IN ({type})")).Select(l => ((string)l[0]!).ToUpperInvariant())];
        var aConvertir = (await DeType(source, table, "'money', 'smallmoney'")).Intersect(await DeType(cible, tableCible, "'decimal', 'numeric'")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Un identifiant unique range en texte : ecrit comme l'import l'ecrit, en minuscules.
        var uniques = (await DeType(source, table, "'uniqueidentifier'")).Except(await DeType(cible, tableCible, "'uniqueidentifier'")).ToHashSet(StringComparer.OrdinalIgnoreCase);
        await CopierSelection(source, cible, tableCible, $"SELECT {string.Join(", ", communes.Select(c => uniques.Contains(c) ? $"LOWER(CONVERT(nvarchar(36), [{c}])) AS [{c}]" : aConvertir.Contains(c) ? $"CONVERT(decimal(19, 4), [{c}]) AS [{c}]" : "[" + c + "]"))} FROM {table} WHERE {filtre}");
    }

    /// <summary>Une annonce, son bordereau, son type : deux tables de RIG v2 dans une, sa vue de jeu dit laquelle.</summary>
    private static bool EstEnVue(string v2) => Annonces.Tables.Any(t => t.V2 == v2);

    /// <summary>Les lignes d'une table V2 dans la table du modele neuf qui la remplace, ses colonnes nommees par la carte de l'import.</summary>
    private static Task CopierNeuveAsync(string source, string cible, CarteTable neuve, string filtre)
        => CopierSelection(source, cible, neuve.Cible, $"SELECT {string.Join(", ", neuve.NomsV3.Select(c => $"[{c.Key}] AS [{c.Value}]"))} FROM dbo.{neuve.V2} WHERE {filtre}");

    internal static async Task CopierSelection(string source, string cible, string tableCible, string requete)
    {
        await using var cnSource = new SqlConnection(source);
        await cnSource.OpenAsync();
        await using var cmd = new SqlCommand(requete, cnSource) { CommandTimeout = 300 };
        await using var r = await cmd.ExecuteReaderAsync();
        await using var cnCible = new SqlConnection(cible);
        await cnCible.OpenAsync();
        using var copie = new SqlBulkCopy(cnCible, SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.KeepNulls | (tableCible.StartsWith("jeu.", StringComparison.Ordinal) ? SqlBulkCopyOptions.FireTriggers : 0), null) { DestinationTableName = tableCible, BulkCopyTimeout = 300 };
        for (var i = 0; i < r.FieldCount; i++) copie.ColumnMappings.Add(i, r.GetName(i));
        await copie.WriteToServerAsync(r);
    }

    private static List<string> Ecarts(List<string> v2, List<string> v3)
    {
        var ecarts = new List<string>();
        for (var i = 0; i < Math.Max(v2.Count, v3.Count); i++)
        {
            var a = i < v2.Count ? v2[i] : "(absente)";
            var b = i < v3.Count ? v3[i] : "(absente)";
            if (a != b) ecarts.Add($"ligne {i + 1}, caractere {a.Zip(b).TakeWhile(p => p.First == p.Second).Count() + 1}");
        }
        return ecarts;
    }


    internal static async Task<(int Code, string Sortie)> Lancer(string exe, IEnumerable<string> arguments, Encoding? encodage = null)
    {
        var info = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = encodage };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var p = Process.Start(info)!;
        var sortie = p.StandardOutput.ReadToEndAsync();
        var erreur = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        return (p.ExitCode, await sortie + await erreur);
    }

    /// <summary>Le temoin tourne sur System.Data.SqlClient (.NET Framework) : une chaine de connexion a l'ancienne.</summary>
    internal static string PourV2(string connexion)
    {
        var b = new SqlConnectionStringBuilder(connexion);
        return $"Data Source={b.DataSource};Initial Catalog={b.InitialCatalog};"
             + (b.IntegratedSecurity ? "Integrated Security=True;" : $"User ID={b.UserID};Password={b.Password};") + "Encrypt=True;TrustServerCertificate=True";
    }

    internal static string Resume(string sortie)
    {
        var lignes = sortie.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(" / ", lignes.Where(l => l.StartsWith("extraits=", StringComparison.Ordinal) || l.StartsWith("ECHEC", StringComparison.Ordinal)).Take(3));
    }

    internal static string Dernieres(string sortie)
        => string.Join(" / ", sortie.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).TakeLast(3));
}
