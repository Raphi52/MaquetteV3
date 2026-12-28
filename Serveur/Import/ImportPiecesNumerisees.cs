using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Serveur.Import;

/// <summary>
/// LA REPRISE DES PIECES NUMERISEES DE RIG v2 DANS LA GED DE LA V3. Lot 1 du plan-e7d4ca9f (passe 4, 21/12/2026 : « affranchir la V3 de la
/// V2 »). La V3 lit une piece numerisee dans v2.GED_RIG de sa base par son GUID (Serveur/Socle/EcransGeneres/PiecesNumerisees.cs) ; cette
/// reprise y copie le fichier depuis VidiGED, la GED de RIG v2. C'est le SEUL endroit de la V3 qui ouvre une base VidiGED : la reprise au passage
/// (Outils/Passage) reste, l'execution ne la lit plus. Deplacee de Serveur/Recopie le 25/12/2026 (lot 8 du plan-30d57fd7) : elle survit a la recopie.
///
/// QUELLES PIECES : (1) les pieces de v2.VIDIGED_INDEX de la base V3 (ordonnances, requetes : la base JUDICIAIRE, comme
/// FichierVidiged.GetFichier, RigMetier\JUDICIAIRE\VidigedIndex.cs:336) ; (2) les lignes de v2.GED_RIG qui POINTENT un document VidiGED
/// sans le porter (GDRG_GUID_VIDIGED et GDRG_BASE_VIDIGED, GDRG_FICHIER vide : GedRig.CreateGedRigFromVidiged, GedRig.cs:231-234), dans
/// leur base. Une piece deja en GED avec son fichier n'est pas relue. Les actes DEPOT transmis a l'INPI ont leur reprise a part, depuis
/// l'export du greffe (ReprisePiecesDepot).
///
/// LE LECTEUR (repris de RIG v2 tel que l'executait TitreExecutoireV2 avant ce lot) : la base au catalogue dbo.VIDIGED_BASE de la base
/// commune de RIG v2 (COMMUN_RIG, reglage RepriseCommune:CommunV2 ; RigVidigedbase.GetRigVidigedbase), compte direct, mot de passe
/// dechiffre par RigStringTools.RigDecrypter (RigTools\TOOLS\RigStringTools.cs:79-96, cle CLE_CRYPTAGE_VIDIGED, RigVidiged.cs:18) ; la
/// requete CD / FORMAT_DOCUMENT / DOCUMENT / CODE_FORMAT_DOCUMENT du GUID (les non detruits d'abord ; la ligne dont l'extension est celle du
/// fichier source arrete la lecture), le fichier du support CD.CHEMIN lu a OFFSET + 71 sur LONGUEUR - 1 octets
/// (RigMetierService\Vidiged\VidiGedReadOnly.cs:57-111). Une ligne compressee ou un support illisible (la V2 rend null) : la piece est
/// ILLISIBLE, nommee au bilan avec la cause.
///
/// L'ECRITURE : une ligne v2.GED_RIG par piece (GDRG_GUID_VIDIGED, GDRG_BASE_VIDIGED, GDRG_FICHIER = le fichier tel quel), relue par
/// PiecesNumerisees et comparee octet par octet a ce que VidiGED a rendu, dans la meme transaction : un ecart annule la piece.
/// </summary>
public static class ImportPiecesNumerisees
{
    /// <summary>CLE_CRYPTAGE_VIDIGED de RIG v2 (RigTools\TOOLS\RigVidiged.cs:18 ; RigMetierService\Vidiged\VidiGedReadOnly.cs:14).</summary>
    private const string CleCryptage = "Az5y2b9u3j4q4z1d54f5";

    /// <summary>La base des pieces de VIDIGED_INDEX (RIGVIDIGED.eBaseVidiged.JUDICIAIRE).</summary>
    public const string BaseJudiciaire = "JUDICIAIRE";

    /// <summary>L'auteur des lignes posees (GDRG_LOGIN_NT_ARCHIVAGE).</summary>
    public const string Auteur = "ImportPiecesNumerisees";

    /// <param name="Absentes">Les pieces que VidiGED n'a pas : RIG v2 non plus ne les ouvre.</param>
    public sealed record Bilan(int Ajoutees, int DejaPresentes, IReadOnlyList<string> Absentes, IReadOnlyList<string> Refus)
    {
        public bool SansEcart => Refus.Count == 0;

