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
IF COL_LENGTH('v2.DEMANDE', 'DMND_NUM_LIAISON') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NUM_LIAISON varchar(30) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_AFFRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_AFFRE int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_ACTRC') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_ACTRC int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_LES_NUMEROS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_LES_NUMEROS varchar(128) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NUM_INDICATIF') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NUM_INDICATIF varchar(14) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_EN_COURS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_EN_COURS bit NULL;
-- L'inscrit PM (cree par Program.cs, section 0) et son capital (a la forme de PROC_XEX.sql).
IF OBJECT_ID(N'v2.ACTIVITE') IS NULL
    CREATE TABLE v2.ACTIVITE (ACTVT_ID_ACTVT int NULL, ACTVT_ID_DSRCS int NULL, ACTVT_ACTIVITE_DECLAREE varchar(max) NULL, ACTVT_CODE_NAF varchar(6) NULL,
        ACTVT_DATE_DEBUT datetime NULL, ACTVT_SUPPRIM_DATE_FIN datetime NULL);
IF COL_LENGTH('v2.ACTIVITE', 'ACTVT_ETAT_INFO') IS NULL ALTER TABLE v2.ACTIVITE ADD ACTVT_ETAT_INFO varchar(1) NULL;
IF COL_LENGTH('v2.ACTIVITE', 'ACTVT_PERMANENTE') IS NULL ALTER TABLE v2.ACTIVITE ADD ACTVT_PERMANENTE bit NULL;
-- Les etablissements, les dirigeants (crees par PROC_DBE_INJ.sql), le casier judiciaire.
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_ID_ACTRC') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_ID_ACTRC int NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_ID_ACTVT') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_ID_ACTVT int NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_NUM_ORDRE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_NUM_ORDRE int NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_NIC') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_NIC varchar(5) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_ENSEIGNE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_ENSEIGNE varchar(255) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_CATEGORIE_ETBLS_CFE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_CATEGORIE_ETBLS_CFE varchar(3) NULL;
IF OBJECT_ID(N'v2.CASIER_JUDICIAIRE') IS NULL
    CREATE TABLE v2.CASIER_JUDICIAIRE (CSRJD_ID_CSRJD int NOT NULL PRIMARY KEY, CSRJD_ID_ACTRC int NULL, CSRJD_NUM_ORDRE smallint NOT NULL,
        CSRJD_SEXE varchar(1) NULL, CSRJD_PATRONYME varchar(100) NULL, CSRJD_PRENOMS_ETAT_CIVIL varchar(100) NULL, CSRJD_NOM_USAGE varchar(100) NULL,
        CSRJD_DATE_NAISSANCE datetime NULL, CSRJD_LIEU_NAISSANCE varchar(100) NULL, CSRJD_PAYS varchar(3) NULL, CSRJD_ETAT_CJN varchar(1) NULL,
        CSRJD_ETAT_INFO varchar(1) NULL, CSRJD_NUM_CHRONO varchar(20) NULL, CSRJD_CODE_MOTIF varchar(5) NULL);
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
-- Ce que l'edition d'un acte numerise lit pour nommer son acte (ActeNumerise.cs) : sans ces deux colonnes, la liste des editions d'une demande tombait en erreur 500.
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_TEXTE_PARAMETRE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_TEXTE_PARAMETRE varchar(max) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ID_LGEDT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ID_LGEDT int NULL;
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
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1103101, ''26-RCIPM'', ''Immatriculation d''''une personne morale'', 0, ''TI'', ''20260302'', ''A'', ''26-RCIPM'', 2300191),
    (1103102, ''26-42'', ''Immatriculation principale par création de société'', 22.14, ''PR'', ''20260302'', ''A'', ''26-42'', 2300191),
    (1103103, ''26-52'', ''Dépôt d''''actes ou de pièces pour la publicité des sociétés'', 6.05, ''PR'', ''20260302'', ''A'', ''26-52'', 2300191);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1103401, ''21-RCIPM'', ''24-RCIPM'', ''20240501'', ''R-RCIPM'', 5), (1103402, ''24-RCIPM'', ''26-RCIPM'', ''20260302'', ''R-RCIPM'', 6),
    (1103403, ''21-42'', ''24-42'', ''20240501'', ''R-202bis'', 5), (1103404, ''24-42'', ''26-42'', ''20260302'', ''R-202bis'', 6),
    (1103405, ''21-52'', ''24-52'', ''20240501'', ''R-211'', 5), (1103406, ''24-52'', ''26-52'', ''20260302'', ''R-211'', 6);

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
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1103104, ''26-40'', ''Immatriculation principale d''''une personne morale par transfert'', 44.27, ''PR'', ''20260302'', ''A'', ''26-40'', 2300191),
    (1103105, ''834'', ''TAXES BODACC (Immatriculation Société)'', 0, ''PR'', ''20260302'', ''A'', ''834'', 2300191);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1103407, ''21-40'', ''24-40'', ''20240501'', ''R-202'', 5), (1103408, ''24-40'', ''26-40'', ''20260302'', ''R-202'', 6);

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
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_DATE_VALIDATION,
    DMND_NUM_LIAISON, DMND_ID_DSRCS, DMND_NUM_INDICATIF, DMND_EN_COURS) VALUES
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
-- motifs (R_CODEMOTIF_RCS_RECL, _RCS_REF) et le client d'expedition de la demande sont aux types de RIG_DEV.
IF COL_LENGTH('v2.CODE_MOTIF', 'R_CODEMOTIF_RCS_RECL') IS NULL ALTER TABLE v2.CODE_MOTIF ADD R_CODEMOTIF_RCS_RECL bit NULL;
IF COL_LENGTH('v2.CODE_MOTIF', 'R_CODEMOTIF_RCS_REF') IS NULL ALTER TABLE v2.CODE_MOTIF ADD R_CODEMOTIF_RCS_REF bit NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_CLIENT_EXPEDITION') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_CLIENT_EXPEDITION int NULL;
EXEC sp_executesql N'
-- Les motifs RCS de RIG_DEV (9LIB et ADECEC ouverts aux reclamations et aux refus) ; L11NOREF, un motif de reclamation que le refus n''admet pas.
INSERT INTO v2.CODE_MOTIF (R_CODEMOTIF_VALEUR, R_CODEMOTIF_LIBELLE_ECRAN, R_CODEMOTIF_DEVELOPPE_EDIT, R_CODEMOTIF_UTILISABLE_SAISIE)
SELECT v.c, v.l, v.d, 1 FROM (VALUES (''9LIB'', ''motif à saisie libre'', NULL), (''ADECEC'', ''Extrait d''''acte de décès du conjoint'', ''Extrait d''''acte de décès du conjoint''),
    (''L11NOREF'', ''Pièce à compléter'', ''Une pièce est à compléter.'')) AS v (c, l, d)
WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_MOTIF AS x WHERE x.R_CODEMOTIF_VALEUR = v.c);
UPDATE v2.CODE_MOTIF SET R_CODEMOTIF_RCS_RECL = 1, R_CODEMOTIF_RCS_REF = 1 WHERE R_CODEMOTIF_VALEUR IN (''9LIB'', ''ADECEC'');
UPDATE v2.CODE_MOTIF SET R_CODEMOTIF_RCS_RECL = 1, R_CODEMOTIF_RCS_REF = 0 WHERE R_CODEMOTIF_VALEUR = ''L11NOREF'';

-- Les articles du refus et de la reclamation (tarif 2026 de RIG_DEV, facture 26-018077 du refus D2607700107) : les titres 26-RCREJ (composition
-- 26-1) et 26-RCRET (composition 26-1, 806 LRAR, 26-9) ; correspondances 21 -> 24 -> 26.
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1103111, ''26-RCREJ'', ''Réclamation de renseignement ou pièces manquantes (C. com., R 123-97 al 2)'', 0, ''TI'', ''20260302'', ''A'', ''26-RCREJ'', 2300191),
    (1103112, ''26-RCRET'', ''Décision de refus d''''inscription (R 123-97 al 3) + courrier demande'', 0, ''TI'', ''20260302'', ''A'', ''26-RCRET'', 2300191),
    (1103113, ''26-1'', ''Acte de greffe.'', 1.03, ''PR'', ''20260302'', ''A'', ''26-1'', 2300191),
    (1103114, ''806'', ''LRAR < 20g'', 6.82, ''PR'', ''20260302'', ''A'', ''806'', 2300191),
    (1103115, ''26-9'', ''Convocation ou avis.'', 1.03, ''PR'', ''20260302'', ''A'', ''26-9'', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES
    (1103111, 1103113, 1), (1103112, 1103113, 1), (1103112, 1103114, 1), (1103112, 1103115, 1);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1103411, ''21-RCREJ'', ''24-RCREJ'', ''20240501'', ''R-RCREJ'', 5), (1103412, ''24-RCREJ'', ''26-RCREJ'', ''20260302'', ''R-RCREJ'', 6),
    (1103413, ''21-RCRET'', ''24-RCRET'', ''20240501'', ''R-RCRET'', 5), (1103414, ''24-RCRET'', ''26-RCRET'', ''20260302'', ''R-RCRET'', 6);
