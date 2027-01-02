using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// CE QU'EXPERIAN REFUSE (comptes rendus INTERRM, lot 28 du plan-30d57fd7, 01/01/2027). ÉTEINT PAR DÉFAUT.
//
// RIG v2 : CompteRenduSerpent.cs et EdiSerpentEdiEntrant.cs (2026.6.6). Experian répond à un envoi par un fichier : une entête 0300, un 0302 par dossier refusé, un 0351 par erreur, suivi de la ligne 0141
// qu'il refuse. Une erreur fait un flux, puis une ligne d'edi.RejetExperian. L'INSCRIPTION se retrouve par ce qui est parti : dans le dossier envoyé ce jour-là, le segment qui contient la ligne refusée
// donne son numéro. Introuvable ou ambiguë, le rejet garde son débiteur et n'a pas d'inscription. L'agent les lit et les déclare traités dans PROC_RSERP (EcransGeneres/RejetsSerpent.cs).
//
// ÉCART VOULU : un même fichier déposé deux fois n'est lu qu'une fois ; RIG v2 doublerait ses rejets.
// ============================================================
public static class RejetsExperian
{
    public const string Code = "SERPENT_RETOUR";
    private const string CompteRendu = "0300", DossierRefuse = "0302", Erreur = "0351", LigneRefusee = "0141", EnteteSegment = "0103", PiedSegment = "0196";

    /// <summary>Une erreur du compte rendu : l'entête, le dossier, l'erreur et les lignes refusées, puis ce qu'elles disent.</summary>
    internal sealed record Rejet(IReadOnlyList<string> Lignes, string Greffe, int Numero, DateTime? EnvoyeLe, DateTime? CompteRenduLe, int? NumeroEnvoi, string TypeSegment, string Rubrique, string CodeErreur,
        string Libelle, string Ligne)
    {
        internal string Contenu => string.Join("\r\n", Lignes) + "\r\n";
        internal string Reference => $"Rejet {Greffe} dossier {Numero} {TypeSegment}/{Rubrique} erreur {CodeErreur}";
    }

    // ===================================================================== LIRE

    internal static List<Rejet> Lire(string contenu)
    {
        var (lignes, rejets) = (new List<string>(), new List<Rejet>());
        using (var lecteur = new StringReader(contenu))
            while (lecteur.ReadLine() is { } l) lignes.Add(l);
        string? entete = null, dossier = null;
        for (var i = 0; i < lignes.Count; i++)
        {
            var ligne = lignes[i];
            if (ligne.StartsWith(CompteRendu, StringComparison.Ordinal)) (entete, dossier) = (ligne, null);
            else if (ligne.StartsWith(DossierRefuse, StringComparison.Ordinal)) dossier = ligne;
            else if (ligne.StartsWith(Erreur, StringComparison.Ordinal))
            {
                if (entete is null) throw new FormatException($"Ligne {i + 1} : enregistrement {Erreur} hors d'un compte rendu {CompteRendu}");
                List<string> siennes = dossier is null ? [entete, ligne] : [entete, dossier, ligne];
                while (i + 1 < lignes.Count && lignes[i + 1].StartsWith(LigneRefusee, StringComparison.Ordinal)) siennes.Add(lignes[++i]);
                rejets.Add(Un(siennes, entete, ligne));
            }
        }
        return entete is null ? throw new FormatException($"Aucun compte rendu {CompteRendu} dans le fichier ({lignes.Count} ligne(s))") : rejets;
    }

    private static Rejet Un(List<string> lignes, string entete, string erreur)
    {
        if (erreur.Length < 44) throw new FormatException($"Enregistrement {Erreur} trop court ({erreur.Length} caractères) : {erreur}");
        if (!int.TryParse(erreur.AsSpan(21, 8), NumberStyles.None, CultureInfo.InvariantCulture, out var numero)) throw new FormatException($"Numéro de dossier illisible dans l'enregistrement {Erreur} : {erreur}");
        if (!int.TryParse(erreur.AsSpan(14, 4), NumberStyles.None, CultureInfo.InvariantCulture, out _)) throw new FormatException($"Code greffe illisible dans l'enregistrement {Erreur} : {erreur}");
        int? envoi = int.TryParse(entete.PadRight(80).AsSpan(75, 5), NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out var e) ? e : null;
        return new Rejet(lignes, erreur.Substring(14, 4), numero, Jour(erreur), Jour(entete), envoi, erreur.Substring(32, 2).Trim(), erreur.Substring(40, 2).Trim(), erreur.Substring(42, 2).Trim(),
            erreur.Length > 45 ? erreur[45..].Trim() : "", lignes.Find(l => l.StartsWith(LigneRefusee, StringComparison.Ordinal)) ?? "");
    }

