-- Jeu de LecteurDepotsBeneficiaires et EcrivainDepotsBeneficiaires (« Dépôts bénéficiaires », PROC_DASBEN), lot 5 du plan
-- « RIG v3 100 % fonctionnel » (plan-676a4b19). Identifiants 1 510 2xx. Ce qui est retenu ou ecarte : PROC_DASBEN.attendu.
-- Les tables sont celles de PROC_DAS.sql (joue juste avant, ordre des noms) ; ce jeu ajoute ses lignes et ses references.
-- Le dossier de ce jeu A DEJA un BEN depose : seul BENM lui est propose (OPE_ACTES.cs:33-45) ; le non-inscrit GAMMA n'en a
-- pas : les codes « 1099 » (:52-55).

EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RA1'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES (''RA1'', 2026, ''AC'', 4, 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RDB'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''RDB'', 2026, ''ALC'', 4, ''B'', 6, 1);
INSERT INTO v2.CODE_EVENEMENT_RCS (R_CODEEVENEM_VALEUR, R_CODEEVENEM_AMITEL)
SELECT v.c, ''1099'' FROM (VALUES (''BEN''), (''BENH''), (''BENM'')) AS v(c) WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_EVENEMENT_RCS WHERE R_CODEEVENEM_VALEUR = v.c);
IF NOT EXISTS (SELECT 1 FROM v2.ABREGE_PIECE WHERE R_ABREGEPIEC_VALEUR = ''BEN'')
    INSERT INTO v2.ABREGE_PIECE (R_ABREGEPIEC_VALEUR, R_ABREGEPIEC_DEVELOPPE_EDIT) VALUES (''BEN'', ''Document relatif au bénéficiaire effectif'');';

SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1510201, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (1510201, 1510201, '515102010', NULL, N'DASBEN ALPHA SARL');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise) VALUES
    (1510201, 1510201, 'B1', '2010B15201', '515102010', '20100101', 'C', 0, 0, '20100101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, NumeroArrivee, DateArrivee, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
    (1510231, 1510201, 1510241, '2019000231', '20190601', 'DASBEN', '2', '2', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;

-- Les saisies : une validee sur le dossier (son depot BEN est l'historique du dossier) ; une interrompue sur le non-inscrit
-- GAMMA ; ecartee : une supprimee (X).
EXEC sp_executesql N'
INSERT INTO v2.NON_INSCRIT (NINSC_ID_NINSC, NINSC_NUM_NON_INSCRIT, NINSC_TYPE_RCS, NINSC_PM, NINSC_DENOMINATION, NINSC_CIVILITE) VALUES
    (1510212, ''NI15212'', ''B1'', 1, ''DASBEN NI GAMMA SAS'', '''');
INSERT INTO v2.DEPOT_RCS (DPTRC_ID_DPTRC, DPTRC_NUM_DEPOT, DPTRC_DATE, DPTRC_CATEGORIE_DEPOT) VALUES (1510241, ''2019B000001'', ''20190601'', ''N'');
INSERT INTO v2.EVENEMENT_RCS (EVNRC_ID_EVNRC, EVNRC_ID_ACTRC, EVNRC_NUM_ORDRE, EVNRC_CODE_EVENEMENT_RCS, EVNRC_OBJET_DEPOT) VALUES (1510251, 1510231, 1, ''BEN'', 1);
INSERT INTO v2.ACTE_DEPOSE (ACTDP_ID_ACDPS, ACTDP_ID_DPTRC, ACTDP_ABREGE_PIECE, ACTDP_NUM_ORDRE, ACTDP_DATE) VALUES (1510261, 1510241, ''BEN'', 1, ''20190530'');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_NOM, DMND_NUM_INDICATIF,
    DMND_ID_DSRCS, DMND_ID_AUTRE, DMND_ID_ACTRC) VALUES
    (1510221, ''D1515100221'', ''V'', ''DASBEN'', 0, ''DASBEN ALPHA SARL'', ''2010B15201'', 1510201, NULL, 1510231),
    (1510222, ''D1515100222'', ''I'', ''DASBEN'', 0, ''DASBEN NI GAMMA SAS'', ''NI15212'', NULL, 1510212, NULL),
    (1510223, ''D1515100223'', ''X'', ''DASBEN'', 0, ''DASBEN SUPPRIMEE'', ''2010B15201'', 1510201, NULL, NULL);';

-- ============================================================ LA FACTURE, LES EDITIONS ET LA REPRISE DEMATERIALISEE (lot 7 du plan-0b5d53ce)
-- Les articles du DASBEN (PROC_DASBEN._GetArticlesDepotsEtRelances, :1263-1311), aux codes, types, prix, groupes de TVA, compositions et
-- correspondances de RIG_DEV (SQL-DEV\DEV, lus le 03/12/2026) : la procedure demande 18-BENIMM / 18-BENMOD, 822 et 902 ; la chaine de
-- correspondances (Article.GetArticleCorrespondanceV2) les mene, pour une arrivee de 2026 (periode 6 de PROC_DCA.sql), a 26-BENIMM (titre :
-- 26-84-1 16,11) et 26-BENMOD (titre : 26-84-2 28,17) ; 822 n'a pas de correspondance (principal a 0, compose de la taxe IN38 5,90) ;
-- 902 -> 16-902 -> 18-902 -> 21-902 -> 24-902 -> 26-902 (1,52). Groupe de TVA 2300191 (PROC_ARTICLE.sql, 20 %), comme le groupe 7 de
-- RIG_DEV ; IN38 sans groupe, comme I035 de PROC_DCA.sql. Ces articles entrent dans les grilles Articles et Tarifs (PROC_ARTICLE.attendu,
-- PROC_TARIFS.attendu) et le 822 dans l'article par defaut des Bornes (PROC_BORNE.gestes). ARTICLE_CORRESP a la definition de
-- PROC_TARIFS.sql et PROC_DCA.sql (joues apres, qui ne la creent que s'ils la trouvent absente).
IF OBJECT_ID(N'v2.ARTICLE_CORRESP') IS NULL
    CREATE TABLE v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO int NOT NULL PRIMARY KEY, ARTCO_CODE_ARTICLE_BASE varchar(18) NULL,
        ARTCO_CODE_ARTICLE_CORRESP varchar(18) NULL, ARTCO_DATE_DEBUT date NOT NULL, ARTCO_REGROUPEMENT varchar(512) NULL);
IF COL_LENGTH('v2.ARTICLE_CORRESP', 'ARTCO_ID_ARCOP') IS NULL ALTER TABLE v2.ARTICLE_CORRESP ADD ARTCO_ID_ARCOP int NULL;
EXEC sp_executesql N'
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1510301, ''26-BENIMM'', ''Dépôt relatif au bénéficiaire effectif lors de l''''immatriculation'', 0, ''TI'', ''20250101'', ''A'', ''26-BENIMM'', 2300191),
    (1510302, ''26-84-1'', ''Déclaration relative au bénéficiaire effectif mentionné au deuxième alinéa de l''''article L. 561-46 du code monétaire et financier , lors de la demande d''''immatriculation à un registre de publicité légale ou au plus tard dans les quinze jours à compter de la délivrance du récépissé de dépôt de dossier de création d''''entreprise'', 16.11, ''PR'', ''20250101'', ''A'', ''26-84-1'', 2300191),
    (1510303, ''26-BENMOD'', ''Dépôt modificatif ou complémentaire relatif au bénéficiaire effectif'', 0, ''TI'', ''20250101'', ''A'', ''26-BENMOD'', 2300191),
    (1510304, ''26-84-2'', ''Déclaration modificative ou complémentaire à la déclaration relative au bénéficiaire effectif mentionnée au deuxième alinéa de l''''article L. 561-46 du code monétaire et financier'', 28.17, ''PR'', ''20250101'', ''A'', ''26-84-2'', 2300191),
    (1510305, ''822'', ''TAXES INPI (Dépôt Modifications)'', 0, ''PR'', ''20070203'', ''A'', ''822'', 2300191),
    (1510306, ''IN38'', ''INPI INSCRIPTION MODIFICATIVE'', 5.90, ''IN'', ''20030123'', ''A'', ''IN38'', NULL),
    (1510307, ''26-902'', ''Remise par voie électronique sécurisée - Art. R 743-140 alinéa 3'', 1.52, ''PR'', ''20250101'', ''A'', ''26-902'', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES
    (1510301, 1510302, 1), (1510303, 1510304, 1), (1510305, 1510306, 1);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1510401, ''18-BENIMM'', ''21-BENIMM'', ''20200501'', ''R-16-BENIMM'', 4), (1510402, ''21-BENIMM'', ''24-BENIMM'', ''20240501'', ''R-16-BENIMM'', 5),
    (1510403, ''24-BENIMM'', ''26-BENIMM'', ''20260302'', ''R-16-BENIMM'', 6),
    (1510404, ''18-BENMOD'', ''21-BENMOD'', ''20200501'', ''R-16-BENMOD'', 4), (1510405, ''21-BENMOD'', ''24-BENMOD'', ''20240501'', ''R-16-BENMOD'', 5),
    (1510406, ''24-BENMOD'', ''26-BENMOD'', ''20260302'', ''R-16-BENMOD'', 6),
    (1510407, ''902'', ''16-902'', ''20160501'', ''R-902'', 2), (1510408, ''16-902'', ''18-902'', ''20180228'', ''R-902'', 3),
    (1510409, ''18-902'', ''21-902'', ''20200501'', ''R-902'', 4), (1510410, ''21-902'', ''24-902'', ''20240501'', ''R-902'', 5),
    (1510411, ''24-902'', ''26-902'', ''20260302'', ''R-902'', 6);';
-- Reglages de RIG_DEV : DASBEN_EDITION 1, DASBEN_IMP_BNUM 1. Parametres d'edition du DASBEN (_DoGenererLesEditions, :1478-1520) ; le KBis
-- LOT1_KBISXML_1_PDF est pose par PROC_GCONV.sql (joue apres).
EXEC sp_executesql N'
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT c, ''Banc EcransGeneresBase lot 7 (plan-0b5d53ce)'', v FROM (VALUES (''DASBEN_EDITION'', ''1''), (''DASBEN_IMP_BNUM'', ''1'')) AS r (c, v)
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.c);';
IF OBJECT_ID(N'v2.PARAMETRE_EDITION') IS NULL
    CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(100) NOT NULL);
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_LIBELLE_DOCUMENT') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_LIBELLE_DOCUMENT varchar(255) NULL;
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_TYPE_GENERATION') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_TYPE_GENERATION varchar(32) NULL;
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_CODE_MAQUETTE') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_CODE_MAQUETTE varchar(64) NULL;
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_IMPRESSION') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_IMPRESSION bit NOT NULL DEFAULT (1);
EXEC sp_executesql N'
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_TYPE_GENERATION, PRMED_CODE_MAQUETTE, PRMED_IMPRESSION)
SELECT v.c, v.l, v.d, ''RIG_LOT_UN'', v.m, v.i
FROM (VALUES
    (''LOT1_EFORMA2_1_IMP'', ''Lettre d''''envoi'', ''Lettre d''''envoi'', ''EFORMA2_1_IMP'', 1),
    (''LOT2_FACTURE_DCA'', ''Facture pour impression en mode LOT2 du DCA'', ''Facture'', ''FACT_3_IMP'', 1),
    (''LOT1_CDAS_3_IMP'', ''certificat de bénéficiaire effectif pour impression en mode LOT2'', ''Certificat'', ''CDAS_3_IMP'', 1),
    (''LOT1_CDASNI_1_IMP'', ''certificat de bénéficiaire effectif pour impression en mode LOT2'', ''Certificat'', ''CDASNI_1_IMP'', 1),
    (''LOT1_CDAS_2_IMP'', ''Bordereau de numérisation'', ''Bordereau de numérisation'', ''CDAS_2_IMP'', 0),
    -- Lot 49 : les lettres du refus et de la reclamation du DBE (PROC_DASBEN.cs:1457, :1478), aux valeurs de RIG_DEV (copie du 04/12/2026).
    (''LOT1_ARECLARET_20_IMP'', ''Lettre de retour direct RBE'', ''Lettre de retour direct RBE'', ''ARECLARET_20_IMP'', 1),
    (''LOT1_ARECLAREJ_8_IMP'', ''Lettre de réclamation RBE'', ''Lettre de réclamation RBE'', ''ARECLAREJ_8_IMP'', 0)) AS v (c, l, d, m, i)
WHERE NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION AS x WHERE x.PRMED_CODE = v.c);';

-- La reprise dematerialisee : la demande DASBEN qualifiee D1515100224 que le flux ACIS a posee sur le non-inscrit GAMMA, avec son
-- DEMAT_DAS non traite (types de RIG_DEV ; PROC_GINPI.sql et PROC_INPIPAY.sql, joues apres, creent la table a leur forme si elle manque).
IF OBJECT_ID(N'v2.DEMAT_DAS') IS NULL
    CREATE TABLE v2.DEMAT_DAS (DMTDAS_ID_DMTDAS int NOT NULL PRIMARY KEY, DMTDAS_ID_DMND int NULL, DMTDAS_NUMERO_NATIONAL_INPI varchar(50) NULL);
IF COL_LENGTH('v2.DEMAT_DAS', 'DMTDAS_DATE_CREATION') IS NULL ALTER TABLE v2.DEMAT_DAS ADD DMTDAS_DATE_CREATION datetime NULL;
IF COL_LENGTH('v2.DEMAT_DAS', 'DMTDAS_ETAT_TRAITEMENT') IS NULL ALTER TABLE v2.DEMAT_DAS ADD DMTDAS_ETAT_TRAITEMENT varchar(2) NULL;
IF COL_LENGTH('v2.DEMAT_DAS', 'DMTDAS_CODE_EMETTEUR') IS NULL ALTER TABLE v2.DEMAT_DAS ADD DMTDAS_CODE_EMETTEUR varchar(20) NULL;
EXEC sp_executesql N'
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_NOM, DMND_NUM_INDICATIF,
    DMND_ID_DSRCS, DMND_ID_AUTRE, DMND_ID_ACTRC) VALUES
    (1510224, ''D1515100224'', ''Q'', ''DASBEN'', 0, ''DASBEN NI GAMMA SAS'', ''NI15212'', NULL, 1510212, NULL);
INSERT INTO v2.DEMAT_DAS (DMTDAS_ID_DMTDAS, DMTDAS_ID_DMND, DMTDAS_DATE_CREATION, DMTDAS_ETAT_TRAITEMENT, DMTDAS_CODE_EMETTEUR)
VALUES (1510271, 1510224, CAST(@aujourdhui AS date), ''1'', ''G7501'');', N'@aujourdhui datetime', @aujourdhui;
-- ============================================================ LES FRAIS D'UN REFUS ET D'UNE RECLAMATION DU DBE (lot 47 du plan-0b5d53ce, 11/12/2026)
-- FacturationV2.ArticlesDasbenAsync (PROC_DASBEN.cs:856-915) : les reglages de RIG_DEV (lus le 11/12/2026 sur la copie de dev et la copie
-- locale de RIG_DEV) DASBEN_TARIFS_REFUS 18-DASBENRET et DASBEN_TARIFS_RECLAM 18-DASBENREC, dont le banc n'a pas les articles (le refus au
-- champ de Jeux/Apres/PROC_DASBEN.gestes bloc 1 ; le bloc 2 nomme un titre du banc). Un refus DBE non facture en lettre simple sur ZETA
-- (2601006, PROC_DCA.sql, joue apres : aucun .sql ne depend de cet ordre), de la demande supprimee 1510223 : ses articles sont ceux du
-- reglage (ArticlesDASBEN, ReclamationRefusAFacturer.cs:209-237), pas ceux du DCA -- Jeux/Apres/PROC_DASBEN.gestes bloc 3.
EXEC sp_executesql N'
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT c, ''Banc EcransGeneresBase lot 47 (plan-0b5d53ce)'', v FROM (VALUES (''DASBEN_TARIFS_REFUS'', ''18-DASBENRET''), (''DASBEN_TARIFS_RECLAM'', ''18-DASBENREC''),
    -- Lot 49 : le refus et la reclamation du DBE (EcrivainDepotsBeneficiaires.RefuserOuReclamerAsync), aux valeurs de RIG_DEV (copie du 04/12/2026).
    (''DASBEN_GENERE_FACTURE_REFUS'', ''0''), (''DASBEN_REFUS_LRAR'', ''0''), (''DASBEN_RECLAM_LRAR'', ''0'')) AS r (c, v)
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.c);';
SET IDENTITY_INSERT v2.RECLAMATION_REFUS_A_FACTURER ON;
INSERT INTO v2.RECLAMATION_REFUS_A_FACTURER (RRAFA_ID_RRAFA, RRAFA_DATE_CREATION, RRAFA_ID_DSRCS, RRAFA_ID_DMND, RRAFA_ID_EXRCC, RRAFA_CODE_PROSS,
    RRAFA_CODE_ETAT, RRAFA_NUMERO_FACTURE, RRAFA_ID_NINSC, RRAFA_MODE_ENVOI) VALUES
    (1510291, '20261110', 2601006, 1510223, NULL, 'DASBEN', 'O', NULL, NULL, 'LS');
SET IDENTITY_INSERT v2.RECLAMATION_REFUS_A_FACTURER OFF;
