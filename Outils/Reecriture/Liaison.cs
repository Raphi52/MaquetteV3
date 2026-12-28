using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace RigV3.Reecriture;

/// <summary>Une source de lignes d'une requête (table, sous-requête nommée, WITH, VALUES, fonction) et ce qu'on sait de ses colonnes.</summary>
internal sealed class Source
{
    public required int Rang { get; init; }

    /// <summary>Le nom par lequel la requête la désigne : son alias, sinon le nom de sa table ; null si elle n'en a pas.</summary>
    public string? Nom { get; init; }

    public string? Schema { get; init; }

    public bool AliasExplicite { get; init; }

    /// <summary>La table du périmètre, si c'en est une.</summary>
    public TableVisee? Table { get; set; }

    public NamedTableReference? Reference { get; init; }

    /// <summary>Les colonnes rendues par une sous-requête ou un WITH ; null si la source n'en est pas une.</summary>
    public Requete? Requete { get; init; }

    /// <summary>Les colonnes d'un VALUES ou d'une liste « AS x (a, b) ».</summary>
    public IReadOnlySet<string>? Noms { get; init; }

    /// <summary>Vrai si toutes ses colonnes sont connues : un nom absent ne peut pas venir d'elle.</summary>
    public bool Connue => Noms is not null || Requete is { Etoile: false };

    public bool Porte(string colonne, bool neuf)
        => Table is { } t ? (neuf ? t.NomsV3.Contains(colonne) : t.ColonneV3(colonne) is not null)
         : Noms is not null ? Noms.Contains(colonne) : Requete?.Sortie(colonne) is not null;
}

/// <summary>Une colonne rendue par une requête.</summary>
internal sealed class Sortie
{
    public required SelectScalarExpression Element { get; init; }

    public required string? Nom { get; init; }

    /// <summary>Vrai si le nom est écrit (AS x), faux s'il vient de la colonne lue.</summary>
    public bool Explicite { get; init; }

    /// <summary>Les lectures de cette colonne ailleurs dans le SQL.</summary>
    public List<Lecture> Lecteurs { get; } = [];
}

/// <summary>À quoi servent les noms des colonnes rendues par une requête.</summary>
internal enum Role { Finale, Interne, SansNom }

/// <summary>Une requête (SELECT, ou l'union de plusieurs) et ce qu'elle rend.</summary>
internal sealed class Requete
{
    public required Role Role { get; init; }

    public List<Sortie> Sorties { get; init; } = [];

    /// <summary>Elle rend aussi des colonnes qu'on ne sait pas nommer (SELECT *).</summary>
    public bool Etoile { get; set; }

    /// <summary>Une étoile la lit en entier : ses noms passent plus loin.</summary>
    public bool LueEnEntier { get; set; }

    /// <summary>FOR XML, FOR JSON, INTO : les noms deviennent des données.</summary>
    public bool NomsDonnees { get; set; }

