using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Contrats.Socle;

namespace RigV3Desktop.Pont;

/// <summary>
/// Ce que l'écran « Contrôle des scans » affiche, et d'où (Pont/LectureEcranMain.cs) : « serveur » = les contrôles lus dans les tables
/// communes de la base du greffe ; « demo » = sans serveur, l'écran garde ses archives d'exemple, marquées ; autre mode : le motif, aucune
/// ligne.
/// </summary>
public sealed record VueControleVidiged(string Mode, string? Message, ControlesVidigedLus? Controles);

/// <summary>Le controle du STOCKAGE de RIG v3 (lot 15, SED-011) : le dernier controle et ses anomalies, d'ou il vient, le motif d'une panne.</summary>
public sealed record VueStockageGed(string Mode, string? Message, ControleGedLu? Controle);

/// <summary>
/// Le pont de l'écran PROC_CONTROLE_VIDIGED (web/src/ecrans/EcranControleVidiged.tsx). Lot 5 du plan « Copie de dev de RIG v3 enrichie »
/// (29/11/2026) : l'écran montrait des archives de démonstration (RIG v2 tient ce contrôle dans COMMUN_RIG, que la V3 n'avait pas) ; le
/// lot 3 a repris CONTROLE_VIDIGED et CONTROLE_VIDIGED_EN_COURS dans le schéma commun de la base du greffe.
///
/// « Actualiser » de RIG v2 (OPE_RESULTATS.cs:58-112) : <see cref="ControlesAsync"/>, servi par Serveur/Socle/EcransMain/LectureControleVidiged.cs.
/// « Traiter » → « Reprendre de zéro » (OPE_CRITERES.cs:194-203, OPE_RESULTATS.Relancer :361-388) : <see cref="RelancerAsync"/>, la part qui
/// écrit dans les tables reprises (Serveur/Socle/EcransMain/EcritureControleVidiged.cs) -- les contrôles et traitements en cours des
/// greffes et bases cochés sont effacés. NON REPRIS, nommé à l'écran : « Poursuivre », le contrôle lui-même, qui lit les bases VidiGED du
/// greffe (absentes de la V3), et « Interrompre », qui n'arrête que lui.
/// </summary>
public static class EcranControleVidiged
{
    [JSInvokable("EcranControleVidiged.Controles")]
    public static Task<VueControleVidiged> Controles(CriteresControleVidiged? criteres)
        => ControlesAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, criteres);

    /// <summary>« Actualiser » sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/> (null serveur : « demo »). Sans
    /// critères : le greffe de la base et les quatre bases de RIG v2, comme l'écran s'ouvre.</summary>
    public static async Task<VueControleVidiged> ControlesAsync(ClientServeur? serveur, string? greffe, CriteresControleVidiged? criteres = null)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "les contrôles des scans", (s, g) =>
            s.EnvoyerAsync<CriteresControleVidiged, ControlesVidigedLus>(RoutesEcransMain.Pour(RoutesControleVidiged.Controles, g),
                                                                         criteres ?? new CriteresControleVidiged([], [])));
        return new VueControleVidiged(lu.Mode, lu.Message, lu.Valeur);
    }

    /// <summary>« Reprendre de zéro » sur les greffes et les bases cochés.</summary>
    [JSInvokable("EcranControleVidiged.ReprendreDeZero")]
    public static Task<ResultatGeste> ReprendreDeZero(string[] greffes, string[] bases, bool obsoleteUniquement)
        => RelancerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, greffes, bases, obsoleteUniquement);

    // ===================================================================== LE STOCKAGE DES DOCUMENTS DE RIG v3 (lot 15 du plan-78e3a1ea, SED-011)
    // La V3 n'a pas VidiGED : sa GED est dans la base du greffe (Serveur/Socle/Ged). Le controle de l'ecran porte sur elle : chaque document
    // range est-il present, intact et lisible (ControleStockage.cs) ? « Poursuivre » reprend apres le dernier document controle, « Reprendre de
    // zéro » repart du premier, comme le traitement de RIG v2 ; « Reprendre la GED de RIG v2 » range ce que RIG v2 a laisse dans la base.

    /// <summary>Le dernier controle du stockage et ses anomalies (RoutesGed.Controle, fonction PROC_CONTROLE_VIDIGED).</summary>
    [JSInvokable("EcranControleVidiged.Stockage")]
    public static Task<VueStockageGed> Stockage() => StockageAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    public static async Task<VueStockageGed> StockageAsync(ClientServeur? serveur, string? greffe)
    {
        var lu = await LectureEcransMain.LireAsync(serveur, greffe, "le contrôle du stockage", (s, g) => s.LireAsync<ControleGedLu>(RoutesGed.Pour(RoutesGed.Controle, g)));
        return new VueStockageGed(lu.Mode, lu.Message, lu.Valeur);
    }

    /// <summary>« Poursuivre » (<paramref name="reprendre"/> faux) ou « Reprendre de zéro » le controle du stockage.</summary>
    [JSInvokable("EcranControleVidiged.Controler")]
    public static Task<ResultatGeste> Controler(bool reprendre) => ControlerAsync(ClientServeur.Actif, SessionAgent.CodeGreffe, reprendre);

    public static Task<ResultatGeste> ControlerAsync(ClientServeur? serveur, string? greffe, bool reprendre, int plafond = 2000)
        => EcranGedJud.GesteGedAsync(serveur, greffe, RoutesGed.Controle, new DemandeControleGed(reprendre, plafond));

    /// <summary>« Reprendre la GED de RIG v2 » : ranger dans la GED de RIG v3 les documents que RIG v2 a laisses dans la base.</summary>
    [JSInvokable("EcranControleVidiged.ReprendreGed")]
    public static Task<ResultatGeste> ReprendreGed() => ReprendreGedAsync(ClientServeur.Actif, SessionAgent.CodeGreffe);

    public static Task<ResultatGeste> ReprendreGedAsync(ClientServeur? serveur, string? greffe, int plafond = 10000)
        => EcranGedJud.GesteGedAsync(serveur, greffe, RoutesGed.Reprise, new DemandeRepriseGed(plafond));

    /// <summary>Le geste sur <paramref name="serveur"/> et le greffe <paramref name="greffe"/> : sans eux, « Démonstration », rien d'écrit.</summary>
    public static async Task<ResultatGeste> RelancerAsync(ClientServeur? serveur, string? greffe, string[] greffes, string[] bases, bool obsoleteUniquement)
    {
        if (serveur is null || string.IsNullOrWhiteSpace(greffe))
            return new ResultatGeste(false, $"{EcranGenere.Demonstration} : RIG n'est pas branché sur la base d'un greffe.") { SansEcrivain = true };
        return await EcranGenere.EnvoyerGesteAsync(serveur, greffe, RoutesEcransMain.Pour(RoutesControleVidiged.Gestes, greffe),
            new GesteEcran(TypeGeste.Agir, [], new Dictionary<string, string>
            {
                [ChampsControleVidiged.Greffes] = string.Join(",", greffes),
                [ChampsControleVidiged.Bases] = string.Join(",", bases),
                [ChampsControleVidiged.ObsoleteUniquement] = obsoleteUniquement.ToString(),
            }) { Nom = RoutesControleVidiged.ReprendreDeZero });
    }
}
