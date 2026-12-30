-- Jeu de LecteurRetourAudience et EcrivainRetourAudience (« Retour d'audience », PROC_RETAUD), lot 7 du plan « RIG v3 100 %
-- fonctionnel » (plan-676a4b19). Identifiants 1 700 xxx (lot 7), roles 2026x17xxx. Les instances n'ont PAS de code affaire :
-- elles restent hors des listes d'instances des autres lots (MJUD, JOIN, XLIEN... joignent CODE_AFFAIRE).
-- Les tables V2 lues, aux types de RIG_DEV (Source\BaseDeDonnees\RigDatabase\dbo\Tables\*.sql de RigApplication), seulement les
-- colonnes lues ou ecrites. Une table deja creee par un jeu joue avant recoit les colonnes qui lui manquent (nullables, ou avec
-- un DEFAULT : d'autres jeux y inserent sans elles), et les lignes passent par sp_executesql (une colonne ajoutee dans ce lot
-- d'instructions n'existe pas encore quand SQL Server le compile). PAS d'IDENTITY : les jeux inserent leurs identifiants.
-- Ce qui est retenu ou ecarte, et pourquoi : PROC_RETAUD.attendu ; recherches : PROC_RETAUD.recherches ; gestes : PROC_RETAUD.gestes.
IF OBJECT_ID(N'v2.INSTANCE') IS NULL
    CREATE TABLE v2.INSTANCE (INSTN_ID_INSTN int NOT NULL PRIMARY KEY, INSTN_NUM_ROLE varchar(11) NULL, INSTN_NOM_COURANT varchar(250) NULL);
IF COL_LENGTH('v2.INSTANCE', 'INSTN_TYPE_INSTANCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_TYPE_INSTANCE varchar(2) NULL;
IF OBJECT_ID(N'v2.TYPE_CLASSEMENT') IS NULL
    CREATE TABLE v2.TYPE_CLASSEMENT (R_TYPECLASSE_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPECLASSE_LIBELLE_ECRAN varchar(35) NOT NULL,
        R_TYPECLASSE_PRONONCE bit NOT NULL DEFAULT (0));
IF OBJECT_ID(N'v2.CODE_PLUMITIF') IS NULL
    CREATE TABLE v2.CODE_PLUMITIF (R_CODEPLUMIT_VALEUR varchar(16) NOT NULL PRIMARY KEY, R_CODEPLUMIT_LIBELLE_ECRAN varchar(35) NOT NULL,
        R_CODEPLUMIT_UTILISABLE_SAISIE bit NOT NULL DEFAULT (1), R_CODEPLUMIT_CODE_EVE_PRO varchar(10) NULL, R_CODEPLUMIT_AVEC_AUDIENCE varchar(1) NULL,
        R_CODEPLUMIT_TYPE_CLASSEMENT varchar(5) NULL, R_CODEPLUMIT_DELIBERE bit NOT NULL DEFAULT (0), R_CODEPLUMIT_PRONONCE bit NOT NULL DEFAULT (0),
        R_CODEPLUMIT_CHAMBRE varchar(5) NULL, R_CODEPLUMIT_DELIBERE_REPOUSSE bit NOT NULL DEFAULT (0), R_CODEPLUMIT_RENVOI bit NOT NULL DEFAULT (0),
        R_CODEPLUMIT_COMPATIBLE_OP bit NOT NULL DEFAULT (0), R_CODEPLUMIT_COMPATIBLE_JC bit NOT NULL DEFAULT (0),
        R_CODEPLUMIT_COMPATIBLE_CX bit NOT NULL DEFAULT (0), R_CODEPLUMIT_COMPATIBLE_REF bit NOT NULL DEFAULT (0),
        R_CODEPLUMIT_COMPATIBLE_PC bit NOT NULL DEFAULT (0), R_CODEPLUMIT_COMPATIBLE_PRV bit NOT NULL DEFAULT (0));
IF OBJECT_ID(N'v2.JUGE') IS NULL
    CREATE TABLE v2.JUGE (JUG_ID_JUG int NOT NULL PRIMARY KEY, JUG_CIVILITE varchar(7) NOT NULL, JUG_NOM varchar(35) NOT NULL, JUG_PRENOM varchar(20) NULL);
IF COL_LENGTH('v2.JUGE', 'JUG_ACTIF') IS NULL ALTER TABLE v2.JUGE ADD JUG_ACTIF bit NOT NULL DEFAULT (1);
IF OBJECT_ID(N'v2.COMPOSITION') IS NULL
    CREATE TABLE v2.COMPOSITION (CMPST_ID_CMAUD int NOT NULL PRIMARY KEY, CMPST_ID_ADNC int NOT NULL, CMPST_NUM_ORDRE smallint NOT NULL,
        CMPST_ID_PRTRP int NULL, CMPST_ID_GRASS int NOT NULL, CMPST_ID_PRQTR int NULL, CMPST_PAR_DEFAUT bit NOT NULL);
-- La fiche d'une affaire depliee (FichesAudienceV2.cs, la grille de RIG v2 OPE_LIST_APPEL_AFFAIRE.cs:561-592), lue aussi par PROC_MPCS :
-- enrolement et affaire de l'instance, minute et modele de jugement (DOCUMENT_DOSSIER.sql:6-8), solde (ARTICLE_UTILISE.sql:2-9).
-- fix-ok: mesure du 27/11/2026 (banc reuni avec main) -- ce jeu, joue avant PROC_XPILOTAGE.sql et PROC_XXAFF.sql, creait
-- ARTICLE_UTILISE avec moins de colonnes : leur CREATE etait saute et leurs INSERT tombaient (« Invalid column name
-- 'ARTUT_CODE_ARTICLE' »). La table est creee ici EXACTEMENT comme PROC_XPILOTAGE.sql la cree (colonnes nullables).
IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_ENROLEMENT') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_ENROLEMENT datetime NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_AFFRE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_AFFRE int NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_APPAF_PRONONCER') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_APPAF_PRONONCER int NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_NUM_REPERTOIRE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_NUM_REPERTOIRE varchar(10) NULL;
IF OBJECT_ID(N'v2.DOCUMENT_DOSSIER') IS NULL
    CREATE TABLE v2.DOCUMENT_DOSSIER (DCMDS_ID_DCMDS int NOT NULL PRIMARY KEY, DCMDS_VALEUR_ID_METIER int NULL);
IF COL_LENGTH('v2.DOCUMENT_DOSSIER', 'DCMDS_CODE_ENTITE') IS NULL ALTER TABLE v2.DOCUMENT_DOSSIER ADD DCMDS_CODE_ENTITE varchar(16) NULL;
IF COL_LENGTH('v2.DOCUMENT_DOSSIER', 'DCMDS_CODE_MODELE_DOCUMENT') IS NULL ALTER TABLE v2.DOCUMENT_DOSSIER ADD DCMDS_CODE_MODELE_DOCUMENT varchar(30) NULL;
IF OBJECT_ID(N'v2.ARTICLE_UTILISE') IS NULL
    CREATE TABLE v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT int NOT NULL PRIMARY KEY, ARTUT_ID_AFFRE int NULL, ARTUT_MONTANT_TTC money NOT NULL,
        ARTUT_ID_INSTN int NULL, ARTUT_ID_CLIEN int NULL, ARTUT_CODE_ARTICLE varchar(32) NULL, ARTUT_PRIX_UHT money NULL,
        ARTUT_QUANTITE smallint NULL, ARTUT_MONTANT_INPI money NULL, ARTUT_MONTANT_BODACC money NULL, ARTUT_MONTANT_AUTRE money NULL,
        ARTUT_DATE_CREATION datetime NULL);
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_ID_CLIEN') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_ID_CLIEN int NULL;

