-- « Correction d'une formalité » (PROC_XACTION : XACTION de RIG v2), lot 2 du plan-30d57fd7, 23/12/2026. Identifiants 92102xx, noms fictifs. Joue apres PROC_DAS.sql, PROC_DCA.sql et
-- PROC_IMMAT.sql (BODACC, BODACC_RCS_XML et _DET, TYPE_BODACC, CODE_TARIF_BODACC) et PROC_MB1.sql (PASSAGE_CFE).
--   Les codes XCOR1 à XCOR3 n'existent pas : un vrai code ferait entrer ces demandes dans les listes de PROC_DAS, PROC_IMMATPP et PROC_MB1.
--   9210201 XCOR1 : inscription, evenement, mention, passage CFE, depot, annonce a envoyer (1) et son texte ;  9210202 XCOR2 : un depot, sans annonce, deja corrige le jour meme ;
--   9210203 XCOR3 : annonce publiee (5) ;  9210204 XCOR1 : a supprimer ;  9210205 XCOR1 : validee il y a cent jours, absente de la liste (la recherche la trouve).
IF OBJECT_ID(N'v2.ETAT_BODACC') IS NULL CREATE TABLE v2.ETAT_BODACC (R_ETATBODACC_VALEUR varchar(2) NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.ETAT_BODACC', 'R_ETATBODACC_LIBELLE_ECRAN') IS NULL ALTER TABLE v2.ETAT_BODACC ADD R_ETATBODACC_LIBELLE_ECRAN varchar(35) NULL;
EXEC sp_executesql N'
INSERT INTO v2.ETAT_BODACC (R_ETATBODACC_VALEUR, R_ETATBODACC_LIBELLE_ECRAN) SELECT v.c, v.l FROM (VALUES (''1'', ''A envoyer''), (''5'', ''Publié''), (''8'', ''A envoyer après suspension''), (''14'', ''Suspendu par le greffe'')) AS v(c, l) WHERE NOT EXISTS (SELECT 1 FROM v2.ETAT_BODACC WHERE R_ETATBODACC_VALEUR = v.c);
UPDATE e SET R_ETATBODACC_LIBELLE_ECRAN = v.l FROM v2.ETAT_BODACC AS e JOIN (VALUES (''1'', ''A envoyer''), (''5'', ''Publié''), (''8'', ''A envoyer après suspension''), (''14'', ''Suspendu par le greffe'')) AS v(c, l) ON v.c = e.R_ETATBODACC_VALEUR;
INSERT INTO fac.TarifBodacc (Code, Libelle, Montant, MontantRectificatif, Monnaie) VALUES (''Y'', ''Tarif du banc'', 11, 4, ''EUR''), (''Z'', ''Autre tarif du banc'', 22, 5, ''EUR'');
INSERT INTO jeu.TypeAnnonceV2 (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS) VALUES (''Y0001'', ''Y''), (''Z0001'', ''Z'');
INSERT INTO rcs.TypeEvenementRegistre (Code, LibelleEdition) SELECT v.c, v.l FROM (VALUES (''XEVT1'', N''Changement du banc''), (''XEVT2'', N''Autre changement''), (''PTRAT'', N''Projet de transfert'')) AS v(c, l) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = v.c);
INSERT INTO rcs.TypeMention (Code, Nature, EstDiffusableKbis) SELECT ''XMEN1'', ''P'', 1 WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = ''XMEN1'');
INSERT INTO rcs.TypeMention (Code, Nature, EstDiffusableKbis) SELECT ''XMEN2'', ''P'', 0 WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = ''XMEN2'');
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES (9210201, ''3'', ''R'', ''des Corrections'', ''38000'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (9210201, ''Morale''), (9210202, ''Morale''), (9210203, ''Physique''), (9210204, ''Morale''), (9210205, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, Civilite, Denomination, Patronyme, NomUsage, Prenom) VALUES (9210201, 9210201, 9210201, ''PM'', N''CORRIGE ALPHA'', NULL, NULL, NULL), (9210202, 9210202, 9210201, ''PM'', N''CORRIGE BETA'', NULL, NULL, NULL),
    (9210203, 9210203, 9210201, ''MR'', NULL, N''CORRIGE'', NULL, N''Gaston Emile''), (9210204, 9210204, 9210201, ''PM'', N''CORRIGE DELTA'', NULL, NULL, NULL), (9210205, 9210205, 9210201, ''PM'', N''CORRIGE EPSILON'', NULL, NULL, NULL);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (9210201, 9210201, ''B1'', ''2020B92101'', ''20200115'', ''C'', 0, ''20200115'', ''1'', 0, 0, 0, 0, 0), (9210202, 9210202, ''B1'', ''2020B92102'', ''20200115'', ''C'', 0, ''20200115'', ''1'', 0, 0, 0, 0, 0), (9210203, ''A1'', ''2026A92103'', ''20260115'', ''C'', 0, ''20260115'', ''1'', 0, 0, 0, 0, 0),
    (9210204, 9210204, ''B1'', ''2020B92104'', ''20200115'', ''C'', 0, ''20200115'', ''1'', 0, 0, 0, 0, 0), (9210205, 9210205, ''B1'', ''2020B92105'', ''20200115'', ''C'', 0, ''20200115'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rcs.InscriptionRegistre ON;
INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite) VALUES (9210201, ''F26/921001'', ''M'', ''20260601''), (9210203, ''F26/921003'', ''M'', ''20260601''), (9210204, ''F26/921004'', ''M'', ''20260601''), (9210205, ''F26/921005'', ''M'', ''20260601'');
SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
SET IDENTITY_INSERT rcs.Depot ON;
INSERT INTO rcs.Depot (Id, NumeroDepot, DateDepot, CategorieDepot) VALUES (9210201, ''A2026/921001'', ''20260601'', ''A''), (9210202, ''A2026/921002'', ''20260601'', ''A''), (9210204, ''A2026/921004'', ''20260601'', ''A'');
SET IDENTITY_INSERT rcs.Depot OFF;
INSERT INTO rcs.ActeDepose (IdDepot, TypeActe, Ordre, EtatInpi, EtatInpiDonnees) VALUES (9210201, ''STATU'', 1, ''1'', ''1''), (9210202, ''PVAG'', 1, ''3'', ''3''), (9210204, ''STATU'', 1, ''1'', ''1'');
SET IDENTITY_INSERT rcs.PassageCfe ON;
INSERT INTO rcs.PassageCfe (Id, CentreFormalites, TypeLiasse, NumeroLiaison, EstDirect, ModifieLe) VALUES (9210201, ''G'', ''M2'', ''G92026092101'', 1, ''20260601''), (9210204, ''G'', ''M2'', ''G92026092104'', 1, ''20260601'');
SET IDENTITY_INSERT rcs.PassageCfe OFF;
INSERT INTO jeu.AnnonceV2 (BDCCR_ID_BDCRC, BDCCR_TYPE_BODACC, BDCCR_TYPE_ANNONCE, BDCCR_ETAT_BODACC, BDCCR_TARIF_BO_APPLIQUE, BDCCR_COUT_BODACC, BDCCR_MONNAIE, BDCCR_BODACC_PREALABLE, BDCCR_AP_SUR_NI, BDCCR_ETAT_ELECT, BDCCR_CONTROLE_QUALITE_VERIFIE) VALUES
    (9210201, ''Y0001'', ''C'', ''1'', ''Y'', 11, ''EUR'', 0, 0, 0, 0), (9210203, ''Y0001'', ''C'', ''5'', ''Y'', 11, ''EUR'', 0, 0, 1, 0), (9210204, ''Y0001'', ''C'', ''1'', ''Y'', 11, ''EUR'', 0, 0, 0, 0);
INSERT INTO jeu.AnnonceContenuV2 (BDCRCX_ID_BDCRCX, BDCRCX_ID_BDCRC, BDCRCX_DENOMINATION_USAGE, BDCRCX_PATRONYME, BDCRCX_PRENOMS_ETAT_CIVIL, BDCRCX_DESCRIPTIF, BDCRCX_ACTIVITE_DECLAREE, BDCRCX_VARIABLE, BDCRCX_RADIATION, BDCRCX_ID_ADRBS_SP) VALUES
    (9210201, 9210201, ''CORRIGE ALPHA'', NULL, NULL, ''Modification du capitale.'', NULL, 0, 0, 9210201), (9210203, 9210203, NULL, ''CORRIGE'', ''Gaston Emile'', NULL, ''Vente de légumes'', 0, 0, NULL), (9210204, 9210204, ''CORRIGE DELTA'', NULL, NULL, ''À supprimer.'', NULL, 0, 0, NULL);
INSERT INTO jeu.AnnoncePersonneV2 (BDCRCXD_ID_BDCRCXD, BDCRCXD_ID_BDCRCX, BDCRCXD_TYPE_DETAIL, BDCRCXD_ADMINISTRATION, BDCRCXD_NON_INSCRIT, BDCRCXD_PM) VALUES (9210201, 9210201, ''DIRI'', ''Gérant : EXEMPLE Anne'', 0, 0), (9210203, ''ACQ'', ''Acquéreur du banc'', 0, 0);
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdDepot, IdInscriptionRegistre, IdPassageCfe, IdAnnonceBodacc, CodeProcessus, EtatAction, DateArrivee, NumeroArrivee) VALUES
    (9210201, 9210201, 9210201, 9210201, 9210201, 9210201, ''MB1'', ''2'', ''20260530'', ''921001''), (9210202, 9210202, 9210202, NULL, NULL, NULL, ''DAS'', ''2'', ''20260530'', ''921002''), (9210203, 9210203, NULL, 9210203, NULL, 9210203, ''A1_C'', ''2'', ''20260530'', ''921003''),
    (9210204, 9210204, 9210204, 9210204, 9210204, 9210204, ''MB1'', ''2'', ''20260530'', ''921004''), (9210205, 9210205, NULL, 9210205, NULL, NULL, ''MB1'', ''2'', ''20260530'', ''921005'');
