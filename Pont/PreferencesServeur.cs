// fix-ok: CS0246 HttpRequestException -- un projet WPF n'importe pas System.Net.Http d'office (meme cause que SessionAgent.cs).
using System.Diagnostics;
using System.Net.Http;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// ============================================================
// LES PREFERENCES DE L'AGENT ET SES DOCUMENTS, BRANCHES SUR LE SERVEUR (SOC-013, couche ecran T03 ;
// lot 4 du plan « Reconstruction de RIG — phase 2 », 2026-11-21).
//
// A l'ouverture, une fois l'agent admis dans son greffe (MainWindow, Pont/SessionAgent.cs) et AVANT
// l'accueil :
//   1. les preferences de l'agent sont lues dans la base du greffe et posees dans accueil.json
//      (AccueilEtat.ReprendrePreferences) : sur un autre serveur RDS, l'accueil s'ouvre avec SES
//      reglages (CA01), et l'impression sur SON imprimante (CA05) ;
//   2. le depot se branche (AccueilEtat.Distant) : chaque reglage change part au serveur, en
//      arriere-plan, seulement ce qui a change ;
//   3. la session est declaree (serveur RDS + session) : les documents qui attendaient l'agent lui
//      sont annonces (CA04), puis la releve ne rend que ceux de CETTE session (CA03). DocumentsRecus
//      confirme chaque piece apres telechargement, rangement et ouverture de sa fenetre.
// Sans RIGV3_SERVEUR, rien de tout cela : accueil.json seul, comme avant.
//
// Ce fichier ne depend que de ClientServeur, de Contrats/ et d'AccueilEtat : le banc
// tests/SoclePreferencesCheck le compile seul, contre le vrai serveur en memoire.
// ============================================================

/// <summary>Ce que l'ouverture a fait : preferences reprises du serveur, documents annonces, ou la panne qui l'a empechee.</summary>
/// <param name="Reprises">Le nombre de preferences lues sur le serveur et posees dans accueil.json (0 : premier passage).</param>
/// <param name="Documents">Les documents qui attendaient l'agent (CA04).</param>
/// <param name="Panne">Null si tout a repondu ; sinon pourquoi les preferences restent celles de ce poste.</param>
public sealed record OuverturePreferences(int Reprises, DocumentRecu[] Documents, string? Panne);

public sealed class PreferencesServeur : IDepotPreferences
{
    /// <summary>Le depot de la session ouverte ; null hors serveur ou avant l'ouverture.</summary>
    public static PreferencesServeur? Actif { get; private set; }

    /// <summary>Delai entre un reglage change et son envoi : plusieurs gestes de suite partent ensemble.</summary>
    public static readonly TimeSpan Regroupement = TimeSpan.FromMilliseconds(400);

    private readonly ClientServeur client;
    private readonly string greffe;
    private readonly object verrou = new();

    /// <summary>Ce que le serveur tient : lu a l'ouverture, puis mis a jour a chaque envoi reussi.</summary>
    private readonly Dictionary<string, string> tenues = new(StringComparer.Ordinal);

    /// <summary>Ce qui a change depuis et attend de partir (le dernier etat de chaque nom gagne).</summary>
    private Dictionary<string, string> aEnvoyer = new(StringComparer.Ordinal);

    /// <summary>Valeurs deja parties dont on attend encore la reponse.</summary>
    private Dictionary<string, string>? enVol;

    private Task envoi = Task.CompletedTask;
    private readonly Dictionary<int, DocumentRecu> recus = [];
    private readonly CancellationTokenSource finSession = new();
    internal CancellationToken FinSession => finSession.Token;

    private PreferencesServeur(ClientServeur client, string greffe, string serveur, string session)
    {
        this.client = client;
        this.greffe = greffe;
        Serveur = serveur;
        Session = session;
    }

    /// <summary>Le serveur RDS de cette V3 (V2 : AmiEnvironment.MachineName).</summary>
    public string Serveur { get; }

