-- Jeu de LecteurNouvellesProcedures et EcrivainNouvellesProcedures (« Nouvelle proc. collective », PROC_NPC), lot 5 du plan
-- « RIG v3 100 % fonctionnel » (plan-676a4b19). Identifiants 1 516 1xx a 1 516 2xx (lot 5 : 1 500 000 a 1 599 999). Ce qui est
-- retenu ou ecarte, et pourquoi : PROC_NPC.attendu ; les gestes : PROC_NPC.gestes.
-- Les tables, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 26/11/2026). jeu.ProcedureCollectiveV2
-- est creee par le banc (Program.cs), recreee ici a l'IDENTIQUE si besoin ;
-- elles recoivent les colonnes de ce lot, nullables (des lignes d'autres jeux n'en ont pas).

-- Les compteurs (num.Compteur, NUM-001) s'ils manquent : JPCEX (PC exterieure, lettre EX comme RIG_DEV : 2026EX0008, lu le
-- 26/11/2026) et DMD (demandes).
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''JPCEX'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JPCEX'', 2026, ''ALC'', 4, ''EX'', 4, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''DMD'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''DMD'', 2026, ''LAQC'', 2, ''D'', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''ARRD'') INSERT INTO num.Compteur (Type, Annee, Jour, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''ARRD'', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), ''LAQC'', 2, ''A'', 5, 1);';

-- Les references : la juridiction J15EX, le type de voie R15 (son libelle d'ecran va dans l'adresse du client).
EXEC sp_executesql N'
INSERT INTO ref.Juridiction (Code, Libelle) VALUES (''J15EX'', ''GTC du banc'');
INSERT INTO ref.TypeVoie (Code, Libelle) VALUES (''R15'', ''rue du banc'');';

-- Les debiteurs : A, dossier RCS d'une personne morale (civilite PM) avec adresse (voie R15, BP, CEDEX) ; B, non-inscrit d'une
-- personne physique avec adresse ; C, dossier RCS d'une personne physique avec adresse ; D, dossier RCS dont l'entreprise n'a
-- pas d'adresse (refus de Client.cs:963).
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, BoitePostale, Cedex) VALUES
    (1516111, '12', 'B', 'R15', 'des Essais', '75015', 'PARIS', 'FRA', '15', '15'),
    (1516112, '3', NULL, NULL, 'Grande Rue', '69001', 'LYON', NULL, NULL, NULL),
    (1516113, NULL, NULL, NULL, NULL, '13001', 'MARSEILLE', NULL, NULL, NULL);
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('M.'), ('MME'), ('PM')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1516101, 'Morale'), (1516102, 'Physique'), (1516103, 'Physique'), (1516104, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, Patronyme, Prenom) VALUES
    (1516101, 1516101, 1516111, NULL, 'PM', N'NPC ALPHA SAS', NULL, NULL),
    (1516102, 1516102, 1516112, NULL, 'M.', N'NPC BETA Jean', N'NPC BETA', N'Jean'),
    (1516103, 1516103, 1516113, NULL, 'MME', N'NPC GAMMA Anne', N'NPC GAMMA', N'Anne'),
    (1516104, 1516104, NULL, NULL, 'PM', N'NPC DELTA SARL', NULL, NULL);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (1516101, 1516101, 'B1', '1990B16101', NULL, '19900101', 'C', 0, '19900101', '1', 0, 0, 0, 0, 0),
    (1516103, 1516103, 'A1', '1990A16103', NULL, '19900101', 'C', 0, '19900101', '1', 0, 0, 0, 0, 0),
    (1516104, 1516104, 'B1', '1990B16104', NULL, '19900101', 'C', 0, '19900101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
EXEC sp_executesql N'
INSERT INTO jeu.NonInscrit (Id, Numero, IdIdentite) VALUES (1516102, ''NI16102'', 1516102);';

-- Le client qui porte deja l'abrege 26EX0002 : la deuxieme PC numerotee le prend (OPE_PROCEDURE_COLLECTIVE.cs:1101-1102).
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Type, Statut, Groupe, EstComptePc, EstCompteWeb) VALUES
    (1516201, '26EX0002', '41100199', N'NPC CLIENT EXISTANT', 'C', 'A', 'PC', 1, 0);
