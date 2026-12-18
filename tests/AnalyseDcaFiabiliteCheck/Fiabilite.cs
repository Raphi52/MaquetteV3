using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using RigV3.Serveur.Socle.AnalyseDepots;

namespace AnalyseDcaFiabiliteCheck;

// LA MESURE DE FIABILITE, sans base ni fichier : la reference (ce que le greffier a tranche), les verdicts des deux analyses (IA de RIG v2 lue
// dans DMTDCA_JSON_IA, moteur V3), le comptage controle par controle, la garde de non-regression et le rapport lisible. Program.cs la nourrit
// avec le jeu fige (Jeu/) ; MesureBase.cs avec RIG_DEV.

/// <summary>Un motif de reclamation ou de refus ecrit par le greffier (v2.MOTIF_EVENEMENT : MTFEV_CODE_MOTIF, MTFEV_TEXTE_MOTIF).</summary>
public sealed record Motif(string Code, string Texte);

/// <summary>Un avis du greffier sur UN controle d'une analyse V3 (soc.AvisAnalyseDepot, lot 4) : d'accord ou non avec le verdict
/// <see cref="VerdictJuge"/> que cette analyse rendait.</summary>
public sealed record AvisGreffier(string Controle, bool DAccord, Verdict VerdictJuge);

/// <summary>Ce que le greffier a tranche sur un depot : l'etat de la demande (V valide, N reclame, O refuse), ses motifs, ses avis.</summary>
public sealed record DecisionGreffier(int IdFlux, string Etat, IReadOnlyList<Motif> Motifs, IReadOnlyList<AvisGreffier> Avis)
{
    public string EtatLisible => Etat switch { "V" => "validé", "N" => "réclamé", "O" => "refusé", _ => Etat };
}

/// <summary>La verite d'un controle pour un depot, d'apres le greffier.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Verite>))]
public enum Verite { Conforme, NonConforme }

/// <summary>Ce qu'une analyse rend pour un controle, du point de vue du greffier : laisser passer, bloquer, ne pas savoir, ou ne pas l'avoir
/// juge du tout (controle absent de l'analyse, lecture IA non branchee, pieces introuvables).</summary>
public enum Rendu { Passe, Bloque, NeSaitPas, NonJuge }

// ------------------------------------------------------------------------------------------------------------------------------------
// LA TABLE DE CORRESPONDANCE (correspondances.json)
// ------------------------------------------------------------------------------------------------------------------------------------

/// <summary>Une regle de rattachement d'un motif aux controles (voir le « lisezMoi » de correspondances.json).</summary>
public sealed record RegleMotif(string Nom, IReadOnlyList<string> Codes, IReadOnlyList<IReadOnlyList<string>> Si, IReadOnlyList<string> Sauf,
                                IReadOnlyList<string> Controles, bool Exclusif)
{
    public bool Prend(Motif m, string texteNormalise)
        => (Codes.Any(c => c.Equals(m.Code.Trim(), StringComparison.OrdinalIgnoreCase))
            || Si.Any(cas => cas.All(morceau => texteNormalise.Contains(morceau, StringComparison.Ordinal))))
           && !Sauf.Any(s => texteNormalise.Contains(s, StringComparison.Ordinal));
}

/// <summary>Ce qu'un motif vise : les regles qui le prennent et les controles qu'elles nomment.</summary>
public sealed record Rattachement(Motif Motif, IReadOnlyList<RegleMotif> Regles)
{
    public IReadOnlySet<string> Controles => Regles.SelectMany(r => r.Controles).ToHashSet(StringComparer.Ordinal);
    public bool NonRattache => Regles.Count == 0;
    public bool HorsControle => Regles.Count > 0 && Controles.Count == 0;
}

/// <summary>Un avis de soc.AvisAnalyseDepot qui n'est PAS celui d'un greffier (essai d'un banc ou d'un developpeur) : le banc l'ecarte de la
/// reference. Il se reconnait a son analyse, son controle et son agent (soc.AvisAnalyseDepot.IdAnalyse, Controle, Agent).</summary>
public sealed record AvisEcarte(int IdAnalyse, string Controle, string Agent, string Pourquoi);

public sealed class Correspondances
{
    public required string Version { get; init; }
    public required IReadOnlyDictionary<string, string> AliasV2 { get; init; }
    public required IReadOnlyList<RegleMotif> Regles { get; init; }
    public IReadOnlyList<AvisEcarte> AvisEcartes { get; init; } = [];
    public string Chemin { get; init; } = "";

    private sealed record Fichier(string Version, Dictionary<string, string>? AliasV2, List<RegleFichier> Regles, List<AvisEcarte>? AvisEcartes);
    private sealed record RegleFichier(string Nom, List<string>? Codes, List<List<string>>? Si, List<string>? Sauf, List<string> Controles, bool Exclusif);

    public static Correspondances Lire(string chemin)
    {
        var f = JsonSerializer.Deserialize<Fichier>(File.ReadAllText(chemin), Json.Options)
                ?? throw new InvalidDataException($"{chemin} : fichier vide");
        if (string.IsNullOrWhiteSpace(f.Version)) throw new InvalidDataException($"{chemin} : « version » manquante");
        return new Correspondances
        {
            Version = f.Version, Chemin = chemin,
            AliasV2 = new Dictionary<string, string>(f.AliasV2 ?? [], StringComparer.Ordinal),
            Regles = [.. f.Regles.Select(r => new RegleMotif(r.Nom, r.Codes ?? [], [.. (r.Si ?? []).Select(cas => (IReadOnlyList<string>)[.. cas.Select(Texte.Morceau)])],
                                                              [.. (r.Sauf ?? []).Select(Texte.Morceau)], r.Controles, r.Exclusif))],
            AvisEcartes = f.AvisEcartes ?? [],
        };
    }

