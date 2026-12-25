using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// L'ANNUAIRE DES AVOCATS PAR NUMERO CNBF (lot 40 du plan-9ec7f16d, 25/12/2026) : la nouveaute de RIG v2 2026.6.5. L'API d'Infogreffe dit si un avocat est joignable au Tribunal digital
// par son numero CNBF ; elle est interrogee AVANT l'annuaire IDENUM (AnnuaireIdenum.cs), et suffit a elle seule.
//
// SOURCE (RIG v2 2026.6.5) : Outils\DLL\RigIDNUM\WSIdNum.cs (GetTribunalDigitalCnbf, _IsAvocatConnuDuTribunalDigital, _IsAvocatDuDestinataire), Outils\DLL\RigApiInfogreffe (le jeton OAuth, la
//   recherche, les adresses), RigParametreCnbf.cs (WS_CNBF_URL, WS_CNBF_AUTH, WS_CNBF_TOKEN_AUTH de RIG_PARAMETRE, base commune) ; l'ordre des deux annuaires : TreeViewDestinataire.CallIDENUM.
//   Memes requetes, memes reponses : tests\EchangesCheck\JudiciaireAnnuaire.cs, contre ce code compile tel quel.
// ETEINT PAR DEFAUT : sans Echanges:TribunalDigital:AnnuaireAvocats:Url, Identifiant et Secret, rien n'est appele. Le secret reste dans la configuration du serveur, jamais dans Git ni au journal.
// ECART : pas de cache d'un jour en base (IDNUM_SIREN.IDNSIREN_CNBF) : la question n'est posee qu'a l'envoi d'une case cochee.
// ============================================================

/// <summary>Url : la racine du service ; UrlJeton (facultatif) : l'adresse complete du jeton ; IdentifiantJeton et SecretJeton (facultatifs, tout ou rien) : le compte du seul jeton.</summary>
public sealed record ReglagesAnnuaireCnbf(string Url, string UrlJeton, string Identifiant, string Secret)
{
    public const string Section = "Echanges:TribunalDigital:AnnuaireAvocats";

    /// <summary>Null : l'annuaire des avocats n'est pas branche (RigParametreCnbf.IsRenseigne).</summary>
    public static ReglagesAnnuaireCnbf? Depuis(IConfiguration c)
    {
        string V(string cle) => c[$"{Section}:{cle}"]?.Trim() ?? "";
        var (identifiant, secret) = V("IdentifiantJeton").Length > 0 && V("SecretJeton").Length > 0 ? (V("IdentifiantJeton"), V("SecretJeton")) : (V("Identifiant"), V("Secret"));
        return V("Url").Length > 0 && identifiant.Length > 0 && secret.Length > 0 ? new(V("Url"), V("UrlJeton"), identifiant, secret) : null;
    }

    private const string Keycloak = "/apollon/keycloak", Api = "/apollon/utilisateur";

    /// <summary>InfogreffeUrls._Racine : une adresse deja complete est ramenee a sa racine.</summary>
    private string Racine
    {
        get
        {
            var racine = Url.TrimEnd('/');
            foreach (var chemin in new[] { Keycloak, Api })
                if (racine.EndsWith(chemin, StringComparison.OrdinalIgnoreCase)) return racine[..^chemin.Length].TrimEnd('/');
            return racine;
        }
    }

    internal string AdresseJeton => UrlJeton.Length > 0 ? UrlJeton : Racine + Keycloak + "/realms/infogreffe/protocol/openid-connect/token";
    internal string AdresseAvocats => Racine + Api + "/v1/utilisateurs/avocats/partenaire_externe";

    public override string ToString() => $"{nameof(ReglagesAnnuaireCnbf)} {{ Url = {Url}, Identifiant = {Identifiant} }}";
}

public sealed class AnnuaireCnbf(HttpClient http)
{
    private static readonly HttpClient Partage = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>Le jeton sert jusqu'a cinq secondes de sa fin ; un secret corrige en donne un autre.</summary>
    private static readonly ConcurrentDictionary<string, (string Jeton, DateTime Fin)> Jetons = new();

    public AnnuaireCnbf() : this(Partage) { }

