using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur.Import;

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
//       suppression du parent : il ne compte pas ;
//   R13 toute cle primaire entiere d'une colonne est IDENTITY, sauf si elle est
//       aussi une cle etrangere (un prolongement un-a-un), ou inscrite avec sa
//       raison (Refonte.ClesSansIdentite). Sans IDENTITY, une ligne neuve prend
//       MAX + 1 : le numero d'une ligne supprimee.
// Et les gardes de la REFONTE (lot 15, 22/12/2026), qui lisent aussi le depot :
//   R14 toute colonne est nommee, avec sa table, par un fichier de Serveur, Pont ou
//       Metier (commentaires retires, cartes de l'import exclues) ou une procedure
//       de la base ; sinon elle est inscrite avec sa raison (ColonnesInscrites) ;
//   R15 chaque table V2 est importee la ou docs/reconstruction/modele-v3/
//       modele-cible.tsv (lot 12) l'envoie.
//   R17 une liste de codes d'un domaine (cle primaire « Code ») a la FORME UNIQUE :
//       Code, Libelle, LibelleAbrege, LibelleEdition, LibelleDeveloppe, Ordre,
//       EstActif, ni Id ni IdV2 (modele-cible.md § 2.3) ; ses autres colonnes sont
//       celles que le code lit (R14).
// Aucune table n'attend plus : les 61 des lots 4 a 6 sont au modele cible (lot 16).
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
    var sansIdentite = bilan.Ecarts.Where(e => e.Regle == RegleModele.CleSansIdentite).ToList();
    var ecarts = bilan.Ecarts.Except(sansIdentite).ToList();
    Exiger(ecarts.Count == 0,
        $"toutes les migrations : aucun type interdit, aucune table sans cle primaire, aucune cle etrangere non fiable ou non indexee ({ecarts.Count} ecart(s))");

    // --- R13 : les identifiants automatiques. Une exception perimee est refusee comme une exception qui manque.
    var cles = sansIdentite.Select(e => $"{e.Schema}.{e.Table}.{e.Objet}").ToList();
    var refusees = cles.Where(c => !Refonte.ClesSansIdentite.ContainsKey(c)).ToList();
    Exiger(refusees.Count == 0, $"R13 : aucune cle entiere sans IDENTITY, hors {Refonte.ClesSansIdentite.Count} inscrites{Liste(refusees)}");
    var clesPerimees = Refonte.ClesSansIdentite.Keys.Where(c => !cles.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
    Exiger(clesPerimees.Count == 0, $"R13 : aucune exception perimee (a retirer de Refonte.ClesSansIdentite){Liste(clesPerimees)}");

    // --- R14 : les colonnes que rien ne nomme.
    var code = Refonte.Code(racine.FullName);
    var modules = await Refonte.ModulesAsync(b.Connexion);
    var colonnes = await Refonte.ColonnesAsync(b.Connexion);
    var mortes = Refonte.ColonnesMortes(colonnes, [.. code.Values, .. modules.Values]);
    var mortesNeuves = mortes.Where(c => !Refonte.ColonnesInscrites.ContainsKey(c)).ToList();
    Console.WriteLine($"Code lu : {code.Count} fichiers de Serveur, Pont et Metier, {modules.Count} modules SQL ; {colonnes.Count} colonnes, {mortes.Count} que rien ne nomme avec leur table " +
                      $"({Refonte.ColonnesInscrites.Count} inscrites)");
    Console.WriteLine("Colonnes par schema : " + string.Join(", ", colonnes.GroupBy(c => c.Split('.')[0]).Select(g => $"{g.Key} {g.Count()} ({g.Select(c => c.Split('.')[1]).Distinct().Count()} tables)")));
    Exiger(mortesNeuves.Count == 0, $"R14 : chaque colonne est nommee par le code avec sa table, ou inscrite avec sa raison{Liste(mortesNeuves)}");
    var colonnesPerimees = Refonte.ColonnesInscrites.Keys.Where(c => !mortes.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
    Exiger(colonnesPerimees.Count == 0, $"R14 : aucune inscription perimee (la colonne est nommee, ou n'existe plus){Liste(colonnesPerimees)}");

    // --- R17 : la forme unique des listes de codes.
    var formes = await Refonte.TypesDesListesAsync(b.Connexion);
    var difformes = Refonte.ListesDifformes(formes);
    Exiger(formes.Count > 0 && difformes.Count == 0, $"R17 : les {formes.Count} listes de codes des domaines ont la forme unique{Liste(difformes)}");

    // --- R15 : chaque table V2 importee la ou le modele cible l'envoie.
    var (regles, fautes) = DomainesImport.Lire(DomainesImport.Decouvrir());
    Exiger(fautes.Count == 0, $"les regles d'import du serveur se lisent{Liste(fautes)}");
    var fichierCible = Path.Combine(racine.FullName, "docs", "reconstruction", "modele-v3", "modele-cible.tsv");
    var detournees = new List<(string Cible, string Motif)>();
    var cibleConnue = File.Exists(fichierCible);
    if (!cibleConnue) Console.WriteLine("R15 : modele-cible.tsv absent (lot 12), garde sans objet");
    else
    {
        var lignes = File.ReadAllLines(fichierCible);
        Exiger(lignes.Length > 1 && lignes[0] == Refonte.EnTeteCible, $"R15 : modele-cible.tsv a son en-tete attendu ({lignes.Length - 1} tables V2)");
        detournees = Refonte.Detournees(regles, Refonte.LireCible(lignes));
        Exiger(detournees.Count == 0, $"R15 : chaque table V2 est importee la ou modele-cible.tsv l'envoie{Liste([.. detournees.Select(d => d.Motif)])}");
    }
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

// --- 2 bis. Chaque source d'import passe la seule porte vers une base V2 (LectureV2) : un « ; » ou un mot qui ecrit, meme dans un texte, l'arretait a l'import (lot 34) ---
{
    static string? Refus(string sql) { try { RigV3.Serveur.Socle.Greffes.LectureV2.ExigerLecture(sql); return null; } catch (InvalidOperationException e) { return e.Message; } }
    var sources = RigV3.Serveur.Import.DomainesImport.Decouvrir().SelectMany(r => r.Tables).ToList();
    var refusees = sources.Where(t => Refus(t.Source) is not null).Select(t => t.Cible).Distinct().ToList();
    Exiger(sources.Count > 0 && refusees.Count == 0, $"les {sources.Count} sources d'import sont des lectures seules, lisibles sur une base V2 {(refusees.Count == 0 ? "" : ": refusees " + string.Join(", ", refusees))}");
}

// --- 3. Contre-epreuves de R14 et R15, sur du code et un modele cible d'essai ----------
{
    HashSet<string>[] code =
    [
        // Le fichier qui lit la table : il nomme Id, Utile ; Morte n'y est que dans un commentaire.
        Refonte.Mots(CodeCSharp.SansCommentaires("var sql = \"SELECT Id, Utile FROM essai.Fiche\"; // Morte : jamais lue")),
        // Un autre fichier nomme une colonne Homonyme, d'une table a lui.
        Refonte.Mots("var sql = \"SELECT Homonyme FROM essai.Autre\";"),
    ];
    var mortes = Refonte.ColonnesMortes(["essai.Fiche.Id", "essai.Fiche.IdV2", "essai.Fiche.Utile", "essai.Fiche.Morte", "essai.Fiche.Homonyme"], code);
    Exiger(mortes.SequenceEqual(["essai.Fiche.Morte", "essai.Fiche.Homonyme"]),
        $"contre-epreuve R14 : refuse une colonne morte (nommee dans un commentaire seul, ou dans un fichier qui ne parle pas de sa table), accepte la colonne lue et la cle de reprise ({string.Join(", ", mortes)})");
    List<string> conforme = ["Code nvarchar", "Libelle nvarchar(200)", "LibelleAbrege nvarchar(50)", "LibelleEdition nvarchar(200)", "LibelleDeveloppe nvarchar(1000)", "Ordre int", "EstActif bit", "CodeInfogreffe nvarchar(15)"];
    var formesEssai = new Dictionary<string, List<string>> { ["ref.Bonne"] = conforme, ["ref.Courte"] = [.. conforme.Where(c => c != "Ordre int")], ["ref.Doublee"] = [.. conforme, "IdV2 nvarchar(7)"] };
    Exiger(string.Join(" ; ", Refonte.ListesDifformes(formesEssai)) == "ref.Courte : Ordre int attendu ; ref.Doublee : IdV2 nvarchar(7) en trop",
        "contre-epreuve R17 : une liste sans Ordre et une liste avec IdV2 refusees, leur jumelle conforme (avec une colonne de plus) acceptee");
    Exiger(Refonte.EstCarte("public sealed class ReglesX : IReglesImport { }") && Refonte.EstCarte("public sealed record Table(string V2) : CarteTable(V2);") && !Refonte.EstCarte("class Y { IReglesImport r; }"),
        "contre-epreuve R14 : une carte de l'import ne compte pas comme un usage, un fichier qui la lit compte");

    TableImport Regle(string v2, string cible) => new(cible, "SELECT 1", "SELECT 1") { Origine = new OrigineV2(v2, "ID", []) };
    var cible = Refonte.LireCible([Refonte.EnTeteCible, "CLIENT\tfusion\tessai.Personne;essai.Adresse\t99\tmotif", "VIEILLE\tarchive\t-\t99\tmotif"]);
    var fautes = Refonte.Detournees(new[] { Regle("CLIENT", "essai.Personne"), Regle("CLIENT", "essai.Adresse"), Regle("CLIENT", "essai.Client"), Regle("VIEILLE", "essai.Vieille"), Regle("INCONNUE", "essai.Inconnue") }
        .Select(t => new RegleImport("essai", t, "banc")), cible).Select(d => d.Motif).ToList();
    Exiger(fautes.SequenceEqual(["CLIENT -> essai.Client : modele-cible.tsv l'envoie dans essai.Personne, essai.Adresse", "VIEILLE -> essai.Vieille : modele-cible.tsv ne l'importe pas (archive)",
                                 "INCONNUE -> essai.Inconnue : INCONNUE n'est pas dans modele-cible.tsv"]),
        $"contre-epreuve R15 : refuse une table importee ailleurs, une archive importee, une table inconnue ; accepte les deux tables prevues ({string.Join(" ; ", fautes)})");
}

Console.WriteLine();
Console.WriteLine(echecs.Count == 0
    ? "TOUT VERT : les migrations tiennent les regles du modele neuf (types, cles primaires, cles etrangeres fiables et indexees, identifiants automatiques), aucune colonne neuve n'est morte, chaque table importee est a sa place."
    : $"{echecs.Count} ECHEC(S).");
return echecs.Count == 0 ? 0 : 1;

// « -- 12 : a, b, c... » : ce qu'un controle rouge nomme ; rien s'il est vert.
static string Liste(IReadOnlyCollection<string> noms) => noms.Count == 0 ? "" : $" -- {noms.Count} : {string.Join(", ", noms.Take(60))}{(noms.Count > 60 ? "..." : "")}";

/// <summary>Un ecart a une regle. <see cref="Objet"/> : la colonne (R1, R13) ou la cle etrangere (R3, R4) ; vide pour R2.</summary>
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

    /// <summary>R13 : une cle primaire entiere d'une colonne, ni IDENTITY ni cle etrangere.</summary>
    public const string CleSansIdentite = "R13-identifiant";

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

        // R13 -- une cle primaire d'une seule colonne entiere, que ni IDENTITY ni une autre table ne numerote.
        await Lire($"""
            SELECT s.name, t.name, c.name
            FROM sys.key_constraints k
            JOIN sys.tables t ON t.object_id = k.parent_object_id
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            JOIN sys.index_columns ic ON ic.object_id = t.object_id AND ic.index_id = k.unique_index_id AND ic.key_ordinal = 1
            JOIN sys.columns c ON c.object_id = t.object_id AND c.column_id = ic.column_id
            WHERE {champ} AND k.type = 'PK' AND c.is_identity = 0 AND TYPE_NAME(c.system_type_id) IN (N'int', N'bigint', N'smallint', N'tinyint')
              AND NOT EXISTS (SELECT 1 FROM sys.index_columns x WHERE x.object_id = t.object_id AND x.index_id = k.unique_index_id AND x.key_ordinal > 1)
              AND NOT EXISTS (SELECT 1 FROM sys.foreign_key_columns f WHERE f.parent_object_id = t.object_id AND f.parent_column_id = c.column_id);
            """, r => ecarts.Add(new Ecart(CleSansIdentite, r.GetString(0), r.GetString(1), r.GetString(2), "cle entiere sans IDENTITY : une ligne neuve reprendrait le numero d'une ligne supprimee")));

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
            Id           int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_Interdit PRIMARY KEY,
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
            Id       int            IDENTITY(1,1) NOT NULL CONSTRAINT PK_Permis PRIMARY KEY,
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
            Id   int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Parent PRIMARY KEY,
            Rang int NOT NULL,
            CONSTRAINT UQ_Parent_Id_Rang UNIQUE (Id, Rang));
        -- R4 accepte : index sur la colonne ; cle primaire qui est la cle etrangere ; index compose dans l'autre ordre.
        CREATE TABLE essai.EnfantIndexe (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_EnfantIndexe PRIMARY KEY,
            ParentId int NOT NULL CONSTRAINT FK_EnfantIndexe_Parent REFERENCES essai.Parent (Id),
            INDEX IX_EnfantIndexe_ParentId (ParentId));
        CREATE TABLE essai.Prolongement (
            ParentId int NOT NULL CONSTRAINT PK_Prolongement PRIMARY KEY
                                  CONSTRAINT FK_Prolongement_Parent REFERENCES essai.Parent (Id));
        CREATE TABLE essai.EnfantCompose (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_EnfantCompose PRIMARY KEY,
            ParentId int NOT NULL, ParentRang int NOT NULL,
            CONSTRAINT FK_EnfantCompose_Parent FOREIGN KEY (ParentId, ParentRang) REFERENCES essai.Parent (Id, Rang),
            INDEX IX_EnfantCompose_ParentRang_ParentId (ParentRang, ParentId));
        -- R4 refuse : aucun index ; index ou la cle n'arrive qu'en deuxieme ; index desactive.
        CREATE TABLE essai.EnfantSansIndex (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_EnfantSansIndex PRIMARY KEY,
            ParentId int NOT NULL CONSTRAINT FK_EnfantSansIndex_Parent REFERENCES essai.Parent (Id));
        CREATE TABLE essai.EnfantIndexSecond (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_EnfantIndexSecond PRIMARY KEY,
            Autre int NOT NULL,
            ParentId int NOT NULL CONSTRAINT FK_EnfantIndexSecond_Parent REFERENCES essai.Parent (Id),
            INDEX IX_EnfantIndexSecond_Autre_ParentId (Autre, ParentId));
        CREATE TABLE essai.EnfantIndexDesactive (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_EnfantIndexDesactive PRIMARY KEY,
            ParentId int NOT NULL CONSTRAINT FK_EnfantIndexDesactive_Parent REFERENCES essai.Parent (Id),
            INDEX IX_EnfantIndexDesactive_ParentId (ParentId));
        ALTER INDEX IX_EnfantIndexDesactive_ParentId ON essai.EnfantIndexDesactive DISABLE;
        -- R3 refuse : cle posee WITH NOCHECK ; cle desactivee (toutes deux indexees : seule R3 les refuse).
        CREATE TABLE essai.EnfantNonFiable (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_EnfantNonFiable PRIMARY KEY,
            ParentId int NOT NULL,
            INDEX IX_EnfantNonFiable_ParentId (ParentId));
        ALTER TABLE essai.EnfantNonFiable WITH NOCHECK
            ADD CONSTRAINT FK_EnfantNonFiable_Parent FOREIGN KEY (ParentId) REFERENCES essai.Parent (Id);
        CREATE TABLE essai.EnfantDesactive (
            Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_EnfantDesactive PRIMARY KEY,
            ParentId int NOT NULL CONSTRAINT FK_EnfantDesactive_Parent REFERENCES essai.Parent (Id),
            INDEX IX_EnfantDesactive_ParentId (ParentId));
        ALTER TABLE essai.EnfantDesactive NOCHECK CONSTRAINT FK_EnfantDesactive_Parent;
        -- R13 refuse : une cle entiere que rien ne numerote. Accepte : IDENTITY (toutes les autres), une cle en texte, une cle composee, et
        -- essai.Prolongement, dont la cle est celle de sa table parente.
        CREATE TABLE essai.SansNumero (Id int NOT NULL CONSTRAINT PK_SansNumero PRIMARY KEY, Libelle nvarchar(20) NULL);
        CREATE TABLE essai.ListeDeCodes (Code nvarchar(10) NOT NULL CONSTRAINT PK_ListeDeCodes PRIMARY KEY, Libelle nvarchar(200) NOT NULL);
        CREATE TABLE essai.CleComposee (Annee smallint NOT NULL, Rang int NOT NULL, CONSTRAINT PK_CleComposee PRIMARY KEY (Annee, Rang));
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
        "R13-identifiant essai.SansNumero.Id",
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

/// <summary>Les gardes de la refonte (lot 15 du plan-ed72ac5b, 22/12/2026) : ce que le catalogue SQL ne dit pas seul.</summary>
static class Refonte
{
    /// <summary>R13 -- les clés entières sans IDENTITY voulues, chacune avec sa raison.</summary>
    public static readonly Dictionary<string, string> ClesSansIdentite = new(StringComparer.OrdinalIgnoreCase)
    {
        ["edi.BodaccApplication.IdFichier"] = "le numéro du fichier BODACC, donné par la base commune (edi.BodaccTransmission) : cette table est dans la base du greffe, sans clé étrangère possible",
        ["soc.Certification.Id"] = "une seule ligne, toujours 1 (CK_Certification_Une)",
        ["soc.CodeEvenement.Code"] = "le code légal de l'événement technique (JET), fixé par la certification NF525",
        ["sed.FormaliteRegistre.IdInscription"] = "le numéro de l'inscription RCS que le registre certifie (v2.INSCRIPTION_RCS.INSRC_ID_INSRC), donné par RIG v2 : un prolongement un-à-un dont le parent est encore en v2, sans clé étrangère possible (SED-018)",
    };

    /// <summary>R14 -- les colonnes qu'aucun code ne nomme avec leur table, gardées quand même, chacune avec sa raison.</summary>
    public static readonly Dictionary<string, string> ColonnesInscrites = new(StringComparer.OrdinalIgnoreCase)
    {
        // Ce que le passage d'un greffe a deja fait (SOC-208) : ecrit et relu par l'outil du passage (Outils/Passage/Etapes.cs), que ce releve ne lit pas (Serveur, Pont, Metier).
        ["soc.PassageEtape.Etape"] = "l'etape : cle, relue par Outils/Passage pour reprendre un passage coupe",
        ["soc.PassageEtape.Empreinte"] = "l'etat de RIG v2 que l'etape a lu : relu par Outils/Passage pour voir s'il a change",
        ["soc.PassageEtape.DebutLe"] = "trace du passage, posee par la base (DEFAULT)",
        ["soc.PassageEtape.FiniLe"] = "trace du passage pour l'exploitant : vide, l'etape a ete coupee",
        ["soc.PassageEtape.Detail"] = "trace du passage pour l'exploitant : ce que l'etape a constate",
        ["edi.CompositionModele.Id"] = "composition d'un document redige en plusieurs maquettes (COMPOSITION_MODELE, 200 lignes) : gardee par l'import, aucun ecran ne la lit encore",
        ["edi.CompositionModele.ModeleDocument"] = "composition d'un document redige en plusieurs maquettes (COMPOSITION_MODELE, 200 lignes) : gardee par l'import, aucun ecran ne la lit encore",
        ["edi.CompositionModele.IdMaquette"] = "composition d'un document redige en plusieurs maquettes (COMPOSITION_MODELE, 200 lignes) : gardee par l'import, aucun ecran ne la lit encore",
        ["edi.CompositionModele.Ordre"] = "composition d'un document redige en plusieurs maquettes (COMPOSITION_MODELE, 200 lignes) : gardee par l'import, aucun ecran ne la lit encore",
        ["edi.BodaccAnterieur.ReleveLe"] = "date du relevé, posée par la base (DEFAULT) : trace d'une reprise faite une fois",
        ["edi.ModeleLotUn.ReprisLe"] = "date de reprise du modèle, posée par la base (DEFAULT) : trace de l'import",
        ["fac.Client.EstDoublon"] = "un code abrégé que RIG v2 donnait à deux clients : écrit par le seul import, lu par l'index qui refuse d'en ajouter un autre (UX_Client_Abrege, FAC-005)",
        ["fac.DemandeTresor.PaiementAnnuleLe"] = "demande de remboursement au Trésor reprise de TPG_DEMANDE (lot 22) ; aucun écran ne montre encore les demandes au Trésor",
        ["fac.DemandeTresor.IdComptePaiementAnnule"] = "demande de remboursement au Trésor reprise de TPG_DEMANDE (lot 22) ; aucun écran ne montre encore les demandes au Trésor",
        ["pcol.CreanceRecue.DeclarePrivilegieEchu"] = "montant déclaré d'une créance reçue : lu sous son nom composé (CreancesPcV2.Declares), que ce relevé ne voit pas",
        ["pcol.CreanceRecue.DeclarePrivilegieNonEchu"] = "montant déclaré d'une créance reçue : lu sous son nom composé (CreancesPcV2.Declares), que ce relevé ne voit pas",
        ["pcol.CreanceRecue.DeclareChirographaireEchu"] = "montant déclaré d'une créance reçue : lu sous son nom composé (CreancesPcV2.Declares), que ce relevé ne voit pas",
        ["pcol.CreanceRecue.DeclareChirographaireNonEchu"] = "montant déclaré d'une créance reçue : lu sous son nom composé (CreancesPcV2.Declares), que ce relevé ne voit pas",
        ["edi.LettreRecommandee.IdCollection"] = "l'envoi groupé d'une lettre : écrit par LettreDossier.cs sous le seul nom de la colonne, que ce relevé ne voit pas",
        ["edi.LettreRecommandee.ComplementNom"] = "le complément du nom sur l'enveloppe : écrit par LettreDossier.cs sous le seul nom de la colonne, que ce relevé ne voit pas",
        ["pcol.Prevention.LienProcedure"] = "lien avec l'affaire principale, saisi sur 4 préventions de RIG_DEV : repris, aucun écran ne le montre encore",
        ["num.NumeroRendu.RenduLe"] = "date où le numéro a été rendu, posée par la base (DEFAULT) : trace d'un numéro légal",
        ["soc.ArchiveFiscale.ProduiteLe"] = "date de production de l'archive, posée par la base (DEFAULT) : trace exigée d'une archive fiscale",
        ["soc.GabaritReda.ReprisLe"] = "date de reprise du gabarit, posée par la base (DEFAULT) : trace de l'import",
        ["pcol.Chambre.ACalculNumeroAppel"] = "lue par la preparation d'audience (EcrivainPreparationAudience.LireAudienceAsync), qui joint la table par AudiencesV2.Jointures",
        ["pcol.Chambre.APreaudienceOrdreCroissant"] = "lue par la preparation d'audience (EcrivainPreparationAudience.LireAudienceAsync), qui joint la table par AudiencesV2.Jointures",
        ["pcol.Section.ACalculNumeroAppel"] = "lue par la preparation d'audience (EcrivainPreparationAudience.LireAudienceAsync), qui joint la table par AudiencesV2.Jointures",
        ["pcol.Section.APreaudienceOrdreCroissant"] = "lue par la preparation d'audience (EcrivainPreparationAudience.LireAudienceAsync), qui joint la table par AudiencesV2.Jointures",
        ["rcs.DiligenceExclue.ExclueLe"] = "quand un dossier a ete ecarte des relances : trace d'une decision du greffe, gardee par le modele cible (§ 4.4)",
        ["rcs.DiligenceExclue.IdCompte"] = "qui l'a ecarte : meme trace",
        ["rcs.Dossier.FinalGestion"] = "lue et corrigée par la fiche « Informations du dossier », sous son nom de RIG v2 (LectureInformationsDossier et EcritureInformationsDossier passent par la carte)",
        ["rcs.Dossier.NumeroArchivage"] = "lue et corrigée par la fiche « Informations du dossier », sous son nom de RIG v2 (LectureInformationsDossier et EcritureInformationsDossier passent par la carte)",
        ["rcs.Insaisissabilite.LieuPublication"] = "lue et corrigée par la fiche « Informations du dossier », sous son nom de RIG v2 (LectureInformationsDossier et EcritureInformationsDossier passent par la carte)",
        ["rcs.TypeEvenementRegistre.CodeInpi"] = "règle de l'événement que la recette de chaque tâche nomme (Metier/RecetteTache.cs) ; l'envoi au partenaire la lira (lot 24)",
        ["rcs.TypeEvenementRegistre.EstNotifieAuPrincipal"] = "règle de l'événement que la recette de chaque tâche nomme (Metier/RecetteTache.cs) ; l'envoi au partenaire la lira (lot 24)",
        ["rcs.TypeEvenementRegistre.EstNotifieAuSecondaire"] = "règle de l'événement que la recette de chaque tâche nomme (Metier/RecetteTache.cs) ; l'envoi au partenaire la lira (lot 24)",
        ["rcs.TypeEvenementRegistre.RubriqueBodaccB1"] = "la rubrique BODACC d'une société commerciale, à côté des trois autres rubriques de l'événement que l'annonce lit déjà",
        ["soc.FamilleJournal.Libelle"] = "le nom lisible de la famille, écrit par les migrations pour qui relit le journal en base",
        ["soc.FamilleJournal.Facturation"] = "lue par la contrainte CK_FamilleJournal_Facturation : une famille de facturation se garde six ans au moins",
        ["sed.Purge.DebutUtc"] = "l'instant universel du début de la purge, posé par la base (DEFAULT SYSUTCDATETIME()) à côté de l'heure locale du greffe : trace qui ordonne les purges de greffes de fuseaux différents (SED-016)",
        // Les echanges avec l'INSEE et les centres de formalites (EDI-026, lot 24) : l'historique d'un greffe, garde et montre par aucun ecran de la V3.
        ["edi.AvisInsee.Sigle"] = "ce que l'avis de l'INSEE dit de l'entreprise, garde tel que recu",
        ["edi.AvisInsee.NomNaissance"] = "ce que l'avis de l'INSEE dit de l'entreprise, garde tel que recu",
        ["edi.AvisInsee.CategorieJuridique"] = "ce que l'avis de l'INSEE dit de l'entreprise, garde tel que recu",
        ["edi.AvisInsee.Effectif"] = "ce que l'avis de l'INSEE dit de l'entreprise, garde tel que recu",
        ["edi.AvisInsee.EffectifEtablissement"] = "ce que l'avis de l'INSEE dit de l'entreprise, garde tel que recu",
        ["edi.AvisInsee.NombreEtablissements"] = "ce que l'avis de l'INSEE dit de l'entreprise, garde tel que recu",
        ["edi.AvisInsee.Commentaires"] = "ce que l'avis de l'INSEE dit de l'entreprise, garde tel que recu",
        ["edi.AvisInsee.SirenMisAJourLe"] = "la suite donnee par RIG v2 a l'avis : historique",
        ["edi.AvisInsee.EstSirenMisAJour"] = "la suite donnee par RIG v2 a l'avis : historique",
        ["edi.AvisInsee.EstApeMisAJour"] = "la suite donnee par RIG v2 a l'avis : historique",
        ["edi.AvisInsee.ProblemeLe"] = "la suite donnee par RIG v2 a l'avis : historique",
        ["edi.AvisInsee.Probleme"] = "la suite donnee par RIG v2 a l'avis : historique",
        ["edi.DemandeSiren.NumeroLiaison"] = "demande de SIREN en ligne, qu'aucun ecran de la V3 ne lit : historique ; seuls ses documents servent encore (purge)",
        ["edi.DemandeSiren.EnvoyeeLe"] = "demande de SIREN en ligne, qu'aucun ecran de la V3 ne lit : historique ; seuls ses documents servent encore (purge)",
        ["edi.DemandeSiren.RecueLe"] = "demande de SIREN en ligne, qu'aucun ecran de la V3 ne lit : historique ; seuls ses documents servent encore (purge)",
        ["edi.DemandeSiren.Siren"] = "demande de SIREN en ligne, qu'aucun ecran de la V3 ne lit : historique ; seuls ses documents servent encore (purge)",
        ["edi.DemandeSiren.Nic"] = "demande de SIREN en ligne, qu'aucun ecran de la V3 ne lit : historique ; seuls ses documents servent encore (purge)",
        ["edi.LiasseDestinataire.PriseEnChargeLe"] = "ce que l'organisme a repondu a la liasse : historique",
        ["edi.LiasseDestinataire.PriseEnChargeFichier"] = "ce que l'organisme a repondu a la liasse : historique",
        ["edi.LiasseDestinataire.AvisLe"] = "ce que l'organisme a repondu a la liasse : historique",
        ["edi.LiasseDestinataire.AvisFichier"] = "ce que l'organisme a repondu a la liasse : historique",
        ["edi.LiasseDestinataire.AvisEtat"] = "ce que l'organisme a repondu a la liasse : historique",
        ["edi.LiasseDestinataire.AvisLot"] = "ce que l'organisme a repondu a la liasse : historique",
        ["edi.LiasseDestinataire.AccuseLe"] = "ce que l'organisme a repondu a la liasse : historique",
        ["edi.LiasseDestinataire.AccuseFichier"] = "ce que l'organisme a repondu a la liasse : historique",
        ["edi.LiasseDestinataire.AccuseEtat"] = "ce que l'organisme a repondu a la liasse : historique",
        ["edi.LiasseDestinataire.AccuseLot"] = "ce que l'organisme a repondu a la liasse : historique",
        ["edi.LiasseDestinataire.RetourLe"] = "le retour de CFE-Net et la suite donnee, dont l'ecran de RIG v2 n'est pas repris : historique",
        ["edi.LiasseDestinataire.RetourXmlLe"] = "le retour de CFE-Net et la suite donnee, dont l'ecran de RIG v2 n'est pas repris : historique",
        ["edi.LiasseDestinataire.RetourPdfLe"] = "le retour de CFE-Net et la suite donnee, dont l'ecran de RIG v2 n'est pas repris : historique",
        ["edi.LiasseDestinataire.RetourTraiteLe"] = "le retour de CFE-Net et la suite donnee, dont l'ecran de RIG v2 n'est pas repris : historique",
        ["edi.LiasseDestinataire.RetourEtat"] = "le retour de CFE-Net et la suite donnee, dont l'ecran de RIG v2 n'est pas repris : historique",
        ["edi.LiasseDestinataire.RetourDetail"] = "le retour de CFE-Net et la suite donnee, dont l'ecran de RIG v2 n'est pas repris : historique",
        ["edi.LiasseDestinataire.RetourIndice"] = "le retour de CFE-Net et la suite donnee, dont l'ecran de RIG v2 n'est pas repris : historique",
        ["edi.LiasseDestinataire.RetourCorrigeLe"] = "le retour de CFE-Net et la suite donnee, dont l'ecran de RIG v2 n'est pas repris : historique",
        ["edi.LiasseDestinataire.IdCompteCorrection"] = "le retour de CFE-Net et la suite donnee, dont l'ecran de RIG v2 n'est pas repris : historique",
        ["edi.LiasseDestinataire.RetourSuiviLe"] = "le retour de CFE-Net et la suite donnee, dont l'ecran de RIG v2 n'est pas repris : historique",
        ["edi.LiasseDestinataire.IdCompteSuivi"] = "le retour de CFE-Net et la suite donnee, dont l'ecran de RIG v2 n'est pas repris : historique",
        ["edi.LiasseDestinataire.RetourCommentaire"] = "le retour de CFE-Net et la suite donnee, dont l'ecran de RIG v2 n'est pas repris : historique",
        ["edi.Edition.ImpressionPrevueLe"] = "la date d'impression voulue dans RIG v2 (DEMANDE_EDITION_IMPRESSION_DIFFEREE, 4 lignes) : gardée avec l'édition ; aucun écran ne la montre",
        ["edi.EditionSuivi.SurvenuLe"] = "quand une édition a été validée ou réimprimée dans RIG v2 : historique gardé ; la V3 tient ses gestes dans soc.Journal",
        ["edi.EditionSuivi.ImprimeeLe"] = "quand une réimpression de RIG v2 est sortie : historique gardé ; la V3 tient ses gestes dans soc.Journal",
        ["edi.Annonce.DateLibre"] = "ce que l'annonce portait avant le XML ou hors de ses ecrans : historique de la formalite publiee",
        ["edi.Annonce.TexteLibre"] = "ce que l'annonce portait avant le XML ou hors de ses ecrans : historique de la formalite publiee",
        ["edi.Annonce.BlocElectronique"] = "ce que l'annonce portait avant le XML ou hors de ses ecrans : historique de la formalite publiee",
        ["edi.Annonce.BlocPapier"] = "ce que l'annonce portait avant le XML ou hors de ses ecrans : historique de la formalite publiee",
        ["edi.Annonce.DocumentEnvoi"] = "ce que l'annonce portait avant le XML ou hors de ses ecrans : historique de la formalite publiee",
        ["edi.Annonce.SecondType"] = "ce que l'annonce portait avant le XML ou hors de ses ecrans : historique de la formalite publiee",
        ["edi.AnnonceContenu.IdAdresseCedant"] = "ce que l'annonce portait avant le XML ou hors de ses ecrans : historique de la formalite publiee",
        ["edi.Bordereau.DonneesTexte"] = "le fichier d'avant le XML (bordereaux anciens) : historique de l'envoi",
        ["edi.RectificatifAnnonce.Id"] = "la zone corrigee par un rectificatif, que ni RIG v2 ni RIG v3 n'affichent : historique de l'annonce publiee",
        ["edi.RectificatifAnnonce.IdAnnonce"] = "la zone corrigee par un rectificatif, que ni RIG v2 ni RIG v3 n'affichent : historique de l'annonce publiee",
        ["edi.RectificatifAnnonce.Ordre"] = "la zone corrigee par un rectificatif, que ni RIG v2 ni RIG v3 n'affichent : historique de l'annonce publiee",
        ["edi.RectificatifAnnonce.ZoneRectifiee"] = "la zone corrigee par un rectificatif, que ni RIG v2 ni RIG v3 n'affichent : historique de l'annonce publiee",
        ["edi.RectificatifAnnonce.RattacheA"] = "la zone corrigee par un rectificatif, que ni RIG v2 ni RIG v3 n'affichent : historique de l'annonce publiee",
        ["edi.RectificatifAnnonce.ZonePubliee"] = "la zone corrigee par un rectificatif, que ni RIG v2 ni RIG v3 n'affichent : historique de l'annonce publiee",
        ["edi.RectificatifAnnonce.BlocElectronique"] = "la zone corrigee par un rectificatif, que ni RIG v2 ni RIG v3 n'affichent : historique de l'annonce publiee",
        ["edi.RectificatifAnnonce.BlocPapier"] = "la zone corrigee par un rectificatif, que ni RIG v2 ni RIG v3 n'affichent : historique de l'annonce publiee",
        ["edi.TypeAnnonce.TypeParution"] = "reglage du type d'annonce de RIG v2, repris pour l'ecran de parametrage (lot 8) : aucun calcul n'en depend",
        ["edi.TypeAnnonce.NumeroBodacc"] = "reglage du type d'annonce de RIG v2, repris pour l'ecran de parametrage (lot 8) : aucun calcul n'en depend",
        ["edi.TypeAnnonce.Rubrique"] = "reglage du type d'annonce de RIG v2, repris pour l'ecran de parametrage (lot 8) : aucun calcul n'en depend",
        ["edi.TypeAnnonce.EstPourPersonnePhysique"] = "reglage du type d'annonce de RIG v2, repris pour l'ecran de parametrage (lot 8) : aucun calcul n'en depend",
        ["edi.TypeAnnonce.EstPourPersonneMorale"] = "reglage du type d'annonce de RIG v2, repris pour l'ecran de parametrage (lot 8) : aucun calcul n'en depend",
    };

    private const string ParLaFiche = "lue et corrigée par la fiche « Informations du dossier », sous son nom de RIG v2 (LectureInformationsDossier et EcritureInformationsDossier passent par la carte)";

    private const string ParLObservatoire = "lue par l'observatoire statistique (ObservatoireActivite.cs) sous son nom de RIG v2 : les requêtes du greffe (edi.RequeteStatistique) la nomment, la carte l'y rend";

    /// <summary>R14, par table : les colonnes que rien ne nomme et la raison qu'elles partagent (lot 26 du plan-ed72ac5b, RCS-008 et RCS-009).</summary>
    private static readonly (string Table, string Raison, string Colonnes)[] Groupes =
    [
        // Lot 7 (FAC-006, FAC-007) : les factures, les encaissements et le Trésor. Pièces comptables : gardées entières, même sans écran.
        ("fac.PaiementEnLigne", "la réponse de la banque à un paiement par carte (TRANSACTION_BANQUE) : preuve du règlement, gardée avec lui ; aucun écran ne la montre encore",
            "PayeLe NumeroTransaction NumeroPiece EstEnvoyeParCourriel IdVentilation ReponseBanque"),
        ("fac.Lettrage", "le détail d'un rapprochement entre une facture et un paiement : pièce comptable reprise de LETTRAGE, dont la V3 ne lit encore que le client et l'affaire",
            "IdVentilation DateLettrage MontantFacture MontantEncaissement FactureHt FactureTva FactureBodacc FactureInpi FactureAutre RegleHt RegleTva RegleBodacc RegleInpi RegleAutre"),
        ("fac.FactureAvoir", "l'avoir qui annule tout ou partie d'une facture : lien comptable repris de FACTURE_AVOIR ; la V3 retrouve encore ses avoirs par le montant et la demande",
            "Id NumeroFacture NumeroAvoir MontantTtc CreeLe IdCompte"),
        ("fac.ReversementInpi", "un reversement reçu de l'INPI et ses totaux : pièce comptable reprise d'INPI_REVERSEMENTS ; la V3 n'en lit encore que l'encaissement et la demande",
            "IdentifiantPaiement DateDebut DateFin DateTransfert ProduitLe TraiteLe Fichier MontantTotal MontantValide MontantFrais MontantTvaFrais NombreReversements NombreVentilations"),
        ("fac.Encaissement", "le rang de la signature NF525 posée par RIG v2 : preuve de la chaîne d'origine (la V3 signe dans ses propres chaînes, SOC-012)", "RangSignatureV2"),
        ("fac.Facture", "le rang de la signature NF525 posée par RIG v2 : preuve de la chaîne d'origine (la V3 signe dans ses propres chaînes, SOC-012)", "RangSignatureV2"),
        ("fac.ProvisionReprise", "la date de la provision reprise d'un ancien logiciel ; l'écran lit encore rec.ProvisionReprise jusqu'au lot 10", "DateProvision"),
        ("fac.EncaissementRejete", "le courriel du client dont le paiement a été rejeté, gardé avec le rejet ; aucun écran ne le montre encore", "CourrielClient"),
        ("fac.EnteteFacture", "l'en-tête légal du greffe à partir d'une date : un duplicata d'avant la bascule doit le reprendre ; l'édition lit encore l'en-tête du jour",
            "Id DateDebut AdresseComplete AdresseTitre TypeComptabilite TvaIntracommunautaire Siren Siret"),
        ("fac.LigneFacture", "la part hors ressort et le caractère provisionnel d'une ligne, repris avec elle ; aucun écran ne les montre encore", "MontantHorsRessort EstProvisionnelle"),
        ("fac.DemandeTresor", "un mémoire d'injonction de payer ou une demande de procédure collective au Trésor (OTIJ_*, TPG_*) : gardé ; aucun écran ne le montre encore",
            "NumeroBordereau ModeSignature SigneeLe"),
        // Lot 27 (RCS-010) : ce que déclare un établissement, son activité, l'origine de son fonds.
        ("rcs.Activite", ParLaFiche, "PieceAttendue"),
        ("rcs.Etablissement", ParLaFiche, "TexteLibre NombreApprentis DateEmbauche PieceAttendue"),
        ("rcs.ImmatriculationExterieure", ParLaFiche, "SuiteTransfert NomRegistre LoiEtrangere"),
        ("rcs.PatrimoineAffecte", ParLaFiche, "TypeRenoncement DateSuppression ImpositionBenefices RegimeTva OptionTva AvecVersementLiberatoire AvecImpotSocietes AvecCreancesDettes"),
        ("rcs.PatrimoineAffecte", "l'héritier ou l'ayant droit d'un patrimoine affecté (EIRL), devenu une personne comme le veut le modèle cible (§ 4.2) ; aucun écran ne le montre encore", "IdIdentiteHeritier"),
        // Lot 27 (RCS-012) : les passages au centre de formalités, les notes, les saisines du juge, les registres scellés.
        ("rcs.SaisineJuge", "la décision du juge commis à la surveillance du registre (42 saisines dans RIG_DEV), gardée par le modèle cible (§ 4.3) : la V3 en lit l'existence, qui interdit de supprimer l'action ; aucun écran n'en montre encore le contenu",
            "Ordre DateJuge DateParquet DateDecision NumeroDecision TypeDecision SensDecision EstCompetenceCivile"),
        ("rcs.Note", "la note se montre-t-elle sur le premier extrait (29 729 oui dans RIG_DEV, à part de « diffusable ») : gardée avec elle ; aucun écran ne montre encore les notes d'une action", "EstDiffusablePremierExtrait"),
        ("rcs.BeneficiaireEffectifVersion", "un état passé de la déclaration d'un bénéficiaire (13 589 dans RIG_DEV), gardé par le modèle cible (§ 2.4) ; aucun écran ne montre encore l'historique",
            "IdDirigeant DateDepart ModifieLe PartCapital PartVotes CapitalDirectPlein CapitalDirectNu CapitalIndivision CapitalIndivisionPlein CapitalIndivisionNu CapitalSociete CapitalSocietePlein CapitalSocieteNu " +
            "VotesDirectPlein VotesDirectNu VotesDirectUsufruit VotesIndivision VotesIndivisionPlein VotesIndivisionNu VotesIndivisionUsufruit VotesSociete VotesSocietePlein VotesSocieteNu VotesSocieteUsufruit " +
            "EstTitulaire AVocation PeutNommer ParAutreMoyen EstRepresentantLegal DecideEnAssemblee CapitalDirect VotesDirect VotesIndirect PartPlacement PartPlacementDirecte PartPlacementIndirecte"),
        ("rcs.DeclarationRbe", "la réponse reçue du registre des bénéficiaires : RIG v2 en remplit les bénéficiaires à la reprise d'une société (ULT_RBEHISTO), la V3 les chargera de même (EcrivainReprisePm.cs la refuse en attendant)",
            "TypeDeclaration CodeRetour DateActe CodeFormeJuridique FormeJuridique AdresseSiege CodePostalSiege CommuneSiege PaysSiege CommuneInseeSiege NombreBeneficiaires Civilite Patronyme " +
            "NomUsage Prenoms PremierPrenom AutresPrenoms DateNaissance CommuneNaissance CommuneInseeNaissance DepartementNaissance PaysNaissance CodePaysNaissance Nationalite Adresse CodePostal Commune CommuneInsee Pays " +
            "DateEffet DetentionCapital PartCapital DetentionVotes PartVotes AutreMoyenControle EstRepresentantLegal"),
        // Lot 17 du plan-30d57fd7 (RCS-217) : ce que l'observatoire statistique compte.
        ("pcol.Instance", ParLObservatoire, "EstTimbreAideJuridictionnelle EstExonereeTimbre EstTimbreDematerialise DateSaisieAideJuridictionnelle"), ("pcol.TypeDecision", ParLObservatoire, "CodeIso"),
        ("pcol.MotifCloture", ParLObservatoire, "RubriqueCng"),
        // Lot 20 (PCOL-003) : les procédures collectives, leurs évènements et leurs codes.
        ("pcol.EffetEtat", "ce qu'un acte, une décision ou un évènement fait de l'état d'une PC (124 règles dans RIG_DEV) : réglage du greffe, dont la V3 refuse de retirer un état (TenueReferences.cs) ; aucun écran ne l'applique encore",
            "Id TypeActeProcedure TypeDecision TypeEvenement TypeEvenementNonInscrit TypeEvenementMorale TypeEvenementPhysique"),
        ("pcol.SuiteEtat", "les états qui peuvent suivre un état de PC (216 dans RIG_DEV) : réglage du greffe, dont la V3 refuse de retirer un état (TenueReferences.cs) ; aucun écran ne propose encore l'état suivant", "Id EstParDefaut"),
        ("pcol.TypeEvenement", "le délai de l'évènement attendu sur une PC (32 codes dans RIG_DEV), lu par DepotsPcV2.FuturLieAsync, qui compose le nom de la colonne (Procedures.ColonneV3)",
            "MoisDateFixeProcedure SemainesDateFixeProcedure JoursDateFixeProcedure MoisDateMaximaleProcedure SemainesDateMaximaleProcedure JoursDateMaximaleProcedure " +
            "MoisDateMinimaleProcedure SemainesDateMinimaleProcedure JoursDateMinimaleProcedure"),
        ("pcol.TypeEvenement", "lue par le dépôt judiciaire selon le type d'affaire (EcritureDepotsJud), qui compose le nom de la colonne (Procedures.ColonneV3)",
            "EstCompatibleInjonctionPayer EstCompatibleExpertise"),
        ("pcol.MotifCloture", "lue par la recherche des surveillances (RechercheSurveillancesV2), qui compose son nom de RIG v2 selon la surveillance", "EstSurveilleDissolution"),
        ("pcol.Solution", "lue par la recherche des surveillances (RechercheSurveillancesV2), qui compose son nom de RIG v2 selon la surveillance", "EstSurveilleeDissolution"),
        ("pcol.Evenement", "la voie de recours que l'évènement suit (1 601 dans RIG_DEV) : le lien sert à la reprise des voies de recours (lot 31)", "NumeroSourceRecours"),
        ("pcol.Evenement", "la personne qu'une sanction vise (938 évènements de RIG_DEV), gardée avec l'évènement ; aucun écran ne la montre encore", "CiviliteSanctionne NomSanctionne PrenomSanctionne"),
        // Lot 33 (EDI-060) : les dépôts dématérialisés.
        ("edi.DemandeRenvoi", "ce que l'avocat a demandé, tel que reçu : aucun écran ne le montre, la suite donnée est lue ; gardé avec le dépôt",
            "NatureRenvoi NomNaissance ReferenceSaisine NumeroAudienceInitiale HeureAudienceInitiale HeureConvocationInitiale ChambreInitiale NumeroAudienceDemandee HeureAudienceDemandee " +
            "HeureConvocationDemandee ChambreDemandee AutreMotif"),
        ("edi.DepotDemat", "l'audience qu'un retour d'audience reçu désigne : aucun écran ne la relit, gardée avec le dépôt", "IdAudience"),
        ("edi.EchangeDepot", "le journal des sûretés mobilières reçu du portail : l'évènement et son auteur, tels que reçus", "CodeEvenement AuteurEvenement"),
        ("edi.Emetteur", "ce que chaque émetteur envoie et reçoit : réglage de RIG v2, aucun calcul n'en dépend", "EstDemat EnvoieFormalites RecoitFormalites EnvoieComptes RecoitComptes EnvoieActes RecoitActes"),
        ("edi.MotifRenvoi", "la liste fermée des motifs de renvoi du portail : la demande de renvoi en garde le code", "Libelle EstDateObligatoire"),
        ("edi.PaiementDepot", "le paiement annoncé avec un dépôt : pièce comptable gardée, aucun écran ne la montre",
            "Id IdDepotDemat TypeClient CompteClient ModePaiement NomPayeur PrenomPayeur IdAdressePayeur CourrielPayeur Montant PayeLe Reference ReferenceVirement"),
        ("edi.TarifDepot", "les montants annoncés avec un dépôt : pièce comptable gardée, aucun écran ne les montre", "Id IdDepotDemat Nomenclature Rubrique MontantHt MontantTva MontantTtc"),
        ("edi.PieceDepot", "le nom du déposant tel que reçu avec la pièce : aucun écran ne le montre", "NomDeposant"),
        ("edi.StructureAvocat", "le cabinet de chaque avocat selon le CNB : aucun écran ne le lit, gardé comme l'annuaire reçu", "Id NumeroCnbf NumeroCnbfStructure Siren IdDepotDemat"),
        ("edi.TypeDepotMandataire", "lue et tenue par la fenêtre des références (ReferencesCommunes, TenueReferences), qui compose le nom de la table", "EstActif"),
        ("edi.TypePieceDepot", "réglage du type de pièce de RIG v2, repris pour l'écran de paramétrage : aucun calcul n'en dépend", "EstVisualisable TypeAcis LibelleInfogreffe"),
    ];

    static Refonte()
    {
        foreach (var (table, raison, colonnes) in Groupes)
            foreach (var c in colonnes.Split(' ')) ColonnesInscrites.Add($"{table}.{c}", raison);
    }

    /// <summary>Les colonnes de la reprise : l'import les écrit pour toute table, sous un nom que son moteur compose (regles.md § 8).</summary>
    private static readonly HashSet<string> Reprise = new(StringComparer.OrdinalIgnoreCase) { "IdV2", "TableV2" };

    /// <summary>
    /// LE CODE QUI PEUT NOMMER UNE COLONNE : chaque fichier de Serveur, Pont et Metier, commentaires retirés. Sauf Serveur/Recopie (retirée au lot 10),
    /// et les CARTES de l'import (IReglesImport, CarteTable) : elles nomment toute colonne qu'elles remplissent, ce n'est pas un usage.
    /// </summary>
    public static Dictionary<string, HashSet<string>> Code(string depot)
    {
        var mots = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var dossier in new[] { "Serveur", "Pont", "Metier" })
            foreach (var chemin in Directory.EnumerateFiles(Path.Combine(depot, dossier), "*.cs", SearchOption.AllDirectories))
            {
                var relatif = Path.GetRelativePath(depot, chemin).Replace('\\', '/');
                if (relatif.StartsWith("Serveur/Recopie/", StringComparison.Ordinal) || relatif.Split('/').Any(p => p is "bin" or "obj" || p.StartsWith("binverif", StringComparison.Ordinal))) continue;
                var code = CodeCSharp.SansCommentaires(File.ReadAllText(chemin));
                if (!EstCarte(code)) mots[relatif] = Mots(code);
            }
        return mots;
    }

    /// <summary>Un fichier qui déclare la carte d'un domaine : une classe IReglesImport, ou un enregistrement dérivé de CarteTable.</summary>
    public static bool EstCarte(string code) => Regex.IsMatch(code, @"\bclass\s+\w+[^{;]*:\s*[^{;]*\bIReglesImport\b|\brecord\s+\w+[^{;]*:\s*CarteTable\b");

    public static HashSet<string> Mots(string code) => Regex.Matches(code, @"\w+").Select(m => m.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Le corps des procédures, vues, fonctions et déclencheurs de la base (num.Attribuer lit num.Compteur) : du code aussi, commentaires retirés.</summary>
    public static async Task<Dictionary<string, HashSet<string>>> ModulesAsync(string connexion)
    {
        var mots = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT OBJECT_SCHEMA_NAME(object_id) + N'.' + OBJECT_NAME(object_id), definition FROM sys.sql_modules WHERE definition IS NOT NULL;", cn);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            mots["module " + r.GetString(0)] = Mots(Regex.Replace(r.GetString(1), @"/\*.*?\*/|--[^\n]*", " ", RegexOptions.Singleline));
        return mots;
    }

    /// <summary>Les colonnes (schema.Table.Colonne) des schémas contrôlés. commun en est absent : la base commune garde les tables et les noms de
    /// COMMUN_RIG jusqu'à la reprise de son domaine (regles.md § 6).</summary>
    public static async Task<List<string>> ColonnesAsync(string connexion)
    {
        var colonnes = new List<string>();
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        var exclus = string.Join(", ", RegleModele.SchemasExclus.Append("commun").Select(s => $"N'{s}'"));
        await using var cmd = new SqlCommand($"""
            SELECT s.name + N'.' + t.name + N'.' + c.name FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id JOIN sys.schemas s ON s.schema_id = t.schema_id
            WHERE t.is_ms_shipped = 0 AND s.name NOT IN ({exclus}) ORDER BY s.name, t.name, c.column_id;
            """, cn);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) colonnes.Add(r.GetString(0));
        return colonnes;
    }

    /// <summary>
    /// R14 : les colonnes qu'aucun fichier ne nomme AVEC leur table. Un nom vu seulement dans des fichiers qui ne parlent jamais de la table
    /// (« Libelle », « Ordre ») est celui d'une autre colonne.
    /// </summary>
    public static List<string> ColonnesMortes(IEnumerable<string> colonnes, IReadOnlyCollection<HashSet<string>> code)
        => [.. colonnes.Where(c =>
        {
            var p = c.Split('.');
            return !Reprise.Contains(p[2]) && !code.Any(mots => mots.Contains(p[2]) && mots.Contains(p[1]));
        })];

    /// <summary>Les colonnes de la forme unique (modele-cible.md § 2.3), dans l'ordre, et leur type ; Code a la longueur de la liste.</summary>
    private static readonly (string Nom, string Type)[] FormeUnique =
    [
        ("Code", "nvarchar"), ("Libelle", "nvarchar(200)"), ("LibelleAbrege", "nvarchar(50)"), ("LibelleEdition", "nvarchar(200)"),
        ("LibelleDeveloppe", "nvarchar(1000)"), ("Ordre", "int"), ("EstActif", "bit"),
    ];

    /// <summary>Les listes de codes des domaines : chaque table dont la cle primaire est la seule colonne Code, en texte, et ses colonnes « Nom type ».</summary>
    public static async Task<Dictionary<string, List<string>>> TypesDesListesAsync(string connexion)
    {
        var listes = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        await using var cn = new SqlConnection(connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("""
            SELECT s.name + N'.' + t.name, c.name + N' ' + ty.name + CASE WHEN ty.name = N'nvarchar' AND c.name <> N'Code' THEN CONCAT(N'(', IIF(c.max_length = -1, N'max', CAST(c.max_length / 2 AS nvarchar(10))), N')') ELSE N'' END
            FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id JOIN sys.columns c ON c.object_id = t.object_id JOIN sys.types ty ON ty.user_type_id = c.user_type_id
            WHERE s.name IN (N'ref', N'rcs', N'pcol', N'fac', N'doc')
              AND N'Code nvarchar' = (SELECT STRING_AGG(k.name + N' ' + kt.name, N',') FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                                      JOIN sys.columns k ON k.object_id = ic.object_id AND k.column_id = ic.column_id JOIN sys.types kt ON kt.user_type_id = k.user_type_id
                                      WHERE i.object_id = t.object_id AND i.is_primary_key = 1)
            ORDER BY 1, c.column_id;
            """, cn);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) (listes.TryGetValue(r.GetString(0), out var l) ? l : listes[r.GetString(0)] = []).Add(r.GetString(1));
        return listes;
    }

    /// <summary>R17 : les listes qui n'ont pas les colonnes de la forme unique, ou qui portent en plus un Id ou un IdV2 (le code EST l'identifiant).</summary>
    public static List<string> ListesDifformes(IReadOnlyDictionary<string, List<string>> listes)
        => [.. listes.SelectMany(l => FormeUnique.Where(f => !l.Value.Contains($"{f.Nom} {f.Type}")).Select(f => $"{l.Key} : {f.Nom} {f.Type} attendu")
                 .Concat(l.Value.Where(c => c.Split(' ')[0] is "Id" or "IdV2").Select(c => $"{l.Key} : {c} en trop")))];

    public const string EnTeteCible = "TableV2\tSort\tTablesV3\tLot\tMotif";

    /// <summary>modele-cible.tsv (lot 12) : table V2 -> ses tables neuves (vide : archive, elle n'est pas importée).</summary>
    public static Dictionary<string, HashSet<string>> LireCible(IEnumerable<string> lignes)
    {
        var cible = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in lignes.Skip(1).Where(l => l.Length > 0).Select(l => l.Split('\t')))
            cible[c[0]] = c.Length < 3 || c[2] == "-" ? [] : c[2].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return cible;
    }

    /// <summary>R15 : les tables importées ailleurs que là où le modèle cible les envoie : (table neuve, le motif).</summary>
    public static List<(string Cible, string Motif)> Detournees(IEnumerable<RegleImport> regles, IReadOnlyDictionary<string, HashSet<string>> cible)
    {
        var fautes = new List<(string, string)>();
        foreach (var r in regles)
        {
            var v2 = r.Table.Origine!.Table;
            if (!cible.TryGetValue(v2, out var tables)) fautes.Add((r.Table.Cible, $"{v2} -> {r.Table.Cible} : {v2} n'est pas dans modele-cible.tsv"));
            else if (!tables.Contains(r.Table.Cible))
                fautes.Add((r.Table.Cible, $"{v2} -> {r.Table.Cible} : modele-cible.tsv {(tables.Count == 0 ? "ne l'importe pas (archive)" : $"l'envoie dans {string.Join(", ", tables)}")}"));
        }
        return fautes;
    }
}
