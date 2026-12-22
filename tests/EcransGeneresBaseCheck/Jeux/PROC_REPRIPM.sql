-- Jeu de LecteurReprisePm / EcrivainReprisePm (« Reprise d'une personne morale », PROC_REPRIPM), lot 35 du plan-0b5d53ce. Identifiants
-- 23007xx, numeros de gestion « 2018B7xxxx ». Ce qui est retenu ou ecarte, et pourquoi : PROC_REPRIPM.attendu, .recherches et .gestes.
-- Les dossiers : rcs.Identite et rec.DossierRcs (meme identifiant), comme PROC_XEX.sql ; les demandes : v2.DEMANDE du banc, aux colonnes
-- que la V2 y ecrit (RIG_DEV, lu le 07/12/2026 : DMND_CODE_PROSS 'REPRIPM', etats Q a valider, V validee).
IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NUM_INDICATIF') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NUM_INDICATIF varchar(14) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_EN_COURS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_EN_COURS bit NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM_UTILISATEUR') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM_UTILISATEUR varchar(255) NULL;
-- La date de modification : RIG_DEV, datetime, egale a la date de validation pour 3 238 reprises sur 3 238 (lu le 08/12/2026) ; la validation l'ecrit.
IF COL_LENGTH('v2.DEMANDE', 'DMND_DATE_MODIFICATION') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_DATE_MODIFICATION datetime NULL;
-- Les colonnes de l'edition que la reprise ecrit et que le banc relit (RIG_DEV, lu le 08/12/2026 : LGEDT_RECTO_VERSO et LGEDT_DIFFERE bit NOT NULL,
-- LGEDT_IMP_BAC varchar(10)). LignesEditionV2 n'ecrit un drapeau que si la base le porte : sans ces colonnes, la reprise n'a pas ses deux extraits.
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_RECTO_VERSO') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_RECTO_VERSO bit NOT NULL DEFAULT 0;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_DIFFERE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_DIFFERE bit NOT NULL DEFAULT 0;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_IMP_BAC') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_IMP_BAC varchar(10) NULL;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (2300701, 'Morale'), (2300702, 'Morale'), (2300703, 'Morale'), (2300704, 'Morale'), (2300705, 'Morale'), (2300706, 'Morale'), (2300707, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (2300701, 2300701, '523007010', NULL, N'REPRISE ALPHA SARL'), (2300702, 2300702, '523007020', NULL, N'REPRISE BETA SAS'),
    (2300703, 2300703, '523007030', NULL, N'REPRISE GAMMA SARL'), (2300704, 2300704, '523007040', NULL, N'REPRISE DELTA SCI'),
    (2300705, 2300705, '523007050', NULL, N'REPRISE EPSILON SAS'),
    (2300706, 2300706, '523007060', NULL, N'REPRISE ZETA SAS'),
    (2300707, 2300707, '523007070', NULL, N'REPRISE ETA SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise, DateRadiation) VALUES
    -- la reprise a valider de la demande D2600701 (B1) : le jumeau accepte de la liste et du geste
    (2300701, 2300701, 'B1', '2018B70001', '523007010', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, NULL),
    -- une reprise deja validee (D2600702, historique) : sa ligne est validee dans la liste
    (2300702, 2300702, 'B1', '2018B70002', '523007020', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, NULL),
    -- RADIE (C1, 30/06/2020) : la reprise est validee avec un avertissement, comme l'ancien RIG (ni refus ni blocage)
    (2300703, 2300703, 'C1', '2018B70003', '523007030', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, '20200630'),
    -- de type A1 (commercant, pas une personne morale) : refus de la reprise, sur le dossier saisi comme sur celui d'une demande
    (2300704, 2300704, 'A1', '2018B70004', '523007040', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, NULL),
    -- un dossier B1 sans reprise : la formalite neuve le prend (aucune demande saisie)
    (2300705, 2300705, 'B1', '2018B70005', '523007050', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, NULL),
    -- le dossier de la demande a valider D2600731 : le lot de trois demandes par lot (Program.cs, « PROC_REPRIPM par lot ») la valide
    (2300706, 2300706, 'B1', '2018B70006', '523007060', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, NULL),
    -- le dossier de la demande a valider D2600707, qui porte une ligne d'historique RBE : refusee (controle 4), jamais validee sans ses beneficiaires
    (2300707, 2300707, 'B1', '2018B70007', '523007070', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, NULL);
SET IDENTITY_INSERT rec.DossierRcs OFF;
EXEC sp_executesql N'
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_ID_DSRCS, DMND_DATE_CREATION,
    DMND_DATE_VALIDATION, DMND_NOM, DMND_NUM_INDICATIF) VALUES
    -- a valider (Q) : la liste la range en tete, la plus recente d''abord
    (2300717, ''D2600731'', ''Q'', ''REPRIPM'', 2300706, ''20261205 09:00'', NULL, ''REPRISE ZETA SAS'', ''2018B70006''),
    (2300711, ''D2600701'', ''Q'', ''REPRIPM'', 2300701, ''20261201 09:00'', NULL, ''REPRISE ALPHA SARL'', ''2018B70001''),
    (2300713, ''D2600703'', ''Q'', ''REPRIPM'', 2300703, ''20261202 09:00'', NULL, ''REPRISE GAMMA SARL'', ''2018B70003''),
    (2300718, ''D2600707'', ''Q'', ''REPRIPM'', 2300707, ''20261130 09:00'', NULL, ''REPRISE ETA SAS'', ''2018B70007''),
    (2300716, ''D2600706'', ''Q'', ''REPRIPM'', 2300704, ''20261203 09:00'', NULL, ''REPRISE DELTA SCI'', ''2018B70004''),
    -- validee (V) : la liste la range apres les a valider ; le geste la refuse (« elle est validee »)
    (2300712, ''D2600702'', ''V'', ''REPRIPM'', 2300702, ''20261110 09:00'', ''20261120 10:00'', ''REPRISE BETA SAS'', ''2018B70002''),
    -- ECARTEE de la liste : une demande MDIL (diligences RCS, autre processus) qui porte le dossier 2018B70005 -- jumeau du refus « n''est pas une reprise ».
    -- MDIL et non B1_C : PROC_IMMAT liste les creations B1_C de ce banc, et ce jeu ne doit pas s''y ajouter.
    (2300714, ''D2600704'', ''Q'', ''MDIL'', 2300705, ''20261204 09:00'', NULL, ''REPRISE EPSILON SAS'', ''2018B70005'');';
-- L'historique RBE d'une demande (v2.RBE_DATA, alimentee dans RIG v2 par le flux entrant RBE_HISTO) : RIG v2 en charge les beneficiaires a la
-- reprise (ULT_RBEHISTO.cs:41), la V3 pas encore : la demande D2600707, qui en porte une ligne, est refusee (controle 4). Colonnes de RIG_DEV
-- (types lus sur la copie de dev le 08/12/2026), celles que la V3 lit : idDmnd et idDsrcs (la vue ViewRbeData exige un dossier).
IF OBJECT_ID('v2.RBE_DATA') IS NULL CREATE TABLE v2.RBE_DATA (ID int IDENTITY(1,1) NOT NULL PRIMARY KEY, Siren nvarchar(255) NULL,
    NomPatronymiqueBeneficiaireEffectif nvarchar(255) NULL, DateDepot datetime NULL, CodeRetour nvarchar(255) NULL, idDsrcs int NULL,
    numGestion varchar(10) NULL, idDmnd int NULL, numDemande varchar(11) NULL);
EXEC sp_executesql N'INSERT INTO v2.RBE_DATA (Siren, NomPatronymiqueBeneficiaireEffectif, DateDepot, CodeRetour, idDsrcs, numGestion, idDmnd, numDemande)
    VALUES (''523007070'', ''BENEFICIAIRE ETA'', ''20210615'', ''0'', 2300707, ''2018B70007'', 2300718, ''D2600707'');';
-- ================================================================ REPRIPP ET REPRIPM2 (lot 3 du plan-9ec7f16d, 22/12/2026)
-- Un commercant (A1 : D2690300021 a valider), une societe secondaire (B2 : D2690300022), et un dossier A2 qu'aucune reprise ne prend (2018A90023).
SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) VALUES (9030021, 'Physique'), (9030022, 'Morale'), (9030023, 'Physique'); SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES (9030021, 9030021, '903000212', NULL, N'REPRISE Louise'),
    (9030022, 9030022, '903000220', NULL, N'REPRISE SECONDAIRE SAS'), (9030023, 9030023, '903000238', NULL, N'REPRISE Annexe');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier,
    EtatInfo, InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise) VALUES
    (9030021, 9030021, 'A1', '2018A90021', '903000212', '20180101', '1', 0, 0, '20180101', '1', '1', 0, 0, 0, 0, 0, 0, 0),
    (9030022, 9030022, 'B2', '2018B90022', '903000220', '20180101', '5', 0, 0, '20180101', '1', '1', 0, 0, 0, 0, 0, 0, 0),
    (9030023, 9030023, 'A2', '2018A90023', '903000238', '20180101', '1', 0, 0, '20180101', '1', '1', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
EXEC sp_executesql N'INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_ID_DSRCS, DMND_DATE_CREATION, DMND_NOM, DMND_NUM_INDICATIF) VALUES
    (9030021, ''D2690300021'', ''Q'', ''REPRIPP'', 9030021, ''20261125 09:00'', ''REPRISE Louise'', ''2018A90021''),
    (9030022, ''D2690300022'', ''Q'', ''REPRIPM2'', 9030022, ''20261124 09:00'', ''REPRISE SECONDAIRE SAS'', ''2018B90022'');';
