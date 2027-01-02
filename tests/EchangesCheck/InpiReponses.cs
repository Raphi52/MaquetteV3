using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using RigV3.Bancs;
using RigV3.Base;
using RigV3.Serveur;
using RigV3.Serveur.Import;
using RigV3.Serveur.Socle.Echanges;

// Nos réponses de fond à l'INPI (lot 15 du plan-9ec7f16d, Serveur/Socle/Echanges/InpiReponses.cs) : validations, refus et réclamations des formalités, des comptes et des actes.
//   1. un jeu fabriqué : chaque refus et son jumeau accepté, la coupure entre les deux bases, l'envoi contre la doublure locale (InpiConnecteur.cs) ;
//   2. de vraies réponses de RIG v2, tirées au sort dans RIG_DEV : la V3 part des DONNÉES de la demande (motifs, frais, facture, éditions), pas du fichier. Comparés : la
//      référence du flux, son nom, les documents joints, la ligne DEMAT_MAJFO, et le JSON -- octet par octet quand EDI_GREFFE_2025 le garde (les validations), sinon par sa
//      longueur exacte (FLUSOR_FLUX_LEN : RIG v2 purge les refus et les réclamations).
internal static partial class BancDemat
{
    private static readonly string[] TablesReponses = ["DEMANDE", "AFFAIRE", "DEMAT_LIASSE_CFE", "DEMAT_DCA", "DEMAT_DAS", "DEMAT_MAJFO", "DEMAT_MAJFO_DCA", "EVENEMENT_ATTENDU", "EVENEMENT_ATTENDU_DETAIL",
        "MOTIF_EVENEMENT", "FACTURE", "DEMANDE_EDITION", "LIGNE_EDITION", "INFO_DESTINATAIRE", "GED_RIG", "CODE_MODELE_DOC"];

    public static async Task ReponsesAsync(string racine, Action<bool, string> exiger, int parSorte)
    {
        var dev = Environment.GetEnvironmentVariable("RIGV3_DONNEES_DEV") is { Length: > 0 } chemin ? chemin : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RigV3", "donnees-dev.json");
        var description = JsonNode.Parse(await File.ReadAllTextAsync(dev))!;
        var copie = new SqlConnectionStringBuilder(BaseJetable.ServeurDeveloppement) { DataSource = (string)description["serveur"]!, InitialCatalog = (string)description["baseV3"]! }.ConnectionString;
        await using var commune = await BaseJetable.CreerAsync("InpiReponsesEdi");
        await using var greffe = await BaseJetable.CreerAsync("InpiReponsesGreffe");
        var (edi, cn) = (commune.Connexion, greffe.Connexion);
        foreach (var b in new[] { commune, greffe }) await Migrateur.AppliquerAsync(b.Connexion, Path.Combine(racine, "Base", "migrations"));
        foreach (var t in TablesReponses) await CopierStructure(copie, cn, "v2." + t);
        // Une ligne du jeu ne dit que ce qui sert : les autres colonnes obligatoires valent 0 ou vide dans cette base jetable.
        await Jouer(cn, """
            DECLARE @sql nvarchar(max) = N'';
            SELECT @sql += N'ALTER TABLE v2.' + OBJECT_NAME(c.object_id) + N' ADD DEFAULT ' + CASE WHEN TYPE_NAME(c.system_type_id) LIKE '%date%' THEN N'''20260101''' WHEN TYPE_NAME(c.system_type_id) LIKE '%char%' THEN N'''''' ELSE N'0' END + N' FOR [' + c.name + N'];'
            FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id WHERE SCHEMA_NAME(t.schema_id) = 'v2' AND c.is_nullable = 0 AND c.is_identity = 0 AND c.default_object_id = 0 AND TYPE_NAME(c.system_type_id) NOT IN ('varbinary', 'uniqueidentifier', 'timestamp');
            EXEC (@sql);
            ALTER TABLE rcs.Action NOCHECK CONSTRAINT ALL;
            """);
        await using var communeSql = new SqlConnection(edi);
        await using var greffeSql = new SqlConnection(cn);
        await communeSql.OpenAsync();
        await greffeSql.OpenAsync();
        await ReponsesFabriqueesAsync(cn, edi, communeSql, greffeSql, exiger);
        if (Environment.GetEnvironmentVariable("RIGV3_FORMALITES_REFERENCE") != "RIG_DEV") { Console.WriteLine("Réponses réelles à l'INPI : non jouées, RIGV3_FORMALITES_REFERENCE=RIG_DEV requis."); return; }
        await ReponsesReellesAsync(cn, edi, communeSql, greffeSql, exiger, parSorte);
    }

    private static async Task<IReadOnlyList<string>> PreparerReponsesAsync(SqlConnection greffe, SqlConnection commune, bool sansPdf = false)
        => await InpiReponses.PreparerAsync(greffe, commune, Greffe, 1, () => new DateTime(2026, 12, 24, 9, 8, 7), default, sansPdf ? _ => Task.FromResult<byte[]?>(Pdf("lettre")) : null);

