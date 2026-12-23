using System.Text.Json;
using System.Text.Json.Serialization;

namespace RigV3Desktop.Pont;

/// <summary>
/// CE QUE L'AGENT A REMPLI DANS UN ECRAN A SESSION (22/12/2026, plan-faba250a, lot 7) : la vue de la session le rend (« saisie »), la page le
/// garde avec les autres saisies (web/src/session.tsx, web/src/brouillons.tsx) et le rend a « &lt;Ecran&gt;.Rouvrir » quand le programme est
/// rouvert. Des identifiants et des champs changes, jamais une copie de ce que la base a rendu : la session relit la base a la reprise.
/// Aucune saisie en cours : la vue rend null, et la page ouvre l'ecran comme avant.
/// </summary>
/// <param name="Rempli">Ce qu'il a rempli : c'est lui qui fait la saisie.</param>
/// <param name="Ou">Ou il en etait (criteres, volet, commande ouverte) : garde avec elle, il ne la commence pas.</param>
/// <param name="Envoi">Pose par la page seule : le geste qui enregistrait et dont la reponse n'est jamais arrivee (programme ferme avant).</param>
public sealed record SaisieDeSession(
    object Rempli,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? Ou = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Envoi = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Ce que la page rend a la reprise, relu. Une forme inconnue leve : la page ouvre alors l'ecran a vide et le dit.</summary>
    public static (TRempli Rempli, TOu? Ou, string? Envoi) Lire<TRempli, TOu>(JsonElement reprise) where TRempli : class where TOu : class
        => (reprise.GetProperty("rempli").Deserialize<TRempli>(Json) ?? throw new JsonException("Saisie gardee vide."),
            reprise.TryGetProperty("ou", out var ou) ? ou.Deserialize<TOu>(Json) : null,
            reprise.TryGetProperty("envoi", out var envoi) ? envoi.GetString() : null);

    /// <summary>La meme saisie, telle quelle : la base ne repond pas, rien ne se rejoue et rien ne doit etre perdu.</summary>
    public static SaisieDeSession Telle(JsonElement reprise)
        => new(reprise.GetProperty("rempli").Clone(), reprise.TryGetProperty("ou", out var ou) ? ou.Clone() : null);
}

/// <summary>
/// Les sessions ouvertes d'un ECRAN A SESSION (web/src/session.tsx) : l'etat de
/// l'ecran vit cote C#, une session par ecran monte, retrouvee par son
/// identifiant a chaque geste.
///
/// Pourquoi un plafond : la page JS peut disparaitre sans fermer ses sessions
/// (F5, reprise a chaud de wwwroot) ; sans lui, chaque rechargement laisserait
/// un ecran entier en memoire jusqu'a la fermeture de l'application. Au-dela de
/// <see cref="Plafond"/>, la plus ancienne est oubliee : aucun poste n'a trente
/// ecrans du meme traitement ouverts a la fois.
/// </summary>
public sealed class SessionsEcran<T> where T : class
{
    public const int Plafond = 32;

    private readonly Dictionary<string, T> ouvertes = new(StringComparer.Ordinal);
    private readonly Queue<string> ordre = new();
    private readonly object verrou = new();

    /// <summary>Range une session neuve et rend son identifiant.</summary>
    public string Ouvrir(T session)
    {
        var id = Guid.NewGuid().ToString("N");
        lock (verrou)
        {
            while (ouvertes.Count >= Plafond && ordre.TryDequeue(out var ancienne)) ouvertes.Remove(ancienne);
            ouvertes[id] = session;
            ordre.Enqueue(id);
        }
        return id;
    }

    /// <summary>La session de cet identifiant, ou null si elle a ete oubliee.</summary>
    public T? Trouver(string id)
    {
        lock (verrou) { return ouvertes.GetValueOrDefault(id); }
    }

    /// <summary>La session de cet identifiant ; une session oubliee est une erreur franche.</summary>
    public T Lire(string id)
    {
        lock (verrou)
        {
            return ouvertes.TryGetValue(id, out var s)
                ? s
                : throw new InvalidOperationException($"Session d'ecran inconnue ou deja fermee : {id}.");
        }
    }

    public void Fermer(string id)
    {
        lock (verrou) { ouvertes.Remove(id); }
    }

    /// <summary>Nombre de sessions ouvertes (diagnostic et bancs).</summary>
    public int Nombre
    {
        get { lock (verrou) { return ouvertes.Count; } }
    }
}
