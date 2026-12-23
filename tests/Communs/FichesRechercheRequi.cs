namespace RigV3.Bancs;

/// <summary>
/// Les établissements de RIG v2 que la recherche des « Réquisitions » lit (Serveur/Socle/EcransMain/RechercheEntreprisesRequi.cs), réduits à ses colonnes et
/// aux types de RIG_DEV : créés si absents, une colonne qui manque à la table d'un autre jeu est ajoutée, vide. Un lot SQL qui les remplit part après. Les noms
/// d'un inscrit, d'un non-inscrit et d'un dirigeant se posent dans jeu.* (LiensDuJeu.cs).
/// </summary>
internal static class FichesRechercheRequi
{
    private static readonly (string Table, string Colonnes)[] Tables =
    [
        ("ETABLISSEMENT", "ETBLS_ID_ETBLS int, ETBLS_ID_DSRCS int, ETBLS_ID_NINSC int, ETBLS_ID_ADRBS int, ETBLS_ID_ACTVT int, ETBLS_TYPE_ADRESSE varchar(10), ETBLS_NUM_ORDRE int, ETBLS_SUPPRIME bit, ETBLS_ENSEIGNE varchar(512), ETBLS_NOM_COMMERCIAL varchar(512)"),
        ("ACTIVITE", "ACTVT_ID_ACTVT int, ACTVT_ACTIVITE_DECLAREE varchar(200)"),
    ];

    internal static string Creer => string.Join("\n", Tables.SelectMany(t => t.Colonnes.Split(", ")
        .Select(c => $"IF COL_LENGTH('v2.{t.Table}', '{c.Split(' ')[0]}') IS NULL ALTER TABLE v2.{t.Table} ADD {c} NULL;")
        .Prepend($"IF OBJECT_ID('v2.{t.Table}') IS NULL CREATE TABLE v2.{t.Table} ({t.Colonnes});"))) + "\n";

    internal static string Oter => $"DROP TABLE {string.Join(", ", Tables.Select(t => "v2." + t.Table))}";
}
