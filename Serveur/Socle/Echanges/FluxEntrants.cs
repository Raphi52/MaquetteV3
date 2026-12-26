using System.Data;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES FICHIERS ET LES FLUX ENTRANTS (EDI-068, lot 8 du plan-e9308773, 19/12/2026).
//
// La V2 : chaque echange recu (comptes annuels de l'INPI, reponses du controle des pieces...) passe par deux etapes de l'automate
// EDI (Edi\Exe\EdiAutomate, taches planifiees Windows) :
//   - TRAITER (EdiEntrantTraiterFichier) : un FICHIER_ENTRANT recu est decoupe en FLUX_ENTRANT (un par greffe et par objet recu),
//     avec leurs PIECE_JOINTE_ENTRANT ;
//   - INTEGRER (EdiEntrantIntegrerRig) : chaque flux « extrait » de chaque greffe actif est ecrit dans la base du greffe, et le flux
//     note ce qui a ete fait (etat, ligne du greffe, reference) ou l'erreur.
// La V3 : les trois tables vivent dans la base commune (edi.FichierEntrant, edi.FluxEntrant, edi.PieceJointeEntrant), ce fichier en
// tient les ecritures communes a tous les echanges recus ; chaque echange (DematComptesAnnuels.cs, DematControlePieces.cs...) dit
// comment decouper et quoi ecrire dans le greffe. La V3 ne VA PAS CHERCHER les fichiers chez le partenaire : ils sont pris dans un
// dossier de reception (Echanges:Demat:DossierReception). Un echange qui relit une table du partenaire au lieu de recevoir un fichier
// (retours La Poste, LrarRetours.cs) inscrit ses flux sans fichier (InscrireFluxAsync) et retrouve ceux deja pris (RigIdsInscritsAsync).
// ============================================================

/// <summary>Les etats d'un fichier entrant, ceux de la V2 (Edi\DLL\EdiTools\FichierEntrant.cs:236, FichierEntrantEtat).</summary>
public static class EtatsFichierEntrant
{
    public const int Annule = 0, Recu = 1, Traite = 2, ErreurReception = 6, ErreurTraitement = 7;
}

/// <summary>Les etats d'un flux entrant, ceux de la V2 (Edi\DLL\EdiTools\FluxEntrant.cs:349, FluxEntrantEtat).</summary>
public static class EtatsFluxEntrant
{
    public const int Annule = 0, Extrait = 1, Integre = 2, ErreurIntegration = 7;
}

/// <summary>Une piece d'un flux recu.</summary>
public sealed record PieceEntrante(int Id, string Nom, string Type, string? Reference, byte[] Contenu);

/// <summary>Un flux a integrer : son greffe, sa reference, ses octets et ses pieces, dans l'ordre ou elles ont ete recues.</summary>
public sealed record FluxEntrantAIntegrer(int Id, string CodeEdi, string CodeGreffe, int? RigId, string? Reference, byte[]? Flux, IReadOnlyList<PieceEntrante> Pieces)
{
    /// <summary>FLUENT_DATE_CREATION : la meme a chaque passage, meme si le flux attend.</summary>
    public DateTime CreeLe { get; init; }

    /// <summary>La piece de ce nom (FluxEntrant.GetPieceJointe de la V2 : par nom), null sinon.</summary>
    public PieceEntrante? Piece(string nom) => Pieces.FirstOrDefault(p => string.Equals(p.Nom, nom, StringComparison.OrdinalIgnoreCase));
}

public static class FluxEntrants
{
    /// <summary>FLUENT_REFERENCE.VerifieLongueurMax(true) : la reference est coupee a la taille de la colonne.</summary>
    public const int LongueurReference = 1024;