    private static async Task ViderReponsesAsync(string cn, string edi)
    {
        // L'edition, puis sa ligne, avant leur demande : elles la visent.
        await Jouer(cn, string.Join(" ", TablesReponses.Take(15).OrderBy(t => t is "DEMANDE_EDITION" ? 0 : t is "LIGNE_EDITION" ? 1 : 2).Select(t => $"DELETE FROM {LiensDuJeu.CibleDe("v2." + t)};")) + " DELETE FROM rcs.Action;");
        await Jouer(edi, "DELETE FROM edi.Transport; DELETE FROM edi.PieceJointeSortant; DELETE FROM edi.FluxSortant; DELETE FROM edi.FichierSortant;");
    }

    private static async Task ReponsesFabriqueesAsync(string cn, string edi, SqlConnection commune, SqlConnection greffe, Action<bool, string> exiger)
    {
        async Task<int> N(string cx, string table) => (int)(await Scalaire(cx, "SELECT COUNT(*) FROM " + table))!;
        async Task<JsonNode> Corps(int rang = 0)
        {
            var x = (byte[])(await Lignes(edi, "SELECT Contenu FROM edi.FichierSortant ORDER BY Id"))[rang]["Contenu"]!;
            return JsonNode.Parse(Encoding.UTF8.GetString(x).TrimStart('\uFEFF'))!;
        }
        // Demande 1 : une formalité. Un motif « autre », un motif fermé au refus, un défaut de paiement.
        async Task Poser(char etat, string motifs, string phase = "E", string frais = "1.24", string genre = "INPI_FORMA", bool pdf = true)
        {
            await ViderReponsesAsync(cn, edi);
            await Jouer(cn, $"""
                INSERT INTO jeu.DemandeV2 (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_ID_ACTRC, DMND_ID_AFFRE, DMND_DATE_MODIFICATION) VALUES (1, 'D26001', 'ESSAI', '{etat}', 'MB1', 5, 7, '20261224'); 
                INSERT INTO jeu.AffaireV2 (AFFRE_ID_AFFRE, AFFRE_INPI_MONTANT_TTC) VALUES (7, 10);
                SET IDENTITY_INSERT rcs.Action ON; INSERT INTO rcs.Action (Id, IdInscriptionRegistre, IdDepot, CodeProcessus, EtatAction) VALUES (5, 55, 66, 'MB1', '1'); SET IDENTITY_INSERT rcs.Action OFF;
                INSERT INTO jeu.ReclamationV2 (EVNAT_ID_EVNAT, EVNAT_ID_DMND, EVNAT_TYPE_EVENEMENT, EVNAT_FRAIS_RECLAMATION, EVNAT_FRAIS_REFUS) VALUES (3, 1, 'RINFO', {frais}, 10.66);
                INSERT INTO jeu.ReclamationSuiteV2 (EVATDT_ID_EVATDT, EVATDT_ID_EVNAT, EVATDT_DATE_TRAITEMENT, EVATDT_ETAT_DEMANDE) VALUES (4, 3, '20261223', '{etat}');
                DELETE FROM ref.Motif; DELETE FROM edi.EquivalenceCode WHERE Partenaire = 'Inpi' AND Liste = 'MotifInpi';
                INSERT INTO ref.Motif (Code, MotifInpi) VALUES ('PIECE', 9), ('LIBRE', NULL), ('FERME', 10), ('9PAYINPI', 8);
                INSERT INTO edi.EquivalenceCode (Partenaire, Liste, CodeGreffe, CodePartenaire) VALUES ('Inpi', 'MotifInpi', '9', 'MISSING_ATTACHMENTS'), ('Inpi', 'MotifInpi', '8', 'PAYMENT_ISSUE'), ('Inpi', 'MotifInpi', '10', 'MISSING_ACTS');
                {motifs}
                INSERT INTO jeu.DemandeEditionV2 (DMNED_ID_DMND, DMNED_CODE_MAQUETTE, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_NUM_DOCUMENT_EDITION) VALUES
                    (1, '{(etat == 'O' ? "LOT2_ARECLARET_24_DEMAT" : "LOT1_ARECLAREJ_7_IMP")}', '{phase}', 'Lettre d’essai', 'doc1'), (1, 'FACT_3_IMP', 'E', 'Facture', 'doc2');
                """);
            await Jouer(cn, genre switch
            {
                "INPI_FORMA" => "INSERT INTO jeu.LiasseRecueV2 (DMTLCF_ID_DMTLCF, DMTLCF_ID_DMND, DMTLCF_ORIGINE, DMTLCF_ETAT_TRAITEMENT, DMTLCF_NUM_CREFO, DMTLCF_NUM_LIAISON_EMETTEUR, DMTLCF_NUMERO_NATIONAL_INPI) VALUES (9, 1, 'INPI_FORMA', '5', '4242', 'J1', 'J1'); ",
                "INPI_DCA" => "INSERT INTO jeu.ComptesRecusV2 (DMTDCA_ID_DMTDCA, DMTDCA_ID_DMND, DMTDCA_ORIGINE, DMTDCA_ETAT_TRAITEMENT, DMTDCA_IDREQUEST, DMTDCA_NUMERO_NATIONAL_INPI) VALUES (9, 1, 'INPI_DCA', '5', '4242', 'K1'); ",
                _ => "INSERT INTO jeu.ActesRecusV2 (DMTDAS_ID_DMTDAS, DMTDAS_ID_DMND, DMTDAS_CODE_EMETTEUR, DMTDAS_ETAT_TRAITEMENT, DMTDAS_IDREQUEST, DMTDAS_NUMERO_NATIONAL_INPI) VALUES (9, 1, 'J0001', '5', '4242', 'B1'); "
            });
            if (pdf) await Jouer(cn, "INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_NOM_FICHIER, GDRG_EXTENSION, GDRG_FICHIER) VALUES ('doc1', 'l.pdf', 'pdf', @p), ('doc2', 'f.pdf', 'pdf', @p)", ("@p", Pdf("lettre")));
        }
        static string Motif(string code, bool survenu, int ordre, string texte = "à revoir", string manquant = "NULL")
            => $"INSERT INTO jeu.ReclamationMotifV2 (MTFEV_ID_EVNAT, MTFEV_CODE_MOTIF, MTFEV_NUM_ORDRE, MTFEV_TEXTE_MOTIF, MTFEV_ETAT_SURVENU, MTFEV_MONTANT_MANQUANT) VALUES (3, '{code}', {ordre}, '{texte}', {(survenu ? 1 : 0)}, {manquant});";
        const string Facture = "INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, MontantTtc, DateFacture) VALUES ('26-000001', 'D26001', 5, '20261201'), ('26-000002', 'D26001', 58.415, '20261202');";

        await Poser('N', Motif("PIECE", false, 1) + Motif("LIBRE", true, 2), phase: "I");
        exiger((await PreparerReponsesAsync(greffe, commune)).Count == 0 && await N(edi, "edi.FluxSortant") == 0, "réponse INPI : une lettre pas finie fait attendre, sans erreur");
        await Poser('N', Motif("PIECE", false, 1), pdf: false);
        exiger((await PreparerReponsesAsync(greffe, commune)).Single().Contains("pas encore produit") && await N(edi, "edi.FluxSortant") == 0 && await N(cn, "jeu.MessageFormaliteV2") == 0, "réponse INPI : une lettre absente de la GED est dite, rien d'écrit");

        await Poser('N', Motif("PIECE", false, 1, "pièce \"manquante\"") + Motif("LIBRE", false, 2) + Motif("PIECE", true, 3));
        var erreurs = await PreparerReponsesAsync(greffe, commune);
        var objets = erreurs.Count == 0 ? (await Corps())["regularizationObjects"]!.AsArray() : [];
        exiger(erreurs.Count == 0 && objets.Select(o => (string)o!["type"]!).SequenceEqual(["PAYMENT_ISSUE", "MISSING_ATTACHMENTS", "OTHER"]) && (int)objets[0]!["regularizationFeeAmount"]! == 124 && (string)objets[1]!["observation"]! == "pièce \"manquante\""
               && (string)(await Corps())["validationRequest"]! == "/api/validation_requests/4242" && (string)(await Corps())["piecesJointes"]![0]!["nomDocument"]! == "Lettre d'essai.pdf" && ((string)(await Corps())["piecesJointes"]![0]!["documentBase64"]!).Length > 100
               && await N(cn, "jeu.MessageFormaliteV2 WHERE MAJFO_SENS = 'S' AND MAJFO_NUM_ORDRE = 1 AND MAJFO_ID_EVATDT = 4 AND MAJFO_CLOTUREE = 0 AND MAJFO_ID_DMTLCF = 9") == 1 && await N(cn, "jeu.LiasseRecueV2 WHERE DMTLCF_ETAT_TRAITEMENT = '5'") == 1,
            "réclamation : frais, motifs ouverts, lettre ; le dépôt reste ouvert " + string.Join(" ", erreurs));
        exiger((await PreparerReponsesAsync(greffe, commune)).Count == 0 && await N(edi, "edi.FichierSortant") == 1, "réclamation : pas deux fois la même");
        // Coupure entre les deux bases : le greffe n'a pas gardé sa ligne.
        await Jouer(cn, "DELETE FROM jeu.MessageFormaliteV2");
        exiger((await PreparerReponsesAsync(greffe, commune)).Count == 0 && await N(edi, "edi.FichierSortant") == 1 && await N(cn, "jeu.MessageFormaliteV2 m WHERE m.MAJFO_ID_FLUSOR IS NOT NULL") == 1, "coupure entre les deux bases : la réponse déjà composée est reprise, pas refaite");
        // Une deuxième suite de la même réclamation : une seconde réponse, de rang 2.
        await Jouer(cn, "INSERT INTO jeu.ReclamationSuiteV2 (EVATDT_ID_EVATDT, EVATDT_ID_EVNAT, EVATDT_DATE_TRAITEMENT, EVATDT_ETAT_DEMANDE) VALUES (6, 3, '20261224', 'N');");
        exiger((await PreparerReponsesAsync(greffe, commune)).Count == 0 && await N(edi, "edi.FichierSortant") == 2 && await N(cn, "jeu.MessageFormaliteV2 WHERE MAJFO_NUM_ORDRE = 2 AND MAJFO_ID_EVATDT = 6") == 1, "nouvelle réclamation de la même demande : une réponse de plus, de rang 2");

        await Poser('N', Motif("9PAYINPI", false, 1, manquant: "20") + Motif("9PAYINPI", false, 2, manquant: "3"), genre: "INPI_DCA");
        erreurs = await PreparerReponsesAsync(greffe, commune);
        objets = erreurs.Count == 0 ? (await Corps())["regularizationObjects"]!.AsArray() : [];
        exiger(objets.Select(o => ((int)o!["totalAmountExpected"]!, (int)o["regularizationFeeAmount"]!)).SequenceEqual([(3000, 124), (1300, 0)]) && (await Corps())["validationRequest"] is null
            && (string)(await Corps())["annualAccountValidationRequest"]! == "api/annual_account_validation_requests/4242", "défaut de paiement : le total de l'affaire plus le manque, les frais une seule fois " + string.Join(" ", erreurs));

        // « Actes manquants » n'existe pas pour un dépôt de comptes (CMI_DCA_REF = 0 chez RIG v2).
        await Poser('O', Motif("FERME", false, 1) + Facture, genre: "INPI_DCA");
        exiger((await PreparerReponsesAsync(greffe, commune)).Single().Contains("n'est pas un motif de refus") && await N(edi, "edi.FluxSortant") == 0 && await N(cn, "jeu.ComptesRecusV2 WHERE DMTDCA_ETAT_TRAITEMENT = '5'") == 1, "refus : un motif que l'INPI n'admet pas au refus est dit, rien ne part");
        await Poser('O', Motif("PIECE", true, 1) + Motif("LIBRE", true, 2) + Facture);
        erreurs = await PreparerReponsesAsync(greffe, commune);
        exiger(erreurs.Count == 0 && (await Corps())["rejectionReasons"]!.AsArray().Select(r => (string)r!).SequenceEqual(["OTHER"]) && (int)(await Corps())["totalAmountExpected"]! == 5842 && (int)(await Corps())["rejectionFeeAmount"]! == 1066
               && (await Corps())["piecesJointes"]!.AsArray().Count == 1 && ((string)(await Corps())["montantsObligatoiresBase64"]!).Length > 100 && await N(cn, "jeu.LiasseRecueV2 WHERE DMTLCF_ETAT_TRAITEMENT = '10'") == 1 && await N(cn, "jeu.MessageFormaliteV2 WHERE MAJFO_CLOTUREE = 1") == 1,
            "jumeau : le dernier motif levé sert de raison, la dernière facture de total ; la facture part à part, le dépôt est clos " + string.Join(" ", erreurs));

        await Poser('V', "", genre: "INPI_DCA");
        exiger((await PreparerReponsesAsync(greffe, commune)).Single().Contains("aucune facture"), "comptes annuels validés sans facture : dit, rien ne part");
        await Poser('V', Facture, genre: "INPI_DCA");
        erreurs = await PreparerReponsesAsync(greffe, commune);
        exiger(erreurs.Count == 0 && (string)(await Corps())["status"]! == "VALIDATED_PARTNER" && await N(cn, "jeu.MessageComptesV2 WHERE MAJFO_ID_DPTRC = 66") == 1 && await N(edi, "edi.PieceJointeSortant") == 0, "jumeau : validés avec leur facture " + string.Join(" ", erreurs));
        await Poser('V', "", genre: "INPI_DAS");
        await Jouer(cn, "UPDATE rcs.Action SET IdDepot = NULL");
        exiger((await PreparerReponsesAsync(greffe, commune)).Count == 0 && await N(cn, "jeu.MessageFormaliteV2 WHERE MAJFO_EMETTEUR = 'INPI_DAS_FIN'") == 1, "occultation d'adresse validée (« B ») : sans numéro de dépôt, comme RIG v2");
        await Jouer(cn, "DELETE FROM jeu.MessageFormaliteV2; UPDATE jeu.ActesRecusV2 SET DMTDAS_NUMERO_NATIONAL_INPI = 'A1'");
        exiger((await PreparerReponsesAsync(greffe, commune)).Single().Contains("numéro de dépôt"), "jumeau : un acte « A » validé sans dépôt est dit");

        // Les deux interrupteurs. Le premier seul prépare sans rien envoyer ; le second exige l'adresse et le compte de l'INPI.
        InpiReponses Ouvrir(params (string Cle, string Valeur)[] r) => new(null!, new BaseRig(edi), null!, new(), new ConfigurationBuilder().AddInMemoryCollection(r.ToDictionary(x => x.Cle, x => (string?)x.Valeur)).Build());
        static bool Refuse(Action a) { try { a(); return false; } catch (InvalidOperationException) { return true; } }
        exiger(!Ouvrir().EstActif(Greffe) && !Ouvrir((InpiReponses.CleEnvoyer, "oui")).EstActif(Greffe) && Ouvrir((InpiReponses.CleGreffes, Greffe)).EstActif(Greffe)
            && Refuse(() => Ouvrir((InpiReponses.CleGreffes, Greffe), (InpiReponses.CleEnvoyer, "oui"))), "réponses : éteintes par défaut ; préparer ne demande aucune adresse, envoyer sans adresse est refusé au démarrage");

        // L'ENVOI, contre la doublure locale.
        using var inpi = new DoublureInpi();
        var reglages = new Dictionary<string, string?>
        {
            [RecuperationInpi.CleAdresse] = inpi.Adresse, [RecuperationInpi.CleConnexion] = "/connexion", [RecuperationInpi.CleIdentifiant] = "essai", [RecuperationInpi.CleMotDePasse] = "essai", [RecuperationInpi.CleAttente] = "0"
        };
        var api = RecuperationInpi.Connexion(new ConfigurationBuilder().AddInMemoryCollection(reglages).Build(), null);
        inpi.Deposer(4242);
        Task<IReadOnlyList<string>> Envoyer(string pour = Greffe) => InpiReponses.EnvoyerAsync(commune, api, pour, "/api/regularization_requests", () => DateTime.Now, default);
        await Poser('V', Facture);
        await PreparerReponsesAsync(greffe, commune);
        exiger((await Envoyer("6901")).Count == 0 && inpi.Reponses.IsEmpty, "envoi : un autre greffe n'envoie pas nos réponses");
        exiger((await Envoyer()).Count == 0 && (await Envoyer()).Count == 0 && inpi.Reponses.Single() is var (methode, chemin, corps) && methode == "PUT" && chemin == "/api/validation_requests/4242" && (int)JsonNode.Parse(corps)!["totalAmountExpected"]! == 5842
            && await N(edi, "edi.FichierSortant WHERE Etat = 3") == 1, "envoi d'une validation : une fois, à la bonne adresse, le fichier passe « envoyé »");
        // Réponse perdue : l'INPI l'a bien prise. Jumeau : il ne l'a jamais eue.
        inpi.Reponses.Clear();
        await Poser('N', Motif("PIECE", false, 1));
        await PreparerReponsesAsync(greffe, commune);
        inpi.AccuseSansReponse = true;
        exiger((await Envoyer()).Single().Contains("en suspens") && await N(edi, "edi.FichierSortant WHERE Etat = 1") == 1 && (await Envoyer()).Count == 0 && inpi.Reponses.Count == 1 && inpi.Reponses.Single().Chemin == "/api/regularization_requests" && await N(edi, "edi.FichierSortant WHERE Etat = 3") == 1,
            "envoi d'une réclamation, réponse perdue : l'INPI l'a déjà, elle n'est pas renvoyée");
        inpi.Reponses.Clear();
        inpi.Depots[4242]["status"] = "VALIDATION_PENDING";
        await Poser('N', Motif("PIECE", false, 1));
        await PreparerReponsesAsync(greffe, commune);
        inpi.AccusePerdu = true;
        exiger((await Envoyer()).Count == 1 && inpi.Reponses.IsEmpty && (await Envoyer()).Count == 0 && inpi.Reponses.Count == 1 && await N(edi, "edi.Transport WHERE Essai = 2 AND EstReussi = 1") == 1, "jumeau : l'INPI ne l'a pas, elle repart une fois");
        foreach (var (motif, etat, quoi) in new[] { ("montant invalide", 8, "refusée par l'INPI : le fichier garde la raison et ne repart pas seul"), ("Cette demande a déjà été rejetée ou validée", 3, "jumeau : « déjà rejetée ou validée » vaut un envoi fait") })
        {
            await Poser('V', Facture);
            await PreparerReponsesAsync(greffe, commune);
            inpi.RefusReponse = motif;
            var premier = await Envoyer();
            inpi.RefusReponse = null;
            inpi.Reponses.Clear();
            exiger(premier.Count == (etat == 8 ? 1 : 0) && !premier.Any(e => e.Contains(motif)) && (await Envoyer()).Count == 0 && inpi.Reponses.IsEmpty && await N(edi, $"edi.FichierSortant WHERE Etat = {etat}" + (etat == 8 ? $" AND Erreur LIKE '%{motif}%'" : "")) == 1, "réponse " + quoi);
        }
        exiger(InpiReponses.Formater("{\"a\":[],\"b\":\"x{,:\\\"y\"}") == "{\n    \"a\": [\n    ],\n    \"b\": \"x{,:\\\"y\"\n}", "mise en page du JSON de RIG v2 : liste vide, guillemet échappé");
        await Poser('N', Motif("PIECE", false, 1, "ligne\r\nsuite \\\\n"));
        await PreparerReponsesAsync(greffe, commune);
        exiger(Encoding.UTF8.GetString((byte[])(await Scalaire(edi, "SELECT Flux FROM edi.FluxSortant"))!).Contains("ligne\\u000d\\u000asuite \\\\\\\\n\"") && (string)(await Corps())["regularizationObjects"]![1]!["observation"]! == "ligne\r\nsuite \\\\n", "retour à la ligne écrit comme RIG v2, une barre du texte gardée");
    }

