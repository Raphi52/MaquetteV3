-- Jeu de LecteurDepotsEvenementPc et EcrivainDepotsEvenementPc (« Dépôts d'événement PC », PROC_DEP), lot 5 du plan « RIG v3
-- 100 % fonctionnel » (plan-676a4b19). Identifiants 1 510 3xx. Ce qui est retenu ou ecarte : PROC_DEP.attendu.
-- LES PC NE SONT PAS CREEES ICI : toute PC posee par un jeu entre dans les ecrans qui les lisent toutes (MPC, organes, liens,
-- debiteurs multiples...). Ce jeu depose sur des PC que d'autres jeux posent DEJA, joues avant ses gestes : CHM DELTA
-- (1400104, « 1990P14104 », hors forfait) et CHM BETA (1400102, au forfait) de PROC_CHM.sql, dont aucun geste ne vise ces
-- deux PC ; MPC ALPHA (1316101, « 2027P16101 ») de PROC_MPC.sql, tenue par la demande 27016000001 en cours (le refus du verrou).
-- Ses demandes ne tiennent aucune PC (une validee, une interrompue sans dossier, une en attente sur une prevention absente).
-- Les tables qu'un jeu joue plus tard cree aussi le sont ici a l'IDENTIQUE de leur CREATE (CODE_EVE_PRO : PROC_MJUD.sql ;
-- EVENEMENT_PROCEDURE : PROC_MESIN.sql ; DEPOT_PC : PROC_XXAFF.sql), puis recoivent les colonnes de ce lot, nullables, aux
-- types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 26/11/2026).
IF OBJECT_ID(N'v2.DEPOT_PC') IS NULL
    CREATE TABLE v2.DEPOT_PC (DPTPC_ID_DPTPC int NOT NULL PRIMARY KEY, DPTPC_ID_EVNPR int NOT NULL);
IF COL_LENGTH('v2.DEPOT_PC', 'DPTPC_NUM_DEPOT') IS NULL ALTER TABLE v2.DEPOT_PC ADD DPTPC_NUM_DEPOT varchar(15) NULL;
IF COL_LENGTH('v2.DEPOT_PC', 'DPTPC_DATE') IS NULL ALTER TABLE v2.DEPOT_PC ADD DPTPC_DATE datetime NULL;
IF COL_LENGTH('v2.DEPOT_PC', 'DPTPC_CATEGORIE_DEPOT') IS NULL ALTER TABLE v2.DEPOT_PC ADD DPTPC_CATEGORIE_DEPOT varchar(3) NULL;
IF COL_LENGTH('v2.DEPOT_PC', 'DPTPC_ETAT_INFO') IS NULL ALTER TABLE v2.DEPOT_PC ADD DPTPC_ETAT_INFO varchar(1) NULL;
IF COL_LENGTH('v2.DEPOT_PC', 'DPTPC_NUMERO_SOURCE') IS NULL ALTER TABLE v2.DEPOT_PC ADD DPTPC_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.DEPOT_PC', 'DPTPC_TOP_EXPERIAN') IS NULL ALTER TABLE v2.DEPOT_PC ADD DPTPC_TOP_EXPERIAN bit NULL;

-- Les references : D15SAI porte un depot PC de categorie S15 (serie JD15S) et une piece numerisee pour une PC ; D15SANS n'a pas
-- de depot PC (refuse : ULT_COMBO_CODE_EVE_PRO.cs:79) ; D15FUT et D15OLD, les evenements deja la sur CHM DELTA. La serie JD15S
-- (« LC », lettre DP15) n'a pas d'annee dans son numero : le depot porte la date du jour, le message reste le meme chaque annee.
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_CATEGORIE_DEPOT,
    R_CODEEVEPRO_AVEC_DEPOT_PC, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV, R_CODEEVEPRO_NATURE_DOC_GED, R_CODEEVEPRO_TYPE_DEPOSANT_GED) VALUES
    (''D15SAI'', ''Dépôt du banc avec dépôt PC'', ''1'', ''S15'', 1, 1, ''NAT15'', ''MANDATAIRE''),
    (''D15SANS'', ''Évènement du banc sans dépôt'', ''2'', NULL, 0, 0, NULL, NULL),
    (''D15FUT'', ''Évènement à venir du banc'', ''4'', NULL, 0, 0, NULL, NULL),
    (''D15OLD'', ''Évènement passé du banc'', ''2'', NULL, 0, 0, NULL, NULL);
INSERT INTO rcs.CategorieDepot (Code, TypeNumeroDepot) VALUES (''S15'', ''JD15S'');
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JD15S'', 2026, ''LC'', 4, ''DP15'', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''DMD'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''DMD'', 2026, ''LAQC'', 2, ''D'', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''ARRD'') INSERT INTO num.Compteur (Type, Annee, Jour, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''ARRD'', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), ''LAQC'', 2, ''A'', 5, 1);';

