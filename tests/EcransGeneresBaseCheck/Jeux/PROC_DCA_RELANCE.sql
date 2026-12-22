-- Jeu de LecteurRelancesComptesAnnuels (« Relances comptes annuels », PROC_DCA_RELANCE), lot 1 du plan « brancher sur
-- la base les procedures encore en exemple des 5 ecrans » (plan-f7ba4de2). Identifiants 11004xx (lot 1 : 1100000 a
-- 1199999). Ce qui est retenu ou ecarte, et pourquoi : PROC_DCA_RELANCE.attendu.
-- Les tables V2 lues, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 25/11/2026), seulement les
-- colonnes lues. Le banc les cree deja en partie : les colonnes qui leur manquent sont ajoutees ; RLCRC_TYPE_RELANCE et
-- RLCRC_FACTURE sont NOT NULL dans RIG_DEV, ajoutees NULL ici parce que la table a deja des lignes (celles des
-- radiations d'office du banc). Les lignes passent par sp_executesql : une colonne ajoutee dans ce meme lot
-- d'instructions n'existe pas encore quand SQL Server le compile.
-- Les trois demandes DCA de ce jeu (1100456 a 1100458) entrent aussi a l'ecran « Comptes annuels » (PROC_DCA) : un refus
-- de depot EST une demande DCA ; PROC_DCA n'a pas de .attendu, le banc ne controle ses lignes qu'avant les jeux.
-- fix-ok: 1100414 ajoute apres mesure sur la copie de dev (route PROC_DCA_RELANCE, 25/11/2026) : des diligences closes
-- sans ligne RELANCE_RCS (table tronquee a 200 lignes) sortaient « aucune relance envoyee » ; l'etat relance fait foi.
IF OBJECT_ID(N'v2.EXERCICE') IS NULL
    CREATE TABLE v2.EXERCICE (EXRCC_ID_EXRCC int NOT NULL PRIMARY KEY, EXRCC_DATE_CLOTURE datetime NOT NULL);
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_ID_DLGRC') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_ID_DLGRC int NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_ID_DMND_RECLA') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_ID_DMND_RECLA int NULL;
IF OBJECT_ID(N'v2.DEMANDE') IS NULL
    CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_ID_DSRCS int NULL, DMND_ID_ACTRC int NULL,
        DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_CODE_PROSS varchar(40) NULL,
        DMND_DATE_CREATION datetime NULL, DMND_DATE_VALIDATION datetime NULL);

-- Les dossiers (rcs.Identite et rec.DossierRcs : meme identifiant) et l'action de chaque diligence.
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1100401, 'Morale'), (1100402, 'Morale'), (1100403, 'Morale'), (1100404, 'Morale'), (1100405, 'Morale'), (1100406, 'Morale'), (1100407, 'Morale'), (1100408, 'Morale'), (1100409, 'Morale'), (1100410, 'Morale'), (1100411, 'Morale'), (1100412, 'Morale'), (1100413, 'Morale'), (1100414, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (1100401, 1100401, '511000401', NULL, N'RELANCE ALPHA SARL'), (1100402, 1100402, '511000402', NULL, N'RELANCE BETA SAS'),
    (1100403, 1100403, '511000403', NULL, N'RELANCE GAMMA SARL'), (1100404, 1100404, '511000404', NULL, N'RELANCE DELTA SAS'),
    (1100405, 1100405, '511000405', NULL, N'RELANCE EPSILON SARL'), (1100406, 1100406, '511000406', NULL, N'RELANCE ZETA SAS'),
    (1100407, 1100407, '511000407', NULL, N'RELANCE ETA SARL'), (1100408, 1100408, '511000408', NULL, N'RELANCE THETA SAS'),
    (1100409, 1100409, '511000409', NULL, N'RELANCE IOTA SARL'), (1100410, 1100410, NULL, NULL, N'RELANCE KAPPA SAS'),
    (1100411, 1100411, '511000411', NULL, N'RELANCE LAMBDA SARL'), (1100412, 1100412, '511000412', NULL, N'RELANCE MU SAS'),
    (1100413, 1100413, '511000413', NULL, N'RELANCE NU SARL'), (1100414, 1100414, '511000414', NULL, N'RELANCE XI SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', '2018B' + RIGHT(CAST(v.Id AS varchar(7)), 5), v.Siren, '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0
FROM (VALUES (1100401, '511000401'), (1100402, '511000402'), (1100403, '511000403'), (1100404, '511000404'),
             (1100405, '511000405'), (1100406, '511000406'), (1100407, '511000407'), (1100408, '511000408'),
             (1100409, '511000409'), (1100410, NULL), (1100411, '511000411'), (1100412, '511000412'),
             (1100413, '511000413'), (1100414, '511000414')) AS v (Id, Siren);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification)
SELECT v.Id, v.Id, NULL, 'SDCA', 'C', 'V', 0
FROM (VALUES (1100401), (1100402), (1100403), (1100404), (1100405), (1100406), (1100407), (1100408), (1100409),
             (1100410), (1100411), (1100412), (1100413), (1100414)) AS v (Id);
SET IDENTITY_INSERT rec.ActionRegistre OFF;

EXEC sp_executesql N'
-- Une diligence par dossier (meme identifiant que le dossier et son action).
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance,
    DateRegularisation) VALUES
    (1100401, 1100401, ''SDCA'', ''1'', ''1'', NULL),   -- « A faire 1ere relance » : a relancer
    (1100402, 1100402, ''SDCA'', ''1'', ''2'', NULL),   -- relance 1 envoyee, delai en cours
    (1100403, 1100403, ''SDCA'', ''1'', ''2'', NULL),   -- relance 1 envoyee et facturee, delai expire : reste une relance
    (1100404, 1100404, ''SDCA'', ''1'', ''4'', NULL),   -- mise en demeure (relance 2, SMD), deux exercices
    (1100405, 1100405, ''SDCA'', ''1'', ''2'', NULL),   -- reclamation sur l''exercice relance
    (1100406, 1100406, ''SDCA'', ''1'', ''2'', NULL),   -- refus de depot APRES la relance
    (1100407, 1100407, ''SDCA'', ''1'', ''2'', NULL),   -- refus de depot AVANT la relance : pas un refus (jumeau de 406)
    (1100408, 1100408, ''SDCA'', ''9'', ''2'', DATEADD(DAY, -3, @aujourdhui)),  -- close regularisee : depot tardif
    (1100409, 1100409, ''SDCA'', ''8'', ''2'', NULL),   -- close non regularisee
    (1100410, 1100410, ''SDCA'', ''1'', ''0'', NULL),   -- ouverte, aucun courrier encore (sans SIREN : le numero de gestion)
    (1100411, 1100411, ''SDCA'', ''1'', ''4'', NULL),   -- passee a l''injonction (IDCA avec instance) : ecartee
    (1100412, 1100412, ''SDCA'', ''1'', ''4'', NULL),   -- relance IDCA SANS instance : reste une relance (jumeau de 411)
    (1100413, 1100413, ''SASSOSCI'', ''1'', ''1'', NULL), -- autre surveillance : ecartee (jumeau de 401)
    -- close regularisee, etat relance 6 (« 3eme phase faite ») mais AUCUNE ligne RELANCE_RCS : la relance est envoyee
    -- (l''etat de la diligence fait foi) -- jumeau 410 (etat 0, sans relance : en cours)
    (1100414, 1100414, ''SDCA'', ''9'', ''6'', DATEADD(DAY, -1, @aujourdhui)); SET IDENTITY_INSERT rcs.Diligence OFF;

SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite,
    TypeRelance, IdInstance, EstFacturee) VALUES
    (1100421, 1100402, 1, DATEADD(DAY, -10, @aujourdhui), DATEADD(DAY, 20, @aujourdhui), ''S'', NULL, 0),
    (1100422, 1100403, 1, DATEADD(DAY, -40, @aujourdhui), DATEADD(DAY, -10, @aujourdhui), ''S'', NULL, 1),
    (1100423, 1100404, 1, DATEADD(DAY, -60, @aujourdhui), DATEADD(DAY, -30, @aujourdhui), ''S'', NULL, 0),
    (1100424, 1100404, 2, DATEADD(DAY, -20, @aujourdhui), DATEADD(DAY, -5, @aujourdhui), ''SMD'', NULL, 0),
    (1100425, 1100405, 1, DATEADD(DAY, -30, @aujourdhui), @aujourdhui, ''S'', NULL, 0),
    (1100426, 1100406, 1, DATEADD(DAY, -30, @aujourdhui), @aujourdhui, ''S'', NULL, 0),
    (1100427, 1100407, 1, DATEADD(DAY, -30, @aujourdhui), @aujourdhui, ''S'', NULL, 0),
    (1100428, 1100408, 1, DATEADD(DAY, -50, @aujourdhui), DATEADD(DAY, -20, @aujourdhui), ''S'', NULL, 1),
    (1100429, 1100409, 1, DATEADD(DAY, -400, @aujourdhui), NULL, ''S'', NULL, 0),
    (1100430, 1100411, 1, DATEADD(DAY, -70, @aujourdhui), DATEADD(DAY, -40, @aujourdhui), ''S'', NULL, 0),
    (1100431, 1100411, 2, DATEADD(DAY, -15, @aujourdhui), NULL, ''IDCA'', 1100499, 0),
    (1100432, 1100412, 1, DATEADD(DAY, -70, @aujourdhui), DATEADD(DAY, -40, @aujourdhui), ''S'', NULL, 0),
    (1100433, 1100412, 2, DATEADD(DAY, -15, @aujourdhui), NULL, ''IDCA'', NULL, 0); SET IDENTITY_INSERT rcs.Relance OFF;

-- Les exercices relances (EXRCC_ID_DLGRC) ; 1100445 porte la demande de reclamation.
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DLGRC, EXRCC_ID_DMND_RECLA) VALUES
    (1100441, ''20241231'', 1100401, NULL), (1100442, ''20241231'', 1100402, NULL), (1100443, ''20241231'', 1100403, NULL),
    (1100444, ''20231231'', 1100404, NULL), (1100454, ''20241231'', 1100404, NULL), (1100445, ''20241231'', 1100405, 1100455),
    (1100446, ''20241231'', 1100406, NULL), (1100447, ''20241231'', 1100407, NULL), (1100448, ''20241231'', 1100408, NULL),
    (1100449, ''20221231'', 1100409, NULL), (1100450, ''20241231'', 1100410, NULL), (1100452, ''20241231'', 1100412, NULL),
    (1100453, ''20231231'', 1100414, NULL);

-- Les refus de depot (DCA, etat O) : 1100456 apres la relance de 406, 1100457 avant celle de 407. Et 1100458, un depot
-- recu apres la relance IDCA SANS instance de 412 : il n''entre PAS a l''ecran « Injonctions comptes annuels »
-- (jumeau des depots de PROC_DCA_INJ.sql, dont l''injonction porte une instance) ; un depot qualifie (Q) ne change pas
-- la relance de 412.
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_ID_DSRCS, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION,
    DMND_DATE_VALIDATION) VALUES
    (1100456, 1100406, ''2601100456'', ''O'', ''DCA'', DATEADD(DAY, -5, @aujourdhui), DATEADD(DAY, -5, @aujourdhui)),
    (1100457, 1100407, ''2601100457'', ''O'', ''DCA'', DATEADD(DAY, -90, @aujourdhui), DATEADD(DAY, -90, @aujourdhui)),
    (1100458, 1100412, ''2601100458'', ''Q'', ''DCA'', DATEADD(DAY, -1, @aujourdhui), NULL);',
    N'@aujourdhui datetime', @aujourdhui;

-- ---------------------------------------------------------------- LA RELANCE DUE ET SON GESTE (plan « RIG v3 100 %
-- fonctionnel », lot 8, 26/11/2026 ; identifiants 18004xx, lot 8 : 1800000 a 1899999). La regle « A relancer » de
-- LecteurRelancesComptesAnnuels (requetes SDCA / RSURV / 2 et 3 de RIG_DEV) lit les colonnes d'exercice ci-dessous ; le
-- geste (EcrivainRelancesComptesAnnuels, PROC_DCA_RELANCE.gestes) ecrit aussi l'etat EDI de la diligence, l'auteur et
-- l'intervenant de la relance, la demande RSURV et son courrier. Types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de
-- SQL-DEV\DEV, lu le 26/11/2026), ajoutes NULL ici parce que les tables ont deja des lignes d'autres jeux.
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_DEPOSE') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_DEPOSE bit NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_NON_APPROBATION_COMPTES') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_NON_APPROBATION_COMPTES bit NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_LIMITE_DEPOT') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_LIMITE_DEPOT datetime NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_ETAT_DCA') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_ETAT_DCA varchar(2) NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_DATE_RELANCE') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_DATE_RELANCE datetime NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NUM_INDICATIF') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NUM_INDICATIF varchar(14) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_LES_NUMEROS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_LES_NUMEROS varchar(128) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_TEXTE_PARAMETRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_TEXTE_PARAMETRE varchar(max) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_DMND_MERE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_DMND_MERE int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM_UTILISATEUR') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM_UTILISATEUR varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_EN_COURS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_EN_COURS bit NULL;
-- Les reglages de relance (NATURE_DILIGENCE_PARAM) et les parametres d'edition (PARAMETRE_EDITION, cle PRMED_CODE) : les
-- colonnes lues, aux types de RIG_DEV.
-- fix-ok: mesure le 26/11/2026 (banc reuni avec le lot 6 de main) -- ce jeu passe AVANT PROC_REGJUD.sql (ordre des noms) et creait
-- PARAMETRE_EDITION sans les colonnes que REGJUD insere (PRMED_LISTE...) : « Invalid column name ». Il la cree maintenant avec
-- les colonnes des deux jeux, aux types de RIG_DEV ; celles qu'un jeu ne remplit pas ont le defaut de RIG_DEV ou sont NULL.
IF OBJECT_ID(N'v2.PARAMETRE_EDITION') IS NULL
    CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(100) NOT NULL,
        PRMED_RECTO_VERSO bit NOT NULL DEFAULT 0, PRMED_AFFICHER_AVANT_IMPRESSION bit NOT NULL DEFAULT 0, PRMED_CODE_CFECP varchar(50) NULL,
        PRMED_LISTE varchar(4000) NOT NULL DEFAULT '', PRMED_CODE_ENTITE_SOURCE varchar(16) NULL, PRMED_CODE_PROCESSUS varchar(40) NULL,
        PRMED_CODE_MAQUETTE varchar(40) NULL, PRMED_TYPE_GENERATION varchar(15) NULL, PRMED_NOMBRE_EXEMPLAIRES int NOT NULL DEFAULT 1,
        PRMED_READ_ONLY bit NOT NULL DEFAULT 0, PRMED_NUM_GROUPE_IMPRESSION varchar(30) NULL, PRMED_TRIBUNAL_DIGITAL_NATURE_DOC varchar(50) NULL);
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_RECTO_VERSO') IS NULL
    ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_RECTO_VERSO bit NOT NULL CONSTRAINT DF_BancRelance_Recto DEFAULT 0 WITH VALUES;
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_AFFICHER_AVANT_IMPRESSION') IS NULL
    ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_AFFICHER_AVANT_IMPRESSION bit NOT NULL CONSTRAINT DF_BancRelance_Afficher DEFAULT 0 WITH VALUES;

