using System.Net;
using System.Security;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Ce qu'Infogreffe sait d'une societe : deja immatriculee (et son EUID, s'il est publie), inconnue, ou pas de reponse exploitable.</summary>
public enum ExistenceInfogreffe { Existante, Inconnue, Indeterminee }

public sealed record EuidTrouve(ExistenceInfogreffe Existence, string? Euid = null);

public interface IRechercheEuid
{
    Task<EuidTrouve> ChercherAsync(string siren, CancellationToken ct);
}

/// <summary>
/// L'EUID D'UNE SOCIETE DEJA CONNUE D'UN AUTRE GREFFE (lot 30 du plan-9ec7f16d, 25/12/2026). RIG v2, depuis 07/2026 : DossierRCS.ObtenirEuidSiegeFR (RigMetier\_Dossier\DossierRCS.cs:2307-2424).
///
/// L'EUID fige par Infogreffe fait foi : un dossier sans EUID demande d'abord si la societe est deja immatriculee (fiche d'identite), puis lit l'EUID de son extrait publie. Une societe inconnue est
/// nouvelle : le greffe le calcule et le garde. Sans reponse, rien n'est pose ni transmis : on redemandera, jamais un EUID concurrent.
/// Les deux requetes sont celles du client de RIG v2 (InfogreffeWebService : getFicheIdentiteEnrichie, getExtraitXML), relevees le 25/12/2026 sur un faux service local.
/// ETEINT tant que <see cref="CleUrl"/> est vide : l'EUID garde, ou calcule, comme avant (9 930 sur 9 975 dans RIG_DEV sont ceux du calcul).
/// </summary>
public sealed class RechercheEuidInfogreffe : IRechercheEuid, IDisposable
{
    public const string CleUrl = "Echanges:Infogreffe:Euid:UrlFiche", CleUtilisateur = "Echanges:Infogreffe:Euid:Utilisateur", CleMotDePasse = "Echanges:Infogreffe:Euid:MotDePasse";

    private const string Enveloppe = "<?xml version=\"1.0\" encoding=\"utf-8\"?><soap:Envelope xmlns:soap=\"http://schemas.xmlsoap.org/soap/envelope/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"><soap:Body>{0}</soap:Body></soap:Envelope>";

    private readonly HttpClient client;
    private readonly string fiche, extrait, abonne, secret;

    private RechercheEuidInfogreffe(string fiche, string utilisateur, string motDePasse, string extrait, string abonne, string secret)
    {
        (this.fiche, this.extrait, this.abonne, this.secret) = (fiche, extrait, abonne, secret);
        client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, Credentials = utilisateur.Length == 0 ? null : new NetworkCredential(utilisateur, motDePasse) }) { Timeout = TimeSpan.FromSeconds(30) };
    }

    /// <summary>Null tant que l'adresse de la fiche d'identite n'est pas reglee ; l'extrait et son abonnement sont ceux de la consultation des Kbis (« Infogreffe:Url », « :CodeAbonne », « :MotDePasse »).</summary>
    public static RechercheEuidInfogreffe? Depuis(IConfiguration c)
    {
        if (string.IsNullOrWhiteSpace(c[CleUrl])) return null;
        string Exige(string cle) => c[cle] is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : throw new InvalidOperationException($"{cle} est vide alors que {CleUrl} est réglé : l'EUID se lit dans l'extrait publié par Infogreffe.");
        return new RechercheEuidInfogreffe(c[CleUrl]!.Trim(), c[CleUtilisateur]?.Trim() ?? "", c[CleMotDePasse] ?? "", Exige("Infogreffe:Url"), Exige("Infogreffe:CodeAbonne"), Exige("Infogreffe:MotDePasse"));
    }

    public async Task<EuidTrouve> ChercherAsync(string siren, CancellationToken ct)
    {
        try
        {
            var reponse = await DemanderAsync(fiche, $"<getFicheIdentiteEnrichie xmlns=\"ficheid.webserv.experian.com\"><in0><identifiantTechnique xsi:nil=\"true\" /><nic xsi:nil=\"true\" /><siren>{siren}</siren></in0></getFicheIdentiteEnrichie>", ct);
            if (reponse.Descendants().FirstOrDefault(e => e.Name.LocalName == "getFicheIdentiteEnrichieReturn") is not { } lue) return new(ExistenceInfogreffe.Indeterminee);
            // Un code de retour, quel qu'il soit : « siren non trouve » pour RIG v2 aussi.
            if (lue.Descendants().Any(e => e.Name.LocalName == "erreurId")) return new(ExistenceInfogreffe.Inconnue);
            if (lue.Descendants().FirstOrDefault(e => e.Name.LocalName == "codeGreffe")?.Value.Trim() is not { Length: > 0 } greffe) return new(ExistenceInfogreffe.Indeterminee);
            return new(ExistenceInfogreffe.Existante, await PublieAsync(siren, greffe, ct));
        }
        catch (Exception e) when (e is HttpRequestException or XmlException or IOException || e is OperationCanceledException && !ct.IsCancellationRequested) { return new(ExistenceInfogreffe.Indeterminee); }
    }

    /// <summary>L'EUID de l'extrait publie ; null s'il n'y est pas ou si l'extrait est refuse : la societe existe, le calcul est transmis sans etre garde.</summary>
    private async Task<string?> PublieAsync(string siren, string greffe, CancellationToken ct)
    {
        try
        {
            var reponse = await DemanderAsync(extrait, $"<in4 xmlns=\"greffe.webserv.experian.com\"><codeGreffe>{SecurityElement.Escape(greffe)}</codeGreffe><code_abonne>{SecurityElement.Escape(abonne)}</code_abonne>"
                + $"<mot_passe>{SecurityElement.Escape(secret)}</mot_passe><motif>2</motif><siren>{siren}</siren></in4>", ct);
            if (reponse.Descendants().FirstOrDefault(e => e.Name.LocalName == "extraitXML")?.Value is not { Length: > 0 } texte) return null;
            using var x = XmlReader.Create(new StringReader(texte.TrimStart('\uFEFF', ' ', '\r', '\n')));
            return XDocument.Load(x).Descendants().FirstOrDefault(e => e.Name.LocalName == "EUIDSiegeFR")?.Value.Trim() is { Length: > 0 } euid ? euid : null;
        }
        catch (Exception e) when (e is HttpRequestException or XmlException or IOException || e is OperationCanceledException && !ct.IsCancellationRequested) { return null; }
    }

    private async Task<XDocument> DemanderAsync(string url, string corps, CancellationToken ct)
    {
        using var requete = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(Enveloppe.Replace("{0}", corps, StringComparison.Ordinal), Encoding.UTF8, "text/xml") };
        requete.Headers.TryAddWithoutValidation("SOAPAction", "\"\"");
        using var reponse = await client.SendAsync(requete, ct);
        reponse.EnsureSuccessStatusCode();
        using var x = XmlReader.Create(new StringReader(await reponse.Content.ReadAsStringAsync(ct)));
        return XDocument.Load(x);
    }

    public void Dispose() => client.Dispose();
}

