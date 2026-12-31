-- « Immatriculation d'une société » (PROC_IMMAT, processus B1_C de RIG v2) : les demandes B1_C du greffe 9201 (lot 11 du plan-0b5d53ce,
-- 03/12/2026). Lues par LecteurImmatriculation.cs, ecrites par EcrivainImmatriculation.cs (PROC_IMMAT.gestes). Identifiants 1 10x xxx.
-- Les tables et colonnes manquantes au banc sont ajoutees aux types de RIG_DEV (SQL-DEV\DEV, sys.columns, 03/12/2026) ; celles que
-- PROC_XEX.sql (joue apres) cree a sa forme (CAPITAL, ACTIVITE) le sont ici a la meme forme, completees.
-- Les demandes (une ligne de l'ecran chacune, sauf la supprimee et la DCA) :
--   1101001 D2611001001  A  guichet, sans nom                  « À saisir »    -- validee par PROC_IMMAT.gestes (bloc « fait » du guichet)
--   1101002 D2611001002  Q  guichet unique J00261100002         « À saisir »    -- validee au bloc INPI
--   1101003 D2611001003  V  dossier 2026 B 01100 (SIREN 111001020) « Immatriculée »  -- refus « déjà validée », SIREN deja porte
--   1101004 D2611001004  O  refusee                             « Refusée »
--   1101005 D2611001005  N  en reclamation                      « Réclamation »
--   1101006 D2611001006  X  supprimee                           pas de ligne (filtre)
--   1101007 D2611001007  A1_C (commercant, pas encore repris) pas de ligne ; refus « immatriculation de commercant (A1_C), pas encore reprise par la V3 »
--   1101014 D2611001014  B1_T (transfert)  une ligne ; validée par le jeu Apres (dossier B1 motif T, ITRCB et TEPMH, facture 26-40, 26-52, 834)
--   1101015 D2611001015  B1_T (transfert)  une ligne ; réclamée puis refusée, facture de décision B1_T (jeu Apres, blocs 2 octies et 2 nonies)
--   1101016 D2611001016  B1_T (transfert)  une ligne ; mise en attente sous le code B1_T (jeu Apres, bloc 2 decies ; lot 29, 09/12/2026)
--   1101008 D2611001008  I  interrompue                         « En cours »
--   1101009 D2611001009  A  guichet (le lot de PROC_IMMAT.gestes) « À saisir »

-- ---------------------------------------------------------------- LES TABLES (types de RIG_DEV)
-- L'inscrit PM (cree par Program.cs, section 0) et son capital (a la forme de PROC_XEX.sql).
-- Les codes que les gestes d'immatriculation et de modification saisissent (rcs.Activite, rcs.Etablissement), dans leur liste.
INSERT INTO ref.CodeNaf (Code) SELECT v.value FROM STRING_SPLIT('1610A 4673A 4690Z 5320Z 6420Z 6820A 6820B 6831Z 7010Z 7022Z 7911Z 8121Z 8130Z', ' ') AS v WHERE NOT EXISTS (SELECT 1 FROM ref.CodeNaf WHERE Code = v.value);
INSERT INTO ref.Greffe (Code) SELECT v.value FROM STRING_SPLIT('1303 1704 2601 2602 5952 6901 7301', ' ') AS v WHERE NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = v.value);
INSERT INTO ref.StatutLocal (Code) SELECT v.value FROM STRING_SPLIT('D E G J P R', ' ') AS v WHERE NOT EXISTS (SELECT 1 FROM ref.StatutLocal WHERE Code = v.value);
-- Les dirigeants (crees par PROC_DBE_INJ.sql).
-- L'inscription, l'evenement, le depot et ses actes (crees par Program.cs, PROC_DAS.sql, PROC_DBE_INJ.sql).
-- Les editions « lot un » (a la forme de tests/ParcoursCompletCheck/Sondes/JeuSonde.cs) et le detail BODACC des dirigeants.
-- LIGNE_EDITION a la forme de Retires/PROC_RELANCEFILE.sql (joue apres, qui la cree si elle manque et y ecrit ses identifiants).
IF OBJECT_ID(N'v2.LIGNE_EDITION') IS NULL
    CREATE TABLE v2.LIGNE_EDITION (LGEDT_ID_LGEDT int NOT NULL PRIMARY KEY, LGEDT_ID_DMND int NULL, LGEDT_ID_INFDS int NULL,
        LGEDT_IMPRIMER bit NOT NULL DEFAULT 0, LGEDT_ETAT_EDT varchar(1) NULL, LGEDT_ETAT varchar(1) NOT NULL DEFAULT '0',
        LGEDT_DATE_EDT datetime NULL, LGEDT_DIFFERE bit NOT NULL DEFAULT 0, LGEDT_DESTINATION_PHYSIQUE varchar(50) NULL);
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_CODE_MODELE_DOC') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_CODE_MODELE_DOC varchar(50) NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_TRANSMISSION') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_TRANSMISSION varchar(20) NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_NUM_ORDRE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_NUM_ORDRE smallint NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_NOMBRE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_NOMBRE smallint NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_ETAT_EDT') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_ETAT_EDT varchar(1) NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_ETAT') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_ETAT varchar(1) NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_ETAT_TRS') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_ETAT_TRS varchar(1) NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_SCEAU') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_SCEAU varchar(30) NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_IMP_BAC') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_IMP_BAC varchar(20) NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_DIFFERE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_DIFFERE bit NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_MONTANT') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_MONTANT money NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_VARIABLE') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_VARIABLE bit NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_ACTIVITE_DECLAREE') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_ACTIVITE_DECLAREE varchar(max) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_DATE_DEBUT_ACTIVITE') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_DATE_DEBUT_ACTIVITE datetime NULL;
IF OBJECT_ID(N'v2.BODACC_RCS_XML_DET') IS NULL
    CREATE TABLE v2.BODACC_RCS_XML_DET (BDCRCXD_ID_BDCRCXD int NOT NULL PRIMARY KEY, BDCRCXD_ID_BDCRCX int NULL, BDCRCXD_TYPE_DETAIL varchar(5) NULL,
        BDCRCXD_ADMINISTRATION varchar(max) NULL, BDCRCXD_NON_INSCRIT bit NULL, BDCRCXD_PM bit NULL);

-- ---------------------------------------------------------------- LES DONNEES
EXEC sp_executesql N'
-- Les compteurs de RIG v2 (NUMEROTATION de RIG_DEV) : gestion B (RGB « 2026B00885 »), chronologique (RC1 « F26/009854 »), casier (RCJN
-- « 2026CJ02690 ») ; RA1, RD1 et DMD sont poses par PROC_DAS.sql (joue avant).
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RGB'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''RGB'', YEAR(@aujourdhui), ''ALC'', 4, ''B'', 5, 1101);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RC1'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut) VALUES (''RC1'', YEAR(@aujourdhui), ''LASC'', 2, ''F'', ''/'', 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RCJN'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''RCJN'', YEAR(@aujourdhui), ''ALC'', 4, ''CJ'', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RA1'' AND Annee = YEAR(@aujourdhui))
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES (''RA1'', YEAR(@aujourdhui), ''AC'', 4, 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RD1'' AND Annee = YEAR(@aujourdhui))
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES (''RD1'', YEAR(@aujourdhui), ''AC'', 4, 6, 1);

-- Les references de RIG_DEV : la forme SAS (capital exige ; SARL est posee par Retires/PROC_MODIF_REPER.sql, joue apres), fonctions PRPM et DG, l''evenement CCREB et son annonce A0020 (CPMI).
IF NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = ''SAS'')
    INSERT INTO ref.FormeJuridique (Code, Libelle) VALUES (''SAS'', ''Société par actions simplifiée'');
