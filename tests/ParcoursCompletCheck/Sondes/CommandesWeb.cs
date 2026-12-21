using System.IO;
using System.Text.Json;
using RigV3Desktop.Pont;

namespace ParcoursCompletCheck;

/// <summary>
/// « Commandes web » (PROC_COMMANDES_WEB, Pont/EcranCommandesWeb.cs + EcranCommandesWebBase.cs) : VALIDER une commande sur le dossier
/// cherché DANS LA BASE, comme l'écran le fait -- choisir la commande (le pont cherche son dossier par le SIREN reçu, la recherche de
/// « Réquisitions », REQUI de RIG v2 : Serveur/Socle/EcransMain/LectureEntreprisesRequi.cs), retenir le dossier trouvé, Decider
/// « Valider » ; règles de NéoRIG (TraiterCommandeWebService.ValiderAsync ; écriture : Serveur/Socle/EcransMain/EcritureCommandesWeb.cs,
/// sources citées). Relue par le pont dans une session NEUVE : la commande est sous la tuile « Validée », rattachée au dossier retenu
/// par la demande de sa validation. Lot 7 du plan « RIG v3 complet, mesuré par le banc du parcours complet » (28/11/2026) ; la mise en
/// attente (geste secondaire) est prouvée par tests/EcransMainBaseCheck/ParcoursLot7.cs.
///
/// DEUX COMMANDES (lot 19 du plan, 28/11/2026) :
///   - 3700001, UN CERTIFICAT DE NON-FAILLITE (famille 5) : son escalier se fait en base (dossier concerné, certificat, édition) ;
///   - 4900001, UN ÉTAT D'ENDETTEMENT (famille 2) : ses types d'inscription commandés viennent du FLUX XML de la commande (CMDWB_FLUX,
///     typePrivilege 01, 02, 10, 20, 29), lus par le serveur et traduits par TYPE_INSCRIPTION (LectureCommandesWeb.cs) : le pont montre
///     leurs cases pré-cochées (N -> PN/NJ/FA/PNAG, V -> PV, 10 -> Y et Z -> NP et Z, D) et le type sans case (29, ANAEM) ; la sonde
///     DÉCOCHE Z et met 2 exemplaires -- le choix de l'agent fait foi pour l'édition.
/// Puis le CONTRÔLE SQL DES ÉDITIONS POSÉES dans la file (v2.DEMANDE_EDITION, phase C) sur la demande de chaque validation : la lettre
/// d'accompagnement (EFORMA1_3_IMP) et le certificat (ACNF_1_IMP) ; la lettre et l'état (LOT2_ETAT_END_RSM, 2 exemplaires), la
/// COMMANDE_ETAT_ENDETTEMENT des types cochés (N,V,Y,D : sans Z). Relue par le pont : « Validée », ses documents dans « Ce qui a été
/// envoyé » (plus « Aucun document n'a été édité »).
///
/// LE JEU : les tables de la recherche des dossiers (celles de SondeRequisitions, rejouées : chaque ordre est « si absente ») ;
/// COMMANDE_WEB (absente : 500 au 28/11) créée si absente, aux types de NéoRIG (D:\RIG-V3\Documentation\scripts\
/// 1824-creer-commande-web.sql:25-52), les colonnes du traitement et du flux ajoutées si un jeu ne les a pas ; ce que Valider écrit dans
/// DEMANDE et AFFAIRE (RigDatabase\dbo\Tables\DEMANDE.sql, AFFAIRE.sql) ; ce que l'édition lit et écrit, aux types de RIG_DEV (lu le
/// 28/11/2026) : TYPE_INSCRIPTION (ses lignes 01, 02, 10, 20, 29), PARAMETRE_EDITION (LOT2_ETAT_END_RSM, comme RIG_DEV), CODE_MODELE_DOC
/// (ACNF_1_IMP, CNIRC_2_IMP, EFORMA1_3_IMP), les réglages NOM_FICHIER_SIGNATURE et NOM_FICHIER_SCEAU_ET_SIGNATURE (soc.Reglage, valeurs
/// de RIG_DEV), INFO_DESTINATAIRE, LIGNE_EDITION, DEMANDE_EDITION, COMMANDE_ETAT_ENDETTEMENT, PSEUDO_VARIABLE ; les commandes À TRAITER,
/// au SIREN et à la dénomination d'un dossier RCS de la base du banc, en cours (ni radié ni en procédure collective : son certificat de
/// non-faillite est délivrable), avec leur flux.
/// </summary>
// fix-ok: refus du chef (main bad949c) -- la sonde prouvait « Mettre en attente », un geste secondaire ; elle prouve maintenant le geste
// principal, Valider, sur le dossier cherche en base (vu rouge avant la correction : « Valider » refuse SansEcriture).
// fix-ok: lot 19 (plan-f4fb097f) -- l'etat d'endettement (types du flux) et les editions posees, ecarts mesures sur les captures
// lot7\commandes-web-7 et -8 ; la sonde est vue ROUGE, defaut reinjecte (types du flux non rendus) : « types du flux mal lus par le pont ».
public sealed class SondeCommandesWeb : ISondeEcran
{
    private const int Id = 3700001;
    private const int IdEtat = 4900001;

