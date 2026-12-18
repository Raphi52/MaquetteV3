using System.ComponentModel;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

// Rechargement a chaud (dev.ps1 -> dotnet watch) : un outil ajoute pendant que l'app tourne est recense au prochain appel,
// comme une methode [JSInvokable] (Pont/Repartiteur.cs, conv-2467).
[assembly: System.Reflection.Metadata.MetadataUpdateHandler(typeof(RigV3Desktop.Pont.CatalogueJarvitel))]

namespace RigV3Desktop.Pont;

// ============================================================
// LES OUTILS DE JARVITEL : ce que la porte locale (Pont/PorteJarvitel.cs) sait faire, et rien d'autre
// (plan « Jarvitel agit dans RIG », decision 2 du chef, 18/12/2026).
//
// Un outil est une methode STATIQUE publique marquee [OutilJarvitel("nom", ...)], trouvee par reflexion comme
// [JSInvokable] (Pont/Repartiteur.cs) : chaque lot ajoute ses outils dans SES fichiers, aucune liste centrale.
// Aucun appel generique a une methode du pont : seul un outil declare existe.
//
//   - LECTURE : la methode rend ce qu'elle lit (n'importe quel type, serialise en JSON).
//   - ECRITURE (Ecriture = true) : deux temps imposes par la porte.
//       Preparer = la methode marquee : elle controle (les « Verifier » de l'ecran quand il en a), n'ecrit RIEN et
//       rend un PlanEcriture (Resume, Lignes lisibles, Donnees pour l'execution) ;
//       Executer = la methode nommee par la propriete Executer (nameof), meme classe, un seul parametre PlanEcriture :
//       la porte ne l'appelle qu'apres le « Confirmer » de l'agent (PorteJarvitel.Decider).
//
// Les parametres d'un outil sont UN record C# (ou aucun) : le catalogue decrit ses proprietes (nom JSON, type,
// [Description], obligatoire) et la porte le lit avec les regles de Repartiteur.Json, en refusant une cle inconnue
// ou un champ obligatoire absent.
// ============================================================

/// <summary>Declare un outil de Jarvitel sur une methode statique publique (voir l'en-tete du fichier).</summary>
/// <param name="nom">Le nom de l'outil pour Autowin (« ouvrir-ecran ») : minuscules, chiffres et tirets.</param>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class OutilJarvitelAttribute(string nom) : Attribute
{
    public string Nom { get; } = nom;

    /// <summary>Ce que fait l'outil, en une phrase : c'est ce qu'Autowin lit pour le choisir.</summary>
    public string Description { get; set; } = "";

    /// <summary>Vrai pour un outil qui ecrit : la methode marquee PREPARE, <see cref="Executer"/> ecrit.</summary>
    public bool Ecriture { get; set; }

    /// <summary>Outil d'ecriture seulement : le nom (nameof) de la methode statique de la meme classe qui execute
    /// un <see cref="PlanEcriture"/> confirme par l'agent.</summary>
    public string? Executer { get; set; }
}

/// <summary>
/// Ce qu'un outil d'ecriture va ecrire, prepare sans rien ecrire : la carte Confirmer / Refuser de la barre
/// Jarvitel montre <see cref="Resume"/> puis chaque ligne de <see cref="Lignes"/>. Aucune ligne = rien a ecrire :
/// la porte ne demande rien a l'agent.
/// </summary>
/// <param name="Donnees">Ce dont l'execution a besoin (identifiants, valeurs controlees) ; reste dans l'application,
/// jamais envoye a Autowin ni a la page.</param>
public sealed record PlanEcriture(string Resume, string[] Lignes, [property: JsonIgnore] object? Donnees = null);

/// <summary>Un parametre d'un outil, tel que le catalogue le decrit.</summary>
public sealed record ParametreOutil(string Nom, string Type, string Description, bool Obligatoire);

/// <summary>Un outil, tel que le catalogue le decrit (<c>rig.mjs outils</c>).</summary>
public sealed record OutilDecrit(string Nom, string Description, bool Ecriture, ParametreOutil[] Parametres);

/// <summary>Un outil recense : sa description et les methodes que la porte appelle.</summary>
public sealed class OutilRecense
{
    internal OutilRecense(OutilDecrit decrit, MethodInfo methode, Type? typeParametres, MethodInfo? executeur)
    {
        Decrit = decrit;
        Methode = methode;
        TypeParametres = typeParametres;
        Executeur = executeur;
    }

    public OutilDecrit Decrit { get; }
    public MethodInfo Methode { get; }
    public Type? TypeParametres { get; }
    public MethodInfo? Executeur { get; }

