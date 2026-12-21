using RigV3.Serveur.Import;

namespace RigV3.Serveur.Socle.EcransGeneres;

/// <summary>
/// Une liste de reference saisie par son code (les combos de RIG v2, Outils.makeSqlStandard) : sa table, sa colonne du code, sa
/// colonne « utilisable en saisie », et le nom de la liste que les messages montrent (celui de RIG v2, que l'agent connait).
/// Table et colonnes sont des constantes du code, jamais une saisie.
///
/// Deux formes pendant la reconstruction du modele (plan-ed72ac5b) : une liste encore en v2.* (<see cref="V2"/>), et une liste
/// du domaine des referentiels (<see cref="Referentiel"/>, REF-001), dont les colonnes viennent de la correspondance de l'import
/// (<see cref="Referentiels"/>) : le nom de colonne V2 « R_&lt;PREFIXE&gt;_VALEUR » n'existe plus dans ref.*.
/// </summary>
internal sealed record ListeDeCodes(string Table, string Code, string Saisie, string Nom)
{
    /// <summary>Une liste encore en v2.* : R_&lt;PREFIXE&gt;_VALEUR et R_&lt;PREFIXE&gt;_UTILISABLE_SAISIE.</summary>
    public static ListeDeCodes V2(string table, string prefixe) => new(table, $"{prefixe}_VALEUR", $"{prefixe}_UTILISABLE_SAISIE", table[3..]);

    /// <summary>La liste du domaine des referentiels qui reprend la table <paramref name="tableV2"/> de RIG v2 (ex. « PAYS » : ref.Pays,
    /// Code, EstUtilisableEnSaisie). Une table hors du domaine, ou sans colonne de saisie, est une faute du code : refusee.</summary>
    public static ListeDeCodes Referentiel(string tableV2)
    {
        var t = Referentiels.DeV2(tableV2) ?? throw new ArgumentException($"{tableV2} n'est pas une table du domaine des referentiels.", nameof(tableV2));
        const string valeur = "_VALEUR";
        if (!t.CleV2.EndsWith(valeur, StringComparison.Ordinal))
            throw new ArgumentException($"{tableV2} n'est pas une liste de codes (cle {t.CleV2}).", nameof(tableV2));
        var saisie = t.ColonneV3(t.CleV2[..^valeur.Length] + "_UTILISABLE_SAISIE")
            ?? throw new ArgumentException($"{tableV2} n'a pas de colonne « utilisable en saisie ».", nameof(tableV2));
        return new(t.Cible, t.ColonneV3(t.CleV2)!, saisie, tableV2);
    }
}
