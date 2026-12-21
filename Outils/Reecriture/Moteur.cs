using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace RigV3.Reecriture;

/// <summary>Un texte du source remplacé par un autre.</summary>
public sealed record Remplacement(SyntaxTree Arbre, int Debut, int Longueur, string Texte);

/// <summary>Une ligne du rapport : où, sur quoi, pourquoi, et les noms V3 proposés.</summary>
public sealed record Constat(string Fichier, int Ligne, string Raison, string Noms = "");

/// <summary>Un « v2.TABLE » du périmètre dans le code : réécrit, ou laissé avec sa raison.</summary>
public sealed record LectureV2(string Fichier, int Ligne, string Table, bool Reecrite, string Raison);

/// <summary>Ce que l'outil a fait, et ce qu'il laisse.</summary>
public sealed class Bilan
{
    public required CodeCs Code { get; init; }
    public required Correspondance Correspondance { get; init; }

    /// <summary>Les corrections à écrire, sans doublon ni chevauchement.</summary>
    public List<Remplacement> Remplacements { get; } = [];

    /// <summary>À refaire à la main : rien n'y a été touché.</summary>
    public List<Constat> ALaMain { get; } = [];

    /// <summary>Réécrit et prouvé, mais une nuance est à relire.</summary>
    public List<Constat> ARelire { get; } = [];

    /// <summary>Les endroits qui nomment le schéma v2 sans dire la table (« v2.{table} »), ou une table sans son schéma : ils peuvent en lire une du périmètre.</summary>
    public List<Constat> Dynamiques { get; } = [];

    /// <summary>Les noms V2 que le C# lit encore, tenus par un « AS ancien nom » du SQL réécrit.</summary>
    public List<Constat> LecturesGardees { get; } = [];

    /// <summary>Chaque « v2.TABLE » du périmètre : réécrit, ou listé.</summary>
    public List<LectureV2> Lectures { get; } = [];

    /// <summary>Les SQL réécrits, avant et après (la preuve contre une base : --sql).</summary>
    public List<(string Fichier, int Ligne, string Avant, string Apres)> Requetes { get; } = [];

    /// <summary>Le contenu de chaque fichier changé.</summary>
    public IReadOnlyDictionary<SyntaxTree, string> Fichiers()
        => Remplacements.GroupBy(r => r.Arbre).ToDictionary(g => g.Key, g =>
        {
            var texte = g.Key.GetText().ToString();
            foreach (var r in g.OrderByDescending(r => r.Debut).ThenByDescending(r => r.Longueur))
                texte = texte[..r.Debut] + r.Texte + texte[(r.Debut + r.Longueur)..];
            return texte;
        });
}

/// <summary>
/// L'OUTIL : trouve chaque texte du C# qui nomme une table ou une colonne du périmètre, le suit jusqu'au SQL entier où il finit, réécrit
/// ce SQL s'il se prouve, et liste le reste. Un morceau partagé (une constante employée par trois requêtes) ne change que si TOUS ses emplois
/// changent : un seul emploi refusé, et les trois restent en V2.
/// </summary>
public sealed class Moteur
{
    private readonly CodeCs _code;
    private readonly Correspondance _correspondance;
    private readonly Assembleur _assembleur;
    private readonly Aides _aides;
    private readonly AnalyseSql _sql;
    private readonly LecturesTypees _typees;
    private readonly Dictionary<ExpressionSyntax, Texte> _textes = [];
    private readonly HashSet<(SyntaxTree, int)> _aliasImposes = [];
    private readonly HashSet<SyntaxTree> _modifiables;

    /// <summary>Un texte entier du C# et ce qu'on en a tiré.</summary>
    private sealed class Texte
    {
        public required ExpressionSyntax Ou { get; init; }
        public required Assemblage Assemblage { get; init; }
        public TableVisee? NomDeTable { get; set; }
        public bool EstSql { get; set; }
        public (SyntaxTree Arbre, int Position, string Raison)? Refus { get; set; }

        /// <summary>Le nom d'une colonne écrit seul, qu'un appel accepté renomme avec sa table : il n'est pas un texte à part.</summary>
        public bool Absorbe { get; set; }

        public List<Remplacement> Remplacements { get; set; } = [];
        public List<(SyntaxTree Arbre, int Position, bool Alias)> Sorties { get; set; } = [];
        public List<ResultatSql> Resultats { get; set; } = [];
        public bool Accepte => Refus is null && Remplacements.Count > 0;
    }

    private Moteur(CodeCs code, Correspondance correspondance)
    {
        _code = code;
        _correspondance = correspondance;
        _assembleur = new Assembleur(code);
        _aides = new Aides(code, correspondance);
        _sql = new AnalyseSql(correspondance);
        _typees = new LecturesTypees(code);
        _modifiables = [.. code.Fichiers];
    }

