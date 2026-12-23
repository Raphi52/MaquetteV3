-- « Ordonnances à signer » (LecteurOrdonnancesASigner, EcrivainOrdonnancesASigner), lot 10 du plan « RIG v3 100 % fonctionnel »
-- (plan-676a4b19). Identifiants 2 000 1xx, roles 2026OS201xx. Une decision par case de la recherche de RIG v2 (OPE_LISTE_ORDONNANCES.cs)
-- et son jumeau ecarte ; ce qui est retenu ou ecarte, et pourquoi : PROC_ORDOSIGN.attendu. Types de RIG_DEV (lu le 27/11/2026).
IF OBJECT_ID(N'v2.INSTANCE') IS NULL
    CREATE TABLE v2.INSTANCE (INSTN_ID_INSTN int NOT NULL PRIMARY KEY, INSTN_NUM_ROLE varchar(11) NULL, INSTN_NOM_COURANT varchar(250) NULL);
IF COL_LENGTH('v2.INSTANCE', 'INSTN_TYPE_INSTANCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_TYPE_INSTANCE varchar(2) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_CODE_AFFAIRE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_CODE_AFFAIRE varchar(10) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_ENROLEMENT') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_ENROLEMENT datetime NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_SAISINE_GREFFE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_SAISINE_GREFFE datetime NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_PRCLL') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_PRCLL int NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_PREVE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_PREVE int NULL;
IF OBJECT_ID(N'v2.DECISION_JUDICIAIRE') IS NULL
    CREATE TABLE v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC int NOT NULL PRIMARY KEY, DCJDC_ID_INSTN int NOT NULL, DCJDC_NUM_ORDRE smallint NOT NULL,
        DCJDC_DATE_PREVUE datetime NULL, DCJDC_DATE datetime NULL, DCJDC_TYPE_DECISION varchar(10) NULL);
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_NUM_REPERTOIRE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_NUM_REPERTOIRE varchar(10) NULL;
IF OBJECT_ID(N'v2.TYPE_DECISION') IS NULL
    CREATE TABLE v2.TYPE_DECISION (R_TYPEDECISI_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_TYPEDECISI_LIBELLE_ECRAN varchar(100) NOT NULL);
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_NUM_REPERTOIRE') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_NUM_REPERTOIRE varchar(6) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_EN_COURS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_EN_COURS bit NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM_UTILISATEUR') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM_UTILISATEUR varchar(255) NULL;
IF OBJECT_ID(N'v2.DOSSIER_DEMANDE') IS NULL
    CREATE TABLE v2.DOSSIER_DEMANDE (DSSDM_ID_DSSDM int NOT NULL PRIMARY KEY, DSSDM_ID_DMND int NOT NULL,
        DSSDM_CODE_SEQUENCEUR varchar(20) NOT NULL, DSSDM_VALEUR_SEQUENCEUR varchar(100) NULL);
IF OBJECT_ID(N'v2.ETAT_DEMANDE') IS NULL
    CREATE TABLE v2.ETAT_DEMANDE (R_ETATDEMAND_VALEUR varchar(1) NOT NULL PRIMARY KEY, R_ETATDEMAND_LIBELLE_ECRAN varchar(35) NOT NULL);
-- Les natures de diligence et leurs codes affaire (NATURE_DILIGENCE_PARAM, CritereMetier CodeAffaire) : SDCA, SDBE, et une du groupe
-- JugeCommis. NATURE_DILIGENCE vient de PROC_MDIL.sql (joue avant) ; le groupe s'ajoute ici.
-- Le type du parametre (CritereMetier...), que PROC_DCA_RELANCE.sql (qui cree la table) ne pose pas : NVARCHAR(32) de RIG_DEV.
-- (sp_executesql : les colonnes ajoutees ci-dessus ne sont connues qu'apres la compilation de ce lot.)
EXEC sp_executesql N'
-- Le groupe a sa gestion (cle etrangere obligatoire du modele neuf, lot 5 du plan-ed72ac5b) : 1 « Injonctions », comme PROC_RNSURVDEMAT.sql.
INSERT INTO rcs.GestionDiligence (Code, Libelle)
SELECT ''INJ'', ''Injonctions'' WHERE NOT EXISTS (SELECT 1 FROM rcs.GestionDiligence WHERE Code = ''INJ'');
INSERT INTO rcs.GroupeDiligence (GestionDiligence, Code, Libelle, Ordre) VALUES (''INJ'', ''JugeCommis'', ''Surveillances Juge Commis'', 2);
INSERT INTO rcs.NatureDiligence (Code) SELECT v.c FROM (VALUES (''SDBE''), (''SDCA'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.NatureDiligence AS x WHERE x.Code = v.c);
INSERT INTO rcs.NatureDiligence (Code, Libelle, GroupeDiligence) VALUES (''SJC20'', ''Surveillance juge commis du banc'', ''JugeCommis'');
SET IDENTITY_INSERT rcs.ReglageDiligence ON; INSERT INTO rcs.ReglageDiligence (Id, Niveau, NatureDiligence, TypeParametre, Nom, Valeur)
SELECT v.i, ''Nature'', v.n, ''CritereMetier'', v.c, v.v FROM (VALUES
    (2000001, ''SDCA'', ''CodeAffaire'', ''POP20''), (2000002, ''SDBE'', ''CodeAffaire'', ''INJRBE20''),
    (2000003, ''SJC20'', ''CodeAffaire'', ''JCOM20''), (2000004, ''SDCA'', ''NatureAffaire'', ''OPIDC'')) AS v (i, n, c, v)
-- RIG_DEV n''a qu''un code affaire par nature (SDCA : POP5, SDBE : INJRBE, processus ISURV) : celui que PROC_DBE_INJ.sql (lot 8, joue
-- avant) pose deja n''est pas double -- les instances ORDO N, O et T prennent plus bas le code reglé, le premier que lit le lecteur.
WHERE NOT EXISTS (SELECT 1 FROM rcs.ReglageDiligence AS x WHERE x.Niveau = ''Nature'' AND x.NatureDiligence = v.n AND x.Nom = v.c
                  AND x.TypeParametre = ''CritereMetier'' AND x.Ordre IS NULL); SET IDENTITY_INSERT rcs.ReglageDiligence OFF;';

-- Les bornes de la recherche (PARAMETRAGE ORDOSIGN_DATE_DEBUT_*, repris dans soc.Reglage) et le code affaire du changement de juge.
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT c, 'Banc EcransGeneresBase lot 10', v FROM (VALUES ('ORDOSIGN_DATE_DEBUT_OP', '01/01/2021'), ('ORDOSIGN_DATE_DEBUT_IP', '12/01/2016'),
    ('ORDOSIGN_DATE_DEBUT_JC', '01/10/2017'), ('ORDOSIGN_DATE_DEBUT_PRV', '22/01/2018'), ('ORDOSIGN_DATE_DEBUT_IDCA', '22/01/2018'),
    ('ORDOSIGN_DATE_DEBUT_IDBE', '01/05/2021'), ('CHJCM_CODE_AFFAIRE', 'OPCHJ20')) AS r (c, v)
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.c);

-- Le type « OP du banc » numerote sa minute dans la serie JGOSX (un compteur par jour, AAQQQCCCCC comme JGOP dans la copie de dev) ;
-- « OPN20 » n'a pas de serie : pas de minute.
EXEC sp_executesql N'
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE) VALUES
    (''OPO20'', ''Ordonnance du banc lot 10'', ''JGOSX''), (''OPN20'', ''Ordonnance sans minute du banc'', NULL);
INSERT INTO num.Compteur (Type, Annee, Jour, Structure, CodageAnnee, TailleChrono, Debut) VALUES (''JGOSX'', 2026, 1, ''AQC'', 2, 5, 1);';
-- Les dates de mission d'un juge de PC (ETRE_JUGE_COMM de RIG_DEV : ETJCM_DATE_DEBUT, ETJCM_DATE_FIN), que la signature d'un changement de
-- juge-commissaire ecrit ; la table vient de PROC_CHM.sql (joue avant), sans elles.
IF OBJECT_ID(N'v2.ETRE_JUGE_COMM') IS NOT NULL AND COL_LENGTH('v2.ETRE_JUGE_COMM', 'ETJCM_DATE_DEBUT') IS NULL ALTER TABLE v2.ETRE_JUGE_COMM ADD ETJCM_DATE_DEBUT datetime NULL;
IF OBJECT_ID(N'v2.ETRE_JUGE_COMM') IS NOT NULL AND COL_LENGTH('v2.ETRE_JUGE_COMM', 'ETJCM_DATE_FIN') IS NULL ALTER TABLE v2.ETRE_JUGE_COMM ADD ETJCM_DATE_FIN datetime NULL;


IF OBJECT_ID(N'v2.PROCEDURE_COLLECTIVE') IS NULL
    CREATE TABLE v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL int NOT NULL PRIMARY KEY, PRCLL_ID_DSRCS int NULL);
IF OBJECT_ID(N'v2.PREVENTION') IS NULL
    CREATE TABLE v2.PREVENTION (PREVE_ID_PREVE int NOT NULL PRIMARY KEY, PREVE_NUM_PRV varchar(10) NULL, PREVE_NOM_AFFAIRE varchar(250) NULL);

