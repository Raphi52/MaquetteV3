using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Echanges;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Fnig;

/// <summary>
/// « VERIFIER » DEMANDE AU FICHIER NATIONAL DES INTERDITS DE GERER si la personne qu'on inscrit a une interdiction en cours. SOURCE (RIG v2, version 2026.6.6, fiche 1215) :
/// Bin Ult Dot Net\ULT_RCS_ADMIN_NET\Commun\VerificationFnig.cs et ULT\ULTD\ULT_DIRI_FNIG.cs ; AmiWsFNIG\SERVICE\FnigService.cs (GetPersonneJugements), TOOLS\ConvertionFnigHelper.cs (ConvertToUrlParameter).
///   - seulement les personnes que RIG v2 interroge au casier (AuCasierAsync) ; le premier prenom, puis un prenom de plus a chaque reponse multiple ;
///   - il manque un nom, un prenom, une naissance, le pays (ou, en France, la commune) : rien n'est demande ;
///   - une interdiction en cours, plusieurs inscrits ou un service muet AVERTISSENT et n'empechent rien ;
///   - une personne sans signalement n'est pas redemandee tant que son identite ne change pas (RIG v2 : le temoin du bouton) ; ici, pendant une heure.
/// ETEINTE PAR DEFAUT : « Echanges:FnigConsultation:Greffes » vide. L'adresse est celle des declarations (« Echanges:Fnig:Url »). Lot 23 du plan-30d57fd7, 31/12/2026.
/// </summary>
internal sealed class ConsultationFnig(IConfiguration configuration)
{
    internal const string CleGreffes = "Echanges:FnigConsultation:Greffes", CleUrl = "Echanges:Fnig:Url";

    /// <summary>Posee au demarrage du serveur (ModuleEchanges.Brancher) ; null dans un banc sans serveur : rien n'est demande.</summary>
    internal static ConsultationFnig? Service { get; set; }

    internal sealed record Personne(string Civilite, string Nom, string? Prenoms, DateTime? Naissance, string? Lieu, string? Pays);

