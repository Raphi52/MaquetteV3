using System.Net;
using System.Text;
using System.Text.Json;
using RigV3.Serveur.Socle.Echanges;

namespace RigV3.Serveur.Socle.Fnig;

/// <summary>
/// LE SERVICE WEB DU FICHIER NATIONAL DES INTERDITS DE GERER. SOURCE (RIG v2) : Outils\AmiDLL\AmiWsFNIG (SERVICE\FnigService.cs, HTTP\FnigHttpRequest.cs).
/// La SEULE classe des echanges judiciaires qui sort sur le reseau : rien ne la cree tant que « Echanges:Fnig:Greffes » et « Echanges:Fnig:Url » sont vides
/// (EchangeFnig). L'adresse est celle de RIG v2 (GRF_URL_FNIG, base commune) ; il n'y a ni mot de passe ni cle, l'agent est nomme dans l'en-tete.
/// </summary>
public sealed class ConnecteurFnig : IConnecteurFnig
{
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseProxy = false,
        RequestHeaderEncodingSelector = (_, _) => Encoding.Latin1,   // le nom de l'agent peut porter un accent
    }) { Timeout = TimeSpan.FromSeconds(60) };

    public async Task<string?> DeclarerAsync(string url, string agent, TypeDemandeFnig type, string? idFnig, string corps, CancellationToken ct)
    {
        var (methode, chemin) = type switch
        {
            TypeDemandeFnig.Ajout => (HttpMethod.Post, ""),
            TypeDemandeFnig.Modification => (HttpMethod.Patch, "/" + idFnig),
            _ => (HttpMethod.Delete, $"/{idFnig}/cancel"),
        };
        using var requete = new HttpRequestMessage(methode, url.TrimEnd('/') + "/api/judgments" + chemin) { Content = new StringContent(corps, Encoding.ASCII, "application/x-www-form-urlencoded") };
        requete.Headers.TryAddWithoutValidation("X-AUTH-USERNAME", agent);
        requete.Headers.TryAddWithoutValidation("Accept", "application/json");
        string texte;
        HttpStatusCode code;
        try
        {
            using var reponse = await Client.SendAsync(requete, ct);
            (code, texte) = (reponse.StatusCode, await reponse.Content.ReadAsStringAsync(ct));
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            throw new InvalidOperationException("Le service du FNIG ne répond pas : " + e.Message);
        }
        if (code is HttpStatusCode.OK or HttpStatusCode.Created)
            return type == TypeDemandeFnig.Ajout ? Champ(texte, "id") ?? throw new InvalidOperationException("Le FNIG a accepté le jugement sans rendre son numéro") : idFnig;
        if (code == HttpStatusCode.NoContent || (code == HttpStatusCode.Accepted && texte.Contains("accepted", StringComparison.OrdinalIgnoreCase)))
            return type == TypeDemandeFnig.Ajout ? throw new InvalidOperationException("Le FNIG a accepté le jugement sans rendre son numéro") : idFnig;
        throw new InvalidOperationException(code switch
        {
            _ when (int)code < 300 && texte.Contains("existe pas", StringComparison.OrdinalIgnoreCase) => "Impossible de trouver le jugement",
            _ when (int)code < 300 && texte.Contains("existe", StringComparison.OrdinalIgnoreCase) => "Le jugement existe déjà",
            HttpStatusCode.BadRequest => Erreurs(texte) is { Length: > 0 } e ? e : "Paramètres de requête incorrects",
            HttpStatusCode.Unauthorized => "Erreur de nom d’utilisateur ou de certificat",
            HttpStatusCode.Forbidden => "Opération interdite",
            HttpStatusCode.NotFound => "Ressource non trouvée",
            HttpStatusCode.NotAcceptable => "Paramètre ‘Accept’ de la requête http invalide",
            HttpStatusCode.InternalServerError => "Erreur interne du serveur",
            _ => Champ(texte, "message") ?? $"Réponse inattendue du FNIG ({(int)code})",
        });
    }

    private static string? Champ(string json, string nom)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                ? doc.RootElement.EnumerateObject().Where(p => p.Name.Equals(nom, StringComparison.OrdinalIgnoreCase)).Select(p => p.Value.ToString()).FirstOrDefault(v => v.Length > 0) : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Les fautes d'un jugement refuse, une par ligne : « champ : message ».</summary>
    private static string Erreurs(string json)
    {
        var lignes = new List<string>();
        void Lire(JsonElement e, string nom)
        {
            if (e.ValueKind == JsonValueKind.Object) foreach (var p in e.EnumerateObject()) Lire(p.Value, p.Name is "errors" or "children" ? nom : p.Name);
            else if (e.ValueKind == JsonValueKind.Array) foreach (var x in e.EnumerateArray()) Lire(x, nom);
            else if (e.ValueKind == JsonValueKind.String) lignes.Add(nom.Length == 0 ? e.GetString()! : $"{nom} : {e.GetString()}");
        }
        try { using var doc = JsonDocument.Parse(json); Lire(doc.RootElement, ""); }
        catch (JsonException) { return json.Trim(); }
        return string.Join("\n", lignes);
    }
}
