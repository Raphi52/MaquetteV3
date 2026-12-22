-- Jeu de EcrivainComptesAnnuels (« Comptes annuels », PROC_DCA : « Valider le dépôt »), lot 16 du plan « RIG v3 100 % fonctionnel »
-- (plan-676a4b19). Identifiants 2 601 xxx (lot 16 : a partir de 2 600 000). Les gestes : PROC_DCA.gestes ; les lignes de l'ecran :
-- PROC_DCA.attendu (ce jeu n'ajoute AUCUNE demande DCA : les lignes sont celles du banc, section 1a, et des jeux PROC_DCA_*).
-- Les tables, aux types de RIG v2 (Source\BaseDeDonnées\RigDatabase\dbo\Tables\EXERCICE.sql, DEPOT_RCS.sql, ACTE_DEPOSE.sql,
-- DILIGENCE_RCS.sql, RELANCE_RCS.sql, INSCRIT_PM.sql, FORME_JURIDIQUE_UTI.sql) : le banc les cree en partie (section 1a), les jeux
-- PROC_DAS, PROC_BE et PROC_DCA_RELANCE leur ajoutent des colonnes ; celles de ce lot sont ajoutees ici, nullables (des lignes
-- d'autres jeux n'en ont pas). Les lignes passent par sp_executesql : une colonne ajoutee dans ce lot d'instructions n'existe pas
-- encore quand SQL Server le compile.
-- Hors des autres ecrans : limite de depot nulle (Relances comptes annuels lit « limite < aujourd'hui »), aucune relance d'ordre 1
-- (Injonctions comptes annuels), la relance IDCA sans instance (la liste des injonctions lit RLCRC_ID_INSTN non nul), diligences
-- SDCA (pas celles des radiations d'office), aucune forme juridique a DCA obligatoire.
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_ID_DSRCS') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_ID_DSRCS int NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_NUM_ORDRE') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_NUM_ORDRE smallint NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_TYPE_EXERCICE') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_TYPE_EXERCICE varchar(1) NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_DATE_LIMITE_AGO') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_DATE_LIMITE_AGO datetime NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_LIMITE_DEPOT') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_LIMITE_DEPOT datetime NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_DEPOSE') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_DEPOSE bit NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_ETAT_DCA') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_ETAT_DCA varchar(2) NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_ETAT_INFO') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_ETAT_INFO varchar(1) NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_ID_DLGRC') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_ID_DLGRC int NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_ID_DMND_RECLA') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_ID_DMND_RECLA int NULL;
IF COL_LENGTH('v2.DEPOT_RCS', 'DPTRC_DATE_MAJ_INTERG') IS NULL ALTER TABLE v2.DEPOT_RCS ADD DPTRC_DATE_MAJ_INTERG datetime NULL;
IF COL_LENGTH('v2.DEPOT_RCS', 'DPTRC_DATE_MAJ_INFOG') IS NULL ALTER TABLE v2.DEPOT_RCS ADD DPTRC_DATE_MAJ_INFOG datetime NULL;
IF COL_LENGTH('v2.DEPOT_RCS', 'DPTRC_DATE_MODIF_FLAG_TRANS') IS NULL ALTER TABLE v2.DEPOT_RCS ADD DPTRC_DATE_MODIF_FLAG_TRANS datetime NULL;
IF COL_LENGTH('v2.DEPOT_RCS', 'DPTRC_NUM_DEPOT_ANNULE') IS NULL ALTER TABLE v2.DEPOT_RCS ADD DPTRC_NUM_DEPOT_ANNULE varchar(12) NULL;
IF COL_LENGTH('v2.DEPOT_RCS', 'DPTRC_NUM_DEPOT_REMPLACE') IS NULL ALTER TABLE v2.DEPOT_RCS ADD DPTRC_NUM_DEPOT_REMPLACE varchar(12) NULL;
IF COL_LENGTH('v2.DEPOT_RCS', 'DPTRC_DIFFUSABILITE_CONFIDENTIELLE') IS NULL ALTER TABLE v2.DEPOT_RCS ADD DPTRC_DIFFUSABILITE_CONFIDENTIELLE bit NULL;
IF COL_LENGTH('v2.DEPOT_RCS', 'DPTRC_RESULTAT_CONFIDENTIEL') IS NULL ALTER TABLE v2.DEPOT_RCS ADD DPTRC_RESULTAT_CONFIDENTIEL bit NULL;
IF COL_LENGTH('v2.ACTE_DEPOSE', 'ACTDP_NOMBRE') IS NULL ALTER TABLE v2.ACTE_DEPOSE ADD ACTDP_NOMBRE varchar(1) NULL;
IF COL_LENGTH('v2.ACTE_DEPOSE', 'ACTDP_COMMANDABLE') IS NULL ALTER TABLE v2.ACTE_DEPOSE ADD ACTDP_COMMANDABLE bit NULL;
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_FORME_JURIDIQUE_UTI') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_FORME_JURIDIQUE_UTI varchar(10) NULL;
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_DELAI_TENUE_AGO') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_DELAI_TENUE_AGO smallint NULL;

-- Les compteurs (num.Compteur, NUM-001) s'ils manquent : RDC, la serie des depots de comptes d'un dossier B1 a D2 (ActionRcs.cs:194-206),
-- lettre C pour la distinguer dans les messages (B est celle de RDB, PROC_DASBEN.sql) ; RA1 et DMD (PROC_DAS.sql les pose deja).
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RDC'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''RDC'', 2026, ''ALC'', 4, ''C'', 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RA1'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES (''RA1'', 2026, ''AC'', 4, 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''DMD'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''DMD'', 2026, ''LAQC'', 2, ''D'', 5, 1);';

-- Les cinq dossiers B1 (personnes morales), leur entreprise (meme identifiant) :
--   2601001 ALPHA   : exercice 2601101 clos le 31/12/2025 NON depose, sa diligence SDCA 2601201 (sans injonction), et un ancien DCA
--                     2601301 (2025B26301) que le nouveau depot annule ; exercice 2601102 clos le 31/01/2026 non depose (a +/- 2 mois) ;
--   2601002 BETA    : exercice 2601111 clos le 31/12/2024 DEPOSE, dernier DCA 2601302 ni confidentiel ni a resultat confidentiel ;
--   2601003 GAMMA   : exercice 2601121 clos le 31/12/2024 DEPOSE, dernier DCA 2601303 a bilan confidentiel ;
--   2601004 DELTA   : exercice 2601131 clos le 31/12/2025 non depose, sous injonction (relance IDCA 2601251 de sa diligence 2601202) ;
--   2601005 EPSILON : aucun exercice ; inscrit PM de forme juridique SAS26 a delai de tenue variable, delai 9 mois (type BE nul :
--                     hors des ecrans des beneficiaires, qui lisent TypeBeneficiaire <> 0).
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire) VALUES
    (2601001, '526010001', '', N'DCA26 ALPHA SARL', 'C', 0), (2601002, '526010002', '', N'DCA26 BETA SAS', 'C', 0),
    (2601003, '526010003', '', N'DCA26 GAMMA SAS', 'C', 0), (2601004, '526010004', '', N'DCA26 DELTA SARL', 'C', 0),
    (2601005, '526010005', '', N'DCA26 EPSILON SAS', 'C', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', '2001B26' + RIGHT(CAST(v.Id AS varchar(7)), 3), v.Siren, '20010101', 'C', 0, 0, '20010101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0
FROM (VALUES (2601001, '526010001'), (2601002, '526010002'), (2601003, '526010003'), (2601004, '526010004'),
             (2601005, '526010005')) AS v (Id, Siren);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, NumeroArrivee, DateArrivee, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
    (2601401, 2601001, 2601301, '2025000401', '20250301', 'DCA', '2', '2', 0),
    (2601402, 2601002, 2601302, '2025000402', '20250601', 'DCA', '2', '2', 0),
    (2601403, 2601003, 2601303, '2025000403', '20250601', 'DCA', '2', '2', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES
    (2601201, NULL, ''SDCA'', ''1'', ''1''), (2601202, NULL, ''SDCA'', ''1'', ''3''); SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance) VALUES
    (2601251, 2601202, 3, ''20260601'', NULL, ''IDCA''); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DSRCS, EXRCC_NUM_ORDRE, EXRCC_TYPE_EXERCICE, EXRCC_DEPOSE, EXRCC_ETAT_DCA,
    EXRCC_ETAT_INFO, EXRCC_ID_DLGRC, EXRCC_ID_DMND_RECLA) VALUES
    (2601101, ''20251231'', 2601001, 1, ''2'', 0, ''00'', ''1'', 2601201, NULL),
    (2601102, ''20260131'', 2601001, 1, ''2'', 0, ''00'', ''1'', NULL, NULL),
    (2601111, ''20241231'', 2601002, 1, ''1'', 1, ''00'', ''1'', NULL, NULL),
    (2601121, ''20241231'', 2601003, 1, ''1'', 1, ''00'', ''1'', NULL, NULL),
    (2601131, ''20251231'', 2601004, 1, ''2'', 0, ''00'', ''1'', 2601202, NULL);
INSERT INTO v2.DEPOT_RCS (DPTRC_ID_DPTRC, DPTRC_ID_EXRCC, DPTRC_NUM_DEPOT, DPTRC_DATE, DPTRC_CATEGORIE_DEPOT, DPTRC_DIFFUSABILITE_CONFIDENTIELLE,
    DPTRC_RESULTAT_CONFIDENTIEL) VALUES
    (2601301, 2601101, ''2025B26301'', ''20250301'', ''B'', 0, 0),
    (2601302, 2601111, ''2025B26302'', ''20250601'', ''B'', 0, 0),
    (2601303, 2601121, ''2025B26303'', ''20250601'', ''B'', 1, 0);
INSERT INTO v2.EVENEMENT_RCS (EVNRC_ID_EVNRC, EVNRC_ID_ACTRC, EVNRC_NUM_ORDRE, EVNRC_CODE_EVENEMENT_RCS, EVNRC_OBJET_DEPOT) VALUES
    (2601501, 2601401, 1, ''DCA'', 1), (2601502, 2601402, 1, ''DCA'', 1), (2601503, 2601403, 1, ''DCA'', 1);
IF NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = ''SAS26'')
    INSERT INTO ref.FormeJuridique (Code, TypeBeneficiaire, ADelaiTenueAgoVariable) VALUES (''SAS26'', NULL, 1);
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_FORME_JURIDIQUE_UTI, INSPM_DELAI_TENUE_AGO) VALUES (2601005, ''SAS26'', 9);';

-- ============================================================ LA FACTURE DU DEPOT (lot 3 du plan-0b5d53ce, FacturationV2.cs, 03/12/2026)
-- Les TARIFS du greffe sont ceux de RIG_DEV (lus le 03/12/2026) : la facture 26-022773 de la demande D2632700087 (DCA de NVO RH, 23/11/2026)
-- porte 26-DCA (titre, 0), 26-50 (5,05), 26-2 (1,03), 26-141 (4,03), 821 (taxe INPI I035 : 5,45), 835 (taxe BODACC B132 : 25,00) et 801
-- (1,05), TVA 20 % : TTC 43,84 dont TVA 2,23. Les codes 2021 de PROC_DCA (21-DCA...) passent par leurs correspondances 21 -> 24 -> 26
-- (periodes 5 et 6 de ARTICLE_CORRESP_PERIODE, regroupements de RIG_DEV) ; la taxe BODACC de l'evenement DCA : type C0331, tarif 6 -> 835.
-- Tables : ARTICLE et ARTICLE_COMPOSITION de PROC_ARTICLE.sql (joue avant ; son groupe de TVA 2300191, 20 %) ; ARTICLE_CORRESP a la
-- definition de PROC_TARIFS.sql, ARTICLE_UTILISE celle de PROC_JVENTE.sql, FACTURE celle de tous les jeux, TYPE_BODACC celle de
-- PROC_GESTBOD.sql et PROC_SURVBOD.sql (tous joues apres, qui ne la creent que s'ils la trouvent absente), plus les colonnes ecrites ;
-- ARTICLE_CORRESP_PERIODE et CODE_TARIF_BODACC, qu'aucun autre jeu ne cree, aux types de RIG_DEV.
IF OBJECT_ID(N'v2.ARTICLE_CORRESP') IS NULL
    CREATE TABLE v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO int NOT NULL PRIMARY KEY, ARTCO_CODE_ARTICLE_BASE varchar(18) NULL,
        ARTCO_CODE_ARTICLE_CORRESP varchar(18) NULL, ARTCO_DATE_DEBUT date NOT NULL, ARTCO_REGROUPEMENT varchar(512) NULL);