-- Les evenements deja la sur CHM DELTA, a des numeros d'ordre que la renumerotation de RIG v2 corrige (a venir d'abord, puis
-- par date : ProcedureCollective.cs:567-575) ; les saisies de depot (une validee sur CHM DELTA, une en attente sur une
-- prevention qu'aucun jeu ne pose, une interrompue sans dossier, une supprimee ecartee).
EXEC sp_executesql N'
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_PRCLL, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU,
    EVNPR_DELAI_EXPIRE, EVNPR_DATE_MAXI) VALUES
    (1510341, 1400104, 7, ''D15OLD'', ''20200110'', 1, 0, NULL),
    (1510342, 1400104, 5, ''D15FUT'', NULL, 0, 0, ''20261231'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, Nom, NumeroIndicatif) VALUES
    (1510321, ''D1515100321'', ''V'', ''DEPPC'', 0, ''CHM DELTA'', ''1990P14104''),
    (1510322, ''D1515100322'', ''W'', ''DEPPR'', 0, ''PRV DEP ALPHA'', ''2027V15301''),
    (1510323, ''D1515100323'', ''I'', ''DEPPC'', 0, NULL, NULL),
    (1510324, ''D1515100324'', ''X'', ''DEPPC'', 0, ''CHM DELTA'', ''1990P14104'');
INSERT INTO jeu.DemandeObjet (IdObjet, IdDemande, Nature, Valeur) VALUES
    (1510331, 1510321, ''Procedure'', ''1400104''), (1510332, 1510322, ''Prevention'', ''1510399''), (1510334, 1510324, ''Procedure'', ''1400104'');';

-- ============================================================ LOT 8 du plan-0b5d53ce (03/12/2026) : LA FACTURE, LE CERTIFICAT, L'EVENEMENT A VENIR
-- (DepotsPcV2.cs, EcritureFactures.TiersPayeurPcAsync). Colonnes aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lues le
-- 03/12/2026), nullables. CEP_ARTICLE a la definition de PROC_RETAUD.sql et PROC_TARIFS.sql, PAYEUR a celle de PROC_GESTTIERSPAYEURS.sql
-- (tous joues apres, qui ne les creent que s'ils les trouvent absentes) ; PARAMETRE_EDITION, DEMANDE_EDITION, ARTICLE et ses tarifs de
-- PROC_BORDLR.sql et PROC_DCA.sql (joues avant : 26-2 a 1,03, 801 a 1,05, 26-50, 26-141, TVA 20 %).
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_PYEUR') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_PYEUR int NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ENVOI_AU_COFFRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ENVOI_AU_COFFRE bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LIBELLE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LIBELLE_SOURCE varchar(max) NULL;
IF OBJECT_ID(N'v2.CEP_ARTICLE') IS NULL
    CREATE TABLE v2.CEP_ARTICLE (CEPAR_ID_CEPAR int NOT NULL PRIMARY KEY, CEPAR_CODE_EVE_PRO varchar(10) NULL, CEPAR_CODE_ARTICLE varchar(20) NULL,
        CEPAR_NUM_ORDRE smallint NULL);
IF COL_LENGTH('v2.CEP_ARTICLE', 'CEPAR_TYPE_EP') IS NULL ALTER TABLE v2.CEP_ARTICLE ADD CEPAR_TYPE_EP varchar(1) NULL;
IF COL_LENGTH('v2.CEP_ARTICLE', 'CEPAR_NOMBRE') IS NULL ALTER TABLE v2.CEP_ARTICLE ADD CEPAR_NOMBRE varchar(100) NULL;
IF COL_LENGTH('v2.CEP_ARTICLE', 'CEPAR_CONDITION') IS NULL ALTER TABLE v2.CEP_ARTICLE ADD CEPAR_CONDITION varchar(250) NULL;
IF OBJECT_ID(N'v2.PAYEUR') IS NULL
    CREATE TABLE v2.PAYEUR (PYEUR_ID_PYEUR int NOT NULL PRIMARY KEY, PYEUR_LIBELLE varchar(100) NULL, PYEUR_IS_PRINCIPAL bit NOT NULL);
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_ABREGE') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_ABREGE varchar(10) NOT NULL CONSTRAINT DF_L14_PYEUR_ABREGE DEFAULT ('');
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_LIGNE_ADRESSE') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_LIGNE_ADRESSE varchar(255) NULL;
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_SUITE_ADRESSE') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_SUITE_ADRESSE varchar(255) NULL;
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_CODE_POSTAL') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_CODE_POSTAL varchar(32) NULL;
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_LOCALITE_POSTALE') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_LOCALITE_POSTALE varchar(255) NULL;
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_EMAIL') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_EMAIL varchar(255) NULL;
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_ID_MNDPC') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_ID_MNDPC int NULL;
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_IS_ACTIF') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_IS_ACTIF bit NOT NULL CONSTRAINT DF_L14_PYEUR_ACTIF DEFAULT (1);
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_DATE_CREATION') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_DATE_CREATION datetime NOT NULL CONSTRAINT DF_L14_PYEUR_DATE DEFAULT ('20000101');
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_ID_CLIEN') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_ID_CLIEN int NULL;

-- Les codes du lot 8 : D15FAC porte un depot PC de categorie S5C (serie JD15C, certificat d'office), sans piece numerisee, et un
-- evenement A VENIR PC (D15FUT, delai maxi PC de 2 mois) ; ses articles « P » (le type d'une PC ; la ligne « I » est celle d'une
-- instance, ecartee) : 26-2 hors forfait, 801 un par juge commissaire (JCT + JCS de CHM ALPHA, PROC_CHM.sql), 26-50 pour une
-- personne physique (CHM ALPHA est une personne morale : ecarte), 26-141 au forfait (ecarte). D15IE : un article a condition « IE »
-- (une instance), que RIG v2 ne peut pas lire sur une PC. S15 (D15SAI) n'a pas de certificat d'office : sa piece numerisee l'impose.
-- Les parametres d'edition DEPOT_PC et LDEPPCM de RIG_DEV (maquette, processus, type de generation, lus le 03/12/2026).
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_CATEGORIE_DEPOT,
    R_CODEEVEPRO_AVEC_DEPOT_PC, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV, R_CODEEVEPRO_CODE_EVE_PRO_PC_FUTUR, R_CODEEVEPRO_MOIS_DATE_MAXI_PC) VALUES
    (''D15FAC'', ''Dépôt facturé du banc'', ''1'', ''S5C'', 1, 0, ''D15FUT'', 2),
    (''D15IE'', ''Dépôt à condition instance'', ''1'', ''S5C'', 1, 0, NULL, NULL);
UPDATE rcs.CategorieDepot SET AvecCertificatDepot = 0 WHERE Code = ''S15'';
INSERT INTO rcs.CategorieDepot (Code, TypeNumeroDepot, AvecCertificatDepot) VALUES (''S5C'', ''JD15C'', 1);
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JD15C'', 2026, ''LC'', 4, ''DC15'', 5, 1);
INSERT INTO v2.CEP_ARTICLE (CEPAR_ID_CEPAR, CEPAR_CODE_EVE_PRO, CEPAR_TYPE_EP, CEPAR_CODE_ARTICLE, CEPAR_NOMBRE, CEPAR_CONDITION, CEPAR_NUM_ORDRE) VALUES
    (1510351, ''D15FAC'', ''P'', ''26-2'', ''1'', ''+HF'', 1),
    (1510352, ''D15FAC'', ''P'', ''801'', ''JCT+JCS'', NULL, 2),
    (1510353, ''D15FAC'', ''P'', ''26-50'', ''1'', ''+PP'', 3),
    (1510354, ''D15FAC'', ''P'', ''26-141'', ''1'', ''-HF'', 4),
    (1510355, ''D15FAC'', ''I'', ''26-51'', ''1'', NULL, 1),
    (1510356, ''D15IE'', ''P'', ''801'', ''1'', ''+IE'', 1);
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_CODE_MAQUETTE, PRMED_CODE_PROCESSUS, PRMED_TYPE_GENERATION) VALUES
    (''DEPOT_PC'', ''certificat de dépôt PC'', ''3801_DEPOT_PC'', ''EDIT_DEPOT'', ''FUSION_RIG''),
    (''LDEPPCM'', ''Liste des depots'', ''3801_LDEPPCM'', NULL, ''FUSION_CRYSTAL'');';