UPDATE ref.FormeJuridique SET AVerificationCapital = 1 WHERE Code = ''SAS'';
-- Le code de forme que RIG v2 ecrit pour un dirigeant personne morale (AS 235 et RL 153 des 419 des B1_C de RIG_DEV depuis 2025, plus aucun SAS) ;
-- RL est pose par Retires/PROC_MODIF_REPER.sql, joue avant le jeu Apres.
IF NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = ''AS'')
    INSERT INTO ref.FormeJuridique (Code, Libelle) VALUES (''AS'', ''Sté par actions simplifiée'');
IF NOT EXISTS (SELECT 1 FROM rcs.FonctionDirigeant WHERE Code = ''PRPM'')
    INSERT INTO rcs.FonctionDirigeant (Code, Libelle, EstRepresentantLegal) VALUES (''PRPM'', ''Président'', 1);
IF NOT EXISTS (SELECT 1 FROM rcs.FonctionDirigeant WHERE Code = ''DG'')
    INSERT INTO rcs.FonctionDirigeant (Code, Libelle, EstRepresentantLegal) VALUES (''DG'', ''Directeur général'', 1);
UPDATE rcs.FonctionDirigeant SET LibelleDeveloppe = ''président'' WHERE Code = ''PRPM'';
UPDATE rcs.FonctionDirigeant SET LibelleDeveloppe = ''directeur général'' WHERE Code = ''DG'';
IF NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = ''CCREB'')
    INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie) VALUES (''CCREB'', NULL);
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccMorale = ''A0020'', CategorieBodaccMorale = ''CPMI'' WHERE Code = ''CCREB'';
IF NOT EXISTS (SELECT 1 FROM v2.CODE_TARIF_BODACC WHERE R_CODETARIFB_VALEUR = ''0'')
    INSERT INTO v2.CODE_TARIF_BODACC (R_CODETARIFB_VALEUR, R_CODETARIFB_LIBELLE_ECRAN, R_CODETARIFB_MONTANT) VALUES (''0'', ''Gratuit'', 0);
IF NOT EXISTS (SELECT 1 FROM v2.TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = ''A0020'')
    INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS) VALUES (''A0020'', ''0'');

-- Les articles de la facture d''une B1_C (prix, types et regroupements de RIG_DEV, tarif 2026 ; groupe de TVA 2300191 de PROC_DCA.sql) :
-- 26-RCIPM titre sans composition, 26-42, 26-52 ; correspondances 21 -> 24 -> 26 (periodes 5 et 6 de PROC_DCA.sql).
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES
    (1103101, ''26-RCIPM'', ''Immatriculation d''''une personne morale'', 0, ''TI'', ''20260302'', ''A'', 2300191),
    (1103102, ''26-42'', ''Immatriculation principale par création de société'', 22.14, ''PR'', ''20260302'', ''A'', 2300191),
    (1103103, ''26-52'', ''Dépôt d''''actes ou de pièces pour la publicité des sociétés'', 6.05, ''PR'', ''20260302'', ''A'', 2300191);
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticle, CodeArticleRemplace, DateDebut, Regroupement, IdPeriodeTarif) VALUES
    (1103401, ''21-RCIPM'', ''24-RCIPM'', ''20240501'', ''R-RCIPM'', 5), (1103402, ''24-RCIPM'', ''26-RCIPM'', ''20260302'', ''R-RCIPM'', 6),
    (1103403, ''21-42'', ''24-42'', ''20240501'', ''R-202bis'', 5), (1103404, ''24-42'', ''26-42'', ''20260302'', ''R-202bis'', 6),
    (1103405, ''21-52'', ''24-52'', ''20240501'', ''R-211'', 5), (1103406, ''24-52'', ''26-52'', ''20260302'', ''R-211'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;

-- Le transfert (B1_T, RCSIMPMT1) : sa taxe BODACC et son annonce ITRCB, comme RIG_DEV (demande validee D2608300013, annonce 743814 : type A0024,
-- tarif 4 = 143 EUR ; ITRCB : categorie IPMT, motif T), son immatriculation principale par transfert 26-40 (le 202 de RIG v2, 44,27 HT) et la
-- correspondance 21 -> 24 -> 26 de 202 (periodes 5 et 6, regroupement R-202 comme la creation 202BIS). Le depot d''actes 26-52 est deja pose.
IF NOT EXISTS (SELECT 1 FROM v2.CODE_TARIF_BODACC WHERE R_CODETARIFB_VALEUR = ''4'')
    INSERT INTO v2.CODE_TARIF_BODACC (R_CODETARIFB_VALEUR, R_CODETARIFB_LIBELLE_ECRAN, R_CODETARIFB_MONTANT) VALUES (''4'', ''Création, transfert RCS B/C/D, mutation, vente RCS B payant'', 143);
IF NOT EXISTS (SELECT 1 FROM v2.TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = ''A0024'')
    INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS) VALUES (''A0024'', ''4'');