    public Sortie? Sortie(string nom) => Sorties.FirstOrDefault(s => string.Equals(s.Nom, nom, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Les sources qu'une requête voit, et celles des requêtes qui l'entourent.</summary>
internal sealed class Portee(Portee? parent)
{
    public Portee? Parent { get; } = parent;

    public List<Source> Sources { get; } = [];

    public IEnumerable<Portee> Chaine { get { for (var p = this; p is not null; p = p.Parent) yield return p; } }
}

/// <summary>Une colonne nommée dans le SQL, et la source d'où elle vient (null : pas une table du périmètre, ou source aux colonnes inconnues).</summary>
internal sealed class Lecture
{
    public required ColumnReferenceExpression Noeud { get; init; }

    public required Portee Portee { get; init; }

    public Source? Source { get; init; }

    public Sortie? Sortie { get; init; }

    /// <summary>La requête dont c'est l'ORDER BY, quand la colonne y est lue.</summary>
    public Requete? Tri { get; init; }

    /// <summary>Colonne écrite (SET, liste d'un INSERT) : elle ne se qualifie pas.</summary>
    public bool Ecrite { get; init; }

    public string Colonne => Noeud.MultiPartIdentifier.Identifiers[^1].Value;

    public bool Qualifiee => Noeud.MultiPartIdentifier.Identifiers.Count > 1;
}

/// <summary>
/// RATTACHE CHAQUE COLONNE D'UN SQL À SA SOURCE, comme le ferait SQL Server : la requête la plus proche d'abord, puis celles qui l'entourent ;
/// l'ORDER BY voit d'abord les noms rendus. Le même parcours sert deux fois : sur le SQL d'origine (tables v2.*), puis sur le SQL réécrit
/// (<paramref name="neuf"/> : tables V3), où chaque colonne doit retomber sur la même source (<see cref="AnalyseSql"/>).
/// </summary>
internal sealed class Liaison(Correspondance correspondance, bool neuf) : TSqlFragmentVisitor
{
    private Portee? _portee;
    private Requete? _tri;
    private bool _dansExists;
    private bool _ecrite;
    private readonly Stack<Dictionary<string, Source>> _with = new();
    private int _rang;

    public List<Source> Sources { get; } = [];

    /// <summary>Toutes les colonnes nommées, dans l'ordre du texte.</summary>
    public List<Lecture> Lectures { get; } = [];

    public List<Requete> Requetes { get; } = [];

    public List<(TSqlFragment Ou, string Raison)> Refus { get; } = [];

    /// <summary>Le rang des sources qu'une instruction écrit (INSERT, UPDATE, DELETE, MERGE).</summary>
    public HashSet<int> Cibles { get; } = [];

    /// <summary>Les noms de table et les chaînes déjà compris : ce qui n'en est pas est refusé en fin d'analyse.</summary>
    public HashSet<SchemaObjectName> NomsCompris { get; } = [];

    public List<(InsertSpecification Insertion, TableVisee Table)> Insertions { get; } = [];

    // ------------------------------------------------------------ Les instructions

    private void AvecWith(StatementWithCtesAndXmlNamespaces s, Action corps)
    {
        var noms = new Dictionary<string, Source>(StringComparer.OrdinalIgnoreCase);
        _with.Push(noms);
        foreach (var c in s.WithCtesAndXmlNamespaces?.CommonTableExpressions ?? [])
        {
            var colonnes = c.Columns.Count > 0 ? c.Columns.Select(x => x.Value).ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
            // Un WITH qui se lit lui-même : ses colonnes ne sont pas encore connues pendant qu'on le parcourt.
            noms[c.ExpressionName.Value] = Nouvelle(c.ExpressionName.Value, noms: colonnes, ajoutee: false);
            var requete = Lier(c.QueryExpression, colonnes is null ? Role.Interne : Role.SansNom, null);
            noms[c.ExpressionName.Value] = Nouvelle(c.ExpressionName.Value, colonnes is null ? requete : null, colonnes, ajoutee: false);
        }
        corps();
        _with.Pop();
    }

    public override void ExplicitVisit(SelectStatement s) => AvecWith(s, () =>
    {
        var requete = Lier(s.QueryExpression, Role.Finale, _portee);
        if (s.Into is not null) requete.NomsDonnees = true;
        foreach (var c in s.ComputeClauses) c.Accept(this);
        foreach (var o in s.OptimizerHints) o.Accept(this);
    });

    public override void ExplicitVisit(InsertStatement s) => AvecWith(s, () =>
    {
        var i = s.InsertSpecification;
        var cible = new Portee(null);
        Ajouter(i.Target, cible, _portee);
        var table = cible.Sources.FirstOrDefault()?.Table;
        foreach (var c in cible.Sources) Cibles.Add(c.Rang);
        Ecrire(i.Columns, cible.Sources.FirstOrDefault());
        if (table is not null)
        {
            if (i.Columns.Count == 0 && i.InsertSource is not ValuesInsertSource { IsDefaultValues: true }) Refus.Add((i.Target, "INSERT sans la liste de ses colonnes"));
            Insertions.Add((i, table));
        }
        if (i.InsertSource is SelectInsertSource select) Lier(select.Select, Role.SansNom, null);
        else i.InsertSource?.Accept(this);
        Sorties(i.OutputClause, i.OutputIntoClause, cible.Sources);
    });

    public override void ExplicitVisit(UpdateStatement s) => AvecWith(s, () =>
    {
        var u = s.UpdateSpecification;
        Modifier(u.Target, u.FromClause, u.WhereClause, u.TopRowFilter, u.OutputClause, u.OutputIntoClause, cible => Affecter(u.SetClauses, cible));
    });

    public override void ExplicitVisit(DeleteStatement s) => AvecWith(s, () =>
    {
        var d = s.DeleteSpecification;
        Modifier(d.Target, d.FromClause, d.WhereClause, d.TopRowFilter, d.OutputClause, d.OutputIntoClause, null);
    });

    /// <summary>« SET colonne = valeur » : la colonne est celle de la table écrite, la valeur voit toutes les sources.</summary>
    private void Affecter(IEnumerable<SetClause> clauses, Source? cible)
    {
        foreach (var c in clauses)
            if (c is AssignmentSetClause { Column: { } colonne } a)
            {
                Ecrire([colonne], cible);
                a.Variable?.Accept(this);
                a.NewValue.Accept(this);
            }
            else c.Accept(this);
    }

    private void Ecrire(IEnumerable<ColumnReferenceExpression> colonnes, Source? cible)
    {
        var avant = _portee;
        if (cible is not null) (_portee = new Portee(null)).Sources.Add(cible);
        _ecrite = true;
        foreach (var c in colonnes) c.Accept(this);
        (_ecrite, _portee) = (false, avant);
    }

    private void Modifier(TableReference cible, FromClause? from, WhereClause? where, TopRowFilter? top, OutputClause? output, OutputIntoClause? outputInto, Action<Source?>? affecter)
    {
        var dehors = _portee;
        var portee = _portee = new Portee(dehors);
        top?.Accept(this);
        if (from is not null)
        {
            var conditions = new List<BooleanExpression>();
            foreach (var t in from.TableReferences) Ajouter(t, portee, dehors, conditions);
            foreach (var c in conditions) c.Accept(this);
        }
        // La cible d'un UPDATE ou d'un DELETE avec FROM : l'alias d'une source du FROM, ou sa table.
        var source = from is not null && cible is NamedTableReference n
            ? portee.Sources.FirstOrDefault(s => n.SchemaObject.SchemaIdentifier is null && string.Equals(s.Nom, n.SchemaObject.BaseIdentifier.Value, StringComparison.OrdinalIgnoreCase))
              ?? portee.Sources.FirstOrDefault(s => s.Reference is { } r && MemeTable(r.SchemaObject, n.SchemaObject))
            : null;
        if (source is null)
        {
            var avant = portee.Sources.Count;
            Ajouter(cible, portee, dehors);
            source = portee.Sources.Count > avant ? portee.Sources[avant] : null;
        }
        else if (cible is NamedTableReference { SchemaObject.SchemaIdentifier: not null } nommee && source.Table is { } visee)
        {
            // « UPDATE v2.T SET ... FROM v2.T AS x » : la cible est la même table, son nom change aussi.
            NomsCompris.Add(nommee.SchemaObject);
            CiblesNommees.Add((nommee.SchemaObject, visee));
        }
        if (source is not null) Cibles.Add(source.Rang);
        affecter?.Invoke(source);
        where?.Accept(this);
        Sorties(output, outputInto, source is null ? [] : [source]);
        _portee = dehors;
    }

    /// <summary>Les cibles nommées une seconde fois hors du FROM (UPDATE v2.T ... FROM v2.T AS x).</summary>
    public List<(SchemaObjectName Nom, TableVisee Table)> CiblesNommees { get; } = [];

    private static bool MemeTable(SchemaObjectName a, SchemaObjectName b)
        => string.Equals(a.BaseIdentifier.Value, b.BaseIdentifier.Value, StringComparison.OrdinalIgnoreCase)
           && string.Equals(a.SchemaIdentifier?.Value, b.SchemaIdentifier?.Value, StringComparison.OrdinalIgnoreCase);

    public override void ExplicitVisit(MergeStatement s) => AvecWith(s, () =>
    {
        var m = s.MergeSpecification;
        var dehors = _portee;
        var portee = _portee = new Portee(dehors);
        Ajouter(m.Target, portee, dehors, alias: m.TableAlias);
        var cible = portee.Sources.FirstOrDefault();
        if (cible is not null) Cibles.Add(cible.Rang);
        var conditions = new List<BooleanExpression>();
        Ajouter(m.TableReference, portee, dehors, conditions);
        foreach (var c in conditions) c.Accept(this);
        m.SearchCondition.Accept(this);
        foreach (var clause in m.ActionClauses)
        {
            clause.SearchCondition?.Accept(this);
            if (clause.Action is UpdateMergeAction u) Affecter(u.SetClauses, cible);
            else if (clause.Action is InsertMergeAction i)
            {
                Ecrire(i.Columns, cible);
                i.Source.Accept(this);
            }
        }
        Sorties(m.OutputClause, m.OutputIntoClause, cible is null ? [] : [cible]);
        _portee = dehors;
    });

    /// <summary>OUTPUT inserted.X, deleted.X : les lignes de la cible sous ces deux noms.</summary>
    private void Sorties(OutputClause? output, OutputIntoClause? outputInto, IReadOnlyList<Source> cible)
    {
        if (output is null && outputInto is null) return;
        var avant = _portee;
        _portee = new Portee(avant);
        foreach (var nom in new[] { "inserted", "deleted" })
            foreach (var c in cible)
                _portee.Sources.Add(new Source { Rang = c.Rang, Nom = nom, AliasExplicite = true, Table = c.Table, Requete = c.Requete, Noms = c.Noms });
        var elements = output?.SelectColumns ?? outputInto!.SelectColumns;
        var requete = new Requete { Role = outputInto is null ? Role.Finale : Role.SansNom };
        foreach (var e in elements) Element(e, requete);
        Requetes.Add(requete);
        _portee = avant;
        if (outputInto?.IntoTable is NamedTableReference into) Ajouter(into, new Portee(null), null);
    }

    // ------------------------------------------------------------ Les requêtes

    private Requete Lier(QueryExpression q, Role role, Portee? dehors)
    {
        switch (q)
        {
            case QueryParenthesisExpression p: return Lier(p.QueryExpression, role, dehors);
            case BinaryQueryExpression b:
            {
                // Une union rend les noms de sa première branche ; son ORDER BY ne voit qu'eux.
                var premiere = Lier(b.FirstQueryExpression, role, dehors);
                Lier(b.SecondQueryExpression, Role.SansNom, dehors);
                if (b.ForClause is not null) premiere.NomsDonnees = true;
                Trier(b.OrderByClause, premiere, new Portee(dehors), union: true);
                b.OffsetClause?.Accept(this);
                return premiere;
            }
            case QuerySpecification s:
            {
                var avant = _portee;
                var portee = _portee = new Portee(dehors);
                var (dansExists, tri) = (_dansExists, _tri);
                (_dansExists, _tri) = (false, null);
                var requete = new Requete { Role = role, NomsDonnees = s.ForClause is not null };
                Requetes.Add(requete);
                s.TopRowFilter?.Accept(this);
                var conditions = new List<BooleanExpression>();
                foreach (var t in s.FromClause?.TableReferences ?? []) Ajouter(t, portee, dehors, conditions);
                foreach (var c in conditions) c.Accept(this);
                foreach (var e in s.SelectElements) Element(e, requete, dansExists);
                s.WhereClause?.Accept(this);
                s.GroupByClause?.Accept(this);
                s.HavingClause?.Accept(this);
                s.WindowClause?.Accept(this);
                Trier(s.OrderByClause, requete, portee, union: false);
                s.OffsetClause?.Accept(this);
                (_portee, _dansExists, _tri) = (avant, dansExists, tri);
                return requete;
            }
            default:
                Refus.Add((q, $"forme de requête non reconnue ({q.GetType().Name})"));
                return new Requete { Role = role, Etoile = true };
        }
    }

    private void Element(SelectElement e, Requete requete, bool dansExists = false)
    {
        switch (e)
        {
            case SelectScalarExpression s:
                s.Expression.Accept(this);
                var nom = s.ColumnName?.Value ?? (s.Expression as ColumnReferenceExpression)?.MultiPartIdentifier?.Identifiers[^1].Value;
                requete.Sorties.Add(new Sortie { Element = s, Nom = nom, Explicite = s.ColumnName is not null });
                break;
            case SelectStarExpression etoile:
                if (dansExists) break;
                var sources = etoile.Qualifier is { } q
                    ? [.. new[] { Trouver([.. q.Identifiers], out _) }.OfType<Source>()]
                    : _portee!.Sources.ToList();
                if (etoile.Qualifier is not null && sources.Count == 0) requete.Etoile = true;
                foreach (var source in sources)
                    if (source.Table is { } t)
                    {
                        Refus.Add((etoile, $"SELECT * sur {(neuf ? t.Cible : "v2." + t.V2)} : ses colonnes changent toutes de nom"));
                        requete.Etoile = true;
                    }
                    else if (source.Requete is { } r)
                    {
                        // Les colonnes d'une sous-requête passent telles quelles : elles gardent leurs noms.
                        r.LueEnEntier = true;
                        requete.Sorties.AddRange(r.Sorties);
                        requete.Etoile |= r.Etoile;
                    }
                    else requete.Etoile = true;
                break;
            case SelectSetVariable v:
                v.Expression.Accept(this);
                break;
            default:
                e.Accept(this);
                break;
        }
    }

    private void Trier(OrderByClause? tri, Requete requete, Portee portee, bool union)
    {
        if (tri is null) return;
        var avant = (_portee, _tri);
        _portee = portee;
        foreach (var e in tri.OrderByElements)
        {
            if (e.Expression is ColumnReferenceExpression { ColumnType: ColumnType.Regular } c && c.MultiPartIdentifier.Identifiers.Count == 1
                && requete.Sortie(c.MultiPartIdentifier.Identifiers[0].Value) is { } sortie && (union || sortie.Explicite))
            {
                var lecture = new Lecture { Noeud = c, Portee = portee, Sortie = sortie, Tri = requete };
                sortie.Lecteurs.Add(lecture);
                Lectures.Add(lecture);
                continue;
            }
            _tri = requete;
            e.Expression.Accept(this);
        }
        (_portee, _tri) = avant;
    }

    public override void ExplicitVisit(ScalarSubquery s) => Lier(s.QueryExpression, Role.SansNom, _portee);

    public override void ExplicitVisit(ExistsPredicate e)
    {
        var avant = _dansExists;
        _dansExists = true;
        Lier(e.Subquery.QueryExpression, Role.SansNom, _portee);
        _dansExists = avant;
    }

    // ------------------------------------------------------------ Les sources

    private Source Nouvelle(string? nom, Requete? requete = null, IReadOnlySet<string>? noms = null, bool ajoutee = true, string? schema = null,
                            bool aliasExplicite = true, TableVisee? table = null, NamedTableReference? reference = null)
    {
        var s = new Source
        {
            Rang = ajoutee ? _rang++ : -1, Nom = nom, Schema = schema, AliasExplicite = aliasExplicite, Table = table, Requete = requete, Noms = noms, Reference = reference,
        };
        if (ajoutee) Sources.Add(s);
        return s;
    }

    /// <param name="dehors">Ce que voit une sous-requête du FROM ; à droite d'un APPLY, elle voit aussi les sources déjà ajoutées.</param>
    private void Ajouter(TableReference t, Portee portee, Portee? dehors, List<BooleanExpression>? conditions = null, bool apply = false, Identifier? alias = null)
    {
        switch (t)
        {
            case NamedTableReference n:
                portee.Sources.Add(Nommee(n, alias ?? n.Alias));
                foreach (var h in n.TableHints) h.Accept(this);
                break;
            case QualifiedJoin j:
                Ajouter(j.FirstTableReference, portee, dehors, conditions);
                Ajouter(j.SecondTableReference, portee, dehors, conditions);
                if (conditions is not null) conditions.Add(j.SearchCondition);
                else j.SearchCondition.Accept(this);
                break;
            case UnqualifiedJoin u:
                Ajouter(u.FirstTableReference, portee, dehors, conditions);
                Ajouter(u.SecondTableReference, portee, dehors, conditions, apply: u.UnqualifiedJoinType is UnqualifiedJoinType.CrossApply or UnqualifiedJoinType.OuterApply);
                break;
            case JoinParenthesisTableReference p:
                Ajouter(p.Join, portee, dehors, conditions);
                break;
            case QueryDerivedTable d:
            {
                var colonnes = d.Columns.Count > 0 ? d.Columns.Select(x => x.Value).ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
                var requete = Lier(d.QueryExpression, colonnes is null ? Role.Interne : Role.SansNom, apply ? portee : dehors);
                portee.Sources.Add(Nouvelle(d.Alias?.Value, colonnes is null ? requete : null, colonnes));
                break;
            }
            case InlineDerivedTable v:
                foreach (var ligne in v.RowValues) ligne.Accept(this);
                portee.Sources.Add(Nouvelle(v.Alias?.Value, noms: v.Columns.Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase)));
                break;
            case PivotedTableReference or UnpivotedTableReference:
                Refus.Add((t, "PIVOT : les colonnes naissent des valeurs"));
                break;
            case TableReferenceWithAliasAndColumns f:
                // Une fonction de table (OPENJSON, STRING_SPLIT, sys.fn_...) : ses arguments voient les sources déjà ajoutées.
                foreach (var e in Arguments(f)) e.Accept(this);
                portee.Sources.Add(Nouvelle(f.Alias?.Value, noms: f.Columns.Count > 0 ? f.Columns.Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase) : null));
                break;
            case TableReferenceWithAlias a:
                foreach (var e in Arguments(a)) e.Accept(this);
                portee.Sources.Add(Nouvelle(a.Alias?.Value ?? (a as VariableTableReference)?.Variable.Name));
                break;
            default:
                Refus.Add((t, $"source de lignes non reconnue ({t.GetType().Name})"));
                break;
        }
    }

    private static IEnumerable<TSqlFragment> Arguments(TableReference t) => t switch
    {
        SchemaObjectFunctionTableReference f => f.Parameters,
        GlobalFunctionTableReference f => f.Parameters,
        OpenJsonTableReference f => new TSqlFragment?[] { f.Variable, f.RowPattern }.OfType<TSqlFragment>(),
        _ => [],
    };

    private Source Nommee(NamedTableReference n, Identifier? alias)
    {
        var o = n.SchemaObject;
        var nom = o.BaseIdentifier.Value;
        var schema = o.SchemaIdentifier?.Value;
        NomsCompris.Add(o);
        if (schema is null)
            foreach (var noms in _with)
                if (noms.TryGetValue(nom, out var w))
                    return Nouvelle(alias?.Value ?? nom, w.Requete, w.Noms, aliasExplicite: true);
        TableVisee? table = null;
        if (neuf) table = correspondance.Tables.Values.SelectMany(t => t.Base is { } b ? new[] { t, b } : [t]).FirstOrDefault(t => string.Equals(t.V3, nom, StringComparison.OrdinalIgnoreCase)
                                                                          && string.Equals(t.Schema, schema, StringComparison.OrdinalIgnoreCase));
        else if (correspondance.Concerne(nom))
        {
            if (!string.Equals(schema, "v2", StringComparison.OrdinalIgnoreCase))
                Refus.Add((n, $"SQL de RIG v2 rangé en donnée : {(schema is null ? nom : $"{schema}.{nom}")} sans « v2. », traduit à l'exécution"));
            else if (o.DatabaseIdentifier is not null) Refus.Add((n, $"table d'une autre base ({Sql.Texte(o)})"));
            else if (correspondance.ALaMain.TryGetValue(nom, out var raison)) Refus.Add((n, $"{nom} : {raison}"));
            else table = correspondance.Tables[nom];
        }
        return Nouvelle(alias?.Value ?? nom, schema: schema, aliasExplicite: alias is not null, table: table, reference: n);
    }

    // ------------------------------------------------------------ Les colonnes

    private static readonly HashSet<string> AvecUnite = new(StringComparer.OrdinalIgnoreCase)
        { "DATEADD", "DATEDIFF", "DATEDIFF_BIG", "DATEPART", "DATENAME", "DATETRUNC", "DATE_BUCKET" };

    /// <summary>« DATEADD(day, ...) » : l'analyseur prend « day » pour une colonne.</summary>
    public override void ExplicitVisit(FunctionCall f)
    {
        f.CallTarget?.Accept(this);
        foreach (var p in f.Parameters.Skip(AvecUnite.Contains(f.FunctionName.Value) ? 1 : 0)) p.Accept(this);
        f.OverClause?.Accept(this);
        f.WithinGroupClause?.Accept(this);
    }

    private Source? Trouver(IReadOnlyList<Identifier> qualifiants, out bool ambigu)
    {
        ambigu = false;
        for (var p = _portee; p is not null; p = p.Parent)
        {
            var trouvees = p.Sources.Where(s => qualifiants.Count switch
            {
                1 => string.Equals(s.Nom, qualifiants[0].Value, StringComparison.OrdinalIgnoreCase),
                2 => !s.AliasExplicite && string.Equals(s.Nom, qualifiants[1].Value, StringComparison.OrdinalIgnoreCase)
                                       && string.Equals(s.Schema, qualifiants[0].Value, StringComparison.OrdinalIgnoreCase),
                _ => false,
            }).ToList();
            if (trouvees.Count == 0) continue;
            ambigu = trouvees.Count > 1;
            return trouvees[0];
        }
        return null;
    }

    /// <summary>Une colonne du périmètre (réécrit ou à la main) : son nom V2 doit être rattaché, sinon rien n'est prouvé.</summary>
    private bool DuPerimetre(string colonne) => !neuf && correspondance.TableDeColonne.ContainsKey(colonne)
        && (correspondance.Designe(colonne) || _portee?.Chaine.Any(p => p.Sources.Any(s => s.Table is not null && s.Porte(colonne, neuf))) == true);

    public override void ExplicitVisit(ColumnReferenceExpression c)
    {
        if (c.ColumnType != ColumnType.Regular || c.MultiPartIdentifier is null) return;
        var parties = c.MultiPartIdentifier.Identifiers;
        var colonne = parties[^1].Value;
        void Noter(Source? s, Sortie? sortie = null)
        {
            var l = new Lecture { Noeud = c, Portee = _portee ?? new Portee(null), Source = s, Sortie = sortie, Tri = _tri, Ecrite = _ecrite };
            sortie?.Lecteurs.Add(l);
            Lectures.Add(l);
        }

        if (parties.Count > 1)
        {
            var source = Trouver([.. parties.Take(parties.Count - 1)], out var ambigu);
            if (source is null)
            {
                if (DuPerimetre(colonne) || parties.Take(parties.Count - 1).Any(p => !neuf && correspondance.Concerne(p.Value)))
                    Refus.Add((c, $"« {Sql.Texte(c)} » : l'alias n'est pas défini dans ce morceau de SQL"));
                Noter(null);
                return;
            }
            if (ambigu) Refus.Add((c, $"« {Sql.Texte(c)} » : deux sources portent ce nom"));
            if (source.Table is { } t)
            {
                if (!source.Porte(colonne, neuf))
                    Refus.Add((c, neuf ? $"« {Sql.Texte(c)} » : {t.Cible} n'a pas cette colonne" : t.SansNom(colonne)));
                Noter(source);
            }
            else if (source.Requete is { } r)
            {
                var sortie = r.Sortie(colonne);
                if (sortie is null && DuPerimetre(colonne)) Refus.Add((c, $"« {Sql.Texte(c)} » : la sous-requête {source.Nom} ne rend pas cette colonne"));
                Noter(source, sortie);
            }
            else Noter(source);
            return;
        }

        foreach (var p in _portee?.Chaine ?? [])
        {
            var candidates = p.Sources.Where(s => s.Porte(colonne, neuf)).ToList();
            if (candidates.Count > 1)
            {
                Refus.Add((c, $"« {colonne} » sans alias : {string.Join(" et ", candidates.Select(s => s.Nom))} la portent"));
                Noter(candidates[0]);
                return;
            }
            if (candidates.Count == 1)
            {
                Noter(candidates[0], candidates[0].Requete?.Sortie(colonne));
                return;
            }
            // Ici, personne de connu ne la porte. Une source aux colonnes inconnues peut la porter ; une table du périmètre aussi, si la carte ne la reprend pas.
            var deLaTable = neuf ? null : p.Sources.FirstOrDefault(s => s.Table is { } t && Prefixe(t) is { Length: > 0 } x && colonne.StartsWith(x, StringComparison.OrdinalIgnoreCase));
            if (deLaTable is { Table: { } visee } || (!neuf && p.Sources.Count == 1 && p.Sources[0].Table is not null && p.Parent is null && (visee = p.Sources[0].Table!) is not null))
            {
                Refus.Add((c, visee.SansNom(colonne)));
                Noter(null);
                return;
            }
            if (p.Sources.Any(s => !s.Connue && s.Table is null))
            {
                if (DuPerimetre(colonne)) Refus.Add((c, $"« {colonne} » sans alias : elle peut venir de {p.Sources.First(s => !s.Connue && s.Table is null).Nom}, dont les colonnes ne sont pas connues ici"));
                Noter(null);
                return;
            }
        }
        if (DuPerimetre(colonne)) Refus.Add((c, $"« {colonne} » : aucune source de ce SQL ne la porte"));
        Noter(null);
    }

    /// <summary>Le début commun des colonnes V2 d'une table (« DLGRC_ ») : la convention de RIG v2.</summary>
    public static string Prefixe(TableVisee t) => NomsV2.Prefixe(t.Colonnes.Keys.Append(t.CleV2));
}
