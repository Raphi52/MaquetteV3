-- Jeu de LecteurActesWebNonTransmis (« Actes web non transmis », PROC_ACTREJ_CMD_WEB), lot 2 du plan « ecrans retrouves
-- branches sur la base ». Identifiants 2001xx (lot 2 : a partir de 200000). Ce qui est retenu ou ecarte, et pourquoi :
-- PROC_ACTREJ_CMD_WEB.attendu.
-- Les tables V2 que le lecteur lit, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 25/11/2026),
-- seulement les colonnes lues (v2.DEPOT_RCS existe deja dans le banc).

-- Les dossiers (rcs.Identite et rcs.Dossier : meme identifiant).
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (200101, 'Morale'), (200102, 'Morale'), (200103, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (200101, 200101, '512000101', NULL, N'ACTES WEB ALPHA SARL'),
    (200102, 200102, '512000102', NULL, N'ACTES WEB BETA SAS'),
    (200103, 200103, '512000103', NULL, N'ACTES WEB GAMMA SARL');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (200101, 200101, 'B1', '2020B10101', '512000101', '20200101', 'C', 0, '20200101', '1', 0, 0, 0, 0, 0),
    (200102, 200102, 'B1', '2020B10102', '512000102', '20200101', 'C', 0, '20200101', '1', 0, 0, 0, 0, 0),
    (200103, 200103, 'B1', '2020B10103', '512000103', '20200101', 'C', 0, '20200101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;

-- Les depots et leurs actions (rcs.Action.IdDepot). Le depot 200122 a DEUX actions : une seule ligne par acte.
-- Le depot 200125 n'a aucune action : la V2 (INNER JOIN ACTION_RCS) ne le montre pas.
SET IDENTITY_INSERT rcs.Depot ON;
INSERT INTO rcs.Depot (Id, NumeroDepot, DateDepot, CategorieDepot) VALUES
    (200121, 'W200121', '20260101', 'A'), (200122, 'W200122', '20260101', 'A'), (200123, 'W200123', '20260101', 'A'), (200125, 'W200125', '20260101', 'A');
SET IDENTITY_INSERT rcs.Depot OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdDepot, CodeProcessus, EtatAction) VALUES
    (200131, 200101, 200121, 'DEPOT', '2'),
    (200132, 200102, 200122, 'DEPOT', '2'),
    (200133, 200102, 200122, 'MODIF', '2'),
    (200134, 200103, 200123, 'DEPOT', '2');
SET IDENTITY_INSERT rcs.Action OFF;
INSERT INTO rcs.TypeActe (Code, LibelleDeveloppe, Synonyme, NomPiece)
SELECT 'PVBANC', N'Procès-verbal d''assemblée', '1', '1' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeActe WHERE Code = 'PVBANC');

-- Les actes deposes.
SET IDENTITY_INSERT rcs.ActeDepose ON;
INSERT INTO rcs.ActeDepose (Id, IdDepot, TypeActe, Description, IdFluxCommandeWeb, CommandeWebLe, GuidDocument, Ordre) VALUES
    -- commande d'aujourd'hui, pas dans la GED, description saisie : retenu, « Commandes du jour »
    (200111, 200121, 'STA', N'Statuts mis à jour', 5001, DATEADD(HOUR, 10, @aujourdhui), NULL, 1),
    -- commande d'hier a 18 h (la borne du jour, autre cote), description NULL : celle de l'abrege ; retenu, plus ancienne
    (200112, 200122, 'PVBANC', NULL, 5002, DATEADD(HOUR, -6, @aujourdhui), NULL, 1),
    -- deja range dans la GED (GUID pose) : ecarte -- son jumeau retenu est 200112, meme depot
    (200113, 200122, 'STA', N'Statuts déjà en GED', 5003, DATEADD(HOUR, -6, @aujourdhui), NEWID(), 1),
    -- aucune commande web (flux NULL) : ecarte -- jumeau retenu 200111
    (200114, 200123, 'STA', N'Statuts non commandés', NULL, NULL, NULL, 1),
    -- depot sans action, donc sans dossier : ecarte (INNER JOIN de la V2)
    (200115, 200125, 'STA', N'Acte d''un dépôt sans action', 5005, DATEADD(HOUR, 9, @aujourdhui), NULL, 1);
SET IDENTITY_INSERT rcs.ActeDepose OFF;