SET IDENTITY_INSERT rec.Client OFF;

-- Les saisies : une PC enregistree (V, sur sa PC en 2P, indicatif = numero de PC) ; une refusee (O, notification CFEC refusee,
-- sans PC) ; une prevention interrompue (NPR, sur sa prevention en 2R) ; une PC enregistree sans numero (V, 2P, sans
-- indicatif) ; ecartee : supprimee (X).
EXEC sp_executesql N'
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, Nom, NumeroIndicatif) VALUES
    (1516121, ''D1516100121'', ''V'', ''NPC'', 0, ''NPC ENREGISTREE'', ''2025EX0076''),
    (1516122, ''D1516100122'', ''O'', ''NPC'', 0, ''NPC REFUSEE'', NULL),
    (1516123, ''D1516100123'', ''I'', ''NPR'', 0, ''NPR INTERROMPUE'', ''2026V16123''),
    (1516124, ''D1516100124'', ''X'', ''NPC'', 0, ''NPC SUPPRIMEE'', NULL),
    (1516125, ''D1516100125'', ''V'', ''NPC'', 0, ''NPC SANS NUMERO'', NULL);
INSERT INTO jeu.DemandeObjet (IdObjet, IdDemande, Nature, Valeur) VALUES
    (1516131, 1516121, ''Procedure'', ''1400104''), (1516133, 1516123, ''Prevention'', ''1516123''), (1516135, 1516125, ''Procedure'', ''1400104'');';

