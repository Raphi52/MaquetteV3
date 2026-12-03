-- Jeu de LecteurInjonctionsComptesAnnuels (« Injonctions comptes annuels », PROC_DCA_INJ), lot 1 du plan « brancher
-- sur la base les procedures encore en exemple des 5 ecrans » (plan-f7ba4de2). Identifiants 11003xx. Ce qui est retenu
-- ou ecarte, et pourquoi : PROC_DCA_INJ.attendu.
-- Les tables V2 lues, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 25/11/2026), seulement les
-- colonnes lues ; colonnes manquantes ajoutees (NULL : la table a deja des lignes), lignes par sp_executesql (une colonne
-- ajoutee dans ce lot d'instructions n'existe pas encore quand SQL Server le compile).
-- Les demandes DCA / DCADEMAT de ce jeu entrent aussi a l'ecran « Comptes annuels » (PROC_DCA) : un depot apres
-- injonction EST un depot ; PROC_DCA n'a pas de .attendu, le banc ne controle ses lignes qu'avant les jeux. Le jumeau
-- « relance IDCA SANS instance » est dans PROC_DCA_RELANCE.sql (dossier 1100412, demande 1100458) : sa diligence est
-- une relance, elle appartient a cet ecran-la.
-- Les mots directeurs que l'injonction ecrit (MotsDirecteursV2.cs, lot 5 du plan-0b5d53ce) : les tables de PROC_MDJUD.sql et
-- PROC_XXAFF.sql (jouees apres ce jeu), creees ici a l'identique, plus les colonnes de RIG_DEV qu'elles n'ont pas (date d'audience, chambre).
IF OBJECT_ID(N'v2.RIG_MOTS_DIRECTEUR_PCINST') IS NULL
    CREATE TABLE v2.RIG_MOTS_DIRECTEUR_PCINST (MDPCI_ID_MDPCI int NOT NULL PRIMARY KEY, MDPCI_ID_PRCLL int NULL, MDPCI_ID_INSTN int NULL,
        MDPCI_MOTS varchar(max) NULL, MDPCI_ID_PREVE int NULL);
IF COL_LENGTH('v2.RIG_MOTS_DIRECTEUR_PCINST', 'MDPCI_DATE_AUD') IS NULL ALTER TABLE v2.RIG_MOTS_DIRECTEUR_PCINST ADD MDPCI_DATE_AUD datetime NULL;
IF OBJECT_ID(N'v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE') IS NULL
    CREATE TABLE v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE (MDAUD_ID_MDAUD int NOT NULL PRIMARY KEY, MDAUD_ID_MDPCI int NOT NULL);
IF COL_LENGTH('v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE', 'MDAUD_DATE_AUDIENCE') IS NULL
    ALTER TABLE v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE ADD MDAUD_DATE_AUDIENCE datetime NULL;
IF COL_LENGTH('v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE', 'MDAUD_CHAMBRE') IS NULL ALTER TABLE v2.RIG_MOTS_DIRECTEUR_DATE_AUDIENCE ADD MDAUD_CHAMBRE varchar(10) NULL;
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
IF OBJECT_ID(N'v2.DEMANDE') IS NULL
    CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_ID_DSRCS int NULL, DMND_ID_ACTRC int NULL,
        DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_CODE_PROSS varchar(40) NULL,
        DMND_DATE_CREATION datetime NULL, DMND_DATE_VALIDATION datetime NULL);

-- Les dossiers (rec.Entreprise et rec.DossierRcs : meme identifiant) et l'action de chaque diligence.
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire)
SELECT v.Id, '511000' + RIGHT(CAST(v.Id AS varchar(7)), 3), '', v.Nom, 'C', 0
FROM (VALUES (1100301, N'INJONCTION ALPHA SARL'), (1100302, N'INJONCTION BETA SAS'), (1100303, N'INJONCTION GAMMA SARL'),
             (1100304, N'INJONCTION DELTA SAS'), (1100305, N'INJONCTION EPSILON SARL'), (1100306, N'INJONCTION ZETA SAS'),
             (1100307, N'INJONCTION ETA SARL'), (1100310, N'INJONCTION KAPPA SAS')) AS v (Id, Nom);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', '2018B' + RIGHT(CAST(v.Id AS varchar(7)), 5), '511000' + RIGHT(CAST(v.Id AS varchar(7)), 3), '20180101',
       'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0
FROM (VALUES (1100301), (1100302), (1100303), (1100304), (1100305), (1100306), (1100307), (1100310)) AS v (Id);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification)
SELECT v.Id, v.Id, NULL, 'SDCA', 'C', 'V', 0
FROM (VALUES (1100301), (1100302), (1100303), (1100304), (1100305), (1100306), (1100307), (1100310)) AS v (Id);
SET IDENTITY_INSERT rec.ActionRegistre OFF;