    private static readonly HttpClient Client = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false, RequestHeaderEncodingSelector = (_, _) => Encoding.Latin1 })
        { Timeout = TimeSpan.FromSeconds(15) };
    private readonly ConcurrentDictionary<string, DateTime> sansSignalement = new();

    private bool Allumee(string greffe) => (configuration[CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(greffe, StringComparer.OrdinalIgnoreCase);

    /// <summary>« Vérifier » : ajoute a son message ce que le fichier dit de chaque personne. Un enregistrement n'appelle personne.</summary>
    internal static async Task SignalerAsync(GesteEnCours geste, IEnumerable<Personne> personnes, CancellationToken ct)
    {
        if (Service is not { } service || !geste.Demande.Verifier) return;
        if (await BodaccV2.CodeGreffeAsync(geste, ct) is not { } greffe || !service.Allumee(greffe.Trim())) return;
        foreach (var p in personnes)
            if (await service.AvertirAsync(geste, p, ct) is { } phrase) geste.Calculer(phrase);
    }

    private async Task<string?> AvertirAsync(GesteEnCours geste, Personne p, CancellationToken ct)
    {
        var url = configuration[CleUrl];
        var agent = geste.Agent.CompteWindows;
        var prenoms = (p.Prenoms ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(agent) || p.Nom.Trim().Length == 0 || prenoms.Length == 0 || p.Naissance is not { } naissance) return null;
        var pays = await UnAsync(geste, "SELECT TOP (1) RTRIM(CodeInfogreffe) FROM ref.Pays WHERE Code = @v", p.Pays?.Trim() ?? "", ct);
        if (pays is null) return null;
        var lieu = p.Pays?.Trim() == "FRA" ? await CommuneAsync(geste, p.Lieu?.Trim() ?? "", ct) : "";
        if (pays == "FR" && lieu.Length == 0) return null;

        var cle = string.Join('|', p.Nom, p.Prenoms, naissance.ToString("yyyyMMdd", CultureInfo.InvariantCulture), pays, lieu).ToUpperInvariant();
        if (sansSignalement.TryGetValue(cle, out var le) && DateTime.UtcNow - le < TimeSpan.FromHours(1)) return null;
        for (var n = 1; n <= prenoms.Length; n++)
        {
            var (jugement, plusieurs, erreur) = await DemanderAsync(url, agent, $"firstnames={E(string.Join(' ', prenoms.Take(n)))}&lastname={E(p.Nom.Trim())}&birthday[day]={naissance.Day}"
                + $"&birthday[month]={naissance.Month}&birthday[year]={naissance.Year}&countryBirthplace={E(pays)}&cityBirthplace={E(lieu)}", ct);
            if (plusieurs) continue;
            if (erreur) return "La consultation du Fichier National des Interdits de Gérer n'a pas abouti.";
            if (jugement is not null) return $"Attention : interdiction de gérer sur {p.Civilite} {p.Nom} {p.Prenoms}. {jugement}";
            sansSignalement[cle] = DateTime.UtcNow;
            return null;
        }
        return $"Il existe plusieurs inscrits au FNIG pour ce dirigeant ({p.Nom} {p.Prenoms}) avec les informations renseignées. Essayez de renseigner tous les prénoms.";
        static string E(string v) => Uri.EscapeDataString(v);
    }

    /// <summary>Le dernier jugement en cours de la personne (actif, non annule) ; ou plusieurs inscrits repondent ; ou la reponse n'en est pas une.</summary>
    private static async Task<(string? Jugement, bool Plusieurs, bool Erreur)> DemanderAsync(string url, string agent, string criteres, CancellationToken ct)
    {
        try
        {
            using var requete = new HttpRequestMessage(HttpMethod.Get, url.TrimEnd('/') + "/api/judgments?" + criteres);
            requete.Headers.TryAddWithoutValidation("X-AUTH-USERNAME", agent);
            requete.Headers.TryAddWithoutValidation("Accept", "application/json");
            using var reponse = await Client.SendAsync(requete, ct);
            var texte = await reponse.Content.ReadAsStringAsync(ct);
            if (reponse.StatusCode == HttpStatusCode.NoContent || ((int)reponse.StatusCode < 300 && texte.Contains("existe pas", StringComparison.OrdinalIgnoreCase))) return (null, false, false);
            if ((int)reponse.StatusCode < 300 && texte.Contains("affinez", StringComparison.OrdinalIgnoreCase)) return (null, true, false);
            if (reponse.StatusCode != HttpStatusCode.OK) return (null, false, true);
            using var doc = JsonDocument.Parse(texte);
            string? trouve = null;
            foreach (var j in doc.RootElement[0].GetProperty("judgments").EnumerateArray())
                if (j.GetProperty("active").GetBoolean() && !j.GetProperty("cancel").GetBoolean())
                    trouve = $"Jugement de type {Texte(j, "prohibitionTypeLabel")} sur la période du {Jour(j, "prohibitionStartDate")} au {Jour(j, "prohibitionEndDate")} {Texte(j, "sanction")}".TrimEnd();
            return (trouve, false, false);
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            EcrivainsEcrans.Journal?.LogError(e, "Consultation du FNIG en échec");
            return (null, false, true);
        }
        static string Texte(JsonElement j, string nom) => j.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        static string Jour(JsonElement j, string nom) => DateTime.TryParse(Texte(j, nom), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : "";
    }

    /// <summary>COMMUNE.GetCommuneMinFnig (COMMUNE.cs:307-321) : le nom accentue de la table des communes, sinon le nom saisi en minuscules a majuscule initiale.</summary>
    private static async Task<string> CommuneAsync(GesteEnCours geste, string nom, CancellationToken ct)
    {
        if (nom.Length == 0) return "";
        nom = nom.Replace('-', ' ').Replace('\'', ' ');
        if (nom.StartsWith("ST ", StringComparison.OrdinalIgnoreCase)) nom = "SAINT " + nom[3..];
        else if (nom.StartsWith("STE ", StringComparison.OrdinalIgnoreCase)) nom = "SAINTE " + nom[4..];
        return await UnAsync(geste, "SELECT TOP (1) RTRIM(NomMinuscule) FROM ref.Commune WHERE Nom = @v ORDER BY CASE WHEN EstPerime = 0 THEN 1 ELSE 2 END", nom, ct)
            ?? MentionsOfficeV2.MajusculePremiereLettreMots(nom, true);
    }

    private static async Task<string?> UnAsync(GesteEnCours geste, string sql, string valeur, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@v", valeur));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) && r.GetString(0).Trim() is { Length: > 0 } lu ? lu : null;
    }
}
