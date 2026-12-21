using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// LES PIECES NUMERISEES DE RIG v2 DANS LA GED DE LA V3. Lot 1 du plan-e7d4ca9f (passe 4, 21/12/2026 : « affranchir la V3 de la V2 »).
///
/// RIG v2 garde le fichier d'une piece numerisee (ordonnance, requete, acte, bilan, liasse) dans VidiGED, sa GED a part : des bases par
/// greffe (DEPOT, JUDICIAIRE...) cataloguees dans COMMUN_RIG.VIDIGED_BASE, et des fichiers de support sur disque. La V3 ne les ouvre plus :
/// la reprise (Serveur/Recopie/ReprisePiecesNumerisees.cs, RigV3.Transfert pieces ; et Serveur/Recopie/ReprisePiecesDepot.cs pour les actes
/// DEPOT de l'INPI) copie chaque fichier dans v2.GED_RIG de la base V3 du greffe, ou il est retrouve par son GUID (GDRG_GUID_VIDIGED, la
/// colonne meme par laquelle RIG v2 relie sa GED a VidiGED, GedRig.CreateGedRigFromVidiged, RigMetier\Divers\GedRig.cs:231-234).
///
/// Une ligne de GED qui ne fait que POINTER le document (rangee par la signature d'une ordonnance, la cloture, le suivi de la
/// dematerialisation : GDRG_FICHIER vide) n'est pas un fichier : seule compte une ligne qui porte l'archive (GDRG_FICHIER) ou sa version
/// PDF (GDRG_FICHIER_PDF), lue comme FichierGed la lit (archive ZIP ou fichier tel quel). Plusieurs copies au contenu different : refus
/// nomme, jamais un choix au hasard.
/// </summary>
public static class PiecesNumerisees
{
    /// <summary>Le fichier lu : ses octets, son nom (GDRG_NOM_FICHIER) ; ou null et pourquoi.</summary>
    public sealed record Lu(byte[]? Fichier, string Nom, string? Motif)
    {
        public bool Absent => Fichier is null && Motif is null;
    }

    private const string Requete = """
        SELECT ISNULL(GDRG_NOM_FICHIER, ''), GDRG_FICHIER,
               CASE WHEN GDRG_FICHIER IS NULL OR GDRG_DATE_FICHIER_PDF > GDRG_DATE_ARCHIVAGE THEN CONVERT(varbinary(max), GDRG_FICHIER_PDF) END
        FROM v2.GED_RIG
        WHERE GDRG_GUID_VIDIGED = @guid AND (GDRG_FICHIER IS NOT NULL OR GDRG_FICHIER_PDF IS NOT NULL)
        ORDER BY GDRG_NUM_DOCUMENT
        """;

    /// <summary>Le fichier de la piece <paramref name="guid"/> dans la GED de la base V3 : <see cref="Lu.Absent"/> si aucune ligne ne le
    /// porte (la piece n'est pas reprise), un motif si sa copie est illisible ou ambigue.</summary>
    public static async Task<Lu> LireAsync(SqlConnection baseGreffe, SqlTransaction? tx, Guid guid, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(Requete, baseGreffe, tx);
        cmd.Parameters.Add(new SqlParameter("@guid", System.Data.SqlDbType.UniqueIdentifier) { Value = guid });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await LireAsync(r, ct);
    }

    /// <summary>La meme lecture dans le geste en cours (sa connexion, sa transaction).</summary>
    internal static async Task<Lu> LireAsync(GesteEnCours geste, Guid guid, CancellationToken ct)
    {
        await using var r = await geste.LireAsync(Requete, ct, new SqlParameter("@guid", System.Data.SqlDbType.UniqueIdentifier) { Value = guid });
        return await LireAsync(r, ct);
    }

    private static async Task<Lu> LireAsync(SqlDataReader r, CancellationToken ct)
    {
        byte[]? fichier = null;
        var nom = "";
        while (await r.ReadAsync(ct))
        {
            var octets = r.IsDBNull(2) ? null : (byte[])r[2];
            string? motif = null;
            if (octets is null && !r.IsDBNull(1)) octets = FichierGed.Extraire((byte[])r[1], r.GetString(0), out motif);
            if (octets is null) return new Lu(null, r.GetString(0), motif ?? "Le fichier de la pièce numérisée est illisible dans la GED de RIG V3.");
            if (fichier is not null && !fichier.AsSpan().SequenceEqual(octets))
                return new Lu(null, nom, "La GED de RIG V3 porte deux fichiers différents pour cette pièce numérisée : reprenez-la.");
            fichier = octets;
            if (nom.Length == 0) nom = r.GetString(0).Trim();
        }
        return new Lu(fichier, nom, null);
    }