-- LOT 8 du plan-0b5d53ce (03/12/2026) : la creation complete (EcrivainNouvellesProcedures.cs). Identifiants 1 516 3xx a 1 516 4xx.
-- Les tables, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 03/12/2026), creees si aucun jeu ne l'a fait et
-- completees de leurs colonnes, nullables (des lignes d'autres jeux n'en ont pas). v2.CHIFFRES_PC : la cle de RIG_DEV (CHFPC_ID_CHFFP,
-- en identite) et la colonne CHFPC_ID_CHFPC que PROC_TAXESETTOURS.sql (joue apres) remplit.
IF OBJECT_ID(N'v2.DIRIGEANT_PC') IS NULL CREATE TABLE v2.DIRIGEANT_PC (DRGPC_ID_DRGPC int NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_ID_PRCLL') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_ID_PRCLL int NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_NUM_ORDRE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_NUM_ORDRE smallint NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_ID_ADRBS') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_ID_ADRBS int NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_FONCTION_DIRIGEANT') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_FONCTION_DIRIGEANT varchar(5) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_CIVILITE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_CIVILITE varchar(7) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_PATRONYME') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_PATRONYME varchar(35) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_PRENOMS') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_PRENOMS varchar(62) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_NOM_USAGE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_NOM_USAGE varchar(35) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_DATE_NAISSANCE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_DATE_NAISSANCE datetime NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_LIEU_NAISSANCE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_LIEU_NAISSANCE varchar(50) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_DEPARTEMENT_NAISS') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_DEPARTEMENT_NAISS varchar(3) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_PAYS') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_PAYS varchar(3) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_NATIONALITE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_NATIONALITE varchar(15) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_DENOMINATION') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_DENOMINATION varchar(max) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_SIGLE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_SIGLE varchar(35) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_NUM_SIREN') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_NUM_SIREN varchar(9) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_NUM_GESTION') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_NUM_GESTION varchar(10) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_TEXTE_REPPM') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_TEXTE_REPPM varchar(max) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_DATE_ENTREE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_DATE_ENTREE datetime NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_DATE_FIN') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_DATE_FIN datetime NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_ID_ADRESSE_BASE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_ID_ADRESSE_BASE int NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_NUMERO_SOURCE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_ID_PREVE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_ID_PREVE int NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_CONSENT_TRANSMISS_ELECT') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_CONSENT_TRANSMISS_ELECT bit NULL;
-- Lot 37 (plan-0b5d53ce, 09/12/2026) : la fonction en clair et le texte du representant d'une personne morale (OPE_DIRIGEANTS_PC.cs:121, :128).
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_FONCTION_CLAIR') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_FONCTION_CLAIR varchar(128) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_TEXTE_REPPM') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_TEXTE_REPPM varchar(max) NULL;
IF OBJECT_ID(N'v2.NOTE_PROCEDURE') IS NULL CREATE TABLE v2.NOTE_PROCEDURE (NTPRC_ID_NTPRC int NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.NOTE_PROCEDURE', 'NTPRC_ID_INSTN') IS NULL ALTER TABLE v2.NOTE_PROCEDURE ADD NTPRC_ID_INSTN int NULL;
IF COL_LENGTH('v2.NOTE_PROCEDURE', 'NTPRC_ID_PRCLL') IS NULL ALTER TABLE v2.NOTE_PROCEDURE ADD NTPRC_ID_PRCLL int NULL;
IF COL_LENGTH('v2.NOTE_PROCEDURE', 'NTPRC_NUM_ORDRE') IS NULL ALTER TABLE v2.NOTE_PROCEDURE ADD NTPRC_NUM_ORDRE smallint NULL;
IF COL_LENGTH('v2.NOTE_PROCEDURE', 'NTPRC_DATE') IS NULL ALTER TABLE v2.NOTE_PROCEDURE ADD NTPRC_DATE datetime NULL;
IF COL_LENGTH('v2.NOTE_PROCEDURE', 'NTPRC_TEXTE_NOTE') IS NULL ALTER TABLE v2.NOTE_PROCEDURE ADD NTPRC_TEXTE_NOTE varchar(max) NULL;
IF COL_LENGTH('v2.NOTE_PROCEDURE', 'NTPRC_ORIGINE_NOTE') IS NULL ALTER TABLE v2.NOTE_PROCEDURE ADD NTPRC_ORIGINE_NOTE varchar(100) NULL;
IF COL_LENGTH('v2.NOTE_PROCEDURE', 'NTPRC_DIFFUSABLE') IS NULL ALTER TABLE v2.NOTE_PROCEDURE ADD NTPRC_DIFFUSABLE bit NULL;
IF COL_LENGTH('v2.NOTE_PROCEDURE', 'NTPRC_ID_PREVE') IS NULL ALTER TABLE v2.NOTE_PROCEDURE ADD NTPRC_ID_PREVE int NULL;
IF OBJECT_ID(N'v2.DEMAT_NOTIF') IS NULL CREATE TABLE v2.DEMAT_NOTIF (DMTNTF_ID_DMTNTF int NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_DATE_CREATION') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_DATE_CREATION datetime NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_ETAT_TRAITEMENT') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_ETAT_TRAITEMENT varchar(2) NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_DATE_RECEPTION_AT') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_DATE_RECEPTION_AT datetime NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_NUM_GESTION') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_NUM_GESTION varchar(10) NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_ID_DMND') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_ID_DMND int NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_CODE_GREFFE_EMETTEUR') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_CODE_GREFFE_EMETTEUR varchar(4) NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_TYPE_NOTIF') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_TYPE_NOTIF varchar(5) NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_DATE_TRAITEMENT_RIG') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_DATE_TRAITEMENT_RIG datetime NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_MOTIF_REJET') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_MOTIF_REJET varchar(max) NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_SIREN') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_SIREN varchar(9) NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_REFERENCE_FORMALITE') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_REFERENCE_FORMALITE varchar(80) NULL;
IF OBJECT_ID(N'v2.CHIFFRES_PC') IS NULL CREATE TABLE v2.CHIFFRES_PC (CHFPC_ID_CHFFP int IDENTITY(1, 1) NOT NULL PRIMARY KEY, CHFPC_ID_CHFPC int NULL,
    CHFPC_ID_PRCLL int NOT NULL, CHFPC_CHIFFRE_AFFAIRE money NULL, CHFPC_SALARIES_OUVERTURE int NULL, CHFPC_MONNAIE varchar(3) NULL, CHFPC_NB_CREANCES int NULL,
    CHFPC_POURSUITE_ACTIVITE bit NULL, CHFPC_COMITE_ENTREPRISE bit NULL, CHFPC_DELEGUES_PERSONNEL bit NULL, CHFPC_DEMANDE_LJ bit NULL, CHFPC_COMITE_CREANCIER bit NULL);

