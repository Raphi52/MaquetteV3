using System.Globalization;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Préparation locale, avant l'extraction EdiBodacc : créations, rectificatifs et annulations, jamais les avis
/// suspendus, déjà préparés, rattachés ou transmis. Un bordereau par type de parution. L'avis lui-même : <see cref="BodaccRedaction"/>.</summary>
internal static class BodaccBordereau
{
    // RIG V2, VB6\Bin Ult\ULT_CPETIOT\modFctBodaccXML.bas:1548-1720 et
    // RIG\DLL\Processus\BODACC\PROC_ENV_BOD\Operations\OPE_A_ENVOYER.cs:109-152,382-420.
    // En judiciaire, la saisie contient déjà le jugement, jamais le dossier complet de l'annonce.
    // États : « 1 » à envoyer ; au registre « 8 », à envoyer après une suspension, l'état où naissent rectificatifs et annulations (modFctBodacc.bas, ClauseWhereBORENV) ;
    // en judiciaire « 3 », à renvoyer après un rejet (OPE_A_ENVOYER.cs:141-160).
    private static string Candidats(bool reserver, string greffe) => $"""
        SELECT b.BDCCR_ID_BDCRC, CASE WHEN b.BDCCR_ID_EVNPR IS NOT NULL THEN 'A_PCL' ELSE t.R_TYPEBODACC_BORDEREAU END
        FROM v2.BODACC b {(reserver ? "WITH (UPDLOCK)" : "")} JOIN v2.TYPE_BODACC t ON t.R_TYPEBODACC_VALEUR=b.BDCCR_TYPE_BODACC
        WHERE b.BDCCR_TYPE_ANNONCE IN ('C','M','S')
          AND b.BDCCR_NUM_BORDEREAU IS NULL AND (b.BDCCR_ID_BRDRC IS NULL OR b.BDCCR_ETAT_BODACC='3')
          AND (b.BDCCR_DATE_ENVOI IS NULL OR b.BDCCR_DATE_ENVOI < DATEADD(day,1,CONVERT(date,@jour)))
          AND ((b.BDCCR_ID_EVNPR IS NULL AND b.BDCCR_ETAT_BODACC IN ('1','8') AND b.BDCCR_FLUX_XML IS NULL AND b.BDCCR_ETAT_XML IS NULL
                AND t.R_TYPEBODACC_BORDEREAU IN ('AP','AU','ANU','B','BR','C'))
            OR (b.BDCCR_ID_EVNPR IS NOT NULL AND t.R_TYPEBODACC_DOMAINE='JUD' AND b.BDCCR_FLUX_XML IS NOT NULL
                AND (b.BDCCR_ETAT_BODACC='1' AND b.BDCCR_ETAT_XML='1' OR b.BDCCR_ETAT_BODACC='3')))
          {(AnnoncesBodacc.EstPolynesie(greffe) ? "AND (b.BDCCR_ID_EVNPR IS NOT NULL OR t.R_TYPEBODACC_BORDEREAU <> 'C')" : "")}
        """;