IF NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = ''ITRCB'')
    INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie) VALUES (''ITRCB'', NULL);
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccMorale = ''A0024'', CategorieBodaccMorale = ''IPMT'' WHERE Code = ''ITRCB'';
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES
    (1103104, ''26-40'', ''Immatriculation principale d''''une personne morale par transfert'', 44.27, ''PR'', ''20260302'', ''A'', 2300191),
    (1103105, ''834'', ''TAXES BODACC (Immatriculation Société)'', 0, ''PR'', ''20260302'', ''A'', 2300191);
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticle, CodeArticleRemplace, DateDebut, Regroupement, IdPeriodeTarif) VALUES
    (1103407, ''21-40'', ''24-40'', ''20240501'', ''R-202'', 5), (1103408, ''24-40'', ''26-40'', ''20260302'', ''R-202'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;

-- Les clients : L11DEPOT (client divers du deposant, adresse 1103501) et L11CPT (client en compte : refuse pour une demande INPI).
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES
    (1103501, ''7'', NULL, ''rue du Déposant'', ''38000'', ''GRENOBLE'', ''FRA''),
    (1103502, ''9'', NULL, ''place du Compte'', ''38000'', ''GRENOBLE'', ''FRA''),
    (1103503, ''5'', ''R'', ''de la Création'', ''38000'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, Statut, ModePaiement, AssujettiTva, ReleveFacture, EstComptePc, EstCompteWeb) VALUES
    (1103601, ''L11DEPOT'', ''41100100'', ''FORMALITES DU BANC'', NULL, ''D'', ''PM'', ''A'', ''CH'', 1, 0, 0, 0),
    (1103602, ''L11CPT'', ''411L11CPT'', ''CABINET EN COMPTE LOT11'', NULL, ''C'', ''PM'', ''A'', ''CH'', 1, 1, 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
SET IDENTITY_INSERT rec.ClientAdresse ON;
INSERT INTO rec.ClientAdresse (Id, IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, TypeAdresse, Pays, IdAdresse) VALUES
    (1103701, 1103601, ''7 rue du Déposant'', NULL, ''38000'', ''GRENOBLE'', 1, ''P'', ''FRA'', 1103501),
    (1103702, 1103602, ''9 place du Compte'', NULL, ''38000'', ''GRENOBLE'', 1, ''P'', ''FRA'', 1103502);
SET IDENTITY_INSERT rec.ClientAdresse OFF;

-- Le dossier deja immatricule (demande 1101003) : son SIREN 111001020 est deja porte (le refus « Siren disponible » de RIG v2).
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES (''PM'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
INSERT INTO ref.FormeJuridique (Code) SELECT v.c FROM (VALUES (''SAS'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1101003, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, FormeJuridique)
VALUES (1101003, 1101003, 1103503, ''111001020'', ''PM'', N''IMMAT11 GAMMA BATIMENT'', ''SAS'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
VALUES (1101003, 1101003, ''B1'', ''2026B01100'', ''111001020'', DATEADD(day, -30, CAST(@aujourdhui AS date)), ''C'', 0,
    DATEADD(day, -30, CAST(@aujourdhui AS date)), ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;

-- fix-ok: cause mesuree : EcrivainImmatriculation.cs:1315-1316 (lu) rendait le meme refus generique (B1_C) pour B1_T et A1_C ; le jeu ne contenait aucune demande B1_T, donc ce refus n etait pas prouve. Demande 1101014 ajoutee ci-dessous.
-- Les demandes B1_C (et une A1_C, une B1_T : refusees par leur nom, pas listees), creees il y a 1 a 9 jours : l''ordre de l''ecran est connu.
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, ValideeLe,
    NumeroLiaison, IdDossier, NumeroIndicatif, EstEnCours) VALUES
    (1101001, ''D2611001001'', NULL, ''A'', ''B1_C'', DATEADD(day, -1, @aujourdhui), NULL, NULL, NULL, NULL, 0),
    (1101002, ''D2611001002'', ''IMMAT11 DELTA VOYAGES J00261100002'', ''Q'', ''B1_C'', DATEADD(day, -2, @aujourdhui), NULL, ''J00261100002'', NULL, NULL, 0),
    (1101003, ''D2611001003'', ''IMMAT11 GAMMA BATIMENT'', ''V'', ''B1_C'', DATEADD(day, -31, @aujourdhui), DATEADD(day, -30, @aujourdhui), NULL, 1101003, ''2026B01100'', 0),
    (1101004, ''D2611001004'', ''IMMAT11 ETA IMMOBILIER J00261100004'', ''O'', ''B1_C'', DATEADD(day, -6, @aujourdhui), DATEADD(day, -5, @aujourdhui), ''J00261100004'', NULL, NULL, 0),
    (1101005, ''D2611001005'', ''IMMAT11 EPSILON CAFE J00261100005'', ''N'', ''B1_C'', DATEADD(day, -7, @aujourdhui), NULL, ''J00261100005'', NULL, NULL, 0),
    (1101006, ''D2611001006'', ''IMMAT11 SUPPRIMEE'', ''X'', ''B1_C'', DATEADD(day, -8, @aujourdhui), NULL, NULL, NULL, NULL, 0),
    (1101007, ''D2611001007'', ''IMMAT11 UN COMMERCANT'', ''A'', ''A1_C'', DATEADD(day, -8, @aujourdhui), NULL, NULL, NULL, NULL, 0),
    (1101008, ''D2611001008'', ''IMMAT11 BETA NEGOCE'', ''I'', ''B1_C'', DATEADD(day, -9, @aujourdhui), NULL, NULL, NULL, NULL, 0),
    (1101009, ''D2611001009'', NULL, ''A'', ''B1_C'', DATEADD(day, -3, @aujourdhui), NULL, NULL, NULL, NULL, 0),
    (1101014, ''D2611001014'', ''IMMAT11 UN TRANSFERT'', ''A'', ''B1_T'', DATEADD(day, -4, @aujourdhui), NULL, NULL, NULL, NULL, 0),
    (1101015, ''D2611001015'', NULL, ''A'', ''B1_T'', DATEADD(day, -4, @aujourdhui), NULL, NULL, NULL, NULL, 0),
    (1101016, ''D2611001016'', ''IMMAT11 TRANSFERT EN ATTENTE'', ''A'', ''B1_T'', DATEADD(day, -3, @aujourdhui), NULL, NULL, NULL, NULL, 0);', N'@aujourdhui datetime', @aujourdhui;

-- ---------------------------------------------------------------- LA RECLAMATION, LA MISE EN ATTENTE ET LE REFUS (lot 11, 2e passage)
-- Les demandes que PROC_IMMAT.gestes reclame, met en attente ou refuse (ReclamationRefusV2 et EcrivainImmatriculation.DeciderAsync) :
--   1101010 D2611001010  Q  guichet unique J00261100010, action d'arrivee 1101010 (2026000910) -- reclamee puis validee (frais RCREJ)
--   1101011 D2611001011  Q  guichet unique J00261100011, action d'arrivee 1101011 (2026000911) -- reclamee puis refusee (RCREJ + RCRET)
--   1101012 D2611001012  A  guichet, sans action                                                -- mise en attente
--   1101013 D2611001013  Q  guichet unique J00261100013, action d'arrivee 1101013 (2026000913) -- validee par lot (son seul numero)
--   (1101009 D2611001009, guichet sans action, est refusee sans reclamation : lettre ARECLARET_24_IMP.)
-- Les tables d'evenements attendus, de motifs et de lettres recommandees sont celles de PROC_DCA.sql (joue avant) ; les colonnes RCS des
-- motifs (EstReclamationRegistre, EstRefusRegistre) et le client d'expedition de la demande sont aux types de RIG_DEV.
EXEC sp_executesql N'
-- Les motifs RCS de RIG_DEV (9LIB et ADECEC ouverts aux reclamations et aux refus) ; L11NOREF, un motif de reclamation que le refus n''admet pas.
INSERT INTO ref.Motif (Code, Libelle, LibelleDeveloppe, EstActif)
SELECT v.c, v.l, v.d, 1 FROM (VALUES (''9LIB'', ''motif à saisie libre'', NULL), (''ADECEC'', ''Extrait d''''acte de décès du conjoint'', ''Extrait d''''acte de décès du conjoint''),
    (''L11NOREF'', ''Pièce à compléter'', ''Une pièce est à compléter.'')) AS v (c, l, d)
WHERE NOT EXISTS (SELECT 1 FROM ref.Motif AS x WHERE x.Code = v.c);
UPDATE ref.Motif SET EstReclamationRegistre = 1, EstRefusRegistre = 1 WHERE Code IN (''9LIB'', ''ADECEC'');
UPDATE ref.Motif SET EstReclamationRegistre = 1, EstRefusRegistre = 0 WHERE Code = ''L11NOREF'';

-- Les articles du refus et de la reclamation (tarif 2026 de RIG_DEV, facture 26-018077 du refus D2607700107) : les titres 26-RCREJ (composition
-- 26-1) et 26-RCRET (composition 26-1, 806 LRAR, 26-9) ; correspondances 21 -> 24 -> 26.
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES
    (1103111, ''26-RCREJ'', ''Réclamation de renseignement ou pièces manquantes (C. com., R 123-97 al 2)'', 0, ''TI'', ''20260302'', ''A'', 2300191),
    (1103112, ''26-RCRET'', ''Décision de refus d''''inscription (R 123-97 al 3) + courrier demande'', 0, ''TI'', ''20260302'', ''A'', 2300191),
    (1103113, ''26-1'', ''Acte de greffe.'', 1.03, ''PR'', ''20260302'', ''A'', 2300191),
    (1103114, ''806'', ''LRAR < 20g'', 6.82, ''PR'', ''20260302'', ''A'', 2300191),
    (1103115, ''26-9'', ''Convocation ou avis.'', 1.03, ''PR'', ''20260302'', ''A'', 2300191);
SET IDENTITY_INSERT fac.Article OFF;
INSERT INTO fac.ArticleComposant (IdArticle, IdArticleCompris, Quantite) VALUES
    (1103111, 1103113, 1), (1103112, 1103113, 1), (1103112, 1103114, 1), (1103112, 1103115, 1);
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticle, CodeArticleRemplace, DateDebut, Regroupement, IdPeriodeTarif) VALUES
    (1103411, ''21-RCREJ'', ''24-RCREJ'', ''20240501'', ''R-RCREJ'', 5), (1103412, ''24-RCREJ'', ''26-RCREJ'', ''20260302'', ''R-RCREJ'', 6),
    (1103413, ''21-RCRET'', ''24-RCRET'', ''20240501'', ''R-RCRET'', 5), (1103414, ''24-RCRET'', ''26-RCRET'', ''20260302'', ''R-RCRET'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
-- La modification des beneficiaires qu''un transfert facture (FactuBE, ULT_ADD_FACTBE.cs:66-104) : le titre 26-BEEMOD, SANS composition comme dans la
-- copie de RIG_DEV (09/12/2026 : ARTICLE_COMPOSITION n''a rien pour 21-, 24- ni 26-BEEMOD), et les correspondances de RIG_DEV de BEEMOD
-- (R-18-BEEMOD) et de 84-2 (R-16-44-1) ; 26-84-2 (28,17 HT), 801 et 822 sont poses par PROC_DASBEN.sql et PROC_ARTICLE.sql.
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES
    (1103121, ''26-BEEMOD'', ''Dépôt modificatif ou complémentaire relatif au bénéficiaire effectif'', 0, ''TI'', ''20260302'', ''A'', 2300191);
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticle, CodeArticleRemplace, DateDebut, Regroupement, IdPeriodeTarif) VALUES
    (1103421, ''21-BEEMOD'', ''24-BEEMOD'', ''20240501'', ''R-18-BEEMOD'', 5), (1103422, ''24-BEEMOD'', ''26-BEEMOD'', ''20260302'', ''R-18-BEEMOD'', 6),
    (1103423, ''21-84-2'', ''24-84-2'', ''20240501'', ''R-16-44-1'', 5), (1103424, ''24-84-2'', ''26-84-2'', ''20260302'', ''R-16-44-1'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
-- La notification au greffe d''origine qu''un transfert facture selon son type (ULT_ADD_NOTIFX.cls : MTS -> 209, le 21-49 de la periode 4) : 26-49
-- (8,07 HT, « Notification des mises a jour... », libelle et prix de la copie de RIG_DEV du 09/12/2026) et la lignee R-209 de RIG_DEV (21-49 -> 24-49 -> 26-49).
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES
    (1103122, ''26-49'', ''Notification des mises à jour des immatriculations principales et secondaires des personnes visées au numéro 4'', 8.07, ''PR'', ''20260302'', ''A'', 2300191);
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticle, CodeArticleRemplace, DateDebut, Regroupement, IdPeriodeTarif) VALUES
    (1103425, ''21-49'', ''24-49'', ''20240501'', ''R-209'', 5), (1103426, ''24-49'', ''26-49'', ''20260302'', ''R-209'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;

-- Les actions d''arrivee des deux demandes de l''INPI (comme l''action 1550492 de la demande 7035482 : B1_C, sans dossier, etat 1).
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, NumeroArrivee, DateArrivee, CodeProcessus, EtatAction) VALUES
    (1101010, ''2026000910'', DATEADD(day, -4, CAST(@aujourdhui AS date)), ''B1_C'', ''1''),
    (1101011, ''2026000911'', DATEADD(day, -5, CAST(@aujourdhui AS date)), ''B1_C'', ''1'');
