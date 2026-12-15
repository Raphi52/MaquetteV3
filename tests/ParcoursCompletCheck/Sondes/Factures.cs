using System.Globalization;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Factures » (PROC_FACTURE, Pont/EcranFactures.cs) : « Valider » la facture d'une demande TARIFÉE (CreateFactureFromTarification puis
/// Facture.Sauve de RIG v2 ; écriture : Serveur/Socle/EcransMain/EcritureFactures.cs), joué par le pont (ValiderFactureAsync) puis relu par
/// le pont (DemandeDeAsync : la demande du dossier porte maintenant SA facture et ses articles) ; montants comparés à un SELECT de la
/// facture écrite (TTC et TVA de Facture.Sauve, :776-788) ; le jumeau refusé : une seconde facture sur la même demande.
///
/// LE JEU : la structure comptable commune (JeuComptable), le client en compte S12COMPTA, l'affaire 4200101 et sa demande S12F0000001
/// (numéro indicatif S12-FACT, celui que l'écran reçoit comme dossier), trois articles tarifés non facturés : un émolument (100,00 HT,
/// TVA 20 %), un débours BODACC (50,00, sans TVA) et une formalité de 1,25 HT à 10 % -- TVA 0,125 : la somme des TVA (20,125) tombe pile
/// sur un demi-centime, que RIG v2 arrondit AU PAIR (Math.Round(x, 2), Facture.cs:786 : 20,12), pas au-dessus (20,13). Facture attendue :
/// TVA 20,12, TTC 171,37 ; un arrondi « au-dessus » rend 20,13 / 171,38 et la sonde reste rouge (constaté le 29/11/2026 avant la
/// correction d'EcritureFactures.cs). Lot 12 du plan « RIG v3 complet, mesuré par le banc du parcours complet » (28/11/2026).
/// fix-ok: mesuré le 29/11/2026, RIGV3_PARCOURS=PROC_FACTURE avant correction : « SELECT : TTC 171.38, TVA 20.13 » -- l'écriture
/// arrondissait AwayFromZero, RIG v2 au pair (Facture.cs:786) ; cette sonde porte le cas qui les distingue.
/// </summary>
public sealed class SondeFactures : ISondeEcran
{
    private const string Dossier = "S12-FACT", Demande = "S12F0000001";

    public string Code => "PROC_FACTURE";

    /// <summary>La pause de la preuve en image (JeuComptable.PauseCaptureAsync), AVANT le geste : le premier des gestes comptables du banc,
    /// la base porte alors les données de toutes les sondes du lot 12, aucune encore écrite (la demande S12F0000001 sans facture).</summary>
    public const string VariablePause = "RIGV3_SONDE_FACTURE_PAUSE";

    public string? Jeu => JeuSonde.EnDeuxTemps(JeuComptable.Structure, JeuComptable.Donnees + $"""
        INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE) VALUES (4200101, @aujourdhui, 'SONDE 12 FACTURATION');
        INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_ID_AFFRE, DMND_NUM_INDICATIF, DMND_NOM)
        VALUES (4200101, '{Demande}', 'V', 'IMM', @aujourdhui, 4200101, '{Dossier}', 'SONDE 12 FACTURATION');
        INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_CODE_ARTICLE, ARTUT_LIBELLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT, ARTUT_TAUX_TVA, ARTUT_MONTANT_BODACC,
                                        ARTUT_MONTANT_INPI, ARTUT_MONTANT_AUTRE, ARTUT_MONTANT_TTC, ARTUT_ID_AFFRE, ARTUT_ID_CLIEN, ARTUT_NUM_DEMANDE, ARTUT_DATE_CREATION)
        VALUES (4200101, 'S12EMOL', 'Emolument de la sonde 12', 1, 100.00, 20, 0, 0, 0, 120.00, 4200101, {JeuComptable.Client}, '{Demande}', @aujourdhui),
               (4200102, 'S12BODACC', 'Débours BODACC de la sonde 12', 1, 0, 0, 50.00, 0, 0, 50.00, 4200101, {JeuComptable.Client}, '{Demande}', @aujourdhui),
               (4200103, 'S12FORM', 'Formalité de la sonde 12', 1, 1.25, 10, 0, 0, 0, 1.38, 4200101, {JeuComptable.Client}, '{Demande}', @aujourdhui);
        """);

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        await JeuComptable.PauseCaptureAsync(c, VariablePause, $"dossier={Dossier}");
        var client = c.ClientDe(JeuComptable.Agent);
        var avant = await EcranFactures.DemandeDeAsync(client, c.Greffe, Dossier);
        if (avant is not { Mode: "serveur", Numero: Demande, Facture: "" } || avant.Articles is not { Length: 3 })
            return new(false, false, $"la demande {Dossier} ne se lit pas tarifée par le pont ({avant?.Mode}, facture « {avant?.Facture} », {avant?.Articles?.Length} article(s))");

