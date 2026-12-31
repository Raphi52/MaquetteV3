-- Jeu de LecteurInstanceJudiciaire et EcrivainInstanceJudiciaire (« Instance judiciaire », PROC_MJUD), lot 2 du plan
-- « RIG v3 100 % fonctionnel » (plan-676a4b19). Identifiants 1 200 0xx (lot 2 : 1 200 000 a 1 299 999), roles 2026x120xx :
-- rien ne croise les instances des jeux RPJC (roles 2026F13xxx et 2026F3000x, sans code affaire, donc hors de MJUD).
-- Les tables V2 lues, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 26/11/2026), seulement les
-- colonnes lues ou ecrites. jeu.InstanceV2 existe peut-etre deja (jeux joues avant, Program.cs) : elles
-- recoivent les colonnes qui leur manquent (nullables : elles ont deja des lignes), et leurs lignes passent par
-- sp_executesql -- une colonne ajoutee dans ce meme lot d'instructions n'existe pas encore quand SQL Server le compile.
-- Ce qui est retenu ou ecarte, et pourquoi : PROC_MJUD.attendu ; les gestes : PROC_MJUD.gestes ; les recherches :
-- PROC_MJUD.recherches.
IF OBJECT_ID(N'v2.PARTIE') IS NULL
    CREATE TABLE v2.PARTIE (PRT_ID_PRT int NOT NULL PRIMARY KEY, PRT_ID_INSTN int NOT NULL, PRT_NUM_ORDRE smallint NOT NULL,
        PRT_CIVILITE varchar(7) NOT NULL, PRT_DESIGNATION varchar(512) NULL, PRT_NOM varchar(512) NULL, PRT_SIREN varchar(10) NULL,
        PRT_MODE_PRESENTATION varchar(3) NULL, PRT_QUALIF_PARTIE varchar(5) NOT NULL, PRT_DATE_ACTE datetime NULL);
IF OBJECT_ID(N'v2.DECISION_JUDICIAIRE') IS NULL
    CREATE TABLE v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC int NOT NULL PRIMARY KEY, DCJDC_ID_INSTN int NOT NULL, DCJDC_NUM_ORDRE smallint NOT NULL,
        DCJDC_DATE_PREVUE datetime NULL, DCJDC_DATE datetime NULL, DCJDC_TYPE_DECISION varchar(10) NULL);

-- Les references. Types de numero de role (PROC_MJUD.Designer.cs:271) : JRCT et JROP au fond, JRREF en refere, JRIP ;
-- JRPR (prevention) est le mode MODIPR, hors de MJUD. Actes : A12 assignation (ISO 01 : la date de l'acte est celle des
-- defendeurs, non saisie), R12 requete (ISO 02 : la date de l'acte se saisit).
EXEC sp_executesql N'
INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE) VALUES
    (''CT12'', ''Contentieux du banc'', ''JRCT'', ''07''), (''REF12'', ''Référé du banc'', ''JRREF'', ''09''),
    (''IP12'', ''Injonction du banc'', ''JRIP'', ''IP''), (''PR12'', ''Prévention du banc'', ''JRPR'', ''PR'');
INSERT INTO jeu.NatureAffaireV2 (R_NATUREAFFA_VALEUR, R_NATUREAFFA_LIBELLE_ECRAN) VALUES (''N12'', ''Nature du banc'');
INSERT INTO jeu.TypeActeProcedureV2 (R_CODEACTEPR_VALEUR, R_CODEACTEPR_LIBELLE_ECRAN, R_CODEACTEPR_ISO) VALUES
    (''A12'', ''Assignation du banc'', ''01''), (''R12'', ''Requête du banc'', ''02'');
INSERT INTO jeu.ModeDelivranceV2 (R_DELIVRANCE_VALEUR, R_DELIVRANCE_LIBELLE_ECRAN) VALUES (''D12'', ''Délivrance du banc'');
';

