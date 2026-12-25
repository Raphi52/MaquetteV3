using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace RigV3.Reecriture;

/// <summary>Une correction du SQL : <paramref name="Longueur"/> caractères à partir de <paramref name="Debut"/> deviennent <paramref name="Texte"/>.</summary>
/// <param name="AncienNom">Pour un alias ajouté (« AS ANCIEN_NOM ») : le nom V2 gardé ; null pour les autres corrections.</param>
public sealed record Correction(int Debut, int Longueur, string Texte, string? AncienNom = null);

/// <summary>Un paramètre du SQL et la colonne V2 du périmètre à laquelle il se compare (null : un autre usage).</summary>
public sealed record UsageParametre(string Nom, TableVisee? Table, string? ColonneV2, bool Egalite, int Position);

/// <summary>Une colonne rendue par un SQL réécrit, à son rang : son nom, et la colonne V3 lue telle quelle avec son type (null : une expression, une autre table).</summary>
public sealed record ColonneRendue(string? Nom, string? ColonneV3, string? TypeV3);

/// <summary>Ce que l'analyse d'un SQL a trouvé. Un refus, un seul, et rien n'est réécrit.</summary>
public sealed class ResultatSql
{
    /// <summary>Vrai si le texte est du T-SQL complet (une instruction au moins).</summary>
    public bool EstSql { get; init; }

    public string? Erreur { get; init; }

    public List<Correction> Corrections { get; } = [];

    public List<(int Position, string Raison)> Refus { get; } = [];

    /// <summary>Réécrit et prouvé, mais à relire : une nuance que le changement de type apporte.</summary>
    public List<(int Position, string Note)> ARelire { get; } = [];

    public List<UsageParametre> Parametres { get; } = [];

    /// <summary>Les noms sous lesquels le SQL rend ses colonnes, après réécriture.</summary>
    public HashSet<string> NomsRendus { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Les colonnes que lit le C#, dans l'ordre ; vide si le SQL en rend plusieurs jeux ou une étoile (leur rang n'est pas sûr).</summary>
    public IReadOnlyList<ColonneRendue> Rendues { get; set; } = [];

    /// <summary>Chaque colonne rendue qui change de nom : sa position, et si l'ancien nom est gardé en alias.</summary>
    public List<(int Position, bool Alias)> Sorties { get; } = [];

    public string? Reecrit { get; set; }
}

/// <summary>Ce que l'analyse d'un SQL demande au C# qui l'entoure.</summary>
/// <param name="LuParNom">Le C# lit-il une colonne rendue par ce nom ? (Dans le doute, vrai : l'alias garde la lecture.)</param>
/// <param name="AliasImpose">À cette position, un autre emploi du même morceau demande de garder l'ancien nom.</param>
/// <param name="MemeMorceau">Ces deux positions sont-elles dans la même chaîne C# ?</param>
public sealed record ContexteSql(Func<string, bool> LuParNom, Func<int, bool> AliasImpose, Func<int, int, bool> MemeMorceau)
{
    public static readonly ContexteSql Prudent = new(_ => true, _ => false, (_, _) => true);
}

/// <summary>
/// RÉÉCRIT UN SQL COMPLET : la table et ses colonnes sous leurs noms V3, qualifiées quand la requête a plusieurs sources, l'ancien nom gardé
/// en alias quand le C# le lit. Puis la preuve : le SQL réécrit est relu et rattaché de nouveau, comme SQL Server le ferait ; chaque colonne
/// doit retomber sur la source et la colonne attendues (ni ambiguë, ni captée par une autre table), sinon la requête est refusée.
/// </summary>
public sealed class AnalyseSql(Correspondance correspondance)
{
    private static readonly HashSet<string> TypesDate = new(StringComparer.OrdinalIgnoreCase)
        { "date", "datetime", "datetime2", "smalldatetime", "time", "datetimeoffset" };

    /// <summary>Les fonctions qui rendent la valeur de leur argument : le paramètre d'à côté se compare à la colonne.</summary>
    private static readonly HashSet<string> Transparentes = new(StringComparer.OrdinalIgnoreCase)
        { "TRIM", "LTRIM", "RTRIM", "UPPER", "LOWER", "ISNULL", "MAX", "MIN" };

    private static readonly HashSet<string> Octets = new(StringComparer.OrdinalIgnoreCase)
        { "DATALENGTH", "HASHBYTES", "CHECKSUM", "BINARY_CHECKSUM", "CHECKSUM_AGG" };

