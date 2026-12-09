using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;
using RigV3.Contrats.EcransGeneres;
using RigV3.Contrats.EcransMain;
using RigV3.Serveur.Socle.EcransMain;
using RigV3Desktop;
using RigV3Desktop.Pont;

// fix-ok: ajout, pas un correctif -- fichier neuf du lot 25 (plan-0b5d53ce, 04/12/2026) ; trois corrections de relecture AVANT la premiere
// execution (usings manquants, dates tronquees au jour, 422 au lieu d'une exception du serveur en memoire). Aucune n'est une panne mesuree.
// Banc du LOT 25 (plan-0b5d53ce, 04/12/2026) : « Clôture », mode « Convocations à imprimer » (mode 3 de RIG v2, OPE_RESULTATS.cs:546-700).
// La liste (LectureCloture.ConvocationsAImprimerAsync) et le geste (EcritureCloture.ConvoquerRequetesAsync) sont joués par le vrai serveur en
// mémoire, sur une base jetable. Chaque refus a son jumeau accepté ; un refus n'écrit RIEN (évènements et demandes comptés avant et après).
// Identifiants : a partir de 3 500 000 (lot 25 : 35 x 100 000, meme regle que le lot 20).
// fix-ok: pas un correctif -- lot 25 (plan-0b5d53ce, 04/12/2026) : AJOUT de la section 7 (« Liste préparatoire », mode 4 de RIG v2) en fin de
// JouerAsync, et de ses deux aides (ListePreparatoire, EcritsListe) ; les sections 1 à 6 (convocations) ne changent pas. Aucun défaut corrigé.