    /// <summary>
    /// PREUVE EN IMAGE (lot 19, comme Sondes/Cloture.cs du lot 11) : avec RIGV3_SONDE_COMMANDES_WEB_PAUSE = un chemin de fichier, la
    /// sonde, son Jeu joué et avant ses gestes, y écrit le greffe et la base du banc puis ATTEND que le fichier disparaisse (45 min au
    /// plus). Un serveur lancé à part sur la base commune du banc sert alors à l'application l'état d'endettement 4900002 (le même flux
    /// que 4900001), à valider à l'écran ; la sonde reprend ensuite sur 3700001 et 4900001. Sans la variable : rien ne change.
    /// </summary>
    public const string VariablePause = "RIGV3_SONDE_COMMANDES_WEB_PAUSE";

    private static async Task PauseCaptureAsync(ContexteSonde c)
    {
        if (Environment.GetEnvironmentVariable(VariablePause) is not { Length: > 0 } fichier) return;
        await File.WriteAllTextAsync(fichier, $"greffe={c.Greffe}\nbase={await c.Valeur("SELECT DB_NAME()")}\ncommande=4900002\n");
        Console.WriteLine($"Sonde Commandes web en pause pour une preuve à l'écran (commande 4900002) : supprimer {fichier} pour reprendre.");
        var fin = DateTime.Now.AddMinutes(45);
        while (File.Exists(fichier) && DateTime.Now < fin) await Task.Delay(1000);
    }

    public string Code => "PROC_COMMANDES_WEB";