    /// <summary>Le SQL lu ; null s'il ne contient aucune instruction (un morceau, un message).</summary>
    private static (TSqlScript? Script, string? Erreur) Lire(string texte)
    {
        var arbre = Sql.Analyseur().Parse(new StringReader(texte), out var erreurs) as TSqlScript;
        if (erreurs.Count > 0) return (null, $"ligne {erreurs[0].Line} : {erreurs[0].Message}");
        var instructions = arbre!.Batches.SelectMany(b => b.Statements).ToList();
        // « un mot puis un autre » se lit comme l'appel d'une procédure sans EXEC : un message, ou un morceau.
        return instructions.All(i => i is ExecuteStatement or LabelStatement) ? (null, null) : (arbre, null);
    }

    public ResultatSql Reecrire(string texte, ContexteSql contexte)
    {
        var (script, erreur) = Lire(texte);
        if (script is null) return new ResultatSql { EstSql = false, Erreur = erreur };
        var r = new ResultatSql { EstSql = true };
        var liaison = new Liaison(correspondance, neuf: false);
        script.Accept(liaison);
        r.Refus.AddRange(liaison.Refus.Select(x => (x.Ou.StartOffset, x.Raison)));

        VuesOuTables(liaison, r);
        Tables(liaison, r);
        Colonnes(liaison, r, contexte);
        Metadonnees(script, liaison, r);
        Risques(script, liaison, r);
        Insertions(liaison, r);
        Parametres(script, liaison, r);
        if (r.Refus.Count > 0 || r.Corrections.Count == 0) return r;

        r.Reecrit = Appliquer(texte, r.Corrections);
        Relire(r, liaison, contexte);
        return r;
    }

    public static string Appliquer(string texte, IEnumerable<Correction> corrections)
    {
        foreach (var c in corrections.OrderByDescending(c => c.Debut).ThenByDescending(c => c.Longueur))
            texte = texte[..c.Debut] + c.Texte + texte[(c.Debut + c.Longueur)..];
        return texte;
    }

    // ------------------------------------------------------------ Les tables

    /// <summary>Une table que la carte lit par une vue (<see cref="TableVisee.Base"/>) : la vue si la requête lit une colonne qu'elle seule rend, sinon la table elle-même. Une instruction qui
    /// écrit, ou qui choisit ses lignes à écrire, par une telle colonne se refait à la main.</summary>
    private static void VuesOuTables(Liaison liaison, ResultatSql r)
    {
        foreach (var s in liaison.Sources.Where(s => s.Table?.Base is not null).ToList())
        {
            var (vue, table) = (s.Table!, s.Table!.Base!);
            var siennes = liaison.Lectures.Where(l => l.Source?.Rang == s.Rang && l.Source.Table == vue).ToList();
            var liee = siennes.FirstOrDefault(l => table.ColonneV3(l.Colonne) is null);
            if (liee is not null && !liaison.Cibles.Contains(s.Rang)) continue;
            if (liee is not null) r.Refus.Add((liee.Noeud.StartOffset, $"{liee.Colonne} n'est pas une colonne de {table.Cible} : l'objet s'écrit à part"));
            foreach (var x in siennes.Select(l => l.Source!).Append(s).Distinct()) x.Table = table;
        }
        for (var i = 0; i < liaison.CiblesNommees.Count; i++)
            if (liaison.CiblesNommees[i] is { Table.Base: { } b } c) liaison.CiblesNommees[i] = (c.Nom, b);
        for (var i = 0; i < liaison.Insertions.Count; i++)
            if (liaison.Insertions[i] is { Table.Base: { } b } c) liaison.Insertions[i] = (c.Insertion, b);
    }

    private static Correction Remplacer(Identifier premier, Identifier dernier, string par)
        => new(premier.StartOffset, dernier.StartOffset + dernier.FragmentLength - premier.StartOffset, par);

    /// <summary>Le nom d'une source après réécriture : une table sans alias prend celui de sa table V3.</summary>
    private static string? NomNeuf(Source s) => s.Table is { } t && !s.AliasExplicite ? t.V3 : s.Nom;

    private static void Tables(Liaison liaison, ResultatSql r)
    {
        foreach (var s in liaison.Sources.Where(s => s is { Table: not null, Reference: not null }))
        {
            var o = s.Reference!.SchemaObject;
            r.Corrections.Add(Remplacer(o.SchemaIdentifier, o.BaseIdentifier, $"{s.Table!.Schema}.{Sql.Nom(s.Table.V3)}"));
        }
        foreach (var (nom, table) in liaison.CiblesNommees)
            r.Corrections.Add(Remplacer(nom.SchemaIdentifier, nom.BaseIdentifier, $"{table.Schema}.{Sql.Nom(table.V3)}"));
        foreach (var portee in liaison.Lectures.Select(l => l.Portee).Distinct())
            foreach (var s in portee.Sources.Where(s => s is { Table: not null, AliasExplicite: false }))
                if (portee.Sources.Any(a => a != s && string.Equals(NomNeuf(a), s.Table!.V3, StringComparison.OrdinalIgnoreCase)))
                    r.Refus.Add((s.Reference?.StartOffset ?? 0, $"v2.{s.Table!.V2} est sans alias et prendrait le nom {s.Table.V3}, déjà pris dans la requête"));
    }

