using System.Data;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

public static partial class RetoursLrar
{
    // LE SUIVI DU CENTRE D'IMPRESSION (EDI « PLIEUSE_SUIVI », lot 3 du plan-30d57fd7, 23/12/2026).
    // CmdPlieuseSuiviEdiSortant.ExtraireRigRig (:75-130) : pour chaque enveloppe suivie du greffe, les dates d'impression,
    // d'affranchissement et de remise descendent sur les editions du pli (DEMANDE_EDITION, LIGNE_EDITION), le prix, le poids et le nombre de
    // feuilles sur celles du lot 1 (LIGNE_EDITION, V2 ae2c2f5fe), et le timbre et le pli CIP
    // sur la lettre Premium de l'edition s'ils manquent. Une date vide au centre vide celle de l'edition (Copie, DBObject.cs).
    // Enveloppes : celles de la requete EDISOR_SQL_DATARIG_EXTRAIRE de l'EDI (EDI_GREFFE_2025, lue le 23/12/2026) : nombre de feuilles
    // connu, et lettre hors CIP ou depot annonce accepte par La Poste. La V2 y ajoute IENV_ETAT = 'M' et repasse l'etat a « E » ou
    // « F » : la V3 n'ecrit pas au centre, elle relit les enveloppes recentes et n'ecrit que ce qui differe.
    // Le mode de traitement de la lettre se recalcule avec elle (LrarInfo.MAJModeTraitement, a chaque lecture puis Sauve) : « SURV » si une
    // diligence lui est rattachee, « INDEFINI » s'il manque. Sans lui, une lettre qui n'a pas encore de statut restait sans mode.
    // Un document parti deux fois suit sa derniere enveloppe (la V2 : la derniere marquee « M »).

    /// <summary>L'age maximal d'une enveloppe suivie. RIG_DEV, 23/12/2026 : 11 remises sur 45 559 viennent plus de 118 jours apres l'impression.</summary>
    public const int JoursSuivis = 120;

    private const string FichiersSuivis = """
        SELECT IFIC_ID_IMP_FICHIER, Type, IdEdition, IENV_ID_IMP_ENVELOPPE, IENV_DATE_IMPRESSION, IENV_DATE_AFFRANCHISSEMENT,
               IENV_DATE_DISTRIBUTION, IENV_DATAMATRIX_TIMBRE, IENV_CIP_ID_PLI, IENV_PRIX_AFFRANCHISSEMENT, IENV_POIDS, IENV_NB_FEUILLE
        FROM (
            SELECT f.IFIC_ID_IMP_FICHIER, f.IFIC_FICHIER_TYPE_FICHIER_RIG AS Type, f.IFIC_FICHIER_ID AS IdEdition, e.IENV_ID_IMP_ENVELOPPE,
                   e.IENV_DATE_IMPRESSION, e.IENV_DATE_AFFRANCHISSEMENT, e.IENV_DATE_DISTRIBUTION, e.IENV_DATAMATRIX_TIMBRE, e.IENV_CIP_ID_PLI,
                   e.IENV_PRIX_AFFRANCHISSEMENT, e.IENV_POIDS, e.IENV_NB_FEUILLE,
                   ROW_NUMBER() OVER (PARTITION BY f.IFIC_FICHIER_TYPE_FICHIER_RIG, f.IFIC_FICHIER_ID
                                      ORDER BY e.IENV_ID_IMP_ENVELOPPE DESC, f.IFIC_ID_IMP_FICHIER DESC) AS Rang
            FROM dbo.IMP_ENVELOPPE AS e JOIN dbo.IMP_FICHIER AS f ON f.IFIC_ID_IMP_ENVELOPPE = e.IENV_ID_IMP_ENVELOPPE
            WHERE e.IENV_CODEGREFFE = @g AND f.IFIC_CODE_GREFFE = @g AND e.IENV_DATE_CREATION >= @depuis AND e.IENV_NB_FEUILLE IS NOT NULL
              AND (e.IENV_CIP_TYPE_ENVOI = '0' OR e.IENV_CIP_DATE_HEURE_RETOUR_ANNONCE_DEPOT IS NOT NULL)
              AND f.IFIC_FICHIER_TYPE_FICHIER_RIG IN ('DemandeEdition', 'LigneEdition')
        ) AS s WHERE Rang = 1
        """;