-- La liste des dossiers relances (lot 5 du plan-0b5d53ce, 03/12/2026 ; RelancesRsurv.ListeDossiersAsync) : sa demande d'edition
-- FUSION_ASPOSE et son flux XML dans la GED (GED_RIG, colonnes et types de RIG_DEV ; creee ici avant PROC_IMAGE.sql, qui la cree a
-- l'identique sans sa cle GDRG_ID_GED_RIG). Les reglages RSURV sans numero de SDCA et le parametre LRNDCA_1_LIST_IMP de RIG_DEV
-- (NATURE_DILIGENCE_PARAM, PARAMETRE_EDITION, lus le 03/12/2026), l'en-tete et le pied des editions du greffe (PARAM_EDITIONS).
IF OBJECT_ID(N'v2.GED_RIG') IS NULL
    CREATE TABLE v2.GED_RIG (GDRG_NUM_DOCUMENT varchar(40) NOT NULL PRIMARY KEY, GDRG_EXTENSION varchar(10) NOT NULL,
        GDRG_FICHIER varbinary(max) NULL, GDRG_FICHIER_PDF varbinary(max) NULL, GDRG_LOGIN_NT_ARCHIVAGE varchar(35) NOT NULL,
        GDRG_DATE_ARCHIVAGE datetime NOT NULL, GDRG_LOGIN_NT_EXTRACTION varchar(35) NULL, GDRG_DATE_EXTRACTION datetime NULL,
        GDRG_PATH_EXTRACTION varchar(2000) NULL, GDRG_REFERENCE varchar(200) NULL, GDRG_NOM_FICHIER varchar(160) NULL,
        GDRG_NB_PAGE int NULL);
IF COL_LENGTH('v2.GED_RIG', 'GDRG_ID_GED_RIG') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_ID_GED_RIG int NULL;
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_LIBELLE_DOCUMENT') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_LIBELLE_DOCUMENT varchar(255) NULL;
-- PARAM_EDITIONS a la forme de la copie de dev (lot 11 du plan-e9308773, 20/12/2026) : ses 17 colonnes, aux types de RIG v2
-- (D:\RigApplication\Source\BaseDeDonnées\RigDatabase\dbo\Tables\PARAM_EDITIONS.sql), toutes lues sur la copie de dev par le banc EditionsCheck
-- (MoteurModelesHtml.GreffeAsync, FluxEtapesJudiciaires, BordereauNumerisation). La meme creation dans PROC_DEP.sql et Retires/PROC_GESTBOD.sql :
-- le premier joue la fait. Une colonne manquante faisait tomber les editions qui la lisent (PRMED_VILLE_MAJ : PROC_DCA « Créer » en 500).
IF OBJECT_ID(N'v2.PARAM_EDITIONS') IS NULL
    CREATE TABLE v2.PARAM_EDITIONS (PRMED_NOM_MIN varchar(128) NULL, PRMED_NOM_MAJ varchar(128) NULL, PRMED_DE_NOM_MIN varchar(128) NULL,
        PRMED_DE_NOM_MAJ varchar(128) NULL, PRMED_VILLE_MIN varchar(35) NULL, PRMED_VILLE_MAJ varchar(35) NULL, PRMED_DE_VILLE_MIN varchar(35) NULL,
        PRMED_DE_VILLE_MAJ varchar(35) NULL, PRMED_ABREGE_MIN varchar(35) NULL, PRMED_ABREGE_MAJ varchar(35) NULL, PRMED_ADRESSE_MIN varchar(max) NULL,
        PRMED_ADRESSE_MAJ varchar(max) NULL, PRMED_ADRESSE_ENTETE1 varchar(max) NULL, PRMED_ADRESSE_ENTETE2 varchar(max) NULL,
        PRMED_TELEPHONE varchar(30) NULL, PRMED_TELECOPIE varchar(30) NULL, PRMED_ADRESSE_TRIBUNAL varchar(max) NULL);
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NUM_DOCUMENT_FLUX') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NUM_DOCUMENT_FLUX varchar(40) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LIBELLE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LIBELLE_SOURCE varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_MAQUETTE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_MAQUETTE varchar(40) NULL;
-- Les deux colonnes que « Visualiser » d'une edition non produite lit en plus (lot 11 du plan-e9308773) : la date de pre-generation
-- (MoteurModelesHtml.EditionAsync, lot 1) et l'observation (Facture.DocumentAsync, lot 2), aux types de RIG v2 (RigDatabase\dbo\Tables\
-- DEMANDE_EDITION.sql:22 et :66). Sans elles, le banc tombait (500) sur la lettre d'envoi du DCA d'ALPHA (Program.cs:1108).
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_DATE_PRE_GENERATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_DATE_PRE_GENERATION datetime NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_OBSERVATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_OBSERVATION varchar(max) NULL;
INSERT INTO rcs.NatureDiligence (Code) SELECT 'SDCA' WHERE NOT EXISTS (SELECT 1 FROM rcs.NatureDiligence WHERE Code = 'SDCA');
SET IDENTITY_INSERT rcs.ReglageDiligence ON; INSERT INTO rcs.ReglageDiligence (Id, NatureDiligence, CodeProcessus, Ordre, Nom, Valeur, Niveau)
SELECT v.*, 'Nature' FROM (VALUES (1800591, 'SDCA', 'RSURV', NULL, 'EditionListAspose', '1'), (1800592, 'SDCA', 'RSURV', NULL, 'CodeParamEditionListAspose', 'LRNDCA_1_LIST_IMP'),
       (1800593, 'SDCA', 'RSURV', NULL, 'TypeDossier', 'B,D'), (1800594, 'SDCA', 'RSURV', NULL, 'DelaiSupplementaire', '15'),
       (1800595, 'SDCA', 'RSURV', NULL, 'JusquaCeJourOuPeriode', '0')) AS v (Id, NatureDiligence, CodeProcessus, Ordre, Nom, Valeur); SET IDENTITY_INSERT rcs.ReglageDiligence OFF;
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_CODE_MAQUETTE, PRMED_TYPE_GENERATION)
VALUES ('LRNDCA_1_LIST_IMP', N'Liste des dossiers pour relance pour non dépôt DCA', N'Liste dossiers 1ere relance DCA', 'LOT2_SDCA_1_LST_DOSS', 'FUSION_ASPOSE');