    // ------------------------------------------------------------ Les colonnes

    /// <summary>Le nom d'une colonne rendue après réécriture, et si l'ancien nom est gardé par un alias ajouté.</summary>
    private sealed record Devenir(string? Nom, bool AliasAjoute);

    private sealed class Devenirs(Liaison liaison, ContexteSql contexte)
    {
        private readonly Dictionary<Sortie, Devenir> _connus = [];
        private readonly Dictionary<ColumnReferenceExpression, Lecture> _lectures = liaison.Lectures.ToDictionary(l => l.Noeud);

        /// <summary>Le nom que la colonne lue prend, avant toute question d'alias.</summary>
        public string Neuf(Lecture l)
            => l.Source?.Table is { } t ? t.ColonneV3(l.Colonne) ?? l.Colonne : l.Sortie is { } s ? De(s).Nom ?? l.Colonne : l.Colonne;

        private string? Candidat(Sortie s)
            => s.Explicite || s.Element.Expression is not ColumnReferenceExpression c || !_lectures.TryGetValue(c, out var l) ? s.Nom : Neuf(l);

        public Devenir De(Sortie s)
        {
            if (_connus.TryGetValue(s, out var d)) return d;
            _connus[s] = new Devenir(s.Nom, false);
            var candidat = Candidat(s);
            if (candidat is null || s.Nom is null || string.Equals(candidat, s.Nom, StringComparison.OrdinalIgnoreCase)) return _connus[s];
            var requetes = liaison.Requetes.Where(q => q.Sorties.Contains(s)).ToList();
            var position = s.Element.Expression.StartOffset;
            if (requetes.All(q => q.Role == Role.SansNom) && !contexte.AliasImpose(position)) return _connus[s] = new Devenir(candidat, false);
            // Deux colonnes rendues ne prennent pas le même nom : une lecture par ce nom trouverait la première, sans erreur.
            var garder = requetes.Any(q => q.Sorties.Any(a => a != s && string.Equals(Candidat(a), candidat, StringComparison.OrdinalIgnoreCase)))
                         || requetes.Any(q => q.NomsDonnees || q.LueEnEntier) || contexte.AliasImpose(position)
                         || (requetes.Any(q => q.Role == Role.Finale) ? contexte.LuParNom(s.Nom)
                             : s.Lecteurs.Any(l => !contexte.MemeMorceau(position, l.Noeud.StartOffset)));
            return _connus[s] = new Devenir(garder ? s.Nom : candidat, garder);
        }
    }

    private static void Colonnes(Liaison liaison, ResultatSql r, ContexteSql contexte)
    {
        var devenirs = new Devenirs(liaison, contexte);
        foreach (var l in liaison.Lectures)
        {
            var ids = l.Noeud.MultiPartIdentifier.Identifiers;
            var neuf = devenirs.Neuf(l);
            if (l.Source?.Table is not { } t)
            {
                if (!string.Equals(neuf, l.Colonne, StringComparison.OrdinalIgnoreCase)) r.Corrections.Add(Remplacer(ids[^1], ids[^1], Sql.Nom(neuf)));
                continue;
            }
            if (l.Qualifiee)
            {
                r.Corrections.Add(l.Source.AliasExplicite ? Remplacer(ids[^1], ids[^1], Sql.Nom(neuf))
                    : Remplacer(ids[0], ids[^1], (ids.Count > 2 ? $"{t.Schema}." : "") + $"{Sql.Nom(t.V3)}.{Sql.Nom(neuf)}"));
                continue;
            }
            // Une colonne sans alias le reste si elle vient de la seule source de sa requête ; sinon (jointure, colonne d'une requête qui l'entoure)
            // elle prend celui de la sienne. Dans un ORDER BY, elle le prend aussi quand une autre colonne rendue porte son nouveau nom : SQL
            // Server trierait sur la colonne rendue.
            var seule = l.Ecrite || l.Portee.Sources is [var unique] && unique.Rang == l.Source.Rang
                                    && l.Tri?.Sorties.Any(s => string.Equals(devenirs.De(s).Nom, neuf, StringComparison.OrdinalIgnoreCase) && !Rend(s, l)) != true;
            var alias = l.Source.Reference is { Alias: { } a } ? Sql.Texte(a) : Sql.Nom(NomNeuf(l.Source)!);
            r.Corrections.Add(Remplacer(ids[0], ids[0], seule ? Sql.Nom(neuf) : $"{alias}.{Sql.Nom(neuf)}"));
        }
        foreach (var s in liaison.Requetes.SelectMany(q => q.Sorties).Distinct())
        {
            var devenir = devenirs.De(s);
            if (devenir.Nom is not null) r.NomsRendus.Add(devenir.Nom);
            var e = s.Element.Expression;
            if (devenir.AliasAjoute || !string.Equals(devenir.Nom, s.Nom, StringComparison.OrdinalIgnoreCase)) r.Sorties.Add((e.StartOffset, devenir.AliasAjoute));
            if (!devenir.AliasAjoute) continue;
            r.Corrections.Add(new Correction(e.StartOffset + e.FragmentLength, 0, $" AS {Sql.Nom(s.Nom!)}", s.Nom));
        }
        if (liaison.Requetes.Where(q => q.Role == Role.Finale).ToList() is not [{ Etoile: false } finale]) return;
        var lectures = liaison.Lectures.ToDictionary(l => l.Noeud);
        r.Rendues = [.. finale.Sorties.Select(s =>
        {
            var neuve = Valeur(s.Element.Expression) is ColumnReferenceExpression c && lectures.GetValueOrDefault(c) is { Source.Table: { } t } l ? (Table: t, Colonne: t.Neuve(l.Colonne)) : default;
            return new ColonneRendue(devenirs.De(s).Nom, neuve.Colonne is null ? null : $"{neuve.Table.Cible}.{neuve.Colonne.Nom}", neuve.Colonne?.Type);
        })];
    }