    public string? Jeu => new SondeRequisitions().Jeu + """

        IF OBJECT_ID('v2.COMMANDE_WEB') IS NULL
            CREATE TABLE v2.COMMANDE_WEB (CMDWB_ID_CMDWB int NOT NULL PRIMARY KEY, CMDWB_REFERENCE_COMMANDE varchar(100) NULL,
                CMDWB_NUMERO_SUIVI varchar(100) NULL, CMDWB_DATE_COMMANDE datetime NULL, CMDWB_FAMILLE tinyint NULL, CMDWB_TYPE_PRODUIT varchar(10) NULL,
                CMDWB_ORIGINE varchar(3) NULL, CMDWB_SIREN varchar(9) NULL, CMDWB_DENOMINATION varchar(255) NULL, CMDWB_NOM_REQUERANT varchar(250) NULL,
                CMDWB_ETAT char(1) NOT NULL DEFAULT ('A'), CMDWB_MOTIF varchar(500) NULL, CMDWB_DATE_TRAITEMENT datetime NULL);
        IF COL_LENGTH('v2.COMMANDE_WEB', 'CMDWB_ID_UTLST') IS NULL ALTER TABLE v2.COMMANDE_WEB ADD CMDWB_ID_UTLST int NULL;
        IF COL_LENGTH('v2.COMMANDE_WEB', 'CMDWB_DATE_MODIFICATION') IS NULL
            ALTER TABLE v2.COMMANDE_WEB ADD CMDWB_DATE_MODIFICATION datetime NOT NULL DEFAULT (getdate());
        IF COL_LENGTH('v2.COMMANDE_WEB', 'CMDWB_ID_DMND') IS NULL ALTER TABLE v2.COMMANDE_WEB ADD CMDWB_ID_DMND int NULL;
        IF COL_LENGTH('v2.COMMANDE_WEB', 'CMDWB_FLUX') IS NULL ALTER TABLE v2.COMMANDE_WEB ADD CMDWB_FLUX varbinary(max) NULL;
        IF COL_LENGTH('v2.COMMANDE_WEB', 'CMDWB_CODE_GREFFE') IS NULL ALTER TABLE v2.COMMANDE_WEB ADD CMDWB_CODE_GREFFE varchar(4) NULL;
        IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_UTLST') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_UTLST int NULL;

        IF OBJECT_ID('v2.TYPE_INSCRIPTION') IS NULL
            CREATE TABLE v2.TYPE_INSCRIPTION (R_TYPEINSCRI_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEINSCRI_LIBELLE_ECRAN varchar(35) NOT NULL,
                R_TYPEINSCRI_PARIS varchar(16) NULL);
        INSERT INTO v2.TYPE_INSCRIPTION (R_TYPEINSCRI_VALEUR, R_TYPEINSCRI_LIBELLE_ECRAN, R_TYPEINSCRI_PARIS)
        SELECT t.v, t.l, t.p
        FROM (VALUES ('N', N'Nantissement fonds de commerce', '01'), ('V', N'Privilège de vendeur', '02'), ('Y', N'Nantissement parts sociales SCI', '10'),
                     ('Z', N'Nantissement judiciaire parts SCI', '10'), ('D', N'Déclaration de créance', '20'), ('M', N'Privilège de l''ANAEM', '29')) AS t(v, l, p)
        WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_INSCRIPTION AS x WHERE x.R_TYPEINSCRI_VALEUR = t.v);

        IF OBJECT_ID('v2.PARAMETRE_EDITION') IS NULL
            CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(100) NOT NULL,
                PRMED_RECTO_VERSO bit NOT NULL DEFAULT 0, PRMED_AFFICHER_AVANT_IMPRESSION bit NOT NULL DEFAULT 0, PRMED_CODE_CFECP varchar(50) NULL,
                PRMED_LISTE varchar(4000) NOT NULL DEFAULT '', PRMED_CODE_ENTITE_SOURCE varchar(16) NULL, PRMED_CODE_PROCESSUS varchar(40) NULL,
                PRMED_CODE_MAQUETTE varchar(40) NULL, PRMED_TYPE_GENERATION varchar(15) NULL, PRMED_NOMBRE_EXEMPLAIRES int NOT NULL DEFAULT 1,
                PRMED_READ_ONLY bit NOT NULL DEFAULT 0, PRMED_NUM_GROUPE_IMPRESSION varchar(30) NULL, PRMED_TRIBUNAL_DIGITAL_NATURE_DOC varchar(50) NULL);
        IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_TYPE_PAPIER') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_TYPE_PAPIER varchar(10) NULL;
        EXEC sp_executesql N'
        INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION, PRMED_CODE_MAQUETTE, PRMED_CODE_PROCESSUS, PRMED_TYPE_PAPIER,
            PRMED_RECTO_VERSO, PRMED_CODE_ENTITE_SOURCE)
        SELECT ''LOT2_ETAT_END_RSM'', ''Etat d''''endettement par débiteur'', ''FUSION_RIG'', ''LOT2_ETAT_END_RSM'', ''ETAT_ENDETTEMENT'', ''SECURISE'', 1,
               ''INSCRIPTION''
        WHERE NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''LOT2_ETAT_END_RSM'');';

        IF OBJECT_ID('v2.CODE_MODELE_DOC') IS NULL
            CREATE TABLE v2.CODE_MODELE_DOC (R_CODEMODELE_VALEUR varchar(50) NOT NULL PRIMARY KEY, R_CODEMODELE_LIBELLE_ECRAN varchar(35) NOT NULL);
        INSERT INTO v2.CODE_MODELE_DOC (R_CODEMODELE_VALEUR, R_CODEMODELE_LIBELLE_ECRAN)
        SELECT m.v, m.l FROM (VALUES ('ACNF_1_IMP', 'Certificat de non faillite'), ('CNIRC_2_IMP', 'Certificat Non_Inscrit au RCS AC'),
                                     ('EFORMA1_3_IMP', 'lettre d''envoi REQUI ')) AS m(v, l)
        WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_MODELE_DOC AS x WHERE x.R_CODEMODELE_VALEUR = m.v);

        INSERT INTO soc.Reglage (Code, Libelle, Valeur)
        SELECT r.c, r.l, r.v FROM (VALUES ('NOM_FICHIER_SIGNATURE', N'Signature de la lettre d''envoi (sonde Commandes web)', 'Signature'),
                                          ('NOM_FICHIER_SCEAU_ET_SIGNATURE', N'Sceau des certificats (sonde Commandes web)', 'sceau-et-signature')) AS r(c, l, v)
        WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.c);
        -- La sortie des editions du REQUI (FileEdition.ResoudreAsync de NéoRIG, lot 2 du plan-d8defb72) : emission immediate, comme le
        -- greffe de RIG_DEV (lu le 03/12/2026) ; sans ce reglage, NéoRIG retient la file AMIDCA, absente de cette base.
        INSERT INTO soc.Reglage (Code, Libelle, Valeur) SELECT 'REQUI_EDITION', N'Sortie des editions du REQUI (sonde Commandes web)', '0'
        WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = 'REQUI_EDITION');

        IF OBJECT_ID('v2.INFO_DESTINATAIRE') IS NULL CREATE TABLE v2.INFO_DESTINATAIRE (INFDS_ID_INFDS int NOT NULL PRIMARY KEY);
        IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_TRANSMISSION') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_TRANSMISSION varchar(3) NULL;
        IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_DATE_EN_TETE') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_DATE_EN_TETE datetime NULL;
        IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_NOM_DESTINATAIRE') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_NOM_DESTINATAIRE varchar(255) NULL;
        IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_FORMAT_NON_STRUCTURE') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_FORMAT_NON_STRUCTURE bit NULL;
        IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_BLOC_ADRESSE') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_BLOC_ADRESSE varchar(800) NULL;
        IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_CODE_POSTAL') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_CODE_POSTAL varchar(9) NULL;
        IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_LOCALITE_POSTALE') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_LOCALITE_POSTALE varchar(35) NULL;
        IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_CLIENT') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_CLIENT bit NULL;
        IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_ID_INFDS') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_ID_INFDS int NULL;

        IF OBJECT_ID('v2.DEMANDE_EDITION') IS NULL CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int NOT NULL PRIMARY KEY);
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ID_DMND') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ID_DMND int NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LIBELLE_DOCUMENT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LIBELLE_DOCUMENT varchar(255) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_MAQUETTE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_MAQUETTE varchar(40) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_PAPIER') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_PAPIER varchar(10) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NOMBRE_EXEMPLAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NOMBRE_EXEMPLAIRE smallint NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_PHASE_TRAITEMENT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_PHASE_TRAITEMENT varchar(10) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ID_LGEDT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ID_LGEDT int NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_PROCESSUS') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_PROCESSUS varchar(40) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_GENERATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_GENERATION varchar(32) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_PARAMETRE_GENERATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_PARAMETRE_GENERATION varchar(max) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_SOURCE varchar(16) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_SOURCE varchar(40) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LIBELLE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LIBELLE_SOURCE varchar(max) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_DESIGNATION_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL;
        IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_IMPRIMANTE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_IMPRIMANTE varchar(255) NULL;

        IF OBJECT_ID('v2.COMMANDE_ETAT_ENDETTEMENT') IS NULL
            CREATE TABLE v2.COMMANDE_ETAT_ENDETTEMENT (CMDEND_ID_CMDEND int IDENTITY(4900001, 1) NOT NULL PRIMARY KEY, CMDEND_ID_ENTRP int NULL,
                CMDEND_ID_DMND int NOT NULL, CMDEND_TYPE_INS_CMND varchar(max) NOT NULL, CMDEND_KBIS bit NOT NULL, CMDEND_ETAT_TRAITEMENT varchar(2) NOT NULL,
                CMDEND_ORIGINE varchar(50) NULL, CMDEND_ID_DBEND int NULL, CMDEND_ID_ADRBS_CONCERNANT int NULL,
                CMDEND_CERTIF_NON_FAILLITE bit NOT NULL DEFAULT (0));

        EXEC sp_executesql N'
        INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_DATE_COMMANDE, CMDWB_FAMILLE,
            CMDWB_TYPE_PRODUIT, CMDWB_ORIGINE, CMDWB_SIREN, CMDWB_DENOMINATION, CMDWB_NOM_REQUERANT, CMDWB_ETAT, CMDWB_FLUX)
        SELECT TOP (1) 3700001, ''SONDE-LOT7-1'', ''SONDE-LOT7-1-1'', DATEADD(hour, 8, @aujourdhui), 5, ''FA-CF'', ''IG'', s.Siren,
               e.Denomination, ''REQUERANT SONDE'', ''A'',
               CAST(''<?xml version="1.0" encoding="utf-8"?><documentParIdentifiantCommande><identifiantCommande><referenceCommande>SONDE-LOT7-1</referenceCommande></identifiantCommande>''
                    + ''<referenceClient>CLI-SONDE-7</referenceClient><coordonneesLivraison><adresseLigne1>ETUDE SONDE LOT7</adresseLigne1>''
                    + ''<adresseLigne2>3 PLACE DE LA SONDE</adresseLigne2><codePostal>38000</codePostal><bureauDistributeur>GRENOBLE</bureauDistributeur>''
                    + ''<codePays>FR</codePays></coordonneesLivraison><document><identifiantSuiviCommande>SONDE-LOT7-1-1</identifiantSuiviCommande>''
                    + ''<identifiantDocument><typeDeProduit>FA-CF</typeDeProduit><identifiantProduitSimple><numeroGestion>'' + s.NumeroGestion
                    + ''</numeroGestion><siren>'' + s.Siren + ''</siren></identifiantProduitSimple></identifiantDocument><nbExemplaires>1</nbExemplaires>''
                    + ''</document></documentParIdentifiantCommande>'' AS varbinary(max))
        FROM rec.DossierRcs AS s JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        WHERE s.DateRadiation IS NULL AND s.Siren LIKE ''[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'' AND LEN(e.Denomination) >= 4
          AND NOT EXISTS (SELECT 1 FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_RPRTR = s.IdEntreprise)
          AND NOT EXISTS (SELECT 1 FROM rec.DossierRcs AS d WHERE d.Siren = s.Siren AND d.Id <> s.Id)
        ORDER BY s.Id;
        INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_DATE_COMMANDE, CMDWB_FAMILLE,
            CMDWB_TYPE_PRODUIT, CMDWB_ORIGINE, CMDWB_SIREN, CMDWB_DENOMINATION, CMDWB_NOM_REQUERANT, CMDWB_ETAT, CMDWB_FLUX)
        SELECT TOP (1) 4900001, ''IG-SONDE19'', ''SONDE-LOT19-1-1'', DATEADD(hour, 9, @aujourdhui), 2, ''ET-CP'', ''IG'', s.Siren,
               e.Denomination, ''REQUERANT SONDE'', ''A'',
               CAST(''<?xml version="1.0" encoding="utf-8"?><documentParIdentifiantCommande><identifiantCommande><referenceCommande>IG-SONDE19</referenceCommande></identifiantCommande>''
                    + ''<referenceClient>CLI-SONDE-19</referenceClient><coordonneesLivraison><adresseLigne1>ETUDE SONDE LOT19</adresseLigne1>''
                    + ''<adresseLigne2>12 RUE DE LA SONDE</adresseLigne2><codePostal>38000</codePostal><bureauDistributeur>GRENOBLE</bureauDistributeur>''
                    + ''<codePays>FR</codePays></coordonneesLivraison><document><identifiantSuiviCommande>SONDE-LOT19-1-1</identifiantSuiviCommande>''
                    + ''<identifiantDocument><typeDeProduit>ET-CP</typeDeProduit><identifiantPrivilegeNantissement><siren>'' + s.Siren + ''</siren>''
                    + ''<nomDenoRequisition>DEBITEUR SONDE</nomDenoRequisition><typePrivilege>01</typePrivilege><typePrivilege>02</typePrivilege>''
                    + ''<typePrivilege>10</typePrivilege><typePrivilege>20</typePrivilege><typePrivilege>29</typePrivilege>''
                    + ''</identifiantPrivilegeNantissement></identifiantDocument><nbExemplaires>1</nbExemplaires></document></documentParIdentifiantCommande>''
                    AS varbinary(max))
        FROM rec.DossierRcs AS s JOIN rec.Entreprise AS e ON e.Id = s.IdEntreprise
        WHERE s.DateRadiation IS NULL AND s.Siren LIKE ''[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'' AND LEN(e.Denomination) >= 4
          AND NOT EXISTS (SELECT 1 FROM v2.PROCEDURE_COLLECTIVE AS p WHERE p.PRCLL_ID_RPRTR = s.IdEntreprise)
          AND NOT EXISTS (SELECT 1 FROM rec.DossierRcs AS d WHERE d.Siren = s.Siren AND d.Id <> s.Id)
        ORDER BY s.Id DESC;
        INSERT INTO v2.COMMANDE_WEB (CMDWB_ID_CMDWB, CMDWB_REFERENCE_COMMANDE, CMDWB_NUMERO_SUIVI, CMDWB_DATE_COMMANDE, CMDWB_FAMILLE,
            CMDWB_TYPE_PRODUIT, CMDWB_ORIGINE, CMDWB_SIREN, CMDWB_DENOMINATION, CMDWB_NOM_REQUERANT, CMDWB_ETAT, CMDWB_FLUX)
        SELECT 4900002, ''IG-SONDE19C'', ''SONDE-LOT19-2-1'', DATEADD(hour, 10, @aujourdhui), CMDWB_FAMILLE, CMDWB_TYPE_PRODUIT, CMDWB_ORIGINE,
               CMDWB_SIREN, CMDWB_DENOMINATION, CMDWB_NOM_REQUERANT, ''A'', CMDWB_FLUX
        FROM v2.COMMANDE_WEB WHERE CMDWB_ID_CMDWB = 4900001;',
            N'@aujourdhui datetime', @aujourdhui;
        """;

