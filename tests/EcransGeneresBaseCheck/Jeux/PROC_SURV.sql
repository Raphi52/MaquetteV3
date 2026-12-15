-- Jeu de LecteurConsoleSurveillances et EcrivainConsoleSurveillances (« Console des surveillances », PROC_SURV), lot 14 du
-- plan-0b5d53ce (04/12/2026). Parametres 14003xx. Ce qui est retenu ou ecarte, et pourquoi : PROC_SURV.attendu.
-- Les gestions, les trois groupes et les natures SAGREM, S123-125, S123-136 sont poses par PROC_RNSURVDEMAT.sql (joue avant) ; SDBE et
-- son groupe 1 par PROC_DBE_RELANCE.sql, completes ici ; SDCA, SDUREE, S123-124, SPERT et deux natures ecartees sont ajoutees (SPERT :
-- groupe 1 et gestion 1 poses ici comme pour SAGREM, NON lus de RIG_DEV ; ses parametres de recherche, eux, en fin de fichier). Les libelles de
-- SDCA et SDBE restent vides : « Diligences RCS » (PROC_MDIL.attendu) les montre par leur code. Aucun autre ecran ne lit les indicateurs
-- ni les parametres de groupe. Tables aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 04/12/2026).
IF OBJECT_ID(N'v2.NATURE_DILIGENCE_INDICATEURS') IS NULL
    CREATE TABLE v2.NATURE_DILIGENCE_INDICATEURS (NDILIND_ID_NDILIND int NOT NULL PRIMARY KEY, NDILIND_NATURE_DILIGENCE varchar(10) NOT NULL,
        NDILIND_DATEHEURE datetime NOT NULL, NDILIND_NB_DOSSIERS_A_RELANCER int NULL, NDILIND_NB_DOSSIERS_A_ENJOINDRE int NULL,
        NDILIND_NB_DOSSIERS_A_RADIER int NULL, NDILIND_DATE_LAST_RELANCE datetime NULL, NDILIND_DATE_LAST_INJONCTION datetime NULL,
        NDILIND_DATE_LAST_RADIATION datetime NULL);
IF OBJECT_ID(N'v2.NATURE_DILIGENCE_GROUPE_PARAM') IS NULL
    CREATE TABLE v2.NATURE_DILIGENCE_GROUPE_PARAM (NDILGRPP_ID_NDILGRPP int NOT NULL PRIMARY KEY, NDILGRPP_ID_NDILGRP int NOT NULL,
        NDILGRPP_CODE_PARAM varchar(128) NOT NULL, NDILGRPP_VALEUR_PARAM varchar(max) NOT NULL);

EXEC sp_executesql N'
-- SDBE (PROC_DBE_RELANCE.sql) : une surveillance du president, a injonction, utilisable en saisie.
UPDATE v2.NATURE_DILIGENCE SET R_NATUREDILI_ID_NDILGEST = 1, R_NATUREDILI_UTILISABLE_SAISIE = 1 WHERE R_NATUREDILI_VALEUR = ''SDBE'';
-- SDCA (president), SDUREE (juge commis), S123-124 (greffe, sans relance) ; SNONVIS, que son parametre VisibleConsole cache, et
-- SNOSAI, non utilisable en saisie : ecartees -- jumeaux retenus SDCA et SDUREE.
INSERT INTO v2.NATURE_DILIGENCE (R_NATUREDILI_VALEUR, R_NATUREDILI_LIBELLE_ECRAN, R_NATUREDILI_ID_NDILGRP, R_NATUREDILI_ID_NDILGEST,
                                 R_NATUREDILI_UTILISABLE_SAISIE)
SELECT v.n, v.l, v.g, v.ge, v.u FROM (VALUES (''SDCA'', NULL, 1, 1, 1), (''SPERT'', NULL, 1, 1, 1), (''SDUREE'', ''Durée de la société expirée'', 2, 1, 1),
    (''S123-124'', ''Commerçant décédé'', 3, 2, 1), (''SNONVIS'', ''Surveillance cachée du banc 14'', 1, 1, 1),
    (''SNOSAI'', ''Surveillance hors saisie du banc 14'', 2, 1, 0)) AS v (n, l, g, ge, u)
