using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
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

/// <summary>Un controle de l'IA de RIG v2 que le moteur V3 ne fait pas, et pourquoi (correspondances.json, « absentsV3 ») : <see cref="Cause"/>
/// « lecture IA » (il faut comprendre le contenu d'une page : la porte de lecture IA le fera) ou « code non sûr » (le code pourrait le
/// tenter, mais pas de facon sure : <see cref="Pourquoi"/> dit ce qui manque).</summary>
public sealed record AbsentV3(string Id, string Cause, string Pourquoi);

public sealed class Correspondances
{
    public required string Version { get; init; }
    public required IReadOnlyDictionary<string, string> AliasV2 { get; init; }
    public required IReadOnlyList<RegleMotif> Regles { get; init; }
    public IReadOnlyList<AvisEcarte> AvisEcartes { get; init; } = [];
    public IReadOnlyList<AbsentV3> AbsentsV3 { get; init; } = [];
    public string Chemin { get; init; } = "";

    /// <summary>Les causes admises d'un controle de RIG v2 absent du moteur V3.</summary>
    public static readonly string[] CausesAbsence = ["lecture IA", "code non sûr"];

    private sealed record Fichier(string Version, Dictionary<string, string>? AliasV2, List<RegleFichier> Regles, List<AvisEcarte>? AvisEcartes,
                                  List<AbsentV3>? AbsentsV3);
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
            AbsentsV3 = f.AbsentsV3 ?? [],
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
    ///      conforme ; d'accord avec « Conforme / Sans objet » ou pas d'accord avec « Non conforme » = Conforme ;
    ///   2. sinon, un MOTIF de la decision qui vise le controle (table de correspondance) : Non conforme -- quel que soit l'etat final, un
    ///      depot reclame puis valide a ete recu avec ce defaut. Un avis sur « Je ne sais pas » ne tranche rien et n'ECARTE PAS ce motif
    ///      (relecture finale du plan, objection 3 : il l'ecartait, et un defaut que le moteur d'aujourd'hui rend Conforme echappait a la
    ///      garde « zéro défaut laissé passer ») ;
    ///   3. sinon, un depot VALIDE sans avis sur ce controle : Conforme (le greffier l'a laisse passer) ;
    ///   4. sinon (reclame ou refuse pour un autre motif, ou avis sur « Je ne sais pas » sans motif) : rien n'est tranche pour ce controle --
    ///      le greffier ne dit pas qu'il est bon.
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
            // fix-ok: un avis sur « Je ne sais pas » ecartait le motif connu (« continue ») -- relecture finale, objection 3 ; rouge rejoue par
            // TestsReference, TestsZeroLaissePasser et le jeu fige (5-reclame-compte-resultat), defaut reinjecte.
            var avisDuControle = avis.TryGetValue(c, out var a) ? a : null;
            if (avisDuControle is not null && DeLAvis(avisDuControle) is { } v) verites[c] = (v, "avis du greffier");
            else if (vises.TryGetValue(c, out var pourquoi)) verites[c] = (Verite.NonConforme, pourquoi);
            else if (d.Etat == "V" && avisDuControle is null) verites[c] = (Verite.Conforme, "dépôt validé");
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
public sealed record AnalyseV2(IReadOnlyDictionary<string, Rendu> Rendus, IReadOnlyDictionary<string, string> Libelles, string? Impossible,
                               IReadOnlyDictionary<string, IReadOnlyList<ConstatV2>>? Constats = null)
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
        var constats = new Dictionary<string, List<ConstatV2>>(StringComparer.Ordinal);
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
                                (constats.TryGetValue(c, out var liste) ? liste : constats[c] = []).Add(new ConstatV2(
                                    Chaine(v["resultat"]) ?? "", Chaine(v["libelle"]), Chaine(v["explication"]), Chaine(v["valeurAttendue"]),
                                    Chaine(v["valeurTrouvee"]), Chaine(o["codePj"]) ?? Chaine(o["codePJ"])));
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
        return new AnalyseV2(rendus, libelles, null, constats.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<ConstatV2>)kv.Value, StringComparer.Ordinal));
    }

    /// <summary>Une chaine JSON, sinon null (un nombre ou un objet n'est pas un texte d'explication).</summary>
    private static string? Chaine(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;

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

/// <summary>Ce que l'IA de RIG v2 dit d'UN controle sur UNE piece (IADca.Validation, DMTDCA_JSON_IA) : son resultat brut (CORRESPOND, PROCHE,
/// PAS DE CORRESPONDANCE...), son libelle long, son explication, ses valeurs attendue et trouvee, la piece (codePj). Le code du service IA
/// de RIG v2 n'est pas dans RigApplication : ces textes sont la seule definition lisible de ses controles (rapport : « Les contrôles de
/// RIG v2 que le moteur V3 ne fait pas »).</summary>
public sealed record ConstatV2(string Resultat, string? Libelle, string? Explication, string? Attendue, string? Trouvee, string? Piece);

public static class AnalyseV3
{
    /// <summary>Le rendu d'un resultat du moteur V3. Un « Je ne sais pas » dont la raison est l'ABSENCE d'un etage (lecture IA non branchee,
    /// pieces non lues ou introuvables) est « non juge » : le controle n'a pas tourne, ce n'est pas un doute du moteur. SAUF si la lecture par
    /// le code l'a TENTE (<see cref="TentativeDuCode"/>, lot 19) : le moteur a lu la piece et n'a pas conclu -- un vrai « je ne sais pas », qui
    /// compte dans les jugements et les taux, meme si la lecture IA qui suivrait est fermee. <paramref name="ancienComptage"/> : le comptage
    /// d'avant dca-1.9.0 (une tentative du code suivie de « lecture IA non branchée » etait « non jugée »), pour decomposer une baisse.</summary>
    public static Rendu Rendre(ResultatControle r, bool ancienComptage = false) => r.Verdict switch
    {
        Verdict.Conforme or Verdict.SansObjet => Rendu.Passe,
        Verdict.NonConforme => Rendu.Bloque,
        _ => NonJoue(r.Raison) && (ancienComptage || !TentativeDuCode(r.Raison)) ? Rendu.NonJuge : Rendu.NeSaitPas,
    };

    public static bool NonJoue(string? raison)
        => raison is not null && (raison.Contains(MoteurAnalyse.IaNonBranchee, StringComparison.Ordinal)
                                  || raison.Contains(MoteurAnalyse.PiecesNonBranchees, StringComparison.Ordinal)
                                  || raison.Contains("pièces introuvables", StringComparison.Ordinal));

    /// <summary>La lecture par le code (LecturesParLeCode) a ete tentee : sa raison ouvre celle du « Je ne sais pas » (MoteurAnalyse.ControlerAsync
    /// et ParLeCode la mettent devant celle de l'etape suivante).</summary>
    public static bool TentativeDuCode(string? raison) => raison?.StartsWith(LecturesParLeCode.Prefixe, StringComparison.Ordinal) == true;

    /// <summary>Un controle de lecture qui n'a pas tourne faute de lecture IA (porte fermee) et que le code n'a pas tente : « non jugé ».</summary>
    public static bool LectureIaFermee(ResultatControle r)
        => r.Verdict == Verdict.JeNeSaisPas && !TentativeDuCode(r.Raison) && (r.Raison ?? "").Contains(MoteurAnalyse.IaNonBranchee, StringComparison.Ordinal);

    /// <summary>Les controles que l'analyse a rendus « sans objet » : ils passent, mais rien n'a ete lu.</summary>
    public static HashSet<string> SansObjet(Analyse a) => a.Resultats.Where(r => r.Verdict == Verdict.SansObjet).Select(r => r.Id).ToHashSet(StringComparer.Ordinal);

    public static Dictionary<string, Rendu> Rendus(Analyse a, bool ancienComptage = false)
        => a.Resultats.ToDictionary(r => r.Id, r => Rendre(r, ancienComptage), StringComparer.Ordinal);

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
/// dit pourquoi). <see cref="CopieIncomplete"/> : le moteur V3 a lu ce dossier dans la copie V3 de dev alors qu'il y manque ce que la base
/// source a (option --dossiers v3) -- ce qui manque ; ses « je ne sais pas » ont alors pour cause la copie, pas la regle.
/// <see cref="CapitalAbsent"/> : le dossier lu par le moteur n'a pas de montant de capital -- pourquoi (capital variable sans montant, ou
/// aucun montant), pour nommer la cause de « aucun capital inscrit au registre ».</summary>
public sealed record DossierMesure(DecisionGreffier Decision, AnalyseV2? V2, Analyse? V3, string? V3Absente = null, string? CopieIncomplete = null,
                                  string? CapitalAbsent = null);

/// <summary>Ce qui manque a la copie V3 de dev pour le dossier d'un flux, et que la base source (RIG_DEV) a : <see cref="Manques"/> ;
/// <see cref="AbsentDesDeux"/> : ce que ni l'une ni l'autre n'a (une vraie absence du registre, pas un defaut de la copie).</summary>
public sealed record ManqueCopie(int Flux, int? Dossier, IReadOnlyList<string> Manques, IReadOnlyList<string> AbsentDesDeux);

/// <summary>La copie V3 de dev relue contre la base source sur les <see cref="FluxCompares"/> depots qu'elle connait (MesureBase) ;
/// <see cref="Consequence"/> : ce que la mesure en a fait (dossiers relus dans la source, ou gardes et marques « copie de dev incomplète »).</summary>
public sealed record CopieComparee(int FluxCompares, IReadOnlyList<ManqueCopie> Dossiers, string Consequence)
{
    public IReadOnlyList<ManqueCopie> Incompletes => [.. Dossiers.Where(d => d.Manques.Count > 0)];
}

// ------------------------------------------------------------------------------------------------------------------------------------
// LE COMPTAGE
// ------------------------------------------------------------------------------------------------------------------------------------

/// <summary>
/// Les comptes d'un controle (ou de tous) pour une analyse : <see cref="Verites"/> = jugements ou la verite est connue ; parmi eux
/// <see cref="NonJuges"/> (l'analyse n'a pas juge ce controle) ; sur les autres (<see cref="Juges"/>) : accords, laisses passer a tort (verite
/// Non conforme, rendu passe), bloques a tort (verite Conforme, rendu bloque), « je ne sais pas ».
/// </summary>
public sealed record Compte(int Verites, int NonJuges, int Accords, int PassesATort, int BloquesATort, int NeSaitPas, int SansObjet = 0, int SansObjetAccords = 0)
{
    public static readonly Compte Vide = new(0, 0, 0, 0, 0, 0);
    /// <summary>Les JUGEMENTS de l'analyse : verite connue, controle juge -- conforme, non conforme ou je ne sais pas. « Sans objet » (rien lu,
    /// le controle ne s'applique pas) n'en est PAS un : hors de tout taux et de tout compte de jugements (relecture finale, objection 4 ; il
    /// etait compte ici jusqu'au lot 19, et « ne bloque pas à tort » ou le taux des bloques a tort le prenaient). Il s'affiche a cote
    /// (<see cref="Garde.HorsTaux"/>).</summary>
    [JsonIgnore] public int Juges => Verites - NonJuges - SansObjet;
    public double? Taux(int x) => Juges == 0 ? null : (double)x / Juges;

    /// <summary>Les jugements ou l'analyse a VRAIMENT lu : un conforme ou un non conforme rendu, ni « je ne sais pas ».</summary>
    [JsonIgnore] public int Reels => Juges - NeSaitPas;

    /// <summary>Le taux d'accord, ou null quand aucun jugement reel n'a ete rendu : un controle qui ne rend que « sans objet » (ou que « je ne
    /// sais pas ») n'a pas d'accord a afficher -- 60 « sans objet » d'accord avec un depot valide ne prouvent pas que la question a ete posee.</summary>
    [JsonIgnore] public double? TauxAccord => Reels <= 0 ? null : (double)AccordsRetenus / Juges;

    /// <summary>Les accords et les laisses passer a tort parmi les jugements : <see cref="Accords"/> et <see cref="PassesATort"/> gardent, pour
    /// la lecture des references deja ecrites, les « sans objet » (rendus « passe ») ; ceux-ci les retirent.</summary>
    [JsonIgnore] public int AccordsRetenus => Accords - SansObjetAccords;
    [JsonIgnore] public int PassesRetenus => PassesATort - (SansObjet - SansObjetAccords);

    /// <summary>Pourquoi il n'y a pas de taux d'accord (« 60 sans objet, rien lu »), ou null quand il y en a un (ou que rien n'est rendu).</summary>
    [JsonIgnore] public string? RaisonSansTaux => Reels > 0 || Juges + SansObjet == 0 ? null
        : string.Join(", ", new[] { SansObjet > 0 ? $"{SansObjet} sans objet" : null, NeSaitPas > 0 ? $"{NeSaitPas} je ne sais pas" : null }.OfType<string>()) + ", rien lu";

    public Compte Plus(Verite v, Rendu r, bool sansObjet = false) => r switch
    {
        Rendu.NonJuge => this with { Verites = Verites + 1, NonJuges = NonJuges + 1 },
        Rendu.NeSaitPas => this with { Verites = Verites + 1, NeSaitPas = NeSaitPas + 1 },
        Rendu.Passe when v == Verite.Conforme => this with { Verites = Verites + 1, Accords = Accords + 1, SansObjet = SansObjet + (sansObjet ? 1 : 0), SansObjetAccords = SansObjetAccords + (sansObjet ? 1 : 0) },
        Rendu.Bloque when v == Verite.NonConforme => this with { Verites = Verites + 1, Accords = Accords + 1 },
        Rendu.Passe => this with { Verites = Verites + 1, PassesATort = PassesATort + 1, SansObjet = SansObjet + (sansObjet ? 1 : 0) },
        _ => this with { Verites = Verites + 1, BloquesATort = BloquesATort + 1 },
    };

    public static Compte operator +(Compte a, Compte b) => new(a.Verites + b.Verites, a.NonJuges + b.NonJuges, a.Accords + b.Accords,
                                                               a.PassesATort + b.PassesATort, a.BloquesATort + b.BloquesATort, a.NeSaitPas + b.NeSaitPas,
                                                               a.SansObjet + b.SansObjet, a.SansObjetAccords + b.SansObjetAccords);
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
                        string synthese, IReadOnlySet<string>? sansObjet = null)
    {
        Depots++;
        if (verites.Values.Any(v => v.Verite == Verite.NonConforme)) DepotsAvecDefaut++;
        foreach (var (c, (v, _)) in verites)
            ParControle[c] = ParControle.GetValueOrDefault(c, Compte.Vide).Plus(v, rendus.TryGetValue(c, out var r) ? r : Rendu.NonJuge, sansObjet?.Contains(c) == true);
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
    /// <summary><see cref="V3Tous"/> au comptage d'avant dca-1.9.0 (une lecture tentee par le code, suivie de la porte IA fermee, « non
    /// jugée ») : de quoi separer, dans la baisse contre une reference ecrite a l'ancien comptage, ce que fait le moteur et ce que fait le comptage.</summary>
    public required Mesure V3TousAncienComptage { get; init; }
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
            V3TousAncienComptage = new Mesure("V3"),
            Libelles = libelles, Ordre = univers, Depots = depots, Rattachements = rattachements,
            ParMotif = rattachements.DistinctBy(r => r.Motif).ToDictionary(r => r.Motif),
        };
        foreach (var d in depots)
        {
            var verites = Reference.Verites(d.Decision, table, univers);
            if (d.V2 is { } v2) e.V2Tous.Compter(d.Decision, verites, v2.Rendus, v2.Synthese);
            if (d.V3 is { } v3)
            {
                e.V3Tous.Compter(d.Decision, verites, AnalyseV3.Rendus(v3), AnalyseV3.Synthese(v3), AnalyseV3.SansObjet(v3));
                e.V3TousAncienComptage.Compter(d.Decision, verites, AnalyseV3.Rendus(v3, ancienComptage: true), AnalyseV3.Synthese(v3), AnalyseV3.SansObjet(v3));
            }
            if (d is { V2: { } c2, V3: { } c3 })
            {
                e.V2Communs.Compter(d.Decision, verites, c2.Rendus, c2.Synthese);
                e.V3Communs.Compter(d.Decision, verites, AnalyseV3.Rendus(c3), AnalyseV3.Synthese(c3), AnalyseV3.SansObjet(c3));
            }
        }
        return e;
    }
}

// ------------------------------------------------------------------------------------------------------------------------------------
// LE SCORE DE REFERENCE ET LA GARDE DE NON-REGRESSION
// ------------------------------------------------------------------------------------------------------------------------------------