-- La modification des beneficiaires qu''un transfert facture (FactuBE, ULT_ADD_FACTBE.cs:66-104) : le titre 26-BEEMOD, SANS composition comme dans la
-- copie de RIG_DEV (09/12/2026 : ARTICLE_COMPOSITION n''a rien pour 21-, 24- ni 26-BEEMOD), et les correspondances de RIG_DEV de BEEMOD
-- (R-18-BEEMOD) et de 84-2 (R-16-44-1) ; 26-84-2 (28,17 HT), 801 et 822 sont poses par PROC_DASBEN.sql et PROC_ARTICLE.sql.
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1103121, ''26-BEEMOD'', ''Dépôt modificatif ou complémentaire relatif au bénéficiaire effectif'', 0, ''TI'', ''20260302'', ''A'', ''26-BEEMOD'', 2300191);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1103421, ''21-BEEMOD'', ''24-BEEMOD'', ''20240501'', ''R-18-BEEMOD'', 5), (1103422, ''24-BEEMOD'', ''26-BEEMOD'', ''20260302'', ''R-18-BEEMOD'', 6),
    (1103423, ''21-84-2'', ''24-84-2'', ''20240501'', ''R-16-44-1'', 5), (1103424, ''24-84-2'', ''26-84-2'', ''20260302'', ''R-16-44-1'', 6);
