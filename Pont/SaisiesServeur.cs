// fix-ok: CS0246 HttpRequestException -- un projet WPF n'importe pas System.Net.Http d'office (meme cause que PreferencesServeur.cs).
using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

// ============================================================
// LES SAISIES COMMENCEES DE L'AGENT, GARDEES DANS LA BASE DE SON GREFFE (SOC-030, plan « les saisies commencees
// survivent a la fermeture », lot 2, 22/12/2026) : la part du poste. Adresses et bornes : Contrats/Socle/Saisies.cs.
//
//   1. A l'ouverture, une fois l'agent admis (MainWindow), ses saisies sont lues ici. Chaque page les demande
//      (« Saisies.Lire ») AVANT de monter ses ecrans (web/src/saisies.ts).
//   2. La page depose l'etat de chaque saisie a chaque changement (« Saisies.Deposer »). Il est retenu ICI aussitot :
//      ce depot fait foi entre les fenetres, un onglet sorti ou ramene y retrouve la sienne. Il part au serveur
//      apres une courte pause ; un effacement part tout de suite.
//   3. Une panne garde le dernier etat de chaque saisie et reessaie, de plus en plus espace. Une route absente
//      (serveur plus ancien) arrete les envois. Sans serveur (demonstration), tout reste en memoire.
//   4. A la fermeture, FermerAsync envoie ce qui reste, avec une attente bornee (MainWindow, App.OnExit).
//
// Un envoi est tout ou rien : refuse (400), il est rejoue saisie par saisie, la fautive est ecartee et dite a l'agent.
// CE SONT DES DONNEES DE DOSSIERS : ni contenu ni contexte dans une trace.
//
// Ce fichier ne depend que de ClientServeur, de SessionAgent et de Contrats/ : le banc tests/SaisiesGardeesCheck le compile seul.
// ============================================================

/// <summary>Une saisie gardee, telle que la page la recoit ; <paramref name="Le"/> : son dernier changement.</summary>
public sealed record SaisieDuPoste(string Ecran, string Contexte, string Contenu, DateTime Le);

/// <summary>Ce que les pages apprennent (evenement « saisies »).</summary>
/// <param name="Page">La page qui a depose, et qui le sait deja ; vide quand le changement vient d'ici.</param>
/// <param name="Quoi"><see cref="Posee"/>, <see cref="Effacee"/> ou <see cref="Jugee"/>.</param>
/// <param name="Refus">Jugee : pourquoi le serveur ne la garde pas ; null s'il la garde de nouveau.</param>
public sealed record ChangementSaisie(string Page, string Quoi, string Ecran, string Contexte, string? Contenu, DateTime Le, string? Refus)
{
    public const string Posee = "posee", Effacee = "effacee", Jugee = "jugee";
}

public sealed class SaisiesServeur
{
    /// <summary>La pause avant un envoi : les frappes de cette duree partent ensemble. C'est aussi ce qu'un plantage peut perdre.</summary>
    public static readonly TimeSpan Regroupement = TimeSpan.FromSeconds(1);

    /// <summary>Ce que l'ouverture attend au plus : au-dela, l'application s'ouvre et la lecture se refait derriere elle.</summary>
    public static readonly TimeSpan AttenteOuverture = TimeSpan.FromSeconds(5);

    /// <summary>Ce que la fermeture attend au plus un serveur qui ne repond pas.</summary>
    public static readonly TimeSpan AttenteFermeture = TimeSpan.FromSeconds(4);

    private static readonly TimeSpan EssaiLePlusEspace = TimeSpan.FromMinutes(1);

    /// <summary>Le depot de cette application ; en memoire seulement tant qu'aucun agent n'est admis (demonstration).</summary>
    public static SaisiesServeur Actif { get; private set; } = new(null, "", "", TimeSpan.Zero);

    /// <summary>Une saisie a change : les autres pages l'apprennent (MainWindow). Leve sur le fil de l'appelant ou du pool.</summary>
    public static event Action<ChangementSaisie>? Changee;

    private readonly ClientServeur? client;
    private readonly string greffe, serveur;
    private readonly TimeSpan premierEssai;
    private readonly object verrou = new();
    private readonly SemaphoreSlim unEnvoiALaFois = new(1, 1);
    private readonly Timer minuteur;

