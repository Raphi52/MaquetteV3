namespace RigV3.Serveur.Import;

/// <summary>La conversion des requêtes rangées (Serveur/Import/RequetesRangees.cs) reconnaît les requêtes des éditions, donc tient au serveur ; cet outil ne lit que la correspondance des tables et
/// des colonnes, sans convertir une valeur : il n'en a que le nom.</summary>
internal static class RequetesRangees
{
    public static readonly Conversion EnForme = new("la requete SQL de RIG v2 devient ce qu'elle dit (RequetesRangees)", "{0}");
}
