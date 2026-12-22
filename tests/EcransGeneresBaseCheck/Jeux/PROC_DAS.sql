-- Jeu de LecteurDepotsActes et EcrivainDepotsActes (« Dépôts d'actes RCS », PROC_DAS), lot 5 du plan « RIG v3 100 %
-- fonctionnel » (plan-676a4b19). Identifiants 1 510 1xx (lot 5 : 1 500 000 a 1 599 999). Ce qui est retenu ou ecarte, et
-- pourquoi : PROC_DAS.attendu ; les gestes : PROC_DAS.gestes.
-- Les tables, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 26/11/2026). Celles qu'un jeu joue plus
-- tot cree aussi (ACTE_DEPOSE, ABREGE_PIECE : PROC_ACTREJ_CMD_WEB.sql ; DOSSIER_DEMANDE, AFFAIRE : PROC_CORDJRCS.sql) ou plus
-- tard (NON_INSCRIT : PROC_VNOTIF.sql) le sont ici a l'IDENTIQUE de leur CREATE, puis recoivent les colonnes de ce lot,
-- nullables (des lignes d'autres jeux n'en ont pas).
IF OBJECT_ID(N'v2.DOSSIER_DEMANDE') IS NULL
    CREATE TABLE v2.DOSSIER_DEMANDE (DSSDM_ID_DSSDM int NOT NULL PRIMARY KEY, DSSDM_ID_DMND int NOT NULL,
        DSSDM_CODE_SEQUENCEUR varchar(20) NOT NULL, DSSDM_VALEUR_SEQUENCEUR varchar(100) NULL);
IF OBJECT_ID(N'v2.AFFAIRE') IS NULL
    CREATE TABLE v2.AFFAIRE (AFFRE_ID_AFFRE int NOT NULL PRIMARY KEY, AFFRE_ID_UTLST_CREATION int NULL, AFFRE_ID_UTLST_EN_COURS int NULL,
        AFFRE_DATE_CREATION datetime NOT NULL, AFFRE_LIBELLE varchar(70) NULL);
IF OBJECT_ID(N'v2.NON_INSCRIT') IS NULL
    CREATE TABLE v2.NON_INSCRIT (NINSC_ID_NINSC int NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.NON_INSCRIT', 'NINSC_NUM_NON_INSCRIT') IS NULL ALTER TABLE v2.NON_INSCRIT ADD NINSC_NUM_NON_INSCRIT varchar(11) NULL;
IF COL_LENGTH('v2.NON_INSCRIT', 'NINSC_TYPE_RCS') IS NULL ALTER TABLE v2.NON_INSCRIT ADD NINSC_TYPE_RCS varchar(3) NULL;
IF COL_LENGTH('v2.NON_INSCRIT', 'NINSC_PM') IS NULL ALTER TABLE v2.NON_INSCRIT ADD NINSC_PM bit NULL;
IF COL_LENGTH('v2.NON_INSCRIT', 'NINSC_DENOMINATION') IS NULL ALTER TABLE v2.NON_INSCRIT ADD NINSC_DENOMINATION varchar(max) NULL;
IF COL_LENGTH('v2.NON_INSCRIT', 'NINSC_CIVILITE') IS NULL ALTER TABLE v2.NON_INSCRIT ADD NINSC_CIVILITE varchar(7) NULL;
IF COL_LENGTH('v2.NON_INSCRIT', 'NINSC_PATRONYME') IS NULL ALTER TABLE v2.NON_INSCRIT ADD NINSC_PATRONYME varchar(70) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_EN_COURS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_EN_COURS bit NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM_UTILISATEUR') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM_UTILISATEUR varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_AFFRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_AFFRE int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NUM_INDICATIF') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NUM_INDICATIF varchar(14) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_LES_NUMEROS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_LES_NUMEROS varchar(128) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_AUTRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_AUTRE int NULL;

-- Les compteurs (num.Compteur, NUM-001) s'ils manquent : RA1 (arrivee), RD1 et RD2 (depot d'une PM, d'une PP), DMD (demandes).
-- RD2 porte la lettre D pour distinguer les deux series dans les messages.
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RA1'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES (''RA1'', 2026, ''AC'', 4, 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RD1'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES (''RD1'', 2026, ''AC'', 4, 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RD2'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''RD2'', 2026, ''ALC'', 4, ''D'', 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''DMD'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''DMD'', 2026, ''LAQC'', 2, ''D'', 5, 1);';

-- Les references : MOD15 (un evenement RCS), NACO (non-approbation des comptes : porte un exercice, ETP_DEPOT.cs:489) ; la piece PV15.
EXEC sp_executesql N'
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie, LibelleEdition, CodeInpi)
SELECT v.c, NULL, ''1'', ''1'' FROM (VALUES (''MOD15''), (''NACO'')) AS v(c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = v.c);
IF NOT EXISTS (SELECT 1 FROM rcs.TypeActe WHERE Code = ''PV15'')
    INSERT INTO rcs.TypeActe (Code, LibelleDeveloppe) VALUES (''PV15'', ''Procès-verbal du banc'');';

