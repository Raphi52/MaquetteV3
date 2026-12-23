using System.Xml;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES DU PROCESSUS D'EDITION EDIT_EPRI de RIG v2 (« éditer l'EP d'instance source » d'une prevention, MDPRC_ID 1640, sequenceur
/// « R;T;2V;2J;2R; »), extraites de la base V3 (lot 10 du plan-e9308773) : l'evenement (2V), l'instance (2J), ses parties, decisions et appels, la
/// prevention (2R), son entreprise, ses organes et dirigeants, la demande et le greffe (<see cref="ExtractionJudiciaire"/>).
/// </summary>
internal static class FluxEpri
{
    public static async Task<XmlDocument?> FluxAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_EPRI", maintenant, ct);
        var evenement = await x.EvenementAsync();
        var instance = await x.EntierAsync(FluxEpi.InstanceDeLEvenement, evenement) ?? x.Tete("2J");
        await x.EvenementSourceAsync(evenement);
        await x.InstanceAsync(instance);
        await x.DestinataireAsync();
        await x.PartiesAsync("Partie demandeur", "D", instance);
        await x.PartiesAsync("Partie défendeur", "F", instance);
        await x.PartiesAsync("Partie intervenant", "I", instance);
        await x.AppelAffaireFuturAsync(instance);
        await x.DecisionsAsync(instance);
        await x.ChefsDeDemandeAsync(instance);
        await x.PreventionAsync(x.Tete("2R"));
        await x.DirigeantsAsync("Affichage Dirigeant PRV", "DRGPC_ID_PREVE", x.Tete("2R"));
        await x.EtablissementsAsync(x.Tete("2R"), "ETBPC_ID_PREVE");
        await x.ChiffresPcAsync(x.Tete("2R"), "Chiffres PR", "CHFPC_ID_PREVE");
        await x.AffichagePcAsync(x.Tete("2P"));
        await x.InfoGeneraleAsync();
        return x.Document;
    }
}
