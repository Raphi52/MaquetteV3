using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>L'INPI a répondu une erreur, ou ne répond pas.</summary>
public sealed class InpiInjoignable(string message, HttpStatusCode? code = null, Exception? cause = null, string? reponse = null) : Exception(message, cause)
{
    public HttpStatusCode? Code { get; } = code;

    /// <summary>Ce que l'INPI a écrit, à garder en base et jamais au journal : il peut citer le déposant.</summary>
    public string? Reponse { get; } = reponse;
}

/// <summary>
/// Un des six flux de l'API du guichet unique. Les adresses connues sont celles citées par RIG v2 (InpiForma.ApiRest.cs, et les identifiants
/// « api/…_validation_requests/{id} » de ses accusés) ; celles qu'il ne lit que dans sa table de paramètres restent à renseigner.
/// </summary>
internal sealed record FluxInpi(string Code, string Statut, string Racine, string? Pieces, string? Accuse, string ListeAccuse, string ChampAccuse)
{
    private const string Attente = "VALIDATION_PENDING", Corrige = "AMENDED";

    private static FluxInpi Formalite(string code, string statut) => new(code, statut, "/api/validation_requests", "/api/validation_requests/{0}/formality/attachments",
        "/api/formality_acknowledges_multiple", "validationRequestAcknowledges", "validationRequest");
    private static FluxInpi Acte(string code, string statut) => new(code, statut, "/api/acte_deposit_validation_requests", null, null,
        "acteDepositValidationRequestAcknowledges", "acteDepositValidationRequest");
    private static FluxInpi Comptes(string code, string statut) => new(code, statut, "/api/annual_account_validation_requests", null, null,
        "annualAccountValidationRequestAcknowledges", "annualAccountValidationRequest");

    public static readonly FluxInpi[] Tous =
    [
        Formalite(InpiFormalites.Code, Attente), Formalite(InpiFormalites.Maj, Corrige), Acte(DematActes.Code, Attente), Acte(DematActes.Maj, Corrige),
        Comptes(DematComptesAnnuels.CodeEdi, Attente), Comptes(DematComptesAnnuels.CodeMaj, Corrige)
    ];
}

