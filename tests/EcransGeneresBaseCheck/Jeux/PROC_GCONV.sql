-- Jeu de LecteurConvocations (« Convocations », PROC_GCONV), lot 7 du plan « RIG v3 100 % fonctionnel » (plan-676a4b19).
-- Identifiants 1 706 xxx, roles 2026J176xx. Les tables des audiences ont les MEMES definitions que dans PROC_RETAUD.sql ; les
-- tables de la LRAR et des relances, celles des jeux qui les creent deja (PROC_POOLEDITION.sql, PROC_RETOURLRAR.sql,
-- PROC_MDIL.sql), aux types de RIG_DEV ; seules les colonnes lues ici s'ajoutent, nullables. PAS d'IDENTITY.
-- Ce qui est retenu ou ecarte, et pourquoi : PROC_GCONV.attendu ; recherches : PROC_GCONV.recherches.
-- Lignes vues AUSSI par des ecrans qui lisent sans filtre (ajoutees a leur .attendu) : les demandes d'edition (PROC_POOLEDITION).
IF OBJECT_ID(N'v2.DEMANDE_EDITION') IS NULL
    CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL, DMNED_ID_DSRCS int NULL,
        DMNED_LOT varchar(255) NULL, DMNED_PHASE_TRAITEMENT varchar(10) NOT NULL, DMNED_DATE_PRE_EMISSION datetime NULL,
        DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL, DMNED_LIBELLE_DOCUMENT varchar(255) NOT NULL,
        DMNED_LIBELLE_ERREUR varchar(255) NULL, DMNED_DATE_CREATION datetime NULL, DMNED_ID_EMAIL_ENVOYE int NULL,
        DMNED_MODE_ENVOI int NULL);
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NUM_LRAR') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NUM_LRAR varchar(13) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_SOURCE varchar(16) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_SOURCE varchar(40) NULL;
IF OBJECT_ID(N'v2.LRAR_INFOS') IS NULL
    CREATE TABLE v2.LRAR_INFOS (LRARI_NUM_LRAR varchar(13) NOT NULL PRIMARY KEY, LRARI_DATE_RECEPTION datetime NULL,
        LRARI_TYPE varchar(15) NOT NULL, LRARI_TYPE_DATE varchar(20) NULL, LRARI_NUM_LRAR_RENVOYE varchar(13) NULL);
IF COL_LENGTH('v2.LRAR_INFOS', 'LRARI_SLN_CITATION') IS NULL ALTER TABLE v2.LRAR_INFOS ADD LRARI_SLN_CITATION bit NOT NULL DEFAULT (0);
IF OBJECT_ID(N'v2.PARAM_LRAR_INFOS') IS NULL
    CREATE TABLE v2.PARAM_LRAR_INFOS (PRMLI_CODE varchar(20) NOT NULL PRIMARY KEY, PRMLI_LIBELLE varchar(50) NULL,
        PRMLI_A_GERER bit NOT NULL);

-- Les modalites de retour lues (libelles de RIG_DEV, les memes que PROC_RETOURLRAR.sql, qui les insere aussi sous condition).
INSERT INTO v2.PARAM_LRAR_INFOS (PRMLI_CODE, PRMLI_LIBELLE, PRMLI_A_GERER)
SELECT v.Code, v.Libelle, 1 FROM (VALUES ('NPAI', N'NPAI reçu le'), ('RECEPTION', N'Reçu le')) AS v (Code, Libelle)
WHERE NOT EXISTS (SELECT 1 FROM v2.PARAM_LRAR_INFOS AS p WHERE p.PRMLI_CODE = v.Code);

