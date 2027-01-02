-- « Parutions au BODACC » (PROC_BODCP : BODCP et LBODCP de RIG v2, lot 24 du plan-9ec7f16d, 24/12/2026). Identifiants 972xxxx, noms fictifs. Deux ventes parues (types A0107 et A0001),
-- et leur jumeau ecarte : une immatriculation parue (B0101), qui n'a pas de certificat. L'adresse du certificat : celle de la lettre d'envoi de la formalite d'origine.
EXEC sp_executesql N'
INSERT INTO jeu.FileEditionV2 (FLEDT_ID_FLEDT, FLEDT_NOM_RIG, FLEDT_IMPRESSION_AUTO) VALUES (9720001, ''BODCP'', 0);
INSERT INTO ref.Civilite (Code) SELECT ''PM'' WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = ''PM'');
SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) VALUES (9720001, ''Morale''), (9720002, ''Morale''); SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON; INSERT INTO rcs.Identite (IdPersonne, Id, Civilite, Denomination) VALUES (9720001, 9720001, ''PM'', N''PARUTION ALPHA''), (9720002, 9720002, ''PM'', N''PARUTION BETA''); SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
VALUES (9720001, 9720001, ''B1'', ''2020B97201'', ''597200017'', ''20200101'', ''C'', 0, ''20200101'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
VALUES (9720002, 9720002, ''B1'', ''2020B97202'', ''597200025'', ''20200101'', ''C'', 0, ''20200101'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO jeu.AnnonceV2 (BDCCR_ID_BDCRC, BDCCR_TYPE_BODACC, BDCCR_ETAT_BODACC, BDCCR_DATE_PUBLICITE, BDCCR_NUM_PARUTION, BDCCR_NUMERO_ANNONCE) VALUES
    (9720001, ''A0107'', ''5'', DATEADD(day, -3, @aujourdhui), ''20260041'', ''412''), (9720002, ''A0001'', ''10'', DATEADD(day, -3, @aujourdhui), ''20260041'', ''415''), (9720003, ''B0101'', ''5'', DATEADD(day, -3, @aujourdhui), ''20260041'', ''416'');
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdAnnonceBodacc, CodeProcessus, EtatAction) VALUES (9720001, 9720001, 9720001, ''MB1'', ''2''), (9720002, 9720002, 9720002, ''MB1'', ''2''), (9720003, 9720002, 9720003, ''B1_C'', ''2'');
SET IDENTITY_INSERT rcs.Action OFF;
INSERT INTO jeu.InfoDestinataireV2 (INFDS_ID_INFDS, INFDS_BLOC_ADRESSE) VALUES (2720001, ''CABINET ALPHA|1 Rue du Port|38000 GRENOBLE'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, EstEnCours, IdAction) VALUES (2720001, ''D2600197201'', ''PARUTION ALPHA'', ''V'', ''MB1'', ''20260102'', 0, 9720001);
INSERT INTO jeu.LigneEditionV2 (LGEDT_ID_LGEDT, LGEDT_ID_DMND, LGEDT_ID_INFDS, LGEDT_CODE_MODELE_DOC) VALUES (2720001, 2720001, 2720001, ''EFORMA1_1_IMP'');
', N'@aujourdhui date', @aujourdhui;
EXEC sp_executesql N'
INSERT INTO jeu.InscritMoral (IdDossier, IdInscrit, Denomination) VALUES (9720001, 9720001, ''PARUTION ALPHA''), (9720002, 9720002, ''PARUTION BETA'');';
