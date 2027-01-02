-- « Notification à un autre greffe » (PROC_NOTIF ; NOTIF de RIG v2, lot 32 du plan-30d57fd7, 02/01/2027). Identifiants 9793xxx, noms fictifs. Les greffes N242 (sans échange par fichier) et E243 (client, mis ici en
-- échange par fichier) sont ceux de PROC_EDNOTIF.sql. Le dossier a deux formalités : un transfert de siège (TSSM), qui se notifie, et une autre qui ne se notifie pas.
-- Les articles : le titre NOTIFRCS à 0, l'émolument 47 (25,17 HT) et le débours 49 (8,07 HT) de RIG_DEV ; 26-47 et 26-49 viennent de PROC_IMMATSEC.sql et PROC_IMMAT.sql.
EXEC sp_executesql N'
INSERT INTO ref.Civilite (Code) SELECT ''PM'' WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = ''PM'');
INSERT INTO rcs.TypeEvenementRegistre (Code, LibelleEdition, CodeInpi) SELECT v.c, ''1'', ''1'' FROM (VALUES (''TSSM''), (''CAPI'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre AS x WHERE x.Code = v.c);
INSERT INTO edi.TypeNotification (Code, Libelle, Montant) SELECT v.c, v.l, 0 FROM (VALUES (''MM1'', ''Modification principale''), (''MTS'', ''Transfert sans maintien'')) AS v (c, l)
WHERE NOT EXISTS (SELECT 1 FROM edi.TypeNotification AS x WHERE x.Code = v.c);
UPDATE ref.Greffe SET ANotificationEdiPc = 1 WHERE Code = ''E243'';
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES (9793001, ''3'', ''R'', ''du Transfert'', ''38000'', ''GRENOBLE'', ''FRA''), (9793002, ''5'', ''R'', ''du Conseil'', ''38100'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) VALUES (9793001, ''Morale''); SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON; INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, Civilite, Denomination) VALUES (9793001, 9793001, 9793001, ''PM'', N''NOTIFIEE ALPHA''); SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
VALUES (9793001, 9793001, ''B1'', ''2020B97931'', ''597930012'', ''20200101'', ''C'', 0, ''20200101'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rcs.InscriptionRegistre ON;
INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite) VALUES (9793001, ''F99/979301'', ''M'', ''19990105''), (9793002, ''F99/979302'', ''M'', ''19990106'');
SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdInscriptionRegistre, CodeProcessus, EtatAction) VALUES (9793001, 9793001, 9793001, ''MB1'', ''2''), (9793002, 9793001, 9793002, ''MB1'', ''2'');
SET IDENTITY_INSERT rcs.Action OFF;
SET IDENTITY_INSERT rcs.EvenementRegistre ON;
INSERT INTO rcs.EvenementRegistre (Id, IdAction, Ordre, TypeEvenement, DateEffet, EstObjetDepot) VALUES (9793001, 9793001, 1, ''TSSM'', ''19981220'', 0), (9793002, 9793002, 1, ''CAPI'', ''19981221'', 0);
SET IDENTITY_INSERT rcs.EvenementRegistre OFF;
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Civilite, Type, Statut, EstComptePc, EstCompteWeb) VALUES (9793001, ''NOTIFCPT'', ''9793001'', ''CONSEIL NOTIFICATION'', ''PM'', ''C'', ''A'', 0, 0);
INSERT INTO jeu.ClientAdresse (IdClient, LigneAdresse, CodePostal, Localite, Pays, ParDefaut, IdAdresse) VALUES (9793001, ''5 Rue du Conseil'', ''38100'', ''GRENOBLE'', ''FRA'', 1, 9793002);
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle)
SELECT 9793001, ''26-NOTIFRCS'', ''Notification au registre'', 0, ''TI'', ''20260302'', ''A'', 2300191 WHERE NOT EXISTS (SELECT 1 FROM fac.Article AS x WHERE x.CodeArticle = ''26-NOTIFRCS'');
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticleRemplace, CodeArticle, DateDebut, Regroupement, IdPeriodeTarif) VALUES
    (9793001, ''21-NOTIFRCS'', ''24-NOTIFRCS'', ''20240501'', ''R-NOTIFRCS'', 5), (9793002, ''24-NOTIFRCS'', ''26-NOTIFRCS'', ''20260302'', ''R-NOTIFRCS'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
INSERT INTO jeu.InscritMoral (IdDossier, IdInscrit, Denomination) VALUES (9793001, 9793001, ''NOTIFIEE ALPHA'');
INSERT INTO jeu.Etablissement (Id, IdDossier, IdAdresse, TypeAdresse, EstSupprime, Ordre) VALUES (9793001, 9793001, 9793001, ''SPM'', 0, 1);';
