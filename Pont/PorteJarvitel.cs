using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// ============================================================
// LA PORTE DE JARVITEL : les mains de Jarvitel DANS l'application de l'agent (plan « Jarvitel agit dans RIG »,
// decisions 1 a 4 du chef, 18/12/2026). Autowin n'appelle jamais le serveur de RIG lui-meme : il demande a la porte
// d'executer un OUTIL declare (Pont/OutilJarvitel.cs), avec l'identite, les droits et le greffe de l'agent connecte.
//
//   - Ecoute sur 127.0.0.1 seulement, port choisi par Windows, jeton aleatoire tire a chaque lancement.
//   - Fichier de porte %LOCALAPPDATA%\RigV3\porte-jarvitel-<pid>.json {port, jeton, pid, greffe, agent, depuis},
//     ecrit a l'ouverture de l'application, efface a sa fermeture. %LOCALAPPDATA% n'est lisible que par l'agent :
//     sur un serveur RDS, un autre utilisateur joint le port mais n'a pas le jeton.
//   - Tout appel sans le bon jeton (« Authorization: Bearer <jeton> ») = 401, avant toute autre regle.
//   - Le jeton n'est jamais donne a la page ni a Autowin par un message : seul le fichier le porte (rig.mjs le lit).
//
// Routes (JSON, une requete par connexion) :
//   GET  /outils            le catalogue
//   POST /lire/<outil>      un outil de lecture ; corps = ses parametres
//   POST /agir/<outil>      un outil d'ecriture : PREPARE, garde le plan, le met en attente de l'agent (202)
//   GET  /demande/<id>      l'etat d'une demande d'ecriture (en-attente, en-cours, execute, refuse, erreur)
// Aucune route ne decide : seul le « Confirmer » de l'agent (PorteJarvitel.Decider, appele par la page) fait executer.
// Refus, ou DelaiDeDecision sans reponse : rien n'est execute, la demande dit « refusé par l'agent ».
//
// TRACE (lot 7, 19/12/2026) : rig.mjs dit de quel echange vient l'appel, par l'en-tete X-RigV3-Jarvitel = le fil Autowin
// (--fil, sinon AUTOWIN_CONVERSATION_ID d'un run, sinon AUTOWIN_FIL_DU_CHAT d'un tour de chat -- lot 8). Lu par
// RoutesIdentite.FilJarvitel (illisible = aucun fil), il est garde avec la
// demande ; la lecture, la preparation et l'execution de l'outil appellent le serveur DANS ClientServeur.AuNomDeJarvitel(fil) : chaque
// ligne du journal des gestes qu'elles ecrivent dit « par Jarvitel », l'agent restant l'auteur. Une ecriture confirmee est aussi notee
// dans la conversation de ce fil (OptionsPorteJarvitel.Conversations : Pont/HistoriqueJarvitel.cs pour l'application).
// ECRANS RELUS (lot 8) : une ecriture faite leve Ecrit ; la fenetre principale le poste a chaque page (« jarvitel-ecriture »), et
// l'ecran ouvert qui montre ce qu'elle a change se relit (web/src/ecrans/EcranCommandesWeb.tsx).
//
// Pourquoi un TcpListener et pas HttpListener : HttpListener passe par http.sys, qui refuse une adresse
// 127.0.0.1 a un compte sans droits d'administrateur tant qu'aucune reservation d'URL (netsh http add urlacl) n'est
// posee -- le cas des greffiers sur RDS. Le socket sur la boucle locale n'a besoin d'aucun droit.
// ============================================================

/// <summary>Une demande d'ecriture qui attend l'agent : ce que la carte Confirmer / Refuser montre.</summary>
public sealed record DemandeJarvitelVue(string Id, string Outil, string Description, string Resume, string[] Lignes,
                                        DateTimeOffset Depuis, DateTimeOffset Expire);

