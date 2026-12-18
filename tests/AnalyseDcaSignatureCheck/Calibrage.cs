using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using RigV3.Serveur.Socle.AnalyseDepots;
using RigV3.Serveur.Socle.Greffes;

namespace AnalyseDcaSignatureCheck;

/// <summary>
/// LE CALIBRAGE DU SEUIL DU DETECTEUR DE SIGNATURES, sans etiquetage a la main (lot 15 du plan-d1e0a60a). En LECTURE SEULE :
///   - les depots du banc de fiabilite : demandes DCADEMAT tranchees (etat V, N ou O) creees depuis le --du (2025-01-01 par defaut, comme
///     tests/AnalyseDcaFiabiliteCheck), lues dans RIG_DEV (SQL-DEV\DEV, ApplicationIntent=ReadOnly, LectureV2.ExigerLecture) ; seuls ceux
///     dont le dossier des pieces existe sur le partage (greffe 9995) ont des pages a mesurer ;
///   - leurs pieces, lues comme par le moteur (LecturePdf, pages scannees comprises : OcrPages), et leur classement ;
///   - NEGATIFS : chaque page reconnue SUREMENT (titre lu) comme bilan actif, bilan passif, compte de resultat, ou leurs formes simplifiees,
///     et comme rien d'autre -- aucune signature n'y est attendue ; la meilleure confiance du modele sur la page est une fausse detection si
///     elle passe le seuil ;
///   - POSITIFS : le proces-verbal (piece reconnue comme affectation du resultat) des depots VALIDES (etat V) : sa derniere page, et ce que
///     rend la regle (SignatureDca : une page de cloture ou la signature passe le seuil).
/// Le seuil rendu est le plus petit, au centieme, qui ne retient AUCUN negatif. Chaque page mesuree est ecrite dans le fichier --sortie (JSON),
/// le compte rendu dans --rapport (Markdown). Rien n'est ecrit en base, aucune piece ne quitte le poste.
/// </summary>
internal static class Calibrage
{
    private static readonly (string Serveur, string Base)[] Autorisees = [(@"SQL-DEV\DEV", "RIG_DEV"), (@"SQL-DEV\DEV", "RIG_RECETTE")];

    private static readonly HashSet<NaturePiece> Comptes =
        [NaturePiece.BilanActif, NaturePiece.BilanPassif, NaturePiece.CompteResultat, NaturePiece.BilanSimplifie, NaturePiece.CompteResultatSimplifie];

    /// <summary>Une page mesuree. Role : « comptes » (negatif), « pv-derniere » (derniere page du proces-verbal), « pv-cloture » (page de
    /// cloture du proces-verbal, celle que la regle examine). Mention : la page parle de signature ou de copie certifiee (texte).</summary>
    public sealed record PageMesuree(int Flux, string Etat, string Piece, int Page, string Role, double Meilleure, string? Cadre, string? Raison,
                                     bool Mention, string? Ligne);