IF COL_LENGTH('v2.ARTICLE_CORRESP', 'ARTCO_ID_ARCOP') IS NULL ALTER TABLE v2.ARTICLE_CORRESP ADD ARTCO_ID_ARCOP int NULL;
IF OBJECT_ID(N'v2.ARTICLE_CORRESP_PERIODE') IS NULL
    CREATE TABLE v2.ARTICLE_CORRESP_PERIODE (ARCOP_ID_ARCOP int NOT NULL PRIMARY KEY, ARCOP_LIBELLE varchar(255) NULL, ARCOP_DATE_DEBUT datetime NULL,
        ARCOP_DATE_FIN datetime NULL);
IF OBJECT_ID(N'v2.ARTICLE_UTILISE') IS NULL
    CREATE TABLE v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT int NOT NULL PRIMARY KEY, ARTUT_ID_AFFRE int NULL, ARTUT_MONTANT_TTC money NOT NULL,
        ARTUT_ID_INSTN int NULL, ARTUT_ID_CLIEN int NULL, ARTUT_CODE_ARTICLE varchar(32) NULL, ARTUT_PRIX_UHT money NULL,
        ARTUT_QUANTITE smallint NULL, ARTUT_MONTANT_INPI money NULL, ARTUT_MONTANT_BODACC money NULL, ARTUT_MONTANT_AUTRE money NULL,
        ARTUT_DATE_CREATION datetime NULL);
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUM_DEMANDE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUM_DEMANDE varchar(11) NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUMERO_FACTURE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUMERO_FACTURE varchar(25) NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_LIBELLE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_LIBELLE varchar(512) NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_COMMENTAIRE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_COMMENTAIRE varchar(8000) NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_TAUX_TVA') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_TAUX_TVA real NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_ID_UTLST') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_ID_UTLST int NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_ID_TITRE_LIE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_ID_TITRE_LIE int NULL;
IF OBJECT_ID(N'v2.FACTURE') IS NULL
    CREATE TABLE v2.FACTURE (FACTU_NUMERO_FACTURE varchar(25) NOT NULL PRIMARY KEY, FACTU_NUM_DEMANDE varchar(32) NOT NULL);
IF COL_LENGTH('v2.FACTURE', 'FACTU_MONTANT_TTC') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_MONTANT_TTC money NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_CREATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_CREATION datetime NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_CLIEN') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_CLIEN int NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_UTLST') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_UTLST int NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_DESIGNATION_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DESIGNATION_FACTURATION varchar(255) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_LIGNE_ADRESSE_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_LIGNE_ADRESSE_FACTURATION varchar(255) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_SUITE_ADRESSE_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_SUITE_ADRESSE_FACTURATION varchar(255) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_CODE_POSTAL_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_CODE_POSTAL_FACTURATION varchar(10) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_LOCALITE_POSTALE_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_LOCALITE_POSTALE_FACTURATION varchar(255) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_PAYS_FACTURATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_PAYS_FACTURATION varchar(3) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_MONTANT_TVA') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_MONTANT_TVA money NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_NIVEAU_RELANCE') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_NIVEAU_RELANCE tinyint NOT NULL DEFAULT (0);
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_ADRBS') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_ADRBS int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_FACTURE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_FACTURE bit NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_CLIENT_EXPEDITION') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_CLIENT_EXPEDITION int NULL;
IF COL_LENGTH('v2.CODE_EVENEMENT_RCS', 'R_CODEEVENEM_BODACC_PM1') IS NULL ALTER TABLE v2.CODE_EVENEMENT_RCS ADD R_CODEEVENEM_BODACC_PM1 varchar(5) NULL;
IF OBJECT_ID(N'v2.TYPE_BODACC') IS NULL
    CREATE TABLE v2.TYPE_BODACC (R_TYPEBODACC_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEBODACC_BORDEREAU varchar(3) NULL);
IF COL_LENGTH('v2.TYPE_BODACC', 'R_TYPEBODACC_TARIF_EN_COURS') IS NULL ALTER TABLE v2.TYPE_BODACC ADD R_TYPEBODACC_TARIF_EN_COURS varchar(1) NULL;
IF OBJECT_ID(N'v2.CODE_TARIF_BODACC') IS NULL
    CREATE TABLE v2.CODE_TARIF_BODACC (R_CODETARIFB_VALEUR varchar(1) NOT NULL PRIMARY KEY, R_CODETARIFB_LIBELLE_ECRAN varchar(70) NULL,
        R_CODETARIFB_MONTANT money NULL);

-- La serie des factures de la V3 (num.Compteur, comme tests/ParcoursCompletCheck/Sondes/JeuComptable.cs).
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'FACV3')
    INSERT INTO num.Compteur (Type, Annee, Jour, Libelle, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, CodeGreffe, Debut,
                              Chrono, GestionRendus, Redirection, TableCible, ColonneCible)
    VALUES ('FACV3', YEAR(@aujourdhui), 0, 'Factures de la V3 (NUM-020)', 'LA-C', 2, 'V3-', NULL, 6, NULL, 1, NULL, 0, NULL, 'FACTURE', 'NUMERO_FACTURE');

-- Les adresses des sieges et des clients ; ZETA (2601006), dossier B1 sans exercice et sans adresse : les refus de la facturation.
--   ALPHA 2601001 : siege 2603501, et le client divers DI02603601 de memes civilite, nom et adresse -- repris, pas recree ;
--   GAMMA 2601003 : siege 2603503, aucun client -- le client divers est cree ;
--   L3CPT 2603602 (client en compte, adresse 2603504), L3EXPE 2603604 (adresse 2603505, une toque : pas de frais postaux),
--   L3SANSADR 2603603 (sans adresse).
SET IDENTITY_INSERT rec.Adresse ON;
INSERT INTO rec.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, EtatInfo, TypeSpecial, ValeurSpecial) VALUES
    (2603501, '1', NULL, NULL, 'rue Alpha', '38000', 'GRENOBLE', 'FRA', 'C', NULL, NULL),
    (2603503, '3', NULL, NULL, 'rue Gamma', '38000', 'GRENOBLE', 'FRA', 'C', NULL, NULL),
    (2603504, '4', NULL, NULL, 'place du Compte', '38000', 'GRENOBLE', 'FRA', 'C', NULL, NULL),
    (2603505, NULL, NULL, NULL, 'Palais de justice', '38000', 'GRENOBLE', 'FRA', 'C', 'T', '12');
