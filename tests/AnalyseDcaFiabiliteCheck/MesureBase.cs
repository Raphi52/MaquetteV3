using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using RigV3.Base;
using RigV3.Serveur.Socle.AnalyseDepots;
using RigV3.Serveur.Socle.Greffes;

namespace AnalyseDcaFiabiliteCheck;

/// <summary>
/// LA MESURE SUR UNE BASE DE DEV, en LECTURE SEULE (chaque requete passe LectureV2.ExigerLecture, connexions ApplicationIntent=ReadOnly).
///   - Les DECISIONS et l'IA de RIG v2 : la base source (RIG_DEV sur SQL-DEV\DEV par defaut ; une base V3, qui lit les memes tables par son
///     schema v2, convient aussi) -- les demandes DCADEMAT de la periode a l'etat V, N ou O, leur ligne DEMAT_DCA (DMTDCA_JSON_IA) et les
///     motifs de leurs evenements attendus (EVENEMENT_ATTENDU -> MOTIF_EVENEMENT, ecrits par ReclamationRefusV2.EcrireAsync).
///   - Le MOTEUR V3 : il lit le dossier (DossierDca.LireAsync) dans la base V3 de la copie de dev de RIG_DEV
///     (%LOCALAPPDATA%\RigV3\donnees-dev.json, rec.* et v2.*) quand elle a le flux, sinon -- la copie est REDUITE : 492 flux -- dans la base
///     source elle-meme (RIG_DEV, tables dbo.* : reglage SchemaDca.RigV2, lot 8) ; « --dossiers v3 » ou « --dossiers source » impose l'une
///     des deux. La copie est aussi INCOMPLETE (lot 9) : le dossier de chaque flux qu'elle connait est relu dans les deux bases
///     (ComparerCopieAsync) ; en mode auto, un dossier auquel il manque dans la copie ce que la source a (fiche societe INSCRIT_PM, capital,
///     exercices, dirigeants) est lu dans la source ; en mode v3, il est lu dans la copie et marque « copie de dev incomplète ». Il tourne
///     sur les depots dont les pieces sont joignables, ceux qu'a juges RIG v2 et ceux de la copie V3 (etage 1 seul sans pieces). Les pieces
///     sont lues sur le partage (LecturePdf, pages scannees comprises : OcrPages, lot 7) ; les noms declares sont ceux du dossier deja lu
///     (FluxDca.Fichiers). Sans lecture IA : la porte reste fermee, aucune piece ne part nulle part ; l'etage 2 est
///     « non juge ». Les avis des greffiers sont dans la base V3 (soc.*).
///   - AUCUNE BASE DE GREFFE EN PRODUCTION : seuls RIG_DEV / RIG_RECETTE sur SQL-DEV\DEV et le serveur SQL local des bancs sont acceptes.
/// </summary>
internal static class MesureBase
{
    /// <summary>Ou le moteur lit les dossiers : la copie V3 quand elle a le flux, sinon la base source (auto) ; ou l'une des deux seulement.</summary>
    public enum SourceDossiers { Auto, V3, Source }

    /// <param name="Signature">Le detecteur local de signatures (lot 15) donne au moteur, ou null (eteint) ; <paramref name="DescriptionSignature"/> :
    /// ce que le rapport en dit.</param>
    public sealed record Options(string Serveur, string Base, string? BaseV3, string? Pieces, DateTime Du, DateTime Au, int? MaxV3, bool SansV3,
                                 int Paralleles, SourceDossiers Dossiers = SourceDossiers.Auto, DetecteurSignature? Signature = null,
                                 string? DescriptionSignature = null);

    /// <summary>Les bases de dev ou la mesure a le droit de lire (memoire d'equipe, acces SQL des agents ; regles du plan-d1e0a60a).</summary>
    private static readonly (string Serveur, string? Base)[] Autorisees =
    [
        (@"SQL-DEV\DEV", "RIG_DEV"), (@"SQL-DEV\DEV", "RIG_RECETTE"), ("127.0.0.1,14330", null), ("localhost,14330", null),
    ];

