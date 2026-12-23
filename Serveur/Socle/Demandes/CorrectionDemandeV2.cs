using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Demandes;

/// <summary>
/// CE QUE « Modifier une demande » (MDEMANDE) ET « Modification d'une demande » (XDEMANDE, la correction) ECRIVENT AUTOUR DE LA DEMANDE CORRIGEE,
/// et les etats que XDEMANDE permet (lot 4 du plan-9ec7f16d, 23/12/2026 ; la correction elle-meme : GestesDemande.CorrigerAsync).
///
/// SOURCES (D:\RigApplication\Source, et les processus lus dans RIG_DEV : MODELE_PROCESSUS 1223 et 1509) :
///   - LA TRACE : chaque passage du processus est lui-meme une demande, creee puis validee par le moteur, qui nomme la demande corrigee
///     (ULT_DEMDEM « Met num dem dans nom dem » : DMND_NOM = son numero ; DMND_ID_AUTRE = son identifiant). Relevees dans RIG_DEV, validees en 2026 :
///     MDEMANDE D2630100040 (« D2620100029 ») et D2630100034, XDEMANDE D2619400066 (« D2618800065 ») et D2618800159 -- etat V, FOCUS 1,
///     ARRIVEE_SAISIE 0, EDITION 0, une affaire, une arrivee, la categorie du processus, une seule ligne au rapport general, close a V ;
///   - L'ACTION RCS suit la demande : ULT_0CTGR.cls (les operations ACTION_RCS de M_DMD ne jouent que pour une immatriculation, une modification, une
///     radiation, un depot d'actes ou de comptes ; PASSAGE_CFE pour les trois premieres), ULT_5NUM_RA1.cls (un numero d'arrivee si elle n'en a pas),
///     ULT_RST_ACTRC1.cls (ETAT_ACTION 2 a la validation), 5RECUP (le processus de l'action = celui de la demande) ; le passage CFE d'une demande
///     qui porte un numero de liaison (CFE = sa premiere lettre, ULT_0CH_DMND.cls ; etat 0, date du jour, pas direct : passage 568551 de D2608300551).
///     XDEMANDE ne touche que le processus de l'action, s'il etait celui de la demande (ULT_9CDPROCACT.cs) ;
///   - LES ETATS de XDEMANDE : ULT_CTRETADMD.cls (SQLEtatDemande, cas « X ») puis ULT_CTR_ETADMN.cs, qui le remplace pour une reclamation (tout
///     sauf supprimee et validee) et pour une demande de l'INPI (son etat s'il est final, sinon « Qualifiee » seulement) ; l'etat actuel se garde
///     toujours ; « supprimee » est refusee a une demande qui en a d'autres liees (ULT_0V_ET_DMD.cls).
/// </summary>
internal static class CorrectionDemandeV2
{
    /// <summary>Les etats qu'une demande de l'etat <paramref name="initial"/> peut prendre par « Corriger » (XDEMANDE), l'actuel compris.</summary>
    /// <param name="liee">Une facture ou une formalite dematerialisee (booFacture Or booDemat).</param>
    /// <param name="tous">Les etats utilisables en saisie (ETAT_DEMANDE.R_ETATDEMAND_UTILISABLE_SAISIE).</param>
    internal static IReadOnlyList<string> EtatsPermis(string initial, bool liee, bool inpi, IEnumerable<string> tous)
    {
        IEnumerable<string> permis = initial switch
        {
            _ when inpi => initial is "V" or "X" or "T" ? [] : ["Q"],
            "N" => tous.Where(e => e is not ("X" or "V")),
            "R" => ["V"],
            "T" or "O" => [],
            "Q" or "A" => liee ? [] : ["T"],
            _ => liee ? ["T"] : tous,
        };
        return [initial, .. permis.Where(e => e != initial).Distinct()];
    }

