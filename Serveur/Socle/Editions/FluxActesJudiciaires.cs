using RigV3.Serveur.Socle.EcransGeneres;
using System.Xml;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES DES PROCESSUS D'EDITION JUDICIAIRES QUI PARTENT D'UN ACTE PRECIS (conv-3072, 22/12/2026), extraites de la base V3 : l'ordonnance ou le jugement
/// (EDIT_DJ, 23 877 demandes depuis 2025), la procedure collective (EDIT_PC, 4 581), la publicite au journal d'annonces (EDIT_PUB, 4 437), l'annonce au BODACC
/// (EDIT_BODAC, 2 286), le calendrier de procedure (EDIT_CAL, 1 132), le recu d'une provision (EDIT_RECU, 984), le certificat de depot d'une instance (EDIT_DEPOT,
/// 3 697), la decision d'une prevention (EDIT_DJPR, 610). Chacun ecrit les etapes communes (<see cref="ExtractionJudiciaire"/>) de l'acte que designe la source de l'edition, sinon la tete de branche de sa
/// demande ; l'instance et la procedure qu'elle ne nomme pas se lisent sur l'acte.
/// </summary>
internal static class FluxActesJudiciaires
{
    internal const string PcDeLInstance = "SELECT IdProcedure AS INSTN_ID_PRCLL FROM pcol.Instance WHERE Id = @id",
        Decision = "SELECT TOP (1) Id AS DCJDC_ID_DCJDC FROM pcol.Decision WHERE NumeroSource = @s OR CONVERT(varchar(20), Id) = @s",
        InstanceDeLaDecision = "SELECT IdInstance AS DCJDC_ID_INSTN FROM pcol.Decision WHERE Id = @id",
        Publicite = "SELECT TOP (1) PBLCT_ID_PBLCT FROM v2.PUBLICITE WHERE PBLCT_NUMERO_SOURCE = @s OR CONVERT(varchar(20), PBLCT_ID_PBLCT) = @s",
        PcDeLaPublicite = "SELECT e.IdProcedure AS EVNPR_ID_PRCLL FROM v2.PUBLICITE AS p JOIN pcol.Evenement AS e ON e.Id = p.PBLCT_ID_EVNPR WHERE p.PBLCT_ID_PBLCT = @id";