    public static Bilan Executer(CodeCs code, Correspondance correspondance) => new Moteur(code, correspondance).Executer();

    private Bilan Executer()
    {
        var chaines = _code.Fichiers.SelectMany(a => a.GetRoot().DescendantTokens().Where(Assembleur.EstChaine)).ToList();
        var concernees = chaines.Where(Concerne).ToList();
        var noms = concernees.ToHashSet();
        foreach (var e in concernees.SelectMany(_assembleur.Emplois).Distinct())
        {
            var assemblage = _assembleur.Assembler(e);
            if (assemblage.Jetons.Any(noms.Contains)) _textes[e] = Lire(e, assemblage);
        }
        var parJeton = new Dictionary<SyntaxToken, List<Texte>>();
        foreach (var t in _textes.Values)
            foreach (var j in t.Assemblage.Jetons)
                if (parJeton.TryGetValue(j, out var l)) l.Add(t);
                else parJeton[j] = [t];

        Aider(parJeton);
        for (var tour = 0; ; tour++)
        {
            var luParNom = LusParNom(chaines, parJeton);
            foreach (var t in _textes.Values.Where(t => t is { EstSql: true, Refus: null })) Reecrire(t, luParNom);
            // Un refus, un alias imposé par un autre emploi : ce qui en dépend se refait, jusqu'à ce que rien ne bouge.
            var bouge = Contaminer(parJeton) | Accorder();
            if (!bouge) break;
            if (tour > 40) throw new InvalidOperationException("La réécriture ne se stabilise pas : des morceaux se contredisent en boucle.");
        }
        return Rapporter(chaines, concernees, parJeton);
    }

    private bool Concerne(SyntaxToken t)
    {
        var texte = t.ValueText;
        return NomsV2.Mots(texte).Any(m => _correspondance.Designe(m.Mot)) || NomsV2.Tables(texte).Any(x => _correspondance.Concerne(x.Table));
    }

    private static (SyntaxTree, int, string) A(SyntaxNode ou, string raison) => (ou.SyntaxTree, ou.SpanStart, raison);

    // ------------------------------------------------------------ Lire un texte

    private Texte Lire(ExpressionSyntax e, Assemblage assemblage)
    {
        var t = new Texte { Ou = e, Assemblage = assemblage };
        var textes = t.Assemblage.Variantes;
        if (textes is [var seul] && NomsV2.Table(seul.Texte) is { } nom && _correspondance.Concerne(nom))
        {
            if (_correspondance.ALaMain.TryGetValue(nom, out var raison)) t.Refus = A(e, $"{nom} : {raison}");
            else t.NomDeTable = _correspondance.Tables[nom];
            return t;
        }
        var lus = textes.Select(x => _sql.Reecrire(x.Texte, ContexteSql.Prudent)).ToList();
        t.EstSql = lus.Any(l => l.EstSql);
        var sql = t.EstSql || t.Assemblage.Jetons.Any(j => RessembleASql(j.ValueText));
        if (!sql) return t;
        if (t.Assemblage.Jetons.Select(j => TableRangee(j.ValueText)).FirstOrDefault(x => x is not null) is { } rangee)
            t.Refus = A(e, $"SQL de RIG v2 rangé en donnée : « {rangee} » sans « v2. », traduit à l'exécution");
        else if (t.Assemblage.Inconnu is { } inconnu) t.Refus = A(inconnu.Ou, $"SQL assemblé en plusieurs chaînes : {inconnu.Raison}");
        else if (t.EstSql && lus.FirstOrDefault(l => !l.EstSql) is { } illisible) t.Refus = A(e, $"une des formes de ce SQL ne se lit pas ({illisible.Erreur ?? "aucune instruction"})");
        else if (!t.EstSql)
            t.Refus = A(e, Assemble(e) is { } ou ? $"SQL assemblé en plusieurs chaînes : ce morceau est ajouté par « {ou} »"
                : Commence(textes[0].Texte) && lus[0].Erreur is { } erreur ? $"SQL que l'analyseur ne lit pas ({erreur})"
                : "morceau de SQL hors de sa requête : son alias se définit ailleurs");
        return t;
    }

    /// <summary>« FROM RELANCE_RCS » : une table du périmètre sous son nom V2 nu.</summary>
    private string? TableRangee(string texte)
    {
        string avant = "";
        foreach (var (position, mot) in NomsV2.Mots(texte))
        {
            if (avant is "FROM" or "JOIN" or "INTO" or "UPDATE" && _correspondance.Concerne(mot) && (position == 0 || texte[position - 1] != '.')) return $"{avant} {mot}";
            avant = mot.ToUpperInvariant();
        }
        return null;
    }

