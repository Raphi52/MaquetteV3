using System.IO;
using System.Text.Json;

namespace RigV3Desktop.Pont;

/// <summary>Un message d'un echange avec Jarvitel, tel que l'agent l'a vu.</summary>
/// <param name="De">« agent » : sa phrase ; « jarvitel » : la reponse qu'il a lue ; <see cref="Ecriture"/> : une ecriture que l'agent a
/// confirmee sur une carte de la barre et que Jarvitel a jouee (Pont/PorteJarvitel.cs).</param>
/// <param name="Texte">La phrase ; pour une ecriture, le resume que la carte montrait.</param>
/// <param name="Instant">Quand ; pour une ecriture, la fin de son execution.</param>
/// <param name="Resultat">Pour une ecriture : ce qu'elle a donne (« 2 commande(s) validée(s)… », ou « Erreur : … ») ; null sinon.</param>
public sealed record MessageEchange(string De, string Texte, DateTimeOffset Instant, string? Resultat = null)
{
    /// <summary>La valeur de <see cref="De"/> d'une ecriture confirmee (lot 7 du plan « Jarvitel agit dans RIG », 19/12/2026).</summary>
    public const string Ecriture = "ecriture";
}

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
    /// Un echange rouvert depuis la liste garde l'ecran d'ou il etait parti. Les messages se rangent par leur instant : une
    /// ecriture notee PENDANT le tour (<see cref="NoterEcriture"/>) reste apres la phrase de l'agent, notee a la fin du tour.
    /// Rend le numero de la conversation pour l'agent, ou null s'il n'y avait rien a noter.
    /// </summary>
    public static int? Noter(string fil, string? ecran, IReadOnlyList<MessageEchange> messages)
    {
        if (messages.Count == 0) return null;
        return FichierPartage.Modifier<ConversationJarvitel, int>(Chemin, Options, liste =>
        {
            Numeroter(liste);
            var i = liste.FindIndex(e => e.Fil == fil);
            var numero = i < 0 ? Suivant(liste) : liste[i].Numero;
            var ranges = (i < 0 ? messages : liste[i].Messages.Concat(messages)).OrderBy(m => m.Instant).ToArray();
            if (i < 0) liste.Add(new ConversationJarvitel(fil, ecran ?? string.Empty, ranges[0].Instant, ranges[^1].Instant, ranges, numero));
            else liste[i] = liste[i] with
            {
                // Un echange ouvert par une ecriture (premier message de l'agent encore en cours) prend l'ecran de sa phrase.
                Ecran = liste[i].Ecran.Length == 0 ? ecran ?? string.Empty : liste[i].Ecran,
                Debut = ranges[0].Instant, Dernier = ranges[^1].Instant, Messages = ranges,
            };
            if (liste.Count > EchangesAuPlus)
            {
                var gardes = liste.OrderByDescending(e => e.Dernier).Take(EchangesAuPlus).ToList();
                liste.Clear();
                liste.AddRange(gardes);
            }
            return numero;
        });
    }

    /// <summary>
    /// Note dans la conversation du fil <paramref name="fil"/> une ecriture que l'agent a confirmee et que Jarvitel a jouee :
    /// <see cref="MessageEchange.Ecriture"/>, son heure, le resume de la carte et le resultat (Pont/PorteJarvitel.cs, a la fin de
    /// l'execution). Ce qui a ete ecrit dans RIG se relit ainsi dans « Conversations », a sa place dans l'echange.
    /// </summary>
    public static void NoterEcriture(string fil, MessageEchange ecriture)
    {
        if (ecriture.De != MessageEchange.Ecriture) throw new ArgumentException("Seule une écriture se note ici.", nameof(ecriture));
        Noter(fil, null, [ecriture]);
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