/// <summary>
/// LE CONNECTEUR DE L'API DE L'INPI (lot 15 du plan-9ec7f16d) : la liste des dépôts d'un greffe page par page, leur contenu et leurs pièces, et
/// l'accusé. RIG v2 : Outils\DLL\RigServiceWeb\InpiForma.ApiRest.cs, InpiDas.ApiRest.cs, InpiDca.ApiRest.cs. Aucune adresse ni aucun
/// identifiant dans le code du dépôt : tout vient de la configuration, et sans greffe actif rien n'est appelé.
/// </summary>
internal sealed class InpiApi(HttpClient http, string adresse, string cheminConnexion, string identifiant, string motDePasse, int parPage, int essais, TimeSpan attente,
    string partenaire = "L'INPI", (string Entete, string Jeton)? fixe = null, string champIdentifiant = "email")
{
    // « fixe » : un partenaire sans connexion, qui lit le jeton dans son propre en-tête (portail des divergences, DivergencesPortail.cs).
    private string? jeton = fixe?.Jeton;

    /// <summary>Toutes les pages : la V2 s'arrête à la première page vide (InpiForma.GetFormalites). Une page déjà vue arrête aussi.</summary>
    public async Task<List<JsonElement>> ListerAsync(FluxInpi flux, string greffe, CancellationToken ct)
    {
        var tous = new List<JsonElement>();
        var vus = new HashSet<int>();
        for (var page = 1; ; page++)
        {
            using var doc = JsonDocument.Parse(await TexteAsync($"{flux.Racine}?partnerCenter.code=G{greffe}&new=true&status={flux.Statut}&page={page}&itemsPerPage={parPage}", ct));
            if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new InpiInjoignable("Liste de l'INPI illisible.");
            var neufs = doc.RootElement.EnumerateArray().Where(e => vus.Add(e.GetProperty("id").GetInt32())).Select(e => e.Clone()).ToList();
            if (neufs.Count == 0) return tous;
            tous.AddRange(neufs);
        }
    }

    public Task<string> TexteAsync(string chemin, CancellationToken ct) => EnvoyerAsync(HttpMethod.Get, chemin, null, async r => await r.Content.ReadAsStringAsync(ct), ct);

    public Task<byte[]> OctetsAsync(string chemin, CancellationToken ct) => EnvoyerAsync(HttpMethod.Get, chemin, null, async r => await r.Content.ReadAsByteArrayAsync(ct), ct);

    /// <summary>Un document et le nom que le partenaire lui donne (Content-Disposition).</summary>
    public Task<(string? Nom, byte[] Octets)> DocumentAsync(string chemin, CancellationToken ct) => EnvoyerAsync(HttpMethod.Get, chemin, null, async r => ((r.Content.Headers.ContentDisposition?.FileNameStar
        ?? r.Content.Headers.ContentDisposition?.FileName)?.Trim('"'), await r.Content.ReadAsByteArrayAsync(ct)), ct);

    /// <summary>L'accusé d'UN dépôt. Un seul envoi : une réponse perdue ne se rejoue pas ici, l'appelant demande d'abord à l'INPI s'il l'a reçu.</summary>
    public async Task AccuserAsync(FluxInpi flux, string chemin, int id, string statut, string cause, CancellationToken ct)
    {
        var corps = new Dictionary<string, object>
        {
            // InpiForma._CreateJsonAcquittement ; la cause ne dépasse pas 5 000 caractères (Bug 17621).
            [flux.ListeAccuse] = new[] { new Dictionary<string, string> { [flux.ChampAccuse] = $"{flux.Racine.TrimStart('/')}/{id}", ["status"] = statut, ["cause"] = cause.Length > 5000 ? cause[..5000] : cause } }
        };
        var reponse = await EnvoyerAsync(HttpMethod.Post, chemin, JsonSerializer.Serialize(corps), async r => await r.Content.ReadAsStringAsync(ct), ct, unSeulEnvoi: true);
        using var doc = JsonDocument.Parse(reponse);
        if (doc.RootElement.TryGetProperty("errors", out var erreurs) && erreurs.ValueKind == JsonValueKind.Array && erreurs.GetArrayLength() > 0)
            throw new InpiInjoignable("Accusé refusé par l'INPI : " + string.Join(" ; ", erreurs.EnumerateArray().Select(e => e.TryGetProperty("message", out var m) ? m.ToString() : e.ToString())));
    }

    /// <summary>L'état d'un dépôt chez l'INPI (« status »).</summary>
    public async Task<string?> StatutAsync(string chemin, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(await TexteAsync(chemin, ct));
        return doc.RootElement.TryGetProperty("status", out var s) ? s.GetString() : null;
    }

    /// <summary>Une validation, un refus (PUT) ou une réclamation (POST). Un seul envoi, comme l'accusé.</summary>
    public Task<string> RepondreAsync(HttpMethod methode, string chemin, string json, CancellationToken ct, string type = "application/json")
        => EnvoyerAsync(methode, chemin, json, async r => await r.Content.ReadAsStringAsync(ct), ct, unSeulEnvoi: true, type);

    private async Task<string> JetonAsync(CancellationToken ct)
    {
        using var r = await http.PostAsJsonAsync(adresse + cheminConnexion, new Dictionary<string, string> { [champIdentifiant] = identifiant, ["password"] = motDePasse }, ct);
        if (!r.IsSuccessStatusCode) throw new InpiInjoignable($"{partenaire} refuse la connexion ({(int)r.StatusCode}).", r.StatusCode);
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
        return doc.RootElement.TryGetProperty("token", out var t) && t.GetString() is { Length: > 0 } jetonRecu ? jetonRecu : throw new InpiInjoignable($"{partenaire} n'a pas rendu de jeton.");
    }

    // Une panne passagère (réseau, 429, 5xx) se réessaie en espaçant ; un jeton refusé se redemande une fois ; tout autre refus s'arrête là.
    private async Task<T> EnvoyerAsync<T>(HttpMethod methode, string chemin, string? corps, Func<HttpResponseMessage, Task<T>> lire, CancellationToken ct, bool unSeulEnvoi = false, string type = "application/json")
    {
        var jetonRenouvele = false;
        for (var essai = 1; ; essai++)
        {
            Exception? cause = null;
            string? reponse = null;
            HttpStatusCode? code = null;
            try
            {
                jeton ??= await JetonAsync(ct);
                using var demande = new HttpRequestMessage(methode, adresse + chemin);
                if (fixe is { } f) demande.Headers.Add(f.Entete, f.Jeton);
                else demande.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jeton);
                demande.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                if (corps is not null) demande.Content = new StringContent(corps, Encoding.UTF8, type);
                using var r = await http.SendAsync(demande, ct);
                if (r.IsSuccessStatusCode) return await lire(r);
                code = r.StatusCode;
                if (code == HttpStatusCode.Unauthorized && !jetonRenouvele && fixe is null) { (jeton, jetonRenouvele) = (null, true); essai--; continue; }
                reponse = FluxEntrants.Couper(await r.Content.ReadAsStringAsync(ct), 2000);
            }
            catch (Exception e) when (e is HttpRequestException or IOException || e is TaskCanceledException && !ct.IsCancellationRequested) { cause = e; }
            catch (InpiInjoignable e) when (e.Code is null or >= HttpStatusCode.InternalServerError) { (cause, code) = (e, e.Code); }
            var passagere = cause is not null || code == HttpStatusCode.TooManyRequests || code >= HttpStatusCode.InternalServerError;
            if (!passagere || unSeulEnvoi || essai >= essais)
                throw new InpiInjoignable($"{partenaire} ne répond pas à {methode} {chemin.Split('?')[0]} ({(code is { } c ? ((int)c).ToString(CultureInfo.InvariantCulture) : cause?.GetType().Name)}).", code, cause, reponse);
            await Task.Delay(attente * essai, ct);
        }
    }
}

