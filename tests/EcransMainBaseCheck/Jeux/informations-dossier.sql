-- Le jeu de « INFORMATIONS DU DOSSIER » (InformationsDossier.cs, plan-000b8029 lot 4, 17/12/2026) : une base a lui, jouee en un seul lot.
--   1. les tables que la fiche lit encore dans le schema v2 : TOUTES leurs colonnes, aux noms et aux types de la base V3 de developpement (v2.*, copie de
--      RIG_DEV) ; tout y est NULL sauf la cle, pour que chaque ligne ne dise que ce qu'elle prouve. Ecrites par « EcransMainBaseCheck.exe informations-tables » ;
--   2. les tables de reference, reduites au code et au libelle d'ecran ;
--   3. les lignes. « ECARTE » : la jumelle d'un autre dossier ; aucune ne doit paraitre.

-- ============================================================ 1. LES TABLES DE LA FICHE
CREATE TABLE v2.NOTE_DOSSIER_RCS (NDSRC_ID_DSRCS int, NDSRC_NUM_ORDRE smallint, NDSRC_TEXTE_NOTE varchar(max), NDSRC_ETAT_INFO varchar(1), NDSRC_ID_NDSRC_ int NOT NULL PRIMARY KEY,
    NDSRC_ID_NINSC int);
CREATE TABLE v2.CONTRAT_APPUI (COAPP_ID_COAPP int NOT NULL PRIMARY KEY, COAPP_ID_DSRCS int, COAPP_RESILIATION bit, COAPP_DATE_FIN_CONTRAT datetime, COAPP_SIREN_RESP varchar(9),
    COAPP_DENOMINATION varchar(120), COAPP_ID_ADRBS int, COAPP_ID_SSADR_X int);
CREATE TABLE v2.TNS (TNS_ID_DRGPP int, TNS_ID_INSPP int, TNS_NO_SS varchar(13), TNS_CLEF_NO_SS varchar(2), TNS_CJ_COUVERT_OUI bit, TNS_CJ_COUVERT_NON bit, TNS_TITRE_SEJOUR varchar(10),
    TNS_TITRE_COMMUNE varchar(50), TNS_TITRE_DPT varchar(3), TNS_TITRE_ARD varchar(2), TNS_PAYS varchar(3), TNS_DATE_EXPIR_SEJOUR datetime, TNS_REGIME_ASSURANCE_CFE varchar(5),
    TNS_REGIME_AUTRE varchar(40), TNS_ASSURANCE_MALADIE_CFE varchar(5), TNS_ASSURANCE_MALADIE_LIB varchar(70), TNS_INTERPROFESSIONELLE bit, TNS_PROFESSIONELLE bit, TNS_ANC_ACT varchar(70),
    TNS_ANC_ACT_COMMUNE varchar(50), TNS_ANC_ACT_DPT varchar(3), TNS_ANC_ACT_ARD varchar(2), TNS_PAYS_2 varchar(3), TNS_ANC_ACT_DAT_CESS datetime, TNS_AUTRE_ACTIVITE_DEC_CFE varchar(5),
    TNS_AUTRE_ACTIVITE varchar(40), TNS_PAYS_3 varchar(3), TNS_DEMANDE_EXO_OUI bit, TNS_DEMANDE_EXO_NON bit, TNS_CAISSE_ASS varchar(40), TNS_CAISSE_ASS_DPT varchar(3), TNS_CAISSE_RET
    varchar(40), TNS_ID_TNS int NOT NULL PRIMARY KEY, TNS_ID_ACTRC int, TNS_CJ_NO_SS varchar(13), TNS_CJ_CLEF_NO_SS varchar(2), TNS_MSA bit, TNS_GAMEX bit, TNS_TYPE_AFFILIATION_REGIME_VALEUR
    varchar(5));