SET IDENTITY_INSERT rcs.Action OFF;
SET IDENTITY_INSERT rcs.EvenementRegistre ON;
INSERT INTO rcs.EvenementRegistre (Id, IdAction, Ordre, TypeEvenement, DateEffet, EstObjetDepot, Texte) VALUES (9210201, 9210201, 1, ''XEVT1'', ''20260601'', 0, N''Texte fautif''), (9210204, 9210204, 1, ''XEVT1'', ''20260601'', 0, NULL);
SET IDENTITY_INSERT rcs.EvenementRegistre OFF;
SET IDENTITY_INSERT rcs.Mention ON;
INSERT INTO rcs.Mention (Id, IdDossier, IdAction, TypeMention, Ordre, EstDiffusable, Texte, NumeroMention) VALUES (9210201, 9210201, 9210201, ''XMEN1'', 1, 1, N''Mention à retirer'', ''F26/921001''), (9210204, 9210204, 9210204, ''XMEN1'', 1, 1, N''Mention supprimée'', ''F26/921004'');
SET IDENTITY_INSERT rcs.Mention OFF;
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, ValideeLe, EstEnCours, IdDossier, IdAction, IdDemandeVisee, NumeroIndicatif) VALUES
    (9210201, ''D2692100001'', ''CORRIGE ALPHA'', ''V'', ''XCOR1'', DATEADD(day, -1, @aujourdhui), DATEADD(day, -1, @aujourdhui), 0, 9210201, 9210201, NULL, ''2020B92101''),
    (9210202, ''D2692100002'', ''CORRIGE BETA'', ''V'', ''XCOR2'', DATEADD(day, -2, @aujourdhui), DATEADD(day, -2, @aujourdhui), 0, 9210202, 9210202, NULL, ''2020B92102''),
    (9210203, ''D2692100003'', ''CORRIGE Gaston'', ''V'', ''XCOR3'', DATEADD(day, -3, @aujourdhui), DATEADD(day, -3, @aujourdhui), 0, 9210203, 9210203, NULL, ''2026A92103''),
    (9210204, ''D2692100004'', ''CORRIGE DELTA'', ''V'', ''XCOR1'', DATEADD(day, -4, @aujourdhui), DATEADD(day, -4, @aujourdhui), 0, 9210204, 9210204, NULL, ''2020B92104''),
    (9210205, ''D2692100005'', ''CORRIGE EPSILON'', ''V'', ''XCOR1'', DATEADD(day, -100, @aujourdhui), DATEADD(day, -100, @aujourdhui), 0, 9210205, 9210205, NULL, ''2020B92105''),
    (9210209, ''D2692100009'', ''CORRIGE BETA'', ''V'', ''XACTION'', DATEADD(day, -1, @aujourdhui), DATEADD(day, -1, @aujourdhui), 0, 9210202, 9210202, 9210202, ''2020B92102'');
', N'@aujourdhui datetime', @aujourdhui;
