using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES RETOURS LA POSTE DES LRAR PREMIUM (lot 5 du plan-e9308773, 19/12/2026 ; docs\reconstruction\couverture-v2\traitements.md,
// lignes EdiPlieuse et « LRAR électroniques »).
//
// La V2 : le centre d'impression d'Amitel met les plis recommandes sous enveloppe (IMP_ENVELOPPE de COMMUN_RIG) ; La Poste
// renvoie leurs statuts dans COMMUN_RIG.SUIVI_ENVELOPPE. L'automate EDI les porte dans la base du greffe en deux temps (EDI
// « POSTE_STATUTS ») :
//   - le TRI (Edi\DLL\EdiMetier\EdiPlieuse\CmdPlieuseRetourLaPosteEdiSortant.cs) : un FLUX_ENTRANT par statut nouveau
//     (SVE_IS_NEW = 1) d'une enveloppe du greffe -- lettres simples ecartees (TraiterStatutsLettreSimple, :99-128), enveloppes
//     supprimees ecartees sauf statut de suppression (:57-62), statuts de suppression ignores (:216), filtre des codes conserves
//     CODE_STATUT_CONSERVE_LA_POSTE_RIG (:29-35, :248-251) ; « extrait » (1) si la lettre LRAR_INFOS de l'enveloppe a un numero,
//     sinon erreur (7) « Le LRAR avec l'id suivi enveloppe … est introuvable dans le greffe … » (:276-284) ;
//   - l'INTEGRATION (CmdPlieuseRetourLaPosteEdiEntrant.cs:58-198) : pour chaque flux extrait, la date et le type de reception
//     sur LRAR_INFOS (apres DELAI_VALIDATION_48_H_LRAR_PREMIUM heures sans statut posterieur), le mode de traitement (« SURV »
//     si une diligence RCS est rattachee, LrarInfo.cs:202-255 et :326-338), le timbre et le pli CIP, une ligne LRAR_DEMAT par
//     statut (sans doublon, LrarDemat.cs:122-127), puis l'etat du flux.
// La V3 refait les deux temps pour la base V3 du greffe, flux en edi.FluxEntrant (EDI-068, lot 8) ; elle LIT le centre
// d'impression (Echanges:Lrar:BasePlieuse, connexion en lecture seule) et n'y ecrit JAMAIS, ni dans la base EDI : elle ne peut
// donc pas marquer SVE_IS_NEW. Sa memoire des statuts deja vus est edi.FluxEntrant (RigId = SVE_ID_SUIVI_ENVELOPPE) : elle prend
// les statuts du greffe enregistres depuis Echanges:Lrar:Depuis qui n'y sont pas encore. Relire un statut que la V2 a deja
// integre ne change rien (date deja posee, doublon LRAR_DEMAT) : la bascule ne perd ni ne double aucun statut.
//
// Ecarts nommes (tests\EchangesCheck\Lrar.cs les verifie comme tels) :
//   - le REMBOURSEMENT La Poste (AMIREC_LR_PLI_A_REMBOURSER, Entrant :180-184) : la V2 ecrit REMBOURSEMENT_ENVELOPPE dans
//     COMMUN_RIG ; la V3 n'y ecrit pas (centre d'impression, hors base du greffe) -- compte au bilan ;
//   - le RENVOI AUTOMATIQUE d'un pli perdu de surveillance (LrarInfo.RenvoyerPliPerdu, FT 926) : jamais produit dans RIG_DEV
//     (aucun LRARI_NUM_LRAR_RENVOYE) ; la V3 integre le statut et ecrit un avertissement au journal pour le renvoi a la main ;
//   - les gardes d'environnement de la V2 (« Greffe GAGI » / « Greffe prod, interdit ici », Entrant :66-74) : la V3 ne traite que
//     les greffes de son catalogue nommes dans Echanges:Lrar:Greffes ;
//   - le XML du flux (FLUENT_FLUX, Sortant :261) n'est pas ecrit : l'integration ne le lit jamais (Entrant :78-80) ;
//   - le tri V2 s'arrete au premier statut ecarte par le filtre des codes d'une enveloppe et reprend au passage suivant (Sortant
//     :248-251 « return true ») ; la V3 traite tous les statuts du passage : meme resultat, en un passage au lieu de plusieurs ;
//   - les preuves de depot et AR numeriques (EDI POSTE_PREUVE_DEPOT, CmdPlieuseRetourLaPostePreuveDepotEtAREntrant.cs) : autre
//     code, pas repris ici.
// ============================================================

/// <summary>Ce qu'un passage a fait pour un greffe.</summary>
public sealed record BilanRetoursLrar(int Lus, int Extraits, int LrarIntrouvables, int Integres, int EnAttente, int EnErreur, int RemboursementsNonRepris,
                                      IReadOnlyList<string> Erreurs, IReadOnlyList<string> PlisPerdusDeSurveillance);

/// <summary>Les regles des retours La Poste, sans planification : le tri (<see cref="ExtraireAsync"/>) et l'integration (<see cref="IntegrerAsync"/>).</summary>
public static class RetoursLrar
{
    /// <summary>L'EDI entrant de la V2 (EDI_ENTRANT « POSTE_STATUTS »).</summary>
    public const string CodeEdi = "POSTE_STATUTS";

    public const string ParametreDelai = "DELAI_VALIDATION_48_H_LRAR_PREMIUM";
    public const string ParametreIgnorer = "IGNORER_STATUT_LRAR_PREMIUM";
    public const string ParametreCodesConserves = "CODE_STATUT_CONSERVE_LA_POSTE_RIG";
    public const string StatutRemboursement = "AMIREC_LR_PLI_A_REMBOURSER";

    /// <summary>
    /// Le message de la V2 quand le statut du flux n'existe plus : l'Entrant lit SVE_IENV_ID_IMP_ENVELOPPE d'un statut null (:87),
    /// l'exception NullReferenceException de .NET Framework en francais, ecrite telle quelle sur le flux (:194-196).
    /// </summary>
    public const string MessageReferenceNulle = "La référence d'objet n'est pas définie à une instance d'un objet.";

    public const int TaillePageParDefaut = 1000;


    private sealed record Statut(int Id, int? IdEnveloppe, DateTime? DateDepot, string Code, DateTime DateChangement, string? Site, DateTime? DateEnregistrement);

    private sealed record Enveloppe(int Id, string? CodeGreffe, string? Timbre, string? PliCip);

    private sealed record Lettre(string Numero, DateTime? DateReception, string? TypeDate, int? IdEnveloppe, string? Timbre, string? PliCip, string? Mode, string? Renvoye);

    private sealed record FluxAIntegrer(int Id, int? RigId, string? Reference);

    private enum Issue { Integre, EnAttente, Erreur }

    /// <summary>Le tri et l'integration d'un passage, dans l'ordre de l'automate V2.</summary>
    public static async Task<BilanRetoursLrar> PasserAsync(SqlConnection plieuse, SqlConnection commune, SqlConnection baseGreffe, string greffe,
                                                           DateTime depuis, Func<DateTime> maintenant, CancellationToken ct, int taillePage = TaillePageParDefaut,
                                                           ILogger? log = null)
    {
        var (lus, extraits, introuvables) = await ExtraireAsync(plieuse, commune, baseGreffe, greffe, depuis, maintenant(), ct, taillePage);
        var i = await IntegrerAsync(plieuse, commune, baseGreffe, greffe, maintenant, ct, log);
        return new BilanRetoursLrar(lus, extraits, introuvables, i.Integres, i.EnAttente, i.EnErreur, i.RemboursementsNonRepris, i.Erreurs, i.PlisPerdus);
    }

    /// <summary>Ouvre le centre d'impression (COMMUN_RIG) en lecture seule.</summary>
    public static async Task<SqlConnection> OuvrirPlieuseAsync(string connexion, CancellationToken ct)
    {
        var cn = new SqlConnection(new SqlConnectionStringBuilder(connexion) { ApplicationIntent = ApplicationIntent.ReadOnly }.ConnectionString);
        try { await cn.OpenAsync(ct); }
        catch { await cn.DisposeAsync(); throw; }
        return cn;
    }

    // ------------------------------------------------------------------------------------------------------------------
    // Le tri (CmdPlieuseRetourLaPosteEdiSortant.ExtraireRig, :46-95, et _ExtraireRigPourAmitel, :165-299).

    /// <summary>
    /// Ecrit un flux « POSTE_STATUTS » par statut nouveau d'une enveloppe du greffe, enregistre depuis <paramref name="depuis"/>,
    /// lu par pages de <paramref name="taillePage"/> dans l'ordre des statuts. Rend les statuts lus, les flux extraits et les flux
    /// en erreur (lettre introuvable).
    /// </summary>
    public static async Task<(int Lus, int Extraits, int LrarIntrouvables)> ExtraireAsync(SqlConnection plieuse, SqlConnection commune, SqlConnection baseGreffe,
        string greffe, DateTime depuis, DateTime maintenant, CancellationToken ct, int taillePage = TaillePageParDefaut)
    {
        if (taillePage < 1) throw new ArgumentOutOfRangeException(nameof(taillePage), "Une page compte au moins un statut.");
        var conserves = await CodesConservesAsync(baseGreffe, ct);
        int lus = 0, extraits = 0, introuvables = 0, apres = 0;
        while (true)
        {
            var page = await PageStatutsAsync(plieuse, greffe, depuis, apres, taillePage, ct);
            lus += page.Count;
            var connus = page.Count == 0 ? [] : await StatutsConnusAsync(commune, page[0].Id, page[^1].Id, ct);
            foreach (var (id, code, enveloppe, numDemande, pliCip) in page)
            {
                apres = id;
                // Les statuts de suppression ne vont qu'aux sites GAGI (Sortant :216).
                if (code.ToUpperInvariant().Contains("SUPPRESSION", StringComparison.Ordinal)) continue;
                // Sortant :248-251 : sans le parametre, tout passe ; « * » aussi ; sinon le code doit etre DANS la valeur (Contains).
                if (conserves is not null && !conserves.Contains('*', StringComparison.Ordinal) && !conserves.Contains(code, StringComparison.Ordinal)) continue;
                if (!connus.Add(id)) continue;
                // GetReferenceEDI (ImpEnveloppe.cs:1084-1086) + numero de demande + pli CIP (Sortant :258).
                var reference = "E" + enveloppe.ToString("D10", CultureInfo.InvariantCulture) + " " + numDemande + " " + pliCip;
                var numero = await NumeroParEnveloppeAsync(baseGreffe, enveloppe, ct);
                var erreur = string.IsNullOrEmpty(numero)
                    ? "Le LRAR avec l'id suivi enveloppe " + id.ToString(CultureInfo.InvariantCulture) + " est introuvable dans le greffe " + greffe
                    : null;
                await AjouterFluxAsync(commune, greffe, erreur is null ? EtatsFluxEntrant.Extrait : EtatsFluxEntrant.ErreurIntegration, id, reference, erreur, maintenant, ct);
                if (erreur is null) extraits++; else introuvables++;
            }
            if (page.Count < taillePage) break;
        }
        return (lus, extraits, introuvables);
    }

    private static async Task<List<(int Id, string Code, int Enveloppe, string NumDemande, string PliCip)>> PageStatutsAsync(SqlConnection plieuse, string greffe,
        DateTime depuis, int apres, int taille, CancellationToken ct)
    {
        // Sortant :60-62 (enveloppes du greffe ; supprimees seulement pour un statut de suppression) et :99-102 (lettres simples
        // non supprimees ecartees : TraiterStatutsLettreSimple les marque traitees avant).
        await using var cmd = new SqlCommand("""
            SELECT TOP (@n) s.SVE_ID_SUIVI_ENVELOPPE, s.SVE_CODE_STATUT, e.IENV_ID_IMP_ENVELOPPE, e.IENV_NUM_DEMANDE, e.IENV_CIP_ID_PLI
            FROM dbo.SUIVI_ENVELOPPE AS s INNER JOIN dbo.IMP_ENVELOPPE AS e ON s.SVE_IENV_ID_IMP_ENVELOPPE = e.IENV_ID_IMP_ENVELOPPE
            WHERE e.IENV_CODEGREFFE = @g AND s.SVE_ID_SUIVI_ENVELOPPE > @apres AND s.SVE_DATE_HEURE_ENREGISTREMENT_AMITEL >= @depuis
              AND (e.IENV_DELETED = 0 OR s.SVE_CODE_STATUT = 'AMISUI_SUPPRESSION_PLI_STANDARD_CIP' OR s.SVE_CODE_STATUT = 'AMISUI_SUPPRESSION_PLI_LR_CIP')
              AND NOT (ISNULL(e.IENV_TYPE_TIMBRE, '') = '0' AND e.IENV_DELETED = 0)
            ORDER BY s.SVE_ID_SUIVI_ENVELOPPE;
            """, plieuse);
        cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.Int) { Value = taille });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.VarChar, 5) { Value = greffe });
        cmd.Parameters.Add(new SqlParameter("@apres", SqlDbType.Int) { Value = apres });
        cmd.Parameters.Add(new SqlParameter("@depuis", SqlDbType.DateTime) { Value = depuis });
        var page = new List<(int, string, int, string, string)>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            page.Add((r.GetInt32(0), Texte(r, 1) ?? "", r.GetInt32(2), Texte(r, 3) ?? "", Texte(r, 4) ?? ""));
        return page;
    }

    /// <summary>
    /// Les statuts de la page deja vus (la memoire de la V3 a la place de SVE_IS_NEW) : un flux POSTE_STATUTS de n'importe quel
    /// greffe -- SVE_IS_NEW est propre au statut, pas au greffe (une enveloppe passee a un autre greffe ne refait pas son statut).
    /// Index IX_FluxEntrant_Statut (EDI-065).
    /// </summary>
    private static async Task<HashSet<int>> StatutsConnusAsync(SqlConnection commune, int premier, int dernier, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT RigId FROM edi.FluxEntrant WHERE CodeEdi = @edi AND RigId BETWEEN @de AND @a;", commune);
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.VarChar, 20) { Value = CodeEdi });
        cmd.Parameters.Add(new SqlParameter("@de", SqlDbType.Int) { Value = premier });
        cmd.Parameters.Add(new SqlParameter("@a", SqlDbType.Int) { Value = dernier });
        var connus = new HashSet<int>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) connus.Add(r.GetInt32(0));
        return connus;
    }

    /// <summary>Le numero de la lettre de l'enveloppe (LrarInfo.GetLrarInfoByIdEnveloppe, LrarInfo.cs:78-83 : la premiere ligne), null sinon.</summary>
    private static async Task<string?> NumeroParEnveloppeAsync(SqlConnection baseGreffe, int enveloppe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) LRARI_NUM_LRAR FROM v2.LRAR_INFOS WHERE LRARI_ID_ENVELOPPE = @e ORDER BY LRARI_NUM_LRAR;", baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@e", SqlDbType.Int) { Value = enveloppe });
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    private static async Task AjouterFluxAsync(SqlConnection commune, string greffe, int etat, int rigId, string reference, string? erreur, DateTime creeLe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            INSERT INTO edi.FluxEntrant (CodeEdi, CodeGreffe, Etat, Flux, Type, RigId, Reference, IdFichier, CreeLe, Erreur)
            VALUES (@edi, @g, @etat, NULL, 'XML', @rig, @ref, NULL, @le, @err);
            """, commune);
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.VarChar, 20) { Value = CodeEdi });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.VarChar, 20) { Value = greffe });
        cmd.Parameters.Add(new SqlParameter("@etat", SqlDbType.Int) { Value = etat });
        cmd.Parameters.Add(new SqlParameter("@rig", SqlDbType.Int) { Value = rigId });
        cmd.Parameters.Add(new SqlParameter("@ref", SqlDbType.VarChar, 1024) { Value = reference.Length > 1024 ? reference[..1024] : reference });
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = creeLe });
        cmd.Parameters.Add(new SqlParameter("@err", SqlDbType.VarChar, -1) { Value = (object?)erreur ?? DBNull.Value });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    // ------------------------------------------------------------------------------------------------------------------
    // L'integration (CmdPlieuseRetourLaPosteEdiEntrant.IntegrerRig, :45-198).

    /// <summary>
    /// Integre les flux « extraits » du greffe, par date de creation (EdiEntrant.FluxAIntegrer, EdiTools\EdiEntrant.cs:906-925) :
    /// integre (2), en erreur (7, le message de la V2), ou laisse a traiter (delai de validation pas encore passe). Une exception passe
    /// son flux en erreur ; <paramref name="log"/> en garde la pile (le flux, comme dans la V2, n'en garde que le message).
    /// </summary>
    public static async Task<(int Integres, int EnAttente, int EnErreur, int RemboursementsNonRepris, List<string> Erreurs, List<string> PlisPerdus)> IntegrerAsync(
        SqlConnection plieuse, SqlConnection commune, SqlConnection baseGreffe, string greffe, Func<DateTime> maintenant, CancellationToken ct, ILogger? log = null)
    {
        var flux = await AIntegrerAsync(commune, greffe, ct);
        var parametres = new ParametresGreffe(baseGreffe);
        int integres = 0, attente = 0, erreurs = 0, remboursements = 0;
        var messages = new List<string>();
        var plisPerdus = new List<string>();
        foreach (var f in flux)
        {
            Issue issue;
            string? erreur = null;
            try
            {
                (issue, erreur) = await IntegrerAsync(plieuse, baseGreffe, greffe, f, parametres, maintenant, plisPerdus, () => remboursements++, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                // Entrant :194-196 : toute exception passe le flux en erreur avec son message, et le passage continue avec le flux suivant.
                issue = Issue.Erreur;
                erreur = e.Message;
                log?.LogWarning(e, "Retours La Poste, greffe {Greffe} : flux {Flux} (statut {Statut}) en erreur", greffe, f.Id, f.RigId);
            }
            switch (issue)
            {
                case Issue.Integre:
                    await FinirFluxAsync(commune, f.Id, EtatsFluxEntrant.Integre, null, maintenant(), ct);
                    integres++;
                    break;
                case Issue.Erreur:
                    await FinirFluxAsync(commune, f.Id, EtatsFluxEntrant.ErreurIntegration, erreur, null, ct);
                    messages.Add($"flux {f.Id} (statut {f.RigId}) : {erreur}");
                    erreurs++;
                    break;
                default:
                    attente++;
                    break;
            }
        }
        return (integres, attente, erreurs, remboursements, messages, plisPerdus);
    }

    private static async Task<(Issue, string?)> IntegrerAsync(SqlConnection plieuse, SqlConnection baseGreffe, string greffe, FluxAIntegrer f,
        ParametresGreffe parametres, Func<DateTime> maintenant, List<string> plisPerdus, Action remboursement, CancellationToken ct)
    {
        // Entrant :97, :102, :105, :153 : « <statut> - <reference> <flux> <greffe> » ; un champ nul vaut -1 ou "" (DBObject.cs:113, :232).
        string Trace() => (f.RigId ?? -1).ToString(CultureInfo.InvariantCulture) + " - " + (f.Reference ?? "") + " " + f.Id.ToString(CultureInfo.InvariantCulture) + " " + greffe;

        var statut = await StatutAsync(plieuse, f.RigId ?? -1, ct);
        if (statut is null) return (Issue.Erreur, MessageReferenceNulle);

        // Entrant :87-107 : l'enveloppe du statut, son greffe, la lettre.
        var enveloppe = await EnveloppeAsync(plieuse, statut.IdEnveloppe ?? -1, ct);
        if (enveloppe is null) return (Issue.Erreur, "Enveloppe introuvable : " + Trace());
        if (string.IsNullOrEmpty(enveloppe.CodeGreffe))
            return (Issue.Erreur, "Greffe inconnu dans l'enveloppe " + enveloppe.Id.ToString(CultureInfo.InvariantCulture) + " Enveloppe introuvable : " + Trace());
        if (enveloppe.CodeGreffe != greffe) return (Issue.Erreur, "Enveloppe d'un autre greffe : " + enveloppe.CodeGreffe + " <> " + greffe);
        var lettre = await LettreAsync(baseGreffe, statut.IdEnveloppe ?? -1, ct);
        if (lettre is null || string.IsNullOrEmpty(lettre.Numero)) return (Issue.Erreur, "Pas de numéro de recommandé dans ce cas : " + Trace());

        // Le mode de traitement, recalcule a chaque lecture de la lettre (LrarInfo.cs:24-30, MAJModeTraitement :326-338).
        var mode = await SurveillanceAsync(baseGreffe, lettre.Numero, ct) ? "SURV" : string.IsNullOrEmpty(lettre.Mode) ? "INDEFINI" : lettre.Mode;
        // Entrant :119-124 : timbre et pli CIP de l'enveloppe, seulement s'ils manquent (une chaine vide est nulle, DBObject.cs:158-174).
        var timbre = string.IsNullOrEmpty(lettre.Timbre) && !string.IsNullOrEmpty(enveloppe.Timbre) ? enveloppe.Timbre : null;
        var pliCip = string.IsNullOrEmpty(lettre.PliCip) && !string.IsNullOrEmpty(enveloppe.PliCip) ? enveloppe.PliCip : null;
        DateTime? dateReception = null;
        string? typeDate = null;
        var ignore = false;
        if (lettre.DateReception is null)
        {
            // Entrant :125-139. Le delai se lit d'abord (:126) : un parametre absent ou negatif met le flux en erreur, quel que soit le statut.
            var delai = await parametres.DelaiAsync(greffe, ct);
            var depasse = (maintenant() - statut.DateChangement).TotalHours >= delai;
            var type = await TypeDateAsync(plieuse, statut.Code, ct);
            if (!string.IsNullOrEmpty(type))
            {
                var pasDePosterieur = await PasDeStatutPosterieurAsync(plieuse, lettre.IdEnveloppe ?? -1, statut.DateChangement, ct);
                if (pasDePosterieur && !depasse) return (Issue.EnAttente, null);   // :127-130 : rien n'est ecrit, le flux reste a traiter
                if (pasDePosterieur) { dateReception = statut.DateChangement; typeDate = type; }   // :131-134
                else ignore = await parametres.IgnorerAsync(greffe, ct);   // :135-138
            }
        }

        // Le renvoi automatique d'un pli perdu (LrarInfo.RenvoyerPliPerdu, :147) n'est pas repris : avertissement pour le greffe.
        if (mode == "SURV" && (typeDate ?? lettre.TypeDate) == "PLI_PERDU" && string.IsNullOrEmpty(lettre.Renvoye))
            plisPerdus.Add($"{lettre.Numero} : pli perdu d'une surveillance ; RIG v2 le renvoie si la nature de la diligence le prevoit "
                         + "(LrarInfo.RenvoyerPliPerdu) -- la V3 ne le renvoie pas, a faire a la main (Retour notification demat)");

        // LrarInfo.Sauve (:149-151) : seulement les champs changes (SqlBase.cs:469-492).
        var champs = new List<(string Colonne, SqlDbType Type, int Taille, object Valeur)>();
        if (timbre is not null) champs.Add(("LRARI_SMARTDATA", SqlDbType.VarChar, 80, timbre));
        if (pliCip is not null) champs.Add(("LRARI_ID_PLI_CIP", SqlDbType.Char, 14, pliCip));
        if (dateReception is not null) champs.Add(("LRARI_DATE_RECEPTION", SqlDbType.DateTime, 0, dateReception.Value));
        if (typeDate is not null && typeDate != lettre.TypeDate) champs.Add(("LRARI_TYPE_DATE", SqlDbType.VarChar, 20, typeDate));
        if (mode != lettre.Mode) champs.Add(("LRARI_MODE_TRAITEMENT", SqlDbType.VarChar, 40, mode));
        if (champs.Count > 0)
        {
            await using var cmd = new SqlCommand("UPDATE v2.LRAR_INFOS SET " + string.Join(", ", champs.Select((c, i) => $"{c.Colonne} = @p{i}"))
                                               + " WHERE LRARI_NUM_LRAR = @n;", baseGreffe);
            for (var i = 0; i < champs.Count; i++) cmd.Parameters.Add(new SqlParameter("@p" + i, champs[i].Type, champs[i].Taille) { Value = champs[i].Valeur });
            cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.VarChar, 13) { Value = lettre.Numero });
            await cmd.ExecuteNonQueryAsync(ct);
        }

        // Entrant :158-177 : une ligne LRAR_DEMAT, etat 1, sauf doublon (meme code, meme date de depot, meme numero) ou statut ignore.
        // La date de depot est une DBDate (SUIVI_ENVELOPPE.cs:113) : l'heure est remise a 0 a la lecture (DBObject.cs:496-517).
        var dateDepot = statut.DateDepot?.Date;
        if (!ignore && !await DematExisteAsync(baseGreffe, lettre.Numero, statut.Code, dateDepot, ct))
        {
            await using var cmd = new SqlCommand("""
                INSERT INTO v2.LRAR_DEMAT (LRDMT_DATE_DEPOT, LRDMT_CODE_STATUT, LRDMT_DATE_HEURE_CHANGEMENT_STATUT, LRDMT_SITE_CHANGEMENT_STATUT,
                    LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL, LRDMT_DATE_HEURE_CREA_RIG, LRDMT_ETAT_TRAITEMENT, LRDMT_NUM_LRAR)
                VALUES (@depot, @code, @changement, @site, @enregistrement, @crea, 1, @n);
                """, baseGreffe);
            cmd.Parameters.Add(new SqlParameter("@depot", SqlDbType.DateTime) { Value = (object?)dateDepot ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@code", SqlDbType.VarChar, 40) { Value = statut.Code });
            cmd.Parameters.Add(new SqlParameter("@changement", SqlDbType.DateTime) { Value = statut.DateChangement });
            cmd.Parameters.Add(new SqlParameter("@site", SqlDbType.VarChar, 30) { Value = (object?)NonVide(statut.Site) ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@enregistrement", SqlDbType.DateTime) { Value = (object?)statut.DateEnregistrement ?? DBNull.Value });
            cmd.Parameters.Add(new SqlParameter("@crea", SqlDbType.DateTime) { Value = maintenant() });
            cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.VarChar, 13) { Value = lettre.Numero });
            await cmd.ExecuteNonQueryAsync(ct);
        }

        // Entrant :180-184 : la V2 note le remboursement dans COMMUN_RIG ; la V3 n'y ecrit pas (ecart nomme).
        if (statut.Code == StatutRemboursement) remboursement();
        return (Issue.Integre, null);
    }

    private static async Task<List<FluxAIntegrer>> AIntegrerAsync(SqlConnection commune, string greffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT Id, RigId, Reference FROM edi.FluxEntrant WHERE CodeEdi = @edi AND Etat = @extrait AND CodeGreffe = @g ORDER BY CreeLe, Id;
            """, commune);
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.VarChar, 20) { Value = CodeEdi });
        cmd.Parameters.Add(new SqlParameter("@extrait", SqlDbType.Int) { Value = EtatsFluxEntrant.Extrait });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.VarChar, 20) { Value = greffe });
        var flux = new List<FluxAIntegrer>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) flux.Add(new FluxAIntegrer(r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), Texte(r, 2)));
        return flux;
    }

    /// <summary>Entrant :185-191 (integre : etat 2, date, erreur effacee) et :223-227 (erreur : etat 7 et le message, date inchangee).</summary>
    private static async Task FinirFluxAsync(SqlConnection commune, int id, int etat, string? erreur, DateTime? integreLe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            UPDATE edi.FluxEntrant SET Etat = @etat, Erreur = @err, IntegreLe = ISNULL(@le, IntegreLe) WHERE Id = @id;
            """, commune);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        cmd.Parameters.Add(new SqlParameter("@etat", SqlDbType.Int) { Value = etat });
        cmd.Parameters.Add(new SqlParameter("@err", SqlDbType.VarChar, -1) { Value = (object?)erreur ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = (object?)integreLe ?? DBNull.Value });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<Statut?> StatutAsync(SqlConnection plieuse, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT SVE_ID_SUIVI_ENVELOPPE, SVE_IENV_ID_IMP_ENVELOPPE, SVE_DATE_DEPOT, SVE_CODE_STATUT, SVE_DATE_HEURE_CHANGEMENT_STATUT,
                   SVE_SITE_CHANGEMENT_STATUT, SVE_DATE_HEURE_ENREGISTREMENT_AMITEL
            FROM dbo.SUIVI_ENVELOPPE WHERE SVE_ID_SUIVI_ENVELOPPE = @id;
            """, plieuse);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new Statut(r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), Date(r, 2), Texte(r, 3) ?? "", Date(r, 4) ?? DateTime.MinValue, Texte(r, 5), Date(r, 6));
    }

    /// <summary>ImpEnveloppe.GetEnveloppe (ImpEnveloppe.cs:439-443) : la ligne de cet identifiant, supprimee ou non.</summary>
    private static async Task<Enveloppe?> EnveloppeAsync(SqlConnection plieuse, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT IENV_ID_IMP_ENVELOPPE, IENV_CODEGREFFE, IENV_DATAMATRIX_TIMBRE, IENV_CIP_ID_PLI FROM dbo.IMP_ENVELOPPE WHERE IENV_ID_IMP_ENVELOPPE = @id;
            """, plieuse);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? new Enveloppe(r.GetInt32(0), Texte(r, 1), Texte(r, 2), Texte(r, 3)) : null;
    }

    private static async Task<Lettre?> LettreAsync(SqlConnection baseGreffe, int enveloppe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) LRARI_NUM_LRAR, LRARI_DATE_RECEPTION, LRARI_TYPE_DATE, LRARI_ID_ENVELOPPE, LRARI_SMARTDATA, LRARI_ID_PLI_CIP,
                   LRARI_MODE_TRAITEMENT, LRARI_NUM_LRAR_RENVOYE
            FROM v2.LRAR_INFOS WHERE LRARI_ID_ENVELOPPE = @e ORDER BY LRARI_NUM_LRAR;
            """, baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@e", SqlDbType.Int) { Value = enveloppe });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new Lettre(Texte(r, 0) ?? "", Date(r, 1), NonVide(Texte(r, 2)), r.IsDBNull(3) ? null : r.GetInt32(3), Texte(r, 4), Texte(r, 5),
                          NonVide(Texte(r, 6)), Texte(r, 7));
    }

    /// <summary>
    /// LrarInfo.DiligenceRcsRattachee (LrarInfo.cs:202-255) : les trois requetes de la V2, mot pour mot, sur les tables de la base
    /// V3 -- v2.* recopiees telles quelles, ACTION_RCS = rec.ActionRegistre (Id = ACTRC_ID_ACTRC, IdDossier = ACTRC_ID_DSRCS) et
    /// DOSSIER_RCS = rec.DossierRcs (Id = DSSRC_ID_DSRCS), Serveur\Recopie\FichesV3.cs:110, :211. Dans RIG_DEV, 3 566 lettres LRAR
    /// Premium sont « SURV » par la premiere, 250 par la deuxieme, 96 par la troisieme (mesure du 19/12/2026).
    /// </summary>
    private const string RequeteSurveillance = """
        SELECT COUNT(*) FROM (
        SELECT DISTINCT(DLGRC_ID_DLGRC) as IdDiligence
            FROM v2.LRAR_INFOS
            INNER JOIN v2.DEMANDE_EDITION ON v2.LRAR_INFOS.LRARI_NUM_LRAR = v2.DEMANDE_EDITION.DMNED_NUM_LRAR
            INNER JOIN v2.EVENEMENT_PROCEDURE ON v2.DEMANDE_EDITION.DMNED_VALEUR_ID_SOURCE = v2.EVENEMENT_PROCEDURE.EVNPR_NUMERO_SOURCE AND DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC'
            INNER JOIN v2.INSTANCE ON v2.INSTANCE.INSTN_ID_INSTN = v2.EVENEMENT_PROCEDURE.EVNPR_ID_INSTN
            INNER JOIN v2.RELANCE_RCS ON v2.RELANCE_RCS.RLCRC_ID_INSTN = v2.INSTANCE.INSTN_ID_INSTN
            INNER JOIN v2.DILIGENCE_RCS ON v2.RELANCE_RCS.RLCRC_ID_DLGRC = v2.DILIGENCE_RCS.DLGRC_ID_DLGRC
            WHERE LRARI_NUM_LRAR = @n
        UNION
        SELECT DISTINCT(DLGRC_ID_DLGRC) as IdDiligence
            FROM v2.LRAR_INFOS
            INNER JOIN v2.DEMANDE_EDITION ON v2.LRAR_INFOS.LRARI_NUM_LRAR = v2.DEMANDE_EDITION.DMNED_NUM_LRAR
            INNER JOIN v2.DEMANDE ON v2.DEMANDE_EDITION.DMNED_ID_DMND = v2.DEMANDE.DMND_ID_DMND
            INNER JOIN rec.ActionRegistre AS ACTION_RCS ON v2.DEMANDE.DMND_ID_ACTRC = ACTION_RCS.Id
            INNER JOIN v2.DILIGENCE_RCS ON ACTION_RCS.Id = v2.DILIGENCE_RCS.DLGRC_ID_ACTRC
            INNER JOIN v2.RELANCE_RCS ON v2.RELANCE_RCS.RLCRC_ID_DLGRC = v2.DILIGENCE_RCS.DLGRC_ID_DLGRC
            INNER JOIN rec.DossierRcs AS DOSSIER_RCS ON ACTION_RCS.IdDossier = DOSSIER_RCS.Id
            WHERE LRARI_NUM_LRAR = @n
        UNION
        SELECT DISTINCT(DLGRC_ID_DLGRC) as IdDiligence
            FROM v2.LRAR_INFOS
            INNER JOIN v2.DEMANDE_EDITION ON v2.LRAR_INFOS.LRARI_NUM_LRAR = v2.DEMANDE_EDITION.DMNED_NUM_LRAR
            INNER JOIN v2.DEMANDE ON v2.DEMANDE_EDITION.DMNED_ID_DMND = v2.DEMANDE.DMND_ID_DMND
            INNER JOIN rec.DossierRcs AS DOSSIER_RCS ON v2.DEMANDE.DMND_ID_DSRCS = DOSSIER_RCS.Id
            INNER JOIN v2.DILIGENCE_RCS ON v2.DILIGENCE_RCS.DLGRC_ID_DLGRC =
                (SELECT CASE WHEN ISNUMERIC(REPLACE(SUBSTRING(DMND_TEXTE_PARAMETRE, CHARINDEX('IdDiligenceRcs=', DMND_TEXTE_PARAMETRE ), len(DMND_TEXTE_PARAMETRE) - len(CHARINDEX('IdDiligenceRcs=', DMND_TEXTE_PARAMETRE ))), 'IdDiligenceRcs=', '')) = 1
                    THEN REPLACE(SUBSTRING(DMND_TEXTE_PARAMETRE, CHARINDEX('IdDiligenceRcs=', DMND_TEXTE_PARAMETRE ), len(DMND_TEXTE_PARAMETRE) - len(CHARINDEX('IdDiligenceRcs=', DMND_TEXTE_PARAMETRE ))), 'IdDiligenceRcs=', '')
                    ELSE -1
                    END
                FROM v2.DEMANDE as dmndRel
                WHERE dmndRel.DMND_ID_DMND = v2.DEMANDE_EDITION.DMNED_ID_DMND)
            INNER JOIN v2.RELANCE_RCS ON v2.RELANCE_RCS.RLCRC_ID_DLGRC = v2.DILIGENCE_RCS.DLGRC_ID_DLGRC
            WHERE LRARI_NUM_LRAR = @n
        ) as lrars;
        """;

    private static async Task<bool> SurveillanceAsync(SqlConnection baseGreffe, string numero, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(RequeteSurveillance, baseGreffe) { CommandTimeout = 30 };
        cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.VarChar, 13) { Value = numero });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>SuiviEnveloppe.GetTypeDateRIG (SuiviEnveloppe.cs:43-51) : le type de date du code, null s'il n'en a pas.</summary>
    private static async Task<string?> TypeDateAsync(SqlConnection plieuse, string code, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) SVECS_TYPE_DATE_RIG FROM dbo.SUIVI_ENVELOPPE_CODE_STATUT WHERE SVECS_CODE_STATUT = @c;", plieuse);
        cmd.Parameters.Add(new SqlParameter("@c", SqlDbType.VarChar, 40) { Value = code });
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    /// <summary>
    /// Entrant :212-222 : aucun autre statut de l'enveloppe, strictement posterieur, qui ne soit ni l'avis de reception disponible
    /// (PODDSP, SuiviEnveloppe.cs:26), ni un statut d'Amitel (AMI*, :29-33), ni LIVREO (:28).
    /// </summary>
    private static async Task<bool> PasDeStatutPosterieurAsync(SqlConnection plieuse, int enveloppe, DateTime date, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT SVE_CODE_STATUT, SVE_DATE_HEURE_CHANGEMENT_STATUT FROM dbo.SUIVI_ENVELOPPE WHERE SVE_IENV_ID_IMP_ENVELOPPE = @e;", plieuse);
        cmd.Parameters.Add(new SqlParameter("@e", SqlDbType.Int) { Value = enveloppe });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var code = Texte(r, 0) ?? "";
            var le = Date(r, 1) ?? DateTime.MinValue;
            if (code != "PODDSP" && !code.ToUpperInvariant().StartsWith("AMI", StringComparison.Ordinal) && (le - date).Ticks > 0
                && code.ToUpperInvariant() != "LIVREO") return false;
        }
        return true;
    }

    /// <summary>LrarDemat.GetListeLrarDematByNumLRAR puis IsSameDataAs (LrarDemat.cs:94-99, :122-127).</summary>
    private static async Task<bool> DematExisteAsync(SqlConnection baseGreffe, string numero, string code, DateTime? dateDepot, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT LRDMT_CODE_STATUT, LRDMT_DATE_DEPOT, LRDMT_NUM_LRAR FROM v2.LRAR_DEMAT WHERE LRDMT_NUM_LRAR = @n;", baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.VarChar, 13) { Value = numero });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            if ((Texte(r, 0) ?? "") == code && Date(r, 1) == dateDepot && (Texte(r, 2) ?? "") == numero) return true;
        return false;
    }

    /// <summary>
    /// Les parametres RIG_PARAMETRE du greffe (commun.RIG_PARAMETRE de la base V3, REC-016), lus une fois par passage comme la V2 les
    /// garde le temps de son passage (Entrant :17-36). RigParametre.GetRigParametreByNomV2 (RigParametre.cs:182-207) : celui du
    /// greffe, sinon celui sans greffe ; aucun : « Le parametre (…) n'existe pas ».
    /// </summary>
    private sealed class ParametresGreffe(SqlConnection baseGreffe)
    {
        private readonly Dictionary<string, int> delais = [];
        private readonly Dictionary<string, bool> ignorer = [];

        /// <summary>Entrant :18-27 : la valeur entiere (nulle = -1, DBObject.cs:232) ; negative : exception.</summary>
        public async Task<int> DelaiAsync(string greffe, CancellationToken ct)
        {
            if (!delais.TryGetValue(greffe, out var delai))
            {
                var p = await ParametreAsync(baseGreffe, ParametreDelai, greffe, ct);
                delai = p.Entier ?? -1;
                delais[greffe] = delai;
            }
            if (delai < 0) throw new InvalidOperationException("Le délai de validation du lrar premium est incorrecte : " + greffe);
            return delai;
        }

        /// <summary>Entrant :29-36 : vrai seulement si la valeur est vraie (nulle = faux).</summary>
        public async Task<bool> IgnorerAsync(string greffe, CancellationToken ct)
        {
            if (!ignorer.TryGetValue(greffe, out var oui))
                ignorer[greffe] = oui = (await ParametreAsync(baseGreffe, ParametreIgnorer, greffe, ct)).Booleen == true;
            return oui;
        }
    }

    private static async Task<(int? Entier, bool? Booleen)> ParametreAsync(SqlConnection baseGreffe, string nom, string greffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) PARAM_VALEUR_INT, PARAM_VALEUR_BOOL FROM commun.RIG_PARAMETRE
            WHERE PARAM_NOM = @nom AND (PARAM_CODE_GREFFE = @g OR PARAM_CODE_GREFFE IS NULL OR PARAM_CODE_GREFFE = '')
            ORDER BY CASE WHEN PARAM_CODE_GREFFE = @g THEN 0 ELSE 1 END, PARAM_ID;
            """, baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@nom", SqlDbType.VarChar, 80) { Value = nom });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.VarChar, 40) { Value = greffe });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) throw new InvalidOperationException("Le parametre (" + nom + ") n'existe pas");
        return (r.IsDBNull(0) ? null : r.GetInt32(0), r.IsDBNull(1) ? null : r.GetBoolean(1));
    }

    /// <summary>
    /// CODE_STATUT_CONSERVE_LA_POSTE_RIG (Sortant :29-35) : la valeur du parametre commun (sans greffe ; la V2 le lit pour le code de
    /// son serveur EDI), "" s'il est vide (DBObject.cs:113) ; null s'il n'existe pas.
    /// </summary>
    private static async Task<string?> CodesConservesAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) ISNULL(PARAM_VALEUR_STRING, '') FROM commun.RIG_PARAMETRE
            WHERE PARAM_NOM = @nom AND (PARAM_CODE_GREFFE IS NULL OR PARAM_CODE_GREFFE = '') ORDER BY PARAM_ID;
            """, baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@nom", SqlDbType.VarChar, 80) { Value = ParametreCodesConserves });
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    private static string? Texte(SqlDataReader r, int i) => r.IsDBNull(i) ? null : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture);

    private static DateTime? Date(SqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDateTime(i);

    private static string? NonVide(string? texte) => string.IsNullOrEmpty(texte) ? null : texte;
}