internal static class EuidDuSiege
{
    /// <summary>rcs.Dossier.Euid : 16 caracteres (DSSRC_EUID).</summary>
    private const int Longueur = 16;

    /// <summary>Pose l'EUID d'un dossier qui n'en a pas, avant de composer son Kbis ; rend le dossier tel qu'il doit etre compose. Un EUID deja garde n'est jamais remplace.</summary>
    internal static async Task<DossierKbis> PoserAsync(SqlConnection baseGreffe, DossierKbis tables, ListesKbis listes, string greffe, ReglagesKbis reglages, IRechercheEuid recherche, CancellationToken ct)
    {
        if (reglages.Numero < 34 || tables.Morale is null || tables.Dossier.Plein("Euid") is not null || ComposeurKbisXml.EuidCalcule(tables, listes, greffe, reglages) is not { } calcule) return tables;
        var trouve = await recherche.ChercherAsync(tables.Dossier.T("Siren"), ct);
        if (trouve.Existence == ExistenceInfogreffe.Indeterminee) return tables.SansEuid();
        if ((trouve.Existence == ExistenceInfogreffe.Inconnue ? calcule : trouve.Euid) is not { } euid) return tables;
        euid = FluxEntrants.Couper(euid.Trim(), Longueur)!;
        await using var cmd = new SqlCommand("UPDATE rcs.Dossier SET Euid = @e WHERE Id = @id AND NULLIF(Euid, '') IS NULL", baseGreffe);
        cmd.Parameters.AddWithValue("@e", euid);
        cmd.Parameters.AddWithValue("@id", tables.Dossier.N("Id")!.Value);
        await cmd.ExecuteNonQueryAsync(ct);
        return await DossierKbis.LireAsync(baseGreffe, tables.Dossier.N("Id")!.Value, ct) ?? tables;
    }
}