-- Les references. TC17 classement ordinaire, TC17P prononce. Codes plumitif : J (jugement rendu, CX) et O (ordonnance rendue, PC
-- et REF), prononces ; J porte l'evenement EV17J. R17 renvoi a l'audience de la meme chambre (« = »), classement TC17 ; R17S
-- renvoi sans prochain appel ; D17 delibere (pas un renvoi) ; R17X renvoi NON utilisable en saisie ; R17P renvoi PRONONCE, sans
-- prochain appel : il ouvre l'etape decision (OPE_RESULTAT.cs:472-473). Types de decision : JGT17R en saisie, JGT17X hors saisie
-- (TYPE_DECISION et DECISION_JUDICIAIRE sont creees par les jeux joues avant, leurs colonnes ecrites par PROC_MPCS.sql). Chambres :
-- C17 avec composition obligatoire, C17B sans.
-- fix-ok: controle du lot 7 (26/11/2026) -- le jeu n'avait aucun code de renvoi ouvrant l'etape decision ni aucun type de decision :
-- la decision du renvoi (PROC_MJUDS.cs:1186-1193) n'etait pas jouable ; un seul ajout (codes, types, audience, appels, decision). La fenetre de recherche : INTERV_AUD_DATE_MIN_RETAUD = 10 (au lieu de 14) ;
-- INTERV_AUD_DATE_MAX_RETAUD absent : 0 par defaut. Les reglages PARAMETRAGE de RIG v2 sont repris dans soc.Reglage (SOC-003).
EXEC sp_executesql N'
INSERT INTO v2.TYPE_CLASSEMENT (R_TYPECLASSE_VALEUR, R_TYPECLASSE_LIBELLE_ECRAN, R_TYPECLASSE_PRONONCE) VALUES
    (''TC17'', ''Classement du banc'', 0), (''TC17P'', ''Prononcé du banc'', 1);
INSERT INTO v2.CODE_PLUMITIF (R_CODEPLUMIT_VALEUR, R_CODEPLUMIT_LIBELLE_ECRAN, R_CODEPLUMIT_UTILISABLE_SAISIE, R_CODEPLUMIT_CODE_EVE_PRO,
    R_CODEPLUMIT_AVEC_AUDIENCE, R_CODEPLUMIT_TYPE_CLASSEMENT, R_CODEPLUMIT_PRONONCE, R_CODEPLUMIT_CHAMBRE, R_CODEPLUMIT_RENVOI,
    R_CODEPLUMIT_DELIBERE, R_CODEPLUMIT_COMPATIBLE_CX, R_CODEPLUMIT_COMPATIBLE_PC, R_CODEPLUMIT_COMPATIBLE_REF) VALUES
    (''J'', ''Jugement rendu'', 1, ''EV17J'', NULL, NULL, 1, NULL, 0, 0, 1, 0, 0),
    (''O'', ''Ordonnance rendue'', 1, NULL, NULL, NULL, 1, NULL, 0, 0, 0, 1, 1),
    (''R17'', ''Renvoi du banc'', 1, NULL, ''1'', ''TC17'', 0, ''='', 1, 0, 1, 1, 0),
    (''R17S'', ''Renvoi sans audience'', 1, NULL, NULL, NULL, 0, NULL, 1, 0, 1, 1, 0),
    (''D17'', ''Délibéré du banc'', 1, NULL, ''1'', ''TC17P'', 0, NULL, 0, 1, 1, 1, 0),
    (''R17X'', ''Renvoi hors saisie'', 0, NULL, ''1'', ''TC17'', 0, NULL, 1, 0, 1, 1, 0),
    (''R17P'', ''Renvoi prononcé'', 1, NULL, NULL, NULL, 1, NULL, 1, 0, 1, 1, 0);
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_UTILISABLE_SAISIE) VALUES
    (''JGT17R'', ''Jugement de renvoi du banc'', 1), (''JGT17X'', ''Jugement hors saisie du banc'', 0);
-- La chambre C17 (« Première du banc », avec composition) est celle de PROC_MPCS.sql, joue avant.
INSERT INTO pcol.Chambre (Code, Libelle, AComposition) VALUES (''C17B'', ''Sans composition'', 0);
INSERT INTO pcol.Section (Code, Libelle) VALUES (''S17'', ''Commerciale'');
INSERT INTO v2.JUGE (JUG_ID_JUG, JUG_CIVILITE, JUG_NOM, JUG_PRENOM, JUG_ACTIF) VALUES (1700301, ''MR'', ''JUGEBANC'', ''Paul'', 1);
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES)
    VALUES (''EV17J'', ''Jugement du banc'', ''S'', 0);
INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES (''INTERV_AUD_DATE_MIN_RETAUD'', ''Jours avant (banc)'', ''10'');';

-- Les instances : type 07 (CX), 08 (PC), IP (jamais compatible : CODE_PLUMITIF.cs:84-85).
EXEC sp_executesql N'
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE) VALUES
    (1700001, ''2026J17001'', ''ALPHA AUD c/ BETA AUD'', ''07''), (1700002, ''2026J17002'', ''GAMMA AUD'', ''07''),
    (1700003, ''2026J17003'', ''DELTA AUD'', ''07''), (1700004, ''2026J17004'', ''EPSILON AUD'', ''07''),
    (1700005, ''2026J17005'', ''ZETA AUD'', ''07''), (1700007, ''2026J17007'', ''IOTA AUD'', ''07''),
    (1700008, ''2026J17008'', ''KAPPA AUD'', ''07''), (1700009, ''2026J17009'', ''LAMBDA AUD'', ''07''),
    (1700011, ''2026J17011'', ''OMEGA AUD c/ PSI AUD'', ''07''), (1700012, ''2026P17012'', ''PC AUD'', ''08''),
    (1700013, ''2026I17013'', ''INJONCTION AUD'', ''IP''), (1700014, ''2026J17014'', ''RENVOI AUD'', ''07''),
    (1700015, ''2026J17015'', ''TRAITEE AUD'', ''07''), (1700016, ''2026J17016'', ''SANS COMPO AUD'', ''07''),
    (1700017, ''2026J17017'', ''CHAMBRE LIBRE AUD'', ''07''), (1700018, ''2026J17018'', ''CABINET AUD'', ''07''),
    (1700019, ''2026J17019'', ''DECISION AUD'', ''07''), (1700020, ''2026J17020'', ''DELIBEREE AUD'', ''07'');';

