-- Jeu de LecteurPreparationAudience (« Préparation d'audience », PROC_PREAUD), lot 7 du plan « RIG v3 100 % fonctionnel »
-- (plan-676a4b19). Identifiants 1 703 xxx. Les tables des audiences ont les MEMES definitions que dans PROC_RETAUD.sql (le premier
-- jeu joue les cree), aux types de RIG_DEV ; AUDNC_NUM_APPEL_ATTRIB en plus (bit NOT NULL DEFAULT 0, AUDIENCE_CABINET.sql).
-- La fenetre (ETP.cs:54-71) se lit dans les reglages du greffe (soc.Reglage, reprise de PARAMETRAGE, SOC-003) : le jeu la pose a
-- [J-30 ; J-25] (INTERV_AUD_DATE_MIN_PREAUD = 30, _MAX_PREAUD = -25), loin des audiences des autres jeux du lot (J-10 a J+15).
-- Ce qui est retenu ou ecarte, et pourquoi : PROC_PREAUD.attendu ; recherches : PROC_PREAUD.recherches.
IF OBJECT_ID(N'v2.JUGE') IS NULL
    CREATE TABLE v2.JUGE (JUG_ID_JUG int NOT NULL PRIMARY KEY, JUG_CIVILITE varchar(7) NOT NULL, JUG_NOM varchar(35) NOT NULL, JUG_PRENOM varchar(20) NULL);
IF COL_LENGTH('v2.JUGE', 'JUG_ACTIF') IS NULL ALTER TABLE v2.JUGE ADD JUG_ACTIF bit NOT NULL DEFAULT (1);

-- 1703101 a J-30 (borne retenue, numeros non attribues ; jumeau ecarte 1703102 a J-31) ; 1703103 a J-25 (borne retenue, numeros
-- attribues ; jumeau ecarte 1703104 a J-24) ; 1703105 un CABINET a J-27 (ecarte en mode audience). Recherches (dates fixes) :
-- 1703110 un cabinet et 1703111 une audience, le 01/06/2001.
EXEC sp_executesql N'
INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES (''INTERV_AUD_DATE_MIN_PREAUD'', ''Jours avant (banc)'', ''30''),
    (''INTERV_AUD_DATE_MAX_PREAUD'', ''Jours après (banc)'', ''-25'');
INSERT INTO pcol.Chambre (Code, Libelle, AComposition) VALUES (''C17E'', ''Préparation du banc'', 1);
INSERT INTO v2.JUGE (JUG_ID_JUG, JUG_CIVILITE, JUG_NOM, JUG_PRENOM, JUG_ACTIF) VALUES (1703301, ''MME'', ''JUGEPREP'', ''Eve'', 1);
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, Chambre, IdJuge, ANumerosAppelAttribues, TypeAudience) VALUES
    (1703101, 1, DATEADD(day, -30, @aujourdhui), ''09:00'', ''C17E'', NULL, 0, ''AUD''), (1703102, 1, DATEADD(day, -31, @aujourdhui), ''09:00'', ''C17E'', NULL, 0, ''AUD''),
    (1703103, 1, DATEADD(day, -25, @aujourdhui), ''14:00'', ''C17E'', NULL, 1, ''AUD''), (1703104, 1, DATEADD(day, -24, @aujourdhui), ''09:00'', ''C17E'', NULL, 0, ''AUD''),
    (1703105, 0, DATEADD(day, -27, @aujourdhui), ''10:00'', NULL, 1703301, 0, ''CAB''),
    (1703110, 0, ''20010601'', ''10:00'', NULL, 1703301, 0, ''CAB''), (1703111, 1, ''20010601'', ''09:00'', ''C17E'', NULL, 1, ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement) VALUES (1703401, NULL, 1, 1703101, ''''), (1703402, NULL, 1, 1703110, ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;',
    N'@aujourdhui datetime', @aujourdhui;

-- LES GESTES (PROC_PREAUD.gestes, EcrivainPreparationAudience : les numeros d'appel) : audiences FIXES d'octobre 2001, hors de la
-- fenetre et des recherches. Les colonnes lues par le calcul (AudienceCabinet.cs:1533-1669), nullables : d'autres jeux inserent sans.
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_INSTN_INSTANCE_PRINCIPA') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_INSTN_INSTANCE_PRINCIPA int NULL;
IF OBJECT_ID(N'v2.TYPE_CLASSEMENT') IS NULL
    CREATE TABLE v2.TYPE_CLASSEMENT (R_TYPECLASSE_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPECLASSE_LIBELLE_ECRAN varchar(35) NOT NULL,
        R_TYPECLASSE_PRONONCE bit NOT NULL DEFAULT (0));

-- Chambres : P17T numerote PAR TYPE de classement, instances croissantes ; P17S sans type, instances decroissantes. Code cabinet K17
-- sans type, croissant. Types : TP1, TP2 (TP9 inconnu de TYPE_CLASSEMENT).
-- 1703120 (01/10/2001, P17T, non attribues, TP1 admis) : 1703523 TP2 a 08:30, 1703522 TP2, 1703524 TP1 (role ...620), 1703521 TP1
--   (...621) -> TP2 d'abord (hors admis), puis TP1 : 01_001, 01_002, 02_001, 02_002.
-- 1703121 (02/10/2001, P17S, non attribues) : ...632, ...631 et ...633 dont l'instance principale est ...631 (au role de la meme
--   audience) -> decroissant sur le role principal : ...632, ...631, ...633.
-- 1703122 (03/10/2001, P17S, attribues, tous numerotes) : sans recalcul, rien ne change (refus) ; recalcul : ...642 puis ...641.
-- 1703123 (04/10/2001, P17S, attribues, ...653 sans numero) : l'ordre des numeros existants (...652 « 01_001 », ...651 « 01_002 »),
--   ...653 prend le plus grand de son type et « +1 » colle (« 0021 ») : il passe dernier, 01_003 ; les deux autres ne bougent pas.
-- 1703124 (05/10/2001, CABINET K17) : ...662, ...661 -> croissant : ...661, ...662.
EXEC sp_executesql N'
INSERT INTO pcol.Chambre (Code, Libelle, AComposition, ACalculNumeroAppel, APreaudienceOrdreCroissant) VALUES
    (''P17T'', ''Numérotation par type'', 0, 1, 1), (''P17S'', ''Numérotation simple'', 0, 0, 0);
INSERT INTO pcol.Cabinet (Code, Libelle, ACalculNumeroAppel, APreaudienceOrdreCroissant)
    VALUES (''K17'', ''Cabinet du banc'', 0, 1);
INSERT INTO v2.TYPE_CLASSEMENT (R_TYPECLASSE_VALEUR, R_TYPECLASSE_LIBELLE_ECRAN, R_TYPECLASSE_PRONONCE) VALUES
    (''TP1'', ''Premier type du banc'', 0), (''TP2'', ''Second type du banc'', 0);
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_ID_INSTN_INSTANCE_PRINCIPA) VALUES
    (1703021, ''2026J17621'', ''PREP A'', ''07'', NULL), (1703022, ''2026J17622'', ''PREP B'', ''07'', NULL),
    (1703023, ''2026J17623'', ''PREP C'', ''07'', NULL), (1703024, ''2026J17620'', ''PREP D'', ''07'', NULL),
    (1703031, ''2026J17631'', ''PREP E'', ''07'', NULL), (1703032, ''2026J17632'', ''PREP F'', ''07'', NULL),
    (1703033, ''2026J17633'', ''PREP G'', ''07'', 1703031),
    (1703041, ''2026J17641'', ''PREP H'', ''07'', NULL), (1703042, ''2026J17642'', ''PREP I'', ''07'', NULL),
    (1703051, ''2026J17651'', ''PREP J'', ''07'', NULL), (1703052, ''2026J17652'', ''PREP K'', ''07'', NULL),
    (1703053, ''2026J17653'', ''PREP L'', ''07'', NULL),
    (1703061, ''2026J17661'', ''PREP M'', ''07'', NULL), (1703062, ''2026J17662'', ''PREP N'', ''07'', NULL);
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, Chambre, ANumerosAppelAttribues,
    TypesClassementAdmis, Cabinet, TypeAudience) VALUES
    (1703120, 1, ''20011001'', ''09:00'', ''P17T'', 0, ''TP1'', NULL, ''AUD''), (1703121, 1, ''20011002'', ''09:00'', ''P17S'', 0, NULL, NULL, ''AUD''),
    (1703122, 1, ''20011003'', ''09:00'', ''P17S'', 1, NULL, NULL, ''AUD''), (1703123, 1, ''20011004'', ''09:00'', ''P17S'', 1, NULL, NULL, ''AUD''),
    (1703124, 0, ''20011005'', ''10:00'', NULL, 0, NULL, ''K17'', ''CAB''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement, NumeroAppel, HeureAppel) VALUES
    (1703521, 1703021, 1, 1703120, ''TP1'', NULL, NULL), (1703522, 1703022, 1, 1703120, ''TP2'', NULL, NULL),
    (1703523, 1703023, 1, 1703120, ''TP2'', NULL, ''08:30''), (1703524, 1703024, 1, 1703120, ''TP1'', NULL, NULL),
    (1703531, 1703031, 1, 1703121, '''', NULL, NULL), (1703532, 1703032, 1, 1703121, '''', NULL, NULL),
    (1703533, 1703033, 1, 1703121, '''', NULL, NULL),
    (1703541, 1703041, 1, 1703122, '''', ''01_001'', NULL), (1703542, 1703042, 1, 1703122, '''', ''01_002'', NULL),
    (1703551, 1703051, 1, 1703123, '''', ''01_002'', NULL), (1703552, 1703052, 1, 1703123, '''', ''01_001'', NULL),
    (1703553, 1703053, 1, 1703123, '''', NULL, NULL),
    (1703561, 1703062, 1, 1703124, '''', NULL, NULL), (1703562, 1703061, 1, 1703124, '''', NULL, NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;';

-- LA COLONNE « JUGE » DE L'ORDRE DES AFFAIRES (troisieme controle du lot 7, 27/11/2026 ; FichesAudienceV2.PreparationAsync,
-- OPE_ORDRE_INSTANCE.cs:69-107). Les tables des organes de PC : les definitions de PROC_CHM.sql (joue avant). Aucune ligne dans
-- jeu.ProcedureCollectiveV2 (lue sans filtre par PROC_MPC) : les organes visent les PC 1703911-1703913 par leur identifiant.
--   - 1703130 (17/12/2001, P17S, sans section) : 2026J17671 (PC 1703911 : un JC en mission au rang 1, un JCT en mission au rang 2,
--     un JCT en fin de mission au rang 1) -> le JCT en mission, « M. TITULAIRE Luc » ; 2026J17672 (PC 1703912 : un JC seul, civilite
--     ND, sans prenom) -> « COLLEGE » ; 2026J17673, sans PC -> vide ;
--   - 1703131 (18/12/2001, P17S, section CPC.S : sanction) : 2026J17674 (PC 1703913 : un administrateur ADJ, un MDJ en fin de mission,
--     un LIQ en mission civilite PM, et un JCT) -> le liquidateur, « PMSELARL LIQUIDA » (civilite collee, le texte de RIG v2) ;
--   - 1703132 (19/12/2001, section CPC.S mais SANS chambre : pas de sanction, :69-73) : 2026J17675 (la meme PC 1703913) -> son JCT.
-- Les trois audiences ont leurs numeros attribues : « Valider » sans recalcul les refuse sans rien ecrire, la fiche se relit.
IF OBJECT_ID(N'v2.ETRE_JUGE_COMM') IS NULL
    CREATE TABLE v2.ETRE_JUGE_COMM (ETJCM_ID_ETJCM int NOT NULL PRIMARY KEY, ETJCM_ID_JUG int NOT NULL, ETJCM_ID_PRCLL int NULL,
        ETJCM_FONCTION_PC varchar(5) NOT NULL, ETJCM_FIN_MISSION bit NOT NULL, ETJCM_ID_PREVE int NULL, ETJCM_NUM_ORDRE smallint NULL);
IF COL_LENGTH('v2.ETRE_JUGE_COMM', 'ETJCM_NUM_ORDRE') IS NULL ALTER TABLE v2.ETRE_JUGE_COMM ADD ETJCM_NUM_ORDRE smallint NULL;
IF OBJECT_ID(N'v2.MANDATAIRE_PC') IS NULL
    CREATE TABLE v2.MANDATAIRE_PC (MNDPC_ID_MNDPC int NOT NULL PRIMARY KEY, MNDPC_CIVILITE varchar(7) NOT NULL, MNDPC_NOM varchar(100) NOT NULL,
        MNDPC_COMPLEMENT_NOM varchar(100) NULL);
IF OBJECT_ID(N'v2.GERER_PC') IS NULL
    CREATE TABLE v2.GERER_PC (GRRPC_ID_GRRPC int NOT NULL PRIMARY KEY, GRRPC_ID_MNDPC int NOT NULL, GRRPC_ID_PRCLL int NULL,
        GRRPC_NUM_ORDRE smallint NOT NULL, GRRPC_FONCTION_PC varchar(5) NOT NULL, GRRPC_FIN_MISSION bit NOT NULL, GRRPC_ID_PREVE int NULL);
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_PRCLL') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_PRCLL int NULL;
EXEC sp_executesql N'
INSERT INTO v2.JUGE (JUG_ID_JUG, JUG_CIVILITE, JUG_NOM, JUG_PRENOM, JUG_ACTIF) VALUES
    (1703311, ''M.'', ''TITULAIRE'', ''Luc'', 1), (1703312, ''MME'', ''SUPPLEANT'', ''Ida'', 1), (1703313, ''M.'', ''PARTI'', ''Max'', 1),
    (1703314, ''ND'', ''COLLEGE'', NULL, 1), (1703315, ''MME'', ''JUGEPC'', ''Ana'', 1);
INSERT INTO v2.ETRE_JUGE_COMM (ETJCM_ID_ETJCM, ETJCM_ID_JUG, ETJCM_ID_PRCLL, ETJCM_FONCTION_PC, ETJCM_FIN_MISSION, ETJCM_NUM_ORDRE) VALUES
    (1703721, 1703312, 1703911, ''JC'', 0, 1), (1703722, 1703313, 1703911, ''JCT'', 1, 1), (1703723, 1703311, 1703911, ''JCT'', 0, 2),
    (1703724, 1703314, 1703912, ''JC'', 0, 1), (1703725, 1703315, 1703913, ''JCT'', 0, 1);
INSERT INTO v2.MANDATAIRE_PC (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM, MNDPC_COMPLEMENT_NOM) VALUES
    (1703711, ''M.'', ''ADMINISTRA'', NULL), (1703712, ''ME'', ''MANDAFINI'', NULL), (1703713, ''PM'', ''SELARL LIQUIDA'', NULL);
INSERT INTO v2.GERER_PC (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION) VALUES
    (1703731, 1703711, 1703913, 1, ''ADJ'', 0), (1703732, 1703712, 1703913, 2, ''MDJ'', 1), (1703733, 1703713, 1703913, 3, ''LIQ'', 0);
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_ID_PRCLL) VALUES
    (1703071, ''2026J17671'', ''PREP JUGE T'', ''08'', 1703911), (1703072, ''2026J17672'', ''PREP JUGE C'', ''08'', 1703912),
    (1703073, ''2026J17673'', ''PREP SANS PC'', ''07'', NULL), (1703074, ''2026J17674'', ''PREP SANCTION'', ''08'', 1703913),
    (1703075, ''2026J17675'', ''PREP SANS CHAMBRE'', ''08'', 1703913);
INSERT INTO pcol.Section (Code, Libelle) SELECT ''CPC.S'', ''Sanctions du banc'' WHERE NOT EXISTS (SELECT 1 FROM pcol.Section WHERE Code = ''CPC.S'');
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, Chambre, Section, ANumerosAppelAttribues, TypeAudience) VALUES
    (1703130, 1, ''20011217'', ''09:00'', ''P17S'', NULL, 1, ''AUD''), (1703131, 1, ''20011218'', ''09:00'', ''P17S'', ''CPC.S'', 1, ''AUD''),
    (1703132, 1, ''20011219'', ''09:00'', NULL, ''CPC.S'', 1, ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement, NumeroAppel, HeureAppel) VALUES
    (1703571, 1703071, 1, 1703130, '''', ''01_001'', NULL), (1703572, 1703072, 1, 1703130, '''', ''01_002'', NULL),
    (1703573, 1703073, 1, 1703130, '''', ''01_003'', NULL), (1703574, 1703074, 1, 1703131, '''', ''01_001'', NULL),
    (1703575, 1703075, 1, 1703132, '''', ''01_001'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;';

-- LE MODE PC (PREAUDPC) : les colonnes « Mandataire Judiciaire » et « Administrateur Judiciaire » de l'ordre des affaires (controle
-- du lot 7, 27/11/2026 ; OPE_ORDRE_INSTANCE.cs:57-59, :119-154). 1703140 (20/12/2001, P17S, sans section, numeros attribues) :
--   - 2026J17676 (PC 1703914) : un MDJ en mission sans complement (MANDA), un LIQ en mission (LIQUI Paul), un MJ en FIN de mission
--     (FINI, ecarte ; jumeau : le MDJ), un ADJ en mission (ADMIN SCP). Ordre de la liste de la PC : fonction decroissante (MDJ avant
--     LIQ), MandatairePC_PC.cs:257 -> « [2] MANDA /LIQUI Paul » (le « / » de chacun apres Trim, le dernier retire) et « ADMIN SCP » ;
--   - 2026J17677 (PC 1703915) : un ADJ seul en mission (SOLO), un MDJ en fin de mission (ecarte) -> mandataire vide, « SOLO ».
-- Aucun juge-commissaire pour ces PC : la colonne « Juge » reste vide. Aucune ligne dans jeu.ProcedureCollectiveV2 (lue sans filtre).
EXEC sp_executesql N'
INSERT INTO v2.MANDATAIRE_PC (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM, MNDPC_COMPLEMENT_NOM) VALUES
    (1703714, ''ME'', ''MANDA'', NULL), (1703715, ''ME'', ''LIQUI'', ''Paul''), (1703716, ''ME'', ''FINI'', NULL),
    (1703717, ''M.'', ''ADMIN'', ''SCP''), (1703718, ''ME'', ''SOLO'', NULL);
INSERT INTO v2.GERER_PC (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION) VALUES
    (1703741, 1703714, 1703914, 1, ''MDJ'', 0), (1703742, 1703715, 1703914, 2, ''LIQ'', 0), (1703743, 1703716, 1703914, 3, ''MJ'', 1),
    (1703744, 1703717, 1703914, 4, ''ADJ'', 0), (1703745, 1703718, 1703915, 1, ''ADJ'', 0), (1703746, 1703716, 1703915, 2, ''MDJ'', 1);
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_ID_PRCLL) VALUES
    (1703076, ''2026J17676'', ''PREP PC ORGANES'', ''08'', 1703914), (1703077, ''2026J17677'', ''PREP PC ADMIN SEUL'', ''08'', 1703915);
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, Chambre, Section, ANumerosAppelAttribues, TypeAudience) VALUES
    (1703140, 1, ''20011220'', ''09:00'', ''P17S'', NULL, 1, ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement, NumeroAppel, HeureAppel) VALUES
    (1703576, 1703076, 1, 1703140, '''', ''01_001'', NULL), (1703577, 1703077, 1, 1703140, '''', ''01_002'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;';

-- L'ORDRE DU MANDATAIRE EN SECTION SANCTION (controle du lot 7, 27/11/2026) : RIG v2 prend le premier de la liste de la PC
-- (ListeMandatairePC_PC.FirstOrDefault, OPE_ORDRE_INSTANCE.cs:92-100), chargee par GetListeMandataireFromPC (ProcedureCollective.cs:
-- 2548 ; MandatairePC_PC.cs:257 : GRRPC_FONCTION_PC DESC, GRRPC_NUM_ORDRE, GRRPC_ID_GRRPC -- le cache, trie autrement, est coupe par
-- defaut, :208). 2026J17678 (PC 1703916), au role de l'audience de sanction 1703131 : un LIQ au rang 1 (le plus petit identifiant),
-- un MDJ au rang 2, un MDJ au rang 1 (le plus grand identifiant) -> le MDJ du rang 1 (MDJ avant LIQ, puis le rang), « MDJRANG1 ».
EXEC sp_executesql N'
INSERT INTO v2.MANDATAIRE_PC (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM, MNDPC_COMPLEMENT_NOM) VALUES
    (1703701, ''ME'', ''LIQPREMIER'', NULL), (1703702, ''ME'', ''MDJRANG2'', NULL), (1703703, ''ME'', ''MDJRANG1'', NULL);
INSERT INTO v2.GERER_PC (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION) VALUES
    (1703747, 1703701, 1703916, 1, ''LIQ'', 0), (1703748, 1703702, 1703916, 2, ''MDJ'', 0), (1703749, 1703703, 1703916, 1, ''MDJ'', 0);
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_ID_PRCLL) VALUES
    (1703078, ''2026J17678'', ''PREP SANCTION ORDRE'', ''08'', 1703916);
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement, NumeroAppel, HeureAppel) VALUES
    (1703578, 1703078, 1, 1703131, '''', ''01_002'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;';