    /// <summary>L'expression dont une colonne rendue prend le type : « ISNULL(x, 0) », « MAX(x) » ont celui de x.</summary>
    private static ScalarExpression Valeur(ScalarExpression e) => e switch
    {
        ParenthesisExpression p => Valeur(p.Expression),
        FunctionCall { FunctionName.Value: var nom, Parameters: [var premier, ..] } when nom.ToUpperInvariant() is "ISNULL" or "MAX" or "MIN" => Valeur(premier),
        _ => e,
    };

    /// <summary>Cette colonne rendue est-elle la colonne lue, sans alias ?</summary>
    private static bool Rend(Sortie s, Lecture l)
        => !s.Explicite && s.Element.Expression is ColumnReferenceExpression c
           && string.Equals(c.MultiPartIdentifier?.Identifiers[^1].Value, l.Colonne, StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------ OBJECT_ID, COL_LENGTH, et les noms laissés dans des chaînes

    private void Metadonnees(TSqlScript script, Liaison liaison, ResultatSql r)
    {
        var v = new Chercheur();
        script.Accept(v);
        var compris = new HashSet<StringLiteral>();
        void Contenu(StringLiteral s, string par)
        {
            var texte = Sql.Texte(s);
            var debut = texte.IndexOf('\'') + 1;
            r.Corrections.Add(new Correction(s.StartOffset + debut, texte.Length - 1 - debut, par));
        }
        TableVisee? Table(ScalarExpression e)
        {
            if (e is not StringLiteral s || NomsV2.Table(s.Value) is not { } nom || !correspondance.Concerne(nom)) return null;
            if (!compris.Add(s)) return correspondance.Tables.GetValueOrDefault(nom);
            if (correspondance.ALaMain.TryGetValue(nom, out var raison)) r.Refus.Add((s.StartOffset, $"{nom} : {raison}"));
            else Contenu(s, correspondance.Tables[nom].Cible);
            return correspondance.Tables.GetValueOrDefault(nom);
        }
        void Colonne(ScalarExpression e, TableVisee t)
        {
            if (e is not StringLiteral s) { r.Refus.Add((e.StartOffset, $"colonne de v2.{t.V2} donnée par une expression")); return; }
            compris.Add(s);
            if (t.ColonneV3(s.Value) is { } v3) Contenu(s, v3);
            else r.Refus.Add((s.StartOffset, t.SansNom(s.Value)));
        }
        foreach (var f in v.Fonctions)
        {
            var nom = f.FunctionName.Value.ToUpperInvariant();
            if (nom == "OBJECT_ID" && f.Parameters.Count > 0) Table(f.Parameters[0]);
            else if (nom == "COL_LENGTH" && f.Parameters.Count == 2 && Table(f.Parameters[0]) is { } t) Colonne(f.Parameters[1], t);
            else if (nom == "COLUMNPROPERTY" && f.Parameters.Count == 3 && f.Parameters[0] is FunctionCall { Parameters.Count: > 0 } objet
                     && objet.FunctionName.Value.Equals("OBJECT_ID", StringComparison.OrdinalIgnoreCase) && Table(objet.Parameters[0]) is { } o)
                Colonne(f.Parameters[1], o);
        }
        foreach (var s in v.Chaines.Where(s => !compris.Contains(s)))
            if (NomsV2.Tables(s.Value).Select(x => x.Table).FirstOrDefault(correspondance.Concerne) is { } table)
                r.Refus.Add((s.StartOffset, $"« v2.{table} » dans une valeur du SQL"));
            else if (NomsV2.ChampDeFusion(s.Value, correspondance) is { } champ)
                r.Refus.Add((s.StartOffset, $"champ de fusion {champ} : le modèle d'édition le nomme"));
            else if (correspondance.Designe(s.Value))
                r.Refus.Add((s.StartOffset, $"nom de colonne V2 « {s.Value} » dans une valeur du SQL"));
        foreach (var o in v.Objets.Where(o => !liaison.NomsCompris.Contains(o) && o.BaseIdentifier is not null && correspondance.Concerne(o.BaseIdentifier.Value)))
            r.Refus.Add((o.StartOffset, $"« {Sql.Texte(o)} » nommée hors d'un FROM, d'un INSERT, d'un UPDATE ou d'un DELETE"));
    }

    private sealed class Chercheur : TSqlFragmentVisitor
    {
        public List<FunctionCall> Fonctions { get; } = [];
        public List<StringLiteral> Chaines { get; } = [];
        public List<SchemaObjectName> Objets { get; } = [];
        public List<BinaryExpression> Calculs { get; } = [];
        public List<TSqlFragment> Conversions { get; } = [];
        public List<TSqlFragment> Comparaisons { get; } = [];
        public List<VariableReference> Variables { get; } = [];
        public List<SelectScalarExpression> Rendues { get; } = [];

        public override void Visit(FunctionCall n) => Fonctions.Add(n);
        public override void Visit(StringLiteral n) => Chaines.Add(n);
        public override void Visit(SchemaObjectName n) => Objets.Add(n);
        public override void Visit(BinaryExpression n) => Calculs.Add(n);
        public override void Visit(CastCall n) => Conversions.Add(n);
        public override void Visit(TryCastCall n) => Conversions.Add(n);
        public override void Visit(ConvertCall n) => Conversions.Add(n);
        public override void Visit(TryConvertCall n) => Conversions.Add(n);
        public override void Visit(BooleanComparisonExpression n) => Comparaisons.Add(n);
        public override void Visit(BooleanTernaryExpression n) => Comparaisons.Add(n);
        public override void Visit(LikePredicate n) => Comparaisons.Add(n);
        public override void Visit(InPredicate n) => Comparaisons.Add(n);
        public override void Visit(AssignmentSetClause n) => Comparaisons.Add(n);
        public override void Visit(VariableReference n) => Variables.Add(n);
        public override void Visit(SelectScalarExpression n) => Rendues.Add(n);
    }

    // ------------------------------------------------------------ Ce que le changement de type change

    /// <summary>Les colonnes et les paramètres d'une expression, à travers les fonctions qui rendent la valeur elle-même (TRIM, ISNULL, MAX).</summary>
    private static IEnumerable<ScalarExpression> Feuilles(TSqlFragment? e) => e switch
    {
        ParenthesisExpression p => Feuilles(p.Expression),
        FunctionCall f when Transparentes.Contains(f.FunctionName.Value) => f.Parameters.SelectMany(Feuilles),
        CoalesceExpression c => c.Expressions.SelectMany(Feuilles),
        NullIfExpression n => Feuilles(n.FirstExpression).Concat(Feuilles(n.SecondExpression)),
        ScalarExpression s => [s],
        _ => [],
    };

    private static bool Egalite(BooleanComparisonType t)
        => t is BooleanComparisonType.Equals or BooleanComparisonType.NotEqualToBrackets or BooleanComparisonType.NotEqualToExclamation;

    private static void Risques(TSqlScript script, Liaison liaison, ResultatSql r)
    {
        var lectures = liaison.Lectures.ToDictionary(l => l.Noeud);
        Lecture? Lue(ScalarExpression e) => e is ColumnReferenceExpression c && lectures.TryGetValue(c, out var l) ? l : null;
        bool Date(ScalarExpression e) => Lue(e) is { Source.Table: { } t } l && t.EstDate(l.Colonne);
        bool Texte(ScalarExpression e) => Lue(e) is { Source.Table: { } t } l && t.EstTexte(l.Colonne);
        var v = new Chercheur();
        script.Accept(v);

        foreach (var c in v.Calculs.Where(c => c.BinaryExpressionType is BinaryExpressionType.Add or BinaryExpressionType.Subtract))
            if (new[] { c.FirstExpression, c.SecondExpression }.SelectMany(Feuilles).FirstOrDefault(Date) is { } d)
                r.Refus.Add((d.StartOffset, $"calcul sur la date « {Sql.Texte(d)} » : une date V3 (datetime2) ne s'additionne pas à un nombre (DATEADD le fait)"));
        foreach (var c in v.Conversions)
        {
            var (parametre, type, style) = c switch
            {
                CastCall x => (x.Parameter, x.DataType, (ScalarExpression?)null),
                TryCastCall x => (x.Parameter, x.DataType, null),
                ConvertCall x => (x.Parameter, x.DataType, x.Style),
                TryConvertCall x => (x.Parameter, x.DataType, x.Style),
                _ => throw new InvalidOperationException(c.GetType().Name),
            };
            var nom = type is null ? "" : Sql.Texte(type).Split('(')[0].Trim();
            if (style is null && !TypesDate.Contains(nom) && Feuilles(parametre).FirstOrDefault(Date) is { } d)
                r.Refus.Add((d.StartOffset, $"date « {Sql.Texte(d)} » convertie en {nom} sans style : le texte rendu change avec le type datetime2"));
            if (nom.EndsWith("binary", StringComparison.OrdinalIgnoreCase) && Feuilles(parametre).FirstOrDefault(Texte) is { } t)
                r.Refus.Add((t.StartOffset, $"« {Sql.Texte(t)} » lue en octets : un nvarchar en a deux fois plus"));
        }
        foreach (var f in v.Fonctions)
        {
            if (Octets.Contains(f.FunctionName.Value) && f.Parameters.SelectMany(Feuilles).FirstOrDefault(Texte) is { } t)
                r.Refus.Add((t.StartOffset, $"{f.FunctionName.Value.ToUpperInvariant()} de « {Sql.Texte(t)} » : un nvarchar a deux fois plus d'octets"));
            if (f.FunctionName.Value.Equals("ISNULL", StringComparison.OrdinalIgnoreCase) && f.Parameters.OfType<IntegerLiteral>().Any()
                && f.Parameters.SelectMany(Feuilles).FirstOrDefault(Date) is { } d)
                r.Refus.Add((d.StartOffset, $"ISNULL de la date « {Sql.Texte(d)} » par un nombre : impossible pour un datetime2"));
        }
        foreach (var c in v.Comparaisons.OfType<BooleanComparisonExpression>())
        {
            List<ScalarExpression>[] cotes = [[.. Feuilles(c.FirstExpression)], [.. Feuilles(c.SecondExpression)]];
            if (cotes.SelectMany(x => x).FirstOrDefault(Date) is not { } date) continue;
            var autre = cotes.First(x => !x.Contains(date)).Select(Lue).FirstOrDefault(l => l is { Source: { Table: null, Schema: { } s } } && s.Equals("v2", StringComparison.OrdinalIgnoreCase));
            if (autre is null) continue;
            if (Egalite(c.ComparisonType))
                r.Refus.Add((c.StartOffset, $"égalité entre la date V3 « {Sql.Texte(date)} » (datetime2) et la date V2 « {Sql.Texte(autre.Noeud)} » (datetime) : jusqu'à 3 ms les séparent"));
            else r.ARelire.Add((c.StartOffset, $"« {Sql.Texte(c)} » compare une date V3 (datetime2) à une date V2 (datetime) : exact à 3 ms près"));
        }
        foreach (var e in v.Rendues)
        {
            var converties = new HorsConversion(lectures);
            e.Expression.Accept(converties);
            if (converties.Trouvee is { Source.Table: { } t } l)
                r.Refus.Add((l.Noeud.StartOffset, $"v2.{t.V2}.{l.Colonne} change de type (nombre à virgule -> decimal) : le C# la lirait autrement ; CONVERT(float, ...) garde la lecture"));
        }
    }

    /// <summary>La première colonne convertie par l'import (float -> decimal) lue sans CAST ni CONVERT.</summary>
    private sealed class HorsConversion(Dictionary<ColumnReferenceExpression, Lecture> lectures) : TSqlFragmentVisitor
    {
        public Lecture? Trouvee { get; private set; }

        public override void ExplicitVisit(ColumnReferenceExpression c)
        {
            if (Trouvee is null && lectures.TryGetValue(c, out var l) && l.Source?.Table is { } t && t.Converties.Contains(l.Colonne)) Trouvee = l;
        }

        public override void ExplicitVisit(CastCall n) { }
        public override void ExplicitVisit(TryCastCall n) { }
        public override void ExplicitVisit(ConvertCall n) { }
        public override void ExplicitVisit(TryConvertCall n) { }
        public override void ExplicitVisit(ScalarSubquery n) { }
    }

    private static void Insertions(Liaison liaison, ResultatSql r)
    {
        foreach (var (i, t) in liaison.Insertions)
            foreach (var faute in InsertionRefusee(t, i.Columns.Select(c => c.MultiPartIdentifier.Identifiers[^1].Value)))
                r.Refus.Add((i.StartOffset, faute));
    }

    /// <summary>Ce qui empêche d'insérer ces colonnes V2 dans la table V3 : la clé que la base donne, une colonne obligatoire absente.</summary>
    /// <param name="cleDonnee">L'aide d'insertion donne la clé elle-même (GesteEnCours.InsererAsync : MAX + 1 sans IDENTITY).</param>
    public static IEnumerable<string> InsertionRefusee(TableVisee t, IEnumerable<string> colonnesV2, bool cleDonnee = false)
    {
        var colonnes = colonnesV2.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (colonnes.Contains(t.CleV2) && t.Neuve(t.CleV2) is { Identite: true })
            yield return $"INSERT qui donne la clé V2 {t.CleV2} : dans {t.Cible}, la base donne l'identifiant";
        var neuves = colonnes.Select(t.ColonneV3).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var c in t.Neuves.Values.Where(c => c.Obligatoire && !neuves.Contains(c.Nom)))
            if (!cleDonnee || !string.Equals(c.Nom, t.ColonneV3(t.CleV2), StringComparison.OrdinalIgnoreCase))
                yield return $"INSERT sans la colonne obligatoire {t.Cible}.{c.Nom}";
    }