-- Les audiences de la FENETRE (dates relatives au jour du banc) : 1700101 a J-10 (borne retenue ; jumeau ecarte : 1700102 a
-- J-11), 1700103 aujourd'hui sans heure, en section (borne retenue ; jumeau ecarte : 1700104 a J+1), 1700105 un CABINET a J-2
-- (ecarte en mode audience ; retenu par le critere Mode = Cabinet). Puis les audiences FIXES des recherches et des gestes (2001) :
-- 1700110 le 15/03/2001 composee, 1700111 le 12/04/2001 (cible du renvoi, une composition), 1700112 le 16/03/2001 chambre C17
-- SANS composition, 1700113 le 16/03/2001 chambre C17B (sans composition, permise), 1700114 et 1700115 le 10/05/2001 (deux
-- audiences le meme jour), 1700116 un cabinet le 15/03/2001, 1700117 le 22/03/2001 chambre C17B (renvoi avec decision, hors de
-- toute recherche).
EXEC sp_executesql N'
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, Chambre, Section, IdJuge, TypeAudience) VALUES
    (1700101, 1, DATEADD(day, -10, @aujourdhui), ''09:00'', ''C17'', NULL, NULL, ''AUD''),
    (1700102, 1, DATEADD(day, -11, @aujourdhui), ''09:00'', ''C17'', NULL, NULL, ''AUD''),
    (1700103, 1, @aujourdhui, NULL, ''C17B'', ''S17'', NULL, ''AUD''),
    (1700104, 1, DATEADD(day, 1, @aujourdhui), ''09:00'', ''C17'', NULL, NULL, ''AUD''),
    (1700105, 0, DATEADD(day, -2, @aujourdhui), ''10:00'', NULL, NULL, 1700301, ''CAB''),
    (1700110, 1, ''20010315'', ''09:00'', ''C17'', NULL, NULL, ''AUD''), (1700111, 1, ''20010412'', ''09:00'', ''C17'', NULL, NULL, ''AUD''),
    (1700112, 1, ''20010316'', ''09:00'', ''C17'', NULL, NULL, ''AUD''), (1700113, 1, ''20010316'', ''14:00'', ''C17B'', NULL, NULL, ''AUD''),
    (1700114, 1, ''20010510'', ''09:00'', ''C17'', NULL, NULL, ''AUD''), (1700115, 1, ''20010510'', ''14:00'', ''C17'', NULL, NULL, ''AUD''),
    (1700116, 0, ''20010315'', ''11:00'', NULL, NULL, 1700301, ''CAB''), (1700117, 1, ''20010322'', ''09:00'', ''C17B'', NULL, NULL, ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
INSERT INTO v2.COMPOSITION (CMPST_ID_CMAUD, CMPST_ID_ADNC, CMPST_NUM_ORDRE, CMPST_ID_GRASS, CMPST_PAR_DEFAUT) VALUES
    (1700201, 1700101, 1, 1700401, 1), (1700203, 1700110, 1, 1700401, 1), (1700204, 1700111, 1, 1700401, 1);', N'@aujourdhui datetime', @aujourdhui;

-- Les appels d'affaire. Fenetre : 1700501 prononce non traite (avec un prochain appel a J+1 : 1700509), 1700502 traite (R17S),
-- 1700503 non traite, 1700504 traite avec une publicite en attente (prononcer), 1700506 non traite (audience du jour), 1700505
-- et 1700507 hors fenetre, 1700508 au cabinet. 2001 : 1700511 (CX), 1700512 (PC), 1700513 (IP) prononces non traites, 1700514
-- non traite non prononce, 1700515 deja traite (J), 1700516 sur l'audience sans composition, 1700517 chambre sans composition,
-- 1700518 au cabinet du 15/03/2001, 1700519 et 1700520 (deja deliberee : sa decision 1700701 porte DCJDC_ID_APPAF_DELIBERER)
-- non traites le 22/03/2001.
EXEC sp_executesql N'
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, IdComposition, TypeClassement,
    NumeroAppel, EtatPreparation, EtatRetour, CodePlumitif) VALUES
    (1700501, 1700001, 1, 1700101, 1700201, ''TC17P'', ''J_1'', ''0'', ''A'', NULL),
    (1700509, 1700001, 2, 1700104, NULL, ''TC17'', NULL, ''0'', ''A'', NULL),
    (1700502, 1700002, 1, 1700101, 1700201, ''TC17'', ''J_2'', ''0'', ''M'', ''R17S''),
    (1700503, 1700003, 1, 1700101, 1700201, ''TC17'', ''J_3'', ''0'', ''A'', NULL),
    (1700504, 1700004, 1, 1700101, 1700201, ''TC17P'', ''J_4'', ''0'', ''P'', ''J''),
    (1705501, 1705001, 1, 1700101, NULL, ''TC17'', ''J_5'', ''0'', ''A'', NULL), (1705502, 1705002, 1, 1700101, NULL, ''TC17P'', ''J_6'', ''0'', ''P'', ''J''),
    (1700505, 1700007, 1, 1700102, NULL, ''TC17'', ''J_1'', ''0'', ''A'', NULL),
    (1700506, 1700005, 1, 1700103, NULL, ''TC17'', NULL, ''0'', ''A'', NULL),
    (1700507, 1700009, 1, 1700104, NULL, ''TC17'', NULL, ''0'', ''A'', NULL),
    (1700508, 1700008, 1, 1700105, NULL, ''TC17'', NULL, ''0'', ''A'', NULL),
    (1700511, 1700011, 1, 1700110, 1700203, ''TC17P'', ''J_1'', ''0'', ''A'', NULL),
    (1700512, 1700012, 1, 1700110, 1700203, ''TC17P'', ''J_2'', ''0'', ''A'', NULL),
    (1700513, 1700013, 1, 1700110, 1700203, ''TC17P'', ''J_3'', ''0'', ''A'', NULL),
    (1700514, 1700014, 1, 1700110, 1700203, ''TC17'', ''J_4'', ''0'', ''A'', NULL),
    (1700515, 1700015, 1, 1700110, 1700203, ''TC17'', ''J_5'', ''0'', ''P'', ''J''),
    (1700516, 1700016, 1, 1700112, NULL, ''TC17P'', ''J_1'', ''0'', ''A'', NULL),
    (1700517, 1700017, 1, 1700113, NULL, ''TC17'', ''J_1'', ''0'', ''A'', NULL),
    (1700518, 1700018, 1, 1700116, NULL, ''TC17'', NULL, ''0'', ''A'', NULL),
    (1700519, 1700019, 1, 1700117, NULL, ''TC17'', ''J_1'', ''0'', ''A'', NULL),
    (1700520, 1700020, 1, 1700117, NULL, ''TC17'', ''J_2'', ''0'', ''A'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_TYPE_DECISION, DCJDC_ID_APPAF_DELIBERER) VALUES
    (1700701, 1700020, 1, ''JGT17R'', 1700520);
INSERT INTO jeu.EvenementEnAttenteV2 (EVNPA_ID_EVNPA, EVNPA_ID_APPAF_DELIBERER, EVNPA_ID_APPAF_PRONONCER, EVNPA_DATE_TRAITEMENT, EVNPA_CODE_EVE_PRO)
    VALUES (1700601, 1700504, 1700504, ''20010323'', ''EV17J'');';

-- SECOND CONTROLE DU LOT 7 (26/11/2026) : trois controles de PROC_MJUDS que « Renvoyer » sautait -- le verrou des instances
-- (PROC_MJUDS.cs:210, LockInstances :959-1034, messages :1014-1027), l'appel deja a venir (:1176-1182) et la mesure liee au
-- type de decision (:1499-1509). Sur l'audience 1700117 (22/03/2001, C17B, hors de toute recherche) : 1700021 tenue par la
-- demande en cours 1700801 ; 1700022 deja appelee a l'audience a venir FIXE 1700118 (15/01/2099, AUDNC_DATE > aujourd'hui) ;
-- 1700023 sans appel a venir ; 1700024 pour la decision avec mesure (JGT17M -> EXR17). Le renvoi R17 (« = ») va a l'unique
-- audience C17B du 16/03/2001 (1700113). Les colonnes de DEMANDE, DOSSIER_DEMANDE et de la mesure : celles de PROC_MPCS.sql.
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_TYPE_MESURE_LIE') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_TYPE_MESURE_LIE varchar(5) NULL;
IF OBJECT_ID(N'v2.MESURE') IS NULL
    CREATE TABLE v2.MESURE (MSINS_ID_MSINS int NOT NULL PRIMARY KEY, MSINS_ID_INSTN int NOT NULL, MSINS_ID_DCJDC int NOT NULL, MSINS_NUM_MESURE varchar(11) NULL);
