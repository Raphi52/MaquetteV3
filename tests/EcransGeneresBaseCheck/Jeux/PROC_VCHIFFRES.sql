-- Jeu de LecteurChiffresDossier (« Chiffres d'un dossier », PROC_VCHIFFRES), lot 6 du plan-676a4b19. Identifiants 16009xx. Ce
-- qui est retenu ou ecarte, et pourquoi : PROC_VCHIFFRES.attendu et .recherches. Aucun autre jeu ne pose de chiffres seuils ;
-- EXERCICE, DEPOT_RCS et ACTE_DEPOSE sont celles du banc et des jeux precedents, leurs colonnes lues ajoutees si besoin.
-- Types : ceux de RIG_DEV (SSDT, RigDatabase\dbo\Tables\CHIFFRES_SEUILS.sql, EXERCICE.sql).

SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1600901, 'Morale'), (1600902, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (1600901, 1600901, '516009001', NULL, N'CHIFFRES ALPHA SARL'), (1600902, 1600902, '516009002', NULL, N'CHIFFRES SANS SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (1600901, 1600901, 'B1', '2016B60901', '516009001', '20160101', 'C', 0, '20160101', '1', 0, 0, 0, 0, 0),
    (1600902, 1600902, 'B1', '2016B60902', '516009002', '20160101', 'C', 0, '20160101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;

-- Les colonnes viennent peut-etre d'etre ajoutees : insertion compilee a part.
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.Exercice ON;
INSERT INTO rcs.Exercice (Id, DateCloture, IdDossier, Ordre, TypeExercice, EtatDca) VALUES
    -- 2024, chiffre : Validee
    (1600911, ''20241231'', 1600901, 1, ''2'', ''00''),
    -- 2023, chiffre, son bilan rejete (une piece du depot de l''exercice porte un code de rejet) : EnCours
    (1600912, ''20231231'', 1600901, 1, ''2'', ''00''),
    -- 2022, sans chiffres seuils : la ligne « - » de la V2, AFaire
    (1600913, ''20221231'', 1600901, 1, ''2'', ''00''),
    -- un dossier sans aucun exercice chiffre : retrouve par sa recherche (PROC_VCHIFFRES.recherches)
    (1600914, ''20241231'', 1600902, 1, ''2'', ''00'');
SET IDENTITY_INSERT rcs.Exercice OFF;
UPDATE e SET DureeBilan = ''12'', Monnaie = ''EUR'', TotalActif = v.Actif, ChiffreAffaires = v.Ca, Resultat = v.Resultat, NombreSalaries = v.Salaries,
    CapitauxPropres = v.Propres, CapitalSocial = 10000
FROM rcs.Exercice AS e JOIN (VALUES (1600911, 80000, 120000, 15000, 4, 40000), (1600912, 70000, 98000, -2500, 1, 25000)) AS v (Id, Actif, Ca, Resultat, Salaries, Propres) ON v.Id = e.Id;
SET IDENTITY_INSERT rcs.Depot ON;
INSERT INTO rcs.Depot (Id, IdExercice, NumeroDepot, DateDepot, CategorieDepot) VALUES (1600931, 1600912, ''L6D0931'', ''20240615'', ''A'');
SET IDENTITY_INSERT rcs.Depot OFF;
SET IDENTITY_INSERT rcs.ActeDepose ON;
INSERT INTO rcs.ActeDepose (Id, IdDepot, TypeActe, Ordre, CodeRejetBilan, MotifRejetBilan) VALUES (1600941, 1600931, ''BILAN'', 1, ''3'', ''Bilan incomplet'');
SET IDENTITY_INSERT rcs.ActeDepose OFF;';
