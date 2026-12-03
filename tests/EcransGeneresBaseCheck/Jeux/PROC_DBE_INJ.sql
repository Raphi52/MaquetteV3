-- Jeu de LecteurInjonctionsBeneficiaires (« Injonctions beneficiaires », PROC_DBE_INJ), lot 1 du plan « brancher sur
-- la base les procedures encore en exemple des 5 ecrans » (plan-f7ba4de2). Identifiants 11001xx. Ce qui est retenu ou
-- ecarte, et pourquoi : PROC_DBE_INJ.attendu.
-- Les tables V2 lues, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 25/11/2026), seulement les
-- colonnes lues ; colonnes manquantes ajoutees (NULL : la table a deja des lignes), lignes par sp_executesql (une colonne
-- ajoutee dans ce lot d'instructions n'existe pas encore quand SQL Server le compile).
-- Les jumeaux qui restent des RELANCES (delai expirant aujourd'hui, dossier radie, relance IDBE sans instance) sont
-- dans PROC_DBE_RELANCE.sql (206, 207, 208) : un jeu ne pose pas de ligne dans l'ecran d'un autre.
IF OBJECT_ID(N'v2.DILIGENCE_RCS') IS NULL
    CREATE TABLE v2.DILIGENCE_RCS (DLGRC_ID_DLGRC int NOT NULL PRIMARY KEY, DLGRC_ID_ACTRC int NULL,
        DLGRC_NATURE_DILIGENCE varchar(10) NOT NULL, DLGRC_ETAT_DILIGENCE varchar(1) NULL, DLGRC_ETAT_RELANCE varchar(1) NULL);
IF COL_LENGTH('v2.DILIGENCE_RCS', 'DLGRC_DATE_REGULARISATION') IS NULL
    ALTER TABLE v2.DILIGENCE_RCS ADD DLGRC_DATE_REGULARISATION datetime NULL;
IF OBJECT_ID(N'v2.RELANCE_RCS') IS NULL
    CREATE TABLE v2.RELANCE_RCS (RLCRC_ID_RLCRC int NOT NULL PRIMARY KEY, RLCRC_ID_DLGRC int NULL, RLCRC_NUM_ORDRE smallint NOT NULL,
        RLCRC_DATE_RELANCE datetime NOT NULL, RLCRC_DATE_LIMITE datetime NULL);
IF COL_LENGTH('v2.RELANCE_RCS', 'RLCRC_TYPE_RELANCE') IS NULL ALTER TABLE v2.RELANCE_RCS ADD RLCRC_TYPE_RELANCE varchar(16) NULL;
IF COL_LENGTH('v2.RELANCE_RCS', 'RLCRC_ID_INSTN') IS NULL ALTER TABLE v2.RELANCE_RCS ADD RLCRC_ID_INSTN int NULL;
IF COL_LENGTH('v2.RELANCE_RCS', 'RLCRC_FACTURE') IS NULL ALTER TABLE v2.RELANCE_RCS ADD RLCRC_FACTURE bit NULL;

-- Les dossiers (rec.Entreprise et rec.DossierRcs : meme identifiant), 106 radie, et l'action de chaque diligence.
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire)
SELECT v.Id, '511000' + RIGHT(CAST(v.Id AS varchar(7)), 3), '', v.Nom, 'C', 0
FROM (VALUES (1100101, N'ENJOINDRE ALPHA SARL'), (1100102, N'ENJOINDRE BETA SAS'), (1100103, N'ENJOINDRE GAMMA SARL'),
             (1100104, N'ENJOINDRE DELTA SAS'), (1100105, N'ENJOINDRE EPSILON SARL'), (1100106, N'ENJOINDRE ZETA SAS'),
             (1100107, N'ENJOINDRE ETA SARL')) AS v (Id, Nom);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise, DateRadiation)
SELECT v.Id, v.Id, 'B1', '2018B' + RIGHT(CAST(v.Id AS varchar(7)), 5), '511000' + RIGHT(CAST(v.Id AS varchar(7)), 3), '20180101',
       'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, CASE WHEN v.Id = 1100106 THEN DATEADD(MONTH, -1, @aujourdhui) END
FROM (VALUES (1100101), (1100102), (1100103), (1100104), (1100105), (1100106), (1100107)) AS v (Id);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification)
SELECT v.Id, v.Id, NULL, 'RDBE', 'C', 'V', 0
FROM (VALUES (1100101), (1100102), (1100103), (1100104), (1100105), (1100106), (1100107)) AS v (Id);
SET IDENTITY_INSERT rec.ActionRegistre OFF;

EXEC sp_executesql N'
INSERT INTO v2.DILIGENCE_RCS (DLGRC_ID_DLGRC, DLGRC_ID_ACTRC, DLGRC_NATURE_DILIGENCE, DLGRC_ETAT_DILIGENCE, DLGRC_ETAT_RELANCE,
    DLGRC_DATE_REGULARISATION) VALUES
    (1100101, 1100101, ''SDBE'', ''1'', ''2'', NULL),   -- relance 1 expiree hier : a enjoindre
    (1100102, 1100102, ''SDBE'', ''1'', ''2'', NULL),   -- relance 1 expiree depuis deux mois : a enjoindre
    (1100103, 1100103, ''SDBE'', ''1'', ''4'', NULL),   -- injonction emise (IDBE avec instance), en cours
    (1100104, 1100104, ''SDBE'', ''9'', ''4'', DATEADD(DAY, -3, @aujourdhui)),  -- injonction, close regularisee
    (1100105, 1100105, ''SDBE'', ''8'', ''4'', NULL),   -- injonction, close non regularisee
    (1100106, 1100106, ''SDBE'', ''1'', ''4'', NULL),   -- injonction sur un dossier RADIE : reste a suivre
    (1100107, 1100107, ''SASSOSCI'', ''1'', ''2'', NULL); -- autre surveillance, relance expiree : ecartee (jumeau de 101)