/// <summary>
/// LA RÉCUPÉRATION CHEZ L'INPI, au fil de la journée. Pour chaque greffe et chaque flux activés : finir les accusés restés en suspens, lister,
/// recevoir ce qui est neuf (le zip de RIG v2, refait), puis accuser UNE fois. L'intégration reste à DematReception.
///
/// Deux interrupteurs, fermés par défaut : <see cref="CleGreffes"/> (rien n'est appelé) et <see cref="CleAccuser"/> (on lit, on n'accuse pas).
/// Tant que RIG v2 reçoit pour un greffe, ne pas l'ouvrir : le premier qui accuse prend le dépôt à l'autre.
/// </summary>
public sealed class RecuperationInpi : ITraitementDeFond, ITachePlanifiee
{
    public const string NomTraitement = "echanges-inpi-api", Charge = "recuperer";
    public const string CleGreffes = "Echanges:InpiApi:Greffes", CleFlux = "Echanges:InpiApi:Flux", CleAdresse = "Echanges:InpiApi:Adresse", CleConnexion = "Echanges:InpiApi:CheminConnexion",
        CleIdentifiant = "Echanges:InpiApi:Identifiant", CleMotDePasse = "Echanges:InpiApi:MotDePasse", CleAccuser = "Echanges:InpiApi:Accuser",
        CleParPage = "Echanges:InpiApi:ParPage", CleEssais = "Echanges:InpiApi:Essais", CleAttente = "Echanges:InpiApi:AttenteSecondes", CleMinutes = "Echanges:InpiApi:Minutes";

    private sealed record Reglage(FluxInpi Flux, string Pieces, string Accuse);

    private readonly BaseRig commune;
    private readonly JournalErreurs journal;
    private readonly ReglagesSupervision supervision;
    private readonly ILogger<RecuperationInpi> log;
    private readonly string[] greffes;
    private readonly Reglage[] flux = [];
    private readonly InpiApi? api;
    private readonly bool accuser;
    private readonly TimeSpan intervalle;
    private readonly Dictionary<string, DateTime> dernier = [];

    public RecuperationInpi(BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, ILogger<RecuperationInpi> log)
        : this(commune, journal, supervision, configuration, log, null) { }

