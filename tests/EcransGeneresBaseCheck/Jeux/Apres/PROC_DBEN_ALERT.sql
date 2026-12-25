-- Jeu Apres : joue plus tot, ses beneficiaires entreraient dans les listes de PROC_BE et PROC_BEN.
-- Lot 32 du plan-9ec7f16d (25/12/2026) : les signalements recus du portail (DecisionsSignalementV2.cs). Le dossier 1801301 a deux beneficiaires presents et un parti.
IF COL_LENGTH('v2.DEMANDE', 'DMND_DATE_MODIFICATION') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_DATE_MODIFICATION datetime NULL;
INSERT INTO rcs.TypeDivergence (Code, Libelle, LibelleAbrege) SELECT 'BE_DIV_ABS', N'Absence d''enregistrement', N'Absence' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeDivergence WHERE Code = 'BE_DIV_ABS');
INSERT INTO rcs.MotifDivergence (Code, Libelle, EstAccepte, CodeInfogreffe) VALUES ('NF', N'Non fondée', 0, '33'), ('AUT', N'Autres', 0, NULL);
-- La societe porte son nom par son inscription (rcs.InscritMoral).
INSERT INTO rcs.DossierMorale (IdDossier, IdIdentite) SELECT 1801301, 1801301 WHERE NOT EXISTS (SELECT 1 FROM rcs.DossierMorale WHERE IdDossier = 1801301);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1801303, 'Physique'), (1801304, 'Physique'), (1801305, 'Physique');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, Patronyme, Prenoms, DateNaissance) VALUES (1801303, 1801303, N'DUPRÉ', N'Paul Henri', '19700102'), (1801304, 1801304, N'MARTIN', N'Zoé', NULL), (1801305, 1801305, N'PARTI', N'Jean', NULL);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.BeneficiaireEffectif ON;
INSERT INTO rcs.BeneficiaireEffectif (Id, IdDossier, IdIdentite, EstSupprime) VALUES (1801341, 1801301, 1801303, 0), (1801342, 1801301, 1801304, 0), (1801343, 1801301, 1801305, 1);
SET IDENTITY_INSERT rcs.BeneficiaireEffectif OFF;
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_CODE_PROSS, DMND_ETAT_DEMANDE, DMND_EN_COURS, DMND_NOM_UTILISATEUR) VALUES
    (1801351, 'D9900001351', 'DBEN', 'Q', 0, NULL), (1801352, 'D9900001352', 'DBEN', 'Q', 0, NULL), (1801353, 'D9900001353', 'DBEN', 'Q', 0, NULL), (1801354, 'D9900001354', 'DBEN', 'O', 0, NULL), (1801355, 'D9900001355', 'DBEN', 'Q', 1, 'DUPONT');
SET IDENTITY_INSERT rcs.Divergence ON;
INSERT INTO rcs.Divergence (Id, IdDossier, IdDemande, Demandeur, SirenDemandeur, Description, CreeLe, Statut, Origine, Emetteur, EtatAvancement, EtatTraitement, MotifDivergence, DateTraitement) VALUES
    -- a etudier, le beneficiaire signale n'a pas ete retrouve
    (1801321, 1801301, 1801351, 'BANQUE UN', '999999991', N'Date de naissance à revoir', DATEADD(DAY, -9, @aujourdhui), -1, N'Signalement', N'Infogreffe', 'Enregistre', NULL, NULL, NULL),
    -- a etudier, l'absence de toute declaration, que le dossier contredit : ne s'accepte pas
    (1801322, 1801301, 1801352, 'BANQUE DEUX', NULL, NULL, DATEADD(DAY, -8, @aujourdhui), -1, N'Signalement', N'Infogreffe', 'Enregistre', NULL, NULL, NULL),
    -- a etudier, beneficiaire retrouve : s'accepte tel quel
    (1801323, 1801301, 1801353, 'BANQUE TROIS', NULL, NULL, DATEADD(DAY, -7, @aujourdhui), -1, N'Signalement', N'Infogreffe', 'Enregistre', NULL, NULL, NULL),
    -- refuse, pas encore envoye au portail : se remet en vigueur
    (1801324, 1801301, 1801354, 'BANQUE QUATRE', NULL, NULL, DATEADD(DAY, -6, @aujourdhui), 2, N'Signalement', N'Infogreffe', 'Refuse', 'AEnvoyer', 'NF', NULL),
    -- refuse et envoye : hors de la liste, et ne se remet plus en vigueur -- jumeau 1801324
    (1801325, 1801301, 1801354, 'BANQUE CINQ', NULL, NULL, DATEADD(DAY, -6, @aujourdhui), 2, N'Signalement', N'Infogreffe', 'Refuse', 'Envoye', 'NF', DATEADD(DAY, -5, @aujourdhui)),
    -- a etudier, mais sa demande est ouverte par un autre agent
    (1801326, 1801301, 1801355, 'BANQUE SIX', NULL, NULL, DATEADD(DAY, -4, @aujourdhui), -1, N'Signalement', N'Infogreffe', 'Enregistre', NULL, NULL, NULL);
SET IDENTITY_INSERT rcs.Divergence OFF;
INSERT INTO v2.DIVERGENCE_DEMAT (DIVDMT_ID_DIVDMT, DIVDMT_ID_DIVER, DIVDMT_NUM_DIV) VALUES (1801321, 1801321, '9001'), (1801322, 1801322, '9002'), (1801323, 1801323, '9003'), (1801324, 1801324, '9004'), (1801325, 1801325, '9005'), (1801326, 1801326, '9006');
SET IDENTITY_INSERT rcs.DivergenceDetail ON;
INSERT INTO rcs.DivergenceDetail (Id, IdDivergence, TypeDivergence, IdBeneficiaireEffectif, NomSignale) VALUES
    (1801361, 1801321, 'DIV18B', NULL, N'Nom=DUPRE;Prenoms=Paul;IsTrouve=0;IsTous=0'), (1801362, 1801322, 'BE_DIV_ABS', NULL, N'Nom=;Prenoms=;IsTrouve=0;IsTous=1'), (1801363, 1801323, 'DIV18B', 1801342, N'Nom=Martin;Prenoms=ZOE;IsTrouve=1;IsTous=0'),
    (1801364, 1801324, 'DIV18B', 1801342, N'Nom=Martin;Prenoms=ZOE;IsTrouve=1;IsTous=0'), (1801365, 1801325, 'DIV18B', 1801342, N'Nom=Martin;Prenoms=ZOE;IsTrouve=1;IsTous=0'), (1801366, 1801326, 'DIV18B', 1801342, N'Nom=Martin;Prenoms=ZOE;IsTrouve=1;IsTous=0');
SET IDENTITY_INSERT rcs.DivergenceDetail OFF;
INSERT INTO rcs.DivergenceRapport (IdDivergenceDetail, TypeRapport, CodeRapport, Description) VALUES (1801361, 'Erreur', 3, N'introuvable'), (1801361, 'Avertissement', 5, N'1 divergence'), (1801362, 'Erreur', 8, N'une déclaration');
