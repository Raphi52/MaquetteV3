using Microsoft.SqlServer.TransactSql.ScriptDom;
using RigV3.Serveur.Import;

namespace RigV3.Reecriture;

/// <summary>Ce qu'une migration dit d'une colonne neuve : son type, et si une ligne neuve doit la donner.</summary>
/// <param name="Visee">La colonne que sa clé étrangère vise (« ref.GreffierAssermente », « Id ») ; null si elle n'en a pas.</param>
public sealed record ColonneNeuve(string Nom, string Type, bool Obligatoire, bool Identite, (string Table, string Colonne)? Visee = null);

/// <summary>Une table V2 du périmètre et la table V3 qui la remplace.</summary>
/// <param name="V2">DILIGENCE_RCS</param>
/// <param name="Schema">rcs</param>
/// <param name="V3">Diligence</param>
/// <param name="CleV2">La colonne V2 de la clé.</param>
/// <param name="Colonnes">Colonne V2 -> colonne V3.</param>
/// <param name="Converties">Les colonnes V2 dont l'import change le type (float -> decimal) ; un code vide devenu NULL ou un jour sans son heure se lisent comme avant.</param>
/// <param name="Neuves">Les colonnes de la table V3 d'après Base/migrations ; vide si aucune migration ne la crée.</param>
/// <param name="LiensChanges">Les colonnes V2 dont la valeur n'est plus la même en V3, avec la raison (<see cref="Correspondance.LienChange"/>).</param>
public sealed record TableVisee(string V2, string Schema, string V3, string CleV2, IReadOnlyDictionary<string, string> Colonnes,
                                IReadOnlySet<string> Converties, IReadOnlyDictionary<string, ColonneNeuve> Neuves, IReadOnlyDictionary<string, string> LiensChanges)
{
    public string Cible => $"{Schema}.{V3}";

    /// <summary>La carte lit une VUE (rcs.DemandeLiee : la demande et ce qu'elle concerne) : la table neuve qui en porte les lignes (rcs.Demande). Une requête qui ne lit que des colonnes de
    /// cette table la vise directement, comme toute écriture ; une écriture d'une autre colonne de la vue se refait à la main. Null : la carte vise une table.</summary>
    public TableVisee? Base { get; init; }

    /// <summary>La colonne V3 d'une colonne V2 ; null si la carte ne la reprend pas.</summary>
    public string? ColonneV3(string v2) => Colonnes.GetValueOrDefault(v2);

    /// <summary>
    /// Pourquoi cette colonne V2 n'a pas de nom V3. La clé que la carte ne reprend pas n'a qu'un reste, IdV2, vide pour une ligne créée après
    /// l'import : lire ou viser par lui perdrait ces lignes sans erreur (ref.ParametreUtilisateur au lot 4). Id ou IdV2, c'est un choix.
    /// </summary>
    public string SansNom(string v2)
        => LiensChanges.TryGetValue(v2, out var change) ? change
            : string.Equals(v2, CleV2, StringComparison.OrdinalIgnoreCase) ? $"clé V2 non reprise par la carte : v2.{V2}.{v2} (Id, ou IdV2 qui est vide pour une ligne créée après l'import : à choisir)"
            : $"colonne sans correspondance : v2.{V2}.{v2}";

    /// <summary>Tous les noms de colonne que la table V3 porte (la carte, IdV2, et ce que la migration ajoute).</summary>
    public IReadOnlySet<string> NomsV3 { get; } =
        new HashSet<string>(Colonnes.Values.Append("IdV2").Append("Id").Concat(Neuves.Keys), StringComparer.OrdinalIgnoreCase);

    public ColonneNeuve? Neuve(string colonneV2) => ColonneV3(colonneV2) is { } v3 && Neuves.TryGetValue(v3, out var c) ? c : null;

    public bool EstDate(string colonneV2) => Neuve(colonneV2)?.Type is { } t && (t.StartsWith("datetime2", StringComparison.Ordinal) || t == "date");

    public bool EstTexte(string colonneV2) => Neuve(colonneV2)?.Type.StartsWith("nvarchar", StringComparison.Ordinal) == true;
}

/// <summary>Une vue des migrations : la table de ses lignes (la première de son FROM), et ses colonnes ; <see cref="DeLaBase"/> : celles que cette table porte sous le même nom.</summary>
public sealed record VueNeuve(string Base, IReadOnlyDictionary<string, ColonneNeuve> Colonnes, IReadOnlySet<string> DeLaBase)
{
    /// <summary>La vue ne rend qu'une part des lignes de sa table (son WHERE : pcol.Juge, les magistrats qui ne sont pas du parquet) : la requete garde la vue, sa table en rendrait d'autres.</summary>
    public bool EstFiltree { get; init; }
}