    /// <summary>La session Windows et l'instance de cette V3 (« 3:7f1c… »).</summary>
    public string Session { get; }

    /// <summary>Le dernier envoi en echec, ou null : le reglage reste dans accueil.json et repartira au prochain envoi.</summary>
    public string? DernierEchec { get; private set; }

    /// <summary>Les documents recus par cette session, du plus ancien au plus recent.</summary>
    public IReadOnlyList<DocumentRecu> Recus { get { lock (verrou) return [.. recus.Values]; } }

    /// <summary>
    /// Des documents viennent d'arriver pour la session ouverte : a l'ouverture (CA04) ou a une releve (CA03). L'evenement
    /// est celui de l'application, pas d'un depot : l'app s'y abonne UNE fois, avant l'ouverture, sinon les documents qui
    /// attendaient l'agent arriveraient sans personne pour les ouvrir (Pont/DocumentsRecus.cs). Leve sur le fil de
    /// l'ouverture, ou sur un fil du pool pour la releve.
    /// </summary>
    public static event Action<PreferencesServeur, DocumentRecu[]>? DocumentsArrives;

    /// <summary>
    /// L'ouverture (voir l'en-tete). <paramref name="serveur"/> et <paramref name="session"/> : null = ce poste
    /// (le banc y passe deux serveurs RDS differents). Une panne ne bloque pas l'ouverture : l'accueil garde les
    /// reglages de ce poste, et la raison est rendue.
    /// </summary>
    public static async Task<OuverturePreferences> OuvrirAsync(ClientServeur client, string greffe, string? serveur = null,
                                                               string? session = null, CancellationToken ct = default)
    {
        Fermer();
        var depot = new PreferencesServeur(client, greffe, serveur ?? Environment.MachineName, session ?? SessionDeCetteV3());
        PreferencesAgent lues;
        try { lues = await client.LireAsync<PreferencesAgent>(RoutesPreferences.Pour(RoutesPreferences.Preferences, greffe), ct); }
        catch (Exception e) when (EstPanne(e))
        {
            // Sans relecture, le depot ne se branche pas : il ecraserait au retour du serveur des reglages plus recents.
            return new OuverturePreferences(0, [], $"Préférences non relues sur le serveur ({e.Message}) : celles de ce poste restent.");
        }

        // La reprise valide les reglages sur le fichier complet et le reecrit. Pendant cette lecture,
        // la fenetre doit pouvoir repondre. Le depot ne devient actif qu'une fois le fichier pret.
        var (reprises, complement) = await Task.Run(() =>
        {
            var nombre = lues.Valeurs.Count == 0 ? 0 : AccueilEtat.ReprendrePreferences(lues.Valeurs);
            return (nombre, nombre < AccueilEtat.Preferences.Count ? AccueilEtat.Charger().PreferencesPartagees() : null);
        }, ct);
        foreach (var (nom, valeur) in lues.Valeurs) depot.tenues[nom] = valeur;
        Actif = depot;
        AccueilEtat.Distant = depot;
        // Le serveur n'a rien (premiere ouverture branchee) ou pas tout : ce poste lui donne ce qui manque ou differe.
        if (complement is not null) depot.Envoyer(complement);

        DocumentRecu[] documents = [];
        string? panne = null;
        try
        {
            documents = await client.EnvoyerAsync<OuvertureSessionAgent, DocumentRecu[]>(
                RoutesPreferences.Pour(RoutesPreferences.Session, greffe), new OuvertureSessionAgent(depot.Serveur, depot.Session), ct);
        }
        catch (Exception e) when (EstPanne(e))
        {
            // Les documents restent au serveur : ils partiront a la prochaine ouverture (CA04).
            panne = $"Session non declaree au serveur ({e.Message}) : les documents en attente partiront a la prochaine ouverture.";
        }
        depot.Recevoir(documents);
        return new OuverturePreferences(reprises, documents, panne);
    }

