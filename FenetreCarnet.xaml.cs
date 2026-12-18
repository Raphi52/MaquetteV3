using System.Windows;

namespace RigV3Desktop;

/// <summary>
/// LE CARNET JARVITEL DANS SA FENETRE, DANS L'APPLICATION OUVERTE (18/12/2026, conv-2734 : « la view Carnet met
/// 1000 ans a s'ouvrir »). Le bouton « Carnet » de la barre relancait l'application entiere en mode --jarvitel.
/// Mesure le 18/12/2026, l'application de l'utilisateur ouverte, carnet a cote : 7 s avant un carnet complet, dont
/// 1,9 s de demarrage d'une seconde application, 1,2 s a vider le cache du navigateur (mode developpement, celui de
/// la fenetre principale avec) et 1,1 s a recharger toute la page sans cache. Ici, la fenetre s'ouvre dans le
/// processus deja lance, sur son navigateur deja demarre ; un second clic la ramene au lieu d'en ouvrir une autre.
/// Le mode --jarvitel reste celui du pilote d'exploitation (Outils/Jarvitel/pilote.ps1, MainWindow).
/// </summary>
public partial class FenetreCarnet : Window
{
    private static FenetreCarnet? ouverte;

    /// <summary>Ouvre le carnet, ou ramene au premier plan celui qui est deja ouvert.</summary>
    public static void Ouvrir()
    {
        if (ouverte is { } deja)
        {
            if (deja.WindowState == WindowState.Minimized) deja.WindowState = WindowState.Normal;
            deja.Activate();
            return;
        }
        ouverte = new FenetreCarnet();
        ouverte.Show();
    }

    /// <summary>Ce que la page de cette fenetre monte : l'ecran du carnet, commande sur cette fenetre.</summary>
    public Pont.EcranJarvitel Racine { get; }

    private FenetreCarnet()
    {
        InitializeComponent();
        Racine = new Pont.EcranJarvitel(new FenetreInterop(() => this));
        Loaded += async (_, _) => await Pont.PageWeb.Brancher(Vue, Racine);
        Closed += async (_, _) =>
        {
            ouverte = null;
            await Racine.DisposeAsync();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        PlacementFenetre.Poser(this);
    }
}
