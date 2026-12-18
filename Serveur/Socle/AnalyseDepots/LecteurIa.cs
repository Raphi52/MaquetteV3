using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace RigV3.Serveur.Socle.AnalyseDepots;

/// <summary>
/// LES REGLAGES DE LA LECTURE IA DES DCA (lot 3 du plan-d1e0a60a), section « AnalyseDepots:LectureIa » de la configuration du serveur :
///
///   "AnalyseDepots": { "LectureIa": {
///       "Fournisseur": "aucun",              // « aucun » (ou absent) = PORTE FERMEE : aucun appel, aucune piece ne sort du serveur
///       "Adresse": "<point d'entree « chat completions » du service choisi, adresse complete>",
///       "Modele": "<nom du modele chez ce service>",
///       "VariableCle": "<NOM de la variable d'environnement du serveur qui porte la cle>",   // jamais la cle elle-meme
///       "DelaiSecondes": 60,                 // par question
///       "DelaiDossierSecondes": 600,         // pour toutes les questions d'un dossier
///       "PagesMaxParDossier": 60 } }         // pages distinctes transmises pour un dossier
///
/// LA PORTE EST FERMEE PAR DEFAUT, et le reste tant que le reglage n'est pas complet et sur : le choix du service qui lirait les comptes des
/// greffes appartient a l'utilisateur (confidentialite des comptes, cadrage : contraintes). Fermee, la lecture rend « lecture IA non
/// branchée » (avec ce qui manque) et n'ouvre aucune connexion. Une adresse en http n'est admise que vers le poste lui-meme (un serveur local) :
/// ailleurs la cle et les pieces passeraient en clair. Une cle ecrite en clair dans la configuration (« Cle », « ApiKey ») ferme la porte.
/// Ce reglage ne leve jamais : un serveur mal regle demarre, porte fermee, et chaque controle dit pourquoi.
/// </summary>
public sealed partial class OptionsLecteurIa
{
    public const string Section = "AnalyseDepots:LectureIa";
    public const string Aucun = "aucun";

    /// <summary>Le nom du service choisi (libre : il apparait dans le journal) ; « aucun » = porte fermee.</summary>
    public string Fournisseur { get; init; } = Aucun;

    /// <summary>L'adresse complete du point d'entree « chat completions » (POST).</summary>
    public Uri? Adresse { get; init; }

    public string Modele { get; init; } = "";

    /// <summary>Le NOM de la variable d'environnement qui porte la cle (vide : service sans cle, un serveur local). La cle est lue a chaque
    /// appel, jamais gardee ici.</summary>
    public string VariableCle { get; init; } = "";

    public TimeSpan Delai { get; init; } = TimeSpan.FromSeconds(60);
    public TimeSpan DelaiDossier { get; init; } = TimeSpan.FromMinutes(10);
    public int PagesMaxParDossier { get; init; } = 60;

    /// <summary>Un defaut de la configuration lue (valeur illisible, cle en clair) : il ferme la porte.</summary>
    public string? DefautLu { get; init; }