WHERE NOT EXISTS (SELECT 1 FROM v2.NATURE_DILIGENCE AS x WHERE x.R_NATUREDILI_VALEUR = v.n);
UPDATE v2.NATURE_DILIGENCE SET R_NATUREDILI_ID_NDILGRP = 1, R_NATUREDILI_ID_NDILGEST = 1, R_NATUREDILI_UTILISABLE_SAISIE = 1
WHERE R_NATUREDILI_VALEUR = ''SDCA'';
-- Les parametres des natures (NATURE_DILIGENCE_PARAM de RIG_DEV) : S123-124 sans relance, S123-125 sans radiation (comme RIG_DEV),
-- SNONVIS cachee de la console, SDCA visible (le jumeau).
INSERT INTO v2.NATURE_DILIGENCE_PARAM (NADIP_ID_NADIP, NADIP_NATURE_DILIGENCE, NADIP_CODE_PROCESSUS, NADIP_NUM_ORDRE, NADIP_TYPE_PARAM,
                                       NADIP_CODE_PARAM, NADIP_VALEUR_PARAM) VALUES
    (1400301, ''S123-124'', NULL, NULL, ''Metier'', ''SansRelance'', ''1''), (1400302, ''S123-125'', NULL, NULL, ''Metier'', ''SansRadiation'', ''1''),
    (1400303, ''SNONVIS'', ''SURV'', NULL, ''ParamMetier'', ''VisibleConsole'', ''0''), (1400304, ''SDCA'', ''SURV'', NULL, ''ParamMetier'', ''VisibleConsole'', ''1'');
-- Les parametres des groupes (NATURE_DILIGENCE_GROUPE_PARAM de RIG_DEV) : delais de 90 jours ; pas de delai de radiation au greffe.
INSERT INTO v2.NATURE_DILIGENCE_GROUPE_PARAM (NDILGRPP_ID_NDILGRPP, NDILGRPP_ID_NDILGRP, NDILGRPP_CODE_PARAM, NDILGRPP_VALEUR_PARAM) VALUES
    (1400311, 1, ''DelaiDateLastRelance'', ''90''), (1400312, 1, ''DelaiDateLastInjonction'', ''90''), (1400313, 1, ''NbRelancesMaxARechercher'', ''500''),
    (1400314, 2, ''DelaiDateLastRelance'', ''90''), (1400315, 2, ''DelaiDateLastInjonction'', ''90''), (1400316, 3, ''DelaiDateLastRelance'', ''90'');
-- Les indicateurs du calcul de nuit (un par nature ; SAGREM n''en a pas : « < Erreur > »).
INSERT INTO v2.NATURE_DILIGENCE_INDICATEURS (NDILIND_ID_NDILIND, NDILIND_NATURE_DILIGENCE, NDILIND_DATEHEURE, NDILIND_NB_DOSSIERS_A_RELANCER,
    NDILIND_NB_DOSSIERS_A_ENJOINDRE, NDILIND_NB_DOSSIERS_A_RADIER, NDILIND_DATE_LAST_RELANCE, NDILIND_DATE_LAST_INJONCTION, NDILIND_DATE_LAST_RADIATION) VALUES
    (1400321, ''SDBE'', ''20260324 12:35:06'', 169, 5799, NULL, DATEADD(DAY, -100, @aujourdhui), DATEADD(DAY, -10, @aujourdhui), NULL),
    (1400322, ''SDCA'', ''20260324 12:35:35'', 0, 0, NULL, DATEADD(DAY, -5, @aujourdhui), DATEADD(DAY, -5, @aujourdhui), NULL),
    (1400323, ''SDUREE'', ''20260324 12:35:39'', 7, 13, NULL, DATEADD(DAY, -60, @aujourdhui), NULL, NULL),
    (1400324, ''S123-124'', ''20260324 12:35:40'', NULL, NULL, 4, NULL, NULL, NULL),
    (1400325, ''S123-125'', ''20260324 12:35:41'', 3, NULL, 2, DATEADD(DAY, -91, @aujourdhui), NULL, NULL),
    (1400326, ''S123-136'', ''20260324 12:35:42'', 0, NULL, 0, NULL, NULL, NULL),
    (1400327, ''SNONVIS'', ''20260324 12:35:43'', 9, 9, NULL, NULL, NULL, NULL), (1400328, ''SNOSAI'', ''20260324 12:35:44'', 9, 9, NULL, NULL, NULL, NULL);',
    N'@aujourdhui datetime', @aujourdhui;