    /// <summary>L'avis ecarte de la liste qui designe cet avis (meme analyse, meme controle, meme agent), sinon null : c'est un avis de greffier.</summary>
    public AvisEcarte? Ecarte(int idAnalyse, string controle, string agent)
        => AvisEcartes.FirstOrDefault(a => a.IdAnalyse == idAnalyse && a.Controle.Equals(controle, StringComparison.Ordinal)
                                           && a.Agent.Equals(agent.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>L'id V3 d'un controle de l'IA de RIG v2 (aliasV2), sinon son propre id.</summary>
    public string Canonique(string idV2) => AliasV2.TryGetValue(idV2, out var c) ? c : idV2;

    public Rattachement Rattacher(Motif m)
    {
        var t = Texte.Normaliser(m.Texte);
        var prises = Regles.Where(r => r.Prend(m, t)).ToList();
        if (prises.Any(r => r.Exclusif)) prises = [.. prises.Where(r => r.Exclusif)];
        return new Rattachement(m, prises);
    }
}

public static class Texte
{
    /// <summary>Minuscules, sans accents, tout ce qui n'est ni lettre ni chiffre change en UN espace, un espace en tete et en fin : un morceau
    /// entoure d'espaces est donc un mot entier.</summary>
    public static string Normaliser(string? s)
    {
        var sb = new StringBuilder(" ");
        var espace = true;
        foreach (var ch in (s ?? "").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            var c = char.ToLowerInvariant(ch);
            if (char.IsLetterOrDigit(c)) { sb.Append(c); espace = false; }
            else if (!espace) { sb.Append(' '); espace = true; }
        }
        if (!espace) sb.Append(' ');
        return sb.ToString();
    }

    /// <summary>Un morceau de regle, normalise comme le texte ; ses espaces de tete et de fin ne sont gardes que s'il en avait.</summary>
    public static string Morceau(string m)
    {
        var n = Normaliser(m);
        if (!m.StartsWith(' ')) n = n.TrimStart();
        if (!m.EndsWith(' ')) n = n.TrimEnd();
        return n;
    }

    public static string Court(string s, int n) { var t = s.Replace('\r', ' ').Replace('\n', ' ').Trim(); return t.Length <= n ? t : t[..n] + "…"; }
}

internal static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip };
    public static readonly JsonSerializerOptions Ecriture = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}

// ------------------------------------------------------------------------------------------------------------------------------------
// LA REFERENCE : ce que le greffier a tranche, controle par controle
// ------------------------------------------------------------------------------------------------------------------------------------

public static class Reference
{
    /// <summary>
    /// La verite de chaque controle de <paramref name="controles"/> pour la decision <paramref name="d"/>, et d'ou elle vient :
    ///   1. un AVIS du greffier sur ce controle prime : d'accord avec « Non conforme » ou pas d'accord avec « Conforme / Sans objet » = Non
    ///      conforme ; d'accord avec « Conforme / Sans objet » ou pas d'accord avec « Non conforme » = Conforme ; un avis sur « Je ne sais
    ///      pas » ne tranche rien ;
    ///   2. sinon, un MOTIF de la decision qui vise le controle (table de correspondance) : Non conforme -- quel que soit l'etat final, un
    ///      depot reclame puis valide a ete recu avec ce defaut ;
    ///   3. sinon, un depot VALIDE : Conforme (le greffier l'a laisse passer) ;
    ///   4. sinon (reclame ou refuse pour un autre motif) : rien n'est tranche pour ce controle -- le greffier ne dit pas qu'il est bon.
    /// </summary>
    public static Dictionary<string, (Verite Verite, string Origine)> Verites(DecisionGreffier d, Correspondances table, IEnumerable<string> controles)
    {
        var vises = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var m in d.Motifs)
            foreach (var r in table.Rattacher(m).Regles)
                foreach (var c in r.Controles) vises.TryAdd(c, $"motif « {r.Nom} »");
        var avis = d.Avis.GroupBy(a => a.Controle, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);

        var verites = new Dictionary<string, (Verite, string)>(StringComparer.Ordinal);
        foreach (var c in controles.Distinct(StringComparer.Ordinal))
        {
            if (avis.TryGetValue(c, out var a))
            {
                if (DeLAvis(a) is { } v) verites[c] = (v, "avis du greffier");
                continue;
            }
            if (vises.TryGetValue(c, out var pourquoi)) verites[c] = (Verite.NonConforme, pourquoi);
            else if (d.Etat == "V") verites[c] = (Verite.Conforme, "dépôt validé");
        }
        return verites;
    }

    public static Verite? DeLAvis(AvisGreffier a) => (a.VerdictJuge, a.DAccord) switch
    {
        (Verdict.NonConforme, true) or (Verdict.Conforme or Verdict.SansObjet, false) => Verite.NonConforme,
        (Verdict.Conforme or Verdict.SansObjet, true) or (Verdict.NonConforme, false) => Verite.Conforme,
        _ => null,
    };
}

// ------------------------------------------------------------------------------------------------------------------------------------
// LES DEUX ANALYSES MESUREES
// ------------------------------------------------------------------------------------------------------------------------------------