-- La notification au greffe d''origine qu''un transfert facture selon son type (ULT_ADD_NOTIFX.cls : MTS -> 209, le 21-49 de la periode 4) : 26-49
-- (8,07 HT, « Notification des mises a jour... », libelle et prix de la copie de RIG_DEV du 09/12/2026) et la lignee R-209 de RIG_DEV (21-49 -> 24-49 -> 26-49).
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1103122, ''26-49'', ''Notification des mises à jour des immatriculations principales et secondaires des personnes visées au numéro 4'', 8.07, ''PR'', ''20260302'', ''A'', ''26-49'', 2300191);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1103425, ''21-49'', ''24-49'', ''20240501'', ''R-209'', 5), (1103426, ''24-49'', ''26-49'', ''20260302'', ''R-209'', 6);

-- Les actions d''arrivee des deux demandes de l''INPI (comme l''action 1550492 de la demande 7035482 : B1_C, sans dossier, etat 1).
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, NumeroArrivee, DateArrivee, CodeProcessus, EtatAction) VALUES
    (1101010, ''2026000910'', DATEADD(day, -4, CAST(@aujourdhui AS date)), ''B1_C'', ''1''),
    (1101011, ''2026000911'', DATEADD(day, -5, CAST(@aujourdhui AS date)), ''B1_C'', ''1'');
SET IDENTITY_INSERT rcs.Action OFF;
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_NUM_LIAISON,
    DMND_ID_ACTRC, DMND_EN_COURS) VALUES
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
-- La saisie du moteur VB6 d'une demande (v2.ETAPE / OPERATION / ULT, colonnes lues par EcrivainImmatriculation.RepriseAsync).
IF OBJECT_ID(N'v2.ETAPE') IS NULL
    CREATE TABLE v2.ETAPE (ETP_ID_ETP int NOT NULL PRIMARY KEY, ETP_CODE varchar(10) NOT NULL, ETP_NUM_ORDRE smallint NOT NULL,
        ETP_NUM_OCCURENCE smallint NOT NULL, ETP_IDDMD int NOT NULL);
IF OBJECT_ID(N'v2.OPERATION') IS NULL
    CREATE TABLE v2.OPERATION (OPRTN_ID_OPRTN int NOT NULL PRIMARY KEY, OPRTN_ID_ETP int NOT NULL, OPRTN_CODE varchar(10) NOT NULL, OPRTN_NUM_ORDRE smallint NOT NULL);
IF OBJECT_ID(N'v2.ULT') IS NULL
    CREATE TABLE v2.ULT (ULT_ID_ULT int NOT NULL PRIMARY KEY, ULT_ID_OPRTN int NOT NULL, ULT_CODE varchar(10) NOT NULL, ULT_NUM_ORDRE smallint NOT NULL,
        ULT_VALEUR varchar(max) NULL, ULT_TABLE varchar(32) NULL, ULT_ATTRIBUT varchar(32) NULL);
EXEC sp_executesql N'
-- Le titre 26-BEIMM « Dépôt relatif au bénéficiaire effectif lors de l''immatriculation » (TI, composition 26-84-1 de 16,11 HT : tarif 2026
-- de RIG_DEV, facture de 7029838) ; correspondances 21 -> 24 -> 26 (R-16-BEIMM, R-16-40-1).
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1103116, ''26-BEIMM'', ''Dépôt relatif au bénéficiaire effectif lors de l''''immatriculation'', 0, ''TI'', ''20260302'', ''A'', ''26-BEIMM'', 2300191),
    (1103117, ''26-84-1'', ''Déclaration relative au bénéficiaire effectif lors de la demande d''''immatriculation'', 16.11, ''PR'', ''20260302'', ''A'', ''26-84-1'', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES (1103116, 1103117, 1);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1103415, ''21-BEIMM'', ''24-BEIMM'', ''20240501'', ''R-16-BEIMM'', 5), (1103416, ''24-BEIMM'', ''26-BEIMM'', ''20260302'', ''R-16-BEIMM'', 6),
    (1103417, ''21-84-1'', ''24-84-1'', ''20240501'', ''R-16-40-1'', 5), (1103418, ''24-84-1'', ''26-84-1'', ''20260302'', ''R-16-40-1'', 6);