    /// <summary>Inscrit un fichier recu (FichierEntrant.CreateFichierEntrant puis Sauve de la V2) a l'etat <paramref name="etat"/> ; rend son id.</summary>
    public static async Task<int> InscrireFichierAsync(SqlConnection commune, SqlTransaction tx, string codeEdi, string nom, string type, byte[] contenu,
                                                       int etat, DateTime creeLe, string? origine, string? idfCft, string? idtCft, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            INSERT INTO edi.FichierEntrant (CodeEdi, Etat, Nom, Type, Contenu, CreeLe, Origine, IdfCft, IdtCft)
            VALUES (@edi, @etat, @nom, @type, @contenu, @le, @origine, @idf, @idt);
            SELECT CONVERT(int, SCOPE_IDENTITY());
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = codeEdi });
        cmd.Parameters.Add(new SqlParameter("@etat", SqlDbType.Int) { Value = etat });
        cmd.Parameters.Add(new SqlParameter("@nom", SqlDbType.NVarChar, 128) { Value = Couper(nom, 128) });
        cmd.Parameters.Add(new SqlParameter("@type", SqlDbType.NVarChar, 3) { Value = type });
        cmd.Parameters.Add(new SqlParameter("@contenu", SqlDbType.VarBinary, -1) { Value = contenu });
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime2) { Value = creeLe });
        cmd.Parameters.Add(new SqlParameter("@origine", SqlDbType.NVarChar, 400) { Value = (object?)origine ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@idf", SqlDbType.NVarChar, 128) { Value = (object?)Couper(idfCft, 128) ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@idt", SqlDbType.NVarChar, 128) { Value = (object?)Couper(idtCft, 128) ?? DBNull.Value });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    /// <summary>Le traitement du fichier est fini : son etat, son erreur (null = aucune), la date ; et son XML technique s'il en a un.</summary>
    public static async Task FinirFichierAsync(SqlConnection commune, SqlTransaction tx, int idFichier, int etat, string? erreur, DateTime traiteLe,
                                               byte[]? xmlt, string? nomXmlt, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            UPDATE edi.FichierEntrant SET Etat = @etat, Erreur = @err, TraiteLe = @le,
                   Xmlt = CASE WHEN @xmlt IS NULL THEN Xmlt ELSE @xmlt END, NomXmlt = CASE WHEN @nomXmlt IS NULL THEN NomXmlt ELSE @nomXmlt END
            WHERE Id = @id;
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idFichier });
        cmd.Parameters.Add(new SqlParameter("@etat", SqlDbType.Int) { Value = etat });
        cmd.Parameters.Add(new SqlParameter("@err", SqlDbType.NVarChar, -1) { Value = (object?)erreur ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime2) { Value = traiteLe });
        cmd.Parameters.Add(new SqlParameter("@xmlt", SqlDbType.VarBinary, -1) { Value = (object?)xmlt ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@nomXmlt", SqlDbType.NVarChar, 128) { Value = (object?)nomXmlt ?? DBNull.Value });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Ajoute un flux au fichier (FichierEntrant.AddFluxEntrant puis Sauve : etat « extrait », date de creation) ; rend son id.</summary>
    public static async Task<int> AjouterFluxAsync(SqlConnection commune, SqlTransaction tx, int idFichier, string codeEdi, string greffe, string type,
                                                   byte[]? flux, int? rigId, string? reference, DateTime creeLe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            INSERT INTO edi.FluxEntrant (CodeEdi, CodeGreffe, Etat, Flux, Type, RigId, Reference, IdFichier, CreeLe)
            VALUES (@edi, @g, @etat, @flux, @type, @rig, @ref, @fichier, @le);
            SELECT CONVERT(int, SCOPE_IDENTITY());
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = codeEdi });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.NVarChar, 20) { Value = greffe });
        cmd.Parameters.Add(new SqlParameter("@etat", SqlDbType.Int) { Value = EtatsFluxEntrant.Extrait });
        cmd.Parameters.Add(new SqlParameter("@flux", SqlDbType.VarBinary, -1) { Value = (object?)flux ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@type", SqlDbType.NVarChar, 3) { Value = type });
        cmd.Parameters.Add(new SqlParameter("@rig", SqlDbType.Int) { Value = (object?)rigId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@ref", SqlDbType.NVarChar, LongueurReference) { Value = (object?)Couper(reference, LongueurReference) ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@fichier", SqlDbType.Int) { Value = idFichier });
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime2) { Value = creeLe });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    /// <summary>Ajoute une piece a un flux (FluxEntrant.AddPieceJointe puis PIJOEN_PIECE_JOINTESetFile de la V2).</summary>
    public static async Task AjouterPieceAsync(SqlConnection commune, SqlTransaction tx, int idFlux, string nom, string type, string? reference,
                                               byte[] contenu, DateTime creeLe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            INSERT INTO edi.PieceJointeEntrant (IdFlux, Nom, Type, Reference, Contenu, CreeLe) VALUES (@flux, @nom, @type, @ref, @contenu, @le);
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@flux", SqlDbType.Int) { Value = idFlux });
        cmd.Parameters.Add(new SqlParameter("@nom", SqlDbType.NVarChar, 128) { Value = Couper(nom, 128) });
        cmd.Parameters.Add(new SqlParameter("@type", SqlDbType.NVarChar, 3) { Value = type });
        cmd.Parameters.Add(new SqlParameter("@ref", SqlDbType.NVarChar, 128) { Value = (object?)Couper(reference, 128) ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@contenu", SqlDbType.VarBinary, -1) { Value = contenu });
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime2) { Value = creeLe });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Change l'etat, la reference ou l'erreur d'un flux pendant le traitement du fichier (null = inchange).</summary>
    public static async Task ModifierFluxAsync(SqlConnection commune, SqlTransaction? tx, int idFlux, int? etat, string? reference, string? erreur,
                                               CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            UPDATE edi.FluxEntrant SET Etat = ISNULL(@etat, Etat), Reference = ISNULL(@ref, Reference), Erreur = ISNULL(@err, Erreur) WHERE Id = @id;
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idFlux });
        cmd.Parameters.Add(new SqlParameter("@etat", SqlDbType.Int) { Value = (object?)etat ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@ref", SqlDbType.NVarChar, LongueurReference) { Value = (object?)Couper(reference, LongueurReference) ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@err", SqlDbType.NVarChar, -1) { Value = (object?)erreur ?? DBNull.Value });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Les flux a integrer d'un greffe : EdiEntrant.FluxAIntegrer de la V2 (EdiTools\EdiEntrant.cs:906-925) -- ceux de cet EDI,
    /// « extraits », de ce greffe, par date de creation (l'identifiant departage deux flux de la meme date) -- avec leurs pieces.
    /// </summary>
    public static async Task<IReadOnlyList<FluxEntrantAIntegrer>> AIntegrerAsync(SqlConnection commune, string codeEdi, string greffe, CancellationToken ct)
    {
        var flux = new List<(int Id, int? RigId, string? Reference, byte[]? Flux, DateTime CreeLe)>();
        await using (var cmd = new SqlCommand("""
            SELECT Id, RigId, Reference, Flux, CreeLe FROM edi.FluxEntrant WHERE CodeEdi = @edi AND Etat = @extrait AND CodeGreffe = @g ORDER BY CreeLe, Id;
            """, commune))
        {
            cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = codeEdi });
            cmd.Parameters.Add(new SqlParameter("@extrait", SqlDbType.Int) { Value = EtatsFluxEntrant.Extrait });
            cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.NVarChar, 20) { Value = greffe });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                flux.Add((r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.IsDBNull(2) ? null : r.GetString(2), r.IsDBNull(3) ? null : (byte[])r[3], r.GetDateTime(4)));
        }
        var lus = new List<FluxEntrantAIntegrer>();
        foreach (var (id, rigId, reference, octets, creeLe) in flux)
        {
            var pieces = new List<PieceEntrante>();
            await using var cmd = new SqlCommand("SELECT Id, Nom, Type, Reference, Contenu FROM edi.PieceJointeEntrant WHERE IdFlux = @id ORDER BY Id;", commune);
            cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = id });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                pieces.Add(new PieceEntrante(r.GetInt32(0), r.IsDBNull(1) ? "" : r.GetString(1), r.IsDBNull(2) ? "" : r.GetString(2),
                    r.IsDBNull(3) ? null : r.GetString(3), r.IsDBNull(4) ? [] : (byte[])r[4]));
            lus.Add(new FluxEntrantAIntegrer(id, codeEdi, greffe, rigId, reference, octets, pieces) { CreeLe = creeLe });
        }
        return lus;
    }

    /// <summary>Y a-t-il des flux a integrer pour ce greffe et cet EDI ? (la tache de nuit ne depose rien sinon).</summary>
    public static async Task<bool> FluxAIntegrerAsync(SqlConnection commune, string codeEdi, string greffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT CASE WHEN EXISTS (SELECT 1 FROM edi.FluxEntrant WHERE CodeEdi = @edi AND Etat = @extrait AND CodeGreffe = @g) THEN 1 ELSE 0 END;
            """, commune);
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = codeEdi });
        cmd.Parameters.Add(new SqlParameter("@extrait", SqlDbType.Int) { Value = EtatsFluxEntrant.Extrait });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.NVarChar, 20) { Value = greffe });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1;
    }

    /// <summary>
    /// L'integration d'un flux est finie (FluxEntrant.Sauve apres IntegrerRig de la V2) : son etat, la ligne du greffe, sa reference
    /// (coupee a 1 024), son erreur (null = effacee, comme FLUENT_ERREUR.isNull = true) et la date d'integration (FLUENT_DATE_RIG).
    /// </summary>
    public static async Task FinirFluxAsync(SqlConnection commune, int idFlux, int etat, int? rigId, string? reference, string? erreur, DateTime integreLe,
                                            CancellationToken ct, SqlTransaction? tx = null)
    {
        await using var cmd = new SqlCommand("""
            UPDATE edi.FluxEntrant SET Etat = @etat, RigId = ISNULL(@rig, RigId), Reference = @ref, Erreur = @err, IntegreLe = @le WHERE Id = @id;
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idFlux });
        cmd.Parameters.Add(new SqlParameter("@etat", SqlDbType.Int) { Value = etat });
        cmd.Parameters.Add(new SqlParameter("@rig", SqlDbType.Int) { Value = (object?)rigId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@ref", SqlDbType.NVarChar, LongueurReference) { Value = (object?)Couper(reference, LongueurReference) ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@err", SqlDbType.NVarChar, -1) { Value = (object?)erreur ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime2) { Value = integreLe });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Inscrit un flux SANS fichier recu, a l'etat <paramref name="etat"/> avec son erreur (null = aucune) ; rend son id. C'est le flux d'un
    /// echange qui relit une table du partenaire au lieu de recevoir un fichier : le tri des retours La Poste de la V2
    /// (CmdPlieuseRetourLaPosteEdiSortant.cs:254-290, FluxEntrant.CreateFluxEntrant sans FICHIER_ENTRANT) l'ecrit « extrait », ou deja en
    /// erreur quand la lettre est introuvable.
    /// </summary>
    public static async Task<int> InscrireFluxAsync(SqlConnection commune, SqlTransaction? tx, string codeEdi, string greffe, string type, int etat,
                                                    byte[]? flux, int? rigId, string? reference, string? erreur, DateTime creeLe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            INSERT INTO edi.FluxEntrant (CodeEdi, CodeGreffe, Etat, Flux, Type, RigId, Reference, IdFichier, CreeLe, Erreur)
            VALUES (@edi, @g, @etat, @flux, @type, @rig, @ref, NULL, @le, @err);
            SELECT CONVERT(int, SCOPE_IDENTITY());
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = codeEdi });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.NVarChar, 20) { Value = greffe });
        cmd.Parameters.Add(new SqlParameter("@etat", SqlDbType.Int) { Value = etat });
        cmd.Parameters.Add(new SqlParameter("@flux", SqlDbType.VarBinary, -1) { Value = (object?)flux ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@type", SqlDbType.NVarChar, 3) { Value = type });
        cmd.Parameters.Add(new SqlParameter("@rig", SqlDbType.Int) { Value = (object?)rigId ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@ref", SqlDbType.NVarChar, LongueurReference) { Value = (object?)Couper(reference, LongueurReference) ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime2) { Value = creeLe });
        cmd.Parameters.Add(new SqlParameter("@err", SqlDbType.NVarChar, -1) { Value = (object?)erreur ?? DBNull.Value });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Les RigId de cet EDI deja inscrits entre <paramref name="premier"/> et <paramref name="dernier"/> (bornes comprises), tous greffes et
    /// tous etats : la memoire d'un echange qui relit une table du partenaire sans pouvoir y marquer ce qu'il a pris (retours La Poste :
    /// SVE_IS_NEW de COMMUN_RIG). Index IX_FluxEntrant_Statut (EDI-065).
    /// </summary>
    public static async Task<HashSet<int>> RigIdsInscritsAsync(SqlConnection commune, string codeEdi, int premier, int dernier, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT RigId FROM edi.FluxEntrant WHERE CodeEdi = @edi AND RigId BETWEEN @de AND @a;", commune);
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = codeEdi });
        cmd.Parameters.Add(new SqlParameter("@de", SqlDbType.Int) { Value = premier });
        cmd.Parameters.Add(new SqlParameter("@a", SqlDbType.Int) { Value = dernier });
        var inscrits = new HashSet<int>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) inscrits.Add(r.GetInt32(0));
        return inscrits;
    }

    internal static string? Couper(string? texte, int longueur) => texte is null || texte.Length <= longueur ? texte : texte[..longueur];
}

