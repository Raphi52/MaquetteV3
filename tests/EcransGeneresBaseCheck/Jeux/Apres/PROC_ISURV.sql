-- Jeu de « Injonctions des surveillances » (PROC_ISURV), pose juste avant ses gestes (PROC_ISURV.gestes). Lot 10 du plan-9ec7f16d, 23/12/2026. La surveillance SDUREE du juge commis :
-- sa requete de RIG_DEV bornee aux dossiers des lots, ses reglages ISURV, les references (cabinet du 15/01/2099, code affaire INJ18, decision OPRBE18) de Jeux/PROC_DBE_INJ.sql.
-- 1431101 et 1431102 : relance 1 echue, sans injonction ; 1431103, leur jumeau : relance d'hier, delai en cours ; 1431104 : une
-- cessation la decoche d'office (« À vérifier »), la console ne l'enjoint pas.
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES
    (1431101, 'Morale'),
    (1431102, 'Morale'),
    (1431103, 'Morale'),
    (1431104, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, NomVoie, CodePostal, Localite, Pays) VALUES
    (1431101, '1', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431102, '2', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431103, '3', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431104, '4', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (Id, IdPersonne, SirenDeclare, Denomination) VALUES
    (1431101, 1431101, '514311018', N'EXPIREE ENJOINTE SAS'),
    (1431102, 1431102, '514311026', N'EXPIREE A ENJOINDRE SAS'),
    (1431103, 1431103, '514311034', N'EXPIREE RELANCEE HIER SAS'),
    (1431104, 1431104, '514311042', N'EXPIREE SANS ACTIVITE SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise, DateCessation, DateFormaliteCessation) VALUES
    (1431101, 1431101, 'B1', '2001B31101', '514311018', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431102, 1431102, 'B1', '2001B31102', '514311026', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431103, 1431103, 'B1', '2001B31103', '514311034', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431104, 1431104, 'B1', '2001B31104', '514311042', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, DATEADD(MONTH, -4, @aujourdhui), DATEADD(MONTH, -4, @aujourdhui));
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO jeu.InscritMoral (IdDossier, FormeJuridique, Denomination) VALUES
    (1431101, 'SAS43', N'EXPIREE ENJOINTE SAS'),
    (1431102, 'SAS43', N'EXPIREE A ENJOINDRE SAS'),
    (1431103, 'SAS43', N'EXPIREE RELANCEE HIER SAS'),
    (1431104, 'SAS43', N'EXPIREE SANS ACTIVITE SAS');
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME, ETBLS_NUM_ORDRE) VALUES
    (1431101, 1431101, 1431101, 'SPM', 0, 1),
    (1431102, 1431102, 1431102, 'SPM', 0, 1),
    (1431103, 1431103, 1431103, 'SPM', 0, 1),
    (1431104, 1431104, 1431104, 'SPM', 0, 1);
INSERT INTO jeu.Dirigeant (Id, IdDossier, Ordre, EstSupprime, Fonction, IdAdresse, EstPhysique, Civilite, Patronyme, NomUsage, Prenom, Prenoms, DateNaissance, LieuNaissance) VALUES
    (1431101, 1431101, 1, 0, 'PRPM', 1431101, 1, 'MR', 'DURAND1', 'DURAND1', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431102, 1431102, 1, 0, 'PRPM', 1431102, 1, 'MR', 'DURAND2', 'DURAND2', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431103, 1431103, 1, 0, 'PRPM', 1431103, 1, 'MR', 'DURAND3', 'DURAND3', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431104, 1431104, 1, 0, 'PRPM', 1431104, 1, 'MR', 'DURAND4', 'DURAND4', 'Paul', 'Paul Louis', '19400512', 'LYON');
EXEC sp_executesql N'
UPDATE rcs.DossierMorale SET DateExpiration = DATEADD(MONTH, -6, @aujourdhui) WHERE IdDossier BETWEEN 1431101 AND 1431104;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, CodeProcessus, EtatAction, NumeroArrivee, DateArrivee) SELECT v.Id, v.Id, ''SDUREE'', ''2'', CONCAT(''26r9'', v.Id % 100000), ''20260301'' FROM (VALUES (1431101), (1431102), (1431103), (1431104)) AS v (Id);
SET IDENTITY_INSERT rcs.Action OFF;
SET IDENTITY_INSERT rcs.Diligence ON;
INSERT INTO rcs.Diligence (Id, IdActionRcs, OrigineInformation, NatureDiligence, MotifDiligence, EtatDiligence, EtatRelance) SELECT v.Id, v.Id, ''G'', ''SDUREE'', ''NP'', ''1'', ''2'' FROM (VALUES (1431101), (1431102), (1431103), (1431104)) AS v (Id);
SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON;
INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, Auteur, Intervenant, DateRelance, TypeRelance, DateLimite, EstFacturee)
SELECT v.Id, v.Id, 1, ''3'', ''1'', DATEADD(DAY, v.J, @aujourdhui), ''S'', DATEADD(MONTH, 1, DATEADD(DAY, v.J, @aujourdhui)), 0 FROM (VALUES (1431101, -90), (1431102, -90), (1431103, -1), (1431104, -90)) AS v (Id, J);
SET IDENTITY_INSERT rcs.Relance OFF;', N'@aujourdhui datetime', @aujourdhui;
SET IDENTITY_INSERT rcs.ReglageDiligence ON;
INSERT INTO rcs.ReglageDiligence (Id, Niveau, NatureDiligence, CodeProcessus, Ordre, TypeParametre, Nom, Valeur) VALUES
    (1431151, 'Nature', 'SDUREE', 'RSURV', 1, 'Maquette', 'CodeParamEdition', N'SURV_REGUL_123100'),
    (1431152, 'Nature', 'SDUREE', 'RSURV', 1, 'Metier', 'DelaiRelance', N'Mois=1'),
    (1431153, 'Nature', 'SDUREE', 'RSURV', NULL, 'CritereRecherche', 'TypeDossier', N'B,C,D'),
    (1431154, 'Nature', 'SDUREE', 'RSURV', NULL, 'Sql', 'Select', N'DSSRC_ID_DSRCS'),
    (1431155, 'Nature', 'SDUREE', 'RSURV', 1, 'Maquette', 'FileImpression', N'AMIRCSRBE'),
    (1431156, 'Nature', 'SDUREE', 'RSURV', 1, 'Sql', 'SqlSelect', N'SELECT DISTINCT dbo.DOSSIER_RCS.*, dbo.INSCRIT_PM.*
FROM dbo.DOSSIER_RCS
INNER JOIN dbo.INSCRIT_PM ON dbo.DOSSIER_RCS.DSSRC_ID_DSRCS = dbo.INSCRIT_PM.INSPM_ID_DSRCS
WHERE (GETDATE() > dbo.INSCRIT_PM.INSPM_EXPIRATION_PM)
AND DSSRC_DATE_RADIATION IS NULL
AND INSPM_DATE_DISSOLUTION IS NULL AND DSSRC_ID_DSRCS BETWEEN 1431001 AND 1431199'),
    (1431157, 'Nature', 'SDUREE', 'RSURV', NULL, 'Maquette', 'EditionListAspose', N'1'),
    (1431158, 'Nature', 'SDUREE', 'RSURV', NULL, 'Maquette', 'CodeParamEditionListAspose', N'LRNJUGCOM_1_LIST_IMP'),
    (1431159, 'Nature', 'SDUREE', 'ISURV', NULL, 'CritereMetier', 'CodeAffaire', N'INJ18'),
    (1431160, 'Nature', 'SDUREE', 'ISURV', NULL, 'CritereMetier', 'NatureAffaire', N'INJ18'),
    (1431161, 'Nature', 'SDUREE', 'ISURV', NULL, 'CritereMetier', 'ActeSaisine', N'SO8'),
    (1431162, 'Nature', 'SDUREE', 'ISURV', NULL, 'CritereMetier', 'TypeDecision', N'OPRBE18'),
    (1431163, 'Nature', 'SDUREE', 'ISURV', NULL, 'CritereMetier', 'DesignationDemandeur', N'Juge commis à la surveillance du registre du commerce et des sociétés'),
    (1431164, 'Nature', 'SDUREE', 'ISURV', NULL, 'CritereMetier', 'CiviliteDemandeur', N'MR'),
    (1431165, 'Nature', 'SDUREE', 'ISURV', NULL, 'CritereMetier', 'ForcerDiffere', N'0'),
    (1431166, 'Nature', 'SDUREE', 'ISURV', NULL, 'CritereMetier', 'Astreinte', N'0'),
    (1431167, 'Nature', 'SDUREE', 'ISURV', NULL, 'CritereMetier', 'ApresAvise', N'CITA'),
    (1431168, 'Nature', 'SDUREE', 'ISURV', NULL, 'CritereMetier', 'TraitementNpai', N'MENTION'),
    (1431169, 'Nature', 'SDUREE', 'ISURV', NULL, 'CritereMetier', 'ModaliteRetraitRole', N'ORDO'),
    (1431170, 'Nature', 'SDUREE', 'ISURV', NULL, 'CritereMetier', 'ModeFactu', N'T');
SET IDENTITY_INSERT rcs.ReglageDiligence OFF;
-- Le groupe du juge commis demande la date limite pour deposer (DelaiInjonction = DTLIMIT), comme les deux groupes d'injonction de RIG_DEV.
INSERT INTO rcs.GroupeDiligence (GestionDiligence, Code, Libelle, Ordre) SELECT 'INJ', 'JugeCommis', N'Surveillances Juge Commis', 2 WHERE NOT EXISTS (SELECT 1 FROM rcs.GroupeDiligence WHERE Code = 'JugeCommis');
UPDATE rcs.NatureDiligence SET GroupeDiligence = 'JugeCommis' WHERE Code = 'SDUREE';
INSERT INTO rcs.ReglageDiligence (Niveau, GroupeDiligence, Nom, Valeur) VALUES ('Groupe', 'JugeCommis', 'DelaiInjonction', N'DTLIMIT');
