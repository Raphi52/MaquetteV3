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
// La V3 refait les deux temps pour la base V3 du greffe ; ses flux sont les flux entrants de la base commune (EDI-068, lot 8), ecrits
// et lus par FluxEntrants.cs comme ceux des autres echanges recus. Elle LIT le centre d'impression (Echanges:Lrar:BasePlieuse,
// connexion en lecture seule) et n'y ecrit JAMAIS, ni dans la base EDI : elle ne peut donc pas marquer SVE_IS_NEW. Sa memoire des
// statuts deja vus est celle des flux POSTE_STATUTS (RigId = SVE_ID_SUIVI_ENVELOPPE, FluxEntrants.RigIdsInscritsAsync) : elle prend
// les statuts du greffe enregistres depuis Echanges:Lrar:Depuis qui n'y sont pas encore. Relire un statut que la V2 a deja
// integre ne change rien (date deja posee, doublon LRAR_DEMAT) : la bascule ne perd ni ne double aucun statut.
//
// Les pièces et les demandes de remboursement et de renvoi restent au greffe (LrarPreuves.cs).
// Ecarts nommes :
//   - les gardes d'environnement de la V2 (« Greffe GAGI » / « Greffe prod, interdit ici », Entrant :66-74) : la V3 ne traite que
//     les greffes de son catalogue nommes dans Echanges:Lrar:Greffes ;
//   - le XML du flux (FLUENT_FLUX, Sortant :261) n'est pas ecrit : l'integration ne le lit jamais (Entrant :78-80) ;
//   - le tri V2 s'arrete au premier statut ecarte par le filtre des codes d'une enveloppe et reprend au passage suivant (Sortant
//     :248-251 « return true ») ; la V3 traite tous les statuts du passage : meme resultat, en un passage au lieu de plusieurs ;
// Un passage, dans l'ordre (lot 3 du plan-30d57fd7) : les ZIP de La Poste (LrarReception.cs), le tri et l'intégration des statuts, les
// pièces (LrarPreuves.cs) classées dans le dossier (LrarClassement.cs), puis le suivi du centre sur les éditions (LrarSuivi.cs).
// ============================================================

/// <summary>Ce qu'un passage a fait pour un greffe.</summary>
public sealed record BilanRetoursLrar(int Lus, int Extraits, int LrarIntrouvables, int Integres, int EnAttente, int EnErreur, int RemboursementsNonRepris,
                                      IReadOnlyList<string> Erreurs, IReadOnlyList<string> PlisPerdusDeSurveillance);

