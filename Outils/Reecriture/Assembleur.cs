using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace RigV3.Reecriture;

/// <summary>Ce qu'une expression C# de texte peut valoir : ses variantes, les chaînes du source qu'elle emploie, et ce qui n'a pas pu être suivi.</summary>
public sealed class Assemblage
{
    public IReadOnlyList<TexteSuivi> Variantes { get; set; } = [];

    /// <summary>Les chaînes du source qui entrent dans ce texte, à travers les constantes, les variables et les listes.</summary>
    public HashSet<SyntaxToken> Jetons { get; } = [];

    /// <summary>Le premier morceau dont la valeur n'est pas connue à la lecture du code ; null si tout l'est.</summary>
    public (SyntaxNode Ou, string Raison)? Inconnu { get; set; }
}

/// <summary>
/// SUIT UN TEXTE À TRAVERS LE C# : « LireAsync(cn, Requete.Replace("/*recherche*/", filtres), ...) » vaut la constante Requete, ses trous
/// remplis par les constantes qu'elle nomme, sa marque remplacée par les filtres ajoutés à la liste. Ne suit que ce que le code montre :
/// littéraux, constantes, champs « static readonly », variables, « a ? b : c », +, +=, Replace, string.Join d'une liste, méthode du dépôt qui
/// rend un texte écrit. Il assemble TOUS les morceaux qu'une variable ou une liste peut recevoir, même ceux d'un « if » : pour rattacher une
/// colonne à sa table, la présence d'un filtre de plus ne change rien. Le reste (paramètre, StringBuilder, appel qui calcule) est
/// <see cref="Assemblage.Inconnu"/> : le SQL n'est alors pas réécrit.
/// </summary>
public sealed class Assembleur(CodeCs code)
{
    private const int VariantesMax = 256;
    private const int ProfondeurMax = 32;

    /// <summary>Ce que valent, pendant qu'on lit une méthode, ses paramètres et la variable en cours d'affectation.</summary>
    private readonly Dictionary<ISymbol, IReadOnlyList<TexteSuivi>> _valeurs = new(SymbolEqualityComparer.Default);

    public Assemblage Assembler(ExpressionSyntax expression)
    {
        var a = new Assemblage();
        a.Variantes = Suivre(expression, a, 0);
        return a;
    }

    private static readonly IReadOnlyList<TexteSuivi> Rien = [TexteSuivi.Vide];

    private static IReadOnlyList<TexteSuivi> Echec(Assemblage a, SyntaxNode ou, string raison)
    {
        a.Inconnu ??= (ou, raison);
        // Les chaînes d'un morceau non suivi sont quand même dans ce texte : elles ne se réécrivent pas ailleurs sans lui.
        a.Jetons.UnionWith(ou.DescendantTokens().Where(EstChaine));
        return Rien;
    }

    public static bool EstChaine(SyntaxToken t) => t.Kind() is SyntaxKind.StringLiteralToken or SyntaxKind.SingleLineRawStringLiteralToken
        or SyntaxKind.MultiLineRawStringLiteralToken or SyntaxKind.InterpolatedStringTextToken;

    private static IReadOnlyList<TexteSuivi> Produit(IReadOnlyList<IReadOnlyList<TexteSuivi>> morceaux, Assemblage a, SyntaxNode ou)
    {
        IEnumerable<List<TexteSuivi>> suites = [[]];
        var nombre = 1;
        foreach (var m in morceaux)
        {
            if ((nombre *= m.Count) > VariantesMax) return Echec(a, ou, $"plus de {VariantesMax} assemblages possibles");
            suites = [.. suites.SelectMany(s => m.Select(x => new List<TexteSuivi>(s) { x }))];
        }
        return [.. suites.Select(TexteSuivi.Joindre)];
    }

    private IReadOnlyList<TexteSuivi> Jeton(SyntaxToken t, Assemblage a)
    {
        a.Jetons.Add(t);
        return [TexteSuivi.DeJeton(t)];
    }