-- Les instances : INSTN_ID_PRCLL et INSTN_ID_PREVE ne sont que des marques (aucune PC ni prevention n'est lue). Saisie greffe : 2001001
-- (saisine 01/01/2099, apres le jour) ; les autres, saisies en 2020.
EXEC sp_executesql N'
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_CODE_AFFAIRE, INSTN_DATE_ENROLEMENT,
                         INSTN_DATE_SAISINE_GREFFE, INSTN_ID_PRCLL, INSTN_ID_PREVE) VALUES
    (2000101, ''2026OS20101'', ''ORDO A'', ''RP'', ''OPX20'', ''2025-01-10'', ''2020-01-01'', NULL, NULL),
    (2000102, ''2026OS20102'', ''ORDO B'', ''RP'', ''OPX20'', ''2020-12-31'', ''2020-01-01'', NULL, NULL),
    (2000103, ''2026OS20103'', ''ORDO C'', ''RP'', ''OPX20'', ''2025-01-11'', ''2020-01-01'', NULL, NULL),
    (2000104, ''2026OS20104'', ''ORDO D'', ''RP'', ''OPX20'', ''2025-01-12'', ''2020-01-01'', NULL, NULL),
    (2000105, ''2026OS20105'', ''ORDO E'', ''RP'', ''OPX20'', ''2025-01-13'', ''2020-01-01'', NULL, NULL),
    (2000106, ''2026OS20106'', ''ORDO F'', ''RP'', ''OPX20'', ''2025-01-14'', ''2020-01-01'', 2000601, NULL),
    (2000107, ''2026OS20107'', ''ORDO G'', ''RP'', ''OPCHJ20'', ''2025-01-15'', ''2020-01-01'', 2000601, NULL),
    (2000108, ''2026OS20108'', ''ORDO H'', ''CX'', NULL, ''2019-01-16'', ''2018-01-01'', NULL, 2000801),
    (2000109, ''2026OS20109'', ''ORDO I'', ''CX'', NULL, ''2017-12-31'', ''2017-01-01'', NULL, 2000801),
    (2000111, ''2026OS20111'', ''ORDO K'', ''JC'', ''JCX20'', ''2020-01-18'', ''2020-01-01'', 2000601, NULL),
    (2000112, ''2026OS20112'', ''ORDO L'', ''RC'', ''RCX20'', ''2020-01-19'', ''2020-01-01'', NULL, NULL),
    (2000113, ''2026OS20113'', ''ORDO M'', ''RC'', ''RCX20'', ''2020-01-20'', ''2020-01-01'', NULL, NULL),
    (2000114, ''2026OS20114'', ''ORDO N'', ''RP'', ''POP20'', ''2020-01-21'', ''2020-01-01'', NULL, NULL),
    (2000115, ''2026OS20115'', ''ORDO O'', ''RP'', ''INJRBE20'', ''2021-05-01'', ''2020-01-01'', NULL, NULL),
    (2000116, ''2026OS20116'', ''ORDO P'', ''CX'', ''JCOM20'', ''2022-01-22'', ''2020-01-01'', NULL, NULL),
    (2000117, ''2026OS20117'', ''ORDO Q'', ''RP'', ''OPX20'', ''2025-01-23'', ''2099-01-01'', NULL, NULL),
    (2000118, ''2026OS20118'', ''ORDO R'', ''RP'', ''OPX20'', ''2025-01-24'', ''2020-01-01'', NULL, NULL),
    (2000119, ''2026OS20119'', ''ORDO S'', ''RP'', NULL, ''2025-01-25'', ''2020-01-01'', NULL, NULL),
    (2000120, ''2026OS20120'', ''ORDO T'', ''RP'', ''INJRBE20'', ''2021-04-30'', ''2020-01-01'', NULL, NULL);
-- Le code affaire SDCA / SDBE reglé dans la base du banc (le 1er CritereMetier CodeAffaire de la nature, celui que le lecteur lit,
-- comme NatureDiligence.GetParametre de RIG v2) : POP20 / INJRBE20 seuls, ou ceux de PROC_DBE_INJ.sql s''il passe avant.
UPDATE v2.INSTANCE SET INSTN_CODE_AFFAIRE = (SELECT TOP (1) p.Valeur FROM rcs.ReglageDiligence AS p
        WHERE p.Niveau = ''Nature'' AND p.NatureDiligence = CASE WHEN INSTN_ID_INSTN = 2000114 THEN ''SDCA'' ELSE ''SDBE'' END AND p.Nom = ''CodeAffaire''
          AND p.TypeParametre = ''CritereMetier'' AND p.Ordre IS NULL ORDER BY p.Id)
WHERE INSTN_ID_INSTN IN (2000114, 2000115, 2000120);';

-- Les decisions, une par instance (prevues dans l'ordre des roles). 2000104 rendue l'an dernier, 2000105 rendue le jour du banc ;
-- 2000118 porte deja la minute 2501000001 (le 10/01/2025), sans date.
EXEC sp_executesql N'
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_NUM_REPERTOIRE)
SELECT INSTN_ID_INSTN, INSTN_ID_INSTN, 1, DATEADD(day, INSTN_ID_INSTN - 2000100, @aujourdhui),
       CASE INSTN_ID_INSTN WHEN 2000104 THEN DATEADD(year, -1, @aujourdhui) WHEN 2000105 THEN @aujourdhui END,
       CASE WHEN INSTN_ID_INSTN IN (2000101, 2000106, 2000118) THEN ''OPO20'' ELSE ''OPN20'' END,
       CASE INSTN_ID_INSTN WHEN 2000118 THEN ''2501000001'' END
FROM v2.INSTANCE WHERE INSTN_ID_INSTN BETWEEN 2000101 AND 2000120;', N'@aujourdhui datetime', @aujourdhui;

-- 2000113 a une relance RCS (« on exclu toutes les instances liées à une relance », :787) ; 2000103 est verrouillee par une demande en
-- cours de RIG v2 (DOSSIER_DEMANDE 2J).
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, NatureDiligence) VALUES (2000113, ''SJC20''); SET IDENTITY_INSERT rcs.Diligence OFF;   -- une relance a toujours sa diligence
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, IdInstance, TypeRelance) VALUES (2000113, 2000113, 1, ''2020-02-01'', 2000113, ''S''); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_EN_COURS, DMND_NOM_UTILISATEUR)
VALUES (2000103, ''26000200103'', ''W'', ''MJUD'', ''2026-01-05'', 1, ''BANC LOT10'');
INSERT INTO v2.DOSSIER_DEMANDE (DSSDM_ID_DSSDM, DSSDM_ID_DMND, DSSDM_CODE_SEQUENCEUR, DSSDM_VALEUR_SEQUENCEUR) VALUES (2000103, 2000103, ''2J'', ''2000103'');';

-- CE QUE LA SIGNATURE ECRIT (lot 10, apres la reception du chef ; OPE_LISTE_ORDONNANCES._DoGenererLignesEditionStandard, :2581-2960, et
-- _DoSauver, :3311-3402). Le type d'une decision porte son evenement de procedure (R_TYPEDECISI_CODE_EVE_PRO) et sa mesure liee
-- (R_TYPEDECISI_TYPE_MESURE_LIE) ; l'evenement porte ses maquettes d'edition (CEP_EDITION) et l'evenement de la PC (CODE_EVE_PRO_PC).
-- Colonnes aux types de RIG_DEV (lu le 27/11/2026), s'il manque ; EVENEMENT_PROCEDURE, CODE_EVE_PRO, CEP_EDITION, PARAMETRE_EDITION,
-- DESTINATAIRE_INSTITUTIONNEL et leurs colonnes viennent de PROC_GCONV.sql et PROC_MESIN.sql (joues avant) et de PROC_RETAUD.sql (les
-- delais du code futur, joue apres, avant les gestes).
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_CODE_EVE_PRO') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_CODE_EVE_PRO varchar(10) NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_TYPE_MESURE_LIE') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_TYPE_MESURE_LIE varchar(5) NULL;
IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_CODE_EVE_PRO_PC') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_CODE_EVE_PRO_PC varchar(10) NULL;
IF COL_LENGTH('v2.MESURE', 'MSINS_NUM_ORDRE') IS NULL ALTER TABLE v2.MESURE ADD MSINS_NUM_ORDRE smallint NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_DMND_MERE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_DMND_MERE int NULL;
-- La tarification (definition de PROC_RETAUD.sql, joue apres), plus le numero de facture que la signature lit (ListeArticlesTarifes :
-- ARTUT_NUMERO_FACTURE vide, Facture\Affaire.cs:99-109), s'il manque.
IF OBJECT_ID(N'v2.ARTICLE_UTILISE') IS NULL
    CREATE TABLE v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT int NOT NULL PRIMARY KEY, ARTUT_ID_AFFRE int NULL, ARTUT_MONTANT_TTC money NOT NULL,
        ARTUT_ID_INSTN int NULL, ARTUT_ID_CLIEN int NULL, ARTUT_CODE_ARTICLE varchar(32) NULL, ARTUT_PRIX_UHT money NULL,
        ARTUT_QUANTITE smallint NULL, ARTUT_MONTANT_INPI money NULL, ARTUT_MONTANT_BODACC money NULL, ARTUT_MONTANT_AUTRE money NULL,
        ARTUT_DATE_CREATION datetime NULL);
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUMERO_FACTURE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUMERO_FACTURE varchar(25) NULL;
-- Les factures (definition de PROC_RECHERCHE_GED.sql) et les pieces numerisees (definition de PROC_SDEMATJUD.sql), joues apres : s'il manque.
IF OBJECT_ID(N'v2.FACTURE') IS NULL
    CREATE TABLE v2.FACTURE (FACTU_NUMERO_FACTURE varchar(25) NOT NULL PRIMARY KEY, FACTU_NUM_DEMANDE varchar(32) NOT NULL);
IF OBJECT_ID(N'v2.VIDIGED_INDEX') IS NULL
    CREATE TABLE v2.VIDIGED_INDEX (VGIDX_ID_VGIDX int NOT NULL PRIMARY KEY, VGIDX_ID_ENTITE int NULL, VGIDX_TYPE_ENTITE varchar(50) NULL,
        VGIDX_ID_DCJDC int NULL, VGIDX_ID_PBLCT int NULL, VGIDX_NATURE_DOC varchar(50) NULL, VGIDX_DATE_RECEPTION datetime NULL);
-- Les types et leurs evenements :
--   OPO20 (2000101, 2000118) : l'evenement OSEVE20, dont la maquette OS20NOTIF va au document interne (« DI » : lettre simple), et
--     une expertise liee EXP20 ;
--   OPP20 (2000106, avec PC) : l'evenement OSPC20, qui porte l'evenement OSPCX20 de la PC -- refuse ; jumeau : OPO20 (sans evenement de PC) ;
--   OPL20 (2000114) : l'evenement OSLR20, dont la maquette OS20LR va au demandeur par LRAR (« D,LRAR ») et OS20NOTIF aux parties et au
--     coffre d'un destinataire institutionnel (fin de ce jeu : le calcul unique du lot 20).
-- OPP20 et OPL20 gardent le libelle de leur ancien type : la liste (PROC_ORDOSIGN.attendu) ne change pas.
EXEC sp_executesql N'
UPDATE v2.TYPE_DECISION SET R_TYPEDECISI_CODE_EVE_PRO = ''OSEVE20'', R_TYPEDECISI_TYPE_MESURE_LIE = ''EXP20'' WHERE R_TYPEDECISI_VALEUR = ''OPO20'';
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_CODE_EVE_PRO) VALUES
    (''OPP20'', ''Ordonnance du banc lot 10'', ''JGOSX'', ''OSPC20''), (''OPL20'', ''Ordonnance sans minute du banc'', NULL, ''OSLR20'');
UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_TYPE_DECISION = ''OPP20'' WHERE DCJDC_ID_DCJDC = 2000106;
UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_TYPE_DECISION = ''OPL20'' WHERE DCJDC_ID_DCJDC = 2000114;
INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES,
                             R_CODEEVEPRO_CODE_EVE_PRO_PC) VALUES
    (''OSEVE20'', ''Ordonnance rendue du banc'', ''S'', 0, NULL), (''OSPC20'', ''Ordonnance rendue (PC) du banc'', ''S'', 0, ''OSPCX20''),
    (''OSPCX20'', ''Ordonnance rendue, la PC'', ''S'', 0, NULL), (''OSLR20'', ''Ordonnance notifiée du banc'', ''S'', 0, NULL);
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI) VALUES
    (2000101, ''OSEVE20'', ''I'', ''OS20NOTIF'', ''DI''), (2000102, ''OSLR20'', ''I'', ''OS20LR'', ''D,LRAR'');
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_CODE_DOCUMENT, PRMED_IMPRESSION) VALUES
    (''OS20NOTIF'', ''NOTIFICATION ORDONNANCE 20'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="OS20N" CODE_PROCESSUS="EDIT_EPI" IMPRESSION="1" LIBELLE_DOCUMENT="Notification de l''''ordonnance du banc 10" NOMBRE_EXEMPLAIRES="1" TYPE_GENERATION="FUSION_RIG" />'', 1, 0, ''NOTIF'', 1),
    (''OS20LR'', ''LETTRE DEMANDEUR 20'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="Lettre au demandeur du banc 10" />'', 1, 0, NULL, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''JMEXP'' AND Annee = YEAR(@aujourdhui))
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JMEXP'', YEAR(@aujourdhui), ''ALC'', 4, ''X'', 5, 1);', N'@aujourdhui datetime', @aujourdhui;
-- La facture : l'affaire 2000115 de l'injonction RBE 2000115 a une demande facturee (FACTU_NUM_DEMANDE) et un article tarife non
-- facture (OS20TARIF) -- RIG v2 en creerait la facture (Facture.CreateFactureFromTarification, :2747-2763) et y reporterait les
-- encaissements en attente de l'affaire, ce que la V3 ne sait pas (lot 22) : refuse (lot 20, 3e passage) ; jumeau : 2000144 en fin de
-- jeu, dont la facture est une reedition. La piece numerisee : l'ordonnance 2000111 (JC) a son document VIDIGED SANS GUID VidiGED -- la
-- reference GED est un uniqueidentifier : refuse ; jumeaux : 2000144 et 2000148 en fin de jeu, avec leur GUID.
EXEC sp_executesql N'
UPDATE v2.INSTANCE SET INSTN_ID_AFFRE = 2000115 WHERE INSTN_ID_INSTN = 2000115;
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_EN_COURS, DMND_ID_AFFRE)
VALUES (2000115, ''D2620011500'', ''V'', ''FACT20'', ''2026-01-05'', 0, 2000115);
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE) VALUES (''F2620011500'', ''D2620011500'');
INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_ID_AFFRE, ARTUT_MONTANT_TTC, ARTUT_ID_CLIEN, ARTUT_CODE_ARTICLE) VALUES (2000115, 2000115, 10, 2000115, ''OS20TARIF'');
INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_ID_DCJDC, VGIDX_NATURE_DOC) VALUES (2000111, 2000111, ''ORDONNANCE'');';

-- LES CONTROLES DE LA CASE « Décision rendue » (lot 10 du plan-0b5d53ce, 03/12/2026 ; _CocherDecision, OPE_LISTE_ORDONNANCES.cs:1590-1665).
-- Quatre OP de plus, prevues apres les autres (J+21 a J+24) :
--   2000121 et 2000122 : code affaire OPD20, dont le parametrage OP RCS depose un DPR (CODE_AFFAIRE.R_CODEAFFAIR_CODE_EVE_RCS ->
--     CODE_EVENEMENT_RCS.R_CODEEVENEM_PARAMETRE_OP_RCS -> PARAMETRAGE_OP_RCS), decision d'un type accepte : 2000121 sans chef PROAG
--     (refus), 2000122 avec un chef PROAG sans sa 2e date (refus) ;
--   2000123 : le meme, son chef PROAG complet (jumeau des deux refus PROAG), mais l'evenement de son type est « avec dépôt » (refus de
--     _verifierEvePro ; jumeau : 2000101, OSEVE20 sans depot) ;
--   2000124 : OP ordinaire (OPX20, type sans evenement), 2 copies facturees aux intervenants pour 1 intervenant avec copie (refus du
--     bouton rouge ; jumeau : 2000108, sans copie facturee). Ses intervenants n'ont qu'un nom (PRT_NOM) : hors de la liste des parties
--     (LecteurPartiesInstance : PRT_DESIGNATION renseignee).
-- Colonnes aux types de RIG_DEV (CODE_EVENEMENT_RCS.sql, PARAMETRAGE_OP_RCS.sql, CHEF_DEMANDE.sql, DECISION_JUDICIAIRE.sql), s'il manque.
IF OBJECT_ID(N'v2.PARAMETRAGE_OP_RCS') IS NULL
    CREATE TABLE v2.PARAMETRAGE_OP_RCS (R_PARAMOPRCS_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_PARAMOPRCS_LIBELLE_ECRAN varchar(100) NULL,
        R_PARAMOPRCS_CODE_PROC_DEPOT_RCS varchar(10) NULL);
IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_CODE_EVE_RCS') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_CODE_EVE_RCS varchar(5) NULL;
IF OBJECT_ID(N'v2.CHEF_DEMANDE') IS NULL
    CREATE TABLE v2.CHEF_DEMANDE (CHFDM_ID_CHFDM int NOT NULL PRIMARY KEY, CHFDM_ID_INSTN int NOT NULL);
IF COL_LENGTH('v2.CHEF_DEMANDE', 'CHFDM_NUM_ORDRE') IS NULL ALTER TABLE v2.CHEF_DEMANDE ADD CHFDM_NUM_ORDRE smallint NULL;
IF COL_LENGTH('v2.CHEF_DEMANDE', 'CHFDM_CODE_CHEF') IS NULL ALTER TABLE v2.CHEF_DEMANDE ADD CHFDM_CODE_CHEF varchar(10) NULL;
IF COL_LENGTH('v2.CHEF_DEMANDE', 'CHFDM_DATE_1') IS NULL ALTER TABLE v2.CHEF_DEMANDE ADD CHFDM_DATE_1 datetime NULL;
IF COL_LENGTH('v2.CHEF_DEMANDE', 'CHFDM_DATE_2') IS NULL ALTER TABLE v2.CHEF_DEMANDE ADD CHFDM_DATE_2 datetime NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_ACCEPTE') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_ACCEPTE bit NULL;
IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_AVEC_DEPOT') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_AVEC_DEPOT bit NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_NB_COPIE_FACT_INTERV') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_NB_COPIE_FACT_INTERV smallint NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_COPIE_DECISION') IS NULL ALTER TABLE v2.PARTIE ADD PRT_COPIE_DECISION bit NULL;
EXEC sp_executesql N'
INSERT INTO v2.PARAMETRAGE_OP_RCS (R_PARAMOPRCS_VALEUR, R_PARAMOPRCS_LIBELLE_ECRAN, R_PARAMOPRCS_CODE_PROC_DEPOT_RCS) VALUES (''OPD20'', ''Prorogation du banc'', ''DPR'');
INSERT INTO rcs.TypeEvenementRegistre (Code, ParametreOperation) VALUES (''OSDP2'', ''OPD20'');
INSERT INTO v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_INSTANCE, R_CODEAFFAIR_CODE_EVE_RCS)
VALUES (''OPD20'', ''Prorogation d''''AG du banc lot 10'', ''RP'', ''OSDP2'');
INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_AVEC_DEPOT) VALUES (''OSDEP20'', ''Ordonnance avec dépôt du banc'', 1);
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_CODE_EVE_PRO, R_TYPEDECISI_ACCEPTE)
VALUES (''OPA20'', ''Ordonnance acceptée du banc'', NULL, ''OSDEP20'', 1);
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_CODE_AFFAIRE, INSTN_DATE_ENROLEMENT,
                         INSTN_DATE_SAISINE_GREFFE, INSTN_ID_PRCLL, INSTN_ID_PREVE) VALUES
    (2000121, ''2026OS20121'', ''ORDO U'', ''RP'', ''OPD20'', ''2025-01-26'', ''2020-01-01'', NULL, NULL),
    (2000122, ''2026OS20122'', ''ORDO V'', ''RP'', ''OPD20'', ''2025-01-27'', ''2020-01-01'', NULL, NULL),
    (2000123, ''2026OS20123'', ''ORDO W'', ''RP'', ''OPD20'', ''2025-01-28'', ''2020-01-01'', NULL, NULL),
    (2000124, ''2026OS20124'', ''ORDO X'', ''RP'', ''OPX20'', ''2025-01-29'', ''2020-01-01'', NULL, NULL);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_NB_COPIE_FACT_INTERV)
SELECT INSTN_ID_INSTN, INSTN_ID_INSTN, 1, DATEADD(day, INSTN_ID_INSTN - 2000100, @aujourdhui), NULL,
       CASE WHEN INSTN_ID_INSTN = 2000124 THEN ''OPN20'' ELSE ''OPA20'' END, CASE WHEN INSTN_ID_INSTN = 2000124 THEN 2 END