/// <summary>Les regles des retours La Poste, sans planification : le tri (<see cref="ExtraireAsync"/>) et l'integration (<see cref="IntegrerAsync"/>).</summary>
public static partial class RetoursLrar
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
            // Les statuts de la page deja vus (la memoire de la V3 a la place de SVE_IS_NEW) : un flux POSTE_STATUTS de n'importe quel
            // greffe -- SVE_IS_NEW est propre au statut, pas au greffe (une enveloppe passee a un autre greffe ne refait pas son statut).
            var connus = page.Count == 0 ? [] : await FluxEntrants.RigIdsInscritsAsync(commune, CodeEdi, page[0].Id, page[^1].Id, ct);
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
                // Le flux sans fichier ni XML (Sortant :255-290 ; son XML n'est jamais relu, ecart nomme en tete).
                await FluxEntrants.InscrireFluxAsync(commune, null, CodeEdi, greffe, "XML", erreur is null ? EtatsFluxEntrant.Extrait : EtatsFluxEntrant.ErreurIntegration,
                                                     null, id, reference, erreur, maintenant, ct);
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

    /// <summary>Le numero de la lettre de l'enveloppe (LrarInfo.GetLrarInfoByIdEnveloppe, LrarInfo.cs:78-83 : la premiere ligne), null sinon.</summary>
    private static async Task<string?> NumeroParEnveloppeAsync(SqlConnection baseGreffe, int enveloppe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) Numero AS LRARI_NUM_LRAR FROM edi.LettreRecommandee WHERE IdEnveloppe = @e ORDER BY Numero;", baseGreffe);
        cmd.Parameters.Add(new SqlParameter("@e", SqlDbType.Int) { Value = enveloppe });
        return await cmd.ExecuteScalarAsync(ct) as string;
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
        var flux = await FluxEntrants.AIntegrerAsync(commune, CodeEdi, greffe, ct);
        var pieces = await FluxEntrants.AIntegrerAsync(commune, CodePreuves, greffe, ct);
        var parametres = new ParametresGreffe(baseGreffe);
        int integres = 0, attente = 0, erreurs = 0, remboursements = 0;
        var messages = new List<string>();
        var plisPerdus = new List<string>();
        foreach (var f in flux.Concat(pieces))
        {
            Issue issue;
            string? erreur = null;
            try
            {
                if (f.CodeEdi == CodePreuves)
                    issue = await IntegrerPieceAsync(plieuse, baseGreffe, greffe, f, parametres, maintenant(), ct);
                else
                    (issue, erreur) = await IntegrerAsync(plieuse, baseGreffe, greffe, f, parametres, maintenant, plisPerdus, messages, () => remboursements++, ct);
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
                // Entrant :185-191 : integre -- etat 2, la date, l'erreur effacee ; la ligne et la reference restent celles du tri.
                case Issue.Integre:
                    await FluxEntrants.FinirFluxAsync(commune, f.Id, EtatsFluxEntrant.Integre, null, f.Reference, null, maintenant(), ct);
                    integres++;
                    break;
                // Entrant :223-227 : en erreur -- etat 7 et le message ; la date d'integration n'est pas posee.
                case Issue.Erreur:
                    await FluxEntrants.ModifierFluxAsync(commune, null, f.Id, EtatsFluxEntrant.ErreurIntegration, null, erreur, ct);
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

    private static async Task<(Issue, string?)> IntegrerAsync(SqlConnection plieuse, SqlConnection baseGreffe, string greffe, FluxEntrantAIntegrer f,
        ParametresGreffe parametres, Func<DateTime> maintenant, List<string> plisPerdus, List<string> alertes, Action remboursement, CancellationToken ct)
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
        var lettre = await LettreAsync(baseGreffe, enveloppe.Id, ct);
        if (lettre is null || string.IsNullOrEmpty(lettre.Numero)) return (Issue.Erreur, "Pas de numéro de recommandé dans ce cas : " + Trace());

        // Le mode de traitement, recalcule a chaque lecture de la lettre (LrarInfo.cs:24-30, MAJModeTraitement :326-338).
        var diligence = await DiligenceAsync(baseGreffe, lettre.Numero, ct);
        var mode = diligence != null ? "SURV" : lettre.Mode ?? "INDEFINI";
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

        await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        // Verrou commun aux pièces et aux statuts. Ne pas écraser une réception arrivée depuis la lecture.
        if (await LettreAsync(baseGreffe, enveloppe.Id, ct, tx) != lettre) return (Issue.EnAttente, null);

        // LrarInfo.Sauve (:149-151) : seulement les champs changes (SqlBase.cs:469-492).
        var champs = new List<(string Colonne, SqlDbType Type, int Taille, object Valeur)>();
        if (timbre is not null) champs.Add(("Timbre", SqlDbType.NVarChar, 80, timbre));
        if (pliCip is not null) champs.Add(("IdPliCip", SqlDbType.NVarChar, 14, pliCip));
        if (dateReception is not null) champs.Add(("DateRetour", SqlDbType.DateTime2, 0, dateReception.Value));
        if (typeDate is not null && typeDate != lettre.TypeDate) champs.Add(("TypeRetour", SqlDbType.NVarChar, 20, typeDate));
        if (mode != lettre.Mode) champs.Add(("ModeTraitement", SqlDbType.NVarChar, 40, mode));
        if (champs.Count > 0)
        {
            await using var cmd = new SqlCommand("UPDATE edi.LettreRecommandee SET " + string.Join(", ", champs.Select((c, i) => $"{c.Colonne} = @p{i}"))
                                               + " WHERE Numero = @n AND TypeLettre IS NOT NULL;", baseGreffe, tx);
            for (var i = 0; i < champs.Count; i++) cmd.Parameters.Add(new SqlParameter("@p" + i, champs[i].Type, champs[i].Taille) { Value = champs[i].Valeur });
            cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.VarChar, 13) { Value = lettre.Numero });
            await cmd.ExecuteNonQueryAsync(ct);
        }

        // Entrant :158-177 : une ligne LRAR_DEMAT, etat 1, sauf doublon (meme code, meme date de depot, meme numero) ou statut ignore.
        // La date de depot est une DBDate (SUIVI_ENVELOPPE.cs:113) : l'heure est remise a 0 a la lecture (DBObject.cs:496-517).
        var dateDepot = statut.DateDepot?.Date;
        if (!ignore && !await DematExisteAsync(baseGreffe, tx, lettre.Numero, statut.Code, dateDepot, ct))
            await EcrireStatutAsync(baseGreffe, tx, lettre.Numero, statut.Code, dateDepot, statut.DateChangement, NonVide(statut.Site), statut.DateEnregistrement, maintenant(), ct);

        // Entrant :149-157 : le renvoi, ou l'alerte quand ses trois renvois sont epuises (une seule fois : au passage qui pose « pli perdu »).
        var renvoi = false;
        if (diligence is int d && (typeDate ?? lettre.TypeDate) == "PLI_PERDU" && string.IsNullOrEmpty(lettre.Renvoye) && await RenvoiAutoriseAsync(baseGreffe, tx, d, ct))
        {
            if (await RenvoisFaitsAsync(baseGreffe, tx, lettre.Numero, ct) is var faits && faits < RenvoisAutomatiquesMax)
                renvoi = await RenvoiAsync(baseGreffe, tx, greffe, lettre, d, dateReception ?? lettre.DateReception ?? statut.DateChangement, ct);
            else if (typeDate is not null)
                alertes.Add($"Pli perdu non renvoyé : la lettre {lettre.Numero} a déjà été renvoyée {faits} fois. Voir avec le greffe la suite à donner à ce courrier.");
        }
        var demande = statut.Code == StatutRemboursement && await RemboursementAsync(plieuse, baseGreffe, tx, greffe, lettre, statut, ct);
        await tx.CommitAsync(ct);
        if (renvoi) plisPerdus.Add(lettre.Numero);
        if (demande) remboursement();
        return (Issue.Integre, null);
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

    private static async Task<Lettre?> LettreAsync(SqlConnection baseGreffe, int enveloppe, CancellationToken ct, SqlTransaction? tx = null)
    {
        var verrou = tx == null ? "" : "WITH (UPDLOCK,HOLDLOCK)";
        await using var cmd = new SqlCommand($"""
            SELECT TOP (2) Numero AS LRARI_NUM_LRAR, DateRetour AS LRARI_DATE_RECEPTION, TypeRetour AS LRARI_TYPE_DATE, IdEnveloppe, Timbre AS LRARI_SMARTDATA, IdPliCip AS LRARI_ID_PLI_CIP,
                   ModeTraitement AS LRARI_MODE_TRAITEMENT, NumeroRenvoi AS LRARI_NUM_LRAR_RENVOYE, TypeLettre AS LRARI_TYPE
            FROM edi.LettreRecommandee {verrou} WHERE IdEnveloppe = @e;
            """, baseGreffe, tx);
        cmd.Parameters.Add(new SqlParameter("@e", SqlDbType.Int) { Value = enveloppe });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        if (Texte(r, 8) != "CIPREMIUM_LRAR") throw new InvalidDataException("L’enveloppe n’est pas une LRAR Premium.");
        var lettre = new Lettre(Texte(r, 0) ?? "", Date(r, 1), NonVide(Texte(r, 2)), r.IsDBNull(3) ? null : r.GetInt32(3), Texte(r, 4), Texte(r, 5),
                          NonVide(Texte(r, 6)), Texte(r, 7));
        if (await r.ReadAsync(ct)) throw new InvalidDataException("Plusieurs lettres pour la même enveloppe.");
        return lettre;
    }

    /// <summary>
    /// LrarInfo.DiligenceRcsRattachee (LrarInfo.cs:202-255) : les trois requetes de la V2, mot pour mot, sur les tables de la base
    /// V3 -- v2.* recopiees telles quelles, ACTION_RCS = rcs.Action (Id = ACTRC_ID_ACTRC, IdDossier = ACTRC_ID_DSRCS) et
    /// DOSSIER_RCS = rcs.Dossier (Id = DSSRC_ID_DSRCS), Serveur\Recopie\FichesV3.cs:110, :211. Dans RIG_DEV, 3 566 lettres LRAR
    /// Premium sont « SURV » par la premiere, 250 par la deuxieme, 96 par la troisieme (mesure du 19/12/2026).
    /// </summary>
    private const string RequeteSurveillance = """
        SELECT IdDiligence FROM (
        SELECT DISTINCT(rcs.Diligence.Id) as IdDiligence
            FROM edi.LettreRecommandee
            INNER JOIN v2.DEMANDE_EDITION ON edi.LettreRecommandee.Numero = v2.DEMANDE_EDITION.DMNED_NUM_LRAR
            INNER JOIN pcol.Evenement ON v2.DEMANDE_EDITION.DMNED_VALEUR_ID_SOURCE = pcol.Evenement.NumeroSource AND DMNED_CODE_ENTITE_SOURCE = 'EVT_PROC'
            INNER JOIN pcol.Instance ON pcol.Instance.Id = pcol.Evenement.IdInstance
            INNER JOIN rcs.Relance ON rcs.Relance.IdInstance = pcol.Instance.Id
            INNER JOIN rcs.Diligence ON rcs.Relance.IdDiligence = rcs.Diligence.Id
            WHERE LettreRecommandee.Numero = @n AND LettreRecommandee.TypeLettre IS NOT NULL
        UNION
        SELECT DISTINCT(rcs.Diligence.Id) as IdDiligence
            FROM edi.LettreRecommandee
            INNER JOIN v2.DEMANDE_EDITION ON edi.LettreRecommandee.Numero = v2.DEMANDE_EDITION.DMNED_NUM_LRAR
            INNER JOIN rcs.DemandeLiee ON v2.DEMANDE_EDITION.DMNED_ID_DMND = rcs.DemandeLiee.Id
            INNER JOIN rcs.Action AS ACTION_RCS ON rcs.DemandeLiee.IdAction = ACTION_RCS.Id
            INNER JOIN rcs.Diligence ON ACTION_RCS.Id = rcs.Diligence.IdActionRcs
            INNER JOIN rcs.Relance ON rcs.Relance.IdDiligence = rcs.Diligence.Id
            INNER JOIN rcs.Dossier AS DOSSIER_RCS ON ACTION_RCS.IdDossier = DOSSIER_RCS.Id
            WHERE LettreRecommandee.Numero = @n AND LettreRecommandee.TypeLettre IS NOT NULL
        UNION
        SELECT DISTINCT(rcs.Diligence.Id) as IdDiligence
            FROM edi.LettreRecommandee
            INNER JOIN v2.DEMANDE_EDITION ON edi.LettreRecommandee.Numero = v2.DEMANDE_EDITION.DMNED_NUM_LRAR
            INNER JOIN rcs.DemandeLiee ON v2.DEMANDE_EDITION.DMNED_ID_DMND = rcs.DemandeLiee.Id
            INNER JOIN rcs.Dossier AS DOSSIER_RCS ON rcs.DemandeLiee.IdDossier = DOSSIER_RCS.Id
            INNER JOIN rcs.Diligence ON rcs.Diligence.Id =
                (SELECT CASE WHEN ISNUMERIC(REPLACE(SUBSTRING(Parametre, CHARINDEX('IdDiligenceRcs=', Parametre ), len(Parametre) - len(CHARINDEX('IdDiligenceRcs=', Parametre ))), 'IdDiligenceRcs=', '')) = 1
                    THEN REPLACE(SUBSTRING(Parametre, CHARINDEX('IdDiligenceRcs=', Parametre ), len(Parametre) - len(CHARINDEX('IdDiligenceRcs=', Parametre ))), 'IdDiligenceRcs=', '')
                    ELSE -1
                    END
                FROM rcs.Demande as dmndRel
                WHERE dmndRel.Id = v2.DEMANDE_EDITION.DMNED_ID_DMND)
            INNER JOIN rcs.Relance ON rcs.Relance.IdDiligence = rcs.Diligence.Id
            WHERE LettreRecommandee.Numero = @n AND LettreRecommandee.TypeLettre IS NOT NULL
        ) as lrars;
        """;

    private static async Task<int?> DiligenceAsync(SqlConnection baseGreffe, string numero, CancellationToken ct, SqlTransaction? tx = null)
    {
        await using var cmd = new SqlCommand(RequeteSurveillance, baseGreffe, tx);
        cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.NVarChar, 13) { Value = numero });
        // Comme LrarInfo.cs:243-249, la dernière diligence lue est retenue.
        await using var r = await cmd.ExecuteReaderAsync(ct);
        int? id = null;
        while (await r.ReadAsync(ct)) id = r.GetInt32(0);
        return id;
    }

    /// <summary>SuiviEnveloppe.GetTypeDateRIG (SuiviEnveloppe.cs:43-51) : le type de date du code, null s'il n'en a pas.</summary>
    private static async Task<string?> TypeDateAsync(SqlConnection plieuse, string code, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT TOP (1) SVECS_TYPE_DATE_RIG FROM dbo.SUIVI_ENVELOPPE_CODE_STATUT WHERE SVECS_CODE_STATUT = @c;", plieuse);
        cmd.Parameters.Add(new SqlParameter("@c", SqlDbType.VarChar, 40) { Value = code });
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    /// <summary>
    /// Entrant :220-236 : aucun autre statut de l'enveloppe, strictement posterieur, qui ne soit ni l'avis de reception disponible
    /// (PODDSP, SuiviEnveloppe.cs:26), ni un statut d'Amitel (AMI*, :29-33), ni LIVREO (:28), ni un acheminement tardif (AARCFM, V2
    /// ae2c2f5fe, demande 2060 : il ne contredit pas la remise).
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
                && code.ToUpperInvariant() is not ("LIVREO" or "AARCFM")) return false;
        }
        return true;
    }

    /// <summary>LrarDemat.GetListeLrarDematByNumLRAR puis IsSameDataAs (LrarDemat.cs:94-99, :122-127) : la lettre a-t-elle deja ce statut, depose le meme jour ? Le code se compare a la casse pres, comme la V2 (« livreo » n'est pas « LIVREO »).</summary>
    private static async Task<bool> DematExisteAsync(SqlConnection baseGreffe, SqlTransaction tx, string numero, string code, DateTime? dateDepot, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) 1 FROM edi.StatutRecommande AS s JOIN edi.LettreRecommandee AS l ON l.Id = s.IdLettreRecommandee
            WHERE l.Numero = @n AND l.TypeLettre IS NOT NULL AND s.CodeStatut = @code COLLATE Latin1_General_BIN2 AND (s.DateDepot = @depot OR (s.DateDepot IS NULL AND @depot IS NULL));
            """, baseGreffe, tx);
        cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.NVarChar, 13) { Value = numero });
        cmd.Parameters.Add(new SqlParameter("@code", SqlDbType.NVarChar, 40) { Value = code });
        cmd.Parameters.Add(new SqlParameter("@depot", SqlDbType.Date) { Value = (object?)dateDepot ?? DBNull.Value });
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    /// <summary>Le statut que La Poste donne a la lettre. Un code que le greffe ne connait pas encore entre dans sa liste, sous son propre nom : La Poste en ajoute sans prevenir.</summary>
    private static async Task EcrireStatutAsync(SqlConnection baseGreffe, SqlTransaction tx, string numero, string code, DateTime? depot, DateTime? changement, string? site,
        DateTime? enregistrement, DateTime recu, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            INSERT INTO edi.CodeStatutPoste (Code, Libelle) SELECT @code, @code WHERE NOT EXISTS (SELECT 1 FROM edi.CodeStatutPoste WHERE Code = @code);
            INSERT INTO edi.StatutRecommande (IdLettreRecommandee, CodeStatut, DateDepot, DateStatut, Site, EnregistreLe, RecuLe)
            SELECT Id, @code, @depot, @changement, @site, @enregistrement, @recu FROM edi.LettreRecommandee WHERE Numero = @n AND TypeLettre IS NOT NULL;
            """, baseGreffe, tx);
        cmd.Parameters.Add(new SqlParameter("@code", SqlDbType.NVarChar, 40) { Value = code });
        cmd.Parameters.Add(new SqlParameter("@depot", SqlDbType.Date) { Value = (object?)depot ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@changement", SqlDbType.DateTime2) { Value = (object?)changement ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@site", SqlDbType.NVarChar, 30) { Value = (object?)site ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@enregistrement", SqlDbType.DateTime2) { Value = (object?)enregistrement ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@recu", SqlDbType.DateTime2) { Value = recu });
        cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.NVarChar, 13) { Value = numero });
        await cmd.ExecuteNonQueryAsync(ct);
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
        cmd.Parameters.Add(new SqlParameter("@nom", SqlDbType.NVarChar, 80) { Value = nom });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.NVarChar, 40) { Value = greffe });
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
        cmd.Parameters.Add(new SqlParameter("@nom", SqlDbType.NVarChar, 80) { Value = ParametreCodesConserves });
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

    /// <summary>Le dossier ou La Poste (ou sa copie) depose les ZIP des preuves de depot et des accuses. Vide : aucun fichier n'est pris.</summary>
    public const string CleDossierPreuves = "Echanges:Lrar:DossierPreuves";

    public string Nom => NomTraitement;

    string ITachePlanifiee.Traitement => NomTraitement;

    private readonly string? dossierPreuves = string.IsNullOrWhiteSpace(configuration[CleDossierPreuves]) ? null : configuration[CleDossierPreuves]!.Trim();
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

    /// <summary>Prend les ZIP deposes, tous greffes meles, au premier passage venu : les pieces des greffes actifs deviennent des flux, chacun
    /// les integre a son passage. Un ZIP pris va dans « Traités », un doublon ou un fichier illisible dans « Rejetés ». Rend les erreurs.</summary>
    public async Task<IReadOnlyList<string>> RecevoirAsync(SqlConnection plieuse, SqlConnection cn, SqlConnection parametres, CancellationToken ct)
    {
        var erreurs = new List<string>();
        if (dossierPreuves is null || !Directory.Exists(dossierPreuves)) return erreurs;
        var gagi = EnvoiLrar.GreffesGagi(configuration);
        async Task<bool> Gagi(SqlTransaction tx, RetoursLrar.PieceGagi p, CancellationToken jeton)
        {
            if (!gagi.Contains(p.Greffe)) return false;
            await PlieuseGagi.GarderPreuveAsync(plieuse, cn, tx, p, DateTime.Now, jeton);
            return true;
        }
        foreach (var fichier in Directory.EnumerateFiles(dossierPreuves, "*.zip").Order(StringComparer.OrdinalIgnoreCase).ToList())
        {
            ct.ThrowIfCancellationRequested();
            var nom = Path.GetFileName(fichier);
            byte[] octets;
            // Encore en cours de depot : le passage suivant le prendra.
            try { octets = await File.ReadAllBytesAsync(fichier, ct); } catch (IOException) { continue; }
            var bilan = await RetoursLrar.RecevoirZipAsync(plieuse, cn, parametres, nom, octets, fichier, EstActif, Gagi, DateTime.Now, ct);
            log.LogInformation("Fichier La Poste {Fichier} : {Pieces} pièces prises, {Autres} d'autres greffes, {Erreurs} illisibles{Doublon}",
                nom, bilan.Pieces, bilan.AutresGreffes, bilan.Erreurs.Count, bilan.Doublon ? ", doublon écarté" : "");
            erreurs.AddRange(bilan.Erreurs.Select(e => $"{nom} : {e}"));
            var rangement = Path.Combine(dossierPreuves, bilan.Doublon || (bilan.Pieces == 0 && bilan.Erreurs.Count > 0) ? DematControlePieces.DossierRejetes : DematControlePieces.DossierTraites);
            Directory.CreateDirectory(rangement);
            File.Move(fichier, Path.Combine(rangement, nom), overwrite: true);
        }
        return erreurs;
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
            var receptions = await RecevoirAsync(plieuse, cn, baseGreffe, ct);
            var bilan = await RetoursLrar.PasserAsync(plieuse, cn, baseGreffe, greffe, depuis, () => DateTime.Now, ct, log: log);
            var suivies = await RetoursLrar.SuivreAsync(plieuse, baseGreffe, greffe, DateTime.Now, ct);
            log.LogInformation("Suivi du centre d'impression, greffe {Greffe} : {Suivies} éditions mises à jour", greffe, suivies);
            log.LogInformation("Retours La Poste, greffe {Greffe} : {Lus} statuts lus, {Extraits} flux extraits, {Introuvables} sans lettre ; {Integres} integres, "
                             + "{Attente} en attente, {Erreurs} en erreur ; {Remboursements} remboursements préparés localement",
                greffe, bilan.Lus, bilan.Extraits, bilan.LrarIntrouvables, bilan.Integres, bilan.EnAttente, bilan.EnErreur, bilan.RemboursementsNonRepris);
            foreach (var erreur in receptions.Concat(bilan.Erreurs))
                await journal.EcrireAsync(new ErreurAEcrire(Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, greffe, null, supervision.Site,
                    $"traitement {NomTraitement}", null, erreur, null, DateTime.UtcNow), CancellationToken.None);
            log.LogInformation("Retours La Poste : {Nombre} renvois préparés localement", bilan.PlisPerdusDeSurveillance.Count);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Le centre d'impression ou le greffe ne repond pas : rien n'est note traite ; le passage suivant reprend tout.
            await journal.EcrireAsync(ErreurAEcrire.Depuis(e, Suivis.Nouveau(), NiveauxErreur.Erreur, OriginesErreur.Traitement, element.CodeGreffe, null,
                supervision.Site, $"traitement {NomTraitement}"), CancellationToken.None);
        }
    }
}
