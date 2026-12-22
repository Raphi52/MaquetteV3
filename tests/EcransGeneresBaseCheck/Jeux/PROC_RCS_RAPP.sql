-- « Rapprocher des entreprises » (PROC_RCS_RAPP ; TRA-015, lot 10 du plan-78e3a1ea, 20/12/2026) : LecteurRapprochementEntreprises.cs et
-- EcrivainRapprochementEntreprises.cs. Identifiants 3300101 et suivants (personnes, identites et dossiers : meme numero).
-- Lot 39 : une entreprise est une PERSONNE (rcs.Personne) et ses noms dates (rcs.Identite) depuis RCS-004 (docs/reconstruction/modele-v3/personnes.md),
-- comme l'import les pose : le SIREN valide va a une seule personne (Personne.Siren), l'autre fiche du meme SIREN sous un AUTRE nom garde le sien
-- ecrit (Identite.SirenDeclare) -- l'import ne les reunit pas (personnes.md § 3, dossier 2011B00932) ; ce sont les doublons a rapprocher.
--
-- La liste d'ouverture : les dossiers d'une entreprise qui partage son SIREN (9 caracteres) avec une autre, ou qui a plusieurs dossiers.
--   ALPHA (3300101, radie) et ALPHA SAS (3300102)      meme SIREN 933000010     -> listes (doublon) ; le bloc 4 les rapproche
--   BETA NON RADIE (3300103) et BETA (3300104)         meme SIREN 933000028     -> listes (doublon) ; le rapprochement est refuse (non radie)
--   GAMMA (3300105 radie, 3300106)                     deux dossiers, sans SIREN -> listes (plusieurs dossiers) ; dissociee au bloc 8
--   DELTA (3300107, personne physique radiee)          SIREN 933000036, seul    -> NON liste (refus : ni doublon ni second dossier),
--                                                                                  retrouve par la recherche ; refus PP -> PM au bloc 3
--   EPSILON (3300108)                                  SIREN 933000044, seul    -> NON listee (jumeau de DELTA pour la liste : meme forme,
--                                                                                  sans doublon) ; corrigee aux blocs 10 et 11
-- Civilites de RIG_DEV : « PM » pour une personne morale, « MR » pour une personne physique (rec.Entreprise de la copie, lu le 20/12/2026).
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('PM'), ('MR')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature, Siren) VALUES
    (3300101, 'Morale', '933000010'), (3300102, 'Morale', NULL), (3300103, 'Morale', '933000028'), (3300104, 'Morale', NULL),
    (3300105, 'Morale', NULL), (3300107, 'Physique', '933000036'), (3300108, 'Morale', '933000044');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, Patronyme, Prenom) VALUES
    (3300101, 3300101, '933000010', 'PM', 'ALPHA RAPP SERVICES', NULL, NULL),
    (3300102, 3300102, '933000010', 'PM', 'ALPHA RAPP SERVICES SAS', NULL, NULL),
    (3300103, 3300103, '933000028', 'PM', 'BETA RAPP NON RADIE', NULL, NULL),
    (3300104, 3300104, '933000028', 'PM', 'BETA RAPP', NULL, NULL),
    (3300105, 3300105, NULL, 'PM', 'GAMMA RAPP', NULL, NULL),
    (3300107, 3300107, '933000036', 'MR', 'DELTA RAPP JEAN', 'DELTA RAPP', 'JEAN'),
    (3300108, 3300108, '933000044', 'PM', 'EPSILON RAPP', NULL, NULL);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ProvisoirementSans,
    CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur, Eirl,
    AutoEntrepreneurRegularise, DateCessation, DateRadiation, ProcedureCollective) VALUES
    (3300101, 3300101, 'B1', '2001B33001', '933000010', '20010101', 'C', 0, 0, '20200101', '5', 'C', 0, 0, 0, 0, 0, 0, 0, NULL, '20150101', NULL),
    (3300102, 3300102, 'B1', '2011B33002', '933000010', '20110101', 'C', 0, 0, '20200101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, NULL, NULL, NULL),
    (3300103, 3300103, 'B1', '2002B33003', '933000028', '20020101', 'C', 0, 0, '20200101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, NULL, NULL, NULL),
    (3300104, 3300104, 'B1', '2012B33004', '933000028', '20120101', 'C', 0, 0, '20200101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, NULL, NULL, NULL),
    (3300105, 3300105, 'B1', '2003B33005', NULL, '20030101', 'C', 0, 0, '20200101', '5', 'C', 0, 0, 0, 0, 0, 0, 0, NULL, '20160101', NULL),
    (3300106, 3300105, 'B2', '2013B33006', NULL, '20130101', 'C', 0, 0, '20200101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, NULL, NULL, NULL),
    (3300107, 3300107, 'A1', '2004A33007', '933000036', '20040101', 'C', 0, 0, '20200101', '5', 'C', 0, 0, 0, 0, 0, 0, 0, NULL, '20170101', NULL),
    (3300108, 3300108, 'B1', '2014B33008', '933000044', '20140101', 'C', 0, 0, '20200101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0, NULL, NULL, NULL);
SET IDENTITY_INSERT rec.DossierRcs OFF;

-- Les colonnes que les gestes de TRA-015 lisent et reportent (GestesEntreprises.cs), dans les tables v2.* que les jeux precedents ont
-- creees sans elles (int NULL, comme dans RIG_DEV). Une table absente compte pour zero (LectureEntreprises.TableV2Async).
IF OBJECT_ID(N'v2.PROCEDURE_COLLECTIVE') IS NOT NULL AND COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_RPRTR') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_RPRTR int NULL;
IF OBJECT_ID(N'v2.PROCEDURE_COLLECTIVE') IS NOT NULL AND COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_DSRCS') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_DSRCS int NULL;
IF OBJECT_ID(N'v2.PREVENTION') IS NOT NULL AND COL_LENGTH('v2.PREVENTION', 'PREVE_ID_RPRTR') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_ID_RPRTR int NULL;
IF OBJECT_ID(N'v2.PREVENTION') IS NOT NULL AND COL_LENGTH('v2.PREVENTION', 'PREVE_ID_DSRCS') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_ID_DSRCS int NULL;
IF OBJECT_ID(N'v2.PARTIE') IS NOT NULL AND COL_LENGTH('v2.PARTIE', 'PRT_ID_RPRTR') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_RPRTR int NULL;
IF OBJECT_ID(N'v2.DEBITEUR_END') IS NOT NULL AND COL_LENGTH('v2.DEBITEUR_END', 'DBEND_ID_RPRTR') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_ID_RPRTR int NULL;
IF OBJECT_ID(N'v2.DEBITEUR_END') IS NOT NULL AND COL_LENGTH('v2.DEBITEUR_END', 'DBEND_ID_INSCR') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_ID_INSCR int NULL;
IF OBJECT_ID(N'v2.NON_INSCRIT') IS NOT NULL AND COL_LENGTH('v2.NON_INSCRIT', 'NINSC_ID_RPRTR') IS NULL ALTER TABLE v2.NON_INSCRIT ADD NINSC_ID_RPRTR int NULL;

-- Les fonctions des trois boutons (PROCESSUS_ET_FONCTIONALITE de RIG_DEV, PROCVB6) : RCS_RAPP ouvre l'ecran (le banc la donne au role BANC,
-- DroitsDesGestes.cs) ; RCS_DISS et XENTREP au role BANC ici. Un agent qui n'a QUE RCS_RAPP (banc.l10.rapp, role BANC_L10, admis comme
-- l'agent du banc) ouvre l'ecran mais ne dissocie ni ne corrige : le refus des blocs 6 et 9.
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'RCS_RAPP') INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('RCS_RAPP', N'Rapprocher un dossier RCS à une entreprise', 'PROCVB6');
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'RCS_DISS') INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('RCS_DISS', N'Dissociation d''entreprise', 'PROCVB6');
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'XENTREP') INSERT INTO soc.Fonction (Code, Libelle, TypeV2) VALUES ('XENTREP', N'Correction d''une entreprise', 'PROCVB6');
IF NOT EXISTS (SELECT 1 FROM soc.RoleFonction WHERE Role = 'BANC' AND Fonction = 'RCS_DISS') INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC', 'RCS_DISS');
IF NOT EXISTS (SELECT 1 FROM soc.RoleFonction WHERE Role = 'BANC' AND Fonction = 'XENTREP') INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC', 'XENTREP');
IF NOT EXISTS (SELECT 1 FROM soc.Role WHERE Nom = 'BANC_L10') INSERT INTO soc.Role (Nom, Libelle) VALUES ('BANC_L10', 'Banc lot 10, rapprocher seulement');
IF NOT EXISTS (SELECT 1 FROM soc.RoleFonction WHERE Role = 'BANC_L10' AND Fonction = 'RCS_RAPP') INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC_L10', 'RCS_RAPP');
IF NOT EXISTS (SELECT 1 FROM soc.Compte WHERE CompteWindows = 'banc.l10.rapp')
BEGIN
    INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive)
    SELECT 'banc.l10.rapp', 'RAPP', 'Banc', 'BANCL10', 'M.', CodeGreffe, IdService, 0 FROM soc.Compte WHERE CompteWindows = 'banc.ecrans';
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC_L10' FROM soc.Compte WHERE CompteWindows = 'banc.l10.rapp';
END