    /// <summary>Ce qui borne les etats d'une demande a la correction : une facture ou une formalite dematerialisee, et l'INPI (Demat.IsInpi :
    /// l'emetteur « J0001 » d'une liasse ou d'un depot d'actes, « INPI » d'un depot de comptes).</summary>
    internal static async Task<(bool Liee, bool Inpi)> LiensAsync(SqlConnection cn, SqlTransaction? tx, DemandeLue d, CancellationToken ct)
    {
        async Task<bool> Existe(string table, string[] colonnes, string condition)
        {
            if (!(await LectureDemande.ColonnesAsync(cn, tx, table, ct)).IsSupersetOf(colonnes)) return false;
            await using var cmd = new SqlCommand($"SELECT CASE WHEN EXISTS (SELECT 1 FROM {table} WHERE {condition}) THEN 1 ELSE 0 END", cn, tx);
            cmd.Parameters.AddWithValue("@id", d.Id);
            cmd.Parameters.AddWithValue("@numero", d.Numero);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1;
        }
        // ExisteFacture et ExisteDemat (ULT_CTRETADMD.cls) : la facture au numero de la demande, la liasse CFE par la demande ou par ses pieces.
        var liee = await Existe("v2.FACTURE", ["FACTU_NUM_DEMANDE"], "FACTU_NUM_DEMANDE = @numero")
                   || await Existe("v2.DEMAT_LIASSE_CFE", ["DMTLCF_ORIGINE", "DMTLCF_ID_DMND", "DMTLCF_ID_DMND_PJ"],
                                   "(DMTLCF_ORIGINE <> 'ARRIVEE' AND DMTLCF_ID_DMND = @id) OR DMTLCF_ID_DMND_PJ = @id");
        var inpi = await Existe("v2.DEMAT_LIASSE_CFE", ["DMTLCF_CODE_EMETTEUR", "DMTLCF_ID_DMND"], "DMTLCF_CODE_EMETTEUR = 'J0001' AND DMTLCF_ID_DMND = @id")
                   || await Existe("v2.DEMAT_DAS", ["DMTDAS_CODE_EMETTEUR", "DMTDAS_ID_DMND"], "DMTDAS_CODE_EMETTEUR = 'J0001' AND DMTDAS_ID_DMND = @id")
                   || await Existe("v2.DEMAT_DCA", ["DMTDCA_DEPOT_EMETTEUR", "DMTDCA_ID_DMND"], "DMTDCA_DEPOT_EMETTEUR = 'INPI' AND DMTDCA_ID_DMND = @id");
        return (liee, inpi);
    }