    public async Task<PreuveSonde> GesteAsync(ContexteSonde c)
    {
        await c.Sql(Acces(c.Greffe));
        foreach (var lot in Ressort(c.Greffe).Split("\nGO\n")) await c.Sql(lot);
        await PauseCaptureAsync(c);
        var faillite = await ValiderAsync(c, Id, "ACNF_1_IMP", _ => Task.FromResult<string?>(null));
        if (faillite is { Fait: false } or { Relu: false }) return faillite;
        var etat = await ValiderAsync(c, IdEtat, "LOT2_ETAT_END_RSM", TypesAsync);
        if (etat is { Fait: false } or { Relu: false }) return etat;
        var types = await c.Valeur($"""
            SELECT k.CMDEND_TYPE_INS_CMND FROM v2.COMMANDE_ETAT_ENDETTEMENT AS k JOIN v2.COMMANDE_WEB AS w ON w.CMDWB_ID_DMND = k.CMDEND_ID_DMND
            WHERE w.CMDWB_ID_CMDWB = {IdEtat}
            """);
        var exemplaires = await c.Valeur($"""
            SELECT e.DMNED_NOMBRE_EXEMPLAIRE FROM v2.DEMANDE_EDITION AS e JOIN v2.COMMANDE_WEB AS w ON w.CMDWB_ID_DMND = e.DMNED_ID_DMND
            WHERE w.CMDWB_ID_CMDWB = {IdEtat} AND e.DMNED_CODE_MAQUETTE = 'LOT2_ETAT_END_RSM'
            """);
        return types == "N,V,Y,D" && exemplaires == "2"
            ? new(true, true, $"{faillite.Detail} ; {etat.Detail} ; état commandé en base : types {types} (Z décoché), {exemplaires} exemplaires")
            : new(true, false, $"{etat.Detail} ; mais en base : COMMANDE_ETAT_ENDETTEMENT « {types} » (attendu N,V,Y,D), état en {exemplaires} exemplaire(s) (attendu 2)");
    }

