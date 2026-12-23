using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using PdfSharp.Drawing;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.Editions;

/// <summary>
/// LA LISTE DES DEPOTS PC CREES par « Dépôts PC en masse » (parametre d'edition LDEPPCM, maquette Crystal 3801_LDEPPCM, ListeDEPPCM.rpt ; lot 12 du plan-9ec7f16d, 23/12/2026). RIG v2
/// (Source\RIG\DLL\Processus\PROC_DEPPCM\PROC_DEPPCM.cs:41-90) ecrit dans la demande d'edition le nom du greffe, le titre et une requete dont seule la liste des depots change ;
/// son service (PlugIn_G_FUSION_CRYSTAL.cs) la joue et la fusionne. La V3 pose la meme demande (EcrivainDepotsPcEnMasse) ; elle ne joue pas cette requete, elle en lit les numeros
/// de depot et relit elle-meme la date, le numero, la procedure et son affaire, dans l'ordre de creation des depots. Quatre colonnes, un cadre par ligne, en Times New Roman.
/// </summary>
public static class ListeDepotsPc
{
    private const string TypeGeneration = "FUSION_CRYSTAL";

    /// <summary>La requete de RIG v2 : le reste est fixe, « in ('…', '…') » est la liste des depots.</summary>
    private static readonly Regex Requete = new(@"^\s*select \[DPTPC_DATE\], \[DPTPC_NUM_DEPOT\], \[PRCLL_NUM_PC\], \[PRCLL_NOM_AFFAIRE\] from \[DEPOT_PC\].*where \[DPTPC_NUMERO_SOURCE\] in \((?<l>[^()]*)\)\s*$",
                                                      RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline);

    private static bool Repris(string maquette) => maquette.Trim().EndsWith("_LDEPPCM", StringComparison.OrdinalIgnoreCase);

    public sealed record Depot(DateTime? Date, string NumeroPc, string Affaire, string NumeroDepot);

    /// <summary>Les depots que nomme la requete <paramref name="sql"/> ; null : ce n'est pas celle de RIG v2.</summary>
    public static async Task<IReadOnlyList<Depot>?> DepotsAsync(SqlConnection cn, string sql, CancellationToken ct)
    {
        if (Requete.Match(sql) is not { Success: true } m) return null;
        var sources = m.Groups["l"].Value.Split(',').Select(s => s.Trim().Trim('\'')).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var depots = new List<(int Id, Depot Depot)>();
        foreach (var lot in sources.Chunk(1000))
        {
            var marques = lot.Select((_, i) => $"@s{i}").ToArray();
            await using var cmd = new SqlCommand($"""
                SELECT d.DPTPC_ID_DPTPC, d.DPTPC_DATE, p.PRCLL_NUM_PC, p.PRCLL_NOM_AFFAIRE, d.DPTPC_NUM_DEPOT FROM v2.DEPOT_PC AS d JOIN v2.EVENEMENT_PROCEDURE AS e ON e.EVNPR_ID_EVNPR = d.DPTPC_ID_EVNPR
                JOIN v2.PROCEDURE_COLLECTIVE AS p ON p.PRCLL_ID_PRCLL = e.EVNPR_ID_PRCLL WHERE d.DPTPC_NUMERO_SOURCE IN ({string.Join(", ", marques)})
                """, cn);
            foreach (var (s, i) in lot.Select((s, i) => (s, i))) cmd.Parameters.AddWithValue(marques[i], s);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                depots.Add((r.GetInt32(0), new Depot(r[1] as DateTime?, FluxModelesHtml.Texte(r[2]).Trim(), FluxModelesHtml.Texte(r[3]).Trim(), FluxModelesHtml.Texte(r[4]).Trim())));
        }
        return [.. depots.OrderBy(d => d.Id).Select(d => d.Depot)];
    }