/// <summary>L'etat d'une demande d'ecriture, tel que rig.mjs le lit (GET /demande/&lt;id&gt;).</summary>
/// <param name="Raison">Pourquoi rien n'a ete ecrit (refus, delai, fermeture) ; null sinon.</param>
/// <param name="Resultat">Ce que l'execution rend ; null tant qu'elle n'a pas eu lieu.</param>
/// <param name="Erreur">Le message de l'execution en echec ; null sinon.</param>
public sealed record EtatDemandeJarvitel(string Id, string Outil, string Statut, string Resume, string[] Lignes,
                                         DateTimeOffset Depuis, DateTimeOffset Expire, string? Raison, object? Resultat, string? Erreur);

/// <summary>Les etats d'une demande d'ecriture.</summary>
public static class StatutsDemandeJarvitel
{
    public const string EnAttente = "en-attente";
    public const string EnCours = "en-cours";
    public const string Execute = "execute";
    public const string Refuse = "refuse";
    public const string Erreur = "erreur";
    /// <summary>Le plan n'a aucune ligne : rien a ecrire, rien n'est demande a l'agent.</summary>
    public const string RienAEcrire = "rien-a-ecrire";
}

/// <summary>Les motifs d'une reponse en echec : rig.mjs en tire son code de sortie.</summary>
public static class MotifsPorteJarvitel
{
    public const string Jeton = "jeton";
    public const string OutilInconnu = "outil-inconnu";
    public const string RouteInconnue = "route-inconnue";
    public const string DemandeInconnue = "demande-inconnue";
    public const string Parametres = "parametres";
    public const string MauvaisUsage = "mauvais-usage";
    public const string Outil = "outil";
    public const string Requete = "requete";
}

/// <summary>Ce que la porte sait de son application, pose a l'ouverture.</summary>
public sealed record OptionsPorteJarvitel
{
    /// <summary>Le dossier du fichier de porte.</summary>
    public string Dossier { get; init; } = PorteJarvitel.DossierParDefaut;

    /// <summary>Le code du greffe ouvert ; null en demonstration.</summary>
    public string? Greffe { get; init; }

    /// <summary>Le compte de l'agent connecte.</summary>
    public string Agent { get; init; } = Environment.UserName;

    /// <summary>Ou chercher les outils : l'application ; un banc y ajoute le sien, jamais l'application.</summary>
    public Assembly[] Assemblages { get; init; } = [typeof(PorteJarvitel).Assembly];

    /// <summary>Le temps laisse a l'agent pour confirmer ; ensuite rien n'est ecrit.</summary>
    public TimeSpan Delai { get; init; } = PorteJarvitel.DelaiDeDecision;

    /// <summary>Joue un outil sur le fil de la fenetre (les ponts sont ecrits pour lui, comme sous [JSInvokable]) ;
    /// par defaut (banc), tout de suite.</summary>
    public Func<Func<Task<object?>>, Task<object?>> SurLeFil { get; init; } = action => action();

    /// <summary>Ou noter chaque ecriture confirmee, dans la conversation de son fil : <see cref="HistoriqueJarvitel.NoterEcriture"/>
    /// pour l'application (MainWindow). Null par defaut : un banc n'ecrit jamais dans les conversations de l'utilisateur du poste.</summary>
    public Action<string, MessageEchange>? Conversations { get; init; }
}

/// <summary>La porte d'action locale de Jarvitel (voir l'en-tete du fichier). Une par application.</summary>
public sealed class PorteJarvitel : IAsyncDisposable
{
    /// <summary>Remplace le dossier des fichiers de porte (une copie de travail, un banc) ; rig.mjs la lit aussi.</summary>
    public const string VariableDossier = "RIGV3_PORTES";

    /// <summary>L'evenement que la page de la fenetre principale recoit quand la liste des demandes change
    /// (web/src/pont.ts : <c>ecouter('jarvitel-demandes', ...)</c>, valeur = <see cref="DemandeJarvitelVue"/>[]).</summary>
    public const string EvenementPage = "jarvitel-demandes";

    /// <summary>L'evenement que recoit chaque page ouverte quand une ecriture confirmee vient d'etre FAITE (<see cref="Ecrit"/>), valeur =
    /// le nom de l'outil : l'ecran qui montre ce qu'elle a change se relit (web/src/ecrans/EcranCommandesWeb.tsx, lot 8).</summary>
    public const string EvenementEcriture = "jarvitel-ecriture";

