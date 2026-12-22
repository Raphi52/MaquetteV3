using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.TestHost;
using RigV3.Contrats.Socle;
using RigV3Desktop.Pont;

/// <summary>
/// La part du poste (Pont/SaisiesServeur.cs, lot 2) contre le vrai serveur : une saisie deposee par une page revient au demarrage
/// suivant, un geste fait l'efface en base, une panne ou un serveur plus ancien ne changent rien a l'application.
/// </summary>
static class Poste
{
    public static async Task Jouer(TestServer serveur, string greffe, string agent, Action<bool, string> exiger,
                                   Func<Task<IReadOnlyList<SaisieGardee>>> enBase, Func<CleSaisie[], Task> vider)
    {
        Console.WriteLine("--- Le poste : ce que l'agent commence revient au demarrage suivant");
        await vider([.. (await enBase()).Select(s => new CleSaisie(s.Ecran, s.Contexte))]);
        var reseau = new Reseau(serveur.CreateHandler(), agent);
        var essai = TimeSpan.FromMilliseconds(200);
        Task<SaisiesServeur> Demarrer() => SaisiesServeur.OuvrirAsync(new ClientServeur(new Uri("http://localhost"), reseau), greffe, "RDS-A", essai);
        void Deposer(string ecran, string? contenu, string contexte = "", bool presse = false) => SaisiesServeur.Deposer("page", ecran, contexte, contenu, presse);
        async Task<string> Base() => string.Join(" ", (await enBase()).OrderBy(s => s.Ecran, StringComparer.Ordinal).Select(s => $"{s.Ecran}={s.Contenu}"));
        async Task<bool> Devient(string attendu, double secondes = 5)
        {
            for (var t = Stopwatch.StartNew(); t.Elapsed.TotalSeconds < secondes; await Task.Delay(30)) if (await Base() == attendu) return true;
            return false;
        }

        // Sans serveur : tout reste dans l'application, d'une fenetre a l'autre.
        Deposer("DEMO", "1");
        exiger(SaisiesServeur.Lire() is [{ Ecran: "DEMO", Contenu: "1" }] && await SaisiesServeur.FermerAsync() && reseau.Appels.Count == 0,
            "sans serveur (demonstration) : la saisie passe d'une fenetre a l'autre, rien n'est envoye, la fermeture n'attend rien");

        await Demarrer();
        exiger(SaisiesServeur.Lire().Length == 0, "l'agent admis : le depot de la demonstration est remplace par le sien");
        reseau.Appels.Clear();
        foreach (var lettre in "SCI DU PARC") { Deposer("A", $"{lettre}"); await Task.Delay(5); }
        Deposer("A", "SCI", "g\0" + "12");
        exiger(await Base() == "" && await Devient("A=C A=SCI") && reseau.Appels.Count == 1,
            $"les frappes d'une seconde partent en un seul envoi, avec le dernier etat ({reseau.Appels.Count})");
        await Demarrer();
        exiger(SaisiesServeur.Lire().Length == 2 && SaisiesServeur.Lire().Any(s => s is { Ecran: "A", Contexte: "g\012", Contenu: "SCI" } && s.Le.Date == DateTime.Now.Date),
            "le programme rouvert relit les deux, avec leur contexte et leur date");
        reseau.Appels.Clear();
        Deposer("A", "C");
        Deposer("A", null, "jamais vu");
        await Task.Delay(1300);
        exiger(reseau.Appels.Count == 0, "un etat identique, ou l'effacement de rien, n'appelle pas le serveur");

        Deposer("A", null);
        exiger(await Devient("A=SCI", 0.7), "un geste fait l'efface en base tout de suite, sans attendre la pause");
        Deposer("A", "reste", "g\0" + "12", presse: true);
        exiger(await Devient("A=reste", 0.7), "une partie enregistree : ce qui reste a finir part aussi tout de suite");

        Console.WriteLine("--- Le poste : la fermeture");
        Deposer("A", "derniere frappe", "g\0" + "12");
        exiger(await SaisiesServeur.FermerAsync() && await Base() == "A=derniere frappe", "fermee juste apres la frappe : la saisie est partie avant l'arret");
        reseau.Appels.Clear();
        exiger(await SaisiesServeur.FermerAsync() && reseau.Appels.Count == 0, "un second appel (App.OnExit) ne renvoie rien");
        reseau.Panne = Panne.Muet;
        Deposer("A", "perdue", "g\0" + "12");
        var duree = Stopwatch.StartNew();
        exiger(!await SaisiesServeur.FermerAsync(TimeSpan.FromMilliseconds(600)) && duree.ElapsedMilliseconds is > 400 and < 2500,
            $"un serveur qui ne repond pas ne retient pas la fermeture ({duree.ElapsedMilliseconds} ms pour 600)");
        reseau.Panne = Panne.UneCoupure;
        Deposer("A", "apres coupure", "g\0" + "12");
        exiger(await SaisiesServeur.FermerAsync() && await Base() == "A=apres coupure", "une coupure d'un instant a la fermeture : le second essai passe");

        Console.WriteLine("--- Le poste : pannes et serveur plus ancien");
        await Demarrer();
        reseau.Panne = Panne.Coupe;
        Deposer("A", null, "g\0" + "12");
        Deposer("B", "1");
        await Task.Delay(1500);
        Deposer("B", "2");
        reseau.Appels.Clear();
        await Task.Delay(1000);
        var enPanne = reseau.Appels.Count;
        exiger(await Base() == "A=apres coupure" && enPanne <= 3 && SaisiesServeur.Lire() is [{ Contenu: "2" }],
            $"serveur en panne : la page garde son dernier etat, les essais s'espacent ({enPanne} en une seconde)");
        reseau.Panne = Panne.Aucune;
        exiger(await Devient("B=2", 8), "le serveur revenu : l'effacement et le DERNIER etat partent d'eux-memes");

        reseau.Panne = Panne.Coupe;
        await Demarrer();
        var annonces = new List<ChangementSaisie>();
        void Noter(ChangementSaisie c) { lock (annonces) annonces.Add(c); }
        SaisiesServeur.Changee += Noter;
        Deposer("C", "neuve");
        reseau.Panne = Panne.Aucune;
        exiger(await Devient("B=2 C=neuve") && SaisiesServeur.Lire().Length == 2 && annonces.Any(c => c is { Page: "", Quoi: ChangementSaisie.Posee, Ecran: "B", Contenu: "2" }),
            "ouvert pendant une panne : ce que la base gardait n'est pas ecrase, il est relu et annonce aux pages");

        Console.WriteLine("--- Le poste : une saisie refusee ne retient pas les autres");
        annonces.Clear();
        Deposer("B", null);
        Deposer("C", new string('x', BornesSaisies.TailleContenu + 1));
        Deposer("D", "gardee");
        exiger(await Devient("C=neuve D=gardee") && annonces.Any(c => c is { Quoi: ChangementSaisie.Jugee, Ecran: "C", Refus.Length: > 0 }),
            "trop lourde : ecartee et dite, l'autre est gardee");
        Deposer("C", "courte");
        exiger(await Devient("C=courte D=gardee") && annonces.Any(c => c is { Quoi: ChangementSaisie.Jugee, Ecran: "C", Refus: null }), "raccourcie : gardee de nouveau, et dite");
        for (var n = 3; n <= BornesSaisies.SaisiesParAgent; n++) Deposer("PLEIN", "[]", $"{n}");
        await SaisiesServeur.FermerAsync();
        annonces.Clear();
        Deposer("E", "201e");
        Deposer("D", "changee");
        var passe = await Devient(string.Join(" ", ["C=courte", "D=changee", .. Enumerable.Repeat("PLEIN=[]", BornesSaisies.SaisiesParAgent - 2)]));
        exiger(passe && annonces.Any(c => c is { Quoi: ChangementSaisie.Jugee, Ecran: "E" } && c.Refus!.Contains("200")),
            "la 201e est refusee avec le motif du serveur ; une saisie deja gardee, envoyee avec elle, change quand meme");
        Deposer("C", null);
        exiger(await Devient(string.Join(" ", ["D=changee", "E=201e", .. Enumerable.Repeat("PLEIN=[]", BornesSaisies.SaisiesParAgent - 2)])),
            "une place se libere : la refusee est gardee, sans que l'agent y retouche");
        SaisiesServeur.Changee -= Noter;

        reseau.Panne = Panne.SansRoute;
        await Demarrer();
        reseau.Appels.Clear();
        Deposer("A", "locale");
        await Task.Delay(1300);
        exiger(SaisiesServeur.Lire() is [{ Contenu: "locale" }] && reseau.Appels.Count == 0 && await SaisiesServeur.FermerAsync(),
            "un serveur sans ces adresses : l'application garde ses saisies en memoire, sans un appel de plus ni attente a la fermeture");
        reseau.Panne = Panne.Muet;
        duree.Restart();
        await Demarrer();
        exiger(duree.Elapsed < SaisiesServeur.AttenteOuverture + TimeSpan.FromSeconds(1), $"un serveur muet ne retient pas l'ouverture ({duree.ElapsedMilliseconds} ms)");
        reseau.Panne = Panne.Aucune;
    }

    private enum Panne { Aucune, Coupe, UneCoupure, Muet, SansRoute }

    private sealed class Reseau(HttpMessageHandler serveur, string agent) : DelegatingHandler(serveur)
    {
        public Panne Panne;
        public System.Collections.Concurrent.ConcurrentQueue<string> Appels { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage demande, CancellationToken ct)
        {
            Appels.Enqueue($"{demande.Method}");
            switch (Panne)
            {
                case Panne.UneCoupure: Panne = Panne.Aucune; throw new HttpRequestException("coupure");
                case Panne.Coupe: throw new HttpRequestException("coupe");
                case Panne.Muet: await Task.Delay(Timeout.Infinite, ct); break;
                case Panne.SansRoute: return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("") };
            }
            demande.Headers.Remove(RoutesIdentite.EnTeteCompte);
            demande.Headers.Add(RoutesIdentite.EnTeteCompte, agent);
            return await base.SendAsync(demande, ct);
        }
    }
}
