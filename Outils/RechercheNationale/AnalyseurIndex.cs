using System.Text.Json;
using System.Text.Json.Nodes;

namespace RigV3.RechercheNationale;

/// <summary>
/// L'INDEX NATIONAL DU PILOTE (plan-d1422f81, lot 1, 10/12/2026) : sa definition (analyseurs, champs) et LA requete qui
/// l'interroge. Mode d'emploi et mesures : docs/recherche-nationale.md.
///
/// Ce fichier ne depend que de System.Text.Json : le chargement (ChargementIndex.cs), le banc (tests/RechercheNationaleCheck)
/// et la route du serveur (lot 2) le compilent tel quel (Compile Include ... Link), pour que tous cherchent de la MEME facon.
///
/// LA SOUPLESSE est dans l'index, pas dans l'ecran :
///  - minuscules, sans accents (asciifolding), ponctuation ignoree (« S.A.R.L. » = « sarl », « L'Aeroport » = « l aeroport ») ;
///  - mots dans le desordre : chaque mot est cherche pour lui-meme (operateur « et »), pas une phrase ;
///  - debut de mot : champ « texte.debut », decoupe en debuts de 1 a 20 lettres (edge n-gram) a l'indexation seulement ;
///  - fautes : 1 ou 2 selon la longueur du mot (fuzziness AUTO : 0 jusqu'a 2 lettres, 1 de 3 a 5, 2 au-dela) ;
///  - numeros (SIREN, SIRET, n de gestion, n de dossier) : champ « numeros », compacte (lettres et chiffres seuls),
///    « 552 100 554 » = « 552100554 » ; debut de numero a partir de 3 signes ;
///  - abreviations equivalentes : St = Saint, Ste = Sainte ou Societe, Cie = Compagnie, Ets = Etablissements.
/// LE CLASSEMENT : exact, puis debut de mot, puis approchant (paliers de score qu'aucune pertinence ne franchit) ; dans un
/// palier, le libelle identique a la recherche, puis la pertinence du libelle (BM25, mots entiers et debuts de mot), puis a
/// egalite l'ordre des types (entreprise, etablissement, dirigeant, partie, dossier). Chaque resultat dit son palier
/// (<see cref="Correspondance"/>, lu dans matched_queries).
/// </summary>
public static class AnalyseurIndex
{
    public const string Index = "rig-national";

    /// <summary>Version de la definition : ecrite dans le _meta de l'index ; un index d'une autre version est recharge.</summary>
    public const int Version = 3;

    /// <summary>Les types de fiche (champ « type »).</summary>
    public const string Entreprise = "entreprise", Etablissement = "etablissement", Partie = "partie", Dirigeant = "dirigeant",
                        DossierJudiciaire = "dossier_judiciaire";

    /// <summary>Tous les types de fiche, dans l'ordre des types du classement.</summary>
    public static readonly IReadOnlyList<string> Types = [Entreprise, Etablissement, Dirigeant, Partie, DossierJudiciaire];

    /// <summary>Ce qu'une recherche voit d'un greffe : ses fiches de ces <paramref name="Types"/>, ou toutes (null).</summary>
    public sealed record Visibilite(string Greffe, IReadOnlyCollection<string>? Types = null);

    /// <summary>Les paliers du classement (champ « correspondance » d'un resultat).</summary>
    public const string Exact = "exact", Debut = "debut", Approchant = "approchant";

    // Les paliers : un resultat exact passe devant tout debut de mot, qui passe devant tout approchant. La pertinence ajoutee
    // (BM25 du champ texte, quelques dizaines par mot) reste sous l'ecart entre deux paliers.
    private const double PalierExact = 10_000, PalierDebut = 1_000, LibelleIdentique = 500;

    // A score egal (meme libelle), l'ordre des types : l'entreprise, puis ses etablissements, le dirigeant, la partie, le
    // dossier judiciaire. Des dixiemes de point : ils ne departagent que des egalites, jamais deux pertinences differentes.
    // fix-ok: sans eux l'ordre des fiches de meme libelle etait arbitraire (banc du 10/12/2026 : « stephane girollet » rendait
    // 5 parties avant le dirigeant au rechargement suivant, l'etablissement passait devant son entreprise).
    private static readonly (string Type, double Bonus)[] OrdreDesTypes =
        [(Entreprise, 0.5), (Etablissement, 0.4), (Dirigeant, 0.3), (Partie, 0.2), (DossierJudiciaire, 0.1)];

