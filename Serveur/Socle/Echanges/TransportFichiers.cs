using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LE TRANSPORT DES FICHIERS VERS LES PARTENAIRES (lot 14 du plan-9ec7f16d, 23/12/2026). ÉTEINT PAR DÉFAUT.
//
// La V2 : EdiSortantEnvoyerFichier dépose chaque fichier construit dans le dossier que surveille le transport (EDI_SORTANT.EDISOR_REPERTOIRE_ENVOI, par exemple
// ...\RootTransfertCFT\Queue\BDF\SEND\FB29) ; CFT, ou le SFTP de Polynésie, l'envoie ; à la fin, sa procédure lance EdiResultatEnvoi.exe avec « NomFichier=...;
// CodeEdi=...;Infos=...;Id=...;Resultat=1 », qui note le fichier « envoyé » (3) ou « en erreur » (8). La V3 garde ce contrat, aux deux bouts :
//   1. LE DÉPÔT : le fichier construit d'un EDI réglé entre, d'un seul renommage, dans le dossier du partenaire ;
//   2. L'ACCUSÉ : la même procédure CFT écrit la MÊME ligne dans un fichier texte du dossier des accusés (au lieu de lancer l'exécutable) ; la V3 la lit.
//
// PAS DE DOUBLE ENVOI, MÊME APRÈS UNE PANNE. Le fichier est d'abord préparé dans « <dossier>.prets », voisin du dossier surveillé (même disque : le renommage est
// indivisible), puis sa ligne edi.Transport est écrite, puis il est renommé dans le dossier. À la reprise, la ligne sans date de dépôt dit qu'une coupure a eu
// lieu : le fichier est encore dans « .prets » -> il n'est pas parti, on le dépose ; il n'y est plus -> il est parti (le transport l'a peut-être déjà pris), on
// note le dépôt et on attend l'accusé. Jamais de second dépôt sans un accusé NÉGATIF du transport, et au plus Essais fois.
//
// Sans accusé au bout de DelaiAccuse, une erreur au journal, une fois par jour : un agent vérifie chez CFT. Aucun mot de passe ici : les droits sont ceux du
// compte Windows du service sur les dossiers. Le dépôt des annonces BODACC se confirme par AnnoncesBodacc.ConfirmerAsync, qui lit <see cref="LecteurAccusesTransport"/>.
// ============================================================

/// <summary>Où déposer les fichiers d'un EDI, et le partenaire à inscrire dessus.</summary>
public sealed record PartenaireTransport(string CodeEdi, string Dossier);

public sealed record ReglagesTransport(IReadOnlyList<PartenaireTransport> Partenaires, string? DossierAccuses, int Essais, TimeSpan DelaiAccuse, DateTime MiseEnService)
{
    public const string CleActif = "Echanges:Transport:Actif", CleDepots = "Echanges:Transport:Depots", CleAccuses = "Echanges:Transport:DossierAccuses",
                        CleEssais = "Echanges:Transport:Essais", CleDelai = "Echanges:Transport:DelaiAccuseHeures",
                        CleMiseEnService = "Echanges:Transport:MiseEnService";

    public bool Actif => Partenaires.Count > 0;

