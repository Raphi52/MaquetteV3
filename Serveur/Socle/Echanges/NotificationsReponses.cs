using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;
using RigV3.Serveur.Socle.Ged;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LES NOTIFICATIONS JUDICIAIRES RECUES ET LES REPONSES DES AUTRES GREFFES A NOS NOTIFICATIONS (EdiNotification de RIG v2, lot 15 du plan-9ec7f16d).
///   - judiciaire (NotificationSESJUD.NotificationIntegrerRigPC) : pas de demande ; une ligne DEMAT_NOTIF et UN zip (le XML et ses pieces) dans la
///     GED, que DEMAT_NOTIF_FICHIERS retrouve par son GUID ;
///   - reponse (NI_ARREP ; NotificationSESReponseEdiEntrant) : rattachee au flux emis dont elle porte l'identifiant. Au registre : etat et motif de
///     edi.NotificationGreffe, DEMAT_NOTIF_CT et ses fichiers. Au judiciaire : son etat, pieces classees a la procedure.
/// Une reponse a une notification envoyee par RIG v2 avant la bascule n'a pas son flux dans la V3 : elle est gardee en erreur, avec son numero.
/// Le courriel d'information de RIG v2 au service judiciaire n'est pas repris.
/// </summary>
public static class NotificationsReponses
{
    public const string Reception = "NOTIFICATIONS_REP", Rcs = "NOTIFICATIONS_REPRCS", Judiciaire = "NOTIFICATIONS_REPJUD", PiecesRcs = "NOTIFICATIONS_CT";

    // eEtatTraitement de RIG v2 : la notification est validee (6) ou refusee (5) par l'autre greffe.
    internal const string Validee = "6", Refusee = "5";

    /// <summary>Rattache chaque reponse du fichier a son flux emis, puis l'inscrit ; rend le nombre de reponses.</summary>
    internal static async Task<int> InscrireAsync(SqlConnection commune, SqlTransaction tx, int fichier, XElement racine, IReadOnlyList<XElement> reponses, ZipArchive archive, CancellationToken ct)
    {
        foreach (var n in reponses)
        {
            var identification = n.Element("identificationNotification");
            var greffe = NotificationsGreffes.T(identification, "codeGreffeEmetteur")!;
            string? erreur = null;
            var codeEdi = Rcs;
            await using (var cmd = new SqlCommand("SELECT CodeEdi FROM edi.FluxSortant WHERE Id = TRY_CONVERT(int, @i) AND CodeGreffe = @g AND CodeEdi IN (@rcs, @jud)", commune, tx))
            {
                cmd.Parameters.AddWithValue("@i", NotificationsGreffes.T(identification, "identifiant") ?? "");
                cmd.Parameters.AddWithValue("@g", greffe);
                cmd.Parameters.AddWithValue("@rcs", NotificationsGreffes.Rcs);
                cmd.Parameters.AddWithValue("@jud", NotificationsGreffes.Judiciaire);
                if (await cmd.ExecuteScalarAsync(ct) is string emis) codeEdi = emis == NotificationsGreffes.Judiciaire ? Judiciaire : Rcs;
                else erreur = $"Réponse à la notification {NotificationsGreffes.T(identification, "identifiant")}, que la V3 n'a pas émise.";
            }
            await NotificationsGreffes.InscrireAsync(commune, tx, fichier, codeEdi, greffe, racine, n, archive, erreur, ct);
        }
        return reponses.Count;
    }

