namespace RigV3.Bancs;

/// <summary>
/// UNE FACTURE, SES LIGNES, UN ENCAISSEMENT, SA VENTILATION, DANS UN JEU (lot 7 du plan-ed72ac5b, 31/12/2026 ; FAC-006) : jeu.Facture, jeu.LigneFacture, jeu.Encaissement, jeu.Ventilation, jeu.FraisAFacturer,
/// jeu.EncaissementRejete, jeu.ReversementInpi, jeu.PaiementEnLigne et jeu.Lettrage, aux colonnes de leur table fac.*, s'ecrivent comme les tables <see cref="Simples"/> : sans SET IDENTITY_INSERT, l'agent par son numero
/// de RIG v2. jeu.FraisAFacturer.IdNonInscrit : le numero V2 du non-inscrit, a la place de son dossier. Une piece nomme son client, son payeur, son affaire, sa facture : ceux que le jeu n'a pas poses
/// entrent vides (<see cref="PiecesNommees"/>), comme l'affaire d'une demande.
/// </summary>
internal static partial class LiensDuJeu
{
    // Des proprietes, pas des champs : l'ordre d'initialisation des champs d'une classe en plusieurs fichiers n'est pas garanti.
    private static (string V2, string V3)[] LesPieces =>
        [("FACTURE", "Facture"), ("ARTICLE_UTILISE", "LigneFacture"), ("ENCAISSEMENT", "Encaissement"), ("VENTILATION", "Ventilation"), ("RECLAMATION_REFUS_A_FACTURER", "FraisAFacturer"), ("LETTRAGE", "Lettrage"),
            ("INPI_REVERSEMENTS", "ReversementInpi"), ("TRANSACTION_BANQUE", "PaiementEnLigne"), ("ENCAISSEMENT_RECUS_REJETES", "EncaissementRejete")];

    /// <summary>Celles qu'un banc recopie de RIG v2 telles quelles : jeu.FactureV2, jeu.LigneFactureV2...</summary>
    private static (string V2, string V3)[] PiecesDeV2 => [.. LesPieces.Take(4)];

    /// <summary>La vue et le declencheur d'une piece : ceux d'une table <see cref="Simples"/>, dans fac ; une facture deja la se reconnait a son numero.</summary>
    private static string VueDeLaPiece(string table) => EcrireSimple("fac", table)
        .Replace("/*avant*/", table switch
        {
            "Facture" => "UPDATE l SET Id = t.Id FROM #lFacture AS l JOIN fac.Facture AS t ON t.NumeroFacture = l.NumeroFacture WHERE l.Id IS NULL;" +
                         // Sans date dans le jeu : aucune cloture ni liste par date ne la propose, comme une facture sans date de RIG v2.
                         "UPDATE #lFacture SET DateFacture = ''18000101'', DateComptabilisation = ISNULL(DateComptabilisation, ''18000101'') WHERE DateFacture IS NULL;",
            "FraisAFacturer" => "UPDATE l SET IdDossier = n.Id FROM #lFraisAFacturer AS l JOIN rcs.Dossier AS n ON n.NumeroNonInscrit = l.IdNonInscrit;",
            _ => "",
        }, StringComparison.Ordinal)
        .Replace("/*enplus*/", table == "FraisAFacturer" ? ", CAST(NULL AS int) AS IdNonInscrit" : "", StringComparison.Ordinal);

    /// <summary>Ce qu'une piece nomme sans que le jeu l'ait pose entre vide : sa facture, son encaissement, son client, son payeur, son affaire, son arrivee.</summary>
    private const string PiecesNommees = """
        IF OBJECT_ID(N'jeu.Facture') IS NOT NULL
        BEGIN
            INSERT INTO jeu.Facture (NumeroFacture, IdClient, DateFacture, DateComptabilisation) SELECT x.NumeroFacture, MAX(x.IdClient), '18000101', '18000101' -- deja comptabilisee : aucun ecran de cloture ne la propose
            FROM (SELECT NumeroFacture, IdClient FROM fac.LigneFacture UNION ALL SELECT NumeroFacture, NULL FROM fac.FraisAFacturer UNION ALL SELECT NumeroFacture, IdClient FROM fac.Lettrage) AS x
            WHERE x.NumeroFacture IS NOT NULL AND NOT EXISTS (SELECT 1 FROM fac.Facture AS f WHERE f.NumeroFacture = x.NumeroFacture) GROUP BY x.NumeroFacture;
            INSERT INTO jeu.Encaissement (Id) SELECT DISTINCT x.IdEncaissement FROM (SELECT IdEncaissement FROM fac.Ventilation UNION SELECT IdEncaissement FROM fac.ReversementInpi) AS x
            WHERE x.IdEncaissement IS NOT NULL AND NOT EXISTS (SELECT 1 FROM fac.Encaissement AS e WHERE e.Id = x.IdEncaissement);
            INSERT INTO jeu.Client (Id, Abrege, Nom) SELECT x.IdClient, CONCAT(N'JEU', x.IdClient), N''
            FROM (SELECT IdClient FROM fac.Facture UNION SELECT IdClient FROM fac.LigneFacture UNION SELECT IdClient FROM fac.Ventilation UNION SELECT IdClient FROM fac.Lettrage UNION SELECT IdClient FROM fac.EncaissementRejete) AS x
            WHERE x.IdClient IS NOT NULL AND NOT EXISTS (SELECT 1 FROM fac.Client AS c WHERE c.Id = x.IdClient);
            INSERT INTO jeu.Payeur (Id, Abrege, Libelle) SELECT x.IdPayeur, CONCAT(N'JEU', x.IdPayeur), N'' FROM (SELECT IdPayeur FROM fac.Facture UNION SELECT IdPayeur FROM fac.Ventilation) AS x
            WHERE x.IdPayeur IS NOT NULL AND NOT EXISTS (SELECT 1 FROM fac.Payeur AS p WHERE p.Id = x.IdPayeur);
            INSERT INTO jeu.Affaire (Id) SELECT x.IdAffaire FROM (SELECT IdAffaire FROM fac.LigneFacture UNION SELECT IdAffaire FROM fac.Ventilation UNION SELECT IdAffaire FROM fac.Lettrage UNION SELECT IdAffaire FROM fac.EncaissementRejete) AS x
            WHERE x.IdAffaire IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rcs.Affaire AS a WHERE a.Id = x.IdAffaire);
            INSERT INTO jeu.Arrivee (Id) SELECT DISTINCT e.IdArrivee FROM fac.Encaissement AS e WHERE e.IdArrivee IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rcs.Arrivee AS a WHERE a.Id = e.IdArrivee);
            INSERT INTO jeu.Demande (Id, NumeroDemande, Etat) SELECT x.IdDemande, CONCAT(N'JEU', x.IdDemande), N'X' -- supprimee : aucune liste ne la propose
            FROM (SELECT IdDemande FROM fac.FraisAFacturer UNION SELECT IdDemande FROM fac.ReversementInpi UNION SELECT IdDemande FROM fac.PaiementEnLigne) AS x
            WHERE x.IdDemande IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rcs.Demande AS d WHERE d.Id = x.IdDemande);
        END;

        """;
}