    /// <summary>Le dernier etat de chaque saisie : ce qui fait foi.</summary>
    private readonly Dictionary<CleSaisie, SaisieDuPoste> saisies = [];
    /// <summary>Ce que le serveur a confirme.</summary>
    private readonly Dictionary<CleSaisie, string> tenues = [];
    /// <summary>Ce que le serveur a ou peut avoir (lu, ou envoye sans reponse) : seul cela s'efface.</summary>
    private readonly HashSet<CleSaisie> connues = [];
    /// <summary>Ce qui a change depuis son dernier envoi. Le contenu se lit dans <see cref="saisies"/> au moment de partir.</summary>
    private readonly HashSet<CleSaisie> aEnvoyer = [];
    private readonly HashSet<CleSaisie> refusees = [];

    private DateTime? echeance;
    private int echecs;
    private bool lue, sansRoute, fermetureFaite;

    private SaisiesServeur(ClientServeur? client, string greffe, string serveur, TimeSpan premierEssai)
    {
        (this.client, this.greffe, this.serveur, this.premierEssai) = (client, greffe, serveur, premierEssai);
        minuteur = new Timer(_ => _ = EnvoyerEnFondAsync());
    }

    /// <summary>L'ouverture de l'application : l'agent admis dans un greffe, ses saisies sont lues ; sinon rien.</summary>
    public static Task BrancherSessionAsync()
        => ClientServeur.Actif is { } client && SessionAgent.CodeGreffe is { } greffe ? OuvrirAsync(client, greffe) : Task.CompletedTask;

    /// <summary>Lit les saisies de l'agent et rend le depot actif. Une panne n'empeche rien : la lecture sera refaite.</summary>
    /// <param name="serveur">Le serveur RDS ; null = ce poste.</param>
    /// <param name="premierEssai">Le delai avant le premier nouvel essai apres une panne ; null = 5 secondes.</param>
    public static async Task<SaisiesServeur> OuvrirAsync(ClientServeur client, string greffe, string? serveur = null, TimeSpan? premierEssai = null)
    {
        var precedent = Actif;
        var depot = new SaisiesServeur(client, greffe, serveur ?? Environment.MachineName, premierEssai ?? TimeSpan.FromSeconds(5));
        Actif = depot;
        precedent.minuteur.Dispose();
        using var attente = new CancellationTokenSource(AttenteOuverture);
        await depot.EnvoyerAsync(attente.Token);
        return depot;
    }

    /// <summary>Toutes les saisies de l'agent : une page les prend avant de monter ses ecrans.</summary>
    [JSInvokable("Saisies.Lire")]
    public static SaisieDuPoste[] Lire() => Actif.Toutes();

    public SaisieDuPoste[] Toutes() { lock (verrou) return [.. saisies.Values]; }

    /// <summary>Une saisie gardee, pour ce que le C# tient lui-meme (Pont/PlanTravailSaisies.cs) ; null : rien.</summary>
    public static SaisieDuPoste? Prendre(string ecran, string contexte)
    {
        var depot = Actif;
        lock (depot.verrou) return depot.saisies.GetValueOrDefault(new(ecran, contexte));
    }

    /// <summary>L'etat d'une saisie, depose par une page a chaque changement ; <paramref name="contenu"/> null : finie, videe ou abandonnee.</summary>
    /// <param name="toutDeSuite">Une partie vient d'etre enregistree : l'ancien etat ne doit pas revenir apres un plantage.</param>
    [JSInvokable("Saisies.Deposer")]
    public static void Deposer(string page, string ecran, string contexte, string? contenu, bool toutDeSuite)
        => Actif.Retenir(page, ecran, contexte, contenu, toutDeSuite);

    private void Retenir(string page, string ecran, string contexte, string? contenu, bool toutDeSuite)
    {
        var cle = new CleSaisie(ecran, contexte);
        var maintenant = DateTime.Now;
        lock (verrou)
        {
            if (contenu is null ? !saisies.Remove(cle) : saisies.GetValueOrDefault(cle)?.Contenu == contenu) return;
            aEnvoyer.Add(cle);
            fermetureFaite = false;
            if (contenu is not null) saisies[cle] = new(ecran, contexte, contenu, maintenant);
            else
            {
                refusees.Remove(cle);
                aEnvoyer.UnionWith(refusees);   // une place se libere : celles que la borne avait ecartees retentent
            }
            // En panne, le prochain essai est deja prevu : une frappe ne l'avance pas.
            if (echecs == 0) Planifier(contenu is null || toutDeSuite ? TimeSpan.Zero : Regroupement);
        }
        Changee?.Invoke(new(page, contenu is null ? ChangementSaisie.Effacee : ChangementSaisie.Posee, ecran, contexte, contenu, maintenant, null));
    }