    /// <summary>Les abreviations equivalentes, dans les deux sens (apres pliage : minuscules sans accents).</summary>
    public static readonly string[] Synonymes =
    [
        "st, saint", "ste, sainte", "sts, saints", "stes, saintes", "ste, societe", "cie, compagnie", "ets, etablissements",
    ];

    /// <summary>Les champs rendus par une recherche (le texte cherche et les numeros compactes ne sont pas gardes dans _source).</summary>
    public static readonly string[] ChampsRendus = ["greffe", "type", "libelle", "siren", "numero", "adresse", "codePostal", "ville", "table", "id"];

    /// <summary>La creation de l'index : reglages (analyseurs) et champs. Un seul fragment (shard) : 8,6 M fiches tiennent
    /// largement ; aucune replique : un seul noeud. Le rafraichissement est coupe pendant le chargement (ChargementIndex).</summary>
    public static string Creation()
    {
        var ponctuation = new JsonArray(". => ", "' => \\u0020", "’ => \\u0020", "` => \\u0020");
        var corps = new JsonObject
        {
            ["settings"] = new JsonObject
            {
                ["number_of_shards"] = 1,
                ["number_of_replicas"] = 0,
                ["analysis"] = new JsonObject
                {
                    ["char_filter"] = new JsonObject
                    {
                        // « . » disparait (S.A.R.L. -> sarl), l'apostrophe separe (L'Aeroport -> l aeroport).
                        ["rig_ponctuation"] = new JsonObject { ["type"] = "mapping", ["mappings"] = ponctuation },
                        // Un numero : lettres et chiffres seuls (« 552 100 554 » -> 552100554, « 2015 OR 00001 » -> 2015or00001).
                        ["rig_compacte"] = new JsonObject { ["type"] = "pattern_replace", ["pattern"] = "[^\\p{L}\\p{N}]", ["replacement"] = "" },
                    },
                    ["filter"] = new JsonObject
                    {
                        ["rig_synonymes"] = new JsonObject { ["type"] = "synonym", ["expand"] = true, ["synonyms"] = new JsonArray(Synonymes.Select(s => (JsonNode)s!).ToArray()) },
                        ["rig_debut"] = new JsonObject { ["type"] = "edge_ngram", ["min_gram"] = 1, ["max_gram"] = 20, ["preserve_original"] = true },
                        ["rig_debut_numero"] = new JsonObject { ["type"] = "edge_ngram", ["min_gram"] = 3, ["max_gram"] = 20, ["preserve_original"] = true },
                    },
                    ["analyzer"] = new JsonObject
                    {
                        ["rig_texte"] = Analyseur("standard", "rig_ponctuation", "lowercase", "asciifolding", "rig_synonymes"),
                        ["rig_debut"] = Analyseur("standard", "rig_ponctuation", "lowercase", "asciifolding", "rig_synonymes", "rig_debut"),
                        ["rig_numero"] = Analyseur("keyword", "rig_compacte", "lowercase", "asciifolding"),
                        ["rig_numero_debut"] = Analyseur("keyword", "rig_compacte", "lowercase", "asciifolding", "rig_debut_numero"),
                    },
                    ["normalizer"] = new JsonObject
                    {
                        ["rig_plie"] = new JsonObject { ["type"] = "custom", ["char_filter"] = new JsonArray("rig_ponctuation"), ["filter"] = new JsonArray("lowercase", "asciifolding") },
                    },
                },
            },
            ["mappings"] = new JsonObject
            {
                ["dynamic"] = "strict",
                ["_meta"] = new JsonObject { ["version"] = Version, ["charge"] = false },
                ["_source"] = new JsonObject { ["excludes"] = new JsonArray("texte", "numeros") },
                ["properties"] = new JsonObject
                {
                    ["greffe"] = Mot(),
                    ["type"] = Mot(),
                    ["table"] = Mot(),
                    ["id"] = new JsonObject { ["type"] = "long" },
                    ["libelle"] = new JsonObject
                    {
                        ["type"] = "text", ["analyzer"] = "rig_texte",
                        ["fields"] = new JsonObject
                        {
                            ["exact"] = new JsonObject { ["type"] = "keyword", ["normalizer"] = "rig_plie", ["ignore_above"] = 256 },
                            // Pour la pertinence des debuts de mot (le libelle seul, sans les numeros de « texte »).
                            ["debut"] = new JsonObject { ["type"] = "text", ["analyzer"] = "rig_debut", ["search_analyzer"] = "rig_texte" },
                        },
                    },
                    ["siren"] = Mot(),
                    ["numero"] = Mot(),
                    ["adresse"] = new JsonObject { ["type"] = "keyword", ["index"] = false },
                    ["codePostal"] = Mot(),
                    ["ville"] = Mot(),
                    // Ce qui est cherche : le libelle, les autres noms de la fiche et ses numeros.
                    ["texte"] = new JsonObject
                    {
                        ["type"] = "text", ["analyzer"] = "rig_texte",
                        ["fields"] = new JsonObject { ["debut"] = new JsonObject { ["type"] = "text", ["analyzer"] = "rig_debut", ["search_analyzer"] = "rig_texte" } },
                    },
                    ["numeros"] = new JsonObject
                    {
                        ["type"] = "text", ["analyzer"] = "rig_numero",
                        ["fields"] = new JsonObject { ["debut"] = new JsonObject { ["type"] = "text", ["analyzer"] = "rig_numero_debut", ["search_analyzer"] = "rig_numero" } },
                    },
                },
            },
        };
        return corps.ToJsonString();

        static JsonObject Mot() => new() { ["type"] = "keyword" };
        static JsonObject Analyseur(string decoupe, string filtreCaracteres, params string[] filtres) => new()
        {
            ["type"] = "custom", ["tokenizer"] = decoupe,
            ["char_filter"] = new JsonArray(filtreCaracteres),
            ["filter"] = new JsonArray(filtres.Select(f => (JsonNode)f!).ToArray()),
        };
    }

