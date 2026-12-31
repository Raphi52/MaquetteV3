using RigV3.Serveur.Socle.EcransGeneres;
using System.Xml;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES DU PROCESSUS D'EDITION EDIT_EPI de RIG v2 (« éditer l'EP d'instance source », MDPRC_ID 1580, sequenceur « R;T;2V;2J;2P; » : 203
/// modeles RIG .html, 117 254 demandes depuis 2025), extraites de la base V3 (lots 1 et 10 du plan-e9308773). L'evenement : celui dont l'edition est
/// la source (EVT_PROC), sinon la tete de branche 2V ; l'instance : celle de l'evenement (EVNPR_ID_INSTN), sinon 2J ; la PC : celle de l'instance, sinon 2P.
/// Les etapes que les modeles repris lisent, dans les definitions de M_ULT relues dans RIG_DEV le 19/12/2026 (<see cref="ExtractionJudiciaire"/>).
/// </summary>
internal static class FluxEpi
{
    internal const string InstanceDeLEvenement = "SELECT IdInstance AS EVNPR_ID_INSTN FROM pcol.Evenement WHERE Id = @id";

    public static async Task<XmlDocument?> FluxAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_EPI", maintenant, ct);
        var evenement = await x.EvenementAsync();
        // L'instance de l'evenement imprime, puis sa procedure, comme le script « TB_EDITION » d'EDIT0 : la demande n'en nomme qu'une, meme quand ses feuilles en visent plusieurs.
        var instance = await x.EntierAsync(InstanceDeLEvenement, evenement) ?? x.Tete(DemandesRcs.Instance);
        var pc = await x.EntierAsync(FluxActesJudiciaires.PcDeLInstance, instance) ?? x.Tete(DemandesRcs.Procedure);
        await x.EvenementSourceAsync(evenement);
        await x.InstanceAsync(instance);
        await x.DestinataireAsync();
        await x.PartiesAsync("Partie demandeur", "D", instance);
        await x.PartiesAsync("Partie défendeur", "F", instance);
        await x.PartiesAsync("Partie intervenant", "I", instance);
        await x.AppelAffaireFuturAsync(instance);
        await x.DecisionsAsync(instance, premiere: true);
        await x.ChefsDeDemandeAsync(instance);
        await x.CreanceTransitoireAsync(instance);
        await x.AffichagePcAsync(pc);
        await x.OrganesPcAsync(pc);
        await x.EtablissementsAsync(pc);
        await x.EvenementsPcAsync(pc, instance: instance);
        await x.DirigeantsAsync("Affichage Dirigeant PC", "IdProcedure", pc);
        await x.InfoGeneraleAsync();
        return x.Document;
    }
}