-- Les dossiers des jumeaux de la regle « A relancer » (lot 8) : 1800402 est radie.
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1800401, 'Morale'), (1800402, 'Morale'), (1800403, 'Morale'), (1800404, 'Morale'), (1800405, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (1800401, 1800401, '518004401', NULL, N'RELANCE OMICRON SAS'), (1800402, 1800402, '518004402', NULL, N'RELANCE PI SARL'),
    (1800403, 1800403, '518004403', NULL, N'RELANCE RHO SAS'), (1800404, 1800404, '518004404', NULL, N'RELANCE SIGMA SARL'),
    (1800405, 1800405, '518004405', NULL, N'RELANCE TAU SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise, DateRadiation)
SELECT v.Id, v.Id, 'B1', '2026B18' + RIGHT(CAST(v.Id AS varchar(7)), 3), v.Siren, '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, v.Radiation
FROM (VALUES (1800401, '518004401', CAST(NULL AS datetime)), (1800402, '518004402', CAST('20250601' AS datetime)),
             (1800403, '518004403', CAST(NULL AS datetime)), (1800404, '518004404', CAST(NULL AS datetime)),
             (1800405, '518004405', CAST(NULL AS datetime))) AS v (Id, Siren, Radiation);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification)
SELECT v.Id, v.Id, NULL, 'SDCA', 'C', 'V', 0 FROM (VALUES (1800401), (1800402), (1800403), (1800404), (1800405)) AS v (Id);
SET IDENTITY_INSERT rec.ActionRegistre OFF;

EXEC sp_executesql N'
-- Les exercices des diligences existantes : 403 et 404 sont DUS (relance 1, resp. 2, echue ; exercice non depose, limite
-- de depot passee, etat DCA de la relance faite). 402 (limite de la relance 1 a {J+20}) et 407 (limite le jour meme : la
-- requete dit « < aujourd''hui ») ont le meme exercice mais ne sont pas dus -- jumeaux de 403. 454, le second exercice de
-- 404, est depose : 404 reste due par 444, et le geste ne relance que 444.
UPDATE v2.EXERCICE SET EXRCC_DEPOSE = 0, EXRCC_NON_APPROBATION_COMPTES = 0, EXRCC_LIMITE_DEPOT = DATEADD(DAY, -200, @aujourdhui),
    EXRCC_ETAT_DCA = ''22'' WHERE EXRCC_ID_EXRCC IN (1100442, 1100443, 1100447);
UPDATE v2.EXERCICE SET EXRCC_DEPOSE = 0, EXRCC_NON_APPROBATION_COMPTES = 0, EXRCC_LIMITE_DEPOT = DATEADD(DAY, -500, @aujourdhui),
    EXRCC_ETAT_DCA = ''44'' WHERE EXRCC_ID_EXRCC = 1100444;
UPDATE v2.EXERCICE SET EXRCC_DEPOSE = 1, EXRCC_NON_APPROBATION_COMPTES = 0, EXRCC_LIMITE_DEPOT = DATEADD(DAY, -200, @aujourdhui),
    EXRCC_ETAT_DCA = ''44'' WHERE EXRCC_ID_EXRCC = 1100454;

-- Les jumeaux de 403 (relance 1 echue le {J-10}, exercice a relancer) : 1800401 a une demande DCA en attente (W), 1800402
-- est radie, 1800403 a son exercice depose -- aucun n''est du. 1800404 est du (etat relance 2, relance 1 echue) mais porte
-- deja une relance 2 : le geste le refuse au message de RIG v2. 1800405 (lot 5 du plan-0b5d53ce) est 403 a l''identique, mais sa
-- forme juridique n''impose jamais le depot (« 0 ») : la requete SDCA / RSURV / 2 de RIG_DEV l''ecarte (INSCRIT_PM, plus bas).
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES
    (1800401, 1800401, ''SDCA'', ''1'', ''2''), (1800402, 1800402, ''SDCA'', ''1'', ''2''),
    (1800403, 1800403, ''SDCA'', ''1'', ''2''), (1800404, 1800404, ''SDCA'', ''1'', ''2''), (1800405, 1800405, ''SDCA'', ''1'', ''2''); SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite,
    TypeRelance, IdInstance, EstFacturee, Auteur, Intervenant) VALUES
    (1800421, 1800401, 1, DATEADD(DAY, -40, @aujourdhui), DATEADD(DAY, -10, @aujourdhui), ''S'', NULL, 0, ''3'', ''1''),
    (1800422, 1800402, 1, DATEADD(DAY, -40, @aujourdhui), DATEADD(DAY, -10, @aujourdhui), ''S'', NULL, 0, ''3'', ''1''),
    (1800423, 1800403, 1, DATEADD(DAY, -40, @aujourdhui), DATEADD(DAY, -10, @aujourdhui), ''S'', NULL, 0, ''3'', ''1''),
    (1800424, 1800404, 1, DATEADD(DAY, -40, @aujourdhui), DATEADD(DAY, -10, @aujourdhui), ''S'', NULL, 0, ''3'', ''1''),
    (1800425, 1800404, 2, DATEADD(DAY, -1, @aujourdhui), DATEADD(DAY, 14, @aujourdhui), ''S'', NULL, 0, ''4'', ''1''),
    (1800426, 1800405, 1, DATEADD(DAY, -40, @aujourdhui), DATEADD(DAY, -10, @aujourdhui), ''S'', NULL, 0, ''3'', ''1''); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DLGRC, EXRCC_ID_DMND_RECLA, EXRCC_DEPOSE,
    EXRCC_NON_APPROBATION_COMPTES, EXRCC_LIMITE_DEPOT, EXRCC_ETAT_DCA) VALUES
    (1800441, ''20241231'', 1800401, NULL, 0, 0, DATEADD(DAY, -200, @aujourdhui), ''22''),
    (1800442, ''20241231'', 1800402, NULL, 0, 0, DATEADD(DAY, -200, @aujourdhui), ''22''),
    (1800443, ''20241231'', 1800403, NULL, 1, 0, DATEADD(DAY, -200, @aujourdhui), ''22''),
    (1800444, ''20241231'', 1800404, NULL, 0, 0, DATEADD(DAY, -200, @aujourdhui), ''22''),
    (1800445, ''20241231'', 1800405, NULL, 0, 0, DATEADD(DAY, -200, @aujourdhui), ''22'');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_ID_DSRCS, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION) VALUES
    (1800456, 1800401, ''2601800456'', ''W'', ''DCA'', DATEADD(DAY, -2, @aujourdhui));

-- Les reglages de RIG_DEV pour les relances 2 et 3 des SDCA (NATURE_DILIGENCE_PARAM, ids 5, 7, 13, 9, 10, 14, lus le
-- 26/11/2026) et leurs parametres d''edition (PARAMETRE_EDITION LOT2_MDDCA, LOT2_APDCA, meme jour).
SET IDENTITY_INSERT rcs.ReglageDiligence ON; INSERT INTO rcs.ReglageDiligence (Id, NatureDiligence, CodeProcessus, Ordre, Nom, Valeur, Niveau)
SELECT v.*, ''Nature'' FROM (VALUES
    (1800451, ''SDCA'', ''RSURV'', 2, ''CodeParamEdition'', ''LOT2_MDDCA''), (1800452, ''SDCA'', ''RSURV'', 2, ''DelaiRelance'', ''Jour=15''),
    (1800453, ''SDCA'', ''RSURV'', 2, ''FileImpression'', ''AMIRCSRBE''), (1800454, ''SDCA'', ''RSURV'', 3, ''CodeParamEdition'', ''LOT2_APDCA''),
    (1800455, ''SDCA'', ''RSURV'', 3, ''DelaiRelance'', ''Jour=15''), (1800457, ''SDCA'', ''RSURV'', 3, ''FileImpression'', ''AMIRCSRBE'')) AS v (Id, NatureDiligence, CodeProcessus, Ordre, Nom, Valeur); SET IDENTITY_INSERT rcs.ReglageDiligence OFF;
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_RECTO_VERSO, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_CODE_CFECP) VALUES
    (''LOT2_MDDCA'', ''Relance Greffe MD DCA'', 1, 0, NULL), (''LOT2_APDCA'', ''Relance Greffe AP DCA'', 1, 0, NULL);',
    N'@aujourdhui datetime', @aujourdhui;
-- ---------------------------------------------------------------- LA RELANCE 1 (lot 8, 26/11/2026 ; identifiants 18005xx) :
-- les exercices JAMAIS relances, recherche SDCA / RSURV / 1 de RIG_DEV et enveloppe du moteur aux criteres par defaut
-- (LecteurRelancesComptesAnnuels.ExerciceRelance1Sql). Colonnes et types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV,
-- lu le 26/11/2026), seulement celles que la requete lit ; NULL quand la table a deja des lignes d'autres jeux. EXRCC_ID_DSRCS :
-- a l'identique de PROC_MDIL.sql (qui passe apres ce jeu). Les tables INSCRIT_PM, FORME_JURIDIQUE_UTI, CODE_MENTION et
-- DILIGENCE_RCS_EXCLUE sont deja creees par PROC_BE.sql et PROC_DBE_RELANCE.sql (avant ce jeu, ordre des noms).
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_ID_DSRCS') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_ID_DSRCS int NULL;
IF COL_LENGTH('v2.CODE_SOLUTION', 'R_CODESOLUTI_SURVEILLANCE_DCA') IS NULL ALTER TABLE v2.CODE_SOLUTION ADD R_CODESOLUTI_SURVEILLANCE_DCA bit NULL;
IF COL_LENGTH('v2.CODE_CLOTURE', 'R_CODECLOTUR_SURVEILLANCE_DCA') IS NULL ALTER TABLE v2.CODE_CLOTURE ADD R_CODECLOTUR_SURVEILLANCE_DCA bit NULL;
IF OBJECT_ID(N'v2.DIRIGEANT') IS NULL
    CREATE TABLE v2.DIRIGEANT (DRGNT_ID_DRGNT int NOT NULL PRIMARY KEY, DRGNT_ID_DSRCS int NULL, DRGNT_NUM_ORDRE int NOT NULL,
        DRGNT_SUPPRIME bit NOT NULL, DRGNT_FONCTION_DIRIGEANT varchar(5) NOT NULL);
