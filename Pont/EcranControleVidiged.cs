using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3Desktop.Pont;

/// <summary>
/// Ce que l'écran « Contrôle des scans » affiche, et d'où (Pont/LectureEcranMain.cs) : « serveur » = les contrôles lus dans les tables
/// communes de la base du greffe ; « demo » = sans serveur, l'écran garde ses archives d'exemple, marquées ; autre mode : le motif, aucune
/// ligne.
/// </summary>
public sealed record VueControleVidiged(string Mode, string? Message, ControlesVidigedLus? Controles);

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
