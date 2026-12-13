using System.Text.Json.Serialization;

namespace RigV3.Contrats.Socle;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DecisionJarvitel(string Suivi, int Revision, string Action, string Texte)
{
    public const string Route = "/socle/supervision/jarvitel";
    public const string Repondre = "Repondre", Trancher = "Trancher", Refuser = "Refuser", Preciser = "Preciser";
}

// Les propositions sont des explications. Aucune valeur n'est interprétée comme une commande.
public sealed record OptionJarvitel(string Choix, string Consequence);
public sealed record ConseilJarvitel(OptionJarvitel[] Options, string? Recommandation = null);

// Mesures du reçu contrôlé par SuivisJarvitel, au moment de la livraison ou de la restauration.
public sealed record ControleJarvitel(string Commande, int Code, string Empreinte);
public sealed record LivraisonJarvitel(string Pilote, string Preuve, string Version, string? Servie,
    ControleJarvitel[] Commandes);

// Projection de supervision : ni jeton de réservation, ni paramètres de l'essai, ni compte du déclarant.
public sealed record InterventionJarvitel(string Suivi, int Revision, string? Greffe, OrigineJarvitel Origine,
    EtatJarvitel Etat, MessageJarvitel[] Messages, TraceJarvitel[] Carnet);