/// <summary>
/// ListeParametre de la V2 (Outils\AmiDLL\AmiSystem\ListeParametre.cs) : « cle=valeur;cle=valeur », dans l'ordre d'ajout ; une cle deja la
/// (sans tenir compte de la casse ni des accents, _ClefUpperKey :93) garde sa place et prend la nouvelle valeur (SetParametre :121-134).
/// La reference d'un flux entrant s'ecrit ainsi : la V3 l'ecrit et la relit comme la V2.
/// </summary>
public sealed class ParametresV2
{
    private readonly List<(string Cle, string Valeur)> parametres = [];

    public ParametresV2() { }

    /// <summary>Relit « p1=v1;p2=v2 » (SetParametre(string), :209-245 : un morceau sans « = » est ignore ici, la V2 n'en ecrit pas).</summary>
    public ParametresV2(string? texte)
    {
        foreach (var morceau in (texte ?? "").Split(';'))
        {
            var m = morceau.Trim();
            var egal = m.IndexOf('=');
            if (egal > 0) Fixer(m[..egal], m[(egal + 1)..]);
        }
    }

    public ParametresV2 Fixer(string cle, string? valeur)
    {
        var i = parametres.FindIndex(p => Cle(p.Cle) == Cle(cle));
        if (i >= 0) parametres[i] = (parametres[i].Cle, valeur ?? "");
        else parametres.Add((cle, valeur ?? ""));
        return this;
    }

    public string? Lire(string cle) => parametres.FirstOrDefault(p => Cle(p.Cle) == Cle(cle)).Valeur;

    public override string ToString() => string.Join(";", parametres.Select(p => p.Cle + "=" + p.Valeur));

    private static string Cle(string cle)
    {
        var sans = new StringBuilder();
        foreach (var c in cle.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sans.Append(c);
        return sans.ToString().ToUpperInvariant().Trim();
    }
}
