// fix-ok: CS0246 HttpClient mesure par compiler.ps1 -- un projet WPF n'importe pas System.Net.Http d'office.
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using RigV3.Contrats.Sante;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// ============================================================
// LE CLIENT DU SERVEUR V3 (lot 1 du plan de reconstruction, 2026-11-20).
//
// L'ecran sait d'ou viennent ses donnees par UNE variable d'environnement :
//   - RIGV3_SERVEUR absente (cas d'aujourd'hui) : ClientServeur.Actif vaut null
//     et l'ecran garde ses donnees de demonstration (Metier/JeuDemo.cs) ; rien
//     ne change, aucune connexion n'est tentee ;
//   - RIGV3_SERVEUR=http://serveur:5080 : Actif appelle ce serveur (Serveur/).
//
// Le geste dans un pont d'ecran (Pont/EcranX.cs) :
//     if (ClientServeur.Actif is { } serveur)
//         return await serveur.LireAsync<ListeComptes>(RoutesComptes.Liste);
//     return JeuDemo.Comptes;
//
// Les types echanges viennent de Contrats/ (reference aussi par le serveur) ;
// le JSON suit les memes regles que le serveur et que le pont de la page
// (JsonSerializerDefaults.Web : camelCase a l'aller, sans casse au retour).
// Ce fichier ne depend que de Contrats/ : le banc tests/ServeurCheck le
// compile seul, contre le vrai serveur demarre en memoire.
// ============================================================

/// <summary>Une reponse du serveur en echec : le verbe, la route, le code HTTP et le debut du corps.</summary>
public sealed class ErreurServeur(string message, int codeHttp, string? corps = null, string? suivi = null) : Exception(message)
{
    public int CodeHttp { get; } = codeHttp;

    /// <summary>Le corps entier de la reponse en echec (souvent un motif en JSON, ex. RefusGreffe) ; null sans corps.
    /// Un ecran y lit le motif du serveur au lieu de recopier sa regle (Pont/EcranReglages.cs, 21/11).</summary>
    public string? Corps { get; } = corps;

    /// <summary>L'identifiant de suivi du parcours (en-tete X-Rig-Suivi, SOC-017) : l'erreur de l'ecran qui suit s'y
    /// rattache, et l'assistance d'Amitel retrouve les deux par lui ; null si le serveur n'en a pas rendu.</summary>
    public string? Suivi { get; } = suivi;
}

public sealed class ClientServeur
{
    /// <summary>La variable d'environnement qui branche l'ecran sur le serveur.</summary>
    public const string Variable = "RIGV3_SERVEUR";

    /// <summary>Developpement et recette : le compte a ouvrir A LA PLACE de la session Windows,
    /// le pendant du parametre « utilisateur= » de la V2. Envoye dans l'en-tete
    /// <see cref="RoutesIdentite.EnTeteCompte"/> ; un serveur de production l'ignore (SOC-001 CA07).</summary>
    public const string VariableCompte = "RIGV3_COMPTE";

    private static readonly Lazy<ClientServeur?> Courant =
        new(() => Depuis(Environment.GetEnvironmentVariable(Variable)));

    /// <summary>Le serveur de cette session, lu une fois dans <see cref="Variable"/> ;
    /// null quand elle n'est pas posee : l'ecran reste sur ses donnees de demonstration.</summary>
    public static ClientServeur? Actif => Courant.Value;