    /// <summary>EDIT_DJ (MDPRC_ID 1778, sequenceur « R;T;2P;2J;2W; ») : la decision, son instance, ses parties et ses chefs, la PC.</summary>
    public static async Task<XmlDocument?> DecisionAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_DJ", maintenant, ct);
        var decision = await x.SourceAsync(Decision, DemandesRcs.Decision, "DECI_JUDICIAIRE", "DECISION_JUD");
        // L'instance de LA decision imprimee, comme le script « TB_EDITION » d'EDIT0 (2J = DCJDC_ID_INSTN de 2W). La tete de branche de la demande n'en nomme qu'une : une demande qui rend
        // plusieurs ordonnances (4432340 et la suivante) les imprimait toutes avec le role, les parties et les frais de la meme.
        var instance = await x.EntierAsync(InstanceDeLaDecision, decision) ?? x.Tete(DemandesRcs.Instance);
        var pc = await x.EntierAsync(PcDeLInstance, instance) ?? x.Tete(DemandesRcs.Procedure);
        await x.DecisionDeLEditionAsync(decision);
        await x.InstanceAsync(instance);
        await x.PremiereDecisionAsync(instance);
        await x.DestinataireAsync();
        await PartiesAsync(x, instance);
        await x.AppelAffaireFuturAsync(instance);
        await x.ChefsDeDemandeAsync(instance);
        await ProcedureAsync(x, pc, instance: instance);
        await x.ChangementJugeAsync(decision);
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDIT_PC (1597, « R;T;2J;2P; ») : la procedure collective, ses chiffres, ses organes, et l'instance s'il y en a une.</summary>
    public static async Task<XmlDocument?> ProcedureCollectiveAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_PC", maintenant, ct);
        var pc = await x.SourceAsync("SELECT TOP (1) Id AS PRCLL_ID_PRCLL FROM pcol.ProcedureCollective WHERE NumeroSource = @s OR CONVERT(varchar(20), Id) = @s", DemandesRcs.Procedure, "PROC_COLL");
        await ProcedureAsync(x, pc, tousLesEvenements: true, x.Tete(DemandesRcs.Instance));
        await x.ChiffresPcAsync(pc);
        await x.InstanceAsync(x.Tete(DemandesRcs.Instance), ecriteSansInstance: true);
        await x.DestinataireAsync();
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDIT_PUB (1599, « R;T;2J;2P;2U; ») : la publicite et la procedure qu'elle annonce.</summary>
    public static async Task<XmlDocument?> PubliciteAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_PUB", maintenant, ct);
        var publicite = await x.SourceAsync(Publicite, DemandesRcs.AnnonceJournal, "PUBLICITE");
        await x.PubliciteAsync(publicite);
        await ProcedureAsync(x, await x.EntierAsync(PcDeLaPublicite, publicite) ?? x.Tete(DemandesRcs.Procedure));
        await x.InstanceAsync(x.Tete(DemandesRcs.Instance));
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDIT_BODAC (1592, « R;T;2P;2C;2J; ») : l'annonce et la procedure qu'elle publie.</summary>
    public static async Task<XmlDocument?> BodaccAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_BODAC", maintenant, ct);
        var bodacc = await x.SourceAsync("SELECT TOP (1) BDCCR_ID_BDCRC FROM v2.BODACC WHERE BDCCR_NUMERO_SOURCE = @s OR CONVERT(varchar(20), BDCCR_ID_BDCRC) = @s", DemandesRcs.AnnonceBodacc, "BODACC");
        await x.BodaccAsync(bodacc);
        await ProcedureAsync(x, await x.EntierAsync("""
            SELECT e.IdProcedure AS EVNPR_ID_PRCLL FROM v2.BODACC AS b JOIN pcol.Evenement AS e ON e.Id = b.BDCCR_ID_EVNPR WHERE b.BDCCR_ID_BDCRC = @id
            """, bodacc) ?? x.Tete(DemandesRcs.Procedure));
        await x.InstanceAsync(x.Tete(DemandesRcs.Instance), ecriteSansInstance: true);
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDIT_CAL (1581, « T;2J; ») : l'instance, ses parties et son calendrier.</summary>
    public static async Task<XmlDocument?> CalendrierAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_CAL", maintenant, ct);
        var instance = x.Tete(DemandesRcs.Instance);
        await x.InstanceAsync(instance);
        await PartiesAsync(x, instance);
        await x.CalendrierAsync(instance);
        await x.DestinataireAsync();
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDIT_DJPR (1788, « R;T;2R;2W;2J; ») : la decision rendue dans une prevention, son instance et la prevention.</summary>
    public static async Task<XmlDocument?> DecisionDePreventionAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_DJPR", maintenant, ct);
        var decision = await x.SourceAsync(Decision, DemandesRcs.Decision, "DECI_JUDICIAIRE", "DECISION_JUD");
        var instance = await x.EntierAsync(InstanceDeLaDecision, decision) ?? x.Tete(DemandesRcs.Instance);
        var prevention = await x.EntierAsync("SELECT IdPrevention AS INSTN_ID_PREVE FROM pcol.Instance WHERE Id = @id", instance) ?? x.Tete(DemandesRcs.Prevention);
        await x.DecisionDeLEditionAsync(decision);
        await x.InstanceAsync(instance);
        await x.PremiereDecisionAsync(instance);
        await x.DestinataireAsync();
        await PartiesAsync(x, instance);
        await x.AppelAffaireFuturAsync(instance);
        await x.ChefsDeDemandeAsync(instance);
        await x.PreventionAsync(prevention);
        await x.DirigeantsAsync("Affichage Dirigeant PRV", "IdPrevention", prevention);
        await x.EtablissementsAsync(prevention, "IdPrevention");
        await x.ChiffresPcAsync(prevention, "Chiffres PR", "CHFPC_ID_PREVE");
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDIT_RECU (1784, « T;5E;2J; ») : la somme encaissee et son payeur, l'instance s'il y en a une.</summary>
    public static async Task<XmlDocument?> RecuAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_RECU", maintenant, ct);
        // L'edition designe son encaissement par son numero ou, presque toujours, par son GUID : une demande en porte parfois plusieurs (editions 4429765 et 4429767).
        await x.EncaissementAsync(await x.SourceAsync("SELECT TOP (1) ENCMT_ID_ENCMT FROM v2.ENCAISSEMENT WHERE ENCMT_GUID = @s OR CONVERT(varchar(20), ENCMT_ID_ENCMT) = @s", DemandesRcs.Encaissement, "ENCAISSEMENT"));
        await x.InstanceAsync(x.Tete(DemandesRcs.Instance));
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDIT_DEPOT (1567) d'une piece deposee dans une INSTANCE (3801_DEPOT_INS) ; celui d'une procedure collective est <see cref="FluxDepotPc"/>.</summary>
    public static async Task<XmlDocument?> DepotAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        if (e.Maquette.Equals("3801_DEPOT_PC", StringComparison.OrdinalIgnoreCase)) return await FluxDepotPc.FluxAsync(cn, e, ct);
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_DEPOT", maintenant, ct);
        var depot = await x.SourceAsync("SELECT TOP (1) Id FROM pcol.DepotProcedure WHERE NumeroSource = @s OR CONVERT(varchar(20), Id) = @s", DemandesRcs.DepotProcedure, "DEPOT_PC");
        // Sans depot, RIG v2 ecrit quand meme l'etape vide, l'instance et la procedure (edition 4450594) : l'etape seule.
        var instance = x.Tete(DemandesRcs.Instance) ?? await x.EntierAsync("""
            SELECT e.IdInstance AS EVNPR_ID_INSTN FROM pcol.DepotProcedure AS d JOIN pcol.Evenement AS e ON e.Id = d.IdEvenement WHERE d.Id = @id
            """, depot);
        await x.DepotAsync(depot);
        // Le rapport d'un expert (3801_DEPOT_MESURE) : l'expertise de son evenement, sinon la tete 2F.
        await x.MesureDInstructionAsync(await x.EntierAsync("SELECT e.IdMesure AS EVNPR_ID_MSINS FROM pcol.DepotProcedure AS d JOIN pcol.Evenement AS e ON e.Id = d.IdEvenement WHERE d.Id = @id", depot) ?? x.Tete(DemandesRcs.Mesure));
        await x.InstanceAsync(instance);
        await PartiesAsync(x, instance);
        var pc = x.Tete(DemandesRcs.Procedure) ?? await x.EntierAsync(PcDeLInstance, instance);
        await x.AffichagePcAsync(pc);
        await x.OrganesPcAsync(pc);
        await x.EtablissementsAsync(pc);
        await x.DirigeantsAsync("Affichage Dirigeant PC", "IdProcedure", pc);
        await x.DestinataireAsync();
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    internal static async Task PartiesAsync(ExtractionJudiciaire x, int? instance)
    {
        await x.PartiesAsync("Partie demandeur", "D", instance);
        await x.PartiesAsync("Partie défendeur", "F", instance);
        await x.PartiesAsync("Partie intervenant", "I", instance);
    }

    internal static async Task ProcedureAsync(ExtractionJudiciaire x, int? pc, bool tousLesEvenements = false, int? instance = null)
    {
        await x.AffichagePcAsync(pc);
        await x.OrganesPcAsync(pc);
        await x.EtablissementsAsync(pc);
        await x.EvenementsPcAsync(pc, tousLesEvenements, instance);
        await x.DirigeantsAsync("Affichage Dirigeant PC", "IdProcedure", pc);
    }
}