-- LOT 43 du plan-0b5d53ce (10/12/2026, conv-750) : les relances de SAGREM et SPERT par le moteur PROC_RSURV, sur la recherche generique de
-- RIG v2 (RechercheSurveillancesV2). Leurs parametres de NATURE_DILIGENCE_PARAM sont ceux de RIG_DEV (SQL-DEV\DEV, lus par le chef le
-- 09/12/2026, lot43-rigdev/resultats.txt Q1) ; les requetes SqlSelect, au caractere pres (resultats3.txt Q6, rendues a leurs fins de ligne),
-- avec le jeton {JourDelaiMentionSAGREM} que la V3 remplace comme RIG v2 (25 + DelaiSupplementaire 14 = -39 jours). Les parametres ISURV
-- (injonctions) ne sont pas repris : la console n'enjoint pas ces natures. Les deux parametres d'edition que ces natures nomment
-- (SURV_REGUL_123100, le courrier ; LRNJUGCOM_1_LIST_IMP, la liste) n'ont PAS ete lus dans RIG_DEV : leurs libelles sont ceux du banc, leurs
-- types de generation ceux des parametres de meme role de PROC_DBE_RELANCE.sql (FUSION_RIG, FUSION_ASPOSE).
INSERT INTO v2.NATURE_DILIGENCE_PARAM (NADIP_ID_NADIP, NADIP_NATURE_DILIGENCE, NADIP_CODE_PROCESSUS, NADIP_NUM_ORDRE, NADIP_TYPE_PARAM,
                                       NADIP_CODE_PARAM, NADIP_VALEUR_PARAM) VALUES
    (1430301, 'SAGREM', NULL, NULL, 'CritereRecherche', 'AfficherDelaiSupp', '1'),
    (1430302, 'SAGREM', 'RSURV', 1, 'Maquette', 'CodeParamEdition', 'SURV_REGUL_123100'),
    (1430303, 'SAGREM', 'RSURV', NULL, 'Maquette', 'CodeParamEditionListAspose', 'LRNJUGCOM_1_LIST_IMP'),
    (1430304, 'SAGREM', 'RSURV', 1, 'Metier', 'DelaiRelance', 'Mois=1'),
    (1430305, 'SAGREM', 'RSURV', NULL, 'CritereRecherche', 'DelaiSupplementaire', '14'),
    (1430306, 'SAGREM', 'RSURV', NULL, 'Maquette', 'EditionListAspose', '1'),
    (1430307, 'SAGREM', 'RSURV', 1, 'Maquette', 'FileImpression', 'AMIRCSRBE'),
    (1430308, 'SAGREM', 'RSURV', NULL, 'Sql', 'Select', 'DSSRC_ID_DSRCS'),
    (1430309, 'SAGREM', 'RSURV', 1, 'Sql', 'SqlSelect', N'SELECT DISTINCT DOSSIER_RCS.*, INSCRIT_PM.*, INSCRIT_PP.*     FROM DOSSIER_RCS with (nolock)      LEFT JOIN INSCRIT_PM ON INSCRIT_PM.INSPM_ID_DSRCS = DOSSIER_RCS.DSSRC_ID_DSRCS     LEFT JOIN INSCRIT_PP ON DOSSIER_RCS.DSSRC_ID_DSRCS = INSCRIT_PP.INSPP_ID_DSRCS      LEFT JOIN MENTION_OBSERVATION ON dbo.DOSSIER_RCS.DSSRC_ID_DSRCS = MENTION_OBSERVATION.MNTOB_ID_DSRCS      WHERE (DSSRC_DATE_RADIATION IS NULL)     AND ((MENTION_OBSERVATION.MNTOB_CODE_MENTION = ''AAAAC'') OR (MENTION_OBSERVATION.MNTOB_CODE_MENTION = ''ASCS''))      AND (MENTION_OBSERVATION.MNTOB_DIFFUSABLE = 1)      AND (   (MENTION_OBSERVATION.MNTOB_DATE_MENTION < DATEADD(D, {JourDelaiMentionSAGREM}, CONVERT(date, GETDATE())))     OR    (MENTION_OBSERVATION.MNTOB_DATE_MENTION IS NULL)   )'),
    (1430310, 'SAGREM', 'RSURV', NULL, 'CritereRecherche', 'TypeDossier', 'A,B,C,D'),
    (1430311, 'SPERT', 'RSURV', NULL, 'CritereRecherche', 'AfficherOpeEntreprise', '1'),
    (1430312, 'SPERT', 'RSURV', 1, 'Maquette', 'CodeParamEdition', 'SURV_REGUL_123100'),
    (1430313, 'SPERT', 'RSURV', NULL, 'Maquette', 'CodeParamEditionListAspose', 'LRNJUGCOM_1_LIST_IMP'),
    (1430314, 'SPERT', 'RSURV', 1, 'Metier', 'DelaiRelance', 'Mois=1'),
    (1430315, 'SPERT', 'RSURV', NULL, 'Maquette', 'EditionListAspose', '1'),
    (1430316, 'SPERT', 'RSURV', 1, 'Maquette', 'FileImpression', 'AMIRCSRBE'),
    (1430317, 'SPERT', 'RSURV', NULL, 'Sql', 'Select', 'DSSRC_ID_DSRCS, idExer1, idExer2'),
    (1430318, 'SPERT', 'RSURV', 1, 'Sql', 'SqlSelect', N'SELECT DOSSIER_RCS.*, INSCRIT_PM.*, e1.EXRCC_ID_EXRCC as idExer1, e2.EXRCC_ID_EXRCC as idExer2   from DOSSIER_RCS  inner join INSCRIT_PM on INSPM_ID_DSRCS = DSSRC_ID_DSRCS  INNER JOIN FORME_JURIDIQUE_UTI F1 WITH (NOLOCK) ON INSPM_FORME_JURIDIQUE_UTI = F1.R_FORMEJURID_VALEUR  inner JOIN EXERCICE e1 ON e1.EXRCC_ID_EXRCC =                      (SELECT top(1) EXRCC_ID_EXRCC                   from EXERCICE                  where EXRCC_ID_DSRCS = DSSRC_ID_DSRCS             and EXRCC_DEPOSE = 1                  order by EXRCC_DATE_CLOTURE desc)  INNER join CHIFFRES_SEUILS c1 on e1.EXRCC_ID_CHPSL = c1.CHPSL_ID_CHPSL    inner JOIN EXERCICE e2 ON e2.EXRCC_ID_EXRCC =                      (SELECT top(1) EXRCC_ID_EXRCC                   from EXERCICE                  where EXRCC_ID_DSRCS = DSSRC_ID_DSRCS and EXRCC_ID_EXRCC <> e1.EXRCC_ID_EXRCC                  and EXRCC_DEPOSE = 1                  order by EXRCC_DATE_CLOTURE desc)  INNER join CHIFFRES_SEUILS c2 on e2.EXRCC_ID_CHPSL = c2.CHPSL_ID_CHPSL  WHERE
-- forme juridique imposant le DCA
--   - DCA_OBLIGATOIRE : 0 - jamais, 1 - toujours, 2 - facultatif(=> on relance si l''exercice existe), 3 - selon dirigeants (SNC => on teste les diri)
--   - s''il existe au moins un dirigeant ASNC ou ASSO PP on ne relance pas.
--   - s''il existe au moins un dirigeant ASNC ou ASSO PM qui a une forme juridique qui ne doit pas être relancé (0) ou pas sûr (2, 3) alors on ne relance pas.
--   - si un dirigeant ASNC ou ASSO PM a une forme juridique non remplie, on considèrera que sa forme juridique fait partie de celle pouvant-être relancée.
(F1.R_FORMEJURID_DCA_OBLIGATOIRE in (''1'', ''2'') or (F1.R_FORMEJURID_DCA_OBLIGATOIRE = ''3''      and not exists (select* from DIRIGEANT WITH (NOLOCK) LEFT OUTER JOIN DIRIGEANT_PP WITH(NOLOCK) ON DRGNT_ID_DRGNT = DRGPP_ID_DRGNT      LEFT OUTER JOIN DIRIGEANT_PM WITH(NOLOCK) ON DRGNT_ID_DRGNT = DRGPM_ID_DRGNT LEFT OUTER JOIN FORME_JURIDIQUE_UTI FDPM WITH(NOLOCK) ON DRGPM_FORME_JURIDIQUE_UTI = FDPM.R_FORMEJURID_VALEUR      where DRGNT_ID_DSRCS = DSSRC_ID_DSRCS and DRGNT_SUPPRIME = 0 and DRGNT_FONCTION_DIRIGEANT in (''ASNC'', ''ASSO'')          and(DRGPP_ID_DRGPP is not null or (DRGPM_FORME_JURIDIQUE_UTI is not null and FDPM.R_FORMEJURID_DCA_OBLIGATOIRE<> ''1'')))))  AND DSSRC_DATE_RADIATION IS NULL  and DSSRC_DATE_CESSATION is null   AND INSPM_DATE_DISSOLUTION is null  AND c1.CHPSL_CAPITAL_SOCIAL > (c1.CHPSL_TOTAL_CAPITAUX_PROPRES * 2)  AND c2.CHPSL_CAPITAL_SOCIAL > (c2.CHPSL_TOTAL_CAPITAUX_PROPRES * 2)  AND DSSRC_ID_DSRCS not in                  (SELECT MNTOB_ID_DSRCS FROM MENTION_OBSERVATION       WHERE MENTION_OBSERVATION.MNTOB_CODE_MENTION = ''DISSO''                             AND MENTION_OBSERVATION.MNTOB_DIFFUSABLE = 1)  AND DSSRC_ID_DSRCS not in                  (SELECT mnObsPERT.MNTOB_ID_DSRCS       FROM MENTION_OBSERVATION mnObsPERT       left join MENTION_OBSERVATION mnObsRCAP on mnObsPERT.MNTOB_ID_DSRCS = mnObsRCAP.MNTOB_ID_DSRCS and mnObsRCAP.MNTOB_CODE_MENTION = ''RCAP''      WHERE mnObsPERT.MNTOB_CODE_MENTION = ''PERT''                and 0 =       case        when mnObsRCAP.MNTOB_ID_MNOBS is not null and  mnObsPERT.MNTOB_DATE_MENTION < mnObsRCAP.MNTOB_DATE_MENTION then 1       else 0       end                  AND mnObsPERT.MNTOB_DIFFUSABLE = 1)  AND DSSRC_ID_DSRCS not in                  (SELECT MNTOB_ID_DSRCS FROM MENTION_OBSERVATION WHERE                   ((MENTION_OBSERVATION.MNTOB_CODE_MENTION = ''JPSAUV'') OR (MENTION_OBSERVATION.MNTOB_CODE_MENTION = ''JPCT''))                     AND (MENTION_OBSERVATION.MNTOB_DIFFUSABLE = 1)                             AND ((MENTION_OBSERVATION.MNTOB_DATE_MENTION < DATEADD(YEAR, -10, CONVERT(date, GETDATE()))) OR (MENTION_OBSERVATION.MNTOB_DATE_MENTION IS NULL)))'),
    (1430319, 'SPERT', 'RSURV', NULL, 'CritereRecherche', 'TypeDossier', 'B,C,D'),
    -- La relance 1 de S123-125 part en recommande dans RIG_DEV (resultats.txt Q1 : S123-125|RSURV|Metier|TypeRelance|1|A) : refusee par la console.
    (1430320, 'S123-125', 'RSURV', 1, 'Metier', 'TypeRelance', 'A');
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_RECTO_VERSO, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_CODE_CFECP, PRMED_TYPE_GENERATION)
VALUES ('SURV_REGUL_123100', N'Courrier de régularisation du banc 43', 1, 0, NULL, 'FUSION_RIG');
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_CODE_MAQUETTE, PRMED_TYPE_GENERATION)
VALUES ('LRNJUGCOM_1_LIST_IMP', N'Liste des dossiers relancés du banc 43', N'Liste dossiers relance juge commis', 'LOT2_LST_DOSS_BANC43', 'FUSION_ASPOSE');
-- Les chiffres seuils des exercices (SPERT) : leur table et la colonne EXRCC_ID_CHPSL, aux types de RIG_DEV, comme PROC_VCHIFFRES.sql, joue
-- APRES ce jeu (ses IF les sautent ensuite).
-- fix-ok: mesure au banc du 10/12/2026 (lot 43) -- « Invalid column name 'EXRCC_ID_CHPSL' » : la colonne n'existait pas encore a ce jeu.
IF OBJECT_ID(N'v2.CHIFFRES_SEUILS') IS NULL
    CREATE TABLE v2.CHIFFRES_SEUILS (CHPSL_ID_CHPSL int NOT NULL PRIMARY KEY, CHPSL_DATE_PROFIL datetime NOT NULL, CHPSL_DUREE varchar(2) NOT NULL,
        CHPSL_MONNAIE varchar(3) NOT NULL, CHPSL_ACTIF money NULL, CHPSL_CHIFFRE_AFFAIRE money NULL, CHPSL_RESULTAT money NULL,
        CHPSL_N_SALARIES int NULL, CHPSL_TOTAL_CAPITAUX_PROPRES money NULL, CHPSL_CAPITAL_SOCIAL money NULL);