    /// <summary>Le numero tel que RIG v2 le compare : sans blanc, en capitales.</summary>
    private static string Cle(string? cnbf) => (cnbf ?? "").Trim().Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();

    /// <summary>L'avocat <paramref name="d"/> est-il joignable par son numero ? Null : la question n'a pas ete posee, ou n'a pas eu de reponse (<c>Motif</c>).</summary>
    public async Task<(bool? Joignable, string? Motif)> ChercherAsync(ReglagesAnnuaireCnbf reglages, DestinataireAnnuaire d, CancellationToken ct)
    {
        if (d.Cnbf.Length == 0) return (null, null);
        var cle = Cle(d.Cnbf);
        if (cle.Length is 0 or > 6 || !cle.All(char.IsDigit)) return (null, $"Le numéro CNBF « {d.Cnbf} » n'est pas un entier de 6 chiffres au maximum.");
        try
        {
            var reponse = await RechercherAsync(reglages, cle, ct);
            if (!string.Equals(reponse?.has_resultats_avocats, "true", StringComparison.OrdinalIgnoreCase) || reponse!.data is not { Count: > 0 } avocats) return (false, null);
            return (avocats.Find(a => Cle(a.numero_cnbf_avocat) == cle) is { } avocat && EstLeDestinataire(avocat, d), null);
        }
        catch (Exception e) when (e is HttpRequestException or SerializationException or UriFormatException or InvalidOperationException or NotSupportedException || e is TaskCanceledException && !ct.IsCancellationRequested)
        {
            return (null, "L'annuaire des avocats ne répond pas" + (e is HttpRequestException { StatusCode: { } code } ? $" (HTTP {((int)code).ToString(CultureInfo.InvariantCulture)})." : "."));
        }
    }

    /// <summary>_IsAvocatDuDestinataire : un numero mal saisi designe un AUTRE avocat, bien reel ; le SIREN ou le nom doit concorder. Rien a comparer : le numero fait foi.</summary>
    private static bool EstLeDestinataire(Avocat a, DestinataireAnnuaire d)
    {
        var comparable = false;
        if (!string.IsNullOrWhiteSpace(d.Siren) && !string.IsNullOrWhiteSpace(a.siren_structure_exercice))
        {
            comparable = true;
            if (Chiffres(d.Siren) == Chiffres(a.siren_structure_exercice)) return true;
        }
        var nom = d.Nom.Length > 0 ? d.Nom : d.Designation;
        if (!string.IsNullOrWhiteSpace(nom) && !string.IsNullOrWhiteSpace(a.nom_avocat))
        {
            comparable = true;
            var (rig, infogreffe) = (Lettres(nom), Lettres(a.nom_avocat));
            if (rig.Length > 0 && infogreffe.Length > 0 && (rig.Contains(infogreffe, StringComparison.Ordinal) || infogreffe.Contains(rig, StringComparison.Ordinal))) return true;
        }
        return !comparable;
    }

    private static string Chiffres(string t) => string.Concat(t.Where(char.IsDigit));

