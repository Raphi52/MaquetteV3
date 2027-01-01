using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RigV3.Base;
using RigV3.Contrats.Socle;
using RigV3.Serveur;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;
using B = BancBodacc;
using Bdf = BancBanqueDeFrance;

// Section « RETOURS BODACC ET POLYNESIE » du banc des echanges (lot 14 du plan-9ec7f16d, 23/12/2026) : la V3 et le code de RIG v2 (OracleV2\OracleRetours.proj) sur les
// MEMES lignes et les MEMES fichiers.
//   1. LA DILA. Aucun fichier de retour n'est garde en base (l'EDI de la DILA n'est pas encore declare dans EDI_ENTRANT) : le fichier est RECONSTRUIT depuis de vraies
//      annonces publiees de la copie de dev, tirees au sort. Leur parution, numero et facture sont effaces des deux cotes, puis remis par le retour : on compare a la V2
//      ET aux vraies valeurs que la base avait. Les cas rares sont fabriques sur ces memes lignes (rejets, confirmatifs, avis rejoues, avis prealables, avis illisibles).
//   2. LA POLYNESIE, retours : huit vrais avis des quatre fichiers ITRetour2026* encore dans EDI_GREFFE_2025 (numeros et adresses publics du journal officiel).
//   3. LA POLYNESIE, envois : des annonces de la forme des vrais flux BOPF_IMMAT et BOPF_MODIF_RAD, noms remplaces ; avec RIGV3_BDF_REELS (cle « polynesie »), les vrais.
// Aucune donnee du greffe n'est affichee : un ecart dit la ligne et la colonne.
internal static class BancRetoursBodacc
{
    private const string Greffe = "3801", Papeete = "9871", Inconnu = "3801-BANC-INCONNU";

    private const string TablesEntrantesV2 = """
        CREATE TABLE dbo.FICHIER_ENTRANT (FICENT_ID_FICENT int IDENTITY(1, 1) NOT NULL PRIMARY KEY, FICENT_CODE_EDI varchar(20) NOT NULL, FICENT_ETAT int NOT NULL, FICENT_NOM_FICHIER varchar(128) NULL,
            FICENT_FICHIER varbinary(max) NULL, FICENT_DATE_TRAITEMENT datetime NULL, FICENT_ERREUR varchar(max) NULL);
        CREATE TABLE dbo.FLUX_ENTRANT (FLUENT_ID_FLUENT int IDENTITY(1, 1) NOT NULL PRIMARY KEY, FLUENT_CODE_EDI varchar(20) NOT NULL, FLUENT_CODE_GREFFE char(4) NOT NULL, FLUENT_ETAT int NOT NULL,
            FLUENT_FLUX varbinary(max) NULL, FLUENT_FLUX_TYPE varchar(3) NULL, FLUENT_REFERENCE varchar(1024) NULL, FLUENT_ID_FICENT int NULL, FLUENT_DATE_CREATION datetime NOT NULL,
            FLUENT_DATE_RIG datetime NULL, FLUENT_ERREUR varchar(max) NULL);
        """;

    private const string Colonnes = """
        BDCCR_ID_BDCRC, BDCCR_ETAT_BODACC, BDCCR_NUM_PARUTION, BDCCR_DATE_PUBLICITE, BDCCR_NUMERO_ANNONCE, BDCCR_NUM_FACTURE, BDCCR_DATE_FACTURE, BDCCR_MONTANT_FACTURE, BDCCR_DEVISE_FACTURE,
        BDCCR_URL_ANNONCE, BDCCR_IDENTIFIANT_REEMISSION, BDCCR_INFOG_ETAT, BDCCR_CONTROLE_QUALITE, BDCCR_CONTROLE_QUALITE_VERIFIE, BDCCR_MOTIF_REJET_BODACC_1, BDCCR_MOTIF_REJET_BODACC_2,
        BDCCR_COMMENTAIRE, BDCCR_NUM_BORDEREAU, BDCCR_ID_BRDRC, BDCCR_ETAT_XML, BDCCR_DATE_ENVOI, BDCCR_ID_BDCRC_AP
        """;

    private sealed class Mondes : IAsyncDisposable
    {
        public required BaseJetable V2Edi, V2, V2Pf, Commune, V3, V3Pf;
        public required BaseRig Base;
        public required CatalogueGreffes Catalogue;
        public required JournalErreurs Journal;
        public required string Authentification, Exe, Tmp;
        public async ValueTask DisposeAsync() { foreach (var b in new[] { V2Edi, V2, V2Pf, Commune, V3, V3Pf }) await b.DisposeAsync(); }
        public IConfiguration Config(params (string Cle, string? Valeur)[] cles)
            => new ConfigurationBuilder().AddInMemoryCollection(cles.Append((CatalogueGreffes.CleAuthentification, Authentification)).GroupBy(c => c.Item1).ToDictionary(g => g.Key, g => g.Last().Item2)).Build();
        public Task<(int Code, string Sortie)> Temoin(string faire, params string[] parametres) => B.Lancer(Exe, ["--edi", B.PourV2(V2Edi.Connexion), "--greffe", $"{Greffe}={B.PourV2(V2.Connexion)}",
            "--greffe", $"{Papeete}={B.PourV2(V2Pf.Connexion)}", "--actifs", $"{Greffe},{Papeete}", "--tmp", Tmp, .. parametres.SelectMany(p => new[] { "--param", p }), "--faire", faire], Encoding.UTF8);
    }