    /// <summary>Éteint sauf si <see cref="CleActif"/> vaut « 1 » ; allumé, il exige un dossier par EDI
    /// (« Echanges:Transport:Depots:BDF_RCS »), celui des accusés et le jour de mise en service.</summary>
    public static ReglagesTransport Depuis(IConfiguration c)
    {
        if (c[CleActif]?.Trim() != "1") return new([], null, 1, TimeSpan.FromHours(24), default);
        var partenaires = c.GetSection(CleDepots).GetChildren().Where(d => !string.IsNullOrWhiteSpace(d.Value))
            .Select(d => new PartenaireTransport(d.Key, Path.TrimEndingDirectorySeparator(d.Value!.Trim()))).ToList();
        if (partenaires.Count == 0) throw new InvalidOperationException($"{CleActif} = « 1 » : {CleDepots}:<code de l'échange> doit dire où déposer ses fichiers.");
        if (string.IsNullOrWhiteSpace(c[CleAccuses])) throw new InvalidOperationException($"{CleActif} = « 1 » : {CleAccuses} doit dire où le transport écrit ses accusés.");
        // Un fichier construit avant ce jour a pu être porté au partenaire à la main : le connecteur ne le prend jamais.
        if (!DateTime.TryParseExact(c[CleMiseEnService]?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var miseEnService))
            throw new InvalidOperationException($"{CleActif} = « 1 » : {CleMiseEnService} doit dire à partir de quel jour (aaaa-mm-jj) les fichiers construits partent.");
        int Entier(string cle, int defaut, int mini)
            => string.IsNullOrWhiteSpace(c[cle]) ? defaut : int.TryParse(c[cle], NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= mini ? n
               : throw new InvalidOperationException($"{cle} = « {c[cle]} » : un nombre entier d'au moins {mini} est attendu.");
        return new(partenaires, c[CleAccuses]!.Trim(), Entier(CleEssais, 1, 1), TimeSpan.FromHours(Entier(CleDelai, 24, 1)), miseEnService);
    }
}

public static class TransportFichiers
{
    public const string SuffixePrets = ".prets", DossierTraites = "Traités", DossierRejetes = "Rejetés";

    private sealed record ADeposer(int Id, string CodeEdi, string Nom, byte[] Contenu, bool Reserve, int Essai);

    /// <summary>
    /// Les fichiers d'un EDI à confier au transport : construits (1), ou déjà déposés dans le dossier de sortie local (2, les annonces BODACC), nommés, et pas
    /// encore confiés, à partir du jour de mise en service ; ceux dont le dépôt a été coupé ; ceux que le transport a refusés, tant qu'il reste des essais. @edis : les EDI réglés.
    /// </summary>
    private const string SqlADeposer = """
        FROM edi.FichierSortant AS f LEFT JOIN edi.Transport AS t ON t.IdFichier = f.Id
        WHERE f.CodeEdi IN (SELECT value FROM STRING_SPLIT(@edis, ',')) AND f.Nom IS NOT NULL AND f.Contenu IS NOT NULL
          AND ((t.IdFichier IS NULL AND f.Etat IN (1, 2) AND f.CreeLe >= @depuis) OR t.DeposeLe IS NULL AND t.IdFichier IS NOT NULL OR (t.EstReussi = 0 AND t.Essai < @essais))
          AND NOT EXISTS (SELECT 1 FROM edi.BodaccTransmission AS b WHERE b.IdFichier = f.Id AND b.DeposeLe IS NULL)
        """;

    private static SqlCommand Commande(SqlConnection cn, SqlTransaction? tx, string sql, ReglagesTransport r)
    {
        var cmd = new SqlCommand(sql, cn, tx);
        cmd.Parameters.AddWithValue("@edis", string.Join(',', r.Partenaires.Select(p => p.CodeEdi)));
        cmd.Parameters.AddWithValue("@essais", r.Essais);
        cmd.Parameters.Add(new SqlParameter("@depuis", SqlDbType.DateTime2) { Value = r.MiseEnService });
        return cmd;
    }

    public static async Task<bool> ADeposerAsync(SqlConnection cn, ReglagesTransport r, CancellationToken ct)
    {
        await using var cmd = Commande(cn, null, $"SELECT TOP (1) 1 {SqlADeposer};", r);
        return await cmd.ExecuteScalarAsync(ct) is not null;
    }