FROM v2.INSTANCE WHERE INSTN_ID_INSTN BETWEEN 2000121 AND 2000124;
INSERT INTO v2.CHEF_DEMANDE (CHFDM_ID_CHFDM, CHFDM_ID_INSTN, CHFDM_NUM_ORDRE, CHFDM_CODE_CHEF, CHFDM_DATE_1, CHFDM_DATE_2) VALUES
    (2000122, 2000122, 1, ''PROAG'', ''2025-12-31'', NULL), (2000123, 2000123, 1, ''PROAG'', ''2025-12-31'', ''2026-06-30'');
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_NOM, PRT_QUALIF_PARTIE, PRT_COPIE_DECISION) VALUES
    (2000124, 2000124, 1, '''', ''INTERVENANT X DU BANC'', ''IV'', 1), (2000125, 2000124, 2, '''', ''INTERVENANT SANS COPIE'', ''IV'', 0);',
N'@aujourdhui datetime', @aujourdhui;

-- LE DEPOT RCS INDUIT (lot 10 du plan-0b5d53ce, 03/12/2026 ; Instance.CreerDepotInduitOPE, Instance.cs:5008-5130). 2000125 : OP du code
-- affaire OPD20 (parametrage OP RCS « DPR », evenement RCS OSDP2), prevue a J+25, d'un type accepte SANS evenement de procedure
-- (OPA21 : aucune edition d'ordonnance), son chef PROAG complet (exercice clos le 31/12/2025, AGO au 30/06/2026), son demandeur (partie
-- 2000126, un nom seul : hors de la liste des parties) porte le dossier RCS 2000125 (B1, SARL DU BANC ORDOSIGN). Comme le DPR de RIG_DEV
-- D2607800751 (OPRAG -> TASS -> DPR, piece ORDP, depot P2026/000012 de la serie RA4) : la serie RA4 (lettre P, separateur /), la piece
-- par defaut ORDP de l'evenement, le certificat de depot (LOT1_CDAS_1_IMP, aux valeurs de RIG_DEV) et le Kbis (LOT1_KBISXML_1_PDF, pose
-- par PROC_GCONV.sql). Les tables, aux types de RIG_DEV, si elles manquent.
IF OBJECT_ID(N'v2.ABREGE_PIECE_DEFAUT') IS NULL
    CREATE TABLE v2.ABREGE_PIECE_DEFAUT (R_ABREGEPIEC_VALEUR varchar(5) NOT NULL, R_ABREGEPIEC_CODE_ABREGE_PIECE varchar(16) NOT NULL,
        R_ABREGEPIEC_NO_ORDRE smallint NULL, R_ABREGEPIEC_FORME_JURIDIQUE varchar(10) NULL);
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_DSRCS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_DSRCS int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_NUMERO_SOURCE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_NUMERO_SOURCE varchar(40) NULL;
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('PM')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (2000125, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, Patronyme, Prenom) VALUES
    (2000125, 2000125, NULL, 'PM', N'SARL DU BANC ORDOSIGN', NULL, NULL);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (2000125, 2000125, 'B1', '2005B20125', NULL, '20050101', 'C', 0, '20050101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RA1'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES (''RA1'', 2026, ''AC'', 4, 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RA4'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut) VALUES (''RA4'', 2026, ''LASC'', 4, ''P'', ''/'', 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''DMD'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''DMD'', 2026, ''LAQC'', 2, ''D'', 5, 1);
INSERT INTO v2.ABREGE_PIECE_DEFAUT (R_ABREGEPIEC_VALEUR, R_ABREGEPIEC_CODE_ABREGE_PIECE, R_ABREGEPIEC_NO_ORDRE, R_ABREGEPIEC_FORME_JURIDIQUE)
VALUES (''OSDP2'', ''ORDP'', 1, NULL);
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''LOT1_CDAS_1_IMP'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_TYPE_GENERATION, PRMED_CODE_MAQUETTE,
        PRMED_CODE_PROCESSUS, PRMED_IMPRESSION, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_RECTO_VERSO, PRMED_TYPE_PAPIER, PRMED_CODE_ENTITE_SOURCE,
        PRMED_NATURE_EDITION)
    VALUES (''LOT1_CDAS_1_IMP'', ''certificat de dépôt pour impression en mode LOT2'', ''Certificat de dépôt'', ''RIG_LOT_UN'', ''CDAS_1_IMP'', ''CDAS'',
            1, 0, 0, NULL, NULL, NULL);
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_CODE_EVE_PRO, R_TYPEDECISI_ACCEPTE)
VALUES (''OPA21'', ''Ordonnance de prorogation du banc'', NULL, NULL, 1);
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_CODE_AFFAIRE, INSTN_DATE_ENROLEMENT,
                         INSTN_DATE_SAISINE_GREFFE, INSTN_ID_PRCLL, INSTN_ID_PREVE) VALUES
    (2000125, ''2026OS20125'', ''ORDO Y'', ''RP'', ''OPD20'', ''2025-01-30'', ''2020-01-01'', NULL, NULL);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION)
VALUES (2000125, 2000125, 1, DATEADD(day, 25, @aujourdhui), NULL, ''OPA21'');
INSERT INTO v2.CHEF_DEMANDE (CHFDM_ID_CHFDM, CHFDM_ID_INSTN, CHFDM_NUM_ORDRE, CHFDM_CODE_CHEF, CHFDM_DATE_1, CHFDM_DATE_2) VALUES
    (2000125, 2000125, 1, ''PROAG'', ''2025-12-31'', ''2026-06-30'');
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_NOM, PRT_QUALIF_PARTIE, PRT_ID_DSRCS, PRT_NUMERO_SOURCE) VALUES
    (2000126, 2000125, 1, ''PM'', ''SARL DU BANC ORDOSIGN'', ''D'', 2000125, ''ORDO-BANC-2000126'');',
N'@aujourdhui datetime', @aujourdhui;

