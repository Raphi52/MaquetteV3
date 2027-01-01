-- Le jeu des trois gestes sur une inscription existante (PROC_XXINS, PROC_TRA_INS, PROC_RENTP ; lot 5 du plan-502d009e, 30/12/2026) : identifiants 1106xxx. Joué après PROC_CINS.sql, PROC_INS_M.sql
-- et PROC_RADINS.sql, dont il garde les types et les séries. Aucune donnée réelle.
-- Le type ZZ, au banc seul, a SA série EZZ (numéros redonnés, dernier donné : 50) : rendre un numéro ne dérange aucun autre jeu.
-- 001 ZZ, tout son contenu, à supprimer en libérant ; 002 la suivante, qui la renouvelle ; 003 ZZ au numéro jamais donné ; 004 venue des inscriptions en masse ; 005 à supprimer sans libérer ;
-- 006, 007 et 008 (radiée) de DEPART DU BANC, 009 de DEPART et d'ARRIVEE ; 010 du Trésor, jumelle de 1313104 ; 011 du Trésor, débiteur sans dossier ni SIREN. 006, 007 et 009 sont du jour : la liste à l'ouverture.
EXEC(N'
INSERT INTO rcs.TypeSurete (Code, Libelle, SerieNumero, ValiditeAnnees, EstRenouvelable, EstMontantObligatoire) VALUES (''ZZ'', ''Sûreté du banc'', ''EZZ'', 5, 1, 0);
INSERT INTO rcs.ReglageSurete (TypeSurete, Nom, Valeur, DateActivation) VALUES (''ZZ'', ''TypeNumeroMetier'', ''EZZ'', ''18000101'');
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut, Chrono, GestionRendus) VALUES (''EZZ'', 2026, ''ALC'', 4, ''Z'', 6, 1, 50, 1);
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NomVoie, CodePostal, Localite, Pays) VALUES (1106501, ''8 rue de Belgrade'', ''38000'', ''Grenoble'', ''FRA''), (1106502, ''3 rue du Transfert'', ''38000'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature, EstEntreprise) VALUES (1106301, ''Morale'', 1), (1106302, ''Morale'', 1), (1106303, ''Morale'', 1), (1106304, ''Morale'', 1);
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, FormeJuridique, IdAdresse) VALUES
    (1106301, 1106301, ''511060301'', ''PM'', ''DEPART DU BANC'', ''SARL'', 1106502), (1106302, 1106302, ''511060302'', ''PM'', ''ARRIVEE DU BANC'', ''SARL'', 1106502),
    (1106303, 1106303, ''511060303'', ''PM'', ''HOMONYME DU BANC'', ''SARL'', 1106502), (1106304, 1106304, ''511060304'', ''PM'', ''HOMONYME DU BANC'', ''SARL'', 1106502);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
    SELECT 1106300 + n, 1106300 + n, ''B1'', CONCAT(''2020B6130'', n), CONCAT(''51106030'', n), ''20200101'', ''C'', 0, ''20200101'', ''1'', 0, 0, 0, 0, 0 FROM (VALUES (1), (2), (3), (4)) AS v (n);
