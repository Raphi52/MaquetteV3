using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LE VERROU DE RIG v2 sur un objet (instance, procedure collective, mesure... : tout ISqlLockableByDemande), lu dans la
/// base V3 du greffe (rcs.Demande, rcs.DemandeObjet). Plan « RIG v3 100 % fonctionnel »,
/// lot 2, 26/11/2026 : un lecteur de fiche (point 8 de LecteurEcran.cs) ouvre en LECTURE SEULE un objet verrouille, et
/// son ecrivain REFUSE de l'ecrire, au message de RIG v2.
///
/// SOURCE (ancien RIG) : Outils\DLL\RigMetier\Demande\ISqlLockable.cs:14-19 -- l'objet est verrouille par une AUTRE demande
/// liee par DOSSIER_DEMANDE (code sequenceur de l'objet, valeur = son identifiant) qui est en cours ou en attente,
/// interrompue ou en reclamation : Demande.GetOldLock, Demande.cs:1290-1316
///   « where dssdm_valeur_sequenceur = &lt;id&gt; and dssdm_code_sequenceur = &lt;sequenceur&gt;
///     and (dmnd_en_cours = 1 or dmnd_etat_demande in ('W','I','N')) ».
/// La V3 n'a pas de demande en cours a exclure (aucune n'est ouverte par la V3) : toute demande qui repond verrouille.
/// Plusieurs repondent : la V2 prend la premiere que rend le serveur (« new Demande(sql) », sans ORDER BY) ; la V3 prend la
/// plus ancienne (DMND_ID_DMND), pour un message stable.
///
/// LE MESSAGE : celui que l'agent lit dans RIG v2 a la selection, OPE_SELECT_ENTITE_JUDICIAIRE.cs:122
/// « &lt;Type&gt; bloquée &lt;msg&gt; », msg = Demande.cs:1315 « (¤&lt;n° demande&gt;¤), demande [en ]"&lt;etat&gt;" : &lt;code processus&gt; par
/// &lt;utilisateur&gt; », etat = « En cours » si DMND_EN_COURS, sinon le libelle ecran de ETAT_DEMANDE ; « en » devant une
/// reclamation (N) ou un refus (O) (Demande.cs:1309-1311). Les ¤ marquent dans RIG v2 un numero cliquable : la V3 les retire.
/// </summary>
public static class VerrouDemandeV2
{
    private static string Requete(string nature, string verrou) => $"""
        SELECT TOP (1) d.NumeroDemande AS DMND_NUM_DEMANDE, d.EstEnCours AS DMND_EN_COURS, d.Etat AS DMND_ETAT_DEMANDE, d.CodeFonction AS DMND_CODE_PROSS, d.NomAgent AS DMND_NOM_UTILISATEUR,
               e.Libelle AS EtatLibelle
        FROM rcs.Demande AS d{verrou}
        JOIN rcs.DemandeObjet AS dd ON dd.IdDemande = d.Id
        LEFT JOIN {DemandesRcs.Etats} AS e ON e.Code = d.Etat
        WHERE dd.{DemandesRcs.ColonneDe(nature)} = @valeur
          AND (d.EstEnCours = 1 OR d.Etat IN ('W', 'I', 'N'))
        ORDER BY d.Id
        """;

    /// <summary>
    /// Le motif du verrou de l'objet <paramref name="valeur"/> (son identifiant) de nature <paramref name="nature"/> (<see cref="DemandesRcs"/>),
    /// au message de RIG v2 (« Instance bloquée (26000000123), demande "En cours" : MJUD par DUPONT ») ; null s'il est libre.
    /// <paramref name="transaction"/> : celle du geste qui va l'ecrire (le verrou se relit DANS la transaction).
    /// </summary>
    public static async Task<string?> MotifAsync(SqlConnection baseGreffe, SqlTransaction? transaction, string type, string nature,
                                                 string valeur, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(Requete(nature, transaction is null ? "" : " WITH (UPDLOCK, HOLDLOCK)"), baseGreffe, transaction);
        cmd.Parameters.AddWithValue("@valeur", int.Parse(valeur, System.Globalization.CultureInfo.InvariantCulture));
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        var etatCode = FormeLigne.Texte(r, "DMND_ETAT_DEMANDE");
        var enCours = r["DMND_EN_COURS"] is true;   // NOT NULL dans RIG_DEV ; un NULL vaut « pas en cours », comme le WHERE
        var etat = enCours ? "En cours" : FormeLigne.Texte(r, "EtatLibelle");
        var en = !enCours && etatCode is "N" or "O" ? "en " : "";
        return $"{type} bloquée ({FormeLigne.Texte(r, "DMND_NUM_DEMANDE")}), demande {en}\"{etat}\" : " +
               $"{FormeLigne.Texte(r, "DMND_CODE_PROSS")} par {FormeLigne.Texte(r, "DMND_NOM_UTILISATEUR")}";
    }
}
