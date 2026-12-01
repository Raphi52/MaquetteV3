using RigV3.Contrats.Socle;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Courriels envoyés » (PROC_MAIL_LOT1, Pont/EcranCourriels.cs) : un écran SANS geste d'écriture dans RIG v2 -- OPE_LISTE_MAILS_LOT1 lit par
/// SqlRigConnectionReadOnly (OPE_LISTE_MAILS_LOT1.cs:13, :125, :153) et n'a que Rechercher, Effacer les filtres et le double-clic qui montre le
/// texte du courriel (:110-137). Aucun geste n'est inventé : comme une forme générée sans geste (tests/ParcoursCompletCheck/Program.cs:31-32),
/// la sonde prouve sa RECHERCHE (décision du chef du plan, voie A, lot 9 : Sondes/GestionAudiences.cs). Les critères de RIG v2
/// (_ConstruireRequete, :222-257 : période d'envoi du / au inclus, destinataire et modèle en « contient », les plus récents d'abord) appliqués
/// PAR LE SERVEUR (Serveur/Socle/Courriels/TracesCourriels.ListerAsync), joués par le pont au nom d'un agent qui a la fonction MAIL_LOT1, et
/// les lignes relues EXACTEMENT ; l'ouverture sans filtre montre les envois du jour (_ReinitialiserFiltres, :72-86) ; le texte du courriel
/// parti se relit par le détail (le double-clic, :110-137). La V3 trace aussi les échecs (CA03) : son filtre d'état en écarte un.
/// LE JUMEAU refusé : l'agent du banc, sans MAIL_LOT1, ne lit rien (403 du serveur). Lot 14 du plan « RIG v3 complet, mesuré par le banc du
/// parcours complet » (28/11/2026).
///
/// LE JEU : la fonction MAIL_LOT1 (« Mails envoyés en Lot 1 », DLL dans PROCESSUS_ET_FONCTIONALITE de RIG_DEV, lu le 28/11/2026) au catalogue
/// du greffe -- la lecture du banc la refusait au 28/11 (« le compte parcours.lecteur n'a pas la fonction MAIL_LOT1 ») --, donnée au rôle du
/// lecteur du banc (PARCOURS) et à un rôle de la sonde ; l'agent « sonde.courriels » ; dans soc.TraceEnvoi (Base/migrations/SOC-006_courriels.sql,
/// une ligne par étape) un envoi retenu, parti il y a deux jours, son courriel dans soc.CourrielEnvoye, et cinq JUMEAUX, chacun écarté par un
/// critère : parti avant la période, parti aujourd'hui (après elle), un autre destinataire, un autre modèle, un échec. Suivis 44000000-….
/// fix-ok: cause mesurée par le banc du parcours (28/11/2026, avant cette sonde) : « le compte parcours.lecteur n'a pas la fonction MAIL_LOT1 » ;
/// fichier neuf, retouché pour nommer ses constantes SujetEnvoye / CorpsEnvoye (un motif « { Sujet: Sujet } » se lit mal).
///
/// LOT 20 (28/11/2026) : le filtre « N° demande » de RIG v2 (OPE_LISTE_MAILS_LOT1.cs:248-251 : « X.numDem = … », le n° de la demande de la
/// ligne d'édition envoyée, LIGNE_EDITION.LGEDT_ID_DMND -> DEMANDE.DMND_NUM_DEMANDE, :213, :220), appliqué par le serveur
/// (TracesCourriels.ListerAsync). Une JUMELLE du retenu (44000000-…-007) passe tous les autres critères : seul le n° de demande de sa ligne
/// d'édition l'écarte. Leurs demandes et lignes d'édition (S20D…, identifiants 5000001-5000002) ne vivent que le temps du geste
/// (LignesAjoutees / LignesRetirees) : d'autres écrans du banc lisent v2.DEMANDE et v2.LIGNE_EDITION.
///
/// LES COURRIELS DE RIG v2 (lot 8 du plan « copie de dev enrichie », 01/12/2026) : ceux qu'OPE_LISTE_MAILS_LOT1 liste (EMAIL_ENVOYE par
/// LIGNE_EDITION_EMAIL_HISTO, et par LIGNE_EDITION.LGEDT_ID_EMAILENV avant l'historique), recopiés dans v2.*. Trois envois de la sonde 45
/// (EnvoisV2Ajoutes) : l'entrée qui ferait échouer une correction fausse est l'envoi 5000001, connu par l'historique SEUL (le lien direct
/// de sa ligne pointe un envoi plus récent) ; l'envoi 5000003, par le lien direct seul, parti pour DEUX lignes de deux demandes : une seule
/// ligne à l'écran (un courriel, deux pièces), retenue par le n° de l'une ou l'autre ; l'envoi 5000002, d'aujourd'hui, hors période.
/// fix-ok: cause mesurée le 01/12/2026 -- sur la copie de dev (serveur 5080, greffe 3801), « Courriels envoyés » montrait 0 courriel :
/// TracesCourriels.ListerAsync ne lisait que soc.TraceEnvoi, que seuls les envois de la V3 remplissent ; RIG_DEV en liste 201 324.
/// fix-ok: pas un correctif à l'aveugle -- le lot 20 AJOUTE ce critère en plusieurs endroits du fichier (jeu, jumelle, étape), mesuré par son
/// absence de la V3 au 28/11/2026 (filtres période, destinataire, modèle, état seuls).
/// </summary>
public sealed class SondeCourriels : ISondeEcran
{
    private const string Compte = "sonde.courriels", Role = "SONDE14_MAIL_LOT1";
    private const string Fonction = RoutesCourriels.FonctionCourrielsEnvoyes;
    private static readonly Guid Retenu = new("44000000-0000-4000-8000-000000000001"), DuJour = new("44000000-0000-4000-8000-000000000003");
    private const string Destinataire = "maitre.sonde44@avocat-demo.fr", SujetEnvoye = "Convocation de la sonde 44";
    private const string CorpsEnvoye = "Maitre,|Vous trouverez ci-dessous la convocation de la sonde 44.|$PieceJointe$|Le greffe";
    // Lot 20 : la jumelle du « N° demande », les numéros des deux demandes (varchar(11) de RIG_DEV) et leurs lignes d'édition.
    private static readonly Guid Jumelle = new("44000000-0000-4000-8000-000000000007");
    private const string DemandeRetenue = "S20D5000001", DemandeJumelle = "S20D5000002";

