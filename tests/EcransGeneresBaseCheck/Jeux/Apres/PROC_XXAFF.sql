-- Les données des suppressions acceptées (PROC_XXAFF ; lot 10 du plan-30d57fd7, 31/12/2026). Identifiants 9751xxx, numéros de 1992 : aucun autre jeu ne les lit. Le banc ne donne à l'agent que la première
-- fonction de l'écran (XXAFF) : les autres le sont ici, sauf XXPRV : le refus par processus (bloc 10). Son jumeau (bloc 11) est joué par banc.l4.sansdroit, qui n'a que XXPRV.
INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) SELECT v.c, v.c, 'DLL', 0 FROM (VALUES ('XXAFFPR'), ('XXPC'), ('XXPRV'), ('XXMESURE'), ('XXSURV')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = v.c);
INSERT INTO soc.RoleFonction (Role, Fonction) SELECT 'BANC', v.c FROM (VALUES ('XXAFFPR'), ('XXPC'), ('XXMESURE'), ('XXSURV')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction WHERE Role = 'BANC' AND Fonction = v.c);
IF NOT EXISTS (SELECT 1 FROM soc.RoleFonction WHERE Role = 'BANC_L4' AND Fonction = 'XXPRV') INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC_L4', 'XXPRV');
-- Une procédure et une prévention sans rien d'autre : supprimables. Leurs séries de 1992 rendent les numéros.
EXEC sp_executesql N'
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_DATE_OUVERTURE, PRCLL_FORFAIT_FACTURE, PRCLL_EXTERIEUR) VALUES (9751001, ''1992RJ9751'', ''SUPPR PC ALPHA'', ''19920301'', 0, 0);
INSERT INTO jeu.PreventionV2 (PREVE_ID_PREVE, PREVE_NUM_PRV, PREVE_NOM_AFFAIRE, PREVE_DATE_OUVERTURE) VALUES (9751002, ''1992PR9752'', ''SUPPR PRV BETA'', ''19920302'');
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_DATE_SAISINE_GREFFE, INSTN_ID_AFFRE) VALUES
    (9751003, ''1992R97513'', ''SUPPR PREVENTION GAMMA'', ''PR14'', ''19920303'', 9751003), (9751004, ''1992M97514'', ''SUPPR TRESOR DELTA'', ''MDE14'', ''19920304'', 9751004);   -- leur affaire a elles : sans elle, l''affaire 0, que d''autres jeux facturent
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_TYPE_DECISION, DCJDC_NUM_REPERTOIRE) VALUES (9751004, 9751004, 1, NULL, NULL);';
SET IDENTITY_INSERT fac.DemandeTresor ON; INSERT INTO fac.DemandeTresor (Id, NumeroDemande, Etat, ValideeLe) VALUES (9751004, 'D9297514', 'T', '19920305'); SET IDENTITY_INSERT fac.DemandeTresor OFF;
SET IDENTITY_INSERT fac.LigneDemandeTresor ON; INSERT INTO fac.LigneDemandeTresor (Id, IdDemandeTresor, IdDecision, TotalDemande) VALUES (9751004, 9751004, 9751004, 100); SET IDENTITY_INSERT fac.LigneDemandeTresor OFF;
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut, Chrono, GestionRendus) VALUES ('JPC', 1992, 'ALC', 4, 'RJ', 4, 1, 9751, 1), ('JPRV', 1992, 'ALC', 4, 'PR', 4, 1, 9752, 1),
    ('JRMDE', 1992, 'ALC', 4, 'M', 5, 1, 97514, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'JRPR' AND Annee = 1992) INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut, Chrono, GestionRendus) VALUES ('JRPR', 1992, 'ALC', 4, 'R', 5, 1, 97513, 1);
-- Deux surveillances de dépôt des comptes (XXSURV) : 9751011 a une première relance sur deux exercices, 9751012 en est à la deuxième.
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (9751011, 'Morale'), (9751012, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES (9751011, 9751011, '597510119', NULL, N'SUPPR RELANCE UN'), (9751012, 9751012, '597510127', NULL, N'SUPPR RELANCE DEUX');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
VALUES (9751011, 9751011, 'B1', '1992B97511', '597510119', '19920101', 'C', 0, '19920101', '1', 0, 0, 0, 0, 0), (9751012, 9751012, 'B1', '1992B97512', '597510127', '19920101', 'C', 0, '19920101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdDepot, CodeProcessus, EtatAction) VALUES (9751011, 9751011, NULL, 'SDCA', '2'), (9751012, 9751012, NULL, 'SDCA', '2');
SET IDENTITY_INSERT rcs.Action OFF;
SET IDENTITY_INSERT rcs.ParametreDiligence ON; INSERT INTO rcs.ParametreDiligence (Id, AEditionsDifferees, NonDistribue, AAstreinte, Npai) VALUES (9751011, 0, 0, 0, 0); SET IDENTITY_INSERT rcs.ParametreDiligence OFF;
SET IDENTITY_INSERT rcs.Diligence ON;
INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance, IdParametreDiligence) VALUES (9751011, 9751011, 'SDCA', '1', '2', 9751011), (9751012, 9751011, 'SDCA', '1', '2', NULL), (9751013, 9751012, 'SDCA', '1', '4', NULL);
SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON;
INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, TypeRelance) VALUES (9751011, 9751011, 1, '19930601', 'S'), (9751012, 9751012, 1, '19930601', 'S'), (9751013, 9751013, 1, '19930601', 'S'), (9751014, 9751013, 2, '19930901', 'SMD');
SET IDENTITY_INSERT rcs.Relance OFF;
SET IDENTITY_INSERT rcs.Exercice ON;
INSERT INTO rcs.Exercice (Id, DateCloture, IdDossier, IdDiligence, Ordre, TypeExercice, EtatDca, DateRelance) VALUES
    (9751011, '19911231', 9751011, 9751011, 1, '2', '22', '19930601'), (9751012, '19921231', 9751011, 9751012, 2, '2', '22', '19930601'), (9751013, '19911231', 9751012, 9751013, 1, '2', '44', '19930901');
SET IDENTITY_INSERT rcs.Exercice OFF;
-- La demande du courrier de la première relance, avec un courrier parti (E) : elle et lui restent.
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, Nom, Parametre, NomAgent) VALUES (9751011, 'D9297511', 'V', 'RSURV', 0, 'Relance SDCA', 'NatureDiligence=SDCA;NumRelance=1;', 'M. BANC'),
    (9751012, 'D9297512', 'V', 'RSURV', 0, 'Relance SDCA', 'NatureDiligence=SDCA;NumRelance=2;', 'M. BANC');
INSERT INTO jeu.DemandeObjet (IdObjet, IdDemande, Nature, Valeur) VALUES (9751011, 9751011, 'Action', '9751011'), (9751012, 9751012, 'Action', '9751012');
