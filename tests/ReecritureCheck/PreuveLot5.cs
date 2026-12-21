using System.Diagnostics;
using System.IO.Compression;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using RigV3.Reecriture;
using RigV3.Serveur.Import;

/// <summary>
/// LA PREUVE EN VRAI : le lot 5 a passé à la main 15 tables V2 (les diligences) à leurs tables V3. L'outil repart du même code, celui du
/// commit d'avant, et son résultat est comparé au leur, chaîne par chaîne. Chaque différence est rangée :
///   même sens     l'outil a gardé l'ancien nom en alias (AS) là où la main a renommé la lecture ; ou la colonne est qualifiée autrement ;
///   à la main     l'outil n'y a pas touché ET l'a listé ;
///   non signalé   l'outil n'y a pas touché et ne l'a pas dit : un échec ;
///   à juger       rien de tout cela : « outil faux » ou « main fausse ». Un échec tant que ce n'est pas tranché ici, par écrit : 0 veut
///                 donc dire 0 outil faux et 0 main fausse.
/// Rien de ce que l'outil change n'échappe à la comparaison : ni un type de paramètre, ni un membre que la main a réécrit ou retiré.
/// La correspondance est celle du commit du lot 5, lue dans son source : un domaine refait plus tard ne change pas cette preuve.
/// </summary>
static class PreuveLot5
{
    private const string Avant = "880d22ec";
    private const string Main = "529e1817";

