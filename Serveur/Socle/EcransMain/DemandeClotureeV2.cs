using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// La DEMANDE qu'un écran comptable de RIG v2 écrit pour tracer son geste, aussitôt close : Demande.CreateDemande(nom, indicatif,
/// codeProcessus, cnx).Cloturer(eEtatDemande.Validee, cnx) (Outils\DLL\RigMetier\Demande\Demande.cs:546, :725-760) -- numérotée dans
/// la série DMD (Demande.cs:493), sans affaire (une affaire seulement quand l'écran la donne : PROC_ENCAISS.cs:177), état « V », plus
/// en cours. Les gestes de la banque (OPE_BANQIDENTITE.cs:63/:73), du client (PROC_FCLIENT.cs:72-74), de l'encaissement
/// (PROC_ENCAISS.cs:173-177, :190) et de la comptabilisation (OPE_COMPTABILISATION.cs:316-337) l'écrivent ainsi. L'auteur
/// (DMND_NOM_UTILISATEUR) : « POSTE/login » comme RIG v2 (Demande.MajUtilisateur, Demande.cs:608 et :618 ; Appelant.AuteurV2, lot 54 du
/// plan-0b5d53ce : le nom affiché « Prénom Nom » qu'il portait avant n'est pas ce que RIG v2 écrit). Plan « RIG v3 complet, mesuré par le
/// banc du parcours complet », lot 12 (28/11/2026).
/// </summary>
internal static class DemandeClotureeV2
{
    // fix-ok: fichier neuf du lot 12 ; sa troisieme edition suit une cause mesuree dans le depot : GREFFE_PARAMETRE n'est pas une table
    // v2.* de la base V3 mais soc.ParametreGreffe (SOC-003_reglages.sql:6, :32 ; LecteurRelevesClients.cs:18-19, 500 mesure le 27/11).
    /// <summary>La demande écrite : son id et son numéro.</summary>
    internal sealed record Ecrite(int Id, string Numero);

    // fix-ok: cause mesuree (lot 15 du plan-0b5d53ce, 04/12/2026) -- EcrireAsync n'ecrivait que la ligne DEMANDE, alors que
    // Demande.CreateDemande (Demande.cs:480-517) pose aussi l'arrivee, la categorie, l'utilisateur (MajUtilisateur, :594-609) et la ligne du
    // rapport general, que Cloturer ferme (:738-752) : le socle CreationV2.EnregistrerDemandeAsync (lot 5) les ecrit, il est appele ici.
    // fix-ok: cause mesuree (lot 15, 04/12/2026) -- DMND_DATE_VALIDATION restait NULL : RIG v2 la pose par le declencheur
    // T_DEMANDE_VALIDATION_INS (BaseDeDonnées\RigDatabase\dbo\Tables\DEMANDE.sql:219-233) sur toute demande inseree a l'etat « V », que
    // la base V3 n'a pas ; elle est donc ecrite ici, comme EditionsV2.cs:78.
    /// <summary>Écrit la demande close <paramref name="nom"/> du processus <paramref name="codeProcessus"/>, avec ce que
    /// Demande.CreateDemande écrit autour d'elle (Demande.cs:480-517) : l'utilisateur RIG v2 de l'agent (DMND_ID_UTLST, MajUtilisateur,
    /// :594-609), puis l'arrivée AUT numérotée ARRD, la catégorie du processus et la ligne du rapport général close à « V » (Cloturer,
    /// :738-752) par CreationV2.EnregistrerDemandeAsync. Sa date de validation est celle de sa création : le déclencheur
    /// T_DEMANDE_VALIDATION_INS de RIG v2 (DEMANDE.sql:219-233) la pose à GETDATE() sur une demande insérée à « V ». Un refus d'une
    /// numérotation est rendu tel quel (rien n'est écrit : la transaction du geste est annulée).
    /// <paramref name="etat"/> : l'état où le moteur de RIG v2 la clôture (Demande.Cloturer(etat), Demande.cs:749-775 : plus en cours, ligne du
    /// rapport close à cet état) -- « V » le plus souvent ; « Q » (qualifiée) pour la fiche client, que PROC_FCLIENT crée par CreateDemande
    /// (état Q, Demande.cs:499) et que le moteur clôture dans son état (Processus.moteur.cs:470, :1217 ; RIG_DEV : 9 GCLIENT sur 9 à Q). Seule
    /// une demande « V » a une date de validation (le déclencheur T_DEMANDE_VALIDATION_INS ne vise que « V »). Lot 54 du plan-0b5d53ce.
    /// <paramref name="idArrivee"/> : l'arrivée d'une autre demande, reprise telle quelle -- un avoir garde celle de sa facture (AvoirV2.cs) ; null : une arrivée neuve.
    /// <paramref name="categorieDe"/> : le processus dont la demande prend la catégorie (« FACT » pour un avoir) ; null : le sien.
    /// <paramref name="modeArrivee"/> : le mode de l'arrivée neuve, « PTT » pour un processus du moteur VB6 (LettreDossier.cs).</summary>
    internal static async Task<(Ecrite? Demande, string? Refus)> EcrireAsync(GesteEnCours geste, string codeProcessus, string? nom, int? idAffaire,
                                                                              CancellationToken ct, string etat = "V", int? idArrivee = null, string? categorieDe = null, string modeArrivee = "AUT")
    {
        var (numero, refus) = await CreationV2.NumeroAsync(geste, "DMD", geste.Maintenant.Year, ct);
        if (numero is null) return (null, refus);
        var valeurs = new Dictionary<string, object?>
        {
            ["DMND_NUM_DEMANDE"] = numero, ["DMND_ETAT_DEMANDE"] = etat, ["DMND_CODE_PROSS"] = codeProcessus, ["DMND_DATE_CREATION"] = geste.Maintenant,
            ["DMND_DATE_VALIDATION"] = etat == "V" ? geste.Maintenant : null, ["DMND_EN_COURS"] = false, ["DMND_NOM_UTILISATEUR"] = geste.Agent.AuteurV2,
            ["DMND_NOM"] = nom is { Length: > 255 } ? nom[..255] : nom, ["DMND_ID_AFFRE"] = idAffaire,
        };
        if (await ColonneAsync(geste, "v2.DEMANDE", "DMND_ID_UTLST", ct) && await UtilisateurV2Async(geste, ct) is { } utilisateur)
            valeurs["DMND_ID_UTLST"] = utilisateur;
        var id = await CreationV2.InsererAsync(geste, "v2.DEMANDE", "DMND_ID_DMND", valeurs, ct);
        var (_, refusArrivee) = await CreationV2.EnregistrerDemandeAsync(geste, id, codeProcessus, etat, ct, idArrivee, categorieDe, modeArrivee);
        if (refusArrivee is not null) return (null, refusArrivee);
        return (new Ecrite(id, numero), null);
    }