SET IDENTITY_INSERT rcs.Action OFF;
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, NumeroLiaison,
    IdAction, EstEnCours) VALUES
    (1101010, ''D2611001010'', ''IMMAT11 THETA LOGISTIQUE J00261100010'', ''Q'', ''B1_C'', DATEADD(day, -4, @aujourdhui), ''J00261100010'', 1101010, 0),
    (1101011, ''D2611001011'', ''IMMAT11 IOTA TRANSPORTS J00261100011'', ''Q'', ''B1_C'', DATEADD(day, -5, @aujourdhui), ''J00261100011'', 1101011, 0),
    (1101012, ''D2611001012'', ''IMMAT11 KAPPA RESTAURATION'', ''A'', ''B1_C'', DATEADD(day, -10, @aujourdhui), NULL, NULL, 0);', N'@aujourdhui datetime', @aujourdhui;

-- ---------------------------------------------------------------- LES BENEFICIAIRES EFFECTIFS ET LA SAISIE DE L'INPI (lot 11, 2e reprise)
-- La declaration des beneficiaires effectifs d'une B1_C (BEEFFECTIF, obligatoire) : BENEFICIAIRE_EFFECTIF (cree par PROC_BE.sql, joue avant,
-- complete ici) et ses modalites BEN_EFFEC_MODAL_CTRL, aux types de RIG_DEV (sys.columns, 03/12/2026).
-- Les personnes morales (lot 29 du plan-0b5d53ce, 05/12/2026) : le dirigeant personne morale (DIRIGEANT au siège, DIRIGEANT_PM, REPRESENTANT_PM), la
-- personne morale bénéficiaire (BENEF_DENOMINATION, BENEF_NUM_SIREN, BENEF_SIEGE) et sa détention indirecte (BENMC_CAP_PM_* et DV_PM_*, identité de la
-- société). Aux types de la base de RIG v2 (BaseDeDonnées\RigDatabase\dbo\Tables : DIRIGEANT_PM.sql, REPRESENTANT_PM.sql, BENEFICIAIRE_EFFECTIF.sql,
-- BEN_EFFEC_MODAL_CTRL.sql) ; le DEFAULT des colonnes NOT NULL ajoutées sur une table vide est celui du banc seulement.
-- Comme la base V3 de dev (lue le 09/12/2026 : sys.columns, is_nullable 0, sans defaut) : un dirigeant personne morale dont le representant
-- n'a pas ces deux colonnes est refuse par SQL (erreur 500 NAFF-VTG6 sur la copie de dev) ; la table est vide ici, la colonne s'ajoute sans defaut.
-- Les autres parts des modalites (09/12/2026) : nue-propriete, usufruit, indivision (BEN_EFFEC_MODAL_CTRL.sql:19-37 de RIG v2, FLOAT(53)).
EXEC sp_executesql N'
-- Le titre 26-BEIMM « Dépôt relatif au bénéficiaire effectif lors de l''immatriculation » (TI, composition 26-84-1 de 16,11 HT : tarif 2026
-- de RIG_DEV, facture de 7029838) ; correspondances 21 -> 24 -> 26 (R-16-BEIMM, R-16-40-1).
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES
    (1103116, ''26-BEIMM'', ''Dépôt relatif au bénéficiaire effectif lors de l''''immatriculation'', 0, ''TI'', ''20260302'', ''A'', 2300191),
    (1103117, ''26-84-1'', ''Déclaration relative au bénéficiaire effectif lors de la demande d''''immatriculation'', 16.11, ''PR'', ''20260302'', ''A'', 2300191);
SET IDENTITY_INSERT fac.Article OFF;
INSERT INTO fac.ArticleComposant (IdArticle, IdArticleCompris, Quantite) VALUES (1103116, 1103117, 1);
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticle, CodeArticleRemplace, DateDebut, Regroupement, IdPeriodeTarif) VALUES
    (1103415, ''21-BEIMM'', ''24-BEIMM'', ''20240501'', ''R-16-BEIMM'', 5), (1103416, ''24-BEIMM'', ''26-BEIMM'', ''20260302'', ''R-16-BEIMM'', 6),
    (1103417, ''21-84-1'', ''24-84-1'', ''20240501'', ''R-16-40-1'', 5), (1103418, ''24-84-1'', ''26-84-1'', ''20260302'', ''R-16-40-1'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;

-- Ce que le flux du guichet unique a pose dans la saisie de la demande D2611001002 (IMMAT11 DELTA VOYAGES), a la forme de la demande 7035482
-- de RIG_DEV : etapes 1RBC (arrivee, SIREN), 2RIPM_1 (inscrit PM, capital), ETB_SIEGE et ETB_PCPEC (siege et etablissement), 2RPAC_2
-- (activite), 2RDIR_S1 (dirigeant), 2RACT_S (actes), 1REXEPM (exercice), BEEFFECTIF (deux beneficiaires). Le siege « 1103504@... » est une
-- adresse de rcs.Adresse (lue telle quelle) ; le domicile « 1103990@... » n''y est pas (lu dans ses lignes). L''adresse de la societe de
-- gestion (operation MODCTRLBE) n''est pas celle du beneficiaire.
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES (1103504, ''12'', ''AV'', ''des Voyages'', ''38000'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO rcs.SaisieDemande (IdDemande, Rang, Etape, Occurrence, Operation, Champ, TableVisee, ColonneVisee, Valeur) VALUES
    (1101002, 1, ''1RBC'', 1, ''1RBC'', ''1DT02'', ''ACTION_RCS'', ''DATE_ARRIVEE'', ''01/12/2026''),
    (1101002, 2, ''1RBC'', 1, ''1RBC'', ''G1SIR02'', ''DOSSIER_RCS'', ''SIREN'', ''111001012''),
    (1101002, 3, ''1RBC'', 1, ''1RBC'', ''1CD22'', ''DOSSIER_RCS'', ''TYPE_RCS'', ''B1''),
    (1101002, 4, ''2RIPM_1'', 1, ''2RIPM_1'', ''1AP21'', ''INSCRIT_PM'', ''DENOMINATION_USAGE'', ''IMMAT11 DELTA VOYAGES''),
    (1101002, 5, ''2RIPM_1'', 1, ''2RIPM_1'', ''1CD02'', ''INSCRIT_PM'', ''FORME_JURIDIQUE_UTI'', ''SAS''),
    (1101002, 6, ''2RIPM_1'', 1, ''2RIPM_1'', ''1CC01'', ''INSCRIT_PM'', ''ASSOCIE_UNIQUE'', ''0''),
    (1101002, 7, ''2RIPM_1'', 1, ''2RIPM_1'', ''1DU01'', ''INSCRIT_PM'', ''DUREE'', ''99''),
    (1101002, 8, ''2RIPM_1'', 1, ''2RIPM_1'', ''1MNT'', ''CAPITAL'', ''MONTANT'', ''1000''),
    (1101002, 9, ''2RIPM_1'', 1, ''2RIPM_1'', ''1MN02'', ''CAPITAL'', ''MONNAIE'', ''EUR''),
    (1101002, 10, ''2RIPM_1'', 1, ''2RIPM_1'', ''1CC01_R'', ''CAPITAL'', ''VARIABLE'', ''0''),
    (1101002, 11, ''2RPAC_2'', 1, ''2RPAC_2'', ''1TL01'', ''ACTIVITE'', ''ACTIVITE_DECLAREE'', ''Agence de voyages.''),
    (1101002, 12, ''2RPAC_2'', 1, ''2RPAC_2'', ''1CD02'', ''ACTIVITE'', ''CODE_NAF'', ''7911Z''),
    (1101002, 13, ''ETB_SIEGE'', 1, ''ETB_SIEGE'', ''S6EF01'', ''ADRESSE_BASE'', ''ID_ADRBS'', ''1103504@12 avenue des Voyages'' + CHAR(13) + CHAR(10) + ''38000 GRENOBLE''),
    (1101002, 14, ''ETB_PCPEC'', 1, ''ETB_PCPEC'', ''1DT01'', ''ETABLISSEMENT'', ''DATE_DEBUT'', ''25/11/2026''),
    (1101002, 15, ''ETB_PCPEC'', 1, ''ETB_PCPEC'', ''1AP01'', ''ETABLISSEMENT'', ''ENSEIGNE'', ''DELTA VOYAGES''),
    (1101002, 16, ''ETB_PCPEC'', 1, ''ETB_PCPEC'', ''1AP01'', ''ETABLISSEMENT'', ''NOM_COMMERCIAL'', ''DELTA VOYAGES''),
    (1101002, 17, ''2RDIR_S1'', 1, ''RDPP_1C'', ''1CD02'', ''DIRIGEANT'', ''FONCTION_DIRIGEANT'', ''PRPM''),
    (1101002, 18, ''2RDIR_S1'', 1, ''RDPP_1C'', ''1CC01_R'', ''DIRIGEANT'', ''PERSONNE_PHYSIQUE'', ''1''),
    (1101002, 19, ''2RDIR_S1'', 1, ''RDPP_1C'', ''S6EF01'', ''ADRESSE_BASE'', ''ID_ADRBS'', ''1103990@3 avenue des Voyages'' + CHAR(13) + CHAR(10) + ''38000 GRENOBLE''),
    (1101002, 20, ''2RDIR_S1'', 1, ''RDPP_1C'', ''1CV01'', ''DIRIGEANT_PP'', ''CIVILITE'', ''MME''),
    (1101002, 21, ''2RDIR_S1'', 1, ''RDPP_1C'', ''2APUSAG'', ''DIRIGEANT_PP'', ''PATRONYME'', ''DELTA''),
    (1101002, 22, ''2RDIR_S1'', 1, ''RDPP_1C'', ''1AP13'', ''DIRIGEANT_PP'', ''PRENOMS_ETAT_CIVIL'', ''Claire''),
    (1101002, 23, ''2RDIR_S1'', 1, ''RDPP_1C'', ''1AP11'', ''DIRIGEANT_PP'', ''NOM_USAGE'', ''DELTA''),
    (1101002, 24, ''2RDIR_S1'', 1, ''RDPP_1C'', ''1DTNC'', ''DIRIGEANT_PP'', ''DATE_NAISSANCE'', ''15/06/1990''),
    (1101002, 25, ''2RDIR_S1'', 1, ''RDPP_1C'', ''1LI01'', ''DIRIGEANT_PP'', ''LIEU_NAISSANCE'', ''GRENOBLE''),
    (1101002, 26, ''2RDIR_S1'', 1, ''RDPP_1C'', ''1LI11'', ''DIRIGEANT_PP'', ''DEPARTEMENT_NAISS'', ''38''),
    (1101002, 27, ''2RDIR_S1'', 1, ''RDPP_1C'', ''G1ADR21'', ''DIRIGEANT_PP'', ''PAYS'', ''FRA''),
    (1101002, 28, ''2RDIR_S1'', 1, ''RDPP_1C'', ''1NT01'', ''DIRIGEANT_PP'', ''NATIONALITE'', ''FRA''),
    (1101002, 29, ''BEEFFECTIF'', 1, ''INFIDBEEFF'', ''1DT01'', ''BENEFICIAIRE_EFFECTIF'', ''DATE_EFFET'', ''25/11/2026''),
    (1101002, 30, ''BEEFFECTIF'', 1, ''INFIDBEEFF'', ''1CV01'', ''BENEFICIAIRE_EFFECTIF'', ''CIVILITE'', ''MME''),
    (1101002, 31, ''BEEFFECTIF'', 1, ''INFIDBEEFF'', ''2APUSAG'', ''BENEFICIAIRE_EFFECTIF'', ''PATRONYME'', ''DELTA''),
    (1101002, 32, ''BEEFFECTIF'', 1, ''INFIDBEEFF'', ''1AP13'', ''BENEFICIAIRE_EFFECTIF'', ''PRENOM_ETAT_CIVIL'', ''Claire''),
    (1101002, 33, ''BEEFFECTIF'', 1, ''INFIDBEEFF'', ''1DTNC'', ''BENEFICIAIRE_EFFECTIF'', ''DATE_NAISSANCE'', ''15/06/1990''),
    (1101002, 34, ''BEEFFECTIF'', 1, ''MODCTRLBE'', ''SAISIEMT'', ''BEN_EFFEC_MODAL_CTRL'', ''CAPITAL_PCT_TOTAL'', ''60.0''),
    (1101002, 35, ''BEEFFECTIF'', 1, ''MODCTRLBE'', ''DRTT'', ''BEN_EFFEC_MODAL_CTRL'', ''DROITVOTE_PCT_TOTAL'', ''60.0''),
    (1101002, 36, ''BEEFFECTIF'', 2, ''INFIDBEEFF'', ''1DT01'', ''BENEFICIAIRE_EFFECTIF'', ''DATE_EFFET'', ''25/11/2026''),
    (1101002, 37, ''BEEFFECTIF'', 2, ''INFIDBEEFF'', ''1CV01'', ''BENEFICIAIRE_EFFECTIF'', ''CIVILITE'', ''MR''),
    (1101002, 38, ''BEEFFECTIF'', 2, ''INFIDBEEFF'', ''2APUSAG'', ''BENEFICIAIRE_EFFECTIF'', ''PATRONYME'', ''OMEGA''),
    (1101002, 39, ''BEEFFECTIF'', 2, ''INFIDBEEFF'', ''1AP13'', ''BENEFICIAIRE_EFFECTIF'', ''PRENOM_ETAT_CIVIL'', ''Paul''),
    (1101002, 40, ''BEEFFECTIF'', 2, ''INFIDBEEFF'', ''1DTNC'', ''BENEFICIAIRE_EFFECTIF'', ''DATE_NAISSANCE'', ''12/04/1985''),
    (1101002, 41, ''BEEFFECTIF'', 2, ''INFIDBEEFF'', ''1LI01'', ''BENEFICIAIRE_EFFECTIF'', ''LIEU_NAISSANCE'', ''LYON''),
    (1101002, 42, ''BEEFFECTIF'', 2, ''INFIDBEEFF'', ''1LI11'', ''BENEFICIAIRE_EFFECTIF'', ''DEPARTEMENT_NAISS'', ''69''),
    (1101002, 43, ''BEEFFECTIF'', 2, ''INFIDBEEFF'', ''1NT01'', ''BENEFICIAIRE_EFFECTIF'', ''NATIONALITE'', ''FRA''),
    (1101002, 44, ''BEEFFECTIF'', 2, ''INFIDBEEFF'', ''S6EF01'', ''ADRESSE_BASE'', ''ID_ADRBS'', ''0@8 rue des Associés'' + CHAR(13) + CHAR(10) + ''69001 LYON''),
    (1101002, 45, ''BEEFFECTIF'', 2, ''MODCTRLBE'', ''SAISIEMT'', ''BEN_EFFEC_MODAL_CTRL'', ''CAPITAL_PCT_TOTAL'', ''40.0''),
    (1101002, 46, ''BEEFFECTIF'', 2, ''MODCTRLBE'', ''DRTT'', ''BEN_EFFEC_MODAL_CTRL'', ''DROITVOTE_PCT_TOTAL'', ''40.0''),
    (1101002, 47, ''BEEFFECTIF'', 2, ''MODCTRLBE'', ''S6EF01'', ''ADRESSE_BASE'', ''ID_ADRBS'', ''0@1 rue de la Gestion'' + CHAR(13) + CHAR(10) + ''75001 PARIS''),
    (1101002, 48, ''1REXEPM'', 1, ''1REXEPM'', ''1DT01'', ''EXERCICE'', ''DATE_CLOTURE'', ''31/12/2027''),
    (1101002, 49, ''2RACT_S'', 1, ''2RACT_S'', ''1CD02'', ''ACTE_DEPOSE'', ''ABREGE_PIECE'', ''STC''),
    (1101002, 50, ''2RACT_S'', 1, ''2RACT_S'', ''1DT01'', ''ACTE_DEPOSE'', ''DATE'', ''25/11/2026''),
    (1101002, 51, ''2RACT_S'', 2, ''2RACT_S'', ''1CD02'', ''ACTE_DEPOSE'', ''ABREGE_PIECE'', ''BANQ''),
    (1101002, 52, ''2RACT_S'', 2, ''2RACT_S'', ''1DT01'', ''ACTE_DEPOSE'', ''DATE'', ''20/11/2026'');
-- Lot 51 : l''etape ULT 3MAJKBIS de la validation (ULT_3MAJKBIS.PostValidation : le Kbis XML regenere si la demande n''edite pas de Kbis),
-- sans table ni valeur (la reprise ne la lit pas) ; copiee avec la saisie sur D2611001013 (plus bas), qui edite son Kbis : le jumeau.
INSERT INTO rcs.SaisieDemande (IdDemande, Rang, Etape, Occurrence, Operation, Champ, TableVisee, ColonneVisee, Valeur) VALUES
    (1101002, 101, ''3VALID'', 1, ''3VALID'', ''3MAJKBIS'', NULL, NULL, NULL);';

-- ---------------------------------------------------------------- PAR LOT, LES DEMANDES DE L'INPI ET LA LIGNE DU RAPPORT (lot 11, 3e reprise)
-- Le lien de la demande validee a l'action des beneficiaires (IdActionSecondaire, aux types de RIG_DEV : int NULL ; ULT_7FORMALBE.cs:413).
-- 1101013 D2611001013  Q  guichet unique J00261100013, action d'arrivee 1101013 (2026000913) -- validee sur son SEUL numero et le client,
-- ce qu'une ligne du lot envoie (SaisieParLot.tsx, RepriseParLigne). Sa saisie est celle que le flux INPI a posee pour D2611001002, pour une
-- autre societe (IMMAT11 LAMBDA NAVIGATION, SIREN 111001061, presidee par M. LAMBDA Marc ; siege lu dans ses lignes, pas dans rcs.Adresse).
-- La ligne 1 du rapport general est celle du flux EDI (« Q », RIGEDI/EDIService, comme 7029838 et 7021161 de RIG_DEV) ;
-- la validation ajoute la sienne (ligne 2, « V »). Les tables du rapport sont celles de PROC_DCA_INJ.sql (joue avant).
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, NumeroArrivee, DateArrivee, CodeProcessus, EtatAction) VALUES
    (1101013, ''2026000913'', DATEADD(day, -6, CAST(@aujourdhui AS date)), ''B1_C'', ''1'');
SET IDENTITY_INSERT rcs.Action OFF;
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, NumeroLiaison,
    IdAction, EstEnCours) VALUES
    (1101013, ''D2611001013'', ''IMMAT11 LAMBDA NAVIGATION J00261100013'', ''Q'', ''B1_C'', DATEADD(day, -6, @aujourdhui), ''J00261100013'', 1101013, 0);