    public static string Depot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !Directory.Exists(Path.Combine(d.FullName, "Base", "migrations"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("racine du dépôt introuvable au-dessus de " + AppContext.BaseDirectory);
    }

    public static async Task JouerAsync(Action<bool, string, string> exiger, bool contreLaBase, string temporaire)
    {
        Console.WriteLine();
        Console.WriteLine($"D. L'outil rejoué sur {Avant} (avant le lot 5), comparé à {Main} (fait à la main)");
        var avant = Extraire(Avant, temporaire);
        var main = Extraire(Main, temporaire);
        var cartes = Cartes(Path.Combine(main, "Serveur", "Import", "ReglesDiligencesRcs.cs"));
        exiger(cartes.Count == 15, "D. les 15 tables du lot 5 sont lues dans sa correspondance", $"{cartes.Count} tables");
        var correspondance = Correspondance.De(cartes, [.. cartes.Select(c => c.V2)], Correspondance.LireMigrations(Path.Combine(main, "Base", "migrations")));
        exiger(correspondance.Fautes.Count == 0, "D. la correspondance et la migration RCS-001 disent la même chose", string.Join("\n", correspondance.Fautes));

        var bilan = Moteur.Executer(CodeCs.Lire(avant), correspondance);
        Console.WriteLine(string.Join('\n', new Rapport(bilan, ecrit: false).Resume().Split('\n').Select(l => "        " + l.TrimEnd())));
        var reecrites = bilan.Lectures.Count(l => l.Reecrite);
        exiger(bilan.Lectures.Count == 176 && reecrites >= 159, $"D. lectures v2.TABLE : {bilan.Lectures.Count}, réécrites seules {reecrites}, listées {bilan.Lectures.Count - reecrites} (au moins 159 sur 176)", "");
        var laissees = bilan.Lectures.Where(l => !l.Reecrite).ToList();
        foreach (var g in laissees.GroupBy(l => l.Raison.Split(" (Serveur/")[0].Split(" : ")[0]).OrderByDescending(g => g.Count())) Console.WriteLine($"        {g.Count(),4}  laissées : {g.Key}");
        exiger(laissees.All(l => l.Raison.Length > 0 && bilan.ALaMain.Any(c => c.Fichier == l.Fichier && c.Raison == l.Raison)), "D. chaque lecture laissée a sa raison et sa ligne au rapport", string.Join("\n", laissees));

        var outil = bilan.Fichiers().ToDictionary(f => bilan.Code.Relatif(f.Key), f => f.Value);
        var comparaison = new Comparaison(bilan, correspondance);
        comparaison.Comparer(avant, main, outil);
        foreach (var g in comparaison.Ecarts.GroupBy(e => e.Rang).OrderBy(g => g.Key))
            foreach (var x in g.GroupBy(e => e.Quoi).OrderByDescending(x => x.Count()))
                Console.WriteLine($"        {x.Count(),4}  {Titre(g.Key)} : {x.Key}");
        Console.WriteLine($"        {comparaison.Identiques,4}  chaînes changées par les deux, à l'identique");
        string Liste(Rang r) => string.Join("\n", comparaison.Ecarts.Where(e => e.Rang == r).Select(e => $"{e.Fichier}:{e.Ligne} {e.Quoi}\n    outil {e.Outil}\n    main  {e.Main}"));
        exiger(comparaison.Identiques > 100 && comparaison.Ecarts.Any(e => e.Rang == Rang.MemeSens), "D. la comparaison compare : des chaînes identiques, et des différences de même sens", "");
        exiger(comparaison.Ecarts.All(e => e.Rang != Rang.AJuger), $"D. différences : {comparaison.Ecarts.Count(e => e.Rang == Rang.MemeSens)} « même sens », {comparaison.Ecarts.Count(e => e.Rang == Rang.AJuger)} « outil faux » ou « main fausse »", Liste(Rang.AJuger));
        exiger(comparaison.Ecarts.All(e => e.Rang != Rang.NonSignale), "D. 0 oubli muet : ce que la main a changé et pas l'outil est au rapport", Liste(Rang.NonSignale));

        // Contre-épreuve : la comparaison voit-elle une réécriture fausse, et un oubli non listé ?
        const string dca = "Serveur/Socle/AnalyseDepots/DossierDca.cs";
        var faux = new Comparaison(bilan, correspondance);
        faux.Comparer(avant, main, new Dictionary<string, string>(outil) { [dca] = outil[dca].Replace("r.IdDiligence = g.Id", "r.Id = g.Id", StringComparison.Ordinal).Replace("g.EtatRelance AS DLGRC_ETAT_RELANCE", "g.EtatDiligence AS DLGRC_ETAT_RELANCE", StringComparison.Ordinal) });
        exiger(faux.Ecarts.Any(e => e.Rang == Rang.AJuger && e.Fichier == dca), "D. contre-épreuve : deux colonnes échangées dans le résultat de l'outil, la comparaison les voit", "");
        var seul = new Comparaison(bilan, correspondance);
        seul.Comparer(avant, main, new Dictionary<string, string>(outil) { [dca] = outil[dca].Replace("SqlDbType.DateTime)", "SqlDbType.DateTime2)", StringComparison.Ordinal) });
        exiger(seul.Ecarts.Count(e => e.Rang == Rang.AJuger) == 1, "D. contre-épreuve : un type de paramètre que l'outil est seul à changer se voit", "");
        var muet = new Bilan { Code = bilan.Code, Correspondance = correspondance };
        var oubli = new Comparaison(muet, correspondance);
        oubli.Comparer(avant, main, outil);
        exiger(oubli.Ecarts.Any(e => e.Rang == Rang.NonSignale), "D. contre-épreuve : le même résultat sans son rapport, les oublis se voient", "");

        if (contreLaBase) await ContreLaBase.JouerAsync(exiger, bilan, cartes);
        else Console.WriteLine("        (« ReecritureCheck base » joue aussi chaque requête, avant et après, contre la base de dev)");
    }

    private static string Titre(Rang r) => r switch { Rang.MemeSens => "même sens", Rang.ALaMain => "à la main, listé", Rang.NonSignale => "NON SIGNALÉ", _ => "À JUGER" };

    // ------------------------------------------------------------ Les deux états du code, sortis de git

    private static string Extraire(string commit, string dossier)
    {
        var archive = Path.Combine(dossier, commit + ".zip");
        var git = new ProcessStartInfo("git") { WorkingDirectory = Depot(), RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in new[] { "archive", "--format=zip", "-o", archive, commit, "Serveur", "Pont", "Metier", "Contrats", "Base/migrations" }) git.ArgumentList.Add(a);
        using var p = Process.Start(git)!;
        var erreur = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"git archive {commit} : code {p.ExitCode}, {erreur}");
        var sortie = Path.Combine(dossier, commit);
        ZipFile.ExtractToDirectory(archive, sortie);
        return sortie;
    }