    private const string ReporterSuivi = """
        SET NOCOUNT ON;
        DECLARE @n int = 0; DECLARE @lettres TABLE (Numero varchar(13));
        UPDATE d SET DMNED_PLIEUSE_DATE_IMPRESSION = s.Impression, DMNED_PLIEUSE_DATE_AFFRANCHISSEMENT = s.Affranchissement, DMNED_PLIEUSE_DATE_REMISE = s.Remise
        OUTPUT inserted.DMNED_NUM_LRAR INTO @lettres
        FROM v2.DEMANDE_EDITION AS d JOIN #SuiviPlieuse AS s ON s.Type = 'DemandeEdition' AND s.IdEdition = d.DMNED_ID_DMNED
        WHERE EXISTS (SELECT d.DMNED_PLIEUSE_DATE_IMPRESSION, d.DMNED_PLIEUSE_DATE_AFFRANCHISSEMENT, d.DMNED_PLIEUSE_DATE_REMISE
                      EXCEPT SELECT s.Impression, s.Affranchissement, s.Remise);
        SET @n += @@ROWCOUNT;
        UPDATE l SET LGEDT_PLIEUSE_DATE_IMPRESSION = s.Impression, LGEDT_PLIEUSE_DATE_AFFRANCHISSEMENT = s.Affranchissement, LGEDT_PLIEUSE_DATE_REMISE = s.Remise,
            LGEDT_PLIEUSE_PRIX_AFFRANCHISSEMENT = s.Prix, LGEDT_PLIEUSE_POIDS = s.Poids, LGEDT_PLIEUSE_NB_FEUILLE = s.Feuilles
        FROM v2.LIGNE_EDITION AS l JOIN #SuiviPlieuse AS s ON s.Type = 'LigneEdition' AND s.IdEdition = l.LGEDT_ID_LGEDT
        WHERE EXISTS (SELECT l.LGEDT_PLIEUSE_DATE_IMPRESSION, l.LGEDT_PLIEUSE_DATE_AFFRANCHISSEMENT, l.LGEDT_PLIEUSE_DATE_REMISE,
                             l.LGEDT_PLIEUSE_PRIX_AFFRANCHISSEMENT, l.LGEDT_PLIEUSE_POIDS, l.LGEDT_PLIEUSE_NB_FEUILLE
                      EXCEPT SELECT s.Impression, s.Affranchissement, s.Remise, s.Prix, s.Poids, s.Feuilles);
        SET @n += @@ROWCOUNT;
        UPDATE i SET LRARI_SMARTDATA = COALESCE(NULLIF(i.LRARI_SMARTDATA, ''), s.Timbre), LRARI_ID_PLI_CIP = COALESCE(NULLIF(i.LRARI_ID_PLI_CIP, ''), s.PliCip)
        FROM v2.LRAR_INFOS AS i JOIN v2.DEMANDE_EDITION AS d ON d.DMNED_NUM_LRAR = i.LRARI_NUM_LRAR
        JOIN #SuiviPlieuse AS s ON s.Type = 'DemandeEdition' AND s.IdEdition = d.DMNED_ID_DMNED AND s.IdEnveloppe = i.LRARI_ID_ENVELOPPE
        WHERE i.LRARI_TYPE = 'CIPREMIUM_LRAR'
          AND ((NULLIF(i.LRARI_SMARTDATA, '') IS NULL AND s.Timbre <> '') OR (NULLIF(i.LRARI_ID_PLI_CIP, '') IS NULL AND s.PliCip <> ''));
        SELECT DISTINCT i.LRARI_NUM_LRAR, i.LRARI_MODE_TRAITEMENT, @n
        FROM #SuiviPlieuse AS s JOIN v2.DEMANDE_EDITION AS d ON s.Type = 'DemandeEdition' AND d.DMNED_ID_DMNED = s.IdEdition
        JOIN v2.LRAR_INFOS AS i ON i.LRARI_NUM_LRAR = d.DMNED_NUM_LRAR AND i.LRARI_ID_ENVELOPPE = s.IdEnveloppe
        WHERE i.LRARI_TYPE = 'CIPREMIUM_LRAR' AND ISNULL(i.LRARI_MODE_TRAITEMENT, '') <> 'SURV'
          AND (i.LRARI_MODE_TRAITEMENT IS NULL OR i.LRARI_NUM_LRAR IN (SELECT Numero FROM @lettres))
        UNION ALL SELECT NULL, NULL, @n;
        """;

