-- Jeu de LecteurDiligencesRcs et EcrivainDiligencesRcs (« Diligences RCS », PROC_MDIL), lot 3 du plan « RIG v3 100 %
-- fonctionnel » (plan-676a4b19). Identifiants 1 313 xxx. Tables aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de
-- SQL-DEV\DEV, lu le 26/11/2026), creees si absentes, completees sinon ; lignes par sp_executesql (voir PROC_MJUD.sql).
-- MDIL lit TOUTES les diligences d'un dossier (DiligenceRcs.GetDiligencesRcsByDossier, sans filtre) : les diligences des jeux
-- des relances et injonctions (PROC_DBE_*, PROC_DCA_*) et de Program.cs sont aussi dans sa liste (PROC_MDIL.attendu les cite).
-- Les dossiers de ce jeu ont des numeros de gestion 2027B13xxx : ils passent en tete (numero decroissant).
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_ID_DLGRC') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_ID_DLGRC int NULL;
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_ID_DSRCS') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_ID_DSRCS int NULL;

-- Les references, aux libelles de RIG_DEV pour les natures (NATURE_DILIGENCE lue le 26/11/2026). L'etat de relance « 5 » (A faire
-- 3eme phase) n'est porte que par ce jeu : la recherche par etat ne rend que la diligence 1313101.
INSERT INTO rcs.NatureDiligence (Code, Libelle) VALUES
    ('AIMPA', 'Alerte immatriculation A principale'), ('JMOAP', 'Injonction modification A principal'),
    ('RIMBS', 'Relance immatriculation B second');
SET IDENTITY_INSERT rcs.ParametreDiligence ON; INSERT INTO rcs.ParametreDiligence (Id, AEditionsDifferees, NonDistribue, AAstreinte, TauxAstreinte, Npai)
    VALUES (1313301, 0, 1, 1, 12.50, 0); SET IDENTITY_INSERT rcs.ParametreDiligence OFF;

-- Les dossiers (rcs.Identite et rec.DossierRcs : meme identifiant) et l'action de la diligence 1313101 ; l'action 1313003
-- n'a pas de dossier.
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1313001, 'Morale'), (1313002, 'Morale'), (1313005, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (1313001, 1313001, '513130001', NULL, N'MDIL ALPHA SARL'), (1313002, 1313002, '513130002', NULL, N'MDIL BETA SAS'),
    (1313005, 1313005, '513130005', NULL, N'PARTAGE GAMMA SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', '2027B' + RIGHT(CAST(v.Id AS varchar(7)), 5), v.Siren, '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0
FROM (VALUES (1313001, '513130001'), (1313002, '513130002'), (1313005, '513130005')) AS v (Id, Siren);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
    (1313001, 1313001, NULL, 'AIMPA', 'C', 'V', 0), (1313003, NULL, NULL, 'AIMPA', 'C', 'V', 0),
    -- Lot 56 : l'action 1313004 du dossier 1313005 porte DEUX diligences (1313104, 1313105), comme une SDCA qui en porte une par exercice.
    (1313004, 1313005, NULL, 'SDCA', 'C', 'V', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;

-- Les diligences. 1313101 par son action (dossier 1313001), avec ses parametres et deux relances : « Avec relance ».
-- 1313102 sans action, par un exercice (dossier 1313002, la branche EXERCICE de GetDiligencesRcsByDossier) : « Sans relance ».
-- 1313103 : son action n'a pas de dossier, aucun exercice : ecartee -- jumeau retenu : 1313101.
EXEC sp_executesql N'
INSERT INTO rcs.MotifDiligence (Code) VALUES (''M1''), (''ABCDE'');
INSERT INTO rcs.TypeRelance (Code) VALUES (''RIMM'');
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance,
    OrigineInformation, MotifDiligence, DateRegularisation, ValeurAttendue, IdParametreDiligence) VALUES
    (1313101, 1313001, ''AIMPA'', ''1'', ''5'', ''GRF'', ''M1'', NULL, ''Un extrait'', 1313301),
    (1313102, NULL, ''JMOAP'', ''1'', NULL, NULL, NULL, ''20260115'', NULL, NULL),
    (1313103, 1313003, ''AIMPA'', ''1'', NULL, NULL, NULL, NULL, NULL, NULL),
    (1313104, 1313004, ''JMOAP'', ''1'', NULL, NULL, NULL, NULL, NULL, NULL),
    (1313105, 1313004, ''JMOAP'', ''1'', NULL, NULL, NULL, NULL, NULL, NULL); SET IDENTITY_INSERT rcs.Diligence OFF;
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DLGRC, EXRCC_ID_DSRCS) VALUES (1313401, ''20251231'', 1313102, 1313002);
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance) VALUES
    (1313201, 1313101, 1, ''20260201'', ''20260301'', ''RIMM''), (1313202, 1313101, 2, ''20260305'', NULL, ''RIMM''); SET IDENTITY_INSERT rcs.Relance OFF;';