        /// <summary>Les pieces que VidiGED connait, mais dont le fichier ne s'est pas lu (support injoignable, tronque, compresse) : jamais confondues avec une
        /// piece absente, un partage de fichiers coupe les rendrait toutes.</summary>
        public IReadOnlyList<string> Illisibles { get; init; } = [];
    }

    /// <summary>Le chemin d'un support tel que ce poste le voit : le debut ecrit dans VidiGED (« E:\VidiGED ») remplace par celui d'une copie (« \\serveur\copie »).</summary>
    public sealed record Supports(string Ecrit, string Lu)
    {
        public static string Chemin(Supports? s, string chemin) => s is not null && chemin.StartsWith(s.Ecrit, StringComparison.OrdinalIgnoreCase) ? s.Lu + chemin[s.Ecrit.Length..] : chemin;
    }

    /// <summary>Copie dans la GED de <paramref name="v3"/> les pieces numerisees du greffe <paramref name="greffe"/> qu'elle n'a pas ; un second passage ne reprend que
    /// ce qui manque. <paramref name="v2"/> : la base RIG v2 du greffe, sur la meme instance, qui dit quelles pieces (le passage a sens unique : rien n'est recopie dans
    /// le schema v2). Sans elle : la recopie de ces tables dans la base V3 (« RigV3.Transfert pieces », jusqu'au retrait de l'ancien transfert).
    /// <paramref name="commun"/> : la base commune de RIG v2, qui dit ou sont les bases VidiGED et sous quel compte ; la V3 ne garde aucun mot de passe (SOC-001 CA08).</summary>
    public static async Task<Bilan> ReprendreAsync(SqlConnection v3, SqlConnection commun, string greffe, CancellationToken ct, SqlConnection? v2 = null, Supports? supports = null)
    {
        if (v2 is not null) await GedAsync(v3, v2.Database, ct);
        var demandes = await DemandeesAsync(v2 ?? v3, v2 is null, ct);
        var presentes = await PiecesNumerisees.EnGedAsync(v3, demandes.Select(p => p.Guid), ct);
        int ajoutees = 0;
        var absentes = new List<string>();
        var illisibles = new List<string>();
        var refus = new List<string>();
        foreach (var parBase in demandes.Where(p => !presentes.Contains(p.Guid)).GroupBy(p => p.Base, StringComparer.OrdinalIgnoreCase))
        {
            var (vidiged, motif) = await OuvrirAsync(commun, greffe, parBase.Key, ct);
            if (vidiged is null) { refus.Add(motif!); continue; }
            await using (vidiged)
                foreach (var (guid, nomBase) in parBase)
                {
                    var (fichier, extension, illisible) = await LireAsync(vidiged, guid, ct, supports);
                    if (fichier is null)
                        (illisible is null ? absentes : illisibles).Add($"{nomBase} {guid:D}{(illisible is null ? "" : $" ({illisible})")}");
                    else if (await EcrireAsync(v3, guid, nomBase, fichier, extension, ct) is { } ecart) refus.Add(ecart);
                    else ajoutees++;
                }
        }
        return new Bilan(ajoutees, presentes.Count, absentes, refus) { Illisibles = illisibles };
    }

    /// <summary>Les pieces de la base RIG v2 que la GED de la V3 n'a pas (apres la reprise : les absentes et les illisibles, et rien d'autre).</summary>
    public static async Task<int> ManquantesAsync(SqlConnection v3, SqlConnection v2, CancellationToken ct)
    {
        var demandes = await DemandeesAsync(v2, recopie: false, ct);
        return demandes.Count - (await PiecesNumerisees.EnGedAsync(v3, demandes.Select(p => p.Guid), ct)).Count;
    }