SET IDENTITY_INSERT rec.Adresse OFF;
UPDATE rec.Entreprise SET IdAdresse = 2603501 WHERE Id = 2601001;
UPDATE rec.Entreprise SET IdAdresse = 2603503 WHERE Id = 2601003;
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire) VALUES (2601006, '526010006', '', N'DCA26 ZETA SARL', 'C', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
VALUES (2601006, 2601006, 'B1', '2001B26006', '526010006', '20010101', 'C', 0, 0, '20010101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, Statut, ModePaiement, AssujettiTva, ReleveFacture, EstComptePc, EstCompteWeb) VALUES
    (2603601, 'DI02603601', '41100100', 'DCA26 ALPHA SARL', NULL, 'D', 'PM', 'A', 'CH', 1, 0, 0, 0),
    (2603602, 'L3CPT', '411L3CPT', 'CABINET DU BANC LOT3', NULL, 'C', 'PM', 'A', 'CH', 1, 1, 0, 0),
    (2603603, 'L3SANSADR', '41100100', 'CLIENT SANS ADRESSE', NULL, 'D', 'MR', 'A', 'CH', 1, 0, 0, 0),
    (2603604, 'L3EXPE', '41100100', 'AVOCAT EN TOQUE', NULL, 'D', 'ME', 'A', 'CH', 1, 0, 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
SET IDENTITY_INSERT rec.ClientAdresse ON;
INSERT INTO rec.ClientAdresse (Id, IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, TypeAdresse, Pays, IdAdresse) VALUES
    (2603701, 2603601, '1 rue Alpha', NULL, '38000', 'GRENOBLE', 1, 'P', 'FRA', 2603501),
    (2603702, 2603602, '4 place du Compte', NULL, '38000', 'GRENOBLE', 1, 'P', 'FRA', 2603504),
    (2603704, 2603604, 'Palais de justice', NULL, '38000', 'GRENOBLE', 1, 'P', 'FRA', 2603505);
SET IDENTITY_INSERT rec.ClientAdresse OFF;

EXEC sp_executesql N'
-- Les articles (types, prix et libelles de RIG_DEV ; groupe de TVA 2300191, 20 %, de PROC_ARTICLE.sql) et les charges des taxes.
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (2603101, ''26-DCA'', ''Dépôt des comptes annuels'', 0, ''TI'', ''20250101'', ''A'', ''26-DCA'', 2300191),
    (2603102, ''26-50'', ''Dépôt des comptes annuels.'', 5.05, ''PR'', ''20250101'', ''A'', ''26-50'', 2300191),
    (2603103, ''26-51'', ''Dépôt des comptes annuels assortis d''''une déclaration de confidentialité'', 5.05, ''PR'', ''20250101'', ''A'', ''26-51'', 2300191),
    (2603104, ''26-2'', ''Certificat.'', 1.03, ''PR'', ''20250101'', ''A'', ''26-2'', 2300191),
    (2603105, ''26-141'', ''Rédaction des avis d''''insertion au Bulletin officiel des annonces civiles et commerciales des certificats de dépôt au greffe de comptes annuels et rapport de l''''exercice clos.'', 4.03, ''PR'', ''20250101'', ''A'', ''26-141'', 2300191),
    (2603106, ''821'', ''TAXES INPI (Depôt Comptes Annuels)'', 0, ''PR'', ''20070203'', ''A'', ''821'', 2300191),
    (2603107, ''835'', ''TAXES BODACC (Dépôt des Comptes Annuels)'', 0, ''PR'', ''20070203'', ''A'', ''835'', 2300191),
    (2603108, ''801'', ''Lettre simple < 20g'', 1.05, ''PR'', ''20200101'', ''A'', ''801'', 2300191),
    (2603111, ''I035'', ''Taxe INPI du dépôt des comptes'', 5.45, ''IN'', ''20030117'', ''A'', ''I035'', NULL),
    (2603112, ''B132'', ''Taxe BODACC du dépôt des comptes'', 25.00, ''BO'', ''20180101'', ''A'', ''B132'', NULL);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES (2603106, 2603111, 1), (2603107, 2603112, 1);
INSERT INTO v2.ARTICLE_CORRESP_PERIODE (ARCOP_ID_ARCOP, ARCOP_LIBELLE, ARCOP_DATE_DEBUT, ARCOP_DATE_FIN) VALUES
    (1, ''Tarif origine'', NULL, ''20160501''), (2, ''Tarif 2016'', ''20160501'', ''20180501''), (3, ''Tarif 2018'', ''20180501'', ''20210101''),
    (4, ''Tarif 2021'', ''20210101'', ''20240501''), (5, ''Tarif 2024'', ''20240501'', ''20260302''), (6, ''Tarif 2026'', ''20260302'', NULL);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (2603401, ''21-DCA'', ''24-DCA'', ''20240501'', ''R-DCA'', 5), (2603402, ''24-DCA'', ''26-DCA'', ''20260302'', ''R-DCA'', 6),
    (2603403, ''21-50'', ''24-50'', ''20240501'', ''R-210'', 5), (2603404, ''24-50'', ''26-50'', ''20260302'', ''R-210'', 6),
    (2603405, ''21-51'', ''24-51'', ''20240501'', ''R-210bis'', 5), (2603406, ''24-51'', ''26-51'', ''20260302'', ''R-210bis'', 6),
    (2603407, ''21-2'', ''24-2'', ''20240501'', ''R-102'', 5), (2603408, ''24-2'', ''26-2'', ''20260302'', ''R-102'', 6),
    (2603409, ''21-141'', ''24-141'', ''20240501'', ''R-605'', 5), (2603410, ''24-141'', ''26-141'', ''20260302'', ''R-605'', 6);
IF NOT EXISTS (SELECT 1 FROM v2.CODE_EVENEMENT_RCS WHERE R_CODEEVENEM_VALEUR = ''DCA'')
    INSERT INTO v2.CODE_EVENEMENT_RCS (R_CODEEVENEM_VALEUR, R_CODEEVENEM_AMITEL) VALUES (''DCA'', NULL);
UPDATE v2.CODE_EVENEMENT_RCS SET R_CODEEVENEM_BODACC_PM1 = ''C0331'' WHERE R_CODEEVENEM_VALEUR = ''DCA'';
INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS) VALUES (''C0331'', ''6'');
INSERT INTO v2.CODE_TARIF_BODACC (R_CODETARIFB_VALEUR, R_CODETARIFB_LIBELLE_ECRAN, R_CODETARIFB_MONTANT) VALUES (''6'', ''Dépôt des comptes annuels'', 25.00);';

-- ============================================================ LES EDITIONS ET L'ANNONCE BODACC DU DEPOT (lot 4 du plan-0b5d53ce, 03/12/2026)
-- EditionsRcsV2.cs et BodaccV2.cs, branches sur le DCA (EcrivainComptesAnnuels.cs). Reglages et parametres d'edition de RIG_DEV (lus le
-- 03/12/2026) : DCA_EDITION = 1 (« Différé AMITEL + Toque Différé GREFFE », PROC_DCA.cs:1484-1499), DCA_IMP_BNUM = 1 (bordereaux de
-- numerisation, :1140-1157) ; les sept parametres que PROC_DCA._DoGenererLesEditions (:1050-1165) nomme pour un depot valide au guichet,
-- colonnes de PARAMETRE_EDITION de RIG_DEV -- sauf LOT1_KBISXML_1_PDF, que PROC_GCONV.sql (joue apres) pose a SA valeur (maquette KBIS17,
-- « Extrait Kbis », dans la liste XML du parametre, que RIG v2 lit quand la colonne est vide : ParametreEdition.LibelleDocument, :258-266). Tables aux types de RIG_DEV : INFO_DESTINATAIRE (AjouterAdresse, DemandeEdition.cs:2437-2457),
-- BODACC et BODACC_RCS_XML (ActionRcs.AddBodaccDCA, ActionRcs.cs:257-333). v2.BODACC : PROC_FIBEN, PROC_GESTBOD, PROC_SDEMATJUD et
-- PROC_SURVBOD (joues APRES ce jeu) la creent, si elle manque, sur une cle de banc BDCCR_ID_BDCCR qu'ils remplissent eux-memes ; ce jeu,
-- joue le premier, la cree a leur forme, BDCCR_ID_BDCRC (la cle de RIG_DEV) en colonne, et donne a BDCCR_ID_BDCCR une valeur par defaut
-- (sequence du banc) : une annonce ecrite par la V3, qui ne connait que BDCCR_ID_BDCRC, y entre comme dans RIG_DEV.
IF OBJECT_ID(N'v2.SEQ_BANC_BODACC') IS NULL EXEC sp_executesql N'CREATE SEQUENCE v2.SEQ_BANC_BODACC AS int START WITH 2604001';
IF OBJECT_ID(N'v2.BODACC') IS NULL
    CREATE TABLE v2.BODACC (BDCCR_ID_BDCCR int NOT NULL CONSTRAINT DF_BANC_BODACC_ID DEFAULT (NEXT VALUE FOR v2.SEQ_BANC_BODACC) PRIMARY KEY,
        BDCCR_TYPE_BODACC varchar(5) NULL, BDCCR_DATE_PUBLICITE datetime NULL, BDCCR_COUT_BODACC float NULL, BDCCR_TYPE_ANNONCE varchar(1) NULL);
IF COL_LENGTH('v2.BODACC', 'BDCCR_ID_BDCRC') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_ID_BDCRC int NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_MONNAIE') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_MONNAIE varchar(3) NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_TARIF_BO_APPLIQUE') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_TARIF_BO_APPLIQUE varchar(10) NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_ETAT_BODACC') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_ETAT_BODACC varchar(2) NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_BODACC_PREALABLE') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_BODACC_PREALABLE bit NOT NULL DEFAULT (0);
IF COL_LENGTH('v2.BODACC', 'BDCCR_ETAT_ELECT') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_ETAT_ELECT bit NOT NULL DEFAULT (0);
IF COL_LENGTH('v2.BODACC', 'BDCCR_AP_SUR_NI') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_AP_SUR_NI bit NOT NULL DEFAULT (0);
IF COL_LENGTH('v2.BODACC', 'BDCCR_CONTROLE_QUALITE_VERIFIE') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_CONTROLE_QUALITE_VERIFIE bit NOT NULL DEFAULT (0);
IF OBJECT_ID(N'v2.BODACC_RCS_XML') IS NULL
    CREATE TABLE v2.BODACC_RCS_XML (BDCRCX_ID_BDCRCX int IDENTITY NOT NULL PRIMARY KEY, BDCRCX_ID_BDCRC int NOT NULL,
        BDCRCX_STATUT_RCS varchar(1) NULL, BDCRCX_DENOMINATION_USAGE varchar(200) NULL, BDCRCX_FORME_JURIDIQUE_UTI varchar(10) NULL,
        BDCRCX_VARIABLE bit NOT NULL DEFAULT (0), BDCRCX_SIGLE varchar(128) NULL, BDCRCX_ID_ADRBS_SP int NULL, BDCRCX_DESCRIPTIF varchar(max) NULL,
        BDCRCX_RADIATION bit NOT NULL DEFAULT (0), BDCRCX_OPPOSITIONS varchar(512) NULL, BDCRCX_BODACC_CATEGORIE varchar(5) NULL,
        BDCRCX_DATE_CLOTURE datetime NULL, BDCRCX_CODE_GREFFE varchar(4) NULL);
-- v2.INFO_DESTINATAIRE a la forme de PROC_RELANCEFILE.sql (joue apres, qui y pose ses lignes par identifiant), plus les colonnes ecrites.
IF OBJECT_ID(N'v2.INFO_DESTINATAIRE') IS NULL
    CREATE TABLE v2.INFO_DESTINATAIRE (INFDS_ID_INFDS int NOT NULL PRIMARY KEY, INFDS_ID_TRTED int NULL, INFDS_LOT_TRANSMIS bit NOT NULL DEFAULT 0);
IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_ID_ADRBS') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_ID_ADRBS int NULL;
IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_TRANSMISSION') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_TRANSMISSION varchar(3) NULL;
IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_NOM_DESTINATAIRE') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_NOM_DESTINATAIRE varchar(255) NULL;
IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_REFERENCES_CLIENT') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_REFERENCES_CLIENT varchar(100) NULL;
IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_FORMAT_NON_STRUCTURE') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_FORMAT_NON_STRUCTURE bit NOT NULL DEFAULT (0);
IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_BLOC_ADRESSE') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_BLOC_ADRESSE varchar(800) NULL;
IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_CLIENT') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_CLIENT bit NOT NULL DEFAULT (1);
IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_LOT_PRET') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_LOT_PRET bit NOT NULL DEFAULT (0);
IF COL_LENGTH('v2.INFO_DESTINATAIRE', 'INFDS_ID_CLIEN') IS NULL ALTER TABLE v2.INFO_DESTINATAIRE ADD INFDS_ID_CLIEN int NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LIBELLE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LIBELLE_SOURCE varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_PROCESSUS') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_PROCESSUS varchar(40) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_DOCUMENT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_DOCUMENT varchar(32) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_DESTINATAIRE varchar(16) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_BLOC_ADRESSE_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_BLOC_ADRESSE_DESTINATAIRE varchar(800) NULL;
-- Lot 47 (11/12/2026) : les deux cases que RIG_DEV laisse a son defaut ((0)) (DEMANDE_EDITION, bit NULL), ecrites a 0 par la V3.
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ENVOI_AU_COFFRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ENVOI_AU_COFFRE bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_MAIL_ENVOYE_VALIDATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_MAIL_ENVOYE_VALIDATION bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ID_INFDS') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ID_INFDS int NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_SOURCE varchar(32) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_SOURCE varchar(64) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_IMPRESSION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_IMPRESSION bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_PAPIER') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_PAPIER varchar(16) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LES_NUMEROS') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LES_NUMEROS varchar(128) NULL;
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_LIBELLE_DOCUMENT') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_LIBELLE_DOCUMENT varchar(255) NULL;
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_IMPRESSION') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_IMPRESSION bit NOT NULL DEFAULT (1);
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_TYPE_PAPIER') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_TYPE_PAPIER varchar(16) NULL;
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_NATURE_EDITION') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_NATURE_EDITION varchar(32) NULL;
IF COL_LENGTH('v2.CODE_EVENEMENT_RCS', 'R_CODEEVENEM_BODACC_CATEGORIE_PM') IS NULL ALTER TABLE v2.CODE_EVENEMENT_RCS ADD R_CODEEVENEM_BODACC_CATEGORIE_PM varchar(5) NULL;
IF COL_LENGTH('v2.CODE_TARIF_BODACC', 'R_CODETARIFB_MONNAIE') IS NULL ALTER TABLE v2.CODE_TARIF_BODACC ADD R_CODETARIFB_MONNAIE varchar(3) NULL;
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_DENOMINATION_USAGE') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_DENOMINATION_USAGE varchar(max) NULL;
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_SIGLE') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_SIGLE varchar(128) NULL;
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_CLOTURE_STATUTAIRE') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_CLOTURE_STATUTAIRE varchar(4) NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_DEROGATION_CLOTURE') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_DEROGATION_CLOTURE bit NULL;
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT c, 'Banc EcransGeneresBase lot 4 (plan-0b5d53ce)', v FROM (VALUES ('DCA_EDITION', '1'), ('DCA_IMP_BNUM', '1')) AS r (c, v)
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.c);

-- ETA (2601007), B1, SARL a DCA obligatoire (forme SARL26O), cloture statutaire 31/12 : son exercice 2601141 du 30/06/2025, non depose,
-- de type 2 et sans derogation, est clos HORS de la date statutaire -- la lettre d'avertissement (Exercice.ErreurDateCloture, Exercice.cs:
-- 481-509 ; ExerciceDca.LettreAvertissement, ExerciceDca.cs:56). Limite de depot nulle : hors des relances (LecteurRelancesComptesAnnuels).
-- ALPHA (2601001) et ETA ont leur siege (etablissement SPM) : l'adresse du siege de l'annonce BODACC (BDCRCX_ID_ADRBS_SP, ActionRcs.cs:326).
SET IDENTITY_INSERT rec.Adresse ON;
INSERT INTO rec.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, EtatInfo, TypeSpecial, ValeurSpecial, SuiteAdresse) VALUES
    (2603507, '7', NULL, NULL, 'rue Eta', '38100', 'GRENOBLE', 'FRA', 'C', NULL, NULL, 'Bâtiment B');
SET IDENTITY_INSERT rec.Adresse OFF;
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire, IdAdresse) VALUES
    (2601007, '526010007', '', N'DCA26 ETA SARL', 'C', 0, 2603507);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
VALUES (2601007, 2601007, 'B1', '2001B26007', '526010007', '20010101', 'C', 0, 0, '20010101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
-- Lot 19 du plan-0b5d53ce : recu_prov, le recu de l encaissement (PROC_FACTURE.cs:313, CreateDemandeEditionByParametreGeneration(...,
-- "recu_prov", "Reçu de provision", "ENCAISSEMENT", ...)), aux colonnes de RIG_DEV (PARAMETRE_EDITION, lu le 04/12/2026 : libelle
-- « Recu de provision », FUSION_RIG, maquette LOT2_RECU, processus EDIT_RECU, source ENCAISSEMENT, impression 1, recto verso 0,
-- affiche avant impression 1 -- l'UPDATE qui suit l'insertion commune, qui la pose a 0).
EXEC sp_executesql N'
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE) VALUES
    (2603801, 2603501, 2601001, ''SPM''), (2603807, 2603507, 2601007, ''SPM'');
IF NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = ''SARL26O'')
    INSERT INTO ref.FormeJuridique (Code, TypeBeneficiaire, DcaObligatoire) VALUES (''SARL26O'', NULL, ''1'');
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_FORME_JURIDIQUE_UTI, INSPM_DENOMINATION_USAGE, INSPM_SIGLE, INSPM_CLOTURE_STATUTAIRE) VALUES
    (2601007, ''SARL26O'', ''DCA26 ETA SARL'', ''ETA'', ''3112'');
UPDATE v2.INSCRIT_PM SET INSPM_DENOMINATION_USAGE = ''DCA26 EPSILON SAS'' WHERE INSPM_ID_DSRCS = 2601005;
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DSRCS, EXRCC_NUM_ORDRE, EXRCC_TYPE_EXERCICE, EXRCC_DEPOSE, EXRCC_ETAT_DCA,
    EXRCC_ETAT_INFO, EXRCC_ID_DLGRC, EXRCC_ID_DMND_RECLA, EXRCC_DEROGATION_CLOTURE) VALUES
    (2601141, ''20250630'', 2601007, 1, ''2'', 0, ''00'', ''1'', NULL, NULL, 0);
UPDATE v2.CODE_EVENEMENT_RCS SET R_CODEEVENEM_BODACC_CATEGORIE_PM = ''DCA'' WHERE R_CODEEVENEM_VALEUR = ''DCA'';
UPDATE v2.CODE_TARIF_BODACC SET R_CODETARIFB_MONNAIE = ''EUR'' WHERE R_CODETARIFB_VALEUR = ''6'';
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_TYPE_GENERATION, PRMED_CODE_MAQUETTE,
    PRMED_CODE_PROCESSUS, PRMED_IMPRESSION, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_RECTO_VERSO, PRMED_TYPE_PAPIER, PRMED_CODE_ENTITE_SOURCE,
    PRMED_NATURE_EDITION)
SELECT v.c, v.l, v.d, v.t, v.m, v.p, v.i, 0, v.rv, v.pa, v.s, v.n
FROM (VALUES
    (''LOT2_ENVOI_FORMA_RCS'', ''lettre d''''envoi formalité RCS'', ''lettre d''''envoi formalité RCS'', ''FUSION_RIG'', ''LOT2_ENVOI_FORMA_RCS'', ''EFORMA_LOT2'', 1, 0, NULL, ''DOSSIER_RCS'', NULL),
    (''DCA_FACTURE_DCA'', ''Facture pour impression en mode LOT2 du DCA'', ''Facture'', ''RIG_LOT_UN'', ''FACT_3_IMP'', ''FACT'', 1, 1, NULL, NULL, NULL),
    (''LOT2_CDCA_CERTIF_DEP'', ''Certificat de dépôt des comptes'', ''Certificat de dépôt des comptes'', ''FUSION_RIG'', ''LOT2_CDCA_CERTIF_DEP'', ''CDAS_LOT2'', 1, 1, ''SECURISE'', ''DOSSIER_RCS'', NULL),
    (''LOT1_AMCLOT2_1_IMP'', ''Courrier relatif à la clôture'', ''Courrier relatif à la clôture'', ''RIG_LOT_UN'', ''AMCLOT2_1_IMP'', ''AMCLOT2'', 1, 0, NULL, NULL, NULL),
    (''LOT1_CDCA_2_IMP'', ''Bordereau de numérisation'', ''Bordereau de numérisation'', ''BORDEREAU'', ''CDCA_2_IMP'', ''CDCA'', 1, 0, NULL, NULL, NULL),
    (''BDX_MANDA_DCA'', ''Bordereau du mandataire DCA'', ''Bordereau du mandataire'', ''BORDEREAU'', ''CDCA_2_IMP'', ''CDCA_LOT2'', 1, 0, NULL, NULL, NULL),
    (''recu_prov'', ''Recu de provision'', ''Reçu de provision'', ''FUSION_RIG'', ''LOT2_RECU'', ''EDIT_RECU'', 1, 0, NULL, ''ENCAISSEMENT'', NULL)
) AS v (c, l, d, t, m, p, i, rv, pa, s, n)
WHERE NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION AS x WHERE x.PRMED_CODE = v.c);
UPDATE v2.PARAMETRE_EDITION SET PRMED_AFFICHER_AVANT_IMPRESSION = 1 WHERE PRMED_CODE = ''recu_prov'';';

-- ============================================================ LA FACTURE DU DEPOT, CONTROLE FINAL DU LOT 3 (plan-0b5d53ce, 03/12/2026)
-- Identifiants 2 606 xxx (les 2 601 008 a 2 601 013 sont pris par les jeux d'autres lots en cours). Tarifs de RIG_DEV (lus le 03/12/2026) :
-- les relances 26-RCSDCA1 et 26-RCSDCA2 et le refus 26-RCDCARET sont des titres a 0 sans composition ; 804 (lettre simple 100 a 250 g)
-- 5,15 HT depuis le 07/01/2021 ; correspondances 21 -> 24 -> 26 de leurs regroupements R-RCSDCA1, R-RCSDCA2, R-RCDCARET (periodes 5, 6).
--   THETA 2606001 : exercice du 31/12/2025 non depose, diligence SDCA 2606201 relancee deux fois (ordres 1 et 2, lettres simples, non
--     facturees) ; le greffe facture les relances (SDCA_FACTURER_RELANCE = 1, ETP_EXERCICES.cs:526-544) ; un refus de DCA non facture
--     (RECLAMATION_REFUS_A_FACTURER, etat O, lettre simple). La diligence garde son etat de relance 1 et n'a pas d'action : hors des ecrans
--     des relances et des injonctions, comme celles du jeu ci-dessus.
--   IOTA 2606002 : siege 2606502 « 9 rue Iota 38000 GRENOBLE » ; un client divers EN SOMMEIL « dca26 iota s.a.r.l. », adresse « 9, RUE
--     IOTA 38000 Grenoble » sur une AUTRE adresse de base (2606512) : pas de rapprochement exact (GetClientTypeClientAutreQueC), le repli
--     normalise de RIG v2 le reprend (GetClientDiversNormalise, Client.cs:494-502) et le remet en activite (:505-506).
--   KAPPA 2606003 : siege 2606503 ; le seul client de memes civilite, nom et adresse est le compte d'attente 99999999 : RIG v2 l'exclut
--     (Client.cs:236), un client divers est cree.
IF OBJECT_ID(N'v2.RECLAMATION_REFUS_A_FACTURER') IS NULL
    CREATE TABLE v2.RECLAMATION_REFUS_A_FACTURER (RRAFA_ID_RRAFA int IDENTITY (1, 1) NOT NULL PRIMARY KEY, RRAFA_DATE_CREATION datetime NOT NULL,
        RRAFA_ID_DSRCS int NULL, RRAFA_ID_DMND int NOT NULL, RRAFA_ID_EXRCC int NULL, RRAFA_CODE_PROSS varchar(40) NULL, RRAFA_CODE_ETAT varchar(1) NULL,
        RRAFA_NUMERO_FACTURE varchar(25) NULL, RRAFA_ID_NINSC int NULL, RRAFA_MODE_ENVOI varchar(4) NOT NULL);
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT 'SDCA_FACTURER_RELANCE', 'Banc EcransGeneresBase lot 3 (plan-0b5d53ce)', '1'
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = 'SDCA_FACTURER_RELANCE');
SET IDENTITY_INSERT rec.Adresse ON;
INSERT INTO rec.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, EtatInfo, TypeSpecial, ValeurSpecial) VALUES
    (2606501, '1', NULL, NULL, 'rue Theta', '38000', 'GRENOBLE', 'FRA', 'C', NULL, NULL),
    (2606502, '9', NULL, NULL, 'rue Iota', '38000', 'GRENOBLE', 'FRA', 'C', NULL, NULL),
    (2606503, '3', NULL, NULL, 'rue Kappa', '38000', 'GRENOBLE', 'FRA', 'C', NULL, NULL),
    (2606512, '9', NULL, NULL, 'RUE IOTA', '38000', 'Grenoble', 'FRA', 'C', NULL, NULL);
SET IDENTITY_INSERT rec.Adresse OFF;
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire, IdAdresse) VALUES
    (2606001, '526066001', '', N'DCA26 THETA SARL', 'C', 0, 2606501), (2606002, '526066002', '', N'DCA26 IOTA SARL', 'C', 0, 2606502),
    (2606003, '526066003', '', N'DCA26 KAPPA SARL', 'C', 0, 2606503);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', v.Numero, v.Siren, '20010101', 'C', 0, 0, '20010101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0
FROM (VALUES (2606001, '2001B26601', '526066001'), (2606002, '2001B26602', '526066002'), (2606003, '2001B26603', '526066003')) AS v (Id, Numero, Siren);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, Statut, ModePaiement, AssujettiTva, ReleveFacture, EstComptePc, EstCompteWeb) VALUES
    (2606602, 'DI02606602', '41100100', 'dca26 iota s.a.r.l.', NULL, 'D', 'PM', 'S', 'CH', 1, 0, 0, 0),
    (2606603, 'ATTENTE26', '99999999', 'DCA26 KAPPA SARL', NULL, 'D', 'PM', 'A', 'CH', 1, 0, 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
SET IDENTITY_INSERT rec.ClientAdresse ON;
INSERT INTO rec.ClientAdresse (Id, IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, TypeAdresse, Pays, IdAdresse) VALUES
    (2606702, 2606602, '9, RUE IOTA', NULL, '38000', 'Grenoble', 1, 'P', 'FRA', 2606512),
    (2606703, 2606603, '3 rue Kappa', NULL, '38000', 'GRENOBLE', 1, 'P', 'FRA', 2606503);
SET IDENTITY_INSERT rec.ClientAdresse OFF;
SET IDENTITY_INSERT v2.RECLAMATION_REFUS_A_FACTURER ON;
INSERT INTO v2.RECLAMATION_REFUS_A_FACTURER (RRAFA_ID_RRAFA, RRAFA_DATE_CREATION, RRAFA_ID_DSRCS, RRAFA_ID_DMND, RRAFA_ID_EXRCC, RRAFA_CODE_PROSS,
    RRAFA_CODE_ETAT, RRAFA_NUMERO_FACTURE, RRAFA_ID_NINSC, RRAFA_MODE_ENVOI) VALUES
    (2606301, '20260601', 2606001, 2606901, NULL, 'DCA', 'O', NULL, NULL, 'LS');
SET IDENTITY_INSERT v2.RECLAMATION_REFUS_A_FACTURER OFF;
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES
    (2606201, NULL, ''SDCA'', ''1'', ''1''); SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance, EstFacturee) VALUES
    (2606251, 2606201, 1, ''20260415'', NULL, ''S'', 0), (2606252, 2606201, 2, ''20260515'', NULL, ''S'', 0); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DSRCS, EXRCC_NUM_ORDRE, EXRCC_TYPE_EXERCICE, EXRCC_DEPOSE, EXRCC_ETAT_DCA,
    EXRCC_ETAT_INFO, EXRCC_ID_DLGRC, EXRCC_ID_DMND_RECLA) VALUES
    (2606101, ''20251231'', 2606001, 1, ''2'', 0, ''00'', ''1'', 2606201, NULL);
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (2606121, ''26-RCSDCA1'', ''Relance n° 1 pour non dépôt des comptes annuels'', 0, ''TI'', ''20250101'', ''A'', ''26-RCSDCA1'', 2300191),
    (2606122, ''26-RCSDCA2'', ''Relance n° 2 pour non dépôt des comptes annuels'', 0, ''TI'', ''20250101'', ''A'', ''26-RCSDCA2'', 2300191),
    (2606123, ''26-RCDCARET'', ''Refus d''''un dépôt des comptes annuels'', 0, ''TI'', ''20250101'', ''A'', ''26-RCDCARET'', 2300191),
    (2606124, ''804'', ''Lettre simple 100g < x < 250g'', 5.15, ''PR'', ''20210107'', ''A'', ''804'', 2300191);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (2606401, ''21-RCSDCA1'', ''24-RCSDCA1'', ''20240501'', ''R-RCSDCA1'', 5), (2606402, ''24-RCSDCA1'', ''26-RCSDCA1'', ''20260302'', ''R-RCSDCA1'', 6),
    (2606403, ''21-RCSDCA2'', ''24-RCSDCA2'', ''20240501'', ''R-RCSDCA2'', 5), (2606404, ''24-RCSDCA2'', ''26-RCSDCA2'', ''20260302'', ''R-RCSDCA2'', 6),
    (2606405, ''21-RCDCARET'', ''24-RCDCARET'', ''20240501'', ''R-RCDCARET'', 5), (2606406, ''24-RCDCARET'', ''26-RCDCARET'', ''20260302'', ''R-RCDCARET'', 6);';

-- ============================================================ LECTURE DU TABLEAU ET REFUS NON FACTURES (2e controle final du lot 3, 03/12/2026)
--   LAMBDA 2606004 : le meme cas que THETA (exercice du 31/12/2025, diligence SDCA 2606204 relancee deux fois, un refus de DCA non
--     facture en lettre simple) : « Vérifier » puis « Créer » avec les lignes que « Vérifier » a posees (blocs 28 et 29).
--   MU 2606005 : les refus non factures du dossier ET les reclamations faites sur eux (DossierRCS.RefusNonFactures, DossierRCS.cs:1755-1758) :
--     refus 2606320 (lettre simple) et sa reclamation 2606321 (lettre simple) sur la demande 2606920 ; refus 2606322 (dematerialise) et
--     sa reclamation 2606323 (dematerialisee) sur la demande 2606922, venue de l'INPI (DEMAT_DCA, emetteur INPI : DematDCA.IsInpi) ; ECARTES
--     (jumeaux) : le refus 2606324 deja facture (26-000099) et la reclamation 2606325 sur sa demande 2606924.
--   Tarifs de RIG_DEV (SQL-DEV\DEV, lus le 03/12/2026) : 26-RCDCAREC (ARTCL_ID 7675, titre a 0, regroupement R-RCDCAREC 21 -> 24 -> 26,
--     periodes 5 et 6) ; 26-REFX (7700) et 26-REF4 (7699, « Prov; sur ordonnance de référé 4 parties ») -- un X dans le code, un « ; »
--     dans le libelle (blocs 30 et 31).
SET IDENTITY_INSERT rec.Adresse ON;
INSERT INTO rec.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, EtatInfo, TypeSpecial, ValeurSpecial) VALUES
    (2606504, '4', NULL, NULL, 'rue Lambda', '38000', 'GRENOBLE', 'FRA', 'C', NULL, NULL),
    (2606505, '5', NULL, NULL, 'rue Mu', '38000', 'GRENOBLE', 'FRA', 'C', NULL, NULL);
SET IDENTITY_INSERT rec.Adresse OFF;
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire, IdAdresse) VALUES
    (2606004, '526066004', '', N'DCA26 LAMBDA SARL', 'C', 0, 2606504), (2606005, '526066005', '', N'DCA26 MU SARL', 'C', 0, 2606505);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', v.Numero, v.Siren, '20010101', 'C', 0, 0, '20010101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0
FROM (VALUES (2606004, '2001B26604', '526066004'), (2606005, '2001B26605', '526066005')) AS v (Id, Numero, Siren);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT v2.RECLAMATION_REFUS_A_FACTURER ON;
INSERT INTO v2.RECLAMATION_REFUS_A_FACTURER (RRAFA_ID_RRAFA, RRAFA_DATE_CREATION, RRAFA_ID_DSRCS, RRAFA_ID_DMND, RRAFA_ID_EXRCC, RRAFA_CODE_PROSS,
    RRAFA_CODE_ETAT, RRAFA_NUMERO_FACTURE, RRAFA_ID_NINSC, RRAFA_MODE_ENVOI) VALUES
    (2606310, '20260601', 2606004, 2606910, NULL, 'DCA', 'O', NULL, NULL, 'LS'),
    (2606320, '20260601', 2606005, 2606920, NULL, 'DCA', 'O', NULL, NULL, 'LS'),
    (2606321, '20260610', 2606005, 2606920, NULL, 'DCA', 'N', NULL, NULL, 'LS'),
    (2606322, '20260701', 2606005, 2606922, NULL, 'DCA', 'O', NULL, NULL, 'D'),
    (2606323, '20260705', 2606005, 2606922, NULL, 'DCA', 'N', NULL, NULL, 'D'),
    (2606324, '20260301', 2606005, 2606924, NULL, 'DCA', 'O', '26-000099', NULL, 'LS'),
    (2606325, '20260305', 2606005, 2606924, NULL, 'DCA', 'N', NULL, NULL, 'LS');
SET IDENTITY_INSERT v2.RECLAMATION_REFUS_A_FACTURER OFF;
IF COL_LENGTH('v2.DEMAT_DCA', 'DMTDCA_DEPOT_EMETTEUR') IS NULL ALTER TABLE v2.DEMAT_DCA ADD DMTDCA_DEPOT_EMETTEUR varchar(8) NULL;
EXEC sp_executesql N'
INSERT INTO v2.DEMAT_DCA (DMTDCA_ID_DMTDCA, DMTDCA_ID_DMND, DMTDCA_ORIGINE, DMTDCA_DEPOT_EMETTEUR) VALUES (2606951, 2606922, ''INPI_DCA'', ''INPI'');
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES
    (2606204, NULL, ''SDCA'', ''1'', ''1''); SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance, EstFacturee) VALUES
    (2606253, 2606204, 1, ''20260415'', NULL, ''S'', 0), (2606254, 2606204, 2, ''20260515'', NULL, ''S'', 0); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DSRCS, EXRCC_NUM_ORDRE, EXRCC_TYPE_EXERCICE, EXRCC_DEPOSE, EXRCC_ETAT_DCA,
    EXRCC_ETAT_INFO, EXRCC_ID_DLGRC, EXRCC_ID_DMND_RECLA) VALUES
    (2606104, ''20251231'', 2606004, 1, ''2'', 0, ''00'', ''1'', 2606204, NULL);
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (2606125, ''26-RCDCAREC'', ''Réclamation sur un dépôt des comptes annuels'', 0, ''TI'', ''20250101'', ''A'', ''26-RCDCAREC'', 2300191),
    (2606126, ''26-REFX'', ''Partie supplémentaire ordonnance de référé'', 0, ''TI'', ''20250101'', ''A'', ''26-REFX'', 2300191),
    (2606127, ''26-REF4'', ''Prov; sur ordonnance de référé 4 parties'', 0, ''TI'', ''20250101'', ''A'', ''26-REF4'', 2300191);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (2606407, ''21-RCDCAREC'', ''24-RCDCAREC'', ''20240501'', ''R-RCDCAREC'', 5), (2606408, ''24-RCDCAREC'', ''26-RCDCAREC'', ''20260302'', ''R-RCDCAREC'', 6);';