    private const string LignesAjoutees = $"""
        INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE) VALUES (5000001, '{DemandeRetenue}', 'V'), (5000002, '{DemandeJumelle}', 'V');
        DECLARE @identite int = COLUMNPROPERTY(OBJECT_ID('v2.LIGNE_EDITION'), 'LGEDT_ID_LGEDT', 'IsIdentity');
        IF @identite = 1 SET IDENTITY_INSERT v2.LIGNE_EDITION ON;
        INSERT INTO v2.LIGNE_EDITION (LGEDT_ID_LGEDT, LGEDT_ID_DMND, LGEDT_CODE_MODELE_DOC, LGEDT_TRANSMISSION, LGEDT_NUM_ORDRE, LGEDT_NOMBRE)
            VALUES (5000001, 5000001, 'S20_CONVOC', 'MAIL', 1, 1), (5000002, 5000002, 'S20_CONVOC', 'MAIL', 1, 1);
        IF @identite = 1 SET IDENTITY_INSERT v2.LIGNE_EDITION OFF;
        """;

    // LES COURRIELS DE RIG v2 (lot 8 du plan « copie de dev enrichie ») : ceux que liste OPE_LISTE_MAILS_LOT1 (:208-231), un courriel envoyé
    // (EMAIL_ENVOYE) par ligne d'édition, connu par l'historique LIGNE_EDITION_EMAIL_HISTO ou, avant lui, par LIGNE_EDITION.LGEDT_ID_EMAILENV.
    // La ligne 5000003 (demande S20D5000003) est partie deux fois : il y a deux jours (5000001, dans l'historique SEULEMENT, son lien direct
    // pointe le second envoi) et aujourd'hui (5000002, hors période) ; les lignes 5000004 et 5000005 (demandes S20D5000004 et S20D5000005)
    // sont parties ensemble il y a deux jours (5000003, lien direct SEULEMENT, comme un envoi d'avant l'historique ; 2 des 67 378 courriels de
    // RIG_DEV couvrent ainsi deux demandes). Un autre destinataire que la sonde 44 : ses critères n'en voient aucun.
    private const string DestinataireV2 = "maitre.sonde45@avocat-demo.fr", SujetV2 = "Convocation RIG v2 de la sonde 45";
    private const string CorpsV2 = "Maitre,|Votre convocation, partie de RIG v2.|Le greffe", DemandeV2 = "S20D5000003", DemandeV2Jumelle = "S20D5000004";
    private const string DemandeV2Seconde = "S20D5000005";