-- Le dossier RCS d'une personne physique (A1 : depot D / RD2, ETP_DEPOT.cs:541-545), son entreprise (meme identifiant) ; le
-- non-inscrit d'une personne morale (B1 : depot A / RD1, :531-540).
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('M.')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1510101, 'Physique');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, Patronyme, Prenom) VALUES
    (1510101, 1510101, NULL, 'M.', N'DAS ALPHA Jean', N'DAS ALPHA', N'Jean');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (1510101, 1510101, 'A1', '1990A15101', NULL, '19900101', 'C', 0, '19900101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
EXEC sp_executesql N'
INSERT INTO v2.NON_INSCRIT (NINSC_ID_NINSC, NINSC_NUM_NON_INSCRIT, NINSC_TYPE_RCS, NINSC_PM, NINSC_DENOMINATION, NINSC_CIVILITE) VALUES
    (1510111, ''NI15111'', ''B1'', 1, ''DAS NI BETA SAS'', '''');';

-- Les saisies : une validee avec son action, son depot, son evenement et son acte ; un refus sur le non-inscrit ; une
-- interrompue sans rien ; ecartees : supprimee (X), terminee (T), et une demande DASNI (autre processus).
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdDepot, NumeroArrivee, DateArrivee, CodeProcessus, EtatAction) VALUES
    (1510131, 1510101, 1510141, '1990000131', '19900301', 'DAS', '2');
SET IDENTITY_INSERT rcs.Action OFF;
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.Depot ON;
INSERT INTO rcs.Depot (Id, NumeroDepot, DateDepot, CategorieDepot) VALUES (1510141, ''1990D15141'', ''19900301'', ''D'');
SET IDENTITY_INSERT rcs.Depot OFF;
SET IDENTITY_INSERT rcs.EvenementRegistre ON;
INSERT INTO rcs.EvenementRegistre (Id, IdAction, Ordre, TypeEvenement, EstObjetDepot) VALUES (1510151, 1510131, 1, ''MOD15'', 1);
SET IDENTITY_INSERT rcs.EvenementRegistre OFF;
SET IDENTITY_INSERT rcs.ActeDepose ON;
INSERT INTO rcs.ActeDepose (Id, IdDepot, TypeActe, Ordre, DateActe) VALUES (1510161, 1510141, ''PV15'', 1, ''19900215'');
SET IDENTITY_INSERT rcs.ActeDepose OFF;
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_NOM, DMND_NUM_INDICATIF,
    DMND_ID_DSRCS, DMND_ID_AUTRE, DMND_ID_ACTRC) VALUES
    (1510121, ''D1515100121'', ''V'', ''DAS'', 0, ''M. DAS ALPHA Jean'', ''1990A15101'', 1510101, NULL, 1510131),
    (1510122, ''D1515100122'', ''O'', ''DAS'', 0, ''DAS NI BETA SAS'', ''NI15111'', NULL, 1510111, NULL),
    (1510123, ''D1515100123'', ''I'', ''DAS'', 0, NULL, NULL, NULL, NULL, NULL),
    (1510124, ''D1515100124'', ''X'', ''DAS'', 0, ''DAS SUPPRIMEE'', ''1990A15101'', 1510101, NULL, NULL),
    (1510125, ''D1515100125'', ''T'', ''DAS'', 0, ''DAS TERMINEE'', ''1990A15101'', 1510101, NULL, NULL),
    (1510126, ''D1515100126'', ''V'', ''DASNI'', 0, ''DAS AUTRE PROCESSUS'', ''NI15111'', NULL, 1510111, NULL);';

-- ============================================================ LE DEPOT D'ACTES COMPLET (lot 6 du plan-0b5d53ce, 03/12/2026)
-- EcrivainDepotsActes.cs : plusieurs evenements et actes, facture (FacturationV2), editions (EditionsRcsV2), annonce BODACC (BodaccV2),
-- exercice, refus et reclamation. Identifiants 1 516 xxx. Valeurs de RIG_DEV (SQL-DEV\DEV, lues le 03/12/2026). Les tables que PROC_DCA.sql
-- ou PROC_DCA_RELANCE.sql (joues APRES ce jeu) creent sont creees ici, si elles manquent, a l'IDENTIQUE de leur CREATE ; les colonnes de ce
-- lot sont ajoutees nullables. Les gestes se jouent apres TOUS les jeux : le compteur FACV3, les periodes tarifaires, l'article 801 et les
-- parametres LOT2_ENVOI_FORMA_RCS, DCA_FACTURE_DCA et LOT1_KBISXML_1_PDF de PROC_DCA.sql et PROC_GCONV.sql y sont.
IF OBJECT_ID(N'v2.TYPE_BODACC') IS NULL
    CREATE TABLE v2.TYPE_BODACC (R_TYPEBODACC_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEBODACC_BORDEREAU varchar(3) NULL);
IF COL_LENGTH('v2.TYPE_BODACC', 'R_TYPEBODACC_TARIF_EN_COURS') IS NULL ALTER TABLE v2.TYPE_BODACC ADD R_TYPEBODACC_TARIF_EN_COURS varchar(1) NULL;
IF COL_LENGTH('v2.TYPE_BODACC', 'R_TYPEBODACC_TARIF_PRECEDENTE') IS NULL ALTER TABLE v2.TYPE_BODACC ADD R_TYPEBODACC_TARIF_PRECEDENTE varchar(1) NULL;
IF OBJECT_ID(N'v2.CODE_TARIF_BODACC') IS NULL
    CREATE TABLE v2.CODE_TARIF_BODACC (R_CODETARIFB_VALEUR varchar(1) NOT NULL PRIMARY KEY, R_CODETARIFB_LIBELLE_ECRAN varchar(70) NULL,
        R_CODETARIFB_MONTANT money NULL);
IF COL_LENGTH('v2.CODE_TARIF_BODACC', 'R_CODETARIFB_MONNAIE') IS NULL ALTER TABLE v2.CODE_TARIF_BODACC ADD R_CODETARIFB_MONNAIE varchar(3) NULL;
-- Le detail de l'annonce (BODACC_RCS_XML, a l'identique de PROC_DCA.sql) et ce qu'une annonce de depot d'actes y ecrit en plus : la formalite,
-- le capital et sa monnaie (OPE_BODACC.cs:97-117).
IF OBJECT_ID(N'v2.BODACC_RCS_XML') IS NULL
    CREATE TABLE v2.BODACC_RCS_XML (BDCRCX_ID_BDCRCX int IDENTITY NOT NULL PRIMARY KEY, BDCRCX_ID_BDCRC int NOT NULL,
        BDCRCX_STATUT_RCS varchar(1) NULL, BDCRCX_DENOMINATION_USAGE varchar(200) NULL, BDCRCX_FORME_JURIDIQUE_UTI varchar(10) NULL,
        BDCRCX_VARIABLE bit NOT NULL DEFAULT (0), BDCRCX_SIGLE varchar(128) NULL, BDCRCX_ID_ADRBS_SP int NULL, BDCRCX_DESCRIPTIF varchar(max) NULL,
        BDCRCX_RADIATION bit NOT NULL DEFAULT (0), BDCRCX_OPPOSITIONS varchar(512) NULL, BDCRCX_BODACC_CATEGORIE varchar(5) NULL,
        BDCRCX_DATE_CLOTURE datetime NULL, BDCRCX_CODE_GREFFE varchar(4) NULL);
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_TYPE_FORMALITE') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_TYPE_FORMALITE varchar(3) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_MONTANT') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_MONTANT money NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_MONNAIE') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_MONNAIE varchar(3) NULL;
-- Le refus et la reclamation (ReclamationRefusV2.cs) : les tables a l'IDENTIQUE du CREATE de PROC_DCA.sql (lot 5 du plan-0b5d53ce), joue apres ;
-- les cases des motifs du depot d'actes (R_CODEMOTIF_DAS_RECL, R_CODEMOTIF_DAS_REF) ajoutees nullables.
IF OBJECT_ID(N'v2.EVENEMENT_ATTENDU') IS NULL
    CREATE TABLE v2.EVENEMENT_ATTENDU (EVNAT_ID_EVNAT int IDENTITY NOT NULL PRIMARY KEY, EVNAT_ID_DMND int NULL, EVNAT_TYPE_EVENEMENT varchar(10) NOT NULL,
        EVNAT_DATE_ATTENDUE datetime NULL, EVNAT_ETAT bit NOT NULL, EVNAT_DATE_TRANSMIS datetime NULL, EVNAT_FRAIS_RECLAMATION money NULL,
        EVNAT_FRAIS_REFUS money NULL);
IF OBJECT_ID(N'v2.EVENEMENT_ATTENDU_DETAIL') IS NULL
    CREATE TABLE v2.EVENEMENT_ATTENDU_DETAIL (EVATDT_ID_EVATDT int IDENTITY NOT NULL PRIMARY KEY, EVATDT_ID_EVNAT int NULL,
        EVATDT_DATE_TRAITEMENT datetime NULL, EVATDT_ETAT_DEMANDE varchar(1) NULL, EVATDT_DATE_RECEPTION datetime NULL, EVATDT_FRAIS_RECLAMATION money NULL);
IF OBJECT_ID(N'v2.MOTIF_EVENEMENT') IS NULL
    CREATE TABLE v2.MOTIF_EVENEMENT (MTFEV_ID_MTFEV int IDENTITY NOT NULL PRIMARY KEY, MTFEV_ID_EVNAT int NULL, MTFEV_CODE_MOTIF varchar(10) NOT NULL,
        MTFEV_NUM_ORDRE smallint NOT NULL, MTFEV_TEXTE_MOTIF varchar(max) NULL, MTFEV_ETAT_SURVENU bit NOT NULL, MTFEV_MONTANT_MANQUANT money NULL);
IF OBJECT_ID(N'v2.RECLAMATION_REFUS_A_FACTURER') IS NULL
    CREATE TABLE v2.RECLAMATION_REFUS_A_FACTURER (RRAFA_ID_RRAFA int IDENTITY NOT NULL PRIMARY KEY, RRAFA_DATE_CREATION datetime NOT NULL,
        RRAFA_ID_DSRCS int NULL, RRAFA_ID_DMND int NOT NULL, RRAFA_ID_EXRCC int NULL, RRAFA_CODE_PROSS varchar(40) NULL, RRAFA_CODE_ETAT varchar(1) NULL,
        RRAFA_NUMERO_FACTURE varchar(25) NULL, RRAFA_ID_NINSC int NULL, RRAFA_MODE_ENVOI varchar(4) NOT NULL);
IF OBJECT_ID(N'v2.CODE_MOTIF') IS NULL
    CREATE TABLE v2.CODE_MOTIF (R_CODEMOTIF_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_CODEMOTIF_LIBELLE_ECRAN varchar(70) NULL,
        R_CODEMOTIF_DEVELOPPE_EDIT varchar(max) NULL, R_CODEMOTIF_UTILISABLE_SAISIE bit NULL, R_CODEMOTIF_DCA_RECL bit NULL, R_CODEMOTIF_DCA_REF bit NULL);
IF COL_LENGTH('v2.CODE_MOTIF', 'R_CODEMOTIF_DAS_RECL') IS NULL ALTER TABLE v2.CODE_MOTIF ADD R_CODEMOTIF_DAS_RECL bit NULL;
IF COL_LENGTH('v2.CODE_MOTIF', 'R_CODEMOTIF_DAS_REF') IS NULL ALTER TABLE v2.CODE_MOTIF ADD R_CODEMOTIF_DAS_REF bit NULL;
-- La liste des codes de l'etape (OPE_EVENEMENT.FiltrerComboEvenement) et le depot gratuit d'office (_GestionDepotInpiGratuit).
-- Le type BODACC du code (ETP_DEPOT._GestionOperationExerciceBodacc, ETP_DEPOT.cs:750-754 : R_CODEEVENEM_BODACC_PM1, sinon A0107) : la
-- colonne, a la definition de PROC_DCA.sql (joue apres celui-ci).
-- Les colonnes des parametres d'edition que PROC_DCA.sql ajoute (meme definition).
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_LIBELLE_DOCUMENT') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_LIBELLE_DOCUMENT varchar(255) NULL;
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_IMPRESSION') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_IMPRESSION bit NOT NULL DEFAULT (1);
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_TYPE_PAPIER') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_TYPE_PAPIER varchar(16) NULL;
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_NATURE_EDITION') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_NATURE_EDITION varchar(32) NULL;

EXEC sp_executesql N'
-- Les codes : MOD15 (types A1 B1 C1 D1), MOD16, APAF (apport partiel : annonce BODACC), NACO et PEXE (exercice, B1 D1).
UPDATE rcs.TypeEvenementRegistre SET EstActif = 1, TypesRcs = ''A1;B1;C1;D1'', ActivitesCompatibles = ''DACT;MODIF''
WHERE Code = ''MOD15'';
UPDATE rcs.TypeEvenementRegistre SET EstActif = 1, TypesRcs = ''B1;D1'', ActivitesCompatibles = ''DACT''
WHERE Code = ''NACO'';
INSERT INTO rcs.TypeEvenementRegistre (Code, EstActif, TypesRcs, ActivitesCompatibles, LibelleEdition, CodeInpi)
SELECT v.c, 1, v.t, v.a, ''1'', ''1'' FROM (VALUES (''MOD16'', ''A1;B1;C1;D1'', ''DACT;MODIF''), (''APAF'', ''B1;B2;D1;D2'', ''DACT;MODIF''),
    (''PEXE'', ''B1;D1'', ''DACT;MODIF''), (''RIMPO'', ''B1'', ''DACT'')) AS v(c, t, a)
WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = v.c);
-- Lot 49 du plan-0b5d53ce : les types BODACC de RIG_DEV (copie de dev du 04/12/2026, CODE_EVENEMENT_RCS) -- APAF B0003 (tarif 3, 116 EUR),
-- RIMPO C0399 (tarif A, 100 EUR, « Dépôt du rapport relatif à l''impôt sur les bénéfices ») ; les autres codes du banc n''en ont pas (A0107).
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccMorale = CASE Code WHEN ''APAF'' THEN ''B0003'' ELSE ''C0399'' END
WHERE Code IN (''APAF'', ''RIMPO'');
INSERT INTO rcs.TypeActe (Code, LibelleDeveloppe, Synonyme, NomPiece)
SELECT v.p, v.l, ''1'', ''1'' FROM (VALUES (''STAT15'', ''Statuts mis à jour du banc''), (''RAAP15'', ''Rapport du commissaire aux apports du banc'')) AS v(p, l)
WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeActe WHERE Code = v.p);
-- Les motifs du banc (les cases de RIG_DEV : 9LIB a DAS_RECL et DAS_REF) : LIB15, texte libre de refus et de reclamation ; RFDAS15, un motif
-- de REFUS seulement (DAS_RECL a 0) -- PROC_DCA.sql pose 9LIB a ses valeurs.
INSERT INTO v2.CODE_MOTIF (R_CODEMOTIF_VALEUR, R_CODEMOTIF_LIBELLE_ECRAN, R_CODEMOTIF_DEVELOPPE_EDIT, R_CODEMOTIF_UTILISABLE_SAISIE, R_CODEMOTIF_DAS_RECL,
    R_CODEMOTIF_DAS_REF)
SELECT v.c, v.l, v.t, 1, v.rc, v.rf FROM (VALUES (''LIB15'', ''motif à saisie libre'', ''Veuillez'', 1, 1), (''RFDAS15'', ''Acte non conforme'', ''Acte non conforme (banc)'', 0, 1)) AS v(c, l, t, rc, rf)
WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_MOTIF WHERE R_CODEMOTIF_VALEUR = v.c);
-- Le type BODACC A0107 de RIG_DEV : tarif en cours 0 (0 EUR), precedent 4 (143 EUR) ; BODACC_DATE_APPLICATION_TARIF 01/01/2019.
INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS, R_TYPEBODACC_TARIF_PRECEDENTE) VALUES (''A0107'', ''0'', ''4'');
INSERT INTO v2.CODE_TARIF_BODACC (R_CODETARIFB_VALEUR, R_CODETARIFB_LIBELLE_ECRAN, R_CODETARIFB_MONTANT, R_CODETARIFB_MONNAIE) VALUES
    (''0'', ''Sans frais'', 0, ''EUR''), (''4'', ''Ancien tarif'', 143, ''EUR'');
IF NOT EXISTS (SELECT 1 FROM v2.TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = ''B0003'')
    INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS, R_TYPEBODACC_TARIF_PRECEDENTE) VALUES (''B0003'', ''3'', ''3'');
IF NOT EXISTS (SELECT 1 FROM v2.TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = ''C0399'')
    INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS, R_TYPEBODACC_TARIF_PRECEDENTE) VALUES (''C0399'', ''A'', ''A'');
IF NOT EXISTS (SELECT 1 FROM v2.CODE_TARIF_BODACC WHERE R_CODETARIFB_VALEUR = ''3'')
    INSERT INTO v2.CODE_TARIF_BODACC (R_CODETARIFB_VALEUR, R_CODETARIFB_LIBELLE_ECRAN, R_CODETARIFB_MONTANT, R_CODETARIFB_MONNAIE) VALUES (''3'', ''Modification'', 116.00, ''EUR'');
IF NOT EXISTS (SELECT 1 FROM v2.CODE_TARIF_BODACC WHERE R_CODETARIFB_VALEUR = ''A'')
    INSERT INTO v2.CODE_TARIF_BODACC (R_CODETARIFB_VALEUR, R_CODETARIFB_LIBELLE_ECRAN, R_CODETARIFB_MONTANT, R_CODETARIFB_MONNAIE) VALUES (''A'', ''Dépôt du rapport relatif à l''''impôt sur les bénéfices'', 100.00, ''EUR'');
-- Les articles du depot d''actes (24-/26-RCDAS, -52, -140, -RCDASRET, -1) ne sont PAS poses : tout article du banc entre dans les listes
-- d''Articles et de Tarifs (PROC_ARTICLE, PROC_TARIFS) et dans le prix de la borne (PROC_BORNE) ; la facture d''un depot les nomme « absents
-- des tarifs » et facture la lettre 801 (PROC_DCA.sql), avec la taxe INPI 822
-- que PROC_DASBEN.sql pose (lot 7, principal a 0 : blocs 5 et 8). Leurs montants ne sont compares a RIG v2 NULLE PART : ni ici, ni sur la copie de dev
-- (16 articles de tarif, aucun du depot d''actes : la journee du lot 6 y a facture l''article GRATUIT).
-- Les parametres d''edition du depot d''actes (RIG_DEV) : certificat, bordereau, lettre de refus, lettre de reclamation.
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_TYPE_GENERATION, PRMED_CODE_MAQUETTE,
    PRMED_CODE_PROCESSUS, PRMED_IMPRESSION, PRMED_RECTO_VERSO, PRMED_TYPE_PAPIER, PRMED_CODE_ENTITE_SOURCE, PRMED_NATURE_EDITION)
SELECT v.c, v.l, v.d, v.t, v.m, v.p, v.i, 0, v.pa, v.s, v.n
FROM (VALUES
    (''LOT2_CDAS_CERTIF_DEP'', ''Certificat de dépôt d''''actes'', ''Certificat de dépôt d''''actes'', ''FUSION_RIG'', ''LOT2_CDAS_CERTIF_DEP'', ''CDAS_LOT2'', 1, ''SECURISE'', ''DOSSIER_RCS'', NULL),
    (''LOT1_CDAS_2_IMP'', ''Bordereau de numérisation acte'', ''Bordereau de numérisation acte'', ''RIG_LOT_UN'', ''CDAS_2_IMP'', ''CDAS'', 1, NULL, NULL, NULL),
    (''LOT2_ARECLARET_24'', ''Notification refus - non conformité'', ''Notification refus - non conformité'', ''FUSION_RIG'', ''LOT2_ARECLARET_24'', ''ARECLARET'', 1, NULL, ''DOSSIER_RCS'', ''REFUS''),
    (''LOT2_RECLAM_RCS'', ''Lettre de réclam pour le RCS'', ''Lettre de réclam pour le RCS'', ''FUSION_RIG'', ''LOT2_RECLAM_RCS'', ''RECLAM'', 1, NULL, ''DOSSIER_RCS'', ''RECLAMATION'')
) AS v(c, l, d, t, m, p, i, pa, s, n)
WHERE NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = v.c);';

-- Les reglages de RIG_DEV : DAS_EDITION 1 (differe AMITEL, toque differe greffe), DAS_IMP_BNUM 1, DAS_GENERE_FACTURE_REFUS 1,
-- DAS_REFUS_LRAR et DAS_RECLAM_LRAR 0 (lettre simple), BODACC_DATE_APPLICATION_TARIF 01/01/2019.
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT c, 'Banc EcransGeneresBase lot 6 (plan-0b5d53ce)', v FROM (VALUES ('DAS_EDITION', '1'), ('DAS_IMP_BNUM', '1'), ('DAS_GENERE_FACTURE_REFUS', '1'),
    ('DAS_REFUS_LRAR', '0'), ('DAS_RECLAM_LRAR', '0'), ('BODACC_DATE_APPLICATION_TARIF', '01/01/2019')) AS r (c, v)
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.c);

