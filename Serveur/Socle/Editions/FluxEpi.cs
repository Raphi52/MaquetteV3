using System.Xml;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES DU PROCESSUS D'EDITION EDIT_EPI de RIG v2 (« éditer l'EP d'instance source », MDPRC_ID 1580, sequenceur « R;T;2V;2J;2P; » : 203
/// modeles RIG .html, 117 254 demandes depuis 2025), extraites de la base V3 (lots 1 et 10 du plan-e9308773). L'evenement : celui dont l'edition est
/// la source (EVT_PROC), sinon la tete de branche 2V ; l'instance : la tete de branche 2J, sinon celle de l'evenement (EVNPR_ID_INSTN) ; la PC : 2P.
/// Les etapes que les modeles repris lisent, dans les definitions de M_ULT relues dans RIG_DEV le 19/12/2026 (<see cref="ExtractionJudiciaire"/>).
/// </summary>
internal static class FluxEpi
{
    public static async Task<XmlDocument?> FluxAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_EPI", maintenant, ct);
        var evenement = await x.EvenementAsync();
        var instance = x.Tete("2J") ?? (evenement is int ev
            ? await FluxModelesHtml.LigneAsync(cn, "SELECT EVNPR_ID_INSTN FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @id", ct, ("@id", ev)) is { } l
              ? l["EVNPR_ID_INSTN"] as int? : null
            : null);
        await x.EvenementSourceAsync(evenement);
        await x.InstanceAsync(instance);
        await x.DestinataireAsync();
        await x.PartiesAsync("Partie demandeur", "D", instance);
        await x.PartiesAsync("Partie défendeur", "F", instance);
        await x.PartiesAsync("Partie intervenant", "I", instance);
        await x.AppelAffaireFuturAsync(instance);
        await x.DecisionsAsync(instance);
        await x.ChefsDeDemandeAsync(instance);
        await x.CreanceTransitoireAsync(instance);
        await x.AffichagePcAsync(x.Tete("2P"));
        await x.OrganesPcAsync(x.Tete("2P"));
        await x.EtablissementsAsync(x.Tete("2P"));
        await x.EvenementsPcAsync(x.Tete("2P"));
        await x.DirigeantsAsync("Affichage Dirigeant PC", "DRGPC_ID_PRCLL", x.Tete("2P"));
        await x.InfoGeneraleAsync();
        return x.Document;
    }
}