-- Ce que le flux du guichet unique a pose dans la saisie de la demande D2611001002 (IMMAT11 DELTA VOYAGES), a la forme de la demande 7035482
-- de RIG_DEV : etapes 1RBC (arrivee, SIREN), 2RIPM_1 (inscrit PM, capital), ETB_SIEGE et ETB_PCPEC (siege et etablissement), 2RPAC_2
-- (activite), 2RDIR_S1 (dirigeant), 2RACT_S (actes), 1REXEPM (exercice), BEEFFECTIF (deux beneficiaires). Le siege « 1103504@... » est une
-- adresse de rcs.Adresse (lue telle quelle) ; le domicile « 1103990@... » n''y est pas (lu dans ses lignes). L''adresse de la societe de
-- gestion (operation MODCTRLBE) n''est pas celle du beneficiaire.
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES (1103504, ''12'', ''AV'', ''des Voyages'', ''38000'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO v2.ETAPE (ETP_ID_ETP, ETP_CODE, ETP_NUM_ORDRE, ETP_NUM_OCCURENCE, ETP_IDDMD) VALUES
    (1105001, ''1RBC'', 2, 1, 1101002), (1105002, ''2RIPM_1'', 5, 1, 1101002), (1105003, ''2RPAC_2'', 6, 1, 1101002), (1105004, ''ETB_SIEGE'', 7, 1, 1101002),
    (1105005, ''ETB_PCPEC'', 8, 1, 1101002), (1105006, ''2RDIR_S1'', 11, 1, 1101002), (1105007, ''BEEFFECTIF'', 12, 1, 1101002),
    (1105008, ''BEEFFECTIF'', 12, 2, 1101002), (1105009, ''1REXEPM'', 15, 1, 1101002), (1105010, ''2RACT_S'', 20, 1, 1101002), (1105011, ''2RACT_S'', 20, 2, 1101002);
INSERT INTO v2.OPERATION (OPRTN_ID_OPRTN, OPRTN_ID_ETP, OPRTN_CODE, OPRTN_NUM_ORDRE) VALUES
    (1106001, 1105001, ''1RBC'', 1), (1106002, 1105002, ''2RIPM_1'', 1), (1106003, 1105003, ''2RPAC_2'', 1), (1106004, 1105004, ''ETB_SIEGE'', 1),
    (1106005, 1105005, ''ETB_PCPEC'', 1), (1106006, 1105006, ''RDPP_1C'', 1), (1106007, 1105007, ''INFIDBEEFF'', 3), (1106008, 1105007, ''MODCTRLBE'', 4),
    (1106009, 1105008, ''INFIDBEEFF'', 3), (1106010, 1105008, ''MODCTRLBE'', 4), (1106011, 1105009, ''1REXEPM'', 1), (1106012, 1105010, ''2RACT_S'', 1),
    (1106013, 1105011, ''2RACT_S'', 1);
INSERT INTO v2.ULT (ULT_ID_ULT, ULT_ID_OPRTN, ULT_CODE, ULT_NUM_ORDRE, ULT_TABLE, ULT_ATTRIBUT, ULT_VALEUR) VALUES
    (1107001, 1106001, ''1DT02'', 1, ''ACTION_RCS'', ''DATE_ARRIVEE'', ''01/12/2026''),
    (1107002, 1106001, ''G1SIR02'', 2, ''DOSSIER_RCS'', ''SIREN'', ''111001012''),
    (1107003, 1106001, ''1CD22'', 3, ''DOSSIER_RCS'', ''TYPE_RCS'', ''B1''),
    (1107004, 1106002, ''1AP21'', 1, ''INSCRIT_PM'', ''DENOMINATION_USAGE'', ''IMMAT11 DELTA VOYAGES''),
    (1107005, 1106002, ''1CD02'', 2, ''INSCRIT_PM'', ''FORME_JURIDIQUE_UTI'', ''SAS''),
    (1107006, 1106002, ''1CC01'', 3, ''INSCRIT_PM'', ''ASSOCIE_UNIQUE'', ''0''),
    (1107007, 1106002, ''1DU01'', 4, ''INSCRIT_PM'', ''DUREE'', ''99''),
    (1107008, 1106002, ''1MNT'', 5, ''CAPITAL'', ''MONTANT'', ''1000''),
    (1107009, 1106002, ''1MN02'', 6, ''CAPITAL'', ''MONNAIE'', ''EUR''),
    (1107010, 1106002, ''1CC01_R'', 7, ''CAPITAL'', ''VARIABLE'', ''0''),
    (1107011, 1106003, ''1TL01'', 1, ''ACTIVITE'', ''ACTIVITE_DECLAREE'', ''Agence de voyages.''),
    (1107012, 1106003, ''1CD02'', 2, ''ACTIVITE'', ''CODE_NAF'', ''7911Z''),
    (1107013, 1106004, ''S6EF01'', 1, ''ADRESSE_BASE'', ''ID_ADRBS'', ''1103504@12 avenue des Voyages'' + CHAR(13) + CHAR(10) + ''38000 GRENOBLE''),
    (1107014, 1106005, ''1DT01'', 1, ''ETABLISSEMENT'', ''DATE_DEBUT'', ''25/11/2026''),
    (1107015, 1106005, ''1AP01'', 2, ''ETABLISSEMENT'', ''ENSEIGNE'', ''DELTA VOYAGES''),
    (1107016, 1106005, ''1AP01'', 3, ''ETABLISSEMENT'', ''NOM_COMMERCIAL'', ''DELTA VOYAGES''),
    (1107017, 1106006, ''1CD02'', 1, ''DIRIGEANT'', ''FONCTION_DIRIGEANT'', ''PRPM''),
    (1107018, 1106006, ''1CC01_R'', 2, ''DIRIGEANT'', ''PERSONNE_PHYSIQUE'', ''1''),
    (1107019, 1106006, ''S6EF01'', 3, ''ADRESSE_BASE'', ''ID_ADRBS'', ''1103990@3 avenue des Voyages'' + CHAR(13) + CHAR(10) + ''38000 GRENOBLE''),
    (1107020, 1106006, ''1CV01'', 4, ''DIRIGEANT_PP'', ''CIVILITE'', ''MME''),
    (1107021, 1106006, ''2APUSAG'', 5, ''DIRIGEANT_PP'', ''PATRONYME'', ''DELTA''),
    (1107022, 1106006, ''1AP13'', 6, ''DIRIGEANT_PP'', ''PRENOMS_ETAT_CIVIL'', ''Claire''),
    (1107023, 1106006, ''1AP11'', 7, ''DIRIGEANT_PP'', ''NOM_USAGE'', ''DELTA''),
    (1107024, 1106006, ''1DTNC'', 8, ''DIRIGEANT_PP'', ''DATE_NAISSANCE'', ''15/06/1990''),
    (1107025, 1106006, ''1LI01'', 9, ''DIRIGEANT_PP'', ''LIEU_NAISSANCE'', ''GRENOBLE''),
    (1107026, 1106006, ''1LI11'', 10, ''DIRIGEANT_PP'', ''DEPARTEMENT_NAISS'', ''38''),
    (1107027, 1106006, ''G1ADR21'', 11, ''DIRIGEANT_PP'', ''PAYS'', ''FRA''),
    (1107028, 1106006, ''1NT01'', 12, ''DIRIGEANT_PP'', ''NATIONALITE'', ''FRA''),
    (1107029, 1106007, ''1DT01'', 1, ''BENEFICIAIRE_EFFECTIF'', ''DATE_EFFET'', ''25/11/2026''),
    (1107030, 1106007, ''1CV01'', 2, ''BENEFICIAIRE_EFFECTIF'', ''CIVILITE'', ''MME''),
    (1107031, 1106007, ''2APUSAG'', 3, ''BENEFICIAIRE_EFFECTIF'', ''PATRONYME'', ''DELTA''),
    (1107032, 1106007, ''1AP13'', 4, ''BENEFICIAIRE_EFFECTIF'', ''PRENOM_ETAT_CIVIL'', ''Claire''),
    (1107033, 1106007, ''1DTNC'', 5, ''BENEFICIAIRE_EFFECTIF'', ''DATE_NAISSANCE'', ''15/06/1990''),
    (1107034, 1106008, ''SAISIEMT'', 1, ''BEN_EFFEC_MODAL_CTRL'', ''CAPITAL_PCT_TOTAL'', ''60.0''),
    (1107035, 1106008, ''DRTT'', 2, ''BEN_EFFEC_MODAL_CTRL'', ''DROITVOTE_PCT_TOTAL'', ''60.0''),
    (1107036, 1106009, ''1DT01'', 1, ''BENEFICIAIRE_EFFECTIF'', ''DATE_EFFET'', ''25/11/2026''),
    (1107037, 1106009, ''1CV01'', 2, ''BENEFICIAIRE_EFFECTIF'', ''CIVILITE'', ''MR''),
    (1107038, 1106009, ''2APUSAG'', 3, ''BENEFICIAIRE_EFFECTIF'', ''PATRONYME'', ''OMEGA''),
    (1107039, 1106009, ''1AP13'', 4, ''BENEFICIAIRE_EFFECTIF'', ''PRENOM_ETAT_CIVIL'', ''Paul''),
    (1107040, 1106009, ''1DTNC'', 5, ''BENEFICIAIRE_EFFECTIF'', ''DATE_NAISSANCE'', ''12/04/1985''),
    (1107041, 1106009, ''1LI01'', 6, ''BENEFICIAIRE_EFFECTIF'', ''LIEU_NAISSANCE'', ''LYON''),
    (1107042, 1106009, ''1LI11'', 7, ''BENEFICIAIRE_EFFECTIF'', ''DEPARTEMENT_NAISS'', ''69''),
    (1107043, 1106009, ''1NT01'', 8, ''BENEFICIAIRE_EFFECTIF'', ''NATIONALITE'', ''FRA''),
    (1107044, 1106009, ''S6EF01'', 9, ''ADRESSE_BASE'', ''ID_ADRBS'', ''0@8 rue des Associés'' + CHAR(13) + CHAR(10) + ''69001 LYON''),
    (1107045, 1106010, ''SAISIEMT'', 1, ''BEN_EFFEC_MODAL_CTRL'', ''CAPITAL_PCT_TOTAL'', ''40.0''),
    (1107046, 1106010, ''DRTT'', 2, ''BEN_EFFEC_MODAL_CTRL'', ''DROITVOTE_PCT_TOTAL'', ''40.0''),
    (1107047, 1106010, ''S6EF01'', 3, ''ADRESSE_BASE'', ''ID_ADRBS'', ''0@1 rue de la Gestion'' + CHAR(13) + CHAR(10) + ''75001 PARIS''),
    (1107048, 1106011, ''1DT01'', 1, ''EXERCICE'', ''DATE_CLOTURE'', ''31/12/2027''),
    (1107049, 1106012, ''1CD02'', 1, ''ACTE_DEPOSE'', ''ABREGE_PIECE'', ''STC''),
    (1107050, 1106012, ''1DT01'', 2, ''ACTE_DEPOSE'', ''DATE'', ''25/11/2026''),
    (1107051, 1106013, ''1CD02'', 1, ''ACTE_DEPOSE'', ''ABREGE_PIECE'', ''BANQ''),
    (1107052, 1106013, ''1DT01'', 2, ''ACTE_DEPOSE'', ''DATE'', ''20/11/2026'');
-- Lot 51 : l''etape ULT 3MAJKBIS de la validation (ULT_3MAJKBIS.PostValidation : le Kbis XML regenere si la demande n''edite pas de Kbis),
-- sans table ni valeur (la reprise ne la lit pas) ; copiee avec la saisie sur D2611001013 (plus bas), qui edite son Kbis : le jumeau.
INSERT INTO v2.ETAPE (ETP_ID_ETP, ETP_CODE, ETP_NUM_ORDRE, ETP_NUM_OCCURENCE, ETP_IDDMD) VALUES (1105012, ''3VALID'', 30, 1, 1101002);
INSERT INTO v2.OPERATION (OPRTN_ID_OPRTN, OPRTN_ID_ETP, OPRTN_CODE, OPRTN_NUM_ORDRE) VALUES (1106014, 1105012, ''3VALID'', 1);
INSERT INTO v2.ULT (ULT_ID_ULT, ULT_ID_OPRTN, ULT_CODE, ULT_NUM_ORDRE, ULT_TABLE, ULT_ATTRIBUT, ULT_VALEUR) VALUES (1107053, 1106014, ''3MAJKBIS'', 1, NULL, NULL, NULL);';

-- ---------------------------------------------------------------- PAR LOT, LES DEMANDES DE L'INPI ET LA LIGNE DU RAPPORT (lot 11, 3e reprise)
-- Le lien de la demande validee a l'action des beneficiaires (DMND_ID_ACTION_2, aux types de RIG_DEV : int NULL ; ULT_7FORMALBE.cs:413).
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_ACTION_2') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_ACTION_2 int NULL;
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
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_NUM_LIAISON,
    DMND_ID_ACTRC, DMND_EN_COURS) VALUES
    (1101013, ''D2611001013'', ''IMMAT11 LAMBDA NAVIGATION J00261100013'', ''Q'', ''B1_C'', DATEADD(day, -6, @aujourdhui), ''J00261100013'', 1101013, 0);
