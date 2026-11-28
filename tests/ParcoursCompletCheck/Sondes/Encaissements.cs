using System.Globalization;
using System.IO;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Encaissements » (PROC_ENCAISS, Pont/EcranEncaissements.cs) : « Valider » la saisie d'un encaissement de RIG v2 (PROC_ENCAISS.
/// DoSauveBeforeEtape, Encaissement.Sauve ; écriture : Serveur/Socle/EcransMain/EcritureEncaissements.cs), joué par le pont
/// (EnregistrerAsync) puis relu par le pont : l'encaissement de départ du dossier (DepartAsync, Affaire.GetSolde de RIG v2) ne doit plus que
/// le reste. Montants comparés à un SELECT de l'encaissement et de ses ventilations ; le jumeau refusé : une ventilation qui ne fait pas
/// le montant (« La somme des ventilations déclarées n'est pas égale au montant de l'encaissement », OPE_VENTILATIONS.cs:143).
///
/// LE JEU : la structure comptable commune (JeuComptable), le client S12COMPTA, l'affaire 4200201, sa demande S12E0000001 (numéro indicatif
/// S12-ENC) et SA facture S12-ENC-0001 de 240,00 (un article sur l'affaire), créée la veille. Départ attendu : une ventilation de 240,00 ;
/// la sonde en encaisse 100,00 par chèque (mode S12CH) ; relu : 140,00 restent dus. Lot 12 du plan « RIG v3 complet, mesuré par le banc du
/// parcours complet » (28/11/2026).
/// </summary>
public sealed class SondeEncaissements : ISondeEcran
{
    private const string Dossier = "S12-ENC", Facture = "S12-ENC-0001";

    public string Code => "PROC_ENCAISS";

    /// <summary>
    /// PREUVE EN IMAGE (comme Sondes/Cloture.cs, lot 11) : avec RIGV3_SONDE_ENCAISS_PAUSE = un chemin de fichier, la sonde, son geste joué
    /// et relu, y écrit le greffe, la base du banc et l'encaissement, puis ATTEND que le fichier disparaisse (45 min au plus) : un serveur
    /// lancé à part sur la base commune du banc sert alors l'encaissement écrit à l'application. Sans la variable : rien ne change.
    /// </summary>
    // fix-ok: pas un correctif -- la sonde est verte au banc (28/11/2026, parcours-complet.md : PROC_ENCAISS VERT) ; cet ajout est la pause
    // de la preuve en image, la fenetre ne pouvant pas encore saisir un encaissement sur des donnees de base (affaires de JeuDemo).
    public const string VariablePause = "RIGV3_SONDE_ENCAISS_PAUSE";

    private static async Task PauseCaptureAsync(ContexteSonde c, string encaissement)
    {
        if (Environment.GetEnvironmentVariable(VariablePause) is not { Length: > 0 } fichier) return;
        await File.WriteAllTextAsync(fichier, $"greffe={c.Greffe}\nbase={await c.Valeur("SELECT DB_NAME()")}\nencaissement={encaissement}\n");
        Console.WriteLine($"Sonde Encaissements en pause pour une preuve à l'écran (encaissement {encaissement}) : supprimer {fichier} pour reprendre.");
        var fin = DateTime.Now.AddMinutes(45);
        while (File.Exists(fichier) && DateTime.Now < fin) await Task.Delay(1000);
    }

