using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// Section « ECHANGES JUDICIAIRES » du banc des echanges (lot 17 du plan-9ec7f16d, 23/12/2026) : « EchangesCheck --judiciaire ».
//
// LES AVOCATS (RPVA / RPJC, Serveur\Socle\Echanges\AvocatsRpva.cs), sur deux bases jetables remplies depuis RIG_DEV (SELECT seulement) :
//   A. L'INTEGRATION : vingt demandes par famille TIREES AU SORT parmi celles recues depuis 2025 (empreinte SHA-256 de l'identifiant : le tirage se
//      rejoue). RIG v2 garde le flux qu'elle a integre (RPJC?_FLUX) : le fichier de la plateforme est refait autour de lui (les PDF sont fabriques),
//      depose dans le dossier de reception, pris et integre PAR LE PLANIFICATEUR de la V3. Le flux est compare octet a octet, la ligne, la demande,
//      l'affaire, l'arrivee, l'encaissement colonne a colonne a ce que RIG v2 a ecrit.
//   B. LES REPONSES : vingt demandes traitees par famille, tirees de meme ; la V3 prepare ses fichiers, les classes de RIG v2 compilees telles quelles
//      (OracleV2\OracleRpva.proj) les leurs, sur les memes lignes : memes octets.
//   C. CE QUE RIG v2 A VRAIMENT ENVOYE : toutes les reponses dont l'archive des echanges (EDI_GREFFE_2025) garde encore les octets.
//   D. les accuses de la plateforme, les refus et leurs jumeaux, l'interrupteur eteint par defaut.
// RIG_DEV injoignable : ECHEC (rien n'est prouve sans elle). Aucune donnee de RIG_DEV n'est ecrite dans le depot ; les ecarts ne disent que la colonne.
internal static partial class BancJudiciaire
{
    private const string Serveur = "Server=SQL-DEV\\DEV;Integrated Security=True;TrustServerCertificate=True;ApplicationIntent=ReadOnly;Connect Timeout=20;Database=";
    private const string Greffe = "3801", Depuis = "20250101";
    private const int Tirage = 20;
    private const string Schemas = @"\\ged2\Schema_RIG_XSD$";

    /// <summary>RIG_DEV en lecture, deux bases V3 jetables (commune, greffe), le dossier de travail.</summary>
    private sealed class Banc(SqlConnection rig, SqlConnection commune, SqlConnection greffe, string chaineCommune, string chaineGreffe, string dossier) : IDisposable
    {
        public SqlConnection Rig => rig;
        public SqlConnection Commune => commune;
        public SqlConnection Greffe => greffe;
        public string ChaineCommune => chaineCommune;
        public string ChaineGreffe => chaineGreffe;
        public string Dossier => dossier;
        public void Dispose() { if (Directory.Exists(dossier)) Directory.Delete(dossier, true); }
    }

