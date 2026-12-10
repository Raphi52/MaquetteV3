using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace RigV3Desktop.Pont;

/// <summary>
/// Ce qu'une adresse a repondu a la recherche : au ping, sur les ports sondes (<see cref="RechercheReseau.PortsSondes"/>), son nom dans
/// le DNS, le titre et l'en-tete « Server » de sa page web, son modele eSCL (le protocole de numerisation reseau : « pwg:MakeAndModel »)
/// et sa description SNMP (sysDescr). Chaque champ est null quand l'appareil ne l'a pas rendu.
/// </summary>
public sealed record SondeAdresse(string Adresse, bool Ping, int[] PortsOuverts, string? NomReseau = null, string? TitreWeb = null,
                                  string? ServeurWeb = null, string? Escl = null, string? Snmp = null)
{
    /// <summary>L'adresse a repondu a quelque chose (ping ou un port) : un appareil est la.</summary>
    public bool Presente => Ping || PortsOuverts.Length > 0;
}

/// <summary>Ce que la recherche a reconnu d'une adresse : sa sorte (<see cref="RechercheReseau.Scanner"/>...), son modele, ce qu'elle sert.</summary>
public sealed record Reconnaissance(string Sorte, string? Modele, string[] Services);

/// <summary>Une plage d'adresses IPv4 a parcourir, bornes comprises, et le texte qui l'a donnee (« 172.20.4.0/22 »).</summary>
public sealed record PlageAdresses(string Texte, uint Debut, uint Fin)
{
    public long Nombre => (long)Fin - Debut + 1;
}

/// <summary>
/// LA RECHERCHE DES SCANNERS ET DES IMPRIMANTES SUR LE RESEAU, pour l'ecran « Parametres » (Pont/EcranParametres.cs ; demande du
/// 10/12/2026 : l'option B -- parcourir la plage d'adresses du greffe --, « plus bouton pour lancer un scan des scanners et
/// imprimantes »).
///
/// POURQUOI UN PARCOURS ET PAS LA DECOUVERTE DE WINDOWS : en production l'application tourne sur le serveur a distance du greffe,
/// relie par VPN ; les annonces des appareils (WSD, mDNS) ne traversent pas le VPN, et un Canon DR-S150 allume ne s'annonce pas
/// (notes du Brain du 09/12/2026, 172.20.5.27). La recherche interroge donc chaque adresse des plages, depuis CE poste :
///   1. PRESENCE, bornee : un ping (<see cref="DelaiPing"/>), PUIS une connexion TCP sur <see cref="PortsSondes"/> (<see cref="DelaiPort"/>) ;
///      une adresse qui ne repond a rien est ecartee (une imprimante qui refuse le ping repond sur 9100). Le ping D'ABORD : sur le
///      reseau local, Windows doit trouver l'adresse materielle de l'appareil (ARP) avant son premier paquet ; le ping la fait trouver,
///      meme quand l'appareil ne repond pas au ping. Mesure le 10/12/2026 sur 172.20.4.0/22 avec ping et ports ENSEMBLE a 800/700 ms : le
///      premier passage voyait 64 autres appareils et des imprimantes sans leur port 9100 ni leur page web, le second 236 et tous leurs ports ;
///   2. RECONNAISSANCE, pour les adresses presentes seulement : nom DNS inverse, page web (titre, « Server »), eSCL
///      (/eSCL/ScannerCapabilities) et SNMP v1 « public » (sysDescr, 1.3.6.1.2.1.1.1.0), chacun borne ;
///   3. <see cref="Reconnaitre"/> : imprimante si un port d'impression repond (9100 RAW, 631 IPP, 515 LPD), scanner si eSCL repond
///      ou si un nom de scanner se lit (DR-S150, imageFORMULA, ScanSnap...), multifonction si les deux. La reconnaissance d'un
///      Canon DR-S150 par sa page web est DEDUITE de ses fiches, pas mesuree : aucun DR-S150 ne repondait depuis le poste d'Amitel.
/// Les plages proposees (<see cref="PlagesProposees"/>) : le reseau de chaque carte du poste qui a une passerelle (bornee a /22), puis
/// le /24 de chaque adresse deja connue (scanners du greffe, ports des imprimantes de Windows). Au plus <see cref="MaxAdresses"/>.
/// Aucun proxy : un proxy d'entreprise ne joint pas le reseau local.
/// </summary>
public static partial class RechercheReseau
{
    public const string Scanner = "Scanner", Imprimante = "Imprimante", Multifonction = "Multifonction", Autre = "Autre";