/// <summary>L'analyse de l'IA de RIG v2 d'un depot, relue depuis DMTDCA_JSON_IA. <see cref="Impossible"/> : le service n'a rendu qu'un
/// message (« Aucun fichier PJ_XXX valide trouvé... ») -- aucun controle juge.</summary>
public sealed record AnalyseV2(IReadOnlyDictionary<string, Rendu> Rendus, IReadOnlyDictionary<string, string> Libelles, string? Impossible)
{
    /// <summary>
    /// Lit le JSON de l'IA de RIG v2 : chaque tableau « validations » (filesProcessed, additionalValidatorsProcessed...), chaque validation
    /// { id, resultat, libelleCourt }. Un meme controle juge sur plusieurs pieces garde le plus severe : PAS DE CORRESPONDANCE (bloque) avant
    /// PROCHE (a verifier, donc « je ne sais pas ») avant CORRESPOND (passe). Un resultat inconnu est « je ne sais pas ». Les ids passent par
    /// la table (aliasV2). Null = pas d'analyse V2 du tout.
    /// </summary>
    public static AnalyseV2? Lire(string? json, Correspondances table)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        JsonNode? racine;
        try { racine = JsonNode.Parse(json); }
        catch (JsonException) { racine = null; }
        if (racine is not JsonObject)
            return new AnalyseV2(new Dictionary<string, Rendu>(), new Dictionary<string, string>(), Texte.Court(json, 160));

        var rendus = new Dictionary<string, Rendu>(StringComparer.Ordinal);
        var libelles = new Dictionary<string, string>(StringComparer.Ordinal);
        void Parcourir(JsonNode? n)
        {
            switch (n)
            {
                case JsonObject o:
                    foreach (var (cle, valeur) in o)
                    {
                        if (cle == "validations" && valeur is JsonArray validations)
                            foreach (var v in validations.OfType<JsonObject>())
                            {
                                if (v["id"]?.GetValue<string>() is not { Length: > 0 } id) continue;
                                var c = table.Canonique(id);
                                var r = Rendre(v["resultat"]?.GetValue<string>());
                                rendus[c] = rendus.TryGetValue(c, out var avant) ? PlusSevere(avant, r) : r;
                                if (v["libelleCourt"]?.GetValue<string>() is { Length: > 0 } l) libelles.TryAdd(c, l);
                            }
                        else Parcourir(valeur);
                    }
                    break;
                case JsonArray a:
                    foreach (var x in a) Parcourir(x);
                    break;
            }
        }
        Parcourir(racine);
        return new AnalyseV2(rendus, libelles, null);
    }

    public static Rendu Rendre(string? resultat) => resultat?.Trim().ToUpperInvariant() switch
    {
        "CORRESPOND" => Rendu.Passe,
        "PAS DE CORRESPONDANCE" => Rendu.Bloque,
        _ => Rendu.NeSaitPas,
    };

    private static Rendu PlusSevere(Rendu a, Rendu b) => a == Rendu.Bloque || b == Rendu.Bloque ? Rendu.Bloque
                                                       : a == Rendu.NeSaitPas || b == Rendu.NeSaitPas ? Rendu.NeSaitPas : Rendu.Passe;

    /// <summary>La synthese que ce JSON aurait donnee, pour le tableau par depot.</summary>
    public string Synthese => Impossible is not null ? "impossible" : Rendus.Values.Contains(Rendu.Bloque) ? "à réclamer"
                            : Rendus.Values.Contains(Rendu.NeSaitPas) ? "à revoir" : "prêt à valider";
}

public static class AnalyseV3
{
    /// <summary>Le rendu d'un resultat du moteur V3. Un « Je ne sais pas » dont la raison est l'ABSENCE d'un etage (lecture IA non branchee,
    /// pieces non lues ou introuvables) est « non juge » : le controle n'a pas tourne, ce n'est pas un doute du moteur.</summary>
    public static Rendu Rendre(ResultatControle r) => r.Verdict switch
    {
        Verdict.Conforme or Verdict.SansObjet => Rendu.Passe,
        Verdict.NonConforme => Rendu.Bloque,
        _ => NonJoue(r.Raison) ? Rendu.NonJuge : Rendu.NeSaitPas,
    };

    public static bool NonJoue(string? raison)
        => raison is not null && (raison.Contains(MoteurAnalyse.IaNonBranchee, StringComparison.Ordinal)
                                  || raison.Contains(MoteurAnalyse.PiecesNonBranchees, StringComparison.Ordinal)
                                  || raison.Contains("pièces introuvables", StringComparison.Ordinal));

    public static Dictionary<string, Rendu> Rendus(Analyse a) => a.Resultats.ToDictionary(r => r.Id, Rendre, StringComparer.Ordinal);

    /// <summary>Les pieces ont-elles ete lues ? Faux quand l'analyse est impossible faute de pieces (« etage 1 seul »).</summary>
    public static bool PiecesLues(Analyse a) => !(a.Etat == EtatAnalyse.Impossible && (a.Raison ?? "").StartsWith("pièces introuvables", StringComparison.Ordinal))
                                                && a.Resultats.Count > 0;

    public static string Synthese(Analyse a) => a.Etat == EtatAnalyse.Impossible ? "impossible" : a.Synthese switch
    {
        RigV3.Serveur.Socle.AnalyseDepots.Synthese.AReclamer => "à réclamer",
        RigV3.Serveur.Socle.AnalyseDepots.Synthese.AReviser => "à revoir",
        _ => "prêt à valider",
    };

    /// <summary>Les controles du moteur V3, dans l'ordre d'affichage : (id, libelle).</summary>
    public static IReadOnlyList<(string Id, string Libelle)> Catalogue { get; } =
        [.. ReglesDca.ControlesEtage1.Select(c => (c.Id, c.Libelle)), .. ReglesDca.ControlesSurValeurs.Select(c => (c.Id, c.Libelle)),
         .. QuestionsDca.Controles.Select(c => (c.Id, c.Libelle))];
}

/// <summary>UN depot mesure : la decision du greffier, l'analyse V2 (null : aucune), l'analyse V3 (null : non jouee, <see cref="V3Absente"/>
/// dit pourquoi).</summary>
public sealed record DossierMesure(DecisionGreffier Decision, AnalyseV2? V2, Analyse? V3, string? V3Absente = null);