-- Les instances. 1200001 au fond, requete (date de l'acte saisie) : celle que les gestes enregistrent. 1200002 en refere,
-- verrouillee par une demande EN COURS. 1200003 deja modifiee par une demande MJUD validee. 1200004 prevention (JRPR) :
-- ecartee. 1200005 une demande en attente (W) mais sur un AUTRE objet (une procedure du meme numero) : libre. 1200006 une demande supprimee
-- (X, pas en cours) sur 2J : libre. 1200007 injonction de payer, assignation (date de l'acte des defendeurs : 01/02/2026).
-- 1200008 une demande en reclamation (N, pas en cours) sur 2J : verrouillee. Dates d'enrolement : 15/01/2026, sauf
-- 1200007 (10/02/2026).
EXEC sp_executesql N'
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_NATURE_AFFAIRE, INSTN_CODE_ACTE_PROCE,
    INSTN_DATE_ACTE, INSTN_DATE_SAISINE_GREFFE, INSTN_DATE_ENROLEMENT, INSTN_DELIVRANCE, INSTN_IP_EUROPEENNE, INSTN_NOTE_AUDIENCE,
    INSTN_TYPE_INSTANCE, INSTN_TOP_EXPERIAN, INSTN_DATE_MAJ_INFOG, INSTN_NUMERO_SOURCE) VALUES
    (1200001, ''2026J12001'', ''ALPHA BANC c/ BETA BANC'', ''CT12'', ''N12'', ''R12'', ''20260105'', ''20260110'', ''20260115'', ''D12'', 0, NULL, ''07'', 0, ''20200101'', NULL),
    (1200002, ''2026R12002'', ''GAMMA BANC c/ DELTA BANC'', ''REF12'', ''N12'', ''R12'', ''20260105'', ''20260110'', ''20260115'', NULL, 0, NULL, ''09'', 0, NULL, NULL),
    (1200003, ''2026J12003'', ''EPSILON BANC'', ''CT12'', ''N12'', ''R12'', ''20260105'', ''20260110'', ''20260115'', NULL, 0, NULL, ''07'', 0, NULL, NULL),
    (1200004, ''2026P12004'', ''PREVENTION BANC'', ''PR12'', ''N12'', ''R12'', ''20260105'', ''20260110'', ''20260115'', NULL, 0, NULL, ''PR'', 0, NULL, NULL),
    (1200005, ''2026J12005'', ''ETA BANC'', ''CT12'', ''N12'', ''R12'', ''20260105'', ''20260110'', ''20260115'', NULL, 0, NULL, ''07'', 0, NULL, NULL),
    (1200006, ''2026J12006'', ''ZETA BANC'', ''CT12'', ''N12'', ''R12'', ''20260105'', ''20260110'', ''20260115'', NULL, 0, NULL, ''07'', 0, NULL, NULL),
    (1200007, ''2026I12007'', ''IOTA BANC c/ KAPPA BANC'', ''IP12'', ''N12'', ''A12'', NULL, ''20260205'', ''20260210'', NULL, 0, NULL, ''IP'', 0, NULL, ''SOURCE-1200007''),
    (1200008, ''2026J12008'', ''THETA BANC'', ''CT12'', ''N12'', ''R12'', ''20260105'', ''20260110'', ''20260115'', NULL, 0, NULL, ''07'', 0, NULL, NULL);
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, NomAgent) VALUES
    (1200102, ''26012000002'', ''Q'', ''MJUD'', 1, ''M. AUTRE BANC''),
    (1200103, ''26012000003'', ''V'', ''MJUD'', 0, ''M. AUTRE BANC''),
    (1200105, ''26012000005'', ''W'', ''MPC'', 0, ''M. AUTRE BANC''),
    (1200106, ''26012000006'', ''X'', ''MJUD'', 0, ''M. AUTRE BANC''),
    (1200108, ''26012000008'', ''N'', ''MJUD'', 0, ''M. AUTRE BANC'');';
INSERT INTO jeu.DemandeObjet (IdObjet, IdDemande, Nature, Valeur) VALUES
    (1200202, 1200102, 'Instance', '1200002'), (1200203, 1200103, 'Instance', '1200003'), (1200205, 1200105, 'Procedure', '1200005'),
    (1200206, 1200106, 'Instance', '1200006'), (1200208, 1200108, 'Instance', '1200008');
-- La procedure du meme numero que l'instance 1200005, celle que la demande 1200105 nomme (cle etrangere de rcs.DemandeObjet, lot 20) :
-- la liste de PROC_MPC, qui lit toutes les procedures, la montre (PROC_MPC.attendu).
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NOM_AFFAIRE, PRCLL_FORFAIT_FACTURE, PRCLL_EXTERIEUR) VALUES (1200005, 'PC BANC AUTRE OBJET', 0, 0);

