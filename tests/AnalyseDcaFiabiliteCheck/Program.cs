using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using RigV3.Serveur.Socle.AnalyseDepots;

namespace AnalyseDcaFiabiliteCheck;

// LE BANC DE FIABILITE DE L'ANALYSE DES DCA (lot 6 du plan-d1e0a60a ; cadrage : docs/analyse-dca/cadrage.md, « Ce que le greffier doit
// obtenir », point 6). Il compare, CONTROLE PAR CONTROLE, l'IA de RIG v2 (DMTDCA_JSON_IA) et le moteur V3 (Serveur/Socle/AnalyseDepots) a ce
// que le greffier a tranche : accord, laisses passer a tort, bloques a tort, « je ne sais pas ». La reference : Fiabilite.cs (Reference) ; la
// table qui rattache un motif de reclamation aux controles : correspondances.json.
//
// SANS ARGUMENT (.\tests.ps1 AnalyseDcaFiabiliteCheck) : aucune base, aucun partage. Les auto-controles (table des motifs, lecture du JSON de
// RIG v2, reference, garde, refus des bases de production), puis le JEU FIGE (Jeu/<cas>/ : dossier.json et pieces.json comme le banc du
// lot 1, decision.json = la decision du greffier, ia-v2.json = l'analyse de RIG v2, ia.json = la lecture IA simulee) : le moteur V3 y est
// joue, mesure, et REFUSE s'il fait moins bien que la section « jeu » de docs/analyse-dca/score-reference.json (marge reglable). 0 = vert.
//
// LA GARDE « ZERO DEFAUT LAISSE PASSER » (lot 18 ; Garde.LaissesPasser, Fiabilite.cs), SANS MARGE, sur le jeu fige comme sur la mesure : le
// banc rend 1 des qu'un depot reclame ou refuse par le greffier sort « prêt à valider », ou qu'un controle rend Conforme (ou Sans objet) la
// ou le greffier a releve ce defaut. La marge ne vaut plus que pour l'accord et les bloques a tort ; --ecrire-reference refuse un niveau qui
// laisse passer un defaut.
//
// MESURE SUR RIG_DEV (lecture seule) :
//   AnalyseDcaFiabiliteCheck.exe --mesure [--serveur SQL-DEV\DEV] [--base RIG_DEV] [--base-v3 <base V3 du serveur local>] [--sans-v3]
//       [--pieces <dossier des flux du greffe>] [--du 2025-01-01] [--au <date incluse>] [--max-v3 <n>] [--paralleles 6]
//       [--dossiers auto|v3|source] [--avant <score-reference.json d'une autre version>] [--avant-note <d'ou vient cet avant>]
//       [--sans-signature] [--rapport docs/analyse-dca/fiabilite.md] [--marge 0.05] [--ecrire-reference]
//       [--historique <score-reference.json d'une version : sa section « rigDev » entre dans l'historique>]
// Le detecteur local de signatures (lot 15, seuil calibre) est regle par defaut, comme le serveur avec AnalyseDepots:Signature ;
// --sans-signature l'eteint.
// ecrit le rapport lisible et compare a la section « rigDev » du score de reference (1 si un controle fait moins bien). --dossiers : ou le
// moteur lit les dossiers (auto : la copie V3 quand elle a le flux, sinon la base source, tables dbo.* de RIG_DEV ; MesureBase.cs). Le
// tableau « avant / apres » du rapport met la section « rigDev » d'avant la mesure (ou celle du fichier --avant) en face de la mesure ; les
// blocages a tort examines a la main sont dans blocages-a-tort.json, chacun en face du verdict d'aujourd'hui.
// --ecrire-reference (les deux modes) remplace la section mesuree du score de reference : c'est le geste qui ACCEPTE un nouveau niveau.
// En mode mesure, la section remplacee passe dans « historique » (avec celle de --historique) : le rapport decompose, controle par
// controle, chaque passage d'une reference a la suivante puis a la mesure (Rapport.Baisses) ; une reference qui fait moins bien que la
// precedente n'est ecrite que si le rapport ecrit porte cette decomposition pour chaque controle en baisse (lot 19).

internal static class Programme
{
    private static readonly List<string> Echecs = [];
    private static int _ok;

    /// <summary>Un « sans objet » compte dans un compte de jugements du rapport : « dont N sans objet » (relecture finale, objection 4 :
    /// « 26 dont 31 sans objet »). <paramref name="faute"/> : l'extrait fautif, ou « aucun ».</summary>
    internal static bool SansObjetDansUnCompte(string md, out string faute)
    {
        var m = Regex.Match(md, @"dont\s+[\d\s\u00a0\u202f]*\d\s+(?:«\s*)?sans objet");
        var debut = Math.Max(0, m.Index - 80);
        faute = m.Success ? md.Substring(debut, Math.Min(160, md.Length - debut)).ReplaceLineEndings(" ") : "aucun";
        return m.Success;
    }

    private static void Exiger(bool ok, string quoi)
    {
        if (ok) _ok++;
        else
        {
            Console.WriteLine("ECHEC : " + quoi);
            Echecs.Add(quoi);
        }
    }

    /// <summary>Les controles de RIG v2 sans equivalent dans le moteur V3 que la table peut viser (ids lus dans DMTDCA_JSON_IA sur RIG_DEV le
    /// 18/12/2026) : une faute de frappe dans correspondances.json ne passe pas. verification_frais_dca, verification_greffe et
    /// verification_date_piece en sont sortis en dca-1.3.0 (lot 10) : ce sont des controles du moteur V3.</summary>
    private static readonly HashSet<string> ControlesRigV2SansEquivalent = new(StringComparer.Ordinal)
    {
        "coherence_titre_intitule", "piece_multiple_fusionnee", "presence_grand_livre", "fichier_trop_volumineux",
    };

