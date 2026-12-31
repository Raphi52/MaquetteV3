using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.EcransMain;

/// <summary>
/// « Dossiers verrouillés » (PROC_VERROUS, web/src/ecrans/EcranVerrous.tsx) : les demandes de RIG v2 qui VERROUILLENT leurs
/// objets, lues dans la base V3 du greffe (rcs.Demande, rcs.DemandeObjet). LECTURE SEULE (LectureV2).
/// Plan « RIG v3 100 % fonctionnel », lot 9, 27/11/2026, sur la marche du lot 17.
///
/// SOURCE (ancien RIG) : il n'y a pas de procédure « verrous » dans RIG v2 (aucune fiche proc_verrous.md) ; la RÈGLE est celle
/// du verrou de RIG v2, déjà reprise pour les fiches (Serveur/Socle/EcransGeneres/VerrouDemandeV2.cs) :
/// Outils\DLL\RigMetier\Demande\ISqlLockable.cs:14-19 et Demande.GetOldLock (Demande.cs:1290-1316) -- un objet est verrouillé par
/// une demande liée par DOSSIER_DEMANDE qui est « en cours » ou en attente, interrompue ou en réclamation
/// (« dmnd_en_cours = 1 or dmnd_etat_demande in ('W','I','N') ») ; qui la tient : DMND_NOM_UTILISATEUR (le message de
/// Demande.cs:1315) ; son état : « En cours » si DMND_EN_COURS, sinon le libellé de ETAT_DEMANDE. Une demande sans objet lié ne
/// verrouille rien : elle n'est pas montrée.
/// ORDRE : la plus ancienne d'abord (date de création, puis identifiant) -- celle qui retient le plus longtemps.
/// Le filtre « Mon login » de l'écran (les demandes d'un autre agent) est appliqué par le pont (Pont/EcranVerrousBase.cs).
/// </summary>
public static class LectureVerrous
{
    /// <summary>Au plus autant de demandes (le plafond des écrans faits main).</summary>
    public const int Plafond = 500;

    private const string Requete = $"""
        SELECT TOP (@plafond) d.NumeroIndicatif AS DMND_NUM_INDICATIF, d.Nom AS DMND_NOM, d.NumeroDemande AS DMND_NUM_DEMANDE, d.CodeFonction AS DMND_CODE_PROSS, d.EstEnCours AS DMND_EN_COURS,
               e.Libelle AS EtatLibelle, d.Etat AS DMND_ETAT_DEMANDE, d.NomAgent AS DMND_NOM_UTILISATEUR, d.CreeLe AS DMND_DATE_CREATION, COUNT(*) OVER () AS Total
        FROM rcs.Demande AS d
        LEFT JOIN {DemandesRcs.Etats} AS e ON e.Code = d.Etat
        WHERE (d.EstEnCours = 1 OR d.Etat IN ('W', 'I', 'N'))
          AND EXISTS (SELECT 1 FROM rcs.DemandeObjet AS dd WHERE dd.IdDemande = d.Id AND dd.Nature IN ({DemandesRcs.Verrouillables}))
        ORDER BY d.CreeLe, d.Id
        """;

    /// <summary>Les demandes qui verrouillent, au plus <paramref name="plafond"/>.</summary>
    public static async Task<VerrousLus> LireAsync(SqlConnection baseGreffe, CancellationToken ct, int plafond = Plafond)
    {
        var lignes = new List<VerrouLu>();
        var total = 0;
        await using var r = await LectureV2.LireAsync(baseGreffe, Requete, ct, new SqlParameter("@plafond", plafond));
        while (await r.ReadAsync(ct))
        {
            total = Convert.ToInt32(r["Total"], System.Globalization.CultureInfo.InvariantCulture);
            var etat = r["DMND_EN_COURS"] is true ? "En cours"
                : FormeLigne.Texte(r, "EtatLibelle") is { Length: > 0 } libelle ? libelle : FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
            lignes.Add(new VerrouLu(FormeLigne.Texte(r, "DMND_NUM_INDICATIF").Trim(), TypesInscription.NomDeDemande(FormeLigne.Texte(r, "DMND_NOM")),
                FormeLigne.Texte(r, "DMND_NUM_DEMANDE").Trim(), FormeLigne.Texte(r, "DMND_CODE_PROSS"), etat,
                FormeLigne.Texte(r, "DMND_NOM_UTILISATEUR").Trim(), FormeLigne.DateDe(r, "DMND_DATE_CREATION")));
        }
        return new VerrousLus([.. lignes], total);
    }
}
