using System.Globalization;
using System.Text.Json;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3Desktop.Pont;
using UglyToad.PdfPig;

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
    private const string Adresse = "7 rue du Banc\n38000 TEST";

    public string Code => "PROC_ENCAISS";

    /// <summary>
    /// PREUVE EN IMAGE (comme Sondes/Cloture.cs, lot 11) : avec RIGV3_SONDE_ENCAISS_PAUSE = un chemin de fichier, la sonde, son geste joué
    /// et relu, y écrit le greffe, la base du banc et l'encaissement, puis ATTEND que le fichier disparaisse (45 min au plus) : un serveur
    /// lancé à part sur la base commune du banc sert alors l'encaissement écrit à l'application. Sans la variable : rien ne change.
    /// </summary>
    // fix-ok: pas un correctif -- la sonde est verte au banc (28/11/2026, parcours-complet.md : PROC_ENCAISS VERT) ; cet ajout est la pause
    // de la preuve en image, la fenetre ne pouvant pas encore saisir un encaissement sur des donnees de base (affaires de JeuDemo).
    // fix-ok: 29/11/2026, pas un correctif -- la pause est mise en commun (JeuComptable.PauseCaptureAsync) avec Factures et
    // Comptabilisation, qui en ont besoin pour les captures de reception ; System.IO ne sert plus ici.
    public const string VariablePause = "RIGV3_SONDE_ENCAISS_PAUSE";

    public string? Jeu => JeuSonde.EnDeuxTemps(JeuComptable.Structure, JeuComptable.Donnees + $"""
        INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES (4200201, @aujourdhui, 'SONDE 12 ENCAISSEMENT');
        INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES (4200202, @aujourdhui, 'SONDE 12 SECONDE AFFAIRE');
        INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, CreeLe, IdAffaire, NumeroIndicatif, Nom)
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

    /// <summary>
    /// Lot 24 du plan-30d57fd7 (31/12/2026), RIG v2 au tag 2026.6.6. LE CLIENT D'UNE PROCÉDURE : son tiers payeur est proposé (OPE_FORM_SAISIE.
    /// DoInitZoneSaisie, #3058) et posé sur la ventilation (Encaissement.appliquerTiersPayeur) ; le jumeau : la ventilation du client ordinaire
    /// n'en a pas. LA TVA DÉCLARÉE (« T0220269 », a71439d5f) : un virement de la veille du mois permis est refusé, le premier du mois accepté.
    /// Rend le défaut, ou null.
    /// </summary>
    private static async Task<string?> ProcedureEtTvaAsync(ContexteSonde c, ClientServeur client)
    {
        const int ClientPc = 4200202, Payeur = 4200201;
        await c.Sql($"""
            INSERT INTO jeu.Payeur (Id, Libelle, EstPrincipal) VALUES ({Payeur}, 'MANDATAIRE DE LA SONDE', 1);
            INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, EstComptePc, EstCompteWeb)
            VALUES ({ClientPc}, 'S12PC', '411S12PC', 'COMPTE PC SONDE', '', 'C', '', 1, 0);
            INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_EXTERIEUR, PRCLL_ID_CLIEN, PRCLL_ID_PYEUR)
            VALUES (4200201, '2026J42002', 'SONDE 12 PROCEDURE', 0, {ClientPc}, {Payeur});
            INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES (4200203, GETDATE(), 'SONDE 12 AFFAIRE PC');
            INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, CreeLe, IdAffaire, NumeroIndicatif, Nom)
            VALUES (4200203, 'S12E0000003', 'V', 'IMM', GETDATE(), 4200203, 'S12-PC', 'SONDE 12 PROCEDURE');
            INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_MONTANT_TTC, FACTU_MONTANT_TVA, FACTU_DATE_CREATION, FACTU_ID_CLIEN, FACTU_DESIGNATION_FACTURATION)
            VALUES ('S12-ENC-0003', 'S12E0000003', 60.00, 10.00, GETDATE(), {ClientPc}, 'COMPTE PC SONDE');
            INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_CODE_ARTICLE, ARTUT_LIBELLE, ARTUT_QUANTITE, ARTUT_PRIX_UHT, ARTUT_TAUX_TVA, ARTUT_MONTANT_BODACC,
                ARTUT_MONTANT_INPI, ARTUT_MONTANT_AUTRE, ARTUT_MONTANT_TTC, ARTUT_ID_AFFRE, ARTUT_ID_CLIEN, ARTUT_NUM_DEMANDE, ARTUT_NUMERO_FACTURE, ARTUT_DATE_CREATION)
            VALUES (4200203, 'S12EMOL', 'Emolument', 1, 50.00, 20, 0, 0, 0, 60.00, 4200203, {ClientPc}, 'S12E0000003', 'S12-ENC-0003', GETDATE());
            """);
        var depart = await EcranEncaissements.DepartAsync(client, c.Greffe, "S12-PC");
        if (depart is not { Payeur: "MANDATAIRE DE LA SONDE", Montant: 6000 }) return $"Client en procédure : payeur proposé « {depart.Payeur} », montant {depart.Montant}.";
        EncaissementSaisi Saisie(string mode, DateTime jour, string titre) => new(depart.Payeur, mode, jour.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "", titre, 1000, "",
            4200203, [new VentilationSaisie(4200203, ClientPc, 1000)]);
        var r = await EcranEncaissements.EnregistrerAsync(client, c.Greffe, Saisie(JeuComptable.Mode, c.Jour, "PC-1"));
        if (!r.Fait || r.Ids is not [var id]) return $"Encaissement du client en procédure refusé : {r.Message}";
        var pose = await c.Valeur($"SELECT CONCAT((SELECT VENTI_ID_PYEUR FROM v2.VENTILATION WHERE VENTI_ID_ENCMT = {id}), '/', "
            + $"(SELECT COUNT(*) FROM v2.VENTILATION WHERE VENTI_ID_CLIEN = {JeuComptable.Client} AND VENTI_ID_PYEUR IS NOT NULL))");
        if (pose != $"{Payeur}/0") return $"Tiers payeur posé (attendu {Payeur}/0) : {pose}.";

        // La TVA du mois avant-dernier est déclarée : le premier jour permis est le premier du mois dernier.
        var permis = new DateTime(c.Jour.Year, c.Jour.Month, 1).AddMonths(-1);
        await c.Sql($"""
            INSERT INTO fac.ModePaiement (Code, Libelle, EstActif, TypeMode) VALUES ('S12VI', 'Virement de la sonde', 1, 'VI');
            INSERT INTO fac.ReglageFacturation (Code, Libelle, Valeur, DateEffet) VALUES ('T{permis.AddMonths(-1):MMyyyy}9', 'Récap TVA', 'Validée', DATEADD(YEAR, 1, GETDATE()));
            """);
        var avant = await EcranEncaissements.EnregistrerAsync(client, c.Greffe, Saisie("S12VI", permis.AddDays(-1), "PC-2"));
        var apres = await EcranEncaissements.EnregistrerAsync(client, c.Greffe, Saisie("S12VI", permis, "PC-3"));
        await c.Sql($"DELETE FROM fac.ReglageFacturation WHERE Code = 'T{permis.AddMonths(-1):MMyyyy}9'");
        return !avant.Fait && avant.Message.Contains("dernière validation de TVA", StringComparison.Ordinal) && apres.Fait
            ? null : $"TVA déclarée : la veille {avant.Fait} « {avant.Message} », le premier du mois {apres.Fait} « {apres.Message} ».";
    }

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
        var saisie = Saisie(10000);
        // Message de l'écran désérialisé comme par le pont.
        var avecRecu = JsonSerializer.Deserialize<EncaissementSaisi>(JsonSerializer.Serialize(new
        {
            saisie.Payeur, saisie.Mode, saisie.Date, saisie.Banque, saisie.NumTitre, saisie.Montant, saisie.Commentaire,
            saisie.AffaireInitiale, saisie.Ventilations, RecuDemande = true, AdresseRecu = Adresse,
        }))!;
        const string Comptes = """
            SELECT CONCAT((SELECT COUNT(*) FROM v2.ENCAISSEMENT), '/', (SELECT COUNT(*) FROM v2.VENTILATION), '/',
              (SELECT COUNT(*) FROM rcs.DemandeLiee WHERE CodeFonction = 'ENCAISS'), '/',
              (SELECT COUNT(*) FROM v2.DEMANDE_EDITION), '/', (SELECT COUNT(*) FROM v2.GED_RIG))
            """;
        var avant = await c.Valeur(Comptes);
        // Panne réelle au rangement du PDF dans la base jetable, après insertion du paiement.
        await c.Sql("""
            ALTER TABLE v2.GED_RIG WITH NOCHECK ADD CONSTRAINT S12_PanneRecu
            CHECK (GDRG_REFERENCE <> 'DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION')
            """);
        try
        {
            var panne = await EcranEncaissements.EnregistrerAsync(client, c.Greffe, avecRecu);
            if (panne.Fait || panne.Editions.Length != 0 || !panne.Message.Contains("reçu", StringComparison.OrdinalIgnoreCase)
                || await c.Valeur(Comptes) != avant)
                return new(false, false, $"Panne de rangement du reçu : {panne.Message} ; avant {avant}, après {await c.Valeur(Comptes)}.");
        }
        finally
        {
            await c.Sql("ALTER TABLE v2.GED_RIG DROP CONSTRAINT S12_PanneRecu");
        }
        var r = await EcranEncaissements.EnregistrerAsync(client, c.Greffe, avecRecu);
        if (!r.Fait || r.Ids is not [var id]) return new(false, false, $"Valider l'encaissement de 100,00 : refusé « {r.Message} »");

        var relu = await EcranEncaissements.DepartAsync(client, c.Greffe, Dossier);
        var montant = await c.Valeur($"SELECT CAST(ENCMT_MONTANT AS decimal(19, 2)) FROM v2.ENCAISSEMENT WHERE ENCMT_ID_ENCMT = {id}");
        var ventile = await c.Valeur($"SELECT CAST(SUM(VENTI_MONTANT) AS decimal(19, 2)) FROM v2.VENTILATION WHERE VENTI_ID_ENCMT = {id} AND VENTI_ID_AFFRE = {v.IdAffaire} AND VENTI_ID_CLIEN = {v.IdClient}");
        var mode = await c.Valeur($"SELECT ENCMT_MODE_PAIEMENT FROM v2.ENCAISSEMENT WHERE ENCMT_ID_ENCMT = {id}");
        async Task<bool> RefuseAsync(string total, string ligne)
        {
            var geste = new GesteEcran(TypeGeste.Creer, [], new Dictionary<string, string>
            {
                [RoutesEncaissements.ChampMode] = JeuComptable.Mode, [RoutesEncaissements.ChampMontant] = total,
                [RoutesEncaissements.ChampVentilation(1)] = $"{v.IdAffaire}|{v.IdClient}|{ligne}",
            });
            try
            {
                await client.EnvoyerAsync<GesteEcran, ResultatGeste>(RoutesEcransMain.Pour(RoutesEncaissements.Enregistrer, c.Greffe), geste);
                return false;
            }
            catch (ErreurServeur erreur) when (erreur.CodeHttp == 422) { return true; }
        }
        var strict = await RefuseAsync("100.001", "100.00") && await RefuseAsync("100.00", "100.001")
                     && await RefuseAsync("1,00", "100.00") && await RefuseAsync("100.", "100.00");
        var nombre = await c.Valeur($"""
            SELECT COUNT(*) FROM v2.DEMANDE_EDITION m
            JOIN v2.ENCAISSEMENT e ON m.DMNED_CODE_ENTITE_SOURCE = 'ENCAISSEMENT' AND m.DMNED_VALEUR_ID_SOURCE = e.ENCMT_GUID
            WHERE e.ENCMT_ID_ENCMT = {id} AND m.DMNED_BLOC_ADRESSE_DESTINATAIRE = '7 rue du Banc|38000 TEST'
              AND m.DMNED_DESIGNATION_DESTINATAIRE = e.ENCMT_DESIGNATION_PAYEUR
              AND m.DMNED_TYPE_GENERATION = 'EMISSION_SIMPLE' AND m.DMNED_IMPRESSION = 0
            """);
        if (!strict || nombre != "1" || r.Editions is not [{ Produite: true } edition])
            return new(true, false, $"Centimes stricts : {strict}, reçu demandé sur 100,00 : {nombre} édition(s) en base, {r.Editions.Length} au pont.");
        var doc = await EcranGenere.OuvrirEditionAsync(client, c.Greffe, edition.IdEdition, _ => throw new InvalidOperationException("PDF attendu"));
        if (doc is not { Mode: "pdf", Document: { Type: "application/pdf", Pages: [var pdf] } })
            return new(true, false, $"Reçu non consultable : {doc.Message}");
        using var lu = PdfDocument.Open(pdf);
        var contenu = lu.GetPage(1).Text;
        if (lu.NumberOfPages != 1 || !new[] { "100,00", "7 rue du Banc", "38000 TEST", depart.Payeur, "CHQ-S12-0001" }.All(t => contenu.Contains(t, StringComparison.Ordinal))
            || contenu.Contains("12 rue du Bilan", StringComparison.Ordinal))
            return new(true, false, "Montant, adresse ou paiement incorrect dans le PDF du reçu.");
        var editionsAvant = await c.Valeur("SELECT COUNT(*) FROM v2.DEMANDE_EDITION");
        var solde = saisie with
        {
            Montant = 17999, NumTitre = "CHQ-S12-0002",
            Ventilations = [new(v.IdAffaire, v.IdClient, 14000), new(4200202, v.IdClient, 3999)],
        };
        var sans = await EcranEncaissements.EnregistrerAsync(client, c.Greffe, solde);
        if (!sans.Fait || sans.Ids is not [var second] || sans.Editions.Length != 0
            || await c.Valeur("SELECT COUNT(*) FROM v2.DEMANDE_EDITION") != editionsAvant
            || await c.Valeur($"""
                SELECT COUNT(*) FROM v2.VENTILATION WHERE VENTI_ID_ENCMT = {second} AND
                  ((VENTI_ID_AFFRE = {v.IdAffaire} AND VENTI_MONTANT = 140.00) OR (VENTI_ID_AFFRE = 4200202 AND VENTI_MONTANT = 39.99))
                """) != "2" || (await EcranEncaissements.DepartAsync(client, c.Greffe, Dossier)) is not { Mode: "serveur", Montant: 0, Ventilations.Length: 0 })
            return new(true, false, $"Deux lignes sans reçu, solde attendu nul : {sans.Message}");
        var preuve = $"encaissement n°{id} ; SELECT : montant {montant}, ventilé {ventile} sur l'affaire {v.IdAffaire}, mode {mode} ; relu par le pont sur {Dossier} : " +
                     $"{relu.Ventilations.Length} ventilation(s), reste dû {(relu.Montant / 100m).ToString("0.00", CultureInfo.InvariantCulture)} (avant : 240.00) ; " +
                     $"jumeau à 90,00 ventilés refusé « {jumeau.Message} ». Centimes stricts, panne sans écriture, un reçu PDF ouvert et lu : 100,00, adresse modifiée. " +
                     "Deux lignes 140,00 et 39,99 sans édition, dossier soldé.";
        if (await ProcedureEtTvaAsync(c, client) is { } defaut) return new(true, false, defaut);
        preuve += " Client en procédure : payeur proposé et posé sur la ventilation ; mois de TVA déclaré refusé au virement, le suivant accepté.";
        await JeuComptable.PauseCaptureAsync(c, VariablePause, $"encaissement={id}");
        return relu is { Mode: "serveur", Montant: 14000, Ventilations: [{ Montant: 14000 }] } && montant == "100.00" && ventile == "100.00"
               && mode == JeuComptable.Mode && !jumeau.Fait && jumeau.Message.Contains("somme des ventilations", StringComparison.Ordinal)
            ? new(true, true, $"Valider l'encaissement fait (« {r.Message} ») : {preuve}")
            : new(true, false, $"Valider l'encaissement rendu fait, mais relu faux : {preuve}");
    }
}
