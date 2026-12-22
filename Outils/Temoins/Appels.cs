using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using RigV3.Contrats.EcransGeneres;
using RigV3.Serveur;
using RigV3.Serveur.Socle.EcransGeneres;

namespace RigV3.Temoins;

/// <summary>Un appel au serveur. <paramref name="Modele"/> : la route telle que le serveur la publie (« GET /ecrans-main/{greffe}/bodacc ») ;
/// <paramref name="Route"/> : le nom montre et inscrit (la procedure d'un ecran genere y est ecrite) ; <paramref name="Cle"/> : ce que
/// l'appel demande (« numero=2022B00004 »).</summary>
public sealed record Appel(string Modele, string Route, string Cle, string Adresse, string? Corps)
{
    public string Verbe => Modele[..Modele.IndexOf(' ', StringComparison.Ordinal)];
}

/// <summary>Une route du serveur et ce que les temoins en font : <paramref name="Raison"/> dit pourquoi elle n'est pas appelee, null si elle l'est.</summary>
public sealed record RouteDuServeur(string Modele, bool Lecture, string? Raison);

/// <summary>
/// cles.json : l'echantillon (familles de cles, chacune avec sa raison), ce que le code du serveur ne dit pas (les cles d'un parametre, le corps
/// d'une recherche POST), et les routes ecartees avec leur raison. Les routes, elles, viennent du serveur.
/// </summary>
public sealed record Cles
{
    public sealed record Cle(string Valeur, string Pourquoi);
    public sealed record AppelPost(string Cle, JsonElement Corps);
    public sealed record CritereCherche(string Libelle, string[] Valeurs);
    public sealed record Regle(string Route, string Champ, string Raison);

    public Dictionary<string, Cle[]> Familles { get; init; } = [];
    /// <summary>Route GET -> ses appels : « numero={dossier} », « critere=siren&amp;valeur={siren} ». Une route absente d'ici, sans autre
    /// parametre que le greffe, est appelee telle quelle.</summary>
    public Dictionary<string, string[]> Parametres { get; init; } = [];
    /// <summary>Les POST qui LISENT (une recherche passee en corps). Tout autre POST, PUT ou DELETE est une ecriture : jamais appele.</summary>
    public Dictionary<string, AppelPost[]> Recherches { get; init; } = [];
    /// <summary>Les routes qui ECRIVENT, jamais appelees. Le code ne dit pas si un POST lit ou ecrit : une route qui n'est ni ici, ni dans
    /// <see cref="Recherches"/>, ni ecartee est comptee comme une lecture NON COUVERTE, jusqu'a ce que quelqu'un la classe.</summary>
    public string[] Ecritures { get; init; } = [];
    /// <summary>Les lectures non appelees, avec la raison ecrite.</summary>
    public Dictionary<string, string> Ecartees { get; init; } = [];
    /// <summary>Procedure -> ses recherches, chacune un jeu de criteres (libelle -> valeur) : un ecran qui ne liste rien sans une date d'audience ou
    /// un exercice. Sans elles sa reponse est vide, et une reponse vide ne prouve presque rien (Couverture.cs les compte a part).</summary>
    public Dictionary<string, Dictionary<string, string>[]> Ecrans { get; init; } = [];
    /// <summary>Les valeurs essayees pour un critere de recherche d'un ecran genere, par motif de son libelle (le premier qui repond).</summary>
    public CritereCherche[] Criteres { get; init; } = [];
    /// <summary>Les champs non comparables, mesures et ecrits (Normalisation.cs).</summary>
    public Regle[] Neutralises { get; init; } = [];
    /// <summary>Les listes que le serveur rend sans ordre garanti : comparees sans leur ordre.</summary>
    public Regle[] OrdreLibre { get; init; } = [];

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow };

    public static Cles Lire(string? chemin = null)
        => JsonSerializer.Deserialize<Cles>(File.ReadAllText(chemin ?? Path.Combine(AppContext.BaseDirectory, "cles.json")), Options)!;

    private static readonly Regex Famille = new(@"\{([a-zA-Z]+)(:([0-9]+))?\}", RegexOptions.CultureInvariant);

    /// <summary><paramref name="modele"/> avec chaque « {famille} » remplacee par chacune de ses cles (« {famille:3} » : les trois premieres).</summary>
    public IEnumerable<string> Developper(string modele)
    {
        var m = Famille.Match(modele);
        if (!m.Success) return [modele];
        if (!Familles.TryGetValue(m.Groups[1].Value, out var cles)) throw new ErreurTemoins($"cles.json : la famille « {m.Groups[1].Value} » n'existe pas ({modele}).");
        return cles.Take(m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : int.MaxValue).SelectMany(c => Developper(modele.Replace(m.Value, c.Valeur, StringComparison.Ordinal)));
    }

    /// <summary>Les appels d'une recherche POST : son corps et sa cle developpes ENSEMBLE (« "#{famille}" » y devient un nombre).</summary>
    public IEnumerable<(string Cle, string Corps)> Developper(AppelPost a)
    {
        const char coupe = '\u0001';
        return Developper(a.Cle + coupe + a.Corps.GetRawText())
            .Select(t => t.Split(coupe)).Select(t => (t[0], Regex.Replace(t[1], "\"#(-?[0-9]+)\"", "$1")));
    }
}

