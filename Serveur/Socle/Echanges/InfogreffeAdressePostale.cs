using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// L'ADRESSE D'UN DEMANDEUR LUE DANS LE FICHIER POSTAL (lot 12 du plan-9ec7f16d, 23/12/2026), comme RIG v2 dans MEDIA_POSTE : la commune par
/// AdresseStandardisation._VerifierCorrespondanceCPLocalite (:619-648), puis son nom et l'orthographe de la voie par AdresseFormate (AdresseFormate.cs:78-126).
/// Une ville que la premiere recherche ne reconnait pas garde sa graphie : AdresseFormate la retrouve encore si elle ne differe que par les blancs, les signes ou les accents
/// (« LATRONCHE » : LA TRONCHE). Les recherches de secours de RIG v2 (code postal faux, lieu-dit) rendent la ville telle quelle et ne changent donc rien ; toute commune absente
/// du code postal commande est ensuite refusee (AdresseBase.cs:155-168).
/// </summary>
internal static partial class AdresseCommandeInfogreffe
{
    /// <summary>La commune et la voie du fichier postal. <paramref name="Repris"/> faux : la base n'a pas le fichier, la recherche se fait dans ses propres adresses.</summary>
    internal sealed record LecturePostale(bool Repris, string? Ville = null, string Insee = "", string Voie = "");

    /// <param name="paysReconnu">Un code de pays que le referentiel ignore (« RE ») : RIG v2 traite l'adresse comme francaise, sans rapprocher la ville (_GetAdresseLivraison).</param>
    internal static async Task<LecturePostale> FichierPostalAsync(GesteEnCours geste, string codePostal, string ville, bool paysReconnu, string type, string voie, CancellationToken ct)
    {
        var communes = new List<(string Nom, string Insee)>();
        await using (var r = await geste.LireAsync("SELECT Nom, CodeInsee FROM ref.CommunePostale WHERE CodePostal = @cp ORDER BY Nom, CodeInsee", ct, new SqlParameter("@cp", codePostal)))
            while (await r.ReadAsync(ct)) communes.Add((r.GetString(0), r.GetString(1)));
        if (communes.Count == 0)
        {
            await using var r = await geste.LireAsync("SELECT TOP (1) Nom FROM ref.CommunePostale", ct);
            return new LecturePostale(await r.ReadAsync(ct));
        }
        var cherche = paysReconnu ? Ville(ville) : "";
        var mots = cherche.Split(' ');
        var nom = cherche.Length == 0 ? null : communes.Select(c => c.Nom).FirstOrDefault(n => Ville(n) is var v && (v.StartsWith(cherche, StringComparison.Ordinal) || cherche.StartsWith(v, StringComparison.Ordinal)))
                  ?? communes.Select(c => c.Nom).FirstOrDefault(n => Ville(n) is var v && mots.All(m => v.Contains(m, StringComparison.Ordinal)));

        // Le meme nom peut designer deux communes INSEE d'un code postal : la voie dit laquelle ; sans voie reconnue, la premiere.
        var candidates = communes.Where(c => Nettoyer(c.Nom) == Nettoyer(nom ?? ville)).ToList();
        if (candidates.Count == 0) return new LecturePostale(true);
        if (voie.Length > 0)
            foreach (var c in candidates)
            {
                await using var r = await geste.LireAsync("SELECT Nom FROM ref.VoiePostale WHERE CodeInsee = @i AND (TypeVoie = @t OR (@t = '' AND TypeVoie IS NULL)) ORDER BY Id", ct,
                                                          new SqlParameter("@i", c.Insee), new SqlParameter("@t", type));
                while (await r.ReadAsync(ct)) if (Nettoyer(r.GetString(0)) == Nettoyer(voie)) return new LecturePostale(true, c.Nom, c.Insee, r.GetString(0));
            }
        return new LecturePostale(true, candidates[0].Nom, candidates[0].Insee, voie);
    }

    /// <summary>AdresseFormate.nettoie : ni accent, ni signe, ni blanc ; CEDEX ote, « saint » en « st ».</summary>
    private static string Nettoyer(string s)
    {
        var propre = new StringBuilder(" ");
        foreach (var c in s.Replace("Œ", "oe", StringComparison.Ordinal).ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) propre.Append(char.IsAsciiLetterOrDigit(c) || c == '_' ? c : ' ');
        return propre.Append(' ').Replace(" cedex ", " ").Replace(" saint ", " st ").Replace(" sainte ", " ste ").Replace(" ", "").ToString();
    }
}