// ------------------------------------------------------------------------------------------------------------------------------------
// LE COMPTAGE
// ------------------------------------------------------------------------------------------------------------------------------------

/// <summary>
/// Les comptes d'un controle (ou de tous) pour une analyse : <see cref="Verites"/> = jugements ou la verite est connue ; parmi eux
/// <see cref="NonJuges"/> (l'analyse n'a pas juge ce controle) ; sur les autres (<see cref="Juges"/>) : accords, laisses passer a tort (verite
/// Non conforme, rendu passe), bloques a tort (verite Conforme, rendu bloque), « je ne sais pas ».
/// </summary>
public sealed record Compte(int Verites, int NonJuges, int Accords, int PassesATort, int BloquesATort, int NeSaitPas)
{
    public static readonly Compte Vide = new(0, 0, 0, 0, 0, 0);
    [JsonIgnore] public int Juges => Verites - NonJuges;
    public double? Taux(int x) => Juges == 0 ? null : (double)x / Juges;
    [JsonIgnore] public double? TauxAccord => Taux(Accords);

    public Compte Plus(Verite v, Rendu r) => r switch
    {
        Rendu.NonJuge => this with { Verites = Verites + 1, NonJuges = NonJuges + 1 },
        Rendu.NeSaitPas => this with { Verites = Verites + 1, NeSaitPas = NeSaitPas + 1 },
        Rendu.Passe when v == Verite.Conforme => this with { Verites = Verites + 1, Accords = Accords + 1 },
        Rendu.Bloque when v == Verite.NonConforme => this with { Verites = Verites + 1, Accords = Accords + 1 },
        Rendu.Passe => this with { Verites = Verites + 1, PassesATort = PassesATort + 1 },
        _ => this with { Verites = Verites + 1, BloquesATort = BloquesATort + 1 },
    };

    public static Compte operator +(Compte a, Compte b) => new(a.Verites + b.Verites, a.NonJuges + b.NonJuges, a.Accords + b.Accords,
                                                               a.PassesATort + b.PassesATort, a.BloquesATort + b.BloquesATort, a.NeSaitPas + b.NeSaitPas);
}

/// <summary>La mesure d'UNE analyse (V2 ou V3) sur un ensemble de depots.</summary>
public sealed class Mesure(string analyse)
{
    public string Analyse { get; } = analyse;
    public int Depots { get; private set; }
    /// <summary>Les depots ou le greffier a releve au moins un defaut rattache a un controle : les seuls ou un « laisse passer a tort » se mesure.</summary>
    public int DepotsAvecDefaut { get; private set; }
    public SortedDictionary<string, Compte> ParControle { get; } = new(StringComparer.Ordinal);
    public Dictionary<(string Synthese, string Etat), int> Syntheses { get; } = [];
    public Compte Total => ParControle.Values.Aggregate(Compte.Vide, (a, b) => a + b);

    public void Compter(DecisionGreffier d, IReadOnlyDictionary<string, (Verite Verite, string Origine)> verites, IReadOnlyDictionary<string, Rendu> rendus,
                        string synthese)
    {
        Depots++;
        if (verites.Values.Any(v => v.Verite == Verite.NonConforme)) DepotsAvecDefaut++;
        foreach (var (c, (v, _)) in verites)
            ParControle[c] = ParControle.GetValueOrDefault(c, Compte.Vide).Plus(v, rendus.TryGetValue(c, out var r) ? r : Rendu.NonJuge);
        Syntheses[(synthese, d.EtatLisible)] = Syntheses.GetValueOrDefault((synthese, d.EtatLisible)) + 1;
    }
}

/// <summary>Ce que le rapport et la garde lisent : les mesures sur les depots COMMUNS aux deux analyses, et sur TOUS les depots de chacune.</summary>
public sealed class Evaluation
{
    public required Mesure V2Communs { get; init; }
    public required Mesure V3Communs { get; init; }
    public required Mesure V2Tous { get; init; }
    public required Mesure V3Tous { get; init; }
    public required IReadOnlyDictionary<string, string> Libelles { get; init; }
    public required IReadOnlyList<string> Ordre { get; init; }
    public required IReadOnlyList<DossierMesure> Depots { get; init; }
    public required IReadOnlyList<Rattachement> Rattachements { get; init; }
    /// <summary>Le rattachement de chaque motif (meme code et meme texte = meme rattachement).</summary>
    public required IReadOnlyDictionary<Motif, Rattachement> ParMotif { get; init; }

