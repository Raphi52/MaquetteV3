-- Jeu de LecteurDivergencesBen (« Divergences BEN », PROC_DBEN_ALERT), lot 8 du plan « RIG v3 100 % fonctionnel ». Identifiants
-- 18013xx (lot 8 : a partir de 1800000). Ce qui est retenu ou ecarte, et pourquoi : PROC_DBEN_ALERT.attendu.
-- PROC_BEN.sql, joue avant (ordre des noms), pose deja deux divergences : l'ouverte, 1600131, entre aussi a cet ecran (PROC_DBEN_ALERT.attendu).
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1801301, 'Morale'), (1801302, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (1801301, 1801301, '518013010', NULL, N'DIVERGENCES ALPHA SARL'),
    (1801302, 1801302, '518013020', NULL, N'DIVERGENCES BETA SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
-- 1801302 est radie il y a 30 jours : « Dossiers radies » (le critere « Exclure les dossiers radies » de la V2).
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise, DateRadiation) VALUES
    (1801301, 1801301, 'B1', '2026B81301', '518013010', '20200101', 'C', 0, '20200101', '1', 0, 0, 0, 0, 0, NULL),
    (1801302, 1801302, 'B1', '2026B81302', '518013020', '20200101', 'C', 0, '20200101', '1', 0, 0, 0, 0, 0, DATEADD(DAY, -30, @aujourdhui));
SET IDENTITY_INSERT rcs.Dossier OFF;

-- Les motifs que « Terminer le signalement » ecrit, comme l'import les pose dans tout greffe.
INSERT INTO rcs.MotifDivergence (Code, Libelle, EstAccepte) VALUES ('DPABSBE', N'Divergence déjà portée (Absence BE)', 1), ('DPDOUBLON', N'Divergence déjà portée (Doublon)', 1);
INSERT INTO rcs.TypeDivergence (Code, Libelle) VALUES ('DIV18A', N'Bénéficiaire absent'), ('DIV18B', N'Date de naissance différente');
SET IDENTITY_INSERT rcs.Divergence ON;
INSERT INTO rcs.Divergence (Id, IdDossier, Demandeur, CreeLe, Statut) VALUES
    -- ouverte, dossier actif, deux references : retenue (la plus ancienne des miennes)
    (1801311, 1801301, 'GREFFE DE TEST', DATEADD(DAY, -10, @aujourdhui), 0),
    -- ouverte, dossier radie : retenue, « Dossiers radies »
    (1801312, 1801302, 'INPI', DATEADD(DAY, -5, @aujourdhui), 0),
    -- traitee (statut 1) : ecartee -- jumeau retenu 1801311, meme dossier
    (1801313, 1801301, 'INPI', DATEADD(DAY, -8, @aujourdhui), 1);
SET IDENTITY_INSERT rcs.Divergence OFF;
SET IDENTITY_INSERT rcs.DivergenceDetail ON;
INSERT INTO rcs.DivergenceDetail (Id, IdDivergence, TypeDivergence) VALUES
    (1801331, 1801311, 'DIV18A'), (1801332, 1801311, 'DIV18B'), (1801333, 1801312, 'DIV18B'), (1801334, 1801313, 'DIV18A');
SET IDENTITY_INSERT rcs.DivergenceDetail OFF;

-- Lot 7 du plan-0b5d53ce : « Terminer le signalement » (EcrivainDivergencesBen.cs) ecrit DIVER_DATE_MODIFICATION, DIVER_CODE_MOTIF,
-- DIVER_COMMENTAIRES_MOTIF (types de RIG_DEV) ; 1801312 (INPI) est un signalement DEMATERIALISE (origine « Signalement », que seule la
-- reception du message du portail ecrit : EcrivainDivergencesBen.cs, point 3) : RIG v2 ne le termine pas (_AllowTerminer, OPE_SIGNALEMENTS.cs:769-775).
-- Jumeau : 1801311, saisi au greffe, sans origine.
UPDATE rcs.Divergence SET Origine = N'Signalement', Emetteur = N'Infogreffe' WHERE Id = 1801312;

-- Le numero d'un signalement recu du portail (lot 32 du plan-9ec7f16d) ; ses lignes : Jeux/Apres/PROC_DBEN_ALERT.sql.
IF OBJECT_ID(N'v2.DIVERGENCE_DEMAT') IS NULL
    CREATE TABLE v2.DIVERGENCE_DEMAT (DIVDMT_ID_DIVDMT int NOT NULL PRIMARY KEY, DIVDMT_ID_DIVER int NOT NULL, DIVDMT_NUM_DIV varchar(20) NULL, DIVDMT_JSON varchar(max) NULL, DIVDMT_DATE_CREATION datetime NULL, DIVDMT_DATE_RECEP datetime NULL);
