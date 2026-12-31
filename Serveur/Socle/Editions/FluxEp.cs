using RigV3.Serveur.Socle.EcransGeneres;
using System.Xml;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES DU PROCESSUS D'EDITION EDIT_EP de RIG v2 (« Processus Edition EP », MDPRC_ID 1594, sequenceur « R;T;2J;2P;2V; »), extraites de la
/// base V3 (lot 10 du plan-e9308773) : l'evenement de la PC (2V) en « Affichage EP », la PC (2P), ses organes et dirigeants, l'instance (2J), la
/// demande et le greffe (<see cref="ExtractionJudiciaire"/>).
/// </summary>
internal static class FluxEp
{
    public static async Task<XmlDocument?> FluxAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_EP", maintenant, ct);
        // L'evenement imprime, puis sa procedure (script « TB_EDITION » d'EDIT0 : 2P = EVNPR_ID_PRCLL de 2V).
        var evenement = await x.EvenementAsync();
        var pc = await x.EntierAsync("SELECT IdProcedure AS EVNPR_ID_PRCLL FROM pcol.Evenement WHERE Id = @id", evenement) ?? x.Tete(DemandesRcs.Procedure);
        await x.AffichageEpAsync(evenement);
        await x.AffichagePcAsync(pc);
        await x.OrganesPcAsync(pc);
        await x.EtablissementsAsync(pc);
        await x.EvenementsPcAsync(pc, instance: x.Tete(DemandesRcs.Instance));
        await x.ChiffresPcAsync(pc);
        await x.DirigeantsAsync("Affichage Dirigeant PC", "IdProcedure", pc);
        await x.ElementsActifAsync(pc);
        await x.InstanceAsync(x.Tete(DemandesRcs.Instance), ecriteSansInstance: true);
        await x.DestinataireAsync();
        await x.InfoGeneraleAsync();
        return x.Document;
    }
}