    private sealed record CarteDuLot5(string V2, string V3, string CleV2, (string V2, string V3)[] Colonnes) : CarteTable(V2, V3, CleV2, Colonnes)
    {
        public override string Schema => "rcs";
    }

    /// <summary>Les cartes « new("T", "Table", "CLE", [("A", "B"), ...]) » du source du lot 5.</summary>
    private static List<CarteTable> Cartes(string fichier)
    {
        static string Texte(SyntaxNode n) => ((LiteralExpressionSyntax)n).Token.ValueText;
        var cartes = new List<CarteTable>();
        foreach (var c in CSharpSyntaxTree.ParseText(File.ReadAllText(fichier)).GetRoot().DescendantNodes().OfType<ImplicitObjectCreationExpressionSyntax>())
        {
            if (c.ArgumentList.Arguments is not [var v2, var v3, var cle, { Expression: CollectionExpressionSyntax colonnes }]) continue;
            cartes.Add(new CarteDuLot5(Texte(v2.Expression), Texte(v3.Expression), Texte(cle.Expression),
                [.. colonnes.DescendantNodes().OfType<TupleExpressionSyntax>().Select(t => (Texte(t.Arguments[0].Expression), Texte(t.Arguments[1].Expression)))])
            {
                Conversions = c.Initializer?.Expressions.OfType<AssignmentExpressionSyntax>().Where(a => a.Left.ToString() == "Conversions")
                    .SelectMany(a => a.DescendantNodes().OfType<AssignmentExpressionSyntax>()).ToDictionary(a => Texte(a.Left.DescendantNodes().OfType<LiteralExpressionSyntax>().First()), a => RigV3.Serveur.Import.Conversion.EnType(Texte(a.Right))) ?? [],
            });
        }
        return cartes;
    }

    // ------------------------------------------------------------ La comparaison

    public enum Rang { MemeSens, ALaMain, NonSignale, AJuger }

    public sealed record Ecart(Rang Rang, string Quoi, string Fichier, int Ligne, string Outil, string Main);

    private sealed class Comparaison(Bilan bilan, Correspondance correspondance)
    {
        public List<Ecart> Ecarts { get; } = [];
        public int Identiques { get; private set; }

        /// <summary>Ce que la main a choisi comme nom pour une colonne que l'outil rend sous son nom V2, relevé dans les SQL : « g.Id AS DLGRC_ID_DLGRC » contre « g.Id AS IdDiligence ».</summary>
        private readonly HashSet<(string Ancien, string DeLaMain)> _noms = [];

        public void Comparer(string avant, string main, IReadOnlyDictionary<string, string> outil)
        {
            var fichiers = Directory.EnumerateFiles(main, "*.cs", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(main, f).Replace('\\', '/'))
                .Where(f => !f.StartsWith("Serveur/Import/", StringComparison.Ordinal) && File.Exists(Path.Combine(avant, f))).Order(StringComparer.Ordinal).ToList();
            var paires = new List<(string Fichier, SyntaxToken Avant, SyntaxToken Outil, SyntaxToken Main)>();
            foreach (var f in fichiers)
            {
                var a = File.ReadAllText(Path.Combine(avant, f));
                var m = File.ReadAllText(Path.Combine(main, f));
                var o = outil.GetValueOrDefault(f, a);
                if (o == m) continue;
                paires.AddRange(Aligner(f, a, o, m));
            }
            // Deux passes : les SQL d'abord, ils disent quel nom de la main répond à quel ancien nom.
            foreach (var p in paires.Where(p => p.Outil.ValueText.Contains(' '))) Juger(p.Fichier, p.Avant, p.Outil, p.Main);
            foreach (var p in paires.Where(p => !p.Outil.ValueText.Contains(' '))) Juger(p.Fichier, p.Avant, p.Outil, p.Main);
        }

        private static List<SyntaxToken> Jetons(SyntaxNode n) => [.. n.DescendantTokens()];