-- Le debiteur E (dossier RCS 1990B16301, personne morale NPC EPSILON SA, sigle EPS) : son siege SPM (adresse 1516311, activite et NAF du
-- dossier), l'etablissement EPM a la meme adresse (son enseigne et son nom commercial vont au siege, il ne s'ajoute pas), un secondaire
-- SEC (NIC, salaries, activite propre), un ancien etablissement (type ANC : ecarte), un supprime (ecarte), un XPP (ecarte), un hors ressort
-- vivant (HPC) et un supprime ; ses dirigeants : un president PM (copie au judiciaire), un directeur PP (copie), un commissaire aux comptes
-- (fonction non copiee : ecarte), un supprime (ecarte). Les mandataires ABMDJ (MDJ) et ABADJ (ADJ) actifs, ABOFF inactif ; le juge-commissaire
-- JUGNPC ; deux notifications CFEC en attente (etat 1), une deja traitee (etat 2).
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, NomVoie, CodePostal, Localite, Pays) VALUES
    (1516311, '1', 'rue Epsilon', '75001', 'PARIS', 'FRA'), (1516312, '2', 'rue Secondaire', '69002', 'LYON', 'FRA');
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('PM')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1516301, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, Sigle) VALUES
    (1516301, 1516301, 1516311, '516301000', 'PM', N'NPC EPSILON SA', 'EPS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (1516301, 1516301, 'B1', '1990B16301', '516301000', '19900101', 'C', 0, '19900101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
EXEC sp_executesql N'
INSERT INTO ref.TypeAdresse (Code, EstAncienEtablissement) VALUES
    (''SPM'', 0), (''EPM'', 0), (''SEC'', 0), (''ANC'', 1), (''XPP'', 0);
INSERT INTO jeu.Activite (Id, IdDossier, IdEtablissement, ActiviteDeclaree, CodeNaf) VALUES
    (1516321, 1516301, NULL, ''Activité du dossier'', ''4711A''), (1516322, 1516301, 1516333, ''Activité du secondaire'', ''5610A'');
INSERT INTO jeu.Etablissement (Id, IdDossier, IdAdresse, TypeAdresse, EstSupprime, EstCommercial,
    DateDebut, NombreSalaries, Nic, CodeGreffe, Enseigne, NomCommercial, NumeroGestion) VALUES
    (1516331, 1516301, 1516311, ''SPM'', 0, 1, ''20000101'', 10, ''00011'', NULL, NULL, NULL, ''1990B16301''),
    (1516332, 1516301, 1516311, ''EPM'', 0, 1, ''20000101'', NULL, NULL, NULL, ''ENSEIGNE EPS'', ''COMMERCE EPS'', NULL),
    (1516333, 1516301, 1516312, ''SEC'', 0, 1, ''20050101'', 3, ''00022'', NULL, ''LYON EPS'', NULL, NULL),
    (1516334, 1516301, 1516312, ''ANC'', 0, 1, ''19950101'', NULL, NULL, NULL, NULL, NULL, NULL),
    (1516335, 1516301, 1516312, ''SEC'', 1, 1, ''19960101'', NULL, NULL, NULL, ''SUPPRIME'', NULL, NULL),
    (1516336, 1516301, 1516312, ''XPP'', 0, 1, ''19970101'', NULL, NULL, NULL, ''XPP'', NULL, NULL);
SET IDENTITY_INSERT rcs.ImmatriculationExterieure ON;
INSERT INTO rcs.ImmatriculationExterieure (Id, IdDossier, Ordre, CodeGreffe, NumeroGestion, EstSupprimee) VALUES
    (1516341, 1516301, 1, ''7501'', ''2001B00341'', 0), (1516342, 1516301, 2, ''6901'', ''2001B00342'', 1);
SET IDENTITY_INSERT rcs.ImmatriculationExterieure OFF;
INSERT INTO rcs.FonctionDirigeant (Code, EstRepresentantLegal, EstRecopieAuJudiciaire) VALUES
    (''N16P'', 1, 1), (''N16D'', 0, 1), (''N16C'', 0, 0);
INSERT INTO jeu.Dirigeant (Id, IdDossier, Ordre, EstSupprime, Fonction, Siren, DateEntree, IdAdresse) VALUES
    (1516351, 1516301, 2, 0, ''N16D'', NULL, ''20100101'', 1516312), (1516352, 1516301, 1, 0, ''N16P'', ''516352000'', ''20000101'', 1516311),
    (1516353, 1516301, 3, 0, ''N16C'', NULL, ''20000101'', NULL), (1516354, 1516301, 4, 1, ''N16D'', NULL, ''20000101'', NULL);
INSERT INTO jeu.DirigeantMoral (Id, Denomination, Sigle, Nationalite) VALUES
    (1516352, ''HOLDING EPSILON'', ''HEPS'', ''FRANCAISE'');
INSERT INTO jeu.DirigeantPhysique (Id, Civilite, Patronyme, Prenoms, DateNaissance, LieuNaissance) VALUES
    (1516351, ''M.'', ''DIRECTEUR'', ''Paul'', ''19700101'', ''LYON''), (1516353, ''MME'', ''COMMISSAIRE'', ''Anne'', NULL, NULL);
INSERT INTO jeu.MandataireNommeV2 (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM, MNDPC_ABREGE, MNDPC_ACTIF) VALUES
    (1516371, ''ME'', ''MANDATAIRE NPC'', ''ABMDJ'', 1), (1516372, ''ME'', ''ADMINISTRATEUR NPC'', ''ABADJ'', 1), (1516373, ''ME'', ''ANCIEN NPC'', ''ABOFF'', 0);
INSERT INTO jeu.JugeV2 (JUG_ID_JUG, JUG_ABREGE, JUG_CIVILITE, JUG_NOM, JUG_ACTIF, JUG_JUGE_COMMISSAIRE, JUG_JUGE_COMMISS_SUPPLEANT) VALUES
    (1516381, ''JUGNPC'', ''M.'', ''JUGE NPC'', 1, 1, 0);
INSERT INTO v2.DEMAT_NOTIF (DMTNTF_ID_DMTNTF, DMTNTF_DATE_CREATION, DMTNTF_ETAT_TRAITEMENT, DMTNTF_TYPE_NOTIF, DMTNTF_SIREN, DMTNTF_REFERENCE_FORMALITE) VALUES
    (1516391, ''20200101'', ''1'', ''PCL'', ''516301000'', ''2026JUD000391''), (1516392, ''20200101'', ''1'', ''PCL'', ''516392000'', ''2026JUD000392''),
    (1516393, ''20200101'', ''2'', ''PCL'', ''516393000'', ''2026JUD000393'');';

-- LOT 8 (suite, 03/12/2026) : la PREVENTION (mode NPR, EcrivainNouvellesProcedures.JouerPreventionAsync). Identifiants 1 516 5xx. Les colonnes
-- de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 03/12/2026) : v2.PREVENTION (creee aussi par PROC_CHM.sql, joue avant) ;
-- CHIFFRES_PC.CHFPC_ID_PRCLL et .CHFPC_ID_PREVE nullables ; JUGE.JUG_JUGE_PREVENTION varchar NOT NULL (« 0 », « 1 », « 9 ») ; le compteur JPRV
-- (2026PR0056 dans RIG_DEV : lettre PR, chrono de 4).
IF OBJECT_ID(N'v2.PREVENTION') IS NULL
    CREATE TABLE v2.PREVENTION (PREVE_ID_PREVE int NOT NULL PRIMARY KEY, PREVE_NUM_PRV varchar(10) NULL, PREVE_NOM_AFFAIRE varchar(250) NULL);
