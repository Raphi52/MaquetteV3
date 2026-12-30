using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace RigV3.Reecriture;

/// <summary>Ce qu'un appel qui nomme une table V2 devient : les chaînes à changer, ou la raison du refus.</summary>
public sealed record AppelAide(IReadOnlyList<(SyntaxToken Jeton, string Neuf)> Chaines, SyntaxNode? RefuseOu, string? Refus);

/// <summary>
/// LES APPELS QUI NOMMENT UNE TABLE SANS SQL : « geste.InsererAsync("v2.T", "CLE", new Dictionary { ["COL"] = ... }) », « ColonnesAsync(geste,
/// "v2.T") puis .Contains("COL") », « ColonneAsync(geste, "v2.T", "COL") ». L'outil ne tient pas de liste d'aides : il LIT la méthode appelée.
/// Le nom reçu ne doit y servir qu'à nommer une table ou une colonne (un trou de SQL, OBJECT_ID, une autre aide) ; s'il y est comparé,
/// découpé ou cherché dans un dictionnaire qui le connaît sous son nom V2, l'appel est refusé.
/// </summary>
public sealed class Aides(CodeCs code, Correspondance correspondance)
{
    /// <summary>Les fonctions de SQL Server qui prennent un nom de table ou de colonne.</summary>
    private static readonly HashSet<string> DeMetadonnees = new(StringComparer.OrdinalIgnoreCase)
        { "OBJECT_ID", "COL_LENGTH", "COLUMNPROPERTY", "OBJECTPROPERTY", "IDENT_CURRENT", "QUOTENAME" };

    private readonly Dictionary<(ISymbol Methode, int Parametre, string Table), string?> _neutres = new(new Comparateur());

    /// <summary>Les gardes du code (une expression régulière sur le nom de table) qui refuseraient la table neuve : à ouvrir à la main.</summary>
    public Dictionary<(SyntaxTree Arbre, int Position), string> GardesFermees { get; } = [];

    private sealed class Comparateur : IEqualityComparer<(ISymbol Methode, int Parametre, string Table)>
    {
        public bool Equals((ISymbol Methode, int Parametre, string Table) a, (ISymbol Methode, int Parametre, string Table) b)
            => a.Parametre == b.Parametre && a.Table == b.Table && SymbolEqualityComparer.Default.Equals(a.Methode, b.Methode);

        public int GetHashCode((ISymbol Methode, int Parametre, string Table) x) => HashCode.Combine(SymbolEqualityComparer.Default.GetHashCode(x.Methode), x.Parametre, x.Table);
    }

    private sealed class Refuse(SyntaxNode ou, string raison) : Exception(raison)
    {
        public SyntaxNode Ou { get; } = ou;
    }