IF COL_LENGTH('v2.EXERCICE', 'EXRCC_ID_CHPSL') IS NULL ALTER TABLE v2.EXERCICE ADD EXRCC_ID_CHPSL int NULL;
-- Les formes juridiques de SPERT : la requete retient DCA_OBLIGATOIRE 1 ou 2 (et 3 sans associe) ; SCI43 (0) est le jumeau ecarte.
IF NOT EXISTS (SELECT 1 FROM v2.FORME_JURIDIQUE_UTI WHERE R_FORMEJURID_VALEUR = 'SAS43')
    INSERT INTO v2.FORME_JURIDIQUE_UTI (R_FORMEJURID_VALEUR, R_FORMEJURID_DCA_OBLIGATOIRE) VALUES ('SAS43', '1');
IF NOT EXISTS (SELECT 1 FROM v2.FORME_JURIDIQUE_UTI WHERE R_FORMEJURID_VALEUR = 'SCI43')
    INSERT INTO v2.FORME_JURIDIQUE_UTI (R_FORMEJURID_VALEUR, R_FORMEJURID_DCA_OBLIGATOIRE) VALUES ('SCI43', '0');
-- Les dossiers (rec.Entreprise et rec.DossierRcs : meme identifiant). Chaque dossier ecarte est le jumeau d'un dossier retenu sur UNE clause.
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire)
SELECT v.Id, '5143' + RIGHT(CAST(v.Id AS varchar(7)), 5), '', v.Nom, 'C', 0 FROM (VALUES
    (1430401, N'AGREMENT UN SARL'), (1430402, N'AGREMENT DEUX SAS'), (1430403, N'AGREMENT TROIS SARL'), (1430404, N'AGREMENT QUATRE SAS'),
    (1430405, N'AGREMENT CINQ SARL'), (1430406, N'CAPITAUX UN SAS'), (1430407, N'CAPITAUX DEUX SAS'), (1430408, N'CAPITAUX TROIS SCI'),
    (1430409, N'CAPITAUX QUATRE SAS')) AS v (Id, Nom);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', '2001B' + RIGHT(CAST(v.Id AS varchar(7)), 5), '5143' + RIGHT(CAST(v.Id AS varchar(7)), 5), '20010101', 'C', 0, 0,
       '20010101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0
