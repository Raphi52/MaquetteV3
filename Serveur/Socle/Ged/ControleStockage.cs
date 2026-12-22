using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.SqlClient;
using PdfSharp.Pdf.IO;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Socle.Ged;

/// <summary>
/// LE CONTROLE DU STOCKAGE DES DOCUMENTS (SED-011, lot 15 du plan-78e3a1ea, 21/12/2026) : chaque document range dans la GED du greffe est-il
/// PRESENT (la base a son fichier), INTACT (la meme empreinte SHA-256 qu'au rangement) et LISIBLE (son archive s'ouvre, son fichier est du type
/// annonce, un PDF se lit) ? Le resultat est enregistre (sed.ControleGed, sed.AnomalieGed) et au journal.
///
/// SOURCE (ancien RIG) : « Contrôle des scans », D:\RigApplication\Source\RIG\DLL\Processus\PROC_CONTROLE_VIDIGED\PROC :
///   - le traitement par tranches qui reprend apres le dernier document traite (CONTROLE_VIDIGED_EN_COURS.CTRVE_ID_DERNIER_TRAITEMENT,
///     ControleVidigedTraitement.InitialiserTraitement :146-200, SaveDernierTraite dans OPE_RESULTATS.cs:157-172) : « Poursuivre » ;
///   - « Reprendre de zéro » (OPE_CRITERES.cs:194-203, OPE_RESULTATS.Relancer :361-388) : repartir du premier ;
///   - la ligne de resultat d'un document en defaut (CONTROLE_VIDIGED : GUID, date, taille, information).
/// ECART NOMME (docs\reconstruction\editions-ged.md) : RIG v2 cherche les documents de VidiGED qu'aucune ligne de RIG ne reference (les
/// orphelins, ControleVidigedTraitement._TraiterGuidVidiged) ; la V3 n'a pas VidiGED et controle l'inverse, ce que la story demande : que
/// chaque document range ait son fichier, intact et lisible. Un document repris de RIG v2 dont le fichier est reste dans VidiGED est nomme
/// (anomalie VIDIGED), pas lu.
/// </summary>
internal static class ControleStockage
{
    /// <summary>Ce qu'un examen trouve : le fichier lisible (et ses pages), ou la nature de l'anomalie et son detail.</summary>
    internal sealed record Examen(byte[]? Fichier, int Pages, string? Nature, string? Detail);

    /// <summary>
    /// LA REGLE, une seule fois (le controle et l'ouverture d'un document la suivent) : <paramref name="trouve"/> = une ligne GED_RIG porte le
    /// document ; <paramref name="archive"/> = son GDRG_FICHIER ; <paramref name="empreinte"/> = celle du rangement (null : rien a comparer).
    /// </summary>
    internal static Examen Examiner(bool trouve, byte[]? archive, string nomFichier, string extension, byte[]? empreinte, string? baseVidiged,
                                    Guid? guidVidiged)
    {
        if ((!trouve || archive is null || archive.Length == 0) && baseVidiged is not null)
            return new Examen(null, 0, AnomaliesGed.Vidiged,
                $"Repris de RIG v2 : son fichier est encore dans VidiGED (base {(baseVidiged.Length > 0 ? baseVidiged : "inconnue")}, GUID {guidVidiged}), que RIG v3 ne lit pas.");
        if (!trouve) return new Examen(null, 0, AnomaliesGed.Absent, "Aucune ligne de GED_RIG ne porte ce document : son fichier n'est pas dans la base.");
        if (archive is null || archive.Length == 0)
            return new Examen(null, 0, AnomaliesGed.Absent, "La GED n'a que la référence du document, sans son fichier.");
        if (empreinte is not null && !SHA256.HashData(archive).AsSpan().SequenceEqual(empreinte))
            return new Examen(null, 0, AnomaliesGed.Altere, "Le fichier a changé depuis son rangement : son empreinte SHA-256 n'est plus la même.");
        if (FichierGed.Extraire(archive, nomFichier, out var motif) is not { } fichier)
            return new Examen(null, 0, AnomaliesGed.Illisible, motif ?? "L'archive du document est illisible.");
        var ext = extension.Trim().ToLowerInvariant();
        if (!Conforme(fichier, ext))
            return new Examen(null, 0, AnomaliesGed.Illisible, $"Le fichier annoncé « {ext} » n'en est pas un : son contenu ne commence pas comme un {ext.ToUpperInvariant()}.");
        var pages = 1;
        if (ext == "pdf")
        {
            try { pages = PagesPdfOuErreur(fichier); }
            catch (Exception e) when (e is PdfReaderException or InvalidOperationException or NotImplementedException or ArgumentException or IndexOutOfRangeException
                                          or NullReferenceException or FormatException or InvalidCastException)
            {
                return new Examen(null, 0, AnomaliesGed.Illisible, $"Le PDF ne s'ouvre pas : {e.Message}");
            }
        }
        return new Examen(fichier, pages, null, null);
    }

