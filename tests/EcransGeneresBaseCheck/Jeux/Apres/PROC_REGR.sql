-- « Registres du RCS » (PROC_REGR de RIG v2, lot 24 du plan-9ec7f16d, 24/12/2026). Identifiants 974xxxx. Le registre precedent finit avant-hier a 17 h ; hier, deux formalites a certifier et une d'un
-- agent commercial (hors du registre, RCHRO_C1) ; une d'avant le registre precedent, jamais certifiee : comptee, hors du registre, comme dans RIG v2.
IF OBJECT_ID(N'v2.COLLECTION') IS NULL CREATE TABLE v2.COLLECTION (CLLCT_ID_CLLCT int NOT NULL PRIMARY KEY, CLLCT_LIBELLE varchar(50) NULL, CLLCT_LIBELLE_ECRAN varchar(255) NULL, CLLCT_DATE_CREATION datetime NULL, CLLCT_PROPRIETAIRE varchar(32) NULL);
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RGCH'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Separateur, TailleChrono, Debut) VALUES (''RGCH'', YEAR(@aujourdhui), ''ASC'', 4, ''/'', 4, 1);
INSERT INTO ref.Civilite (Code) SELECT ''PM'' WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = ''PM'');
SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) VALUES (9740001, ''Morale''), (9740002, ''Morale''); SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON; INSERT INTO rcs.Identite (IdPersonne, Id, Civilite, Denomination) VALUES (9740001, 9740001, ''PM'', N''REGISTRE ALPHA''), (9740002, 9740002, ''PM'', N''REGISTRE AGENT''); SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
VALUES (9740001, 9740001, ''B1'', ''2020B97401'', ''597400013'', ''20200101'', ''C'', 0, ''20200101'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
VALUES (9740002, 9740002, ''AC'', ''2020AC97402'', ''597400021'', ''20200101'', ''C'', 0, ''20200101'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rcs.RegistreAuthentique ON;
INSERT INTO rcs.RegistreAuthentique (Id, Numero, Du, Au) VALUES (9740001, ''2026/9001'', DATEADD(day, -9, @aujourdhui), DATEADD(hour, -31, CAST(@aujourdhui AS datetime)));
SET IDENTITY_INSERT rcs.RegistreAuthentique OFF;
-- Les formalités du jeu BODACC (PROC_BORENV.sql), datées de la veille elles aussi : déjà dans le registre précédent.
UPDATE rcs.InscriptionRegistre SET IdRegistreAuthentique = 9740001 WHERE Id BETWEEN 3926001 AND 3926033;
SET IDENTITY_INSERT rcs.InscriptionRegistre ON;
INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite) VALUES (9740001, ''F99/974001'', ''M'', DATEADD(hour, -15, CAST(@aujourdhui AS datetime))), (9740002, ''F99/974002'', ''M'', DATEADD(hour, -14, CAST(@aujourdhui AS datetime))),
    (9740003, ''F99/974003'', ''M'', DATEADD(hour, -13, CAST(@aujourdhui AS datetime))), (9740004, ''F99/974000'', ''M'', DATEADD(day, -5, CAST(@aujourdhui AS datetime)));
SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdInscriptionRegistre, CodeProcessus, EtatAction) VALUES (9740001, 9740001, 9740001, ''MB1'', ''2''), (9740002, 9740001, 9740002, ''MB1'', ''2''), (9740003, 9740002, 9740003, ''MAC'', ''2''), (9740004, 9740001, 9740004, ''MB1'', ''2'');
SET IDENTITY_INSERT rcs.Action OFF;
', N'@aujourdhui date', @aujourdhui;
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.DemandeCasier ON;
INSERT INTO rcs.DemandeCasier (Id, IdAction, IdIdentite, Etat, EnvoyeeLe, CodesRejet) VALUES (9740001, 9740001, 9740001, ''2'', ''19990315'', ''0111''), (9740002, 9740001, 9740001, ''8'', ''19990316'', NULL);
SET IDENTITY_INSERT rcs.DemandeCasier OFF;
INSERT INTO jeu.InscritMoral (IdDossier, IdInscrit, Denomination) VALUES (9740001, 9740001, ''REGISTRE ALPHA'');';