CREATE TABLE v2.TNS_BENEFICIAIRE (TNSBE_ID_TNS int, TNSBE_NUM_ORDRE smallint, TNSBE_PATRONYME varchar(100), TNSBE_PRENOM varchar(80), TNSBE_SEXE varchar(1), TNSBE_NO_SS varchar(13),
    TNSBE_CLEF_NO_SS varchar(2), TNSBE_DATE_NAISS datetime, TNSBE_COMMUNE_NAISS varchar(50), TNSBE_DPT_NAISS varchar(3), TNSBE_ARD_NAISS varchar(2), TNSBE_PAYS varchar(5),
    TNSBE_LIEN_PARENTE_CFE varchar(5), TNSBE_ENFANT_SCOL_OUI bit, TNSBE_ENFANT_SCOL_NON bit, TNSBE_NATIONALITE varchar(5), TNSBE_TITRE_SEJOUR varchar(10), TNSBE_TITRE_COMMUNE varchar(50),
    TNSBE_TITRE_DPT varchar(3), TNSBE_TITRE_ARD varchar(2), TNSBE_PAYS_2 varchar(3), TNSBE_DATE_EXPIR_SEJOUR datetime, TNSBE_ID_TNSBE int NOT NULL PRIMARY KEY);

-- ============================================================ 2. LES TABLES DE REFERENCE

INSERT INTO ref.Civilite (Code, Libelle) VALUES ('MR', 'Monsieur'), ('MME', 'Madame'), ('PM', 'Personne Morale');

INSERT INTO ref.FormeJuridique (Code, Libelle) VALUES ('AS', 'Sté par actions simplifiée');
INSERT INTO rcs.FonctionDirigeant (Code, Libelle) VALUES ('PRPM', 'Président'), ('ADCA', 'administrateur'), ('CCT', 'commissaire aux comptes titulaire');

INSERT INTO ref.TypeAdresse (Code, Libelle) VALUES ('SPM', 'siège de la PM'), ('EPM', 'etbls principal de la PM'), ('ASM', 'ancien siège de la PM');

INSERT INTO ref.Pays (Code, Libelle) VALUES ('FRA', 'France'), ('DZA', 'Algérie');

INSERT INTO ref.Nationalite (Code, Libelle) VALUES ('FRA', 'français'), ('DZA', 'algérien');

INSERT INTO ref.Greffe (Code, Libelle) VALUES ('9214', 'GTC Le Banc'), ('6901', 'GTC Lyon');

INSERT INTO ref.CodeNaf (Code, Libelle) VALUES ('9312Z', 'Activités de clubs de sports');
INSERT INTO rcs.TypeMention (Code, Libelle) VALUES ('DSTE', 'Changement de dirigeant');
INSERT INTO rcs.TypeRcs (Code, Libelle) VALUES ('B1', 'Société commerciale, principale');
CREATE TABLE v2.ETAT_DOSSIER (R_ETATDOSSIE_VALEUR varchar(15) NOT NULL PRIMARY KEY, R_ETATDOSSIE_LIBELLE_ECRAN varchar(128) NULL);
INSERT INTO v2.ETAT_DOSSIER VALUES ('1', 'Actif');

INSERT INTO ref.Monnaie (Code, Libelle) VALUES ('EUR', 'EUROS');
INSERT INTO rcs.NatureActe (Code, Libelle) VALUES ('SSP', 'sous seing privé');
INSERT INTO rcs.RoleEntourage (Code, Libelle) VALUES ('PE', 'Précédent exploitant');
INSERT INTO rcs.TypeOrigineFonds (Code, Libelle) VALUES ('C', 'Création');

INSERT INTO ref.TypeVoie (Code, Libelle) VALUES ('R', 'Rue');

