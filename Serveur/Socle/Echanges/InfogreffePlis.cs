using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.EcransGeneres;
using RigV3.Serveur.Socle.Editions;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>Ce qu'un passage a prepare : les plis deposes, et ce qui a empeche les autres (dit une seule fois par motif).</summary>
public sealed record BilanPlisInfogreffe(int Prets, IReadOnlyList<string> Erreurs);

/// <summary>
/// LE PLI D'UNE COMMANDE D'INFOGREFFE SERVIE : son recapitulatif (CMDWEB_1_IMP), puis le Kbis, l'acte ou le bilan commande, autant de fois que
/// demande, en un seul PDF. Il est depose dans un dossier : NI IMPRIME NI ENVOYE.
///   - recapitulatif : les textes de processusEditionCMDWEB.cs (adresses du greffe et du destinataire, reference, client, date, designation en trois
///     lignes). Sa mise en page est celle de la V3 : la maquette Word CMDWEB_1 n'est ni dans les sources de RIG v2, ni dans RIG_DEV ;
///   - Kbis : celui de la V3 (Editions/Kbis.cs) ; acte et bilan : le PDF de la GED, entier (processusEditionBORNEACTE.cs garde la page de garde).
/// Les lignes d'edition prennent alors l'etat « edite » de RIG v2 (LGEDT_ETAT_EDT E, LGEDT_ETAT 1, LGEDT_DATE_EDT) : un pli n'est jamais refait.
/// </summary>
public static class PlisInfogreffe
{
    public const string SousDossier = "Plis Infogreffe";

    // Les seules commandes RECUES PAR LA V3 : celles de RIG v2 portent le code de sa base EDI.
    private const string Attendus = $"""
        FROM v2.LIGNE_EDITION AS l JOIN rcs.Demande AS d ON d.Id = l.LGEDT_ID_DMND
        WHERE d.CodeFonction = 'CMD_WEB' AND l.LGEDT_CODE_MODELE_DOC = 'CMDWEB_1_IMP' AND l.LGEDT_DATE_EDT IS NULL
          AND l.LGEDT_TEXTE_PARAMETRE LIKE 'FLUX[_]ID=%;FLUX[_]CODEGREFFE={CommandesInfogreffe.BaseDesFlux};%'
        """;

    /// <summary>Un pli jamais essaye attend ; un pli empeche sera repris au prochain passage qui a du travail.</summary>
    public static async Task<bool> DusAsync(SqlConnection baseGreffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand($"SELECT CASE WHEN EXISTS (SELECT 1 {Attendus} AND l.LGEDT_INFO_DIAGNOSTIQUE IS NULL) THEN 1 ELSE 0 END", baseGreffe);
        return await cmd.ExecuteScalarAsync(ct) is 1;
    }

    private sealed record Pli(int Recapitulatif, int Demande, string Numero, string? Diagnostic, ParametresV2 Commande, string Destinataire);

    private sealed record Document(string Modele, int Nombre, ParametresV2 Parametres);

