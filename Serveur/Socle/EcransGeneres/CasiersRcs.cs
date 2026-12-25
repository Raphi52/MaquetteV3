using System.Globalization;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES DEMANDES DE CASIER JUDICIAIRE, pour les ecrans qui en creent ou en corrigent (lot 27 du plan-ed72ac5b, 24/12/2026 ; RCS-011, docs/reconstruction/modele-v3/registre.md § 9).
/// L'etat civil envoye est une identite (<see cref="PersonnesRcs"/>), qui ne change jamais : une demande corrigee en vise une nouvelle, de la meme personne. Une demande se lit avec son nom par
/// <see cref="Vue"/> ; les noms de colonnes ci-dessous sont les siens.
/// </summary>
internal static class CasiersRcs
{
    public const string Vue = "rcs.DemandeCasierNommee";
    private const string Table = "rcs.DemandeCasier";

    /// <summary>Les colonnes de la vue qui sont celles de l'identite ; les autres sont a la demande.</summary>
    private static readonly string[] EtatCivil =
    [
        "Patronyme", "Prenoms", "NomUsage", "DateNaissance", "NaissanceNonControlee", "LieuNaissance", "DepartementNaissance", "ArrondissementNaissance", "PaysNaissance", "Nationalite",
    ];

    /// <summary>Une demande de plus. <paramref name="connue"/> : l'identite de la personne quand le geste la connait (le dirigeant qu'il inscrit) ; null, elle a une personne a elle. Rend son
    /// identifiant.</summary>
    public static async Task<int> CreerAsync(GesteEnCours geste, int? connue, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        var civil = valeurs.Where(v => EtatCivil.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value);
        var identite = connue is { } personne ? await PersonnesRcs.ChangerAsync(geste, personne, civil, ct, courante: false)
            : await PersonnesRcs.CreerAsync(geste, PersonnesRcs.Physique, civil, ct, entreprise: false);
        return await geste.InsererAsync(Table, "Id", new Dictionary<string, object?>(valeurs.Where(v => !civil.ContainsKey(v.Key))) { ["IdIdentite"] = identite }, ct);
    }

    /// <summary>La meme demande, corrigee : <paramref name="valeurs"/> remplacent celles qu'elle a ; son etat civil, s'il change, est une identite de plus.</summary>
    public static async Task CorrigerAsync(GesteEnCours geste, int id, IReadOnlyDictionary<string, object?> valeurs, CancellationToken ct)
    {
        var demande = valeurs.Where(v => !EtatCivil.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value);
        var change = new Dictionary<string, object?>();
        int identite;
        await using (var r = await geste.LireAsync($"SELECT IdIdentite, {string.Join(", ", EtatCivil)} FROM {Vue} WHERE Id = @id", ct, new SqlParameter("@id", id)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidOperationException($"{Table} {id.ToString(CultureInfo.InvariantCulture)} introuvable.");
            identite = r.GetInt32(0);
            foreach (var colonne in EtatCivil.Where(valeurs.ContainsKey))
                if (!Equals(valeurs[colonne], r[colonne] is DBNull ? null : r[colonne])) change[colonne] = valeurs[colonne];
        }
        if (change.Count > 0) demande["IdIdentite"] = await PersonnesRcs.ChangerAsync(geste, identite, change, ct, courante: null);
        await geste.EcrireAsync($"UPDATE {Table} SET {string.Join(", ", demande.Keys.Select(c => $"{c} = @{c}"))} WHERE Id = @id", ct,
            [.. demande.Select(v => new SqlParameter("@" + v.Key, v.Value ?? DBNull.Value)), new SqlParameter("@id", id)]);
    }

    /// <summary>L'identite d'un dirigeant que le geste vient d'inscrire : sa demande de casier est celle de la meme personne.</summary>
    public static Task<int?> DuDirigeantAsync(GesteEnCours geste, int dirigeant, CancellationToken ct) => IdentiteAsync(geste, "rcs.Dirigeant WHERE Id = @i", dirigeant, ct);

    /// <summary>L'identite que declare l'inscrit personne physique d'un dossier.</summary>
    public static Task<int?> DeLInscritAsync(GesteEnCours geste, int dossier, CancellationToken ct) => IdentiteAsync(geste, "rcs.DossierPhysique WHERE IdDossier = @i", dossier, ct);

    private static async Task<int?> IdentiteAsync(GesteEnCours geste, string source, int cle, CancellationToken ct)
    {
        await using var r = await geste.LireAsync($"SELECT IdIdentite FROM {source}", ct, new SqlParameter("@i", cle));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetInt32(0) : null;
    }
}
