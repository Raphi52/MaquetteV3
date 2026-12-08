using RigV3.Contrats.EcransGeneres;

namespace RigV3Desktop.Pont;

/// <summary>
/// Le COMPTE RÉEL de l'alerte 223 de RIG v2, « RBE reprise d'historique - REPRIPM à valider » : les reprises de personne morale à valider
/// du greffe de la session, lues au serveur (RoutesEcransGeneres.ReprisesAValider, AlerteReprisePm.NombreAValiderAsync). L'accueil le lit
/// à chaque minute (Accueil.ReleveReprises). Sans serveur ni greffe : null, et l'alerte ne s'affiche pas (jamais un compte fictif).
/// Plan-0b5d53ce, lot 35 (08/12/2026).
/// </summary>
public static class CompteReprisesPm
{
    /// <summary>Le compte lu au serveur du greffe de la session ; null sans serveur ni greffe.</summary>
    public static async Task<int?> Lire()
    {
        var serveur = ClientServeur.Actif;
        var greffe = SessionAgent.CodeGreffe;
        if (serveur is null || string.IsNullOrEmpty(greffe)) return null;
        var reponse = await serveur.LireAsync<AlerteReprisesAValider>(RoutesEcransGeneres.ReprisesAValiderPour(greffe));
        return reponse.Nombre;
    }
}