        /// <summary>
        /// Les chaînes des trois versions, mises en regard membre par membre. Un membre dont la main a changé le CODE (pas les chaînes) n'a pas
        /// d'équivalent dans l'outil, qui ne touche qu'aux chaînes : il est rangé à part, listé ou non signalé.
        /// </summary>
        private IEnumerable<(string, SyntaxToken, SyntaxToken, SyntaxToken)> Aligner(string fichier, string avant, string outil, string main)
        {
            static Dictionary<string, SyntaxNode> Membres(string texte)
            {
                var membres = new Dictionary<string, SyntaxNode>();
                foreach (var m in CSharpSyntaxTree.ParseText(texte).GetRoot().DescendantNodes().OfType<MemberDeclarationSyntax>().Where(m => m is not (BaseTypeDeclarationSyntax or BaseNamespaceDeclarationSyntax)))
                {
                    var nom = m switch
                    {
                        MethodDeclarationSyntax x => x.Identifier.ValueText, PropertyDeclarationSyntax x => x.Identifier.ValueText,
                        FieldDeclarationSyntax x => x.Declaration.Variables[0].Identifier.ValueText, _ => m.Kind().ToString(),
                    };
                    var type = string.Join('.', m.Ancestors().OfType<BaseTypeDeclarationSyntax>().Select(t => t.Identifier.ValueText));
                    for (var i = 0; ; i++) if (membres.TryAdd($"{type}.{nom}#{i}", m)) break;
                }
                return membres;
            }
            static bool Chaine(SyntaxToken t) => Assembleur.EstChaine(t);
            var (a, o, m) = (Membres(avant), Membres(outil), Membres(main));
            foreach (var (nom, deLOutil) in o.Where(x => !m.ContainsKey(x.Key) && a.GetValueOrDefault(x.Key)?.ToString() != x.Value.ToString()))
                Ecarts.Add(new Ecart(Rang.AJuger, "membre que l'outil change et que la main n'a plus", fichier, Ligne(deLOutil.GetFirstToken()), nom, ""));
            foreach (var (nom, deLaMain) in m)
            {
                if (!a.TryGetValue(nom, out var dAvant) || !o.TryGetValue(nom, out var deLOutil)) continue;
                var (ta, to, tm) = (Jetons(dAvant), Jetons(deLOutil), Jetons(deLaMain));
                for (var i = 0; i < ta.Count; i++)
                    if (!Chaine(ta[i]) && ta[i].Text != to[i].Text && (ta.Count != tm.Count || tm[i].Text != to[i].Text))
                        Ecarts.Add(new Ecart(Rang.AJuger, "code que l'outil est seul à changer", fichier, Ligne(ta[i]), to[i].Text, ta[i].Text));
                if (ta.Count == tm.Count && !ta.Zip(tm, to).Any(x => Chaine(x.First) != Chaine(x.Second) || !Chaine(x.First) && x.Second.Text != x.First.Text && x.Second.Text != x.Third.Text))
                {
                    for (var i = 0; i < tm.Count; i++)
                        if (Chaine(tm[i]) && ta[i].ValueText != tm[i].ValueText | ta[i].ValueText != to[i].ValueText)
                            if (to[i].ValueText == tm[i].ValueText) Identiques++;
                            else yield return (fichier, ta[i], to[i], tm[i]);
                    continue;
                }
                // La main a changé le code autour : chaque chaîne que l'outil y change doit quand même se retrouver, au même sens, dans les siennes.
                foreach (var (x, y) in ta.Zip(to).Where(x => Chaine(x.First) && x.First.ValueText != x.Second.ValueText))
                    if (tm.Any(t => Chaine(t) && t.ValueText == y.ValueText)) Identiques++;
                    else if (!tm.Any(t => Chaine(t) && Pareilles(y.ValueText, t.ValueText)))
                        Ecarts.Add(new Ecart(Rang.AJuger, "chaîne que la main n'a pas, même autrement écrite", fichier, Ligne(x), Court(y.ValueText), nom));
                var ligne = dAvant.GetLocation().GetLineSpan();
                var (debut, fin) = (ligne.StartLinePosition.Line + 1, ligne.EndLinePosition.Line + 1);
                var liste = bilan.ALaMain.Concat(bilan.Dynamiques).Where(c => c.Fichier == fichier && c.Ligne >= debut && c.Ligne <= fin).ToList();
                var signale = liste.Count > 0 || bilan.ALaMain.Any(c => c.Raison.Contains($"({fichier}:") && Enumerable.Range(debut, fin - debut + 1).Any(l => c.Raison.Contains($"{fichier}:{l})")));
                Ecarts.Add(Hors(fichier, nom) is { } raison ? new Ecart(Rang.ALaMain, raison, fichier, debut, nom, "")
                    : new Ecart(signale ? Rang.ALaMain : Rang.NonSignale, "code changé autour du SQL", fichier, debut, nom, nom));
            }
        }

