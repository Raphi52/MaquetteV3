using RigV3.Serveur.Socle.EcransGeneres;
using System.Xml;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LES DONNEES DES PROCESSUS D'EDITION JUDICIAIRES LES MOINS DEMANDES (lot 13 du plan-9ec7f16d, 23/12/2026), extraites de la base V3 : le certificat de depot d'une prevention
/// (EDIT_DPTPR, 666 demandes depuis 2025), l'expertise (EDIT_MESUR, 545, 25 modeles), l'avis d'appel (EDIT_LDEC, 183), la fiche d'une prevention (EDIT_PRV, 62), les certificats divers du
/// registre (EDIT_CDIV, 49), l'evenement d'une prevention (EDIT_EPR, 13), la surveillance d'une injonction de payer (EDIT_SURIP, 7), le casier judiciaire (EDIT_CJ, 5) et les certificats
/// de parution (EDT_CRTBOD, EDT_CRTBPR, EDT_CRTJAL, 8). Memes regles que <see cref="FluxActesJudiciaires"/> : l'acte est celui dont l'edition est la source, sinon la tete de branche.
/// </summary>
internal static class FluxActesRares
{
    private const string EvenementDeLaPrevention = "SELECT EVNPR_ID_PREVE FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @id",
        PreventionDeLInstance = "SELECT INSTN_ID_PREVE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @id", Bodacc = "SELECT TOP (1) BDCCR_ID_BDCRC FROM v2.BODACC WHERE BDCCR_NUMERO_SOURCE = @s";

