using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RigV3.Base;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Recopie;
using RigV3.Serveur.Socle.Chaines;
using RigV3.Serveur.Socle.Exploitation;
using RigV3.Serveur.Socle.Greffes;

namespace RigV3.Passage;

/// <summary>La ligne de commande de l'outil (en tete de Program.cs), appelable par le banc sans processus a part.</summary>
public static class LigneDeCommande
{
    /// <param name="coffre">La cle de signature des chaines ; null = le magasin de cles Windows du compte qui lance
    /// l'outil (CoffreClesCng) : lancer le passage sous le compte de service de la partie serveur (SOC-018).</param>
    public static async Task<int> ExecuterAsync(string[] args, TextWriter sortie, ICoffreCles? coffre = null, CancellationToken ct = default)
    {
        Dictionary<string, string> o;
        try { o = Options(args.Skip(args.FirstOrDefault() is "beta" or "certification" ? 2 : 1)); }
        catch (ArgumentException e) { sortie.WriteLine(e.Message); return 3; }
        string? Option(string cle) => o.GetValueOrDefault(cle);
        bool Drapeau(string cle) => o.ContainsKey(cle);

        try
        {
            switch (args.FirstOrDefault())
            {
                case "feu" when Option("commune") is { } commune:
                {
                    // Un greffe, plusieurs (a,b), ou tous ceux qui ne sont pas passes. 0 : tous verts ; 1 : au moins un rouge, chaque manque nomme.
                    var codes = Codes(Option("greffe")) ?? [.. (await CatalogueDe(o, commune).ListerAsync(ct)).Where(f => f.ArchiveLe is null).Select(f => f.Code)];
                    var verts = 0;
                    foreach (var code in codes)
                    {
                        var verdict = await Feu.JugerAsync(OptionsDePassage(o, commune, code, coffre, sortie), ct);
                        sortie.WriteLine(Feu.Texte(code, verdict));
                        // Ce que la V3 ne fera pas seule pour ce greffe : dit, pas bloquant (cela s'allume APRES l'arret de RIG v2).
                        if (Option("reglages") is { } reglages)
                        {
                            var eteints = ReglagesDuSite.Etat(ReglagesDuSite.Configuration(null, reglages), code).Where(e => !e.Allume).Select(e => ReglagesDuSite.NomCourt(e.Cle)).ToList();
                            sortie.WriteLine(eteints.Count == 0 ? "  Echanges et traitements : tous allumes." : $"  Encore eteints ({eteints.Count}, RigV3.Livraison echanges) : {string.Join(", ", eteints)}.");
                        }
                        if (verdict.Vert) verts++;
                    }
                    if (codes.Count != 1) sortie.WriteLine($"{verts} greffe(s) vert(s) sur {codes.Count}.");
                    return verts == codes.Count ? 0 : 1;
                }
                case "passer" or "pieces" or "rouvrir" when Option("commune") is { } commune && Option("greffe") is { } greffe:
                {
                    var options = OptionsDePassage(o, commune, greffe, coffre, sortie);
                    var r = args[0] switch
                    {
                        "passer" => await MoteurPassage.PasserAsync(options, ct),
                        "pieces" => await MoteurPassage.CopierPiecesAsync(options, ct),
                        _ => await MoteurPassage.RouvrirAsync(options, ct),
                    };
                    sortie.WriteLine();
                    sortie.WriteLine(Texte(r));
                    // « pieces » et « rouvrir » laissent le greffe dans RIG v2 : c'est ce qui etait demande (0), sauf erreur.
                    return args[0] != "passer" && r.Issue == IssuesPassage.ResteV2 && r.Erreurs.Count == 0 ? 0 : IssuesPassage.Code(r.Issue);
                }
                case "jour-j" when Option("commune") is { } commune && Option("jour") is { } jour:
                {
                    var plan = await PlanAsync(o, commune, jour, ct);
                    sortie.WriteLine(PlanJourJ.Texte(plan));
                    if (Option("plan") is { } f) File.WriteAllText(f, JsonSerializer.Serialize(plan, RapportPassage.Json));
                    if (plan.SansFuseau.Count > 0) return 1;
                    if (!Drapeau("jouer")) return 0;
                    if (!Drapeau("exploitation")) { sortie.WriteLine("Refuse : le jour J se joue chez Amitel, avec --exploitation."); return 3; }
                    var jourJ = await MoteurRepetition.JouerAsync(new MoteurRepetition.OptionsRepetition(0, plan, l => OptionsDePassage(o, commune, l.Code, coffre, sortie))
                    {
                        EstRepetition = false, AuxHeures = true, DossierRapports = Option("dossier-passages"), Suivre = sortie.WriteLine,
                    }, ct);
                    sortie.WriteLine(MoteurRepetition.Tableau(jourJ.Bases));
                    return jourJ.Bases.All(b => b.Issue == IssuesPassage.Passe) ? 0 : 1;
                }
                case "repeter" when Option("commune") is { } commune && Option("jour") is { } jour && Option("rapport") is { } fichier:
                {
                    var plan = await PlanAsync(o, commune, jour, ct);
                    var echecs = (Option("simuler-echec") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Select(x => x.Split(':')).ToDictionary(x => x[0], x => x.Length > 1 ? x[1] : EtapesPassage.ControleEcarts, StringComparer.Ordinal);
                    var rep = await MoteurRepetition.JouerAsync(new MoteurRepetition.OptionsRepetition(
                        int.Parse(Option("numero") ?? "1", CultureInfo.InvariantCulture), plan, l => OptionsDePassage(o, commune, l.Code, coffre, sortie))
                    {
                        EchecsSimules = echecs, AuxHeures = Drapeau("aux-heures"), DossierRapports = Option("dossier-passages"), Suivre = sortie.WriteLine,
                    }, ct);
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(fichier))!);
                    File.WriteAllText(fichier, rep.EnJson());
                    sortie.WriteLine($"Repetition {rep.Numero} : {rep.Bases.Count} base(s) en {MoteurRepetition.TexteDuree(rep.DureeMs)}, rapport {fichier}");
                    sortie.WriteLine(MoteurRepetition.Tableau(rep.Bases));
                    return 0;
                }
                case "tableau" when Option("dossier") is { } dossier:
                    sortie.WriteLine(MoteurRepetition.Tableau(Directory.GetFiles(dossier, "passage-*.json").Select(RapportPassage.Lire)));
                    return 0;
                case "comparer" when Option("repetitions") is { } chemin:
                {
                    var fichiers = Directory.Exists(chemin) ? Directory.GetFiles(chemin, "*.json") : chemin.Split(',', StringSplitOptions.TrimEntries);
                    var constats = ComparaisonRepetitions.Comparer([.. fichiers.Select(RapportRepetition.Lire)], new ComparaisonRepetitions.Regles
                    {
                        Explications = ComparaisonRepetitions.LireExplications(Option("explications")),
                        Defauts = ComparaisonRepetitions.LireDefauts(Option("defauts")),
                        BasesAttendues = Option("bases")?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [],
                        Nuit = Option("nuit") is { } n ? TimeSpan.FromHours(double.Parse(n, CultureInfo.InvariantCulture)) : TimeSpan.FromHours(10),
                    });
                    return Constats(constats, sortie, "Repetitions conformes : le jour J peut se fixer sur elles.", "Repetitions NON conformes.");
                }
                case "beta" when args.Length > 1 && Option("carnet") is { } carnet && Option("dossier") is { } dossier && Option("commune") is { } commune:
                {
                    var fiches = await CatalogueDe(o, commune).ListerAsync(ct);
                    // Les defauts signales par les agents depuis la V3 (SOC-022 CA06) sont dans la base commune, a cote du catalogue.
                    var d = DossierBeta.Lire(carnet, dossier, Option("bancs") ?? Path.Combine(Directory.GetCurrentDirectory(), "tests"), fiches)
                        with { Signales = await DossierBeta.LireSignalesAsync(commune, ct) };
                    var aujourdhui = Option("aujourdhui") is { } a ? DateOnly.Parse(a, CultureInfo.InvariantCulture) : DateOnly.FromDateTime(DateTime.Today);
                    switch (args[1])
                    {
                        case "demarrer":
                            return Constats(CriteresBeta.Demarrage(d, VersionV3(), aujourdhui), sortie,
                                "Criteres de demarrage remplis : la beta peut demarrer.", "La beta ne demarre pas : un critere manque (SOC-022 CA01).");
                        case "terminer":
                            return Constats(CriteresBeta.Fin(d), sortie,
                                "Criteres de fin remplis : la beta se termine, le jour J des 37 autres peut se fixer.",
                                "La beta ne se termine pas : un critere de fin manque (SOC-022 CA04).");
                        case "defauts":
                            sortie.Write(RegleDefauts.Liste(d.Defauts, d.Signales));
                            return 0;
                    }
                    break;
                }
                case "certification" when args.Length > 1 && args[1] == "suivi" && Option("version") is { } version && Option("fichiers") is { } liste:
                {
                    var registre = Option("registre") is { } f && File.Exists(f)
                        ? JsonSerializer.Deserialize<List<SuiviVersion>>(File.ReadAllText(f), RapportPassage.Json) ?? [] : [];
                    // « @fichier » : la liste dans un fichier, une ligne par chemin (sortie de git diff --name-only) ; sinon a,b,c.
                    // fix-ok: « le fichier s'il existe » lisait Base/migrations/SOC-018_chaines.sql, donne seul depuis la racine du depot, comme
                    // une liste de chemins : suivi accorde a tort (banc SoclePassageCheck, 3e lancement, 2026-11-21) ; d'ou le « @ » explicite.
                    var fichiers = liste.StartsWith('@') ? File.ReadAllLines(liste[1..]) : liste.Split(',', StringSplitOptions.TrimEntries);
                    return Constats([SuiviCertification.Juger(version, fichiers, registre)], sortie, "Livraison permise.", "Livraison refusee.");
                }
                case "formation" when Option("v2") is { } v2 && Option("greffe") is { } greffe:
                {
                    var b = new SqlConnectionStringBuilder(v2) { ApplicationIntent = ApplicationIntent.ReadOnly };
                    if (!Drapeau("exploitation") && !BaseJetable.EstServeurLocal(v2) && b.InitialCatalog is not ("RIG_DEV" or "RIG_RECETTE"))
                    {
                        sortie.WriteLine($"Refuse : {b.DataSource}/{b.InitialCatalog} n'est ni sur ce poste ni RIG_DEV / RIG_RECETTE ; " +
                                         "les bases des greffes se comptent chez Amitel, avec --exploitation.");
                        return 3;
                    }
                    await using var cn = new SqlConnection(b.ConnectionString);
                    await cn.OpenAsync(ct);
                    var g = await ComptageAgents.CompterAsync(cn, greffe, ct);
                    sortie.Write(ComptageAgents.Texte([g]));
                    if (Option("plan") is { } f) File.WriteAllText(f, JsonSerializer.Serialize(ComptageAgents.Plan([g]), RapportPassage.Json));
                    return 0;
                }
            }
        }
        catch (Exception e) when (e is SqlException or InvalidOperationException or IOException or JsonException or FormatException or GreffeInconnu or BaseGreffeInjoignable)
        {
            sortie.WriteLine($"Refuse : {e.Message}");
            return 2;
        }
        sortie.WriteLine("""
            Usage : RigV3.Passage feu      --commune <chaine> [--greffe <code>[,<code>]] [...]     peut-il passer ? 0 : vert ; 1 : la liste de ce qui manque
                    RigV3.Passage pieces   --commune <chaine> --greffe <code> [...]                 les pieces numerisees d'avance, les jours d'avant
                    RigV3.Passage passer   --commune <chaine> --greffe <code> [--passage aaaa-mm-jjThh:mm] [--rapport <fichier.json>] [...]
                    RigV3.Passage rouvrir  --commune <chaine> --greffe <code> [...]                 RIG v2 restee fermee d'un passage coupe net
                      [...] : [--authentification <chaine>] [--gabarits-reda <dossier>] [--modeles-lot-un <dossier>] [--modeles-communs <dossier>]
                              [--supports-vidiged "<debut ecrit>=><debut lu>"] [--pieces-illisibles <n>] [--exploitation | --essai]
                              et les reglages RepriseCommune__CommunV2, RepriseCommune__ImpressionV2, RepriseCommune__WikiV2 (environnement)
                    RigV3.Passage jour-j   --commune <chaine> --jour aaaa-mm-jj [--greffes a,b] [--ouverture 07:00] [--plan <fichier.json>] [--jouer --exploitation]
                    RigV3.Passage repeter  --commune <chaine> --jour aaaa-mm-jj --numero <n> --rapport <fichier.json> [--greffes a,b]
                                           [--simuler-echec greffe:etape] [--aux-heures] [--dossier-passages <dossier>]
                    RigV3.Passage tableau  --dossier <dossier des passages>
                    RigV3.Passage comparer --repetitions <dossier|f1,f2,f3> [--explications f] [--defauts f] [--bases a,b] [--nuit 10]
                    RigV3.Passage beta demarrer|terminer|defauts --carnet <dossier> --dossier <dossier de la beta> --commune <chaine> [--bancs tests]
                    RigV3.Passage certification suivi --version <v> --fichiers a,b|@liste.txt [--registre suivi-certification.json]
                    RigV3.Passage formation --v2 <chaine> --greffe <code> [--plan formation.json]
            """);
        return 3;
    }

    /// <summary>La version de la V3 que porte cet outil (Directory.Build.props, SOC-009 CA01).</summary>
    public static string VersionV3()
        => typeof(LigneDeCommande).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "0.0.0";

    private static OptionsPassage OptionsDePassage(Dictionary<string, string> o, string commune, string greffe, ICoffreCles? coffre, TextWriter sortie)
    {
        static DateTime Date(string s) => DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.None);
        string? Dossier(string cle) => o.GetValueOrDefault(cle) is { Length: > 0 } d ? d : null;
        return new OptionsPassage(commune, greffe)
        {
            Coffre = coffre ?? (OperatingSystem.IsWindows() ? new CoffreClesCng() : throw new PlatformNotSupportedException("Coffre de cles Windows requis.")),
            Authentification = o.GetValueOrDefault("authentification") ?? CatalogueGreffes.AuthentificationParDefaut,
            PassageLocal = o.GetValueOrDefault("passage") is { } p ? Date(p) : null,
            Exploitation = o.ContainsKey("exploitation"),
            Essai = o.ContainsKey("essai"),
            // Les chaines des bases communes portent un compte : par l'environnement, jamais sur la ligne de commande.
            Sources = SourcesCommunes.DepuisReglages(new ConfigurationBuilder().AddEnvironmentVariables().Build()),
            GabaritsReda = Dossier("gabarits-reda"),
            ModelesLotUn = Dossier("modeles-lot-un"),
            ModelesCommuns = Dossier("modeles-communs"),
            Supports = o.GetValueOrDefault("supports-vidiged") is { } s
                ? s.Split("=>", StringSplitOptions.TrimEntries) is [{ Length: > 0 } ecrit, { Length: > 0 } lu] ? new ImportPiecesNumerisees.Supports(ecrit, lu)
                  : throw new FormatException("--supports-vidiged attend « <debut ecrit dans VidiGED>=><debut lu d'ici> »")
                : null,
            PiecesIllisibles = int.Parse(o.GetValueOrDefault("pieces-illisibles") ?? "0", CultureInfo.InvariantCulture),
            FichierRapport = o.GetValueOrDefault("rapport"),
            Suivre = sortie.WriteLine,
        };
    }

    private static CatalogueGreffes CatalogueDe(Dictionary<string, string> o, string commune) => new(new BaseRig(commune),
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [CatalogueGreffes.CleAuthentification] = o.GetValueOrDefault("authentification") ?? CatalogueGreffes.AuthentificationParDefaut,
        }).Build());

    private static IReadOnlyList<string>? Codes(string? liste) => liste?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static async Task<PlanJourJ.Plan> PlanAsync(Dictionary<string, string> o, string commune, string jour, CancellationToken ct)
    {
        var plan = PlanJourJ.Calculer(await CatalogueDe(o, commune).ListerAsync(ct), DateOnly.Parse(jour, CultureInfo.InvariantCulture),
                                      o.GetValueOrDefault("ouverture") is { } h ? TimeOnly.Parse(h, CultureInfo.InvariantCulture) : PlanJourJ.OuvertureParDefaut);
        if (Codes(o.GetValueOrDefault("greffes")) is not { } codes) return plan;
        // Un code mal tape ne doit pas passer pour « rien a faire ».
        var inconnus = codes.Where(c => plan.Passages.All(p => p.Code != c) && plan.SansFuseau.All(x => !x.StartsWith(c + " ", StringComparison.Ordinal))).ToList();
        if (inconnus.Count > 0) throw new InvalidOperationException($"greffe(s) absent(s) du catalogue ou deja passe(s) : {string.Join(", ", inconnus)}");
        return plan with
        {
            Passages = [.. plan.Passages.Where(p => codes.Contains(p.Code))],
            SansFuseau = [.. plan.SansFuseau.Where(x => codes.Any(c => x.StartsWith(c + " ", StringComparison.Ordinal)))],
        };
    }

    private static int Constats(IReadOnlyList<Constat> constats, TextWriter sortie, string vert, string rouge)
    {
        foreach (var c in constats) sortie.WriteLine($"{(c.Ok ? "OK      " : "MANQUE  ")} {c.Critere} — {c.Detail}");
        var ok = constats.All(c => c.Ok);
        sortie.WriteLine(ok ? vert : rouge);
        return ok ? 0 : 1;
    }

    /// <summary>Le compte rendu d'un passage : etape par etape, duree, ce qu'elle a constate.</summary>
    public static string Texte(RapportPassage r)
    {
        var s = new System.Text.StringBuilder();
        s.AppendLine($"Passage du greffe {r.Greffe} {r.Nom} : {r.Issue.ToUpperInvariant()} en {r.DureeMs / 1000.0:0.0} s" +
                     (r.PassageLocal is { } p ? $", passage a {p:yyyy-MM-dd HH:mm} heure locale" : ""));
        if (r.Motif is not null) s.AppendLine("  " + r.Motif);
        foreach (var e in r.Etapes) s.AppendLine($"  {e.Nom,-16} {e.Etat,-10} {e.DureeMs,7} ms  {e.Detail}");
        foreach (var e in r.Ecarts) s.AppendLine($"  ECART {e.Comparateur} : {e.Detail}");
        foreach (var e in r.Reserves) s.AppendLine($"  RESERVE : {e}");
        if (r.Issue == IssuesPassage.RigV2Fermee) s.AppendLine($"  INTERVENTION : {r.BaseV2} est encore en lecture seule. La rouvrir : RigV3.Passage rouvrir (ou ALTER DATABASE [{r.BaseV2}] SET READ_WRITE).");
        else if (r.Issue == IssuesPassage.ResteV2) s.AppendLine("  Le greffe travaille dans RIG v2. Relancer la meme commande reprend ou elle s'est arretee.");
        return s.ToString();
    }

    private static Dictionary<string, string> Options(IEnumerable<string> args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var liste = args.ToList();
        for (var i = 0; i < liste.Count; i++)
        {
            if (!liste[i].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"option inattendue : {liste[i]}");
            var cle = liste[i][2..];
            o[cle] = i + 1 < liste.Count && !liste[i + 1].StartsWith("--", StringComparison.Ordinal) ? liste[++i] : "";
        }
        return o;
    }
}
