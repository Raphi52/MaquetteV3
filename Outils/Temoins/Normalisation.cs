using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace RigV3.Temoins;

/// <summary>
/// CE QUI CHANGE D'UN PASSAGE A L'AUTRE SANS QUE LE SERVEUR AIT CHANGE, et rien d'autre. Les regles (reprises dans temoins.md) :
///  N1. un instant (date ET heure) compris entre le debut et la fin du passage devient « &lt;instant du passage&gt; » : l'heure de l'appel. Une
///      date seule ne se neutralise pas : temoin et rejeu sont du MEME jour (Reference.cs), le jour compte (filtres, retards) et se compare ;
///  N2. le nom des bases du passage et l'adresse de son serveur deviennent leur role (« &lt;base V3&gt; ») ;
///  N3. un document (PDF, archive, autre) devient ce qu'il DIT : le texte de ses pages, les entrees de l'archive ; sinon sa taille et son
///      empreinte. Un PDF porte sa date de fabrication, deux editions identiques n'ont pas les memes octets ;
///  N4. un champ nomme dans cles.json (« neutralises ») avec sa raison : mesure instable entre deux passages du meme code ;
///  N5. une liste nommee dans cles.json (« ordreLibre ») se compare sans son ordre (Comparaison.cs) ; toute autre garde le sien.
/// </summary>
public sealed partial class Normalisation(DateTime debut, IReadOnlyList<(string Texte, string Role)> noms, IReadOnlyList<Cles.Regle> neutralises)
{
    public const string Instant = "<instant du passage>", Neutralise = "<neutralisé>";

    public JsonNode? Reponse(string route, string type, byte[] corps)
    {
        if (corps.Length == 0) return null;
        if (type.Contains("json", StringComparison.OrdinalIgnoreCase)) return Noeud(JsonNode.Parse(corps), route, "");
        if (type.StartsWith("text/", StringComparison.OrdinalIgnoreCase)) return Texte(Encoding.UTF8.GetString(corps));
        return Document(corps);
    }

    private JsonNode? Noeud(JsonNode? n, string route, string champ)
    {
        if (champ.Length > 0 && neutralises.Any(r => r.Champ == champ && Comparaison.RouteConvient(r.Route, route))) return Neutralise;
        switch (n)
        {
            case JsonObject o:
                var objet = new JsonObject();
                foreach (var (nom, valeur) in o) objet[nom] = Noeud(valeur?.DeepClone(), route, champ.Length == 0 ? nom : $"{champ}.{nom}");
                return objet;
            case JsonArray a:
                return new JsonArray([.. a.Select(x => Noeud(x?.DeepClone(), route, champ + "[]"))]);
            case JsonValue v when v.GetValueKind() == JsonValueKind.String:
                var texte = v.GetValue<string>();
                return Octets(texte) is { } octets ? Document(octets) : Texte(texte);
            default:
                return n?.DeepClone();
        }
    }

    private string Texte(string t)
    {
        foreach (var (nom, role) in noms) t = t.Replace(nom, role, StringComparison.OrdinalIgnoreCase);
        return Instants().Replace(t, m => DuPassage(m.Value) ? Instant : m.Value);
    }

    /// <summary>L'heure ecrite tombe-t-elle dans le passage (une minute de marge : une heure a la minute est arrondie) ?</summary>
    private bool DuPassage(string texte)
    {
        var propre = texte.Replace(" à ", " ", StringComparison.Ordinal).Replace(" - ", " ", StringComparison.Ordinal);
        if (!DateTime.TryParse(propre, CultureInfo.GetCultureInfo("fr-FR"), DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeLocal, out var lu)) return false;
        return lu >= debut.ToUniversalTime().AddMinutes(-1) && lu <= DateTime.UtcNow.AddMinutes(1);
    }

    [GeneratedRegex(@"\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}(:\d{2}(\.\d+)?)?(Z|[+-]\d{2}:\d{2})?|\d{2}/\d{2}/\d{4}( à| -)? \d{2}:\d{2}(:\d{2})?", RegexOptions.CultureInvariant)]
    private static partial Regex Instants();

    [GeneratedRegex("^[A-Za-z0-9+/]+={0,2}$", RegexOptions.CultureInvariant)]
    private static partial Regex Base64();

    [GeneratedRegex("^[0-9A-Fa-f]+$", RegexOptions.CultureInvariant)]
    private static partial Regex Empreinte();

    /// <summary>Les octets d'un document ecrit en base 64 dans une reponse JSON ; null pour un texte ordinaire ou une empreinte.</summary>
    private static byte[]? Octets(string texte)
    {
        if (texte.Length < 64 || texte.Length % 4 != 0 || !Base64().IsMatch(texte) || Empreinte().IsMatch(texte)) return null;
        try { return Convert.FromBase64String(texte); }
        catch (FormatException) { return null; }
    }

    private JsonNode Document(byte[] octets)
    {
        if (octets.AsSpan().StartsWith("%PDF"u8))
        {
            try
            {
                using var pdf = PdfDocument.Open(octets);
                return new JsonObject { ["pdf"] = new JsonArray([.. pdf.GetPages().Select(p => (JsonNode)new JsonArray(
                    [.. ContentOrderTextExtractor.GetText(p).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Select(l => (JsonNode)Texte(l))]))]) };
            }
            catch (Exception e) when (e is not OutOfMemoryException) { return Taille("pdf illisible", octets); }
        }
        if (octets.AsSpan().StartsWith("PK"u8))
        {
            try
            {
                using var zip = new ZipArchive(new MemoryStream(octets));
                var entrees = new JsonObject();
                foreach (var e in zip.Entries.Where(e => e.Length > 0 && !e.FullName.StartsWith("docProps/", StringComparison.OrdinalIgnoreCase)).OrderBy(e => e.FullName, StringComparer.Ordinal))
                {
                    using var lu = e.Open();
                    entrees[e.FullName] = Convert.ToHexString(SHA256.HashData(lu));
                }
                return new JsonObject { ["archive"] = entrees };
            }
            catch (InvalidDataException) { return Taille("archive illisible", octets); }
        }
        var texte = Encoding.Latin1.GetString(octets);
        return texte.All(c => c >= ' ' || c is '\r' or '\n' or '\t')
            ? new JsonObject { ["texte"] = new JsonArray([.. texte.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0).Select(l => (JsonNode)Texte(l))]) }
            : Taille("octets", octets);
    }

    private static JsonObject Taille(string quoi, byte[] octets) => new() { [quoi] = octets.Length, ["sha256"] = Convert.ToHexString(SHA256.HashData(octets)) };
}
