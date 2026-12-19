using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using RigV3.Contrats.Jarvitel;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// ============================================================
// LE COEUR DES MAINS DE JARVITEL, DANS l'application de l'agent (plan « Jarvitel agit dans RIG », decisions 1 a 4 du chef,
// 18/12/2026 ; transport par le serveur : plan-9741df71, lot 4, 19/12/2026). Autowin n'appelle jamais le serveur de RIG pour agir :
// il demande a l'application d'executer un OUTIL declare (Pont/OutilJarvitel.cs), avec l'identite, les droits et le greffe de
// l'agent connecte.
//
// LE TRANSPORT : rig.mjs appelle le serveur RIG V3 (cle du relais, fil de l'echange) ; le serveur remet l'appel a l'application
// qui a ouvert cet echange, abonnee par une connexion SORTANTE (Pont/AbonnementJarvitel.cs, branche par MainWindow) ; elle le
// joue ici (TraiterAsync) et rend le resultat au serveur, qui le rend a rig.mjs. Rien n'ecoute sur le poste de l'agent : ni port,
// ni fichier de porte, ni jeton (la porte TCP 127.0.0.1 est retiree, decision 5).
//
// Commandes (celles des quatre routes de rig.mjs, Contrats/Jarvitel/MainsJarvitel.cs) :
//   outils             le catalogue
//   lire <outil>       un outil de lecture ; parametres = son objet JSON
//   agir <outil>       un outil d'ecriture : PREPARE, garde le plan, le met en attente de l'agent (202)
//   demande <id>       l'etat d'une demande d'ecriture de CET echange (en-attente, en-cours, execute, refuse, erreur)
// Aucune commande ne decide : seul le « Confirmer » de l'agent (PorteJarvitel.Decider, appele par la page) fait executer.
// Refus, ou DelaiDeDecision sans reponse : rien n'est execute, la demande dit « refusé par l'agent ».
//
// TRACE (lot 7, 19/12/2026) : chaque appel dit de quel echange il vient (son fil Autowin, « conv-N », lu par
// RoutesIdentite.FilJarvitel : illisible = aucun fil). Il est garde avec la demande ; la lecture, la preparation et l'execution
// de l'outil appellent le serveur DANS ClientServeur.AuNomDeJarvitel(fil) : chaque ligne du journal des gestes qu'elles ecrivent
// dit « par Jarvitel », l'agent restant l'auteur. Une ecriture confirmee est aussi notee dans la conversation de ce fil
// (OptionsPorteJarvitel.Conversations : Pont/HistoriqueJarvitel.cs pour l'application).
// ECRANS RELUS (lot 8) : une ecriture faite leve Ecrit ; la fenetre principale le poste a chaque page (« jarvitel-ecriture »), et
// l'ecran ouvert qui montre ce qu'elle a change se relit (web/src/ecrans/EcranCommandesWeb.tsx).
// ============================================================

/// <summary>Une demande d'ecriture qui attend l'agent : ce que la carte Confirmer / Refuser montre.</summary>
public sealed record DemandeJarvitelVue(string Id, string Outil, string Description, string Resume, string[] Lignes,
                                        DateTimeOffset Depuis, DateTimeOffset Expire);

/// <summary>L'etat d'une demande d'ecriture, tel que rig.mjs le lit (commande « demande &lt;id&gt; »).</summary>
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

/// <summary>Les motifs d'une reponse en echec : rig.mjs en tire son code de sortie (ceux du serveur : MotifsMainsJarvitel).</summary>
public static class MotifsPorteJarvitel
{
    public const string OutilInconnu = "outil-inconnu";
    public const string RouteInconnue = "route-inconnue";
    public const string DemandeInconnue = "demande-inconnue";
    public const string Parametres = "parametres";
    public const string MauvaisUsage = "mauvais-usage";
    public const string Outil = "outil";
}