    /// <summary>
    /// L'ouverture de l'application (MainWindow) : branchee au serveur et l'agent admis dans un greffe, les preferences et
    /// les documents de la session ; sinon rien (null). Puis la releve des documents, toutes les <paramref name="releve"/>.
    /// </summary>
    public static async Task<OuverturePreferences?> BrancherSessionAsync(TimeSpan releve)
    {
        if (ClientServeur.Actif is not { } client || SessionAgent.CodeGreffe is not { } greffe) return null;
        var ouverture = await OuvrirAsync(client, greffe);
        if (ouverture.Panne is not null) Trace.WriteLine("RigV3 SOC-013 : " + ouverture.Panne);
        Actif?.DemarrerReleve(releve);
        return ouverture;
    }

    private Timer? minuteur;

    /// <summary>
    /// Releve les documents de la session a intervalle regulier ; une panne attend la releve suivante. Le rappel du
    /// minuteur est « async void » : une exception qui en sortirait arreterait l'application entiere pour une releve
    /// de fond manquee. Toute erreur y est donc journalisee (Trace), et la releve suivante repart. DocumentsArrives est
    /// leve sur un fil du pool : un abonne d'interface repasse sur le sien.
    /// </summary>
    public void DemarrerReleve(TimeSpan intervalle)
        => minuteur = new Timer(async _ =>
        {
            try { await ReleverAsync(); }
            catch (Exception e) { Trace.WriteLine($"RigV3 SOC-013 : releve des documents en echec ({e.GetType().Name} : {e.Message})."); }
        }, null, intervalle, intervalle);

    /// <summary>Fin de session (fermeture de la fenetre) : les reglages changes partent, la releve s'arrete.</summary>
    public static async Task FermerAsync()
    {
        if (Actif is not { } depot) return;
        depot.minuteur?.Dispose();
        await depot.ViderAsync();
        Fermer();
    }

    /// <summary>Debranche le depot (fin de session, ou nouvelle ouverture).</summary>
    public static void Fermer()
    {
        if (AccueilEtat.Distant == Actif) AccueilEtat.Distant = null;
        Actif?.minuteur?.Dispose();
        Actif?.finSession.Cancel();
        Actif = null;
    }

    /// <summary>Recoit les preferences du fichier qui vient d'etre ecrit ; n'envoie que ce qui differe du serveur.</summary>
    public void Envoyer(IReadOnlyDictionary<string, string> preferences)
    {
        lock (verrou)
        {
            foreach (var (nom, valeur) in preferences)
            {
                // Pendant le PUT de B, revenir a A est un changement, meme si A reste la derniere valeur confirmee.
                var attendue = enVol?.GetValueOrDefault(nom) ?? tenues.GetValueOrDefault(nom);
                if (attendue == valeur) aEnvoyer.Remove(nom);
                else aEnvoyer[nom] = valeur;
            }
            if (aEnvoyer.Count > 0 && !planifie) Planifier(Regroupement);
        }
    }

    /// <summary>Un envoi est prevu et n'a pas encore pris sa liste : un nouveau changement partira avec lui.</summary>
    private bool planifie;

    // Meme file pour le regroupement et la fermeture, y compris si deux vidages se croisent.
    private void Planifier(TimeSpan delai)
    {
        planifie = true;
        envoi = envoi.ContinueWith(async precedent =>
        {
            await precedent;
            await Task.Delay(delai);
            await EnvoyerEnAttenteAsync();
        }, TaskScheduler.Default).Unwrap();
    }

    /// <summary>Attend les envois planifies. Apres une panne, un vidage explicite permet un nouvel essai.</summary>
    public async Task ViderAsync()
    {
        lock (verrou)
        {
            if (aEnvoyer.Count > 0 && !planifie) Planifier(TimeSpan.Zero);
        }
        // Un geste pendant l'attente peut avoir prolonge la file. Ne jamais replanifier sur un echec.
        while (true)
        {
            Task courant;
            lock (verrou) courant = envoi;
            await courant;
            lock (verrou) if (courant == envoi) return;
        }
    }