INSERT INTO v2.LIGNE_RAPP_GENE (LRPGN_ID_DMND, LRPGN_ID_UTLST, LRPGN_DATE_EFFECTIVE, LRPGN_NUM_LIGNE, LRPGN_HEURE_DEBUT_SAISIE, LRPGN_HEURE_FIN,
    LRPGN_ETAT_DEMANDE_SORTIE, LRPGN_SERVEUR_APPLI)
VALUES (1101013, 217, DATEADD(day, -6, CAST(@aujourdhui AS date)), 1, DATEADD(day, -6, @aujourdhui), DATEADD(day, -6, @aujourdhui), ''Q'', ''RIGEDI/EDIService'');
INSERT INTO v2.ETAPE (ETP_ID_ETP, ETP_CODE, ETP_NUM_ORDRE, ETP_NUM_OCCURENCE, ETP_IDDMD)
    SELECT ETP_ID_ETP + 100, ETP_CODE, ETP_NUM_ORDRE, ETP_NUM_OCCURENCE, 1101013 FROM v2.ETAPE WHERE ETP_IDDMD = 1101002;
INSERT INTO v2.OPERATION (OPRTN_ID_OPRTN, OPRTN_ID_ETP, OPRTN_CODE, OPRTN_NUM_ORDRE)
    SELECT o.OPRTN_ID_OPRTN + 100, o.OPRTN_ID_ETP + 100, o.OPRTN_CODE, o.OPRTN_NUM_ORDRE FROM v2.OPERATION AS o JOIN v2.ETAPE AS e ON e.ETP_ID_ETP = o.OPRTN_ID_ETP
    WHERE e.ETP_IDDMD = 1101002;