    /// <summary>Sous le verrou. Un envoi deja prevu plus tot l'emporte.</summary>
    private void Planifier(TimeSpan delai)
    {
        if (client is null || sansRoute || Actif != this) return;
        var quand = DateTime.UtcNow + delai;
        if (echeance <= quand) return;
        echeance = quand;
        minuteur.Change(delai, Timeout.InfiniteTimeSpan);
    }

    private async Task EnvoyerEnFondAsync()
    {
        lock (verrou) echeance = null;
        try { await EnvoyerAsync(CancellationToken.None); }
        // Le rappel d'un minuteur n'a personne pour attraper : tracee, l'erreur n'arrete pas l'application.
        catch (Exception e) { Trace.WriteLine($"RigV3 SOC-030 : envoi des saisies en echec ({e.GetType().Name})."); }
    }

    /// <summary>Envoie ce qui attend, un envoi a la fois. Faux apres une panne : tout ce qui n'est pas confirme reste a envoyer.</summary>
    private async Task<bool> EnvoyerAsync(CancellationToken ct)
    {
        if (client is null || sansRoute) return true;
        await unEnvoiALaFois.WaitAsync(ct).ConfigureAwait(false);
        var aEffacer = new List<CleSaisie>();
        var aPoser = new List<SaisieAGarder>();
        try
        {
            if (!lue) await LireLeServeurAsync(client, ct).ConfigureAwait(false);
            lock (verrou)
            {
                foreach (var cle in aEnvoyer)
                {
                    if (!saisies.TryGetValue(cle, out var s)) { if (connues.Contains(cle)) aEffacer.Add(cle); }
                    else if (tenues.GetValueOrDefault(cle) != s.Contenu) aPoser.Add(new(s.Ecran, s.Contexte, s.Contenu));
                }
                aEnvoyer.Clear();
            }
            if (aEffacer.Count > 0)
            {
                // Par paquets : la borne du serveur vaut aussi pour un effacement.
                foreach (var paquet in aEffacer.Chunk(BornesSaisies.SaisiesParAgent))
                    await client.EnvoyerAsync<EffacementSaisies, int>(RoutesSaisies.Pour(RoutesSaisies.Effacement, greffe), new(paquet), ct).ConfigureAwait(false);
                lock (verrou) foreach (var cle in aEffacer) { tenues.Remove(cle); connues.Remove(cle); }
                aEffacer.Clear();
            }
            foreach (var trop in aPoser.Where(s => HorsBornes(s) is not null).ToList())
            {
                aPoser.Remove(trop);
                Juger(trop, HorsBornes(trop));
            }
            foreach (var paquet in aPoser.Chunk(BornesSaisies.SaisiesParAgent)) await PoserAsync(client, paquet, ct).ConfigureAwait(false);
            lock (verrou)
            {
                echecs = 0;
                if (aEnvoyer.Count > 0) Planifier(Regroupement);
            }
            return true;
        }
        catch (ErreurServeur e) when (e.CodeHttp is 404 or 405)
        {
            // Un serveur plus ancien : les saisies vivent dans cette application, comme avant.
            sansRoute = true;
            Trace.WriteLine($"RigV3 SOC-030 : ce serveur ne garde pas les saisies ({e.CodeHttp}).");
            return true;
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or OperationCanceledException or System.IO.IOException)
        {
            lock (verrou)
            {
                // Le serveur a pu ecrire avant la coupure : ce qui n'est pas confirme repart, avec son dernier etat.
                aEnvoyer.UnionWith(aEffacer);
                aEnvoyer.UnionWith(aPoser.Where(s => tenues.GetValueOrDefault(Cle(s)) != s.Contenu && !refusees.Contains(Cle(s))).Select(Cle));
                var delai = TimeSpan.FromTicks(Math.Min(EssaiLePlusEspace.Ticks, premierEssai.Ticks << Math.Min(echecs, 10)));
                if (echecs++ == 0) Trace.WriteLine($"RigV3 SOC-030 : saisies non envoyees ({e.GetType().Name}), nouvel essai dans {delai.TotalSeconds:0} s.");
                Planifier(delai);
            }
            return false;
        }
        finally { unEnvoiALaFois.Release(); }
    }

