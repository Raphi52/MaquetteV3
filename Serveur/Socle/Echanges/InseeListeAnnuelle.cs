using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Serveur.Socle.Echanges;

/// <summary>
/// LA LISTE ANNUELLE DE L'INSEE : les micro-entrepreneurs sortis du dispositif faute de chiffre d'affaires, que le greffe radie d'office (L. 613-4). Lot 30 du plan-9ec7f16d, 25/12/2026.
///
/// COMMENT ELLE ENTRE DANS RIG v2 : sans programme. Le classeur national de l'INSEE est chargé tel quel dans une table (INSEE_RADIATION_AE_JUILLET : 164 670 SIREN,
/// INSEE_RADIATION_AE_JUIN_2026 ; leurs colonnes en nvarchar(255) sont celles de l'assistant d'import), puis copié d'un bloc dans AVISIR : 940 avis à la même milliseconde le 23/01/2025, 505 le
/// 19/02/2026, évènement 90P, sans numéro de transmission ni code greffe, que le flux quotidien (arrêté le 22/03/2024) écrivait toujours.
/// CE QUE LA V3 FAIT, sur le même fichier (classeur .xlsx ou texte séparé) déposé dans « Echanges:Insee:DossierListesAnnuelles » :
///   - un avis 90P par SIREN qui a au greffe un dossier NON RADIÉ, comme RIG v2 (3801, liste de juillet 2026 : 503 des 503 SIREN qui y ont un dossier vivant) ;
///   - un dossier immatriculé APRÈS la date de radiation de la liste (l'entrepreneur s'est réimmatriculé) reçoit son avis déjà écarté, comme RIG v2 (18 sur 18 dans la liste de 2025) ;
///   - une liasse déjà reçue pour ce SIREN n'est pas reprise, ni la même sortie sous un autre numéro : une liste corrigée n'ajoute aucun double.
/// L'AGENT la traite dans « Radiation d'office » (LecteurRadiationsOffice) : il coche, radie (motif ROSS), ou retire de la liste ce qu'il ne radie pas.
/// </summary>
public static class ListeAnnuelleInsee
{
    public const string Code = "INSEE_LISTE_ANNUELLE", Evenement = "90P";

    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    /// <summary>Une ligne de la liste.</summary>
    internal sealed record Sortie(string Siren, DateTime Radiation, string Motif, string Liasse);

    /// <summary>Les sorties du fichier ; ses colonnes se reconnaissent à leur nom, dans n'importe quel ordre. Un SIREN mal formé est rendu à part.</summary>
    internal static (List<Sortie> Sorties, List<string> Illisibles) Lire(string nom, byte[] contenu)
    {
        var (sorties, illisibles) = (new List<Sortie>(), new List<string>());
        int[]? colonnes = null;
        var rang = 0;
        foreach (var ligne in contenu is [0x50, 0x4B, ..] ? Classeur(contenu) : Texte(contenu))
        {
            rang++;
            if (colonnes is null)
            {
                var noms = ligne.Select(c => c.Trim().ToLowerInvariant()).ToList();
                colonnes = [noms.IndexOf("siren"), noms.IndexOf("date_radiation_ul"), noms.IndexOf("motif_radiation"), noms.IndexOf("numero_liasse")];
                if (colonnes.Any(c => c < 0)) throw new InvalidDataException($"« {nom} » n'est pas la liste annuelle de l'INSEE : ses colonnes siren, date_radiation_ul, motif_radiation et numero_liasse ne s'y trouvent pas toutes");
                continue;
            }
            string V(int i) => colonnes[i] < ligne.Count ? ligne[colonnes[i]].Trim() : "";
            if (ligne.All(string.IsNullOrWhiteSpace)) continue;
            // Un classeur perd les zéros de tête d'un SIREN gardé en nombre.
            var siren = V(0).Replace(" ", "", StringComparison.Ordinal) is { Length: >= 6 and < 9 } court && court.All(char.IsAsciiDigit) ? court.PadLeft(9, '0') : V(0).Replace(" ", "", StringComparison.Ordinal);
            if (siren.Length != 9 || !siren.All(char.IsAsciiDigit) || Date(V(1)) is not { } le) { illisibles.Add(rang.ToString(C)); continue; }
            sorties.Add(new Sortie(siren, le, V(2), V(3)));
        }
        if (colonnes is null) throw new InvalidDataException($"« {nom} » est vide");
        return (sorties, illisibles);
    }