INSERT INTO v2.ULT (ULT_ID_ULT, ULT_ID_OPRTN, ULT_CODE, ULT_NUM_ORDRE, ULT_TABLE, ULT_ATTRIBUT, ULT_VALEUR)
    SELECT u.ULT_ID_ULT + 100, u.ULT_ID_OPRTN + 100, u.ULT_CODE, u.ULT_NUM_ORDRE, u.ULT_TABLE, u.ULT_ATTRIBUT,
        CASE WHEN u.ULT_ATTRIBUT = ''SIREN'' THEN ''111001061''
             WHEN u.ULT_ATTRIBUT = ''CIVILITE'' AND u.ULT_VALEUR = ''MME'' THEN ''MR''
             WHEN u.ULT_ID_ULT = 1107013 THEN ''0@5 quai du Port'' + CHAR(13) + CHAR(10) + ''38000 GRENOBLE''
             ELSE REPLACE(REPLACE(REPLACE(u.ULT_VALEUR, ''DELTA VOYAGES'', ''LAMBDA NAVIGATION''), ''DELTA'', ''LAMBDA''), ''Claire'', ''Marc'') END
    FROM v2.ULT AS u JOIN v2.OPERATION AS o ON o.OPRTN_ID_OPRTN = u.ULT_ID_OPRTN JOIN v2.ETAPE AS e ON e.ETP_ID_ETP = o.OPRTN_ID_ETP
    WHERE e.ETP_IDDMD = 1101002;', N'@aujourdhui datetime', @aujourdhui;
