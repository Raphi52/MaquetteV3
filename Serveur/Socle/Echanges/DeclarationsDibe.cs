using System.Net;
using System.Text.Json;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LA DÉCLARATION DE BÉNÉFICIAIRES EFFECTIFS QUE SEUL INFOGREFFE A LUE (DIBE ; RigServiceWeb\BeDibe.cs de RIG v2 ; lot 32 du plan-9ec7f16d). Un dossier dont l'acte « BEN » est déposé mais dont le
/// greffe n'a saisi aucun bénéficiaire : le contrôle d'un signalement demande à Infogreffe si la personne signalée y est déclarée (codes 7 et 9 du rapport, DivergencesBeneficiaires.cs).
/// Une lecture (GET, authentification Digest) : rien n'est envoyé que le SIREN. ÉTEINT tant que <see cref="CleAdresse"/> est vide.
/// </summary>
public sealed class DeclarationsDibe : IDisposable
{
    /// <summary>L'adresse du service, sans le SIREN (BEDIBE_API_URL_PRODUCTION et BEDIBE_API_ENDPOINT_RBE de RIG v2) ; l'identifiant et le mot de passe : des SECRETS, dans le coffre de configuration.</summary>
    public const string CleAdresse = "Echanges:Dibe:Adresse", CleIdentifiant = "Echanges:Dibe:Identifiant", CleMotDePasse = "Echanges:Dibe:MotDePasse";

    private readonly HttpClient http;
    private readonly string adresse;

    private DeclarationsDibe(string adresse, NetworkCredential compte)
    {
        this.adresse = adresse;
        // Digest seulement : jamais le mot de passe en clair, même si le service le demandait.
        http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, Credentials = new CredentialCache { { new Uri(adresse), "Digest", compte } } }) { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    /// <summary>Null : le contrôle n'est pas réglé. Une adresse sans compte, ou en clair hors de ce poste, est refusée au démarrage.</summary>
    public static DeclarationsDibe? Ouvrir(IConfiguration c)
    {
        if (string.IsNullOrWhiteSpace(c[CleAdresse])) return null;
        foreach (var cle in new[] { CleIdentifiant, CleMotDePasse })
            if (string.IsNullOrWhiteSpace(c[cle])) throw new InvalidOperationException($"{CleAdresse} est renseigné : {cle} doit l'être aussi.");
        var adresse = RecuperationInpi.Adresse(CleAdresse, c[CleAdresse]!);
        return new(adresse, new NetworkCredential(c[CleIdentifiant]!.Trim(), c[CleMotDePasse]));
    }

    /// <summary>GetBeneficiaireEffectifInDibeByNomPrenoms : la déclaration du SIREN nomme cette personne. <see cref="InpiInjoignable"/> : on ne sait pas.</summary>
    public async Task<bool> DeclareAsync(string siren, string nom, string prenoms, CancellationToken ct)
    {
        try
        {
            using var reponse = await http.GetAsync($"{adresse}?siren={Uri.EscapeDataString(siren)}", ct);
            if (reponse.StatusCode == HttpStatusCode.NotFound) return false;
            if (!reponse.IsSuccessStatusCode) throw new InpiInjoignable($"Infogreffe refuse la déclaration DIBE ({(int)reponse.StatusCode}).");
            using var doc = JsonDocument.Parse(await reponse.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("beneficiaires", out var liste) || liste.ValueKind != JsonValueKind.Array) return false;
            var (n, p) = (DivergencesBeneficiaires.Comparable(nom), DivergencesBeneficiaires.Comparable(prenoms));
            return liste.EnumerateArray().Any(b =>
            {
                string T(string champ) => b.TryGetProperty(champ, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
                return DivergencesBeneficiaires.MemePersonne(T("nom_patronymique"), T("nom_marital"), T("prenoms"), n, p);
            });
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is TaskCanceledException && !ct.IsCancellationRequested) { throw new InpiInjoignable("La déclaration DIBE d'Infogreffe ne répond pas."); }
    }

    public void Dispose() => http.Dispose();
}