    /// <summary>Null si la porte est ouverte ; sinon pourquoi elle est fermee, commencant par « lecture IA non branchée ».</summary>
    public string? Fermee()
    {
        string F(string pourquoi) => $"{MoteurAnalyse.IaNonBranchee} : {pourquoi}";
        if (string.IsNullOrWhiteSpace(Fournisseur) || Fournisseur.Trim().Equals(Aucun, StringComparison.OrdinalIgnoreCase)) return MoteurAnalyse.IaNonBranchee;
        if (DefautLu is { } defaut) return F(defaut);
        if (Adresse is not { IsAbsoluteUri: true } a || a.Scheme is not ("https" or "http"))
            return F($"réglage {Section}:Adresse absent ou illisible (adresse http(s) complète attendue)");
        if (a.Scheme == "http" && !a.IsLoopback)
            return F($"réglage {Section}:Adresse en http hors du poste : https est exigé (la clé et les pièces passeraient en clair)");
        if (string.IsNullOrWhiteSpace(Modele)) return F($"réglage {Section}:Modele absent");
        if (VariableCle.Length > 0 && !NomDeVariable().IsMatch(VariableCle))
            return F($"réglage {Section}:VariableCle n'est pas un nom de variable d'environnement (le nom est attendu, jamais la clé)");
        if (Delai <= TimeSpan.Zero || DelaiDossier <= TimeSpan.Zero || PagesMaxParDossier <= 0)
            return F($"réglage {Section} : délais et pages maximum doivent être positifs");
        return null;
    }

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]{0,127}$")]
    private static partial Regex NomDeVariable();

    /// <summary>Lit la section <see cref="Section"/> ; absente = porte fermee. Ne leve jamais.</summary>
    public static OptionsLecteurIa Lire(IConfiguration configuration)
    {
        var s = configuration.GetSection(Section);
        var defauts = new List<string>();
        if (!string.IsNullOrWhiteSpace(s["Cle"]) || !string.IsNullOrWhiteSpace(s["ApiKey"]))
            defauts.Add($"une clé est écrite en clair dans {Section} : interdit, nommer la variable d'environnement qui la porte (VariableCle)");
        int Entier(string cle, int defaut)
        {
            if (string.IsNullOrWhiteSpace(s[cle])) return defaut;
            if (int.TryParse(s[cle], out var n)) return n;
            defauts.Add($"réglage {Section}:{cle} illisible (nombre entier attendu)");
            return defaut;
        }
        var adresse = s["Adresse"]?.Trim();
        var options = new OptionsLecteurIa
        {
            Fournisseur = string.IsNullOrWhiteSpace(s["Fournisseur"]) ? Aucun : s["Fournisseur"]!.Trim(),
            Adresse = Uri.TryCreate(adresse, UriKind.Absolute, out var u) ? u : null,
            Modele = s["Modele"]?.Trim() ?? "",
            VariableCle = s["VariableCle"]?.Trim() ?? "",
            Delai = TimeSpan.FromSeconds(Entier("DelaiSecondes", 60)),
            DelaiDossier = TimeSpan.FromSeconds(Entier("DelaiDossierSecondes", 600)),
            PagesMaxParDossier = Entier("PagesMaxParDossier", 60),
        };
        return defauts.Count == 0 ? options : new OptionsLecteurIa
        {
            Fournisseur = options.Fournisseur, Adresse = options.Adresse, Modele = options.Modele, VariableCle = options.VariableCle,
            Delai = options.Delai, DelaiDossier = options.DelaiDossier, PagesMaxParDossier = options.PagesMaxParDossier, DefautLu = string.Join(" ; ", defauts),
        };
    }
}

/// <summary>
/// LA LECTURE IA D'UNE PIECE (ILecteurIa, Modele.cs), par un service au format « chat completions » : le format le plus repandu, que parlent
/// la plupart des fournisseurs et des serveurs locaux (POST {model, messages[system, user], temperature} -> choices[0].message.content).
///
/// UNE INSTANCE PAR ANALYSE : les limites « par dossier » (pages distinctes transmises, delai total) sont celles de l'instance. Le transport
/// (les connexions) est partage entre instances.
///
/// POUR CHAQUE QUESTION : porte fermee -> « lecture IA non branchée », sans connexion ; piece illisible ou sans texte, limite de pages ou de
/// delai atteinte -> « je ne sais pas » sans appel ; sinon les pages lisibles de la piece (dans la limite) partent avec la consigne du contrat
/// (QuestionsDca.Consigne) ; la reponse est lue strictement (QuestionsDca.LireReponse), puis GARDEE (GardeCitation : la phrase est sur la page
/// citee, la valeur dans la phrase). Delai depasse, service en erreur ou injoignable, reponse illisible : « je ne sais pas » avec la raison.
/// Ne leve jamais, sauf l'annulation demandee par l'appelant.
///
/// LE JOURNAL du serveur ne recoit que des faits sans donnee de greffe : fournisseur, id de la question, nombre de pages, issue (« sait »,
/// « citation introuvable », « délai dépassé »...), duree. Jamais une phrase citee, une raison rendue par le service, un nom de fichier ou
/// le texte d'une page.
/// </summary>
public sealed class LecteurIa : ILecteurIa
{
    // Les connexions, partagees par toutes les instances (une instance par analyse) ; renouvelees pour suivre un changement d'adresse IP.
    private static readonly SocketsHttpHandler Partage = new() { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };

    private readonly OptionsLecteurIa _options;
    private readonly string? _fermee;
    private readonly HttpClient? _http;
    private readonly ILogger? _journal;
    private readonly HashSet<(string Fichier, int Page)> _transmises = [];
    private readonly object _verrou = new();
    private Stopwatch? _depuis;

    /// <param name="transport">Le transport HTTP (null : celui du serveur, partage) ; le banc y met un faux service.</param>
    public LecteurIa(OptionsLecteurIa options, ILogger? journal = null, HttpMessageHandler? transport = null)
    {
        _options = options;
        _journal = journal;
        _fermee = options.Fermee();
        // Porte fermee : aucun client HTTP n'existe, aucun appel n'est possible.
        if (_fermee is null) _http = new HttpClient(transport ?? Partage, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <summary>Vrai si la porte est ouverte (reglage complet et sur).</summary>
    public bool Ouverte => _fermee is null;

    public async Task<ReponseIa> RepondreAsync(QuestionIa question, PieceFlux piece, CancellationToken ct)
    {
        if (_fermee is not null || _http is null) return ReponseIa.JeNeSaisPas(_fermee ?? MoteurAnalyse.IaNonBranchee);
        var chrono = Stopwatch.StartNew();
        var (reponse, issue, pages) = await LireAsync(question, piece, ct);
        // Rien de ce qui a ete lu ne va au journal : ni la citation, ni la raison, ni le fichier.
        _journal?.LogInformation("Lecture IA des DCA ({Fournisseur}) : question {Question}, {Pages} page(s) transmise(s), issue « {Issue} », {Duree} ms",
                                 _options.Fournisseur, question.Id, pages, issue, chrono.ElapsedMilliseconds);
        return reponse;
    }

    private async Task<(ReponseIa Reponse, string Issue, int Pages)> LireAsync(QuestionIa question, PieceFlux piece, CancellationToken ct)
    {
        if (piece.Illisible is not null) return (ReponseIa.JeNeSaisPas($"pièce illisible ({piece.Fichier} : {piece.Illisible})"), "pièce illisible", 0);

        string? cle = null;
        if (_options.VariableCle.Length > 0 && string.IsNullOrWhiteSpace(cle = Environment.GetEnvironmentVariable(_options.VariableCle)))
            return (ReponseIa.JeNeSaisPas($"{MoteurAnalyse.IaNonBranchee} : la variable d'environnement {_options.VariableCle}, qui doit porter la clé, n'est pas posée sur le serveur"),
                    "clé absente", 0);

        // Le delai du dossier court depuis la premiere question.
        TimeSpan reste;
        List<PagePiece> pages;
        lock (_verrou)
        {
            _depuis ??= Stopwatch.StartNew();
            reste = _options.DelaiDossier - _depuis.Elapsed;
            pages = PagesATransmettre(piece);
        }
        if (reste <= TimeSpan.Zero)
            return (ReponseIa.JeNeSaisPas($"délai de {_options.DelaiDossier.TotalSeconds:0} s par dossier dépassé : question non posée"), "délai du dossier dépassé", 0);
        if (pages.Count == 0)
            return piece.Pages.All(p => p.SansTexte)
                ? (ReponseIa.JeNeSaisPas($"pièce illisible ({string.Join(" ; ", piece.PagesIllisibles())})"), "pièce sans texte", 0)
                : (ReponseIa.JeNeSaisPas($"limite de {_options.PagesMaxParDossier} pages par dossier atteinte : « {piece.Fichier} » n'est pas transmise"), "limite de pages", 0);

        var delai = reste < _options.Delai ? reste : _options.Delai;
        using var requete = new HttpRequestMessage(HttpMethod.Post, _options.Adresse)
        {
            Content = new StringContent(Corps(question, piece, pages), Encoding.UTF8, "application/json"),
        };
        if (cle is not null) requete.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cle);

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(delai);
        string corps;
        try
        {
            using var reponse = await _http!.SendAsync(requete, HttpCompletionOption.ResponseContentRead, limite.Token);
            if (!reponse.IsSuccessStatusCode)
                return (ReponseIa.JeNeSaisPas($"service de lecture en erreur (HTTP {(int)reponse.StatusCode})"), $"HTTP {(int)reponse.StatusCode}", pages.Count);
            corps = await reponse.Content.ReadAsStringAsync(limite.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (ReponseIa.JeNeSaisPas($"délai de {delai.TotalSeconds:0.#} s dépassé : le service de lecture n'a pas répondu"), "délai dépassé", pages.Count);
        }
        catch (HttpRequestException ex)
        {
            return (ReponseIa.JeNeSaisPas($"service de lecture injoignable ({ex.HttpRequestError})"), "injoignable", pages.Count);
        }
        catch (IOException)
        {
            return (ReponseIa.JeNeSaisPas("service de lecture : réponse interrompue"), "interrompue", pages.Count);
        }

        if (Contenu(corps) is not { } contenu)
            return (ReponseIa.JeNeSaisPas("réponse IA illisible : format « chat completions » attendu (choices[0].message.content)"), "illisible", pages.Count);
        var lue = QuestionsDca.LireReponse(contenu, question.Forme);
        if (!lue.Sait) return (lue, lue.Raison?.StartsWith("réponse IA illisible", StringComparison.Ordinal) == true ? "illisible" : "ne sait pas", pages.Count);
        var (gardee, issue) = GardeCitation.Controler(question, piece, lue, pages.Select(p => p.Numero).ToHashSet());
        return (gardee, issue, pages.Count);
    }

    /// <summary>Les pages lisibles de la piece qui peuvent partir : celles deja transmises pour ce dossier, puis de nouvelles tant que la
    /// limite de pages distinctes n'est pas atteinte (dans l'ordre de la piece). Appelee sous verrou.</summary>
    private List<PagePiece> PagesATransmettre(PieceFlux piece)
    {
        var pages = new List<PagePiece>();
        foreach (var p in piece.Pages.Where(p => !p.SansTexte).OrderBy(p => p.Numero))
        {
            var cle = (piece.Fichier, p.Numero);
            if (_transmises.Contains(cle)) pages.Add(p);
            else if (_transmises.Count < _options.PagesMaxParDossier) { _transmises.Add(cle); pages.Add(p); }
        }
        return pages;
    }

    /// <summary>Le corps de la requete « chat completions » : la consigne du contrat, puis la question et les pages numerotees.</summary>
    private string Corps(QuestionIa question, PieceFlux piece, List<PagePiece> pages)
    {
        var u = new StringBuilder();
        u.Append("Question : ").Append(question.Texte).Append("\n\n");
        var lisibles = piece.Pages.Count(p => !p.SansTexte);
        u.Append(pages.Count < lisibles
            ? $"Texte de la pièce : {pages.Count} page(s) transmise(s) sur {lisibles} lisible(s) ; ne citez que ces pages.\n"
            : "Texte de la pièce, page par page :\n");
        foreach (var p in pages) u.Append("\n=== PAGE ").Append(p.Numero).Append(" ===\n").Append(p.Texte).Append('\n');
        var corps = new JsonObject
        {
            ["model"] = _options.Modele,
            ["temperature"] = 0,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = QuestionsDca.Consigne(question.Forme) },
                new JsonObject { ["role"] = "user", ["content"] = u.ToString() }),
        };
        return corps.ToJsonString();
    }

    /// <summary>Le texte de la reponse : choices[0].message.content ; null si le corps n'a pas cette forme.</summary>
    private static string? Contenu(string corps)
    {
        try
        {
            using var doc = JsonDocument.Parse(corps);
            return doc.RootElement.TryGetProperty("choices", out var choix) && choix.ValueKind == JsonValueKind.Array && choix.GetArrayLength() > 0
                   && choix[0].TryGetProperty("message", out var message) && message.TryGetProperty("content", out var contenu)
                   && contenu.ValueKind == JsonValueKind.String
                ? contenu.GetString()
                : null;
        }
        catch (JsonException) { return null; }
    }
}