    /// <summary>Vrai si une autre demande est liee a celle-ci (DMND_ID_DMND_MERE) : elle ne se supprime pas (ULT_0V_ET_DMD.cls).</summary>
    internal static async Task<bool> MereAsync(SqlConnection cn, SqlTransaction tx, int id, CancellationToken ct)
    {
        if (!(await LectureDemande.ColonnesAsync(cn, tx, "v2.DEMANDE", ct)).Contains("DMND_ID_DMND_MERE")) return false;
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_ID_DMND_MERE = @id", cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>La demande que le passage laisse (voir l'en-tete, LA TRACE), nommee du numero de la demande corrigee ; son numero, ou le refus de la
    /// numerotation.</summary>
    internal static async Task<(string? Numero, string? Refus)> TracerAsync(GesteEnCours geste, string processus, DemandeLue d, CancellationToken ct)
    {
        var (trace, refus) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, processus, "V", ct);
        if (trace is null) return (null, refus);
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = @corrigee, DMND_ID_AUTRE = @id, DMND_FOCUS = 1, DMND_ARRIVEE_SAISIE = 0, DMND_EDITION = 0,
                                  DMND_NOM_UTILISATEUR = @poste, DMND_DATE_VALIDATION = @maintenant, DMND_DATE_MODIFICATION = @maintenant
            WHERE DMND_ID_DMND = @trace
            """, ct, new SqlParameter("@corrigee", d.Numero), new SqlParameter("@id", d.Id), new SqlParameter("@poste", geste.Agent.AuteurV2),
            new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@trace", trace.Id));
        return (trace.Numero, null);
    }

    /// <summary>Le dossier du registre que le numero affecte designe (1DMD_RCS : DMND_ID_DSRCS suit DMND_NUM_INDICATIF) ; aucun dossier de ce
    /// numero : la demande n'en porte plus. Un traitement hors du registre garde le sien.</summary>
    internal static async Task RattacherDossierAsync(GesteEnCours geste, int id, string processus, string dossier, CancellationToken ct)
    {
        if (await ActiviteAsync(geste, processus, ct) is not { Domaine: "RCS" }) return;
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_ID_DSRCS = (SELECT TOP (1) Id FROM rcs.Dossier WHERE Genre = 'Rcs' AND NumeroGestion = @gestion ORDER BY Id) WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@gestion", dossier.Replace(" ", "", StringComparison.Ordinal)), new SqlParameter("@id", id));
    }

    /// <summary>L'action RCS et le passage CFE d'une demande du registre que « Modifier » enregistre (voir l'en-tete, L'ACTION RCS) ; le refus de la
    /// numerotation, ou null.</summary>
    internal static async Task<string?> SuivreActionAsync(GesteEnCours geste, DemandeLue d, string processus, string liaison, CancellationToken ct)
    {
        var activite = (await ActiviteAsync(geste, processus, ct))?.Activite;
        var formalite = activite is "IMMAT" or "MODIF" or "RADIA";
        if (!formalite && activite is not ("DACT" or "DCAT")) return null;
        int? idAction = null, idDossier = null, idPassage = null;
        await using (var r = await geste.LireAsync("""
            SELECT d.DMND_ID_ACTRC, d.DMND_ID_DSRCS, a.IdPassageCfe FROM v2.DEMANDE AS d LEFT JOIN rcs.Action AS a ON a.Id = d.DMND_ID_ACTRC WHERE d.DMND_ID_DMND = @id
            """, ct, new SqlParameter("@id", d.Id)))
            if (await r.ReadAsync(ct)) (idAction, idDossier, idPassage) = (r["DMND_ID_ACTRC"] as int?, r["DMND_ID_DSRCS"] as int?, r["IdPassageCfe"] as int?);
        if (idAction is null)
        {
            var arrivee = d.Creation?.Date ?? geste.Maintenant.Date;
            var (numero, refus) = await CreationV2.NumeroAsync(geste, "RA1", arrivee.Year, ct);
            if (numero is null) return refus;
            idAction = await geste.InsererAsync("rcs.Action", "Id", new Dictionary<string, object?>
            {
                ["IdDossier"] = idDossier, ["NumeroArrivee"] = numero, ["DateArrivee"] = arrivee, ["CodeProcessus"] = processus, ["EtatAction"] = "2",
            }, ct);
            await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_ACTRC = @a WHERE DMND_ID_DMND = @id", ct,
                new SqlParameter("@a", idAction), new SqlParameter("@id", d.Id));
        }
        else
            await geste.EcrireAsync("UPDATE rcs.Action SET CodeProcessus = @p, EtatAction = '2' WHERE Id = @a", ct,
                new SqlParameter("@p", processus), new SqlParameter("@a", idAction));
        if (formalite && liaison.Length > 0 && idPassage is null)
        {
            var passage = await geste.InsererAsync("v2.PASSAGE_CFE", "PSSGC_ID_PSSCF", new Dictionary<string, object?>
            {
                ["PSSGC_CFE"] = liaison[..1], ["PSSGC_NUM_LIAISON"] = liaison, ["PSSGC_DATE_CFE"] = geste.Maintenant.Date, ["PSSGC_ETAT_CFE"] = "0",
                ["PSSGC_DIRECT"] = false, ["PSSGC_RM"] = false, ["PSSGC_CCI"] = false, ["PSSGC_CA"] = false, ["PSSGC_EMISSION_EDI"] = false,
                ["PSSGC_IS_DEMAT"] = false,
            }, ct);
            await geste.EcrireAsync("UPDATE rcs.Action SET IdPassageCfe = @c WHERE Id = @a", ct, new SqlParameter("@c", passage), new SqlParameter("@a", idAction));
        }
        return null;
    }

    /// <summary>XDEMANDE : l'action de la demande prend son nouveau traitement, si elle portait l'ancien (ULT_9CDPROCACT.cs).</summary>
    internal static Task ProcessusActionAsync(GesteEnCours geste, int id, string ancien, string nouveau, CancellationToken ct)
        => geste.EcrireAsync("""
            UPDATE rcs.Action SET CodeProcessus = @nouveau
            WHERE Id = (SELECT DMND_ID_ACTRC FROM v2.DEMANDE WHERE DMND_ID_DMND = @id) AND CodeProcessus = @ancien
            """, ct, new SqlParameter("@nouveau", nouveau), new SqlParameter("@ancien", ancien), new SqlParameter("@id", id));

    /// <summary>L'activite et le domaine du traitement (CATEGORIE.CTGR_ID_CTGR_ACTIVITE et _DOMAINE, dans rec.TypeDemande) ; null s'il n'a pas de categorie.</summary>
    private static async Task<(string Activite, string Domaine)?> ActiviteAsync(GesteEnCours geste, string processus, CancellationToken ct)
    {
        if (!(await LectureDemande.ColonnesAsync(geste.Base, geste.Transaction, "rec.TypeDemande", ct)).IsSupersetOf(["IdActivite", "IdDomaine"])) return null;
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) ISNULL(RTRIM(a.Reference), ''), ISNULL(RTRIM(d.Reference), '')
            FROM rec.TypeDemande AS t LEFT JOIN rec.TypeDemande AS a ON a.Id = t.IdActivite LEFT JOIN rec.TypeDemande AS d ON d.Id = t.IdDomaine
            WHERE t.Reference = @p ORDER BY t.Id
            """, ct, new SqlParameter("@p", processus));
        return await r.ReadAsync(ct) ? (r.GetString(0).ToUpperInvariant(), r.GetString(1).ToUpperInvariant()) : null;
    }
}