    private static async Task<List<Dictionary<string, object?>>> Lire(SqlConnection cn, string sql, params (string, object?)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 600 };
        foreach (var (nom, v) in p) cmd.Parameters.AddWithValue(nom, v ?? DBNull.Value);
        await using var r = await cmd.ExecuteReaderAsync();
        var lues = new List<Dictionary<string, object?>>();
        while (await r.ReadAsync())
        {
            var l = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < r.FieldCount; i++) l[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            lues.Add(l);
        }
        return lues;
    }

    /// <summary>Le resultat d'un SELECT de RIG_DEV dans une table du greffe jetable ; <paramref name="table"/> absente : creee aux types lus.</summary>
    private static async Task Copier(Banc b, string sql, string table)
    {
        table = LiensDuJeu.CibleDe(table);
        var lignes = new DataTable();
        await using (var cmd = new SqlCommand(sql, b.Rig) { CommandTimeout = 600 })
        await using (var r = await cmd.ExecuteReaderAsync()) lignes.Load(r);
        static string Type(Type t) => t == typeof(int) ? "int" : t == typeof(short) ? "smallint" : t == typeof(bool) ? "bit" : t == typeof(DateTime) ? "datetime" : t == typeof(byte[]) ? "varbinary(max)"
            : t == typeof(byte) ? "tinyint" : t == typeof(long) ? "bigint" : t == typeof(decimal) ? "decimal(19, 4)" : t == typeof(double) ? "float" : t == typeof(float) ? "real" : t == typeof(Guid) ? "uniqueidentifier" : "varchar(max)";
        if ((await Lire(b.Greffe, "SELECT OBJECT_ID(@t) AS i", ("@t", table)))[0]["i"] is null)
            await Lire(b.Greffe, $"CREATE TABLE {table} ({string.Join(", ", lignes.Columns.Cast<DataColumn>().Select(c => $"[{c.ColumnName}] {Type(c.DataType)} NULL"))})");
        using var copie = new SqlBulkCopy(b.Greffe, SqlBulkCopyOptions.KeepIdentity | (table.StartsWith("jeu.", StringComparison.Ordinal) ? SqlBulkCopyOptions.FireTriggers : 0), null) { DestinationTableName = table, BulkCopyTimeout = 600 };
        // Une colonne que la V3 ne reprend pas parce qu'elle est vide partout n'a pas de place dans la vue ; pleine, elle arrete la copie.
        var places = (await Lire(b.Greffe, "SELECT name AS n FROM sys.columns WHERE object_id = OBJECT_ID(@t)", ("@t", table))).Select(c => (string)c["n"]!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (DataColumn c in lignes.Columns)
            if (places.Contains(c.ColumnName) || lignes.AsEnumerable().Any(l => !l.IsNull(c))) copie.ColumnMappings.Add(c.ColumnName, c.ColumnName);
        await copie.WriteToServerAsync(lignes);
    }

    /// <summary><paramref name="seul"/> : une seule section (« avocats », « tribunal », « annonces », « interdits », « acceptation »).</summary>
    public static async Task JouerAsync(string racine, string sourcesV2, Action<bool, string> exiger, string? seul = null, int nombre = Tirage)
    {
        if (seul is not (null or "avocats" or "tribunal" or "annonces" or "interdits" or "acceptation" or "suites" or "documents" or "annuaire" or "insee" or "site" or "cnbf" or "casier" or "bris" or "cfec")) { exiger(false, $"section « {seul} » inconnue"); return; }
        Console.WriteLine();
        Console.WriteLine("--- Échanges judiciaires (lot 17 du plan-9ec7f16d)");
        await using var rig = new SqlConnection(Serveur + "RIG_DEV");
        try { await rig.OpenAsync(); }
        catch (SqlException e) { exiger(false, "échanges judiciaires : RIG_DEV injoignable, rien n'est comparé (" + e.Message.Split('\n')[0].Trim() + ")"); return; }
        await using var baseCommune = await BaseJetable.CreerAsync("JudiciaireCommune");
        await using var baseGreffe = await BaseJetable.CreerAsync("JudiciaireGreffe");
        foreach (var x in new[] { baseCommune, baseGreffe }) await Migrateur.AppliquerAsync(x.Connexion, Path.Combine(racine, "Base", "migrations"));
        await using var cn = new SqlConnection(baseCommune.Connexion);
        await using var g = new SqlConnection(baseGreffe.Connexion);
        await cn.OpenAsync();
        await g.OpenAsync();
        using var b = new Banc(rig, cn, g, baseCommune.Connexion, baseGreffe.Connexion, Directory.CreateTempSubdirectory("rigv3-judiciaire-").FullName);
        await PreparerAsync(b, baseGreffe.Nom);
        await using var smtp = new SocleCourrielsCheck.ServeurSmtpJetable();
        messagerie = smtp;
        if (seul is null or "avocats") await AvocatsAsync(b, racine, sourcesV2, exiger);
        if (seul is null or "tribunal") await TribunalDigitalAsync(b, exiger);
        if (seul is null or "annonces") await AnnoncesLegalesAsync(b, racine, sourcesV2, exiger);
        if (seul is null or "interdits") await InterditsAsync(b, racine, sourcesV2, exiger);
        if (seul is null or "acceptation") await AcceptationAsync(b, exiger);
        if (seul is null or "avocats" or "tribunal" or "annonces") await CourrielsAsync(b, sourcesV2, exiger, seul);
        if (seul is null or "documents") await DocumentsAsync(b, exiger);
        if (seul is null or "annuaire") await AnnuaireAsync(b, racine, sourcesV2, exiger);
        if (seul is null or "cnbf") await CnbfAsync(b, racine, exiger);
        if (seul is null or "bris") await BrisAsync(b, racine, sourcesV2, exiger);
        if (seul is "cfec") await CfecAsync(b, racine, sourcesV2, exiger);
        if (seul is "casier") await CasierDossierAsync(b, racine, nombre, exiger);
        if (seul is null or "insee") await InseeAsync(b, exiger);
        if (seul is "site") { await EnrolementsSiteAsync(b, exiger, nombre); await ListesSiteAsync(b, exiger); }
        if (seul is "suites") await SuitesAsync(b, exiger, nombre);
        await TransportAsync(b, exiger);
        // Les memes tables que « acceptation », remplies autrement : des bases a elle.
        if (seul is null) await JouerAsync(racine, sourcesV2, exiger, "suites", nombre);
        if (seul is null) await JouerAsync(racine, sourcesV2, exiger, "site", nombre);
        if (seul is null) await JouerAsync(racine, sourcesV2, exiger, "casier", 300);
        if (seul is null) await JouerAsync(racine, sourcesV2, exiger, "cfec", nombre);
    }

    /// <summary>LA PORTE D'ENVOI : le connecteur commun (TransportFichiers.cs, lot 14) confie a un dossier local, doublure du partenaire, chaque fichier que les
    /// sections ont construit, une seule fois, puis son accuse le note envoye. Eteint, rien ne bouge. Le FNIG n'y passe pas : c'est un service web.</summary>
    private static async Task TransportAsync(Banc b, Action<bool, string> exiger)
    {
        const string construits = "SELECT CodeEdi e, Nom n, Contenu c FROM edi.FichierSortant WHERE Etat = 1 AND Nom IS NOT NULL AND Contenu IS NOT NULL ORDER BY Id";
        var attendus = await Lire(b.Commune, construits);
        if (attendus.Count == 0) return;
        var (racine, accuses) = (Path.Combine(b.Dossier, "transport"), Path.Combine(b.Dossier, "transport-accuses"));
        Directory.CreateDirectory(accuses);
        var cles = new List<(string, string?)> { (ReglagesTransport.CleAccuses, accuses), (ReglagesTransport.CleMiseEnService, "2020-01-01") };
        foreach (var edi in attendus.Select(f => (string)f["e"]!).Distinct())
        {
            Directory.CreateDirectory(Path.Combine(racine, edi));
            cles.Add(($"{ReglagesTransport.CleDepots}:{edi}", Path.Combine(racine, edi)));
        }
        var eteint = ReglagesTransport.Depuis(Configuration([.. cles]));
        exiger(!eteint.Actif && !await TransportFichiers.ADeposerAsync(b.Commune, eteint, default), "transport : éteint par défaut, même avec ses dossiers réglés");
        var reglages = ReglagesTransport.Depuis(Configuration([.. cles, (ReglagesTransport.CleActif, "1")]));
        var (deposes, erreurs) = await TransportFichiers.DeposerAsync(b.Commune, reglages, () => DateTime.Now, default);
        var justes = attendus.Count(f => Path.Combine(racine, (string)f["e"]!, (string)f["n"]!) is var chemin && File.Exists(chemin) && File.ReadAllBytes(chemin).AsSpan().SequenceEqual((byte[])f["c"]!));
        exiger(deposes.Count == attendus.Count && justes == attendus.Count && erreurs.Count == 0,
            $"transport : {justes}/{attendus.Count} fichiers remis à la doublure locale, octets intacts ({string.Join(", ", attendus.GroupBy(f => f["e"]).Select(g => $"{g.Count()} {g.Key}"))}){(erreurs.Count == 0 ? "" : " ; " + erreurs[0])}");
        foreach (var f in Directory.GetFiles(racine, "*", SearchOption.AllDirectories)) File.Delete(f);
        var (encore, _) = await TransportFichiers.DeposerAsync(b.Commune, reglages, () => DateTime.Now, default);
        exiger(encore.Count == 0, $"transport : un second passage ne remet rien ({encore.Count})");
        await File.WriteAllTextAsync(Path.Combine(accuses, "a.txt"), $"NomFichier={attendus[0]["n"]};CodeEdi={attendus[0]["e"]};Infos=IDF;Id=IDT;Resultat=1");
        var refus = await TransportFichiers.LireAccusesAsync(b.Commune, reglages, () => DateTime.Now, default);
        var etat = (await Lire(b.Commune, "SELECT Etat e FROM edi.FichierSortant WHERE Nom = @n AND CodeEdi = @e", ("@n", attendus[0]["n"]), ("@e", attendus[0]["e"])))[0]["e"];
        exiger(refus.Count == 0 && etat is 3, $"transport : l'accusé du partenaire passe le fichier à « envoyé » (état {etat}{(refus.Count == 0 ? "" : ", " + refus[0])})");
    }

    /// <summary>La numerotation, l'agent de l'EDI et le catalogue ; les cles etrangeres du modele neuf ne gardent pas ce jeu partiel.</summary>
    private static async Task PreparerAsync(Banc b, string nomBaseGreffe)
    {
        await Lire(b.Greffe, """
            DECLARE @s nvarchar(max) = (SELECT STRING_AGG(CAST(CONCAT('ALTER TABLE ', QUOTENAME(OBJECT_SCHEMA_NAME(parent_object_id)), '.', QUOTENAME(OBJECT_NAME(parent_object_id)), ' NOCHECK CONSTRAINT ', QUOTENAME(name), ';') AS nvarchar(max)), '') FROM sys.foreign_keys);
            EXEC (@s);
            IF SCHEMA_ID('v2') IS NULL EXEC ('CREATE SCHEMA v2');
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
            INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut) VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), 'Arrivées', 'LAQC', 2, 'A', '', 5, 1);
            INSERT INTO ref.InformationGreffe (CodeGreffe, CodeGreffePourAdresse) VALUES ('3801', '3801');
            INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES ('3801', 'EDI', 'EDI');
            INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive) SELECT 217, 'amiservice', 'AMISERVICE', '', 'AMI', '', '3801', Id, 0 FROM soc.Service;
            """);
        await Lire(b.Commune, """
            INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
            VALUES ('3801', 'Greffe du banc', @s, 'RIG_BANC', @b, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
            """, ("@s", new SqlConnectionStringBuilder(b.ChaineGreffe).DataSource), ("@b", nomBaseGreffe));
        await LiensDuJeu.DemandesDUnExtraitAsync(b.ChaineGreffe);
        // Les tables que les integrations ecrivent, vides, aux types de RIG_DEV ; le client d'attente.
        foreach (var t in new[] { "AFFAIRE", "ARRIVEE", "LIGNE_RAPP_GENE", "ENCAISSEMENT", "VENTILATION" })
        {
            if ((await Lire(b.Greffe, "SELECT OBJECT_ID(@t) AS i", ("@t", "v2." + t)))[0]["i"] is not null) await Lire(b.Greffe, $"DROP TABLE v2.{t}");
            await Copier(b, $"SELECT TOP (0) * FROM dbo.{t}", "v2." + t);
        }
        await Copier(b, "SELECT CLIEN_ID_CLIEN Id, CLIEN_NUMERO_COMPTE NumeroCompte, CLIEN_NOM Nom, CLIEN_TYPE Type, CONVERT(bit, 0) EstComptePc, CONVERT(bit, 0) EstCompteWeb FROM dbo.CLIENT WHERE CLIEN_NUMERO_COMPTE = '99999999'", "jeu.Client");
        await Copier(b, "SELECT INSTN_ID_INSTN, INSTN_NUM_ROLE FROM dbo.INSTANCE", "jeu.InstanceV2");
    }

    private static IConfiguration Configuration(params (string Cle, string? Valeur)[] cles)
    {
        var authentification = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
        authentification.Remove("Data Source");
        return new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>(cles.Select(c => new KeyValuePair<string, string?>(c.Cle, c.Valeur)))
        { [CatalogueGreffes.CleAuthentification] = authentification.ConnectionString }).Build();
    }

    /// <summary>Un tour du planificateur : les charges dues, puis leurs traitements. « integrer » est relu apres « recevoir », comme au passage suivant.</summary>
    private static async Task<string> TourAsync(EchangeJudiciaire echange, CatalogueGreffes catalogue, params string[] seulement)
    {
        var charges = await echange.ChargesDuesAsync((await catalogue.LireAsync(Greffe))!, DateTime.UtcNow, default);
        foreach (var charge in charges.Where(c => seulement.Length == 0 || seulement.Contains(c))) await echange.TraiterAsync(new ElementFile(0, echange.Nom, Greffe, charge, 0), default);
        return string.Join(",", charges);
    }

    private static async Task<List<string>> JournalAsync(Banc b) => [.. (await Lire(b.Commune, "SELECT Message FROM soc.ErreurTechnique ORDER BY Id")).Select(l => (string)l["Message"]!)];

    private static async Task<(int Code, string Sortie)> Lancer(string exe, params string[] args)
    {
        var info = new System.Diagnostics.ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(info)!;
        var (sortie, erreurs) = (p.StandardOutput.ReadToEndAsync(), p.StandardError.ReadToEndAsync());
        await p.WaitForExitAsync();
        return (p.ExitCode, await sortie + await erreurs);
    }

    private static bool Memes(object? a, object? b)
        => a is byte[] x && b is byte[] y ? x.AsSpan().SequenceEqual(y) : a is string s && b is string t ? s.TrimEnd() == t.TrimEnd() : Equals(a is "" ? null : a, b is "" ? null : b);

    /// <summary>Le premier noeud different, sans sa valeur : le chemin dit l'ecart, la donnee reste dans la base.</summary>
    private static string PremierEcart(byte[] attendu, byte[]? obtenu)
    {
        if (obtenu is null) return "aucun flux";
        var (a, o) = (Encoding.UTF8.GetString(attendu).Split('\n'), Encoding.UTF8.GetString(obtenu).Split('\n'));
        var i = a.Zip(o).TakeWhile(x => x.First == x.Second).Count();
        return i < a.Length ? a[i].Trim().Split('>')[0] + ">" : "longueur";
    }

    // ================================================================================================= LES AVOCATS

    /// <summary>Les colonnes que l'integration ecrit et que le greffe ne change pas ensuite.</summary>
    private static readonly Dictionary<string, string[]> Colonnes = new()
    {
        ["DEMAT_RPJC_ENR"] = ["REFERENCE_DEMANDE", "DATE_DEMANDE", "CNBF_DEMANDE", "NOM_FICHIER_ORIGINE", "FLUX"],
        ["DEMAT_RPJC_INS"] = ["REFERENCE_DEMANDE", "DATE_DEMANDE", "TYPE_MAJ", "NOM_FICHIER_ORIGINE", "NUMERO_CNBF", "PP", "NOM", "PRENOM", "FORME_JURIDIQUE", "DENOMINATION", "TYPE_INTERVENANT", "TELEPHONE", "TELEPHONE2",
            "TELEPHONE3", "FAX", "FAX2", "FAX3", "MAIL", "MAIL2", "MAIL3", "NUMERO_SIREN", "NUMERO_CNBF_STRUCTURE", "FLUX"],
        ["DEMAT_RPJC_REN"] = ["REFERENCE_DEMANDE", "DATE_DEMANDE", "CNBF_DEMANDE", "NOM_FICHIER_ORIGINE", "NUMERO_AFFAIRE", "DATE_AUDIENCE_INITIALE", "DATE_RENVOI_DEMANDEE", "FLUX"],
        ["DEMAT_RPJC_CNC"] = ["REFERENCE_TRANSMISSION", "DATE_TRANSMISSION", "CNBF_TRANSMISSION", "NOM_FICHIER_ORIGINE", "NUMERO_AFFAIRE", "TYPE_DOCUMENT", "NB_PIECES", "FLUX"],
    };

    private static async Task AvocatsAsync(Banc b, string racine, string sourcesV2, Action<bool, string> exigerBrut)
    {
        void Exiger(bool ok, string quoi) => exigerBrut(ok, "avocats : " + quoi);
        await using var edi = new SqlConnection(Serveur + "EDI_GREFFE_2025");
        await edi.OpenAsync();
        var code = (await Lire(edi, "SELECT CodeClientExperian c, CodeAbonneExperian a FROM CODE_GREFFE WHERE CodeGreffeRIG = @g", ("@g", Greffe)))[0];
        var (client, abonne) = (((string)code["c"]!).Trim(), ((string)code["a"]!).Trim());
        var destinataire = (string)(await Lire(edi, """
            SELECT TOP (1) SUBSTRING(t, CHARINDEX('<destinataire>', t) + 14, 8) d FROM (SELECT CONVERT(varchar(max), FLUSOR_FLUX) t FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'DEMAT_RPJC_ENR' AND FLUSOR_CODE_GREFFE = @g AND FLUSOR_FLUX IS NOT NULL) x
            """, ("@g", Greffe)))[0]["d"]!;

        // --- Le volume depuis 2025, et le tirage.
        foreach (var f in FamilleRpva.Toutes)
        {
            var date = PrefixeV2(f) + (f == FamilleRpva.Conclusions ? "DATE_TRANSMISSION" : "DATE_DEMANDE");
            Console.WriteLine($"INFO  : {f.CodeEdi}, {(await Lire(b.Rig, $"SELECT COUNT(*) n FROM {TableV2(f)} WHERE {date} >= '{Depuis}'"))[0]["n"]} demandes reçues depuis 2025 dans RIG_DEV");
        }
        async Task<List<Dictionary<string, object?>>> Tirer(FamilleRpva f, string filtre)
            => await Lire(b.Rig, $"SELECT TOP ({Tirage}) * FROM {TableV2(f)} WHERE {PrefixeV2(f)}DATE_CREATION >= '{Depuis}' AND {PrefixeV2(f)}FLUX IS NOT NULL AND {filtre} ORDER BY HASHBYTES('SHA2_256', CONVERT(varchar(12), {CleV2(f)}))");

        // --- Ce que les integrations lisent : les avocats, les affaires et leurs appels (sans note : elle n'etait pas encore posee), les motifs de renvoi.
        await Copier(b, "SELECT * FROM dbo.MANDATAIRE", "jeu.AvocatNommeV2");
        await Copier(b, "SELECT * FROM dbo.EXPERIAN_CORRESP_EDI", "jeu.EquivalencePortailV2");
        await Copier(b, "SELECT AUDNC_ID_ADNC Id, AUDNC_AUDIENCE EstAudience, '' TypeAudience, AUDNC_DATE DateAudience, AUDNC_HEURE Heure, AUDNC_CHAMBRE Chambre, AUDNC_SECTION Section, AUDNC_CODE_CABINET Cabinet FROM dbo.AUDIENCE_CABINET", "pcol.Audience");
        await Copier(b, """
            SELECT APPAF_ID_APPAF Id, APPAF_ID_INSTN IdInstance, APPAF_NUM_ORDRE NumeroOrdre, APPAF_ID_ADNC IdAudience, ISNULL(APPAF_TYPE_CLASSEMENT, '') TypeClassement, APPAF_HEURE_APPEL HeureAppel
            FROM dbo.APPEL_AFFAIRE WHERE APPAF_ID_INSTN IS NOT NULL AND APPAF_ID_ADNC IS NOT NULL
            """, "pcol.AppelAffaire");
        foreach (var f in FamilleRpva.Toutes) await Copier(b, $"SELECT TOP (0) * FROM dbo.{TableV2(f)}", VueV2(f));

        // --- A. L'integration, par le planificateur.
        var (reception, sortie) = (Path.Combine(b.Dossier, "recus"), Path.Combine(b.Dossier, "sortie"));
        Directory.CreateDirectory(reception);
        var configuration = Configuration([.. AdressesDuBanc("Rpva"), ("Echanges:Rpva:Greffes", Greffe), ("Echanges:Rpva:DossierReception", reception), ("Echanges:Rpva:DossierSchemas", Schemas), ("Echanges:Rpva:Destinataire", destinataire),
            ($"Echanges:Rpva:{Greffe}:CodeClient", client), ($"Echanges:Rpva:{Greffe}:CodeAbonne", abonne), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, sortie)]);
        var commune = new BaseRig(b.ChaineCommune);
        EchangeAvocats Echange(IConfiguration c) => new(new CatalogueGreffes(commune, c), commune, new DistributeurNumeros(), new JournalErreurs(commune, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), c, NullLogger<EchangeAvocats>.Instance, Boite(b));
        var (echange, catalogue) = (Echange(configuration), new CatalogueGreffes(commune, configuration));

        var recus = new List<(FamilleRpva F, Dictionary<string, object?> V2)>();
        foreach (var f in FamilleRpva.Toutes)
            foreach (var l in await Tirer(f, "1 = 1"))
            {
                recus.Add((f, l));
                await File.WriteAllBytesAsync(Path.Combine(reception, (string)l[PrefixeV2(f) + "NOM_FICHIER_ORIGINE"]!), Fichier(f, (byte[])l[PrefixeV2(f) + "FLUX"]!, client + abonne));
                // Un avocat que cette inscription a fait creer n'existait pas encore quand elle est arrivee.
                if (f == FamilleRpva.Inscription && (l["RPJCI_MOTIF_TRAITEMENT_RIG"] as string)?.StartsWith("Rejet automatique", StringComparison.Ordinal) != true)
                    await Lire(b.Greffe, "DELETE FROM jeu.AvocatNommeV2 WHERE MNDTR_NUMERO_CNBF = @c", ("@c", l["RPJCI_NUMERO_CNBF"]));
            }
        // Le jumeau eteint : les memes fichiers, aucun greffe allume.
        var eteint = Echange(Configuration(("Echanges:Rpva:DossierReception", reception)));
        Exiger(!eteint.EstActif(Greffe) && await TourAsync(eteint, catalogue) == "" && Directory.GetFiles(reception).Length == recus.Count, "éteint par défaut : sans Echanges:Rpva:Greffes, aucun fichier n'est pris");
        var charges = await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
        var journal = await JournalAsync(b);
        Exiger(charges.StartsWith("recevoir,integrer", StringComparison.Ordinal) && Directory.GetFiles(reception).Length == 0,
            $"{recus.Count} fichiers pris et intégrés par le planificateur ({charges}){(journal.Count == 0 ? "" : " ; journal : " + string.Join(" | ", journal.Select(j => j.Split('\n')[0]).Distinct().Take(4)))}");

        foreach (var f in FamilleRpva.Toutes)
        {
            var (justes, ecarts) = (0, new List<string>());
            var tires = recus.Where(x => x.F == f).Select(x => x.V2).ToList();
            foreach (var v2 in tires)
            {
                var v3 = (await Lire(b.Greffe, $"SELECT * FROM {VueV2(f)} WHERE {PrefixeV2(f)}NOM_FICHIER_ORIGINE = @n", ("@n", v2[PrefixeV2(f) + "NOM_FICHIER_ORIGINE"]))).SingleOrDefault();
                var differents = v3 is null ? ["absente"] : Colonnes[f.CodeEdi].Where(c => !Memes(v2[PrefixeV2(f) + c], v3[PrefixeV2(f) + c])).Select(c => c == "FLUX" ? "FLUX " + PremierEcart((byte[])v2[PrefixeV2(f) + c]!, v3[PrefixeV2(f) + c] as byte[]) : c).ToList();
                if (v3 is not null && f == FamilleRpva.Enrolement) differents.AddRange(await EcartsDemandeAsync(b, (int)v2["RPJCE_ID_DMND"]!, (int)v3["RPJCE_ID_DMND"]!, (int)v3["RPJCE_ID_RPJCE"]!));
                if (v3 is not null && f == FamilleRpva.Renvoi) differents.AddRange(await EcartsNoteAsync(b, v2));
                if (differents.Count == 0) justes++;
                else ecarts.Add($"{v2[CleV2(f)]} ({string.Join(", ", differents)})");
            }
            Exiger(tires.Count == Tirage && justes >= tires.Count * 0.9, $"{f.CodeEdi} : {justes}/{tires.Count} demandes tirées au sort intégrées comme RIG v2{(ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecarts))}");
        }

        // --- B. Les reponses : la V3 et les classes de RIG v2 sur les memes lignes.
        var temoin = Path.Combine(racine, "tests", "EchangesCheck", "binverif", "oracle-rpva") + Path.DirectorySeparatorChar;
        var (construit, sortieConstruction) = await Lancer("dotnet", "build", Path.Combine(racine, "tests", "EchangesCheck", "OracleV2", "OracleRpva.proj"), "--nologo", "-v:q", $"-p:OutputPath={temoin}", $"-p:SourcesV2={sourcesV2}");
        Exiger(construit == 0, "témoin : les classes de RIG v2 qui écrivent les réponses se compilent telles quelles (net48)" + (construit == 0 ? "" : " : " + string.Join(" | ", sortieConstruction.Split('\n').Where(l => l.Contains("error")).Take(2))));
        if (construit != 0) return;
        await Lire(b.Greffe, string.Concat(FamilleRpva.Toutes.Select(f => $"DELETE FROM {VueV2(f)};")) + "UPDATE pcol.AppelAffaire SET NoteAudience = NULL;");
        var traitees = new List<(FamilleRpva F, int Id)>();
        foreach (var f in FamilleRpva.Toutes)
        {
            var ids = (await Tirer(f, $"{PrefixeV2(f)}ETAT_TRAITEMENT_RIG IN ('A', 'R')")).Select(l => (int)l[CleV2(f)]!).ToList();
            // Les refus sont rares : les dix derniers de RIG v2 s'ajoutent au tirage.
            ids.AddRange((await Lire(b.Rig, $"SELECT TOP (10) {CleV2(f)} i FROM {TableV2(f)} WHERE {PrefixeV2(f)}ETAT_TRAITEMENT_RIG = 'R' ORDER BY {CleV2(f)} DESC")).Select(l => (int)l["i"]!).Except(ids).ToList());
            await Copier(b, $"SELECT * FROM dbo.{TableV2(f)} WHERE {CleV2(f)} IN ({string.Join(",", ids)})", VueV2(f));
            await Lire(b.Greffe, $"UPDATE {VueV2(f)} SET {PrefixeV2(f)}ETAT = '2'");
            traitees.AddRange(ids.Select(i => (f, i)));
        }
        var le = new DateTime(2026, 12, 23, 18, 30, 15);
        var reglages = new ReglagesRpva(destinataire, "BANC", Schemas, new Dictionary<string, GreffeInfogreffe> { [Greffe] = new(client, abonne, Greffe) });
        var fichiers = await AvocatsRpva.RepondreAsync(b.Commune, commune.OuvrirAsync, b.Greffe, Greffe, reglages, sortie, () => le, default);
        // Un envoi porte le numero V3 du depot ; RIG v2 et ce banc, celui d'avant.
        var numeros = (await Lire(b.Greffe, "SELECT Id, NumeroDossier FROM edi.DepotDemat")).ToDictionary(l => (int)l["Id"]!, l => (int)l["NumeroDossier"]!);
        var flux = (await Lire(b.Commune, "SELECT Id, CodeEdi, RigId, Flux, Etat FROM edi.FluxSortant")).ToDictionary(l => (string)l["CodeEdi"]! + "-" + numeros[(int)l["RigId"]!]);
        // Le chrono d'une inscription compte les envois de l'enrolement de meme numero (defaut de RIG v2, repris).
        string Chrono(FamilleRpva f, int id) => f == FamilleRpva.Inscription && fichiers.Any(x => x.Nom?.Contains("TCRENRP", StringComparison.Ordinal) == true && numeros[x.IdDemat] == id) ? "2" : "1";
        Directory.CreateDirectory(Path.Combine(b.Dossier, "v2"));
        var liste = Path.Combine(b.Dossier, "liste.txt");
        await File.WriteAllLinesAsync(liste, traitees.Select(t => $"{t.F.CodeEdi};{t.Id};{Chrono(t.F, t.Id)};{le:s}"));
        var (codeTemoin, sortieTemoin) = await Lancer(temoin + "OracleRpva.exe", "Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True", Path.Combine(b.Dossier, "v2"), client + abonne, destinataire, liste);
        Exiger(codeTemoin == 0, "témoin : les réponses de RIG v2 sont écrites" + (codeTemoin == 0 ? "" : " : " + sortieTemoin.Split('\n')[0]));
        foreach (var f in FamilleRpva.Toutes)
        {
            var (justes, ecarts, refuses) = (0, new List<string>(), 0);
            var siennes = traitees.Where(t => t.F == f).ToList();
            foreach (var (_, id) in siennes)
            {
                var attendu = Path.Combine(b.Dossier, "v2", $"{f.CodeEdi}-{id}.xml");
                var obtenu = flux.GetValueOrDefault(f.CodeEdi + "-" + id)?["Flux"] as byte[];
                var fichier = fichiers.Single(x => x.IdFlux == (int)flux[f.CodeEdi + "-" + id]["Id"]!);
                if (!File.Exists(attendu)) { if (obtenu is null && fichier.Erreur is not null) { justes++; refuses++; } else ecarts.Add($"{id} (RIG v2 refuse, la V3 répond)"); continue; }
                var octets = await File.ReadAllBytesAsync(attendu);
                if (obtenu is not null && octets.AsSpan().SequenceEqual(obtenu) && (fichier.Chemin is null || File.ReadAllBytes(fichier.Chemin).AsSpan().SequenceEqual(octets))) justes++;
                else ecarts.Add($"{id} ({PremierEcart(octets, obtenu)})");
            }
            Exiger(siennes.Count >= Tirage && justes == siennes.Count,
                $"{f.CodeEdi} : {justes}/{siennes.Count} réponses octet pour octet celles du code de RIG v2 ({refuses} impossibles des deux côtés, {fichiers.Count(x => x.Nom?.Contains("T" + f.TypeReponse + "P", StringComparison.Ordinal) == true)} fichiers déposés, aucun envoyé){(ecarts.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecarts.Take(6)))}");
        }
        var invalides = fichiers.Where(x => x.Erreur?.StartsWith("Erreur de parsing", StringComparison.Ordinal) == true).ToList();
        Console.WriteLine($"INFO  : réponses que le schéma de la plateforme refuse : {invalides.Count}{(invalides.Count == 0 ? "" : " ; " + invalides[0].Erreur!.Split('\n')[0])}");

        // --- C. Ce que RIG v2 a vraiment envoye.
        var envoyees = await Lire(edi, """
            SELECT x.FLUSOR_CODE_EDI c, x.FLUSOR_RIG_ID i, x.FLUSOR_FLUX f, x.FLUSOR_DATE_CREATION d, x.FLUSOR_REFERENCE r FROM FLUX_SORTANT x
            WHERE x.FLUSOR_CODE_GREFFE = @g AND x.FLUSOR_CODE_EDI IN ('DEMAT_RPJC_ENR', 'DEMAT_RPJC_INS', 'DEMAT_RPJC_REN', 'DEMAT_RPJC_CNC') AND x.FLUSOR_FLUX IS NOT NULL AND x.FLUSOR_ETAT = 2
            """, ("@g", Greffe));
        var (reels, ecartsReels) = (0, new List<string>());
        foreach (var e in envoyees)
        {
            var f = FamilleRpva.Toutes.Single(x => x.CodeEdi == (string)e["c"]!);
            var (id, octets) = ((int)e["i"]!, (byte[])e["f"]!);
            await Lire(b.Greffe, $"DELETE FROM {VueV2(f)} WHERE {CleV2(f)} = @i", ("@i", id));
            await Copier(b, $"SELECT * FROM dbo.{TableV2(f)} WHERE {CleV2(f)} = {id}", VueV2(f));
            // L'affaire d'un enrolement venait d'etre creee : son seul appel etait le premier, les suivants (renvois) sont arrives apres la reponse.
            if (f == FamilleRpva.Enrolement) await Lire(b.Greffe, "DELETE a FROM pcol.AppelAffaire AS a JOIN jeu.EnrolementRecuV2 AS r ON r.RPJCE_ID_INSTN = a.IdInstance WHERE r.RPJCE_ID_RPJCE = @i AND a.NumeroOrdre > 1", ("@i", id));
            var chrono = MessagesExtelia.Valeur(MessagesExtelia.Lire(octets).DocumentElement, "reponseGreffe/numeroEnvoi");
            var (doc, reference) = await AvocatsRpva.ComposerAsync(b.Greffe, Greffe, f, (int)(await Lire(b.Greffe, $"SELECT Id FROM {f.Table} WHERE NumeroDossier = @i", ("@i", id)))[0]["Id"]!, reglages.Greffes[Greffe], reglages, (DateTime)e["d"]!, chrono == "" ? 0 : int.Parse(chrono, CultureInfo.InvariantCulture), default);
            if (MessagesExtelia.Ecrire(doc).AsSpan().SequenceEqual(octets) && reference == (string)e["r"]!) reels++;
            else ecartsReels.Add($"{e["c"]} {id} ({(MessagesExtelia.Ecrire(doc).AsSpan().SequenceEqual(octets) ? "référence" : PremierEcart(octets, MessagesExtelia.Ecrire(doc)))})");
        }
        Exiger(envoyees.Count >= 30 && reels >= envoyees.Count * 0.9, $"{reels}/{envoyees.Count} réponses identiques aux octets que RIG v2 a envoyés (archive des échanges){(ecartsReels.Count == 0 ? "" : " ; écarts : " + string.Join(" ; ", ecartsReels))}");

        await AccusesEtRefusAsync(b, echange, catalogue, reception, client + abonne, fichiers, Exiger);
    }

    /// <summary>Le fichier de la plateforme refait autour du flux garde par RIG v2 : l'en-tete, et pour un zip des pieces fabriquees.</summary>
    // Une famille sous les noms de RIG v2 : sa table, sa cle, le prefixe de ses colonnes, et la vue du jeu qui les rend.
    private static string TableV2(FamilleRpva f) => RigV3.Serveur.Import.DepotsDemat.De(f.Table)!.V2;
    private static string CleV2(FamilleRpva f) => RigV3.Serveur.Import.DepotsDemat.De(f.Table)!.CleV2;
    private static string PrefixeV2(FamilleRpva f) => CleV2(f)[..(CleV2(f).IndexOf('_') + 1)];
    private static string VueV2(FamilleRpva f) => LiensDuJeu.CibleDe("v2." + TableV2(f));

    private static byte[] Fichier(FamilleRpva f, byte[] flux, string destinataire, string? sauf = null)
    {
        var doc = new XmlDocument();
        doc.AppendChild(doc.CreateXmlDeclaration("1.0", "UTF-8", ""));
        var racine = doc.CreateElement(f.Racine);
        doc.AppendChild(racine);
        MessagesExtelia.Ajouter(racine, "version", f.Zip ? "V2011.01" : "V2007.01");
        MessagesExtelia.Ajouter(racine, "emetteur", "00120001");
        MessagesExtelia.Ajouter(racine, "destinataire", destinataire);
        MessagesExtelia.Ajouter(racine, "dateHeureGenerationXml", new DateTime(2026, 12, 23, 9, 0, 0));
        // Le flux tel quel, en texte : ImportNode reecrirait « <x></x> » en « <x /> ».
        var entete = Encoding.UTF8.GetString(MessagesExtelia.Ecrire(doc));
        var fin = entete.LastIndexOf("</", StringComparison.Ordinal);
        var xml = Encoding.UTF8.GetBytes(entete[..fin] + Encoding.UTF8.GetString(flux).TrimStart('\uFEFF') + entete[fin..]);
        var noeud = MessagesExtelia.Lire(flux).DocumentElement!;
        if (!f.Zip) return xml;
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            void Ajouter(string nom, byte[] octets) { using var s = zip.CreateEntry(nom).Open(); s.Write(octets); }
            Ajouter($"C{destinataire[..4]}A{destinataire[4..]}L000001D20261223H090000TXMLTCS001PRPJC.xml", xml);
            foreach (var nom in noeud.SelectNodes(".//fichierPieceJointe")!.Cast<XmlNode>().Select(n => n.InnerText).Distinct().Where(n => n != sauf)) Ajouter(nom, Encoding.ASCII.GetBytes("%PDF-1.4 " + nom));
        }
        return ms.ToArray();
    }

    /// <summary>La demande d'un enrolement et ce qui l'accompagne (l'encaissement « RPVA » : l'agent en ajoute d'autres des semaines apres), sans les identifiants, les numeros ni les instants, ni ce que le greffe change ensuite.</summary>
    private static async Task<List<string>> EcartsDemandeAsync(Banc b, int v2, int v3, int demat)
    {
        static string Sql(string s) => $"""
            SELECT d.DMND_CODE_PROSS, d.DMND_NOM, CONVERT(int, d.DMND_ARRIVEE_SAISIE) saisie, CONVERT(int, d.DMND_EN_COURS) cours, a.AFFRE_LIBELLE, a.AFFRE_ID_UTLST_CREATION, r.ARRV_MODE_ARRIVEE, CONVERT(int, r.ARRV_PAIEMENT_JOINT) joint, IIF(r.ARRV_NUM_ARRIVEE LIKE 'A%', 1, 0) arrivee,
                   (SELECT CONCAT(COUNT(*), '|', MAX(CONVERT(decimal(19, 2), ENCMT_MONTANT)), '|', MAX(ENCMT_DESIGNATION_PAYEUR), '|', MAX(ENCMT_MODE_PAIEMENT), '|', MAX(ENCMT_COMMENTAIRE), '|', MAX(ENCMT_EXT_SOURCE), '|', MAX(ENCMT_EXT_ID), '|', CONVERT(varchar(19), MAX(ENCMT_EXT_DATE), 126))
                    FROM {s}ENCAISSEMENT WHERE ENCMT_ID_ARRV = d.DMND_ID_ARRV AND ENCMT_EXT_SOURCE = 'RPVA') encaissement,
                   (SELECT CONCAT(COUNT(*), '|', SUM(CONVERT(decimal(19, 2), VENTI_MONTANT))) FROM {s}VENTILATION WHERE VENTI_ID_ENCMT IN (SELECT ENCMT_ID_ENCMT FROM {s}ENCAISSEMENT WHERE ENCMT_ID_ARRV = d.DMND_ID_ARRV AND ENCMT_EXT_SOURCE = 'RPVA')) ventilation,
                   (SELECT TOP (1) CONCAT(LRPGN_ID_UTLST, '|', LRPGN_ETAT_DEMANDE_SORTIE) FROM {s}LIGNE_RAPP_GENE WHERE LRPGN_ID_DMND = d.DMND_ID_DMND AND LRPGN_NUM_LIGNE = 1) rapport,
                   (SELECT TOP (1) DSSDM_VALEUR_SEQUENCEUR FROM {s}DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = d.DMND_ID_DMND AND DSSDM_CODE_SEQUENCEUR = '2I') enrolement
            FROM {s}DEMANDE d JOIN {s}AFFAIRE a ON a.AFFRE_ID_AFFRE = d.DMND_ID_AFFRE LEFT JOIN {s}ARRIVEE r ON r.ARRV_ID_ARRV = d.DMND_ID_ARRV WHERE d.DMND_ID_DMND = @d
            """;
        var (a, o) = ((await Lire(b.Rig, Sql("dbo."), ("@d", v2))).SingleOrDefault(), (await Lire(b.Greffe, LiensDuJeu.SurLesVues(Sql("v2.")), ("@d", v3))).SingleOrDefault());
        if (a is null || o is null) return [a is null ? "demande effacée de RIG_DEV" : "demande absente"];
        var ecarts = a.Keys.Where(k => k != "enrolement" && !Memes(a[k], o[k])).ToList();
        if ((string?)o["enrolement"] != demat.ToString(CultureInfo.InvariantCulture)) ecarts.Add("dossier 2I");
        return ecarts;
    }

    /// <summary>La note posee par la V3 est dans celle que RIG v2 a laissee sur le meme appel d'affaire.</summary>
    private static async Task<List<string>> EcartsNoteAsync(Banc b, Dictionary<string, object?> v2)
    {
        var posees = await Lire(b.Greffe, "SELECT Id, NoteAudience FROM pcol.AppelAffaire WHERE NoteAudience IS NOT NULL AND IdInstance = (SELECT TOP (1) INSTN_ID_INSTN FROM jeu.InstanceV2 WHERE INSTN_NUM_ROLE = @r)", ("@r", v2["RPJCR_NUMERO_AFFAIRE"]));
        var gardees = await Lire(b.Rig, "SELECT APPAF_ID_APPAF i, APPAF_NOTE_AUDIENCE n FROM APPEL_AFFAIRE WHERE APPAF_ID_INSTN = (SELECT TOP (1) INSTN_ID_INSTN FROM INSTANCE WHERE INSTN_NUM_ROLE = @r) AND APPAF_NOTE_AUDIENCE LIKE '%Demande de renvoi infogreffe%'", ("@r", v2["RPJCR_NUMERO_AFFAIRE"]));
        if (posees.Count == 0) return gardees.Count == 0 ? [] : ["note d'audience absente"];
        return posees.All(p => ((string)p["NoteAudience"]!).Split("\r\nDemande de renvoi").All(n => gardees.Any(x => Equals(x["i"], p["Id"]) && ((string)x["n"]!).Contains(n, StringComparison.Ordinal)))) ? [] : ["note d'audience"];
    }

    private static async Task AccusesEtRefusAsync(Banc b, EchangeAvocats echange, CatalogueGreffes catalogue, string reception, string greffe, IReadOnlyList<FichierRpva> fichiers, Action<bool, string> exiger)
    {
        // Les accuses : traite sans erreur (TC -> 4) et rejete (RT -> 9, motif), sur deux renvois envoyes.
        var renvois = fichiers.Where(f => f.Chemin is not null && f.Nom!.Contains("TCRRENP", StringComparison.Ordinal)).Take(2).ToList();
        static string Accuse(string racine, string fichier, string etat, string corps = "") => $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><{racine}><nomFichierRecu>{fichier}</nomFichierRecu><dateHeureFichierRecu>2026-12-23T19:00:00</dateHeureFichierRecu>{(etat == "" ? "" : $"<etatTraitementFichier>{etat}</etatTraitementFichier>")}{corps}</{racine}>";
        string Nom(int n, string type, string ext = "xml") => $"C{greffe[..4]}A{greffe[4..]}L{n:D6}D20261223H190000T{type}PRPJC.{ext}";
        await File.WriteAllTextAsync(Path.Combine(reception, Nom(1, "ARFIC")), Accuse("FW_ARFIC", renvois[0].Nom!, ""));
        await File.WriteAllTextAsync(Path.Combine(reception, Nom(2, "CTFIC")), Accuse("FW_CTFIC", renvois[0].Nom!, "TC"));
        await File.WriteAllTextAsync(Path.Combine(reception, Nom(3, "CTFIC")), Accuse("FW_CTFIC", renvois[1].Nom!, "RT",
            "<fichierEnErreur><nomFichier>f.xml</nomFichier><indexEnErreur><erreur><codeErreur>E1</codeErreur><libelleErreur>Un</libelleErreur></erreur><erreur><codeErreur>E2</codeErreur><libelleErreur>Deux</libelleErreur></erreur></indexEnErreur></fichierEnErreur>"));
        await File.WriteAllTextAsync(Path.Combine(reception, Nom(4, "CTFIC")), Accuse("FW_CTFIC", Nom(999, "CRREN"), "TC"));
        await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
        async Task<string> Etat(int id) => (await Lire(b.Greffe, "SELECT CONCAT(RPJCR_ETAT, '|', RPJCR_MOTIF_REJET_EXTELIA_CT, '|', CONVERT(varchar(19), RPJCR_DATE_RECEPTION_EXTELIA_CT, 126)) e FROM jeu.RenvoiRecuV2 WHERE RPJCR_ID_RPJCR = @i", ("@i", id)))[0]["e"] as string ?? "";
        var (valide, rejete) = (await Etat(renvois[0].IdDemat), await Etat(renvois[1].IdDemat));
        exiger(valide == "4||2026-12-23T19:00:00" && rejete == "9|f.xml : E1 - Un; E2 - Deux|2026-12-23T19:00:00", $"comptes rendus : accepté -> état 4, rejeté -> état 9 et son motif ({valide} ; {rejete})");
        exiger((await JournalAsync(b)).Any(j => j.Contains("n'a pas été préparé par la V3", StringComparison.Ordinal)), "un accusé d'un fichier inconnu est dit au journal, rien n'est changé");

        // Les refus d'un enrolement et leurs jumeaux : avocat inconnu, piece absente du zip, XML hors schema, deja recu.
        var modele = (await Lire(b.Rig, "SELECT TOP (1) RPJCE_FLUX f, RPJCE_CNBF_DEMANDE c FROM DEMAT_RPJC_ENR WHERE RPJCE_ETAT_TRAITEMENT_RIG = 'A' ORDER BY RPJCE_ID_RPJCE DESC"))[0];
        var texte = Encoding.UTF8.GetString((byte[])modele["f"]!);
        async Task<(int Demandes, string Journal)> Deposer(int n, byte[] contenu)
        {
            var (avant, deja) = ((int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM jeu.DemandeV2"))[0]["n"]!, (await JournalAsync(b)).Count);
            await File.WriteAllBytesAsync(Path.Combine(reception, Nom(n, "DEENR", "zip")), contenu);
            await TourAsync(echange, catalogue, EchangeJudiciaire.ChargeRecevoir, EchangeJudiciaire.ChargeIntegrer);
            return ((int)(await Lire(b.Greffe, "SELECT COUNT(*) n FROM jeu.DemandeV2"))[0]["n"]! - avant, string.Join(" ", (await JournalAsync(b)).Skip(deja)));
        }
        var bon = Fichier(FamilleRpva.Enrolement, Encoding.UTF8.GetBytes(texte), greffe);
        await Lire(b.Greffe, "INSERT INTO jeu.AvocatNommeV2 (MNDTR_ID_MNDTR, MNDTR_ABREGE, MNDTR_ACTIF, MNDTR_NUMERO_CNBF, MNDTR_NOM) SELECT 99999999, 'BANC', 1, @c, 'BANC'", ("@c", modele["c"]));
        var accepte = await Deposer(11, bon);
        exiger(accepte == (1, ""), $"un enrôlement d'un avocat connu crée une demande ({accepte})");
        var deuxFois = await Deposer(11, bon);
        exiger(deuxFois == (0, ""), $"le même fichier reçu deux fois n'en crée pas une seconde ({deuxFois})");
        var inconnu = await Deposer(12, Fichier(FamilleRpva.Enrolement, Encoding.UTF8.GetBytes(texte.Replace($"<cnbfAvocatDemande>{modele["c"]}<", "<cnbfAvocatDemande>999999<")), greffe));
        exiger(inconnu.Demandes == 0 && inconnu.Journal.Contains("le mandataire de cnbf 999999 n'existe pas", StringComparison.Ordinal), "un avocat inconnu : aucune demande, le journal dit de le créer puis de réintégrer");
        var piece = MessagesExtelia.Lire((byte[])modele["f"]!).SelectSingleNode("//fichierPieceJointe")!.InnerText;
        var sansPiece = await Deposer(13, Fichier(FamilleRpva.Enrolement, Encoding.UTF8.GetBytes(texte), greffe, piece));
        exiger(sansPiece.Demandes == 0 && sansPiece.Journal.Contains("Impossible de trouver dans le zip la pièce jointe", StringComparison.Ordinal), "une pièce citée et absente du zip : le fichier est rejeté en entier");
        var horsSchema = await Deposer(14, Fichier(FamilleRpva.Enrolement, Encoding.UTF8.GetBytes(texte.Replace("codeNatureContentieux", "codeInvente")), greffe));
        exiger(horsSchema.Demandes == 0 && horsSchema.Journal.Contains("Erreur de parsing du xml technique", StringComparison.Ordinal), "un XML hors du schéma de la plateforme : rejeté");
        exiger(Directory.GetFiles(Path.Combine(reception, DematControlePieces.DossierRejetes)).Length == 2 && Directory.GetFiles(reception).Length == 0, "les deux fichiers rejetés sont rangés à part, le dossier de réception est vide");
    }
}