    // ------------------------------------------------------------ Les paramètres

    private static void Parametres(TSqlScript script, Liaison liaison, ResultatSql r)
    {
        var lectures = liaison.Lectures.ToDictionary(l => l.Noeud);
        var v = new Chercheur();
        script.Accept(v);
        var vus = new HashSet<VariableReference>();
        void Lier(IEnumerable<TSqlFragment?> cotes, bool egalite)
        {
            var feuilles = cotes.SelectMany(Feuilles).ToList();
            var colonnes = feuilles.OfType<ColumnReferenceExpression>().Select(c => lectures.GetValueOrDefault(c)).ToList();
            foreach (var p in feuilles.OfType<VariableReference>())
            {
                vus.Add(p);
                if (colonnes.Count == 0) r.Parametres.Add(new UsageParametre(p.Name, null, null, egalite, p.StartOffset));
                foreach (var c in colonnes)
                    r.Parametres.Add(new UsageParametre(p.Name, c?.Source?.Table, c?.Source?.Table is null ? null : c.Colonne, egalite, p.StartOffset));
            }
        }
        foreach (var c in v.Comparaisons)
            switch (c)
            {
                case BooleanComparisonExpression b: Lier([b.FirstExpression, b.SecondExpression], Egalite(b.ComparisonType)); break;
                case BooleanTernaryExpression t: Lier([t.FirstExpression, t.SecondExpression, t.ThirdExpression], false); break;
                case LikePredicate l: Lier([l.FirstExpression, l.SecondExpression], false); break;
                case InPredicate i: Lier([i.Expression, .. i.Values], true); break;
                case AssignmentSetClause a: Lier([a.Column, a.NewValue], false); break;
            }
        foreach (var (i, _) in liaison.Insertions)
            if (i.InsertSource is ValuesInsertSource valeurs)
                foreach (var ligne in valeurs.RowValues)
                    foreach (var (colonne, valeur) in i.Columns.Zip(ligne.ColumnValues)) Lier([colonne, valeur], false);
        foreach (var p in v.Variables.Where(p => !vus.Contains(p))) r.Parametres.Add(new UsageParametre(p.Name, null, null, false, p.StartOffset));
    }