    private async Task EnvoyerEnAttenteAsync()
    {
        Dictionary<string, string> lot;
        lock (verrou)
        {
            planifie = false;
            if (aEnvoyer.Count == 0) return;
            enVol = lot = aEnvoyer;
            aEnvoyer = new(StringComparer.Ordinal);
        }
        try
        {
            var tenu = await client.ModifierAsync<PreferencesAgent, PreferencesAgent>(
                RoutesPreferences.Pour(RoutesPreferences.Preferences, greffe), new PreferencesAgent(lot, Serveur));
            lock (verrou)
            {
                foreach (var (nom, valeur) in tenu.Valeurs) tenues[nom] = valeur;
                enVol = null;
                DernierEchec = null;
            }
        }
        catch (Exception e) when (EstPanne(e))
        {
            lock (verrou)
            {
                // Le serveur a pu ecrire avant la coupure. Garder le dernier choix et ne plus presumer l'ancienne valeur.
                foreach (var (nom, valeur) in lot)
                {
                    tenues.Remove(nom);
                    aEnvoyer.TryAdd(nom, valeur);
                }
                enVol = null;
                DernierEchec = e.Message;
            }
            Trace.WriteLine($"RigV3 SOC-013 : preferences non envoyees au serveur ({e.Message}).");
        }
    }

    /// <summary>Releve les documents prepares pour l'agent depuis la derniere fois, s'il travaille toujours ICI (CA03).</summary>
    public async Task<DocumentRecu[]> ReleverAsync(CancellationToken ct = default)
    {
        var adresse = RoutesPreferences.AvecSession(RoutesPreferences.Pour(RoutesPreferences.Documents, greffe), Serveur, Session);
        var documents = await client.LireAsync<DocumentRecu[]>(adresse, ct);
        Recevoir(documents);
        return documents;
    }

    /// <summary>Le contenu d'un document de l'agent, pour l'ouvrir a l'ecran (le fichier est sur le serveur, pas ici).</summary>
    public Task<ContenuDocument> LireContenuAsync(int id, CancellationToken ct = default)
        => client.LireAsync<ContenuDocument>(RoutesPreferences.AvecSession(RoutesPreferences.PourDocument(greffe, id), Serveur, Session), ct);

    // La file de DocumentsRecus traite les pieces une par une. En cas d'accuse perdu, une nouvelle
    // annonce de la meme piece dans cette session ne doit pas provoquer une deuxieme ouverture.
    internal bool DejaOuvert(int id) { lock (verrou) return recus.ContainsKey(id); }
    // Reserve a la file de DocumentsRecus : piece rangee dont la fenetre a echoue, ou erreur deja montree.
    internal Dictionary<int, NoeudGed> AReprendre { get; } = [];

    internal async Task ConfirmerAsync(DocumentRecu document)
    {
        lock (verrou) recus.TryAdd(document.Id, document);
        var id = await client.ModifierAsync<OuvertureSessionAgent, int>(
            RoutesPreferences.PourDocument(greffe, document.Id, RoutesPreferences.Reception),
            new OuvertureSessionAgent(Serveur, Session), FinSession);
        if (id != document.Id) throw new InvalidOperationException($"Accuse du document {id} au lieu de {document.Id}.");
    }

    private void Recevoir(DocumentRecu[] documents)
    {
        if (documents.Length == 0 || FinSession.IsCancellationRequested) return;
        DocumentsArrives?.Invoke(this, documents);
    }

    /// <summary>La session Windows de ce processus et une marque propre a cette V3.</summary>
    private static string SessionDeCetteV3()
        => $"{Process.GetCurrentProcess().SessionId}:{Guid.NewGuid():N}";

    private static bool EstPanne(Exception e) => e is ErreurServeur or HttpRequestException or TaskCanceledException or System.IO.IOException;
}
