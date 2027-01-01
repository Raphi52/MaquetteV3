-- Les données des gestes acceptés de « Corriger ou rattacher » (PROC_XLIENPC ; lot 10 du plan-30d57fd7, 31/12/2026). Identifiants 9750xxx, numéros de 1992 : aucun autre jeu ne les lit. Posées juste
-- avant les gestes : les listes des autres écrans ne changent pas. Le banc ne donne à l'agent que la première fonction de l'écran (XLIENPC) : les autres le sont ici.
INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) SELECT v.c, v.c, 'DLL', 0 FROM (VALUES ('XLIENPR'), ('CSDA'), ('XXEXE'), ('XNUMERO'), ('XPARAPH')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = v.c);
INSERT INTO soc.RoleFonction (Role, Fonction) SELECT 'BANC', v.c FROM (VALUES ('XLIENPR'), ('CSDA'), ('XXEXE'), ('XNUMERO'), ('XPARAPH')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction WHERE Role = 'BANC' AND Fonction = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (9750001, 'Morale'), (9750002, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES (9750001, 9750001, '597500011', NULL, N'RATTACHE ALPHA'), (9750002, 9750002, '597500029', NULL, N'RATTACHE BETA');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
VALUES (9750001, 9750001, 'B1', '1992B97501', '597500011', '19920101', 'C', 0, '19920101', '1', 0, 0, 0, 0, 0), (9750002, 9750002, 'B1', '1992B97502', '597500029', '19920101', 'C', 0, '19920101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rcs.Exercice ON;
INSERT INTO rcs.Exercice (Id, DateCloture, IdDossier, Ordre, TypeExercice, EtatDca) VALUES (9750001, '19911231', 9750001, 1, '2', '00'), (9750002, '19921231', 9750001, 2, '2', '00');
SET IDENTITY_INSERT rcs.Exercice OFF;
SET IDENTITY_INSERT rcs.Depot ON;
INSERT INTO rcs.Depot (Id, IdExercice, NumeroDepot, DateDepot, CategorieDepot, EstConfidentiel, EstResultatConfidentiel) VALUES (9750001, 9750001, '1992C97501', '19920601', 'B', 0, 0);
SET IDENTITY_INSERT rcs.Depot OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdDepot, CodeProcessus, EtatAction) VALUES (9750001, 9750001, 9750001, 'DCA', '2');
SET IDENTITY_INSERT rcs.Action OFF;
SET IDENTITY_INSERT rcs.ActeDepose ON;
INSERT INTO rcs.ActeDepose (Id, IdDepot, TypeActe, Ordre) SELECT 9750001, 9750001, MIN(Code), 1 FROM rcs.TypeActe;
SET IDENTITY_INSERT rcs.ActeDepose OFF;
EXEC sp_executesql N'
INSERT INTO v2.PARAPHE (PRPH_ID_PRPH, PRPH_NUM_PARAPHE, PRPH_LIBELLE, PRPH_NOMBRES_PAGES, PRPH_NUMRO_PREMIERE, PRPH_NUMERO_DERNIERE, PRPH_DATE_PARAPHE, PRPH_AUTEUR_PARAPHE, PRPH_DESIGNATION)
VALUES (9750001, ''9297501'', ''Livre du banc'', ''100'', ''1'', ''100'', ''19920601'', ''M. BANC'', ''RATTACHE ALPHA'');';
-- Les séries de 1992 : les paraphes (le numéro 97501 a été donné), les dépôts d'actes (RD1 : 97503 donné, 97504 jamais).
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut, Chrono, GestionRendus) VALUES ('PARA', 1992, 'AC', 2, 5, 1, 97501, 1);
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut, Chrono, GestionRendus) VALUES ('RD1', 1992, 'LASC', 4, 'A', 6, 1, 97503, 1);
UPDATE num.Compteur SET Separateur = '/' WHERE Type = 'RD1' AND Annee = 1992;
