using System.Text;
using System.Text.Json;
using RigV3.RechercheNationale;

namespace RigV3.Serveur.Socle.RechercheNationale;

// ============================================================
// L'INDEX NATIONAL vu du serveur (plan-d1422f81, lot 2, 10/12/2026). Mode d'emploi : docs/recherche-nationale.md.
//
// La requete et la lecture des resultats sont celles du chargement et du banc du lot 1 (AnalyseurIndex.cs, lie au
// projet) : le serveur cherche exactement comme eux. Le filtre des droits (VisibiliteGreffes, lot 4) est pose dans la requete.
// L'index dit aussi quels greffes il porte (GreffesAsync) : les lignes et les colonnes de « qui voit quoi ».
//
// UN INDEX MUET N'EST PAS ZERO RESULTAT : moteur arrete, index absent, reponse en erreur ou trop lente levent
// IndexNationalInjoignable avec la cause, que la route rend en 503.
// ============================================================

/// <summary>L'index national ne repond pas, ou mal (503) : la cause est dans le message.</summary>
public sealed class IndexNationalInjoignable(string message, Exception? interne = null) : Exception(message, interne);

public sealed class IndexNational
{
    /// <summary>Cle de configuration : l'adresse du moteur OpenSearch.</summary>
    public const string CleAdresse = "RechercheNationale:Adresse";

    /// <summary>Le moteur du poste, monte par recherche-nationale.ps1 (publie sur 127.0.0.1 seulement).</summary>
    public const string AdresseParDefaut = "http://127.0.0.1:9200/";

    /// <summary>Au-dela, l'index est tenu pour muet : l'agent attend devant son ecran (index chaud : 10 a 40 ms).</summary>
    public static readonly TimeSpan Delai = TimeSpan.FromSeconds(10);

    // Sans proxy : celui du poste ne sait pas joindre 127.0.0.1 (mesure du lot 1).
    private readonly HttpClient http;

    /// <summary>Lit la configuration ; une adresse illisible arrete le demarrage du serveur.</summary>
    public IndexNational(IConfiguration configuration)
    {
        Adresse = LireAdresse(configuration[CleAdresse]);
        http = new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = Adresse, Timeout = Delai };
    }

    /// <summary>Le moteur interroge.</summary>
    public Uri Adresse { get; }

    /// <summary>L'adresse configuree, ou <see cref="AdresseParDefaut"/> ; leve si elle n'est pas une adresse http(s).</summary>
    public static Uri LireAdresse(string? valeur)
    {
        var texte = string.IsNullOrWhiteSpace(valeur) ? AdresseParDefaut : valeur.Trim();
        if (!Uri.TryCreate(texte, UriKind.Absolute, out var adresse) || adresse.Scheme is not ("http" or "https"))
            throw new InvalidOperationException($"{CleAdresse} vaut « {texte} » : une adresse http(s) du moteur OpenSearch est attendue.");
        return texte.EndsWith('/') ? adresse : new Uri(texte + "/");
    }

    /// <summary>Les <paramref name="taille"/> premieres fiches pour <paramref name="texte"/>, limitees a ce que
    /// <paramref name="visibles"/> laisse voir (filtre pose dans la requete). Leve <see cref="IndexNationalInjoignable"/> si
    /// l'index ne repond pas ou mal.</summary>
    public Task<IReadOnlyList<AnalyseurIndex.Resultat>> ChercherAsync(string texte, int taille,
        IReadOnlyCollection<AnalyseurIndex.Visibilite> visibles, CancellationToken ct)
        => PoserAsync(AnalyseurIndex.Requete(texte, taille, visibles), AnalyseurIndex.Lire, ct);

    /// <summary>Les greffes que l'index porte (son champ « greffe »), dans l'ordre de leur nom : les lignes et les colonnes de
    /// « qui voit quoi » (lot 4). Leve <see cref="IndexNationalInjoignable"/> si l'index ne repond pas ou mal.</summary>
    public Task<IReadOnlyList<string>> GreffesAsync(CancellationToken ct)
        => PoserAsync("""{"size":0,"aggs":{"greffes":{"terms":{"field":"greffe","size":10000}}}}""",
            reponse => (IReadOnlyList<string>)[.. reponse.GetProperty("aggregations").GetProperty("greffes").GetProperty("buckets")
                .EnumerateArray().Select(b => b.GetProperty("key").GetString()!).Order(StringComparer.Ordinal)], ct);

    /// <summary>Pose <paramref name="requete"/> a l'index et lit sa reponse par <paramref name="lire"/> ; un moteur muet, un index
    /// absent ou une reponse illisible levent <see cref="IndexNationalInjoignable"/> avec la cause.</summary>
    private async Task<T> PoserAsync<T>(string requete, Func<JsonElement, T> lire, CancellationToken ct)
    {
        var moteur = $"le moteur de recherche {Adresse}";
        try
        {
            using var reponse = await http.PostAsync($"{AnalyseurIndex.Index}/_search",
                new StringContent(requete, Encoding.UTF8, "application/json"), ct);
            var corps = await reponse.Content.ReadAsStringAsync(ct);
            if (reponse.StatusCode == System.Net.HttpStatusCode.NotFound)
                throw new IndexNationalInjoignable(
                    $"Recherche nationale indisponible : l'index {AnalyseurIndex.Index} n'existe pas sur {moteur} (le charger : recherche-nationale.ps1).");
            if (!reponse.IsSuccessStatusCode)
                throw new IndexNationalInjoignable(
                    $"Recherche nationale indisponible : {moteur} a repondu HTTP {(int)reponse.StatusCode} ({corps[..Math.Min(corps.Length, 300)]}).");
            using var doc = JsonDocument.Parse(corps);
            return lire(doc.RootElement);
        }
        catch (HttpRequestException e)
        {
            throw new IndexNationalInjoignable($"Recherche nationale indisponible : {moteur} est injoignable ({e.Message}).", e);
        }
        catch (TaskCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new IndexNationalInjoignable(
                $"Recherche nationale indisponible : {moteur} n'a pas repondu en {Delai.TotalSeconds:0} s.", e);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException)
        {
            throw new IndexNationalInjoignable($"Recherche nationale indisponible : reponse illisible de {moteur} ({e.Message}).", e);
        }
    }
}
