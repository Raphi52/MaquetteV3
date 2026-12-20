using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using static RigV3.Serveur.Socle.EcransMain.LectureDemandes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// Ce qui attend un agent, pour le widget « Mes tâches du jour » de l'accueil (Pont/WidgetsAccueil.cs). LECTURE SEULE (LectureV2) :
/// v2.DEMANDE, copie telle quelle, et les fiches reprises.
///
/// SOURCE (ancien RIG) : RIG v2 n'a pas de liste de tâches. Ce que son accueil montre À UN AGENT, ce sont ses vingt dernières demandes
/// (PROC_ACCUEIL\FORM_ACCUEIL.cs:2321-2354, « DMND_ID_UTLST = utilisateur courant », de tout état) ; la liste d'ici en garde celles
/// qui attendent un geste. Ses « alertes utilisateur » (ALERTE_UTILISATEUR) n'y sont pas : seule la saisie des actualités en crée
/// (ETP_SAISIE_NEWS.cs), le widget « Actualités du greffe » les montre déjà.
///
/// CE QUI ATTEND (Demande.cs:21-42, eEtatDemande), par agent (DMND_ID_UTLST, sa fiche soc.Compte.IdV2) :
///   - en cours (DMND_EN_COURS) : ouverte à son nom et pas refermée, « terminer » ;
///   - interrompue (I) : « reprendre » ;
///   - arrivée (A) ou qualifiée (Q) : « traiter » ;
///   - en réclamation (N) depuis plus de quinze jours : « relancer » -- le seuil des alertes « En réclamations > 15 jours » du greffe
///     (Alertes accueil v2 Rig, n° 33 ; CategorieAlerteATraiter.cs). Avant, c'est au déclarant de répondre.
/// Une demande en attente (W), réservée (R), refusée (O), terminée (T), validée (V) ou supprimée (X) n'attend rien de lui.
/// DEPUIS : la création ; pour I et N, la dernière modification (DMND_DATE_MODIFICATION, vide sur une demande que la V3 a écrite) : une
/// réclamation envoyée hier sur une demande de mars n'est pas en retard.
/// SANS AGENT, « prendre » : les demandes A ou Q sans DMND_ID_UTLST, hors commandes web (CMD_WEB), qui ont leur file et leur écran ;
/// après les siennes.
/// FENÊTRES : un an pour les siennes, quatre-vingt-dix jours pour celles de personne (RIG_DEV garde des demandes ouvertes depuis 2001).
/// </summary>
public static class LectureTaches
{
    /// <summary>Au plus autant de lignes : une journée de travail, pas une extraction.</summary>
    public const int Plafond = 100;
    /// <summary>Une réclamation se relance au-delà.</summary>
    public const int JoursAvantRelance = 15;
    public const int JoursDeLAgent = 365, JoursSansAgent = 90;

    private const string Requete = """
        SELECT TOP (@plafond) t.*, COUNT(*) OVER () AS Total
        FROM (SELECT d.DMND_ID_DMND, d.DMND_NUM_DEMANDE, d.DMND_NOM, d.DMND_NUM_INDICATIF, d.DMND_CODE_PROSS, f.Libelle AS ProcessusLibelle,
                     CASE WHEN d.DMND_ID_UTLST IS NULL THEN 'P' WHEN d.DMND_EN_COURS = 1 THEN 'C' ELSE d.DMND_ETAT_DEMANDE END AS Etat,
                     CASE WHEN d.DMND_EN_COURS = 0 AND d.DMND_ETAT_DEMANDE IN ('I', 'N')
                          THEN ISNULL(d.DMND_DATE_MODIFICATION, d.DMND_DATE_CREATION) ELSE d.DMND_DATE_CREATION END AS Depuis
              FROM v2.DEMANDE AS d
              LEFT JOIN soc.Fonction AS f ON f.Code = d.DMND_CODE_PROSS
              WHERE (d.DMND_ID_UTLST = (SELECT u.IdV2 FROM soc.Compte AS u WHERE u.Id = @agent) AND d.DMND_DATE_CREATION >= @depuis
                     AND (d.DMND_EN_COURS = 1 OR d.DMND_ETAT_DEMANDE IN ('A', 'Q', 'I', 'N')))
                 OR (d.DMND_ID_UTLST IS NULL AND d.DMND_DATE_CREATION >= @sansAgent AND d.DMND_EN_COURS = 0
                     AND d.DMND_ETAT_DEMANDE IN ('A', 'Q') AND ISNULL(d.DMND_CODE_PROSS, '') <> 'CMD_WEB')) AS t
        WHERE t.Etat <> 'N' OR t.Depuis < @relance
        ORDER BY CASE t.Etat WHEN 'P' THEN 1 ELSE 0 END, t.Depuis, t.DMND_ID_DMND
        """;