-- ============================================================ 3. LES LIGNES
-- Dossier 1 : une societe. Dossier 2 : une personne physique. Dossier 3 : rien dans aucune table. Dossier 4 : l'autre societe, dont rien ne passe au 1.
INSERT INTO ref.TypeVoie (Code) SELECT v.c FROM (VALUES ('R')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.TypeVoie WHERE Code = v.c);
INSERT INTO ref.Pays (Code) SELECT v.c FROM (VALUES ('FRA')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES
    (1, '3', 'R', 'Moyrand', '38100', 'GRENOBLE', 'FRA'), (2, '10', 'R', 'du Stade', '38000', 'GRENOBLE', 'FRA');
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('MME'), ('PM')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1, 'Morale'), (2, 'Morale'), (3, 'Morale'), (4, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (1, 1, '804054021', 'PM', 'BANC FOOT'), (2, 2, '107492001', 'MME', 'BENALI Lina'), (3, 3, '', 'PM', 'SANS RIEN'), (4, 4, '392000111', 'PM', 'AUTRE SOCIETE');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
    SELECT Id, Id, CASE Id WHEN 2 THEN 'A1' ELSE 'B1' END, CASE Id WHEN 2 THEN '2026A00002' ELSE '2014B0000' + CONVERT(varchar, Id) END, SirenDeclare, '20140812', 'Z', 0, '20260507', '1', 0, 0, CASE Id WHEN 2 THEN 1 ELSE 0 END, 0, 0 FROM rcs.Identite;
SET IDENTITY_INSERT rcs.Dossier OFF;

INSERT INTO jeu.InscritMoral (IdInscrit, IdDossier, Denomination, Sigle, FormeJuridique, EstAssocieUnique, Duree, ClotureStatutaire) VALUES
    (11, 1, 'BANC FOOT', 'BF', 'AS', 0, 99, '3006'), (14, 4, 'ECARTE', NULL, 'AS', NULL, NULL, NULL);
INSERT INTO jeu.Capital (IdInscrit, MonnaieCapital, MontantCapital, EstCapitalVariable) VALUES (11, 'EUR', 570000, 0), (14, 'EUR', 4, 0);
-- Quatre etablissements : le siege, le principal, et deux supprimes (un avec sa date de fin, un sans).
INSERT INTO jeu.Etablissement (Id, IdDossier, TypeAdresse, Ordre, EstSupprime, DateFin, CodeGreffe, IdAdresse, Enseigne, OrigineFonds, DateDebut) VALUES
    (40, 1, 'ASM', 100001, 1, '20160307', '9214', 1, NULL, NULL, NULL), (41, 1, 'EPM', 1, 0, NULL, '9214', 2, 'LE STADE', 'C', '20140728'),
    (42, 1, 'SPM', 1, 0, NULL, '9214', 2, NULL, NULL, NULL), (43, 1, 'EPM', 100002, 1, NULL, '9214', 1, NULL, NULL, NULL),
    (44, 4, 'SPM', 1, 0, NULL, '9214', 1, 'ECARTE', NULL, NULL);
INSERT INTO jeu.Activite (Id, IdDossier, IdEtablissement, Niveau, Ordre, ActiviteDeclaree, CodeNaf, EstPermanente, Importance) VALUES
    (30, 1, NULL, 'Inscrit', NULL, 'Club de football', '9312Z', 1, NULL), (31, 1, 41, 'Etablissement', NULL, 'Organisation de rencontres', '9312Z', 1, NULL), (50, 1, 41, 'Branche', 1, 'Buvette', NULL, 0, '2'),
    (34, 4, 44, 'Etablissement', NULL, 'ECARTE', NULL, 0, NULL), (54, 4, 44, 'Branche', 1, 'ECARTE', NULL, 0, '2');
INSERT INTO rcs.ConditionExercice (IdEtablissement, IdActivite, Autorite, DateDelivrance) VALUES (41, NULL, 'Préfecture', '20150301'), (41, 50, 'Mairie', '20150401');
INSERT INTO jeu.Entourage (Id, IdDossier, IdEtablissement, Role, Ordre, EstSupprime, Patronyme, Prenoms, Denomination) VALUES
    (70, 1, NULL, 'PE', 1, 0, NULL, NULL, 'ANCIEN CLUB'), (71, 1, 41, 'PE', 2, 0, 'DURAND', 'Zoé', NULL), (72, 1, NULL, 'PE', 3, 0, NULL, NULL, 'VENDEUR SA'),
    (74, 4, NULL, 'PE', 1, 0, NULL, NULL, 'ECARTE'), (75, 1, NULL, 'PE', 4, 0, NULL, NULL, 'ECARTE');
INSERT INTO rcs.OrigineFonds (Nature, IdEtablissement, IdActivite, IdEntourage, DateActe, EstTaciteReconduction, TexteActe, NatureActe, Montant, Monnaie) VALUES
    ('LocationGerance', 41, NULL, NULL, '20140701', 1, NULL, NULL, NULL, NULL), ('LocationGerance', 41, 50, NULL, '20150701', 0, NULL, NULL, NULL, NULL), ('LocationGerance', 44, 54, NULL, '19990101', 0, 'ECARTE', NULL, NULL, NULL),
    ('Mutation', 41, NULL, 72, NULL, 0, NULL, 'SSP', 1234.5, 'EUR'), ('Mutation', 41, 50, 75, NULL, 0, NULL, NULL, -1, 'EUR');   -- un prix de -1 n'est pas une mutation (Etablissement.cs:295), ni qui elle nomme
-- Cinq dirigeants : deux mandats du meme homme, une societe et son representant, un supprime date, un supprime sans date.
INSERT INTO jeu.Dirigeant (Id, IdDossier, Ordre, EstSupprime, DateFin, Fonction, IdAdresse, DateEntree) VALUES
    (100, 1, 1, 0, NULL, 'PRPM', 2, '20151221'), (101, 1, 3, 0, NULL, 'ADCA', 1, '20151221'), (102, 1, 2, 0, NULL, 'ADCA', 2, NULL),
    (103, 1, 100001, 1, '20150104', 'ADCA', NULL, NULL), (104, 1, 100002, 1, NULL, 'CCT', NULL, NULL), (109, 4, 1, 0, NULL, 'PRPM', NULL, NULL);
INSERT INTO jeu.DirigeantPhysique (IdPhysiqueV2, Id, IdSituationMatrimoniale, Civilite, Patronyme, Prenoms, NomUsage, Prenom, DateNaissance, Nationalite) VALUES
    (112, 102, NULL, 'MR', 'ROSNOBLET', 'Stéphane Alexandre', 'ROSNOBLET', 'Stéphane', '19700215', 'FRA'), (110, 100, 121, 'MR', 'ROSNOBLET', 'Stéphane Alexandre', 'ROSNOBLET', 'Stéphane', '19700215', 'FRA'),
    (113, 103, NULL, 'MR', 'PUENTE', 'Cesar', NULL, NULL, NULL, NULL), (119, 109, NULL, 'MR', 'ECARTE', 'Ecarte', NULL, NULL, NULL, NULL);
INSERT INTO jeu.DirigeantMoral (Id, Denomination, Siren, CodeGreffe) VALUES (101, 'SODEVIM', '392000222', '6901'), (104, 'AUDIT ET CIE', NULL, NULL);
INSERT INTO jeu.Representant (Id, IdDirigeant, Ordre, EstSupprime, Patronyme, Prenoms, IdAdresse) VALUES (130, 101, 1, 0, 'MARTIN', 'Anne', 1);
SET IDENTITY_INSERT rcs.Mention ON;
INSERT INTO rcs.Mention (Id, IdDossier, Ordre, NumeroMention, TypeMention, DateMention, EstDiffusable) VALUES
    (150, 1, 2, 'F15/006134', 'DSTE', '20150331', 1), (151, 1, 1, 'F14/011542', 'ZZZ', '20140812', 0), (152, 1, 3, 'J16/1', NULL, '20160101', 1),
    (153, 1, 4, NULL, NULL, NULL, 1), (154, 4, 1, 'ECARTE', NULL, NULL, 1);
SET IDENTITY_INSERT rcs.Mention OFF;
UPDATE m SET Texte = v.Texte, DureeInterdiction = v.Mois
FROM rcs.Mention AS m JOIN (VALUES (150, 'Modification relative aux dirigeants' + CHAR(13) + CHAR(10) + 'PUENTE Cesar n''est plus administrateur', NULL),
    (151, 'Immatriculation', NULL), (152, 'Jugement ouvrant une procédure', 18), (153, 'Autre mention d''office', NULL), (154, 'ECARTE', NULL)) AS v (Id, Texte, Mois) ON v.Id = m.Id;
SET IDENTITY_INSERT rcs.Exercice ON;
INSERT INTO rcs.Exercice (Id, IdDossier, Ordre, DateCloture, EstDepose, TypeExercice, EtatDca) VALUES (160, 1, 1, '20150630', 1, '2', '00'), (161, 1, 2, '20160630', 0, '2', '00'), (164, 4, 1, '19990630', 0, '2', '00');
SET IDENTITY_INSERT rcs.Exercice OFF;
INSERT INTO jeu.Beneficiaire (Id, IdDossier, Patronyme, Prenoms, DateEffet, IdAdresse, PartCapital, CapitalDirectPlein) VALUES (170, 1, 'ROSNOBLET', 'Stéphane', '20180401', 2, 33.3333, 50), (174, 4, 'ECARTE', 'X', NULL, NULL, 9, 9);
INSERT INTO v2.NOTE_DOSSIER_RCS (NDSRC_ID_NDSRC_, NDSRC_ID_DSRCS, NDSRC_NUM_ORDRE, NDSRC_TEXTE_NOTE) VALUES (180, 1, 1, 'Rappeler le greffe de Lyon'), (184, 4, 1, 'ECARTE');
INSERT INTO rcs.ImmatriculationExterieure (IdDossier, Ordre, CodeGreffe, NumeroGestion) VALUES (1, 1, '6901', '2018B04521');
INSERT INTO v2.CONTRAT_APPUI (COAPP_ID_COAPP, COAPP_ID_DSRCS, COAPP_DENOMINATION, COAPP_RESILIATION) VALUES (186, 1, 'COUVEUSE DU BANC', 0);
-- La personne physique : son conjoint, son regime, son ayant droit, sa declaration, son patrimoine affecte.
INSERT INTO jeu.InscritPhysique (IdInscrit, IdDossier, Civilite, Patronyme, Prenoms, DateNaissance, PaysNaissance, Nationalite, IdAdresseDomicile) VALUES (20, 2, 'MME', 'BENALI', 'Lina Sarah', '19900412', 'DZA', 'DZA', 2);
INSERT INTO jeu.Situation (Id, IdDossier, Patronyme, PaysNaissance) VALUES (120, 2, 'HADDAD', 'DZA'), (121, NULL, 'DUPONT', 'FRA');
INSERT INTO v2.TNS (TNS_ID_TNS, TNS_ID_INSPP, TNS_ID_DRGPP, TNS_NO_SS, TNS_MSA) VALUES (190, 20, NULL, '2900499350', 0), (191, NULL, 110, '1700238185', 1);
INSERT INTO v2.TNS_BENEFICIAIRE (TNSBE_ID_TNSBE, TNSBE_ID_TNS, TNSBE_NUM_ORDRE, TNSBE_PATRONYME, TNSBE_PRENOM) VALUES (195, 190, 1, 'HADDAD', 'Yanis');
SET IDENTITY_INSERT rcs.Insaisissabilite ON;
INSERT INTO rcs.Insaisissabilite (Id, IdDossier, LieuPublication) VALUES (196, 2, 'Grenoble');
SET IDENTITY_INSERT rcs.Insaisissabilite OFF;
INSERT INTO rcs.PatrimoineAffecte (IdDossier, Ordre, Denomination, Registre, ClotureExercice, EstSupprime) VALUES (2, 1, 'LINA LIVRE EIRL', 'RCS', '3112', 1);
