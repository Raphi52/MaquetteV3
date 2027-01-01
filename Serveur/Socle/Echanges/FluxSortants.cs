using System.Data;
using System.Text;
using Microsoft.Data.SqlClient;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES FLUX ET LES FICHIERS SORTANTS (EDI-001, lot 3 du plan-72560f4a, 19/12/2026).
//
// La V2 : chaque echange avec un partenaire (Banque de France, INPI, BODACC...) passe par deux etapes de l'automate EDI
// (Edi\Exe\EdiAutomate), deux taches planifiees Windows :
//   - EXTRAIRE (EdiSortantExtraireRig) : une ligne de la base du greffe devient un FLUX_SORTANT de la base EDI ;
//   - CONSTRUIRE (EdiSortantConstruireFichier) : les flux de TOUS les greffes actifs sont reunis en un FICHIER_SORTANT,
//     qu'une troisieme etape (EdiSortantEnvoyerFichier) envoie par CFT.
// La V3 : les deux tables vivent dans la base commune (edi.FluxSortant, edi.FichierSortant), ce fichier en tient les
// ecritures communes a tous les echanges ; chaque echange (AvisRcsBanqueDeFrance.cs...) dit quoi extraire et comment
// ecrire son fichier. Le fichier construit est depose dans le dossier de sortie (Echanges:DossierSortie) ; le remettre au transport du
// partenaire est TransportFichiers.cs, eteint par defaut.
// ============================================================

/// <summary>Les etats d'un flux sortant, ceux de la V2 (Edi\DLL\EdiTools\FluxSortant.cs:349, FluxSortantEtat).</summary>
public static class EtatsFluxSortant
{
    public const int Extrait = 1;            // ExtractionSucces
    public const int DansFichier = 2;        // IntegrationSucces
    public const int ErreurExtraction = 6;   // ExtractionErreur
    public const int ErreurIntegration = 7;  // IntegrationErreur
}

/// <summary>Les etats d'un fichier sortant, ceux de la V2 (Edi\DLL\EdiTools\FichierSortant.cs:196, FichierSortantEtat).</summary>
public static class EtatsFichierSortant
{
    public const int Construit = 1;           // ConstructionSucces
    // EdiTools/EdiSortant.cs:469, 535-545. Une remise locale n'est pas un succes CFT.
    public const int Depose = 2;              // EnvoiSucces
    public const int EnvoiCftSucces = 3;
    public const int ErreurConstruction = 6;  // ConstructionErreur
    public const int EnvoiCftErreur = 8;
}

/// <summary>Retour du transport de confiance (EdiTools/EdiSortant.ResultatEnvoi). Le nom
/// ne contient que quatre chiffres du numero. Exiger aussi l'identite et l'empreinte du ZIP transmis.</summary>
public sealed record ResultatEnvoiCft(int IdFichier, string CodeEdi, string Nom, string Sha256, string InfosEnvoi,
                                      string IdEnvoi, bool Resultat, DateTime RecuLe);

/// <summary>Lecture seule du resultat authentifie par l'adaptateur CFT. Aucun adaptateur par defaut.
/// Une absence de retour n'est ni un succes ni une demande de reexpedition.</summary>
public interface ILecteurResultatsCft
{
    Task<ResultatEnvoiCft?> LireAsync(int idFichier, CancellationToken ct);
}

/// <summary>Un flux a reunir dans le prochain fichier : son greffe, la ligne du greffe et ses octets.</summary>
public sealed record FluxAReunir(int Id, string CodeGreffe, int? RigId, byte[] Flux);

public static class FluxSortants
{
    static FluxSortants() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>
    /// L'encodage des flux et des fichiers : Windows-1252. La V2 ecrit avec Encoding.Default (.NET Framework sur un Windows
    /// francais = page 1252 ; EdiBanqueFranceAvisRCSEdiSortant.cs:86 et :167) ; en .NET 10, Encoding.Default est UTF-8 :
    /// il faut nommer la page. 230 613 avis RCS de RIG_DEV sur 271 546 ont un caractere hors ASCII (lu le 19/12/2026).
    /// </summary>
    public static Encoding Ansi { get; } = Encoding.GetEncoding(1252);