    /// <summary>
    /// Le contrôle d'accès de NéoRIG (commit 53cce24f, 20/12/2026 : AdressesCommandesWeb.AutoriseAsync et CMDWB_CODE_GREFFE) : l'agent a le
    /// droit PROC_COMMANDES_WEB sur SON greffe, la commande porte le code de ce greffe (NOT NULL dans RIG_DEV). Le jeu d'avant ne portait ni
    /// l'un ni l'autre : Valider rendait 403 « Commande inaccessible pour cet agent ou ce greffe. » (lot 26 du plan-78e3a1ea ; même correction
    /// que f430466f pour EcransMainBaseCheck, dont ParcoursLot7.cs prouve les deux refus). Le droit passe par les rôles des comptes du greffe,
    /// comme pour l'agent du banc (rôle BANC) ; les commandes sans code reçoivent celui du greffe. Aussi joué par Sondes/JarvitelMains.cs.
    /// </summary>
    public static string Acces(string greffe) => $"""
        IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'PROC_COMMANDES_WEB')
            INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('PROC_COMMANDES_WEB', 'Commandes web', 'V3');
        INSERT INTO soc.RoleFonction (Role, Fonction)
        SELECT DISTINCT r.Role, 'PROC_COMMANDES_WEB' FROM soc.CompteRole AS r JOIN soc.Compte AS a ON a.Id = r.IdCompte
        WHERE a.CodeGreffe = '{greffe}'
          AND NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS x WHERE x.Role = r.Role AND x.Fonction = 'PROC_COMMANDES_WEB');
        UPDATE v2.COMMANDE_WEB SET CMDWB_CODE_GREFFE = '{greffe}' WHERE CMDWB_CODE_GREFFE IS NULL;
        """;