    /// <summary>Le fichier <paramref name="f"/> commence-t-il comme son extension l'annonce ? Une extension sans signature connue (html, xml,
    /// txt...) : il suffit qu'il ne soit pas vide.</summary>
    internal static bool Conforme(byte[] f, string extension) => extension switch
    {
        "pdf" => Commence(f, "%PDF"u8),
        "jpg" or "jpeg" => Commence(f, [0xFF, 0xD8, 0xFF]),
        "png" => Commence(f, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
        "tif" or "tiff" => Commence(f, [0x49, 0x49, 0x2A, 0x00]) || Commence(f, [0x4D, 0x4D, 0x00, 0x2A]),
        "gif" => Commence(f, "GIF8"u8),
        "bmp" => Commence(f, "BM"u8),
        "docx" or "xlsx" or "pptx" or "odt" or "zip" => Commence(f, "PK\x03\x04"u8),
        "doc" or "xls" or "msg" => Commence(f, [0xD0, 0xCF, 0x11, 0xE0]),
        "rtf" => Commence(f, "{\\rtf"u8),
        _ => f.Length > 0,
    };

    private static bool Commence(byte[] f, ReadOnlySpan<byte> s) => f.AsSpan().StartsWith(s);

    /// <summary>Le nombre de pages d'un PDF (PDFsharp) ; une exception s'il ne se lit pas.</summary>
    private static int PagesPdfOuErreur(byte[] pdf)
    {
        using var document = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.InformationOnly);
        return Math.Max(1, document.PageCount);
    }

    /// <summary>Le nombre de pages d'un PDF ; null s'il ne se lit pas.</summary>
    internal static int? PagesPdf(byte[] pdf)
    {
        try { return PagesPdfOuErreur(pdf); }
        catch (Exception e) when (e is PdfReaderException or InvalidOperationException or NotImplementedException or ArgumentException) { return null; }
    }