    /// <summary>Le StringBuilder, la liste ou le « += » qui reçoit ce morceau ; null si c'est autre chose.</summary>
    private static string? Assemble(ExpressionSyntax e) => e.Parent switch
    {
        ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Append" or "AppendLine" or "Add" or "AddRange" or "Insert" or "Ajouter" } m } } => Assembleur.Court(m),
        InitializerExpressionSyntax or ExpressionElementSyntax => "une liste",
        AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.AddAssignmentExpression } a => Assembleur.Court(a.Left) + " +=",
        _ => null,
    };

    private static readonly HashSet<string> Instructions = new(StringComparer.OrdinalIgnoreCase) { "SELECT", "WITH", "INSERT", "UPDATE", "DELETE", "MERGE", "IF", "DECLARE" };
    private static readonly HashSet<string> MotsSql = new(Instructions, StringComparer.OrdinalIgnoreCase)
        { "FROM", "JOIN", "WHERE", "AND", "OR", "LIKE", "EXISTS", "APPLY", "ORDER", "CASE", "SET", "IS", "IN", "AS", "ON" };

    private static bool Commence(string texte) => Instructions.Contains(NomsV2.Mots(texte).FirstOrDefault().Mot ?? "");

    /// <summary>Un morceau de SQL plutôt qu'un message : un mot de SQL en capitales, ou « alias.COLONNE_V2 ».</summary>
    private bool RessembleASql(string texte)
    {
        var mots = NomsV2.Mots(texte).ToList();
        return Commence(texte) && mots.Count > 2 || mots.Any(m => MotsSql.Contains(m.Mot) && m.Mot == m.Mot.ToUpperInvariant() && mots.Count > 1)
               || mots.Any(m => m.Position > 1 && texte[m.Position - 1] == '.' && _correspondance.TableDeColonne.ContainsKey(m.Mot));
    }

    // ------------------------------------------------------------ Les aides qui prennent un nom de table

    private void Aider(Dictionary<SyntaxToken, List<Texte>> parJeton)
    {
        foreach (var t in _textes.Values.Where(t => t is { NomDeTable: not null, Refus: null }))
        {
            var jeton = t.Assemblage.Jetons.First();
            var appel = _aides.Analyser(t.Ou, jeton, t.NomDeTable!);
            if (appel.Refus is not null) t.Refus = A(appel.RefuseOu!, appel.Refus);
            else
                t.Remplacements = [.. appel.Chaines.Distinct().Select(c =>
                {
                    var guillemet = c.Jeton.Text.IndexOf('"') + 1;
                    return new Remplacement(c.Jeton.SyntaxTree!, c.Jeton.SpanStart + guillemet, c.Jeton.Text.Length - guillemet - 1, c.Neuf);
                })];
            if (appel.Refus is null)
                foreach (var seul in appel.Chaines.SelectMany(c => parJeton.GetValueOrDefault(c.Jeton) ?? []).Where(x => x != t && x is { NomDeTable: null, EstSql: false, Assemblage.Jetons.Count: 1, Ou: LiteralExpressionSyntax }))
                    seul.Absorbe = true;
        }
    }

    // ------------------------------------------------------------ Le SQL

    private Func<string, bool> LusParNom(List<SyntaxToken> chaines, Dictionary<SyntaxToken, List<Texte>> parJeton)
    {
        // Une chaîne qui n'est QUE le nom d'une colonne : le C# la lit, ou la passe à qui la lit. Celles qu'une aide renomme ne comptent plus.
        var renommees = _textes.Values.Where(t => t.NomDeTable is not null && t.Accepte).SelectMany(t => t.Remplacements).Select(r => (r.Arbre, r.Debut)).ToHashSet();
        var lus = chaines.Where(c => _correspondance.TableDeColonne.ContainsKey(c.ValueText) && !renommees.Contains((c.SyntaxTree!, c.SpanStart + c.Text.IndexOf('"') + 1)))
                         .Select(c => c.ValueText).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, noms) in Fabriques(chaines)) lus.UnionWith(noms);
        return lus.Contains;
    }

    private Dictionary<SyntaxToken, List<string>>? _fabriques;

    /// <summary>
    /// Les noms fabriqués par morceaux : « {prefixe}_VALEUR », « "R_CODEGREFFE_" + colonne », le préfixe d'une table passé en argument
    /// (« "R_NATUREDILI" »). Chaque morceau et les colonnes du périmètre qu'il peut former.
    /// </summary>
    private Dictionary<SyntaxToken, List<string>> Fabriques(List<SyntaxToken> chaines)
    {
        if (_fabriques is not null) return _fabriques;
        _fabriques = [];
        var prefixes = _correspondance.Tables.Values.Select(t => Liaison.Prefixe(t).TrimEnd('_')).Where(p => p.Length > 2).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var c in chaines)
        {
            var texte = c.ValueText;
            if (texte.Length == 0) continue;
            var mots = NomsV2.Mots(texte).ToList();
            if (mots.Count == 0) continue;
            var (trouAvant, trouApres) = Trous(c);
            string? debut = null, fin = null;
            if (mots.Count == 1 && mots[0].Mot.Length == texte.Length && prefixes.Contains(texte)) debut = texte + "_";
            else if (trouApres && NomsV2.EstLettre(texte[^1]) && mots[^1].Mot.Contains('_')) debut = mots[^1].Mot;
            else if (trouAvant && texte[0] == '_') fin = mots[0].Mot;
            if ((debut ?? fin) is not { Length: >= 3 }) continue;
            var noms = _correspondance.TableDeColonne.Keys.Where(n => debut is not null ? n.StartsWith(debut, StringComparison.OrdinalIgnoreCase) && n.Length > debut.Length
                                                                                       : n.EndsWith(fin!, StringComparison.OrdinalIgnoreCase)).ToList();
            if (noms.Count > 0) _fabriques[c] = noms;
        }
        return _fabriques;
    }

    /// <summary>Un morceau calculé touche-t-il cette chaîne, avant et après elle ? (interpolation ou +)</summary>
    private static (bool Avant, bool Apres) Trous(SyntaxToken c)
    {
        if (c.Parent is InterpolatedStringTextSyntax { Parent: InterpolatedStringExpressionSyntax i } texte)
        {
            var rang = i.Contents.IndexOf(texte);
            return (rang > 0, rang < i.Contents.Count - 1);
        }
        return c.Parent?.Parent is BinaryExpressionSyntax b && b.IsKind(SyntaxKind.AddExpression)
            ? (b.Right == c.Parent, b.Left == c.Parent || b.Parent is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } p && p.Left == b) : (false, false);
    }

    private void Reecrire(Texte t, Func<string, bool> luParNom)
    {
        t.Remplacements = [];
        t.Sorties = [];
        t.Resultats = [];
        var generique = LitSansNommer(t.Ou);
        foreach (var v in t.Assemblage.Variantes)
        {
            // Une chaîne interpolée est un seul morceau, ses trous exceptés.
            SyntaxNode? Morceau(int p) => v.Endroit(p, 1) is { } e ? e.Arbre.GetRoot().FindToken(e.Debut).Parent is var n && n is InterpolatedStringTextSyntax ? n.Parent : n : null;
            var contexte = new ContexteSql(n => generique || luParNom(n),
                p => v.Endroit(p, 1) is { } e && _aliasImposes.Contains((e.Arbre, e.Debut)),
                (a, b) => Morceau(a) is { } x && Morceau(b) is { } y && x == y);
            var r = _sql.Reecrire(v.Texte, contexte);
            t.Resultats.Add(r);
            if (r.Refus.Count > 0)
            {
                var (position, raison) = r.Refus[0];
                t.Refus = v.Pres(position) is { } pres ? (pres.Arbre, pres.Position, raison) : A(t.Ou, raison);
                return;
            }
            if (_typees.Faute(t.Ou, r) is { } faute) { t.Refus = A(faute.Ou, $"type de la colonne V3 : {faute.Raison}"); return; }
            foreach (var c in r.Corrections)
            {
                if (v.Endroit(c.Debut, c.Longueur) is not { } e || !_modifiables.Contains(e.Arbre))
                {
                    var pres = v.Pres(c.Debut);
                    t.Refus = (pres?.Arbre ?? t.Ou.SyntaxTree, pres?.Position ?? t.Ou.SpanStart,
                               $"nom construit par morceaux : « {v.Texte.Substring(c.Debut, Math.Max(c.Longueur, 1))} » ne vient pas d'une seule chaîne du code");
                    return;
                }
                t.Remplacements.Add(new Remplacement(e.Arbre, e.Debut, e.Longueur, c.Texte));
            }
            foreach (var (position, alias) in r.Sorties)
                if (v.Endroit(position, 1) is { } e) t.Sorties.Add((e.Arbre, e.Debut, alias));
        }
        t.Remplacements = [.. t.Remplacements.Distinct()];
    }

    /// <summary>
    /// La requête part-elle dans du code qui lit ses colonnes sans les nommer (« ligne[r.GetName(i)] ») ? Leurs noms deviennent alors des
    /// données : l'ancien est gardé. Regardé dans le fichier de la requête et dans ceux des méthodes qui la reçoivent, l'une après l'autre.
    /// </summary>
    private bool LitSansNommer(ExpressionSyntax e)
    {
        static bool Nomme(SyntaxTree a) => a.GetText().ToString().Contains(".GetName(", StringComparison.Ordinal) || a.GetText().ToString().Contains(".GetColumnSchema(", StringComparison.Ordinal);
        return Nomme(e.SyntaxTree) || e.Ancestors().OfType<InvocationExpressionSyntax>().FirstOrDefault() is { } appel
            && _code.Symbole(appel) is { DeclaringSyntaxReferences: [var d, ..] } && Nomme(d.SyntaxTree) || Receveurs(e, 0).Any(m => Nomme(m.Corps.SyntaxTree));
    }

    // ------------------------------------------------------------ Accorder les emplois d'un même morceau

    private const string Partage = "morceau partagé avec un autre SQL";

    /// <summary>Une chaîne corrigée par un texte et employée par un autre qui ne change pas : le premier ne change pas non plus.</summary>
    private bool Contaminer(Dictionary<SyntaxToken, List<Texte>> parJeton)
    {
        var bouge = false;
        bool encore;
        do
        {
            encore = false;
            foreach (var t in _textes.Values.Where(t => t.Accepte).ToList())
                foreach (var r in t.Remplacements)
                {
                    var jeton = r.Arbre.GetRoot().FindToken(Math.Max(0, r.Longueur == 0 ? r.Debut - 1 : r.Debut));
                    var autre = (parJeton.GetValueOrDefault(jeton) ?? []).FirstOrDefault(a => a != t && !a.Absorbe && !a.Remplacements.Contains(r) && !(a.Accepte && r.Longueur == 0));
                    if (autre is null && !t.Remplacements.Any(x => x.Debut < r.Debut + r.Longueur && r.Debut < x.Debut + x.Longueur && x.Arbre == r.Arbre && x != r)) continue;
                    t.Refus = autre is null ? (r.Arbre, r.Debut, "deux corrections se contredisent au même endroit")
                        : (r.Arbre, r.Debut, autre.Refus is { } x2 ? x2.Raison.StartsWith(Partage, StringComparison.Ordinal) ? x2.Raison
                                : $"{Partage}, refusé : {_code.Relatif(x2.Arbre)}:{CodeCs.Ligne(x2.Arbre, x2.Position)}, {x2.Raison}"
                            : $"la même chaîne sert ailleurs qu'en SQL ({_code.Relatif(autre.Ou.SyntaxTree)}:{CodeCs.Ligne(autre.Ou.SyntaxTree, autre.Ou.SpanStart)})");
                    t.Remplacements = [];
                    encore = bouge = true;
                    break;
                }
        } while (encore);
        return bouge;
    }

    /// <summary>La même colonne rendue garde son ancien nom pour un emploi et pas pour un autre : elle le garde pour tous.</summary>
    private bool Accorder()
    {
        var bouge = false;
        foreach (var g in _textes.Values.Where(t => t.Accepte).SelectMany(t => t.Sorties).GroupBy(s => (s.Arbre, s.Position)))
            if (g.Any(s => s.Alias) && g.Any(s => !s.Alias)) bouge |= _aliasImposes.Add(g.Key);
        return bouge;
    }

    // ------------------------------------------------------------ Le rapport

    private Constat Constater(SyntaxTree arbre, int position, string raison, IEnumerable<string>? textes = null)
        => new(_code.Relatif(arbre), CodeCs.Ligne(arbre, position), raison, textes is null ? "" : NomsProposes(textes));

    /// <summary>Les noms V3 des noms V2 d'un texte, pour qui le refait à la main.</summary>
    private string NomsProposes(IEnumerable<string> textes)
    {
        var noms = new List<string>();
        foreach (var texte in textes)
        {
            noms.AddRange(NomsV2.Tables(texte).Where(t => _correspondance.Tables.ContainsKey(t.Table)).Select(t => $"v2.{t.Table} → {_correspondance.Tables[t.Table].Cible}"));
            foreach (var (_, mot) in NomsV2.Mots(texte))
                if (_correspondance.Designe(mot) && _correspondance.Tables.TryGetValue(_correspondance.TableDeColonne[mot], out var t))
                    noms.Add($"{mot} → {t.ColonneV3(mot) ?? "(non reprise)"}");
        }
        var distincts = noms.Distinct().ToList();
        return string.Join(", ", distincts);
    }

    private Bilan Rapporter(List<SyntaxToken> chaines, List<SyntaxToken> concernees, Dictionary<SyntaxToken, List<Texte>> parJeton)
    {
        var b = new Bilan { Code = _code, Correspondance = _correspondance };
        var acceptes = _textes.Values.Where(t => t.Accepte).ToList();
        b.Remplacements.AddRange(acceptes.SelectMany(t => t.Remplacements).Distinct());
        var corriges = b.Remplacements.Select(r => (r.Arbre, r.Debut)).ToHashSet();
        var jetonsCorriges = b.Remplacements.Select(r => r.Arbre.GetRoot().FindToken(Math.Max(0, r.Longueur == 0 ? r.Debut - 1 : r.Debut))).ToHashSet();

        foreach (var t in acceptes.Where(t => t.EstSql))
            foreach (var (v, r) in t.Assemblage.Variantes.Zip(t.Resultats).Where(x => x.Second.Reecrit is not null))
            {
                b.Requetes.Add((_code.Relatif(t.Ou.SyntaxTree), CodeCs.Ligne(t.Ou.SyntaxTree, t.Ou.SpanStart), v.Texte, r.Reecrit!));
                foreach (var (position, note) in r.ARelire)
                    if (v.Pres(position) is { } p) b.ARelire.Add(Constater(p.Arbre, p.Position, note));
            }
        var parametres = new Parametres(_code).Adapter(acceptes.Where(t => t.EstSql).Select(t => (t.Ou, t.Resultats, t.Assemblage.Jetons)));
        b.Remplacements.AddRange(parametres.Remplacements.Distinct());
        b.ARelire.AddRange(parametres.ARelire.Select(x => Constater(x.Arbre, x.Position, x.Note)));

        // CE QUI RESTE : aucune chaîne qui porte encore un nom V2 du périmètre n'est sans une ligne au rapport, à SA ligne, avec sa raison.
        var rendus = _textes.Values.Where(t => t.Refus is null).SelectMany(t => t.Resultats).SelectMany(r => r.NomsRendus).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var restees = concernees.Where(j => !jetonsCorriges.Contains(j)).ToList();
        var enV2 = restees.Where(j => parJeton.GetValueOrDefault(j)?.Any(t => t is { Refus: not null, EstSql: true } or { Refus: not null, Assemblage.Inconnu: not null }) == true)
                          .SelectMany(j => NomsV2.Mots(j.ValueText)).Select(m => m.Mot).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var colonnesSeules = new List<SyntaxToken>();
        var raisons = new Dictionary<SyntaxToken, string>();
        foreach (var j in restees)
        {
            var texte = j.ValueText;
            var avant = b.ALaMain.Count;
            var refus = (parJeton.GetValueOrDefault(j) ?? []).Where(t => t.Refus is not null).OrderBy(t => t.Refus!.Value.Raison.StartsWith(Partage, StringComparison.Ordinal)).FirstOrDefault()?.Refus;
            if (refus is { } x)
            {
                var ligne = CodeCs.Ligne(x.Arbre, x.Position);
                var ailleurs = x.Arbre != j.SyntaxTree || Math.Abs(ligne - LigneDe(j)) > j.Text.Count(c => c == '\n') + 1;
                b.ALaMain.Add(new Constat(_code.Relatif(j.SyntaxTree!), LigneDe(j), x.Raison + (ailleurs && !x.Raison.StartsWith(Partage, StringComparison.Ordinal) ? $" ({_code.Relatif(x.Arbre)}:{ligne})" : ""), NomsProposes([texte])));
            }
            else if (_correspondance.Designe(texte))
            {
                if (!EstLecture(j)) colonnesSeules.Add(j);
                else if (rendus.Contains(texte)) b.LecturesGardees.Add(Constater(j.SyntaxTree!, j.SpanStart, $"lit {texte}, que l'alias du SQL garde"));
                else if (enV2.Contains(texte)) b.LecturesGardees.Add(Constater(j.SyntaxTree!, j.SpanStart, $"lit {texte}, d'une requête restée en V2"));
                else b.ALaMain.Add(Constater(j.SyntaxTree!, j.SpanStart, $"lit la colonne {texte}, qu'aucun SQL suivi ne rend", [texte]));
            }
            else if (parJeton.GetValueOrDefault(j)?.Any(t => t is { EstSql: true, Refus: null }) == true && !NomsV2.Tables(texte).Any(t => _correspondance.Concerne(t.Table)))
                b.LecturesGardees.Add(new Constat(_code.Relatif(j.SyntaxTree!), LigneDe(j), "SQL qui rend ou relit des colonnes sous leur nom V2, écrit en alias", NomsProposes([texte])));
            else b.ALaMain.Add(new Constat(_code.Relatif(j.SyntaxTree!), LigneDe(j),
                NomsV2.ChampDeFusion(texte, _correspondance) is { } champ ? $"champ de fusion {champ} : un modèle d'édition ou de courriel le nomme, il garde son nom V2"
                : "texte qui nomme une table ou une colonne V2 (message, trace), pas du SQL", NomsProposes([texte])));
            if (b.ALaMain.Count > avant) raisons[j] = b.ALaMain[^1].Raison;
        }
        // Les colonnes nommées une à une sur la même ligne (un dictionnaire, une liste) : une seule ligne du rapport.
        foreach (var g in colonnesSeules.GroupBy(j => (j.SyntaxTree, CodeCs.Ligne(j.SyntaxTree!, j.SpanStart))))
            b.ALaMain.Add(Constater(g.First().SyntaxTree!, g.First().SpanStart, "noms de colonne V2 en donnée du C# (liste, dictionnaire, argument)", g.Select(j => j.ValueText)));
        foreach (var (j, noms) in Fabriques(chaines).Where(f => parJeton.GetValueOrDefault(f.Key)?.Any(t => t.Accepte) != true))
            b.ALaMain.Add(Constater(j.SyntaxTree!, j.SpanStart, $"nom construit par morceaux : « {Assembleur.Court(j.Parent!)} » peut former {string.Join(", ", noms.Take(3))}{(noms.Count > 3 ? $" et {noms.Count - 3} autres" : "")}"));
        foreach (var ((arbre, position), raison) in _aides.GardesFermees) b.ALaMain.Add(Constater(arbre, position, raison));
        foreach (var t in acceptes.Where(t => t.EstSql))
            if (Receveurs(t.Ou, 0).Select(m => (m.Methode, Ou: m.Corps.DescendantTokens().Where(Assembleur.EstChaine).FirstOrDefault(SchemaSeul))).FirstOrDefault(m => m.Ou.RawKind != 0) is { Methode: not null } traducteur)
                b.ALaMain.Add(Constater(t.Ou.SyntaxTree, t.Ou.SpanStart, $"« {traducteur.Methode.Name} » reçoit ce SQL réécrit et traite « v2. » comme un texte ({_code.Relatif(traducteur.Ou.SyntaxTree!)}:{CodeCs.Ligne(traducteur.Ou.SyntaxTree!, traducteur.Ou.SpanStart)}) : lui apprendre les tables V3"));
        Dynamiser(chaines, b);

        foreach (var j in concernees)
        {
            var suivi = TexteSuivi.DeJeton(j);
            foreach (var (position, table) in NomsV2.Tables(suivi.Texte).Where(t => _correspondance.Concerne(t.Table)))
            {
                // « [v2].[T] » commence un caractère avant le mot.
                var reecrite = suivi.Endroit(position, 1) is { } e && (corriges.Contains((e.Arbre, e.Debut)) || corriges.Contains((e.Arbre, e.Debut - 1)));
                b.Lectures.Add(new LectureV2(_code.Relatif(j.SyntaxTree!), CodeCs.Ligne(j.SyntaxTree!, suivi.Endroit(position, 1)?.Debut ?? j.SpanStart), table.ToUpperInvariant(), reecrite,
                                             reecrite ? "" : raisons.GetValueOrDefault(j, "nommée dans un commentaire du SQL réécrit")));
            }
        }
        foreach (var liste in new[] { b.ALaMain, b.ARelire, b.LecturesGardees, b.Dynamiques })
        {
            var triee = liste.Distinct().OrderBy(c => c.Fichier, StringComparer.Ordinal).ThenBy(c => c.Ligne).ToList();
            liste.Clear();
            liste.AddRange(triee);
        }
        return b;
    }

    /// <summary>La table du périmètre que cette chaîne nomme sans schéma, écrite comme en V2. Un mot courant (SECTION, CHAMBRE) ne compte que seul.</summary>
    private string? NomNu(SyntaxToken j)
    {
        var texte = j.ValueText;
        foreach (var (position, mot) in NomsV2.Mots(texte))
            if ((mot.Contains('_') || mot.Length == texte.Length) && _correspondance.Concerne(mot) && mot == mot.ToUpperInvariant() && (position == 0 || texte[position - 1] != '.')) return mot;
        return null;
    }

    /// <summary>« v2.{table} », « "v2." + nom », Replace("v2.", ...) : le préfixe sans la table. Pas la fin d'une phrase (« dans RIG v2. »).</summary>
    private static bool SchemaSeul(SyntaxToken j)
    {
        var texte = j.ValueText.Replace("[", "").Replace("]", "").Replace("\\", "");
        return texte.EndsWith("v2.", StringComparison.OrdinalIgnoreCase) && (texte.Length == 3 || Trous(j).Apres && !texte.EndsWith("RIG v2.", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Les méthodes du dépôt qui reçoivent ce SQL : celle de l'appel, puis celles à qui elle le passe.</summary>
    private IEnumerable<(IMethodSymbol Methode, SyntaxNode Corps)> Receveurs(ExpressionSyntax sql, int profondeur)
    {
        if (profondeur > 4 || sql.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax appel } l } argument
            || _code.Symbole(appel) is not IMethodSymbol { DeclaringSyntaxReferences: [var d, ..] } m
            || m.OriginalDefinition.Parameters.ElementAtOrDefault(l.Arguments.IndexOf(argument)) is not { } p) yield break;
        yield return (m, d.GetSyntax());
        foreach (var suivante in _code.Emplois(p).SelectMany(n => Receveurs(n, profondeur + 1))) yield return suivante;
    }

    /// <summary>Le schéma v2 nommé sans sa table, et les listes de schémas qui ignorent celui des tables neuves.</summary>
    private void Dynamiser(List<SyntaxToken> chaines, Bilan b)
    {
        var schemas = _correspondance.Tables.Values.Select(t => t.Schema).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var j in chaines)
        {
            if (j.ValueText.Equals("v2", StringComparison.OrdinalIgnoreCase) && j.Parent?.Parent is ExpressionElementSyntax or InitializerExpressionSyntax)
            {
                var liste = j.Parent.Parent is InitializerExpressionSyntax ? j.Parent.Parent : j.Parent.Parent!.Parent!;
                foreach (var schema in schemas.Where(x => !liste.DescendantTokens().Any(t => t.ValueText.Equals(x, StringComparison.OrdinalIgnoreCase))))
                    b.ALaMain.Add(Constater(j.SyntaxTree!, j.SpanStart, $"liste de schémas qui nomme v2 sans {schema} (« {Assembleur.Court(liste)} ») : y ajouter {schema}"));
            }
            // « ("GREFFIER_ASSERMENTE", ...) », « (PAYS|CIVILITE)\b » : le nom nu d'une table, que du code préfixera peut-être de « v2. ».
            else if (NomNu(j) is { } nu && !b.ALaMain.Any(c => c.Ligne == CodeCs.Ligne(j.SyntaxTree!, j.SpanStart) && c.Fichier == _code.Relatif(j.SyntaxTree!)))
                b.Dynamiques.Add(Constater(j.SyntaxTree!, j.SpanStart, $"le nom nu de la table {nu}, en donnée du C#"));
            else if (SchemaSeul(j))
                b.Dynamiques.Add(Constater(j.SyntaxTree!, j.SpanStart, $"le schéma v2 sans sa table : « {Assembleur.Court(j.Parent is InterpolatedStringTextSyntax ? j.Parent.Parent! : j.Parent!)} »"));
        }
    }

    /// <summary>La ligne du premier nom V2 d'une chaîne.</summary>
    private int LigneDe(SyntaxToken j)
    {
        var suivi = TexteSuivi.DeJeton(j);
        var position = NomsV2.Mots(suivi.Texte).FirstOrDefault(m => _correspondance.Designe(m.Mot) || m.Mot.Equals("v2", StringComparison.OrdinalIgnoreCase)).Position;
        return CodeCs.Ligne(j.SyntaxTree!, suivi.Texte.Length > 0 ? suivi.Endroit(position, 1)?.Debut ?? j.SpanStart : j.SpanStart);
    }

    /// <summary>« r["COL"] », « r.GetOrdinal("COL") », « FormeLigne.Texte(r, "COL") » : une lecture d'une ligne rendue par une requête.</summary>
    private bool EstLecture(SyntaxToken j)
    {
        switch (j.Parent?.Parent)
        {
            case ArgumentSyntax { Parent: BracketedArgumentListSyntax { Parent: ElementAccessExpressionSyntax acces } }:
                return acces.Parent is not AssignmentExpressionSyntax a || a.Left != acces;
            case ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax appel } } argument:
                if (appel.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GetOrdinal" or "GetFieldValue" }) return true;
                return _code.Symbole(appel) is IMethodSymbol { DeclaringSyntaxReferences.Length: > 0 } m
                       && m.OriginalDefinition.Parameters.ElementAtOrDefault(appel.ArgumentList.Arguments.IndexOf(argument)) is { } p && Lit(p, []);
            default: return false;
        }
    }

    /// <summary>Ce paramètre ne sert-il qu'à lire une colonne d'une ligne (« r[nom] », GetOrdinal(nom), une autre méthode qui le fait) ?</summary>
    private bool Lit(IParameterSymbol p, HashSet<string> vus)
    {
        if (!vus.Add(p.ToDisplayString() + p.ContainingSymbol.ToDisplayString())) return true;
        var emplois = _code.Emplois(p).ToList();
        return emplois.Count > 0 && emplois.All(n => n.Parent switch
        {
            ArgumentSyntax { Parent: BracketedArgumentListSyntax { Parent: ElementAccessExpressionSyntax } } => true,
            ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax appel } l } argument =>
                appel.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "GetOrdinal" or "TryGetValue" or "GetValueOrDefault" or "ContainsKey" }
                || _code.Symbole(appel) is IMethodSymbol { DeclaringSyntaxReferences.Length: > 0 } m
                   && m.OriginalDefinition.Parameters.ElementAtOrDefault(l.Arguments.IndexOf(argument)) is { } suivant && Lit(suivant, vus),
            _ => false,
        });
    }
}
