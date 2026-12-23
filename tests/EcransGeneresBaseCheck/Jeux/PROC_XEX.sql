-- Jeu de LecteurKbisInterne / EcrivainKbisInterne (« Édition interne d'un Kbis », PROC_XEX), lot 13 du plan-676a4b19. Identifiants
-- 23006xx, numeros de gestion « 2013B6xxxx ». Ce qui est retenu ou ecarte, et pourquoi : PROC_XEX.attendu, .recherches et .gestes.
-- Les dossiers : rcs.Identite et rcs.Dossier (meme identifiant, la definition de PROC_ACTREJ.sql) ; la demande XEX : v2.DEMANDE du
-- banc, completee des colonnes que la V2 y ecrit (types de RIG_DEV, lus le 27/11/2026). Dates de mise a jour anciennes : aucun dossier
-- n'entre dans la liste du jour de « Dossier RCS » (PROC_VDOSSIER).
IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NUM_INDICATIF') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NUM_INDICATIF varchar(14) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_EN_COURS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_EN_COURS bit NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM_UTILISATEUR') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM_UTILISATEUR varchar(255) NULL;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (2300601, 'Morale'), (2300602, 'Morale'), (2300603, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (2300601, 2300601, '523006010', NULL, N'KBIS INTERNE ALPHA SARL'), (2300602, 2300602, '523006020', NULL, N'KBIS INTERNE BETA SAS'),
    (2300603, 2300603, '523006030', NULL, N'KBIS INTERNE Gamma');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise, DateRadiation) VALUES
    -- un dossier qui a deja un Kbis interne (la liste a l'ouverture)
    (2300601, 2300601, 'B1', '2013B60001', '523006010', '20130101', 'C', 0, '20130101', '1', 0, 0, 0, 0, 0, NULL),
    -- ECARTE de la liste a l'ouverture : aucun Kbis interne -- jumeau retenu 2300601 ; retrouve par son numero ; radie, admis par la
    -- V2 (MetierTestEntiteRadiee = false)
    (2300602, 2300602, 'B1', '2013B60002', '523006020', '20130101', 'C', 0, '20130101', '1', 0, 0, 0, 0, 0, '20200630'),
    -- ECARTE de la liste a l'ouverture, comme 2300602 ; le dossier d'une personne physique (INSCRIT_PP, sans INSCRIT_PM)
    (2300603, 2300603, 'A1', '2013A60003', '523006030', '20130101', 'C', 0, '20130101', '1', 0, 0, 0, 0, 0, NULL);
SET IDENTITY_INSERT rcs.Dossier OFF;
EXEC sp_executesql N'
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_ID_DSRCS, DMND_DATE_CREATION,
    DMND_DATE_VALIDATION, DMND_NOM, DMND_NUM_INDICATIF) VALUES
    (2300611, ''L13X0001'', ''V'', ''XEX'', 2300601, ''20250115 10:00'', ''20250115 10:01'', ''KBIS INTERNE ALPHA SARL'', ''2013B60001''),
    -- ECARTE du compte : une demande d''un autre processus sur le dossier -- jumeau retenu 2300611 (XEX)
    (2300612, ''L13X0002'', ''V'', ''XEXX'', 2300602, ''20250116'', ''20250116'', ''KBIS INTERNE BETA SAS'', ''2013B60002'');';
-- L'EXTRAIT KBIS de 2300601 (LecteurKbisInterne, section « Extrait Kbis » de la fiche ; l'ecran la dessine par Pont/ApercuKbisDossier.cs).
-- Les tables de RIG v2 que l'extrait lit, aux types de RIG_DEV (lus le 27/11/2026), creees ou completees si un autre jeu ne l'a pas fait ;
-- les lignes passent par sp_executesql (colonnes ajoutees dans ce meme lot). 2300602 n'a rien : sa designation, le reste vide (jumeau).
-- L'inscrit personne physique : la definition de PROC_IMMATPP.sql, qui joue avant celui-ci ou apres.
IF OBJECT_ID(N'v2.ETABLISSEMENT') IS NULL
    CREATE TABLE v2.ETABLISSEMENT (ETBLS_ID_ETBLS int NOT NULL PRIMARY KEY, ETBLS_ID_ADRBS int NULL, ETBLS_ID_DSRCS int NULL,
        ETBLS_TYPE_ADRESSE varchar(10) NULL);
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_SUPPRIME') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_SUPPRIME bit NOT NULL DEFAULT (0);
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_CODE_GREFFE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_CODE_GREFFE varchar(4) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_DATE_DEBUT') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_DATE_DEBUT datetime NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_ORIGINE_FONDS') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_ORIGINE_FONDS varchar(5) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_MODE_EXPLOITATION') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_MODE_EXPLOITATION varchar(5) NULL;
IF OBJECT_ID(N'v2.ORIGINE_FONDS') IS NULL
    CREATE TABLE v2.ORIGINE_FONDS (R_ORIGINEFON_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_ORIGINEFON_LIBELLE_ECRAN varchar(35) NULL);
