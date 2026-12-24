using Microsoft.Data.SqlClient;
using RigV3Desktop;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES ETABLISSEMENTS ET CE QUI S'Y EXERCE, pour les ecrans qui en creent (lot 27 du plan-ed72ac5b, 24/12/2026 ; RCS-010, docs/reconstruction/modele-v3/registre.md § 8). Une activite dit son
/// dossier et, sauf celle de l'inscrit, son etablissement : l'etablissement s'ecrit donc d'abord. Ce qu'un etablissement a (son activite, l'origine de son fonds) se lit par
/// <see cref="Import.Etablissements"/>.
/// </summary>
internal static class EtablissementsRcs
{
    /// <summary>Qui exerce une activite (rcs.Activite.Niveau) : l'inscrit lui-meme, un de ses etablissements, ou une branche de celui-ci.</summary>
    public const string Inscrit = "Inscrit", Etablissement = "Etablissement";

    /// <summary>La condition SQL « l'activite de l'inscrit », celle que son dossier declare (l'objet social d'une societe).</summary>
    public static string DeLInscrit(string alias, string dossier) => $"{alias}.IdDossier = {dossier} AND {alias}.Niveau = N'{Inscrit}'";

    /// <summary>La condition SQL « l'activite de cet etablissement », pour la joindre a lui : une au plus (UX_Activite_Etablissement).</summary>
    public static string DeLEtablissement(string alias, string etablissement) => $"{alias}.IdEtablissement = {etablissement}.Id AND {alias}.Niveau <> N'Branche'";

    /// <summary>Le dossier d'une cible que RIG v2 designe encore par son numero : <paramref name="numero"/> lui-meme, ou le dossier du non-inscrit de ce numero.</summary>
    public static string Dossier(bool nonInscrit, string numero) => nonInscrit ? $"(SELECT ni.Id FROM rcs.Dossier AS ni WHERE ni.NumeroNonInscrit = {numero})" : numero;

    /// <summary>Un code tape hors de sa liste, que la base refuse (FK_Activite_CodeNaf, FK_Activite_NatureActivite, FK_Etablissement_CodeGreffe) : le message en clair ; null s'il y est, ou vide.
    /// Jumeau de <see cref="PersonnesRcs.PaysInconnuAsync"/>.</summary>
    public static Task<string?> NafInconnuAsync(GesteEnCours geste, string? saisi, CancellationToken ct) => InconnuAsync(geste, "CODE_NAF", saisi, "un code NAF de la liste (4711B pour une supérette)", ct);

    public static Task<string?> NatureInconnueAsync(GesteEnCours geste, string? saisie, CancellationToken ct) => InconnuAsync(geste, "NATURE_ACTIVITES", saisie, "une nature d'activité de la liste (un nombre à deux chiffres)", ct);

    public static Task<string?> GreffeInconnuAsync(GesteEnCours geste, string? saisi, CancellationToken ct) => InconnuAsync(geste, "CODE_GREFFE", saisi, "un code greffe de la liste (7501 pour Paris)", ct);

    private static async Task<string?> InconnuAsync(GesteEnCours geste, string liste, string? saisi, string attendu, CancellationToken ct)
        => saisi?.Trim() is { Length: > 0 } code && await DepotsPcV2.ValeurInconnueAsync(geste, ListeDeCodes.Referentiel(liste), code, ct) ? $"« {code} » n'est pas {attendu}." : null;

    /// <summary>Une activite de plus : celle de l'inscrit (<paramref name="etablissement"/> null), ou celle de cet etablissement. Rend son identifiant.</summary>
    public static Task<int> AjouterActiviteAsync(GesteEnCours geste, int dossier, int? etablissement, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
        => geste.InsererAsync("rcs.Activite", "Id", new Dictionary<string, object?>(valeurs)
            { ["IdDossier"] = dossier, ["IdEtablissement"] = etablissement, ["Niveau"] = etablissement is null ? Inscrit : Etablissement }, ct);

    /// <summary>L'activite d'un etablissement ; null s'il n'en a pas a lui (un siege).</summary>
    public static async Task<int?> ActiviteAsync(GesteEnCours geste, int etablissement, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT Id FROM rcs.Activite WHERE IdEtablissement = @e AND Niveau <> N'Branche'", ct, new SqlParameter("@e", etablissement));
        return await r.ReadAsync(ct) ? r.GetInt32(0) : null;
    }
}