    private const string EnvoisV2Ajoutes = $"""
        INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE) VALUES (5000003, '{DemandeV2}', 'V'), (5000004, '{DemandeV2Jumelle}', 'V'),
            (5000005, '{DemandeV2Seconde}', 'V');
        DECLARE @parti datetime = DATEADD(MINUTE, 615, DATEADD(DAY, -2, CAST(CAST(@aujourdhui AS date) AS datetime)));
        DECLARE @identite int = COLUMNPROPERTY(OBJECT_ID('v2.EMAIL_ENVOYE'), 'EMAILENV_ID_EMAILENV', 'IsIdentity');
        IF @identite = 1 SET IDENTITY_INSERT v2.EMAIL_ENVOYE ON;
        INSERT INTO v2.EMAIL_ENVOYE (EMAILENV_ID_EMAILENV, EMAILENV_SUJET, EMAILENV_CORPS, EMAILENV_CORPS_HTML, EMAILENV_FROM, EMAILENV_COPY_TO,
                                     EMAILENV_TO, EMAILENV_DATE)
        VALUES (5000001, '{SujetV2}', '{CorpsV2}', 0, 'judiciaire@greffe-sonde44.fr', NULL, '{DestinataireV2}', @parti),
               (5000002, '{SujetV2}', '{CorpsV2}', 0, 'judiciaire@greffe-sonde44.fr', NULL, '{DestinataireV2}', DATEADD(DAY, 2, @parti)),
               (5000003, '{SujetV2}', '{CorpsV2}', 0, 'judiciaire@greffe-sonde44.fr', NULL, '{DestinataireV2}', DATEADD(MINUTE, 45, @parti));
        IF @identite = 1 SET IDENTITY_INSERT v2.EMAIL_ENVOYE OFF;
        SET @identite = COLUMNPROPERTY(OBJECT_ID('v2.LIGNE_EDITION'), 'LGEDT_ID_LGEDT', 'IsIdentity');
        IF @identite = 1 SET IDENTITY_INSERT v2.LIGNE_EDITION ON;
        INSERT INTO v2.LIGNE_EDITION (LGEDT_ID_LGEDT, LGEDT_ID_DMND, LGEDT_CODE_MODELE_DOC, LGEDT_TRANSMISSION, LGEDT_NUM_ORDRE, LGEDT_NOMBRE,
                                      LGEDT_ID_EMAILENV, LGEDT_EMAIL_TYPE)
            VALUES (5000003, 5000003, 'S20_CONVOC', 'MAIL', 1, 1, 5000002, 'S45_CONVOC'), (5000004, 5000004, 'S20_CONVOC', 'MAIL', 1, 1, 5000003, 'S45_CONVOC'),
                   (5000005, 5000005, 'S20_CONVOC', 'MAIL', 2, 1, 5000003, 'S45_CONVOC');
        IF @identite = 1 SET IDENTITY_INSERT v2.LIGNE_EDITION OFF;
        INSERT INTO v2.LIGNE_EDITION_EMAIL_HISTO (LEEH_ID_LGEDT, LEEH_ID_EMAILENV, LEEH_DATE)
            VALUES (5000003, 5000001, @parti), (5000003, 5000002, DATEADD(DAY, 2, @parti));
        """;