        var r = await EcranFactures.ValiderFactureAsync(client, c.Greffe, avant.Numero);
        if (!r.Fait || r.Ids is not [var numero]) return new(false, false, $"Valider la facture de {Demande} : refusé « {r.Message} »");

        var relue = await EcranFactures.DemandeDeAsync(client, c.Greffe, Dossier);
        var ttc = await c.Valeur($"SELECT CAST(FACTU_MONTANT_TTC AS decimal(19, 2)) FROM v2.FACTURE WHERE FACTU_NUMERO_FACTURE = '{numero}'");
        var tva = await c.Valeur($"SELECT CAST(FACTU_MONTANT_TVA AS decimal(19, 2)) FROM v2.FACTURE WHERE FACTU_NUMERO_FACTURE = '{numero}'");
        var rattaches = await c.Valeur($"SELECT COUNT(*) FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUMERO_FACTURE = '{numero}'");
        // Les TTC des articles (ceux de la tarification : 120,00 + 50,00 + 1,38) relus par le pont, comparés à leur SELECT.
        var ttcArticles = await c.Valeur($"SELECT CAST(SUM(ARTUT_MONTANT_TTC) AS decimal(19, 2)) FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUMERO_FACTURE = '{numero}'");
        var ttcRelu = relue?.Articles?.Sum(a => a.Ttc) ?? -1m;
        // NF525 (lot 22 du plan-0b5d53ce) : la facture écrite avec ses articles entre UNE fois dans la file FILE_TRAITEMENT que
        // trg_AfterInsertFacture de RIG v2 remplit (FACTURE.sql, « @Cpt <> 0 » : au base.Sauve qui suit SaveArticleUtilise, Facture.cs:1092-1115).
        var file = await c.Valeur($"SELECT COUNT(*) FROM v2.FILE_TRAITEMENT WHERE TABLE_SOURCE = 'FACTURE' AND ID_DOCUMENT = '{numero}' AND STATUT = 0");
        var jumeau = await EcranFactures.ValiderFactureAsync(client, c.Greffe, avant.Numero);
        var preuve = $"facture n°{numero} relue par le pont sur {Dossier} ({relue?.Articles?.Length} article(s), {ttcRelu.ToString("0.00", CultureInfo.InvariantCulture)} TTC) ; " +
                     $"SELECT : TTC {ttc}, TVA {tva}, {rattaches} article(s) rattaché(s), {file} ligne(s) dans la file NF525 ; seconde facture refusée « {jumeau.Message} »";
        return relue is { Mode: "serveur" } && relue.Facture == numero && relue.Articles is { Length: 3 } && ttc == "171.37" && tva == "20.12"
               && rattaches == "3" && ttcArticles == "171.38" && ttcRelu.ToString("0.00", CultureInfo.InvariantCulture) == ttcArticles
               && file == "1" && !jumeau.Fait && numero.StartsWith("V3-", StringComparison.Ordinal)
            ? new(true, true, $"Valider la facture fait (« {r.Message} ») : {preuve}")
            : new(true, false, $"Valider la facture rendu fait, mais relu faux : {preuve}");
    }
}