-- ============================================================ LES REFUS NON FACTURES COMME RIG v2 (3e controle final du lot 3, 03/12/2026)
--   NU 2606006 : un refus de DCA non facture (2606330, lettre simple) et la reclamation faite sur lui (2606331), sur la demande 2606930 ;
--     ECARTE (jumeau) : le refus 2606332 d'un autre processus (DAS), non facture -- RefusNonFactures ne prend que les refus du meme
--     processus (DossierRCS.cs:1757). Le DCA est valide case « Ajout frais refus » DECOCHEE : RIG v2 donne quand meme le numero de la
--     facture au refus et a sa reclamation (ETP_EXERCICES.cs:684-697), sans facturer leurs frais (bloc 33).
--   XI 2606007 : un refus de DCA non facture, dematerialise (2606340 : 26-RCDCARET seul) ; DCA a resultat confidentiel, case cochee :
--     l'article de depot joint aux frais des refus est 26-51 (PROC_DCA.cs:1927-1936, bloc 34).
SET IDENTITY_INSERT rec.Adresse ON;
INSERT INTO rec.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, EtatInfo, TypeSpecial, ValeurSpecial) VALUES
    (2606506, '6', NULL, NULL, 'rue Nu', '38000', 'GRENOBLE', 'FRA', 'C', NULL, NULL),
    (2606507, '7', NULL, NULL, 'rue Xi', '38000', 'GRENOBLE', 'FRA', 'C', NULL, NULL);