    /// <summary>Parmi <paramref name="guids"/>, ceux dont la GED de la base V3 porte le fichier (sans le lire).</summary>
    public static async Task<HashSet<Guid>> EnGedAsync(SqlConnection baseGreffe, IEnumerable<Guid> guids, CancellationToken ct)
    {
        var demandes = guids.Distinct().ToList();
        var trouves = new HashSet<Guid>();
        if (demandes.Count == 0) return trouves;
        await using (var t = new SqlCommand("SELECT COL_LENGTH('v2.GED_RIG', 'GDRG_GUID_VIDIGED')", baseGreffe))
            if (await t.ExecuteScalarAsync(ct) is null or DBNull) return trouves;
        foreach (var paquet in demandes.Chunk(1000))
        {
            await using var cmd = new SqlCommand($"""
                SELECT DISTINCT TRY_CONVERT(uniqueidentifier, GDRG_GUID_VIDIGED) FROM v2.GED_RIG
                WHERE GDRG_GUID_VIDIGED IN ({string.Join(", ", paquet.Select((_, i) => "@g" + i))})
                  AND (GDRG_FICHIER IS NOT NULL OR GDRG_FICHIER_PDF IS NOT NULL)
                """, baseGreffe);
            for (var i = 0; i < paquet.Length; i++)
                cmd.Parameters.Add(new SqlParameter("@g" + i, System.Data.SqlDbType.UniqueIdentifier) { Value = paquet[i] });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) if (!r.IsDBNull(0)) trouves.Add(r.GetGuid(0));
        }
        return trouves;
    }

    /// <summary>Le fichier de la piece <paramref name="guid"/> pour la visionneuse (route RoutesEcransGeneres.DocumentNumerisee) : null si
    /// la GED de la base V3 ne l'a pas ; un motif si sa copie est illisible.</summary>
    internal static async Task<DocumentEdition?> DocumentAsync(SqlConnection baseGreffe, Guid guid, CancellationToken ct)
    {
        var lu = await LireAsync(baseGreffe, null, guid, ct);
        if (lu.Absent) return null;
        var nom = lu.Nom.Length > 0 ? Path.GetFileName(lu.Nom) : $"{guid:D}.pdf";
        return lu.Fichier is { } octets ? new DocumentEdition(nom, FichierGed.Type(octets), octets) : new DocumentEdition(nom, null, null, lu.Motif);
    }

    /// <summary>
    /// Les pieces des lectures de dossier (LecturePiecesDossier, LectureDossierJudiciaire) que RIG v2 a numerisees (<see
    /// cref="EtatDocument.VidiGed"/>, leur GUID dans <see cref="DocumentLu.Numerisee"/>) : celles dont la GED de la base V3 porte le fichier
    /// passent <see cref="EtatDocument.Base"/> et s'ouvrent par leur GUID (une edition, par son id : EditionsV2.DocumentAsync) ; les autres
    /// restent nommees comme non reprises, sans id d'edition : <see cref="DocumentLu.Edition"/> n'existe que pour un fichier en base
    /// (tests/EcransMainBaseCheck/PiecesDossier.cs, « seul un document dont le fichier est dans la base s'ouvre par son identifiant »).
    /// </summary>
    public static async Task<ElementLu[]> ResoudreAsync(SqlConnection baseGreffe, ElementLu[] elements, CancellationToken ct)
    {
        static IEnumerable<ElementLu> Tous(IEnumerable<ElementLu> e) => e.SelectMany(x => Tous(x.Elements).Prepend(x));
        var guids = Tous(elements).Select(e => e.Document).Where(d => d is { Etat: EtatDocument.VidiGed, Numerisee: not null })
                                  .Select(d => d!.Numerisee!.Value).ToList();
        if (guids.Count == 0) return elements;
        var enGed = await EnGedAsync(baseGreffe, guids, ct);
        ElementLu Changer(ElementLu e) => e with
        {
            Document = e.Document is { Etat: EtatDocument.VidiGed, Numerisee: { } g } d
                ? enGed.Contains(g) ? d with { Etat = EtatDocument.Base } : d with { Edition = null }
                : e.Document,
            Elements = [.. e.Elements.Select(Changer)],
        };
        return [.. elements.Select(Changer)];
    }
}
