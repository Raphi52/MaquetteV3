using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE DEPOT QUI REGULARISE UNE INJONCTION DE DEPOSER, COMME RIG v2 (plan-0b5d53ce, lot 5, 03/12/2026) : l'exercice sous injonction
/// (Exercice.Injonction, RigMetier Depot\Exercice.cs:265-276 : la relance IDCA de sa diligence, qui porte l'instance) est depose -- au DCA
/// (ETP_EXERCICES, D:\RigApplication\Source\RIG\DLL\Processus\PROC_DCA\ETP_EXERCICES\ETP_EXERCICES.cs), et demain au DBE (meme moteur,
/// nature SDBE). Partage par les ecrivains de depot ; branche sur EcrivainComptesAnnuels (controle 5 et validation).
///
/// CE QUE RIG v2 LIT AVANT D'ECRIRE (DoPreparationObjetsBeforeOperation, ETP_EXERCICES.cs:295-330 ; ChargerSurvRegul, OPE_EXERCICES.cs:415-441)
/// -- seulement a la VALIDATION (un refus ou une reclamation ne touche pas l'injonction) :
///   - le PV de non-depot (le code du reglage SURV_CEP_PV_NON_DEPOT, PVNON par defaut, Surveillances.cs:414-416) parmi les evenements de
///     l'instance : SANS lui, le depot est DANS LE DELAI ; AVEC lui, HORS DELAI ;
///   - dans le delai, un retrait du role deja fait (Instance.ExistRetraitDuRole, Instance.cs:4953-4985 : l'evenement de mention ou la
///     decision d'ordonnance des parametres de la diligence) : rien a faire ; sinon la modalite de la diligence (DLGPA_RETRAIT_ROLE,
///     ExtractCodeModaliteRetraitDeRole, :4876-4919) -- « MENTION » : l'evenement du reglage RetraitRoleMentionDepot de la nature, survenu
///     a la date d'arrivee (repris s'il existe deja a cette date) ; « ORDO » : la decision du reglage RetraitRoleOrdoDepot, prevue a la
///     date d'arrivee (reprise si une decision de ce type est deja a cette date) ;
///   - hors delai : l'evenement du reglage SURV_CEP_DEPOT_HORS_DELAI (INJOKHD par defaut, ExtractCodeDepotHorsDelai, :4987-4990).
///   Une relance d'injonction SANS instance (RLCRC_ID_INSTN vide) : RIG v2 s'arrete (Exercice.Injonction.Instance nul) ; la V3 refuse.
/// LA FACTURE : avec le reglage SURV_NO_FACT_BY_TYPE_DEC = 1 (FT 18040, PROC_DCA.cs:60-72 ; celui de RIG_DEV), la surveillance se paie au
/// DEPOT : la demande du depot passe dans l'affaire de l'injonction (GererAffaireEtSurvRegulInjonction, OPE_EXERCICES.cs:383-412), les
/// articles tarifes de cette affaire prennent le client de la facture (DoAvantTableauEdition, :466-475) et la facture du depot les emporte
/// avec ceux de l'evenement du retrait a la date d'arrivee (ExerciceDca.GetArticlesDepotsEtRelances, ExerciceDca.cs:310-329) ; sinon, une
/// facture JUDICIAIRE a part (GenererFacture, ETP_EXERCICES.cs:645-675 : les articles de l'evenement, le client des parties, TARIFEE pour une
/// ordonnance ou une diligence au mode « T », emise seulement si le client des parties est cree -- ClientCreated, :666).
/// CE QUI S'ECRIT A LA VALIDATION, apres le depot (DoCreerDemandes :132-137, DoSauveAfterOperation :553-600, DoGenererLesDemandesEditions
/// :343-362) :
///   - la demande de REGULARISATION (Surveillances.CreateDemandeRegularisationInjonction, Surveillances.cs:440-457) : « Régularisation de
///     l'injonction <role> de nature SDCA », processus SURV_REGUL, du dossier, indicatif le numero de gestion, numeros « <role>, <gestion> »,
///     fille de la demande du depot, dans l'affaire de l'instance ; validee (Cloturer, :599) ;
///   - dans le delai (TraitementModaliteRetraitDeRole, Instance.cs:4921-4951) : l'evenement de mention survenu (plumitif « MD »), ou la
///     decision d'ordonnance (son type : sens, piece numerisee, GED -- DecisionJudiciaire.CreateDecisionJudiciaire(type), DecisionJudiciaire.
///     cs:853-890 -- avec le juge et le greffier de la decision d'injonction) (plumitif « O ») ; le dernier appel A VENIR de l'instance
///     classe « RET » avec ce plumitif, et la note d'audience « Retrait du rôle suite à dépôt dans le délai SDCA » (precedee de la note de
///     l'appel) ;
///   - hors delai (Instance.RenseignerDateDepot, :4991-5004) : la note d'audience « Dépôt des comptes du <date> » a la ligne, l'evenement
///     INJOKHD survenu a la date d'arrivee ;
///   - la facture judiciaire (voir LA FACTURE) ;
///   - les EDITIONS sur la demande de regularisation, dans la file du reglage FileImpression « Depot » de la nature (COMMANDERCS par
///     defaut, :346-349) : celles de l'evenement (EvenementProcedure.CreateDemandeEdition : EditionsEvenementV2) ou celle de l'ordonnance
///     (DecisionJudiciaire.CreateDemandeEdition : EcrivainMiseAuPointChambres.EditionDecisionAsync) -- dans RIG_DEV : G38DCAORDRETDEP
///     « Ord. retrait du rôle injonction », lot COMMANDERCS (demande D2608301127).
/// Mesure dans RIG_DEV le 03/12/2026 (demandes SURV_REGUL 7029671, 7029613, 7029407) : demande V, plus en cours, mere le DCA ; decision
/// OPRETDCA prevue a l'arrivee, juge et greffier de l'injonction, REJTT, piece numerisee ; appel a venir RET / O et sa note ; aucun article
/// (PRDCA n'a pas d'article).
/// </summary>
internal static class RegularisationInjonctionV2
{
    internal enum Modalite { Aucune, Mention, Ordonnance, HorsDelai }