    /// <summary>Null si (<paramref name="serveur"/>, <paramref name="base"/>) est une base de dev autorisee ; sinon la raison du refus.</summary>
    public static string? Refus(string serveur, string @base)
        => Autorisees.Any(a => a.Serveur.Equals(serveur.Trim(), StringComparison.OrdinalIgnoreCase)
                               && (a.Base is null || a.Base.Equals(@base.Trim(), StringComparison.OrdinalIgnoreCase)))
            ? null
            : $"base refusée : {serveur} / {@base} n'est pas une base de dev. La mesure ne lit que RIG_DEV ou RIG_RECETTE (SQL-DEV\\DEV) et le serveur SQL local des bancs (127.0.0.1,14330) — jamais une base de greffe en production.";

    private static string Nombre(int n) => n.ToString("#,0", CultureInfo.GetCultureInfo("fr-FR")).Replace('\u202f', ' ').Replace('\u00a0', ' ');

    private static bool Local(string serveur) => serveur.Trim().EndsWith(",14330", StringComparison.Ordinal);

    private static string Connexion(string serveur, string @base)
    {
        // Le serveur local des bancs a son compte SQL (BaseJetable.ServeurDesBancs, qui refuse tout serveur distant) ; SQL-DEV\DEV : Windows.
        var b = Local(serveur) ? new SqlConnectionStringBuilder(BaseJetable.ServeurDesBancs())
                               : new SqlConnectionStringBuilder { DataSource = serveur, IntegratedSecurity = true, TrustServerCertificate = true };
        b.InitialCatalog = @base;
        b.ApplicationIntent = ApplicationIntent.ReadOnly;
        b.ConnectTimeout = 15;
        b.ApplicationName = "AnalyseDcaFiabiliteCheck (lecture seule)";
        return b.ConnectionString;
    }

    private sealed record DonneesDev(string Serveur, string BaseV3, string Greffe, string? Source, DateTime? PrepareesLe);

    /// <summary>La base V3 de la copie de dev (donnees-dev.ps1), si elle est preparee sur ce poste.</summary>
    public static (string Base, string Description)? BaseV3DeDev()
    {
        // RIGV3_DONNEES_DEV : un autre jeu (une copie jetable deja migree et importee), pour ne pas jouer une migration sur la base partagee.
        var f = Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is { Length: > 0 } autre ? autre
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        if (!File.Exists(f)) return null;
        var d = JsonSerializer.Deserialize<DonneesDev>(File.ReadAllText(f), Json.Options);
        return d is null ? null : (d.BaseV3, $"copie de dev de {d.Source} préparée le {d.PrepareesLe:dd/MM/yyyy}");
    }

    public sealed record Resultat(List<DossierMesure> Depots, Contexte Contexte);