        /// <summary>
        /// Les changements de la main qui ne découlent pas d'une lecture v2.TABLE : ils tiennent au code du pilote (Referentiels devenu ModeleNeuf),
        /// que la correspondance commune a réglé une fois pour toutes les tables.
        /// </summary>
        private static string? Hors(string fichier, string membre)
            => (fichier, membre) switch
            {
                ("Serveur/Socle/EcransGeneres/EcrivainRequetesMetier.cs", _) => "Referentiels devenu ModeleNeuf (carte commune du lot 5), sans lecture v2.TABLE",
                ("Serveur/Socle/EcransGeneres/RechercheSurveillancesV2.cs", "RechercheSurveillancesV2.EnNomsV3#0") => "Referentiels devenu ModeleNeuf (carte commune du lot 5), sans lecture v2.TABLE",
                _ => null,
            };

        private static int Ligne(SyntaxToken t) => t.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

        private static string Court(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) is var t && t.Length > 160 ? t[..160] + "…" : t;

        private void Juger(string fichier, SyntaxToken avant, SyntaxToken outil, SyntaxToken main)
        {
            void Ranger(Rang r, string quoi, string? o = null, string? m = null) => Ecarts.Add(new Ecart(r, quoi, fichier, Ligne(avant), Court(o ?? outil.ValueText), Court(m ?? main.ValueText)));
            var (a, o, m) = (avant.ValueText, outil.ValueText, main.ValueText);
            var touchee = a != o;
            // Une ligne du rapport vise la première ligne concernée de la chaîne.
            var derniere = Ligne(avant) + avant.Text.Count(c => c == '\n');
            bool Dans(List<Constat> liste) => liste.Any(c => c.Fichier == fichier && c.Ligne >= Ligne(avant) && c.Ligne <= derniere);

            if (!touchee && correspondance.TableDeColonne.ContainsKey(o))
            {
                // La lecture C# d'une colonne : l'outil a gardé le nom V2 en alias, la main a renommé les deux.
                if (Dans(bilan.LecturesGardees) && Equivaut(o, m)) Ranger(Rang.MemeSens, "lecture C# par l'ancien nom, tenu par AS ; la main l'a renommée");
                else if (Dans(bilan.ALaMain)) Ranger(Rang.ALaMain, "nom de colonne en donnée du C#, ou lecture d'une requête refusée");
                else Ranger(Rang.NonSignale, "nom de colonne laissé en V2");
                return;
            }
            if (!touchee && (Dans(bilan.ALaMain) || Dans(bilan.Dynamiques))) { Ranger(Rang.ALaMain, "chaîne listée par l'outil"); return; }
            if (!touchee && !Dans(bilan.LecturesGardees)) { Ranger(Rang.NonSignale, "chaîne laissée en V2"); return; }
            foreach (var (rang, quoi, x, y) in Differences(o, m)) Ranger(rang, quoi, x, y);
        }

        /// <summary>L'ancien nom que l'outil garde et le nom de la main désignent-ils la même colonne ?</summary>
        private bool Equivaut(string ancien, string deLaMain)
            => correspondance.TableDeColonne.TryGetValue(ancien, out var table) && string.Equals(correspondance.Tables[table].ColonneV3(ancien), deLaMain, StringComparison.OrdinalIgnoreCase)
               || _noms.Contains((ancien.ToUpperInvariant(), deLaMain.ToUpperInvariant()));