/// <summary>Le score d'une mesure V3, tel qu'il est garde dans docs/analyse-dca/score-reference.json.
/// <see cref="TentativesComptees"/> : le comptage de dca-1.9.0 (une lecture tentee par le code sans conclusion est un « je ne sais pas ») ;
/// faux = l'ancien, ou elle etait « non jugée ». <see cref="TotalAncienComptage"/> : le total de la meme mesure compte a l'ancienne -- la part
/// du comptage dans l'ecart avec une section ecrite a l'ancien comptage reste ainsi lisible apres la reecriture (Rapport.Baisses).</summary>
public sealed record ScoreSection(string VersionMoteur, string VersionCorrespondances, string? Le, string? Source, string? Periode, int Depots,
                                  SortedDictionary<string, Compte> Controles, Compte Total, bool SansObjetCompte = false, bool TentativesComptees = false,
                                  Compte? TotalAncienComptage = null)
{
    public static ScoreSection De(Mesure m, string versionCorrespondances, string? le, string? source, string? periode, bool tentativesComptees = true,
                                  Mesure? ancienComptage = null)
        => new(MoteurAnalyse.Version, versionCorrespondances, le, source, periode, m.Depots,
               new SortedDictionary<string, Compte>(m.ParControle.Where(kv => kv.Value.Verites > 0).ToDictionary(), StringComparer.Ordinal), m.Total, true,
               tentativesComptees, ancienComptage?.Total);
}

/// <summary>Le score de reference. <see cref="Historique"/> : les sections « rigDev » qu'une mesure a remplacees, de la plus ancienne a la
/// plus recente -- chaque remplacement reste decompose controle par controle dans le rapport (Rapport.Baisses), meme apres la reecriture.</summary>
public sealed record ScoreReference(List<string>? LisezMoi, double Marge, ScoreSection? Jeu, ScoreSection? RigDev, List<ScoreSection>? Historique = null)
{
    public static ScoreReference Lire(string chemin)
        => File.Exists(chemin) ? JsonSerializer.Deserialize<ScoreReference>(File.ReadAllText(chemin), Json.Options)!
                               : new ScoreReference(null, Garde.MargeParDefaut, null, null);

    public void Ecrire(string chemin) => File.WriteAllText(chemin, JsonSerializer.Serialize(this, Json.Ecriture) + "\n", new UTF8Encoding(false));

    /// <summary>L'historique avec <paramref name="ajout"/> en plus (une section deja la -- meme version, meme date -- ne s'ajoute pas),
    /// range par date de mesure.</summary>
    public List<ScoreSection> HistoriqueAvec(params ScoreSection?[] ajout)
        => [.. (Historique ?? []).Concat(ajout.OfType<ScoreSection>()).DistinctBy(s => (s.VersionMoteur, s.Le)).OrderBy(s => s.Le, StringComparer.Ordinal)];
}

/// <summary>
/// LA DECOMPOSITION D'UNE BAISSE (lot 19, relecture finale objection 4) : d'une section de score a la suivante, ce que chaque controle change
/// au taux d'accord de l'ensemble. Le taux est 1 - E/N (N = jugements retenus, hors sans objet ; E = ceux sans accord : je ne sais pas,
/// bloques a tort, laisses passer a tort) ; la part d'un controle = E_c/N avant - E_c/N apres, en points : la somme des parts est EXACTEMENT
/// l'ecart du total. Un controle qui juge plus sans erreur en plus a une part positive (il dilue les erreurs des autres) ; un controle
/// INCHANGE qui a des erreurs a une part aussi quand le total change de taille (<see cref="Change"/> faux) : ses memes erreurs pesent autrement.
/// </summary>
public sealed record PartDeBaisse(string Controle, Compte Avant, Compte Apres, double Points)
{
    /// <summary>Vrai si les comptes du controle ont change ; faux : seule la taille du total a change sa part.</summary>
    public bool Change => Avant != Apres;

    public static int Erreurs(Compte c) => c.Juges - c.AccordsRetenus;

    public static List<PartDeBaisse> Decomposer(ScoreSection avant, ScoreSection apres)
    {
        double na = avant.Total.Juges, nb = apres.Total.Juges;
        double Part(Compte c, double n) => n <= 0 ? 0 : Erreurs(c) / n;
        return [.. avant.Controles.Keys.Union(apres.Controles.Keys, StringComparer.Ordinal)
            .Select(id => (id, a: avant.Controles.GetValueOrDefault(id, Compte.Vide), b: apres.Controles.GetValueOrDefault(id, Compte.Vide)))
            .Select(x => new PartDeBaisse(x.id, x.a, x.b, 100 * (Part(x.a, na) - Part(x.b, nb))))
            .Where(p => p.Change || Math.Abs(p.Points) > 1e-12)
            .OrderBy(p => p.Points).ThenBy(p => p.Controle, StringComparer.Ordinal)];
    }

    /// <summary>Ce qui a change, en clair : jugements tentes en plus (ou en moins), je ne sais pas, bloques et laisses passer a tort, sans objet.</summary>
    public string CeQuiAChange()
    {
        var l = new List<string>();
        var (a, b) = (Avant, Apres);
        if (b.NonJuges < a.NonJuges) l.Add($"{a.NonJuges - b.NonJuges} jugement(s) tenté(s) en plus (non jugés {a.NonJuges} → {b.NonJuges})");
        else if (b.NonJuges > a.NonJuges) l.Add($"{b.NonJuges - a.NonJuges} jugement(s) de moins (non jugés {a.NonJuges} → {b.NonJuges})");
        if (b.NeSaitPas != a.NeSaitPas) l.Add($"je ne sais pas {a.NeSaitPas} → {b.NeSaitPas}");
        if (b.BloquesATort != a.BloquesATort) l.Add($"bloqués à tort {a.BloquesATort} → {b.BloquesATort}");
        if (b.PassesRetenus != a.PassesRetenus) l.Add($"laissés passer à tort {a.PassesRetenus} → {b.PassesRetenus}");
        if (b.SansObjet != a.SansObjet) l.Add($"sans objet {a.SansObjet} → {b.SansObjet}");
        if (b.Verites != a.Verites) l.Add($"vérités du greffier {a.Verites} → {b.Verites}");
        if (l.Count == 0 && b.AccordsRetenus != a.AccordsRetenus) l.Add($"accords {a.AccordsRetenus} → {b.AccordsRetenus}");
        return string.Join(" ; ", l);
    }
}

public static class Garde
{
    public const double MargeParDefaut = 0.05;
    private const double Epsilon = 1e-9;

    /// <summary>
    /// Les controles du moteur V3 qui font MOINS BIEN que la reference, au-dela de <paramref name="marge"/> (une fraction : 0,05 = 5 points) :
    /// un controle juge dans la reference qui ne l'est plus ; un taux d'accord plus bas ; un taux de bloques a tort plus haut. Le total de tous
    /// les controles suit la meme regle. Vide = rien de pire. Les LAISSES PASSER A TORT n'ont pas de marge (lot 18) : <see cref="LaissesPasser"/>.
    /// </summary>
    public static List<string> Regressions(Mesure actuelle, ScoreSection reference, double marge)
    {
        var pires = new List<string>();
        void Comparer(string nom, Compte avant, Compte apres)
        {
            if (avant.Juges == 0) return;
            // « Sans objet » n'est pas un jugement (objection 4) : un controle qui n'en rend plus que des « sans objet » n'est plus juge.
            if (apres.Juges == 0)
            {
                pires.Add(apres.SansObjet > 0 ? $"{nom} : plus aucun jugement réel ({apres.RaisonSansTaux}), alors que la référence en avait {avant.Juges}"
                                              : $"{nom} : n'est plus jugé (référence : {avant.Juges} jugement(s))");
                return;
            }
            // Une reference ecrite avant le comptage des « sans objet » (SansObjetCompte faux) ne dit pas ce qui etait lu : pas de comparaison.
            if (reference.SansObjetCompte && avant.TauxAccord is not null && apres.TauxAccord is null)
                pires.Add($"{nom} : plus aucun jugement réel ({apres.RaisonSansTaux}), alors que la référence avait un accord de {Pourcent(avant.TauxAccord)}");
            else if (apres.TauxAccord < avant.TauxAccord - marge - Epsilon)
                pires.Add($"{nom} : accord {Pourcent(apres.TauxAccord)} ({apres.AccordsRetenus}/{apres.Juges}) contre {Pourcent(avant.TauxAccord)} ({avant.AccordsRetenus}/{avant.Juges}) dans la référence");
            if (apres.Taux(apres.BloquesATort) > avant.Taux(avant.BloquesATort) + marge + Epsilon)
                pires.Add($"{nom} : bloqués à tort {Pourcent(apres.Taux(apres.BloquesATort))} ({apres.BloquesATort}/{apres.Juges}) contre {Pourcent(avant.Taux(avant.BloquesATort))} dans la référence");
        }
        foreach (var (c, avant) in reference.Controles) Comparer(c, avant, actuelle.ParControle.GetValueOrDefault(c, Compte.Vide));
        Comparer("(tous les contrôles)", reference.Total, actuelle.Total);
        return pires;
    }

    /// <summary>
    /// LA GARDE « ZERO DEFAUT LAISSE PASSER » (lot 18), SANS MARGE ni reference : le moteur V3 ne laisse JAMAIS passer ce que le greffier a
    /// arrete. Une ligne par cas, vide = vert :
    ///   (a) un depot RECLAME ou REFUSE par le greffier dont le moteur V3 dit « prêt à valider » ;
    ///   (b) un controle que le moteur V3 rend Conforme -- ou Sans objet, qui laisse passer aussi -- la ou le greffier a releve ce defaut (motif
    ///       rattache par la table, ou avis du greffier : <see cref="Reference.Verites"/>) ;
    ///   (c) un « prêt à valider » dont un controle n'est ni Conforme prouve ni Sans objet justifie (MoteurAnalyse.LaissePasser) : la synthese
    ///       n'aurait pas du le rendre.
    /// Un « je ne sais pas » sur un defaut n'est PAS un laisse passer : le depot part au greffier.
    /// </summary>
    public static List<string> LaissesPasser(Evaluation e, Correspondances table)
    {
        var l = new List<string>();
        foreach (var d in e.Depots.Where(d => d.V3 is not null))
        {
            var a = d.V3!;
            var pret = AnalyseV3.Synthese(a) == "prêt à valider";
            if (pret && d.Decision.Etat is "N" or "O")
                l.Add($"flux {d.Decision.IdFlux} ({d.Decision.EtatLisible}) : le moteur V3 le dit « prêt à valider » alors que le greffier l'a {d.Decision.EtatLisible}");
            foreach (var (c, v) in Reference.Verites(d.Decision, table, a.Resultats.Select(r => r.Id)))
                if (v.Verite == Verite.NonConforme && a.Resultats.First(r => r.Id == c) is var r && AnalyseV3.Rendre(r) == Rendu.Passe)
                    l.Add($"flux {d.Decision.IdFlux} ({d.Decision.EtatLisible}, {v.Origine}), {c} : « {(r.Verdict == Verdict.SansObjet ? "sans objet" : "conforme")} » alors que le greffier a relevé ce défaut — {Texte.Court(r.Raison ?? "", 160)}");
            if (pret)
                foreach (var r in a.Resultats.Where(r => !MoteurAnalyse.LaissePasser(r)))
                    l.Add($"flux {d.Decision.IdFlux} : « prêt à valider » avec {r.Id} « {r.Verdict switch { Verdict.JeNeSaisPas => "je ne sais pas", Verdict.NonConforme => "non conforme", Verdict.SansObjet => "sans objet sans raison", Verdict.Conforme => "conforme sans preuve", var x => x.ToString() }} » — la synthèse ne devait pas le rendre");
        }
        return l;
    }

    /// <summary>
    /// UNE REFERENCE NE SE REECRIT QU'EXPLIQUEE (lot 19) : les controles en baisse (<paramref name="regressions"/>, Regressions) dont le
    /// <paramref name="rapport"/> ecrit ne decompose pas le passage de <paramref name="ancienne"/> a <paramref name="nouvelle"/> (titre de
    /// l'etape, puis la ligne du controle -- ou l'ecart du total pour « (tous les contrôles) »). Vide = tout est explique.
    /// </summary>
    public static List<string> NonDecomposees(string rapport, ScoreSection ancienne, ScoreSection nouvelle, IReadOnlyList<string> regressions)
    {
        if (regressions.Count == 0) return [];
        var noms = regressions.Select(g => g.IndexOf(" : ", StringComparison.Ordinal) is var i and > 0 ? g[..i] : g).Distinct().ToList();
        var titre = Rapport.DebutEtape(ancienne, nouvelle);
        var debut = rapport.LastIndexOf(titre, StringComparison.Ordinal);
        if (debut < 0) return noms;
        var fins = new[] { rapport.IndexOf("\n#### ", debut + titre.Length, StringComparison.Ordinal), rapport.IndexOf("\n## ", debut, StringComparison.Ordinal) }.Where(x => x > 0).ToList();
        var section = rapport[debut..(fins.Count > 0 ? fins.Min() : rapport.Length)];
        return [.. noms.Where(c => c == "(tous les contrôles)" ? !section.Contains("**Écart du total**", StringComparison.Ordinal)
                                                              : !section.Contains($"`{c}` |", StringComparison.Ordinal))];
    }

    /// <summary>Le taux d'accord d'un compte pour le rapport : « — » et la raison quand aucun jugement reel n'a ete rendu, jamais un pourcentage.</summary>
    public static string Accord(Compte c) => c.TauxAccord is { } t ? Pourcent(t) + HorsTaux(c) : c.RaisonSansTaux is { } r ? $"— ({r})" : "—";

    /// <summary>Les « sans objet » d'un compte, en clair, a cote du taux et des jugements : ils sont HORS de l'un et des autres (ni accord, ni
    /// jugement) -- jamais « dont » (relecture finale, objection 4 : « 26 dont 31 sans objet » comptait a part ce qu'il disait inclus).</summary>
    public static string HorsTaux(Compte c) => HorsJugements(c.SansObjet);

    /// <summary>« (et N sans objet, hors jugements) », ou rien : la seule facon d'ecrire des « sans objet » a cote d'un compte de jugements.</summary>
    public static string HorsJugements(int sansObjet) => sansObjet > 0 ? $" (et {sansObjet.ToString("#,0", CultureInfo.GetCultureInfo("fr-FR")).Replace('\u202f', ' ').Replace('\u00a0', ' ')} sans objet, hors jugements)" : "";

    /// <summary>« accords / jugements = taux », sur les jugements reels seuls, suivi des « sans objet » hors taux.</summary>
    public static string Fraction(Compte c) => c.TauxAccord is null ? Accord(c) : $"{c.AccordsRetenus}/{c.Juges} = {Pourcent(c.TauxAccord)}{HorsTaux(c)}";

    public static string Pourcent(double? t) => t is { } x ? (x * 100).ToString("0.#", CultureInfo.GetCultureInfo("fr-FR")) + " %" : "—";
}

// ------------------------------------------------------------------------------------------------------------------------------------
// LE RAPPORT LISIBLE (docs/analyse-dca/fiabilite.md)
// ------------------------------------------------------------------------------------------------------------------------------------

/// <summary>
/// Des BLOCAGES A TORT du moteur V3 examines a la main (blocages-a-tort.json, lot 8), de meme cause : les depots (flux), le controle, la
/// version ou ils ont ete constates, la cause (« règle » corrigee dans ReglesDca.cs, « greffier » : la regle avait raison, « donnée » : la
/// base lue est fausse ou incomplete), l'explication et sa preuve (requete, fichier:ligne de RIG v2, dossier d'essai). Le rapport les met en
/// face du verdict que rend le moteur d'aujourd'hui sur les memes depots : un blocage dit corrige qui bloque encore se voit.
/// </summary>
public sealed record BlocageExplique(IReadOnlyList<int> Flux, string Controle, string ConstateEn, string Cause, string Explication, string Preuve,
                                     string? Sens = null)
{
    private sealed record Fichier(List<string>? LisezMoi, List<BlocageExplique>? Blocages);

    /// <summary>Les blocages examines ; fichier absent = aucun.</summary>
    public static IReadOnlyList<BlocageExplique> Lire(string chemin)
        => File.Exists(chemin) ? JsonSerializer.Deserialize<Fichier>(File.ReadAllText(chemin), Json.Options)?.Blocages ?? [] : [];
}