EXEC sp_executesql N'
-- Chaque dossier est sous injonction depuis J-30 : diligence SDCA, relance 1, puis relance IDCA portant une instance.
-- 1100310 : la meme injonction, mais sur une diligence SASSOSCI (pas une injonction DCA).
-- 1100304 : le depot 1100314 valide (J-8) a clos la diligence, regularisee a la meme date.
INSERT INTO v2.DILIGENCE_RCS (DLGRC_ID_DLGRC, DLGRC_ID_ACTRC, DLGRC_NATURE_DILIGENCE, DLGRC_ETAT_DILIGENCE, DLGRC_ETAT_RELANCE,
    DLGRC_DATE_REGULARISATION)
SELECT v.Id, v.Id, v.Nature, CASE WHEN v.Id = 1100304 THEN ''9'' ELSE ''1'' END, ''4'',
       CASE WHEN v.Id = 1100304 THEN DATEADD(DAY, -8, @aujourdhui) END
FROM (VALUES (1100301, ''SDCA''), (1100302, ''SDCA''), (1100303, ''SDCA''), (1100304, ''SDCA''), (1100305, ''SDCA''),
             (1100306, ''SDCA''), (1100307, ''SDCA''), (1100310, ''SASSOSCI'')) AS v (Id, Nature);
INSERT INTO v2.RELANCE_RCS (RLCRC_ID_RLCRC, RLCRC_ID_DLGRC, RLCRC_NUM_ORDRE, RLCRC_DATE_RELANCE, RLCRC_DATE_LIMITE,
    RLCRC_TYPE_RELANCE, RLCRC_ID_INSTN, RLCRC_FACTURE)
SELECT v.Id + 20, v.Id, 1, DATEADD(DAY, -90, @aujourdhui), DATEADD(DAY, -60, @aujourdhui), ''S'', NULL, 0
FROM (VALUES (1100301), (1100302), (1100303), (1100304), (1100305), (1100306), (1100307), (1100310)) AS v (Id)
UNION ALL
SELECT v.Id + 40, v.Id, 2, DATEADD(DAY, -30, @aujourdhui), NULL, ''IDCA'', 1100399, 0
FROM (VALUES (1100301), (1100302), (1100303), (1100304), (1100305), (1100306), (1100307), (1100310)) AS v (Id);

-- Les demandes de depot.
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_ID_DSRCS, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION,
    DMND_DATE_VALIDATION) VALUES
    (1100311, 1100301, ''2601100311'', ''Q'', ''DCADEMAT'', DATEADD(DAY, -2, @aujourdhui), NULL),   -- demat qualifiee : a traiter
    (1100312, 1100302, ''2601100312'', ''A'', ''DCA'', DATEADD(DAY, -1, @aujourdhui), NULL),        -- papier arrive : a traiter
    (1100313, 1100303, ''2601100313'', ''I'', ''DCA'', DATEADD(DAY, -5, @aujourdhui), NULL),        -- interrompue : en cours
    (1100314, 1100304, ''2601100314'', ''V'', ''DCADEMAT'', DATEADD(DAY, -10, @aujourdhui), DATEADD(DAY, -8, @aujourdhui)),
    (1100315, 1100305, ''2601100315'', ''T'', ''DCA'', DATEADD(DAY, -12, @aujourdhui), DATEADD(DAY, -11, @aujourdhui)),
    (1100316, 1100306, ''2601100316'', ''N'', ''DCA'', DATEADD(DAY, -15, @aujourdhui), DATEADD(DAY, -14, @aujourdhui)),
    -- refus, cree LE JOUR de l''injonction : retenu (borne incluse) -- jumeau ecarte 1100318 (la veille)
    (1100317, 1100307, ''2601100317'', ''O'', ''DCADEMAT'', DATEADD(DAY, -30, @aujourdhui), NULL),
    -- depot la VEILLE de l''injonction : ecarte -- jumeau retenu 1100317
    (1100318, 1100301, ''2601100318'', ''Q'', ''DCA'', DATEADD(DAY, -31, @aujourdhui), NULL),
    -- supprime (X) apres l''injonction : ecarte -- jumeau retenu 1100312 (A)
    (1100319, 1100302, ''2601100319'', ''X'', ''DCA'', DATEADD(DAY, -1, @aujourdhui), NULL),
    -- autre processus (DAS) apres l''injonction : ecarte -- jumeau retenu 1100311
    (1100320, 1100301, ''2601100320'', ''Q'', ''DAS'', DATEADD(DAY, -1, @aujourdhui), NULL),
    -- dossier dont l''« injonction » est sur une diligence SASSOSCI : ecarte -- jumeau retenu 1100312
    (1100321, 1100310, ''2601100321'', ''Q'', ''DCA'', DATEADD(DAY, -1, @aujourdhui), NULL),
    -- depot APRES la regularisation de l''injonction de 1100304 (exercice suivant) : ecarte -- jumeau retenu 1100314
    -- (cree avant, valide le jour de la regularisation)
    (1100322, 1100304, ''2601100322'', ''Q'', ''DCA'', DATEADD(DAY, -3, @aujourdhui), NULL);',
    N'@aujourdhui datetime', @aujourdhui;