    private sealed record Arguments(bool Mesure, string Serveur, string Base, string? BaseV3, bool SansV3, string? Pieces, DateTime Du, DateTime Au,
                                    int? MaxV3, int Paralleles, string? Rapport, double? Marge, bool EcrireReference, string? Jeu,
                                    MesureBase.SourceDossiers Dossiers = MesureBase.SourceDossiers.Auto, string? Avant = null, string? AvantNote = null,
                                    bool SansSignature = false, string? Historique = null)
    {
        public static Arguments Lire(string[] args)
        {
            var a = new Arguments(false, @"SQL-DEV\DEV", "RIG_DEV", null, false, null, new DateTime(2025, 1, 1), DateTime.Today.AddDays(1), null, 6,
                                  null, null, false, null);
            string Valeur(ref int i) => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} attend une valeur");
            static DateTime Jour(string s) => DateTime.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            for (var i = 0; i < args.Length; i++)
                a = args[i] switch
                {
                    "--mesure" => a with { Mesure = true },
                    "--serveur" => a with { Serveur = Valeur(ref i) },
                    "--base" => a with { Base = Valeur(ref i) },
                    "--base-v3" => a with { BaseV3 = Valeur(ref i) },
                    "--sans-v3" => a with { SansV3 = true },
                    "--pieces" => a with { Pieces = Valeur(ref i) },
                    "--du" => a with { Du = Jour(Valeur(ref i)) },
                    "--au" => a with { Au = Jour(Valeur(ref i)).AddDays(1) },
                    "--max-v3" => a with { MaxV3 = int.Parse(Valeur(ref i), CultureInfo.InvariantCulture) },
                    "--paralleles" => a with { Paralleles = Math.Max(1, int.Parse(Valeur(ref i), CultureInfo.InvariantCulture)) },
                    "--rapport" => a with { Rapport = Valeur(ref i) },
                    "--marge" => a with { Marge = double.Parse(Valeur(ref i), CultureInfo.InvariantCulture) },
                    "--ecrire-reference" => a with { EcrireReference = true },
                    "--jeu" => a with { Jeu = Valeur(ref i) },
                    "--dossiers" => a with { Dossiers = Valeur(ref i) switch
                    {
                        "auto" => MesureBase.SourceDossiers.Auto, "v3" => MesureBase.SourceDossiers.V3, "source" => MesureBase.SourceDossiers.Source,
                        var v => throw new ArgumentException($"--dossiers : auto, v3 ou source (pas « {v} »)"),
                    } },
                    "--avant" => a with { Avant = Valeur(ref i) },
                    "--avant-note" => a with { AvantNote = Valeur(ref i) },
                    "--sans-signature" => a with { SansSignature = true },
                    "--historique" => a with { Historique = Valeur(ref i) },
                    _ => throw new ArgumentException($"option inconnue : {args[i]}"),
                };
            if (a.Marge is < 0 or > 1) throw new ArgumentException("--marge : une fraction entre 0 et 1 (0.05 = 5 points)");
            if (a.Au <= a.Du) throw new ArgumentException("--au doit suivre --du");
            return a;
        }
    }

    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Arguments a;
        try { a = Arguments.Lire(args); }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
        {
            Console.WriteLine($"Arguments refusés : {ex.Message}. Voir l'en-tête de tests\\AnalyseDcaFiabiliteCheck\\Program.cs.");
            return 2;
        }
        var racine = Racine();
        var table = Correspondances.Lire(Path.Combine(racine, "tests", "AnalyseDcaFiabiliteCheck", "correspondances.json"));
        var cheminScore = Path.Combine(racine, "docs", "analyse-dca", "score-reference.json");
        return a.Mesure ? await MesureAsync(a, table, racine, cheminScore) : await JeuAsync(a, table, racine, cheminScore);
    }

    /// <summary>La racine du depot : le premier parent qui porte tests/AnalyseDcaFiabiliteCheck/correspondances.json.</summary>
    private static string Racine()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "tests", "AnalyseDcaFiabiliteCheck", "correspondances.json"))) return d.FullName;
        throw new DirectoryNotFoundException("tests/AnalyseDcaFiabiliteCheck/correspondances.json introuvable au-dessus de " + AppContext.BaseDirectory);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // MODE MESURE (RIG_DEV)
    // ------------------------------------------------------------------------------------------------------------------------------

    private static async Task<int> MesureAsync(Arguments a, Correspondances table, string racine, string cheminScore)
    {
        if (MesureBase.Refus(a.Serveur, a.Base) is { } refus) { Console.WriteLine(refus); return 2; }
        var pieces = a.Pieces;
        if (pieces is null && a.Base.Equals("RIG_DEV", StringComparison.OrdinalIgnoreCase) && OptionsPieces.ServeurDeFichiersRigV2() is { } serveur)
            pieces = Path.Combine(serveur, OptionsPieces.Partage, "9995"); // RIG_DEV = greffe 9995 sur le partage (lot 2, appsettings.Development.json)
        Console.WriteLine($"Mesure de fiabilité : {a.Serveur} / {a.Base}, du {a.Du:dd/MM/yyyy} au {a.Au.AddDays(-1):dd/MM/yyyy}, pièces : {pieces ?? "aucune"}.");

        // La signature (lot 15) : le detecteur local, au seuil calibre, comme le serveur quand AnalyseDepots:Signature est regle -- sans lui,
        // presence_signature reste « je ne sais pas » et aucun depot ne peut sortir « prêt à valider ».
        DetecteurSignature? signature = null;
        string descriptionSignature;
        if (a.SansSignature) descriptionSignature = "éteinte (option --sans-signature) : `presence_signature` et `signature_declaration_confidentialite` restent à la lecture IA";
        else if (new DetecteurSignature(new OptionsSignature()) is var d && d.Indisponible() is { } pourquoi)
            descriptionSignature = $"éteinte, détecteur indisponible : {pourquoi}";
        else
        {
            signature = d;
            descriptionSignature = $"détecteur local réglé (`DetecteurSignature.cs`, seuil calibré {OptionsSignature.SeuilCalibre.ToString("0.00", CultureInfo.GetCultureInfo("fr-FR"))}, sur le processeur : aucune pièce ne sort), comme le serveur avec la section `AnalyseDepots:Signature`";
        }
        Console.WriteLine($"Signature : {descriptionSignature}.");

        var r = await MesureBase.MesurerAsync(new MesureBase.Options(a.Serveur, a.Base, a.BaseV3, pieces, a.Du, a.Au, a.MaxV3, a.SansV3, a.Paralleles,
                                                                     a.Dossiers, signature, descriptionSignature), table, CancellationToken.None);
        var e = Evaluation.Evaluer(r.Depots, table);
        var score = ScoreReference.Lire(cheminScore);
        var marge = a.Marge ?? score.Marge;
        var regressions = score.RigDev is { } reference ? Garde.Regressions(e.V3Tous, reference, marge) : [];
        var laisses = Garde.LaissesPasser(e, table);
        // L'« avant » du rapport : la section rigDev d'un autre fichier (--avant), sinon celle que cette mesure compare (et remplace).
        var avant = a.Avant is { } f ? ScoreReference.Lire(Path.GetFullPath(f)).RigDev
                                     ?? throw new InvalidDataException($"--avant {f} : pas de section « rigDev »")
                                     : score.RigDev;
        var expliques = BlocageExplique.Lire(Path.Combine(racine, "tests", "AnalyseDcaFiabiliteCheck", "blocages-a-tort.json"));
        // L'historique des references (lot 19) : celui du score, plus la section « rigDev » de --historique ; puis la reference comparee.
        var ajoutee = a.Historique is { } h ? ScoreReference.Lire(Path.GetFullPath(h)).RigDev ?? throw new InvalidDataException($"--historique {h} : pas de section « rigDev »") : null;
        var historique = score.HistoriqueAvec(ajoutee);
        var references = score.RigDev is { } rd ? [.. historique.Where(s => (s.VersionMoteur, s.Le) != (rd.VersionMoteur, rd.Le)), rd] : historique;
        var rapport = Path.GetFullPath(a.Rapport ?? Path.Combine(racine, "docs", "analyse-dca", "fiabilite.md"));
        Directory.CreateDirectory(Path.GetDirectoryName(rapport)!);
        var texte = Rapport.Ecrire(r.Contexte, e, table, regressions, marge, score.RigDev is not null, avant, expliques, a.AvantNote, references);
        await File.WriteAllTextAsync(rapport, texte, new UTF8Encoding(false));
        Console.WriteLine($"Rapport écrit : {rapport}");
        if (SansObjetDansUnCompte(texte, out var faute))
        {
            Console.WriteLine($"RAPPORT FAUX : un « sans objet » compte dans un compte de jugements ({faute}).");
            return 1;
        }
        Resume(e);
        BloquesATort(e, table);
        // La garde « zéro défaut laissé passer » (lot 18) : sans marge, et un niveau qui laisse passer un défaut ne s'accepte pas.
        foreach (var l in laisses) Console.WriteLine("DÉFAUT LAISSÉ PASSER : " + l);
        Console.WriteLine($"AnalyseDcaFiabiliteCheck --mesure : {laisses.Count} défaut(s) laissé(s) passer (0 exigé, sans marge).");
        if (laisses.Count > 0)
        {
            if (a.EcrireReference) Console.WriteLine("Score de référence « rigDev » NON écrit : un niveau qui laisse passer un défaut ne s'accepte pas.");
            return 1;
        }
        if (a.EcrireReference)
        {
            var nouvelle = ScoreSection.De(e.V3Tous, table.Version, r.Contexte.Le.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                                           r.Contexte.Source, r.Contexte.Periode, ancienComptage: e.V3TousAncienComptage);
            // Une baisse ne s'accepte qu'expliquee (relecture finale, objection 4) : le rapport ecrit decompose, controle par controle, le
            // passage de la reference a cette mesure -- sinon la reference n'est pas reecrite.
            if (score.RigDev is { } ancienne && Garde.NonDecomposees(texte, ancienne, nouvelle, regressions) is { Count: > 0 } manquent)
            {
                Console.WriteLine($"Score de référence « rigDev » NON écrit : la baisse n'est pas décomposée dans {rapport} pour {string.Join(", ", manquent)}.");
                return 1;
            }
            score = score with { RigDev = nouvelle, Historique = score.HistoriqueAvec(ajoutee, score.RigDev) };
            score.Ecrire(cheminScore);
            Console.WriteLine($"Score de référence « rigDev » écrit : {cheminScore} (référence remplacée gardée dans « historique », décomposée dans le rapport)");
            return 0;
        }
        foreach (var g in regressions) Console.WriteLine("REGRESSION : " + g);
        Console.WriteLine(regressions.Count == 0 ? "AnalyseDcaFiabiliteCheck --mesure : aucun contrôle ne fait moins bien que la référence."
                                                 : $"AnalyseDcaFiabiliteCheck --mesure : {regressions.Count} régression(s).");
        return regressions.Count == 0 ? 0 : 1;
    }

    /// <summary>Chaque blocage a tort et chaque laisse passer a tort du moteur V3, en clair, sur la console (pas dans le rapport) : de quoi les
    /// retrouver en base.</summary>
    private static void BloquesATort(Evaluation e, Correspondances table)
    {
        foreach (var d in e.Depots.Where(d => d.V3 is not null))
            foreach (var (c, v) in Reference.Verites(d.Decision, table, d.V3!.Resultats.Select(x => x.Id)))
            {
                var x = d.V3.Resultats.First(r => r.Id == c);
                var tort = (v.Verite, AnalyseV3.Rendre(x)) switch
                {
                    (Verite.Conforme, Rendu.Bloque) => "BLOQUÉ À TORT", (Verite.NonConforme, Rendu.Passe) => "LAISSÉ PASSER À TORT", _ => null,
                };
                if (tort is not null)
                    Console.WriteLine($"  {tort} : flux {d.Decision.IdFlux} ({d.Decision.EtatLisible}, {v.Origine}), {c} : {x.Raison} | trouvé : {x.Preuve?.Trouve} | attendu : {x.Preuve?.Attendu}");
            }
    }

    private static void Resume(Evaluation e)
    {
        foreach (var (nom, m) in new[] { ("RIG v2, dépôts communs", e.V2Communs), ("V3, dépôts communs", e.V3Communs), ("V3, tous", e.V3Tous) })
        {
            var t = m.Total;
            Console.WriteLine($"  {nom} : {m.Depots} dépôts, {t.Juges} jugements, accord {Garde.Pourcent(t.TauxAccord)}, laissés passer à tort {t.PassesRetenus}, bloqués à tort {t.BloquesATort}, je ne sais pas {t.NeSaitPas}, non jugés {t.NonJuges}");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // MODE JEU FIGE (par defaut)
    // ------------------------------------------------------------------------------------------------------------------------------

    private sealed record AttenduJeu(List<string>? Vises, Dictionary<string, Verite>? Verites);
    private sealed record DecisionJeu(string? Description, string Etat, List<Motif>? Motifs, List<AvisGreffier>? Avis, AttenduJeu? Attendu);
    private sealed record ReponseJeu(string Fichier, string? Reponse, int? Page, string? Citation, string? Valeur, string? Raison);

    private static async Task<int> JeuAsync(Arguments a, Correspondances table, string racine, string cheminScore)
    {
        TestsTable(table);
        TestsLectureV2(table);
        TestsReference(table);
        TestsGarde();
        TestsSynthese();
        TestsZeroLaissePasser(table);
        TestsMemesEtBaisses(table);
        await TestsProductionAsync(table, racine, cheminScore);

        var dossierJeu = a.Jeu ?? Path.Combine(racine, "tests", "AnalyseDcaFiabiliteCheck", "Jeu");
        await TestsConfidentialiteLueAsync(Path.Combine(racine, "tests", "AnalyseDcaFiabiliteCheck", "Jeu"));
        var depots = await JouerJeuAsync(dossierJeu, table);
        Exiger(depots.Count >= 6, $"le jeu figé a au moins 6 dépôts ({depots.Count})");
        foreach (var etat in new[] { "V", "N", "O" }) Exiger(depots.Any(d => d.Decision.Etat == etat), $"le jeu figé a un dépôt à l'état {etat}");
        Exiger(depots.Any(d => d.V2?.Impossible is not null) && depots.Any(d => d.V2 is { Impossible: null }), "le jeu a une analyse RIG v2 réussie et une impossible");
        Exiger(depots.Any(d => d.Decision.Avis.Count > 0), "le jeu a des avis du greffier contrôle par contrôle");
        Exiger(depots.Any(d => d.V3 is { } x && !AnalyseV3.PiecesLues(x)) && depots.Any(d => d.V3 is { } y && AnalyseV3.PiecesLues(y)),
               "le jeu a un dépôt aux pièces lues et un dépôt en « étage 1 seul »");

        var e = Evaluation.Evaluer(depots, table);
        var score = ScoreReference.Lire(cheminScore);
        var marge = a.Marge ?? score.Marge;
        Exiger(e.V3Tous.Total.Juges > 0 && e.V2Tous.Total.Juges > 0, "le jeu donne des jugements aux deux analyses");

        // La garde « zéro défaut laissé passer » (lot 18) : sans marge, avant toute référence -- et même avec --ecrire-reference.
        var laisses = Garde.LaissesPasser(e, table);
        Exiger(laisses.Count == 0, $"jeu figé : zéro défaut laissé passer par le moteur V3 ({laisses.Count})");
        foreach (var l in laisses) Exiger(false, $"DÉFAUT LAISSÉ PASSER sur le jeu figé (garde sans marge) : {l}");
        Exiger(depots.Any(d => d.Decision.Etat is "N" or "O" && d.V3 is { } x && AnalyseV3.PiecesLues(x)),
               "le jeu a un dépôt réclamé ou refusé aux pièces lues : la garde y joue vraiment");

        // La garde : le moteur V3 d'aujourd'hui contre la section « jeu » du score de reference.
        var regressions = score.Jeu is { } reference ? Garde.Regressions(e.V3Tous, reference, marge) : [];
        var contexte = new Contexte(DateTime.Now, "jeu figé", $"jeu figé `tests\\AnalyseDcaFiabiliteCheck\\Jeu` ({depots.Count} dépôts)",
            "sans objet (jeu figé)", "dossiers JSON du jeu (aucune base)", "pièces simulées du jeu (pieces.json)", "simulée par ia.json quand le dépôt en a une",
            depots.Count(d => d.Decision.Etat == "V"), depots.Count(d => d.Decision.Etat == "N"), depots.Count(d => d.Decision.Etat == "O"),
            depots.Count(d => d.V2 is not null), depots.Count(d => d.V3 is not null), depots.Count(d => d.V3 is { } x && AnalyseV3.PiecesLues(x)),
            depots.Count(d => d.V3 is null), depots.Count(d => d.V3 is { } x && AnalyseV3.PiecesLues(x)), depots.Sum(d => d.Decision.Avis.Count), []);
        // Le tableau avant / apres (contre la reference du jeu) et les blocages a tort un par un : un blocage explique qui ne bloque plus, et
        // ceux d'aujourd'hui que rien n'explique (« non examiné ») -- les deux sections du lot 8, jouees ici sans base.
        var explique = new BlocageExplique([depots[0].Decision.IdFlux], ReglesDca.Siren, "dca-0.0.0", "règle", "essai du banc", "jeu figé");
        var md = Rapport.Ecrire(contexte, e, table, regressions, marge, score.Jeu is not null, score.Jeu, [explique], references: score.Jeu is { } rj ? [rj] : null);
        foreach (var morceau in new[] { "| Contrôle | id | Vérité connue (v2 / V3) | RIG v2 : accord", "## Pourquoi le moteur V3 ne sait pas", "## La décision du greffier se lit-elle par motif ?",
                                        "## En tout — sur les mêmes jugements", "### Chacune sur tous ses jugements — ne se comparent pas", "### Défauts trouvés",
                                        "### Pourquoi le moteur V3 rend", $"**{depots.Count} dépôts tranchés par un greffier**", "## Garde de non-régression", "`presence_compte_de_resultat`",
                                        "## Avant / après", "| **Tous les contrôles** (chacune les siens) |", "## Les blocages à tort du moteur V3, un par un", "| essai du banc | jeu figé |" })
            Exiger(md.Contains(morceau, StringComparison.Ordinal), $"le rapport contient « {morceau} »");
        Exiger(!SansObjetDansUnCompte(md, out var fauteJeu), $"rapport du jeu : aucun « dont N sans objet » dans un compte de jugements ({fauteJeu})");
        Exiger(md.Contains("| `verification_siren` | " + depots[0].Decision.IdFlux + " | `dca-0.0.0` | conforme ×1", StringComparison.Ordinal),
               "un blocage expliqué est mis en face du verdict d'aujourd'hui (mesuré : conforme)");
        if (e.V3Tous.Total.BloquesATort > 0)
            Exiger(md.Contains("| non examiné |", StringComparison.Ordinal), "un blocage à tort d'aujourd'hui que rien n'explique est nommé « non examiné »");
        if (e.V3Tous.Total.PassesRetenus > 0)
            Exiger(md.Contains("### Et les laissés passer à tort", StringComparison.Ordinal), "les laissés passer à tort d'aujourd'hui ont leur tableau");
        var tete = md[md.IndexOf("## En tout — sur les mêmes jugements", StringComparison.Ordinal)..].Split('\n')
                     .Where(l => l.StartsWith("| IA de RIG v2 |", StringComparison.Ordinal) || l.StartsWith("| Moteur V3 |", StringComparison.Ordinal)).Take(2)
                     .Select(l => l.Split('|')[4].Trim()).ToList();
        Exiger(tete.Count == 2 && tete[0] == tete[1], $"tableau de tête : les deux analyses sur le même nombre de jugements ({string.Join(" / ", tete)})");
        TestsLecture(table);
        Exiger(md.Contains("**lecture IA fermée**", StringComparison.Ordinal) || md.Contains("**règle**", StringComparison.Ordinal) || md.Contains("**pièce**", StringComparison.Ordinal),
               "le tableau avant / après dit pourquoi le moteur V3 reste sous RIG v2 là où il l'est");
        if (a.Rapport is { } chemin)
        {
            await File.WriteAllTextAsync(chemin, md, new UTF8Encoding(false));
            Console.WriteLine($"Rapport du jeu écrit : {Path.GetFullPath(chemin)}");
        }

        Console.WriteLine();
        Console.WriteLine("Moteur V3 sur le jeu figé, par contrôle jugé :");
        foreach (var (id, c) in e.V3Tous.ParControle.Where(kv => kv.Value.Juges > 0))
            Console.WriteLine($"  {id,-42} accord {c.AccordsRetenus}/{c.Juges} ({Garde.Pourcent(c.TauxAccord)}){Garde.HorsTaux(c)}, P {c.PassesRetenus}, B {c.BloquesATort}, ? {c.NeSaitPas}, NJ {c.NonJuges}");
        Resume(e);

        if (a.EcrireReference && laisses.Count > 0)
            Console.WriteLine($"Score de référence « jeu » NON écrit : {laisses.Count} défaut(s) laissé(s) passer — un niveau qui laisse passer un défaut ne s'accepte pas.");
        else if (a.EcrireReference)
        {
            var nouvelle = ScoreSection.De(e.V3Tous, table.Version, null, "jeu figé tests/AnalyseDcaFiabiliteCheck/Jeu", null, ancienComptage: e.V3TousAncienComptage);
            // Une baisse ne s'accepte qu'expliquee (lot 19) : la decomposition, controle par controle, est ecrite ici (sortie du banc).
            var debut = md.IndexOf("### D'une référence à l'autre", StringComparison.Ordinal);
            if (debut >= 0) Console.WriteLine(md[debut..md.IndexOf("\n## ", debut, StringComparison.Ordinal)]);
            if (score.Jeu is { } ancienne && Garde.NonDecomposees(md, ancienne, nouvelle, regressions) is { Count: > 0 } manquent)
                Exiger(false, $"Score de référence « jeu » NON écrit : la baisse n'est pas décomposée pour {string.Join(", ", manquent)}");
            else
            {
                score = score with { Marge = marge, Jeu = nouvelle };
                score.Ecrire(cheminScore);
                Console.WriteLine($"Score de référence « jeu » écrit : {cheminScore} (baisse décomposée ci-dessus)");
            }
        }
        else
        {
            Exiger(score.Jeu is not null, $"le score de référence a sa section « jeu » ({cheminScore}) — sinon : --ecrire-reference");
            if (score.Jeu is { } r)
            {
                Exiger(r.VersionCorrespondances == table.Version,
                       $"la référence du jeu est mesurée avec la table {table.Version} (elle l'a été avec {r.VersionCorrespondances}) — après un changement de la table : --ecrire-reference");
                foreach (var g in regressions) Exiger(false, $"REGRESSION du moteur V3 sur le jeu figé (marge {Garde.Pourcent(marge)}) : {g}");
            }
        }

        Console.WriteLine();
        Console.WriteLine(Echecs.Count == 0
            ? $"AnalyseDcaFiabiliteCheck : tout est vert ({_ok} vérifications, {depots.Count} dépôts du jeu figé, aucune régression du moteur V3, marge {Garde.Pourcent(marge)})."
            : $"AnalyseDcaFiabiliteCheck : {Echecs.Count} echec(s) sur {_ok + Echecs.Count} vérifications.");
        return Echecs.Count == 0 ? 0 : 1;
    }

    /// <summary>Joue chaque depot du jeu : le moteur V3 sur dossier.json (+ pieces.json, + ia.json simulee), l'IA de RIG v2 relue de ia-v2.json
    /// (ou ia-v2.txt : un message d'echec du service), la decision de decision.json, dont les attendus sont verifies.</summary>
    private static async Task<List<DossierMesure>> JouerJeuAsync(string dossierJeu, Correspondances table)
    {
        var depots = new List<DossierMesure>();
        foreach (var cas in Directory.GetDirectories(dossierJeu).Order(StringComparer.Ordinal))
        {
            var nom = Path.GetFileName(cas);
            string? Lire(string f) => File.Exists(Path.Combine(cas, f)) ? File.ReadAllText(Path.Combine(cas, f)) : null;
            var dossier = JsonSerializer.Deserialize<DossierDca>(Lire("dossier.json")!, Json.Options)!;
            var decision = JsonSerializer.Deserialize<DecisionJeu>(Lire("decision.json")!, Json.Options)!;
            var pieces = Lire("pieces.json") is { } p ? JsonSerializer.Deserialize<PiecesDuFlux>(p, Json.Options) : null;
            var ia = Lire("ia.json") is { } i ? new LecteurIaJeu(JsonSerializer.Deserialize<Dictionary<string, ReponseJeu>>(i, Json.Options)!) : null;
            var moteur = new MoteurAnalyse(pieces is null ? null : new LecteurPiecesJeu(pieces), ia, QuestionsDca.Controles, () => new DateTime(2026, 12, 18, 12, 0, 0));
            var analyse = await moteur.AnalyserAsync(dossier, CancellationToken.None);
            var d = new DossierMesure(new DecisionGreffier(dossier.Flux.IdFlux, decision.Etat, decision.Motifs ?? [], decision.Avis ?? []),
                                      AnalyseV2.Lire(Lire("ia-v2.json") ?? Lire("ia-v2.txt"), table), analyse);
            depots.Add(d);

            Exiger(analyse.Resultats.Count > 0, $"{nom} : le moteur V3 rend ses contrôles ({analyse.Etat}{(analyse.Raison is { } r ? $" : {r}" : "")})");
            if (decision.Attendu?.Vises is { } vises)
            {
                var rendus = d.Decision.Motifs.SelectMany(m => table.Rattacher(m).Controles).ToHashSet(StringComparer.Ordinal);
                Exiger(rendus.SetEquals(vises), $"{nom} : les motifs visent [{string.Join(", ", vises)}] (rendu : [{string.Join(", ", rendus.Order())}])");
            }
            if (decision.Attendu?.Verites is { } attendues)
            {
                var verites = Reference.Verites(d.Decision, table, attendues.Keys);
                foreach (var (c, v) in attendues)
                    Exiger(verites.TryGetValue(c, out var x) && x.Verite == v, $"{nom} : vérité de {c} = {v} (rendue : {(verites.TryGetValue(c, out var y) ? $"{y.Verite}, {y.Origine}" : "non tranchée")})");
            }
        }
        return depots;
    }

    private sealed class LecteurPiecesJeu(PiecesDuFlux pieces) : ILecteurPieces
    {
        public Task<PiecesDuFlux> LireAsync(int idFlux, CancellationToken ct) => Task.FromResult(pieces);
    }

    /// <summary>La lecture IA simulee du jeu : la reponse de ia.json pour l'id de la question, si la piece recue est celle qu'elle vise.</summary>
    private sealed class LecteurIaJeu(Dictionary<string, ReponseJeu> reponses) : ILecteurIa
    {
        public Task<ReponseIa> RepondreAsync(QuestionIa question, PieceFlux piece, CancellationToken ct)
        {
            if (!reponses.TryGetValue(question.Id, out var r)) return Task.FromResult(ReponseIa.JeNeSaisPas($"le simulateur n'a pas de réponse à « {question.Id} »"));
            if (r.Fichier != piece.Fichier) return Task.FromResult(ReponseIa.JeNeSaisPas($"le simulateur attendait la pièce « {r.Fichier} », le moteur a donné « {piece.Fichier} »"));
            return Task.FromResult(r.Raison is { } raison ? ReponseIa.JeNeSaisPas(raison) : new ReponseIa(r.Reponse, r.Page, r.Citation, r.Valeur, null));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // AUTO-CONTROLES
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// La LECTURE du rapport (lot 9), sur trois depots construits a la main : un reclame pour un compte de resultat absent (RIG v2 le bloque,
    /// le moteur V3 rend « je ne sais pas »), un valide ou le moteur ne juge pas la signature (lecture IA fermee) et que RIG v2 juge, un
    /// valide aux pieces introuvables. Les mêmes jugements excluent la signature ; les defauts trouves classent le reclame ; la synthese du
    /// moteur V3 est expliquee ; la copie de dev incomplete est nommee comme cause.
    /// </summary>
    private static void TestsLecture(Correspondances table)
    {
        Console.WriteLine("=== lecture du rapport (mêmes jugements, défauts trouvés, synthèse, copie de dev)");
        ResultatControle R(string id, Verdict v, string raison, string? motif = null) => new(id, id, "t", v, null, raison, motif, 1);
        Analyse A(int flux, EtatAnalyse etat, string? raison, params ResultatControle[] r)
            => new(flux, MoteurAnalyse.Version, etat, raison, r, etat == EtatAnalyse.Finie ? MoteurAnalyse.Synthetiser(r) : null, null, DateTime.Today);
        var cr = new Motif("9LIB", "Merci de joindre le compte de résultat, celui-ci est absent de votre dépôt.");
        var signature = new Motif("9LIB", "Merci de signer et certifier le bilan \"conforme à l'original\".");
        var lecture = MoteurAnalyse.IaNonBranchee;
        var depots = new List<DossierMesure>
        {
            // Reclame pour deux defauts : RIG v2 bloque l'un et doute de l'autre -- le depot compte « en bloque », pas « le signale ».
            new(new DecisionGreffier(1, "N", [cr, signature], []),
                new AnalyseV2(new Dictionary<string, Rendu> { ["presence_compte_de_resultat"] = Rendu.Bloque, ["presence_signature"] = Rendu.NeSaitPas }, new Dictionary<string, string>(), null),
                A(1, EtatAnalyse.Finie, null, R("presence_compte_de_resultat", Verdict.JeNeSaisPas, "le compte de résultat : classement incertain"), R("presence_signature", Verdict.JeNeSaisPas, lecture)),
                CopieIncomplete: "aucune fiche société"),
            new(new DecisionGreffier(2, "V", [], []),
                new AnalyseV2(new Dictionary<string, Rendu> { ["presence_compte_de_resultat"] = Rendu.Passe, ["presence_signature"] = Rendu.Passe }, new Dictionary<string, string>(), null),
                A(2, EtatAnalyse.Finie, null, R("presence_compte_de_resultat", Verdict.Conforme, "présent"), R("presence_signature", Verdict.JeNeSaisPas, lecture))),
            new(new DecisionGreffier(3, "V", [], []), null,
                A(3, EtatAnalyse.Impossible, "pièces introuvables (\\\\x\\0000000003) : dossier absent", R("presence_compte_de_resultat", Verdict.JeNeSaisPas, "pièces introuvables (x) : dossier absent"),
                  R(ReglesDca.CapitalSocial, Verdict.JeNeSaisPas, "aucun capital inscrit au registre (personne physique ou capital absent)")),
                CapitalAbsent: "capital variable inscrit sans montant"),
        };
        var e = Evaluation.Evaluer(depots, table);
        var js = Rapport.Jugements(e, table);
        var memes = js.Where(j => j.V2 is { } a && a != Rendu.NonJuge && j.V3 is { } b && b != Rendu.NonJuge).ToList();
        Exiger(memes.Count == 2 && memes.All(j => j.Controle == "presence_compte_de_resultat"),
               $"mêmes jugements : le compte de résultat des deux dépôts communs, pas la signature que le moteur V3 ne juge pas ({memes.Count})");
        Exiger(Rapport.CauseNonJugeV3(depots[0].V3!, "presence_signature") == "lecture IA fermée"
               && Rapport.CauseNonJugeV3(depots[0].V3!, "coherence_titre_intitule") == "contrôle absent du moteur V3"
               && Rapport.CauseNonJugeV3(depots[2].V3!, "presence_compte_de_resultat") == "pièces non lues (introuvables)",
               "cause d'un jugement que le moteur V3 ne fait pas : lecture IA fermée, contrôle absent, pièces introuvables");
        var copie = new CopieComparee(3, [new ManqueCopie(2, 13105, ["aucune fiche société (INSCRIT_PM : x)"], []), new ManqueCopie(1, 142455, [], ["aucun capital inscrit"])],
                                      "Ici, ces 1 dossiers sont lus quand même dans la copie.");
        var x = new Contexte(DateTime.Now, "essai", "s", "p", "b", "pi", "l", 2, 1, 0, 2, 3, 2, 0, 2, 0, [], copie);
        var md = Rapport.Ecrire(x, e, table, [], 0.05, false);
        var defauts = md[md.IndexOf("### Défauts trouvés", StringComparison.Ordinal)..];
        string Ligne(string debut) => defauts.Split('\n').FirstOrDefault(l => l.StartsWith(debut, StringComparison.Ordinal))?.TrimEnd() ?? "(absente)";
        Exiger(Ligne("| IA de RIG v2 — ses dépôts |") == "| IA de RIG v2 — ses dépôts | 2 | 1 | 1 | 1 | 0 | 0 | 0 | 50 % (1/2) | 100 % (2/2) |",
               $"défauts trouvés : RIG v2 bloque un des deux défauts du dépôt réclamé et doute de l'autre : « en bloque » ({Ligne("| IA de RIG v2 — ses dépôts |")})");
        Exiger(Ligne("| Moteur V3 — tous ses dépôts |") == "| Moteur V3 — tous ses dépôts | 3 | 1 | 1 | 0 | 1 | 0 | 0 | 0 % (0/2) | 100 % (2/2) |",
               $"défauts trouvés : le moteur V3 le signale sans trancher ({Ligne("| Moteur V3 — tous ses dépôts |")})");
        Exiger(md.Contains("| `presence_signature` | 2 | lecture IA fermée ×2 | 0 |", StringComparison.Ordinal),
               "à part : la signature des deux dépôts, jugée par RIG v2 seule (lecture IA fermée)");
        Exiger(md.Contains("| Signature ou certification « conforme à l'original » | 1 | `presence_signature` | lecture IA fermée ×1 |", StringComparison.Ordinal),
               "synthèse expliquée : le motif de signature, que le moteur V3 ne lit pas porte IA fermée");
        Exiger(md.Contains("- **1** n'ont pour « je ne sais pas » que ces contrôles de lecture", StringComparison.Ordinal)
               && md.Contains("- **1** ont aussi un autre « je ne sais pas » (règle sur la base, pièce illisible ou mal classée, lecture sans réponse) ; contrôles en cause (dépôts) : `presence_compte_de_resultat` 1.", StringComparison.Ordinal),
               "synthèse expliquée : un « à revoir » par la seule lecture, un par un doute d'une pièce");
        Exiger(md.Contains("**« Impossible » : 1 dépôts**, sans synthèse : pièces introuvables (…) : dossier absent ×1", StringComparison.Ordinal),
               "synthèse expliquée : l'impossible par sa raison");
        Exiger(md.Contains("| Compte de résultat absent | 1 | `presence_compte_de_resultat` | je ne sais pas ×1 |", StringComparison.Ordinal),
               "synthèse expliquée : le motif du réclamé et ce qu'en rend le moteur V3");
        Exiger(md.Contains("**Cause « copie de dev incomplète »**", StringComparison.Ordinal) && md.Contains("- aucune fiche société : 1 dossier(s) — 13105.", StringComparison.Ordinal)
               && md.Contains("aucun capital inscrit, dossier(s) 142455", StringComparison.Ordinal),
               "copie de dev incomplète : nommée, le dossier en cause, et l'absence vraie (des deux bases) à part");
        Exiger(md.Contains("| dont cause « copie de dev incomplète » |", StringComparison.Ordinal), "« je ne sais pas » lus dans une copie incomplète : colonne de cause");
        Exiger(md.Contains("**« Aucun capital inscrit au registre » (1 dépôts), par cause lue dans le dossier qu'a lu le moteur :** capital variable inscrit sans montant ×1 (flux 3)", StringComparison.Ordinal),
               "« aucun capital inscrit » : la cause lue dans le dossier (capital variable sans montant) est nommée");

        // Les controles ajoutes en dca-1.3.0 (lot 10) : un depot reclame pour des frais que le moteur V3 reclame aussi (repere), un autre qu'il
        // laisse passer (non repere) ; un valide ou il passe. Le rapport compte les reperes et met RIG v2 en face sur les memes depots.
        var frais = new Motif("9PAYINPI", "Un règlement de : 9,19 euros pour les frais de retrait du rôle");
        var v2Frais = new AnalyseV2(new Dictionary<string, Rendu> { [ReglesDca.Frais] = Rendu.Bloque }, new Dictionary<string, string>(), null);
        var ajouts = new List<DossierMesure>
        {
            new(new DecisionGreffier(11, "N", [frais], []), v2Frais,
                A(11, EtatAnalyse.Finie, null, R(ReglesDca.Frais, Verdict.NonConforme, "1 frais dus", "Un règlement reste à faire"))),
            new(new DecisionGreffier(12, "O", [frais], []), null, A(12, EtatAnalyse.Finie, null, R(ReglesDca.Frais, Verdict.Conforme, "aucune relance"))),
            new(new DecisionGreffier(13, "V", [], []), v2Frais, A(13, EtatAnalyse.Finie, null, R(ReglesDca.Frais, Verdict.Conforme, "aucune relance"))),
        };
        var ea = Evaluation.Evaluer(ajouts, table);
        var mda = Rapport.Ecrire(x, ea, table, [], 0.05, false);
        Exiger(mda.Contains("**Dépôts réclamés ou refusés pour des frais** (parmi ceux qu'a analysés le moteur V3) : 2 — **repérés par le moteur V3 : 1** (", StringComparison.Ordinal),
               "contrôles ajoutés : deux dépôts réclamés pour frais, un repéré (non conforme), l'autre laissé passer");
        Exiger(mda.Contains("| Frais à régler `verification_frais_dca` | `dca-1.3.0` | conforme 2 · non conforme 1 | 3 | 66,7 % (2/3) | 0 | 1 | 0 | 2 | 100 % (2/2) | 50 % (1/2) | 1 |", StringComparison.Ordinal),
               $"contrôles ajoutés : jugements, accord, laissé passer, et RIG v2 sur les mêmes dépôts (bloque le validé) :\n{mda.Split('\n').FirstOrDefault(l => l.StartsWith("| Frais à régler `", StringComparison.Ordinal))}");
        // Pas de pourcentage sans jugement reel : un controle que le moteur V3 ne rend que « sans objet » (rien lu) n'a pas de taux d'accord.
        const string Identite = "verification_identite_signataire";
        var sansObjet = Enumerable.Range(21, 3).Select(f => new DossierMesure(new DecisionGreffier(f, "V", [], []), null,
            A(f, EtatAnalyse.Finie, null, R(Identite, Verdict.SansObjet, "aucune déclaration de confidentialité"), R(ReglesDca.Frais, Verdict.Conforme, "aucune relance")))).ToList();
        var es = Evaluation.Evaluer(sansObjet, table);
        var cs = es.V3Tous.ParControle[Identite];
        Exiger(cs.Juges == 0 && cs.Accords == 3 && cs.SansObjet == 3 && cs.TauxAccord is null && cs.RaisonSansTaux == "3 sans objet, rien lu",
               $"3 « sans objet » d'accord avec le dépôt validé : aucun jugement, aucun taux, la raison est dite ({cs})");
        Exiger(es.V3Tous.ParControle[ReglesDca.Frais].TauxAccord == 1.0, "jumeau : un contrôle qui rend « conforme » garde son taux (100 %)");
        var mds = Rapport.Ecrire(x, es, table, [], 0.05, false);
        var ligneIdentite = mds.Split('\n').Where(l => l.Contains($"`{Identite}`", StringComparison.Ordinal) && l.StartsWith("|", StringComparison.Ordinal)).ToList();
        Exiger(ligneIdentite.Count > 0 && ligneIdentite.All(l => !l.Contains("100 %", StringComparison.Ordinal) && !l.Contains("3/3", StringComparison.Ordinal)),
               $"rapport : aucune table ne montre un pourcentage pour le contrôle rendu seulement « sans objet » ({ligneIdentite.Count} lignes)");
        Exiger(ligneIdentite.Any(l => l.Contains("— (3 sans objet, rien lu)", StringComparison.Ordinal)), "rapport : « — » et la raison (3 sans objet, rien lu) à la place du taux");
        var unReel = Compte.Vide.Plus(Verite.Conforme, Rendu.Passe, sansObjet: true).Plus(Verite.Conforme, Rendu.Passe, sansObjet: true).Plus(Verite.Conforme, Rendu.Passe);
        Exiger(unReel.TauxAccord is { } tr && Math.Abs(tr - 1.0) < 1e-9, "jumeau : 2 sans objet et 1 conforme réel = un jugement réel, le taux s'affiche");
        Exiger(Compte.Vide.Plus(Verite.Conforme, Rendu.NeSaitPas).TauxAccord is null, "un contrôle qui ne rend que « je ne sais pas » n'a pas de taux non plus");

        // « Sans objet » est HORS taux : 2 conformes + 1 je ne sais pas + 5 sans objet = 2/3, jamais 7/8.
        var mixte = Enumerable.Range(31, 8).Select(f => new DossierMesure(new DecisionGreffier(f, "V", [], []), null,
            A(f, EtatAnalyse.Finie, null, f < 33 ? R(Identite, Verdict.Conforme, "déclaration lue")
                                        : f == 33 ? R(Identite, Verdict.JeNeSaisPas, "page illisible")
                                        : R(Identite, Verdict.SansObjet, "aucune déclaration de confidentialité"), R(ReglesDca.Frais, Verdict.Conforme, "aucune relance")))).ToList();
        var em = Evaluation.Evaluer(mixte, table);
        var cm = em.V3Tous.ParControle[Identite];
        Exiger(cm.SansObjet == 5 && cm.Juges == 3 && cm.AccordsRetenus == 2 && cm.TauxAccord is { } t23 && Math.Abs(t23 - 2.0 / 3) < 1e-9,
               $"2 conformes + 1 je ne sais pas + 5 sans objet : taux 2/3 (66,7 %), pas 7/8 ({cm}, {Garde.Pourcent(cm.TauxAccord)})");
        var mdm = Rapport.Ecrire(x, em, table, [], 0.05, false);
        var lignesMixte = mdm.Split('\n').Where(l => l.Contains($"`{Identite}`", StringComparison.Ordinal) && l.StartsWith("|", StringComparison.Ordinal)).ToList();
        Exiger(lignesMixte.Count > 0 && lignesMixte.All(l => !l.Contains("7/8", StringComparison.Ordinal) && !l.Contains("87,5", StringComparison.Ordinal)) && lignesMixte.Any(l => l.Contains("2/3", StringComparison.Ordinal) && l.Contains("(et 5 sans objet, hors jugements)", StringComparison.Ordinal)),
               $"rapport : le taux mixte est 2/3, avec « et 5 sans objet, hors jugements » à côté ({lignesMixte.Count} lignes)");
        // Relecture finale, objection 4 : aucun compte de jugements ne porte de « sans objet » -- jamais « dont N sans objet », et chaque
        // tableau compte 3 jugements (2 conformes, 1 je ne sais pas), jamais 8.
        Exiger(!SansObjetDansUnCompte(mdm, out var faute), $"rapport : aucun « dont N sans objet » ({faute})");
        // « Défauts trouvés » : « ne bloque pas à tort » sur les 11 jugements (8 frais conformes, 2 conformes et 1 je ne sais pas), sans les 5
        // « sans objet » (la mesure dca-1.9.0 en comptait 1 314 : 5 258/5 262 au lieu de 3 960 jugements).
        var ligneDefauts = mdm.Split('\n').FirstOrDefault(l => l.StartsWith("| Moteur V3 — tous ses dépôts | 8 |", StringComparison.Ordinal) && l.Contains("| 100 % (", StringComparison.Ordinal)) ?? "";
        Exiger(ligneDefauts.TrimEnd().EndsWith("| 100 % (11/11) |", StringComparison.Ordinal), $"défauts trouvés : « ne bloque pas à tort » sur 11 jugements, sans les 5 sans objet (« {ligneDefauts} »)");
        // Jumeau : la ligne de RIG v2 garde ses jugements la ou le moteur V3 rend « sans objet » (RIG v2 n'en rend pas) -- 8 conformes de
        // RIG v2 sur le controle de l'identite, quel que soit le verdict du moteur V3.
        var v2Identite = new AnalyseV2(new Dictionary<string, Rendu> { [Identite] = Rendu.Passe }, new Dictionary<string, string> { [Identite] = "Identité" }, null);
        var mdv2 = Rapport.Ecrire(x, Evaluation.Evaluer([.. mixte.Select(d => d with { V2 = v2Identite })], table), table, [], 0.05, false);
        var ligneV2 = mdv2.Split('\n').FirstOrDefault(l => l.StartsWith("| IA de RIG v2 — ses dépôts | 8 |", StringComparison.Ordinal)) ?? "";
        Exiger(ligneV2.TrimEnd().EndsWith("| 100 % (8/8) |", StringComparison.Ordinal), $"défauts trouvés : la ligne de RIG v2 garde ses 8 jugements, « sans objet » du moteur V3 compris (« {ligneV2} »)");
        Exiger(lignesMixte.Where(l => l.Contains("`verification_identite_signataire` | `dca-", StringComparison.Ordinal)).All(l => l.Contains("| 3 (et 5 sans objet, hors jugements) |", StringComparison.Ordinal)),
               $"rapport, contrôles ajoutés : « 3 (et 5 sans objet, hors jugements) » jugements V3 ({string.Join(" / ", lignesMixte)})");
        var baisse = Garde.Regressions(es.V3Tous, ScoreSection.De(new Mesure("V3") { }, "t", null, null, null), 0.05);
        Exiger(baisse.Count == 0, "garde : une référence vide ne refuse rien");
        var refTaux = new Mesure("V3"); refTaux.ParControle[Identite] = new Compte(3, 0, 3, 0, 0, 0);
        Exiger(Garde.Regressions(es.V3Tous, ScoreSection.De(refTaux, "t", null, null, null), 0.05).Any(g => g.Contains("plus aucun jugement réel", StringComparison.Ordinal)),
               "garde : un contrôle qui avait un accord et ne rend plus que « sans objet » est refusé");

        // Les contrôles de RIG v2 absents : toutes les réponses en base, y compris celles de dépôts pas encore traités (non mesurables).
        ReponseV2 Rep(int flux, bool tranche, string id) => new(flux, tranche, AnalyseV2.Lire($$"""{"filesProcessed":[{"codePj":"PJ_233","validations":[{"id":"{{id}}","resultat":"PAS DE CORRESPONDANCE","libelle":"Présence grand livre","explication":"écritures détaillées","valeurAttendue":"NON","valeurTrouvee":"OUI"}]}]}""", table)!);
        var tt = new System.Text.StringBuilder();
        Rapport.AbsentsDuMoteur(tt, ea, table, [Rep(31, false, "presence_grand_livre"), Rep(32, false, "presence_grand_livre"), Rep(33, true, "coherence_titre_intitule")]);
        var abs = tt.ToString().Split('\n');
        var lg = abs.FirstOrDefault(l => l.Contains("| `presence_grand_livre` |", StringComparison.Ordinal)) ?? "";
        Exiger(lg.Contains("2 sur 2 dépôts", StringComparison.Ordinal) && lg.Contains("non mesurable : aucun dépôt tranché", StringComparison.Ordinal),
               $"absents : presence_grand_livre (2 dépôts pas traités) est listé, non mesurable ({lg})");
        var lt = abs.FirstOrDefault(l => l.Contains("| `coherence_titre_intitule` |", StringComparison.Ordinal)) ?? "";
        Exiger(lt.Length > 0 && !lt.Contains("non mesurable", StringComparison.Ordinal) && lt.Contains("1 tranché(s)", StringComparison.Ordinal),
               $"jumeau : un absent rendu sur un dépôt tranché n'est pas « non mesurable » ({lt})");
    }

    /// <summary>La table : chaque controle nomme existe ; des motifs reels de RIG_DEV (18/12/2026) visent ce qu'il faut, et pas plus.</summary>
    private static void TestsTable(Correspondances table)
    {
        Console.WriteLine("=== table des motifs");
        var v3 = AnalyseV3.Catalogue.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var c in table.Regles.SelectMany(r => r.Controles).Distinct())
            Exiger(v3.Contains(c) || ControlesRigV2SansEquivalent.Contains(c), $"la table vise « {c} », contrôle du moteur V3 ou de RIG v2 connu");
        foreach (var (v2, c) in table.AliasV2) Exiger(v3.Contains(c), $"aliasV2 : « {v2} » mène à « {c} », contrôle du moteur V3");
        Exiger(Texte.Normaliser("Résultat d’affectation — CAC.") == " resultat d affectation cac ", $"normalisation : « {Texte.Normaliser("Résultat d’affectation — CAC.")} »");

        void Vise(string code, string texte, params string[] attendus)
        {
            var r = table.Rattacher(new Motif(code, texte));
            Exiger(r.Controles.SetEquals(attendus), $"« {Texte.Court(texte, 70)} » vise [{string.Join(", ", attendus)}] (rendu : [{string.Join(", ", r.Controles.Order())}])");
        }
        Vise("9LIB", "Merci de signer et certifier le bilan \"conforme à l'original\".", "presence_signature");
        Vise("9LIB", "Merci de joindre le compte de résultat, celui-ci est absent de votre dépôt.", "presence_compte_de_resultat");
        Vise("9LIB", "Vous avez nommé le compte de résultat \"bilan et compte de résultat\", merci de rectifier avec le bon libellé", "coherence_titre_intitule");
        Vise("9LIB", "Merci de joindre les annexes car vous dépassez les seuils de la micro-entreprise.", "presence_annexes");
        Vise("9LIB", "Merci de joindre le bilan et le compte de résultat, ceux-ci sont absent de votre dépôt.",
             "presence_bilan_actif", "presence_bilan_passif", "presence_compte_de_resultat");
        Vise("9PAYINPI", "Un règlement de : 9,19 euros pour les frais de retrait du rôle", "verification_frais_dca");
        Vise("9LIB", "Les holdings ne pourraient pas bénéficier de la confidentialité, veuillez prendre connaissance du courrier ci-joint.", "coherence_holding");
        Vise("9LIB", "Vous ne pouvez pas bénéficier de la confidentialité totale étant donné que les seuils de votre société", "taille_entreprise");
        Vise("9LIB", "Voulez-vous faire un second dépôt, sachant qu'il y a déjà eu un premier dépôt enregistré au greffe ?", "verification_exercice_deja_depose");
        Vise("9LIB", "Signer et joindre le rapport du CAC.", "presence_signature", "presence_rapport_cac");
        Vise("9LIB", "Rectifier la date de clôture comptable dans la synthèse qui est erronnée.", "verification_date_cloture");
        Vise("9LIB", "Veuillez corriger la date indiquée dans la déclaration de confidentialité (il est indiqué 31/12/223).", "verification_date_piece");
        Vise("CONFIR", "Votre demande doit être établie conformément au modèle défini à l'annexe 1-5 de l'article A. 123-61-1", "presence_declaration_confidentialite");
        Vise("9LIB", "Veuillez fournir l'attestation d'affectation du résultat de l'exercice clos le 31/12/2025.", "presence_affectation_resultat");
        // motifs-2 (lot 11) : les trois formes relevees sur RIG_DEV, non rattachees en motifs-1 ; et le jumeau « joindre le compte de resultat ».
        Vise("9LIB", "MErci de retirer le compte de résultat de la pièce du bilan, cela pourrait nuire à la confidentialité.", "presence_donnees_chiffrees_compte_resultat");
        Vise("9LIB", "Merci de retirer le compte de résultat de la pièce du bilan.", "presence_donnees_chiffrees_compte_resultat");
        Vise("9LIB", "Retirer le compte de résultat de la pièce du bilan, cela pourrait nuire à la confidentialité de vos comptes.", "presence_donnees_chiffrees_compte_resultat");

        // Les controles de RIG v2 encore absents du moteur V3 : chacun l'est vraiment, avec une cause admise et sa raison.
        foreach (var a in table.AbsentsV3)
            Exiger(!v3.Contains(a.Id) && !table.AliasV2.ContainsKey(a.Id) && Correspondances.CausesAbsence.Contains(a.Cause) && a.Pourquoi.Length > 40,
                   $"absentsV3 « {a.Id} » : absent du moteur V3, cause « {a.Cause} » admise ({string.Join(", ", Correspondances.CausesAbsence)}), raison écrite");
        Exiger(table.AbsentsV3.Select(a => a.Id).Distinct().Count() == table.AbsentsV3.Count, "absentsV3 : un contrôle n'y est qu'une fois");
        // Les 13 controles de RIG v2 absents en dca-1.2.0 : chacun est ajoute (moteur V3, alias compris) ou dit absent avec sa raison.
        foreach (var id in new[] { "coherence_forme_juridique", "coherence_titre_intitule", "coherence_type_document", "coherence_type_entreprise", "piece_multiple_fusionnee",
                                   "presence_articles_legaux", "presence_donnees_chiffrees_compte_resultat", "presence_texte_legal", "verification_date_piece",
                                   "verification_frais_dca", "verification_greffe", "verification_identite_signataire", "verification_rapport_complet" })
            Exiger(v3.Contains(table.Canonique(id)) ^ table.AbsentsV3.Any(a => a.Id == id),
                   $"« {id} » (absent en dca-1.2.0) : soit fait par le moteur V3 ({table.Canonique(id)}), soit dans absentsV3 — pas les deux, pas aucun");
        Exiger(Rapport.AbsentsDca120 == 13, "le point de départ du rapport : 13 contrôles de RIG v2 absents en dca-1.2.0");
        // Mot entier : « caché » n'est pas le CAC ; refus jumeau du cas « rapport du CAC » ci-dessus.
        Vise("9LIB", "Merci de retirer le passage caché du document.");
        // Une regle exclusive l'emporte : « illisibles » ne vise pas bilan_lisible dans le motif general INPMANQ.
        var general = table.Rattacher(new Motif("INPMANQ", "Pièces manquantes, non valides ou illisibles"));
        Exiger(general.HorsControle && !general.NonRattache, "INPMANQ : motif général, hors contrôle (règle exclusive)");
        var depot = table.Rattacher(new Motif("IN15J", "Suite à votre demande par mail, le dossier est rejeté."));
        Exiger(depot.HorsControle, "IN15J : demande du déposant, hors contrôle");
        var vide = table.Rattacher(new Motif("9LIB", "Veuillez"));
        Exiger(vide.NonRattache, "« Veuillez » seul : non rattaché");

        // L'avis d'essai du lot 5 (analyse 70 de la copie de dev) est ecarte ; ses jumeaux (autre controle, autre agent) restent des avis.
        Exiger(table.Ecarte(70, "presence_affectation_resultat", "Arthur.Lepley ") is not null, "l'avis d'essai du lot 5 (analyse 70) est écarté de la référence");
        Exiger(table.Ecarte(70, "presence_annexes", "arthur.lepley") is null, "un autre contrôle de la même analyse reste un avis de greffier");
        Exiger(table.Ecarte(70, "presence_affectation_resultat", "greffier.x") is null, "le même contrôle donné par un autre agent reste un avis de greffier");
    }

    /// <summary>La lecture de DMTDCA_JSON_IA : le plus severe gagne, PROCHE = je ne sais pas, les alias, un message d'echec = impossible.</summary>
    private static void TestsLectureV2(Correspondances table)
    {
        Console.WriteLine("=== lecture de l'IA de RIG v2");
        const string json = """
            {"filesProcessed":[{"codePj":"PJ_232","validations":[{"id":"presence_annexes","resultat":"CORRESPOND","libelleCourt":"Présence annexes"},
               {"id":"verification_continuite_exercices_kbis","resultat":"PROCHE"}]},
              {"codePj":"PJ_236","validations":[{"id":"presence_annexes","resultat":"PAS DE CORRESPONDANCE"},{"id":"verification_greffe","resultat":"NON DISPONIBLE"}]}],
             "additionalValidatorsProcessed":[{"validations":[{"id":"capital_social_bilan_vs_kbis","resultat":"CORRESPOND"}]}],
             "correspondanceGlobale":{"commentaire":"sans validations"}}
            """;
        var a = AnalyseV2.Lire(json, table)!;
        Exiger(a.Impossible is null, "JSON lu");
        Exiger(a.Rendus.GetValueOrDefault("presence_annexes") == Rendu.Bloque, "un contrôle jugé deux fois garde le plus sévère (PAS DE CORRESPONDANCE)");
        Exiger(a.Rendus.GetValueOrDefault("verification_continuite_exercices") == Rendu.NeSaitPas, "PROCHE = je ne sais pas, id ramené par aliasV2");
        Exiger(!a.Rendus.ContainsKey("verification_continuite_exercices_kbis"), "l'id RIG v2 aliasé ne reste pas sous son nom");
        Exiger(a.Rendus.GetValueOrDefault("capital_social_bilan_vs_kbis") == Rendu.Passe, "CORRESPOND = passe (validateurs additionnels lus)");
        Exiger(a.Rendus.GetValueOrDefault("verification_greffe") == Rendu.NeSaitPas, "un résultat inconnu = je ne sais pas, jamais passe");
        Exiger(a.Libelles.GetValueOrDefault("presence_annexes") == "Présence annexes", "libellé court gardé");
        Exiger(a.Synthese == "à réclamer", $"synthèse V2 d'un dépôt bloqué : à réclamer ({a.Synthese})");
        var echec = AnalyseV2.Lire("Aucun fichier PJ_XXX valide trouvé parmi les fichiers fournis.", table)!;
        Exiger(echec.Impossible is not null && echec.Rendus.Count == 0 && echec.Synthese == "impossible", "un message d'échec du service = analyse impossible, aucun contrôle");
        Exiger(AnalyseV2.Lire(null, table) is null && AnalyseV2.Lire("  ", table) is null, "pas de JSON = pas d'analyse RIG v2");
    }

    /// <summary>La reference : etat, motif, avis qui prime ; le comptage ; le rendu du moteur V3.</summary>
    private static void TestsReference(Correspondances table)
    {
        Console.WriteLine("=== référence et comptage");
        string[] controles = ["presence_compte_de_resultat", "presence_bilan_actif", "taille_entreprise", "presence_annexes", "bilan_lisible"];
        var cr = new Motif("9LIB", "Merci de joindre le compte de résultat, celui-ci est absent de votre dépôt.");

        var valide = Reference.Verites(new DecisionGreffier(1, "V", [], []), table, controles);
        Exiger(controles.All(c => valide.TryGetValue(c, out var v) && v.Verite == Verite.Conforme && v.Origine == "dépôt validé"), "dépôt validé sans motif : tout conforme");

        var reclame = Reference.Verites(new DecisionGreffier(2, "N", [cr], []), table, controles);
        Exiger(reclame.TryGetValue("presence_compte_de_resultat", out var r1) && r1.Verite == Verite.NonConforme, "réclamé : le contrôle visé est non conforme");
        Exiger(!reclame.ContainsKey("presence_bilan_actif"), "réclamé : un contrôle non visé n'est pas tranché");

        var valideApres = Reference.Verites(new DecisionGreffier(3, "V", [cr], []), table, controles);
        Exiger(valideApres["presence_compte_de_resultat"].Verite == Verite.NonConforme && valideApres["presence_bilan_actif"].Verite == Verite.Conforme,
               "réclamé puis validé : le visé non conforme, les autres conformes");

        var avis = Reference.Verites(new DecisionGreffier(4, "N", [cr],
            [new AvisGreffier("presence_compte_de_resultat", false, Verdict.NonConforme), new AvisGreffier("taille_entreprise", false, Verdict.Conforme),
             new AvisGreffier("presence_annexes", true, Verdict.NonConforme), new AvisGreffier("bilan_lisible", true, Verdict.JeNeSaisPas)]), table, controles);
        Exiger(avis["presence_compte_de_resultat"] == (Verite.Conforme, "avis du greffier"), "l'avis prime sur le motif (pas d'accord avec « Non conforme » = conforme)");
        Exiger(avis["taille_entreprise"].Verite == Verite.NonConforme, "pas d'accord avec « Conforme » = non conforme");
        Exiger(avis["presence_annexes"].Verite == Verite.NonConforme, "d'accord avec « Non conforme » = non conforme");
        Exiger(!avis.ContainsKey("bilan_lisible"), "un avis sur « Je ne sais pas » ne tranche rien");
        // Relecture finale, objection 3 : un avis sur « Je ne sais pas » ne tranche rien, mais n'ECARTE PAS le motif connu du controle.
        var avisSurDoute = Reference.Verites(new DecisionGreffier(5, "N", [cr], [new AvisGreffier("presence_compte_de_resultat", true, Verdict.JeNeSaisPas)]), table, controles);
        Exiger(avisSurDoute.TryGetValue("presence_compte_de_resultat", out var vd) && vd.Verite == Verite.NonConforme && vd.Origine.StartsWith("motif", StringComparison.Ordinal),
               $"un avis sur « Je ne sais pas » n'écarte pas le motif : le contrôle visé reste non conforme, par le motif ({(avisSurDoute.TryGetValue("presence_compte_de_resultat", out var vx) ? $"{vx.Verite}, {vx.Origine}" : "non tranché")})");
        var doutesValide = Reference.Verites(new DecisionGreffier(6, "V", [], [new AvisGreffier("bilan_lisible", false, Verdict.JeNeSaisPas)]), table, controles);
        Exiger(!doutesValide.ContainsKey("bilan_lisible") && doutesValide["presence_bilan_actif"] == (Verite.Conforme, "dépôt validé"),
               "jumeau : sans motif, l'avis sur « Je ne sais pas » d'un dépôt validé ne tranche rien ; les autres contrôles restent conformes");

        var c = Compte.Vide.Plus(Verite.Conforme, Rendu.Passe).Plus(Verite.NonConforme, Rendu.Bloque).Plus(Verite.NonConforme, Rendu.Passe)
                      .Plus(Verite.Conforme, Rendu.Bloque).Plus(Verite.Conforme, Rendu.NeSaitPas).Plus(Verite.NonConforme, Rendu.NonJuge);
        Exiger(c == new Compte(6, 1, 2, 1, 1, 1) && c.Juges == 5 && Math.Abs(c.TauxAccord!.Value - 0.4) < 1e-9, $"comptage : {c}, accord {Garde.Pourcent(c.TauxAccord)}");

        ResultatControle R(Verdict v, string raison) => new("x", "x", "x", v, null, raison, null, 1);
        Exiger(AnalyseV3.Rendre(R(Verdict.SansObjet, "")) == Rendu.Passe && AnalyseV3.Rendre(R(Verdict.NonConforme, "")) == Rendu.Bloque, "V3 : sans objet passe, non conforme bloque");
        Exiger(AnalyseV3.Rendre(R(Verdict.JeNeSaisPas, MoteurAnalyse.IaNonBranchee)) == Rendu.NonJuge, "V3 : « lecture IA non branchée » = non jugé");
        // Une lecture TENTEE par le code qui ne conclut pas (relecture finale, objection 3) : un vrai « je ne sais pas » du moteur, meme si la
        // lecture IA qui suivrait est fermee ; l'ancien comptage (avant dca-1.9.0) la disait « non jugée ».
        var tentee = R(Verdict.JeNeSaisPas, $"{LecturesParLeCode.Prefixe}taille pour « micro-entreprise » : total du bilan : aucune ligne chiffrée lue ; {MoteurAnalyse.IaNonBranchee}");
        Exiger(AnalyseV3.Rendre(tentee) == Rendu.NeSaitPas && AnalyseV3.TentativeDuCode(tentee.Raison) && !AnalyseV3.LectureIaFermee(tentee),
               "V3 : lecture tentée par le code, sans conclusion, puis porte IA fermée = je ne sais pas (pas « non jugé »)");
        Exiger(AnalyseV3.Rendre(tentee, ancienComptage: true) == Rendu.NonJuge, "V3, ancien comptage : la même tentative était « non jugée » (pour décomposer une baisse)");
        Exiger(AnalyseV3.LectureIaFermee(R(Verdict.JeNeSaisPas, MoteurAnalyse.IaNonBranchee)), "V3 : sans tentative du code, « lecture IA non branchée » reste « lecture IA fermée »");
        // L'exemple de la relecture : taille_entreprise a « 100 % sur 2 jugements » quand ses tentatives sans conclusion etaient non jugees.
        var taille = Compte.Vide.Plus(Verite.Conforme, Rendu.Passe).Plus(Verite.Conforme, Rendu.Passe).Plus(Verite.Conforme, AnalyseV3.Rendre(tentee))
                                .Plus(Verite.Conforme, AnalyseV3.Rendre(tentee));
        Exiger(taille is { Juges: 4, NeSaitPas: 2, NonJuges: 0 } && Math.Abs(taille.TauxAccord!.Value - 0.5) < 1e-9,
               $"taille : 2 conformes et 2 tentatives sans conclusion = 50 % sur 4 jugements, plus 100 % sur 2 ({Garde.Fraction(taille)})");
        Exiger(AnalyseV3.Rendre(R(Verdict.JeNeSaisPas, "pièces introuvables (\\\\x\\0000000001) : dossier absent")) == Rendu.NonJuge, "V3 : pièces introuvables = non jugé (étage 1 seul)");
        Exiger(AnalyseV3.Rendre(R(Verdict.JeNeSaisPas, "pièce illisible (a.pdf, page 2 : page sans texte)")) == Rendu.NeSaitPas, "V3 : une pièce illisible = je ne sais pas (jumeau : le moteur a tourné)");
        var g = Rapport.Generique("pièce illisible (1-Bilan SARL X.pdf, page 2 : sans texte (scan ?) ; 2-PV.pdf, page 3 : sans texte (scan ?)) dans « 0000089220 »");
        Exiger(g == "pièce illisible (…) dans « … »", $"rapport : le détail propre à un dépôt est masqué (« {g} »)");
    }

    /// <summary>La garde de non-regression : refus au-dela de la marge, acceptation a la borne (jumeau), controle disparu, bloques a tort. Les
    /// laisses passer a tort n'y sont plus (lot 18) : c'est la garde sans marge, <see cref="TestsZeroLaissePasser"/>.</summary>
    private static void TestsGarde()
    {
        Console.WriteLine("=== garde de non-régression");
        static Mesure M(Compte c) { var m = new Mesure("V3"); m.ParControle["x"] = c; return m; }
        var reference = ScoreSection.De(M(new Compte(20, 0, 18, 0, 2, 0)), "t", null, null, null); // accord 90 %, bloques 10 %
        Exiger(Garde.Regressions(M(new Compte(20, 0, 18, 0, 2, 0)), reference, 0.05).Count == 0, "même score : vert");
        Exiger(Garde.Regressions(M(new Compte(20, 0, 17, 0, 3, 0)), reference, 0.05).Count == 0, "accord 85 % contre 90 %, marge 5 points : vert (à la borne)");
        var pire = Garde.Regressions(M(new Compte(20, 0, 16, 0, 4, 0)), reference, 0.05);
        Exiger(pire.Any(g => g.StartsWith("x : accord 80 %", StringComparison.Ordinal)) && pire.Any(g => g.StartsWith("x : bloqués à tort", StringComparison.Ordinal)),
               $"accord 80 % contre 90 % : rouge sur l'accord et les bloqués à tort ({string.Join(" ; ", pire)})");
        Exiger(Garde.Regressions(M(new Compte(20, 0, 16, 0, 4, 0)), reference, 0.10).Count == 0, "même écart, marge 10 points : vert (la marge est réglable)");
        Exiger(Garde.Regressions(M(new Compte(20, 20, 0, 0, 0, 0)), reference, 0.05).Any(g => g.Contains("n'est plus jugé", StringComparison.Ordinal)),
               "un contrôle qui n'est plus jugé : rouge");
        Exiger(Garde.Regressions(M(new Compte(20, 0, 19, 0, 1, 0)), reference, 0).Count == 0, "mieux que la référence, marge nulle : vert");
    }

    /// <summary>
    /// LA GARDE « ZERO DEFAUT LAISSE PASSER » (lot 18), sans marge : (a) un depot reclame ou refuse qui sort « prêt à valider », (b) un controle
    /// Conforme ou Sans objet la ou le greffier a releve le defaut (motif ou avis), (c) un « prêt à valider » qui porte autre chose que des
    /// Conformes et des Sans objet justifies -- chacun rougit, et son jumeau (meme depot, verdict qui ne laisse pas passer) reste vert.
    /// </summary>
    private static void TestsZeroLaissePasser(Correspondances table)
    {
        Console.WriteLine("=== garde « zéro défaut laissé passer » (sans marge)");
        // Un Conforme porte sa preuve (lot 19 : sans elle, il ne laisse pas passer et le depot n'est jamais « prêt à valider »).
        var champ = Source.DeChamp("edi.ComptesRecus");
        ResultatControle R(string id, Verdict v, string raison = "lu", string? motif = null)
            => new(id, id, "t", v, v == Verdict.Conforme ? new Preuve("présente", champ, "présente", champ) : null, raison, motif, 1);
        Analyse A(int flux, params ResultatControle[] r) => new(flux, MoteurAnalyse.Version, EtatAnalyse.Finie, null, r, MoteurAnalyse.Synthetiser(r), null, DateTime.Today);
        const string Cr = "presence_compte_de_resultat", Bilan = "presence_bilan_actif";
        var cr = new Motif("9LIB", "Merci de joindre le compte de résultat, celui-ci est absent de votre dépôt.");
        List<string> Garder(params DossierMesure[] d) => Garde.LaissesPasser(Evaluation.Evaluer(d, table), table);

        // (b) le controle vise par le motif rend Conforme : laisse passer ; et le depot reclame sort « prêt à valider » : (a).
        var passe = Garder(new DossierMesure(new DecisionGreffier(1, "N", [cr], []), null, A(1, R(Cr, Verdict.Conforme), R(Bilan, Verdict.Conforme))));
        Exiger(passe.Count == 2 && passe.Any(p => p.StartsWith("flux 1 (réclamé) : le moteur V3 le dit « prêt à valider »", StringComparison.Ordinal))
               && passe.Any(p => p.Contains($"{Cr} : « conforme » alors que le greffier a relevé ce défaut", StringComparison.Ordinal)),
               $"réclamé pour le compte de résultat, rendu conforme : rouge deux fois, (a) et (b) ({string.Join(" | ", passe)})");
        // Jumeaux : le meme depot ou le moteur bloque (non conforme avec motif : à réclamer) ou doute (« je ne sais pas » : à revoir) -- vert.
        Exiger(Garder(new DossierMesure(new DecisionGreffier(2, "N", [cr], []), null, A(2, R(Cr, Verdict.NonConforme, "absent", "Joindre le compte de résultat"), R(Bilan, Verdict.Conforme)))).Count == 0,
               "jumeau : le même réclamé, rendu non conforme avec motif : vert");
        Exiger(Garder(new DossierMesure(new DecisionGreffier(3, "N", [cr], []), null, A(3, R(Cr, Verdict.JeNeSaisPas, "classement incertain"), R(Bilan, Verdict.Conforme)))).Count == 0,
               "jumeau : le même réclamé, rendu « je ne sais pas » (signalé au greffier) : vert");
        // (b) par « sans objet » : le depot passe ce controle sans qu'il ait ete lu.
        var sansObjet = Garder(new DossierMesure(new DecisionGreffier(4, "V", [cr], []), null, A(4, R(Cr, Verdict.SansObjet, "aucun compte de résultat attendu"), R(Bilan, Verdict.JeNeSaisPas, "page illisible"))));
        Exiger(sansObjet.Count == 1 && sansObjet[0].Contains($"{Cr} : « sans objet » alors que le greffier a relevé ce défaut", StringComparison.Ordinal),
               $"validé après réclamation, le contrôle réclamé rendu « sans objet » : rouge ({string.Join(" | ", sansObjet)})");
        // (a) seul : refuse pour un motif qu'aucun controle ne vise, et pourtant « prêt à valider ».
        var veuillez = new Motif("9LIB", "Veuillez");
        var refuse = Garder(new DossierMesure(new DecisionGreffier(5, "O", [veuillez], []), null, A(5, R(Cr, Verdict.Conforme), R(Bilan, Verdict.Conforme))));
        Exiger(refuse.Count == 1 && refuse[0].StartsWith("flux 5 (refusé) : le moteur V3 le dit « prêt à valider »", StringComparison.Ordinal),
               $"refusé pour un motif non rattaché, rendu « prêt à valider » : rouge ({string.Join(" | ", refuse)})");
        Exiger(Garder(new DossierMesure(new DecisionGreffier(6, "V", [], []), null, A(6, R(Cr, Verdict.Conforme), R(Bilan, Verdict.SansObjet, "aucun bilan attendu")))).Count == 0,
               "jumeau : un validé sans motif, « prêt à valider » : vert");
        // L'avis du greffier fait foi : pas d'accord avec « Conforme » = un defaut laisse passer.
        var avis = Garder(new DossierMesure(new DecisionGreffier(7, "V", [], [new AvisGreffier(Bilan, false, Verdict.Conforme)]), null, A(7, R(Cr, Verdict.Conforme), R(Bilan, Verdict.Conforme))));
        Exiger(avis.Count == 1 && avis[0].Contains($"(validé, avis du greffier), {Bilan} : « conforme »", StringComparison.Ordinal),
               $"avis « pas d'accord avec Conforme » : rouge ({string.Join(" | ", avis)})");
        // Relecture finale, objection 3 : le greffier a donne son avis sur le « je ne sais pas » d'une analyse PRECEDENTE ; le moteur
        // d'aujourd'hui rend Conforme le controle que son motif vise -- un defaut laisse passer, que l'avis ne doit pas cacher.
        var avisSurDoute = Garder(new DossierMesure(new DecisionGreffier(10, "N", [cr], [new AvisGreffier(Cr, true, Verdict.JeNeSaisPas)]), null,
                                                    A(10, R(Cr, Verdict.Conforme), R(Bilan, Verdict.JeNeSaisPas, "page illisible"))));
        Exiger(avisSurDoute.Count == 1 && avisSurDoute[0].Contains($"{Cr} : « conforme » alors que le greffier a relevé ce défaut", StringComparison.Ordinal),
               $"réclamé pour le compte de résultat, avis donné sur un ancien « je ne sais pas », rendu conforme aujourd'hui : rouge ({string.Join(" | ", avisSurDoute)})");
        Exiger(Garder(new DossierMesure(new DecisionGreffier(11, "N", [cr], [new AvisGreffier(Cr, true, Verdict.JeNeSaisPas)]), null,
                                        A(11, R(Cr, Verdict.JeNeSaisPas, "classement incertain"), R(Bilan, Verdict.Conforme)))).Count == 0,
               "jumeau : le même, rendu « je ne sais pas » aujourd'hui (signalé au greffier) : vert");
        // (c) une synthese « prêt à valider » ecrite par une version qui ne verifiait pas ses controles (synthese posee a la main ici).
        var incoherente = new Analyse(8, MoteurAnalyse.Version, EtatAnalyse.Finie, null, [R(Cr, Verdict.Conforme), R(Bilan, Verdict.JeNeSaisPas, "page illisible")], Synthese.PretAValider, null, DateTime.Today);
        var c = Garder(new DossierMesure(new DecisionGreffier(8, "V", [], []), null, incoherente));
        Exiger(c.Count == 1 && c[0].Contains($"« prêt à valider » avec {Bilan} « je ne sais pas »", StringComparison.Ordinal),
               $"« prêt à valider » qui porte un « je ne sais pas » : rouge ({string.Join(" | ", c)})");
        // (c) une synthese « prêt à valider » posee sur un Conforme SANS preuve (lot 19) : rouge aussi.
        var sansPreuve = new Analyse(9, MoteurAnalyse.Version, EtatAnalyse.Finie, null, [R(Cr, Verdict.Conforme), R(Bilan, Verdict.Conforme) with { Preuve = null }], Synthese.PretAValider, null, DateTime.Today);
        var cp = Garder(new DossierMesure(new DecisionGreffier(9, "V", [], []), null, sansPreuve));
        Exiger(cp.Count == 1 && cp[0].Contains($"« prêt à valider » avec {Bilan} « conforme sans preuve »", StringComparison.Ordinal),
               $"« prêt à valider » qui porte un conforme sans preuve : rouge ({string.Join(" | ", cp)})");

        // Le rapport : la ligne de tete compte les defauts laisses passer et la section les nomme.
        var depots = new List<DossierMesure> { new(new DecisionGreffier(1, "N", [cr], []), null, A(1, R(Cr, Verdict.Conforme), R(Bilan, Verdict.Conforme))) };
        var x = new Contexte(DateTime.Now, "essai", "s", "p", "b", "pi", "l", 0, 1, 0, 0, 1, 1, 0, 1, 0, []);
        var md = Rapport.Ecrire(x, Evaluation.Evaluer(depots, table), table, [], 0.05, false);
        Exiger(md.Contains("| **Défauts laissés passer** (garde sans marge : 0 exigé) | **2 — ROUGE** |", StringComparison.Ordinal) && md.Contains("### Et les laissés passer à tort", StringComparison.Ordinal),
               "rapport : la tête compte les 2 défauts laissés passer, en rouge, et la section des laissés passer est écrite");
        Exiger(md.Contains("| **Prêt à valider** | 1 — validés par le greffier : 0 · réclamés : 1 · refusés : 0 |", StringComparison.Ordinal),
               "rapport : la tête dit combien de « prêt à valider » le greffier a validés, réclamés, refusés");
    }

    /// <summary>
    /// LES DEUX DEFAUTS LAISSES PASSER QUE LA GARDE A RELEVES SUR RIG_DEV (lot 18, dca-1.8.0 ; mesure du 19/12/2026), rejoues sur des dossiers
    /// du jeu : une declaration de confidentialite TOTALE pour un niveau « compte de résultat » (flux 71466) et une declaration jointe a un
    /// depot entierement public (flux 67473) ne passent plus -- « je ne sais pas », le depot part au greffier. Jumeaux : la bonne
    /// declaration, et aucune declaration, passent toujours ; des pieces introuvables ne passent pas.
    /// </summary>
    private static async Task TestsConfidentialiteLueAsync(string dossierJeu)
    {
        Console.WriteLine("=== confidentialité lue dans la déclaration jointe (défauts 71466 et 67473 de RIG_DEV)");
        T Lire<T>(string cas, string f) => JsonSerializer.Deserialize<T>(File.ReadAllText(Path.Combine(dossierJeu, cas, f)), Json.Options)!;
        static async Task<IReadOnlyList<ResultatControle>> Jouer(DossierDca d, PiecesDuFlux p)
            => (await new MoteurAnalyse(new LecteurPiecesJeu(p), null, QuestionsDca.Controles).AnalyserAsync(d, CancellationToken.None)).Resultats;
        static ResultatControle De(IReadOnlyList<ResultatControle> r, string id) => r.Single(x => x.Id == id);
        const string Niveau = "coherence_niveau_confidentialite", Declaration = "presence_declaration_confidentialite";
        const string TitreTotale = "DÉCLARATION DE CONFIDENTIALITÉ DES COMPTES ANNUELS - MICRO-ENTREPRISE";
        var totale = new PieceFlux("2-Déclaration de confidentialité.pdf",
            [new PagePiece(1, TitreTotale + "\nLes comptes annuels de la société ne seront pas rendus publics en application de l'article L.232-25 du code de commerce.")],
            [new Reperage(NaturePiece.DeclarationConfidentialite, 1, TitreTotale)]);

        // Niveau « compte de résultat » (cas 6) : sa declaration (« ne sera pas rendu public ») passe ; la declaration totale a sa place, non.
        var d6 = Lire<DossierDca>("6-valide-avis-greffier", "dossier.json");
        var p6 = Lire<PiecesDuFlux>("6-valide-avis-greffier", "pieces.json");
        var bonne = De(await Jouer(d6, p6), Niveau);
        Exiger(bonne.Verdict == Verdict.Conforme && bonne.Raison.Contains("est celle du compte de résultat", StringComparison.Ordinal),
               $"niveau 2 et déclaration du compte de résultat : conforme, sa phrase citée ({bonne.Verdict} -- {bonne.Raison})");
        var pTotale = p6 with { Pieces = [.. p6.Pieces.Select(x => x.Reperages.Any(r => r.Nature == NaturePiece.DeclarationConfidentialite) ? totale : x)] };
        var mauvaise = De(await Jouer(d6, pTotale), Niveau);
        Exiger(mauvaise.Verdict == Verdict.JeNeSaisPas && mauvaise.Raison.Contains("est celle des comptes annuels (confidentialité totale)", StringComparison.Ordinal)
               && mauvaise.Raison.Contains("déclaration à remplacer", StringComparison.Ordinal),
               $"niveau 2 et déclaration TOTALE jointe (flux 71466) : « je ne sais pas », plus conforme ({mauvaise.Verdict} -- {mauvaise.Raison})");

        // Depot entierement public (cas 4) : sans declaration, il passe ; une declaration jointe, ou des pieces introuvables, non.
        var d4 = Lire<DossierDca>("4-valide-scan", "dossier.json");
        var p4 = Lire<PiecesDuFlux>("4-valide-scan", "pieces.json");
        var sans = await Jouer(d4, p4);
        Exiger(De(sans, Declaration).Verdict == Verdict.SansObjet && De(sans, Niveau).Verdict == Verdict.Conforme,
               $"dépôt public sans déclaration jointe : sans objet et conforme ({De(sans, Declaration).Verdict}, {De(sans, Niveau).Verdict})");
        var avec = await Jouer(d4, p4 with { Pieces = [.. p4.Pieces, totale] });
        Exiger(De(avec, Declaration) is { Verdict: Verdict.JeNeSaisPas } jd && jd.Raison.Contains("dépôt entièrement public", StringComparison.Ordinal)
               && De(avec, Niveau).Verdict == Verdict.JeNeSaisPas,
               $"dépôt public avec une déclaration jointe (flux 67473) : « je ne sais pas » sur les deux contrôles ({De(avec, Declaration).Verdict} -- {De(avec, Declaration).Raison} ; {De(avec, Niveau).Verdict})");
        var introuvables = await Jouer(d4, PiecesDuFlux.Introuvable(OptionsPieces.DossierDuFlux(@"\\essai\partage", d4.Flux.IdFlux), "dossier absent"));
        Exiger(De(introuvables, Declaration).Verdict == Verdict.JeNeSaisPas && De(introuvables, Niveau).Verdict == Verdict.JeNeSaisPas
               && AnalyseV3.Rendre(De(introuvables, Declaration)) == Rendu.NonJuge,
               "dépôt public aux pièces introuvables : ni sans objet ni conforme — non jugé, faute de pièces");
    }

    /// <summary>
    /// LA SYNTHESE (MoteurAnalyse.Synthetiser, lot 18) : « Prêt à valider » seulement si l'analyse a des controles et que CHACUN est Conforme
    /// AVEC SA PREUVE (lot 19 : ce qui est trouve et sa source -- un champ de la base, ou une piece, sa page et la phrase citee --, ce qui est
    /// attendu et sa source) ou Sans objet AVEC sa raison ; un Conforme sans preuve ou a la preuve incomplete, un seul « Je ne sais pas », un
    /// Non conforme (avec motif : à réclamer, sans : à revoir), un Sans objet sans raison, une liste vide ou un verdict inconnu l'empechent.
    /// </summary>
    private static void TestsSynthese()
    {
        Console.WriteLine("=== synthèse du moteur : « prêt à valider » seulement sur des contrôles qui laissent passer, chacun avec sa preuve");
        var champ = Source.DeChamp("rcs.Exercice.DateCloture");
        var page = Source.DePiece("PV AGO 2025.pdf", 2, "Fait à Grenoble, le 30 juin 2026");
        var prouve = new Preuve("30/06/2026", page, "après le 31/12/2025", champ);
        ResultatControle R(string id, Verdict v, string raison = "lu", string? motif = null, Preuve? p = null) => new(id, id, "t", v, p, raison, motif, 1);
        ResultatControle C(string id, Preuve? p) => R(id, Verdict.Conforme, p: p);
        Synthese S(params ResultatControle[] r) => MoteurAnalyse.Synthetiser(r);
        var c1 = C("a", prouve);

        // Un Conforme sans sa preuve ne laisse PAS passer (relecture finale du plan, objection 1) : « à revoir », jamais « prêt à valider ».
        Exiger(S(c1, C("b", null)) == Synthese.AReviser && !MoteurAnalyse.LaissePasser(C("b", null)),
               "un conforme SANS preuve : à revoir, jamais prêt à valider");
        Exiger(!MoteurAnalyse.LaissePasser(C("b", prouve with { DeTrouve = new Source(Piece: "PV AGO 2025.pdf", Page: 2) })),
               "un conforme dont la source est une pièce sans phrase citée : ne laisse pas passer");
        Exiger(!MoteurAnalyse.LaissePasser(C("b", prouve with { DeTrouve = new Source(Piece: "PV AGO 2025.pdf", Phrase: "Fait à Grenoble") })),
               "un conforme dont la source est une pièce sans page : ne laisse pas passer");
        Exiger(!MoteurAnalyse.LaissePasser(C("b", prouve with { DeTrouve = new Source() })), "un conforme à la source vide : ne laisse pas passer");
        Exiger(!MoteurAnalyse.LaissePasser(C("b", prouve with { Trouve = " " })), "un conforme sans valeur trouvée : ne laisse pas passer");
        Exiger(!MoteurAnalyse.LaissePasser(C("b", prouve with { Attendu = "" })), "un conforme sans valeur attendue : ne laisse pas passer");
        Exiger(!MoteurAnalyse.LaissePasser(C("b", prouve with { DAttendu = new Source(Piece: "PV AGO 2025.pdf") })),
               "un conforme dont l'attendu n'a pas de source complète : ne laisse pas passer");
        // Les jumeaux acceptes : la meme preuve complete, source de champ ou source de piece (page + phrase).
        Exiger(MoteurAnalyse.LaissePasser(C("b", new Preuve("1 500,00 €", champ, "1 500,00 €", champ))), "un conforme prouvé par un champ de la base : laisse passer");
        Exiger(MoteurAnalyse.LaissePasser(C("b", prouve)), "un conforme prouvé par une pièce, sa page et sa phrase : laisse passer");
        Exiger(S(c1, C("b", new Preuve("1 500,00 €", champ, "1 500,00 €", champ))) == Synthese.PretAValider, "deux conformes prouvés : prêt à valider");
        Exiger(S(c1, C("b", prouve)) == Synthese.PretAValider, "tous conformes, chacun avec sa preuve : prêt à valider");
        Exiger(S(c1, R("b", Verdict.SansObjet, "aucune confidentialité demandée")) == Synthese.PretAValider, "conforme et sans objet justifié : prêt à valider");
        Exiger(S(c1, R("b", Verdict.JeNeSaisPas, "page illisible")) == Synthese.AReviser, "un seul « je ne sais pas » : à revoir");
        Exiger(S(c1, R("b", Verdict.NonConforme, "écart")) == Synthese.AReviser, "un non conforme sans motif : à revoir");
        Exiger(S(c1, R("b", Verdict.NonConforme, "absent", "Joindre la pièce")) == Synthese.AReclamer, "un non conforme avec motif : à réclamer");
        Exiger(S(c1, R("b", Verdict.SansObjet, " ")) == Synthese.AReviser, "un « sans objet » sans raison (non justifié) : à revoir, jamais prêt à valider");
        Exiger(S() == Synthese.AReviser, "aucun contrôle rendu : à revoir, jamais prêt à valider");
        Exiger(S(c1, R("b", (Verdict)42)) == Synthese.AReviser, "un verdict inconnu : à revoir, jamais prêt à valider");
        Exiger(MoteurAnalyse.LaissePasser(c1) && MoteurAnalyse.LaissePasser(R("b", Verdict.SansObjet, "pas de CAC")) && !MoteurAnalyse.LaissePasser(R("b", Verdict.SansObjet, ""))
               && !MoteurAnalyse.LaissePasser(R("b", Verdict.JeNeSaisPas)) && !MoteurAnalyse.LaissePasser(R("b", Verdict.NonConforme)),
               "LaissePasser : conforme prouvé, sans objet justifié — rien d'autre");
    }

    /// <summary>
    /// LES MEMES JUGEMENTS DES DEUX COTES (relecture finale, objection 2) : un « sans objet » du moteur V3 sort des DEUX lignes du tableau de
    /// tete, qui portent alors le meme nombre de jugements. LA BAISSE DECOMPOSEE (objection 4) : d'une reference a une mesure, la part de
    /// chaque controle, dont la somme est l'ecart du total ; une reference en baisse ne s'ecrit pas si le rapport ne la decompose pas.
    /// </summary>
    private static void TestsMemesEtBaisses(Correspondances table)
    {
        Console.WriteLine("=== mêmes jugements des deux côtés ; baisse décomposée contrôle par contrôle");
        var champ = Source.DeChamp("edi.ComptesRecus");
        ResultatControle R(string id, Verdict v, string raison = "lu") => new(id, id, "t", v, v == Verdict.Conforme ? new Preuve("x", champ, "x", champ) : null, raison, null, 1);
        Analyse A(int flux, params ResultatControle[] r) => new(flux, MoteurAnalyse.Version, EtatAnalyse.Finie, null, r, MoteurAnalyse.Synthetiser(r), null, DateTime.Today);
        static AnalyseV2 V2(params (string Id, Rendu R)[] r) => new(r.ToDictionary(x => x.Id, x => x.R), new Dictionary<string, string>(), null);
        const string Cr = "presence_compte_de_resultat", Decl = "presence_declaration_confidentialite", Bilan = "presence_bilan_actif";
        // Deux depots valides : RIG v2 juge les trois controles des deux ; le moteur V3 rend la declaration « sans objet » sur le premier.
        var depots = new List<DossierMesure>
        {
            new(new DecisionGreffier(1, "V", [], []), V2((Cr, Rendu.Passe), (Decl, Rendu.Passe), (Bilan, Rendu.Passe)),
                A(1, R(Cr, Verdict.Conforme), R(Decl, Verdict.SansObjet, "aucune confidentialité demandée"), R(Bilan, Verdict.Conforme))),
            new(new DecisionGreffier(2, "V", [], []), V2((Cr, Rendu.Passe), (Decl, Rendu.Bloque), (Bilan, Rendu.Passe)),
                A(2, R(Cr, Verdict.Conforme), R(Decl, Verdict.Conforme), R(Bilan, Verdict.JeNeSaisPas, "page illisible"))),
        };
        var e = Evaluation.Evaluer(depots, table);
        var x = new Contexte(DateTime.Now, "essai", "s", "p", "b", "pi", "l", 2, 0, 0, 2, 2, 2, 0, 2, 0, []);
        var md = Rapport.Ecrire(x, e, table, [], 0.05, false);
        var lignes = md[md.IndexOf("## En tout — sur les mêmes jugements", StringComparison.Ordinal)..].Split('\n')
                       .Where(l => l.StartsWith("| IA de RIG v2 |", StringComparison.Ordinal) || l.StartsWith("| Moteur V3 |", StringComparison.Ordinal)).Take(2)
                       .Select(l => l.Split('|')[4].Trim()).ToList();
        Exiger(lignes is ["5", "5"] && md.Contains("sort des **deux** lignes (1 couples ici)", StringComparison.Ordinal),
               $"mêmes jugements : le « sans objet » du moteur V3 sort des deux lignes — 5 jugements de chaque côté ({string.Join(" / ", lignes)})");

        // La baisse decomposee. Avant : « a » juge 5 fois sur 10 (5 non jugés), « b » 10 fois, d'accord ; « c » doute 1 fois sur 10 (96 %).
        // Apres : « a » tente les 10 et doute de 4, « b » bloque 1 a tort, « c » inchange (80 %). Parts : a -13,33 points, b -3,33, c +0,67 (son
        // doute pese sur 30 jugements au lieu de 25) ; somme = -16 = l'ecart du total, au centieme de point pres.
        Mesure M(params (string Id, Compte C)[] cs) { var m = new Mesure("V3"); foreach (var (id, c) in cs) m.ParControle[id] = c; return m; }
        var c = new Compte(10, 0, 9, 0, 0, 1);
        var mApres = M(("a", new Compte(10, 0, 6, 0, 0, 4)), ("b", new Compte(10, 0, 9, 0, 1, 0)), ("c", c));
        var avant = ScoreSection.De(M(("a", new Compte(10, 5, 5, 0, 0, 0)), ("b", new Compte(10, 0, 10, 0, 0, 0)), ("c", c)), "t", "2026-12-18 16:03", null, null, tentativesComptees: false)
                    with { VersionMoteur = "dca-1.4.0" };
        var apres = ScoreSection.De(mApres, "t", "2026-12-19 03:26", null, null);
        var parts = PartDeBaisse.Decomposer(avant, apres);
        Exiger(parts is [{ Controle: "a", Change: true } pa, { Controle: "b", Change: true } pb, { Controle: "c", Change: false } pc]
               && Math.Abs(pa.Points + 40.0 / 3) < 1e-9 && Math.Abs(pb.Points + 10.0 / 3) < 1e-9 && Math.Abs(pc.Points - 100 * (1.0 / 25 - 1.0 / 30)) < 1e-9
               && Math.Abs(parts.Sum(p => p.Points) - 100 * (apres.Total.TauxAccord!.Value - avant.Total.TauxAccord!.Value)) < 1e-9,
               $"décomposition : a -13,33, b -3,33, c inchangé +0,67 ; somme = l'écart du total ({string.Join(" ; ", parts.Select(p => $"{p.Controle} {p.Points:0.##}"))})");
        Exiger(parts.FirstOrDefault()?.CeQuiAChange() is { } ch && ch.Contains("5 jugement(s) tenté(s) en plus (non jugés 5 → 0)", StringComparison.Ordinal)
               && ch.Contains("je ne sais pas 0 → 4", StringComparison.Ordinal), $"décomposition : ce qui a changé pour « a », en clair ({parts.FirstOrDefault()?.CeQuiAChange()})");
        var t = new StringBuilder();
        Rapport.Baisses(t, e, table, [avant], apres);
        var texte = t.ToString();
        Exiger(texte.Contains(Rapport.TitreEtape(avant, apres), StringComparison.Ordinal) && texte.Contains("**-16,0 pt**", StringComparison.Ordinal)
               && texte.Contains("| Contrôles inchangés (1) | | | +0,7 pt |", StringComparison.Ordinal)
               && texte.Contains("**Le comptage a changé entre les deux**", StringComparison.Ordinal),
               "rapport : l'étape dca-1.4.0 → cette mesure, l'écart de -16 points, la part des contrôles inchangés et le changement de comptage sont écrits");
        var regressions = Garde.Regressions(mApres, avant, 0.05);
        Exiger(regressions.Count == 4 && Garde.NonDecomposees(texte, avant, apres, regressions).Count == 0,
               $"une baisse décomposée dans le rapport, contrôle par contrôle : la référence peut être réécrite ({string.Join(" | ", regressions)})");
        var sansB = string.Join('\n', texte.Split('\n').Where(l => !l.Contains("`b` |", StringComparison.Ordinal)));
        Exiger(Garde.NonDecomposees(sansB, avant, apres, regressions) is ["b"], "jumeau : la ligne de « b » manque — la référence n'est pas réécrite, « b » est nommé");
        Exiger(Garde.NonDecomposees("", avant, apres, regressions).Count == 3, "jumeau : aucune décomposition écrite — rien n'est réécrit");
    }

    /// <summary>Aucune base de greffe en production : le refus est fait AVANT toute connexion, au site d'appel du mode mesure.</summary>
    private static async Task TestsProductionAsync(Correspondances table, string racine, string cheminScore)
    {
        Console.WriteLine("=== bases autorisées");
        Exiger(MesureBase.Refus(@"SQL-PROD\PROD", "RIG_GRENOBLE") is not null, "SQL-PROD\\PROD / RIG_GRENOBLE refusée");
        Exiger(MesureBase.Refus(@"SQL-DEV\DEV", "RIG_GRENOBLE") is not null, "SQL-DEV\\DEV / une autre base que RIG_DEV ou RIG_RECETTE : refusée");
        Exiger(MesureBase.Refus(@"sql-dev\dev", "rig_dev") is null, "SQL-DEV\\DEV / RIG_DEV acceptée (jumeau du refus)");
        Exiger(MesureBase.Refus("127.0.0.1,14330", "rigv3_rep_RIGDEV_v3_20261201_195429") is null, "le serveur SQL local des bancs est accepté");
        var debut = DateTime.Now;
        var code = await MesureAsync(Arguments.Lire(["--mesure", "--serveur", @"SQL-PROD\PROD", "--base", "RIG_GRENOBLE", "--rapport", Path.Combine(Path.GetTempPath(), "jamais.md")]),
                                     table, racine, cheminScore);
        Exiger(code == 2 && (DateTime.Now - debut).TotalSeconds < 2 && !File.Exists(Path.Combine(Path.GetTempPath(), "jamais.md")),
               $"--mesure sur une base de production : refusé (code {code}) sans connexion ni rapport");
    }
}