-- LA FENETRE (OPE_CITATIONS.cs:164-167) : les reglages INTERV_AUD_DATE_*_PREAUD que PROC_PREAUD.sql pose a 30 et -25, soit
-- [J-30 ; J-25] (sans eux, [J-3 ; J+3]). Cabinet 1706101 a J-28 (quatre instances, une par etat), 1706102 a J-25 (borne retenue) ;
-- ecartes : 1706103 a J-24 et 1706104 a J-31 (jumeaux des bornes), 1706105 une AUDIENCE a J-28 (type cabinet, :159 ; elle entre
-- dans la Preparation d'audience, mode audience, meme fenetre : PROC_PREAUD.attendu).
-- Ecartees du cabinet 1706101 (jumeaux de 1706011) : 1706018 sans relance RCS (INNER JOIN RELANCE_RCS), 1706019 dont la demande
-- d'edition n'a pas l'evenement pour source (DMNED_CODE_ENTITE_SOURCE <> 'EVT_PROC').
-- Pour les recherches (dates fixes) : cabinet 1706110 le 01/08/2001, instance 1706020 a citer.
-- La diligence 1706701 (relance « RELANCE » a l'instance) porte les relances : sans exercice ni action, le dossier reste vide
-- (LEFT JOIN, comme RIG v2). Seule la relance 1706614 (instance 1706014) est sur la diligence 1706702, dont l'action 1706721 a le
-- dossier 1706731 : le KBIS de la citation (PROC_GCONV.gestes, bloc 8) en a besoin ; jumeau sans dossier : 1706011 (bloc 9).
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1706731, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES (1706731, 1706731, '517067310', NULL, N'CONVOC SANS RETOUR SA');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
VALUES (1706731, 1706731, 'B1', '2001B17631', '517067310', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdDepot, CodeProcessus, EtatAction) VALUES
    (1706721, 1706731, NULL, 'CONVOC', '2');
SET IDENTITY_INSERT rcs.Action OFF;
EXEC sp_executesql N'
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT) VALUES
    (1706011, ''2026J17601'', ''CONVOC A CITER SARL''), (1706012, ''2026J17602'', ''CONVOC CITEE SAS''),
    (1706013, ''2026J17603'', ''CONVOC NPAI SARL''), (1706014, ''2026J17604'', ''CONVOC SANS RETOUR SA''),
    (1706015, ''2026J17605'', ''CONVOC RECUE SARL''), (1706016, ''2026J17606'', ''CONVOC J PLUS 4''),
    (1706017, ''2026J17607'', ''CONVOC AUDIENCE''), (1706018, ''2026J17608'', ''CONVOC SANS RELANCE''),
    (1706019, ''2026J17609'', ''CONVOC AUTRE SOURCE''), (1706020, ''2026J17610'', ''CONVOC RECHERCHE SARL'');
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, IdJuge, TypeAudience) VALUES
    (1706101, 0, DATEADD(day, -28, @aujourdhui), ''10:00'', NULL, ''CAB''), (1706102, 0, DATEADD(day, -25, @aujourdhui), ''11:00'', NULL, ''CAB''),
    (1706103, 0, DATEADD(day, -24, @aujourdhui), ''10:00'', NULL, ''CAB''), (1706104, 0, DATEADD(day, -31, @aujourdhui), ''10:00'', NULL, ''CAB''),
    (1706105, 1, DATEADD(day, -28, @aujourdhui), ''10:00'', NULL, ''AUD''), (1706110, 0, ''20010801'', ''10:00'', NULL, ''CAB''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement) VALUES
    (1706211, 1706011, 1, 1706101, ''''), (1706212, 1706012, 1, 1706101, ''''), (1706213, 1706013, 1, 1706101, ''''), (1706214, 1706014, 1, 1706101, ''''),
    (1706215, 1706015, 1, 1706102, ''''), (1706216, 1706016, 1, 1706103, ''''), (1706217, 1706017, 1, 1706105, ''''), (1706218, 1706018, 1, 1706101, ''''),
    (1706219, 1706019, 1, 1706101, ''''), (1706220, 1706020, 1, 1706110, ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_NUMERO_SOURCE, EVNPR_TEXTE) VALUES
    (1706311, 1706011, 1, ''CONVOC'', ''20010701'', ''S1706311'', NULL), (1706312, 1706012, 1, ''CONVOC'', ''20010701'', ''S1706312'', NULL),
    (1706322, 1706012, 2, ''CITATION'', ''20010710'', ''S1706322'', NULL), (1706332, 1706012, 3, ''SSIGNI'', ''20010712'', ''S1706332'', ''Signifiée à personne''),
    (1706313, 1706013, 1, ''CONVOC'', ''20010702'', ''S1706313'', NULL), (1706314, 1706014, 1, ''CONVOC'', ''20010703'', ''S1706314'', NULL),
    (1706315, 1706015, 1, ''CONVOC'', ''20010704'', ''S1706315'', NULL), (1706316, 1706016, 1, ''CONVOC'', ''20010705'', ''S1706316'', NULL),
    (1706317, 1706017, 1, ''CONVOC'', ''20010705'', ''S1706317'', NULL), (1706318, 1706018, 1, ''CONVOC'', ''20010705'', ''S1706318'', NULL),
    (1706319, 1706019, 1, ''CONVOC'', ''20010705'', ''S1706319'', NULL), (1706320, 1706020, 1, ''CONVOC'', ''20010706'', ''S1706320'', NULL);
INSERT INTO v2.LRAR_INFOS (LRARI_NUM_LRAR, LRARI_TYPE, LRARI_TYPE_DATE, LRARI_DATE_RECEPTION, LRARI_SLN_CITATION) VALUES
    (''1A170600011'', ''LRAR'', NULL, NULL, 1), (''1A170600012'', ''LRAR'', NULL, NULL, 1), (''1A170600013'', ''LRAR'', ''NPAI'', ''20010709'', 1),
    (''1A170600014'', ''LRAR'', NULL, NULL, 0), (''1A170600015'', ''LRAR'', ''RECEPTION'', ''20010709'', 0), (''1A170600016'', ''LRAR'', NULL, NULL, 1),
    (''1A170600017'', ''LRAR'', NULL, NULL, 1), (''1A170600018'', ''LRAR'', NULL, NULL, 1), (''1A170600019'', ''LRAR'', NULL, NULL, 1),
    (''1A170600020'', ''LRAR'', NULL, NULL, 1);
INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE, DMNED_DATE_CREATION,
    DMNED_DATE_PRE_EMISSION, DMNED_MODE_ENVOI, DMNED_NUM_LRAR, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE) VALUES
    (1706411, ''E'', N''Convocation'', N''CONVOC A CITER SARL'', ''20010701'', ''20010701'', 8, ''1A170600011'', ''EVT_PROC'', ''S1706311''),
    (1706412, ''E'', N''Convocation'', N''CONVOC CITEE SAS'', ''20010701'', ''20010701'', 8, ''1A170600012'', ''EVT_PROC'', ''S1706312''),
    (1706413, ''E'', N''Convocation'', N''CONVOC NPAI SARL'', ''20010702'', ''20010702'', 8, ''1A170600013'', ''EVT_PROC'', ''S1706313''),
    (1706414, ''E'', N''Convocation'', N''CONVOC SANS RETOUR SA'', ''20010703'', ''20010703'', 8, ''1A170600014'', ''EVT_PROC'', ''S1706314''),
    (1706415, ''E'', N''Convocation'', N''CONVOC RECUE SARL'', ''20010704'', ''20010704'', 8, ''1A170600015'', ''EVT_PROC'', ''S1706315''),
    (1706416, ''E'', N''Convocation'', N''CONVOC J PLUS 4'', ''20010705'', ''20010705'', 8, ''1A170600016'', ''EVT_PROC'', ''S1706316''),
    (1706417, ''E'', N''Convocation'', N''CONVOC AUDIENCE'', ''20010705'', ''20010705'', 8, ''1A170600017'', ''EVT_PROC'', ''S1706317''),
    (1706418, ''E'', N''Convocation'', N''CONVOC SANS RELANCE'', ''20010705'', ''20010705'', 8, ''1A170600018'', ''EVT_PROC'', ''S1706318''),
    (1706419, ''E'', N''Convocation'', N''CONVOC AUTRE SOURCE'', ''20010705'', ''20010705'', 8, ''1A170600019'', ''AUTRE'', ''S1706319''),
    (1706420, ''E'', N''Convocation'', N''CONVOC RECHERCHE SARL'', ''20010706'', ''20010706'', 8, ''1A170600020'', ''EVT_PROC'', ''S1706320'');
INSERT INTO rcs.NatureDiligence (Code) VALUES (''CONVOC17'');
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence) VALUES (1706701, NULL, ''CONVOC17''), (1706702, 1706721, ''CONVOC17''); SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, IdInstance, TypeRelance) VALUES
    (1706611, 1706701, 1, ''20010701'', 1706011, ''S''), (1706612, 1706701, 2, ''20010701'', 1706012, ''S''), (1706613, 1706701, 3, ''20010702'', 1706013, ''S''),
    (1706614, 1706702, 4, ''20010703'', 1706014, ''S''), (1706615, 1706701, 5, ''20010704'', 1706015, ''S''), (1706616, 1706701, 6, ''20010705'', 1706016, ''S''),
    (1706617, 1706701, 7, ''20010705'', 1706017, ''S''), (1706619, 1706701, 8, ''20010705'', 1706019, ''S''), (1706620, 1706701, 9, ''20010706'', 1706020, ''S''); SET IDENTITY_INSERT rcs.Relance OFF;',
    N'@aujourdhui datetime', @aujourdhui;

-- LES GESTES (PROC_GCONV.gestes, EcrivainConvocations : « Citer par huissier »), joues APRES les .attendu et les recherches, sur les
-- lignes du cabinet 1706101 ci-dessus. Les maquettes du code CITATION ont un destinataire huissier (« H,CFEC », OPE_CITATIONS.cs:
-- 256-260) ; l'huissier 1706901 est un intervenant (INTERVENANT_PC_REPER), H17COF un destinataire institutionnel. Tables lues par le
-- seul geste.
-- fix-ok: objection du controle final du lot 7 (27/11/2026), mesuree -- la citation ne mettait aucune edition dans la file alors que
-- RIG v2 le fait (OPE_CITATIONS.cs:334-459) ; l'ancienne maquette « DI / H,LRAR » n'etait pas celle de RIG_DEV (« H,CFEC ») et
-- n'avait ni reglage d'edition ni huissier de type H : aucune edition ne pouvait s'y calculer. Ce jeu pose le parametrage reel.
IF OBJECT_ID(N'v2.CEP_EDITION') IS NULL
    CREATE TABLE v2.CEP_EDITION (CEPED_ID_CEPED int NOT NULL PRIMARY KEY, CEPED_CODE_EVE_PRO varchar(10) NOT NULL, CEPED_TYPE_EP varchar(1) NOT NULL,
        CEPED_CODE_EDITION varchar(32) NOT NULL, CEPED_DESTI_MODE_ENVOI varchar(max) NULL);
-- LES EDITIONS DE LA CITATION (EditionsEvenementV2, OPE_CITATIONS.cs:334-459), au format du parametrage de RIG_DEV (lu le 27/11/2026 :
-- trois maquettes CITATION de type I, « H,CFEC », conditions « -NAINJRBE » / « +NAINJRBE » ; reglages EDIT_EPI / FUSION_RIG ;
-- huissiers = destinataires institutionnels de type H, avec ou sans coffre). Colonnes aux types de RIG_DEV, nullables :
IF COL_LENGTH('v2.CEP_EDITION', 'CEPED_CONDITION') IS NULL ALTER TABLE v2.CEP_EDITION ADD CEPED_CONDITION varchar(250) NULL;
IF COL_LENGTH('v2.CEP_EDITION', 'CEPED_AUTRE_PARAMETRE') IS NULL ALTER TABLE v2.CEP_EDITION ADD CEPED_AUTRE_PARAMETRE varchar(100) NULL;
-- Les tables des reglages d'edition et des destinataires : les definitions de PROC_DCA_RELANCE.sql et PROC_GDEST_INST.sql.
IF OBJECT_ID(N'v2.PARAMETRE_EDITION') IS NULL
    CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(100) NOT NULL,
        PRMED_RECTO_VERSO bit NOT NULL DEFAULT 0, PRMED_AFFICHER_AVANT_IMPRESSION bit NOT NULL DEFAULT 0, PRMED_CODE_CFECP varchar(50) NULL,
        PRMED_LISTE varchar(4000) NOT NULL DEFAULT '', PRMED_CODE_ENTITE_SOURCE varchar(16) NULL, PRMED_CODE_PROCESSUS varchar(40) NULL,
        PRMED_CODE_MAQUETTE varchar(40) NULL, PRMED_TYPE_GENERATION varchar(15) NULL, PRMED_NOMBRE_EXEMPLAIRES int NOT NULL DEFAULT 1,
        PRMED_READ_ONLY bit NOT NULL DEFAULT 0, PRMED_NUM_GROUPE_IMPRESSION varchar(30) NULL, PRMED_TRIBUNAL_DIGITAL_NATURE_DOC varchar(50) NULL);
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_CODE_DOCUMENT') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_CODE_DOCUMENT varchar(20) NULL;
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_IMPRESSION') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_IMPRESSION bit NULL;
IF OBJECT_ID(N'v2.DESTINATAIRE_INSTITUTIONNEL') IS NULL
    CREATE TABLE v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE varchar(10) NOT NULL PRIMARY KEY, DTINS_LIBELLE varchar(100) NOT NULL,
        DTINS_BLOC_ADRESSE varchar(150) NULL, DTINS_TYPE varchar(10) NOT NULL, DTINS_CIVILITE_DEVELOPPEE varchar(500) NULL,
        DTINS_FORMULE_POLITESSE varchar(1000) NULL, DTINS_ADRESSE_MAIL varchar(1000) NULL, DTINS_NOM_COFFRE varchar(100) NULL,
        DTINS_DATE_DEMARRAGE_COFFRE datetime NULL, DTINS_ACTIF bit NOT NULL);
-- Les colonnes de la demande et de la demande d'edition que le geste ecrit (aux types de RIG_DEV ; celles d'IPE et de REGJUD).
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_IMPRESSION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_IMPRESSION bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ENVOI_AU_COFFRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ENVOI_AU_COFFRE bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LIBELLE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LIBELLE_SOURCE varchar(max) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_PARAMETRE_GENERATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_PARAMETRE_GENERATION varchar(max) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_GENERATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_GENERATION varchar(32) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_DOCUMENT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_DOCUMENT varchar(15) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_MAQUETTE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_MAQUETTE varchar(40) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NOMBRE_EXEMPLAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NOMBRE_EXEMPLAIRE smallint NULL;
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES)
    VALUES (''CITATION'', ''Citation par huissier'', ''S'', 0);
-- A : hors nature INJ17 (1706014, sans nature) ; B : nature INJ17 seule (1706011) ; C : nature REF17 seule (1706012), a un destinataire
-- demandeur (« D ») que la V3 ne reprend pas : la citation de 1706012 est refusee (bloc 6).
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI, CEPED_CONDITION) VALUES
    (1706801, ''CITATION'', ''I'', ''CITATION17A'', ''H,CFEC'', ''-NAINJ17''), (1706802, ''CITATION'', ''I'', ''CITATION17B'', ''H,CFEC'', ''+NAINJ17''),
    (1706803, ''CITATION'', ''I'', ''CITATION17C'', ''D,LRAR'', ''+NAREF17'');
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_CODE_DOCUMENT, PRMED_IMPRESSION) VALUES
    (''CITATION17A'', ''LETTRE HUISS 17A'', ''<PARAMETRES AFFICHER_AVANT_IMPRESSION="1" AGRAFAGE="0" CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="CIT17A" CODE_PROCESSUS="EDIT_EPI" GROUPAGE_AUTOMATIQUE="0" HAS_OBSERVATION="0" IMPRESSION="1" LIBELLE_DOCUMENT="LETTRE HUISS 17A" NE_PAS_GENERER="0" NOMBRE_EXEMPLAIRES="2" NON_SUPPRESSIBLE="0" READ_ONLY="0" RECTO_VERSO="1" TYPE_GENERATION="FUSION_RIG" TYPE_PAPIER="NORMAL" />'', 2, 0, NULL, 1),
    (''CITATION17B'', ''LETTRE HUISS 17B'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="CIT17B" CODE_PROCESSUS="EDIT_EPI" IMPRESSION="1" LIBELLE_DOCUMENT="LETTRE HUISS 17B" NOMBRE_EXEMPLAIRES="1" TYPE_GENERATION="FUSION_RIG" />'', 1, 0, ''NOTIF'', 1),
    (''CITATION17C'', ''LETTRE DEMANDEUR 17C'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="LETTRE DEMANDEUR 17C" />'', 1, 0, NULL, 1),
    (''LOT1_KBISXML_1_PDF'', ''KBIS'', ''<PARAMETRES CODE_MAQUETTE="KBIS17" LIBELLE_DOCUMENT="Extrait Kbis" NOMBRE_EXEMPLAIRES="1" />'', 1, 0, NULL, 1);
-- Les huissiers (type H) : H17COF a un coffre, H17SIM non (lettre simple), H17INA est inactif (jamais destinataire), H17FUT a un coffre
-- qui ne demarre que dans un an (NomCoffre vide : lettre simple). Lignes vues aussi par PROC_GDEST_INST (lu sans filtre, ajoutees a
-- son .attendu).
INSERT INTO v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE, DTINS_LIBELLE, DTINS_BLOC_ADRESSE, DTINS_TYPE, DTINS_ADRESSE_MAIL, DTINS_NOM_COFFRE,
    DTINS_DATE_DEMARRAGE_COFFRE, DTINS_ACTIF) VALUES
    (''H17COF'', ''SCP HUISSIER COFFRE'', ''1 rue du Coffre 38000 Grenoble'', ''H'', ''coffre@exemple.test'', ''COFFRE_H17'', NULL, 1),
    (''H17SIM'', ''SCP HUISSIER SIMPLE'', ''2 rue Simple 38000 Grenoble'', ''H'', NULL, NULL, NULL, 1),
    (''H17INA'', ''SCP HUISSIER INACTIF'', ''3 rue Fermee 38000 Grenoble'', ''H'', NULL, ''COFFRE_INA'', NULL, 0),
    (''H17FUT'', ''SCP HUISSIER FUTUR'', ''4 rue Future 38000 Grenoble'', ''H'', NULL, ''COFFRE_FUT'', DATEADD(year, 1, @aujourdhui), 1);
UPDATE jeu.InstanceV2 SET INSTN_NATURE_AFFAIRE = ''INJ17'' WHERE INSTN_ID_INSTN = 1706011;
UPDATE jeu.InstanceV2 SET INSTN_NATURE_AFFAIRE = ''REF17'' WHERE INSTN_ID_INSTN = 1706012;
UPDATE jeu.InstanceV2 SET INSTN_NUMERO_SOURCE = ''I'' + CAST(INSTN_ID_INSTN AS varchar(10)) WHERE INSTN_ID_INSTN BETWEEN 1706011 AND 1706020;
INSERT INTO jeu.IntervenantHabituelV2 (INTRPR_ID_INTRPR, INTRPR_CIVILITE, INTRPR_NOM, INTRPR_QUALIF_PROFESSION, INTRPR_ABREGE) VALUES (1706901, ''ME'', ''HUISSIER BANC'', ''HUI'', ''HUIB'');',
    N'@aujourdhui datetime', @aujourdhui;

-- LA FACTURE DE LA CITATION (lot 16 du plan-0b5d53ce, 04/12/2026 ; EcrivainConvocations.cs, en-tete LA FACTURE ; OPE_CITATIONS.cs:
-- 214-238, :286-304, :461-489). Le parametrage de RIG_DEV (lu le 04/12/2026) : CEP_ARTICLE CITATION / I / 21-INJCIT, titre corresponde
-- en 24-INJCIT du 01/05/2024 et en 26-INJCIT du 02/03/2026, compose de 24-35, 24-12 et 24-902 ; la citation 2026OP00960 (saisine du
-- 27/02/2026) facturee 24-INJCIT + sa composition. Ici la condition « +NAFAC17 » (nature FAC17) reserve l'article aux trois instances
-- ci-dessous : les citations des blocs 1 a 8 (natures INJ17, REF17, aucune) restent sans article. Cabinet 1706106 du 15/08/2001, hors de
-- toute fenetre et de toute recherche : ces instances ne sont jouees que par les gestes (identifiants de ligne).
--   1706021 (2026J17621) : diligence 1706703 NON tarifee, action 1706722, dossier 1706732 et son premier dirigeant representant legal
--     vivant 1706782 (GER17, rang 2 -- le rang 1 est supprime, le rang 0 un commissaire aux comptes : ecartes, jumeaux) ; partie
--     defenderesse a l'adresse 1706501, sans client : le client divers est cree, la facture emise ;
--   1706022 (2026J17622) : diligence 1706704 non tarifee, dossier 1706733 SANS dirigeant : la citation est refusee (1er dirigeant) ;
--   1706023 (2026J17623) : diligence 1706705 TARIFEE, sans action ni dossier : ni controle ni edition, les articles sont tarifes.
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, TypeSpecial, ValeurSpecial) VALUES
    (1706501, '1', NULL, NULL, 'rue de la Citation', '38000', 'GRENOBLE', 'FRA', NULL, NULL),
    (1706502, '6', NULL, NULL, 'Rue Martin Luther King', '38400', 'SAINT-MARTIN-D''HERES', 'FRA', NULL, NULL),
    (1706503, '3', NULL, NULL, 'rue du Tarif', '38000', 'GRENOBLE', 'FRA', NULL, NULL);
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1706732, 'Morale'), (1706733, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (1706732, 1706732, '517067320', NULL, N'CITATION FACTUREE SAS'), (1706733, 1706733, '517067330', NULL, N'CITATION SANS DIRIGEANT SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (1706732, 1706732, 'B1', '2001B17632', '517067320', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0),
    (1706733, 1706733, 'B1', '2001B17633', '517067330', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdDepot, CodeProcessus, EtatAction) VALUES
    (1706722, 1706732, NULL, 'CONVOC', '2'), (1706723, 1706733, NULL, 'CONVOC', '2');
SET IDENTITY_INSERT rcs.Action OFF;
EXEC sp_executesql N'
INSERT INTO jeu.Affaire (Id, CreeLe) VALUES (1706951, ''20260227''), (1706952, ''20260227''), (1706953, ''20260227''), (1706954, ''20260227'');
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_ID_AFFRE, INSTN_DATE_SAISINE_GREFFE, INSTN_NATURE_AFFAIRE,
    INSTN_NUMERO_SOURCE, INSTN_NUM_REP_GENERAL) VALUES
    (1706021, ''2026J17621'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # CITATION FACTUREE SAS'', 1706951, ''20260227'', ''FAC17'',
     ''17060210-0000-0000-0000-000000000021'', ''2026170621''),
    (1706022, ''2026J17622'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # CITATION SANS DIRIGEANT SAS'', 1706952, ''20260227'', ''FAC17'',
     ''17060220-0000-0000-0000-000000000022'', ''2026170622''),
    (1706023, ''2026J17623'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # CITATION TARIFEE SARL'', 1706953, ''20260227'', ''FAC17'',
     ''17060230-0000-0000-0000-000000000023'', ''2026170623'');
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, IdJuge, TypeAudience) VALUES (1706106, 0, ''20010815'', ''10:00'', NULL, ''CAB''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement) VALUES
    (1706221, 1706021, 1, 1706106, ''''), (1706222, 1706022, 1, 1706106, ''''), (1706223, 1706023, 1, 1706106, ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_NUMERO_SOURCE, EVNPR_TEXTE) VALUES
    (1706321, 1706021, 1, ''CONVOC'', ''20010801'', ''S1706321'', NULL), (1706322 + 100, 1706022, 1, ''CONVOC'', ''20010801'', ''S1706422'', NULL),
    (1706323 + 100, 1706023, 1, ''CONVOC'', ''20010801'', ''S1706423'', NULL);
INSERT INTO v2.LRAR_INFOS (LRARI_NUM_LRAR, LRARI_TYPE, LRARI_TYPE_DATE, LRARI_DATE_RECEPTION, LRARI_SLN_CITATION) VALUES
    (''1A170600021'', ''LRAR'', NULL, NULL, 1), (''1A170600022'', ''LRAR'', NULL, NULL, 1), (''1A170600023'', ''LRAR'', NULL, NULL, 1);
INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE, DMNED_DATE_CREATION,
    DMNED_DATE_PRE_EMISSION, DMNED_MODE_ENVOI, DMNED_NUM_LRAR, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE) VALUES
    (1706421, ''E'', N''Convocation'', N''CITATION FACTUREE SAS'', ''20010801'', ''20010801'', 8, ''1A170600021'', ''EVT_PROC'', ''S1706321''),
    (1706422, ''E'', N''Convocation'', N''CITATION SANS DIRIGEANT SAS'', ''20010801'', ''20010801'', 8, ''1A170600022'', ''EVT_PROC'', ''S1706422''),
    (1706423, ''E'', N''Convocation'', N''CITATION TARIFEE SARL'', ''20010801'', ''20010801'', 8, ''1A170600023'', ''EVT_PROC'', ''S1706423'');
SET IDENTITY_INSERT rcs.ParametreDiligence ON; INSERT INTO rcs.ParametreDiligence (Id, EstTarifee) VALUES (1706751, 0), (1706752, 1); SET IDENTITY_INSERT rcs.ParametreDiligence OFF;
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, IdParametreDiligence) VALUES
    (1706703, 1706722, ''CONVOC17'', 1706751), (1706704, 1706723, ''CONVOC17'', 1706751), (1706705, NULL, ''CONVOC17'', 1706752); SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, IdInstance, TypeRelance) VALUES
    (1706621, 1706703, 1, ''20010801'', 1706021, ''S''), (1706622, 1706704, 1, ''20010801'', 1706022, ''S''), (1706623, 1706705, 1, ''20010801'', 1706023, ''S''); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO jeu.PartieNommeeV2 (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_NOM, PRT_QUALIF_PARTIE, PRT_ID_DSRCS, PRT_ID_ADRBS) VALUES
    (1706831, 1706021, 1, ''MR'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', ''D'', NULL, NULL),
    (1706832, 1706021, 2, ''PM'', N''CITATION FACTUREE SAS'', N''CITATION FACTUREE SAS'', ''F'', 1706732, 1706501),
    (1706833, 1706023, 1, ''PM'', N''CITATION TARIFEE SARL'', N''CITATION TARIFEE SARL'', ''F'', NULL, 1706503);
IF NOT EXISTS (SELECT 1 FROM rcs.FonctionDirigeant WHERE Code = ''GER17'')
    INSERT INTO rcs.FonctionDirigeant (Code, Libelle, EstRepresentantLegal) VALUES (''GER17'', ''Gerant lot 16'', 1);
IF NOT EXISTS (SELECT 1 FROM rcs.FonctionDirigeant WHERE Code = ''CAC17'')
    INSERT INTO rcs.FonctionDirigeant (Code, Libelle, EstRepresentantLegal) VALUES (''CAC17'', ''Commissaire lot 16'', 0);
IF NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = ''MR'') INSERT INTO ref.Civilite (Code, LibelleAbrege) VALUES (''MR'', ''M.'');
UPDATE ref.Civilite SET LibelleAbrege = ''M.'' WHERE Code = ''MR'' AND LibelleAbrege IS NULL;
INSERT INTO jeu.Dirigeant (Id, IdDossier, Ordre, EstSupprime, Fonction, IdAdresse) VALUES
    (1706780, 1706732, 0, 0, ''CAC17'', 1706501), (1706781, 1706732, 1, 1, ''GER17'', 1706501), (1706782, 1706732, 2, 0, ''GER17'', 1706502);
INSERT INTO jeu.DirigeantPhysique (Id, Civilite, Patronyme, NomUsage, Prenom) VALUES
    (1706780, ''MR'', ''COMMISSAIRE'', ''COMMISSAIRE'', ''Paul''), (1706781, ''MR'', ''ANCIEN'', ''ANCIEN'', ''Jean''),
    (1706782, ''MR'', ''BOUZRIBA'', ''BOUZRIBA'', ''Driss'');
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES
    (1706861, ''21-INJCIT'', N''Citation d''''une injonction de faire sur ordonnance'', 0, ''TI'', ''20210318'', ''A'', 2300191),
    (1706862, ''24-INJCIT'', N''Citation d''''une injonction de faire sur ordonnance'', 0, ''TI'', ''20230101'', ''A'', 2300191),
    (1706863, ''24-35'', N''Diligences relatives à la notification des jugements'', 6.36, ''PR'', ''20230101'', ''A'', 2300191),
    (1706864, ''24-12'', N''Copie certifiée conforme d''''une ordonnance'', 2.13, ''PR'', ''20230101'', ''A'', 2300191),
    (1706865, ''24-902'', N''Remise par voie électronique sécurisée'', 1.60, ''PR'', ''20230101'', ''A'', 2300191);
SET IDENTITY_INSERT fac.Article OFF;
INSERT INTO fac.ArticleComposant (IdArticle, IdArticleCompris, Quantite) VALUES (1706862, 1706864, 1), (1706862, 1706863, 1), (1706862, 1706865, 1);
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticleRemplace, CodeArticle, DateDebut, Regroupement, IdPeriodeTarif) VALUES
    (1706871, ''21-INJCIT'', ''24-INJCIT'', ''20240501'', ''R-INJCIT'', 5), (1706872, ''24-INJCIT'', ''26-INJCIT'', ''20260302'', ''R-INJCIT'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
INSERT INTO pcol.TypeEvenement (Code, EstActif) SELECT t.c, 0 FROM (VALUES (''CITATION'')) AS t (c) WHERE NOT EXISTS (SELECT 1 FROM pcol.TypeEvenement AS x WHERE x.Code = t.c);
SET IDENTITY_INSERT fac.ArticleParEvenement ON;
INSERT INTO fac.ArticleParEvenement (Id, TypeEvenement, Famille, CodeArticle, Nombre, Condition, Ordre) VALUES
    (1706851, ''CITATION'', ''I'', ''21-INJCIT'', ''1'', ''+NAFAC17'', 1), (1706852, ''CITATION'', ''I'', ''ART17H'', ''1'', ''+NAFAC18'', 2);
SET IDENTITY_INSERT fac.ArticleParEvenement OFF;
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_CODE_DOCUMENT, PRMED_IMPRESSION)
SELECT ''LOT2_FACTURE'', ''Facture pour impression en mode LOT2'', ''<PARAMETRES NON_SUPPRESSIBLE="0" GROUPAGE_AUTOMATIQUE="0" NE_PAS_GENERER="0" AGRAFAGE="0" READ_ONLY="0" LIBELLE_DOCUMENT="Facture" AFFICHER_AVANT_IMPRESSION="0" IMPRESSION="1" NOMBRE_EXEMPLAIRES="1" TYPE_GENERATION="RIG_LOT_UN" RECTO_VERSO="0" CODE_MAQUETTE="FACT_3_IMP" CODE_PROCESSUS="FACT" />'', 1, 0, NULL, 1
WHERE NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''LOT2_FACTURE'');';

-- LA FACTURE QUI ECHOUE (lot 55 du plan-0b5d53ce, 12/12/2026 ; GenererFacture, OPE_CITATIONS.cs:218-243) : 1706024 (2026J17624), comme
-- 1706023 (diligence TARIFEE, sans dossier, partie defenderesse a l'adresse 1706504, sans client) mais de nature FAC18, dont l'article
-- ART17H (PROC_RETAUD.sql) est un debours, ni PR ni TI : ConvertArticleDataToArticleUtilise leve, RIG v2 cite quand meme et envoie
-- « Erreur création facture GCONV » a la hotline (catch, :237-243). Un article ABSENT des tarifs, lui, est saute sans facture ni courriel
-- (CreateArticles : Article.GetArticle) -- essaye au lot 55. Avant PCOL-009, la cause etait une instance sans affaire, que le modele n'admet plus.
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, TypeSpecial, ValeurSpecial) VALUES
    (1706504, '4', NULL, NULL, 'rue du Debours', '38000', 'GRENOBLE', 'FRA', NULL, NULL);
SET IDENTITY_INSERT rcs.Adresse OFF;
EXEC sp_executesql N'
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_ID_AFFRE, INSTN_DATE_SAISINE_GREFFE, INSTN_NATURE_AFFAIRE,
    INSTN_NUMERO_SOURCE, INSTN_NUM_REP_GENERAL) VALUES
    (1706024, ''2026J17624'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # CITATION AU DEBOURS SARL'', 1706954, ''20260227'', ''FAC18'',
     ''17060240-0000-0000-0000-000000000024'', ''2026170624'');
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement) VALUES (1706224, 1706024, 1, 1706106, ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_NUMERO_SOURCE, EVNPR_TEXTE) VALUES
    (1706424, 1706024, 1, ''CONVOC'', ''20010801'', ''S1706424'', NULL);
