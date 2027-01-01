using System.Text;
using RigV3.Reecriture;
using RigV3.Serveur.Import;

// BANC « RÉÉCRITURE » (lot 14 du plan-ed72ac5b, 21/12/2026) : l'outil qui réécrit le SQL du code C# quand une table V2 passe à sa table V3.
//   A. LES RÈGLES : un petit fichier C# par règle, réécrit en mémoire, comparé au texte attendu.
//   B. LES REFUS : un fichier par refus. Rien n'y est touché, la ligne et la raison sont au rapport ; et le JUMEAU, la même requête sans le
//      défaut, est réécrit : un refus trop large se verrait autant qu'un refus manquant.
//   C. LA LIGNE DE COMMANDE : le mode essai n'écrit rien, --ecrire applique, les fins de ligne CRLF et la marque UTF-8 restent, un second
//      passage n'a plus rien à faire.
//   D. LA PREUVE EN VRAI (PreuveLot5.cs) : l'outil rejoué sur le code du commit 880d22ec (juste avant le lot 5) pour les 15 tables des
//      diligences ; son résultat comparé, chaîne par chaîne, à celui du commit 529e1817, fait à la main.
//
// « ReecritureCheck base » joue en plus chaque requête réécrite contre la base de dev du poste (Docker 14330, lecture seule) : avant et après,
// sur les mêmes lignes. À part, parce que cette base suit le modèle du jour, pas celui du lot 5.

Console.OutputEncoding = Encoding.UTF8;
var echecs = new List<string>();
void Exiger(bool ok, string quoi, string detail = "")
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi + (ok || detail.Length == 0 ? "" : "\n        " + detail.Replace("\n", "\n        ")));
    if (!ok) echecs.Add(quoi);
}

// ============================================================ Le monde d'essai : cinq tables V2, leurs cartes, leur migration

var cartes = new CarteTable[]
{
    new CarteEssai("TABLE_A", "Alpha", "ALPHA_ID_ALPHA",
    [
        ("ALPHA_ID_ALPHA", "Id"), ("ALPHA_CODE", "Code"), ("ALPHA_LIBELLE", "Libelle"), ("ALPHA_DATE", "DateAlpha"), ("ALPHA_ID_BETA", "IdBeta"),
        ("ALPHA_TAUX", "Taux"), ("ALPHA_POURCENT", "Percent"), ("ALPHA_ID_GAMMA", "IdGamma"),
    ]) { Conversions = new() { ["ALPHA_TAUX"] = Conversion.EnType("decimal(9,4)"), ["ALPHA_LIBELLE"] = Conversion.VideEnNull } },
    new CarteEssai("TABLE_B", "Beta", "R_BETA_VALEUR", [("R_BETA_VALEUR", "Code"), ("R_BETA_LIBELLE", "Libelle"), ("R_BETA_ORDRE", "NumeroOrdre")]),
    // Sa clé V2 n'est pas reprise par la carte.
    new CarteEssai("TABLE_C", "Gamma", "GAMMA_ID_GAMMA", [("GAMMA_NOM", "Nom")]),
    new CarteEssai("TABLE_D", "Delta", "DELTA_ID_DELTA", [("DELTA_ID_DELTA", "Id"), ("DELTA_NOM", "Nom")]),
    new CarteEssai("TABLE_D", "DeltaAdresse", "DELTA_ID_DELTA", [("DELTA_VILLE", "Ville")]),
    new CarteEssai("TABLE_F1", "Fusion", "FUS1_ID", [("FUS1_NOM", "Nom")]),
    new CarteEssai("TABLE_F2", "Fusion", "FUS2_ID", [("FUS2_NOM", "Nom")]),
};
const string migration = """
    CREATE TABLE ess.Alpha (Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Alpha PRIMARY KEY, Code nvarchar(10) NOT NULL, Libelle nvarchar(50) NULL,
        DateAlpha datetime2(3) NULL, IdBeta int NULL, Taux decimal(9,4) NULL, IdV2 int NULL);
    ALTER TABLE ess.Alpha ADD [Percent] int NULL, IdGamma int NULL;
    GO
    CREATE TABLE ess.Beta (Id int IDENTITY(1,1) NOT NULL PRIMARY KEY, Code nvarchar(10) NOT NULL, Libelle nvarchar(50) NULL, NumeroOrdre int NULL, IdV2 nvarchar(10) NULL);
    CREATE TABLE ess.Gamma (Id int IDENTITY(1,1) NOT NULL PRIMARY KEY, Nom nvarchar(50) NULL, IdV2 int NULL);
    CREATE TABLE ess.Delta (Id int NOT NULL PRIMARY KEY, Nom nvarchar(50) NULL, IdV2 int NULL);
    CREATE TABLE ess.DeltaAdresse (Id int NOT NULL PRIMARY KEY, Ville nvarchar(50) NULL, IdV2 int NULL);
    CREATE TABLE ess.Fusion (Id int NOT NULL PRIMARY KEY, Nom nvarchar(50) NULL, IdV2 int NULL);
    ALTER TABLE ess.Alpha ADD CONSTRAINT FK_Alpha_Beta FOREIGN KEY (Code) REFERENCES ess.Beta (Code);
    ALTER TABLE ess.Alpha ADD CONSTRAINT FK_Alpha_Gamma FOREIGN KEY (IdGamma) REFERENCES ess.Gamma (Id);
    """;
var temporaire = Directory.CreateTempSubdirectory("reecriture-");
var dossierMigrations = Path.Combine(temporaire.FullName, "migrations");
Directory.CreateDirectory(dossierMigrations);
File.WriteAllText(Path.Combine(dossierMigrations, "ESS-001_essai.sql"), migration);
var neuves = Correspondance.LireMigrations(dossierMigrations);
Correspondance Carte(params string[] tables) => Correspondance.De(cartes, tables.Length > 0 ? tables : ["TABLE_A", "TABLE_B", "TABLE_C"], neuves);