    private static DateTime? Jour(string ligne)
        => ligne.Length >= 12 && DateTime.TryParseExact(ligne.AsSpan(4, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>TrouverNumeroInscription : le numéro (rubrique IQ) du seul segment envoyé qui contient la ligne refusée.</summary>
    internal static string? NumeroInscription(string envoye, Rejet rejet)
    {
        if (rejet.Ligne.Length == 0) return null;
        var (dossier, refusee, trouves) = (rejet.Numero.ToString("00000000", CultureInfo.InvariantCulture), rejet.Ligne.TrimEnd(), new HashSet<string>());
        var (inscription, contient, texte) = (false, false, new StringBuilder());
        foreach (var ligne in envoye.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            if (ligne.StartsWith(EnteteSegment, StringComparison.Ordinal))
            {
                (inscription, contient) = (ligne.Length >= 34 && ligne.Substring(21, 8) == dossier && ligne.Substring(32, 2) == "PS", false);
                texte.Clear();
            }
            else if (inscription && ligne.StartsWith(LigneRefusee, StringComparison.Ordinal))
            {
                texte.Append(ligne, 4, ligne.Length - 4);
                contient |= ligne.TrimEnd() == refusee;
            }
            else if (inscription && ligne.StartsWith(PiedSegment, StringComparison.Ordinal))
            {
                if (contient) trouves.Add(Rubrique(texte.ToString(), "IQ") ?? "");
                inscription = false;
            }
        }
        return trouves.Count == 1 && trouves.First() is { Length: > 0 } numero ? numero : null;
    }

    private static string? Rubrique(string texte, string code)
    {
        for (var i = 0; i + 6 <= texte.Length;)
        {
            if (texte.AsSpan(i, 2).SequenceEqual("**") || !int.TryParse(texte.AsSpan(i + 2, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var longueur)) return null;
            if (texte.AsSpan(i, 2).SequenceEqual(code)) return texte.Substring(i + 6, Math.Min(longueur, texte.Length - i - 6)).Trim();
            i += 6 + longueur;
        }
        return null;
    }

    // ===================================================================== RECEVOIR, PUIS RANGER

    /// <summary>TraiterFichier : un flux par erreur, à son greffe. Illisible, le fichier entier est en erreur.</summary>
    public static async Task<(bool Pris, IReadOnlyList<string> Messages)> RecevoirAsync(SqlConnection commune, string nom, byte[] contenu, string? origine, IReadOnlyCollection<string> greffes, DateTime le, CancellationToken ct)
    {
        var messages = new List<string>();
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        await using (var deja = new SqlCommand("SELECT TOP (1) Id FROM edi.FichierEntrant WITH (UPDLOCK, HOLDLOCK) WHERE CodeEdi = @edi AND Etat = @traite AND HASHBYTES('SHA2_256', Contenu) = @h;", commune, tx))
        {
            deja.Parameters.AddWithValue("@edi", Code);
            deja.Parameters.AddWithValue("@traite", EtatsFichierEntrant.Traite);
            deja.Parameters.AddWithValue("@h", SHA256.HashData(contenu));
            if (await deja.ExecuteScalarAsync(ct) is int id) return (false, [$"{Code} : le fichier {nom} a déjà été reçu (fichier {id}), il n'est pas repris"]);
        }
        var fichier = await FluxEntrants.InscrireFichierAsync(commune, tx, Code, nom, "TXT", contenu, EtatsFichierEntrant.Recu, le, origine, null, null, ct);
        string? erreur = null;
        try
        {
            foreach (var rejet in Lire(FluxSortants.Ansi.GetString(contenu)))
            {
                if (!greffes.Contains(rejet.Greffe)) { messages.Add($"{Code} : fichier {nom}, {rejet.Reference} : ce greffe n'est pas servi ici"); continue; }
                await FluxEntrants.AjouterFluxAsync(commune, tx, fichier, Code, rejet.Greffe, "TXT", FluxSortants.Ansi.GetBytes(rejet.Contenu), null, rejet.Reference, le, ct);
            }
        }
        catch (FormatException e)
        {
            erreur = $"Compte rendu {nom} illisible : {e.Message}";
            messages.Add($"{Code} : {erreur}");
        }
        await FluxEntrants.FinirFichierAsync(commune, tx, fichier, erreur is null ? EtatsFichierEntrant.Traite : EtatsFichierEntrant.ErreurTraitement, erreur, le, null, null, ct);
        await tx.CommitAsync(ct);
        return (erreur is null, messages);
    }

    /// <summary>IntegrerRig : chaque erreur devient un rejet du greffe ; rejouée, elle retrouve le sien.</summary>
    public static async Task<IReadOnlyList<string>> IntegrerAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, Func<DateTime> maintenant, CancellationToken ct)
    {
        var (erreurs, lecteur) = (new List<string>(), (SegmentsExperian?)null);
        foreach (var f in await FluxEntrants.AIntegrerAsync(commune, Code, greffe, ct))
        {
            ct.ThrowIfCancellationRequested();
            var (rejet, erreur) = ((Rejet?)null, (string?)null);
            try
            {
                rejet = Lire(FluxSortants.Ansi.GetString(f.Flux ?? [])) is [var seul] ? seul : throw new FormatException($"le flux ne contient pas un enregistrement {Erreur} et un seul");
            }
            catch (FormatException e) { erreur = $"Flux {f.Id} illisible : {e.Message}"; }
            if (rejet is null)
            {
                await FluxEntrants.FinirFluxAsync(commune, f.Id, EtatsFluxEntrant.ErreurIntegration, null, f.Reference, erreur, maintenant(), ct);
                erreurs.Add($"{Code} : {erreur}");
                continue;
            }
            lecteur ??= await SegmentsExperian.OuvrirAsync(baseGreffe, ct);
            var inscription = await InscriptionAsync(commune, baseGreffe, lecteur, greffe, rejet, ct);
            await using var cmd = new SqlCommand("""
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                IF NOT EXISTS (SELECT 1 FROM edi.RejetExperian WITH (UPDLOCK, HOLDLOCK) WHERE IdFlux = @flux)
                    INSERT INTO edi.RejetExperian (CreeLe, IdSocieteSurveillee, IdSurete, NumeroEnvoi, EnvoyeLe, CompteRenduLe, TypeSegment, CodeRubrique, CodeErreur, LibelleErreur, LigneRejetee, IdFlux)
                    VALUES (@le, (SELECT Id FROM edi.SocieteSurveillee WHERE Id = @numero), @surete, @envoi, @envoyele, @rendule, @segment, @rubrique, @code, @libelle, @ligne, @flux);
                COMMIT;
                SELECT Id FROM edi.RejetExperian WHERE IdFlux = @flux;
                """, baseGreffe);
            void P(string nom, SqlDbType type, object? valeur) => cmd.Parameters.Add(nom, type).Value = valeur ?? DBNull.Value;
            P("@flux", SqlDbType.Int, f.Id); P("@le", SqlDbType.DateTime2, maintenant()); P("@numero", SqlDbType.Int, rejet.Numero); P("@surete", SqlDbType.Int, inscription); P("@envoi", SqlDbType.Int, rejet.NumeroEnvoi);
            P("@envoyele", SqlDbType.DateTime2, rejet.EnvoyeLe); P("@rendule", SqlDbType.DateTime2, rejet.CompteRenduLe); P("@segment", SqlDbType.NVarChar, rejet.TypeSegment); P("@rubrique", SqlDbType.NVarChar, rejet.Rubrique);
            P("@code", SqlDbType.NVarChar, rejet.CodeErreur); P("@libelle", SqlDbType.NVarChar, FluxEntrants.Couper(rejet.Libelle, 80)); P("@ligne", SqlDbType.NVarChar, FluxEntrants.Couper(rejet.Ligne, 80));
            var id = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
            await FluxEntrants.FinirFluxAsync(commune, f.Id, EtatsFluxEntrant.Integre, id, f.Reference, null, maintenant(), ct);
        }
        return erreurs;
    }

    /// <summary>_TrouverInscription : ce qui est parti ce jour-là pour ce débiteur donne le numéro ; il faut une seule inscription de ce débiteur qui le porte.</summary>
    private static async Task<int?> InscriptionAsync(SqlConnection commune, SqlConnection baseGreffe, SegmentsExperian lecteur, string greffe, Rejet rejet, CancellationToken ct)
    {
        if (rejet.EnvoyeLe is not { } jour || rejet.Ligne.Length == 0) return null;
        string? numero = null;
        await using (var cmd = new SqlCommand("""
            SELECT Flux FROM edi.FluxSortant WHERE CodeEdi = @edi AND CodeGreffe = @g AND RigId = @n AND FichierLe >= @jour AND FichierLe < DATEADD(day, 1, @jour) AND Flux IS NOT NULL ORDER BY Id DESC
            """, commune))
        {
            cmd.Parameters.AddWithValue("@edi", EnvoiExperian.Code);
            cmd.Parameters.AddWithValue("@g", greffe);
            cmd.Parameters.AddWithValue("@n", rejet.Numero);
            cmd.Parameters.AddWithValue("@jour", jour);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (numero is null && await r.ReadAsync(ct)) numero = NumeroInscription(FluxSortants.Ansi.GetString((byte[])r[0]), rejet);
        }
        if (numero is null) return null;
        var trouvees = new HashSet<int>();
        await using (var r = await LectureV2.LireAsync(baseGreffe, null, $"SELECT u.Id, u.NumeroInscription FROM {EnvoiExperian.Lies} JOIN rcs.Surete AS u ON u.Id = p.IdSurete WHERE s.Id = @n", ct, new SqlParameter("@n", rejet.Numero)))
            while (await r.ReadAsync(ct))
                if (lecteur.Numero(r.GetString(1)).TrimEnd() == numero) trouvees.Add(r.GetInt32(0));
        return trouvees.Count == 1 ? trouvees.First() : null;
    }
}

/// <summary>Les comptes rendus d'Experian : éteint tant que <see cref="CleGreffes"/> est vide ; les fichiers INTERRM déposés dans <see cref="CleDossier"/>. Rien n'est envoyé.</summary>
public sealed class EchangeRejetsExperian(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    public const string CleGreffes = "Echanges:RejetsExperian:Greffes", CleDossier = "Echanges:RejetsExperian:DossierReception", NomTraitement = "echanges-rejets-experian", ChargeRecevoir = "recevoir", ChargeIntegrer = "integrer";

    public override string Nom => NomTraitement;

    private List<string> EnAttente() => Dossier(CleDossier) is { } d && Directory.Exists(d)
        ? [.. Directory.EnumerateFiles(d).Where(f => !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase)] : [];

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        var dues = new List<string>();
        if (greffe.Code == (await ActifsAsync(ct)).FirstOrDefault() && EnAttente().Count > 0) dues.Add(ChargeRecevoir);
        if (await FluxEntrants.FluxAIntegrerAsync(cn, RejetsExperian.Code, greffe.Code, ct)) dues.Add(ChargeIntegrer);
        return dues;
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge == ChargeIntegrer)
        {
            await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
            return await RejetsExperian.IntegrerAsync(cn, baseGreffe, greffe, Maintenant, ct);
        }
        if (charge != ChargeRecevoir) throw ChargeInconnue(charge);
        var (erreurs, actifs) = (new List<string>(), await ActifsAsync(ct));
        foreach (var fichier in EnAttente())
        {
            byte[] contenu;
            try { contenu = await File.ReadAllBytesAsync(fichier, ct); }
            catch (IOException) { continue; }   // encore en cours d'écriture : au passage suivant
            var (pris, messages) = await RejetsExperian.RecevoirAsync(cn, Path.GetFileName(fichier), contenu, fichier, actifs, Maintenant(), ct);
            erreurs.AddRange(messages);
            var rangement = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(fichier)!, pris ? TransportFichiers.DossierTraites : TransportFichiers.DossierRejetes)).FullName;
            File.Move(fichier, Path.Combine(rangement, Path.GetFileName(fichier)), overwrite: true);
        }
        return erreurs;
    }
}
