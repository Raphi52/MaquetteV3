using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Demandes;

/// <summary>La demande creee : son identifiant (DMND_ID_DMND), son numero (DMND_NUM_DEMANDE) et son affaire (DMND_ID_AFFRE).</summary>
public sealed record DemandeDuGreffe(int Id, string Numero, int IdAffaire);

/// <summary>
/// LE POINT D'ENTREE DES LOTS QUI CREENT OU RATTACHENT UNE DEMANDE (plan « Reconstruction de RIG — phase 3 » : lot 6 arrivees, lot 7
/// affaires ; decision notee au plan par le lot 2). Appele DANS le geste de l'appelant (GesteEnCours : sa transaction, son journal) :
/// la demande creee ou rattachee se retrouve ensuite telle quelle dans l'ecran « Demandes » (recherche, fiche, rapport general,
/// reprise : ModuleDemandes).
///   - <see cref="CreerAsync"/> : la demande d'un geste, par le chemin commun du socle (CreationV2.CreerDemandeAvecArriveeAsync :
///     numero DMD, affaire neuve, arrivee AUT, categorie, agent, ligne du rapport general -- Demande.CreateDemande, Demande.cs:476-517),
///     puis son nom et son dossier (DMND_NOM, DMND_NUM_INDICATIF) ;
///   - <see cref="RattacherAffaireAsync"/> : la rattacher a une autre affaire (Demande.ChangementAffaire, Demande.cs:2013-2019).
/// </summary>
public static class DemandesDuGreffe
{
    /// <summary>
    /// Cree la demande du geste au traitement <paramref name="codeProcessus"/> et a l'etat <paramref name="etat"/> (« Q » : elle reste
    /// ouverte, sa session du rapport aussi ; un autre etat la close), nommee <paramref name="nom"/> sur le dossier <paramref name="dossier"/>.
    /// Rend la demande, ou le refus de la numerotation (le geste est alors annule en entier).
    /// </summary>
    public static async Task<(DemandeDuGreffe? Demande, string? Refus)> CreerAsync(GesteEnCours geste, string codeProcessus, string etat,
                                                                                 string nom, string? dossier, CancellationToken ct)
    {
        var (demande, refus) = await CreationV2.CreerDemandeAvecArriveeAsync(geste, codeProcessus, etat, ct);
        if (demande is null) return (null, refus);
        await geste.EcrireAsync("""
            UPDATE v2.DEMANDE SET DMND_NOM = NULLIF(LEFT(@nom, 255), ''), DMND_NUM_INDICATIF = NULLIF(LEFT(@dossier, 14), ''),
                                  DMND_DATE_MODIFICATION = @maintenant
            WHERE DMND_ID_DMND = @id
            """, ct, new SqlParameter("@nom", nom.Trim()), new SqlParameter("@dossier", dossier?.Trim() ?? ""),
            new SqlParameter("@maintenant", geste.Maintenant), new SqlParameter("@id", demande.Id));
        return (new DemandeDuGreffe(demande.Id, demande.Numero, demande.IdAffaire), null);
    }

    /// <summary>
    /// Rattache la demande <paramref name="numeroDemande"/> a l'affaire <paramref name="idAffaire"/> (Demande.ChangementAffaire) : l'ancienne
    /// affaire est deverrouillee, la nouvelle verrouillee a l'agent si la demande est en cours (VerrouillageAffaire ; une demande qui n'est
    /// pas en cours ne garde aucun verrou, puisque la V3 ecrit le geste d'un coup). Refus (rien d'ecrit) : demande ou affaire absente,
    /// affaire verrouillee par un autre agent (« Vous ne pouvez pas ouvrir le processus car l'affaire {0} est verrouillee par {1}. »,
    /// Affaire.cs:236). Rend la trace du journal a ajouter a celles du geste.
    /// </summary>
    public static async Task<(TraceGeste? Trace, string? Refus)> RattacherAffaireAsync(GesteEnCours geste, string numeroDemande, int idAffaire,
                                                                                       CancellationToken ct)
    {
        int id;
        int? ancienne;
        bool enCours;
        await using (var r = await geste.LireAsync(
                         "SELECT DMND_ID_DMND, DMND_ID_AFFRE, DMND_EN_COURS FROM v2.DEMANDE WITH (UPDLOCK) WHERE DMND_NUM_DEMANDE = @n", ct,
                         new SqlParameter("@n", numeroDemande.Trim())))
        {
            if (!await r.ReadAsync(ct)) return (null, $"Demande introuvable dans la base du greffe ({numeroDemande.Trim()}).");
            id = Convert.ToInt32(r["DMND_ID_DMND"], CultureInfo.InvariantCulture);
            ancienne = r["DMND_ID_AFFRE"] as int?;
            enCours = r["DMND_EN_COURS"] is true;
        }
        if (ancienne == idAffaire) return (null, $"La demande {numeroDemande.Trim()} est déjà rattachée à l'affaire {idAffaire}.");
        int? moi;
        await using (var r = await geste.LireAsync("SELECT IdV2 FROM soc.Compte WHERE CompteWindows = @c", ct,
                         new SqlParameter("@c", geste.Agent.CompteWindows)))
            moi = await r.ReadAsync(ct) && r["IdV2"] is int v ? v : null;
        int? verrou;
        string? par;
        await using (var r = await geste.LireAsync("""
            SELECT a.AFFRE_ID_UTLST_EN_COURS, (SELECT TOP (1) c.CompteWindows FROM soc.Compte AS c WHERE c.IdV2 = a.AFFRE_ID_UTLST_EN_COURS ORDER BY c.Id) AS Par
            FROM v2.AFFAIRE AS a WITH (UPDLOCK) WHERE a.AFFRE_ID_AFFRE = @a
            """, ct, new SqlParameter("@a", idAffaire)))
        {
            if (!await r.ReadAsync(ct)) return (null, $"Affaire introuvable dans la base du greffe ({idAffaire}).");
            verrou = r["AFFRE_ID_UTLST_EN_COURS"] as int?;
            par = r["Par"] as string;
        }
        if (verrou is { } v2 && v2 != moi)
            return (null, $"Vous ne pouvez pas ouvrir le processus car l'affaire {idAffaire} est verrouillée par {par ?? $"l'utilisateur {v2}"}.");

        if (ancienne is { } a0)
            await geste.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_ID_UTLST_EN_COURS = NULL WHERE AFFRE_ID_AFFRE = @a AND AFFRE_ID_UTLST_EN_COURS IS NOT NULL",
                ct, new SqlParameter("@a", a0));
        await geste.EcrireAsync("UPDATE v2.DEMANDE SET DMND_ID_AFFRE = @a, DMND_DATE_MODIFICATION = @m WHERE DMND_ID_DMND = @id", ct,
            new SqlParameter("@a", idAffaire), new SqlParameter("@m", geste.Maintenant), new SqlParameter("@id", id));
        if (enCours && moi is { } agent)
            await geste.EcrireAsync("UPDATE v2.AFFAIRE SET AFFRE_ID_UTLST_EN_COURS = @u WHERE AFFRE_ID_AFFRE = @a", ct,
                new SqlParameter("@u", agent), new SqlParameter("@a", idAffaire));
        return (new TraceGeste("demande", $"la demande {numeroDemande.Trim()}", id.ToString(CultureInfo.InvariantCulture), "a modifie",
                               new { Affaire = ancienne }, new { Affaire = idAffaire }), null);
    }
}