-- ============================================================ LOT 8 (suite) : LE TEXTE DE L'EVENEMENT ET L'ANNONCE BODACC (DepotsPcV2.cs,
-- 03/12/2026). Colonnes aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lues le 03/12/2026), nullables ici. v2.BODACC,
-- TYPE_BODACC et CODE_TARIF_BODACC : la forme de PROC_DCA.sql (joue avant) ; CODE_EDI_BODACC_JUDICIAIRE, qu'aucun autre jeu ne cree.
-- D15FAC et D15FUT recoivent un developpe pour edition (le texte calcule) ; D15BOD, code a depot PC « avec BODACC », de type PB015
-- (masque a deux balises : DENOMTGI, rempli par INFO_GREFFE.NOM_TGI depuis le lot 37, et NOMJAL, sans publicite JAL), tarif 5 (16 EUR), famille et nature EDI de RIG_DEV
-- (AVIS_DPT, DPT_ETCREA) ; D15BSANS, « avec BODACC » sans type : refuse. Categorie S5B, serie JD15B (lettre DB15) a elle : pas de
-- certificat d'office, pas de piece, et les numeros DP15/DC15 des autres blocs restent les leurs.
IF COL_LENGTH('v2.BODACC', 'BDCCR_ID_EVNPR') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_ID_EVNPR int NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_TEXTE_BODACC') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_TEXTE_BODACC varchar(max) NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_DATE_ENVOI') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_DATE_ENVOI datetime NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_ETAT_XML') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_ETAT_XML varchar(2) NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_NUMERO_SOURCE') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_IDENTIFIANT_CLIENT') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_IDENTIFIANT_CLIENT varchar(50) NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_FLUX_XML') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_FLUX_XML varchar(max) NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_DATE_CREA_XML') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_DATE_CREA_XML datetime NULL;
IF COL_LENGTH('v2.TYPE_BODACC', 'R_TYPEBODACC_TEXTE_JUGEMENT') IS NULL ALTER TABLE v2.TYPE_BODACC ADD R_TYPEBODACC_TEXTE_JUGEMENT varchar(max) NULL;
IF COL_LENGTH('v2.TYPE_BODACC', 'R_TYPEBODACC_FAMILLE_JUGEMENT') IS NULL ALTER TABLE v2.TYPE_BODACC ADD R_TYPEBODACC_FAMILLE_JUGEMENT varchar(50) NULL;
IF COL_LENGTH('v2.TYPE_BODACC', 'R_TYPEBODACC_NATURE_JUGEMENT') IS NULL ALTER TABLE v2.TYPE_BODACC ADD R_TYPEBODACC_NATURE_JUGEMENT varchar(50) NULL;
IF COL_LENGTH('v2.CODE_TARIF_BODACC', 'R_CODETARIFB_MONNAIE') IS NULL ALTER TABLE v2.CODE_TARIF_BODACC ADD R_CODETARIFB_MONNAIE varchar(3) NULL;
IF OBJECT_ID(N'v2.CODE_EDI_BODACC_JUDICIAIRE') IS NULL
    CREATE TABLE v2.CODE_EDI_BODACC_JUDICIAIRE (CEBJU_CODE varchar(50) NOT NULL PRIMARY KEY, CEBJU_LIBELLE varchar(150) NOT NULL,
        CEBJU_TYPE varchar(50) NOT NULL, CEBJU_CODE_INFOGREFFE varchar(10) NOT NULL);