-- Lot 5 du plan-0b5d53ce (03/12/2026) : ce que l'injonction DCA ecrit de plus (InjonctionsIsurv.cs, en tete « AJOUTES PAR LE LOT 5 »).
--   - l'ordonnance de OPDCA18 : son parametre d'edition INJDCA18 (absent jusqu'ici : bloc 4 n'avait pas d'ordonnance ; le jumeau sans
--     parametre reste OPRBE18, PROC_DBE_INJ.sql) et ForcerDiffere = 1 pour SDCA (la file INJONCTION_DCA, PROC_ISURV.cs:456-459) ;
--   - l'evenement de creation DCAC18 du code affaire POP18 et sa maquette DCAC18ED (document interne, lettre simple), deposee sur la
--     demande de l'instance ; XX18 reste absent de CODE_EVE_PRO : ecarte (jumeau DCAC18).
-- Les tables, a l'identique de PROC_RETAUD.sql et PROC_GCONV.sql (joues apres ce jeu).
IF OBJECT_ID(N'v2.CEP_EDITION') IS NULL
    CREATE TABLE v2.CEP_EDITION (CEPED_ID_CEPED int NOT NULL PRIMARY KEY, CEPED_CODE_EVE_PRO varchar(10) NOT NULL, CEPED_TYPE_EP varchar(1) NOT NULL,
        CEPED_CODE_EDITION varchar(32) NOT NULL, CEPED_DESTI_MODE_ENVOI varchar(max) NULL);
IF COL_LENGTH('v2.CEP_EDITION', 'CEPED_CONDITION') IS NULL ALTER TABLE v2.CEP_EDITION ADD CEPED_CONDITION varchar(250) NULL;
IF COL_LENGTH('v2.CEP_EDITION', 'CEPED_AUTRE_PARAMETRE') IS NULL ALTER TABLE v2.CEP_EDITION ADD CEPED_AUTRE_PARAMETRE varchar(100) NULL;
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_LISTE') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_LISTE varchar(4000) NOT NULL DEFAULT '';
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_CODE_DOCUMENT') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_CODE_DOCUMENT varchar(20) NULL;
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_IMPRESSION') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_IMPRESSION bit NULL;
IF OBJECT_ID(N'v2.DESTINATAIRE_INSTITUTIONNEL') IS NULL
    CREATE TABLE v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE varchar(10) NOT NULL PRIMARY KEY, DTINS_LIBELLE varchar(100) NOT NULL,
        DTINS_BLOC_ADRESSE varchar(150) NULL, DTINS_TYPE varchar(10) NOT NULL, DTINS_CIVILITE_DEVELOPPEE varchar(500) NULL,
        DTINS_FORMULE_POLITESSE varchar(1000) NULL, DTINS_ADRESSE_MAIL varchar(1000) NULL, DTINS_NOM_COFFRE varchar(100) NULL,
        DTINS_DATE_DEMARRAGE_COFFRE datetime NULL, DTINS_ACTIF bit NOT NULL);
IF COL_LENGTH('v2.PARTIE', 'PRT_NUMERO_SOURCE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_NUMERO_SOURCE varchar(40) NULL;
EXEC sp_executesql N'
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_CODE_DOCUMENT,
    PRMED_IMPRESSION, PRMED_TYPE_GENERATION) VALUES
    (''INJDCA18'', ''ORDONNANCE INJONCTION DCA 18'',
     ''<PARAMETRES CODE_ENTITE_SOURCE="DECI_JUDICIAIRE" LIBELLE_DOCUMENT="ORDONNANCE INJONCTION DCA 18" TYPE_GENERATION="FUSION_RIG" />'',
     1, 0, ''ORD'', 1, ''FUSION_RIG''),
    (''DCAC18ED'', ''AVIS INJONCTION DCA 18'',
     ''<PARAMETRES CODE_ENTITE_SOURCE="INSTANCE" LIBELLE_DOCUMENT="AVIS INJONCTION DCA 18" TYPE_GENERATION="FUSION_RIG" />'',
     1, 0, ''AVIS'', 1, ''FUSION_RIG'');
INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN) VALUES (''DCAC18'', ''Creation injonction DCA lot 5'');
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI)
    VALUES (1800091, ''DCAC18'', ''I'', ''DCAC18ED'', ''DI'');