IF COL_LENGTH('v2.PREVENTION', 'PREVE_TYPE_PRV') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_TYPE_PRV varchar(5) NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_OUVERTURE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_OUVERTURE datetime NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_ID_DSRCS') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_ID_DSRCS int NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_ID_NINSC') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_ID_NINSC int NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_ID_RPRTR') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_ID_RPRTR int NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_ID_ADRBS') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_ID_ADRBS int NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_ID_PYEUR') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_ID_PYEUR int NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_ID_CLIEN') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_ID_CLIEN int NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_CATEGORIE_JURIDIQUE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_CATEGORIE_JURIDIQUE varchar(5) NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_ETAT_INFO') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_ETAT_INFO varchar(1) NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_MAJ') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_MAJ datetime NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_COMPTEUR_MAJ') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_COMPTEUR_MAJ smallint NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_NUMERO_SOURCE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_INSCRIT_REGISTRE_METIER') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_INSCRIT_REGISTRE_METIER bit NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_PRV_PRINCIPALE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_PRV_PRINCIPALE bit NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_TOP_EXPERIAN') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_TOP_EXPERIAN bit NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_TAE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_TAE bit NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_NOMBRE_ETABLISSEMENT') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_NOMBRE_ETABLISSEMENT int NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_ID_PREVE') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_ID_PREVE int NULL;
ALTER TABLE v2.CHIFFRES_PC ALTER COLUMN CHFPC_ID_PRCLL int NULL;
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''JPRV'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JPRV'', 2026, ''ALC'', 4, ''PR'', 4, 1);
INSERT INTO ref.CategorieJuridique (Code) VALUES (''C15PV'');
INSERT INTO jeu.MandataireNommeV2 (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM, MNDPC_ABREGE, MNDPC_ACTIF) VALUES
    (1516571, ''ME'', ''CONCILIATEUR NPR'', ''ABCON'', 1), (1516572, ''ME'', ''MANDATAIRE AD HOC NPR'', ''ABMAH'', 1);