INSERT INTO v2.RELANCE_RCS (RLCRC_ID_RLCRC, RLCRC_ID_DLGRC, RLCRC_NUM_ORDRE, RLCRC_DATE_RELANCE, RLCRC_DATE_LIMITE,
    RLCRC_TYPE_RELANCE, RLCRC_ID_INSTN, RLCRC_FACTURE) VALUES
    (1100121, 1100101, 1, DATEADD(DAY, -31, @aujourdhui), DATEADD(DAY, -1, @aujourdhui), ''S'', NULL, 0),
    (1100122, 1100102, 1, DATEADD(DAY, -90, @aujourdhui), DATEADD(DAY, -60, @aujourdhui), ''S'', NULL, 0),
    (1100123, 1100103, 1, DATEADD(DAY, -80, @aujourdhui), DATEADD(DAY, -50, @aujourdhui), ''S'', NULL, 0),
    (1100133, 1100103, 2, DATEADD(DAY, -20, @aujourdhui), NULL, ''IDBE'', 1100199, 0),
    (1100124, 1100104, 1, DATEADD(DAY, -160, @aujourdhui), DATEADD(DAY, -130, @aujourdhui), ''S'', NULL, 1),
    (1100134, 1100104, 2, DATEADD(DAY, -100, @aujourdhui), NULL, ''IDBE'', 1100198, 1),
    (1100125, 1100105, 1, DATEADD(DAY, -260, @aujourdhui), DATEADD(DAY, -230, @aujourdhui), ''S'', NULL, 0),
    (1100135, 1100105, 2, DATEADD(DAY, -200, @aujourdhui), NULL, ''IDBE'', 1100197, 0),
    (1100126, 1100106, 1, DATEADD(DAY, -70, @aujourdhui), DATEADD(DAY, -40, @aujourdhui), ''S'', NULL, 0),
    (1100136, 1100106, 2, DATEADD(DAY, -10, @aujourdhui), NULL, ''IDBE'', 1100196, 0),
    (1100127, 1100107, 1, DATEADD(DAY, -35, @aujourdhui), DATEADD(DAY, -5, @aujourdhui), ''S'', NULL, 0);',
    N'@aujourdhui datetime', @aujourdhui;

-- ============================================================ L'INJONCTION (lot 8 du plan « RIG v3 100 % fonctionnel », 26/11/2026)
-- Le geste « Générer les injonctions » (EcrivainInjonctionsBeneficiaires, moteur InjonctionsIsurv.cs) : ses jeux PROC_DBE_INJ.gestes
-- et PROC_DCA_INJ.gestes. Identifiants a partir de 1800000 ((10 + 8) x 100000). Ce jeu passe AVANT tous ceux qui creent ces tables
-- (ordre des noms : PROC_DBE_INJ < PROC_DBE_RELANCE < PROC_DCA_* < PROC_DEP < PROC_LISTE_DELIBERES < PROC_MDIL < PROC_XXAFF) : il les
-- cree a l'identique de ces jeux (leur IF OBJECT_ID les saute ensuite, leurs INSERT passent), et leur ajoute les colonnes que
-- l'injonction lit ou ecrit, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 26/11/2026). Deux ecarts de
-- nullite, dits : CHEF_DEMANDE.CHFDM_NUM_ORDRE / CHFDM_CODE_CHEF NULL (PROC_XXAFF.sql y insere sans eux) ;
-- DILIGENCE_RCS_PARAMETRE aux types de RIG_DEV (DLGPA_NON_DISTRIBUE et DLGPA_NPAI sont des varchar(32) -- « CITA », « LRAR » --
-- la ou PROC_MDIL.sql les declarait bit ; ses valeurs 0 / 1 y passent, aucune ligne attendue ne les lit).
-- Les references sont communes aux deux injonctions (SDBE ici, SDCA dans PROC_DCA_RELANCE.sql) : UN cabinet de liquidation
-- d'astreinte (un seul cabinet ce jour-la, chambre CB18), son juge et son greffier, les codes affaire, actes, types de decision,
-- evenements et chef de demande, les reglages ISURV des deux natures (ceux de RIG_DEV, codes renommes au lot), les compteurs.
IF OBJECT_ID(N'v2.NATURE_DILIGENCE_PARAM') IS NULL
    CREATE TABLE v2.NATURE_DILIGENCE_PARAM (NADIP_ID_NADIP int NOT NULL PRIMARY KEY, NADIP_NATURE_DILIGENCE varchar(10) NOT NULL,
        NADIP_CODE_PROCESSUS varchar(64) NULL, NADIP_NUM_ORDRE int NULL, NADIP_CODE_PARAM varchar(128) NOT NULL,
        NADIP_VALEUR_PARAM varchar(max) NOT NULL);
IF COL_LENGTH('v2.NATURE_DILIGENCE_PARAM', 'NADIP_TYPE_PARAM') IS NULL ALTER TABLE v2.NATURE_DILIGENCE_PARAM ADD NADIP_TYPE_PARAM varchar(32) NULL;
IF OBJECT_ID(N'v2.PARAMETRE_EDITION') IS NULL
    CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(100) NOT NULL,
        PRMED_RECTO_VERSO bit NOT NULL DEFAULT 0, PRMED_AFFICHER_AVANT_IMPRESSION bit NOT NULL DEFAULT 0, PRMED_CODE_CFECP varchar(50) NULL,
        PRMED_LISTE varchar(4000) NOT NULL DEFAULT '', PRMED_CODE_ENTITE_SOURCE varchar(16) NULL, PRMED_CODE_PROCESSUS varchar(40) NULL,
        PRMED_CODE_MAQUETTE varchar(40) NULL, PRMED_TYPE_GENERATION varchar(15) NULL, PRMED_NOMBRE_EXEMPLAIRES int NOT NULL DEFAULT 1,
        PRMED_READ_ONLY bit NOT NULL DEFAULT 0, PRMED_NUM_GROUPE_IMPRESSION varchar(30) NULL, PRMED_TRIBUNAL_DIGITAL_NATURE_DOC varchar(50) NULL);