    /// <summary>LA requete de la recherche nationale, limitee aux <paramref name="greffes"/> nommes (toutes leurs fiches) ;
    /// null = aucun filtre, pour l'outil et le banc.</summary>
    public static string Requete(string texte, int taille, IReadOnlyCollection<string>? greffes = null)
        => Requete(texte, taille, greffes?.Select(g => new Visibilite(g)).ToList());

    /// <summary>LA requete de la recherche nationale : <paramref name="texte"/> tel que tape, les <paramref name="taille"/>
    /// premiers resultats, limites a ce que <paramref name="visibles"/> laisse voir, greffe par greffe et type par type (le
    /// filtre des droits, pose par le SERVEUR ; null = aucun filtre). Une liste vide ne laisse rien voir.</summary>
    public static string Requete(string texte, int taille, IReadOnlyCollection<Visibilite>? visibles) => new JsonObject
    {
        ["size"] = taille,
        ["_source"] = new JsonArray(ChampsRendus.Select(c => (JsonNode)c!).ToArray()),
        ["query"] = Interrogation(texte, visibles),
    }.ToJsonString();

    /// <summary>LES COMPTES D'UNE SOCIETE (lot 5) : la requete meme de <see cref="Requete"/> (meme texte, meme filtre des
    /// droits), limitee aux <paramref name="sirens"/> donnes, qui ne rend aucune fiche mais leur nombre par SIREN, greffe et
    /// type (<see cref="LireComptes"/>). Le serveur la pose quand la fenetre de fiches lue ne contient pas toutes les fiches
    /// du texte : une societe peut en avoir au-dela. Une fiche que le filtre cache n'entre dans aucun compte.</summary>
    public static string RequeteComptes(string texte, IReadOnlyCollection<Visibilite>? visibles, IReadOnlyCollection<string> sirens)
    {
        var requete = Interrogation(texte, visibles);
        var bornes = new JsonObject { ["terms"] = new JsonObject { ["siren"] = new JsonArray(sirens.Select(s => (JsonNode)s!).ToArray()) } };
        if (requete["bool"]!["filter"] is JsonArray filtre) filtre.Add(bornes);
        else requete["bool"]!["filter"] = new JsonArray(bornes);
        return new JsonObject
        {
            ["size"] = 0,
            ["query"] = requete,
            ["aggs"] = new JsonObject
            {
                ["siren"] = new JsonObject
                {
                    ["terms"] = new JsonObject { ["field"] = "siren", ["size"] = Math.Max(sirens.Count, 1) },
                    ["aggs"] = new JsonObject
                    {
                        ["greffe"] = new JsonObject
                        {
                            ["terms"] = new JsonObject { ["field"] = "greffe", ["size"] = 1000 },
                            ["aggs"] = new JsonObject { ["type"] = new JsonObject { ["terms"] = new JsonObject { ["field"] = "type", ["size"] = Types.Count } } },
                        },
                    },
                },
            },
        }.ToJsonString();
    }