    /// <param name="nom">L'expression qui vaut « v2.TABLE ».</param>
    public AppelAide Analyser(ExpressionSyntax nom, SyntaxToken jeton, TableVisee table)
    {
        var chaines = new List<(SyntaxToken, string)> { (jeton, table.Cible) };
        try
        {
            if (nom is not LiteralExpressionSyntax) throw new Refuse(nom, $"« v2.{table.V2} » passe par une constante ou une variable");
            if (nom.Parent is not ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax appel } argument)
                throw new Refuse(nom, $"« v2.{table.V2} » est rangée en donnée (liste, dictionnaire, comparaison)");
            var (methode, parametre) = Vise(appel, argument);
            if (Neutre(methode, parametre, table) is { } raison) throw new Refuse(appel, raison);
            // Un autre argument (« "R_NATUREDILI" ») peut y servir de préfixe : « {prefixe}_VALEUR » n'existe plus dans la table V3, et un contrôle qui
            // « ne refuse rien quand la colonne manque » deviendrait muet.
            if (methode.OriginalDefinition.Parameters.Where(p => p.Type.SpecialType == SpecialType.System_String && p.Ordinal != parametre.Ordinal).Select(p => Fabrique(methode, p)).FirstOrDefault(x => x is not null) is { } nomFait)
                throw new Refuse(appel, $"« {methode.Name} » construit un nom par morceaux (« {Assembleur.Court(nomFait)} »)");
            Arguments(appel, methode, argument, table, chaines);
            Rendu(appel, methode, table, chaines);
            return new AppelAide(chaines, null, null);
        }
        catch (Refuse r) { return new AppelAide([], r.Ou, r.Message); }
    }

    private (IMethodSymbol Methode, IParameterSymbol Parametre) Vise(InvocationExpressionSyntax appel, ArgumentSyntax argument)
    {
        if (code.Symbole(appel) is not IMethodSymbol { DeclaringSyntaxReferences.Length: > 0 } m)
            throw new Refuse(appel, $"« {Assembleur.Court(appel.Expression)} » n'est pas une méthode du dépôt que l'outil sait lire");
        return (m, Parametre(m, argument) ?? throw new Refuse(argument, $"« {Assembleur.Court(appel.Expression)} » : argument sans paramètre"));
    }

    private static IParameterSymbol? Parametre(IMethodSymbol m, ArgumentSyntax argument)
    {
        if (argument.NameColon is { } nomme) return m.Parameters.FirstOrDefault(p => p.Name == nomme.Name.Identifier.ValueText);
        var rang = ((ArgumentListSyntax)argument.Parent!).Arguments.IndexOf(argument);
        return rang < m.Parameters.Length ? m.Parameters[rang] : m.Parameters.LastOrDefault() is { IsParams: true } p ? p : null;
    }

    // ------------------------------------------------------------ Les autres arguments : colonnes et valeurs

    private void Arguments(InvocationExpressionSyntax appel, IMethodSymbol methode, ArgumentSyntax deLaTable, TableVisee table, List<(SyntaxToken, string)> chaines)
    {
        var insertion = false;
        var ecrites = new List<string>();
        string? cle = null;
        foreach (var a in appel.ArgumentList.Arguments.Where(a => a != deLaTable))
        {
            var p = Parametre(methode, a) ?? throw new Refuse(a, $"« {Assembleur.Court(appel.Expression)} » : argument sans paramètre");
            if (a.Expression is LiteralExpressionSyntax l && l.IsKind(SyntaxKind.StringLiteralExpression))
            {
                var valeur = l.Token.ValueText;
                if (!DuPerimetre(valeur)) continue;
                Colonne(l, table, chaines);
                if (Neutre(methode, p, table) is { } raison) throw new Refuse(a, raison);
                cle ??= valeur;
            }
            else if (Dictionnaire(a.Expression) is { } origine)
            {
                if (Neutre(methode, p, table) is { } raison) throw new Refuse(a, raison);
                insertion = true;
                ecrites.AddRange(Cles(origine, table, chaines));
                Filtres(a.Expression, origine, table);
            }
            else if (a.Expression is IdentifierNameSyntax id && EstEnsemble(code.Type(id)))
            {
                // La liste des colonnes de la table, lue juste avant : elle doit être celle de CETTE table.
                if (TableDeLEnsemble(id) != table.V2) throw new Refuse(a, $"« {id} » n'est pas la liste des colonnes de v2.{table.V2}");
            }
            else if (a.Expression.DescendantTokens().Where(Assembleur.EstChaine).FirstOrDefault(t => DuPerimetre(t.ValueText)) is { RawKind: not 0 } t)
                throw new Refuse(a, $"« {t.ValueText} » : un nom V2 dans un argument que l'outil ne sait pas lire");
        }
        // Une insertion donne la clé et les colonnes ; une mise à jour (un identifiant de ligne en plus) n'a pas à être complète.
        if (insertion && cle is not null && methode.Name.StartsWith("Inserer", StringComparison.Ordinal))
            foreach (var faute in AnalyseSql.InsertionRefusee(table, ecrites, cleDonnee: true)) throw new Refuse(appel, faute);
    }

    private bool DuPerimetre(string texte)
        => NomsV2.Mots(texte).Any(m => correspondance.Designe(m.Mot))
           || NomsV2.Tables(texte).Any(t => correspondance.Concerne(t.Table));

    private static void Colonne(LiteralExpressionSyntax l, TableVisee table, List<(SyntaxToken, string)> chaines)
    {
        var v2 = l.Token.ValueText;
        chaines.Add((l.Token, table.ColonneV3(v2) ?? throw new Refuse(l, table.SansNom(v2))));
    }

    /// <summary>Le « new Dictionary » (ou la variable) d'où viennent les valeurs, à travers .Where(...).ToDictionary(...) ; null si ce n'en est pas un.</summary>
    private ExpressionSyntax? Dictionnaire(ExpressionSyntax e)
    {
        if (!EstDictionnaire(code.Type(e))) return null;
        while (e is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Where" or "ToDictionary" } m }) e = m.Expression;
        return e;
    }

    /// <summary>« _colonnes[table] = lues » : un dictionnaire ne vide, rempli sous le nom reçu. Rien n'y attend un nom V2.</summary>
    private static bool EstMemoire(ISymbol? s) => s is IFieldSymbol { IsStatic: false, DeclaringSyntaxReferences: [var d, ..] } && d.GetSyntax() is VariableDeclaratorSyntax { Initializer: { } i }
        && !i.DescendantTokens().Any(Assembleur.EstChaine);

    private static bool EstDictionnaire(ITypeSymbol? t) => t is { Name: "Dictionary" or "IDictionary" or "IReadOnlyDictionary" };

    private static bool EstEnsemble(ITypeSymbol? t) => t is { Name: "HashSet" or "ISet" or "IReadOnlySet" or "IReadOnlyCollection" or "List" };

    /// <summary>Les colonnes V2 des clés d'un dictionnaire, chacune à renommer ; refusé si une clé n'est pas écrite en clair.</summary>
    private List<string> Cles(ExpressionSyntax origine, TableVisee table, List<(SyntaxToken, string)> chaines)
    {
        var cles = new List<string>();
        void Ajouter(ExpressionSyntax cle)
        {
            if (cle is not LiteralExpressionSyntax l || !l.IsKind(SyntaxKind.StringLiteralExpression)) throw new Refuse(cle, $"clé « {Assembleur.Court(cle)} » calculée");
            cles.Add(l.Token.ValueText);
            Colonne(l, table, chaines);
        }
        void Initialiser(InitializerExpressionSyntax? i)
        {
            foreach (var e in i?.Expressions ?? [])
                switch (e)
                {
                    case AssignmentExpressionSyntax { Left: ImplicitElementAccessSyntax { ArgumentList.Arguments: [var cle] } }: Ajouter(cle.Expression); break;
                    case InitializerExpressionSyntax { Expressions: [var cle, _] }: Ajouter(cle); break;
                    default: throw new Refuse(e, $"« {Assembleur.Court(e)} » : valeur de dictionnaire non reconnue");
                }
        }
        switch (origine)
        {
            case BaseObjectCreationExpressionSyntax { ArgumentList: null or { Arguments.Count: 0 } } o: Initialiser(o.Initializer); return cles;
            case BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [var comparateur] } o when comparateur.Expression.ToString().StartsWith("StringComparer.", StringComparison.Ordinal):
                Initialiser(o.Initializer);
                return cles;
            case IdentifierNameSyntax id when code.Symbole(id) is ILocalSymbol { DeclaringSyntaxReferences: [var d, ..] } v
                                               && d.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: BaseObjectCreationExpressionSyntax creation }:
                cles.AddRange(Cles(creation, table, chaines));
                foreach (var emploi in code.Emplois(v))
                    switch (emploi.Parent)
                    {
                        case ElementAccessExpressionSyntax { ArgumentList.Arguments: [var cle], Parent: AssignmentExpressionSyntax } x when ((AssignmentExpressionSyntax)x.Parent!).Left == x:
                            Ajouter(cle.Expression);
                            break;
                        case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Count" }: break;
                        case ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax autre } when NommeLaTable(autre, table): break;
                        case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Where" } m when m.Ancestors().OfType<InvocationExpressionSyntax>().Any(x => NommeLaTable(x, table)): break;
                        default: throw new Refuse(emploi, $"« {v.Name} » (valeurs de v2.{table.V2}) sert aussi ailleurs");
                    }
                return cles;
            default: throw new Refuse(origine, $"« {Assembleur.Court(origine)} » : les colonnes écrites ne sont pas en clair ici");
        }
    }

    private static bool NommeLaTable(InvocationExpressionSyntax appel, TableVisee table)
        => appel.ArgumentList.Arguments.Any(a => a.Expression is LiteralExpressionSyntax l && NomsV2.Table(l.Token.ValueText)?.Equals(table.V2, StringComparison.OrdinalIgnoreCase) == true);

    /// <summary>« .Where(v => colonnes.Contains(v.Key)) » : la liste qui filtre doit être celle de la même table.</summary>
    private void Filtres(ExpressionSyntax entier, ExpressionSyntax origine, TableVisee table)
    {
        for (var e = entier; e != origine && e is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax m } i; e = m.Expression)
            foreach (var id in i.ArgumentList.DescendantNodes().OfType<IdentifierNameSyntax>().Where(id => EstEnsemble(code.Type(id))))
                if (TableDeLEnsemble(id) != table.V2) throw new Refuse(id, $"« {id} » n'est pas la liste des colonnes de v2.{table.V2}");
    }

    /// <summary>La table V2 dont cette variable garde la liste des colonnes (« var cols = await ColonnesAsync(geste, "v2.T", ct) ») ; null sinon.</summary>
    private string? TableDeLEnsemble(IdentifierNameSyntax id)
        => code.Symbole(id) is ILocalSymbol { DeclaringSyntaxReferences: [var d, ..] } && d.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: { } v }
           && (v is AwaitExpressionSyntax w ? w.Expression : v) is InvocationExpressionSyntax appel
            ? appel.ArgumentList.Arguments.Select(a => a.Expression).OfType<LiteralExpressionSyntax>().Select(l => NomsV2.Table(l.Token.ValueText)).FirstOrDefault(n => n is not null)
            : null;

    // ------------------------------------------------------------ Ce que l'appel rend

    private void Rendu(InvocationExpressionSyntax appel, IMethodSymbol methode, TableVisee table, List<(SyntaxToken, string)> chaines)
    {
        var type = methode.ReturnType is INamedTypeSymbol { Name: "Task" or "ValueTask" } tache ? tache.TypeArguments.FirstOrDefault() : methode.ReturnType;
        if (type is null || type.SpecialType is SpecialType.System_Void or SpecialType.System_Boolean or SpecialType.System_Int32 or SpecialType.System_Int64
            or SpecialType.System_String or SpecialType.System_Object or SpecialType.System_DateTime or SpecialType.System_Decimal
            || type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T }) return;
        if (!EstEnsemble(type)) throw new Refuse(appel, $"« {methode.Name} » rend un {type.Name} : ses colonnes V2 passent plus loin");
        ExpressionSyntax e = appel;
        while (e.Parent is AwaitExpressionSyntax or ParenthesizedExpressionSyntax) e = (ExpressionSyntax)e.Parent;
        if (e.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax v } && code.Modele(v.SyntaxTree).GetDeclaredSymbol(v) is { } variable)
        {
            foreach (var emploi in code.Emplois(variable)) Ensemble(emploi, table, chaines);
            return;
        }
        Ensemble(e, table, chaines);
    }

    /// <summary>Un emploi de la liste des colonnes d'une table : « .Contains("COL") » change de colonne avec elle, « .Count » reste.</summary>
    private void Ensemble(ExpressionSyntax emploi, TableVisee table, List<(SyntaxToken, string)> chaines)
    {
        switch (emploi.Parent)
        {
            case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Count" } m when m.Expression == emploi: return;
            case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Contains", Parent: InvocationExpressionSyntax { ArgumentList.Arguments: [var a] } contient } m when m.Expression == emploi:
                if (a.Expression is LiteralExpressionSyntax l && l.IsKind(SyntaxKind.StringLiteralExpression)) { Colonne(l, table, chaines); return; }
                // « valeurs.Where(v => cols.Contains(v.Key)) » : les clés de cette table, renommées par l'appel qui les écrit.
                if (a.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Key" }
                    && contient.Ancestors().OfType<InvocationExpressionSyntax>().Any(x => NommeLaTable(x, table))) return;
                break;
            case ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax appel } when NommeLaTable(appel, table): return;
        }
        throw new Refuse(emploi, $"la liste des colonnes de v2.{table.V2} sert à construire un nom (« {Assembleur.Court(emploi.Parent!)} »)");
    }

    // ------------------------------------------------------------ La méthode appelée : le nom n'y sert-il qu'à nommer ?

    private string? Neutre(IMethodSymbol methode, IParameterSymbol parametre, TableVisee table)
    {
        var cle = ((ISymbol)methode.OriginalDefinition, parametre.Ordinal, table.V2);
        if (_neutres.TryGetValue(cle, out var connu)) return connu;
        _neutres[cle] = null;
        return _neutres[cle] = Lire(methode.OriginalDefinition, methode.OriginalDefinition.Parameters[parametre.Ordinal], table);
    }

    private string? Lire(IMethodSymbol methode, IParameterSymbol parametre, TableVisee table)
    {
        if (methode.DeclaringSyntaxReferences is not [var d, ..]) return $"« {methode.Name} » n'est pas dans le dépôt";
        var corps = d.GetSyntax();
        if (methode.IsAbstract || methode.IsVirtual || methode.IsOverride) return $"« {methode.Name} » a plusieurs formes possibles";
        // Un nom V2 de la table écrit dans la méthode elle-même : elle la connaît sous ses noms V2.
        foreach (var t in corps.DescendantTokens().Where(Assembleur.EstChaine))
            if (NomsV2.Mots(t.ValueText).FirstOrDefault(m => correspondance.TableDeColonne.TryGetValue(m.Mot, out var de) && de == table.V2).Mot is { } nom)
                return $"« {methode.Name} » connaît la table sous ses noms V2 ({nom})";
        if (EstDictionnaire(parametre.Type)) return null;
        foreach (var n in corps.DescendantNodes().OfType<IdentifierNameSyntax>().Where(n => n.Identifier.ValueText == parametre.Name
                                                                                          && SymbolEqualityComparer.Default.Equals(code.Symbole(n), parametre)))
            if (Emploi(n, corps, table) is { } raison) return $"« {methode.Name} » {raison}";
        return null;
    }

    /// <summary>L'endroit où la méthode colle ce paramètre à un autre morceau de nom (« {prefixe}_VALEUR », « prefixe + "_ETAT" ») ; null sinon.</summary>
    private SyntaxNode? Fabrique(IMethodSymbol methode, IParameterSymbol parametre, int profondeur = 0)
    {
        foreach (var n in code.Emplois(parametre))
            switch (n.Parent)
            {
                case InterpolationSyntax { Parent: InterpolatedStringExpressionSyntax i } trou when Colle(i, trou): return i;
                case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } b
                    when b.Left == n && b.Right is LiteralExpressionSyntax { Token.ValueText: [var suite, ..] } && NomsV2.EstLettre(suite)
                         || b.Right == n && b.Left is LiteralExpressionSyntax { Token.ValueText: [.., var avant] } && NomsV2.EstLettre(avant): return b;
                case ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax appel } argument
                    when profondeur < 4 && code.Symbole(appel) is IMethodSymbol { DeclaringSyntaxReferences.Length: > 0 } m && Parametre(m, argument) is { } p
                         && Fabrique(m, m.OriginalDefinition.Parameters[p.Ordinal], profondeur + 1) is { } plusLoin: return plusLoin;
            }
        return null;
    }

    /// <summary>Le trou touche-t-il une lettre, avant ou après lui ?</summary>
    private static bool Colle(InterpolatedStringExpressionSyntax i, InterpolationSyntax trou)
    {
        var rang = i.Contents.IndexOf(trou);
        return rang > 0 && i.Contents[rang - 1] is InterpolatedStringTextSyntax { TextToken.ValueText: [.., var avant] } && NomsV2.EstLettre(avant)
               || rang + 1 < i.Contents.Count && i.Contents[rang + 1] is InterpolatedStringTextSyntax { TextToken.ValueText: [var apres, ..] } && NomsV2.EstLettre(apres);
    }

    private string? Emploi(IdentifierNameSyntax n, SyntaxNode corps, TableVisee table)
    {
        switch (n.Parent)
        {
            // Le trou doit être un nom entier : « {colonne}_LIBELLE » en fabriquerait un autre.
            case InterpolationSyntax { Parent: InterpolatedStringExpressionSyntax i } trou: return Colle(i, trou) ? $"construit un nom par morceaux (« {Assembleur.Court(i)} »)" : null;
            case ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax appel } } argument:
            {
                var nom = (appel.Expression as MemberAccessExpressionSyntax)?.Name.Identifier.ValueText;
                if (nom == "IsMatch") return Garde(((MemberAccessExpressionSyntax)appel.Expression).Expression, table);
                if (nom == "AddWithValue") return Parametre(argument, corps);
                if (nom == "Contains" && EstEnsemble(code.Type(((MemberAccessExpressionSyntax)appel.Expression).Expression))) return null;
                if (nom is "TryGetValue" or "ContainsKey" or "GetValueOrDefault") return DansDictionnaire(((MemberAccessExpressionSyntax)appel.Expression).Expression, table);
                if (code.Symbole(appel) is IMethodSymbol { DeclaringSyntaxReferences.Length: > 0 } m && Parametre(m, argument) is { } p) return Neutre(m, p, table);
                return $"passe le nom à « {Assembleur.Court(appel.Expression)} »";
            }
            case ArgumentSyntax { Parent: ArgumentListSyntax { Parent: ObjectCreationExpressionSyntax o } } when o.Type.ToString().EndsWith("Exception", StringComparison.Ordinal): return null;
            case ArgumentSyntax { Parent: ArgumentListSyntax { Parent: BaseObjectCreationExpressionSyntax } } argument: return Parametre(argument, corps);
            // « new Dictionary(valeurs) { [colonneId] = id } » : la colonne reçoit sa valeur sous le nom reçu.
            case ArgumentSyntax { Parent: BracketedArgumentListSyntax { Parent: ImplicitElementAccessSyntax } }: return null;
            case BracketedArgumentListSyntax or ArgumentSyntax { Parent: BracketedArgumentListSyntax { Parent: ElementAccessExpressionSyntax } }:
                return n.Ancestors().OfType<ElementAccessExpressionSyntax>().First() is var acces && EstDictionnaire(code.Type(acces.Expression))
                       && (code.Symbole(acces.Expression) is ILocalSymbol || EstMemoire(code.Symbole(acces.Expression))) ? null : $"cherche une valeur sous ce nom (« {Assembleur.Court(n.Parent.Parent!)} »)";
            case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.EqualsExpression or (int)SyntaxKind.NotEqualsExpression } b when b.Left is LiteralExpressionSyntax || b.Right is LiteralExpressionSyntax:
                return b.ToString().Contains("null", StringComparison.Ordinal) ? null : $"compare le nom (« {Assembleur.Court(b)} »)";
            case IsPatternExpressionSyntax { Pattern: ConstantPatternSyntax or UnaryPatternSyntax } p when p.Pattern.ToString() is "null" or "not null": return null;
            default: return $"emploie le nom d'une façon que l'outil ne sait pas lire (« {Assembleur.Court(n.Parent!)} »)";
        }
    }

    /// <summary>« new SqlParameter("@t", table) » : dans le SQL de la méthode, @t doit nommer un objet (OBJECT_ID(@t)), pas se comparer à une donnée.</summary>
    private static string? Parametre(ArgumentSyntax argument, SyntaxNode corps)
    {
        var arguments = ((ArgumentListSyntax)argument.Parent!).Arguments;
        if (arguments[0].Expression is not LiteralExpressionSyntax l || !l.Token.ValueText.StartsWith('@')) return $"passe le nom à « {Assembleur.Court(argument.Parent.Parent!)} »";
        var parametre = l.Token.ValueText;
        foreach (var t in corps.DescendantTokens().Where(Assembleur.EstChaine).Where(t => t != l.Token && t.ValueText.Contains(parametre, StringComparison.OrdinalIgnoreCase)))
        {
            var jetons = Sql.Analyseur().GetTokenStream(new StringReader(t.ValueText), out _).Where(j => j.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.EndOfFile)).ToList();
            for (var i = 0; i < jetons.Count; i++)
            {
                if (!jetons[i].Text.Equals(parametre, StringComparison.OrdinalIgnoreCase)) continue;
                var ouvrante = i;
                while (ouvrante > 0 && jetons[ouvrante].TokenType != TSqlTokenType.LeftParenthesis) ouvrante--;
                var fonction = ouvrante > 0 ? jetons[ouvrante - 1].Text : "";
                var nomDeColonne = i > 1 && jetons[i - 1].Text == "=" && jetons[i - 2].Text.Equals("name", StringComparison.OrdinalIgnoreCase)
                                   && t.ValueText.Contains("sys.columns", StringComparison.OrdinalIgnoreCase);
                if (!DeMetadonnees.Contains(fonction) && !nomDeColonne) return $"compare le nom à une donnée ({parametre} dans « {Assembleur.Court(t.Parent!)} »)";
            }
        }
        return null;
    }

    /// <summary>« Regle().IsMatch(table) » : une garde de sécurité. Si elle refuserait la table neuve, elle est à ouvrir (le code lèverait).</summary>
    private string? Garde(ExpressionSyntax regle, TableVisee table)
    {
        if (code.Symbole(regle) is not IMethodSymbol { DeclaringSyntaxReferences: [var d, ..] } || d.GetSyntax() is not MethodDeclarationSyntax m
            || m.AttributeLists.SelectMany(a => a.Attributes).FirstOrDefault(a => a.Name.ToString().Contains("GeneratedRegex", StringComparison.Ordinal)) is not { ArgumentList.Arguments: [var motif, ..] }
            || motif.Expression is not LiteralExpressionSyntax l)
            return $"vérifie le nom par « {Assembleur.Court(regle)} », que l'outil ne sait pas lire";
        if (!Regex.IsMatch(table.Cible, l.Token.ValueText) && Regex.IsMatch($"v2.{table.V2}", l.Token.ValueText))
            GardesFermees[(m.SyntaxTree, l.SpanStart)] = $"la garde « {m.Identifier.ValueText} » ({l.Token.ValueText}) laisse passer v2.* mais pas {table.Schema}.* : y ajouter le schéma {table.Schema}";
        return null;
    }

    private string? DansDictionnaire(ExpressionSyntax dictionnaire, TableVisee table)
    {
        if (code.Symbole(dictionnaire) is ISymbol { DeclaringSyntaxReferences: [var d, ..] } s && d.GetSyntax() is VariableDeclaratorSyntax { Initializer: { } i })
            return i.DescendantTokens().Where(Assembleur.EstChaine).Any(t => NomsV2.Table(t.ValueText)?.Equals(table.V2, StringComparison.OrdinalIgnoreCase) == true)
                ? $"cherche « v2.{table.V2} » dans {s.Name}, qui la connaît sous ce nom" : null;
        return $"cherche le nom dans « {Assembleur.Court(dictionnaire)} »";
    }
}
