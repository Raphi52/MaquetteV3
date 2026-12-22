using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Impression;

/// <summary>
/// SED-005 -- REGROUPER LES IMPRESSIONS PAR LOT, SUIVRE UN LOT ET LE RELANCER (lot 13 du plan-78e3a1ea). L'ecran « Relancer un lot » de RIG v2
/// (PROC_RELANCELOT, retire du menu le 03/12/2026, ses regles reprises ici) : les lots du greffe, leurs groupes d'impression et leur phase, les
/// erreurs, et la relance d'un groupe.
///
/// SOURCES (ancien RIG) :
///   - LES LOTS ET LEURS GROUPES : Lot.GetListeLot (RigMetier\Edition\Lot.cs:93-105, tous les lots par nom) ; GroupeImpression.GetGroupeImpression
///     (nomLot, AFFICHAGE.TOP5, ...) (:233-300) : les groupes non emis du lot, puis les cinq derniers emis (« TOP 5 ... WHERE PHASE='E' order by
///     GPIMP_DATE_FIN desc »), du plus recent au plus ancien, avec leur nombre d'editions ; un groupe sans lot est au lot direct
///     (Lot.NbLotsEnErreur, :152-159 : ISNULL(GPIMP_NOM_LOT, lot direct)). La phase en mots : GroupeImpression.Phase (:216-231).
///   - LES ERREURS : GroupeImpression.NombreGroupesEnErreur (:466-470, phases EZ, PZ, IZ) -- le bouton « N erreurs » de FORM_RELANCELOT.
///   - RELANCER : OPE_EDITGRP._basculerEtatP (:168-207). « Imprimer » (IMPRIMER) et « Tout réimprimer » (IMPRIMER_AUTRE) ne s'offrent que sur un
///     groupe emis (E) ou en erreur d'impression (PZ) (_enabledButtons, :127-139) ; « Tout réimprimer » repasse toutes les editions du groupe
///     pretes a imprimer (P) ; le groupe repasse P ; « Imprimer » relance les editions manquantes (RelancerEditionsManquantes, :219-237 : le
///     lanceur EditionLot2ImpressionGroupe). La V3 les imprime aussitot (ImprimeurGroupes). Trace de RIG v2 : une Demande « Impression groupe X » /
///     « Impression partielle groupe X » (FORM_RELANCELOT.TraceAction, :62-74), remplacee par le journal des gestes.
/// ECARTS NOMMES : un groupe « Prêt à l'émission » (P) -- clos par « Éditions différées », il attend le service d'impression de RIG v2 -- s'imprime
/// aussi par « Imprimer » (la V3 n'a pas de service qui scrute) ; « Réinitialiser l'état du groupe (I) » n'est pas repris (le bouton de RIG v2 ne
/// s'active jamais : il attend une phase IZ qu'un groupe n'a pas, son TODO :131-133).
/// </summary>
internal static class LotsEtGroupes
{
    /// <summary>Les libelles des gestes (les boutons de RIG v2, OPE_EDITGRP.cs:52-56).</summary>
    internal const string GesteImprimer = "Imprimer", GesteToutReimprimer = "Tout réimprimer";

    /// <summary>Les phases d'un groupe en erreur (GroupeImpression.NombreGroupesEnErreur).</summary>
    private static readonly string[] PhasesErreur = ["EZ", "PZ", "IZ"];

    /// <summary>Les phases ou un groupe se relance : emis, en erreur d'impression (lstImpressionOk) et, en V3, pret (ecart nomme).</summary>
    internal static readonly string[] PhasesRelancables = [PhasesImpression.Emis, PhasesImpression.Erreur, PhasesImpression.Pret];

    /// <summary>Au plus autant de travaux recents lus.</summary>
    internal const int Travaux = 30;

    // ------------------------------------------------------------------ lecture

