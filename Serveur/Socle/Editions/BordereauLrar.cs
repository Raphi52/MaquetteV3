using System.Globalization;
using Microsoft.Data.SqlClient;
using PdfSharp.Drawing;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LE BORDEREAU DES LETTRES RECOMMANDEES AVEC AR d'un groupe d'impression (maquette Crystal BordLRAR.rpt de RIG v2, le « descriptif de pli »
/// que La Poste valide comme preuve de depot ; RIG_DEV : 15 802 editions BORDLRAR_LOT2, 518 depuis 2025), fabrique par la V3 depuis sa base.
/// Lot 4 du plan-72560f4a (19/12/2026).
///
/// SOURCE : l'edition BORDLRAR_LOT2 est un etat FUSION_CRYSTAL du service d'edition de RIG v2 (Outils\DLL\RigEditionLot2\Generation\
/// PlugIn_G_FUSION_CRYSTAL.cs:13-60 : la requete SQL de ses parametres, #NUMERO_GROUPE# remplace par son groupe d'impression, puis la maquette
/// en Word) ; sa requete (parametre SQL de l'edition, RIG_DEV 4431521) lit, pour chaque lettre du groupe (DMNED_NUM_GROUPE, DMNED_RESUME = 0)
/// et son recommande (LRAR_INFOS) : le destinataire et son bloc d'adresse, le numero du recommande, et l'expediteur (INFO_GREFFE.LRAR_* et
/// l'adresse postale du greffe, GreffeEditions.ExpediteurLrarAsync). Les champs de la maquette sont ceux de BordLRAR.ttx.
/// CE QUE LE DOCUMENT IMPRIME (bordereau 4431521 du 24/03/2026, 37 lettres, 3 pages) : l'en-tete de La Poste, l'expediteur, le client
/// (Coclico, compte de suivi, site de depot), la date ; 15 plis par page -- l'identifiant du pli (le numero du recommande groupe 2-3-3-4-1),
/// le destinataire et son adresse telle quelle (« | » entre les lignes), la reference (le rang du pli), le niveau de garantie R1 ; le pied de
/// page (« Page n / N ») ; sur la derniere page, le nombre de lettres declarees.
/// La date du bordereau est donnee par l'appelant (RIG v2 imprime celle du jour de la generation).
/// Banc : tests\EditionsCheck (le PDF de la V3 compare, mot a mot et pli par pli, au document que RIG v2 a produit pour le meme groupe).
/// </summary>
// fix-ok: causes mesurees le 19/12/2026 -- le code greffe de l'adresse est celui d'INFO_GREFFE (9995 sur RIG_DEV depuis le printemps 2026,
// GreffeEditions.CodeGreffeAsync) et non un parametre impose ; un intitule et sa valeur a moins de 15 points se lisaient en un seul morceau.
public static class BordereauLrar
{
    /// <summary>La maquette de RIG v2 que ce bordereau remplace.</summary>
    public const string Maquette = "BordLRAR.rpt";

    /// <summary>Les plis par page de la maquette.</summary>
    public const int PlisParPage = 15;

    /// <summary>Une lettre du groupe.</summary>
    public sealed record Pli(int IdEdition, string NumeroRecommande, string Destinataire, string Adresse);

    /// <summary>Les lettres recommandees du groupe d'impression <paramref name="groupe"/>, dans l'ordre de leurs editions (ORDER BY
    /// DMNED_ID_DMNED de la requete de RIG v2).</summary>
    public static async Task<IReadOnlyList<Pli>> PlisAsync(SqlConnection cn, string groupe, CancellationToken ct)
    {
        var plis = new List<Pli>();
        await using var cmd = new SqlCommand("""
            SELECT de.DMNED_ID_DMNED, l.Numero AS LRARI_NUM_LRAR, ISNULL(de.DMNED_DESIGNATION_DESTINATAIRE, ''),
                   ISNULL(CONVERT(varchar(5000), de.DMNED_BLOC_ADRESSE_DESTINATAIRE), '')
            FROM v2.DEMANDE_EDITION AS de
            INNER JOIN edi.LettreRecommandee AS l ON l.Numero = de.DMNED_NUM_LRAR
            WHERE de.DMNED_NUM_GROUPE = @g AND de.DMNED_RESUME = 0
            ORDER BY de.DMNED_ID_DMNED
            """, cn);
        cmd.Parameters.AddWithValue("@g", groupe);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            plis.Add(new Pli(r.GetInt32(0), r.GetString(1).Trim(), r.GetString(2).Trim(), r.GetString(3).Trim()));
        return plis;
    }

    /// <summary>Le numero d'un recommande comme le bordereau l'imprime : « 2C03473990410 » donne « 2C 034 739 9041 0 ».</summary>
    public static string Identifiant(string numero)
    {
        var n = numero.Replace(" ", "", StringComparison.Ordinal);
        if (n.Length != 13) return numero;
        return $"{n[..2]} {n[2..5]} {n[5..8]} {n[8..12]} {n[12..]}";
    }

    /// <summary>Le bordereau du groupe <paramref name="groupe"/> en PDF, date du <paramref name="date"/> ; null si le groupe n'a aucune lettre
    /// recommandee. L'adresse de l'expediteur est celle du greffe <paramref name="codeGreffe"/>, par defaut INFO_GREFFE.CODE_GREFFE comme la
    /// requete de RIG v2 (GreffeEditions.CodeGreffeAsync).</summary>
    public static async Task<byte[]?> PdfAsync(SqlConnection cn, string groupe, DateTime date, CancellationToken ct, string? codeGreffe = null)
    {
        var plis = await PlisAsync(cn, groupe, ct);
        return plis.Count == 0 ? null : Pdf(plis, await GreffeEditions.ExpediteurLrarAsync(cn, codeGreffe, ct), date);
    }

    /// <summary>Le bordereau en PDF : <see cref="PlisParPage"/> plis par page.</summary>
    public static byte[] Pdf(IReadOnlyList<Pli> plis, GreffeEditions.ExpediteurLrar exp, DateTime date)
    {
        using var pdf = new DocumentPdf("BORDEREAU DE LETTRES RECOMMANDEES AVEC AR", $"{Maquette} — {plis.Count.ToString(CultureInfo.InvariantCulture)} lettres");
        var normal = DocumentPdf.Police(8);
        var gras = DocumentPdf.Police(8, gras: true);
        var titre = DocumentPdf.Police(11, gras: true);
        var pages = Math.Max(1, (plis.Count + PlisParPage - 1) / PlisParPage);
        const double g = 28, d = DocumentPdf.Largeur - 28;
        for (var p = 0; p < pages; p++)
        {
            pdf.NouvellePage();
            var derniere = p == pages - 1;
            // L'en-tete de La Poste.
            pdf.Texte(g, 24, "DESCRIPTIF DE PLI -- LETTRE RECOMMANDEE AVEC AR", titre);
            var y = pdf.Paragraphe(g, 42, d - g, "Descriptif de pli faisant office à lui seul de preuve de dépôt après validation de La Poste sauf si la case\n"
                                             + "Bordereau CEDRE - preuve de dépôt est cochée. Dans ce cas, la preuve de dépôt est constituée du présent document\n"
                                             + "accompagné du bordereau CEDRE portant le N° de dépôt indiqué ci-après.\n"
                                             + "Le client est responsable des informations portées sur le descriptif de plis.\n"
                                             + "La Poste n'est pas en mesure de délivrer la preuve de dépôt pour des plis qui ne sont pas décrits.", normal, 10);

            // L'expediteur et le client.
            y += 8;
            pdf.Cadre(g, y, (d - g) / 2 - 4, 66);
            pdf.Cadre(g + (d - g) / 2 + 4, y, (d - g) / 2 - 4, 66);
            pdf.Texte(g + 4, y + 3, "Expéditeur (Emetteur)", gras);
            pdf.Texte(g + (d - g) / 2 + 8, y + 3, "Client (Contractant)", gras);
            var gx = g + 4;
            var cx = g + (d - g) / 2 + 8;
            (string Intitule, string Valeur)[] expediteur =
                [("Raison Sociale", exp.RaisonSociale), ("Adresse", exp.AdresseLigne), ("Code postal", exp.CodePostal), ("Ville", exp.Localite)];
            (string Intitule, string Valeur)[] client =
            [
                ("N° de client (Coclico)", exp.NumeroCoclico), ("N° de Compte de Suivi", exp.NumeroCompteSuivi), ("Site de dépôt", exp.SiteDepot),
                ("Lieu", ""), ("Date", date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)),
            ];
            for (var i = 0; i < expediteur.Length; i++)
            {
                pdf.Texte(gx, y + 15 + 11 * i, expediteur[i].Intitule, normal);
                pdf.Texte(gx + 80, y + 15 + 11 * i, expediteur[i].Valeur, normal);
            }
            for (var i = 0; i < client.Length; i++)
            {
                pdf.Texte(cx, y + 15 + 10 * i, client[i].Intitule, normal);
                pdf.Texte(cx + 105, y + 15 + 10 * i, client[i].Valeur, normal);
            }

            // Les plis de la page.
            y += 76;
            pdf.Texte(g, y, "Descriptifs des plis déposés", gras);
            y += 12;
            double[] col = [g, g + 92, d - 110, d - 62, d - 30];
            pdf.Cadre(g, y, d - g, 20);
            pdf.Texte(col[0] + 3, y + 2, "Identifiant du", gras);
            pdf.Texte(col[0] + 3, y + 10, "pli", gras);
            pdf.Texte(col[1] + 3, y + 6, "Destinataire (Nom prénom ou raison sociale et adresse complète)", gras);
            pdf.Texte(col[2] + 3, y + 6, "Référence", gras);
            pdf.Texte(col[3] + 3, y + 6, "CRBT", gras);
            pdf.Texte(col[4] + 3, y + 6, "NG*", gras);
            y += 20;
            foreach (var (pli, rang) in plis.Select((x, i) => (x, i)).Skip(p * PlisParPage).Take(PlisParPage))
            {
                pdf.Cadre(g, y, d - g, 24);
                pdf.Texte(col[0] + 3, y + 3, Identifiant(pli.NumeroRecommande), normal);
                pdf.Texte(col[1] + 3, y + 3, pli.Destinataire, normal);
                pdf.Texte(col[1] + 3, y + 13, pli.Adresse, normal);
                pdf.Texte(col[2] + 3, y + 3, (rang + 1).ToString(CultureInfo.InvariantCulture), normal);
                pdf.Texte(col[4] + 3, y + 3, "R1", normal);
                y += 24;
            }
            foreach (var x in col.Skip(1)) pdf.Trait(x, y - 24 * Math.Min(PlisParPage, plis.Count - p * PlisParPage) - 20, x, y);

            // Le pied de page.
            y = DocumentPdf.Hauteur - 150;
            pdf.Texte(g, y, "* : Niveau de garantie (R1 pour tous les plis ou R2, R3", normal);
            pdf.Cadre(g, y + 14, 180, 60);
            pdf.Texte(g + 4, y + 17, "Bordereau CEDRE - preuve de dépôt", gras);
            pdf.Texte(g + 4, y + 30, "CT", normal);
            pdf.Texte(g + 4, y + 43, "N° de Dépôt", normal);
            if (derniere)
            {
                pdf.Cadre(g + 190, y + 14, 150, 60);
                pdf.Texte(g + 194, y + 17, "Nombre de lettres déclarées", gras);
                pdf.Texte(g + 194, y + 27, "pour ce dépôt", gras);
                pdf.Texte(g + 194, y + 40, plis.Count.ToString(CultureInfo.InvariantCulture), normal);
                pdf.Texte(g + 260, y + 40, "LETTRE RECOMMANDEE", normal);
                pdf.Texte(g + 260, y + 50, "AVEC AR", normal);
                pdf.Texte(g + 194, y + 62, "Signature du client", normal);
            }
            pdf.Cadre(d - 180, y + 14, 180, 60);
            pdf.Texte(d - 176, y + 17, "Partie réservée au contrôle postal", gras);
            pdf.Texte(d - 176, y + 30, "Visa après contrôle des quantités", normal);
            pdf.Texte(d - 176, y + 43, "Timbre à date", normal);
            pdf.Texte(d - 176, y + 56, "Commentaire :", normal);
            if (derniere)
            {
                pdf.Texte(g, y + 82, "Détail des lettres déclarées", gras);
                pdf.Texte(g + 120, y + 82, "LETTRE RECOMMANDEE", normal);
                pdf.Texte(g + 120, y + 92, "AVEC AR", normal);
            }
            pdf.Texte(0, DocumentPdf.Hauteur - 30, $"Page  {(p + 1).ToString(CultureInfo.InvariantCulture)} / {pages.ToString(CultureInfo.InvariantCulture)}",
                normal, DocumentPdf.Largeur - 28, XStringAlignment.Far);
        }
        return pdf.Enregistrer();
    }
}