    private const string LignesRetirees = """
        DELETE FROM v2.LIGNE_EDITION_EMAIL_HISTO WHERE LEEH_ID_LGEDT IN (5000003, 5000004, 5000005);
        DELETE FROM v2.LIGNE_EDITION WHERE LGEDT_ID_LGEDT IN (5000001, 5000002, 5000003, 5000004, 5000005);
        DELETE FROM v2.EMAIL_ENVOYE WHERE EMAILENV_ID_EMAILENV IN (5000001, 5000002, 5000003);
        DELETE FROM v2.DEMANDE WHERE DMND_ID_DMND IN (5000001, 5000002, 5000003, 5000004, 5000005);
        """;

    public string Code => "PROC_MAIL_LOT1";

    public string? Jeu => $"""
        -- Lot 20 : les colonnes que lit le « N° demande » (TracesCourriels.ListerAsync) et qu'écrit LignesAjoutees, aux types de RIG_DEV.
        IF OBJECT_ID('v2.DEMANDE') IS NULL
            CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_ETAT_DEMANDE varchar(1) NOT NULL);
        {JeuSonde.Demandes}
        {JeuSonde.LignesEdition}
        -- Lot 8 (copie de dev enrichie) : les tables des courriels de RIG v2, aux types de RIG_DEV (lus le 01/12/2026).
        IF OBJECT_ID('v2.EMAIL_ENVOYE') IS NULL
            CREATE TABLE v2.EMAIL_ENVOYE (EMAILENV_ID_EMAILENV int IDENTITY(1, 1) NOT NULL PRIMARY KEY, EMAILENV_SUJET varchar(200) NOT NULL,
                EMAILENV_CORPS varchar(4000) NOT NULL, EMAILENV_CORPS_HTML bit NOT NULL, EMAILENV_FROM varchar(200) NULL, EMAILENV_REPLY varchar(200) NULL,
                EMAILENV_COPY_TO varchar(200) NULL, EMAILENV_TO varchar(2000) NULL, EMAILENV_DATE datetime NULL);
        IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_ID_EMAILENV') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_ID_EMAILENV int NULL;
        IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_EMAIL_TYPE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_EMAIL_TYPE varchar(40) NULL;
        IF OBJECT_ID('v2.LIGNE_EDITION_EMAIL_HISTO') IS NULL
            CREATE TABLE v2.LIGNE_EDITION_EMAIL_HISTO (LEEH_ID_LEEH int IDENTITY(1, 1) NOT NULL PRIMARY KEY, LEEH_ID_LGEDT int NOT NULL,
                LEEH_ID_EMAILENV int NOT NULL, LEEH_DATE datetime NULL);
        IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = '{Fonction}')
            INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('{Fonction}', 'Mails envoyés en Lot 1', 'DLL');
        IF NOT EXISTS (SELECT 1 FROM soc.Role WHERE Nom = '{Role}') INSERT INTO soc.Role (Nom, Libelle) VALUES ('{Role}', 'Sonde du lot 14 : MAIL_LOT1');
        INSERT INTO soc.RoleFonction (Role, Fonction)
        SELECT r.Nom, '{Fonction}' FROM soc.Role AS r WHERE r.Nom IN ('PARCOURS', '{Role}')
          AND NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS x WHERE x.Role = r.Nom AND x.Fonction = '{Fonction}');
        INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
        SELECT TOP 1 '{Compte}', 'COURRIELS', 'Sonde', 'SCOU14', 'M.', CodeGreffe, Id, 0 FROM soc.Service ORDER BY Id;
        INSERT INTO soc.CompteRole (IdCompte, Role) SELECT c.Id, r.Nom FROM soc.Compte AS c CROSS JOIN (VALUES ('BANC'), ('{Role}')) AS r (Nom)
        WHERE c.CompteWindows = '{Compte}';

        DECLARE @g varchar(20) = (SELECT TOP 1 CodeGreffe FROM soc.Service ORDER BY Id);
        DECLARE @parti datetime = DATEADD(MINUTE, 615, DATEADD(DAY, -2, CAST(CAST(@aujourdhui AS date) AS datetime)));
        INSERT INTO soc.CourrielEnvoye (Sujet, Corps, CorpsHtml, Expediteur, Reponse, Copie, Destinataires, DateEnvoi, Suivi, TypeModele)
        VALUES ('{SujetEnvoye}', '{CorpsEnvoye}', 0, 'judiciaire@greffe-sonde44.fr', NULL, NULL, '{Destinataire}', @parti, '{Retenu}', 'S44_CONVOC');
        DECLARE @courriel int = SCOPE_IDENTITY();
        -- Un envoi = ses étapes (EtapesCourriel), toutes au même numéro de suivi ; l'état se déduit des étapes (TracesCourriels.EtatSql).
        INSERT INTO soc.TraceEnvoi (DateCreation, CodeGreffe, Suivi, Application, Mode, Etape, IdCourriel, IdLigneEdition, Expediteur, Destinataires, Sujet, EstHtml,
                                    NbPieces, Succes, ErreurType, ErreurMessage, UtilisateurWindows, TypeModele)
        SELECT DATEADD(SECOND, e.Rang, DATEADD(DAY, v.Jours, @parti)), @g, v.Suivi, 'RIGV3', 'MANUEL', e.Etape,
               CASE WHEN v.Suivi = '{Retenu}' AND e.Etape = '{EtapesCourriel.CourrielEnregistre}' THEN @courriel END,
               CASE WHEN v.Suivi = '{Retenu}' THEN 5000001 WHEN v.Suivi = '{Jumelle}' THEN 5000002 END,
               'judiciaire@greffe-sonde44.fr', v.Dest, '{SujetEnvoye}', 0, 1,
               CASE WHEN e.Etape = '{EtapesCourriel.EnvoiSucces}' THEN 1 WHEN e.Etape = '{EtapesCourriel.EnvoiErreur}' THEN 0 END,
               CASE WHEN e.Etape = '{EtapesCourriel.EnvoiErreur}' THEN 'System.Net.Mail.SmtpFailedRecipientException' END,
               CASE WHEN e.Etape = '{EtapesCourriel.EnvoiErreur}' THEN 'Mailbox unavailable : 5.1.1 adresse inconnue' END,
               '{Compte}', v.Modele
        FROM (VALUES
            -- retenu ; jumeaux : avant la période (J-5), après elle (aujourd'hui), autre destinataire, autre modèle, échec
            (CAST('{Retenu}' AS uniqueidentifier), 0, '{Destinataire}', 'S44_CONVOC', 0),
            (CAST('44000000-0000-4000-8000-000000000002' AS uniqueidentifier), -3, '{Destinataire}', 'S44_CONVOC', 0),
            (CAST('{DuJour}' AS uniqueidentifier), 2, '{Destinataire}', 'S44_CONVOC', 0),
            (CAST('44000000-0000-4000-8000-000000000004' AS uniqueidentifier), 0, 'autre.destinataire@etude-demo.fr', 'S44_CONVOC', 0),
            (CAST('44000000-0000-4000-8000-000000000005' AS uniqueidentifier), 0, '{Destinataire}', 'AUTRE_MODELE', 0),
            (CAST('44000000-0000-4000-8000-000000000006' AS uniqueidentifier), 0, '{Destinataire}', 'S44_CONVOC', 1),
            -- lot 20 : la jumelle du « N° demande », sur tous les autres critères comme le retenu
            (CAST('{Jumelle}' AS uniqueidentifier), 0, '{Destinataire}', 'S44_CONVOC', 0)
        ) AS v (Suivi, Jours, Dest, Modele, Echec)
        CROSS APPLY (VALUES (0, '{EtapesCourriel.PreparationEmail}'), (1, '{EtapesCourriel.EnvoiDebut}'), (2, '{EtapesCourriel.AppelSmtp}'),
                            (3, CASE WHEN v.Echec = 1 THEN '{EtapesCourriel.EnvoiErreur}' ELSE '{EtapesCourriel.EnvoiSucces}' END),
                            (4, CASE WHEN v.Echec = 1 THEN NULL ELSE '{EtapesCourriel.CourrielEnregistre}' END)) AS e (Rang, Etape)
        WHERE e.Etape IS NOT NULL;
        """;