IF OBJECT_ID(N'v2.MODE_EXPLOITATION') IS NULL
    CREATE TABLE v2.MODE_EXPLOITATION (R_MODEEXPLOI_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_MODEEXPLOI_LIBELLE_ECRAN varchar(35) NULL);
IF OBJECT_ID(N'v2.DIRIGEANT') IS NULL
    CREATE TABLE v2.DIRIGEANT (DRGNT_ID_DRGNT int NOT NULL PRIMARY KEY, DRGNT_ID_DSRCS int NULL, DRGNT_NUM_ORDRE int NOT NULL,
        DRGNT_SUPPRIME bit NOT NULL, DRGNT_FONCTION_DIRIGEANT varchar(5) NOT NULL);
IF COL_LENGTH('v2.DIRIGEANT', 'DRGNT_NUM_SIREN') IS NULL ALTER TABLE v2.DIRIGEANT ADD DRGNT_NUM_SIREN varchar(9) NULL;
IF COL_LENGTH('v2.DIRIGEANT', 'DRGNT_DATE_ENTREE') IS NULL ALTER TABLE v2.DIRIGEANT ADD DRGNT_DATE_ENTREE datetime NULL;
IF OBJECT_ID(N'v2.FONCTION_DIRIGEANT') IS NULL
    CREATE TABLE v2.FONCTION_DIRIGEANT (R_FONCTIONDI_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_FONCTIONDI_LIBELLE_ECRAN varchar(35) NULL,
        R_FONCTIONDI_REP_LEGAL bit NOT NULL);
IF OBJECT_ID(N'v2.ACTIVITE') IS NULL
    CREATE TABLE v2.ACTIVITE (ACTVT_ID_ACTVT int NULL, ACTVT_ID_DSRCS int NULL, ACTVT_ACTIVITE_DECLAREE varchar(max) NULL, ACTVT_CODE_NAF varchar(6) NULL,
        ACTVT_DATE_DEBUT datetime NULL, ACTVT_SUPPRIM_DATE_FIN datetime NULL);
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, BoitePostale, Cedex) VALUES
    (2300641, '12', NULL, 'RUE', 'DU BANC KBIS', '38000', 'GRENOBLE', 'FRA', NULL, NULL),
    (2300642, '1', NULL, 'RUE', 'DE L''ETABLISSEMENT SECONDAIRE', '38100', 'GRENOBLE', 'FRA', NULL, NULL);
SET IDENTITY_INSERT rcs.Adresse OFF;
EXEC sp_executesql N'
INSERT INTO ref.FormeJuridique (Code, Libelle) VALUES (''L13SARL'', N''Société à responsabilité limitée'');
INSERT INTO v2.ORIGINE_FONDS (R_ORIGINEFON_VALEUR, R_ORIGINEFON_LIBELLE_ECRAN) VALUES (''L13C'', N''Création'');
INSERT INTO v2.MODE_EXPLOITATION (R_MODEEXPLOI_VALEUR, R_MODEEXPLOI_LIBELLE_ECRAN) VALUES (''L13E'', N''Exploitation directe'');
INSERT INTO v2.FONCTION_DIRIGEANT (R_FONCTIONDI_VALEUR, R_FONCTIONDI_LIBELLE_ECRAN, R_FONCTIONDI_REP_LEGAL) VALUES
    (''L13P'', N''Président'', 1), (''L13G'', N''Gérant'', 1);
-- 2300603, personne physique ; 2300601 en a une aussi, que sa personne morale efface (jumeau)
INSERT INTO jeu.InscritPhysique (IdInscrit, IdDossier, Civilite, Patronyme, Prenoms, EstConjointCollaborateur, EstSousTutelle, EstSousCuratelle, EstConjointSalarie, EstForain) VALUES
    (2300623, 2300603, ''MME'', ''KBIS INTERNE'', ''Gamma'', 0, 0, 0, 0, 0), (2300624, 2300601, ''MR'', ''ANCIEN'', ''Exploitant'', 0, 0, 0, 0, 0);
INSERT INTO jeu.InscritMoral (IdInscrit, IdDossier, DenominationStatuts, FormeJuridique) VALUES
    (2300621, 2300601, ''KBIS INTERNE ALPHA SARL (statuts)'', ''L13SARL'');