    internal RecuperationInpi(BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, ILogger<RecuperationInpi> log, HttpMessageHandler? transport)
    {
        (this.commune, this.journal, this.supervision, this.log) = (commune, journal, supervision, log);
        static string[] Liste(string? v) => (v ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        greffes = Liste(configuration[CleGreffes]);
        intervalle = TimeSpan.FromMinutes(Nombre(configuration, CleMinutes, 10));
        accuser = string.Equals(configuration[CleAccuser], "oui", StringComparison.OrdinalIgnoreCase);
        if (greffes.Length == 0) return;
        string Exiger(string cle) => configuration[cle] is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim()
            : throw new InvalidOperationException($"{CleGreffes} = « {configuration[CleGreffes]} » : {cle} doit être renseigné.");
        flux = [.. Liste(Exiger(CleFlux)).Select(code =>
        {
            var f = FluxInpi.Tous.FirstOrDefault(x => x.Code == code) ?? throw new InvalidOperationException($"{CleFlux} : flux inconnu « {code} » ({string.Join(", ", FluxInpi.Tous.Select(x => x.Code))}).");
            return new Reglage(f, configuration[$"Echanges:InpiApi:{code}:CheminPieces"] ?? f.Pieces ?? Exiger($"Echanges:InpiApi:{code}:CheminPieces"),
                configuration[$"Echanges:InpiApi:{code}:CheminAccuse"] ?? f.Accuse ?? (accuser ? Exiger($"Echanges:InpiApi:{code}:CheminAccuse") : ""));
        })];
        api = Connexion(configuration, transport);
    }

    /// <summary>Un partenaire à jeton fixe (DivergencesPortail.cs) : mêmes règles, sans connexion.</summary>
    internal static InpiApi AJeton(string partenaire, string cleAdresse, string? adresse, string entete, string jeton, TimeSpan attente)
        => new(Client(null), Adresse(cleAdresse, adresse ?? ""), "", "", "", 0, 3, attente, partenaire, (entete, jeton));

    /// <summary>Un partenaire qui rend un jeton contre un nom d'utilisateur (HypothequesMaritimes.cs).</summary>
    internal static InpiApi AUtilisateur(string partenaire, string cleAdresse, string? adresse, string cheminConnexion, string utilisateur, string motDePasse, TimeSpan attente)
        => new(Client(null), Adresse(cleAdresse, adresse ?? ""), cheminConnexion, utilisateur, motDePasse, 0, 3, attente, partenaire, champIdentifiant: "username");

    // Un secret et des données personnelles : jamais en clair, sauf vers ce poste (doublure des essais).
    internal static string Adresse(string cle, string adresse) => Uri.TryCreate(adresse = adresse.Trim().TrimEnd('/'), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback) ? adresse
        : throw new InvalidOperationException($"{cle} doit être une adresse https.");

    private static HttpClient Client(HttpMessageHandler? transport) => new(transport ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromMinutes(2) };

    /// <summary>La connexion à l'INPI, la même pour lire les dépôts et pour y répondre (InpiReponses.cs).</summary>
    internal static InpiApi Connexion(IConfiguration configuration, HttpMessageHandler? transport)
    {
        string Exiger(string cle) => configuration[cle] is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : throw new InvalidOperationException($"{cle} doit être renseigné pour appeler l'INPI.");
        return new InpiApi(Client(transport), Adresse(CleAdresse, Exiger(CleAdresse)), Exiger(CleConnexion),
            Exiger(CleIdentifiant), Exiger(CleMotDePasse), Nombre(configuration, CleParPage, 30), Nombre(configuration, CleEssais, 3), TimeSpan.FromSeconds(Nombre(configuration, CleAttente, 5)));
    }

    private static int Nombre(IConfiguration c, string cle, int defaut) => string.IsNullOrWhiteSpace(c[cle]) ? defaut
        : int.TryParse(c[cle], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 0 ? n : throw new InvalidOperationException($"{cle} : nombre entier attendu.");

    public string Nom => NomTraitement;
    string ITachePlanifiee.Traitement => NomTraitement;

    public bool EstActif(string greffe) => greffes.Contains("*") || greffes.Contains(greffe, StringComparer.OrdinalIgnoreCase);

    public Task<IReadOnlyList<string>> ChargesDuesAsync(FicheGreffe greffe, DateTime maintenantUtc, CancellationToken ct)
    {
        if (!EstActif(greffe.Code) || greffe.BaseV3CreeeLe is null || dernier.TryGetValue(greffe.Code, out var le) && maintenantUtc - le < intervalle)
            return Task.FromResult<IReadOnlyList<string>>([]);
        dernier[greffe.Code] = maintenantUtc;
        return Task.FromResult<IReadOnlyList<string>>([Charge]);
    }

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        var greffe = element.CodeGreffe ?? "";
        IReadOnlyList<string> erreurs;
        try { erreurs = await RecupererAsync(greffe, ct); }
        catch (Exception e) when (e is SqlException) { erreurs = [$"base commune : {e.Message}"]; }
        foreach (var erreur in erreurs)
            await journal.EcrireAsync(new ErreurAEcrire(Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, greffe, null, supervision.Site,
                $"traitement {NomTraitement}", null, erreur, null, DateTime.UtcNow), CancellationToken.None);
    }

    /// <summary>Un passage : rend les erreurs. Un dépôt en échec n'arrête pas les autres ; l'INPI injoignable arrête son flux, repris au passage suivant.</summary>
    public async Task<IReadOnlyList<string>> RecupererAsync(string greffe, CancellationToken ct)
    {
        if (api is null || !EstActif(greffe)) return [];
        var erreurs = new List<string>();
        await using var cn = await commune.OuvrirAsync(ct);
        foreach (var r in flux)
        {
            try
            {
                await FinirAccusesAsync(cn, r, greffe, erreurs, ct);
                var liste = await api.ListerAsync(r.Flux, greffe, ct);
                // #395 : à numéro national identique, le plus petit identifiant prime ; les autres restent chez l'INPI.
                var retenus = liste.GroupBy(e => National(e) is { Length: > 0 } n ? n : "id " + Id(e)).Select(g => g.OrderBy(Id).First()).OrderBy(Id).ToList();
                if (retenus.Count < liste.Count) erreurs.Add($"{r.Flux.Code} : {liste.Count - retenus.Count} dépôt(s) au numéro national déjà présenté, laissés chez l'INPI.");
                var recus = 0;
                foreach (var e in retenus)
                    if (await PrendreAsync(cn, r, greffe, e, erreurs, ct)) recus++;
                log.LogInformation("INPI, greffe {Greffe}, {Flux} : {Listes} présentés, {Recus} reçus", greffe, r.Flux.Code, liste.Count, recus);
            }
            catch (InpiInjoignable e) { erreurs.Add($"{r.Flux.Code} : {e.Message}"); }
        }
        return erreurs;
    }

    private static int Id(JsonElement e) => e.GetProperty("id").GetInt32();
    private static string? T(JsonElement e, string champ) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(champ, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static string? National(JsonElement e) => new[] { "formality", "acteDeposit", "annualAccount" }.Select(c => e.TryGetProperty(c, out var v) ? T(v, "numNat") : null).FirstOrDefault(n => n is not null);
    private static string Version(JsonElement e) => FluxEntrants.Couper(T(e, "updated") ?? T(e, "statusDate") ?? "", 40)!;

    private async Task<bool> PrendreAsync(SqlConnection cn, Reglage r, string greffe, JsonElement e, List<string> erreurs, CancellationToken ct)
    {
        var id = Id(e);
        await using (var connu = new SqlCommand("SELECT 1 FROM edi.RecuperationInpi WHERE CodeEdi = @c AND IdDemande = @i AND Version = @v", cn))
        {
            connu.Parameters.AddWithValue("@c", r.Flux.Code);
            connu.Parameters.AddWithValue("@i", id);
            connu.Parameters.AddWithValue("@v", Version(e));
            if (await connu.ExecuteScalarAsync(ct) is not null) return false;   // déjà reçu, l'accusé est éteint ou en suspens
        }
        string? refus;
        try
        {
            var (nom, zip) = await ArchiveAsync(r, greffe, e, ct);
            var bilan = r.Flux.Code switch
            {
                InpiFormalites.Code or InpiFormalites.Maj => await InpiFormalites.RecevoirAsync(cn, greffe, r.Flux.Code, nom, zip, "API INPI", ct),
                DematActes.Code or DematActes.Maj => await DematActes.RecevoirAsync(cn, greffe, r.Flux.Code, nom, zip, "API INPI", ct),
                _ => await DematComptesAnnuels.RecevoirAsync(cn, nom, zip, "API INPI", DateTime.Now, ct, r.Flux.Code)
            };
            // « Déjà reçu » : un arrêt entre la réception et la ligne ci-dessous ; il ne manque que l'accusé.
            refus = bilan.Erreur is { } motif && !motif.Contains("déjà", StringComparison.Ordinal) ? motif : null;
        }
        catch (InpiInjoignable) { throw; }
        catch (Exception x) when (x is InvalidDataException or JsonException or System.Runtime.Serialization.SerializationException or InvalidOperationException)
        {
            // Notre conversion échoue : une erreur interne (ERROR_AMITEL de la V2), l'INPI n'en est pas averti et le dépôt sera représenté.
            erreurs.Add($"{r.Flux.Code} {id} : dépôt non converti ({x.Message})");
            return false;
        }
        await using (var noter = new SqlCommand("""
            INSERT INTO edi.RecuperationInpi (CodeEdi, CodeGreffe, IdDemande, Version, RecuLe, Refus) VALUES (@c, @g, @i, @v, SYSDATETIME(), @r)
            """, cn))
        {
            noter.Parameters.AddWithValue("@c", r.Flux.Code);
            noter.Parameters.AddWithValue("@g", greffe);
            noter.Parameters.AddWithValue("@i", id);
            noter.Parameters.AddWithValue("@v", Version(e));
            noter.Parameters.AddWithValue("@r", (object?)FluxEntrants.Couper(refus, 4000) ?? DBNull.Value);
            await noter.ExecuteNonQueryAsync(ct);
        }
        if (refus is not null) erreurs.Add($"{r.Flux.Code} {id} : refusé, {refus}");
        await FinirAccusesAsync(cn, r, greffe, erreurs, ct, id);
        return refus is null;
    }

    /// <summary>Le zip que RIG v2 fabrique de la réponse de l'INPI (EdiInpiFormalite, EdiInpiDas, EdiInpiDca : CreateZipFile), sous le même nom.</summary>
    private async Task<(string Nom, byte[] Zip)> ArchiveAsync(Reglage r, string greffe, JsonElement e, CancellationToken ct)
    {
        var id = Id(e);
        using var octets = new MemoryStream();
        using (var zip = new ZipArchive(octets, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Ecrire(string nom, byte[] contenu) { using var s = zip.CreateEntry(nom).Open(); s.Write(contenu); }
            void Texte(string nom, string contenu) => Ecrire(nom, new UTF8Encoding(false).GetBytes(contenu));
            var brut = InpiConversion.Redresser(e.GetRawText());
            switch (r.Flux.Code)
            {
                case InpiFormalites.Code or InpiFormalites.Maj:
                    var complet = await api!.TexteAsync($"{r.Flux.Racine}/{id}?format_nf", ct);
                    var norme = InpiConversion.Objet<InpiFormaModele.FormaliteInpiNF>(complet);
                    if (norme.formality is null || string.IsNullOrWhiteSpace(norme.declarationNf)) throw new InvalidDataException("formalité sans liasse à la norme fonctionnelle");
                    Ecrire("formalite_inpi.xml", InpiConversion.Xml(InpiConversion.Objet<InpiFormaModele.FormaliteInpi>(brut)));
                    Texte("formalite_inpi_nf_JSon_Complet.json", complet);
                    Ecrire("formality.xml", InpiConversion.Xml(norme.formality));
                    Texte("liasse_norme_fonctionnelle.xml", norme.declarationNf);
                    if (norme.formality.content?.personneMorale?.beneficiairesEffectifs is { Count: > 0 } beneficiaires) Ecrire("beneficiaires_effectifs.xml", InpiConversion.Xml(beneficiaires));
                    break;
                case DematActes.Code or DematActes.Maj:
                    var das = InpiConversion.Objet<InpiDasModele.DasInpi>(brut);
                    das.JsonComplet = brut;
                    Ecrire("das_inpi.xml", InpiConversion.Xml(das));
                    Texte("das_inpi_json_complet.json", brut);
                    Ecrire("acte_deposit.xml", InpiConversion.Xml(das.acteDeposit ?? throw new InvalidDataException("acteDeposit absent")));
                    break;
                default:
                    var dca = InpiConversion.Objet<InpiDcaModele.DcaInpi>(brut);
                    dca.JsonComplet = brut;
                    Ecrire(DematComptesAnnuels.FichierDca, InpiConversion.Xml(dca));
                    Texte(DematComptesAnnuels.FichierJsonComplet, brut);
                    Ecrire(DematComptesAnnuels.FichierAnnualAccount, InpiConversion.Xml(dca.annualAccount ?? throw new InvalidDataException("annualAccount absent")));
                    break;
            }
            var chemin = string.Format(CultureInfo.InvariantCulture, r.Pieces, id);
            var pieces = InpiConversion.Objet<List<InpiFormaModele.Attachment>>(await api!.TexteAsync(chemin, ct));
            foreach (var p in pieces) p.nomDocument = InpiConversion.NomDePiece(p.nomDocument ?? "");
            Ecrire(DematComptesAnnuels.FichierPieces, InpiConversion.Xml(pieces));
            foreach (var p in pieces) Ecrire($"{p.id}-{p.nomDocument}", await api.OctetsAsync($"{chemin}/{p.id}/file", ct));
        }
        var genre = r.Flux.Code switch { DematActes.Code => "_DAS_", DematActes.Maj => "_DAS_MAJ_", DematComptesAnnuels.CodeEdi => "_DCA_", DematComptesAnnuels.CodeMaj => "_DCA_MAJ_", InpiFormalites.Maj => "_MAJ_", _ => "_" };
        return (greffe + genre + id.ToString(CultureInfo.InvariantCulture) + ".zip", octets.ToArray());
    }

    // UNE FOIS : on note l'intention avant d'envoyer. Une intention sans confirmation veut dire « peut-être reçu » : on demande à l'INPI, qui date
    // l'accusé (lastAcknowledgeDate), avant de recommencer.
    private async Task FinirAccusesAsync(SqlConnection cn, Reglage r, string greffe, List<string> erreurs, CancellationToken ct, int? seulement = null)
    {
        if (!accuser) return;
        var dus = new List<(int Id, int Demande, string? Refus, DateTime? Tente)>();
        await using (var cmd = new SqlCommand("""
            SELECT Id, IdDemande, Refus, AccuseTenteLe FROM edi.RecuperationInpi
            WHERE CodeGreffe = @g AND CodeEdi = @c AND AccuseLe IS NULL AND (@seul IS NULL OR IdDemande = @seul) ORDER BY Id
            """, cn))
        {
            cmd.Parameters.AddWithValue("@g", greffe);
            cmd.Parameters.AddWithValue("@c", r.Flux.Code);
            cmd.Parameters.Add("@seul", System.Data.SqlDbType.Int).Value = (object?)seulement ?? DBNull.Value;
            await using var lu = await cmd.ExecuteReaderAsync(ct);
            while (await lu.ReadAsync(ct)) dus.Add((lu.GetInt32(0), lu.GetInt32(1), lu.IsDBNull(2) ? null : lu.GetString(2), lu.IsDBNull(3) ? null : lu.GetDateTime(3)));
        }
        foreach (var d in dus)
        {
            try
            {
                if (d.Tente is { } tente)
                {
                    using var doc = JsonDocument.Parse(await api!.TexteAsync($"{r.Flux.Racine}/{d.Demande}", ct));
                    if (T(doc.RootElement, "lastAcknowledgeDate") is { } le && DateTimeOffset.TryParse(le, CultureInfo.InvariantCulture, out var date) && date.LocalDateTime >= tente.AddMinutes(-5))
                    {
                        await ConfirmerAsync(cn, d.Id, ct);
                        continue;
                    }
                }
                await using (var prendre = new SqlCommand("""
                    UPDATE edi.RecuperationInpi SET AccuseTenteLe = SYSDATETIME() WHERE Id = @i AND AccuseLe IS NULL AND (AccuseTenteLe = @t OR AccuseTenteLe IS NULL AND @t IS NULL)
                    """, cn))
                {
                    prendre.Parameters.AddWithValue("@i", d.Id);
                    prendre.Parameters.Add("@t", System.Data.SqlDbType.DateTime2).Value = (object?)d.Tente ?? DBNull.Value;
                    if (await prendre.ExecuteNonQueryAsync(ct) == 0) continue;   // un autre serveur s'en charge
                }
                // InpiForma.eAcquitmentStatus : une pièce en cause, ou « tout autre erreur ».
                var statut = d.Refus is null ? "SUCCESS" : d.Refus.StartsWith("Pièce", StringComparison.Ordinal) ? "ERROR_PJ" : "ERROR_OTHER";
                await api!.AccuserAsync(r.Flux, r.Accuse, d.Demande, statut, d.Refus ?? "", ct);
                await ConfirmerAsync(cn, d.Id, ct);
            }
            catch (InpiInjoignable e) { erreurs.Add($"{r.Flux.Code} {d.Demande} : accusé en suspens, {e.Message}"); }
        }
    }

    private static async Task ConfirmerAsync(SqlConnection cn, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("UPDATE edi.RecuperationInpi SET AccuseLe = SYSDATETIME() WHERE Id = @i", cn);
        cmd.Parameters.AddWithValue("@i", id);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