IF OBJECT_ID(N'v2.DIRIGEANT_PP') IS NULL CREATE TABLE v2.DIRIGEANT_PP (DRGPP_ID_DRGPP int NOT NULL PRIMARY KEY, DRGPP_ID_DRGNT int NULL);
IF OBJECT_ID(N'v2.DIRIGEANT_PM') IS NULL
    CREATE TABLE v2.DIRIGEANT_PM (DRGPM_ID_DRGPM int NOT NULL PRIMARY KEY, DRGPM_ID_DRGNT int NULL, DRGPM_FORME_JURIDIQUE_UTI varchar(10) NULL);

-- Les dossiers. Retenus : 501 (B1, forme juridique a depot obligatoire « 1 »), 502 (D1, forme « 3 » dont le seul associe
-- ASNC est une personne morale de forme « 1 » ; deux exercices, celui de 2023 deja lie a une diligence close : RIG v2
-- l'avertit), 511 (deux exercices, celui de 2024 exclu de la nature SDCA : seul celui de 2023 reste). Ecartes, chacun avec
-- son jumeau retenu :
--   503 forme « 3 » avec un associe ASNC personne physique -- jumeau 502 ; 504 forme « 0 » (jamais) -- jumeau 501 ;
--   505 type C1 (TypeDossier « B,D ») -- jumeaux 501 (B1) et 502 (D1) ; 506 exercice depose -- jumeau 501 ;
--   507 limite de depot le jour meme (« < aujourd'hui ») -- jumeau 501 (limite passee) ; 508 etat DCA « 22 » (deja relance)
--   -- jumeau 501 (« 00 ») ; 509 demande DCA en attente (W) -- jumeau 501 ; 510 exercice porte par une diligence SDCA en cours
--   deja relancee (etat relance 2) -- jumeau 502 (diligence close) ; 512 societe dissoute -- jumeau 501.
SET IDENTITY_INSERT rcs.Identite ON;
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) SELECT v.Id, 'Morale'
FROM (VALUES (1800501, N'R1 ALPHA SAS'), (1800502, N'R1 BETA SNC'), (1800503, N'R1 GAMMA SNC'), (1800504, N'R1 DELTA SCI'),
             (1800505, N'R1 EPSILON SAS'), (1800506, N'R1 ZETA SAS'), (1800507, N'R1 ETA SAS'), (1800508, N'R1 THETA SAS'),
             (1800509, N'R1 IOTA SAS'), (1800510, N'R1 KAPPA SAS'), (1800511, N'R1 LAMBDA SAS'), (1800512, N'R1 MU SAS')) AS v (Id, Nom);
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (Id, IdPersonne, SirenDeclare, Denomination)
SELECT v.Id, v.Id, '518005' + RIGHT(CAST(v.Id AS varchar(7)), 3), v.Nom
FROM (VALUES (1800501, N'R1 ALPHA SAS'), (1800502, N'R1 BETA SNC'), (1800503, N'R1 GAMMA SNC'), (1800504, N'R1 DELTA SCI'),
             (1800505, N'R1 EPSILON SAS'), (1800506, N'R1 ZETA SAS'), (1800507, N'R1 ETA SAS'), (1800508, N'R1 THETA SAS'),
             (1800509, N'R1 IOTA SAS'), (1800510, N'R1 KAPPA SAS'), (1800511, N'R1 LAMBDA SAS'), (1800512, N'R1 MU SAS')) AS v (Id, Nom);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
SELECT v.Id, v.Id, v.TypeRcs, '2026B18' + RIGHT(CAST(v.Id AS varchar(7)), 3), '518005' + RIGHT(CAST(v.Id AS varchar(7)), 3), '20180101',
       'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0
FROM (VALUES (1800501, 'B1'), (1800502, 'D1'), (1800503, 'B1'), (1800504, 'B1'), (1800505, 'C1'), (1800506, 'B1'), (1800507, 'B1'),
             (1800508, 'B1'), (1800509, 'B1'), (1800510, 'B1'), (1800511, 'B1'), (1800512, 'B1')) AS v (Id, TypeRcs);
SET IDENTITY_INSERT rec.DossierRcs OFF;

EXEC sp_executesql N'
-- Formes juridiques (DcaObligatoire : 0 jamais, 1 toujours, 3 selon les associes) ; TYPE_BEN NULL : ces dossiers
-- n''entrent pas dans la relance des beneficiaires (qui exige TYPE_BEN <> 0).
INSERT INTO ref.FormeJuridique (Code, TypeBeneficiaire, DcaObligatoire) VALUES
    (''D18A'', NULL, ''1''), (''D18S'', NULL, ''3''), (''D18Z'', NULL, ''0'');
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_FORME_JURIDIQUE_UTI, INSPM_DATE_DISSOLUTION)
SELECT v.Id, v.Fj, CASE WHEN v.Id = 1800512 THEN DATEADD(MONTH, -3, @aujourdhui) END
FROM (VALUES (1800501, ''D18A''), (1800502, ''D18S''), (1800503, ''D18S''), (1800504, ''D18Z''), (1800505, ''D18A''), (1800506, ''D18A''),
             (1800507, ''D18A''), (1800508, ''D18A''), (1800509, ''D18A''), (1800510, ''D18A''), (1800511, ''D18A''), (1800512, ''D18A''),
             (1100403, ''D18A''), (1100404, ''D18A''), (1800404, ''D18A''), (1800405, ''D18Z'')) AS v (Id, Fj);
-- Les relances 2 et 3 lisent la meme recherche que la 1 (forme juridique, enveloppe : LecteurRelancesComptesAnnuels.ExerciceARelancerSql,
-- lot 5 du plan-0b5d53ce) : leurs dossiers dus ont leur INSCRIT_PM ci-dessus, et leurs exercices leur dossier (EXRCC_ID_DSRCS).
UPDATE x SET EXRCC_ID_DSRCS = a.IdDossier
FROM v2.EXERCICE AS x JOIN rcs.Diligence AS g ON g.Id = x.EXRCC_ID_DLGRC JOIN rec.ActionRegistre AS a ON a.Id = g.IdActionRcs
WHERE g.Id IN (1100403, 1100404, 1800404, 1800405) AND x.EXRCC_ID_DSRCS IS NULL;
-- Les associes : 502 a un ASNC personne morale de forme « 1 » (relancable), 503 un ASNC personne physique (pas de relance).
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT) VALUES
    (1800582, 1800502, 1, 0, ''ASNC''), (1800583, 1800503, 1, 0, ''ASNC'');