    /// <summary>La notification judiciaire entiere : la ligne et son zip dans la GED (document classe par son GUID, base JUDICIAIRE).</summary>
    internal static async Task<(int Id, string Reference)> JudiciaireAsync(GesteEnCours g, FluxEntrantAIntegrer flux, CancellationToken ct)
    {
        var n = NotificationsGreffes.Notification(flux);
        var (siren, identifiant, emetteur) = NotificationsGreffes.Identite(n);
        if (await NotificationsGreffes.DejaAsync(g, identifiant, emetteur, siren, "PC", ct) is int deja) return (deja, flux.Reference ?? "");
        var (dossier, trouves) = await NotificationsGreffes.DossierAsync(g, siren, ct);
        var evenements = NotificationsGreffes.Evenements(n);
        var type = evenements[0].Code;
        var id = await NotificationsGreffes.LigneAsync(g, n, type, dossier?.NumeroGestion, null, ct);
        var nom = $"NOTIF_ENTR_JUD-{g.Maintenant:yyyyMMdd_HHmmss}-{id:D10}.zip";
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, true))
            foreach (var (fichier, octets) in flux.Pieces.Select(p => (p.Nom, p.Contenu)).Append((id.ToString("D10", CultureInfo.InvariantCulture) + ".xml", flux.Flux!)))
            {
                await using var s = await archive.CreateEntry(fichier).OpenAsync(ct);
                await s.WriteAsync(octets, ct);
            }
        var guid = await RangerAsync(g, nom, "zip", zip.ToArray(), ct);
        await g.InsererAsync("v2.DEMAT_NOTIF_FICHIERS", "DTNFIC_ID_DTNFIC", new Dictionary<string, object?>
        { ["DTNFIC_ID_DMTNTF"] = id, ["DTNFIC_NOM_FICHIER"] = nom, ["DTNFIC_TYPE_DOCUMENT"] = "", ["DTNFIC_BASE_VIDIGED"] = "JUDICIAIRE", ["DTNFIC_GUID_VIDIGED"] = guid }, ct);
        return (id, string.Join(" / ", $"Emetteur : {emetteur}", type, NotificationsGreffes.Gestion(dossier, trouves), NotificationsGreffes.T(n, "typeDestinataire"), siren,
            $"VIDIGED : JUDICIAIRE - {guid:D} - {nom}", string.Join(" - ", evenements)));
    }

    // Un document recu dans v2.GED_RIG, retrouve par son GUID (PiecesNumerisees), comme VidiGED dans RIG v2.
    internal static async Task<Guid> RangerAsync(GesteEnCours g, string nom, string extension, byte[] contenu, CancellationToken ct, string baseGed = "JUDICIAIRE")
    {
        // L'archive a un seul fichier, comme RIG v2 : la consultation (FichierGed) rend ce fichier tel qu'il est arrive, un zip compris.
        var guid = Guid.NewGuid();
        using var archive = new MemoryStream();
        using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, true))
        {
            await using var entree = await zip.CreateEntry(nom).OpenAsync(ct);
            await entree.WriteAsync(contenu, ct);
        }
        await CreationV2.InsererAsync(g, "v2.GED_RIG", "GDRG_ID_GED_RIG", new Dictionary<string, object?>
        {
            ["GDRG_NUM_DOCUMENT"] = guid.ToString("D"), ["GDRG_GUID_VIDIGED"] = guid, ["GDRG_BASE_VIDIGED"] = baseGed, ["GDRG_NOM_FICHIER"] = nom,
            ["GDRG_EXTENSION"] = extension, ["GDRG_FICHIER"] = archive.ToArray(),
            ["GDRG_LOGIN_NT_ARCHIVAGE"] = g.Agent.CompteWindows, ["GDRG_DATE_ARCHIVAGE"] = g.Maintenant
        }, ct);
        return guid;
    }

    private static string Statut(XElement n, out string? rejet)
    {
        var statut = NotificationsGreffes.T(n, "statutNotification") ?? throw new InvalidDataException("Réponse sans statut.");
        rejet = statut == "R" ? NotificationsGreffes.T(n, "LibelleRejet") ?? "" : null;
        return statut;
    }

    private static DateTime Generee(FluxEntrantAIntegrer flux)
        => DateTime.TryParse(XElement.Load(new MemoryStream(flux.Flux!)).Element("dateHeureGenerationXml")?.Value, CultureInfo.InvariantCulture, out var d) ? d
            : throw new InvalidDataException("Impossible de lire la date de génération dans le XML");

    private static async Task<bool> DejaTraiteeAsync(GesteEnCours g, string domaine, int id, DateTime le, CancellationToken ct)
    {
        await using var r = await g.LireAsync($"SELECT 1 FROM edi.NotificationGreffe WITH (UPDLOCK, HOLDLOCK) WHERE Domaine = @domaine AND Identifiant = @id AND TraiteeLe = CONVERT(datetime2(3), @le) AND Etat IN ('{Validee}', '{Refusee}')", ct,
            new SqlParameter("@domaine", domaine), new SqlParameter("@id", id), new SqlParameter("@le", le));
        return await r.ReadAsync(ct);
    }

    private static async Task<int> EmiseAsync(SqlConnection commune, XElement n, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT RigId FROM edi.FluxSortant WHERE Id = TRY_CONVERT(int, @i)", commune);
        cmd.Parameters.AddWithValue("@i", NotificationsGreffes.T(n.Element("identificationNotification"), "identifiant") ?? "");
        return await cmd.ExecuteScalarAsync(ct) as int? ?? throw new InvalidDataException("Erreur dans la recherche de la notification initiale");
    }

    /// <summary>NotificationSESRCS.NotificationReponseIntegrerRig.</summary>
    internal static async Task<(int Id, string Reference)> ReponseRcsAsync(SqlConnection commune, GesteEnCours g, FluxEntrantAIntegrer flux, string racine, List<string> crees, CancellationToken ct)
    {
        var n = NotificationsGreffes.Notification(flux);
        var emise = await EmiseAsync(commune, n, ct);
        var statut = Statut(n, out var rejet);
        var (greffe, traiteLe) = (NotificationsGreffes.T(n.Element("identificationNotification"), "codeGreffeDestinataire"), Generee(flux));
        // Coupure entre les deux bases : la reponse de cette date est deja dans la notification.
        var deja = await DejaTraiteeAsync(g, NotificationsEntreGreffes.Registre, emise, traiteLe, ct);
        var facture = await GreffeEditions.ReglageAsync(g.Base, "EDI_NOTIFRCS_ENCAISSEMENT_REFUS", g.Transaction, ct) == "1";
        // Le greffe qui facture un refus (EDI_NOTIFRCS_ENCAISSEMENT_REFUS = 1) garde l'encaissement ouvert ; les autres le ferment (« Rejetee »).
        var ecrites = await g.EcrireAsync("""
            UPDATE edi.NotificationGreffe SET Etat = @etat, Motif = ISNULL(LEFT(@rejet, 200), Motif), TraiteeLe = CONVERT(datetime2(3), @le),
                Reglement = CASE WHEN @rejet IS NOT NULL AND @facture = 0 THEN N'Rejetee' ELSE Reglement END, IdEncaissement = CASE WHEN @rejet IS NOT NULL AND @facture = 0 THEN NULL ELSE IdEncaissement END
            WHERE Domaine = N'Rcs' AND Identifiant = @id
            """, ct, new SqlParameter("@etat", statut == "R" ? Refusee : Validee), new SqlParameter("@rejet", (object?)rejet ?? DBNull.Value), new SqlParameter("@le", traiteLe),
            new SqlParameter("@facture", facture), new SqlParameter("@id", emise));
        if (ecrites == 0) throw new InvalidDataException("Erreur dans la recherche de la notification initiale");
        string gestion; string? deno, chrono; int? passage;
        await using (var r = await g.LireAsync("""
            SELECT RTRIM(d.NumeroGestion), COALESCE((SELECT TOP (1) p.Denomination FROM rcs.InscritMoral p WHERE p.IdDossier = d.Id), i.Patronyme), RTRIM(b.NumeroChrono), a.IdPassageCfe
            FROM edi.NotificationGreffe n JOIN rcs.Action a ON a.Id = n.IdAction JOIN rcs.Dossier d ON d.Id = a.IdDossier
            LEFT JOIN rcs.Identite i ON i.Id = d.IdIdentite LEFT JOIN rcs.InscriptionRegistre b ON b.Id = a.IdInscriptionRegistre WHERE n.Domaine = N'Rcs' AND n.Identifiant = @id
            """, ct, new SqlParameter("@id", emise)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidDataException("La notification initiale n'a plus son inscription.");
            (gestion, deno, chrono, passage) = (r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : r.GetInt32(3));
        }
        if (deja) return (emise, flux.Reference ?? "");
        var id = await g.InsererAsync("v2.DEMAT_NOTIF_CT", "DMTCT_ID_DMTCT", new Dictionary<string, object?>
        {
            ["DMTCT_DATE_CREATION"] = g.Maintenant, ["DMTCT_ID_PSSCF"] = passage > 0 ? passage : null, ["DMTCT_GREFFE_EMETTEUR"] = passage > 0 ? greffe : null,
            ["DMTCT_ARCHIVAGE_ETAT"] = passage > 0 ? flux.Pieces.Count > 0 ? "1" : "0" : null
        }, ct);
        if (passage > 0)
            foreach (var piece in flux.Pieces)
                await g.InsererAsync("v2.DEMAT_NOTIF_CT_FICHIERS", "DTCTFIC_ID_DTCTFIC", new Dictionary<string, object?>
                { ["DTCTFIC_ID_DMTCT"] = id, ["DTCTFIC_NOM_FICHIER"] = piece.Nom, ["DTCTFIC_TYPE_DOCUMENT"] = piece.Reference }, ct);
        await NotificationsGreffes.DeposerAsync(racine, flux, PiecesRcs, id, crees, ct);
        var reference = new ParametresV2().Fixer("GreffeEmetteur", greffe).Fixer("NumGestion", gestion).Fixer("Statut", statut);
        if (rejet is not null) reference.Fixer("Rejet", rejet);
        if (!string.IsNullOrEmpty(deno)) reference.Fixer("Deno", deno);
        if (chrono is not null) reference.Fixer("NumChrono", chrono);
        return (id, reference.ToString());
    }

    /// <summary>NotificationSESReponseEdiEntrantJUD._Integration.</summary>
    internal static async Task<(int Id, string Reference)> ReponseJudAsync(SqlConnection commune, GesteEnCours g, FluxEntrantAIntegrer flux, CancellationToken ct)
    {
        var n = NotificationsGreffes.Notification(flux);
        var emise = await EmiseAsync(commune, n, ct);
        var statut = Statut(n, out var rejet);
        var traiteLe = Generee(flux);
        string greffe, type, evenement, role; int procedure;
        await using (var r = await g.LireAsync("""
            SELECT n.CodeGreffe, n.TypeNotification, ISNULL(n.TypeEvenement, ''), RTRIM(p.NumeroProcedure), p.Id
            FROM edi.NotificationGreffe n JOIN pcol.ProcedureCollective p ON p.Id = n.IdProcedure WHERE n.Domaine = N'Judiciaire' AND n.Identifiant = @id
            """, ct, new SqlParameter("@id", emise)))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidDataException($"Impossible de trouver la ProcedureCollective de la notification d'id : {emise}");
            (greffe, type, evenement, role, procedure) = (r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4));
        }
        var deja = await DejaTraiteeAsync(g, NotificationsEntreGreffes.Judiciaire, emise, traiteLe, ct);
        await g.EcrireAsync("""
            UPDATE edi.NotificationGreffe SET Etat = @etat, Motif = ISNULL(LEFT(@rejet, 200), Motif), TraiteeLe = CONVERT(datetime2(3), @le) WHERE Domaine = N'Judiciaire' AND Identifiant = @id
            """, ct, new SqlParameter("@etat", statut == "R" ? Refusee : Validee), new SqlParameter("@rejet", (object?)rejet ?? DBNull.Value), new SqlParameter("@le", traiteLe), new SqlParameter("@id", emise));
        if (deja) return (emise, flux.Reference ?? "");
        foreach (var piece in flux.Pieces)
        {
            var nature = piece.Reference switch
            {
                "KB" => "NOTIF_KBIS", "FA" => "NOTIF_FACT", "CO" or "AU" or "NOT" => "NOTIF_COURRIER",
                _ => throw new InvalidDataException("Impossible de récupérer le type de document join : " + piece.Reference)
            };
            var guid = await RangerAsync(g, piece.Nom, "pdf", piece.Contenu, ct);
            var index = await GedGreffe.ClasserAsync(g, guid.ToString("D"), $"{role}-{nature}-{evenement}-{g.Maintenant:dd/MM/yyyy HH:mm:ss}", "pdf", Plieuse.VerifierPdf(piece.Contenu), piece.Contenu.Length,
                "PROCEDURE_COLLECTIVE", procedure, nature, "", ct);
            if (index is not null)
                await g.EcrireAsync("UPDATE v2.VIDIGED_INDEX SET VGIDX_TYPE_DEPOSANT = 'AUTRE', VGIDX_NOM_DEPOSANT = @nom, VGIDX_ORIGINE = NULL WHERE VGIDX_ID_VGIDX = @id", ct,
                    new SqlParameter("@nom", "Greffe extérieur : " + greffe), new SqlParameter("@id", index));
        }
        return (emise, $"Greffe émetteur réponse : {greffe} / Type notif : {type} / PC : {role}{(statut == "R" ? " / Notif refusée" : "")}");
    }
}