    // ------------------------------------------------------------ La preuve : le SQL réécrit, relu

    private void Relire(ResultatSql r, Liaison avant, ContexteSql contexte)
    {
        var (script, erreur) = Lire(r.Reecrit!);
        if (script is null) { r.Refus.Add((0, $"le SQL réécrit ne se relit pas ({erreur})")); return; }
        var apres = new Liaison(correspondance, neuf: true);
        script.Accept(apres);
        foreach (var x in apres.Refus) r.Refus.Add((Avant(x.Ou.StartOffset, r.Corrections), $"après réécriture : {x.Raison}"));
        if (apres.Refus.Count > 0) return;
        if (apres.Lectures.Count != avant.Lectures.Count || apres.Sources.Count != avant.Sources.Count)
        {
            r.Refus.Add((0, "le SQL réécrit ne garde pas la même forme"));
            return;
        }
        foreach (var (a, b) in avant.Lectures.Zip(apres.Lectures))
        {
            var attendue = a.Source?.Table is { } t ? t.ColonneV3(a.Colonne) : null;
            var juste = a.Source?.Rang == b.Source?.Rang && a.Source?.Table == b.Source?.Table && a.Sortie is null == b.Sortie is null
                        && (attendue is null || string.Equals(b.Colonne, attendue, StringComparison.OrdinalIgnoreCase));
            if (!juste)
                r.Refus.Add((a.Noeud.StartOffset, attendue is null
                    ? $"« {Sql.Texte(a.Noeud)} » sans alias : {b.Source?.Table?.Cible ?? b.Source?.Nom ?? "une autre source"} porterait aussi ce nom après réécriture"
                    : $"« {Sql.Texte(a.Noeud)} » ne retombe pas sur {a.Source!.Table!.Cible}.{attendue} après réécriture"));
        }
        foreach (var (q, n) in avant.Requetes.Where(q => q.Role == Role.Finale).Zip(apres.Requetes.Where(q => q.Role == Role.Finale)))
            foreach (var (s, m) in q.Sorties.Zip(n.Sorties))
                if (s.Nom is not null && !string.Equals(s.Nom, m.Nom, StringComparison.OrdinalIgnoreCase) && contexte.LuParNom(s.Nom))
                    r.Refus.Add((s.Element.StartOffset, $"la colonne rendue « {s.Nom} » a perdu son nom"));
    }