    private static string Jour(DateTime d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        var client = c.ClientDe(Compte);
        var parti = c.Jour.Date.AddDays(-2).AddMinutes(615);

        // Le jumeau sans droit : l'agent du banc n'a pas MAIL_LOT1 (la fonction de la procédure V2), il ne lit rien.
        var refus = await EcranCourriels.OuvrirAsync(c.Client, c.Greffe, null);
        if (refus is not { Mode: "refuse", Envois.Length: 0 } || !(refus.Message ?? "").Contains($"n'a pas la fonction {Fonction}", StringComparison.Ordinal))
            return new(false, false, $"jumeau refusé attendu (agent sans {Fonction}), rendu : {refus.Mode}, {refus.Envois.Length} envoi(s) « {refus.Message} »");

        // L'ouverture, sans filtre : les envois du jour (RIG v2 coche « du » à aujourd'hui), donc celui du jour et pas celui d'il y a deux jours.
        var ouverture = await EcranCourriels.OuvrirAsync(client, c.Greffe, null);
        if (ouverture.Mode != "serveur" || !ouverture.Envois.Any(e => e.Suivi == DuJour) || ouverture.Envois.Any(e => e.Suivi == Retenu))
            return new(false, false, $"ouverture (envois du jour) : {ouverture.Mode}, {ouverture.Envois.Length} envoi(s) « {ouverture.Message} » " +
                                     "(l'envoi du jour du jeu attendu, sans celui d'il y a deux jours)");

        await c.Sql(LignesAjoutees);
        try
        {
            await c.Sql(EnvoisV2Ajoutes);
            await PauseCaptureAsync(c);
            var preuve = await RechercherAsync(c, client, parti);
            if (!preuve.Relu) return preuve;
            return await RechercherEnvoisV2Async(c, client, parti) is { } ecart ? new(true, false, ecart)
                : preuve with { Detail = preuve.Detail + " ; les courriels de RIG v2 (EMAIL_ENVOYE par l'historique des lignes d'édition ET par le " +
                                                          "lien direct, comme OPE_LISTE_MAILS_LOT1) relus avec leur n° de demande, filtre « N° demande » " +
                                                          "et période compris, et le texte de l'un relu par le détail" };
        }
        finally { await c.Sql(LignesRetirees); }
    }

