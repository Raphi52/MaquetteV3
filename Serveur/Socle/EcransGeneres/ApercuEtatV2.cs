using System.Data;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using RigV3.Contrats.EcransGeneres;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// L'APERÇU À L'ÉCRAN D'UN ÉTAT DE RIG v2 que la V3 a posé dans la file des éditions (EditionsEtatsV2.PoserAsync : type FUSION_CRYSTAL,
/// paramètres TitreEtat, NOMRPT, REQUETE, NB_LIGNES, TOTAL...). Décision du chef pour le lot 47 du plan-0b5d53ce : « l'aperçu couvre aussi
/// les états posés par EditionsEtatsV2.PoserAsync (Expresso : liste des clients, étiquettes, évolution du CA, lettres de relance, tarifs du
/// lot 15). Leur bouton s'appelle « Visualiser » comme dans RIG v2, qui les ouvre à l'écran. »
/// SOURCE : RIG v2 ouvre ces états à l'écran (RigCrystalReport, D:\RigApplication\Source\DllRapportCrystal\RigCrystalFactu), sans passer par
/// sa file ; et son service d'édition ne les produirait pas : son greffon FUSION_CRYSTAL lit le paramètre « SQL » et une maquette de la GED
/// (Outils\DLL\RigEditionLot2\Generation\PlugIn_G_FUSION_CRYSTAL.cs:15-31), que la demande posée par la V3 n'a pas. La V3 rend donc l'état
/// elle-même, en PDF, quand l'agent le visualise (EditionsV2.DocumentAsync, route RoutesEcransGeneres.DocumentEdition) : le titre de l'état,
/// les colonnes et les lignes de sa REQUETE relue à l'ouverture (comme le greffon de RIG v2 exécute la requête de sa demande, :31), puis le
/// nombre de lignes et les totaux que la demande porte. Le tableau des éditions d'un geste offre « Visualiser » sur ces états
/// (EditionsV2.VisualisablesAsync, appelé par EcrivainEcran.JouerAsync).
/// GARDE : seule une SIMPLE LECTURE est exécutée (elle commence par SELECT ou WITH, sans mot d'écriture ni d'exécution : EstUneLecture),
/// dans une transaction toujours annulée, 60 s au plus, <see cref="LignesMax"/> lignes au plus (au-delà, l'aperçu le dit en pied de page).
/// La confiance est celle de RIG v2 : la requête vient de la demande d'édition, dans la base du greffe, que seuls la V3 et les services de
/// RIG v2 écrivent -- et le service de RIG v2 exécute de même celle de ses demandes ; seul un agent admis ouvre la route.
/// ÉCART NOMMÉ : la mise en page du fichier Crystal (NOMRPT : intitulés, regroupements, logo du greffe) n'est pas reprise -- la V3 n'a pas de
/// moteur Crystal ; l'aperçu montre les colonnes de la requête sous leur nom.
/// </summary>
internal static class ApercuEtatV2
{
    /// <summary>Le type de génération d'un état (DemandeEdition.eTypeGeneration.FUSION_CRYSTAL, posé par EditionsEtatsV2.PoserAsync).</summary>
    internal const string TypeEtat = "FUSION_CRYSTAL";

    /// <summary>Le type des etats que RIG v2 fabrique sur le poste puis enregistre comme un document deja fait (les avis d'admission, CreancesPcV2.AvisAsync) :
    /// la V3 les pose sous ce type avec leur REQUETE, et les fabrique a l'ouverture.</summary>
    internal const string TypeEtatDuPoste = "EMISSION_SIMPLE";

    /// <summary>Les lignes montrées au plus ; au-delà, le pied de page le dit.</summary>
    internal const int LignesMax = 5000;

    /// <summary>Le refus d'une requête qui n'est pas une lecture (une demande que la V3 n'a pas posée).</summary>
    internal const string PasUneLecture = "L'état ne s'affiche pas : sa requête n'est pas une simple lecture (SELECT).";

    static ApercuEtatV2() => GlobalFontSettings.UseWindowsFontsUnderWindows = true;

    /// <summary>Les paramètres d'un état posé par la V3 : son titre (TitreEtat), sa requête (REQUETE), le nombre de lignes à la pose
    /// (NB_LIGNES) et ses autres valeurs (TOTAL, TOTAL_HT...), dans l'ordre de la liste de paramètres.</summary>
    internal sealed record Parametres(string Titre, string Requete, int? Lignes, IReadOnlyList<(string Cle, string Valeur)> Totaux);