IF COL_LENGTH('v2.MESURE', 'MSINS_TYPE_MESURE') IS NULL ALTER TABLE v2.MESURE ADD MSINS_TYPE_MESURE varchar(5) NULL;
IF COL_LENGTH('v2.MESURE', 'MSINS_NUMERO_SOURCE') IS NULL ALTER TABLE v2.MESURE ADD MSINS_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.MESURE', 'MSINS_NUM_ORDRE') IS NULL ALTER TABLE v2.MESURE ADD MSINS_NUM_ORDRE smallint NULL;
EXEC sp_executesql N'
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_UTILISABLE_SAISIE, R_TYPEDECISI_TYPE_MESURE_LIE) VALUES
    (''JGT17M'', ''Jugement avec mesure du banc'', 1, ''EXR17'');
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE) VALUES
    (1700021, ''2026J17021'', ''TENUE AUD'', ''07''), (1700022, ''2026J17022'', ''DEJA APPELEE AUD'', ''07''),
    (1700023, ''2026J17023'', ''A APPELER AUD'', ''07''), (1700024, ''2026J17024'', ''MESURE AUD'', ''07'');
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, Chambre, Section, IdJuge, TypeAudience) VALUES
    (1700118, 1, ''20990115'', ''09:00'', ''C17B'', NULL, NULL, ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, IdComposition, TypeClassement,
    NumeroAppel, EtatPreparation, EtatRetour, CodePlumitif) VALUES
    (1700521, 1700021, 1, 1700117, NULL, ''TC17'', ''J_3'', ''0'', ''A'', NULL),
    (1700522, 1700022, 1, 1700117, NULL, ''TC17'', ''J_4'', ''0'', ''A'', NULL),
    (1700525, 1700022, 2, 1700118, NULL, ''TC17'', NULL, ''0'', ''A'', NULL),
    (1700523, 1700023, 1, 1700117, NULL, ''TC17'', ''J_5'', ''0'', ''A'', NULL),
    (1700524, 1700024, 1, 1700117, NULL, ''TC17'', ''J_6'', ''0'', ''A'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, NomAgent, CreeLe)
    VALUES (1700801, ''D2617008010'', ''S'', ''MPCS'', 1, ''BANC RETAUD'', ''20010322'');
INSERT INTO jeu.DemandeObjet (IdObjet, IdDemande, Nature, Valeur) VALUES (1700851, 1700801, ''Instance'', ''1700021'');';

-- L'EVENEMENT FUTUR DU RENVOI (relance du lot 7, 26/11/2026) : PROC_MJUDS ecrit l'evenement du code plumitif ET son evenement
-- futur lie (OPE_EVENEMENT.cs:1587-1608, PROC_MJUDS.cs:1557-1576 ; calcul : Serveur\Socle\EcransGeneres\EvenementsProcedureV2.cs).
-- RIG_DEV n'a aucun code de renvoi dont l'evenement porte un futur (mesure du 26/11/2026) : ces codes sont ceux du banc, sur le
-- modele des codes reels qui en portent (1LIJI2NI -> 4SIGJGTL, delai de 6 mois maxi). Colonnes aux types de RIG_DEV
-- (INFORMATION_SCHEMA de SQL-DEV\DEV : delais tinyint, code futur varchar(10), dates datetime, numero source lie varchar(36)).
-- Codes : R17E -> EV17R (futur EV17F, 15 jours maxi) ; R17D -> EV17D (futur EV17F, 1 mois fixe ET 10 jours maxi : la fixe
-- l'emporte, IEntiteJudiciaire.cs:185-190) ; R17N -> EV17N (futur EV17F, aucun delai : aucun futur, :182-184). Aucun n'a de
-- prochain appel. Instances 1700025-1700027, appels 1700526-1700528 a l'audience 1700117 (22/03/2001, C17B, hors de toute
-- recherche) ; 1700025 a deja un evenement (rang 1), son survenu prend le rang 2 et son futur le rang 3.
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES,
    R_CODEEVEPRO_CODE_EVE_PRO_FUTUR, R_CODEEVEPRO_MOIS_DATE_FIXE, R_CODEEVEPRO_JOURS_DATE_MAXI) VALUES
    (''EV17R'', ''Renvoi du banc'', ''1'', 0, ''EV17F'', NULL, 15),
    (''EV17D'', ''Renvoi deux délais du banc'', ''1'', 0, ''EV17F'', 1, 10),
    (''EV17N'', ''Renvoi sans délai du banc'', ''1'', 0, ''EV17F'', NULL, NULL),
    (''EV17F'', ''Conclusions attendues du banc'', ''4'', 0, NULL, NULL, NULL);