INSERT INTO jeu.DemandePassage (IdDemande, IdCompte, DateEffective, Ordre, DebuteLe, FiniLe,
    EtatSortie, Poste)
VALUES (1101013, NULL, DATEADD(day, -6, CAST(@aujourdhui AS date)), 1, DATEADD(day, -6, @aujourdhui), DATEADD(day, -6, @aujourdhui), ''Q'', ''RIGEDI/EDIService'');
INSERT INTO rcs.SaisieDemande (IdDemande, Rang, Etape, Occurrence, Operation, Champ, TableVisee, ColonneVisee, Valeur)
    SELECT 1101013, Rang, Etape, Occurrence, Operation, Champ, TableVisee, ColonneVisee,
        CASE WHEN ColonneVisee = ''SIREN'' THEN ''111001061''
             WHEN ColonneVisee = ''CIVILITE'' AND Valeur = ''MME'' THEN ''MR''
             WHEN Etape = ''ETB_SIEGE'' THEN ''0@5 quai du Port'' + CHAR(13) + CHAR(10) + ''38000 GRENOBLE''
             ELSE REPLACE(REPLACE(REPLACE(Valeur, ''DELTA VOYAGES'', ''LAMBDA NAVIGATION''), ''DELTA'', ''LAMBDA''), ''Claire'', ''Marc'') END
    FROM rcs.SaisieDemande WHERE IdDemande = 1101002;', N'@aujourdhui datetime', @aujourdhui;