IF OBJECT_ID(N'v2.ETABLISSEMENT') IS NULL
    CREATE TABLE v2.ETABLISSEMENT (ETBLS_ID_ETBLS int NOT NULL PRIMARY KEY, ETBLS_ID_ADRBS int NULL, ETBLS_ID_DSRCS int NULL,
        ETBLS_TYPE_ADRESSE varchar(10) NULL);
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_SUPPRIME') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_SUPPRIME bit NOT NULL DEFAULT (0);
IF OBJECT_ID(N'v2.DIRIGEANT') IS NULL
    CREATE TABLE v2.DIRIGEANT (DRGNT_ID_DRGNT int NOT NULL PRIMARY KEY, DRGNT_ID_DSRCS int NULL, DRGNT_NUM_ORDRE int NOT NULL,
        DRGNT_SUPPRIME bit NOT NULL, DRGNT_FONCTION_DIRIGEANT varchar(5) NOT NULL);
IF COL_LENGTH('v2.DIRIGEANT', 'DRGNT_NUM_SIREN') IS NULL ALTER TABLE v2.DIRIGEANT ADD DRGNT_NUM_SIREN varchar(9) NULL;
IF COL_LENGTH('v2.DIRIGEANT', 'DRGNT_ID_ADRBS') IS NULL ALTER TABLE v2.DIRIGEANT ADD DRGNT_ID_ADRBS int NULL;
IF OBJECT_ID(N'v2.DIRIGEANT_PP') IS NULL CREATE TABLE v2.DIRIGEANT_PP (DRGPP_ID_DRGPP int NOT NULL PRIMARY KEY, DRGPP_ID_DRGNT int NULL);
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_CIVILITE') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_CIVILITE varchar(7) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_PATRONYME') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_PATRONYME varchar(100) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_NOM_USAGE') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_NOM_USAGE varchar(100) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_PRENOM_USAGE') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_PRENOM_USAGE varchar(100) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_PRENOMS_ETAT_CIVIL') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_PRENOMS_ETAT_CIVIL varchar(100) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_DATE_NAISSANCE') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_DATE_NAISSANCE datetime NULL;
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_LIEU_NAISSANCE') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_LIEU_NAISSANCE varchar(100) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_DEPARTEMENT_NAISS') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_DEPARTEMENT_NAISS varchar(3) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_ARROND_NAISSANCE') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_ARROND_NAISSANCE varchar(2) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_PAYS') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_PAYS varchar(3) NULL;
IF OBJECT_ID(N'v2.DIRIGEANT_PM') IS NULL
    CREATE TABLE v2.DIRIGEANT_PM (DRGPM_ID_DRGPM int NOT NULL PRIMARY KEY, DRGPM_ID_DRGNT int NULL, DRGPM_FORME_JURIDIQUE_UTI varchar(10) NULL);
IF COL_LENGTH('v2.DIRIGEANT_PM', 'DRGPM_DENOMINATION_USAGE') IS NULL ALTER TABLE v2.DIRIGEANT_PM ADD DRGPM_DENOMINATION_USAGE varchar(255) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PM', 'DRGPM_DENOMINATION_STATUT') IS NULL ALTER TABLE v2.DIRIGEANT_PM ADD DRGPM_DENOMINATION_STATUT varchar(255) NULL;
IF OBJECT_ID(N'v2.FONCTION_DIRIGEANT') IS NULL
    CREATE TABLE v2.FONCTION_DIRIGEANT (R_FONCTIONDI_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_FONCTIONDI_LIBELLE_ECRAN varchar(35) NULL,
        R_FONCTIONDI_REP_LEGAL bit NOT NULL);
IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_CODE_EVE_PRO_CREA') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_CODE_EVE_PRO_CREA varchar(255) NULL;
IF OBJECT_ID(N'v2.TYPE_DECISION') IS NULL
    CREATE TABLE v2.TYPE_DECISION (R_TYPEDECISI_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_TYPEDECISI_LIBELLE_ECRAN varchar(100) NOT NULL);
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_ACCEPTE') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_ACCEPTE bit NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_NATURE_DOC_GED') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_NATURE_DOC_GED varchar(50) NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_TYPE_DEPOSANT_GED') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_TYPE_DEPOSANT_GED varchar(50) NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_NOM_DEPOSANT_GED') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_NOM_DEPOSANT_GED varchar(100) NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_CODE_EVE_PRO') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_CODE_EVE_PRO varchar(10) NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_PARAMETRE_EDITION') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_PARAMETRE_EDITION varchar(20) NULL;
IF OBJECT_ID(N'v2.CODE_EVE_PRO') IS NULL
    CREATE TABLE v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_CODEEVEPRO_LIBELLE_ECRAN varchar(35) NOT NULL);
IF OBJECT_ID(N'v2.CODE_CHEF') IS NULL
    CREATE TABLE v2.CODE_CHEF (R_CODECHEF_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_CODECHEF_TEXTE_DEMANDE varchar(max) NULL);
IF OBJECT_ID(N'v2.CHEF_DEMANDE') IS NULL
    CREATE TABLE v2.CHEF_DEMANDE (CHFDM_ID_CHFDM int NOT NULL PRIMARY KEY, CHFDM_ID_INSTN int NOT NULL);
IF COL_LENGTH('v2.CHEF_DEMANDE', 'CHFDM_NUM_ORDRE') IS NULL ALTER TABLE v2.CHEF_DEMANDE ADD CHFDM_NUM_ORDRE smallint NULL;
IF COL_LENGTH('v2.CHEF_DEMANDE', 'CHFDM_CODE_CHEF') IS NULL ALTER TABLE v2.CHEF_DEMANDE ADD CHFDM_CODE_CHEF varchar(10) NULL;
IF COL_LENGTH('v2.CHEF_DEMANDE', 'CHFDM_TEXTE_LIBRE') IS NULL ALTER TABLE v2.CHEF_DEMANDE ADD CHFDM_TEXTE_LIBRE varchar(1000) NULL;
IF OBJECT_ID(N'v2.DILIGENCE_RCS_PARAMETRE') IS NULL
    CREATE TABLE v2.DILIGENCE_RCS_PARAMETRE (DLGPA_ID_DLGPA int NOT NULL PRIMARY KEY, DLGPA_EDITIONS_DIFFEREES bit NULL, DLGPA_NON_DISTRIBUE varchar(32) NULL,
        DLGPA_ASTREINTE bit NULL, DLGPA_TAUX_ASTREINTE float NULL, DLGPA_NPAI varchar(32) NULL, DLGPA_RETRAIT_ROLE varchar(32) NULL,
        DLGPA_RETRAIT_ROLE_MENTION_NPAI varchar(10) NULL, DLGPA_RETRAIT_ROLE_MENTION_DEPOT varchar(10) NULL, DLGPA_RETRAIT_ROLE_ORDO_NPAI varchar(10) NULL,
        DLGPA_RETRAIT_ROLE_ORDO_DEPOT varchar(10) NULL, DLGPA_TARIFER bit NULL);
