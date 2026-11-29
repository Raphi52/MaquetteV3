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
/// (numéro indicatif S12-FACT, celui que l'écran reçoit comme dossier), deux articles tarifés non facturés : un émolument (100,00 HT,
/// TVA 20 %) et un débours BODACC (50,00, sans TVA). Facture attendue : TVA 20,00, TTC 170,00. Lot 12 du plan « RIG v3 complet, mesuré par
/// le banc du parcours complet » (28/11/2026).
/// </summary>
public sealed class SondeFactures : ISondeEcran
{
    private const string Dossier = "S12-FACT", Demande = "S12F0000001";

    public string Code => "PROC_FACTURE";

    public string? Jeu => JeuSonde.EnDeuxTemps(JeuComptable.Structure, JeuComptable.Donnees + $"""
        INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE) VALUES (4200101, @aujourdhui, 'SONDE 12 FACTURATION');
        INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_ID_AFFRE, DMND_NUM_INDICATIF, DMND_NOM)
        VALUES (4200101, '{Demande}', 'V', 'IMM', @aujourdhui, 4200101, '{Dossier}', 'SONDE 12 FACTURATION');
        INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_CODE_ARTICLE, ARTUT_LIBELLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT, ARTUT_TAUX_TVA, ARTUT_MONTANT_BODACC,
                                        ARTUT_MONTANT_INPI, ARTUT_MONTANT_AUTRE, ARTUT_MONTANT_TTC, ARTUT_ID_AFFRE, ARTUT_ID_CLIEN, ARTUT_NUM_DEMANDE, ARTUT_DATE_CREATION)
        VALUES (4200101, 'S12EMOL', 'Emolument de la sonde 12', 1, 100.00, 20, 0, 0, 0, 120.00, 4200101, {JeuComptable.Client}, '{Demande}', @aujourdhui),
               (4200102, 'S12BODACC', 'Débours BODACC de la sonde 12', 1, 0, 0, 50.00, 0, 0, 50.00, 4200101, {JeuComptable.Client}, '{Demande}', @aujourdhui);
        """);

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var client = c.ClientDe(JeuComptable.Agent);
        var avant = await EcranFactures.DemandeDeAsync(client, c.Greffe, Dossier);
        if (avant is not { Mode: "serveur", Numero: Demande, Facture: "" } || avant.Articles is not { Length: 2 })
            return new(false, false, $"la demande {Dossier} ne se lit pas tarifée par le pont ({avant?.Mode}, facture « {avant?.Facture} », {avant?.Articles?.Length} article(s))");

        var r = await EcranFactures.ValiderFactureAsync(client, c.Greffe, avant.Numero);
        if (!r.Fait || r.Ids is not [var numero]) return new(false, false, $"Valider la facture de {Demande} : refusé « {r.Message} »");

        var relue = await EcranFactures.DemandeDeAsync(client, c.Greffe, Dossier);
        var ttc = await c.Valeur($"SELECT CAST(FACTU_MONTANT_TTC AS decimal(19, 2)) FROM v2.FACTURE WHERE FACTU_NUMERO_FACTURE = '{numero}'");
        var tva = await c.Valeur($"SELECT CAST(FACTU_MONTANT_TVA AS decimal(19, 2)) FROM v2.FACTURE WHERE FACTU_NUMERO_FACTURE = '{numero}'");
        var rattaches = await c.Valeur($"SELECT COUNT(*) FROM v2.ARTICLE_UTILISE WHERE ARTUT_NUMERO_FACTURE = '{numero}'");
        var ttcRelu = relue?.Articles?.Sum(a => a.Ttc) ?? -1m;
        var jumeau = await EcranFactures.ValiderFactureAsync(client, c.Greffe, avant.Numero);
        var preuve = $"facture n°{numero} relue par le pont sur {Dossier} ({relue?.Articles?.Length} article(s), {ttcRelu.ToString("0.00", CultureInfo.InvariantCulture)} TTC) ; " +
                     $"SELECT : TTC {ttc}, TVA {tva}, {rattaches} article(s) rattaché(s) ; seconde facture refusée « {jumeau.Message} »";
        return relue is { Mode: "serveur" } && relue.Facture == numero && relue.Articles is { Length: 2 } && ttc == "170.00" && tva == "20.00"
               && rattaches == "2" && ttcRelu == 170.00m && !jumeau.Fait && numero.StartsWith("V3-", StringComparison.Ordinal)
            ? new(true, true, $"Valider la facture fait (« {r.Message} ») : {preuve}")
            : new(true, false, $"Valider la facture rendu fait, mais relu faux : {preuve}");
    }
}
