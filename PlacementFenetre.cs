using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace RigV3Desktop;

/// <summary>
/// LA PLACE D'UNE FENETRE SANS BARRE NATIVE (WindowStyle=None) : la fenetre
/// principale et celle du carnet Jarvitel (FenetreCarnet). Sorti de MainWindow
/// le 18/12/2026 (conv-2734), quand le carnet est devenu une fenetre de
/// l'application ouverte au lieu d'une seconde application.
/// </summary>
public static class PlacementFenetre
{
    /// <summary>
    /// Place la fenetre a la main, sur le moniteur qui la porte, et borne son
    /// agrandissement a la zone de travail. A appeler depuis OnSourceInitialized.
    ///
    /// Pourquoi pas WindowStartupLocation="CenterScreen" : WPF l'applique a
    /// l'affichage, APRES le constructeur, et il centre la taille demandee
    /// (1500x900) meme quand l'ecran est plus petit. Sur un poste distant dont
    /// la zone de travail ne fait que 540 de large, cela donne une abscisse de
    /// (540-1500)/2 = -480 : la fenetre demarre hors de l'ecran, a gauche.
    ///
    /// On attend donc que le handle existe (le DPI de la fenetre est alors
    /// connu), on lit la zone de travail REELLE du moniteur concerne, et on y
    /// borne la fenetre.
    /// </summary>
    public static void Poser(Window fenetre)
    {
        var source = PresentationSource.FromVisual(fenetre);
        var versUnitesWpf = source?.CompositionTarget?.TransformFromDevice
                            ?? System.Windows.Media.Matrix.Identity;

        var handle = new WindowInteropHelper(fenetre).Handle;

        // Sans barre de titre native (WindowStyle=None), Windows agrandit la
        // fenetre a la taille TOTALE de l'ecran (rcMonitor) et non a sa zone
        // de travail : le bas de l'application passe alors SOUS la barre des
        // taches. On repond donc nous-memes a WM_GETMINMAXINFO en bornant la
        // taille maximale a rcWork du moniteur concerne.
        (source as HwndSource)?.AddHook(BornerAgrandissement);

        var moniteur = MonitorFromWindow(handle, MONITOR_DEFAULTTONEAREST);

        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(moniteur, ref info)) return;

        // rcWork est en pixels physiques : on repasse en unites WPF.
        var coin = versUnitesWpf.Transform(
            new Point(info.rcWork.left, info.rcWork.top));
        var taille = versUnitesWpf.Transform(
            new Point(info.rcWork.right - info.rcWork.left,
                      info.rcWork.bottom - info.rcWork.top));

        var largeur = Math.Min(fenetre.Width, taille.X);
        var hauteur = Math.Min(fenetre.Height, taille.Y);

        // Sous cette taille l'accueil n'a plus de place utile : on prend toute
        // la zone de travail plutot que d'afficher une fenetre amputee.
        if (largeur < 900 || hauteur < 600)
        {
            largeur = taille.X;
            hauteur = taille.Y;
        }

        fenetre.Width = largeur;
        fenetre.Height = hauteur;
        fenetre.Left = coin.X + (taille.X - largeur) / 2;
        fenetre.Top = coin.Y + (taille.Y - hauteur) / 2;
    }

    private const int WM_GETMINMAXINFO = 0x0024;

    /// <summary>
    /// Borne l'agrandissement a la zone de travail (hors barre des taches) du
    /// moniteur qui porte la fenetre. Tout est en pixels physiques ici.
    /// </summary>
    private static IntPtr BornerAgrandissement(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_GETMINMAXINFO) return IntPtr.Zero;

        var moniteur = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (moniteur == IntPtr.Zero) return IntPtr.Zero;

        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(moniteur, ref info)) return IntPtr.Zero;

        var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
        mmi.ptMaxPosition.x = info.rcWork.left - info.rcMonitor.left;
        mmi.ptMaxPosition.y = info.rcWork.top - info.rcMonitor.top;
        mmi.ptMaxSize.x = info.rcWork.right - info.rcWork.left;
        mmi.ptMaxSize.y = info.rcWork.bottom - info.rcWork.top;
        Marshal.StructureToPtr(mmi, lParam, true);

        handled = true;
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int x, y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    private const int MONITOR_DEFAULTTONEAREST = 2;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO info);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int left, top, right, bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public int dwFlags;
    }
}