INSERT INTO v2.CODE_PLUMITIF (R_CODEPLUMIT_VALEUR, R_CODEPLUMIT_LIBELLE_ECRAN, R_CODEPLUMIT_UTILISABLE_SAISIE, R_CODEPLUMIT_CODE_EVE_PRO,
    R_CODEPLUMIT_AVEC_AUDIENCE, R_CODEPLUMIT_TYPE_CLASSEMENT, R_CODEPLUMIT_PRONONCE, R_CODEPLUMIT_CHAMBRE, R_CODEPLUMIT_RENVOI,
    R_CODEPLUMIT_DELIBERE, R_CODEPLUMIT_COMPATIBLE_CX, R_CODEPLUMIT_COMPATIBLE_PC, R_CODEPLUMIT_COMPATIBLE_REF) VALUES
    (''R17E'', ''Renvoi avec événement'', 1, ''EV17R'', NULL, NULL, 0, NULL, 1, 0, 1, 0, 0),
    (''R17D'', ''Renvoi deux délais'', 1, ''EV17D'', NULL, NULL, 0, NULL, 1, 0, 1, 0, 0),
    (''R17N'', ''Renvoi sans délai'', 1, ''EV17N'', NULL, NULL, 0, NULL, 1, 0, 1, 0, 0);
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE) VALUES
    (1700025, ''2026J17025'', ''FUTUR AUD'', ''07''), (1700026, ''2026J17026'', ''FUTUR FIXE AUD'', ''07''),
    (1700027, ''2026J17027'', ''SANS FUTUR AUD'', ''07'');
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, IdComposition, TypeClassement,
    NumeroAppel, EtatPreparation, EtatRetour, CodePlumitif) VALUES
    (1700526, 1700025, 1, 1700117, NULL, ''TC17'', ''J_7'', ''0'', ''A'', NULL),
    (1700527, 1700026, 1, 1700117, NULL, ''TC17'', ''J_8'', ''0'', ''A'', NULL),
    (1700528, 1700027, 1, 1700117, NULL, ''TC17'', ''J_9'', ''0'', ''A'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE)
    VALUES (1700901, 1700025, 1, ''EV17J'', ''20010115'', 1, 0);';

-- LA FICHE D'UNE AFFAIRE DEPLIEE (controle final du lot 7, 27/11/2026 ; FichesAudienceV2.cs) : les colonnes de la grille de RIG v2
-- que la fiche reprend (OPE_LIST_APPEL_AFFAIRE.cs:584-589).
--   - MODELE ET MINUTE (:584-586) : la decision PRONONCEE a l'appel, jointe (INNER JOIN) a son document REDA_DECI_JUD. 1700504 porte la
--     decision 1700702 et son document 1700704 (modele MOD17, minute 17M0001) : lus. Jumeau ecarte : 1700502 porte la decision
--     prononcee 1700703 SANS document -- ni modele ni minute, comme RIG v2.
--   - SOLDE (:587-589) : ventilations moins articles de l'affaire de l'instance. 1700004 (affaire 1700951) : 100 ventiles, 30 d'articles
--     -> 70.00. Jumeau ecarte : 1700002 (affaire 1700952) porte un article d'un client EN COMPTE (type C, 1700961) -> pas de solde.
-- Les decisions sont sans date ni date prevue : hors des registres (LecteurRegistresJudiciaires, ISNULL(date, prevue) < demain).
EXEC sp_executesql N'
UPDATE v2.INSTANCE SET INSTN_ID_AFFRE = 1700951 WHERE INSTN_ID_INSTN = 1700004;
UPDATE v2.INSTANCE SET INSTN_ID_AFFRE = 1700952 WHERE INSTN_ID_INSTN = 1700002;
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_TYPE_DECISION, DCJDC_ID_APPAF_PRONONCER, DCJDC_NUM_REPERTOIRE) VALUES
    (1700702, 1700004, 1, ''JGT17R'', 1700504, ''17M0001''), (1700703, 1700002, 1, ''JGT17R'', 1700502, ''17M0002'');
INSERT INTO v2.DOCUMENT_DOSSIER (DCMDS_ID_DCMDS, DCMDS_VALEUR_ID_METIER, DCMDS_CODE_ENTITE, DCMDS_CODE_MODELE_DOCUMENT) VALUES
    (1700704, 1700702, ''REDA_DECI_JUD'', ''MOD17'');
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Type, Statut, EstComptePc, EstCompteWeb) VALUES
    (1700961, ''AUD17C'', ''1700961'', ''CLIENT EN COMPTE AUD'', ''C'', ''A'', 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_AFFRE, VENTI_MONTANT) VALUES (1700971, 1700951, 100);
INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_ID_AFFRE, ARTUT_MONTANT_TTC, ARTUT_ID_CLIEN) VALUES
    (1700981, 1700951, 30, NULL), (1700982, 1700952, 30, 1700961);';

-- LA DEMANDE, LA FACTURE ET LES EDITIONS DU RENVOI (troisieme controle du lot 7, 27/11/2026) : PROC_MJUDS cree une demande MJUDS par
-- instance (LockInstances, PROC_MJUDS.cs:986-1004), refuse ici une facture que la V3 ne sait pas faire (DoGenererLesArticles,
-- :744-747) et met dans la file les editions du survenu et de son futur (GenererLesDemandesEdition, :1273-1281 ; EditionsEvenementV2).
-- Les tables des editions et des destinataires : les definitions de PROC_GCONV.sql (joue avant) ; celles des articles : celles de
-- PROC_TARIFS.sql, plus le type, la condition et le nombre de CEP_ARTICLE (aux types de RIG_DEV, nullables).
-- Codes, instances 1700028-1700031, appels 1700529-1700532 a l'audience 1700117 (22/03/2001, C17B, hors de toute recherche), sans
-- prochain appel :
--   - R17V -> EV17V (futur EV17W a 10 jours maxi) : EV17V a l'edition ED17V (document interne seul) et ED17X, vers le demandeur (« D »,
--     non repris) mais sous la condition « +NAZZ17 » que 1700028 ne remplit pas (sautee) ; EV17W a l'edition ED17W (« DI »). 1700028 a
--     une affaire, un repertoire general et une PC : sa demande porte les dossiers 2J et 2P ;
--   - R17A -> EV17A : edition ED17A vers « D;POD;F;POF », les destinataires du renvoi RCAB de RIG_DEV : refuse ;
--   - R17B -> EV17B : l'article ART17B (actif) a facturer : refuse ;
--   - R17C -> EV17C : l'article ART17C en sommeil (Article.GetArticle : statut « A » seul) et un article de MESURE (type « M ») :
--     rien a facturer, le renvoi s'ecrit.
IF OBJECT_ID(N'v2.CEP_EDITION') IS NULL
    CREATE TABLE v2.CEP_EDITION (CEPED_ID_CEPED int NOT NULL PRIMARY KEY, CEPED_CODE_EVE_PRO varchar(10) NOT NULL, CEPED_TYPE_EP varchar(1) NOT NULL,
        CEPED_CODE_EDITION varchar(32) NOT NULL, CEPED_DESTI_MODE_ENVOI varchar(max) NULL);
IF COL_LENGTH('v2.CEP_EDITION', 'CEPED_CONDITION') IS NULL ALTER TABLE v2.CEP_EDITION ADD CEPED_CONDITION varchar(250) NULL;
IF COL_LENGTH('v2.CEP_EDITION', 'CEPED_AUTRE_PARAMETRE') IS NULL ALTER TABLE v2.CEP_EDITION ADD CEPED_AUTRE_PARAMETRE varchar(100) NULL;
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
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_SOURCE varchar(16) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_SOURCE varchar(40) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LIBELLE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LIBELLE_SOURCE varchar(max) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_PARAMETRE_GENERATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_PARAMETRE_GENERATION varchar(max) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_DOCUMENT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_DOCUMENT varchar(15) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_GROUPAGE_AUTOMATIQUE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_GROUPAGE_AUTOMATIQUE bit NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_NUMERO_SOURCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_NATURE_AFFAIRE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NATURE_AFFAIRE varchar(10) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_NAT_AFF_PART') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NAT_AFF_PART varchar(5) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_CODE_ACTE_PROCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_CODE_ACTE_PROCE varchar(3) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_NUM_REP_GENERAL') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NUM_REP_GENERAL varchar(10) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_PRCLL') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_PRCLL int NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_PREVE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_PREVE int NULL;
IF OBJECT_ID(N'v2.ARTICLE') IS NULL
    CREATE TABLE v2.ARTICLE (ARTCL_ID_ARTCL int NOT NULL PRIMARY KEY, ARTCL_CODE_ARTICLE_RIG varchar(18) NOT NULL, ARTCL_LIBELLE varchar(512) NOT NULL,
        ARTCL_PRIX_UHT money NOT NULL, ARTCL_TYPE_ARTICLE varchar(10) NOT NULL, ARTCL_DATE_APPLICATION datetime NOT NULL, ARTCL_STATUT varchar(1) NULL,
        ARTCL_CODE_ARTICLE_GREFFE varchar(18) NOT NULL, ARTCL_ID_ARTCA int NULL);
