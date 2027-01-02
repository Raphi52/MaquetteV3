using R = RigV3.Repetition.RejouerFormalite;

namespace RigV3.Repetition;

/// <summary>Ce que recoit un rejeu : le serveur V3 du jeu, le fichier du jeu, la sortie, une copie de la base V2 au lieu de RIG_DEV, et l'option --formalites.</summary>
internal sealed record Terrain(string Serveur, string Jeu, TextWriter Sortie, string? Source, bool Formalites);

/// <summary>Un rejeu : la commande, ce qu'elle rejoue, et le rejeu d'une demande (0 aucun ecart, 4 des ecarts, 1 refusee, 2 non rejouee).</summary>
internal sealed record Rejeu(string Nom, string Quoi, Func<int, Terrain, Task<int>> Une, Func<IReadOnlyCollection<int>, Terrain, Task<int>>? Ensemble = null)
{
    /// <summary>Rejoue les demandes l'une apres l'autre, dit le compte, rend le pire code.</summary>
    public async Task<int> JouerAsync(IReadOnlyCollection<int> demandes, Terrain t)
    {
        if (Ensemble is not null) return await Ensemble(demandes, t);
        var codes = new List<int>();
        foreach (var id in demandes) codes.Add(await Une(id, t));
        t.Sortie.WriteLine($"{codes.Count(c => c == 0)} sans ecart sur {codes.Count} ({codes.Count(c => c == 4)} avec, {codes.Count(c => c == 1)} refusee(s), {codes.Count(c => c == 2)} non rejouee(s)).");
        return codes.Max();
    }
}

