using System.Data;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;
using UglyToad.PdfPig;
using static RigV3.Serveur.Socle.Echanges.EnvoiLrar;

namespace RigV3.Serveur.Socle.Echanges;

// Doublure locale du centre, tables de test uniquement. RigPlieuse/Impression/Parametres.cs:11,
// ImpFileDifferee.cs:35, ImpEnveloppe.cs:1077-1082 et ImpFichier.cs:123-176, 282-285, 346-347.
// L'importeur va chercher les PDF par (greffe, type, id). Pas de service de dépôt, pas d'annonce.
internal sealed class Plieuse(SqlConnection cn, SqlTransaction tx, string greffe)
{
    /// <summary>La transaction d'une étape des recommandés : numéroter, ranger la lettre fabriquée, remettre au centre. Toutes prennent le même verrou
    /// avant leur première lecture. Elles touchent les mêmes tables (edi.LettreRecommandee, v2.DEMANDE_EDITION, v2.GROUPE_IMPRESSION) dans des ordres
    /// différents : deux préparations qui s'y croisaient se bloquaient l'une l'autre, et SQL Server en tuait une (erreur 1205, 25/12/2026).</summary>
    internal static async Task<SqlTransaction> OuvrirEtapeAsync(SqlConnection cn, IsolationLevel niveau, CancellationToken ct)
    {
        var tx = (SqlTransaction)await cn.BeginTransactionAsync(niveau, ct);
        try
        {
            await using var cmd = new SqlCommand("""
                DECLARE @r int;
                EXEC @r=sys.sp_getapplock @Resource='IMPORT_PLIEUSE', @LockMode='Exclusive', @LockOwner='Transaction';
                IF @r<0 THROW 51003,'Import LRAR non verrouillé',1;
                """, cn, tx);
            await cmd.ExecuteNonQueryAsync(ct);
            return tx;
        }
        catch
        {
            await tx.DisposeAsync();
            throw;
        }
    }

    /// <summary>Un réglage de RIG_PARAMETRE, repris dans la base V3 (commun.RIG_PARAMETRE, REC-016) : celui du greffe @g, sinon le commun
    /// (RigParametre.GetRigParametre, RigParametre.cs:271-275).</summary>
    internal static string Reglage(string nom, string colonne) => $"""
        (SELECT TOP (1) {colonne} FROM commun.RIG_PARAMETRE WHERE PARAM_NOM='{nom}' AND (PARAM_CODE_GREFFE=@g OR NULLIF(PARAM_CODE_GREFFE,'') IS NULL)
         ORDER BY CASE WHEN PARAM_CODE_GREFFE=@g THEN 0 ELSE 1 END,PARAM_ID)
        """;

