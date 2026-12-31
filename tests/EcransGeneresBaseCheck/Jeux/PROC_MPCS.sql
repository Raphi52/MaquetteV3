-- Jeu de LecteurMiseAuPointChambres (« Mise au point chambres », PROC_MPCS), lot 7 du plan « RIG v3 100 % fonctionnel »
-- (plan-676a4b19). Identifiants 1 705 xxx, roles 2026P175xx, sans code affaire. Le role est celui du retour d'audience : les
-- appels du jeu se posent sur l'audience 1700101 de PROC_RETAUD.sql (a J-10, dans sa fenetre), et y apparaissent aussi
-- (PROC_RETAUD.attendu) : ces deux appels (1705501, 1705502) sont ecrits par PROC_RETAUD.sql, joue apres, une fois son audience posee
-- (un appel vise son audience par une cle etrangere depuis PCOL-001). La procedure de chaque instance est posee sans numero (cle etrangere de
-- pcol.Instance, PCOL-009) ; la liste de PROC_MPC, qui lit toutes les procedures, les montre (PROC_MPC.attendu).
-- Ce qui est retenu ou ecarte, et pourquoi : PROC_MPCS.attendu ; recherches : PROC_MPCS.recherches.

-- 1705001 : PC, non traitee, sur l'audience 1700101 (retenue). 1705002 : PC deja traitee (resultat J ; ecartee, jumeau 1705001).
-- Recherches (date fixe) : 1705110 le 02/07/2001, chambre C17, et sa PC non traitee 1705011.
EXEC sp_executesql N'
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_ID_PRCLL) VALUES
    (1705001, ''2026P17501'', ''PC MPCS AUD'', ''08'', 1705999), (1705002, ''2026P17502'', ''PC TRAITEE AUD'', ''08'', 1705998),
    (1705011, ''2026P17511'', ''PC RECHERCHE AUD'', ''08'', 1705997);
INSERT INTO pcol.Chambre (Code, Libelle, AComposition) VALUES (''C17'', ''Première du banc'', 1);   -- celle de PROC_RETAUD.sql, joue apres
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, Chambre, TypeAudience) VALUES (1705110, 1, ''20010702'', ''09:00'', ''C17'', ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement, NumeroAppel,
    EtatPreparation, EtatRetour, CodePlumitif) VALUES
    (1705511, 1705011, 1, 1705110, ''TC17'', ''J_1'', ''0'', ''A'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;';

-- LES GESTES (PROC_MPCS.gestes, EcrivainMiseAuPointChambres) : audiences FIXES de septembre 2001, hors de toute fenetre et de toute
-- recherche des autres jeux d'audience (les lignes relues sans recherche ne bougent pas ; les ecritures se controlent par
-- « controle: »). Les tables communes recoivent les colonnes ecrites, nullables : d'autres jeux y inserent sans elles.

-- Codes plumitif du lot (PC) : M17P prononce, M17N non prononce, M17X hors saisie, M17C contentieux seulement (incompatible PC).
-- Types de decision : T17 en saisie, T17X hors saisie. Chambres : M17 composition obligatoire, M17B sans.
-- Audiences passees : 1705120 le 10/09/2001 chambre M17B (sans composition, permise) ; 1705121 le 11/09/2001 chambre M17 SANS
-- composition (CanDoActions refuse). Instances (PC = INSTN_ID_PRCLL) : 1705021, 1705022 (une decision d'ordre 3, non deliberee),
-- 1705023 (tenue par la demande en cours 1705801), 1705024 contentieux SANS PC, 1705025 deja traitee (M17P), 1705026 (une decision
-- deja deliberee sur son appel), 1705027 sur l'audience sans composition.
EXEC sp_executesql N'
INSERT INTO jeu.TypePlumitifV2 (R_CODEPLUMIT_VALEUR, R_CODEPLUMIT_LIBELLE_ECRAN, R_CODEPLUMIT_UTILISABLE_SAISIE, R_CODEPLUMIT_PRONONCE,
    R_CODEPLUMIT_COMPATIBLE_CX, R_CODEPLUMIT_COMPATIBLE_PC) VALUES
    (''M17P'', ''Prononcé PC du banc'', 1, 1, 0, 1), (''M17N'', ''Mis en délibéré PC banc'', 1, 0, 0, 1),
    (''M17X'', ''Hors saisie du banc'', 0, 1, 0, 1), (''M17C'', ''Contentieux du banc'', 1, 1, 1, 0);
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_UTILISABLE_SAISIE) VALUES
    (''T17'', ''Décision PC du banc'', 1), (''T17X'', ''Décision hors saisie'', 0);