    private static DateTime? Date(string v)
        => DateTime.TryParseExact(v, ["yyyy-MM-dd", "dd/MM/yyyy", "yyyy-MM-dd HH:mm:ss", "dd/MM/yyyy HH:mm:ss"], C, DateTimeStyles.None, out var d) ? d.Date
         : double.TryParse(v, NumberStyles.Float, C, out var jours) && jours is > 30000 and < 80000 ? DateTime.FromOADate(jours).Date : null;

    private static IEnumerable<List<string>> Texte(byte[] contenu)
    {
        var texte = contenu.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()) || Utf8(contenu) ? new UTF8Encoding(false).GetString(contenu).TrimStart('\uFEFF') : FluxSortants.Ansi.GetString(contenu);
        var separateur = texte.AsSpan(0, Math.Max(0, texte.IndexOf('\n'))) is var tete && tete.Contains('\t') ? '\t' : tete.Contains(';') ? ';' : ',';
        var (cellules, cellule, dedans) = (new List<string>(), new StringBuilder(), false);
        foreach (var c in texte)
        {
            if (c == '"') dedans = !dedans;
            else if (c == separateur && !dedans) { cellules.Add(cellule.ToString()); cellule.Clear(); }
            else if (c == '\n' && !dedans) { cellules.Add(cellule.ToString()); cellule.Clear(); yield return cellules; cellules = []; }
            else if (c != '\r' || dedans) cellule.Append(c);
        }
        if (cellules.Count > 0 || cellule.Length > 0) { cellules.Add(cellule.ToString()); yield return cellules; }
    }

    private static bool Utf8(byte[] contenu)
    {
        try { _ = new UTF8Encoding(false, true).GetCharCount(contenu); return true; }
        catch (DecoderFallbackException) { return false; }
    }

    /// <summary>La première feuille d'un classeur Excel (ECMA-376, SpreadsheetML), ligne par ligne.</summary>
    private static IEnumerable<List<string>> Classeur(byte[] contenu)
    {
        using var zip = Ouvrir(contenu);
        var partagees = new List<string>();
        if (zip.GetEntry("xl/sharedStrings.xml") is { } chaines)
            using (var r = XmlReader.Create(chaines.Open()))
            {
                StringBuilder? texte = null;
                while (r.Read())
                    if (r.NodeType == XmlNodeType.Element && r.LocalName == "si") { texte = new StringBuilder(); if (r.IsEmptyElement) partagees.Add(""); }
                    else if (r.NodeType is XmlNodeType.Text or XmlNodeType.SignificantWhitespace && texte is not null) texte.Append(r.Value);
                    else if (r.NodeType == XmlNodeType.EndElement && r.LocalName == "si") partagees.Add(texte!.ToString());
            }
        var feuille = zip.GetEntry("xl/worksheets/sheet1.xml") ?? zip.Entries.Where(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.Ordinal)).OrderBy(e => e.FullName, StringComparer.Ordinal).FirstOrDefault()
            ?? throw new InvalidDataException("le classeur n'a aucune feuille");
        using var f = XmlReader.Create(feuille.Open());
        var (ligne, colonne, type, valeur) = (new List<string>(), 0, "", new StringBuilder());
        while (f.Read())
        {
            if (f.NodeType == XmlNodeType.Element && f.LocalName == "row") ligne = [];
            else if (f.NodeType == XmlNodeType.Element && f.LocalName == "c")
            {
                (type, colonne) = (f.GetAttribute("t") ?? "", f.GetAttribute("r") is { } place ? place.TakeWhile(char.IsAsciiLetter).Aggregate(0, (n, l) => n * 26 + (char.ToUpperInvariant(l) - 'A' + 1)) - 1 : ligne.Count);
                valeur.Clear();
            }
            else if (f.NodeType is XmlNodeType.Text or XmlNodeType.SignificantWhitespace) valeur.Append(f.Value);
            else if (f.NodeType == XmlNodeType.EndElement && f.LocalName == "c")
            {
                while (ligne.Count < colonne) ligne.Add("");
                ligne.Add(type == "s" ? partagees[int.Parse(valeur.ToString(), C)] : valeur.ToString());
            }
            else if (f.NodeType == XmlNodeType.EndElement && f.LocalName == "row") yield return ligne;
        }
    }

    private static ZipArchive Ouvrir(byte[] contenu)
    {
        try { return new ZipArchive(new MemoryStream(contenu), ZipArchiveMode.Read); }
        catch (InvalidDataException) { throw new InvalidDataException("le classeur est abîmé"); }
    }

    /// <summary>Reçoit la liste nationale et écrit les avis de chaque greffe actif. Une liste déjà reçue n'est pas reprise.</summary>
    public static async Task<(bool Pris, IReadOnlyList<string> Messages)> RecevoirAsync(SqlConnection commune, CatalogueGreffes catalogue, string nom, byte[] contenu, string? origine, IReadOnlyCollection<string> greffes, DateTime le,
        CancellationToken ct)
    {
        await using (var deja = new SqlCommand("SELECT TOP (1) Id FROM edi.FichierEntrant WHERE CodeEdi = @edi AND Etat = @traite AND HASHBYTES('SHA2_256', Contenu) = @h;", commune))
        {
            deja.Parameters.AddWithValue("@edi", Code);
            deja.Parameters.AddWithValue("@traite", EtatsFichierEntrant.Traite);
            deja.Parameters.AddWithValue("@h", SHA256.HashData(contenu));
            if (await deja.ExecuteScalarAsync(ct) is int id) return (false, [$"{Code} : la liste {nom} a déjà été reçue (fichier {id.ToString(C)}), elle n'est pas reprise"]);
        }
        var (messages, reference) = (new List<string>(), new ParametresV2());
        string? erreur = null;
        try
        {
            var (sorties, illisibles) = Lire(nom, contenu);
            reference.Fixer("Lignes", sorties.Count.ToString(C));
            if (illisibles.Count > 0) messages.Add($"{Code} : {nom}, {illisibles.Count.ToString(C)} ligne(s) sans SIREN ou sans date lisible, non reprises : {FluxEntrants.Couper(string.Join(", ", illisibles), 200)}");
            foreach (var greffe in greffes)
            {
                await using var cn = await catalogue.OuvrirBaseV3Async(greffe, ct);
                reference.Fixer(greffe, (await EcrireAsync(cn, sorties, le, ct)).ToString());
            }
        }
        catch (InvalidDataException e) { erreur = e.Message; }
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        var fichier = await FluxEntrants.InscrireFichierAsync(commune, tx, Code, nom, contenu is [0x50, 0x4B, ..] ? "XLS" : "CSV", contenu, EtatsFichierEntrant.Recu, le, origine, null, null, ct);
        foreach (var greffe in erreur is null ? greffes : [])
        {
            var flux = await FluxEntrants.AjouterFluxAsync(commune, tx, fichier, Code, greffe, "CSV", null, null, new ParametresV2().Fixer("NomFichierReçu", nom).Fixer("Avis", reference.Lire(greffe)).ToString(), le, ct);
            await FluxEntrants.ModifierFluxAsync(commune, tx, flux, EtatsFluxEntrant.Integre, null, null, ct);
        }
        await FluxEntrants.FinirFichierAsync(commune, tx, fichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur, le, null, null, ct);
        await tx.CommitAsync(ct);
        return (erreur is null, erreur is null ? messages : [$"{Code} : {erreur}"]);
    }

    /// <summary>Ce qui est entré au greffe : les avis à traiter, et ceux d'un entrepreneur réimmatriculé depuis.</summary>
    internal readonly record struct Bilan(int ATraiter, int Reimmatricules)
    {
        public override string ToString() => $"{ATraiter.ToString(C)} à traiter, {Reimmatricules.ToString(C)} réimmatriculé{(Reimmatricules > 1 ? "s" : "")}";
    }

    /// <summary>Les avis 90P du greffe, d'un bloc ; tout ou rien.</summary>
    internal static async Task<Bilan> EcrireAsync(SqlConnection baseGreffe, IReadOnlyList<Sortie> sorties, DateTime le, CancellationToken ct)
    {
        using var table = new System.Data.DataTable();
        table.Columns.Add("Rang", typeof(int)); table.Columns.Add("Siren", typeof(string)); table.Columns.Add("Radiation", typeof(DateTime)); table.Columns.Add("Motif", typeof(string)); table.Columns.Add("Liasse", typeof(string));
        foreach (var s in sorties) table.Rows.Add(table.Rows.Count, s.Siren, s.Radiation, s.Motif, FluxEntrants.Couper(s.Liasse, 12));
        await using var tx = (SqlTransaction)await baseGreffe.BeginTransactionAsync(ct);
        await using (var creer = new SqlCommand("CREATE TABLE #sortie (Rang int NOT NULL, Siren nvarchar(9) COLLATE DATABASE_DEFAULT NOT NULL, Radiation date NOT NULL, Motif nvarchar(max) COLLATE DATABASE_DEFAULT NULL, Liasse nvarchar(12) COLLATE DATABASE_DEFAULT NULL);", baseGreffe, tx))
            await creer.ExecuteNonQueryAsync(ct);
        using (var copie = new SqlBulkCopy(baseGreffe, SqlBulkCopyOptions.Default, tx) { DestinationTableName = "#sortie", BulkCopyTimeout = 300 }) await copie.WriteToServerAsync(table, ct);
        await using var cmd = new SqlCommand($"""
            DECLARE @base int = (SELECT ISNULL(MAX(AVSIR_ID_AVSIR), 0) FROM v2.AVISIR WITH (TABLOCKX, HOLDLOCK));
            SELECT s.Siren, s.Radiation, s.Motif, s.Liasse, CASE WHEN d.Depuis > s.Radiation THEN 1 ELSE 0 END AS Ecarte, ROW_NUMBER() OVER (ORDER BY s.Rang) AS N INTO #avis
            FROM (SELECT *, ROW_NUMBER() OVER (PARTITION BY Siren ORDER BY Radiation DESC, Rang) AS Place FROM #sortie) AS s
            CROSS APPLY (SELECT MAX(x.DateImmatriculation) AS Depuis, COUNT(*) AS Vivants FROM rcs.Dossier AS x WHERE x.Siren = s.Siren AND x.Genre = 'Rcs' AND x.DateRadiation IS NULL) AS d
            WHERE s.Place = 1 AND d.Vivants > 0
              AND NOT EXISTS (SELECT 1 FROM v2.AVISIR AS a WHERE a.AVSIR_SIREN = s.Siren AND a.AVSIR_EVENEMENT = '{Evenement}' AND (a.AVSIR_NLIAISON = s.Liasse OR a.AVSIR_DATEEVT IN (CONVERT(varchar(10), s.Radiation, 120), CONVERT(varchar(10), s.Radiation, 103))));
            -- La base reprise de RIG v2 numerote seule AVISIR ; celle d'un banc, non : le numero n'est donne que la. Pas de SET IDENTITY_INSERT :
            -- il demande le droit de modifier la table, que le compte de service n'a pas (docs/exploitation/mise-en-service.md).
            IF COLUMNPROPERTY(OBJECT_ID('v2.AVISIR'), 'AVSIR_ID_AVSIR', 'IsIdentity') = 1
                INSERT INTO v2.AVISIR (AVSIR_NLIAISON, AVSIR_SIREN, AVSIR_DATERECU, AVSIR_DATEEVT, AVSIR_EVENEMENT, AVSIR_MOTIFS_EMETTEUR, AVSIR_INHIBE_EVENEMENT)
                SELECT Liasse, Siren, @le, CONVERT(varchar(10), Radiation, 120), '{Evenement}', Motif, Ecarte FROM #avis ORDER BY N;
            ELSE
                INSERT INTO v2.AVISIR (AVSIR_ID_AVSIR, AVSIR_NLIAISON, AVSIR_SIREN, AVSIR_DATERECU, AVSIR_DATEEVT, AVSIR_EVENEMENT, AVSIR_MOTIFS_EMETTEUR, AVSIR_INHIBE_EVENEMENT)
                SELECT @base + N, Liasse, Siren, @le, CONVERT(varchar(10), Radiation, 120), '{Evenement}', Motif, Ecarte FROM #avis;
            SELECT ISNULL(SUM(1 - Ecarte), 0), ISNULL(SUM(Ecarte), 0) FROM #avis;
            DROP TABLE #avis; DROP TABLE #sortie;
            """, baseGreffe, tx) { CommandTimeout = 300 };
        cmd.Parameters.Add(new SqlParameter("@le", System.Data.SqlDbType.DateTime) { Value = le });
        Bilan bilan;
        await using (var r = await cmd.ExecuteReaderAsync(ct)) { await r.ReadAsync(ct); bilan = new Bilan(r.GetInt32(0), r.GetInt32(1)); }
        await tx.CommitAsync(ct);
        return bilan;
    }
}
