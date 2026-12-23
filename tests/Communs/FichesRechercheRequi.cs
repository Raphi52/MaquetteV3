namespace RigV3.Bancs;

/// <summary>
/// Les fiches de RIG v2 que la recherche des « Réquisitions » lit (Serveur/Socle/EcransMain/RechercheEntreprisesRequi.cs), réduites à ses colonnes et
/// aux types de RIG_DEV : créées si absentes, une colonne qui manque à la table d'un autre jeu est ajoutée, vide. Un lot SQL qui les remplit part après.
/// </summary>
internal static class FichesRechercheRequi
{
    private static readonly (string Table, string Colonnes)[] Tables =
    [
        ("INSCRIT_PM", "INSPM_ID_DSRCS int, INSPM_DENOMINATION_USAGE varchar(255), INSPM_DENOMINATION_ABREGEE varchar(255), INSPM_SIGLE varchar(128), INSPM_ENSEIGNE_GENERALE varchar(255), INSPM_NOM_COMMERCIAL varchar(255)"),
        ("INSCRIT_PP", "INSPP_ID_DSRCS int, INSPP_PATRONYME varchar(70), INSPP_NOM_USAGE varchar(70), INSPP_PRENOM_USAGE varchar(70), INSPP_PRENOMS_ETAT_CIVIL varchar(70)"),
        ("ETABLISSEMENT", "ETBLS_ID_ETBLS int, ETBLS_ID_DSRCS int, ETBLS_ID_NINSC int, ETBLS_ID_ADRBS int, ETBLS_ID_ACTVT int, ETBLS_TYPE_ADRESSE varchar(10), ETBLS_NUM_ORDRE int, ETBLS_SUPPRIME bit, ETBLS_ENSEIGNE varchar(512), ETBLS_NOM_COMMERCIAL varchar(512)"),
        ("ACTIVITE", "ACTVT_ID_ACTVT int, ACTVT_ACTIVITE_DECLAREE varchar(200)"),
        ("DIRIGEANT", "DRGNT_ID_DRGNT int, DRGNT_ID_DSRCS int, DRGNT_ID_NINSC int"),
        ("DIRIGEANT_PP", "DRGPP_ID_DRGNT int, DRGPP_PATRONYME varchar(70), DRGPP_PRENOMS_ETAT_CIVIL varchar(70), DRGPP_NOM_USAGE varchar(70), DRGPP_PRENOM_USAGE varchar(70), DRGPP_PSEUDONYME varchar(35), DRGPP_SURNOM varchar(35)"),
        ("DIRIGEANT_PM", "DRGPM_ID_DRGNT int, DRGPM_DENOMINATION_USAGE varchar(255), DRGPM_SIGLE varchar(35)"),
    ];

    /// <summary>Le non-inscrit : sa table décide seule que la recherche les lit ; ses noms ne s'ajoutent que là où elle existe.</summary>
    private const string NonInscrit = "NINSC_DENOMINATION varchar(255), NINSC_SIGLE varchar(128), NINSC_ENSEIGNE_GENERALE varchar(255), NINSC_NOM_USAGE varchar(70), NINSC_PATRONYME varchar(70), NINSC_PRENOMS varchar(70)";

    internal static string Creer => string.Join("\n", Tables.SelectMany(t => t.Colonnes.Split(", ")
        .Select(c => $"IF COL_LENGTH('v2.{t.Table}', '{c.Split(' ')[0]}') IS NULL ALTER TABLE v2.{t.Table} ADD {c} NULL;")
        .Prepend($"IF OBJECT_ID('v2.{t.Table}') IS NULL CREATE TABLE v2.{t.Table} ({t.Colonnes});"))
        .Concat(NonInscrit.Split(", ").Select(c => $"IF OBJECT_ID('v2.NON_INSCRIT') IS NOT NULL AND COL_LENGTH('v2.NON_INSCRIT', '{c.Split(' ')[0]}') IS NULL ALTER TABLE v2.NON_INSCRIT ADD {c} NULL;"))) + "\n";

    internal static string Oter => $"DROP TABLE {string.Join(", ", Tables.Select(t => "v2." + t.Table))}";
}
