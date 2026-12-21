using Microsoft.Data.SqlClient;
using RigV3.Base;

// ============================================================
// BANC DES REGLES DU MODELE NEUF de la base V3 (lot 2 du plan plan-ed72ac5b, 2026-12-21).
//
// Les regles, leur raison et leurs exemples : docs/reconstruction/modele-v3/regles.md.
// Ce banc tient celles qu'un catalogue SQL peut juger seul :
//   R1  aucune colonne varchar, char, text, ntext, datetime, smalldatetime, money,
//       smallmoney, float, real ni image (type d'origine : un type alias sur varchar
//       est refuse comme varchar) ;
//   R2  toute table a une cle primaire ;
//   R3  toute cle etrangere est fiable : ni desactivee (NOCHECK CONSTRAINT), ni posee
//       WITH NOCHECK sur des lignes jamais verifiees ;
//   R4  toute cle etrangere est indexee : un index actif dont les PREMIERES colonnes
//       de cle sont exactement les siennes (dans n'importe quel ordre). Un index ou
//       elle n'arrive qu'en deuxieme position ne sert ni la jointure ni la
//       suppression du parent : il ne compte pas.
//
// LE CHAMP. Tous les schemas que creent les migrations, SAUF :
//   v2     la copie telle quelle des tables de RIG v2, remplacee domaine par domaine
//          (lots 4 a 9) puis retiree ;
//   rec    la recopie V2 <-> V3, retiree au lot 10 ;
//   rigv3  le journal du migrateur, cree par Base/Migrateur.cs et non par une migration.
// Une liste d'EXCLUSION et non d'inclusion : le schema d'un domaine neuf est controle
// des sa premiere migration, sans que personne ne pense a l'ajouter ici.
//
// DEUX PASSES.
//   1. Toutes les migrations du depot, sur une base jetable : aucun ecart.
//   2. Contre-epreuve, sur une autre base jetable : une migration d'essai viole chaque
//      regle une fois, a cote de son jumeau conforme et de tables v2/rec hors champ.
//      Le controle doit trouver EXACTEMENT les violations posees : ni moins (une regle
//      qui ne voit plus rien rendrait la passe 1 verte a tort), ni plus (le jumeau
//      passe, les schemas exclus sont ignores).
// Il lui faut le SQL Server de developpement : docker compose up -d (racine du depot).
// ============================================================

var echecs = new List<string>();
void Exiger(bool ok, string quoi)
{
    Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
    if (!ok) echecs.Add(quoi);
}

var racine = new DirectoryInfo(AppContext.BaseDirectory);
while (racine is not null && !Directory.Exists(Path.Combine(racine.FullName, "Base", "migrations"))) racine = racine.Parent;
if (racine is null)
{
    Console.WriteLine("ECHEC : dossier Base/migrations introuvable au-dessus de " + AppContext.BaseDirectory);
    return 1;
}
var migrations = Path.Combine(racine.FullName, "Base", "migrations");

