using RigV3.Contrats.Socle;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

// L'exploitation est une racine hors du menu des greffes. JarvitelDecisionsCheck joue cette
// sonde avec le compte commun sur son pilote isolé. Ne jamais trancher le premier dossier venu.
public sealed class Jarvitel : ISondeEcran
{
    public string Code => "JARVITEL";
    public const string Cas = "Sonde Jarvitel · choix du séparateur sur la copie jetable.";
    public Task<PreuveSonde> GesteAsync(ContexteSonde c) => JouerAsync(c.Client);

    public static async Task<PreuveSonde> JouerAsync(ClientServeur client)
    {
        var vue = await EcranJarvitel.LireAsync(client);
        var cible = vue.Interventions.SingleOrDefault(d => d.Etat == EtatJarvitel.ADecider &&
            d.Origine == OrigineJarvitel.Detection && d.Carnet[0].Motif == Cas);
        if (vue.Mode != "serveur" || cible is null) return new(false, false, vue.Message ?? "Cas de sonde absent.");
        const string texte = "Conserver le point-virgule.";
        var geste = await EcranJarvitel.DeciderAsync(client,
            new(cible.Suivi, cible.Revision, DecisionJarvitel.Trancher, texte));
        if (geste.Mode != "serveur") return new(false, false, geste.Message ?? "Décision refusée.");
        var relue = await EcranJarvitel.LireAsync(client);
        var relu = relue.Mode == "serveur" && relue.Interventions.Any(d => d.Suivi == cible.Suivi &&
            d.Revision == cible.Revision + 1 && d.Etat == EtatJarvitel.Attente &&
            d.Carnet[^1] is { Action: DecisionJarvitel.Trancher, Motif: texte });
        return new(true, relu, relu ? $"Décision relue au même suivi {cible.Suivi}." : "Reprise non relue.");
    }
}