    /// <summary>Ce que dit une demande refusee, ou restee sans reponse.</summary>
    public const string RaisonRefus = "refusé par l'agent";

    public static readonly TimeSpan DelaiDeDecision = TimeSpan.FromMinutes(10);

    private const int TailleMaxEnTetes = 16 * 1024;
    private const int TailleMaxCorps = 1024 * 1024;
    private static readonly TimeSpan DelaiLecture = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan GardeDemandesFinies = TimeSpan.FromHours(1);

    /// <summary>%LOCALAPPDATA%\RigV3, sauf <see cref="VariableDossier"/>.</summary>
    public static string DossierParDefaut
        => Environment.GetEnvironmentVariable(VariableDossier) is { Length: > 0 } dossier
            ? dossier
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3");

    /// <summary>Le nom du fichier de porte d'une application.</summary>
    public static string NomFichier(int pid) => $"porte-jarvitel-{pid}.json";

    /// <summary>La porte de cette application ; null tant qu'elle n'est pas ouverte, ou apres sa fermeture.</summary>
    public static PorteJarvitel? Ouverte { get; private set; }

    private readonly OptionsPorteJarvitel Options;
    private readonly TcpListener Ecoute;
    private readonly CancellationTokenSource Arret = new();
    private readonly byte[] Jeton;
    private readonly object Verrou = new();
    private readonly Dictionary<string, Demande> Demandes = new(StringComparer.Ordinal);
    /// <summary>Le catalogue et la generation de rechargement a chaud qui l'a vu naitre ; une reference, lue et
    /// remplacee d'un bloc par les connexions paralleles.</summary>
    private volatile CatalogueRecense? Recensement;

    private sealed record CatalogueRecense(int Generation, IReadOnlyDictionary<string, OutilRecense> Outils);

    /// <summary>Le port ecoute sur 127.0.0.1.</summary>
    public int Port { get; }

    /// <summary>Le chemin du fichier de porte.</summary>
    public string Fichier { get; }

    /// <summary>La liste des demandes a changer (nouvelle demande, decision, delai, execution finie). Levee hors du
    /// fil de la fenetre : l'abonne y revient lui-meme (MainWindow).</summary>
    public event Action? Changement;

    /// <summary>Une ecriture confirmee vient d'etre executee SANS ERREUR (le nom de son outil) ; jamais pour un refus, une expiration ou un
    /// echec. Levee hors du fil de la fenetre, apres <see cref="Changement"/> : l'abonne y revient lui-meme (MainWindow).</summary>
    public event Action<string>? Ecrit;

    private PorteJarvitel(OptionsPorteJarvitel options)
    {
        Options = options;
        Jeton = RandomNumberGenerator.GetBytes(32);
        Ecoute = new TcpListener(IPAddress.Loopback, 0);
        Ecoute.Start();
        Port = ((IPEndPoint)Ecoute.LocalEndpoint).Port;
        Directory.CreateDirectory(options.Dossier);
        OublierPortesMortes(options.Dossier);
        Fichier = Path.Combine(options.Dossier, NomFichier(Environment.ProcessId));
        var contenu = JsonSerializer.Serialize(new
        {
            port = Port,
            jeton = Convert.ToHexString(Jeton),
            pid = Environment.ProcessId,
            greffe = options.Greffe,
            agent = options.Agent,
            depuis = DateTimeOffset.Now,
        }, Repartiteur.Json);
        // Ecrit a cote puis renomme : rig.mjs ne lit jamais un fichier a moitie ecrit.
        var provisoire = Fichier + ".tmp";
        File.WriteAllText(provisoire, contenu, new UTF8Encoding(false));
        File.Move(provisoire, Fichier, overwrite: true);
        _ = Task.Run(AccepterAsync);
    }

    /// <summary>Ouvre la porte de cette application. Une seule a la fois.</summary>
    public static PorteJarvitel Ouvrir(OptionsPorteJarvitel options)
    {
        if (Ouverte is not null) throw new InvalidOperationException("La porte de Jarvitel est deja ouverte dans cette application.");
        return Ouverte = new PorteJarvitel(options);
    }

    // ---------------- Ce que la page appelle ----------------