/// <summary>La reponse d'une commande, telle que le serveur la rend a rig.mjs : un statut HTTP et un corps JSON.</summary>
/// <param name="Code">200 lu, 202 demande en attente de l'agent, 400 parametres ou mauvais usage, 404 inconnu, 500 erreur de l'outil.</param>
/// <param name="Corps">Le corps JSON (le resultat, la demande, ou { motif, erreur }).</param>
public sealed record ReponsePorteJarvitel(int Code, string Corps);

/// <summary>Ce que la porte sait de son application, pose a l'ouverture.</summary>
public sealed record OptionsPorteJarvitel
{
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

/// <summary>Le coeur des mains de Jarvitel (voir l'en-tete du fichier). Un par application.</summary>
public sealed class PorteJarvitel : IAsyncDisposable
{
    /// <summary>L'evenement que la page de la fenetre principale recoit quand la liste des demandes change
    /// (web/src/pont.ts : <c>ecouter('jarvitel-demandes', ...)</c>, valeur = <see cref="DemandeJarvitelVue"/>[]).</summary>
    public const string EvenementPage = "jarvitel-demandes";

    /// <summary>L'evenement que recoit chaque page ouverte quand une ecriture confirmee vient d'etre FAITE (<see cref="Ecrit"/>), valeur =
    /// le nom de l'outil : l'ecran qui montre ce qu'elle a change se relit (web/src/ecrans/EcranCommandesWeb.tsx, lot 8).</summary>
    public const string EvenementEcriture = "jarvitel-ecriture";

    /// <summary>Ce que dit une demande refusee, ou restee sans reponse.</summary>
    public const string RaisonRefus = "refusé par l'agent";

    public static readonly TimeSpan DelaiDeDecision = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan GardeDemandesFinies = TimeSpan.FromHours(1);

    /// <summary>La porte de cette application ; null tant qu'elle n'est pas ouverte, ou apres sa fermeture.</summary>
    public static PorteJarvitel? Ouverte { get; private set; }

    private readonly OptionsPorteJarvitel Options;
    private readonly CancellationTokenSource Arret = new();
    private readonly object Verrou = new();
    private readonly Dictionary<string, Demande> Demandes = new(StringComparer.Ordinal);
    /// <summary>Le catalogue et la generation de rechargement a chaud qui l'a vu naitre ; une reference, lue et
    /// remplacee d'un bloc par les appels paralleles.</summary>
    private volatile CatalogueRecense? Recensement;

    private sealed record CatalogueRecense(int Generation, IReadOnlyDictionary<string, OutilRecense> Outils);

    /// <summary>La liste des demandes a changer (nouvelle demande, decision, delai, execution finie). Levee hors du
    /// fil de la fenetre : l'abonne y revient lui-meme (MainWindow).</summary>
    public event Action? Changement;

    /// <summary>Une ecriture confirmee vient d'etre executee SANS ERREUR (le nom de son outil) ; jamais pour un refus, une expiration ou un
    /// echec. Levee hors du fil de la fenetre, apres <see cref="Changement"/> : l'abonne y revient lui-meme (MainWindow).</summary>
    public event Action<string>? Ecrit;

    private PorteJarvitel(OptionsPorteJarvitel options) => Options = options;

    /// <summary>Ouvre la porte de cette application (rien n'ecoute : le transport est l'abonnement au serveur). Une seule a la fois.</summary>
    public static PorteJarvitel Ouvrir(OptionsPorteJarvitel options)
    {
        if (Ouverte is not null) throw new InvalidOperationException("La porte de Jarvitel est deja ouverte dans cette application.");
        return Ouverte = new PorteJarvitel(options);
    }

    // ---------------- Ce que la page appelle ----------------

    /// <summary>
    /// Le « Confirmer » (true) ou le « Refuser » (false) de l'agent sur la carte de la barre Jarvitel. Rend vrai si la
    /// demande attendait : confirmee, l'execution part aussitot (son resultat arrive par l'evenement de la page et
    /// par la commande « demande ») ; refusee, rien n'est ecrit. Une demande deja decidee, expiree ou inconnue rend faux.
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

