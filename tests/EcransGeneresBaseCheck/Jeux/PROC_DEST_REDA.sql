-- « Destinataires » (LecteurDestinatairesRedaction, EcrivainDestinatairesRedaction), lot 10 du plan « RIG v3 100 % fonctionnel »
-- (plan-676a4b19). Identifiants 2 000 6xx, roles 2026DR206xx (instances CX sans code affaire). Les tables, aux definitions des jeux qui les
-- creent aussi (PROC_CORDJRCS.sql pour PARTIE, PROC_EDI_RPJC_REN.sql pour MANDATAIRE : joues avant) ou de RIG_DEV.
-- Ce qui est retenu ou ecarte, et pourquoi : PROC_DEST_REDA.attendu.
IF COL_LENGTH('v2.INSTANCE', 'INSTN_TYPE_INSTANCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_TYPE_INSTANCE varchar(2) NULL;
IF OBJECT_ID(N'v2.PARTIE') IS NULL
    CREATE TABLE v2.PARTIE (PRT_ID_PRT int NOT NULL PRIMARY KEY, PRT_ID_INSTN int NOT NULL, PRT_NUM_ORDRE smallint NOT NULL,
        PRT_CIVILITE varchar(7) NOT NULL, PRT_DESIGNATION varchar(512) NULL, PRT_NOM varchar(512) NULL, PRT_SIREN varchar(10) NULL,
        PRT_MODE_PRESENTATION varchar(3) NULL, PRT_QUALIF_PARTIE varchar(5) NOT NULL, PRT_DATE_ACTE datetime NULL);
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_MNDTR_POS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_MNDTR_POS int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_MNDTR_PLAI') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_MNDTR_PLAI int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_EDITION_JUGEMENT') IS NULL ALTER TABLE v2.PARTIE ADD PRT_EDITION_JUGEMENT varchar(5) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_MANDATAIRE_EDITION_JUGEMENT') IS NULL ALTER TABLE v2.PARTIE ADD PRT_MANDATAIRE_EDITION_JUGEMENT varchar(5) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT') IS NULL ALTER TABLE v2.PARTIE ADD PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT varchar(5) NULL;
IF OBJECT_ID(N'v2.MANDATAIRE') IS NULL
    CREATE TABLE v2.MANDATAIRE (MNDTR_ID_MNDTR int NOT NULL PRIMARY KEY, MNDTR_NOM varchar(128) NOT NULL, MNDTR_ACTIF bit NOT NULL,
        MNDTR_NUMERO_CNBF varchar(6) NULL);
IF OBJECT_ID(N'v2.DESTINATAIRE_DIVERS') IS NULL
    CREATE TABLE v2.DESTINATAIRE_DIVERS (DTDIV_ID_DTDIV int NOT NULL PRIMARY KEY, DTDIV_ID_DCJDC int NOT NULL, DTDIV_TYPE varchar(20) NULL,
        DTDIV_DESIGNATION varchar(255) NULL, DTDIV_BLOC_ADRESSE varchar(max) NULL, DTDIV_EDITION_JUGEMENT varchar(5) NULL);
IF OBJECT_ID(N'v2.DOCUMENT_DOSSIER') IS NULL
    CREATE TABLE v2.DOCUMENT_DOSSIER (DCMDS_ID_DCMDS int NOT NULL PRIMARY KEY, DCMDS_CODE_ENTITE varchar(16) NULL, DCMDS_VALEUR_ID_METIER int NULL,
        DCMDS_CODE_MODELE_DOCUMENT varchar(30) NULL, DCMDS_ID_JUG int NULL, DCMDS_ID_GRASS int NULL, DCMDS_DATE_IMPRESSION_MINUTE datetime NULL,
        DCMDS_SUPPLEMENT_GROSSE varchar(100) NOT NULL DEFAULT (''), DCMDS_SUPPLEMENT_COPIE varchar(100) NOT NULL DEFAULT (''),
        DCMDS_SUPPLEMENT_EXPEDI varchar(100) NOT NULL DEFAULT (''));