SET IDENTITY_INSERT rcs.Dossier OFF;');
DECLARE @j varchar(8) = CONVERT(varchar(8), @aujourdhui, 112);
DECLARE @s nvarchar(max) = REPLACE(N'
SET IDENTITY_INSERT rcs.Surete ON;
INSERT INTO rcs.Surete (Id, NumeroInscription, TypeSurete, EstParTransfert, DateInscription, DatePeremption, EstRenouvelable, DateDiffusion, NumeroRegistre, ModifieeLe) VALUES
    (1106001, ''2026Z000012'', ''ZZ'', 0, ''20260504'', ''21000504'', 1, ''20260504'', ''26e0920001'', ''20260504''),
    (1106002, ''2026Z000013'', ''ZZ'', 0, ''20260505'', ''21000505'', 1, ''20260505'', ''26e0920002'', ''20260505''),
    (1106003, ''2026Z000999'', ''ZZ'', 0, ''20260506'', ''21000506'', 1, ''20260506'', ''26e0920003'', ''20260506''),
    (1106004, ''2026C920004'', ''C'', 0, ''20260507'', ''21000507'', 1, ''20260507'', ''26e0920004'', ''20260507''),
    (1106005, ''2026Z000014'', ''ZZ'', 0, ''20260508'', ''21000508'', 1, ''20260508'', ''26e0920005'', ''20260508''),
    (1106006, ''2026C920006'', ''C'', 0, ''{JOUR}'', ''21000509'', 1, ''20260509'', ''26e0920006'', ''20260509''),
    (1106007, ''2026C920007'', ''C'', 0, ''{JOUR}'', ''21000510'', 1, ''20260510'', ''26e0920007'', ''20260510''),
    (1106008, ''2018C920008'', ''C'', 0, ''20180511'', ''20230511'', 1, ''20180511'', ''18e0920008'', ''20180511''),
    (1106009, ''2026C920009'', ''C'', 0, ''{JOUR}'', ''21000512'', 1, ''20260512'', ''26e0920009'', ''20260512''),
    (1106010, ''2023T920010'', ''T'', 0, ''20230115'', ''21000115'', 1, ''20230115'', ''23e0920010'', ''20230115''),
    (1106011, ''2023T920011'', ''T'', 0, ''20230116'', ''21000116'', 1, ''20230116'', ''23e0920011'', ''20230116'');
SET IDENTITY_INSERT rcs.Surete OFF;', N'{JOUR}', @j);
EXEC (@s);
EXEC(N'
UPDATE rcs.Surete SET IdSuretePrecedente = 1106001 WHERE Id = 1106002;
UPDATE rcs.Surete SET EstLiquide = 1, Monnaie = ''EUR'', MontantTotal = 1234.56 WHERE Id IN (1106001, 1106010);
INSERT INTO jeu.PartieSurete (Id, IdEntreprise, IdSurete, Ordre, Civilite, Denomination, Siren, Qualite)
    SELECT 1106200 + n, 1106301, 1106000 + n, 1, ''PM'', ''DEPART DU BANC'', ''511060301'', ''Debiteur'' FROM (VALUES (1), (2), (3), (4), (5), (6), (7), (8), (9)) AS v (n);
INSERT INTO jeu.PartieSurete (Id, IdEntreprise, IdSurete, Ordre, Civilite, Denomination, Siren, Qualite) VALUES
    (1106219, 1106302, 1106009, 2, ''PM'', ''ARRIVEE DU BANC'', ''511060302'', ''Debiteur''), (1106210, 1313301, 1106010, 1, ''PM'', ''LOCATAIRE DU BANC'', ''513133010'', ''Debiteur''),
    (1106211, NULL, 1106011, 1, ''PM'', ''INCONNU DU BANC'', NULL, ''Debiteur'');
INSERT INTO jeu.PartieSurete (Id, IdSurete, Qualite, IdAdresse, Ordre, Civilite, Denomination)
    SELECT 1106400 + n, 1106000 + n, ''Creancier'', 1106501, 1, ''PM'', CASE WHEN n >= 10 THEN ''POLE DE RECOUVREMENT SPECIALISE DE L''''ISERE'' ELSE ''PRETEUR DU BANC'' END FROM (VALUES (1), (6), (7), (8), (9), (10), (11)) AS v (n);
SET IDENTITY_INSERT rcs.BienGreve ON;
INSERT INTO rcs.BienGreve (Id, IdSurete, Ordre, Description) VALUES (1106601, 1106001, 1, ''Une presse''), (1106602, 1106001, 2, ''Un tour'');
SET IDENTITY_INSERT rcs.BienGreve OFF;
INSERT INTO rcs.Note (IdSurete, EcriteLe, Texte, EstDiffusable) VALUES (1106001, ''20260504'', ''Saisie sur la mauvaise société'', 0);
INSERT INTO rcs.ActeSurete (IdSurete, TypeActe, DateActe) VALUES (1106001, ''SSP'', ''20260501'');
INSERT INTO rcs.FormaliteSurete (IdSurete, DateEffet, Texte, NumeroRegistre, Nature, Ordre) VALUES (1106008, ''20210601'', ''Radiée du banc'', ''18e0920008'', ''Radiation'', 1);
INSERT INTO rcs.FormaliteSurete (IdSurete, DateEffet, Texte, NumeroRegistre, Nature, Ordre, TypeMention) VALUES (1106001, ''20260510'', ''Mention du banc'', ''26e0920012'', ''Mention'', 1, NULL);
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, IdSurete, Nom, CreeLe) VALUES
    (1106701, ''26911060701'', ''V'', ''XINS'', 0, 1106001, ''DEPART DU BANC (511060301)'', ''20260504'');
INSERT INTO jeu.LotInscriptionV2 (IMLOT_ID_IMLOT, IMLOT_ID_IMCRN, IMLOT_ETAT_TRAITEMENT) VALUES (1106800, 1101401, ''E'');
INSERT INTO jeu.InscriptionRecueV2 (IMINS_ID_IMINS, IMINS_ID_IMLOT, IMINS_ID_INSCR, IMINS_ETAT_TRAITEMENT) VALUES (1106801, 1106800, 1106004, ''V'');');