    public static async Task<BilanPlisInfogreffe> PreparerAsync(SqlConnection baseGreffe, string greffe, string dossier, DateTime maintenant, CancellationToken ct)
    {
        var plis = new List<Pli>();
        await using (var cmd = new SqlCommand($"""
            SELECT l.LGEDT_ID_LGEDT, d.Id AS DMND_ID_DMND, d.NumeroDemande AS DMND_NUM_DEMANDE, l.LGEDT_INFO_DIAGNOSTIQUE, l.LGEDT_TEXTE_PARAMETRE,
                   (SELECT i.INFDS_BLOC_ADRESSE FROM v2.INFO_DESTINATAIRE AS i WHERE i.INFDS_ID_INFDS = l.LGEDT_ID_INFDS) {Attendus} ORDER BY l.LGEDT_ID_LGEDT
            """, baseGreffe))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
                plis.Add(new Pli(r.GetInt32(0), r.GetInt32(1), r.GetString(2).Trim(), r[3] as string, new ParametresV2(r[4] as string), r[5] as string ?? ""));
        var (prets, erreurs) = (0, new List<string>());
        if (plis.Count == 0) return new BilanPlisInfogreffe(0, erreurs);
        Directory.CreateDirectory(dossier);
        foreach (var pli in plis)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var octets = await ComposerAsync(baseGreffe, greffe, pli, maintenant, ct);
                var chemin = Path.Combine(dossier, $"CMDWEB_{greffe}_{pli.Numero.Replace('/', '-')}.pdf");
                await File.WriteAllBytesAsync(chemin + ".tmp", octets, ct);
                File.Move(chemin + ".tmp", chemin, overwrite: true);
                await MarquerAsync("LGEDT_ETAT_EDT = 'E', LGEDT_ETAT = '1', LGEDT_DATE_EDT = @v, LGEDT_INFO_DIAGNOSTIQUE = NULL WHERE LGEDT_ID_DMND = @id", pli.Demande,
                    new SqlParameter("@v", SqlDbType.DateTime) { Value = maintenant });
                prets++;
            }
            catch (Exception e) when (e is InvalidDataException or InvalidOperationException or PdfReaderException)
            {
                var motif = FluxEntrants.Couper(e.Message, 255);
                if (motif == pli.Diagnostic) continue;
                await MarquerAsync("LGEDT_INFO_DIAGNOSTIQUE = @v WHERE LGEDT_ID_LGEDT = @id", pli.Recapitulatif, new SqlParameter("@v", motif));
                erreurs.Add($"Le pli de la commande {pli.Commande.Lire("REFERENCE")} (demande {pli.Numero}) attend : {e.Message}");
            }
        }
        return new BilanPlisInfogreffe(prets, erreurs);

        async Task MarquerAsync(string sql, int id, SqlParameter valeur)
        {
            await using var cmd = new SqlCommand("UPDATE v2.LIGNE_EDITION SET " + sql, baseGreffe);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.Add(valeur);
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task<byte[]> ComposerAsync(SqlConnection cn, string greffe, Pli pli, DateTime maintenant, CancellationToken ct)
    {
        var documents = new List<Document>();
        await using (var cmd = new SqlCommand("SELECT LGEDT_CODE_MODELE_DOC, LGEDT_NOMBRE, LGEDT_TEXTE_PARAMETRE FROM v2.LIGNE_EDITION WHERE LGEDT_ID_DMND = @d AND LGEDT_ID_LGEDT <> @l ORDER BY LGEDT_NUM_ORDRE", cn))
        {
            cmd.Parameters.AddWithValue("@d", pli.Demande);
            cmd.Parameters.AddWithValue("@l", pli.Recapitulatif);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) documents.Add(new Document(r.GetString(0), r.GetInt16(1), new ParametresV2(r[2] as string)));
        }
        var (pdf, designations) = (new List<byte[]>(), new List<string[]>());
        foreach (var d in documents)
        {
            var (octets, designation) = await DocumentAsync(cn, greffe, d, maintenant, ct);
            designations.Add(designation);
            pdf.AddRange(Enumerable.Repeat(octets, d.Nombre));
        }
        pdf.Insert(0, await RecapitulatifAsync(cn, pli, designations, ct));
        using var tout = new PdfDocument();
        tout.Info.Title = $"Commande Infogreffe {pli.Commande.Lire("REFERENCE")}";
        foreach (var octets in pdf)
        {
            using var source = PdfReader.Open(new MemoryStream(octets), PdfDocumentOpenMode.Import);
            foreach (var page in source.Pages) tout.AddPage(page);
        }
        using var sortie = new MemoryStream();
        tout.Save(sortie, false);
        return sortie.ToArray();
    }

    /// <summary>Le document commande et sa designation (RemplirDesignationKbis, RemplirDesignationBilan, RemplirDesignationActe).</summary>
    private static async Task<(byte[] Pdf, string[] Designation)> DocumentAsync(SqlConnection cn, string greffe, Document d, DateTime maintenant, CancellationToken ct)
    {
        var gestion = d.Parametres.Lire("numGestion") ?? "";
        var (id, siren, nom) = (0, "", "");
        await using (var cmd = new SqlCommand("""
            SELECT TOP (1) s.Id, ISNULL(s.Siren, ''), ISNULL(e.Denomination, ''), ISNULL(e.Civilite, ''), ISNULL(e.Patronyme, ''), ISNULL(e.Prenom, '')
            FROM rcs.Dossier AS s LEFT JOIN rcs.Identite AS e ON e.Id = s.IdIdentite
            WHERE s.Genre = 'Rcs' AND s.NumeroGestion = @n ORDER BY s.Id
            """, cn))
        {
            cmd.Parameters.AddWithValue("@n", gestion);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) throw new InvalidDataException($"Le dossier {gestion} est introuvable dans la base du greffe.");
            string T(int i) => r.GetString(i).Trim();
            (id, siren) = (r.GetInt32(0), T(1));
            nom = DepotsRcsV2.Designation(T(4).Length == 0 ? T(2) : "", T(3), T(4), T(5));
        }
        var dossier = gestion + (siren.Length == 9 ? $" (Siren : {siren[..3]} {siren[3..6]} {siren[6..]})" : siren.Length > 0 ? $" (Siren : {siren})" : "");
        var nombre = d.Nombre.ToString(CultureInfo.InvariantCulture) + " exemplaire" + (d.Nombre > 1 ? "s" : "");
        var adresse = (await DestinataireDossierV2.ReferentAsync(cn, null, id, ct))?.IdAdresse is { } a ? (await BordereauNumerisation.AdresseCompleteAsync(cn, a, ct))?.Trim() ?? "" : "";
        if (d.Modele == "KBISEDIT_1_PDF")
            return (await Kbis.PdfAsync(cn, gestion, maintenant, ct, greffe) ?? throw new InvalidDataException($"Le Kbis du dossier {gestion} n'a pas pu être composé."),
                [$"{nombre} d'extrait RCS du dossier {dossier}", nom, adresse]);

        if (!int.TryParse(d.Parametres.Lire("idActeDepose"), out var acte)) throw new InvalidDataException($"La ligne {d.Modele} ne porte aucun acte.");
        var (depot, description, guid) = ("", "", Guid.Empty);
        await using (var cmd = new SqlCommand("SELECT ISNULL(p.NumeroDepot, ''), ISNULL(a.Description, ''), a.GuidDocument FROM rcs.ActeDepose AS a JOIN rcs.Depot AS p ON p.Id = a.IdDepot WHERE a.Id = @a", cn))
        {
            cmd.Parameters.AddWithValue("@a", acte);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) (depot, description, guid) = (r.GetString(0).Trim(), r.GetString(1).Trim(), r.IsDBNull(2) ? Guid.Empty : r.GetGuid(2));
        }
        var (pdf, _) = await ReprisePiecesDepot.LireAsync(cn, acte, guid, ct);
        return (pdf, [d.Modele == "CMDBILAN_1_PDF" ? $"{nombre} du bilan {depot} du dossier {dossier}" : $"{nombre} de '{description}' {depot} du dossier {dossier}", nom, adresse]);
    }

    private static async Task<byte[]> RecapitulatifAsync(SqlConnection cn, Pli pli, List<string[]> designations, CancellationToken ct)
    {
        var parametres = await GreffeEditions.ParametresAsync(cn, ct);
        using var page = new DocumentPdf($"Commande Infogreffe {pli.Commande.Lire("REFERENCE")}", "CMDWEB_1_IMP");
        page.NouvellePage();
        var (normal, gras) = (DocumentPdf.Police(11), DocumentPdf.Police(11, gras: true));
        var y = 45.0;
        foreach (var ligne in parametres.AdresseEntete1.Concat(parametres.AdresseMin).Where(l => l.Trim().Length > 0)) { page.Texte(45, y, ligne.Trim(), normal); y += 14; }
        // Le bloc d'adresse tombe dans la fenetre d'une enveloppe DL (110 x 220), a droite.
        y = 145;
        foreach (var ligne in pli.Destinataire.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) { page.Texte(310, y, ligne, normal); y += 14; }
        y = 270;
        page.Texte(45, y, "Votre commande Infogreffe", DocumentPdf.Police(14, gras: true));
        y += 28;
        foreach (var (libelle, cle) in new[] { ("Référence de la commande :", "REFERENCE"), ("Identifiant client :", "IDENT_CLIENT"), ("Date de la commande :", "DATE_CMD") })
        {
            page.Texte(45, y, libelle, normal);
            page.Texte(200, y, pli.Commande.Lire(cle) ?? "", gras);
            y += 17;
        }
        y += 14;
        page.Trait(45, y, DocumentPdf.Largeur - 45, y);
        y += 12;
        foreach (var d in designations)
        {
            y = page.Paragraphe(45, y, DocumentPdf.Largeur - 90, d[0], gras, 15);
            foreach (var ligne in d.Skip(1).Where(l => l.Length > 0)) y = page.Paragraphe(60, y, DocumentPdf.Largeur - 105, ligne, normal, 15);
            y += 10;
        }
        return page.Enregistrer();
    }
}