-- GAMMA (1510102) : une SAS B1 avec SIREN et adresse, son exercice NON depose clos le 31/12/2025 (1516201) ; le client en compte DAS6CLI
-- (1516601), son adresse (1516502), a qui facturer et expedier ; le client divers DAS6DIV (1516602), pour une demande de l'INPI.
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, TypeSpecial, ValeurSpecial) VALUES
    (1516501, '15', NULL, NULL, 'rue Gamma', '38000', 'GRENOBLE', 'FRA', NULL, NULL),
    (1516502, '16', NULL, NULL, 'avenue du Banc', '38000', 'GRENOBLE', 'FRA', NULL, NULL);
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1510102, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, IdAdresse) VALUES
    (1510102, 1510102, '515102000', NULL, N'DAS GAMMA SAS', 1516501);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (1510102, 1510102, 'B1', '2001B15102', '515102000', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, Statut, ModePaiement, AssujettiTva, ReleveFacture, EstComptePc, EstCompteWeb) VALUES
    (1516601, 'DAS6CLI', '411DAS6', 'CABINET DU BANC LOT6', NULL, 'C', 'PM', 'A', 'CH', 1, 1, 0, 0),
    (1516602, 'DAS6DIV', '41100100', 'CLIENT DIVERS DU BANC LOT6', NULL, 'D', 'PM', 'A', 'CH', 1, 0, 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
SET IDENTITY_INSERT rec.ClientAdresse ON;
INSERT INTO rec.ClientAdresse (Id, IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, TypeAdresse, Pays, IdAdresse) VALUES
    (1516701, 1516601, '16 avenue du Banc', NULL, '38000', 'GRENOBLE', 1, 'P', 'FRA', 1516502),
    (1516702, 1516602, '16 avenue du Banc', NULL, '38000', 'GRENOBLE', 1, 'P', 'FRA', 1516502);
SET IDENTITY_INSERT rec.ClientAdresse OFF;
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.Exercice ON;
INSERT INTO rcs.Exercice (Id, DateCloture, IdDossier, EstDepose, EstNonApprouve, TypeExercice, Ordre, EtatDca)
VALUES (1516201, ''20251231'', 1510102, 0, 0, ''2'', 1, ''00'');
SET IDENTITY_INSERT rcs.Exercice OFF;';

-- ============================================================ LA DEMANDE REPRISE (lot 6 du plan-0b5d53ce, reprise du 03/12/2026)
-- « Dépôt › N° de la demande reprise » (PROC_DAS._ChargerDonnees, PROC_DAS.cs:458-496) : un flux DEMAT_DAS (la table a l'IDENTIQUE du CREATE
-- de PROC_GINPI.sql et de PROC_DASBEN.sql, ses colonnes aux types de RIG_DEV, comme PROC_DASBEN.sql) et des demandes en reclamation. Sur
-- GAMMA (1510102) : 1517101 qualifiee venue de l'INPI (J0001, comme les 31 de RIG_DEV), sans affaire ; 1517102 qualifiee venue d'Infogreffe
-- (EDI hors INPI) ; 1517103 et 1517104 en reclamation (N), leur action sans depot et leur evenement attendu RINFO (detail N, motif LIB15
-- non survenu, sans date de reception). Les parametres d'edition _DEMAT et _23 et les reglages DAS_DEMAT_* de RIG_DEV (lus le 03/12/2026).
IF OBJECT_ID(N'v2.DEMAT_DAS') IS NULL
    CREATE TABLE v2.DEMAT_DAS (DMTDAS_ID_DMTDAS int NOT NULL PRIMARY KEY, DMTDAS_ID_DMND int NULL, DMTDAS_NUMERO_NATIONAL_INPI varchar(50) NULL);
IF COL_LENGTH('v2.DEMAT_DAS', 'DMTDAS_DATE_CREATION') IS NULL ALTER TABLE v2.DEMAT_DAS ADD DMTDAS_DATE_CREATION datetime NULL;
IF COL_LENGTH('v2.DEMAT_DAS', 'DMTDAS_ETAT_TRAITEMENT') IS NULL ALTER TABLE v2.DEMAT_DAS ADD DMTDAS_ETAT_TRAITEMENT varchar(2) NULL;
IF COL_LENGTH('v2.DEMAT_DAS', 'DMTDAS_CODE_EMETTEUR') IS NULL ALTER TABLE v2.DEMAT_DAS ADD DMTDAS_CODE_EMETTEUR varchar(20) NULL;

SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdDepot, NumeroArrivee, DateArrivee, CodeProcessus, EtatAction) VALUES
    (1517303, 1510102, NULL, '1991017303', '19910301', 'DAS', '1'),
    (1517304, 1510102, NULL, '1991017304', '19910302', 'DAS', '1');