    private static string Lettres(string t)
        => string.Concat(t.Trim().ToUpperInvariant().Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c)));

    // ================================================================================================= LES APPELS

    private async Task<Reponse?> RechercherAsync(ReglagesAnnuaireCnbf r, string cnbf, CancellationToken ct)
    {
        for (var essai = 1; ; essai++)
        {
            using var requete = new HttpRequestMessage(HttpMethod.Get, $"{r.AdresseAvocats}?cnb_id={Uri.EscapeDataString(cnbf)}");
            requete.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            requete.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await JetonAsync(r, ct));
            using var reponse = await http.SendAsync(requete, ct);
            // Un jeton perime entre-temps : un neuf, une seule fois.
            if (reponse.StatusCode == HttpStatusCode.Unauthorized && essai == 1) { Jetons.TryRemove(CleJeton(r), out _); continue; }
            reponse.EnsureSuccessStatusCode();
            return (Reponse?)new DataContractJsonSerializer(typeof(Reponse)).ReadObject(await reponse.Content.ReadAsStreamAsync(ct));
        }
    }

    private static string CleJeton(ReglagesAnnuaireCnbf r) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{r.AdresseJeton}\n{r.Identifiant}\n{r.Secret}")));

    private async Task<string> JetonAsync(ReglagesAnnuaireCnbf r, CancellationToken ct)
    {
        var cle = CleJeton(r);
        if (Jetons.TryGetValue(cle, out var garde) && DateTime.UtcNow < garde.Fin.AddSeconds(-5)) return garde.Jeton;
        using var corps = new ByteArrayContent(Encoding.UTF8.GetBytes($"client_id={Uri.EscapeDataString(r.Identifiant)}&client_secret={Uri.EscapeDataString(r.Secret)}&grant_type=client_credentials&scope=openid"));
        corps.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded");
        using var requete = new HttpRequestMessage(HttpMethod.Post, r.AdresseJeton) { Content = corps };
        requete.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var reponse = await http.SendAsync(requete, ct);
        reponse.EnsureSuccessStatusCode();
        if ((JetonRecu?)new DataContractJsonSerializer(typeof(JetonRecu)).ReadObject(await reponse.Content.ReadAsStreamAsync(ct)) is not { access_token: { Length: > 0 } jeton, expires_in: > 0 } recu)
            throw new InvalidOperationException("Jeton d'Infogreffe sans valeur ou sans durée.");
        Jetons[cle] = (jeton, DateTime.UtcNow.AddSeconds(recu.expires_in));
        return jeton;
    }

    /// <summary>Un secret ou une adresse changes : les jetons gardes ne servent plus (le banc repart d'un jeton neuf).</summary>
    internal static void OublierJetons() => Jetons.Clear();

#pragma warning disable IDE1006 // les noms des champs sont ceux du JSON
    [DataContract] internal sealed class JetonRecu { [DataMember] public string? access_token; [DataMember] public int expires_in; }
    [DataContract] internal sealed class Reponse { [DataMember] public int count; [DataMember] public string? has_resultats_avocats; [DataMember] public List<Avocat>? data; }
    [DataContract] internal sealed class Avocat { [DataMember] public string? nom_avocat; [DataMember] public string? prenom_avocat; [DataMember] public string? numero_cnbf_avocat; [DataMember] public string? siren_structure_exercice; }
#pragma warning restore IDE1006
}

/// <summary>Les deux annuaires dans l'ordre de RIG v2 (TreeViewDestinataire.CallIDENUM) : les avocats par CNBF d'abord, puis IDENUM pour TOUS, meme ceux que le CNBF a trouves.</summary>
public sealed record AnnuairesTribunalDigital(ReglagesAnnuaireIdenum? Idenum, ReglagesAnnuaireCnbf? Avocats)
{
    /// <summary>Null : aucun des deux n'est branche, la case du Tribunal digital reste figee.</summary>
    public static AnnuairesTribunalDigital? Depuis(IConfiguration c)
        => (ReglagesAnnuaireIdenum.Depuis(c), ReglagesAnnuaireCnbf.Depuis(c)) is var (idenum, avocats) && (idenum is not null || avocats is not null) ? new(idenum, avocats) : null;

    /// <summary>Joignable par son CNBF ou par IDENUM. Un annuaire en panne n'empeche pas l'autre ; aucun ne trouve : les motifs.</summary>
    public async Task<CompteTribunalDigital> ChercherAsync(string greffe, DestinataireAnnuaire d, CancellationToken ct)
    {
        var (parCnbf, motifCnbf) = Avocats is null ? (null, null) : await new AnnuaireCnbf().ChercherAsync(Avocats, d, ct);
        var compte = Idenum is null ? new CompteTribunalDigital(null, null, AnnuaireIdenum.SansCompte) : await new AnnuaireIdenum().ChercherAsync(Idenum, greffe, d, ct);
        // Le SIREN de l'avocat reste sur la ligne : l'envoi au portail l'exige toujours (TRIDEdiSortant.ExtraireRig).
        if (parCnbf == true) compte = new(d.Siren, compte.Idenum, null);
        else if (compte.Motif is { } motif && motifCnbf is not null) compte = compte with { Motif = $"{motif} {motifCnbf}" };
        return compte with { Cnbf = d.Cnbf.Length > 0 ? d.Cnbf : null, ParCnbf = parCnbf };
    }
}