-- ================================================================ LA SOCIETE CIVILE (D1, D1_T ; lot 3 du plan-9ec7f16d, 22/12/2026)
-- Les demandes : 9030001 D2690300001 (D1, guichet) et 9030002 D2690300002 (D1_T, guichet unique, sa saisie a la forme de la D1_T 7035614 et des cinq
-- D1_T de RIG_DEV qui la gardent : l'ANCIEN siege d'abord, le nouveau en occurrence 2). Validees dans Apres/PROC_IMMAT.gestes.
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_DESTINATION_ETBLS_CFE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_DESTINATION_ETBLS_CFE varchar(5) NULL;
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
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_NUM_LIAISON, DMND_ID_ACTRC, DMND_EN_COURS) VALUES
    (9030001, ''D2690300001'', ''SCI DU BANC'', ''A'', ''D1'', DATEADD(day, -11, @aujourdhui), NULL, NULL, 0),
    (9030002, ''D2690300002'', ''SCI VENUE D AILLEURS J00269030002'', ''Q'', ''D1_T'', DATEADD(day, -12, @aujourdhui), ''J00269030002'', 9030002, 0);
INSERT INTO v2.ETAPE (ETP_ID_ETP, ETP_CODE, ETP_NUM_ORDRE, ETP_NUM_OCCURENCE, ETP_IDDMD) VALUES
    (9035001, ''1RD'', 4, 1, 9030002), (9035002, ''2RACT_S'', 6, 1, 9030002), (9035003, ''2RACT_S'', 6, 2, 9030002), (9035004, ''2RIPM_1'', 9, 1, 9030002),
    (9035005, ''2RPAC_1'', 10, 1, 9030002), (9035006, ''2RDIR_S1'', 11, 1, 9030002), (9035007, ''ETB_SIEGE'', 13, 1, 9030002), (9035008, ''ETB_SIEGE'', 13, 2, 9030002),
    (9035009, ''ETB_PCPEC'', 14, 1, 9030002), (9035010, ''ETB_PCPEC'', 14, 2, 9030002);
