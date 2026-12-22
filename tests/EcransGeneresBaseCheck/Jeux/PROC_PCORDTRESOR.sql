-- Jeu du LOT 24 du plan-0b5d53ce (« Expresso 5/6 » : comptes des PC, créances, Trésor ; 10/12/2026). Ses lignes servent les sept écrans du lot :
-- ce fichier, le DERNIER des jeux du lot dans l'ordre des noms (PROC_CREANCEPC, PROC_FACTPCMASSE*, PROC_PAYEURAFFECT, PROC_PCENCAISS,
-- PROC_PCLENCAISS le précèdent), les pose toutes ; les autres jeux du lot n'ont que leur commentaire. Identifiants 247xxxx (lot 24) :
-- 24700xx clients (rec.Client), 24701xx PC, 24702xx entreprises, 24704xx affaires, 24705xx encaissements, 24706xx ventilations, 24707xx demandes,
-- 24709xx articles utilisés ; les créances transitoires 2247001-2247002, SOUS 2400901, la plus haute des jeux : les gestes de PROC_INTEGCREANCE
-- prennent MAX + 1 et attendent 2400903 (mesuré au banc du 10/12/2026 avec 2471001 : son bloc 19 rouge). Types : RIG_DEV
-- (SSDT FACTURE.sql, INSTANCE.sql, DECISION_JUDICIAIRE.sql, PARTIE.sql) ; PROCEDURE_COLLECTIVE a son IDENTITY sur le banc, comme dans les autres jeux.
--
-- RIEN DE NEUF DANS LES LISTES DES AUTRES ÉCRANS (mesuré au banc du 10/12/2026 : 36 échecs quand ce jeu posait ses propres modes de paiement,
-- articles, payeur, réglage et compteurs JROP/JGAFF/JGOP -- PROC_ARTICLE, PROC_GESTMODEPAIEMENT, PROC_GESTTIERSPAYEURS, PROC_PARAMEXPRESSO en
-- avaient des lignes de plus, et les ordonnances d'IP de PROC_IPSUIVI/PROC_SURVIP prenaient la structure « OP » du compteur JROP posé ici). Ce
-- jeu REPREND donc : le tiers payeur TPG 2400206 et le payeur principal L14A 2400201 (PROC_GESTTIERSPAYEURS.sql), les modes L15CH (chèque, saisie)
-- et L15VI (hors saisie) de PROC_GESTMODEPAIEMENT.sql, les articles L13PR01 (principal) et L15TI0 (titre composé) de PROC_ARTICLE.sql. Ses
-- seuls ajouts visibles ailleurs sont ses neuf comptes PC, dans la liste des clients (PROC_GCLIENT.attendu), et leurs neuf PC, dans
-- « Modification d'une PC » (PROC_MPC.attendu et le bloc 12 de PROC_MPC.gestes, qui relisent toutes les PC). Leurs noms ne reprennent aucun
-- mot que d'autres jeux cherchent (PROC_DCA compte les clients « %iota% »).
--
-- Les comptes PC (EstComptePc, groupe PC, adresse par défaut pour la ligne d'édition de la facture) et leurs écritures au TPG :
--   26RJ7401 ANCRE, 26RJ7402 BALISE, 26RJ7403 CORDAGE : une facture TPG chacun (100,00 / 50,00 / 30,00) créée à J-20, DEMANDÉE au Trésor à
--     J-10, comptabilisée -- la grille de la provision multi-compte TPG au relevé de J-5 (frmPCEncaiss m_RemplirGrid : les écritures demandées) ;
--   26RJ7404 DRISSE : une facture TPG de 40,00 NON demandée, comptabilisée, son article sur l'affaire 2470401 -- l'ordonnance au Trésor (« Ok ») ;
--     un encaissement TPG de 75,00 déjà demandé (J-500) : hors de la liste du Trésor, et hors de la grille (encaissé sans facture demandée) ;
--   26RJ7405 ECOUTE : une facture TPG de 25,00 non demandée, NON comptabilisée -- en rouge (VerifLigne) ;
--   26RJ7406 FOC : une facture TPG de 20,00 et un encaissement TPG de 60,00, non demandés, comptabilisés -- créditrice (bloquée) ;
--   26RJ7407 GREEMENT : sans tiers payeur (PRCLL_ID_PYEUR NULL) -- l'affectation du payeur, et la facture refusée sans payeur par défaut du greffe ;
--   26RJ7408 HAUBAN : payeur L14A (principal) -- la facture prend le payeur de sa PC ;
--   26RJ7409 ISSAS : compte EN SOMMEIL -- la facture refusée (« Aucun client PC actif »).
-- Une provision multi-compte déjà faite (affaire « VENTILATION du mandataire : TPG », encaissement 2470502) et deux factures déjà saisies en
-- masse (demandes « FACTURE du Cmpt N° 26RJ7401 » et « … 26RJ7404 ») : les lignes des écrans de saisie avant leurs gestes ; les autres
-- factures portent un numéro de demande sans ligne DEMANDE (FACTU_NUM_DEMANDE est NOT NULL sur le banc) : une ligne par demande comme RIG v2.
-- Les dates des encaissements sont J-1 et J-2 : dans la période par défaut de la liste des encaissements PC (du 1er janvier à aujourd'hui,
-- frmPCListeEncaiss Form_Load) sauf les 1er et 2 janvier, et jamais le jour du banc que lisent la caisse et les encaissements du lot 22.
-- Deux créances transitoires du fichier « AMITEL » déjà intégrées (une admise, une contestée) sur la PC 2026RJ7401 : la liste « Créances
-- d'une PC » cherchée par son numéro ; intégrées, elles n'entrent pas dans « Intégrer des créances » (sa liste ne prend que les non intégrées).
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_PYEUR') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_PYEUR int NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_DEMANDE_TPG') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_DEMANDE_TPG datetime NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_COMPTABILISATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_COMPTABILISATION datetime NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_REFERENCES_CLIENT') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_REFERENCES_CLIENT varchar(255) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_DESIGNATION_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DESIGNATION_FACTURATION varchar(255) NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUMERO_FACTURE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUMERO_FACTURE varchar(25) NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUM_DEMANDE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUM_DEMANDE varchar(32) NULL;
IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_DATE_COMPTABILISATION') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_DATE_COMPTABILISATION datetime NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_PRCLL') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_PRCLL int NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_CRTRA') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_CRTRA int NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_QUALIF_JURIDICTION') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_QUALIF_JURIDICTION varchar(3) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_QUALIF_PROCEDURE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_QUALIF_PROCEDURE varchar(3) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ETAT_VAX') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ETAT_VAX varchar(4) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ETAT_TRANSMISSION') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ETAT_TRANSMISSION varchar(1) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_AVANT_DIRE_DROIT') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_AVANT_DIRE_DROIT varchar(1) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_RESSORT') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_RESSORT varchar(1) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_CONTRADICTOIRE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_CONTRADICTOIRE varchar(1) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_SENS_GENERAL') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_SENS_GENERAL varchar(5) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_MODE_PRESENTATION') IS NULL ALTER TABLE v2.PARTIE ADD PRT_MODE_PRESENTATION varchar(2) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_NUMERO_SOURCE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_NUMERO_SOURCE varchar(40) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_ADRBS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_ADRBS int NULL;