IF OBJECT_ID(N'v2.CEP_ARTICLE') IS NULL
    CREATE TABLE v2.CEP_ARTICLE (CEPAR_ID_CEPAR int NOT NULL PRIMARY KEY, CEPAR_CODE_EVE_PRO varchar(10) NULL, CEPAR_CODE_ARTICLE varchar(20) NULL,
        CEPAR_NUM_ORDRE smallint NULL);
IF COL_LENGTH('v2.CEP_ARTICLE', 'CEPAR_TYPE_EP') IS NULL ALTER TABLE v2.CEP_ARTICLE ADD CEPAR_TYPE_EP varchar(1) NULL;
IF COL_LENGTH('v2.CEP_ARTICLE', 'CEPAR_NOMBRE') IS NULL ALTER TABLE v2.CEP_ARTICLE ADD CEPAR_NOMBRE varchar(100) NULL;
IF COL_LENGTH('v2.CEP_ARTICLE', 'CEPAR_CONDITION') IS NULL ALTER TABLE v2.CEP_ARTICLE ADD CEPAR_CONDITION varchar(250) NULL;
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES,
    R_CODEEVEPRO_CODE_EVE_PRO_FUTUR, R_CODEEVEPRO_JOURS_DATE_MAXI) VALUES
    (''EV17V'', ''Renvoi avec avis du banc'', ''1'', 0, ''EV17W'', 10), (''EV17W'', ''Avis attendu du banc'', ''4'', 0, NULL, NULL),
    (''EV17A'', ''Renvoi aux parties du banc'', ''1'', 0, NULL, NULL), (''EV17B'', ''Renvoi facture du banc'', ''1'', 0, NULL, NULL),
    (''EV17C'', ''Renvoi article en sommeil'', ''1'', 0, NULL, NULL);
INSERT INTO v2.CODE_PLUMITIF (R_CODEPLUMIT_VALEUR, R_CODEPLUMIT_LIBELLE_ECRAN, R_CODEPLUMIT_UTILISABLE_SAISIE, R_CODEPLUMIT_CODE_EVE_PRO,
    R_CODEPLUMIT_AVEC_AUDIENCE, R_CODEPLUMIT_TYPE_CLASSEMENT, R_CODEPLUMIT_PRONONCE, R_CODEPLUMIT_CHAMBRE, R_CODEPLUMIT_RENVOI,
    R_CODEPLUMIT_DELIBERE, R_CODEPLUMIT_COMPATIBLE_CX, R_CODEPLUMIT_COMPATIBLE_PC, R_CODEPLUMIT_COMPATIBLE_REF) VALUES
    (''R17V'', ''Renvoi avec avis'', 1, ''EV17V'', NULL, NULL, 0, NULL, 1, 0, 1, 0, 0),
    (''R17A'', ''Renvoi aux parties'', 1, ''EV17A'', NULL, NULL, 0, NULL, 1, 0, 1, 0, 0),
    (''R17B'', ''Renvoi facture'', 1, ''EV17B'', NULL, NULL, 0, NULL, 1, 0, 1, 0, 0),
    (''R17C'', ''Renvoi article en sommeil'', 1, ''EV17C'', NULL, NULL, 0, NULL, 1, 0, 1, 0, 0);
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI, CEPED_CONDITION) VALUES
    (1700941, ''EV17V'', ''I'', ''ED17V'', NULL, NULL), (1700942, ''EV17V'', ''I'', ''ED17X'', ''D'', ''+NAZZ17''),
    (1700943, ''EV17W'', ''I'', ''ED17W'', ''DI'', NULL), (1700944, ''EV17A'', ''I'', ''ED17A'', ''D;POD;F;POF'', NULL);
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_CODE_DOCUMENT, PRMED_IMPRESSION) VALUES
    (''ED17V'', ''AVIS DE RENVOI 17V'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="REN17V" IMPRESSION="1" LIBELLE_DOCUMENT="AVIS DE RENVOI 17V" TYPE_GENERATION="FUSION_RIG" />'', 1, 0, ''AVIS'', 1),
    (''ED17X'', ''AVIS DEMANDEUR 17X'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="AVIS DEMANDEUR 17X" />'', 1, 0, NULL, 1),
    (''ED17W'', ''RAPPEL AVIS 17W'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="RAPPEL AVIS 17W" TYPE_GENERATION="FUSION_RIG" />'', 1, 0, ''AVIS'', 1),
    (''ED17A'', ''CONVOCATION PARTIES 17A'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="CONVOCATION PARTIES 17A" />'', 1, 0, NULL, 1);
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION, ARTCL_STATUT,
    ARTCL_CODE_ARTICLE_GREFFE) VALUES
    (1700991, ''ART17B'', ''Renvoi facture du banc'', 10, ''PR'', ''20000101'', ''A'', ''ART17B''),
    (1700992, ''ART17C'', ''Renvoi article en sommeil'', 10, ''PR'', ''20000101'', ''S'', ''ART17C'');
INSERT INTO v2.CEP_ARTICLE (CEPAR_ID_CEPAR, CEPAR_CODE_EVE_PRO, CEPAR_TYPE_EP, CEPAR_CODE_ARTICLE, CEPAR_NOMBRE, CEPAR_CONDITION, CEPAR_NUM_ORDRE) VALUES
    (1700995, ''EV17B'', ''I'', ''ART17B'', NULL, NULL, 1), (1700996, ''EV17C'', ''I'', ''ART17C'', NULL, NULL, 1),
    (1700997, ''EV17C'', ''M'', ''ART17B'', NULL, NULL, 2);
-- La procedure de 1700028 : la demande que « Decider » cree la vise (cle etrangere de rcs.DemandeObjet, lot 20). Sans numero, elle ne change
-- aucun numero de la demande ; la liste de PROC_MPC, qui lit toutes les procedures, la montre (PROC_MPC.attendu).
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NOM_AFFAIRE, PRCLL_FORFAIT_FACTURE, PRCLL_EXTERIEUR) VALUES (1700041, ''PC RENVOI EDITIONS'', 0, 0);
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_ID_AFFRE, INSTN_NUM_REP_GENERAL, INSTN_ID_PRCLL,
    INSTN_NUMERO_SOURCE) VALUES
    (1700028, ''2026J17028'', ''RENVOI EDITIONS AUD'', ''07'', 1700953, ''2001000028'', 1700041, ''I1700028''),
    (1700029, ''2026J17029'', ''RENVOI PARTIES AUD'', ''07'', NULL, NULL, NULL, ''I1700029''),
    (1700030, ''2026J17030'', ''RENVOI FACTURE AUD'', ''07'', NULL, NULL, NULL, ''I1700030''),
    (1700031, ''2026J17031'', ''RENVOI SOMMEIL AUD'', ''07'', NULL, NULL, NULL, ''I1700031'');
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, IdComposition, TypeClassement,
    NumeroAppel, EtatPreparation, EtatRetour, CodePlumitif) VALUES
    (1700529, 1700028, 1, 1700117, NULL, ''TC17'', ''J_10'', ''0'', ''A'', NULL),
    (1700530, 1700029, 1, 1700117, NULL, ''TC17'', ''J_11'', ''0'', ''A'', NULL),
    (1700531, 1700030, 1, 1700117, NULL, ''TC17'', ''J_12'', ''0'', ''A'', NULL),
    (1700532, 1700031, 1, 1700117, NULL, ''TC17'', ''J_13'', ''0'', ''A'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;';

-- L'EDITION DE LA DECISION AU RENVOI (controle du lot 7, 27/11/2026) : GenererLesDemandesEdition (PROC_RETAUD\PROC_MJUDS\PROC_MJUDS.cs:
-- 1257-1283) met d'abord dans la file l'edition de chaque decision creee (DecisionJudiciaire.CreateDemandeEdition, DecisionJudiciaire.cs:
-- 1656-1678 : le reglage d'edition du type), puis celles des evenements, instance par instance. R17Q : un renvoi PRONONCE (il ouvre
-- l'etape decision, OPE_RESULTAT.cs:472-473), sans prochain appel, qui porte l'evenement EV17V (editions ED17V puis, par son futur
-- EV17W, ED17W ; ED17X ecartee par sa condition, comme au bloc 29). JGT17E : un type de decision en saisie dont le reglage ED17DJR
-- existe (GROUPAGE_AUTOMATIQUE="0", que CreateDemandeEdition repose a vrai, DemandeEdition.cs:558). Instance 1700033 (2026J17033),
-- appel 1700533 a l'audience 1700117 (22/03/2001, C17B). Colonnes des editions : celles de PROC_MPCS.sql (joue avant).
EXEC sp_executesql N'
INSERT INTO v2.CODE_PLUMITIF (R_CODEPLUMIT_VALEUR, R_CODEPLUMIT_LIBELLE_ECRAN, R_CODEPLUMIT_UTILISABLE_SAISIE, R_CODEPLUMIT_CODE_EVE_PRO,
    R_CODEPLUMIT_AVEC_AUDIENCE, R_CODEPLUMIT_TYPE_CLASSEMENT, R_CODEPLUMIT_PRONONCE, R_CODEPLUMIT_CHAMBRE, R_CODEPLUMIT_RENVOI,
    R_CODEPLUMIT_DELIBERE, R_CODEPLUMIT_COMPATIBLE_CX, R_CODEPLUMIT_COMPATIBLE_PC, R_CODEPLUMIT_COMPATIBLE_REF) VALUES
    (''R17Q'', ''Renvoi prononcé avec avis'', 1, ''EV17V'', NULL, NULL, 1, NULL, 1, 0, 1, 0, 0);
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_UTILISABLE_SAISIE, R_TYPEDECISI_PARAMETRE_EDITION) VALUES
    (''JGT17E'', ''Jugement de renvoi avec édition'', 1, ''ED17DJR'');
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_CODE_DOCUMENT, PRMED_IMPRESSION,
    PRMED_TYPE_GENERATION, PRMED_CODE_CFECP) VALUES
    (''ED17DJR'', ''JUGEMENT DE RENVOI 17'', ''<PARAMETRES CODE_PROCESSUS="EDIT_DJ" CODE_ENTITE_SOURCE="DECI_JUDICIAIRE" CODE_MAQUETTE="JGT17DJ" IMPRESSION="1" NOMBRE_EXEMPLAIRES="1" GROUPAGE_AUTOMATIQUE="0" TYPE_GENERATION="FUSION_RIG" LIBELLE_DOCUMENT="JUGEMENT DE RENVOI 17" />'',
     1, 0, ''JGT'', 1, ''FUSION_RIG'', ''CFE17R'');
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_NUMERO_SOURCE) VALUES
    (1700033, ''2026J17033'', ''RENVOI DECISION EDITEE AUD'', ''07'', ''I1700033'');
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, IdComposition, TypeClassement,
    NumeroAppel, EtatPreparation, EtatRetour, CodePlumitif) VALUES
    (1700533, 1700033, 1, 1700117, NULL, ''TC17'', ''J_14'', ''0'', ''A'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;';

-- LA FACTURE DU RENVOI (lot 16 du plan-0b5d53ce, 04/12/2026 ; EcrivainRetourAudience.cs, en-tete LA FACTURE) : PROC_MJUDS ne facture que
-- si l'agent coche « Facturation », pour une affaire seule (PROC_MJUDS.cs:201-202, :239), au client du tableau (saisi, ou tire des
-- parties : Client.CreateClientInstance). Le code R17B (evenement EV17B, article ART17B, 10 euros sans groupe de TVA) sur trois
-- instances neuves de l'audience 1700117 (hors des recherches) : 1700034 (affaire 1700956, saisine 27/02/2026, partie defenderesse a
-- l'adresse 1700871, sans client : le client divers est cree) et 1700035 (affaire 1700957) pour la facture et la tarification ;
-- 1700036 SANS affaire (refus, jumeau de 1700034). Les clients L3CPT (en compte, avec adresse) et L3SANSADR (sans adresse) : PROC_DCA.sql.
IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_SAISINE_GREFFE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_SAISINE_GREFFE datetime NULL;
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, TypeSpecial, ValeurSpecial) VALUES
    (1700871, '17', NULL, NULL, 'rue du Renvoi', '38000', 'GRENOBLE', 'FRA', NULL, NULL);
