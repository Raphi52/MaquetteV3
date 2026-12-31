using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// UN TEXTE PLUS LONG QUE SA COLONNE (lot 11 du plan-30d57fd7, 30/12/2026) : SQL Server refuse l'écriture (erreur 2628) et l'écran répondait « erreur 500 ». Le champ saisi est retrouvé par le début de texte
/// que SQL Server cite, et refusé en clair avec sa limite : rien n'est coupé, rien n'est écrit. Les limites sont celles des colonnes de la base (la voie d'une adresse : rcs.Adresse.NomVoie, 255 caractères).
/// Un texte que l'agent n'a pas saisi reste une erreur du programme : null, l'exception remonte au journal.
/// </summary>
internal static partial class TexteTropLong
{
    internal const int Erreur = 2628;

    // « ... in table 'base.rcs.Adresse', column 'NomVoie'. Truncated value: '...'. », où une apostrophe est doublée.
    [GeneratedRegex("'(?<table>[^']+)'[^']*'(?<colonne>[^']+)'[^']*'(?<debut>.*)'", RegexOptions.Singleline)]
    private static partial Regex Citation();

    /// <summary>Le refus du champ saisi trop long, la transaction déjà annulée ; null si aucun champ saisi ne porte ce texte.</summary>
    internal static async Task<ChampEnErreur?> ChampAsync(SqlConnection baseGreffe, GesteEcran demande, SqlException erreur, CancellationToken ct)
    {
        if (Citation().Match(erreur.Message) is not { Success: true } m || m.Groups["debut"].Value.Replace("''", "'", StringComparison.Ordinal).Trim() is not { Length: > 0 } debut) return null;
        foreach (var (cle, valeur) in demande.Valeurs)
        {
            if (Lire(valeur, debut) is not { } texte) continue;
            await using var cmd = new SqlCommand("SELECT CONVERT(int, COLUMNPROPERTY(OBJECT_ID(@t), @c, 'CharMaxLen'))", baseGreffe);
            cmd.Parameters.AddWithValue("@t", m.Groups["table"].Value);
            cmd.Parameters.AddWithValue("@c", m.Groups["colonne"].Value);
            if (await cmd.ExecuteScalarAsync(ct) is not int limite || texte.Length <= limite) continue;
            return new ChampEnErreur(cle, $"« {texte} » est trop long : {texte.Length} caractères, {limite} au plus.");
        }
        return null;
    }

    /// <summary>Le texte entier qui commence par <paramref name="debut"/>, dans un champ simple ou dans une cellule d'une grille (son JSON) ; null sinon.</summary>
    private static string? Lire(string valeur, string debut)
    {
        if (valeur.TrimStart() is not ['[', ..]) return valeur.Trim() is var simple && simple.StartsWith(debut, StringComparison.OrdinalIgnoreCase) ? simple : null;
        try
        {
            using var grille = System.Text.Json.JsonDocument.Parse(valeur);
            return grille.RootElement.EnumerateArray().Where(l => l.ValueKind == System.Text.Json.JsonValueKind.Object).SelectMany(l => l.EnumerateObject())
                .Where(c => c.Value.ValueKind == System.Text.Json.JsonValueKind.String).Select(c => c.Value.GetString()!.Trim()).FirstOrDefault(c => c.StartsWith(debut, StringComparison.OrdinalIgnoreCase));
        }
        catch (System.Text.Json.JsonException) { return null; } // un texte qui commence par « [ » sans être une grille
    }
}