    /// <summary>EDIT_MESUR (MDPRC_ID 1602, « T;2V;2F;2J; ») : l'expertise, son evenement et ses comptes, l'instance et ses parties.</summary>
    public static async Task<XmlDocument?> ExpertiseAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_MESUR", maintenant, ct);
        var evenement = await x.EvenementAsync();
        var mesure = await x.MesureAsync(evenement);
        var instance = await x.EntierAsync("SELECT MSINS_ID_INSTN FROM v2.MESURE WHERE MSINS_ID_MSINS = @id", mesure) ?? x.Tete(DemandesRcs.Instance);
        await x.MesureDInstructionAsync(mesure);
        await x.InstanceAsync(instance);
        await x.DestinataireAsync();
        await FluxActesJudiciaires.PartiesAsync(x, instance);
        await x.AffichageEpAsync(evenement);
        await x.CompteMesureAsync(mesure, evenement);
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDIT_DPTPR (1638, « R;T;2J;2R;2D; ») : la piece deposee dans une prevention.</summary>
    public static async Task<XmlDocument?> DepotDePreventionAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_DPTPR", maintenant, ct);
        if (await x.SourceAsync("SELECT TOP (1) DPTPC_ID_DPTPC FROM v2.DEPOT_PC WHERE DPTPC_NUMERO_SOURCE = @s", DemandesRcs.DepotProcedure, "DEPOT_PC") is not { } depot) return null;
        // Le script « TB_EDITION » d'EDIT0 : la prevention de l'evenement du depot, sinon celle de l'instance de cet evenement.
        var evenement = await x.EntierAsync("SELECT DPTPC_ID_EVNPR FROM v2.DEPOT_PC WHERE DPTPC_ID_DPTPC = @id", depot);
        var instance = await x.EntierAsync("SELECT EVNPR_ID_INSTN FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = @id", evenement) ?? x.Tete(DemandesRcs.Instance);
        var prevention = await x.EntierAsync(EvenementDeLaPrevention, evenement) ?? await x.EntierAsync(PreventionDeLInstance, instance) ?? x.Tete(DemandesRcs.Prevention);
        await x.DepotAsync(depot);
        await PreventionAsync(x, prevention);
        await x.DestinataireAsync();
        await x.InstanceAsync(instance);
        await FluxActesJudiciaires.PartiesAsync(x, instance);
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDIT_LDEC (1730, « T;2W;2J; ») : la decision frappee d'appel, son instance et ses parties.</summary>
    public static async Task<XmlDocument?> DecisionFrappeeDAppelAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_LDEC", maintenant, ct);
        var decision = await x.SourceAsync(FluxActesJudiciaires.Decision, DemandesRcs.Decision, "DECI_JUDICIAIRE", "DECISION_JUD");
        var instance = await x.EntierAsync(FluxActesJudiciaires.InstanceDeLaDecision, decision) ?? x.Tete(DemandesRcs.Instance);
        await x.DecisionLdecAsync(decision);
        await x.InstanceAsync(instance);
        await x.DestinataireAsync();
        await FluxActesJudiciaires.PartiesAsync(x, instance);
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDIT_PRV (1635, « R;T;2J;2R; ») : la prevention, son entreprise, ses organes, ses chiffres.</summary>
    public static async Task<XmlDocument?> FicheDePreventionAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_PRV", maintenant, ct);
        // La source d'une fiche de prevention se dit PROC_COLL (47 des 62 demandes depuis 2025) ou PREVENTION : le meme NUMERO_SOURCE de PREVENTION.
        var prevention = await x.SourceAsync("SELECT TOP (1) PREVE_ID_PREVE FROM v2.PREVENTION WHERE PREVE_NUMERO_SOURCE = @s", DemandesRcs.Prevention, "PROC_COLL", "PREVENTION");
        await PreventionAsync(x, prevention);
        await x.ChiffresPcAsync(prevention, "Chiffres PR", "CHFPC_ID_PREVE");
        await x.DestinataireAsync();
        await x.InstanceDePreventionAsync(x.Tete(DemandesRcs.Instance), prevention);
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDIT_EPR (1639, « R;T;2V;2J;2R; ») : l'evenement d'une prevention.</summary>
    public static async Task<XmlDocument?> EvenementDePreventionAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_EPR", maintenant, ct);
        var evenement = await x.EvenementAsync();
        var prevention = await x.EntierAsync(EvenementDeLaPrevention, evenement) ?? x.Tete(DemandesRcs.Prevention);
        await x.AffichageEpAsync(evenement);
        await PreventionAsync(x, prevention);
        await x.ChiffresPcAsync(prevention, "Chiffres PR", "CHFPC_ID_PREVE");
        await x.DestinataireAsync();
        await x.InstanceAsync(x.Tete(DemandesRcs.Instance), ecriteSansInstance: true);
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDIT_CDIV (1705, « G;R;T;2J1; ») : les certificats du registre, sur le dossier que la demande porte ; l'objet et le corps viennent des parametres de l'edition, que la fusion
    /// lit elle-meme (MoteurModelesHtml.ContexteAsync).</summary>
    public static async Task<XmlDocument?> CertificatDiversAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_CDIV", maintenant, ct);
        await x.DossierDuRegistreAsync(x.Tete(DemandesRcs.Dossier));
        await x.InfoGeneraleAsync();
        // La fonction SQL qui rend cette adresse la coupe d'un saut de ligne nu : RIG v2 le laisse tel quel (le document l'imprime sur une ligne) au lieu d'en faire un « ;lf; ».
        foreach (XmlAttribute a in x.Document.SelectNodes("//OPERATION[@LIBELLE='Info sur le Dossier RCS']/ULT[@LIBELLE='Adresse']/@VALEUR")!) a.Value = a.Value.Replace(";lf;", "\n", StringComparison.Ordinal);
        return x.Flux.Document;
    }

    /// <summary>EDIT_SURIP (1595, « T;2V; ») : la surveillance d'une injonction de payer ; l'instance est celle de l'evenement (sequenceur 2VJ).</summary>
    public static async Task<XmlDocument?> SurveillanceInjonctionAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_SURIP", maintenant, ct);
        var evenement = await x.EvenementAsync();
        var instance = await x.EntierAsync(FluxEpi.InstanceDeLEvenement, evenement) ?? x.Tete(DemandesRcs.Instance);
        await x.AffichageEpAsync(evenement);
        await x.InstanceAsync(instance);
        await x.DestinataireAsync();
        await FluxActesJudiciaires.PartiesAsync(x, instance);
        await x.DecisionsAsync(instance);
        await x.EvenementsSurvenusAsync(instance);
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDIT_CJ (1593, « J;R;T;2J;2P; ») : la demande de casier judiciaire d'un dirigeant, et sa procedure.</summary>
    public static async Task<XmlDocument?> CasierJudiciaireAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDIT_CJ", maintenant, ct);
        var (instance, pc) = (x.Tete(DemandesRcs.Instance), x.Tete(DemandesRcs.Procedure));
        await x.CasierAsync(await x.SourceAsync("SELECT TOP (1) Id FROM rcs.DemandeCasier WHERE NumeroSource = @s", DemandesRcs.DemandeCasier, "CJ"), instance);
        await FluxActesJudiciaires.ProcedureAsync(x, pc);
        await x.InstanceAsync(instance, ecriteSansInstance: true);
        await x.DestinataireAsync();
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDT_CRTBOD (1611, « R;T;2P;2C; ») et EDT_CRTBPR (1685, « R;T;2R;2C; ») : le certificat de parution au BODACC, d'une procedure ou d'une prevention ; l'annonce que la
    /// precedente nomme (BDCCR_ID_PREC_BOD) porte l'evenement quand elle n'en a pas.</summary>
    public static async Task<XmlDocument?> ParutionBodaccAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, e.Processus.Trim().ToUpperInvariant(), maintenant, ct);
        var bodacc = await x.SourceAsync(Bodacc, DemandesRcs.AnnonceBodacc, "BODACC");
        await x.BodaccAsync(bodacc);
        async Task<int?> DeLAnnonce(string colonne) => await x.EntierAsync($"""
            SELECT TOP (1) e.{colonne} FROM v2.BODACC AS b JOIN v2.EVENEMENT_PROCEDURE AS e ON e.EVNPR_ID_EVNPR = b.BDCCR_ID_EVNPR WHERE @id IN (b.BDCCR_ID_BDCRC, b.BDCCR_ID_PREC_BOD)
            ORDER BY CASE WHEN b.BDCCR_ID_BDCRC = @id THEN 0 ELSE 1 END
            """, bodacc);
        if (e.Processus.Trim().Equals("EDT_CRTBPR", StringComparison.OrdinalIgnoreCase)) await PreventionAsync(x, await DeLAnnonce("EVNPR_ID_PREVE") ?? x.Tete(DemandesRcs.Prevention));
        else await FluxActesJudiciaires.ProcedureAsync(x, await DeLAnnonce("EVNPR_ID_PRCLL") ?? x.Tete(DemandesRcs.Procedure));
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    /// <summary>EDT_CRTJAL (1612, « R;T;2P;2U; ») : le certificat de parution au journal d'annonces legales.</summary>
    public static async Task<XmlDocument?> ParutionJournalAsync(SqlConnection cn, MoteurModelesHtml.Edition e, DateTime maintenant, CancellationToken ct)
    {
        var x = await ExtractionJudiciaire.OuvrirAsync(cn, e, "EDT_CRTJAL", maintenant, ct);
        var publicite = await x.SourceAsync(FluxActesJudiciaires.Publicite, DemandesRcs.AnnonceJournal, "PUBLICITE");
        await x.PubliciteAsync(publicite);
        await FluxActesJudiciaires.ProcedureAsync(x, await x.EntierAsync(FluxActesJudiciaires.PcDeLaPublicite, publicite) ?? x.Tete(DemandesRcs.Procedure));
        await x.InfoGeneraleAsync();
        return x.Document;
    }

    private static async Task PreventionAsync(ExtractionJudiciaire x, int? prevention)
    {
        await x.PreventionAsync(prevention);
        await x.EtablissementsAsync(prevention, "ETBPC_ID_PREVE");
        await x.DirigeantsAsync("Affichage Dirigeant PRV", "DRGPC_ID_PREVE", prevention);
    }
}