/// <summary>Ce que le modèle cible (docs/reconstruction/modele-v3/modele-cible.tsv) dit d'une table V2 : son sort (reprise, codes, découpage, fusion,
/// archive) et ses tables V3.</summary>
public sealed record SortCible(string Sort, IReadOnlyList<string> Tables);

/// <summary>
/// CE QUE L'OUTIL SAIT DU PASSAGE V2 -> V3 : la carte de l'import (<see cref="ModeleNeuf"/>), réduite aux tables demandées, les colonnes que
/// Base/migrations déclare, et le sort que le modèle cible donne à chaque table. Une table V2 qui se découpe ou qui fusionne (dans la carte
/// ou dans le modèle cible) n'est pas réécrite : elle est dans <see cref="ALaMain"/> avec sa raison, et ses lectures sont listées.
/// </summary>
public sealed class Correspondance
{
    /// <summary>Les tables réécrites, par nom V2.</summary>
    public IReadOnlyDictionary<string, TableVisee> Tables { get; }

    /// <summary>Les tables demandées qui se refont à la main : nom V2 -> raison.</summary>
    public IReadOnlyDictionary<string, string> ALaMain { get; }

    /// <summary>Les colonnes V2 de ces tables : nom -> table (la première, si deux la portent).</summary>
    public IReadOnlyDictionary<string, string> TableDeColonne { get; }

    /// <summary>Les colonnes sans le préfixe de leur table (« SIREN », « VILLE » d'INFO_GREFFE) : leur nom seul ne dit pas qu'il s'agit d'elles.</summary>
    private readonly HashSet<string> _banales = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Ce mot, hors de tout SQL, désigne-t-il une colonne du périmètre ? « DLGRC_ETAT_RELANCE » oui. « Siren » non ; « ADRESSE_MAIL_RCS » oui,
    /// écrit exactement ainsi : sans préfixe, il faut au moins la forme d'un nom de RIG v2.
    /// </summary>
    public bool Designe(string mot)
        => _noms.TryGetValue(mot, out var exact) && (!_banales.Contains(mot) || mot.Contains('_') && string.Equals(mot, exact, StringComparison.Ordinal));

    private readonly HashSet<string> _noms;

    /// <summary>Les tables et colonnes de la carte que les migrations contredisent (table ou colonne V3 absente de la migration qui la crée).</summary>
    public IReadOnlyList<string> Fautes { get; }