-- LA COLONNE LRAR (lot 10 du plan-0b5d53ce ; OPE_LISTE_ORDONNANCES.cs:1608-1611, :2692-2696). 2000127 : OP de l'affaire IPCAD (une des
-- trois dont la cellule LRAR se coche), prevue a J+27, d'un type dont l'evenement OSLRA21 a son evenement LR (OSLRA21LR,
-- CODE_EVE_PRO.GetLREvePro : le code + « LR ») ; seul OSLRA21LR a une maquette (OS20NOTIF au document interne). Cochee, la signature
-- ecrit OSLRA21LR et son edition ; refus jumeau : 2000123 (OPD20, la colonne ne s'y coche pas).
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = ''IPCAD'')
    INSERT INTO v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_INSTANCE) VALUES (''IPCAD'', ''Caducité d''''injonction du banc'', ''RP'');
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_CODE_EVE_PRO) VALUES
    (''OPL21'', ''Ordonnance de caducité du banc'', NULL, ''OSLRA21'');
INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES,
                             R_CODEEVEPRO_CODE_EVE_PRO_PC) VALUES
    (''OSLRA21'', ''Caducité rendue du banc'', ''S'', 0, NULL), (''OSLRA21LR'', ''Caducité rendue, notifiée en LRAR'', ''S'', 0, NULL);
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI) VALUES
    (2000127, ''OSLRA21LR'', ''I'', ''OS20NOTIF'', ''DI'');
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_CODE_AFFAIRE, INSTN_DATE_ENROLEMENT,
                         INSTN_DATE_SAISINE_GREFFE, INSTN_ID_PRCLL, INSTN_ID_PREVE) VALUES
    (2000127, ''2026OS20127'', ''ORDO Z'', ''RP'', ''IPCAD'', ''2025-01-31'', ''2020-01-01'', NULL, NULL);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION)
VALUES (2000127, 2000127, 1, DATEADD(day, 27, @aujourdhui), NULL, ''OPL21'');',
N'@aujourdhui datetime', @aujourdhui;

-- LE CHANGEMENT DE JUGE-COMMISSAIRE (3e passage du lot 10 du plan-0b5d53ce, 03/12/2026 ; OPE_LISTE_ORDONNANCES.cs:1767-1810, :2786-2798,
-- :3338-3345). 2000128 : OP du code CHJCM_CODE_AFFAIRE (OPCHJ20), liee a la PC CHM EPSILON (1400105, PROC_CHM.sql -- jeu retire de la
-- V3 le 03/12/2026 mais toujours joue, Jeux/Retires), prevue a J+28, avec son changement en attente JUGEUN (1400501, titulaire de la PC)
-- -> JUGETROIS (1400503), comme celui que PROC_CHJCM de RIG v2 pose. CHM EPSILON a deja un changement en attente (1400751) : la liste de
-- « Changer le juge-commissaire » n'en change pas. Signee par le dernier bloc de PROC_ORDOSIGN.gestes ; jumeau refuse : 2000107, sans
-- changement en attente.
IF OBJECT_ID(N'v2.ETRE_JUGE_COMM_EN_ATTENTE') IS NULL
    CREATE TABLE v2.ETRE_JUGE_COMM_EN_ATTENTE (ETJCMA_ID_ETJCMA int NOT NULL PRIMARY KEY, ETJCMA_ID_DCJDC int NOT NULL, ETJCMA_ID_PRCLL int NOT NULL,
        ETJCMA_ID_JUG_A_REMPLACER int NOT NULL, ETJCMA_ID_JUG_NOUVEAU int NOT NULL, ETJCMA_TYPE_CHANGEMENT_JUGE varchar(16) NOT NULL,
        ETJCMA_DATE_CREATION datetime NOT NULL, ETJCMA_AUTEUR_CREATION varchar(128) NOT NULL, ETJCMA_DATE_ORDOSIGN datetime NULL,
        ETJCMA_AUTEUR_ORDOSIGN varchar(128) NULL);
EXEC sp_executesql N'
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_CODE_AFFAIRE, INSTN_DATE_ENROLEMENT,
                         INSTN_DATE_SAISINE_GREFFE, INSTN_ID_PRCLL, INSTN_ID_PREVE) VALUES
    (2000128, ''2026OS20128'', ''ORDO CHJ'', ''RP'', ''OPCHJ20'', ''2025-02-01'', ''2020-01-01'', 1400105, NULL);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION)
VALUES (2000128, 2000128, 1, DATEADD(day, 28, @aujourdhui), NULL, ''OPN20'');
INSERT INTO v2.ETRE_JUGE_COMM_EN_ATTENTE (ETJCMA_ID_ETJCMA, ETJCMA_ID_DCJDC, ETJCMA_ID_PRCLL, ETJCMA_ID_JUG_A_REMPLACER, ETJCMA_ID_JUG_NOUVEAU,
    ETJCMA_TYPE_CHANGEMENT_JUGE, ETJCMA_DATE_CREATION, ETJCMA_AUTEUR_CREATION, ETJCMA_DATE_ORDOSIGN) VALUES
    (2000128, 2000128, 1400105, 1400501, 1400503, ''JCT'', ''20260301'', ''banc'', NULL);',
N'@aujourdhui datetime', @aujourdhui;

-- LE DEPOT INDUIT DAS (lot 10 du plan-0b5d53ce, 7e passage, 03/12/2026 ; Instance.CreerDepotInduitOPE, Instance.cs:5056-5085 ; RIG_DEV :
-- OPNC* -> DAS). 2000129 : OP du code affaire OPB20 (parametrage OP RCS « DAS », evenement RCS OSDA2 « Nomination de commissaire à la
-- scission » -- l'exemple du journal de RIG v2, Instance.cs:5057), prevue a J+29, du type accepte OPA21 (sans evenement de procedure),
-- son demandeur (partie 2000130) porte le dossier RCS 2000125 du DPR (B1 : depot A, serie RD1 du depot d'actes saisi). L'evenement a sa
-- date d'effet, son objet de depot et son texte « <libelle developpe> du <date> » (EvenementRcs.GetTexteEvenement, EvenementRcs.cs:123-126),
-- la piece ORDP « Ordonnance du Président » (l'exemple de :5079) sa description « <libelle> du <date> » (ActeDepose.GetDescription,
-- ActeDepose.cs:169-172). Jumeau : le DPR 2000125, sans texte ni description (:5058, :5085).
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM rcs.TypeActe WHERE Code = ''ORDP'')
    INSERT INTO rcs.TypeActe (Code, LibelleDeveloppe) VALUES (''ORDP'', N''Ordonnance du Président'');
INSERT INTO v2.PARAMETRAGE_OP_RCS (R_PARAMOPRCS_VALEUR, R_PARAMOPRCS_LIBELLE_ECRAN, R_PARAMOPRCS_CODE_PROC_DEPOT_RCS) VALUES (''OPB20'', ''Scission du banc'', ''DAS'');
INSERT INTO rcs.TypeEvenementRegistre (Code, ParametreOperation, LibelleDeveloppe, LibelleEdition, CodeInpi)
VALUES (''OSDA2'', ''OPB20'', N''Nomination de commissaire à la scission'', ''1'', ''1'');
INSERT INTO v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_INSTANCE, R_CODEAFFAIR_CODE_EVE_RCS)
VALUES (''OPB20'', ''Commissaire à la scission du banc lot 10'', ''RP'', ''OSDA2'');
INSERT INTO v2.ABREGE_PIECE_DEFAUT (R_ABREGEPIEC_VALEUR, R_ABREGEPIEC_CODE_ABREGE_PIECE, R_ABREGEPIEC_NO_ORDRE, R_ABREGEPIEC_FORME_JURIDIQUE)
VALUES (''OSDA2'', ''ORDP'', 1, NULL);
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_CODE_AFFAIRE, INSTN_DATE_ENROLEMENT,
                         INSTN_DATE_SAISINE_GREFFE, INSTN_ID_PRCLL, INSTN_ID_PREVE) VALUES
    (2000129, ''2026OS20129'', ''ORDO DAS'', ''RP'', ''OPB20'', ''2025-02-02'', ''2020-01-01'', NULL, NULL);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION)
VALUES (2000129, 2000129, 1, DATEADD(day, 29, @aujourdhui), NULL, ''OPA21'');
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_NOM, PRT_QUALIF_PARTIE, PRT_ID_DSRCS, PRT_NUMERO_SOURCE) VALUES
    (2000130, 2000129, 1, ''PM'', ''SARL DU BANC ORDOSIGN'', ''D'', 2000125, ''ORDO-BANC-2000130'');',
N'@aujourdhui datetime', @aujourdhui;

-- LE CALCUL UNIQUE DES EDITIONS (lot 20 du plan-0b5d53ce, 04/12/2026 ; EditionsEvenementV2, OPE_LISTE_ORDONNANCES.cs:2849-3060). 2000114
-- (OPL20 -> OSLR20) a trois parties : un demandeur (OS20-D1), un defendeur SANS copie de la decision (OS20-F1) et un intervenant avec
-- copie (OS20-I1) ; un destinataire institutionnel de type OS20T au coffre (OS20TC) ; le lot Amitel AMIJUD20, actif. Maquettes de OSLR20 :
-- OS20LR « D,LRAR » (son lot LRAR est Amitel) puis OS20NOTIF « F », « I », « OS20T,CFEC » (son lot LOT est Amitel). Ce que RIG v2 en fait
-- (PROC_ORDOSIGN.gestes, bloc de 2000114) : la LRAR du demandeur et son imprime JLRAR (PROC_SURVIP.sql) au lot Amitel, la notification de
-- l'intervenant, celle du coffre au lot Amitel ; celle du defendeur sans copie est retiree (:2975-2978).
IF COL_LENGTH('v2.PARTIE', 'PRT_DESIGNATION') IS NULL ALTER TABLE v2.PARTIE ADD PRT_DESIGNATION varchar(512) NULL;
IF OBJECT_ID(N'v2.LOT') IS NULL
    CREATE TABLE v2.LOT (LOT_NOM varchar(255) NOT NULL PRIMARY KEY, LOT_NUM_ORDRE tinyint NULL, LOT_ACTIF bit NULL);
EXEC sp_executesql N'
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_NOM, PRT_DESIGNATION, PRT_QUALIF_PARTIE, PRT_NUMERO_SOURCE, PRT_COPIE_DECISION) VALUES
    (2000141, 2000114, 1, ''PM'', ''SARL DEMANDEUR OS20'', ''SARL DEMANDEUR OS20'', ''D'', ''OS20-D1'', NULL),
    (2000142, 2000114, 2, ''PM'', ''SARL DEFENDEUR OS20'', ''SARL DEFENDEUR OS20'', ''F'', ''OS20-F1'', 0),
    (2000143, 2000114, 3, ''PM'', ''INTERVENANT OS20'', ''INTERVENANT OS20'', ''IV'', ''OS20-I1'', 1);
INSERT INTO v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE, DTINS_LIBELLE, DTINS_BLOC_ADRESSE, DTINS_TYPE, DTINS_ADRESSE_MAIL, DTINS_NOM_COFFRE,
    DTINS_DATE_DEMARRAGE_COFFRE, DTINS_ACTIF) VALUES
    (''OS20TC'', ''TRESOR DU BANC OS20'', ''1 place du Tresor|38000 GRENOBLE'', ''OS20T'', NULL, ''COFFRE_OS20'', NULL, 1);
INSERT INTO v2.LOT (LOT_NOM, LOT_ACTIF) VALUES (''AMIJUD20'', 1);
UPDATE v2.PARAMETRE_EDITION SET PRMED_LISTE = ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="Lettre au demandeur du banc 10" LOT_LRAR="AMIJUD20" />''
WHERE PRMED_CODE = ''OS20LR'';
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI, CEPED_AUTRE_PARAMETRE) VALUES
    (2000141, ''OSLR20'', ''I'', ''OS20NOTIF'', ''F'' + CHAR(13) + CHAR(10) + ''I'' + CHAR(13) + CHAR(10) + ''OS20T,CFEC'', ''LOT=AMIJUD20'');';
-- LA REPLIQUE DE RIG_DEV (lot 20 du plan-0b5d53ce, 04/12/2026) : l'ordonnance 2025OP08173 de RIG_DEV (instance 493187, OPDCAASTRE ->
-- DCAAASTR15, signee le 17/03/2026, demande D2607601113, DEMANDE_EDITION 4422843 a 4422849), recopiee ici avec sa configuration lue le
-- 04/12/2026 sur SQL-DEV\DEV : les quatre maquettes de DCAAASTR15 (CEP_EDITION 1985, 1986, 1987, 2049 : « PREFI,LS », « F,LS », « DI »,
-- « H,CFEC »), leurs reglages PARAMETRE_EDITION au mot pres (BILAN_AVISPREF, BILANS_LETTRAST, BILANS_PV_NDCA, BILANS_LETTRASTCOFFR), ses
-- trois parties (le President demandeur, la SARL QWARK defenderesse, Mme ROUX intervenante, copie de la decision) et les destinataires
-- institutionnels ZH (prefecture) et H_LAPORTE, H_MEZ (coffre), H_ROM (sans coffre), a leurs adresses. Seuls changent : les types
-- institutionnels (PREFB20 et HB20, pour ne pas croiser les huissiers « H » des autres jeux) et les codes (OPS20 -> OSAST20). Signee l'an
-- dernier et sans affaire ni piece numerisee : la reedition (PROC_ORDOSIGN.gestes, dernier bloc) refait ses editions.
EXEC sp_executesql N'
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_CODE_AFFAIRE, INSTN_DATE_ENROLEMENT,
                         INSTN_DATE_SAISINE_GREFFE, INSTN_ID_PRCLL, INSTN_ID_PREVE) VALUES
    (2000144, ''2026OS20144'', ''ORDO QWARK'', ''RP'', ''OPX20'', ''2025-02-03'', ''2020-01-01'', NULL, NULL);
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_CODE_EVE_PRO) VALUES
    (''OPS20'', ''Ordonnance de liquidation d''''astreinte du banc'', NULL, ''OSAST20'');
INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES,
                             R_CODEEVEPRO_CODE_EVE_PRO_PC) VALUES (''OSAST20'', ''Liquidation d''''astreinte du banc'', ''S'', 0, NULL);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION)
VALUES (2000144, 2000144, 1, DATEADD(year, -1, @aujourdhui), DATEADD(year, -1, @aujourdhui), ''OPS20'');
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_NOM, PRT_DESIGNATION, PRT_QUALIF_PARTIE, PRT_NUMERO_SOURCE, PRT_COPIE_DECISION) VALUES
    (2000145, 2000144, 1, ''MR'', ''Le PRESIDENT DU TRIBUNAL DE COMMERCE DE GRENOBLE'', ''Le PRESIDENT DU TRIBUNAL DE COMMERCE DE GRENOBLE'', ''D'', ''FC51B129-505A-42C7-A4B7-855112AC2FCC'', 1),
    (2000146, 2000144, 2, ''PM'', ''la SARL QWARK'', ''la SARL QWARK'', ''F'', ''8C576FCA-45D5-46CB-B80A-D5E90E846F02'', 1),
    (2000147, 2000144, 3, ''MME'', ''ROUX Nicole'', ''ROUX Nicole'', ''I'', ''179257B1-41B1-4DCF-8574-AD24227D9C3A'', 1);
INSERT INTO v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE, DTINS_LIBELLE, DTINS_BLOC_ADRESSE, DTINS_TYPE, DTINS_ADRESSE_MAIL, DTINS_NOM_COFFRE,
    DTINS_DATE_DEMARRAGE_COFFRE, DTINS_ACTIF) VALUES
    (''ZH'', N''Préfecture de l''''Isère'', ''Service accueil des entreprises|BP 1046|38021 GRENOBLE CEDEX'', ''PREFB20'', NULL, NULL, NULL, 1),
    (''H_LAPORTE'', ''ORTE DELACOUR THIBOUT BAUTHIER'', ''8 Place Paul Mistral|38000 GRENOBLE'', ''HB20'', NULL, ''3801_GRENOBLE_CJLAPORTE'', ''2022-08-30'', 1),
    (''H_MEZ'', ''SCP ROBERT - MEZAGHRANI'', ''Huissier de Justice|16 rue Jean-Jacques Rousseau|38000 GRENOBLE'', ''HB20'', NULL, ''3801_GRENOBLE_CJMEZAGHRANI'', ''2024-11-29'', 1),
    (''H_ROM'', ''SCP Catherine ROMERO'', ''Huissier de Justice|BP 5020|38821 GRENOBLE CEDEX 2'', ''HB20'', NULL, NULL, NULL, 1);
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_CODE_DOCUMENT, PRMED_IMPRESSION) VALUES
    (''BILAN_AVISPREF'', ''avis PREF ord.liqu.astreinte'', ''<PARAMETRES AFFICHER_AVANT_IMPRESSION="1" AGRAFAGE="0" CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="G38DCALETASTRPREF" CODE_PROCESSUS="EDIT_EPI" GROUPAGE_AUTOMATIQUE="0" HAS_OBSERVATION="0" IMPRESSION="1" LIBELLE_DOCUMENT="avis PREF ord.liqu.astreinte" NE_PAS_GENERER="0" NOMBRE_EXEMPLAIRES="2" NON_SUPPRESSIBLE="0" READ_ONLY="0" RECTO_VERSO="1" TYPE_GENERATION="FUSION_RIG" TYPE_PAPIER="NORMAL" />'', 2, 0, ''NOTIF'', 1),
    (''BILANS_LETTRAST'', ''lettre liquid.astr. bilans'', ''<PARAMETRES AFFICHER_AVANT_IMPRESSION="1" AGRAFAGE="0" CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="G38DCALETASTREINT" CODE_PROCESSUS="EDIT_EPI" GROUPAGE_AUTOMATIQUE="0" HAS_OBSERVATION="0" IMPRESSION="1" LIBELLE_DOCUMENT="lettre liquid.astr. bilans" NE_PAS_GENERER="0" NOMBRE_EXEMPLAIRES="2" NON_SUPPRESSIBLE="0" READ_ONLY="0" RECTO_VERSO="1" TYPE_GENERATION="FUSION_RIG" TYPE_PAPIER="NORMAL" />'', 2, 0, NULL, 1),
    (''BILANS_LETTRASTCOFFR'', ''lettre liquid.astr. bilans coffre'', ''<PARAMETRES AFFICHER_AVANT_IMPRESSION="1" AGRAFAGE="0" CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="G38DCALETASTREINTC" CODE_PROCESSUS="EDIT_EPI" GROUPAGE_AUTOMATIQUE="0" HAS_OBSERVATION="0" IMPRESSION="0" LIBELLE_DOCUMENT="G38 NOTIF ORD LIQ ASTR COFFRE" NE_PAS_GENERER="0" NOMBRE_EXEMPLAIRES="2" NON_SUPPRESSIBLE="0" READ_ONLY="0" RECTO_VERSO="1" TYPE_GENERATION="FUSION_RIG" TYPE_PAPIER="NORMAL" />'', 2, 0, ''NOTIF'', 0),
    (''BILANS_PV_NDCA'', N''PV non dépôt ctes annuels'', N''<PARAMETRES AFFICHER_AVANT_IMPRESSION="1" AGRAFAGE="0" CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="G38DCAPVNONDEP" CODE_PROCESSUS="EDIT_EPI" GROUPAGE_AUTOMATIQUE="0" HAS_OBSERVATION="0" IMPRESSION="1" LIBELLE_DOCUMENT="PV non dépôt ctes annuels" NE_PAS_GENERER="0" NOMBRE_EXEMPLAIRES="1" NON_SUPPRESSIBLE="0" READ_ONLY="0" RECTO_VERSO="1" TYPE_GENERATION="FUSION_RIG" TYPE_PAPIER="NORMAL" />'', 1, 0, NULL, 1);
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI) VALUES
    (2000144, ''OSAST20'', ''I'', ''BILAN_AVISPREF'', ''PREFB20,LS''), (2000145, ''OSAST20'', ''I'', ''BILANS_LETTRAST'', ''F,LS''),
    (2000146, ''OSAST20'', ''I'', ''BILANS_PV_NDCA'', ''DI''), (2000147, ''OSAST20'', ''I'', ''BILANS_LETTRASTCOFFR'', ''HB20,CFEC'');',