SET IDENTITY_INSERT rcs.Action OFF;
EXEC sp_executesql N'
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_NOM, DMND_NUM_INDICATIF,
    DMND_ID_DSRCS, DMND_ID_AUTRE, DMND_ID_ACTRC) VALUES
    (1517101, ''D1517101001'', ''Q'', ''DAS'', 1, ''DAS GAMMA SAS'', ''2001B15102'', 1510102, NULL, NULL),
    (1517102, ''D1517101002'', ''Q'', ''DAS'', 1, ''DAS GAMMA SAS'', ''2001B15102'', 1510102, NULL, NULL),
    (1517103, ''D1517101003'', ''N'', ''DAS'', 0, ''DAS GAMMA SAS'', ''2001B15102'', 1510102, NULL, 1517303),
    (1517104, ''D1517101004'', ''N'', ''DAS'', 0, ''DAS GAMMA SAS'', ''2001B15102'', 1510102, NULL, 1517304);
INSERT INTO v2.DEMAT_DAS (DMTDAS_ID_DMTDAS, DMTDAS_ID_DMND, DMTDAS_NUMERO_NATIONAL_INPI, DMTDAS_DATE_CREATION, DMTDAS_ETAT_TRAITEMENT, DMTDAS_CODE_EMETTEUR) VALUES
    (1517201, 1517101, ''J17DAS0001'', ''20251218'', ''1'', ''J0001''),
    (1517202, 1517102, NULL, ''20251219'', ''1'', ''INFOGREFFE_FORMALITE'');
