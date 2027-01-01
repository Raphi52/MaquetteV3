namespace ParcoursCompletCheck;

/// <summary>
/// Le Jeu d'une sonde en DEUX TEMPS : la structure (tables créées si absentes, colonnes ajoutées si manquantes), puis les données. SQL Server
/// compile un lot entier avant de le jouer : un INSERT qui nomme une colonne qu'un ALTER du même lot vient d'ajouter est refusé (erreur 207,
/// mesuré par les jeux de tests/EcransGeneresBaseCheck, d'où leurs « EXEC sp_executesql »). Les données passent donc par sp_executesql, qui
/// les compile APRÈS la structure, avec le paramètre @aujourdhui du banc ; leurs apostrophes sont doublées ici, pas à la main.
/// Lot 11 du plan « RIG v3 complet, mesuré par le banc du parcours complet » (28/11/2026).
/// </summary>
internal static class JeuSonde
{
    /// <summary>Le lot <paramref name="structure"/>, puis <paramref name="donnees"/> jouées par sp_executesql (paramètre @aujourdhui).</summary>
    internal static string EnDeuxTemps(string structure, string donnees)
        => $"{structure}\nEXEC sp_executesql N'{donnees.Replace("'", "''")}', N'@aujourdhui datetime', @aujourdhui = @aujourdhui;";

    /// <summary>Ce qu'il faut autour d'une demande (rcs.Demande) pour en créer une (EditionsV2, CreationV2) : l'affaire et le compteur des numéros.</summary>
    internal const string Demandes = """
        IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'DMD')
            INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(@aujourdhui), 'LAQC', 2, 'D', 5, 1);
        IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'ARRD') INSERT INTO num.Compteur (Type, Annee, Jour, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), 'LAQC', 2, 'A', 5, 1);
        """;
}