INSERT INTO pcol.Chambre (Code, Libelle, AComposition) VALUES (''M17'', ''Chambre PC du banc'', 1), (''M17B'', ''Chambre PC libre'', 0);
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_ID_PRCLL) VALUES
    (1705021, ''2026P17521'', ''PC GESTE UN'', ''08'', 1705991), (1705022, ''2026P17522'', ''PC GESTE DEUX'', ''08'', 1705992),
    (1705023, ''2026P17523'', ''PC GESTE TENUE'', ''08'', 1705993), (1705024, ''2026J17524'', ''CONTENTIEUX GESTE'', ''07'', NULL),
    (1705025, ''2026P17525'', ''PC GESTE TRAITEE'', ''08'', 1705995), (1705026, ''2026P17526'', ''PC GESTE DELIBEREE'', ''08'', 1705996),
    (1705027, ''2026P17527'', ''PC GESTE SANS COMPO'', ''08'', 1705997);
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, Chambre, TypeAudience) VALUES
    (1705120, 1, ''20010910'', ''09:00'', ''M17B'', ''AUD''), (1705121, 1, ''20010911'', ''09:00'', ''M17'', ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement, NumeroAppel,
    EtatPreparation, EtatRetour, CodePlumitif) VALUES
    (1705521, 1705021, 1, 1705120, '''', NULL, ''0'', ''A'', NULL), (1705522, 1705022, 1, 1705120, '''', NULL, ''0'', ''A'', NULL),
    (1705523, 1705023, 1, 1705120, '''', NULL, ''0'', ''A'', NULL), (1705524, 1705024, 1, 1705120, '''', NULL, ''0'', ''A'', NULL),
    (1705525, 1705025, 1, 1705120, '''', NULL, ''0'', ''P'', ''M17P''), (1705526, 1705026, 1, 1705120, '''', NULL, ''0'', ''A'', NULL),
    (1705527, 1705027, 1, 1705121, '''', NULL, ''0'', ''A'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_TYPE_DECISION, DCJDC_ID_APPAF_DELIBERER) VALUES
    (1705401, 1705026, 1, ''T17'', 1705526), (1705402, 1705022, 3, ''T17'', NULL);
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, NomAgent, CreeLe)
    VALUES (1705801, ''D2617058010'', ''S'', ''RETAUD'', 1, ''BANC MPCS'', ''20010910'');
INSERT INTO jeu.DemandeObjet (IdObjet, IdDemande, Nature, Valeur) VALUES (1705851, 1705801, ''Instance'', ''1705023'');';

-- SECOND CONTROLE DU LOT 7 (26/11/2026) : la composition, le prochain appel et la mesure liee (PROC_MPCS.cs:1204-1251,
-- AffectDecisionJudiciaire :1617-1627). Toujours des audiences FIXES hors de toute fenetre et de toute recherche (septembre et
-- octobre 2001), plus une audience a venir FIXE (15/02/2099) pour l'appel deja a venir de 1705033 (AUDNC_DATE > aujourd'hui, :1234).
--   - compositions : 1705122 (12/09/2001) en a deux (n° 1 et 2), 1705123 (13/09/2001) une seule (n° 1) ;
--   - prochaine audience : 1705124 seule le 17/10/2001 ; 1705125 et 1705126 le 18/10/2001 (deux le meme jour) ; aucune le 19/10/2001 ;
--   - type de classement TM17 ; type de decision T17M qui porte la mesure liee EXP17 (R_TYPEDECISI_TYPE_MESURE_LIE) ;
--   - instances PC non traitees : 1705031 (sur 1705122), 1705032 (sur 1705123), 1705033 (sur 1705122, deja appelee le 15/02/2099),
--     1705034 (sur 1705122, la decision avec mesure).
-- Types de RIG_DEV : COMPOSITION.sql, TYPE_CLASSEMENT.sql, MESURE.sql (MSINS_NUM_ORDRE smallint NOT NULL), TYPE_DECISION.sql:35.
IF OBJECT_ID(N'v2.MESURE') IS NULL
    CREATE TABLE v2.MESURE (MSINS_ID_MSINS int NOT NULL PRIMARY KEY, MSINS_ID_INSTN int NOT NULL, MSINS_ID_DCJDC int NOT NULL, MSINS_NUM_MESURE varchar(11) NULL);
IF COL_LENGTH('v2.MESURE', 'MSINS_TYPE_MESURE') IS NULL ALTER TABLE v2.MESURE ADD MSINS_TYPE_MESURE varchar(5) NULL;
IF COL_LENGTH('v2.MESURE', 'MSINS_NUMERO_SOURCE') IS NULL ALTER TABLE v2.MESURE ADD MSINS_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.MESURE', 'MSINS_NUM_ORDRE') IS NULL ALTER TABLE v2.MESURE ADD MSINS_NUM_ORDRE smallint NULL;
EXEC sp_executesql N'
INSERT INTO jeu.TypeClassementV2 (R_TYPECLASSE_VALEUR, R_TYPECLASSE_LIBELLE_ECRAN, R_TYPECLASSE_PRONONCE) VALUES (''TM17'', ''Classement MPCS du banc'', 0);
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_UTILISABLE_SAISIE, R_TYPEDECISI_TYPE_MESURE_LIE) VALUES
    (''T17M'', ''Décision PC avec mesure du banc'', 1, ''EXP17'');
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_ID_PRCLL) VALUES
    (1705031, ''2026P17531'', ''PC COMPO UN'', ''08'', 1705981), (1705032, ''2026P17532'', ''PC COMPO DEUX'', ''08'', 1705982),
    (1705033, ''2026P17533'', ''PC DEJA APPELEE'', ''08'', 1705983), (1705034, ''2026P17534'', ''PC MESURE'', ''08'', 1705984);
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, Chambre, TypeAudience) VALUES
    (1705122, 1, ''20010912'', ''09:00'', ''M17B'', ''AUD''), (1705123, 1, ''20010913'', ''09:00'', ''M17B'', ''AUD''),
    (1705124, 1, ''20011017'', ''09:00'', ''M17B'', ''AUD''), (1705125, 1, ''20011018'', ''09:00'', ''M17B'', ''AUD''),
    (1705126, 1, ''20011018'', ''14:00'', ''M17B'', ''AUD''), (1705127, 1, ''20990215'', ''09:00'', ''M17B'', ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT ref.GreffierAssermente ON; INSERT INTO ref.GreffierAssermente (Id, Abrege, Civilite, Nom, EstActif) VALUES (1705141, ''G17M'', ''MR'', ''GREFFIERM'', 0); SET IDENTITY_INSERT ref.GreffierAssermente OFF;
INSERT INTO jeu.CompositionV2 (CMPST_ID_CMAUD, CMPST_ID_ADNC, CMPST_NUM_ORDRE, CMPST_ID_GRASS, CMPST_PAR_DEFAUT) VALUES
    (1705131, 1705122, 1, 1705141, 1), (1705132, 1705122, 2, 1705141, 0), (1705133, 1705123, 1, 1705141, 1);
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement, NumeroAppel,
    EtatPreparation, EtatRetour, CodePlumitif) VALUES
    (1705531, 1705031, 1, 1705122, ''TM17'', NULL, ''0'', ''A'', NULL), (1705532, 1705032, 1, 1705123, ''TM17'', NULL, ''0'', ''A'', NULL),
    (1705533, 1705033, 1, 1705122, ''TM17'', NULL, ''0'', ''A'', NULL), (1705537, 1705033, 2, 1705127, ''TM17'', NULL, ''0'', ''A'', NULL),
    (1705534, 1705034, 1, 1705122, ''TM17'', NULL, ''0'', ''A'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;';

-- CONTROLE DU LOT 7 (27/11/2026) : L'EDITION DE LA DECISION (DoGenererLesEditions, PROC_MPCS.cs:757-762 ; GenererLesDemandesEdition,
-- :1337-1346 ; DecisionJudiciaire.CreateDemandeEdition, DecisionJudiciaire.cs:1656-1678) et la demande MPCS ou elle se rattache
-- (LockInstances, :1019-1037). Audience 1705120 (10/09/2001, chambre M17B, sans composition obligatoire) :
--   - type T17E : son reglage d'edition ED17DJ existe (libelle, maquette, 2 exemplaires, GROUPAGE_AUTOMATIQUE="0" que
--     CreateDemandeEdition repose a vrai, DemandeEdition.cs:558 ; CFE-CP du reglage) ;
--   - type T17R : son reglage ED17ABS n'est pas dans PARAMETRE_EDITION (CreateDemandeEditionByParametreGeneration rend null : aucune
--     edition, aucune demande ; jumeau : T17E). T17 (sans reglage, plus haut) n'en a pas non plus (bloc 12) ;
--   - instances PC non traitees : 1705041 (2026P17541) et 1705042 (2026P17542), avec repertoire general ; 1705043 (2026P17543).
-- Tables et colonnes : celles de PROC_RETAUD.sql (joue apres, memes definitions), types de RIG_DEV (INFORMATION_SCHEMA, lu le
-- 27/11/2026 : R_TYPEDECISI_PARAMETRE_EDITION varchar(20), DMNED_CODE_CFECP varchar(50), DMNED_CODE_MAQUETTE varchar(40)).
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
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_GROUPAGE_AUTOMATIQUE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_GROUPAGE_AUTOMATIQUE bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_MAQUETTE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_MAQUETTE varchar(40) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_CFECP') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_CFECP varchar(50) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ADRESSE_MAIL_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ADRESSE_MAIL_DESTINATAIRE varchar(1000) NULL;
EXEC sp_executesql N'
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_UTILISABLE_SAISIE, R_TYPEDECISI_PARAMETRE_EDITION) VALUES
    (''T17E'', ''Décision PC avec édition du banc'', 1, ''ED17DJ''), (''T17R'', ''Décision PC réglage absent'', 1, ''ED17ABS'');
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_CODE_DOCUMENT, PRMED_IMPRESSION,
    PRMED_TYPE_GENERATION, PRMED_CODE_CFECP) VALUES
    (''ED17DJ'', ''ORDONNANCE PC 17'', ''<PARAMETRES CODE_PROCESSUS="EDIT_DJ" CODE_ENTITE_SOURCE="DECI_JUDICIAIRE" CODE_MAQUETTE="ORD17DJ" IMPRESSION="1" NOMBRE_EXEMPLAIRES="2" GROUPAGE_AUTOMATIQUE="0" TYPE_GENERATION="FUSION_RIG" LIBELLE_DOCUMENT="ORDONNANCE PC 17" HAS_OBSERVATION="0" />'',
     2, 0, ''ORDO'', 1, ''FUSION_RIG'', ''CFE17'');
-- La procedure de 1705041 et de 1705042 : la demande que « Decider » cree la vise (cle etrangere de rcs.DemandeObjet, lot 20). Sans numero, elle ne change
-- aucun numero de la demande ; la liste de PROC_MPC, qui lit toutes les procedures, la montre (PROC_MPC.attendu).
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NOM_AFFAIRE, PRCLL_FORFAIT_FACTURE, PRCLL_EXTERIEUR) VALUES (1705941, ''PC EDITION UN'', 0, 0), (1705942, ''PC EDITION DEUX'', 0, 0),
    (1705943, ''PC REGLAGE ABSENT'', 0, 0), (1705981, ''PC COMPO UN'', 0, 0), (1705982, ''PC COMPO DEUX'', 0, 0), (1705983, ''PC DEJA APPELEE'', 0, 0), (1705984, ''PC MESURE'', 0, 0), (1705991, ''PC GESTE UN'', 0, 0), (1705992, ''PC GESTE DEUX'', 0, 0), (1705993, ''PC GESTE TENUE'', 0, 0), (1705995, ''PC GESTE TRAITEE'', 0, 0), (1705996, ''PC GESTE DELIBEREE'', 0, 0), (1705997, ''PC GESTE SANS COMPO'', 0, 0), (1705998, ''PC TRAITEE AUD'', 0, 0), (1705999, ''PC MPCS AUD'', 0, 0);
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_ID_PRCLL, INSTN_NUM_REP_GENERAL, INSTN_NUMERO_SOURCE) VALUES
    (1705041, ''2026P17541'', ''PC EDITION UN'', ''08'', 1705941, ''2001000041'', ''I1705041''),
    (1705042, ''2026P17542'', ''PC EDITION DEUX'', ''08'', 1705942, ''2001000042'', ''I1705042''),
    (1705043, ''2026P17543'', ''PC REGLAGE ABSENT'', ''08'', 1705943, ''2001000043'', ''I1705043'');
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement, NumeroAppel,
    EtatPreparation, EtatRetour, CodePlumitif) VALUES
    (1705541, 1705041, 1, 1705120, '''', NULL, ''0'', ''A'', NULL), (1705542, 1705042, 1, 1705120, '''', NULL, ''0'', ''A'', NULL),
    (1705543, 1705043, 1, 1705120, '''', NULL, ''0'', ''A'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;';
