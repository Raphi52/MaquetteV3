using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace RigV3.Repetition;

/// <summary>
/// LE TEXTE D'UN DOCUMENT REJOUE, mot a mot contre celui que RIG v2 a produit (lot 25 du plan-30d57fd7, 01/01/2027) : les deux PDF viennent des archives, la mise en page ne compte pas.
/// Les montants se comparent tels quels ; les dates et les numeros, propres au jour du rejeu, seulement par leur forme. Les mots restent hors de Git : ils portent des noms.
/// </summary>
internal static partial class RejouerFormalite
{
    /// <summary>Rend 0 si les deux documents portent les memes mots (ou si RIG v2 n'a plus le sien), sinon 1.</summary>
    private static async Task<int> ComparerTexteAsync(SqlConnection v3, string libelle, string avant, string apres, DateTime jour, TextWriter sortie, Func<List<string>, List<string>, string?>? excuser = null)
    {
        await using var origine = new SqlConnection(Source);
        await origine.OpenAsync();
        var (p, q) = (await FichierGedAsync(origine, "dbo", avant), await FichierGedAsync(v3, "v2", apres));
        if (p is null || q is null)
        {
            sortie.WriteLine($"  TEXTE « {libelle} » : {(p is null ? "RIG v2" : "la V3")} n'a pas ce document dans ses archives");
            return p is null ? 0 : 1;
        }
        if (p is not [(byte)'%', (byte)'P', ..] || q is not [(byte)'%', (byte)'P', ..]) { sortie.WriteLine($"  TEXTE « {libelle} » : pas un PDF, non compare"); return 0; }
        var (mots, neufs) = (MotsDe(p, jour), MotsDe(q, DateTime.Today, jour));
        // Les deux PDF cote a cote, pour les lire : RIGV3_REJEU_DOCUMENTS = un dossier HORS du depot (ils portent des noms).
        if (Environment.GetEnvironmentVariable("RIGV3_REJEU_DOCUMENTS") is { Length: > 0 } dossier)
        {
            await File.WriteAllBytesAsync(Path.Combine(dossier, $"{avant}-v2.pdf"), p);
            await File.WriteAllBytesAsync(Path.Combine(dossier, $"{avant}-v3.pdf"), q);
        }
        var (perdus, ajoutes) = (Retirer(mots, neufs), Retirer(neufs, mots));
        sortie.WriteLine($"  TEXTE « {libelle} » : {avant} : {mots.Count} mots en V2, {neufs.Count} en V3, {perdus.Count} absent(s), {ajoutes.Count} en plus");
        if (perdus.Count > 0) sortie.WriteLine("    absents : " + string.Join(" ", perdus.Take(60)));
        if (ajoutes.Count > 0) sortie.WriteLine("    en plus : " + string.Join(" ", ajoutes.Take(60)));
        if (perdus.Count + ajoutes.Count > 0 && excuser?.Invoke(perdus, ajoutes) is { } raison) { sortie.WriteLine($"  EXCUSE TEXTE « {libelle} » -- {raison}"); return 0; }
        return perdus.Count + ajoutes.Count == 0 ? 0 : 1;
    }

    /// <summary>L'agent du jeu, ou le premier agent actif qui a ce droit : l'administrateur du jeu n'a pas toutes les fonctions du greffe.</summary>
    private static async Task<string> AgentAyantDroitAsync(SqlConnection v3, string compte, string fonction)
    {
        var agents = await LireAsync(v3, "SELECT TOP (1) c.CompteWindows AS n FROM soc.Compte AS c WHERE c.Desactive = 0 AND c.IdService IS NOT NULL AND EXISTS (SELECT 1 FROM soc.Droit AS d WHERE d.IdCompte = c.Id AND d.Fonction = @f) ORDER BY CASE WHEN c.CompteWindows = @c THEN 0 ELSE 1 END, c.Id",
            ("@f", fonction), ("@c", compte));
        return agents.Count == 0 ? compte : T(agents[0], "n");
    }

    private static List<string> MotsDe(byte[] pdf, params DateTime[] jours)
    {
        using var doc = UglyToad.PdfPig.PdfDocument.Open(pdf);
        var texte = string.Join(" ", doc.GetPages().SelectMany(page => page.GetWords())
            .Where(w => !w.Letters.All(l => l.Color?.ToRGBValues() is (1, 1, 1)))   // les cumuls que les maquettes de RIG v2 calculent en blanc sur blanc ne s'impriment pas
            .Select(w => w.Text)).Replace('’', '\'').Replace(' ', ' ').Replace(' ', ' ');
        foreach (var jour in jours)
            texte = texte.Replace(jour.ToString("dddd d MMMM yyyy", Francais), "JOUR", StringComparison.OrdinalIgnoreCase).Replace(jour.ToString("d MMMM yyyy", Francais), "JOUR", StringComparison.OrdinalIgnoreCase)
            .Replace(jour.ToString("dd MMMM yyyy", Francais), "JOUR", StringComparison.OrdinalIgnoreCase);
        return [.. texte.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(m => Montant().IsMatch(m) ? m : ChiffresDuMot().Replace(m, "9"))];
    }

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    private static List<string> Retirer(List<string> mots, List<string> autres)
    {
        var restent = autres.GroupBy(m => m, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        return [.. mots.Where(m => !(restent.TryGetValue(m, out var n) && n > 0 && (restent[m] = n - 1) >= 0))];
    }

    /// <summary>Le fichier archive sous ce numero : une archive ZIP d'un seul fichier, ou le PDF lui-meme.</summary>
    private static async Task<byte[]?> FichierGedAsync(SqlConnection cn, string schema, string numero)
    {
        if (numero.Length == 0) return null;
        await using var cmd = new SqlCommand($"SELECT GDRG_FICHIER, GDRG_FICHIER_PDF FROM {schema}.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n", cn);
        cmd.Parameters.AddWithValue("@n", numero);
        await using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return null;
        if (r.IsDBNull(0)) return r.IsDBNull(1) ? null : (byte[])r[1];
        var fichier = (byte[])r[0];
        if (fichier is not [(byte)'P', (byte)'K', ..]) return fichier;
        using var zip = new ZipArchive(new MemoryStream(fichier), ZipArchiveMode.Read);
        if (zip.Entries.FirstOrDefault(e => e.Length > 0) is not { } entree) return null;
        await using var flux = entree.Open();
        using var copie = new MemoryStream();
        await flux.CopyToAsync(copie);
        return copie.ToArray();
    }

    [GeneratedRegex(@"^-?[\d.]*\d,\d\d€?$")]
    private static partial Regex Montant();

    [GeneratedRegex(@"\d+")]
    private static partial Regex ChiffresDuMot();
}