/// <summary>Ce qui decrit la mesure en tete du rapport. <see cref="Signature"/> : la detection locale des signatures (lot 15), reglee ou
/// non ; <see cref="FluxDansCopieV3"/> : les flux dont le moteur a lu le dossier dans la copie V3 de dev -- ceux que l'ecran DCA de
/// l'application de dev peut ouvrir.</summary>
public sealed record Contexte(DateTime Le, string Mode, string Source, string Periode, string BaseV3, string Pieces, string Lecture,
                              int TranchesV, int TranchesN, int TranchesO, int AvecV2, int V3Joues, int V3AvecPieces, int V3Absents,
                              int PiecesJoignables, int Avis, IReadOnlyList<string> Remarques, CopieComparee? Copie = null,
                              IReadOnlyList<ReponseV2>? ToutesReponsesV2 = null, string? Signature = null, IReadOnlyList<int>? FluxDansCopieV3 = null);

/// <summary>Une reponse de l'IA de RIG v2 (DMTDCA_JSON_IA) lue en base, <see cref="Tranche"/> ou non : un depot que le greffier n'a pas encore
/// traite (DMTDCA_DATE_TRAITEMENT_RIG vide) a une reponse mais aucune verite, donc rien a mesurer.</summary>
public sealed record ReponseV2(int Flux, bool Tranche, AnalyseV2 Analyse);