    /// <summary>
    /// Le « Confirmer » (true) ou le « Refuser » (false) de l'agent sur la carte de la barre Jarvitel. Rend vrai si la
    /// demande attendait : confirmee, l'execution part aussitot (son resultat arrive par l'evenement de la page et
    /// par GET /demande) ; refusee, rien n'est ecrit. Une demande deja decidee, expiree ou inconnue rend faux.
    /// </summary>
    [JSInvokable("PorteJarvitel.Decider")]
    public static bool Decider(string id, bool accepte) => Ouverte?.DeciderDemande(id, accepte) ?? false;

    /// <summary>Les demandes d'ecriture qui attendent l'agent, la plus ancienne d'abord.</summary>
    [JSInvokable("PorteJarvitel.EnAttente")]
    public static DemandeJarvitelVue[] EnAttente() => Ouverte?.DemandesEnAttente() ?? [];

    /// <summary>Le message que la fenetre principale poste a sa page quand <see cref="Changement"/> est leve.</summary>
    public string MessagePage()
        => JsonSerializer.Serialize(new { evenement = EvenementPage, valeur = DemandesEnAttente() }, Repartiteur.Json);

    /// <summary>Le message que la fenetre poste a ses pages quand <see cref="Ecrit"/> est leve.</summary>
    public static string MessageEcriture(string outil)
        => JsonSerializer.Serialize(new { evenement = EvenementEcriture, valeur = outil }, Repartiteur.Json);

    public DemandeJarvitelVue[] DemandesEnAttente()
    {
        lock (Verrou)
            return [.. Demandes.Values.Where(d => d.Statut == StatutsDemandeJarvitel.EnAttente).OrderBy(d => d.Depuis).Select(d => d.Vue())];
    }

    public bool DeciderDemande(string id, bool accepte)
    {
        Demande? demande;
        lock (Verrou)
        {
            if (!Demandes.TryGetValue(id, out demande) || demande.Statut != StatutsDemandeJarvitel.EnAttente) return false;
            demande.Statut = accepte ? StatutsDemandeJarvitel.EnCours : StatutsDemandeJarvitel.Refuse;
            if (!accepte) demande.Raison = RaisonRefus;
            demande.Fin = DateTimeOffset.Now;
        }
        Signaler();
        if (accepte) _ = ExecuterAsync(demande);
        return true;
    }

    // ---------------- Les outils ----------------

    /// <summary>Le catalogue de cette porte, refait apres un rechargement a chaud.</summary>
    public IReadOnlyDictionary<string, OutilRecense> Outils()
    {
        var generation = CatalogueJarvitel.Generation;
        if (Recensement is { } r && r.Generation == generation) return r.Outils;
        var outils = CatalogueJarvitel.Recenser(Options.Assemblages);
        Recensement = new CatalogueRecense(generation, outils);
        return outils;
    }

    private async Task ExecuterAsync(Demande demande)
    {
        var ecrite = false;
        try
        {
            var resultat = await Options.SurLeFil(() => AuNomDuFilAsync(demande.Fil, () => demande.Outil.Executer(demande.Plan)));
            // Notee AVANT l'etat final : quand rig.mjs lit « execute », la conversation porte deja l'ecriture.
            NoterAuxConversations(demande, ResultatLisible(resultat));
            lock (Verrou) { demande.Resultat = resultat; demande.Statut = StatutsDemandeJarvitel.Execute; demande.Fin = DateTimeOffset.Now; }
            ecrite = true;
        }
        catch (Exception e)
        {
            // L'erreur n'est pas avalee : elle devient l'etat de la demande, que rig.mjs rend a Autowin (code « erreur de l'outil »).
            Debug.WriteLine($"[jarvitel] {demande.Outil.Decrit.Nom} : {e}");
            NoterAuxConversations(demande, "Erreur : " + e.Message);
            lock (Verrou) { demande.Erreur = e.Message; demande.Statut = StatutsDemandeJarvitel.Erreur; demande.Fin = DateTimeOffset.Now; }
        }
        Signaler();
        // Hors du try : un abonne en panne ne change pas en erreur une ecriture deja faite.
        if (ecrite) Ecrit?.Invoke(demande.Outil.Decrit.Nom);
    }