    /// <summary>
    /// Les parametres envoyes par Autowin (le corps JSON), lus en <see cref="TypeParametres"/> avec les regles de
    /// Repartiteur.Json, en plus strict : une cle inconnue ou un champ obligatoire absent est refuse (JsonException).
    /// Un outil sans parametre ignore le corps.
    /// </summary>
    public object? LireParametres(string corps)
    {
        if (TypeParametres is null) return null;
        var json = string.IsNullOrWhiteSpace(corps) ? "{}" : corps;
        return JsonSerializer.Deserialize(json, TypeParametres, CatalogueJarvitel.Lecture)
               ?? throw new JsonException($"« {Decrit.Nom} » attend un objet JSON de parametres, pas null.");
    }

    /// <summary>Lecture : rend ce que l'outil lit. Ecriture : rend son <see cref="PlanEcriture"/> (rien n'est ecrit).</summary>
    public Task<object?> Appeler(object? parametres)
        => CatalogueJarvitel.Invoquer(Methode, TypeParametres is null ? [] : [parametres]);

    /// <summary>Ecriture : execute le plan confirme. Seule la porte l'appelle, apres le « Confirmer » de l'agent.</summary>
    internal Task<object?> Executer(PlanEcriture plan)
        => CatalogueJarvitel.Invoquer(Executeur ?? throw new InvalidOperationException($"« {Decrit.Nom} » n'ecrit pas."), [plan]);
}

/// <summary>Le recensement des outils, par reflexion sur des assemblages (celui de l'application ; un banc y ajoute le sien).</summary>
public static class CatalogueJarvitel
{
    private static readonly Regex NomValide = new("^[a-z][a-z0-9-]*$", RegexOptions.CultureInvariant);

    /// <summary>Les regles de Repartiteur.Json, plus strictes pour des parametres ecrits par une IA : une cle inconnue
    /// (faute de frappe) ou un champ obligatoire absent est une erreur dite, jamais une valeur par defaut silencieuse.</summary>
    internal static readonly JsonSerializerOptions Lecture = new(Repartiteur.Json)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>Avance a chaque rechargement a chaud : la porte refait alors son recensement.</summary>
    public static int Generation { get; private set; }

    /// <summary>Appelee par le runtime apres un rechargement a chaud ([assembly: MetadataUpdateHandler] ci-dessus).</summary>
    internal static void ClearCache(Type[]? _) => Generation++;

    /// <summary>
    /// Tous les outils declares dans <paramref name="assemblages"/>, par nom. Une declaration fautive (nom invalide,
    /// doublon, outil d'ecriture sans executeur, signature inattendue) leve en nommant la methode : elle se voit au
    /// premier appel de la porte et au banc, jamais en silence.
    /// </summary>
    public static IReadOnlyDictionary<string, OutilRecense> Recenser(IEnumerable<Assembly> assemblages)
    {
        var outils = new Dictionary<string, OutilRecense>(StringComparer.Ordinal);
        foreach (var assemblage in assemblages.Distinct())
        foreach (var type in assemblage.GetTypes())
        foreach (var methode in type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            if (methode.GetCustomAttribute<OutilJarvitelAttribute>() is not { } marque) continue;
            var outil = Recenser(type, methode, marque);
            if (!outils.TryAdd(outil.Decrit.Nom, outil))
                throw new InvalidOperationException(
                    $"Deux outils Jarvitel s'appellent « {marque.Nom} » : {Ou(outils[marque.Nom].Methode)} et {Ou(methode)}.");
        }
        return outils;
    }

    private static OutilRecense Recenser(Type type, MethodInfo methode, OutilJarvitelAttribute marque)
    {
        string Faute(string quoi) => $"Outil Jarvitel « {marque.Nom} » ({Ou(methode)}) : {quoi}.";
        if (!NomValide.IsMatch(marque.Nom)) throw new InvalidOperationException(Faute("nom invalide (minuscules, chiffres et tirets)"));
        if (string.IsNullOrWhiteSpace(marque.Description)) throw new InvalidOperationException(Faute("Description vide : Autowin la lit pour choisir l'outil"));

        var parametres = methode.GetParameters();
        if (parametres.Length > 1) throw new InvalidOperationException(Faute("un outil prend au plus UN parametre, un record"));
        var typeParametres = parametres.Length == 1 ? parametres[0].ParameterType : null;
        if (typeParametres is not null && (typeParametres.IsPrimitive || typeParametres == typeof(string) || typeParametres.IsArray))
            throw new InvalidOperationException(Faute("le parametre doit etre un record, decrit au catalogue"));

        MethodInfo? executeur = null;
        if (marque.Ecriture)
        {
            var rendu = TypeRendu(methode.ReturnType);
            if (rendu != typeof(PlanEcriture)) throw new InvalidOperationException(Faute("un outil d'ecriture PREPARE : il rend un PlanEcriture"));
            if (string.IsNullOrWhiteSpace(marque.Executer)) throw new InvalidOperationException(Faute("outil d'ecriture sans Executer"));
            executeur = type.GetMethod(marque.Executer, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, [typeof(PlanEcriture)])
                        ?? throw new InvalidOperationException(Faute($"aucune methode statique {type.Name}.{marque.Executer}(PlanEcriture)"));
        }
        else if (marque.Executer is not null)
        {
            throw new InvalidOperationException(Faute("Executer n'a de sens que pour un outil d'ecriture"));
        }

        var decrit = new OutilDecrit(marque.Nom, marque.Description.Trim(), marque.Ecriture,
                                     typeParametres is null ? [] : Decrire(typeParametres));
        return new OutilRecense(decrit, methode, typeParametres, executeur);
    }

