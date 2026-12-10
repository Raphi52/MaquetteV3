using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Socle.EcransMain;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Paramètres » (PROC_PARAMETRES, Pont/EcranParametres.cs), écran NEUF de la V3 : le choix du scanner de l'agent (demandes du 09 et du
/// 10/12/2026). Le détail des règles (rouge, motifs, refus) est prouvé par tests/EcransMainBaseCheck/Scanners.cs ; ici, le parcours.
///
/// LES DONNÉES : les scanners de la table SCANNER du greffe (v2.SCANNER, LectureScanners.cs), lus par le pont (ScannersAsync) -- ceux du
/// Jeu ci-dessous, activé puis désactivé, par libellé. Le poste et le ping sont simulés : le banc ne dépend ni des scanners de la
/// machine ni du réseau.
/// LE GESTE : choisir un scanner (ChoisirAsync), retenu pour l'agent PUIS écrit dans SA fiche RIG v2 (UTLST_SCANNER_DEFAUT et
/// UTLST_ID_SCANNER_DEFAUT, Serveur/Socle/EcransMain/EcritureScannerDefaut.cs). Le catalogue du banc désigne une base RIG v2 qui
/// n'existe pas (« RIG_BANC_&lt;greffe&gt; ») : la sonde crée une base RIG v2 jetable, la désigne au catalogue le temps du geste,
/// puis remet le catalogue et supprime la base. Relu : la fiche RIG v2 de l'agent porte le nom et le numéro du scanner, celle d'un
/// autre agent n'a pas bougé. Jumeau refusé : un nom plus long que la colonne (100), rien d'écrit.
/// </summary>
public sealed class SondeParametres : ISondeEcran
{
    private const string Agent = "sonde.parametres";
    private const string Choisi = "DR-S150 SONDE01:10.98.0.1";

    public string Code => "PROC_PARAMETRES";

    public string? Jeu => $"""
        IF OBJECT_ID(N'v2.SCANNER') IS NULL
            CREATE TABLE v2.SCANNER (SCANR_ID_SCANR int NOT NULL PRIMARY KEY, SCANR_LIBELLE varchar(100) NULL, SCANR_NOM varchar(200) NULL,
                                     SCANR_ENABLED bit NULL);
        INSERT INTO v2.SCANNER (SCANR_ID_SCANR, SCANR_LIBELLE, SCANR_NOM, SCANR_ENABLED) VALUES
            (2600601, 'Sonde accueil', '{Choisi}', 1),
            (2600602, 'Sonde copieur', 'WIA-Sonde Copieur', 0);
        INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
        SELECT TOP 1 '{Agent}', 'PARAMETRES', 'Sonde', 'SPARAM', 'M.', CodeGreffe, Id, 0 FROM soc.Service ORDER BY Id;
        INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte WHERE CompteWindows = '{Agent}';
        """;

    private static Task<LectureScannersPoste> PosteVide(CancellationToken _) => Task.FromResult(new LectureScannersPoste([], null));

    private static Task<IReadOnlyDictionary<string, bool>> ToutRepond(IEnumerable<string> adresses, CancellationToken _)
        => Task.FromResult<IReadOnlyDictionary<string, bool>>(adresses.Distinct().ToDictionary(a => a, _ => true));

    public Task<PreuveSonde>? DonneesAsync(ContexteSonde c) => DonneesBaseAsync(c);