    /// <summary>
    /// PREUVE EN IMAGE (lot 20) : avec RIGV3_SONDE_COURRIELS_PAUSE = un chemin de fichier, la sonde, son jeu et les demandes du « N° demande »
    /// posés, y écrit le greffe, la base et l'agent du banc puis ATTEND que le fichier disparaisse (45 min au plus), comme
    /// RIGV3_SONDE_CLOTURE_PAUSE (Sondes/Cloture.cs) : un serveur lancé à part sur la base commune du banc sert alors l'écran « Courriels
    /// envoyés » à l'application, avec le retenu et sa jumelle. Sans la variable : rien ne change.
    /// </summary>
    public const string VariablePause = "RIGV3_SONDE_COURRIELS_PAUSE";

    private static async Task PauseCaptureAsync(ContexteSonde c)
    {
        if (Environment.GetEnvironmentVariable(VariablePause) is not { Length: > 0 } fichier) return;
        await System.IO.File.WriteAllTextAsync(fichier, $"greffe={c.Greffe}\nbase={await c.Valeur("SELECT DB_NAME()")}\ncompte={Compte}\n" +
                                              $"demande={DemandeRetenue}\njumelle={DemandeJumelle}\n");
        Console.WriteLine($"Sonde Courriels en pause pour une preuve à l'écran (N° demande {DemandeRetenue}) : supprimer {fichier} pour reprendre.");
        var fin = DateTime.Now.AddMinutes(45);
        while (System.IO.File.Exists(fichier) && DateTime.Now < fin) await Task.Delay(1000);
    }