    /// <summary>La liste en PDF, a la mise en page de la maquette Crystal ; l'en-tete du tableau et de la page revient sur chaque page.</summary>
    public static byte[] Pdf(IReadOnlyList<Depot> depots, string greffe, string titre, DateTime date)
    {
        using var pdf = new DocumentPdf(titre, $"{depots.Count.ToString(CultureInfo.InvariantCulture)} dépôts");
        var (normal, affaire, gras) = (DocumentPdf.Police(10), DocumentPdf.Police(9), DocumentPdf.Police(10, gras: true));
        var italique = new XFont("Times New Roman", 10, XFontStyleEx.BoldItalic);
        double[] col = [24, 102, 187.5, 456, 570.5];
        const double haut = 93.5, bas = 800, ligne = 13.9;

        // La hauteur de chaque ligne (une affaire longue passe a la ligne), puis les pages.
        pdf.NouvellePage();
        var lignes = depots.Select(d => (Depot: d, Affaire: pdf.Couper(d.Affaire, affaire, col[3] - col[2] - 7))).ToList();
        var pages = new List<List<(Depot Depot, IReadOnlyList<string> Affaire)>> { new() };
        var y = haut + 15;
        foreach (var l in lignes)
        {
            var h = Hauteur(l.Affaire.Count);
            if (y + h > bas) { pages.Add([]); y = haut + 15; }
            pages[^1].Add(l);
            y += h;
        }
        for (var p = 0; p < pages.Count; p++)
        {
            if (p > 0) pdf.NouvellePage();
            pdf.Texte(col[0] + 1, 14, greffe, italique);
            pdf.Texte(0, 14, $"{(p + 1).ToString(CultureInfo.InvariantCulture)} / {pages.Count.ToString(CultureInfo.InvariantCulture)}", gras, 575.5, XStringAlignment.Far);
            pdf.Texte(0, 29, date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), gras, 575.5, XStringAlignment.Far);
            pdf.Texte(0, 51, titre, DocumentPdf.Police(12, gras: true), 606, XStringAlignment.Center);
            y = haut;
            Rangee(["Date", "N° PC", "", "N° dépôt"], 15, gras);
            pdf.Texte(col[2], y + 2, "Désignation", gras, col[3] - col[2], XStringAlignment.Center);
            y += 15;
            foreach (var (d, noms) in pages[p])
            {
                var h = Hauteur(noms.Count);
                Rangee([d.Date?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "", d.NumeroPc, "", d.NumeroDepot], h, normal);
                for (var i = 0; i < noms.Count; i++) pdf.Texte(col[2] + 3, y + 1.5 + 10.5 * i, noms[i], affaire);
                y += h;
            }
        }
        return pdf.Enregistrer();

        static double Hauteur(int lignesDAffaire) => lignesDAffaire <= 1 ? ligne : ligne + 10.3 * (lignesDAffaire - 1);
        void Rangee(string[] cellules, double h, XFont police)
        {
            pdf.Cadre(col[0], y, col[^1] - col[0], h, 0.8);
            for (var i = 0; i < cellules.Length; i++)
            {
                if (i > 0) pdf.Trait(col[i], y, col[i], y + h, 0.8);
                pdf.Texte(col[i], y + 1.5, cellules[i], police, col[i + 1] - col[i], XStringAlignment.Center);
            }
        }
    }

    /// <summary>« Visualiser » d'une de ces listes que RIG v2 n'a pas produite ; null : la V3 ne la fabrique pas.</summary>
    public static async Task<DocumentEdition?> DocumentAsync(SqlConnection cn, int id, DateTime maintenant, CancellationToken ct)
    {
        if (await MoteurModelesHtml.EditionAsync(cn, id, ct, type: TypeGeneration) is not { } e || !Repris(e.Maquette)) return null;
        if (await DepotsAsync(cn, e.Parametres.GetValueOrDefault("SQL", ""), ct) is not { } depots) return null;
        return new DocumentEdition(Path.ChangeExtension(MoteurModelesHtml.NomFichier(e.Libelle.Length > 0 ? e.Libelle : e.Maquette), ".pdf"), "application/pdf",
            Pdf(depots, e.Parametres.GetValueOrDefault("GreffeNom", ""), e.Parametres.GetValueOrDefault("TitreEtat", e.Libelle), maintenant));
    }

    /// <summary>Parmi <paramref name="ids"/>, les listes non produites que la V3 fabrique.</summary>
    public static async Task<IReadOnlyCollection<int>> FabricablesAsync(SqlConnection cn, IReadOnlyCollection<int> ids, CancellationToken ct)
    {
        var fabricables = new List<int>();
        if (ids.Count == 0) return fabricables;
        var marques = ids.Select((_, i) => $"@e{i}").ToArray();
        await using var cmd = new SqlCommand($"""
            SELECT DMNED_ID_DMNED, ISNULL(DMNED_CODE_MAQUETTE, ''), CONVERT(nvarchar(max), DMNED_PARAMETRE_GENERATION) FROM v2.DEMANDE_EDITION
            WHERE DMNED_ID_DMNED IN ({string.Join(", ", marques)}) AND DMNED_NUM_DOCUMENT_EDITION IS NULL AND DMNED_TYPE_GENERATION = '{TypeGeneration}'
            """, cn);
        var n = 0;
        foreach (var id in ids) cmd.Parameters.AddWithValue(marques[n++], id);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            if (Repris(r.GetString(1)) && Requete.IsMatch(MoteurModelesHtml.ListeParametres(r.IsDBNull(2) ? "" : r.GetString(2)).GetValueOrDefault("SQL", ""))) fabricables.Add(r.GetInt32(0));
        return fabricables;
    }
}
