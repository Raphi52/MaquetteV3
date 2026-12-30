using System.Globalization;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;
using static RigV3.Serveur.Socle.Editions.DonneesEdition;

namespace RigV3.Serveur.Socle.Courriers;

/// <summary>
/// L'entite INSTANCE, une INSTANCE JUDICIAIRE (DMNED_VALEUR_ID_SOURCE = INSTN_ID_INSTN) : l'etape « Instance » du flux EDIT_INS de RIG v2, son
/// operation « Instance », avec les ULT que lisent les courriers divers d'une instance de RIG_DEV (maquettes LOT2_COURRIER_LIBRE,
/// LOT2_DMDE_PROVISION, lues le 20/12/2026 : « Instance-Instance-n° de rôle », « Instance-Instance-nom courant du dossier » ; 3801_ETIQUETTE_PC :
/// « Instance-Instance-Num role »). Trouve seul par le moteur commun (ExtracteursEdition) : TRA-013, lot 9 du plan-78e3a1ea.
/// ECART NOMME (docs\reconstruction\transverse-courriers.md) : les parties, l'audience a venir, le juge et le calendrier ne sont pas composes ;
/// une maquette qui les lit les a vides.
/// </summary>
internal sealed class ExtracteurInstance : IExtracteurEdition
{
    public string EntiteSource => "INSTANCE";

    public async Task<(IReadOnlyList<XElement>? Etapes, string? Motif)> ExtraireAsync(SqlConnection cn, SqlTransaction? tx, string idSource, CancellationToken ct)
    {
        if (!int.TryParse(idSource.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return (null, $"L'instance « {idSource} » n'est pas un identifiant de la base (INSTN_ID_INSTN).");
        await using var cmd = new SqlCommand("""
            SELECT Id AS INSTN_ID_INSTN, NumeroRole AS INSTN_NUM_ROLE, NomCourant AS INSTN_NOM_COURANT, DateEnrolement AS INSTN_DATE_ENROLEMENT, NumeroRepertoire AS INSTN_NUM_REP_GENERAL
            FROM pcol.Instance WHERE Id = @id
            """, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return (null, $"L'instance {id} n'est pas dans la base du greffe.");
        string S(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim();
        var role = S(1);
        return ([Etape("Instance", Operation("Instance",
            ("ID instance", S(0)), ("n° de rôle", role), ("Num role", role), ("nom courant du dossier", S(2)),
            ("date d'enrôlement", r.IsDBNull(3) ? "" : Date(r.GetDateTime(3))), ("n° répertoire général", S(4))))], null);
    }
}

/// <summary>
/// L'entite DOSSIER_RCS, un DOSSIER DU REGISTRE (DMNED_VALEUR_ID_SOURCE = rcs.Dossier.Id, la fiche V3 de DSSRC_ID_DSRCS) : l'etape « Info sur
/// le Dossier RCS » que lit le courrier divers RCS de RIG_DEV (maquette LOT1_CDIV du parametre COURRIER_DIV, lue le 20/12/2026 :
/// « InfosurleDossierRCS-InfosurleDossierRCS-Denomination », « -Adresse », « -SIREN - N° SIREN », « -RCS Ville », « -Num gestion »).
/// L'adresse est celle de l'ETABLISSEMENT REFERENT du dossier, la fiche entreprise (rcs.Identite.IdAdresse) seulement sans lui, comme l'etape de
/// RIG v2 (OPE_DOSSIER_RCS.cs:122-127, FDDA 14179 ; DestinataireDossierV2.ReferentAsync) ; une ligne par ligne d'adresse comme le bloc de RIG v2 (« | »).
/// fix-ok: la fiche entreprise seule imprimait l'ancienne adresse d'un siege transfere -- mesure au parcours du lot 18 (plan-78e3a1ea, 21/12/2026) :
/// 2026B00914, PDF au « 11 RUE des Grilles » quand sa page et son Kbis disent « 25 Avenue Felix Viallet » ; banc TRA-013 CA06 (siege transfere).
/// </summary>
internal sealed class ExtracteurDossierRcs : IExtracteurEdition
{
    public string EntiteSource => "DOSSIER_RCS";

    public async Task<(IReadOnlyList<XElement>? Etapes, string? Motif)> ExtraireAsync(SqlConnection cn, SqlTransaction? tx, string idSource, CancellationToken ct)
    {
        if (!int.TryParse(idSource.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return (null, $"Le dossier RCS « {idSource} » n'est pas un identifiant de la base (DSSRC_ID_DSRCS).");
        var parametres = await ParametresEditionAsync(cn, tx, ct);
        var referent = await DestinataireDossierV2.ReferentAsync(cn, tx, id, ct);
        await using var cmd = new SqlCommand("""
            SELECT d.Id, d.NumeroGestion, ISNULL(e.SirenDeclare, d.Siren), e.Denomination,
                   a.NumeroVoie, a.ComplementNumero, a.TypeVoie, a.NomVoie, a.SuiteAdresse, a.CodePostal, a.Localite
            FROM rcs.Dossier AS d
            LEFT JOIN rcs.Identite AS e ON e.Id = d.IdIdentite
            LEFT JOIN rcs.Adresse AS a ON a.Id = CASE WHEN @referent = 1 THEN @adresse ELSE e.IdAdresse END
            WHERE d.Id = @id
            """, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@referent", referent is not null);
        cmd.Parameters.Add(new SqlParameter("@adresse", System.Data.SqlDbType.Int) { Value = (object?)referent?.IdAdresse ?? DBNull.Value });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return (null, $"Le dossier RCS {id} n'est pas dans la base du greffe.");
        string S(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)!.Trim();
        var adresse = string.Join("|", new[]
        {
            string.Join(" ", new[] { S(4), S(5), S(6), S(7) }.Where(x => x.Length > 0)), S(8),
            string.Join(" ", new[] { S(9), S(10) }.Where(x => x.Length > 0)),
        }.Where(x => x.Length > 0));
        var siren = Siren(S(2));
        return ([Etape("Info sur le Dossier RCS", Operation("Info sur le Dossier RCS",
            ("ID dossier RCS", S(0)), ("Denomination", S(3)), ("Adresse", adresse), ("SIREN - N° SIREN", siren),
            ("RCS Ville", "RCS " + (parametres.GetValueOrDefault("PRMED_VILLE_MAJ") ?? "")), ("Num gestion", S(1))))], null);
    }
}