    /// <summary>
    /// Le client d'une adresse : null si elle est vide (pas de serveur). Une adresse
    /// posee mais illisible est une erreur de configuration, pas un retour discret
    /// aux donnees de demonstration : elle leve, en citant la variable.
    /// </summary>
    public static ClientServeur? Depuis(string? adresse)
    {
        if (string.IsNullOrWhiteSpace(adresse)) return null;
        if (!Uri.TryCreate(adresse.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException(
                $"{Variable} = « {adresse} » : adresse illisible. Attendu : http(s)://serveur:port (ex. http://127.0.0.1:5080).");
        return new ClientServeur(uri);
    }

    /// <summary>Les regles JSON du serveur (ASP.NET Core) et de Repartiteur.Json.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient Http;

    /// <summary>Un agent attend devant son ecran : au-dela, mieux vaut un message qu'un sablier.</summary>
    public static readonly TimeSpan DelaiCourant = TimeSpan.FromSeconds(30);

    /// <summary>
    /// L'attente d'un geste sur <paramref name="lignes"/> lignes : <see cref="DelaiCourant"/>, plus 2 s par ligne, 10 min au plus. Le travail
    /// du serveur grandit avec le lot, dans une seule transaction. Regle decidee par l'utilisateur le 28/12/2026 (conv-3092).
    /// fix-ok: cause mesuree (lot 37 du plan-9ec7f16d, 24/12/2026) -- 149 contestations de creances s'integrent en 53 s (0,36 s par ligne) ;
    /// le delai fixe disait « Résultat inconnu » au-dela d'environ 85, alors que tout etait ecrit.
    /// </summary>
    public static TimeSpan DelaiDuGeste(int lignes)
        => TimeSpan.FromSeconds(Math.Min(600, DelaiCourant.TotalSeconds + 2 * Math.Max(0, lignes)));

    /// <param name="adresse">Racine du serveur.</param>
    /// <param name="gestionnaire">Transport HTTP ; null = le reseau. Un banc y passe
    /// le serveur en memoire (TestServer).</param>
    public ClientServeur(Uri adresse, HttpMessageHandler? gestionnaire = null)
    {
        // Une racine avec un chemin (http://h/rig) doit finir par « / », sinon
        // « sante » remplacerait « rig » au lieu de s'y ajouter.
        Adresse = adresse.AbsoluteUri.EndsWith('/') ? adresse : new Uri(adresse.AbsoluteUri + "/");
        // SOC-001 : sur le reseau, chaque appel porte la session Windows de l'agent (Kerberos
        // ou NTLM) ; le serveur le reconnait par elle, sans identifiant ni mot de passe.
        Http = gestionnaire is null
            ? new HttpClient(new SocketsHttpHandler { Credentials = CredentialCache.DefaultCredentials })
            : new HttpClient(gestionnaire, disposeHandler: false);
        if (Environment.GetEnvironmentVariable(VariableCompte) is { } compte && !string.IsNullOrWhiteSpace(compte))
            Http.DefaultRequestHeaders.Add(RoutesIdentite.EnTeteCompte, compte.Trim());
        // Le poste de l'agent : RIG v2 ecrit l'auteur d'une demande « POSTE/login » (Demande.cs:608, :618).
        Http.DefaultRequestHeaders.Add(RoutesIdentite.EnTetePoste, Environment.MachineName);
        Http.BaseAddress = Adresse;
        // Le delai se pose appel par appel (EnvoyerPuisLibererAsync) : celui de HttpClient vaudrait pour tous, geste en masse compris.
        Http.Timeout = Timeout.InfiniteTimeSpan;
    }

    /// <summary>Le serveur appele.</summary>
    public Uri Adresse { get; }

    /// <summary>Le fil de l'echange Jarvitel qui fait l'appel en cours ; null hors de <see cref="AuNomDeJarvitel"/>.</summary>
    private static readonly AsyncLocal<string?> FilJarvitelCourant = new();

    /// <summary>Le fil Jarvitel des appels faits ici et dans tout ce qu'ils attendent ; null pour un geste de l'agent.</summary>
    public static string? FilJarvitel => FilJarvitelCourant.Value;

    /// <summary>
    /// Jusqu'au Dispose, chaque appel au serveur fait par ce fil d'execution (et ce qu'il attend) porte l'en-tete
    /// <see cref="RoutesIdentite.EnTeteJarvitel"/> = <paramref name="fil"/> : le serveur ecrit alors « par Jarvitel » a cote de l'agent
    /// au journal des gestes. Seule la porte de Jarvitel (Pont/PorteJarvitel.cs) l'ouvre, avec un fil deja lu par
    /// <see cref="RoutesIdentite.FilJarvitel"/> ; null = aucun en-tete. PAR REQUETE (AsyncLocal), jamais dans les en-tetes communs
    /// du client : un geste que l'agent fait a l'ecran pendant ce temps n'est pas marque. Lot 7 du plan « Jarvitel agit dans RIG ».
    /// </summary>
    public static IDisposable AuNomDeJarvitel(string? fil)
    {
        var avant = FilJarvitelCourant.Value;
        FilJarvitelCourant.Value = fil;
        return new Retour(() => FilJarvitelCourant.Value = avant);
    }

    private sealed class Retour(Action retour) : IDisposable
    {
        public void Dispose() => retour();
    }

    /// <summary>GET <paramref name="route"/> ; leve <see cref="ErreurServeur"/> sur un code d'echec.</summary>
    public async Task<T> LireAsync<T>(string route, CancellationToken ct = default)
    {
        using var reponse = await AppelerAsync(HttpMethod.Get, route, null, ct);
        return await Lire<T>(reponse, "GET", route, ct);
    }

    /// <summary>POST <paramref name="route"/> avec <paramref name="demande"/> en JSON ;
    /// leve <see cref="ErreurServeur"/> sur un code d'echec. <paramref name="delai"/> : l'attente de cet appel (<see cref="DelaiDuGeste"/>
    /// pour un geste sur plusieurs lignes) ; null : <see cref="DelaiCourant"/>.</summary>
    public async Task<TReponse> EnvoyerAsync<TDemande, TReponse>(string route, TDemande demande, CancellationToken ct = default, TimeSpan? delai = null)
    {
        using var reponse = await AppelerAsync(HttpMethod.Post, route, JsonContent.Create(demande, options: Json), ct, delai);
        return await Lire<TReponse>(reponse, "POST", route, ct);
    }

    /// <summary>PUT <paramref name="route"/> avec <paramref name="demande"/> en JSON (une ressource remplacee, ex. un
    /// reglage du greffe) ; leve <see cref="ErreurServeur"/> sur un code d'echec.</summary>
    public async Task<TReponse> ModifierAsync<TDemande, TReponse>(string route, TDemande demande, CancellationToken ct = default)
    {
        using var reponse = await AppelerAsync(HttpMethod.Put, route, JsonContent.Create(demande, options: Json), ct);
        return await Lire<TReponse>(reponse, "PUT", route, ct);
    }

    /// <summary>Un appel : la requete, et l'en-tete de Jarvitel quand <see cref="AuNomDeJarvitel"/> est ouvert.</summary>
    private Task<HttpResponseMessage> AppelerAsync(HttpMethod verbe, string route, HttpContent? corps, CancellationToken ct, TimeSpan? delai = null)
    {
        var requete = new HttpRequestMessage(verbe, Relative(route)) { Content = corps };
        if (FilJarvitelCourant.Value is { } fil) requete.Headers.Add(RoutesIdentite.EnTeteJarvitel, fil);
        return EnvoyerPuisLibererAsync(requete, delai ?? DelaiCourant, ct);
    }

    private async Task<HttpResponseMessage> EnvoyerPuisLibererAsync(HttpRequestMessage requete, TimeSpan delai, CancellationToken ct)
    {
        using var borne = CancellationTokenSource.CreateLinkedTokenSource(ct);
        borne.CancelAfter(delai);
        using (requete) return await Http.SendAsync(requete, borne.Token);
    }

    /// <summary>L'etat du serveur et de sa base. Un 503 n'est pas une exception ici :
    /// son corps dit la cause (base non configuree, injoignable), c'est la reponse.</summary>
    public async Task<EtatSante> SanteAsync(CancellationToken ct = default)
    {
        using var reponse = await AppelerAsync(HttpMethod.Get, RoutesSante.Sante, null, ct);
        if (reponse.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable)
            return await reponse.Content.ReadFromJsonAsync<EtatSante>(Json, ct)
                   ?? throw new ErreurServeur($"GET {RoutesSante.Sante} : 503 sans corps", 503);
        return await Lire<EtatSante>(reponse, "GET", RoutesSante.Sante, ct);
    }

    /// <summary>« /sante » sous la racine du serveur, meme si celle-ci a un chemin (http://h/rig/).</summary>
    private static string Relative(string route) => route.TrimStart('/');

    private static async Task<T> Lire<T>(HttpResponseMessage reponse, string verbe, string route, CancellationToken ct)
    {
        if (!reponse.IsSuccessStatusCode)
        {
            var corps = await reponse.Content.ReadAsStringAsync(ct);
            var suivi = reponse.Headers.TryGetValues(RoutesSupervision.EnTeteSuivi, out var valeurs) ? valeurs.FirstOrDefault() : null;
            throw new ErreurServeur(
                $"{verbe} {route} : {(int)reponse.StatusCode} {reponse.ReasonPhrase} {corps[..Math.Min(corps.Length, 300)]}".TrimEnd(),
                (int)reponse.StatusCode, corps.Length == 0 ? null : corps, suivi);
        }
        try
        {
            return await reponse.Content.ReadFromJsonAsync<T>(Json, ct)
                   ?? throw new ErreurServeur($"{verbe} {route} : reponse vide", (int)reponse.StatusCode);
        }
        catch (JsonException e)
        {
            throw new ErreurServeur($"{verbe} {route} : reponse illisible ({e.Message})", (int)reponse.StatusCode);
        }
    }
}