DECLARE @e int;
INSERT INTO v2.EVENEMENT_ATTENDU (EVNAT_ID_DMND, EVNAT_TYPE_EVENEMENT, EVNAT_ETAT, EVNAT_DATE_TRANSMIS, EVNAT_FRAIS_RECLAMATION) VALUES (1517103, ''RINFO'', 1, ''19910301'', 0);
SET @e = SCOPE_IDENTITY();
INSERT INTO v2.EVENEMENT_ATTENDU_DETAIL (EVATDT_ID_EVNAT, EVATDT_DATE_TRAITEMENT, EVATDT_ETAT_DEMANDE, EVATDT_FRAIS_RECLAMATION) VALUES (@e, ''19910301'', ''N'', 0);
INSERT INTO v2.MOTIF_EVENEMENT (MTFEV_ID_EVNAT, MTFEV_CODE_MOTIF, MTFEV_NUM_ORDRE, MTFEV_TEXTE_MOTIF, MTFEV_ETAT_SURVENU) VALUES (@e, ''LIB15'', 1, ''Veuillez (banc 1517103)'', 0);
INSERT INTO v2.EVENEMENT_ATTENDU (EVNAT_ID_DMND, EVNAT_TYPE_EVENEMENT, EVNAT_ETAT, EVNAT_DATE_TRANSMIS, EVNAT_FRAIS_RECLAMATION) VALUES (1517104, ''RINFO'', 1, ''19910302'', 0);
SET @e = SCOPE_IDENTITY();
INSERT INTO v2.EVENEMENT_ATTENDU_DETAIL (EVATDT_ID_EVNAT, EVATDT_DATE_TRAITEMENT, EVATDT_ETAT_DEMANDE, EVATDT_FRAIS_RECLAMATION) VALUES (@e, ''19910302'', ''N'', 0);
INSERT INTO v2.MOTIF_EVENEMENT (MTFEV_ID_EVNAT, MTFEV_CODE_MOTIF, MTFEV_NUM_ORDRE, MTFEV_TEXTE_MOTIF, MTFEV_ETAT_SURVENU) VALUES (@e, ''LIB15'', 1, ''Veuillez (banc 1517104)'', 0);
-- Lot 49 : la ligne « a facturer » que RIG v2 pose a chaque reclamation (AddReclamationRefus, ETP_DEPOT.cs:56-71 : lettre simple, non
-- facturee), pour les deux demandes reclamees ; leur reponse (bloc 18) et leur refus (bloc 21) la facturent (PROC_DAS.cs:927, :988-991).
INSERT INTO v2.RECLAMATION_REFUS_A_FACTURER (RRAFA_DATE_CREATION, RRAFA_ID_DSRCS, RRAFA_ID_DMND, RRAFA_CODE_PROSS, RRAFA_CODE_ETAT, RRAFA_MODE_ENVOI)
VALUES (''19910301'', 1510102, 1517103, ''DAS'', ''N'', ''LS''), (''19910302'', 1510102, 1517104, ''DAS'', ''N'', ''LS'');
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_TYPE_GENERATION, PRMED_CODE_MAQUETTE,
    PRMED_CODE_PROCESSUS, PRMED_IMPRESSION, PRMED_RECTO_VERSO, PRMED_TYPE_PAPIER, PRMED_CODE_ENTITE_SOURCE, PRMED_NATURE_EDITION)