    public static async Task<bool> APreparerAsync(SqlConnection cn, string greffe, DateTime jour, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(Candidats(false, greffe), cn);
        cmd.Parameters.AddWithValue("@jour", jour);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    public static async Task PreparerAsync(SqlConnection cn, string greffe, DateTime jour, Func<FamilleBodacc, SchemaBodacc> schema,
                                           List<string> erreurs, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        var geste = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
            new Appelant(0, "AMISERVICE", "AMISERVICE", false, false, false), jour, new DistributeurNumeros());
        var candidats = new List<(int Id, string Type)>();
        await using (var r = await geste.LireAsync(Candidats(true, greffe) + " ORDER BY 1", ct, new SqlParameter("@jour", jour)))
            while (await r.ReadAsync(ct)) candidats.Add((r.GetInt32(0), r.GetString(1).Trim()));
        // Une annonce du registre rejetée puis renvoyée par un agent garde son ancien bordereau : l'extraction la croit déjà partie (IdentifiantsAExtraireAsync). Le dire, jamais le taire.
        await using (var r = await geste.LireAsync("""
            SELECT COUNT(*), MIN(BDCCR_ID_BDCRC) FROM v2.BODACC WHERE BDCCR_ID_EVNPR IS NULL AND BDCCR_ETAT_BODACC = '8' AND BDCCR_NUM_BORDEREAU IS NULL AND BDCCR_ID_BRDRC IS NOT NULL
            """, ct))
            if (await r.ReadAsync(ct) && r.GetInt32(0) is > 0 and var renvois)
                erreurs.Add($"BODACC : {renvois} annonce(s) du registre à renvoyer après un rejet (première annonce {r.GetInt32(1)}). La V3 ne les renvoie pas : à envoyer au BODACC autrement.");
        foreach (var groupe in candidats.GroupBy(c => c.Type))
        {
            var f = AnnoncesBodacc.FamillesDe(greffe).Single(f => f.TypesBordereau.Contains(groupe.Key));
            Func<XElement, string?> verifier;
            try { verifier = AnnoncesBodacc.ValidateurAvis(f, schema(f), jour); }
            catch (SchemaIllisibleException e) { erreurs.Add($"BODACC {groupe.Key} : {e.Message} {groupe.Count()} annonce(s) en attente de bordereau."); continue; }
            var avis = new List<BodaccRedaction.Avis>();
            foreach (var (id, _) in groupe)
            {
                try
                {
                    var a = await BodaccRedaction.ComposerAsync(geste, id, greffe, f, ct);
                    if (verifier(a.Xml) is { } erreur) throw new InvalidDataException(erreur);
                    avis.Add(a);
                }
                catch (Exception e) when (e is InvalidDataException or System.Xml.XmlException)
                {
                    erreurs.Add($"BODACC {groupe.Key}, annonce {id} : {e.Message}");
                }
            }
            if (avis.Count == 0) continue;
            var (numero, refus) = await CreationV2.NumeroAsync(geste, "RBOE", jour.Year, ct);
            if (numero is null) throw new InvalidOperationException(refus);
            var (demande, motif) = await CreationV2.CreerDemandeAsync(geste, f.ParBordereau ? "BORD_JUD" : "BORENV", "V", ct);
            if (demande is null) throw new InvalidOperationException(motif);
            // MajFluxBodacc (:1713) concatène les avis. PROC_ENV_BOD (:135,420) enregistre listeAvis.
            var donnees = f.ParBordereau ? new XElement(f.Liste, avis.Select(a => a.Xml)).ToString()
                : string.Concat(avis.Select(a => a.Xml.ToString(SaveOptions.DisableFormatting)));
            var bord = await geste.InsererAsync("v2.BORDEREAU", "BRDRC_ID_BRDRC", new Dictionary<string, object?>
            {
                ["BRDRC_ID_DMND"] = demande.Id, ["BRDRC_NUMERO_BORDEREAU"] = numero, ["BRDRC_TYPE_BODACC"] = groupe.Key,
                ["BRDRC_NOMBRE"] = avis.Count, ["BRDRC_MODE_SELECTION"] = "D",
                ["BRDRC_MINIMUM"] = avis.Min(a => a.Date).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                ["BRDRC_MAXIMUM"] = avis.Max(a => a.Date).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                ["BRDRC_DATE_CREATION"] = f.ParBordereau ? null : jour, ["BRDRC_DATE_CREA_XML"] = f.ParBordereau ? jour.Date : jour,
                ["BRDRC_DONNEES_XML"] = donnees, ["BRDRC_ETAT_XML"] = "2"
            }, ct);
            foreach (var a in avis)
            {
                var nb = await geste.EcrireAsync("""
                    UPDATE v2.BODACC SET BDCCR_ID_BRDRC=@bord, BDCCR_NUM_BORDEREAU=@numero, BDCCR_ETAT_BODACC=CASE BDCCR_ETAT_BODACC WHEN '3' THEN '4' ELSE '2' END,
                        BDCCR_IDENTIFIANT_CLIENT=@client, BDCCR_ETAT_XML=CASE WHEN @pcl=1 THEN '2' ELSE '1' END,
                        BDCCR_DATE_ENVOI=CASE WHEN @pcl=1 THEN BDCCR_DATE_ENVOI ELSE @jour END,
                        BDCCR_DATE_CREA_XML=CASE WHEN @pcl=1 THEN BDCCR_DATE_CREA_XML ELSE @jour END,
                        BDCCR_FLUX_XML=CASE WHEN @pcl=1 THEN CONVERT(varchar(max),BDCCR_FLUX_XML) ELSE @xml END
                    WHERE BDCCR_ID_BDCRC=@id AND BDCCR_ETAT_BODACC IN ('1','3','8') AND (BDCCR_ID_BRDRC IS NULL OR BDCCR_ETAT_BODACC='3') AND BDCCR_NUM_BORDEREAU IS NULL
                    """, ct, new SqlParameter("@bord", bord), new SqlParameter("@numero", numero), new SqlParameter("@id", a.Id),
                    new SqlParameter("@client", a.Identifiant), new SqlParameter("@pcl", f.ParBordereau), new SqlParameter("@jour", jour),
                    new SqlParameter("@xml", a.Xml.ToString(SaveOptions.DisableFormatting)));
                if (nb != 1) throw new InvalidOperationException($"Annonce {a.Id} déjà prise en charge.");
            }
        }
        await tx.CommitAsync(ct);
    }
}
