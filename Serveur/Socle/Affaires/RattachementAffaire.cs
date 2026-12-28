using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Demandes;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Affaires;

/// <summary>
/// TRA-006 — RATTACHER UNE DEMANDE A L'AFFAIRE TROUVEE (« Valider » de « Recherche Affaire » : PROC_RECHAFF.DoValider, PROC_RECHAFF.cs:33-66 ;
/// la fenetre VB6 qu'il remplace, frmFusion.frm, CmdValider_Click :472-576 et Fusionner :1175-1322). Joue DANS le geste de l'appelant
/// (GesteEnCours : une transaction, le journal ecrit par EcrivainsEcrans.JouerAsync) ; tous les controles passent avant la premiere ecriture.
///
/// REFUS (rien d'ecrit) : la demande ou l'affaire absente ; la demande deja dans cette affaire (« La demande {0} est déjà dans l'affaire
/// sélectionnée », PROC_RECHAFF.cs:41) ; une demande d'avoir (frmFusion :653-667, « Il est impossible de déplacer une demande d'avoir. ») ;
/// l'affaire choisie tenue par un agent (« L'affaire sélectionnée est actuellement verrouillée par NOM Prenom (ABREGE) », PROC_RECHAFF.cs:44-46,
/// « acturellement » corrige) ; l'affaire quittee ou choisie liee a l'INPI (un montant INPI : IsAffINPI, frmFusion :1490-1503) sans la fonction
/// EXPCOMPTA (frmFusion :1194-1235, son message).
/// CE QUI S'ECRIT : l'affaire quittee n'avait que cette demande -> ses ventilations suivent (PROC_RECHAFF.cs:49-54, frmFusion :1276-1279) ;
/// les articles de la demande passent a l'affaire choisie (:55-58, « UPDATE article_utilise … Where ARTUT_NUM_DEMANDE », frmFusion :1281-1284) ;
/// puis la demande, par le point d'entree commun des demandes (DemandesDuGreffe.RattacherAffaireAsync, lot 2 : DMND_ID_AFFRE, l'ancienne
/// affaire deverrouillee, la nouvelle verrouillee a l'agent si la demande est en cours).
/// NON REPRIS (nomme) : la confirmation « Confirmez-vous le déplacement… » (frmFusion :1238-1248) est celle de l'ecran (bouton « Rattacher »).
/// </summary>
public static class RattachementAffaire
{
    /// <summary>Le nom de l'ecran au journal des gestes.</summary>
    public const string Ecran = "Recherche d'affaire";

    public const string Avoir = "Il est impossible de déplacer une demande d'avoir.";
    public const string Inpi = "La demande en cours est liée à l'INPI. Vous n'avez pas les droits nécessaires pour faire ce déplacement.";

    /// <summary>Le nom d'une demande d'avoir (frmFusion :655 : « Left(DMND_NOM, 21) = "Avoir de la facture N" »).</summary>
    private const string PrefixeAvoir = "Avoir de la facture N";

