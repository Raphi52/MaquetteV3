using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// NéoRIG origin/dev 75b5223b3, src/RIG.Application/Rcs/CommandesWeb/ConsulterDocumentService.cs:238-254,299-338 :
/// consultations sur le SIREN, indépendantes du dossier retenu et du circuit d'édition local.
/// Réglages explicites côté serveur comme src/RIG.Infrastructure/Edition/ReglagesInfogreffe.cs:48-52
/// et ReglagesInpiRne.cs:65-68. Aucun identifiant ne vient de la fenêtre.
/// </summary>
internal sealed class ConsultationCommandesWeb(HttpClient client, IConfiguration configuration)
{
    private static DocumentEdition Erreur(string motif) => new("", null, null, motif);

    public async Task<IResult> LireAsync(SqlConnection cn, string greffe, ConsultationCommandeWeb demande,
        Func<Task<bool>> autorise, CancellationToken ct)
    {
        static IResult Interdit() => Results.Json(new { motif = "Accès refusé. Faites vérifier vos droits sur les commandes web de ce greffe." },
            statusCode: StatusCodes.Status403Forbidden);
        if (!await autorise()) return Interdit();
        if (demande.Source is not (ConsultationCommandeWeb.Kbis or ConsultationCommandeWeb.Rne))
            return Results.BadRequest(new { motif = "Document national inconnu." });

        Task<(CommandeWebLue? Ligne, bool DestinataireConfirme)> Relire()
            => LectureCommandesWeb.LirePourConsultationAsync(cn, greffe, demande.Id, ct);
        static IResult Modifiee() => Results.Conflict(new { motif = "La commande a changé. Rouvrez-la avant de consulter le document." });
        var (c, confirme) = await Relire();
        if (c is null) return Results.NotFound(new { motif = "Commande introuvable dans ce greffe. Actualisez la liste." });
        if (!confirme) return Results.Json(new { motif = "Vérifiez le greffe destinataire de cette commande avant de consulter le document." },
            statusCode: StatusCodes.Status403Forbidden);
        bool Correspond(CommandeWebLue? ligne) => ligne is not null && ligne.Id == demande.Id
            && ligne.Reference == demande.Reference && ligne.NumeroSuivi == demande.NumeroSuivi
            && ligne.Etat == demande.Etat && ligne.Siren == demande.Siren;
        if (!Correspond(c)) return Modifiee();
        if (c.Siren.Length == 0) return Results.Ok(Erreur("Cette commande ne porte aucun SIREN. Vérifiez les données reçues."));
        if (c.Siren.Length != 9 || !c.Siren.All(char.IsAsciiDigit))
            return Results.Ok(Erreur("Le SIREN de cette commande est invalide. Vérifiez les données reçues."));

        var document = await TelechargerAsync(demande.Source, c.Siren, autorise, ct);
        // Aucun verrou SQL pendant les échanges. Un droit peut disparaître entre deux appels
        // ou avant la remise du PDF, et la commande peut changer pendant le téléchargement.
        if (document is null) return Interdit();
        if (document.Contenu is not null)
        {
            if (!await autorise()) return Interdit();
            var (actuelle, destinataireConfirme) = await Relire();
            if (!destinataireConfirme || !Correspond(actuelle)) return Modifiee();
        }
        return Results.Ok(document);
    }