    /// <summary>
    /// SED-011 : controler au plus <paramref name="demande"/>.Plafond documents ranges, d'Id croissant, apres le dernier document du controle
    /// precedent (« Poursuivre ») ou depuis le premier (« Reprendre de zéro »). Chaque document est examine (<see cref="Examiner"/>) ; le
    /// controle et ses anomalies sont enregistres, et le geste va au journal. Refus, rien d'ecrit : aucun document a controler.
    /// </summary>
    internal static async Task<IssueGeste> ControlerAsync(GesteEnCours geste, DemandeControleGed demande, CancellationToken ct)
    {
        var (cn, tx) = (geste.Base, geste.Transaction);
        var plafond = Math.Clamp(demande.Plafond, 1, 50000);
        var depuis = demande.Reprendre ? 0
            : Convert.ToInt32(await GedGreffe.ScalaireAsync(cn, tx, "SELECT TOP (1) DernierDocument FROM sed.ControleGed ORDER BY Id DESC", ct) ?? 0,
                              CultureInfo.InvariantCulture);
        var gedRig = await GedGreffe.TableAsync(cn, tx, "v2.GED_RIG", ct);
        var anomalies = new List<AnomalieGed>();
        int lus = 0, presents = 0, lisibles = 0, dernier = depuis;
        // d.Numero est nvarchar (SED-900), GDRG_NUM_DOCUMENT varchar : sans CONVERT, la base convertit la colonne V2 et parcourt toute la GED
        // pour chaque document (Clustered Index Scan, mesure au lot 33) ; converti, le numero se cherche par la cle (Seek).
        await using (var cmd = new SqlCommand($"""
            SELECT TOP (@plafond) d.Id, d.Numero, d.Libelle, d.Extension, d.Empreinte, d.BaseVidiged, d.GuidVidiged, g.Trouve, g.Fichier, g.NomFichier
            FROM sed.DocumentGed AS d
            {(gedRig
                ? "OUTER APPLY (SELECT TOP (1) 1 AS Trouve, CONVERT(varbinary(max), x.GDRG_FICHIER) AS Fichier, ISNULL(x.GDRG_NOM_FICHIER, '') AS NomFichier FROM v2.GED_RIG AS x WHERE x.GDRG_NUM_DOCUMENT = CONVERT(varchar(50), d.Numero) ORDER BY x.GDRG_ID_GED_RIG DESC) AS g"
                : "OUTER APPLY (SELECT CAST(NULL AS int) AS Trouve, CAST(NULL AS varbinary(max)) AS Fichier, '' AS NomFichier) AS g")}
            WHERE d.Id > @depuis
            ORDER BY d.Id
            """, cn, tx) { CommandTimeout = 600 })
        {
            cmd.Parameters.AddWithValue("@plafond", plafond);
            cmd.Parameters.AddWithValue("@depuis", depuis);
            await using var r = await cmd.ExecuteReaderAsync(System.Data.CommandBehavior.SequentialAccess, ct);
            while (await r.ReadAsync(ct))
            {
                var id = r.GetInt32(0);
                var numero = r.GetString(1);
                var libelle = r.GetString(2);
                var extension = r.GetString(3);
                var empreinte = r.IsDBNull(4) ? null : (byte[])r[4];
                var baseVidiged = r.IsDBNull(5) ? null : r.GetString(5);
                Guid? guidVidiged = r.IsDBNull(6) ? null : r.GetGuid(6);
                var trouve = !r.IsDBNull(7);
                var archive = r.IsDBNull(8) ? null : (byte[])r[8];
                var nomFichier = r.IsDBNull(9) ? "" : r.GetString(9);
                var examen = Examiner(trouve, archive, nomFichier, extension, empreinte, baseVidiged, guidVidiged);
                lus++;
                dernier = id;
                if (examen.Nature is not (AnomaliesGed.Absent or AnomaliesGed.Vidiged)) presents++;
                if (examen.Nature is null) lisibles++;
                else anomalies.Add(new AnomalieGed(id, numero, libelle, examen.Nature, examen.Detail ?? ""));
            }
        }
        if (lus == 0)
            return IssueGeste.Refuser(depuis == 0 ? "Aucun document n'est rangé dans la GED du greffe : rien à contrôler."
                                                  : "Aucun document rangé depuis le dernier contrôle : « Reprendre de zéro » contrôle à nouveau toute la GED.");
        var reste = await GedGreffe.ScalaireAsync(cn, tx, "SELECT TOP (1) 1 FROM sed.DocumentGed WHERE Id > @d", ct, new SqlParameter("@d", dernier)) is not null;
        int idControle;
        await using (var cmd = new SqlCommand("""
            INSERT INTO sed.ControleGed (Le, Par, Documents, Presents, Lisibles, DernierDocument, Reste) OUTPUT inserted.Id
            VALUES (@le, @par, @lus, @presents, @lisibles, @dernier, @reste)
            """, cn, tx))
        {
            cmd.Parameters.AddWithValue("@le", geste.Maintenant);
            cmd.Parameters.AddWithValue("@par", GedGreffe.Borne(geste.Agent.CompteWindows, 80));
            cmd.Parameters.AddWithValue("@lus", lus);
            cmd.Parameters.AddWithValue("@presents", presents);
            cmd.Parameters.AddWithValue("@lisibles", lisibles);
            cmd.Parameters.AddWithValue("@dernier", dernier);
            cmd.Parameters.AddWithValue("@reste", reste);
            idControle = (int)(await cmd.ExecuteScalarAsync(ct))!;
        }
        foreach (var a in anomalies)
        {
            await using var cmd = new SqlCommand("""
                INSERT INTO sed.AnomalieGed (IdControle, IdDocument, Numero, Nature, Detail) VALUES (@c, @d, @n, @nature, @detail)
                """, cn, tx);
            cmd.Parameters.AddWithValue("@c", idControle);
            cmd.Parameters.AddWithValue("@d", a.IdDocument);
            cmd.Parameters.AddWithValue("@n", a.Numero);
            cmd.Parameters.AddWithValue("@nature", a.Nature);
            cmd.Parameters.AddWithValue("@detail", GedGreffe.Borne(a.Detail, 400));
            await cmd.ExecuteNonQueryAsync(ct);
        }
        var message = $"{lus} document(s) contrôlé(s) : {lisibles} présent(s) et lisible(s), {anomalies.Count} anomalie(s)."
                      + (reste ? " D'autres documents restent à contrôler : « Poursuivre »." : "");
        return IssueGeste.Ecrit(message, [idControle.ToString(CultureInfo.InvariantCulture)],
            new TraceGeste(GedGreffe.Famille, "le contrôle du stockage des documents", idControle.ToString(CultureInfo.InvariantCulture), "a cree", null,
                new { Depuis = depuis, Documents = lus, Presents = presents, Lisibles = lisibles, Anomalies = anomalies.Count, Dernier = dernier, Reste = reste }));
    }

    /// <summary>Le dernier controle et ses anomalies (Id 0 : aucun encore), et le nombre de documents ranges.</summary>
    internal static async Task<ControleGedLu> DernierAsync(SqlConnection cn, CancellationToken ct)
    {
        var ranges = Convert.ToInt32(await GedGreffe.ScalaireAsync(cn, null, "SELECT COUNT(*) FROM sed.DocumentGed", ct), CultureInfo.InvariantCulture);
        await using var cmd = new SqlCommand("""
            SELECT TOP (1) Id, Le, Par, Documents, Presents, Lisibles, DernierDocument, Reste FROM sed.ControleGed ORDER BY Id DESC;
            SELECT a.IdDocument, a.Numero, ISNULL(d.Libelle, ''), a.Nature, a.Detail FROM sed.AnomalieGed AS a
            LEFT JOIN sed.DocumentGed AS d ON d.Id = a.IdDocument
            WHERE a.IdControle = (SELECT MAX(Id) FROM sed.ControleGed) ORDER BY a.IdDocument;
            """, cn);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return new ControleGedLu(0, null, "", 0, 0, 0, 0, ranges > 0, ranges, []);
        var c = new ControleGedLu(r.GetInt32(0), r.GetDateTime(1), r.GetString(2), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6), r.GetBoolean(7),
                                  ranges, []);
        await r.NextResultAsync(ct);
        var anomalies = new List<AnomalieGed>();
        while (await r.ReadAsync(ct)) anomalies.Add(new AnomalieGed(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)));
        return c with { Anomalies = [.. anomalies] };
    }
}
