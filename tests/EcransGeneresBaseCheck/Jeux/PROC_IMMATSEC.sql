-- « Immatriculation secondaire d'une société » (PROC_IMMATSEC, processus B2 de RIG v2, MODELE_PROCESSUS 967) : les demandes B2 du greffe 9201,
-- et le dossier secondaire qu'une transformation MB2B1 fait principal (lot 34 du plan-0b5d53ce, 10/12/2026). Lues par
-- LecteurImmatriculationSecondaire et LecteurImmatriculation (la MB2B1 est une ligne de PROC_IMMAT), écrites par
-- EcrivainImmatriculation.Secondaire.cs et EcrivainImmatriculation.JouerAsync (PROC_IMMATSEC.gestes et PROC_IMMAT.gestes : les refus ;
-- Apres/PROC_IMMATSEC.gestes et Apres/PROC_IMMAT.gestes : les validations et les décisions). Identifiants 340 xxxx. Joué après PROC_IMMAT.sql,
-- PROC_MB1.sql... (ordre des noms) n'importe pas : tous les jeux sont joués avant les gestes ; ce jeu se sert des articles 26-RCIPM, 26-40,
-- 26-49, 26-52, 26-1 (PROC_IMMAT.sql), 26-RCMPM, 26-44, 833 et du type BODACC B0003 (PROC_MB1.sql), du client L11DEPOT et des motifs 9LIB.
-- Les demandes B2 (une ligne de l'écran chacune, sauf la supprimée) :
--   3401001 D2634001001  A  guichet, sans nom                                « À saisir »     -- validée au guichet (Apres, bloc A)
--   3401002 D2634001002  Q  guichet unique J00263400002, action 3401002       « À saisir »     -- validée en gardant son action d'arrivée (Apres, bloc B)
--   3401003 D2634001003  V  dossier 2026 B 03400 (SIREN 340100015)            « Immatriculée » -- refus « déjà validée » ; SIREN déjà porté
--   3401004 D2634001004  O  refusée                                           « Refusée »      -- refus « elle ne se valide plus »
--   3401005 D2634001005  X  supprimée                                         pas de ligne (filtre ; jumeau 3401001, même guichet)
--   3401006 D2634001006  A  guichet « MAISON VERTE »                          « À saisir »     -- refusée sans réclamation (Apres, bloc C)
-- La transformation (une ligne de PROC_IMMAT, PROC_IMMAT.attendu) :
--   3401011 D2634001011  Q  guichet unique J00263400011, dossier B2 3401010 (SIREN 340100049), action 3401011 -- validée (Apres/PROC_IMMAT.gestes)

-- ---------------------------------------------------------------- LES TABLES (types de RIG_DEV, sys.columns de la copie de dev du 04/12/2026)
-- Les colonnes d'établissement qu'une transformation lit et ferme (le siège hors ressort HRM devient AHRM, l'établissement EC au nouveau siège AEC).
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_NUM_ORDRE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_NUM_ORDRE int NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_TYPE_ADRESSE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_TYPE_ADRESSE varchar(5) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_CATEGORIE_ETBLS_CFE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_CATEGORIE_ETBLS_CFE varchar(5) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_ETAT_ETBLS_CFE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_ETAT_ETBLS_CFE varchar(1) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_CODE_GREFFE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_CODE_GREFFE varchar(4) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_SUPPRIM_DATE_FIN') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_SUPPRIM_DATE_FIN datetime NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_ID_ACTRC') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_ID_ACTRC int NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_ID_ACTRC_FIN') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_ID_ACTRC_FIN int NULL;
-- Le rang des mentions du dossier (MNTOB_NUM_ORDRE) : celles d'une transformation suivent ; la règle de destinataire d'une édition (NOTIF_IG).
IF COL_LENGTH('v2.MENTION_OBSERVATION', 'MNTOB_NUM_ORDRE') IS NULL ALTER TABLE v2.MENTION_OBSERVATION ADD MNTOB_NUM_ORDRE smallint NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_REGLE_DESTINATAIRE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_REGLE_DESTINATAIRE varchar(20) NULL;
-- Le type BODACC d'un évènement pour un dossier B2 : la colonne que RIG v2 lit pour un B2 (ULT_GERBODIMR.cls:505), varchar(5) comme dans RIG_DEV.
IF COL_LENGTH('v2.CODE_EVENEMENT_RCS', 'R_CODEEVENEM_BODACC_PM2') IS NULL ALTER TABLE v2.CODE_EVENEMENT_RCS ADD R_CODEEVENEM_BODACC_PM2 varchar(5) NULL;

-- ---------------------------------------------------------------- LES DONNEES
EXEC sp_executesql N'
-- La mise à jour des renseignements au greffe principal 26-47 (le 207 de RIG v2 ; 25,17 HT, libellé de RIG_DEV, facture 26-019153 de la B2
-- D2608300552) et sa lignée R-207 (21-47 -> 24-47 -> 26-47). Avec 26-40 (44,27) et 26-49 (8,07) : 77,51 HT, 93,01 TTC, comme 26-019153.
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (3403101, ''26-47'', ''Mise à jour des renseignements figurant dans les immatriculations principales aux immatriculations secondaires'', 25.17, ''PR'', ''20260302'', ''A'', ''26-47'', 2300191);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (3403401, ''21-47'', ''24-47'', ''20240501'', ''R-207'', 5), (3403402, ''24-47'', ''26-47'', ''20260302'', ''R-207'', 6);

-- L''évènement SEPR « Immat secondaire devient ppale » : l''annonce B0003 d''une modification (catégorie MODIF), comme la MB2B1 D2604100459 de
-- RIG_DEV (annonce 742195, tarif 3, 116 EUR : la taxe 833 de PROC_MB1.sql).
IF NOT EXISTS (SELECT 1 FROM v2.CODE_EVENEMENT_RCS WHERE R_CODEEVENEM_VALEUR = ''SEPR'')
    INSERT INTO v2.CODE_EVENEMENT_RCS (R_CODEEVENEM_VALEUR, R_CODEEVENEM_AMITEL) VALUES (''SEPR'', NULL);
UPDATE v2.CODE_EVENEMENT_RCS SET R_CODEEVENEM_BODACC_PM1 = ''B0003'', R_CODEEVENEM_BODACC_CATEGORIE_PM = ''MODIF'' WHERE R_CODEEVENEM_VALEUR = ''SEPR'';
-- Le type BODACC B2 des évènements, comme CODE_EVENEMENT_RCS de la copie de RIG_DEV (04/12/2026) : ISCRB et OETSC, ceux qu''une B2 par création
-- écrit, n''en ont pas -- pas d''annonce (ULT_GERBODIMR.cls:529-531) ; IEPCB, l''établissement principal que la V3 ne reprend pas, a B0003 (24 des 43
-- annonces des B2 de RIG_DEV, avec IEPLG).
INSERT INTO v2.CODE_EVENEMENT_RCS (R_CODEEVENEM_VALEUR, R_CODEEVENEM_AMITEL)
    SELECT v.e, NULL FROM (VALUES (''ISCRB''), (''OETSC''), (''IEPCB'')) AS v(e) WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_EVENEMENT_RCS AS c WHERE c.R_CODEEVENEM_VALEUR = v.e);