SET IDENTITY_INSERT rec.Adresse OFF;
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire, IdAdresse) VALUES
    (2606006, '526066006', '', N'DCA26 NU SARL', 'C', 0, 2606506), (2606007, '526066007', '', N'DCA26 XI SARL', 'C', 0, 2606507);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', v.Numero, v.Siren, '20010101', 'C', 0, 0, '20010101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0
FROM (VALUES (2606006, '2001B26606', '526066006'), (2606007, '2001B26607', '526066007')) AS v (Id, Numero, Siren);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT v2.RECLAMATION_REFUS_A_FACTURER ON;
INSERT INTO v2.RECLAMATION_REFUS_A_FACTURER (RRAFA_ID_RRAFA, RRAFA_DATE_CREATION, RRAFA_ID_DSRCS, RRAFA_ID_DMND, RRAFA_ID_EXRCC, RRAFA_CODE_PROSS,
    RRAFA_CODE_ETAT, RRAFA_NUMERO_FACTURE, RRAFA_ID_NINSC, RRAFA_MODE_ENVOI) VALUES
    (2606330, '20260601', 2606006, 2606930, NULL, 'DCA', 'O', NULL, NULL, 'LS'),
    (2606331, '20260610', 2606006, 2606930, NULL, 'DCA', 'N', NULL, NULL, 'LS'),
    (2606332, '20260615', 2606006, 2606932, NULL, 'DAS', 'O', NULL, NULL, 'LS'),
    (2606340, '20260701', 2606007, 2606940, NULL, 'DCA', 'O', NULL, NULL, 'D');
SET IDENTITY_INSERT v2.RECLAMATION_REFUS_A_FACTURER OFF;