SELECT v.c, v.l, v.d, v.t, v.m, v.p, v.i, 0, NULL, v.s, v.n
FROM (VALUES
    (''LOT2_ENVOI_FORMA_RCS_DEMAT'', ''lettre d''''envoi formalité RCS'', ''lettre d''''envoi formalité RCS'', ''FUSION_RIG'', ''LOT2_ENVOI_FORMA_RCS'', ''EFORMA_LOT2'', 0, ''DOSSIER_RCS'', NULL),
    (''DCA_FACTURE_DCA_DEMAT'', ''Facture pour impression en mode LOT2 du DCA'', ''Facture'', ''RIG_LOT_UN'', ''FACT_3_IMP'', ''FACT'', 0, NULL, NULL),
    (''LOT2_ARECLARET_23'', ''Notification refus - non régularisé'', ''Notification refus - non régular'', ''FUSION_RIG'', ''LOT2_ARECLARET_23'', ''ARECLARET_LOT2'', 1, ''DOSSIER_RCS'', ''REFUS''),
    (''LOT2_ARECLARET_24_DEMAT'', ''Notification refus - non conformité'', ''Notification refus - non conform'', ''FUSION_RIG'', ''LOT2_ARECLARET_24'', ''ARECLARET_LOT2'', 1, ''DOSSIER_RCS'', ''REFUS'')
) AS v(c, l, d, t, m, p, i, s, n)
WHERE NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = v.c);';
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT c, 'Banc EcransGeneresBase lot 6 (plan-0b5d53ce)', v FROM (VALUES ('DAS_DEMAT_EDITER_COURRIER_VALIDATION', '1'),
    ('DAS_DEMAT_EDITER_COURRIER_RECLAMATION', '1'), ('DAS_COURRIER_REFUS_DIFFERE', '0')) AS r (c, v)
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.c);