public static class Rapport
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    private static string N(int n) => n.ToString("#,0", Fr).Replace('\u202f', ' ').Replace('\u00a0', ' ');
    private static string Cellule(string s) => s.Replace("|", "\\|", StringComparison.Ordinal);

    /// <summary>Le rapport. <paramref name="references"/> : les sections « rigDev » du score, de la plus ancienne (historique) a celle que cette
    /// mesure compare -- chaque passage de l'une a la suivante, puis a cette mesure, est decompose controle par controle (<see cref="Baisses"/>).</summary>
    public static string Ecrire(Contexte x, Evaluation e, Correspondances table, IReadOnlyList<string> regressions, double marge, bool referenceLue,
                                ScoreSection? avant = null, IReadOnlyList<BlocageExplique>? expliques = null, string? avantNote = null,
                                IReadOnlyList<ScoreSection>? references = null)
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
        if (x.Signature is { } signature) t.AppendLine($"| Signature vue sur l'image de la page | {Cellule(signature)} |");
        t.AppendLine($"| Table motifs → contrôles | `{table.Version}` (`tests\\AnalyseDcaFiabiliteCheck\\correspondances.json`) |");
        t.AppendLine();

        Tete(t, x, e, table);

        t.AppendLine("## Les dépôts mesurés");
        t.AppendLine();
        var tranches = x.TranchesV + x.TranchesN + x.TranchesO;
        t.AppendLine($"- **{N(tranches)} dépôts tranchés par un greffier** : {N(x.TranchesV)} validés (V), {N(x.TranchesN)} réclamés (N), {N(x.TranchesO)} refusés (O).");
        var impossiblesV2 = e.Depots.Count(d => d.V2?.Impossible is not null);
        int V2(string etat) => e.Depots.Count(d => d.V2 is not null && d.Decision.Etat == etat);
        t.AppendLine($"- **Analysés par l'IA de RIG v2** (`DMTDCA_JSON_IA`) : {N(x.AvecV2)} ({N(V2("V"))} validés, {N(V2("N"))} réclamés, {N(V2("O"))} refusés), dont {N(impossiblesV2)} où le service n'a rendu qu'un message d'échec.");
        t.AppendLine($"- **Analysés par le moteur V3** : {N(x.V3Joues)} — pièces lues pour {N(x.V3AvecPieces)} ; **étage 1 seul** (règles sur la base, pièces introuvables) pour {N(x.V3Joues - x.V3AvecPieces)} ; non analysés dans ce périmètre (absents des bases lues, ou en erreur) : {N(x.V3Absents)}.");
        t.AppendLine($"- **Pièces joignables** (dossier du flux présent) : {N(x.PiecesJoignables)} dépôts.");
        t.AppendLine($"- **Dépôts communs** aux deux analyses (base du tableau V2 contre V3) : {N(e.V3Communs.Depots)}.");
        t.AppendLine($"- **Avis du greffier contrôle par contrôle** (`soc.AvisAnalyseDepot`, ils priment sur le motif) : {N(x.Avis)}.");
        foreach (var r in x.Remarques) t.AppendLine($"- {r}");
        t.AppendLine();

        Hypothese(t, x, e);

        var jugements = Jugements(e, table);
        EnTout(t, e, jugements);
        DefautsTrouves(t, e, jugements);
        ControlesAjoutes(t, e, jugements);
        AbsentsDuMoteur(t, e, table, x.ToutesReponsesV2);

        if (avant is not null) AvantApres(t, e, avant, table, avantNote);

        TableauControles(t, e, "## Par contrôle — IA de RIG v2 contre moteur V3, sur les dépôts communs", e.V2Communs, e.V3Communs);
        TableauControles(t, e, "## Par contrôle — tous les dépôts de chaque analyse", e.V2Tous, e.V3Tous);

        Blocages(t, e, table, expliques ?? []);
        RaisonsV3(t, e, x.Copie);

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
        PourquoiSyntheseV3(t, e, table);

        t.AppendLine("## Garde de non-régression");
        t.AppendLine();
        var laisses = Garde.LaissesPasser(e, table);
        t.AppendLine(laisses.Count == 0
            ? "**Zéro défaut laissé passer** (sans marge) : aucun dépôt réclamé ou refusé ne sort « prêt à valider », aucun contrôle ne rend conforme ou sans objet un défaut relevé par le greffier."
            : $"**{laisses.Count} défaut(s) laissé(s) passer — le banc est rouge** (sans marge) ; le détail est en tête du rapport.");
        t.AppendLine();
        if (!referenceLue) t.AppendLine("Aucun score de référence pour cette mesure dans `docs\\analyse-dca\\score-reference.json` : rien à comparer.");
        else if (regressions.Count == 0) t.AppendLine($"Le moteur V3 ne fait moins bien que le score de référence sur aucun contrôle (marge {Garde.Pourcent(marge)}).");
        else
        {
            t.AppendLine($"**{regressions.Count} contrôle(s) font moins bien que le score de référence** (marge {Garde.Pourcent(marge)}) — chaque écart est décomposé, contrôle par contrôle, juste en dessous :");
            foreach (var r in regressions) t.AppendLine($"- {r}");
        }
        t.AppendLine();
        Baisses(t, e, table, references ?? [], ScoreSection.De(e.V3Tous, table.Version, x.Le.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), x.Source, x.Periode,
                                                               ancienComptage: e.V3TousAncienComptage));
        t.AppendLine("## Comment la référence est construite");
        t.AppendLine();
        t.AppendLine("1. Un **avis du greffier** sur un contrôle (écran DCA, `soc.AvisAnalyseDepot`) fait foi pour ce contrôle.");
        t.AppendLine("2. Sinon, un **motif** de réclamation ou de refus (`v2.EVENEMENT_ATTENDU` → `v2.MOTIF_EVENEMENT`) rattaché à un contrôle par la table de correspondance rend ce contrôle **non conforme**, même si le dépôt a été validé ensuite (il a été reçu avec ce défaut).");
        t.AppendLine("3. Sinon, un dépôt **validé** rend chaque contrôle **conforme** : le greffier l'a laissé passer.");
        t.AppendLine("4. Un dépôt réclamé ou refusé ne tranche que les contrôles visés par ses motifs ; les autres ne comptent pas.");
        t.AppendLine("5. IA de RIG v2 : `CORRESPOND` = passe, `PAS DE CORRESPONDANCE` = bloque, `PROCHE` = je ne sais pas ; un contrôle jugé sur plusieurs pièces garde le plus sévère ; ses ids sont ramenés à ceux du moteur V3 par la table (`aliasV2`). Moteur V3 : Conforme et Sans objet = passe, Non conforme = bloque.");
        return t.ToString();
    }

    /// <summary>
    /// LA TETE DU RAPPORT (lot 18) : ce que le moteur V3 laisse passer et ce qu'il envoie au greffier, calcule sur la mesure. Combien de depots
    /// sortent « prêt à valider » et ce qu'en a decide le greffier ; combien partent au greffier et pourquoi (les controles qui empechent
    /// « prêt à valider », dont ceux qui l'empechent SEULS) ; le nombre de defauts laisses passer (<see cref="Garde.LaissesPasser"/>, 0 exige) ;
    /// et SUR QUOI ce zero est prouve : les depots reclames ou refuses dont les pieces ont ete lues -- un depot aux pieces introuvables est
    /// « impossible », il ne peut pas sortir « prêt à valider » -- et les defauts releves par le greffier que le moteur a reellement juges.
    /// </summary>
    private static void Tete(StringBuilder t, Contexte x, Evaluation e, Correspondances table)
    {
        var v3 = e.Depots.Where(d => d.V3 is not null).ToList();
        if (v3.Count == 0) return;
        string S(DossierMesure d) => AnalyseV3.Synthese(d.V3!);
        int Etat(IEnumerable<DossierMesure> l, string etat) => l.Count(d => d.Decision.Etat == etat);
        var prets = v3.Where(d => S(d) == "prêt à valider").OrderBy(d => d.Decision.IdFlux).ToList();
        var greffier = v3.Where(d => S(d) != "prêt à valider").ToList();
        var laisses = Garde.LaissesPasser(e, table);
        var lus = v3.Where(d => AnalyseV3.PiecesLues(d.V3!)).ToList();
        var reclames = v3.Where(d => d.Decision.Etat is "N" or "O").ToList();
        var reclamesLus = reclames.Where(d => AnalyseV3.PiecesLues(d.V3!)).OrderBy(d => d.Decision.IdFlux).ToList();
        // Les defauts releves par le greffier (verite non conforme, controle x depot) sur les depots dont les pieces sont lues, et ce qu'en rend le moteur.
        var defauts = lus.SelectMany(d => Reference.Verites(d.Decision, table, d.V3!.Resultats.Select(r => r.Id))
                             .Where(kv => kv.Value.Verite == Verite.NonConforme)
                             .Select(kv => (Depot: d, Controle: kv.Key, Rendu: AnalyseV3.Rendre(d.V3!.Resultats.First(r => r.Id == kv.Key))))).ToList();
        var juges = defauts.Where(j => j.Rendu != Rendu.NonJuge).ToList();

        t.AppendLine("## En tête : ce que le moteur V3 laisse passer, et ce qu'il envoie au greffier");
        t.AppendLine();
        t.AppendLine("| | |");
        t.AppendLine("|---|---|");
        t.AppendLine($"| Dépôts analysés par le moteur V3 | {N(v3.Count)} (validés : {N(Etat(v3, "V"))} · réclamés : {N(Etat(v3, "N"))} · refusés : {N(Etat(v3, "O"))}) |");
        t.AppendLine($"| **Prêt à valider** | {N(prets.Count)} — validés par le greffier : {N(Etat(prets, "V"))} · réclamés : {N(Etat(prets, "N"))} · refusés : {N(Etat(prets, "O"))} |");
        t.AppendLine($"| **Partent au greffier** | {N(greffier.Count)} — à revoir : {N(greffier.Count(d => S(d) == "à revoir"))} · à réclamer : {N(greffier.Count(d => S(d) == "à réclamer"))} · impossible (pièces introuvables ou analyse en échec) : {N(greffier.Count(d => S(d) == "impossible"))} |");
        t.AppendLine($"| **Défauts laissés passer** (garde sans marge : 0 exigé) | {(laisses.Count == 0 ? "**0**" : $"**{N(laisses.Count)} — ROUGE**")} |");
        t.AppendLine();
        foreach (var l in laisses) t.AppendLine($"- **Laissé passer** : {Cellule(l)}");
        if (laisses.Count > 0) t.AppendLine();

        if (prets.Count > 0)
        {
            t.AppendLine($"**Les {N(prets.Count)} dépôts « prêt à valider »** — chaque contrôle y est conforme ou sans objet avec sa raison :");
            t.AppendLine();
            t.AppendLine("| Flux | Décision du greffier | Conformes | Sans objet | Dossier lu dans la copie V3 de dev (écran DCA de dev) |");
            t.AppendLine("|---:|---|---:|---:|---|");
            foreach (var d in prets.Take(40))
                t.AppendLine($"| {d.Decision.IdFlux} | {d.Decision.EtatLisible} | {N(d.V3!.Resultats.Count(r => r.Verdict == Verdict.Conforme))} | {N(d.V3!.Resultats.Count(r => r.Verdict == Verdict.SansObjet))} | {(x.FluxDansCopieV3 is null ? "—" : x.FluxDansCopieV3.Contains(d.Decision.IdFlux) ? "oui" : "non (lu dans la base source)")} |");
            if (prets.Count > 40) t.AppendLine($"| … | {N(prets.Count - 40)} autres | | | |");
            t.AppendLine();
        }

        // Sur quoi le zero est prouve.
        var parRendu = string.Join(" · ", new[] { (Rendu.Bloque, "bloqués (non conforme)"), (Rendu.NeSaitPas, "signalés (je ne sais pas)"), (Rendu.Passe, "laissés passer") }
            .Select(r => $"{r.Item2} {N(juges.Count(j => j.Rendu == r.Item1))}"));
        var nonJuges = defauts.Where(j => j.Rendu == Rendu.NonJuge).GroupBy(j => CauseNonJugeV3(j.Depot.V3!, j.Controle)).OrderByDescending(g => g.Count())
            .Select(g => $"{g.Key} ×{N(g.Count())}").ToList();
        t.AppendLine("**Sur quoi ce zéro est prouvé.**");
        t.AppendLine();
        t.AppendLine($"- **Dépôts réclamés ou refusés** : {N(x.TranchesN + x.TranchesO)} tranchés dans la période ; {N(reclames.Count)} dans le périmètre du moteur V3 ; **leurs pièces lues pour {N(reclamesLus.Count)}**"
                     + (reclamesLus.Count == 0 ? "" : $" (flux {string.Join(", ", reclamesLus.Select(d => $"{d.Decision.IdFlux} {d.Decision.EtatLisible} → {S(d)}"))})")
                     + $". Le point (a) — aucun réclamé ou refusé « prêt à valider » — n'est **prouvé que sur ces {N(reclamesLus.Count)}** : les {N(reclames.Count - reclamesLus.Count)} autres sont « impossible » (pièces introuvables), ils partent au greffier sans avoir été lus.");
        t.AppendLine($"- **Défauts relevés par le greffier sur des dépôts aux pièces lues** (contrôle × dépôt, motif rattaché ou avis) : {N(defauts.Count)} — jugés par le moteur V3 : {N(juges.Count)} ({parRendu})"
                     + (nonJuges.Count == 0 ? "" : $" ; non jugés : {N(defauts.Count - juges.Count)} ({string.Join(" ; ", nonJuges)})")
                     + $". Le point (b) — aucun défaut rendu conforme ou sans objet — est prouvé sur les {N(juges.Count)} jugés.");
        t.AppendLine($"- **Pourquoi si peu de réclamés avec leurs pièces** : le partage ne garde que les pièces de {N(x.PiecesJoignables)} des {N(x.TranchesV + x.TranchesN + x.TranchesO)} dépôts tranchés de la période. Les pièces des dépôts validés plus anciens sont archivées dans Vidiged (base DEPOT), qui n'est pas déclarée en dev ; celles des dépôts réclamés ou refusés ne sont pas archivées (information du plan, non mesurée par ce banc). Les dépôts validés après une réclamation entrent dans le point (b) quand leurs pièces sont lues.");
        t.AppendLine();

        // Pourquoi les autres partent au greffier : chaque controle qui empeche « prêt à valider », et les impossibles par raison.
        t.AppendLine("### Pourquoi ils partent au greffier");
        t.AppendLine();
        var impossibles = greffier.Where(d => S(d) == "impossible").ToList();
        if (impossibles.Count > 0)
            t.AppendLine($"**« Impossible » : {N(impossibles.Count)} dépôts**, sans synthèse : "
                         + string.Join(" ; ", impossibles.GroupBy(d => Generique(d.V3!.Raison ?? "")).OrderByDescending(g => g.Count()).Select(g => $"{Cellule(g.Key)} ×{N(g.Count())}")) + ".");
        var finis = greffier.Where(d => S(d) != "impossible").ToList();
        var retenus = finis.Select(d => (Depot: d, Controles: d.V3!.Resultats.Where(r => !MoteurAnalyse.LaissePasser(r)).ToList())).ToList();
        t.AppendLine();
        t.AppendLine($"**« À revoir » ou « à réclamer » : {N(finis.Count)} dépôts.** Chaque contrôle qui empêche « prêt à valider » (il ne rend ni conforme ni sans objet avec sa raison) ; « lui seul » : les dépôts qu'il est seul à retenir — ils seraient « prêt à valider » s'il tranchait conforme.");
        t.AppendLine();
        t.AppendLine("| Contrôle | id | Dépôts qu'il retient | dont lui seul | Ce qu'il rend le plus souvent |");
        t.AppendLine("|---|---|---:|---:|---|");
        foreach (var g in retenus.SelectMany(y => y.Controles.Select(r => (y.Depot, r, Seul: y.Controles.Count == 1))).GroupBy(y => y.r.Id)
                                 .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            var rendu = g.GroupBy(y => $"{y.r.Verdict switch { Verdict.JeNeSaisPas => "je ne sais pas", Verdict.NonConforme => string.IsNullOrWhiteSpace(y.r.MotifReclamation) ? "non conforme sans motif" : "non conforme avec motif", Verdict.SansObjet => "sans objet sans raison", var v => v.ToString() }} : {Generique(y.r.Raison ?? "")}")
                         .OrderByDescending(y => y.Count()).First();
            t.AppendLine($"| {Cellule(e.Libelles.GetValueOrDefault(g.Key, g.Key))} | `{g.Key}` | {N(g.Count())} | {N(g.Count(y => y.Seul))} | {Cellule(Texte.Court(rendu.Key, 150))} (×{N(rendu.Count())}) |");
        }
        t.AppendLine();
        var parNombre = retenus.GroupBy(y => Math.Min(y.Controles.Count, 6)).OrderBy(g => g.Key).Select(g => $"{(g.Key == 6 ? "6 ou plus" : N(g.Key))} : {N(g.Count())}");
        t.AppendLine($"Nombre de contrôles qui retiennent chaque dépôt : {string.Join(" · ", parNombre)}.");
        t.AppendLine();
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
        t.AppendLine($"**Tranchée : oui pour l'état, en partie pour le motif.** L'état de la demande (`DMND_ETAT_DEMANDE` V / N / O) dit toujours si le dépôt est passé. Le motif de l'événement attendu se lit, mais c'est un texte libre (code `9LIB`) dans {Garde.Pourcent(P(libres))} des cas : la table de mots-clés en rattache **{Garde.Pourcent(P(contenu))} à un contrôle de contenu**, {Garde.Pourcent(P(frais))} à des frais à régler (contrôle `verification_frais_dca`, dans le moteur V3 depuis `dca-1.3.0`), {Garde.Pourcent(P(hors))} sont une demande du déposant ou un motif général (aucun contrôle), et **{Garde.Pourcent(P(non))} restent non rattachés**. La référence prend donc l'état pour tout dépôt et le motif seulement quand il vise un contrôle ; les avis contrôle par contrôle de l'écran la remplacent dès qu'ils existent.");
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

    private static string Case(Compte c) => c.Juges + c.SansObjet == 0 ? "—" : c.TauxAccord is null ? $"{Garde.Accord(c)} · B {N(c.BloquesATort)} · P {N(c.PassesRetenus)}" : $"{Garde.Pourcent(c.TauxAccord)} ({N(c.Juges)}){Garde.HorsTaux(c)} · B {N(c.BloquesATort)} · P {N(c.PassesRetenus)}";

    /// <summary>
    /// Le tableau AVANT / APRES (lot 8) : la version mesuree auparavant (<paramref name="avant"/> : la reference que cette mesure remplace, ou
    /// l'option --avant), celle d'aujourd'hui sur tous ses depots et sur les depots communs, et l'IA de RIG v2 sur ces memes depots communs --
    /// en tout et par controle. Pour chaque controle ou le moteur reste sous RIG v2, la derniere colonne dit pourquoi (<see cref="Pourquoi"/>).
    /// </summary>
    private static void AvantApres(StringBuilder t, Evaluation e, ScoreSection avant, Correspondances table, string? note)
    {
        var apres = MoteurAnalyse.Version;
        t.AppendLine($"## Avant / après : `{avant.VersionMoteur}`, `{apres}` et l'IA de RIG v2");
        t.AppendLine();
        t.AppendLine($"`{avant.VersionMoteur}` : mesure du {avant.Le ?? "(date inconnue)"} sur {N(avant.Depots)} dépôts ({Cellule(avant.Source ?? "source inconnue")}){(note is null ? "" : $" — {note}")}. `{apres}` : cette mesure, sur tous ses dépôts ({N(e.V3Tous.Depots)}) et sur les {N(e.V3Communs.Depots)} dépôts que l'IA de RIG v2 a aussi analysés, où elle se compare à RIG v2. Chaque case : accord (jugements) · **B** bloqués à tort · **P** laissés passer à tort ; « — » : pas jugé. La dernière colonne dit, pour chaque contrôle où le moteur V3 reste sous RIG v2 sur les dépôts communs, pourquoi : **lecture IA fermée** (la porte de lecture des pièces par une IA attend le choix du service par l'utilisateur, et le code n'a rien tenté), **lecture par le code** (le code a lu la pièce sans conclure : un vrai « je ne sais pas »), **pièce** (introuvable, illisible ou classée sans certitude) ou **règle**. La ligne « Tous les contrôles » additionne, dans chaque colonne, les contrôles que CETTE analyse juge : d'une version du moteur à l'autre elle se compare, mais pas entre le moteur V3 et RIG v2, qui ne jugent pas les mêmes contrôles — leur comparaison est dans « En tout — sur les mêmes jugements ».");
        t.AppendLine();
        t.AppendLine($"| Contrôle | `{avant.VersionMoteur}` | `{apres}` — tous | `{apres}` — communs | IA de RIG v2 — communs | Pourquoi le moteur V3 reste sous RIG v2 |");
        t.AppendLine("|---|---:|---:|---:|---:|---|");
        t.AppendLine($"| **Tous les contrôles** (chacune les siens) | {Case(avant.Total)} | {Case(e.V3Tous.Total)} | {Case(e.V3Communs.Total)} | {Case(e.V2Communs.Total)} | |");
        foreach (var id in e.Ordre)
        {
            var (a, b, c, v2) = (avant.Controles.GetValueOrDefault(id, Compte.Vide), e.V3Tous.ParControle.GetValueOrDefault(id, Compte.Vide),
                                 e.V3Communs.ParControle.GetValueOrDefault(id, Compte.Vide), e.V2Communs.ParControle.GetValueOrDefault(id, Compte.Vide));
            if (a.Juges + a.SansObjet + b.Juges + b.SansObjet + c.Juges + c.SansObjet + v2.Juges == 0) continue;
            t.AppendLine($"| {Cellule(e.Libelles.GetValueOrDefault(id, id))} `{id}` | {Case(a)} | {Case(b)} | {Case(c)} | {Case(v2)} | {Cellule(Pourquoi(e, table, id, c, v2) ?? "")} |");
        }
        t.AppendLine();
    }

    /// <summary>Le titre d'un passage d'une section de score a la suivante : la garde (Program.MesureAsync) verifie qu'il est ecrit avant
    /// d'accepter une nouvelle reference.</summary>
    internal static string TitreEtape(ScoreSection a, ScoreSection b) => $"{DebutEtape(a, b)} ({b.Le ?? "date inconnue"})";

    /// <summary>Le debut du titre d'une etape, sans la date de la section d'arrivee (une mesure du jeu fige n'en garde pas).</summary>
    internal static string DebutEtape(ScoreSection a, ScoreSection b) => $"#### `{a.VersionMoteur}` ({a.Le ?? "date inconnue"}) → `{b.VersionMoteur}`";

    /// <summary>
    /// LES BAISSES DECOMPOSEES (lot 19, relecture finale objection 4) : d'une reference a la suivante (l'historique du score), puis de la
    /// reference a cette mesure, l'ecart du taux d'accord total, par composante (je ne sais pas, bloques et laisses passer a tort) et par
    /// controle (<see cref="PartDeBaisse"/> : la somme des parts est l'ecart). Un changement de COMPTAGE entre deux sections (les lectures tentees
    /// par le code comptees en « je ne sais pas » depuis dca-1.9.0) est nomme ; pour cette mesure, sa part est mesuree (meme analyses, comptees
    /// a l'ancienne). Pour chaque controle, ce que rend le moteur d'aujourd'hui sur ses « je ne sais pas » et ses bloques a tort.
    /// </summary>
    internal static void Baisses(StringBuilder t, Evaluation e, Correspondances table, IReadOnlyList<ScoreSection> references, ScoreSection mesure)
    {
        var etapes = references.Append(mesure).ToList();
        if (etapes.Count < 2) return;
        t.AppendLine("### D'une référence à l'autre : chaque écart décomposé, contrôle par contrôle");
        t.AppendLine();
        t.AppendLine("Une référence remplacée reste dans `docs\\analyse-dca\\score-reference.json` (section « historique ») : chaque passage d'une référence à la suivante, puis à cette mesure, est décomposé ici. Le taux d'accord est 1 − E/N : N = jugements retenus (hors « sans objet »), E = ceux sans accord (je ne sais pas, bloqués à tort, laissés passer à tort). **Part d'un contrôle** = ce que ses erreurs pesaient sur le total avant, moins ce qu'elles pèsent après, en points : la somme des parts est exactement l'écart du total. Une part positive : le contrôle juge davantage sans se tromper davantage (il dilue les erreurs des autres).");
        t.AppendLine();
        for (var i = 1; i < etapes.Count; i++) Etape(t, e, table, etapes[i - 1], etapes[i], derniere: i == etapes.Count - 1);
    }

    private static void Etape(StringBuilder t, Evaluation e, Correspondances table, ScoreSection a, ScoreSection b, bool derniere)
    {
        static double Pts(Compte c) => (c.TauxAccord ?? 0) * 100;
        static string P(double x) => x.ToString("+0.0;-0.0;0.0", Fr) + " pt";
        var (ta, tb) = (a.Total, b.Total);
        t.AppendLine($"{TitreEtape(a, b)}{(derniere ? " — cette mesure" : "")}");
        t.AppendLine();
        t.AppendLine($"Accord, tous les contrôles : **{Garde.Pourcent(ta.TauxAccord)}** ({N(ta.AccordsRetenus)}/{N(ta.Juges)}) → **{Garde.Pourcent(tb.TauxAccord)}** ({N(tb.AccordsRetenus)}/{N(tb.Juges)}), soit **{P(Pts(tb) - Pts(ta))}**.");
        t.AppendLine();
        if (a.TentativesComptees != b.TentativesComptees)
        {
            var ligne = $"**Le comptage a changé entre les deux** : jusqu'à `{(a.TentativesComptees ? b : a).VersionMoteur}`, une lecture **tentée par le code** qui ne concluait pas, suivie de la porte IA fermée, était comptée « non jugée » ; depuis `dca-1.9.0` c'est un « je ne sais pas » du moteur, qui compte dans les jugements et le taux (relecture finale, objection 3).";
            if (!a.TentativesComptees && (derniere ? e.V3TousAncienComptage.Total : b.TotalAncienComptage) is { } ancien)
            {
                ligne += $" Mesuré sur ces mêmes analyses : au comptage d'avant, `{b.VersionMoteur}` ferait **{Garde.Pourcent(ancien.TauxAccord)}** ({N(ancien.AccordsRetenus)}/{N(ancien.Juges)}) — **le moteur explique {P(Pts(ancien) - Pts(ta))}, le comptage {P(Pts(tb) - Pts(ancien))}** ({N(tb.NeSaitPas - ancien.NeSaitPas)} lectures tentées passent de « non jugé » à « je ne sais pas »).";
            }
            t.AppendLine(ligne);
            t.AppendLine();
        }
        // Les composantes : chaque sorte d'erreur, son poids avant et apres.
        double Na = ta.Juges, Nb = tb.Juges;
        double Effet(int xa, int xb) => 100 * ((Na <= 0 ? 0 : xa / Na) - (Nb <= 0 ? 0 : xb / Nb));
        t.AppendLine($"| | `{a.VersionMoteur}` | `{b.VersionMoteur}` | Effet sur l'accord |");
        t.AppendLine("|---|---:|---:|---:|");
        t.AppendLine($"| Jugements retenus (hors sans objet) | {N(ta.Juges)} | {N(tb.Juges)} | |");
        t.AppendLine($"| dont non jugés avant, jugés après (jugements tentés en plus) | | {N(Math.Max(0, ta.NonJuges - tb.NonJuges))} | |");
        t.AppendLine($"| Je ne sais pas | {N(ta.NeSaitPas)} | {N(tb.NeSaitPas)} | {P(Effet(ta.NeSaitPas, tb.NeSaitPas))} |");
        t.AppendLine($"| Bloqués à tort | {N(ta.BloquesATort)} | {N(tb.BloquesATort)} | {P(Effet(ta.BloquesATort, tb.BloquesATort))} |");
        t.AppendLine($"| Laissés passer à tort (hors sans objet) | {N(ta.PassesRetenus)} | {N(tb.PassesRetenus)} | {P(Effet(ta.PassesRetenus, tb.PassesRetenus))} |");
        t.AppendLine($"| Non jugés | {N(ta.NonJuges)} | {N(tb.NonJuges)} | |");
        t.AppendLine($"| **Écart du total** | | | **{P(Pts(tb) - Pts(ta))}** |");
        t.AppendLine();

        var parts = PartDeBaisse.Decomposer(a, b);
        if (!parts.Any(p => p.Change)) { t.AppendLine("Aucun contrôle n'a changé."); t.AppendLine(); return; }
        t.AppendLine($"| Contrôle | Jugements retenus | Accord | Part (points) | Ce qui a changé | Ce que rend le moteur d'aujourd'hui (`{MoteurAnalyse.Version}`) |");
        t.AppendLine("|---|---:|---:|---:|---|---|");
        foreach (var p in parts.Where(p => p.Change))
            t.AppendLine($"| {Cellule(e.Libelles.GetValueOrDefault(p.Controle, p.Controle))} `{p.Controle}` | {N(p.Avant.Juges)} → {N(p.Apres.Juges)} | {Garde.Pourcent(p.Avant.TauxAccord)} → {Garde.Pourcent(p.Apres.TauxAccord)} | {P(p.Points)} | {Cellule(p.CeQuiAChange())} | {Cellule(Aujourdhui(e, table, p.Controle))} |");
        var inchanges = parts.Where(p => !p.Change).ToList();
        if (inchanges.Count > 0)
            t.AppendLine($"| Contrôles inchangés ({N(inchanges.Count)}) | | | {P(inchanges.Sum(p => p.Points))} | mêmes comptes : leurs {N(inchanges.Sum(p => PartDeBaisse.Erreurs(p.Apres)))} erreurs pèsent sur {N(tb.Juges)} jugements au lieu de {N(ta.Juges)} | |");
        t.AppendLine($"| **Somme des parts** | | | **{P(parts.Sum(p => p.Points))}** | = écart du total | |");
        t.AppendLine();
    }

    /// <summary>Ce que rend le moteur d'aujourd'hui sur ce controle la ou il n'est pas d'accord avec le greffier : ses bloques a tort (flux) et
    /// la raison la plus frequente de ses « je ne sais pas », par cause (lecture par le code, signature, piece, regle).</summary>
    private static string Aujourdhui(Evaluation e, Correspondances table, string id)
    {
        var bloques = new List<int>();
        var doutes = new List<string>();
        foreach (var d in e.Depots.Where(d => d.V3 is not null))
        {
            if (d.V3!.Resultats.FirstOrDefault(r => r.Id == id) is not { } r) continue;
            if (!Reference.Verites(d.Decision, table, [id]).TryGetValue(id, out var v)) continue;
            var rendu = AnalyseV3.Rendre(r);
            if (rendu == Rendu.Bloque && v.Verite == Verite.Conforme) bloques.Add(d.Decision.IdFlux);
            else if (rendu == Rendu.NeSaitPas) doutes.Add(Generique(r.Raison ?? ""));
        }
        var l = new List<string>();
        if (bloques.Count > 0) l.Add($"bloqué à tort ×{N(bloques.Count)} (flux {string.Join(", ", bloques.Order().Take(6))}{(bloques.Count > 6 ? "…" : "")})");
        if (doutes.Count > 0)
        {
            var g = doutes.GroupBy(x => x).OrderByDescending(x => x.Count()).First();
            l.Add($"je ne sais pas ×{N(doutes.Count)}, le plus souvent : {Texte.Court(g.Key, 120)} (×{N(g.Count())})");
        }
        return l.Count == 0 ? "—" : string.Join(" ; ", l);
    }

    /// <summary>
    /// Pourquoi le moteur V3 reste sous l'IA de RIG v2 sur le controle <paramref name="id"/> (null s'il ne l'est pas) : ce qu'il rend la ou il
    /// n'est pas d'accord avec le greffier, sur les depots communs. Non juge faute de lecture IA = « lecture IA fermée » ; pieces introuvables,
    /// page illisible, classement incertain = « pièce » ; bloque ou laisse passer a tort, ou un « je ne sais pas » d'une regle sur la base =
    /// « règle » ; controle de RIG v2 que le moteur n'a pas = « règle » aussi (absente). La cause la plus frequente, et sa raison type.
    /// </summary>
    internal static string? Pourquoi(Evaluation e, Correspondances table, string id, Compte v3, Compte v2)
    {
        if (v2.Juges == 0 || (v3.Juges > 0 && v3.TauxAccord >= v2.TauxAccord - 1e-9)) return null;
        var enV3 = AnalyseV3.Catalogue.Any(c => c.Id == id);
        if (!enV3) return "**règle** — contrôle de RIG v2 sans équivalent dans le moteur V3";
        var causes = new List<(string Cause, string Raison)>();
        foreach (var d in e.Depots.Where(d => d is { V2: not null, V3: not null }))
        {
            if (!Reference.Verites(d.Decision, table, [id]).TryGetValue(id, out var v)) continue;
            if (d.V3!.Resultats.FirstOrDefault(r => r.Id == id) is not { } r) continue;
            var rendu = AnalyseV3.Rendre(r);
            if ((rendu == Rendu.Passe && v.Verite == Verite.Conforme) || (rendu == Rendu.Bloque && v.Verite == Verite.NonConforme)) continue;
            var raison = r.Raison ?? "";
            var cause = AnalyseV3.LectureIaFermee(r) ? "lecture IA fermée"
                      : AnalyseV3.TentativeDuCode(raison) ? "lecture par le code"
                      : Piece(raison) ? "pièce"
                      : "règle";
            causes.Add((cause, rendu is Rendu.Passe or Rendu.Bloque ? $"{(rendu == Rendu.Bloque ? "bloqué" : "laissé passer")} à tort : {Generique(raison)}" : Generique(raison)));
        }
        if (causes.Count == 0) return null;
        var g = causes.GroupBy(c => c.Cause).OrderByDescending(x => x.Count()).First();
        var type = g.GroupBy(c => c.Raison).OrderByDescending(x => x.Count()).First();
        var autres = causes.Count - g.Count();
        return $"**{g.Key}** — {N(g.Count())} sur {N(causes.Count)} écart(s) : {Texte.Court(type.Key, 110)}{(autres > 0 ? $" (autres causes : {N(autres)})" : "")}";
    }

    private static bool Piece(string raison)
        => new[] { "pièces introuvables", "pièce illisible", "classement incertain", "aucune pièce", "n'est reconnu", "lecture des pièces", "page" }
               .Any(m => raison.Contains(m, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// LES VERDICTS FAUX, UN PAR UN (lot 8) : chaque controle que le moteur V3 d'aujourd'hui dit Non conforme alors que le greffier l'a laisse
    /// passer (bloque a tort), puis chaque controle qu'il laisse passer alors que le greffier l'a reclame (laisse passer a tort), et chaque cas
    /// examine a la main (<paramref name="expliques"/>, « sens » : bloqué par defaut, ou « laissé passer »), en face de ce que rend le moteur
    /// aujourd'hui sur les memes depots. Un verdict faux d'aujourd'hui que le fichier n'explique pas est nomme « non examiné ».
    /// </summary>
    private static void Blocages(StringBuilder t, Evaluation e, Correspondances table, IReadOnlyList<BlocageExplique> expliques)
    {
        var parFlux = e.Depots.Where(d => d.V3 is not null).GroupBy(d => d.Decision.IdFlux).ToDictionary(g => g.Key, g => g.First());
        var faux = new List<(int Flux, string Controle, bool Bloque)>();
        foreach (var d in parFlux.Values)
            foreach (var (c, v) in Reference.Verites(d.Decision, table, d.V3!.Resultats.Select(r => r.Id)))
                switch (v.Verite, AnalyseV3.Rendre(d.V3.Resultats.First(r => r.Id == c)))
                {
                    case (Verite.Conforme, Rendu.Bloque): faux.Add((d.Decision.IdFlux, c, true)); break;
                    case (Verite.NonConforme, Rendu.Passe): faux.Add((d.Decision.IdFlux, c, false)); break;
                }
        static bool Bloque(BlocageExplique x) => x.Sens is null || x.Sens.StartsWith("bloq", StringComparison.OrdinalIgnoreCase);
        if (faux.Count == 0 && expliques.Count == 0) return;

        // Ce que rend le moteur d'aujourd'hui pour un depot : un etat court, et sa raison.
        (string Etat, string Raison) Etat(int flux, string controle)
        {
            if (!parFlux.TryGetValue(flux, out var d)) return ("dépôt non mesuré", "");
            if (d.V3!.Resultats.FirstOrDefault(r => r.Id == controle) is not { } r) return ("contrôle absent", "");
            var verite = Reference.Verites(d.Decision, table, [controle]).TryGetValue(controle, out var v) ? v.Verite : (Verite?)null;
            var etat = r.Verdict switch
            {
                Verdict.Conforme or Verdict.SansObjet when verite == Verite.NonConforme => "**passe encore à tort**",
                Verdict.Conforme => "conforme", Verdict.SansObjet => "sans objet", Verdict.JeNeSaisPas => "je ne sais pas",
                _ => verite == Verite.Conforme ? "**bloque encore à tort**" : "non conforme",
            };
            return (etat, Generique(r.Raison));
        }
        string Aujourdhui(IReadOnlyList<int> flux, string controle)
        {
            var etats = flux.Select(f => (Flux: f, E: Etat(f, controle))).ToList();
            return string.Join(" ; ", etats.GroupBy(x => x.E.Etat).OrderByDescending(g => g.Count()).Select(g =>
                $"{g.Key} ×{g.Count()}{(g.Key.Contains("encore", StringComparison.Ordinal) && flux.Count > 1 ? $" (flux {string.Join(", ", g.Select(x => x.Flux))})" : "")}"
                + (flux.Count == 1 && g.First().E.Raison.Length > 0 ? $" : {Texte.Court(g.First().E.Raison, 140)}" : "")));
        }
        static string Depots(IReadOnlyList<int> flux)
            => flux.Count <= 8 ? string.Join(", ", flux) : $"{flux.Count} dépôts : {string.Join(", ", flux.Take(5))}… (liste complète dans blocages-a-tort.json)";
        void Tableau(bool bloque)
        {
            t.AppendLine($"| Contrôle | Dépôts (flux) | Constaté en | Aujourd'hui (`{MoteurAnalyse.Version}`) | Cause | Explication | Preuve |");
            t.AppendLine("|---|---|---|---|---|---|---|");
            var vus = new HashSet<(int, string)>();
            foreach (var x in expliques.Where(x => Bloque(x) == bloque).OrderBy(x => x.Controle, StringComparer.Ordinal).ThenBy(x => x.Flux.FirstOrDefault()))
            {
                foreach (var f in x.Flux) vus.Add((f, x.Controle));
                t.AppendLine($"| `{x.Controle}` | {Depots(x.Flux)} | `{Cellule(x.ConstateEn)}` | {Cellule(Aujourdhui(x.Flux, x.Controle))} | {Cellule(x.Cause)} | {Cellule(x.Explication)} | {Cellule(x.Preuve)} |");
            }
            foreach (var (flux, controle, _) in faux.Where(a => a.Bloque == bloque && !vus.Contains((a.Flux, a.Controle))).OrderBy(a => a.Controle, StringComparer.Ordinal).ThenBy(a => a.Flux))
                t.AppendLine($"| `{controle}` | {flux} | `{MoteurAnalyse.Version}` | {Cellule(Aujourdhui([flux], controle))} | non examiné | — | — |");
            t.AppendLine();
        }

        t.AppendLine("## Les blocages à tort du moteur V3, un par un");
        t.AppendLine();
        t.AppendLine($"Chaque contrôle que le moteur V3 d'aujourd'hui (`{MoteurAnalyse.Version}`) dit **non conforme** alors que le greffier l'a laissé passer, et chaque blocage à tort examiné dans une version précédente (`tests\\AnalyseDcaFiabiliteCheck\\blocages-a-tort.json`). **Cause** : « règle » = la règle avait tort, elle est corrigée ; « greffier » = la règle a raison, le greffier a laissé passer un défaut (la règle n'est pas touchée) ; « donnée » = la base lue est fausse ou incomplète ; « pièce » = le défaut est dans une pièce que ce contrôle ne lit pas. La colonne « aujourd'hui » est mesurée, pas déclarée.");
        t.AppendLine();
        Tableau(bloque: true);
        if (faux.Any(a => !a.Bloque) || expliques.Any(x => !Bloque(x)))
        {
            t.AppendLine("### Et les laissés passer à tort");
            t.AppendLine();
            t.AppendLine("Chaque contrôle que le moteur V3 d'aujourd'hui laisse passer (conforme ou sans objet) alors que le greffier l'a réclamé, avec la même lecture.");
            t.AppendLine();
            Tableau(bloque: false);
        }
    }

    /// <summary>Les raisons les plus frequentes des « je ne sais pas » du moteur V3 : ce qu'il faut ameliorer pour qu'il tranche. Les details
    /// propres a un depot (entre parentheses ou guillemets, chiffres) sont masques : le rapport ne recopie ni noms de fichiers ni identifiants.</summary>
    private static void RaisonsV3(StringBuilder t, Evaluation e, CopieComparee? copie)
    {
        var raisons = e.Depots.Where(d => d.V3 is not null)
                       .SelectMany(d => d.V3!.Resultats.Where(r => AnalyseV3.Rendre(r) == Rendu.NeSaitPas).Select(r => (Resultat: r, Depot: d)))
                       .GroupBy(x => (x.Resultat.Id, Raison: Generique(x.Resultat.Raison))).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Id, StringComparer.Ordinal)
                       .Take(15).ToList();
        if (raisons.Count == 0 && copie is null) return;
        t.AppendLine("## Pourquoi le moteur V3 ne sait pas");
        t.AppendLine();
        if (copie is not null) CopieDeDev(t, copie);
        if (raisons.Count == 0) return;
        var parCopie = raisons.Any(g => g.Any(x => x.Depot.CopieIncomplete is not null));
        t.AppendLine("Les raisons de ses « je ne sais pas » les plus fréquentes (contrôles qui ont tourné ; le détail propre à un dépôt est masqué par « … ») :");
        t.AppendLine();
        t.AppendLine(parCopie ? "| Contrôle | Raison | Fois | dont cause « copie de dev incomplète » |" : "| Contrôle | Raison | Fois |");
        t.AppendLine(parCopie ? "|---|---|---:|---:|" : "|---|---|---:|");
        foreach (var g in raisons)
            t.AppendLine($"| `{g.Key.Id}` | {Cellule(g.Key.Raison)} | {N(g.Count())} |{(parCopie ? $" {N(g.Count(x => x.Depot.CopieIncomplete is not null))} |" : "")}");
        t.AppendLine();
        CapitalAbsent(t, e);
    }

    /// <summary>
    /// Les « aucun capital inscrit au registre » du moteur V3, par cause lue dans le dossier qu'il a lu (MesureBase) : un capital VARIABLE
    /// inscrit sans montant (RegleCapital rend « je ne sais pas » sur le montant absent avant de regarder la variabilite -- regle du
    /// moteur, non touchee par la mesure), aucun montant du tout, ou une copie de dev incomplete.
    /// </summary>
    private static void CapitalAbsent(StringBuilder t, Evaluation e)
    {
        var depots = e.Depots.Where(d => d.V3?.Resultats.Any(r => r.Id == ReglesDca.CapitalSocial && r.Verdict == Verdict.JeNeSaisPas
                                                                  && (r.Raison ?? "").StartsWith("aucun capital inscrit", StringComparison.Ordinal)) == true).ToList();
        if (depots.Count == 0) return;
        t.AppendLine($"**« Aucun capital inscrit au registre » ({N(depots.Count)} dépôts), par cause lue dans le dossier qu'a lu le moteur :** "
                     + string.Join(" ; ", depots.GroupBy(d => d.CopieIncomplete is not null ? "copie de dev incomplète" : d.CapitalAbsent ?? "cause non relevée")
                                              .OrderByDescending(g => g.Count()).Select(g => $"{g.Key} ×{N(g.Count())} (flux {string.Join(", ", g.Select(d => d.Decision.IdFlux).Order())})"))
                     + ". Un capital variable inscrit sans montant n'a rien à comparer : la règle du capital (`ReglesDca.RegleCapital`) rend « je ne sais pas » sur le montant absent avant de regarder la variabilité, qui rend « sans objet » quand un montant existe — à trancher dans la règle, pas par la mesure.");
        t.AppendLine();
    }

    /// <summary>
    /// Ce qui manque a la copie V3 de dev (MesureBase la relit contre la base source, dossier par dossier) : sans fiche societe (INSCRIT_PM),
    /// le dossier n'a ni capital, ni cloture statutaire, ni denomination statutaire ; la regle du capital rend alors « aucun capital inscrit
    /// au registre ». La cause est nommee « copie de dev incomplète », avec ce que la mesure en a fait.
    /// </summary>
    private static void CopieDeDev(StringBuilder t, CopieComparee c)
    {
        var inc = c.Incompletes;
        string Liste(IEnumerable<ManqueCopie> l) => string.Join(", ", l.Select(m => m.Dossier?.ToString(CultureInfo.InvariantCulture) ?? $"flux {m.Flux}").Distinct());
        if (inc.Count == 0)
        {
            t.AppendLine($"**Copie V3 de dev** : relue contre la base source sur les {N(c.FluxCompares)} dépôts qu'elle connaît, il ne lui manque rien que la source ait.");
            t.AppendLine();
        }
        else
        {
            t.AppendLine($"**Cause « copie de dev incomplète »** — mesurée : le dossier de chacun des {N(c.FluxCompares)} dépôts que la copie V3 de dev connaît est relu dans la copie ET dans la base source. Il manque à la copie, pour {N(inc.Count)} d'entre eux, ce que la source a :");
            t.AppendLine();
            foreach (var g in inc.SelectMany(m => m.Manques.Select(q => (Manque: Regex.Replace(q, @" \(.*\)$", ""), m))).GroupBy(x => x.Manque).OrderByDescending(g => g.Count()))
                t.AppendLine($"- {g.Key} : {N(g.Select(x => x.m.Dossier).Distinct().Count())} dossier(s) — {Liste(g.Select(x => x.m))}.");
            t.AppendLine();
            t.AppendLine(c.Consequence);
            t.AppendLine();
        }
        var deux = c.Dossiers.Where(d => d.AbsentDesDeux.Count > 0).ToList();
        if (deux.Count > 0)
        {
            t.AppendLine($"Absent des DEUX bases (une vraie absence du registre de dev, pas un défaut de la copie) : {string.Join(" ; ", deux.SelectMany(d => d.AbsentDesDeux.Select(a => (a, d))).GroupBy(x => x.a).Select(g => $"{g.Key}, dossier(s) {Liste(g.Select(x => x.d))}"))}.");
            t.AppendLine();
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // LES DEUX ANALYSES SUR LES MEMES JUGEMENTS, LES DEFAUTS TROUVES, LA SYNTHESE DU MOTEUR V3 EXPLIQUEE (lot 9)
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Un controle d'un depot dont le greffier a tranche la verite (et d'ou elle vient), et ce qu'en rend chaque analyse : null =
    /// l'analyse n'a pas ce depot ; <see cref="Rendu.NonJuge"/> = elle l'a, sans juger ce controle.</summary>
    internal sealed record Jugement(DossierMesure Depot, string Controle, Verite Verite, string Origine, Rendu? V2, Rendu? V3);

    internal static List<Jugement> Jugements(Evaluation e, Correspondances table)
        => [.. e.Depots.Where(d => d.V2 is not null || d.V3 is not null).SelectMany(d => Reference.Verites(d.Decision, table, e.Ordre)
               .Select(kv => new Jugement(d, kv.Key, kv.Value.Verite, kv.Value.Origine,
                                          d.V2 is { } a ? (a.Rendus.TryGetValue(kv.Key, out var r2) ? r2 : Rendu.NonJuge) : null,
                                          d.V3 is { } b ? RenduV3(b, kv.Key) : null)))];

    /// <summary>Les jugements du moteur V3 seul, ses « sans objet » a cote, hors jugements.</summary>
    private static string RendusV3(IReadOnlyList<Jugement> js) => $"{N(js.Count(j => !SansObjetV3(j)))}{Garde.HorsJugements(js.Count(SansObjetV3))}";

    /// <summary>Le moteur V3 a rendu « sans objet » sur ce controle de ce depot : rien n'a ete lu, ce n'est pas un jugement.</summary>

    internal static bool SansObjetV3(Jugement j)
        => j.V3 == Rendu.Passe && j.Depot.V3 is { } a && a.Resultats.Any(r => r.Id == j.Controle && r.Verdict == Verdict.SansObjet);

    private static Rendu RenduV3(Analyse a, string id) => a.Resultats.FirstOrDefault(r => r.Id == id) is { } r ? AnalyseV3.Rendre(r) : Rendu.NonJuge;

    /// <summary>Pourquoi le moteur V3 n'a pas juge ce controle de ce depot : il ne l'a pas, la lecture IA est fermee, ou ses pieces manquent.</summary>
    internal static string CauseNonJugeV3(Analyse a, string id)
        => a.Resultats.FirstOrDefault(r => r.Id == id) is not { } r ? "contrôle absent du moteur V3"
           : AnalyseV3.LectureIaFermee(r) ? "lecture IA fermée"
           : "pièces non lues (introuvables)";

    private static string Part(int n, int sur) => sur == 0 ? "—" : $"{Garde.Pourcent((double)n / sur)} ({N(n)}/{N(sur)})";

    /// <summary>« Ne bloque pas à tort » : parmi les jugements ou le greffier a laisse passer (verite conforme), la part que l'analyse ne dit
    /// pas non conforme. « Defauts bloques » : parmi ceux ou il a releve un defaut, la part qu'elle dit non conforme.</summary>
    private static (string NeBloquePas, string Defauts) Taux(IEnumerable<Jugement> js, Func<Jugement, Rendu?> rendu, Func<Jugement, bool>? horsTaux = null)
    {
        var juges = js.Where(j => rendu(j) is { } r && r != Rendu.NonJuge && horsTaux?.Invoke(j) != true).ToList();
        var conformes = juges.Where(j => j.Verite == Verite.Conforme).ToList();
        var defauts = juges.Where(j => j.Verite == Verite.NonConforme).ToList();
        return (Part(conformes.Count(j => rendu(j) != Rendu.Bloque), conformes.Count), Part(defauts.Count(j => rendu(j) == Rendu.Bloque), defauts.Count));
    }

    /// <summary>
    /// EN TOUT, SUR LES MEMES JUGEMENTS : memes depots (les communs), memes controles, et seulement la ou les DEUX analyses ont rendu un
    /// verdict -- le seul endroit ou leurs taux se comparent. Puis, a part, ce que l'une juge et l'autre non (et pourquoi le moteur V3 ne le
    /// juge pas) ; puis chacune sur tous ses jugements, qui ne se comparent pas.
    /// </summary>
    private static void EnTout(StringBuilder t, Evaluation e, IReadOnlyList<Jugement> js)
    {
        var communs = js.Where(j => j.V2 is not null && j.V3 is not null).ToList();
        // Les MEMES couples (depot, controle) des deux cotes (relecture finale, objection 2) : jugés par les deux, et ni l'un ni l'autre « sans
        // objet » -- un « sans objet » du moteur V3 sort des DEUX lignes, pas de la sienne seule (2 617 contre 2 308 jugements en dca-1.8.0).
        var jugesParLesDeux = communs.Where(j => j.V2 != Rendu.NonJuge && j.V3 != Rendu.NonJuge).ToList();
        var memes = jugesParLesDeux.Where(j => !SansObjetV3(j)).ToList();
        var sansObjetExclus = jugesParLesDeux.Count - memes.Count;
        t.AppendLine("## En tout — sur les mêmes jugements");
        t.AppendLine();
        t.AppendLine("Un **jugement** = un contrôle sur un dépôt dont le greffier a tranché ce contrôle. **Accord** : l'analyse rend ce que le greffier a décidé. **Ne bloque pas à tort** : parmi les contrôles que le greffier a laissé passer, la part que l'analyse ne dit pas non conformes. **Défauts bloqués** : parmi les défauts que le greffier a relevés, la part que l'analyse dit non conformes. **Laissé passer à tort** : le greffier l'a réclamé, l'analyse le dit conforme. **Bloqué à tort** : le greffier l'a laissé passer, l'analyse le dit non conforme. **Non jugé** : l'analyse n'a pas ce contrôle, ou il n'a pas tourné (lecture IA fermée sans que le code ait rien tenté, pièces introuvables) ; il n'entre pas dans les taux. Une lecture **tentée par le code** qui ne conclut pas est un vrai « je ne sais pas » du moteur : elle compte. **Sans objet** (le moteur V3 n'a rien lu, le contrôle ne s'applique pas) : ni accord ni jugement, hors de tout taux et de tout compte de jugements — il s'affiche à côté (« et N sans objet, hors jugements »).");
        t.AppendLine();
        t.AppendLine($"Les deux analyses ne jugent pas les mêmes contrôles : leurs taux ne se comparent que sur les **mêmes jugements** — les mêmes couples (dépôt, contrôle) des deux côtés : les {N(e.V3Communs.Depots)} dépôts que toutes deux ont analysés, et seulement les contrôles que toutes deux y ont jugés (conforme, non conforme ou je ne sais pas). Un contrôle que le moteur V3 rend « sans objet » sort des **deux** lignes ({N(sansObjetExclus)} couples ici) : il n'est jugé ni d'un côté ni de l'autre. Les deux lignes portent donc le même nombre de jugements. « Dépôts » : ceux qui ont au moins un de ces jugements (un dépôt réclamé ne tranche que les contrôles visés par ses motifs).");
        t.AppendLine();
        t.AppendLine("| Analyse | Dépôts | Contrôles | Jugements | Accord | Ne bloque pas à tort | Défauts bloqués | Laissés passer à tort | Bloqués à tort | Je ne sais pas |");
        t.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        void Ligne(string nom, Func<Jugement, Rendu?> rendu)
        {
            var c = memes.Aggregate(Compte.Vide, (a, j) => a.Plus(j.Verite, rendu(j)!.Value));
            var (nb, df) = Taux(memes, rendu);
            t.AppendLine($"| {nom} | {N(memes.Select(j => j.Depot).Distinct().Count())} | {N(memes.Select(j => j.Controle).Distinct().Count())} | {N(c.Juges)} | {Garde.Accord(c)} | {nb} | {df} | {N(c.PassesRetenus)} | {N(c.BloquesATort)} | {N(c.NeSaitPas)} |");
        }
        Ligne("IA de RIG v2", j => j.V2);
        Ligne("Moteur V3", j => j.V3);
        t.AppendLine();
        var valides = memes.Count(j => j.Origine == "dépôt validé");
        var defauts = memes.Count(j => j.Verite == Verite.NonConforme);
        t.AppendLine($"Sur ces {N(memes.Count)} mêmes jugements, {N(valides)} ({Garde.Pourcent(memes.Count == 0 ? null : (double)valides / memes.Count)}) n'ont pour vérité que « dépôt validé, donc tout conforme » et {N(defauts)} seulement sont un défaut relevé par le greffier : l'accord mesure ici surtout « ne bloque pas à tort ». Ce que chaque analyse trouve des défauts se lit dans « Défauts trouvés », plus bas.");
        t.AppendLine();

        // A part : ce que l'une juge et l'autre non, sur les memes depots.
        var seuleV2 = communs.Where(j => j.V2 != Rendu.NonJuge && j.V3 == Rendu.NonJuge).ToList();
        var seuleV3 = communs.Where(j => j.V3 != Rendu.NonJuge && j.V2 == Rendu.NonJuge).ToList();
        if (seuleV2.Count + seuleV3.Count > 0)
        {
            t.AppendLine("### À part : ce que l'une juge et l'autre non (mêmes dépôts)");
            t.AppendLine();
            var causes = seuleV2.Select(j => (j.Controle, Cause: CauseNonJugeV3(j.Depot.V3!, j.Controle))).ToList();
            var dominante = causes.GroupBy(c => c.Controle).ToDictionary(g => g.Key, g => g.GroupBy(c => c.Cause).OrderByDescending(x => x.Count()).First().Key);
            var parCause = dominante.GroupBy(kv => kv.Value).OrderByDescending(g => causes.Count(c => c.Cause == g.Key)).ToList();
            t.AppendLine($"**Le moteur V3 ne fait pas {N(seuleV2.Count)} jugements de RIG v2, sur {N(dominante.Count)} contrôles** : "
                         + string.Join(" ; ", parCause.Select(g => $"{(g.Key == "lecture IA fermée" ? "contrôles de lecture, **lecture IA fermée**" : g.Key)} — {N(causes.Count(c => c.Cause == g.Key))} jugements, {N(g.Count())} contrôle(s) ({string.Join(", ", g.Select(kv => $"`{kv.Key}`").Order(StringComparer.Ordinal))})"))
                         + ". Ces jugements ne sont pas dans le tableau ci-dessus : le moteur V3 n'y est ni bon ni mauvais, il ne les fait pas.");
            t.AppendLine();
            var jamaisV2 = seuleV3.Select(j => j.Controle).Distinct().Where(c => !communs.Any(j => j.Controle == c && j.V2 != Rendu.NonJuge)).Order(StringComparer.Ordinal).ToList();
            t.AppendLine($"**L'IA de RIG v2 ne rend pas {N(seuleV3.Count(j => !SansObjetV3(j)))} jugements du moteur V3{Garde.HorsJugements(seuleV3.Count(SansObjetV3))}**, sur {N(seuleV3.Select(j => j.Controle).Distinct().Count())} contrôles — dont {N(jamaisV2.Count)} qu'elle ne rend sur aucun de ces dépôts ({string.Join(", ", jamaisV2.Select(c => $"`{c}`"))}) ; les autres, elle ne les rend que sur une partie des dépôts. Ils ne sont pas non plus dans le tableau ci-dessus (colonne de droite).");
            t.AppendLine();
            t.AppendLine("| Contrôle | id | Jugés par RIG v2 seule | Pourquoi le moteur V3 ne les juge pas | Jugés par le moteur V3 seul |");
            t.AppendLine("|---|---|---:|---|---:|");
            foreach (var id in e.Ordre)
            {
                var a = seuleV2.Count(j => j.Controle == id);
                var b = seuleV3.Count(j => j.Controle == id);
                if (a == 0) continue;
                var pourquoi = string.Join(" ; ", causes.Where(c => c.Controle == id).GroupBy(c => c.Cause).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} ×{N(g.Count())}"));
                t.AppendLine($"| {Cellule(e.Libelles.GetValueOrDefault(id, id))} | `{id}` | {N(a)} | {Cellule(pourquoi)} | {RendusV3(seuleV3.Where(j => j.Controle == id).ToList())} |");
            }
            t.AppendLine($"| **Total** (tous contrôles) | | **{N(seuleV2.Count)}** | | **{RendusV3(seuleV3)}** |");
            t.AppendLine();
        }

        t.AppendLine("### Chacune sur tous ses jugements — ne se comparent pas");
        t.AppendLine();
        t.AppendLine("Chaque ligne compte les contrôles que CETTE analyse juge : un taux plus haut d'une ligne à l'autre ne dit pas qu'une analyse est meilleure, seulement qu'elle juge d'autres contrôles. Ces totaux servent à suivre une même analyse d'une version à l'autre (garde de non-régression).");
        t.AppendLine();
        t.AppendLine("| Analyse | Dépôts | Jugements | Accord | Laissés passer à tort | Bloqués à tort | Je ne sais pas | Non jugés |");
        t.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|");
        void LigneTotal(string nom, Mesure m)
        {
            var c = m.Total;
            t.AppendLine($"| {nom} | {N(m.Depots)} | {N(c.Juges)} | {Garde.Accord(c)} | {N(c.PassesRetenus)} | {N(c.BloquesATort)} | {N(c.NeSaitPas)} | {N(c.NonJuges)} |");
        }
        LigneTotal("IA de RIG v2 — dépôts communs", e.V2Communs);
        LigneTotal("Moteur V3 — dépôts communs", e.V3Communs);
        LigneTotal("IA de RIG v2 — tous ses dépôts", e.V2Tous);
        LigneTotal("Moteur V3 — tous ses dépôts", e.V3Tous);
        t.AppendLine();
    }

    /// <summary>
    /// LES DEFAUTS TROUVES : sur les depots que le greffier a reclames ou refuses pour un defaut rattache a un controle, combien chaque
    /// analyse en bloque (un depot compte une fois : bloque au moins un controle vise, sinon « je ne sais pas » sur l'un, sinon en dit un
    /// conforme, sinon n'en juge aucun) -- a cote de son taux « ne bloque pas à tort » sur les memes depots.
    /// </summary>
    private static void DefautsTrouves(StringBuilder t, Evaluation e, IReadOnlyList<Jugement> js)
    {
        static bool Reclame(DossierMesure d) => d.Decision.Etat is "N" or "O";
        t.AppendLine("### Défauts trouvés");
        t.AppendLine();
        t.AppendLine("Le pendant de « ne bloque pas à tort » : sur les dépôts que le greffier a **réclamés ou refusés pour un défaut rattaché à un contrôle** (motif pris par la table des motifs), combien chaque analyse en bloque. Un dépôt compte une fois : **en bloque** si l'analyse dit non conforme au moins un contrôle visé par le greffier ; sinon **le signale** si elle rend « je ne sais pas » sur l'un d'eux ; sinon **le laisse passer** si elle en dit un conforme ; sinon **ne le juge pas**. « Ne bloque pas à tort » est pris sur les mêmes dépôts que la ligne, tous contrôles jugés. Un « sans objet » du moteur V3 n'est pas un jugement : il n'entre dans aucune colonne (un « sans objet » sur un défaut relevé est un défaut laissé passer : la garde sans marge le refuse, en tête du rapport).");
        t.AppendLine();
        t.AppendLine("| Analyse | Dépôts | Réclamés ou refusés | dont pour un défaut rattaché | En bloque au moins un | Le signale (je ne sais pas) | Le laisse passer | Ne le juge pas | Défauts bloqués (contrôle × dépôt) | Ne bloque pas à tort |");
        t.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        void Ligne(string nom, Func<DossierMesure, bool> dans, Func<Jugement, Rendu?> rendu, bool v3)
        {
            // Les « sans objet » du moteur V3 sortent de tous ses comptes (relecture finale, objection 4 : 1 314 entraient dans « ne bloque pas
            // à tort ») ; la ligne de RIG v2, qui n'en rend pas, garde tous ses jugements.
            var portee = js.Where(j => dans(j.Depot) && !(v3 && SansObjetV3(j))).ToList();
            var parDepot = portee.Where(j => Reclame(j.Depot) && j.Verite == Verite.NonConforme).GroupBy(j => j.Depot).ToList();
            int Classe(IEnumerable<Jugement> g)
            {
                var r = g.Select(rendu).ToList();
                return r.Contains(Rendu.Bloque) ? 0 : r.Contains(Rendu.NeSaitPas) ? 1 : r.Contains(Rendu.Passe) ? 2 : 3;
            }
            var classes = parDepot.Select(Classe).ToList();
            var defauts = parDepot.SelectMany(g => g).ToList();
            var (nb, _) = Taux(portee, rendu);
            var reclames = e.Depots.Count(d => dans(d) && Reclame(d));
            t.AppendLine($"| {nom} | {N(e.Depots.Count(dans))} | {N(reclames)} | {N(parDepot.Count)} | {N(classes.Count(c => c == 0))} | {N(classes.Count(c => c == 1))} | {N(classes.Count(c => c == 2))} | {N(classes.Count(c => c == 3))} | {Part(defauts.Count(j => rendu(j) == Rendu.Bloque), defauts.Count)} | {nb} |");
        }
        Ligne("IA de RIG v2 — ses dépôts", d => d.V2 is not null, j => j.V2, v3: false);
        Ligne("Moteur V3 — les mêmes dépôts", d => d is { V2: not null, V3: not null }, j => j.V3, v3: true);
        Ligne("Moteur V3 — tous ses dépôts", d => d.V3 is not null, j => j.V3, v3: true);
        t.AppendLine();
        var defautsValides = js.Where(j => j.Depot.Decision.Etat == "V" && j.Verite == Verite.NonConforme).ToList();
        var deuxJugent = defautsValides.Count(j => j.V2 is { } a && a != Rendu.NonJuge && j.V3 is { } b && b != Rendu.NonJuge);
        t.AppendLine($"Les dépôts validés après une réclamation ({N(defautsValides.Select(j => j.Depot).Distinct().Count())} parmi les dépôts mesurés, {N(defautsValides.Count)} défauts) n'entrent pas ici : le greffier a fini par les valider. Leurs défauts entrent dans « Défauts bloqués » du tableau de tête quand les deux analyses les jugent ({N(deuxJugent)} ici). Un défaut que le moteur V3 « ne juge pas » est un contrôle qu'il n'a pas ou qu'il ne lit pas porte IA fermée, ou un dépôt aux pièces introuvables ; le détail par motif est sous la synthèse par dépôt.");
        t.AppendLine();
    }

    /// <summary>Les controles de l'IA de RIG v2 ajoutes au moteur V3 depuis dca-1.2.0, ou ils etaient 13 sans equivalent, decides par le
    /// code : leur id, leur nom, la version qui les ajoute (dca-1.3.0 : lot 10 du plan-d1e0a60a ; dca-1.4.0 : lot 11) et ce que leur rapport
    /// dit de la source. Ceux qui restent absents sont dans correspondances.json (« absentsV3 »), avec leur raison.</summary>
    internal static readonly (string Id, string Nom, string Version, string Source)[] Ajouts =
    [
        ("verification_frais_dca", "Frais à régler", "dca-1.3.0",
         "relances et injonction de déposer de l'exercice (`rcs.Exercice` → `DILIGENCE_RCS` → `RELANCE_RCS`, `INSTANCE`), non facturées à l'arrivée du flux, contre le panier payé au guichet unique (JSON INPI, `annualAccount.carts`). **Le montant n'est pas dans la base** : RIG v2 le calcule au tarif du jour par sa facturation (l'article `RCSDCA1` est facturé 0 € et ses composants à part, `ARTICLE_UTILISE` de RIG_DEV) — le motif nomme les frais et leur date, le greffier en porte le montant."),
        ("verification_greffe", "Greffe compétent", "dca-1.3.0",
         "le dossier RCS du dépôt et le ressort du greffe de la base (`ref.InformationGreffe`) : son siège (`ETABLISSEMENT` SPM / HRM), sinon son établissement principal. Non conforme seulement sans aucun dossier ; un siège dans un autre ressort (inscription secondaire) reste « je ne sais pas » : RIG_DEV en a refusé 12 pour incompétence et validé 15 depuis 2025."),
        ("verification_date_piece", "Date de clôture imprimée", "dca-1.3.0",
         "le texte des pages classées bilan ou compte de résultat (couche texte ou reconnaissance de texte), lu par expressions régulières (« exercice clos le … », « du … au … », « bilan au … », « Exercice N … ») contre la clôture déposée ; une date lue par reconnaissance de texte, ou celle d'un autre exercice seule, rend « je ne sais pas »."),
        ("coherence_forme_juridique", "Forme juridique imprimée", "dca-1.4.0",
         "la mention « forme + au capital » liée à la société (sur la ligne de sa dénomination, ou en tête de la suivante : « X, SAS au capital de … ») contre `INSPM_FORME_JURIDIQUE_UTI` ; aucune mention : sans objet, comme RIG v2 (« si présente ») ; une autre forme : non conforme sans motif (à revoir), « je ne sais pas » si elle est lue par reconnaissance de texte."),
        ("coherence_type_entreprise", "Catégorie nommée par la déclaration", "dca-1.4.0",
         "la catégorie que nomme la déclaration de confidentialité (micro-entreprise, petite ou moyenne entreprise) contre le niveau demandé — la définition de RIG v2 relue dans ses réponses (« Le corps du document mentionne explicitement « microentreprises » et le niveau de confidentialité de référence est NC 1 »). La taille calculée sur les chiffres est `taille_entreprise` : le JSON INPI ne porte que le nombre de salariés (`InpiDca.Json.cs:40`)."),
        ("presence_articles_legaux", "Article L.232-25 cité", "dca-1.4.0",
         "« 232-25 » dans le texte de la déclaration de confidentialité ; non lu avec le corps de la déclaration lisible en couche texte : non conforme sans motif ; texte partiel ou reconnaissance de texte : « je ne sais pas ». `presence_texte_legal` de RIG v2 (déclaration du compte de résultat) y mène."),
        ("presence_donnees_chiffrees_compte_resultat", "Compte de résultat hors des pièces publiées", "dca-1.4.0",
         "aux niveaux 1, 2 et 4, une page titrée « compte de résultat » avec au moins quatre postes chiffrés dans une pièce publiée (la déclaration ; aux niveaux 2 et 4, le bilan ou l'annexe que leur code INPI annonce sans compte de résultat : PJ_102, 104, 154, 233, 234) : non conforme, motif « retirer le compte de résultat » (règle de motif ajoutée en `motifs-2`)."),
        ("verification_identite_signataire", "Signataire de la déclaration (lecture IA)", "dca-1.4.0",
         "question fermée de lecture (`QuestionsDca.cs`) : le nom du signataire de la déclaration de confidentialité, cité, que le code compare aux dirigeants inscrits. **Porte de lecture IA fermée** : non jugé tant que le service n'est pas choisi."),
    ];

    /// <summary>Le nombre de controles de l'IA de RIG v2 sans equivalent dans le moteur V3 en dca-1.2.0 (mesure du lot 9, fiabilite.md) : le
    /// point de depart que comptent « Les contrôles ajoutés » et « Les contrôles de RIG v2 que le moteur V3 ne fait pas ».</summary>
    internal const int AbsentsDca120 = 13;

    /// <summary>
    /// LES CONTROLES AJOUTES DEPUIS dca-1.2.0, un par un : ce que rend le moteur V3, ses jugements (verite connue), son accord avec le greffier,
    /// ses blocages a tort ; sur les MEMES depots (ceux que les deux analyses jugent pour ce controle), l'accord de RIG v2 ; et, pour les frais,
    /// combien des depots reclames ou refuses pour des frais le moteur V3 repere (non conforme ou je ne sais pas).
    /// </summary>
    private static void ControlesAjoutes(StringBuilder t, Evaluation e, IReadOnlyList<Jugement> js)
    {
        var ajouts = Ajouts.Where(a => AnalyseV3.Catalogue.Any(c => c.Id == a.Id)).ToList();
        if (ajouts.Count == 0) return;
        bool Accord(Jugement j, Rendu? r) => (r == Rendu.Passe && j.Verite == Verite.Conforme) || (r == Rendu.Bloque && j.Verite == Verite.NonConforme);
        t.AppendLine($"## Les contrôles de RIG v2 ajoutés au moteur V3 depuis `dca-1.2.0` : {string.Join(", ", ajouts.Select(a => $"{a.Nom.ToLowerInvariant()} ({a.Version})"))}");
        t.AppendLine();
        t.AppendLine($"{N(ajouts.Count)} des {N(AbsentsDca120)} contrôles de l'IA de RIG v2 que le moteur V3 n'avait pas en `dca-1.2.0` : décidés par le code, sans IA, sauf la question fermée de lecture marquée « lecture IA » (non jugée tant que la porte est fermée). **Rendus** : ce que le moteur V3 dit sur tous les dépôts qu'il a analysés. **Jugements** : ceux dont le greffier a tranché le contrôle (référence en bas de page). **Mêmes dépôts** : les jugements que les DEUX analyses rendent (conforme, non conforme ou je ne sais pas) — seul endroit où l'accord de RIG v2 et celui du moteur V3 se comparent. Ceux qui restent absents, et pourquoi : « Les contrôles de RIG v2 que le moteur V3 ne fait pas », plus bas.");
        t.AppendLine();
        t.AppendLine("| Contrôle | Ajouté en | Rendus par le moteur V3 | Jugements V3 | Accord avec le greffier | Bloqués à tort | Laissés passer à tort | Je ne sais pas | Mêmes dépôts | Accord V3 | Accord RIG v2 | RIG v2 : bloqués à tort |");
        t.AppendLine("|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var (id, nom, version, _) in ajouts)
        {
            var rendus = e.Depots.Where(d => d.V3 is not null).Select(d => d.V3!.Resultats.FirstOrDefault(r => r.Id == id)).OfType<ResultatControle>().ToList();
            var parVerdict = string.Join(" · ", new[] { (Verdict.Conforme, "conforme"), (Verdict.NonConforme, "non conforme"), (Verdict.JeNeSaisPas, "je ne sais pas"), (Verdict.SansObjet, "sans objet") }
                .Select(v => (Nom: v.Item2, n: rendus.Count(r => r.Verdict == v.Item1 && AnalyseV3.Rendre(r) != Rendu.NonJuge))).Where(x => x.n > 0).Select(x => $"{x.Nom} {N(x.n)}"));
            var nonJoues = string.Join(" · ", rendus.Where(r => AnalyseV3.Rendre(r) == Rendu.NonJuge)
                .GroupBy(r => AnalyseV3.LectureIaFermee(r) ? "lecture IA fermée" : "pièces introuvables")
                .Select(g => $"non joué {N(g.Count())} ({g.Key})"));
            var c = e.V3Tous.ParControle.GetValueOrDefault(id, Compte.Vide);
            var memesTous = js.Where(j => j.Controle == id && j.V3 is { } a && a != Rendu.NonJuge && j.V2 is { } b && b != Rendu.NonJuge).ToList();
            var memes = memesTous.Where(j => !SansObjetV3(j)).ToList();
            var memesSo = memesTous.Count - memes.Count;
            string Taux(int n, int sur) => sur == 0 ? "—" : $"{Garde.Pourcent((double)n / sur)} ({N(n)}/{N(sur)})";
            t.AppendLine($"| {nom} `{id}` | `{version}` | {(parVerdict.Length == 0 ? "—" : parVerdict)}{(nonJoues.Length > 0 ? $" · {nonJoues}" : "")} | {N(c.Juges)}{Garde.HorsTaux(c)} | {(c.TauxAccord is null && c.Juges + c.SansObjet > 0 ? Garde.Accord(c) : Taux(c.AccordsRetenus, c.Juges))} | {N(c.BloquesATort)} | {N(c.PassesRetenus)} | {N(c.NeSaitPas)} | {N(memes.Count)}{Garde.HorsJugements(memesSo)} | {Taux(memes.Count(j => Accord(j, j.V3)), memes.Count)} | {Taux(memes.Count(j => Accord(j, j.V2)), memes.Count)} | {N(memes.Count(j => j.V2 == Rendu.Bloque && j.Verite == Verite.Conforme))} |");
        }
        t.AppendLine();
        foreach (var (id, nom, _, source) in ajouts)
        {
            t.AppendLine($"- **{nom}** (`{id}`) — source : {source}");
            var doutes = e.Depots.Where(d => d.V3 is not null).Select(d => d.V3!.Resultats.FirstOrDefault(r => r.Id == id))
                .OfType<ResultatControle>().Where(r => AnalyseV3.Rendre(r) == Rendu.NeSaitPas).GroupBy(r => Generique(r.Raison)).OrderByDescending(g => g.Count()).Take(4).ToList();
            if (doutes.Count > 0)
                t.AppendLine($"  « Je ne sais pas » : {string.Join(" ; ", doutes.Select(g => $"{Cellule(g.Key)} ×{N(g.Count())}"))}.");
        }
        t.AppendLine();

        // Les depots reclames ou refuses pour des frais : ce que le moteur V3 en repere.
        const string Frais = "verification_frais_dca";
        if (!ajouts.Any(a => a.Id == Frais)) return;
        bool PourFrais(DossierMesure d) => d.Decision.Motifs.Any(m => e.ParMotif.TryGetValue(m, out var r) && r.Controles.Contains(Frais));
        string Rendu3(DossierMesure d) => d.V3!.Resultats.FirstOrDefault(r => r.Id == Frais) is not { } r ? "contrôle absent"
            : AnalyseV3.Rendre(r) switch { Rendu.Bloque => "non conforme (frais réclamés)", Rendu.NeSaitPas => "je ne sais pas (signalé)", Rendu.Passe => "laissé passer", _ => "non joué" };
        foreach (var (titre, depots) in new[]
                 {
                     ("réclamés ou refusés pour des frais", e.Depots.Where(d => d.V3 is not null && d.Decision.Etat is "N" or "O" && PourFrais(d)).ToList()),
                     ("validés après une réclamation de frais", e.Depots.Where(d => d.V3 is not null && d.Decision.Etat == "V" && PourFrais(d)).ToList()),
                 })
        {
            if (depots.Count == 0) { t.AppendLine($"**Dépôts {titre}** (parmi ceux qu'a analysés le moteur V3) : aucun."); t.AppendLine(); continue; }
            var reperes = depots.Count(d => Rendu3(d) is "non conforme (frais réclamés)" or "je ne sais pas (signalé)");
            t.AppendLine($"**Dépôts {titre}** (parmi ceux qu'a analysés le moteur V3) : {N(depots.Count)} — **repérés par le moteur V3 : {N(reperes)}** ("
                         + string.Join(" ; ", depots.GroupBy(Rendu3).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} ×{N(g.Count())}"))
                         + $") ; flux : {string.Join(", ", depots.Select(d => d.Decision.IdFlux).Order())}.");
            t.AppendLine();
            t.AppendLine("| Flux | Décision | Motif du greffier | Moteur V3 | Ce qu'il dit |");
            t.AppendLine("|---:|---|---|---|---|");
            foreach (var d in depots.OrderBy(d => d.Decision.IdFlux))
            {
                var r = d.V3!.Resultats.FirstOrDefault(x => x.Id == Frais);
                var motif = d.Decision.Motifs.FirstOrDefault(m => e.ParMotif.TryGetValue(m, out var a) && a.Controles.Contains(Frais));
                t.AppendLine($"| {d.Decision.IdFlux} | {d.Decision.EtatLisible} | {Cellule(Texte.Court(motif?.Texte ?? "", 90))} | {Rendu3(d)} | {Cellule(Texte.Court(r?.Verdict == Verdict.NonConforme ? r.Preuve?.Attendu ?? r.Raison : r?.Raison ?? "", 160))} |");
            }
            t.AppendLine();
        }
    }

    /// <summary>
    /// LES CONTROLES DE RIG v2 QUE LE MOTEUR V3 NE FAIT PAS : chaque id rendu par l'IA de RIG v2 (alias compris) qui n'est pas dans le
    /// catalogue du moteur V3, ce que RIG v2 en rend (resultats bruts, sur toutes ses pieces), CE QU'IL VERIFIE -- ses explications et ses
    /// valeurs attendue / trouvee les plus frequentes, seule definition lisible : le code du service IA n'est pas dans RigApplication -- et la
    /// raison de l'absence (correspondances.json, « absentsV3 » : lecture IA, ou decision par le code non sure). Un absent sans raison est
    /// nomme « raison non donnée ».
    /// </summary>
    internal static void AbsentsDuMoteur(StringBuilder t, Evaluation e, Correspondances table, IReadOnlyList<ReponseV2>? toutes = null)
    {
        var catalogue = AnalyseV3.Catalogue.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        // TOUTES les reponses de RIG v2 en base quand la mesure les a lues (tranchees ou non), sinon celles des depots mesures.
        var reponses = toutes ?? [.. e.Depots.Where(d => d.V2 is not null).Select(d => new ReponseV2(d.Decision.IdFlux, true, d.V2!))];
        var tranches = reponses.Where(r => r.Tranche).Select(r => r.Flux).ToHashSet();
        var constats = reponses.Where(r => r.Analyse.Constats is not null)
            .SelectMany(r => r.Analyse.Constats!.Where(kv => !catalogue.Contains(kv.Key)).SelectMany(kv => kv.Value.Select(c => (IdFlux: r.Flux, Id: kv.Key, Constat: c))))
            .ToList();
        var absents = constats.Select(c => c.Id).Distinct().Union(table.AbsentsV3.Select(a => a.Id).Where(id => !catalogue.Contains(id)))
            .Order(StringComparer.Ordinal).ToList();
        var ajoutes = Ajouts.Where(a => catalogue.Contains(a.Id)).ToList();
        var lecture = QuestionsDca.Controles.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var parCode = ajoutes.Where(a => !lecture.Contains(a.Id)).ToList();
        var parLecture = ajoutes.Where(a => lecture.Contains(a.Id)).ToList();
        var memes = table.AliasV2.Where(kv => kv.Key != kv.Value && ajoutes.Any(a => a.Id == kv.Value) && !catalogue.Contains(kv.Key)).ToList();
        t.AppendLine("## Les contrôles de RIG v2 que le moteur V3 ne fait pas");
        t.AppendLine();
        var parVersion = string.Join(", ", parCode.GroupBy(a => a.Version).Select(g => $"{N(g.Count())} en `{g.Key}` ({string.Join(", ", g.Select(a => $"`{a.Id}`"))})"));
        var compte = ajoutes.Count + memes.Count + absents.Count;
        // Les absents relevés SEULEMENT sur des dépôts pas encore traités n'étaient pas dans les 13 de dca-1.2.0 (mesurés sur les dépôts tranchés).
        var horsMesure = absents.Where(id => constats.Any(c => c.Id == id) && !constats.Any(c => c.Id == id && tranches.Contains(c.IdFlux))).ToList();
        t.AppendLine($"En `dca-1.2.0`, **{N(AbsentsDca120)} contrôles** de l'IA de RIG v2 n'avaient pas d'équivalent dans le moteur V3. Depuis, **décidés par le code** : {(parCode.Count == 0 ? "aucun" : parVersion)}"
                     + (parLecture.Count == 0 ? "" : $" ; **question fermée de lecture IA** (non jugée tant que la porte est fermée) : {string.Join(", ", parLecture.Select(a => $"`{a.Id}` ({a.Version})"))}")
                     + (memes.Count == 0 ? "" : $" ; **même contrôle qu'un ajouté** : {string.Join(", ", memes.Select(kv => $"`{kv.Key}` → `{kv.Value}`"))}")
                     + $". **{N(absents.Count)} restent absents** en `{MoteurAnalyse.Version}`"
                     + (horsMesure.Count > 0 ? $" (dont {N(horsMesure.Count)} relevé(s) seulement dans des réponses de dépôts pas encore traités, donc **non mesurable : aucun dépôt tranché** : {string.Join(", ", horsMesure.Select(id => $"`{id}`"))})" : "")
                     + (compte == AbsentsDca120 + horsMesure.Count ? "" : $" (**le compte ne tombe pas juste** : {N(compte)} au lieu de {N(AbsentsDca120 + horsMesure.Count)})") + " : "
                     + string.Join(" ; ", absents.GroupBy(id => table.AbsentsV3.FirstOrDefault(a => a.Id == id)?.Cause ?? "raison non donnée")
                                                 .Select(g => $"{(g.Key == "lecture IA" ? "**lecture IA requise**" : g.Key == "code non sûr" ? "**décision par le code non sûre**" : $"**{g.Key}**")} — {N(g.Count())} ({string.Join(", ", g.Select(id => $"`{id}`"))})"))
                     + ". « Lecture IA requise » : il faut comprendre le contenu d'une page, ce que la porte de lecture IA (fermée, aucune pièce envoyée) fera par une question fermée. « Décision par le code non sûre » : le code pourrait le tenter, mais il bloquerait à tort ou ne trancherait presque jamais (la colonne dit pourquoi).");
        t.AppendLine();
        t.AppendLine("Ce que RIG v2 vérifie est lu dans ses propres réponses (`DMTDCA_JSON_IA` : `libelle`, `explication`, `valeurAttendue`, `valeurTrouvee`) : le code de son service IA n'est pas dans RigApplication (`IADca.cs` n'en garde que les noms). **Rendus** : chaque pièce où RIG v2 rend ce contrôle (un dépôt peut en compter plusieurs).");
        t.AppendLine();
        t.AppendLine("| Contrôle (libellé RIG v2) | id | Rendus par RIG v2 | Ce que RIG v2 vérifie (explication la plus fréquente) | Pourquoi le moteur V3 ne le fait pas |");
        t.AppendLine("|---|---|---|---|---|");
        foreach (var id in absents)
        {
            var liste = constats.Where(c => c.Id == id).ToList();
            var libelle = liste.Select(c => c.Constat.Libelle).OfType<string>().GroupBy(l => l).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault()
                          ?? e.Libelles.GetValueOrDefault(id, id);
            var deposes = liste.Select(c => c.IdFlux).Distinct().ToList();
            var rendus = liste.Count == 0 ? "aucun dans cette mesure"
                : $"{N(liste.Count)} sur {N(deposes.Count)} dépôts : "
                  + string.Join(", ", liste.GroupBy(c => c.Constat.Resultat.Length == 0 ? "(vide)" : c.Constat.Resultat).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} ×{N(g.Count())}"))
                  + (deposes.Count(tranches.Contains) == 0 ? " — **non mesurable : aucun dépôt tranché**" : $" — dont {N(deposes.Count(tranches.Contains))} tranché(s)");
            var explication = liste.Select(c => c.Constat.Explication).OfType<string>().GroupBy(Generique).OrderByDescending(g => g.Count()).FirstOrDefault();
            var absent = table.AbsentsV3.FirstOrDefault(a => a.Id == id);
            t.AppendLine($"| {Cellule(libelle)} | `{id}` | {rendus} | {(explication is null ? "—" : Cellule(Texte.Court(explication.First(), 220)) + $" (×{N(explication.Count())})")} | "
                         + $"{(absent is null ? "**raison non donnée**" : $"**{absent.Cause}** : {Cellule(absent.Pourquoi)}")} |");
        }
        t.AppendLine();
        foreach (var id in absents)
        {
            var liste = constats.Where(c => c.Id == id).ToList();
            if (liste.Count == 0) continue;
            t.AppendLine($"- `{id}` — ce que RIG v2 a écrit (les formes les plus fréquentes, chiffres masqués pour les regrouper ; un exemple chacune) :");
            foreach (var g in liste.GroupBy(c => (c.Constat.Resultat, Generique(c.Constat.Explication ?? "") , Generique(c.Constat.Attendue ?? ""), Generique(c.Constat.Trouvee ?? "")))
                                   .OrderByDescending(g => g.Count()).Take(4))
            {
                var x = g.First();
                t.AppendLine($"  - {x.Constat.Resultat} ×{N(g.Count())} (flux {x.IdFlux}{(x.Constat.Piece is { } pj ? $", {pj}" : "")}) : « {Cellule(Texte.Court(x.Constat.Explication ?? "(sans explication)", 300))} »"
                             + $" — attendu « {Cellule(Texte.Court(x.Constat.Attendue ?? "", 120))} », trouvé « {Cellule(Texte.Court(x.Constat.Trouvee ?? "", 120))} »");
            }
        }
        t.AppendLine();
    }

    /// <summary>
    /// POURQUOI LE MOTEUR V3 NE REND NI « PRET A VALIDER » NI « A RECLAMER » (calcule sur la mesure, pas ecrit a la main). La synthese
    /// (MoteurAnalyse.Synthetiser) rend « à revoir » des qu'un controle rend « Je ne sais pas » ou un Non conforme sans motif, « à réclamer »
    /// seulement pour un Non conforme qui porte un motif ; une analyse impossible n'a pas de synthese. Le banc compte : les depots « à revoir »
    /// dont les seuls « je ne sais pas » sont des controles de lecture (porte IA fermee), ceux qui ont aussi un doute d'une regle ou d'une
    /// piece, les impossibles par raison, et, pour les depots reclames ou refuses, ce que rend le moteur sur chaque motif du greffier.
    /// </summary>
    private static void PourquoiSyntheseV3(StringBuilder t, Evaluation e, Correspondances table)
    {
        var v3 = e.Depots.Where(d => d.V3 is not null).ToList();
        if (v3.Count == 0) return;
        static bool Lecture(ResultatControle r) => r.Verdict == Verdict.JeNeSaisPas && (r.Raison ?? "").Contains(MoteurAnalyse.IaNonBranchee, StringComparison.Ordinal);
        static bool Doute(ResultatControle r) => r.Verdict == Verdict.JeNeSaisPas && !Lecture(r);
        static bool SansMotif(ResultatControle r) => r.Verdict == Verdict.NonConforme && string.IsNullOrWhiteSpace(r.MotifReclamation);
        string S(DossierMesure d) => AnalyseV3.Synthese(d.V3!);
        var revoir = v3.Where(d => S(d) == "à revoir").ToList();
        var impossibles = v3.Where(d => S(d) == "impossible").ToList();
        var prets = v3.Count(d => S(d) == "prêt à valider");
        var aReclamer = v3.Count(d => S(d) == "à réclamer");

        t.AppendLine($"### Pourquoi le moteur V3 rend {N(prets)} « prêt à valider » et {N(aReclamer)} « à réclamer » (calculé par le banc)");
        t.AppendLine();
        t.AppendLine("La synthèse du moteur (`MoteurAnalyse.Synthetiser`) rend **« à revoir » dès qu'un seul contrôle rend « je ne sais pas »** (ou un non conforme sans motif de réclamation), **« à réclamer » seulement pour un non conforme qui porte un motif**, et rien pour une analyse impossible.");
        t.AppendLine();

        // « A revoir » : les doutes de lecture seuls, ou un doute d'une regle ou d'une piece.
        var seulsLecture = revoir.Where(d => !d.V3!.Resultats.Any(r => Doute(r) || SansMotif(r))).ToList();
        var avecDoute = revoir.Where(d => d.V3!.Resultats.Any(Doute)).ToList();
        var sansMotif = revoir.Where(d => !d.V3!.Resultats.Any(Doute) && d.V3!.Resultats.Any(SansMotif)).ToList();
        var lectures = revoir.Select(d => d.V3!.Resultats.Count(Lecture)).Order().ToList();
        var idsLecture = revoir.SelectMany(d => d.V3!.Resultats.Where(Lecture).Select(r => r.Id)).Distinct().Order(StringComparer.Ordinal).ToList();
        t.AppendLine($"**« À revoir » : {N(revoir.Count)} dépôts.** La porte de lecture IA est fermée (aucune pièce n'est envoyée) : les contrôles de lecture rendent « je ne sais pas, lecture IA non branchée » — "
                     + (lectures.Count == 0 ? "aucun ici." : $"de {N(lectures[0])} à {N(lectures[^1])} par dépôt (médiane {N(lectures[lectures.Count / 2])}), parmi {N(idsLecture.Count)} contrôles ({string.Join(", ", idsLecture.Select(i => $"`{i}`"))})."));
        t.AppendLine();
        t.AppendLine($"- **{N(seulsLecture.Count)}** n'ont pour « je ne sais pas » que ces contrôles de lecture : ils seraient « prêts à valider » si la lecture des pièces confirmait chacun d'eux ({N(seulsLecture.Count(d => d.Decision.Etat == "V"))} ont été validés par le greffier).");
        t.AppendLine($"- **{N(avecDoute.Count)}** ont aussi un autre « je ne sais pas » (règle sur la base, pièce illisible ou mal classée, lecture sans réponse) ; contrôles en cause (dépôts) : "
                     + (avecDoute.Count == 0 ? "aucun." : string.Join(", ", avecDoute.SelectMany(d => d.V3!.Resultats.Where(Doute).Select(r => r.Id).Distinct())
                                                       .GroupBy(i => i).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => $"`{g.Key}` {N(g.Count())}")) + "."));
        t.AppendLine($"- **{N(sansMotif.Count)}** n'ont, hors lecture, qu'un non conforme sans motif de réclamation (à revoir par le greffier).");
        t.AppendLine();

        // Impossibles : par raison.
        if (impossibles.Count > 0)
        {
            t.AppendLine($"**« Impossible » : {N(impossibles.Count)} dépôts**, sans synthèse : "
                         + string.Join(" ; ", impossibles.GroupBy(d => Generique(d.V3!.Raison ?? "")).OrderByDescending(g => g.Count()).Select(g => $"{Cellule(g.Key)} ×{N(g.Count())}"))
                         + $". Leurs contrôles sur la base restent rendus (« étage 1 seul ») ; ceux qui lisent une pièce ne sont pas jugés. Dont réclamés ou refusés par le greffier : {N(impossibles.Count(d => d.Decision.Etat is "N" or "O"))}.");
            t.AppendLine();
        }

        // Les depots reclames ou refuses : chaque motif du greffier, et ce que rend le moteur V3 sur les controles qu'il vise.
        var reclames = v3.Where(d => d.Decision.Etat is "N" or "O").ToList();
        if (reclames.Count == 0) return;
        t.AppendLine($"**« À réclamer » : il faudrait un non conforme avec motif.** Sur les {N(reclames.Count)} dépôts réclamés ou refusés par le greffier ({N(reclames.Count(d => S(d) == "impossible"))} « impossible », {N(reclames.Count(d => S(d) == "à revoir"))} « à revoir », {N(reclames.Count(d => S(d) == "à réclamer"))} « à réclamer »), voici chaque motif du greffier et ce que le moteur V3 rend sur les contrôles qu'il vise :");
        t.AppendLine();
        t.AppendLine("| Motif du greffier (règle de la table) | Dépôts | Contrôles visés | Ce que rend le moteur V3 |");
        t.AppendLine("|---|---:|---|---|");
        string Rendu3(DossierMesure d, string id)
        {
            if (d.V3!.Resultats.FirstOrDefault(r => r.Id == id) is not { } r) return "contrôle absent du moteur V3";
            return AnalyseV3.Rendre(r) switch
            {
                Rendu.Bloque => string.IsNullOrWhiteSpace(r.MotifReclamation) ? "non conforme, sans motif" : "non conforme avec motif",
                Rendu.Passe => "laissé passer",
                Rendu.NeSaitPas => "je ne sais pas",
                _ => CauseNonJugeV3(d.V3, id),
            };
        }
        IEnumerable<(DossierMesure Depot, string Regle, IReadOnlyList<string> Controles)> Regles(DossierMesure d, Motif m)
        {
            var r = e.ParMotif.TryGetValue(m, out var deja) ? deja : table.Rattacher(m);
            if (r.NonRattache) return [(d, "(motif non rattaché par la table)", [])];
            return r.Regles.Select(g => (d, g.Nom, g.Controles));
        }
        var lignes = reclames.SelectMany(d => d.Decision.Motifs.SelectMany(m => Regles(d, m)))
            .GroupBy(x => x.Regle).OrderByDescending(g => g.Select(x => x.Depot).Distinct().Count()).ThenBy(g => g.Key, StringComparer.Ordinal);
        foreach (var g in lignes)
        {
            var depots = g.Select(x => x.Depot).Distinct().ToList();
            var controles = g.SelectMany(x => x.Controles).Distinct().ToList();
            var rendus = depots.SelectMany(d => controles.Select(c => Rendu3(d, c))).GroupBy(s => s).OrderByDescending(x => x.Count()).Select(x => $"{x.Key} ×{N(x.Count())}");
            t.AppendLine($"| {Cellule(g.Key)} | {N(depots.Count)} | {(controles.Count == 0 ? "aucun" : string.Join(", ", controles.Select(c => $"`{c}`")))} | {(controles.Count == 0 ? "rien à juger" : Cellule(string.Join(" ; ", rendus)))} |");
        }
        t.AppendLine();
        var vus = reclames.Count(d => d.V3!.Resultats.Any(r => r.Verdict == Verdict.NonConforme && !string.IsNullOrWhiteSpace(r.MotifReclamation)));
        t.AppendLine($"Le moteur V3 dit non conforme, avec un motif, au moins un contrôle de {N(vus)} de ces {N(reclames.Count)} dépôts ; un tel dépôt n'est « à réclamer » que si l'analyse est finie (pièces lues).");
        t.AppendLine();
    }

    internal static string Generique(string raison)
    {
        // Les parentheses imbriquees se masquent de l'interieur vers l'exterieur : la marque provisoire n'en contient pas.
        var s = Regex.Replace(raison, "«[^»]*»", "« … »");
        for (var i = 0; i < 4; i++) s = Regex.Replace(s, @"\([^()]*\)", "\u2039…\u203a");
        s = s.Replace("\u2039…\u203a", "(…)", StringComparison.Ordinal);
        s = Regex.Replace(s, @"\d+", "#");
        return Texte.Court(s, 160);
    }

    private static void TableauControles(StringBuilder t, Evaluation e, string titre, Mesure v2, Mesure v3)
    {
        t.AppendLine(titre);
        t.AppendLine();
        t.AppendLine("Chaque case : accord = accords / jugements (conforme, non conforme, je ne sais pas — « sans objet » n'est pas un jugement : il s'affiche à côté) ; **P** = laissés passer à tort ; **B** = bloqués à tort ; **?** = je ne sais pas ; **NJ** = non jugés.");
        t.AppendLine();
        t.AppendLine("| Contrôle | id | Vérité connue (v2 / V3) | RIG v2 : accord | P | B | ? | NJ | V3 : accord | P | B | ? | NJ |");
        t.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var id in e.Ordre)
        {
            var a = v2.ParControle.GetValueOrDefault(id, Compte.Vide);
            var b = v3.ParControle.GetValueOrDefault(id, Compte.Vide);
            if (a.Verites == 0 && b.Verites == 0) continue;
            string Accord(Compte c) => c.Juges + c.SansObjet == 0 ? "—" : Garde.Fraction(c);
            string Q(Compte c, int n) => c.Juges == 0 ? "—" : N(n);
            t.AppendLine($"| {Cellule(e.Libelles.GetValueOrDefault(id, id))} | `{id}` | {N(a.Verites)} / {N(b.Verites)} | {Accord(a)} | {Q(a, a.PassesRetenus)} | {Q(a, a.BloquesATort)} | {Q(a, a.NeSaitPas)} | {N(a.NonJuges)} | {Accord(b)} | {Q(b, b.PassesRetenus)} | {Q(b, b.BloquesATort)} | {Q(b, b.NeSaitPas)} | {N(b.NonJuges)} |");
        }
        t.AppendLine();
    }
}