-- 2000601 (jugement redige, grosses delivrees le 15/03/1990) : deux parties, l'une avec un mandataire postulant et un plaidant (ceux de
-- PROC_MANDATAIRE.sql, 1500101 et 1500102, joue apres : la partie ne porte que leur numero ; un mandataire ajoute ici entrerait dans sa
-- liste) ; un
-- fix-ok: lu dans le code du banc (27/11/2026) -- une ligne attendue est rognee (Program.cs:457-458) : une derniere cellule vide (le supplement
-- d'expeditions) ne se compare jamais ; les deux documents en portent donc un (1 et 0).
-- destinataire divers ; et une partie de qualite « T » (2000605), ni demandeur, ni defendeur, ni intervenant : RIG v2 ne la retient pas
-- (ChargerDestinatairesParDefaut, DestinataireREDA.cs:735-737). 2000602 (redige, sans date de delivrance) : une partie ; « Ajouter » y
-- rattache un destinataire divers (PROC_DEST_REDA.gestes). 2000603 : une partie mais AUCUN document REDA (ecartee).
EXEC sp_executesql N'
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE) VALUES
    (2000601, ''2026DR20601'', ''DEST A'', ''CX''), (2000602, ''2026DR20602'', ''DEST B'', ''CX''), (2000603, ''2026DR20603'', ''DEST C'', ''CX'');
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION) VALUES
    (2000601, 2000601, 1, ''1990-03-14'', ''1990-03-14'', NULL), (2000602, 2000602, 1, ''1990-03-15'', NULL, NULL), (2000603, 2000603, 1, ''1990-03-16'', NULL, NULL);
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_QUALIF_PARTIE, PRT_ID_MNDTR_POS, PRT_ID_MNDTR_PLAI,
                       PRT_EDITION_JUGEMENT, PRT_MANDATAIRE_EDITION_JUGEMENT, PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT) VALUES
    (2000601, 2000601, 1, ''STE'', ''DEMANDEUR DEST SARL'', ''D'', 1500101, 1500102, ''GC'', ''L'', ''X''),
    (2000602, 2000601, 2, ''STE'', ''DEFENDEUR DEST SAS'', ''F'', NULL, NULL, ''D'', NULL, NULL),
    (2000603, 2000602, 1, ''STE'', ''PARTIE B SARL'', ''D'', NULL, NULL, ''X'', NULL, NULL),
    (2000604, 2000603, 1, ''STE'', ''PARTIE SANS REDA'', ''D'', NULL, NULL, ''G'', NULL, NULL),
    (2000605, 2000601, 3, ''STE'', ''TIERS NON DESTINATAIRE'', ''T'', NULL, NULL, ''G'', NULL, NULL);
INSERT INTO v2.DESTINATAIRE_DIVERS (DTDIV_ID_DTDIV, DTDIV_ID_DCJDC, DTDIV_TYPE, DTDIV_DESIGNATION, DTDIV_BLOC_ADRESSE, DTDIV_EDITION_JUGEMENT) VALUES
    (2000601, 2000601, ''AUTRE'', ''HUISSIER DIVERS BANC'', ''12 rue du Banc 75000 PARIS'', ''E'');
INSERT INTO v2.DOCUMENT_DOSSIER (DCMDS_ID_DCMDS, DCMDS_CODE_ENTITE, DCMDS_VALEUR_ID_METIER, DCMDS_CODE_MODELE_DOCUMENT, DCMDS_DATE_IMPRESSION_MINUTE,
                                 DCMDS_SUPPLEMENT_EXPEDI) VALUES
    (2000601, ''REDA_DECI_JUD'', 2000601, ''MODDR20'', ''1990-03-15'', ''1''), (2000602, ''REDA_DECI_JUD'', 2000602, ''MODDR20'', NULL, ''0'');';