    /// <summary>
    /// Le CONTRÔLE DE DÉLIVRANCE d'un certificat (DecisionsCommandesWeb.ControlerRessortAsync, commit 6ac61261, 20/12/2026 ; NéoRIG
    /// CertificatsFailliteRepository.cs:121-183) lit le siège du dossier visé (v2.ETABLISSEMENT actif, son adresse rec.Adresse) et le
    /// ressort de sa commune (v2.COMMUNE, v2.INFO_GREFFE.CODE_GREFFE_POURADRESSE). Le dossier que la sonde vise (pris en base par son SIREN)
    /// n'a pas de siège : Valider demandait alors à l'agent de confirmer « Adresse de l'établissement introuvable. Confirmez le certificat
    /// choisi. », et la sonde lisait un message vide. Comme f430466f pour EcransMainBaseCheck : un siège SPM au Paradou (13520), commune posée
    /// au ressort de CE greffe -- aucune réserve, aucune confirmation à demander. Pas Grenoble : la base des jeux l'a déjà au ressort de 3801
    /// (PROC_CINS.sql), le siège y serait « hors ressort ». Un dossier qui a déjà un siège connu n'est pas touché.
    /// </summary>
    public static string Ressort(string greffe) => $"""
        IF COL_LENGTH('v2.INFO_GREFFE', 'CODE_GREFFE_POURADRESSE') IS NULL ALTER TABLE v2.INFO_GREFFE ADD CODE_GREFFE_POURADRESSE varchar(4) NULL;
        IF COL_LENGTH('v2.COMMUNE', 'R_COMMUNE_CODE_INSEE') IS NULL ALTER TABLE v2.COMMUNE ADD R_COMMUNE_CODE_INSEE varchar(5) NULL;
        IF COL_LENGTH('v2.COMMUNE', 'R_COMMUNE_CODE_GREFFE') IS NULL ALTER TABLE v2.COMMUNE ADD R_COMMUNE_CODE_GREFFE varchar(4) NULL;
        IF COL_LENGTH('v2.COMMUNE', 'R_COMMUNE_CODE_PERIME') IS NULL ALTER TABLE v2.COMMUNE ADD R_COMMUNE_CODE_PERIME bit NULL;
        IF COL_LENGTH('v2.TYPE_ADRESSE', 'R_TYPEADRESS_ANCIEN_ETABLISSEMENT') IS NULL ALTER TABLE v2.TYPE_ADRESSE ADD R_TYPEADRESS_ANCIEN_ETABLISSEMENT bit NULL;
        IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_ID_NINSC') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_ID_NINSC int NULL;
        """ + "\nGO\n" + $"""
        IF NOT EXISTS (SELECT 1 FROM v2.TYPE_ADRESSE WHERE R_TYPEADRESS_VALEUR = 'SPM')
            EXEC sp_executesql N'INSERT INTO v2.TYPE_ADRESSE (R_TYPEADRESS_VALEUR, R_TYPEADRESS_ANCIEN_ETABLISSEMENT) VALUES (''SPM'', 0)';
        IF NOT EXISTS (SELECT 1 FROM v2.COMMUNE WHERE R_COMMUNE_COMMUNE = 'PARADOU' AND R_COMMUNE_CODE_POSTAL = '13520')
            EXEC sp_executesql N'INSERT INTO v2.COMMUNE (R_COMMUNE_ID_COMMN, R_COMMUNE_COMMUNE, R_COMMUNE_CODE_POSTAL, R_COMMUNE_CODE_INSEE,
                R_COMMUNE_CODE_GREFFE, R_COMMUNE_CODE_PERIME) SELECT ISNULL(MAX(R_COMMUNE_ID_COMMN), 0) + 1, ''PARADOU'', ''13520'', ''13068'',
                @g, 0 FROM v2.COMMUNE', N'@g varchar(4)', '{greffe}';
        DECLARE @dossier int, @adresse int;
        DECLARE sieges CURSOR LOCAL FAST_FORWARD FOR
            SELECT DISTINCT s.Id FROM v2.COMMANDE_WEB AS w JOIN rec.DossierRcs AS s ON s.Siren = w.CMDWB_SIREN
            WHERE w.CMDWB_FAMILLE = 5 AND w.CMDWB_CODE_GREFFE = '{greffe}'
              AND NOT EXISTS (SELECT 1 FROM v2.ETABLISSEMENT AS e JOIN rec.Adresse AS a ON a.Id = e.ETBLS_ID_ADRBS
                              WHERE e.ETBLS_ID_DSRCS = s.Id AND e.ETBLS_SUPPRIME = 0 AND a.EstInconnue = 0);
        OPEN sieges;
        FETCH NEXT FROM sieges INTO @dossier;
        WHILE @@FETCH_STATUS = 0
        BEGIN
            INSERT INTO rec.Adresse (NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays, EtatInfo)
            VALUES ('3', 'PL', 'DE LA SONDE', '13520', 'PARADOU', 'FRA', 'C');
            SET @adresse = CAST(SCOPE_IDENTITY() AS int);
            EXEC sp_executesql N'INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_ID_NINSC, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME)
                SELECT ISNULL(MAX(ETBLS_ID_ETBLS), 0) + 1, @a, @d, NULL, ''SPM'', 0 FROM v2.ETABLISSEMENT', N'@a int, @d int', @adresse, @dossier;
            FETCH NEXT FROM sieges INTO @dossier;
        END
        CLOSE sieges;
        DEALLOCATE sieges;
        """;