UPDATE v2.CODE_EVENEMENT_RCS SET R_CODEEVENEM_BODACC_PM2 = CASE R_CODEEVENEM_VALEUR WHEN ''IEPCB'' THEN ''B0003'' END
    WHERE R_CODEEVENEM_VALEUR IN (''ISCRB'', ''OETSC'', ''IEPCB'');

-- Les dossiers : 3401003, la B2 déjà validée (SIREN 340100015 déjà porté) ; 3401010, la B2 que la MB2B1 3401011 transforme -- son siège hors ressort
-- HRM au greffe 7301 (Chambéry), son établissement secondaire EC à Grenoble (là où la société transfère son siège), son inscrit PM (la forme
-- seule, comme l''INSCRIT_PM 136474 de la B2 D2608300552) et la mention de son immatriculation secondaire (rang 1).
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES
    (3403501, ''4'', ''R'', ''du Port'', ''13002'', ''MARSEILLE'', ''FRA''),
    (3403502, NULL, NULL, ''place de l''''Hôtel de Ville'', ''73000'', ''CHAMBERY'', ''FRA''),
    (3403503, ''15'', ''R'', ''Lesdiguières'', ''38000'', ''GRENOBLE'', ''FRA''),
    (3403504, ''3'', ''R'', ''des Martyrs'', ''38340'', ''VOREPPE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES (''PM'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
INSERT INTO ref.FormeJuridique (Code) SELECT v.c FROM (VALUES (''SAS'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (3401003, ''Morale''), (3401010, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, FormeJuridique) VALUES
    (3401003, 3401003, 3403501, ''340100015'', ''PM'', N''TRANSPORTS ALPINS'', ''SAS''),
    (3401010, 3401010, 3403502, ''340100049'', ''PM'', N''BOIS ET SCIERIES'', ''SAS'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ProvisoirementSans, CompteurMaj,
    DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise) VALUES
    (3401003, 3401003, ''B2'', ''2026B03400'', ''340100015'', DATEADD(day, -20, CAST(@aujourdhui AS date)), ''5'', 0, 0,
     DATEADD(day, -20, CAST(@aujourdhui AS date)), ''1'', ''1'', 0, 0, 0, 0, 0, 0, 0),
    (3401010, 3401010, ''B2'', ''2024B03410'', ''340100049'', ''20240315'', ''5'', 0, 0, ''20240315'', ''1'', ''1'', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
-- (INSCRIT_PM et ETABLISSEMENT sont à identité sur la base du banc : leurs identifiants sont posés sous IDENTITY_INSERT.)
IF COLUMNPROPERTY(OBJECT_ID(N''v2.INSCRIT_PM''), ''INSPM_ID_INSPM'', ''IsIdentity'') = 1 SET IDENTITY_INSERT v2.INSCRIT_PM ON;
INSERT INTO v2.INSCRIT_PM (INSPM_ID_INSPM, INSPM_ID_DSRCS, INSPM_FORME_JURIDIQUE_UTI) VALUES (3404001, 3401010, ''SAS'');
IF COLUMNPROPERTY(OBJECT_ID(N''v2.INSCRIT_PM''), ''INSPM_ID_INSPM'', ''IsIdentity'') = 1 SET IDENTITY_INSERT v2.INSCRIT_PM OFF;
IF COLUMNPROPERTY(OBJECT_ID(N''v2.ETABLISSEMENT''), ''ETBLS_ID_ETBLS'', ''IsIdentity'') = 1 SET IDENTITY_INSERT v2.ETABLISSEMENT ON;
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_NUM_ORDRE, ETBLS_TYPE_ADRESSE, ETBLS_CATEGORIE_ETBLS_CFE,
    ETBLS_ETAT_ETBLS_CFE, ETBLS_CODE_GREFFE, ETBLS_SUPPRIME) VALUES
    (3404101, 3403502, 3401010, 1, ''HRM'', ''S'', NULL, ''7301'', 0),
    (3404102, 3403503, 3401010, 1, ''EC'', ''ES'', ''O'', ''9201'', 0),
    (3404103, 3403504, 3401010, 2, ''EC'', ''ES'', ''O'', ''9201'', 0);
IF COLUMNPROPERTY(OBJECT_ID(N''v2.ETABLISSEMENT''), ''ETBLS_ID_ETBLS'', ''IsIdentity'') = 1 SET IDENTITY_INSERT v2.ETABLISSEMENT OFF;
INSERT INTO v2.MENTION_OBSERVATION (MNTOB_ID_DSRCS, MNTOB_CODE_MENTION, MNTOB_DIFFUSABLE, MNTOB_NUM_ORDRE) VALUES (3401010, ''ISCRB'', 0, 1);

-- Les actions d''arrivée des demandes de l''INPI (sans dossier, état 1, comme l''action 1549749 de la B2 D2608300552 avant sa validation).
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, NumeroArrivee, DateArrivee, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
    (3401002, ''2026003402'', DATEADD(day, -2, CAST(@aujourdhui AS date)), ''B2'', ''1'', ''1'', 0),
    (3401011, ''2026003411'', DATEADD(day, -3, CAST(@aujourdhui AS date)), ''MB2B1'', ''1'', ''1'', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;

-- Les demandes, créées il y a 1 à 21 jours : l''ordre des écrans est connu. La MB2B1 est rattachée à son dossier B2 dès l''arrivée (catégorie 1013,
-- CTGR_CREATION_DOSSIER 0 : DMND_ID_DSRCS 178622 de la MB2B1 D2604100459 de RIG_DEV).
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_DATE_VALIDATION,
    DMND_NUM_LIAISON, DMND_ID_DSRCS, DMND_NUM_INDICATIF, DMND_ID_ACTRC, DMND_EN_COURS) VALUES
    (3401001, ''D2634001001'', NULL, ''A'', ''B2'', DATEADD(day, -1, @aujourdhui), NULL, NULL, NULL, NULL, NULL, 0),
    (3401002, ''D2634001002'', ''ATELIERS DU NORD J00263400002'', ''Q'', ''B2'', DATEADD(day, -2, @aujourdhui), NULL, ''J00263400002'', NULL, NULL, 3401002, 0),
    (3401003, ''D2634001003'', ''TRANSPORTS ALPINS'', ''V'', ''B2'', DATEADD(day, -21, @aujourdhui), DATEADD(day, -20, @aujourdhui), NULL, 3401003, ''2026B03400'', NULL, 0),
    (3401004, ''D2634001004'', ''CAFE DU PORT J00263400004'', ''O'', ''B2'', DATEADD(day, -6, @aujourdhui), DATEADD(day, -5, @aujourdhui), ''J00263400004'', NULL, NULL, NULL, 0),
    (3401005, ''D2634001005'', ''IMMATSEC SUPPRIMEE'', ''X'', ''B2'', DATEADD(day, -3, @aujourdhui), NULL, NULL, NULL, NULL, NULL, 0),
    (3401006, ''D2634001006'', ''MAISON VERTE'', ''A'', ''B2'', DATEADD(day, -4, @aujourdhui), NULL, NULL, NULL, NULL, NULL, 0),
    (3401011, ''D2634001011'', ''BOIS ET SCIERIES J00263400011'', ''Q'', ''MB2B1'', DATEADD(day, -3, @aujourdhui), NULL, ''J00263400011'', 3401010, NULL, 3401011, 0);', N'@aujourdhui datetime', @aujourdhui;