    /// <summary>Joue <paramref name="action"/> au nom de l'echange <paramref name="fil"/> : ses appels au serveur portent l'en-tete de
    /// Jarvitel (<see cref="ClientServeur.AuNomDeJarvitel"/>). Une methode async : la valeur posee ne deborde pas sur l'appelant (le fil
    /// de la fenetre, ou l'agent continue de travailler a la main).</summary>
    private static async Task<object?> AuNomDuFilAsync(string? fil, Func<Task<object?>> action)
    {
        using (ClientServeur.AuNomDeJarvitel(fil)) return await action();
    }

    /// <summary>Note l'ecriture confirmee dans la conversation de son fil : l'heure, le resume que la carte montrait, le resultat.
    /// L'ecriture est deja faite : une conversation qui ne s'ecrit pas ne la change pas en erreur, la cause part au journal technique
    /// du serveur (SOC-017).</summary>
    private void NoterAuxConversations(Demande demande, string resultat)
    {
        if (demande.Fil is not { } fil || Options.Conversations is not { } noter) return;
        try { noter(fil, new MessageEchange(MessageEchange.Ecriture, demande.Plan.Resume, DateTimeOffset.Now, resultat)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            Debug.WriteLine($"[jarvitel] conversation {fil} non notee : {e.Message}");
            _ = SignalementErreurs.SignalerDepuisLePontAsync("PorteJarvitel.Conversations", e);
        }
    }

    /// <summary>Le resultat d'un outil en une phrase : son « resume », sinon son « message », sinon « Fait. ».</summary>
    internal static string ResultatLisible(object? resultat)
    {
        if (resultat is null) return "Fait.";
        if (resultat is string texte) return texte;
        var json = JsonSerializer.SerializeToElement(resultat, resultat.GetType(), Repartiteur.Json);
        foreach (var nom in (string[])["resume", "message"])
            if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.String
                && v.GetString() is { Length: > 0 } phrase)
                return phrase;
        return "Fait.";
    }

    private async Task ExpirerAsync(Demande demande)
    {
        try { await Task.Delay(Options.Delai, Arret.Token); }
        catch (OperationCanceledException) { return; }   // porte fermee : DisposeAsync a deja refuse la demande
        lock (Verrou)
        {
            if (demande.Statut != StatutsDemandeJarvitel.EnAttente) return;
            demande.Statut = StatutsDemandeJarvitel.Refuse;
            demande.Raison = $"{RaisonRefus} : aucune réponse en {Duree(Options.Delai)}, rien n'a été écrit";
            demande.Fin = DateTimeOffset.Now;
        }
        Signaler();
    }

    private void Signaler() => Changement?.Invoke();

    /// <summary>Une duree dite a l'agent, en francais quelle que soit la culture du poste (« 10 min », « 1,5 s »).</summary>
    private static string Duree(TimeSpan d)
        => d.TotalMinutes >= 1 ? d.TotalMinutes.ToString("0.#", Francais) + " min" : d.TotalSeconds.ToString("0.#", Francais) + " s";

    private static readonly CultureInfo Francais = CultureInfo.GetCultureInfo("fr-FR");

    // ---------------- HTTP ----------------