N'@aujourdhui datetime', @aujourdhui;

-- fix-ok: lot 20 du plan-0b5d53ce, 3e passage -- cause mesuree : la piece numerisee et la facture reeditee n'avaient aucun cas ici
-- (les refus 2000111 et 2000115 les couvraient seuls), alors que 22 480 des 22 546 signatures de RIG_DEV depuis 2025 ont une piece.
-- LES EDITIONS INTERCALEES (lot 20 du plan-0b5d53ce, 3e passage, 04/12/2026 ; OPE_LISTE_ORDONNANCES.cs:2730-3105, 3537-3790). Colonnes aux
-- types de RIG_DEV (et des jeux qui les posent apres celui-ci : PROC_SDEMATJUD.sql, PROC_SURVIP.sql), s'il manque.
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_GUID_DOCUMENT') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_GUID_DOCUMENT uniqueidentifier NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_LIBELLE') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_LIBELLE varchar(200) NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_EXTENSION') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_EXTENSION varchar(10) NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_NB_PAGES') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_NB_PAGES int NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_NUMERO_DERNIERE_PAGE_ORDO') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_NUMERO_DERNIERE_PAGE_ORDO int NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_HAUTEUR_DOCUMENT') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_HAUTEUR_DOCUMENT int NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_POSITION_DATAMATRIX_FIN') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_POSITION_DATAMATRIX_FIN int NULL;
IF OBJECT_ID(N'v2.VIDIGED_PARAMETRAGE') IS NULL
    CREATE TABLE v2.VIDIGED_PARAMETRAGE (VGPRM_ID_VGPRM int NOT NULL PRIMARY KEY, VGPRM_TYPE varchar(50) NULL, VGPRM_CODE varchar(50) NULL,
        VGPRM_LIBELLE varchar(1000) NULL);
IF COL_LENGTH('v2.VIDIGED_PARAMETRAGE', 'VGPRM_EXPERIAN_COFFRE') IS NULL ALTER TABLE v2.VIDIGED_PARAMETRAGE ADD VGPRM_EXPERIAN_COFFRE varchar(50) NULL;
IF COL_LENGTH('v2.VIDIGED_PARAMETRAGE', 'VGPRM_TRIBUNAL_DIGITAL_NATURE_DOC') IS NULL ALTER TABLE v2.VIDIGED_PARAMETRAGE ADD VGPRM_TRIBUNAL_DIGITAL_NATURE_DOC varchar(50) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_NATURE_DOC_GED') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_NATURE_DOC_GED varchar(50) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_COPIE_EXECUTOIRE_DEMANDEUR') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_COPIE_EXECUTOIRE_DEMANDEUR bit NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_PARAMETRE_EDITION') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_PARAMETRE_EDITION varchar(32) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_CLIEN') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_CLIEN int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_DATE_VALIDATION') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_DATE_VALIDATION datetime NULL;
-- 2000144 (la replique de 2025OP08173, ci-dessus), avec ce que RIG_DEV en porte aussi (lu le 04/12/2026 sur SQL-DEV\DEV) : sa piece
-- numerisee (VIDIGED_INDEX 277195 : nature OPHP « Ordonnance du Président Hors PC », extension pdf, libelle « <role>-OPHP-PRESIDENT-
-- <date> » ; la nature de la decision DCJDC_NATURE_DOC_GED = OPHP, dont le coffre VGPRM_EXPERIAN_COFFRE = ORDONNANCE_OP_TC), la copie
-- conforme du greffe (OP_TYPE_COPIE = COPIE_CONFORME), le reglage d'edition du type (G38DCAORDASTR1500 : 2 exemplaires -- le premier
-- demandeur n'aurait pas de piece) et son affaire, dont la derniere demande facturee est celle de la mise au role (D2606501431, MJUD,
-- facture 26-015589) -- reeditee a la signature. Seuls changent les codes (OPHP -> OPH20) et les numeros.
INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('OP_TYPE_COPIE', 'Copie des ordonnances OP', 'COPIE_CONFORME');
EXEC sp_executesql N'
UPDATE v2.INSTANCE SET INSTN_ID_AFFRE = 2000144, INSTN_NUMERO_SOURCE = ''C8D42802-F1B3-46F1-BA59-106CF95D9052'' WHERE INSTN_ID_INSTN = 2000144;
UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_NATURE_DOC_GED = ''OPH20'' WHERE DCJDC_ID_DCJDC = 2000144;
UPDATE v2.TYPE_DECISION SET R_TYPEDECISI_PARAMETRE_EDITION = ''G38DCAORDAST20'' WHERE R_TYPEDECISI_VALEUR = ''OPS20'';
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_CODE_DOCUMENT, PRMED_IMPRESSION) VALUES
    (''G38DCAORDAST20'', ''Ordonnance de liquidation d''''astreinte'', ''<PARAMETRES LIBELLE_DOCUMENT="Ordonnance de liquidation d''''astreinte" />'', 2, 0, NULL, 1);
INSERT INTO v2.VIDIGED_PARAMETRAGE (VGPRM_ID_VGPRM, VGPRM_TYPE, VGPRM_CODE, VGPRM_LIBELLE, VGPRM_EXPERIAN_COFFRE) VALUES
    (2000144, ''NATURE_DOC'', ''OPH20'', N''Ordonnance du Président Hors PC'', ''ORDONNANCE_OP_TC'');
INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_ID_DCJDC, VGIDX_NATURE_DOC, VGIDX_GUID_DOCUMENT, VGIDX_LIBELLE, VGIDX_EXTENSION) VALUES
    (2000144, 2000144, ''OPH20'', ''C45C2117-2E35-456F-990E-8C97A7646E8C'', ''2026OS20144-OPHP-PRESIDENT-16/03/2026 08:45:33'', ''pdf'');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_EN_COURS, DMND_ID_AFFRE,
                        DMND_DATE_VALIDATION, DMND_NOM) VALUES
    (2000144, ''D2620014400'', ''V'', ''MJUD'', ''2026-03-06'', 0, 2000144, ''2026-03-06T15:53:13'', ''MISE AU ROLE QWARK''),
    (2000148, ''D2620014401'', ''X'', ''MJUD'', ''2026-03-07'', 0, 2000144, ''2026-03-07T10:00:00'', ''SUPPRIMEE QWARK'');
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE) VALUES (''26-015589'', ''D2620014400''), (''26-015590'', ''D2620014401'');';
-- 2000148 : la COPIE EXECUTOIRE du premier demandeur (DCJDC_COPIE_EXECUTOIRE_DEMANDEUR, :2921-2925 ; _nouvellePieceFormuleExecutoire,
-- :3651-3687). Une OP signee l'an dernier (type OPC20 sans reglage d'edition : un exemplaire), son evenement OSCE20 notifie le
-- demandeur et le defendeur (OS20NOTIF « D », « F ») ; sa piece numerisee 2000148 est dans la base VidiGED du banc (Program.cs : un PDF
-- de 2 pages, datamatrix a 560 points). Ce que RIG v2 en fait (PROC_ORDOSIGN.gestes, dernier bloc) : la notification du demandeur, sa
-- copie executoire (le PDF revetu de la formule et du sceau, en GED), la notification du defendeur, sa piece numerisee.
EXEC sp_executesql N'
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_CODE_AFFAIRE, INSTN_DATE_ENROLEMENT,
                         INSTN_DATE_SAISINE_GREFFE, INSTN_ID_PRCLL, INSTN_ID_PREVE) VALUES
    (2000148, ''2026OS20148'', ''ORDO EXECUTOIRE'', ''RP'', ''OPX20'', ''2025-02-03'', ''2020-01-01'', NULL, NULL);
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_CODE_EVE_PRO) VALUES
    (''OPC20'', N''Ordonnance exécutoire du banc'', NULL, ''OSCE20'');
INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES,
                             R_CODEEVEPRO_CODE_EVE_PRO_PC) VALUES (''OSCE20'', N''Ordonnance exécutoire du banc'', ''S'', 0, NULL);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION,
                                    DCJDC_COPIE_EXECUTOIRE_DEMANDEUR) VALUES
    (2000148, 2000148, 1, DATEADD(year, -1, @aujourdhui), DATEADD(year, -1, @aujourdhui), ''OPC20'', 1);
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_NOM, PRT_DESIGNATION, PRT_QUALIF_PARTIE, PRT_NUMERO_SOURCE, PRT_COPIE_DECISION) VALUES
    (2000149, 2000148, 1, ''PM'', ''SARL CREANCIERE OS20'', ''SARL CREANCIERE OS20'', ''D'', ''OS20-CE-D1'', 1),
    (2000150, 2000148, 2, ''PM'', ''SARL DEBITRICE OS20'', ''SARL DEBITRICE OS20'', ''F'', ''OS20-CE-F1'', 1);
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI) VALUES
    (2000148, ''OSCE20'', ''I'', ''OS20NOTIF'', ''D'' + CHAR(13) + CHAR(10) + ''F'');
INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_ID_DCJDC, VGIDX_NATURE_DOC, VGIDX_GUID_DOCUMENT, VGIDX_LIBELLE, VGIDX_EXTENSION, VGIDX_NB_PAGES,
                              VGIDX_NUMERO_DERNIERE_PAGE_ORDO, VGIDX_HAUTEUR_DOCUMENT, VGIDX_POSITION_DATAMATRIX_FIN) VALUES
    (2000148, 2000148, ''OPH20'', ''B20A0000-0000-4000-8000-000002000148'', ''2026OS20148-OPHP-PRESIDENT-01/06/2025 09:00:00'', ''pdf'', 2, 1, 842, 560);',
N'@aujourdhui datetime', @aujourdhui;

-- LA LISTE COMPLETE DES DESTINATAIRES (lot 20 du plan-0b5d53ce, 4e passage, 04/12/2026 ; EditionsEvenementV2.ListePcAsync,
-- RecupDestEditLot2FROMProcedureCollective, DestinatairesEditionsLot2.cs:1526-1936). La PC 2000601, qui n'etait qu'une marque de 2000106,
-- 2000107 et 2000111, devient une vraie PC : PC DU BANC OS20 (2026OS0601), un liquidateur LIQ (SELARL LIQUIDATEUR OS20, en mission, sans
-- coffre) et un dirigeant (M. DIRIGEANT OS20, premier : PDIR et DIR). Le type OPP20 de 2000106 : son evenement OSPC20 porte une maquette
-- « DIR » (le dirigeant de la PC liee, lu dans la liste de l'INSTANCE, :1240-1252), et l'evenement OSPCX20 de la PC (R_CODEEVEPRO_CODE_EVE_PRO_PC)
-- une maquette « P » au liquidateur (« LIQ »). La signature de 2000106 (PROC_ORDOSIGN.gestes, fin) ecrit l'evenement de la PC lie a
-- celui de l'instance et ses editions (_DoGenererEvenementsProcedure, :2554-2577 ; :2862-2885).
-- Les maquettes des evenements de PC des autres jeux, ici parce que les tables d'edition (CEP_EDITION, PARAMETRE_EDITION et leurs colonnes)
-- sont completes a ce jeu : N15RJ (PROC_NPC.gestes, bloc 22) a l'avis au RCS « P » de 1RJ dans RIG_DEV (CEP_EDITION 1070 « RCS », condition
-- « +RCS », PARAMETRE_EDITION PRCS_OUV ; DEMANDE_EDITION 4423355 de la demande NPC 7021106 : « Publicité RCS (ouverture) » → INST_RCS « Registre
-- du Commerce et des Sociétés », bloc adresse « GTC »), le registre RCS a ce nom et cette adresse ; D15BOD (PROC_DEP.gestes, bloc 11) a un
-- duplicata « B » de son annonce BODACC (source BODACC, comme les « Duplicata BODACC » des DEPPC de RIG_DEV), a la PC elle-meme (« PC »).
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_NUM_PC') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_NUM_PC varchar(10) NULL;
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_NOM_AFFAIRE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_NOM_AFFAIRE varchar(max) NULL;
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_NUMERO_SOURCE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.CEP_EDITION', 'CEPED_CONDITION') IS NULL ALTER TABLE v2.CEP_EDITION ADD CEPED_CONDITION varchar(max) NULL;
EXEC sp_executesql N'
SET IDENTITY_INSERT v2.PROCEDURE_COLLECTIVE ON;
INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_NUMERO_SOURCE) VALUES
    (2000601, ''2026OS0601'', ''PC DU BANC OS20'', ''B20C0000-0000-4000-8000-000002000601'');
SET IDENTITY_INSERT v2.PROCEDURE_COLLECTIVE OFF;
INSERT INTO v2.MANDATAIRE_PC (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM) VALUES (2000601, ''PM'', ''SELARL LIQUIDATEUR OS20'');
INSERT INTO v2.GERER_PC (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION) VALUES
    (2000601, 2000601, 2000601, 1, ''LIQ'', 0);
