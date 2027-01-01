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
    // États : « 1 » à envoyer ; au registre « 8 », à envoyer après une suspension ou un rejet, l'état où naissent aussi rectificatifs et annulations (modFctBodacc.bas, ClauseWhereBORENV) ;
    // en judiciaire « 3 », à renvoyer après un rejet (OPE_A_ENVOYER.cs:141-160).
    private static string Candidats(bool reserver, string greffe) => $"""
        SELECT b.Id, CASE WHEN b.IdEvenement IS NOT NULL THEN 'A_PCL' WHEN b.TypeAnnonce='{AnnoncesBodacc.TypeCbc}' THEN 'CBC' ELSE t.TypeBordereau END
        FROM edi.Annonce b {(reserver ? "WITH (UPDLOCK)" : "")} JOIN edi.TypeAnnonce t ON t.Support=b.Support AND t.Code=b.TypeAnnonce
        WHERE b.Support=N'Bodacc' AND b.NatureAnnonce IN ('C','M','S')
          AND b.NumeroBordereau IS NULL AND (b.IdBordereau IS NULL OR b.Etat IN ('3','8'))
          AND (b.EnvoyeeLe IS NULL OR b.EnvoyeeLe < DATEADD(day,1,CONVERT(date,@jour)))
          AND ((b.IdEvenement IS NULL AND (b.Etat='1' AND b.FluxXml IS NULL AND b.EtatXml IS NULL OR b.Etat='8')
                AND t.TypeBordereau IN ('AP','AU','ANU','B','BR','C'))
            OR (b.IdEvenement IS NOT NULL AND t.Domaine='JUD' AND b.FluxXml IS NOT NULL
                AND (b.Etat='1' AND b.EtatXml='1' OR b.Etat='3')))
          {(AnnoncesBodacc.EstPolynesie(greffe) ? "AND (b.IdEvenement IS NOT NULL OR t.TypeBordereau <> 'C')" : "")}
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
            var bord = await geste.InsererAsync("edi.Bordereau", "Id", new Dictionary<string, object?>
            {
                ["IdDemande"] = demande.Id, ["Numero"] = numero, ["TypeBordereau"] = groupe.Key,
                ["NombreAnnonces"] = avis.Count, ["ModeSelection"] = "D",
                ["BorneDebut"] = avis.Min(a => a.Date).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                ["BorneFin"] = avis.Max(a => a.Date).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                ["CreeLe"] = f.ParBordereau ? null : jour, ["XmlCreeLe"] = f.ParBordereau ? jour.Date : jour,
                ["DonneesXml"] = donnees, ["EtatXml"] = "2"
            }, ct);
            foreach (var a in avis)
            {
                var nb = await geste.EcrireAsync("""
                    UPDATE edi.Annonce SET IdBordereau=@bord, NumeroBordereau=@numero, Etat=CASE Etat WHEN '3' THEN '4' ELSE '2' END,
                        IdentifiantClient=@client, EtatXml=CASE WHEN @pcl=1 THEN '2' ELSE '1' END,
                        EnvoyeeLe=CASE WHEN @pcl=1 THEN EnvoyeeLe ELSE @jour END,
                        XmlCreeLe=CASE WHEN @pcl=1 THEN XmlCreeLe ELSE @jour END,
                        FluxXml=CASE WHEN @pcl=1 THEN FluxXml ELSE @xml END
                    WHERE Id=@id AND Etat IN ('1','3','8') AND (IdBordereau IS NULL OR Etat IN ('3','8')) AND NumeroBordereau IS NULL
                    """, ct, new SqlParameter("@bord", bord), new SqlParameter("@numero", numero), new SqlParameter("@id", a.Id),
                    new SqlParameter("@client", a.Identifiant), new SqlParameter("@pcl", f.ParBordereau), new SqlParameter("@jour", jour),
                    new SqlParameter("@xml", a.Xml.ToString(SaveOptions.DisableFormatting)));
                if (nb != 1) throw new InvalidOperationException($"Annonce {a.Id} déjà prise en charge.");
            }
        }
        await tx.CommitAsync(ct);
    }
}
