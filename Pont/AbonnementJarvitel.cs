using System.Diagnostics;
using System.Net.Http;
using RigV3.Contrats.Jarvitel;

namespace RigV3Desktop.Pont;

/// <summary>
/// LE TRANSPORT DES MAINS DE JARVITEL (plan-9741df71, lot 4, decision 5) : l'application s'abonne aux appels d'outils de SES echanges
/// sur le serveur RIG V3, par une connexion SORTANTE (attente longue de 25 s, Contrats/Jarvitel/MainsJarvitel.cs), les joue avec le
/// coeur de ses mains (<see cref="PorteJarvitel.TraiterAsync"/>) et rend chaque resultat. Rien n'ecoute sur le poste de l'agent : la
/// meme chose en dev, sur un poste d'Amitel, et chez un greffier sur un serveur RDS.
///
/// L'abonnement porte la session de l'application (<see cref="ChatJarvitel.Session"/>) : le serveur ne lui remet que les appels des
/// echanges ouverts par cette session, a son nom et dans son greffe. Il pose <see cref="ChatJarvitel.AvecSesMains"/> : vrai tant que le
/// serveur le tient, faux sinon (Jarvitel explique alors une tache au lieu de la faire). Serveur muet : il reprend seul, attente
/// croissante (1 s, 2 s… 30 s). A la fermeture, il le dit au serveur : les appels en cours echouent aussitot (« application fermée »).
/// Branche par MainWindow ; banc : tests/JarvitelPorteCheck.
/// </summary>
public sealed class AbonnementJarvitel : IAsyncDisposable
{
    private static readonly TimeSpan PauseMin = TimeSpan.FromSeconds(1), PauseMax = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DelaiFin = TimeSpan.FromSeconds(5);

    private readonly PorteJarvitel porte;
    private readonly ClientServeur serveur;
    private readonly string greffe;
    private readonly CancellationTokenSource arret = new();
    private readonly Task boucle;
    private int disposee;

    private AbonnementJarvitel(PorteJarvitel porte, ClientServeur serveur, string greffe)
    {
        this.porte = porte;
        this.serveur = serveur;
        this.greffe = greffe;
        boucle = Task.Run(BouclerAsync);
    }

    /// <summary>Abonne l'application de l'agent (greffe <paramref name="greffe"/>, session <see cref="ChatJarvitel.Session"/>) aux appels
    /// d'outils du serveur <paramref name="serveur"/>, joues par <paramref name="porte"/>.</summary>
    public static AbonnementJarvitel Demarrer(PorteJarvitel porte, ClientServeur serveur, string greffe) => new(porte, serveur, greffe);

    private async Task BouclerAsync()
    {
        var pause = PauseMin;
        var signale = false;
        // La premiere prise, sans attente : le serveur tient l'abonnement des sa reponse, Jarvitel a ses mains aussitot.
        var attente = 0;
        while (!arret.IsCancellationRequested)
        {
            AppelMainsJarvitel[] appels;
            try
            {
                appels = await serveur.LireAsync<AppelMainsJarvitel[]>(RoutesMainsJarvitel.AppelsPour(greffe, ChatJarvitel.Session, attente), arret.Token);
            }
            catch (OperationCanceledException) when (arret.IsCancellationRequested) { break; }
            catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
            {
                ChatJarvitel.AvecSesMains = false;
                attente = 0;
                Debug.WriteLine($"[jarvitel] abonnement aux appels d'outils : {e.Message}");
                // Un refus du serveur (route absente, agent refuse) n'est pas une coupure : il part une fois au journal technique.
                if (!signale && e is ErreurServeur { CodeHttp: >= 400 and < 500 and not 408 and not 429 })
                {
                    signale = true;
                    _ = SignalementErreurs.SignalerDepuisLePontAsync("AbonnementJarvitel", e);
                }
                try { await Task.Delay(pause, arret.Token); }
                catch (OperationCanceledException) { break; }
                pause = TimeSpan.FromTicks(Math.Min(pause.Ticks * 2, PauseMax.Ticks));
                continue;
            }
            pause = PauseMin;
            attente = RoutesBoiteJarvitel.AttenteAuPlus;
            ChatJarvitel.AvecSesMains = true;
            // Chaque appel a sa course : un outil long ne retient ni les autres, ni la prise suivante.
            foreach (var appel in appels) _ = JouerAsync(appel);
        }
        ChatJarvitel.AvecSesMains = false;
    }

    /// <summary>Joue l'appel et rend son resultat. Un resultat qui ne part pas (serveur coupe) laisse rig.mjs sur « délai ».</summary>
    private async Task JouerAsync(AppelMainsJarvitel appel)
    {
        var reponse = await porte.TraiterAsync(appel.Commande, appel.Nom, appel.Parametres, appel.Fil);
        try
        {
            await serveur.EnvoyerAsync<ResultatMainsJarvitel, ResultatMainsJarvitelRecu>(RoutesMainsJarvitel.ResultatPour(greffe, appel.Appel),
                new ResultatMainsJarvitel(ChatJarvitel.Session, reponse.Code, reponse.Corps), CancellationToken.None);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            Debug.WriteLine($"[jarvitel] resultat de l'appel {appel.Appel} non rendu : {e.Message}");
        }
    }

    /// <summary>Se desabonne : plus de prise, et le serveur l'apprend (ses appels en cours echouent aussitot). Serveur muet : il le
    /// saura de lui-meme, l'application n'etant plus revenue depuis 30 s.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposee, 1) == 1) return;
        arret.Cancel();
        await boucle;
        using var delai = new CancellationTokenSource(DelaiFin);
        try
        {
            await serveur.EnvoyerAsync<FinMainsJarvitel, ResultatMainsJarvitelRecu>(RoutesMainsJarvitel.FinPour(greffe),
                new FinMainsJarvitel(ChatJarvitel.Session), delai.Token);
        }
        catch (Exception e) when (e is ErreurServeur or HttpRequestException or TaskCanceledException)
        {
            Debug.WriteLine($"[jarvitel] fin de l'abonnement non dite au serveur : {e.Message}");
        }
        ChatJarvitel.AvecSesMains = false;
        arret.Dispose();
    }
}