        /// <summary>Ces deux SQL ne diffèrent-ils que par des noms rendus ou une qualification ? Un essai raté ne laisse pas de nom retenu.</summary>
        private bool Pareilles(string outil, string main)
        {
            var avant = _noms.ToList();
            if (Differences(outil, main).ToList().All(d => d.Item1 == Rang.MemeSens)) return true;
            _noms.Clear();
            _noms.UnionWith(avant);
            return false;
        }

        private static List<string> Mots(string sql)
            => [.. Sql(sql).Where(j => j.TokenType is not (TSqlTokenType.WhiteSpace or TSqlTokenType.SingleLineComment or TSqlTokenType.MultilineComment or TSqlTokenType.EndOfFile)).Select(j => j.Text)];

        private static IList<TSqlParserToken> Sql(string texte) => new TSql160Parser(true).GetTokenStream(new StringReader(texte), out _);

        /// <summary>Les deux SQL mot à mot : seules passent les différences de nom rendu et de qualification ; le reste est à juger.</summary>
        private IEnumerable<(Rang, string, string, string)> Differences(string outil, string main)
        {
            var (o, m) = (Mots(outil), Mots(main));
            var (i, j) = (0, 0);
            string Autour(List<string> t, int k) => string.Join(' ', t.Skip(Math.Max(0, k - 6)).Take(14));
            bool Ancien(int k) => k < o.Count && correspondance.TableDeColonne.ContainsKey(o[k]);
            while (i < o.Count || j < m.Count)
            {
                if (i < o.Count && j < m.Count && o[i] == m[j]) { i++; j++; continue; }
                // « g.EtatRelance AS DLGRC_ETAT_RELANCE » contre « g.EtatRelance » : le même nom rendu, l'ancien contre le nouveau.
                if (i + 1 < o.Count && o[i].Equals("AS", StringComparison.OrdinalIgnoreCase) && Ancien(i + 1) && i > 0)
                {
                    _noms.Add((o[i + 1].ToUpperInvariant(), o[i - 1].ToUpperInvariant()));
                    yield return Equivaut(o[i + 1], o[i - 1]) ? (Rang.MemeSens, "AS ancien nom gardé ; la main rend le nouveau", o[i + 1], o[i - 1]) : (Rang.AJuger, "alias d'une autre colonne", Autour(o, i), Autour(m, j));
                    i += 2;
                    continue;
                }
                // « AS DLGRC_ID_DLGRC » contre « AS IdDiligence » ; ou une lecture de ce nom (« der.RLCRC_NUM_ORDRE » contre « der.NumeroOrdre »).
                if (Ancien(i) && j < m.Count)
                {
                    var alias = i > 1 && o[i - 1].Equals("AS", StringComparison.OrdinalIgnoreCase) && m[j - 1].Equals("AS", StringComparison.OrdinalIgnoreCase);
                    if (alias && !Equivaut(o[i], m[j])) _noms.Add((o[i].ToUpperInvariant(), m[j].ToUpperInvariant()));
                    yield return Equivaut(o[i], m[j]) ? (Rang.MemeSens, alias ? "AS ancien nom ; la main a choisi un autre alias" : "colonne d'une sous-requête relue par l'ancien nom", o[i], m[j])
                        : (Rang.AJuger, "une autre colonne", Autour(o, i), Autour(m, j));
                    i++;
                    j++;
                    continue;
                }
                // « rcs.Diligence.Id » contre « Diligence.Id ».
                if (j + 2 < m.Count && i < o.Count && m[j + 1] == "." && m[j + 2] == o[i] && correspondance.Tables.Values.Any(t => t.Schema == m[j] && t.V3 == o[i]))
                {
                    yield return (Rang.MemeSens, "colonne qualifiée par la table, sans son schéma", o[i], $"{m[j]}.{m[j + 2]}");
                    j += 2;
                    continue;
                }
                yield return (Rang.AJuger, "les deux SQL diffèrent", Autour(o, i), Autour(m, j));
                yield break;
            }
        }
    }
}