FROM (VALUES (1430401), (1430402), (1430403), (1430404), (1430405), (1430406), (1430407), (1430408), (1430409)) AS v (Id);
SET IDENTITY_INSERT rec.DossierRcs OFF;
EXEC sp_executesql N'
-- SAGREM : une mention AAAAC ou ASCS diffusable de plus de 39 jours, ou sans date. Retenus : 1430401 (ASCS, J-60), 1430402 (AAAAC sans date).
-- Ecartes : 1430403 (ASCS a J-20, dans le delai), 1430404 (exclu de la surveillance, DILIGENCE_RCS_EXCLUE), 1430405 (mention non diffusable).
INSERT INTO v2.MENTION_OBSERVATION (MNTOB_ID_DSRCS, MNTOB_CODE_MENTION, MNTOB_DIFFUSABLE, MNTOB_DATE_MENTION) VALUES
    (1430401, ''ASCS'', 1, DATEADD(DAY, -60, @aujourdhui)), (1430402, ''AAAAC'', 1, NULL), (1430403, ''ASCS'', 1, DATEADD(DAY, -20, @aujourdhui)),
    (1430404, ''ASCS'', 1, DATEADD(DAY, -60, @aujourdhui)), (1430405, ''ASCS'', 0, DATEADD(DAY, -60, @aujourdhui));
