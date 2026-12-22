using System.Xml;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES DU PROCESSUS D'EDITION EDIT_INS de RIG v2 (« éditer une convocation dans le cadre d'une instance », MDPRC_ID 1566, sequenceur
/// « T;R;2P;2J;2V; »), extraites de la base V3 (lot 10 du plan-e9308773) : l'instance (2J), ses parties, decisions et appels, la PC (2P) et ses
/// organes, l'evenement (2V) en « Affichage EP », la demande et le greffe (<see cref="ExtractionJudiciaire"/>).
/// </summary>
internal static class FluxIns
{
    public static async Task<XmlDocument?> FluxAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_INS", maintenant, ct);
        await EtapesAsync(x);
        return x.Document;
    }

    /// <summary>Les etapes de l'instance ; un courrier cree dans l'application pour une affaire (<see cref="CourriersNeufs"/>) a les memes.</summary>
    internal static async Task EtapesAsync(ExtractionJudiciaire x)
    {
        var instance = x.Tete("2J");
        await x.InstanceAsync(instance);
        await x.DestinataireAsync();
        await x.PartiesAsync("Partie demandeur", "D", instance);
        await x.PartiesAsync("Partie défendeur", "F", instance);
        await x.PartiesAsync("Partie intervenant", "I", instance);
        await x.PartiesAsync("Partie défendeur 1", "F", instance, 1);
        await x.AppelAffaireFuturAsync(instance);
        await x.AppelsAsync(instance);
        await x.DecisionsAsync(instance);
        await x.ChefsDeDemandeAsync(instance);
        await x.AffichageEpAsync(x.Tete("2V"));
        await x.EvenementsSurvenusAsync(instance);
        await x.AffichagePcAsync(x.Tete("2P"));
        await x.OrganesPcAsync(x.Tete("2P"));
        await x.EtablissementsAsync(x.Tete("2P"));
        await x.EvenementsPcAsync(x.Tete("2P"));
        await x.DirigeantsAsync("Affichage Dirigeant PC", "DRGPC_ID_PRCLL", x.Tete("2P"));
        await x.InfoGeneraleAsync();
    }
}