-- La fiche de 1200001 : un demandeur personne morale (civilite PM, non ecrite), un defendeur ; un appel passe (2020) et un
-- futur (2099) ; une decision ; un evenement survenu, un futur et un expire (montres avec les futurs). 1200007 : son
-- defendeur porte la date de l'acte (assignation).
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_NOM, PRT_SIREN, PRT_MODE_PRESENTATION,
    PRT_QUALIF_PARTIE, PRT_DATE_ACTE) VALUES
    (1200301, 1200001, 1, 'PM', 'ALPHA BANC SARL', NULL, '412120001', 'AV', 'D', NULL),
    (1200302, 1200001, 2, 'M.', 'BETA Jean', NULL, NULL, NULL, 'F', NULL),
    (1200307, 1200007, 1, 'PM', 'KAPPA BANC SAS', NULL, NULL, NULL, 'F', '20260201');
INSERT INTO pcol.Chambre (Code) VALUES ('CH42');
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, DateAudience, Heure, TypeAudience) VALUES (1200401, '20200302', NULL, 'AUD'), (1200402, '20990504', NULL, 'AUD'); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement) VALUES
    (1200501, 1200001, 1, 1200401, ''), (1200502, 1200001, 2, 1200402, ''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN) VALUES ('JGT12', 'Jugement du banc');
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION) VALUES
    (1200601, 1200001, 1, '20200302', NULL, 'JGT12');
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN) VALUES ('EV12', 'Enrôlement du banc'), ('EV12F', 'Délai du banc');
UPDATE jeu.TypeEvenementV2 SET R_CODEEVEPRO_UTILISABLE_SAISIE = 0 WHERE R_CODEEVEPRO_VALEUR = 'EV12F'; -- jamais vide dans RIG_DEV (0 sur 649) : non proposé = 0
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE) VALUES
    (1200701, 1200001, 1, 'EV12', '20260115', 1, 0),
    (1200702, 1200001, 2, 'EV12F', '20990101', 0, 0),
    (1200703, 1200001, 3, 'EV12F', '20210101', 0, 1);

