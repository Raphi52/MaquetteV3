-- Les dossiers 14304xx de Jeux/PROC_SURV.sql ont ici leur siege et leur dirigeant : sans eux, RIG v2 bloque la ligne (« absence dirigeants », « adresse établissement référent »,
-- TreeViewDossiersRCS.LoadDossierRCS), et la console ne relance que les dossiers coches d'office (lot 10 du plan-9ec7f16d, 23/12/2026). Poses avant les gestes : Jeux/PROC_SURV.sql est lu par d'autres jeux.
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, NomVoie, CodePostal, Localite, Pays) SELECT Id, '4', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA' FROM rcs.Dossier WHERE Id BETWEEN 1430401 AND 1430409;
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO jeu.Etablissement (Id, IdAdresse, IdDossier, TypeAdresse, EstSupprime, Ordre) SELECT Id, Id, Id, 'SPM', 0, 1 FROM rcs.Dossier WHERE Id BETWEEN 1430401 AND 1430409;
INSERT INTO jeu.Dirigeant (Id, IdDossier, Ordre, EstSupprime, Fonction, IdAdresse) SELECT Id, Id, 1, 0, 'PRPM', Id FROM rcs.Dossier WHERE Id BETWEEN 1430401 AND 1430409;
-- « Radiations d'office » de la console (RIG v2 2026.6.6, lot 23 du plan-30d57fd7, 31/12/2026) : la nature S123-131 et ses reglages MOFSURV de RIG_DEV, sa requete bornee aux dossiers du lot.
-- 1432201 se radie d'office. 1432202 (dissoute) et 1432205 (sans dirigeant : bloque en relance, averti en radiation) : decoches, l'agent les prend par « Radier aussi les dossiers à vérifier ».
-- 1432203 (immatriculation hors ressort) : bloque. 1432204 (demande en cours) et 1432206 (radiation deja levee) : a l'unite seulement (TreeViewDossiersRCS.LoadDossierRCS).
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES
    (1432201, 'Morale'),
    (1432202, 'Morale'),
    (1432203, 'Morale'),
    (1432204, 'Morale'),
    (1432205, 'Morale'),
    (1432206, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, NomVoie, CodePostal, Localite, Pays) VALUES
    (1432201, '1', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1432202, '2', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1432203, '3', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1432204, '4', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1432205, '5', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1432206, '6', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (Id, IdPersonne, SirenDeclare, Denomination) VALUES
    (1432201, 1432201, '514322201', N'RADIEE D OFFICE SAS'),
    (1432202, 1432202, '514322202', N'DISSOUTE A VERIFIER SAS'),
    (1432203, 1432203, '514322203', N'HORS RESSORT SAS'),
    (1432204, 1432204, '514322204', N'DEMANDE EN COURS SAS'),
    (1432205, 1432205, '514322205', N'SANS DIRIGEANT SAS'),
    (1432206, 1432206, '514322206', N'DEJA LEVEE SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (1432201, 1432201, 'B1', '2001B32201', '514322201', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0),
    (1432202, 1432202, 'B1', '2001B32202', '514322202', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0),
    (1432203, 1432203, 'B1', '2001B32203', '514322203', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0),
    (1432204, 1432204, 'B1', '2001B32204', '514322204', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0),
    (1432205, 1432205, 'B1', '2001B32205', '514322205', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0),
    (1432206, 1432206, 'B1', '2001B32206', '514322206', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO jeu.InscritMoral (IdDossier, FormeJuridique, Denomination) VALUES
    (1432201, 'SAS43', N'RADIEE D OFFICE SAS'),
    (1432202, 'SAS43', N'DISSOUTE A VERIFIER SAS'),
    (1432203, 'SAS43', N'HORS RESSORT SAS'),
    (1432204, 'SAS43', N'DEMANDE EN COURS SAS'),
    (1432205, 'SAS43', N'SANS DIRIGEANT SAS'),
    (1432206, 'SAS43', N'DEJA LEVEE SAS');
INSERT INTO jeu.Etablissement (Id, IdAdresse, IdDossier, TypeAdresse, EstSupprime, Ordre) VALUES
    (1432201, 1432201, 1432201, 'SPM', 0, 1),
    (1432202, 1432202, 1432202, 'SPM', 0, 1),
    (1432203, 1432203, 1432203, 'SPM', 0, 1),
    (1432204, 1432204, 1432204, 'SPM', 0, 1),
    (1432205, 1432205, 1432205, 'SPM', 0, 1),
    (1432206, 1432206, 1432206, 'SPM', 0, 1);
INSERT INTO jeu.Dirigeant (Id, IdDossier, Ordre, EstSupprime, Fonction, IdAdresse, EstPhysique, Civilite, Patronyme, NomUsage, Prenom, Prenoms, DateNaissance, LieuNaissance) VALUES
    (1432201, 1432201, 1, 0, 'PRPM', 1432201, 1, 'MR', 'BANC1', 'BANC1', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1432202, 1432202, 1, 0, 'PRPM', 1432202, 1, 'MR', 'BANC2', 'BANC2', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1432203, 1432203, 1, 0, 'PRPM', 1432203, 1, 'MR', 'BANC3', 'BANC3', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1432204, 1432204, 1, 0, 'PRPM', 1432204, 1, 'MR', 'BANC4', 'BANC4', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1432206, 1432206, 1, 0, 'PRPM', 1432206, 1, 'MR', 'BANC6', 'BANC6', 'Paul', 'Paul Louis', '19400512', 'LYON');
EXEC sp_executesql N'
UPDATE rcs.DossierMorale SET DateDissolution = DATEADD(YEAR, -4, @aujourdhui) WHERE IdDossier = 1432202;
INSERT INTO rcs.ImmatriculationExterieure (IdDossier, CodeGreffe, NumeroGestion, Ordre, EstSupprimee) VALUES (1432203, ''6901'', ''2005B00001'', 1, 0);
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, IdDossier, EstEnCours) VALUES (1432204, ''01014322040'', ''W'', ''MODIF'', 1432204, 0);
INSERT INTO rcs.TypeMention (Code, Nature, TexteParDefaut) SELECT v.c, v.n, v.t FROM (VALUES (''RO43'', ''A'', N''Radiation doffice en application de larticle R 123-131 du code de commerce.''), (''LEV23'', ''O'', N''Levée de radiation.'')) AS v (c, n, t)
    WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = v.c);
INSERT INTO rcs.TypeEvenementRegistre (Code) SELECT ''RO43'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = ''RO43'');
INSERT INTO rcs.Mention (IdDossier, TypeMention, EstDiffusable, EstDiffusableHistorique, Ordre, DateMention) VALUES (1432206, ''LEV23'', 1, 1, 1, ''20240315'');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = ''CodeMentionLeveeRadiation'') INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES (''CodeMentionLeveeRadiation'', N''Mention de levée de radiation'', ''LEV23'');', N'@aujourdhui datetime', @aujourdhui;
INSERT INTO rcs.NatureDiligence (Code, Libelle, GroupeDiligence, GestionDiligence, EstActif) SELECT 'S123-131', N'Dissolution de plus de trois ans', 'Greffe', 'RELROF', 1 WHERE NOT EXISTS (SELECT 1 FROM rcs.NatureDiligence WHERE Code = 'S123-131');
-- Deja la par son seul code (ListesDeCodes.sql) : completee.
UPDATE rcs.NatureDiligence SET Libelle = N'Dissolution de plus de trois ans', GroupeDiligence = 'Greffe', GestionDiligence = 'RELROF', EstActif = 1 WHERE Code = 'S123-131';
INSERT INTO rcs.ReglageDiligence (Niveau, NatureDiligence, CodeProcessus, Ordre, TypeParametre, Nom, Valeur) VALUES
    ('Nature', 'S123-131', 'MOFSURV', NULL, 'CritereMetier', 'CodeEvenementOffice', N'RO43'),
    ('Nature', 'S123-131', 'MOFSURV', NULL, 'CritereMetier', 'CodeMentionOffice', N'RO43'),
    ('Nature', 'S123-131', 'MOFSURV', NULL, 'CritereMetier', 'IsTypeInscriptionMof', N'0'),
    ('Nature', 'S123-131', 'MOFSURV', NULL, 'Sql', 'IgnorerExistenceRelance', N'1'),
    ('Nature', 'S123-131', 'RSURV', NULL, 'CritereRecherche', 'TypeDossier', N'A,B,C,D,I'),
    ('Nature', 'S123-131', 'RSURV', NULL, 'Sql', 'Select', N'DSSRC_ID_DSRCS'),
    ('Nature', 'S123-131', 'MOFSURV', 1, 'Sql', 'SqlSelect', N'SELECT DOSSIER_RCS.*, INSCRIT_PM.*
FROM DOSSIER_RCS with(NOLOCK)
INNER join INSCRIT_PM with(NOLOCK) on DSSRC_ID_DSRCS = INSPM_ID_DSRCS
WHERE DSSRC_DATE_RADIATION is null AND DSSRC_ID_DSRCS BETWEEN 1432201 AND 1432206');