    /// <summary>Ce que la regularisation lit avant toute ecriture.</summary>
    internal sealed record Preparation(string Nature, int IdInstance, int IdAffaire, string Role, string? NomCourant, DateTime Saisine,
        Modalite Modalite, string? CodeEvenement, string? TypeDecision, int? IdEvenementExistant, int? IdDecisionExistante, string? RetraitExistant,
        bool Tarifer, bool AuDepot, IReadOnlyList<int> Tarifes, IReadOnlyList<FacturationV2.ArticleDemande> ArticlesAuDepot, string File);

    /// <summary>Ce que la regularisation a ecrit : son message et ses traces.</summary>
    internal sealed record Ecrite(string Message, IReadOnlyList<TraceGeste> Traces, int IdDemande);

    private static async Task<string> ReglageAsync(GesteEnCours geste, string code, string defaut, CancellationToken ct)
        => await FacturationV2.ReglageAsync(geste, code, ct) is { Length: > 0 } v ? v : defaut;

    /// <summary>
    /// La relance d'injonction de la diligence <paramref name="idDiligence"/> (Exercice.Injonction) et ce que le depot du
    /// <paramref name="arrivee"/> en fera (voir l'en-tete) ; null sans injonction. Refus : une injonction sans instance.
    /// </summary>
    internal static async Task<(Preparation? Preparation, bool SousInjonction, string? Refus)> PreparerAsync(GesteEnCours geste, int idDiligence, string nature,
        DateTime arrivee, CancellationToken ct)
    {
        int? idInstance = null;
        var trouvee = false;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) RLCRC_ID_INSTN FROM v2.RELANCE_RCS WHERE RLCRC_ID_DLGRC = @d AND RLCRC_TYPE_RELANCE = @t ORDER BY RLCRC_NUM_ORDRE, RLCRC_ID_RLCRC
            """, ct, new SqlParameter("@d", idDiligence), new SqlParameter("@t", "I" + nature[1..])))
            if (await r.ReadAsync(ct)) { trouvee = true; idInstance = r.IsDBNull(0) ? null : r.GetInt32(0); }
        if (!trouvee) return (null, false, null);
        if (idInstance is not { } instance)
            return (null, true, "L'injonction de déposer de cet exercice n'a pas d'instance (relance d'injonction sans rôle) : RIG v2 ne peut pas la régulariser, rien n'est enregistré.");

        int idAffaire = 0;
        string role = "";
        string? nomCourant = null;
        DateTime saisine = geste.Maintenant.Date;
        await using (var r = await geste.LireAsync("""
            SELECT INSTN_ID_AFFRE, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_DATE_SAISINE_GREFFE FROM v2.INSTANCE WITH (UPDLOCK) WHERE INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@i", instance)))
        {
            if (!await r.ReadAsync(ct)) return (null, true, $"L'instance {instance} de l'injonction n'existe pas dans la base du greffe : rien n'est enregistré.");
            idAffaire = r.IsDBNull(0) ? 0 : r.GetInt32(0);
            role = FormeLigne.Texte(r, "INSTN_NUM_ROLE");
            nomCourant = FormeLigne.Texte(r, "INSTN_NOM_COURANT") is { Length: > 0 } n ? n : null;
            saisine = FormeLigne.DateDe(r, "INSTN_DATE_SAISINE_GREFFE") ?? saisine;
        }