    private async Task<DocumentEdition?> TelechargerAsync(string source, string siren, Func<Task<bool>> autorise, CancellationToken ct)
    {
        var kbis = source == ConsultationCommandeWeb.Kbis;
        var service = kbis ? "Infogreffe" : "INPI";
        var options = configuration.GetSection(kbis ? "Infogreffe" : "InpiRne");
        try
        {
            client.Timeout = TimeSpan.FromSeconds(options.GetValue("DelaiSecondes", 30));
            return kbis ? await KbisAsync(options, siren, ct) : await SyntheseAsync(options, siren, autorise, ct);
        }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !ct.IsCancellationRequested)
        {
            return Erreur($"{service} indisponible. Réessayez dans quelques instants.");
        }
        catch (Exception e) when (e is XmlException or FormatException or JsonException)
        {
            return Erreur($"Réponse illisible de {service}. Réessayez ou signalez le problème au support.");
        }
    }

    private static bool Adresse(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var u)
        && (u.Scheme == Uri.UriSchemeHttps || u.IsLoopback && u.Scheme == Uri.UriSchemeHttp);

    private static DocumentEdition Pdf(string nom, string service, byte[] octets)
        => octets.AsSpan().StartsWith("%PDF-"u8) ? new(nom, "application/pdf", octets)
            : Erreur($"{service} n’a pas renvoyé un PDF lisible. Réessayez ou contactez le support.");

    // NéoRIG 75b5223b3, src/RIG.Infrastructure/Edition/ExtraitRcsInfogreffe.cs:33-61,84-98,121-141,154-156,178-185,200-220.
    private async Task<DocumentEdition> KbisAsync(IConfiguration options, string siren, CancellationToken ct)
    {
        var url = options["Url"];
        var abonne = options["CodeAbonne"];
        var secret = options["MotDePasse"];
        if (!Adresse(url) || string.IsNullOrWhiteSpace(abonne) || string.IsNullOrWhiteSpace(secret))
            return Erreur("Infogreffe indisponible. Faites vérifier l’adresse et le compte abonné du serveur.");
        XNamespace soap = "http://schemas.xmlsoap.org/soap/envelope/";
        XNamespace service = "greffe.webserv.experian.com";
        var enveloppe = new XElement(soap + "Envelope",
            new XAttribute(XNamespace.Xmlns + "soapenv", soap.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "ns", service.NamespaceName),
            new XElement(soap + "Body", new XElement(service + "in3",
                new XElement("code_abonne", abonne), new XElement("mot_passe", secret),
                new XElement("motif", "1"), new XElement("siren", siren))));
        using var requete = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(enveloppe.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "text/xml")
        };
        requete.Headers.TryAddWithoutValidation("SOAPAction", "\"\"");
        using var reponse = await client.SendAsync(requete, ct);
        if (!reponse.IsSuccessStatusCode) return EchecHttp("Infogreffe", reponse.StatusCode);
        using var xml = XmlReader.Create(new StringReader(await reponse.Content.ReadAsStringAsync(ct)));
        var document = XDocument.Load(xml);
        if (document.Descendants().Any(e => e.Name.LocalName == "libelle" && !string.IsNullOrWhiteSpace(e.Value)))
            return Erreur("Infogreffe a refusé l’extrait. Vérifiez le SIREN et les droits du compte abonné.");
        var contenu = document.Descendants().FirstOrDefault(e => e.Name.LocalName == "extraitPDFBase64")?.Value;
        return Pdf($"kbis-hors-ressort-{siren}.pdf", "Infogreffe", Convert.FromBase64String(contenu ?? ""));
    }

    // NéoRIG 75b5223b3, src/RIG.Infrastructure/Edition/SyntheseRneInpi.cs:38-88,98-127,183-197,213-217,227-277.
    private async Task<DocumentEdition?> SyntheseAsync(IConfiguration options, string siren, Func<Task<bool>> autorise, CancellationToken ct)
    {
        var login = options["UrlLogin"];
        var modele = options["UrlSynthese"];
        var username = options["Utilisateur"];
        var password = options["MotDePasse"];
        if (!Adresse(login) || modele is null || !modele.Contains("{0}", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            return Erreur("INPI indisponible. Faites vérifier les adresses et le compte RNE du serveur.");
        var url = string.Format(CultureInfo.InvariantCulture, modele, siren);
        if (!Adresse(url)) return Erreur("Adresse de la synthèse RNE incorrecte. Faites vérifier la configuration INPI.");

        // Un seul renouvellement si le téléchargement refuse le jeton. Il reste local à la requête.
        for (var essai = 0; ; essai++)
        {
            if (essai > 0 && !await autorise()) return null;
            using var connexion = await client.PostAsJsonAsync(login, new { username, password }, ct);
            if (!connexion.IsSuccessStatusCode) return EchecHttp("INPI", connexion.StatusCode);
            var jeton = (await connexion.Content.ReadFromJsonAsync<ReponseJeton>(ct))?.Token;
            if (string.IsNullOrWhiteSpace(jeton)) return Erreur("Connexion INPI refusée. Faites vérifier le compte RNE du serveur.");
            if (!await autorise()) return null;
            using var requete = new HttpRequestMessage(HttpMethod.Get, url);
            requete.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jeton);
            using var reponse = await client.SendAsync(requete, ct);
            if (essai == 0 && reponse.StatusCode == HttpStatusCode.Unauthorized) continue;
            if (!reponse.IsSuccessStatusCode) return EchecHttp("INPI", reponse.StatusCode);
            return Pdf($"{siren}-synthese.pdf", "INPI", await reponse.Content.ReadAsByteArrayAsync(ct));
        }
    }

    private sealed record ReponseJeton(string? Token);

    private static DocumentEdition EchecHttp(string service, HttpStatusCode code) => Erreur(code switch
    {
        HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => $"Accès refusé par {service}. Faites vérifier le compte du serveur.",
        HttpStatusCode.NotFound => $"Document introuvable chez {service}. Vérifiez le SIREN de la commande.",
        _ => $"{service} indisponible (HTTP {(int)code}). Réessayez dans quelques instants."
    });
}
