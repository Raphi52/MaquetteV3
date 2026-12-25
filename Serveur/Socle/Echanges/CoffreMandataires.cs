using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// ALLER CHERCHER LES DEPOTS DES MANDATAIRES dans le coffre-fort du greffe chez Infogreffe (lot 31 du plan-9ec7f16d, 25/12/2026), que <see cref="DematMandataires"/> recoit et integre.
/// Les deux EDI de RIG v2 (AjmjDocumentGreffe.cs, InfogreffeWebServiceClientAccesCoffre.cs) : dans la journee, les documents non lus des sept derniers jours (AJMJ_WSINFOG_NONLU) ; chaque
/// matin, la verification (AJMJ_WSINFOG_VERIF) : tous les documents de ces sept jours, et l'affaire entiere de ceux que le greffe n'a pas. Telecharger un document le marque « lu » chez
/// Infogreffe : la verification rattrape ce qu'une coupure aurait perdu. RIG v2 garde la date de sa derniere verification ; ici la fenetre est fixe, le numero du document dit s'il est connu.
/// ETEINT tant que <see cref="CleGreffes"/> est vide : rien n'est appele. Ne pas l'ouvrir tant que RIG v2 lit le coffre de ce greffe : le premier qui lit prend les documents a l'autre.
/// </summary>
public sealed class CoffreMandataires(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string CleGreffes = "Echanges:CoffreMandataires:Greffes", NomTraitement = "echanges-coffre-mandataires", NonLus = "non-lus", Verifier = "verifier";

    /// <summary>L'adresse du service (RIG_PARAMETRE URL_ACCES_COFFRE_WS), en https. Obligatoire.</summary>
    public const string CleAdresse = "Echanges:CoffreMandataires:Adresse";

    /// <summary>L'heure de la verification du matin (07:00 par defaut) et l'ecart, en minutes, entre deux lectures des non lus (60 par defaut).</summary>
    public const string CleHeure = "Echanges:CoffreMandataires:Heure", CleMinutes = "Echanges:CoffreMandataires:Minutes";

    /// <summary>Le nom du coffre d'un greffe (RIG_PARAMETRE GREFFE_NOM_COFFRE_WS). Obligatoire.</summary>
    public static string CleCoffre(string greffe) => $"Echanges:CoffreMandataires:{greffe}:Coffre";

    private const int Jours = 7;
    private static readonly HttpClient Http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromMinutes(10) };

    private readonly ConcurrentDictionary<(string Greffe, string Charge), DateTime> dernier = new();
    private readonly TimeSpan heure = LireHeure(configuration[CleHeure]);
    private readonly int minutes = string.IsNullOrWhiteSpace(configuration[CleMinutes]) ? 60 : int.TryParse(configuration[CleMinutes], NumberStyles.None, CultureInfo.InvariantCulture, out var m) && m > 0 ? m
        : throw new InvalidOperationException($"{CleMinutes} : nombre de minutes attendu.");

    public override string Nom => NomTraitement;

    private static TimeSpan LireHeure(string? v) => string.IsNullOrWhiteSpace(v) ? TimeSpan.FromHours(7)
        : TimeSpan.TryParseExact(v.Trim(), @"h\:mm", CultureInfo.InvariantCulture, out var h) && h < TimeSpan.FromDays(1) ? h : throw new InvalidOperationException($"{CleHeure} : une heure « hh:mm » est attendue.");

    protected override Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        var charges = new List<string>();
        if (local.TimeOfDay >= heure && !(dernier.TryGetValue((greffe.Code, Verifier), out var v) && v.Date == local.Date)) { dernier[(greffe.Code, Verifier)] = local; charges.Add(Verifier); }
        if (!(dernier.TryGetValue((greffe.Code, NonLus), out var n) && local - n < TimeSpan.FromMinutes(minutes))) { dernier[(greffe.Code, NonLus)] = local; charges.Add(NonLus); }
        return Task.FromResult<IReadOnlyList<string>>(charges);
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge is not (NonLus or Verifier)) throw ChargeInconnue(charge);
        string Exiger(string cle) => Configuration[cle]?.Trim() is { Length: > 0 } v ? v : throw new InvalidOperationException($"{cle} doit être renseigné pour lire le coffre-fort du greffe.");
        var (adresse, coffre, au, erreurs) = (Exiger(CleAdresse), Exiger(CleCoffre(greffe)), Maintenant(), new List<string>());
        var du = au.AddDays(-Jours);

        async Task Recevoir(bool nonLus, string? affaire, string suffixe)
        {
            if (await PrendreAsync(Http, adresse, coffre, greffe, nonLus, du, au, affaire, ct) is not { } recu) return;
            var bilan = await DematMandataires.RecevoirAsync(cn, greffe, recu.Nom + suffixe + ".zip", recu.Zip, "Coffre-fort Infogreffe", ct);
            if (bilan.Erreur is { } erreur) erreurs.Add($"{recu.Nom}{suffixe} : {erreur}");
        }
        try
        {
            if (charge == NonLus) await Recevoir(true, null, "");
            else
            {
                await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
                var rang = 0;
                foreach (var affaire in await AffairesAbsentesAsync(Http, adresse, coffre, du, au, baseGreffe, cn, ct)) await Recevoir(false, affaire, $"_{++rang}");
            }
        }
        catch (Exception e) when (e is CoffreEnErreur or HttpRequestException or IOException or InvalidDataException or XmlException || e is TaskCanceledException && !ct.IsCancellationRequested)
        {
            erreurs.Add($"Coffre-fort du greffe, {charge} : {(e is CoffreEnErreur or InvalidDataException ? e.Message : e.GetType().Name)}");
        }
        return erreurs;
    }

    // ------------------------------------------------------------------------------------------------ LIRE LE COFFRE

    /// <summary>Le service a repondu une erreur : son code d'etat, jamais le contenu (il peut nommer une affaire).</summary>
    internal sealed class CoffreEnErreur(string message) : Exception(message);

    /// <summary>
    /// FichierATraiterNonPresentDansRIG : les affaires d'au moins un document que le greffe n'a pas. En plus de RIG v2, un document recu mais pas encore integre (ou refuse) est connu aussi :
    /// il ne se telecharge pas deux fois.
    /// </summary>
    internal static async Task<List<string>> AffairesAbsentesAsync(HttpClient http, string adresse, string coffre, DateTime du, DateTime au, SqlConnection greffe, SqlConnection commune, CancellationToken ct)
    {
        var (liste, _) = await AppelerAsync(http, adresse, "telechargementDocumentListe", "telechargerDocumentListe", Recherche(coffre, du, au, null), ct);
        var affaires = new List<string>();
        foreach (var d in liste.Element("listeDocuments")?.Elements("document") ?? [])
        {
            if (d.Elements("metadonnee").FirstOrDefault(m => (string?)m.Element("codeMetadonnees") == "NUMERO_AFF")?.Element("valeurMetadonnees")?.Value is not { } affaire || affaires.Contains(affaire)) continue;
            var id = (string?)d.Element("docId") ?? "";
            await using var fiche = new SqlCommand("SELECT TOP (1) 1 FROM v2.DEMAT_CFEC_AJMJ WHERE CFECAJ_ID_DOC_COFFRE = @i", greffe);
            fiche.Parameters.AddWithValue("@i", id);
            await using var flux = new SqlCommand("SELECT TOP (1) 1 FROM edi.FluxEntrant f JOIN edi.PieceJointeEntrant p ON p.IdFlux = f.Id WHERE f.CodeEdi = @c AND p.Nom LIKE @i + '.%'", commune);
            flux.Parameters.AddWithValue("@c", DematMandataires.Code);
            flux.Parameters.AddWithValue("@i", id);
            if (await fiche.ExecuteScalarAsync(ct) is null && await flux.ExecuteScalarAsync(ct) is null) affaires.Add(affaire);
        }
        return affaires;
    }

    /// <summary>FichierATraiter : lister, telecharger (en deux temps quand Infogreffe le demande), et ranger la liste dans le zip sous « infoWebService.xml ». Rien a prendre : null.</summary>
    internal static async Task<(string Nom, byte[] Zip)?> PrendreAsync(HttpClient http, string adresse, string coffre, string greffe, bool nonLus, DateTime du, DateTime au, string? affaire, CancellationToken ct)
    {
        var (liste, _) = nonLus ? await AppelerAsync(http, adresse, "telechargementDocumentNonLuListe", "telechargerDocumentNonLuListe", Recherche(coffre, du, au, affaire), ct)
            : await AppelerAsync(http, adresse, "telechargementDocumentListe", "telechargerDocumentListe", Recherche(coffre, du, au, affaire), ct);
        if ((string?)liste.Element("nbDocuments") is null or "0") return null;
        var id = new XElement(Coffre + "identifiantListeTelechargement", (string?)liste.Element("identifiantListeTelechargement"));
        // « telechragement » : l'adresse de l'action est ainsi chez Infogreffe.
        var (reponse, zip) = nonLus ? await AppelerAsync(http, adresse, "telechragementDocumentNonLuAction", "telechargerDocumentNonLuAction", [id], ct, "OK_TELECHARGEMENT_LENT")
            : await AppelerAsync(http, adresse, "telechargementDocumentAction", "telechargerDocumentAction", [id], ct, "OK_TELECHARGEMENT_LENT");
        if ((string?)reponse.Element("identifiantTelechargementLent") is { } lent)
            (_, zip) = await AppelerAsync(http, adresse, "repriseTelechargementLent", "repriseTelechargementLent", [new XElement(Coffre + "identifiantTelechargementLent", lent)], ct);
        if (zip is null) throw new CoffreEnErreur("le service n'a pas joint les documents.");
        using var m = new MemoryStream();
        m.Write(zip);
        using (var archive = new ZipArchive(m, ZipArchiveMode.Update, true))
        {
            using var s = archive.CreateEntry("infoWebService.xml").Open();
            new XDocument(new XElement("type_telechargerDocumentListeResponse", liste.Elements())).Save(s);
        }
        var le = XmlConvert.ToDateTime((string?)liste.Element("dateReponse") ?? throw new CoffreEnErreur("la réponse n'a pas de date."), XmlDateTimeSerializationMode.Local);
        return ($"{greffe}_{le:yyyyMMdd_HHmmss}", m.ToArray());
    }

    private static XElement[] Recherche(string coffre, DateTime du, DateTime au, string? affaire)
        => [new(Coffre + "nomCoffre", coffre), .. affaire is null ? (XElement[])[] : [new(Coffre + "numeroAffaire", affaire)], new(Coffre + "depotDu", $"{du:yyyy-MM-dd}"), new(Coffre + "depotAu", $"{au:yyyy-MM-dd}")];

    private static readonly XNamespace Enveloppe = "http://schemas.xmlsoap.org/soap/envelope/", Coffre = "http://www.tibco.com/schemas/sesext-cfes-ws/Ressources/Schemas/Webservice/AccesCoffre/cfes_ws_acces_coffre.xsd";

    /// <summary>Un appel, ecrit comme le client genere de RIG v2 ; la reponse, et le document joint quand elle est en plusieurs parties. Un seul essai : le passage suivant recommence.</summary>
    private static async Task<(XElement Reponse, byte[]? Joint)> AppelerAsync(HttpClient http, string adresse, string action, string operation, XElement[] demande, CancellationToken ct, string? autreEtat = null)
    {
        if (!Uri.TryCreate(adresse, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps && !uri.IsLoopback) throw new InvalidOperationException($"{CleAdresse} doit être une adresse https.");
        var corps = new XElement(Enveloppe + "Envelope", new XAttribute(XNamespace.Xmlns + "soap", Enveloppe.NamespaceName), new XAttribute(XNamespace.Xmlns + "xsi", "http://www.w3.org/2001/XMLSchema-instance"),
            new XAttribute(XNamespace.Xmlns + "xsd", "http://www.w3.org/2001/XMLSchema"),
            new XElement(Enveloppe + "Body", new XElement(Coffre + (operation + "Request"), new XAttribute("xmlns", Coffre.NamespaceName), demande)));
        using var envoi = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = new StringContent("<?xml version=\"1.0\" encoding=\"utf-8\"?>" + corps.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "text/xml")
        };
        envoi.Headers.Add("SOAPAction", $"\"/ses/tibco/cfes/accesCoffre/{action}\"");
        using var r = await http.SendAsync(envoi, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!r.IsSuccessStatusCode) throw new CoffreEnErreur($"{operation} refusé ({(int)r.StatusCode}).");
        await using var flux = await r.Content.ReadAsStreamAsync(ct);
        var (xml, joint) = await PartiesAsync(flux, r.Content.Headers.ContentType, ct);
        using var lecteur = XmlReader.Create(new MemoryStream(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        var reponse = XElement.Load(lecteur).Descendants(Coffre + (operation + "Response")).FirstOrDefault() ?? throw new CoffreEnErreur($"{operation} : réponse inattendue.");
        foreach (var e in reponse.DescendantsAndSelf()) { e.Name = e.Name.LocalName; e.Attributes().Where(a => a.IsNamespaceDeclaration).Remove(); }   // RIG v2 garde la liste sans espace de noms
        var etat = (string?)reponse.Element("codeEtatTraitement");
        return etat == "OK" || etat is not null && etat == autreEtat ? (reponse, joint) : throw new CoffreEnErreur($"{operation} : le service répond « {etat} ».");
    }

    private static async Task<(byte[] Xml, byte[]? Joint)> PartiesAsync(Stream flux, MediaTypeHeaderValue? type, CancellationToken ct)
    {
        static async Task<byte[]> Tout(Stream s, CancellationToken ct) { using var m = new MemoryStream(); await s.CopyToAsync(m, ct); return m.ToArray(); }
        if (type?.MediaType?.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase) != true) return (await Tout(flux, ct), null);
        var limite = type.Parameters.FirstOrDefault(p => p.Name.Equals("boundary", StringComparison.OrdinalIgnoreCase))?.Value?.Trim('"') ?? throw new CoffreEnErreur("réponse en plusieurs parties illisible.");
        var parties = new MultipartReader(limite, flux);
        var xml = await parties.ReadNextSectionAsync(ct) is { } un ? await Tout(un.Body, ct) : throw new CoffreEnErreur("réponse vide.");
        return (xml, await parties.ReadNextSectionAsync(ct) is { } deux ? await Tout(deux.Body, ct) : null);
    }
}