    /// <summary>Confie au transport chaque fichier en attente, dans l'ordre de leurs numéros ; un fichier en échec n'arrête pas les autres. Rend les noms déposés et les erreurs.</summary>
    public static async Task<(List<string> Deposes, List<string> Erreurs)> DeposerAsync(SqlConnection cn, ReglagesTransport r, Func<DateTime> maintenant, CancellationToken ct)
    {
        var (deposes, erreurs, ids) = (new List<string>(), new List<string>(), new List<int>());
        await using (var cmd = Commande(cn, null, $"SELECT f.Id {SqlADeposer} ORDER BY f.Id;", r))
        await using (var lecteur = await cmd.ExecuteReaderAsync(ct))
            while (await lecteur.ReadAsync(ct)) ids.Add(lecteur.GetInt32(0));
        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();
            try { if (await DeposerAsync(cn, r, id, maintenant, ct) is { } nom) deposes.Add(nom); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqlException or InvalidDataException)
            {
                erreurs.Add($"Transport : le fichier sortant {id} n'a pas été déposé, il sera repris : {e.Message}");
            }
        }
        return (deposes, erreurs);
    }

    /// <summary>Un verrou de session par fichier : deux serveurs ne préparent ni ne renomment le même fichier en même temps.</summary>
    private static async Task<bool> VerrouillerAsync(SqlConnection cn, int id, bool prendre, CancellationToken ct)
    {
        await using var cmd = new SqlCommand(prendre
            ? "DECLARE @r int; EXEC @r = sp_getapplock @Resource = @cle, @LockMode = N'Exclusive', @LockOwner = N'Session', @LockTimeout = 0; SELECT @r;"
            : "EXEC sp_releaseapplock @Resource = @cle, @LockOwner = N'Session'; SELECT 0;", cn);
        cmd.Parameters.AddWithValue("@cle", "edi-transport-" + id.ToString(CultureInfo.InvariantCulture));
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) >= 0;
    }

    private static async Task<string?> DeposerAsync(SqlConnection cn, ReglagesTransport r, int id, Func<DateTime> maintenant, CancellationToken ct)
    {
        if (!await VerrouillerAsync(cn, id, true, ct)) return null;   // un autre serveur le dépose
        try
        {
            // Relu sous le verrou : un autre passage a pu le déposer entre-temps.
            ADeposer f;
            await using (var cmd = Commande(cn, null, $"""
                SELECT f.CodeEdi, f.Nom, f.Contenu, CASE WHEN t.IdFichier IS NOT NULL AND t.DeposeLe IS NULL THEN 1 ELSE 0 END, ISNULL(t.Essai, 0) {SqlADeposer} AND f.Id = @id;
                """, r))
            {
                cmd.Parameters.AddWithValue("@id", id);
                await using var l = await cmd.ExecuteReaderAsync(ct);
                if (!await l.ReadAsync(ct)) return null;
                f = new ADeposer(id, l.GetString(0), l.GetString(1), (byte[])l[2], l.GetInt32(3) == 1, l.GetInt32(4));
            }
            if (Path.GetFileName(f.Nom) != f.Nom) throw new InvalidDataException($"nom de fichier refusé (« {f.Nom} »)");
            var dossier = r.Partenaires.First(p => string.Equals(p.CodeEdi, f.CodeEdi, StringComparison.OrdinalIgnoreCase)).Dossier;
            var prets = dossier + SuffixePrets;
            var (pret, cible) = (Path.Combine(prets, f.Nom), Path.Combine(dossier, f.Nom));
            var parti = f.Reserve && !File.Exists(pret);
            if (!parti)
            {
                // Le dossier du partenaire doit exister : un partage démonté ne se recrée pas sur le disque du serveur, où personne ne prendrait le fichier.
                if (!Directory.Exists(dossier)) throw new DirectoryNotFoundException($"dossier du transport introuvable ({dossier})");
                Directory.CreateDirectory(prets);
                if (File.Exists(cible)) throw new IOException($"un fichier du même nom attend déjà le transport ({cible})");
                // Toujours réécrit : une coupure pendant l'écriture a pu laisser un fichier incomplet, que la ligne edi.Transport n'annonce pas encore.
                await File.WriteAllBytesAsync(pret, f.Contenu, ct);
                await ExecuterAsync(cn, """
                    MERGE edi.Transport AS t USING (SELECT @id AS Id) AS s ON t.IdFichier = s.Id
                    WHEN MATCHED THEN UPDATE SET Essai = @essai, ReserveLe = @le, Dossier = @dossier, DeposeLe = NULL, RetourLe = NULL, EstReussi = NULL, IdEnvoi = NULL, InfosEnvoi = NULL
                    WHEN NOT MATCHED THEN INSERT (IdFichier, Empreinte, Dossier, Essai, ReserveLe) VALUES (@id, @empreinte, @dossier, @essai, @le);
                    """, ct, ("@id", id), ("@empreinte", SHA256.HashData(f.Contenu)), ("@dossier", dossier), ("@essai", f.Reserve ? f.Essai : f.Essai + 1), ("@le", maintenant()));
                File.Move(pret, cible, overwrite: false);
            }
            // FICSOR_ETAT « EnvoiSucces » (EdiSortant.cs:469). Les annonces BODACC gardent le leur : c'est leur confirmation qui l'écrit.
            await ExecuterAsync(cn, """
                UPDATE edi.Transport SET DeposeLe = @le WHERE IdFichier = @id;
                UPDATE edi.FichierSortant SET Etat = 2, Erreur = NULL WHERE Id = @id AND NOT EXISTS (SELECT 1 FROM edi.BodaccTransmission WHERE IdFichier = @id);
                """, ct, ("@id", id), ("@le", maintenant()));
            return f.Nom;
        }
        finally { await VerrouillerAsync(cn, id, false, CancellationToken.None); }
    }

    /// <summary>Les accusés que le transport a écrits : « *.txt », dans l'ordre de leur nom.</summary>
    public static IReadOnlyList<string> AccusesEnAttente(ReglagesTransport r)
        => r.DossierAccuses is { } d && Directory.Exists(d) ? [.. Directory.EnumerateFiles(d, "*.txt", SearchOption.TopDirectoryOnly).Order(StringComparer.OrdinalIgnoreCase)] : [];

    /// <summary>
    /// EdiResultatEnvoi puis EdiSortant.ResultatEnvoi de la V2 (EdiSortant.cs:518-566) : chaque accusé note son fichier, puis va dans « Traités » ; un accusé
    /// illisible, ou d'un fichier que la V3 n'a pas confié, va dans « Rejetés » avec une erreur. Un accusé négatif après un positif ne change rien.
    /// </summary>
    public static async Task<List<string>> LireAccusesAsync(SqlConnection cn, ReglagesTransport r, Func<DateTime> maintenant, CancellationToken ct)
    {
        var erreurs = new List<string>();
        foreach (var chemin in AccusesEnAttente(r))
        {
            ct.ThrowIfCancellationRequested();
            string? refus;
            try
            {
                // La procédure CFT passe toute la ligne entre guillemets à l'exécutable : écrite telle quelle dans le fichier, elle les garde.
                var p = new ParametresV2((await File.ReadAllTextAsync(chemin, Encoding.UTF8, ct)).Trim().Trim('"').ReplaceLineEndings(";"));
                string? Lire(params string[] cles) => cles.Select(p.Lire).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim().Trim('"');
                var (nom, idEnvoi, infos, resultat, edi) = (Lire("NomFichier"), Lire("Id", "IDT"), Lire("Infos", "IDF"), Lire("Resultat"), Lire("CodeEdi"));
                refus = nom is null || idEnvoi is null || infos is null || resultat is not ("0" or "1") ? "il doit dire NomFichier, Id, Infos et Resultat (0 ou 1)"
                    : idEnvoi.Length > 128 || infos.Length > 128 ? "Id et Infos ont au plus 128 caractères"
                    : await NoterAsync(cn, nom.Split('\\', '/')[^1], edi, idEnvoi, infos, resultat == "1", maintenant(), ct);
            }
            catch (IOException) { continue; }   // le transport l'écrit encore : au passage suivant
            if (refus is not null) erreurs.Add($"Transport : accusé {Path.GetFileName(chemin)} rejeté : {refus}");
            var rangement = Path.Combine(r.DossierAccuses!, refus is null ? DossierTraites : DossierRejetes);
            Directory.CreateDirectory(rangement);
            File.Move(chemin, Path.Combine(rangement, Path.GetFileName(chemin)), overwrite: true);
        }
        return erreurs;
    }

    private static async Task<string?> NoterAsync(SqlConnection cn, string nom, string? edi, string idEnvoi, string infos, bool reussi, DateTime le, CancellationToken ct)
    {
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        var ids = new List<int>();
        await using (var cmd = new SqlCommand("""
            SELECT t.IdFichier FROM edi.Transport AS t WITH (UPDLOCK) INNER JOIN edi.FichierSortant AS f ON f.Id = t.IdFichier
            WHERE f.Nom = @nom AND (@edi IS NULL OR f.CodeEdi = @edi) AND t.DeposeLe IS NOT NULL;
            """, cn, tx))
        {
            cmd.Parameters.Add(new SqlParameter("@nom", SqlDbType.NVarChar, 128) { Value = nom });
            cmd.Parameters.Add(new SqlParameter("@edi", SqlDbType.NVarChar, 20) { Value = (object?)edi ?? DBNull.Value });
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) ids.Add(r.GetInt32(0));
        }
        if (ids.Count != 1) return ids.Count == 0 ? $"aucun fichier « {nom} » confié au transport" : $"{ids.Count} fichiers « {nom} » confiés au transport (CodeEdi manque)";
        await ExecuterAsync(cn, """
            UPDATE edi.Transport SET RetourLe = @le, EstReussi = @ok, IdEnvoi = @idt, InfosEnvoi = @idf WHERE IdFichier = @id AND ISNULL(EstReussi, 0) = 0;
            IF @@ROWCOUNT = 1
                UPDATE edi.FichierSortant SET Etat = CASE WHEN @ok = 1 THEN 3 ELSE 8 END, IdfCft = @idf, Erreur = CASE WHEN @ok = 0 THEN N'L''envoi CFT a échoué.' END
                WHERE Id = @id AND NOT EXISTS (SELECT 1 FROM edi.BodaccTransmission WHERE IdFichier = @id);
            """, ct, tx, ("@id", ids[0]), ("@ok", reussi), ("@idt", idEnvoi), ("@idf", infos), ("@le", le));
        await tx.CommitAsync(ct);
        return null;
    }

    /// <summary>Les fichiers déposés depuis plus que le délai et sans accusé : un message par fichier. Rien n'est renvoyé.</summary>
    public static async Task<List<string>> SansAccuseAsync(SqlConnection cn, ReglagesTransport r, DateTime le, CancellationToken ct)
    {
        var messages = new List<string>();
        await using var cmd = new SqlCommand("""
            SELECT f.Nom, t.DeposeLe, t.Dossier FROM edi.Transport AS t INNER JOIN edi.FichierSortant AS f ON f.Id = t.IdFichier
            WHERE t.DeposeLe < @avant AND t.RetourLe IS NULL ORDER BY t.IdFichier;
            """, cn);
        cmd.Parameters.Add(new SqlParameter("@avant", SqlDbType.DateTime2) { Value = le - r.DelaiAccuse });
        await using var l = await cmd.ExecuteReaderAsync(ct);
        while (await l.ReadAsync(ct))
            messages.Add($"Transport : le fichier {l.GetString(0)}, déposé le {l.GetDateTime(1):dd/MM/yyyy à HH:mm} dans {l.GetString(2)}, n'a pas d'accusé. Vérifiez-le chez le transport : il n'est jamais renvoyé seul.");
        return messages;
    }

    private static Task ExecuterAsync(SqlConnection cn, string sql, CancellationToken ct, params (string Nom, object Valeur)[] p) => ExecuterAsync(cn, sql, ct, null, p);

    private static async Task ExecuterAsync(SqlConnection cn, string sql, CancellationToken ct, SqlTransaction? tx, params (string Nom, object Valeur)[] p)
    {
        await using var cmd = new SqlCommand(sql, cn, tx);
        foreach (var (n, v) in p)
            if (v is DateTime d) cmd.Parameters.Add(new SqlParameter(n, SqlDbType.DateTime2) { Value = d }); else cmd.Parameters.AddWithValue(n, v);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

/// <summary>L'accusé du transport d'un fichier BODACC, tel que sa confirmation l'attend : les octets confiés (leur empreinte) et ce que dit l'accusé.</summary>
public sealed class LecteurAccusesTransport(BaseRig commune) : ILecteurResultatsCft
{
    public async Task<ResultatEnvoiCft?> LireAsync(int idFichier, CancellationToken ct)
    {
        await using var cn = await commune.OuvrirAsync(ct);
        await using var cmd = new SqlCommand("""
            SELECT f.CodeEdi, f.Nom, t.Empreinte, t.InfosEnvoi, t.IdEnvoi, t.EstReussi, t.RetourLe
            FROM edi.Transport AS t INNER JOIN edi.FichierSortant AS f ON f.Id = t.IdFichier WHERE t.IdFichier = @id AND t.RetourLe IS NOT NULL;
            """, cn);
        cmd.Parameters.AddWithValue("@id", idFichier);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        return await r.ReadAsync(ct)
            ? new ResultatEnvoiCft(idFichier, r.GetString(0), r.GetString(1), Convert.ToHexString((byte[])r[2]), r.GetString(3), r.GetString(4), r.GetBoolean(5), r.GetDateTime(6))
            : null;
    }
}

/// <summary>
/// Le transport, au fil de la journée. Il n'est pas attaché à un greffe (un fichier en réunit plusieurs) : la charge est due au premier greffe du catalogue
/// dont la base V3 existe. Éteint : rien n'est dû, rien n'est lu.
/// </summary>
public sealed class EnvoiParTransport(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration,
                                      TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, ReglagesTransport.CleActif, horloge)
{
    public const string NomTraitement = "echanges-transport", ChargeDeposer = "deposer", ChargeAccuses = "accuses", ChargeRappeler = "rappeler";

    private readonly ReglagesTransport reglages = ReglagesTransport.Depuis(configuration);
    private DateOnly rappele;

    public override string Nom => NomTraitement;

    public override bool EstActif(string code) => reglages.Actif;

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        if (greffe.Code != (await ActifsAsync(ct)).FirstOrDefault()) return [];
        var charges = new List<string>();
        if (TransportFichiers.AccusesEnAttente(reglages).Count > 0) charges.Add(ChargeAccuses);
        if (await TransportFichiers.ADeposerAsync(cn, reglages, ct)) charges.Add(ChargeDeposer);
        if (rappele != DateOnly.FromDateTime(Maintenant()) && (await TransportFichiers.SansAccuseAsync(cn, reglages, Maintenant(), ct)).Count > 0) charges.Add(ChargeRappeler);
        return charges;
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        switch (charge)
        {
            case ChargeAccuses: return await TransportFichiers.LireAccusesAsync(cn, reglages, Maintenant, ct);
            case ChargeDeposer: return (await TransportFichiers.DeposerAsync(cn, reglages, Maintenant, ct)).Erreurs;
            case ChargeRappeler:
                rappele = DateOnly.FromDateTime(Maintenant());
                return await TransportFichiers.SansAccuseAsync(cn, reglages, Maintenant(), ct);
            default: throw ChargeInconnue(charge);
        }
    }
}
