namespace RigV3Desktop.Pont;

/// <summary>
/// La phrase « Démonstration » des gestes, seule dans son fichier, comme Pont/JSInvokable.cs : les ecrans faits main la disent
/// aussi (EcranActesBase...), et un banc de tests/ qui compile un Pont/&lt;NomEcran&gt;.cs a part l'inclut sans tirer le reste
/// du pont des ecrans generes (leurs descripteurs, le menu).
/// </summary>
public static partial class EcranGenere
{
    /// <summary>La phrase de tout geste qui n'ecrit rien faute d'ecrivain ou de serveur (web/src/ecrans/formes/commun.tsx,
    /// DEMONSTRATION).</summary>
    public const string Demonstration = "Démonstration : rien n’est enregistré";
}