// --- 1. Toutes les migrations du depot ------------------------------------------------
await using (var b = await BaseJetable.CreerAsync("ModeleV3Check"))
{
    RapportMigrations rapport;
    try { rapport = await Migrateur.AppliquerAsync(b.Connexion, migrations); }
    catch (ErreurMigration e)
    {
        Exiger(false, $"toutes les migrations se jouent sur une base neuve : {e.Message}");
        Console.WriteLine($"{echecs.Count} ECHEC(S).");
        return 1;
    }
    Console.WriteLine($"{rapport.Jouees.Count} migrations de {migrations} jouees sur {b.Nom}");
    var bilan = await RegleModele.ControlerAsync(b.Connexion);
    Console.WriteLine("Schemas controles : " + string.Join(", ", bilan.Controles.Select(s => $"{s.Key} ({s.Value} tables)")));
    Console.WriteLine("Schemas hors champ : " + string.Join(", ", bilan.Exclus.Select(s => $"{s.Key} ({s.Value} tables)")));
    Exiger(new[] { "soc", "num", "edi", "commun" }.All(bilan.Controles.ContainsKey),
        "les schemas soc, num, edi et commun sont crees par les migrations et controles");
    foreach (var e in bilan.Ecarts) Console.WriteLine("    " + e);
    foreach (var regle in bilan.Ecarts.GroupBy(e => e.Regle).OrderBy(g => g.Key))
        Console.WriteLine($"    {regle.Key} : {regle.Count()} ecart(s) -- " +
            string.Join(", ", regle.GroupBy(e => e.Schema).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}")));
    Exiger(bilan.Ecarts.Count == 0,
        $"toutes les migrations : aucun type interdit, aucune table sans cle primaire, aucune cle etrangere non fiable ou non indexee ({bilan.Ecarts.Count} ecart(s))");
}

// --- 2. Contre-epreuve : chaque regle violee une fois, a cote de son jumeau conforme ----
var dossierEssai = Path.Combine(Path.GetTempPath(), "ModeleV3Check_" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(dossierEssai);
try
{
    await File.WriteAllTextAsync(Path.Combine(dossierEssai, "ESSAI-001_regles.sql"), RegleModele.MigrationEssai);
    await using var b = await BaseJetable.CreerAsync("ModeleV3CheckEssai");
    await Migrateur.AppliquerAsync(b.Connexion, dossierEssai);
    var bilan = await RegleModele.ControlerAsync(b.Connexion);
    var trouves = bilan.Ecarts.Select(e => e.Cle).ToHashSet(StringComparer.Ordinal);

    Exiger(bilan.Controles.ContainsKey("essai") && !bilan.Controles.ContainsKey("v2") && !bilan.Controles.ContainsKey("rec"),
        "un schema neuf (essai) est controle sans etre declare ; v2 et rec sont hors champ");
    foreach (var attendu in RegleModele.EcartsAttendus)
        Exiger(trouves.Contains(attendu), $"contre-epreuve : refuse {attendu}");
    var enTrop = trouves.Except(RegleModele.EcartsAttendus).OrderBy(c => c, StringComparer.Ordinal).ToList();
    Exiger(enTrop.Count == 0,
        "contre-epreuve : le jumeau conforme (nvarchar, nchar, datetime2, date, decimal(19,4), bit, varbinary, cle etrangere " +
        "indexee par un index, une cle primaire ou un index compose dans l'autre ordre) et les tables v2/rec ne sont pas refuses" +
        (enTrop.Count == 0 ? "" : " -- refuses a tort : " + string.Join(", ", enTrop)));
}
finally
{
    try { Directory.Delete(dossierEssai, recursive: true); } catch (IOException) { }
}

Console.WriteLine();
Console.WriteLine(echecs.Count == 0
    ? "TOUT VERT : les migrations tiennent les regles du modele neuf (types, cles primaires, cles etrangeres fiables et indexees)."
    : $"{echecs.Count} ECHEC(S).");
return echecs.Count == 0 ? 0 : 1;

/// <summary>Un ecart a une regle. <see cref="Objet"/> : la colonne (R1) ou la cle etrangere (R3, R4) ; vide pour R2.</summary>
sealed record Ecart(string Regle, string Schema, string Table, string Objet, string Detail)
{
    public string Cle => $"{Regle} {Schema}.{Table}{(Objet.Length > 0 ? "." + Objet : "")}";
    public override string ToString() => $"{Cle} : {Detail}";
}

/// <summary>Ce que le catalogue dit de la base : schemas controles et exclus (nombre de tables), et les ecarts.</summary>
sealed record Bilan(SortedDictionary<string, int> Controles, SortedDictionary<string, int> Exclus, List<Ecart> Ecarts);

static class RegleModele
{
    /// <summary>Hors champ : la copie V2 (v2), la recopie (rec), le journal du migrateur (rigv3).</summary>
    public static readonly string[] SchemasExclus = ["v2", "rec", "rigv3"];

    /// <summary>Types refuses (R1), par leur type systeme d'origine.</summary>
    public static readonly string[] TypesInterdits =
        ["varchar", "char", "text", "ntext", "datetime", "smalldatetime", "money", "smallmoney", "float", "real", "image"];

    public static async Task<Bilan> ControlerAsync(string connexion)
    {
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        var exclus = string.Join(", ", SchemasExclus.Select(s => $"N'{s}'"));
        var champ = $"t.is_ms_shipped = 0 AND s.name NOT IN ({exclus})";

        var controles = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var horsChamp = new SortedDictionary<string, int>(StringComparer.Ordinal);
        await Lire($"""
            SELECT s.name, COUNT(*), CASE WHEN s.name IN ({exclus}) THEN 1 ELSE 0 END
            FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id
            WHERE t.is_ms_shipped = 0
            GROUP BY s.name;
            """, r => (r.GetInt32(2) == 1 ? horsChamp : controles)[r.GetString(0)] = r.GetInt32(1));

        var ecarts = new List<Ecart>();

        // R1 -- le type d'origine (system_type_id) : un type alias sur varchar reste du varchar.
        await Lire($"""
            SELECT s.name, t.name, c.name, TYPE_NAME(c.system_type_id), TYPE_NAME(c.user_type_id)
            FROM sys.columns c
            JOIN sys.tables t ON t.object_id = c.object_id
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            WHERE {champ} AND TYPE_NAME(c.system_type_id) IN ({string.Join(", ", TypesInterdits.Select(x => $"N'{x}'"))});
            """, r => ecarts.Add(new Ecart("R1-type", r.GetString(0), r.GetString(1), r.GetString(2),
                r.GetString(3) == r.GetString(4) ? r.GetString(3) : $"{r.GetString(4)} (alias de {r.GetString(3)})")));

        // R2
        await Lire($"""
            SELECT s.name, t.name
            FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id
            WHERE {champ}
              AND NOT EXISTS (SELECT 1 FROM sys.key_constraints k WHERE k.parent_object_id = t.object_id AND k.type = 'PK');
            """, r => ecarts.Add(new Ecart("R2-cle-primaire", r.GetString(0), r.GetString(1), "", "table sans cle primaire")));

        // R3
        await Lire($"""
            SELECT s.name, t.name, fk.name, fk.is_disabled, fk.is_not_trusted
            FROM sys.foreign_keys fk
            JOIN sys.tables t ON t.object_id = fk.parent_object_id
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            WHERE {champ} AND (fk.is_disabled = 1 OR fk.is_not_trusted = 1);
            """, r => ecarts.Add(new Ecart("R3-cle-etrangere-fiable", r.GetString(0), r.GetString(1), r.GetString(2),
                r.GetBoolean(3) ? "cle etrangere desactivee" : "cle etrangere non fiable (posee WITH NOCHECK)")));

        // R4 -- un index actif dont les N premieres colonnes de cle sont les N colonnes de la cle etrangere.
        await Lire($"""
            SELECT s.name, t.name, fk.name,
                   STUFF((SELECT N', ' + COL_NAME(x.parent_object_id, x.parent_column_id)
                          FROM sys.foreign_key_columns x WHERE x.constraint_object_id = fk.object_id
                          ORDER BY x.constraint_column_id FOR XML PATH(N'')), 1, 2, N'')
            FROM sys.foreign_keys fk
            JOIN sys.tables t ON t.object_id = fk.parent_object_id
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            WHERE {champ}
              AND NOT EXISTS (
                SELECT 1 FROM sys.indexes i
                WHERE i.object_id = fk.parent_object_id AND i.type IN (1, 2) AND i.is_disabled = 0 AND i.is_hypothetical = 0
                  AND NOT EXISTS (
                    SELECT 1 FROM sys.foreign_key_columns fkc
                    WHERE fkc.constraint_object_id = fk.object_id
                      AND NOT EXISTS (
                        SELECT 1 FROM sys.index_columns ic
                        WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                          AND ic.column_id = fkc.parent_column_id AND ic.is_included_column = 0
                          AND ic.key_ordinal BETWEEN 1 AND (SELECT COUNT(*) FROM sys.foreign_key_columns n
                                                            WHERE n.constraint_object_id = fk.object_id))));
            """, r => ecarts.Add(new Ecart("R4-cle-etrangere-indexee", r.GetString(0), r.GetString(1), r.GetString(2),
                $"aucun index ne commence par ({r.GetString(3)})")));

        ecarts.Sort((a, b) => string.CompareOrdinal(a.Cle, b.Cle));
        return new Bilan(controles, horsChamp, ecarts);

        async Task Lire(string sql, Action<SqlDataReader> ligne)
        {
            await using var cmd = new SqlCommand(sql, cn);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync()) ligne(r);
        }
    }

    /// <summary>
    /// La migration d'essai de la contre-epreuve (schema « essai », cree par le migrateur d'apres le prefixe).
    /// Chaque refus a son jumeau accepte : meme regle, autre cote.
    /// </summary>
    public const string MigrationEssai = """
        -- Contre-epreuve de tests/ModeleV3Check : chaque regle violee une fois, a cote de son jumeau conforme.
        CREATE TYPE essai.LibelleCourt FROM varchar(30) NULL;
        GO
        -- R1 refuse : chaque type interdit, et un type alias sur varchar.
        CREATE TABLE essai.Interdit (
            Id           int            NOT NULL CONSTRAINT PK_Interdit PRIMARY KEY,
            Texte        varchar(20)    NULL,
            Code         char(2)        NULL,
            Note         text           NULL,
            NoteU        ntext          NULL,
            Le           datetime       NULL,
            LePetit      smalldatetime  NULL,
            Montant      money          NULL,
            MontantPetit smallmoney     NULL,
            Taux         float          NULL,
            TauxReel     real           NULL,
            Image        image          NULL,
            Libelle      essai.LibelleCourt);
        -- R1 accepte : le jumeau.
        CREATE TABLE essai.Permis (
            Id       int            NOT NULL CONSTRAINT PK_Permis PRIMARY KEY,
            Texte    nvarchar(20)   NULL,
            Code     nchar(2)       NULL,
            Note     nvarchar(max)  NULL,
            Le       datetime2(0)   NULL,
            Jour     date           NULL,
            Montant  decimal(19,4)  NULL,
            Actif    bit            NOT NULL CONSTRAINT DF_Permis_Actif DEFAULT 0,
            Contenu  varbinary(max) NULL,
            Nom      sysname        NULL);
        -- R2 refuse / accepte.
        CREATE TABLE essai.SansCle (Id int NOT NULL, Libelle nvarchar(20) NULL);
        CREATE TABLE essai.Parent (
            Id   int NOT NULL CONSTRAINT PK_Parent PRIMARY KEY,
            Rang int NOT NULL,
            CONSTRAINT UQ_Parent_Id_Rang UNIQUE (Id, Rang));
        -- R4 accepte : index sur la colonne ; cle primaire qui est la cle etrangere ; index compose dans l'autre ordre.
        CREATE TABLE essai.EnfantIndexe (
            Id int NOT NULL CONSTRAINT PK_EnfantIndexe PRIMARY KEY,
            ParentId int NOT NULL CONSTRAINT FK_EnfantIndexe_Parent REFERENCES essai.Parent (Id),
            INDEX IX_EnfantIndexe_ParentId (ParentId));
        CREATE TABLE essai.Prolongement (
            ParentId int NOT NULL CONSTRAINT PK_Prolongement PRIMARY KEY
                                  CONSTRAINT FK_Prolongement_Parent REFERENCES essai.Parent (Id));
        CREATE TABLE essai.EnfantCompose (
            Id int NOT NULL CONSTRAINT PK_EnfantCompose PRIMARY KEY,
            ParentId int NOT NULL, ParentRang int NOT NULL,
            CONSTRAINT FK_EnfantCompose_Parent FOREIGN KEY (ParentId, ParentRang) REFERENCES essai.Parent (Id, Rang),
            INDEX IX_EnfantCompose_ParentRang_ParentId (ParentRang, ParentId));
        -- R4 refuse : aucun index ; index ou la cle n'arrive qu'en deuxieme ; index desactive.
        CREATE TABLE essai.EnfantSansIndex (
            Id int NOT NULL CONSTRAINT PK_EnfantSansIndex PRIMARY KEY,
            ParentId int NOT NULL CONSTRAINT FK_EnfantSansIndex_Parent REFERENCES essai.Parent (Id));
        CREATE TABLE essai.EnfantIndexSecond (
            Id int NOT NULL CONSTRAINT PK_EnfantIndexSecond PRIMARY KEY,
            Autre int NOT NULL,
            ParentId int NOT NULL CONSTRAINT FK_EnfantIndexSecond_Parent REFERENCES essai.Parent (Id),
            INDEX IX_EnfantIndexSecond_Autre_ParentId (Autre, ParentId));
        CREATE TABLE essai.EnfantIndexDesactive (
            Id int NOT NULL CONSTRAINT PK_EnfantIndexDesactive PRIMARY KEY,
            ParentId int NOT NULL CONSTRAINT FK_EnfantIndexDesactive_Parent REFERENCES essai.Parent (Id),
            INDEX IX_EnfantIndexDesactive_ParentId (ParentId));
        ALTER INDEX IX_EnfantIndexDesactive_ParentId ON essai.EnfantIndexDesactive DISABLE;
        -- R3 refuse : cle posee WITH NOCHECK ; cle desactivee (toutes deux indexees : seule R3 les refuse).
        CREATE TABLE essai.EnfantNonFiable (
            Id int NOT NULL CONSTRAINT PK_EnfantNonFiable PRIMARY KEY,
            ParentId int NOT NULL,
            INDEX IX_EnfantNonFiable_ParentId (ParentId));
        ALTER TABLE essai.EnfantNonFiable WITH NOCHECK
            ADD CONSTRAINT FK_EnfantNonFiable_Parent FOREIGN KEY (ParentId) REFERENCES essai.Parent (Id);
        CREATE TABLE essai.EnfantDesactive (
            Id int NOT NULL CONSTRAINT PK_EnfantDesactive PRIMARY KEY,
            ParentId int NOT NULL CONSTRAINT FK_EnfantDesactive_Parent REFERENCES essai.Parent (Id),
            INDEX IX_EnfantDesactive_ParentId (ParentId));
        ALTER TABLE essai.EnfantDesactive NOCHECK CONSTRAINT FK_EnfantDesactive_Parent;
        -- Hors champ : v2 et rec gardent la forme V2 jusqu'a leur retrait.
        IF SCHEMA_ID(N'v2') IS NULL EXEC (N'CREATE SCHEMA [v2]');
        IF SCHEMA_ID(N'rec') IS NULL EXEC (N'CREATE SCHEMA [rec]');
        GO
        CREATE TABLE v2.ESSAI_V2 (CODE varchar(10) NULL, LE datetime NULL, MONTANT money NULL);
        CREATE TABLE rec.EssaiRecopie (Texte varchar(10) NULL, ParentId int NULL);
        ALTER TABLE rec.EssaiRecopie WITH NOCHECK
            ADD CONSTRAINT FK_EssaiRecopie_Parent FOREIGN KEY (ParentId) REFERENCES essai.Parent (Id);
        """;

    /// <summary>Exactement ce que la contre-epreuve doit refuser (<see cref="Ecart.Cle"/>).</summary>
    public static readonly string[] EcartsAttendus =
    [
        "R1-type essai.Interdit.Texte", "R1-type essai.Interdit.Code", "R1-type essai.Interdit.Note",
        "R1-type essai.Interdit.NoteU", "R1-type essai.Interdit.Le", "R1-type essai.Interdit.LePetit",
        "R1-type essai.Interdit.Montant", "R1-type essai.Interdit.MontantPetit", "R1-type essai.Interdit.Taux",
        "R1-type essai.Interdit.TauxReel", "R1-type essai.Interdit.Image", "R1-type essai.Interdit.Libelle",
        "R2-cle-primaire essai.SansCle",
        "R3-cle-etrangere-fiable essai.EnfantNonFiable.FK_EnfantNonFiable_Parent",
        "R3-cle-etrangere-fiable essai.EnfantDesactive.FK_EnfantDesactive_Parent",
        "R4-cle-etrangere-indexee essai.EnfantSansIndex.FK_EnfantSansIndex_Parent",
        "R4-cle-etrangere-indexee essai.EnfantIndexSecond.FK_EnfantIndexSecond_Parent",
        "R4-cle-etrangere-indexee essai.EnfantIndexDesactive.FK_EnfantIndexDesactive_Parent",
    ];
}