INSERT INTO jeu.JugeV2 (JUG_ID_JUG, JUG_ABREGE, JUG_CIVILITE, JUG_NOM, JUG_ACTIF, JUG_JUGE_COMMISSAIRE, JUG_JUGE_COMMISS_SUPPLEANT, JUG_JUGE_PREVENTION) VALUES
    (1516581, ''JUGPRV'', ''M.'', ''JUGE PREVENTION'', 1, 0, 0, ''1'');';

-- LOT 8 (suite, 03/12/2026) : LE TEXTE NARRATIF ET LA MENTION D'OFFICE D'UNE PC CREEE (MentionsOfficeV2.cs). Identifiants 1 516 6xx.
-- Le nom du tribunal de la juridiction exterieure J15EX (<NomTC> d'une PC exterieure, EvenementProcedure.cs:4362-4366) ; la civilite
-- developpee de « ME » (Maitre, celle de RIG_DEV) ; l'adresse du mandataire ABMDJ (MandataireToStringForMOF : nom, adresse « BODACC ») ;
-- la mission ASS developpee (pcol.TypeMission) ; N15RJ, le masque de 1RJ de RIG_DEV (lu le 03/12/2026 : mandataire, administrateur et sa
-- mission, cessation), type C, code BDF RJ1 ; N15PA, une balise <DatePA> que la V3 ne saisit pas (le texte reste a completer).
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, NomVoie, CodePostal, Localite, Pays) VALUES
    (1516611, '3', 'RUE DES MANDATAIRES', '38000', 'GRENOBLE', 'FRA');
