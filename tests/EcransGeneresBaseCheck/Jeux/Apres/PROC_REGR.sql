-- « Registres du RCS » (PROC_REGR de RIG v2, lot 24 du plan-9ec7f16d, 24/12/2026). Identifiants 974xxxx. Le registre precedent finit avant-hier a 17 h ; hier, deux formalites a certifier et une d'un
-- agent commercial (hors du registre, RCHRO_C1) ; une d'avant le registre precedent, jamais certifiee : comptee, hors du registre, comme dans RIG v2.
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_AUTRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_AUTRE int NULL;
IF OBJECT_ID(N'v2.COLLECTION') IS NULL CREATE TABLE v2.COLLECTION (CLLCT_ID_CLLCT int NOT NULL PRIMARY KEY, CLLCT_LIBELLE varchar(50) NULL, CLLCT_LIBELLE_ECRAN varchar(255) NULL, CLLCT_DATE_CREATION datetime NULL, CLLCT_PROPRIETAIRE varchar(32) NULL);
IF OBJECT_ID(N'v2.REGISTRE_AUTHENTIQUE') IS NULL CREATE TABLE v2.REGISTRE_AUTHENTIQUE (RGAUT_ID_RGAUT int NOT NULL PRIMARY KEY, RGAUT_ID_LGEDT int NULL, RGAUT_TYPE_REGISTRE varchar(7) NULL, RGAUT_ETAT_REGISTRE varchar(1) NULL, RGAUT_NUM_REGISTRE varchar(9) NULL, RGAUT_MIN varchar(11) NULL, RGAUT_MAX varchar(11) NULL, RGAUT_DATE_MIN datetime NULL, RGAUT_DATE_MAX datetime NULL, RGAUT_DATE_CERTIFICAT datetime NULL);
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
INSERT INTO v2.REGISTRE_AUTHENTIQUE (RGAUT_ID_RGAUT, RGAUT_TYPE_REGISTRE, RGAUT_ETAT_REGISTRE, RGAUT_NUM_REGISTRE, RGAUT_DATE_MIN, RGAUT_DATE_MAX) VALUES (9740001, ''F'', ''1'', ''2026/9001'', DATEADD(day, -9, @aujourdhui), DATEADD(hour, -31, CAST(@aujourdhui AS datetime)));
SET IDENTITY_INSERT rcs.InscriptionRegistre ON;
INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite) VALUES (9740001, ''F99/974001'', ''M'', DATEADD(hour, -15, CAST(@aujourdhui AS datetime))), (9740002, ''F99/974002'', ''M'', DATEADD(hour, -14, CAST(@aujourdhui AS datetime))),
    (9740003, ''F99/974003'', ''M'', DATEADD(hour, -13, CAST(@aujourdhui AS datetime))), (9740004, ''F99/974000'', ''M'', DATEADD(day, -5, CAST(@aujourdhui AS datetime)));
SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdInscriptionRegistre, CodeProcessus, EtatAction) VALUES (9740001, 9740001, 9740001, ''MB1'', ''2''), (9740002, 9740001, 9740002, ''MB1'', ''2''), (9740003, 9740002, 9740003, ''MAC'', ''2''), (9740004, 9740001, 9740004, ''MB1'', ''2'');
SET IDENTITY_INSERT rcs.Action OFF;
', N'@aujourdhui date', @aujourdhui;
EXEC sp_executesql N'
INSERT INTO jeu.InscritMoral (IdDossier, IdInscrit, Denomination) VALUES (9740001, 9740001, ''REGISTRE ALPHA'');';
