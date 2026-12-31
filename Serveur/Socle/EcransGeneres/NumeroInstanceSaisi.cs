using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Un NUMERO D'INSTANCE saisi en court, complete comme la recherche de la gestion commerciale de RIG v2 (tag 2026.6.6, #2962 et #2303 :
/// OPE_RECHERCHE_CRITERES_METIERS.cs, _EstRoleAbregeAnneeCourante, _TrouverStructureRole et _FormaterNumeroInstance). « J2 » est le role 2 de la
/// categorie J de l'annee en cours ; la categorie doit etre celle d'un role numerote par le greffe (num.Compteur : structure ALC, un des types de
/// role de Numero.NumeroInstance) ; le chrono prend la taille de SA file (4 chiffres pour les LS, 5 sinon). Un chrono plus long que sa file reste
/// tel quel : le tronquer designerait un autre dossier.
/// </summary>
internal static partial class NumeroInstanceSaisi
{
    /// <summary>Numero.NumeroInstance (RigMetier\Numerotation\Numero.cs:96) : les types de numero qui sont des roles.</summary>
    private static readonly string[] TypesDeRole = ["JRCT", "JRDD", "JRIP", "JRJC", "JRMC", "JRMDE", "JROP", "JRORC", "JRPC", "JRPR", "JRREF"];

    [GeneratedRegex(@"^(\d{4})?([A-Z]{1,2})(\d+)$")]
    private static partial Regex Forme();

    /// <summary>Le numero complet, ou null : une saisie qui n'a pas la forme d'un role, ou une saisie sans annee dont la categorie n'est pas un role du greffe.</summary>
    internal static async Task<string?> CompleterAsync(SqlConnection baseGreffe, string saisie, int anneeEnCours, CancellationToken ct)
    {
        if (Forme().Match(saisie.Trim().ToUpperInvariant()) is not { Success: true } m) return null;
        var (categorie, chrono) = (m.Groups[2].Value, m.Groups[3].Value.TrimStart('0'));
        var annee = m.Groups[1].Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : anneeEnCours;
        // Le numero tape tel quel, s'il existe, prime (Numero.IsNumeroDataInstanceValide) : un role ancien ne suit pas toujours sa file.
        await using (var cmd = new SqlCommand("SELECT TOP (1) 1 FROM pcol.Instance WHERE NumeroRole = @n", baseGreffe))
        {
            cmd.Parameters.AddWithValue("@n", m.Value);
            if (m.Groups[1].Success && await cmd.ExecuteScalarAsync(ct) is not null) return m.Value;
        }
        var taille = await TailleAsync(baseGreffe, categorie, annee, anneeEnCours, ct);
        if (taille is null && !m.Groups[1].Success) return null;
        var chiffres = taille is > 0 ? taille.Value : 5;
        return chrono.Length > chiffres && m.Groups[1].Success ? m.Value
            : annee.ToString("D4", CultureInfo.InvariantCulture) + categorie + (chrono.Length == 0 ? "0" : chrono).PadLeft(chiffres, '0');
    }

    private static async Task<int?> TailleAsync(SqlConnection baseGreffe, string categorie, int annee, int anneeEnCours, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT TOP (1) TailleChrono FROM num.Compteur
            WHERE Structure = 'ALC' AND Lettre = @lettre AND Type IN ({string.Join(", ", TypesDeRole.Select(t => $"'{t}'"))})
            ORDER BY CASE WHEN Annee = @annee THEN 0 WHEN Annee <= @enCours THEN 1 ELSE 2 END, Annee DESC
            """, baseGreffe);
        cmd.Parameters.AddWithValue("@lettre", categorie);
        cmd.Parameters.AddWithValue("@annee", annee);
        cmd.Parameters.AddWithValue("@enCours", anneeEnCours);
        return await cmd.ExecuteScalarAsync(ct) is { } t and not DBNull ? Convert.ToInt32(t, CultureInfo.InvariantCulture) : null;
    }
}