INSERT INTO v2.DIRIGEANT_PC (DRGPC_ID_DRGPC, DRGPC_ID_PRCLL, DRGPC_NUM_ORDRE, DRGPC_CIVILITE, DRGPC_PRENOMS, DRGPC_NOM_USAGE, DRGPC_NUMERO_SOURCE) VALUES
    (2000601, 2000601, 1, ''MR'', ''Paul'', ''DIRIGEANT OS20'', ''B20D0000-0000-4000-8000-000002000601'');
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI, CEPED_CONDITION) VALUES
    (2000150, ''OSPC20'', ''I'', ''OS20PCDIR'', ''DIR'', NULL), (2000151, ''OSPCX20'', ''P'', ''OS20PCLIQ'', ''LIQ'', NULL),
    (2000152, ''N15RJ'', ''P'', ''N15PRCS'', ''RCS'', ''+RCS''), (2000153, ''D15BOD'', ''B'', ''D15DUPBOD'', ''PC'', NULL);
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_CODE_DOCUMENT, PRMED_IMPRESSION) VALUES
    (''OS20PCDIR'', ''AVIS AU DIRIGEANT 20'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="Avis au dirigeant du banc 20" />'', 1, 0, NULL, 1),
    (''OS20PCLIQ'', ''AVIS AU LIQUIDATEUR 20'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="Avis au liquidateur du banc 20" />'', 1, 0, NULL, 1),
    (''N15PRCS'', ''PUBLICITE RCS OUVERTURE'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="3801_PRCS_OUV" CODE_PROCESSUS="EDIT_EP" LIBELLE_DOCUMENT="Publicité RCS (ouverture)" TYPE_GENERATION="FUSION_RIG" />'', 1, 0, ''PRCS'', 1),
    (''D15DUPBOD'', ''DUPLICATA BODACC BANC'', ''<PARAMETRES CODE_ENTITE_SOURCE="BODACC" LIBELLE_DOCUMENT="Duplicata BODACC" />'', 1, 0, NULL, 1);
INSERT INTO v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE, DTINS_LIBELLE, DTINS_BLOC_ADRESSE, DTINS_TYPE, DTINS_ADRESSE_MAIL, DTINS_NOM_COFFRE,
    DTINS_DATE_DEMARRAGE_COFFRE, DTINS_ACTIF) VALUES
    (''RCS'', ''Registre du Commerce et des Sociétés'', ''GTC'', ''RCS'', NULL, NULL, NULL, 1);';
-- Le reste de la liste d'une instance (lot 20, 4e passage) sur 2000106 : son juge principal « PRINC » (INSTANCE_JUGE, :1465-1482) envoye
-- par courriel avec un modele (« PRINC,MAIL(OS20MOD) » : MAIL(modele), :3349-3369 -- le modele OS20MOD existe, il donne DMNED_EMAIL_TYPE,
-- :3454-3456), le Tresor du banc OS20TC au coffre avec un code de depot (« OS20T,CFEC(OS20DEP) » : CFEC(code), :3370-3392 -- il donne
-- DMNED_CODE_CFECP, :3446-3448) et la juridiction exterieure d'une voie de recours de sa decision (« VREXT », :1414-1463 : JE20OS, son
-- libelle et son adresse composee).
-- Les tables que des jeux joues plus tard creent : ici a l'IDENTIQUE de leur CREATE (PROC_PREAUD.sql, PROC_RETAUD.sql, PROC_DEST_REDA.sql).
IF OBJECT_ID(N'v2.INSTANCE_JUGE') IS NULL
    CREATE TABLE v2.INSTANCE_JUGE (JUGIN_ID_JUGIN int NOT NULL PRIMARY KEY, JUGIN_ID_INSTN int NOT NULL);
IF OBJECT_ID(N'v2.JUGE') IS NULL
    CREATE TABLE v2.JUGE (JUG_ID_JUG int NOT NULL PRIMARY KEY, JUG_CIVILITE varchar(7) NOT NULL, JUG_NOM varchar(35) NOT NULL, JUG_PRENOM varchar(20) NULL);
IF OBJECT_ID(N'v2.VOIE_RECOURS') IS NULL
    CREATE TABLE v2.VOIE_RECOURS (VRCRS_ID_VRCRS int NOT NULL PRIMARY KEY, VRCRS_ID_DCJDC int NOT NULL);
IF OBJECT_ID(N'v2.JURIDICTION_EXTERIEURE') IS NULL
    CREATE TABLE v2.JURIDICTION_EXTERIEURE (R_JURIDICTIO_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_JURIDICTIO_LIBELLE_ECRAN varchar(35) NOT NULL);
IF COL_LENGTH('v2.INSTANCE_JUGE', 'JUGIN_QUALIF_JUGE') IS NULL ALTER TABLE v2.INSTANCE_JUGE ADD JUGIN_QUALIF_JUGE varchar(5) NULL;
IF COL_LENGTH('v2.INSTANCE_JUGE', 'JUGIN_ID_JUG') IS NULL ALTER TABLE v2.INSTANCE_JUGE ADD JUGIN_ID_JUG int NULL;
IF COL_LENGTH('v2.JUGE', 'JUG_ADRESSE_MAIL') IS NULL ALTER TABLE v2.JUGE ADD JUG_ADRESSE_MAIL varchar(255) NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_JURIDICTION_EXTERIEURE') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_JURIDICTION_EXTERIEURE varchar(10) NULL;
IF COL_LENGTH('v2.JURIDICTION_EXTERIEURE', 'R_JURIDICTIO_NOM_VOIE') IS NULL ALTER TABLE v2.JURIDICTION_EXTERIEURE ADD R_JURIDICTIO_NOM_VOIE varchar(35) NULL;
IF COL_LENGTH('v2.JURIDICTION_EXTERIEURE', 'R_JURIDICTIO_CODE_POSTAL') IS NULL ALTER TABLE v2.JURIDICTION_EXTERIEURE ADD R_JURIDICTIO_CODE_POSTAL varchar(9) NULL;
IF COL_LENGTH('v2.JURIDICTION_EXTERIEURE', 'R_JURIDICTIO_LOCALITE_POSTALE') IS NULL ALTER TABLE v2.JURIDICTION_EXTERIEURE ADD R_JURIDICTIO_LOCALITE_POSTALE varchar(35) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_EMAIL_TYPE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_EMAIL_TYPE varchar(50) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_CFECP') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_CFECP varchar(50) NULL;
IF OBJECT_ID(N'v2.EMAIL_MODEL') IS NULL CREATE TABLE v2.EMAIL_MODEL (EMAILMOD_TYPE varchar(50) NOT NULL PRIMARY KEY);
IF OBJECT_ID(N'v2.DEMAT_CFEC_PARAMETRAGE') IS NULL CREATE TABLE v2.DEMAT_CFEC_PARAMETRAGE (CFECP_CODE varchar(50) NOT NULL PRIMARY KEY);
EXEC sp_executesql N'
INSERT INTO v2.JUGE (JUG_ID_JUG, JUG_CIVILITE, JUG_NOM, JUG_PRENOM, JUG_ADRESSE_MAIL) VALUES (2000106, ''MR'', ''PRESIDENT OS20'', ''Jean'', ''president.os20@banc.example'');
INSERT INTO v2.INSTANCE_JUGE (JUGIN_ID_JUGIN, JUGIN_ID_INSTN, JUGIN_ID_JUG, JUGIN_QUALIF_JUGE) VALUES (2000106, 2000106, 2000106, ''PRINC'');
INSERT INTO v2.JURIDICTION_EXTERIEURE (R_JURIDICTIO_VALEUR, R_JURIDICTIO_LIBELLE_ECRAN, R_JURIDICTIO_NOM_VOIE, R_JURIDICTIO_CODE_POSTAL, R_JURIDICTIO_LOCALITE_POSTALE)
VALUES (''JE20OS'', ''COUR D APPEL DU BANC OS20'', ''place du Palais'', ''38000'', ''GRENOBLE'');
INSERT INTO v2.VOIE_RECOURS (VRCRS_ID_VRCRS, VRCRS_ID_DCJDC, VRCRS_JURIDICTION_EXTERIEURE) VALUES (2000106, 2000106, ''JE20OS'');
INSERT INTO v2.EMAIL_MODEL (EMAILMOD_TYPE) VALUES (''OS20MOD'');
INSERT INTO v2.DEMAT_CFEC_PARAMETRAGE (CFECP_CODE) VALUES (''OS20DEP'');
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI, CEPED_CONDITION) VALUES
    (2000154, ''OSPC20'', ''I'', ''OS20PCAUT'', ''PRINC,MAIL(OS20MOD)'' + CHAR(13) + CHAR(10) + ''OS20T,CFEC(OS20DEP)'' + CHAR(13) + CHAR(10) + ''VREXT'', NULL);
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_CODE_DOCUMENT, PRMED_IMPRESSION) VALUES
    (''OS20PCAUT'', ''AVIS AUX AUTRES 20'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="Avis aux autres du banc 20" />'', 1, 0, NULL, 1);';

-- fix-ok: lot 20 du plan-0b5d53ce, 5e passage -- cause mesuree : la liste d'une PREVENTION liee (ListePreventionAsync) et les parties
-- des INSTANCES JOINTES (ActeursInstanceAsync) etaient ecrites au 4e passage sans aucun cas du banc (objection du controle final).
-- LA PREVENTION LIEE ET LES INSTANCES JOINTES (lot 20, 5e passage, 04/12/2026 ; RecupDestEditLot2FROMInstance, DestinatairesEditionsLot2.cs :
-- :1254-1264 la liste de la prevention de l'instance, :1938-2173 RecupDestEditLot2FROMPrevention, :1484-1508 les parties des instances
-- jointes, leur code suivi de « J »). L'ordonnance 2000160 (2026OS20160, une prevention CX signee l'an dernier, comme 2000144), liee a la
-- prevention 2000160 (PREVENTION DU BANC OS20, 2026PV0160 : « PRV » au nom de l'affaire et a son numero source, :1946-1952) dont le
-- conciliateur est en mission (GERER_PC 2000160 a GRRPC_ID_PREVE, fonction CONC : son code, l'id du mandataire et son nom, :1993-2000),
-- et mere de l'instance 2000161 (INSTN_ID_INSTN_INSTANCE_PRINCIPA) dont la partie demanderesse est la SARL JOINTE OS20 (« PART_DJ »). Le
-- type OPV20 porte l'evenement OSPV20 et ses trois maquettes « PRV », « CONC », « DJ » ; la reedition (PROC_ORDOSIGN.gestes, fin) les
-- refait, une ligne par destinataire.
IF COL_LENGTH('v2.PREVENTION', 'PREVE_NUMERO_SOURCE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.GERER_PC', 'GRRPC_ID_PREVE') IS NULL ALTER TABLE v2.GERER_PC ADD GRRPC_ID_PREVE int NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_INSTN_INSTANCE_PRINCIPA') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_INSTN_INSTANCE_PRINCIPA int NULL;
EXEC sp_executesql N'
INSERT INTO v2.PREVENTION (PREVE_ID_PREVE, PREVE_NUM_PRV, PREVE_NOM_AFFAIRE, PREVE_NUMERO_SOURCE) VALUES
    (2000160, ''2026PV0160'', ''PREVENTION DU BANC OS20'', ''B20E0000-0000-4000-8000-000002000160'');
INSERT INTO v2.MANDATAIRE_PC (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM) VALUES (2000160, ''PM'', ''SELARL CONCILIATEUR OS20'');
INSERT INTO v2.GERER_PC (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_ID_PREVE, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION) VALUES
    (2000160, 2000160, NULL, 2000160, 1, ''CONC'', 0);
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_CODE_AFFAIRE, INSTN_DATE_ENROLEMENT,
                         INSTN_DATE_SAISINE_GREFFE, INSTN_ID_PRCLL, INSTN_ID_PREVE) VALUES
    (2000160, ''2026OS20160'', ''ORDO PREVENTION'', ''CX'', NULL, ''2025-02-04'', ''2020-01-01'', NULL, 2000160),
    (2000161, ''2026OS20161'', ''ORDO JOINTE'', ''CX'', NULL, ''2025-02-05'', ''2020-01-01'', NULL, NULL);
UPDATE v2.INSTANCE SET INSTN_ID_INSTN_INSTANCE_PRINCIPA = 2000160 WHERE INSTN_ID_INSTN = 2000161;
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_CODE_EVE_PRO) VALUES
    (''OPV20'', ''Ordonnance de prevention du banc 20'', NULL, ''OSPV20'');
INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES,
                             R_CODEEVEPRO_CODE_EVE_PRO_PC) VALUES (''OSPV20'', ''Ordonnance de prevention du banc 20'', ''S'', 0, NULL);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION)
VALUES (2000160, 2000160, 1, DATEADD(year, -1, @aujourdhui), DATEADD(year, -1, @aujourdhui), ''OPV20'');
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_NOM, PRT_DESIGNATION, PRT_QUALIF_PARTIE, PRT_NUMERO_SOURCE, PRT_COPIE_DECISION) VALUES
    (2000161, 2000161, 1, ''PM'', ''SARL JOINTE OS20'', ''SARL JOINTE OS20'', ''D'', ''OS20-J-D1'', 1);
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI) VALUES
    (2000160, ''OSPV20'', ''I'', ''OS20PVPRV'', ''PRV''), (2000161, ''OSPV20'', ''I'', ''OS20PVCONC'', ''CONC''), (2000162, ''OSPV20'', ''I'', ''OS20PVJ'', ''DJ'');
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_CODE_DOCUMENT, PRMED_IMPRESSION) VALUES
    (''OS20PVPRV'', ''AVIS A LA PREVENTION 20'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="Avis à la prévention du banc 20" />'', 1, 0, NULL, 1),
    (''OS20PVCONC'', ''AVIS AU CONCILIATEUR 20'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="Avis au conciliateur du banc 20" />'', 1, 0, NULL, 1),
    (''OS20PVJ'', ''AVIS AUX JOINTES 20'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="Avis aux jointes du banc 20" />'', 1, 0, NULL, 1);',
N'@aujourdhui datetime', @aujourdhui;