SET IDENTITY_INSERT rcs.Adresse OFF;
EXEC sp_executesql N'
INSERT INTO jeu.Affaire (Id, CreeLe) VALUES (1700956, ''20260227''), (1700957, ''20260227'');
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_ID_AFFRE, INSTN_NUM_REP_GENERAL,
    INSTN_NUMERO_SOURCE, INSTN_DATE_SAISINE_GREFFE) VALUES
    (1700034, ''2026J17034'', ''RENVOI FACTURE DEMANDEUR # RENVOI FACTURE SARL'', ''07'', 1700956, ''2026170034'', ''I1700034'', ''20260227''),
    (1700035, ''2026J17035'', ''RENVOI TARIFE AUD'', ''07'', 1700957, ''2026170035'', ''I1700035'', ''20260227''),
    (1700036, ''2026J17036'', ''RENVOI SANS AFFAIRE AUD'', ''07'', NULL, NULL, ''I1700036'', ''20260227'');
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, IdComposition, TypeClassement,
    NumeroAppel, EtatPreparation, EtatRetour, CodePlumitif) VALUES
    (1700534, 1700034, 1, 1700117, NULL, ''TC17'', ''J_15'', ''0'', ''A'', NULL),
    (1700535, 1700035, 1, 1700117, NULL, ''TC17'', ''J_16'', ''0'', ''A'', NULL),
    (1700536, 1700036, 1, 1700117, NULL, ''TC17'', ''J_17'', ''0'', ''A'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_NOM, PRT_QUALIF_PARTIE, PRT_ID_ADRBS) VALUES
    (1700841, 1700034, 1, ''MR'', N''RENVOI FACTURE DEMANDEUR'', N''RENVOI FACTURE DEMANDEUR'', ''D'', NULL),
    (1700842, 1700034, 2, ''PM'', N''RENVOI FACTURE SARL'', N''RENVOI FACTURE SARL'', ''F'', 1700871);';

-- LES CONTROLES DE LA FACTURE DU RENVOI AVANT TOUTE ECRITURE (objection du juge, lot 16 du plan-0b5d53ce, 04/12/2026) : le renvoi lit
-- les articles des evenements qu'il ECRIRA -- le survenu du code et son futur lie (EvenementsProcedureV2.PrevusAsync) -- et les tarife
-- avant d'ecrire, comme la citation ; un « Vérifier » les joue donc. R17H : l'evenement EV17H porte l'article ART17H, de type DE (un
-- debours, ni PR ni TI : Facture.ConvertArticleDataToArticleUtilise refuse « Tentative d'ajout d'un article non PR ou TI ») ; instance
-- 1700037 (affaire 1700958). R17I : l'evenement EV17I ne porte aucun article, son futur lie EV17K (10 jours) porte ART17B ; instance
-- 1700038 (affaire 1700959). Les deux a l'audience 1700117 (22/03/2001, la date du survenu dont le futur se calcule), au client L3CPT.
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES,
    R_CODEEVEPRO_CODE_EVE_PRO_FUTUR, R_CODEEVEPRO_JOURS_DATE_MAXI) VALUES
    (''EV17H'', ''Renvoi debours du banc'', ''1'', 0, NULL, NULL), (''EV17I'', ''Renvoi facture au futur'', ''1'', 0, ''EV17K'', 10),
    (''EV17K'', ''Futur facture du banc'', ''4'', 0, NULL, NULL);
