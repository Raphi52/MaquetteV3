using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Import;

/// <summary>
/// V. UN --refaire TIENT SES TABLES ENTIERES, PAS LEURS LIGNES (plan-30d57fd7, lot 44, 02/01/2027). Mesure le 01/01/2027 : plus de 2 millions de verrous de ligne, 908 Mo du serveur
/// d'essai partage, chaque requete des autres attendait pres de 30 s. SQL Server ne passe au verrou de table qu'au-dela de 5 000 verrous PAR INSTRUCTION : une table qui vient de
/// beaucoup de petites sources (rcs.Identite : 36, dont 31 de moins de 5 000 lignes), effacee source par source, garde tous les siens. Ici 200 000 lignes de 50 sources, six index, deux cles
/// etrangeres sortantes et une entrante. Une table du meme lien mais HORS du groupe refait (nat.Nature) reste libre pour un serveur V3 ouvert.
///
/// LA SONDE. OptionsImport.Suivre est appele pendant la transaction de l'import. Une seconde connexion, SET LOCK_TIMEOUT 0, modifie (puis annule) une ligne de la MEME table que l'import
/// ne touche pas : creee dans la V3, personne ne la vise. Refusee (erreur 1222) : la table entiere est tenue, un seul verrou. Acceptee : l'import tient ses lignes une a une.
/// Aucune vue interne du serveur n'est lue.
/// </summary>
internal static class VerrousRefaire
{
    private const int ParSource = 4_000;
    private static readonly string[] Sources = [.. Enumerable.Range(1, 50).Select(i => $"GROS{i:00}")];
    private static readonly int Lignes = ParSource * Sources.Length;

    public static async Task JouerAsync(string migrations, Action<bool, string> exiger)
    {
        await using var v2 = await BaseJetable.CreerAsync("ImportVerrousV2");
        await using var v3 = await BaseJetable.CreerAsync("ImportVerrousV3");
        await Executer(v2.Connexion, $"""
            CREATE TABLE dbo.NATURE (NAT_CODE varchar(5) NOT NULL PRIMARY KEY, NAT_LIB varchar(20) NOT NULL);
            INSERT INTO dbo.NATURE SELECT CONCAT('N', value), CONCAT('Nature ', value) FROM GENERATE_SERIES(1, 20);
            CREATE TABLE dbo.PERE (PER_ID int NOT NULL PRIMARY KEY, PER_NOM varchar(30) NOT NULL);
            INSERT INTO dbo.PERE SELECT value, CONCAT('pere ', value) FROM GENERATE_SERIES(1, 30000);
            CREATE TABLE dbo.FILS (FIL_ID int NOT NULL PRIMARY KEY, FIL_GROS int NOT NULL);
            INSERT INTO dbo.FILS SELECT value, value % 4000 + 1 FROM GENERATE_SERIES(1, 60000);
            """);
        foreach (var source in Sources)
            await Executer(v2.Connexion, $"CREATE TABLE dbo.{source} (GRO_ID int NOT NULL PRIMARY KEY, GRO_PERE int NOT NULL, GRO_NATURE varchar(5) NULL, GRO_TEXTE varchar(40) NOT NULL, GRO_SIREN varchar(9) NULL); " +
                $"INSERT INTO dbo.{source} SELECT value, value + 1, CONCAT('N', value % 20 + 1), CONCAT('{source} ', value), CAST(100000000 + value AS varchar(9)) FROM GENERATE_SERIES(1, {ParSource});");
        await Migrateur.AppliquerAsync(v3.Connexion, migrations);
        await Executer(v3.Connexion, "CREATE SCHEMA ver;");
        await Executer(v3.Connexion, "CREATE SCHEMA nat;");
        await Executer(v3.Connexion, """
            CREATE TABLE nat.Nature (Code nvarchar(5) NOT NULL CONSTRAINT PK_VerNature PRIMARY KEY, Libelle nvarchar(20) NOT NULL);
            CREATE TABLE ver.Pere (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_VerPere PRIMARY KEY, IdV2 int NULL, Nom nvarchar(30) NOT NULL);
            CREATE UNIQUE INDEX UX_VerPere_IdV2 ON ver.Pere (IdV2) WHERE IdV2 IS NOT NULL;
            CREATE TABLE ver.Gros (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_VerGros PRIMARY KEY, TableV2 nvarchar(128) NULL, IdV2 int NULL,
                IdPere int NULL CONSTRAINT FK_VerGros_Pere REFERENCES ver.Pere (Id), Nature nvarchar(5) NULL CONSTRAINT FK_VerGros_Nature REFERENCES nat.Nature (Code), Texte nvarchar(40) NOT NULL, Siren nvarchar(9) NULL);
            CREATE UNIQUE INDEX UX_VerGros_IdV2 ON ver.Gros (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
            CREATE INDEX IX_VerGros_IdPere ON ver.Gros (IdPere); CREATE INDEX IX_VerGros_Nature ON ver.Gros (Nature); CREATE INDEX IX_VerGros_Texte ON ver.Gros (Texte);
            CREATE INDEX IX_VerGros_Siren ON ver.Gros (Siren) WHERE Siren IS NOT NULL;
            CREATE TABLE ver.Fils (Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_VerFils PRIMARY KEY, IdV2 int NULL, IdGros int NOT NULL CONSTRAINT FK_VerFils_Gros REFERENCES ver.Gros (Id));
            CREATE UNIQUE INDEX UX_VerFils_IdV2 ON ver.Fils (IdV2) WHERE IdV2 IS NOT NULL;
            CREATE INDEX IX_VerFils_IdGros ON ver.Fils (IdGros);
            """);
        static TableImport Regle(string cible, OrigineV2 o, string? tableV2 = null, params LienImport[] liens) => new(cible,
            $"SELECT {(cible == "nat.Nature" ? "" : $"{o.ExpressionCle} AS IdV2, ")}{string.Join(", ", o.Colonnes.Select(c => $"{c.V2} AS {c.V3}"))} FROM dbo.{o.Table}", $"SELECT COUNT(*) FROM dbo.{o.Table}")
            { Origine = o, TableV2 = tableV2, Liens = liens };
        var natures = new Domaine("nat", Regle("nat.Nature", new OrigineV2("NATURE", "NAT_CODE", [new("NAT_CODE", "Code"), new("NAT_LIB", "Libelle")])));
        var regles = new Domaine("ver",
            [Regle("ver.Pere", new OrigineV2("PERE", "PER_ID", [new("PER_NOM", "Nom")])),
             .. Sources.Select(s => Regle("ver.Gros", new OrigineV2(s, "GRO_ID", [new("GRO_PERE", "IdPere"), new("GRO_NATURE", "Nature"), new("GRO_TEXTE", "Texte"), new("GRO_SIREN", "Siren")]), s,
                new LienImport("IdPere", $"SELECT GRO_ID, GRO_PERE FROM dbo.{s}"), new LienImport("Nature", $"SELECT GRO_ID, GRO_NATURE FROM dbo.{s}"))),
             Regle("ver.Fils", new OrigineV2("FILS", "FIL_ID", [new("FIL_GROS", "IdGros")]), null, new LienImport("IdGros", "SELECT FIL_ID, FIL_GROS FROM dbo.FILS") { TableV2Visee = Sources[0] })]);

        var premier = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { Regles = [natures, regles] });
        exiger(premier.Etat == "Fini", $"V. {Lignes} lignes importees une premiere fois ({premier.Etat} {premier.Motif} {string.Join(" ; ", premier.Ecarts.Take(3).Select(e => e.Texte))})");
        await Executer(v3.Connexion, "INSERT INTO nat.Nature (Code, Libelle) VALUES (N'V3', N'creee dans la V3'); INSERT INTO ver.Gros (Texte) VALUES (N'creee dans la V3'); INSERT INTO ver.Pere (Nom) VALUES (N'cree dans la V3'); INSERT INTO ver.Fils (IdGros) SELECT MAX(Id) FROM ver.Gros;");