INSERT INTO v2.LRAR_INFOS (LRARI_NUM_LRAR, LRARI_TYPE, LRARI_TYPE_DATE, LRARI_DATE_RECEPTION, LRARI_SLN_CITATION) VALUES (''1A170600024'', ''LRAR'', NULL, NULL, 1);
INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE, DMNED_DATE_CREATION,
    DMNED_DATE_PRE_EMISSION, DMNED_MODE_ENVOI, DMNED_NUM_LRAR, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE) VALUES
    (1706424, ''E'', N''Convocation'', N''CITATION AU DEBOURS SARL'', ''20010801'', ''20010801'', 8, ''1A170600024'', ''EVT_PROC'', ''S1706424'');
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, IdParametreDiligence) VALUES (1706706, NULL, ''CONVOC17'', 1706752); SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, IdInstance, TypeRelance) VALUES (1706624, 1706706, 1, ''20010801'', 1706024, ''S''); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO jeu.PartieNommeeV2 (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_NOM, PRT_QUALIF_PARTIE, PRT_ID_DSRCS, PRT_ID_ADRBS) VALUES
    (1706834, 1706024, 1, ''PM'', N''CITATION AU DEBOURS SARL'', N''CITATION AU DEBOURS SARL'', ''F'', NULL, 1706504);';

-- LE RETRAIT DU ROLE (lot 24 du plan-30d57fd7) : la diligence tarifee 1706752 designe OPRET17 ; 1706024 en porte la decision (masquee, sauf demande), 1706023
-- n'en a pas et 1706022 porte ce type sans diligence qui le designe (jumeaux) : PROC_GCONV.recherches.
EXEC sp_executesql N'
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_ACCEPTE) VALUES (''OPRET17'', ''Ordonnance de retrait du role (banc)'', 0);
UPDATE rcs.ParametreDiligence SET RetraitRoleOrdonnanceDepot = ''OPRET17'' WHERE Id = 1706752;
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_TYPE_DECISION, DCJDC_DATE) VALUES
    (1706024, 1706024, 1, ''OPRET17'', ''20010903''), (1706022, 1706022, 1, ''OPRET17'', ''20010903'');';