// Les aides du dépôt, réduites à leur forme : l'outil lit ces corps pour savoir si le nom de table n'y sert qu'à nommer.
const string aides = """
    using System.Text.RegularExpressions;
    class SqlParameter { public SqlParameter(string n, object? v) { } public SqlParameter(string n, SqlDbType t, int l = 0) { } public object? Value; }
    enum SqlDbType { VarChar, NVarChar, DateTime, DateTime2, Int }
    class SqlDataReader { public object this[string n] => n; public bool Read() => true; public string GetString(int i) => ""; public int GetInt32(int i) => 0; public short GetInt16(int i) => 0; }
    static class Forme { public static string Texte(SqlDataReader r, string colonne) => r[colonne].ToString()!; }
    partial class Geste
    {
        public SqlDataReader Lire(string sql, params SqlParameter[] p) => new();
        public int Ecrire(string sql, params SqlParameter[] p) => 1;
        public HashSet<string> Colonnes(string table)
        {
            var c = new HashSet<string>();
            var r = Lire("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(@t)", new SqlParameter("@t", table));
            while (r.Read()) c.Add(r.GetString(0));
            return c;
        }
        public bool Colonne(string table, string colonne) => Lire("SELECT COL_LENGTH(@t, @c)", new SqlParameter("@t", table), new SqlParameter("@c", colonne)).Read();
        public int Inserer(string table, string colonneId, IReadOnlyDictionary<string, object?> valeurs)
        {
            if (!Ecrite().IsMatch(table)) throw new InvalidOperationException(table);
            return Ecrire($"INSERT INTO {table} ({string.Join(", ", valeurs.Keys)}) OUTPUT inserted.{colonneId} VALUES ({string.Join(", ", valeurs.Keys.Select(c => "@" + c))})");
        }
        private readonly Dictionary<string, bool> _lues = [];
        public bool DejaLue(string table) { _lues[table] = true; return _lues[table]; }
        public SqlDataReader Traduire(string sql) => Lire(sql.Replace("v2.", "dbo."));
        [GeneratedRegex(@"^(v2|ess)\.\w+$")] private static partial Regex Ecrite();
    }
    class Filtres
    {
        private readonly List<string> _clauses = [];
        public void Ajouter(string clause) { _clauses.Add("(" + clause + ")"); }
        public string EnSuite => _clauses.Count == 0 ? "" : " AND " + string.Join(" AND ", _clauses);
    }
    """;

// Trois aides qui connaissent la table sous son nom V2, ou s'en servent comme d'une donnée : jointes aux seuls cas qui les appellent.
const string pieges = """
    partial class Geste
    {
        static readonly Dictionary<string, int> Tailles = new() { ["v2.TABLE_B"] = 3 };
        public bool Taille(string table) => Tailles.TryGetValue(table, out _);
        private readonly Dictionary<string, int> _hauteurs = new() { ["v2.TABLE_B"] = 3 };
        public int Hauteur(string table) => _hauteurs[table];
        public bool Libelle(string table, string prefixe) => Lire($"SELECT {prefixe}_LIBELLE FROM {table}").Read();
        public bool Suivi(string table) => Lire("SELECT 1 FROM rec.Suivi WHERE TableRig = @t", new SqlParameter("@t", table)).Read();
    }
    """;

Bilan Passer(string code, Correspondance? carte = null)
{
    var fichiers = new Dictionary<string, string> { ["Serveur/Aides.cs"] = aides, ["Serveur/Essai.cs"] = code };
    if (new[] { "g.Taille(", "g.Hauteur(", "g.Libelle(", "g.Suivi(" }.Any(code.Contains)) fichiers["Serveur/Pieges.cs"] = pieges;
    return Moteur.Executer(CodeCs.De(fichiers), carte ?? Carte());
}

static string Essai(Bilan b) => b.Fichiers().Where(f => b.Code.Relatif(f.Key) == "Serveur/Essai.cs").Select(f => f.Value).FirstOrDefault() ?? b.Code.Fichiers.First(a => b.Code.Relatif(a) == "Serveur/Essai.cs").ToString();

static string Methode(string corps) => $$"""
    class Essai
    {
        object M(Geste g, int id, string saisi, DateTime jour, bool tous)
        {
    {{corps}}
        }
    }
    """;

/// Une règle : le corps d'une méthode, et ce qu'il devient, au caractère près.
void Regle(string nom, string corps, string attendu, int aLaMain = 0)
{
    var b = Passer(Methode(corps));
    var obtenu = Essai(b);
    Exiger(obtenu == Methode(attendu) && b.ALaMain.Count == aLaMain, "A. " + nom, obtenu + "\n" + string.Join("\n", b.ALaMain));
}

/// Un refus : rien ne bouge, la raison est au rapport à la bonne ligne ; et son jumeau, sans le défaut, est réécrit.
void Refus(string nom, string raison, string corps, string? jumeau, Correspondance? carte = null, int ligne = 5)
{
    var b = Passer(Methode(corps), carte);
    var trouve = b.ALaMain.Where(c => c.Fichier == "Serveur/Essai.cs" && c.Raison.Contains(raison, StringComparison.Ordinal)).ToList();
    Exiger(Essai(b) == Methode(corps) && trouve.Any(c => c.Ligne == ligne), $"B. {nom} : non touché, listé « {raison} »", Essai(b) + "\n" + string.Join("\n", b.ALaMain));
    if (jumeau is null) return;
    b = Passer(Methode(jumeau), carte);
    Exiger(Essai(b) != Methode(jumeau) && b.Lectures.Any(l => l.Fichier == "Serveur/Essai.cs") && b.Lectures.All(l => l.Reecrite || l.Fichier != "Serveur/Essai.cs"), $"B. {nom} : son jumeau est réécrit", Essai(b) + "\n" + string.Join("\n", b.ALaMain));
}

// ============================================================ A. LES RÈGLES

Regle("la table et ses colonnes, une seule source : pas d'alias ajouté",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A WHERE ALPHA_CODE = 'X' AND ALPHA_ID_ALPHA > 3").Read();""",
    """return g.Lire("SELECT 1 FROM ess.Alpha WHERE Code = 'X' AND Id > 3").Read();""");
Regle("deux sources : une colonne sans alias prend celui de sa table (« Code » serait ambigu)",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A AS a JOIN v2.TABLE_B AS b ON R_BETA_VALEUR = ALPHA_CODE WHERE b.R_BETA_ORDRE = 1").Read();""",
    """return g.Lire("SELECT 1 FROM ess.Alpha AS a JOIN ess.Beta AS b ON b.Code = a.Code WHERE b.NumeroOrdre = 1").Read();""");
