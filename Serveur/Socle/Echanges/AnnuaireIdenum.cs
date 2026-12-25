using System.Globalization;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using RigV3.Contrats.Socle;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// L'ANNUAIRE DES COMPTES DU TRIBUNAL DIGITAL (« MonIdenum », lot 29 du plan-9ec7f16d, 25/12/2026) : un destinataire y a-t-il un compte ? Une edition ne se destine au
// portail qu'a cette condition (EcrivainEditionsAttente.cs).
//
// SOURCE (RIG v2) : Outils\DLL\RigIDNUM\WSIdNum.cs (les controles, les noms nettoyes, la personne demandee dans les deux sens) et
//   Judiciaire\DLL\InfogreffeWebService\MonIdenum (la requete et sa reponse) ; meme requete, octet pour octet (tests\EchangesCheck\JudiciaireAnnuaire.cs).
// ETEINT PAR DEFAUT : sans Echanges:TribunalDigital:Annuaire:Url, rien n'est appele et la case reste figee. La cle est un secret : dans la configuration du serveur, jamais
//   dans Git ni dans un journal.
// ECART : ni cache en memoire ni table de cache (IDNUM_SIREN, IDNUM_PERSONNE) : la question n'est posee qu'a l'envoi d'une case cochee.
// ============================================================

/// <summary>GRF_WS_IDNUM_INVERSE_URL, _CODE_SERVICE, _CLEF_API et _VERSION de la base commune de RIG v2.</summary>
public sealed record ReglagesAnnuaireIdenum(string Url, string Service, string Cle, string Version)
{
    public const string Section = "Echanges:TribunalDigital:Annuaire";

    /// <summary>Null : l'annuaire n'est pas branche.</summary>
    public static ReglagesAnnuaireIdenum? Depuis(IConfiguration c)
        => c[Section + ":Url"]?.Trim() is { Length: > 0 } url ? new(url, c[Section + ":Service"] ?? "", c[Section + ":Cle"] ?? "", c[Section + ":Version"] ?? "") : null;
}

/// <summary>Ce que RIG v2 sait d'un destinataire pour l'annuaire : son SIREN, sinon son nom, sa naissance, son telephone et son courriel (DestinatairesEditionsLot2.ENTITE).</summary>
public sealed record DestinataireAnnuaire(string Siren, string Nom = "", string Prenom = "", DateTime? Naissance = null, string Telephone = "", string Courriel = "")
{
    /// <summary>Un avocat : son numero CNBF (MNDTR_NUMERO_CNBF) et le nom que porte l'edition, que l'annuaire des avocats rapproche du sien (AnnuaireCnbf.cs).</summary>
    public string Cnbf { get; init; } = "";
    public string Designation { get; init; } = "";
}

/// <summary>La reponse : le SIREN ou l'identifiant IDENUM du compte ; sinon pourquoi il n'y en a pas.</summary>
public sealed record CompteTribunalDigital(string? Siren, string? Idenum, string? Motif)
{
    /// <summary>DETD_CNBF et DETD_IS_TD_CNBF : le numero de l'avocat, et s'il est joignable par lui (null : l'annuaire des avocats n'a pas repondu).</summary>
    public string? Cnbf { get; init; }
    public bool? ParCnbf { get; init; }
}

public sealed class AnnuaireIdenum(HttpClient http)
{
    internal const string SansCompte = "Le destinataire n'a pas de compte au Tribunal digital.";
    private const string RetourOk = "1000", FormatDate = "yyyy-MM-dd";