    private static async Task<PreuveSonde> RechercherAsync(ContexteSonde c, ClientServeur client, DateTime parti)
    {
        // Lot 20 : les critères du lot 14 SANS n° de demande retiennent le retenu ET sa jumelle, chacun avec le n° de la demande de sa ligne
        // d'édition (la colonne « N° demande » de RIG v2) ; avec le n° de la demande du retenu, la jumelle est écartée.
        var sans = await EcranCourriels.OuvrirAsync(client, c.Greffe,
            new FiltreCourriels(Jour(c.Jour.AddDays(-3)), Jour(c.Jour.AddDays(-1)), "sonde44@avocat", "CONVOC", EtatsCourriel.Envoye));
        if (!(sans is { Mode: "serveur", Envois.Length: 2 } && sans.Envois.Any(x => x.Suivi == Retenu && x.Demande == DemandeRetenue)
              && sans.Envois.Any(x => x.Suivi == Jumelle && x.Demande == DemandeJumelle)))
            return new(true, false, $"Rechercher sans n° de demande : {sans.Mode} « {sans.Message} », " +
                                    string.Join(" ; ", sans.Envois.Select(x => $"{x.Suivi} {x.Demande}")) + " (le retenu et sa jumelle attendus, avec leurs n° de demande)");

        var filtre = new FiltreCourriels(Jour(c.Jour.AddDays(-3)), Jour(c.Jour.AddDays(-1)), "sonde44@avocat", "CONVOC", EtatsCourriel.Envoye,
                                         $" {DemandeRetenue} ");
        var vue = await EcranCourriels.OuvrirAsync(client, c.Greffe, filtre);
        var e = vue.Envois.FirstOrDefault();
        var ligneOk = vue is { Mode: "serveur", Envois.Length: 1 } && e is
        {
            Etat: EtatsCourriel.Envoye, TypeModele: "S44_CONVOC", Expediteur: "judiciaire@greffe-sonde44.fr", Destinataires: Destinataire,
            Sujet: SujetEnvoye, NbPieces: 1, IdCourriel: not null, Erreur: null, Agent: Compte, Demande: DemandeRetenue,
        } && e.Suivi == Retenu && e.Debut == parti;
        if (!ligneOk)
            return new(true, false, $"Rechercher (du, au, destinataire, modèle, état, n° de demande) : {vue.Mode} « {vue.Message} », " +
                                    string.Join(" ; ", vue.Envois.Select(x => $"{x.Suivi} {x.Debut:dd/MM/yyyy HH:mm} {x.Etat} {x.TypeModele} {x.Destinataires}")));

        var detail = await EcranCourriels.DetailAsync(client, c.Greffe, Retenu.ToString());
        var etapes = detail.Detail?.Etapes.Select(x => x.Etape).ToArray() ?? [];
        string[] attendues = [EtapesCourriel.PreparationEmail, EtapesCourriel.EnvoiDebut, EtapesCourriel.AppelSmtp, EtapesCourriel.EnvoiSucces,
                              EtapesCourriel.CourrielEnregistre];
        return detail is { Mode: "serveur", Detail: { Corps: CorpsEnvoye, CorpsHtml: false } } && etapes.SequenceEqual(attendues)
            ? new(true, true, "lecture seule (RIG v2 n'écrit rien dans PROC_MAIL_LOT1) : recherche V2 jouée par le pont, appliquée par le serveur, relue " +
                              "exactement -- période du / au, destinataire et modèle en « contient », état, n° de demande (lot 20, égal) : 1 envoi, ses 6 " +
                              "jumeaux écartés, dont celui que seul le n° de demande écarte ; ouverture sur " +
                              "les envois du jour ; le texte du courriel et ses 5 étapes relus par le détail ; jumeau refusé sans MAIL_LOT1")
            : new(true, false, $"Détail de l'envoi {Retenu} : {detail.Mode} « {detail.Message} », texte « {detail.Detail?.Corps} », étapes {string.Join(",", etapes)}");
    }

