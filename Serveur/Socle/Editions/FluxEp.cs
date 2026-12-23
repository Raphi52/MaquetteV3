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
        await x.AffichageEpAsync(x.Tete("2V"));
        await x.AffichagePcAsync(x.Tete("2P"));
        await x.OrganesPcAsync(x.Tete("2P"));
        await x.EtablissementsAsync(x.Tete("2P"));
        await x.EvenementsPcAsync(x.Tete("2P"));
        await x.ChiffresPcAsync(x.Tete("2P"));
        await x.DirigeantsAsync("Affichage Dirigeant PC", "DRGPC_ID_PRCLL", x.Tete("2P"));
        await x.InstanceAsync(x.Tete("2J"), ecriteSansInstance: true);
        await x.DestinataireAsync();
        await x.InfoGeneraleAsync();
        return x.Document;
    }
}
