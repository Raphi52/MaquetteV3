using System.IO;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

// LES DEUX ECRANS D'AIDE, neufs dans la V3 (lot 18 du plan-9ec7f16d, 26/12/2026). Aucun ne lit la base du greffe, et c'est voulu : leur contenu
// est celui de l'application (menu, clavier, inventaire des touches de RIG v2). « Données » se mesure donc sur ce contenu, entier et sans renvoi
// mort, et non sur une lecture du serveur qui n'existe pas. Sans sonde, le parcours les laissait rouges faute de lecture au serveur.

/// <summary>« Premiers pas » (Pont/EcranAide.cs, SOC-026 CA06) : s'ouvre d'elle-même une seule fois par agent, sur des réglages neufs.</summary>
public sealed class SondePremiersPas : ISondeEcran
{
    public string Code => EcranAide.Code;

    public Task<PreuveSonde> DonneesAsync(ContexteSonde c)
    {
        var vue = EcranAide.Vue(premiereFois: false);
        var moments = MenuAccueil.Moments.Where(m => !vue.Gestes[0].Comment.Contains(m.Titre, StringComparison.Ordinal)).Select(m => m.Titre).ToArray();
        var tient = moments.Length == 0 && MenuAccueil.Toutes.Any(e => e.Code == vue.EcranTouches);
        return Task.FromResult(new PreuveSonde(tient, tient, tient
            ? $"contenu de l'application, sans base ({vue.Gestes.Length} gestes, toutes les opérations du menu nommées)"
            : $"opérations du menu absentes de l'aide : {string.Join(", ", moments)} ; fiche des touches « {vue.EcranTouches} »"));
    }

    public Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        // Des réglages à soi : l'aide « vue » s'écrit dans le fichier de l'agent.
        var avant = Environment.GetEnvironmentVariable("RIGV3_ETAT");
        var dossier = Directory.CreateTempSubdirectory("rigv3-parcours-aide-");
        try
        {
            Environment.SetEnvironmentVariable("RIGV3_ETAT", Path.Combine(dossier.FullName, "accueil.json"));
            var ouvre = EcranAide.AOuvrirAuDemarrage();
            var premiere = EcranAide.Ouvrir().PremiereFois;
            var ensuite = EcranAide.AOuvrirAuDemarrage();
            var seconde = EcranAide.Ouvrir().PremiereFois;
            return Task.FromResult(new PreuveSonde(ouvre == Code && premiere, ensuite is null && !seconde,
                $"ouverte d'elle-même la première fois ({ouvre ?? "non"}), puis « vue » relue : {ensuite ?? "ne se rouvre pas seule"}"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("RIGV3_ETAT", avant);
            dossier.Delete(recursive: true);
        }
    }
}

/// <summary>« Ancienne touche, nouvelle touche » (Pont/EcranCorrespondances.cs, SOC-027) : toute touche de RIG v2 a sa ligne, et l'aide « ? » d'un écran les rend.</summary>
public sealed class SondeTouches : ISondeEcran
{
    public string Code => EcranCorrespondances.Code;

    public Task<PreuveSonde> DonneesAsync(ContexteSonde c)
    {
        var fiche = EcranCorrespondances.Ouvrir().Lignes;
        var sansLigne = InventaireTouchesV2.Lignes.Where(t => fiche.All(l => l.Source != t.Source || l.EcranV2 != t.EcranV2)).Select(t => $"{t.EcranV2} {t.Touche}").ToArray();
        var sansStatut = fiche.Where(l => !StatutsCorrespondance.Tous.Contains(l.Statut) || l.Explication.Length == 0).Select(l => l.Numero).ToArray();
        var tient = InventaireTouchesV2.Lignes.Length > 0 && sansLigne.Length == 0 && sansStatut.Length == 0;
        return Task.FromResult(new PreuveSonde(tient, tient, tient
            ? $"contenu de l'application, sans base ({fiche.Length} lignes, les {InventaireTouchesV2.Lignes.Length} touches de RIG v2 y sont)"
            : $"touches de RIG v2 sans ligne : {string.Join(", ", sansLigne)} ; lignes sans statut ou sans explication : {string.Join(", ", sansStatut)}"));
    }

    public Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        // Son geste : ouvrir l'écran de la V3 d'une ligne. Chaque ligne « ouvrable » doit mener à un écran que l'application sait nommer, et
        // l'aide « ? » de cet écran doit rendre cette même ligne.
        var ouvrables = EcranCorrespondances.Ouvrir().Lignes.Where(l => l.Ouvrable).ToArray();
        // « Recherche partout » est une page de la fenêtre (web/src/plan/Aiguillage.tsx, cas RECHERCHE), pas une procédure du catalogue.
        var morts = ouvrables.Where(l => l.EcranV3 is null || (l.EcranV3 != EcranCorrespondances.PageRecherche && CatalogueEcrans.Nom(l.EcranV3).Length == 0)).Select(l => $"{l.Numero} ({l.EcranV3})").ToArray();
        var perdues = ouvrables.Where(l => l.EcranV3 is not null && !EcranCorrespondances.DeLEcran(l.EcranV3).Contains(l)).Select(l => l.Numero).ToArray();
        return Task.FromResult(new PreuveSonde(ouvrables.Length > 0 && morts.Length == 0, perdues.Length == 0,
            morts.Length + perdues.Length == 0
                ? $"les {ouvrables.Length} lignes ouvrables mènent à un écran de l'application, dont l'aide « ? » les rend"
                : $"renvois morts : {string.Join(", ", morts)} ; lignes absentes de l'aide de leur écran : {string.Join(", ", perdues)}"));
    }
}