-- L'ENVOI EN RECOMMANDE d'un refus ou d'une reclamation (DAS_REFUS_LRAR, DAS_RECLAM_LRAR a 1, poses par les blocs de PROC_DAS.gestes,
-- « reglage: ») : la table des lettres recommandees, au texte de PROC_DCA.sql du lot 5 (colonnes de RIG v2, sans cles etrangeres ; ce jeu
-- passe avant le sien), la table LRAR_INFOS au texte de PROC_BORDLR.sql, et le compteur LRARN de RIG_DEV (NUMERO_METIER lu le 03/12/2026 :
-- annee 2000, structure LC, lettre 2C, chrono sur 10, prochain 347399335). Le parametre d'edition JLRAR est celui de PROC_SURVIP.sql (la
-- liste de RIG_DEV : NUMLRAR="", maquette 3801_JLRAR, processus EDIT_LRAR, papier LRAR) : tous les .sql passent avant les .gestes.
IF OBJECT_ID('v2.LETTRE_RECOMMANDEE') IS NULL
    CREATE TABLE v2.LETTRE_RECOMMANDEE (
        LTREC_ID_ADRBS int NULL, LTREC_ID_DSRCS int NULL, LTREC_ID_NINSC int NULL, LTREC_ID_CLLCT int NULL, LTREC_NUM_RECOMMANDE varchar(18) NULL,
        LTREC_DATE datetime NULL, LTREC_CIVILITE varchar(7) NULL, LTREC_NOM varchar(70) NULL, LTREC_PRENOM varchar(35) NULL,
        LTREC_DENOMINATION varchar(70) NULL, LTREC_COMPLEMENT_NOM varchar(70) NULL, LTREC_REFERENCES_1 varchar(15) NULL,
        LTREC_REFERENCES_2 varchar(15) NULL, LTREC_REFERENCES_3 varchar(15) NULL, LTREC_AVEC_ACCUSE_RECEPTION bit NOT NULL DEFAULT (0),
        LTREC_TAUX_RECOMMANDATION varchar(2) NULL, LTREC_LETTRE bit NOT NULL DEFAULT (0), LTREC_CONTRE_REMBOURSEMENT money NULL,
        LTREC_ID_LTREC int IDENTITY(0, 1) NOT NULL PRIMARY KEY, LTREC_ID_ACTRC int NULL, LTREC_ID_BLRAR int NULL, LTREC_ID_PRMLI varchar(20) NULL,
        LTREC_DATE_RECEPTION datetime NULL, LTREC_ID_DMND int NULL, LTREC_ID_DMNED int NULL);
IF OBJECT_ID(N'v2.LRAR_INFOS') IS NULL
    CREATE TABLE v2.LRAR_INFOS (LRARI_NUM_LRAR varchar(13) NOT NULL PRIMARY KEY, LRARI_DATE_RECEPTION datetime NULL,
        LRARI_TYPE varchar(15) NOT NULL, LRARI_TYPE_DATE varchar(20) NULL, LRARI_NUM_LRAR_RENVOYE varchar(13) NULL);
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NUM_LRAR') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NUM_LRAR varchar(13) NULL;
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''LRARN'' AND Annee = 2000)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''LRARN'', 2000, ''LC'', 4, ''2C'', 10, 347399335);';