-- Lot 16 du plan-0b5d53ce (04/12/2026) : Instance.Sauve et le declencheur T_INSTANCE_MAJ_TOP_EXPERIAN de RIG_DEV
-- (SauvegardeInstanceV2.cs). 1200001 est « a diffuser » a Experian (TOP_EXPERIAN = 1) et ses deux audiences « diffusees » : sa
-- date Infogreffe change au bloc 8, donc les trois repassent a 0. 1200006 a ete mise a jour il y a une heure : sa date ne change
-- pas au bloc 11, le declencheur ne joue pas (le jumeau).
EXEC(N'UPDATE pcol.Audience SET EstDiffusee = 1 WHERE Id IN (1200401, 1200402);
UPDATE jeu.InstanceV2 SET INSTN_TOP_EXPERIAN = 1 WHERE INSTN_ID_INSTN = 1200001;
UPDATE jeu.InstanceV2 SET INSTN_DATE_MAJ_INFOG = DATEADD(hour, -1, GETDATE()) WHERE INSTN_ID_INSTN = 1200006;');
-- L'agent de la demande (IdCompte de RIG_DEV, int NULL) : Demande.Sauve y pose l'utilisateur courant (Demande.cs:605-607).
-- Lot 16 du plan-0b5d53ce (04/12/2026, objection du juge : les etapes de MJUD) : la note sur l'instance (ETP_NOTE_INSTANCE, NOTE_PROCEDURE)
-- et la reponse du defendeur (ETP_REPONSE_DEFENDEUR, REPONSE_DEFENDEUR, ses codes CODE_REPONSE), aux types de RIG_DEV (INFORMATION_SCHEMA
-- de SQL-DEV\DEV, lu le 04/12/2026) ; colonnes nullables, comme PROC_NPC.sql qui ecrit aussi jeu.NoteV2. 1200001 a une note (ordre 1)
-- et une reponse ; les codes ABS et NC sont ceux de RIG_DEV (texte coupe), OLD12 n'est plus utilisable en saisie.
-- REPONSE_DEFENDEUR : Jeux\Retires\PROC_XXAFF.sql, joue apres, la cree aussi (deux colonnes) et y insere une ligne sans arguments ; les
-- colonnes ajoutees ici restent donc nullables (NOT NULL dans RIG_DEV pour RPNDF_ARGUMENT_DEFENSE).
EXEC sp_executesql N'
INSERT INTO jeu.NoteV2 (NTPRC_ID_NTPRC, NTPRC_ID_INSTN, NTPRC_NUM_ORDRE, NTPRC_DATE, NTPRC_TEXTE_NOTE, NTPRC_ORIGINE_NOTE, NTPRC_DIFFUSABLE) VALUES
    (1200801, 1200001, 1, ''20260116'', ''Note existante du banc'', ''Greffe'', 0);
INSERT INTO jeu.TypeReponseV2 (R_CODEREPONS_VALEUR, R_CODEREPONS_LIBELLE_ECRAN, R_CODEREPONS_UTILISABLE_SAISIE, R_CODEREPONS_TEXTE_REPONSE) VALUES
    (''ABS'', ''Attendu que bien que régulièrement '', 1, ''Attendu que bien que régulièrement convoqué en chambre du conseil, le défendeur ne comparaît pas.''),
    (''NC'', ''Attendu que bien que régulièrement '', 1, ''Attendu que bien que régulièrement assigné, le défendeur ne comparaît pas.''),
    (''OLD12'', ''Code retiré du banc'', 0, ''Texte retiré'');
INSERT INTO jeu.ReponseDefendeurV2 (RPNDF_ID_RPNDF, RPNDF_ID_INSTN, RPNDF_CODE_REPONSE, RPNDF_ARGUMENT_DEFENSE) VALUES
    (1200901, 1200001, ''ABS'', ''Réponse existante du banc'');';

-- Lot 42 du plan-0b5d53ce (09/12/2026) : les sous-listes de l'instance, saisies par EtapesInstanceV2.cs (parties, appels, decision, chef de
-- demande, calendrier, evenements). Les colonnes des tables partagees (PARTIE, APPEL_AFFAIRE, DECISION_JUDICIAIRE, TYPE_DECISION...) sont
-- posees par les jeux joues apres celui-ci (PROC_MPCS.sql, PROC_RETAUD.sql...) avant les gestes ; ici, les lignes et les tables neuves,
-- aux types de RIG_DEV, colonnes nullables (Retires\PROC_XXAFF.sql insere dans ETAPE_CALENDRIER et CHEF_DEMANDE deux colonnes seulement).
IF COL_LENGTH('v2.PARTIE', 'PRT_NUMERO_SOURCE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_REFERENCES') IS NULL ALTER TABLE v2.PARTIE ADD PRT_REFERENCES varchar(50) NULL;
IF OBJECT_ID(N'v2.MODE_PRESENTATION') IS NULL
    CREATE TABLE v2.MODE_PRESENTATION (R_MODEPRESEN_VALEUR varchar(3) NOT NULL PRIMARY KEY, R_MODEPRESEN_SAISIE_REPRESENTANT bit NULL,
        R_MODEPRESEN_SAISIE_ASSISTANT bit NULL);
IF OBJECT_ID(N'v2.LISTE_CODE_ETAPE_CALENDRIER') IS NULL
    CREATE TABLE v2.LISTE_CODE_ETAPE_CALENDRIER (LCETPCAL_ID_LCETPCAL int NOT NULL PRIMARY KEY, LCETPCAL_CALENDRIER varchar(10) NOT NULL,
        LCETPCAL_NUM_ETAPE smallint NOT NULL, LCETPCAL_CODE_ETAPE_CALENDRIER varchar(10) NOT NULL, LCETPCAL_DELAI smallint NULL,
        LCETPCAL_TYPE_CLASSEMENT varchar(5) NULL, LCETPCAL_CODE_EVE_PRO varchar(10) NULL, LCETPCAL_CHAMBRE varchar(5) NULL,
        LCETPCAL_SECTION varchar(10) NULL, LCETPCAL_NB_JOUR_RECH_AUD smallint NULL);
IF OBJECT_ID(N'v2.ETAPE_CALENDRIER') IS NULL
    CREATE TABLE v2.ETAPE_CALENDRIER (ETPCA_ID_ETPCA int NOT NULL PRIMARY KEY, ETPCA_ID_INSTN int NOT NULL);