    public string? Jeu => JeuSonde.EnDeuxTemps(JeuComptable.Structure, JeuComptable.Donnees + $"""
        INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE) VALUES (4200201, @aujourdhui, 'SONDE 12 ENCAISSEMENT');
        INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_ID_AFFRE, DMND_NUM_INDICATIF, DMND_NOM)
        VALUES (4200201, 'S12E0000001', 'V', 'IMM', DATEADD(day, -1, @aujourdhui), 4200201, '{Dossier}', 'SONDE 12 ENCAISSEMENT');
        INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_MONTANT_TTC, FACTU_MONTANT_TVA, FACTU_DATE_CREATION, FACTU_ID_CLIEN,
                                FACTU_DESIGNATION_FACTURATION, FACTU_DATE_COMPTABILISATION)
        VALUES ('{Facture}', 'S12E0000001', 240.00, 40.00, DATEADD(day, -1, @aujourdhui), {JeuComptable.Client}, 'PM CLIENT SONDE COMPTA', NULL);
        INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_CODE_ARTICLE, ARTUT_LIBELLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT, ARTUT_TAUX_TVA, ARTUT_MONTANT_BODACC,
                                        ARTUT_MONTANT_INPI, ARTUT_MONTANT_AUTRE, ARTUT_MONTANT_TTC, ARTUT_ID_AFFRE, ARTUT_ID_CLIEN, ARTUT_NUM_DEMANDE,
                                        ARTUT_NUMERO_FACTURE, ARTUT_DATE_CREATION)
        VALUES (4200201, 'S12EMOL', 'Emolument encaissé par la sonde 12', 1, 200.00, 20, 0, 0, 0, 240.00, 4200201, {JeuComptable.Client}, 'S12E0000001',
                '{Facture}', DATEADD(day, -1, @aujourdhui));
        """);

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var client = c.ClientDe(JeuComptable.Agent);
        var depart = await EcranEncaissements.DepartAsync(client, c.Greffe, Dossier);
        if (depart is not { Mode: "serveur", Ventilations: [var v] } || v.Montant != 24000)
            return new(false, false, $"le départ du dossier {Dossier} ne se lit pas par le pont ({depart.Mode}, {depart.Ventilations.Length} ventilation(s), « {depart.Message} »)");

        var jour = c.Jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        EncaissementSaisi Saisie(long ventile) => new(depart.Payeur, JeuComptable.Mode, jour, "BANQUE DE LA SONDE", "CHQ-S12-0001", 10000, "Sonde du parcours",
            v.IdAffaire, [new VentilationSaisie(v.IdAffaire, v.IdClient, ventile)]);
        var jumeau = await EcranEncaissements.EnregistrerAsync(client, c.Greffe, Saisie(9000));
        var r = await EcranEncaissements.EnregistrerAsync(client, c.Greffe, Saisie(10000));
        if (!r.Fait || r.Ids is not [var id]) return new(false, false, $"Valider l'encaissement de 100,00 : refusé « {r.Message} »");

        var relu = await EcranEncaissements.DepartAsync(client, c.Greffe, Dossier);
        var montant = await c.Valeur($"SELECT CAST(ENCMT_MONTANT AS decimal(19, 2)) FROM v2.ENCAISSEMENT WHERE ENCMT_ID_ENCMT = {id}");
        var ventile = await c.Valeur($"SELECT CAST(SUM(VENTI_MONTANT) AS decimal(19, 2)) FROM v2.VENTILATION WHERE VENTI_ID_ENCMT = {id} AND VENTI_ID_AFFRE = {v.IdAffaire} AND VENTI_ID_CLIEN = {v.IdClient}");
        var mode = await c.Valeur($"SELECT ENCMT_MODE_PAIEMENT FROM v2.ENCAISSEMENT WHERE ENCMT_ID_ENCMT = {id}");
        var preuve = $"encaissement n°{id} ; SELECT : montant {montant}, ventilé {ventile} sur l'affaire {v.IdAffaire}, mode {mode} ; relu par le pont sur {Dossier} : " +
                     $"{relu.Ventilations.Length} ventilation(s), reste dû {(relu.Montant / 100m).ToString("0.00", CultureInfo.InvariantCulture)} (avant : 240.00) ; " +
                     $"jumeau à 90,00 ventilés refusé « {jumeau.Message} »";
        await PauseCaptureAsync(c, id);
        return relu is { Mode: "serveur", Montant: 14000, Ventilations: [{ Montant: 14000 }] } && montant == "100.00" && ventile == "100.00"
               && mode == JeuComptable.Mode && !jumeau.Fait && jumeau.Message.Contains("somme des ventilations", StringComparison.Ordinal)
            ? new(true, true, $"Valider l'encaissement fait (« {r.Message} ») : {preuve}")
            : new(true, false, $"Valider l'encaissement rendu fait, mais relu faux : {preuve}");
    }
}