    /// <summary>Les ports sondes : page web (80, 443), impression RAW (9100), IPP (631), LPD (515).</summary>
    public static readonly int[] PortsSondes = [80, 443, 9100, 631, 515];

    /// <summary>Le port de l'impression directe (RAW, HP JetDirect) : celui du port TCP/IP standard de Windows.</summary>
    public const int PortRaw = 9100;

    private static readonly int[] PortsImpression = [PortRaw, 631, 515];

    public static readonly TimeSpan DelaiPing = TimeSpan.FromMilliseconds(1500);
    public static readonly TimeSpan DelaiPort = TimeSpan.FromMilliseconds(1000);

    /// <summary>Le nombre d'adresses sondees ensemble : 1 022 adresses en une dizaine de secondes (2,5 s au plus chacune).</summary>
    public const int Parallelisme = 256;
    public static readonly TimeSpan DelaiReconnaissance = TimeSpan.FromMilliseconds(2500);

    /// <summary>Le plus d'adresses qu'une recherche parcourt (quatre /22).</summary>
    public const int MaxAdresses = 4096;

    /// <summary>Le plus petit prefixe accepte (/22 = 1 022 adresses) : au-dela, la plage se decoupe.</summary>
    public const int PrefixeMin = 22;

    // ---------------------------------------------------------------- les plages

    public static uint EnNombre(IPAddress a) => BinaryPrimitives.ReadUInt32BigEndian(a.GetAddressBytes());

    public static IPAddress EnAdresse(uint n)
    {
        var o = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(o, n);
        return new IPAddress(o);
    }

    private static bool Ipv4(string texte, out IPAddress adresse)
        => IPAddress.TryParse(texte, out adresse!) && adresse.AddressFamily == AddressFamily.InterNetwork && texte.Count(c => c == '.') == 3;

    /// <summary>
    /// Lit une plage : « 172.20.4.0/22 » (de /22 a /32 ; sans l'adresse du reseau ni celle de diffusion jusqu'a /30), « 172.20.5.10-60 »
    /// (le dernier nombre varie) ou une adresse seule. Null et <paramref name="erreur"/> sinon.
    /// </summary>
    public static PlageAdresses? LirePlage(string texte, out string? erreur)
    {
        erreur = null;
        var t = (texte ?? "").Trim();
        var barre = t.IndexOf('/');
        if (barre > 0)
        {
            if (!Ipv4(t[..barre], out var reseau) || !int.TryParse(t[(barre + 1)..], out var prefixe) || prefixe is < 0 or > 32)
                return Refus(t, "écrivez une adresse suivie de /22 à /32 (172.20.4.0/22)", out erreur);
            if (prefixe < PrefixeMin)
                return Refus(t, $"plage trop grande (/{prefixe}) : /{PrefixeMin} au plus large, soit 1 022 adresses", out erreur);
            var masque = prefixe == 0 ? 0u : uint.MaxValue << (32 - prefixe);
            var debut = EnNombre(reseau) & masque;
            var fin = debut | ~masque;
            return prefixe <= 30 ? new(t, debut + 1, fin - 1) : new(t, debut, fin);
        }
        var tiret = t.LastIndexOf('-');
        if (tiret > 0)
        {
            if (!Ipv4(t[..tiret], out var depart) || !byte.TryParse(t[(tiret + 1)..], out var dernier) || dernier < depart.GetAddressBytes()[3])
                return Refus(t, "écrivez une adresse puis le dernier nombre (172.20.5.10-60)", out erreur);
            var d = EnNombre(depart);
            return new(t, d, (d & 0xFFFFFF00u) | dernier);
        }
        if (Ipv4(t, out var seule)) return new(t, EnNombre(seule), EnNombre(seule));
        return Refus(t, "ce n'est pas une adresse IPv4", out erreur);
    }

    private static PlageAdresses? Refus(string texte, string pourquoi, out string? erreur)
    {
        erreur = $"« {texte} » : {pourquoi}.";
        return null;
    }

