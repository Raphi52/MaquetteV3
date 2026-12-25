-- Le jeu des trois écrans d'une inscription existante (PROC_RADINS, PROC_REN, PROC_XINS ; lot 11 du plan-9ec7f16d, 23/12/2026) : identifiants 1102xxx. Joué après PROC_CINS.sql,
-- PROC_INS_M.sql et PROC_MMA.sql, dont il garde les tables, les types et les séries. Aucune donnée réelle.
-- 001 à radier ; 002 à renouveler ; 003 à corriger ; 004 radiée ; 005 périmée ; 006 du Trésor ; 007 non renouvelable ; 008 sur un bateau ; 009 en réclamation (RAD_INS). Péremptions en 2100 : PROC_GESTDATE pose la fraîcheur WINS en 2099.
EXEC(N'
INSERT INTO rcs.TypeActeSurete (Code, Libelle, TexteParDefaut, EstDateObligatoire)
    SELECT ''BR'', ''Bordereau de radiation'', ''bordereau de radiation'', 0 WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeActeSurete WHERE Code = ''BR'');
INSERT INTO rcs.ActeParTypeSurete (TypeSurete, TypeActe, EstAdmisInscription, EstAdmisRadiation, EstAuteurObligatoire) VALUES
    (''C'', ''BR'', 0, 1, 0),
    (''C'', ''SSP'', 1, 0, 0);
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_CODE_MAQUETTE, PRMED_TYPE_GENERATION, PRMED_CODE_PROCESSUS)
    SELECT ''LOT2_CRADINS_1_IMP'', ''certificat de radiation'', ''certificat de radiation'', ''LOT2_CRADINS_1_IMP'', ''FUSION_RIG'', ''ALL_INSCRIPTIONS_LOT2'' WHERE NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''LOT2_CRADINS_1_IMP'');
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NomVoie, CodePostal, Localite, Pays) VALUES (1102501, ''1 rue du Prêteur'', ''38000'', ''GRENOBLE'', ''FRA''), (1102502, ''2 rue du Débiteur'', ''38100'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Surete ON;
INSERT INTO rcs.Surete (Id, IdNavire, NumeroInscription, TypeSurete, EstParTransfert, DateInscription, DatePeremption, DateEffet, EstRenouvelable, DateDiffusion, NumeroRegistre) VALUES
    (1102001, NULL, ''2022C910001'', ''C'', 0, ''20220301'', ''21000301'', ''20220301'', 1, ''20220301'', ''22e0910001''),
    (1102002, NULL, ''2022C910002'', ''C'', 0, ''20220302'', ''21000302'', ''20220302'', 1, ''20220302'', ''22e0910002''),
    (1102003, NULL, ''2022C910003'', ''C'', 0, ''20220303'', ''21000303'', ''20220303'', 1, ''20220303'', ''22e0910003''),
    (1102004, NULL, ''2022C910004'', ''C'', 0, ''20220304'', ''21000304'', NULL, 1, ''20220304'', ''22e0910004''),
    (1102005, NULL, ''2015C910005'', ''C'', 0, ''20150305'', ''20200305'', NULL, 1, ''20150305'', ''15e0910005''),
    (1102006, NULL, ''2022T910006'', ''T'', 0, ''20220306'', ''21000306'', NULL, 1, ''20220306'', ''22e0910006''),
    (1102007, NULL, ''2022C910007'', ''C'', 0, ''20220307'', ''21000307'', NULL, 0, ''20220307'', ''22e0910007''),
    (1102008, NULL, ''2022H910008'', ''H'', 0, ''20220308'', ''21000308'', NULL, 1, ''20220308'', ''22e0910008''),
    (1102009, NULL, ''2022C910009'', ''C'', 0, ''20220309'', ''21000309'', NULL, 1, ''20220309'', ''22e0910009'');
SET IDENTITY_INSERT rcs.Surete OFF;
UPDATE rcs.Surete SET EstLiquide = 1, Monnaie = ''EUR'', MontantTotal = 1000 * (Id - 1102000) WHERE Id IN (1102001, 1102002, 1102003);
INSERT INTO jeu.PartieSurete (Id, IdSurete, Qualite, Ordre, Civilite, Denomination, Siren, IdAdresse)
    SELECT 1102200 + n, 1102000 + n, ''Debiteur'', 1, ''PM'', CONCAT(''DEBITEUR '', n), CONCAT(''51102020'', n), 1102502 FROM (VALUES (1), (2), (3), (4), (5), (6), (7), (8), (9)) AS v (n);
INSERT INTO jeu.PartieSurete (Id, IdSurete, Qualite, IdAdresse, Ordre, Civilite, Denomination)
    SELECT 1102300 + n, 1102000 + n, ''Creancier'', 1102501, 1, ''PM'', CONCAT(''CREANCIER '', n) FROM (VALUES (1), (2), (3), (4), (5), (6), (7), (8), (9)) AS v (n);
SET IDENTITY_INSERT rcs.BienGreve ON;
INSERT INTO rcs.BienGreve (Id, IdSurete, Ordre, Description) VALUES
    (1102402, 1102002, 1, ''Une presse''),
    (1102403, 1102003, 1, ''Un tour'');
SET IDENTITY_INSERT rcs.BienGreve OFF;
INSERT INTO rcs.Note (IdSurete, EcriteLe, Texte, EstDiffusable) VALUES (1102002, ''20220302'', ''Note publiable'', 1), (1102002, ''20220302'', ''Note interne'', 0), (1102003, ''20220303'', ''Note à retirer'', 0);
INSERT INTO rcs.FormaliteSurete (IdSurete, DateEffet, Texte, NumeroRegistre, Nature, Ordre) VALUES (1102004, ''20230601'', ''Radiée du banc'', ''22e0910004'', ''Radiation'', 1);
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_ID_INSCR, DMND_NOM, DMND_DATE_CREATION) VALUES
    (1102601, ''26911020601'', ''V'', ''RAD_INS'', 0, 1102004, ''Radiation de l''''inscription 2022C910004'', ''20230601''), (1102602, ''26911020602'', ''N'', ''RAD_INS'', 0, 1102009, ''Radiation de l''''inscription 2022C910009'', ''20230501''),
    (1102603, ''26911020603'', ''O'', ''REN'', 0, 1102005, ''Renouvellement de l''''inscription 2015C910005'', ''20200401''), (1102604, ''26911020604'', ''V'', ''XINS'', 0, 1102003, ''DEBITEUR 3 (INS_CB)'', ''20220401'');
INSERT INTO v2.EVENEMENT_ATTENDU (EVNAT_ID_DMND, EVNAT_TYPE_EVENEMENT, EVNAT_ETAT) VALUES (1102602, ''EIMQPIE'', 1);
INSERT INTO v2.EVENEMENT_ATTENDU_DETAIL (EVATDT_ID_EVNAT, EVATDT_DATE_TRAITEMENT, EVATDT_ETAT_DEMANDE) VALUES (SCOPE_IDENTITY(), ''20230501'', ''N'');
INSERT INTO commun.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_STRING, PARAM_VALEUR_INT, PARAM_VALEUR_TEXT, PARAM_TYPE) VALUES
    (''INSCRIPTION_CODE_ARTICLE'', NULL, ''16-PNLM'', 0, ''TypeInscr=C;TypeForma=R'', ''INSCRIPTION_CODE_ARTICLE''), (''INSCRIPTION_CODE_ARTICLE'', NULL, ''16-PNLM'', 0, ''TypeInscr=C;TypeForma=REN'', ''INSCRIPTION_CODE_ARTICLE'');
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''ECB'' AND Annee = 2026)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''ECB'', 2026, ''ALC'', 4, ''C'', 6, 1);');
