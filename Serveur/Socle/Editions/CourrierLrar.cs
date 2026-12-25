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

    /// <summary>Le .docx deja fusionne passe en DOC par le meme convertisseur, sans ouvrir Word (RIG v2 : fusion Aspose, puis SaveDoc).</summary>
    internal static Task<byte[]> DocxEnDocAsync(byte[] docx, CancellationToken ct)
        => ConvertirAsync(docx, false, ct, dejaDocx: true);

    private static async Task<byte[]> ConvertirAsync(byte[] source, bool pdf, CancellationToken ct, bool dejaDocx = false)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "ConversionCourrier.exe");
        if (!OperatingSystem.IsWindows() || !File.Exists(exe))
            throw new InvalidDataException("Convertisseur de courrier absent du poste de préparation.");
        // FileTraitementThread.cs:128-170 : Word interprète le HTML avant Aspose.
        // L'import direct par Aspose coupe l'imprimé sur deux pages.
        var entree = pdf || dejaDocx ? source : await WordProtege.FusionVersDocxAsync(source);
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

    // Toute lettre fusionnée d'une file Amitel, quel que soit son modèle, son processus ou sa file. RIG_DEV depuis 2025 :
    // 25 243 lettres, 22 modèles, files AMIJUD, AMIDIVERGENCE, AMIRCSRBE et AMIFACT. Une relance de
    // surveillance porte déjà son numéro « EDT » (RelancesSurveillancesV2.RecommandeDePlieuseAsync).
    // Une lettre simple de la même demande et de la même file se fabrique aussi : la plieuse attend toutes les pièces de la
    // demande avant d'en prendre une (EnveloppeAImprimer._FiltrerEditionNonGenerees). RIG_DEV depuis 2025 : 54 demandes.
    private const string Eligible = """
        e.DMNED_TYPE_GENERATION='FUSION_RIG'
        AND e.DMNED_PHASE_TRAITEMENT='C' AND e.DMNED_LOT LIKE 'AMI%'
        AND e.DMNED_IMPRESSION=1 AND (e.DMNED_MODE_ENVOI & 64=64 AND e.DMNED_NUM_LRAR LIKE 'EDT%'
            OR e.DMNED_MODE_ENVOI & 64=0 AND e.DMNED_NUM_LRAR IS NULL AND EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION r
                WHERE r.DMNED_ID_DMND=e.DMNED_ID_DMND AND r.DMNED_LOT=e.DMNED_LOT AND r.DMNED_MODE_ENVOI & 64=64
                  AND r.DMNED_IMPRESSION=1 AND r.DMNED_ID_DMNED_REEDITEE IS NULL))
        AND e.DMNED_ID_DMNED_REEDITEE IS NULL AND e.DMNED_NUM_DOCUMENT_EDITION IS NULL
        AND d.DMND_DATE_VALIDATION IS NOT NULL
        """;

    /// <summary>LE NUMERO DU PLI, un par demande et par destinataire, le meme pour toutes ses pieces : « EDT » et la premiere edition
    /// (OPE_TABLOT2.cs:718-760, _CreerLRARRig, a la validation de la demande). La plieuse regroupe par adresse ET par numero : sans
    /// numero, deux ordonnances validees le meme jour pour la meme personne partaient dans une seule enveloppe. RIG_DEV : aucun des
    /// 25 177 plis depuis 2025 ne reunit deux demandes, et 181 ordonnances du 10/02/2026 au meme destinataire ont fait 181 plis.</summary>
    internal static async Task NumeroterAsync(SqlConnection cn, string greffe, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await using var cmd = new SqlCommand($"""
            DECLARE @r int;
            EXEC @r=sys.sp_getapplock @Resource='NUMEROTATION_LRAR', @LockMode='Exclusive', @LockOwner='Transaction';
            IF @r<0 THROW 51004,'Numérotation des recommandés non verrouillée',1;
            DECLARE @p TABLE(Id int PRIMARY KEY, Numero varchar(13));
            INSERT @p SELECT Id, COALESCE(Existant,'EDT'+RIGHT('0000000000'+CONVERT(varchar(10),Premiere),10)) FROM (
                SELECT e.DMNED_ID_DMNED Id, e.DMNED_NUM_LRAR Numero, e.DMNED_PHASE_TRAITEMENT Phase,
                       MIN(e.DMNED_ID_DMNED) OVER(PARTITION BY e.DMNED_ID_DMND,e.DMNED_LOT,e.DMNED_DESIGNATION_DESTINATAIRE,e.DMNED_BLOC_ADRESSE_DESTINATAIRE) Premiere,
                       MIN(IIF(e.DMNED_NUM_LRAR LIKE 'EDT%',e.DMNED_NUM_LRAR,NULL)) OVER(PARTITION BY e.DMNED_ID_DMND,e.DMNED_LOT,e.DMNED_DESIGNATION_DESTINATAIRE,e.DMNED_BLOC_ADRESSE_DESTINATAIRE) Existant
                FROM v2.DEMANDE_EDITION e JOIN v2.DEMANDE d ON d.DMND_ID_DMND=e.DMNED_ID_DMND
                WHERE d.DMND_DATE_VALIDATION IS NOT NULL AND e.DMNED_MODE_ENVOI & 64=64 AND e.DMNED_IMPRESSION=1
                  AND e.DMNED_ID_DMNED_REEDITEE IS NULL AND {FileDuCentre}
                  AND e.DMNED_ID_DMND IN (SELECT c.DMNED_ID_DMND FROM v2.DEMANDE_EDITION c WHERE c.DMNED_PHASE_TRAITEMENT='C'
                      AND c.DMNED_NUM_LRAR IS NULL AND c.DMNED_LOT LIKE 'AMI%' AND c.DMNED_MODE_ENVOI & 64=64)
            ) x WHERE Numero IS NULL AND Phase='C';
            INSERT v2.LRAR_INFOS(LRARI_NUM_LRAR,LRARI_TYPE,LRARI_SLN_CITATION)
                SELECT DISTINCT Numero,'CIPREMIUM_LRAR',0 FROM @p p WHERE NOT EXISTS (SELECT 1 FROM v2.LRAR_INFOS l WHERE l.LRARI_NUM_LRAR=p.Numero);
            UPDATE e SET DMNED_NUM_LRAR=p.Numero FROM v2.DEMANDE_EDITION e JOIN @p p ON p.Id=e.DMNED_ID_DMNED;
            """, cn, tx);
        cmd.Parameters.AddWithValue("@g", greffe);
        await cmd.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>L'edition <c>e</c> est dans une file du centre d'impression, et l'envoi electronique du greffe @g n'est pas coupe.</summary>
    private static readonly string FileDuCentre = $"""
        EXISTS (SELECT 1 FROM commun.RIG_PARAMETRE WHERE PARAM_CODE_GREFFE=@g AND PARAM_NOM='MISE_SOUS_PLI2'
                          AND PARAM_VALEUR_STRING=e.DMNED_LOT AND PARAM_VALEUR_INT=2)
              AND ISNULL({Plieuse.Reglage("CI_PREMIUM_DESACTIVATION", "PARAM_VALEUR_BOOL")},0)=0
        """;

    /// <summary>Prepare les courriers LRAR en attente du greffe a l'instant <paramref name="date"/> recu de l'appelant (l'heure du greffe,
    /// SED-015 CA05). Les dates d'archivage et de fin de fabrication en partent et avancent avec la preparation (chronometre) : l'horloge du
    /// serveur n'est jamais relue, et la GED garde son ordre (archivage avant la version PDF).</summary>
    internal static async Task<List<string>> PreparerAsync(SqlConnection cn, string greffe, DateTime date, CancellationToken ct)
    {
        var depart = Stopwatch.StartNew();
        DateTime Maintenant() => date + depart.Elapsed;
        var attentes = new List<string>();
        await NumeroterAsync(cn, greffe, ct);
        var ids = new List<int>();
        await using var cmd = new SqlCommand($"""
            SELECT e.DMNED_ID_DMNED FROM v2.DEMANDE_EDITION e JOIN v2.DEMANDE d ON d.DMND_ID_DMND=e.DMNED_ID_DMND
            WHERE {Eligible} AND {FileDuCentre}
            ORDER BY e.DMNED_ID_DMNED
            """, cn);
        cmd.Parameters.AddWithValue("@g", greffe);
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        foreach (var id in ids)
        {
            try { await ProduireAsync(cn, id, date, Maintenant, ct); }
            catch (InvalidDataException ex) { attentes.Add($"Édition {id} conservée en attente : {ex.Message}"); }
        }
        return attentes;
    }

    private sealed record Annexe(int Id, string? Lien, string Source, string Parametres, string Observation);

    // L'édition de la pièce porte déjà une référence GED, celle de la facture porte
    // le numéro de la demande facturée (pas celui de la demande de signature).
    private static async Task<List<Annexe>> AnnexesAsync(SqlConnection cn, SqlTransaction? tx, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT a.IdEdition, a.Nature, e.DMNED_NUM_DOCUMENT_EDITION, e.DMNED_VALEUR_ID_SOURCE,
                   CONVERT(nvarchar(max),e.DMNED_PARAMETRE_GENERATION), CONVERT(nvarchar(max),e.DMNED_OBSERVATION),
                   e.DMNED_CODE_ENTITE_SOURCE, e.DMNED_CODE_MAQUETTE, e.DMNED_CODE_PROCESSUS
            FROM rec.AnnexeOrdonnance a
            JOIN v2.DEMANDE_EDITION l ON l.DMNED_ID_DMNED=a.IdNotification
            LEFT JOIN v2.DEMANDE_EDITION e ON e.DMNED_ID_DMNED=a.IdEdition AND e.DMNED_ID_DMND=l.DMNED_ID_DMND
                AND e.DMNED_DESIGNATION_DESTINATAIRE=l.DMNED_DESIGNATION_DESTINATAIRE
                AND e.DMNED_BLOC_ADRESSE_DESTINATAIRE=l.DMNED_BLOC_ADRESSE_DESTINATAIRE
                AND e.DMNED_LOT=l.DMNED_LOT AND e.DMNED_MODE_ENVOI & 64=64 AND e.DMNED_IMPRESSION=1
                AND e.DMNED_PHASE_TRAITEMENT='C' AND e.DMNED_ID_DMNED_REEDITEE IS NULL
                AND e.DMNED_NUM_LRAR=l.DMNED_NUM_LRAR AND ISNULL(e.DMNED_AFF_AVANT_IMPRESSION,0)=0
            WHERE a.IdNotification=@id ORDER BY a.IdEdition
            """, cn, tx);
        cmd.Parameters.AddWithValue("@id", id);
        var annexes = new List<Annexe>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            bool scan = r.GetString(1) == "Scan";
            if (scan ? r[6].ToString() != "VIDIGED_INDEX" || r.IsDBNull(2) || annexes.Count != 0
                     : r[7].ToString() != Facture.Maquette || r[8].ToString() != "FACT" || !r.IsDBNull(2))
                throw new InvalidDataException("Annexe attendue absente, modifiée ou non validée.");
            annexes.Add(new(r.GetInt32(0), r[2] as string, r[3].ToString()!, r[4].ToString()!, r[5].ToString()!));
        }
        return annexes;
    }

    private static async Task<byte[]> FactureAsync(SqlConnection cn, int id, Annexe a, DateTime date, CancellationToken ct)
    {
        var demande = MoteurModelesHtml.ListeParametres(a.Parametres).GetValueOrDefault("NUM_DEMANDE");
        if (string.IsNullOrWhiteSpace(demande)) throw new InvalidDataException("Demande facturée absente.");
        await using var cmd = new SqlCommand("""
            SELECT f.FACTU_NUMERO_FACTURE FROM v2.DEMANDE_EDITION l
            JOIN v2.DEMANDE d ON d.DMND_ID_DMND=l.DMNED_ID_DMND
            JOIN v2.DEMANDE origine ON origine.DMND_ID_AFFRE=d.DMND_ID_AFFRE AND origine.DMND_NUM_DEMANDE=@demande
            JOIN v2.FACTURE f ON f.FACTU_NUM_DEMANDE=origine.DMND_NUM_DEMANDE
            WHERE l.DMNED_ID_DMNED=@id
            """, cn);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@demande", demande);
        string numero;
        await using (var r = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) throw new InvalidDataException("Facture absente de l'affaire.");
            numero = r.GetString(0);
            if (await r.ReadAsync(ct)) throw new InvalidDataException("Plusieurs factures pour la même demande.");
        }
        var flux = await Facture.FluxAsync(cn, numero, date, date, ct);
        if (flux.Document == null) throw new InvalidDataException("Données de facturation incomplètes.");
        return Facture.Pdf(flux.Document, await Facture.NomGreffeAsync(cn, ct), a.Observation);
    }

    // Comme pour les annexes REDA, lire seulement la GED judiciaire locale. Le lien
    // d'ORDOSIGN ne contient initialement que le GUID, jamais un chemin à suivre.
    private static async Task<(byte[] Pdf, int Pages)> ScanAsync(GesteEnCours geste, Annexe a, CancellationToken ct)
    {
        await using var r = await geste.LireAsync("""
            SELECT TOP (1) s.GDRG_FICHIER, s.GDRG_NOM_FICHIER, s.GDRG_FICHIER_PDF,
                IIF(s.GDRG_FICHIER IS NULL OR s.GDRG_DATE_FICHIER_PDF>s.GDRG_DATE_ARCHIVAGE,1,0), x.VGIDX_NB_PAGES
            FROM v2.GED_RIG l
            JOIN v2.VIDIGED_INDEX x ON x.VGIDX_GUID_DOCUMENT=l.GDRG_GUID_VIDIGED AND x.VGIDX_ID_VGIDX=TRY_CONVERT(int,@source)
            JOIN v2.GED_RIG s ON s.GDRG_GUID_VIDIGED=x.VGIDX_GUID_DOCUMENT AND s.GDRG_BASE_VIDIGED='JUDICIAIRE'
            WHERE l.GDRG_NUM_DOCUMENT=@num AND l.GDRG_BASE_VIDIGED='JUDICIAIRE'
              AND (s.GDRG_FICHIER IS NOT NULL OR s.GDRG_FICHIER_PDF IS NOT NULL)
            ORDER BY s.GDRG_DATE_ARCHIVAGE DESC,s.GDRG_ID_GED_RIG DESC
            """, ct, new("@source", a.Source), new("@num", a.Lien));
        if (!await r.ReadAsync(ct)) throw new InvalidDataException("Scan judiciaire absent de la GED locale.");
        var fichier = Plieuse.Ouvrir(r[0] as byte[], r[1].ToString()!, r[2] as byte[], r.GetInt32(3) == 1);
        if (!r.IsDBNull(4) && Convert.ToInt32(r[4]) != fichier.Pages)
            throw new InvalidDataException("Pagination du scan différente de l'index judiciaire.");
        return fichier;
    }

    private static async Task ProduireAsync(SqlConnection cn, int id, DateTime date, Func<DateTime> maintenant, CancellationToken ct)
    {
        var e = await MoteurModelesHtml.EditionAsync(cn, id, ct)
            ?? throw new InvalidDataException("Demande de fusion indisponible.");
        if (string.IsNullOrWhiteSpace(e.Designation) || string.IsNullOrWhiteSpace(e.BlocAdresse))
            throw new InvalidDataException("Destinataire incomplet.");
        if (!FluxModelesHtml.SaitExtraire(e.Processus, e.Maquette))
            throw new InvalidDataException($"Le modèle {e.Maquette} ({e.Processus}) n'est pas encore refait.");
        var annexes = await AnnexesAsync(cn, null, id, ct);
        var facture = annexes.SingleOrDefault(a => a.Lien == null);
        var facturePdf = facture == null ? null : await FactureAsync(cn, id, facture, date, ct);
        var document = (await MoteurModelesHtml.DocumentAsync(cn, e, date, ct))?.Contenu
            ?? throw new InvalidDataException("Maquette ou données de l'édition incomplètes.");
        // L'archive d'un recommandé est un DOC, comme celle de RIG v2 (PlugIn_G_FUSION_RIG.cs:110-135).
        if (document.AsSpan().StartsWith("PK"u8)) document = await DocxEnDocAsync(document, ct);
        else if (!document.AsSpan().StartsWith(new byte[] { 0xD0, 0xCF })) document = await ConvertirDocAsync(document, ct);
        var creation = maintenant();
        var pdf = await PdfAsync(document, ct);

        // Pas de verrou pendant Word. Une relance concurrente ou une modification du destinataire
        // ne peut publier ni une deuxième archive ni une version périmée.
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        await using var verrou = new SqlCommand($"""
            SELECT e.DMNED_UTILISATEUR, e.DMNED_DESIGNATION_DESTINATAIRE, e.DMNED_BLOC_ADRESSE_DESTINATAIRE,
                   e.DMNED_VALEUR_ID_SOURCE, CONVERT(nvarchar(max), e.DMNED_PARAMETRE_GENERATION), e.DMNED_AFF_AVANT_IMPRESSION, e.DMNED_LOT
            FROM v2.DEMANDE_EDITION e WITH (UPDLOCK,HOLDLOCK) JOIN v2.DEMANDE d ON d.DMND_ID_DMND=e.DMNED_ID_DMND
            WHERE e.DMNED_ID_DMNED=@id AND {Eligible}
            """, cn, tx);
        verrou.Parameters.AddWithValue("@id", id);
        string login, lot;
        await using (var r = await verrou.ExecuteReaderAsync(ct))
        {
            if (!await r.ReadAsync(ct)) return;
            if (r[5] is true) throw new InvalidDataException("Validation avant impression requise.");
            login = r[0].ToString()!;
            lot = r[6].ToString()!.TrimEnd();
            if (r[1].ToString() != e.Designation || r[2].ToString() != e.BlocAdresse
                || r[3].ToString()!.Trim() != e.IdSource || r[4].ToString() != e.Liste)
                throw new InvalidDataException("Demande modifiée pendant la préparation.");
        }
        var geste = new GesteEnCours(cn, tx, new GesteEcran(TypeGeste.Agir, [], new Dictionary<string, string>()),
            new(0, login, "", false, false, false), creation, new());
        if (!annexes.SequenceEqual(await AnnexesAsync(cn, tx, id, ct)))
            throw new InvalidDataException("Composition modifiée pendant la préparation.");
        foreach (var annexe in annexes)
        {
            var (contenu, pages) = annexe.Lien != null ? await ScanAsync(geste, annexe, ct)
                : (facturePdf!, Plieuse.VerifierPdf(facturePdf!));
            var lien = annexe.Lien ?? await EcrivainListeDeliberes.RangerAsync(geste, contenu, "facture.pdf", ct);
            await geste.EcrireAsync("""
                UPDATE v2.GED_RIG SET GDRG_FICHIER_PDF=@pdf, GDRG_NB_PAGE=@pages, GDRG_DATE_FICHIER_PDF=@fin
                WHERE GDRG_NUM_DOCUMENT=@num AND GDRG_DATE_ARCHIVAGE < @fin;
                IF @@ROWCOUNT<>1 THROW 51002,'Annexe non archivée',1;
                UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_DOCUMENT_EDITION=@num WHERE DMNED_ID_DMNED=@edition;
                IF @@ROWCOUNT<>1 THROW 51003,'Annexe non liée',1;
                """, ct, new("@pdf", contenu), new("@pages", pages), new("@fin", maintenant()), new("@num", lien), new("@edition", annexe.Id));
        }
        var numero = await EcrivainListeDeliberes.RangerAsync(geste, document, "maquette.doc", ct);
        await geste.EcrireAsync("""
            UPDATE v2.GED_RIG SET GDRG_FICHIER_PDF=@pdf, GDRG_NB_PAGE=@pages, GDRG_DATE_FICHIER_PDF=@fin
            WHERE GDRG_NUM_DOCUMENT=@num AND GDRG_DATE_ARCHIVAGE < @fin;
            IF @@ROWCOUNT<>1 THROW 51002,'PDF non archivé',1;
            DECLARE @g varchar(40)=(SELECT TOP (1) GPIMP_NUM_GROUPE FROM v2.GROUPE_IMPRESSION WITH (UPDLOCK,HOLDLOCK)
                WHERE GPIMP_NOM_LOT=@lot AND GPIMP_PHASE_TRAITEMENT='I' AND GPIMP_DATE_FIN IS NULL ORDER BY GPIMP_DATE_DEBUT DESC);
            IF @g IS NULL BEGIN
                SET @g=CONVERT(varchar(40),NEWID());
                INSERT v2.GROUPE_IMPRESSION(GPIMP_NUM_GROUPE,GPIMP_NOM_LOT,GPIMP_PHASE_TRAITEMENT,GPIMP_DATE_DEBUT)
                    VALUES(@g,@lot,'I',@fin);
            END;
            UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_DOCUMENT_EDITION=@num, DMNED_NUM_GROUPE=@g,
                DMNED_DATE_PRE_GENERATION=@date, DMNED_PHASE_TRAITEMENT='P' WHERE DMNED_ID_DMNED=@id AND DMNED_PHASE_TRAITEMENT='C';
            IF @@ROWCOUNT<>1 THROW 51003,'Édition non préparée',1;
            UPDATE v2.DEMANDE_EDITION SET DMNED_NUM_GROUPE=@g, DMNED_DATE_PRE_GENERATION=@date, DMNED_PHASE_TRAITEMENT='P'
            WHERE DMNED_ID_DMNED IN (SELECT IdEdition FROM rec.AnnexeOrdonnance WHERE IdNotification=@id)
              AND DMNED_PHASE_TRAITEMENT='C' AND DMNED_NUM_DOCUMENT_EDITION IS NOT NULL;
            IF @@ROWCOUNT<>@attendues THROW 51003,'Pli incomplet',1;
            """, ct, new("@pdf", pdf), new("@fin", maintenant()), new("@num", numero), new("@date", date), new("@id", id),
            new("@pages", Plieuse.VerifierPdf(pdf)), new("@lot", lot), new("@attendues", annexes.Count));
        await tx.CommitAsync(ct);
    }
}