/// <summary>
/// LES RETOURS LA POSTE, PLANIFIES : une <see cref="ITachePlanifiee"/> et l'<see cref="ITraitementDeFond"/> du meme nom, comme les
/// avis de la Banque de France (EnvoiAvisRcsBanqueDeFrance.cs). Pour chaque greffe ACTIF, la charge « retours » est toujours due ;
/// le planificateur ne la redepose qu'apres sa pause (Planificateur:PauseMinutes, 30 min par defaut, PlanificateurNocturne.cs:115-130) :
/// un passage par demi-heure et par greffe. La frequence de l'automate V2 pour POSTE_STATUTS n'a pas ete mesuree.
///
/// ACTIF : seulement les greffes de <see cref="CleGreffes"/> (« 3801,6901 », ou « * »). Vide (defaut) : rien n'est lu ni ecrit.
/// Tant que la V2 d'un greffe integre ses statuts, la V3 ne doit pas les prendre (les deux ecriraient la meme base) : on active
/// un greffe le jour ou sa base V2 est coupee, et on retire ce greffe des greffes actifs de POSTE_STATUTS cote V2.
/// </summary>
public sealed class RetoursLrarLaPoste(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision,
                                      IConfiguration configuration, ILogger<RetoursLrarLaPoste> log) : ITraitementDeFond, ITachePlanifiee
{
    public const string NomTraitement = "echanges-lrar-retours";

    public const string ChargeRetours = "retours";

    /// <summary>Les greffes dont la V3 integre les statuts La Poste : codes separes par des virgules, ou « * ». Vide : aucun.</summary>
    public const string CleGreffes = "Echanges:Lrar:Greffes";

    /// <summary>La chaine de connexion de la base COMMUN_RIG du centre d'impression (SUIVI_ENVELOPPE, IMP_ENVELOPPE), lue en lecture seule.</summary>
    public const string CleBasePlieuse = "Echanges:Lrar:BasePlieuse";

    /// <summary>« aaaa-mm-jj » : les statuts enregistres a partir de ce jour sont repris (le jour de la coupure, moins le delai de validation).</summary>
    public const string CleDepuis = "Echanges:Lrar:Depuis";

    public string Nom => NomTraitement;

    string ITachePlanifiee.Traitement => NomTraitement;

    private readonly string[] greffes = [.. (configuration[CleGreffes] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    private readonly string? basePlieuse = BasePlieuse(configuration);
    private readonly DateTime depuis = Depuis(configuration);

    private static string? BasePlieuse(IConfiguration configuration)
    {
        var brut = configuration[CleBasePlieuse];
        if (string.IsNullOrWhiteSpace(brut) && !string.IsNullOrWhiteSpace(configuration[CleGreffes]))
            throw new InvalidOperationException($"{CleGreffes} = « {configuration[CleGreffes]} » : {CleBasePlieuse} doit donner la base COMMUN_RIG du centre "
                                              + "d'impression, ou la V3 lit les statuts La Poste (en lecture seule).");
        return string.IsNullOrWhiteSpace(brut) ? null : brut.Trim();
    }

    private static DateTime Depuis(IConfiguration configuration)
    {
        var brut = configuration[CleDepuis];
        if (string.IsNullOrWhiteSpace(configuration[CleGreffes])) return DateTime.MaxValue;
        if (!DateTime.TryParseExact(brut?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var jour))
            throw new InvalidOperationException($"{CleGreffes} = « {configuration[CleGreffes]} » : {CleDepuis} = « {brut} » ; il faut le jour « aaaa-mm-jj » "
                                              + "a partir duquel la V3 reprend les statuts La Poste (la coupure de la V2, moins le delai de validation).");
        return jour;
    }

    /// <summary>Le greffe est-il actif pour cet echange ?</summary>
    public bool EstActif(string code) => greffes.Contains("*") || greffes.Contains(code, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// « retours » est du pour un greffe actif qui a sa base V3. Un greffe NOMME dans <see cref="CleGreffes"/> dont la base V3 n'est pas
    /// creee est un oubli de reglage : refuse ici, le planificateur l'ecrit au journal technique, une fois par pause
    /// (PlanificateurNocturne.cs:94-101). Par « * », un greffe dont la base n'est pas encore creee est saute sans bruit.
    /// </summary>
    public Task<IReadOnlyList<string>> ChargesDuesAsync(FicheGreffe greffe, DateTime maintenantUtc, CancellationToken ct)
    {
        if (basePlieuse is null || !EstActif(greffe.Code)) return Task.FromResult<IReadOnlyList<string>>([]);
        if (greffe.BaseV3CreeeLe is null)
        {
            if (greffes.Contains(greffe.Code, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException($"{CleGreffes} nomme le greffe {greffe.Code}, dont la base V3 n'est pas creee : ses statuts La Poste "
                                                  + "ne sont pas repris tant qu'elle ne l'est pas.");
            return Task.FromResult<IReadOnlyList<string>>([]);
        }
        return Task.FromResult<IReadOnlyList<string>>([ChargeRetours]);
    }

    public async Task TraiterAsync(ElementFile element, CancellationToken ct)
    {
        var greffe = element.CodeGreffe ?? "";
        try
        {
            if (element.Charge != ChargeRetours)
                throw new InvalidOperationException($"Charge inconnue pour {NomTraitement} : « {element.Charge} » (attendu « {ChargeRetours} »).");
            if (basePlieuse is null || !EstActif(greffe)) return;
            await using var cn = await commune.OuvrirAsync(ct);
            await using var baseGreffe = await catalogue.OuvrirBaseV3Async(greffe, ct);
            await using var plieuse = await RetoursLrar.OuvrirPlieuseAsync(basePlieuse, ct);
            var bilan = await RetoursLrar.PasserAsync(plieuse, cn, baseGreffe, greffe, depuis, () => DateTime.Now, ct, log: log);
            log.LogInformation("Retours La Poste, greffe {Greffe} : {Lus} statuts lus, {Extraits} flux extraits, {Introuvables} sans lettre ; {Integres} integres, "
                             + "{Attente} en attente du delai, {Erreurs} en erreur ; {Remboursements} remboursements La Poste non repris (centre d'impression)",
                greffe, bilan.Lus, bilan.Extraits, bilan.LrarIntrouvables, bilan.Integres, bilan.EnAttente, bilan.EnErreur, bilan.RemboursementsNonRepris);
            foreach (var erreur in bilan.Erreurs)
                await journal.EcrireAsync(new ErreurAEcrire(Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, greffe, null, supervision.Site,
                    $"traitement {NomTraitement}", null, erreur, null, DateTime.UtcNow), CancellationToken.None);
            foreach (var pli in bilan.PlisPerdusDeSurveillance)
                await journal.EcrireAsync(new ErreurAEcrire(Suivis.Nouveau(), NiveauxErreur.Avertissement, OriginesErreur.Traitement, greffe, null, supervision.Site,
                    $"traitement {NomTraitement}", null, pli, null, DateTime.UtcNow), CancellationToken.None);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Le centre d'impression ou le greffe ne repond pas : rien n'est note traite ; le passage suivant reprend tout.
            await journal.EcrireAsync(ErreurAEcrire.Depuis(e, Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, element.CodeGreffe, null,
                supervision.Site, $"traitement {NomTraitement}"), CancellationToken.None);
        }
    }
}