    /// <summary>La position d'avant réécriture d'une position d'après.</summary>
    private static int Avant(int position, IEnumerable<Correction> corrections)
    {
        var decalage = 0;
        foreach (var c in corrections.OrderBy(c => c.Debut))
        {
            if (c.Debut + decalage >= position) break;
            decalage += c.Texte.Length - c.Longueur;
        }
        return Math.Max(0, position - decalage);
    }
}

/// <summary>Les noms V2 qu'un texte porte.</summary>
public static class NomsV2
{
    public static bool EstLettre(char c) => char.IsLetterOrDigit(c) || c == '_';

    /// <summary>Les mots d'un texte (lettres, chiffres, « _ »), chacun avec sa position.</summary>
    public static IEnumerable<(int Position, string Mot)> Mots(string texte)
    {
        for (var i = 0; i < texte.Length;)
        {
            if (!EstLettre(texte[i])) { i++; continue; }
            var debut = i;
            while (i < texte.Length && EstLettre(texte[i])) i++;
            yield return (debut, texte[debut..i]);
        }
    }

    /// <summary>Chaque « v2.TABLE » (ou [v2].[TABLE]) d'un texte : sa position et le nom de la table.</summary>
    public static IEnumerable<(int Position, string Table)> Tables(string texte)
    {
        foreach (var (position, mot) in Mots(texte))
        {
            if (!mot.Equals("v2", StringComparison.OrdinalIgnoreCase) || position > 0 && texte[position - 1] == '.') continue;
            var i = position + mot.Length;
            if (i < texte.Length && texte[i] == ']') i++;
            if (i >= texte.Length || texte[i] != '.') continue;
            i++;
            if (i < texte.Length && texte[i] == '[') i++;
            var debut = i;
            while (i < texte.Length && EstLettre(texte[i])) i++;
            if (i > debut) yield return (position, texte[debut..i]);
        }
    }