    private static readonly HttpClient Partage = new(new SocketsHttpHandler { AllowAutoRedirect = true, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(15) };

    public AnnuaireIdenum() : this(Partage) { }

    /// <summary>GetMonIdenum : un refus de l'annuaire, une panne ou un delai depasse se disent ; rien n'est alors destine au portail.</summary>
    public async Task<CompteTribunalDigital> ChercherAsync(ReglagesAnnuaireIdenum reglages, string greffe, DestinataireAnnuaire d, CancellationToken ct)
    {
        var siren = d.Siren.Length == 9 ? d.Siren : d.Siren.Trim().Replace(" ", "", StringComparison.Ordinal);
        if ((siren.Length > 0 ? ControleSiren(siren) : ControlePersonne(d)) is { } motif) return new(null, null, motif + ".");
        List<Personne> personnes = siren.Length > 0 ? [] : Personnes(d);
        Reponse? lue;
        try
        {
            using var corps = new ByteArrayContent(Ecrire(new Requete
            {
                identifiants = new Identifiants { code_service = reglages.Service, cle_api = reglages.Cle, code_greffe = greffe, version = reglages.Version },
                demande = new Demande { sirens = siren.Length > 0 ? [new Siren { siren = siren }] : [], personnes = personnes },
            }));
            corps.Headers.TryAddWithoutValidation("Content-Type", "application/json");
            using var reponse = await http.PostAsync(reglages.Url, corps, ct);
            // Une requete refusee (400) dit pourquoi dans le meme JSON ; toute autre erreur n'est pas une reponse de l'annuaire.
            if (reponse.StatusCode != HttpStatusCode.OK && reponse.Content.Headers.ContentType?.MediaType?.Contains("json", StringComparison.OrdinalIgnoreCase) != true)
                return new(null, null, $"L'annuaire du Tribunal digital a répondu {(int)reponse.StatusCode}.");
            lue = (Reponse?)new DataContractJsonSerializer(typeof(Reponse)).ReadObject(await reponse.Content.ReadAsStreamAsync(ct));
        }
        catch (Exception e) when (e is HttpRequestException or SerializationException or UriFormatException or InvalidOperationException || e is TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new(null, null, "L'annuaire du Tribunal digital ne répond pas.");
        }
        if (lue?.acquitement?.statut != RetourOk) return new(null, null, $"L'annuaire du Tribunal digital refuse la demande ({lue?.acquitement?.statut} {lue?.acquitement?.message}).");
        if (siren.Length > 0) return lue.reponse?.sirens?.Any(s => s.siren == siren && s.has_user_account) == true ? new(siren, null, null) : new(null, null, SansCompte);
        var compte = lue.reponse?.personnes?.FirstOrDefault(p => p.has_user_account && !string.IsNullOrEmpty(p.guid) && personnes.Exists(q => q.nom_naissance == p.nom_naissance
            && q.premier_prenom == p.premier_prenom && q.date_naissance == p.date_naissance));
        return compte is null ? new(null, null, SansCompte) : new(null, compte.guid, null);
    }

    // ================================================================================================= LES CONTROLES DE WSIdNum

    private static string? ControleSiren(string siren)
    {
        if (siren.Length != 9) return "Le siren ne comporte pas 9 chiffres";
        if (!siren.All(char.IsAsciiDigit)) return "Le siren comprend des caractères non autorisés";
        var somme = 0;
        for (var i = 0; i < 9; i++) somme += i % 2 == 0 ? siren[i] - '0' : (siren[i] - '0') * 2 is var x && x > 9 ? x - 9 : x;
        return somme % 10 == 0 ? null : "Le siren n'est pas valide";
    }

    private static string? ControlePersonne(DestinataireAnnuaire d)
    {
        var (nom, prenom, tel, courriel) = (Nom(d.Nom, d.Prenom), Prenom(d.Nom, d.Prenom), Telephone(d.Telephone), Courriel(d.Courriel));
        return string.IsNullOrWhiteSpace(nom) ? "Le nom de la personne n'a pas été défini"
            : nom.Length > 70 ? "Le nom de la personne est anormalement long"
            : string.IsNullOrWhiteSpace(prenom) ? "Le prénom de la personne n'a pas été défini"
            : prenom.Length > 70 ? "Le prénom de la personne est anormalement long"
            : courriel.Length == 0 && tel.Length == 0 ? "Le téléphone ou le courriel doit être défini"
            : courriel.Length > 0 && AdresseCourriel.PremiereFausse(courriel) is not null ? "Le courriel n'est pas valide"
            : tel.Length > 0 && !(tel.Length == 12 && tel[0] == '+' && tel.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0) ? "Le téléphone n'est pas valide"
            : d.Naissance is not { Year: >= 1900 and <= 9000 } ? "Date de naissance non définie" : null;
    }

    /// <summary>_PersonnesAdd : la personne, puis la meme au nom et prenom inverses (le greffe les saisit dans un seul champ).</summary>
    private static List<Personne> Personnes(DestinataireAnnuaire d)
    {
        var mots = d.Nom.Trim().Split(' ');
        return [Une(d.Nom, d.Prenom), d.Prenom.Length > 0 ? Une(d.Prenom, d.Nom) : mots.Length > 1 ? Une(mots[1], mots[0]) : Une(d.Nom, "")];
        Personne Une(string nom, string prenom) => new()
        {
            nom_naissance = Nom(nom, prenom), premier_prenom = Prenom(nom, prenom), date_naissance = d.Naissance!.Value.ToString(FormatDate, CultureInfo.InvariantCulture),
            email = Courriel(d.Courriel), telephone = Telephone(d.Telephone),
        };
    }

    /// <summary>_FiltrerNom : sans prenom, le premier mot ; ni chiffre ni signe.</summary>
    private static string Nom(string nom, string prenom) => Net(prenom.Length == 0 && nom.Contains(' ', StringComparison.Ordinal) ? nom.Split(' ')[0] : nom).Trim();

    /// <summary>_FiltrerPrenom : sans prenom, le deuxieme mot du nom ; le premier prenom seulement.</summary>
    private static string Prenom(string nom, string prenom) => Net(prenom.Length == 0 && nom.Contains(' ', StringComparison.Ordinal) ? nom.Split(' ')[1] : prenom).Trim().Split(' ')[0];

    private static string Net(string t) => Regex.Replace(Regex.Replace(WebUtility.HtmlDecode(t).Replace("&crlf;", " ", StringComparison.Ordinal), "[ ][ ]+", " "), "[0-9#?,;:/\\!§µ%()~£$]+", "");

    private static string Telephone(string tel)
    {
        tel = Regex.Replace(tel, "[^0-9+]*", "");
        return tel.StartsWith('0') ? "+33" + tel[1..].Replace("+", "", StringComparison.Ordinal) : tel.StartsWith('+') ? "+" + tel[1..].Replace("+", "", StringComparison.Ordinal) : tel;
    }

    private static string Courriel(string courriel) => Regex.Replace(courriel.Trim(), "[^-0-9a-zA-Z._@]*", "");

    private static byte[] Ecrire(Requete r)
    {
        using var flux = new MemoryStream();
        new DataContractJsonSerializer(typeof(Requete)).WriteObject(flux, r);
        return flux.ToArray();
    }

    // ================================================================================================= LES MESSAGES (MonIdenumJson.cs)
#pragma warning disable IDE1006 // les noms des champs sont ceux du JSON
    [DataContract] internal sealed class Requete { [DataMember(Order = 1)] public Identifiants? identifiants; [DataMember(Order = 2)] public Demande? demande; }
    [DataContract] internal sealed class Identifiants { [DataMember] public string? code_service; [DataMember] public string? cle_api; [DataMember] public string? code_greffe; [DataMember] public string? version; }
    [DataContract] internal sealed class Demande { [DataMember(Order = 1)] public List<Siren>? sirens; [DataMember(Order = 2)] public List<Personne>? personnes; }
    [DataContract] internal sealed class Siren { [DataMember] public string? siren; [DataMember(EmitDefaultValue = false)] public bool has_user_account; }
    [DataContract]
    internal sealed class Personne
    {
        [DataMember] public string? nom_naissance;
        [DataMember] public string? premier_prenom;
        [DataMember] public string? date_naissance;
        [DataMember(EmitDefaultValue = false)] public string? email;
        [DataMember(EmitDefaultValue = false)] public string? telephone;
        [DataMember(EmitDefaultValue = false)] public bool has_user_account;
        [DataMember(EmitDefaultValue = false)] public string? guid;
    }
    [DataContract] internal sealed class Reponse { [DataMember] public Acquitement? acquitement; [DataMember] public Resultats? reponse; }
    [DataContract] internal sealed class Acquitement { [DataMember] public string? statut; [DataMember] public string? message; }
    [DataContract] internal sealed class Resultats { [DataMember] public List<Siren>? sirens; [DataMember] public List<Personne>? personnes; }
#pragma warning restore IDE1006
}