    /// <summary>
    /// Lit les plages ecrites (separees par des virgules, des points-virgules ou des espaces), sans doublon d'adresse. Les erreurs
    /// disent chaque morceau refuse ; au-dela de <see cref="MaxAdresses"/>, la recherche est refusee entiere.
    /// </summary>
    public static (PlageAdresses[] Plages, string[] Erreurs) LirePlages(string texte)
    {
        var plages = new List<PlageAdresses>();
        var erreurs = new List<string>();
        foreach (var morceau in (texte ?? "").Split([',', ';', ' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (LirePlage(morceau, out var erreur) is { } p) plages.Add(p);
            else erreurs.Add(erreur!);
        }
        if (plages.Count == 0 && erreurs.Count == 0) erreurs.Add("Aucune plage d'adresses à parcourir.");
        var nombre = plages.Sum(p => p.Nombre);
        if (nombre > MaxAdresses) erreurs.Add($"{nombre} adresses : la recherche en parcourt {MaxAdresses} au plus.");
        return ([.. plages], [.. erreurs]);
    }

    /// <summary>Toutes les adresses des plages, une fois chacune, dans l'ordre des plages.</summary>
    public static IPAddress[] Adresses(IEnumerable<PlageAdresses> plages)
    {
        var vues = new HashSet<uint>();
        var toutes = new List<IPAddress>();
        foreach (var p in plages)
            for (var a = p.Debut; a <= p.Fin && a >= p.Debut; a++)
                if (vues.Add(a)) toutes.Add(EnAdresse(a));
        return [.. toutes];
    }

    /// <summary>
    /// Les plages a proposer : le reseau de chaque carte (<paramref name="cartes"/> : adresse et longueur de prefixe), borne a /22 --
    /// un reseau plus large ne garde que le /24 de la carte --, puis le /24 de chaque adresse <paramref name="connues"/> que ces reseaux
    /// ne couvrent pas. Sans doublon, dans cet ordre.
    /// </summary>
    public static string[] PlagesProposees(IEnumerable<(IPAddress Adresse, int Prefixe)> cartes, IEnumerable<string> connues)
    {
        var plages = new List<PlageAdresses>();
        void Ajouter(string texte)
        {
            if (LirePlage(texte, out _) is { } p && !plages.Any(x => x.Debut <= p.Debut && p.Fin <= x.Fin)) plages.Add(p);
        }
        foreach (var (adresse, prefixe) in cartes)
        {
            var n = EnNombre(adresse);
            var garde = prefixe >= PrefixeMin && prefixe <= 30 ? prefixe : 24;
            Ajouter($"{EnAdresse(n & (uint.MaxValue << (32 - garde)))}/{garde}");
        }
        foreach (var a in connues)
            if (Ipv4(a, out var ip)) Ajouter($"{EnAdresse(EnNombre(ip) & 0xFFFFFF00u)}/24");
        return [.. plages.Select(p => p.Texte)];
    }

    /// <summary>
    /// Les cartes reseau du poste qui menent quelque part : en service, ni boucle locale ni tunnel, avec une passerelle IPv4 (une carte
    /// virtuelle -- Hyper-V, WSL -- n'en a pas), hors adresses automatiques 169.254.x.x.
    /// </summary>
    public static (IPAddress Adresse, int Prefixe)[] CartesDuPoste()
    {
        try
        {
            return [.. NetworkInterface.GetAllNetworkInterfaces()
                .Where(c => c.OperationalStatus == OperationalStatus.Up
                            && c.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .Select(c => c.GetIPProperties())
                .Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                .SelectMany(p => p.UnicastAddresses)
                .Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork && !u.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
                .Select(u => (u.Address, u.PrefixLength))];
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }

    // ---------------------------------------------------------------- la reconnaissance

    [GeneratedRegex(@"\b(DR-[A-Z]{0,2}\d{3,4}[A-Z]{0,3}|imageFORMULA|ScanSnap|fi-\d{4}[A-Z]?|ScanFront|Scanner)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NomDeScanner();

    [GeneratedRegex(@"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Titre();

    [GeneratedRegex(@"<(?:\w+:)?MakeAndModel>(.*?)</(?:\w+:)?MakeAndModel>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex ModeleEscl();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Blancs();

    /// <summary>
    /// La signature d'un SYSTEME dans une description SNMP : l'agent SNMP de Windows (« Hardware: Intel64 Family 6 ... Software: Windows »),
    /// Linux, VMware. Mesure le 10/12/2026 sur le reseau d'Amitel : des serveurs Windows (rigbatch2, rigapp23, srvlyoncanon) ouvrent le
    /// port LPD (515, service d'impression LPD de Windows) sans etre des imprimantes.
    /// </summary>
    [GeneratedRegex(@"^Hardware:|Software: Windows|\bWindows\b|\bLinux\b|VMware", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Systeme();

    /// <summary>Le texte d'une page ou d'une reponse, sur une ligne, sans entites HTML ; null s'il est vide.</summary>
    public static string? Net(string? texte, int longueur = 120)
    {
        if (string.IsNullOrWhiteSpace(texte)) return null;
        var t = Blancs().Replace(WebUtility.HtmlDecode(texte), " ").Trim();
        return t.Length == 0 ? null : t.Length > longueur ? t[..longueur].TrimEnd() + "…" : t;
    }

    /// <summary>Le titre d'une page HTML, ou null.</summary>
    public static string? TitreDe(string html) => Titre().Match(html ?? "") is { Success: true } m ? Net(m.Groups[1].Value) : null;

    /// <summary>Le modele d'une reponse eSCL ScannerCapabilities, « » si elle n'en dit pas ; null si ce n'en est pas une.</summary>
    public static string? EsclDe(string xml)
        => xml?.Contains("ScannerCapabilities", StringComparison.Ordinal) == true
            ? ModeleEscl().Match(xml) is { Success: true } m ? Net(m.Groups[1].Value) ?? "" : ""
            : null;

    /// <summary>
    /// Ce qu'une adresse sondee est : la regle est dans l'en-tete de la classe. Un SYSTEME (Windows, Linux : <see cref="Systeme"/>) qui
    /// n'ouvre que LPD n'est pas une imprimante -- un serveur d'impression Windows le sert --, seuls 9100 et 631 le font imprimante.
    /// </summary>
    public static Reconnaissance Reconnaitre(SondeAdresse s)
    {
        var systeme = s.Snmp is not null && Systeme().IsMatch(s.Snmp);
        var impression = s.PortsOuverts.Any(p => PortsImpression.Contains(p) && !(systeme && p == 515));
        var textes = new[] { s.TitreWeb, s.ServeurWeb, s.Snmp, s.Escl, s.NomReseau }.OfType<string>().ToArray();
        var nomScanner = textes.Select(t => NomDeScanner().Match(t)).FirstOrDefault(m => m.Success);
        var scanner = s.Escl is not null || nomScanner is not null;
        var sorte = impression && scanner ? Multifonction : impression ? Imprimante : scanner ? Scanner : Autre;

        var services = new List<string>();
        if (s.Ping) services.Add("ping");
        if (s.PortsOuverts.Contains(80) || s.PortsOuverts.Contains(443)) services.Add("page web");
        if (s.PortsOuverts.Contains(9100)) services.Add("impression RAW (9100)");
        if (s.PortsOuverts.Contains(631)) services.Add("IPP (631)");
        if (s.PortsOuverts.Contains(515)) services.Add("LPD (515)");
        if (s.Escl is not null) services.Add("numérisation eSCL");
        if (s.Snmp is not null) services.Add("SNMP");

        // Le modele : eSCL le dit exactement ; sinon la description SNMP jusqu'a sa premiere virgule (une carte HP JetDirect y met
        // « HP ETHERNET MULTI-ENVIRONMENT,ROM none,JETDIRECT,... »), hors description d'un systeme ; puis le titre de la page web.
        var snmp = systeme ? null : s.Snmp?.Split(',')[0];
        var modele = new[] { s.Escl, snmp, s.TitreWeb }.Select(t => Net(t, 80)).FirstOrDefault(t => t is not null);
        return new(sorte, modele, [.. services]);
    }

    // ---------------------------------------------------------------- SNMP v1, sysDescr

    /// <summary>L'OID de sysDescr.0 (1.3.6.1.2.1.1.1.0), encode BER.</summary>
    private static readonly byte[] OidSysDescr = [0x2B, 0x06, 0x01, 0x02, 0x01, 0x01, 0x01, 0x00];

    /// <summary>Un element BER : son type, sa longueur (forme courte ou longue), son contenu.</summary>
    public static byte[] Tlv(byte type, params byte[][] contenu)
    {
        var corps = contenu.SelectMany(c => c).ToArray();
        var longueur = corps.Length < 0x80 ? [(byte)corps.Length]
            : corps.Length < 0x100 ? new byte[] { 0x81, (byte)corps.Length }
            : [0x82, (byte)(corps.Length >> 8), (byte)corps.Length];
        return [type, .. longueur, .. corps];
    }

    /// <summary>La requete SNMP v1 GetRequest de sysDescr.0, communaute « public », numero <paramref name="numero"/>.</summary>
    public static byte[] RequeteSnmp(int numero)
    {
        var id = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(id, numero);
        return Tlv(0x30,
            Tlv(0x02, [0x00]),
            Tlv(0x04, Encoding.ASCII.GetBytes("public")),
            Tlv(0xA0, Tlv(0x02, id), Tlv(0x02, [0x00]), Tlv(0x02, [0x00]),
                Tlv(0x30, Tlv(0x30, Tlv(0x06, OidSysDescr), Tlv(0x05)))));
    }

    /// <summary>
    /// Le texte de sysDescr d'une reponse SNMP (GetResponse, sans erreur, la valeur en OCTET STRING), ou null pour toute autre
    /// reponse -- tronquee, d'erreur, d'un autre type.
    /// </summary>
    public static string? ReponseSnmp(byte[] octets)
    {
        try
        {
            var pos = 0;
            (byte Type, int Debut, int Longueur) Lire(ref int p)
            {
                var type = octets[p++];
                int l = octets[p++];
                if (l >= 0x80)
                {
                    var n = l & 0x7F;
                    if (n is 0 or > 2) throw new FormatException();
                    l = 0;
                    for (var i = 0; i < n; i++) l = (l << 8) | octets[p++];
                }
                if (p + l > octets.Length) throw new FormatException();
                return (type, p, l);
            }
            var message = Lire(ref pos);
            if (message.Type != 0x30) return null;
            var version = Lire(ref pos); pos = version.Debut + version.Longueur;
            var communaute = Lire(ref pos); pos = communaute.Debut + communaute.Longueur;
            var pdu = Lire(ref pos);
            if (pdu.Type != 0xA2) return null;
            var numero = Lire(ref pos); pos = numero.Debut + numero.Longueur;
            var erreur = Lire(ref pos);
            if (erreur.Longueur != 1 || octets[erreur.Debut] != 0) return null;
            pos = erreur.Debut + erreur.Longueur;
            var index = Lire(ref pos); pos = index.Debut + index.Longueur;
            Lire(ref pos); // la liste
            Lire(ref pos); // la variable
            var oid = Lire(ref pos);
            if (oid.Type != 0x06 || !octets.AsSpan(oid.Debut, oid.Longueur).SequenceEqual(OidSysDescr)) return null;
            pos = oid.Debut + oid.Longueur;
            var valeur = Lire(ref pos);
            return valeur.Type == 0x04 ? Net(Encoding.UTF8.GetString(octets, valeur.Debut, valeur.Longueur)) : null;
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException or ArgumentException)
        {
            return null;
        }
    }

    // ---------------------------------------------------------------- les sondes

    private static readonly HttpClient Web = new(new SocketsHttpHandler
    {
        UseProxy = false,
        AllowAutoRedirect = true,
        MaxAutomaticRedirections = 3,
        ConnectTimeout = TimeSpan.FromSeconds(1),
    })
    { Timeout = DelaiReconnaissance };

    /// <summary>
    /// Sonde <paramref name="adresse"/> : sa presence (ping et <paramref name="ports"/>, <see cref="PortsSondes"/> par defaut), puis, si elle
    /// est la, sa reconnaissance. <paramref name="portWeb"/> : le port de sa page web (80 ; un autre pour le banc).
    /// </summary>
    public static async Task<SondeAdresse> SonderAsync(IPAddress adresse, CancellationToken ct, int[]? ports = null, int portWeb = 80)
    {
        ports ??= PortsSondes;
        var ping = await PingAsync(adresse, ct);
        var ouverts = await Task.WhenAll(ports.Select(async p => await PortOuvertAsync(adresse, p, ct) ? p : 0));
        var sonde = new SondeAdresse(adresse.ToString(), ping, [.. ouverts.Where(p => p != 0)]);
        if (!sonde.Presente) return sonde;

        var nom = NomReseauAsync(adresse, ct);
        var web = sonde.PortsOuverts.Contains(portWeb) ? PageAsync(adresse, portWeb, "/", ct) : Task.FromResult<(string?, string?)>((null, null));
        var escl = sonde.PortsOuverts.Contains(portWeb) ? EsclAsync(adresse, portWeb, ct) : Task.FromResult<string?>(null);
        var snmp = SnmpAsync(adresse, ct);
        var (titre, serveur) = await web;
        return sonde with { NomReseau = await nom, TitreWeb = titre, ServeurWeb = serveur, Escl = await escl, Snmp = await snmp };
    }

    private static async Task<bool> PingAsync(IPAddress adresse, CancellationToken ct)
    {
        try
        {
            using var ping = new Ping();
            return (await ping.SendPingAsync(adresse, DelaiPing, null, null, ct)).Status == IPStatus.Success;
        }
        catch (Exception e) when (e is PingException or InvalidOperationException or OperationCanceledException)
        {
            return false;
        }
    }

    private static async Task<bool> PortOuvertAsync(IPAddress adresse, int port, CancellationToken ct)
    {
        using var client = new Socket(adresse.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        using var borne = CancellationTokenSource.CreateLinkedTokenSource(ct);
        borne.CancelAfter(DelaiPort);
        try
        {
            await client.ConnectAsync(adresse, port, borne.Token);
            return true;
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException)
        {
            return false;
        }
    }

    private static async Task<string?> NomReseauAsync(IPAddress adresse, CancellationToken ct)
    {
        // Une adresse ecrite en texte : le DNS fait la recherche inverse (Dns.GetHostEntry).
        var dns = Dns.GetHostEntryAsync(adresse.ToString(), ct);
        if (await Task.WhenAny(dns, Task.Delay(TimeSpan.FromMilliseconds(1500), ct)) != dns) return null;
        try { return dns.Result.HostName is { Length: > 0 } n && n != adresse.ToString() ? n : null; }
        catch (AggregateException) { return null; }
    }

    /// <summary>Lit au plus 64 Ko de la page <paramref name="chemin"/> : son titre et l'en-tete « Server ».</summary>
    private static async Task<(string? Titre, string? Serveur)> PageAsync(IPAddress adresse, int port, string chemin, CancellationToken ct)
    {
        try
        {
            using var reponse = await Web.GetAsync($"http://{adresse}:{port}{chemin}", HttpCompletionOption.ResponseHeadersRead, ct);
            var serveur = reponse.Headers.Server.Count > 0 ? Net(reponse.Headers.Server.ToString()) : null;
            return (TitreDe(await LireDebutAsync(reponse, ct)), serveur);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
        {
            return (null, null);
        }
    }

    private static async Task<string?> EsclAsync(IPAddress adresse, int port, CancellationToken ct)
    {
        try
        {
            using var reponse = await Web.GetAsync($"http://{adresse}:{port}/eSCL/ScannerCapabilities", HttpCompletionOption.ResponseHeadersRead, ct);
            return reponse.IsSuccessStatusCode ? EsclDe(await LireDebutAsync(reponse, ct)) : null;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
        {
            return null;
        }
    }

    private static async Task<string> LireDebutAsync(HttpResponseMessage reponse, CancellationToken ct)
    {
        await using var flux = await reponse.Content.ReadAsStreamAsync(ct);
        var tampon = new byte[64 * 1024];
        var lus = 0;
        int n;
        while (lus < tampon.Length && (n = await flux.ReadAsync(tampon.AsMemory(lus), ct)) > 0) lus += n;
        return Encoding.UTF8.GetString(tampon, 0, lus);
    }

    private static async Task<string?> SnmpAsync(IPAddress adresse, CancellationToken ct)
    {
        using var udp = new UdpClient(adresse.AddressFamily);
        using var borne = CancellationTokenSource.CreateLinkedTokenSource(ct);
        borne.CancelAfter(TimeSpan.FromSeconds(1));
        try
        {
            await udp.SendAsync(RequeteSnmp(Random.Shared.Next()), new IPEndPoint(adresse, 161), borne.Token);
            var recu = await udp.ReceiveAsync(borne.Token);
            return ReponseSnmp(recu.Buffer);
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException)
        {
            return null;
        }
    }

    // ---------------------------------------------------------------- le parcours

    /// <summary>
    /// Sonde chaque adresse de <paramref name="adresses"/> par <paramref name="sonder"/>, <paramref name="parallelisme"/> a la fois.
    /// <paramref name="trouvee"/> recoit chaque adresse presente des qu'elle est reconnue, <paramref name="faite"/> chaque adresse
    /// finie : l'ecran les montre au fur et a mesure.
    /// </summary>
    public static Task ParcourirAsync(IEnumerable<IPAddress> adresses, Func<IPAddress, CancellationToken, Task<SondeAdresse>> sonder,
                                      Action<SondeAdresse> trouvee, Action faite, int parallelisme, CancellationToken ct)
        => Parallel.ForEachAsync(adresses, new ParallelOptions { MaxDegreeOfParallelism = parallelisme, CancellationToken = ct },
            async (a, jeton) =>
            {
                var s = await sonder(a, jeton);
                if (s.Presente) trouvee(s);
                faite();
            });
}