    /// <summary>Les paramètres de l'état d'une demande d'édition, lus de sa liste de paramètres (ListeParametre.GetXmlParametre :
    /// &lt;PARAMETRES cle="valeur" ... /&gt;) ; null si ce n'est pas un état (l'un des deux types) portant une REQUETE.</summary>
    internal static Parametres? Lire(string? typeGeneration, string? liste)
    {
        if (typeGeneration?.Trim() is not (TypeEtat or TypeEtatDuPoste) || string.IsNullOrWhiteSpace(liste)) return null;
        XElement racine;
        try { racine = XElement.Parse(liste); }
        catch (XmlException) { return null; }
        var requete = (string?)racine.Attribute("REQUETE");
        if (racine.Name != "PARAMETRES" || string.IsNullOrWhiteSpace(requete)) return null;
        int? lignes = int.TryParse((string?)racine.Attribute("NB_LIGNES"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
        var totaux = racine.Attributes()
            .Where(a => a.Name.LocalName is not ("TitreEtat" or "NOMRPT" or "REQUETE" or "NB_LIGNES" or "CodeGreffe"))
            .Select(a => (a.Name.LocalName, a.Value)).ToList();
        return new Parametres(((string?)racine.Attribute("TitreEtat") ?? "État").Trim(), requete, lignes, totaux);
    }

    /// <summary>Les colonnes de v2.DEMANDE_EDITION qui portent un état existent (une base de banc peut ne pas les avoir).</summary>
    internal static async Task<bool> ColonnesAsync(SqlConnection baseGreffe, SqlTransaction? tx, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT CASE WHEN COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_GENERATION') IS NOT NULL
                         AND COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_PARAMETRE_GENERATION') IS NOT NULL THEN 1 ELSE 0 END
            """, baseGreffe, tx);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1;
    }

    /// <summary>L'aperçu de l'édition <paramref name="idEdition"/> si c'est un état posé par la V3 ; null sinon (un document que le service
    /// d'édition de RIG v2 doit produire). <paramref name="maintenant"/> : l'heure du greffe (SED-015 CA05), qui date le rangement.</summary>
    internal static async Task<DocumentEdition?> DocumentAsync(SqlConnection baseGreffe, int idEdition, DateTime maintenant, CancellationToken ct)
    {
        if (!await ColonnesAsync(baseGreffe, null, ct)) return null;
        Parametres? etat;
        string? liste;
        await using (var cmd = new SqlCommand(
            "SELECT DMNED_TYPE_GENERATION, CONVERT(nvarchar(max), DMNED_PARAMETRE_GENERATION) FROM v2.DEMANDE_EDITION WHERE DMNED_ID_DMNED = @id", baseGreffe))
        {
            cmd.Parameters.AddWithValue("@id", idEdition);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            liste = r.IsDBNull(1) ? null : r.GetString(1);
            etat = Lire(r.IsDBNull(0) ? null : r.GetString(0), liste);
        }
        if (etat is null) return null;
        // Une maquette que la V3 fabrique elle-meme (Socle/Editions, lot 4 du plan-72560f4a) : le vrai document plutot que le tableau generique ;
        // range en GED et lie a l'edition, comme le service d'edition de RIG v2 range l'etat genere (lot 5 du plan-e7d4ca9f, ProductionV3). Le
        // tableau generique, lui, n'est qu'un apercu de la V3 : il n'entre pas en GED.
        if (await Editions.MaquettesV3.DocumentAsync(baseGreffe, liste, maintenant, ct) is { } document)
            return await Editions.ProductionV3.RangerFabriqueAsync(baseGreffe, idEdition, document, maintenant, ct);
        var nom = NomFichier(etat.Titre, idEdition);
        if (!EstUneLecture(etat.Requete)) return new DocumentEdition(nom, null, null, PasUneLecture);
        var (colonnes, lignes, tronque) = await LignesAsync(baseGreffe, etat.Requete, ct);
        return new DocumentEdition(nom, "application/pdf", Pdf(etat, colonnes, lignes, tronque, DateTime.Now));
    }

    /// <summary>Les mots d'une écriture ou d'une exécution : T-SQL enchaîne deux instructions sans point-virgule (« SELECT 1 DELETE ... »),
    /// une requête qui en porte un n'est pas exécutée.</summary>
    private static readonly System.Text.RegularExpressions.Regex Ecriture = new(
        @"\b(INSERT|UPDATE|DELETE|MERGE|DROP|ALTER|CREATE|TRUNCATE|EXEC|EXECUTE|GRANT|REVOKE|DENY|BACKUP|RESTORE|SHUTDOWN|KILL|DBCC|RECONFIGURE|WAITFOR|OPENROWSET|OPENDATASOURCE|OPENQUERY|INTO)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Vrai : la requête est une simple lecture -- elle commence par SELECT ou WITH (les requêtes d'EditionsEtatsV2.Etat) et ne porte
    /// aucun mot d'écriture ni d'exécution (<see cref="Ecriture"/>).</summary>
    internal static bool EstUneLecture(string requete)
    {
        var t = requete.TrimStart();
        return (t.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || t.StartsWith("WITH", StringComparison.OrdinalIgnoreCase))
               && !Ecriture.IsMatch(t);
    }

    /// <summary>Les colonnes et les lignes de la requête, en texte, dans une transaction annulée ensuite (rien de ce qu'elle ferait ne reste).</summary>
    private static async Task<(string[] Colonnes, List<string[]> Lignes, bool Tronque)> LignesAsync(SqlConnection baseGreffe, string requete, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            await using var cmd = new SqlCommand(requete, baseGreffe, tx) { CommandTimeout = 60 };
            await using var r = await cmd.ExecuteReaderAsync(ct);
            var colonnes = Enumerable.Range(0, r.FieldCount).Select(r.GetName).ToArray();
            var lignes = new List<string[]>();
            var tronque = false;
            while (await r.ReadAsync(ct))
            {
                if (lignes.Count == LignesMax) { tronque = true; break; }
                var ligne = new string[r.FieldCount];
                for (var i = 0; i < r.FieldCount; i++) ligne[i] = Texte(r.GetValue(i));
                lignes.Add(ligne);
            }
            return (colonnes, lignes, tronque);
        }
        finally
        {
            await tx.RollbackAsync(CancellationToken.None);
        }
    }

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Une valeur en texte, comme un état l'imprime : date jj/mm/aaaa (heure si elle n'est pas minuit), montant à deux décimales.</summary>
    internal static string Texte(object valeur) => valeur switch
    {
        DBNull or null => "",
        DateTime d => d.TimeOfDay == TimeSpan.Zero ? d.ToString("dd/MM/yyyy", Fr) : d.ToString("dd/MM/yyyy HH:mm", Fr),
        decimal m => m.ToString("N2", Fr),
        double v => v.ToString("N2", Fr),
        bool b => b ? "oui" : "non",
        byte[] => "(binaire)",
        _ => Convert.ToString(valeur, Fr)?.Trim() ?? "",
    };

    private static string NomFichier(string titre, int idEdition)
    {
        var propre = new string([.. titre.Select(c => Path.GetInvalidFileNameChars().Contains(c) || char.IsControl(c) ? ' ' : c)]).Trim();
        if (propre.Length > 80) propre = propre[..80].Trim();
        return (propre.Length > 0 ? propre : $"etat-{idEdition.ToString(CultureInfo.InvariantCulture)}") + ".pdf";
    }

    // La page : A4 à l'italienne, en points.
    private const double Largeur = 842, Hauteur = 595, Marge = 28, HauteurLigne = 10;

    /// <summary>L'état en PDF : le titre et la date d'édition, puis les colonnes (en-tête répété sur chaque page) et les lignes, puis le pied
    /// (nombre de lignes et totaux de la demande) et « page n / N ». Le titre et le nombre de lignes sont aussi dans les propriétés du PDF.</summary>
    internal static byte[] Pdf(Parametres etat, string[] colonnes, List<string[]> lignes, bool tronque, DateTime edite)
    {
        using var doc = new PdfDocument();
        doc.Info.Title = etat.Titre;
        doc.Info.Subject = $"{lignes.Count.ToString(CultureInfo.InvariantCulture)} lignes";
        doc.Info.Creator = "RIG v3";
        var titre = new XFont("Arial", 12, XFontStyleEx.Bold);
        var petit = new XFont("Arial", 7);
        var gras = new XFont("Arial", 7, XFontStyleEx.Bold);
        var utile = Largeur - 2 * Marge;

        // Les largeurs de colonnes, au prorata de leur contenu (de 4 à 40 caractères).
        var poids = colonnes.Select((c, i) => (double)Math.Clamp(
            Math.Max(c.Length, lignes.Take(500).Select(l => l[i].Length).DefaultIfEmpty(0).Max()), 4, 40)).ToArray();
        var somme = poids.Sum();
        var largeurs = poids.Select(p => somme > 0 ? utile * p / somme : utile).ToArray();

        XGraphics? gfx = null;
        double y = 0;
        void NouvellePage(bool premiere)
        {
            gfx?.Dispose();
            var page = doc.AddPage();
            page.Width = XUnit.FromPoint(Largeur);
            page.Height = XUnit.FromPoint(Hauteur);
            gfx = XGraphics.FromPdfPage(page);
            y = Marge;
            if (premiere)
            {
                foreach (var ligneTitre in etat.Titre.Replace("\r", "").Split('\n'))
                {
                    gfx.DrawString(Couper(gfx, ligneTitre, titre, utile), titre, XBrushes.Black, new XRect(Marge, y, utile, 16), XStringFormats.TopLeft);
                    y += 16;
                }
                gfx.DrawString($"Édité le {edite.ToString("dd/MM/yyyy à HH:mm", Fr)}", petit, XBrushes.Gray, new XRect(Marge, y, utile, 10), XStringFormats.TopLeft);
                y += 16;
            }
            // L'en-tête des colonnes.
            gfx.DrawRectangle(XBrushes.Gainsboro, Marge, y, utile, HauteurLigne + 2);
            var x = Marge;
            for (var i = 0; i < colonnes.Length; i++)
            {
                gfx.DrawString(Couper(gfx, colonnes[i], gras, largeurs[i] - 3), gras, XBrushes.Black, new XRect(x + 1.5, y + 1, largeurs[i] - 3, HauteurLigne), XStringFormats.TopLeft);
                x += largeurs[i];
            }
            y += HauteurLigne + 3;
        }

        NouvellePage(true);
        foreach (var ligne in lignes)
        {
            if (y + HauteurLigne > Hauteur - Marge - 14) NouvellePage(false);
            var x = Marge;
            for (var i = 0; i < ligne.Length; i++)
            {
                gfx!.DrawString(Couper(gfx, ligne[i], petit, largeurs[i] - 3), petit, XBrushes.Black, new XRect(x + 1.5, y, largeurs[i] - 3, HauteurLigne), XStringFormats.TopLeft);
                x += largeurs[i];
            }
            y += HauteurLigne;
        }

        // Le pied : les lignes lues (et celles de la pose si elles different), les totaux de la demande.
        var pied = new List<string> { $"{lignes.Count.ToString(CultureInfo.InvariantCulture)} ligne{(lignes.Count > 1 ? "s" : "")}" };
        if (tronque) pied[0] += $" montrées (l'état en a davantage : l'aperçu s'arrête à {LignesMax.ToString(CultureInfo.InvariantCulture)})";
        else if (etat.Lignes is { } posees && posees != lignes.Count) pied[0] += $" (à la pose : {posees.ToString(CultureInfo.InvariantCulture)})";
        foreach (var (cle, valeur) in etat.Totaux)
            pied.Add($"{cle} : {(decimal.TryParse(valeur, NumberStyles.Number, CultureInfo.InvariantCulture, out var m) ? m.ToString("N2", Fr) : valeur)}");
        if (y + 2 + HauteurLigne * pied.Count > Hauteur - Marge - 14) NouvellePage(false);
        gfx!.DrawLine(XPens.Gray, Marge, y + 1, Marge + utile, y + 1);
        y += 3;
        foreach (var p in pied)
        {
            gfx.DrawString(Couper(gfx, p, gras, utile), gras, XBrushes.Black, new XRect(Marge, y, utile, HauteurLigne), XStringFormats.TopLeft);
            y += HauteurLigne;
        }
        gfx.Dispose();

        // « page n / N », une fois toutes les pages connues.
        for (var n = 0; n < doc.PageCount; n++)
        {
            using var g = XGraphics.FromPdfPage(doc.Pages[n], XGraphicsPdfPageOptions.Append);
            g.DrawString($"page {n + 1} / {doc.PageCount}", petit, XBrushes.Gray,
                new XRect(Marge, Hauteur - Marge - 8, utile, 10), XStringFormats.TopRight);
        }
        using var sortie = new MemoryStream();
        doc.Save(sortie, false);
        return sortie.ToArray();
    }

    /// <summary>Le texte coupé à la largeur, terminé par « … » s'il dépasse (recherche dichotomique de la longueur qui tient).</summary>
    private static string Couper(XGraphics gfx, string s, XFont fonte, double largeur)
    {
        if (s.Length == 0 || gfx.MeasureString(s, fonte).Width <= largeur) return s;
        int bas = 0, haut = s.Length;
        while (bas < haut)
        {
            var milieu = (bas + haut + 1) / 2;
            if (gfx.MeasureString(s[..milieu] + "…", fonte).Width <= largeur) bas = milieu; else haut = milieu - 1;
        }
        return bas == 0 ? "" : s[..bas] + "…";
    }
}