        // Les parametres de la diligence (DiligenceRcs.DiligenceRcsParametre).
        string retrait = "", mentionDepot = "", mentionNpai = "", ordoDepot = "", ordoNpai = "";
        var tarifer = false;
        await using (var r = await geste.LireAsync("""
            SELECT p.DLGPA_RETRAIT_ROLE, p.DLGPA_RETRAIT_ROLE_MENTION_DEPOT, p.DLGPA_RETRAIT_ROLE_MENTION_NPAI, p.DLGPA_RETRAIT_ROLE_ORDO_DEPOT,
                   p.DLGPA_RETRAIT_ROLE_ORDO_NPAI, CONVERT(bit, ISNULL(p.DLGPA_TARIFER, 0)) AS Tarifer
            FROM v2.DILIGENCE_RCS AS g JOIN v2.DILIGENCE_RCS_PARAMETRE AS p ON p.DLGPA_ID_DLGPA = g.DLGRC_ID_DLGPA WHERE g.DLGRC_ID_DLGRC = @d
            """, ct, new SqlParameter("@d", idDiligence)))
            if (await r.ReadAsync(ct))
            {
                retrait = FormeLigne.Texte(r, "DLGPA_RETRAIT_ROLE");
                mentionDepot = FormeLigne.Texte(r, "DLGPA_RETRAIT_ROLE_MENTION_DEPOT");
                mentionNpai = FormeLigne.Texte(r, "DLGPA_RETRAIT_ROLE_MENTION_NPAI");
                ordoDepot = FormeLigne.Texte(r, "DLGPA_RETRAIT_ROLE_ORDO_DEPOT");
                ordoNpai = FormeLigne.Texte(r, "DLGPA_RETRAIT_ROLE_ORDO_NPAI");
                tarifer = r["Tarifer"] is true;
            }

        var pvNonDepot = await ReglageAsync(geste, "SURV_CEP_PV_NON_DEPOT", "PVNON", ct);
        var horsDelai = await ExisteAsync(geste, "SELECT 1 FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO = @c", instance, pvNonDepot, ct);
        var modalite = Modalite.Aucune;
        string? code = null, type = null, existant = null;
        int? idEvenement = null, idDecision = null;
        if (horsDelai)
        {
            modalite = Modalite.HorsDelai;
            code = await ReglageAsync(geste, "SURV_CEP_DEPOT_HORS_DELAI", "INJOKHD", ct);
        }
        else
        {
            // ExistRetraitDuRole (:4953-4985).
            if (retrait == "MENTION")
            {
                foreach (var c in new[] { mentionDepot, mentionNpai }.Where(c => c.Length > 0))
                    await using (var r = await geste.LireAsync("""
                        SELECT TOP (1) EVNPR_DATE FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO = @c ORDER BY EVNPR_ID_EVNPR
                        """, ct, new SqlParameter("@i", instance), new SqlParameter("@c", c)))
                        if (existant is null && await r.ReadAsync(ct))
                            existant = $"Retrait du rôle par mention en date du {FormeLigne.DateDe(r, "EVNPR_DATE"):dd/MM/yyyy}";
            }
            else if (retrait == "ORDO")
                foreach (var t in new[] { ordoDepot, ordoNpai }.Where(t => t.Length > 0))
                    await using (var r = await geste.LireAsync("""
                        SELECT TOP (1) DCJDC_DATE_PREVUE FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @i AND DCJDC_TYPE_DECISION = @t ORDER BY DCJDC_NUM_ORDRE
                        """, ct, new SqlParameter("@i", instance), new SqlParameter("@t", t)))
                        if (existant is null && await r.ReadAsync(ct))
                            existant = $"Retrait du rôle par ordonnance date prévue au {FormeLigne.DateDe(r, "DCJDC_DATE_PREVUE"):dd/MM/yyyy}";
            if (existant is null)
            {
                var reglages = await ReglagesNatureAsync(geste, nature, ct);
                if (retrait == "MENTION")
                {
                    modalite = Modalite.Mention;
                    code = reglages.GetValueOrDefault("RetraitRoleMentionDepot");
                    if (string.IsNullOrEmpty(code))
                        return (null, true, $"Le réglage RetraitRoleMentionDepot des injonctions {nature} est absent de la base du greffe : le retrait du rôle par mention ne peut pas être posé, rien n'est enregistré.");
                    await using var r = await geste.LireAsync("""
                        SELECT TOP (1) EVNPR_ID_EVNPR FROM v2.EVENEMENT_PROCEDURE
                        WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO = @c AND EVNPR_SURVENU = 1 AND EVNPR_DATE = @d ORDER BY EVNPR_ID_EVNPR
                        """, ct, new SqlParameter("@i", instance), new SqlParameter("@c", code), new SqlParameter("@d", arrivee));
                    if (await r.ReadAsync(ct)) idEvenement = r.GetInt32(0);
                }
                else if (retrait == "ORDO")
                {
                    modalite = Modalite.Ordonnance;
                    type = reglages.GetValueOrDefault("RetraitRoleOrdoDepot");
                    if (string.IsNullOrEmpty(type))
                        return (null, true, $"Le réglage RetraitRoleOrdoDepot des injonctions {nature} est absent de la base du greffe : l'ordonnance de retrait du rôle ne peut pas être posée, rien n'est enregistré.");
                    await using (var r = await geste.LireAsync("""
                        SELECT TOP (1) DCJDC_ID_DCJDC FROM v2.DECISION_JUDICIAIRE
                        WHERE DCJDC_ID_INSTN = @i AND DCJDC_TYPE_DECISION = @t AND (DCJDC_DATE = @d OR DCJDC_DATE_PREVUE = @d) ORDER BY DCJDC_NUM_ORDRE
                        """, ct, new SqlParameter("@i", instance), new SqlParameter("@t", type), new SqlParameter("@d", arrivee)))
                        if (await r.ReadAsync(ct)) idDecision = r.GetInt32(0);
                    await using (var r = await geste.LireAsync("SELECT R_TYPEDECISI_CODE_EVE_PRO FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = @t", ct,
                                     new SqlParameter("@t", type)))
                        code = await r.ReadAsync(ct) && FormeLigne.Texte(r, "R_TYPEDECISI_CODE_EVE_PRO") is { Length: > 0 } c ? c : null;
                }
            }
        }

