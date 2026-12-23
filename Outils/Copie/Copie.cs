using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Base;

namespace RigV3.Outils.Copie;

/// <summary>Ce que demande l'exploitant (ligne de commande : Program.cs).</summary>
public sealed record OptionsCopie
{
    /// <summary>Chaine de la base V2 source (Database=… obligatoire). Lue en lecture seule.</summary>
    public required string Source { get; init; }
    /// <summary>Chaine de la base copie : serveur de CE poste seulement ; base absente (creee) ou vide.</summary>
    public required string Cible { get; init; }
    /// <summary>Hors de ce poste : le nom de la base source, donne comme accord pour CETTE base.</summary>
    public string? Accord { get; init; }
    /// <summary>Tables a copier (« CLIENT » ou « dbo.CLIENT ») ; vide = toutes.</summary>
    public IReadOnlyList<string>? Tables { get; init; }
    /// <summary>Copie reduite : au plus N lignes par table (les premieres dans l'ordre de la cle), puis les lignes parentes
    /// qu'elles visent (<see cref="FermerSurLesCles"/>).</summary>
    public long? MaxLignes { get; init; }
    /// <summary>Copie reduite : les tables copiees EN ENTIER malgre <see cref="MaxLignes"/> (« TABLE » ou « dbo.TABLE ») --
    /// celles dont un usage a besoin completes (les donnees de developpement : comptes, droits, reglages, compteurs). Leurs
    /// lignes parentes suivent par la fermeture, comme pour les autres. Une table absente de la source est ignoree.</summary>
    public IReadOnlyCollection<string>? TablesEntieres { get; init; }
    /// <summary>
    /// Copie reduite seulement : la fermer sur ses cles etrangeres (Fermeture.cs) -- aucune ligne n'y vise un parent absent,
    /// et ses cles sont posees AVEC verification. Faux : les N premieres lignes seules, cles posees sans verification
    /// (la reduction du lot 8, gardee pour la contre-epreuve du banc).
    /// </summary>
    public bool FermerSurLesCles { get; init; } = true;
    /// <summary>Copie reduite FERMEE seulement : ce qui l'elargit au-dela des N premieres lignes (<see cref="ElargissementCopie"/>).</summary>
    public ElargissementCopie? Elargir { get; init; }
    /// <summary>Fichier Markdown du rapport (aucune valeur des bases n'y est ecrite).</summary>
    public string? FichierRapport { get; init; }
    public int TailleLot { get; init; } = 5000;
    public TextWriter? Journal { get; init; }
}

/// <summary>Un lien entre deux tables de la source, par leurs colonnes : l'enfant (« PARTIE », [« PRT_ID_INSTN »]) vise le parent
/// (« INSTANCE », [« INSTN_ID_INSTN »]), colonne a colonne. Une table se nomme comme dans <see cref="OptionsCopie.Tables"/>.</summary>
public sealed record LienCopie(string Enfant, string[] ColonnesEnfant, string Parent, string[] ColonnesParent)
{
    public override string ToString() => $"{Enfant}.{string.Join('+', ColonnesEnfant)} -> {Parent}.{string.Join('+', ColonnesParent)}";
}

/// <summary>Un cas qu'un usage exige : au plus <paramref name="Lignes"/> lignes de <paramref name="Table"/> qui repondent a
/// <paramref name="Filtre"/> (une condition de la source, lue par un SELECT seul : ni « ; » ni WITH), dans l'ordre
/// <paramref name="Ordre"/> (par defaut la cle primaire decroissante : les plus recentes). Leurs parents et enfants suivent.</summary>
public sealed record CasCopie(string Nom, string Table, string Filtre, int Lignes, string? Ordre = null);

/// <summary>Des lignes choisies d'apres ce que la COPIE contient deja (les dossiers des demandes qui y attendent) : la source a des milliers de
/// lignes de meme etat, un filtre joue sur elle ne dirait pas lesquelles sont dans la copie. <paramref name="Racines"/> : un SELECT d'une
/// colonne, des cles de <paramref name="Table"/>, joue sur la copie une fois fermee ; seules celles dont la ligne est dans la copie comptent.
/// Chaque cas porte <see cref="Marque"/> dans son filtre, la ou ces cles se lisent (« X IN ({racines}) »). Rejoue tant que les lignes ajoutees
/// en revelent de nouvelles.</summary>
public sealed record GrappeCopie(string Nom, string Table, string Racines, IReadOnlyList<CasCopie> Cas)
{
    public const string Marque = "{racines}";
}

/// <summary>
/// L'ELARGISSEMENT D'UNE COPIE REDUITE (les donnees de developpement, Outils\Repetition\DonneesDev.cs) : les N premieres lignes de chaque
/// table et leurs parents ne portent pas les liens metier (une instance sans ses parties, une facture sans sa demande) ni les cas
/// qu'un geste exige (une procedure a examiner pour la cloture). Une copie reduite FERMEE s'elargit ainsi :
///  - <see cref="ReferencesEntieres"/> : les tables de reference (une colonne R_…, convention de RIG v2 : CODE_EVE_PRO, COMMUNE…) en
///    entier -- 242 tables, 55 576 lignes, 31 Mo dans RIG_DEV (29/11/2026), dont 23 tronquees a 200 lignes sans elle ;
///  - <see cref="LiensNonDeclares"/> : fermes vers le parent comme une cle etrangere, jamais poses en cle dans la copie ;
///  - <see cref="Enfants"/> : pour chaque ligne copiee du parent, ses lignes enfants de la source ;
///  - <see cref="Cas"/> : des lignes choisies par un filtre ;
///  - <see cref="Grappes"/> : des lignes choisies d'apres ce que la copie contient deja.
/// Cas, enfants et parents se repondent jusqu'a un tour sans ajout. Un lien ou un cas dont une table manque a la source est ignore
/// (au rapport) ; une colonne inconnue, ou une table sans cle primaire pour un cas ou un enfant, arrete la copie.
/// </summary>
public sealed record ElargissementCopie
{
    public bool ReferencesEntieres { get; init; }
    public IReadOnlyList<LienCopie> LiensNonDeclares { get; init; } = [];
    public IReadOnlyList<LienCopie> Enfants { get; init; } = [];
    public IReadOnlyList<CasCopie> Cas { get; init; } = [];
    public IReadOnlyList<GrappeCopie> Grappes { get; init; } = [];
}