IF COL_LENGTH('v2.DILIGENCE_RCS', 'DLGRC_ID_DLGPA') IS NULL ALTER TABLE v2.DILIGENCE_RCS ADD DLGRC_ID_DLGPA int NULL;
IF COL_LENGTH('v2.RELANCE_RCS', 'RLCRC_AUTEUR') IS NULL ALTER TABLE v2.RELANCE_RCS ADD RLCRC_AUTEUR varchar(1) NULL;
IF COL_LENGTH('v2.RELANCE_RCS', 'RLCRC_INTERVENANT') IS NULL ALTER TABLE v2.RELANCE_RCS ADD RLCRC_INTERVENANT varchar(1) NULL;
IF COL_LENGTH('v2.AUDIENCE_CABINET', 'AUDNC_ID_JUG') IS NULL ALTER TABLE v2.AUDIENCE_CABINET ADD AUDNC_ID_JUG int NULL;
IF COL_LENGTH('v2.AUDIENCE_CABINET', 'AUDNC_ID_GRASS') IS NULL ALTER TABLE v2.AUDIENCE_CABINET ADD AUDNC_ID_GRASS int NULL;
IF COL_LENGTH('v2.AUDIENCE_CABINET', 'AUDNC_TYPE_CLASSEMENT_ADMIS') IS NULL ALTER TABLE v2.AUDIENCE_CABINET ADD AUDNC_TYPE_CLASSEMENT_ADMIS varchar(255) NULL;
IF COL_LENGTH('v2.APPEL_AFFAIRE', 'APPAF_HEURE_APPEL') IS NULL ALTER TABLE v2.APPEL_AFFAIRE ADD APPAF_HEURE_APPEL varchar(5) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_DSRCS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_DSRCS int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_RPRTR') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_RPRTR int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_ADRBS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_ADRBS int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_FORME_JURIDIQUE_UTI') IS NULL ALTER TABLE v2.PARTIE ADD PRT_FORME_JURIDIQUE_UTI varchar(10) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_DATE_NAISSANCE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_DATE_NAISSANCE datetime NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_LIEU_NAISSANCE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_LIEU_NAISSANCE varchar(50) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_DEPARTEMENT_NAISS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_DEPARTEMENT_NAISS varchar(3) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ARROND_NAISSANCE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ARROND_NAISSANCE varchar(2) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_PAYS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_PAYS varchar(3) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_COPIE_DECISION') IS NULL ALTER TABLE v2.PARTIE ADD PRT_COPIE_DECISION bit NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_EDITION_JUGEMENT') IS NULL ALTER TABLE v2.PARTIE ADD PRT_EDITION_JUGEMENT varchar(5) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_MANDATAIRE_EDITION_JUGEMENT') IS NULL ALTER TABLE v2.PARTIE ADD PRT_MANDATAIRE_EDITION_JUGEMENT varchar(5) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT') IS NULL ALTER TABLE v2.PARTIE ADD PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT varchar(5) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_ACTE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_ACTE datetime NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ETAT_INSTANCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ETAT_INSTANCE varchar(1) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ETAT_INFO') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ETAT_INFO varchar(1) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_JUG') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_JUG int NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_GRASS') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_GRASS int NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_SENS_GENERAL') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_SENS_GENERAL varchar(5) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_NATURE_DOC_GED') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_NATURE_DOC_GED varchar(50) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_TYPE_DEPOSANT_GED') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_TYPE_DEPOSANT_GED varchar(50) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_NOM_DEPOSANT_GED') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_NOM_DEPOSANT_GED varchar(100) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ETAT_ARCHIVAGE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ETAT_ARCHIVAGE varchar(1) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_MODE_ARCHIVAGE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_MODE_ARCHIVAGE varchar(5) NULL;

-- Les compteurs : la serie JRO18 des deux codes affaire (structure « ALC », lettre OP, chrono sur 5, comme JROP), le repertoire
-- general JGAFF et les demandes DMD aux definitions de PROC_IPE.sql (son IF NOT EXISTS les saute ensuite).
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('JRO18', YEAR(@aujourdhui), 'ALC', 4, 'OP', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'JGAFF')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES ('JGAFF', YEAR(@aujourdhui), 'AC', 4, 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'DMD')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(@aujourdhui), 'LAQC', 2, 'D', 5, 1);

