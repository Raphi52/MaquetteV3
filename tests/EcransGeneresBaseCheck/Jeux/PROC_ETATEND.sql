-- « État d'endettement », « Registre des réquisitions », « Statistiques des nantissements » (lot 8 du plan-502d009e, 30/12/2026) : les débiteurs, leurs inscriptions et ce qui s'y rattache.
-- Identifiants 5028xxx, datés de 1987 à 1989 : aucun autre jeu n'y est, et la période par défaut (« # jour: 1988-12-31 » des .attendu) ne rend qu'eux. Aucune donnée réelle.
-- 001 ALPHA : une inscription du 15/12/1988 en vigueur ; 002 BETA : aucune (état néant) ; 003 GAMMA : radiée, son inscription aussi ; 004 : BETA encore, non inscrite au registre (son SIREN à elle : deux fiches du même SIREN iraient au rapprochement, PROC_RCS_RAPP).
EXEC sp_executesql N'
INSERT INTO ref.Civilite (Code) SELECT ''PM'' WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = ''PM'');
SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) VALUES (5028001, ''Morale''), (5028002, ''Morale''), (5028003, ''Morale''), (5028004, ''Morale''); SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, Civilite, SirenDeclare, Denomination) VALUES (5028001, 5028001, ''PM'', ''502800011'', N''ENDETTEMENT ALPHA''), (5028002, 5028002, ''PM'', ''502800029'', N''ENDETTEMENT BETA''), (5028003, 5028003, ''PM'', ''502800037'', N''ENDETTEMENT GAMMA''),
    (5028004, 5028004, ''PM'', ''502800045'', N''ENDETTEMENT BETA'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise, DateRadiation) VALUES
    (5028001, 5028001, ''B1'', ''1987B80001'', ''502800011'', ''19870101'', ''C'', 0, ''19870101'', ''1'', 0, 0, 0, 0, 0, NULL), (5028002, 5028002, ''B1'', ''1987B80002'', ''502800029'', ''19870101'', ''C'', 0, ''19870101'', ''1'', 0, 0, 0, 0, 0, NULL),
    (5028003, 5028003, ''B1'', ''1987B80003'', ''502800037'', ''19870101'', ''C'', 0, ''19870101'', ''1'', 0, 0, 0, 0, 0, ''19880630'');
INSERT INTO rcs.Dossier (Id, Genre, IdIdentite, NumeroGestion, Siren, EstSansActivite, ModifieLe) VALUES (5028004, N''NonInscrit'', 5028004, ''1987ZZ80004'', ''502800045'', 0, ''19870101'');
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rcs.Surete ON;
INSERT INTO rcs.Surete (Id, NumeroInscription, TypeSurete, EstParTransfert, DateInscription, DatePeremption, EstRenouvelable, DateDiffusion, NumeroRegistre) VALUES
    (5028001, ''1988C980001'', ''C'', 0, ''19881215'', ''21001215'', 1, ''19881215'', ''99e0980001''), (5028002, ''1988C980002'', ''C'', 0, ''19880110'', ''21000110'', 1, ''19880110'', ''99e0980002''),
    (5028003, ''1987C980003'', ''C'', 0, ''19870615'', ''21000615'', 1, ''19870615'', ''98e0980003''), (5028004, ''1987T980004'', ''T'', 0, ''19871231'', ''21001231'', 1, ''19871231'', ''98e0980004''),
    (5028005, ''1987T980005'', ''T'', 0, ''19870301'', ''21000301'', 1, ''19870301'', ''98e0980005''), (5028006, ''1988T980006'', ''T'', 0, ''19881231'', ''21001231'', 1, ''19881231'', ''99e0980006'');
SET IDENTITY_INSERT rcs.Surete OFF;
INSERT INTO rcs.PartieSurete (IdSurete, Qualite, Ordre, IdIdentite) VALUES (5028001, N''Debiteur'', 1, 5028001), (5028002, N''Debiteur'', 1, 5028003);
SET IDENTITY_INSERT rcs.FormaliteSurete ON;
-- 011 : la mention de 1989 d''une inscription de 1988, comptée avec elle ; 012 et 013 : radiations du 30/06/1988 et du 31/12/1988 ; 014 : radiation de 1987 ; 015 : du 01/01/1989, hors de la période.
INSERT INTO rcs.FormaliteSurete (Id, IdSurete, DateEffet, Texte, NumeroRegistre, Nature, Ordre) VALUES (5028011, 5028001, ''19890201'', ''Mention'', ''00e0980011'', ''Mention'', 1), (5028012, 5028002, ''19880630'', ''Radiée'', ''99e0980012'', ''Radiation'', 1),
    (5028013, 5028003, ''19881231'', ''Radiée'', ''99e0980013'', ''Radiation'', 1), (5028014, 5028004, ''19871231'', ''Radiée'', ''98e0980014'', ''Radiation'', 1), (5028015, 5028005, ''19890101'', ''Radiée'', ''00e0980015'', ''Radiation'', 1);
SET IDENTITY_INSERT rcs.FormaliteSurete OFF;
INSERT INTO rcs.ActeSurete (IdSurete, IdFormalite, TypeActe) VALUES (5028002, 5028012, ''SSP''), (5028003, 5028013, ''BR'');';
