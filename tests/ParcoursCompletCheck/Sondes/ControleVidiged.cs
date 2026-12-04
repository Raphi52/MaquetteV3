using RigV3.Contrats.EcransMain;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Contrôle des scans » (PROC_CONTROLE_VIDIGED, Pont/EcranControleVidiged.cs) : les contrôles VidiGED de RIG v2 (commun.CONTROLE_VIDIGED et
/// _EN_COURS, jeu tests/EcransGeneresBaseCheck/Jeux/Communs/PROC_CONTROLE_VIDIGED.sql, greffe 9201).
///
/// LES DONNÉES : « Actualiser » à l'ouverture (le greffe de la base, les quatre bases de RIG v2, non obsolètes) lu par le pont : 300004 et
/// 300001 (DEPOT, info renseignée), par clé décroissante ; le traitement en cours 300001.
/// LE GESTE, joué par le pont puis relu par le pont : « Traiter » → « Reprendre de zéro » sur 9201 / DEPOT (OPE_RESULTATS.Relancer,
/// CleanControleVidiged : DeleteBaseData des contrôles et des traitements en cours) -- les deux contrôles et le traitement en cours
/// disparaissent ; ce qui n'est pas coché reste (300002 base JUDICIAIRE, 300003 greffe 7501 obsolète). Jumeaux refusés : sans greffe coché
/// (RIG v2 ne traite rien, CriteresData.IsValide), et une base que RIG v2 ne contrôle pas (JUDICIAIRE). « Poursuivre » (le contrôle dans les
/// bases VidiGED, externes) n'est pas repris : le compte rendu du geste le dit. Écriture : Serveur/Socle/EcransMain/EcritureControleVidiged.cs.
/// Lot 5 du plan « Copie de dev de RIG v3 enrichie » (29/11/2026).
/// </summary>
public sealed class SondeControleVidiged : ISondeEcran
{
    public string Code => "PROC_CONTROLE_VIDIGED";

    public Task<PreuveSonde>? DonneesAsync(ContexteSonde c) => DonneesBaseAsync(c);

    private static async Task<PreuveSonde> DonneesBaseAsync(ContexteSonde c)
    {
        var vue = await EcranControleVidiged.ControlesAsync(c.Client, c.Greffe);
        var ids = vue.Controles?.Lignes.Select(l => l.Id).ToArray() ?? [];
        return vue is { Mode: "serveur", Controles: { GreffeV2: "9201", Total: 2, EnCours: [{ Id: 300001 }] } } && ids.SequenceEqual([300004, 300001])
            ? new(true, true, "base (pont EcranControleVidiged.ControlesAsync : contrôles 300004 et 300001 du greffe 9201, traitement en cours 300001)")
            : new(false, false, $"contrôles lus par le pont : {vue.Mode} « {vue.Message} », ids {string.Join(", ", ids)}, " +
                                $"en cours {string.Join(", ", vue.Controles?.EnCours.Select(e => e.Id) ?? [])}");
    }

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var depot = new CriteresControleVidiged([c.Greffe], ["DEPOT"]);
        var avant = await EcranControleVidiged.ControlesAsync(c.Client, c.Greffe, depot);
        if (avant.Controles is not { Total: 2, EnCours.Length: 1 })
            return new(false, false, $"Contrôle des scans lu par le pont : {avant.Mode} « {avant.Message} », {avant.Controles?.Total} contrôle(s)");
        var journalAvant = await c.Journal();

        var sansGreffe = await EcranControleVidiged.RelancerAsync(c.Client, c.Greffe, [], ["DEPOT"], false);
        var baseInconnue = await EcranControleVidiged.RelancerAsync(c.Client, c.Greffe, [c.Greffe], ["JUDICIAIRE"], false);
        if (sansGreffe.Fait || baseInconnue.Fait)
            return new(false, false, $"Reprendre de zéro ACCEPTÉ sans greffe (« {sansGreffe.Message} ») ou sur JUDICIAIRE (« {baseInconnue.Message} »)");

        var r = await EcranControleVidiged.RelancerAsync(c.Client, c.Greffe, [c.Greffe], ["DEPOT"], false);
        if (!r.Fait) return new(false, false, $"Reprendre de zéro : {(r.SansEcrivain ? "démonstration" : "refusé")} « {r.Message} »");

        var apres = await EcranControleVidiged.ControlesAsync(c.Client, c.Greffe, depot);
        var obsoletes7501 = await EcranControleVidiged.ControlesAsync(c.Client, c.Greffe, new CriteresControleVidiged(["7501"], ["DEPOT"], ObsoleteUniquement: true));
        var restants = await c.Valeur("SELECT COUNT(*) FROM commun.CONTROLE_VIDIGED WHERE CTRVD_KEY_CTRVD IN (300002, 300003)");
        var journal = await c.Journal();
        return apres.Controles is { Total: 0, EnCours.Length: 0 } && obsoletes7501.Controles?.Lignes is [{ Id: 300003 }] && restants == "2"
               && journal != journalAvant && r.Message.Contains("Poursuivre", StringComparison.Ordinal)
            ? new(true, true, $"Reprendre de zéro fait (« {r.Message} »), relu par le pont : 9201 / DEPOT passe de {avant.Controles.Total} contrôle(s) et " +
                              $"{avant.Controles.EnCours.Length} traitement en cours à 0 ; 300002 (JUDICIAIRE) et 300003 (7501) restent. " +
                              $"Refusés : sans greffe « {sansGreffe.Message} », JUDICIAIRE « {baseInconnue.Message} »")
            : new(true, false, $"Reprendre de zéro fait, mais relu : {apres.Controles?.Total} contrôle(s), {apres.Controles?.EnCours.Length} en cours, " +
                               $"7501 obsolètes {string.Join(", ", obsoletes7501.Controles?.Lignes.Select(l => l.Id) ?? [])}, restants {restants}, " +
                               $"journal {journalAvant} → {journal}");
    }
}