    /// <summary>Un compte lu par <see cref="LireComptes"/> : tant de fiches de ce type pour ce SIREN dans ce greffe.</summary>
    public sealed record Compte(string Greffe, string Siren, string Type, int Nombre);

    /// <summary>Les comptes d'une reponse de <see cref="RequeteComptes"/>.</summary>
    public static IReadOnlyList<Compte> LireComptes(JsonElement reponse)
    {
        var liste = new List<Compte>();
        foreach (var s in reponse.GetProperty("aggregations").GetProperty("siren").GetProperty("buckets").EnumerateArray())
            foreach (var g in s.GetProperty("greffe").GetProperty("buckets").EnumerateArray())
                foreach (var t in g.GetProperty("type").GetProperty("buckets").EnumerateArray())
                    liste.Add(new Compte(g.GetProperty("key").GetString()!, s.GetProperty("key").GetString()!, t.GetProperty("key").GetString()!,
                        t.GetProperty("doc_count").GetInt32()));
        return liste;
    }

    /// <summary>Le SIREN sur lequel une fiche se regroupe en societe : neuf chiffres, pas tous les memes ; null sinon. L'index
    /// porte des SIREN de remplissage (« 000000000 » sur 41 fiches, « 999999999 », « 0 ») et des SIREN tronques a 8 chiffres
    /// (536 fiches), mesure du 10/12/2026 : regroupes, ils meleraient des societes sans rapport. La meme regle, cote moteur :
    /// <see cref="SirensRegroupables"/>.</summary>
    public static string? SirenRegroupable(string? siren)
        => siren is { Length: 9 } s && s.All(char.IsAsciiDigit) && s.Distinct().Count() > 1 ? s : null;

    /// <summary><see cref="SirenRegroupable"/> en filtre du moteur : neuf chiffres, sauf les dix SIREN d'un seul chiffre repete.</summary>
    private static JsonObject SirensRegroupables() => new()
    {
        ["bool"] = new JsonObject
        {
            ["filter"] = new JsonArray(new JsonObject { ["regexp"] = new JsonObject { ["siren"] = "[0-9]{9}" } }),
            ["must_not"] = new JsonArray(new JsonObject
            {
                ["terms"] = new JsonObject { ["siren"] = new JsonArray(Enumerable.Range(0, 10).Select(c => (JsonNode)new string((char)('0' + c), 9)).ToArray()) },
            }),
        },
    };

    /// <summary>En dessous, le compte des SIREN distincts du moteur (cardinality) est exact ; au-dessus, c'est une estimation
    /// a quelques pour cent (le plafond du moteur : 40 000).</summary>
    public const int PrecisionTotal = 40_000;