SET IDENTITY_INSERT rcs.Adresse OFF;
EXEC sp_executesql N'
UPDATE ref.Juridiction SET NomTribunal = ''Tribunal de Commerce du Banc'' WHERE Code = ''J15EX'';
IF NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = ''ME'') INSERT INTO ref.Civilite (Code, LibelleAbrege) VALUES (''ME'', ''Me'');
UPDATE ref.Civilite SET LibelleDeveloppe = ''Maître'' WHERE Code = ''ME'';
UPDATE jeu.MandataireNommeV2 SET MNDPC_ID_ADRBS = 1516611 WHERE MNDPC_ID_MNDPC = 1516371;
IF NOT EXISTS (SELECT 1 FROM pcol.TypeMission WHERE Code = ''ASS'')
    INSERT INTO pcol.TypeMission (Code, LibelleDeveloppe) VALUES (''ASS'', ''assistance'');
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_DEPOT_PC,
    R_CODEEVEPRO_DEVELOPPE_EDIT, R_CODEEVEPRO_TYPE_MENTION, R_CODEEVEPRO_CODE_JGT_BDF, R_CODEEVEPRO_MASQUE_NARRATIF) VALUES
    (''N15RJ'', ''Ouverture RJ du banc'', ''1'', 0, ''ouverture du redressement du banc'', ''C'', ''RJ1'',
     ''Jugement du <NomTC> en date du <DateEP> ouvrant la procédure de redressement  judiciaire.'' + CHAR(13) + CHAR(10) + ''<RepCrean><,|ADJ_M>. <DateCP>''),
    (''N15PA'', ''Poursuite du banc'', ''1'', 0, ''poursuite du banc'', ''C'', ''PA1'',
     ''Jugement du <NomTC> en date du <DateEP> autorisant la poursuite d''''activité jusqu''''au <DatePA>.'');';

-- Lot 25 (plan-0b5d53ce) : le reglage qui donne la forme du NOM d'une PC et d'une prevention (PCPRV_LA_SOCIETE, ProcedureCollective.cs:3621,
-- Prevention.cs:821). Vide ici : les blocs « reglage: » le posent (leur UPDATE ne touche qu'une ligne existante).
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT 'PCPRV_LA_SOCIETE', 'Nom de la société de la procédure collective et de la prévention (nom proposé)', ''
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = 'PCPRV_LA_SOCIETE');

-- Lot 37 (plan-0b5d53ce, 09/12/2026) : LES BALISES DE LA PC A SA CREATION (GetValeurTagMOF, EvenementProcedure.cs:4245-4357) ; jeu :
-- Jeux/Apres/PROC_NPC.gestes. N15DIR, sans mention (type vide : le texte narratif seul) : <DIRIGEANTPC>, <RCS> et <ACTIVITEPC> lisent la PC
-- que la creation vient d'ecrire, ses dirigeants et etablissements recopies du debiteur. N15GRF : <NOMGREFFE> d'une PC exterieure, sans
-- ref.Juridiction.NomGreffe pour J15EX : a completer, refuse APRES l'ecriture de la PC (la transaction annulee).
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_DEPOT_PC,
    R_CODEEVEPRO_DEVELOPPE_EDIT, R_CODEEVEPRO_TYPE_MENTION, R_CODEEVEPRO_CODE_JGT_BDF, R_CODEEVEPRO_MASQUE_NARRATIF) VALUES
    (''N15DIR'', ''Dirigeant du banc'', ''1'', 0, ''dirigeant du banc'', NULL, NULL, ''<DIRIGEANTPC>, dirigeant de <NOMPC>, <RCS>, activité : <ACTIVITEPC>.''),
    (''N15GRF'', ''Greffe du banc'', ''1'', 0, ''greffe du banc'', NULL, NULL, ''Procédure suivie au <NOMGREFFE>.'');';