INSERT INTO v2.OPERATION (OPRTN_ID_OPRTN, OPRTN_ID_ETP, OPRTN_CODE, OPRTN_NUM_ORDRE)
SELECT ETP_ID_ETP + 1000, ETP_ID_ETP, ETP_CODE, 1 FROM v2.ETAPE WHERE ETP_ID_ETP BETWEEN 9035001 AND 9035010;
INSERT INTO v2.ULT (ULT_ID_ULT, ULT_ID_OPRTN, ULT_CODE, ULT_NUM_ORDRE, ULT_TABLE, ULT_ATTRIBUT, ULT_VALEUR)
SELECT 9037000 + v.n, 9036000 + v.e, ''BANC'', v.n, v.t, v.a, v.v FROM (VALUES
    (1, 1, ''ACTION_RCS'', ''DATE_ARRIVEE'', ''20/11/2026''), (2, 1, ''DOSSIER_RCS'', ''SIREN'', ''903000024''), (3, 1, ''DOSSIER_RCS'', ''DATE_PREMIERE_IMMATRICULATION'', ''12/12/2012''),
    (4, 1, ''EVENEMENT_RCS'', ''DATE_EFFET'', ''01/11/2026''), (5, 2, ''ACTE_DEPOSE'', ''ABREGE_PIECE'', ''STMJ''), (6, 2, ''ACTE_DEPOSE'', ''DATE'', ''01/11/2026''),
    (7, 3, ''ACTE_DEPOSE'', ''ABREGE_PIECE'', ''LSSA''), (8, 3, ''ACTE_DEPOSE'', ''DATE'', ''02/11/2026''), (9, 4, ''INSCRIT_PM'', ''DENOMINATION_USAGE'', ''SCI VENUE D AILLEURS''),
    (10, 4, ''INSCRIT_PM'', ''FORME_JURIDIQUE_UTI'', ''CI_IM''), (11, 4, ''CAPITAL'', ''MONTANT'', ''1500''), (12, 5, ''ACTIVITE'', ''ACTIVITE_DECLAREE'', ''Location de logements.''),
    (13, 5, ''ACTIVITE'', ''CODE_NAF'', ''6820A''), (14, 6, ''DIRIGEANT'', ''FONCTION_DIRIGEANT'', ''GERAN''), (15, 6, ''DIRIGEANT_PP'', ''CIVILITE'', ''MME''),
    (16, 6, ''DIRIGEANT_PP'', ''PATRONYME'', ''PASSAGE''), (17, 6, ''DIRIGEANT_PP'', ''PRENOMS_ETAT_CIVIL'', ''Irène''), (18, 6, ''DIRIGEANT_PP'', ''DATE_NAISSANCE'', ''03/03/1971''),
    (19, 6, ''DIRIGEANT_PP'', ''LIEU_NAISSANCE'', ''VALENCE''), (20, 6, ''ADRESSE_BASE'', ''ID_ADRBS'', ''9033999@6 rue du Pont'' + CHAR(13) + CHAR(10) + ''38000 GRENOBLE''),
    (21, 7, ''ETABLISSEMENT'', ''TYPE_ADRESSE'', ''ASM''), (22, 7, ''ETABLISSEMENT'', ''CODE_GREFFE'', ''2602''), (23, 7, ''ETABLISSEMENT'', ''NIC'', ''00015''),
    (24, 7, ''ADRESSE_BASE'', ''ID_ADRBS'', ''9033998@1 place Ancienne'' + CHAR(13) + CHAR(10) + ''26000 VALENCE''),
    (25, 8, ''ETABLISSEMENT'', ''TYPE_ADRESSE'', ''SPM''), (26, 8, ''ETABLISSEMENT'', ''NIC'', ''00023''),
    (27, 8, ''ADRESSE_BASE'', ''ID_ADRBS'', ''9033997@6 rue du Pont'' + CHAR(13) + CHAR(10) + ''38000 GRENOBLE''),
    (28, 9, ''ETABLISSEMENT'', ''TYPE_ADRESSE'', ''AEPM''), (29, 9, ''ADRESSE_BASE'', ''ID_ADRBS'', ''9033998@1 place Ancienne'' + CHAR(13) + CHAR(10) + ''26000 VALENCE''),
    (30, 10, ''ETABLISSEMENT'', ''TYPE_ADRESSE'', ''EPM''), (31, 10, ''ETABLISSEMENT'', ''DATE_DEBUT'', ''20/11/2012'')) AS v (n, e, t, a, v);', N'@aujourdhui datetime', @aujourdhui;
-- LE TEXTE DES MENTIONS (rcs.TypeMention : textes par defaut de RIG_DEV, jetons compris), les codes que ces gestes posent et les colonnes des cas du 22/12/2026.
IF OBJECT_ID(N'v2.ACTIVITE') IS NOT NULL AND COL_LENGTH('v2.ACTIVITE', 'ACTVT_ACTIVITE_AMBULANTE') IS NULL ALTER TABLE v2.ACTIVITE ADD ACTVT_ACTIVITE_AMBULANTE bit NULL;
IF OBJECT_ID(N'v2.ETABLISSEMENT') IS NOT NULL AND COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_DOMICILIATAIRE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_DOMICILIATAIRE varchar(128) NULL;
IF OBJECT_ID(N'v2.ETABLISSEMENT') IS NOT NULL AND COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_SIREN_DOMICI') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_SIREN_DOMICI varchar(9) NULL;
IF OBJECT_ID(N'v2.CASIER_JUDICIAIRE') IS NOT NULL AND COL_LENGTH('v2.CASIER_JUDICIAIRE', 'CSRJD_PRENOMS_PERE') IS NULL ALTER TABLE v2.CASIER_JUDICIAIRE ADD CSRJD_PRENOMS_PERE varchar(50) NULL;
IF OBJECT_ID(N'v2.CASIER_JUDICIAIRE') IS NOT NULL AND COL_LENGTH('v2.CASIER_JUDICIAIRE', 'CSRJD_NOM_MERE') IS NULL ALTER TABLE v2.CASIER_JUDICIAIRE ADD CSRJD_NOM_MERE varchar(50) NULL;
IF OBJECT_ID(N'v2.CASIER_JUDICIAIRE') IS NOT NULL AND COL_LENGTH('v2.CASIER_JUDICIAIRE', 'CSRJD_PRENOMS_MERE') IS NULL ALTER TABLE v2.CASIER_JUDICIAIRE ADD CSRJD_PRENOMS_MERE varchar(50) NULL;
EXEC(N'INSERT INTO rcs.TypeActe (Code, LibelleDeveloppe) SELECT ''STCCONF'', ''Statuts constitutifs (confidentiel)''
WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeActe WHERE Code = ''STCCONF'');');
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