-- ================================================================ LA SOCIETE CIVILE (D1, D1_T ; lot 3 du plan-9ec7f16d, 22/12/2026)
-- Les demandes : 9030001 D2690300001 (D1, guichet) et 9030002 D2690300002 (D1_T, guichet unique, sa saisie a la forme de la D1_T 7035614 et des cinq
-- D1_T de RIG_DEV qui la gardent : l'ANCIEN siege d'abord, le nouveau en occurrence 2). Validees dans Apres/PROC_IMMAT.gestes.
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RGD'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''RGD'', YEAR(@aujourdhui), ''ALC'', 4, ''D'', 5, 9031);
-- La forme dit le registre (R_FORMEJURID_FILE_NUM_GESTION de RIG_DEV : SCI « D », SAS « B ») et si l''exercice est du (DCA_OBLIGATOIRE).
INSERT INTO ref.FormeJuridique (Code, Libelle, FileNumeroGestion, AVerificationCapital, DcaObligatoire, SiegeEtranger)
SELECT v.c, v.l, ''D'', 1, v.d, ''0'' FROM (VALUES (''CI_IM'', ''Sté civile immobilière'', ''0''), (''RL_EL'', ''SELARL'', ''1'')) AS v (c, l, d)
WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
UPDATE ref.FormeJuridique SET FileNumeroGestion = ''D'', DcaObligatoire = CASE Code WHEN ''CI_IM'' THEN ''0'' ELSE ''1'' END WHERE Code IN (''CI_IM'', ''RL_EL'');
UPDATE ref.FormeJuridique SET FileNumeroGestion = ''B'', DcaObligatoire = ''1'' WHERE Code IN (''SAS'', ''AS'');
-- Un gerant part au casier, un associe non (AvecCasier : 1 et 0).
INSERT INTO rcs.FonctionDirigeant (Code, Libelle, EstRepresentantLegal)
SELECT v.c, v.l, v.r FROM (VALUES (''GERAN'', ''Gérant'', 1), (''ASSO'', ''Associé'', 0)) AS v (c, l, r)
WHERE NOT EXISTS (SELECT 1 FROM rcs.FonctionDirigeant AS x WHERE x.Code = v.c);
UPDATE rcs.FonctionDirigeant SET AvecCasier = CASE Code WHEN ''ASSO'' THEN 0 ELSE 1 END;
-- Les evenements CCRED (annonce A0020, gratuite) et ITRCD (annonce A0024, tarif 4), comme RIG_DEV.
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie)
SELECT v.c, NULL FROM (VALUES (''CCRED''), (''ITRCD'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre AS x WHERE x.Code = v.c);
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccMorale = ''A0020'', CategorieBodaccMorale = ''CPMI'' WHERE Code = ''CCRED'';
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccMorale = ''A0024'', CategorieBodaccMorale = ''IPMT'' WHERE Code = ''ITRCD'';
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, NumeroArrivee, DateArrivee, CodeProcessus, EtatAction) VALUES
    (9030002, ''2026009302'', DATEADD(day, -12, CAST(@aujourdhui AS date)), ''D1_T'', ''1'');
SET IDENTITY_INSERT rcs.Action OFF;
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, NumeroLiaison, IdAction, EstEnCours) VALUES
    (9030001, ''D2690300001'', ''SCI DU BANC'', ''A'', ''D1'', DATEADD(day, -11, @aujourdhui), NULL, NULL, 0),
    (9030002, ''D2690300002'', ''SCI VENUE D AILLEURS J00269030002'', ''Q'', ''D1_T'', DATEADD(day, -12, @aujourdhui), ''J00269030002'', 9030002, 0);