    /// <summary>
    /// Ecrit le flux d'une ligne du greffe, comme FluxSortant.CreateFluxSortant puis Sauve de la V2 (FluxSortant.cs:44-63) : un
    /// flux deja la pour la meme ligne, pas encore dans un fichier et pas « dans un fichier » (un essai precedent en erreur) est
    /// REPRIS -- meme identifiant, date de creation remise a maintenant -- au lieu d'en creer un second. <paramref name="flux"/>
    /// et <paramref name="reference"/> null laissent ceux du flux repris (la V2 ne les touche pas sur ce chemin). Rend l'identifiant.
    /// </summary>
    public static async Task<int> EcrireAsync(SqlConnection commune, SqlTransaction tx, string codeEdi, string greffe, int rigId, int etat,
                                              byte[]? flux, string type, string? reference, string? erreur, DateTime creeLe,
                                              CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            DECLARE @id int = (SELECT TOP (1) Id FROM edi.FluxSortant WITH (UPDLOCK, HOLDLOCK)
                               WHERE CodeEdi = @edi AND RigId = @rig AND CodeGreffe = @g AND IdFichier IS NULL AND Etat <> @dansFichier
                               ORDER BY Id);
            IF @id IS NULL
            BEGIN
                INSERT INTO edi.FluxSortant (CodeEdi, CodeGreffe, Etat, Flux, Type, RigId, Reference, CreeLe, Erreur)
                VALUES (@edi, @g, @etat, @flux, @type, @rig, @ref, @le, @err);
                SET @id = CONVERT(int, SCOPE_IDENTITY());
            END
            ELSE
                UPDATE edi.FluxSortant
                SET Etat = @etat, Type = @type, CreeLe = @le, Erreur = @err,
                    Flux = CASE WHEN @flux IS NULL THEN Flux ELSE @flux END,
                    Reference = CASE WHEN @ref IS NULL THEN Reference ELSE @ref END
                WHERE Id = @id;
            SELECT @id;
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = codeEdi });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.NVarChar, 20) { Value = greffe });
        cmd.Parameters.Add(new SqlParameter("@rig", SqlDbType.Int) { Value = rigId });
        cmd.Parameters.Add(new SqlParameter("@etat", SqlDbType.Int) { Value = etat });
        cmd.Parameters.Add(new SqlParameter("@dansFichier", SqlDbType.Int) { Value = EtatsFluxSortant.DansFichier });
        cmd.Parameters.Add(new SqlParameter("@flux", SqlDbType.VarBinary, -1) { Value = (object?)flux ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@type", SqlDbType.NVarChar, 3) { Value = type });
        cmd.Parameters.Add(new SqlParameter("@ref", SqlDbType.NVarChar, 1024) { Value = (object?)reference ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@err", SqlDbType.NVarChar, -1) { Value = (object?)erreur ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime2) { Value = creeLe });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>Le dernier envoi de cette ligne du greffe porte deja CE contenu, et le partenaire ne l'a pas refuse : apres une coupure entre les deux bases, il ne se prepare pas une seconde fois.</summary>
    public static async Task<bool> DejaPrepareAsync(SqlConnection commune, SqlTransaction tx, string codeEdi, string greffe, int rigId, byte[] flux, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            SELECT COUNT(*) FROM (SELECT TOP (1) f.Flux, s.Etat FROM edi.FluxSortant f WITH (UPDLOCK, HOLDLOCK) JOIN edi.FichierSortant s ON s.Id = f.IdFichier
                                  WHERE f.CodeEdi = @edi AND f.CodeGreffe = @g AND f.RigId = @rig ORDER BY f.Id DESC) x
            WHERE x.Etat <> @refuse AND x.Flux = @x;
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.VarChar, 20) { Value = codeEdi });
        cmd.Parameters.Add(new SqlParameter("@g", SqlDbType.VarChar, 20) { Value = greffe });
        cmd.Parameters.Add(new SqlParameter("@rig", SqlDbType.Int) { Value = rigId });
        cmd.Parameters.Add(new SqlParameter("@refuse", SqlDbType.Int) { Value = EtatsFichierSortant.EnvoiCftErreur });
        cmd.Parameters.Add(new SqlParameter("@x", SqlDbType.VarBinary, -1) { Value = flux });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) > 0;
    }

    /// <summary>
    /// Les flux extraits a reunir, dans l'ordre du fichier : EdiSortant.FluxAConcatener() de la V2 (EdiTools\EdiSortant.cs:576-607),
    /// greffes actifs seulement, tries par greffe puis date de creation (l'identifiant departage deux flux de la meme date, a
    /// 3 ms pres comme la colonne datetime de la V2).
    /// </summary>
    public static async Task<IReadOnlyList<FluxAReunir>> AReunirAsync(SqlConnection commune, SqlTransaction? tx, string codeEdi,
                                                                      IReadOnlyCollection<string> greffes, CancellationToken ct)
    {
        var lus = new List<FluxAReunir>();
        if (greffes.Count == 0) return lus;
        // Le releve est fige avant l'installation de BodaccSource. Surtout pas de jointure
        // interne sur la source : sa disparition sur un flux recent doit faire echouer le lot.
        var bodacc = AnnoncesBodacc.EstUnEnvoi(codeEdi);
        const string controle = """
            , CASE WHEN s.IdFlux IS NOT NULL AND h.IdFlux IS NULL AND s.IdFichier IS NULL AND f.IdFichier IS NULL
                   AND s.CodeEdi = f.CodeEdi AND s.CodeGreffe = f.CodeGreffe AND s.RigId = f.RigId
                   AND s.EmpreinteFlux = HASHBYTES('SHA2_256', f.Flux) THEN 1 ELSE 0 END
            """;
        const string liens = """
            LEFT JOIN edi.BodaccEnAttenteDeReprise h ON h.IdFlux = f.Id
            LEFT JOIN edi.BodaccSource s ON s.IdFlux = f.Id
            """;
        await using var cmd = new SqlCommand($"""
            SELECT f.Id, f.CodeGreffe, f.RigId, f.Flux {(bodacc && tx is not null ? controle : "")}
            FROM edi.FluxSortant AS f
            {(bodacc ? liens : "")}
            WHERE f.CodeEdi = @edi AND f.Etat = @extrait
              {(bodacc ? "AND (h.IdFlux IS NULL OR s.IdFlux IS NOT NULL)" : "")}
              AND f.CodeGreffe IN (SELECT value FROM STRING_SPLIT(@greffes, ','))
            ORDER BY f.CodeGreffe, f.CreeLe, f.Id;
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = codeEdi });
        cmd.Parameters.Add(new SqlParameter("@extrait", SqlDbType.Int) { Value = EtatsFluxSortant.Extrait });
        cmd.Parameters.Add(new SqlParameter("@greffes", SqlDbType.NVarChar, -1) { Value = string.Join(',', greffes) });
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            // La planification (sans transaction) doit programmer la construction pour
            // que le refus soit journalise. Controler meme un XML illisible avant integration.
            if (bodacc && tx is not null && r.GetInt32(4) != 1)
                throw new InvalidDataException($"Flux BODACC manquant ou modifie depuis son extraction (flux {r.GetInt32(0)}).");
            lus.Add(new FluxAReunir(r.GetInt32(0), r.GetString(1), r.IsDBNull(2) ? null : r.GetInt32(2), r.IsDBNull(3) ? [] : (byte[])r[3]));
        }
        return lus;
    }

    /// <summary>
    /// Le fichier a construire est inscrit AVANT d'etre ecrit, pour que son identifiant fasse son nom : FichierSortant.Create-
    /// FichierSortant puis Sauve(null) de la V2 (FichierSortant.cs:51-57 ; EdiBanqueFranceAvisRCSEdiSortant.cs:155-163). Rend l'identifiant.
    /// </summary>
    public static async Task<int> InscrireFichierAsync(SqlConnection commune, SqlTransaction tx, string codeEdi, string type, string? idfCft,
                                                       DateTime creeLe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            INSERT INTO edi.FichierSortant (CodeEdi, Etat, Type, CreeLe, IdfCft) VALUES (@edi, @etat, @type, @le, @idf);
            SELECT CONVERT(int, SCOPE_IDENTITY());
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = codeEdi });
        cmd.Parameters.Add(new SqlParameter("@etat", SqlDbType.Int) { Value = EtatsFichierSortant.Construit });
        cmd.Parameters.Add(new SqlParameter("@type", SqlDbType.NVarChar, 3) { Value = type });
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime2) { Value = creeLe });
        cmd.Parameters.Add(new SqlParameter("@idf", SqlDbType.NVarChar, 128) { Value = (object?)idfCft ?? DBNull.Value });
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
    }

    /// <summary>Le fichier est ecrit : son nom, ses octets et ou il est depose ; ses flux passent « dans un fichier » (sauf ceux en
    /// erreur d'integration), avec sa date de generation (EdiBanqueFranceAvisRCSEdiSortant.cs:217-234).</summary>
    public static async Task FinirFichierAsync(SqlConnection commune, SqlTransaction tx, int idFichier, string nom, byte[] contenu, string? chemin,
                                               IReadOnlyCollection<int> flux, DateTime genereLe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("""
            UPDATE edi.FichierSortant SET Nom = @nom, Contenu = @contenu, Chemin = @chemin WHERE Id = @id;
            UPDATE edi.FluxSortant SET Etat = @dansFichier, IdFichier = @id, FichierLe = @le
            WHERE Id IN (SELECT CONVERT(int, value) FROM STRING_SPLIT(@flux, ',')) AND Etat <> @erreur;
            """, commune, tx);
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idFichier });
        cmd.Parameters.Add(new SqlParameter("@nom", SqlDbType.NVarChar, 128) { Value = nom });
        cmd.Parameters.Add(new SqlParameter("@contenu", SqlDbType.VarBinary, -1) { Value = contenu });
        cmd.Parameters.Add(new SqlParameter("@chemin", SqlDbType.NVarChar, 400) { Value = (object?)chemin ?? DBNull.Value });
        cmd.Parameters.Add(new SqlParameter("@dansFichier", SqlDbType.Int) { Value = EtatsFluxSortant.DansFichier });
        cmd.Parameters.Add(new SqlParameter("@erreur", SqlDbType.Int) { Value = EtatsFluxSortant.ErreurIntegration });
        cmd.Parameters.Add(new SqlParameter("@flux", SqlDbType.NVarChar, -1) { Value = string.Join(',', flux) });
        // datetime et non datetime2, bien que FichierLe soit en datetime2(3) (EDI-900_regles-modele) : la MEME date de generation
        // est ecrite dans les avis encore en V2 (v2.EDI_BDF_RCS.DBDRC_DATE_ENVOI, datetime, AvisRcsBanqueDeFrance). Arrondie une
        // seule fois au 1/300 s, elle se relit egale des deux cotes ; en datetime2, la milliseconde du flux et le 1/300 s de
        // l'avis different (EchangesCheck, « V3 = V2 »). A passer en DateTime2 quand les avis quittent v2 (lot 8).
        cmd.Parameters.Add(new SqlParameter("@le", SqlDbType.DateTime) { Value = genereLe });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Un flux hors format quitte la file en erreur d'intégration : il ne part pas, et n'est pas repris à chaque construction.</summary>
    public static async Task EcarterAsync(SqlConnection commune, SqlTransaction tx, int idFlux, string erreur, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("UPDATE edi.FluxSortant SET Etat = @etat, Erreur = @err WHERE Id = @id;", commune, tx);
        cmd.Parameters.Add(new SqlParameter("@etat", SqlDbType.Int) { Value = EtatsFluxSortant.ErreurIntegration });
        cmd.Parameters.Add(new SqlParameter("@err", SqlDbType.NVarChar, -1) { Value = erreur });
        cmd.Parameters.Add(new SqlParameter("@id", SqlDbType.Int) { Value = idFlux });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Au jour J, la numerotation des fichiers continue celle de la base EDI de la V2 (FICSOR_ID_FICSOR : 13 405 718 dans
    /// EDI_GREFFE_2025 le 19/12/2026) : le prochain fichier porte <paramref name="dernierV2"/> + 1, jamais un numero deja envoye.
    /// Sans effet si la V3 est deja plus loin. <paramref name="dernierFluxV2"/> (FLUSOR_ID_FLUSOR) : de meme pour les flux ; Infogreffe reconnait chaque envoi a ce numero
    /// (identifiantCentralisation, 181 853 856 le 17/02/2026) et refuserait, ou confondrait, un numero deja vu (lot 26 du plan-9ec7f16d).
    /// </summary>
    public static async Task ReprendreNumerotationAsync(SqlConnection commune, int dernierV2, CancellationToken ct, int dernierFluxV2 = 0)
    {
        await ReprendreAsync(commune, "edi.FichierSortant", dernierV2, ct);
        await ReprendreAsync(commune, "edi.FluxSortant", dernierFluxV2, ct);
    }

    private static async Task ReprendreAsync(SqlConnection commune, string table, int dernierV2, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(dernierV2);
        // DBCC CHECKIDENT (RESEED, n) : le prochain identifiant est n + 1, sauf sur une table ou aucune ligne n'a jamais ete
        // ecrite (last_value NULL) : c'est alors n lui-meme (learn.microsoft.com, DBCC CHECKIDENT, « Remarks »).
        await using var cmd = new SqlCommand($"""
            DECLARE @dernier bigint = CONVERT(bigint, (SELECT last_value FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'{table}')));
            IF ISNULL(@dernier, 0) < @v2 AND ISNULL((SELECT MAX(Id) FROM {table}), 0) < @v2
            BEGIN
                DECLARE @graine int = CASE WHEN @dernier IS NULL THEN @v2 + 1 ELSE @v2 END;
                DBCC CHECKIDENT ('{table}', RESEED, @graine) WITH NO_INFOMSGS;
            END
            """, commune);
        cmd.Parameters.Add(new SqlParameter("@v2", SqlDbType.Int) { Value = dernierV2 });
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>« Formate la chaine en la completant par des blancs jusqu'a la longueur, tronquee si elle depasse » :
    /// EdiBanqueFrance.FormatAlphanumerique de la V2 (EdiBanqueFrance\EdiBanqueFrance.cs:18-24), a l'identique.</summary>
    public static string Alphanumerique(string chaine, int longueur)
        => (chaine.Length > longueur ? chaine[..longueur] : chaine).PadRight(longueur);

    /// <summary>« Complete le nombre par des 0 devant ; tronque s'il depasse » : EdiBanqueFrance.FormatNumerique (EdiBanqueFrance.cs:34-40).</summary>
    public static string Numerique(string nombre, int longueur)
        => nombre.Length > longueur ? nombre[..longueur] : nombre.Trim().PadLeft(longueur, '0');
}