-- ============================================================ LOT 5 DU PLAN-0b5d53ce (03/12/2026) : RECLAMATION, REFUS, DEMATERIALISE, SIREN
-- ReclamationRefusV2.cs et EcrivainComptesAnnuels.cs. Tables aux types de RIG_DEV (sys.columns de SQL-DEV\DEV, lu le 03/12/2026) :
-- EVENEMENT_ATTENDU, EVENEMENT_ATTENDU_DETAIL, MOTIF_EVENEMENT (identites), RECLAMATION_REFUS_A_FACTURER, CODE_MOTIF (les colonnes lues) ;
-- les colonnes de DEMAT_DCA, DEPOT_RCS et DEMANDE que le DCADEMAT, la presentation simplifiee et la decision ecrivent ou lisent ; les
-- parametres d'edition de la reclamation, du refus et des variantes INPI aux valeurs de RIG_DEV (PARAMETRE_EDITION, lu le 03/12/2026 : les
-- variantes _DEMAT ont les memes maquette, processus et libelle que celles du guichet). La lettre de reclamation d'un DCA DEMATERIALISE,
-- LOT1_ARECLAREJ_7_IMP (PROC_DCA.cs:1038, IsDemat ; maquette ARECLAREJ_7_IMP : EdiInpiFormalite.cs:100) -- reclamation du bloc 46c, lot 19 du
-- plan-d1e0a60a -- reprend les valeurs de LOT1_ARECLAREJ_6_IMP sauf la maquette : sa ligne de RIG_DEV n'a pas ete relue (lecture SQL de
-- RIG_DEV refusee au terminal de l'agent le 19/12/2026).
-- Motifs : ceux de RIG_DEV ouverts au DCA (9LIB libre, INPMANQ piece manquante, 9PAYINPI reglement, RQUESTION non utilisable en saisie,
-- IN15J ouvert au refus seulement). Reglages : DCA_GENERE_FACTURE_REFUS 0, DCA_LRAR_REFUS 0, DCA_COURRIER_REFUS_DIFFERE 0,
-- DCADEMAT_PJ_MANQUANTE_BLOQUANT 1, MANQUE_PJ_DCA_INPI_BLOQUANTE 0 (RIG_DEV, PARAMETRAGE, lu le 03/12/2026).
-- Dossiers (B1, personnes morales) :
--   2601008 THETA  : sans exercice -- la reclamation (bloc 40), puis sa reponse (blocs 41, 42) ;
--   2601009 IOTA   : sans exercice -- le refus (bloc 44) ;
--   2601010 KAPPA  : demande DCADEMAT 2605101 (flux INPI 2605201 du 31/12/2025, bilan confidentiel, SANS declaration de confidentialite) ;
--                   comme tout flux INPI que RIG v2 ecrit, sa cloture n'est QUE dans le JSON INPI (DMTDCA_XMLT) : DMTDCA_DATE_CLOTURE vide
--                   (FluxGeneriqueDca._CreerInpiDematDca ; lot 19 du plan-d1e0a60a, la reclamation du bloc 46c) ;
--   2601011 LAMBDA : demande DCADEMAT 2605102 (flux INPI 2605202 du 31/12/2025, bilan confidentiel, toutes ses pieces), SANS affaire
--                   comme une demande posee par son flux (Demande.CreateDemandeAutomate) : le depot la cree (Demande._loadAffaire) ;
--   2601012 MU     : RADIE le 30/06/2026 -- l'avertissement (blocs 48, 49) ;
--   2601013 NU     : sans exercice -- la presentation simplifiee (bloc 50) et les comptes consolides (bloc 51).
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
IF COL_LENGTH('v2.DEMAT_DCA', 'DMTDCA_DEPOT_EMETTEUR') IS NULL ALTER TABLE v2.DEMAT_DCA ADD DMTDCA_DEPOT_EMETTEUR varchar(8) NULL;
IF COL_LENGTH('v2.DEMAT_DCA', 'DMTDCA_CONFIDENTIALITE') IS NULL ALTER TABLE v2.DEMAT_DCA ADD DMTDCA_CONFIDENTIALITE bit NULL;
IF COL_LENGTH('v2.DEMAT_DCA', 'DMTDCA_RESULTAT_CONFI') IS NULL ALTER TABLE v2.DEMAT_DCA ADD DMTDCA_RESULTAT_CONFI bit NULL;
IF COL_LENGTH('v2.DEMAT_DCA', 'DMTDCA_PRESENTATION_SIMPLIFIEE') IS NULL ALTER TABLE v2.DEMAT_DCA ADD DMTDCA_PRESENTATION_SIMPLIFIEE bit NULL;
IF COL_LENGTH('v2.DEMAT_DCA', 'DMTDCA_NOM_FICHIER') IS NULL ALTER TABLE v2.DEMAT_DCA ADD DMTDCA_NOM_FICHIER varchar(128) NULL;
IF COL_LENGTH('v2.DEMAT_DCA', 'DMTDCA_NOM_FICHIER_DECLA_CONFI') IS NULL ALTER TABLE v2.DEMAT_DCA ADD DMTDCA_NOM_FICHIER_DECLA_CONFI varchar(128) NULL;
IF COL_LENGTH('v2.DEMAT_DCA', 'DMTDCA_NOM_FICHIER_RESULTAT_CONFI') IS NULL ALTER TABLE v2.DEMAT_DCA ADD DMTDCA_NOM_FICHIER_RESULTAT_CONFI varchar(128) NULL;
IF COL_LENGTH('v2.DEMAT_DCA', 'DMTDCA_NOM_FICHIER_PRESENTATION_SIMPLIFIEE') IS NULL ALTER TABLE v2.DEMAT_DCA ADD DMTDCA_NOM_FICHIER_PRESENTATION_SIMPLIFIEE varchar(128) NULL;
IF COL_LENGTH('v2.DEMAT_DCA', 'DMTDCA_ARCHIVAGE_ETAT') IS NULL ALTER TABLE v2.DEMAT_DCA ADD DMTDCA_ARCHIVAGE_ETAT varchar(2) NULL;
IF COL_LENGTH('v2.DEMAT_DCA', 'DMTDCA_TYPE_COMPTE') IS NULL ALTER TABLE v2.DEMAT_DCA ADD DMTDCA_TYPE_COMPTE varchar(5) NULL;
IF COL_LENGTH('v2.DEMAT_DCA', 'DMTDCA_XMLT') IS NULL ALTER TABLE v2.DEMAT_DCA ADD DMTDCA_XMLT nvarchar(max) NULL;
IF COL_LENGTH('v2.DEPOT_RCS', 'DPTRC_PRESENTATION_SIMPLIFIEE') IS NULL ALTER TABLE v2.DEPOT_RCS ADD DPTRC_PRESENTATION_SIMPLIFIEE bit NULL;
IF COL_LENGTH('v2.DEPOT_RCS', 'DPTRC_ID_DMTDCA') IS NULL ALTER TABLE v2.DEPOT_RCS ADD DPTRC_ID_DMTDCA int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_TEXTE_PARAMETRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_TEXTE_PARAMETRE varchar(4000) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_FACTURE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_FACTURE bit NULL;
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT c, 'Banc EcransGeneresBase lot 5 (plan-0b5d53ce)', v FROM (VALUES ('DCA_GENERE_FACTURE_REFUS', '0'), ('DCA_LRAR_REFUS', '0'),
    ('DCA_COURRIER_REFUS_DIFFERE', '0'), ('DCADEMAT_PJ_MANQUANTE_BLOQUANT', '1'), ('MANQUE_PJ_DCA_INPI_BLOQUANTE', '0'),
    ('SURV_NO_FACT_BY_TYPE_DEC', '0')) AS r (c, v)
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.c);
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire, IdAdresse) VALUES
    (2601008, '526010008', '', N'DCA26 THETA SAS', 'C', 0, 2603501), (2601009, '526010009', '', N'DCA26 IOTA SAS', 'C', 0, 2603501),
    (2601010, '526010010', '', N'DCA26 KAPPA SAS', 'C', 0, 2603501), (2601011, '526010011', '', N'DCA26 LAMBDA SAS', 'C', 0, 2603501),
    (2601012, '526010012', '', N'DCA26 MU SAS', 'C', 0, 2603501), (2601013, '526010013', '', N'DCA26 NU SAS', 'C', 0, 2603501);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise, DateRadiation)
SELECT v.Id, v.Id, 'B1', '2001B26' + RIGHT(CAST(v.Id AS varchar(7)), 3), v.Siren, '20010101', 'C', 0, 0, '20010101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, v.Radie
FROM (VALUES (2601008, '526010008', NULL), (2601009, '526010009', NULL), (2601010, '526010010', NULL), (2601011, '526010011', NULL),
             (2601012, '526010012', CAST('20260630' AS date)), (2601013, '526010013', NULL)) AS v (Id, Siren, Radie);
SET IDENTITY_INSERT rec.DossierRcs OFF;
EXEC sp_executesql N'
INSERT INTO v2.CODE_MOTIF (R_CODEMOTIF_VALEUR, R_CODEMOTIF_LIBELLE_ECRAN, R_CODEMOTIF_DEVELOPPE_EDIT, R_CODEMOTIF_UTILISABLE_SAISIE,
    R_CODEMOTIF_DCA_RECL, R_CODEMOTIF_DCA_REF)
SELECT v.c, v.l, v.d, v.u, v.rc, v.rf FROM (VALUES
    (''9LIB'', ''motif à saisie libre'', NULL, 1, 1, 1),
    (''INPMANQ'', ''Pièce manquante, non valide,illisib'', ''Une pièce est manquante, non valide ou illisible.'', 1, 1, 1),
    (''9PAYINPI'', ''Un règlement de :'', ''Un règlement de :'', 1, 1, 1),
    (''IN15J'', ''Non réponse, Délai > 15 jours'', ''Non réponse dans le délai de 15 jours.'', 1, 0, 1),
    (''RQUESTION'', ''Précision démandée au Greffier'', NULL, 0, 1, 0)) AS v (c, l, d, u, rc, rf)
WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_MOTIF AS x WHERE x.R_CODEMOTIF_VALEUR = v.c);
INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION) VALUES (2605301, DATEADD(DAY, -100, @aujourdhui)), (2605302, DATEADD(DAY, -100, @aujourdhui));
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_ID_DSRCS, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_ID_AFFRE) VALUES
    (2605101, 2601010, ''D2605101'', ''Q'', ''DCADEMAT'', DATEADD(DAY, -100, @aujourdhui), 2605301),
    (2605102, 2601011, ''D2605102'', ''Q'', ''DCADEMAT'', DATEADD(DAY, -100, @aujourdhui), NULL);
INSERT INTO v2.DEMAT_DCA (DMTDCA_ID_DMTDCA, DMTDCA_ID_DMND, DMTDCA_ORIGINE, DMTDCA_EXERCICE_MILLESIME, DMTDCA_DATE_CLOTURE, DMTDCA_DEPOT_EMETTEUR,
    DMTDCA_CONFIDENTIALITE, DMTDCA_RESULTAT_CONFI, DMTDCA_PRESENTATION_SIMPLIFIEE, DMTDCA_NOM_FICHIER, DMTDCA_NOM_FICHIER_DECLA_CONFI, DMTDCA_TYPE_COMPTE,
    DMTDCA_XMLT) VALUES
    (2605201, 2605101, ''INPI_DCA'', ''2025'', NULL, ''INPI'', 1, 0, 0, ''bilan-kappa.pdf'', NULL, ''DCA'',
     N''{"annualAccount":{"siren":"526010010","companyName":"DCA26 KAPPA SAS","content":{"comptesAnnuels":{"dateCloture":"2025-12-31","niveauConfidentialite":1}}}}''),
    (2605202, 2605102, ''INPI_DCA'', ''2025'', ''20251231'', ''INPI'', 1, 0, 0, ''bilan-lambda.pdf'', ''confi-lambda.pdf'', ''DCA'', NULL);
IF NOT EXISTS (SELECT 1 FROM v2.CODE_EVENEMENT_RCS WHERE R_CODEEVENEM_VALEUR = ''DCACO'')
    INSERT INTO v2.CODE_EVENEMENT_RCS (R_CODEEVENEM_VALEUR, R_CODEEVENEM_AMITEL) VALUES (''DCACO'', NULL);
UPDATE v2.CODE_EVENEMENT_RCS SET R_CODEEVENEM_BODACC_PM1 = ''C0331'', R_CODEEVENEM_BODACC_CATEGORIE_PM = ''DCA'' WHERE R_CODEEVENEM_VALEUR = ''DCACO'';
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_TYPE_GENERATION, PRMED_CODE_MAQUETTE,
    PRMED_CODE_PROCESSUS, PRMED_IMPRESSION, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_RECTO_VERSO, PRMED_TYPE_PAPIER, PRMED_CODE_ENTITE_SOURCE,
    PRMED_NATURE_EDITION)