    /// <summary>AVANT le passage, sans rien ecrire : ce qui empecherait la reprise. <paramref name="commun"/> : la base commune de RIG v2, qui dit ou sont les bases
    /// VidiGED. Chaque base s'ouvre-t-elle, chacun de ses supports est-il la ? Les pieces ne se cherchent pas une a une : RIG_DEV en pointe 6 674 741.</summary>
    /// <returns>Les pieces a reprendre, les motifs, et les documents que portent les supports introuvables.</returns>
    public static async Task<(int Pieces, IReadOnlyList<string> Manques, int Illisibles)> VerifierAsync(SqlConnection v2, SqlConnection commun, string greffe, Supports? supports, CancellationToken ct)
    {
        var demandes = await DemandeesAsync(v2, recopie: false, ct);
        var manques = new List<string>();
        var illisibles = 0;
        foreach (var parBase in demandes.GroupBy(p => p.Base, StringComparer.OrdinalIgnoreCase))
        {
            var (vidiged, motif) = await OuvrirAsync(commun, greffe, parBase.Key, ct);
            if (vidiged is null) { manques.Add($"{motif} ({parBase.Count()} piece(s))"); continue; }
            await using (vidiged)
            {
                await using var cmd = new SqlCommand("SELECT CD.CHEMIN, COUNT(*) FROM CD INNER JOIN FORMAT_DOCUMENT ON CD.ID_CD = FORMAT_DOCUMENT.ID_CD GROUP BY CD.CHEMIN", vidiged) { CommandTimeout = 0 };
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                {
                    var chemin = Supports.Chemin(supports, (r.IsDBNull(0) ? "" : r.GetString(0)).Trim());
                    if (File.Exists(chemin)) continue;
                    illisibles += r.GetInt32(1);
                    if (manques.Count < 10) manques.Add($"support {parBase.Key} introuvable : {chemin} ({r.GetInt32(1)} document(s))");
                }
            }
        }
        return (demandes.Count, manques, illisibles);
    }

