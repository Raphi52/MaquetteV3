using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace RigV3.Reecriture;

/// <summary>
/// LE TYPE QUE LE C# ATTEND D'UNE COLONNE RENDUE : « r.GetInt16(2) », « (int)r["NUMERO"] » lèvent à l'exécution (InvalidCastException) si la
/// colonne V3 n'a pas ce type, et « r["X"] is int n » devient faux sans rien dire. Le compilateur ne voit rien : l'outil compare la lecture au
/// type que la migration donne à la colonne. Il suit le SQL jusqu'à la variable qui le lit, dans sa méthode.
/// </summary>
internal sealed class LecturesTypees(CodeCs code)
{
    /// <summary>Le type .NET que SqlClient rend pour un type SQL (« decimal(19,4) » -> Decimal) ; null s'il n'est pas de ceux-là.</summary>
    private static string? TypeNet(string sql) => sql.Split('(')[0] switch
    {
        "int" => "Int32", "smallint" => "Int16", "tinyint" => "Byte", "bigint" => "Int64", "bit" => "Boolean",
        "decimal" or "numeric" or "money" => "Decimal", "float" => "Double", "real" => "Single",
        "date" or "datetime2" or "datetime" => "DateTime", "nvarchar" or "nchar" or "varchar" or "char" => "String",
        "uniqueidentifier" => "Guid", "varbinary" => "Byte[]", _ => null,
    };

    private static readonly HashSet<string> Valeurs = ["Int32", "Int16", "Byte", "Int64", "Boolean", "Decimal", "Double", "Single", "DateTime", "String", "Guid", "Byte[]"];

    private static string? TypeDeLaMethode(string methode) => methode switch
    {
        "GetInt32" => "Int32", "GetInt16" => "Int16", "GetByte" => "Byte", "GetInt64" => "Int64", "GetBoolean" => "Boolean", "GetDecimal" => "Decimal",
        "GetDouble" => "Double", "GetFloat" => "Single", "GetDateTime" => "DateTime", "GetString" => "String", "GetGuid" => "Guid", _ => null,
    };

    /// <summary>La première lecture que le type de la colonne V3 ferait échouer ; null si toutes tiennent.</summary>
    public (SyntaxNode Ou, string Raison)? Faute(ExpressionSyntax sql, ResultatSql r)
    {
        foreach (var n in Lecteurs(sql, []))
        {
            var (colonne, attendu, lecture) = n.Parent switch
            {
                // r.GetInt32(0), r.GetFieldValue<int>(0)
                MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax { ArgumentList.Arguments: [var rang] } appel } m when m.Expression == n
                    => (Rendue(rang.Expression, r), m.Name is GenericNameSyntax { TypeArgumentList.Arguments: [var t] } ? Nom(t) : TypeDeLaMethode(m.Name.Identifier.ValueText), appel),
                // (int)r["X"], r["X"] is int n, r["X"] as string
                ElementAccessExpressionSyntax { ArgumentList.Arguments: [var cle] } e when e.Expression == n => (Rendue(cle.Expression, r), e.Parent switch
                {
                    CastExpressionSyntax c => Nom(c.Type),
                    IsPatternExpressionSyntax { Pattern: DeclarationPatternSyntax p } => Nom(p.Type),
                    IsPatternExpressionSyntax { Pattern: ConstantPatternSyntax { Expression.RawKind: (int)SyntaxKind.TrueLiteralExpression or (int)SyntaxKind.FalseLiteralExpression } } => "Boolean",
                    BinaryExpressionSyntax { RawKind: (int)SyntaxKind.IsExpression or (int)SyntaxKind.AsExpression, Right: TypeSyntax t } => Nom(t),
                    _ => null,
                }, e.Parent as ExpressionSyntax),
                _ => ((ColonneRendue?)null, (string?)null, (ExpressionSyntax?)null),
            };
            // « is DBNull », « (object) » : ils ne disent rien du type de la colonne.
            if (colonne is { TypeV3: { } type } && attendu is not null && lecture is not null && TypeNet(type) is { } rendu && rendu != attendu && Valeurs.Contains(attendu))
                return (lecture, $"« {Assembleur.Court(lecture)} » attend {attendu}, la colonne V3 {colonne.ColonneV3} ({type}) rend {rendu}");
        }
        return null;
    }

    private string? Nom(TypeSyntax t) => (code.Modele(t.SyntaxTree).GetTypeInfo(t).Type switch
    {
        INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments: [var v] } => v,
        var x => x,
    }) switch
    {
        IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Byte } => "Byte[]",
        { TypeKind: not TypeKind.Error } x => x.Name,
        _ => null,
    };

    private static ColonneRendue? Rendue(ExpressionSyntax cle, ResultatSql r) => cle is not LiteralExpressionSyntax l ? null
        : l.Token.Value is int rang ? r.Rendues.ElementAtOrDefault(rang)
        : r.Rendues.FirstOrDefault(c => string.Equals(c.Nom, l.Token.ValueText, StringComparison.OrdinalIgnoreCase));

    /// <summary>Les emplois des variables qui lisent ce SQL : « var r = await LireAsync(sql) », ou « var cmd = new SqlCommand(sql) » puis « var r = await cmd... ».</summary>
    private IEnumerable<ExpressionSyntax> Lecteurs(ExpressionSyntax e, HashSet<ISymbol> vues)
    {
        if (e.Ancestors().TakeWhile(n => n is not (StatementSyntax or AnonymousFunctionExpressionSyntax)).OfType<VariableDeclaratorSyntax>().FirstOrDefault() is not { } v
            || code.Modele(v.SyntaxTree).GetDeclaredSymbol(v) is not ILocalSymbol variable || variable.Type.SpecialType == SpecialType.System_String || vues.Count > 3 || vues.Contains(variable)) yield break;
        vues = [.. vues, variable];
        foreach (var n in code.Emplois(variable))
        {
            yield return n;
            foreach (var suivant in Lecteurs(n, vues)) yield return suivant;
        }
    }
}