    /// <summary>Ce que le serveur garde. Lu apres une panne d'ouverture, il s'ajoute : ce que l'agent a fait depuis l'emporte.</summary>
    private async Task LireLeServeurAsync(ClientServeur client, CancellationToken ct)
    {
        var lues = await client.LireAsync<SaisiesAgent>(RoutesSaisies.Pour(RoutesSaisies.Saisies, greffe), ct).ConfigureAwait(false);
        var ajoutees = new List<SaisieDuPoste>();
        lock (verrou)
        {
            foreach (var s in lues.Saisies)
            {
                var cle = new CleSaisie(s.Ecran, s.Contexte);
                connues.Add(cle);
                tenues[cle] = s.Contenu;
                if (saisies.ContainsKey(cle) || aEnvoyer.Contains(cle)) continue;
                ajoutees.Add(saisies[cle] = new(s.Ecran, s.Contexte, s.Contenu, s.ModifieeLe));
            }
            lue = true;
        }
        foreach (var s in ajoutees) Changee?.Invoke(new("", ChangementSaisie.Posee, s.Ecran, s.Contexte, s.Contenu, s.Le, null));
    }

    /// <summary>Pose un paquet ; refuse, chaque saisie est rejouee seule, et la fautive est ecartee sans retenir les autres.</summary>
    private async Task PoserAsync(ClientServeur client, SaisieAGarder[] paquet, CancellationToken ct)
    {
        lock (verrou) foreach (var s in paquet) { connues.Add(Cle(s)); tenues.Remove(Cle(s)); refusees.Remove(Cle(s)); }
        try
        {
            await client.ModifierAsync<EnvoiSaisies, int>(RoutesSaisies.Pour(RoutesSaisies.Saisies, greffe), new(paquet, serveur), ct).ConfigureAwait(false);
            foreach (var s in paquet)
            {
                lock (verrou) tenues[Cle(s)] = s.Contenu;
                Juger(s, null);
            }
        }
        catch (ErreurServeur e) when (e.CodeHttp is 400 or 413)
        {
            if (paquet is [var seule]) Juger(seule, Motif(e));
            else foreach (var s in paquet) await PoserAsync(client, [s], ct).ConfigureAwait(false);
        }
    }

    private readonly HashSet<CleSaisie> refusDits = [];

    /// <summary>Le serveur garde cette saisie (null) ou la refuse : l'agent l'apprend quand cela change.</summary>
    private void Juger(SaisieAGarder s, string? refus)
    {
        lock (verrou)
        {
            if (refus is null) { if (!refusDits.Remove(Cle(s))) return; }
            else
            {
                refusees.Add(Cle(s));
                if (!refusDits.Add(Cle(s))) return;
            }
        }
        Changee?.Invoke(new("", ChangementSaisie.Jugee, s.Ecran, s.Contexte, null, DateTime.Now, refus));
    }

    /// <summary>Ce que le serveur refuserait a coup sur : inutile de le lui envoyer a chaque pause.</summary>
    private static string? HorsBornes(SaisieAGarder s)
        => s.Contenu.Length > BornesSaisies.TailleContenu ? "elle est trop longue."
            : s.Ecran.Length is 0 or > BornesSaisies.LongueurEcran || s.Contexte?.Length > BornesSaisies.LongueurContexte ? "cet écran ne peut pas être gardé."
            : null;

    private static string Motif(ErreurServeur e)
    {
        try { return JsonSerializer.Deserialize<RefusGreffe>(e.Corps ?? "", JsonSerializerOptions.Web)?.Motif ?? "le serveur la refuse."; }
        catch (JsonException) { return "le serveur la refuse."; }
    }

    private static CleSaisie Cle(SaisieAGarder s) => new(s.Ecran, s.Contexte);

    /// <summary>La fermeture : ce qui attend part maintenant, en <see cref="AttenteFermeture"/> au plus. Un second appel sans rien de
    /// neuf ne fait rien. Faux : quelque chose n'est pas parti.</summary>
    public static async Task<bool> FermerAsync(TimeSpan? attente = null)
    {
        var depot = Actif;
        lock (depot.verrou)
        {
            if (depot.fermetureFaite) return depot.aEnvoyer.Count == 0;
            depot.fermetureFaite = true;
        }
        using var borne = new CancellationTokenSource(attente ?? AttenteFermeture);
        try
        {
            // Une coupure d'un instant ne coute pas la derniere saisie : un second essai, dans la meme attente.
            for (var pannes = 0; depot.EnAttente && pannes < 2;)
                if (!await depot.EnvoyerAsync(borne.Token).ConfigureAwait(false) && ++pannes < 2)
                    await Task.Delay(300, borne.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }   // un envoi precedent tient encore la place : l'attente est ecoulee
        if (!depot.EnAttente) return true;
        Trace.WriteLine("RigV3 SOC-030 : des saisies n'ont pas pu partir a la fermeture.");
        return false;
    }

    private bool EnAttente { get { lock (verrou) return client is not null && !sansRoute && aEnvoyer.Count > 0; } }
}