    /// <summary>LE NOMBRE DE LIGNES d'une recherche, sans en lire aucune : la requete meme de <see cref="Requete"/> (meme texte,
    /// meme filtre des droits), qui compte ses fiches (toutes : track_total_hits) et, parmi celles qui se regroupent
    /// (<see cref="SirenRegroupable"/>), les SIREN distincts de chaque greffe. Lignes = fiches seules + societes
    /// (<see cref="LireTotal"/>). 28 ms sur « sa » (1,4 M fiches) moteur chaud, 0,9 s a froid (mesure du 10/12/2026).</summary>
    public static string RequeteTotal(string texte, IReadOnlyCollection<Visibilite>? visibles) => new JsonObject
    {
        ["size"] = 0,
        ["track_total_hits"] = true,
        ["query"] = Interrogation(texte, visibles),
        ["aggs"] = new JsonObject
        {
            ["societes"] = new JsonObject
            {
                ["filter"] = SirensRegroupables(),
                ["aggs"] = new JsonObject
                {
                    ["greffe"] = new JsonObject
                    {
                        ["terms"] = new JsonObject { ["field"] = "greffe", ["size"] = 1000 },
                        ["aggs"] = new JsonObject
                        {
                            ["siren"] = new JsonObject { ["cardinality"] = new JsonObject { ["field"] = "siren", ["precision_threshold"] = PrecisionTotal } },
                        },
                    },
                },
            },
        },
    }.ToJsonString();

    /// <summary>Le total lu par <see cref="LireTotal"/> : tant de lignes ; <paramref name="Estime"/> quand un greffe compte au
    /// moins <see cref="PrecisionTotal"/> societes (le moteur estime au-dela).</summary>
    public sealed record Total(int Lignes, bool Estime);

    /// <summary>Le total d'une reponse de <see cref="RequeteTotal"/>.</summary>
    public static Total LireTotal(JsonElement reponse)
    {
        var fiches = reponse.GetProperty("hits").GetProperty("total").GetProperty("value").GetInt64();
        var societes = reponse.GetProperty("aggregations").GetProperty("societes");
        var distincts = societes.GetProperty("greffe").GetProperty("buckets").EnumerateArray()
            .Select(g => g.GetProperty("siren").GetProperty("value").GetInt64()).ToList();
        return new Total((int)(fiches - societes.GetProperty("doc_count").GetInt64() + distincts.Sum()), distincts.Any(d => d >= PrecisionTotal));
    }

    /// <summary>Le coeur de la requete : les paliers, la pertinence et le filtre des droits.</summary>
    private static JsonObject Interrogation(string texte, IReadOnlyCollection<Visibilite>? visibles)
    {
        var q = texte.Trim();
        var paliers = new JsonArray
        {
            // Exact : chaque mot tel quel (apres pliage), ou un numero entier.
            Palier(PalierExact, Exact, Match("texte", q, et: true), Match("numeros", q)),
            // Debut : chaque mot est le debut d'un mot de la fiche, ou le debut d'un numero.
            Palier(PalierDebut, Debut, Match("texte.debut", q, et: true), Match("numeros.debut", q)),
            // Approchant : chaque mot a 1 ou 2 fautes pres.
            Palier(0, Approchant, Match("texte", q, et: true, flou: true)),
        };
        var requete = new JsonObject
        {
            ["bool"] = new JsonObject
            {
                ["must"] = new JsonArray(new JsonObject { ["bool"] = new JsonObject { ["should"] = paliers, ["minimum_should_match"] = 1 } }),
                // Pertinence dans un palier (n'ajoute aucun resultat : « must » decide de ce qui sort). Elle porte sur le LIBELLE
                // affiche, pas sur « texte » : les numeros que « texte » porte en plus (SIREN, n de gestion) allongeaient celui de
                // l'entreprise et la faisaient passer derriere ses etablissements (mesure du 10/12/2026). Mots entiers (a une
                // faute pres) et debuts de mot : « imprim forezi » met « IMPRIMERIE FOREZIENNE » devant « SAS IMPRIMERIE ... ».
                ["should"] = new JsonArray(
                    new JsonNode[]
                    {
                        Match("libelle", q, et: false, flou: true),
                        Match("libelle.debut", q),
                        Constant(new JsonObject { ["term"] = new JsonObject { ["libelle.exact"] = q } }, LibelleIdentique),
                    }.Concat(OrdreDesTypes.Select(t => (JsonNode)Constant(new JsonObject { ["term"] = new JsonObject { ["type"] = t.Type } }, t.Bonus))).ToArray()),
            },
        };
        // Le filtre (sans effet sur le score) : une fiche passe si son greffe est visible ET, quand le greffe ne l'est qu'en
        // partie, si son type en est.
        if (visibles is not null)
            requete["bool"]!["filter"] = new JsonArray(new JsonObject
            {
                ["bool"] = new JsonObject
                {
                    ["should"] = new JsonArray(visibles.Select(v => (JsonNode)(v.Types is null
                        ? Terme("greffe", v.Greffe)
                        : new JsonObject { ["bool"] = new JsonObject { ["filter"] = new JsonArray(Terme("greffe", v.Greffe),
                              new JsonObject { ["terms"] = new JsonObject { ["type"] = new JsonArray(v.Types.Select(t => (JsonNode)t!).ToArray()) } }) } })).ToArray()),
                    ["minimum_should_match"] = 1,
                },
            });
        return requete;

        static JsonObject Terme(string champ, string valeur) => new() { ["term"] = new JsonObject { [champ] = valeur } };
        static JsonObject Constant(JsonObject filtre, double boost) =>
            new() { ["constant_score"] = new JsonObject { ["filter"] = filtre, ["boost"] = boost } };
        static JsonObject Palier(double boost, string nom, params JsonObject[] clauses) => new()
        {
            ["constant_score"] = new JsonObject
            {
                ["filter"] = new JsonObject { ["bool"] = new JsonObject { ["should"] = new JsonArray(clauses), ["minimum_should_match"] = 1 } },
                ["boost"] = boost,
                ["_name"] = nom,
            },
        };
        static JsonObject Match(string champ, string q, bool et = false, bool flou = false)
        {
            var m = new JsonObject { ["query"] = q };
            if (et) m["operator"] = "and";
            if (flou) m["fuzziness"] = "AUTO";
            return new JsonObject { ["match"] = new JsonObject { [champ] = m } };
        }
    }

