using System.IO;
using System.Windows;

namespace RigV3Desktop;

/// <summary>
/// Fenetre hote. Son contenu est une page React servie par un controle WebView2
/// (voir MainWindow.xaml) ; sa racine est l'application entiere, accueil et plan
/// de travail (Pont/Racines.cs, RacinePlanTravail).
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>Ce que la page de cette fenetre monte. Les commandes de fenetre
    /// et le passe-plat des documents sont ceux de l'application (App).</summary>
    public Pont.RacinePlanTravail Racine { get; } = new(App.Fenetre, App.Partage);

    public MainWindow()
    {
        // Le journal des gels du fil de l'interface et de la page (Pont/SondeGels.cs), avant tout le reste : un gel du
        // demarrage compte aussi.
        Pont.SondeGels.Demarrer(Dispatcher);
        using (Pont.SondeGels.Operation("fenetre:Initialiser")) InitializeComponent();
        Loaded += async (_, _) =>
        {
            var preparationPont = Pont.Repartiteur.PreparerAsync();
            // Le selecteur de couleur des listes deroulantes (theme sombre) est
            // fixe par PageWeb. Cela ne suffit PAS pour les lignes : sans fond
            // OPAQUE, elles restent blanches sous un texte clair (regle
            // `select option`, rig-charte.css).
#if DEBUG
            await ViderCacheAuDemarrage();
#endif
            // Le pilote ouvre l'exploitation sur la base commune, sans préférences ni onglets de greffe.
            if (Pont.EcranJarvitel.Demande)
            {
                await preparationPont;
                if (Racine.Fermee) return;
                Ouverture = new Pont.EcranJarvitel(App.Fenetre);
                await Pont.PageWeb.Brancher(Vue, Ouverture);
                return;
            }
            // SOC-001 et lot 10 : branchee au serveur, la page attend de savoir QUEL greffe
            // s'ouvre (le greffe du lancement, sinon ceux du poste) et QUI l'ouvre (sa session
            // Windows, jugee dans la base de ce greffe). Plusieurs greffes : l'ecran de choix,
            // comme la fenetre de connexion de la V2 ; un agent refuse voit l'ecran de refus a la
            // place de l'application, qui n'est jamais ouverte (Pont/SessionAgent.cs).
            var ouverture = await Pont.SessionAgent.PreparerAsync(() => Pont.ClientServeur.Actif,
                Environment.GetCommandLineArgs()[1..],
                Environment.GetEnvironmentVariable(Pont.SessionAgent.VariableGreffesDuPoste));
            // fix-ok: cause lue dans le code -- rien ne relisait les reglages ailleurs qu'en %APPDATA% (AccueilEtat.Chemin) ;
            // l'accueil les charge a son montage (PlanTravail.Initialiser) : la reprise doit passer avant Brancher.
            // SOC-013 : l'agent admis retrouve ses reglages (lus dans la base du greffe, poses dans accueil.json AVANT
            // l'accueil) et les documents qui l'attendaient, quel que soit le serveur RDS (Pont/PreferencesServeur.cs).
            // Chaque document recu -- a l'ouverture (CA04) comme a la releve (CA03) -- s'ouvre dans une fenetre de
            // document : l'abonnement se pose AVANT la session, pendant laquelle arrivent ceux qui attendaient.
            Pont.DocumentsRecus.Brancher(new AfficheurFenetres(), AccueilEtat.DossierPiecesJointes);
            // SOC-030 : ses saisies commencees aussi, avant que la page monte ses ecrans (Pont/SaisiesServeur.cs).
            if (ouverture.Identite is { Admis: true })
                await Task.WhenAll(Pont.PreferencesServeur.BrancherSessionAsync(ReleveDocuments), Pont.SaisiesServeur.BrancherSessionAsync());
            Ouverture = ouverture switch
            {
                { AChoisir.Length: > 0 } => new Pont.RacineChoixGreffe(ouverture, async greffe =>
                {
                    var identite = await Pont.SessionAgent.OuvrirAsync(Pont.ClientServeur.Actif!, greffe);
                    if (identite.Admis)
                    {
                        await Task.WhenAll(Pont.PreferencesServeur.BrancherSessionAsync(ReleveDocuments), Pont.SaisiesServeur.BrancherSessionAsync());
                        await Racine.Plan.PreparerOuvertureAsync();
                        OuvrirMainsJarvitel();
                    }
                    return identite;
                }, Racine, App.Fenetre),
                { Identite: { Admis: false } refus } => new Pont.RacineRefus(refus, App.Fenetre),
                _ => null,
            };
            if (Ouverture is null) await Task.WhenAll(preparationPont, Racine.Plan.PreparerOuvertureAsync());
            else await preparationPont;
            if (Racine.Fermee) return;
            Page = await Pont.PageWeb.Brancher(Vue, Ouverture ?? Racine);
            // L'application s'ouvre d'emblee (agent admis dans son seul greffe) : Jarvitel a ses mains, par le serveur.
            // Ecran de choix : apres le choix (ci-dessus) ; ecran de refus : jamais ; demonstration (sans serveur) : jamais.
            if (Ouverture is null) OuvrirMainsJarvitel();
        };
        Pont.SaisiesServeur.Changee += SignalerSaisie;
        Closed += async (_, _) =>
        {
            Pont.SaisiesServeur.Changee -= SignalerSaisie;
            await LibererAsync();
        };
    }

    // ============ LA FERMETURE ============
    // Mesure sur le bureau cache (22/12/2026, conv-3081) : App.xaml est en ShutdownMode=OnMainWindowClose, l'application s'arrete
    // des que Closed rend la main. Ce qui suit un await dans Closed ne tourne JAMAIS (un await d'une milliseconde n'est pas revenu :
    // Closed a 33.321, Exit a 33.327) ; les derniers reglages de l'agent n'etaient donc pas envoyes. La fermeture se fait en deux
    // temps : la fenetre se cache, ce qui reste part, puis elle se ferme pour de bon.
    // Windows qui ferme la session ne laisse pas retenir la fenetre : App.OnExit attend alors le meme envoi.

    /// <summary>Ce que la fermeture attend au plus, tout compris.</summary>
    private static readonly TimeSpan AttenteFermeture = TimeSpan.FromSeconds(5);

    private bool EnFermeture, PretAFermer;

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        // Jamais montree (un banc) : aucune page, rien a envoyer.
        if (e.Cancel || PretAFermer || !IsLoaded) return;
        e.Cancel = true;
        if (EnFermeture) return;
        EnFermeture = true;
        _ = FinirPuisFermerAsync();
    }

    private async Task FinirPuisFermerAsync()
    {
        try
        {
            // Apres l'evenement : WPF refuse de cacher une fenetre pendant qu'il la ferme.
            await System.Windows.Threading.Dispatcher.Yield();
            var pages = Application.Current.Windows.OfType<FenetreVue>().ToList();
            foreach (Window fenetre in Application.Current.Windows) fenetre.Hide();
            // La derniere frappe est encore en route dans la page : elle passe d'abord.
            await Task.WhenAll(pages.Select(p => p.Vue).Append(Vue).Select(Pont.PageWeb.AttendreSesMessagesAsync));
            await Task.WhenAll(DernierEnvoiAsync(), LibererAsync()).WaitAsync(AttenteFermeture);
        }
        catch (Exception e)
        {
            // Rien ne doit laisser une application cachee et vivante.
            System.Diagnostics.Trace.WriteLine($"RigV3 : fermeture incomplete ({e.GetType().Name} : {e.Message}).");
        }
        finally
        {
            PretAFermer = true;
            Close();
        }
    }

    private static Task? DernierEnvoi;

    /// <summary>Le dernier envoi des saisies et des reglages, une seule fois. Hors du fil de l'interface : App.OnExit le bloque en l'attendant.</summary>
    internal static Task DernierEnvoiAsync()
        => DernierEnvoi ??= Task.Run(() => Task.WhenAll(Pont.SaisiesServeur.FermerAsync(), Pont.PreferencesServeur.FermerAsync())
            .WaitAsync(AttenteFermeture));

    /// <summary>Les mains de Jarvitel et la page. Rejouable : chaque chose ne se libere qu'une fois.</summary>
    private async Task LibererAsync()
    {
        // Les mains d'abord : le serveur apprend la fermeture (les appels en cours echouent aussitot), puis plus aucun outil
        // ne joue sur une fenetre qui se ferme.
        if (Abonnement is { } abonnement)
        {
            Abonnement = null;
            await abonnement.DisposeAsync();
        }
        if (Porte is { } porte)
        {
            Porte = null;
            porte.Changement -= SignalerDemandesJarvitel;
            Pont.OutilsJarvitelBase.Fenetre = null;
            await porte.DisposeAsync();
        }
        await Racine.DisposeAsync();
        if (Ouverture is not null) await Ouverture.DisposeAsync();
    }

    /// <summary>Une saisie commencee a change dans une page, ou au serveur : les autres pages l'apprennent (web/src/saisies.ts). Une page seule
    /// n'a rien a apprendre d'elle-meme.</summary>
    private void SignalerSaisie(Pont.ChangementSaisie changement)
        => Dispatcher.BeginInvoke(() =>
        {
            var sorties = Application.Current.Windows.OfType<FenetreVue>().ToList();
            if (changement.Page.Length > 0 && sorties.Count == 0) return;
            var message = System.Text.Json.JsonSerializer.Serialize(new { evenement = "saisies", valeur = changement }, Pont.Repartiteur.Json);
            foreach (var vue in sorties.Select(s => s.Vue).Append(Vue)) vue.CoreWebView2?.PostWebMessageAsJson(message);
        });

    /// <summary>Le pont de la page (Pont/Repartiteur.cs) : un outil de Jarvitel qui change l'ecran la fait redessiner.</summary>
    private Pont.Repartiteur? Page;

    /// <summary>Le coeur des mains de Jarvitel (Pont/PorteJarvitel.cs) : ouvert avec l'application de l'agent, ferme avec la
    /// fenetre. Ses outils jouent sur le fil de la fenetre, comme les appels de la page.</summary>
    private Pont.PorteJarvitel? Porte;

    /// <summary>L'abonnement SORTANT de l'application aux appels d'outils de ses echanges sur le serveur (Pont/AbonnementJarvitel.cs,
    /// plan-9741df71 lot 4) : il pose ChatJarvitel.AvecSesMains tant qu'il tient.</summary>
    private Pont.AbonnementJarvitel? Abonnement;

    private void OuvrirMainsJarvitel()
    {
        if (Porte is not null) return;
        // Sans serveur (demonstration) ni greffe, aucun echange ne peut viser cette application : pas de mains.
        Pont.ClientServeur? serveur;
        try { serveur = Pont.ClientServeur.Actif; }
        catch (InvalidOperationException) { serveur = null; }   // RIGV3_SERVEUR illisible : SessionAgent l'a deja dit
        if (serveur is null || Pont.SessionAgent.CodeGreffe is not { } greffe) return;
        Pont.OutilsJarvitelBase.Fenetre = new Pont.FenetreJarvitel(Racine, () => Page?.Pousser());
        Porte = Pont.PorteJarvitel.Ouvrir(new Pont.OptionsPorteJarvitel
        {
            SurLeFil = action => Dispatcher.InvokeAsync(action).Task.Unwrap(),
            // Chaque ecriture confirmee se relit dans la conversation de son echange (bouton « Conversations » de la barre).
            Conversations = Pont.HistoriqueJarvitel.NoterEcriture,
        });
        Porte.Changement += SignalerDemandesJarvitel;
        Porte.Ecrit += SignalerEcritureJarvitel;
        Abonnement = Pont.AbonnementJarvitel.Demarrer(Porte, serveur, greffe);
    }

    /// <summary>Une demande d'ecriture de Jarvitel attend l'agent, ou vient d'etre decidee : la page de la fenetre principale
    /// recoit la liste des demandes en attente (evenement « jarvitel-demandes » ; la carte Confirmer / Refuser l'affiche).</summary>
    private void SignalerDemandesJarvitel()
        => Dispatcher.BeginInvoke(() =>
        {
            if (Porte is { } porte) Vue.CoreWebView2?.PostWebMessageAsJson(porte.MessagePage());
        });

    /// <summary>Une ecriture de Jarvitel vient d'etre faite (lot 8) : la page de cette fenetre ET celle de chaque onglet sorti (FenetreVue)
    /// recoivent « jarvitel-ecriture » -- l'ecran Commandes web ouvert, ici ou arrache, se relit sans clic. Les sessions d'ecran vivent en
    /// C#, mais leur vue n'arrive a la page qu'en reponse a un de ses appels : c'est la page qui doit demander la relecture.</summary>
    private void SignalerEcritureJarvitel(string outil)
        => Dispatcher.BeginInvoke(() =>
        {
            var message = Pont.PorteJarvitel.MessageEcriture(outil);
            Vue.CoreWebView2?.PostWebMessageAsJson(message);
            foreach (var sortie in Application.Current.Windows.OfType<FenetreVue>()) sortie.Vue.CoreWebView2?.PostWebMessageAsJson(message);
        });

    /// <summary>La releve des documents que la partie serveur prepare pour l'agent (SOC-013 CA03).</summary>
    private static readonly TimeSpan ReleveDocuments = TimeSpan.FromSeconds(30);

    /// <summary>Ce que la fenetre montre avant l'application : l'ecran de choix du greffe (lot 10), ou
    /// l'ecran de refus quand le serveur n'admet pas l'agent (SOC-001) ; null quand l'application s'ouvre d'emblee.</summary>
    private Pont.RacineWeb? Ouverture;