        // Ce que la sonde a trouve, a chaque etape de l'import.
        var etapes = new List<(string Etape, string Tenue, string Dehors)>();
        await using var autre = new SqlConnection(new SqlConnectionStringBuilder(v3.Connexion) { Pooling = false }.ConnectionString);
        await autre.OpenAsync();
        string Sonder(string table)
        {
            using var cmd = new SqlCommand("SET LOCK_TIMEOUT 0; SET XACT_ABORT OFF; BEGIN TRANSACTION; " + (table == "nat.Nature" ? "UPDATE nat.Nature SET Libelle = Libelle WHERE Code = N'V3';"
                : "UPDATE ver.Gros SET Texte = Texte WHERE Id = (SELECT MAX(Id) FROM ver.Gros WITH (READUNCOMMITTED) WHERE IdV2 IS NULL);") + " ROLLBACK;", autre);
            try { cmd.ExecuteNonQuery(); return "lignes"; }
            catch (SqlException e) when (e.Number == 1222)
            {
                using var fin = new SqlCommand("IF @@TRANCOUNT > 0 ROLLBACK;", autre);
                fin.ExecuteNonQuery();
                return "table";
            }
        }
        void Suivre(string ligne)
        {
            Console.WriteLine("       " + ligne);
            if (ligne.StartsWith("refaire") || ligne.StartsWith("table")) etapes.Add((string.Join(' ', ligne.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(3)).TrimEnd(':', ' '), Sonder("ver.Gros"), Sonder("nat.Nature")));
        }
        exiger(Sonder("ver.Gros") == "lignes", "V. temoin : personne n'importe, la ligne creee dans la V3 se modifie");
        var refait = await MoteurImport.ImporterAsync(new OptionsImport(v2.Connexion, v3.Connexion) { Refaire = true, Domaines = ["ver"], Regles = [natures, regles], Suivre = Suivre });
        foreach (var (e, t, _) in etapes) Console.WriteLine($"       sonde : {e,-45} {t}");
        exiger(refait.Etat == "Fini", $"V. --refaire va au bout sans ecart ({refait.Etat} {refait.Motif})");
        var depuis = etapes.SkipWhile(e => !e.Etape.StartsWith("refaire ver.Gros")).ToList();
        var lignes = depuis.Where(e => e.Tenue != "table").ToList();
        exiger(depuis.Count > 100 && lignes.Count == 0, $"V. --refaire de {Lignes} lignes de {Sources.Length} sources tient la table entiere des son effacement et jusqu'au bout ({depuis.Count} sondes, {lignes.Count} ou il tient ses lignes une a une" +
               $"{(lignes.Count == 0 ? "" : $" : {lignes[0].Etape} ... {lignes[^1].Etape}")})");
        exiger(etapes.Count > 0 && etapes.All(e => e.Dehors == "lignes"), "V. une table hors du groupe refait, que ses lignes visent, reste modifiable tout du long");
        exiger(Sonder("ver.Gros") == "lignes", "V. l'import fini, la table est rendue");
    }

    private static async Task Executer(string connexion, string sql)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 0 };
        await cmd.ExecuteNonQueryAsync();
    }
}
