-- Jeu de LecteurActesRejetes et EcrivainActesRejetes (« Actes rejetes », PROC_ACTREJ), lot 8 du plan « RIG v3 100 %
-- fonctionnel ». Identifiants 18012xx (lot 8 : a partir de 1800000). Ce qui est retenu ou ecarte : PROC_ACTREJ.attendu ; les
-- gestes : PROC_ACTREJ.gestes.
-- Les tables V2 lues, aux types de RIG_DEV (sys.columns de la copie de dev, 26/11/2026), seulement les colonnes lues. Ce jeu
-- passe AVANT PROC_ACTREJ_CMD_WEB.sql (ordre des noms) : s'il cree v2.ACTE_DEPOSE, il y met aussi les colonnes que ce jeu-la
-- insere sans les ajouter. v2.DEPOT_RCS existe deja dans le banc.

-- Les dossiers (rcs.Identite et rcs.Dossier : meme identifiant).
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1801201, 'Morale'), (1801202, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (1801201, 1801201, '518012010', NULL, N'ACTES REJETES ALPHA SARL'),
    (1801202, 1801202, '518012020', NULL, N'ACTES REJETES BETA SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (1801201, 1801201, 'B1', '2026B81201', '518012010', '20200101', 'C', 0, '20200101', '1', 0, 0, 0, 0, 0),
    (1801202, 1801202, 'B1', '2026B81202', '518012020', '20200101', 'C', 0, '20200101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;

-- Les depots et leurs actions. Le depot 1801213 n'a aucune action : la V2 (INNER JOIN ACTION_RCS) ne montre pas ses actes.
SET IDENTITY_INSERT rcs.Depot ON;
INSERT INTO rcs.Depot (Id, NumeroDepot, DateDepot, CategorieDepot) VALUES (1801211, 'R1801211', '20260101', 'A'), (1801212, 'R1801212', '20260101', 'A'), (1801213, 'R1801213', '20260101', 'A');
SET IDENTITY_INSERT rcs.Depot OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdDepot, CodeProcessus, EtatAction) VALUES
    (1801221, 1801201, 1801211, 'DEPOT', '2'),
    (1801222, 1801202, 1801212, 'DEPOT', '2');
SET IDENTITY_INSERT rcs.Action OFF;
INSERT INTO rcs.TypeActe (Code, LibelleDeveloppe, Synonyme, NomPiece)
SELECT 'BILA18', N'Bilan des comptes annuels', '1', '1' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeActe WHERE Code = 'BILA18');

-- Par sp_executesql : les colonnes EDI ajoutees ci-dessus n'existent pas encore quand SQL Server compile le lot.
EXEC sp_executesql N'
-- Les actes deposes. Seul l''etat GEIDE 9 (rejete par Infogreffe) est retenu (MetierActRejets.cs:81).
SET IDENTITY_INSERT rcs.ActeDepose ON;
INSERT INTO rcs.ActeDepose (Id, IdDepot, TypeActe, Description, EtatInfogreffe, EnvoyeInfogreffeLe, CompteRenduInfogreffeLe, MotifRejetInfogreffe, EstImageATransferer, Ordre) VALUES
    -- rejete il y a 5 jours, description vide : celle de l''abrege ; retenu, image non transferee (le renvoi la remet a 1)
    (1801231, 1801211, ''BILA18'', '''', ''9'', DATEADD(DAY, -10, @aujourdhui), DATEADD(DAY, -5, @aujourdhui), N''Format de fichier refusé'', 0, 1),
    -- rejete il y a 2 jours : retenu, en tete (compte rendu le plus recent)
    (1801232, 1801212, ''STA'', N''Statuts mis à jour'', ''9'', DATEADD(DAY, -4, @aujourdhui), DATEADD(DAY, -2, @aujourdhui), N''Pièce illisible'', 1, 1),
    -- deja renvoye (etat 1) : ecarte -- jumeau retenu 1801232, meme depot
    (1801233, 1801212, ''STA'', N''Statuts déjà renvoyés'', ''1'', DATEADD(DAY, -4, @aujourdhui), DATEADD(DAY, -3, @aujourdhui), NULL, 1, 1),
    -- rejet annule par Amitel (etat 99) : ecarte -- jumeau retenu 1801231, meme depot
    (1801234, 1801211, ''STA'', N''Rejet annulé'', ''99'', DATEADD(DAY, -9, @aujourdhui), DATEADD(DAY, -6, @aujourdhui), NULL, 1, 1),
    -- rejete il y a 20 jours, sans motif : retenu, en dernier ; aucun geste du banc ne le touche (la liste garde une ligne)
    (1801236, 1801211, ''PV'', N''Procès-verbal d''''assemblée'', ''9'', DATEADD(DAY, -21, @aujourdhui), DATEADD(DAY, -20, @aujourdhui), NULL, 1, 1),
    -- rejete mais d''un depot sans action, donc sans dossier : ecarte (INNER JOIN de la V2)
    (1801235, 1801213, ''STA'', N''Acte d''''un dépôt sans action'', ''9'', DATEADD(DAY, -4, @aujourdhui), DATEADD(DAY, -1, @aujourdhui), NULL, 1, 1);
SET IDENTITY_INSERT rcs.ActeDepose OFF;
',
    N'@aujourdhui datetime', @aujourdhui;