    public static async Task<Resultat> MesurerAsync(Options o, Correspondances table, CancellationToken ct)
    {
        var source = Connexion(o.Serveur, o.Base);
        await using var cn = new SqlConnection(source);
        await cn.OpenAsync(ct);
        var schema = (string?)await LectureV2.ValeurAsync(cn, "SELECT CASE WHEN OBJECT_ID(N'v2.DEMAT_DCA') IS NOT NULL THEN 'v2' ELSE 'dbo' END", ct) ?? "dbo";
        var periode = new[] { new SqlParameter("@du", o.Du), new SqlParameter("@au", o.Au) };
        SqlParameter[] Periode() => [.. periode.Select(p => new SqlParameter(p.ParameterName, p.Value))];

        // 1. Les depots tranches et l'analyse de RIG v2.
        var depots = new List<(int Flux, int Demande, string Etat, string? JsonIa)>();
        await using (var r = await LectureV2.LireAsync(cn, $"""
            SELECT m.DMTDCA_ID_DMTDCA, d.DMND_ID_DMND, d.DMND_ETAT_DEMANDE, CONVERT(nvarchar(max), m.DMTDCA_JSON_IA) AS JsonIa
            FROM {schema}.DEMANDE AS d JOIN {schema}.DEMAT_DCA AS m ON m.DMTDCA_ID_DMND = d.DMND_ID_DMND
            WHERE d.DMND_CODE_PROSS = 'DCADEMAT' AND d.DMND_ETAT_DEMANDE IN ('V', 'N', 'O')
              AND d.DMND_DATE_CREATION >= @du AND d.DMND_DATE_CREATION < @au
            ORDER BY m.DMTDCA_ID_DMTDCA
            """, ct, Periode()))
            while (await r.ReadAsync(ct))
                depots.Add((r.GetInt32(0), r.GetInt32(1), r.GetString(2).Trim(), r.IsDBNull(3) ? null : r.GetString(3)));
        Console.WriteLine($"{depots.Count} dépôts DCADEMAT tranchés lus dans {o.Serveur} / {o.Base} (tables {schema}.*).");

        // 1 bis. TOUTES les reponses de l'IA de RIG v2 en base, tranchees ou non : un controle que RIG v2 ne rend que sur un depot pas encore traite
        //        (DMTDCA_DATE_TRAITEMENT_RIG vide) n'a aucune verite a mesurer, mais il existe : le rapport le liste parmi les absents du moteur V3.
        var tranchesFlux = depots.Select(d => d.Flux).ToHashSet();
        var toutes = new List<ReponseV2>();
        await using (var r = await LectureV2.LireAsync(cn, $"""
            SELECT m.DMTDCA_ID_DMTDCA, CONVERT(nvarchar(max), m.DMTDCA_JSON_IA) FROM {schema}.DEMAT_DCA AS m
            WHERE m.DMTDCA_JSON_IA IS NOT NULL AND LEN(CONVERT(nvarchar(max), m.DMTDCA_JSON_IA)) > 0 ORDER BY m.DMTDCA_ID_DMTDCA
            """, ct))
            while (await r.ReadAsync(ct))
                if (AnalyseV2.Lire(r.GetString(1), table) is { } a) toutes.Add(new ReponseV2(r.GetInt32(0), tranchesFlux.Contains(r.GetInt32(0)), a));
        Console.WriteLine($"{toutes.Count} réponses de l'IA de RIG v2 lues en base (tranchées ou non).");

        // 2. Leurs motifs (un meme motif recopie sur deux evenements ne compte qu'une fois).
        var motifs = new Dictionary<int, List<Motif>>();
        await using (var r = await LectureV2.LireAsync(cn, $"""
            SELECT e.EVNAT_ID_DMND, ISNULL(mo.MTFEV_CODE_MOTIF, ''), ISNULL(mo.MTFEV_TEXTE_MOTIF, '')
            FROM {schema}.EVENEMENT_ATTENDU AS e
            JOIN {schema}.MOTIF_EVENEMENT AS mo ON mo.MTFEV_ID_EVNAT = e.EVNAT_ID_EVNAT
            JOIN {schema}.DEMANDE AS d ON d.DMND_ID_DMND = e.EVNAT_ID_DMND
            WHERE d.DMND_CODE_PROSS = 'DCADEMAT' AND d.DMND_ETAT_DEMANDE IN ('V', 'N', 'O')
              AND d.DMND_DATE_CREATION >= @du AND d.DMND_DATE_CREATION < @au
            ORDER BY e.EVNAT_ID_DMND, e.EVNAT_ID_EVNAT, mo.MTFEV_NUM_ORDRE, mo.MTFEV_ID_MTFEV
            """, ct, Periode()))
            while (await r.ReadAsync(ct))
            {
                var m = new Motif(r.GetString(1).Trim(), r.GetString(2).Trim());
                var liste = motifs.TryGetValue(r.GetInt32(0), out var l) ? l : motifs[r.GetInt32(0)] = [];
                if (!liste.Contains(m)) liste.Add(m);
            }

        // 3. La base V3 : le moteur, et les avis des greffiers.
        var remarques = new List<string>();
        var baseV3 = o.SansV3 ? null : o.BaseV3 ?? BaseV3DeDev()?.Base;
        var copieV3 = baseV3 is null ? null : $"127.0.0.1,14330 / {baseV3}{(o.BaseV3 is null && BaseV3DeDev() is { } dev ? $" ({dev.Description})" : "")}";
        var descriptionV3 = o.SansV3 ? "non jouée (option --sans-v3)"
                          : o.Dossiers == SourceDossiers.V3 ? copieV3 ?? "aucune base V3 (ni --base-v3, ni copie de dev préparée) : moteur V3 non mesuré"
                          : o.Dossiers == SourceDossiers.Source || copieV3 is null ? $"{o.Serveur} / {o.Base} (tables {schema}.*, lecture seule)"
                          : $"{copieV3} quand elle a le flux, sinon {o.Serveur} / {o.Base} (tables {schema}.*, lecture seule)";
        var avis = new Dictionary<int, List<AvisGreffier>>();
        var presentsV3 = new HashSet<int>();
        string? v3 = null;
        if (baseV3 is not null)
        {
            v3 = Connexion("127.0.0.1,14330", baseV3);
            await using var c3 = new SqlConnection(v3);
            await c3.OpenAsync(ct);
            // Les flux que la base V3 connait : une copie de dev peut etre REDUITE (donnees-dev.ps1 ne recopie qu'une partie des lignes).
            await using (var r = await LectureV2.LireAsync(c3, "SELECT DMTDCA_ID_DMTDCA FROM v2.DEMAT_DCA", ct))
                while (await r.ReadAsync(ct)) presentsV3.Add(r.GetInt32(0));
            var communs = depots.Count(d => presentsV3.Contains(d.Flux));
            if (communs < depots.Count)
                remarques.Add($"La copie V3 lue ne connaît que {Nombre(communs)} des {Nombre(depots.Count)} dépôts tranchés de la période ({Nombre(presentsV3.Count)} flux DEMAT_DCA en tout)"
                              + (o.Dossiers switch
                                 {
                                     SourceDossiers.V3 => " : le moteur V3 n'est mesuré que sur ceux-là (option --dossiers v3).",
                                     SourceDossiers.Source => $" ; le moteur lit tous les dossiers dans {o.Serveur} / {o.Base} (tables {schema}.*, lecture seule, option --dossiers source).",
                                     _ => $" : le moteur lit les autres dossiers dans {o.Serveur} / {o.Base} (tables {schema}.*, lecture seule).",
                                 }));
            if (await LectureV2.ValeurAsync(c3, "SELECT CASE WHEN OBJECT_ID(N'soc.AvisAnalyseDepot') IS NOT NULL THEN 1 ELSE 0 END", ct) is 1)
            {
                await using var r = await LectureV2.LireAsync(c3, """
                    SELECT a.IdFlux, a.Resultats, v.Controle, v.DAccord, v.IdAnalyse, v.Agent
                    FROM soc.AvisAnalyseDepot AS v JOIN soc.AnalyseDepot AS a ON a.Id = v.IdAnalyse
                    WHERE v.RemplaceLe IS NULL
                    ORDER BY v.DonneLe, v.Id
                    """, ct);
                while (await r.ReadAsync(ct))
                {
                    var controle = r.GetString(2);
                    // Un avis d'essai (correspondances.json, « avisEcartes ») n'est pas une decision de greffier : il ne fait pas foi.
                    if (table.Ecarte(r.GetInt32(4), controle, r.GetString(5)) is { } ecarte)
                    {
                        remarques.Add($"Avis écarté de la référence : analyse n° {ecarte.IdAnalyse}, contrôle `{ecarte.Controle}`, agent {ecarte.Agent} — {ecarte.Pourquoi}.");
                        continue;
                    }
                    if (VerdictDans(r.IsDBNull(1) ? null : r.GetString(1), controle) is not { } verdict) continue;
                    var liste = avis.TryGetValue(r.GetInt32(0), out var l) ? l : avis[r.GetInt32(0)] = [];
                    liste.Add(new AvisGreffier(controle, r.GetBoolean(3), verdict));
                }
            }
            else remarques.Add("La base V3 n'a pas encore les tables des avis (`soc.AvisAnalyseDepot`, migration SOC-026) : aucun avis lu.");
        }

        // 4. Les pieces joignables : un dossier par flux, nomme par son id sur 10 chiffres (OptionsPieces.DossierDuFlux).
        var joignables = new HashSet<int>();
        string descriptionPieces;
        if (o.Pieces is null) descriptionPieces = "aucune racine (ni --pieces, ni clé de registre du serveur de fichiers de RIG v2)";
        else
        {
            try
            {
                foreach (var dossier in Directory.EnumerateDirectories(o.Pieces))
                    if (int.TryParse(Path.GetFileName(dossier), NumberStyles.None, CultureInfo.InvariantCulture, out var id)) joignables.Add(id);
                descriptionPieces = $"`{o.Pieces}` ({joignables.Count} dossiers de flux)";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                descriptionPieces = $"`{o.Pieces}` injoignable : {ex.Message}";
            }
        }

        // 5. Le moteur V3, depot par depot, sur son perimetre : pieces joignables, juges par RIG v2, presents dans la copie V3. Ceux qu'a
        //    juges RIG v2 d'abord (le tableau commun), puis ceux dont les pieces sont joignables, puis les plus recents.
        var analyses = new ConcurrentDictionary<int, (Analyse? Analyse, string? Absente)>();
        var capitalAbsent = new ConcurrentDictionary<int, string>();
        var schemaSource = schema == "dbo" ? SchemaDca.RigV2 : SchemaDca.V3;
        // La copie V3 relue contre la source sur les flux qu'elle connait : ce qui lui manque decide, en mode auto, ou lire le dossier.
        var manques = new Dictionary<int, ManqueCopie>();
        CopieComparee? copieComparee = null;
        if (v3 is not null && !o.SansV3)
        {
            var aComparer = depots.Where(d => presentsV3.Contains(d.Flux)).Select(d => d.Flux).ToList();
            foreach (var flux in aComparer)
                if (await ComparerCopieAsync(v3, source, schema, schemaSource, flux, ct) is { } m) manques[flux] = m;
            var incompletes = manques.Values.Where(m => m.Manques.Count > 0).Select(m => m.Flux).ToList();
            var consequence = incompletes.Count == 0 ? ""
                : o.Dossiers switch
                {
                    SourceDossiers.Source => $"Ici, tous les dossiers sont lus dans {o.Serveur} / {o.Base} (option --dossiers source) : ces manques ne pèsent pas sur la mesure.",
                    SourceDossiers.V3 => $"Ici, ces {Nombre(incompletes.Count)} dossiers sont lus quand même dans la copie (option --dossiers v3) : leurs « je ne sais pas » qui en viennent ont pour cause **« copie de dev incomplète »**, pas la règle (colonne dédiée ci-dessous).",
                    _ => $"Ici (mode auto), ces {Nombre(incompletes.Count)} dossiers sont lus dans {o.Serveur} / {o.Base}, base d'origine de la copie (lecture seule, comme les {Nombre(depots.Count(d => !presentsV3.Contains(d.Flux)))} dépôts que la copie n'a pas) ; les {Nombre(aComparer.Count - incompletes.Count)} autres, complets, dans la copie. Flux relus dans la source : {string.Join(", ", incompletes.Order())}.",
                };
            copieComparee = new CopieComparee(aComparer.Count, [.. manques.Values.OrderBy(m => m.Dossier).ThenBy(m => m.Flux)], consequence);
            Console.WriteLine($"Copie V3 relue contre la source sur {aComparer.Count} flux : {incompletes.Count} dossier(s) incomplet(s) dans la copie.");
        }
        bool Incomplet(int flux) => manques.TryGetValue(flux, out var m) && m.Manques.Count > 0;
        bool DansV3(int flux) => v3 is not null && o.Dossiers != SourceDossiers.Source && presentsV3.Contains(flux)
                                 && (o.Dossiers == SourceDossiers.V3 || !Incomplet(flux));
        bool Lisible(int flux) => DansV3(flux) || o.Dossiers != SourceDossiers.V3;
        var luesV3 = 0;
        var luesSource = 0;
        if (!o.SansV3)
        {
            var perimetre = depots.Where(d => joignables.Contains(d.Flux) || d.JsonIa is not null || presentsV3.Contains(d.Flux)).ToList();
            foreach (var d in perimetre.Where(d => !Lisible(d.Flux))) analyses[d.Flux] = (null, "absent de la base V3 (option --dossiers v3)");
            var jouables = perimetre.Where(d => Lisible(d.Flux)).ToList();
            var ordre = jouables.OrderByDescending(d => d.JsonIa is not null).ThenByDescending(d => joignables.Contains(d.Flux)).ThenByDescending(d => d.Flux)
                                .Select(d => d.Flux).Take(o.MaxV3 ?? int.MaxValue).ToList();
            var options = new OptionsPieces { Racine = o.Pieces is null ? null : Path.GetDirectoryName(o.Pieces), OrigineRacine = "option --pieces du banc" };
            var faits = 0;
            var debut = DateTime.Now;
            await Parallel.ForEachAsync(ordre, new ParallelOptions { MaxDegreeOfParallelism = o.Paralleles, CancellationToken = ct }, async (flux, c) =>
            {
                var dansV3 = DansV3(flux);
                try
                {
                    await using var cn3 = new SqlConnection(dansV3 ? v3 : source);
                    await cn3.OpenAsync(c);
                    var dossier = await DossierDca.LireAsync(cn3, flux, c, dansV3 ? SchemaDca.V3 : schemaSource);
                    if (dossier is null) analyses[flux] = (null, dansV3 ? "absent de la base V3" : "absent de la base source");
                    else
                    {
                        if (dansV3) Interlocked.Increment(ref luesV3); else Interlocked.Increment(ref luesSource);
                        if (dossier.Dossier is { Capital: null } rcs) capitalAbsent[flux] = NatureCapitalAbsent(rcs);
                        // Les pieces : seulement si le dossier du flux existe (sinon « etage 1 seul », sans appel au partage).
                        ILecteurPieces? lecteur = o.Pieces is not null && joignables.Contains(flux)
                            ? new LecturePdf(o.Pieces, options, (_, _) => Task.FromResult(dossier.Flux.Fichiers))
                            : new PiecesAbsentes(o.Pieces);
                        analyses[flux] = (await new MoteurAnalyse(lecteur, null, QuestionsDca.Controles, signature: o.Signature).AnalyserAsync(dossier, c), null);
                    }
                }
                catch (SqlException ex) { analyses[flux] = (null, $"lecture de la base {(dansV3 ? "V3" : "source")} en erreur : {Texte.Court(ex.Message, 120)}"); }
                var n = Interlocked.Increment(ref faits);
                if (n % 25 == 0 || n == ordre.Count) Console.WriteLine($"  moteur V3 : {n}/{ordre.Count} dépôts ({(DateTime.Now - debut).TotalSeconds:0} s)");
            });
            remarques.Add($"Périmètre du moteur V3 : les dépôts dont les pièces sont joignables, ceux qu'a jugés l'IA de RIG v2 et ceux de la copie V3 — {Nombre(perimetre.Count)} dépôts ; "
                          + $"dossiers lus dans la copie V3 : {Nombre(luesV3)}, dans {o.Serveur} / {o.Base} (tables {schema}.*) : {Nombre(luesSource)}.");
            if (copieComparee is { Incompletes.Count: > 0 } cc)
                remarques.Add($"**Copie V3 de dev incomplète** : relue contre {o.Serveur} / {o.Base} sur ses {Nombre(cc.FluxCompares)} dépôts, il lui manque pour {Nombre(cc.Incompletes.Count)} d'entre eux ce que la source a — détail, et ce que la mesure en fait, dans « Pourquoi le moteur V3 ne sait pas ».");
            if (o.MaxV3 is { } max && max < jouables.Count)
                remarques.Add($"Moteur V3 joué sur {ordre.Count} dépôts seulement (option --max-v3) : ceux qu'a jugés RIG v2 d'abord, puis ceux dont les pièces sont joignables, puis les plus récents.");
        }

        var mesures = depots.Select(d =>
        {
            var decision = new DecisionGreffier(d.Flux, d.Etat, motifs.GetValueOrDefault(d.Demande) ?? [], avis.GetValueOrDefault(d.Flux) ?? []);
            var (analyse, absente) = analyses.TryGetValue(d.Flux, out var a) ? a
                                   : (null, o.SansV3 ? "moteur V3 non joué (option --sans-v3)" : o.MaxV3 is null ? "hors du périmètre du moteur V3" : "hors du périmètre ou du plafond --max-v3");
            var incomplet = analyse is not null && DansV3(d.Flux) && Incomplet(d.Flux) ? string.Join(", ", manques[d.Flux].Manques) : null;
            return new DossierMesure(decision, AnalyseV2.Lire(d.JsonIa, table), analyse, absente, incomplet, capitalAbsent.GetValueOrDefault(d.Flux));
        }).ToList();

        var contexte = new Contexte(DateTime.Now, "mesure sur base", $"{o.Serveur} / {o.Base} (lecture seule, tables {schema}.*)",
            $"demandes DCADEMAT créées du {o.Du:dd/MM/yyyy} au {o.Au.AddDays(-1):dd/MM/yyyy}", descriptionV3, descriptionPieces,
            "non branchée (porte fermée par défaut : aucune pièce n'est envoyée) — un contrôle de lecture que le code n'a pas tenté est « non jugé » ; une lecture tentée par le code sans conclusion est un « je ne sais pas » (dca-1.9.0)",
            depots.Count(d => d.Etat == "V"), depots.Count(d => d.Etat == "N"), depots.Count(d => d.Etat == "O"), depots.Count(d => d.JsonIa is not null),
            analyses.Values.Count(a => a.Analyse is not null), analyses.Values.Count(a => a.Analyse is { } x && AnalyseV3.PiecesLues(x)),
            analyses.Values.Count(a => a.Analyse is null), depots.Count(d => joignables.Contains(d.Flux)), avis.Values.Sum(l => l.Count), remarques,
            copieComparee, toutes, o.DescriptionSignature, [.. depots.Where(d => DansV3(d.Flux)).Select(d => d.Flux)]);
        return new Resultat(mesures, contexte);
    }