EXEC sp_executesql N'
-- Les reglages ISURV de RIG_DEV (NATURE_DILIGENCE_PARAM, CritereMetier, sans numero, lus le 26/11/2026), codes du lot. SDBE : pas de
-- chef de demande (CodeChef vide), editions differees ; SDCA : chef INJDEP (ici INJ18), facture forfaitaire. 1800040 : le code affaire
-- d''un AUTRE processus (RSURV) pour SDBE, ignore -- jumeau retenu 1800001 (ISURV).
INSERT INTO v2.NATURE_DILIGENCE_PARAM (NADIP_ID_NADIP, NADIP_NATURE_DILIGENCE, NADIP_CODE_PROCESSUS, NADIP_NUM_ORDRE, NADIP_TYPE_PARAM,
    NADIP_CODE_PARAM, NADIP_VALEUR_PARAM) VALUES
    (1800001, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''CodeAffaire'', ''INJ18''),
    (1800002, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''NatureAffaire'', ''INJ18''),
    (1800003, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''ActeSaisine'', ''QP8''),
    (1800004, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''TypeDecision'', ''OPRBE18''),
    (1800005, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''DesignationDemandeur'', ''Le PRESIDENT DU TRIBUNAL DE COMMERCE''),
    (1800006, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''CiviliteDemandeur'', ''MR''),
    (1800007, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''CodeChef'', ''''),
    (1800008, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''ForcerDiffere'', ''1''),
    (1800009, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''Astreinte'', ''0''),
    (1800010, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''ApresAvise'', ''CITA''),
    (1800011, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''TraitementNpai'', ''LRAR''),
    (1800012, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''ModaliteRetraitRole'', ''ORDO''),
    (1800013, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''ModeFactu'', ''T''),
    (1800014, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''RetraitRoleMentionNPAI'', ''RETROLEMD''),
    (1800015, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''RetraitRoleMentionDepot'', ''RETROLEMD''),
    (1800016, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''RetraitRoleOrdoNPAI'', ''OPNPAIDBE''),
    (1800017, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''RetraitRoleOrdoDepot'', ''OPRETDBE''),
    (1800021, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''CodeAffaire'', ''POP18''),
    (1800022, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''NatureAffaire'', ''OPIDC18''),
    (1800023, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''ActeSaisine'', ''SO8''),
    (1800024, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''TypeDecision'', ''OPDCA18''),
    (1800025, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''DesignationDemandeur'', ''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC''),
    (1800026, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''CiviliteDemandeur'', ''MR''),
    (1800027, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''CodeChef'', ''INJ18''),
    (1800028, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''ForcerDiffere'', ''0''),
    (1800029, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''Astreinte'', ''0''),
    (1800030, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''ApresAvise'', ''CITA''),
    (1800031, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''TraitementNpai'', ''MENTION''),
    (1800032, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''ModaliteRetraitRole'', ''ORDO''),
    (1800033, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''ModeFactu'', ''F''),
    (1800040, ''SDBE'', ''RSURV'', NULL, ''CritereMetier'', ''CodeAffaire'', ''AUTRE18'');

-- Les references. INJ18 (DBE) cree l''evenement INJQ18 ; POP18 (DCA) n''en cree pas, et son evenement de creation XX18 n''existe pas
-- dans CODE_EVE_PRO : ignore (CODE_AFFAIRE.CodesEveProCreations ne garde que les codes trouves). OPRBE18 a son parametre d''edition
-- OP_INJ18 ; celui de OPDCA18, INJDCA18, n''existe pas : aucune ordonnance en file (jumeau de OPRBE18).
INSERT INTO v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE,
    R_CODEAFFAIR_NUM_REPERTOIRE, R_CODEAFFAIR_NAT_AFF_PART, R_CODEAFFAIR_CODE_EVE_PRO_CREA) VALUES
    (''INJ18'', ''Injonction DBE du banc lot 8'', ''JRO18'', ''RP'', 1, NULL, ''INJQ18''),
    (''POP18'', ''Injonction DCA du banc lot 8'', ''JRO18'', ''RP'', 1, ''0A'', ''XX18'');
INSERT INTO v2.CODE_ACTE_PROCE (R_CODEACTEPR_VALEUR, R_CODEACTEPR_LIBELLE_ECRAN, R_CODEACTEPR_ISO) VALUES
    (''QP8'', ''Requete du president lot 8'', ''02''), (''SO8'', ''Saisine d office lot 8'', ''20'');
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_ACCEPTE, R_TYPEDECISI_NATURE_DOC_GED,
    R_TYPEDECISI_TYPE_DEPOSANT_GED, R_TYPEDECISI_NOM_DEPOSANT_GED, R_TYPEDECISI_CODE_EVE_PRO, R_TYPEDECISI_PARAMETRE_EDITION) VALUES
    (''OPRBE18'', ''Ordonnance injonction DBE lot 8'', 1, ''OPHP'', ''AUTRE'', ''PDT'', ''RBEI18'', ''OP_INJ18''),
    (''OPDCA18'', ''Ordonnance injonction DCA lot 8'', 1, ''OPHP'', ''AUTRE'', ''Président'', ''DCAI18'', ''INJDCA18'');
INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN) VALUES
    (''RBEI18'', ''Injonction DBE lot 8''), (''DCAI18'', ''Injonction DCA lot 8''), (''INJQ18'', ''Requete injonction lot 8'');
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION) VALUES (''OP_INJ18'', ''Ordonnance d injonction DBE'', ''FUSION_RIG'');
INSERT INTO v2.CODE_CHEF (R_CODECHEF_VALEUR, R_CODECHEF_TEXTE_DEMANDE) VALUES (''INJ18'', ''n a pas depose ses comptes annuels'');
INSERT INTO v2.FONCTION_DIRIGEANT (R_FONCTIONDI_VALEUR, R_FONCTIONDI_LIBELLE_ECRAN, R_FONCTIONDI_REP_LEGAL) VALUES
    (''GER18'', ''Gerant lot 8'', 1), (''CAC18'', ''Commissaire aux comptes lot 8'', 0);

-- Le cabinet de liquidation d''astreinte : UN cabinet (AUDNC_AUDIENCE 0) le 15/01/2099 (une date fixe : les valeurs saisies d''un
-- .gestes sont litterales), chambre CB18, son juge et son greffier, un seul type de classement admis (CJ : recopie quand le geste
-- n''en saisit pas). 1800052 : une AUDIENCE (1) le meme jour, meme chambre -- ecartee (jumeau 1800051). 1800053 : un cabinet PASSE
-- (15/01/2001), chambre CB18 -- refuse s''il est choisi (jumeau 1800051).
INSERT INTO v2.JUGE (JUG_ID_JUG, JUG_ABREGE, JUG_CIVILITE, JUG_NOM, JUG_PRENOM) VALUES
    (1800061, ''JGI18'', ''MR'', ''JUGEINJ'', ''Marc''), (1800062, ''JGB18'', ''MME'', ''JUGEBIS'', ''Lea'');
INSERT INTO v2.GREFFIER_ASSERMENTE (GRASS_ID_GRASS, GRASS_ABREGE, GRASS_CIVILITE, GRASS_NOM, GRASS_PRENOM, GRASS_ACTIF) VALUES
    (1800071, ''GRI18'', ''MME'', ''GREFFINJ'', ''Ines'', 1);
INSERT INTO v2.AUDIENCE_CABINET (AUDNC_ID_ADNC, AUDNC_AUDIENCE, AUDNC_DATE, AUDNC_HEURE, AUDNC_CHAMBRE, AUDNC_ID_JUG, AUDNC_ID_GRASS,
    AUDNC_TYPE_CLASSEMENT_ADMIS) VALUES
    (1800051, 0, ''20990115'', ''09:30'', ''CB18'', 1800061, 1800071, ''CJ''),
    (1800052, 1, ''20990115'', ''14:00'', ''CB18'', 1800062, NULL, NULL),
    (1800053, 0, ''20010115'', ''09:30'', ''CB18'', 1800061, 1800071, ''CJ'');

-- Les dirigeants des entreprises a enjoindre 1100101 et 1100102 : un gerant (representant legal) personne physique, et un commissaire
-- aux comptes (pas representant legal) passe AVANT lui dans l''ordre -- ecarte (jumeau : le gerant). 1800101 (ci-dessous) n''a que son
-- commissaire aux comptes : l''injonction est refusee (aucun representant legal) -- jumeau 1100101.
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT, DRGNT_NUM_SIREN) VALUES
    (1800081, 1100101, 2, 0, ''GER18'', NULL), (1800082, 1100101, 1, 0, ''CAC18'', NULL),
    (1800083, 1100102, 1, 0, ''GER18'', ''123456789''), (1800084, 1800101, 1, 0, ''CAC18'', NULL);
INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT, DRGPP_CIVILITE, DRGPP_PATRONYME, DRGPP_NOM_USAGE, DRGPP_PRENOM_USAGE,
    DRGPP_PRENOMS_ETAT_CIVIL, DRGPP_DATE_NAISSANCE, DRGPP_LIEU_NAISSANCE, DRGPP_DEPARTEMENT_NAISS, DRGPP_PAYS) VALUES
    (1800091, 1800081, ''MR'', ''DURAND'', NULL, NULL, ''Paul Henri'', ''19700315'', ''Lyon'', ''69'', ''FRA''),
    (1800092, 1800082, ''MME'', ''AUDIT'', NULL, ''Claire'', NULL, NULL, NULL, NULL, NULL),
    (1800093, 1800083, ''MME'', ''MARTIN'', ''BERNARD'', ''Julie'', ''Julie Anne'', ''19800102'', ''Nantes'', ''44'', ''FRA''),
    (1800094, 1800084, ''MR'', ''CONTROLE'', NULL, ''Jean'', NULL, NULL, NULL, NULL, NULL);
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME) VALUES
    (1800111, NULL, 1100101, ''SPM'', 0);

-- 1800101 : relance 1 echue comme 1100101, mais sans representant legal (refus du geste).
INSERT INTO v2.DILIGENCE_RCS (DLGRC_ID_DLGRC, DLGRC_ID_ACTRC, DLGRC_NATURE_DILIGENCE, DLGRC_ETAT_DILIGENCE, DLGRC_ETAT_RELANCE)
    VALUES (1800101, 1800101, ''SDBE'', ''1'', ''2'');
INSERT INTO v2.RELANCE_RCS (RLCRC_ID_RLCRC, RLCRC_ID_DLGRC, RLCRC_NUM_ORDRE, RLCRC_DATE_RELANCE, RLCRC_DATE_LIMITE, RLCRC_TYPE_RELANCE,
    RLCRC_ID_INSTN, RLCRC_FACTURE) VALUES (1800121, 1800101, 1, DATEADD(DAY, -40, @aujourdhui), DATEADD(DAY, -10, @aujourdhui), ''S'', NULL, 0);',
    N'@aujourdhui datetime', @aujourdhui;

SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire) VALUES (1800101, '518000101', '', N'ENJOINDRE SANS GERANT SAS', 'C', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
VALUES (1800101, 1800101, 'B1', '2018B80101', '518000101', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES (1800101, 1800101, NULL, 'RDBE', 'C', 'V', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;

-- Les exclusions de la recherche ISURV SDBE (LecteurInjonctionsBeneficiaires.ExclusionsIsurv, SqlSelect de RIG_DEV relu le
-- 27/11/2026) : l'inscription PM non cotee, de forme juridique a declaration de beneficiaires. 1100101, 1100102 et 1800101 la
-- portent (forme SAI18, TYPE_BEN 1) ; 1800102 (societe COTEE) et 1800103 (forme SNB18, TYPE_BEN 0) ont une relance 1 echue
-- comme 1100101 mais sont ecartes -- jumeau 1100101. Leur diligence reste a « Relances beneficiaires », « Relancee »
-- (PROC_DBE_RELANCE.attendu). FORME_JURIDIQUE_UTI est creee a l'identique de PROC_DBE_RELANCE.sql (plus loin dans l'ordre).
-- Les autres exclusions (siege dans l'UE, depot ou formalite BEN, demandes DAS en cours, instance OPINJRBE) lisent des tables
-- que d'autres ecrans lisent sans filtre : la requete les porte, ce jeu ne les fait pas varier (meme regle que PROC_DBE_RELANCE.sql).
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_FORME_JURIDIQUE_UTI') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_FORME_JURIDIQUE_UTI varchar(10) NULL;
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_SOCI_COTEE') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_SOCI_COTEE bit NULL;
IF OBJECT_ID(N'v2.FORME_JURIDIQUE_UTI') IS NULL
    CREATE TABLE v2.FORME_JURIDIQUE_UTI (R_FORMEJURID_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_FORMEJURID_TYPE_BEN int NULL);
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire) VALUES
    (1800102, '518000102', '', N'ENJOINDRE COTEE SA', 'C', 0), (1800103, '518000103', '', N'ENJOINDRE SANS BEN', 'C', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', '2018B8' + RIGHT(CAST(v.Id AS varchar(7)), 4), '51800' + RIGHT(CAST(v.Id AS varchar(7)), 4), '20180101', 'C', 0, 0,
       '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0
FROM (VALUES (1800102), (1800103)) AS v (Id);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
    (1800102, 1800102, NULL, 'RDBE', 'C', 'V', 0), (1800103, 1800103, NULL, 'RDBE', 'C', 'V', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
EXEC sp_executesql N'
INSERT INTO v2.FORME_JURIDIQUE_UTI (R_FORMEJURID_VALEUR, R_FORMEJURID_TYPE_BEN) VALUES (''SAI18'', 1), (''SNB18'', 0);
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_FORME_JURIDIQUE_UTI, INSPM_SOCI_COTEE)
SELECT v.Id, CASE WHEN v.Id = 1800103 THEN ''SNB18'' ELSE ''SAI18'' END, CASE WHEN v.Id = 1800102 THEN 1 ELSE 0 END
FROM (VALUES (1100101), (1100102), (1800101), (1800102), (1800103)) AS v (Id);
INSERT INTO v2.DILIGENCE_RCS (DLGRC_ID_DLGRC, DLGRC_ID_ACTRC, DLGRC_NATURE_DILIGENCE, DLGRC_ETAT_DILIGENCE, DLGRC_ETAT_RELANCE) VALUES
    (1800102, 1800102, ''SDBE'', ''1'', ''2''), (1800103, 1800103, ''SDBE'', ''1'', ''2'');
INSERT INTO v2.RELANCE_RCS (RLCRC_ID_RLCRC, RLCRC_ID_DLGRC, RLCRC_NUM_ORDRE, RLCRC_DATE_RELANCE, RLCRC_DATE_LIMITE, RLCRC_TYPE_RELANCE,
    RLCRC_ID_INSTN, RLCRC_FACTURE) VALUES
    (1800122, 1800102, 1, DATEADD(DAY, -31, @aujourdhui), DATEADD(DAY, -1, @aujourdhui), ''S'', NULL, 0),
    (1800123, 1800103, 1, DATEADD(DAY, -31, @aujourdhui), DATEADD(DAY, -1, @aujourdhui), ''S'', NULL, 0);',
    N'@aujourdhui datetime', @aujourdhui;

-- LES QUATRE AUTRES EXCLUSIONS d'ExclusionsIsurv (controle final du lot 8, 27/11/2026 : « une erreur dans ces conditions
-- laisserait le banc vert »). Un dossier par condition, relance 1 echue et forme SAI18 non cotee comme 1100101 (jumeau accepte,
-- bloc 7 de PROC_DBE_INJ.gestes) ; seule sa condition le fait ecarter :
--   1800104 : siege (etablissement SPM) en Allemagne, pays de l'Union europeenne (R_PAYS_CEE 1) ;
--   1800105 : un depot de categorie « N » avec son acte BEN ;
--   1800106 : une formalite d'un evenement BEN (R_CODEEVENEM_ISBENEF 1) ;
--   1800107 : une demande « MB1 » (%[MR][BCD]1%) en attente (Q) ;
--   1800108 : partie (PRT_ID_DSRCS) d'une instance OPINJRBE.
-- Leurs tables sont creees ici a l'identique des jeux qui les creent plus loin (PAYS, INSCRIPTION_RCS : PROC_DBE_RELANCE.sql).
-- Leur diligence reste a « Relances beneficiaires », « Relancee » (PROC_DBE_RELANCE.attendu) et a « Diligences » (PROC_MDIL).
IF OBJECT_ID(N'v2.PAYS') IS NULL CREATE TABLE v2.PAYS (R_PAYS_VALEUR varchar(3) NOT NULL PRIMARY KEY, R_PAYS_CEE bit NULL);
IF OBJECT_ID(N'v2.INSCRIPTION_RCS') IS NULL CREATE TABLE v2.INSCRIPTION_RCS (INSRC_ID_INSRC int NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.CODE_EVENEMENT_RCS', 'R_CODEEVENEM_ISBENEF') IS NULL ALTER TABLE v2.CODE_EVENEMENT_RCS ADD R_CODEEVENEM_ISBENEF bit NULL;
IF COL_LENGTH('v2.DEPOT_RCS', 'DPTRC_CATEGORIE_DEPOT') IS NULL ALTER TABLE v2.DEPOT_RCS ADD DPTRC_CATEGORIE_DEPOT varchar(1) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_TYPE_INSTANCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_TYPE_INSTANCE varchar(2) NULL;
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire) VALUES
    (1800104, '518000104', '', N'ENJOINDRE SIEGE UE', 'C', 0), (1800105, '518000105', '', N'ENJOINDRE DEPOT BEN', 'C', 0),
    (1800106, '518000106', '', N'ENJOINDRE FORMALITE BEN', 'C', 0), (1800107, '518000107', '', N'ENJOINDRE DEMANDE MB1', 'C', 0),
    (1800108, '518000108', '', N'ENJOINDRE DEJA OPINJRBE', 'C', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', '2018B8' + RIGHT(CAST(v.Id AS varchar(7)), 4), '51800' + RIGHT(CAST(v.Id AS varchar(7)), 4), '20180101', 'C', 0, 0,
       '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0
FROM (VALUES (1800104), (1800105), (1800106), (1800107), (1800108)) AS v (Id);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.Adresse ON;
INSERT INTO rec.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, BoitePostale, Cedex, EtatInfo) VALUES
    (1800104, '3', NULL, NULL, 'Strasse des Banks', '10115', 'BERLIN', 'DEU', NULL, NULL, 'C');
SET IDENTITY_INSERT rec.Adresse OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
    (1800104, 1800104, NULL, 'RDBE', 'C', 'V', 0), (1800105, 1800105, NULL, 'RDBE', 'C', 'V', 0), (1800106, 1800106, NULL, 'RDBE', 'C', 'V', 0),
    (1800107, 1800107, NULL, 'RDBE', 'C', 'V', 0), (1800108, 1800108, NULL, 'RDBE', 'C', 'V', 0),
    -- le depot de 1800105
    (1800115, 1800105, 1800105, 'DEP', 'C', 'V', 0);
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, IdInscriptionRegistre, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
    -- la formalite de 1800106
    (1800116, 1800106, NULL, 1800106, 'MOD', 'C', 'V', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
EXEC sp_executesql N'
INSERT INTO v2.PAYS (R_PAYS_VALEUR, R_PAYS_CEE) SELECT ''DEU'', 1 WHERE NOT EXISTS (SELECT 1 FROM v2.PAYS WHERE R_PAYS_VALEUR = ''DEU'');
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_FORME_JURIDIQUE_UTI, INSPM_SOCI_COTEE)
SELECT v.Id, ''SAI18'', 0 FROM (VALUES (1800104), (1800105), (1800106), (1800107), (1800108)) AS v (Id);
INSERT INTO v2.DILIGENCE_RCS (DLGRC_ID_DLGRC, DLGRC_ID_ACTRC, DLGRC_NATURE_DILIGENCE, DLGRC_ETAT_DILIGENCE, DLGRC_ETAT_RELANCE)
SELECT v.Id, v.Id, ''SDBE'', ''1'', ''2'' FROM (VALUES (1800104), (1800105), (1800106), (1800107), (1800108)) AS v (Id);
INSERT INTO v2.RELANCE_RCS (RLCRC_ID_RLCRC, RLCRC_ID_DLGRC, RLCRC_NUM_ORDRE, RLCRC_DATE_RELANCE, RLCRC_DATE_LIMITE, RLCRC_TYPE_RELANCE,
    RLCRC_ID_INSTN, RLCRC_FACTURE)
SELECT v.Id + 20, v.Id, 1, DATEADD(DAY, -31, @aujourdhui), DATEADD(DAY, -1, @aujourdhui), ''S'', NULL, 0
FROM (VALUES (1800104), (1800105), (1800106), (1800107), (1800108)) AS v (Id);
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME) VALUES
    (1800114, 1800104, 1800104, ''SPM'', 0);
INSERT INTO v2.DEPOT_RCS (DPTRC_ID_DPTRC, DPTRC_NUM_DEPOT, DPTRC_CATEGORIE_DEPOT) VALUES (1800105, ''2026D18105'', ''N'');
INSERT INTO v2.ACTE_DEPOSE (ACTDP_ID_ACDPS, ACTDP_ID_DPTRC, ACTDP_ABREGE_PIECE) VALUES (1800105, 1800105, ''BEN'');
INSERT INTO v2.INSCRIPTION_RCS (INSRC_ID_INSRC) VALUES (1800106);
INSERT INTO v2.CODE_EVENEMENT_RCS (R_CODEEVENEM_VALEUR, R_CODEEVENEM_ISBENEF) VALUES (''BEN18'', 1);
INSERT INTO v2.EVENEMENT_RCS (EVNRC_ID_EVNRC, EVNRC_ID_ACTRC, EVNRC_NUM_ORDRE, EVNRC_CODE_EVENEMENT_RCS, EVNRC_OBJET_DEPOT)
    VALUES (1800106, 1800116, 1, ''BEN18'', 0);
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_ID_DSRCS, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION)
    VALUES (1800107, 1800107, ''D1800107'', ''Q'', ''MB1'', DATEADD(DAY, -2, @aujourdhui));
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_NATURE_AFFAIRE)
    VALUES (1800108, ''2026OP81808'', N''INJONCTION RBE ANCIENNE'', ''RP'', ''OPINJRBE'');
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_NOM, PRT_QUALIF_PARTIE, PRT_ID_DSRCS)
    VALUES (1800108, 1800108, 1, ''PM'', N''ENJOINDRE DEJA OPINJRBE'', N''ENJOINDRE DEJA OPINJRBE'', ''F'', 1800108);',
    N'@aujourdhui datetime', @aujourdhui;

-- IGNORER L'EXISTENCE D'UNE RELANCE (lot 7 du plan-0b5d53ce, 03/12/2026 ; EcrivainInjonctionsBeneficiaires.cs) : le reglage
-- IgnorerExistenceRelance de SDBE / ISURV vaut « 1 » dans RIG_DEV (NATURE_DILIGENCE_PARAM, sans numero) : la recherche d'injonction de
-- RIG v2 propose aussi les dossiers BEN SANS diligence SDBE en cours (NatureDiligence.parametre.cs:784-785), que la recherche ISURV
-- retient (ExclusionsIsurv). 1100109 : un tel dossier (forme SAI18 non cotee, son gerant representant legal, le meme que celui de
-- 1100102 : il le remplace au bloc 7 de PROC_DBE_INJ.gestes), dont le dernier rappel
-- RBE de l'ancien traitement (SRBE_OLD) a ete valide le 15/01/2025 : sa relance creee avant l'injonction en prend la date (arrivee
-- RA1 de 2025, sans decaler les arrivees de 2026 des jeux suivants). Les autres dossiers BEN sans relance des jeux PROC_BE.sql et
-- PROC_DBE_RELANCE.sql entrent aussi a cet ecran, comme dans RIG v2 (PROC_DBE_INJ.attendu). Le jumeau refuse (reglage absent) :
-- DossierSansRelanceAsync, non joue ici -- le reglage est celui de RIG_DEV.
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire) VALUES (1100109, '511000109', '', N'ENJOINDRE SANS RELANCE SAS', 'C', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
VALUES (1100109, 1100109, 'B1', '2018B00109', '511000109', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
EXEC sp_executesql N'
INSERT INTO v2.NATURE_DILIGENCE_PARAM (NADIP_ID_NADIP, NADIP_NATURE_DILIGENCE, NADIP_CODE_PROCESSUS, NADIP_NUM_ORDRE, NADIP_TYPE_PARAM,
    NADIP_CODE_PARAM, NADIP_VALEUR_PARAM) VALUES (1100190, ''SDBE'', ''ISURV'', NULL, ''CritereMetier'', ''IgnorerExistenceRelance'', ''1'');
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_FORME_JURIDIQUE_UTI, INSPM_SOCI_COTEE) VALUES (1100109, ''SAI18'', 0);
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT, DRGNT_NUM_SIREN) VALUES
    (1100181, 1100109, 1, 0, ''GER18'', ''123456789'');
INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT, DRGPP_CIVILITE, DRGPP_PATRONYME, DRGPP_NOM_USAGE, DRGPP_PRENOM_USAGE,
    DRGPP_PRENOMS_ETAT_CIVIL, DRGPP_DATE_NAISSANCE, DRGPP_LIEU_NAISSANCE, DRGPP_DEPARTEMENT_NAISS, DRGPP_PAYS) VALUES
    (1100182, 1100181, ''MME'', ''MARTIN'', ''BERNARD'', ''Julie'', ''Julie Anne'', ''19800102'', ''Nantes'', ''44'', ''FRA'');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_ID_DSRCS, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_DATE_VALIDATION)
    VALUES (1100191, 1100109, ''D1511000191'', ''V'', ''SRBE_OLD'', ''20250110'', ''20250115'');';
