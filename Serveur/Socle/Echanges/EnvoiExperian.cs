using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.Socle;
using RigV3.Serveur.Socle.EcransMain;
using RigV3.Serveur.Socle.Greffes;
using RigV3.Serveur.Socle.Supervision;

namespace RigV3.Serveur.Socle.Echanges;

// ============================================================
// LES NANTISSEMENTS TRANSMIS CHAQUE SOIR À EXPERIAN (EDI « SERPENT », lot 28 du plan-30d57fd7, 01/01/2027). ÉTEINT PAR DÉFAUT.
//
// RIG v2 : Edi\DLL\EdiMetier\EdiSerpent (2026.6.6) et les vues Infogreffe_Segment_AA_PS, Infogreffe_Segment_PS. Un passage fait, dans l'ordre :
//   1. LES ORPHELINS : un numéro qu'aucun débiteur ne porte plus part une fois, « DEBITEUR RAPPROCHE ».
//   2. LA PRÉPARATION : les inscriptions en erreur (MZ, MT) repassent à transmettre (M) ; un débiteur sans numéro en reçoit un, et toutes ses inscriptions repartent.
//   3. LES DOSSIERS : un par débiteur ayant une inscription à transmettre, avec TOUTES ses inscriptions. Elles passent G ; celle dont les mentions débordent, MZ. Un dossier en échec reste à transmettre.
//   4. LA CLÔTURE : les inscriptions radiées ou périmées passent F.
//   5. LES LOTS DE SURVEILLANCE validés : leurs lignes sont celles de ReponseSurveillances.cs.
//   6. LE FICHIER : l'enveloppe, les compteurs, le numéro d'envoi. Il part même sans dossier, comme dans RIG v2.
//
// UNE COUPURE NE DOUBLE NI NE PERD RIEN : les flux d'abord, puis l'état des inscriptions, puis le fichier. Un flux qui n'est dans aucun fichier est repris au passage suivant, sur la même ligne.
//
// ÉCARTS VOULUS. Le mot de passe de transmission est un réglage (RIG v2 l'a dans son code). Une base dont aucun débiteur n'est relié à son numéro est refusée : tout y paraîtrait orphelin. Deux entreprises de
// RIG v2 réunies en une personne gardent chacune leur numéro. L'essai à blanc de RIG v2 (MODE_TEST) n'est pas repris : le mode GR1 suffit.
// ============================================================
public static class EnvoiExperian
{
    public const string Code = "SERPENT";
    internal const string ReferenceDebiteur = "NAN débiteur", ReferenceOrphelin = "NAN orphelin", ReferenceSurveillance = "SURV lot";
    private const int DecalageLot = 1_000_000_000;

    internal static int IdFluxDuLot(int lot) => -(DecalageLot + lot);

    /// <summary>Un débiteur tient à son numéro tant qu'il est la même personne, à la même adresse.</summary>
    internal const string Lies = """
        edi.DebiteurExperian AS d JOIN edi.SocieteSurveillee AS s ON s.Id = d.IdSocieteSurveillee JOIN rcs.Identite AS si ON si.Id = s.IdIdentite
            JOIN rcs.PartieSurete AS p ON p.Id = d.IdPartieSurete AND p.IdAdresse = s.IdAdresse AND p.Qualite = N'Debiteur' JOIN rcs.Identite AS i ON i.Id = p.IdIdentite AND i.IdPersonne = si.IdPersonne
        """;

    private const string SansNumero = """
        rcs.PartieSurete AS p JOIN rcs.Identite AS i ON i.Id = p.IdIdentite LEFT JOIN edi.DebiteurExperian AS d ON d.IdPartieSurete = p.Id LEFT JOIN edi.SocieteSurveillee AS s ON s.Id = d.IdSocieteSurveillee
            LEFT JOIN rcs.Identite AS si ON si.Id = s.IdIdentite
        WHERE p.Qualite = N'Debiteur' AND p.IdAdresse IS NOT NULL AND (d.Id IS NULL OR si.Id IS NULL OR si.IdPersonne <> i.IdPersonne OR s.IdAdresse IS NULL OR s.IdAdresse <> p.IdAdresse)
        """;

