using System.Data;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

public static partial class RetoursLrar
{
    // LA RECEPTION DES FICHIERS DE LA POSTE (EDI « POSTE_PREUVE_DEPOT », premier temps ; lot 3 du plan-30d57fd7, 23/12/2026).
    // CmdPlieuseRetourLaPostePreuveDepotEtAREntrant.TraiterFichier : La Poste depose des ZIP qui melent les plis de tous les greffes ; chaque
    // PDF y a son JSON de meme numero (« ARN_86601423770166_00498468_00498468.pdf » et « SARN_86601423770166_00498468_00498468.json », noms
    // reels de EDI_GREFFE_2025) :
    //   - « PDDNU » : la preuve de depot ; « ARN » : l'accuse numerique ; « RR_ » suivi d'un type de TYPE_ATTESTATION_PLIEUSE (RIG_PARAMETRE,
    //     « ARN;ADD_;... ») : une attestation de distribution, classee comme un accuse ;
    //   - le JSON donne le code-barres du pli (letter.compInfo1, « E » + l'enveloppe) et, pour un accuse, la remise (newDeliveryDate) ;
    //   - un flux « extrait » par piece, sa reference « IdEnveloppe=;Greffe=;Json=;TypeFichier= », le JSON pour flux, le PDF en piece jointe.
    // ECARTS NOMMES : la V2 pose la date de remise sur l'enveloppe du centre ; la V3 n'y ecrit pas et la relit dans le JSON (IntegrerPieceAsync).
    // La V2 s'arrete a la premiere piece illisible d'un ZIP et perd les suivantes ; la V3 prend toutes les bonnes et nomme les autres. Les plis
    // d'un greffe que la V3 ne tient pas sont comptes, jamais pris : pendant la bascule, le dossier de la V3 recoit une COPIE des ZIP.

    public const string ParametreAttestations = "TYPE_ATTESTATION_PLIEUSE";

    /// <summary>Ce qu'un ZIP a donne : les flux ecrits, les pieces d'autres greffes, ce qui n'a pas ete lu ; <paramref name="Doublon"/> : deja recu.</summary>
    public sealed record BilanFichierPoste(string Fichier, int Pieces, int AutresGreffes, IReadOnlyList<string> Erreurs, bool Doublon);

    /// <summary>Une piece d'un greffe GAGI : elle repart telle quelle vers son logiciel (PlieuseGagi.cs).</summary>
    public sealed record PieceGagi(string Greffe, int Enveloppe, bool Depot, string Reference, string Zip, string Nom, byte[] Pdf, byte[] Json);

    private const string Attestation = "Attestation";

    /// <summary>Ce que le JSON de La Poste dit du pli : son code-barres, la reference du client et la remise (heure de Paris).</summary>
    private sealed record PliPostal(string? CodeBarres, string? Reference, DateTime? RemisLe);

    private static readonly TimeZoneInfo Paris = TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");

    private static PliPostal LireJson(byte[] octets)
    {
        using var json = JsonDocument.Parse(octets.AsMemory(octets.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? 3 : 0));
        static JsonElement? Champ(JsonElement? de, string nom)
        {
            if (de is { ValueKind: JsonValueKind.Array } liste)
            {
                if (liste.GetArrayLength() != 1) throw new InvalidDataException("Avis de réception ambigu.");
                de = liste[0];
            }
            return de is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(nom, out var v) && v.ValueKind != JsonValueKind.Null ? v : null;
        }
        static string? Chaine(JsonElement? e) => e is { ValueKind: JsonValueKind.String } s ? s.GetString() : null;
        var avis = Champ(json.RootElement, "ackReceipt");
        var lettre = Champ(avis ?? json.RootElement, "letter");
        var remise = Chaine(Champ(avis, "newDeliveryDate"));
        return new(Chaine(Champ(lettre, "compInfo1")), Chaine(Champ(lettre, "cref1")),
            DateTimeOffset.TryParse(remise, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var d) ? TimeZoneInfo.ConvertTime(d, Paris).DateTime : null);
    }