    // Une proposition n’est pas encore une formalité. Elle rejoint les tâches de son destinataire
    // avec le numéro de dossier que le widget ouvre, sans fabriquer de demande dans v2.DEMANDE.
    private const string Corrections = """
        SELECT TOP (@plafond) m.Id, m.Numero, m.Processus, m.DeposeeLe, COUNT(*) OVER () AS Total
        FROM soc.ModificationDossier m
        WHERE m.Destinataire = @agent AND m.Accord IS NULL
          AND EXISTS (SELECT 1 FROM soc.Droit d WHERE d.IdCompte = @agent AND d.Fonction = m.Processus)
          AND EXISTS (SELECT 1 FROM soc.Droit d WHERE d.IdCompte = @agent AND d.Fonction IN ('VDOSSIER','VGED'))
        ORDER BY m.DeposeeLe, m.Id
        """;

    /// <summary>Ce qui attend l'agent <paramref name="agent"/> (soc.Compte.Id) le jour <paramref name="jour"/>.</summary>
    public static async Task<TachesLues> LireAsync(SqlConnection baseGreffe, int agent, DateTime jour, CancellationToken ct, int plafond = Plafond)
    {
        static SqlParameter Date(string nom, DateTime d) => new(nom, SqlDbType.DateTime) { Value = d.Date };
        var lignes = new List<TacheLue>();
        var total = 0;
        await using (var lu = await LectureV2.LireAsync(baseGreffe, Requete, ct, new SqlParameter("@plafond", SqlDbType.Int) { Value = plafond },
                         new SqlParameter("@agent", SqlDbType.Int) { Value = agent }, Date("@depuis", jour.AddDays(-JoursDeLAgent)), Date("@sansAgent", jour.AddDays(-JoursSansAgent)), Date("@relance", jour.AddDays(-JoursAvantRelance))))
            while (await lu.ReadAsync(ct))
            {
                total = Convert.ToInt32(lu["Total"], CultureInfo.InvariantCulture);
                lignes.Add(new TacheLue(Chaine(lu, "DMND_NUM_DEMANDE"), Chaine(lu, "DMND_NOM"), Chaine(lu, "DMND_NUM_INDICATIF"), Chaine(lu, "DMND_CODE_PROSS"),
                    Chaine(lu, "ProcessusLibelle") is { Length: > 0 } libelle ? libelle : Chaine(lu, "DMND_CODE_PROSS"),
                    Chaine(lu, "Etat") switch { "C" => GestesTache.Terminer, "I" => GestesTache.Reprendre, "N" => GestesTache.Relancer, "P" => GestesTache.Prendre, _ => GestesTache.Traiter },
                    (DateTime)lu["Depuis"]));
            }
        var corrections = new List<TacheLue>();
        await using (var lu = await LectureV2.LireAsync(baseGreffe, Corrections, ct, new SqlParameter("@plafond", plafond),
                         new SqlParameter("@agent", agent)))
            while (await lu.ReadAsync(ct))
            {
                if (corrections.Count == 0) total += (int)lu["Total"];
                var numero = Chaine(lu, "Numero");
                corrections.Add(new TacheLue($"RCS-{lu["Id"]}", $"Modification du dossier {numero}", numero, Chaine(lu, "Processus"),
                    "Validation du KBIS", GestesTache.Traiter, (DateTime)lu["DeposeeLe"]));
            }
        return new TachesLues([.. corrections.Concat(lignes).Take(plafond)], total);
    }
}