/// <summary>Ce que Program.cs prete au banc du lot 25 (meme forme que le lot 20).</summary>
internal sealed record BancLot25(Func<string, (string Nom, object? Valeur)[], Task> ExecuterSql, Action<bool, string> Verifier, string Connexion,
                                 ClientServeur Client, HttpClient Http, JsonSerializerOptions Json, string Greffe, string GreffeAbsent,
                                 DateTime Jour)
{
    // Les instances du banc : 3500201 la seule a convoquer ; les quatre autres, chacune une raison de ne PAS l'etre.
    private const int Convoquable = 3500201, AvantLivraison = 3500202, DejaConvoquee = 3500203, AutreCode = 3500204, Jugee = 3500205;
    private const string CodeConvocation = "CLOTCONV3", CodeRequete = "FCLOT25";
    // La requête numérisée : le DÉBITEUR (acte PC, sa requête n'est pas éditée), une pièce SANS GUID (refus), et la pièce de 3500201 (éditée).
    private const int DebiteurRequete = 3500206, PieceSansGuid = 3500207;
    private const string GuidRequete = "6F1D0A3B-2C4E-4B8A-9D7E-1A2B3C4D5E61", GuidRequeteDebiteur = "6F1D0A3B-2C4E-4B8A-9D7E-1A2B3C4D5E62";

    private Task Sql(string sql, (string Nom, object? Valeur)[] p) => ExecuterSql(sql, p);

    private void Exiger(bool ok, string quoi) => Verifier(ok, quoi);

    private async Task<string> Lire(string sql, params (string Nom, object? Valeur)[] p)
    {
        await using var cn = new SqlConnection(Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand(sql, cn);
        foreach (var (nom, valeur) in p) cmd.Parameters.AddWithValue(nom, valeur ?? DBNull.Value);
        return Convert.ToString(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) ?? "";
    }

    /// <summary>La liste « Convocations à imprimer » telle que l'ecran la lit (POST, sans corps).</summary>
    private async Task<EnrolementsClotureLus> Liste()
    {
        var reponse = await Http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesCloture.ConvocationsAImprimer, Greffe), new { }, Json);
        return (await reponse.Content.ReadFromJsonAsync<EnrolementsClotureLus>(Json))!;
    }

    /// <summary>Le geste « Convocations à imprimer » sur ces instances (route POST, comme l'ecran).</summary>
    private async Task<(HttpStatusCode Statut, ResultatGeste? R)> Geste(string[] ids)
    {
        var reponse = await Http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesCloture.ConvocationsRequete, Greffe),
            new GesteEcran(TypeGeste.Agir, ids, new Dictionary<string, string>()) { Nom = "Convocations à imprimer" }, Json);
        return (reponse.StatusCode, await reponse.Content.ReadFromJsonAsync<ResultatGeste>(Json));
    }

    /// <summary>Un refus : le geste ne fait rien, le serveur le dit par 422, et rien n'est écrit (evenements et demandes comptés avant et après).</summary>
    private async Task Refus(string[] ids, string quoi, string attendu)
    {
        var avant = await Ecrits();
        var (statut, r) = await Geste(ids);
        var apres = await Ecrits();
        Exiger(statut == HttpStatusCode.UnprocessableEntity && r is { Fait: false } && (r.Message ?? "").Contains(attendu, StringComparison.Ordinal)
               && apres == avant,
            $"Convocations, refus : {quoi} -> 422, « {attendu} » et RIEN d'ecrit (rendu {(int)statut} « {r?.Message} », ecrits {avant} -> {apres})");
    }

    /// <summary>La liste préparatoire (mode 4) sur ces PC, comme l'écran la demande (route POST, geste « Agir »).</summary>
    private async Task<(HttpStatusCode Statut, ResultatGeste? R)> ListePreparatoire(string[] ids)
    {
        var reponse = await Http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesCloture.ListePreparatoire, Greffe),
            new GesteEcran(TypeGeste.Agir, ids, new Dictionary<string, string>()) { Nom = "Liste préparatoire à l'enrôlement" }, Json);
        return (reponse.StatusCode, await reponse.Content.ReadFromJsonAsync<ResultatGeste>(Json));
    }

    /// <summary>Les écritures de la liste préparatoire : les demandes « Liste préparatoire », les éditions de sa maquette, et TOUS les évènements.</summary>
    private async Task<string> EcritsListe() => await Lire(
        "SELECT CONVERT(varchar(10), (SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_NOM LIKE N'Liste préparatoire%')) + '|' + "
        + "CONVERT(varchar(10), (SELECT COUNT(*) FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE = 'CLOT_LIST_PREP_MAQ')) + '|' + "
        + "CONVERT(varchar(10), (SELECT COUNT(*) FROM v2.EVENEMENT_PROCEDURE))");

    /// <summary>Les écritures du geste : les évènements de convocation et les demandes « Impr. Convocs » du banc.</summary>
    private async Task<string> Ecrits() => await Lire(
        "SELECT CONVERT(varchar(10), (SELECT COUNT(*) FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_CODE_EVE_PRO = @c)) + '|' + "
        + "CONVERT(varchar(10), (SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_NOM LIKE N'Impr. Convocs%'))",
        ("@c", CodeConvocation));

    public async Task JouerAsync()
    {
        // La base du banc : le compteur des demandes (comme RIG_DEV), la clôture sur requête, un dossier PM, cinq instances.
        var aujourdhui = Jour.Date;
        var livraison = aujourdhui.AddDays(-60);
        var enrolement = aujourdhui.AddDays(-10);
        var avantLivraison = aujourdhui.AddDays(-120);
        // Le compteur des arrivées du jour (num.Compteur, comme ParcoursLot7.cs:188-190) : toute demande créée par le socle (CreationV2.EnregistrerDemandeAsync)
        // prend un numéro ARRD dès que la base porte v2.ARRIVEE. Sans lui, chaque geste qui crée une demande échoue en « Type de numéro inconnu ».
        await Sql("""
            INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut)
                VALUES ('ARRD', YEAR(@maintenant), DATEPART(dayofyear, @maintenant), 'Numéro des arrivées, type Demande', 'LAQC', 2, 'A', '', 5, 1);
            """, [("@maintenant", DateTime.Now)]);
        // Les colonnes que la base du banc ne porte pas encore (RIG v2 les a : CODE_EVE_PRO.R_CODEEVEPRO_TYPE_EVE_PRO, INSTANCE.INSTN_NUM_REP_GENERAL,
        // DECISION_JUDICIAIRE.DCJDC_NUM_ORDRE). Dans un lot A PART : SQL Server compile un lot entier avant son ALTER (comme Lot20.cs).
        await Sql("""
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_TYPE_EVE_PRO') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_TYPE_EVE_PRO varchar(1) NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_NUM_REP_GENERAL') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NUM_REP_GENERAL varchar(20) NULL;
            IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_NUM_ORDRE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_NUM_ORDRE smallint NULL;
            IF OBJECT_ID(N'v2.CEP_EDITION') IS NULL
                CREATE TABLE v2.CEP_EDITION (CEPED_ID_CEPED int NOT NULL PRIMARY KEY, CEPED_CODE_EVE_PRO varchar(40) NOT NULL,
                    CEPED_TYPE_EP varchar(1) NOT NULL, CEPED_CODE_EDITION varchar(40) NOT NULL, CEPED_DESTI_MODE_ENVOI varchar(10) NULL,
                    CEPED_CONDITION varchar(255) NULL);
            -- Les tables que la lecture de l'onglet « Enrôlement / requête » interroge (RequeteEnrolements) : parties, appels, audiences, actes.
            -- Presentes ou non dans la base du banc, elles portent chacune les colonnes lues (ALTER gardes, comme Lot20.cs).
            IF OBJECT_ID(N'v2.PARTIE') IS NULL CREATE TABLE v2.PARTIE (PRT_ID_PRT int NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.PARTIE', 'PRT_ID_INSTN') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_INSTN int NULL;
            IF COL_LENGTH('v2.PARTIE', 'PRT_NUM_ORDRE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_NUM_ORDRE smallint NULL;
            IF COL_LENGTH('v2.PARTIE', 'PRT_QUALIF_PARTIE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_QUALIF_PARTIE varchar(5) NULL;
            IF COL_LENGTH('v2.PARTIE', 'PRT_DESIGNATION') IS NULL ALTER TABLE v2.PARTIE ADD PRT_DESIGNATION varchar(255) NULL;
            IF OBJECT_ID(N'v2.APPEL_AFFAIRE') IS NULL CREATE TABLE v2.APPEL_AFFAIRE (APPAF_ID_APPAF int NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.APPEL_AFFAIRE', 'APPAF_ID_INSTN') IS NULL ALTER TABLE v2.APPEL_AFFAIRE ADD APPAF_ID_INSTN int NULL;
            IF COL_LENGTH('v2.APPEL_AFFAIRE', 'APPAF_ID_ADNC') IS NULL ALTER TABLE v2.APPEL_AFFAIRE ADD APPAF_ID_ADNC int NULL;
            IF COL_LENGTH('v2.APPEL_AFFAIRE', 'APPAF_NUM_ORDRE') IS NULL ALTER TABLE v2.APPEL_AFFAIRE ADD APPAF_NUM_ORDRE smallint NULL;
            IF COL_LENGTH('v2.APPEL_AFFAIRE', 'APPAF_TYPE_CLASSEMENT') IS NULL ALTER TABLE v2.APPEL_AFFAIRE ADD APPAF_TYPE_CLASSEMENT varchar(10) NULL;
            IF COL_LENGTH('v2.APPEL_AFFAIRE', 'APPAF_HEURE_APPEL') IS NULL ALTER TABLE v2.APPEL_AFFAIRE ADD APPAF_HEURE_APPEL varchar(5) NULL;
            IF OBJECT_ID(N'v2.AUDIENCE_CABINET') IS NULL CREATE TABLE v2.AUDIENCE_CABINET (AUDNC_ID_ADNC int NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.AUDIENCE_CABINET', 'AUDNC_DATE') IS NULL ALTER TABLE v2.AUDIENCE_CABINET ADD AUDNC_DATE datetime NULL;
            IF COL_LENGTH('v2.AUDIENCE_CABINET', 'AUDNC_HEURE') IS NULL ALTER TABLE v2.AUDIENCE_CABINET ADD AUDNC_HEURE varchar(5) NULL;
            IF COL_LENGTH('v2.AUDIENCE_CABINET', 'AUDNC_CHAMBRE') IS NULL ALTER TABLE v2.AUDIENCE_CABINET ADD AUDNC_CHAMBRE varchar(40) NULL;
            IF OBJECT_ID(N'v2.CODE_ACTE_PROCE') IS NULL CREATE TABLE v2.CODE_ACTE_PROCE (R_CODEACTEPR_VALEUR varchar(10) NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.CODE_ACTE_PROCE', 'R_CODEACTEPR_LIBELLE_ECRAN') IS NULL ALTER TABLE v2.CODE_ACTE_PROCE ADD R_CODEACTEPR_LIBELLE_ECRAN varchar(100) NULL;
            -- La demande, ses liens (2J instance, 2P PC, 2V évènement) et les éditions d'un évènement : les colonnes qu'ecrivent CreationV2 / EditionsV2 /
            -- EvenementsProcedureV2 / EditionsEvenement (celles du parcours de clôture, Sondes/Cloture.cs).
            IF OBJECT_ID(N'v2.DOSSIER_DEMANDE') IS NULL CREATE TABLE v2.DOSSIER_DEMANDE (DSSDM_ID_DSSDM int NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.DOSSIER_DEMANDE', 'DSSDM_ID_DMND') IS NULL ALTER TABLE v2.DOSSIER_DEMANDE ADD DSSDM_ID_DMND int NULL;
            IF COL_LENGTH('v2.DOSSIER_DEMANDE', 'DSSDM_CODE_SEQUENCEUR') IS NULL ALTER TABLE v2.DOSSIER_DEMANDE ADD DSSDM_CODE_SEQUENCEUR varchar(2) NULL;
            IF COL_LENGTH('v2.DOSSIER_DEMANDE', 'DSSDM_VALEUR_SEQUENCEUR') IS NULL ALTER TABLE v2.DOSSIER_DEMANDE ADD DSSDM_VALEUR_SEQUENCEUR varchar(40) NULL;
            IF COL_LENGTH('v2.DEMANDE', 'DMND_NUM_DEMANDE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NUM_DEMANDE varchar(20) NULL;
            IF COL_LENGTH('v2.DEMANDE', 'DMND_ETAT_DEMANDE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ETAT_DEMANDE varchar(1) NULL;
            IF COL_LENGTH('v2.DEMANDE', 'DMND_CODE_PROSS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_CODE_PROSS varchar(10) NULL;
            IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_AFFRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_AFFRE int NULL;
            IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM varchar(255) NULL;
            IF COL_LENGTH('v2.DEMANDE', 'DMND_NUM_INDICATIF') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NUM_INDICATIF varchar(14) NULL;
            IF COL_LENGTH('v2.DEMANDE', 'DMND_LES_NUMEROS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_LES_NUMEROS varchar(128) NULL;
            IF COL_LENGTH('v2.DEMANDE', 'DMND_DATE_CREATION') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_DATE_CREATION datetime NULL;
            IF COL_LENGTH('v2.DEMANDE', 'DMND_DATE_VALIDATION') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_DATE_VALIDATION datetime NULL;
            IF COL_LENGTH('v2.DEMANDE', 'DMND_EN_COURS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_EN_COURS bit NULL;
            IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM_UTILISATEUR') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM_UTILISATEUR varchar(100) NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_ID_PRCLL') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_ID_PRCLL int NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_ID_INSTN') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_ID_INSTN int NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_DATE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_DATE datetime NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_SURVENU') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_SURVENU bit NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_DELAI_EXPIRE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_DELAI_EXPIRE bit NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_DATE_MAXI') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_DATE_MAXI datetime NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_DATE_MINI') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_DATE_MINI datetime NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_DATE_FIXE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_DATE_FIXE datetime NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_NUMERO_SOURCE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_NUMERO_SOURCE varchar(36) NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_TYPE_EVE_PRO') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_TYPE_EVE_PRO varchar(1) NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_NUM_ORDRE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_NUM_ORDRE smallint NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_AVEC_PIECE_NUMERISE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_AVEC_PIECE_NUMERISE bit NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_NATURE_DOC_GED') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_NATURE_DOC_GED varchar(50) NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_TYPE_DEPOSANT_GED') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_TYPE_DEPOSANT_GED varchar(50) NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_PRCLL') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_PRCLL int NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_CODE_AFFAIRE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_CODE_AFFAIRE varchar(10) NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_AFFRE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_AFFRE int NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_NOM_COURANT') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NOM_COURANT varchar(250) NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_ENROLEMENT') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_ENROLEMENT datetime NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_SAISINE_GREFFE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_SAISINE_GREFFE datetime NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_NUMERO_SOURCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NUMERO_SOURCE varchar(36) NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_ETAT_INSTANCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ETAT_INSTANCE varchar(1) NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_ETAT_INFO') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ETAT_INFO varchar(1) NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_TYPE_INSTANCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_TYPE_INSTANCE varchar(2) NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_NAT_AFF_PART') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NAT_AFF_PART varchar(5) NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_NATURE_AFFAIRE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NATURE_AFFAIRE varchar(10) NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_ACTE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_ACTE datetime NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_AVEC_DEPOT') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_AVEC_DEPOT bit NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES bit NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_NATURE_DOC_GED') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_NATURE_DOC_GED varchar(50) NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_TYPE_DEPOSANT_GED') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_TYPE_DEPOSANT_GED varchar(50) NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_CODE_EVE_PRO_FUTUR') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_CODE_EVE_PRO_FUTUR varchar(10) NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_MOIS_DATE_FIXE') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_MOIS_DATE_FIXE tinyint NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_JOURS_DATE_FIXE') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_JOURS_DATE_FIXE tinyint NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_SEMAINES_DATE_FIXE') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_SEMAINES_DATE_FIXE tinyint NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_MOIS_DATE_MAXI') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_MOIS_DATE_MAXI tinyint NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_JOURS_DATE_MAXI') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_JOURS_DATE_MAXI tinyint NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_SEMAINES_DATE_MAXI') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_SEMAINES_DATE_MAXI tinyint NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_MOIS_DATE_MINI') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_MOIS_DATE_MINI tinyint NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_JOURS_DATE_MINI') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_JOURS_DATE_MINI tinyint NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_SEMAINES_DATE_MINI') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_SEMAINES_DATE_MINI tinyint NULL;
            IF COL_LENGTH('v2.CEP_EDITION', 'CEPED_AUTRE_PARAMETRE') IS NULL ALTER TABLE v2.CEP_EDITION ADD CEPED_AUTRE_PARAMETRE varchar(100) NULL;
            IF OBJECT_ID(N'v2.PARAMETRE_EDITION') IS NULL
                CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(100) NOT NULL,
                    PRMED_TYPE_GENERATION varchar(15) NULL, PRMED_LISTE varchar(4000) NOT NULL);
            IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_CODE_MAQUETTE') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_CODE_MAQUETTE varchar(40) NULL;
            IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_LIBELLE_DOCUMENT') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_LIBELLE_DOCUMENT varchar(300) NULL;
            IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_CODE_DOCUMENT') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_CODE_DOCUMENT varchar(20) NULL;
            IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_IMPRESSION') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_IMPRESSION bit NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ID_DMND') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ID_DMND int NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_PROCESSUS') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_PROCESSUS varchar(40) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_MAQUETTE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_MAQUETTE varchar(40) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LIBELLE_DOCUMENT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LIBELLE_DOCUMENT varchar(255) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_SOURCE varchar(40) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_SOURCE varchar(16) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_DESTINATAIRE varchar(16) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_DESTINATAIRE varchar(40) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_DESIGNATION_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_DESTINATAIRE varchar(10) NULL;
            -- Les destinataires institutionnels des éditions d'évènement (EditionsEvenementV2, « RMPC »), vides dans le banc.
            IF OBJECT_ID(N'v2.DESTINATAIRE_INSTITUTIONNEL') IS NULL CREATE TABLE v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE varchar(10) NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_TYPE') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_TYPE varchar(5) NULL;
            IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_LIBELLE') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_LIBELLE varchar(255) NULL;
            IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_ACTIF') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_ACTIF bit NULL;
            IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_ADRESSE_MAIL') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_ADRESSE_MAIL varchar(255) NULL;
            IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_BLOC_ADRESSE') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_BLOC_ADRESSE varchar(255) NULL;
            IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_DATE_DEMARRAGE_COFFRE') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_DATE_DEMARRAGE_COFFRE datetime NULL;
            IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_NOM_COFFRE') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_NOM_COFFRE varchar(255) NULL;
            -- Les parties de l'instance (demandeur « D », défendeur « F ») et leur civilité, que lisent les éditions de la convocation.
            IF COL_LENGTH('v2.PARTIE', 'PRT_CIVILITE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_CIVILITE varchar(7) NULL;
            IF COL_LENGTH('v2.PARTIE', 'PRT_NOM') IS NULL ALTER TABLE v2.PARTIE ADD PRT_NOM varchar(255) NULL;
            IF COL_LENGTH('v2.PARTIE', 'PRT_ID_ADRBS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_ADRBS int NULL;
            IF COL_LENGTH('v2.PARTIE', 'PRT_ID_DSRCS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_DSRCS int NULL;
            IF COL_LENGTH('v2.PARTIE', 'PRT_ID_NINSC') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_NINSC int NULL;
            IF COL_LENGTH('v2.PARTIE', 'PRT_ID_RPRTR') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_RPRTR int NULL;
            IF OBJECT_ID(N'v2.CIVILITE') IS NULL CREATE TABLE v2.CIVILITE (R_CIVILITE_VALEUR varchar(7) NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.CIVILITE', 'R_CIVILITE_ABREGE_EDIT') IS NULL ALTER TABLE v2.CIVILITE ADD R_CIVILITE_ABREGE_EDIT varchar(20) NULL;
            IF COL_LENGTH('v2.INSTANCE', 'INSTN_CODE_ACTE_PROCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_CODE_ACTE_PROCE varchar(10) NULL;
            -- La requête numérisée (OPE_RESULTATS.cs:676-716) : le code affaire (ses évènements de création), l'acte et son lien d'entité PC,
            -- la pièce VIDIGED de l'évènement (VGIDX_ID_EVNPR) et sa ligne GED. Les colonnes que la base du banc n'a pas encore sont ajoutées.
            -- Le filtre « non jugée et terminée » (RIG v2 JugéeEtTerminée, Instance.cs:1662) lit le type de décision (expertise ou non) et l'avant dire droit.
            IF OBJECT_ID(N'v2.TYPE_DECISION') IS NULL CREATE TABLE v2.TYPE_DECISION (R_TYPEDECISI_VALEUR varchar(10) NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_ADD_EXPERTISE') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_ADD_EXPERTISE bit NULL;
            IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_TYPE_DECISION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_TYPE_DECISION varchar(10) NULL;
            IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_AVANT_DIRE_DROIT') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_AVANT_DIRE_DROIT varchar(1) NULL;
            IF OBJECT_ID(N'v2.CODE_AFFAIRE') IS NULL CREATE TABLE v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR varchar(10) NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_CODE_EVE_PRO_CREA') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_CODE_EVE_PRO_CREA varchar(500) NULL;
            IF COL_LENGTH('v2.CODE_ACTE_PROCE', 'R_CODEACTEPR_ENTITEPC_DEMANDEUR') IS NULL ALTER TABLE v2.CODE_ACTE_PROCE ADD R_CODEACTEPR_ENTITEPC_DEMANDEUR varchar(10) NULL;
            IF OBJECT_ID(N'v2.LIEN_CODEACTEPROCE_ENTITEPC') IS NULL CREATE TABLE v2.LIEN_CODEACTEPROCE_ENTITEPC (LCAPE_CODE varchar(10) NOT NULL PRIMARY KEY);
            IF OBJECT_ID(N'v2.VIDIGED_INDEX') IS NULL CREATE TABLE v2.VIDIGED_INDEX (VGIDX_ID_VGIDX int NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_ID_EVNPR') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_ID_EVNPR int NULL;
            IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_LIBELLE') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_LIBELLE varchar(250) NULL;
            IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_GUID_DOCUMENT') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_GUID_DOCUMENT varchar(36) NULL;
            IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_TYPE_ENTITE') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_TYPE_ENTITE varchar(20) NULL;
            IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_GUID_DOSSIER') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_GUID_DOSSIER uniqueidentifier NULL;
            IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_EXTENSION') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_EXTENSION varchar(10) NULL;
            IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_DATE_RECEPTION') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_DATE_RECEPTION datetime NULL;
            IF OBJECT_ID(N'v2.GED_RIG') IS NULL CREATE TABLE v2.GED_RIG (GDRG_ID_GED_RIG int IDENTITY(1,1) NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.GED_RIG', 'GDRG_NUM_DOCUMENT') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_NUM_DOCUMENT varchar(36) NULL;
            IF COL_LENGTH('v2.GED_RIG', 'GDRG_GUID_VIDIGED') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_GUID_VIDIGED varchar(36) NULL;
            IF COL_LENGTH('v2.GED_RIG', 'GDRG_BASE_VIDIGED') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_BASE_VIDIGED varchar(20) NULL;
            IF COL_LENGTH('v2.GED_RIG', 'GDRG_EXTENSION') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_EXTENSION varchar(10) NULL;
            IF COL_LENGTH('v2.GED_RIG', 'GDRG_REFERENCE') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_REFERENCE varchar(100) NULL;
            IF COL_LENGTH('v2.GED_RIG', 'GDRG_LOGIN_NT_ARCHIVAGE') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_LOGIN_NT_ARCHIVAGE varchar(35) NULL;
            IF COL_LENGTH('v2.GED_RIG', 'GDRG_DATE_ARCHIVAGE') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_DATE_ARCHIVAGE datetime NULL;
            -- Les colonnes de la ligne d'édition que la requête écrit et que le banc relit (une colonne absente serait omise sans bruit).
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_GENERATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_GENERATION varchar(30) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_IMPRESSION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_IMPRESSION bit NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ENVOI_PAR_MAIL') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ENVOI_PAR_MAIL bit NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_PHASE_TRAITEMENT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_PHASE_TRAITEMENT varchar(1) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_RECTO_VERSO') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_RECTO_VERSO bit NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_SOURCE varchar(30) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_SOURCE varchar(36) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NUM_DOCUMENT_EDITION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NUM_DOCUMENT_EDITION varchar(40) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LES_NUMEROS') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LES_NUMEROS varchar(250) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LIBELLE_DOCUMENT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LIBELLE_DOCUMENT varchar(250) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_DESTINATAIRE varchar(30) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_DESTINATAIRE varchar(36) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_DESTINATAIRE varchar(20) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_DESIGNATION_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_DESIGNATION_DESTINATAIRE varchar(250) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_BLOC_ADRESSE_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(500) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ADRESSE_MAIL_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ADRESSE_MAIL_DESTINATAIRE varchar(250) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NOM_COFFRE_FORT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NOM_COFFRE_FORT varchar(100) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_PROCESSUS') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_PROCESSUS varchar(10) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_MEDIA') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_MEDIA varchar(10) NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_PAPIER') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_PAPIER varchar(10) NULL;
            """, []);
        await Sql("""
            IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'DMD')
                INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(@aujourdhui), 'LAQC', 2, 'D', 5, 1);
            INSERT INTO soc.Reglage (Code, Libelle, Valeur)
            SELECT r.Code, r.Libelle, r.Valeur FROM (VALUES
                ('CLOT_EVE_PRO_CONV', 'CLOT : évènement de convocation des requêtes', 'CLOTCONV3'),
                ('CLOT_CODE_AFFAIRE_AV2006', 'CLOT : code affaire de la clôture sur requête (avant 2006)', 'FCLOT25'),
                ('CLOT_DATE_LIV', 'CLOT : date de livraison de la clôture', CONVERT(varchar(10), @livraison, 23))) AS r (Code, Libelle, Valeur)
            WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.Code);
            IF NOT EXISTS (SELECT 1 FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = 'CLOTCONV3')
                INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO)
                VALUES ('CLOTCONV3', 'convocation sur requête en clôture', 'C');
            IF NOT EXISTS (SELECT 1 FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = 'CLOTREQ')
                INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO)
                VALUES ('CLOTREQ', N'requête de la clôture (pièce numérisée)', 'I');
            -- Le code affaire de la clôture sur requête crée l'évènement CLOTREQ : la pièce numérisée de la requête y est rattachée.
            IF NOT EXISTS (SELECT 1 FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = 'FCLOT25')
                INSERT INTO v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_CODE_EVE_PRO_CREA) VALUES ('FCLOT25', 'CLOTREQ');
            -- L'acte DEB a son demandeur au PC, lien existant : sa requête est celle du débiteur, qui n'est pas éditée (OPE_RESULTATS.cs:676-681).
            IF NOT EXISTS (SELECT 1 FROM v2.CODE_ACTE_PROCE WHERE R_CODEACTEPR_VALEUR = 'DEB')
                INSERT INTO v2.CODE_ACTE_PROCE (R_CODEACTEPR_VALEUR, R_CODEACTEPR_ENTITEPC_DEMANDEUR) VALUES ('DEB', 'PC');
            IF NOT EXISTS (SELECT 1 FROM v2.LIEN_CODEACTEPROCE_ENTITEPC WHERE LCAPE_CODE = 'PC')
                INSERT INTO v2.LIEN_CODEACTEPROCE_ENTITEPC (LCAPE_CODE) VALUES ('PC');
            -- La convocation d'une instance : une édition de type I (comme ED_CLOTLJ du parcours de clôture), au document interne (DI). Sans
            -- liste de paramètres (PRMED_LISTE), l'édition n'est pas écrite : EditionsEvenementV2.cs:365 reprend la règle de l'ancien RIG,
            -- EvenementProcedure.cs:2818 (ListeParametre.Parametres.Count > 0 avant de poser l'édition ; citation vérifiée le 04/12/2026).
            IF NOT EXISTS (SELECT 1 FROM v2.CEP_EDITION WHERE CEPED_CODE_EVE_PRO = 'CLOTCONV3')
                INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI, CEPED_CONDITION)
                VALUES (4500131, 'CLOTCONV3', 'I', 'CONV_REQ_CLOT', 'DI', '');
            IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = 'CONV_REQ_CLOT')
                INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION, PRMED_LISTE, PRMED_CODE_MAQUETTE, PRMED_LIBELLE_DOCUMENT,
                    PRMED_CODE_DOCUMENT, PRMED_IMPRESSION)
                VALUES ('CONV_REQ_CLOT', 'Convocation sur requête', 'FUSION_RIG',
                    '<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="3801_CONV_REQ_CLOT" CODE_PROCESSUS="EDIT_EPI" HAS_OBSERVATION="0" IMPRESSION="1" LIBELLE_DOCUMENT="Convocation sur requête" NOMBRE_EXEMPLAIRES="1" TYPE_GENERATION="FUSION_RIG" />',
                    'CONV_REQ', 'Convocation sur requête', 'CONVREQ', 1);
            INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL, PRCLL_ID_DSRCS, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_EXTERIEUR, PRCLL_CODE_CLOTURE,
                PRCLL_FORFAIT_FACTURE) VALUES (3500101, 2700001, 'P3500101', 'CONVOCATIONS SUR REQUETE', 0, NULL, 0);
            INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION) VALUES
                (3500201, @aujourdhui), (3500202, @aujourdhui), (3500203, @aujourdhui), (3500204, @aujourdhui), (3500205, @aujourdhui),
                (3500206, @aujourdhui), (3500207, @aujourdhui);
            INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_ID_AFFRE, INSTN_NUM_ROLE, INSTN_NUM_REP_GENERAL, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE,
                INSTN_ID_PRCLL, INSTN_DATE_ENROLEMENT, INSTN_DATE_SAISINE_GREFFE) VALUES
                (3500201, 3500201, '2026J35001', '2026J35001', 'REQUETE UN', 'FCLOT25', 3500101, @enrolement, @enrolement),
                (3500202, 3500202, '2026J35002', '2026J35002', 'AVANT LIVRAISON', 'FCLOT25', 3500101, @avantLivraison, @avantLivraison),
                (3500203, 3500203, '2026J35003', '2026J35003', 'DEJA CONVOQUEE', 'FCLOT25', 3500101, @enrolement, @enrolement),
                (3500204, 3500204, '2026J35004', '2026J35004', 'AUTRE CODE', 'AUTRE25', 3500101, @enrolement, @enrolement),
                (3500205, 3500205, '2026J35005', '2026J35005', 'JUGEE', 'FCLOT25', 3500101, @enrolement, @enrolement);
            -- Le DÉBITEUR (3500206, acte DEB : sa requête n'est pas éditée) et la PIÈCE SANS GUID (3500207, le geste la refuse) : listables, comme 3500201.
            INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_ID_AFFRE, INSTN_NUM_ROLE, INSTN_NUM_REP_GENERAL, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE,
                INSTN_CODE_ACTE_PROCE, INSTN_ID_PRCLL, INSTN_DATE_ENROLEMENT, INSTN_DATE_SAISINE_GREFFE) VALUES
                (3500206, 3500206, '2026J35006', '2026J35006', 'DEBITEUR DE SA REQUETE', 'FCLOT25', 'DEB', 3500101, @enrolement, @enrolement),
                (3500207, 3500207, '2026J35007', '2026J35007', 'PIECE SANS GUID', 'FCLOT25', NULL, 3500101, @enrolement, @enrolement);
            -- Les parties de l'instance convoquée : le demandeur (D, la saisine d'office) et le défendeur (F, le débiteur de la requête).
            INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_QUALIF_PARTIE, PRT_CIVILITE, PRT_NOM, PRT_DESIGNATION) VALUES
                (3500501, 3500201, 1, 'D', 'PM', N'Saisine d''office', N'Saisine d''office'),
                (3500502, 3500201, 2, 'F', 'PM', N'DEBITEUR REQUETE', N'DEBITEUR REQUETE'),
                (3500503, 3500206, 1, 'D', 'PM', N'Saisine d''office', N'Saisine d''office'),
                (3500504, 3500206, 2, 'F', 'PM', N'DEBITEUR DE SA REQUETE', N'DEBITEUR DE SA REQUETE'),
                (3500505, 3500207, 1, 'D', 'PM', N'Saisine d''office', N'Saisine d''office'),
                (3500506, 3500207, 2, 'F', 'PM', N'PIECE SANS GUID', N'PIECE SANS GUID');
            IF NOT EXISTS (SELECT 1 FROM v2.CIVILITE WHERE R_CIVILITE_VALEUR = 'PM')
                INSERT INTO v2.CIVILITE (R_CIVILITE_VALEUR, R_CIVILITE_ABREGE_EDIT) VALUES ('PM', 'PM');
            INSERT INTO v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_ID_PRCLL, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE)
                VALUES (3500301, 3500203, 3500101, 'CLOTCONV3', @enrolement, 1, 0);
            -- Deux types propres au lot : un jugement de fond (J25) et une expertise (X25, R_TYPEDECISI_ADD_EXPERTISE = 1, colonne ajoutée ci-dessus).
            INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_ADD_EXPERTISE)
            SELECT v.Code, v.Libelle, v.Expertise FROM (VALUES ('J25', N'Jugement du banc lot 25', 0), ('X25', N'Expertise du banc lot 25', 1))
                AS v (Code, Libelle, Expertise)
            WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_DECISION AS t WHERE t.R_TYPEDECISI_VALEUR = v.Code);
            -- La décision « jugée et terminée » : DEUX décisions de fond (3500205 est exclue). Le DÉBITEUR (3500206) n'en a qu'une de fond et une
            -- EXPERTISE (type X) : l'expertise ne compte pas, il reste à convoquer (RIG v2 : une seule décision ne sort pas l'instance de la liste).
            INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION)
                VALUES (3500401, 3500205, 1, @enrolement, @enrolement, 'J25'), (3500402, 3500205, 2, @enrolement, @enrolement, 'J25'),
                       (3500403, 3500206, 1, @enrolement, @enrolement, 'J25'), (3500404, 3500206, 2, @enrolement, @enrolement, 'X25');
            -- La requête de chaque instance : son évènement CLOTREQ (créé par le code affaire), et la pièce numérisée rattachée à cet évènement.
            INSERT INTO v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_ID_PRCLL, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE)
                VALUES (3500302, 3500201, 3500101, 'CLOTREQ', @enrolement, 1, 0), (3500303, 3500206, 3500101, 'CLOTREQ', @enrolement, 1, 0),
                       (3500304, 3500207, 3500101, 'CLOTREQ', @enrolement, 1, 0);
            -- La pièce de la base V2 : GUID VidiGED en uniqueidentifier NOT NULL (VGIDX_GUID_DOCUMENT), extension, date de réception et dossier obligatoires.
            -- « Sans GUID » = le GUID vide (00000000-…) : le geste le refuse (rien n'est rangé en GED).
            INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_ID_EVNPR, VGIDX_LIBELLE, VGIDX_GUID_DOCUMENT, VGIDX_GUID_DOSSIER, VGIDX_EXTENSION,
                VGIDX_DATE_RECEPTION, VGIDX_TYPE_ENTITE) VALUES
                (3500601, 3500302, N'Requête numérisée 2026J35001', @guidRequete, NEWID(), 'PDF', @enrolement, 'INSTANCE'),
                (3500602, 3500303, N'Requête numérisée du débiteur', @guidDebiteur, NEWID(), 'PDF', @enrolement, 'INSTANCE'),
                (3500603, 3500304, N'Requête sans GUID', @guidVide, NEWID(), 'PDF', @enrolement, 'INSTANCE');
            """, [("@aujourdhui", aujourdhui), ("@livraison", livraison), ("@enrolement", enrolement), ("@avantLivraison", avantLivraison),
                  ("@guidRequete", GuidRequete), ("@guidDebiteur", GuidRequeteDebiteur), ("@guidVide", Guid.Empty.ToString())]);

        // 1. La LISTE ne porte que l'instance sur requête, enrôlée depuis la livraison, sans convocation ni décision.
        var liste = await Liste();
        var mes = liste.Lignes.Where(l => l.IdInstance is >= 3500201 and <= 3500207).Select(l => l.IdInstance).OrderBy(i => i).ToArray();
        Exiger(mes.SequenceEqual(new[] { Convoquable, DebiteurRequete, PieceSansGuid }),
            $"Convocations : la liste ne porte que les instances sur requête, enrôlées depuis la livraison, sans convocation ni décision ({string.Join(",", mes)})");
        var ligne = liste.Lignes.Single(l => l.IdInstance == Convoquable);
        Exiger(ligne is { NumRole: "2026J35001", NumPc: "P3500101", Convocation: "" } && ligne.Enrolement?.Date == enrolement,
            $"Convocations : la ligne porte le rôle, la PC et la date d'enrôlement de l'instance, sans convocation ({ligne})");

        // 2. Les JUMEAUX refusés : chacun une raison, rien d'écrit.
        var ecritsAvant = await Ecrits();
        await Refus([AvantLivraison.ToString(CultureInfo.InvariantCulture)], "instance enrôlée avant la livraison",
            "n'est pas à imprimer en convocation");
        await Refus([DejaConvoquee.ToString(CultureInfo.InvariantCulture)], "instance déjà convoquée", "n'est pas à imprimer en convocation");
        await Refus([AutreCode.ToString(CultureInfo.InvariantCulture)], "instance qui n'est pas sur requête", "n'est pas à imprimer en convocation");
        await Refus([Jugee.ToString(CultureInfo.InvariantCulture)], "instance jugée et terminée (deux décisions de fond)", "n'est pas à imprimer en convocation");
        await Refus([], "aucune instance cochée", EcritureCloture.AucuneInstanceConvocation);
        await Refus(["abc"], "identifiant qui n'est pas une instance", "n'est pas l'identifiant d'une instance de clôture");
        // La pièce numérisée SANS GUID VidiGED : elle ne peut pas être rangée en GED, le geste refuse (la convocation déjà écrite dans la transaction
        // est annulée : rien n'est enregistré, comme les autres refus).
        await Refus([PieceSansGuid.ToString(CultureInfo.InvariantCulture)], "requête numérisée sans GUID VidiGED", "n'a pas de GUID VidiGED");
        Exiger(await Ecrits() == ecritsAvant, "Convocations : aucun refus n'a rien écrit (évènements et demandes inchangés)");

        // 3. Le geste ACCEPTÉ : une demande « Impr. Convocs », l'évènement de convocation à la date d'enrôlement, ses liens, ses éditions.
        var (statut, ok) = await Geste([Convoquable.ToString(CultureInfo.InvariantCulture)]);
        Exiger(statut == HttpStatusCode.OK && ok is { Fait: true, Ids: ["3500201"] },
            $"Convocations : le geste sur l'instance 3500201 est fait, rendu avec l'instance (statut {(int)statut}, « {ok?.Message} »)");
        // L'évènement est porté par l'INSTANCE (EVNPR_ID_INSTN), survenu, daté de l'enrôlement (comme AddEvenementProcedureSurvenu).
        var evenement = await Lire("""
            SELECT CONCAT(CONVERT(varchar(8), e.EVNPR_DATE, 112), '|', CONVERT(int, e.EVNPR_SURVENU))
            FROM v2.EVENEMENT_PROCEDURE AS e WHERE e.EVNPR_ID_INSTN = @i AND e.EVNPR_CODE_EVE_PRO = @c AND e.EVNPR_ID_EVNPR <> 3500301
            """, ("@i", Convoquable), ("@c", CodeConvocation));
        Exiger(evenement == $"{enrolement:yyyyMMdd}|1",
            $"Convocations : l'évènement CLOTCONV3 est SURVENU à la date d'enrôlement, porté par l'instance ({evenement})");
        var demande = await Lire("""
            SELECT CONCAT(d.DMND_CODE_PROSS, '|', d.DMND_NOM, '|', d.DMND_ETAT_DEMANDE, '|', CONVERT(varchar(10), d.DMND_ID_AFFRE))
            FROM v2.DEMANDE AS d JOIN v2.DOSSIER_DEMANDE AS dd ON dd.DSSDM_ID_DMND = d.DMND_ID_DMND
            WHERE dd.DSSDM_CODE_SEQUENCEUR = '2J' AND dd.DSSDM_VALEUR_SEQUENCEUR = '3500201' AND d.DMND_NOM LIKE N'Impr. Convocs%'
            """);
        Exiger(demande == "CLOT|Impr. Convocs : REQUETE UN|V|3500201",
            $"Convocations : la demande « Impr. Convocs : REQUETE UN » (processus CLOT, validée, sur l'affaire) est liée à l'instance par 2J ({demande})");
        var liens = await Lire("""
            SELECT CONCAT(SUM(CASE WHEN dd.DSSDM_CODE_SEQUENCEUR = '2P' AND dd.DSSDM_VALEUR_SEQUENCEUR = '3500101' THEN 1 ELSE 0 END), '|',
                          SUM(CASE WHEN dd.DSSDM_CODE_SEQUENCEUR = '2V' THEN 1 ELSE 0 END))
            FROM v2.DOSSIER_DEMANDE AS dd JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = dd.DSSDM_ID_DMND
            WHERE d.DMND_NOM LIKE N'Impr. Convocs : REQUETE UN'
            """);
        Exiger(liens == "1|1", $"Convocations : la demande porte son lien 2P (la PC) et son lien 2V (l'évènement de convocation) ({liens})");
        var editions = await Lire("""
            SELECT CONVERT(varchar(10), COUNT(*)) FROM v2.DEMANDE_EDITION AS de JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = de.DMNED_ID_DMND
            WHERE d.DMND_NOM LIKE N'Impr. Convocs : REQUETE UN' AND (de.DMNED_CODE_ENTITE_SOURCE IS NULL OR de.DMNED_CODE_ENTITE_SOURCE <> 'VIDIGED_INDEX')
            """);
        Exiger(editions == "1", $"Convocations : la convocation est dans la file des éditions de la demande, une fois ; la requête numérisée (3 bis) n'est pas comptée ({editions})");

        // 3 bis. LA REQUÊTE NUMÉRISÉE (RIG v2 OPE_RESULTATS.cs:676-716) : une ligne par destinataire de la convocation (ici une), source
        // VIDIGED_INDEX, numéros et destinataire COPIÉS de la convocation, forme des lignes VIDIGED de RIG_DEV (EMISSION_SIMPLE, impression,
        // recto verso, phase E, pas d'envoi par mail), et sa ligne GED (le GUID, base judiciaire, extension PDF).
        var requete = await Lire("""
            SELECT CONCAT(COUNT(*), '|', MAX(x.Libelle), '|', MAX(x.Valeur), '|', MAX(x.Genere), '|', MAX(x.Impr), '|', MAX(x.Mail), '|',
                          MAX(x.Phase), '|', MAX(x.Recto), '|', MAX(x.Media), '|', MAX(x.Papier), '|', MAX(x.Processus), '|', SUM(x.Copie), '|', SUM(x.Ged))
            FROM (
                SELECT de.DMNED_LIBELLE_DOCUMENT AS Libelle, de.DMNED_VALEUR_ID_SOURCE AS Valeur, de.DMNED_TYPE_GENERATION AS Genere,
                       CONVERT(int, de.DMNED_IMPRESSION) AS Impr, CONVERT(int, de.DMNED_ENVOI_PAR_MAIL) AS Mail,
                       de.DMNED_PHASE_TRAITEMENT AS Phase, CONVERT(int, de.DMNED_RECTO_VERSO) AS Recto,
                       de.DMNED_MEDIA AS Media, de.DMNED_TYPE_PAPIER AS Papier, ISNULL(de.DMNED_CODE_PROCESSUS, 'NULL') AS Processus,
                       CASE WHEN EXISTS (SELECT 1 FROM v2.DEMANDE_EDITION AS c WHERE c.DMNED_ID_DMND = de.DMNED_ID_DMND AND c.DMNED_ID_DMNED <> de.DMNED_ID_DMNED
                                         AND ISNULL(c.DMNED_LES_NUMEROS, '') = ISNULL(de.DMNED_LES_NUMEROS, '')
                                         AND ISNULL(c.DMNED_CODE_ENTITE_DESTINATAIRE, '') = ISNULL(de.DMNED_CODE_ENTITE_DESTINATAIRE, '')
                                         AND ISNULL(c.DMNED_DESIGNATION_DESTINATAIRE, '') = ISNULL(de.DMNED_DESIGNATION_DESTINATAIRE, '')) THEN 1 ELSE 0 END AS Copie,
                       CASE WHEN EXISTS (SELECT 1 FROM v2.GED_RIG AS g WHERE g.GDRG_GUID_VIDIGED = @guid AND g.GDRG_NUM_DOCUMENT = de.DMNED_NUM_DOCUMENT_EDITION)
                            THEN 1 ELSE 0 END AS Ged
                FROM v2.DEMANDE AS d JOIN v2.DEMANDE_EDITION AS de ON de.DMNED_ID_DMND = d.DMND_ID_DMND
                WHERE d.DMND_NOM LIKE N'Impr. Convocs : REQUETE UN' AND de.DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX'
            ) AS x
            """, ("@guid", GuidRequete));
        // Empreinte comparée à RIG_DEV (SELECT lu le 04/12/2026 : 41 éditions VIDIGED à l'impression, EMISSION_SIMPLE|1|0|E|1|IMPR|NORMAL|NULL).
        Exiger(requete == "1|Requête numérisée 2026J35001|3500601|EMISSION_SIMPLE|1|0|E|1|IMPR|NORMAL|NULL|1|1",
            $"Convocations : la requête numérisée est éditée une fois, source VIDIGED 3500601, copie de la convocation, GED liée ({requete})");
        var ged = await Lire("SELECT CONCAT(COUNT(*), '|', MAX(GDRG_BASE_VIDIGED), '|', MAX(GDRG_EXTENSION)) FROM v2.GED_RIG WHERE GDRG_GUID_VIDIGED = @guid",
            ("@guid", GuidRequete));
        Exiger(ged == "1|JUDICIAIRE|PDF", $"Convocations : la pièce est rangée en GED une fois (base JUDICIAIRE, PDF) ({ged})");

        // 3 ter. LE DÉBITEUR (acte PC) : sa convocation est éditée, sa requête NON (son lien d'entité est PC, OPE_RESULTATS.cs:676-681), alors
        // que sa pièce existe : le jumeau de la requête numérisée.
        var (statutDebiteur, okDebiteur) = await Geste([DebiteurRequete.ToString(CultureInfo.InvariantCulture)]);
        Exiger(statutDebiteur == HttpStatusCode.OK && okDebiteur is { Fait: true },
            $"Convocations : le débiteur (acte PC) est convoqué (statut {(int)statutDebiteur}, « {okDebiteur?.Message} »)");
        var pieceDebiteur = await Lire("""
            SELECT CONCAT((SELECT COUNT(*) FROM v2.VIDIGED_INDEX WHERE VGIDX_ID_VGIDX = 3500602), '|',
                          (SELECT COUNT(*) FROM v2.DEMANDE_EDITION AS de JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = de.DMNED_ID_DMND
                           WHERE d.DMND_NOM LIKE N'Impr. Convocs : DEBITEUR DE SA REQUETE' AND de.DMNED_CODE_ENTITE_SOURCE = 'VIDIGED_INDEX'), '|',
                          (SELECT COUNT(*) FROM v2.DEMANDE_EDITION AS de JOIN v2.DEMANDE AS d ON d.DMND_ID_DMND = de.DMNED_ID_DMND
                           WHERE d.DMND_NOM LIKE N'Impr. Convocs : DEBITEUR DE SA REQUETE'))
            """);
        Exiger(pieceDebiteur == "1|0|1",
            $"Convocations, débiteur (acte PC) : sa pièce existe, sa requête n'est PAS éditée, sa convocation l'est (pièce|requête|éditions = {pieceDebiteur})");

        // 4. La liste ne porte plus l'instance convoquée ; le geste refuse de la reconvoquer (jumeau du geste accepté).
        var apres = await Liste();
        Exiger(!apres.Lignes.Any(l => l.IdInstance == Convoquable), "Convocations : l'instance convoquée sort de la liste");
        await Refus([Convoquable.ToString(CultureInfo.InvariantCulture)], "reconvocation de la même instance", "n'est pas à imprimer en convocation");

        // 5. Le reglage de la convocation absent : la liste est vide, le geste refuse (rien d'écrit).
        await Sql("DELETE FROM soc.Reglage WHERE Code = 'CLOT_EVE_PRO_CONV';", []);
        var sansCode = await Liste();
        Exiger(sansCode.Lignes.Length == 0 && sansCode.Total == 0, "Convocations, sans CLOT_EVE_PRO_CONV : la liste est vide (aucun évènement à compter)");
        await Refus([DejaConvoquee.ToString(CultureInfo.InvariantCulture)], "réglage de convocation absent", "n'est pas paramétré");
        await Sql("INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('CLOT_EVE_PRO_CONV', 'CLOT : évènement de convocation des requêtes', 'CLOTCONV3');", []);

        // 6. La date de livraison illisible : la liste le dit (erreur), le geste refuse, rien d'écrit.
        // Un UPDATE de reglage pose son auteur et sa date (trigger SOC-003 « CA07 ») : sans eux, le serveur refuse la modification.
        await Sql("UPDATE soc.Reglage SET Valeur = 'pas une date', AuteurModif = 'banc', DateModif = SYSDATETIME() WHERE Code = 'CLOT_DATE_LIV';", []);
        var reponseIllisible = await Http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesCloture.ConvocationsAImprimer, Greffe), new { }, Json);
        Exiger(reponseIllisible.StatusCode == HttpStatusCode.UnprocessableEntity,
            "Convocations, date de livraison illisible : la liste dit l'erreur (422), elle n'est PAS rendue comme vide");
        await Refus([Convoquable.ToString(CultureInfo.InvariantCulture)], "date de livraison illisible", "CLOT_DATE_LIV");
        await Sql("UPDATE soc.Reglage SET Valeur = CONVERT(varchar(10), @livraison, 23), AuteurModif = 'banc', DateModif = SYSDATETIME() WHERE Code = 'CLOT_DATE_LIV';",
            [("@livraison", Jour.AddDays(-60))]);
        // Les instances convoquées (3500201, le débiteur 3500206) ne reviennent pas ; la pièce sans GUID, jamais convoquée, reste seule listée.
        var livrees = (await Liste()).Lignes.Select(l => l.IdInstance).OrderBy(i => i).ToArray();
        Exiger(livrees.SequenceEqual(new[] { PieceSansGuid }),
            $"Convocations, date de livraison rétablie : les instances convoquées ne reviennent pas à imprimer, seule la pièce sans GUID reste ({string.Join(",", livrees)})");

        // 7. LA LISTE PRÉPARATOIRE (mode 4 de RIG v2) : une édition À IMPRIMER par liquidateur en mission, sans rien écrire sur les PC.
        // Trois PC cochées : 3500301 et 3500302 au liquidateur A, 3500303 au liquidateur B. 3500304 n'a AUCUN liquidateur.
        await Sql("""
            INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL, PRCLL_ID_DSRCS, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_EXTERIEUR, PRCLL_CODE_CLOTURE,
                PRCLL_FORFAIT_FACTURE) VALUES (3500301, 2700001, 'P3500301', 'LISTE A', 0, NULL, 0), (3500302, 2700001, 'P3500302', 'LISTE A BIS', 0, NULL, 0),
                (3500303, 2700001, 'P3500303', 'LISTE B', 0, NULL, 0), (3500304, 2700001, 'P3500304', 'SANS LIQUIDATEUR', 0, NULL, 0);
            INSERT INTO v2.MANDATAIRE_PC (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM, MNDPC_COMPLEMENT_NOM, MNDPC_ABREGE)
                VALUES (3500801, 'M.', 'LIQUIDATEUR A', NULL, 'LIQA'), (3500802, 'M.', 'LIQUIDATEUR B', NULL, 'LIQB');
            INSERT INTO v2.GERER_PC (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION)
                VALUES (3500801, 3500801, 3500301, 1, 'LIQ', 0), (3500802, 3500801, 3500302, 1, 'LIQ', 0), (3500803, 3500802, 3500303, 1, 'LIQ', 0);
            INSERT INTO v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR, EVNPR_ID_PRCLL, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE, EVNPR_DATE_FIXE)
                VALUES (3500901, 3500301, '4CLOT', @jour, 0, 0, @j10), (3500902, 3500302, '4CLOT', @jour, 0, 0, @j5),
                       (3500903, 3500303, '4CLOT', @jour, 0, 0, @j3), (3500904, 3500304, '4CLOT', @jour, 0, 0, @j3);
            """, [("@jour", Jour), ("@j3", Jour.AddDays(3)), ("@j5", Jour.AddDays(5)), ("@j10", Jour.AddDays(10))]);

        // Les PC enrichies, au liquidateur A : une PC principale (3500305) et sa jointe (3500306), des dirigeants (une PM, une PP sans adresse,
        // dans l'ordre NUM_ORDRE et non celui d'insertion), une adresse, deux juges en mission (JC avant JCT, le JC hors mission exclu), un
        // mandataire HORS mission (B, MDJ) que RIG v2 rend quand même dans Liquidateurs. Le schéma et les lignes s'ajoutent ici, avant 7a : la liste les lit dès 7a.
        await Sql("""
            IF OBJECT_ID(N'v2.CIVILITE') IS NULL CREATE TABLE v2.CIVILITE (R_CIVILITE_VALEUR varchar(7) NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.CIVILITE', 'R_CIVILITE_ABREGE_EDIT') IS NULL ALTER TABLE v2.CIVILITE ADD R_CIVILITE_ABREGE_EDIT varchar(5) NULL;
            IF OBJECT_ID(N'v2.TYPE_VOIE') IS NULL CREATE TABLE v2.TYPE_VOIE (R_TYPEVOIE_VALEUR varchar(4) NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.TYPE_VOIE', 'R_TYPEVOIE_LIBELLE_ECRAN') IS NULL ALTER TABLE v2.TYPE_VOIE ADD R_TYPEVOIE_LIBELLE_ECRAN varchar(35) NULL;
            IF OBJECT_ID(N'v2.JUGE') IS NULL CREATE TABLE v2.JUGE (JUG_ID_JUG int NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.JUGE', 'JUG_CIVILITE') IS NULL ALTER TABLE v2.JUGE ADD JUG_CIVILITE varchar(7) NULL;
            IF COL_LENGTH('v2.JUGE', 'JUG_NOM') IS NULL ALTER TABLE v2.JUGE ADD JUG_NOM varchar(35) NULL;
            IF COL_LENGTH('v2.JUGE', 'JUG_PRENOM') IS NULL ALTER TABLE v2.JUGE ADD JUG_PRENOM varchar(20) NULL;
            IF OBJECT_ID(N'v2.ETRE_JUGE_COMM') IS NULL CREATE TABLE v2.ETRE_JUGE_COMM (ETJCM_ID_ETJCM int NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.ETRE_JUGE_COMM', 'ETJCM_ID_PRCLL') IS NULL ALTER TABLE v2.ETRE_JUGE_COMM ADD ETJCM_ID_PRCLL int NULL;
            IF COL_LENGTH('v2.ETRE_JUGE_COMM', 'ETJCM_ID_JUG') IS NULL ALTER TABLE v2.ETRE_JUGE_COMM ADD ETJCM_ID_JUG int NULL;
            IF COL_LENGTH('v2.ETRE_JUGE_COMM', 'ETJCM_FONCTION_PC') IS NULL ALTER TABLE v2.ETRE_JUGE_COMM ADD ETJCM_FONCTION_PC varchar(5) NULL;
            IF COL_LENGTH('v2.ETRE_JUGE_COMM', 'ETJCM_FIN_MISSION') IS NULL ALTER TABLE v2.ETRE_JUGE_COMM ADD ETJCM_FIN_MISSION bit NULL;
            IF COL_LENGTH('v2.ETRE_JUGE_COMM', 'ETJCM_NUM_ORDRE') IS NULL ALTER TABLE v2.ETRE_JUGE_COMM ADD ETJCM_NUM_ORDRE smallint NULL;
            IF OBJECT_ID(N'v2.DIRIGEANT_PC') IS NULL CREATE TABLE v2.DIRIGEANT_PC (DRGPC_ID_DRGPC int NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_ID_PRCLL') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_ID_PRCLL int NULL;
            IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_CIVILITE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_CIVILITE varchar(7) NULL;
            IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_NOM_USAGE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_NOM_USAGE varchar(35) NULL;
            IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_PRENOMS') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_PRENOMS varchar(35) NULL;
            IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_DENOMINATION') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_DENOMINATION varchar(250) NULL;
            IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_NUM_ORDRE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_NUM_ORDRE smallint NULL;
            IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_ID_ADRBS') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_ID_ADRBS int NULL;
            IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_PRCLL_PC_JOINTE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_PRCLL_PC_JOINTE int NULL;
            IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NUM_DOCUMENT_FLUX') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NUM_DOCUMENT_FLUX varchar(36) NULL;
            IF COL_LENGTH('v2.GED_RIG', 'GDRG_FICHIER') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_FICHIER varbinary(max) NULL;
            IF COL_LENGTH('v2.GED_RIG', 'GDRG_NOM_FICHIER') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_NOM_FICHIER varchar(255) NULL;
            """, []);
        await Sql("""
            INSERT INTO v2.TYPE_VOIE (R_TYPEVOIE_VALEUR, R_TYPEVOIE_LIBELLE_ECRAN) VALUES ('R', 'RUE');
            IF NOT EXISTS (SELECT 1 FROM v2.CIVILITE WHERE R_CIVILITE_VALEUR = 'M.') INSERT INTO v2.CIVILITE (R_CIVILITE_VALEUR, R_CIVILITE_ABREGE_EDIT) VALUES ('M.', 'M');
            IF NOT EXISTS (SELECT 1 FROM v2.CIVILITE WHERE R_CIVILITE_VALEUR = 'MLLE') INSERT INTO v2.CIVILITE (R_CIVILITE_VALEUR, R_CIVILITE_ABREGE_EDIT) VALUES ('MLLE', 'Mlle');
            SET IDENTITY_INSERT rec.Adresse ON;
            INSERT INTO rec.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays, EtatInfo, EstInconnue)
                VALUES (3500911, '12', 'R', 'DU BANC', '75001', 'PARIS', 'FRA', 'C', 0);
            SET IDENTITY_INSERT rec.Adresse OFF;
            INSERT INTO v2.JUGE (JUG_ID_JUG, JUG_CIVILITE, JUG_NOM, JUG_PRENOM) VALUES (3500911, 'M.', 'MARTIN', 'Paul'), (3500912, 'MLLE', 'DURAND', 'Claire'),
                (3500913, 'M.', 'ANCIEN', 'Juge');
            INSERT INTO v2.ETRE_JUGE_COMM (ETJCM_ID_ETJCM, ETJCM_ID_PRCLL, ETJCM_ID_JUG, ETJCM_FONCTION_PC, ETJCM_FIN_MISSION, ETJCM_NUM_ORDRE)
                VALUES (3500911, 3500305, 3500912, 'JCT', 0, 1), (3500912, 3500305, 3500911, 'JC', 0, 1), (3500913, 3500305, 3500913, 'JC', 1, 2);
            INSERT INTO v2.DIRIGEANT_PC (DRGPC_ID_DRGPC, DRGPC_ID_PRCLL, DRGPC_CIVILITE, DRGPC_NOM_USAGE, DRGPC_PRENOMS, DRGPC_DENOMINATION, DRGPC_NUM_ORDRE, DRGPC_ID_ADRBS)
                VALUES (3500912, 3500305, 'M.', 'DUPONT', 'Jean', NULL, 2, NULL), (3500911, 3500305, 'PM', NULL, NULL, 'SOCIETE HOLDING', 1, 3500911);
            INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL, PRCLL_ID_DSRCS, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_EXTERIEUR, PRCLL_CODE_CLOTURE,
                PRCLL_FORFAIT_FACTURE, PRCLL_ID_PRCLL_PC_JOINTE)
                VALUES (3500305, 2700001, 'P3500305', 'PC ENRICHIE', 0, NULL, 0, NULL), (3500306, 2700001, 'P3500306', 'PC JOINTE', 0, NULL, 0, 3500305);
            INSERT INTO v2.GERER_PC (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION)
                VALUES (3500804, 3500801, 3500305, 1, 'LIQ', 0), (3500805, 3500801, 3500306, 1, 'LIQ', 0), (3500806, 3500802, 3500305, 2, 'MDJ', 1);
            INSERT INTO v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR, EVNPR_ID_PRCLL, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE, EVNPR_DATE_FIXE)
                VALUES (3500905, 3500305, '4CLOT', @jour, 0, 0, @j7), (3500906, 3500306, '4CLOT', @jour, 0, 0, @j20);
            """, [("@jour", Jour), ("@j7", Jour.AddDays(7)), ("@j20", Jour.AddDays(20))]);

        // 7a. Sans le paramètre d'édition CLOT_LIST_PREP : RIG v2 n'a pas de liste à faire, la V3 le dit (422) et N'ÉCRIT RIEN (ni demande, ni édition).
        var avantListe = await EcritsListe();
        var (statutSansParametre, rSansParametre) = await ListePreparatoire(["3500301", "3500302", "3500303"]);
        var apresSansParametre = await EcritsListe();
        Exiger(statutSansParametre == HttpStatusCode.UnprocessableEntity && rSansParametre is { Fait: false }
               && (rSansParametre.Message ?? "").Contains("Le paramètre édition ne peut être null", StringComparison.Ordinal)
               && apresSansParametre == avantListe,
            $"Liste préparatoire, sans CLOT_LIST_PREP : 422 « paramètre édition », RIEN d'écrit (rendu {(int)statutSansParametre} « {rSansParametre?.Message} », écrits {avantListe} -> {apresSansParametre})");

        // Le paramètre posé (la maquette du banc) : il sert aux deux gestes suivants.
        await Sql("""
            INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION, PRMED_LISTE, PRMED_CODE_MAQUETTE, PRMED_LIBELLE_DOCUMENT,
                PRMED_CODE_DOCUMENT, PRMED_IMPRESSION)
            VALUES ('CLOT_LIST_PREP', 'Liste préparatoire à l''enrôlement', 'FUSION_ASPOSE', '<PARAMETRES/>', 'CLOT_LIST_PREP_MAQ',
                'Liste préparatoire à l''enrôlement', 'CLOTLP', 1);
            """, []);

        // 7b. Le jumeau refusé : une PC SANS liquidateur, seule, n'imprime aucune liste (422), et rien n'est écrit.
        var (statutSeule, rSeule) = await ListePreparatoire(["3500304"]);
        var apresSeule = await EcritsListe();
        Exiger(statutSeule == HttpStatusCode.UnprocessableEntity && rSeule is { Fait: false }
               && (rSeule.Message ?? "").Contains("n'a de liquidateur en mission", StringComparison.Ordinal) && apresSeule == avantListe,
            $"Liste préparatoire, PC sans liquidateur seule : 422 « n'a de liquidateur en mission », RIEN d'écrit (rendu {(int)statutSeule} « {rSeule?.Message} », écrits {avantListe} -> {apresSeule})");

        // 7c. Le geste accepté : UNE édition par liquidateur (A : 2 PC ; B : 1 PC), à imprimer, sans courriel ; une demande « Liste préparatoire » ;
        // aucun évènement n'est écrit sur les PC.
        var evenementsAvant = await Lire("SELECT CONVERT(varchar(10), COUNT(*)) FROM v2.EVENEMENT_PROCEDURE");
        var (statutListe, rListe) = await ListePreparatoire(["3500301", "3500302", "3500303"]);
        var evenementsApres = await Lire("SELECT CONVERT(varchar(10), COUNT(*)) FROM v2.EVENEMENT_PROCEDURE");
        Exiger(statutListe == HttpStatusCode.OK && rListe is { Fait: true }
               && (rListe.Message ?? "").Contains("2 liste(s) de liquidateur", StringComparison.Ordinal),
            $"Liste préparatoire : 200, deux listes de liquidateur (rendu {(int)statutListe} « {rListe?.Message} »)");
        var ecritsListe = await EcritsListe();
        Exiger(ecritsListe == "1|2|" + evenementsAvant, $"Liste préparatoire : une demande et deux éditions de la maquette, aucun évènement de plus ({ecritsListe})");
        var imprimees = await Lire("""
            SELECT CONVERT(varchar(10), COUNT(*)) FROM v2.DEMANDE_EDITION
            WHERE DMNED_CODE_MAQUETTE = 'CLOT_LIST_PREP_MAQ' AND DMNED_IMPRESSION = 1 AND DMNED_ENVOI_PAR_MAIL = 0
            """);
        Exiger(imprimees == "2", $"Liste préparatoire : les deux éditions sont à IMPRIMER, sans courriel ({imprimees})");
        var parLiquidateur = await Lire("""
            SELECT CONVERT(varchar(10), SUM(CASE WHEN DMNED_DESIGNATION_DESTINATAIRE LIKE '%LIQUIDATEUR A%' THEN 1 ELSE 0 END)) + '|' +
                   CONVERT(varchar(10), SUM(CASE WHEN DMNED_DESIGNATION_DESTINATAIRE LIKE '%LIQUIDATEUR B%' THEN 1 ELSE 0 END))
            FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE = 'CLOT_LIST_PREP_MAQ'
            """);
        Exiger(parLiquidateur == "1|1", $"Liste préparatoire : une édition pour le liquidateur A et une pour le B ({parLiquidateur})");
        Exiger(evenementsApres == evenementsAvant, $"Liste préparatoire : aucun évènement écrit sur les PC ({evenementsAvant} -> {evenementsApres})");

        // fix-ok: pas un correctif -- lot 18 (plan-0b5d53ce, 05/12/2026) : AJOUT de la section 7d. Cause mesurée : la section 7 comptait les éditions
        // sans lire leur fichier de données ; la liste sortait donc sans contenu sans qu'aucun contrôle ne le voie (EcritureCloture.cs, ListePreparatoireAsync).
        // 7d. LE CONTENU DE LA LISTE : le fichier de données de la fusion (ListePreparatoireXmlV2), lu dans la GED comme le service le relit.
        // Chaque édition de 7c porte son fichier : la page, puis une ligne par PC, attribut par attribut (RIG v2 : sMemoryTraitementsMASSEClotPC).
        string Date(int jours) => Jour.AddDays(jours).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var sansFichier = await Lire("SELECT CONVERT(varchar(10), COUNT(*)) FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE = 'CLOT_LIST_PREP_MAQ' AND DMNED_NUM_DOCUMENT_FLUX IS NULL");
        Exiger(sansFichier == "0", $"Liste préparatoire : chaque édition porte son fichier de données, aucune n'est sans fichier ({sansFichier} sans fichier)");
        var numA = await Lire("SELECT TOP (1) DMNED_NUM_DOCUMENT_FLUX FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE = 'CLOT_LIST_PREP_MAQ' AND DMNED_DESIGNATION_DESTINATAIRE LIKE '%LIQUIDATEUR A%' ORDER BY DMNED_ID_DMNED");
        var numB = await Lire("SELECT TOP (1) DMNED_NUM_DOCUMENT_FLUX FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE = 'CLOT_LIST_PREP_MAQ' AND DMNED_DESIGNATION_DESTINATAIRE LIKE '%LIQUIDATEUR B%' ORDER BY DMNED_ID_DMNED");
        var ecartsA = Verifie(await DocumentDe(numA), PageAttendue(2, "M LIQUIDATEUR A"),
            LigneAttendue("P3500301", "LISTE A", Date(10), "- M LIQUIDATEUR A"),
            LigneAttendue("P3500302", "LISTE A BIS", Date(5), "- M LIQUIDATEUR A"));
        Exiger(ecartsA.Count == 0, $"Liste préparatoire, liquidateur A (2 PC) : la page et les deux lignes sont celles de RIG v2 ({string.Join(" ; ", ecartsA)})");
        var ecartsB = Verifie(await DocumentDe(numB), PageAttendue(1, "M LIQUIDATEUR B"),
            LigneAttendue("P3500303", "LISTE B", Date(3), "- M LIQUIDATEUR B"));
        Exiger(ecartsB.Count == 0, $"Liste préparatoire, liquidateur B (1 PC) : la page et la ligne sont celles de RIG v2 ({string.Join(" ; ", ecartsB)})");

        var (statutContenu, rContenu) = await ListePreparatoire(["3500305", "3500306"]);
        Exiger(statutContenu == HttpStatusCode.OK && rContenu is { Fait: true },
            $"Liste préparatoire, PC enrichies (dirigeants, adresse, juges, PC jointe, mandataire hors mission) : 200 (rendu {(int)statutContenu} « {rContenu?.Message} »)");
        var numC = await Lire("SELECT TOP (1) DMNED_NUM_DOCUMENT_FLUX FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE = 'CLOT_LIST_PREP_MAQ' AND DMNED_DESIGNATION_DESTINATAIRE LIKE '%LIQUIDATEUR A%' ORDER BY DMNED_ID_DMNED DESC");
        var ecartsC = Verifie(await DocumentDe(numC), PageAttendue(2, "M LIQUIDATEUR A"),
            LigneAttendue("P3500305", "PC ENRICHIE", Date(7), "- M LIQUIDATEUR B\r\n- M LIQUIDATEUR A", pcJointes: "* P3500306",
                          dirigeants: "- SOCIETE HOLDING\r\n- M DUPONT Jean", adresses: "- 12 RUE DU BANC 75001 PARIS\r\n- <ADRESSE NON CONNUE>",
                          juges: "- M MARTIN Paul\r\n- Mlle DURAND Claire"),
            LigneAttendue("P3500306", "PC JOINTE", Date(20), "- M LIQUIDATEUR A", pcJointes: "* P3500305"));
        Exiger(ecartsC.Count == 0, $"Liste préparatoire, PC enrichies : principale et jointe, dirigeants (ordre NUM_ORDRE, adresse et sans adresse), " +
                                   $"juges JC puis JCT hors mission exclu, mandataire hors mission rendu dans Liquidateurs ({string.Join(" ; ", ecartsC)})");

        await EnrolementSurRequeteAsync();
    }

    // fix-ok: ajout, pas un correctif -- lot 36 (plan-0b5d53ce, 08/12/2026) : AJOUT de la section 8 (« Enrôlement sur requête », mode 2 de RIG v2)
    // et de ses aides ; les sections 1 à 7 ne changent pas.

    /// <summary>Le geste « Enrôlement sur requête » d'UNE PC (route POST, comme le pont l'envoie ligne par ligne).</summary>
    private async Task<(HttpStatusCode Statut, ResultatGeste? R)> Requete(int idPc, Dictionary<string, string> valeurs)
    {
        var reponse = await Http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesCloture.EnrolementRequete, Greffe),
            new GesteEcran(TypeGeste.Creer, [idPc.ToString(CultureInfo.InvariantCulture)], valeurs) { Nom = "Enrôlement sur requête" }, Json);
        return (reponse.StatusCode, await reponse.Content.ReadFromJsonAsync<ResultatGeste>(Json));
    }

    /// <summary>Les valeurs d'une requête valable (clés « Section › champ » de RoutesCloture), à compléter ou défaire par le cas.</summary>
    private Dictionary<string, string> RequeteValable(string acte, string demandeur, bool facturer = false) => new()
    {
        [GesteEcran.Cle(RoutesCloture.SectionRequete, RoutesCloture.ChampSaisine)] = Jour.AddDays(-5).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        [GesteEcran.Cle(RoutesCloture.SectionRequete, RoutesCloture.ChampDateActe)] = Jour.AddDays(-6).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        [GesteEcran.Cle(RoutesCloture.SectionRequete, RoutesCloture.ChampActe)] = acte,
        [GesteEcran.Cle(RoutesCloture.SectionRequete, RoutesCloture.ChampNature)] = "EXAMCLO36",
        [GesteEcran.Cle(RoutesCloture.SectionRequete, RoutesCloture.ChampDemandeur)] = demandeur,
        [RoutesCloture.ChampFacturer] = facturer ? "oui" : "non",
    };

    /// <summary>Les écritures d'une requête : instances, parties, demandes CLOT, évènements, factures (comptées avant et après un refus).</summary>
    private async Task<string> EcritsRequete() => await Lire(
        "SELECT CONVERT(varchar(10), (SELECT COUNT(*) FROM v2.INSTANCE)) + '|' + CONVERT(varchar(10), (SELECT COUNT(*) FROM v2.PARTIE)) + '|' + "
        + "CONVERT(varchar(10), (SELECT COUNT(*) FROM v2.DEMANDE WHERE DMND_CODE_PROSS = 'CLOT')) + '|' + "
        + "CONVERT(varchar(10), (SELECT COUNT(*) FROM v2.EVENEMENT_PROCEDURE)) + '|' + CONVERT(varchar(10), (SELECT COUNT(*) FROM v2.FACTURE))");

    /// <summary>Un refus d'une requête : 422, les champs rouges attendus (leurs clés), et RIEN d'écrit.</summary>
    private async Task RefusRequete(int idPc, Dictionary<string, string> valeurs, string quoi, params string[] champs)
    {
        var avant = await EcritsRequete();
        var (statut, r) = await Requete(idPc, valeurs);
        var apres = await EcritsRequete();
        var rouges = r?.Erreurs.Select(e => e.Champ).ToHashSet() ?? [];
        Exiger(statut == HttpStatusCode.UnprocessableEntity && r is { Fait: false } && champs.All(rouges.Contains) && apres == avant,
            $"Requête, refus : {quoi} -> 422, champs rouges {string.Join(", ", champs)} et RIEN d'écrit (rendu {(int)statut}, rouges [{string.Join(", ", rouges)}], " +
            $"« {r?.Message} », écrits {avant} -> {apres})");
    }

    /// <summary>
    /// 8. L'ENRÔLEMENT SUR REQUÊTE (mode 2 de RIG v2, OPE_ENROLEMENT_REQUETE.cs ; EcritureCloture.EnrolerRequeteAsync). Une requête par PC : ses refus
    /// en rouge champ par champ (et RIEN d'écrit), ses jumeaux acceptés -- un acte à lien ADJ (demandeur saisi : un dossier RCS ; défendeur : la PC),
    /// un acte du débiteur (lien PC : le demandeur proposé n° 1, la convocation, pas de défendeur) --, la facture refusée en rouge (sans compte PC,
    /// sans article), le lot de deux PC par le pont (une écrite, une rouge sur son champ), puis le récapitulatif et son fichier de données.
    /// Identifiants : 3 600 000 et suivants (lot 36).
    /// </summary>
    private async Task EnrolementSurRequeteAsync()
    {
        await Sql("""
            IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_NOM_DEBITEUR_PRINCIPAL') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_NOM_DEBITEUR_PRINCIPAL varchar(250) NULL;
            IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_ADRBS') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_ADRBS int NULL;
            IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_NINSC') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_NINSC int NULL;
            IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_RPRTR') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_RPRTR int NULL;
            IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_CLIEN') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_CLIEN int NULL;
            IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_DATE_OUVERTURE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_DATE_OUVERTURE datetime NULL;
            IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_TYPE_NUM_ROLE') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_TYPE_NUM_ROLE varchar(10) NULL;
            IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_TYPE_INSTANCE') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_TYPE_INSTANCE varchar(2) NULL;
            IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_NATURE_AFF') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_NATURE_AFF varchar(10) NULL;
            IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_CODE_ACTE_PRO') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_CODE_ACTE_PRO varchar(10) NULL;
            IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_NUM_REPERTOIRE') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_NUM_REPERTOIRE bit NULL;
            IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_NAT_AFF_PART') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_NAT_AFF_PART varchar(5) NULL;
            IF COL_LENGTH('v2.LIEN_CODEACTEPROCE_ENTITEPC', 'LCAPE_LST_ENTITE_PC') IS NULL ALTER TABLE v2.LIEN_CODEACTEPROCE_ENTITEPC ADD LCAPE_LST_ENTITE_PC varchar(100) NULL;
            IF COL_LENGTH('v2.LIEN_CODEACTEPROCE_ENTITEPC', 'LCAPE_TYPE_DEPOSANT_GED_CODE') IS NULL ALTER TABLE v2.LIEN_CODEACTEPROCE_ENTITEPC ADD LCAPE_TYPE_DEPOSANT_GED_CODE varchar(50) NULL;
            IF OBJECT_ID(N'v2.NATURE_AFFAIRE') IS NULL CREATE TABLE v2.NATURE_AFFAIRE (R_NATUREAFFA_VALEUR varchar(10) NOT NULL PRIMARY KEY);
            IF OBJECT_ID(N'v2.CEP_ARTICLE') IS NULL
                CREATE TABLE v2.CEP_ARTICLE (CEPAR_ID_CEPAR int NOT NULL PRIMARY KEY, CEPAR_CODE_EVE_PRO varchar(10) NOT NULL, CEPAR_TYPE_EP varchar(1) NOT NULL,
                    CEPAR_CODE_ARTICLE varchar(20) NOT NULL, CEPAR_NOMBRE varchar(20) NULL, CEPAR_CONDITION varchar(255) NULL, CEPAR_NUM_ORDRE smallint NULL);
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_NOM_DEPOSANT_GED') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_NOM_DEPOSANT_GED varchar(100) NULL;
            IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_ID_DEPOSANT_GED') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_ID_DEPOSANT_GED int NULL;
            IF COL_LENGTH('v2.PARTIE', 'PRT_SIREN') IS NULL ALTER TABLE v2.PARTIE ADD PRT_SIREN varchar(14) NULL;
            IF COL_LENGTH('v2.PARTIE', 'PRT_EDITION_JUGEMENT') IS NULL ALTER TABLE v2.PARTIE ADD PRT_EDITION_JUGEMENT varchar(1) NULL;
            IF COL_LENGTH('v2.PARTIE', 'PRT_MANDATAIRE_EDITION_JUGEMENT') IS NULL ALTER TABLE v2.PARTIE ADD PRT_MANDATAIRE_EDITION_JUGEMENT varchar(1) NULL;
            IF COL_LENGTH('v2.PARTIE', 'PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT') IS NULL ALTER TABLE v2.PARTIE ADD PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT varchar(1) NULL;
            IF COL_LENGTH('v2.PARTIE', 'PRT_MODE_PRESENTATION') IS NULL ALTER TABLE v2.PARTIE ADD PRT_MODE_PRESENTATION varchar(1) NULL;
            IF COL_LENGTH('v2.PARTIE', 'PRT_NUMERO_SOURCE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_NUMERO_SOURCE varchar(36) NULL;
            -- Les colonnes des parties possibles d'une PC (GetPartiesPossiblesFromPC), celles de RIG_DEV (copie de dev lue le 09/12/2026).
            IF COL_LENGTH('v2.MANDATAIRE_PC', 'MNDPC_ID_ADRBS') IS NULL ALTER TABLE v2.MANDATAIRE_PC ADD MNDPC_ID_ADRBS int NULL;
            IF COL_LENGTH('v2.MANDATAIRE_PC', 'MNDPC_SIREN') IS NULL ALTER TABLE v2.MANDATAIRE_PC ADD MNDPC_SIREN varchar(14) NULL;
            IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_NUM_SIREN') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_NUM_SIREN varchar(14) NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_AVEC_DEPOT') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_AVEC_DEPOT bit NULL;
            IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_CATEGORIE_DEPOT_INS') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_CATEGORIE_DEPOT_INS varchar(3) NULL;
            -- Les décisions d'une instance (Instance.JugéeEtTerminée : l'instance de clôture « en cours »), aux colonnes de RIG_DEV.
            IF OBJECT_ID(N'v2.TYPE_DECISION') IS NULL CREATE TABLE v2.TYPE_DECISION (R_TYPEDECISI_VALEUR varchar(10) NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_ADD_EXPERTISE') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_ADD_EXPERTISE bit NULL;
            IF OBJECT_ID(N'v2.DECISION_JUDICIAIRE') IS NULL CREATE TABLE v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC int NOT NULL PRIMARY KEY);
            IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_INSTN') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_INSTN int NULL;
            IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_TYPE_DECISION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_TYPE_DECISION varchar(10) NULL;
            IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_AVANT_DIRE_DROIT') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_AVANT_DIRE_DROIT varchar(1) NULL;
            IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_LIBELLE_ECRAN') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_LIBELLE_ECRAN varchar(100) NULL;
            IF OBJECT_ID(N'v2.INTERVENANT_PC') IS NOT NULL AND COL_LENGTH('v2.INTERVENANT_PC', 'INTRP_DATE_FIN') IS NULL ALTER TABLE v2.INTERVENANT_PC ADD INTRP_DATE_FIN datetime NULL;
            IF OBJECT_ID(N'v2.INTERVENANT_PC') IS NOT NULL AND COL_LENGTH('v2.INTERVENANT_PC', 'INTRP_COMPLEMENT_NOM') IS NULL ALTER TABLE v2.INTERVENANT_PC ADD INTRP_COMPLEMENT_NOM varchar(100) NULL;
            IF OBJECT_ID(N'v2.INTERVENANT_PC') IS NOT NULL AND COL_LENGTH('v2.INTERVENANT_PC', 'INTRP_ID_ADRBS') IS NULL ALTER TABLE v2.INTERVENANT_PC ADD INTRP_ID_ADRBS int NULL;
            """, []);
        // Le code affaire de la requête (FCLOT36 : rôle de la série JRQ36, répertoire JGAFF, l'évènement de création CLOTREQ à pièce numérisée, comme
        // NGFREQ de RIG_DEV), deux actes (QAD36 lié à ADJ36 : un demandeur hors PC, la PC en défendeur ; DEB lié à PC : la requête du débiteur), une
        // nature, et six PC ouvertes après 2006, chacune avec son 4CLO futur ; 3600101 au forfait, 3600104 sans compte PC.
        await Sql("""
            IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'JRQ36')
                INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('JRQ36', YEAR(@jour), 'LC', 4, 'RQ36', 5, 1);
            IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'JGAFF')
                INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES ('JGAFF', YEAR(@jour), 'AC', 4, 6, 1);
            -- Le banc du lot 20 a posé CLOT_CODE_AFFAIRE (FCLOT20) : la section le change, puis le remet à sa fin (8g).
            UPDATE soc.Reglage SET Valeur = 'FCLOT36', AuteurModif = 'banc', DateModif = SYSDATETIME() WHERE Code = 'CLOT_CODE_AFFAIRE';
            IF @@ROWCOUNT = 0 INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('CLOT_CODE_AFFAIRE', 'CLOT : code affaire de la clôture sur requête', 'FCLOT36');
            INSERT INTO v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_CODE_EVE_PRO_CREA, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE,
                R_CODEAFFAIR_NUM_REPERTOIRE, R_CODEAFFAIR_NAT_AFF_PART) VALUES ('FCLOT36', 'CLOTREQ', 'JRQ36', '08', 1, '0A');
            UPDATE v2.CODE_EVE_PRO SET R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES = 1, R_CODEEVEPRO_NATURE_DOC_GED = 'REQUETE', R_CODEEVEPRO_TYPE_DEPOSANT_GED = 'MANDATAIRE'
                WHERE R_CODEEVEPRO_VALEUR = 'CLOTREQ';
            INSERT INTO v2.CODE_ACTE_PROCE (R_CODEACTEPR_VALEUR, R_CODEACTEPR_ENTITEPC_DEMANDEUR) VALUES ('QAD36', 'ADJ36');
            INSERT INTO v2.LIEN_CODEACTEPROCE_ENTITEPC (LCAPE_CODE, LCAPE_LST_ENTITE_PC, LCAPE_TYPE_DEPOSANT_GED_CODE) VALUES ('ADJ36', NULL, 'ADMINISTRATEUR');
            INSERT INTO v2.NATURE_AFFAIRE (R_NATUREAFFA_VALEUR) VALUES ('EXAMCLO36');
            INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL, PRCLL_ID_DSRCS, PRCLL_ID_RPRTR, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_EXTERIEUR, PRCLL_CODE_CLOTURE,
                PRCLL_FORFAIT_FACTURE, PRCLL_DATE_OUVERTURE, PRCLL_ID_CLIEN) VALUES
                (3600101, 2700001, 2700001, 'P3600101', 'REQUETE BANC', 0, NULL, 1, '2020-01-15', NULL),
                (3600102, 2700001, 2700001, 'P3600102', 'REQUETE DEBITEUR', 0, NULL, 0, '2020-01-15', NULL),
                (3600103, 2700001, 2700001, 'P3600103', 'REQUETE FAUTIVE', 0, NULL, 0, '2020-01-15', NULL),
                (3600104, 2700001, 2700001, 'P3600104', 'REQUETE A FACTURER', 0, NULL, 0, '2020-01-15', NULL),
                (3600105, 2700001, 2700001, 'P3600105', 'LOT BONNE', 0, NULL, 1, '2020-01-15', NULL),
                (3600106, 2700001, 2700001, 'P3600106', 'LOT FAUTIVE', 0, NULL, 1, '2020-01-15', NULL),
                (3600107, 2700001, 2700001, 'P3600107', 'PAR NUMERO', 0, NULL, 1, '2020-01-15', NULL);
            INSERT INTO v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR, EVNPR_ID_PRCLL, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE, EVNPR_DATE_FIXE)
                VALUES (3600901, 3600101, '4CLOT', @jour, 0, 0, @j30), (3600902, 3600102, '4CLOT', @jour, 0, 0, @j30), (3600903, 3600103, '4CLOT', @jour, 0, 0, @j30),
                       (3600904, 3600104, '4CLOT', @jour, 0, 0, @j30), (3600905, 3600105, '4CLOT', @jour, 0, 0, @j30), (3600906, 3600106, '4CLOT', @jour, 0, 0, @j30),
                       (3600907, 3600107, '4CLOT', @jour, 0, 0, @j30);
            """, [("@jour", Jour), ("@j30", Jour.AddDays(30))]);
        const string Demandeur = "Requête › Demandeur";

        // 8a. Une requête fautive : saisine vide, acte postérieur à l'enrôlement, nature inconnue, demandeur illisible -- chaque champ rouge, rien d'écrit.
        var fautive = RequeteValable("QAD36", "PAS UN DOSSIER");
        fautive[GesteEcran.Cle(RoutesCloture.SectionRequete, RoutesCloture.ChampSaisine)] = "";
        fautive[GesteEcran.Cle(RoutesCloture.SectionRequete, RoutesCloture.ChampDateActe)] = Jour.AddDays(3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        fautive[GesteEcran.Cle(RoutesCloture.SectionRequete, RoutesCloture.ChampNature)] = "INCONNUE";
        await RefusRequete(3600103, fautive, "quatre champs fautifs", "Requête › Saisine tribunal", "Requête › Date de l'acte", "Requête › Nature affaire", Demandeur);
        // ... et une audience à moitié saisie (classement sans date) : rouge sur la date d'audience.
        var sansDate = RequeteValable("QAD36", "2019B27001");
        sansDate[GesteEcran.Cle(RoutesCloture.SectionAudience, RoutesCloture.ChampClassement)] = "RE79";
        await RefusRequete(3600103, sansDate, "classement sans date d'audience", "Audience › Date d'audience");

        // 8b. Le jumeau accepté (acte QAD36, lien ADJ36 : aucune partie ADJ36 sur la PC) : le demandeur saisi par le n° de gestion de son dossier RCS
        // (la partie D liée au dossier, comme la PARTIE 1055315 de RIG_DEV), la PC en défendeur F, la demande CLOT validée liée (2J, 2P), l'évènement
        // de création CLOTREQ survenu (déposant « AUTRE » et le nom du demandeur, comme NGFREQ 1718574), le 4CLO survenu, pas de facture (forfait).
        var (statutB, rB) = await Requete(3600101, RequeteValable("QAD36", "2019B27001"));
        Exiger(statutB == HttpStatusCode.OK && rB is { Fait: true, Ids.Length: 1 } && (rB.Message ?? "").Contains("procédure au forfait, sans facture", StringComparison.Ordinal),
            $"Requête QAD36 (demandeur dossier 2019B27001) : 200, une instance, au forfait sans facture (rendu {(int)statutB} « {rB?.Message} »)");
        var instB = rB?.Ids.FirstOrDefault() ?? "0";
        var instance = await Lire("""
            SELECT INSTN_CODE_AFFAIRE + '|' + INSTN_NATURE_AFFAIRE + '|' + INSTN_NAT_AFF_PART + '|' + INSTN_CODE_ACTE_PROCE + '|' + INSTN_TYPE_INSTANCE + '|' +
                   CONVERT(varchar(10), INSTN_DATE_SAISINE_GREFFE, 23) + '|' + CONVERT(varchar(10), INSTN_DATE_ACTE, 23) + '|' + CONVERT(varchar(10), INSTN_DATE_ENROLEMENT, 23) + '|' +
                   CASE WHEN INSTN_NUM_ROLE LIKE 'RQ36%' AND INSTN_NUM_REP_GENERAL IS NOT NULL THEN 'numerotee' ELSE 'NON' END + '|' + CONVERT(varchar(10), INSTN_ID_PRCLL)
            FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i
            """, ("@i", instB));
        string J(int jours) => Jour.AddDays(jours).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Exiger(instance == $"FCLOT36|EXAMCLO36|0A|QAD36|08|{J(-5)}|{J(-6)}|{J(0)}|numerotee|3600101",
            $"Requête QAD36 : l'instance (code, nature, acte, type, saisine, acte, enrôlement du jour, rôle JRQ36 et répertoire, PC) ({instance})");
        var parties = await Lire("""
            SELECT STRING_AGG(PRT_QUALIF_PARTIE + ':' + CONVERT(varchar(5), PRT_NUM_ORDRE) + ':' + ISNULL(PRT_CIVILITE, '') + ':' + ISNULL(CONVERT(varchar(10), PRT_ID_DSRCS), '') + ':' +
                   ISNULL(CONVERT(varchar(10), PRT_ID_RPRTR), '') + ':' + ISNULL(PRT_SIREN, '') + ':' + ISNULL(PRT_MODE_PRESENTATION, '') + ':' + PRT_DESIGNATION, '|')
                   WITHIN GROUP (ORDER BY PRT_QUALIF_PARTIE, PRT_NUM_ORDRE)
            FROM v2.PARTIE WHERE PRT_ID_INSTN = @i
            """, ("@i", instB));
        Exiger(parties.StartsWith("D:1:PM:2700001:2700001:412700001:A:", StringComparison.Ordinal) && parties.Contains("ALPHA BASE SARL", StringComparison.Ordinal)
               && parties.EndsWith("|F:1:PM:2700001:2700001:412700001:A:REQUETE BANC", StringComparison.Ordinal),
            $"Requête QAD36 : le demandeur D lié au dossier 2700001 (entreprise, SIREN), la PC en défendeur F (son dossier, son entreprise) ({parties})");
        var demande = await Lire("""
            SELECT d.DMND_ETAT_DEMANDE + '|' + CASE WHEN d.DMND_NOM = i.INSTN_NOM_COURANT THEN 'nom' ELSE 'NON' END + '|' + d.DMND_NUM_INDICATIF + '|' +
                   (SELECT STRING_AGG(DSSDM_CODE_SEQUENCEUR + '=' + DSSDM_VALEUR_SEQUENCEUR, ',') WITHIN GROUP (ORDER BY DSSDM_CODE_SEQUENCEUR) FROM v2.DOSSIER_DEMANDE WHERE DSSDM_ID_DMND = d.DMND_ID_DMND)
            FROM v2.INSTANCE AS i JOIN v2.DEMANDE AS d ON d.DMND_ID_AFFRE = i.INSTN_ID_AFFRE AND d.DMND_CODE_PROSS = 'CLOT' WHERE i.INSTN_ID_INSTN = @i
            """, ("@i", instB));
        var role = await Lire("SELECT INSTN_NUM_ROLE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ("@i", instB));
        Exiger(demande == $"V|nom|{role}|2J={instB},2P=3600101",
            $"Requête QAD36 : la demande CLOT validée, au nom de l'instance, indicatif le rôle, liée à l'instance et à la PC ({demande})");
        var creation = await Lire("""
            SELECT CONVERT(varchar(10), EVNPR_DATE, 23) + '|' + CONVERT(varchar(1), EVNPR_SURVENU) + '|' + ISNULL(EVNPR_TYPE_DEPOSANT_GED, '') + '|' +
                   CASE WHEN EVNPR_NOM_DEPOSANT_GED LIKE '%ALPHA BASE SARL%' THEN 'demandeur' ELSE ISNULL(EVNPR_NOM_DEPOSANT_GED, '') END
            FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO = 'CLOTREQ'
            """, ("@i", instB));
        Exiger(creation == $"{J(0)}|1|AUTRE|demandeur", $"Requête QAD36 : l'évènement de création CLOTREQ survenu à l'enrôlement, déposant AUTRE et le nom du demandeur ({creation})");
        var examen = await Lire("SELECT CONVERT(varchar(1), EVNPR_SURVENU) + '|' + CONVERT(varchar(10), EVNPR_DATE, 23) FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_EVNPR = 3600901");
        var convocationB = await Lire("SELECT CONVERT(varchar(10), COUNT(*)) FROM v2.EVENEMENT_PROCEDURE WHERE EVNPR_ID_INSTN = @i AND EVNPR_CODE_EVE_PRO = 'CLOTCONV3'", ("@i", instB));
        Exiger(examen == $"1|{J(0)}" && convocationB == "0",
            $"Requête QAD36 : le 4CLO de la PC survenu du jour ({examen}) ; pas de convocation, la requête n'est pas celle du débiteur ({convocationB})");

        // 8c. La requête du DÉBITEUR (acte DEB, lien PC) : sans demandeur, le refus rouge propose les parties de la PC (« 1 = … ») ; « 1 » choisit le
        // débiteur, sans défendeur (:333-338) ; la convocation CLOTCONV3 survient à l'enrôlement, liée à la demande (2V).
        await RefusRequete(3600102, RequeteValable("DEB", ""), "requête du débiteur sans demandeur", Demandeur);
        var (_, rPropose) = await Requete(3600102, RequeteValable("DEB", ""));
        Exiger((rPropose?.Erreurs.FirstOrDefault(e => e.Champ == Demandeur)?.Message ?? "").Contains("1 = REQUETE DEBITEUR (débiteur)", StringComparison.Ordinal),
            $"Requête du débiteur : le refus propose la PC comme RIG v2 (GetPartiesPossiblesFromPC) (« {rPropose?.Erreurs.FirstOrDefault()?.Message} »)");
        var (statutC, rC) = await Requete(3600102, RequeteValable("DEB", "1"));
        var instC = rC?.Ids.FirstOrDefault() ?? "0";
        var partiesC = await Lire("SELECT STRING_AGG(PRT_QUALIF_PARTIE + ':' + PRT_DESIGNATION, '|') FROM v2.PARTIE WHERE PRT_ID_INSTN = @i", ("@i", instC));
        var convocationC = await Lire("""
            SELECT CONVERT(varchar(10), e.EVNPR_DATE, 23) + '|' + CASE WHEN EXISTS (SELECT 1 FROM v2.DOSSIER_DEMANDE AS dd WHERE dd.DSSDM_CODE_SEQUENCEUR = '2V'
                   AND dd.DSSDM_VALEUR_SEQUENCEUR = CONVERT(varchar(10), e.EVNPR_ID_EVNPR)) THEN '2V' ELSE 'sans lien' END
            FROM v2.EVENEMENT_PROCEDURE AS e WHERE e.EVNPR_ID_INSTN = @i AND e.EVNPR_CODE_EVE_PRO = 'CLOTCONV3'
            """, ("@i", instC));
        Exiger(statutC == HttpStatusCode.OK && rC is { Fait: true } && partiesC == "D:REQUETE DEBITEUR" && convocationC == $"{J(0)}|2V",
            $"Requête du débiteur « 1 » : 200, le débiteur seul en demandeur ({partiesC}), sa convocation du jour liée (2V) ({convocationC}) (« {rC?.Message} »)");

        // 8d. LA FACTURE (bouton FACTURATION, PC hors forfait) : sans compte PC, rouge sur « Client à facturer » ; avec un compte PC mais sans article
        // paramétré sur les évènements de l'enrôlement et sans article saisi, rouge sur « Articles » ; rien d'écrit. Facturation relâchée : enrôlée.
        await RefusRequete(3600104, RequeteValable("QAD36", "2019B27001", facturer: true), "facture sans compte PC", "Facturation › Client à facturer");
        await Sql("UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ID_CLIEN = (SELECT TOP (1) Id FROM rec.Client ORDER BY Id) WHERE PRCLL_ID_PRCLL = 3600104", []);
        await RefusRequete(3600104, RequeteValable("QAD36", "2019B27001", facturer: true), "facture sans article", "Facturation › Articles");
        var (statutD, rD) = await Requete(3600104, RequeteValable("QAD36", "2019B27001"));
        Exiger(statutD == HttpStatusCode.OK && rD is { Fait: true } && (rD.Message ?? "").Contains("sans facture (FACTURATION relâché)", StringComparison.Ordinal),
            $"Requête facture relâchée : le jumeau accepté, enrôlé sans facture (rendu {(int)statutD} « {rD?.Message} »)");

        // 8e. PAR LOT, par le pont (EcranCloture.EnrolerRequetesAsync, ce que l'écran appelle) : deux PC, la seconde fautive sur son acte. La première
        // est enrôlée, la seconde rouge sur « Acte de saisine », chacune dans sa transaction ; puis le récapitulatif des seules enrôlées.
        var avantLot = await EcritsRequete();
        var lot = await EcranCloture.EnrolerRequetesAsync(Client, Greffe,
        [
            new LigneRequeteCloture(3600105, J(-5), J(-6), "QAD36", "EXAMCLO36", "2019B27001", null, null, null, null, null),
            new LigneRequeteCloture(3600106, J(-5), J(-6), "ACTEINCONNU", "EXAMCLO36", "2019B27001", null, null, null, null, null),
            // Deux PC hors de la grille, par leur NUMÉRO (la recherche de PC de RIG v2) : une connue, une inconnue.
            new LigneRequeteCloture(-1, J(-5), J(-6), "QAD36", "EXAMCLO36", "2019B27001", null, null, null, null, null, "P3600107"),
            new LigneRequeteCloture(-2, J(-5), J(-6), "QAD36", "EXAMCLO36", "2019B27001", null, null, null, null, null, "PINCONNUE36"),
        ], facturer: false);
        var bonne = lot.Lignes.FirstOrDefault(l => l.IdPc == 3600105)?.Resultat;
        var rouge = lot.Lignes.FirstOrDefault(l => l.IdPc == 3600106)?.Resultat;
        var parNumero = lot.Lignes.FirstOrDefault(l => l.IdPc == -1)?.Resultat;
        var inconnue = lot.Lignes.FirstOrDefault(l => l.IdPc == -2)?.Resultat;
        var instancesLot = await Lire("SELECT CONVERT(varchar(10), COUNT(*)) FROM v2.INSTANCE WHERE INSTN_ID_PRCLL IN (3600105, 3600106)");
        Exiger(bonne is { Fait: true } && rouge is { Fait: false } && rouge.Erreurs.Any(e => e.Champ == "Requête › Acte de saisine") && instancesLot == "1",
            $"Par lot (pont, 2 PC) : la bonne enrôlée, la fautive rouge sur « Acte de saisine », une seule instance écrite " +
            $"(bonne « {bonne?.Message} », fautive [{string.Join(", ", rouge?.Erreurs.Select(e => e.Champ) ?? [])}], instances {instancesLot}, écrits {avantLot})");
        var instanceParNumero = await Lire("SELECT CONVERT(varchar(10), COUNT(*)) FROM v2.INSTANCE WHERE INSTN_ID_PRCLL = 3600107");
        Exiger(parNumero is { Fait: true } && instanceParNumero == "1" && inconnue is { Fait: false }
               && inconnue.Erreurs.Any(e => e.Champ == "Requête › Procédure collective" && e.Message.Contains("PINCONNUE36", StringComparison.Ordinal)),
            $"Par lot, PC par leur numéro : P3600107 enrôlée ({instanceParNumero} instance, « {parNumero?.Message} »), PINCONNUE36 rouge sur « Procédure " +
            $"collective » ([{string.Join(", ", inconnue?.Erreurs.Select(e => $"{e.Champ} : {e.Message}") ?? [])}])");
        // Une seconde requête sur la même PC : RIG v2 l'enrôle et AFFICHE l'instance de clôture en cours (OPE_ENROLEMENT_REQUETE.cs:147-156).
        var (statutBis, rBis) = await Requete(3600107, RequeteValable("QAD36", "2019B27001"));
        Exiger(statutBis == HttpStatusCode.OK && rBis is { Fait: true } && (rBis.Message ?? "").Contains("est actuellement en cours sur la Procédure collective P3600107", StringComparison.Ordinal),
            $"Seconde requête sur P3600107 : enrôlée, l'instance de clôture en cours dite comme RIG v2 (rendu {(int)statutBis} « {rBis?.Message} »)");
        Exiger(lot.Recapitulatif is { Fait: false } && (lot.Recapitulatif.Message ?? "").Contains("Impossible de générer le récapitulatif", StringComparison.Ordinal),
            $"Par lot, sans paramètre CLOT_RECAP : l'avertissement de RIG v2, rien d'écrit (« {lot.Recapitulatif?.Message} »)");

        // 8f. LE RÉCAPITULATIF des enrôlements sur requête (EditionsGlobales) : une instance hors clôture est refusée ; avec CLOT_RECAP, une édition
        // dans la file et son fichier de données -- la page « Résumé des 2  enrôlements… », une ligne par enrôlement avec son rôle et ses défendeurs.
        var refusRecap = await Http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesCloture.RecapitulatifRequetes, Greffe),
            new GesteEcran(TypeGeste.Agir, ["3500204"], new Dictionary<string, string>()), Json);
        Exiger(refusRecap.StatusCode == HttpStatusCode.UnprocessableEntity, $"Récapitulatif : une instance d'un autre code affaire est refusée ({(int)refusRecap.StatusCode})");
        await Sql("""
            INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION, PRMED_LISTE, PRMED_CODE_MAQUETTE, PRMED_LIBELLE_DOCUMENT,
                PRMED_CODE_DOCUMENT, PRMED_IMPRESSION)
            VALUES ('CLOT_RECAP', 'CLOT : Récapitulatif', 'FUSION_ASPOSE', '<PARAMETRES/>', 'LOT2_CLOT_RECAP', 'Récapitulatif des enrôlements', 'CLOTRE', 1);
            """, []);
        var recap = await Http.PostAsJsonAsync(RoutesEcransMain.Pour(RoutesCloture.RecapitulatifRequetes, Greffe),
            new GesteEcran(TypeGeste.Agir, [instB, instC], new Dictionary<string, string>()), Json);
        var rRecap = await recap.Content.ReadFromJsonAsync<ResultatGeste>(Json);
        var numRecap = await Lire("SELECT TOP (1) DMNED_NUM_DOCUMENT_FLUX FROM v2.DEMANDE_EDITION WHERE DMNED_CODE_MAQUETTE = 'LOT2_CLOT_RECAP' ORDER BY DMNED_ID_DMNED DESC");
        Exiger(recap.StatusCode == HttpStatusCode.OK && rRecap is { Fait: true } && numRecap.Length > 0,
            $"Récapitulatif : 200, une édition LOT2_CLOT_RECAP avec son fichier ({(int)recap.StatusCode} « {rRecap?.Message} », fichier « {numRecap} »)");
        if (numRecap.Length > 0)
        {
            var doc = await DocumentDe(numRecap);
            var page = doc.Descendants("item").FirstOrDefault(i => (string?)i.Attribute("key") == "EntetePage")?.Attribute("value")?.Value;
            var lignes = doc.Descendants("sMemoryTraitementsMASSEClotPC").Select(l => $"{(string?)l.Attribute("NumPC")}:{(string?)l.Attribute("NumInstance")}:{(string?)l.Attribute("Defendeurs")}").ToList();
            var roleC = await Lire("SELECT INSTN_NUM_ROLE FROM v2.INSTANCE WHERE INSTN_ID_INSTN = @i", ("@i", instC));
            Exiger(page == "Résumé des 2  enrôlements sur Saisine d'Office réalisés." && lignes.Count == 2
                   && lignes[0] == $"P3600101:{role}:- REQUETE BANC" && lignes[1] == $"P3600102:{roleC}:",
                $"Récapitulatif : la page de RIG v2 et une ligne par enrôlement, son rôle et ses défendeurs (« {page} » ; {string.Join(" ; ", lignes)})");
        }

        // 8g. L'état rendu aux sections suivantes : le réglage du code affaire sur requête à la valeur du banc du lot 20, et les PC de cette
        // section détachées de l'entreprise du dossier 2700001 -- une PC ouverte sur l'entreprise bloque son certificat de non-faillite
        // (LectureEntreprisesRequi, PRCLL_ID_RPRTR), que la section « Commandes web » de Program.cs délivre ensuite (mesuré : rouge sans cette ligne).
        await Sql("""
            UPDATE soc.Reglage SET Valeur = 'FCLOT20', AuteurModif = 'banc', DateModif = SYSDATETIME() WHERE Code = 'CLOT_CODE_AFFAIRE';
            UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ID_RPRTR = NULL WHERE PRCLL_ID_PRCLL BETWEEN 3600101 AND 3600107;
            """, []);
    }

    /// <summary>Le fichier de données d'une demande d'édition, tel que le service le relit : la GED (GDRG_FICHIER, un zip d'un seul XML, ISO-8859-1).</summary>
    private async Task<XDocument> DocumentDe(string numeroFlux)
    {
        await using var cn = new SqlConnection(Connexion);
        await cn.OpenAsync();
        await using var cmd = new SqlCommand("SELECT GDRG_FICHIER FROM v2.GED_RIG WHERE GDRG_NUM_DOCUMENT = @n", cn);
        cmd.Parameters.AddWithValue("@n", numeroFlux);
        var archive = (byte[]?)await cmd.ExecuteScalarAsync()
                      ?? throw new InvalidOperationException($"Le fichier de données {numeroFlux} n'est pas en GED.");
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        using var lecteur = new StreamReader(zip.Entries[0].Open(), Encoding.Latin1);
        return XDocument.Parse(await lecteur.ReadToEndAsync());
    }

    /// <summary>La page attendue : la phrase de RIG v2 (OPE_SELECT_PC.cs:2111-2114), son saut de ligne et le liquidateur.</summary>
    private static string PageAttendue(int n, string liquidateur)
        => $"Liste des {n} dossiers de procédures collectives dont la clôture doit être examinée par le tribunal.\r\nLiquidateur judiciaire : {liquidateur}";

    /// <summary>Les 11 attributs attendus d'une ligne, dans l'ordre de RIG v2 (les absents valent « »).</summary>
    private static (string Attribut, string Attendu)[] LigneAttendue(string numero, string nom, string limite, string liquidateurs,
        string pcJointes = "-", string dirigeants = "", string adresses = "", string juges = "")
        =>
        [
            ("NumPC", numero), ("NomAffaire", nom), ("Dirigeants", dirigeants), ("AdressesDir", adresses), ("PCJointes", pcJointes),
            ("LimiteCloture", limite), ("NumInstance", ""), ("Defendeurs", ""), ("Liquidateurs", liquidateurs), ("DateAudience", ""),
            ("JugesCommissaires", juges),
        ];

    /// <summary>La lecture XML d'un texte : une fin de ligne d'un attribut y devient un espace (normalisation des attributs).</summary>
    private static string Lu(string texte) => texte.Replace("\r\n", " ", StringComparison.Ordinal);

    /// <summary>Les écarts d'un document : la page, le nombre de lignes, puis chaque attribut attendu de chaque ligne.</summary>
    private static List<string> Verifie(XDocument doc, string page, params (string Attribut, string Attendu)[][] lignes)
    {
        var ecarts = new List<string>();
        var page0 = doc.Descendants("item").FirstOrDefault(i => (string?)i.Attribute("key") == "EntetePage")?.Attribute("value")?.Value ?? "<absente>";
        if (page0 != Lu(page)) ecarts.Add($"page : « {page0} »");
        var lues = doc.Descendants("sMemoryTraitementsMASSEClotPC").ToList();
        if (lues.Count != lignes.Length) ecarts.Add($"{lues.Count} ligne(s) lue(s), {lignes.Length} attendue(s)");
        for (var i = 0; i < Math.Min(lues.Count, lignes.Length); i++)
            foreach (var (attribut, attendu) in lignes[i])
            {
                var lu = (string?)lues[i].Attribute(attribut);
                if (lu != Lu(attendu)) ecarts.Add($"ligne {i + 1}, {attribut} : attendu « {Lu(attendu)} », lu « {lu ?? "<absent>"} »");
            }
        return ecarts;
    }
}
