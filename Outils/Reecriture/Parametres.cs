using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace RigV3.Reecriture;

/// <summary>
/// LE TYPE DES PARAMÈTRES : « new SqlParameter("@n", SqlDbType.VarChar, 10) » comparé à une colonne devenue nvarchar passe en NVarChar, un
/// DateTime comparé à une datetime2 en DateTime2 (un datetime arrondit au 1/300 s : une égalité ne retomberait plus). Le type ne change que
/// si TOUS les emplois du paramètre, dans la méthode, visent des colonnes neuves ; sinon il est signalé.
/// </summary>
internal sealed class Parametres(CodeCs code)
{
    public (List<Remplacement> Remplacements, List<(SyntaxTree Arbre, int Position, string Note)> ARelire) Adapter(
        IEnumerable<(ExpressionSyntax Ou, List<ResultatSql> Resultats, HashSet<SyntaxToken> Jetons)> textes)
    {
        var remplacements = new List<Remplacement>();
        var notes = new List<(SyntaxTree, int, string)>();
        foreach (var methode in textes.Select(t => (t, Membre: t.Ou.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault())).Where(x => x.Membre is not null).GroupBy(x => x.Membre!))
        {
            var usages = methode.SelectMany(x => x.t.Resultats).SelectMany(r => r.Parametres).ToLookup(u => u.Nom, StringComparer.OrdinalIgnoreCase);
            var reecrits = methode.SelectMany(x => x.t.Jetons).ToHashSet();
            // Les autres SQL de la méthode : un paramètre qu'ils emploient sert aussi à autre chose.
            var autres = methode.Key.DescendantTokens().Where(Assembleur.EstChaine).Where(j => !reecrits.Contains(j)).Select(j => j.ValueText).ToList();
            foreach (var (nom, declare, noeud) in Declares(methode.Key))
            {
                var siens = usages[nom].ToList();
                if (siens.All(u => u.Table is null)) continue;
                var ailleurs = siens.Any(u => u.Table is null) || autres.Any(t => t.Length > nom.Length && Emploie(t, nom));
                if (declare is null)
                {
                    if (siens.Any(u => u is { Egalite: true, Table: { } t } && t.EstDate(u.ColonneV2!)) && EstDate(noeud))
                        notes.Add((noeud.SyntaxTree, noeud.SpanStart, $"{nom} sans type, comparé par égalité à une date V3 : SqlClient l'envoie en datetime (arrondi au 1/300 s) ; le typer en DateTime2"));
                    continue;
                }
                var type = declare.Name.Identifier.ValueText;
                var neuf = type switch
                {
                    "VarChar" when siens.All(u => u.Table is null || u.Table.Neuves.Count == 0 || u.Table.EstTexte(u.ColonneV2!)) => "NVarChar",
                    "DateTime" when siens.All(u => u.Table is null || u.Table.Neuves.Count == 0 || u.Table.EstDate(u.ColonneV2!)) => "DateTime2",
                    _ => null,
                };
                if (neuf is null) continue;
                if (ailleurs) notes.Add((noeud.SyntaxTree, noeud.SpanStart, $"{nom} (SqlDbType.{type}) sert aussi à une colonne restée en V2 : son type est gardé"));
                else remplacements.Add(new Remplacement(declare.SyntaxTree, declare.Name.SpanStart, declare.Name.Span.Length, neuf));
            }
        }
        return (remplacements, notes);
    }

    private static bool Emploie(string texte, string parametre)
    {
        for (var i = texte.IndexOf(parametre, StringComparison.OrdinalIgnoreCase); i >= 0; i = texte.IndexOf(parametre, i + 1, StringComparison.OrdinalIgnoreCase))
            if (i + parametre.Length == texte.Length || !NomsV2.EstLettre(texte[i + parametre.Length])) return true;
        return false;
    }

    /// <summary>Les paramètres créés dans la méthode : leur nom, leur type écrit (null : déduit de la valeur) et leur création.</summary>
    private static IEnumerable<(string Nom, MemberAccessExpressionSyntax? Type, SyntaxNode Ou)> Declares(SyntaxNode methode)
    {
        foreach (var liste in methode.DescendantNodes().OfType<ArgumentListSyntax>())
        {
            if (liste.Arguments.Count < 2 || liste.Arguments[0].Expression is not LiteralExpressionSyntax l || !l.Token.ValueText.StartsWith('@')) continue;
            var creation = liste.Parent switch
            {
                ObjectCreationExpressionSyntax o => o.Type.ToString().EndsWith("SqlParameter", StringComparison.Ordinal),
                ImplicitObjectCreationExpressionSyntax => true,
                InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add" or "AddWithValue" } } => true,
                _ => false,
            };
            if (!creation) continue;
            var type = liste.Arguments[1].Expression as MemberAccessExpressionSyntax;
            yield return (l.Token.ValueText, type?.Expression.ToString().EndsWith("SqlDbType", StringComparison.Ordinal) == true ? type : null, liste.Parent!);
        }
    }

    private bool EstDate(SyntaxNode creation)
    {
        var valeur = creation.DescendantNodes().OfType<ArgumentListSyntax>().First().Arguments[1].Expression;
        return code.Type(valeur) is { } t && (t.SpecialType == SpecialType.System_DateTime
            || t is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments: [{ SpecialType: SpecialType.System_DateTime }] });
    }
}