Regle("deux tables sans alias, nommées en entier devant la colonne",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A JOIN v2.TABLE_B ON v2.TABLE_B.R_BETA_VALEUR = TABLE_A.ALPHA_CODE").Read();""",
    """return g.Lire("SELECT 1 FROM ess.Alpha JOIN ess.Beta ON ess.Beta.Code = Alpha.Code").Read();""");
Regle("AS ancien nom quand le C# lit la colonne, rien quand il la lit par son rang",
    """
    var r = g.Lire("SELECT a.ALPHA_CODE, a.ALPHA_LIBELLE FROM v2.TABLE_A AS a");
    return Forme.Texte(r, "ALPHA_CODE") + r.GetString(1);
    """,
    """
    var r = g.Lire("SELECT a.Code AS ALPHA_CODE, a.Libelle FROM ess.Alpha AS a");
    return Forme.Texte(r, "ALPHA_CODE") + r.GetString(1);
    """);
Regle("le C# lit la colonne dans le trou d'une chaîne interpolée : l'alias la garde (lot 6, un renommage par chaînes l'oublie)",
    """
    var r = g.Lire("SELECT a.ALPHA_CODE FROM v2.TABLE_A AS a");
    return $"code {r["ALPHA_CODE"]}";
    """,
    """
    var r = g.Lire("SELECT a.Code AS ALPHA_CODE FROM ess.Alpha AS a");
    return $"code {r["ALPHA_CODE"]}";
    """);
Regle("deux colonnes rendues prendraient le même nom : les deux gardent l'ancien (la panne « colonne ambiguë lue sans erreur »)",
    """return g.Lire("SELECT a.ALPHA_LIBELLE, b.R_BETA_LIBELLE FROM v2.TABLE_A AS a JOIN v2.TABLE_B AS b ON b.R_BETA_VALEUR = a.ALPHA_CODE").Read();""",
    """return g.Lire("SELECT a.Libelle AS ALPHA_LIBELLE, b.Libelle AS R_BETA_LIBELLE FROM ess.Alpha AS a JOIN ess.Beta AS b ON b.Code = a.Code").Read();""");
Regle("la nouvelle colonne prendrait le nom d'une colonne déjà rendue : elle garde l'ancien",
    """return g.Lire("SELECT a.ALPHA_ID_ALPHA, s.Id FROM v2.TABLE_A AS a JOIN rec.Suivi AS s ON s.IdAlpha = a.ALPHA_ID_ALPHA").Read();""",
    """return g.Lire("SELECT a.Id AS ALPHA_ID_ALPHA, s.Id FROM ess.Alpha AS a JOIN rec.Suivi AS s ON s.IdAlpha = a.Id").Read();""");
Regle("sous-requête : la colonne de dehors est qualifiée (« Code » viserait la table de dedans)",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A WHERE EXISTS (SELECT 1 FROM v2.TABLE_B WHERE R_BETA_VALEUR = ALPHA_CODE)").Read();""",
    """return g.Lire("SELECT 1 FROM ess.Alpha WHERE EXISTS (SELECT 1 FROM ess.Beta WHERE Code = Alpha.Code)").Read();""");
Regle("ORDER BY : qualifiée quand une colonne rendue porte le nouveau nom (le tri se ferait sur le texte)",
    """return g.Lire("SELECT CONVERT(varchar(12), ALPHA_ID_ALPHA) AS Id FROM v2.TABLE_A ORDER BY ALPHA_ID_ALPHA").Read();""",
    """return g.Lire("SELECT CONVERT(varchar(12), Id) AS Id FROM ess.Alpha ORDER BY Alpha.Id").Read();""");
Regle("sous-requête nommée : ses colonnes et leurs lectures changent ensemble",
    """return g.Lire("SELECT 1 FROM rec.Suivi AS s JOIN (SELECT ALPHA_ID_BETA, COUNT(*) AS N FROM v2.TABLE_A GROUP BY ALPHA_ID_BETA) AS x ON x.ALPHA_ID_BETA = s.IdBeta").Read();""",
    """return g.Lire("SELECT 1 FROM rec.Suivi AS s JOIN (SELECT IdBeta, COUNT(*) AS N FROM ess.Alpha GROUP BY IdBeta) AS x ON x.IdBeta = s.IdBeta").Read();""");
Regle("sous-requête lue par une étoile : ses noms passent plus loin, ils restent",
    """return g.Lire("SELECT x.* FROM (SELECT ALPHA_ID_BETA FROM v2.TABLE_A) AS x ORDER BY x.ALPHA_ID_BETA").Read();""",
    """return g.Lire("SELECT x.* FROM (SELECT IdBeta AS ALPHA_ID_BETA FROM ess.Alpha) AS x ORDER BY x.ALPHA_ID_BETA").Read();""");
Regle("UNION : le nom vient de la première branche, l'ORDER BY le suit",
    """
    var r = g.Lire("SELECT ALPHA_CODE FROM v2.TABLE_A UNION ALL SELECT R_BETA_VALEUR FROM v2.TABLE_B ORDER BY ALPHA_CODE");
    return r["ALPHA_CODE"];
    """,
    """
    var r = g.Lire("SELECT Code AS ALPHA_CODE FROM ess.Alpha UNION ALL SELECT Code FROM ess.Beta ORDER BY ALPHA_CODE");
    return r["ALPHA_CODE"];
    """);
Regle("WITH : la table commune et ses lectures",
    """return g.Lire("WITH x AS (SELECT ALPHA_ID_BETA FROM v2.TABLE_A) SELECT 1 FROM x WHERE x.ALPHA_ID_BETA = 4").Read();""",
    """return g.Lire("WITH x AS (SELECT IdBeta FROM ess.Alpha) SELECT 1 FROM x WHERE x.IdBeta = 4").Read();""");
