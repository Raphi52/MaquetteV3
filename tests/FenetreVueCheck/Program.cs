using System.IO;
using System.Reflection;
using System.Windows;
using RigV3Desktop;
using RigV3Desktop.Pont;

// Garde-fou du PASSAGE DU RANG a la vue du document (demande du 14/09/2026).
//
// Le juge a note que le passage du rang a la vue n'etait prouve que par la
// compilation : s'il se perdait, TOUTES les fenetres detachees afficheraient le
// meme document -- le defaut meme qu'on corrige. Ici on CONSTRUIT vraiment les
// fenetres et on relit ce qui a ete pose. Depuis le retrait de Blazor
// (19/11/2026), le rang va a la RACINE de la fenetre (Pont/Racines.cs,
// RacineDocumentDetache), qui fait monter web/src/composants/DocumentDetacheVue.tsx.

internal static class Programme
{
    /// <summary>Declenche la fermeture reelle (OnClosing est protege).</summary>
    private static void Fermer(FenetreDocument f)
    {
        typeof(FenetreDocument)
            .GetMethod("OnClosing", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(f, new object[] { new System.ComponentModel.CancelEventArgs() });
        f.Close();
    }

    /// <summary>La zone de travail de l'ecran principal, en unites WPF.</summary>
    private static Rect ZoneDeTravailPrincipale() => SystemParameters.WorkArea;

    [STAThread]
    private static int Main()
    {
        var echecs = new List<string>();
        void Exiger(bool ok, string quoi)
        {
            Console.WriteLine((ok ? "OK   " : "ECHEC") + " : " + quoi);
            if (!ok) echecs.Add(quoi);
        }

        if (Application.Current is null) new Application();

        var racineDoc = typeof(RacineDocumentDetache);
        Exiger(racineDoc.GetProperty("Rang", BindingFlags.Public | BindingFlags.Instance)?.PropertyType == typeof(int)
               && File.Exists(Path.Combine(AppContext.BaseDirectory, "../../../../../web/src/composants/DocumentDetacheVue.tsx")),
            "la racine du document expose bien un rang (Rang), et sa vue React existe");

        foreach (var rang in new[] { 1, 2, 3 })
        {
            var fenetre = new FenetreDocument(rang);
            var champ = typeof(FenetreDocument)
                .GetField("Vue", BindingFlags.NonPublic | BindingFlags.Instance)
                ?.GetValue(fenetre);
            Exiger(champ is Microsoft.Web.WebView2.Wpf.WebView2,
                $"fenetre {rang} : la vue WebView2 declaree en XAML est presente");
            var racine = fenetre.Racine;
            // Un seul geste remonte : « choisir », le clic dans la liste des pieces (03/12/2026).
            Exiger(racine.Composant == "DocumentDetacheVue" && racine.Rappels.SequenceEqual(["choisir"]) && !racine.Bords,
                $"fenetre {rang} : la racine monte bien la vue du document et sa liste des pieces");
            Exiger(racine.Rang == rang,
                $"fenetre {rang} : le rang {rang} est bien transmis a la racine");
            fenetre.Close();
        }

        // --- La POSITION, executee par la fenetre elle-meme.
        // Le juge notait que l'aller-retour n'etait prouve que par la fonction
        // pure : ici c'est OnClosing qui enregistre et RestaurerPose qui relit.
        var temporaire = Path.Combine(Path.GetTempPath(),
            "rigv3-pose-" + Guid.NewGuid().ToString("N") + ".json");
        Environment.SetEnvironmentVariable("RIGV3_ETAT", temporaire);
        try
        {
            var zone = ZoneDeTravailPrincipale();
            var pose = new Rect(zone.X + 60, zone.Y + 40, 820, 640);

            var posee = new FenetreDocument(2);
            posee.Left = pose.X; posee.Top = pose.Y;
            posee.Width = pose.Width; posee.Height = pose.Height;
            Fermer(posee);
            var retenue = AccueilEtat.PoseDocument(2);
            Exiger(retenue is not null && retenue.Gauche == pose.X && retenue.Haut == pose.Y
                   && retenue.Largeur == pose.Width && retenue.Hauteur == pose.Height,
                "fermer la fenetre 2 retient EXACTEMENT ou l'utilisateur l'a laissee");

            var rouverte = new FenetreDocument(2);
            var restauree = (bool)typeof(FenetreDocument)
                .GetMethod("RestaurerPose", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(rouverte, null)!;
            Exiger(restauree, "a la reouverture, la fenetre 2 reprend la position memorisee");
            Exiger(rouverte.Left == pose.X && rouverte.Top == pose.Y
                   && rouverte.Width == pose.Width && rouverte.Height == pose.Height,
                "elle se rouvre au MEME endroit et a la MEME taille (position stable)");
            rouverte.Close();

            // La fenetre 1, jamais posee, ne vole pas la position de la 2.
            var autre = new FenetreDocument(1);
            var restauree1 = (bool)typeof(FenetreDocument)
                .GetMethod("RestaurerPose", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(autre, null)!;
            Exiger(!restauree1, "la fenetre 1 garde SA place : rien de memorise, placement par defaut");
            Exiger(autre.Title == "Seal - Document", $"fenetre document 1 : titre taskbar « {autre.Title} »");
            autre.Close();

            Exiger(retenue is { Agrandie: false }, "fermee a sa taille normale, la fenetre 2 n'est pas retenue agrandie");

            // --- AGRANDIE (demande du 08/12/2026) : fermee agrandie, elle se rouvre agrandie, et sa
            // taille normale reste celle d'avant l'agrandissement. La fenetre a un vrai handle Windows
            // (EnsureHandle) sans etre montree : c'est Windows qui rend sa place normale.
            var grande = new FenetreDocument(3);
            new System.Windows.Interop.WindowInteropHelper(grande).EnsureHandle();
            grande.Left = pose.X; grande.Top = pose.Y;
            grande.Width = pose.Width; grande.Height = pose.Height;
            grande.WindowState = WindowState.Maximized;
            Fermer(grande);
            var retenueGrande = AccueilEtat.PoseDocument(3);
            Exiger(retenueGrande is { Agrandie: true }, "fermee AGRANDIE, la fenetre 3 retient qu'elle l'etait");
            Exiger(retenueGrande is not null && retenueGrande.Largeur == pose.Width && retenueGrande.Hauteur == pose.Height,
                "et garde sa taille normale, pour quand on la restaure");

            var rouverteGrande = new FenetreDocument(3);
            var restaureeGrande = (bool)typeof(FenetreDocument)
                .GetMethod("RestaurerPose", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(rouverteGrande, null)!;
            Exiger(restaureeGrande && rouverteGrande.WindowState == WindowState.Maximized,
                "a la reouverture, la fenetre 3 revient AGRANDIE");
            Exiger(rouverteGrande.Left == pose.X && rouverteGrande.Width == pose.Width,
                "sa place normale est reposee avant l'agrandissement (l'ecran ou elle s'agrandit)");
            rouverteGrande.Close();

            // --- Titres de fenetre dans la barre des taches Windows : « Seal » (conv-2394, 06/12/2026).
            var principale = new MainWindow();
            Exiger(principale.Title == "Seal", $"fenetre principale : titre taskbar « {principale.Title} »");
            principale.Close();

            var doc2 = new FenetreDocument(2);
            Exiger(doc2.Title == "Seal - Document 2", $"fenetre document 2 : titre taskbar « {doc2.Title} »");
            doc2.Close();

            var vueNommee = new FenetreVue("PROC_XAFF", "Correction d'instance");
            Exiger(vueNommee.Title == "Seal - Correction d'instance", $"fenetre vue nommee : titre « {vueNommee.Title} »");
            vueNommee.Close();

            var vueVide = new FenetreVue("PROC_XAFF", "");
            Exiger(vueVide.Title == "Seal", $"fenetre vue sans libelle : titre « {vueVide.Title} »");
            vueVide.Close();

            var indexHtml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "../../../../../wwwroot/index.html"));
            Exiger(indexHtml.Contains("<title>Seal</title>"), "wwwroot/index.html porte le titre « Seal »");
        }
        finally
        {
            Environment.SetEnvironmentVariable("RIGV3_ETAT", null);
            try { if (File.Exists(temporaire)) File.Delete(temporaire); } catch { }
        }

        // === ONGLET ARRACHE : deux ecrans simules (gauche 0..1920, droite 1920..3840) ===
        {
            var zones = new List<PlacementDocument.Zone>
            {
                new(0, 0, 1920, 1040), new(1920, 0, 1920, 1040)
            };
            bool Dans(PlacementDocument.Zone z, double x, double y) =>
                x >= z.X && x < z.X + z.Largeur && y >= z.Y && y < z.Y + z.Hauteur;

            var (xd, yd) = FenetreVue.PoseSousCurseur(2600, 400);
            Exiger(Dans(zones[1], xd, yd) && !Dans(zones[0], xd, yd),
                $"onglet lache sur l'ecran de droite (curseur 2600,400) : la fenetre y nait ({xd},{yd})");
            var (xg, yg) = FenetreVue.PoseSousCurseur(700, 400);
            Exiger(Dans(zones[0], xg, yg),
                $"onglet lache sur l'ecran de gauche : la fenetre y reste ({xg},{yg})");

            var pose = PlacementDocument.Calculer(zones, 0, 0, 900, 700);
            Exiger(pose is not null && Dans(zones[1], pose.Gauche, pose.Haut),
                "premiere sortie sans curseur : la vue va sur l'ecran qui NE porte PAS la fenetre principale");
            var pose2 = PlacementDocument.Calculer(zones, 1, 0, 900, 700);
            Exiger(pose2 is not null && Dans(zones[0], pose2.Gauche, pose2.Haut),
                "fenetre principale a droite : la vue va a gauche");
        }

        Console.WriteLine();
        Console.WriteLine(echecs.Count == 0
            ? "FenetreVueCheck : tout est vert."
            : $"FenetreVueCheck : {echecs.Count} echec(s).");
        return echecs.Count == 0 ? 0 : 1;
    }
}