    /// <summary>Ce que le soir demande : le mot de passe de transmission et où va le fichier (GR0 : la production, GR1 : l'essai d'Experian).</summary>
    /// <param name="DernierNumero">Le dernier numéro d'envoi de RIG v2, que la V3 continue.</param>
    public sealed record Reglages(string MotDePasse, string Mode, string? Dossier, int? DernierNumero = null)
    {
        internal string SousDossier => "INTER" + Mode;
    }

    /// <summary>Fait le passage du soir d'un greffe ; rend le fichier et les erreurs.</summary>
    public static async Task<(string Nom, IReadOnlyList<string> Erreurs)> EmettreAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, Reglages reglages,
        Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, Func<DateTime> maintenant, CancellationToken ct)
    {
        if (reglages.MotDePasse.Length != 8) throw new InvalidOperationException($"{EchangeEnvoiExperian.CleMotDePasse} : le mot de passe de transmission d'Experian a huit caractères.");
        if (reglages.Mode is not ("GR0" or "GR1")) throw new InvalidOperationException($"{EchangeEnvoiExperian.CleMode} = « {reglages.Mode} » : GR0 (production) ou GR1 (essai d'Experian) est attendu.");
        var erreurs = new List<string>();
        await NumerosReliesAsync(baseGreffe, greffe, ct);
        await RattacherAsync(baseGreffe, ct);
        await OrphelinsAsync(commune, baseGreffe, greffe, maintenant(), ct);
        await PreparerAsync(baseGreffe, ct);
        await DebiteursAsync(commune, baseGreffe, greffe, maintenant(), erreurs, ct);
        await ExecuterAsync(baseGreffe, null, """
            UPDATE e SET Etat = N'F' FROM rcs.EnvoiExperian AS e JOIN rcs.Surete AS u ON u.Id = e.IdSurete WHERE e.Etat IN (N'G', N'M')
                AND (u.DatePeremption <= @jour OR EXISTS (SELECT 1 FROM rcs.FormaliteSurete AS r WHERE r.IdSurete = u.Id AND r.Nature = N'Radiation' AND r.DateEffet IS NOT NULL))
            """, ct, ("@jour", maintenant().Date));
        await SurveillancesAsync(commune, baseGreffe, greffe, maintenant(), erreurs, ct);
        return (await FichierAsync(commune, greffe, reglages, ouvrirCommune, maintenant(), ct), erreurs);
    }

    // ===================================================================== QUI PORTE QUEL NUMÉRO

    private static async Task NumerosReliesAsync(SqlConnection baseGreffe, string greffe, CancellationToken ct)
    {
        await using var cmd = new SqlCommand("SELECT CASE WHEN EXISTS (SELECT 1 FROM edi.SocieteSurveillee WHERE OrphelinEnvoyeLe IS NULL) AND NOT EXISTS (SELECT 1 FROM edi.DebiteurExperian) THEN 1 ELSE 0 END", baseGreffe);
        if (Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1)
            throw new InvalidOperationException($"Greffe {greffe} : aucun débiteur n'est relié à son numéro Experian. Rejouez l'import des domaines « rcs » et « edi » avant d'envoyer : tous les débiteurs partiraient comme disparus.");
    }

    /// <summary>Un débiteur saisi ou corrigé depuis le dernier envoi prend le numéro que sa personne a déjà à cette adresse.</summary>
    private static Task RattacherAsync(SqlConnection baseGreffe, CancellationToken ct) => ExecuterAsync(baseGreffe, null, $"""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        SELECT p.Id AS Partie, MIN(n.Id) AS Numero INTO #rattaches FROM edi.SocieteSurveillee AS n JOIN rcs.Identite AS ni ON ni.Id = n.IdIdentite
            JOIN (SELECT p.Id, p.IdAdresse, i.IdPersonne FROM {SansNumero}) AS p ON p.IdAdresse = n.IdAdresse AND p.IdPersonne = ni.IdPersonne GROUP BY p.Id;
        UPDATE d SET IdSocieteSurveillee = r.Numero FROM edi.DebiteurExperian AS d JOIN #rattaches AS r ON r.Partie = d.IdPartieSurete;
        INSERT INTO edi.DebiteurExperian (IdPartieSurete, IdSocieteSurveillee) SELECT Partie, Numero FROM #rattaches AS r WHERE NOT EXISTS (SELECT 1 FROM edi.DebiteurExperian AS d WHERE d.IdPartieSurete = r.Partie);
        DROP TABLE #rattaches;
        COMMIT;
        """, ct);

    private static async Task OrphelinsAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, DateTime le, CancellationToken ct)
    {
        var numeros = new List<int>();
        await using (var r = await LectureV2.LireAsync(baseGreffe, null, $"""
            SELECT o.Id FROM edi.SocieteSurveillee AS o WHERE o.OrphelinEnvoyeLe IS NULL AND NOT EXISTS (SELECT 1 FROM {Lies} WHERE s.Id = o.Id) ORDER BY o.Id
            """, ct))
            while (await r.ReadAsync(ct)) numeros.Add(r.GetInt32(0));
        if (numeros.Count == 0) return;
        await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
        {
            foreach (var numero in numeros)
            {
                var segment = new SegmentExperian(debiteur: true);
                segment["BM"] = "DEBITEUR RAPPROCHE";
                var dossier = new DossierExperian(greffe, numero, le);
                dossier.Ajouter(segment);
                await EcrireFluxAsync(commune, tx, greffe, -numero, $"{ReferenceOrphelin} {numero}", dossier.Terminer(), null, le, ct);
            }
            await tx.CommitAsync(ct);
        }
        await ExecuterAsync(baseGreffe, null, "UPDATE edi.SocieteSurveillee SET OrphelinEnvoyeLe = @le WHERE Id IN (SELECT CONVERT(int, value) FROM STRING_SPLIT(@ids, ','))", ct, ("@le", le), ("@ids", string.Join(',', numeros)));
    }

    /// <summary>_PreparerInscriptions.</summary>
    private static Task PreparerAsync(SqlConnection baseGreffe, CancellationToken ct) => ExecuterAsync(baseGreffe, null, $"""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        UPDATE rcs.EnvoiExperian SET Etat = N'M' WHERE Etat IN (N'MZ', N'MT');
        SELECT p.Id AS Partie, i.IdPersonne, p.IdAdresse, p.IdSurete INTO #sans FROM {SansNumero};
        SELECT DISTINCT z.IdPersonne, z.IdAdresse INTO #neufs FROM #sans AS z JOIN rcs.EnvoiExperian AS e ON e.IdSurete = z.IdSurete WHERE e.Etat = N'M';
        INSERT INTO edi.SocieteSurveillee (IdIdentite, IdAdresse) SELECT c.Id, n.IdAdresse FROM #neufs AS n JOIN rcs.Identite AS c ON c.IdPersonne = n.IdPersonne AND c.EstCourante = 1 ORDER BY c.Id, n.IdAdresse;
        SELECT z.Partie, s.Id AS Numero INTO #liens FROM #sans AS z JOIN #neufs AS n ON n.IdPersonne = z.IdPersonne AND n.IdAdresse = z.IdAdresse
            JOIN rcs.Identite AS c ON c.IdPersonne = n.IdPersonne AND c.EstCourante = 1 JOIN edi.SocieteSurveillee AS s ON s.IdIdentite = c.Id AND s.IdAdresse = n.IdAdresse;
        UPDATE d SET IdSocieteSurveillee = l.Numero FROM edi.DebiteurExperian AS d JOIN #liens AS l ON l.Partie = d.IdPartieSurete;
        INSERT INTO edi.DebiteurExperian (IdPartieSurete, IdSocieteSurveillee) SELECT Partie, Numero FROM #liens AS l WHERE NOT EXISTS (SELECT 1 FROM edi.DebiteurExperian AS d WHERE d.IdPartieSurete = l.Partie);
        UPDATE e SET Etat = N'M' FROM rcs.EnvoiExperian AS e WHERE e.Etat <> N'M'
            AND EXISTS (SELECT 1 FROM rcs.PartieSurete AS p JOIN rcs.Identite AS i ON i.Id = p.IdIdentite JOIN #neufs AS n ON n.IdPersonne = i.IdPersonne WHERE p.IdSurete = e.IdSurete AND p.Qualite = N'Debiteur');
        DROP TABLE #sans, #neufs, #liens;
        COMMIT;
        """, ct);

    // ===================================================================== LES DOSSIERS

    private static async Task DebiteursAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, DateTime le, List<string> erreurs, CancellationToken ct)
    {
        var fraicheur = (await Socle.Reglages.DatesTravail.EnVigueurAsync(baseGreffe, null, "WINS", le, ct)).Fraicheur.Date;
        // Le débiteur représentatif : celui de l'inscription la plus récente déjà certaine (RIG v2 : « on ne transfère que si TOUTES les inscriptions de ce jour sont saisies »).
        var debiteurs = new List<(int Numero, int Partie)>();
        await using (var r = await LectureV2.LireAsync(baseGreffe, null, $"""
            SELECT x.Numero, x.Partie FROM (SELECT s.Id AS Numero, s.IdIdentite, s.IdAdresse, p.Id AS Partie, ROW_NUMBER() OVER (PARTITION BY s.Id
                    ORDER BY p.CodeGreffe DESC, p.IdSurete DESC, i.DateNaissance DESC, i.LieuNaissance DESC, i.SirenDeclare DESC, i.Civilite DESC, p.Id) AS Rang
                FROM {Lies} JOIN rcs.Surete AS u ON u.Id = p.IdSurete WHERE u.DateInscription < @fraicheur
                    AND s.Id IN (SELECT s.Id FROM {Lies} JOIN rcs.EnvoiExperian AS e ON e.IdSurete = p.IdSurete WHERE e.Etat = N'M')) AS x
            WHERE x.Rang = 1 ORDER BY x.IdIdentite, x.IdAdresse
            """, ct, new SqlParameter("@fraicheur", fraicheur)))
            while (await r.ReadAsync(ct)) debiteurs.Add((r.GetInt32(0), r.GetInt32(1)));
        if (debiteurs.Count == 0) return;
        var lecteur = await SegmentsExperian.OuvrirAsync(baseGreffe, ct);
        var (transmises, debordees) = (new HashSet<int>(), new HashSet<int>());
        await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
        {
            foreach (var (numero, partie) in debiteurs)
            {
                ct.ThrowIfCancellationRequested();
                var reference = $"{ReferenceDebiteur} {numero}";
                try
                {
                    var (contenu, siennes, trop) = await DossierAsync(baseGreffe, lecteur, greffe, numero, partie, le, ct);
                    await EcrireFluxAsync(commune, tx, greffe, numero, reference, contenu, null, le, ct);
                    transmises.UnionWith(siennes);
                    debordees.UnionWith(trop);
                }
                catch (Exception e) when (e is InvalidOperationException or FormatException or InvalidCastException)
                {
                    await EcrireFluxAsync(commune, tx, greffe, numero, reference, null, $"dossier non construit : {e.Message}", le, ct);
                    erreurs.Add($"{Code} : {reference} (greffe {greffe}) : dossier non construit : {e.Message}");
                }
            }
            await tx.CommitAsync(ct);
        }
        await ExecuterAsync(baseGreffe, null, """
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            SELECT CONVERT(int, value) AS Id INTO #transmises FROM STRING_SPLIT(@g, ',') WHERE value <> '';
            UPDATE e SET Etat = N'G', ChangeLe = @le FROM rcs.EnvoiExperian AS e JOIN #transmises AS t ON t.Id = e.IdSurete;
            INSERT INTO rcs.EnvoiExperian (IdSurete, Etat, ChangeLe) SELECT Id, N'G', @le FROM #transmises AS t WHERE NOT EXISTS (SELECT 1 FROM rcs.EnvoiExperian AS e WHERE e.IdSurete = t.Id);
            UPDATE rcs.EnvoiExperian SET Etat = N'MZ' WHERE IdSurete IN (SELECT CONVERT(int, value) FROM STRING_SPLIT(@z, ',') WHERE value <> '');
            DROP TABLE #transmises;
            COMMIT;
            """, ct, ("@g", string.Join(',', transmises.Except(debordees))), ("@z", string.Join(',', debordees)), ("@le", le));
    }

    /// <summary>_ConstruireDossier : le débiteur, puis ses inscriptions en vigueur. Toutes comptent comme transmises, même radiées : Experian apprend une radiation par l'absence.</summary>
    private static async Task<(string Contenu, List<int> Transmises, List<int> Debordees)> DossierAsync(SqlConnection baseGreffe, SegmentsExperian lecteur, string greffe, int numero, int partie, DateTime le, CancellationToken ct)
    {
        var (siennes, debordees) = (new List<int>(), new List<int>());
        await using (var r = await LectureV2.LireAsync(baseGreffe, null, $"SELECT p.IdSurete FROM {Lies} WHERE s.Id = @n ORDER BY p.IdSurete, p.Id", ct, new SqlParameter("@n", numero)))
            while (await r.ReadAsync(ct)) siennes.Add(r.GetInt32(0));
        var dossier = new DossierExperian(greffe, numero, le);
        dossier.Ajouter(await lecteur.DebiteurAsync(partie, ct));
        var precedent = "";
        foreach (var inscription in siennes)
        {
            if (await lecteur.InscriptionAsync(inscription, le.Date, precedent, ct) is not { } lue) continue;
            precedent = lue.Numero;
            if (lue.Segment.EstDeborde) debordees.Add(inscription);
            dossier.Ajouter(lue.Segment);
        }
        return (dossier.Terminer(), siennes, debordees);
    }

    // ===================================================================== LES SURVEILLANCES

    /// <summary>Les lots validés. Un lot déjà parti, par ici ou par la réponse seule (EchangeReponseSurveillances), est seulement clos.</summary>
    private static async Task SurveillancesAsync(SqlConnection commune, SqlConnection baseGreffe, string greffe, DateTime le, List<string> erreurs, CancellationToken ct)
    {
        var aClore = new List<int>();
        var lots = await ReponseSurveillances.LotsAsync(baseGreffe, ct);
        if (lots.Count == 0) return;
        await using (var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct))
        {
            foreach (var lot in lots)
            {
                if (await ReponseSurveillances.DejaPartiAsync(commune, tx, greffe, lot.Id, ct)) { aClore.Add(lot.Id); continue; }
                var (lignes, erreur) = await ReponseSurveillances.LignesAsync(baseGreffe, greffe, lot, le, ct);
                await EcrireFluxAsync(commune, tx, greffe, IdFluxDuLot(lot.Id), $"{ReferenceSurveillance} {lot.Numero}", string.Concat(lignes.Select(l => l + "\n")), erreur, le, ct);
                if (erreur is null) aClore.Add(lot.Id);
                else erreurs.Add($"{Code} : lot de surveillance {lot.Numero} (greffe {greffe}) : {erreur}");
            }
            await tx.CommitAsync(ct);
        }
        await ReponseSurveillances.CloreAsync(baseGreffe, aClore, le, ct);
    }

    private static Task<int> EcrireFluxAsync(SqlConnection commune, SqlTransaction tx, string greffe, int rigId, string reference, string? contenu, string? erreur, DateTime le, CancellationToken ct)
        => FluxSortants.EcrireAsync(commune, tx, Code, greffe, rigId, erreur is null ? EtatsFluxSortant.Extrait : EtatsFluxSortant.ErreurExtraction, contenu is null ? null : FluxSortants.Ansi.GetBytes(contenu), "TXT",
                                    reference, erreur, le, ct);

    // ===================================================================== LE FICHIER

    /// <summary>ConstruireFichier : tous les flux qui attendent, dans l'ordre où ils sont nés, redatés du jour ; les surveillances après le pied des nantissements.</summary>
    private static async Task<string> FichierAsync(SqlConnection commune, string greffe, Reglages reglages, Func<CancellationToken, Task<SqlConnection>> ouvrirCommune, DateTime le, CancellationToken ct)
    {
        var compteur = reglages.SousDossier;
        if (reglages.DernierNumero is { } dernier) await DepotsInpi.ReprendreNumeroTransmissionAsync(commune, compteur, "", dernier, ct);
        var numero = await DepotsInpi.GenererNumeroTransmissionAsync(ouvrirCommune, compteur, "", ct) % 100000;
        await using var tx = (SqlTransaction)await commune.BeginTransactionAsync(ct);
        var (flux, dossiers, surveillances) = (new List<int>(), new List<string>(), new List<string>());
        var jour = le.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        foreach (var f in (await FluxSortants.AReunirAsync(commune, tx, Code, [greffe], ct)).OrderBy(f => f.Id))
        {
            if (f.Flux.Length == 0) { await FluxSortants.EcarterAsync(commune, tx, f.Id, $"{Code} : flux sans contenu, exclu du fichier", ct); continue; }
            flux.Add(f.Id);
            (f.RigId <= -DecalageLot ? surveillances : dossiers).Add(EnregistrementsExperian.Redater(FluxSortants.Ansi.GetString(f.Flux), jour));
        }
        static int Lignes(List<string> contenus) => contenus.Sum(c => c.Count(x => x == '\n'));
        var contenu = EnregistrementsExperian.EnteteTransmission(jour, reglages.MotDePasse, numero) + EnregistrementsExperian.EnteteFichier(jour, greffe) + string.Concat(dossiers)
            + EnregistrementsExperian.PiedFichier(jour, greffe, Lignes(dossiers), dossiers.Count) + string.Concat(surveillances)
            + EnregistrementsExperian.PiedTransmission(jour, reglages.MotDePasse, numero, Lignes(dossiers) + 2 + Lignes(surveillances), 1 + surveillances.Count);
        var nom = $"{greffe}_{le:yyyyMMddHHmmss}.TXT";
        var chemin = reglages.Dossier is null ? null : Path.Combine(reglages.Dossier, reglages.SousDossier, nom);
        var octets = FluxSortants.Ansi.GetBytes(contenu);
        var idFichier = await FluxSortants.InscrireFichierAsync(commune, tx, Code, "TXT", null, le, ct);
        await FluxSortants.FinirFichierAsync(commune, tx, idFichier, nom, octets, chemin, flux, le, ct);
        if (chemin is null) { await tx.CommitAsync(ct); return nom; }
        Directory.CreateDirectory(Path.GetDirectoryName(chemin)!);
        await File.WriteAllBytesAsync(chemin, octets, ct);
        try { await tx.CommitAsync(ct); }
        catch { File.Delete(chemin); throw; }   // la base ne le connaît pas : il ne doit pas partir
        return nom;
    }

    private static async Task ExecuterAsync(SqlConnection cn, SqlTransaction? tx, string sql, CancellationToken ct, params (string Nom, object Valeur)[] parametres)
    {
        await using var cmd = new SqlCommand(sql, cn, tx) { CommandTimeout = 300 };
        foreach (var (nom, valeur) in parametres) cmd.Parameters.AddWithValue(nom, valeur);
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

/// <summary>Un dossier : son entête, ses segments, son pied. Une ligne finit par un saut de ligne.</summary>
internal sealed class DossierExperian(string greffe, int numero, DateTime le)
{
    private readonly string suite = $"{le.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}51{greffe}NAN{Droite(numero)}  M";
    private readonly StringBuilder corps = new();
    private int enregistrements, segments;

    private static string Droite(int numero) => numero.ToString("00000000", CultureInfo.InvariantCulture)[^8..];

    internal void Ajouter(SegmentExperian segment)
    {
        var (lignes, rubriques) = segment.Lignes();
        corps.Append($"0103{suite}{segment.Type}{new string(' ', 46)}\n");
        foreach (var ligne in lignes) corps.Append(ligne).Append('\n');
        corps.Append(CultureInfo.InvariantCulture, $"0196{suite}{segment.Type}{new string(' ', 6)}{lignes.Count:000000}{rubriques:000000}{new string(' ', 28)}\n");
        enregistrements += lignes.Count + 2;
        segments++;
    }

    internal string Terminer() => string.Create(CultureInfo.InvariantCulture,
        $"0102{suite}{new string(' ', 48)}\n{corps}0197{suite}{new string(' ', 8)}{enregistrements:000000}{segments:000000}{new string(' ', 28)}\n");
}

/// <summary>Les enregistrements de l'enveloppe (EnregistrementSerpent.cs).</summary>
internal static class EnregistrementsExperian
{
    private static readonly string[] Dates = ["0100", "0101", "0102", "0103", "0196", "0197", "0198", "0199", "0601", "0602", "0697", "0698"];

    private static string E(int n) => new(' ', n);

    internal static string EnteteTransmission(string jour, string motDePasse, int numero) => string.Create(CultureInfo.InvariantCulture, $"0100{jour}51{E(51)}01{motDePasse}{numero:00000}\n");

    internal static string PiedTransmission(string jour, string motDePasse, int numero, int lignes, int fichiers)
        => string.Create(CultureInfo.InvariantCulture, $"0199{jour}51{E(26)}{lignes.ToString("000000", CultureInfo.InvariantCulture)[^6..]}{fichiers:000000}{E(13)}01{motDePasse}{numero:00000}\n");

    internal static string EnteteFichier(string jour, string greffe) => $"0101{jour}51{greffe}NAN{E(59)}\n";

    internal static string PiedFichier(string jour, string greffe, int lignes, int dossiers)
        => $"0198{jour}51{greffe}NAN{E(19)}{lignes.ToString("000000", CultureInfo.InvariantCulture)[^6..]}{dossiers.ToString("000000", CultureInfo.InvariantCulture)[^6..]}{E(28)}\n";

    /// <summary>_DaterEnregistrements : un flux resté en attente part à la date du fichier.</summary>
    internal static string Redater(string contenu, string jour)
        => string.Join('\n', contenu.Split('\n').Select(l => l.Length >= 12 && Dates.Contains(l[..4]) ? l[..4] + jour + l[12..] : l));
}

/// <summary>L'échange, éteint tant que <see cref="CleGreffes"/> est vide : un fichier par greffe et par soir (<see cref="CleHeure"/>), au dossier de sortie, sous-dossier INTERGR0 ou INTERGR1.</summary>
public sealed class EchangeEnvoiExperian(CatalogueGreffes catalogue, BaseRig commune, JournalErreurs journal, ReglagesSupervision supervision, IConfiguration configuration, TimeProvider? horloge = null)
    : EchangePlanifie(catalogue, commune, journal, supervision, configuration, CleGreffes, horloge)
{
    private const string Section = "Echanges:EnvoiExperian";
    public const string CleGreffes = Section + ":Greffes", CleHeure = Section + ":Heure", CleMode = Section + ":Mode", CleMotDePasse = Section + ":MotDePasse", CleDernierNumero = Section + ":DernierNumero",
        NomTraitement = "echanges-envoi-experian", ChargeEmettre = "emettre";

    public override string Nom => NomTraitement;

    protected override async Task<IReadOnlyList<string>> DuesAsync(FicheGreffe greffe, SqlConnection cn, DateTime local, CancellationToken ct)
    {
        var heure = Heure(CleHeure, new TimeSpan(21, 0, 0));
        if (!Dans(local.TimeOfDay, heure, heure + TimeSpan.FromMinutes(60))) return [];
        await using var cmd = new SqlCommand("SELECT CASE WHEN EXISTS (SELECT 1 FROM edi.FichierSortant WHERE CodeEdi = @edi AND Nom LIKE @nom) THEN 1 ELSE 0 END", cn);
        cmd.Parameters.AddWithValue("@edi", EnvoiExperian.Code);
        cmd.Parameters.AddWithValue("@nom", $"{greffe.Code}[_]{local:yyyyMMdd}%");
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture) == 1 ? [] : [ChargeEmettre];
    }

    protected override async Task<IReadOnlyList<string>> JouerAsync(string greffe, string charge, SqlConnection cn, CancellationToken ct)
    {
        if (charge != ChargeEmettre) throw ChargeInconnue(charge);
        string Obligatoire(string cle) => Configuration[cle] is { Length: > 0 } v ? v.Trim() : throw new InvalidOperationException($"{CleGreffes} = « {Configuration[CleGreffes]} » : {cle} doit être réglé.");
        var reglages = new EnvoiExperian.Reglages(Obligatoire(CleMotDePasse), Obligatoire(CleMode), Dossier(EnvoiAvisRcsBanqueDeFrance.CleDossierSortie),
            int.TryParse(Configuration[CleDernierNumero], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null);
        await using var baseGreffe = await Catalogue.OuvrirBaseV3Async(greffe, ct);
        return (await EnvoiExperian.EmettreAsync(cn, baseGreffe, greffe, reglages, commune.OuvrirAsync, Maintenant, ct)).Erreurs;
    }
}