    /// <summary>La table d'un texte qui n'est QUE son nom (« v2.TABLE ») ; null sinon.</summary>
    public static string? Table(string texte)
    {
        var nom = texte.Replace("[", "").Replace("]", "").Trim();
        return nom.StartsWith("v2.", StringComparison.OrdinalIgnoreCase) && nom.Length > 3 && nom[3..].All(EstLettre) ? nom[3..] : null;
    }

    /// <summary>Le début commun de ces colonnes, jusqu'à son dernier « _ » (« DLGRC_ ») ; vide si elles n'en ont pas.</summary>
    public static string Prefixe(IEnumerable<string> colonnes)
    {
        string? commun = null;
        foreach (var c in colonnes)
        {
            if (commun is null) { commun = c; continue; }
            var n = 0;
            while (n < commun.Length && n < c.Length && char.ToUpperInvariant(commun[n]) == char.ToUpperInvariant(c[n])) n++;
            commun = commun[..n];
        }
        var fin = commun?.LastIndexOf('_') ?? -1;
        return fin < 0 ? "" : commun![..(fin + 1)];
    }

    /// <summary>Le premier « [COLONNE_V2] » d'un texte : un modèle d'édition ou de courriel remplit ce champ par son nom.</summary>
    public static string? ChampDeFusion(string texte, Correspondance correspondance)
    {
        foreach (var (position, mot) in Mots(texte))
            if (position > 0 && texte[position - 1] == '[' && position + mot.Length < texte.Length && texte[position + mot.Length] == ']'
                && correspondance.TableDeColonne.ContainsKey(mot)) return $"[{mot}]";
        return null;
    }
}