INSERT INTO rcs.SaisieDemande (IdDemande, Rang, Etape, Occurrence, Operation, Champ, TableVisee, ColonneVisee, Valeur) VALUES
    (9030002, 1, ''1RD'', 1, ''1RD'', ''BANC'', ''ACTION_RCS'', ''DATE_ARRIVEE'', ''20/11/2026''),
    (9030002, 2, ''1RD'', 1, ''1RD'', ''BANC'', ''DOSSIER_RCS'', ''SIREN'', ''903000024''),
    (9030002, 3, ''1RD'', 1, ''1RD'', ''BANC'', ''DOSSIER_RCS'', ''DATE_PREMIERE_IMMATRICULATION'', ''12/12/2012''),
    (9030002, 4, ''1RD'', 1, ''1RD'', ''BANC'', ''EVENEMENT_RCS'', ''DATE_EFFET'', ''01/11/2026''),
    (9030002, 5, ''2RACT_S'', 1, ''2RACT_S'', ''BANC'', ''ACTE_DEPOSE'', ''ABREGE_PIECE'', ''STMJ''),
    (9030002, 6, ''2RACT_S'', 1, ''2RACT_S'', ''BANC'', ''ACTE_DEPOSE'', ''DATE'', ''01/11/2026''),
    (9030002, 7, ''2RACT_S'', 2, ''2RACT_S'', ''BANC'', ''ACTE_DEPOSE'', ''ABREGE_PIECE'', ''LSSA''),
    (9030002, 8, ''2RACT_S'', 2, ''2RACT_S'', ''BANC'', ''ACTE_DEPOSE'', ''DATE'', ''02/11/2026''),
    (9030002, 9, ''2RIPM_1'', 1, ''2RIPM_1'', ''BANC'', ''INSCRIT_PM'', ''DENOMINATION_USAGE'', ''SCI VENUE D AILLEURS''),
    (9030002, 10, ''2RIPM_1'', 1, ''2RIPM_1'', ''BANC'', ''INSCRIT_PM'', ''FORME_JURIDIQUE_UTI'', ''CI_IM''),
    (9030002, 11, ''2RIPM_1'', 1, ''2RIPM_1'', ''BANC'', ''CAPITAL'', ''MONTANT'', ''1500''),
    (9030002, 12, ''2RPAC_1'', 1, ''2RPAC_1'', ''BANC'', ''ACTIVITE'', ''ACTIVITE_DECLAREE'', ''Location de logements.''),
    (9030002, 13, ''2RPAC_1'', 1, ''2RPAC_1'', ''BANC'', ''ACTIVITE'', ''CODE_NAF'', ''6820A''),
    (9030002, 14, ''2RDIR_S1'', 1, ''2RDIR_S1'', ''BANC'', ''DIRIGEANT'', ''FONCTION_DIRIGEANT'', ''GERAN''),
    (9030002, 15, ''2RDIR_S1'', 1, ''2RDIR_S1'', ''BANC'', ''DIRIGEANT_PP'', ''CIVILITE'', ''MME''),
    (9030002, 16, ''2RDIR_S1'', 1, ''2RDIR_S1'', ''BANC'', ''DIRIGEANT_PP'', ''PATRONYME'', ''PASSAGE''),
    (9030002, 17, ''2RDIR_S1'', 1, ''2RDIR_S1'', ''BANC'', ''DIRIGEANT_PP'', ''PRENOMS_ETAT_CIVIL'', ''Irène''),
    (9030002, 18, ''2RDIR_S1'', 1, ''2RDIR_S1'', ''BANC'', ''DIRIGEANT_PP'', ''DATE_NAISSANCE'', ''03/03/1971''),
    (9030002, 19, ''2RDIR_S1'', 1, ''2RDIR_S1'', ''BANC'', ''DIRIGEANT_PP'', ''LIEU_NAISSANCE'', ''VALENCE''),
    (9030002, 20, ''2RDIR_S1'', 1, ''2RDIR_S1'', ''BANC'', ''ADRESSE_BASE'', ''ID_ADRBS'', ''9033999@6 rue du Pont'' + CHAR(13) + CHAR(10) + ''38000 GRENOBLE''),
    (9030002, 21, ''ETB_SIEGE'', 1, ''ETB_SIEGE'', ''BANC'', ''ETABLISSEMENT'', ''TYPE_ADRESSE'', ''ASM''),
    (9030002, 22, ''ETB_SIEGE'', 1, ''ETB_SIEGE'', ''BANC'', ''ETABLISSEMENT'', ''CODE_GREFFE'', ''2602''),
    (9030002, 23, ''ETB_SIEGE'', 1, ''ETB_SIEGE'', ''BANC'', ''ETABLISSEMENT'', ''NIC'', ''00015''),
    (9030002, 24, ''ETB_SIEGE'', 1, ''ETB_SIEGE'', ''BANC'', ''ADRESSE_BASE'', ''ID_ADRBS'', ''9033998@1 place Ancienne'' + CHAR(13) + CHAR(10) + ''26000 VALENCE''),
    (9030002, 25, ''ETB_SIEGE'', 2, ''ETB_SIEGE'', ''BANC'', ''ETABLISSEMENT'', ''TYPE_ADRESSE'', ''SPM''),
    (9030002, 26, ''ETB_SIEGE'', 2, ''ETB_SIEGE'', ''BANC'', ''ETABLISSEMENT'', ''NIC'', ''00023''),
    (9030002, 27, ''ETB_SIEGE'', 2, ''ETB_SIEGE'', ''BANC'', ''ADRESSE_BASE'', ''ID_ADRBS'', ''9033997@6 rue du Pont'' + CHAR(13) + CHAR(10) + ''38000 GRENOBLE''),
    (9030002, 28, ''ETB_PCPEC'', 1, ''ETB_PCPEC'', ''BANC'', ''ETABLISSEMENT'', ''TYPE_ADRESSE'', ''AEPM''),
    (9030002, 29, ''ETB_PCPEC'', 1, ''ETB_PCPEC'', ''BANC'', ''ADRESSE_BASE'', ''ID_ADRBS'', ''9033998@1 place Ancienne'' + CHAR(13) + CHAR(10) + ''26000 VALENCE''),
    (9030002, 30, ''ETB_PCPEC'', 2, ''ETB_PCPEC'', ''BANC'', ''ETABLISSEMENT'', ''TYPE_ADRESSE'', ''EPM''),
    (9030002, 31, ''ETB_PCPEC'', 2, ''ETB_PCPEC'', ''BANC'', ''ETABLISSEMENT'', ''DATE_DEBUT'', ''20/11/2012'');', N'@aujourdhui datetime', @aujourdhui;