    /// <summary>Le palier d'un resultat, d'apres les clauses nommees qu'il a satisfaites (matched_queries).</summary>
    public static string Correspondance(IEnumerable<string> clauses)
    {
        var c = clauses as ICollection<string> ?? clauses.ToList();
        return c.Contains(Exact) ? Exact : c.Contains(Debut) ? Debut : Approchant;
    }

    /// <summary>Un resultat lu dans la reponse d'une recherche.</summary>
    public sealed record Resultat(string Id, double Score, string Correspondance, string Greffe, string Type, string Libelle,
                                  string? Siren, string? Numero, string? Adresse, string? CodePostal, string? Ville, string Table, long IdOrigine);

    /// <summary>Les resultats d'une reponse de _search, dans l'ordre.</summary>
    public static IReadOnlyList<Resultat> Lire(JsonElement reponse)
    {
        var liste = new List<Resultat>();
        foreach (var h in reponse.GetProperty("hits").GetProperty("hits").EnumerateArray())
        {
            var s = h.GetProperty("_source");
            var clauses = h.TryGetProperty("matched_queries", out var mq) ? mq.EnumerateArray().Select(x => x.GetString()!).ToList() : [];
            liste.Add(new Resultat(h.GetProperty("_id").GetString()!, h.GetProperty("_score").GetDouble(), Correspondance(clauses),
                Texte(s, "greffe") ?? "", Texte(s, "type") ?? "", Texte(s, "libelle") ?? "", Texte(s, "siren"), Texte(s, "numero"),
                Texte(s, "adresse"), Texte(s, "codePostal"), Texte(s, "ville"), Texte(s, "table") ?? "",
                s.TryGetProperty("id", out var id) ? id.GetInt64() : 0));
        }
        return liste;

        static string? Texte(JsonElement s, string nom) => s.TryGetProperty(nom, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }

    /// <summary>L'identifiant d'une fiche dans l'index : greffe, table et cle d'origine (« RECETTE-ENTREPRISE-1811 »).
    /// Recharger la meme ligne remplace sa fiche au lieu d'en ajouter une.</summary>
    public static string IdFiche(string greffe, string table, long id) => $"{greffe}-{table}-{id}";
}
