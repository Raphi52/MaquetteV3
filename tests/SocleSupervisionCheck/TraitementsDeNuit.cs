using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

// LES TRAITEMENTS DE NUIT (lot 7 du plan-30d57fd7, 25/12/2026 ; Serveur/Socle/Exploitation) rejoues sur de VRAIS JOURS de RIG_DEV (lecture seule), dans des bases jetables :
//   A. la facturation de nuit : la nuit du 19/03/2026 (les 266 factures et les remises du 18/03), et chaque journee que RIG v2 a passee par COMPTABILISATION.cls en 2024 et 2026 ;
//   B. les editions en lot : la journee du 19/03/2026, file par file et lot par lot, a l'heure ou RIG v2 les a fermes ;
//   C. les exercices manquants : les dossiers que RIG v2 a completes, et la recherche de RIG v2 jouee telle quelle ;
//   D. eteint par defaut, horaire, coupure au milieu puis reprise sans doublon, publication dans l'etat de la supervision.
// Chaque section remet les donnees dans l'etat d'AVANT le passage de RIG v2 (ses marques effacees), joue la V3, et compare a ce que RIG v2 a ecrit.
internal static class BancDeNuit
{
    private const string Greffe = "3801";
    private const string RigDev = "Server=SQL-DEV\\DEV;Database=RIG_DEV;Integrated Security=True;TrustServerCertificate=True;Application Name=RigV3.BancDeNuit";

    /// <summary>Les bases d'une section et l'horloge du serveur ; <see cref="Passer"/> est un tour du planificateur.</summary>
    private sealed class Monde(SqlConnection rig, BaseJetable commune, BaseJetable greffe) : IAsyncDisposable
    {
        public SqlConnection Rig => rig;
        public string Commune => commune.Connexion;
        public string Base => greffe.Connexion;
        public HorlogeBanc Horloge { get; } = new();

        public static async Task<Monde> CreerAsync(SqlConnection rig, string migrations, string nom)
        {
            var m = new Monde(rig, await BaseJetable.CreerAsync("Nuit" + nom + "C"), await BaseJetable.CreerAsync("Nuit" + nom + "G"));
            await Migrateur.AppliquerAsync(m.Commune, migrations);
            await Migrateur.AppliquerAsync(m.Base, migrations);
            await LiensDuJeu.SuspendreAsync(m.Base);
            await m.Sql(m.Base, """
                IF SCHEMA_ID('v2') IS NULL EXEC ('CREATE SCHEMA v2');
                INSERT INTO soc.Service (CodeGreffe, Abrege, Nom) VALUES ('3801', 'EDI', 'EDI');
                INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
                SELECT v.Id, v.Compte, v.Nom, '', LEFT(v.Nom, 3), '', '3801', s.Id, 0 FROM (VALUES (217, 'amiservice', 'AMISERVICE'), (149, 'banc.agent', 'BANC')) AS v (Id, Compte, Nom) CROSS JOIN soc.Service AS s;
                """);
            await m.Sql(m.Commune, """
                INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
                VALUES ('3801', 'Greffe du banc', @s, 'RIG_BANC', @b, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
                """, ("@s", new SqlConnectionStringBuilder(m.Base).DataSource), ("@b", greffe_(m)));
            return m;
            static string greffe_(Monde x) => new SqlConnectionStringBuilder(x.Base).InitialCatalog;
        }

        public async Task<List<object?[]>> Lire(string chaine, string sql, params (string, object?)[] p)
        {
            await using var cn = new SqlConnection(chaine);
            await cn.OpenAsync();
            return await LireSur(cn, sql, p);
        }

        public Task Sql(string chaine, string sql, params (string, object?)[] p) => Lire(chaine, sql, p);

        public async Task<int> Compte(string sql) => Convert.ToInt32((await Lire(Base, sql))[0][0], CultureInfo.InvariantCulture);

        /// <summary>Le resultat d'un SELECT de RIG_DEV dans une table de la base du greffe ; absente, elle est creee aux types lus.</summary>
        public async Task<int> Copier(string table, string sql)
        {
            var lignes = new DataTable();
            await using (var cmd = new SqlCommand(sql, rig) { CommandTimeout = 600 })
            await using (var r = await cmd.ExecuteReaderAsync()) lignes.Load(r);
            static string Type(Type t) => t == typeof(int) ? "int" : t == typeof(short) ? "smallint" : t == typeof(bool) ? "bit" : t == typeof(DateTime) ? "datetime" : t == typeof(byte[]) ? "varbinary(max)"
                : t == typeof(byte) ? "tinyint" : t == typeof(long) ? "bigint" : t == typeof(decimal) ? "decimal(19, 4)" : t == typeof(double) ? "float" : t == typeof(Guid) ? "uniqueidentifier" : "varchar(max)";
            if ((await Lire(Base, "SELECT OBJECT_ID(@t)", ("@t", table)))[0][0] is null)
                await Sql(Base, $"CREATE TABLE {table} ({string.Join(", ", lignes.Columns.Cast<DataColumn>().Select(c => $"[{c.ColumnName}] {Type(c.DataType)} NULL"))})");
            using var copie = new SqlBulkCopy(Base, SqlBulkCopyOptions.KeepIdentity | (table.StartsWith("jeu.", StringComparison.Ordinal) ? SqlBulkCopyOptions.FireTriggers : 0)) { DestinationTableName = table, BulkCopyTimeout = 600 };
            foreach (DataColumn c in lignes.Columns) copie.ColumnMappings.Add(c.ColumnName, c.ColumnName);
            await copie.WriteToServerAsync(lignes);
            return lignes.Rows.Count;
        }

        /// <summary>Une table V2 passee au modele neuf, sous ses noms neufs (sa carte de l'import : ModeleNeuf).</summary>
        public async Task<int> CopierNeuf(string tableV2, string filtre)
        {
            var carte = ModeleNeuf.DeV2(tableV2)!;
            var presentes = (await LireSur(rig, "SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@t)", ("@t", "dbo." + tableV2))).Select(l => (string)l[0]!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // Les valeurs que l'import range (un oui/non absent devient « non », l'usage d'une banque), pas les valeurs brutes : la colonne neuve peut refuser NULL.
            var valeurs = carte.Colonnes.Where(c => presentes.Contains(c.V2)).Select(c => $"{carte.Conversions.GetValueOrDefault(c.V2)?.Sql(c.V2) ?? c.V2} AS [{c.V3}]")
                .Concat(carte.Complements.Select(c => $"{c.Conversion!.Sql(c.V2)} AS [{c.V3}]"));
            return await Copier($"{carte.Schema}.{carte.V3}", $"SELECT {string.Join(", ", valeurs)} FROM dbo.{tableV2} {carte.Jointure} WHERE {filtre}");
        }

        /// <summary>GREFFE_PARAMETRE de RIG v2 dans soc.ParametreGreffe, une colonne par ligne.</summary>
        public async Task ParametresAsync(params (string Colonne, object Valeur)[] forces)
        {
            await using var cmd = new SqlCommand("SELECT TOP (1) * FROM dbo.GREFFE_PARAMETRE", rig);
            var valeurs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            await using (var r = await cmd.ExecuteReaderAsync())
                if (await r.ReadAsync()) for (var i = 0; i < r.FieldCount; i++) if (r.GetName(i).StartsWith("GRPAR_COMPTA", StringComparison.Ordinal) || r.GetName(i).StartsWith("GRPAR_COMPTE", StringComparison.Ordinal)) valeurs[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            foreach (var (c, v) in forces) valeurs[c] = v;
            foreach (var (c, v) in valeurs)
                await Sql(Base, "INSERT INTO soc.ParametreGreffe (Colonne, TypeV2, Valeur) VALUES (@c, @t, @v)", ("@c", c), ("@t", v is bool ? "bit" : "varchar"), ("@v", v));
        }

        public SocleDeNuit Socle(params (string, string?)[] cles)
        {
            var authentification = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs());
            authentification.Remove("Data Source");
            var c = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>(cles.Select(x => new KeyValuePair<string, string?>(x.Item1, x.Item2)))
                { [CatalogueGreffes.CleAuthentification] = authentification.ConnectionString }).Build();
            var b = new BaseRig(Commune);
            return new SocleDeNuit(new CatalogueGreffes(b, c), b, new JournalErreurs(b, NullLogger<JournalErreurs>.Instance), new ReglagesSupervision(), new DistributeurNumeros(), c, Horloge);
        }