    private async Task AccepterAsync()
    {
        while (!Arret.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await Ecoute.AcceptTcpClientAsync(Arret.Token); }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { return; }
            catch (SocketException e)
            {
                // Connexion abandonnee avant d'etre prise : la suivante est attendue.
                Debug.WriteLine($"[jarvitel] connexion perdue : {e.Message}");
                continue;
            }
            _ = Task.Run(() => ServirAsync(client));
        }
    }

    private sealed record Requete(string Methode, string[] Chemin, Dictionary<string, string> EnTetes, string Corps)
    {
        /// <summary>Le fil Autowin de l'echange, dit par rig.mjs (<see cref="RoutesIdentite.EnTeteJarvitel"/>) ; null s'il manque ou
        /// est illisible.</summary>
        public string? Fil => RoutesIdentite.FilJarvitel(EnTetes.GetValueOrDefault(RoutesIdentite.EnTeteJarvitel));
    }

    private sealed record Reponse(int Code, object Corps)
    {
        public static Reponse Echec(int code, string motif, string erreur) => new(code, new { motif, erreur });
    }

    private async Task ServirAsync(TcpClient client)
    {
        using (client)
        {
            var flux = client.GetStream();
            Reponse reponse;
            using (var delai = CancellationTokenSource.CreateLinkedTokenSource(Arret.Token))
            {
                delai.CancelAfter(DelaiLecture);
                try
                {
                    var requete = await LireAsync(flux, delai.Token);
                    reponse = requete is null
                        ? Reponse.Echec(400, MotifsPorteJarvitel.Requete, "Requête HTTP illisible.")
                        : await TraiterAsync(requete);
                }
                // Le client est parti (ou s'est tu 30 s) : il n'y a plus personne a qui repondre.
                catch (Exception e) when (e is OperationCanceledException or IOException) { return; }
            }
            var corps = JsonSerializer.SerializeToUtf8Bytes(reponse.Corps, reponse.Corps.GetType(), Repartiteur.Json);
            var tete = Encoding.ASCII.GetBytes(
                $"HTTP/1.1 {reponse.Code} {Raison(reponse.Code)}\r\nContent-Type: application/json; charset=utf-8\r\n" +
                $"Content-Length: {corps.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
            try
            {
                await flux.WriteAsync(tete, Arret.Token);
                await flux.WriteAsync(corps, Arret.Token);
            }
            catch (Exception e) when (e is OperationCanceledException or IOException) { /* client parti avant la reponse */ }
        }
    }

    private static string Raison(int code) => code switch
    {
        200 => "OK", 202 => "Accepted", 400 => "Bad Request", 401 => "Unauthorized", 404 => "Not Found",
        _ => "Internal Server Error",
    };

    /// <summary>Lit une requete HTTP/1.1 : ligne de requete, en-tetes, corps de Content-Length octets. null si illisible.</summary>
    private static async Task<Requete?> LireAsync(Stream flux, CancellationToken ct)
    {
        var tampon = new byte[TailleMaxEnTetes];
        var lus = 0;
        int fin;
        while ((fin = FinEnTetes(tampon, lus)) < 0)
        {
            if (lus == tampon.Length) return null;
            var n = await flux.ReadAsync(tampon.AsMemory(lus), ct);
            if (n == 0) return null;
            lus += n;
        }
        var lignes = Encoding.ASCII.GetString(tampon, 0, fin).Split("\r\n");
        var premiere = lignes[0].Split(' ');
        if (premiere.Length != 3 || !premiere[2].StartsWith("HTTP/1.", StringComparison.Ordinal)) return null;
        var enTetes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ligne in lignes.Skip(1))
        {
            var deuxPoints = ligne.IndexOf(':');
            if (deuxPoints <= 0) return null;
            enTetes[ligne[..deuxPoints].Trim()] = ligne[(deuxPoints + 1)..].Trim();
        }
        var longueur = 0;
        if (enTetes.TryGetValue("Content-Length", out var l) && (!int.TryParse(l, out longueur) || longueur < 0 || longueur > TailleMaxCorps))
            return null;
        var corps = new byte[longueur];
        var dejaLus = Math.Min(lus - (fin + 4), longueur);
        Array.Copy(tampon, fin + 4, corps, 0, dejaLus);
        if (dejaLus < longueur) await flux.ReadExactlyAsync(corps.AsMemory(dejaLus), ct);

        var chemin = premiere[1].Split('?')[0];
        var segments = chemin.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();
        return new Requete(premiere[0], segments, enTetes, Encoding.UTF8.GetString(corps));
    }

    private static int FinEnTetes(byte[] tampon, int lus)
    {
        for (var i = 3; i < lus; i++)
            if (tampon[i - 3] == '\r' && tampon[i - 2] == '\n' && tampon[i - 1] == '\r' && tampon[i] == '\n') return i - 3;
        return -1;
    }

    private bool JetonValide(Requete requete)
    {
        if (!requete.EnTetes.TryGetValue("Authorization", out var valeur) || !valeur.StartsWith("Bearer ", StringComparison.Ordinal))
            return false;
        byte[] presente;
        try { presente = Convert.FromHexString(valeur["Bearer ".Length..].Trim()); }
        catch (FormatException) { return false; }
        return CryptographicOperations.FixedTimeEquals(presente, Jeton);
    }

    private async Task<Reponse> TraiterAsync(Requete requete)
    {
        // Le jeton d'abord : sans lui, la porte ne dit rien, pas meme si la route existe.
        if (!JetonValide(requete)) return Reponse.Echec(401, MotifsPorteJarvitel.Jeton, "Jeton absent ou refusé.");
        try
        {
            return (requete.Methode, requete.Chemin) switch
            {
                ("GET", ["outils"]) => new Reponse(200, new { outils = Outils().Values.Select(o => o.Decrit).OrderBy(o => o.Nom, StringComparer.Ordinal) }),
                ("POST", ["lire", var nom]) => await LireOutilAsync(nom, requete.Corps, requete.Fil),
                ("POST", ["agir", var nom]) => await AgirAsync(nom, requete.Corps, requete.Fil),
                ("GET", ["demande", var id]) => EtatDemande(id),
                _ => Reponse.Echec(404, MotifsPorteJarvitel.RouteInconnue,
                                   $"Route inconnue : {requete.Methode} /{string.Join('/', requete.Chemin)}. Routes : GET /outils, POST /lire/<outil>, POST /agir/<outil>, GET /demande/<id>."),
            };
        }
        catch (Exception e)
        {
            // Une erreur d'outil (ou de catalogue) part a Autowin avec son message, jamais avalee.
            Debug.WriteLine($"[jarvitel] {requete.Methode} /{string.Join('/', requete.Chemin)} : {e}");
            return Reponse.Echec(500, MotifsPorteJarvitel.Outil, e.Message);
        }
    }

    private OutilRecense? Trouver(string nom) => Outils().TryGetValue(nom, out var outil) ? outil : null;

    private static Reponse Inconnu(string nom)
        => Reponse.Echec(404, MotifsPorteJarvitel.OutilInconnu, $"Outil inconnu « {nom} » : « rig.mjs outils » donne la liste.");

    private static bool Lire(OutilRecense outil, string corps, out object? parametres, out Reponse? refus)
    {
        refus = null;
        try
        {
            parametres = outil.LireParametres(corps);
            return true;
        }
        catch (JsonException e)
        {
            parametres = null;
            refus = Reponse.Echec(400, MotifsPorteJarvitel.Parametres, $"Paramètres de « {outil.Decrit.Nom} » refusés : {e.Message}");
            return false;
        }
    }

    private async Task<Reponse> LireOutilAsync(string nom, string corps, string? fil)
    {
        if (Trouver(nom) is not { } outil) return Inconnu(nom);
        if (outil.Decrit.Ecriture)
            return Reponse.Echec(400, MotifsPorteJarvitel.MauvaisUsage, $"« {nom} » écrit : il passe par « agir », qui demande l'accord de l'agent.");
        if (!Lire(outil, corps, out var parametres, out var refus)) return refus!;
        var resultat = await Options.SurLeFil(() => AuNomDuFilAsync(fil, () => outil.Appeler(parametres)));
        return new Reponse(200, new { outil = nom, resultat });
    }

    private async Task<Reponse> AgirAsync(string nom, string corps, string? fil)
    {
        if (Trouver(nom) is not { } outil) return Inconnu(nom);
        if (!outil.Decrit.Ecriture)
            return Reponse.Echec(400, MotifsPorteJarvitel.MauvaisUsage, $"« {nom} » n'écrit rien : il passe par « lire ».");
        if (!Lire(outil, corps, out var parametres, out var refus)) return refus!;
        var plan = await Options.SurLeFil(() => AuNomDuFilAsync(fil, () => outil.Appeler(parametres))) as PlanEcriture
                   ?? throw new InvalidOperationException($"« {nom} » n'a pas rendu de plan d'écriture.");
        if (plan.Lignes is null or { Length: 0 })
            return new Reponse(200, new { outil = nom, statut = StatutsDemandeJarvitel.RienAEcrire, resume = plan.Resume });

        var maintenant = DateTimeOffset.Now;
        var demande = new Demande(Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant(), outil, plan,
                                  maintenant, maintenant + Options.Delai, fil);
        lock (Verrou)
        {
            foreach (var finie in Demandes.Values.Where(d => d.Fin is { } f && maintenant - f > GardeDemandesFinies).ToList())
                Demandes.Remove(finie.Id);
            Demandes[demande.Id] = demande;
        }
        _ = ExpirerAsync(demande);
        Signaler();
        return new Reponse(202, demande.Etat());
    }

    private Reponse EtatDemande(string id)
    {
        lock (Verrou)
            return Demandes.TryGetValue(id, out var demande)
                ? new Reponse(200, demande.Etat())
                : Reponse.Echec(404, MotifsPorteJarvitel.DemandeInconnue, $"Aucune demande « {id} » dans cette application.");
    }

    private sealed class Demande(string id, OutilRecense outil, PlanEcriture plan, DateTimeOffset depuis, DateTimeOffset expire, string? fil)
    {
        public string Id { get; } = id;
        /// <summary>Le fil Autowin de l'echange qui l'a demandee ; null si rig.mjs ne l'a pas dit.</summary>
        public string? Fil { get; } = fil;
        public OutilRecense Outil { get; } = outil;
        public PlanEcriture Plan { get; } = plan;
        public DateTimeOffset Depuis { get; } = depuis;
        public string Statut { get; set; } = StatutsDemandeJarvitel.EnAttente;
        public string? Raison { get; set; }
        public object? Resultat { get; set; }
        public string? Erreur { get; set; }
        public DateTimeOffset? Fin { get; set; }

        public DemandeJarvitelVue Vue() => new(Id, Outil.Decrit.Nom, Outil.Decrit.Description, Plan.Resume, Plan.Lignes, Depuis, expire);

        public EtatDemandeJarvitel Etat()
            => new(Id, Outil.Decrit.Nom, Statut, Plan.Resume, Plan.Lignes, Depuis, expire, Raison, Resultat, Erreur);
    }

    // ---------------- Fermeture ----------------

    /// <summary>Les fichiers de porte d'applications qui ne tournent plus (plantage, arret force) : rig.mjs les ignore
    /// deja, on ne les laisse pas s'accumuler.</summary>
    private static void OublierPortesMortes(string dossier)
    {
        foreach (var fichier in Directory.EnumerateFiles(dossier, "porte-jarvitel-*.json"))
        {
            var nom = Path.GetFileNameWithoutExtension(fichier);
            if (!int.TryParse(nom["porte-jarvitel-".Length..], out var pid) || pid == Environment.ProcessId) continue;
            if (Vivante(pid)) continue;
            try { File.Delete(fichier); }
            catch (IOException) { /* un autre lancement le nettoie au meme instant */ }
        }
    }

    private static bool Vivante(int pid)
    {
        try
        {
            using var processus = Process.GetProcessById(pid);
            return !processus.HasExited;
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return true; }   // processus d'un autre compte : vivant
    }

    /// <summary>Ferme la porte : plus d'ecoute, le fichier est efface, les demandes en attente sont refusees (rien
    /// n'est ecrit).</summary>
    public ValueTask DisposeAsync()
    {
        if (Arret.IsCancellationRequested) return ValueTask.CompletedTask;
        Arret.Cancel();
        Ecoute.Stop();
        var changees = false;
        lock (Verrou)
        {
            foreach (var demande in Demandes.Values.Where(d => d.Statut == StatutsDemandeJarvitel.EnAttente))
            {
                demande.Statut = StatutsDemandeJarvitel.Refuse;
                demande.Raison = $"{RaisonRefus} : l'application s'est fermée, rien n'a été écrit";
                demande.Fin = DateTimeOffset.Now;
                changees = true;
            }
        }
        if (changees) Signaler();
        try { File.Delete(Fichier); }
        catch (IOException e) { Debug.WriteLine($"[jarvitel] fichier de porte non efface : {e.Message}"); }
        if (ReferenceEquals(Ouverte, this)) Ouverte = null;
        // Arret n'est pas libere : une connexion encore en cours lit son jeton d'annulation (deja leve).
        return ValueTask.CompletedTask;
    }
}
