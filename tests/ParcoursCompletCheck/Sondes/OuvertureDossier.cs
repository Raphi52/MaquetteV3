using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Ouvrir un dossier » (OUVERTURE_DOSSIER, Pont/EcranOuvertureDossier.cs + EcranOuvertureDossierBase.cs). Lot 7 du plan « RIG v3
/// complet, mesuré par le banc du parcours complet » (28/11/2026).
///
/// PAS DE JEU : la forme juridique que la lecture des dossiers ouverts joint (LectureDossiersOuverts.cs, son abrégé français) est
/// ref.FormeJuridique, que les migrations créent (REF-001, lot 4 du plan-ed72ac5b) ; la colonne manquait à la base du banc (500 au
/// 28/11) quand elle était lue dans v2.FORME_JURIDIQUE_UTI. Les données de l'écran se mesurent seules (EcranOuvertureDossier.VueAsync,
/// « serveur »).
///
/// LE GESTE EST UN REFUS, ET C'EST LE COMPORTEMENT VOULU : aucun écran de RIG v2 ne crée un dossier RCS hors d'une formalité
/// d'immatriculation (EcranOuvertureDossierBase.SansEcritureV2 ; aucune procédure OUVERTURE_DOSSIER dans
/// D:\RigApplication\Source\RIG\DLL\Processus). Jusqu'au lot 18 du plan-9ec7f16d (26/12/2026), la sonde rendait toujours faux : la ligne ne
/// pouvait pas verdir, et un « Ouvrir » qui se serait mis à écrire serait passé inaperçu. Elle prouve maintenant le refus, comme une étape
/// « refuse » d'un parcours : bloquant, son message mène à un écran du menu, et ni dossier, ni demande, ni trace au journal ne sont écrits.
/// </summary>
public sealed class SondeOuvertureDossier : ISondeEcran
{
    public string Code => "OUVERTURE_DOSSIER";

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        // Ce qu'une ouverture laisserait : un dossier, une demande, une trace au journal des gestes.
        async Task<string> Etat() => string.Join(" / ", await c.Valeur("SELECT COUNT(*) FROM rcs.Dossier"), await c.Valeur("SELECT COUNT(*) FROM rcs.Demande"), await c.Journal());
        var avant = await Etat();
        var r = await EcranOuvertureDossier.OuvrirAsync(c.Client, c.Greffe,
            new FicheOuverture("Guichet", "437000001", DateOnly.FromDateTime(c.Jour),
                               "SONDE OUVERTURE", "SARL", 1000m, "EUR"));
        var apres = await Etat();
        // Le renvoi du message : l'écran « Immatriculation d'une société », au menu et avec son écrivain, sinon l'agent est laissé sans suite.
        const string Renvoi = "PROC_IMMAT";
        var nomRenvoi = MenuAccueil.Toutes.FirstOrDefault(e => e.Code == Renvoi)?.Libelle;
        var refuse = r.Bloquant && r.Message == EcranOuvertureDossier.SansEcritureV2;
        var mene = nomRenvoi is not null && r.Message.Contains(nomRenvoi, StringComparison.Ordinal);
        return new(refuse && mene, avant == apres, refuse && mene && avant == apres
            ? $"refus voulu, comme RIG v2 : « Ouvrir » n'écrit rien (dossiers / demandes / journal : {avant}) et renvoie à « {nomRenvoi} »"
            : $"« Ouvrir » répond « {r.Message} » (bloquant : {r.Bloquant} ; renvoi « {nomRenvoi ?? "absent du menu"} » ; avant {avant}, après {apres})");
    }
}