IF COL_LENGTH('v2.ETAPE_CALENDRIER', 'ETPCA_NUM_ORDRE') IS NULL ALTER TABLE v2.ETAPE_CALENDRIER ADD ETPCA_NUM_ORDRE smallint NULL;
IF COL_LENGTH('v2.ETAPE_CALENDRIER', 'ETPCA_DATE') IS NULL ALTER TABLE v2.ETAPE_CALENDRIER ADD ETPCA_DATE datetime NULL;
IF COL_LENGTH('v2.ETAPE_CALENDRIER', 'ETPCA_CODE_ETAPE_CALENDRIER') IS NULL ALTER TABLE v2.ETAPE_CALENDRIER ADD ETPCA_CODE_ETAPE_CALENDRIER varchar(10) NULL;
-- Les references : qualifiants D, F, I (ceux de Partie.CreatePartie) et DOIP, FOLD retire de la saisie ; civilites PM et M. ; le mode A
-- (attente, le defaut de Partie.Sauve ; RA vient de Retires\PROC_MODIF_REPER.sql) ; le classement PL42 ; trois audiences de la chambre CH42 (deux le 15/06/2099, a 14:00 et
-- 16:00 ; une le 22/06/2099) ; le type JGT42 ; le code chef SOM42 dont le modele porte [Somme] ; le calendrier CAL42 a deux etapes de
-- 2 et 3 semaines, la premiere appelee a la chambre CH42 (7 jours de recherche), et son evenement de creation EV12.
EXEC sp_executesql N'
INSERT INTO jeu.QualitePartieV2 (R_QUALIFPART_VALEUR, R_QUALIFPART_LIBELLE_ECRAN, R_QUALIFPART_UTILISABLE_SAISIE) VALUES
    (''D'', ''demandeur'', 1), (''DOIP'', ''demandeur à l''''injonction de payer'', 1), (''F'', ''défendeur'', 1), (''FOLD'', ''ancien défendeur'', 0),
    (''I'', ''intervenant'', 1);
IF NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = ''PM'') INSERT INTO ref.Civilite (Code, LibelleAbrege) VALUES (''PM'', ''PM'');
IF NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = ''M.'') INSERT INTO ref.Civilite (Code, LibelleAbrege) VALUES (''M.'', ''M.'');
IF NOT EXISTS (SELECT 1 FROM v2.MODE_PRESENTATION WHERE R_MODEPRESEN_VALEUR = ''A'') INSERT INTO v2.MODE_PRESENTATION (R_MODEPRESEN_VALEUR) VALUES (''A'');
INSERT INTO jeu.TypeClassementV2 (R_TYPECLASSE_VALEUR, R_TYPECLASSE_LIBELLE_ECRAN, R_TYPECLASSE_PRONONCE) VALUES (''PL42'', ''Plaidoirie du banc lot 42'', 0);
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, DateAudience, Heure, Chambre, EstAudience, TypeAudience) VALUES
    (1200411, ''20990615'', ''14:00'', ''CH42'', 1, ''AUD''), (1200412, ''20990615'', ''16:00'', ''CH42'', 1, ''AUD''), (1200413, ''20990622'', NULL, ''CH42'', 1, ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN) VALUES (''JGT42'', ''Jugement du banc lot 42'');
INSERT INTO jeu.TypeChefV2 (R_CODECHEF_VALEUR, R_CODECHEF_TEXTE_DEMANDE) VALUES (''SOM42'', ''- au paiement de la somme de [Somme] euros.'');
INSERT INTO ref.Calendrier (Code, Libelle, CodeEvenementProcedureCreation) VALUES (''CAL42'', ''Calendrier du banc'', ''EV12'');
INSERT INTO v2.LISTE_CODE_ETAPE_CALENDRIER (LCETPCAL_ID_LCETPCAL, LCETPCAL_CALENDRIER, LCETPCAL_NUM_ETAPE, LCETPCAL_CODE_ETAPE_CALENDRIER, LCETPCAL_DELAI,
    LCETPCAL_TYPE_CLASSEMENT, LCETPCAL_CHAMBRE, LCETPCAL_NB_JOUR_RECH_AUD) VALUES
    (1200451, ''CAL42'', 1, ''CONCL'', 2, ''PL42'', ''CH42'', 7), (1200452, ''CAL42'', 2, ''PLAID'', 3, NULL, NULL, NULL);';
-- L'evenement EV42, propose a la saisie (R_CODEEVEPRO_UTILISABLE_SAISIE, colonne posee aussi par les jeux suivants : meme type).
EXEC sp_executesql N'INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_UTILISABLE_SAISIE) VALUES (''EV42'', ''Dépôt du banc lot 42'', 1);';
-- Le mode A propose a la saisie (R_MODEPRESEN_UTILISABLE_SAISIE, posee aussi par Retires\PROC_MODIF_REPER.sql, joue apres : meme
-- type) ; le chef de demande et ses zones (OPE_CHEF_DEMANDE.cs:94-109), aux types des jeux PROC_IPE.sql et PROC_DBE_INJ.sql.
IF COL_LENGTH('v2.MODE_PRESENTATION', 'R_MODEPRESEN_UTILISABLE_SAISIE') IS NULL ALTER TABLE v2.MODE_PRESENTATION ADD R_MODEPRESEN_UTILISABLE_SAISIE bit NULL;
EXEC sp_executesql N'UPDATE v2.MODE_PRESENTATION SET R_MODEPRESEN_UTILISABLE_SAISIE = 1 WHERE R_MODEPRESEN_VALEUR = ''A'';';
IF OBJECT_ID(N'v2.CHEF_DEMANDE') IS NULL
    CREATE TABLE v2.CHEF_DEMANDE (CHFDM_ID_CHFDM int NOT NULL PRIMARY KEY, CHFDM_ID_INSTN int NOT NULL);
IF COL_LENGTH('v2.CHEF_DEMANDE', 'CHFDM_NUM_ORDRE') IS NULL ALTER TABLE v2.CHEF_DEMANDE ADD CHFDM_NUM_ORDRE smallint NULL;
IF COL_LENGTH('v2.CHEF_DEMANDE', 'CHFDM_CODE_CHEF') IS NULL ALTER TABLE v2.CHEF_DEMANDE ADD CHFDM_CODE_CHEF varchar(10) NULL;
IF COL_LENGTH('v2.CHEF_DEMANDE', 'CHFDM_SOMME') IS NULL ALTER TABLE v2.CHEF_DEMANDE ADD CHFDM_SOMME money NULL;
IF COL_LENGTH('v2.CHEF_DEMANDE', 'CHFDM_TEXTE_DEMANDE') IS NULL ALTER TABLE v2.CHEF_DEMANDE ADD CHFDM_TEXTE_DEMANDE varchar(8000) NULL;
-- Lot 42, 2e passe (10/12/2026) : les autres zones des sous-listes (EtapesInstanceV2.cs, en-tete) -- colonnes aux types de RIG_DEV, nullables :
-- la partie (avocats, adresse, repertorie, naissance, aide juridictionnelle, assistants, delivrance, copie), l'appel (heure d'appel,
-- commentaire), la decision (juge, greffier), la voie de recours (posee par PROC_DEST_REDA.sql, joue avant), l'evenement (auteur, texte).
-- Les lignes reprises des autres jeux : l'avocat ARD15 (Retires\PROC_MANDATAIRE.sql), le juge J17A et le greffier G17A (PROC_COMPO.sql), la
-- commune NICE du 06 (PROC_BE.sql), le pays FRA (PROC_CJRECT.sql), la civilite MR (Retires\PROC_CNI.sql). Ici : le type de recours APL42
-- (synonyme APPEL42, rubrique CNG 89d42 : date de l'acte obligatoire, date de decision interdite, comme la rubrique 89div de RIG_DEV ;
-- evenement de creation EV42) -- aucun autre jeu ne pose TYPE_RECOURS ni les tables CNG.
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_MNDTR_POS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_MNDTR_POS int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_MNDTR_PLAI') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_MNDTR_PLAI int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_REFERENCES_MANDATAIRE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_REFERENCES_MANDATAIRE varchar(32) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_ADRBS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_ADRBS int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_PRTRP') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_PRTRP int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ABREGE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ABREGE varchar(16) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_DELIVRANCE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_DELIVRANCE varchar(5) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_COPIE_DECISION') IS NULL ALTER TABLE v2.PARTIE ADD PRT_COPIE_DECISION bit NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_DATE_NAISSANCE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_DATE_NAISSANCE datetime NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_LIEU_NAISSANCE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_LIEU_NAISSANCE varchar(50) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_DEPARTEMENT_NAISS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_DEPARTEMENT_NAISS varchar(3) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ARROND_NAISSANCE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ARROND_NAISSANCE varchar(2) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_PAYS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_PAYS varchar(3) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_AIDE_JURIDIC_NUM') IS NULL ALTER TABLE v2.PARTIE ADD PRT_AIDE_JURIDIC_NUM varchar(30) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_AIDE_JURIDIC_TOTALE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_AIDE_JURIDIC_TOTALE bit NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_AIDE_JURIDIC_PARTIELLE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_AIDE_JURIDIC_PARTIELLE bit NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_TEXTE_ASSISTANCE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_TEXTE_ASSISTANCE varchar(max) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_JUG') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_JUG int NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_GRASS') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_GRASS int NULL;
IF OBJECT_ID(N'v2.VOIE_RECOURS') IS NULL
    CREATE TABLE v2.VOIE_RECOURS (VRCRS_ID_VRCRS int NOT NULL PRIMARY KEY, VRCRS_ID_DCJDC int NOT NULL);
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_TYPE_RECOURS') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_TYPE_RECOURS varchar(5) NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_JURIDICTION_EXTERIEURE') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_JURIDICTION_EXTERIEURE varchar(10) NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_NUM_ORDRE') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_NUM_ORDRE smallint NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_CODE_ACTE_PROCE') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_CODE_ACTE_PROCE varchar(3) NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_DATE_ACTE') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_DATE_ACTE datetime NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_AUTEUR_ACTE') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_AUTEUR_ACTE varchar(35) NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_TEXTE_ACTE') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_TEXTE_ACTE varchar(255) NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_QUALIF_JURIDICTION') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_QUALIF_JURIDICTION varchar(3) NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_DATE_RECEPTION') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_DATE_RECEPTION datetime NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_DATE_ENVOI') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_DATE_ENVOI datetime NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_DATE_DECISION') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_DATE_DECISION datetime NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_SENS_GENERAL') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_SENS_GENERAL varchar(5) NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_TEXTE_RECOURS') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_TEXTE_RECOURS varchar(max) NULL;
IF COL_LENGTH('v2.VOIE_RECOURS', 'VRCRS_NUMERO_SOURCE_VR') IS NULL ALTER TABLE v2.VOIE_RECOURS ADD VRCRS_NUMERO_SOURCE_VR varchar(36) NULL;
IF OBJECT_ID(N'v2.CNG_RUBRIQUE') IS NULL
    CREATE TABLE v2.CNG_RUBRIQUE (CNGRU_ID_CNGRU int NOT NULL PRIMARY KEY, CNGRU_VALEUR varchar(10) NOT NULL, CNGRU_LIBELLE varchar(100) NULL);
IF OBJECT_ID(N'v2.CNG_RUBRIQUE_CONTROLE_RIG') IS NULL
    CREATE TABLE v2.CNG_RUBRIQUE_CONTROLE_RIG (CNGRC_ID_CNGRC int NOT NULL PRIMARY KEY, CNGRC_ID_CNGRU int NOT NULL, CNGRC_TABLE varchar(50) NOT NULL,
        CNGRC_ATTRIBUT varchar(50) NOT NULL, CNGRC_OPTION_RECHERCHE_RIG varchar(20) NOT NULL, CNGRC_COMMENCE_PAR varchar(100) NULL,
        CNGRC_VALEUR_EXACTE varchar(100) NULL, CNGRC_OBLIGATOIRE bit NOT NULL, CNGRC_MESSAGE varchar(500) NULL);
EXEC sp_executesql N'
INSERT INTO jeu.TypeRecoursV2 (R_TYPERECOUR_VALEUR, R_TYPERECOUR_LIBELLE_ECRAN, R_TYPERECOUR_SYNONYME, R_TYPERECOUR_UTILISABLE_SAISIE,
    R_TYPERECOUR_CNG_RUBRIQUE, R_TYPERECOUR_CODE_EVE_PRO_CREA) VALUES (''APL42'', ''Appel du banc lot 42'', ''APPEL42'', 1, ''89d42'', ''EV42'');
INSERT INTO v2.CNG_RUBRIQUE (CNGRU_ID_CNGRU, CNGRU_VALEUR, CNGRU_LIBELLE) VALUES (1200481, ''89d42'', ''Appel du banc'');
INSERT INTO v2.CNG_RUBRIQUE_CONTROLE_RIG (CNGRC_ID_CNGRC, CNGRC_ID_CNGRU, CNGRC_TABLE, CNGRC_ATTRIBUT, CNGRC_OPTION_RECHERCHE_RIG, CNGRC_COMMENCE_PAR,
    CNGRC_VALEUR_EXACTE, CNGRC_OBLIGATOIRE, CNGRC_MESSAGE) VALUES
    (1200482, 1200481, ''VOIE_RECOURS'', ''DATE_ACTE'', ''OPERATION'', NULL, NULL, 1, ''La date de l''''acte du recours est obligatoire pour le type de recours''),
    (1200483, 1200481, ''VOIE_RECOURS'', ''DATE_DECISION'', ''OPERATION'', NULL, '''', 0,
     ''La date de décision du recours ne doit être saisie que pour les "arrêts", donc pas pour le type de recours'');';

-- ============================================================ LOT 42 (10/12/2026) : LE COURRIER DIVERS ET LA RECLAMATION DE MJUD (EtapesMjudV2.cs).
-- COURRIER_JUDICIAIRE aux types de RIG_DEV (la meme creation que PROC_MPC.sql, qui la saute ensuite) ; deux modeles d'INSTANCE de la copie de dev
-- rigv3_rep_RIGDEV_v3_20261204_110028 (lue le 10/12/2026) : COU_LIBRE (8, avec destinataire, COURR_LIBRE) et FICHE_INST (9, sans, FICHE_INSTANCE) ;
-- et MJUDINACT, inactif, du banc. Les parametres d'edition COURR_LIBRE, MJUD_RECL et MJUD_RECL_LRAR de la meme copie (FICHE_INSTANCE est pose par
-- Retires/PROC_COURRIERM.sql, JLRAR par PROC_SURVIP.sql).
IF OBJECT_ID(N'v2.COURRIER_JUDICIAIRE') IS NULL
    CREATE TABLE v2.COURRIER_JUDICIAIRE (COUJU_ID_COUJU int NOT NULL PRIMARY KEY, COUJU_CODE varchar(20) NOT NULL, COUJU_LIBELLE varchar(100) NOT NULL,
        COUJU_CODE_PRMED varchar(40) NOT NULL, COUJU_WITH_DEST bit NOT NULL, COUJU_ACTIF bit NOT NULL, COUJU_TYPE_ENTITE varchar(100) NULL);
EXEC sp_executesql N'
INSERT INTO v2.COURRIER_JUDICIAIRE (COUJU_ID_COUJU, COUJU_CODE, COUJU_LIBELLE, COUJU_CODE_PRMED, COUJU_WITH_DEST, COUJU_ACTIF, COUJU_TYPE_ENTITE) VALUES
    (8, ''COU_LIBRE'', ''Courrier libre'', ''COURR_LIBRE'', 1, 1, ''INSTANCE''),
    (9, ''FICHE_INST'', ''Fiche Instance'', ''FICHE_INSTANCE'', 0, 1, ''INSTANCE''),
    (1200491, ''MJUDINACT'', ''Courrier inactif du banc'', ''FICHE_INSTANCE'', 0, 0, ''INSTANCE'');
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''FICHE_INSTANCE'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_CODE_MAQUETTE, PRMED_CODE_PROCESSUS, PRMED_TYPE_GENERATION) VALUES
        (''FICHE_INSTANCE'', ''fiche instance'', ''3801_FICHE_INSTANCE'', ''EDIT_INS'', ''FUSION_RIG'');
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''COURR_LIBRE'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_CODE_MAQUETTE, PRMED_CODE_PROCESSUS, PRMED_TYPE_GENERATION) VALUES
        (''COURR_LIBRE'', ''courrier libre courrier divers'', ''LOT2_COURRIER_LIBRE'', ''EDIT_INS'', ''FUSION_RIG'');
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''MJUD_RECL'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_CODE_MAQUETTE, PRMED_CODE_PROCESSUS, PRMED_TYPE_GENERATION) VALUES
        (''MJUD_RECL'', ''MJUD: Réclamation'', ''LOT2_MJUD_RECL'', ''EDIT_INS'', ''FUSION_RIG'');
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''MJUD_RECL_LRAR'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_CODE_MAQUETTE, PRMED_CODE_PROCESSUS, PRMED_TYPE_GENERATION) VALUES
        (''MJUD_RECL_LRAR'', ''MJUD: Réclamation à envoyer en LRAR'', ''LOT2_MJUD_RECL_LRAR'', ''EDIT_INS'', ''FUSION_RIG'');';