SELECT v.c, v.l, v.d, v.t, v.m, v.p, 1, v.a, 0, NULL, v.s, v.n
FROM (VALUES
    (''LOT1_ARECLAREJ_6_IMP'', ''Lettre de réclamation DCA'', ''Lettre de réclamation DCA'', ''RIG_LOT_UN'', ''ARECLAREJ_6_IMP'', ''ARECLAREJ'', 1, NULL, ''RECLAMATION''),
    (''LOT1_ARECLAREJ_7_IMP'', ''Lettre de réclamation DCA'', ''Lettre de réclamation DCA'', ''RIG_LOT_UN'', ''ARECLAREJ_7_IMP'', ''ARECLAREJ'', 1, NULL, ''RECLAMATION''),
    (''LOT1_ARECLARET_8_IMP'', ''Courrier retour DCA'', ''Courrier retour DCA'', ''RIG_LOT_UN'', ''ARECLARET_8_IMP'', ''ARECLARET'', 1, NULL, ''REFUS''),
    (''LOT2_ENVOI_FORMA_RCS_DEMAT'', ''lettre d''''envoi formalité RCS'', ''lettre d''''envoi formalité RCS'', ''FUSION_RIG'', ''LOT2_ENVOI_FORMA_RCS'', ''EFORMA_LOT2'', 0, ''DOSSIER_RCS'', NULL),
    (''DCA_FACTURE_DCA_DEMAT'', ''Facture pour impression en mode LOT2 du DCA'', ''Facture'', ''RIG_LOT_UN'', ''FACT_3_IMP'', ''FACT'', 1, NULL, NULL),
    (''LOT2_CDCA_CERTIF_DEP_DEMAT'', ''Certificat de dépôt des comptes'', ''Certificat de dépôt des comptes'', ''FUSION_RIG'', ''LOT2_CDCA_CERTIF_DEP'', ''CDAS_LOT2'', 1, ''DOSSIER_RCS'', NULL)
) AS v (c, l, d, t, m, p, a, s, n)
WHERE NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION AS x WHERE x.PRMED_CODE = v.c);', N'@aujourdhui datetime', @aujourdhui = @aujourdhui;
-- Lot 5 du plan-0b5d53ce (03/12/2026), LE REFUS EN RECOMMANDE (DCA_LRAR_REFUS 1, pose par le bloc 52 de PROC_DCA.gestes, « reglage: ») :
-- la table des lettres recommandees aux colonnes de RIG v2 (Source\BaseDeDonnées\RigDatabase\dbo\Tables\LETTRE_RECOMMANDEE.sql, sans ses
-- cles etrangeres), le parametre d'edition LRAR_RCS (CreateDemandeEditionByParametreGeneration « LRAR_RCS », PROC_DCA.cs:1241 ; son
-- libelle et sa maquette sont ceux du jeu : RIG_DEV n'a pas pu etre relu, sqlcmd y est refuse depuis le 03/12/2026 12 h 40) et le siege
-- d'IOTA (l'etablissement referent dont la lettre porte l'adresse, PROC_DCA.cs:1245-1247).
IF OBJECT_ID('v2.LETTRE_RECOMMANDEE') IS NULL
    CREATE TABLE v2.LETTRE_RECOMMANDEE (
        LTREC_ID_ADRBS int NULL, LTREC_ID_DSRCS int NULL, LTREC_ID_NINSC int NULL, LTREC_ID_CLLCT int NULL, LTREC_NUM_RECOMMANDE varchar(18) NULL,
        LTREC_DATE datetime NULL, LTREC_CIVILITE varchar(7) NULL, LTREC_NOM varchar(70) NULL, LTREC_PRENOM varchar(35) NULL,
        LTREC_DENOMINATION varchar(70) NULL, LTREC_COMPLEMENT_NOM varchar(70) NULL, LTREC_REFERENCES_1 varchar(15) NULL,
        LTREC_REFERENCES_2 varchar(15) NULL, LTREC_REFERENCES_3 varchar(15) NULL, LTREC_AVEC_ACCUSE_RECEPTION bit NOT NULL DEFAULT (0),
        LTREC_TAUX_RECOMMANDATION varchar(2) NULL, LTREC_LETTRE bit NOT NULL DEFAULT (0), LTREC_CONTRE_REMBOURSEMENT money NULL,
        LTREC_ID_LTREC int IDENTITY(0, 1) NOT NULL PRIMARY KEY, LTREC_ID_ACTRC int NULL, LTREC_ID_BLRAR int NULL, LTREC_ID_PRMLI varchar(20) NULL,
        LTREC_DATE_RECEPTION datetime NULL, LTREC_ID_DMND int NULL, LTREC_ID_DMNED int NULL);
EXEC sp_executesql N'
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_TYPE_GENERATION, PRMED_CODE_MAQUETTE, PRMED_IMPRESSION)
SELECT ''LRAR_RCS'', N''Lettre recommandée avec AR (RCS)'', N''Lettre recommandée avec AR'', ''RIG_LOT_UN'', ''LRAR_RCS'', 1
WHERE NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''LRAR_RCS'');
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE) VALUES (2603809, 2603501, 2601009, ''SPM'');';
-- Le document produit d'une edition (lot 5 du plan-0b5d53ce : EditionsV2.DocumentAsync), colonne de RIG v2 (DEMANDE_EDITION.sql).
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NUM_DOCUMENT_EDITION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NUM_DOCUMENT_EDITION varchar(40) NULL;

-- ============================================================ LOT 5, 4e passage (03/12/2026) : LE DEPOT D'UN EXERCICE SOUS INJONCTION
-- (RegularisationInjonctionV2.cs ; ETP_EXERCICES.cs:132-137, 295-362, 548-600). Trois dossiers sous injonction de deposer, chacun avec sa
-- diligence SDCA, ses parametres (DILIGENCE_RCS_PARAMETRE), sa relance IDCA PORTANT une instance du code POP18 (PROC_DBE_INJ.sql : le
-- cabinet 1800051 du 15/01/2099, le juge 1800061 et le greffier 1800071), ses trois parties (demandeur sans adresse, le dossier au
-- siege 2603501, son dirigeant), sa decision d'injonction OPDCA18 :
--   2601014 OMICRON : retrait du role par ORDONNANCE (OPRET18, son evenement PRET18 porte l'article 26-2), appel a venir (cabinet
--                     1800051) -- dans le delai : ordonnance prevue a l'arrivee, appel RET / O, note, edition RET18, frais TARIFES ;
--   2601015 PI      : PV de non-depot (PVNON) -- hors delai : INJOKHD survenu (article 26-2), note « Dépôt des comptes du » ; avec
--                     SURV_NO_FACT_BY_TYPE_DEC = 1 (bloc 56) : l'article tarife de l'injonction (2601961) et 26-2 vont a la facture du DEPOT ;
--   2601016 RHO     : retrait par MENTION (RETMD18, article 26-141) -- evenement survenu, appel RET / MD, facture judiciaire EMISE.
-- Les tables que des jeux joues APRES celui-ci creent (EVENEMENT_PROCEDURE : PROC_DEP.sql ; CEP_ARTICLE : PROC_RETAUD.sql) le sont ici a
-- l'identique, leurs IF OBJECT_ID les sautent ensuite ; les colonnes lues sont ajoutees nullables, aux types de RIG_DEV.
IF OBJECT_ID(N'v2.EVENEMENT_PROCEDURE') IS NULL
    CREATE TABLE v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR int NOT NULL PRIMARY KEY, EVNPR_ID_INSTN int NULL, EVNPR_NUM_ORDRE smallint NULL,
        EVNPR_CODE_EVE_PRO varchar(10) NOT NULL, EVNPR_DATE datetime NULL, EVNPR_SURVENU bit NULL, EVNPR_DELAI_EXPIRE bit NULL);
IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_NUMERO_SOURCE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_TYPE_EVE_PRO') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_TYPE_EVE_PRO varchar(1) NULL;
IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_AVEC_PIECE_NUMERISE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_AVEC_PIECE_NUMERISE bit NULL;
IF OBJECT_ID(N'v2.CEP_ARTICLE') IS NULL
    CREATE TABLE v2.CEP_ARTICLE (CEPAR_ID_CEPAR int NOT NULL PRIMARY KEY, CEPAR_CODE_EVE_PRO varchar(10) NULL, CEPAR_CODE_ARTICLE varchar(20) NULL,
        CEPAR_NUM_ORDRE smallint NULL);
IF COL_LENGTH('v2.CEP_ARTICLE', 'CEPAR_TYPE_EP') IS NULL ALTER TABLE v2.CEP_ARTICLE ADD CEPAR_TYPE_EP varchar(1) NULL;
IF COL_LENGTH('v2.CEP_ARTICLE', 'CEPAR_NOMBRE') IS NULL ALTER TABLE v2.CEP_ARTICLE ADD CEPAR_NOMBRE varchar(100) NULL;
IF COL_LENGTH('v2.CEP_ARTICLE', 'CEPAR_CONDITION') IS NULL ALTER TABLE v2.CEP_ARTICLE ADD CEPAR_CONDITION varchar(250) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_AFFRE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_AFFRE int NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_SAISINE_GREFFE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_SAISINE_GREFFE datetime NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_NOTE_AUDIENCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NOTE_AUDIENCE varchar(max) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_JUG') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_JUG int NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_NUMERO_SOURCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_MNDTR_POS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_MNDTR_POS int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_MNDTR_PLAI') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_MNDTR_PLAI int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_CLIEN') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_CLIEN int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_NINSC') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_NINSC int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ADRESSE_MAIL') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ADRESSE_MAIL varchar(70) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_TELEPHONE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_TELEPHONE varchar(22) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_NUMERO_SOURCE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_AVEC_PIECE_NUMERISE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_AVEC_PIECE_NUMERISE bit NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_REFERENCES_CLIENT') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_REFERENCES_CLIENT varchar(100) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_COMMENTAIRE') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_COMMENTAIRE varchar(255) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_ALATTENTION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ALATTENTION varchar(100) NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_AVEC_PIECE_NUMERISE') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_AVEC_PIECE_NUMERISE bit NULL;
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire, IdAdresse) VALUES
    (2601014, '526010014', '', N'DCA26 OMICRON SAS', 'C', 0, 2603501), (2601015, '526010015', '', N'DCA26 PI SAS', 'C', 0, 2603501),
    (2601016, '526010016', '', N'DCA26 RHO SAS', 'C', 0, 2603501);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', '2001B26' + RIGHT(CAST(v.Id AS varchar(7)), 3), v.Siren, '20010101', 'C', 0, 0, '20010101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0
FROM (VALUES (2601014, '526010014'), (2601015, '526010015'), (2601016, '526010016')) AS v (Id, Siren);
SET IDENTITY_INSERT rec.DossierRcs OFF;
EXEC sp_executesql N'
-- ADCA : la diligence de la lettre d''avertissement, que le depot ecrit (EcrivainComptesAnnuels).
INSERT INTO rcs.NatureDiligence (Code) SELECT v.c FROM (VALUES (''ADCA''), (''SDBE''), (''SDCA'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.NatureDiligence AS x WHERE x.Code = v.c);
SET IDENTITY_INSERT rcs.ReglageDiligence ON; INSERT INTO rcs.ReglageDiligence (Id, NatureDiligence, CodeProcessus, Ordre, TypeParametre, Nom, Valeur, Niveau)
SELECT v.*, ''Nature'' FROM (VALUES
    (2601601, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''RetraitRoleOrdoDepot'', ''OPRET18''),
    (2601602, ''SDCA'', ''ISURV'', NULL, ''CritereMetier'', ''RetraitRoleMentionDepot'', ''RETMD18'')) AS v (Id, NatureDiligence, CodeProcessus, Ordre, TypeParametre, Nom, Valeur); SET IDENTITY_INSERT rcs.ReglageDiligence OFF;
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_ACCEPTE, R_TYPEDECISI_NATURE_DOC_GED,
    R_TYPEDECISI_TYPE_DEPOSANT_GED, R_TYPEDECISI_NOM_DEPOSANT_GED, R_TYPEDECISI_CODE_EVE_PRO, R_TYPEDECISI_PARAMETRE_EDITION, R_TYPEDECISI_AVEC_PIECE_NUMERISE)
    VALUES (''OPRET18'', ''Ordonnance retrait du role DCA lot 5'', 0, ''OPHP'', ''AUTRE'', ''Président'', ''PRET18'', ''RET18'', 1);
INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN)
SELECT v.c, v.l FROM (VALUES (''PRET18'', ''Retrait du role DCA lot 5''), (''RETMD18'', ''Retrait mention lot 5''),
                             (''INJOKHD'', ''Depot hors delai''), (''PVNON'', ''PV de non depot'')) AS v (c, l)
WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_EVE_PRO AS x WHERE x.R_CODEEVEPRO_VALEUR = v.c);
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION) VALUES (''RET18'', ''Ord. retrait du rôle injonction'', ''FUSION_RIG'');
INSERT INTO v2.CEP_ARTICLE (CEPAR_ID_CEPAR, CEPAR_CODE_EVE_PRO, CEPAR_TYPE_EP, CEPAR_CODE_ARTICLE, CEPAR_NOMBRE, CEPAR_CONDITION, CEPAR_NUM_ORDRE) VALUES
    (2601651, ''PRET18'', ''I'', ''26-2'', ''1'', NULL, 1), (2601652, ''RETMD18'', ''I'', ''26-141'', ''1'', NULL, 1),
    (2601653, ''INJOKHD'', ''I'', ''26-2'', ''1'', NULL, 2);