    /// <summary>L'utilisateur RIG v2 de l'agent (soc.Compte.IdV2, repris de UTILISATEUR) ; null s'il n'en a pas.</summary>
    internal static async Task<int?> UtilisateurV2Async(GesteEnCours geste, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT IdV2 FROM soc.Compte WHERE Id = @agent", ct, new SqlParameter("@agent", geste.Agent.Id));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Vrai si la base du greffe porte la table <paramref name="table"/>.</summary>
    internal static Task<bool> TableAsync(GesteEnCours geste, string table, CancellationToken ct) => TableAsync(geste.Base, geste.Transaction, table, ct);

    /// <summary>Comme <see cref="TableAsync(GesteEnCours, string, CancellationToken)"/>, hors d'un geste (un extracteur du moteur commun).</summary>
    internal static async Task<bool> TableAsync(SqlConnection cn, SqlTransaction? tx, string table, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(cn, tx, "SELECT OBJECT_ID(@t)", ct, new SqlParameter("@t", table));
        return await r.ReadAsync(ct) && !r.IsDBNull(0);
    }

    /// <summary>
    /// La colonne <paramref name="colonne"/> de GREFFE_PARAMETRE de RIG v2, reprise une par ligne dans soc.ParametreGreffe (SOC-003,
    /// RepriseReglages.cs ; la base V3 n'a pas de v2.GREFFE_PARAMETRE : LecteurRelevesClients.cs:18-19) ; null si elle n'y est pas.
    /// </summary>
    internal static async Task<object?> ParametreGreffeAsync(GesteEnCours geste, string colonne, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("SELECT TOP (1) Valeur FROM soc.ParametreGreffe WHERE Colonne = @c", ct, new SqlParameter("@c", colonne));
        return await r.ReadAsync(ct) && !r.IsDBNull(0) ? r.GetValue(0) : null;
    }

    /// <summary>GRPAR_COMPTA_TRESO_USED : vrai sauf 0 en base (absent ou NULL : le DEFAULT 1 de RIG_DEV, GREFFE_PARAMETRE.sql:38).</summary>
    internal static async Task<bool> TresorerieAsync(GesteEnCours geste, CancellationToken ct)
        => await ParametreGreffeAsync(geste, "GRPAR_COMPTA_TRESO_USED", ct) is not { } v || Convert.ToBoolean(v, CultureInfo.InvariantCulture);

    /// <summary>Vrai si la base du greffe porte la colonne <paramref name="colonne"/> de <paramref name="table"/> (une table absente : faux).</summary>
    internal static Task<bool> ColonneAsync(GesteEnCours geste, string table, string colonne, CancellationToken ct)
        => ColonneAsync(geste.Base, geste.Transaction, table, colonne, ct);

    /// <summary>Comme <see cref="ColonneAsync(GesteEnCours, string, string, CancellationToken)"/>, hors d'un geste.</summary>
    internal static async Task<bool> ColonneAsync(SqlConnection cn, SqlTransaction? tx, string table, string colonne, CancellationToken ct)
    {
        await using var r = await LectureV2.LireAsync(cn, tx, "SELECT COL_LENGTH(@t, @c)", ct, new SqlParameter("@t", table), new SqlParameter("@c", colonne));
        return await r.ReadAsync(ct) && !r.IsDBNull(0);
    }

    /// <summary>La valeur saisie (blancs retirés) de la clé <paramref name="cle"/> du geste ; null si l'écran ne l'envoie pas.</summary>
    internal static string? Saisi(GesteEnCours geste, string cle)
        => geste.Demande.Valeurs.TryGetValue(cle, out var v) ? v?.Trim() : null;
}
