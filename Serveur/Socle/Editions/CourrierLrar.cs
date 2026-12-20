using System.Diagnostics;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3Desktop.Pont;
using RigV3.Serveur.Socle.Echanges;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>ORDOSIGN dépose la demande en C. La fabrication reprend cette file après validation.
/// L'archive est durable avant que la plieuse ne puisse prendre une pièce P.</summary>
internal static class CourrierLrar
{
    internal const string Maquette = "LOT2_JC_NOTIFGAL_LSE";

    internal static Task<byte[]> ConvertirDocAsync(byte[] fusion, CancellationToken ct)
        => ConvertirAsync(fusion, false, ct);

    internal static Task<byte[]> PdfAsync(byte[] doc, CancellationToken ct)
        => ConvertirAsync(doc, true, ct);

    private static async Task<byte[]> ConvertirAsync(byte[] source, bool pdf, CancellationToken ct)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "ConversionCourrier.exe");
        if (!OperatingSystem.IsWindows() || !File.Exists(exe))
            throw new InvalidDataException("Convertisseur de courrier absent du poste de préparation.");
        // FileTraitementThread.cs:128-170 : Word interprète le HTML avant Aspose.
        // L'import direct par Aspose coupe l'imprimé sur deux pages.
        var entree = pdf ? source : await WordProtege.FusionVersDocxAsync(source);
        using var conversion = new Process
        {
            StartInfo = new ProcessStartInfo(exe, pdf ? "pdf" : "doc")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            }
        };
        using var delai = CancellationTokenSource.CreateLinkedTokenSource(ct);
        delai.CancelAfter(TimeSpan.FromSeconds(60));
        if (!conversion.Start()) throw new InvalidDataException("Convertisseur de courrier indisponible.");
        try
        {
            using var doc = new MemoryStream();
            var lecture = conversion.StandardOutput.BaseStream.CopyToAsync(doc, delai.Token);
            var erreur = conversion.StandardError.ReadToEndAsync(delai.Token);
            await conversion.StandardInput.BaseStream.WriteAsync(entree, delai.Token);
            conversion.StandardInput.Close();
            await Task.WhenAll(lecture, erreur, conversion.WaitForExitAsync(delai.Token));
            var resultat = doc.ToArray();
            if (conversion.ExitCode != 0)
                throw new InvalidDataException($"Conversion {(pdf ? "PDF" : "DOC")} refusée : {erreur.Result.Trim()}");
            if (pdf) Plieuse.VerifierPdf(resultat);
            else if (!resultat.AsSpan().StartsWith(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }))
                throw new InvalidDataException("Document DOC illisible.");
            return resultat;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new InvalidDataException("Délai de conversion du courrier dépassé.");
        }
        finally
        {
            if (!conversion.HasExited) conversion.Kill();
        }
    }

    private const string Eligible = """
        e.DMNED_CODE_MAQUETTE=@modele AND e.DMNED_CODE_PROCESSUS='EDIT_EPI'
        AND e.DMNED_PHASE_TRAITEMENT='C' AND e.DMNED_LOT='AMIJUD'
        AND e.DMNED_IMPRESSION=1 AND e.DMNED_MODE_ENVOI & 64=64
        AND e.DMNED_ID_DMNED_REEDITEE IS NULL AND e.DMNED_NUM_DOCUMENT_EDITION IS NULL
        AND e.DMNED_NUM_LRAR IS NULL AND d.DMND_CODE_PROSS='ORDOSIGN' AND d.DMND_DATE_VALIDATION IS NOT NULL
        """;

    internal static async Task<List<string>> PreparerAsync(SqlConnection cn, string greffe, DateTime date, CancellationToken ct)
    {
        var attentes = new List<string>();
        var ids = new List<int>();
        await using var cmd = new SqlCommand($"""
            SELECT e.DMNED_ID_DMNED FROM v2.DEMANDE_EDITION e JOIN v2.DEMANDE d ON d.DMND_ID_DMND=e.DMNED_ID_DMND
            WHERE {Eligible}
              AND EXISTS (SELECT 1 FROM dbo.RIG_PARAMETRE WHERE PARAM_CODE_GREFFE=@g AND PARAM_NOM='MISE_SOUS_PLI2'
                          AND PARAM_VALEUR_STRING=e.DMNED_LOT AND PARAM_VALEUR_INT=2)
              AND NOT EXISTS (SELECT 1 FROM dbo.RIG_PARAMETRE WHERE PARAM_CODE_GREFFE=@g
                              AND PARAM_NOM='CI_PREMIUM_DESACTIVATION' AND PARAM_VALEUR_BOOL=1)
            ORDER BY e.DMNED_ID_DMNED
            """, cn);
        cmd.Parameters.AddWithValue("@modele", Maquette);
        cmd.Parameters.AddWithValue("@g", greffe);
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        foreach (var id in ids)
        {
            try { await ProduireAsync(cn, id, date, ct); }
            catch (InvalidDataException ex) { attentes.Add($"Édition {id} conservée en attente : {ex.Message}"); }
        }
        return attentes;
    }

    private static async Task ProduireAsync(SqlConnection cn, int id, DateTime date, CancellationToken ct)
    {
        var e = await MoteurModelesHtml.EditionAsync(cn, id, ct)
            ?? throw new InvalidDataException("Demande de fusion indisponible.");
        if (string.IsNullOrWhiteSpace(e.Designation) || string.IsNullOrWhiteSpace(e.BlocAdresse)
            || e.Parametres.GetValueOrDefault("MODE_ENVOI") != "LRAR")
            throw new InvalidDataException("Destinataire ou mode LRAR incomplet.");
        var document = (await MoteurModelesHtml.DocumentAsync(cn, e, date, ct))?.Contenu
            ?? throw new InvalidDataException("Maquette ou données de l'édition incomplètes.");
        var creation = DateTime.Now;
        var pdf = await PdfAsync(document, ct);

        // Pas de verrou pendant Word. Une relance concurrente ou une modification du destinataire
        // ne peut publier ni une deuxième archive ni une version périmée.
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await using var verrou = new SqlCommand($"""
            SELECT e.DMNED_UTILISATEUR, e.DMNED_DESIGNATION_DESTINATAIRE, e.DMNED_BLOC_ADRESSE_DESTINATAIRE,
                   e.DMNED_VALEUR_ID_SOURCE, CONVERT(nvarchar(max), e.DMNED_PARAMETRE_GENERATION), e.DMNED_AFF_AVANT_IMPRESSION
            FROM v2.DEMANDE_EDITION e WITH (UPDLOCK,HOLDLOCK) JOIN v2.DEMANDE d ON d.DMND_ID_DMND=e.DMNED_ID_DMND
            WHERE e.DMNED_ID_DMNED=@id AND {Eligible}
            """, cn, tx);
        verrou.Parameters.AddWithValue("@id", id);
        verrou.Parameters.AddWithValue("@modele", Maquette);
        string login;
        await using (var r = await verrou.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) return;
            if (r[5] is true) throw new InvalidDataException("Validation avant impression requise.");
            login = r[0].ToString()!;
            if (r[1].ToString() != e.Designation || r[2].ToString() != e.BlocAdresse
                || r[3].ToString()!.Trim() != e.IdSource || r[4].ToString() != e.Liste)
                throw new InvalidDataException("Demande modifiée pendant la préparation.");
        }
        var geste = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Agir, [], new Dictionary<string, string>()),
            new(0, login, "", false, false, false), creation, new());
        var numero = await EcrivainListeDeliberes.RangerAsync(geste, document, "maquette.doc", ct);
        await geste.EcrireAsync("""
            UPDATE v2.GED_RIG SET GDRG_FICHIER_PDF=@pdf, GDRG_DATE_FICHIER_PDF=@fin
            WHERE GDRG_NUM_DOCUMENT=@num AND GDRG_DATE_ARCHIVAGE < @fin;
            IF @@ROWCOUNT<>1 THROW 51002,'PDF non archivé',1;
            DECLARE @g varchar(40)=(SELECT TOP (1) GPIMP_NUM_GROUPE FROM v2.GROUPE_IMPRESSION WITH (UPDLOCK,HOLDLOCK)
                WHERE GPIMP_NOM_LOT='AMIJUD' AND GPIMP_PHASE_TRAITEMENT='I' AND GPIMP_DATE_FIN IS NULL ORDER BY GPIMP_DATE_DEBUT DESC);
            IF @g IS NULL BEGIN
                SET @g=CONVERT(varchar(40),NEWID());
                INSERT v2.GROUPE_IMPRESSION(GPIMP_NUM_GROUPE,GPIMP_NOM_LOT,GPIMP_PHASE_TRAITEMENT,GPIMP_DATE_DEBUT)
                    VALUES(@g,'AMIJUD','I',@fin);
            END;
            UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_DOCUMENT_EDITION=@num, DMNED_NUM_GROUPE=@g,
                DMNED_DATE_PRE_GENERATION=@date, DMNED_PHASE_TRAITEMENT='P' WHERE DMNED_ID_DMNED=@id AND DMNED_PHASE_TRAITEMENT='C';
            IF @@ROWCOUNT<>1 THROW 51003,'Édition non préparée',1;
            """, ct, new("@pdf", pdf), new("@fin", DateTime.Now), new("@num", numero), new("@date", date), new("@id", id));
        await tx.CommitAsync(ct);
    }
}
