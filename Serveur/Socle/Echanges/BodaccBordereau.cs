using System.Globalization;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Numerotation.Compteur;
using RigV3.Serveur.Socle.Comptes;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Ce que l'échange du soir prépare avant l'extraction : les bordereaux du registre selon leurs réglages (<see cref="BordereauxRegistre.SoirAsync"/>), puis le bordereau des procédures
/// collectives — créations, rectificatifs et annulations, jamais les avis suspendus, déjà préparés, rattachés ou transmis. L'avis lui-même : <see cref="BodaccRedaction"/>.</summary>
internal static class BodaccBordereau
{
    private const string Type = "A_PCL";

    // RIG V2, RIG\DLL\Processus\BODACC\PROC_ENV_BOD\Operations\OPE_A_ENVOYER.cs:109-152,382-420. La saisie contient déjà le jugement, jamais le dossier complet de l'annonce.
    // États : « 1 » à envoyer, « 3 » à renvoyer après un rejet (OPE_A_ENVOYER.cs:141-160). Le registre a ses propres bordereaux, préparés à l'écran ou le soir selon ses réglages : BordereauxRegistre.
    private static string Candidats(bool reserver) => $"""
        SELECT b.Id
        FROM edi.Annonce b {(reserver ? "WITH (UPDLOCK)" : "")} JOIN edi.TypeAnnonce t ON t.Support=b.Support AND t.Code=b.TypeAnnonce
        WHERE b.Support=N'Bodacc' AND b.NatureAnnonce IN ('C','M','S') AND b.IdEvenement IS NOT NULL AND t.Domaine='JUD' AND b.FluxXml IS NOT NULL
          AND b.NumeroBordereau IS NULL AND (b.IdBordereau IS NULL OR b.Etat='3')
          AND (b.EnvoyeeLe IS NULL OR b.EnvoyeeLe < DATEADD(day,1,CONVERT(date,@jour)))
          AND (b.Etat='1' AND b.EtatXml='1' OR b.Etat='3')
        """;

    public static async Task<bool> APreparerAsync(SqlConnection cn, DateTime jour, CancellationToken ct)
    {
        await using (var cmd = new SqlCommand(Candidats(false), cn))
        {
            cmd.Parameters.AddWithValue("@jour", jour);
            if (await cmd.ExecuteScalarAsync(ct) is not null) return true;
        }
        return await BordereauxRegistre.ADesLotsCeSoirAsync(cn, jour, ct);
    }

    public static async Task PreparerAsync(SqlConnection cn, string greffe, DateTime jour, Func<FamilleBodacc, SchemaBodacc> schema,
                                           List<string> erreurs, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        var geste = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>()),
            new Appelant(0, "AMISERVICE", "AMISERVICE", false, false, false), jour, new DistributeurNumeros());
        await BordereauxRegistre.SoirAsync(geste, greffe, schema, erreurs, ct);
        await ProceduresAsync(geste, greffe, schema, erreurs, ct);
        await tx.CommitAsync(ct);
    }

    private static async Task ProceduresAsync(GesteEnCours geste, string greffe, Func<FamilleBodacc, SchemaBodacc> schema, List<string> erreurs, CancellationToken ct)
    {
        var jour = geste.Maintenant;
        var candidats = new List<int>();
        await using (var r = await geste.LireAsync(Candidats(true) + " ORDER BY 1", ct, new SqlParameter("@jour", jour)))
            while (await r.ReadAsync(ct)) candidats.Add(r.GetInt32(0));
        if (candidats.Count == 0) return;
        var f = AnnoncesBodacc.FamillesDe(greffe).Single(f => f.TypesBordereau.Contains(Type));
        Func<XElement, string?> verifier;
        try { verifier = AnnoncesBodacc.ValidateurAvis(f, schema(f), jour); }
        catch (SchemaIllisibleException e) { erreurs.Add($"BODACC {Type} : {e.Message} {candidats.Count} annonce(s) en attente de bordereau."); return; }
        var avis = new List<BodaccRedaction.Avis>();
        foreach (var id in candidats)
        {
            try
            {
                var a = await BodaccRedaction.ComposerAsync(geste, id, greffe, f, ct);
                if (verifier(a.Xml) is { } erreur) throw new InvalidDataException(erreur);
                avis.Add(a);
            }
            catch (Exception e) when (e is InvalidDataException or System.Xml.XmlException)
            {
                erreurs.Add($"BODACC {Type}, annonce {id} : {e.Message}");
            }
        }
        if (avis.Count == 0) return;
        var (numero, refus) = await CreationV2.NumeroAsync(geste, "RBOE", jour.Year, ct);
        if (numero is null) throw new InvalidOperationException(refus);
        var (demande, motif) = await CreationV2.CreerDemandeAsync(geste, "BORD_JUD", "V", ct);
        if (demande is null) throw new InvalidOperationException(motif);
        var bord = await geste.InsererAsync("edi.Bordereau", "Id", new Dictionary<string, object?>
        {
            ["IdDemande"] = demande.Id, ["Numero"] = numero, ["TypeBordereau"] = Type,
            ["NombreAnnonces"] = avis.Count, ["ModeSelection"] = "D",
            ["BorneDebut"] = avis.Min(a => a.Date).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            ["BorneFin"] = avis.Max(a => a.Date).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            ["XmlCreeLe"] = jour.Date,
            // PROC_ENV_BOD (:135,420) enregistre listeAvis.
            ["DonneesXml"] = new XElement(f.Liste, avis.Select(a => a.Xml)).ToString(), ["EtatXml"] = "2"
        }, ct);
        foreach (var a in avis)
        {
            var nb = await geste.EcrireAsync("""
                UPDATE edi.Annonce SET IdBordereau=@bord, NumeroBordereau=@numero, Etat=CASE Etat WHEN '3' THEN '4' ELSE '2' END, IdentifiantClient=@client, EtatXml='2'
                WHERE Id=@id AND (Etat='1' AND IdBordereau IS NULL OR Etat='3') AND NumeroBordereau IS NULL
                """, ct, new SqlParameter("@bord", bord), new SqlParameter("@numero", numero), new SqlParameter("@id", a.Id), new SqlParameter("@client", a.Identifiant));
            if (nb != 1) throw new InvalidOperationException($"Annonce {a.Id} déjà prise en charge.");
        }
    }
}