/// <summary>
/// LES REJEUX DE VRAIES DEMANDES DE RIG v2, une ligne chacun : la commande de RigV3.Repetition, ce qu'elle rejoue, sa methode. Un rejeu neuf est un
/// fichier Rejouer*.cs et UNE ligne ici, sans toucher Program.cs : deux lots paralleles y ajoutaient chacun un bloc au meme endroit, et la reunion
/// s'arretait (lots 7 et 21 du plan-9ec7f16d, 23/12/2026). Fichier reuni ligne a ligne par git (.gitattributes, merge=union) : une ligne par rejeu.
/// </summary>
internal static class Rejeux
{
    public static readonly Rejeu[] Tous =
    [
        new("rejouer-formalite", "immatriculation, reprise, modification, radiation ou mention d'office", (id, t) => R.ExecuterAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-correction", "MDEMANDE, XDEMANDE ; XACTION avec --formalites", (id, t) => t.Formalites ? R.CorrectionFormaliteAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source) : R.CorrectionAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-correction-depot", "corriger un depot, XDAS et XDCA", (id, t) => R.CorrectionDepotAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-audience", "resultat d'audience, MJUDS", (id, t) => R.AudienceAsync(id, t.Serveur, t.Jeu, t.Sortie)),
        new("rejouer-publicites", "publicite en attente, EPENATTENTE", (id, t) => R.PublicitesAsync(id, t.Serveur, t.Jeu, t.Sortie)),
        new("rejouer-ordonnance", "ordonnance du president, OPE", (id, t) => R.OrdonnanceAsync(id, t.Serveur, t.Jeu, t.Sortie)),
        new("rejouer-creation-audience", "creation d'audience, GESTAUD", (id, t) => R.CreationAudienceAsync(id, t.Serveur, t.Jeu, t.Sortie)),
        new("rejouer-changement-juge", "changement de juge-commissaire, CHJCM", (id, t) => R.ChangementJugeAsync(id, t.Serveur, t.Jeu, t.Sortie)),
        new("rejouer-inscriptions", "radiation (RAD_INS), renouvellement (REN) et correction (XINS) d'une inscription", (id, t) => R.InscriptionsAsync([id], t.Serveur, t.Jeu, t.Sortie), (ids, t) => R.InscriptionsAsync(ids, t.Serveur, t.Jeu, t.Sortie)),
        new("rejouer-guichet", "AVOIR, LRAR, PARAPH, DCOFFRE, NOTIF, SSAC2A (jeu pose par demandes-a-soi)", (id, t) => R.GuichetAsync([id], t.Serveur, t.Jeu, t.Sortie, t.Source), (ids, t) => R.GuichetAsync(ids, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-avis-prealable", "avis prealable au BODACC, BOAP (jeu pose par demandes-a-soi)", (id, t) => R.AvisPrealableAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-editions", "LISTEPC, REGR, REGE, VCJNETAT, BODCP, LBODCP, TRCJNRET, COURRIER (jeu pose par demandes-a-soi)", (id, t) => R.EditionsAsync([id], t.Serveur, t.Jeu, t.Sortie, t.Source), (ids, t) => R.EditionsAsync(ids, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-surveillances", "relances des surveillances, RSURV (jeu : surveillances, puis surveillances-reculer) ; --demandes 0 : vingt au sort par surveillance", (id, t) => R.RejouerSurveillancesAsync([id], t), R.RejouerSurveillancesAsync),
        new("rejouer-radiations-console", "radiations et mentions d'office de la console des surveillances, ROF et MOF « ROFSURV »", (id, t) => R.RadiationsConsoleAsync([id], t), R.RadiationsConsoleAsync),
        new("rejouer-injonctions", "injonctions des surveillances, ISURV (le meme jeu) ; --demandes : des instances, 0 : vingt au sort par type", (id, t) => R.RejouerInjonctionsAsync([id], t), R.RejouerInjonctionsAsync),
        new("rejouer-impression-legale", "impression legale d'une audience, IMPLEG (jeu : demandes-a-soi --judiciaires)", (id, t) => R.ImpressionLegaleAsync(id, t.Serveur, t.Jeu, t.Sortie)),
        new("rejouer-redaction", "expeditions, copies et grosses au coffre depuis la redaction d'une decision, REDA (jeu : demandes-a-soi --judiciaires)", (id, t) => R.RedactionAsync(id, t.Serveur, t.Jeu, t.Sortie)),
        new("rejouer-diffusion-judiciaire", "envoi de documents judiciaires par courriel, GEDJUD_EDITION (jeu : demandes-a-soi --judiciaires)", (id, t) => R.DiffusionJudiciaireAsync(id, t.Serveur, t.Jeu, t.Sortie)),
        new("rejouer-dates", "changement de la date de travail de l'endettement, GESTDATE", (id, t) => R.DatesAsync(id, t.Serveur, t.Jeu, t.Sortie)),
        new("rejouer-juge", "creation ou modification de la fiche d'un juge, GJUGE", (id, t) => R.JugeAsync(id, t.Serveur, t.Jeu, t.Sortie)),
        new("rejouer-depot-actes", "depot d'actes, DAS (guichet ou INPI)", (id, t) => R.DepotActesAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-depot-pc-en-masse", "depot PC en masse, DEPPCM (jeu : demandes-a-soi --judiciaires)", (id, t) => R.DepotPcEnMasseAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-comptes-annuels", "depot de comptes annuels, DCA et DCADEMAT", (id, t) => R.ComptesAnnuelsAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-signature", "signature des ordonnances en masse, ORDOSIGN (jeu : demandes-a-soi --judiciaires)", (id, t) => R.SignatureAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-prorogation", "prorogation du delai d'assemblee, DPR (jeu : la demande et sa signature, demandes-a-soi puis --judiciaires)", (id, t) => R.ProrogationAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-opposition", "opposition a injonction de payer, OIPE (jeu : la demande et sa demande IPSUIVI, demandes-a-soi --judiciaires)", (id, t) => R.OppositionAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-lien-decision", "document lie a une decision, GED_LIER_DJ : --demandes nomme des liens VIDIGED_DJ (jeu : une demande GED_LIER_DJ, demandes-a-soi --judiciaires)", (id, t) => R.LienDecisionAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-impression", "impression depuis la visionneuse du dossier, VGED (jeu : la demande et une demande de son dossier, demandes-a-soi) ; lecture seule", (id, t) => R.ImpressionAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-gestes-rares", "XLIENPC, XLIENPR, CSDA, XXEXE, XAFFPR (jeu : demandes-a-soi --judiciaires)", (id, t) => R.GesteRareAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-creances", "integration des creances recues, INTCREA (jeu : demandes-a-soi --judiciaires)", (id, t) => R.CreanceAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-retour-lrar", "retours de recommandes demat des surveillances, RETOURLRAR (jeu : demandes-a-soi --judiciaires)", (id, t) => R.RetourLrarAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-facture", "refacturation, ou facture d'une affaire neuve, FACT (jeu : demandes-a-soi --judiciaires)", (id, t) => R.FactureAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-relance", "relance d'une facture impayee, FIMP (jeu : demandes-a-soi --judiciaires --affaires)", (id, t) => R.RelanceAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-tresor", "demande d'ordonnance au Tresor, OTPG (jeu : demandes-a-soi --judiciaires, avec la mere et les filles de chaque demande)", (id, t) => R.TresorAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-releves-comptes", "releves et details de comptes PC, GPC (jeu : demandes-a-soi --judiciaires)", (id, t) => R.RelevesComptesAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-affaire", "modification d'une affaire, MJUD (jeu : demandes-a-soi --judiciaires)", (id, t) => R.AffaireAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
        new("rejouer-procedure", "modification d'une procedure collective, MPC (jeu : demandes-a-soi --judiciaires)", (id, t) => R.ProcedureCollectiveAsync(id, t.Serveur, t.Jeu, t.Sortie, t.Source)),
    ];

    public static Rejeu? Trouver(string nom) => Tous.FirstOrDefault(r => r.Nom == nom);
}