    /// <summary>Les pieces a reprendre, et la base VidiGED de chacune.</summary>
    private static async Task<List<(Guid Guid, string Base)>> DemandeesAsync(SqlConnection cn, bool recopie, CancellationToken ct)
    {
        var (index, ged) = recopie ? ("v2.VIDIGED_INDEX", "v2.GED_RIG") : ("dbo.VIDIGED_INDEX", "dbo.GED_RIG");
        var aLire = new List<(Guid Guid, string Base)>();
        if (await ExisteAsync(cn, index, ct))
            await using (var cmd = new SqlCommand($"SELECT DISTINCT TRY_CONVERT(uniqueidentifier, VGIDX_GUID_DOCUMENT) FROM {index} WHERE VGIDX_GUID_DOCUMENT IS NOT NULL", cn) { CommandTimeout = 0 })
            await using (var r = await cmd.ExecuteReaderAsync(ct))
                while (await r.ReadAsync(ct))
                    if (!r.IsDBNull(0)) aLire.Add((r.GetGuid(0), BaseJudiciaire));
        await using (var cmd = new SqlCommand($"""
            SELECT DISTINCT TRY_CONVERT(uniqueidentifier, GDRG_GUID_VIDIGED), LTRIM(RTRIM(GDRG_BASE_VIDIGED)) FROM {ged}
            WHERE GDRG_GUID_VIDIGED IS NOT NULL AND ISNULL(GDRG_BASE_VIDIGED, '') <> '' AND GDRG_FICHIER IS NULL AND GDRG_FICHIER_PDF IS NULL
            """, cn) { CommandTimeout = 0 })
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) if (!r.IsDBNull(0)) aLire.Add((r.GetGuid(0), r.GetString(1)));
        return [.. aLire.DistinctBy(p => p.Guid)];
    }

    /// <summary>La GED de la base V3 : les ecrans la lisent encore dans v2.GED_RIG, que rien ne cree dans une base remplie par le seul import. Elle prend les colonnes
    /// de celle du greffe, vide. Le jour ou les pieces passent dans doc.Piece (lot 9 du plan-ed72ac5b), ce geste et <see cref="EcrireAsync"/> changent ensemble.</summary>
    private static async Task GedAsync(SqlConnection v3, string baseV2, CancellationToken ct)
    {
        if (await ExisteAsync(v3, "v2.GED_RIG", ct)) return;
        await using var cmd = new SqlCommand($"""
            IF SCHEMA_ID(N'v2') IS NULL EXEC (N'CREATE SCHEMA v2');
            EXEC (N'SELECT TOP (0) * INTO v2.GED_RIG FROM [{baseV2.Replace("]", "]]").Replace("'", "''")}].dbo.GED_RIG;
                    CREATE INDEX IX_GED_RIG_GuidVidiged ON v2.GED_RIG (GDRG_GUID_VIDIGED);');
            """, v3);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task<(SqlConnection? Vidiged, string? Motif)> OuvrirAsync(SqlConnection commun, string greffe, string nomBase, CancellationToken ct)
    {
        var (chaine, motif) = await CatalogueAsync(commun, greffe, nomBase, ct);
        if (chaine is null) return (null, motif);
        var vidiged = new SqlConnection(chaine);
        try
        {
            await vidiged.OpenAsync(ct);
            return (vidiged, null);
        }
        catch (SqlException e)
        {
            await vidiged.DisposeAsync();
            return (null, $"La base {nomBase} de la GED de RIG v2 du greffe {greffe} n'a pas pu être ouverte : {e.Message}");
        }
    }

    private sealed record Place(string Chemin, int Offset, int Longueur, bool Compression, string Extension);

    /// <summary>Ou est le document <paramref name="guid"/> d'une base VidiGED ouverte, comme RIG v2 le cherche (VidiGedReadOnly.cs:57-111) ; null : elle ne l'a pas.</summary>
    private static async Task<Place?> PlaceAsync(SqlConnection vidiged, Guid guid, CancellationToken ct)
    {
        Place? place = null;
        await using var cmd = new SqlCommand("""
            SELECT CODE_FORMAT_DOCUMENT.EXTENSION, CD.CHEMIN, FORMAT_DOCUMENT.COMPRESSION, FORMAT_DOCUMENT.OFFSET, FORMAT_DOCUMENT.LONGUEUR,
                   DOCUMENT.NOM_DOC_SOURCE
            FROM CD
            INNER JOIN FORMAT_DOCUMENT ON CD.ID_CD = FORMAT_DOCUMENT.ID_CD
            INNER JOIN [DOCUMENT] ON FORMAT_DOCUMENT.ID_DOC = [DOCUMENT].ID_DOC
            INNER JOIN CODE_FORMAT_DOCUMENT ON FORMAT_DOCUMENT.CODE_FORMAT_DOCUMENT = CODE_FORMAT_DOCUMENT.CODE_FORMAT_DOCUMENT
            WHERE [DOCUMENT].GUID = @guid
            ORDER BY ISNULL(DATE_SUPPRESSION, GETDATE() + 1) DESC
            """, vidiged);
        // Un texte simple, comme le litteral de RIG v2 (DBString.ToSQL) : un nvarchar convertirait la colonne de DOCUMENT, ligne par ligne.
        cmd.Parameters.Add(new SqlParameter("@guid", SqlDbType.VarChar, 40) { Value = guid.ToString("D") });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        // VidiGedReadOnly.cs:80-96 : la derniere ligne lue, sauf celle dont l'extension est celle du fichier source, qui arrete la lecture.
        while (await r.ReadAsync(ct))
        {
            var extension = (Convert.ToString(r["EXTENSION"], CultureInfo.InvariantCulture) ?? "").Trim().TrimStart('.');
            place = new Place(Convert.ToString(r["CHEMIN"], CultureInfo.InvariantCulture)?.Trim() ?? "", Convert.ToInt32(r["OFFSET"], CultureInfo.InvariantCulture) + 71,
                Convert.ToInt32(r["LONGUEUR"], CultureInfo.InvariantCulture) - 1,
                r["COMPRESSION"] is bool c ? c : Convert.ToInt32(r["COMPRESSION"], CultureInfo.InvariantCulture) != 0, extension);
            var source = Convert.ToString(r["NOM_DOC_SOURCE"], CultureInfo.InvariantCulture) ?? "";
            if (string.Equals("." + extension, Path.GetExtension(source), StringComparison.OrdinalIgnoreCase)) break;
        }
        return place;
    }

    /// <summary>Le fichier du document <paramref name="guid"/> d'une base VidiGED ouverte : (octets, extension, -) ; (null, -, -) s'il n'y est pas ; (null, -, la cause)
    /// s'il y est compresse ou illisible -- RIG v2 rend null dans les deux cas (VidiGedReadOnly.cs:103-106).</summary>
    public static async Task<(byte[]? Fichier, string Extension, string? Illisible)> LireAsync(SqlConnection vidiged, Guid guid, CancellationToken ct, Supports? supports = null)
    {
        if (await PlaceAsync(vidiged, guid, ct) is not { } place) return (null, "", null);
        if (place.Compression) return (null, "", "compresse");
        if (place.Longueur <= 0) return (null, "", "longueur nulle");
        try
        {
            await using var f = new FileStream(Supports.Chemin(supports, place.Chemin), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            f.Seek(place.Offset, SeekOrigin.Begin);
            var octets = new byte[place.Longueur];
            await f.ReadExactlyAsync(octets, ct);
            return (octets, place.Extension.ToLowerInvariant(), null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return (null, "", e.Message);
        }
    }

    /// <summary>RigStringTools.RigDecrypter (RigTools\TOOLS\RigStringTools.cs:79-96) : chaque paire hexadecimale, XOR la cle.</summary>
    public static string? Dechiffrer(string chiffre)
    {
        if (string.IsNullOrEmpty(chiffre)) return null;
        var clair = new StringBuilder(chiffre.Length / 2);
        for (int i = 0, k = 0; i + 1 < chiffre.Length; i += 2, k++)
        {
            if (k == CleCryptage.Length) k = 0;
            clair.Append((char)(Convert.ToInt32(chiffre.Substring(i, 2), 16) ^ CleCryptage[k]));
        }
        return clair.ToString();
    }

    /// <summary>La chaine de la base <paramref name="nomBase"/> du greffe, lue au catalogue de la base commune de RIG v2 ; ou le motif.</summary>
    private static async Task<(string? Chaine, string? Motif)> CatalogueAsync(SqlConnection cn, string greffe, string nomBase, CancellationToken ct)
    {
        if (!await ExisteAsync(cn, "dbo.VIDIGED_BASE", ct))
            return (null, $"Le catalogue des bases de la GED de RIG v2 (dbo.VIDIGED_BASE) est absent de la base {cn.Database}, reglee comme base commune de RIG v2.");
        await using var cmd = new SqlCommand($"""
            SELECT TOP (1) VIDB_SERVEUR_BD, VIDB_NOMBASE_BD, VIDB_USER_DIRECT, VIDB_PWD_DIRECT FROM dbo.VIDIGED_BASE
            WHERE VIDB_CODE_GREFFE = @g AND VIDB_NOM = @n ORDER BY VIDB_ID_VIDB
            """, cn);
        cmd.Parameters.AddWithValue("@g", greffe);
        cmd.Parameters.AddWithValue("@n", nomBase);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            return (null, $"La base {nomBase} de la GED de RIG v2 du greffe {greffe} n'est pas au catalogue dbo.VIDIGED_BASE de {cn.Database}.");
        string T(int i) => r.IsDBNull(i) ? "" : Convert.ToString(r[i], CultureInfo.InvariantCulture)!.Trim();
        return (new SqlConnectionStringBuilder
        {
            DataSource = T(0), InitialCatalog = T(1), UserID = T(2), Password = Dechiffrer(T(3)) ?? "", ApplicationName = "RigV3.ImportPiecesNumerisees",
            ApplicationIntent = ApplicationIntent.ReadOnly, TrustServerCertificate = true, ConnectTimeout = 15,
        }.ConnectionString, null);
    }

    /// <summary>Pose le fichier en GED, le relit par <see cref="PiecesNumerisees"/> et le compare ; null, ou l'ecart (rien n'est garde).</summary>
    private static async Task<string?> EcrireAsync(SqlConnection v3, Guid guid, string nomBase, byte[] fichier, string extension, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await v3.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await using (var cmd = new SqlCommand("""
            INSERT v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_GUID_VIDIGED, GDRG_BASE_VIDIGED, GDRG_EXTENSION, GDRG_NOM_FICHIER, GDRG_FICHIER,
                               GDRG_DATE_ARCHIVAGE, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_VIDIGED_X, GDRG_REFERENCE)
            VALUES (CONVERT(varchar(36), NEWID()), @guid, @base, @ext, @nom, @fichier, GETDATE(), @auteur, 0, 'VIDIGED')
            """, v3, tx))
        {
            cmd.Parameters.AddWithValue("@guid", guid);
            cmd.Parameters.AddWithValue("@base", nomBase);
            cmd.Parameters.AddWithValue("@ext", extension.Length > 0 ? extension : "pdf");
            cmd.Parameters.AddWithValue("@nom", $"{guid:D}.{(extension.Length > 0 ? extension : "pdf")}");
            cmd.Parameters.Add("@fichier", SqlDbType.VarBinary, -1).Value = fichier;
            cmd.Parameters.AddWithValue("@auteur", Auteur);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        var relu = await PiecesNumerisees.LireAsync(v3, tx, guid, ct);
        if (relu.Fichier is null || !relu.Fichier.AsSpan().SequenceEqual(fichier))
        {
            await tx.RollbackAsync(ct);
            return $"{nomBase} {guid:D} : la copie relue dans la GED de RIG V3 diffère du fichier de RIG v2 ({relu.Motif ?? $"{relu.Fichier?.Length ?? 0} octets contre {fichier.Length}"}).";
        }
        await tx.CommitAsync(ct);
        return null;
    }

    private static async Task<bool> ExisteAsync(SqlConnection cn, string table, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT OBJECT_ID(@t)", cn);
        cmd.Parameters.AddWithValue("@t", table);
        return await cmd.ExecuteScalarAsync(ct) is not (null or DBNull);
    }
}