    private IReadOnlyList<TexteSuivi> Suivre(ExpressionSyntax e, Assemblage a, int profondeur)
    {
        if (profondeur > ProfondeurMax) return Echec(a, e, "assemblage trop profond");
        switch (e)
        {
            case ParenthesizedExpressionSyntax p: return Suivre(p.Expression, a, profondeur);
            case PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } n: return Suivre(n.Operand, a, profondeur);
            case LiteralExpressionSyntax l when l.IsKind(SyntaxKind.StringLiteralExpression): return Jeton(l.Token, a);
            case InterpolatedStringExpressionSyntax i:
                return Produit([.. i.Contents.Select(c => c switch
                {
                    InterpolatedStringTextSyntax t => Jeton(t.TextToken, a),
                    InterpolationSyntax trou => Suivre(trou.Expression, a, profondeur + 1),
                    _ => Rien,
                })], a, i);
            case BinaryExpressionSyntax b when b.IsKind(SyntaxKind.AddExpression):
                return Produit([Suivre(b.Left, a, profondeur + 1), Suivre(b.Right, a, profondeur + 1)], a, b);
            case BinaryExpressionSyntax b when b.IsKind(SyntaxKind.CoalesceExpression):
                return [.. Suivre(b.Left, a, profondeur + 1), .. Suivre(b.Right, a, profondeur + 1)];
            case ConditionalExpressionSyntax c: return [.. Suivre(c.WhenTrue, a, profondeur + 1), .. Suivre(c.WhenFalse, a, profondeur + 1)];
            case SwitchExpressionSyntax s:
                return [.. s.Arms.Where(b => b.Expression is not ThrowExpressionSyntax).SelectMany(b => Suivre(b.Expression, a, profondeur + 1))];
            case InvocationExpressionSyntax i: return Appel(i, a, profondeur);
            case IdentifierNameSyntax or MemberAccessExpressionSyntax: return Nomme(e, a, profondeur);
        }
        return Nombre(e) ?? Echec(a, e, $"« {Court(e)} » est calculé à l'exécution");
    }

    /// <summary>Un nombre (un rang de paramètre, un plafond) : sa valeur ne change ni table ni colonne. Il ne se corrige pas.</summary>
    private IReadOnlyList<TexteSuivi>? Nombre(ExpressionSyntax e) => EstNombre(code.Type(e)) ? [TexteSuivi.SansOrigine("1")] : null;

    private static bool EstNombre(ITypeSymbol? t)
        => t?.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64 or SpecialType.System_Int16 or SpecialType.System_Byte or SpecialType.System_UInt32;

    private IReadOnlyList<TexteSuivi> Nomme(ExpressionSyntax e, Assemblage a, int profondeur)
    {
        var symbole = code.Symbole(e);
        if (symbole is not null && _valeurs.TryGetValue(symbole, out var valeurs)) return valeurs;
        switch (symbole)
        {
            case IFieldSymbol { DeclaringSyntaxReferences: [var d, ..] } f when f.IsConst || f is { IsStatic: true, IsReadOnly: true }:
                return d.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: { } v } ? Suivre(v, a, profondeur + 1) : Echec(a, e, $"« {f.Name} » n'a pas de valeur écrite");
            case IFieldSymbol { IsConst: true, ConstantValue: string valeur }: return [TexteSuivi.SansOrigine(valeur)];
            case IPropertySymbol { DeclaringSyntaxReferences: [var d, ..], IsVirtual: false, IsAbstract: false, IsOverride: false } p when d.GetSyntax() is PropertyDeclarationSyntax syntaxe:
                if (e is MemberAccessExpressionSyntax { Expression: { } objet } && !p.IsStatic && Recueil(p) is { } recueil) return Recueillir(recueil, objet, a, profondeur);
                if (syntaxe.ExpressionBody is { } corps) return Suivre(corps.Expression, a, profondeur + 1);
                if (syntaxe.Initializer is { } initiale && p.IsReadOnly && p.IsStatic) return Suivre(initiale.Value, a, profondeur + 1);
                return Echec(a, e, $"« {p.Name} » est calculé");
            case ILocalSymbol { DeclaringSyntaxReferences: [var d, ..] } l:
                return Locale(e, l, d.GetSyntax(), a, profondeur);
            case { } s: return Nombre(e) ?? Echec(a, e, s is IParameterSymbol ? $"« {s.Name} » est un paramètre : sa valeur vient d'ailleurs" : $"« {Court(e)} » est calculé à l'exécution");
            default: return Nombre(e) ?? Echec(a, e, $"« {Court(e)} » n'est pas connu");
        }
    }

    /// <summary>
    /// Une variable : sa valeur de départ, puis ses affectations dans l'ordre du texte. « x = ... » ajoute une forme, « x += ... » complète la
    /// forme en cours, « x = x.Replace(...) » en ajoute une à partir d'elle.
    /// </summary>
    private IReadOnlyList<TexteSuivi> Locale(ExpressionSyntax e, ILocalSymbol l, SyntaxNode declaration, Assemblage a, int profondeur)
    {
        if (EstNombre(l.Type)) return [TexteSuivi.SansOrigine("1")];
        if (declaration is not VariableDeclaratorSyntax { Parent.Parent: LocalDeclarationStatementSyntax } v) return Echec(a, e, $"« {l.Name} » n'est pas une variable affectée en clair");
        var affectations = new List<AssignmentExpressionSyntax>();
        foreach (var emploi in code.Emplois(l))
            if (emploi.Parent is AssignmentExpressionSyntax affectation && affectation.Left == emploi) affectations.Add(affectation);
            else if (emploi.Parent is ArgumentSyntax { RefKindKeyword.RawKind: not 0 } or ArgumentSyntax { Parent: TupleExpressionSyntax { Parent: AssignmentExpressionSyntax } })
                return Echec(a, emploi, $"« {l.Name} » est changée ailleurs");
        IReadOnlyList<TexteSuivi> formes = v.Initializer is { } i ? Suivre(i.Value, a, profondeur + 1) : [];
        var avant = _valeurs.GetValueOrDefault(l);
        foreach (var x in affectations.OrderBy(x => x.SpanStart))
        {
            _valeurs[l] = formes;
            var ajout = Suivre(x.Right, a, profondeur + 1);
            if (x.IsKind(SyntaxKind.AddAssignmentExpression)) formes = Produit([formes, ajout], a, x);
            else if (x.IsKind(SyntaxKind.SimpleAssignmentExpression)) formes = [.. formes, .. ajout];
            else Echec(a, x, $"« {l.Name} » est calculée");
        }
        if (avant is null) _valeurs.Remove(l);
        else _valeurs[l] = avant;
        if (formes.Count > VariantesMax) return Echec(a, e, $"plus de {VariantesMax} assemblages possibles");
        return formes.Count == 0 ? Echec(a, e, $"« {l.Name} » n'a pas de valeur écrite") : formes;
    }

    // ------------------------------------------------------------ Un objet qui recueille des morceaux (FiltresRecherche)

    /// <summary>Un objet à qui on donne des morceaux de SQL (« f.Ajouter(clause, ...) ») et qui les rend joints (« f.EnSuite »).</summary>
    private sealed record Collecteur(IPropertySymbol Rendu, ExpressionSyntax Corps, IFieldSymbol Liste, IReadOnlyList<(IMethodSymbol Methode, IParameterSymbol Morceau, ExpressionSyntax Ajoute)> Ajouts);

    private readonly Dictionary<IPropertySymbol, Collecteur?> _collecteurs = new(SymbolEqualityComparer.Default);

    /// <summary>La propriété joint-elle une liste privée que seules des méthodes de la classe remplissent, chacune d'un de ses paramètres ?</summary>
    private Collecteur? Recueil(IPropertySymbol p)
    {
        if (_collecteurs.TryGetValue(p, out var connu)) return connu;
        _collecteurs[p] = null;
        if (p.DeclaringSyntaxReferences is not [var d] || d.GetSyntax() is not PropertyDeclarationSyntax { ExpressionBody.Expression: { } corps }) return null;
        var liste = corps.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Select(i => i is { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Join" }, ArgumentList.Arguments: [_, var l] }
            ? code.Symbole(l.Expression) as IFieldSymbol : null).FirstOrDefault(f => f is { DeclaredAccessibility: Accessibility.Private, IsReadOnly: true, IsStatic: false });
        if (liste is null) return null;
        var ajouts = new List<(IMethodSymbol, IParameterSymbol, ExpressionSyntax)>();
        foreach (var emploi in code.Emplois(liste))
            switch (emploi.Parent)
            {
                case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add", Parent: InvocationExpressionSyntax { ArgumentList.Arguments: [var ajout] } }:
                    if (emploi.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault() is not { } m || code.Modele(m.SyntaxTree).GetDeclaredSymbol(m) is not { } methode) return null;
                    var morceaux = methode.Parameters.Where(x => ajout.DescendantNodes().OfType<IdentifierNameSyntax>().Any(n => SymbolEqualityComparer.Default.Equals(code.Symbole(n), x))).ToList();
                    // Le paramètre ne sert qu'à cet ajout : le corriger ne change rien d'autre.
                    if (morceaux is not [var seul] || m.DescendantNodes().OfType<IdentifierNameSyntax>().Count(n => SymbolEqualityComparer.Default.Equals(code.Symbole(n), seul)) != 1) return null;
                    ajouts.Add((methode, seul, ajout.Expression));
                    break;
                case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Count" } or ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Join" } } }: break;
                default: return null;
            }
        return _collecteurs[p] = new Collecteur(p, corps, liste, ajouts);
    }

    private IReadOnlyList<TexteSuivi> Recueillir(Collecteur c, ExpressionSyntax objet, Assemblage a, int profondeur)
    {
        var dons = new List<(ExpressionSyntax Argument, (IMethodSymbol Methode, IParameterSymbol Morceau, ExpressionSyntax Ajoute) Ajout)>();
        if (!Dons(objet, c, dons, new HashSet<ISymbol>(SymbolEqualityComparer.Default))) return Echec(a, objet, $"« {Court(objet)} » reçoit des morceaux que le code ne montre pas ici");
        var elements = new List<IReadOnlyList<TexteSuivi>>();
        foreach (var (argument, ajout) in dons)
        {
            var valeur = Suivre(argument, a, profondeur + 1);
            _valeurs[ajout.Morceau] = valeur;
            elements.Add(Suivre(ajout.Ajoute, a, profondeur + 1));
            _valeurs.Remove(ajout.Morceau);
        }
        _elements[c.Liste] = elements;
        var rendu = Suivre(c.Corps, a, profondeur + 1);
        _elements.Remove(c.Liste);
        // « Count == 0 ? "" : ... » : sans morceau, l'objet rend le texte vide ; avec, le texte joint. Les deux formes se valent.
        return dons.Count == 0 ? Rien : [.. rendu.Where(x => x.Texte.Length > 0)];
    }

    private readonly Dictionary<IFieldSymbol, List<IReadOnlyList<TexteSuivi>>> _elements = new(SymbolEqualityComparer.Default);

    /// <summary>
    /// Tous les morceaux donnés à l'objet : dans la méthode où il naît, dans celles qui le reçoivent, et, s'il est un paramètre, chez tous les
    /// appelants. Faux si un chemin échappe (rangé dans un champ, passé à du code inconnu).
    /// </summary>
    private bool Dons(ExpressionSyntax objet, Collecteur c, List<(ExpressionSyntax, (IMethodSymbol, IParameterSymbol, ExpressionSyntax))> dons, HashSet<ISymbol> vus)
    {
        switch (objet)
        {
            case BaseObjectCreationExpressionSyntax { Initializer: null }: return true;
            case PostfixUnaryExpressionSyntax u: return Dons(u.Operand, c, dons, vus);
            case ConditionalExpressionSyntax q: return Dons(q.WhenTrue, c, dons, vus) && Dons(q.WhenFalse, c, dons, vus);
            case InvocationExpressionSyntax appel when code.Symbole(appel) is IMethodSymbol { IsVirtual: false, IsAbstract: false, DeclaringSyntaxReferences: [var d, ..] } m:
                return !vus.Add(m) || Rendus(d.GetSyntax()) is { Count: > 0 } rendus && rendus.All(x => Dons(x, c, dons, vus));
            case IdentifierNameSyntax when code.Symbole(objet) is { } s and (ILocalSymbol or IParameterSymbol):
            {
                if (!vus.Add(s)) return true;
                foreach (var emploi in code.Emplois(s))
                    switch (emploi.Parent)
                    {
                        case MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax appel } m when m.Expression == emploi:
                            if (code.Symbole(appel) is not IMethodSymbol methode) return false;
                            foreach (var ajout in c.Ajouts.Where(x => SymbolEqualityComparer.Default.Equals(x.Methode, methode)))
                                if (Argument(appel, methode, ajout.Morceau) is { } don) dons.Add((don, ajout));
                                else return false;
                            break;
                        case MemberAccessExpressionSyntax m when m.Expression == emploi: break;
                        case ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax appel } argument:
                            if (code.Symbole(appel) is not IMethodSymbol { IsVirtual: false, IsAbstract: false, DeclaringSyntaxReferences.Length: > 0 } recoit
                                || recoit.OriginalDefinition.Parameters.FirstOrDefault(x => Argument(appel, recoit, x) == argument.Expression) is not { } parametre) return false;
                            if (!DonsDe(parametre, c, dons, vus)) return false;
                            break;
                        case ReturnStatementSyntax or ArrowExpressionClauseSyntax or AssignmentExpressionSyntax { Right: BaseObjectCreationExpressionSyntax }: break;
                        default: return false;
                    }
                if (s is ILocalSymbol { DeclaringSyntaxReferences: [var v, ..] })
                    return v.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: { } debut } && Dons(debut, c, dons, vus);
                // Un paramètre : l'objet arrive de chaque appelant.
                return s.ContainingSymbol is IMethodSymbol { IsVirtual: false, IsAbstract: false } sienne && code.Emplois(sienne).All(n =>
                    n.AncestorsAndSelf().TakeWhile(x => x is ExpressionSyntax).OfType<InvocationExpressionSyntax>().FirstOrDefault() is { } appel
                    && Argument(appel, sienne, (IParameterSymbol)s) is { } recu && Dons(recu, c, dons, vus));
            }
            default: return false;
        }
    }

    /// <summary>Les morceaux qu'une méthode ajoute à l'objet qu'elle reçoit (sans remonter à ses appelants : on en vient).</summary>
    private bool DonsDe(IParameterSymbol parametre, Collecteur c, List<(ExpressionSyntax, (IMethodSymbol, IParameterSymbol, ExpressionSyntax))> dons, HashSet<ISymbol> vus)
    {
        if (!vus.Add(parametre)) return true;
        foreach (var emploi in code.Emplois(parametre))
            switch (emploi.Parent)
            {
                case MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax appel } m when m.Expression == emploi:
                    if (code.Symbole(appel) is not IMethodSymbol methode) return false;
                    foreach (var ajout in c.Ajouts.Where(x => SymbolEqualityComparer.Default.Equals(x.Methode, methode)))
                        if (Argument(appel, methode, ajout.Morceau) is { } don) dons.Add((don, ajout));
                        else return false;
                    break;
                case MemberAccessExpressionSyntax m when m.Expression == emploi: break;
                case ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax appel } argument:
                    if (code.Symbole(appel) is not IMethodSymbol { IsVirtual: false, IsAbstract: false, DeclaringSyntaxReferences.Length: > 0 } recoit
                        || recoit.OriginalDefinition.Parameters.FirstOrDefault(x => Argument(appel, recoit, x) == argument.Expression) is not { } suivant
                        || !DonsDe(suivant, c, dons, vus)) return false;
                    break;
                default: return false;
            }
        return true;
    }

    /// <summary>L'argument qu'un appel donne à un paramètre ; null s'il est laissé à sa valeur par défaut.</summary>
    private static ExpressionSyntax? Argument(InvocationExpressionSyntax appel, IMethodSymbol methode, IParameterSymbol parametre)
    {
        var arguments = appel.ArgumentList.Arguments;
        var nomme = arguments.FirstOrDefault(x => x.NameColon?.Name.Identifier.ValueText == parametre.Name);
        if (nomme is not null) return nomme.Expression;
        // « x.M(a) » d'une méthode d'extension : l'objet est le premier paramètre de la déclaration, mais pas du symbole lié.
        return parametre.Ordinal < arguments.Count && arguments[parametre.Ordinal].NameColon is null && methode.Parameters.Length > parametre.Ordinal ? arguments[parametre.Ordinal].Expression : null;
    }

    /// <summary>Les expressions qu'une méthode, une fonction locale ou une propriété rend.</summary>
    private static List<ExpressionSyntax>? Rendus(SyntaxNode declaration)
    {
        var (corps, fleche) = declaration switch
        {
            MethodDeclarationSyntax m => ((SyntaxNode?)m.Body, m.ExpressionBody),
            LocalFunctionStatementSyntax f => (f.Body, f.ExpressionBody),
            _ => (null, null),
        };
        if (fleche is not null) return [fleche.Expression];
        return corps?.DescendantNodes(n => n is not (LambdaExpressionSyntax or LocalFunctionStatementSyntax)).OfType<ReturnStatementSyntax>().Select(x => x.Expression).OfType<ExpressionSyntax>().ToList();
    }

    private IReadOnlyList<TexteSuivi> Appel(InvocationExpressionSyntax i, Assemblage a, int profondeur)
    {
        var arguments = i.ArgumentList.Arguments;
        if (i.Expression is MemberAccessExpressionSyntax m)
        {
            var nom = m.Name.Identifier.ValueText;
            if (nom == "Replace" && arguments.Count is 2 or 3 && EstTexte(m.Expression))
            {
                var marque = Suivre(arguments[0].Expression, new Assemblage(), profondeur + 1);
                if (marque.Count != 1 || marque[0].Texte.Length == 0) return Echec(a, i, $"« {Court(i)} » : ce qui est remplacé n'est pas écrit en clair");
                a.Jetons.UnionWith(arguments[0].DescendantTokens().Where(EstChaine));
                var textes = Suivre(m.Expression, a, profondeur + 1);
                var valeurs = Suivre(arguments[1].Expression, a, profondeur + 1);
                if (textes.Count * valeurs.Count > VariantesMax) return Echec(a, i, $"plus de {VariantesMax} assemblages possibles");
                return [.. textes.SelectMany(t => valeurs.Select(v => t.Remplacer(marque[0].Texte, v)))];
            }
            if (nom is "Trim" or "TrimEnd" or "TrimStart" && arguments.Count == 0 && EstTexte(m.Expression)) return Suivre(m.Expression, a, profondeur + 1);
            if (nom == "ToString" && EstNombre(code.Type(m.Expression))) return [TexteSuivi.SansOrigine("1")];
            if (nom == "Join" && arguments.Count == 2 && code.Type(m.Expression)?.SpecialType == SpecialType.System_String)
                return Liste(arguments[0].Expression, arguments[1].Expression, a, profondeur);
            if (nom == "Concat" && code.Type(m.Expression)?.SpecialType == SpecialType.System_String && arguments.All(x => EstTexte(x.Expression)))
                return Produit([.. arguments.Select(x => Suivre(x.Expression, a, profondeur + 1))], a, i);
        }
        return Nombre(i) ?? Methode(i, a, profondeur) ?? Echec(a, i, $"« {Court(i)} » est calculé à l'exécution");
    }

    /// <summary>
    /// Une méthode du dépôt qui rend un texte : ses « return », ses paramètres valant les arguments de l'appel. Un argument sert aussi au reste
    /// de la méthode : il compte pour l'analyse, il ne se corrige pas.
    /// </summary>
    private IReadOnlyList<TexteSuivi>? Methode(InvocationExpressionSyntax i, Assemblage a, int profondeur)
    {
        if (code.Symbole(i) is not IMethodSymbol { ReturnType.SpecialType: SpecialType.System_String, IsVirtual: false, IsAbstract: false, IsOverride: false, DeclaringSyntaxReferences: [var d, ..] } m
            || Rendus(d.GetSyntax()) is not { Count: > 0 } rendus) return null;
        m = m.OriginalDefinition;
        if (m.Parameters.Any(_valeurs.ContainsKey)) return null;
        var donnes = new List<IParameterSymbol>();
        foreach (var p in m.Parameters.Where(p => p.Type.SpecialType == SpecialType.System_String))
        {
            if (Argument(i, m, p) is not { } argument) continue;
            var essai = new Assemblage();
            var valeurs = Suivre(argument, essai, profondeur + 1);
            a.Jetons.UnionWith(essai.Jetons);
            if (essai.Inconnu is not null) continue;
            donnes.Add(p);
            _valeurs[p] = [.. valeurs.Select(v => v.NonModifiable())];
        }
        IReadOnlyList<TexteSuivi> formes = [.. rendus.SelectMany(x => Suivre(x, a, profondeur + 1))];
        foreach (var p in donnes) _valeurs.Remove(p);
        return formes.Count > VariantesMax ? Echec(a, i, $"plus de {VariantesMax} assemblages possibles") : formes;
    }

    private bool EstTexte(ExpressionSyntax e) => code.Type(e)?.SpecialType == SpecialType.System_String;

    // ------------------------------------------------------------ string.Join

    /// <summary>
    /// string.Join(sep, liste) : tous les morceaux que le code met dans la liste, joints. Ils n'y sont pas tous à chaque appel, mais chacun
    /// se rattache de la même façon qu'il soit seul ou non.
    /// </summary>
    private IReadOnlyList<TexteSuivi> Liste(ExpressionSyntax separateur, ExpressionSyntax liste, Assemblage a, int profondeur)
    {
        var sep = Suivre(separateur, a, profondeur + 1);
        if (sep.Count != 1) return Echec(a, separateur, "séparateur calculé");
        if (Elements(liste, a, profondeur) is not { } elements) return Echec(a, liste, $"la liste « {Court(liste)} » n'est pas suivie jusqu'à ses morceaux");
        var morceaux = new List<IReadOnlyList<TexteSuivi>>();
        foreach (var e in elements)
        {
            if (morceaux.Count > 0) morceaux.Add(sep);
            morceaux.Add(e);
        }
        return morceaux.Count == 0 ? Rien : Produit(morceaux, a, liste);
    }

    private List<IReadOnlyList<TexteSuivi>>? Elements(ExpressionSyntax liste, Assemblage a, int profondeur)
    {
        if (Suite(code.Type(liste)) is { } t && EstNombre(t)) return [[TexteSuivi.SansOrigine("1")]];
        switch (liste)
        {
            // valeurs.Select((_, i) => $"@v{i}") : un élément suffit, ils ont tous la même forme.
            case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Select" }, ArgumentList.Arguments: [{ Expression: LambdaExpressionSyntax { ExpressionBody: { } corps } }] }:
                return [Suivre(corps, a, profondeur + 1)];
            case CollectionExpressionSyntax c when c.Elements.All(x => x is ExpressionElementSyntax):
                return [.. c.Elements.Cast<ExpressionElementSyntax>().Select(x => Suivre(x.Expression, a, profondeur + 1))];
            case ImplicitArrayCreationExpressionSyntax t2:
                return [.. t2.Initializer.Expressions.Select(x => Suivre(x, a, profondeur + 1))];
            case ArrayCreationExpressionSyntax { Initializer: { } i }:
                return [.. i.Expressions.Select(x => Suivre(x, a, profondeur + 1))];
            case IdentifierNameSyntax when code.Symbole(liste) is IFieldSymbol champ && _elements.TryGetValue(champ, out var recueillis): return recueillis;
            case IdentifierNameSyntax when code.Symbole(liste) is ILocalSymbol { DeclaringSyntaxReferences: [var d, ..] } l && d.GetSyntax() is VariableDeclaratorSyntax { Initializer.Value: { } valeur }:
            {
                var elements = valeur switch
                {
                    BaseObjectCreationExpressionSyntax { Initializer: null, ArgumentList: null or { Arguments.Count: 0 } } => [],
                    BaseObjectCreationExpressionSyntax { Initializer: { } init } => [.. init.Expressions.Select(x => Suivre(x, a, profondeur + 1))],
                    _ => Elements(valeur, a, profondeur + 1),
                };
                if (elements is null) return null;
                foreach (var emploi in code.Emplois(l))
                    switch (emploi.Parent)
                    {
                        case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add", Parent: InvocationExpressionSyntax { ArgumentList.Arguments: [var ajout] } } m when m.Expression == emploi:
                            elements.Add(Suivre(ajout.Expression, a, profondeur + 1));
                            break;
                        case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Count" or "Any" or "Length" } m when m.Expression == emploi: break;
                        case ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Join" } } }: break;
                        default: return null;
                    }
                return elements;
            }
            default: return null;
        }
    }

    private static ITypeSymbol? Suite(ITypeSymbol? t) => t switch
    {
        IArrayTypeSymbol a => a.ElementType,
        INamedTypeSymbol n when n.TypeArguments.Length == 1 => n.TypeArguments[0],
        _ => null,
    };

    public static string Court(SyntaxNode n)
    {
        var t = string.Join(' ', n.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return t.Length <= 70 ? t : t[..70] + "…";
    }

    // ------------------------------------------------------------ Dans l'autre sens : où finit une chaîne ?

    /// <summary>
    /// Les textes entiers où cette chaîne finit : on remonte de la chaîne à l'expression qui la contient, d'une constante à ses emplois, d'un
    /// « filtres.Add(...) » au Join de la liste. Chaque expression rendue est la plus grande que l'assembleur sait suivre.
    /// </summary>
    public IEnumerable<ExpressionSyntax> Emplois(SyntaxToken chaine)
    {
        var finales = new HashSet<ExpressionSyntax>();
        var vues = new HashSet<SyntaxNode>();
        ExpressionSyntax? depart = chaine.Parent switch
        {
            LiteralExpressionSyntax l => l,
            InterpolatedStringTextSyntax { Parent: InterpolatedStringExpressionSyntax i } => i,
            _ => null,
        };
        if (depart is not null) Monter(depart, finales, vues);
        return finales;
    }

    private void Monter(ExpressionSyntax e, HashSet<ExpressionSyntax> finales, HashSet<SyntaxNode> vues)
    {
        while (true)
        {
            if (!vues.Add(e)) return;
            switch (e.Parent)
            {
                case ParenthesizedExpressionSyntax or PostfixUnaryExpressionSyntax: e = (ExpressionSyntax)e.Parent; continue;
                case InterpolationSyntax { Parent: InterpolatedStringExpressionSyntax i }: e = i; continue;
                case BinaryExpressionSyntax b when b.IsKind(SyntaxKind.AddExpression) || b.IsKind(SyntaxKind.CoalesceExpression): e = b; continue;
                case ConditionalExpressionSyntax c when c.Condition != e: e = c; continue;
                case SwitchExpressionArmSyntax { Parent: SwitchExpressionSyntax s } bras when bras.Expression == e: e = s; continue;
                case MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Replace" or "Trim" or "TrimEnd" or "TrimStart", Parent: InvocationExpressionSyntax appel } m when m.Expression == e && EstTexte(e):
                    e = appel;
                    continue;
                case ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax m } appel }
                    when m.Name.Identifier.ValueText == "Replace" && EstTexte(m.Expression)
                         || m.Name.Identifier.ValueText is "Join" or "Concat" && code.Type(m.Expression)?.SpecialType == SpecialType.System_String:
                    e = appel;
                    continue;
                // Un élément de liste, ou le corps d'un Select, dont le texte est joint.
                case ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add" } m } }
                    when code.Symbole(m.Expression) is ILocalSymbol liste && Jointures(liste) is { Count: > 0 } jointures:
                    foreach (var j in jointures) Monter(j, finales, vues);
                    return;
                // Un morceau donné à un objet qui les joint (« f.Ajouter("...") ») : tous les textes où « f.EnSuite » entre.
                case ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax appel } argument
                    when code.Symbole(appel) is IMethodSymbol donnee && Collecteurs().FirstOrDefault(c => c.Ajouts.Any(x => SymbolEqualityComparer.Default.Equals(x.Methode, donnee)
                                                                                                                 && Argument(appel, donnee, x.Morceau) == argument.Expression)) is { } collecteur:
                    Emplois(collecteur.Rendu, e, finales, vues);
                    return;
                case ReturnStatementSyntax or ArrowExpressionClauseSyntax { Parent: MethodDeclarationSyntax or LocalFunctionStatementSyntax }
                    when e.Ancestors().FirstOrDefault(x => x is MethodDeclarationSyntax or LocalFunctionStatementSyntax or LambdaExpressionSyntax) is { } m and not LambdaExpressionSyntax
                         && code.Modele(m.SyntaxTree).GetDeclaredSymbol(m) is IMethodSymbol { ReturnType.SpecialType: SpecialType.System_String, IsVirtual: false, IsAbstract: false, IsOverride: false } rend:
                    Appels(rend, e, finales, vues);
                    return;
                case ExpressionElementSyntax { Parent: CollectionExpressionSyntax c } when Joint(c) is { } j: e = j; continue;
                case InitializerExpressionSyntax { Parent: ExpressionSyntax t } when Joint(t) is { } j: e = j; continue;
                case LambdaExpressionSyntax { Parent: ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Select" } } select } } when Joint(select) is { } j:
                    e = j;
                    continue;
                case EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax v } when code.Modele(v.SyntaxTree).GetDeclaredSymbol(v) is { } symbole && Suivi(symbole):
                    Emplois(symbole, e, finales, vues);
                    return;
                case AssignmentExpressionSyntax affectation when affectation.Right == e && code.Symbole(affectation.Left) is ILocalSymbol l:
                    Emplois(l, e, finales, vues);
                    return;
                case ArrowExpressionClauseSyntax { Parent: PropertyDeclarationSyntax p } when code.Modele(p.SyntaxTree).GetDeclaredSymbol(p) is { } symbole:
                    Emplois(symbole, e, finales, vues);
                    return;
                default:
                    finales.Add(e);
                    return;
            }
        }
    }

    private List<Collecteur>? _tous;

    /// <summary>Les objets du dépôt qui recueillent des morceaux de texte et les rendent joints.</summary>
    private List<Collecteur> Collecteurs() => _tous ??= [.. code.Fichiers.Where(a => a.GetText().ToString().Contains("string.Join(", StringComparison.Ordinal))
        .SelectMany(a => a.GetRoot().DescendantNodes().OfType<PropertyDeclarationSyntax>()).Where(p => p.ExpressionBody is not null && p.ToString().Contains("string.Join(", StringComparison.Ordinal))
        .Select(p => code.Modele(p.SyntaxTree).GetDeclaredSymbol(p)).OfType<IPropertySymbol>().Select(Recueil).OfType<Collecteur>()];

    private void Appels(IMethodSymbol methode, ExpressionSyntax valeur, HashSet<ExpressionSyntax> finales, HashSet<SyntaxNode> vues)
    {
        var appels = 0;
        foreach (var n in code.Emplois(methode))
        {
            appels++;
            ExpressionSyntax entier = n;
            while (entier.Parent is MemberAccessExpressionSyntax m && m.Name == entier) entier = m;
            // La méthode elle-même passée en argument (« lignes.Select(Forme) ») : son texte finit ailleurs.
            if (entier.Parent is InvocationExpressionSyntax appel && appel.Expression == entier) Monter(appel, finales, vues);
            else finales.Add(entier);
        }
        if (appels == 0) finales.Add(valeur);
    }

    private static bool Suivi(ISymbol s) => s is ILocalSymbol || s is IFieldSymbol f && (f.IsConst || f is { IsStatic: true, IsReadOnly: true });

    private static ExpressionSyntax? Joint(ExpressionSyntax liste)
        => liste.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Join" } } j } ? j : null;

    private List<ExpressionSyntax> Jointures(ILocalSymbol liste)
        => [.. code.Emplois(liste).Select(Joint).OfType<ExpressionSyntax>()];

    private void Emplois(ISymbol symbole, ExpressionSyntax valeur, HashSet<ExpressionSyntax> finales, HashSet<SyntaxNode> vues)
    {
        var emplois = 0;
        foreach (var n in code.Emplois(symbole))
        {
            // La variable qu'on affecte n'est pas une lecture.
            if (n.Parent is AssignmentExpressionSyntax a && a.Left == n) continue;
            emplois++;
            ExpressionSyntax entier = n;
            while (entier.Parent is MemberAccessExpressionSyntax m && m.Name == entier) entier = m;
            Monter(entier, finales, vues);
        }
        // Une constante que rien n'emploie : son texte se lit seul.
        if (emplois == 0) finales.Add(valeur);
    }
}