    public static Evaluation Evaluer(IReadOnlyList<DossierMesure> depots, Correspondances table)
    {
        var libelles = AnalyseV3.Catalogue.ToDictionary(c => c.Id, c => c.Libelle, StringComparer.Ordinal);
        foreach (var d in depots.Where(d => d.V2 is not null))
            foreach (var (id, l) in d.V2!.Libelles) libelles.TryAdd(id, l + " (RIG v2)");
        var rattachements = depots.SelectMany(d => d.Decision.Motifs.Select(table.Rattacher)).ToList();
        var univers = AnalyseV3.Catalogue.Select(c => c.Id)
            .Concat(depots.Where(d => d.V2 is not null).SelectMany(d => d.V2!.Rendus.Keys).Order(StringComparer.Ordinal))
            .Concat(rattachements.SelectMany(r => r.Controles).Order(StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal).ToList();

        var e = new Evaluation
        {
            V2Communs = new Mesure("RIG v2"), V3Communs = new Mesure("V3"), V2Tous = new Mesure("RIG v2"), V3Tous = new Mesure("V3"),
            Libelles = libelles, Ordre = univers, Depots = depots, Rattachements = rattachements,
            ParMotif = rattachements.DistinctBy(r => r.Motif).ToDictionary(r => r.Motif),
        };
        foreach (var d in depots)
        {
            var verites = Reference.Verites(d.Decision, table, univers);
            if (d.V2 is { } v2) e.V2Tous.Compter(d.Decision, verites, v2.Rendus, v2.Synthese);
            if (d.V3 is { } v3) e.V3Tous.Compter(d.Decision, verites, AnalyseV3.Rendus(v3), AnalyseV3.Synthese(v3));
            if (d is { V2: { } c2, V3: { } c3 })
            {
                e.V2Communs.Compter(d.Decision, verites, c2.Rendus, c2.Synthese);
                e.V3Communs.Compter(d.Decision, verites, AnalyseV3.Rendus(c3), AnalyseV3.Synthese(c3));
            }
        }
        return e;
    }
}

// ------------------------------------------------------------------------------------------------------------------------------------
// LE SCORE DE REFERENCE ET LA GARDE DE NON-REGRESSION
// ------------------------------------------------------------------------------------------------------------------------------------

/// <summary>Le score d'une mesure V3, tel qu'il est garde dans docs/analyse-dca/score-reference.json.</summary>
public sealed record ScoreSection(string VersionMoteur, string VersionCorrespondances, string? Le, string? Source, string? Periode, int Depots,
                                  SortedDictionary<string, Compte> Controles, Compte Total)
{
    public static ScoreSection De(Mesure m, string versionCorrespondances, string? le, string? source, string? periode)
        => new(MoteurAnalyse.Version, versionCorrespondances, le, source, periode, m.Depots,
               new SortedDictionary<string, Compte>(m.ParControle.Where(kv => kv.Value.Verites > 0).ToDictionary(), StringComparer.Ordinal), m.Total);
}

public sealed record ScoreReference(List<string>? LisezMoi, double Marge, ScoreSection? Jeu, ScoreSection? RigDev)
{
    public static ScoreReference Lire(string chemin)
        => File.Exists(chemin) ? JsonSerializer.Deserialize<ScoreReference>(File.ReadAllText(chemin), Json.Options)!
                               : new ScoreReference(null, Garde.MargeParDefaut, null, null);

    public void Ecrire(string chemin) => File.WriteAllText(chemin, JsonSerializer.Serialize(this, Json.Ecriture) + "\n", new UTF8Encoding(false));
}

public static class Garde
{
    public const double MargeParDefaut = 0.05;
    private const double Epsilon = 1e-9;

    /// <summary>
    /// Les controles du moteur V3 qui font MOINS BIEN que la reference, au-dela de <paramref name="marge"/> (une fraction : 0,05 = 5 points) :
    /// un controle juge dans la reference qui ne l'est plus ; un taux d'accord plus bas ; un taux de laisses passer a tort ou de bloques a tort
    /// plus haut. Le total de tous les controles suit la meme regle. Vide = rien de pire.
    /// </summary>
    public static List<string> Regressions(Mesure actuelle, ScoreSection reference, double marge)
    {
        var pires = new List<string>();
        void Comparer(string nom, Compte avant, Compte apres)
        {
            if (avant.Juges == 0) return;
            if (apres.Juges == 0) { pires.Add($"{nom} : n'est plus jugé (référence : {avant.Juges} jugement(s))"); return; }
            if (apres.TauxAccord < avant.TauxAccord - marge - Epsilon)
                pires.Add($"{nom} : accord {Pourcent(apres.TauxAccord)} ({apres.Accords}/{apres.Juges}) contre {Pourcent(avant.TauxAccord)} ({avant.Accords}/{avant.Juges}) dans la référence");
            if (apres.Taux(apres.PassesATort) > avant.Taux(avant.PassesATort) + marge + Epsilon)
                pires.Add($"{nom} : laissés passer à tort {Pourcent(apres.Taux(apres.PassesATort))} ({apres.PassesATort}/{apres.Juges}) contre {Pourcent(avant.Taux(avant.PassesATort))} dans la référence");
            if (apres.Taux(apres.BloquesATort) > avant.Taux(avant.BloquesATort) + marge + Epsilon)
                pires.Add($"{nom} : bloqués à tort {Pourcent(apres.Taux(apres.BloquesATort))} ({apres.BloquesATort}/{apres.Juges}) contre {Pourcent(avant.Taux(avant.BloquesATort))} dans la référence");
        }
        foreach (var (c, avant) in reference.Controles) Comparer(c, avant, actuelle.ParControle.GetValueOrDefault(c, Compte.Vide));
        Comparer("(tous les contrôles)", reference.Total, actuelle.Total);
        return pires;
    }

    public static string Pourcent(double? t) => t is { } x ? (x * 100).ToString("0.#", CultureInfo.GetCultureInfo("fr-FR")) + " %" : "—";
}

// ------------------------------------------------------------------------------------------------------------------------------------
// LE RAPPORT LISIBLE (docs/analyse-dca/fiabilite.md)
// ------------------------------------------------------------------------------------------------------------------------------------

/// <summary>Ce qui decrit la mesure en tete du rapport.</summary>
public sealed record Contexte(DateTime Le, string Mode, string Source, string Periode, string BaseV3, string Pieces, string Lecture,
                              int TranchesV, int TranchesN, int TranchesO, int AvecV2, int V3Joues, int V3AvecPieces, int V3Absents,
                              int PiecesJoignables, int Avis, IReadOnlyList<string> Remarques);

public static class Rapport
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    private static string N(int n) => n.ToString("#,0", Fr).Replace('\u202f', ' ').Replace('\u00a0', ' ');
    private static string Cellule(string s) => s.Replace("|", "\\|", StringComparison.Ordinal);