    /// <summary>Descend le suivi du centre sur les editions du greffe ; rend le nombre d'editions changees (0 : tout etait deja a jour).</summary>
    public static async Task<int> SuivreAsync(SqlConnection plieuse, SqlConnection baseGreffe, string greffe, DateTime maintenant, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        await using (var creer = new SqlCommand("""
            CREATE TABLE #SuiviPlieuse (Id int NOT NULL, Type varchar(40) COLLATE DATABASE_DEFAULT NOT NULL, IdEdition int NOT NULL, IdEnveloppe int NOT NULL,
                Impression datetime NULL, Affranchissement datetime NULL, Remise datetime NULL, Timbre varchar(80) COLLATE DATABASE_DEFAULT NULL,
                PliCip varchar(14) COLLATE DATABASE_DEFAULT NULL, Prix money NULL, Poids int NULL, Feuilles int NULL, PRIMARY KEY (Type, IdEdition));
            """, baseGreffe, tx))
            await creer.ExecuteNonQueryAsync(ct);
        await using (var lire = new SqlCommand(FichiersSuivis, plieuse) { CommandTimeout = 120 })
        {
            lire.Parameters.Add(new SqlParameter("@g", SqlDbType.VarChar, 5) { Value = greffe });
            lire.Parameters.Add(new SqlParameter("@depuis", SqlDbType.DateTime) { Value = maintenant.AddDays(-JoursSuivis) });
            await using var r = await lire.ExecuteReaderAsync(ct);
            using var copie = new SqlBulkCopy(baseGreffe, SqlBulkCopyOptions.Default, tx) { DestinationTableName = "#SuiviPlieuse", BulkCopyTimeout = 120 };
            await copie.WriteToServerAsync(r, ct);
        }
        await using var reporter = new SqlCommand(ReporterSuivi, baseGreffe, tx) { CommandTimeout = 120 };
        var changees = 0;
        var lettres = new List<(string Numero, string? Mode)>();
        await using (var r = await reporter.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                changees = r.GetInt32(2);
                if (!r.IsDBNull(0)) lettres.Add((r.GetString(0), NonVide(Texte(r, 1))));
            }
        foreach (var (numero, mode) in lettres)
        {
            var neuf = await DiligenceAsync(baseGreffe, numero, ct, tx) != null ? "SURV" : mode ?? "INDEFINI";
            if (neuf == mode) continue;
            await using var dire = new SqlCommand("UPDATE v2.LRAR_INFOS SET LRARI_MODE_TRAITEMENT = @m WHERE LRARI_NUM_LRAR = @n", baseGreffe, tx);
            dire.Parameters.AddWithValue("@m", neuf);
            dire.Parameters.Add(new SqlParameter("@n", SqlDbType.VarChar, 13) { Value = numero });
            await dire.ExecuteNonQueryAsync(ct);
        }
        await using (var fin = new SqlCommand("DROP TABLE #SuiviPlieuse", baseGreffe, tx)) await fin.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return changees;
    }
}