    /// <summary>Les proprietes du record de parametres, dans l'ordre de son constructeur.</summary>
    private static ParametreOutil[] Decrire(Type type)
    {
        var nullabilite = new NullabilityInfoContext();
        var constructeur = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).FirstOrDefault();
        var duConstructeur = (constructeur?.GetParameters() ?? []).ToDictionary(p => p.Name ?? "", StringComparer.OrdinalIgnoreCase);
        var proprietes = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                             .Where(p => p.GetMethod is not null && p.GetCustomAttribute<JsonIgnoreAttribute>() is null && p.GetIndexParameters().Length == 0)
                             .OrderBy(p => duConstructeur.TryGetValue(p.Name, out var c) ? c.Position : int.MaxValue);
        return
        [
            .. proprietes.Select(p =>
            {
                duConstructeur.TryGetValue(p.Name, out var c);
                var description = c?.GetCustomAttribute<DescriptionAttribute>()?.Description
                                  ?? p.GetCustomAttribute<DescriptionAttribute>()?.Description ?? "";
                var nullable = c is not null ? nullabilite.Create(c).WriteState == NullabilityState.Nullable
                                             : nullabilite.Create(p).WriteState == NullabilityState.Nullable;
                var obligatoire = c is not null ? !c.HasDefaultValue && !nullable : p.GetCustomAttribute<JsonRequiredAttribute>() is not null;
                var nom = Repartiteur.Json.PropertyNamingPolicy?.ConvertName(p.Name) ?? p.Name;
                return new ParametreOutil(nom, Libelle(p.PropertyType), description, obligatoire);
            })
        ];
    }

    /// <summary>Le type d'un parametre, dit pour une IA qui ecrit du JSON.</summary>
    private static string Libelle(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } sous) return Libelle(sous);
        if (type == typeof(string)) return "texte";
        if (type == typeof(bool)) return "booleen";
        if (type == typeof(int) || type == typeof(long) || type == typeof(short)) return "entier";
        if (type == typeof(decimal) || type == typeof(double) || type == typeof(float)) return "nombre";
        if (type == typeof(DateOnly) || type == typeof(DateTime) || type == typeof(DateTimeOffset)) return "date (AAAA-MM-JJ)";
        if (type.IsArray) return $"liste de {Libelle(type.GetElementType()!)}";
        if (type.IsGenericType && type.GetGenericArguments() is [var element] && typeof(System.Collections.IEnumerable).IsAssignableFrom(type))
            return $"liste de {Libelle(element)}";
        if (type.IsEnum) return "entier (" + string.Join(", ", Enum.GetValues(type).Cast<object>().Select(v => $"{Convert.ToInt64(v)} = {v}")) + ")";
        return $"objet {type.Name}";
    }

    private static Type TypeRendu(Type type)
        => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>) ? type.GetGenericArguments()[0] : type;

    private static string Ou(MethodInfo m) => $"{m.DeclaringType?.FullName}.{m.Name}";

    /// <summary>Appelle une methode d'outil et rend sa valeur (une Task est attendue). L'exception de l'outil remonte
    /// telle quelle, sans l'enveloppe de la reflexion.</summary>
    internal static async Task<object?> Invoquer(MethodInfo methode, object?[] arguments)
    {
        object? resultat;
        try { resultat = methode.Invoke(null, arguments); }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }
        if (resultat is not Task tache) return resultat;
        await tache;
        return methode.ReturnType.IsGenericType ? methode.ReturnType.GetProperty(nameof(Task<int>.Result))!.GetValue(tache) : null;
    }
}