    public static async Task<int> LancerAsync(string[] args)
    {
        string serveur = @"SQL-DEV\DEV", @base = "RIG_DEV", sortie = Path.Combine(Path.GetTempPath(), "signature-calibrage.json");
        string? pieces = null, rapport = null, relire = null;
        var du = new DateTime(2025, 1, 1);
        var paralleles = 4;
        for (var i = 1; i < args.Length; i++)
        {
            string V() => ++i < args.Length ? args[i] : throw new ArgumentException($"{args[i - 1]} attend une valeur");
            switch (args[i])
            {
                case "--serveur": serveur = V(); break;
                case "--base": @base = V(); break;
                case "--pieces": pieces = V(); break;
                case "--du": du = DateTime.ParseExact(V(), "yyyy-MM-dd", CultureInfo.InvariantCulture); break;
                case "--paralleles": paralleles = int.Parse(V(), CultureInfo.InvariantCulture); break;
                case "--sortie": sortie = V(); break;
                case "--rapport": rapport = V(); break;
                case "--relire": relire = V(); break;
                default: throw new ArgumentException($"option inconnue : {args[i]}");
            }
        }

        List<PageMesuree> mesures;
        int tranches, joignablesCount;
        if (relire is not null)
        {
            var lu = JsonSerializer.Deserialize<Fichier>(File.ReadAllText(relire)) ?? throw new InvalidDataException(relire);
            (mesures, tranches, joignablesCount, serveur, @base, pieces) = (lu.Pages, lu.Tranches, lu.Joignables, lu.Serveur, lu.Base, lu.Pieces);
        }
        else
        {
            if (!Autorisees.Any(a => a.Serveur.Equals(serveur, StringComparison.OrdinalIgnoreCase) && a.Base.Equals(@base, StringComparison.OrdinalIgnoreCase)))
            {
                Console.WriteLine($"base refusée : {serveur} / {@base}. Le calibrage ne lit que RIG_DEV ou RIG_RECETTE sur SQL-DEV\\DEV — jamais une base de greffe en production.");
                return 2;
            }
            pieces ??= OptionsPieces.ServeurDeFichiersRigV2() is { } s ? Path.Combine(s, OptionsPieces.Partage, "9995") : null;
            if (pieces is null) { Console.WriteLine("aucune racine des pièces (--pieces, ou clé de registre du serveur de fichiers de RIG v2)"); return 2; }
            (mesures, tranches, joignablesCount) = await MesurerAsync(serveur, @base, pieces, du, paralleles);
            File.WriteAllText(sortie, JsonSerializer.Serialize(new Fichier(serveur, @base, pieces, tranches, joignablesCount, mesures), new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"Pages mesurées écrites dans {sortie}.");
        }

        var texte = Rapport(mesures, tranches, joignablesCount, serveur, @base, pieces!, du);
        Console.WriteLine(texte);
        if (rapport is not null) { File.WriteAllText(rapport, texte); Console.WriteLine($"Compte rendu écrit dans {rapport}."); }
        return 0;
    }

    private sealed record Fichier(string Serveur, string Base, string? Pieces, int Tranches, int Joignables, List<PageMesuree> Pages);

    private static async Task<(List<PageMesuree> Pages, int Tranches, int Joignables)> MesurerAsync(string serveur, string @base, string pieces, DateTime du, int paralleles)
    {
        var cs = new SqlConnectionStringBuilder
        {
            DataSource = serveur, InitialCatalog = @base, IntegratedSecurity = true, TrustServerCertificate = true,
            ApplicationIntent = ApplicationIntent.ReadOnly, ConnectTimeout = 15, ApplicationName = "AnalyseDcaSignatureCheck (lecture seule)",
        }.ConnectionString;
        var depots = new List<(int Flux, string Etat)>();
        string schema;
        await using (var cn = new SqlConnection(cs))
        {
            await cn.OpenAsync();
            schema = (string?)await LectureV2.ValeurAsync(cn, "SELECT CASE WHEN OBJECT_ID(N'v2.DEMAT_DCA') IS NOT NULL THEN 'v2' ELSE 'dbo' END", CancellationToken.None) ?? "dbo";
            await using var r = await LectureV2.LireAsync(cn, $"""
                SELECT m.DMTDCA_ID_DMTDCA, d.DMND_ETAT_DEMANDE
                FROM {schema}.DEMANDE AS d JOIN {schema}.DEMAT_DCA AS m ON m.DMTDCA_ID_DMND = d.DMND_ID_DMND
                WHERE d.DMND_CODE_PROSS = 'DCADEMAT' AND d.DMND_ETAT_DEMANDE IN ('V', 'N', 'O') AND d.DMND_DATE_CREATION >= @du
                ORDER BY m.DMTDCA_ID_DMTDCA
                """, CancellationToken.None, new SqlParameter("@du", du));
            while (await r.ReadAsync()) depots.Add((r.GetInt32(0), r.GetString(1).Trim()));
        }
        var joignables = depots.Where(d => Directory.Exists(OptionsPieces.DossierDuFlux(pieces, d.Flux))).ToList();
        Console.WriteLine($"{depots.Count} dépôts DCADEMAT tranchés depuis le {du:dd/MM/yyyy} ; pièces joignables pour {joignables.Count} ({pieces}).");

        var detecteur = new DetecteurSignature(new OptionsSignature());
        if (detecteur.Indisponible() is { } indispo) throw new InvalidOperationException($"détecteur indisponible : {indispo}");
        var options = new OptionsPieces { Racine = Path.GetDirectoryName(pieces), OrigineRacine = "option --pieces du calibrage" };
        var resultat = new ConcurrentBag<PageMesuree>();
        var faits = 0;
        var debut = DateTime.Now;
        await Parallel.ForEachAsync(joignables, new ParallelOptions { MaxDegreeOfParallelism = paralleles }, async (d, ct) =>
        {
            try
            {
                await using var cn = new SqlConnection(cs);
                await cn.OpenAsync(ct);
                var dossier = await DossierDca.LireAsync(cn, d.Flux, ct, schema == "dbo" ? SchemaDca.RigV2 : SchemaDca.V3);
                if (dossier is null) return;
                var lues = await new LecturePdf(pieces, options, (_, _) => Task.FromResult(dossier.Flux.Fichiers)).LireAsync(d.Flux, ct);
                if (lues.Introuvables is not null) return;
                foreach (var m in MesurerFlux(detecteur, d.Flux, d.Etat, dossier, lues, ct)) resultat.Add(m);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Console.WriteLine($"  flux {d.Flux} : {ex.GetType().Name} : {ex.Message}");
            }
            var n = Interlocked.Increment(ref faits);
            if (n % 10 == 0 || n == joignables.Count) Console.WriteLine($"  {n}/{joignables.Count} dépôts ({(DateTime.Now - debut).TotalSeconds:0} s)");
        });
        return ([.. resultat.OrderBy(p => p.Flux).ThenBy(p => p.Piece, StringComparer.Ordinal).ThenBy(p => p.Page).ThenBy(p => p.Role, StringComparer.Ordinal)],
                depots.Count, joignables.Count);
    }

    /// <summary>Les pages mesurees d'un flux : les pages de comptes (negatifs) ; pour un depot valide, la derniere page et les pages de cloture
    /// de son proces-verbal (les memes pieces et pages que SignatureDca.Trancher).</summary>
    private static List<PageMesuree> MesurerFlux(DetecteurSignature detecteur, int flux, string etat, DossierDca dossier, PiecesDuFlux lues, CancellationToken ct)
    {
        var mesures = new List<PageMesuree>();
        foreach (var piece in lues.Pieces.Where(p => p.Illisible is null && ClassementPieces.AnnonceDuNom(p.Fichier, [])?.Retiree != true))
        {
            var aExaminer = new Dictionary<int, List<(string Role, string? Ligne)>>();
            void Ajouter(int page, string role, string? ligne)
            {
                if (!aExaminer.TryGetValue(page, out var l)) aExaminer[page] = l = [];
                l.Add((role, ligne));
            }
            // Negatifs : une page de comptes reconnue surement, et rien d'autre de sur.
            foreach (var g in piece.Reperages.Where(r => r.Sur).GroupBy(r => r.Page))
                if (g.All(r => Comptes.Contains(r.Nature))) Ajouter(g.Key, "comptes", null);
            // Positifs : le proces-verbal d'un depot valide.
            if (etat == "V" && piece.Reperages.Any(r => r.Nature == NaturePiece.AffectationResultat))
            {
                var section = SignatureDca.PagesDeLaNature(piece, NaturePiece.AffectationResultat);
                if (section.Count > 0) Ajouter(section[^1].Numero, "pv-derniere", null);
                foreach (var p in section.Where(p => !p.SansTexte))
                    if (SignatureDca.LigneDeCloture(p.Texte, dossier) is { } ligne) Ajouter(p.Numero, "pv-cloture", ligne);
            }
            if (aExaminer.Count == 0) continue;
            var octets = File.ReadAllBytes(Path.Combine(lues.Emplacement, piece.Fichier));
            foreach (var e in detecteur.Examiner(octets, [.. aExaminer.Keys.Order()], ct))
            {
                var texte = piece.Pages.FirstOrDefault(p => p.Numero == e.Page)?.Texte ?? "";
                var meilleur = e.Cadres.FirstOrDefault();
                foreach (var (role, ligne) in aExaminer[e.Page])
                    mesures.Add(new PageMesuree(flux, etat, piece.Fichier, e.Page, role, Math.Round(e.Meilleure, 4), meilleur?.Cadre, e.Raison, Mention(texte), ligne));
            }
        }
        return mesures;
    }

    /// <summary>La page dit-elle qu'elle est signee ou certifiee (texte) ? « signé », « signature », « certifié(s) conforme(s) », « copie
    /// certifiée conforme ». Indicatif : une mention dessinee ou scannee (image) n'est pas dans le texte.</summary>
    public static bool Mention(string texte)
    {
        var n = ClassementPieces.Normaliser(texte);
        return n.Contains("signe", StringComparison.Ordinal) || n.Contains("signature", StringComparison.Ordinal)
               || (n.Contains("certifi", StringComparison.Ordinal) && n.Contains("conform", StringComparison.Ordinal));
    }

    /// <summary>Le plus petit seuil, au centieme, strictement au-dessus de toutes les confiances <paramref name="negatifs"/>.</summary>
    public static double SeuilSansFausseDetection(IEnumerable<double> negatifs)
    {
        var max = negatifs.DefaultIfEmpty(0).Max();
        // k / 100 > max : le plus petit k entier (1e-9 absorbe l'arrondi binaire de 0,92 x 100).
        return Math.Round((Math.Floor(max * 100 + 1e-9) + 1) / 100, 2);
    }

    private static string P(int n, int sur) => sur == 0 ? "—" : $"{(100.0 * n / sur).ToString("0.#", CultureInfo.GetCultureInfo("fr-FR"))} % ({n}/{sur})";
    private static string C(double c) => c.ToString("0.000", CultureInfo.InvariantCulture);

    private static string Rapport(List<PageMesuree> pages, int tranches, int joignables, string serveur, string @base, string pieces, DateTime du)
    {
        var comptes = pages.Where(p => p.Role == "comptes" && p.Raison is null).ToList();
        var nonExaminees = pages.Count(p => p.Raison is not null);
        var seuil = SeuilSansFausseDetection(comptes.Select(p => p.Meilleure));
        var comptesSansMention = comptes.Where(p => !p.Mention).ToList();
        var seuilSansMention = SeuilSansFausseDetection(comptesSansMention.Select(p => p.Meilleure));
        var calibre = OptionsSignature.SeuilCalibre;

        // Les proces-verbaux des depots valides : un par (flux, piece).
        var pv = pages.Where(p => p.Role is "pv-derniere" or "pv-cloture").GroupBy(p => (p.Flux, p.Piece)).ToList();
        var depotsPv = pv.Select(g => g.Key.Flux).Distinct().ToList();
        bool TrouveDerniere(int flux, double s) => pv.Where(g => g.Key.Flux == flux).Any(g => g.Any(p => p.Role == "pv-derniere" && p.Raison is null && p.Meilleure >= s));
        bool TrouveRegle(int flux, double s) => pv.Where(g => g.Key.Flux == flux).Any(g => g.Any(p => p.Role == "pv-cloture" && p.Raison is null && p.Meilleure >= s));
        var avecCloture = depotsPv.Count(f => pv.Where(g => g.Key.Flux == f).Any(g => g.Any(p => p.Role == "pv-cloture")));

        var t = new StringBuilder();
        t.AppendLine($"# Calibrage du détecteur de signatures — {DateTime.Now:yyyy-MM-dd HH:mm}");
        t.AppendLine();
        t.AppendLine($"Modèle : `{OptionsSignature.FichierModele}` (SHA-256 `{OptionsSignature.EmpreinteModele}`). Lecture seule : {serveur} / {@base}, pièces `{pieces}`.");
        t.AppendLine($"Dépôts : {tranches} demandes DCADEMAT tranchées (V, N, O) créées depuis le {du:dd/MM/yyyy} ; pièces joignables pour {joignables}. Pages non examinées (rendu ou modèle) : {nonExaminees}.");
        t.AppendLine();
        t.AppendLine("## Fausses détections : pages de bilan et de compte de résultat (aucune signature attendue)");
        t.AppendLine();
        // Une page recopiee par RIG v2 dans le fichier qu'il assemble (« 1-Bilan Complet.pdf ») est rendue a l'identique : meme confiance, meme cadre.
        var distinctes = comptes.Select(p => (p.Flux, p.Meilleure, p.Cadre)).Distinct().Count();
        t.AppendLine($"- Pages mesurées : {comptes.Count} ({comptes.Select(p => p.Flux).Distinct().Count()} dépôts), soit {distinctes} pages distinctes "
                     + "(une page recopiée par RIG v2 dans « 1-Bilan Complet.pdf » compte une fois) ; "
                     + $"{comptes.Count - comptesSansMention.Count} dont le texte parle de signature ou de copie certifiée.");
        t.AppendLine($"- Plus haute confiance : {C(comptes.Select(p => p.Meilleure).DefaultIfEmpty(0).Max())} → seuil sans aucune fausse détection : **{C(seuil)}**.");
        t.AppendLine($"- Sans les pages qui parlent de signature : plus haute confiance {C(comptesSansMention.Select(p => p.Meilleure).DefaultIfEmpty(0).Max())} → seuil {C(seuilSansMention)}.");
        t.AppendLine($"- Au seuil du code (`OptionsSignature.SeuilCalibre` = {C(calibre)}) : **{comptes.Count(p => p.Meilleure >= calibre)} fausse(s) détection(s)** sur {comptes.Count} pages.");
        t.AppendLine();
        t.AppendLine("Les plus hautes confiances sur ces pages :");
        t.AppendLine();
        t.AppendLine("| Confiance | Flux | Pièce | Page | Texte parle de signature | Cadre |");
        t.AppendLine("|---:|---:|---|---:|---|---|");
        foreach (var p in comptes.OrderByDescending(p => p.Meilleure).Take(15))
            t.AppendLine($"| {C(p.Meilleure)} | {p.Flux} | {p.Piece} | {p.Page} | {(p.Mention ? "oui" : "non")} | {p.Cadre} |");
        t.AppendLine();
        t.AppendLine("Répartition des confiances (pages de comptes) :");
        t.AppendLine();
        foreach (var b in new[] { 0.1, 0.3, 0.5, 0.7, 0.8, 0.85, 0.9, 0.95 })
            t.AppendLine($"- ≥ {C(b)} : {comptes.Count(p => p.Meilleure >= b)} page(s)");
        t.AppendLine();
        t.AppendLine("## Ce qui est trouvé : procès-verbaux des dépôts validés");
        t.AppendLine();
        t.AppendLine($"- Dépôts validés (V) avec un procès-verbal reconnu dans leurs pièces : {depotsPv.Count} ; avec une page de clôture lue (formule de clôture) : {avecCloture}.");
        foreach (var s in new[] { calibre, seuil }.Distinct())
        {
            t.AppendLine($"- Au seuil {C(s)} : signature détectée sur la DERNIÈRE page du procès-verbal : {P(depotsPv.Count(f => TrouveDerniere(f, s)), depotsPv.Count)} ; "
                         + $"**règle du lot (page de clôture, rend « Conforme ») : {P(depotsPv.Count(f => TrouveRegle(f, s)), depotsPv.Count)}**.");
        }
        t.AppendLine();
        t.AppendLine("Répartition (meilleure confiance sur les pages de clôture, par dépôt validé) :");
        t.AppendLine();
        var parDepot = depotsPv.Select(f => pv.Where(g => g.Key.Flux == f).SelectMany(g => g).Where(p => p.Role == "pv-cloture" && p.Raison is null)
                                              .Select(p => p.Meilleure).DefaultIfEmpty(-1).Max()).ToList();
        t.AppendLine($"- sans page de clôture lue : {parDepot.Count(x => x < 0)}");
        foreach (var b in new[] { 0.1, 0.3, 0.5, 0.7, 0.8, 0.85, 0.9, 0.95 })
            t.AppendLine($"- ≥ {C(b)} : {parDepot.Count(x => x >= b)}");
        return t.ToString();
    }
}