EXEC sp_executesql N'
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, EstComptePc, EstCompteWeb, Groupe) VALUES
    (2470001, ''26RJ7401'', ''41126RJ7401'', ''ANCRE BATIMENT'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''PC''),
    (2470002, ''26RJ7402'', ''41126RJ7402'', ''BALISE TRANSPORTS'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''PC''),
    (2470003, ''26RJ7403'', ''41126RJ7403'', ''CORDAGE SERVICES'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''PC''),
    (2470004, ''26RJ7404'', ''41126RJ7404'', ''DRISSE HABITAT'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''PC''),
    (2470005, ''26RJ7405'', ''41126RJ7405'', ''ECOUTE CONSEIL'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''PC''),
    (2470006, ''26RJ7406'', ''41126RJ7406'', ''FOC COMMERCE'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''PC''),
    (2470007, ''26RJ7407'', ''41126RJ7407'', ''GREEMENT FOURNITURES'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''PC''),
    (2470008, ''26RJ7408'', ''41126RJ7408'', ''HAUBAN BOIS'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''PC''),
    (2470009, ''26RJ7409'', ''41126RJ7409'', ''ISSAS SOMMEIL'', NULL, ''PM'', ''C'', ''S'', 1, 0, ''PC'');
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut) VALUES
    (2470001, ''1 rue des Comptes'', NULL, ''38000'', ''GRENOBLE'', 1), (2470002, ''2 rue des Comptes'', NULL, ''38000'', ''GRENOBLE'', 1),
    (2470003, ''3 rue des Comptes'', NULL, ''38000'', ''GRENOBLE'', 1), (2470004, ''4 rue des Comptes'', NULL, ''38000'', ''GRENOBLE'', 1),
    (2470005, ''5 rue des Comptes'', NULL, ''38000'', ''GRENOBLE'', 1), (2470006, ''6 rue des Comptes'', NULL, ''38000'', ''GRENOBLE'', 1),
    (2470007, ''7 rue des Comptes'', NULL, ''38000'', ''GRENOBLE'', 1), (2470008, ''8 rue des Comptes'', NULL, ''38000'', ''GRENOBLE'', 1),
    (2470009, ''9 rue des Comptes'', NULL, ''38000'', ''GRENOBLE'', 1);
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES (''PM'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (2470204, ''Morale''), (2470205, ''Morale''), (2470206, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (2470204, 2470204, NULL, ''PM'', ''DRISSE HABITAT SARL''), (2470205, 2470205, NULL, ''PM'', ''ECOUTE CONSEIL SAS''),
    (2470206, 2470206, NULL, ''PM'', ''FOC COMMERCE SA'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT v2.PROCEDURE_COLLECTIVE ON;
INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_ID_CLIEN, PRCLL_ID_PYEUR, PRCLL_NOM_AFFAIRE, PRCLL_DATE_OUVERTURE, PRCLL_ID_RPRTR) VALUES
    (2470101, ''2026RJ7401'', 2470001, 2400206, ''ANCRE BATIMENT'', DATEADD(DAY, -200, @aujourdhui), NULL),
    (2470102, ''2026RJ7402'', 2470002, 2400206, ''BALISE TRANSPORTS'', DATEADD(DAY, -200, @aujourdhui), NULL),
    (2470103, ''2026RJ7403'', 2470003, 2400206, ''CORDAGE SERVICES'', DATEADD(DAY, -200, @aujourdhui), NULL),
    (2470104, ''2026RJ7404'', 2470004, 2400206, ''DRISSE HABITAT'', DATEADD(DAY, -200, @aujourdhui), 2470204),
    (2470105, ''2026RJ7405'', 2470005, 2400206, ''ECOUTE CONSEIL'', DATEADD(DAY, -200, @aujourdhui), 2470205),
    (2470106, ''2026RJ7406'', 2470006, 2400206, ''FOC COMMERCE'', DATEADD(DAY, -200, @aujourdhui), 2470206),
    (2470107, ''2026RJ7407'', 2470007, NULL, ''GREEMENT FOURNITURES'', DATEADD(DAY, -200, @aujourdhui), NULL),
    (2470108, ''2026RJ7408'', 2470008, 2400201, ''HAUBAN BOIS'', DATEADD(DAY, -200, @aujourdhui), NULL),
    (2470109, ''2026RJ7409'', 2470009, 2400206, ''ISSAS SOMMEIL'', DATEADD(DAY, -200, @aujourdhui), NULL);
SET IDENTITY_INSERT v2.PROCEDURE_COLLECTIVE OFF;
INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE) VALUES
    (2470401, DATEADD(DAY, -20, @aujourdhui), ''FACTURE du compte client : 26RJ7404 - Saisie en masse''),
    (2470402, DATEADD(DAY, -30, @aujourdhui), ''VENTILATION du mandataire : TPG''),
    (2470403, DATEADD(DAY, -40, @aujourdhui), ''FACTURE du compte client : 26RJ7401 - Saisie en masse'');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_ID_AFFRE, DMND_NOM, DMND_DATE_VALIDATION) VALUES
    (2470701, ''24PC0000701'', ''V'', ''FACT'', 2470401, ''FACTURE du Cmpt N° 26RJ7404'', DATEADD(DAY, -20, @aujourdhui)),
    (2470703, ''24PC0000703'', ''V'', ''FACT'', 2470403, ''FACTURE du Cmpt N° 26RJ7401'', DATEADD(DAY, -40, @aujourdhui));
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN, FACTU_ID_PYEUR, FACTU_MONTANT_TTC, FACTU_DATE_CREATION, FACTU_DATE_DEMANDE_TPG,
        FACTU_DATE_COMPTABILISATION) VALUES
    (''24-PCM-001'', ''24PC0000703'', 2470001, 2400206, 100.00, DATEADD(DAY, -20, @aujourdhui), DATEADD(DAY, -10, @aujourdhui), DATEADD(DAY, -15, @aujourdhui)),
    (''24-PCM-002'', ''24PC0000792'', 2470002, 2400206, 50.00, DATEADD(DAY, -20, @aujourdhui), DATEADD(DAY, -10, @aujourdhui), DATEADD(DAY, -15, @aujourdhui)),
    (''24-PCM-003'', ''24PC0000793'', 2470003, 2400206, 30.00, DATEADD(DAY, -20, @aujourdhui), DATEADD(DAY, -10, @aujourdhui), DATEADD(DAY, -15, @aujourdhui)),
    (''24-PCM-004'', ''24PC0000701'', 2470004, 2400206, 40.00, DATEADD(DAY, -20, @aujourdhui), NULL, DATEADD(DAY, -15, @aujourdhui)),
    (''24-PCM-005'', ''24PC0000795'', 2470005, 2400206, 25.00, DATEADD(DAY, -20, @aujourdhui), NULL, NULL),
    (''24-PCM-006'', ''24PC0000796'', 2470006, 2400206, 20.00, DATEADD(DAY, -20, @aujourdhui), NULL, DATEADD(DAY, -15, @aujourdhui));
INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_ID_AFFRE, ARTUT_MONTANT_TTC, ARTUT_ID_CLIEN, ARTUT_CODE_ARTICLE, ARTUT_PRIX_UHT, ARTUT_QUANTITE,
        ARTUT_MONTANT_INPI, ARTUT_MONTANT_BODACC, ARTUT_MONTANT_AUTRE, ARTUT_DATE_CREATION, ARTUT_NUMERO_FACTURE, ARTUT_NUM_DEMANDE) VALUES
    (2470901, 2470401, 40.00, 2470004, ''L24XX'', 40.00, 1, 0, 0, 0, DATEADD(DAY, -20, @aujourdhui), ''24-PCM-004'', ''24PC0000701''),
    (2470902, 2470403, 100.00, 2470001, ''L24XX'', 100.00, 1, 0, 0, 0, DATEADD(DAY, -40, @aujourdhui), ''24-PCM-001'', ''24PC0000703'');
INSERT INTO v2.ENCAISSEMENT (ENCMT_ID_ENCMT, ENCMT_MONTANT, ENCMT_DATE_ENCAISSEMENT, ENCMT_DESIGNATION_PAYEUR, ENCMT_NUMERO_TITRE, ENCMT_MODE_PAIEMENT,
        ENCMT_DATE_COMPTABILISATION) VALUES
    (2470501, 60.00, DATEADD(DAY, -1, @aujourdhui), ''TRESOR BANC'', ''L24T01'', ''L15CH'', DATEADD(DAY, -1, @aujourdhui)),
    (2470502, 75.00, DATEADD(DAY, -2, @aujourdhui), ''TRESOR BANC'', ''L24T02'', ''L15CH'', DATEADD(DAY, -2, @aujourdhui));
INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_PYEUR, VENTI_ID_ENCMT, VENTI_ID_AFFRE, VENTI_ID_CLIEN, VENTI_MONTANT, VENTI_DATE_VENTILATION, VENTI_DATE_DEMANDE_TPG) VALUES
    (2470601, 2400206, 2470501, 2470401, 2470006, 60.00, DATEADD(DAY, -1, @aujourdhui), NULL),
    (2470602, 2400206, 2470502, 2470402, 2470004, 75.00, DATEADD(DAY, -500, @aujourdhui), DATEADD(DAY, -500, @aujourdhui));
INSERT INTO v2.CREANCE_TRANSITOIRE (CRTRA_ID_CRTRA, CRTRA_DATE_CREATION, CRTRA_DATE_INSERTION_RIG, CRTRA_NUM_PC, CRTRA_CIVILITE_CR, CRTRA_NOM_CR,
        CRTRA_LIGNE_ADRESSE_CR, CRTRA_ADMIS_CHIRO_ECHU, CRTRA_REJETE, CRTRA_ETAT_CREANCE, CRTRA_NOM_FICHIER, CRTRA_CREANCE_IS_CONTESTE) VALUES
    (2247001, DATEADD(DAY, -6, @aujourdhui), DATEADD(DAY, -6, @aujourdhui), ''2026RJ7401'', ''PM'', ''FOURNISSEUR ADMIS BANC'', ''1 quai du Banc'', 1240.00, NULL, ''1'', ''AMITEL'', 0),
    (2247002, DATEADD(DAY, -5, @aujourdhui), DATEADD(DAY, -5, @aujourdhui), ''2026RJ7401'', ''PM'', ''BAILLEUR CONTESTE BANC'', ''2 quai du Banc'', NULL, 325.00, ''2'', ''AMITEL'', 1);
',
    N'@aujourdhui datetime', @aujourdhui;

-- Le type de décision de l'ordonnance au Trésor (ORDOTPG_TYPE_DECISION, « OP2 » par défaut) tel que RIG_DEV le porte (lu le 10/12/2026 dans la
-- copie rigv3_rep_RIGDEV_v3_20261204_110028 : R_TYPEDECISI_NUM_REPERTOIRE NULL, R_TYPEDECISI_ACCEPTE NULL). Sans lui, frmOrdonnanceTresor
-- (:2003-2009) prend la série JGOP, que la base du banc n'a pas ; avec lui, RIG v2 n'attribue aucun numéro de répertoire à la décision.
-- Aucun écran ne liste les types de décision : rien ne change ailleurs.
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = ''OP2'')
    INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_ACCEPTE)
    VALUES (''OP2'', ''ordonnance président sans rédaction'', NULL, NULL);';