    internal static async Task<LotsImpression> LireAsync(SqlConnection cn, string codeGreffe, CancellationToken ct)
    {
        var lots = new List<(string Nom, bool Direct, bool Actif, string Imprimante)>();
        await using (var cmd = new SqlCommand("""
            SELECT LOT_NOM, CONVERT(bit, ISNULL(LOT_DIRECT, 0)), CONVERT(bit, ISNULL(LOT_ACTIF, 0)), ISNULL(LOT_NOM_IMPRIMANTE, '') FROM v2.LOT ORDER BY LOT_NOM
            """, cn))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) lots.Add((r.GetString(0).Trim(), r.GetBoolean(1), r.GetBoolean(2), r.GetString(3).Trim()));
        var direct = lots.FirstOrDefault(l => l.Direct).Nom ?? "";

        var groupes = new List<GroupeImpressionLu>();
        await using (var cmd = new SqlCommand($"""
            WITH g AS (
                SELECT GPIMP_NUM_GROUPE, ISNULL(GPIMP_NOM_LOT, @direct) AS Lot, ISNULL(GPIMP_NOM_IMPRIMANTE, '') AS Imprimante,
                       ISNULL(GPIMP_PHASE_TRAITEMENT, '') AS Phase, GPIMP_DATE_DEBUT, GPIMP_DATE_FIN,
                       ROW_NUMBER() OVER (PARTITION BY ISNULL(GPIMP_NOM_LOT, @direct), CASE WHEN GPIMP_PHASE_TRAITEMENT = 'E' THEN 1 ELSE 0 END
                                          ORDER BY GPIMP_DATE_FIN DESC, GPIMP_DATE_DEBUT DESC) AS Rang
                FROM v2.GROUPE_IMPRESSION)
            SELECT g.GPIMP_NUM_GROUPE, g.Lot, g.Imprimante, g.Phase, g.GPIMP_DATE_DEBUT, g.GPIMP_DATE_FIN,
                   (SELECT COUNT(*) FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_NUM_GROUPE = g.GPIMP_NUM_GROUPE) AS Editions,
                   (SELECT COUNT(*) FROM v2.DEMANDE_EDITION AS e WHERE e.DMNED_NUM_GROUPE = g.GPIMP_NUM_GROUPE AND e.DMNED_PHASE_TRAITEMENT = 'E') AS Imprimees,
                   (SELECT TOP (1) t.TRVIMPR_RAISON_ECHEC FROM commun.TRAVAIL_IMPRESSION AS t
                    WHERE t.TRVIMPR_CODE_GREFFE = @greffe AND t.TRVIMPR_DESCRIPTION_LOT LIKE {LikeGroupe} ORDER BY t.TRVIMPR_ID DESC) AS Motif
            FROM g WHERE g.Phase <> 'E' OR g.Rang <= 5
            ORDER BY g.Lot, g.GPIMP_DATE_DEBUT DESC
            """, cn))
        {
            cmd.Parameters.AddWithValue("@direct", direct);
            cmd.Parameters.AddWithValue("@greffe", codeGreffe);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var phase = r.GetString(3).Trim().ToUpperInvariant();
                groupes.Add(new GroupeImpressionLu(r.GetString(0).Trim(), r.GetString(1).Trim(), r.GetString(2).Trim(), phase, PhasesImpression.Libelle(phase),
                                                   r.IsDBNull(4) ? null : r.GetDateTime(4), r.IsDBNull(5) ? null : r.GetDateTime(5), r.GetInt32(6), r.GetInt32(7),
                                                   PhasesRelancables.Contains(phase), phase == PhasesImpression.Emis || r.IsDBNull(8) ? null : r.GetString(8)));
            }
        }
        var parLot = groupes.GroupBy(g => g.Lot, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        var lus = lots.Select(l => parLot.TryGetValue(l.Nom, out var gs)
                                  ? new LotImpressionLu(l.Nom, l.Direct, l.Actif, l.Imprimante, gs.Count(g => PhasesErreur.Contains(g.Phase)), gs)
                                  : new LotImpressionLu(l.Nom, l.Direct, l.Actif, l.Imprimante, 0, [])).ToList();
        // Un groupe d'un lot que v2.LOT ne porte plus reste visible (sous son nom) : sinon son erreur serait tue.
        lus.AddRange(parLot.Where(p => !lots.Any(l => l.Nom.Equals(p.Key, StringComparison.OrdinalIgnoreCase)))
                           .Select(p => new LotImpressionLu(p.Key, false, false, "", p.Value.Count(g => PhasesErreur.Contains(g.Phase)), p.Value)));
        int erreurs;
        await using (var cmd = new SqlCommand("SELECT COUNT(*) FROM v2.GROUPE_IMPRESSION WHERE GPIMP_PHASE_TRAITEMENT IN ('EZ', 'PZ', 'IZ')", cn))
            erreurs = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
        return new LotsImpression([.. lus], erreurs, [.. await TravauxAsync(cn, codeGreffe, ct)]);
    }

    /// <summary>Le LIKE qui relit le groupe d'un travail de la V3 dans sa description (ImprimeurGroupes.Description).</summary>
    private const string LikeGroupe = "'%<Groupe>' + g.GPIMP_NUM_GROUPE + '</Groupe>%'";

    /// <summary>Les derniers travaux d'impression du greffe (commun.TRAVAIL_IMPRESSION), les plus recents d'abord.</summary>
    private static async Task<List<TravailImpressionLu>> TravauxAsync(SqlConnection cn, string codeGreffe, CancellationToken ct)
    {
        var travaux = new List<TravailImpressionLu>();
        await using var cmd = new SqlCommand("""
            SELECT TOP (@n) TRVIMPR_ID, ISNULL(TRVIMPR_TITRE, ''), TRVIMPR_NOM_IMPRIMANTE, TRVIMPR_DATE_SOUMISSION, TRVIMPR_DATE_FIN, TRVIMPR_STATUS,
                   TRVIMPR_NB_FICHIERS, TRVIMPR_NB_PAGES, TRVIMPR_RAISON_ECHEC, ISNULL(TRVIMPR_UTILISATEUR, ''), TRVIMPR_DESCRIPTION_LOT
            FROM commun.TRAVAIL_IMPRESSION WHERE TRVIMPR_CODE_GREFFE = @g ORDER BY TRVIMPR_ID DESC
            """, cn);
        cmd.Parameters.AddWithValue("@n", Travaux);
        cmd.Parameters.AddWithValue("@g", codeGreffe);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            travaux.Add(new TravailImpressionLu(r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2).Trim(), r.GetDateTime(3), r.IsDBNull(4) ? null : r.GetDateTime(4),
                                                r.GetString(5).Trim(), r.GetInt32(6), r.GetInt32(7), r.IsDBNull(8) ? null : r.GetString(8),
                                                r.GetString(9).Trim(), ImprimeurGroupes.SortieDe(r.IsDBNull(10) ? null : r.GetString(10))));
        return travaux;
    }

    // ------------------------------------------------------------------ relancer

    /// <summary>« Imprimer » ou « Tout réimprimer » le groupe de <paramref name="demande"/> : il repasse P et repart aussitot sur son imprimante.</summary>
    internal static async Task<IssueGeste> RelancerAsync(GesteEnCours geste, string codeGreffe, RelanceLot demande, ImprimeurGroupes.Contexte contexte,
                                                         CancellationToken ct)
    {
        var numero = (demande.Groupe ?? "").Trim();
        if (numero.Length == 0) return IssueGeste.Refuser("Choisissez le groupe à relancer : rien n'est imprimé.");
        string lot, phase;
        await using (var r = await geste.LireAsync("""
            SELECT ISNULL(GPIMP_NOM_LOT, ''), ISNULL(GPIMP_PHASE_TRAITEMENT, '') FROM v2.GROUPE_IMPRESSION WITH (UPDLOCK, ROWLOCK) WHERE GPIMP_NUM_GROUPE = @g
            """, ct, new SqlParameter("@g", numero)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser($"Groupe d'impression introuvable dans le greffe ({numero}) : rien n'est imprimé.");
            (lot, phase) = (r.GetString(0).Trim(), r.GetString(1).Trim().ToUpperInvariant());
        }
        var nomLot = lot.Length > 0 ? lot : "direct";
        if (!PhasesRelancables.Contains(phase))
            return IssueGeste.Refuser(phase switch
            {
                PhasesImpression.Initial => $"Le groupe du lot {nomLot} est « Initial » : la file est encore ouverte, elle se clôture et s'imprime depuis « Files ».",
                PhasesImpression.EnCours => $"Le groupe du lot {nomLot} est « En cours d'émission » : il ne se relance pas pendant son impression.",
                _ => $"Le groupe du lot {nomLot} est « {PhasesImpression.Libelle(phase)} » ({phase}) : seul un groupe émis, en erreur ou prêt se relance.",
            });

        // « Imprimer » relance les editions MANQUANTES (RelancerEditionsManquantes) : sans aucune, rien ne partirait -- la V3 le dit au lieu de
        // passer le groupe en erreur (refus ajoute, nomme ; RIG v2 enverrait une demande au lanceur qui ne trouverait rien).
        if (!demande.ToutReimprimer)
        {
            await using var r = await geste.LireAsync("""
                SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_NUM_GROUPE = @g AND DMNED_IMPRESSION = 1 AND ISNULL(DMNED_PHASE_TRAITEMENT, '') <> 'E'
                """, ct, new SqlParameter("@g", numero));
            if (await r.ReadAsync(ct) && r.GetInt32(0) == 0)
                return IssueGeste.Refuser($"Tous les documents du groupe du lot {nomLot} sont déjà imprimés : choisissez « {GesteToutReimprimer} » pour les renvoyer.");
        }

        var traces = new List<TraceGeste>();
        if (demande.ToutReimprimer)
        {
            // « Tout réimprimer » (:183-189) : toutes les editions du groupe pretes a imprimer.
            var repassees = await geste.EcrireAsync("""
                UPDATE v2.DEMANDE_EDITION SET DMNED_PHASE_TRAITEMENT = 'P' WHERE DMNED_NUM_GROUPE = @g AND DMNED_IMPRESSION = 1
                """, ct, new SqlParameter("@g", numero));
            traces.Add(new TraceGeste("demande", ImprimeurGroupes.Borne($"Impression groupe {numero}", 120), numero, "a modifie",
                                      new { Phase = PhasesImpression.Libelle(phase) }, new { Phase = PhasesImpression.Libelle(PhasesImpression.Pret), Editions = repassees }));
        }
        else
            traces.Add(new TraceGeste("demande", ImprimeurGroupes.Borne($"Impression partielle groupe {numero}", 120), numero, "a modifie",
                                      new { Phase = PhasesImpression.Libelle(phase) }, new { Phase = PhasesImpression.Libelle(PhasesImpression.Pret) }));
        await geste.EcrireAsync("UPDATE v2.GROUPE_IMPRESSION SET GPIMP_PHASE_TRAITEMENT = 'P' WHERE GPIMP_NUM_GROUPE = @g", ct, new SqlParameter("@g", numero));

        var envoi = await ImprimeurGroupes.ImprimerAsync(geste, codeGreffe, numero, demande.ToutReimprimer, contexte, ct);
        var sujet = $"Lot {nomLot} relancé ({(demande.ToutReimprimer ? GesteToutReimprimer : GesteImprimer).ToLowerInvariant()})";
        return FilesDifferees.Issue(sujet, sujet, traces, numero, envoi, contexte.Imprimante.Nature);
    }
}