        // La facture : au depot (FT 18040) ou a part (GenererFacture). Au depot, les articles de l'evenement a la date d'arrivee.
        var auDepot = await ReglageAsync(geste, "SURV_NO_FACT_BY_TYPE_DEC", "0", ct) == "1";
        var tarifes = new List<int>();
        var articles = new List<FacturationV2.ArticleDemande>();
        if (auDepot)
        {
            await using (var r = await geste.LireAsync("""
                SELECT ARTUT_ID_ARTUT FROM v2.ARTICLE_UTILISE WHERE ARTUT_ID_AFFRE = @a AND NULLIF(ARTUT_NUMERO_FACTURE, '') IS NULL ORDER BY ARTUT_ID_ARTUT
                """, ct, new SqlParameter("@a", idAffaire)))
                while (await r.ReadAsync(ct)) tarifes.Add(r.GetInt32(0));
            if (modalite != Modalite.Aucune && code is not null)
            {
                var (lus, refus) = await FacturationV2.ArticlesEvenementAsync(geste, instance, code, arrivee, null, ct);
                if (lus is null) return (null, true, refus);
                articles.AddRange(lus);
            }
        }
        var file = await FileAsync(geste, nature, ct);
        return (new Preparation(nature, instance, idAffaire, role, nomCourant, saisine, modalite, code, type, idEvenement, idDecision, existant,
                                tarifer, auDepot, tarifes, articles, file), true, null);
    }

    /// <summary>
    /// Ecrit la regularisation de <paramref name="p"/> apres le depot de la demande <paramref name="idDemandeDepot"/> du dossier
    /// <paramref name="dossier"/>, arrive le <paramref name="arrivee"/> (voir l'en-tete) ; le depot a deja sa facture (au depot, FT 18040).
    /// </summary>
    internal static async Task<(Ecrite? Ecrite, string? Refus)> EcrireAsync(GesteEnCours geste, Preparation p, DepotsRcsV2.EntiteRcs dossier, int idDemandeDepot,
        DateTime arrivee, CancellationToken ct)
    {
        var traces = new List<TraceGeste>();
        var nature = p.Nature;
        var numeroGestion = dossier.Numero;

        // La demande de regularisation, validee.
        var (idDemande, numeroDemande, refusDemande) = await RelancesRsurv.DemandeAsync(geste, dossier.Id,
            $"Régularisation de l'injonction {p.Role} de nature {nature}", numeroGestion, idDemandeDepot, null, null, ct, "SURV_REGUL");
        if (idDemande is null) return (null, refusDemande);
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_LES_NUMEROS = @n, DMND_ID_AFFRE = @a WHERE DMND_ID_DMND = @id", ct,
            new SqlParameter("@n", $"{p.Role}, {numeroGestion}"), new SqlParameter("@a", p.IdAffaire), new SqlParameter("@id", idDemande.Value));
        traces.Add(new TraceGeste("affaire", $"la demande de régularisation de l'injonction {p.Role}", idDemande.Value.ToString(CultureInfo.InvariantCulture),
            "a cree", null, new { Demande = numeroDemande, Instance = p.Role, Nature = nature, Mere = idDemandeDepot }));

        var parties = new List<string>();
        string? codeFacture = null;
        DecisionCree? decision = null;
        int? idEvenement = p.IdEvenementExistant;
        switch (p.Modalite)
        {
            case Modalite.Mention:
                if (idEvenement is null)
                {
                    var ecrits = await EvenementsProcedureV2.SurvenuAsync(geste, p.IdInstance, p.CodeEvenement!, arrivee, avecFutur: false, ct);
                    idEvenement = ecrits.IdSurvenu;
                }
                await RetraitAppelAsync(geste, p, "MD", ct);
                codeFacture = p.CodeEvenement;
                parties.Add($"retrait du rôle par mention ({p.CodeEvenement})");
                break;
            case Modalite.Ordonnance:
                decision = await DecisionAsync(geste, p, arrivee, ct);
                await RetraitAppelAsync(geste, p, "O", ct);
                codeFacture = p.CodeEvenement;
                parties.Add($"ordonnance de retrait du rôle {p.TypeDecision} prévue le {arrivee:dd/MM/yyyy}");
                if (decision.Cree) traces.Add(new TraceGeste("affaire", $"l'ordonnance de retrait du rôle {p.Role}", decision.Id.ToString(CultureInfo.InvariantCulture),
                    "a cree", null, new { Instance = p.Role, Type = p.TypeDecision, DatePrevue = arrivee }));
                break;
            case Modalite.HorsDelai:
                // RenseignerDateDepot (:4991-5004) : la note a la ligne, puis l'evenement survenu.
                var depot = (nature == "SDCA" ? "Dépôt des comptes du " : nature == "SDBE" ? "Déclaration des bénéficiaires du " : "Régularisation de ")
                            + arrivee.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
                await geste.EcrireAsync("UPDATE v2.INSTANCE SET INSTN_NOTE_AUDIENCE = CONCAT(INSTN_NOTE_AUDIENCE, @n) WHERE INSTN_ID_INSTN = @i", ct,
                    new SqlParameter("@n", "\r\n" + depot), new SqlParameter("@i", p.IdInstance));
                var survenu = await EvenementsProcedureV2.SurvenuAsync(geste, p.IdInstance, p.CodeEvenement!, arrivee, avecFutur: true, ct);
                idEvenement = survenu.IdSurvenu;
                codeFacture = p.CodeEvenement;
                parties.Add($"dépôt hors délai ({p.CodeEvenement})");
                break;
            default:
                parties.Add(p.RetraitExistant is { } deja ? $"{deja} : rien à poser" : "aucun retrait du rôle (modalité de la diligence non renseignée)");
                break;
        }

        // La facture judiciaire a part (sans le reglage SURV_NO_FACT_BY_TYPE_DEC).
        if (!p.AuDepot && codeFacture is not null)
        {
            var (articles, refusArticles) = await FacturationV2.ArticlesEvenementAsync(geste, p.IdInstance, codeFacture, null,
                p.Role + " " + (p.NomCourant ?? ""), ct);
            if (articles is null) return (null, refusArticles);
            if (articles.Count > 0)
            {
                var (client, cree) = await FacturationV2.ClientInstanceAsync(geste, p.IdInstance, ct);
                if (client is null || !cree) parties.Add("pas de facture judiciaire : le client des parties n'est pas un client à créer (ClientCreated)");
                else
                {
                    var (facture, idClientCree, motif) = await FacturationV2.FacturerInstanceAsync(geste, p.Modalite == Modalite.Ordonnance || p.Tarifer,
                        p.IdAffaire, new FacturationV2.DemandeAFacturer(idDemande.Value, numeroDemande!, p.IdAffaire), articles, client, p.Saisine, p.Role,
                        CommentaireFacturation(p), ct);
                    if (facture is null) parties.Add($"facture judiciaire non créée : {motif}");
                    else { parties.Add(facture.Message()); traces.AddRange(facture.Traces(idClientCree, numeroDemande!)); }
                }
            }
        }

        // Les editions, sur la demande de regularisation, dans la file de la nature.
        var editions = new List<string>();
        if (p.Modalite == Modalite.Ordonnance && decision is not null)
        {
            if (await EcrivainMiseAuPointChambres.EditionDecisionAsync(geste, p.TypeDecision!, decision.NumeroSource, ct) is { } edition)
            {
                edition.Colonnes["DMNED_LOT"] = p.File;
                await EditionsEvenementV2.DeposerAsync(geste, idDemande.Value, edition, ct);
                editions.Add(edition.Libelle);
            }
        }
        else if (p.Modalite is Modalite.Mention or Modalite.HorsDelai && idEvenement is { } eve)
        {
            var (inst, evenement) = await EvenementAsync(geste, p.IdInstance, eve, ct);
            var calcul = await EditionsEvenementV2.CalculerAsync(geste, inst, evenement, "la régularisation de l'injonction", ct);
            if (calcul.NonRepris is { } nonRepris) return (null, nonRepris);
            foreach (var e in calcul.Editions)
            {
                e.Colonnes["DMNED_LOT"] = p.File;
                await EditionsEvenementV2.DeposerAsync(geste, idDemande.Value, e, ct);
                editions.Add(e.Libelle);
            }
        }
        var message = $"injonction {p.Role} régularisée (demande {numeroDemande}) : {string.Join(", ", parties)}" +
                      (editions.Count > 0 ? $", éditions dans la file {p.File} : {string.Join(", ", editions)}" : "");
        return (new Ecrite(message, traces, idDemande.Value), null);
    }

    /// <summary>Instance.CommentaireFacturation (Instance.cs:380-388) : le role et le nom courant de l'instance deja sauvee.</summary>
    private static string CommentaireFacturation(Preparation p) => (p.Role + " " + (p.NomCourant ?? "")).Trim();

    private sealed record DecisionCree(int Id, string NumeroSource, bool Cree);

    /// <summary>La decision d'ordonnance (ExtractCodeModaliteRetraitDeRole puis TraitementModaliteRetraitDeRole) : reprise, ou creee du
    /// type, prevue a l'arrivee, avec le juge et le greffier de la decision d'injonction (le reglage TypeDecision de la nature).</summary>
    private static async Task<DecisionCree> DecisionAsync(GesteEnCours geste, Preparation p, DateTime arrivee, CancellationToken ct)
    {
        if (p.IdDecisionExistante is { } existante)
        {
            var source = await RelancesRsurv.Scalaire(geste, "SELECT DCJDC_NUMERO_SOURCE FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_DCJDC = @id", ct,
                                                      new SqlParameter("@id", existante)) as string ?? "";
            return new DecisionCree(existante, source, false);
        }
        var creee = await EcrivainMiseAuPointChambres.CreerDecisionAsync(geste, p.IdInstance, p.Role, p.TypeDecision!, arrivee, null, ct);
        // DecisionJudiciaire.CreateDecisionJudiciaire(type) (DecisionJudiciaire.cs:853-890) : le sens, la piece numerisee et la GED du type.
        // fix-ok: mesure au banc (PROC_DCA.gestes bloc 43, erreur 500) -- le socle refuse une ecriture « UPDATE alias ... FROM » (il n'ecrit
        // que v2.*, rec.*, commun.* nommes) : les valeurs sont lues d'abord, puis la table est mise a jour sous son nom.
        object? sens = null, piece = null, nature = null, typeDeposant = null, nomDeposant = null;
        await using (var r = await geste.LireAsync("""
            SELECT R_TYPEDECISI_ACCEPTE, R_TYPEDECISI_AVEC_PIECE_NUMERISE, R_TYPEDECISI_NATURE_DOC_GED, R_TYPEDECISI_TYPE_DEPOSANT_GED,
                   R_TYPEDECISI_NOM_DEPOSANT_GED
            FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = @t
            """, ct, new SqlParameter("@t", p.TypeDecision!)))
            if (await r.ReadAsync(ct))
            {
                sens = r[0] is bool accepte ? accepte ? "ACCTT" : "REJTT" : null;
                piece = r[1] is DBNull ? null : r[1];
                (nature, typeDeposant, nomDeposant) = (r[2] is DBNull ? null : r[2], r[3] is DBNull ? null : r[3], r[4] is DBNull ? null : r[4]);
            }
        await geste.EcrireAsync("""
            UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_SENS_GENERAL = ISNULL(@sens, DCJDC_SENS_GENERAL), DCJDC_AVEC_PIECE_NUMERISE = ISNULL(@piece, DCJDC_AVEC_PIECE_NUMERISE),
                   DCJDC_NATURE_DOC_GED = @nature, DCJDC_TYPE_DEPOSANT_GED = @typeDeposant, DCJDC_NOM_DEPOSANT_GED = @nomDeposant
            WHERE DCJDC_ID_DCJDC = @id
            """, ct, new SqlParameter("@sens", sens ?? DBNull.Value), new SqlParameter("@piece", piece ?? DBNull.Value),
            new SqlParameter("@nature", nature ?? DBNull.Value), new SqlParameter("@typeDeposant", typeDeposant ?? DBNull.Value),
            new SqlParameter("@nomDeposant", nomDeposant ?? DBNull.Value), new SqlParameter("@id", creee.Id));
        // Le juge et le greffier de la decision d'injonction (TraitementModaliteRetraitDeRole, :4936-4941).
        var typeInjonction = (await ReglagesNatureAsync(geste, p.Nature, ct)).GetValueOrDefault("TypeDecision") ?? "";
        object? juge = null, greffier = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) DCJDC_ID_JUG, DCJDC_ID_GRASS FROM v2.DECISION_JUDICIAIRE WHERE DCJDC_ID_INSTN = @i AND DCJDC_TYPE_DECISION = @t ORDER BY DCJDC_NUM_ORDRE
            """, ct, new SqlParameter("@i", p.IdInstance), new SqlParameter("@t", typeInjonction)))
            if (await r.ReadAsync(ct)) (juge, greffier) = (r[0], r[1]);
        if (juge is not null)
            await geste.EcrireAsync("UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_ID_JUG = @juge, DCJDC_ID_GRASS = @greffier WHERE DCJDC_ID_DCJDC = @id", ct,
                new SqlParameter("@juge", juge), new SqlParameter("@greffier", greffier ?? DBNull.Value), new SqlParameter("@id", creee.Id));
        return new DecisionCree(creee.Id, creee.NumeroSource, true);
    }

    /// <summary>TraitementModaliteRetraitDeRole (:4943-4950) : le dernier appel a venir de l'instance (par date d'audience) passe « RET » avec
    /// le plumitif <paramref name="plumitif"/> ; la note d'audience de l'instance recoit le motif du retrait.</summary>
    private static async Task RetraitAppelAsync(GesteEnCours geste, Preparation p, string plumitif, CancellationToken ct)
    {
        int? appel = null;
        string? noteAppel = null;
        await using (var r = await geste.LireAsync("""
            SELECT TOP (1) aa.APPAF_ID_APPAF, aa.APPAF_NOTE_AUDIENCE FROM v2.APPEL_AFFAIRE AS aa JOIN v2.AUDIENCE_CABINET AS c ON c.AUDNC_ID_ADNC = aa.APPAF_ID_ADNC
            WHERE aa.APPAF_ID_INSTN = @i AND c.AUDNC_DATE >= @jour ORDER BY c.AUDNC_DATE DESC, aa.APPAF_ID_APPAF DESC
            """, ct, new SqlParameter("@i", p.IdInstance), new SqlParameter("@jour", geste.Maintenant.Date)))
            if (await r.ReadAsync(ct)) { appel = r.GetInt32(0); noteAppel = FormeLigne.Texte(r, "APPAF_NOTE_AUDIENCE"); }
        if (appel is not { } a) return;
        await geste.EcrireAsync("UPDATE v2.APPEL_AFFAIRE SET APPAF_TYPE_CLASSEMENT = 'RET', APPAF_CODE_PLUMITIF = @p WHERE APPAF_ID_APPAF = @id", ct,
            new SqlParameter("@p", plumitif), new SqlParameter("@id", a));
        var note = "Retrait du rôle suite à dépôt dans le délai " + p.Nature;
        var ajout = noteAppel is { Length: > 0 } n ? n + ". " + note : note;
        await geste.EcrireAsync("""
            UPDATE v2.INSTANCE SET INSTN_NOTE_AUDIENCE = CASE WHEN ISNULL(INSTN_NOTE_AUDIENCE, '') = '' THEN @a ELSE INSTN_NOTE_AUDIENCE + CHAR(13) + CHAR(10) + @a END
            WHERE INSTN_ID_INSTN = @i
            """, ct, new SqlParameter("@a", ajout), new SqlParameter("@i", p.IdInstance));
    }

    /// <summary>L'instance et l'evenement <paramref name="idEvenement"/>, tels que les editions de l'evenement les lisent.</summary>
    private static async Task<(EditionsEvenementV2.Instance Instance, EditionsEvenementV2.Evenement Evenement)> EvenementAsync(GesteEnCours geste, int idInstance,
        int idEvenement, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT i.INSTN_NUM_ROLE, i.INSTN_NUMERO_SOURCE, i.INSTN_NATURE_AFFAIRE, i.INSTN_NAT_AFF_PART, i.INSTN_CODE_ACTE_PROCE,
                   e.EVNPR_CODE_EVE_PRO, e.EVNPR_NUMERO_SOURCE, e.EVNPR_DATE, e.EVNPR_NUM_ORDRE, CONVERT(bit, ISNULL(e.EVNPR_AVEC_PIECE_NUMERISE, 0)) AS Piece
            FROM v2.INSTANCE AS i JOIN v2.EVENEMENT_PROCEDURE AS e ON e.EVNPR_ID_INSTN = i.INSTN_ID_INSTN WHERE e.EVNPR_ID_EVNPR = @e
            """, ct, new SqlParameter("@e", idEvenement));
        await r.ReadAsync(ct);
        string? Texte(string c) => FormeLigne.Texte(r, c) is { Length: > 0 } t ? t : null;
        return (new EditionsEvenementV2.Instance(idInstance, FormeLigne.Texte(r, "INSTN_NUM_ROLE"), Texte("INSTN_NUMERO_SOURCE"), Texte("INSTN_NATURE_AFFAIRE"),
                    Texte("INSTN_NAT_AFF_PART"), Texte("INSTN_CODE_ACTE_PROCE")),
                new EditionsEvenementV2.Evenement(FormeLigne.Texte(r, "EVNPR_CODE_EVE_PRO"), FormeLigne.Texte(r, "EVNPR_NUMERO_SOURCE"), FormeLigne.DateDe(r, "EVNPR_DATE"),
                    r["EVNPR_NUM_ORDRE"] is DBNull ? null : Convert.ToInt16(r["EVNPR_NUM_ORDRE"], CultureInfo.InvariantCulture), r["Piece"] is true));
    }

    /// <summary>Les reglages de la nature (NATURE_DILIGENCE_PARAM, processus ISURV, CritereMetier, sans numero) : ceux des injonctions.</summary>
    private static async Task<Dictionary<string, string>> ReglagesNatureAsync(GesteEnCours geste, string nature, CancellationToken ct)
    {
        var valeurs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.NATURE_DILIGENCE_PARAM')", ct) is DBNull or null) return valeurs;
        await using var r = await geste.LireAsync("""
            SELECT NADIP_CODE_PARAM, NADIP_VALEUR_PARAM FROM v2.NATURE_DILIGENCE_PARAM
            WHERE NADIP_NATURE_DILIGENCE = @n AND NADIP_CODE_PROCESSUS = 'ISURV' AND NADIP_NUM_ORDRE IS NULL AND NADIP_TYPE_PARAM = 'CritereMetier'
            ORDER BY NADIP_ID_NADIP
            """, ct, new SqlParameter("@n", nature));
        while (await r.ReadAsync(ct)) valeurs.TryAdd(FormeLigne.Texte(r, "NADIP_CODE_PARAM"), FormeLigne.Texte(r, "NADIP_VALEUR_PARAM").Trim());
        return valeurs;
    }

    /// <summary>La file des editions de la regularisation (ETP_EXERCICES.cs:346-349) : le parametre FileImpression « Depot » de la nature
    /// SDCA, COMMANDERCS sans lui.</summary>
    private static async Task<string> FileAsync(GesteEnCours geste, string nature, CancellationToken ct)
    {
        if (await RelancesRsurv.Scalaire(geste, "SELECT OBJECT_ID(N'v2.NATURE_DILIGENCE_PARAM')", ct) is DBNull or null) return "COMMANDERCS";
        return await RelancesRsurv.Scalaire(geste, """
            SELECT TOP (1) NADIP_VALEUR_PARAM FROM v2.NATURE_DILIGENCE_PARAM
            WHERE NADIP_NATURE_DILIGENCE = @n AND NADIP_CODE_PROCESSUS = 'Depot' AND NADIP_CODE_PARAM = 'FileImpression' ORDER BY NADIP_ID_NADIP
            """, ct, new SqlParameter("@n", nature == "SDBE" ? "SDBE" : "SDCA")) is string f && f.Trim().Length > 0 ? f.Trim() : "COMMANDERCS";
    }

    private static async Task<bool> ExisteAsync(GesteEnCours geste, string sql, int idInstance, string code, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(sql, ct, new SqlParameter("@i", idInstance), new SqlParameter("@c", code));
        return await r.ReadAsync(ct);
    }
}