    private static int? NumeroEnveloppe(string? codeBarres)
        => codeBarres is ['E', ..] && int.TryParse(codeBarres.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;

    /// <summary>Decoupe un ZIP de La Poste en flux. <paramref name="tenus"/> : les greffes dont la V3 prend les pieces ;
    /// <paramref name="gagi"/> : prend la piece d'un greffe GAGI et rend vrai (null : comptee avec les autres greffes).</summary>
    public static async Task<BilanFichierPoste> RecevoirZipAsync(SqlConnection plieuse, SqlConnection commune, SqlConnection parametres, string nom, byte[] zip, string? origine,
        Func<string, bool> tenus, Func<SqlTransaction, PieceGagi, CancellationToken, Task<bool>>? gagi, DateTime maintenant, CancellationToken ct)
    {
        var attestations = await AttestationsAsync(parametres, ct);
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using (var verrou = new SqlCommand("""
            DECLARE @r int; EXEC @r = sys.sp_getapplock @Resource = 'POSTE_PREUVE_DEPOT', @LockMode = 'Exclusive', @LockOwner = 'Transaction';
            IF @r < 0 THROW 51005, 'Réception La Poste non verrouillée', 1;
            SELECT COUNT(*) FROM edi.FichierEntrant WHERE CodeEdi = 'POSTE_PREUVE_DEPOT' AND Nom = @nom AND Etat = 2;
            """, commune, tx))
        {
            verrou.Parameters.AddWithValue("@nom", nom);
            if ((int)(await verrou.ExecuteScalarAsync(ct))! > 0)
            {
                // TraiterFichier() : le doublon est inscrit sans son contenu, puis ecarte.
                var doublon = await FluxEntrants.InscrireFichierAsync(commune, tx, CodePreuves, nom, "ZIP", [], EtatsFichierEntrant.ErreurReception, maintenant, origine, null, null, ct);
                await FluxEntrants.FinirFichierAsync(commune, tx, doublon, EtatsFichierEntrant.ErreurReception,
                    "Doublon d'un fichier intégré avec succès. Ne pas retraiter. Supprimé.", maintenant, null, null, ct);
                await tx.CommitAsync(ct);
                return new(nom, 0, 0, [], true);
            }
        }
        var idFichier = await FluxEntrants.InscrireFichierAsync(commune, tx, CodePreuves, nom, "ZIP", zip, EtatsFichierEntrant.Recu, maintenant, origine, null, null, ct);
        int pieces = 0, autres = 0;
        var erreurs = new List<string>();
        try
        {
            using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            foreach (var pdf in archive.Entries.Where(e => e.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    var attestation = pdf.Name.Contains("RR_", StringComparison.Ordinal);
                    var depot = pdf.Name.Contains("PDDNU", StringComparison.Ordinal) && !attestation;
                    var avis = pdf.Name.Contains("ARN", StringComparison.Ordinal) && !attestation;
                    if (!depot && !avis && !attestation) throw new InvalidDataException("pb fichier zip inconnu");
                    // Le JSON : le meme nom apres le type (_FiltrerTypeAttestation), un seul.
                    var suffixe = Suffixe(Path.GetFileNameWithoutExtension(pdf.Name), attestations) ?? throw new InvalidDataException("type d'attestation inconnu");
                    var jsons = archive.Entries.Where(e => e.Name.EndsWith(suffixe + ".json", StringComparison.OrdinalIgnoreCase)).ToList();
                    if (jsons.Count != 1) throw new InvalidDataException($"{jsons.Count} JSON pour la pièce");
                    var json = Octets(jsons[0]);
                    var pli = LireJson(json);
                    var enveloppe = NumeroEnveloppe(pli.CodeBarres) ?? throw new InvalidDataException("pb codebarre");
                    var (greffe, recommande, remise) = await EnveloppeRecueAsync(plieuse, enveloppe, ct) ?? throw new InvalidDataException("enveloppe non trouvée");
                    if (!recommande) throw new InvalidDataException("L'enveloppe associée n'a pas été expédiée en LRAR.");
                    if (!depot && remise is null && pli.RemisLe is not { Year: > 2000 }) throw new InvalidDataException("Date de distribution nécessaire.");
                    var contenu = Octets(pdf);
                    if (gagi != null && await gagi(tx, new(greffe, enveloppe, depot, pli.Reference ?? "", nom, pdf.Name, contenu, json), ct)) { pieces++; continue; }
                    if (!tenus(greffe)) { autres++; continue; }
                    var reference = new ParametresV2().Fixer("IdEnveloppe", enveloppe.ToString(CultureInfo.InvariantCulture)).Fixer("Greffe", greffe)
                        .Fixer("Json", jsons[0].Name).Fixer("TypeFichier", depot ? Depot : Avis);
                    if (attestation) reference.Fixer(Attestation, "1");
                    var flux = await FluxEntrants.AjouterFluxAsync(commune, tx, idFichier, CodePreuves, greffe, "TXT", json, enveloppe, reference.ToString(), maintenant, ct);
                    await FluxEntrants.AjouterPieceAsync(commune, tx, flux, pdf.Name, "PDF", "Zip=" + nom, contenu, maintenant, ct);
                    pieces++;
                }
                catch (Exception e) when (e is InvalidDataException or JsonException)
                {
                    erreurs.Add($"Impossible de traiter ce fichier : {pdf.Name} : {e.Message}");
                }
            }
        }
        catch (InvalidDataException e) { erreurs.Add("ZIP illisible : " + e.Message); }
        await FluxEntrants.FinirFichierAsync(commune, tx, idFichier, erreurs.Count == 0 ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement,
            erreurs.Count == 0 ? null : string.Join("\r\n", erreurs), maintenant, null, null, ct);
        await tx.CommitAsync(ct);
        return new(nom, pieces, autres, erreurs, false);
    }

    internal static byte[] Octets(ZipArchiveEntry entree)
    {
        using var m = new MemoryStream();
        using (var s = entree.Open()) s.CopyTo(m);
        return m.ToArray();
    }

    /// <summary>Ce qui suit le type dans le nom d'une piece (« _86601423770166_00498468_00498468 ») ; null : aucun type connu.</summary>
    internal static string? Suffixe(string nom, IReadOnlyList<string> attestations)
    {
        nom = nom.Replace("PDDNU", "|", StringComparison.Ordinal).Replace("RR_", "", StringComparison.Ordinal);
        foreach (var type in attestations) nom = nom.Replace(type, "|", StringComparison.Ordinal);
        var barre = nom.LastIndexOf('|');
        return barre < 0 || barre == nom.Length - 1 ? null : nom[(barre + 1)..];
    }

    private static async Task<List<string>> AttestationsAsync(SqlConnection parametres, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT PARAM_VALEUR_STRING FROM commun.RIG_PARAMETRE WHERE PARAM_NOM = @n ORDER BY PARAM_ID", parametres);
        cmd.Parameters.AddWithValue("@n", ParametreAttestations);
        var types = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            types.AddRange((Texte(r, 0) ?? "").Split(';').Where(t => !string.IsNullOrWhiteSpace(t)));
        if (types.Count == 0) throw new InvalidOperationException("Les types d'attestations de distribution n'ont pas été définis ! A minima, il existe ARN.");
        return types;
    }

    private static async Task<(string Greffe, bool Recommande, DateTime? Remise)?> EnveloppeRecueAsync(SqlConnection plieuse, int id, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT IENV_CODEGREFFE, IENV_TYPE_TIMBRE, IENV_DATE_DISTRIBUTION FROM dbo.IMP_ENVELOPPE WHERE IENV_ID_IMP_ENVELOPPE = @id", plieuse);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct) ? (Texte(r, 0)?.Trim() ?? "", Texte(r, 1)?.Trim() == "3", Date(r, 2)) : null;
    }

    // _CreerStatutLivraisonSiManquant : une attestation de distribution vaut statut « LIVCFM » quand le dernier statut du pli n'est pas de sa
    // famille. La V2 l'ajoute au centre, d'ou il revient en LRAR_DEMAT ; la V3 ecrit directement cette ligne, aux memes valeurs
    // (SuiviEnveloppe.CreateSuiviEnveloppe : depot, changement et enregistrement a la date de remise, site AMITEL).
    private static async Task StatutLivreAsync(SqlConnection plieuse, SqlConnection bg, SqlTransaction tx, int enveloppe, string numero, DateTime remise, DateTime maintenant, CancellationToken ct)
    {
        await using (var lu = new SqlCommand("""
            SELECT CASE WHEN s.SVECS_CODE_STATUT IS NOT NULL AND (l.SVECS_CODE_STATUT IS NULL OR ISNULL(s.SVECS_FAMILLE_STATUT, '') = ISNULL(l.SVECS_FAMILLE_STATUT, '')) THEN 1 ELSE 0 END
            FROM (SELECT 1 AS Un) AS u
            OUTER APPLY (SELECT TOP (1) SVE_CODE_STATUT FROM dbo.SUIVI_ENVELOPPE WHERE SVE_IENV_ID_IMP_ENVELOPPE = @e ORDER BY SVE_DATE_HEURE_ENREGISTREMENT_AMITEL DESC) AS d
            LEFT JOIN dbo.SUIVI_ENVELOPPE_CODE_STATUT AS s ON s.SVECS_CODE_STATUT = d.SVE_CODE_STATUT
            LEFT JOIN dbo.SUIVI_ENVELOPPE_CODE_STATUT AS l ON l.SVECS_CODE_STATUT = 'LIVCFM'
            """, plieuse))
        {
            lu.Parameters.AddWithValue("@e", enveloppe);
            if (await lu.ExecuteScalarAsync(ct) is 1) return;
        }
        if (remise.Year < 2024) remise = maintenant;
        if (await DematExisteAsync(bg, tx, numero, "LIVCFM", remise.Date, ct)) return;
        await using var cmd = new SqlCommand("""
            INSERT INTO v2.LRAR_DEMAT (LRDMT_DATE_DEPOT, LRDMT_CODE_STATUT, LRDMT_DATE_HEURE_CHANGEMENT_STATUT, LRDMT_SITE_CHANGEMENT_STATUT,
                LRDMT_DATE_HEURE_ENREGISTREMENT_AMITEL, LRDMT_DATE_HEURE_CREA_RIG, LRDMT_ETAT_TRAITEMENT, LRDMT_NUM_LRAR)
            VALUES (@jour, 'LIVCFM', @le, 'AMITEL', @le, @crea, 1, @n);
            """, bg, tx);
        cmd.Parameters.Add(new SqlParameter("@jour", SqlDbType.DateTime) { Value = remise.Date });
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = remise });
        cmd.Parameters.Add(new SqlParameter("@crea", SqlDbType.DateTime) { Value = maintenant });
        cmd.Parameters.Add(new SqlParameter("@n", SqlDbType.VarChar, 13) { Value = numero });
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