        /// <summary>Un tour du planificateur a l'heure de Paris <paramref name="local"/> : les periodes dues, puis chacune traitee.</summary>
        public async Task<IReadOnlyList<string>> Passer(TraitementDeNuit t, SocleDeNuit socle, DateTime local)
        {
            Horloge.Fixe = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeZoneInfo.FindSystemTimeZoneById(HorlogeBanc.FuseauParis)), TimeSpan.Zero);
            var dues = await t.ChargesDuesAsync((await socle.Catalogue.LireAsync(Greffe))!, Horloge.GetUtcNow().UtcDateTime, default);
            foreach (var d in dues) await t.TraiterAsync(new ElementFile(0, t.Nom, Greffe, d, 0), default);
            return dues;
        }

        public async Task<string> Journal() => string.Join(" | ", (await Lire(Commune, "SELECT Message FROM soc.ErreurTechnique ORDER BY Id")).Select(l => (string)l[0]!));

        /// <summary>(essais, fini, erreurs, bilan) du dernier passage.</summary>
        public async Task<(int Essais, bool Fini, int Erreurs, string Bilan)> Passage(string traitement)
        {
            var l = (await Lire(Commune, "SELECT TOP (1) Essais, FinLe, NombreErreurs, Bilan FROM soc.PassageTraitement WHERE Traitement = @t ORDER BY Id DESC", ("@t", traitement)))[0];
            return ((int)l[0]!, l[1] is not null, (int)l[2]!, l[3] as string ?? "");
        }

        public async ValueTask DisposeAsync() { await commune.DisposeAsync(); await greffe.DisposeAsync(); }
    }

    private static async Task<List<object?[]>> LireSur(SqlConnection cn, string sql, params (string, object?)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 600 };
        foreach (var (n, v) in p) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        await using var r = await cmd.ExecuteReaderAsync();
        var lignes = new List<object?[]>();
        while (await r.ReadAsync())
        {
            var l = new object?[r.FieldCount];
            for (var i = 0; i < l.Length; i++) l[i] = r.IsDBNull(i) ? null : r.GetValue(i);
            lignes.Add(l);
        }
        return lignes;
    }

    private static string Cle(object?[] l) => string.Join(" ; ", l.Select(v => v switch
    {
        null => "", decimal d => d.ToString("0.00", CultureInfo.InvariantCulture), DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), string s => s.Trim(),
        _ => Convert.ToString(v, CultureInfo.InvariantCulture),
    }));

    /// <summary>Ce qui est d'un seul cote, au plus trois exemples ; vide : identiques.</summary>
    private static (int Ecarts, string Dit) Ecarts(IEnumerable<string> v2, IEnumerable<string> v3)
    {
        var (a, b) = (v2.ToList(), v3.ToList());
        var seulV2 = new List<string>(a);
        foreach (var x in b) seulV2.Remove(x);
        var seulV3 = new List<string>(b);
        foreach (var x in a) seulV3.Remove(x);
        var n = seulV2.Count + seulV3.Count;
        return (n, n == 0 ? "" : $" ; RIG v2 seul : {string.Join(" / ", seulV2.Take(3))} ; V3 seule : {string.Join(" / ", seulV3.Take(3))}");
    }

    /// <summary>Les matins de proces-verbaux rejoues : des comptes annuels, puis des beneficiaires effectifs (le chef a trouve ces derniers jamais compares, 25/12/2026).</summary>
    private static readonly DateTime[] MatinsDePv = [new(2026, 3, 12), new(2025, 11, 20)];

    public static async Task JouerAsync(string racine, Action<bool, string> exiger, string? seul = null, DateTime? jour = null)
    {
        Console.WriteLine("--- Traitements de nuit (lot 7 du plan-30d57fd7), rejoues sur de vrais jours de RIG_DEV");
        await using var rig = new SqlConnection(RigDev);
        try { await rig.OpenAsync(); }
        catch (SqlException e) { exiger(false, "traitements de nuit : RIG_DEV injoignable, rien n'est compare (" + e.Message.Split('\n')[0].Trim() + ")"); return; }
        var migrations = Path.Combine(racine, "Base", "migrations");
        if (seul is null or "facturation") await FacturationAsync(rig, migrations, jour ?? new DateTime(2026, 3, 19), (ok, quoi) => exiger(ok, "facturation de nuit : " + quoi));
        if (seul is null or "journees") await JourneesVb6Async(rig, migrations, (ok, quoi) => exiger(ok, "facturation de nuit : " + quoi));
        if (seul is null or "editions") await EditionsAsync(rig, migrations, (ok, quoi) => exiger(ok, "éditions en lot : " + quoi));
        if (seul is null or "pv")
            foreach (var matin in jour is { } j ? [j] : MatinsDePv)
                await PvAsync(rig, migrations, matin, (ok, quoi) => exiger(ok, $"PV de non-dépôt du {matin:dd/MM/yyyy} : {quoi}"));
        if (seul is null or "infogreffe") await InfogreffeAsync(rig, migrations, (ok, quoi) => exiger(ok, "surveillances d'Infogreffe : " + quoi));
        if (seul == "indicateurs") await IndicateursAsync(rig, (ok, quoi) => exiger(ok, "indicateurs des surveillances : " + quoi));
        if (seul is null or "exercices") await ExercicesAsync(rig, migrations, (ok, quoi) => exiger(ok, "exercices manquants : " + quoi));
    }

    /// <summary>Un vrai matin : les injonctions dont RIG v2 a dresse le proces-verbal de non-depot ce jour-la, sans leur proces-verbal, repassent par la V3 (12/03/2026 : 50, comptes annuels ;
    /// 20/11/2025 : 76, beneficiaires effectifs). Un autre jour : « --nuit pv 20260226 ».</summary>
    private static async Task PvAsync(SqlConnection rig, string migrations, DateTime jour, Action<bool, string> exiger)
    {
        string d8 = jour.ToString("yyyyMMdd", CultureInfo.InvariantCulture), lendemain = jour.AddDays(1).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var Demandes = $"SELECT DMND_ID_DMND FROM dbo.DEMANDE WHERE DMND_CODE_PROSS = 'PV_NON_DEPOT' AND DMND_DATE_CREATION >= '{d8}' AND DMND_DATE_CREATION < '{lendemain}'";
        var Instances = "SELECT i.INSTN_ID_INSTN FROM dbo.INSTANCE i JOIN dbo.DEMANDE d ON d.DMND_LES_NUMEROS = i.INSTN_NUM_ROLE WHERE d.DMND_ID_DMND IN (" + Demandes + ")";
        // Les voisines : toute injonction a date limite depuis 2025, avec ou sans proces-verbal ; elles ne doivent sortir que si RIG v2 les sort.
        const string Voisines = "SELECT EVNPR_ID_INSTN FROM dbo.EVENEMENT_PROCEDURE WHERE EVNPR_CODE_EVE_PRO = 'INJLIMITE' AND EVNPR_DATE_MAXI >= '20250101'";
        var ids = (await LireSur(rig, Instances)).Select(l => (int)l[0]!).Distinct().Order().ToList();
        var filtre = $"IN ({string.Join(",", ids)})";
        await using var m = await Monde.CreerAsync(rig, migrations, "Pv");
        foreach (var t in new[] { "CEP_ARTICLE", "DEMAT_CFEC_PARAMETRAGE", "JUGE", "MANDATAIRE", "CODE_EVENEMENT_RCS" })
            if (LiensDuJeu.CibleDe("v2." + t) == "v2." + t && ModeleNeuf.DeV2(t) is null) await m.Copier("v2." + t, $"SELECT * FROM dbo.{t}");
        await m.Copier("jeu.TypeEvenementV2", "SELECT * FROM dbo.CODE_EVE_PRO");
        await m.Copier("jeu.LotV2", "SELECT * FROM dbo.LOT");
        await m.Copier("jeu.ParametreEditionV2", "SELECT * FROM dbo.PARAMETRE_EDITION");
        foreach (var t in new[] { "MAQUETTE", "CEP_EDITION" }) await m.Copier(LiensDuJeu.CibleDe("v2." + t), $"SELECT * FROM dbo.{t}");
        foreach (var t in new[] { "DECISION_JUDICIAIRE", "INSTANCE_JUGE", "VOIE_RECOURS" }) await m.Copier("v2." + t, $"SELECT TOP (0) * FROM dbo.{t}");
        await m.Copier("jeu.InstanceV2", $"SELECT * FROM dbo.INSTANCE WHERE INSTN_ID_INSTN IN ({Voisines}) OR INSTN_ID_INSTN {filtre}");
        await m.Copier("jeu.EvenementV2", $"SELECT * FROM dbo.EVENEMENT_PROCEDURE WHERE (EVNPR_ID_INSTN IN ({Voisines}) OR EVNPR_ID_INSTN {filtre}) AND NOT (EVNPR_ID_INSTN {filtre} AND (EVNPR_CODE_EVE_PRO = 'PVNON' OR ISNULL(EVNPR_DATE, 0) = '{d8}'))");
        await m.Copier("jeu.PartieNommeeV2", $"SELECT * FROM dbo.PARTIE WHERE PRT_ID_INSTN {filtre}");
        const string Toutes = "RLCRC_ID_INSTN IN (" + Voisines + ")";
        await m.CopierNeuf("RELANCE_RCS", Toutes);
        await m.CopierNeuf("DILIGENCE_RCS", $"DLGRC_ID_DLGRC IN (SELECT RLCRC_ID_DLGRC FROM dbo.RELANCE_RCS WHERE {Toutes})");
        await m.CopierNeuf("EXERCICE", $"EXRCC_ID_DLGRC IN (SELECT RLCRC_ID_DLGRC FROM dbo.RELANCE_RCS WHERE {Toutes})");
        await m.CopierNeuf("ACTION_RCS", $"ACTRC_ID_ACTRC IN (SELECT DLGRC_ID_ACTRC FROM dbo.DILIGENCE_RCS JOIN dbo.RELANCE_RCS ON RLCRC_ID_DLGRC = DLGRC_ID_DLGRC WHERE {Toutes})");
        await m.Copier("rcs.Dossier", $"SELECT DSSRC_ID_DSRCS Id, 'Rcs' Genre, DSSRC_TYPE_RCS TypeRcs, DSSRC_NUM_GESTION NumeroGestion FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS IN (SELECT EXRCC_ID_DSRCS FROM dbo.EXERCICE WHERE EXRCC_ID_DLGRC IN (SELECT RLCRC_ID_DLGRC FROM dbo.RELANCE_RCS WHERE {Toutes})) OR DSSRC_ID_DSRCS IN (SELECT ACTRC_ID_DSRCS FROM dbo.ACTION_RCS JOIN dbo.DILIGENCE_RCS ON DLGRC_ID_ACTRC = ACTRC_ID_ACTRC JOIN dbo.RELANCE_RCS ON RLCRC_ID_DLGRC = DLGRC_ID_DLGRC WHERE {Toutes})");
        var socle = m.Socle(("Exploitation:PvNonDepot:Greffes", Greffe));
        var traitement = new PvNonDepot(socle);
        // Les depots en cours des voisines, qui suspendent leur proces-verbal.
        await m.Copier("jeu.DemandeV2", $"SELECT * FROM dbo.DEMANDE WHERE DMND_CODE_PROSS IN ('DCA', 'DCADEMAT') AND DMND_ETAT_DEMANDE IN ('Q', 'W', 'I', 'N') AND DMND_ID_DSRCS IN (SELECT EXRCC_ID_DSRCS FROM dbo.EXERCICE JOIN dbo.RELANCE_RCS ON RLCRC_ID_DLGRC = EXRCC_ID_DLGRC WHERE {Toutes} AND NOT RLCRC_ID_INSTN {filtre})");
        // Les voisines que la recherche de RIG v2, jouee telle quelle a cette heure sur RIG_DEV, sort aussi : leur date limite ou leur depot ont change depuis mars.
        Console.WriteLine(RigV3.Bancs.SourcesV2.DuDossier);
        var sources = Path.Combine(RigV3.Bancs.SourcesV2.Dossier, "Edi", "DLL", "EdiMetier", "EdiPvNonDepot", "EdiPvNonDepot");
        var aussi = new HashSet<int>();
        foreach (var fichier in new[] { "EdiPvNonDepotDCASortant.cs", "EdiPvNonDepotDBESortant.cs", "EdiPvNonDepotSurveillancesSortant.cs" })
        {
            var source = await File.ReadAllTextAsync(Path.Combine(sources, fichier));
            var debut = source.IndexOf("string sql = @\"", StringComparison.Ordinal) + 15;
            var requete = source[debut..source.IndexOf("\";", debut, StringComparison.Ordinal)].Replace("{0}", "'INJLIMITE'", StringComparison.Ordinal).Replace("{1}", "'PVNON'", StringComparison.Ordinal).Replace("GETDATE()", $"'{d8} 07:15'", StringComparison.Ordinal);
            foreach (var l in await LireSur(rig, $"SELECT DISTINCT q.INSTN_ID_INSTN FROM ({requete}\n) AS q WHERE q.INSTN_ID_INSTN IN ({Voisines})")) aussi.Add((int)l[0]!);
        }

        await m.Sql(m.Base, $"INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut) VALUES ('DMD', {jour.Year}, 'LAQC', 2, 'D', '', 5, 1), ('ARRD', {jour.Year}, 'LAQC', 2, 'A', '', 5, 1)");

        // --- La veille : ces injonctions n'ont ni proces-verbal, ni note, ni depot arrive depuis ; la moitie des gestes est coupee, puis reprise.
        await m.Sql(m.Base, $"UPDATE jeu.InstanceV2 SET INSTN_NOTE_AUDIENCE = NULL WHERE INSTN_ID_INSTN {filtre}; UPDATE rcs.Exercice SET EstDepose = 0 WHERE IdDiligence IN (SELECT IdDiligence FROM rcs.Relance WHERE IdInstance {filtre}); UPDATE rcs.Diligence SET EtatDiligence = 1 WHERE Id IN (SELECT IdDiligence FROM rcs.Relance WHERE IdInstance {filtre})");
        var enCours = await m.Compte("SELECT COUNT(*) FROM rcs.Demande");
        exiger((await m.Passer(traitement, socle, jour.AddMinutes(420))).Count == 0, "avant 07:15, heure du greffe, rien n'est dû");
        // Une contrainte, pas un declencheur : la V3 reprend le numero de l'edition par OUTPUT, ce que SQL Server refuse sous un declencheur.
        var vingtieme = await m.Compte("SELECT CONVERT(int, ISNULL(last_value, 0)) + 20 FROM sys.identity_columns WHERE object_id = OBJECT_ID('edi.Edition')");
        await m.Sql(m.Base, $"ALTER TABLE edi.Edition WITH NOCHECK ADD CONSTRAINT CoupureDuBanc CHECK (Id <= {vingtieme})");
        await m.Passer(traitement, socle, jour.AddMinutes(435));
        var coupes = await m.Compte("SELECT COUNT(*) FROM jeu.EvenementV2 WHERE EVNPR_CODE_EVE_PRO = 'PVNON' AND EVNPR_DATE = '" + d8 + "'");
        exiger(!(await m.Passage(traitement.Nom)).Fini && coupes == 20 && await m.Compte("SELECT COUNT(*) FROM rcs.Demande") == enCours + 20, $"coupé à la 21e édition : le passage reste à finir, {coupes} procès-verbaux entiers restent, le 21e n'a rien laissé");
        await m.Sql(m.Base, "ALTER TABLE edi.Edition DROP CONSTRAINT CoupureDuBanc");
        await m.Passer(traitement, socle, jour.AddMinutes(465));
        var fini = await m.Passage(traitement.Nom);
        exiger(fini is { Fini: true, Erreurs: 0 }, $"repris une demi-heure après : fini, sans erreur{(fini.Erreurs == 0 ? "" : " (" + await m.Journal() + ")")}");

        // --- La recherche : ceux de RIG v2, plus ce que sa propre requete sort encore aujourd'hui a cette heure ; rien d'autre.
        var dresses = (await m.Lire(m.Base, "SELECT EVNPR_ID_INSTN FROM jeu.EvenementV2 WHERE EVNPR_CODE_EVE_PRO = 'PVNON' AND EVNPR_DATE = '" + d8 + "'")).Select(l => (int)l[0]!).ToHashSet();
        var injonctions = await m.Compte("SELECT COUNT(DISTINCT EVNPR_ID_INSTN) FROM jeu.EvenementV2 WHERE EVNPR_CODE_EVE_PRO = 'INJLIMITE'");
        exiger(dresses.SetEquals(ids.Concat(aussi)), $"parmi {injonctions} injonctions, {dresses.Count} procès-verbaux : les {ids.Count} de RIG v2 ce matin-là, et {aussi.Count} que sa requête rejouée sort aussi");
        await m.Sql(m.Base, $"DELETE FROM jeu.EvenementV2 WHERE NOT EVNPR_ID_INSTN {filtre}; DELETE FROM jeu.InstanceV2 WHERE NOT INSTN_ID_INSTN {filtre}");
        // --- Comparaison, instance par instance.
        var Evenements = "SELECT i.INSTN_NUM_ROLE, e.EVNPR_NUM_ORDRE, e.EVNPR_CODE_EVE_PRO, e.EVNPR_DATE, e.EVNPR_DATE_MAXI, e.EVNPR_TEXTE, e.EVNPR_TYPE_EVE_PRO, e.EVNPR_SURVENU, e.EVNPR_AVEC_PIECE_NUMERISE, e.EVNPR_TEXTE_CONVOC FROM {0}EVENEMENT_PROCEDURE e JOIN {0}INSTANCE i ON i.INSTN_ID_INSTN = e.EVNPR_ID_INSTN WHERE {1} e.EVNPR_CODE_EVE_PRO = 'PVNON' AND e.EVNPR_DATE = '" + d8 + "'";
        async Task Comparer(string quoi, string requete, int mini)
        {
            var v2 = (await LireSur(rig, string.Format(CultureInfo.InvariantCulture, requete, "dbo.", $"INSTN_ID_INSTN {filtre} AND"))).Select(Cle).ToList();
            var v3 = (await m.Lire(m.Base, LiensDuJeu.SurLesVues(string.Format(CultureInfo.InvariantCulture, requete, "v2.", "")))).Select(Cle).ToList();
            var (n, dit) = Ecarts(v2, v3);
            exiger(v2.Count >= mini && n == 0, $"{quoi} : {v2.Count} de RIG v2, {v3.Count} de la V3, {n} écart{(dit.Length > 1500 ? dit[..1500] : dit)}");
        }
        await Comparer("l'évènement (rang, code, date, texte, type, survenu)", Evenements, ids.Count);
        // Ce qui arrive ensuite au dossier ajoute sa ligne a la note (« Dépôt des comptes du 13/02/2026 », « Déclaration des bénéficiaires du 30/01/2026 ») : 7 notes sur 76 le 20/11/2025, 13 sur 72 le
        // 11/12/2025. La note se compare telle qu'elle etait ce matin-la, sa premiere ligne ; celle de la V3 n'en a qu'une.
        const string NoteDuMatin = "LEFT(INSTN_NOTE_AUDIENCE, ISNULL(NULLIF(CHARINDEX(CHAR(13) + CHAR(10), INSTN_NOTE_AUDIENCE), 0) - 1, 8000))";
        exiger(await m.Compte("SELECT COUNT(*) FROM jeu.InstanceV2 WHERE INSTN_NOTE_AUDIENCE LIKE '%' + CHAR(10) + '%'") == 0, "la note de la V3 n'a que la phrase du procès-verbal");
        await Comparer("la note d'audience", "SELECT INSTN_NUM_ROLE, " + NoteDuMatin + " FROM {0}INSTANCE i WHERE {1} EXISTS (SELECT 1 FROM {0}EVENEMENT_PROCEDURE e WHERE e.EVNPR_ID_INSTN = i.INSTN_ID_INSTN AND e.EVNPR_CODE_EVE_PRO = 'PVNON' AND e.EVNPR_DATE = '" + d8 + "')", ids.Count);
        const string SurLesDemandes = " FROM {0}DEMANDE d JOIN {0}INSTANCE i ON i.INSTN_NUM_ROLE = d.DMND_LES_NUMEROS";
        await Comparer("la demande (processus, état, nom, numéros, affaire)", "SELECT DMND_CODE_PROSS, DMND_ETAT_DEMANDE, DMND_NOM, DMND_NUM_INDICATIF, DMND_LES_NUMEROS, DMND_ID_AFFRE, DMND_EN_COURS" + SurLesDemandes + " WHERE {1} DMND_CODE_PROSS = 'PV_NON_DEPOT'", ids.Count);
        await Comparer("les éditions (document, modèle, file, papier, exemplaires, source ; sauf 2026OP00227, retouchée par un développeur le 22/11/2026)", "SELECT i.INSTN_NUM_ROLE, DMNED_CODE_MAQUETTE, DMNED_LIBELLE_DOCUMENT, DMNED_LOT, DMNED_CODE_PROCESSUS, DMNED_TYPE_GENERATION, DMNED_TYPE_PAPIER, DMNED_NOMBRE_EXEMPLAIRE, DMNED_CODE_ENTITE_SOURCE, DMNED_MEDIA, DMNED_IMPRESSION" + SurLesDemandes + " JOIN {0}DEMANDE_EDITION x ON x.DMNED_ID_DMND = d.DMND_ID_DMND WHERE {1} DMND_CODE_PROSS = 'PV_NON_DEPOT' AND x.DMNED_DATE_CREATION < '" + lendemain + "' AND d.DMND_NUM_INDICATIF <> '2026OP00227'", ids.Count - 1);
        exiger(await m.Compte("SELECT COUNT(*) FROM fac.Facture") == 0 && await m.Compte("SELECT COUNT(*) FROM fac.LigneFacture") == 0, "aucune facture, comme les 4 063 procès-verbaux de RIG_DEV");
        exiger((await m.Passer(traitement, socle, jour.AddMinutes(540))).Count == 0, "le passage fini n'est plus dû du jour");
    }

    /// <summary>Les comptes de RIG v2 du 24/03/2026 a 12:35 (NATURE_DILIGENCE_INDICATEURS) : la requete de comptage que la V3 construit pour chaque nature, jouee a la meme heure sur RIG_DEV entier.</summary>
    private static async Task IndicateursAsync(SqlConnection rig, Action<bool, string> exiger)
    {
        var parametres = await LireSur(rig, "SELECT RTRIM(NADIP_NATURE_DILIGENCE), NADIP_CODE_PROCESSUS, NADIP_TYPE_PARAM, NADIP_CODE_PARAM, NADIP_NUM_ORDRE, NADIP_VALEUR_PARAM FROM dbo.NATURE_DILIGENCE_PARAM ORDER BY NADIP_ID_NADIP");
        var gestions = (await LireSur(rig, "SELECT RTRIM(R_NATUREDILI_VALEUR), RTRIM(NDILGEST_TYPE_GESTION) FROM dbo.NATURE_DILIGENCE LEFT JOIN dbo.NATURE_DILIGENCE_GESTION ON NDILGEST_ID_NDILGEST = R_NATUREDILI_ID_NDILGEST")).ToDictionary(l => (string)l[0]!, l => (string?)l[1]);
        var attendus = await LireSur(rig, "SELECT RTRIM(NDILIND_NATURE_DILIGENCE), NDILIND_NB_DOSSIERS_A_RELANCER, NDILIND_NB_DOSSIERS_A_ENJOINDRE, NDILIND_DATEHEURE FROM dbo.NATURE_DILIGENCE_INDICATEURS WHERE NDILIND_IFG_DATASET IS NULL ORDER BY 1");
        var dits = new List<string>();
        foreach (var l in attendus)
        {
            var (code, quand) = ((string)l[0]!, (DateTime)l[3]!);
            var nature = new RechercheSurveillancesV2.Nature(code, gestions.GetValueOrDefault(code), [.. parametres.Where(p => (string)p[0]! == code)
                .Select(p => new RechercheSurveillancesV2.Parametre(p[1] as string, p[2] as string, (string)p[3]!, p[4] is null ? null : Convert.ToInt32(p[4], CultureInfo.InvariantCulture), p[5] as string ?? ""))]);
            foreach (var (processus, attendu) in new[] { (RechercheSurveillancesV2.Relance, l[1]), (RechercheSurveillancesV2.Injonction, l[2]) })
            {
                if (attendu is null) continue;
                var criteres = RechercheSurveillancesV2.CriteresParDefaut(nature, processus, quand.Date, 1_000_000, code == "SRCAP" ? quand.Date.AddYears(-4) : null);
                var sql = RechercheSurveillancesV2.Sql(nature, criteres, processus, processus == RechercheSurveillancesV2.Relance, quand, []);
                var compte = sql is null ? null : (await LireSur(rig, "WITH " + System.Text.RegularExpressions.Regex.Replace(sql.Value.Comptage, @"getdate\(\s*\)", $"CONVERT(datetime, '{quand:yyyyMMdd HH:mm:ss}')", System.Text.RegularExpressions.RegexOptions.IgnoreCase)))[0][0];
                dits.Add($"{code} {processus} {attendu}/{compte}");
            }
        }
        // Les dossiers de RIG_DEV ont bouge depuis mars (radiations, depots, relances) : seule une nature intacte se juge au dossier pres ; les autres sont dites, jamais annoncees justes.
        exiger(dits.Contains("SAGREM RSURV 9/9"), "SAGREM, les 9 dossiers a relancer que RIG v2 a comptes");
        Console.WriteLine("INFO  : comptes de RIG v2 le 24/03/2026 / requete de la V3 sur les donnees d'aujourd'hui : " + string.Join(" ; ", dits));
    }

    /// <summary>
    /// Le matin du 24/03/2026 rejoue (lot 20 du plan-30d57fd7) : les cinq jeux qu'Infogreffe a rendus ce jour-la, gardes par RIG v2 (NDILIND_IFG_DATARECORDS), servis par une doublure locale.
    /// Les diligences que RIG v2 a closes par ce passage depuis le 28/10/2025 sont remises en cours : la V3 doit refaire les memes clotures, et ne toucher a aucune des autres.
    /// </summary>
    private static async Task InfogreffeAsync(SqlConnection rig, string migrations, Action<bool, string> exiger)
    {
        const string Cinq = "('SADIRPM', 'SDEADPM', 'SDEADBE', 'SDENODI', 'SFORMDIR')";
        var jour = new DateTime(2026, 3, 24);
        var jeux = (await LireSur(rig, $"SELECT RTRIM(NDILIND_NATURE_DILIGENCE), NDILIND_IFG_DATARECORDS, NDILIND_NB_DOSSIERS_A_RELANCER, NDILIND_NB_DOSSIERS_A_ENJOINDRE, NDILIND_DATE_LAST_RELANCE FROM dbo.NATURE_DILIGENCE_INDICATEURS WHERE NDILIND_NATURE_DILIGENCE IN {Cinq} ORDER BY 1"))
            .ToDictionary(l => (string)l[0]!, l => (Json: (string)l[1]!, Relancer: (int?)l[2], Enjoindre: (int?)l[3], Derniere: (DateTime?)l[4]), StringComparer.Ordinal);
        await using var m = await Monde.CreerAsync(rig, migrations, "Ifg");
        await LireSur(rig, "CREATE TABLE #sirens (Siren varchar(20) COLLATE DATABASE_DEFAULT)");
        await LireSur(rig, "INSERT INTO #sirens SELECT DISTINCT RTRIM(value) FROM (" + string.Join(" UNION ALL ", jeux.Keys.Select((_, i) => $"SELECT JSON_VALUE(value, '$.fields.siren') AS value FROM OPENJSON(@j{i})")) + ") AS x WHERE value IS NOT NULL",
            [.. jeux.Values.Select((j, i) => ($"@j{i}", (object?)j.Json))]);
        await LireSur(rig, $"SELECT DSSRC_ID_DSRCS AS Id INTO #dossiers FROM dbo.DOSSIER_RCS WHERE RTRIM(DSSRC_SIREN) IN (SELECT Siren FROM #sirens) UNION SELECT ACTRC_ID_DSRCS FROM dbo.ACTION_RCS JOIN dbo.DILIGENCE_RCS ON DLGRC_ID_ACTRC = ACTRC_ID_ACTRC WHERE DLGRC_NATURE_DILIGENCE IN {Cinq} UNION SELECT DLGEX_ID_DSRCS FROM dbo.DILIGENCE_RCS_EXCLUE WHERE DLGEX_NATURE_DILIGENCE IN {Cinq}");
        await m.Copier("rcs.NatureDiligence", "SELECT R_NATUREDILI_VALEUR Code, R_NATUREDILI_UTILISABLE_SAISIE EstActif, NDILGEST_TYPE_GESTION GestionDiligence, NDILGRP_CODE GroupeDiligence FROM dbo.NATURE_DILIGENCE LEFT JOIN dbo.NATURE_DILIGENCE_GESTION ON NDILGEST_ID_NDILGEST = R_NATUREDILI_ID_NDILGEST LEFT JOIN dbo.NATURE_DILIGENCE_GROUPE ON NDILGRP_ID_NDILGRP = R_NATUREDILI_ID_NDILGRP");
        await m.Copier("rcs.ReglageDiligence", $"SELECT NADIP_ID_NADIP Id, 'Nature' Niveau, RTRIM(NADIP_NATURE_DILIGENCE) NatureDiligence, NADIP_CODE_PROCESSUS CodeProcessus, NADIP_TYPE_PARAM TypeParametre, NADIP_CODE_PARAM Nom, NADIP_NUM_ORDRE Ordre, ISNULL(NADIP_VALEUR_PARAM, '') Valeur FROM dbo.NATURE_DILIGENCE_PARAM WHERE NADIP_NATURE_DILIGENCE IN {Cinq}");
        foreach (var t in new[] { "Solution", "MotifCloture", "TypeMention" }) await m.CopierNeuf(ModeleNeuf.DeV3(t)!.V2, "1 = 1");
        // Le numero de gestion d'un dossier porte aussi son genre.
        var dossier = ModeleNeuf.DeV3("Dossier")!;
        await m.Copier("rcs.Dossier", $"SELECT 'Rcs' AS Genre, {string.Join(", ", dossier.Colonnes.Where(c => c.V3 is "Id" or "Siren" or "TypeRcs" or "NumeroGestion" or "DateRadiation" or "DateImmatriculation" or "ProcedureCollective").Select(c => $"{c.V2} AS {c.V3}"))} FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS IN (SELECT Id FROM #dossiers)");
        // Un inscrit se pose sur l'entreprise de son dossier (Communs/LiensDuJeu.cs).
        await m.Sql(m.Base, """
            UPDATE rcs.Dossier SET IdIdentite = Id;
            SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) SELECT Id, N'Morale' FROM rcs.Dossier; SET IDENTITY_INSERT rcs.Personne OFF;
            SET IDENTITY_INSERT rcs.Identite ON; INSERT INTO rcs.Identite (Id, IdPersonne, EstCourante) SELECT Id, Id, 1 FROM rcs.Dossier; SET IDENTITY_INSERT rcs.Identite OFF;
            """);
        await LiensDuJeu.SuspendreAsync(m.Base);
        await m.Copier("jeu.InscritMoral", "SELECT INSPM_ID_INSPM AS IdInscrit, INSPM_ID_DSRCS AS IdDossier, INSPM_DENOMINATION_USAGE AS Denomination, INSPM_EXPIRATION_PM AS DateExpiration FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS IN (SELECT Id FROM #dossiers)");
        await Choisies("ProcedureCollective", "Id", "IdDossier", "Solution", "MotifCloture");
        await Choisies("Mention", "Id", "IdDossier", "TypeMention", "EstDiffusable");
        await m.CopierNeuf("DILIGENCE_RCS", $"DLGRC_NATURE_DILIGENCE IN {Cinq}");
        await m.CopierNeuf("RELANCE_RCS", $"RLCRC_ID_DLGRC IN (SELECT DLGRC_ID_DLGRC FROM dbo.DILIGENCE_RCS WHERE DLGRC_NATURE_DILIGENCE IN {Cinq})");
        await m.CopierNeuf("ACTION_RCS", $"ACTRC_ID_ACTRC IN (SELECT DLGRC_ID_ACTRC FROM dbo.DILIGENCE_RCS WHERE DLGRC_NATURE_DILIGENCE IN {Cinq})");
        await m.CopierNeuf("DILIGENCE_RCS_EXCLUE", $"DLGEX_NATURE_DILIGENCE IN {Cinq}");
        await m.Copier("jeu.DemandeV2", "SELECT * FROM dbo.DEMANDE WHERE DMND_ETAT_DEMANDE IN ('Q', 'W', 'I', 'N') AND DMND_ID_DSRCS IN (SELECT Id FROM #dossiers)");

        // --- Avant les passages de RIG v2 : ses clotures de SDEADPM (a la seconde du passage) sont defaites, leurs relances de nouveau a facturer.
        await m.Sql(m.Base, "SELECT Id INTO dbo.ClosesParV2 FROM rcs.Diligence WHERE NatureDiligence = 'SDEADPM' AND EtatDiligence = '9'; SELECT Id, EstFacturee INTO dbo.RelancesDeV2 FROM rcs.Relance");
        await m.Sql(m.Base, "UPDATE rcs.Relance SET EstFacturee = 0 WHERE IdDiligence IN (SELECT Id FROM dbo.ClosesParV2); UPDATE rcs.Diligence SET EtatDiligence = '1', DateRegularisation = NULL WHERE Id IN (SELECT Id FROM dbo.ClosesParV2)");
        // Les seules colonnes que la recherche lit ; une autre, obligatoire, est posee vide.
        async Task Choisies(string table, params string[] colonnes)
        {
            var carte = ModeleNeuf.DeV3(table)!;
            var vides = (await m.Lire(m.Base, "SELECT c.name, TYPE_NAME(c.system_type_id) FROM sys.columns AS c WHERE c.object_id = OBJECT_ID(@t) AND c.is_nullable = 0 AND c.default_object_id = 0 AND c.is_computed = 0", ("@t", $"{carte.Schema}.{table}")))
                .Where(l => !colonnes.Contains((string)l[0]!)).Select(l => ((string)l[1]!).Contains("char", StringComparison.Ordinal) ? $"'' AS {l[0]}" : $"0 AS {l[0]}");
            await m.Copier($"{carte.Schema}.{table}", $"SELECT {string.Join(", ", colonnes.Select(c => $"{carte.Colonnes.First(x => x.V3 == c).V2} AS {c}").Concat(vides))} FROM dbo.{carte.V2} WHERE {carte.Colonnes.First(c => c.V3 == "IdDossier").V2} IN (SELECT Id FROM #dossiers)");
        }
        const string EtatDuGreffe = "SELECT (SELECT COUNT(*) FROM rcs.Diligence WHERE EtatDiligence = '1') * 1000 + (SELECT COUNT(*) FROM rcs.DiligenceExclue) * 10 + (SELECT COUNT(*) FROM rcs.IndicateurNatureDiligence)";
        var depart = await m.Compte(EtatDuGreffe);

        // --- La doublure d'Infogreffe : elle rend le jeu de la nature que le filtre designe.
        var (reponses, adresses, statut) = (jeux.ToDictionary(j => j.Key, j => j.Value.Json, StringComparer.Ordinal), new List<string>(), 200);
        using var ecoute = new System.Net.HttpListener();
        var prise = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        prise.Start();
        var port = ((System.Net.IPEndPoint)prise.LocalEndpoint).Port;
        prise.Stop();
        ecoute.Prefixes.Add($"http://127.0.0.1:{port}/");
        ecoute.Start();
        var service = Task.Run(async () =>
        {
            while (true)
            {
                System.Net.HttpListenerContext appel;
                try { appel = await ecoute.GetContextAsync(); } catch (Exception e) when (e is System.Net.HttpListenerException or ObjectDisposedException) { return; }
                var q = appel.Request.QueryString["q"] ?? "";
                lock (adresses) adresses.Add(appel.Request.Url!.AbsolutePath + " " + appel.Request.QueryString["dataset"] + " " + appel.Request.QueryString["format"] + " " + q);
                var nature = q.Contains("cp_attendu", StringComparison.Ordinal) ? "SADIRPM" : q.Contains("dirigeant = ", StringComparison.Ordinal) ? "SDEADPM" : q.Contains("be = ", StringComparison.Ordinal) ? "SDEADBE" : q.Contains("denomination_attendue", StringComparison.Ordinal) ? "SDENODI" : "SFORMDIR";
                var octets = System.Text.Encoding.UTF8.GetBytes(appel.Request.QueryString["apikey"] == "cle du banc" ? reponses[nature] : "{\"error\": \"API key is not valid\"}");
                appel.Response.StatusCode = appel.Request.QueryString["apikey"] == "cle du banc" ? statut : 401;
                await appel.Response.OutputStream.WriteAsync(octets);
                appel.Response.Close();
            }
        });
        SocleDeNuit Socle(string? greffes, string cle) => m.Socle(("Exploitation:IndicateursInfogreffe:Greffes", greffes), ("Exploitation:IndicateursInfogreffe:Adresse", $"http://127.0.0.1:{port}/api/records/1.0/search/?dataset={{dataset}}"), ("Exploitation:IndicateursInfogreffe:3801:Cle", cle));
        async Task<IReadOnlyList<string>> Matin(int jours, string? greffes = Greffe, string cle = "cle du banc", int minutes = 525)
        {
            var s = Socle(greffes, cle);
            return await m.Passer(new IndicateursInfogreffe(s), s, jour.AddDays(jours).AddMinutes(minutes));
        }

        exiger((await Matin(0, null)).Count == 0 && adresses.Count == 0, "éteint par défaut : rien n'est dû, rien n'est appelé");
        exiger((await Matin(0, minutes: 524)).Count == 0, "avant 08:45, heure du greffe, rien n'est dû");
        await Matin(-1, cle: "fausse cle");
        var refus = await m.Passage(IndicateursInfogreffe.NomTraitement);
        exiger(refus.Erreurs == 5 && await m.Compte(EtatDuGreffe) == depart && !(await m.Journal()).Contains("fausse cle", StringComparison.Ordinal), $"clé refusée : {refus.Erreurs} erreurs dites, rien n'est changé, la clé n'est pas au journal");
        adresses.Clear();

        await Matin(0);
        var fait = await m.Passage(IndicateursInfogreffe.NomTraitement);
        exiger(fait is { Fini: true, Erreurs: 0 }, "le matin du 24/03/2026 est fini, sans erreur : " + fait.Bilan + (fait.Fini ? "" : await m.Journal()));
        exiger(adresses.Count == 5 && adresses.All(a => a.StartsWith("/api/records/1.0/download/ p", StringComparison.Ordinal) && a.Contains(" json ", StringComparison.Ordinal) && a.EndsWith(" AND (numero_greffe = 3801)", StringComparison.Ordinal)), "cinq téléchargements, un par nature, au filtre de RIG v2 : " + string.Join(" | ", adresses));

        // --- Les clotures. Un dossier clos par RIG v2 un matin d'avant et signale de nouveau le 24/03 n'est pas a clore ce matin-la : le jeu le dit.
        var signales = System.Text.Json.JsonDocument.Parse(jeux["SDEADPM"].Json).RootElement.EnumerateArray().Select(e => e.GetProperty("fields").GetProperty("siren").GetString()!).ToHashSet(StringComparer.Ordinal);
        var closes = await m.Lire(m.Base, "SELECT RTRIM(d.Siren), g.EtatDiligence, g.DateRegularisation FROM dbo.ClosesParV2 AS c JOIN rcs.Diligence AS g ON g.Id = c.Id JOIN rcs.Action AS a ON a.Id = g.IdActionRcs JOIN rcs.Dossier AS d ON d.Id = a.IdDossier");
        var revenus = closes.Count(l => signales.Contains((string)l[0]!));
        var refaites = closes.Count(l => (string)l[1]! == "9" && l[2] is DateTime d && d.Date == jour);
        exiger(closes.Count >= 50 && refaites == closes.Count - revenus && revenus <= 5, $"{refaites} des {closes.Count} diligences que RIG v2 a closes sont closes par la V3 ; {revenus} dont le dossier est de nouveau signalé restent en cours");
        var autres = await m.Compte("SELECT COUNT(*) FROM rcs.Diligence WHERE NatureDiligence IN ('SDEADPM', 'SDEADBE') AND EtatDiligence = '1' AND Id NOT IN (SELECT Id FROM dbo.ClosesParV2)");
        var encore = Convert.ToInt32((await LireSur(rig, "SELECT COUNT(*) FROM dbo.DILIGENCE_RCS WHERE DLGRC_NATURE_DILIGENCE = 'SDEADPM' AND DLGRC_ETAT_DILIGENCE = '1'"))[0][0], CultureInfo.InvariantCulture);
        exiger(encore > 500 && autres == encore, $"{autres} des {encore} diligences que RIG v2 a laissées en cours le restent");
        exiger(await m.Compte("SELECT COUNT(*) FROM rcs.Relance AS r JOIN dbo.RelancesDeV2 AS v ON v.Id = r.Id JOIN rcs.Diligence AS g ON g.Id = r.IdDiligence WHERE r.EstFacturee <> v.EstFacturee AND g.EtatDiligence = '9'") == 0, "leurs relances closes au paiement comme RIG v2 les a laissées");
        exiger(await m.Compte("SELECT COUNT(*) FROM rcs.DiligenceExclue") == 2, "les 2 exclusions, dont Infogreffe dit toujours la même chose, restent");

        // --- Les comptes et le jeu garde.
        var dits = new List<string>();
        var justes = 0;
        foreach (var l in await m.Lire(m.Base, "SELECT NatureDiligence, NombreARelancer, NombreAEnjoindre, NombreARadier, DerniereRelanceLe, DonneesInfogreffe FROM rcs.IndicateurNatureDiligence ORDER BY 1"))
        {
            var v = jeux[(string)l[0]!];
            dits.Add($"{l[0]} {l[1]}/{l[2]} (RIG v2 {v.Relancer}/{v.Enjoindre})");
            if (l[1] is int a && l[2] is int b && Math.Abs(a - v.Relancer!.Value) <= v.Relancer.Value * 0.03 && Math.Abs(b - v.Enjoindre!.Value) <= v.Enjoindre.Value * 0.03 && l[3] is null && Equals(l[4], v.Derniere) && (string)l[5]! == v.Json) justes++;
        }
        exiger(justes == 5, $"{justes}/5 surveillances : jeu gardé, dernière relance égale, dossiers à relancer et à enjoindre à 3 % près de RIG v2 (les dossiers ont bougé depuis mars) : " + string.Join(" ; ", dits));

        // --- Le lendemain : le meme jeu ne change rien ; une valeur nouvelle retire l'exclusion ; un jeu sans dossier du greffe ne clot rien.
        var apres = await m.Compte(EtatDuGreffe);
        await Matin(1);
        exiger((await m.Passage(IndicateursInfogreffe.NomTraitement)).Fini && await m.Compte(EtatDuGreffe) == apres, "le même jeu le lendemain : rien n'est clos ni retiré de plus");
        await m.Sql(m.Base, "UPDATE TOP (1) rcs.DiligenceExclue SET ValeurAttendue = 'autre forme'");
        foreach (var n in new[] { "SDEADPM", "SDEADBE", "SADIRPM", "SDENODI" }) reponses[n] = "[]";
        await Matin(2);
        var vide = await m.Passage(IndicateursInfogreffe.NomTraitement);
        exiger(await m.Compte("SELECT COUNT(*) FROM rcs.DiligenceExclue") == 1, "Infogreffe signale autre chose que ce qui a été exclu : l'exclusion tombe, l'autre reste");
        exiger(vide.Erreurs == 4 && await m.Compte(EtatDuGreffe) == apres - 10, $"un jeu vide ne clôt rien : {vide.Erreurs} natures laissées et dites");
        ecoute.Stop();
        await service;
    }

    // ================================================================================================= A. LA FACTURATION DE NUIT

    /// <summary>Les tables de la comptabilite, vides ou entieres ; les compteurs repris juste avant les pieces a refaire.</summary>
    private static async Task ComptabiliteAsync(Monde m)
    {
        foreach (var t in new[] { "COMPTA_COMPTE", "COMPTA_JOURNAL", "COMPTA_EXERCICE", "COMPTA_COMPTEUR", "BANQUE", "MODE_PAIEMENT" }) await m.CopierNeuf(t, "1 = 1");
        await m.Sql(m.Base, "UPDATE fac.CompteurPiece SET DernierNumero = 100");
    }

    private const string LignesEcrites = "SELECT CLECR_CODE_JOURNAL, CLECR_CODE_EXERCICE, CLECR_NUMERO_COMPTE, CONVERT(decimal(19, 2), CLECR_DEBIT), CONVERT(decimal(19, 2), CLECR_CREDIT), CLECR_MODIFIABLE, {0} FROM {1}COMPTA_LIGNE_ECRITURE WHERE {2}";
    private const string LignesV3 = "SELECT CodeJournal, CodeExercice, NumeroCompte, CONVERT(decimal(19, 2), Debit), CONVERT(decimal(19, 2), Credit), EstModifiable, {0} FROM fac.LigneEcriture WHERE {1}";

    private static async Task FacturationAsync(SqlConnection rig, string migrations, DateTime passage, Action<bool, string> exiger)
    {
        // Le jour ou RIG v2 a passe la veille en comptabilite ; ses comptes exacts ne sont figes que pour le 19/03/2026, un autre jour (« --nuit facturation 20260226 ») se compare seulement.
        static string J(DateTime d) => d.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var fige = passage == new DateTime(2026, 3, 19);
        string Jour = J(passage.AddDays(-1)), Lendemain = J(passage), Surlendemain = J(passage.AddDays(1)), Passe = $">= '{Lendemain}' AND {{0}} < '{Surlendemain}'";
        string Du19(string colonne) => colonne + " " + string.Format(CultureInfo.InvariantCulture, Passe, colonne);
        await using var m = await Monde.CreerAsync(rig, migrations, "Fact");
        await ComptabiliteAsync(m);
        await m.ParametresAsync(("GRPAR_MODE_COMPTABILISATION", "DECALE1"), ("GRPAR_COMPTA_TRESO_USED", true), ("GRPAR_COMPTA_TYPE_COMPTA", "SELARL"));
        // Les factures du 11 au 19 : celles du 18 a passer, celles du 19 pas encore dues, les autres deja passees.
        await m.CopierNeuf("FACTURE", "FACTU_DATE_CREATION >= '" + J(passage.AddDays(-8)) + "' AND FACTU_DATE_CREATION < '" + Surlendemain + "'");
        await m.CopierNeuf("ARTICLE_UTILISE", "ARTUT_NUMERO_FACTURE IN (SELECT FACTU_NUMERO_FACTURE FROM dbo.FACTURE WHERE FACTU_DATE_CREATION >= '" + J(passage.AddDays(-8)) + "' AND FACTU_DATE_CREATION < '" + Surlendemain + "')");
        await m.CopierNeuf("ENCAISSEMENT", $"{Du19("ENCMT_DATE_COMPTABILISATION")} OR (ENCMT_DATE_ENCAISSEMENT >= '{Lendemain}' AND ENCMT_DATE_ENCAISSEMENT < '{Surlendemain}')");
        await m.CopierNeuf("VENTILATION", $"VENTI_ID_ENCMT IN (SELECT ENCMT_ID_ENCMT FROM dbo.ENCAISSEMENT WHERE {Du19("ENCMT_DATE_COMPTABILISATION")})");
        await m.Copier("jeu.Client", $"""
            SELECT CLIEN_ID_CLIEN Id, CLIEN_NUMERO_COMPTE NumeroCompte, CLIEN_ABREGE Abrege, CLIEN_NOM Nom, CLIEN_PRENOM Prenom, CLIEN_TYPE Type, CONVERT(bit, 0) EstComptePc, CONVERT(bit, 0) EstCompteWeb FROM dbo.CLIENT
            WHERE CLIEN_ID_CLIEN IN (SELECT VENTI_ID_CLIEN FROM dbo.VENTILATION WHERE VENTI_ID_ENCMT IN (SELECT ENCMT_ID_ENCMT FROM dbo.ENCAISSEMENT WHERE {Du19("ENCMT_DATE_COMPTABILISATION")}))
            """);
        await m.Copier("jeu.AffaireV2", "SELECT TOP (50) * FROM dbo.AFFAIRE ORDER BY AFFRE_ID_AFFRE DESC");
        await m.Sql(m.Base, $"""
            UPDATE fac.Facture SET DateComptabilisation = NULL WHERE DateComptabilisation >= '{Lendemain}';
            UPDATE fac.Encaissement SET DateComptabilisation = NULL WHERE DateComptabilisation >= '{Lendemain}';
            UPDATE jeu.AffaireV2 SET AFFRE_ID_UTLST_EN_COURS = 149;
            """);
        var nuit = passage.AddHours(1);

        // --- Eteint par defaut ; allume, rien avant l'heure.
        var eteint = m.Socle();
        exiger((await m.Passer(new FacturationDeNuit(eteint), eteint, nuit)).Count == 0, "éteinte par défaut : sans Exploitation:FacturationDeNuit:Greffes, rien n'est dû");
        var socle = m.Socle(("Exploitation:FacturationDeNuit:Greffes", Greffe));
        var traitement = new FacturationDeNuit(socle);
        exiger((await m.Passer(traitement, socle, nuit.AddMinutes(-1))).Count == 0, "avant 01:00, heure du greffe, rien n'est dû");

        // --- D. La coupure : la 4e piece de la nuit tombe (la base lache) ; la nuit reste a finir, ce qui est valide le reste.
        // Sur le compteur, que chaque piece avance : les lignes d'ecriture rendent leur numero automatique (OUTPUT), ce que SQL Server refuse sous un declencheur.
        await m.Sql(m.Base, """
            CREATE TRIGGER fac.CoupureDuBanc ON fac.CompteurPiece AFTER UPDATE AS
            IF (SELECT COUNT(DISTINCT CONCAT(CodeJournal, '/', NumeroPiece)) FROM fac.LigneEcriture) >= 4 THROW 51000, 'coupure du banc', 1;
            """);
        await m.Passer(traitement, socle, nuit);
        var coupee = await m.Passage(traitement.Nom);
        var pieces = await m.Compte("SELECT COUNT(DISTINCT CONCAT(CodeJournal, '/', NumeroPiece)) FROM fac.LigneEcriture");
        exiger(!coupee.Fini && coupee.Essais == 1 && pieces == 3, $"coupée à la 4e pièce : le passage reste à finir, les {pieces} pièces validées restent ({await m.Journal()})");
        await m.Sql(m.Base, "DROP TRIGGER fac.CoupureDuBanc");
        // Reprise au matin, greffe ouvert.
        await m.Sql(m.Base, "UPDATE jeu.AffaireV2 SET AFFRE_ID_UTLST_EN_COURS = 149 WHERE AFFRE_ID_AFFRE = (SELECT MIN(AFFRE_ID_AFFRE) FROM jeu.AffaireV2)");
        await m.Passer(traitement, socle, passage.AddMinutes(570));
        var reprise = await m.Passage(traitement.Nom);
        exiger(reprise is { Fini: true, Essais: 2, Erreurs: 0 }, $"reprise au matin : le passage se finit au 2e essai, sans erreur ({reprise.Bilan})");
        exiger(await m.Compte("SELECT COUNT(*) FROM jeu.AffaireV2 WHERE AFFRE_ID_UTLST_EN_COURS IS NOT NULL") == 1, "les affaires ouvertes sont libérées la nuit ; celle qu'un agent ouvre au matin ne l'est pas par le rattrapage");

        // --- La comparaison : factures et encaissements passes, pieces ligne a ligne.
        var factures = (await LireSur(rig, $"SELECT FACTU_NUMERO_FACTURE FROM dbo.FACTURE WHERE {Du19("FACTU_DATE_COMPTABILISATION")} AND FACTU_DATE_CREATION >= '{Jour}' AND FACTU_DATE_CREATION < '{Lendemain}'")).Select(Cle).ToList();
        var (nf, df) = Ecarts(factures, (await m.Lire(m.Base, "SELECT NumeroFacture FROM fac.Facture WHERE CONVERT(date, DateComptabilisation) = '" + Lendemain + "'")).Select(Cle));
        exiger(factures.Count >= (fige ? 266 : 1) && nf == 0, $"les {factures.Count} factures du {passage.AddDays(-1):dd/MM/yyyy} passées par RIG v2 le sont par la V3, aucune autre (celles du lendemain attendent){df}");
        var encaissements = (await LireSur(rig, $"SELECT ENCMT_ID_ENCMT, ENCMT_REMIS FROM dbo.ENCAISSEMENT WHERE {Du19("ENCMT_DATE_COMPTABILISATION")}")).Select(Cle).ToList();
        var (ne, de) = Ecarts(encaissements, (await m.Lire(m.Base, "SELECT Id, NumeroRemise FROM fac.Encaissement WHERE CONVERT(date, DateComptabilisation) = '" + Lendemain + "'")).Select(Cle));
        exiger(encaissements.Count >= (fige ? 90 : 1) && ne == 0, $"les {encaissements.Count} encaissements passés par RIG v2 le sont par la V3, aucun autre{de}");
        // RIG v2 a passe ce jour-la par l'ecran (Comptabilisation.cs) : son libelle de facture perd un blanc, et sa piece porte la date de la remise ; le programme de nuit date de la nuit.
        const string Texte = "REPLACE(CLECR_LIBELLE, 'Transfert auto. factures', 'Transfert auto.factures'), CASE WHEN LTRIM(CLECR_REFERENCE) LIKE 'Emoluments factur%' THEN 'Emoluments' ELSE CLECR_REFERENCE END";
        const string TexteV3 = "REPLACE(Libelle, 'Transfert auto. factures', 'Transfert auto.factures'), CASE WHEN LTRIM(Reference) LIKE 'Emoluments factur%' THEN 'Emoluments' ELSE Reference END";
        var v2 = (await LireSur(rig, string.Format(CultureInfo.InvariantCulture, LignesEcrites, Texte, "dbo.", Du19("CLECR_DATE_CREATION") + " AND CLECR_LIBELLE LIKE 'Transfert auto%'"))).Select(Cle).ToList();
        var v3 = (await m.Lire(m.Base, string.Format(CultureInfo.InvariantCulture, LignesV3, TexteV3, "1 = 1"))).Select(Cle).ToList();
        var (nl, dl) = Ecarts(v2, v3);
        exiger((fige ? v2.Count == 56 : v2.Count > 0) && nl == 0, $"{v2.Count} lignes de comptabilité de RIG v2, {v3.Count} de la V3 : journal, exercice, compte, débit, crédit, libellé, référence, {nl} écart{dl}");
        if (!fige) return;   // la suite (nuits manquees, mode, modele, supervision) ne depend pas du jour : le 19/03/2026 la joue
        var piecesV3 = await m.Compte("SELECT COUNT(DISTINCT CONCAT(CodeJournal, '/', NumeroPiece)) FROM fac.LigneEcriture");
        exiger(piecesV3 == 10 && await m.Compte("SELECT COUNT(*) FROM (SELECT CodeJournal AS J, NumeroPiece AS P FROM fac.LigneEcriture GROUP BY CodeJournal, NumeroPiece HAVING SUM(Debit) <> SUM(Credit)) AS x") == 0,
            $"dix pièces, comme RIG v2 (les factures, neuf remises), toutes équilibrées, malgré la coupure ({piecesV3})");
        exiger(await m.Compte("SELECT COUNT(*) FROM soc.Journal WHERE Ecran LIKE 'Traitement%'") >= 11, "chaque journée et chaque remise est au journal des gestes du greffe");
        exiger((await m.Passer(traitement, socle, new DateTime(2026, 3, 19, 11, 0, 0))).Count == 0, "la nuit finie n'est plus due");

        // --- Une nuit manquee, puis « MANUEL » ; un modele d'ecritures.
        await m.Sql(m.Base, """
            SET IDENTITY_INSERT fac.ModeleEcriture ON;
            INSERT INTO fac.ModeleEcriture (Id, Libelle, DateProchaine, DateFin, PeriodeNombre, PeriodeType) VALUES (1, 'Loyer du banc', '20260321', '20261231', 1, '3');
            SET IDENTITY_INSERT fac.ModeleEcriture OFF;
            INSERT INTO fac.LigneModeleEcriture (IdModeleEcriture, NumeroCompte, CodeJournal, Libelle, Debit, Credit, Reference, CreeLe)
            VALUES (1, '61300000', 'OD', 'Loyer', 1000, 0, 'L1', '20260319'), (1, '51200000', 'OD', 'Loyer', 0, 1000, 'L1', '20260319');
            """);
        await m.Passer(traitement, socle, new DateTime(2026, 3, 22, 1, 0, 0));   // le serveur etait arrete les 20 et 21
        exiger(await m.Compte("SELECT COUNT(*) FROM fac.Facture WHERE DateComptabilisation IS NULL") == 0, $"deux nuits manquées : les factures du 19 sont rattrapées ({(await m.Passage(traitement.Nom)).Bilan})");
        var loyer = (await m.Lire(m.Base, "SELECT NumeroCompte, CONVERT(decimal(19, 2), Debit), CONVERT(decimal(19, 2), Credit), Libelle, Reference, EstModifiable FROM fac.LigneEcriture WHERE Libelle = 'Loyer' ORDER BY 1")).Select(Cle).ToList();
        var prochaine = (DateTime)(await m.Lire(m.Base, "SELECT DateProchaine FROM fac.ModeleEcriture"))[0][0]!;
        exiger(loyer.SequenceEqual(["51200000 ; 0.00 ; 1000.00 ; Loyer ; L1 ; False", "61300000 ; 1000.00 ; 0.00 ; Loyer ; L1 ; False"]) && prochaine == new DateTime(2026, 4, 21),
            $"un modèle d'écritures dû la veille passe sa pièce une fois, la prochaine un mois après la date prévue ({prochaine:dd/MM/yyyy}) (RIG_DEV n'a aucun modèle : lu dans ModGene.bas)");
        await m.Sql(m.Base, "UPDATE soc.ParametreGreffe SET Valeur = CONVERT(varchar(20), 'MANUEL') WHERE Colonne = 'GRPAR_MODE_COMPTABILISATION'; UPDATE fac.Facture SET DateComptabilisation = NULL WHERE DateFacture >= '20260319'");
        await m.Passer(traitement, socle, new DateTime(2026, 3, 23, 1, 0, 0));
        exiger(await m.Compte("SELECT COUNT(*) FROM fac.Facture WHERE DateComptabilisation IS NULL") > 0, "un greffe en mode « MANUEL » (le réglage de RIG_DEV) garde ses factures : l'agent les passe");

        // --- La supervision publie l'horaire, les greffes et le dernier passage.
        var catalogue = socle.Catalogue;
        var moteur = new MoteurTraitements([traitement], socle.Commune, socle.Journal, new ReglagesSupervision(), NullLogger<MoteurTraitements>.Instance);
        using var surveillant = new Surveillant(socle.Commune, catalogue, moteur, null!, new ReglagesSupervision(), NullLogger<Surveillant>.Instance, []);
        var publie = (await surveillant.LireAsync()).Planifies.Single();
        exiger(publie.Horaire == "chaque jour à 01:00, heure du greffe" && publie.Greffes.SequenceEqual([Greffe]) && publie.Passages.Single() is { FinLe: not null, Periode: "2026-03-23" },
            $"la supervision publie l'horaire, le greffe et le dernier passage ({publie.Horaire} ; {publie.Passages.Single().Bilan})");
    }

    /// <summary>Chaque journee que RIG v2 a passee par COMPTABILISATION.cls -- la methode meme du programme de nuit --, reconnue a son libelle : la piece des factures, au mot pres.</summary>
    private static async Task JourneesVb6Async(SqlConnection rig, string migrations, Action<bool, string> exiger)
    {
        var jours = (await LireSur(rig, """
            SELECT TOP (40) CONVERT(date, CLECR_DATE_COMPTABLE), MIN(CLECR_DATE_CREATION), MAX(CLECR_DATE_CREATION) FROM dbo.COMPTA_LIGNE_ECRITURE WHERE CLECR_LIBELLE LIKE 'Transfert auto. factures du%'
            GROUP BY CONVERT(date, CLECR_DATE_COMPTABLE) ORDER BY 1 DESC
            """)).Select(l => (Jour: (DateTime)l[0]!, Debut: (DateTime)l[1]!, Fin: (DateTime)l[2]!)).ToList();
        await using var m = await Monde.CreerAsync(rig, migrations, "Vb6");
        await ComptabiliteAsync(m);
        await m.ParametresAsync(("GRPAR_MODE_COMPTABILISATION", "DECALE1"), ("GRPAR_COMPTA_TRESO_USED", true), ("GRPAR_COMPTA_TYPE_COMPTA", "SELARL"));
        await m.Copier("jeu.AffaireV2", "SELECT TOP (0) * FROM dbo.AFFAIRE");
        var filtre = string.Join(" OR ", jours.Select(j => $"(FACTU_DATE_CREATION >= '{j.Jour:yyyyMMdd}' AND FACTU_DATE_CREATION < '{j.Jour.AddDays(1):yyyyMMdd}' AND FACTU_DATE_COMPTABILISATION >= '{j.Debut.AddMinutes(-5):yyyyMMdd HH:mm:ss}' AND FACTU_DATE_COMPTABILISATION < '{j.Fin.AddMinutes(5):yyyyMMdd HH:mm:ss}')"));
        var factures = await m.CopierNeuf("FACTURE", $"{filtre}");
        await m.CopierNeuf("ARTICLE_UTILISE", $"ARTUT_NUMERO_FACTURE IN (SELECT FACTU_NUMERO_FACTURE FROM dbo.FACTURE WHERE {filtre})");
        await m.Sql(m.Base, "UPDATE fac.Facture SET DateComptabilisation = NULL");
        var socle = m.Socle(("Exploitation:FacturationDeNuit:Greffes", Greffe), ("Exploitation:FacturationDeNuit:RattrapageJours", "0"));
        var traitement = new FacturationDeNuit(socle);
        foreach (var j in jours.OrderBy(j => j.Jour)) await m.Passer(traitement, socle, j.Jour.AddDays(1).AddHours(1));
        const string Lu = "CLECR_LIBELLE, CLECR_REFERENCE, CONVERT(varchar(10), CLECR_DATE_COMPTABLE, 120)";
        const string LuV3 = "Libelle, Reference, CONVERT(varchar(10), DateComptable, 120)";
        var v2 = (await LireSur(rig, string.Format(CultureInfo.InvariantCulture, LignesEcrites, Lu, "dbo.", $"CLECR_LIBELLE LIKE 'Transfert auto. factures du%' AND CLECR_DATE_COMPTABLE >= '{jours[^1].Jour:yyyyMMdd}'"))).Select(Cle).ToList();
        var v3 = (await m.Lire(m.Base, string.Format(CultureInfo.InvariantCulture, LignesV3, LuV3, "1 = 1"))).Select(Cle).ToList();
        var fautifs = jours.Where(j => { var d = $"{j.Jour:yyyy-MM-dd}"; return Ecarts(v2.Where(l => l.EndsWith(d, StringComparison.Ordinal)), v3.Where(l => l.EndsWith(d, StringComparison.Ordinal))).Ecarts > 0; }).ToList();
        // Une facture modifiee apres son passage n'a plus le montant de la piece de RIG v2 : la journee ou les factures de RIG_DEV elles-memes ne font plus sa piece se juge sur les factures.
        var retouchees = new List<DateTime>();
        foreach (var j in fautifs.ToList())
        {
            var d = $"{j.Jour:yyyyMMdd}";
            const string Ttc = "SELECT CONVERT(decimal(19, 2), SUM(CLECR_DEBIT)) FROM {0}COMPTA_LIGNE_ECRITURE WHERE CLECR_LIBELLE LIKE 'Transfert auto. factures du%' AND CLECR_REFERENCE LIKE 'TTC%' AND CONVERT(date, CLECR_DATE_COMPTABLE) = '{1}'";
            const string TtcV3 = "SELECT CONVERT(decimal(19, 2), SUM(Debit)) FROM fac.LigneEcriture WHERE Libelle LIKE 'Transfert auto. factures du%' AND Reference LIKE 'TTC%' AND CONVERT(date, DateComptable) = '{0}'";
            var factureTtc = (await m.Lire(m.Base, $"SELECT CONVERT(decimal(19, 2), SUM(MontantTtc)) FROM fac.Facture WHERE CONVERT(date, DateFacture) = '{d}'"))[0][0];
            var pieceV2 = (await LireSur(rig, string.Format(CultureInfo.InvariantCulture, Ttc, "dbo.", d)))[0][0];
            var pieceV3 = (await m.Lire(m.Base, string.Format(CultureInfo.InvariantCulture, TtcV3, d)))[0][0];
            if (Equals(factureTtc, pieceV3) && !Equals(factureTtc, pieceV2)) { retouchees.Add(j.Jour); fautifs.Remove(j); }
        }
        var (_, dit) = Ecarts(v2, v3);
        exiger(jours.Count == 40 && fautifs.Count == 0 && retouchees.Count <= 1, $"{retouchees.Count} journée retouchée depuis dans RIG_DEV (ses factures font la pièce de la V3, plus celle de RIG v2) ; {jours.Count - fautifs.Count - retouchees.Count}/{jours.Count} vraies journées passées par COMPTABILISATION.cls ({factures} factures, {v2.Count} lignes) : la même pièce au mot près{(fautifs.Count == 0 ? "" : $" ; journées en écart : {string.Join(", ", fautifs.Take(6).Select(j => j.Jour.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)))}{dit} ; {await m.Journal()}")}");
    }

    // ================================================================================================= B. LES EDITIONS EN LOT

    private static async Task EditionsAsync(SqlConnection rig, string migrations, Action<bool, string> exiger)
    {
        await using var m = await Monde.CreerAsync(rig, migrations, "Edit");
        // Les files automatiques de RIG v2, reconnues a leur traitement du 19/03/2026 (la copie de dev les a toutes eteintes).
        const string Fermes = "SELECT TRTED_ID_TRTED FROM dbo.TRAITEMENT_EDITION WHERE TRTED_DATE_CLOTURE >= '20260319' AND TRTED_DATE_CLOTURE < '20260320'";
        const string FermesAuto = Fermes + " AND TRTED_DATE_IMPRESSION_AUTO IS NOT NULL";
        await m.Copier("jeu.FileEditionV2", "SELECT * FROM dbo.FILE_EDITION");
        await m.Copier("jeu.TraitementEditionV2", $"SELECT TRTED_ID_TRTED, TRTED_ID_FLEDT, TRTED_DATE_OUVERTURE, TRTED_IMPRIMANTE1, CONVERT(bit, IIF(TRTED_DATE_IMPRESSION_AUTO IS NULL, 0, 1)) AS TRTED_IMPRESSION_AUTO, TRTED_DATE_IMPRESSION_AUTO FROM dbo.TRAITEMENT_EDITION WHERE TRTED_ID_TRTED IN ({Fermes})");
        await m.Copier("jeu.InfoDestinataireV2", $"SELECT * FROM dbo.INFO_DESTINATAIRE WHERE INFDS_ID_TRTED IN ({Fermes})");
        await m.Copier("jeu.LigneEditionV2", $"SELECT * FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_INFDS IN (SELECT INFDS_ID_INFDS FROM dbo.INFO_DESTINATAIRE WHERE INFDS_ID_TRTED IN ({Fermes}))");
        await m.Copier("jeu.DemandeV2", $"SELECT * FROM dbo.DEMANDE WHERE DMND_ID_DMND IN (SELECT LGEDT_ID_DMND FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_INFDS IN (SELECT INFDS_ID_INFDS FROM dbo.INFO_DESTINATAIRE WHERE INFDS_ID_TRTED IN ({Fermes})))");
        const string Groupes = "SELECT GPIMP_NUM_GROUPE FROM dbo.GROUPE_IMPRESSION WHERE GPIMP_NOM_LOT LIKE 'Commande%' AND GPIMP_DATE_FIN >= '20260319' AND GPIMP_DATE_FIN < '20260320'";
        await m.Copier("jeu.LotV2", "SELECT * FROM dbo.LOT");
        await m.Copier("jeu.ImprimanteV2", "SELECT * FROM dbo.IMPRIMANTE_EDITION");
        await m.Copier("jeu.ParametreEditionV2", "SELECT * FROM dbo.PARAMETRE_EDITION WHERE PRMED_CODE = 'RECAP_CMD'");
        await m.Copier("jeu.GroupeImpressionV2", $"SELECT * FROM dbo.GROUPE_IMPRESSION WHERE GPIMP_NUM_GROUPE IN ({Groupes})");
        await m.Copier("jeu.DemandeEditionV2", $"SELECT * FROM dbo.DEMANDE_EDITION WHERE DMNED_NUM_GROUPE IN ({Groupes}) AND DMNED_CODE_MAQUETTE <> 'RECAP_CMD'");
        await m.Sql(m.Base, """
            UPDATE jeu.FileEditionV2 SET FLEDT_IMPRESSION_AUTO = CASE WHEN FLEDT_ID_FLEDT IN (SELECT TRTED_ID_FLEDT FROM jeu.TraitementEditionV2 WHERE TRTED_DATE_IMPRESSION_AUTO IS NOT NULL) THEN 1 ELSE 0 END;
            UPDATE jeu.InfoDestinataireV2 SET INFDS_LOT_TRANSMIS = 0;
            UPDATE jeu.LigneEditionV2 SET LGEDT_ETAT_EDT = 'I', LGEDT_ETAT = '0', LGEDT_DATE_EDT = NULL;
            UPDATE jeu.LotV2 SET LOT_IMPRESSION_AUTO = CASE WHEN LOT_NOM IN ('CommandeRCS', 'CommandeInscription', 'CommandeJudiciaire') THEN 1 ELSE 0 END;
            UPDATE jeu.GroupeImpressionV2 SET GPIMP_PHASE_TRAITEMENT = 'I', GPIMP_DATE_FIN = NULL;
            """);

        var eteint = m.Socle();
        exiger((await m.Passer(new EditionsEnLot(eteint), eteint, new DateTime(2026, 3, 19, 12, 0, 0))).Count == 0, "éteintes par défaut : sans Exploitation:EditionsEnLot:Greffes, rien n'est dû");
        var socle = m.Socle(("Exploitation:EditionsEnLot:Greffes", Greffe));
        var traitement = new EditionsEnLot(socle);

        // --- La journee, minute par minute aux heures des files ; la coupure a 07:00, sur la file qui a des documents.
        var heures = (await LireSur(rig, $"SELECT DISTINCT TRTED_DATE_IMPRESSION_AUTO FROM dbo.TRAITEMENT_EDITION WHERE TRTED_ID_TRTED IN ({FermesAuto})")).Select(l => (DateTime)l[0]!).Append(new DateTime(2026, 3, 19, 6, 5, 0)).Order().ToList();
        exiger((await m.Passer(traitement, socle, heures[0].AddMinutes(-1))).Count == 0, $"avant la première heure ({heures[0]:HH:mm}), rien n'est dû");
        var coupure = "";
        foreach (var h in heures)
        {
            if (h.Hour == 7)
            {
                await m.Sql(m.Base, "CREATE TRIGGER edi.CoupureDuBanc ON edi.LigneEdition AFTER UPDATE AS IF (SELECT COUNT(*) FROM edi.LigneEdition WHERE EtatEdition = 'E') >= 3 THROW 51000, 'coupure du banc', 1;");
                await m.Passer(traitement, socle, h);
                coupure = $"{await m.Compte("SELECT COUNT(*) FROM jeu.GroupeImpressionV2 WHERE GPIMP_NOM_LOT LIKE 'File %'")} groupe, {await m.Compte("SELECT COUNT(*) FROM jeu.LigneEditionV2 WHERE LGEDT_ETAT_EDT = 'E'")} ligne";
                await m.Sql(m.Base, "DROP TRIGGER edi.CoupureDuBanc");
            }
            await m.Passer(traitement, socle, h);
        }
        exiger(coupure == "0 groupe, 0 ligne", $"coupée au 3e document de 07:00 : rien n'en reste dans la file d'impression ({coupure}), et la reprise la ferme");
        var erreurs = await m.Journal();
        exiger(erreurs == "coupure du banc", $"aucune autre erreur de la journée ({erreurs})");

        // --- Les files : fermees a la meme heure, rouvertes pour la meme prochaine heure, les memes documents dans le meme ordre.
        const string Vue = "SELECT ISNULL(FLEDT_NOM_RIG, FLEDT_LIBELLE), CONVERT(varchar(16), TRTED_DATE_CLOTURE, 120), TRTED_CLOTURE, TRTED_FIN_TRANSMISSION, TRTED_IMPRESSION_AUTO, TRTED_IMPRIMANTE1 FROM {0}TRAITEMENT_EDITION JOIN {0}FILE_EDITION ON FLEDT_ID_FLEDT = TRTED_ID_FLEDT WHERE {1}";
        var (n1, d1) = Ecarts((await LireSur(rig, string.Format(CultureInfo.InvariantCulture, Vue, "dbo.", $"TRTED_ID_TRTED IN ({FermesAuto})"))).Select(Cle),
            (await m.Lire(m.Base, LiensDuJeu.SurLesVues(string.Format(CultureInfo.InvariantCulture, Vue, "v2.", "TRTED_FIN_TRANSMISSION = 1")))).Select(Cle));
        var fermees = await m.Compte("SELECT COUNT(*) FROM jeu.TraitementEditionV2 WHERE TRTED_FIN_TRANSMISSION = 1");
        exiger(fermees == 10 && n1 == 0, $"{fermees} files fermées, à la minute où RIG v2 les a fermées{d1}");
        const string Neufs = "SELECT ISNULL(FLEDT_NOM_RIG, FLEDT_LIBELLE), CONVERT(varchar(16), TRTED_DATE_OUVERTURE, 120), TRTED_DATE_IMPRESSION_AUTO, TRTED_IMPRIMANTE1, TRTED_REPARTIR FROM {0}TRAITEMENT_EDITION JOIN {0}FILE_EDITION ON FLEDT_ID_FLEDT = TRTED_ID_FLEDT WHERE TRTED_DATE_OUVERTURE >= '20260319' AND TRTED_DATE_OUVERTURE < '20260320' AND TRTED_DATE_IMPRESSION_AUTO IS NOT NULL";
        var (n2, d2) = Ecarts((await LireSur(rig, string.Format(CultureInfo.InvariantCulture, Neufs, "dbo."))).Select(Cle), (await m.Lire(m.Base, LiensDuJeu.SurLesVues(string.Format(CultureInfo.InvariantCulture, Neufs, "v2.")))).Select(Cle));
        exiger(n2 == 0, $"les dix files neuves : même ouverture, même prochaine heure, même imprimante que RIG v2{d2}");
        exiger(await m.Compte("SELECT COUNT(*) FROM jeu.TraitementEditionV2 WHERE TRTED_CLOTURE = 0 AND TRTED_DATE_IMPRESSION_AUTO IS NULL") == 2, "les deux files sans heure (AMITEL, AMIDCA : la mise sous pli les prend) restent ouvertes");
        // L'ordre de RIG v2 : la requete de RIG_Client_ImpressionLot1, puis l'ordre des lignes dans l'enveloppe ; ce qu'il a imprime porte la date de ce jour.
        var v2 = (await LireSur(rig, $"""
            SELECT ISNULL(f.FLEDT_NOM_RIG, f.FLEDT_LIBELLE), d.DMND_NUM_DEMANDE, i.INFDS_ID_INFDS, l.LGEDT_ID_LGEDT, l.LGEDT_CODE_MODELE_DOC, l.LGEDT_NOMBRE, l.LGEDT_RECTO_VERSO, l.LGEDT_IMP_BAC, l.LGEDT_NUM_GED_DOCUMENT, l.LGEDT_ETAT_EDT, l.LGEDT_ETAT
            FROM dbo.DEMANDE d JOIN dbo.LIGNE_EDITION l ON l.LGEDT_ID_DMND = d.DMND_ID_DMND JOIN dbo.INFO_DESTINATAIRE i ON i.INFDS_ID_INFDS = l.LGEDT_ID_INFDS JOIN dbo.TRAITEMENT_EDITION t ON t.TRTED_ID_TRTED = i.INFDS_ID_TRTED
            JOIN dbo.FILE_EDITION f ON f.FLEDT_ID_FLEDT = t.TRTED_ID_FLEDT
            WHERE t.TRTED_ID_TRTED IN ({FermesAuto}) AND l.LGEDT_DATE_EDT >= '20260319' AND l.LGEDT_DATE_EDT < '20260320' ORDER BY t.TRTED_DATE_CLOTURE, i.INFDS_TRI_DIFFERE, i.INFDS_ID_INFDS, l.LGEDT_NUM_ORDRE, l.LGEDT_ID_LGEDT
            """)).Select(Cle).ToList();
        var v3 = (await m.Lire(m.Base, """
            SELECT ISNULL(f.FLEDT_NOM_RIG, f.FLEDT_LIBELLE), d.DMND_NUM_DEMANDE, e.DMNED_ID_INFDS, e.DMNED_ID_LGEDT, e.DMNED_CODE_MAQUETTE, e.DMNED_NOMBRE_EXEMPLAIRE, e.DMNED_RECTO_VERSO, e.DMNED_TYPE_PAPIER, e.DMNED_NUM_DOCUMENT_EDITION, l.LGEDT_ETAT_EDT, l.LGEDT_ETAT
            FROM jeu.GroupeImpressionV2 g JOIN jeu.DemandeEditionV2 e ON e.DMNED_NUM_GROUPE = g.GPIMP_NUM_GROUPE JOIN jeu.LigneEditionV2 l ON l.LGEDT_ID_LGEDT = e.DMNED_ID_LGEDT JOIN jeu.DemandeV2 d ON d.DMND_ID_DMND = e.DMNED_ID_DMND
            JOIN jeu.InfoDestinataireV2 i ON i.INFDS_ID_INFDS = l.LGEDT_ID_INFDS JOIN jeu.TraitementEditionV2 t ON t.TRTED_ID_TRTED = i.INFDS_ID_TRTED JOIN jeu.FileEditionV2 f ON f.FLEDT_ID_FLEDT = t.TRTED_ID_FLEDT
            WHERE g.GPIMP_NOM_LOT LIKE 'File %' ORDER BY g.GPIMP_DATE_DEBUT, e.DMNED_NUM_ORDRE_GROUPE
            """)).Select(Cle).ToList();
        var (n3, d3) = Ecarts(v2, v3);
        exiger(v2.Count == 14 && v2.SequenceEqual(v3), $"{v2.Count} documents des files imprimés par RIG v2 ce jour-là, {v3.Count} posés par la V3 : demande, destinataire, modèle, exemplaires, bac, document de la GED, dans le même ordre{(n3 == 0 && !v2.SequenceEqual(v3) ? " ; l'ordre diffère" : d3)}");
        exiger(await m.Compte("SELECT COUNT(*) FROM jeu.GroupeImpressionV2 WHERE GPIMP_NOM_LOT LIKE 'File %' AND (GPIMP_PHASE_TRAITEMENT <> 'P' OR GPIMP_DATE_FIN IS NULL)") == 0 && await m.Compte("SELECT COUNT(*) FROM jeu.InfoDestinataireV2 i JOIN jeu.TraitementEditionV2 t ON t.TRTED_ID_TRTED = i.INFDS_ID_TRTED WHERE t.TRTED_FIN_TRANSMISSION = 1 AND i.INFDS_LOT_TRANSMIS = 0") == 0,
            "rien n'est imprimé : les groupes attendent « prêts à l'émission », leurs destinataires transmis");

        // --- Les lots : fermes, la liste de leurs editions ajoutee, un neuf ouvert.
        const string Contenu = "SELECT g.GPIMP_NOM_LOT, CONVERT(varchar(16), g.GPIMP_DATE_FIN, 120), e.DMNED_CODE_MAQUETTE, e.DMNED_LIBELLE_DOCUMENT, e.DMNED_NOMBRE_EXEMPLAIRE, CASE WHEN e.DMNED_CODE_MAQUETTE = 'RECAP_CMD' THEN 0 ELSE e.DMNED_ID_DMNED END, CASE WHEN e.DMNED_CODE_MAQUETTE <> 'RECAP_CMD' THEN CONVERT(varchar(max), e.DMNED_PARAMETRE_GENERATION) END FROM {0}GROUPE_IMPRESSION g JOIN {0}DEMANDE_EDITION e ON e.DMNED_NUM_GROUPE = g.GPIMP_NUM_GROUPE WHERE g.GPIMP_NOM_LOT LIKE 'Commande%' AND g.GPIMP_DATE_FIN >= '20260319' AND g.GPIMP_DATE_FIN < '20260320'";
        var lotsV2 = (await LireSur(rig, string.Format(CultureInfo.InvariantCulture, Contenu, "dbo."))).Select(Cle).ToList();
        var (n4, d4) = Ecarts(lotsV2, (await m.Lire(m.Base, LiensDuJeu.SurLesVues(string.Format(CultureInfo.InvariantCulture, Contenu, "v2.")))).Select(Cle));
        exiger(lotsV2.Count == 32 && n4 == 0, $"les trois lots automatiques : fermés à la même minute, mêmes {lotsV2.Count} éditions, {n4} écart, la liste des éditions comprise{(d4.Length > 900 ? d4[..900] : d4)}");
        // Le parametre de la liste est reecrit quand elle s'imprime (la requete comptee) ; RIG_DEV en garde cinq de lots fermes et jamais imprimes : l'etat que la V3 laisse.
        const string Liste = "SELECT CONVERT(varchar(max), DMNED_PARAMETRE_GENERATION), (SELECT COUNT(*) FROM {0}DEMANDE_EDITION AS x WHERE x.DMNED_NUM_GROUPE = e.DMNED_NUM_GROUPE AND x.DMNED_CODE_MAQUETTE NOT LIKE 'BORDEREAU_%' AND x.DMNED_CODE_MAQUETTE <> 'RECAP_CMD') FROM {0}DEMANDE_EDITION AS e WHERE DMNED_CODE_MAQUETTE = 'RECAP_CMD'";
        var listesV2 = (await LireSur(rig, string.Format(CultureInfo.InvariantCulture, Liste, "dbo.") + " AND DMNED_ID_DMNED BETWEEN 4436110 AND 4436114")).Select(SansCompte).Distinct().ToList();
        static string SansCompte(object?[] l) => ((string)l[0]!).Replace($"NOMBRE_LIGNE_SQL=\"{l[1]}\"", "NOMBRE_LIGNE_SQL=\"le nombre d'éditions du lot\"");
        var listesV3 = (await m.Lire(m.Base, LiensDuJeu.SurLesVues(string.Format(CultureInfo.InvariantCulture, Liste, "v2.")))).Select(SansCompte).Distinct().ToList();
        exiger(listesV2.Count == 1 && listesV3.SequenceEqual(listesV2), $"la liste des éditions d'un lot fermé, pas encore imprimée : au caractère près celle de RIG v2{(listesV3.SequenceEqual(listesV2) ? "" : Ecarts(listesV2, listesV3).Item2)}");
        exiger(await m.Compte("SELECT COUNT(*) FROM jeu.GroupeImpressionV2 WHERE GPIMP_NOM_LOT LIKE 'Commande%' AND GPIMP_PHASE_TRAITEMENT = 'I' AND GPIMP_DATE_FIN IS NULL") == 3, "un lot neuf est ouvert pour chacun");
        exiger((await m.Passer(traitement, socle, new DateTime(2026, 3, 19, 23, 0, 0))).Count == 0, "plus rien n'est dû avant le lendemain");
        // Le serveur arrete deux jours : la file manquee se ferme a 05:30, et garde son heure du matin meme.
        var dues = await m.Passer(traitement, socle, new DateTime(2026, 3, 22, 5, 30, 0));
        var suivante = (DateTime)(await m.Lire(m.Base, "SELECT TOP (1) TRTED_DATE_IMPRESSION_AUTO FROM jeu.TraitementEditionV2 JOIN jeu.FileEditionV2 ON FLEDT_ID_FLEDT = TRTED_ID_FLEDT WHERE FLEDT_NOM_RIG = 'EDI_MOF' AND TRTED_CLOTURE = 0"))[0][0]!;
        exiger(dues.Count == 13 && suivante == new DateTime(2026, 3, 22, 7, 0, 0), $"deux jours d'arrêt : {dues.Count} files et lots rattrapés, chacun une fois, et 07:00 du jour même n'est pas sauté ({suivante:dd/MM HH:mm})");
    }

    // ================================================================================================= C. LES EXERCICES MANQUANTS

    private static async Task ExercicesAsync(SqlConnection rig, string migrations, Action<bool, string> exiger)
    {
        await using var edi = new SqlConnection(RigDev.Replace("Database=RIG_DEV", "Database=EDI_GREFFE_2025", StringComparison.Ordinal));
        await edi.OpenAsync();
        // Ce que RIG v2 a cree, passage par passage : « NumGestion=2025B03145;DatesCloture=31/12/2025 ».
        var crees = (await LireSur(edi, "SELECT FLUSOR_RIG_ID, FLUSOR_REFERENCE, CONVERT(date, FLUSOR_DATE_CREATION) FROM dbo.FLUX_SORTANT WHERE FLUSOR_CODE_EDI = 'CREER_EXERCICES' AND FLUSOR_CODE_GREFFE = '3801' AND FLUSOR_ETAT = 2"))
            .Select(l => (Id: (int)l[0]!, Dates: ((string)l[1]!).Split("DatesCloture=")[1].Split(',').Select(d => DateTime.ParseExact(d.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture)).ToList(), Le: (DateTime)l[2]!)).ToList();
        // Un echantillon large de societes, pour la recherche ; et des societes au dernier exercice cree par programme (EXRCC_ETAT_INFO « 9 »).
        var ids = (await LireSur(rig, "SELECT TOP (4000) DSSRC_ID_DSRCS FROM dbo.DOSSIER_RCS WHERE DSSRC_DATE_RADIATION IS NULL AND DSSRC_TYPE_RCS IN ('B1', 'D1') ORDER BY CHECKSUM(CONCAT('lot7', DSSRC_ID_DSRCS))")).Select(l => (int)l[0]!)
            .Concat(crees.Select(c => c.Id)).Distinct().ToList();
        var filtre = $"IN ({string.Join(",", ids)})";
        await using var m = await Monde.CreerAsync(rig, migrations, "Exer");
        await SocietesAsync(m, filtre);
        var socle = m.Socle(("Exploitation:ExercicesManquants:Greffes", Greffe));
        var traitement = new ExercicesManquants(socle);
        exiger((await m.Passer(traitement, socle, new DateTime(2026, 2, 14, 2, 0, 0))).Count == 0, "le 14 du mois, rien n'est dû (le 15 et le dernier jour, comme RIG v2)");

        // --- La recherche : celle de RIG v2, jouee telle quelle dans RIG_DEV sur les memes societes, a la date d'aujourd'hui.
        Console.WriteLine(RigV3.Bancs.SourcesV2.DuDossier);
        var source = await File.ReadAllTextAsync(Path.Combine(RigV3.Bancs.SourcesV2.Dossier,
            "Edi", "DLL", "EdiMetier", "EdiGererExercices", "EdiGererExercices", "EdiCreerExercicesManquantsEdiSortant.cs"));
        var debut = source.IndexOf("sql += @\"", StringComparison.Ordinal) + 9;
        var requete = "select DSSRC_ID_DSRCS from DOSSIER_RCS WITH (NOLOCK)" + source[debut..source.IndexOf("\";", debut, StringComparison.Ordinal)].Replace("order by DSSRC_ID_DSRCS", $"and DSSRC_ID_DSRCS {filtre} order by DSSRC_ID_DSRCS", StringComparison.Ordinal);
        // La cloture statutaire illisible fait tomber la requete de RIG v2 : ces societes en sont retirees des deux cotes.
        var illisibles = (await LireSur(rig, $"SELECT INSPM_ID_DSRCS FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS {filtre} AND ISNULL(INSPM_CLOTURE_STATUTAIRE, '') <> '' AND TRY_CONVERT(date, SUBSTRING(REPLACE(INSPM_CLOTURE_STATUTAIRE, '2902', '2802'), 1, 2) + '/' + SUBSTRING(REPLACE(INSPM_CLOTURE_STATUTAIRE, '2902', '2802'), 3, 2) + '/2026', 103) IS NULL")).Select(l => (int)l[0]!).ToHashSet();
        var attendus = (await LireSur(rig, requete)).Select(l => (int)l[0]!).ToHashSet();
        var trouves = (await m.Lire(m.Base, ExercicesManquants.Recherche, ("@aujourdhui", DateTime.Today))).Select(l => (int)l[0]!).Where(i => !illisibles.Contains(i)).ToHashSet();
        exiger(attendus.Count >= 15 && attendus.SetEquals(trouves), $"la recherche de RIG v2, jouée telle quelle sur {ids.Count} sociétés tirées au sort : {attendus.Count} à compléter, {trouves.Count} pour la V3{(attendus.SetEquals(trouves) ? "" : $" ; RIG v2 seul : {string.Join(", ", attendus.Except(trouves).Take(5))} ; V3 seule : {string.Join(", ", trouves.Except(attendus).Take(5))}")}");

        // --- Les vrais passages : chaque societe remise a la veille, completee par la V3 le meme jour.
        var justes = 0;
        var ecarts = new List<string>();
        foreach (var passage in crees.GroupBy(c => c.Le))
            foreach (var c in passage)
            {
                await m.Sql(m.Base, $"DELETE FROM rcs.Exercice WHERE IdDossier = @d AND DateCloture >= @p", ("@d", c.Id), ("@p", c.Dates.Min()));
                var dossier = (await m.Lire(m.Base, "SELECT s.NumeroGestion, pm.ClotureStatutaire, s.DateImmatriculation, (SELECT MAX(DateCloture) FROM rcs.Exercice WHERE IdDossier = s.Id), CASE WHEN f.ADelaiTenueAgoVariable = 1 AND pm.DelaiAssemblee IS NOT NULL THEN pm.DelaiAssemblee ELSE 6 END FROM rcs.Dossier s JOIN rcs.InscritMoral pm ON pm.IdDossier = s.Id LEFT JOIN ref.FormeJuridique f ON f.Code = pm.FormeJuridique WHERE s.Id = @d", ("@d", c.Id)))[0];
                var (dates, motif) = ExercicesManquants.Dates(new ExercicesManquants.Dossier(c.Id, (string)dossier[0]!, ((string)dossier[1]!).Trim(), dossier[2] as DateTime?, dossier[3] as DateTime?, Convert.ToInt32(dossier[4], CultureInfo.InvariantCulture)), c.Le);
                if (motif is null && dates.Select(d => d.Cloture).SequenceEqual(c.Dates)) justes++;
                else ecarts.Add($"{dossier[0]} le {c.Le:dd/MM/yyyy} : RIG v2 {string.Join(", ", c.Dates.Select(d => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)))}, V3 {motif ?? string.Join(", ", dates.Select(d => d.Cloture.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)))}");
            }
        exiger(crees.Count >= 20 && justes == crees.Count, $"{justes}/{crees.Count} sociétés complétées par RIG v2 depuis 12/2025 : les mêmes exercices{(ecarts.Count == 0 ? "" : " ; " + string.Join(" ; ", ecarts.Take(6)))}");

        // --- Les exercices que RIG v2 a crees par programme : le dernier de chaque societe efface, puis refait par le traitement, colonne par colonne.
        await using var m2 = await Monde.CreerAsync(rig, migrations, "Exr2");
        await SocietesAsync(m2, filtre);
        var programmes = (await LireSur(rig, $"""
            SELECT x.EXRCC_ID_EXRCC FROM dbo.EXERCICE x JOIN dbo.DOSSIER_RCS d ON d.DSSRC_ID_DSRCS = x.EXRCC_ID_DSRCS WHERE x.EXRCC_ID_DSRCS {filtre} AND x.EXRCC_ETAT_INFO = '9' AND x.EXRCC_DATE_CLOTURE < '{DateTime.Today:yyyyMMdd}' AND x.EXRCC_DEPOSE = 0 AND d.DSSRC_DATE_RADIATION IS NULL
              AND x.EXRCC_DATE_CLOTURE = (SELECT MAX(y.EXRCC_DATE_CLOTURE) FROM dbo.EXERCICE y WHERE y.EXRCC_ID_DSRCS = x.EXRCC_ID_DSRCS) AND x.EXRCC_DATE_CLOTURE >= '20250601'
              AND 1 < (SELECT COUNT(*) FROM dbo.EXERCICE y WHERE y.EXRCC_ID_DSRCS = x.EXRCC_ID_DSRCS)
            """)).Select(l => (int)l[0]!).ToList();
        const string Colonnes = "IdDossier, Ordre, TypeExercice, Duree, CONVERT(varchar(10), DateCloture, 120), CONVERT(varchar(10), DateLimiteAssemblee, 120), CONVERT(varchar(10), DateLimiteDepot, 120), EstDepose, EtatDca";
        var effaces = (await m2.Lire(m2.Base, $"SELECT {Colonnes} FROM rcs.Exercice WHERE Id IN ({string.Join(",", programmes)}) ORDER BY IdDossier")).Select(Cle).ToList();
        var bornes = (int)(await m2.Lire(m2.Base, "SELECT MAX(Id) FROM rcs.Exercice"))[0][0]!;
        await m2.Sql(m2.Base, $"DELETE FROM rcs.Exercice WHERE Id IN ({string.Join(",", programmes)})");
        var socle2 = m2.Socle(("Exploitation:ExercicesManquants:Greffes", Greffe));
        var t2 = new ExercicesManquants(socle2);
        var jour = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddDays(-1).AddHours(2);   // le dernier jour du mois passe
        await m2.Sql(m2.Base, "CREATE TRIGGER rcs.CoupureDuBanc ON rcs.Exercice AFTER INSERT AS IF (SELECT COUNT(*) FROM rcs.Exercice WHERE Id > " + bornes.ToString(CultureInfo.InvariantCulture) + ") > 5 THROW 51000, 'coupure du banc', 1;");
        await m2.Passer(t2, socle2, jour);
        var coupe = await m2.Passage(t2.Nom);
        await m2.Sql(m2.Base, "DROP TRIGGER rcs.CoupureDuBanc");
        await m2.Passer(t2, socle2, jour.AddHours(1));
        var fini = await m2.Passage(t2.Nom);
        var refaits = (await m2.Lire(m2.Base, $"SELECT {Colonnes} FROM rcs.Exercice WHERE Id > {bornes}")).Select(Cle).ToList();
        var comparables = effaces.Where(e => string.CompareOrdinal(e.Split(" ; ")[4], jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) < 0).ToList();
        // Une societe entree en procedure collective depuis : la recherche de RIG v2 ne la prend plus non plus.
        var enProcedure = (await LireSur(rig, $"SELECT DISTINCT PRCLL_ID_DSRCS FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_DSRCS {filtre}")).Select(l => Cle(l)).ToHashSet();
        var sorties = comparables.Where(e => !refaits.Contains(e) && enProcedure.Contains(e.Split(" ; ")[0])).ToList();
        comparables = comparables.Except(sorties).ToList();
        var manquants = comparables.Where(e => !refaits.Contains(e)).ToList();
        exiger(comparables.Count >= 100 && manquants.Count == 0 && sorties.Count * 50 < comparables.Count, $"{comparables.Count - manquants.Count}/{comparables.Count} exercices créés par programme dans RIG v2, effacés puis refaits à l'identique (type, durée, clôture, limites d'assemblée et de dépôt) ; {sorties.Count} sociétés entrées en procédure collective depuis{(manquants.Count == 0 ? "" : $" ; {string.Join(" / ", manquants.Take(4))} ; refaits : {string.Join(" / ", refaits.Where(r => manquants.Take(4).Any(x => r.StartsWith(x.Split(" ; ")[0] + " ;", StringComparison.Ordinal))).Take(4))}")}");
        exiger(!coupe.Fini && fini.Fini && await m2.Compte("SELECT COUNT(*) FROM (SELECT IdDossier, DateCloture FROM rcs.Exercice WHERE Id > " + bornes + " GROUP BY IdDossier, DateCloture HAVING COUNT(*) > 1) AS x") == 0,
            $"coupé au 6e exercice puis repris : aucun exercice en double ({fini.Bilan})");
    }

    /// <summary>Les societes choisies, sous leurs noms du modele neuf : dossier, inscrit, exercices, mentions, dirigeants, procedures, et les listes de codes que la recherche lit.</summary>
    private static async Task SocietesAsync(Monde m, string filtre)
    {
        await m.Sql(m.Base, "DELETE FROM ref.FormeJuridique; DELETE FROM rcs.TypeMention;");
        await m.Copier("ref.FormeJuridique", "SELECT RTRIM(R_FORMEJURID_VALEUR) Code, ISNULL(NULLIF(R_FORMEJURID_LIBELLE_ECRAN, ''), R_FORMEJURID_VALEUR) Libelle, NULLIF(R_FORMEJURID_DCA_OBLIGATOIRE, '') DcaObligatoire, R_FORMEJURID_DELAI_TENUE_AGO_VARIABLE ADelaiTenueAgoVariable FROM dbo.FORME_JURIDIQUE_UTI");
        await m.Copier("rcs.TypeMention", "SELECT RTRIM(R_CODEMENTIO_VALEUR) Code, ISNULL(NULLIF(R_CODEMENTIO_LIBELLE_ECRAN, ''), R_CODEMENTIO_VALEUR) Libelle, R_CODEMENTIO_TYPE_MENTION Nature FROM dbo.CODE_MENTION");
        await m.Copier("jeu.SolutionV2", "SELECT * FROM dbo.CODE_SOLUTION");
        await m.Copier("jeu.MotifClotureV2", "SELECT * FROM dbo.CODE_CLOTURE");
        await m.Copier("jeu.ProcedureCollectiveV2", $"SELECT * FROM dbo.PROCEDURE_COLLECTIVE WHERE PRCLL_ID_DSRCS {filtre}");
        await m.Copier("rcs.Personne", $"SELECT DSSRC_ID_DSRCS Id, 'Morale' Nature FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS {filtre}");
        await m.Copier("rcs.Identite", $"SELECT DSSRC_ID_DSRCS Id, DSSRC_ID_DSRCS IdPersonne, CONVERT(bit, 1) EstCourante FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS {filtre}");
        await m.Copier("rcs.Dossier", $"SELECT DSSRC_ID_DSRCS Id, DSSRC_ID_DSRCS IdIdentite, 'Rcs' Genre, DSSRC_TYPE_RCS TypeRcs, DSSRC_NUM_GESTION NumeroGestion, CONVERT(date, DSSRC_DATE_IMMAT) DateImmatriculation, CONVERT(date, DSSRC_DATE_RADIATION) DateRadiation, DSSRC_ETAT_DOSSIER EtatDossier, DSSRC_PROCEDURE_PC ProcedureCollective FROM dbo.DOSSIER_RCS WHERE DSSRC_ID_DSRCS {filtre}");
        await m.Copier("jeu.InscritMoral", $"SELECT INSPM_ID_DSRCS IdDossier, ISNULL(NULLIF(INSPM_DENOMINATION_STATUT, ''), 'X') Denomination, NULLIF(RTRIM(INSPM_FORME_JURIDIQUE_UTI), '') FormeJuridique, INSPM_CLOTURE_STATUTAIRE ClotureStatutaire, INSPM_DELAI_TENUE_AGO DelaiAssemblee FROM dbo.INSCRIT_PM WHERE INSPM_ID_DSRCS {filtre}");
        await m.Copier("rcs.Exercice", $"SELECT EXRCC_ID_EXRCC Id, EXRCC_ID_DSRCS IdDossier, EXRCC_NUM_ORDRE Ordre, EXRCC_TYPE_EXERCICE TypeExercice, NULLIF(EXRCC_DUREE_EXERCICE, '') Duree, CONVERT(date, EXRCC_DATE_CLOTURE) DateCloture, CONVERT(date, EXRCC_DATE_LIMITE_AGO) DateLimiteAssemblee, CONVERT(date, EXRCC_LIMITE_DEPOT) DateLimiteDepot, EXRCC_DEPOSE EstDepose, EXRCC_ETAT_DCA EtatDca FROM dbo.EXERCICE WHERE EXRCC_ID_DSRCS {filtre}");
        await m.Copier("rcs.Mention", $"SELECT MNTOB_ID_MNOBS Id, MNTOB_ID_DSRCS IdDossier, 1 Ordre, RTRIM(MNTOB_CODE_MENTION) TypeMention, MNTOB_DIFFUSABLE EstDiffusable, CONVERT(bit, 0) EstDiffusableHistorique FROM dbo.MENTION_OBSERVATION WHERE MNTOB_ID_DSRCS {filtre}");
        await m.Copier("jeu.Dirigeant", $"SELECT DRGNT_ID_DRGNT Id, DRGNT_ID_DSRCS IdDossier, ISNULL(DRGNT_NUM_ORDRE, 1) Ordre, DRGNT_SUPPRIME EstSupprime, NULLIF(RTRIM(DRGNT_FONCTION_DIRIGEANT), '') Fonction FROM dbo.DIRIGEANT WHERE DRGNT_ID_DSRCS {filtre} AND DRGNT_FONCTION_DIRIGEANT IN ('ASNC', 'ASSO')");
        await m.Copier("jeu.DirigeantPhysique", $"SELECT DRGPP_ID_DRGNT Id, ISNULL(NULLIF(DRGPP_PATRONYME, ''), 'X') Patronyme FROM dbo.DIRIGEANT_PP JOIN dbo.DIRIGEANT ON DRGNT_ID_DRGNT = DRGPP_ID_DRGNT WHERE DRGNT_ID_DSRCS {filtre} AND DRGNT_FONCTION_DIRIGEANT IN ('ASNC', 'ASSO')");
        await m.Copier("jeu.DirigeantMoral", $"SELECT DRGPM_ID_DRGNT Id, ISNULL(NULLIF(DRGPM_DENOMINATION_STATUT, ''), 'X') Denomination, NULLIF(RTRIM(DRGPM_FORME_JURIDIQUE_UTI), '') FormeJuridique FROM dbo.DIRIGEANT_PM JOIN dbo.DIRIGEANT ON DRGNT_ID_DRGNT = DRGPM_ID_DRGNT WHERE DRGNT_ID_DSRCS {filtre} AND DRGNT_FONCTION_DIRIGEANT IN ('ASNC', 'ASSO')");
    }
}