-- CE QUE LE LOT 10 DU PLAN-0b5d53ce AJOUTE (03/12/2026) : les instances filles, les adresses, l'edition par defaut calculee, les
-- destinataires institutionnels (LecteurDestinatairesRedaction, NON REPRIS leve) et le choix d'un destinataire de l'instance a l'ajout.
--   - 2000604 : instance FILLE de 2000601 (INSTN_ID_INSTN_INSTANCE_PRINCIPA), sans document REDA, sa partie 2000606 (defenderesse, un nom
--     seul : hors de la liste des parties) -- listee avec la decision de 2000601 (ChargerDestinatairesParDefaut, :741-746) ;
--   - l'adresse de la partie 2000601 (rcs.Adresse 2000601) ;
--   - 2000602 (« édition par défaut ») : mode de presentation R20, dont le document du defendeur est la copie (RefreshEditions, :411-426) ;
--   - le document de 2000602 nomme le type DDFP dans ses grosses supplementaires (6e passage : DDFP n'est plus liste, voir la fin du jeu).
--     Les tables, a leur definition de RIG_DEV ou du jeu qui les cree, si elles manquent.
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_INSTN_INSTANCE_PRINCIPA') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_INSTN_INSTANCE_PRINCIPA int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_ADRBS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_ADRBS int NULL;
IF COL_LENGTH('v2.MANDATAIRE', 'MNDTR_ID_ADRBS') IS NULL ALTER TABLE v2.MANDATAIRE ADD MNDTR_ID_ADRBS int NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_SUPPLEMENT_GROSSE') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_SUPPLEMENT_GROSSE varchar(100) NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_SUPPLEMENT_COPIE') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_SUPPLEMENT_COPIE varchar(100) NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_SUPPLEMENT_EXPEDI') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_SUPPLEMENT_EXPEDI varchar(100) NULL;
-- MODE_PRESENTATION a l'identique de PROC_MODIF_REPER.sql (joue apres), puis les colonnes des documents (types de RIG_DEV).
IF OBJECT_ID(N'v2.MODE_PRESENTATION') IS NULL
    CREATE TABLE v2.MODE_PRESENTATION (R_MODEPRESEN_VALEUR varchar(3) NOT NULL PRIMARY KEY, R_MODEPRESEN_SAISIE_REPRESENTANT bit NULL,
        R_MODEPRESEN_SAISIE_ASSISTANT bit NULL);
IF COL_LENGTH('v2.MODE_PRESENTATION', 'R_MODEPRESEN_DOC_DEMANDEUR') IS NULL ALTER TABLE v2.MODE_PRESENTATION ADD R_MODEPRESEN_DOC_DEMANDEUR varchar(5) NULL;
IF COL_LENGTH('v2.MODE_PRESENTATION', 'R_MODEPRESEN_DOC_MAND_DEMANDEUR') IS NULL ALTER TABLE v2.MODE_PRESENTATION ADD R_MODEPRESEN_DOC_MAND_DEMANDEUR varchar(5) NULL;
IF COL_LENGTH('v2.MODE_PRESENTATION', 'R_MODEPRESEN_DOC_DEFENDEUR') IS NULL ALTER TABLE v2.MODE_PRESENTATION ADD R_MODEPRESEN_DOC_DEFENDEUR varchar(5) NULL;
IF COL_LENGTH('v2.MODE_PRESENTATION', 'R_MODEPRESEN_DOC_MAND_DEFENDEUR') IS NULL ALTER TABLE v2.MODE_PRESENTATION ADD R_MODEPRESEN_DOC_MAND_DEFENDEUR varchar(5) NULL;
IF OBJECT_ID(N'v2.DESTINATAIRE_INSTITUTIONNEL') IS NULL
    CREATE TABLE v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE varchar(10) NOT NULL PRIMARY KEY, DTINS_LIBELLE varchar(100) NOT NULL,
        DTINS_BLOC_ADRESSE varchar(150) NULL, DTINS_TYPE varchar(10) NOT NULL, DTINS_CIVILITE_DEVELOPPEE varchar(500) NULL,
        DTINS_FORMULE_POLITESSE varchar(1000) NULL, DTINS_ADRESSE_MAIL varchar(1000) NULL, DTINS_NOM_COFFRE varchar(100) NULL,
        DTINS_DATE_DEMARRAGE_COFFRE datetime NULL, DTINS_ACTIF bit NOT NULL);
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite) VALUES (2000601, '5', 'RUE', 'des Destinataires', '38000', 'GRENOBLE');
SET IDENTITY_INSERT rcs.Adresse OFF;
EXEC sp_executesql N'
INSERT INTO v2.MODE_PRESENTATION (R_MODEPRESEN_VALEUR, R_MODEPRESEN_DOC_DEMANDEUR, R_MODEPRESEN_DOC_MAND_DEMANDEUR, R_MODEPRESEN_DOC_DEFENDEUR,
    R_MODEPRESEN_DOC_MAND_DEFENDEUR) VALUES (''R20'', ''G'', ''L'', ''C'', ''L'');
