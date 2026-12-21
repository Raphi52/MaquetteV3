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
/// LE GESTE RESTE ROUGE, sans faux vert : « Ouvrir » n'a pas d'origine RIG v2 -- aucun écran de l'ancienne application ne crée un
/// dossier RCS hors d'une formalité d'immatriculation (EcranOuvertureDossierBase.SansEcritureV2 ; aucune procédure OUVERTURE_DOSSIER
/// dans D:\RigApplication\Source\RIG\DLL\Processus). La sonde joue le geste par le pont et rend son refus.
/// </summary>
public sealed class SondeOuvertureDossier : ISondeEcran
{
    public string Code => "OUVERTURE_DOSSIER";

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var r = await EcranOuvertureDossier.OuvrirAsync(c.Client, c.Greffe,
            new FicheOuverture("Guichet", "437000001", DateOnly.FromDateTime(c.Jour),
                               "SONDE OUVERTURE", "SARL", 1000m, "EUR"));
        return new(false, false, $"aucun geste RIG v2 à reproduire : « Ouvrir » répond « {r.Message} » (un dossier RCS naît d'une formalité " +
                                 "d'immatriculation dans RIG v2) ; la ligne reste rouge sur son geste, sans faux vert");
    }
}