    /// <summary>
    /// Le dossier du flux <paramref name="flux"/> lu dans la copie V3 de dev ET dans la base source (lecture seule, les memes requetes que le
    /// moteur : DossierDca.LireAsync) : ce qui manque a la copie et que la source a -- dossier RCS, fiche societe (INSCRIT_PM : sans elle,
    /// ni capital, ni cloture statutaire, ni denomination statutaire), montant du capital (CAPITAL.CPTL_MONTANT), exercices, dirigeants -- et
    /// ce qui manque aux deux (le capital d'un dossier qui n'en a pas). Null si l'une des deux bases n'a pas le flux.
    /// </summary>
    private static async Task<ManqueCopie?> ComparerCopieAsync(string copie, string source, string schema, SchemaDca schemaSource, int flux, CancellationToken ct)
    {
        await using var c1 = new SqlConnection(copie);
        await using var c2 = new SqlConnection(source);
        await c1.OpenAsync(ct);
        await c2.OpenAsync(ct);
        if (await DossierDca.LireAsync(c1, flux, ct, SchemaDca.V3) is not { } a || await DossierDca.LireAsync(c2, flux, ct, schemaSource) is not { } b) return null;
        static async Task<int> Fiches(SqlConnection cn, string s, int dossier, CancellationToken ct)
        {
            await using var r = await LectureV2.LireAsync(cn, $"SELECT COUNT(*) FROM {s}.INSCRIT_PM WHERE INSPM_ID_DSRCS = @dossier", ct, new SqlParameter("@dossier", dossier));
            return await r.ReadAsync(ct) ? r.GetInt32(0) : 0;
        }
        var manques = new List<string>();
        var deux = new List<string>();
        if (a.Dossier is null && b.Dossier is not null) manques.Add("aucun dossier RCS");
        if (a.Dossier is { } da && b.Dossier is { } db)
        {
            var sansFiche = await Fiches(c1, "v2", da.Id, ct) == 0 && await Fiches(c2, schema, db.Id, ct) > 0;
            if (sansFiche) manques.Add("aucune fiche société (INSCRIT_PM : ni capital, ni clôture statutaire, ni dénomination statutaire)");
            if (da.Capital is null && db.Capital is not null && !sansFiche) manques.Add("capital sans montant (CAPITAL.CPTL_MONTANT nul ou absent)");
            if (da.Capital is null && db.Capital is null) deux.Add(NatureCapitalAbsent(db));
            if (a.Exercices.Count < b.Exercices.Count) manques.Add($"exercices en moins ({a.Exercices.Count} sur {b.Exercices.Count})");
            if (a.Dirigeants.Count < b.Dirigeants.Count) manques.Add($"dirigeants en moins ({a.Dirigeants.Count} sur {b.Dirigeants.Count})");
        }
        return new ManqueCopie(flux, (b.Dossier ?? a.Dossier)?.Id, manques, deux);
    }

