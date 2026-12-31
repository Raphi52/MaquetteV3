-- Jeu des CREANCES du lot 12 (plan-676a4b19) : « Ajouter une créance » (PROC_ADDCREANCE), « Intégrer des créances »
-- (PROC_INTEGCREANCE) et « Modifier une créance » (PROC_MODCREANCE) lisent les memes tables : leurs lignes sont TOUTES ici
-- (PROC_INTEGCREANCE.sql et PROC_MODCREANCE.sql n'en ajoutent pas). Identifiants 22020xx (PC), 22021xx (creances transitoires),
-- 22022xx (creances PC), 22023xx (creanciers PC), 22024xx (demande du verrou). Types : ceux de RIG_DEV (SSDT
-- RigDatabase\dbo\Tables\CREANCE_TRANSITOIRE.sql, CREANCE_PC.sql, CREANCIER_PC.sql, PROCEDURE_COLLECTIVE.sql), colonnes lues et
-- ecrites ; cles sans IDENTITY (GesteEnCours.InsererAsync prend MAX + 1), les DEFAULT de RIG_DEV donnes par l'ecrivain.

-- Par sp_executesql : les colonnes ajoutees ci-dessus n'existent pas encore quand SQL Server compile le lot.
EXEC sp_executesql N'
INSERT INTO jeu.EtatCreanceV2 (R_ETATCREANC_VALEUR, R_ETATCREANC_LIBELLE_ECRAN)
SELECT v.c, v.l FROM (VALUES (''0'', ''Admise''), (''2'', ''Contestée''), (''6'', ''Ordonnance sans débat'')) AS v (c, l)
WHERE NOT EXISTS (SELECT 1 FROM jeu.EtatCreanceV2 AS e WHERE e.R_ETATCREANC_VALEUR = v.c);

-- Trois PC : ouverte en 2015 (avis d admission : l admission s y integre), ouverte en 2005 (avant le 15/02/2009 : RIG v2 cree une
-- instance, la V3 refuse), ouverte en 2016 et tenue par une demande en cours (verrou de RIG v2, sequenceur 2P).
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_DATE_OUVERTURE, PRCLL_ETAT_INFO, PRCLL_COMPTEUR_MAJ,
    PRCLL_DATE_MAJ) VALUES
    (2202001, ''L12PC0001'', ''PC CREANCES ALPHA'', ''20150310'', ''4'', 3, ''20150310''),
    (2202002, ''L12PC0002'', ''PC CREANCES BETA'', ''20050601'', ''1'', 1, ''20050601''),
    (2202003, ''L12PC0003'', ''PC VERROUILLEE GAMMA'', ''20160104'', ''1'', 1, ''20160104'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, CreeLe, EstEnCours, NomAgent)
VALUES (2202401, ''26220000401'', ''S'', ''MODCREA'', DATEADD(HOUR, 8, @aujourdhui), 1, ''VERROU AGENT'');
INSERT INTO jeu.DemandeObjet (IdObjet, IdDemande, Nature, Valeur) VALUES (2202451, 2202401, ''Procedure'', ''2202003'');

-- Deux creances admises : celle de 2202101 (integree), et une de la PC verrouillee.
INSERT INTO jeu.CreancierV2 (CREPC_ID_CREPC, CREPC_SUBROGE, CREPC_CIVILITE, CREPC_NOM, CREPC_MODE_PRESENTATION, CREPC_SIREN) VALUES
    (2202301, 0, ''SOCIETE'', ''CREANCIER INTEGRE A'', ''A'', ''912000001''),
    (2202302, 0, ''M.'', ''CREANCIER VERROU F'', ''A'', NULL);
INSERT INTO jeu.CreanceNommeeV2 (CRNPC_ID_CRNPC, CRNPC_ID_PRCLL, CRNPC_NUM_ORDRE, CRNPC_ID_CREPC, CRNPC_MONNAIE, CRNPC_NATURE_CREANCE, CRNPC_ETAT_CREANCE,
    CRNPC_ADMIS_PRIVI_ECHU, CRNPC_ADMIS_CHIRO_ECHU) VALUES
    (2202201, 2202001, 1, 2202301, ''EUR'', ''Nature'', ''0'', 1000.00, NULL),
    (2202202, 2202003, 1, 2202302, ''EUR'', ''Nature'', ''0'', NULL, 75.50);

-- Les creances transitoires.
INSERT INTO jeu.CreanceRecueV2 (CRTRA_ID_CRTRA, CRTRA_DATE_CREATION, CRTRA_DATE_INSERTION_RIG, CRTRA_NATURE_ERREUR, CRTRA_NUM_PC, CRTRA_CIVILITE_CR,
    CRTRA_NOM_CR, CRTRA_ADMIS_PRIVI_ECHU, CRTRA_ADMIS_CHIRO_ECHU, CRTRA_REJETE, CRTRA_NATURE_CREANCE_ADM, CRTRA_ETAT_CREANCE, CRTRA_DATE_ACTE,
    CRTRA_CREANCE_IS_CONTESTE, CRTRA_DEFAUT_REPONSE, CRTRA_NOM_FICHIER) VALUES
    -- integree il y a 3 jours (sa creance PC est 2202201) : Validee ; ECARTEE de « Intégrer » -- jumeau retenu 2202102 (meme PC)
    (2202101, DATEADD(DAY, -3, @aujourdhui), DATEADD(DAY, -3, @aujourdhui), NULL, ''L12PC0001'', ''SOCIETE'', ''CREANCIER INTEGRE A'', 1000.00, NULL, NULL, NULL, ''0'', NULL, 0, 0, ''AMITEL''),
    -- en attente, admission sur la PC de 2015, nature admise : s integre (PROC_INTEGCREANCE.gestes, bloc 3)
    (2202102, DATEADD(HOUR, 9, DATEADD(DAY, -2, @aujourdhui)), NULL, NULL, ''L12PC0001'', ''SOCIETE'', ''CREANCIER ATTENTE B'', NULL, 250.75, NULL, ''Prêt'', ''0'', NULL, 0, 0, ''AMITEL''),
    -- en erreur : sa PC n existe pas (IntegrationCreances.cs:110)
    (2202103, DATEADD(HOUR, 10, DATEADD(DAY, -2, @aujourdhui)), NULL, ''PC absente en base'', ''L12PCXXXX'', ''M.'', ''CREANCIER ERREUR C'', 10.00, NULL, NULL, NULL, ''0'', NULL, 0, 0, ''AMITEL''),
    -- contestation (date de l acte, montant conteste en rejete) : la V3 ne l integre pas (une instance dans RIG v2)
    (2202104, DATEADD(HOUR, 9, DATEADD(DAY, -1, @aujourdhui)), NULL, NULL, ''L12PC0001'', ''MME'', ''CREANCIER CONTESTE D'', NULL, NULL, 500.00, NULL, ''2'', DATEADD(DAY, -30, @aujourdhui), 1, 0, ''AMITEL''),
    -- admission sur la PC de 2005 : la V3 ne l integre pas (une instance dans RIG v2)
    (2202106, DATEADD(HOUR, 8, DATEADD(DAY, -2, @aujourdhui)), NULL, NULL, ''L12PC0002'', ''SOCIETE'', ''CREANCIER ANCIEN E'', 300.00, NULL, NULL, NULL, ''0'', NULL, 0, 0, ''AMITEL''),
    -- une ligne de fichier vide (ni PC, ni creancier, ni montant) : AFaire
    (2202107, DATEADD(DAY, -4, @aujourdhui), NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 0, 0, ''CABINET12'');
',
    N'@aujourdhui datetime', @aujourdhui;