    private static async Task<PreuveSonde> DonneesBaseAsync(ContexteSonde c)
    {
        var vue = await EcranParametres.ScannersAsync(c.ClientDe(Agent), c.Greffe, PosteVide, ToutRepond, "", CancellationToken.None);
        var accueil = vue.Scanners.FirstOrDefault(s => s.Nom == Choisi);
        var copieur = vue.Scanners.FirstOrDefault(s => s.Nom == "WIA-Sonde Copieur");
        return vue.Mode == "serveur" && accueil is { Motif: null } && copieur?.Motif == EcranParametres.MotifDesactive
            ? new(true, true, $"base (pont EcranParametres.ScannersAsync : {vue.Scanners.Length} scanner(s) de la table SCANNER du greffe, le désactivé en rouge)")
            : new(false, false, $"scanners lus par le pont : {vue.Mode} « {vue.Message} », {string.Join(", ", vue.Scanners.Select(s => $"{s.Nom} [{s.Motif ?? "utilisable"}]"))}");
    }

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var client = c.ClientDe(Agent);
        var catalogue = await c.Commune($"SELECT BaseV2 FROM soc.Greffe WHERE CodeGreffe = '{c.Greffe}'");
        await using var v2 = await BaseJetable.CreerAsync("SondeParametresV2");
        await Executer(v2.Connexion, $"""
            CREATE TABLE dbo.UTILISATEUR (UTLST_ID_UTLST_UTILISATEUR int NOT NULL PRIMARY KEY, UTLST_LOGIN varchar(35) NOT NULL,
                UTLST_SCANNER_DEFAUT varchar(100) NULL, UTLST_ID_SCANNER_DEFAUT int NULL, UTLST_PROFIL_SCANNER_DEFAUT varchar(1000) NULL);
            CREATE TABLE dbo.SCANNER (SCANR_ID_SCANR int NOT NULL PRIMARY KEY, SCANR_LIBELLE varchar(100) NULL, SCANR_NOM varchar(200) NULL,
                SCANR_ENABLED bit NOT NULL);
            INSERT INTO dbo.SCANNER VALUES (31, 'Sonde accueil', '{Choisi}', 1);
            INSERT INTO dbo.UTILISATEUR VALUES (1, '{Agent}', 'Ancien SONDE:10.98.0.9', 7, 'ProfilDefaut'), (2, 'sonde.autre', 'Autre', 8, NULL);
            """);
        await c.Commune($"UPDATE soc.Greffe SET BaseV2 = '{v2.Nom}', ModifiePar = 'sonde', ModifieLe = SYSDATETIME() WHERE CodeGreffe = '{c.Greffe}'; SELECT @@ROWCOUNT");
        try
        {
            // Jumeau refusé : un nom plus long que UTLST_SCANNER_DEFAUT (varchar(100)), rien d'écrit.
            var retenus = new List<string>();
            var tropLong = await EcranParametres.ChoisirAsync(client, c.Greffe, new string('S', 101), retenus.Add, () => retenus.Last(), CancellationToken.None);
            var avant = await Fiche(v2.Connexion, Agent);
            if (tropLong.RigV2 != EcritureScannerDefaut.MotifTropLong(101) || avant != "Ancien SONDE:10.98.0.9|7|ProfilDefaut")
                return new(false, false, $"un nom de 101 caractères : « {tropLong.RigV2} », fiche RIG v2 {avant}");

            var choix = await EcranParametres.ChoisirAsync(client, c.Greffe, Choisi, retenus.Add, () => retenus.Last(), CancellationToken.None);
            if (choix is not { Choisi: Choisi, RigV2: null }) return new(false, false, $"Choisir {Choisi} : « {choix.RigV2} » (retenu : {choix.Choisi})");

            var fiche = await Fiche(v2.Connexion, Agent);
            var autre = await Fiche(v2.Connexion, "sonde.autre");
            var relue = await EcranParametres.ScannersAsync(client, c.Greffe, PosteVide, ToutRepond, retenus.Last(), CancellationToken.None);
            return fiche == $"{Choisi}|31|ProfilDefaut" && autre == "Autre|8|" && relue.Choisi == Choisi
                   && relue.Scanners.Any(s => s.Nom == Choisi && s.Motif is null)
                ? new(true, true, $"Choisir fait, relu : la fiche RIG v2 de {Agent} porte « {Choisi} » et son numéro 31 (profil gardé), celle d'un autre " +
                                  $"agent intacte, le pont le montre choisi et utilisable. Refusé : 101 caractères « {tropLong.RigV2} »")
                : new(true, false, $"Choisir fait, mais relu : fiche {fiche}, autre {autre}, choisi « {relue.Choisi} »");
        }
        finally
        {
            await c.Commune($"UPDATE soc.Greffe SET BaseV2 = '{catalogue.Replace("'", "''")}', ModifiePar = 'sonde', ModifieLe = SYSDATETIME() " +
                            $"WHERE CodeGreffe = '{c.Greffe}'; SELECT @@ROWCOUNT");
        }
    }

    /// <summary>La fiche RIG v2 de <paramref name="login"/> : « scanner|numéro|profil ».</summary>
    private static async Task<string> Fiche(string connexion, string login)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
            SELECT CONCAT(UTLST_SCANNER_DEFAUT, '|', UTLST_ID_SCANNER_DEFAUT, '|', UTLST_PROFIL_SCANNER_DEFAUT) FROM dbo.UTILISATEUR WHERE UTLST_LOGIN = @l
            """, cn);
        cmd.Parameters.AddWithValue("@l", login);
        return Convert.ToString(await cmd.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) ?? "(absente)";
    }

    private static async Task Executer(string connexion, string sql)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        await cmd.ExecuteNonQueryAsync();
    }
}