    public static string Ecrire(Contexte x, Evaluation e, Correspondances table, IReadOnlyList<string> regressions, double marge, bool referenceLue)
    {
        var t = new StringBuilder();
        t.AppendLine("# Fiabilité de l'analyse des DCA dématérialisés — contrôle par contrôle");
        t.AppendLine();
        t.AppendLine($"Produit le {x.Le:dd/MM/yyyy à HH:mm} par le banc `tests\\AnalyseDcaFiabiliteCheck` ({x.Mode}). Fichier régénéré à chaque mesure : ne pas l'éditer à la main.");
        t.AppendLine();
        t.AppendLine("| | |");
        t.AppendLine("|---|---|");
        t.AppendLine($"| Décisions des greffiers lues dans | {Cellule(x.Source)} |");
        t.AppendLine($"| Période | {Cellule(x.Periode)} |");
        t.AppendLine($"| Moteur V3 | version `{MoteurAnalyse.Version}`, lu sur {Cellule(x.BaseV3)} |");
        t.AppendLine($"| Pièces des flux | {Cellule(x.Pieces)} |");
        t.AppendLine($"| Lecture IA du moteur V3 (étage 2) | {Cellule(x.Lecture)} |");
        t.AppendLine($"| Table motifs → contrôles | `{table.Version}` (`tests\\AnalyseDcaFiabiliteCheck\\correspondances.json`) |");
        t.AppendLine();

        t.AppendLine("## Les dépôts mesurés");
        t.AppendLine();
        var tranches = x.TranchesV + x.TranchesN + x.TranchesO;
        t.AppendLine($"- **{N(tranches)} dépôts tranchés par un greffier** : {N(x.TranchesV)} validés (V), {N(x.TranchesN)} réclamés (N), {N(x.TranchesO)} refusés (O).");
        var impossiblesV2 = e.Depots.Count(d => d.V2?.Impossible is not null);
        int V2(string etat) => e.Depots.Count(d => d.V2 is not null && d.Decision.Etat == etat);
        t.AppendLine($"- **Analysés par l'IA de RIG v2** (`DMTDCA_JSON_IA`) : {N(x.AvecV2)} ({N(V2("V"))} validés, {N(V2("N"))} réclamés, {N(V2("O"))} refusés), dont {N(impossiblesV2)} où le service n'a rendu qu'un message d'échec.");
        t.AppendLine($"- **Analysés par le moteur V3** : {N(x.V3Joues)} — pièces lues pour {N(x.V3AvecPieces)} ; **étage 1 seul** (règles sur la base, pièces introuvables) pour {N(x.V3Joues - x.V3AvecPieces)} ; non analysés (absents de la base V3 lue) : {N(x.V3Absents)}.");
        t.AppendLine($"- **Pièces joignables** (dossier du flux présent) : {N(x.PiecesJoignables)} dépôts.");
        t.AppendLine($"- **Dépôts communs** aux deux analyses (base du tableau V2 contre V3) : {N(e.V3Communs.Depots)}.");
        t.AppendLine($"- **Avis du greffier contrôle par contrôle** (`soc.AvisAnalyseDepot`, ils priment sur le motif) : {N(x.Avis)}.");
        foreach (var r in x.Remarques) t.AppendLine($"- {r}");
        t.AppendLine();

        Hypothese(t, x, e);

        t.AppendLine("## En tout");
        t.AppendLine();
        t.AppendLine("Un **jugement** = un contrôle sur un dépôt dont le greffier a tranché ce contrôle. **Accord** : l'analyse rend ce que le greffier a décidé. **Laissé passer à tort** : le greffier l'a réclamé, l'analyse le dit conforme. **Bloqué à tort** : le greffier l'a laissé passer, l'analyse le dit non conforme. **Non jugé** : l'analyse n'a pas ce contrôle, ou il n'a pas tourné (lecture IA non branchée, pièces introuvables) ; il n'entre pas dans les taux.");
        t.AppendLine();
        t.AppendLine("| Analyse | Dépôts | Jugements | Accord | Laissés passer à tort | Bloqués à tort | Je ne sais pas | Non jugés |");
        t.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
        void LigneTotal(string nom, Mesure m)
        {
            var c = m.Total;
            t.AppendLine($"| {nom} | {N(m.Depots)} | {N(c.Juges)} | {Garde.Pourcent(c.TauxAccord)} | {N(c.PassesATort)} | {N(c.BloquesATort)} | {N(c.NeSaitPas)} | {N(c.NonJuges)} |");
        }
        LigneTotal("IA de RIG v2 — dépôts communs", e.V2Communs);
        LigneTotal("Moteur V3 — dépôts communs", e.V3Communs);
        LigneTotal("IA de RIG v2 — tous ses dépôts", e.V2Tous);
        LigneTotal("Moteur V3 — tous ses dépôts", e.V3Tous);
        t.AppendLine();
        t.AppendLine($"Un **laissé passer à tort** ne se mesure que sur un dépôt où le greffier a relevé un défaut rattaché à un contrôle (réclamé, refusé, ou validé après une réclamation) : {N(e.V2Tous.DepotsAvecDefaut)} parmi les {N(e.V2Tous.Depots)} de RIG v2, {N(e.V3Tous.DepotsAvecDefaut)} parmi les {N(e.V3Tous.Depots)} du moteur V3. Peu de tels dépôts = un taux de laissés passer peu sûr.");
        t.AppendLine();

        TableauControles(t, e, "## Par contrôle — IA de RIG v2 contre moteur V3, sur les dépôts communs", e.V2Communs, e.V3Communs);
        TableauControles(t, e, "## Par contrôle — tous les dépôts de chaque analyse", e.V2Tous, e.V3Tous);

        RaisonsV3(t, e);

        t.AppendLine("## Synthèse par dépôt contre la décision du greffier");
        t.AppendLine();
        foreach (var m in new[] { e.V2Tous, e.V3Tous })
        {
            t.AppendLine($"**{(m == e.V2Tous ? "IA de RIG v2" : "Moteur V3")}** ({N(m.Depots)} dépôts) :");
            t.AppendLine();
            t.AppendLine("| Synthèse \\ décision | validé | réclamé | refusé |");
            t.AppendLine("|---|---:|---:|---:|");
            foreach (var s in new[] { "prêt à valider", "à revoir", "à réclamer", "impossible" })
                t.AppendLine($"| {s} | {N(m.Syntheses.GetValueOrDefault((s, "validé")))} | {N(m.Syntheses.GetValueOrDefault((s, "réclamé")))} | {N(m.Syntheses.GetValueOrDefault((s, "refusé")))} |");
            t.AppendLine();
        }

        t.AppendLine("## Garde de non-régression");
        t.AppendLine();
        if (!referenceLue) t.AppendLine("Aucun score de référence pour cette mesure dans `docs\\analyse-dca\\score-reference.json` : rien à comparer.");
        else if (regressions.Count == 0) t.AppendLine($"Le moteur V3 ne fait moins bien que le score de référence sur aucun contrôle (marge {Garde.Pourcent(marge)}).");
        else
        {
            t.AppendLine($"**{regressions.Count} contrôle(s) font moins bien que le score de référence** (marge {Garde.Pourcent(marge)}) :");
            foreach (var r in regressions) t.AppendLine($"- {r}");
        }
        t.AppendLine();
        t.AppendLine("## Comment la référence est construite");
        t.AppendLine();
        t.AppendLine("1. Un **avis du greffier** sur un contrôle (écran DCA, `soc.AvisAnalyseDepot`) fait foi pour ce contrôle.");
        t.AppendLine("2. Sinon, un **motif** de réclamation ou de refus (`v2.EVENEMENT_ATTENDU` → `v2.MOTIF_EVENEMENT`) rattaché à un contrôle par la table de correspondance rend ce contrôle **non conforme**, même si le dépôt a été validé ensuite (il a été reçu avec ce défaut).");
        t.AppendLine("3. Sinon, un dépôt **validé** rend chaque contrôle **conforme** : le greffier l'a laissé passer.");
        t.AppendLine("4. Un dépôt réclamé ou refusé ne tranche que les contrôles visés par ses motifs ; les autres ne comptent pas.");
        t.AppendLine("5. IA de RIG v2 : `CORRESPOND` = passe, `PAS DE CORRESPONDANCE` = bloque, `PROCHE` = je ne sais pas ; un contrôle jugé sur plusieurs pièces garde le plus sévère ; ses ids sont ramenés à ceux du moteur V3 par la table (`aliasV2`). Moteur V3 : Conforme et Sans objet = passe, Non conforme = bloque.");
        return t.ToString();
    }