    /// <summary>Les octets de toutes les réponses réelles produites, dans l'ordre du tirage : deux versions du code se comparent par cette seule empreinte.</summary>
    private static readonly System.Security.Cryptography.IncrementalHash ReponsesProduites = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);

    /// <summary>Le dépôt et ses messages sous leurs noms de RIG v2 : c'est là que se tirent les vraies réponses.</summary>
    private sealed record DepotV2(string Table, string Id, string Filtre, string Etat, string Suivi, string Lien);

    private static DepotV2 SousSesNomsV2(GenreReponse g) => g.Edi switch
    {
        "INPI_FORMA" => new("DEMAT_LIASSE_CFE", "DMTLCF_ID_DMTLCF", "x.DMTLCF_ORIGINE = 'INPI_FORMA'", "DMTLCF_ETAT_TRAITEMENT", "DEMAT_MAJFO", "MAJFO_ID_DMTLCF"),
        "INPI_DCA" => new("DEMAT_DCA", "DMTDCA_ID_DMTDCA", "x.DMTDCA_ORIGINE = 'INPI_DCA'", "DMTDCA_ETAT_TRAITEMENT", "DEMAT_MAJFO_DCA", "MAJFO_ID_DMTDCA"),
        _ => new("DEMAT_DAS", "DMTDAS_ID_DMTDAS", "x.DMTDAS_CODE_EMETTEUR = 'J0001'", "DMTDAS_ETAT_TRAITEMENT", "DEMAT_MAJFO", "MAJFO_ID_DMTDAS"),
    };

    private static async Task ReponsesReellesAsync(string cn, string edi, SqlConnection commune, SqlConnection greffe, Action<bool, string> exiger, int parSorte)
    {
        await Jouer(cn, "DELETE FROM ref.Motif; DELETE FROM edi.EquivalenceCode WHERE Partenaire = 'Inpi' AND Liste = 'MotifInpi'; DELETE FROM jeu.ModeleEditionDeLigneV2;");
        await CopierLignes(RigDev, cn, "dbo.CODE_MODELE_DOC", "1=1", "jeu.ModeleEditionDeLigneV2");
        await BancBodacc.CopierSelection(RigDev, cn, "edi.EquivalenceCode", "SELECT 'Inpi' Partenaire, 'MotifInpi' Liste, CONVERT(varchar(20), CMI_ID_CMI) CodeGreffe, CMI_CODE_MOTIF CodePartenaire FROM dbo.CODE_MOTIF_INPI");
        await BancBodacc.CopierSelection(RigDev, cn, "ref.Motif", ModeleNeuf.DeV2("CODE_MOTIF")!.SourceV2);
        var produites = 0;
        foreach (var g in GenreReponse.Tous)
        foreach (var etat in "VON")
        {
            var d2 = SousSesNomsV2(g);
            var suivi = "dbo." + d2.Suivi;
            // La dernière réponse de la demande, tant que son état n'a pas changé depuis : les motifs, les frais et la facture sont encore ceux du jour de l'envoi. Une réclamation
            // satisfaite depuis se rejoue aussi quand elle a été la seule : ses motifs, levés un à un ensuite, étaient alors tous ouverts.
            var tires = await Lignes(RigDev, $"""
                SELECT TOP ({parSorte}) m.*, d.DMND_ID_ACTRC action_, d.DMND_ID_AFFRE affaire, a.ACTRC_ID_INSRC inscription, a.ACTRC_ID_DPTRC depot, a.ACTRC_CODE_PROSS processus
                FROM {suivi} m JOIN dbo.DEMANDE d ON d.DMND_ID_DMND = m.MAJFO_ID_DMND JOIN dbo.{d2.Table} x ON x.{d2.Id} = m.{d2.Lien} LEFT JOIN dbo.ACTION_RCS a ON a.ACTRC_ID_ACTRC = d.DMND_ID_ACTRC
                WHERE m.MAJFO_SENS = 'S' AND m.MAJFO_DATE_CREATION BETWEEN '20250101' AND '20260218' AND m.MAJFO_ID_FLUSOR BETWEEN 140000000 AND 181871277 AND {d2.Filtre} AND d.DMND_ETAT_DEMANDE IN ('{etat}'{(etat == 'N' ? ", 'V'" : "")}) AND {(etat == 'V' ? "m.MAJFO_ID_EVATDT IS NULL" : "m.MAJFO_ID_EVATDT IS NOT NULL")}
                  AND NOT EXISTS (SELECT 1 FROM {suivi} n WHERE n.{d2.Lien} = m.{d2.Lien} AND n.MAJFO_SENS = 'S' AND n.MAJFO_ID_MAJFO <> m.MAJFO_ID_MAJFO AND {(etat == 'N' ? "n.MAJFO_ID_EVATDT IS NOT NULL" : "n.MAJFO_ID_MAJFO > m.MAJFO_ID_MAJFO")})
                ORDER BY HASHBYTES('MD5', CONCAT('{Graine}', m.MAJFO_ID_MAJFO))
                """);
            var (egaux, exacts, motifs) = (0, 0, new List<string>());
            foreach (var m in tires)
            {
                var (ecart, exact) = await ReponseReelleAsync(cn, edi, commune, greffe, g, etat, m);
                produites++;
                if (exact) exacts++;
                if (ecart is null) egaux++;
                else motifs.Add($"{m["MAJFO_ID_MAJFO"]} : {ecart}");
            }
            foreach (var e in motifs.Take(12)) Console.WriteLine($"  écart {(etat == 'N' ? g.Reclam : g.Fin)} {etat} {e}");
            exiger(tires.Count > 0 && egaux >= 0.9 * tires.Count, $"{(etat == 'N' ? g.Reclam : g.Fin)}, {(etat switch { 'V' => "validations", 'O' => "refus", _ => "réclamations" })} tirés au sort : {egaux}/{tires.Count} comme RIG v2 (JSON comparé octet par octet : {exacts}, par sa longueur : {tires.Count - exacts})");
        }
        Console.WriteLine($"Empreinte des {produites} réponses produites (SHA-256) : {Convert.ToHexString(ReponsesProduites.GetHashAndReset())}");
    }

    private static async Task<(string? Ecart, bool Exact)> ReponseReelleAsync(string cn, string edi, SqlConnection commune, SqlConnection greffe, GenreReponse g, char etat, Dictionary<string, object?> m)
    {
        var d2 = SousSesNomsV2(g);
        var (demande, id, depot) = (m["MAJFO_ID_DMND"], m["MAJFO_ID_MAJFO"], m[d2.Lien]);
        var flux = (await Lignes(EdiDev, $"SELECT FLUSOR_CODE_GREFFE g, FLUSOR_REFERENCE r, FLUSOR_FLUX x, FLUSOR_FLUX_LEN l, FLUSOR_ID_FICSOR f, FLUSOR_ERREUR e FROM dbo.FLUX_SORTANT WHERE FLUSOR_ID_FLUSOR = {m["MAJFO_ID_FLUSOR"]}")).FirstOrDefault();
        if (flux is null) return ("flux de RIG v2 absent d'EDI_GREFFE_2025", false);
        var joints = (await Lignes(EdiDev, $"SELECT PIJOSO_PIECE_NOM n FROM dbo.PIECE_JOINTE_SORTANT WHERE PIJOSO_ID_FLUSOR = {m["MAJFO_ID_FLUSOR"]} ORDER BY PIJOSO_ID_PIJOSO")).Select(l => l["n"]!.ToString()!).ToList();
        await ViderReponsesAsync(cn, edi);
        Task Copier(string table, string filtre) => CopierLignes(RigDev, cn, "dbo." + table, filtre, "v2." + table);
        var affaire = m["affaire"] is int a ? $"DMND_ID_AFFRE = {a}" : $"DMND_ID_DMND = {demande}";
        await Copier("DEMANDE", affaire);
        if (m["affaire"] is int af) await Copier("AFFAIRE", $"AFFRE_ID_AFFRE = {af}");
        var envoyeLe = $"'{(DateTime)m["MAJFO_DATE_CREATION"]!:yyyyMMdd HH:mm:ss}'";
        // Ni l'avoir, ni la lettre, ni la facture faits après l'envoi.
        await Copier("FACTURE", $"FACTU_DATE_CREATION <= {envoyeLe} AND FACTU_NUM_DEMANDE IN (SELECT DMND_NUM_DEMANDE FROM dbo.DEMANDE WHERE {affaire})");
        await Copier(d2.Table, $"{d2.Id} = {depot}");
        await Copier(d2.Suivi, $"{d2.Lien} = {depot} AND MAJFO_ID_MAJFO < {id}");
        await Copier("EVENEMENT_ATTENDU", $"EVNAT_ID_DMND = {demande}");
        await Copier("EVENEMENT_ATTENDU_DETAIL", $"EVATDT_ID_EVNAT IN (SELECT EVNAT_ID_EVNAT FROM dbo.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND = {demande})");
        await Copier("MOTIF_EVENEMENT", $"MTFEV_ID_EVNAT IN (SELECT EVNAT_ID_EVNAT FROM dbo.EVENEMENT_ATTENDU WHERE EVNAT_ID_DMND = {demande})");
        await Copier("DEMANDE_EDITION", $"DMNED_ID_DMND = {demande} AND DMNED_DATE_CREATION <= {envoyeLe}");
        await Copier("LIGNE_EDITION", $"LGEDT_ID_DMND = {demande}" + (etat == 'N' ? " AND LGEDT_CODE_MODELE_DOC LIKE 'ARECLAREJ%'" : ""));
        await Copier("INFO_DESTINATAIRE", $"INFDS_ID_INFDS IN (SELECT LGEDT_ID_INFDS FROM dbo.LIGNE_EDITION WHERE LGEDT_ID_DMND = {demande})");
        // Le dépôt était encore ouvert ; les autres demandes de l'affaire ne sont pas jouées.
        await Jouer(cn, $"UPDATE {LiensDuJeu.CibleDe("v2." + d2.Table)} SET {d2.Etat} = '5'; UPDATE jeu.DemandeV2 SET DMND_ETAT_DEMANDE = 'X' WHERE DMND_ID_DMND <> {demande};");
        if (etat == 'N') await Jouer(cn, $"UPDATE jeu.ReclamationMotifV2 SET MTFEV_ETAT_SURVENU = 0 WHERE EXISTS (SELECT 1 FROM jeu.DemandeV2 WHERE DMND_ID_DMND = {demande} AND DMND_ETAT_DEMANDE <> 'N'); UPDATE jeu.DemandeV2 SET DMND_ETAT_DEMANDE = 'N' WHERE DMND_ID_DMND = {demande};");
        if (m["action_"] is int action)
            await Jouer(cn, "SET IDENTITY_INSERT rcs.Action ON; INSERT INTO rcs.Action (Id, IdInscriptionRegistre, IdDepot, CodeProcessus, EtatAction) VALUES (@a, @i, @d, @p, '1'); SET IDENTITY_INSERT rcs.Action OFF;",
                ("@a", action), ("@i", m["inscription"]), ("@d", m["depot"]), ("@p", m["processus"]?.ToString()?.Trim()));
        var erreurs = await PreparerReponsesAsync(greffe, commune, sansPdf: true);
        if (erreurs.Count > 0) return ("refusée (" + string.Join(" ", erreurs) + ")", false);
        var v3 = (await Lignes(edi, "SELECT f.Id, f.Reference r, f.Flux x, s.Nom n FROM edi.FluxSortant f JOIN edi.FichierSortant s ON s.Id = f.IdFichier")).SingleOrDefault();
        if (v3 is null) return ("rien de préparé", false);
        var ecarts = new List<string>();
        var octets = (byte[])v3["x"]!;
        ReponsesProduites.AppendData(octets);
        // Jusqu'au 08/04/2025 à 13 h 50, RIG v2 finissait ses lignes par \r\n (relevé dans EDI_GREFFE_2025) ; par \n depuis, comme la V3.
        if ((DateTime)m["MAJFO_DATE_CREATION"]! < new DateTime(2025, 4, 8, 13, 50, 0)) octets = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(octets).Replace("\n", "\r\n"));
        if (flux["x"] is byte[] attendu) { if (!attendu.AsSpan().SequenceEqual(octets)) ecarts.Add("JSON"); }
        else if (Convert.ToInt32(flux["l"], CultureInfo.InvariantCulture) != octets.Length) ecarts.Add($"longueur du JSON {flux["l"]} -> {octets.Length}");
        // Le nom de la demande se corrige après coup ; le reste de la référence ne bouge pas.
        static string SansNom(string? r) { var t = r ?? ""; var i = t.IndexOf(";NomDemande=", StringComparison.Ordinal); return i < 0 ? t : t[..i]; }
        if (SansNom((string?)flux["r"]) != SansNom((string?)v3["r"])) ecarts.Add("référence");
        var lettres = (await Lignes(edi, "SELECT Nom FROM edi.PieceJointeSortant ORDER BY Id")).Select(l => l["Nom"]!.ToString()!).ToList();
        if (!lettres.SequenceEqual(joints)) ecarts.Add($"documents [{string.Join(", ", joints)}] -> [{string.Join(", ", lettres)}]");
        var ligne = (await Lignes(cn, $"SELECT * FROM {LiensDuJeu.CibleDe("v2." + d2.Suivi)} WHERE MAJFO_ID_FLUSOR = {v3["Id"]}")).Single();
        ecarts.AddRange(new[] { d2.Lien, "MAJFO_SENS", "MAJFO_NUM_ORDRE", "MAJFO_INDICE_TRANS", "MAJFO_ID_INSRC", "MAJFO_ID_DPTRC", "MAJFO_ID_EVATDT", "MAJFO_CLOTUREE", "MAJFO_EMETTEUR" }.Where(ligne.ContainsKey)
            .Where(c => Texte(m[c]) != Texte(ligne[c])).Select(c => $"{c} {Texte(m[c])} -> {Texte(ligne[c])}"));
        if (flux["f"] is int fichier && (await Lignes(EdiDev, $"SELECT FICSOR_NOM_FICHIER n FROM dbo.FICHIER_SORTANT WHERE FICSOR_ID_FICSOR = {fichier}")).FirstOrDefault()?["n"] is string nom && nom != (string)v3["n"]!) ecarts.Add("nom du fichier");
        return (ecarts.Count == 0 ? null : string.Join(", ", ecarts), flux["x"] is byte[]);
    }
}
