-- Jeu de LecteurRetentionActes (« Retention d'actes », PROC_ACTRET), lot 8 du plan « RIG v3 100 % fonctionnel ». Identifiants
-- 18011xx (lot 8 : a partir de 1800000). Ce qui est retenu ou ecarte, et pourquoi : PROC_ACTRET.attendu.
-- Les tables V2 lues, aux types de RIG_DEV (sys.columns de la copie de dev, 26/11/2026), seulement les colonnes lues ; rcs.Depot
-- existe deja dans le banc, v2.ACTE_DEPOSE est cree par PROC_ACTREJ.sql ou PROC_ACTREJ_CMD_WEB.sql (avant ce jeu). Si ce jeu cree
-- v2.CATEGORIE_DEPOT, il y met aussi la colonne que PROC_DASBEN.sql insere sans l'ajouter.
-- Les lignes passent par sp_executesql : une colonne ajoutee ci-dessus n'existe pas encore quand SQL Server compile le lot.
EXEC sp_executesql N'
-- Deux categories : « K », comptes annuels (comme B, G, J, K de RIG_DEV) ; « Y », un depot hors comptes annuels (un acte BEN, que
-- la V2 ne met pas en retention, Metier.cs:96).
INSERT INTO rcs.CategorieDepot (Code, EstComptesAnnuels)
SELECT ''K'', 1 WHERE NOT EXISTS (SELECT 1 FROM rcs.CategorieDepot WHERE Code = ''K'');
INSERT INTO rcs.CategorieDepot (Code, EstComptesAnnuels)
SELECT ''Y'', 0 WHERE NOT EXISTS (SELECT 1 FROM rcs.CategorieDepot WHERE Code = ''Y'');

SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1801101, ''Morale''), (1801102, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (1801101, 1801101, ''518011010'', NULL, N''RETENTION ALPHA SARL''),
    (1801102, 1801102, ''518011020'', NULL, N''RETENTION BETA SAS'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (1801101, 1801101, ''B1'', ''2026B81101'', ''518011010'', ''20200101'', ''C'', 0, ''20200101'', ''1'', 0, 0, 0, 0, 0),
    (1801102, 1801102, ''B1'', ''2026B81102'', ''518011020'', ''20200101'', ''C'', 0, ''20200101'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;

-- Les depots (numero, date, categorie, bilan confidentiel, resultat confidentiel, depot remplace).
SET IDENTITY_INSERT rcs.Depot ON;
INSERT INTO rcs.Depot (Id, NumeroDepot, DateDepot, CategorieDepot, EstConfidentiel, EstResultatConfidentiel, NumeroDepotRemplace) VALUES
    (1801111, ''T1801111'', DATEADD(DAY, -1, @aujourdhui), ''K'', 1, 0, NULL),
    (1801112, ''T1801112'', DATEADD(DAY, -2, @aujourdhui), ''K'', 1, 0, NULL),
    (1801113, ''T1801113'', DATEADD(DAY, -3, @aujourdhui), ''K'', 1, 0, NULL),
    (1801114, ''T1801114'', DATEADD(DAY, -4, @aujourdhui), ''K'', 1, 0, NULL),
    (1801115, ''T1801115'', DATEADD(DAY, -5, @aujourdhui), ''K'', 0, 1, NULL),
    (1801116, ''T1801116'', DATEADD(DAY, -6, @aujourdhui), ''K'', 1, 0, ''T1801199''),
    (1801117, ''T1801117'', DATEADD(DAY, -7, @aujourdhui), ''Y'', 1, 0, NULL),
    (1801118, ''T1801118'', DATEADD(DAY, -8, @aujourdhui), ''K'', 1, 0, NULL),
    (1801119, ''T1801119'', DATEADD(DAY, -9, @aujourdhui), ''K'', 0, 0, NULL);
SET IDENTITY_INSERT rcs.Depot OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdDepot, CodeProcessus, EtatAction) VALUES
    (1801121, 1801101, 1801111, ''DEPOT'', ''2''), (1801122, 1801101, 1801112, ''DEPOT'', ''2''),
    (1801123, 1801101, 1801113, ''DEPOT'', ''2''), (1801124, 1801101, 1801114, ''DEPOT'', ''2''),
    (1801125, 1801102, 1801115, ''DEPOT'', ''2''), (1801126, 1801101, 1801116, ''DEPOT'', ''2''),
    (1801127, 1801101, 1801117, ''DEPOT'', ''2''), (1801128, 1801101, 1801118, ''DEPOT'', ''2''),
    (1801129, 1801101, 1801119, ''DEPOT'', ''2'');
SET IDENTITY_INSERT rcs.Action OFF;

-- Les pieces. Une piece PRETE : etat GEIDE 1, numerisee (GUID VIDIGED), image a transferer (Metier.cs:129-132).
SET IDENTITY_INSERT rcs.ActeDepose ON;
INSERT INTO rcs.ActeDepose (Id, IdDepot, TypeActe, GuidDocument, EtatInfogreffe, EstImageATransferer, Ordre) VALUES
    -- 1801111, bilan confidentiel : bilan pret, declaration de confidentialite ABSENTE (1 piece prete sur 2) : retenu
    (1801131, 1801111, ''BILA'', NEWID(), ''1'', 1, 1),
    -- 1801112 : bilan pret, declaration presente mais NON NUMERISEE : retenu
    (1801132, 1801112, ''BILA'', NEWID(), ''1'', 1, 1), (1801133, 1801112, ''CONFI'', NULL, ''1'', 1, 1),
    -- 1801113 : bilan pret, declaration numerisee mais etat GEIDE 0 (« marquee a ne pas envoyer ») : retenu
    (1801134, 1801113, ''BILA'', NEWID(), ''1'', 1, 1), (1801135, 1801113, ''CONFI'', NEWID(), ''0'', 1, 1),
    -- 1801114 : bilan et declaration prets (2 sur 2) : ecarte, il n''est plus retenu -- jumeau retenu 1801111
    (1801136, 1801114, ''BILA'', NEWID(), ''1'', 1, 1), (1801137, 1801114, ''CONFI'', NEWID(), ''1'', 1, 1),
    -- 1801115, compte de resultat confidentiel : bilan et declaration prets, compte de resultat ABSENT (2 sur 3) : retenu
    (1801138, 1801115, ''BILA'', NEWID(), ''1'', 1, 1), (1801139, 1801115, ''CONFI'', NEWID(), ''1'', 1, 1),
    -- 1801116 : comme 1801111, mais depot remplace : ecarte (DPTRC_NUM_DEPOT_REMPLACE)
    (1801140, 1801116, ''BILA'', NEWID(), ''1'', 1, 1),
    -- 1801117 : comme 1801111, mais categorie hors comptes annuels : ecarte (R_CATEGORIED_COMPTES_ANNUEL)
    (1801141, 1801117, ''BILA'', NEWID(), ''1'', 1, 1),
    -- 1801118 : aucune piece prete (bilan non numerise) : ecarte (le EXISTS de la V2) -- jumeau retenu 1801112
    (1801142, 1801118, ''BILA'', NULL, ''1'', 1, 1),
    -- 1801119 : ni bilan ni resultat confidentiels : ecarte, jamais retenu
    (1801143, 1801119, ''BILA'', NEWID(), ''1'', 1, 1);
SET IDENTITY_INSERT rcs.ActeDepose OFF;
',
    N'@aujourdhui datetime', @aujourdhui;
