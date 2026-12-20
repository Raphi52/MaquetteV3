using System.IO;
using System.Text.Json;

namespace RigV3Desktop.Pont;

/// <summary>Un message d'un echange avec Jarvitel, tel que l'agent l'a vu.</summary>
/// <param name="De">« agent » : sa phrase ; « jarvitel » : la reponse qu'il a lue.</param>
public sealed record MessageEchange(string De, string Texte, DateTimeOffset Instant);

/// <summary>Un echange de la barre Jarvitel : un fil Autowin, l'ecran d'ou il est parti, ses messages dans l'ordre.</summary>
/// <param name="Numero">Le numero de la conversation POUR L'AGENT : 1 pour sa premiere, garde a vie. 0 dans un fichier
/// d'avant le 17/12/2026, le temps que <see cref="HistoriqueJarvitel"/> le pose.</param>
public sealed record ConversationJarvitel(string Fil, string Ecran, DateTimeOffset Debut, DateTimeOffset Dernier, MessageEchange[] Messages,
                                     int Numero = 0);

/// <summary>
/// LES CONVERSATIONS AVEC JARVITEL (demande du 16/12/2026, conv-2655) : « a cote du bouton carnet faut un bouton pour voir
/// toutes les conversations que j'ai eu avec jarvitel ». Le carnet (Pont/CarnetJarvitel.cs) ne garde que les bugs et les
/// envies ; une question n'etait gardee que dans le fil Autowin, ou l'agent ne va pas. Chaque echange de la barre est donc
/// note ici, tel que l'agent l'a lu : sa phrase et la reponse entre [RIG] et [/RIG] (ChatJarvitel.Extraire), jamais le cadre
/// envoye a Autowin ni son compte rendu. Le bouton « Conversations » de la barre les liste et en rouvre un, que la barre
/// continue dans le meme fil (web/src/composants/HistoriqueJarvitel.tsx).
///
/// Chaque echange porte le numero de la conversation de l'agent (« Conversation n° 8 ») : c'est lui que la fenetre montre,
/// jamais le fil Autowin, qui ne dit rien a un greffe (demande du 17/12/2026, conv-2674).
///
/// Le fichier vit a cote des reglages (AccueilEtat.DossierReglages) : avec RIGV3_ETAT, celui de la copie. Au-dela de
/// <see cref="EchangesAuPlus"/> echanges, les plus anciens sortent du fichier (leur fil reste dans Autowin).
/// </summary>
public static class HistoriqueJarvitel
{
    public const string Fichier = "jarvitel-echanges.json";
    public const int EchangesAuPlus = 200;

    public static string Chemin => Path.Combine(AccueilEtat.DossierReglages, Fichier);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>Les echanges, le plus recent d'abord. Un fichier illisible leve JsonException : la liste le dit a l'agent.</summary>
    [JSInvokable("HistoriqueJarvitel.Lister")]
    public static ConversationJarvitel[] Lister()
    {
        var liste = FichierPartage.Lire<ConversationJarvitel>(Chemin, Options);
        Numeroter(liste);
        return [.. liste.OrderByDescending(e => e.Dernier)];
    }

    /// <summary>
    /// Ajoute des messages a l'echange du fil <paramref name="fil"/>, ou l'ouvre depuis l'ecran <paramref name="ecran"/>.
    /// Un echange rouvert depuis la liste garde l'ecran d'ou il etait parti. Rend le numero de la conversation pour l'agent,
    /// ou null s'il n'y avait rien a noter.
    /// </summary>
    public static int? Noter(string fil, string? ecran, IReadOnlyList<MessageEchange> messages)
    {
        if (messages.Count == 0) return null;
        return FichierPartage.Modifier<ConversationJarvitel, int>(Chemin, Options, liste =>
        {
            Numeroter(liste);
            var i = liste.FindIndex(e => e.Fil == fil);
            var numero = i < 0 ? Suivant(liste) : liste[i].Numero;
            if (i < 0) liste.Add(new ConversationJarvitel(fil, ecran ?? string.Empty, messages[0].Instant, messages[^1].Instant, [.. messages], numero));
            else liste[i] = liste[i] with { Dernier = messages[^1].Instant, Messages = [.. liste[i].Messages, .. messages] };
            if (liste.Count > EchangesAuPlus)
            {
                var gardes = liste.OrderByDescending(e => e.Dernier).Take(EchangesAuPlus).ToList();
                liste.Clear();
                liste.AddRange(gardes);
            }
            return numero;
        });
    }

    /// <summary>Le numero suit le plus grand deja donne, pas le nombre d'echanges : au-dela du plafond, aucun ne se repete.</summary>
    private static int Suivant(List<ConversationJarvitel> liste) => liste.Count == 0 ? 1 : liste.Max(e => e.Numero) + 1;

    /// <summary>Donne un numero aux echanges notes avant qu'il n'existe, du plus ancien au plus recent.</summary>
    private static void Numeroter(List<ConversationJarvitel> liste)
    {
        foreach (var e in liste.Where(e => e.Numero == 0).OrderBy(e => e.Debut).ToArray())
            liste[liste.IndexOf(e)] = e with { Numero = Suivant(liste) };
    }
}
