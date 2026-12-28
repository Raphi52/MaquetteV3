-- « Correction d'un dépôt d'actes » (PROC_XDAS : XDAS de RIG v2), lot 4 du plan-30d57fd7, 28/12/2026. Identifiants 90204xx, noms fictifs.
--   9020401 : deux actes à envoyer, un évènement ;  9020402 : un acte déjà à l'INPI ;  9020403 : reçu de l'INPI (centre J), déposé il y a cent jours, absent de la liste (la recherche le trouve) ;
--   9020404 : un dépôt de bénéficiaires (son certificat à lui, CDAS_3).
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('PM'), ('MR')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
INSERT INTO rcs.TypeActe (Code, LibelleDeveloppe) SELECT v.c, v.l FROM (VALUES ('STATU', N'Statuts'), ('PVAG', N'Procès-verbal d''assemblée'), ('BEN', N'Bénéficiaire effectif')) AS v (c, l) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeActe WHERE Code = v.c);
INSERT INTO rcs.TypeEvenementRegistre (Code, LibelleEdition) SELECT v.c, v.l FROM (VALUES ('XEVT1', N'Changement du banc'), ('XEVT2', N'Autre changement')) AS v (c, l) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (9020401, 'Morale'), (9020402, 'Morale'), (9020403, 'Morale'), (9020404, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, Patronyme, Prenom) VALUES (9020401, 9020401, '902040101', 'PM', N'DEPOT ALPHA', NULL, NULL), (9020402, 9020402, '902040200', 'PM', N'DEPOT BETA', NULL, NULL), (9020403, 9020403, '902040309', 'PM', N'DEPOT GAMMA', NULL, NULL), (9020404, 9020404, '902040408', 'PM', N'DEPOT DELTA', NULL, NULL);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (9020401, 9020401, 'B1', '2020B90401', '902040101', '20200115', 'C', 0, '20200115', '1', 0, 0, 0, 0, 0),
    (9020402, 9020402, 'B1', '2020B90402', '902040200', '20200115', 'C', 0, '20200115', '1', 0, 0, 0, 0, 0),
    (9020403, 9020403, 'B1', '2020B90403', '902040309', '20200115', 'C', 0, '20200115', '1', 0, 0, 0, 0, 0),
    (9020404, 9020404, 'B1', '2020B90404', '902040408', '20200115', 'C', 0, '20200115', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rcs.InscriptionRegistre ON;
INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite) VALUES (9020401, 'F26/904001', 'M', '20260601');
SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
SET IDENTITY_INSERT rcs.PassageCfe ON;
INSERT INTO rcs.PassageCfe (Id, CentreFormalites, TypeLiasse, NumeroLiaison, EstDirect, ModifieLe) VALUES (9020403, 'J', 'M2', 'J90402026403', 0, '20260601');
SET IDENTITY_INSERT rcs.PassageCfe OFF;
SET IDENTITY_INSERT rcs.Depot ON;
INSERT INTO rcs.Depot (Id, NumeroDepot, DateDepot, CategorieDepot, EstEnvoyeInpi) VALUES (9020401, 'A2026/904001', DATEADD(day, -3, @aujourdhui), 'A', 0), (9020402, 'A2026/904002', DATEADD(day, -4, @aujourdhui), 'A', 0),
    (9020403, 'A2026/904003', DATEADD(day, -100, @aujourdhui), 'A', 1), (9020404, 'A2026/904004', DATEADD(day, -5, @aujourdhui), 'A', 0);
SET IDENTITY_INSERT rcs.Depot OFF;
SET IDENTITY_INSERT rcs.ActeDepose ON;
INSERT INTO rcs.ActeDepose (Id, IdDepot, TypeActe, Ordre, Description, Nombre, EstCommandable, EtatInpi, EtatInpiDonnees, EtatInfogreffe) VALUES (9020401, 9020401, 'STATU', 1, 'Statuts', '1', 1, '1', '1', '3'), (9020402, 9020401, 'PVAG', 2, 'Procès-verbal', '1', 1, '1', '1', '3'),
    (9020403, 9020402, 'PVAG', 1, 'Procès-verbal', '1', 1, '3', '3', '3'), (9020404, 9020403, 'STATU', 1, 'Statuts', '1', 1, '0', '0', '3'), (9020405, 9020404, 'BEN', 1, 'Bénéficiaire effectif', '1', 0, '1', '1', '3');
SET IDENTITY_INSERT rcs.ActeDepose OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdDepot, IdInscriptionRegistre, IdPassageCfe, CodeProcessus, EtatAction, DateArrivee, NumeroArrivee) VALUES (9020401, 9020401, 9020401, 9020401, NULL, 'DAS', '2', '20260530', '904001'),
    (9020402, 9020402, 9020402, NULL, NULL, 'DAS', '2', '20260530', '904002'), (9020403, 9020403, 9020403, NULL, 9020403, 'DAS', '2', '20260530', '904003'), (9020404, 9020404, 9020404, NULL, NULL, 'DASBEN', '2', '20260530', '904004');
SET IDENTITY_INSERT rcs.Action OFF;
SET IDENTITY_INSERT rcs.EvenementRegistre ON;
INSERT INTO rcs.EvenementRegistre (Id, IdAction, Ordre, TypeEvenement, DateEffet, EstObjetDepot, Texte) VALUES (9020401, 9020401, 1, 'XEVT1', '20260601', 1, N'Texte fautif');
SET IDENTITY_INSERT rcs.EvenementRegistre OFF;
