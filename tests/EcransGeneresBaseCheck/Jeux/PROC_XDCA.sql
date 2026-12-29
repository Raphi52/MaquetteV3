-- « Correction d'un dépôt de comptes » (PROC_XDCA : XDCA de RIG v2), lot 4 du plan-30d57fd7, 28/12/2026. Identifiants 90205xx, noms fictifs.
--   9020501 : bilan et annexe, à corriger ;  9020502 : son bilan est à l'INPI ;  9020503 : déposé il y a cent jours, absent de la liste (la recherche le trouve).
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('PM'), ('MR')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
INSERT INTO rcs.TypeActe (Code, LibelleDeveloppe) SELECT v.c, v.l FROM (VALUES ('BILA', N'Comptes annuels'), ('ANNEX', N'Annexe'), ('CONFI', N'Déclaration de confidentialité'), ('RESUL', N'Compte de résultat confidentiel'), ('BILAS', N'Bilan simplifié'), ('SIMPL', N'Déclaration de présentation simplifiée')) AS v (c, l) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeActe WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (9020501, 'Morale'), (9020502, 'Morale'), (9020503, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, Patronyme, Prenom) VALUES (9020501, 9020501, '902050100', 'PM', N'COMPTES ALPHA', NULL, NULL), (9020502, 9020502, '902050209', 'PM', N'COMPTES BETA', NULL, NULL), (9020503, 9020503, '902050308', 'PM', N'COMPTES GAMMA', NULL, NULL);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (9020501, 9020501, 'B1', '2020B90501', '902050100', '20200115', 'C', 0, '20200115', '1', 0, 0, 0, 0, 0),
    (9020502, 9020502, 'B1', '2020B90502', '902050209', '20200115', 'C', 0, '20200115', '1', 0, 0, 0, 0, 0),
    (9020503, 9020503, 'B1', '2020B90503', '902050308', '20200115', 'C', 0, '20200115', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO rcs.TypeExercice (Code) SELECT v.c FROM (VALUES ('1'), ('2')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeExercice WHERE Code = v.c);
INSERT INTO ref.Monnaie (Code, Libelle) SELECT 'EUR', 'Euro' WHERE NOT EXISTS (SELECT 1 FROM ref.Monnaie WHERE Code = 'EUR');
SET IDENTITY_INSERT rcs.Exercice ON;
INSERT INTO rcs.Exercice (Id, DateCloture, DateLimiteAssemblee, DateLimiteDepot, IdDossier, Ordre, TypeExercice, EstDepose, EtatDca) VALUES (9020501, '20251231', '20260630', '20260730', 9020501, 1, '2', 1, '00'),
    (9020502, '20251231', '20260630', '20260730', 9020502, 1, '2', 1, '00'), (9020503, '20251231', '20260630', '20260730', 9020503, 1, '2', 1, '00');
SET IDENTITY_INSERT rcs.Exercice OFF;
SET IDENTITY_INSERT rcs.Depot ON;
INSERT INTO rcs.Depot (Id, IdExercice, NumeroDepot, DateDepot, CategorieDepot) VALUES (9020501, 9020501, 'B2026/905001', DATEADD(day, -3, @aujourdhui), 'B'), (9020502, 9020502, 'B2026/905002', DATEADD(day, -4, @aujourdhui), 'B'),
    (9020503, 9020503, 'B2026/905003', DATEADD(day, -100, @aujourdhui), 'B');
SET IDENTITY_INSERT rcs.Depot OFF;
SET IDENTITY_INSERT rcs.ActeDepose ON;
INSERT INTO rcs.ActeDepose (Id, IdDepot, TypeActe, Ordre, Description, Nombre, EstCommandable, EtatInpi, EtatInpiDonnees, EtatInfogreffe, SaisieBilanTermineeLe, GuidDocument) VALUES (9020501, 9020501, 'BILA', 1, 'Comptes annuels', '1', 1, '1', '1', '3', '20260602', NEWID()),
    (9020502, 9020501, 'ANNEX', 2, 'Annexe', '1', 1, '1', '1', '3', NULL, NEWID()), (9020503, 9020502, 'BILA', 1, 'Comptes annuels', '1', 1, '3', '3', '3', NULL, NEWID()), (9020504, 9020503, 'BILA', 1, 'Comptes annuels', '1', 1, '1', '1', '3', NULL, NEWID());
SET IDENTITY_INSERT rcs.ActeDepose OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdDepot, CodeProcessus, EtatAction, DateArrivee, NumeroArrivee) VALUES (9020501, 9020501, 9020501, 'DCA', '2', '20260530', '905001'), (9020502, 9020502, 9020502, 'DCA', '2', '20260530', '905002'),
    (9020503, 9020503, 9020503, 'DCA', '2', '20260530', '905003');
SET IDENTITY_INSERT rcs.Action OFF;