INSERT INTO v2.DIRIGEANT_PM (DRGPM_ID_DRGPM, DRGPM_ID_DRGNT, DRGPM_FORME_JURIDIQUE_UTI) VALUES (1800582, 1800582, ''D18A'');
INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT) VALUES (1800583, 1800583);
-- La diligence close de l''exercice 2023 de 502 (etat 8) et la diligence en cours deja relancee de 510 (etat relance 2), sans action :
-- elles ne sont pas des lignes de cet ecran (il lit le dossier par l''action), l''ecran « Diligences » les lit par l''exercice.
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES
    (1800562, NULL, ''SDCA'', ''8'', ''2''), (1800560, NULL, ''SDCA'', ''1'', ''2''); SET IDENTITY_INSERT rcs.Diligence OFF;
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DSRCS, EXRCC_ID_DLGRC, EXRCC_ID_DMND_RECLA, EXRCC_DEPOSE,
    EXRCC_NON_APPROBATION_COMPTES, EXRCC_LIMITE_DEPOT, EXRCC_ETAT_DCA) VALUES
    (1800541, ''20241231'', 1800501, NULL, NULL, 0, 0, DATEADD(DAY, -200, @aujourdhui), ''00''),
    (1800542, ''20231231'', 1800502, 1800562, NULL, 0, 0, DATEADD(DAY, -560, @aujourdhui), ''00''),
    (1800552, ''20241231'', 1800502, NULL, NULL, 0, 0, DATEADD(DAY, -200, @aujourdhui), ''00''),
    (1800543, ''20241231'', 1800503, NULL, NULL, 0, 0, DATEADD(DAY, -200, @aujourdhui), ''00''),
    (1800544, ''20241231'', 1800504, NULL, NULL, 0, 0, DATEADD(DAY, -200, @aujourdhui), ''00''),
    (1800545, ''20241231'', 1800505, NULL, NULL, 0, 0, DATEADD(DAY, -200, @aujourdhui), ''00''),
    (1800546, ''20241231'', 1800506, NULL, NULL, 1, 0, DATEADD(DAY, -200, @aujourdhui), ''00''),
    (1800547, ''20241231'', 1800507, NULL, NULL, 0, 0, @aujourdhui, ''00''),
    (1800548, ''20241231'', 1800508, NULL, NULL, 0, 0, DATEADD(DAY, -200, @aujourdhui), ''22''),
    (1800549, ''20241231'', 1800509, NULL, NULL, 0, 0, DATEADD(DAY, -200, @aujourdhui), ''00''),
    (1800550, ''20241231'', 1800510, 1800560, NULL, 0, 0, DATEADD(DAY, -200, @aujourdhui), ''00''),
    (1800551, ''20241231'', 1800511, NULL, NULL, 0, 0, DATEADD(DAY, -200, @aujourdhui), ''00''),
    (1800553, ''20231231'', 1800511, NULL, NULL, 0, 0, DATEADD(DAY, -560, @aujourdhui), ''00''),
    (1800554, ''20241231'', 1800512, NULL, NULL, 0, 0, DATEADD(DAY, -200, @aujourdhui), ''00'');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_ID_DSRCS, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION) VALUES
    (1800559, 1800509, ''2601800559'', ''W'', ''DCA'', DATEADD(DAY, -2, @aujourdhui));
SET IDENTITY_INSERT rcs.DiligenceExclue ON; INSERT INTO rcs.DiligenceExclue (Id, IdDossier, NatureDiligence, IdExercice, ExclueLe) VALUES
    (1800561, 1800511, ''SDCA'', 1800551, @aujourdhui); SET IDENTITY_INSERT rcs.DiligenceExclue OFF;
-- Les reglages de RIG_DEV de la relance 1 SDCA (NATURE_DILIGENCE_PARAM ids 2, 3, 12) et son parametre d''edition (PARAMETRE_EDITION
-- LOT2_RGDCA « Relance Greffe RG DCA », recto verso, FUSION_RIG), lus le 26/11/2026.
SET IDENTITY_INSERT rcs.ReglageDiligence ON; INSERT INTO rcs.ReglageDiligence (Id, NatureDiligence, CodeProcessus, Ordre, Nom, Valeur, Niveau)
SELECT v.*, ''Nature'' FROM (VALUES
    (1800571, ''SDCA'', ''RSURV'', 1, ''CodeParamEdition'', ''LOT2_RGDCA''), (1800572, ''SDCA'', ''RSURV'', 1, ''DelaiRelance'', ''Mois=1''),
    (1800573, ''SDCA'', ''RSURV'', 1, ''FileImpression'', ''AMIRCSRBE'')) AS v (Id, NatureDiligence, CodeProcessus, Ordre, Nom, Valeur); SET IDENTITY_INSERT rcs.ReglageDiligence OFF;
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_RECTO_VERSO, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_CODE_CFECP,
    PRMED_TYPE_GENERATION) VALUES (''LOT2_RGDCA'', ''Relance Greffe RG DCA'', 1, 0, NULL, ''FUSION_RIG'');',
    N'@aujourdhui datetime', @aujourdhui;

-- ============================================================ LES DOSSIERS A ENJOINDRE (lot 8, 26/11/2026)
-- « Injonctions comptes annuels » (LecteurInjonctionsComptesAnnuels, Rang 0) lit la MEME recherche SDCA que la relance 1
-- (ExerciceRechercheSql : l'injonction ISURV de SDCA n'a pas de requete a elle, NatureDiligence.parametre.cs:620-626) : ses dossiers
-- sont poses ici, avec la structure de cette recherche (formes juridiques, INSCRIT_PM, exercices...). Le cabinet, les codes et les
-- reglages ISURV sont dans PROC_DBE_INJ.sql. Ces dossiers sont AUSSI « A relancer » (relance 2 due) a l'ecran des relances, comme
-- dans RIG v2 : les deux moteurs les proposent ; l'injonction les sort des relances (filtre IDCA). Leurs lignes :
-- PROC_DCA_INJ.attendu et PROC_DCA_RELANCE.attendu ; leurs diligences : PROC_MDIL.attendu (toutes les diligences).
--   601 a enjoindre : exercice 2023 non depose, etat DCA « 22 », diligence SDCA en cours, relance 1 faite (etat relance 2) echue
--       hier, gerant representant legal ;
--   602 a enjoindre, DEUX exercices (2022 et 2023) sur la meme diligence : deux injonctions (une par exercice, PROC_ISURV.cs:224-233) ;
--   603 relance 1 echeant AUJOURD'HUI (« < aujourd'hui ») -- ecarte, jumeau 601 ;
--   604 a enjoindre, mais son seul dirigeant est commissaire aux comptes (pas representant legal) : le geste est refuse -- jumeau 601.
SET IDENTITY_INSERT rcs.Identite ON;
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) SELECT v.Id, 'Morale'
FROM (VALUES (1800601, N'INJ ALPHA SAS'), (1800602, N'INJ BETA SAS'), (1800603, N'INJ GAMMA SAS'), (1800604, N'INJ DELTA SAS')) AS v (Id, Nom);
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (Id, IdPersonne, SirenDeclare, Denomination)
SELECT v.Id, v.Id, '518006' + RIGHT(CAST(v.Id AS varchar(7)), 3), v.Nom
FROM (VALUES (1800601, N'INJ ALPHA SAS'), (1800602, N'INJ BETA SAS'), (1800603, N'INJ GAMMA SAS'), (1800604, N'INJ DELTA SAS')) AS v (Id, Nom);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', '2026B18' + RIGHT(CAST(v.Id AS varchar(7)), 3), '518006' + RIGHT(CAST(v.Id AS varchar(7)), 3), '20180101',
       'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0
FROM (VALUES (1800601), (1800602), (1800603), (1800604)) AS v (Id);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification)
SELECT v.Id, v.Id, NULL, 'SDCA', '1', '2', 0 FROM (VALUES (1800601), (1800602), (1800603), (1800604)) AS v (Id);
SET IDENTITY_INSERT rec.ActionRegistre OFF;

EXEC sp_executesql N'
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_FORME_JURIDIQUE_UTI, INSPM_DATE_DISSOLUTION)
SELECT v.Id, ''D18A'', NULL FROM (VALUES (1800601), (1800602), (1800603), (1800604)) AS v (Id);
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance)
SELECT v.Id + 60, v.Id, ''SDCA'', ''1'', ''2'' FROM (VALUES (1800601), (1800602), (1800603), (1800604)) AS v (Id); SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance,
    IdInstance, EstFacturee, Auteur, Intervenant)
SELECT v.Id + 80, v.Id + 60, 1, DATEADD(DAY, -31, @aujourdhui), CASE WHEN v.Id = 1800603 THEN @aujourdhui ELSE DATEADD(DAY, -1, @aujourdhui) END,
       ''S'', NULL, 0, ''3'', ''1''