-- LE TEXTE DES MENTIONS (rcs.TypeMention : textes par defaut de RIG_DEV, jetons compris), les codes que ces gestes posent et les colonnes des cas du 22/12/2026.
EXEC(N'INSERT INTO rcs.TypeActe (Code, LibelleDeveloppe) SELECT ''STCCONF'', ''Statuts constitutifs (confidentiel)''
WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeActe WHERE Code = ''STCCONF'');
UPDATE rcs.TypeActe SET NatureActe = ''STC'' WHERE Code = ''STCCONF'';');
EXEC(N'INSERT INTO rcs.TypeMention (Code, Nature, TexteParDefaut) SELECT v.c, ''O'', REPLACE(v.t, ''/'', CHAR(13) + CHAR(10)) FROM (VALUES
    (''CSACB'', ''Immatriculation principale sans activité avec dépôt des actes constitutifs d''''une personne morale :/Siège social : [ADR_SIEGE]/à compter du [DATE_EFFET]''),
    (''ICRE'', ''Immatriculation principale d''''une personne physique :/Etablissement principal : [ADR_PRI]/à compter du [DATE_EFFET]''),
    (''AIRM'', ''Activité inscrite sous réserve de sa validation.'')) AS v (c, t)
WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention AS x WHERE x.Code = v.c);
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie) SELECT ''CSACB'', NULL WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = ''CSACB'');
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccMorale = ''A0020'', CategorieBodaccMorale = ''CPMI'' WHERE Code = ''CSACB'';');
EXEC(N'INSERT INTO rcs.TypeRcs (Code) SELECT x.value FROM STRING_SPLIT(N''A1 B1 D1 I1 AC B2'', N'' '') AS x WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeRcs AS c WHERE c.Code = x.value);
INSERT INTO rcs.TypeEvenementRegistre (Code) SELECT x.value FROM STRING_SPLIT(N''OCDOM SUBST ACONJ CSACD TEPMH IAC IEIRL ITRCA'', N'' '') AS x WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre AS c WHERE c.Code = x.value);
INSERT INTO rcs.TypeMention (Code) SELECT x.value FROM STRING_SPLIT(N''OCDOM SUBST CCRED ITRCD ITRCB TEPPM BEF MBE ITRCA IEIRL IAC IRCRE CCREB'', N'' '') AS x WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention AS c WHERE c.Code = x.value);
INSERT INTO rcs.TypeActe (Code) SELECT x.value FROM STRING_SPLIT(N''LSSA ACONJ'', N'' '') AS x WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeActe AS c WHERE c.Code = x.value);
INSERT INTO rcs.NatureActe (Code) SELECT x.value FROM STRING_SPLIT(N''STC ACONJ'', N'' '') AS x WHERE NOT EXISTS (SELECT 1 FROM rcs.NatureActe AS c WHERE c.Code = x.value);
INSERT INTO rcs.FormePiece (Code) SELECT ''ORI'' WHERE NOT EXISTS (SELECT 1 FROM rcs.FormePiece WHERE Code = ''ORI'');
INSERT INTO rcs.CategorieDepot (Code) SELECT x.value FROM STRING_SPLIT(N''D E F'', N'' '') AS x WHERE NOT EXISTS (SELECT 1 FROM rcs.CategorieDepot AS c WHERE c.Code = x.value);');