UPDATE v2.PARTIE SET PRT_ID_ADRBS = 2000601 WHERE PRT_ID_PRT = 2000601;
UPDATE v2.PARTIE SET PRT_MODE_PRESENTATION = ''R20'' WHERE PRT_ID_PRT = 2000602;
UPDATE v2.DOCUMENT_DOSSIER SET DCMDS_SUPPLEMENT_GROSSE = ''DDFP'' WHERE DCMDS_ID_DCMDS = 2000602;
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_ID_INSTN_INSTANCE_PRINCIPA) VALUES
    (2000604, ''2026DR20604'', ''DEST D'', ''CX'', 2000601);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION) VALUES
    (2000604, 2000604, 1, ''1990-03-14'', NULL, NULL);
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_NOM, PRT_QUALIF_PARTIE, PRT_EDITION_JUGEMENT) VALUES
    (2000606, 2000604, 1, ''STE'', ''DEFENDEUR JOINT SAS'', ''F'', ''X'');';

-- 2E PASSAGE DU LOT 10 (03/12/2026) : « Ajouter » choisit dans TOUTE la liste de l'instance hors parties (EcrivainDestinatairesRedaction.
-- CandidatsAsync). L'instance 2000602 est rattachee (INSTN_ID_PRCLL) a la procedure collective 1400101 « CHM ALPHA » de PROC_CHM.sql (joue
-- avant) -- une PC deja la : une PC de plus entrerait dans les listes de PC d'autres ecrans (CHORGANESENMASSE, DEBITEURS_MULTIPLES, MPC,
-- mesure au banc). Sa liste porte la PC « PC », ses juges en mission « JCT » et « JCS », son mandataire « MDJ » (PROC_CHM.sql) et deux
-- dirigeants « DIR » ajoutes ici (le 1er aussi « PDIR » ; DIRIGEANT_PC, que nul autre jeu ni lecteur ne lit, a sa definition de RIG_DEV).
-- La decision 2000602 a une voie de recours devant la juridiction exterieure J10EXT « VREXT » (adresse composee comme RIG v2,
-- DestinatairesEditionsLot2.cs:1438-1455 ; type de voie « BD » sans libelle : le code s'ecrit, comme dans RIG v2). VOIE_RECOURS
-- a la definition de PROC_XXAFF.sql (joue apres), plus ses colonnes de RIG_DEV -- dont
-- VRCRS_TYPE_RECOURS, que lit le suivi des IP des que VRCRS_JURIDICTION_EXTERIEURE existe (EditionsEvenement.SqlExterieure).
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_PRCLL') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_PRCLL int NULL;
IF OBJECT_ID(N'v2.VOIE_RECOURS') IS NULL
    CREATE TABLE v2.VOIE_RECOURS (VRCRS_ID_VRCRS int NOT NULL PRIMARY KEY, VRCRS_ID_DCJDC int NOT NULL);
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_TYPE_RECOURS') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_TYPE_RECOURS varchar(5) NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_JURIDICTION_EXTERIEURE') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_JURIDICTION_EXTERIEURE varchar(10) NULL;
EXEC sp_executesql N'
UPDATE v2.INSTANCE SET INSTN_ID_PRCLL = 1400101 WHERE INSTN_ID_INSTN = 2000602;
INSERT INTO jeu.DirigeantProcedureV2 (DRGPC_ID_DRGPC, DRGPC_ID_PRCLL, DRGPC_NUM_ORDRE, DRGPC_CIVILITE, DRGPC_NOM_USAGE, DRGPC_PRENOMS, DRGPC_DENOMINATION,
                             DRGPC_NUMERO_SOURCE) VALUES
    (2000661, 1400101, 1, ''M'', ''GERANT'', ''Marc'', NULL, ''DIR-661''),
    (2000662, 1400101, 2, ''PM'', NULL, NULL, ''HOLDING DEST SAS'', ''DIR-662'');
