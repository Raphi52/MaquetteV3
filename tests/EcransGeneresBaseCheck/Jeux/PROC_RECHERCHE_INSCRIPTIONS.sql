-- Le jeu de « Rechercher une inscription » (PROC_RECHERCHE_INSCRIPTIONS ; lot 3 du plan-502d009e, 30/12/2026) : identifiants 1502xxx. Joué après PROC_CINS.sql et PROC_MMA.sql,
-- dont il garde les types. Aucune donnée réelle. Péremption en 2100 = en vigueur : PROC_GESTDATE pose la fraîcheur WINS au 01/01/2099.
-- 001 en vigueur, au dossier 2018B15021 ; 002 radiée, péremption à venir ; 003 périmée, renouvelée par 005 ; 004 périmée ET radiée ; 005 sans péremption, en francs ;
-- 006 (non renouvelable) et 007 : les deux côtés de la date de fraîcheur ; 008 : le même jour que 001, d'un autre type, sans débiteur.
-- fix-ok: INSCRIPTION.DateDiffusion est NOT NULL dans la base : la colonne manquait au jeu, qui était refusé en entier.
-- La page d'une inscription lit aussi ses annexes numérisées et la GED : tables et colonnes de RIG_DEV (lues le 30/12/2026), créées ici si aucun autre jeu ne l'a fait.
IF OBJECT_ID(N'v2.INSCRIPTION_GED_ANNEXES') IS NULL
    CREATE TABLE v2.INSCRIPTION_GED_ANNEXES (INSGA_ID_INSGA int NOT NULL PRIMARY KEY, INSGA_ID_INSCR int NOT NULL, INSGA_LIBELLE_PIECE varchar(256) NOT NULL, INSGA_DATE_PIECE datetime NULL,
        INSGA_VIDI_GUID uniqueidentifier NULL, INSGA_VIDI_NB_PAGE int NULL);
IF COL_LENGTH('v2.GED_RIG', 'GDRG_GUID_VIDIGED') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_GUID_VIDIGED uniqueidentifier NULL;
EXEC(N'
SET IDENTITY_INSERT rcs.Surete ON;
INSERT INTO rcs.Surete (Id, IdSuretePrecedente, NumeroInscription, TypeSurete, EstParTransfert, DateInscription, DatePeremption, DateEffet, DateDiffusion, EstRenouvelable, NumeroRegistre, EstLiquide, Monnaie, MontantTotal) VALUES
    (1502001, NULL, ''2018N950001'', ''N'', 0, ''20180504'', ''21000504'', ''20180504'', ''20180504'', 1, ''18e0950001'', 1, ''EUR'', 1502.5),
    (1502002, NULL, ''2018N950002'', ''N'', 0, ''20180505'', ''21000505'', NULL, ''20180505'', 1, ''18e0950002'', 1, ''EUR'', 2000),
    (1502003, NULL, ''1998N950003'', ''N'', 0, ''19980506'', ''20080506'', NULL, ''19980506'', 1, NULL, 1, ''EUR'', 3000),
    (1502004, NULL, ''1998N950004'', ''N'', 0, ''19980507'', ''20080507'', NULL, ''19980507'', 1, NULL, 1, ''EUR'', 4000),
    (1502005, 1502003, ''2008N950005'', ''N'', 0, ''20080501'', NULL, NULL, ''20080501'', 1, NULL, 1, ''FRF'', 5000),
    (1502006, NULL, ''2018N950006'', ''N'', 0, ''20180601'', ''20990101'', NULL, ''20180601'', 0, NULL, 0, NULL, NULL),
    (1502007, NULL, ''2018N950007'', ''N'', 0, ''20180602'', ''20990102'', NULL, ''20180602'', 1, NULL, 0, NULL, NULL),
    (1502008, NULL, ''2018L950008'', ''L'', 0, ''20180504'', ''21000504'', NULL, ''20180504'', 1, NULL, 0, NULL, NULL);
SET IDENTITY_INSERT rcs.Surete OFF;
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NomVoie, CodePostal, Localite, Pays) VALUES (1502501, ''3 quai du Rabot'', ''38000'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO jeu.PartieSurete (Id, IdSurete, Qualite, Ordre, Civilite, Denomination, Siren, IdAdresse)
    SELECT 1502200 + n, 1502000 + n, ''Debiteur'', 1, ''PM'', ''MENUISERIE RABOT'', ''515020010'', 1502501 FROM (VALUES (1), (2), (3), (4), (5), (6), (7)) AS v (n);
INSERT INTO jeu.PartieSurete (Id, IdSurete, Qualite, IdAdresse, Ordre, Civilite, Denomination)
    SELECT 1502300 + n, 1502000 + n, ''Creancier'', 1502501, 1, ''PM'', ''BANQUE DU RABOT'' FROM (VALUES (1), (2), (3), (4), (5), (6), (7), (8)) AS v (n);
-- Un second débiteur sur 001 : la recherche le trouve aussi (RIG v2 ne regardait que le premier).
INSERT INTO jeu.PartieSurete (Id, IdSurete, Qualite, Ordre, Civilite, Denomination, Siren) VALUES (1502211, 1502001, ''Debiteur'', 2, ''PM'', ''SECOND RABOT'', ''515020028'');
SET IDENTITY_INSERT rcs.BienGreve ON;
INSERT INTO rcs.BienGreve (Id, IdSurete, Ordre, Description) VALUES (1502401, 1502001, 1, ''Une scie à ruban'');
SET IDENTITY_INSERT rcs.BienGreve OFF;
INSERT INTO rcs.Note (IdSurete, EcriteLe, Texte, EstDiffusable) VALUES (1502001, ''20180504'', ''Fonds sis quai du Rabot'', 1);
INSERT INTO rcs.FormaliteSurete (IdSurete, DateEffet, DateFormalite, Texte, NumeroRegistre, Nature, Ordre, TypeMention) VALUES
    (1502001, ''20190107'', ''20190108'', ''Siège transféré'', ''19e0950001'', ''Mention'', 1, ''ADR''),
    (1502002, ''20200110'', ''20200111'', ''Radiation totale'', ''20e0950002'', ''Radiation'', 1, NULL),
    (1502004, ''20050110'', NULL, ''Radiation totale'', NULL, ''Radiation'', 1, NULL);
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, IdSurete, Nom, CreeLe, ValideeLe) VALUES
    (1502601, ''26915020601'', ''V'', ''RAD_INS'', 0, 1502002, ''Radiation de l''''inscription 2018N950002'', ''20200110'', ''20200111''),
    (1502602, ''26915020602'', ''A'', ''MMA'', 0, 1502008, ''MMA sur l''''inscription 2018L950008'', ''20260301'', NULL);');
EXEC(N'
INSERT INTO v2.INSCRIPTION_GED_ANNEXES (INSGA_ID_INSGA, INSGA_ID_INSCR, INSGA_LIBELLE_PIECE, INSGA_DATE_PIECE) VALUES (1502701, 1502001, ''Bordereau'', ''20180504'');
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1502101, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES (1502101, 1502101, ''515020010'', NULL, ''MENUISERIE RABOT'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
    VALUES (1502101, 1502101, ''B1'', ''2018B15021'', ''515020010'', ''20180101'', ''C'', 0, ''20180101'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;');
