using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace RigV3.Reecriture;

/// <summary>
/// LE CODE C# D'UN DOSSIER, lu par Roslyn : ses fichiers, ses symboles (quelle constante est ce nom ?) et leurs emplois. Les bibliothèques
/// NuGet ne sont pas chargées : les noms du dépôt et ceux de .NET suffisent à suivre une chaîne. Les fichiers de la correspondance
/// (Serveur/Import) et de la recopie (Serveur/Recopie), les outils et les bancs ne sont jamais réécrits.
/// </summary>
public sealed class CodeCs
{
    private readonly Dictionary<SyntaxTree, SemanticModel> _modeles = [];
    private readonly Lazy<Dictionary<string, List<IdentifierNameSyntax>>> _emplois;

    public string Racine { get; }

    public CSharpCompilation Compilation { get; }

    /// <summary>Les fichiers que l'outil peut réécrire.</summary>
    public IReadOnlyList<SyntaxTree> Fichiers { get; }

    private CodeCs(string racine, IEnumerable<(string Chemin, SourceText Texte)> sources)
    {
        Racine = racine;
        var options = new CSharpParseOptions(LanguageVersion.Latest, DocumentationMode.None, preprocessorSymbols: ["RIG_SERVEUR", "DEBUG"]);
        var arbres = sources.Select(s => CSharpSyntaxTree.ParseText(s.Texte, options, s.Chemin)).ToList();
        var implicites = CSharpSyntaxTree.ParseText(string.Concat(new[] { "System", "System.IO", "System.Linq", "System.Collections.Generic", "System.Net.Http",
            "System.Threading", "System.Threading.Tasks" }.Select(n => $"global using global::{n};\n")), options, "(usings implicites)");
        var plateforme = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(f => Path.GetFileName(f) is var n && (n.StartsWith("System.", StringComparison.Ordinal) || n is "mscorlib.dll" or "netstandard.dll"))
            .Select(f => MetadataReference.CreateFromFile(f));
        Compilation = CSharpCompilation.Create("code", [.. arbres, implicites], plateforme,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Fichiers = [.. arbres.Where(a => !HorsChamp(Relatif(a)))];
        _emplois = new(() =>
        {
            var emplois = new Dictionary<string, List<IdentifierNameSyntax>>(StringComparer.Ordinal);
            foreach (var n in arbres.SelectMany(a => a.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>()))
                if (emplois.TryGetValue(n.Identifier.ValueText, out var liste)) liste.Add(n);
                else emplois[n.Identifier.ValueText] = [n];
            return emplois;
        });
    }

    /// <summary>Tout le C# du dépôt <paramref name="racine"/> (hors sorties de compilation, web, docs, bancs et outils).</summary>
    public static CodeCs Lire(string racine)
    {
        racine = Path.GetFullPath(racine);
        var chemins = Directory.EnumerateFiles(racine, "*.cs", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
            .Where(f => !Path.GetRelativePath(racine, f).Split('\\', '/').Any(p => p is "bin" or "obj" or "node_modules" or "web" or "docs" or "tests" or "Outils" or ".git"
                                                                                || p.StartsWith("binverif", StringComparison.Ordinal)))
            .Order(StringComparer.OrdinalIgnoreCase);
        return new CodeCs(racine, chemins.Select(f =>
        {
            using var flux = File.OpenRead(f);
            return (f, SourceText.From(flux, Encoding.UTF8, canBeEmbedded: false));
        }));
    }

    /// <summary>Du code donné en texte (le banc) : chemin relatif -> contenu.</summary>
    public static CodeCs De(IReadOnlyDictionary<string, string> fichiers)
        => new(Path.GetFullPath("/depot"), fichiers.Select(f => (Path.GetFullPath(Path.Combine("/depot", f.Key)), SourceText.From(f.Value, Encoding.UTF8))));

    private static bool HorsChamp(string relatif)
        => relatif.StartsWith("Serveur/Recopie/", StringComparison.OrdinalIgnoreCase) || relatif.StartsWith("Serveur/Import/", StringComparison.OrdinalIgnoreCase);

    public string Relatif(SyntaxTree arbre) => Path.GetRelativePath(Racine, arbre.FilePath).Replace('\\', '/');

    public static int Ligne(SyntaxTree arbre, int position) => arbre.GetText().Lines.GetLineFromPosition(position).LineNumber + 1;

    public SemanticModel Modele(SyntaxTree arbre)
        => _modeles.TryGetValue(arbre, out var m) ? m : _modeles[arbre] = Compilation.GetSemanticModel(arbre, ignoreAccessibility: true);

    public ISymbol? Symbole(SyntaxNode noeud)
    {
        var info = Modele(noeud.SyntaxTree).GetSymbolInfo(noeud);
        // Un argument d'un type NuGet inconnu laisse l'appel « sans gagnant » : un seul candidat reste une réponse.
        return info.Symbol ?? (info.CandidateSymbols.Length == 1 ? info.CandidateSymbols[0] : null);
    }

    public ITypeSymbol? Type(ExpressionSyntax e) => Modele(e.SyntaxTree).GetTypeInfo(e).Type;

    private readonly Dictionary<ISymbol, List<IdentifierNameSyntax>> _emploisDe = new(SymbolEqualityComparer.Default);

    /// <summary>Tous les emplois d'un symbole du dépôt, sa déclaration exceptée.</summary>
    public IReadOnlyList<IdentifierNameSyntax> Emplois(ISymbol symbole)
    {
        symbole = symbole.OriginalDefinition;
        if (_emploisDe.TryGetValue(symbole, out var connus)) return connus;
        IEnumerable<IdentifierNameSyntax> memeNom = _emplois.Value.GetValueOrDefault(symbole.Name) ?? [];
        // Où ce nom peut-il désigner ce symbole ? Une variable, dans sa méthode ; un membre privé, dans sa classe. Lier les autres coûterait pour rien.
        if (symbole is ILocalSymbol or IParameterSymbol && symbole.DeclaringSyntaxReferences is [var d, ..])
        {
            var membre = d.GetSyntax().Ancestors().First(n => n is MemberDeclarationSyntax);
            memeNom = memeNom.Where(n => n.SyntaxTree == membre.SyntaxTree && membre.Span.Contains(n.Span));
        }
        else if (symbole.DeclaredAccessibility == Accessibility.Private && symbole.ContainingType is { } type)
        {
            var classes = type.DeclaringSyntaxReferences.Select(x => x.SyntaxTree).ToHashSet();
            memeNom = memeNom.Where(n => classes.Contains(n.SyntaxTree));
        }
        return _emploisDe[symbole] = [.. memeNom.Where(n => SymbolEqualityComparer.Default.Equals(Symbole(n)?.OriginalDefinition, symbole))];
    }
}