FROM (VALUES (1800601), (1800602), (1800603), (1800604)) AS v (Id); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DSRCS, EXRCC_ID_DLGRC, EXRCC_ID_DMND_RECLA, EXRCC_DEPOSE,
    EXRCC_NON_APPROBATION_COMPTES, EXRCC_LIMITE_DEPOT, EXRCC_ETAT_DCA) VALUES
    (1800641, ''20231231'', 1800601, 1800661, NULL, 0, 0, DATEADD(DAY, -500, @aujourdhui), ''22''),
    (1800642, ''20221231'', 1800602, 1800662, NULL, 0, 0, DATEADD(DAY, -860, @aujourdhui), ''22''),
    (1800652, ''20231231'', 1800602, 1800662, NULL, 0, 0, DATEADD(DAY, -500, @aujourdhui), ''22''),
    (1800643, ''20231231'', 1800603, 1800663, NULL, 0, 0, DATEADD(DAY, -500, @aujourdhui), ''22''),
    (1800644, ''20231231'', 1800604, 1800664, NULL, 0, 0, DATEADD(DAY, -500, @aujourdhui), ''22'');
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT) VALUES
    (1800681, 1800601, 1, 0, ''GER18''), (1800682, 1800602, 1, 0, ''GER18''), (1800683, 1800603, 1, 0, ''GER18''),
    (1800684, 1800604, 1, 0, ''CAC18'');
INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT, DRGPP_CIVILITE, DRGPP_PATRONYME, DRGPP_PRENOM_USAGE) VALUES
    (1800681, 1800681, ''MR'', ''ALPHAGERANT'', ''Leo''), (1800682, 1800682, ''MME'', ''BETAGERANTE'', ''Ana''),
    (1800683, 1800683, ''MR'', ''GAMMAGERANT'', ''Max''), (1800684, 1800684, ''MR'', ''DELTAAUDIT'', ''Tom'');',
    N'@aujourdhui datetime', @aujourdhui;

-- Lot 5 du plan-0b5d53ce (03/12/2026) : le defendeur d'une injonction (InjonctionsIsurv.DossierAsync, Partie.GenererNomPartie).
--   - la forme D18A des dossiers a enjoindre : abrege d'edition « SAS », feminine, pas un GIE -> « la SAS <designation> » (RIG_DEV,
--     injonction 2026OP00174 : « ... # la SAS GROUPE H.T.C.B. ») ;
--   - 605 a enjoindre (comme 601) : la designation d'usage de son inscrit PM, « INJ EPSILON », remplace celle de la fiche (« INJ EPSILON
--     SAS ») ; son siege SPM 1800695 (adresse 1800696) est l'adresse du defendeur ; le cabinet de son injonction est CREE (aucun cabinet
--     le 16/02/2099 : PROC_DCA_INJ.gestes, blocs 6, 7 et 8).
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_DENOMINATION_USAGE') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_DENOMINATION_USAGE varchar(512) NULL;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1800605, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES (1800605, 1800605, '518006605', NULL, N'INJ EPSILON SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
VALUES (1800605, 1800605, 'B1', '2026B18605', '518006605', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES (1800605, 1800605, NULL, 'SDCA', '1', '2', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
EXEC sp_executesql N'
UPDATE ref.FormeJuridique SET LibelleAbrege = ''SAS'', EstMasculin = 0, AComptaC = 0 WHERE Code = ''D18A'';
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_FORME_JURIDIQUE_UTI, INSPM_DATE_DISSOLUTION, INSPM_DENOMINATION_USAGE) VALUES (1800605, ''D18A'', NULL, ''INJ EPSILON'');
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME) VALUES (1800695, 1800696, 1800605, ''SPM'', 0);
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES (1800665, 1800605, ''SDCA'', ''1'', ''2''); SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance,
    IdInstance, EstFacturee, Auteur, Intervenant)
VALUES (1800685, 1800665, 1, DATEADD(DAY, -31, @aujourdhui), DATEADD(DAY, -1, @aujourdhui), ''S'', NULL, 0, ''3'', ''1''); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DSRCS, EXRCC_ID_DLGRC, EXRCC_ID_DMND_RECLA, EXRCC_DEPOSE,
    EXRCC_NON_APPROBATION_COMPTES, EXRCC_LIMITE_DEPOT, EXRCC_ETAT_DCA)
VALUES (1800645, ''20231231'', 1800605, 1800665, NULL, 0, 0, DATEADD(DAY, -500, @aujourdhui), ''22'');
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT) VALUES (1800685, 1800605, 1, 0, ''GER18'');
INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT, DRGPP_CIVILITE, DRGPP_PATRONYME, DRGPP_PRENOM_USAGE) VALUES (1800685, 1800685, ''MR'', ''EPSILONGERANT'', ''Eli'');',
    N'@aujourdhui datetime', @aujourdhui;
-- Lot 5 du plan-0b5d53ce (03/12/2026, objection du controle : le defendeur a siege etranger, personne physique ou de type 2 n'etait pas
-- teste) :
--   - 606 a enjoindre (comme 601) : forme D18E « siege etranger » TOUJOURS (SiegeEtranger '1' : InscritPM.IsSiegeEtranger,
--     _Dossier\InscritPM.cs:124-137), meme si son siege SPM 1800697 a une adresse en France ('FRA') : l'etablissement referent est le
--     premier du ressort (DossierRCS.cs:884), l'EC 1800698 (adresse 1800698), pas le siege ; PROC_DCA_INJ.gestes, bloc 10 ;
--   - 607 (personne physique, A1) et 608 (personne morale de type 2, B2), relance 1 echue et exercice en retard chacun : la recherche
--     SDCA de RIG_DEV les ecarte (TypeDossier « B,D » de type 1, inscrit PM : LecteurRelancesComptesAnnuels.ExerciceRechercheSql),
--     ni relances ni enjoints (PROC_DCA_INJ.gestes, bloc 9).
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('M.')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1800606, 'Morale'), (1800607, 'Physique'), (1800608, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, Patronyme, Prenom) VALUES
    (1800606, 1800606, '518006606', NULL, N'INJ ZETA SA', NULL, NULL),
    (1800607, 1800607, '518006607', 'M.', N'INJETA Paul', N'INJETA', N'Paul'),
    (1800608, 1800608, '518006608', NULL, N'INJ THETA SAS', NULL, NULL);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
VALUES (1800606, 1800606, 'B1', '2026B18606', '518006606', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
       (1800607, 1800607, 'A1', '2026A18607', '518006607', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
       (1800608, 1800608, 'B2', '2026B18608', '518006608', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
    (1800606, 1800606, NULL, 'SDCA', '1', '2', 0), (1800607, 1800607, NULL, 'SDCA', '1', '2', 0), (1800608, 1800608, NULL, 'SDCA', '1', '2', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, BoitePostale, Cedex) VALUES
    (1800697, '1', NULL, 'RUE', 'DU SIEGE ZETA', '75001', 'PARIS', 'FRA', NULL, NULL),
    (1800698, '2', NULL, 'RUE', 'DE L''ETABLISSEMENT ZETA', '80000', 'AMIENS', 'FRA', NULL, NULL);
SET IDENTITY_INSERT rcs.Adresse OFF;
EXEC sp_executesql N'
INSERT INTO ref.FormeJuridique (Code, TypeBeneficiaire, DcaObligatoire, LibelleAbrege, EstMasculin,
    AComptaC, SiegeEtranger) VALUES (''D18E'', NULL, ''1'', ''SA'', 0, 0, ''1'');
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_FORME_JURIDIQUE_UTI, INSPM_DATE_DISSOLUTION, INSPM_DENOMINATION_USAGE) VALUES
    (1800606, ''D18E'', NULL, ''INJ ZETA''), (1800608, ''D18A'', NULL, ''INJ THETA'');
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME, ETBLS_NUM_ORDRE) VALUES
    (1800697, 1800697, 1800606, ''SPM'', 0, 1), (1800698, 1800698, 1800606, ''EC'', 0, 2);
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES
    (1800666, 1800606, ''SDCA'', ''1'', ''2''), (1800667, 1800607, ''SDCA'', ''1'', ''2''), (1800668, 1800608, ''SDCA'', ''1'', ''2''); SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance,
    IdInstance, EstFacturee, Auteur, Intervenant)
SELECT v.Id, v.Id - 20, 1, DATEADD(DAY, -31, @aujourdhui), DATEADD(DAY, -1, @aujourdhui), ''S'', NULL, 0, ''3'', ''1''
FROM (VALUES (1800686), (1800687), (1800688)) AS v (Id); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DSRCS, EXRCC_ID_DLGRC, EXRCC_ID_DMND_RECLA, EXRCC_DEPOSE,
    EXRCC_NON_APPROBATION_COMPTES, EXRCC_LIMITE_DEPOT, EXRCC_ETAT_DCA)