    private static void Hypothese(StringBuilder t, Contexte x, Evaluation e)
    {
        var r = e.Rattachements;
        var visent = r.Count(a => a.Controles.Count > 0);
        var frais = r.Count(a => a.Controles.Count > 0 && a.Controles.All(c => c == "verification_frais_dca"));
        var contenu = visent - frais;
        var hors = r.Count(a => a.HorsControle);
        var non = r.Count(a => a.NonRattache);
        var libres = r.Count(a => a.Motif.Code.Trim() == "9LIB");
        double P(int n) => r.Count == 0 ? 0 : (double)n / r.Count;
        var reclames = e.Depots.Where(d => d.Decision.Etat is "N" or "O").ToList();
        bool Vise(DossierMesure d, bool sansFrais) => d.Decision.Motifs.Any(m => e.ParMotif[m].Controles.Any(c => !sansFrais || c != "verification_frais_dca"));
        var reclamesContenu = reclames.Count(d => Vise(d, true));
        var reclamesFrais = reclames.Count(d => !Vise(d, true) && Vise(d, false));
        var validesApresReclamation = e.Depots.Count(d => d.Decision.Etat == "V" && d.Decision.Motifs.Count > 0);

        t.AppendLine("## La décision du greffier se lit-elle par motif ? (hypothèse du cadrage, tranchée ici)");
        t.AppendLine();
        t.AppendLine($"**Tranchée : oui pour l'état, en partie pour le motif.** L'état de la demande (`DMND_ETAT_DEMANDE` V / N / O) dit toujours si le dépôt est passé. Le motif de l'événement attendu se lit, mais c'est un texte libre (code `9LIB`) dans {Garde.Pourcent(P(libres))} des cas : la table de mots-clés en rattache **{Garde.Pourcent(P(contenu))} à un contrôle de contenu**, {Garde.Pourcent(P(frais))} à des frais à régler (contrôle `verification_frais_dca` de RIG v2, hors du moteur V3), {Garde.Pourcent(P(hors))} sont une demande du déposant ou un motif général (aucun contrôle), et **{Garde.Pourcent(P(non))} restent non rattachés**. La référence prend donc l'état pour tout dépôt et le motif seulement quand il vise un contrôle ; les avis contrôle par contrôle de l'écran la remplacent dès qu'ils existent.");
        t.AppendLine();
        t.AppendLine($"- Motifs lus : {N(r.Count)} (sur {N(e.Depots.Count(d => d.Decision.Motifs.Count > 0))} dépôts) ; texte libre `9LIB` : {N(libres)}.");
        t.AppendLine($"- Rattachés à un contrôle de contenu : {N(contenu)} ; frais seulement : {N(frais)} ; demande du déposant ou motif général : {N(hors)} ; non rattachés : {N(non)}.");
        t.AppendLine($"- Dépôts réclamés ou refusés : {N(reclames.Count)} — pour un défaut de contenu rattaché : {N(reclamesContenu)} ; pour des frais seulement : {N(reclamesFrais)} ; sans motif rattaché : {N(reclames.Count - reclamesContenu - reclamesFrais)}.");
        t.AppendLine($"- Dépôts validés après une réclamation (motifs présents, état V) : {N(validesApresReclamation)}.");
        t.AppendLine();
        var parRegle = r.SelectMany(a => a.Regles.Select(g => g.Nom)).GroupBy(n => n).OrderByDescending(g => g.Count()).ToList();
        if (parRegle.Count > 0)
        {
            t.AppendLine("| Règle de la table | Motifs pris |");
            t.AppendLine("|---|---:|");
            foreach (var g in parRegle) t.AppendLine($"| {Cellule(g.Key)} | {N(g.Count())} |");
            t.AppendLine();
        }
        // Les textes non rattaches les plus frequents (3 fois au moins : un texte unique peut porter un nom propre).
        var frequents = r.Where(a => a.NonRattache).GroupBy(a => Texte.Court(a.Motif.Texte, 90), StringComparer.OrdinalIgnoreCase)
                         .Where(g => g.Count() >= 3).OrderByDescending(g => g.Count()).Take(12).ToList();
        if (frequents.Count > 0)
        {
            t.AppendLine("Motifs non rattachés les plus fréquents (3 fois au moins) — candidats pour la prochaine version de la table :");
            t.AppendLine();
            t.AppendLine("| Texte du motif | Fois |");
            t.AppendLine("|---|---:|");
            foreach (var g in frequents) t.AppendLine($"| {Cellule(g.Key)} | {N(g.Count())} |");
            t.AppendLine();
        }
    }