    public static async Task JouerAsync(string racine, string sourcesV2, Action<bool, string> exigerTout)
    {
        Console.WriteLine();
        Console.WriteLine("--- Retours BODACC (DILA, Polynesie) et envois de Polynesie (lot 14 du plan-9ec7f16d) ; vraies annonces publiees de la copie de dev, tirees au sort");
        void Exiger(bool ok, string quoi) => exigerTout(ok, "RETOURS : " + quoi);
        var exe = await Bdf.TemoinAsync(racine, sourcesV2, "OracleRetours", Exiger);
        if (exe == "") return;
        var tmp = Directory.CreateTempSubdirectory("EchangesRetours_").FullName;
        try
        {
            var commune = await BaseJetable.CreerAsync("RetoursCommune");
            var serveur = new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs()) { InitialCatalog = "" };
            var b = new BaseRig(commune.Connexion);
            await using var m = new Mondes
            {
                V2Edi = await BaseJetable.CreerAsync("RetoursV2Edi"), V2 = await BaseJetable.CreerAsync("RetoursV2G" + Greffe), V2Pf = await BaseJetable.CreerAsync("RetoursV2G" + Papeete), Commune = commune,
                V3 = await BaseJetable.CreerAsync("RetoursV3G" + Greffe), V3Pf = await BaseJetable.CreerAsync("RetoursV3G" + Papeete), Base = b, Authentification = serveur.ConnectionString, Exe = exe, Tmp = Path.Combine(tmp, "v2"),
                Catalogue = new CatalogueGreffes(b, new ConfigurationBuilder().AddInMemoryCollection([new(CatalogueGreffes.CleAuthentification, serveur.ConnectionString)]).Build()),
                Journal = new JournalErreurs(b, NullLogger<JournalErreurs>.Instance),
            };
            Directory.CreateDirectory(m.Tmp);
            foreach (var x in new[] { m.Commune, m.V3, m.V3Pf }) await Migrateur.AppliquerAsync(x.Connexion, Path.Combine(racine, "Base", "migrations"));
            await B.Sql(m.V2Edi.Connexion, TablesEntrantesV2 + string.Format(CultureInfo.InvariantCulture, Bdf.TablesEdiV2, 13405719));
            foreach (var (code, nom) in new[] { (Greffe, m.V3.Nom), (Papeete, m.V3Pf.Nom) })
                await B.Sql(m.Commune.Connexion, """
                    INSERT INTO soc.Greffe (CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe, EstBeta, EstOutreMer, Fuseau, ModifiePar, ModifieLe)
                    VALUES (@c, @c, @s, @c, @b, SYSDATETIME(), 0, 0, 'Romance Standard Time', 'banc', SYSDATETIME());
                    """, ("@c", code), ("@s", serveur.DataSource), ("@b", nom));
            await using (var cn = await m.Base.OuvrirAsync()) await FluxSortants.ReprendreNumerotationAsync(cn, 13405718, default);
            var source = Bdf.Source();
            await DilaAsync(m, source, tmp, Exiger);
            await RetoursPolynesieAsync(m, source, tmp, Exiger);
            await EnvoisPolynesieAsync(m, source, tmp, Exiger);
        }
        finally { try { Directory.Delete(tmp, true); } catch (IOException) { } }
    }

    private static ReceptionRetoursBodacc Reception(Mondes m, string dossier, params (string, string?)[] cles)
        => new(m.Catalogue, m.Base, new DistributeurNumeros(), m.Journal, new ReglagesSupervision(), m.Config([(EnvoiAnnoncesBodacc.CleGreffes, $"{Greffe},{Papeete}"), (ReceptionRetoursBodacc.CleDossier, dossier), .. cles]));

    private static async Task<string> Dues(Mondes m, ReceptionRetoursBodacc s, string greffe)
        => string.Join(",", await s.ChargesDuesAsync((await m.Catalogue.ListerAsync()).Single(f => f.Code == greffe), DateTime.UtcNow, default));

    private static Task Traiter(ReceptionRetoursBodacc s, string greffe, string charge) => s.TraiterAsync(new ElementFile(1, ReceptionRetoursBodacc.NomTraitement, greffe, charge, 0), default);

    private static string T(object? v) => v switch { null => "", byte[] o => Encoding.UTF8.GetString(o), DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), bool b => b ? "1" : "0", decimal d => d.ToString("G29", CultureInfo.InvariantCulture), _ => Convert.ToString(v, CultureInfo.InvariantCulture)! };

    private static List<string> Ecarts(IReadOnlyList<object?[]> v2, IReadOnlyList<object?[]> v3)
        => [.. v2.Count == v3.Count ? Array.Empty<string>() : [$"{v2.Count} lignes en V2, {v3.Count} en V3"],
            .. v2.Zip(v3).SelectMany(p => p.First.Select((v, i) => (v, i)).Where(c => T(c.v) != T(p.Second[c.i])).Select(c => $"ligne {T(p.First[0])}, colonne {c.i}"))];

    // ------------------------------------------------------------------------------------------------------------------ 1. la DILA

    private static async Task DilaAsync(Mondes m, string source, string tmp, Action<bool, string> exiger)
    {
        async Task<string> Ids(string sql) => string.Join(",", (await B.Lignes(source, sql)).Select(l => l[0]).Append(0));
        const string Publiee = "BDCCR_ETAT_BODACC IN ('5', '10') AND BDCCR_NUM_PARUTION IS NOT NULL AND BDCCR_DATE_PUBLICITE IS NOT NULL AND BDCCR_NUMERO_ANNONCE IS NOT NULL AND BDCCR_IDENTIFIANT_CLIENT LIKE '3801%' AND LEN(BDCCR_NUM_PARUTION) > 0 AND NOT EXISTS (SELECT 1 FROM BODACC AS x WHERE x.BDCCR_IDENTIFIANT_CLIENT = BODACC.BDCCR_IDENTIFIANT_CLIENT AND x.BDCCR_ID_BDCRC <> BODACC.BDCCR_ID_BDCRC)";
        const string Urgente = "(BDCCR_TYPE_BODACC = 'A0107' OR BDCCR_TYPE_BODACC LIKE 'A000%')";
        var ordinaires = await Ids($"SELECT TOP (250) BDCCR_ID_BDCRC FROM BODACC WHERE {Publiee} AND NOT {Urgente} ORDER BY {Bdf.AuSort("BDCCR_ID_BDCRC")}");
        var urgentes = await Ids($"SELECT BDCCR_ID_BDCRC FROM BODACC WHERE {Publiee} AND {Urgente}");
        var attente = await Ids($"SELECT TOP (12) BDCCR_ID_BDCRC FROM BODACC WHERE BDCCR_ETAT_BODACC = '2' ORDER BY {Bdf.AuSort("BDCCR_ID_BDCRC")}");
        var annonces = $"{ordinaires},{urgentes}";
        var actions = await Ids($"SELECT ACTRC_ID_ACTRC FROM ACTION_RCS WHERE ACTRC_ID_BDCRC IN ({annonces})");
        var dossiers = await Ids($"SELECT ACTRC_ID_DSRCS FROM ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({actions}) AND ACTRC_ID_DSRCS IS NOT NULL");
        var nonInscrits = await Ids($"SELECT ACTRC_ID_NINSC FROM ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({actions}) AND ACTRC_ID_NINSC IS NOT NULL");
        var demandes = await Ids($"SELECT DMND_ID_DMND FROM DEMANDE WHERE DMND_ID_ACTRC IN ({actions})");
        foreach (var (table, filtre) in new[]
        {
            // La liste d'abord : poser une personne y ajoute le code qui manque (BanqueDeFrance.cs, PoserAsync).
            ("CIVILITE", "1 = 1"),
            ("BODACC", $"BDCCR_ID_BDCRC IN ({annonces},{attente})"), ("ACTION_RCS", $"ACTRC_ID_ACTRC IN ({actions})"), ("DOSSIER_RCS", $"DSSRC_ID_DSRCS IN ({dossiers})"), ("INSCRIPTION_RCS", $"INSRC_ID_INSRC IN (SELECT ACTRC_ID_INSRC FROM ACTION_RCS WHERE ACTRC_ID_ACTRC IN ({actions}))"),
            ("INSCRIT_PM", $"INSPM_ID_DSRCS IN ({dossiers})"), ("INSCRIT_PP", $"INSPP_ID_DSRCS IN ({dossiers})"), ("NON_INSCRIT", $"NINSC_ID_NINSC IN ({nonInscrits})"),
            ("DEMANDE", $"DMND_ID_DMND IN ({demandes})"), ("LIGNE_EDITION", $"LGEDT_ID_DMND IN ({demandes})"), ("DEMANDE_EDITION", $"DMNED_ID_DMND IN ({demandes})"),
            ("INFO_DESTINATAIRE", $"INFDS_ID_INFDS IN (SELECT LGEDT_ID_INFDS FROM LIGNE_EDITION WHERE LGEDT_ID_DMND IN ({demandes}) UNION ALL SELECT DMNED_ID_INFDS FROM DEMANDE_EDITION WHERE DMNED_ID_DMND IN ({demandes}))"),
        })
            await Bdf.CopierAsync(source, m.V2.Connexion, m.V3.Connexion, table, filtre);
        // Ce que la V3 ecrit en plus de l'annonce : la demande, son arrivee, son rapport, le lot ouvert de la file des certificats.
        foreach (var t in new[] { "ARRIVEE", "LIGNE_RAPP_GENE", "FILE_EDITION", "TRAITEMENT_EDITION" }) await B.CopierStructure(source, "dbo." + t, m.V3.Connexion, "v2." + t);
        await B.CopierLignes(source, "dbo.FILE_EDITION", m.V3.Connexion, "v2.FILE_EDITION", "FLEDT_NOM_RIG = 'BODCP'");
        if (Convert.ToInt32(await B.Scalaire(m.V3.Connexion, "SELECT COUNT(*) FROM v2.FILE_EDITION"), CultureInfo.InvariantCulture) == 0) await B.Sql(m.V3.Connexion, "INSERT INTO v2.FILE_EDITION (FLEDT_NOM_RIG, FLEDT_IMPRESSION_AUTO) VALUES ('BODCP', 0)");
        await B.Sql(m.V3.Connexion, """
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(GETDATE()), 'LAQC', 2, 'D', 5, 1);
            INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut)
            VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), 'Numéro des arrivées, type Demande', 'LAQC', 2, 'A', '', 5, 1);
            """);

        // Les vraies valeurs, puis l'etat d'avant le retour : envoyee (2), un confirmatif sur neuf (4), une deja publiee sur dix-sept (le fichier est rejoue).
        var vraies = (await B.Lignes(source, $"SELECT {Colonnes}, BDCCR_IDENTIFIANT_CLIENT, BDCCR_TYPE_BODACC FROM BODACC WHERE BDCCR_ID_BDCRC IN ({annonces}) ORDER BY BDCCR_ID_BDCRC")).ToList();
        var parents = vraies.Where(l => (int)l[0]! % 13 != 0 && l[^1] is not null).Select(l => (int)l[0]!).Take(12).ToList();
        foreach (var (cn, s) in new[] { (m.V2.Connexion, "dbo"), (m.V3.Connexion, "v2") })
        {
            await B.Sql(cn, $"""
                UPDATE {s}.BODACC SET BDCCR_ETAT_BODACC = CASE WHEN BDCCR_ID_BDCRC % 17 = 0 THEN '5' WHEN BDCCR_ID_BDCRC % 9 = 0 THEN '4' ELSE '2' END, BDCCR_NUM_PARUTION = NULL, BDCCR_DATE_PUBLICITE = NULL, BDCCR_NUMERO_ANNONCE = NULL,
                       BDCCR_NUM_FACTURE = NULL, BDCCR_DATE_FACTURE = NULL, BDCCR_MONTANT_FACTURE = NULL, BDCCR_DEVISE_FACTURE = NULL, BDCCR_INFOG_ETAT = NULL, BDCCR_CONTROLE_QUALITE = NULL, BDCCR_CONTROLE_QUALITE_VERIFIE = 1,
                       BDCCR_IDENTIFIANT_REEMISSION = 'ANCIEN', BDCCR_NUM_BORDEREAU = '26BA/0001' WHERE BDCCR_ID_BDCRC IN ({annonces});
                """);
            var i = 0;
            foreach (var a in attente.Split(',').Where(x => x != "0")) await B.Sql(cn, $"UPDATE {s}.BODACC SET BDCCR_ETAT_BODACC = '12', BDCCR_ID_BDCRC_AP = {parents[i++ % parents.Count]} WHERE BDCCR_ID_BDCRC = {a}");
        }
        // Deux dossiers en attente de leur SIREN : absent, et provisoire. Leurs annonces suspendues vont a « attente SIREN » (7), pas a « a envoyer » (8).
        foreach (var (parent, v2, v3) in new[] { (parents[0], "DSSRC_SIREN = NULL", "Siren = NULL"), (parents[1], "DSSRC_SIREN_PROVISOIRE = 1", "EstSirenProvisoire = 1") })
        {
            await B.Sql(m.V2.Connexion, $"UPDATE dbo.DOSSIER_RCS SET {v2} WHERE DSSRC_ID_DSRCS = (SELECT TOP (1) ACTRC_ID_DSRCS FROM dbo.ACTION_RCS WHERE ACTRC_ID_BDCRC = {parent})");
            await B.Sql(m.V3.Connexion, $"UPDATE rcs.Dossier SET {v3} WHERE Id = (SELECT TOP (1) IdDossier FROM rcs.Action WHERE IdAnnonceBodacc = {parent})");
        }

        // Le fichier de la DILA (forme de Bodacc_Retour_V05.xsd) : un rejet sur treize, avec un, deux ou trois motifs ; un controle de qualite sur onze.
        static string E(object? v) => SecurityElement.Escape(T(v));
        static string Jour(object? v, object? defaut) => ((DateTime)(v ?? defaut)!).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string Avis(object?[] l)
        {
            var id = (int)l[0]!;
            var debut = $"<listeRetourAvis><identifiantClient>{E(l[^2])}</identifiantClient>";
            if (id % 13 == 0)
                return debut + (id % 2 == 0 ? $"<identifiantReemission>REEM-{id}</identifiantReemission>" : "") + "<avisRejete>" + string.Concat(Enumerable.Range(1, id % 3 + 1).Select(n => $"<motifRejet>Motif {n} é &amp; {id}</motifRejet>"))
                    + (id % 2 == 0 ? $"<commentairesRejet>Commentaire {id}</commentairesRejet>" : "") + "</avisRejete></listeRetourAvis>";
            return debut + $"<avisPublie><nomPublication>BODACC A</nomPublication><numeroParution>{E(l[2])}</numeroParution><dateParution>{Jour(l[3], null)}</dateParution><numeroAnnonce>{E(l[4])}</numeroAnnonce>"
                + (id % 5 == 0 ? $"<URL>https://www.bodacc.fr/banc/{id}</URL>" : "") + $"<numeroFacture>{E(l[5])}</numeroFacture><dateFacture>{Jour(l[6], l[3])}</dateFacture><montantFacture>{E(l[7] ?? 12.5)}</montantFacture><deviseFacture>{E(l[8] ?? "EUR")}</deviseFacture>"
                + (id % 11 == 0 ? $"<controleQualite>{new string('q', id % 2 == 0 ? 300 : 20)}</controleQualite>" : "") + "</avisPublie></listeRetourAvis>";
        }
        string Fichier(IEnumerable<string> avis) => $"<?xml version=\"1.0\" encoding=\"utf-8\"?><Retour_XML><versionSchema>V05</versionSchema><dateHeureEmission>2026-12-23T08:00:00</dateHeureEmission>{string.Concat(avis)}</Retour_XML>";
        const string Bon = "<numeroParution>1</numeroParution><dateParution>2026-12-22</dateParution><numeroAnnonce>1</numeroAnnonce><numeroFacture>1</numeroFacture><dateFacture>2026-12-22</dateFacture><montantFacture>1</montantFacture><deviseFacture>EUR</deviseFacture>";
        var moitie = vraies.Count / 2;
        var speciaux = new[]
        {
            $"<listeRetourAvis><identifiantClient>{Inconnu}</identifiantClient><avisPublie>{Bon}</avisPublie></listeRetourAvis>",
            $"<listeRetourAvis><identifiantClient>{E(vraies[0][^2])}</identifiantClient></listeRetourAvis>",
            $"<listeRetourAvis><avisPublie>{Bon}</avisPublie></listeRetourAvis>",
            $"<listeRetourAvis><identifiantClient>6901-INACTIF</identifiantClient><avisPublie>{Bon}</avisPublie></listeRetourAvis>",
        };
        var (xml, zip) = (Encoding.UTF8.GetBytes(Fichier(vraies.Take(moitie).Select(Avis))), Encoding.UTF8.GetBytes(Fichier(vraies.Skip(moitie).Select(Avis).Concat(speciaux))));
        using (var ms = new MemoryStream())
        {
            using (var a = new ZipArchive(ms, ZipArchiveMode.Create, true)) using (var s = a.CreateEntry("Retour2.xml").Open()) s.Write(zip);
            zip = ms.ToArray();
        }
        var illisible = Encoding.UTF8.GetBytes("<Retour_XML><listeRetourAvis>");
        var dossier = Path.Combine(tmp, "reception");
        Directory.CreateDirectory(Path.Combine(dossier, RetoursBodacc.CodeDila));
        foreach (var (nom, octets) in new[] { ("RETOUR1.xml", xml), ("RETOUR2.zip", zip), ("RETOUR3.xml", illisible) })
        {
            await B.Sql(m.V2Edi.Connexion, "INSERT INTO dbo.FICHIER_ENTRANT (FICENT_CODE_EDI, FICENT_ETAT, FICENT_NOM_FICHIER, FICENT_FICHIER) VALUES ('BODACC_RETOUR', 1, @n, @f)", ("@n", nom), ("@f", octets));
            await File.WriteAllBytesAsync(Path.Combine(dossier, RetoursBodacc.CodeDila, nom), octets);
        }

        // --- Les deux mondes.
        var (code, sortie) = await m.Temoin("dila");
        exiger(code == 0 && sortie.Contains("fichiers=2"), $"DILA : le code V2 traite 2 fichiers sur 3 (un illisible) et integre leurs avis ({B.Resume(sortie)})");
        var service = Reception(m, dossier);
        exiger(await Dues(m, Reception(m, "", (EnvoiAnnoncesBodacc.CleGreffes, "")), Greffe) == "" && await Dues(m, service, Greffe) == "recevoir" && await Dues(m, service, Papeete) == "",
            "la reception : rien n'est du sans reglage ; un fichier en attente est du une fois, pas une fois par greffe");
        await Traiter(service, Greffe, "recevoir");
        exiger(await Dues(m, service, Greffe) == "integrer" && !Directory.EnumerateFiles(Path.Combine(dossier, RetoursBodacc.CodeDila)).Any() && Directory.GetFiles(Path.Combine(dossier, RetoursBodacc.CodeDila, TransportFichiers.DossierRejetes)).Length == 2,
            "les fichiers recus sont ranges (l'illisible, et celui qui a un avis sans identifiant, a part) ; leurs avis sont a integrer");
        await Traiter(service, Greffe, "integrer");
        foreach (var l in await B.Lignes(m.Commune.Connexion, "SELECT TOP (3) Type, LEFT(Message, 400), LEFT(Pile, 900) FROM soc.ErreurTechnique WHERE Type IS NOT NULL")) Console.WriteLine("    RETOURS : panne : " + string.Join(" | ", l.Select(T)));

        var etats2 = await B.Lignes(m.V2.Connexion, $"SELECT {Colonnes} FROM dbo.BODACC ORDER BY 1");
        var etats3 = await B.Lignes(m.V3.Connexion, $"SELECT {Colonnes} FROM jeu.AnnonceV2 ORDER BY 1");
        var ecarts = Ecarts(etats2, etats3);
        var parEtat = string.Join(", ", etats3.GroupBy(l => T(l[1])).OrderBy(g => g.Key).Select(g => $"{g.Key} : {g.Count()}"));
        exiger(vraies.Count > 200 && ecarts.Count == 0 && new[] { "5", "7", "8", "9", "10" }.All(e => etats3.Any(l => T(l[1]) == e)),
            $"DILA : {vraies.Count} annonces et {etats3.Count - vraies.Count} suspendues, 22 colonnes chacune, V3 = V2 (etats {parEtat}){(ecarts.Count == 0 ? ", 0 ecart" : $" : {ecarts.Count} ecarts : {string.Join(" ; ", ecarts.Take(8))}")}");
        // La verite : ce que la base avait vraiment apres le retour de la DILA.
        var obtenus = etats3.ToDictionary(l => (int)l[0]!);
        var publiees = vraies.Where(l => (int)l[0]! % 13 != 0).ToList();
        var fideles = publiees.Count(v => Enumerable.Range(2, 7).All(i => v[i] is null || (v[i] is DateTime d ? d.Date == (DateTime)obtenus[(int)v[0]!][i]! : T(v[i]) == T(obtenus[(int)v[0]!][i]))));
        exiger(fideles == publiees.Count, $"DILA : {fideles} sur {publiees.Count} annonces retrouvent leur vraie parution, date, numero et facture de la copie de dev");
        var flux2 = await B.Lignes(m.V2Edi.Connexion, "SELECT FLUENT_REFERENCE, FLUENT_FLUX, RTRIM(FLUENT_CODE_GREFFE), FLUENT_ETAT, FLUENT_FLUX_TYPE, FLUENT_ERREUR FROM FLUX_ENTRANT WHERE FLUENT_CODE_EDI = 'BODACC_RETOUR' ORDER BY FLUENT_ID_FLUENT");
        var flux3 = await B.Lignes(m.Commune.Connexion, "SELECT Reference, Flux, CodeGreffe, Etat, Type, Erreur FROM edi.FluxEntrant WHERE CodeEdi = 'BODACC_RETOUR' ORDER BY Id");
        var ecartsFlux = Ecarts(flux2, flux3);
        exiger(ecartsFlux.Count == 0 && flux3.Count == vraies.Count + 3 && flux3.Count(l => (int)l[3]! == 7) == 1 && flux3.Count(l => (int)l[3]! == 1) == 1,
            $"DILA : {flux3.Count} avis recus, memes octets, references, etats et messages que la V2 (un inconnu en erreur, un d'un greffe inactif en attente){(ecartsFlux.Count == 0 ? ", 0 ecart" : $" : {ecartsFlux.Count} ecarts : {string.Join(" ; ", ecartsFlux.Take(6))}")}");

        // Les certificats de parution : ce que le code V2 demande, ce que la V3 a mis dans la file.
        var demandes2 = Regex.Split(sortie.ReplaceLineEndings("\n"), @"(?m)^(?=DEMANDE\|)").Skip(1).Select(d => string.Join("\n", d.Split('\n').Where(l => l.StartsWith("DEMANDE|", StringComparison.Ordinal) || l.StartsWith("LIGNE|", StringComparison.Ordinal)))).Order(StringComparer.Ordinal).ToList();
        var demandes3 = (await B.Lignes(m.V3.Connexion, """
            SELECT d.DMND_ID_DMND, CONCAT('DEMANDE|', d.DMND_CODE_PROSS, '|', d.DMND_NOM, '|', d.DMND_NUM_INDICATIF, '|', d.DMND_ID_DSRCS, '|', d.DMND_ID_AUTRE, '|', d.DMND_ID_ACTRC, '|', CONVERT(int, d.DMND_ARRIVEE_SAISIE)),
                   CONCAT('LIGNE|', l.LGEDT_CODE_MODELE_DOC, '|', l.LGEDT_NUM_ORDRE, '|', l.LGEDT_DESTINATION_PHYSIQUE, '|', l.LGEDT_SCEAU, '|', CONVERT(int, l.LGEDT_RECTO_VERSO), '|', CONVERT(int, l.LGEDT_DIFFERE), '|', l.LGEDT_TRANSMISSION, '|',
                          i.INFDS_NOM_DESTINATAIRE, '|', i.INFDS_TRANSMISSION, '|', REPLACE(REPLACE(ISNULL(i.INFDS_BLOC_ADRESSE, ''), CHAR(13), '\r'), CHAR(10), '\n'))
            FROM jeu.DemandeV2 AS d JOIN v2.LIGNE_EDITION AS l ON l.LGEDT_ID_DMND = d.DMND_ID_DMND JOIN v2.INFO_DESTINATAIRE AS i ON i.INFDS_ID_INFDS = l.LGEDT_ID_INFDS
            WHERE d.DMND_CODE_PROSS IN ('LBODCP', 'BODCP') AND d.DMND_DATE_CREATION >= CONVERT(date, GETDATE()) ORDER BY d.DMND_ID_DMND, l.LGEDT_NUM_ORDRE
            """)).GroupBy(l => (int)l[0]!).Select(g => T(g.First()[1]) + "\n" + string.Join("\n", g.Select(l => T(l[2])))).Order(StringComparer.Ordinal).ToList();
        var differentes = demandes2.Except(demandes3).Concat(demandes3.Except(demandes2)).ToList();
        exiger(demandes3.Count > 20 && demandes2.Count == demandes3.Count && differentes.Count == 0,
            $"certificats de parution : {demandes3.Count - 1} annonces urgentes et la liste du jour, demandes V3 = decisions de la V2 (nom, numero, liens, lettre et certificat, sceau, recto verso, adresse de la formalite){(differentes.Count == 0 ? ", 0 ecart" : $" : {demandes2.Count} en V2, {demandes3.Count} en V3, {differentes.Count} differentes ; premiere differe au caractere {demandes2.Zip(demandes3).Where(p => p.First != p.Second).Select(p => p.First.Zip(p.Second).TakeWhile(c => c.First == c.Second).Count()).FirstOrDefault()}")}");
        exiger(Convert.ToInt32(await B.Scalaire(m.V3.Connexion, "SELECT COUNT(*) FROM v2.TRAITEMENT_EDITION WHERE TRTED_CLOTURE = 0"), CultureInfo.InvariantCulture) == 1
               && Convert.ToInt32(await B.Scalaire(m.V3.Connexion, "SELECT COUNT(*) FROM v2.INFO_DESTINATAIRE WHERE INFDS_ID_TRTED = (SELECT FLEDT_ID_TRTED FROM v2.FILE_EDITION WHERE FLEDT_NOM_RIG = 'BODCP')"), CultureInfo.InvariantCulture) == demandes3.Count,
            "certificats de parution : tous dans le meme lot ouvert de la file BODCP ; rien n'est imprime");

        // Le meme fichier revient : rien. Une panne au milieu : ni annonce ni certificat, puis tout au passage suivant.
        await File.WriteAllBytesAsync(Path.Combine(dossier, RetoursBodacc.CodeDila, "RETOUR1-bis.xml"), xml);
        await Traiter(service, Greffe, "recevoir");
        exiger(await Dues(m, service, Greffe) == "" && Convert.ToInt32(await B.Scalaire(m.Commune.Connexion, "SELECT COUNT(*) FROM edi.FluxEntrant WHERE CodeEdi = 'BODACC_RETOUR'"), CultureInfo.InvariantCulture) == flux3.Count,
            "le meme fichier recu deux fois n'est pas repris : aucun avis, aucun certificat de plus");
        // Une annonce qui vient d'avoir son certificat (une annonce urgente sans formalite n'en a pas, dans la V2 non plus).
        var avecCertificat = (int)(await B.Scalaire(m.V3.Connexion, "SELECT TOP (1) a.IdAnnonceBodacc FROM jeu.DemandeV2 AS d JOIN rcs.Action AS a ON a.Id = d.DMND_ID_ACTRC WHERE d.DMND_CODE_PROSS = 'BODCP' AND d.DMND_DATE_CREATION >= CONVERT(date, GETDATE()) ORDER BY 1"))!;
        var temoinPanne = vraies.First(l => (int)l[0]! == avecCertificat);
        await B.Sql(m.V3.Connexion, $"UPDATE jeu.AnnonceV2 SET BDCCR_ETAT_BODACC = '2', BDCCR_NUM_PARUTION = NULL WHERE BDCCR_ID_BDCRC = {temoinPanne[0]}");
        await B.Sql(m.V3.Connexion, "UPDATE v2.FILE_EDITION SET FLEDT_NOM_RIG = 'ABSENTE'");
        await File.WriteAllTextAsync(Path.Combine(dossier, RetoursBodacc.CodeDila, "RETOUR4.xml"), Fichier([Avis(temoinPanne)]));
        await Traiter(service, Greffe, "recevoir");
        await Traiter(service, Greffe, "integrer");
        async Task<string> Etat() => T(await B.Scalaire(m.V3.Connexion, $"SELECT BDCCR_ETAT_BODACC FROM jeu.AnnonceV2 WHERE BDCCR_ID_BDCRC = {temoinPanne[0]}"));
        async Task<int> Certificats() => Convert.ToInt32(await B.Scalaire(m.V3.Connexion, "SELECT COUNT(*) FROM jeu.DemandeV2 WHERE DMND_CODE_PROSS = 'BODCP' AND DMND_DATE_CREATION >= CONVERT(date, GETDATE())"), CultureInfo.InvariantCulture);
        var (panneEtat, panneCertificats, encore) = (await Etat(), await Certificats(), await Dues(m, service, Greffe));
        await B.Sql(m.V3.Connexion, "UPDATE v2.FILE_EDITION SET FLEDT_NOM_RIG = 'BODCP'");
        await Traiter(service, Greffe, "integrer");
        exiger(panneEtat == "2" && panneCertificats == demandes3.Count - 1 && encore == "integrer" && await Etat() == "5" && await Certificats() == demandes3.Count,
            "panne des certificats : l'annonce reste a integrer, rien a moitie ; au passage suivant, elle est publiee avec son certificat (la V2 perdait le certificat)");
    }

    // ------------------------------------------------------------------------------------------------------------------ 2. les retours de Polynesie

    private static async Task RetoursPolynesieAsync(Mondes m, string source, string tmp, Action<bool, string> exiger)
    {
        // Deux vrais avis de chacun des fichiers ITRetour2026020400018, 0500019, 0900020 et 0900021 : identifiant, parution, date, annonce, adresse.
        (string Id, string Parution, string Le, int Annonce, int Url)[] reels =
        [
            ("98710000011841", "05260025", "2026-02-04", 51442431, 287366), ("98710000012176", "05260025", "2026-02-04", 71031875, 287367), ("98710000012032", "06260026", "2026-02-05", 67598348, 287601), ("98710000011612", "06260026", "2026-02-05", 93855301, 287602),
            ("98710000012891", "06260027", "2026-02-09", 87287976, 288065), ("98710000013240", "06260027", "2026-02-09", 1019855, 288066), ("98710000013398", "06260028", "2026-02-09", 91498093, 288460), ("98710000012842", "06260028", "2026-02-09", 53904603, 288461),
        ];
        string Publie((string Id, string Parution, string Le, int Annonce, int Url) a) => $"""
              <listeRetourAvis>
                <identifiantClient>{a.Id}</identifiantClient>
                <identifiantReemission>REEM-001</identifiantReemission>
                <avisPublie>
                  <typeBOPF>A</typeBOPF>
                  <numeroParution>{a.Parution}</numeroParution>
                  <dateParution>{a.Le}</dateParution>
                  <numeroAnnonce>{a.Annonce}</numeroAnnonce>
                  <URL>http://lexpol.cloud.pf/LexpolAfficheAnnonceDetail.php?t={a.Url}</URL>
                  <numeroFacture>0</numeroFacture>
                  <dateFacture>{a.Le}</dateFacture>
                  <montantFacture>0.00</montantFacture>
                  <deviseFacture>XPF</deviseFacture>
                  <controleQualite>OK</controleQualite>
                </avisPublie>
              </listeRetourAvis>
            """;
        string Rejete(string id, params string[] motifs) => $"<listeRetourAvis><identifiantClient>{id}</identifiantClient><identifiantReemission>REEM-001</identifiantReemission><avisRejete>{string.Concat(motifs.Select(x => $"<motifRejet>{x}</motifRejet>"))}</avisRejete></listeRetourAvis>";
        byte[] Fichier(params string[] avis) => Encoding.UTF8.GetBytes("<Retour_XML>\n  <versionSchema>V01</versionSchema>\n  <dateHeureEmission>2026-02-09T15:18:18</dateHeureEmission>\n" + string.Join("\n", avis) + "\n</Retour_XML>");
        foreach (var (cn, s) in new[] { (m.V2Pf.Connexion, "dbo"), (m.V3Pf.Connexion, "v2") })
        {
            await B.CopierStructure(source, "dbo.BODACC", cn, s + ".BODACC");
            var n = 1000;
            foreach (var id in reels.Select(r => r.Id).Append("98710000099991").Append("98710000099992"))
                await B.Sql(cn, $"SET IDENTITY_INSERT {s}.BODACC ON; INSERT INTO {s}.BODACC (BDCCR_ID_BDCRC, BDCCR_ETAT_BODACC, BDCCR_IDENTIFIANT_CLIENT, BDCCR_TYPE_BODACC, BDCCR_BODACC_PREALABLE, BDCCR_ETAT_ELECT, BDCCR_AP_SUR_NI, BDCCR_CONTROLE_QUALITE_VERIFIE, BDCCR_NUM_BORDEREAU) VALUES ({++n}, '2', '{id}', 'A0010', 0, 0, 0, 0, '26BA/0001');");
        }
        const string Schema = @"\\ged2\Schema_RIG_XSD$\BOPF\BOPF_Retour_v01.xsd";
        var dossier = Path.Combine(tmp, "reception-pf");
        Directory.CreateDirectory(Path.Combine(dossier, RetoursBodacc.CodePolynesie));
        foreach (var (nom, octets) in new[] { ("ITRetour1.xml", Fichier([.. reels.Select(Publie), Rejete("98710000099991", "Premier motif", "Second motif")])), ("ITRetour2.xml", Fichier(Publie(reels[0]).Replace("<deviseFacture>XPF", "<deviseFacture>ECUS"))) })
        {
            await B.Sql(m.V2Edi.Connexion, "INSERT INTO dbo.FICHIER_ENTRANT (FICENT_CODE_EDI, FICENT_ETAT, FICENT_NOM_FICHIER, FICENT_FICHIER) VALUES ('BOPF_RETOUR', 1, @n, @f)", ("@n", nom), ("@f", octets));
            await File.WriteAllBytesAsync(Path.Combine(dossier, RetoursBodacc.CodePolynesie, nom), octets);
        }
        var (code, sortie) = await m.Temoin("retours-polynesie", "BOPF_RETOUR:SchemaValidateur=" + Schema);
        var service = Reception(m, dossier);
        // Le schema du retour ne se lit pas (partage coupe) : le fichier attend, il n'est ni inscrit ni range parmi les rejetes ; jumeau : le passage suivant.
        await Traiter(Reception(m, dossier, (ReceptionRetoursBodacc.CleSchemaPolynesie, Path.Combine(tmp, "coupe", "retour.xsd"))), Greffe, "recevoir");
        exiger(Directory.GetFiles(Path.Combine(dossier, RetoursBodacc.CodePolynesie)).Length == 2 && await B.Scalaire(m.Commune.Connexion, "SELECT TOP (1) 1 FROM edi.FichierEntrant WHERE CodeEdi = 'BOPF_RETOUR'") is null
               && await B.Scalaire(m.Commune.Connexion, "SELECT COUNT(*) FROM soc.ErreurTechnique WHERE Message LIKE 'BOPF_RETOUR, fichier%ne se lit pas%'") is 1,
            "Polynesie : schema du retour illisible, les fichiers restent en attente, une seule erreur");
        await Traiter(service, Greffe, "recevoir");
        await Traiter(service, Papeete, "integrer");
        var ecarts = Ecarts(await B.Lignes(m.V2Pf.Connexion, $"SELECT {Colonnes} FROM dbo.BODACC ORDER BY 1"), await B.Lignes(m.V3Pf.Connexion, $"SELECT {Colonnes} FROM jeu.AnnonceV2 ORDER BY 1"));
        var flux = Ecarts(await B.Lignes(m.V2Edi.Connexion, "SELECT FLUENT_REFERENCE, RTRIM(FLUENT_CODE_GREFFE), FLUENT_ETAT, FLUENT_FLUX_TYPE, FLUENT_ERREUR FROM FLUX_ENTRANT WHERE FLUENT_CODE_EDI = 'BOPF_RETOUR' ORDER BY FLUENT_ID_FLUENT"),
                          await B.Lignes(m.Commune.Connexion, "SELECT Reference, CodeGreffe, Etat, Type, Erreur FROM edi.FluxEntrant WHERE CodeEdi = 'BOPF_RETOUR' ORDER BY Id"));
        exiger(code == 0 && ecarts.Count == 0 && flux.Count == 0 && Convert.ToInt32(await B.Scalaire(m.V3Pf.Connexion, "SELECT COUNT(*) FROM jeu.AnnonceV2 WHERE BDCCR_ETAT_BODACC = '5' AND BDCCR_URL_ANNONCE LIKE 'http://lexpol%'"), CultureInfo.InvariantCulture) == 8,
            $"Polynesie : 8 vrais avis publies et un rejet (deux motifs), annonces et flux V3 = V2 ({B.Resume(sortie)}){(ecarts.Count + flux.Count == 0 ? ", 0 ecart" : " : " + string.Join(" ; ", ecarts.Concat(flux).Take(8)))}");
        var fichiers = Ecarts(await B.Lignes(m.V2Edi.Connexion, "SELECT FICENT_NOM_FICHIER, FICENT_ETAT FROM FICHIER_ENTRANT WHERE FICENT_CODE_EDI = 'BOPF_RETOUR' ORDER BY 1"), await B.Lignes(m.Commune.Connexion, "SELECT Nom, Etat FROM edi.FichierEntrant WHERE CodeEdi = 'BOPF_RETOUR' ORDER BY 1"));
        exiger(Convert.ToInt32(await B.Scalaire(m.Commune.Connexion, "SELECT Etat FROM edi.FichierEntrant WHERE Nom = 'ITRetour2.xml'"), CultureInfo.InvariantCulture) == 7,
            $"Polynesie : un fichier hors du schema est refuse en entier ({(fichiers.Count == 0 ? "comme la V2" : "la V2 : " + string.Join(" ; ", fichiers))})");
        await File.WriteAllBytesAsync(Path.Combine(dossier, RetoursBodacc.CodePolynesie, "ITRetour3.xml"), Fichier(Rejete("98710000099992", "Un seul motif")));
        await Traiter(service, Greffe, "recevoir");
        await Traiter(service, Papeete, "integrer");
        exiger(string.Join("|", (await B.Lignes(m.V3Pf.Connexion, "SELECT BDCCR_ETAT_BODACC, BDCCR_MOTIF_REJET_BODACC_1, BDCCR_MOTIF_REJET_BODACC_2 FROM jeu.AnnonceV2 WHERE BDCCR_IDENTIFIANT_CLIENT = '98710000099992'"))[0].Select(T)) == "9|Un seul motif|",
            "Polynesie : un rejet a un seul motif est integre (la V2 leve sur le second motif absent, BodaccPFRetourEdiEntrant.cs)");
    }

    // ------------------------------------------------------------------------------------------------------------------ 3. les envois de Polynesie

    private static async Task EnvoisPolynesieAsync(Mondes m, string source, string tmp, Action<bool, string> exiger)
    {
        const string Tribunal = "<numeroGreffe>9871</numeroGreffe><numeroDepartement>987</numeroDepartement><tribunal><typeTribunal>Greffe du Tribunal Mixte de Commerce</typeTribunal><nomTribunal>de Papeete</nomTribunal></tribunal>";
        const string Facturation = "<facturation><dateDepotAvis>2025-12-16</dateDepotAvis><montantTarif>0.00</montantTarif><devise>XPF</devise></facturation>";
        static string Rcs(string numero, string statut) => $"<inscriptionRCS><numeroImmatriculation><numeroIdentification>{numero}</numeroIdentification><codeRCS>RCS</codeRCS><nomGreffeImmat>Papeete</nomGreffeImmat><statutRCS>{statut}</statutRCS></numeroImmatriculation></inscriptionRCS>";
        string Immat(string id) => $"<annonce><identifiantClient>{id}</identifiantClient><dossier>{Tribunal}<personnePhysique><nom>BANC</nom><prenom>Éloïse</prenom><prenom>Ana</prenom><nomUsage>BANC</nomUsage><nomCommercial>FARE BANC</nomCommercial>{Rcs("25 2449 A", "A")}</personnePhysique></dossier>{Facturation}<acte><creation><categorieCreation>Immatriculation d'une personne physique suite à création d'un établissement principal</categorieCreation><dateCommencementActivite>2026-01-01</dateCommencementActivite></creation></acte><etablissement><activite>Location saisonnière</activite><adresse><nomVoie>N°303 Immeuble Banc</nomVoie><codePostal>98713</codePostal><ville>Papeete</ville></adresse></etablissement></annonce>";
        string Modif(string id) => $"<annonce><identifiantClient>{id}</identifiantClient><dossier>{Tribunal}<personneMorale><denomination>BANC &amp; FILS</denomination><formeJuridique>Société à Responsabilité Limitée</formeJuridique>{Rcs("12 259 B", "B")}</personneMorale></dossier><acte><modificationsGenerales><descriptif>Nouveau siège.</descriptif></modificationsGenerales></acte>{Facturation}</annonce>";
        var lignes = new List<(int Id, string Type, string Bordereau, string Annonce, string Xml, string Identifiant)>
        {
            (2001, "A0010", "A", "C", Immat("98710000002001"), "98710000002001"), (2002, "A0010", "A", "C", Immat("98710000002002"), "98710000002002"), (2003, "B0003", "B", "C", Modif("98710000002003"), "98710000002003"),
            (2004, "A0010", "A", "C", "<annonce><identifiantClient>98710000002004</identifiantClient></annonce>", "98710000002004"), (2005, "A0010", "A", "X", Immat("98710000002005"), "98710000002005"),
        };
        var reels = Environment.GetEnvironmentVariable("RIGV3_BDF_REELS") is { Length: > 0 } f ? JsonNode.Parse(File.ReadAllText(f))?["polynesie"]?.AsArray() : null;
        foreach (var r in reels ?? [])
            lignes.Add(((int)r!["id"]!, (string)r["type"]!, ((string)r["type"]!)[..1], "C", (string)r["annonce"]!, (string)r["identifiant"]!));
        foreach (var (cn, s) in new[] { (m.V2Pf.Connexion, "dbo"), (m.V3Pf.Connexion, "v2") })
        {
            await B.CopierStructure(source, "dbo.BORDEREAU", cn, s + ".BORDEREAU");
            foreach (var (id, type) in new[] { (1, "A"), (2, "B") })
                await B.Sql(cn, $"SET IDENTITY_INSERT {s}.BORDEREAU ON; INSERT INTO {s}.BORDEREAU (BRDRC_ID_BRDRC, BRDRC_ID_DMND, BRDRC_NUMERO_BORDEREAU, BRDRC_TYPE_BODACC, BRDRC_NOMBRE, BRDRC_ETAT_XML) VALUES ({id}, 0, '26B{type}/0001', '{type}', 3, '2');");
            foreach (var l in lignes)
                await B.Sql(cn, $"SET IDENTITY_INSERT {s}.BODACC ON; INSERT INTO {s}.BODACC (BDCCR_ID_BDCRC, BDCCR_ID_BRDRC, BDCCR_ETAT_BODACC, BDCCR_ETAT_XML, BDCCR_IDENTIFIANT_CLIENT, BDCCR_TYPE_BODACC, BDCCR_TYPE_ANNONCE, BDCCR_FLUX_XML, BDCCR_BODACC_PREALABLE, BDCCR_ETAT_ELECT, BDCCR_AP_SUR_NI, BDCCR_CONTROLE_QUALITE_VERIFIE) VALUES (@id, @b, '2', '1', @i, @t, @a, @x, 0, 0, 0, 0);",
                    ("@id", l.Id), ("@b", l.Bordereau == "A" ? 1 : 2), ("@i", l.Identifiant), ("@t", l.Type), ("@a", l.Annonce), ("@x", l.Xml));
        }
        foreach (var (table, neuve) in new[] { ("TYPE_BODACC", false), ("ACTION_RCS", true), ("DOSSIER_RCS", true), ("INSCRIPTION_RCS", true) })
        {
            await B.CopierStructure(source, "dbo." + table, m.V2Pf.Connexion, "dbo." + table);
            if (!neuve) await Bdf.CopierAsync(source, m.V2Pf.Connexion, m.V3Pf.Connexion, table, "1 = 1");
        }
        const string Xsd = @"\\ged2\Schema_RIG_XSD$\BOPF";
        var (code, sortie) = await m.Temoin("envois-polynesie", $"BOPF_IMMAT:SchemaValidateur={Xsd}\\BOPF_Immat_v01.xsd", "BOPF_IMMAT:VersionSchema=V01", $"BOPF_MODIF_RAD:SchemaValidateur={Xsd}\\BOPF_ModifRad_v01.xsd", "BOPF_MODIF_RAD:VersionSchema=V01");
        exiger(code == 0 && sortie.Contains("fichiers=2") && sortie.Contains("procedures=0"), $"Polynesie : le code V2 extrait et construit ses deux fichiers ; ses procedures collectives : aucune, sa requete est refusee par SQL Server ({B.Resume(sortie)})");
        var horloge = new Bdf.Horloge();
        var depot = Path.Combine(tmp, "sortie-pf");
        var envoi = new EnvoiAnnoncesBodacc(m.Catalogue, m.Base, m.Journal, new ReglagesSupervision(), m.Config((EnvoiAnnoncesBodacc.CleGreffes, Papeete), (EnvoiAvisRcsBanqueDeFrance.CleDossierSortie, depot)), NullLogger<EnvoiAnnoncesBodacc>.Instance, horloge);
        DateTime Utc(int h, int mn) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(DateTime.Today.AddHours(h).AddMinutes(mn), DateTimeKind.Unspecified), TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time"));
        foreach (var (h, mn, charge) in new[] { (21, 1, EnvoiAnnoncesBodacc.ChargeExtraire), (21, 6, EnvoiAnnoncesBodacc.ChargeConstruire) })
        {
            horloge.Utc = Utc(h, mn);
            await envoi.TraiterAsync(new ElementFile(1, EnvoiAnnoncesBodacc.NomTraitement, Papeete, charge, 0), default);
        }
        // L'heure d'emission est celle de chaque passage : elle seule est ecartee.
        // Le message d'un avis refuse par le schema est celui de .NET (en francais et mis en page par RigXml dans la V2) : sa presence se compare, pas ses mots.
        static object?[] Message(object?[] l) { if (T(l[6]).Contains("RIG.XML.RigXml", StringComparison.Ordinal)) l[6] = "refuse par le schema"; return l; }
        static object?[] SansHeure(object?[] l) => [.. l.Select(v => v is byte[] o ? Regex.Replace(Encoding.UTF8.GetString(o), "<dateHeureEmission>[^<]*", "<dateHeureEmission>") : v)];
        var f2 = (await B.Lignes(m.V2Edi.Connexion, "SELECT FLUSOR_RIG_ID, FLUSOR_CODE_EDI, FLUSOR_ETAT, FLUSOR_FLUX_TYPE, FLUSOR_REFERENCE, FLUSOR_ID_FICSOR, FLUSOR_ERREUR, FLUSOR_FLUX FROM FLUX_SORTANT WHERE FLUSOR_CODE_EDI LIKE 'BOPF%' ORDER BY 1")).Select(SansHeure).Select(Message).ToList();
        var f3 = (await B.Lignes(m.Commune.Connexion, "SELECT RigId, CodeEdi, Etat, Type, Reference, IdFichier, Erreur, Flux FROM edi.FluxSortant WHERE CodeEdi LIKE 'BOPF%' ORDER BY 1")).Select(SansHeure).Select(Message).ToList();
        var g2 = (await B.Lignes(m.V2Edi.Connexion, "SELECT FICSOR_ID_FICSOR, FICSOR_CODE_EDI, FICSOR_ETAT, FICSOR_FICHIER_TYPE, FICSOR_NOM_FICHIER, FICSOR_FICHIER FROM FICHIER_SORTANT WHERE FICSOR_CODE_EDI LIKE 'BOPF%' ORDER BY 1")).Select(SansHeure).ToList();
        var g3 = (await B.Lignes(m.Commune.Connexion, "SELECT Id, CodeEdi, 1, Type, Nom, Contenu FROM edi.FichierSortant WHERE CodeEdi LIKE 'BOPF%' ORDER BY 1")).Select(SansHeure).ToList();
        var ecarts = Ecarts(f2, f3).Select(e => "flux " + e).Concat(Ecarts(g2, g3).Select(e => "fichier " + e)).ToList();
        exiger(f3.Count == lignes.Count && g3.Count == 2 && ecarts.Count == 0 && f3.Count(l => (int)l[2]! == 6) == 2,
            $"Polynesie : {f3.Count} annonces et {g3.Count} fichiers V3 = V2, octet a octet hors heure d'emission (deux annonces invalides en erreur des deux cotes){(ecarts.Count == 0 ? ", 0 ecart" : " : " + string.Join(" ; ", ecarts.Take(8)))}");
        if (reels is null) { Console.WriteLine("    RETOURS : vrais envois de Polynesie non joues (RIGV3_BDF_REELS)."); return; }
        var identiques = 0;
        foreach (var r in reels)
        {
            var octets = (byte[])(await B.Scalaire(m.Commune.Connexion, $"SELECT Flux FROM edi.FluxSortant WHERE CodeEdi LIKE 'BOPF%' AND RigId = {r!["id"]}"))!;
            var texte = Regex.Replace(Encoding.UTF8.GetString(octets), "<dateHeureEmission>[^<]*", "<dateHeureEmission>" + (string)r["emission"]!);
            if (Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texte))) == (string)r["sha"]!) identiques++;
        }
        exiger(identiques == reels.Count, $"Polynesie : {identiques} sur {reels.Count} VRAIS flux envoyes par RIG v2 (Papeete, 02/02/2026) refaits a l'octet pres, a leur heure d'emission");
    }
}