SELECT v.Id, ''20231231'', v.Id - 40, v.Id + 20, NULL, 0, 0, DATEADD(DAY, -500, @aujourdhui), ''22''
FROM (VALUES (1800646), (1800647), (1800648)) AS v (Id);
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT)
SELECT v.Id, v.Id - 80, 1, 0, ''GER18'' FROM (VALUES (1800686), (1800687), (1800688)) AS v (Id);
INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT, DRGPP_CIVILITE, DRGPP_PATRONYME, DRGPP_PRENOM_USAGE) VALUES
    (1800686, 1800686, ''MR'', ''ZETAGERANT'', ''Zoe''), (1800687, 1800687, ''MR'', ''INJETA'', ''Paul''),
    (1800688, 1800688, ''MME'', ''THETAGERANTE'', ''Lea'');',
    N'@aujourdhui datetime', @aujourdhui;
-- Lot 5 du plan-0b5d53ce (03/12/2026, objection du controle : la forme « siege etranger PARFOIS » et le dossier sans siege n'etaient
-- pas testes) : quatre personnes morales B1 a enjoindre (comme 606), PROC_DCA_INJ.gestes bloc 11. L'etablissement referent
-- (DossierRCS._LoadEtablissementReferent, _Dossier\DossierRCS.cs:874-893 ; InscritPM.IsSiegeEtranger, InscritPM.cs:124-137) :
--   - 609, forme D18F « siege etranger » PARFOIS ('2'), siege SPM a BRUXELLES (pays 'BEL') : etranger -> l'EC 1800782 ;
--   - 610, forme D18F, siege SPM a PARIS ('FRA') : pas etranger -> son siege 1800783 (jumeau de 609 et 612) ;
--   - 611, forme D18A (sans siege etranger), AUCUN siege, un EC 1800785 : le referent est le siege, nul (EtablissementSiege,
--     DossierRCS.cs:885) -> AUCUNE adresse ; jumeau : 605 (bloc 8, son siege 1800696) ;
--   - 612, forme D18F, siege SPM a PARIS ('FRA') au greffe « 9999 » (ETBLS_CODE_GREFFE) : etranger -> l'EC 1800787.
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_CODE_GREFFE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_CODE_GREFFE varchar(4) NULL;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1800609, 'Morale'), (1800610, 'Morale'), (1800611, 'Morale'), (1800612, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, Patronyme, Prenom) VALUES
    (1800609, 1800609, '518006609', NULL, N'INJ IOTA SA', NULL, NULL),
    (1800610, 1800610, '518006610', NULL, N'INJ KAPPA SA', NULL, NULL),
    (1800611, 1800611, '518006611', NULL, N'INJ LAMBDA SAS', NULL, NULL),
    (1800612, 1800612, '518006612', NULL, N'INJ MU SA', NULL, NULL);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
VALUES (1800609, 1800609, 'B1', '2026B18609', '518006609', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
       (1800610, 1800610, 'B1', '2026B18610', '518006610', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
       (1800611, 1800611, 'B1', '2026B18611', '518006611', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
       (1800612, 1800612, 'B1', '2026B18612', '518006612', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
    (1800609, 1800609, NULL, 'SDCA', '1', '2', 0), (1800610, 1800610, NULL, 'SDCA', '1', '2', 0),
    (1800611, 1800611, NULL, 'SDCA', '1', '2', 0), (1800612, 1800612, NULL, 'SDCA', '1', '2', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, BoitePostale, Cedex) VALUES
    (1800781, '9', NULL, 'RUE', 'DE LA LOI IOTA', '1000', 'BRUXELLES', 'BEL', NULL, NULL),
    (1800782, '2', NULL, 'RUE', 'DE L''ETABLISSEMENT IOTA', '80000', 'AMIENS', 'FRA', NULL, NULL),
    (1800783, '1', NULL, 'RUE', 'DU SIEGE KAPPA', '75001', 'PARIS', 'FRA', NULL, NULL),
    (1800784, '2', NULL, 'RUE', 'DE L''ETABLISSEMENT KAPPA', '80000', 'AMIENS', 'FRA', NULL, NULL),
    (1800785, '2', NULL, 'RUE', 'DE L''ETABLISSEMENT LAMBDA', '80000', 'AMIENS', 'FRA', NULL, NULL),
    (1800786, '1', NULL, 'RUE', 'DU SIEGE MU', '75001', 'PARIS', 'FRA', NULL, NULL),
    (1800787, '2', NULL, 'RUE', 'DE L''ETABLISSEMENT MU', '80000', 'AMIENS', 'FRA', NULL, NULL);
SET IDENTITY_INSERT rcs.Adresse OFF;
EXEC sp_executesql N'
INSERT INTO ref.FormeJuridique (Code, TypeBeneficiaire, DcaObligatoire, LibelleAbrege, EstMasculin,
    AComptaC, SiegeEtranger) VALUES (''D18F'', NULL, ''1'', ''SA'', 0, 0, ''2'');
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_FORME_JURIDIQUE_UTI, INSPM_DATE_DISSOLUTION, INSPM_DENOMINATION_USAGE) VALUES
    (1800609, ''D18F'', NULL, ''INJ IOTA''), (1800610, ''D18F'', NULL, ''INJ KAPPA''), (1800611, ''D18A'', NULL, ''INJ LAMBDA''),
    (1800612, ''D18F'', NULL, ''INJ MU'');
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME, ETBLS_NUM_ORDRE, ETBLS_CODE_GREFFE) VALUES
    (1800781, 1800781, 1800609, ''SPM'', 0, 1, NULL), (1800782, 1800782, 1800609, ''EC'', 0, 2, NULL),
    (1800783, 1800783, 1800610, ''SPM'', 0, 1, NULL), (1800784, 1800784, 1800610, ''EC'', 0, 2, NULL),
    (1800785, 1800785, 1800611, ''EC'', 0, 1, NULL),
    (1800786, 1800786, 1800612, ''SPM'', 0, 1, ''9999''), (1800787, 1800787, 1800612, ''EC'', 0, 2, NULL);
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance)
SELECT v.Id + 100, v.Id, ''SDCA'', ''1'', ''2'' FROM (VALUES (1800609), (1800610), (1800611), (1800612)) AS v (Id); SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance,
    IdInstance, EstFacturee, Auteur, Intervenant)
SELECT v.Id + 120, v.Id + 100, 1, DATEADD(DAY, -31, @aujourdhui), DATEADD(DAY, -1, @aujourdhui), ''S'', NULL, 0, ''3'', ''1''
FROM (VALUES (1800609), (1800610), (1800611), (1800612)) AS v (Id); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DSRCS, EXRCC_ID_DLGRC, EXRCC_ID_DMND_RECLA, EXRCC_DEPOSE,
    EXRCC_NON_APPROBATION_COMPTES, EXRCC_LIMITE_DEPOT, EXRCC_ETAT_DCA)
SELECT v.Id + 140, ''20231231'', v.Id, v.Id + 100, NULL, 0, 0, DATEADD(DAY, -500, @aujourdhui), ''22''
FROM (VALUES (1800609), (1800610), (1800611), (1800612)) AS v (Id);
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT)
SELECT v.Id + 160, v.Id, 1, 0, ''GER18'' FROM (VALUES (1800609), (1800610), (1800611), (1800612)) AS v (Id);
INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT, DRGPP_CIVILITE, DRGPP_PATRONYME, DRGPP_PRENOM_USAGE) VALUES
    (1800769, 1800769, ''MR'', ''IOTAGERANT'', ''Ivo''), (1800770, 1800770, ''MR'', ''KAPPAGERANT'', ''Kim''),
    (1800771, 1800771, ''MME'', ''LAMBDAGERANTE'', ''Lou''), (1800772, 1800772, ''MR'', ''MUGERANT'', ''Max'');',
    N'@aujourdhui datetime', @aujourdhui;