IF COLUMNPROPERTY(OBJECT_ID(N''v2.VOIE_RECOURS''), ''VRCRS_ID_VRCRS'', ''IsIdentity'') = 1 SET IDENTITY_INSERT v2.VOIE_RECOURS ON;
INSERT INTO v2.VOIE_RECOURS (VRCRS_ID_VRCRS, VRCRS_ID_DCJDC, VRCRS_JURIDICTION_EXTERIEURE) VALUES (2000661, 2000602, ''J10EXT'');
IF COLUMNPROPERTY(OBJECT_ID(N''v2.VOIE_RECOURS''), ''VRCRS_ID_VRCRS'', ''IsIdentity'') = 1 SET IDENTITY_INSERT v2.VOIE_RECOURS OFF;
IF NOT EXISTS (SELECT 1 FROM ref.TypeVoie WHERE Code = ''BD'') INSERT INTO ref.TypeVoie (Code) VALUES (''BD'');
INSERT INTO ref.Juridiction (Code, Libelle, NumeroVoie, TypeVoie, NomVoie, BoitePostale, CodePostal, LocalitePostale) VALUES
    (''J10EXT'', ''Cour d appel du banc'', ''4'', ''BD'', ''DE LA COUR'', ''12'', ''38000'', ''GRENOBLE'');';

-- 6E PASSAGE DU LOT 10 (03/12/2026) : les destinataires « references » que les supplements du document nomment
-- (LecteurDestinatairesRedaction.References, DestinataireREDA.cs:786-814). RIG v2 ne lit que la PREMIERE famille de
-- ChargerDestiInstances (DestinatairePlus.cs:197, un seul resultat lu) : l'instance 2000602, liee a la PC 1400101 sans prevention, n'a donc
-- que les intervenants de la PC. Ses supplements nomment CTRL (grosse et copie), EXPPC (copie : l'intervenant « EXP » de la PC, :91) -- listes
-- -- et JCT (un juge de la PC 1400101, PROC_CHM.sql) et DDFP (un destinataire institutionnel) -- NON listes : les juges ne sont jamais lus
-- (:110-118), les institutionnels jamais charges (ChargerDestiInstitutionnels sans appel). Le nom « EXPERT  PC » a deux espaces :
-- dbo.UniqueSpace les reduit. INTERVENANT_PC a la definition de PROC_SUPP_ACTEUR_JUD.sql (joue apres, meme PC 1400101, un intervenant sans
-- civilite ni fonction : jointure interne, ecarte), plus ses colonnes de RIG_DEV (celles de tests/ParcoursCompletCheck/Sondes/Cloture.cs).
-- Fonction CTRL et EXP, pas HUI : la cloture lit le premier huissier d'une PC (LectureCloture.cs:174-178).
EXEC sp_executesql N'
INSERT INTO jeu.IntervenantProcedureV2 (INTRP_ID_INTRP, INTRP_ID_PRCLL, INTRP_NOM, INTRP_COMPLEMENT_NOM, INTRP_CIVILITE, INTRP_FONCTION_PC) VALUES
    (2000671, 1400101, ''CONTROLEUR'', ''Banc'', ''MR'', ''CTRL''),
    (2000672, 1400101, ''EXPERT  PC'', NULL, ''MR'', ''EXP'');
UPDATE v2.DOCUMENT_DOSSIER SET DCMDS_SUPPLEMENT_GROSSE = ''DDFP;CTRL'', DCMDS_SUPPLEMENT_COPIE = ''1;CTRL;EXPPC;JCT'' WHERE DCMDS_ID_DCMDS = 2000602;';