    internal async Task<List<FileImport>> Files(CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"""
            SELECT p.PARAM_VALEUR_STRING,p.PARAM_VALEUR_INT,p.PARAM_VALEUR_TEXT,f.IFIL_ID_IMP_FILE_DIFFEREE,
                   {Reglage("MSP_PAGE_GARDE_AUTO_DESACTIVATION", "CASE WHEN PARAM_VALEUR_BOOL=1 THEN PARAM_VALEUR_INT END")},
                   {Reglage("PLIEUSE_MODELE_DOC_PAR_CODE_PROCESSUS_ACTIF", "PARAM_VALEUR_BOOL")}
            FROM commun.RIG_PARAMETRE p CROSS JOIN dbo.IMP_FILE_DIFFEREE f
            WHERE f.IFIL_NOM_FILE='Impression Amitel' AND p.PARAM_NOM='MISE_SOUS_PLI2' AND p.PARAM_CODE_GREFFE=@g
            AND ISNULL({Reglage("CI_PREMIUM_DESACTIVATION", "PARAM_VALEUR_BOOL")},0)=0
            ORDER BY p.PARAM_ID
            """, cn, tx);
        cmd.Parameters.AddWithValue("@g", greffe);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var files = new List<FileImport>();
        while (await r.ReadAsync(ct))
            files.Add(new(r.GetString(0), r.GetInt32(1), r[2].ToString()!, r.GetInt32(3), r.IsDBNull(4) ? null : r.GetInt32(4), r[5] is true));
        return files;
    }

    private sealed record Fichier(Piece Piece, byte[] Pdf, int Pages, string Modele, string Bac, bool Duplex);

    private async Task<(string Modele, bool Adresse)> Modele(Piece p, FileImport file, bool premiere, CancellationToken ct)
    {
        if (p.Ligne) return (p.Modele!, true);
        var code = file.ParProcessus || p.Modele?.StartsWith(greffe + "-", StringComparison.Ordinal) == true
            ? p.Modele : greffe + "-" + p.Modele;
        await using var cmd = new SqlCommand("""
            SELECT (SELECT IMD_HAVE_ADRESSE FROM dbo.IMP_MODELE_DOC WHERE IMD_CODE_GREFFE=@g AND IMD_CODE_MODELE_DOC=@code),
                   (SELECT MQTT_ENTETE_FORMAT_PLIEUSE FROM v2.MAQUETTE WHERE MQTT_CODE_MAQUETTE=@m)
            """, cn, tx);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.AddWithValue("@code", code ?? "");
        cmd.Parameters.AddWithValue("@m", p.Modele ?? "");
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        if (premiere && r[0] is not true && r.IsDBNull(1))
            throw new InvalidDataException("Maquette inconnue, feuille de garde indéterminée.");
        if (file.ParProcessus || (r.IsDBNull(0) && r.IsDBNull(1)))
            code = p.ProcessusEdition.Length > 0 ? p.ProcessusEdition : "ETCREA_Avis_6901";
        if (code is not { Length: > 0 and < 50 }) throw new InvalidDataException("Code modèle invalide.");
        return (code, r[0] is true || r[1] is true);
    }

    private async Task<(byte[] Pdf, int Pages)> Document(Piece p, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(p.Document)) throw new InvalidDataException("Document non produit.");
        // ServiceFichiers/METIER/GedRig.cs:60-74. Ne jamais servir le cache d'une version antérieure.
        await using var cmd = new SqlCommand("""
            SELECT GDRG_FICHIER, GDRG_NOM_FICHIER, GDRG_FICHIER_PDF,
                   CASE WHEN GDRG_DATE_FICHIER_PDF>GDRG_DATE_ARCHIVAGE THEN 1 ELSE 0 END
            FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT=@doc
            """, cn, tx);
        cmd.Parameters.AddWithValue("@doc", p.Document);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) throw new InvalidDataException("Document absent de la GED.");
        var fichier = Ouvrir(r[0] as byte[], r[1].ToString()!, r[2] as byte[], r.GetInt32(3) == 1);
        if (await r.ReadAsync(ct)) throw new InvalidDataException("Plusieurs documents pour la même pièce.");
        return fichier;
    }

    internal static (byte[] Pdf, int Pages) Ouvrir(byte[]? archive, string nom, byte[]? versionPdf, bool aJour)
    {
        var pdf = aJour ? versionPdf : null;
        if (pdf == null && archive != null) pdf = FichierGed.Extraire(archive, nom, out _);
        if (pdf == null && archive == null && versionPdf == null) throw new InvalidDataException("PDF absent.");
        if (pdf == null || FichierGed.Type(pdf) != "application/pdf") throw new InvalidDataException("PDF non disponible ou périmé.");
        return (pdf, VerifierPdf(pdf));
    }

    internal static int VerifierPdf(byte[] pdf)
    {
        try
        {
            using var doc = PdfDocument.Open(pdf, new ParsingOptions { UseLenientParsing = false });
            if (doc.IsEncrypted || doc.NumberOfPages < 1) throw new InvalidDataException("PDF protégé ou vide.");
            for (var i = 1; i <= doc.NumberOfPages; i++) doc.GetPage(i);
            return doc.NumberOfPages;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            throw new InvalidDataException("PDF illisible.", ex);
        }
    }

    internal async Task<int> Recevoir(Pli pli, FileImport file, CancellationToken ct)
    {
        var premier = pli.Pieces[0];
        var fichiers = new List<Fichier>();
        bool garde = false;
        foreach (var piece in pli.Pieces)
        {
            var bac = piece.Bac.ToUpperInvariant() switch
            {
                "LRAR" or "SB3" or "USER1" or "2" => "LRAR",
                "SECURISE" or "SB" or "BOND" or "1" => "SECURISE",
                _ => "NORMAL"
            };
            if (bac == "LRAR")
            {
                if (!piece.Differe) continue;
                throw new InvalidDataException("Papier LRAR interdit à la plieuse.");
            }
            if (piece.Exemplaires < 1) throw new InvalidDataException("Nombre d'exemplaires nul.");
            var (modele, adresse) = await Modele(piece, file, piece == premier, ct);
            if (piece == premier && !adresse)
            {
                if (file.Garde is not (null or 0)) throw new InvalidDataException("Ajout automatique de la feuille de garde désactivé.");
                garde = file.Garde == null;
            }
            var (pdf, pages) = await Document(piece, ct);
            fichiers.Add(new(piece, pdf, pages, modele, bac, piece.RectoVerso || bac == "SECURISE"));
        }
        if (fichiers.Count == 0) throw new InvalidDataException("Aucune pièce à imprimer.");

        // Refus avant la première écriture. Ensuite tout échec doit remonter jusqu'au rollback.
        await using var cmd = new SqlCommand("""
            SELECT IFIC_ID_IMP_ENVELOPPE FROM dbo.IMP_FICHIER WHERE IFIC_CODE_GREFFE=@g
              AND IFIC_FICHIER_TYPE_FICHIER_RIG=@type AND IFIC_FICHIER_ID=@id
            """, cn, tx);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.AddWithValue("@type", premier.Type);
        var id = cmd.Parameters.Add("@id", SqlDbType.Int);
        foreach (var f in fichiers)
        {
            id.Value = f.Piece.Id;
            if (await cmd.ExecuteScalarAsync(ct) != null) throw new InvalidDataException("Pièce déjà présente au centre.");
        }
        cmd.CommandText = """
            INSERT dbo.IMP_ENVELOPPE(IENV_CODEGREFFE,IENV_NUM_DEMANDE,IENV_CODE_PROSS,IENV_DATE_VALIDATION,IENV_BLOC_ADRESSE,
              IENV_TYPE_TIMBRE,IENV_CIP_TYPE_ENVOI,IENV_CIP_REF_CLIENT,IENV_AJOUTER_FEUILLE_DE_GARDE_ADRESSE,
              IENV_NOM_FILE_RIG,IENV_ID_IMP_FILE_DIFFEREE,IENV_DELETED,IENV_NB_FEUILLE,IENV_NB_PAGES)
            VALUES(@g,@dem,@proc,@date,@adr,'3','1',@ref,@garde,@lot,@file,0,@feuilles,@pages);
            SELECT CAST(SCOPE_IDENTITY() AS int);
            """;
        cmd.Parameters.AddWithValue("@dem", premier.NumDemande);
        cmd.Parameters.AddWithValue("@proc", premier.Processus);
        cmd.Parameters.AddWithValue("@date", premier.Date);
        cmd.Parameters.AddWithValue("@adr", pli.Adresse);
        cmd.Parameters.AddWithValue("@ref", premier.Ligne ? DBNull.Value : premier.Reference);
        cmd.Parameters.AddWithValue("@garde", garde);
        cmd.Parameters.AddWithValue("@lot", premier.Lot);
        cmd.Parameters.AddWithValue("@file", file.Id);
        cmd.Parameters.AddWithValue("@feuilles", fichiers.Sum(f => (f.Duplex ? (f.Pages+1)/2 : f.Pages) * f.Piece.Exemplaires));
        cmd.Parameters.AddWithValue("@pages", fichiers.Sum(f => f.Pages * f.Piece.Exemplaires));
        int enveloppe = (int)(await cmd.ExecuteScalarAsync(ct))!;
        cmd.Parameters.AddWithValue("@env", enveloppe);
        cmd.CommandText = """
            INSERT dbo.IMP_FICHIER(IFIC_ID_IMP_ENVELOPPE,IFIC_CODE_GREFFE,IFIC_FICHIER_TYPE_FICHIER_RIG,IFIC_FICHIER_ID,
              IFIC_NUM_ORDRE,IFIC_CODE_PROSS,IFIC_CODE_MODELE_DOC,IFIC_NB_EXEMPLAIRE,IFIC_BAC_PAPIER,IFIC_RECTO_VERSO,IFIC_NB_PAGE,IFIC_FICHIER_PDF)
            VALUES(@env,@g,@type,@id,@ordre,@proc,@modele,@nb,@bac,@rv,@nbPages,@pdf)
            """;
        var ordre = cmd.Parameters.Add("@ordre", SqlDbType.Int);
        var modeleDoc = cmd.Parameters.Add("@modele", SqlDbType.VarChar, 50);
        var nb = cmd.Parameters.Add("@nb", SqlDbType.Int);
        var papier = cmd.Parameters.Add("@bac", SqlDbType.VarChar, 20);
        var rv = cmd.Parameters.Add("@rv", SqlDbType.Bit);
        var nbPages = cmd.Parameters.Add("@nbPages", SqlDbType.Int);
        var contenu = cmd.Parameters.Add("@pdf", SqlDbType.VarBinary, -1);
        for (int i = 0; i < fichiers.Count; i++)
        {
            var f = fichiers[i];
            id.Value = f.Piece.Id;
            ordre.Value = i;
            modeleDoc.Value = f.Modele;
            nb.Value = f.Piece.Exemplaires;
            papier.Value = f.Bac;
            rv.Value = f.Duplex;
            nbPages.Value = f.Pages;
            contenu.Value = f.Pdf;
            await cmd.ExecuteNonQueryAsync(ct);
        }

        // Une écriture n'est pas un accusé. Relire le pli complet après les éventuels déclencheurs SQL.
        cmd.CommandText = """
            SELECT IFIC_NUM_ORDRE,IFIC_FICHIER_ID,IFIC_FICHIER_PDF,IFIC_NB_PAGE,IFIC_CODE_MODELE_DOC,IFIC_NB_EXEMPLAIRE,
                   IFIC_RECTO_VERSO,IFIC_BAC_PAPIER,IFIC_FICHIER_TYPE_FICHIER_RIG,IFIC_CODE_GREFFE,IFIC_CODE_PROSS,
                   IENV_CIP_REF_CLIENT,IENV_BLOC_ADRESSE,IENV_NOM_FILE_RIG,IENV_CODE_PROSS,IENV_NUM_DEMANDE,IENV_CODEGREFFE
            FROM dbo.IMP_ENVELOPPE JOIN dbo.IMP_FICHIER ON IFIC_ID_IMP_ENVELOPPE=IENV_ID_IMP_ENVELOPPE
            WHERE IENV_ID_IMP_ENVELOPPE=@env AND IENV_DELETED=0 AND IENV_ID_IMP_FILE_DIFFEREE=@file
              AND IENV_DATE_VALIDATION=@date AND IENV_TYPE_TIMBRE='3' AND IENV_CIP_TYPE_ENVOI='1'
              AND IENV_AJOUTER_FEUILLE_DE_GARDE_ADRESSE=@garde AND IENV_NB_FEUILLE=@feuilles AND IENV_NB_PAGES=@pages
            ORDER BY IFIC_NUM_ORDRE
            """;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        for (int i = 0; i < fichiers.Count; i++)
        {
            var f = fichiers[i];
            if (!await r.ReadAsync(ct) || r.GetInt32(0) != i || r.GetInt32(1) != f.Piece.Id
                || r[2] is not byte[] pdf || !pdf.AsSpan().SequenceEqual(f.Pdf) || r.GetInt32(3) != f.Pages
                || r.GetString(4) != f.Modele || r.GetInt32(5) != f.Piece.Exemplaires || r.GetBoolean(6) != f.Duplex || r.GetString(7) != f.Bac
                || r.GetString(8) != f.Piece.Type || r.GetString(9) != greffe || r.GetString(10) != premier.Processus
                || (r[11] as string) != (premier.Ligne ? null : premier.Reference) || r.GetString(12) != pli.Adresse
                || r.GetString(13) != premier.Lot || r.GetString(14) != premier.Processus
                || r.GetString(15) != premier.NumDemande || r.GetString(16) != greffe)
                throw new InvalidOperationException("Réception du pli non confirmée.");
        }
        if (await r.ReadAsync(ct)) throw new InvalidOperationException("Pièce supplémentaire à la réception.");
        return enveloppe;
    }
}