/// <summary>LA DECOUVERTE : les routes que le serveur publie (ServeurRig.Decouvrir les monte par reflexion) et ses lecteurs d'ecrans generes.</summary>
public static class Decouverte
{
    private const string PrefixeGeneres = "GET /ecrans-generes/{greffe}/{procedure}/";

    public static IReadOnlyList<RouteDuServeur> Routes(WebApplication app, Cles cles)
        => [.. ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
               .SelectMany(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["*"])
                   .Select(verbe => (Modele: $"{verbe} /{e.RoutePattern.RawText!.Trim('/')}", Parametres: e.RoutePattern.Parameters.Select(p => p.Name).ToArray())))
               .OrderBy(r => r.Modele, StringComparer.Ordinal)
               .Select(r => Classer(r.Modele, r.Parametres, cles))];

    private static RouteDuServeur Classer(string modele, string[] parametres, Cles cles)
    {
        if (cles.Ecartees.TryGetValue(modele, out var raison)) return new(modele, true, raison);
        if (!modele.StartsWith("GET ", StringComparison.Ordinal))
            return cles.Recherches.ContainsKey(modele) ? new(modele, true, null) : cles.Ecritures.Contains(modele) ? new(modele, false, "écriture")
                 : new(modele, true, "lecture ou écriture ? à classer dans cles.json (recherches, ecritures ou ecartees)");
        if (cles.Parametres.ContainsKey(modele) || modele.StartsWith(PrefixeGeneres, StringComparison.Ordinal)) return new(modele, true, null);
        var inconnus = parametres.Where(p => p != "greffe").ToArray();
        return new(modele, true, inconnus.Length == 0 ? null : $"aucune clé déclarée dans cles.json pour {{{string.Join("}, {", inconnus)}}}");
    }

    /// <summary>Les appels qui ne dependent d'aucune reponse : routes sans parametre, cles declarees, recherches, et les ecrans generes.</summary>
    public static List<Appel> Appels(IReadOnlyList<RouteDuServeur> routes, Cles cles, string greffe)
    {
        var appels = new List<Appel>();
        foreach (var r in routes.Where(r => r is { Lecture: true, Raison: null } && !r.Modele.StartsWith(PrefixeGeneres, StringComparison.Ordinal)))
        {
            var chemin = r.Modele[(r.Modele.IndexOf(' ', StringComparison.Ordinal) + 1)..];
            if (cles.Recherches.TryGetValue(r.Modele, out var recherches))
                appels.AddRange(recherches.SelectMany(cles.Developper).Select(x => new Appel(r.Modele, r.Modele, x.Cle, Adresse(chemin, greffe, "").Adresse, x.Corps)));
            else
                appels.AddRange((cles.Parametres.GetValueOrDefault(r.Modele) ?? [""]).SelectMany(cles.Developper)
                    .Select(p => new Appel(r.Modele, r.Modele, p.Length == 0 ? "—" : p, Adresse(chemin, greffe, p).Adresse, null)));
        }
        foreach (var lecteur in Lecteurs())
        {
            appels.Add(Lignes(greffe, lecteur.Procedure, null, []));
            if (lecteur is not IRechercheEcran chercheur) continue;
            appels.AddRange((cles.Ecrans.GetValueOrDefault(lecteur.Procedure) ?? []).Select(criteres => Lignes(greffe, lecteur.Procedure, null, criteres)));
            foreach (var libelle in chercheur.Criteres.Order(StringComparer.Ordinal))
                if (Critere(cles, libelle) is { } critere)
                    appels.AddRange(critere.Valeurs.SelectMany(cles.Developper).Select(v => Lignes(greffe, lecteur.Procedure, null, new() { [libelle] = v })));
        }
        return appels;
    }

    /// <summary>
    /// Ce que la premiere liste NON VIDE d'un ecran genere apprend : les fiches de ses lignes (les premieres de CHAQUE groupe, au plus
    /// <paramref name="fiches"/> en tout) et trois recherches par le texte de ses propres lignes (la premiere, celle du milieu, la derniere).
    /// </summary>
    public static IEnumerable<Appel> Suites(Appel liste, JsonElement reponse, string greffe, int fiches = 12)
    {
        var procedure = liste.Route.Split('/')[3];
        var lecteur = Lecteurs().First(l => l.Procedure == procedure);
        if (!reponse.TryGetProperty("lignes", out var lignes) || lignes.GetArrayLength() == 0) yield break;
        var lues = lignes.EnumerateArray().Select(l => (Id: l.GetProperty("id").GetString(), Nom: l.GetProperty("nom").GetString() ?? "", Groupe: l.GetProperty("groupe").GetString())).ToList();
        if (lecteur is IFicheEcran)
        {
            var parGroupe = lues.Where(l => l.Id is not null).GroupBy(l => l.Groupe).Select(g => g.Select(l => l.Id!).Distinct().ToList()).ToList();
            foreach (var id in Enumerable.Range(0, fiches).SelectMany(rang => parGroupe.Where(g => g.Count > rang).Select(g => g[rang])).Distinct().Take(fiches))
                yield return new(RouteFiche, RouteFiche.Replace("{procedure}", procedure, StringComparison.Ordinal), $"id={id}", RoutesEcransGeneres.FichePour(greffe, procedure, id), null);
        }
        if (lecteur is not IRechercheEcran) yield break;
        foreach (var texte in new[] { lues[0], lues[lues.Count / 2], lues[^1] }.Select(l => PremierMot(l.Nom)).OfType<string>().Distinct())
            yield return Lignes(greffe, procedure, texte, []);
    }

    public const string RouteLignes = PrefixeGeneres + "lignes", RouteFiche = PrefixeGeneres + "fiches/{id}";

    private static string? PremierMot(string nom) => Regex.Match(nom, @"[\p{L}\p{N}]{3,}").Value is { Length: > 0 } mot ? mot : null;

    private static Appel Lignes(string greffe, string procedure, string? texte, Dictionary<string, string> criteres)
        => new(RouteLignes, RouteLignes.Replace("{procedure}", procedure, StringComparison.Ordinal),
               texte is not null ? $"texte={texte}" : criteres.Count == 0 ? "—" : string.Join(" & ", criteres.Select(c => $"{c.Key}={c.Value}")),
               RoutesEcransGeneres.Pour(greffe, procedure, new RechercheEcran(texte, criteres)), null);

    private static IReadOnlyList<ILecteurEcran> Lecteurs()
        => lecteurs ??= [.. LecteursEcrans.Decouvrir(typeof(ServeurRig).Assembly).ParProcedure.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Value)];
    private static IReadOnlyList<ILecteurEcran>? lecteurs;

    /// <summary>Les recherches de cles.json (ecrans) que le serveur ne sait pas faire : procedure ou critere qui n'existe pas, sans quoi leur
    /// reponse serait celle d'une liste sans recherche.</summary>
    public static IEnumerable<string> RecherchesInconnues(Cles cles)
        => cles.Ecrans.SelectMany(e => Lecteurs().FirstOrDefault(l => l.Procedure == e.Key) is IRechercheEcran lecteur
            ? e.Value.SelectMany(c => c.Keys).Distinct().Where(c => !lecteur.Criteres.Contains(c)).Select(c => $"{e.Key} : {c}") : [$"{e.Key} : aucune recherche"]);

    /// <summary>Les criteres de recherche des ecrans generes qu'aucun motif de cles.json ne sait remplir (« PROC_DCA : Exercice »).</summary>
    public static IEnumerable<string> CriteresSansValeur(Cles cles)
        => Lecteurs().OfType<IRechercheEcran>().SelectMany(l => l.Criteres.Where(c => Critere(cles, c) is null).Select(c => $"{l.Procedure} : {c}"));

    private static Cles.CritereCherche? Critere(Cles cles, string libelle)
        => cles.Criteres.FirstOrDefault(c => Regex.IsMatch(libelle, c.Libelle, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));

    /// <summary>L'adresse : un parametre du chemin prend sa place, les autres vont apres « ? ».</summary>
    internal static (string Adresse, int DansLeChemin) Adresse(string chemin, string greffe, string parametres)
    {
        var place = 0;
        var suite = new List<string>();
        chemin = chemin.Replace("{greffe}", greffe, StringComparison.Ordinal);
        foreach (var p in parametres.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2)))
        {
            var dans = Regex.Match(chemin, $@"\{{{Regex.Escape(p[0])}(:[^}}]*|\?)?\}}");
            if (dans.Success) { chemin = chemin.Replace(dans.Value, Uri.EscapeDataString(p[1]), StringComparison.Ordinal); place++; }
            else suite.Add($"{p[0]}={Uri.EscapeDataString(p[1])}");
        }
        chemin = Regex.Replace(chemin, @"/\{[^}]*\?\}", "");   // un parametre facultatif sans cle
        return (suite.Count == 0 ? chemin : $"{chemin}?{string.Join('&', suite)}", place);
    }
}