/// <summary>
/// LA COPIE D'UNE BASE V2, TELLE QUELLE : valeurs et documents de la source recopies sans changement (aucune donnee n'est
/// remplacee depuis le 01/12/2026, decision de l'utilisateur : la copie d'une base de greffe porte les vrais noms).
///
///  1. Garde-fous AVANT toute connexion : copie sur ce poste seulement (BaseJetable.ExigerServeurLocal),
///     source hors poste seulement avec l'accord donne pour elle.
///  2. Schema lu dans la source (lecture seule), base copie creee au classement de la source.
///  3. Table par table : lecture en continu, ecriture par lots (SqlBulkCopy) ; identites reprises a la
///     derniere valeur de la source (les vrais compteurs). Copie reduite : puis la fermeture sur les cles
///     etrangeres (Fermeture.cs).
///  4. Index, cles etrangeres (verifiees sur les donnees copiees quand la source les verifie),
///     contraintes, vues, fonctions, procedures, declencheurs.
///  5. Rapport.
/// Une copie deja faite se complete sans etre refaite : Complement.cs.
/// </summary>
public static partial class CopieV2
{
    public static async Task<Rapport> CopierAsync(OptionsCopie o, CancellationToken ct = default)
    {
        // ---- 1. garde-fous, sans se connecter
        BaseJetable.ExigerServeurLocal(o.Cible);
        var cible = new SqlConnectionStringBuilder(o.Cible);
        if (string.IsNullOrWhiteSpace(cible.InitialCatalog))
            throw new RefusCopie("La chaine de la copie doit nommer sa base (Database=…).");
        var source = PorteSource.Verifier(o.Source, o.Accord);
        if (PorteSource.EstSurCePoste(o.Source) && MemeServeur(source.DataSource, cible.DataSource)
            && string.Equals(source.InitialCatalog, cible.InitialCatalog, StringComparison.OrdinalIgnoreCase))
            throw new RefusCopie("La copie et la source sont la meme base.");
        if (o.Elargir is not null && (o.MaxLignes is null || !o.FermerSurLesCles))
            throw new RefusCopie("L'elargissement ne vaut que pour une copie reduite fermee sur ses cles (--max-lignes, fermeture).");

        var rapport = new Rapport
        {
            Source = $"{source.DataSource} / {source.InitialCatalog}",
            Copie = $"{cible.DataSource} / {cible.InitialCatalog}",
            Debut = DateTime.Now,
            Accord = PorteSource.EstSurCePoste(o.Source) ? null : o.Accord,
            MaxLignes = o.MaxLignes,
        };
        var journal = o.Journal ?? TextWriter.Null;

        await using var src = await PorteSource.OuvrirAsync(o.Source, o.Accord, ct);
        rapport.EcrituresSourceAvant = await src.EcrituresServeurAsync(ct);
        var schema = await SchemaSource.LireAsync(src, ct);
        if (await DefinitionsCacheesAsync(src, ct) is { Count: > 0 } cachees)
            throw new InvalidOperationException(
                $"Definitions cachees par la source ({string.Join(", ", cachees)}) : le compte qui la lit n'a pas le droit VIEW DEFINITION sur cette base. " +
                "La copie n'aurait pas la forme de la source (valeurs par defaut, contraintes, index filtres, declencheurs et procedures perdus). " +
                "Il faut ce droit, en lecture seule, pour ce compte ; aucune base copie n'a ete creee.");
        var tables = Choisir(schema.Tables, o.Tables);
        journal.WriteLine($"Source {rapport.Source} : {schema.Tables.Count} tables, {tables.Count} a copier.");

        // ---- 2. la base copie
        await CreerBaseAsync(cible, schema.Collation, ct);
        await using var cn = new SqlConnection(cible.ConnectionString);
        await cn.OpenAsync(ct);
        foreach (var s in tables.Select(t => t.Schema).Concat(schema.Modules.Select(m => m.Schema)).Distinct(StringComparer.OrdinalIgnoreCase)
                     .Where(s => !s.Equals("dbo", StringComparison.OrdinalIgnoreCase)))
            await ExecuterAsync(cn, $"IF SCHEMA_ID(N'{s.Replace("'", "''")}') IS NULL EXEC(N'CREATE SCHEMA {Ddl.Q(s).Replace("'", "''")}');", ct);

        var copiees = tables.ToDictionary(t => t.Id);
        var enCopie = tables.ToDictionary(t => t.Id, t => TableEnCopie.Preparer(t, schema.Index.FirstOrDefault(i => i.Table == t.Id && i.Type == 1)));
        var fermeture = o.MaxLignes is not null && o.FermerSurLesCles
            ? new FermetureSurLesCles(schema, enCopie.ToDictionary(e => e.Key, e => e.Value.Colonnes),
                                      LiensNommes(schema, rapport, o.Elargir?.LiensNonDeclares, "non declare"),
                                      LiensNommes(schema, rapport, o.Elargir?.Enfants, "enfant"))
            : null;
        foreach (var t in tables)
        {
            ct.ThrowIfCancellationRequested();
            long lignes;
            try
            {
                await ExecuterAsync(cn, Ddl.CreerTable(t), ct);
                // Index groupe et cle primaire AVANT les donnees : la table se remplit dans son ordre.
                foreach (var i in schema.Index.Where(i => i.Table == t.Id && (i.Type == 1 || i.Primaire)))
                {
                    await ExecuterAsync(cn, Ddl.CreerIndex(t, i), ct);
                    rapport.IndexCrees.Add($"{t.Libelle}.{i.Nom}");
                }
                lignes = await CopierTableAsync(src, cn, enCopie[t.Id], schema, fermeture, o, rapport, ct);
            }
            catch (Exception e) when (e is SqlException or InvalidOperationException)
            {
                // Une copie incomplete n'est pas une copie : on s'arrete, en nommant la table.
                throw new InvalidOperationException($"Table {t.Libelle} : {e.Message}", e);
            }
            journal.WriteLine($"  {t.Libelle} : {lignes} lignes");
            if (t.DerniereIdentite is { } derniere)
                await ExecuterAsync(cn, $"DBCC CHECKIDENT ('{t.Complet.Replace("'", "''")}', RESEED, {derniere.ToString(CultureInfo.InvariantCulture)}) WITH NO_INFOMSGS;", ct);
        }

        // ---- 3 bis. copie reduite : la fermeture sur les cles etrangeres (les lignes ajoutees n'ont jamais une identite
        // au-dela de la derniere de la source : le compteur repris ci-dessus tient).
        // fix-ok: repetition du lot 8 sur RIG_DEV (repetition-20261121-105245.md) arretee sur FK_RoleFonction_Fonction : les 200
        // premieres lignes de HABILIT_ROLE_USER_PROCESSUS visent des fonctions hors des 200 premieres de PROCESSUS_ET_FONCTIONALITE
        // (cle FK_HABILIT_ROLE_USER_PROCESSUS_HRFON_CODE_PROC_... de RIG_DEV, lue le 2026-11-22 : 789 cles, toutes verifiees).
        if (fermeture is not null)
            await FermerAsync(src, cn, fermeture, enCopie, schema, o.Elargir, o.TailleLot, rapport, journal, ct,
                              (g, c) => RacinesAsync(cn, g, c), photo: _ => "");
        foreach (var t in tables) rapport.Volumes.Add((t.Libelle, enCopie[t.Id].Lignes));

        // ---- 4. la forme : index, cles, contraintes, modules
        foreach (var i in schema.Index.Where(i => copiees.ContainsKey(i.Table) && !(i.Type == 1 || i.Primaire)))
        {
            try
            {
                await ExecuterAsync(cn, Ddl.CreerIndex(copiees[i.Table], i), ct);
                rapport.IndexCrees.Add($"{copiees[i.Table].Libelle}.{i.Nom}");
            }
            catch (SqlException e)
            {
                // Un index que les donnees copiees ne tiennent pas (UNIQUE) : grave, au rapport.
                rapport.Anomalies.Add($"index {copiees[i.Table].Libelle}.{i.Nom} non refait : {e.Message}");
            }
        }
        rapport.Ignores.AddRange(schema.IndexIgnores.Where(i => tables.Any(t => i.StartsWith(t.Libelle + ".", StringComparison.Ordinal))));

        foreach (var k in schema.Cles)
        {
            if (!copiees.TryGetValue(k.Table, out var t)) continue;
            if (!copiees.TryGetValue(k.Reference, out var r))
            {
                rapport.Ignores.Add($"cle {t.Libelle}.{k.Nom} : la table referencee n'est pas copiee");
                continue;
            }
            // Copie reduite FERMEE : ses cles se verifient comme celles d'une copie complete -- c'est la preuve que la fermeture
            // est complete. Non fermee (contre-epreuve) ou cle hors fermeture : posee sans verification, et dit pourquoi.
            var horsFermeture = o.MaxLignes is not null && (fermeture is null || fermeture.HorsFermeture.Contains($"{t.Libelle}.{k.Nom}"));
            var verifier = !k.NonVerifiee && !k.Desactivee && !horsFermeture;
            try
            {
                await ExecuterAsync(cn, Ddl.CreerCle(t, r, k, verifier), ct);
                (verifier ? rapport.ClesVerifiees : rapport.ClesNonVerifiees).Add(
                    $"{t.Libelle}.{k.Nom}" + (verifier ? "" : k.NonVerifiee ? " (deja non verifiee dans la source)" : k.Desactivee ? " (desactivee dans la source)"
                                              : fermeture is null ? " (copie reduite non fermee)" : " (copie reduite : cle hors fermeture, colonne calculee)"));
            }
            catch (SqlException e) when (verifier)
            {
                rapport.Anomalies.Add($"cle {t.Libelle}.{k.Nom} : les donnees copiees ne la verifient pas ({e.Message}) ; posee sans verification");
                await ExecuterAsync(cn, Ddl.CreerCle(t, r, k, false), ct);
                rapport.ClesNonVerifiees.Add($"{t.Libelle}.{k.Nom} (ECHEC de la verification)");
            }
            if (k.Desactivee) await ExecuterAsync(cn, $"ALTER TABLE {t.Complet} NOCHECK CONSTRAINT {Ddl.Q(k.Nom)};", ct);
        }

        foreach (var c in schema.Contraintes)
        {
            if (!copiees.TryGetValue(c.Table, out var t)) continue;
            var verifier = !c.NonVerifiee && !c.Desactivee;
            try { await ExecuterAsync(cn, Ddl.CreerContrainte(t, c, verifier), ct); }
            catch (SqlException e) when (verifier)
            {
                // Une contrainte que les donnees copiees ne verifient pas : au rapport, posee sans verification.
                rapport.Anomalies.Add($"contrainte {t.Libelle}.{c.Nom} : les donnees copiees ne la verifient pas ({e.Message}) ; posee sans verification");
                await ExecuterAsync(cn, Ddl.CreerContrainte(t, c, false), ct);
            }
            if (c.Desactivee) await ExecuterAsync(cn, $"ALTER TABLE {t.Complet} NOCHECK CONSTRAINT {Ddl.Q(c.Nom)};", ct);
        }

        await CreerModulesAsync(cn, schema, copiees.Values.ToList(), rapport, ct);

        // ---- 5. le rapport
        rapport.EcrituresSourceApres = await src.EcrituresServeurAsync(ct);
        rapport.RequetesSource = src.Requetes;
        rapport.Fin = DateTime.Now;
        if (o.FichierRapport is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(o.FichierRapport))!);
            await File.WriteAllTextAsync(o.FichierRapport, rapport.EnMarkdown(), ct);
        }
        return rapport;
    }

    /// <summary>Les liens de l'elargissement, nommes par leurs colonnes, en cles ; un lien dont une table manque est ignore, au rapport.</summary>
    private static List<CleEtrangere> LiensNommes(SchemaSource schema, Rapport rapport, IReadOnlyList<LienCopie>? liens, string genre)
    {
        var cles = new List<CleEtrangere>();
        foreach (var l in liens ?? [])
        {
            var (enfant, parent) = (Trouver(schema.Tables, l.Enfant), Trouver(schema.Tables, l.Parent));
            if (enfant is null || parent is null || l.ColonnesEnfant.Length == 0 || l.ColonnesEnfant.Length != l.ColonnesParent.Length)
            {
                if (enfant is null || parent is null) rapport.Ignores.Add($"lien {genre} {l} : table absente de la source");
                else throw new RefusCopie($"Lien {genre} {l} : autant de colonnes de l'enfant que du parent, une au moins.");
                continue;
            }
            cles.Add(new CleEtrangere($"{genre} {l}", enfant.Id, parent.Id, false, false, 0, 0, [.. l.ColonnesEnfant.Zip(l.ColonnesParent)]));
        }
        return cles;
    }

    private static List<TableSql> Choisir(List<TableSql> toutes, IReadOnlyList<string>? demandees)
    {
        if (demandees is null || demandees.Count == 0) return toutes;
        var choisies = new List<TableSql>();
        foreach (var d in demandees)
        {
            var t = Trouver(toutes, d) ?? throw new RefusCopie($"Table « {d} » absente de la source.");
            if (!choisies.Contains(t)) choisies.Add(t);
        }
        return choisies;
    }

    /// <summary>La table nommee « TABLE » ou « dbo.TABLE » ; null si la source ne l'a pas.</summary>
    private static TableSql? Trouver(List<TableSql> toutes, string nom)
        => toutes.FirstOrDefault(t => string.Equals(t.Libelle, nom, StringComparison.OrdinalIgnoreCase))
           ?? toutes.FirstOrDefault(t => string.Equals(t.Nom, nom, StringComparison.OrdinalIgnoreCase));

    /// <summary>La table est-elle demandee en entier (meme lecture des noms que <see cref="Choisir"/>) ? Avec l'elargissement, une
    /// table de reference (<see cref="EstReference"/>) l'est aussi.</summary>
    internal static bool EstEntiere(TableSql t, IReadOnlyCollection<string>? entieres, ElargissementCopie? elargir = null)
        => (entieres is not null && entieres.Any(n => string.Equals(t.Libelle, n, StringComparison.OrdinalIgnoreCase)
                                                     || string.Equals(t.Nom, n, StringComparison.OrdinalIgnoreCase)))
           || (elargir?.ReferencesEntieres == true && EstReference(t));

    /// <summary>Une table de reference de RIG v2 : ses colonnes portent le prefixe R_ (R_CODEEVEPRO_VALEUR…).</summary>
    internal static bool EstReference(TableSql t) => t.Colonnes.Any(c => c.Nom.StartsWith("R_", StringComparison.OrdinalIgnoreCase));

    private static bool MemeServeur(string a, string b)
        => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Les definitions que la source CACHE au compte qui la lit : sans le droit VIEW DEFINITION, SQL Server rend NULL pour la
    /// definition d'une valeur par defaut, d'une contrainte, d'une colonne calculee, du filtre d'un index et d'un module (un
    /// module CHIFFRE est a part : illisible meme avec le droit). Le schema lu ne le dit pas : la copie perdait ces objets sans
    /// rien signaler, ou plantait apres la copie des donnees sur « CHECK ; ».
    /// fix-ok: RIG_LE_PUY (SQL-PROD\PROD), 2026-11-23 -- compte sans VIEW DEFINITION : 1 251 valeurs par defaut, 24 contraintes,
    /// 190 filtres d'index et 305 modules a NULL ; copie arretee apres 36 min sur « Incorrect syntax near ';' ». RIG_DEV : aucune.
    /// </summary>
    private static async Task<List<string>> DefinitionsCacheesAsync(PorteSource src, CancellationToken ct)
    {
        var l = (await src.LignesAsync(
            "SELECT (SELECT COUNT(*) FROM sys.default_constraints WHERE definition IS NULL), " +
            "(SELECT COUNT(*) FROM sys.check_constraints WHERE definition IS NULL), " +
            "(SELECT COUNT(*) FROM sys.computed_columns WHERE definition IS NULL), " +
            "(SELECT COUNT(*) FROM sys.indexes WHERE has_filter = 1 AND filter_definition IS NULL), " +
            "(SELECT COUNT(*) FROM sys.sql_modules m JOIN sys.objects o ON o.object_id = m.object_id " +
            " WHERE o.is_ms_shipped = 0 AND m.definition IS NULL AND ISNULL(OBJECTPROPERTY(o.object_id, 'IsEncrypted'), 0) = 0)", ct))[0];
        string[] genres = ["valeurs par defaut", "contraintes", "colonnes calculees", "filtres d'index", "modules"];
        return [.. genres.Select((g, i) => (Genre: g, N: Convert.ToInt32(l[i]))).Where(x => x.N > 0).Select(x => $"{x.N} {x.Genre}")];
    }

    /// <summary>Base absente : creee au classement de la source. Presente : doit etre VIDE (jamais ecrasee).</summary>
    private static async Task CreerBaseAsync(SqlConnectionStringBuilder cible, string collation, CancellationToken ct)
    {
        var master = new SqlConnectionStringBuilder(cible.ConnectionString) { InitialCatalog = "master" };
        await using var cn = new SqlConnection(master.ConnectionString);
        await cn.OpenAsync(ct);
        var nom = cible.InitialCatalog;
        await using (var existe = new SqlCommand("SELECT DB_ID(@n)", cn))
        {
            existe.Parameters.AddWithValue("@n", nom);
            if (await existe.ExecuteScalarAsync(ct) is DBNull or null)
            {
                var classement = collation.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') && collation.Length > 0 ? $" COLLATE {collation}" : "";
                await ExecuterAsync(cn, $"CREATE DATABASE {Ddl.Q(nom)}{classement};", ct);
                return;
            }
        }
        await using var tables = new SqlCommand($"SELECT COUNT(*) FROM {Ddl.Q(nom)}.sys.tables WHERE is_ms_shipped = 0", cn);
        if ((int)(await tables.ExecuteScalarAsync(ct))! > 0)
            throw new RefusCopie($"La base copie « {nom} » existe et n'est pas vide : l'outil n'ecrase jamais une base.");
    }

    /// <summary>
    /// Une table en cours de copie : ses colonnes copiees et son compte de lignes. Gardee jusqu'a la fin de la copie : les
    /// lignes que la fermeture ajoute passent par le meme compte.
    /// </summary>
    private sealed class TableEnCopie
    {
        public required TableSql Table { get; init; }
        public required List<ColonneSql> Colonnes { get; init; }
        /// <summary>Ce que le SELECT de la source lit : chaque colonne copiee (une colonne calculee se recalcule dans la copie).</summary>
        public required string[] Selection { get; init; }
        public long Lignes { get; set; }
        /// <summary>Cree la table juste avant sa premiere ligne (la base d'attente d'un complement) ; null : elle existe.</summary>
        public Func<Task>? Creer { get; set; }
        /// <summary>
        /// Les colonnes qui rangent la table (son index groupe) et leur sens, quand .NET les trie comme SQL Server : nombres et dates (un texte suit
        /// son classement, un identifiant unique son ordre propre). Vide : la table n'est pas rangee, ou un lot ne se trie pas ici.
        /// </summary>
        public IReadOnlyList<(string Colonne, bool Descendant)> Rangement { get; init; } = [];

        private static readonly HashSet<string> TriesPareil = new(StringComparer.OrdinalIgnoreCase)
            { "tinyint", "smallint", "int", "bigint", "decimal", "numeric", "money", "smallmoney", "date", "datetime", "datetime2", "smalldatetime" };

        public static TableEnCopie Preparer(TableSql t, IndexSql? groupe = null)
        {
            var colonnes = t.Colonnes.Where(c => !c.Calculee).ToList();
            var cles = groupe?.Colonnes.Where(c => !c.Inclus).Select(c => (c.Colonne, c.Descendant)).ToList() ?? [];
            return new TableEnCopie
            {
                Table = t, Colonnes = colonnes, Selection = [.. colonnes.Select(c => Ddl.Q(c.Nom))],
                Rangement = cles.All(k => colonnes.Any(c => c.Nom == k.Colonne && !c.AccepteNull && TriesPareil.Contains(c.Type))) ? cles : [],
            };
        }
    }

    private static async Task<long> CopierTableAsync(PorteSource src, SqlConnection cn, TableEnCopie e, SchemaSource schema,
        FermetureSurLesCles? fermeture, OptionsCopie o, Rapport rapport, CancellationToken ct)
    {
        var t = e.Table;
        if (e.Colonnes.Count == 0) return 0;
        // Une table sans cle primaire (104 dans RIG_DEV) : ses N premieres lignes dans l'ordre du serveur, comme au lot 8.
        var cle = schema.Index.FirstOrDefault(i => i.Table == t.Id && i.Primaire)?.Colonnes.Where(c => !c.Inclus).Select(c => Ddl.Q(c.Colonne)).ToList();
        var max = EstEntiere(t, o.TablesEntieres, o.Elargir) ? null : o.MaxLignes;
        if (o.MaxLignes is not null && max is null) rapport.TablesEntieres.Add(t.Libelle);
        var sql = $"SELECT {(max is { } m ? $"TOP ({m}) " : "")}{string.Join(", ", e.Selection)} " +
                  $"FROM {t.Complet} WITH (NOLOCK)" +
                  (max is not null && cle is { Count: > 0 } ? $" ORDER BY {string.Join(", ", cle)}" : "");
        await using (var lecteur = await src.LireAsync(sql, ct))
            await EcrireAsync(lecteur, cn, e, fermeture, sauterDejaCopiees: false, o.TailleLot, ct);
        if (e.Colonnes.Any(c => c.Type is "timestamp" or "rowversion"))
            rapport.Ignores.Add($"{t.Libelle} : colonne rowversion recopiee en binary(8) (une rowversion ne s'ecrit pas)");
        return e.Lignes;
    }

    /// <summary>
    /// Un lot ecrit des qu'il atteint ce volume, meme sous <see cref="OptionsCopie.TailleLot"/> lignes. Mesure du 2026-11-22
    /// (fermeture de RIG_DEV) : sans ce plafond, le processus de copie est monte a 4,3 Go sur les documents de GED_RIG ;
    /// avec lui (et la lecture synchrone), 255 a 640 Mo.
    /// </summary>
    private const long OctetsParLot = 64L * 1024 * 1024;

    /// <summary>
    /// Ecrit dans la copie les lignes d'un lecteur de la source, telles quelles, par lots (SqlBulkCopy). Fermeture : chaque
    /// ligne est notee par ses valeurs ; <paramref name="sauterDejaCopiees"/> (lignes parentes) : une ligne deja dans la copie
    /// n'est pas reecrite. Rend le nombre de lignes lues, et ecrites.
    /// </summary>
    private static async Task<(long Lues, long Ecrites)> EcrireAsync(SqlDataReader lecteur, SqlConnection cn, TableEnCopie e,
        FermetureSurLesCles? fermeture, bool sauterDejaCopiees, int tailleLot, CancellationToken ct)
    {
        using var lot = new DataTable();
        for (var i = 0; i < lecteur.FieldCount; i++)
            lot.Columns.Add(e.Colonnes[i].Nom, lecteur.GetFieldType(i));
        using var bulk = new SqlBulkCopy(cn, SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.KeepNulls | SqlBulkCopyOptions.TableLock, null)
        {
            DestinationTableName = e.Table.Complet,
            BulkCopyTimeout = 0,
            BatchSize = tailleLot,
        };
        foreach (var c in e.Colonnes) bulk.ColumnMappings.Add(c.Nom, c.Nom);
        // Le lot part trie, et le dit. fix-ok: cause mesuree le 23/12/2026 (conv-3072) : sans cet ordre, SQL Server trie lui-meme ce qui entre dans une table
        // rangee par sa cle, et reserve la memoire du tri pour des milliers de lignes de sa largeur : 325 Mo pour UNE ligne de DEMAT_LIASSE_CFE. Le SQL Server du
        // poste, a court de memoire, a tenu un complement 18 minutes en attente (RESOURCE_SEMAPHORE), et derriere son verrou celui d'une autre copie de travail.
        foreach (var (colonne, descendant) in e.Rangement)
            bulk.ColumnOrderHints.Add(colonne, descendant ? SortOrder.Descending : SortOrder.Ascending);
        var ordre = string.Join(", ", e.Rangement.Select(c => $"[{c.Colonne.Replace("]", "\\]")}] {(c.Descendant ? "DESC" : "ASC")}"));

        long lues = 0, ecrites = 0, octets = 0;
        async Task EcrireLotAsync()
        {
            if (e.Creer is { } creer) { e.Creer = null; await creer(); }
            if (ordre.Length == 0) await bulk.WriteToServerAsync(lot, ct);
            else await bulk.WriteToServerAsync(lot.Select("", ordre), ct);
            lot.Clear();
            octets = 0;
        }
        // Lecture SYNCHRONE des lignes : en asynchrone, SqlClient lit une grosse valeur en un temps quadratique
        // (dotnet/SqlClient#593, ouvert ; 20 Mo : 52 s). fix-ok: mesure du 2026-11-22 sur la fermeture de RIG_DEV : 4 lignes de
        // GED_RIG (GDRG_FICHIER, image) en 137 s, client a 100 % d'un coeur, serveur en ASYNC_NETWORK_IO.
        while (lecteur.Read())
        {
            ct.ThrowIfCancellationRequested();
            // Un tableau par ligne : la fermeture garde les valeurs qu'elle note.
            var valeurs = new object[e.Colonnes.Count];
            lecteur.GetValues(valeurs);
            lues++;
            if (sauterDejaCopiees && fermeture!.DejaCopiee(e.Table.Id, valeurs)) continue;
            fermeture?.Noter(e.Table.Id, valeurs);
            lot.Rows.Add(valeurs);
            ecrites++;
            octets += valeurs.Sum(v => v switch { byte[] b => b.Length, string s => 2L * s.Length, _ => 8L });
            if (lot.Rows.Count >= tailleLot || octets >= OctetsParLot) await EcrireLotAsync();
        }
        if (lot.Rows.Count > 0) await EcrireLotAsync();
        e.Lignes += ecrites;
        return (lues, ecrites);
    }

    /// <summary>
    /// LA FERMETURE (Fermeture.cs) : tour par tour, les lignes parentes que visent les lignes copiees et qui manquent,
    /// relues dans la source (SELECT seul) et copiees, jusqu'a un tour sans ajout. Au rapport : tours, duree,
    /// lignes ajoutees par table. Avec l'elargissement (<see cref="OptionsCopie.Elargir"/>) : les cas d'abord, puis a chaque tour les
    /// lignes enfants des liens enfants, en plus des parents ; puis les grappes, dont les racines se lisent une fois le reste ferme
    /// (<paramref name="racines"/>), et de nouveau la fermeture, jusqu'a ce qu'aucune racine nouvelle n'apparaisse ; au rapport, les lignes de
    /// chaque cas et de chaque lien enfant. <paramref name="photo"/> : ce qui s'ajoute au filtre des cas et des enfants d'une table (la
    /// borne d'une copie que l'on complete, Complement.cs) ; jamais a celui d'un parent, qu'une ligne copiee exige.
    /// fix-ok: cause mesuree le 29/11/2026 sur RIG_DEV (SQL-DEV\DEV, lecture seule) -- la copie de dev ne gardait que les 200 premieres
    /// lignes et leurs PARENTS : 0 des 200 factures copiees n'avait sa demande (FACTU_NUM_DEMANDE, lien sans cle dans RIG_DEV, alors que
    /// 200 sur 200 l'ont dans la source), 229 parties dans RIG_DEV pour les 200 instances copiees mais aucune copiee (PARTIE est l'ENFANT
    /// d'INSTANCE), 0 des 1 266 PC a examiner, 0 des 16 285 PDF archives dans les 200 premiers GED_RIG, CODE_EVE_PRO coupe a 200 de ses 645
    /// codes. Une copie complete (860 tables, 129,7 millions de lignes, 63 Go ; 26 000 lignes/s mesurees sur PARTIE + INSTANCE) depasse 1 h 30.
    /// </summary>
    private static async Task FermerAsync(PorteSource src, SqlConnection cn, FermetureSurLesCles fermeture, Dictionary<int, TableEnCopie> enCopie,
        SchemaSource schema, ElargissementCopie? elargir, int tailleLot, Rapport rapport, TextWriter journal, CancellationToken ct,
        Func<GrappeCopie, CancellationToken, Task<IReadOnlyCollection<object>>> racines, Func<TableSql, string> photo)
    {
        var chrono = System.Diagnostics.Stopwatch.StartNew();
        var ajouts = new Dictionary<int, long>();
        var enfants = fermeture.LiensEnfants.ToDictionary(l => l, _ => 0L);
        rapport.Fermee = true;

        // Lit dans la source les lignes de la table e qui repondent a sql, et ecrit celles qui manquent a la copie.
        async Task<(long Lues, long Ecrites)> AjouterAsync(TableEnCopie e, string sql, SqlParameter[] parametres)
        {
            var debut = chrono.Elapsed;
            await using var lecteur = await src.LireAsync(sql, ct, parametres);
            var lu = await EcrireAsync(lecteur, cn, e, fermeture, sauterDejaCopiees: true, tailleLot, ct);
            if (chrono.Elapsed - debut > TimeSpan.FromSeconds(5))
                journal.WriteLine($"    lecture lente : {e.Table.Libelle}, {parametres.Length} valeurs, {lu.Lues} lignes lues en {(chrono.Elapsed - debut).TotalSeconds:0} s");
            return lu;
        }

        async Task CasAsync(CasCopie cas, bool entier)
        {
            ct.ThrowIfCancellationRequested();
            if (Trouver(schema.Tables, cas.Table) is not { } t || !enCopie.TryGetValue(t.Id, out var e))
            {
                rapport.Ignores.Add($"cas « {cas.Nom} » : table {cas.Table} absente de la source ou non copiee");
                return;
            }
            if (!fermeture.Identifiee(t.Id))
                throw new RefusCopie($"Cas « {cas.Nom} » : {t.Libelle} n'a pas de cle primaire, une ligne y serait copiee deux fois.");
            var ordre = cas.Ordre ?? string.Join(", ", schema.Index.FirstOrDefault(i => i.Table == t.Id && i.Primaire)?.Colonnes.Where(c => !c.Inclus)
                                                                  .Select(c => $"{Ddl.Q(c.Colonne)} DESC") ?? []);
            if (ordre.Length == 0) throw new RefusCopie($"Cas « {cas.Nom} » : {t.Libelle} n'a pas de cle primaire, le cas doit donner son ordre.");
            long lues, n;
            var debut = chrono.Elapsed;
            try { (lues, n) = await AjouterAsync(e, $"SELECT TOP ({cas.Lignes}) {string.Join(", ", e.Selection)} FROM {t.Complet} WITH (NOLOCK) WHERE ({cas.Filtre}){photo(t)} ORDER BY {ordre}", []); }
            catch (Exception ex) when (ex is SqlException or InvalidOperationException)
            {
                throw new InvalidOperationException($"Cas « {cas.Nom} » ({t.Libelle}) : {ex.Message}", ex);
            }
            // Une grappe promet ses lignes EN ENTIER : un plafond atteint en a peut-etre laisse, il ne se tait pas.
            if (entier && lues == cas.Lignes)
            {
                rapport.Ignores.Add($"cas « {cas.Nom} » : plafond de {cas.Lignes} lignes atteint, des lignes de {t.Libelle} manquent peut-etre");
                journal.WriteLine($"  ATTENTION : {rapport.Ignores[^1]}");
            }
            rapport.Cas.Add((cas.Nom, t.Libelle, n));
            journal.WriteLine($"  cas « {cas.Nom} » : {n} lignes de {t.Libelle} ajoutees ({(chrono.Elapsed - debut).TotalSeconds:0.0} s)");
        }

        foreach (var cas in elargir?.Cas ?? []) await CasAsync(cas, entier: false);

        var faites = (elargir?.Grappes ?? []).ToDictionary(g => g, _ => new HashSet<object>());
        do await TournerAsync();
        while (await GrappesAsync());

        // Les grappes dont la copie fermee montre des racines nouvelles ; faux : plus aucune.
        async Task<bool> GrappesAsync()
        {
            var nouvelles = false;
            foreach (var (g, vues) in faites)
            {
                if (Trouver(schema.Tables, g.Table) is not { } t || !fermeture.Identifiee(t.Id))
                {
                    rapport.Ignores.Add($"grappe « {g.Nom} » : table {g.Table} absente de la source, ou sans cle primaire");
                    continue;
                }
                var cles = (await racines(g, ct)).Where(r => fermeture.Presente(t.Id, r) && vues.Add(r)).ToList();
                if (cles.Count == 0) continue;
                nouvelles = true;
                journal.WriteLine($"  grappe « {g.Nom} » : {cles.Count} ligne(s) de {t.Libelle} a completer");
                var liste = string.Join(", ", cles.Select(FermetureSurLesCles.Litteral));
                foreach (var cas in g.Cas) await CasAsync(cas with { Filtre = cas.Filtre.Replace(GrappeCopie.Marque, liste, StringComparison.Ordinal) }, entier: true);
            }
            return nouvelles;
        }

        // La fermeture : des tours jusqu'a un tour sans ajout.
        async Task TournerAsync()
        {
            while (true)
            {
                long ajouteesTour = 0;
                var debut = chrono.Elapsed;
                foreach (var l in fermeture.Liens)
                {
                    ct.ThrowIfCancellationRequested();
                    var manquantes = fermeture.AManquer(l);
                    if (manquantes.Count == 0) continue;
                    var e = enCopie[l.Parent.Id];
                    try
                    {
                        foreach (var (sql, parametres) in FermetureSurLesCles.Lectures(l.Parent, l.Visees, e.Selection, manquantes))
                        {
                            var (_, n) = await AjouterAsync(e, sql, parametres);
                            ajouteesTour += n;
                            ajouts[l.Parent.Id] = ajouts.GetValueOrDefault(l.Parent.Id) + n;
                        }
                    }
                    catch (Exception ex) when (ex is SqlException or InvalidOperationException)
                    {
                        throw new InvalidOperationException($"Fermeture, table {l.Parent.Libelle} (cle {l.Enfant.Libelle}.{l.Cle.Nom}) : {ex.Message}", ex);
                    }
                }
                foreach (var l in fermeture.LiensEnfants)
                {
                    ct.ThrowIfCancellationRequested();
                    var valeurs = fermeture.EnfantsAChercher(l);
                    if (valeurs.Count == 0) continue;
                    var e = enCopie[l.Enfant.Id];
                    try
                    {
                        foreach (var (sql, parametres) in FermetureSurLesCles.Lectures(l.Enfant, l.ColonnesEnfantSql, e.Selection, valeurs, photo(l.Enfant)))
                        {
                            var (_, n) = await AjouterAsync(e, sql, parametres);
                            ajouteesTour += n;
                            enfants[l] += n;
                        }
                    }
                    catch (Exception ex) when (ex is SqlException or InvalidOperationException)
                    {
                        throw new InvalidOperationException($"Lignes enfants {l.Libelle} : {ex.Message}", ex);
                    }
                }
                rapport.ToursFermeture++;
                journal.WriteLine($"  fermeture sur les cles, tour {rapport.ToursFermeture} : {ajouteesTour} lignes {(enfants.Count == 0 ? "parentes" : "parentes et enfants")} ajoutees ({(chrono.Elapsed - debut).TotalSeconds:0.0} s)");
                if (ajouteesTour == 0) return;
            }
        }
        rapport.DureeFermetureMs = chrono.ElapsedMilliseconds;
        rapport.LiensFermes = fermeture.Liens.Count;
        foreach (var (table, n) in ajouts.Where(a => a.Value > 0).OrderBy(a => enCopie[a.Key].Table.Libelle, StringComparer.Ordinal))
            rapport.AjoutsFermeture.Add((enCopie[table].Table.Libelle, n));
        foreach (var (l, n) in enfants) rapport.Enfants.Add((l.Libelle, l.Enfant.Libelle, n));
        foreach (var h in fermeture.HorsFermeture) rapport.Ignores.Add($"cle {h} : hors fermeture (colonne calculee), posee sans verification");
    }

    /// <summary>
    /// Vues, fonctions, procedures, declencheurs : rejoues avec leurs reglages de creation, en plusieurs
    /// passes (une vue peut dependre d'une autre). Ce qui depend d'une autre base (COMMUN_RIG) ou d'une
    /// table non copiee echoue : liste au rapport, sans arreter la copie.
    /// </summary>
    private static async Task CreerModulesAsync(SqlConnection cn, SchemaSource schema, List<TableSql> copiees, Rapport rapport, CancellationToken ct)
    {
        var ordre = new[] { "FN", "IF", "TF", "V", "P", "TR" };
        var restants = schema.Modules.OrderBy(m => Array.IndexOf(ordre, m.Type)).ToList();
        var erreurs = new Dictionary<string, string>();
        for (var passe = 0; passe < 5 && restants.Count > 0; passe++)
        {
            var encore = new List<ModuleSql>();
            foreach (var m in restants)
            {
                try
                {
                    await ExecuterAsync(cn, $"SET QUOTED_IDENTIFIER {(m.GuillemetsIdentifiants ? "ON" : "OFF")}; SET ANSI_NULLS {(m.AnsiNulls ? "ON" : "OFF")};", ct);
                    await ExecuterAsync(cn, m.Definition, ct);
                    rapport.ModulesCrees.Add(m.Libelle);
                }
                catch (SqlException e)
                {
                    erreurs[m.Libelle] = e.Message;
                    encore.Add(m);
                }
            }
            if (encore.Count == restants.Count) break;
            restants = encore;
        }
        await ExecuterAsync(cn, "SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON;", ct);
        foreach (var m in restants) rapport.Ignores.Add($"{m.Libelle} ({m.Type}) : {erreurs[m.Libelle]}");
    }

    private static async Task ExecuterAsync(SqlConnection cn, string sql, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(sql, cn) { CommandTimeout = 0 };
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