    /// <summary>
    /// Les courriels de RIG v2 dans « Courriels envoyés » : les critères de la sonde 44 posés sur le destinataire de la sonde 45 retiennent
    /// l'envoi connu par l'historique seul ET celui connu par le lien direct seul (une ligne pour ses deux lignes d'édition, deux pièces), pas
    /// celui d'aujourd'hui ; le n° de demande garde le premier, relu champ par champ (« Envoyé », comme la V2), et le n° de la SECONDE demande
    /// du courriel parti pour deux garde celui-ci ; le texte du premier se relit par le détail (le double-clic de la V2, :110-137). Rend la
    /// cause d'un écart, null si tout est relu.
    /// </summary>
    private static async Task<string?> RechercherEnvoisV2Async(ContexteSonde c, ClientServeur client, DateTime parti)
    {
        static string Lu(VueEcranCourriels v) => $"{v.Mode} « {v.Message} », " + string.Join(" ; ", v.Envois.Select(x =>
            $"{x.Suivi} {x.Debut:dd/MM/yyyy HH:mm} {x.Etat} {x.TypeModele} {x.Destinataires} {x.Demande}"));

        var sans = await EcranCourriels.OuvrirAsync(client, c.Greffe,
            new FiltreCourriels(Jour(c.Jour.AddDays(-3)), Jour(c.Jour.AddDays(-1)), "sonde45@avocat", "CONVOC", EtatsCourriel.Envoye));
        if (!(sans is { Mode: "serveur", Envois.Length: 2 } && sans.Envois.Any(x => x is { Demande: DemandeV2, NbPieces: 1 } && x.Debut == parti)
              && sans.Envois.Any(x => x is { Demande: DemandeV2Jumelle, NbPieces: 2 } && x.Debut == parti.AddMinutes(45))))
            return $"Courriels de RIG v2 sans n° de demande : {Lu(sans)} (attendus : {DemandeV2} du {parti:dd/MM HH:mm} par l'historique, 1 pièce ; " +
                   $"{DemandeV2Jumelle} par le lien direct, une seule ligne pour ses deux lignes d'édition, 2 pièces ; pas celui d'aujourd'hui)";

        var vue = await EcranCourriels.OuvrirAsync(client, c.Greffe,
            new FiltreCourriels(Jour(c.Jour.AddDays(-3)), Jour(c.Jour.AddDays(-1)), "sonde45@avocat", "CONVOC", EtatsCourriel.Envoye, DemandeV2));
        var e = vue.Envois.FirstOrDefault();
        if (!(vue is { Mode: "serveur", Envois.Length: 1 } && e is
              {
                  Etat: EtatsCourriel.Envoye, TypeModele: "S45_CONVOC", Expediteur: "judiciaire@greffe-sonde44.fr", Destinataires: DestinataireV2,
                  Sujet: SujetV2, NbPieces: 1, IdCourriel: null, Erreur: null, Demande: DemandeV2,
              } && e.Debut == parti))
            return $"Courriels de RIG v2, n° de demande {DemandeV2} : {Lu(vue)} (l'envoi du {parti:dd/MM HH:mm} seul attendu)";

        var seconde = await EcranCourriels.OuvrirAsync(client, c.Greffe,
            new FiltreCourriels(Jour(c.Jour.AddDays(-3)), Jour(c.Jour.AddDays(-1)), "sonde45@avocat", "CONVOC", EtatsCourriel.Envoye, DemandeV2Seconde));
        if (!(seconde is { Mode: "serveur", Envois: [{ Demande: DemandeV2Seconde, NbPieces: 2 } courriel] } && courriel.Debut == parti.AddMinutes(45)))
            return $"Courriels de RIG v2, n° de demande {DemandeV2Seconde} (seconde ligne du courriel parti pour deux) : {Lu(seconde)}";

        // Une date saisie chiffre par chiffre passe par les années 0002, 0020, 0202 (la recherche part à chaque changement, comme la V2) :
        // le serveur rendait 500 (SqlDateTime overflow) et l'écran « Serveur injoignable ». Bornes extrêmes : les trois courriels de la sonde 45.
        var extremes = await EcranCourriels.OuvrirAsync(client, c.Greffe,
            new FiltreCourriels("0202-01-01", "9999-12-31", "sonde45@avocat", "CONVOC", EtatsCourriel.Envoye));
        if (extremes is not { Mode: "serveur", Envois.Length: 3 })
            return $"Courriels de RIG v2 du 01/01/0202 au 31/12/9999 (date en cours de saisie) : {Lu(extremes)} (les trois courriels de la sonde 45 attendus)";

        var detail = await EcranCourriels.DetailAsync(client, c.Greffe, e.Suivi.ToString());
        return detail is { Mode: "serveur", Detail: { Corps: CorpsV2, CorpsHtml: false, Envoi.Demande: DemandeV2 } }
            ? null
            : $"Détail du courriel de RIG v2 {e.Suivi} : {detail.Mode} « {detail.Message} », texte « {detail.Detail?.Corps} »";
    }
}
