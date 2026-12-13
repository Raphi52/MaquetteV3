using System.Text.Json.Serialization;

namespace RigV3.Contrats.Socle;

/// <summary>Le pilote local est optatif. Même dossier dédié dans les processus de l'essai.</summary>
public static class RoutesJarvitel
{
    public const string Variable = "RIGV3_JARVITEL";
    public const string Fils = "/socle/{greffe}/jarvitel";
    public const string Fil = Fils + "/{suivi}";

    public static string Pour(string greffe, string? suivi = null)
        => Fils.Replace("{greffe}", Uri.EscapeDataString(greffe)) +
           (suivi is null ? "" : "/" + Uri.EscapeDataString(suivi));

    public static bool CompteDeTest(string? compte)
        => compte is { Length: > 5 and <= 35 } && compte.StartsWith("banc.", StringComparison.OrdinalIgnoreCase);
}

[JsonConverter(typeof(JsonStringEnumConverter<EtatJarvitel>))]
public enum EtatJarvitel { Attente, Analyse, Correction, Tests, ADecider, LivreVerifie, Echec, RetourArriere, Refuse }

[JsonConverter(typeof(JsonStringEnumConverter<OrigineJarvitel>))]
public enum OrigineJarvitel { Signalement, Detection }

[JsonConverter(typeof(JsonStringEnumConverter<SourceJarvitel>))]
public enum SourceJarvitel { Declarant, Jarvitel }

// Seuls ces trois objets traversent le pont du déclarant. Aucune identité ni transition dans une demande.
public sealed record ComplementJarvitel(int Revision, string Texte);
public sealed record MessageJarvitel(DateTimeOffset Instant, SourceJarvitel Source, string Texte);
public sealed record EchangeJarvitel(string Suivi, int Revision, EtatJarvitel Etat, MessageJarvitel[] Messages);

// Interne. Le carnet contient aussi les changements d'état sans message public.
public sealed record TraceJarvitel(DateTimeOffset Instant, int Revision, EtatJarvitel Etat, string Auteur, string Motif)
{
    public string? Action { get; init; }
    public ConseilJarvitel? Conseil { get; init; }
    public LivraisonJarvitel? Livraison { get; init; }
}
public sealed record ReservationJarvitel(string Suivi, int Revision, Guid Jeton, DateTimeOffset Expiration);
public sealed record PreuveJarvitel(string Suivi, int Revision, string Pilote, string Essai, string Preuve);
// Seules des empreintes relient les parcours SOC-017 aux sessions. Le premier fil est celui du
// travail courant (DossierJarvitel.Messages). Les autres gardent leur échange à part.
public sealed record OccurrenceJarvitel(long Id, string Parcours);
public sealed record FilIncidentJarvitel(string Suivi, string Destinataire, MessageJarvitel[] Messages);
public sealed record IncidentJarvitel(string Signature, string Version, OccurrenceJarvitel[] Erreurs, FilIncidentJarvitel[] Fils)
{
    public int Occurrences => Erreurs.Length;
}

public sealed record DossierJarvitel(string Suivi, string? Compte, string? Greffe, OrigineJarvitel Origine,
    int Revision, EtatJarvitel Etat, MessageJarvitel[] Messages, TraceJarvitel[] Carnet,
    ReservationJarvitel? Reservation, PreuveJarvitel[] Preuves)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IncidentJarvitel? Incident { get; init; }
}