    /// <summary>Pourquoi un dossier n'a pas de montant de capital : un capital variable sans montant (rcs.DossierMorale.EstCapitalVariable = 1,
    /// CPTL_MONTANT nul : dossiers 13105, 80050, 178876 de RIG_DEV le 18/12/2026), ou aucun montant (pas de ligne, ou un montant nul).</summary>
    private static string NatureCapitalAbsent(DossierRcsDca d)
        => d.CapitalVariable ? "capital variable inscrit sans montant (CAPITAL.CPTL_VARIABLE = 1, CPTL_MONTANT nul)" : "aucun montant de capital inscrit (pas de ligne CAPITAL, ou montant nul)";

    /// <summary>Le verdict que rendait, pour <paramref name="controle"/>, l'analyse enregistree (soc.AnalyseDepot.Resultats, JSON camelCase).</summary>
    public static Verdict? VerdictDans(string? resultats, string controle)
    {
        if (string.IsNullOrWhiteSpace(resultats)) return null;
        try
        {
            return JsonNode.Parse(resultats) is JsonArray a
                   && a.OfType<JsonObject>().FirstOrDefault(o => o["id"]?.GetValue<string>() == controle)?["verdict"]?.GetValue<string>() is { } v
                   && Enum.TryParse<Verdict>(v, ignoreCase: true, out var verdict) ? verdict : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return null; }
    }

    /// <summary>Le dossier du flux n'est pas sur le partage : « pièces introuvables », sans aller y regarder une seconde fois.</summary>
    private sealed class PiecesAbsentes(string? racine) : ILecteurPieces
    {
        public Task<PiecesDuFlux> LireAsync(int idFlux, CancellationToken ct)
            => Task.FromResult(racine is null ? PiecesDuFlux.Introuvable("", "aucune racine des pièces")
                                              : PiecesDuFlux.Introuvable(OptionsPieces.DossierDuFlux(racine, idFlux), "dossier absent"));
    }
}