#if DEBUG
    /// <summary>
    /// En developpement, on repart d'un cache VIDE : sinon une feuille de style
    /// modifiee reste invisible apres un redemarrage complet (index.html
    /// reference les CSS sans numero de version). Fait AVANT le premier
    /// chargement, pour qu'aucune feuille perimee ne soit servie.
    /// </summary>
    private async Task ViderCacheAuDemarrage()
    {
        await Vue.EnsureCoreWebView2Async(await Pont.PageWeb.EnvironnementPartage());
        await ViderCacheAsync();
    }
#endif

    /// <summary>La place de la fenetre et la borne de son agrandissement (PlacementFenetre).</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

#if DEBUG
        SurveillerWwwroot();
#endif

        PlacementFenetre.Poser(this);
    }

#if DEBUG
    // ---------------------------------------------------------------
    // Reprise a chaud des fichiers statiques (CSS, images, JS construit).
    //
    // La page est servie depuis le wwwroot COPIE dans le dossier de sortie
    // (hote virtuel, Pont/PageWeb.cs), pas depuis les sources. On surveille
    // donc les sources : au moindre changement, le fichier est recopie dans
    // la sortie et la page est rechargee. Aucun redemarrage de l'application.
    // Le code C# est repris par « dotnet watch run », les .tsx par le serveur
    // Vite (dev.ps1) : sous Vite, wwwroot/app (le JS construit) n'est pas lu
    // et ses changements ne rechargent rien.
    // ---------------------------------------------------------------
    private FileSystemWatcher? Guetteur;
    private System.Windows.Threading.DispatcherTimer? Attente;

    private void SurveillerWwwroot()
    {
        var sortie = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        var source = TrouverWwwrootSource();
        if (source is null) return;

        // Un changement en rafale (enregistrement d'un editeur = plusieurs
        // evenements) ne doit declencher qu'un seul rechargement.
        Attente = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        Attente.Tick += async (_, _) =>
        {
            Attente!.Stop();
            RecopierWwwroot(source, sortie);
            await ViderCacheAsync();
            Vue.CoreWebView2?.Reload();
        };
        var sousVite = Pont.PageWeb.AdresseVite() is not null;
        var dossierApp = Path.Combine(source, "app") + Path.DirectorySeparatorChar;

        Guetteur = new FileSystemWatcher(source)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true
        };
        void Change(object _, FileSystemEventArgs e)
        {
            // Sous Vite, le JS construit (wwwroot/app) n'est pas celui que la
            // page charge : une construction (dotnet build, npm run build) ne
            // doit pas recharger la page et lui faire perdre son etat.
            if (sousVite && e.FullPath.StartsWith(dossierApp, StringComparison.OrdinalIgnoreCase)) return;
            Dispatcher.Invoke(() => { Attente!.Stop(); Attente.Start(); });
        }
        Guetteur.Changed += Change;
        Guetteur.Created += Change;
        Guetteur.Renamed += (o, e) => Change(o, e);
    }

    /// <summary>
    /// Vide le cache disque du WebView2 AVANT de recharger.
    ///
    /// Cause racine mesuree le 2026-09-17 : « Reload() » recharge le HTML mais
    /// ressert les sous-ressources (rig-charte.css, rig-accueil.css, le JS)
    /// depuis le cache, car index.html les reference sans numero de version.
    /// Une couleur modifiee dans la charte restait donc invisible, meme apres
    /// avoir ferme et rouvert l'application -- le cache vit dans le profil.
    /// </summary>
    private async Task ViderCacheAsync()
    {
        var coeur = Vue.CoreWebView2;
        if (coeur is null) return;
        try
        {
            await coeur.Profile.ClearBrowsingDataAsync(
                Microsoft.Web.WebView2.Core.CoreWebView2BrowsingDataKinds.DiskCache);
        }
        catch (Exception)
        {
            // Profil indisponible : le rechargement simple reste tente.
        }
    }

    /// <summary>
    /// Retrouve le wwwroot des SOURCES en remontant depuis le dossier
    /// d'execution (bin/Debug/net10.0-windows). Rend null hors developpement.
    /// </summary>
    private static string? TrouverWwwrootSource()
    {
        var dossier = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 5 && dossier is not null; i++, dossier = dossier.Parent)
        {
            var candidat = Path.Combine(dossier.FullName, "RigV3Desktop.csproj");
            if (File.Exists(candidat))
            {
                var w = Path.Combine(dossier.FullName, "wwwroot");
                return Directory.Exists(w) ? w : null;
            }
        }
        return null;
    }

    private static void RecopierWwwroot(string source, string sortie)
    {
        try
        {
            foreach (var fichier in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var cible = Path.Combine(sortie, Path.GetRelativePath(source, fichier));
                var dossierCible = Path.GetDirectoryName(cible);
                if (dossierCible is not null) Directory.CreateDirectory(dossierCible);
                if (File.Exists(cible) &&
                    File.GetLastWriteTimeUtc(cible) >= File.GetLastWriteTimeUtc(fichier)) continue;
                File.Copy(fichier, cible, overwrite: true);
            }
        }
        catch (IOException)
        {
            // Fichier encore tenu par l'editeur : le prochain evenement repassera.
        }
    }
#endif
}