    private Correspondance(Dictionary<string, TableVisee> tables, Dictionary<string, string> aLaMain, IEnumerable<(string Table, string Colonne)> colonnes, List<string> fautes)
    {
        Tables = tables;
        ALaMain = aLaMain;
        Fautes = fautes;
        var de = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in colonnes.GroupBy(c => c.Table))
        {
            var prefixe = NomsV2.Prefixe(g.Select(c => c.Colonne));
            foreach (var (_, colonne) in g)
            {
                de.TryAdd(colonne, g.Key);
                if (prefixe.Length == 0) _banales.Add(colonne);
            }
        }
        TableDeColonne = de;
        _noms = new HashSet<string>(de.Keys, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Vrai si ce nom est celui d'une table demandée, réécrite ou à la main.</summary>
    public bool Concerne(string tableV2) => Tables.ContainsKey(tableV2) || ALaMain.ContainsKey(tableV2);

    /// <param name="cartes">Les cartes de l'import (<see cref="ModeleNeuf.Tables"/>).</param>
    /// <param name="demandees">Les tables V2 à passer (noms V2).</param>
    /// <param name="neuves">Les tables V3 des migrations, « rcs.Diligence » -> ses colonnes (<see cref="LireMigrations"/>).</param>
    /// <param name="cible">Le sort de chaque table V2 au modèle cible (<see cref="LireModeleCible"/>) ; null : la carte seule fait foi.</param>
    /// <param name="vues">Les vues des migrations (<see cref="LireVues"/>) : une carte qui en vise une se réécrit, même si sa table se découpe.</param>
    public static Correspondance De(IReadOnlyList<CarteTable> cartes, IReadOnlyCollection<string> demandees,
                                    IReadOnlyDictionary<string, IReadOnlyDictionary<string, ColonneNeuve>> neuves, IReadOnlyDictionary<string, SortCible>? cible = null,
                                    IReadOnlyDictionary<string, VueNeuve>? vues = null, bool fusions = false)
    {
        var tables = new Dictionary<string, TableVisee>(StringComparer.OrdinalIgnoreCase);
        var aLaMain = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var fautes = new List<string>();
        var colonnes = new List<(string, string)>();
        foreach (var nom in demandees.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var siennes = cartes.Where(c => string.Equals(c.V2, nom, StringComparison.OrdinalIgnoreCase)).ToList();
            if (siennes.Count == 0)
                throw new ArgumentException($"{nom} n'est pas dans la correspondance de l'import (Serveur/Import, ModeleNeuf.Tables) : l'écrire d'abord.");
            colonnes.AddRange(siennes.SelectMany(c => c.Colonnes.Select(x => x.V2).Append(c.CleV2)).Select(c => (siennes[0].V2, c)));
            var carte = siennes[0];
            var cibles = siennes.Select(c => c.Cible).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (cibles.Count > 1)
            {
                aLaMain[carte.V2] = $"la table se découpe en plusieurs tables V3 ({string.Join(", ", cibles)}) : à refaire à la main";
                continue;
            }
            var avecElle = cartes.Where(c => string.Equals(c.Cible, carte.Cible, StringComparison.OrdinalIgnoreCase)).Select(c => c.V2)
                                 .Where(v => !string.Equals(v, carte.V2, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (avecElle.Count > 0 && fusions)
                fautes.Add($"{carte.V2} : réunie à {string.Join(", ", avecElle)} dans {carte.Cible} ; ses lectures veulent ce filtre, à ajouter à la main : {carte.Filtre ?? "(aucun écrit dans la carte)"}");
            else if (avecElle.Count > 0)
            {
                aLaMain[carte.V2] = $"la table fusionne avec {string.Join(", ", avecElle)} dans {carte.Cible} : à refaire à la main";
                continue;
            }
            if (vues?.GetValueOrDefault(carte.Cible) is { } vue && neuves.ContainsKey(vue.Base))
            {
                foreach (var c in carte.Colonnes.Where(c => !vue.Colonnes.ContainsKey(c.V3))) fautes.Add($"{carte.Cible}.{c.V3} ({c.V2}) : la carte la nomme, la vue ne la rend pas");
                // Une colonne que la carte rend par une expression (l'agent, « autre ») a changé de valeur : à la main.
                Dictionary<string, string> Noms(Func<string, bool> garder) => carte.Colonnes.Where(c => !carte.Rendues.ContainsKey(c.V2) && garder(c.V3)).ToDictionary(c => c.V2, c => c.V3, StringComparer.OrdinalIgnoreCase);
                var rendues = carte.Rendues.Keys.ToDictionary(c => c, c => $"valeur changée : v2.{carte.V2}.{c} se lit maintenant par « {carte.Rendues[c]} »", StringComparer.OrdinalIgnoreCase);
                colonnes.AddRange(carte.Rendues.Keys.Select(c => (carte.V2, c)));
                var (schema, table) = (vue.Base.Split('.')[0], vue.Base.Split('.')[1]);
                tables[carte.V2] = new TableVisee(carte.V2, carte.Schema, carte.V3, carte.CleV2, Noms(vue.Colonnes.ContainsKey), TypesChanges(carte),
                                                  vue.Colonnes.ToDictionary(c => c.Key, c => c.Value with { Obligatoire = false }, StringComparer.OrdinalIgnoreCase), rendues)
                {
                    Base = vue.EstFiltree ? null : new TableVisee(carte.V2, schema, table, carte.CleV2, Noms(vue.DeLaBase.Contains), TypesChanges(carte), neuves[vue.Base], rendues),
                };
                continue;
            }
            if (cible?.GetValueOrDefault(carte.V2) is { } sort && !(fusions && sort.Sort == "fusion" && sort.Tables.Contains(carte.Cible, StringComparer.OrdinalIgnoreCase)) && ARefondre(sort, carte.Cible) is { } refonte)
            {
                aLaMain[carte.V2] = refonte;
                continue;
            }
            var siennesNeuves = neuves.GetValueOrDefault(carte.Cible) ?? new Dictionary<string, ColonneNeuve>();
            if (siennesNeuves.Count == 0) fautes.Add($"{carte.Cible} : aucune migration ne crée cette table, les types de ses colonnes ne sont pas contrôlés");
            else
                foreach (var c in carte.Colonnes.Where(c => !siennesNeuves.ContainsKey(c.V3)))
                    fautes.Add($"{carte.Cible}.{c.V3} ({c.V2}) : la carte la nomme, aucune migration ne la crée");
            var changes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (v2, v3) in carte.Colonnes)
                if (siennesNeuves.GetValueOrDefault(v3)?.Visee is { } visee)
                {
                    var visees = cartes.Where(c => string.Equals(c.Cible, visee.Table, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (visees.Count == 0) fautes.Add($"{carte.Cible}.{v3} vise {visee.Table}.{visee.Colonne}, qu'aucune carte ne reprend : l'outil y suppose la même valeur qu'en V2, à vérifier");
                    else if (LienChange(visees, visee.Colonne) is { } cle) changes[v2] = $"lien dont la valeur change : v2.{carte.V2}.{v2} porte {cle}, {carte.Cible}.{v3} porte {visee.Table}.{visee.Colonne} (la clé V2 y est IdV2)";
                }
            // Une colonne de la carte que la migration ne crée pas n'est pas réécrite : la requête tomberait en erreur.
            tables[carte.V2] = new TableVisee(carte.V2, carte.Schema, carte.V3, carte.CleV2,
                carte.Colonnes.Where(c => (siennesNeuves.Count == 0 || siennesNeuves.ContainsKey(c.V3)) && !changes.ContainsKey(c.V2))
                              .GroupBy(c => c.V2, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1)
                              .ToDictionary(g => g.Key, g => g.First().V3, StringComparer.OrdinalIgnoreCase),
                TypesChanges(carte), siennesNeuves, changes);
        }
        return new Correspondance(tables, aLaMain, colonnes, fautes);
    }

    /// <summary>
    /// Une colonne de lien garde sa valeur si la colonne visée est la clé V2 de la table visée, reprise telle quelle (GRASS_ID_GRASS -> Id, un
    /// code -> Code). Sinon l'import a traduit la valeur (v2.AUDIENCE_CABINET.AUDNC_ID_GRASS = 12 est devenu l'Id 3 de ref.GreffierAssermente) :
    /// le même nom de colonne rendu au C# porterait un autre numéro, sans erreur. Rend la clé V2 perdue ; null si la valeur est la même.
    /// </summary>
    private static string? LienChange(List<CarteTable> visees, string colonne)
        => visees is [var seule] && seule.Colonnes.Any(c => string.Equals(c.V2, seule.CleV2, StringComparison.OrdinalIgnoreCase) && string.Equals(c.V3, colonne, StringComparison.OrdinalIgnoreCase))
            ? null : string.Join(" ou ", visees.Select(v => v.CleV2).Distinct());

    private static HashSet<string> TypesChanges(CarteTable carte)
        => carte.Conversions.Where(c => c.Value != Conversion.VideEnNull && c.Value != Conversion.JourSeul).Select(c => c.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Pourquoi le modèle cible demande de refaire cette table à la main ; null si elle passe telle quelle à la table V3 de la carte.</summary>
    private static string? ARefondre(SortCible sort, string cible) => sort switch
    {
        { Sort: "découpage" } => $"la table se découpe en plusieurs tables V3 ({string.Join(", ", sort.Tables)}) : à refaire à la main",
        { Sort: "fusion" } => $"la table fusionne avec d'autres dans {string.Join(", ", sort.Tables)} : à refaire à la main",
        { Sort: "archive" } => "la table reste en archive, la V3 ne la lit plus : retirer ses lectures",
        _ when sort.Tables.Count > 0 && !sort.Tables.Contains(cible, StringComparer.OrdinalIgnoreCase)
            => $"la carte la reprend en {cible}, le modèle cible dans {string.Join(", ", sort.Tables)} ({sort.Sort}) : à refaire à la main",
        _ => null,
    };

    /// <summary>Le modèle cible : une ligne par table V2, colonnes TableV2, Sort, TablesV3 (séparées par « ; », « - » si aucune) ; null s'il n'existe pas.</summary>
    public static IReadOnlyDictionary<string, SortCible>? LireModeleCible(string fichier)
    {
        if (!File.Exists(fichier)) return null;
        var lignes = File.ReadAllLines(fichier).Where(l => l.Length > 0).Select(l => l.Split('\t')).ToList();
        var (table, sort, tables) = (Array.IndexOf(lignes[0], "TableV2"), Array.IndexOf(lignes[0], "Sort"), Array.IndexOf(lignes[0], "TablesV3"));
        if (table < 0 || sort < 0 || tables < 0) throw new ArgumentException($"{fichier} : colonnes TableV2, Sort et TablesV3 attendues.");
        return lignes.Skip(1).ToDictionary(l => l[table], l => new SortCible(l[sort], [.. l[tables].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(t => t != "-")]),
                                           StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Les tables que les fichiers SQL de <paramref name="dossier"/> créent, avec leurs colonnes (CREATE TABLE, puis ALTER TABLE ADD, ALTER
    /// COLUMN et DROP COLUMN, dans l'ordre des noms de fichier). Lu par ScriptDom ; un fichier que l'analyseur refuse arrête l'outil.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, ColonneNeuve>> LireMigrations(string dossier)
    {
        var tables = new Dictionary<string, Dictionary<string, ColonneNeuve>>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(dossier))
            foreach (var fichier in Directory.EnumerateFiles(dossier, "*.sql").Order(StringComparer.Ordinal))
            {
                using var lu = new StreamReader(fichier);
                var arbre = Sql.Analyseur().Parse(lu, out var erreurs);
                if (erreurs.Count > 0) throw new InvalidDataException($"{fichier}({erreurs[0].Line}) : {erreurs[0].Message}");
                arbre.Accept(new LecteurTables(tables));
            }
        return tables.ToDictionary(t => t.Key, t => (IReadOnlyDictionary<string, ColonneNeuve>)t.Value, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Les vues que les fichiers SQL de <paramref name="dossier"/> créent, « rcs.DemandeLiee » -> sa table et ses colonnes ; le type de chacune est celui de la colonne qu'elle rend.</summary>
    public static IReadOnlyDictionary<string, VueNeuve> LireVues(string dossier, IReadOnlyDictionary<string, IReadOnlyDictionary<string, ColonneNeuve>> tables)
    {
        var lecteur = new LecteurVues(tables);
        foreach (var fichier in Directory.Exists(dossier) ? Directory.GetFiles(dossier, "*.sql").Order(StringComparer.Ordinal) : Enumerable.Empty<string>())
        {
            using var lu = new StreamReader(fichier);
            Sql.Analyseur().Parse(lu, out _).Accept(lecteur);
        }
        return lecteur.Vues;
    }

    private sealed class LecteurVues(IReadOnlyDictionary<string, IReadOnlyDictionary<string, ColonneNeuve>> tables) : TSqlFragmentVisitor
    {
        public Dictionary<string, VueNeuve> Vues { get; } = new(StringComparer.OrdinalIgnoreCase);

        public override void Visit(CreateViewStatement s)
        {
            if (s.SelectStatement.QueryExpression is not QuerySpecification { FromClause.TableReferences: [var source] } q) return;
            var alias = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string? premiere = null;
            void Lire(TableReference t)
            {
                if (t is QualifiedJoin j) { Lire(j.FirstTableReference); Lire(j.SecondTableReference); return; }
                if (t is not NamedTableReference n) return;
                var nom = n.Alias?.Value ?? n.SchemaObject.BaseIdentifier.Value;
                alias[nom] = $"{n.SchemaObject.SchemaIdentifier?.Value}.{n.SchemaObject.BaseIdentifier.Value}";
                premiere ??= nom;
            }
            Lire(source);
            if (premiere is null) return;
            var (colonnes, deLaBase) = (new Dictionary<string, ColonneNeuve>(StringComparer.OrdinalIgnoreCase), new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            foreach (var e in q.SelectElements.OfType<SelectScalarExpression>())
            {
                var ids = (e.Expression as ColumnReferenceExpression)?.MultiPartIdentifier.Identifiers;
                if ((e.ColumnName?.Value ?? ids?[^1].Value) is not { } nom) continue;
                var de = ids is [var a, var c] && alias.TryGetValue(a.Value, out var table) ? tables.GetValueOrDefault(table)?.GetValueOrDefault(c.Value) : null;
                colonnes[nom] = (de ?? new ColonneNeuve(nom, "", false, false)) with { Nom = nom };
                if (ids is [var b, var d] && string.Equals(b.Value, premiere, StringComparison.OrdinalIgnoreCase) && string.Equals(d.Value, nom, StringComparison.OrdinalIgnoreCase)) deLaBase.Add(nom);
            }
            Vues[$"{s.SchemaObjectName.SchemaIdentifier?.Value}.{s.SchemaObjectName.BaseIdentifier.Value}"] = new VueNeuve(alias[premiere], colonnes, deLaBase) { EstFiltree = q.WhereClause is not null };
        }
    }

    private sealed class LecteurTables(Dictionary<string, Dictionary<string, ColonneNeuve>> tables) : TSqlFragmentVisitor
    {
        private static string Nom(SchemaObjectName n) => $"{n.SchemaIdentifier?.Value ?? "dbo"}.{n.BaseIdentifier.Value}";

        private static ColonneNeuve Colonne(ColumnDefinition c)
        {
            var type = c.DataType is null ? "" : Sql.Texte(c.DataType).Replace(" ", "").ToLowerInvariant();
            var refuseNull = c.Constraints.Any(x => x is NullableConstraintDefinition { Nullable: false } or UniqueConstraintDefinition { IsPrimaryKey: true });
            return new ColonneNeuve(c.ColumnIdentifier.Value, type,
                refuseNull && c.DefaultConstraint is null && c.IdentityOptions is null && c.ComputedColumnExpression is null, c.IdentityOptions is not null);
        }

        public override void Visit(CreateTableStatement s)
        {
            if (s.Definition is null) return;
            var t = tables[Nom(s.SchemaObjectName)] = s.Definition.ColumnDefinitions.Select(Colonne).ToDictionary(c => c.Nom, StringComparer.OrdinalIgnoreCase);
            Lier(t, s.Definition);
        }

        /// <summary>Les clés étrangères d'une colonne, écrites avec elle ou à part.</summary>
        private static void Lier(Dictionary<string, ColonneNeuve> t, TableDefinition definition)
        {
            void Poser(ForeignKeyConstraintDefinition f, string colonne, string visee)
            {
                if (t.TryGetValue(colonne, out var c)) t[colonne] = c with { Visee = (Nom(f.ReferenceTableName), visee) };
            }
            foreach (var f in definition.TableConstraints.OfType<ForeignKeyConstraintDefinition>())
                foreach (var (colonne, visee) in f.Columns.Zip(f.ReferencedTableColumns)) Poser(f, colonne.Value, visee.Value);
            foreach (var c in definition.ColumnDefinitions)
                foreach (var f in c.Constraints.OfType<ForeignKeyConstraintDefinition>()) Poser(f, c.ColumnIdentifier.Value, f.ReferencedTableColumns.FirstOrDefault()?.Value ?? "Id");
        }

        public override void Visit(AlterTableAddTableElementStatement s)
        {
            if (!tables.TryGetValue(Nom(s.SchemaObjectName), out var t)) return;
            foreach (var c in s.Definition.ColumnDefinitions.Select(Colonne)) t[c.Nom] = c;
            Lier(t, s.Definition);
        }

        public override void Visit(AlterTableAlterColumnStatement s)
        {
            if (s.DataType is null || !tables.TryGetValue(Nom(s.SchemaObjectName), out var t) || !t.TryGetValue(s.ColumnIdentifier.Value, out var c)) return;
            t[c.Nom] = c with { Type = Sql.Texte(s.DataType).Replace(" ", "").ToLowerInvariant() };
        }

        public override void Visit(AlterTableDropTableElementStatement s)
        {
            if (!tables.TryGetValue(Nom(s.SchemaObjectName), out var t)) return;
            foreach (var e in s.AlterTableDropTableElements.Where(e => e.TableElementType == TableElementType.Column)) t.Remove(e.Name.Value);
        }
    }
}

/// <summary>Les gestes communs sur ScriptDom.</summary>
internal static class Sql
{
    /// <summary>L'analyseur de T-SQL de SQL Server 2022, identificateurs entre guillemets admis (le réglage de SqlClient).</summary>
    public static TSqlParser Analyseur() => new TSql160Parser(initialQuotedIdentifiers: true);

    /// <summary>Le texte d'un fragment, tel qu'il est écrit.</summary>
    public static string Texte(TSqlFragment f)
        => f.FirstTokenIndex < 0 ? "" : string.Concat(f.ScriptTokenStream.Skip(f.FirstTokenIndex).Take(f.LastTokenIndex - f.FirstTokenIndex + 1).Select(t => t.Text));

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Noms = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Un nom à écrire dans une requête : entre crochets s'il est un mot de T-SQL (« Percent », « File »).</summary>
    public static string Nom(string nom) => Noms.GetOrAdd(nom, static n =>
    {
        var jetons = Analyseur().GetTokenStream(new StringReader(n), out _);
        return jetons.Count(j => j.TokenType != TSqlTokenType.EndOfFile) == 1 && jetons[0].TokenType == TSqlTokenType.Identifier ? n : $"[{n}]";
    });
}