INSERT INTO v2.DILIGENCE_RCS_EXCLUE (DLGEX_ID_DLGEX, DLGEX_ID_DSRCS, DLGEX_NATURE_DILIGENCE) VALUES (1430421, 1430404, ''SAGREM'');
-- SPERT : une personne morale dont les deux derniers exercices deposes ont des capitaux propres sous la moitie du capital. Retenu : 1430406.
-- Ecartes : 1430407 (avant-dernier exercice a 60 000 pour 100 000 de capital), 1430408 (forme juridique sans depot des comptes), 1430409
-- (dissoute : AfficherOpeEntreprise pose « dossier.INSPM_DATE_DISSOLUTION is null »). Exercices clos les 30/06 : le banc compte a part les
-- exercices du 31/12/2023 deposes (Program.cs, PROC_DCA par lot, Deposes2023).
-- fix-ok: mesure au banc du 10/12/2026 (lot 43) -- clos au 31/12/2023, ces exercices faisaient compter 6 depots au lieu de 2 a PROC_DCA par lot.
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_FORME_JURIDIQUE_UTI, INSPM_DATE_DISSOLUTION)
SELECT v.Id, CASE WHEN v.Id = 1430408 THEN ''SCI43'' ELSE ''SAS43'' END, CASE WHEN v.Id = 1430409 THEN DATEADD(MONTH, -2, @aujourdhui) END
FROM (VALUES (1430406), (1430407), (1430408), (1430409)) AS v (Id);
INSERT INTO v2.CHIFFRES_SEUILS (CHPSL_ID_CHPSL, CHPSL_DATE_PROFIL, CHPSL_DUREE, CHPSL_MONNAIE, CHPSL_CAPITAL_SOCIAL, CHPSL_TOTAL_CAPITAUX_PROPRES)
SELECT v.c, v.d, ''12'', ''EUR'', 100000, v.p FROM (VALUES
    (1430461, ''20250630'', 20000), (1430462, ''20240630'', 30000), (1430463, ''20250630'', 20000), (1430464, ''20240630'', 60000),
    (1430465, ''20250630'', 20000), (1430466, ''20240630'', 30000), (1430467, ''20250630'', 20000), (1430468, ''20240630'', 30000)) AS v (c, d, p);
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_ID_DSRCS, EXRCC_DATE_CLOTURE, EXRCC_DEPOSE, EXRCC_ID_CHPSL) VALUES
    (1430441, 1430406, ''20250630'', 1, 1430461), (1430442, 1430406, ''20240630'', 1, 1430462), (1430443, 1430407, ''20250630'', 1, 1430463),
    (1430444, 1430407, ''20240630'', 1, 1430464), (1430445, 1430408, ''20250630'', 1, 1430465), (1430446, 1430408, ''20240630'', 1, 1430466),
    (1430447, 1430409, ''20250630'', 1, 1430467), (1430448, 1430409, ''20240630'', 1, 1430468);',
    N'@aujourdhui datetime', @aujourdhui;