    /// <summary>L'état d'endettement 4900001 : ses types lus du flux, pré-cochés dans leurs cases, et le type sans case dit.</summary>
    private static Task<string?> TypesAsync((string Session, VueCommandesWeb Vue) choisie)
    {
        string[] attendues = ["PN/NJ/FA/PNAG", "PV", "NP", "Z", "D"];
        var types = choisie.Vue.Panneau?.Types;
        var cochees = types?.Items.Where(i => !i.Regroupement && i.Coche).Select(i => i.Code).ToArray() ?? [];
        return Task.FromResult(types is null || !attendues.All(cochees.Contains) || cochees.Length != attendues.Length
                               || types.NonReconnus != "Types reçus sans case correspondante : Privilège de l'ANAEM"
            ? $"types du flux mal lus par le pont : cases cochées « {string.Join(", ", cochees)} » (attendu {string.Join(", ", attendues)}), "
              + $"sans case « {types?.NonReconnus} »"
            : null);
    }

    /// <summary>
    /// Valide la commande <paramref name="id"/> par le pont (choisir, retenir le dossier trouvé en base, <paramref name="choisir"/> pour
    /// le choix de l'agent, Decider « Valider »), contrôle EN SQL la lettre et <paramref name="maquette"/> posées dans la file des éditions
    /// sur la demande de la validation, puis RELIT par le pont dans une session neuve : « Validée », rattachée au dossier, ses documents.
    /// </summary>
    private static async Task<PreuveSonde> ValiderAsync(ContexteSonde c, int id, string maquette,
                                                        Func<(string Session, VueCommandesWeb Vue), Task<string?>> choisir)
    {
        static JsonElement V(object? v) => JsonSerializer.SerializeToElement(v);
        var vue = await EcranCommandesWeb.OuvrirAsync(c.Client, c.Greffe);
        try
        {
            if (vue.Mode != "serveur" || vue.Lignes.All(l => l.Id != id))
                return new(false, false, $"La commande {id} n'est pas lue « à traiter » par le pont ({vue.Mode} « {vue.Provenance} »)");
            var choisie = await EcranCommandesWeb.AgirAsync(c.Client, c.Greffe, vue.Session, "Choisir", V(id));
            if (choisie.Panneau?.Rapprochement is not { } rapprochement
                || rapprochement.Entites.FirstOrDefault(e => e.SirenConcorde == true && !e.Radie) is not { } dossier)
                return new(false, false, $"Rapprochement de {id} par le pont : aucun dossier au SIREN reçu lu en base "
                                       + $"(« {choisie.Panneau?.Rapprochement?.Message} », {choisie.Panneau?.Rapprochement?.Entites.Length ?? 0} dossier(s))");
            if (await choisir((vue.Session, choisie)) is { } refusChoix) return new(false, false, $"Commande {id} : {refusChoix}");
            if (id == IdEtat)
            {
                // Le choix de l'agent : Z décoché, 2 exemplaires -- l'édition suit ce choix, pas le flux seul.
                await EcranCommandesWeb.AgirAsync(c.Client, c.Greffe, vue.Session, "CocherType", V(new { code = "Z", coche = false }));
                await EcranCommandesWeb.AgirAsync(c.Client, c.Greffe, vue.Session, "Compteur", V(new { cible = "QuantiteInscriptions", sens = "plus" }));
            }
            await EcranCommandesWeb.AgirAsync(c.Client, c.Greffe, vue.Session, "Retenir", V(dossier.Cle));
            var apres = await EcranCommandesWeb.AgirAsync(c.Client, c.Greffe, vue.Session, "Decider", V("Valider"));
            if (apres.Message is not { Severite: "succes" } m || !m.Texte.Contains("document(s) dans la file des éditions", StringComparison.Ordinal))
                return new(false, false, $"Valider {id} sur le dossier {dossier.Gestion} : « {apres.Message?.Texte} »"
                                       + (apres.Panneau?.Decision?.Reserve is { Length: > 0 } reserve ? $", réserve du contrôle de délivrance « {reserve} »" : "")
                                       + " (attendu : fait, documents dans la file des éditions)");

            // Le contrôle SQL des éditions posées : la lettre d'accompagnement et le document, en phase C, sur la demande de la validation.
            var editions = await c.Valeur($"""
                SELECT CONCAT(SUM(CASE WHEN e.DMNED_CODE_MAQUETTE = 'EFORMA1_3_IMP' THEN 1 ELSE 0 END), '|',
                              SUM(CASE WHEN e.DMNED_CODE_MAQUETTE = '{maquette}' THEN 1 ELSE 0 END), '|',
                              SUM(CASE WHEN e.DMNED_PHASE_TRAITEMENT = 'C' THEN 1 ELSE 0 END), '|', COUNT(*))
                FROM v2.DEMANDE_EDITION AS e JOIN v2.COMMANDE_WEB AS w ON w.CMDWB_ID_DMND = e.DMNED_ID_DMND
                WHERE w.CMDWB_ID_CMDWB = {id}
                """);
            if (editions != "1|1|2|2")
                return new(true, false, $"Valider {id} fait, mais la file des éditions de sa demande porte « {editions} » (attendu 1|1|2|2 : lettre, {maquette}, phase C)");

            // Relue dans une session NEUVE : les commandes viennent de la base, pas de la memoire de la premiere.
            var relue = await EcranCommandesWeb.OuvrirAsync(c.Client, c.Greffe);
            try
            {
                await EcranCommandesWeb.AgirAsync(c.Client, c.Greffe, relue.Session, "ChoisirOnglet", V("Validee"));
                var panneau = (await EcranCommandesWeb.AgirAsync(c.Client, c.Greffe, relue.Session, "Choisir", V(id))).Panneau;
                var attendu = $"Rattachée au dossier {dossier.Gestion} · demande n° ";
                return panneau is { Etat.Libelle: var etat, Traitee: { Rejetee: false, Rattachement: { } rattachement, FileEditions: true, Envoyes: { Length: 2 } envoyes } }
                       && rattachement.StartsWith(attendu, StringComparison.Ordinal) && relue.Lignes.All(l => l.Id != id)
                    ? new(true, true, $"Valider {id} fait (« {m.Texte[..m.Texte.IndexOf(')', StringComparison.Ordinal)]}) »), file des éditions en base {editions}, "
                                    + $"relu par le pont : « {etat} », « {rattachement} », documents « {string.Join(" ; ", envoyes.Select(e => e.Document))} »")
                    : new(true, false, $"Valider {id} rendu fait, mais relu : panneau {(panneau is null ? "absent" : $"état « {panneau.Etat?.Libelle} », rattachement « {panneau.Traitee?.Rattachement} », {panneau.Traitee?.Envoyes.Length ?? 0} document(s)")}");
            }
            finally { EcranCommandesWeb.Fermer(relue.Session); }
        }
        finally { EcranCommandesWeb.Fermer(vue.Session); }
    }
}