Regle("chaîne brute, commentaires du SQL et du C# : seuls les noms changent",
    """"
    // ALPHA_CODE de v2.TABLE_A : ce commentaire cite RIG v2, il reste.
    return g.Lire("""
        SELECT 1 -- ALPHA_CODE
        FROM   v2.TABLE_A   /* v2.TABLE_A */
        WHERE  ALPHA_CODE = 'ALPHA'
        """).Read();
    """",
    """"
    // ALPHA_CODE de v2.TABLE_A : ce commentaire cite RIG v2, il reste.
    return g.Lire("""
        SELECT 1 -- ALPHA_CODE
        FROM   ess.Alpha   /* v2.TABLE_A */
        WHERE  Code = 'ALPHA'
        """).Read();
    """");
Regle("chaîne à échappements, chaîne @\"\", crochets",
    """"return g.Lire("SELECT 1\r\nFROM [v2].[TABLE_A] WHERE\t[ALPHA_CODE] = 'é'").Read() | g.Lire(@"SELECT ""x"".ALPHA_CODE FROM v2.TABLE_A AS ""x""").Read();"""",
    """"return g.Lire("SELECT 1\r\nFROM ess.Alpha WHERE\tCode = 'é'").Read() | g.Lire(@"SELECT ""x"".Code FROM ess.Alpha AS ""x""").Read();"""");
Regle("chaîne interpolée : un nombre et un « ? : » dans les trous",
    """return g.Lire($"SELECT TOP ({id}) 1 FROM v2.TABLE_A {(tous ? "" : "WHERE ALPHA_CODE = 'X'")}").Read();""",
    """return g.Lire($"SELECT TOP ({id}) 1 FROM ess.Alpha {(tous ? "" : "WHERE Code = 'X'")}").Read();""");
Regle("filtres ajoutés à une liste, puis joints à la place d'une marque",
    """
    var filtres = new List<string>();
    if (tous) filtres.Add("a.ALPHA_CODE = 'X'");
    filtres.Add("a.ALPHA_LIBELLE LIKE @l");
    return g.Lire("SELECT 1 FROM v2.TABLE_A AS a WHERE 1 = 1 /*filtres*/".Replace("/*filtres*/", filtres.Count == 0 ? "" : " AND " + string.Join(" AND ", filtres))).Read();
    """,
    """
    var filtres = new List<string>();
    if (tous) filtres.Add("a.Code = 'X'");
    filtres.Add("a.Libelle LIKE @l");
    return g.Lire("SELECT 1 FROM ess.Alpha AS a WHERE 1 = 1 /*filtres*/".Replace("/*filtres*/", filtres.Count == 0 ? "" : " AND " + string.Join(" AND ", filtres))).Read();
    """);
Regle("filtres recueillis par un objet (FiltresRecherche), et une variable complétée par +=",
    """
    var f = new Filtres();
    f.Ajouter("a.ALPHA_CODE = 'X'");
    var fin = f.EnSuite;
    if (tous) fin += " AND a.ALPHA_ID_BETA = 2";
    return g.Lire($"SELECT 1 FROM v2.TABLE_A AS a WHERE 1 = 1 {fin}").Read();
    """,
    """
    var f = new Filtres();
    f.Ajouter("a.Code = 'X'");
    var fin = f.EnSuite;
    if (tous) fin += " AND a.IdBeta = 2";
    return g.Lire($"SELECT 1 FROM ess.Alpha AS a WHERE 1 = 1 {fin}").Read();
    """);
Regle("UPDATE, DELETE, INSERT",
    """
    g.Ecrire("UPDATE v2.TABLE_A SET ALPHA_LIBELLE = @l, ALPHA_ID_BETA = ALPHA_ID_BETA + 1 WHERE ALPHA_ID_ALPHA = @i");
    g.Ecrire("UPDATE a SET a.ALPHA_LIBELLE = b.R_BETA_LIBELLE FROM v2.TABLE_A AS a JOIN v2.TABLE_B AS b ON b.R_BETA_VALEUR = a.ALPHA_CODE");
    g.Ecrire("DELETE FROM v2.TABLE_A WHERE ALPHA_CODE = 'X'");
    return g.Ecrire("INSERT INTO v2.TABLE_A (ALPHA_CODE, ALPHA_LIBELLE) SELECT R_BETA_VALEUR, R_BETA_LIBELLE FROM v2.TABLE_B");
    """,
    """
    g.Ecrire("UPDATE ess.Alpha SET Libelle = @l, IdBeta = IdBeta + 1 WHERE Id = @i");
    g.Ecrire("UPDATE a SET a.Libelle = b.Libelle FROM ess.Alpha AS a JOIN ess.Beta AS b ON b.Code = a.Code");
    g.Ecrire("DELETE FROM ess.Alpha WHERE Code = 'X'");
    return g.Ecrire("INSERT INTO ess.Alpha (Code, Libelle) SELECT Code, Libelle FROM ess.Beta");
    """);
Regle("MERGE et OUTPUT",
    """
    var r = g.Lire("MERGE INTO v2.TABLE_A AS c USING v2.TABLE_B AS s ON c.ALPHA_CODE = s.R_BETA_VALEUR WHEN MATCHED THEN UPDATE SET ALPHA_LIBELLE = s.R_BETA_LIBELLE WHEN NOT MATCHED THEN INSERT (ALPHA_CODE) VALUES (s.R_BETA_VALEUR) OUTPUT inserted.ALPHA_ID_ALPHA;");
    return r["ALPHA_ID_ALPHA"];
    """,
    """
    var r = g.Lire("MERGE INTO ess.Alpha AS c USING ess.Beta AS s ON c.Code = s.Code WHEN MATCHED THEN UPDATE SET Libelle = s.Libelle WHEN NOT MATCHED THEN INSERT (Code) VALUES (s.Code) OUTPUT inserted.Id AS ALPHA_ID_ALPHA;");
    return r["ALPHA_ID_ALPHA"];
    """);
Regle("OBJECT_ID, COL_LENGTH",
    """return g.Lire("SELECT CASE WHEN OBJECT_ID(N'v2.TABLE_A') IS NULL OR COL_LENGTH('v2.TABLE_A', 'ALPHA_DATE') IS NULL THEN 0 ELSE 1 END").Read();""",
    """return g.Lire("SELECT CASE WHEN OBJECT_ID(N'ess.Alpha') IS NULL OR COL_LENGTH('ess.Alpha', 'DateAlpha') IS NULL THEN 0 ELSE 1 END").Read();""");
Regle("les aides sans SQL : la table, la clé, les valeurs écrites, la liste des colonnes",
    """
    var c = g.Colonnes("v2.TABLE_A");
    var v = new Dictionary<string, object?> { ["ALPHA_CODE"] = "X" };
    if (tous) v["ALPHA_LIBELLE"] = saisi;
    g.Inserer("v2.TABLE_A", "ALPHA_ID_ALPHA", v);
    g.Inserer("v2.TABLE_A", "ALPHA_ID_ALPHA", new Dictionary<string, object?> { ["ALPHA_CODE"] = "Y" }.Where(x => c.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value));
    return c.Contains("ALPHA_DATE") && g.Colonne("v2.TABLE_B", "R_BETA_ORDRE");
    """,
    """
    var c = g.Colonnes("ess.Alpha");
    var v = new Dictionary<string, object?> { ["Code"] = "X" };
    if (tous) v["Libelle"] = saisi;
    g.Inserer("ess.Alpha", "Id", v);
    g.Inserer("ess.Alpha", "Id", new Dictionary<string, object?> { ["Code"] = "Y" }.Where(x => c.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value));
    return c.Contains("DateAlpha") && g.Colonne("ess.Beta", "NumeroOrdre");
    """);
Regle("SqlParameter : VarChar -> NVarChar, DateTime -> DateTime2, la taille gardée",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A WHERE ALPHA_CODE = @c AND ALPHA_DATE >= @d", new SqlParameter("@c", SqlDbType.VarChar, 10) { Value = saisi }, new SqlParameter("@d", SqlDbType.DateTime) { Value = jour }).Read();""",
    """return g.Lire("SELECT 1 FROM ess.Alpha WHERE Code = @c AND DateAlpha >= @d", new SqlParameter("@c", SqlDbType.NVarChar, 10) { Value = saisi }, new SqlParameter("@d", SqlDbType.DateTime2) { Value = jour }).Read();""");
Regle("un nom V3 qui est un mot de T-SQL, entre crochets",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A AS a JOIN v2.TABLE_C AS c ON c.GAMMA_NOM = a.ALPHA_POURCENT").Read();""",
    """return g.Lire("SELECT 1 FROM ess.Alpha AS a JOIN ess.Gamma AS c ON c.Nom = a.[Percent]").Read();""");
{
    // Une constante employée par deux requêtes : elle change une fois, pour les deux.
    static string Code(string clause, string table, string un, string deux) => $$""""
        static class Partage { internal const string Clause = "{{clause}}"; internal const string Colonnes = $"SELECT 1 FROM {{table}} AS a WHERE {Clause}"; }
        class Essai
        {
            bool Un(Geste g) => g.Lire(Partage.Colonnes).Read();
            bool Deux(Geste g) => g.Lire($"SELECT 2 FROM rec.Suivi AS s JOIN {{table}} AS a ON a.{{un}} = s.Id AND {Partage.Clause} WHERE a.{{deux}} = 1").Read();
        }
        """";
    var b = Passer(Code("a.ALPHA_CODE = 'X'", "v2.TABLE_A", "ALPHA_ID_ALPHA", "ALPHA_ID_BETA"));
    Exiger(Essai(b) == Code("a.Code = 'X'", "ess.Alpha", "Id", "IdBeta") && b.ALaMain.Count == 0, "A. une constante partagée par deux requêtes change une fois, pour les deux", Essai(b));
}

// ============================================================ B. LES REFUS, ET LEUR JUMEAU

Refus("nom de colonne construit par morceaux", "nom construit par morceaux",
    """return g.Lire($"SELECT 1 FROM v2.TABLE_A WHERE ALPHA_{saisi} = 1").Read();""",
    """return g.Lire($"SELECT 1 FROM v2.TABLE_A WHERE ALPHA_CODE = 1").Read();""");
{
    var b = Passer(Methode("""return g.Libelle("v2.TABLE_A", "ALPHA");"""));
    Exiger(Essai(b).Contains("v2.TABLE_A") && b.ALaMain.Any(c => c.Raison.Contains("construit un nom par morceaux")) && b.ALaMain.Any(c => c.Fichier == "Serveur/Pieges.cs" && c.Raison.Contains("ALPHA_LIBELLE")),
           "B. préfixe passé à une aide (« {prefixe}_LIBELLE », le contrôle devenu muet) : l'appel est refusé, l'aide est listée", string.Join("\n", b.ALaMain));
}
Refus("SQL assemblé en plusieurs chaînes (StringBuilder)", "SQL assemblé en plusieurs chaînes",
    """
    var s = new System.Text.StringBuilder("SELECT 1 ");
    s.Append("FROM v2.TABLE_A WHERE ALPHA_CODE = 'X'");
    return g.Lire(s.ToString()).Read();
    """,
    """
    var s = "SELECT 1 " + "FROM v2.TABLE_A WHERE ALPHA_CODE = 'X'";
    return g.Lire(s).Read();
    """, ligne: 6);
Refus("un morceau vient d'un paramètre", "SQL assemblé en plusieurs chaînes : « saisi » est un paramètre",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A WHERE ALPHA_CODE = 'X' " + saisi).Read();""",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A WHERE ALPHA_CODE = 'X' " + "AND ALPHA_ID_BETA = 1").Read();""");
Refus("SELECT *", "SELECT * sur v2.TABLE_A",
    """return g.Lire("SELECT * FROM v2.TABLE_A WHERE ALPHA_CODE = 'X'").Read();""",
    """return g.Lire("SELECT COUNT(*) FROM v2.TABLE_A WHERE EXISTS (SELECT * FROM v2.TABLE_B WHERE R_BETA_VALEUR = ALPHA_CODE)").Read();""");
Refus("champ de fusion", "champ de fusion [R_BETA_LIBELLE]",
    """return saisi.Replace("[R_BETA_LIBELLE]", "x");""", null);
Refus("SQL de RIG v2 rangé en donnée", "SQL de RIG v2 rangé en donnée : « FROM TABLE_A »",
    """return g.Lire("SELECT 1 FROM TABLE_A WHERE ALPHA_CODE = 'X'").Read();""",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A WHERE ALPHA_CODE = 'X'").Read();""");
Refus("colonne sans correspondance", "colonne sans correspondance : v2.TABLE_A.ALPHA_SECRET",
    """return g.Lire("SELECT a.ALPHA_SECRET FROM v2.TABLE_A AS a").Read();""",
    """return g.Lire("SELECT a.ALPHA_CODE FROM v2.TABLE_A AS a").Read();""");
Refus("colonne sans correspondance, sans alias", "colonne sans correspondance : v2.TABLE_A.MOTDEPASSE",
    """return g.Lire("SELECT MOTDEPASSE FROM v2.TABLE_A").Read();""", null);
Refus("clé V2 que la carte ne reprend pas (IdV2 est vide pour une ligne neuve)", "clé V2 non reprise par la carte : v2.TABLE_C.GAMMA_ID_GAMMA",
    """return g.Ecrire("DELETE FROM v2.TABLE_C WHERE GAMMA_ID_GAMMA = 3");""",
    """return g.Ecrire("DELETE FROM v2.TABLE_C WHERE GAMMA_NOM = 'X'");""");
Refus("lien dont l'import a changé la valeur (v2 : la clé V2 du greffier ; V3 : son Id)", "lien dont la valeur change : v2.TABLE_A.ALPHA_ID_GAMMA porte GAMMA_ID_GAMMA, ess.Alpha.IdGamma porte ess.Gamma.Id",
    """return g.Lire("SELECT ALPHA_ID_GAMMA FROM v2.TABLE_A").Read();""",
    """return g.Lire("SELECT ALPHA_CODE FROM v2.TABLE_A").Read();""");
Refus("table découpée en plusieurs tables V3", "la table se découpe en plusieurs tables V3 (ess.Delta, ess.DeltaAdresse)",
    """return g.Lire("SELECT 1 FROM v2.TABLE_D WHERE DELTA_NOM = 'X'").Read();""", null, Carte("TABLE_A", "TABLE_D"));
Refus("table fusionnée avec une autre", "la table fusionne avec TABLE_F2 dans ess.Fusion",
    """return g.Lire("SELECT 1 FROM v2.TABLE_F1 WHERE FUS1_NOM = 'X'").Read();""", null, Carte("TABLE_A", "TABLE_F1"));
{
    // --fusions : les noms changent, et la correspondance dit quel filtre reste à écrire.
    var reunie = Correspondance.De(cartes, ["TABLE_F1"], neuves, fusions: true);
    var b = Passer(Methode("""return g.Lire("SELECT 1 FROM v2.TABLE_F1 WHERE FUS1_NOM = 'X'").Read();"""), reunie);
    Exiger(Essai(b) == Methode("""return g.Lire("SELECT 1 FROM ess.Fusion WHERE Nom = 'X'").Read();""") && reunie.Fautes.Any(f => f.Contains("TABLE_F1 : réunie à TABLE_F2 dans ess.Fusion ; ses lectures veulent ce filtre")),
        "A. --fusions : une table réunie à une autre change de nom, le filtre à ajouter est dit", Essai(b) + "\n" + string.Join("\n", reunie.Fautes));
}
{
    // Le modèle cible du plan (docs/reconstruction/modele-v3/modele-cible.tsv) prime sur la carte : ce qu'il refond se refait à la main.
    var fichier = Path.Combine(temporaire.FullName, "modele-cible.tsv");
    File.WriteAllText(fichier, "TableV2\tSort\tTablesV3\tLot\tMotif\r\nTABLE_A\treprise\tess.Alpha\t1\tx\r\nTABLE_B\tdécoupage\tess.Beta;ess.BetaDetail\t1\tx\r\nTABLE_C\tcodes\tess.Alpha\t1\tx\r\nTABLE_F1\tarchive\t-\t1\tx\r\n");
    var carte = Correspondance.De(cartes, ["TABLE_A", "TABLE_B", "TABLE_C"], neuves, Correspondance.LireModeleCible(fichier));
    Refus("table que le modèle cible découpe", "la table se découpe en plusieurs tables V3 (ess.Beta, ess.BetaDetail)",
        """return g.Lire("SELECT 1 FROM v2.TABLE_B WHERE R_BETA_VALEUR = 'X'").Read();""", """return g.Lire("SELECT 1 FROM v2.TABLE_A WHERE ALPHA_CODE = 'X'").Read();""", carte);
    Refus("table de codes que le modèle cible range dans une autre table", "la carte la reprend en ess.Gamma, le modèle cible dans ess.Alpha (codes)",
        """return g.Lire("SELECT 1 FROM v2.TABLE_C WHERE GAMMA_NOM = 'X'").Read();""", null, carte);
}
Refus("colonne d'une autre table, sans alias, que la table V3 porterait aussi", "« Libelle » sans alias",
    """return g.Lire("SELECT 1 FROM rec.Suivi AS s JOIN v2.TABLE_A AS a ON a.ALPHA_ID_ALPHA = s.IdAlpha WHERE Libelle = 'X'").Read();""",
    """return g.Lire("SELECT 1 FROM rec.Suivi AS s JOIN v2.TABLE_A AS a ON a.ALPHA_ID_ALPHA = s.IdAlpha WHERE s.Libelle = 'X'").Read();""");
Refus("la même, dans une sous-requête (captée sans erreur)", "« Code » sans alias",
    """return g.Lire("SELECT 1 FROM rec.Suivi AS s WHERE EXISTS (SELECT 1 FROM v2.TABLE_A WHERE ALPHA_LIBELLE = Code)").Read();""",
    """return g.Lire("SELECT 1 FROM rec.Suivi AS s WHERE EXISTS (SELECT 1 FROM v2.TABLE_A WHERE ALPHA_LIBELLE = s.Code)").Read();""");
Refus("colonne V2 sans alias qui peut venir d'une table aux colonnes inconnues", "elle peut venir de Suivi",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A WHERE EXISTS (SELECT 1 FROM rec.Suivi WHERE Numero = ALPHA_CODE)").Read();""",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A AS a WHERE EXISTS (SELECT 1 FROM rec.Suivi WHERE Numero = a.ALPHA_CODE)").Read();""");
Refus("calcul sur une date devenue datetime2", "calcul sur la date",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A WHERE ALPHA_DATE + 1 > GETDATE()").Read();""",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A WHERE DATEADD(day, 1, ALPHA_DATE) > GETDATE()").Read();""");
Refus("date convertie en texte sans style (le format change sans erreur)", "sans style",
    """return g.Lire("SELECT CONVERT(varchar(20), ALPHA_DATE) AS D FROM v2.TABLE_A").Read();""",
    """return g.Lire("SELECT CONVERT(varchar(20), ALPHA_DATE, 103) AS D FROM v2.TABLE_A").Read();""");
Refus("égalité entre une datetime2 et une datetime restée en V2", "égalité entre la date V3",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A AS a JOIN v2.AUTRE AS x ON x.AUTRE_DATE = a.ALPHA_DATE").Read();""",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A AS a JOIN v2.AUTRE AS x ON x.AUTRE_DATE >= a.ALPHA_DATE").Read();""");
Refus("nombre à virgule devenu decimal, rendu tel quel", "change de type",
    """return g.Lire("SELECT ALPHA_TAUX FROM v2.TABLE_A").Read();""",
    """return g.Lire("SELECT CONVERT(float, ALPHA_TAUX) AS ALPHA_TAUX FROM v2.TABLE_A WHERE ALPHA_TAUX > 2").Read();""");
Refus("dictionnaire déjà rempli, qui connaît la table sous son nom V2", "cherche une valeur sous ce nom",
    """return g.Hauteur("v2.TABLE_B");""", """return g.DejaLue("v2.TABLE_B");""");
Regle("mémoire vide de l'instance, remplie sous le nom reçu : le nom change sans danger ; un code vide devenu NULL se lit comme avant",
    """return g.DejaLue("v2.TABLE_A") && g.Lire("SELECT ALPHA_LIBELLE FROM v2.TABLE_A").Read();""",
    """return g.DejaLue("ess.Alpha") && g.Lire("SELECT Libelle FROM ess.Alpha").Read();""");
Refus("colonne lue par son rang dans un type que la V3 ne rend plus (compile, lève à l'exécution)", "« r.GetInt16(1) » attend Int16, la colonne V3 ess.Beta.NumeroOrdre (int) rend Int32",
    """
    using var r = g.Lire("SELECT R_BETA_VALEUR, ISNULL(R_BETA_ORDRE, 0) FROM v2.TABLE_B");
    return r.Read() ? r.GetInt16(1) : 0;
    """,
    """
    using var r = g.Lire("SELECT R_BETA_VALEUR, ISNULL(R_BETA_ORDRE, 0) FROM v2.TABLE_B");
    return r.Read() ? r.GetInt32(1) : 0;
    """);
Refus("colonne lue par son nom dans un type que la V3 ne rend plus", "attend Int16, la colonne V3 ess.Beta.NumeroOrdre (int) rend Int32",
    """
    using var r = g.Lire("SELECT R_BETA_ORDRE FROM v2.TABLE_B");
    return r["R_BETA_ORDRE"] is short n ? n : 0;
    """,
    """
    using var r = g.Lire("SELECT R_BETA_ORDRE FROM v2.TABLE_B");
    return r["R_BETA_ORDRE"] is DBNull ? 0 : (int)r["R_BETA_ORDRE"];
    """);
Refus("octets d'un texte devenu nvarchar", "DATALENGTH",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A WHERE DATALENGTH(ALPHA_LIBELLE) > 10").Read();""",
    """return g.Lire("SELECT 1 FROM v2.TABLE_A WHERE LEN(ALPHA_LIBELLE) > 10").Read();""");
Refus("INSERT sans la liste de ses colonnes", "INSERT sans la liste de ses colonnes",
    """return g.Ecrire("INSERT INTO v2.TABLE_A SELECT 'X', NULL");""",
    """return g.Ecrire("INSERT INTO v2.TABLE_A (ALPHA_CODE, ALPHA_LIBELLE) SELECT 'X', NULL");""");
Refus("INSERT qui donne la clé, que la base V3 donne (IDENTITY)", "INSERT qui donne la clé V2 ALPHA_ID_ALPHA",
    """return g.Ecrire("INSERT INTO v2.TABLE_A (ALPHA_ID_ALPHA, ALPHA_CODE) VALUES (1, 'X')");""",
    """return g.Ecrire("INSERT INTO v2.TABLE_A (ALPHA_CODE) VALUES ('X')");""");
Refus("aide d'insertion sans une colonne obligatoire de la table V3", "INSERT sans la colonne obligatoire ess.Alpha.Code",
    """return g.Inserer("v2.TABLE_A", "ALPHA_ID_ALPHA", new Dictionary<string, object?> { ["ALPHA_LIBELLE"] = "X" });""",
    """return g.Inserer("v2.TABLE_A", "ALPHA_ID_ALPHA", new Dictionary<string, object?> { ["ALPHA_CODE"] = "X" });""");
Refus("aide qui cherche la table dans un dictionnaire sous son nom V2", "qui la connaît sous ce nom",
    """return g.Taille("v2.TABLE_B");""", """return g.Taille("v2.TABLE_A");""");
Refus("aide qui compare le nom à une donnée de la base", "compare le nom à une donnée",
    """return g.Suivi("v2.TABLE_A");""", """return g.Colonne("v2.TABLE_A", "ALPHA_CODE");""");
Refus("liste des colonnes qui sert à construire un nom", "sert à construire un nom",
    """
    var c = g.Colonnes("v2.TABLE_A");
    string N(string nom) => c.Contains(nom) ? nom : "NULL";
    return N(saisi);
    """,
    """
    var c = g.Colonnes("v2.TABLE_A");
    return c.Contains("ALPHA_CODE") && c.Count > 0;
    """);
Refus("table et colonne rangées en donnée", "est rangée en donnée",
    """(string, string)[] t = [("v2.TABLE_A", "ALPHA_CODE")]; return t.Length;""", null);
Refus("message qui nomme la table", "pas du SQL",
    """return $"la table v2.TABLE_A ne garde rien de {saisi}";""", null);
Refus("requête partagée avec une autre, refusée : les deux restent en V2", "morceau partagé avec un autre SQL",
    """
    const string clause = "a.ALPHA_CODE = 'X'";
    return g.Lire($"SELECT 1 FROM v2.TABLE_A AS a WHERE {clause}").Read() | g.Lire($"SELECT * FROM v2.TABLE_A AS a WHERE {clause}").Read();
    """,
    """
    const string clause = "a.ALPHA_CODE = 'X'";
    return g.Lire($"SELECT 1 FROM v2.TABLE_A AS a WHERE {clause}").Read() | g.Lire($"SELECT 2 FROM v2.TABLE_A AS a WHERE {clause}").Read();
    """, ligne: 6);
{
    var b = Passer(Methode("""return g.Traduire("SELECT 1 FROM v2.TABLE_A WHERE ALPHA_CODE = 'X'").Read();"""));
    Exiger(b.ALaMain.Any(c => c.Raison.Contains("« Traduire » reçoit ce SQL réécrit et traite « v2. » comme un texte")), "B. SQL passé à du code qui traduit « v2. » : signalé", string.Join("\n", b.ALaMain));
    b = Passer(Methode("""string[] schemas = ["v2", "rec"]; return g.Lire($"SELECT 1 FROM v2.{saisi}").Read() && schemas.Length > 0;"""));
    Exiger(b.ALaMain.Any(c => c.Raison.StartsWith("liste de schémas qui nomme v2 sans ess", StringComparison.Ordinal)) && b.Dynamiques.Any(c => c.Fichier == "Serveur/Essai.cs"),
           "B. liste de schémas sans celui des tables neuves, table construite (« v2.{nom} ») : signalées", string.Join("\n", b.ALaMain.Concat(b.Dynamiques)));
    b = Passer(Methode("""return System.Text.RegularExpressions.Regex.Replace(saisi, @"(?<=FROM\s+)(AUTRE|TABLE_B)\b", "v2.$1");"""));
    Exiger(b.Dynamiques.Any(c => c.Raison.Contains("le nom nu de la table TABLE_B")), "B. table nommée sans schéma dans un motif (le code la préfixe lui-même) : signalée", string.Join("\n", b.ALaMain.Concat(b.Dynamiques)));
    b = Passer(Methode("""return g.Lire("SELECT 1 FROM v2.TABLE_A AS a JOIN v2.AUTRE AS x ON x.AUTRE_CODE = @c AND a.ALPHA_CODE = @c", new SqlParameter("@c", SqlDbType.VarChar, 10)).Read();"""));
    Exiger(Essai(b).Contains("SqlDbType.VarChar") && b.ARelire.Any(c => c.Raison.Contains("@c (SqlDbType.VarChar) sert aussi")), "B. paramètre qui sert aussi à une table restée en V2 : son type reste, signalé", string.Join("\n", b.ARelire));
    b = Passer(Methode("""return g.Lire("SELECT 1 FROM v2.TABLE_A AS a WHERE a.ALPHA_DATE = @d", new SqlParameter("@d", jour)).Read();"""));
    Exiger(b.Lectures.All(l => l.Reecrite) && b.ARelire.Any(c => c.Raison.Contains("@d sans type")), "B. date comparée par égalité à un paramètre sans type : réécrit, signalé", string.Join("\n", b.ARelire));
    var garde = aides.Replace("^(v2|ess)", "^(v2|rec)");
    b = Moteur.Executer(CodeCs.De(new Dictionary<string, string> { ["Serveur/Aides.cs"] = garde, ["Serveur/Essai.cs"] = Methode("""return g.Inserer("v2.TABLE_A", "ALPHA_ID_ALPHA", new Dictionary<string, object?> { ["ALPHA_CODE"] = 1 });""") }), Carte());
    Exiger(b.ALaMain.Any(c => c.Raison.Contains("la garde « Ecrite »") && c.Raison.Contains("y ajouter le schéma ess")), "B. garde d'écriture qui refuserait la table neuve : signalée", string.Join("\n", b.ALaMain));
}

// ============================================================ C. LA LIGNE DE COMMANDE

{
    // Le vrai domaine ref (CIVILITE -> ref.Civilite), sur un petit dépôt fabriqué : CRLF, marque UTF-8.
    var depot = Path.Combine(temporaire.FullName, "depot");
    Directory.CreateDirectory(Path.Combine(depot, "Serveur"));
    var fichier = Path.Combine(depot, "Serveur", "Lecteur.cs");
    var avant = Encoding.UTF8.Preamble.ToArray().Concat(Encoding.UTF8.GetBytes("class L\r\n{\r\n    // Civilité : v2.CIVILITE\r\n    const string Q = \"SELECT R_CIVILITE_VALEUR FROM v2.CIVILITE\";\r\n    string M() => Q;\r\n}\r\n")).ToArray();
    var apres = Encoding.UTF8.Preamble.ToArray().Concat(Encoding.UTF8.GetBytes("class L\r\n{\r\n    // Civilité : v2.CIVILITE\r\n    const string Q = \"SELECT Code FROM ref.Civilite\";\r\n    string M() => Q;\r\n}\r\n")).ToArray();
    File.WriteAllBytes(fichier, avant);
    int Lancer(out string sortie, params string[] args)
    {
        var s = new StringWriter();
        var code = LigneDeCommande.Executer(["--racine", depot, "--migrations", Path.Combine(PreuveLot5.Depot(), "Base", "migrations"), .. args], s);
        sortie = s.ToString();
        return code;
    }
    var essai = Lancer(out var texte, "--tables", "CIVILITE");
    Exiger(essai == 0 && File.ReadAllBytes(fichier).AsSpan().SequenceEqual(avant) && texte.Contains("MODE ESSAI"), "C. sans --ecrire : le rapport seul, le fichier n'a pas bougé d'un octet", texte);
    var ecrit = Lancer(out texte, "--tables", "CIVILITE", "--ecrire");
    Exiger(ecrit == 0 && File.ReadAllBytes(fichier).AsSpan().SequenceEqual(apres), "C. --ecrire : seuls les noms changent ; CRLF, accents, commentaire et marque UTF-8 restent", texte + File.ReadAllText(fichier));
    var encore = Lancer(out texte, "--tables", "CIVILITE");
    Exiger(encore == 0 && texte.Contains("du périmètre : 0"), "C. second passage : plus rien à réécrire", texte);
    File.WriteAllText(fichier, "class L { string M() => \"SELECT * FROM v2.CIVILITE\"; }");
    Exiger(Lancer(out texte, "--tables", "CIVILITE") == 1, "C. un endroit à la main : code 1", texte);
    Exiger(Lancer(out texte, "--tables", "TABLE_INCONNUE") == 3 && texte.Contains("n'est pas dans la correspondance"), "C. table absente de la correspondance : refusée, code 3", texte);
    Exiger(Lancer(out texte) == 3 && Lancer(out texte, "--tables", "CIVILITE", "--nimporte") == 3, "C. commande mal formée : code 3", texte);
}

// ============================================================ D. LA PREUVE EN VRAI

try { await PreuveLot5.JouerAsync(Exiger, contreLaBase: args.Contains("base"), temporaire.FullName); }
finally { temporaire.Delete(recursive: true); }

Console.WriteLine();
Console.WriteLine(echecs.Count == 0 ? "ReecritureCheck : tout est vert." : $"ReecritureCheck : {echecs.Count} échec(s).");
return echecs.Count == 0 ? 0 : 1;

/// <summary>Une table du monde d'essai (schéma « ess »).</summary>
sealed record CarteEssai(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
{
    public override string Schema => "ess";
}
