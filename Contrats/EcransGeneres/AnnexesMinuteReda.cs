namespace RigV3.Contrats.EcransGeneres;

/// <summary>Les PDF judiciaires dans leur ordre d'impression. Le poste connaît la dernière page du jugement
/// seulement après l'export Word. X et Y sont mesurés en points depuis le coin supérieur gauche de l'A4.</summary>
public sealed record AnnexesMinuteReda(IReadOnlyList<byte[]> Pieces, string Prefixe, int X, int Y, string Police, int Taille);