-- le capital de la societe, montant en decimal exact
INSERT INTO jeu.Capital (IdInscrit, MonnaieCapital, MontantCapital, EstCapitalVariable, DateEffetCapital) VALUES
    (2300621, ''EUR'', 15000.50, 1, ''20140101'');
-- le siege (SPM, non supprime : 2300651) -- jumeaux ecartes 2300649 (SPM supprime) et 2300650 (secondaire), d''identifiant plus petit
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME, ETBLS_CODE_GREFFE,
    ETBLS_DATE_DEBUT, ETBLS_ORIGINE_FONDS, ETBLS_MODE_EXPLOITATION) VALUES
    (2300649, 2300642, 2300601, ''SPM'', 1, ''9999'', ''20000101'', NULL, NULL),
    (2300650, 2300642, 2300601, ''SEC'', 0, ''9999'', ''20000101'', NULL, NULL),
    (2300651, 2300641, 2300601, ''SPM'', 0, ''3801'', ''20130102'', ''L13C'', ''L13E'');
-- le premier dirigeant par numero d''ordre (2300662, ordre 1) -- jumeaux ecartes 2300660 (ordre 0, supprime) et 2300661 (ordre 2)
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT, DRGNT_NUM_SIREN, DRGNT_DATE_ENTREE) VALUES
    (2300660, 2300601, 0, 1, ''L13G'', NULL, ''20000101''), (2300661, 2300601, 2, 0, ''L13G'', NULL, ''20130101''),
    (2300662, 2300601, 1, 0, ''L13P'', ''123456789'', ''20130101'');
-- la premiere activite non supprimee (2300671) -- jumeau ecarte 2300670, supprimee
INSERT INTO v2.ACTIVITE (ACTVT_ID_ACTVT, ACTVT_ID_DSRCS, ACTVT_ACTIVITE_DECLAREE, ACTVT_CODE_NAF, ACTVT_DATE_DEBUT, ACTVT_SUPPRIM_DATE_FIN) VALUES
    (2300670, 2300601, ''Activite arretee'', ''0000Z'', ''20000101'', ''20120101''),
    (2300671, 2300601, N''Édition de logiciels'', ''5829C'', ''20130102'', NULL);';
-- L'extrait pose pour le service Kbis (lot 12 du plan-0b5d53ce, 04/12/2026) : le parametrage des editions du processus XEX, aux colonnes et
-- valeurs de RIG_DEV (PARAMETRE_LIGNE_EDITION lue le 04/12/2026 : une ligne, KBISXML_1_PDF a la validation).
IF OBJECT_ID(N'v2.PARAMETRE_LIGNE_EDITION') IS NULL
    CREATE TABLE v2.PARAMETRE_LIGNE_EDITION (PLGEDT_ID_PLGEDT int NOT NULL PRIMARY KEY, PLGEDT_CODE_PROC varchar(20) NULL, PLGEDT_CODE_MODELE_DOC varchar(50) NULL,
        PLGEDT_MODE_SELECTION varchar(20) NULL, PLGEDT_IMPRIMANTE varchar(50) NULL, PLGEDT_SIGNATURE varchar(50) NULL, PLGEDT_IMP_BAC varchar(20) NULL,
        PLGEDT_EMAIL_TYPE varchar(20) NULL, PLGEDT_NUM_ORDRE smallint NULL, PLGEDT_NB_EXEMPLAIRE smallint NULL, PLGEDT_DIFFERE bit NULL,
        PLGEDT_RECTO_VERSO bit NULL, PLGEDT_AFF_AVANT_IMP bit NULL, PLGEDT_IMPRIMER bit NULL, PLGEDT_NON_SUPPRESSIBLE bit NULL, PLGEDT_NON_MODIFIABLE bit NULL);
INSERT INTO v2.PARAMETRE_LIGNE_EDITION (PLGEDT_ID_PLGEDT, PLGEDT_CODE_PROC, PLGEDT_CODE_MODELE_DOC, PLGEDT_MODE_SELECTION, PLGEDT_IMPRIMANTE, PLGEDT_SIGNATURE,
    PLGEDT_IMP_BAC, PLGEDT_NUM_ORDRE, PLGEDT_NB_EXEMPLAIRE, PLGEDT_DIFFERE, PLGEDT_RECTO_VERSO, PLGEDT_AFF_AVANT_IMP, PLGEDT_IMPRIMER, PLGEDT_NON_SUPPRESSIBLE,
    PLGEDT_NON_MODIFIABLE)
SELECT 3, 'XEX', 'KBISXML_1_PDF', 'Validee', 'Proximité', 'sceau-et-signature', 'SB', 1, 1, 0, 1, 0, 1, 0, 0
WHERE NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_LIGNE_EDITION WHERE PLGEDT_CODE_PROC = 'XEX');