UPDATE v2.CODE_AFFAIRE SET R_CODEAFFAIR_CODE_EVE_PRO_CREA = ''XX18;DCAC18'' WHERE R_CODEAFFAIR_VALEUR = ''POP18'';
UPDATE v2.NATURE_DILIGENCE_PARAM SET NADIP_VALEUR_PARAM = ''1'' WHERE NADIP_ID_NADIP = 1800028;';
-- L'arrivee, la categorie et la ligne du rapport general de chaque demande creee (CreationV2.EnregistrerDemandeAsync, Demande.cs:476-517),
-- aux types de RIG_DEV (Source\BaseDeDonnees\RigDatabase\dbo\Tables\ARRIVEE.sql, LIGNE_RAPP_GENE.sql). La serie ARRD est celle de la base V3.
IF OBJECT_ID(N'v2.ARRIVEE') IS NULL
    CREATE TABLE v2.ARRIVEE (ARRV_ID_ARRV int IDENTITY(1, 1) NOT NULL PRIMARY KEY, ARRV_NUM_ARRIVEE varchar(11) NULL, ARRV_MODE_ARRIVEE varchar(5) NOT NULL,
        ARRV_DATEHEURE datetime NULL, ARRV_NOM varchar(255) NULL, ARRV_REFERENCES varchar(35) NULL, ARRV_PAIEMENT_JOINT bit NOT NULL DEFAULT (0),
        ARRV_CASE_COURRIER varchar(10) NULL);
IF OBJECT_ID(N'v2.LIGNE_RAPP_GENE') IS NULL
    CREATE TABLE v2.LIGNE_RAPP_GENE (LRPGN_ID_LRPGN int IDENTITY(1, 1) NOT NULL PRIMARY KEY, LRPGN_ID_DMND int NULL, LRPGN_ID_UTLST int NULL,
        LRPGN_DATE_EFFECTIVE datetime NOT NULL, LRPGN_NUM_LIGNE int NOT NULL, LRPGN_HEURE_DEBUT_SAISIE datetime NULL, LRPGN_HEURE_FIN datetime NULL,
        LRPGN_ETAT_DEMANDE_SORTIE varchar(1) NOT NULL DEFAULT (''), LRPGN_SERVEUR_APPLI varchar(255) NULL);
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_ARRV') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_ARRV int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_CTGR') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_CTGR int NULL;
IF OBJECT_ID(N'v2.DEMANDE_EDITION') IS NOT NULL AND COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LOT') IS NULL
    ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LOT varchar(30) NULL;
-- La categorie « OPE » (rec.TypeDemande par sa Reference, Metier.CategorieId) : la demande de l'instance la recoit ; « ISURV » n'a pas de
-- type ici : la demande du lot reste sans categorie, comme RIG v2 sans CATEGORIE de ce code (jumeau).
SET IDENTITY_INSERT rec.TypeDemande ON;
INSERT INTO rec.TypeDemande (Id, Reference, Niveau, LibelleEcran, CreationDossier, AffichageTous, DistributionAuto, AffichageDistribution,
    PrioriteGroupe, RegistreArrivee)
SELECT 1800099, 'OPE', 3, 'Ouverture instance banc lot 5', 0, 0, 0, 0, 0, 0 WHERE NOT EXISTS (SELECT 1 FROM rec.TypeDemande WHERE Reference = 'OPE');
SET IDENTITY_INSERT rec.TypeDemande OFF;
-- La serie ARRD du jour (un compteur par jour), declaree comme le banc des ecrans faits main (tests\EcransMainBaseCheck\ParcoursLot7.cs:188-190).
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'ARRD')
    INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut)
    VALUES ('ARRD', YEAR(@aujourdhui), DATEPART(dayofyear, @aujourdhui), 'Numéro des arrivées, type Demande', 'LAQC', 2, 'A', '', 5, 1);
-- Le libelle de l'entite source de l'ordonnance (DemandeEdition.LibelleSource -> GetLibelleSource, DemandeEdition.cs:3350-3395) :
-- ENTITE DECI_JUDICIAIRE de RIG_DEV, « Décision judiciaire » (lu le 03/12/2026) ; la table au schema de PROC_GDEST_INST.sql.
IF OBJECT_ID(N'v2.ENTITE') IS NULL
    CREATE TABLE v2.ENTITE (ENTT_CODE_ENTITE varchar(16) NOT NULL PRIMARY KEY, ENTT_LIBELLE varchar(32) NOT NULL);
INSERT INTO v2.ENTITE (ENTT_CODE_ENTITE, ENTT_LIBELLE)
SELECT 'DECI_JUDICIAIRE', N'Décision judiciaire' WHERE NOT EXISTS (SELECT 1 FROM v2.ENTITE WHERE ENTT_CODE_ENTITE = 'DECI_JUDICIAIRE');