    public static async Task<IssueGeste> JouerAsync(GesteEnCours geste, RattachementDemande q, bool droitInpi, CancellationToken ct)
    {
        var numero = (q.Demande ?? "").Trim().ToUpperInvariant();
        if (numero.Length == 0) return IssueGeste.Refuser("Choisissez la demande à rattacher.");
        var cible = q.Affaire;

        int? source;
        string nom;
        await using (var r = await geste.LireAsync("SELECT IdAffaire AS DMND_ID_AFFRE, Nom AS DMND_NOM FROM rcs.Demande WITH (UPDLOCK) WHERE NumeroDemande = @n", ct,
                         new SqlParameter("@n", numero)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser($"Demande introuvable dans la base du greffe ({numero}).");
            source = r["DMND_ID_AFFRE"] as int?;
            nom = r["DMND_NOM"] as string ?? "";
        }
        var inpi = await ColonneInpiAsync(geste, ct);
        int? verrou;
        string? par;
        bool cibleInpi;
        await using (var r = await geste.LireAsync($"""
            SELECT a.AFFRE_ID_UTLST_EN_COURS, {(inpi ? "CONVERT(bit, CASE WHEN a.AFFRE_INPI_MONTANT_TTC IS NULL THEN 0 ELSE 1 END)" : "CONVERT(bit, 0)")} AS Inpi,
                   (SELECT TOP (1) CONCAT(k.Nom, ' ', k.Prenom, ' (', k.Abrege, ')') FROM soc.Compte AS k WHERE k.IdV2 = a.AFFRE_ID_UTLST_EN_COURS ORDER BY k.Id) AS Par
            FROM v2.AFFAIRE AS a WITH (UPDLOCK) WHERE a.AFFRE_ID_AFFRE = @a
            """, ct, new SqlParameter("@a", cible)))
        {
            if (!await r.ReadAsync(ct)) return IssueGeste.Refuser($"Affaire introuvable dans la base du greffe ({cible}).");
            verrou = r["AFFRE_ID_UTLST_EN_COURS"] as int?;
            par = r["Par"] as string;
            cibleInpi = r["Inpi"] is true;
        }
        if (source == cible) return IssueGeste.Refuser($"La demande {numero} est déjà dans l'affaire sélectionnée");
        if (nom.StartsWith(PrefixeAvoir, StringComparison.Ordinal)) return IssueGeste.Refuser(Avoir);
        if (verrou is { } v)
            return IssueGeste.Refuser($"L'affaire sélectionnée est actuellement verrouillée par {par ?? $"l'utilisateur n° {v}"}");
        if (!droitInpi && (cibleInpi || (inpi && source is { } s0 && await AffaireInpiAsync(geste, s0, ct)))) return IssueGeste.Refuser(Inpi);

        var ventilations = 0;
        if (source is { } s)
        {
            int demandes;
            await using (var r = await geste.LireAsync("SELECT COUNT(*) FROM rcs.Demande WHERE IdAffaire = @a", ct, new SqlParameter("@a", s)))
                demandes = await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
            if (demandes == 1)
                ventilations = await geste.EcrireAsync("UPDATE v2.VENTILATION SET VENTI_ID_AFFRE = @n WHERE VENTI_ID_AFFRE = @a", ct,
                    new SqlParameter("@n", cible), new SqlParameter("@a", s));
        }
        var articles = await geste.EcrireAsync("UPDATE v2.ARTICLE_UTILISE SET ARTUT_ID_AFFRE = @n WHERE ARTUT_NUM_DEMANDE = @d", ct,
            new SqlParameter("@n", cible), new SqlParameter("@d", numero));
        var (trace, refus) = await DemandesDuGreffe.RattacherAffaireAsync(geste, numero, cible, ct);
        if (trace is null) return IssueGeste.Refuser(refus ?? $"La demande {numero} n'a pas pu être rattachée.");

        var suite = string.Join(", ", new[]
        {
            articles > 0 ? (articles > 1 ? $"{articles} articles suivent" : "1 article suit") : null,
            ventilations > 0 ? (ventilations > 1 ? $"{ventilations} ventilations suivent" : "1 ventilation suit") : null,
        }.OfType<string>());
        var message = $"Demande {numero} rattachée à l'affaire {cible}" + (source is { } a0 ? $" (elle était dans l'affaire {a0})" : "")
                      + (suite.Length > 0 ? $" ; {suite}." : ".");
        return IssueGeste.Ecrit(message, [numero], trace with { Apres = new { Affaire = cible, Articles = articles, Ventilations = ventilations } });
    }

    private static async Task<bool> ColonneInpiAsync(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT CASE WHEN COL_LENGTH('v2.AFFAIRE', 'AFFRE_INPI_MONTANT_TTC') IS NULL THEN 0 ELSE 1 END", ct);
        return await r.ReadAsync(ct) && Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) == 1;
    }

    private static async Task<bool> AffaireInpiAsync(GesteEnCours geste, int affaire, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT AFFRE_INPI_MONTANT_TTC FROM v2.AFFAIRE WHERE AFFRE_ID_AFFRE = @a", ct, new SqlParameter("@a", affaire));
        return await r.ReadAsync(ct) && !r.IsDBNull(0);
    }
}