    // ---------------- Les commandes de rig.mjs ----------------

    /// <summary>
    /// Joue une commande de rig.mjs, remise par le serveur (Pont/AbonnementJarvitel.cs) : <paramref name="commande"/> est une de
    /// <see cref="CommandesMainsJarvitel"/>, <paramref name="nom"/> l'outil ou la demande, <paramref name="parametres"/> l'objet JSON des
    /// parametres, <paramref name="fil"/> le fil Autowin de l'echange (« conv-N » ; illisible = aucun, rien n'est alors marque). Rend le
    /// statut et le corps JSON que rig.mjs recevra ; une erreur d'outil y devient { motif: "outil", erreur }, jamais avalee.
    /// </summary>
    public async Task<ReponsePorteJarvitel> TraiterAsync(string commande, string? nom, string? parametres, string? fil)
    {
        fil = RoutesIdentite.FilJarvitel(fil);
        Reponse reponse;
        try
        {
            reponse = (commande, nom) switch
            {
                (CommandesMainsJarvitel.Outils, null) => new Reponse(200, new { outils = Outils().Values.Select(o => o.Decrit).OrderBy(o => o.Nom, StringComparer.Ordinal) }),
                (CommandesMainsJarvitel.Lire, { } outil) => await LireOutilAsync(outil, parametres ?? "", fil),
                (CommandesMainsJarvitel.Agir, { } outil) => await AgirAsync(outil, parametres ?? "", fil),
                (CommandesMainsJarvitel.Demande, { } id) => EtatDemande(id, fil),
                _ => Reponse.Echec(404, MotifsPorteJarvitel.RouteInconnue,
                                   $"Commande inconnue : « {commande} {nom} ». Commandes : outils, lire <outil>, agir <outil>, demande <id>."),
            };
        }
        catch (Exception e)
        {
            // Une erreur d'outil (ou de catalogue) part a Autowin avec son message, jamais avalee.
            Debug.WriteLine($"[jarvitel] {commande} {nom} : {e}");
            reponse = Reponse.Echec(500, MotifsPorteJarvitel.Outil, e.Message);
        }
        try { return new ReponsePorteJarvitel(reponse.Code, JsonSerializer.Serialize(reponse.Corps, reponse.Corps.GetType(), Repartiteur.Json)); }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            // Un resultat que le JSON ne sait pas ecrire : dit comme une erreur de l'outil, pas un appel sans reponse.
            return new ReponsePorteJarvitel(500, JsonSerializer.Serialize(new { motif = MotifsPorteJarvitel.Outil, erreur = $"Résultat illisible : {e.Message}" }, Repartiteur.Json));
        }
    }

    private sealed record Reponse(int Code, object Corps)
    {
        public static Reponse Echec(int code, string motif, string erreur) => new(code, new { motif, erreur });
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

    /// <summary>L'etat d'une demande, pour l'echange qui l'a faite seulement : celle d'un autre echange n'existe pas pour lui.</summary>
    private Reponse EtatDemande(string id, string? fil)
    {
        lock (Verrou)
            return Demandes.TryGetValue(id, out var demande) && demande.Fil == fil
                ? new Reponse(200, demande.Etat())
                : Reponse.Echec(404, MotifsPorteJarvitel.DemandeInconnue, $"Aucune demande « {id} » de cet échange dans cette application.");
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

    /// <summary>Ferme la porte : les demandes en attente sont refusees (rien n'est ecrit). L'abonnement au serveur se ferme avant
    /// (MainWindow) : plus aucun appel n'arrive.</summary>
    public ValueTask DisposeAsync()
    {
        if (Arret.IsCancellationRequested) return ValueTask.CompletedTask;
        Arret.Cancel();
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
        if (ReferenceEquals(Ouverte, this)) Ouverte = null;
        // Arret n'est pas libere : une attente d'expiration encore en cours lit son jeton d'annulation (deja leve).
        return ValueTask.CompletedTask;
    }
}