EXEC sp_executesql N'
UPDATE jeu.TypeEvenementV2 SET R_CODEEVEPRO_DEVELOPPE_EDIT = ''dépôt facturé du banc'' WHERE R_CODEEVEPRO_VALEUR = ''D15FAC'';
UPDATE jeu.TypeEvenementV2 SET R_CODEEVEPRO_DEVELOPPE_EDIT = ''examen du banc'' WHERE R_CODEEVEPRO_VALEUR = ''D15FUT'';
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_CATEGORIE_DEPOT,
    R_CODEEVEPRO_AVEC_DEPOT_PC, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV, R_CODEEVEPRO_DEVELOPPE_EDIT, R_CODEEVEPRO_AVEC_BODACC, R_CODEEVEPRO_TYPE_BODACC) VALUES
    (''D15BOD'', ''Dépôt du banc avec BODACC'', ''1'', ''S5B'', 1, 0, ''dépôt de l''''état du banc'', 1, ''PB015''),
    (''D15BSANS'', ''Dépôt BODACC sans type'', ''1'', ''S5B'', 1, 0, ''dépôt sans type'', 1, NULL);
INSERT INTO rcs.CategorieDepot (Code, TypeNumeroDepot, AvecCertificatDepot) VALUES (''S5B'', ''JD15B'', 0);
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JD15B'', 2026, ''LC'', 4, ''DB15'', 5, 1);
INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS, R_TYPEBODACC_TEXTE_JUGEMENT, R_TYPEBODACC_FAMILLE_JUGEMENT,
    R_TYPEBODACC_NATURE_JUGEMENT) VALUES
    (''PB015'', ''5'', ''L''''état du banc est déposé au greffe du tribunal <DENOMTGI>. Publicité au <NOMJAL>.'', ''AVIS_DPT'', ''DPT_ETCREA'');
IF NOT EXISTS (SELECT 1 FROM v2.CODE_TARIF_BODACC WHERE R_CODETARIFB_VALEUR = ''5'')
    INSERT INTO v2.CODE_TARIF_BODACC (R_CODETARIFB_VALEUR, R_CODETARIFB_LIBELLE_ECRAN, R_CODETARIFB_MONTANT, R_CODETARIFB_MONNAIE)
    VALUES (''5'', ''Annonce judiciaire'', 16.00, ''EUR'');
INSERT INTO v2.CODE_EDI_BODACC_JUDICIAIRE (CEBJU_CODE, CEBJU_LIBELLE, CEBJU_TYPE, CEBJU_CODE_INFOGREFFE) VALUES
    (''AVIS_DPT'', ''Avis de dépôt'', ''FAMILLE_JUGEMENT'', ''AVIS_DPT''),
    (''DPT_ETCREA'', ''Dépôt de l''''état des créances'', ''NATURE_JUGEMENT'', ''DPT_ETCREA'');';

-- ============================================================ LOT 8 (suite) : LA CATEGORIE DE DEPOT CHOISIE (OPE_DEPOT.cs:174-183, 03/12/2026).
-- D15NOCAT, code a depot PC SANS categorie (comme EXTGRF de RIG_DEV, depose en DIV) : l'agent choisit la categorie ; S5N, sa serie
-- JD15N (DN15), sans certificat d'office. Une serie a elle : les numeros des autres jeux ne bougent pas.
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_CATEGORIE_DEPOT,
    R_CODEEVEPRO_AVEC_DEPOT_PC, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV) VALUES (''D15NOCAT'', ''Dépôt sans catégorie du banc'', ''1'', NULL, 1, 0);
INSERT INTO rcs.CategorieDepot (Code, TypeNumeroDepot, AvecCertificatDepot) VALUES (''S5N'', ''JD15N'', 0);
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JD15N'', 2026, ''LC'', 4, ''DN15'', 5, 1);';

-- ============================================================ LOT 8 (suite) : LE TEXTE NARRATIF, LA MENTION D'OFFICE ET L'ENVOI BANQUE DE FRANCE
-- (MentionsOfficeV2.cs, 03/12/2026). Colonnes et tables aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lus le 03/12/2026),
-- nullables ici : PROC_FIBEN.sql, joue apres, insere dans EDI_BDF sans les colonnes de ce lot. Le tribunal du greffe
-- (RigGreffe.TypeEtNomTribunalMin = TYPE_GREFFE.NomTribunalMinuscule + ' ' + PARAM_EDITIONS.PRMED_DE_NOM_MIN) : INFO_GREFFE,
-- CODE_GREFFE, TYPE_GREFFE et PARAM_EDITIONS a la forme et aux valeurs de PROC_GESTBOD.sql (joue apres : ses insertions « si absent » n'y
-- changent rien), plus les deux colonnes du tribunal. Les codes a mention : D15MOF (type C, liquidation : tribunal, date, developpe,
-- liquidateur, cessation ; code BDF LJ1), D15MOFPA (une balise <DatePA> que la V3 ne saisit pas : le texte reste a completer). Leurs gestes :
-- la section 3f de Program.cs (une PC a dossier RCS et date d'ouverture, posee apres les jeux : aucune liste relue n'en change).
IF OBJECT_ID(N'v2.EDI_MOF') IS NULL
    CREATE TABLE v2.EDI_MOF (EDIMOF_ID_EDIMOF int NOT NULL PRIMARY KEY, EDIMOF_NUM_PC varchar(10) NOT NULL, EDIMOF_NUM_GESTION varchar(10) NOT NULL,
        EDIMOF_ID_EVEPRO int NOT NULL, EDIMOF_CODE_EVE_PRO varchar(10) NOT NULL, EDIMOF_DATE_EFFET datetime NOT NULL, EDIMOF_TYPE_MOF varchar(2) NOT NULL,
        EDIMOF_TEXTE_MOF varchar(5000) NOT NULL, EDIMOF_XML_GENERE bit NOT NULL, EDIMOF_DATE_JUGEMENT datetime NULL, EDIMOF_DUREE_MENTION varchar(4) NULL,
        EDIMOF_VERIF_MO bit NOT NULL, EDIMOF_VERIF_MO_INFOS varchar(100) NULL, EDIMOF_EP_SUPPRIME bit NOT NULL, EDIMOF_DATE_EXTRACTION datetime NULL,
        EDIMOF_ID_DMTNTF int NULL);
IF OBJECT_ID(N'v2.EDI_BDF') IS NULL
    CREATE TABLE v2.EDI_BDF (EDIBDF_ID_EDIBDF int NOT NULL PRIMARY KEY, EDIBDF_NUMFICHIER bigint NULL, EDIBDF_DATE_INSERTION_DANS_FICHIER datetime NULL,
        EDIBDF_CODE_ACTION varchar(1) NOT NULL);
IF COL_LENGTH('v2.EDI_BDF', 'EDIBDF_DATE_INSERTION_TABLE') IS NULL ALTER TABLE v2.EDI_BDF ADD EDIBDF_DATE_INSERTION_TABLE datetime NULL;
IF COL_LENGTH('v2.EDI_BDF', 'EDIBDF_NUM_GESTION') IS NULL ALTER TABLE v2.EDI_BDF ADD EDIBDF_NUM_GESTION varchar(10) NULL;
IF COL_LENGTH('v2.EDI_BDF', 'EDIBDF_TYPE_ENTITE') IS NULL ALTER TABLE v2.EDI_BDF ADD EDIBDF_TYPE_ENTITE varchar(1) NULL;
IF COL_LENGTH('v2.EDI_BDF', 'EDIBDF_NUM_SIREN') IS NULL ALTER TABLE v2.EDI_BDF ADD EDIBDF_NUM_SIREN varchar(9) NULL;
IF COL_LENGTH('v2.EDI_BDF', 'EDIBDF_CODE_JGT_BDF') IS NULL ALTER TABLE v2.EDI_BDF ADD EDIBDF_CODE_JGT_BDF varchar(3) NULL;
IF COL_LENGTH('v2.EDI_BDF', 'EDIBDF_DATE_EFFET_JGT') IS NULL ALTER TABLE v2.EDI_BDF ADD EDIBDF_DATE_EFFET_JGT datetime NULL;
IF COL_LENGTH('v2.EDI_BDF', 'EDIBDF_DATE_CESS_PAIEMENT') IS NULL ALTER TABLE v2.EDI_BDF ADD EDIBDF_DATE_CESS_PAIEMENT datetime NULL;
IF COL_LENGTH('v2.EDI_BDF', 'EDIBDF_NUM_PC') IS NULL ALTER TABLE v2.EDI_BDF ADD EDIBDF_NUM_PC varchar(10) NULL;
IF COL_LENGTH('v2.EDI_BDF', 'EDIBDF_NARRATIF_JGT') IS NULL ALTER TABLE v2.EDI_BDF ADD EDIBDF_NARRATIF_JGT varchar(2000) NULL;
IF COL_LENGTH('v2.EDI_BDF', 'EDIBDF_CODE_EVE_PRO_RIG') IS NULL ALTER TABLE v2.EDI_BDF ADD EDIBDF_CODE_EVE_PRO_RIG varchar(10) NULL;
-- Le nom du greffe des editions (RigGreffe.TypeEtNomGreffeMin, GreffeNom de la liste des depots PC en masse, PROC_DEPPCM.cs:45).
-- fix-ok: lot 18 (plan-0b5d53ce, 04/12/2026) -- cause mesuree : le banc SRBE tombait sur « Invalid column name PRMED_DE_VILLE_MAJ » ; la fixture
-- PARAM_EDITIONS etait incomplete par rapport a RIG_DEV, qui porte cette colonne (lue en lecture seule). Meme cause le 19/12/2026 pour
-- PRMED_VILLE_MAJ (PROC_DCA « Créer » en 500, lot 11 du plan-e9308773) : la table a desormais les 17 colonnes de la copie de dev, aux types de
-- RIG v2 (D:\RigApplication\Source\BaseDeDonnées\RigDatabase\dbo\Tables\PARAM_EDITIONS.sql ; DE_VILLE_MAJ varchar(35) relu le 04/12/2026 sur
-- rigv3_rep_RIGDEV_20261204_110028). La meme creation dans PROC_DCA_RELANCE.sql et Retires/PROC_GESTBOD.sql : le premier joue la fait.
-- La ville des editions (ParametresEdition.DeVilleMaj, RigGreffe.cs:1603, :1651 ; en-tete de la liste SRBE, PROC_SRBE_RAPPEL.cs:226).
IF OBJECT_ID(N'v2.PARAM_EDITIONS') IS NULL
    CREATE TABLE v2.PARAM_EDITIONS (PRMED_NOM_MIN varchar(128) NULL, PRMED_NOM_MAJ varchar(128) NULL, PRMED_DE_NOM_MIN varchar(128) NULL,
        PRMED_DE_NOM_MAJ varchar(128) NULL, PRMED_VILLE_MIN varchar(35) NULL, PRMED_VILLE_MAJ varchar(35) NULL, PRMED_DE_VILLE_MIN varchar(35) NULL,
        PRMED_DE_VILLE_MAJ varchar(35) NULL, PRMED_ABREGE_MIN varchar(35) NULL, PRMED_ABREGE_MAJ varchar(35) NULL, PRMED_ADRESSE_MIN varchar(max) NULL,
        PRMED_ADRESSE_MAJ varchar(max) NULL, PRMED_ADRESSE_ENTETE1 varchar(max) NULL, PRMED_ADRESSE_ENTETE2 varchar(max) NULL,
        PRMED_TELEPHONE varchar(30) NULL, PRMED_TELECOPIE varchar(30) NULL, PRMED_ADRESSE_TRIBUNAL varchar(max) NULL);
EXEC sp_executesql N'
-- Ordre des cles etrangeres du modele neuf (REF-001) : le type, le greffe, puis le greffe de la base.
IF NOT EXISTS (SELECT 1 FROM ref.TypeGreffe WHERE Code = ''C'')
    INSERT INTO ref.TypeGreffe (Code, NomGreffeMajuscule) VALUES (''C'', ''GREFFE DU TRIBUNAL DE COMMERCE'');
IF NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = ''9201'')
    INSERT INTO ref.Greffe (Code, TypeGreffe) VALUES (''9201'', ''C'');
IF NOT EXISTS (SELECT 1 FROM ref.InformationGreffe) INSERT INTO ref.InformationGreffe (CodeGreffe) VALUES (''9201'');
UPDATE ref.TypeGreffe SET NomTribunalMinuscule = ''Tribunal de Commerce'', NomGreffeMinuscule = ''Greffe du Tribunal de Commerce''
WHERE Code = ''C'';
IF NOT EXISTS (SELECT 1 FROM v2.PARAM_EDITIONS) INSERT INTO v2.PARAM_EDITIONS (PRMED_DE_NOM_MAJ) VALUES (''DU BANC|ONZE'');
UPDATE v2.PARAM_EDITIONS SET PRMED_DE_NOM_MIN = ''du Banc'';
UPDATE v2.PARAM_EDITIONS SET PRMED_DE_VILLE_MAJ = ''DE BANC'' WHERE PRMED_DE_VILLE_MAJ IS NULL;
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_CATEGORIE_DEPOT,
    R_CODEEVEPRO_AVEC_DEPOT_PC, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV, R_CODEEVEPRO_DEVELOPPE_EDIT, R_CODEEVEPRO_TYPE_MENTION, R_CODEEVEPRO_CODE_JGT_BDF,
    R_CODEEVEPRO_MASQUE_NARRATIF) VALUES
    (''D15MOF'', ''Liquidation du banc (mention)'', ''1'', ''S5N'', 1, 0, ''liquidation judiciaire du banc'', ''C'', ''LJ1'',
     ''Jugement du <NomTC> en date du <DateEP> prononçant la <DevEP> - <LIQ> - <DateCP>''),
    (''D15MOFPA'', ''Poursuite du banc (mention)'', ''1'', ''S5N'', 1, 0, ''poursuite d''''activité du banc'', ''C'', ''PA1'',
     ''Jugement du <NomTC> en date du <DateEP> autorisant la poursuite d''''activité jusqu''''au <DatePA>.'');';
-- ============================================================ LOT 8 (suite) : LA GRILLE DES ORGANES DU DEPOT (EtapeOrganesPc, PROC_DEPPC.cs:75-76)
-- D15ORG, un jugement de conversion du banc avec depot, categorie S5O et sa serie JD15O (DO15) : une serie a lui, les numeros des autres jeux
-- ne bougent pas. GERER_PC et ETRE_JUGE_COMM recoivent leurs dates de debut et de fin (colonnes de RIG_DEV, datetime NULL).
IF COL_LENGTH('v2.GERER_PC', 'GRRPC_DATE_DEBUT') IS NULL ALTER TABLE v2.GERER_PC ADD GRRPC_DATE_DEBUT datetime NULL;
IF COL_LENGTH('v2.GERER_PC', 'GRRPC_DATE_FIN') IS NULL ALTER TABLE v2.GERER_PC ADD GRRPC_DATE_FIN datetime NULL;
IF COL_LENGTH('v2.ETRE_JUGE_COMM', 'ETJCM_DATE_DEBUT') IS NULL ALTER TABLE v2.ETRE_JUGE_COMM ADD ETJCM_DATE_DEBUT datetime NULL;
IF COL_LENGTH('v2.ETRE_JUGE_COMM', 'ETJCM_DATE_FIN') IS NULL ALTER TABLE v2.ETRE_JUGE_COMM ADD ETJCM_DATE_FIN datetime NULL;
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_CATEGORIE_DEPOT,
    R_CODEEVEPRO_AVEC_DEPOT_PC, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV, R_CODEEVEPRO_DEVELOPPE_EDIT) VALUES
    (''D15ORG'', ''Conversion du banc'', ''1'', ''S5O'', 1, 0, ''conversion du banc'');
INSERT INTO rcs.CategorieDepot (Code, TypeNumeroDepot, AvecCertificatDepot) VALUES (''S5O'', ''JD15O'', 0);
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JD15O'', 2026, ''LC'', 4, ''DO15'', 5, 1);';
-- ============================================================ LOT 8 (suite) : LE DEPOSANT DE LA PIECE NUMERISEE ET LE DESTINATAIRE DU CERTIFICAT
-- (OPE_DEPOT.cs:268-276, OPE_ENTITE_JUD_RECHERCHE_DEPPCM.cs:359-365) : D15GED a une piece numerisee deposee par un MANDATAIRE_PC (categorie S5G,
-- serie JD15G : DG15, a lui) ; D15GEDA en a une au deposant « AUTRE ». Le deposant sur l'evenement (EVNPR_ID_DEPOSANT_GED, int NULL de RIG_DEV) ;
-- le certificat porte la reference et le coffre-fort de son destinataire (DMNED_REFERENCE_DESTINATAIRE, DMNED_NOM_COFFRE_FORT de RIG_DEV).
-- Le mandataire ABMDJ (PROC_NPC.sql) n'a ni courriel ni coffre ; MANDAUN (PROC_CHM.sql, PROC_GESTBOD.sql) a les deux, MDJ en mission sur 1990P14101.
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_REFERENCE_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_REFERENCE_DESTINATAIRE varchar(100) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NOM_COFFRE_FORT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NOM_COFFRE_FORT varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ADRESSE_MAIL_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ADRESSE_MAIL_DESTINATAIRE varchar(1000) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_DESTINATAIRE varchar(50) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_DESTINATAIRE varchar(50) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_DESTINATAIRE varchar(50) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_DESIGNATION_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_DESIGNATION_DESTINATAIRE varchar(500) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_BLOC_ADRESSE_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(1000) NULL;
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_CATEGORIE_DEPOT,
    R_CODEEVEPRO_AVEC_DEPOT_PC, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV, R_CODEEVEPRO_NATURE_DOC_GED, R_CODEEVEPRO_TYPE_DEPOSANT_GED,
    R_CODEEVEPRO_DEVELOPPE_EDIT) VALUES
    (''D15GED'', ''Rapport du mandataire du banc'', ''1'', ''S5G'', 1, 1, ''NATGED'', ''MANDATAIRE_PC'', ''rapport du mandataire du banc''),
    (''D15GEDA'', ''Piece deposee par un tiers du banc'', ''1'', ''S5G'', 1, 1, ''NATGED'', ''AUTRE'', ''piece d''''un tiers du banc'');
INSERT INTO rcs.CategorieDepot (Code, TypeNumeroDepot, AvecCertificatDepot) VALUES (''S5G'', ''JD15G'', 0);
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JD15G'', 2026, ''LC'', 4, ''DG15'', 5, 1);';

-- Lot 37 (plan-0b5d53ce, 08/12/2026) : la PUBLICITE JAL d'un depot (OPE_PUBLICITE, creee sur l'evenement survenu). Colonnes, types et
-- valeurs de RIG_DEV (lus par le chef le 08/12/2026 : Q1 a Q7) : le journal JAL actif AGD, ES inactif (DTINS_ACTIF = 0), le mode EDI du greffe
-- JAL_ENVOIE_EDI = 1. Les types P0004 (masque complet), P0009 (masque avec <DATEPUBJAL> : la parution n'existe pas a la creation, texte
-- incomplet) et P0005 (sans codes EDI) sont des codes DU BANC. D15PUBN porte une publicite sans type JAL (RIG_DEV en a 268 de ce genre).
IF OBJECT_ID(N'v2.TYPE_JAL') IS NULL
    CREATE TABLE v2.TYPE_JAL (R_TYPEJAL_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEJAL_LIBELLE_ECRAN varchar(35) NOT NULL,
        R_TYPEJAL_TEXTE_JUGEMENT varchar(max) NULL, R_TYPEJAL_FAMILLE_JUGEMENT varchar(50) NULL, R_TYPEJAL_NATURE_JUGEMENT varchar(50) NULL);
IF OBJECT_ID(N'v2.CODE_EDI_JAL_JUDICIAIRE') IS NULL
    CREATE TABLE v2.CODE_EDI_JAL_JUDICIAIRE (CEJJU_CODE varchar(50) NOT NULL PRIMARY KEY, CEJJU_LIBELLE varchar(150) NOT NULL,
        CEJJU_TYPE varchar(50) NOT NULL, CEJJU_CODE_INFOGREFFE varchar(10) NOT NULL);
IF OBJECT_ID(N'v2.PUBLICITE') IS NULL
    CREATE TABLE v2.PUBLICITE (PBLCT_ID_PBLCT int NOT NULL PRIMARY KEY, PBLCT_ID_EVNPR int NULL, PBLCT_DATE_REALISATION datetime NULL,
        PBLCT_DATE_ENVOI_ELECTRONIQUE datetime NULL, PBLCT_NUM_PARUTION varchar(20) NULL, PBLCT_NUM_BORDEREAU varchar(10) NULL,
        PBLCT_DESTINATAIRE varchar(35) NULL);
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_TYPE_PUBLICITE') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_TYPE_PUBLICITE varchar(5) NULL;
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_TYPE_JAL') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_TYPE_JAL varchar(5) NULL;
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_TYPE_ANNONCE') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_TYPE_ANNONCE varchar(1) NULL;
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_DATE_ENVOI') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_DATE_ENVOI datetime NULL;
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_ETAT_PUBLICITE') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_ETAT_PUBLICITE varchar(1) NULL;
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_ETAT_XML') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_ETAT_XML varchar(2) NULL;
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_TEXTE_JAL') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_TEXTE_JAL varchar(max) NULL;
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_NUMERO_SOURCE') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_IDENTIFIANT_CLIENT') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_IDENTIFIANT_CLIENT varchar(50) NULL;
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_FLUX_XML') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_FLUX_XML varchar(max) NULL;
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_DATE_CREA_XML') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_DATE_CREA_XML datetime NULL;
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_PUBLICITE_EXTERIEURE') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_PUBLICITE_EXTERIEURE bit NOT NULL DEFAULT 0;
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_GREFFE_EXTERIEUR') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_GREFFE_EXTERIEUR bit NOT NULL DEFAULT 0;
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_NUM_ORDRE') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_NUM_ORDRE smallint NULL;
IF COL_LENGTH('v2.PUBLICITE', 'PBLCT_CODE_GREFFE') IS NULL ALTER TABLE v2.PUBLICITE ADD PBLCT_CODE_GREFFE varchar(4) NULL;
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_CATEGORIE_DEPOT,
    R_CODEEVEPRO_AVEC_DEPOT_PC, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV, R_CODEEVEPRO_AVEC_PUB_RESSORT, R_CODEEVEPRO_TYPE_PUB_RESSORT,
    R_CODEEVEPRO_TYPE_JAL) VALUES
    (''D15PUB'', ''Dépôt avec publicité JAL du banc'', ''1'', ''S15'', 1, 0, ''1'', ''JAL'', ''P0004''),
    (''D15PUBN'', ''Dépôt à publicité sans type JAL'', ''1'', ''S15'', 1, 0, ''1'', ''JAL'', NULL),
    (''D15PUBI'', ''Dépôt à publicité, texte incomplet'', ''1'', ''S15'', 1, 0, ''1'', ''JAL'', ''P0009''),
    (''D15PUBX'', ''Dépôt à publicité, sans codes EDI'', ''1'', ''S15'', 1, 0, ''1'', ''JAL'', ''P0005'');
INSERT INTO v2.TYPE_JAL (R_TYPEJAL_VALEUR, R_TYPEJAL_LIBELLE_ECRAN, R_TYPEJAL_TEXTE_JUGEMENT, R_TYPEJAL_FAMILLE_JUGEMENT, R_TYPEJAL_NATURE_JUGEMENT) VALUES
    (''P0004'', ''Jugement du banc'', ''Jugement publié par <NOMJAL> le <DATEENVJAL>.'', ''F01'', ''N01''),
    (''P0009'', ''Jugement du banc, parution'', ''Jugement publié par <NOMJAL>, parution du <DATEPUBJAL>.'', ''F01'', ''N01''),
    (''P0005'', ''Jugement du banc sans EDI'', ''Jugement publié par <NOMJAL>.'', NULL, NULL);
INSERT INTO v2.CODE_EDI_JAL_JUDICIAIRE (CEJJU_CODE, CEJJU_LIBELLE, CEJJU_TYPE, CEJJU_CODE_INFOGREFFE) VALUES
    (''F01'', ''Avis de dépôt du banc'', ''FAMILLE'', ''AVIS''), (''N01'', ''Ouverture du banc'', ''NATURE'', ''OUVR'');
INSERT INTO v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE, DTINS_LIBELLE, DTINS_TYPE, DTINS_ACTIF) VALUES
    (''AGD'', ''Les Affiches de Grenoble et du Dauphiné'', ''JAL'', 1), (''ES'', ''Essor de l Isère (inactif)'', ''JAL'', 0);';
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'JAL_ENVOIE_EDI')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('JAL_ENVOIE_EDI', 'Les JAL sont envoyés par EDI', '1');

-- Lot 37 (plan-0b5d53ce, 08/12/2026, suite) : LES DIRIGEANTS DU DEPOT (ETP_DIRIGEANTS_PC, OPE_DIRIGEANTS_PC) ET LES BALISES DE LA PC
-- (GetValeurTagMOF). La civilite MME developpee « Madame » (CIVILITE de RIG_DEV, lue le 08/12/2026) ; la commune GRENOBLE (38) ; la ville du
-- greffe 9201 (Ville, « . » pour 9995 dans la copie de dev) ; D15BAL, un code a masque SANS mention (type vide : le texte
-- narratif seul, ni EDI_MOF ni EDI_BDF) dont les balises lisent la PC : le premier dirigeant, le RCS, le nom du greffe, et celles que
-- CHM DELTA laisse vides (regime, categorie, activite, adresse, RM, patrimoine EI) ; D15BALJ : <NOMDEBETENDUAVECTYPEJONC>, sans valeur
-- sur un depot (RIG v2 ne lit que les debiteurs que l'evenement ajoute, EvenementProcedure.cs:4797-4822).
EXEC sp_executesql N'
UPDATE ref.Civilite SET LibelleDeveloppe = ''Madame'' WHERE Code = ''MME'' AND LibelleDeveloppe IS NULL;
UPDATE ref.Greffe SET Ville = ''BANC'' WHERE Code = ''9201'' AND Ville IS NULL;
IF NOT EXISTS (SELECT 1 FROM ref.Departement WHERE Code = ''38'') INSERT INTO ref.Departement (Code) VALUES (''38'');
IF NOT EXISTS (SELECT 1 FROM ref.Commune WHERE IdV2 = 1510391)
    INSERT INTO ref.Commune (IdV2, Nom, CodePostal, Departement) VALUES (1510391, ''GRENOBLE'', ''38000'', ''38'');
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_CATEGORIE_DEPOT,
    R_CODEEVEPRO_AVEC_DEPOT_PC, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV, R_CODEEVEPRO_DEVELOPPE_EDIT, R_CODEEVEPRO_TYPE_MENTION, R_CODEEVEPRO_CODE_JGT_BDF,
    R_CODEEVEPRO_MASQUE_NARRATIF) VALUES
    (''D15BAL'', ''Dépôt du banc, balises de la PC'', ''1'', ''S5N'', 1, 0, ''dépôt du banc'', NULL, NULL,
     ''<DIRIGEANTPC>, dirigeant de <NOMPC>, <RCS> ; <NOMGREFFE>.<REGIMEPC><DEVCATJUR><ACTIVITEPC><ADRESSEPC><ADRESSELIGNEPC><RM><PATRIMOINEEI>''),
    (''D15BALJ'', ''Dépôt du banc, extension'', ''1'', ''S5N'', 1, 0, ''extension du banc'', NULL, NULL, ''Extension à <NOMDEBETENDUAVECTYPEJONC>.'');';

-- Lot 37 (plan-0b5d53ce, 09/12/2026) : <DENOMTGI> du texte JAL (IPubliciteJudiciaire.cs:340-353 : INFO_GREFFE.NOM_TGI, « de » ou « d' »). Le
-- type P0025 et le code 4COL de RIG_DEV (« L'état de collocation... tribunal judiciaire <DENOMTGI>. », le seul masque a balise d'un code avec
-- depot PC, lu le 09/12/2026 sur la copie de dev) : D15COL, type P0025 du banc ; NOM_TGI « Grenoble » comme INFO_GREFFE de la copie de dev.
EXEC sp_executesql N'
UPDATE ref.InformationGreffe SET NomTgi = ''Grenoble'' WHERE NomTgi IS NULL;
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_CATEGORIE_DEPOT,
    R_CODEEVEPRO_AVEC_DEPOT_PC, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_PCPRV, R_CODEEVEPRO_AVEC_PUB_RESSORT, R_CODEEVEPRO_TYPE_PUB_RESSORT,
    R_CODEEVEPRO_TYPE_JAL) VALUES (''D15COL'', ''Etat de collocation du banc'', ''1'', ''S15'', 1, 0, ''1'', ''JAL'', ''P0025'');
INSERT INTO v2.TYPE_JAL (R_TYPEJAL_VALEUR, R_TYPEJAL_LIBELLE_ECRAN, R_TYPEJAL_TEXTE_JUGEMENT, R_TYPEJAL_FAMILLE_JUGEMENT, R_TYPEJAL_NATURE_JUGEMENT) VALUES
    (''P0025'', ''Etat de collocation du banc'', ''L''''état de collocation a été déposé au greffe du tribunal judiciaire <DENOMTGI>.'', ''F01'', ''N01'');';