INSERT INTO v2.CODE_PLUMITIF (R_CODEPLUMIT_VALEUR, R_CODEPLUMIT_LIBELLE_ECRAN, R_CODEPLUMIT_UTILISABLE_SAISIE, R_CODEPLUMIT_CODE_EVE_PRO,
    R_CODEPLUMIT_AVEC_AUDIENCE, R_CODEPLUMIT_TYPE_CLASSEMENT, R_CODEPLUMIT_PRONONCE, R_CODEPLUMIT_CHAMBRE, R_CODEPLUMIT_RENVOI,
    R_CODEPLUMIT_DELIBERE, R_CODEPLUMIT_COMPATIBLE_CX, R_CODEPLUMIT_COMPATIBLE_PC, R_CODEPLUMIT_COMPATIBLE_REF) VALUES
    (''R17H'', ''Renvoi debours'', 1, ''EV17H'', NULL, NULL, 0, NULL, 1, 0, 1, 0, 0),
    (''R17I'', ''Renvoi facture au futur'', 1, ''EV17I'', NULL, NULL, 0, NULL, 1, 0, 1, 0, 0);
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION, ARTCL_STATUT,
    ARTCL_CODE_ARTICLE_GREFFE) VALUES
    (1700993, ''ART17H'', ''Debours du renvoi du banc'', 5, ''DE'', ''20000101'', ''A'', ''ART17H'');
INSERT INTO v2.CEP_ARTICLE (CEPAR_ID_CEPAR, CEPAR_CODE_EVE_PRO, CEPAR_TYPE_EP, CEPAR_CODE_ARTICLE, CEPAR_NOMBRE, CEPAR_CONDITION, CEPAR_NUM_ORDRE) VALUES
    (1700998, ''EV17H'', ''I'', ''ART17H'', NULL, NULL, 1), (1700999, ''EV17K'', ''I'', ''ART17B'', NULL, NULL, 1);
-- L''affaire de l''instance 1700028, que la demande MJUDS du renvoi reprend (FK_Demande_Affaire).
INSERT INTO jeu.Affaire (Id, CreeLe) VALUES (1700953, ''20260227'');
INSERT INTO jeu.Affaire (Id, CreeLe) VALUES (1700958, ''20260227''), (1700959, ''20260227'');
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_ID_AFFRE, INSTN_NUM_REP_GENERAL,
    INSTN_NUMERO_SOURCE, INSTN_DATE_SAISINE_GREFFE) VALUES
    (1700037, ''2026J17037'', ''RENVOI DEBOURS AUD'', ''07'', 1700958, ''2026170037'', ''I1700037'', ''20260227''),
    (1700038, ''2026J17038'', ''RENVOI FACTURE FUTUR AUD'', ''07'', 1700959, ''2026170038'', ''I1700038'', ''20260227'');
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, IdComposition, TypeClassement,
    NumeroAppel, EtatPreparation, EtatRetour, CodePlumitif) VALUES
    (1700537, 1700037, 1, 1700117, NULL, ''TC17'', ''J_18'', ''0'', ''A'', NULL),
    (1700538, 1700038, 1, 1700117, NULL, ''TC17'', ''J_19'', ''0'', ''A'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;';

-- LA FACTURATION EN MASSE DU RENVOI (lot 55 du plan-0b5d53ce, 12/12/2026 ; EcrivainRetourAudience.cs, en-tete LA FACTURATION EN MASSE) :
-- plusieurs affaires renvoyees ensemble se facturent, chacune au client de SON affaire (IdClient), quand le greffe l'a active
-- (PARAMETRAGE MJUDS_FACTURATION_MASSE = « 1 », PROC_MJUDS.cs:147-165 ; « 0 » par defaut, d'ou le refus du bloc 32). Le code R17B
-- (evenement EV17B, article ART17B) sur trois instances neuves de l'audience 1700117 : 1700039 (affaire 1700960, client L3CPT actif,
-- adresse 2603504 : PROC_DCA.sql), 1700040 (affaire 1700961, sans client), 1700041 (affaire 1700962, client 1700981 en sommeil,
-- propre a ce jeu : celui de PROC_DCA.sql est reactive par sa facture). Le reglage d'edition LOT2_FACTURE : PROC_GCONV.sql.
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'MJUDS_FACTURATION_MASSE')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('MJUDS_FACTURATION_MASSE', 'Facturation en masse du renvoi (banc)', '0');
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, Statut, ModePaiement, AssujettiTva, ReleveFacture, EstComptePc, EstCompteWeb) VALUES
    (1700981, 'L55SOMMEIL', '41100100', 'RENVOI SOMMEIL SARL', NULL, 'D', 'PM', 'S', 'CH', 1, 0, 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
EXEC sp_executesql N'
INSERT INTO jeu.Affaire (Id, CreeLe, IdClient) VALUES
    (1700960, ''20260227'', 2603602), (1700961, ''20260227'', NULL), (1700962, ''20260227'', 1700981);
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_ID_AFFRE, INSTN_NUM_REP_GENERAL,
    INSTN_NUMERO_SOURCE, INSTN_DATE_SAISINE_GREFFE) VALUES
    (1700039, ''2026J17039'', ''RENVOI MASSE CLIENT AUD'', ''07'', 1700960, ''2026170039'', ''I1700039'', ''20260227''),
    (1700040, ''2026J17040'', ''RENVOI MASSE SANS CLIENT AUD'', ''07'', 1700961, ''2026170040'', ''I1700040'', ''20260227''),
    (1700041, ''2026J17041'', ''RENVOI MASSE SOMMEIL AUD'', ''07'', 1700962, ''2026170041'', ''I1700041'', ''20260227'');
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, IdComposition, TypeClassement,
    NumeroAppel, EtatPreparation, EtatRetour, CodePlumitif) VALUES
    (1700539, 1700039, 1, 1700117, NULL, ''TC17'', ''J_20'', ''0'', ''A'', NULL),
    (1700540, 1700040, 1, 1700117, NULL, ''TC17'', ''J_21'', ''0'', ''A'', NULL),
    (1700541, 1700041, 1, 1700117, NULL, ''TC17'', ''J_22'', ''0'', ''A'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;';