SET IDENTITY_INSERT rcs.ParametreDiligence ON; INSERT INTO rcs.ParametreDiligence (Id, RetraitRole, RetraitRoleMentionNpai, RetraitRoleMentionDepot,
    RetraitRoleOrdonnanceNpai, RetraitRoleOrdonnanceDepot, EstTarifee) VALUES
    (2601281, ''ORDO'', NULL, NULL, ''OPNPAI18'', ''OPRET18'', 0), (2601282, ''ORDO'', NULL, NULL, ''OPNPAI18'', ''OPRET18'', 0),
    (2601283, ''MENTION'', ''RETMD18'', ''RETMD18'', NULL, NULL, 0); SET IDENTITY_INSERT rcs.ParametreDiligence OFF;
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance, IdParametreDiligence) VALUES
    (2601204, NULL, ''SDCA'', ''1'', ''4'', 2601281), (2601205, NULL, ''SDCA'', ''1'', ''4'', 2601282), (2601206, NULL, ''SDCA'', ''1'', ''4'', 2601283); SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance, IdInstance) VALUES
    (2601254, 2601204, 2, ''20261001'', NULL, ''IDCA'', 2601901), (2601255, 2601205, 2, ''20261001'', NULL, ''IDCA'', 2601902),
    (2601256, 2601206, 2, ''20261001'', NULL, ''IDCA'', 2601903); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DSRCS, EXRCC_NUM_ORDRE, EXRCC_TYPE_EXERCICE, EXRCC_DEPOSE, EXRCC_ETAT_DCA,
    EXRCC_ETAT_INFO, EXRCC_ID_DLGRC, EXRCC_ID_DMND_RECLA) VALUES
    (2601171, ''20241231'', 2601014, 1, ''1'', 0, ''44'', ''1'', 2601204, NULL), (2601172, ''20241231'', 2601015, 1, ''1'', 0, ''44'', ''1'', 2601205, NULL),
    (2601173, ''20241231'', 2601016, 1, ''1'', 0, ''44'', ''1'', 2601206, NULL);
INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION) VALUES (2601951, ''20261001''), (2601952, ''20261001''), (2601953, ''20261001'');
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_ID_AFFRE, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_DATE_SAISINE_GREFFE, INSTN_CODE_AFFAIRE,
    INSTN_NATURE_AFFAIRE, INSTN_CODE_ACTE_PROCE, INSTN_NUMERO_SOURCE, INSTN_NOTE_AUDIENCE) VALUES
    (2601901, 2601951, ''2026OP90014'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # DCA26 OMICRON SAS'', ''20261001'', ''POP18'', ''OPIDC5'', ''SO8'',
     ''26019010-0000-0000-0000-000000000001'', NULL),
    (2601902, 2601952, ''2026OP90015'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # DCA26 PI SAS'', ''20261001'', ''POP18'', ''OPIDC5'', ''SO8'',
     ''26019020-0000-0000-0000-000000000002'', N''PV de non dépôt dressé''),
    (2601903, 2601953, ''2026OP90016'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # DCA26 RHO SAS'', ''20261001'', ''POP18'', ''OPIDC5'', ''SO8'',
     ''26019030-0000-0000-0000-000000000003'', NULL);
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_NOM, PRT_SIREN, PRT_QUALIF_PARTIE, PRT_ID_DSRCS,
    PRT_ID_RPRTR, PRT_ID_ADRBS)
SELECT 2601900 + 10 * (i.n - 1) + p.o, 2601900 + i.n, 1, p.civ, REPLACE(p.d, ''#'', i.nom), REPLACE(p.d, ''#'', i.nom), IIF(p.q = ''F'', i.siren, NULL), p.q,
       IIF(p.q = ''F'', i.dossier, NULL), IIF(p.q = ''F'', i.dossier, NULL), IIF(p.q = ''D'', NULL, 2603501)
FROM (VALUES (1, N''DCA26 OMICRON SAS'', ''526010014'', 2601014), (2, N''DCA26 PI SAS'', ''526010015'', 2601015), (3, N''DCA26 RHO SAS'', ''526010016'', 2601016))
     AS i (n, nom, siren, dossier)
CROSS JOIN (VALUES (1, ''D'', ''MR'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC''), (2, ''F'', ''PM'', N''#''), (3, ''I'', ''MR'', N''GERANT Paul''))
     AS p (o, q, civ, d);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_ID_JUG,
    DCJDC_ID_GRASS, DCJDC_SENS_GENERAL, DCJDC_NUMERO_SOURCE) VALUES
    (2601931, 2601901, 1, ''20261015'', ''20261015'', ''OPDCA18'', 1800061, 1800071, ''ACCTT'', ''26019310-0000-0000-0000-000000000001''),
    (2601932, 2601902, 1, ''20261015'', ''20261015'', ''OPDCA18'', 1800061, 1800071, ''ACCTT'', ''26019320-0000-0000-0000-000000000002''),
    (2601933, 2601903, 1, ''20261015'', ''20261015'', ''OPDCA18'', 1800061, 1800071, ''ACCTT'', ''26019330-0000-0000-0000-000000000003'');
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement, NoteAudience) VALUES
    (2601941, 2601901, 1, 1800051, ''CJ'', NULL), (2601942, 2601902, 1, 1800053, ''CJ'', NULL), (2601943, 2601903, 1, 1800051, ''CJ'', N''Appel du cabinet''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE,
    EVNPR_NUMERO_SOURCE) VALUES
    (2601921, 2601902, 1, ''PVNON'', ''20261020'', 1, 0, ''26019210-0000-0000-0000-000000000001'');
INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_ID_AFFRE, ARTUT_MONTANT_TTC, ARTUT_ID_CLIEN, ARTUT_CODE_ARTICLE, ARTUT_PRIX_UHT, ARTUT_QUANTITE,
    ARTUT_MONTANT_INPI, ARTUT_MONTANT_BODACC, ARTUT_MONTANT_AUTRE, ARTUT_DATE_CREATION, ARTUT_NUM_DEMANDE) VALUES
    (2601961, 2601952, 12.00, NULL, ''26-23'', 10.00, 1, 0, 0, 0, ''20261001'', ''D2690000015'');';

-- ============================================================ LE CLIENT PROPOSE (reprise Opus du lot 3, lot 47 du plan-0b5d53ce, 11/12/2026)
-- La liste de RIG v2 (OPE_FACTU_RCS.RefreshListeClient, :128-154 ; le premier est propose) : le client du dernier depot facture, le siege,
-- le PREMIER DIRIGEANT (AddClientSiegeEtPremierDirigeant, :309-330).
--   SIGMA 2601020 : ni siege adresse ni depot facture ; son dirigeant n° 1 est SUPPRIME (adresse 2603503 -- une regle qui ne lirait pas
--   DRGNT_SUPPRIME le proposerait), son n° 2 « MR SIGMAGERANT Sam » (patronyme et prenoms d'etat civil, sans nom ni prenom d'usage :
--   NomUsageOuNomPatro, PrenomUsageOuPrenoms, Divers\Metier.cs:329-334) a l'adresse 2603520 : le client divers propose.
--   TAU 2601021 : sans siege ; son DCA D2605103 valide, facture a L3CPT, SANS client d'expedition sur la demande ; ses editions : la
--   facture (L3CPT, imprimante « Production ») puis la lettre d'envoi (L3EXPE, sans imprimante). Le client d'expedition repris est le
--   destinataire de la PREMIERE edition dans l'ordre de Demande.DemandesEdition (DMNED_IMPRIMANTE, DMNED_NUM_ORDRE_GROUPE, DMNED_ID_DMNED,
--   Demande.cs:1894-1897) : L3EXPE (OPE_FACTU_RCS.cs:205-217). Une regle par seul identifiant prendrait la facture, au client facture :
--   aucun client d'expedition. Le depot de TAU est date du 15/05/2001 et sa facture comptabilisee : il n'entre dans aucune liste des
--   journees a comptabiliser (PROC_FIGER_EXP, lot 23) ni des periodes recentes.
SET IDENTITY_INSERT rec.Adresse ON;
INSERT INTO rec.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, EtatInfo, TypeSpecial, ValeurSpecial) VALUES
    (2603520, '20', NULL, NULL, 'rue Sigma', '38000', 'GRENOBLE', 'FRA', 'C', NULL, NULL);
SET IDENTITY_INSERT rec.Adresse OFF;
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire) VALUES
    (2601020, '526010020', '', N'DCA26 SIGMA SARL', 'C', 0), (2601021, '526010021', '', N'DCA26 TAU SARL', 'C', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
VALUES (2601020, 2601020, 'B1', '2001B26020', '526010020', '20010101', 'C', 0, 0, '20010101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
       (2601021, 2601021, 'B1', '2001B26021', '526010021', '20010101', 'C', 0, 0, '20010101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
-- Les tables des dirigeants, a la forme de PROC_DBE_INJ.sql (joue avant) : sans effet s'il les a creees.
IF OBJECT_ID(N'v2.DIRIGEANT') IS NULL
    CREATE TABLE v2.DIRIGEANT (DRGNT_ID_DRGNT int NOT NULL PRIMARY KEY, DRGNT_ID_DSRCS int NULL, DRGNT_NUM_ORDRE int NOT NULL,
        DRGNT_SUPPRIME bit NOT NULL, DRGNT_FONCTION_DIRIGEANT varchar(5) NOT NULL);
IF COL_LENGTH('v2.DIRIGEANT', 'DRGNT_ID_ADRBS') IS NULL ALTER TABLE v2.DIRIGEANT ADD DRGNT_ID_ADRBS int NULL;
IF OBJECT_ID(N'v2.DIRIGEANT_PP') IS NULL CREATE TABLE v2.DIRIGEANT_PP (DRGPP_ID_DRGPP int NOT NULL PRIMARY KEY, DRGPP_ID_DRGNT int NULL);
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_CIVILITE') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_CIVILITE varchar(7) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_PATRONYME') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_PATRONYME varchar(100) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_NOM_USAGE') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_NOM_USAGE varchar(100) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_PRENOM_USAGE') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_PRENOM_USAGE varchar(100) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_PRENOMS_ETAT_CIVIL') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_PRENOMS_ETAT_CIVIL varchar(100) NULL;
EXEC sp_executesql N'
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT, DRGNT_ID_ADRBS) VALUES
    (2603901, 2601020, 1, 1, ''GER26'', 2603503), (2603902, 2601020, 2, 0, ''GER26'', 2603520);
INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT, DRGPP_CIVILITE, DRGPP_PATRONYME, DRGPP_PRENOMS_ETAT_CIVIL) VALUES
    (2603901, 2603901, ''MME'', ''ANCIENNE'', ''Ada''), (2603902, 2603902, ''MR'', ''SIGMAGERANT'', ''Sam'');
INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION) VALUES (2605303, ''20010515'');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_ID_DSRCS, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_ID_AFFRE) VALUES
    (2605103, 2601021, ''D2605103'', ''V'', ''DCA'', ''20010515'', 2605303);
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN, FACTU_MONTANT_TTC, FACTU_DATE_CREATION, FACTU_DATE_COMPTABILISATION) VALUES
    (''BANC-2605103'', ''D2605103'', 2603602, 43.84, ''20010515'', ''20010516'');
INSERT INTO v2.INFO_DESTINATAIRE (INFDS_ID_INFDS, INFDS_ID_CLIEN) VALUES (2605411, 2603602), (2605412, 2603604);
INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE, DMNED_DATE_CREATION,
    DMNED_ID_DMND, DMNED_ID_INFDS, DMNED_IMPRIMANTE) VALUES
    (2605401, ''E'', N''Facture'', N''CABINET DU BANC LOT3'', ''20010515'', 2605103, 2605411, ''Production''),
    (2605402, ''E'', N''lettre d''''envoi formalité RCS'', N''AVOCAT EN TOQUE'', ''20010515'', 2605103, 2605412, NULL);';
-- Lot 64 du plan-0b5d53ce (recette DCA, 12/12/2026) : la DATE DE CREATION du flux de KAPPA (DMTDCA_DATE_CREATION, datetime dans RIG_DEV),
-- que RIG v2 met en date d'arrivee d'un DCADEMAT (OPE_ACTES.cs:74-77, DematDca.DMTDCA_DATE_CREATION) : bloc 46b de PROC_DCA.gestes.
IF COL_LENGTH('v2.DEMAT_DCA', 'DMTDCA_DATE_CREATION') IS NULL ALTER TABLE v2.DEMAT_DCA ADD DMTDCA_DATE_CREATION datetime NULL;
EXEC sp_executesql N'UPDATE v2.DEMAT_DCA SET DMTDCA_DATE_CREATION = ''20261105 14:10:48'' WHERE DMTDCA_ID_DMTDCA = 2605201;';