    /// <summary>Les raisons les plus frequentes des « je ne sais pas » du moteur V3 : ce qu'il faut ameliorer pour qu'il tranche. Les details
    /// propres a un depot (entre parentheses ou guillemets, chiffres) sont masques : le rapport ne recopie ni noms de fichiers ni identifiants.</summary>
    private static void RaisonsV3(StringBuilder t, Evaluation e)
    {
        var raisons = e.Depots.Where(d => d.V3 is not null).SelectMany(d => d.V3!.Resultats)
                       .Where(r => AnalyseV3.Rendre(r) == Rendu.NeSaitPas)
                       .GroupBy(r => (r.Id, Raison: Generique(r.Raison))).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Id, StringComparer.Ordinal)
                       .Take(15).ToList();
        if (raisons.Count == 0) return;
        t.AppendLine("## Pourquoi le moteur V3 ne sait pas");
        t.AppendLine();
        t.AppendLine("Les raisons de ses « je ne sais pas » les plus fréquentes (contrôles qui ont tourné ; le détail propre à un dépôt est masqué par « … ») :");
        t.AppendLine();
        t.AppendLine("| Contrôle | Raison | Fois |");
        t.AppendLine("|---|---|---:|");
        foreach (var g in raisons) t.AppendLine($"| `{g.Key.Id}` | {Cellule(g.Key.Raison)} | {N(g.Count())} |");
        t.AppendLine();
    }

    internal static string Generique(string raison)
    {
        // Les parentheses imbriquees se masquent de l'interieur vers l'exterieur : la marque provisoire n'en contient pas.
        var s = System.Text.RegularExpressions.Regex.Replace(raison, "«[^»]*»", "« … »");
        for (var i = 0; i < 4; i++) s = System.Text.RegularExpressions.Regex.Replace(s, @"\([^()]*\)", "\u2039…\u203a");
        s = s.Replace("\u2039…\u203a", "(…)", StringComparison.Ordinal);
        s = System.Text.RegularExpressions.Regex.Replace(s, @"\d+", "#");
        return Texte.Court(s, 160);
    }

    private static void TableauControles(StringBuilder t, Evaluation e, string titre, Mesure v2, Mesure v3)
    {
        t.AppendLine(titre);
        t.AppendLine();
        t.AppendLine("Chaque case : accord = accords / jugements ; **P** = laissés passer à tort ; **B** = bloqués à tort ; **?** = je ne sais pas ; **NJ** = non jugés.");
        t.AppendLine();
        t.AppendLine("| Contrôle | id | Vérité connue (v2 / V3) | RIG v2 : accord | P | B | ? | NJ | V3 : accord | P | B | ? | NJ |");
        t.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var id in e.Ordre)
        {
            var a = v2.ParControle.GetValueOrDefault(id, Compte.Vide);
            var b = v3.ParControle.GetValueOrDefault(id, Compte.Vide);
            if (a.Verites == 0 && b.Verites == 0) continue;
            string Accord(Compte c) => c.Juges == 0 ? "—" : $"{c.Accords}/{c.Juges} = {Garde.Pourcent(c.TauxAccord)}";
            string Q(Compte c, int n) => c.Juges == 0 ? "—" : N(n);
            t.AppendLine($"| {Cellule(e.Libelles.GetValueOrDefault(id, id))} | `{id}` | {N(a.Verites)} / {N(b.Verites)} | {Accord(a)} | {Q(a, a.PassesATort)} | {Q(a, a.BloquesATort)} | {Q(a, a.NeSaitPas)} | {N(a.NonJuges)} | {Accord(b)} | {Q(b, b.PassesATort)} | {Q(b, b.BloquesATort)} | {Q(b, b.NeSaitPas)} | {N(b.NonJuges)} |");
        }
        t.AppendLine();
    }
}
