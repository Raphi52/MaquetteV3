-- Jeu de LecteurRetourNotificationDemat et EcrivainRetourNotificationDemat (« Retour de notification démat », PROC_RNSURVDEMAT), lot
-- 14 du plan-0b5d53ce (04/12/2026). Identifiants 14004xx, plis 2C14000000xx. Ce qui est retenu ou ecarte, et pourquoi :
-- PROC_RNSURVDEMAT.attendu. Les diligences de ce jeu entrent aussi dans « Diligences RCS » (PROC_MDIL.attendu les cite) ; les instances
-- n'ont pas de code affaire (aucun ecran des instances ne les liste) ; les plis sont des lettres electroniques (CIPREMIUM_LRAR, que
-- « Retours LRAR » ne lit pas).
-- Les surveillances : gestion (NATURE_DILIGENCE_GESTION), groupes et natures completes ici, avant PROC_SURV.sql (joue apres) qui y pose
-- ses indicateurs. Et la colonne DMND_ID_AUTRE de v2.DEMANDE, que lit « Correction du casier judiciaire » (PROC_CJRECT.sql, joue avant
-- que v2.DEMANDE n'existe). Tables et colonnes aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 04/12/2026).
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_AUTRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_AUTRE int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_TEXTE_PARAMETRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_TEXTE_PARAMETRE varchar(max) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_ACTRC') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_ACTRC int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_DSRCS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_DSRCS int NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ID_DMND') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ID_DMND int NULL;
IF COL_LENGTH('v2.LRAR_INFOS', 'LRARI_MODE_TRAITEMENT') IS NULL ALTER TABLE v2.LRAR_INFOS ADD LRARI_MODE_TRAITEMENT varchar(40) NULL;
IF COL_LENGTH('v2.LRAR_INFOS', 'LRARI_ID_ENVELOPPE') IS NULL ALTER TABLE v2.LRAR_INFOS ADD LRARI_ID_ENVELOPPE int NULL;
IF COL_LENGTH('v2.LRAR_INFOS', 'LRARI_DATE_VALIDATION_RIG') IS NULL ALTER TABLE v2.LRAR_INFOS ADD LRARI_DATE_VALIDATION_RIG datetime NULL;
IF COL_LENGTH('v2.LRAR_INFOS', 'LRARI_SLN_CITATION') IS NULL ALTER TABLE v2.LRAR_INFOS ADD LRARI_SLN_CITATION bit NOT NULL CONSTRAINT DF_LRAR_INFOS_SLN_CITATION_BANC DEFAULT 0;
IF COL_LENGTH('v2.LRAR_INFOS', 'LRARI_UTIL_MODIF') IS NULL ALTER TABLE v2.LRAR_INFOS ADD LRARI_UTIL_MODIF varchar(max) NULL;
IF OBJECT_ID(N'v2.LRAR_DEMAT') IS NULL
    CREATE TABLE v2.LRAR_DEMAT (LRDMT_ID_LRDMT int NOT NULL PRIMARY KEY, LRDMT_CODE_STATUT varchar(40) NULL, LRDMT_NUM_LRAR varchar(13) NULL);
IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_TEXTE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_TEXTE varchar(max) NULL;
IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_SIGNIF_A_PERSONNE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_SIGNIF_A_PERSONNE bit NULL;
IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_NUMERO_SOURCE_EP_LIE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_NUMERO_SOURCE_EP_LIE varchar(36) NULL;
IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_DATE_MAXI') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_DATE_MAXI datetime NULL;
-- Les surveillances (RIG_DEV : NATURE_DILIGENCE_GESTION, NATURE_DILIGENCE_GROUPE et leurs colonnes, lues le 04/12/2026). Les colonnes
-- ajoutees aux natures et aux groupes des autres jeux y sont vides : ces natures ne sont pas dans la console (PROC_SURV.attendu).

EXEC sp_executesql N'
-- Les gestions et les trois groupes de RIG_DEV (le groupe 1 « Président » est pose par PROC_DBE_RELANCE.sql : il est complete).
INSERT INTO rcs.GestionDiligence (Code, Libelle)
SELECT v.t, v.l FROM (VALUES (''INJ'', ''Injonctions''), (''RELROF'', ''Relance et radiations d''''office'')) AS v (t, l)
WHERE NOT EXISTS (SELECT 1 FROM rcs.GestionDiligence AS g WHERE g.Code = v.t);
INSERT INTO rcs.GroupeDiligence (GestionDiligence, Code, Libelle, Ordre)
SELECT CASE v.i WHEN 3 THEN ''RELROF'' ELSE ''INJ'' END, v.c, v.l, v.i FROM (VALUES (1, ''President'', ''Surveillances Président''), (2, ''JugeCommis'', ''Surveillances Juge Commis''),
    (3, ''Greffe'', ''Surveillances Greffe'')) AS v (i, c, l)
WHERE NOT EXISTS (SELECT 1 FROM rcs.GroupeDiligence AS g WHERE g.Code = v.c);
UPDATE rcs.GroupeDiligence SET EstActif = 1;
-- Les natures des retours de ce jeu (libelles de RIG_DEV) : SAGREM (President, injonction), S123-125 et S123-136 (Greffe, relance et
-- radiation d''office).
INSERT INTO rcs.NatureDiligence (Code, Libelle, GroupeDiligence, GestionDiligence,
                                 EstActif)
SELECT v.n, v.l, v.g, v.ge, 1 FROM (VALUES (''SAGREM'', ''Activité réglementée'', ''President'', ''INJ''), (''S123-125'', ''Commerçant à l''''adresse inconnue'', ''Greffe'', ''RELROF''),
    (''S123-136'', ''Personne morale dissoute'', ''Greffe'', ''RELROF'')) AS v (n, l, g, ge)
WHERE NOT EXISTS (SELECT 1 FROM rcs.NatureDiligence AS x WHERE x.Code = v.n);
-- Les suites d''un retour d''injonction de SAGREM, au mot pres de RIG_DEV (NATURE_DILIGENCE_PARAM, type CritereMetier, ISURV).
SET IDENTITY_INSERT rcs.ReglageDiligence ON; INSERT INTO rcs.ReglageDiligence (Id, NatureDiligence, CodeProcessus, Ordre, TypeParametre, Nom, Valeur, Niveau)
SELECT v.*, ''Nature'' FROM (VALUES
    (1400481, ''SAGREM'', ''ISURV'', NULL, ''CritereMetier'', ''ApresAvise'', ''CITA''),
    (1400482, ''SAGREM'', ''ISURV'', NULL, ''CritereMetier'', ''ModaliteRetraitRole'', ''ORDO''),
    (1400483, ''SAGREM'', ''ISURV'', NULL, ''CritereMetier'', ''TraitementNpai'', ''MENTION'')) AS v (Id, NatureDiligence, CodeProcessus, Ordre, TypeParametre, Nom, Valeur); SET IDENTITY_INSERT rcs.ReglageDiligence OFF;
-- Les codes des evenements du retour (CODE_EVE_PRO de RIG_DEV : RETOURNOT type F, INJLIMITE type E, sans futur).
IF NOT EXISTS (SELECT 1 FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = ''RETOURNOT'')
    INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO) VALUES (''RETOURNOT'', ''retour de la notification'', ''F'');
IF NOT EXISTS (SELECT 1 FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = ''INJLIMITE'')
    INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO) VALUES (''INJLIMITE'', ''date limite suite à injonction'', ''E'');
',
    N'@aujourdhui datetime', @aujourdhui;

-- Les dossiers (rcs.Identite et rcs.Dossier : meme identifiant) et leurs actions.
SET IDENTITY_INSERT rcs.Identite ON;
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) SELECT v.Id, 'Morale' FROM (VALUES
    (1400401, '514004001', N'SURV ALPHA SARL'), (1400402, '514004002', N'SURV BETA SAS'), (1400403, '514004003', N'SURV GAMMA SARL'),
    (1400404, '514004004', N'SURV DELTA SAS'), (1400405, '514004005', N'SURV EPSILON SARL'), (1400406, '514004006', N'SURV ZETA SAS'),
    (1400407, '514004007', N'SURV ETA SARL'), (1400408, '514004008', N'SURV THETA SARL')) AS v (Id, Siren, Nom);
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (Id, IdPersonne, SirenDeclare, Denomination)
SELECT v.Id, v.Id, v.Siren, v.Nom FROM (VALUES
    (1400401, '514004001', N'SURV ALPHA SARL'), (1400402, '514004002', N'SURV BETA SAS'), (1400403, '514004003', N'SURV GAMMA SARL'),
    (1400404, '514004004', N'SURV DELTA SAS'), (1400405, '514004005', N'SURV EPSILON SARL'), (1400406, '514004006', N'SURV ZETA SAS'),
    (1400407, '514004007', N'SURV ETA SARL'), (1400408, '514004008', N'SURV THETA SARL')) AS v (Id, Siren, Nom);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', '1999B' + RIGHT(CAST(v.Id AS varchar(7)), 5), '51400400' + RIGHT(CAST(v.Id AS varchar(7)), 1), '19990101', 'C', 0,
       '19990101', '1', 0, 0, 0, 0, 0 FROM (VALUES (1400401), (1400402), (1400403), (1400404), (1400405), (1400406), (1400407), (1400408)) AS v (Id);
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdDepot, CodeProcessus, EtatAction)
SELECT v.Id + 10, v.Id, NULL, 'SURV', '2' FROM (VALUES (1400401), (1400402), (1400403), (1400404), (1400405), (1400407), (1400408)) AS v (Id);
SET IDENTITY_INSERT rcs.Action OFF;

EXEC sp_executesql N'
-- Les diligences et leurs relances. Injonctions (SAGREM, la relance portee par l''instance) : 1400421 recu, 1400422 non reclame,
-- 1400423 NPAI, 1400424 affaire deja retiree du role, 1400427 deja valide. Relance et radiation : 1400425 (S123-125, par l''action de sa
-- demande, recu : la surveillance se clot), 1400426 (S123-136, sans action, par les parametres de sa demande : pli non envoye).
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES
    (1400421, 1400411, ''SAGREM'', ''1'', ''2''), (1400422, 1400412, ''SAGREM'', ''1'', ''2''), (1400423, 1400413, ''SAGREM'', ''1'', ''2''),
    (1400424, 1400414, ''SAGREM'', ''1'', ''2''), (1400425, 1400415, ''S123-125'', ''1'', ''2''), (1400426, NULL, ''S123-136'', ''1'', ''2''),
    (1400427, 1400417, ''SAGREM'', ''1'', ''2''), (1400428, 1400418, ''S123-125'', ''1'', ''2''); SET IDENTITY_INSERT rcs.Diligence OFF;
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT) VALUES
    (1400441, ''1999SV00441'', ''SURV ALPHA SARL''), (1400442, ''1999SV00442'', ''SURV BETA SAS''), (1400443, ''1999SV00443'', ''SURV GAMMA SARL''),
    (1400444, ''1999SV00444'', ''SURV DELTA SAS''), (1400447, ''1999SV00447'', ''SURV ETA SARL'');
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, TypeRelance, IdInstance, EstFacturee, DateRelance)
SELECT v.*, DATEADD(DAY, -45, @aujourdhui) FROM (VALUES
    (1400431, 1400421, 2, ''ISAGREM'', 1400441, 0), (1400432, 1400422, 2, ''ISAGREM'', 1400442, 0), (1400433, 1400423, 2, ''ISAGREM'', 1400443, 0),
    (1400434, 1400424, 2, ''ISAGREM'', 1400444, 0), (1400435, 1400425, 1, ''S'', NULL, 0), (1400436, 1400426, 1, ''S'', NULL, 0),
    (1400437, 1400427, 2, ''ISAGREM'', 1400447, 0), (1400438, 1400428, 1, ''S'', NULL, 0)) AS v (i, d, n, t, inst, f); SET IDENTITY_INSERT rcs.Relance OFF;
-- L''evenement qui a emis l''injonction de chaque instance ; 1400444 a deja son retrait du role (RETROLE...).
INSERT INTO v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU,
                                    EVNPR_DELAI_EXPIRE, EVNPR_NUMERO_SOURCE) VALUES
    (1400451, 1400441, 1, ''INJSURV14'', DATEADD(DAY, -40, @aujourdhui), 1, 0, ''B14-INJ-1''),
    (1400452, 1400442, 1, ''INJSURV14'', DATEADD(DAY, -40, @aujourdhui), 1, 0, ''B14-INJ-2''),
    (1400453, 1400443, 1, ''INJSURV14'', DATEADD(DAY, -40, @aujourdhui), 1, 0, ''B14-INJ-3''),
    (1400454, 1400444, 1, ''INJSURV14'', DATEADD(DAY, -40, @aujourdhui), 1, 0, ''B14-INJ-4''),
    (1400455, 1400444, 2, ''RETROLE14'', DATEADD(DAY, -10, @aujourdhui), 1, 0, ''B14-RET-4''),
    (1400457, 1400447, 1, ''INJSURV14'', DATEADD(DAY, -40, @aujourdhui), 1, 0, ''B14-INJ-7'');
-- Les demandes des relances sans injonction : 1400475 porte l''action de 1400425 ; 1400476 le dossier 1400406 et sa diligence en parametre.
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_ID_ACTRC, DMND_ID_DSRCS,
                        DMND_TEXTE_PARAMETRE) VALUES
    (1400475, ''01014004750'', ''V'', ''RSURV'', 0, 1400415, 1400405, NULL),
    (1400476, ''01014004760'', ''V'', ''RSURV'', 0, NULL, 1400406, ''NumRelance=1;NatureDiligence=S123-136;IdDiligenceRcs=1400426''),
    (1400478, ''01014004780'', ''V'', ''RSURV'', 0, 1400418, 1400408, NULL);
-- Les plis (lettres electroniques des surveillances, suivies par La Poste). 2C1400000007 est deja valide, 2C1400000008 n''est pas en
-- mode SURV, 2C1400000009 n''a pas de suivi demat (LRAR_DEMAT) : ecartes -- jumeau retenu 2C1400000001.
INSERT INTO v2.LRAR_INFOS (LRARI_NUM_LRAR, LRARI_TYPE, LRARI_TYPE_DATE, LRARI_DATE_RECEPTION, LRARI_MODE_TRAITEMENT, LRARI_DATE_VALIDATION_RIG) VALUES
    (''2C1400000001'', ''CIPREMIUM_LRAR'', ''RECEPTION'', DATEADD(DAY, -3, @aujourdhui), ''SURV'', NULL),
    (''2C1400000002'', ''CIPREMIUM_LRAR'', ''NON_RECLAME'', DATEADD(DAY, -4, @aujourdhui), ''SURV'', NULL),
    (''2C1400000003'', ''CIPREMIUM_LRAR'', ''NPAI'', DATEADD(DAY, -5, @aujourdhui), ''SURV'', NULL),
    (''2C1400000004'', ''CIPREMIUM_LRAR'', ''RECEPTION'', DATEADD(DAY, -6, @aujourdhui), ''SURV'', NULL),
    (''2C1400000005'', ''CIPREMIUM_LRAR'', ''RECEPTION'', DATEADD(DAY, -1, @aujourdhui), ''SURV'', NULL),
    (''2C1400000006'', ''CIPREMIUM_LRAR'', ''PAS_ENVOYE'', DATEADD(DAY, -2, @aujourdhui), ''SURV'', NULL),
    (''2C1400000007'', ''CIPREMIUM_LRAR'', ''RECEPTION'', DATEADD(DAY, -3, @aujourdhui), ''SURV'', DATEADD(DAY, -1, @aujourdhui)),
    (''2C1400000008'', ''CIPREMIUM_LRAR'', ''RECEPTION'', DATEADD(DAY, -3, @aujourdhui), ''IMPR'', NULL),
    (''2C1400000009'', ''CIPREMIUM_LRAR'', ''RECEPTION'', DATEADD(DAY, -3, @aujourdhui), ''SURV'', NULL),
    (''2C1400000010'', ''CIPREMIUM_LRAR'', ''RECEPTION'', DATEADD(DAY, -7, @aujourdhui), ''SURV'', NULL);
INSERT INTO v2.LRAR_DEMAT (LRDMT_ID_LRDMT, LRDMT_CODE_STATUT, LRDMT_NUM_LRAR) VALUES
    (1400491, ''DI1'', ''2C1400000001''), (1400492, ''AV1'', ''2C1400000002''), (1400493, ''NP1'', ''2C1400000003''), (1400494, ''DI1'', ''2C1400000004''),
    (1400497, ''DI1'', ''2C1400000007''), (1400498, ''DI1'', ''2C1400000008'');
-- Les demandes d''edition qui ont emis les plis : par l''evenement de l''instance (EVT_PROC) ou par la demande de la relance.
SELECT * INTO #EditionsSurv FROM (VALUES
    (1400461, ''2C1400000001'', ''EVT_PROC'', ''B14-INJ-1'', CAST(NULL AS int)), (1400462, ''2C1400000002'', ''EVT_PROC'', ''B14-INJ-2'', NULL),
    (1400463, ''2C1400000003'', ''EVT_PROC'', ''B14-INJ-3'', NULL), (1400464, ''2C1400000004'', ''EVT_PROC'', ''B14-INJ-4'', NULL),
    (1400465, ''2C1400000005'', NULL, NULL, 1400475), (1400466, ''2C1400000006'', NULL, NULL, 1400476),
    (1400467, ''2C1400000007'', ''EVT_PROC'', ''B14-INJ-7'', NULL), (1400468, ''2C1400000008'', ''EVT_PROC'', ''B14-INJ-7'', NULL),
    (1400469, ''2C1400000009'', ''EVT_PROC'', ''B14-INJ-1'', NULL), (1400470, ''2C1400000010'', NULL, NULL, 1400478))
    AS e (Id, Lrar, Entite, Source, Demande);
IF COL_LENGTH(''v2.DEMANDE_EDITION'', ''DMNED_MASQUER_COFFRE_FORT'') IS NOT NULL
    EXEC (''INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE,
            DMNED_DATE_PRE_EMISSION, DMNED_NUM_LRAR, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE, DMNED_ID_DMND, DMNED_HAS_NUMLRAR,
            DMNED_IS_NON_SUPPRESSIBLE, DMNED_HAS_NUMLR, DMNED_MASQUER_COFFRE_FORT)
          SELECT Id, ''''T'''', ''''Notification du banc 14'''', ''''SURVEILLANCE BANC 14'''', ''''20260301 08:00'''', Lrar, Entite, Source, Demande, 0, 0, 0, 0
          FROM #EditionsSurv'');
ELSE
    INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE,
                                    DMNED_DATE_PRE_EMISSION, DMNED_NUM_LRAR, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE, DMNED_ID_DMND)
    SELECT Id, ''T'', ''Notification du banc 14'', ''SURVEILLANCE BANC 14'', ''20260301 08:00'', Lrar, Entite, Source, Demande FROM #EditionsSurv;',
    N'@aujourdhui datetime', @aujourdhui;
-- LOT 43 du plan-0b5d53ce (11/12/2026, conv-750) : LE NPAI (EcrivainRetourNotificationDemat ; OPE_RETOURLRAR_SURVEILLANCES.cs:296-403 ;
-- Surveillances.cs:432-622 ; FormaliteOfficeV2.cs, RegularisationInjonctionV2.cs). Identifiants 1434xxx, plis 2C1400000011 a 13, joues par
-- Jeux/Apres/PROC_RNSURVDEMAT.gestes (ils ecrivent des demandes et des numeros de plus) :
--   2C1400000011 : NPAI de La Poste d'une S123-125 (SURV IOTA SARL, 1999B00409, trois etablissements : SPM garde, EPM et ESM fermes) --
--                  la mention d'office de cessation CES40, sans facture (S123-125 n'a pas FacturerMofNpai dans RIG_DEV) ;
--   2C1400000012 : NPAI d'une injonction SAGREM (SURV KAPPA SAS, 1999B00410, instance 1999SV00410, sa diligence aux parametres ORDO,
--                  RETROLEOP, NPAI MENTION) -- la CES40 (TraitementNpai MENTION), sa facture MOF impossible faute d'adresse, puis
--                  l'ordonnance de retrait du role RETROLEOP prevue a la reception et l'appel a venir retire ;
--   2C1400000013 : NPAI d'une S123-125 dont le dossier (SURV LAMBDA SARL, 1999B00411) porte deja sa CES40 diffusable -- l'avertissement
--                  de RIG v2, pas de seconde mention.
-- Le refus jumeau (PROC_RNSURVDEMAT.gestes, bloc 3) : 2C1400000003, la diligence 1400423 au retrait par MENTION, et SAGREM a
-- RetraitRoleMentionNPAI vide comme dans RIG_DEV (resultats.txt Q1 du lot 43).
-- Tables de la formalite d'office, aux types de RIG_DEV (INFORMATION_SCHEMA de la copie de dev, lue le 11/12/2026) ; les colonnes
-- ajoutees aux tables deja posees par d'autres jeux le sont nullables.
IF OBJECT_ID(N'v2.INFO_CFE') IS NULL
    CREATE TABLE v2.INFO_CFE (INFCF_ID_INFCF int NOT NULL PRIMARY KEY, INFCF_SIGNAL_INCOMPLET bit NOT NULL, INFCF_NON_DIFFUSION_PUBLIC bit NOT NULL,
        INFCF_SIGNATAIRE varchar(120) NULL, INFCF_DATE_SIGNATURE datetime NULL, INFCF_ID_ADRBS_SIGNATAIRE int NULL,
        INFCF_DENOMINATION_CORRESPONDANCE varchar(100) NULL, INFCF_ID_ADRBS_CORRESPONDANCE int NULL);
IF OBJECT_ID(N'v2.PASSAGE_CFE') IS NULL CREATE TABLE v2.PASSAGE_CFE (PSSGC_ID_PSSCF int NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_ID_INFCF') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_ID_INFCF int NULL;
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_CFE') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_CFE varchar(1) NULL;
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_NUM_LIAISON') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_NUM_LIAISON varchar(14) NULL;
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_DATE_CFE') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_DATE_CFE datetime NULL;
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_DIRECT') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_DIRECT bit NULL;
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_ETAT_CFE') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_ETAT_CFE varchar(1) NULL;
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_TYPE_LIASSE_CFE') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_TYPE_LIASSE_CFE varchar(5) NULL;
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_EMISSION_EDI') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_EMISSION_EDI bit NULL;
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_IS_DEMAT') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_IS_DEMAT bit NULL;
IF OBJECT_ID(N'v2.ETABLISSEMENT') IS NULL
    CREATE TABLE v2.ETABLISSEMENT (ETBLS_ID_ETBLS int NOT NULL PRIMARY KEY, ETBLS_ID_ADRBS int NULL, ETBLS_ID_DSRCS int NULL, ETBLS_TYPE_ADRESSE varchar(10) NULL);
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_SUPPRIME') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_SUPPRIME bit NOT NULL DEFAULT (0);
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_NUM_ORDRE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_NUM_ORDRE int NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_DESTINATION_ETBLS_CFE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_DESTINATION_ETBLS_CFE varchar(5) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_ID_ACTRC_FIN') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_ID_ACTRC_FIN int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NUM_LIAISON') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NUM_LIAISON varchar(30) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_LES_NUMEROS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_LES_NUMEROS varchar(128) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_NUMERO_SOURCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_SAISINE_GREFFE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_SAISINE_GREFFE datetime NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_NOTE_AUDIENCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_NOTE_AUDIENCE varchar(max) NULL;
-- La mention et l'evenement CES40, et le libelle du greffe signataire (CODE_MENTION et CODE_EVENEMENT_RCS de RIG_DEV, resultats3.txt Q9).
EXEC (N'IF NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = ''CES40'')
    INSERT INTO rcs.TypeMention (Code, Nature, TexteParDefaut) VALUES (''CES40'', ''A'', N''Mention d''''office de cessation d''''activité en application de l''''article R 123-125 du code de commerce à compter du [DATE_CESSATION]'');
IF NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = ''CES40'')
    INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie) VALUES (''CES40'', ''Cessation d''''office d''''activité (art R 123-125)'');
IF NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = ''9201'') INSERT INTO ref.Greffe (Code) VALUES (''9201'');
UPDATE ref.Greffe SET Libelle = ''Grenoble'' WHERE Code = ''9201'';');
-- Les numeros de la formalite : la file RC1 (deja posee) et la serie LIAI du greffe, au format de la copie de dev (num.Compteur LIAI
-- LGACK, lettre G ; num.CodeLiaison G3802 la-bas, G9201 ici).
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'RC1' AND Annee = YEAR(GETDATE()))
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut) VALUES ('RC1', YEAR(GETDATE()), 'LASC', 2, 'F', '/', 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'LIAI' AND Annee = YEAR(GETDATE()))
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, CodeGreffe, Debut) VALUES ('LIAI', YEAR(GETDATE()), 'LGACK', 1, 'G', 5, '9201', 1);
IF NOT EXISTS (SELECT 1 FROM num.CodeLiaison WHERE Code = 'G9201') INSERT INTO num.CodeLiaison (Code) VALUES ('G9201');
-- Les editions de la mention (CreateDemandesEditionMentionCessation) : libelles des demandes d'edition de RIG_DEV (D2609700004).
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = 'LOT2_MOFRCSED')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_RECTO_VERSO, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_TYPE_GENERATION)
    VALUES ('LOT2_MOFRCSED', N'Modification d''office au RCS', N'Modification d''office au RCS', 1, 0, 'FUSION_RIG');
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = 'LOT2_BNUM_FORMA')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_RECTO_VERSO, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_TYPE_GENERATION)
    VALUES ('LOT2_BNUM_FORMA', N'Bdx de num formalité', N'Bdx de num formalité', 0, 0, 'FUSION_RIG');
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = 'ROP43')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_RECTO_VERSO, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_TYPE_GENERATION)
    VALUES ('ROP43', N'Ord. retrait du rôle NPAI', N'Ord. retrait du rôle NPAI', 0, 0, 'FUSION_RIG');
-- Les dossiers.
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1434001, 'Morale'), (1434002, 'Morale'), (1434003, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES
    (1434001, 1434001, '514004009', NULL, N'SURV IOTA SARL'), (1434002, 1434002, '514004010', NULL, N'SURV KAPPA SAS'), (1434003, 1434003, '514004011', NULL, N'SURV LAMBDA SARL');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
SELECT v.Id, v.Id, 'B1', v.Numero, v.Siren, '19990101', 'C', 0, '19990101', '1', 0, 0, 0, 0, 0 FROM (VALUES (1434001, '1999B00409', '514004009'), (1434002, '1999B00410', '514004010'), (1434003, '1999B00411', '514004011')) AS v (Id, Numero, Siren);
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdDepot, CodeProcessus, EtatAction)
SELECT v.Id + 10, v.Id, NULL, 'SURV', '2' FROM (VALUES (1434001), (1434002), (1434003)) AS v (Id);
SET IDENTITY_INSERT rcs.Action OFF;
EXEC sp_executesql N'
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_NUM_ORDRE, ETBLS_SUPPRIME) VALUES
    (1434121, 1434001, ''SPM'', 1, 0), (1434122, 1434001, ''EPM'', 2, 0), (1434123, 1434001, ''ESM'', 3, 0);
SET IDENTITY_INSERT rcs.Mention ON;
INSERT INTO rcs.Mention (IdDossier, TypeMention, EstDiffusable, DateMention, Id, Ordre)
    VALUES (1434003, ''CES40'', 1, DATEADD(DAY, -30, @aujourdhui), 1434131, 1);
SET IDENTITY_INSERT rcs.Mention OFF;
-- SAGREM : les reglages NPAI de RIG_DEV (ISURV, CritereMetier : RetraitRoleOrdoNPAI RETROLEOP, RetraitRoleMentionNPAI vide, FacturerMofNpai 1,
-- ModeFactu T) ; l''ordonnance de retrait du role RETROLEOP (son evenement et son edition sont ceux du banc).
SET IDENTITY_INSERT rcs.ReglageDiligence ON; INSERT INTO rcs.ReglageDiligence (Id, NatureDiligence, CodeProcessus, Ordre, TypeParametre, Nom, Valeur, Niveau)
SELECT v.*, ''Nature'' FROM (VALUES
    (1434101, ''SAGREM'', ''ISURV'', NULL, ''CritereMetier'', ''RetraitRoleOrdoNPAI'', ''RETROLEOP''),
    (1434102, ''SAGREM'', ''ISURV'', NULL, ''CritereMetier'', ''RetraitRoleMentionNPAI'', ''''),
    (1434103, ''SAGREM'', ''ISURV'', NULL, ''CritereMetier'', ''FacturerMofNpai'', ''1''),
    (1434104, ''SAGREM'', ''ISURV'', NULL, ''CritereMetier'', ''ModeFactu'', ''T'')) AS v (Id, NatureDiligence, CodeProcessus, Ordre, TypeParametre, Nom, Valeur); SET IDENTITY_INSERT rcs.ReglageDiligence OFF;
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_ACCEPTE, R_TYPEDECISI_CODE_EVE_PRO, R_TYPEDECISI_PARAMETRE_EDITION)
    VALUES (''RETROLEOP'', ''Ordonnance de retrait du role NPAI'', 0, ''PRETNP43'', ''ROP43'');
IF NOT EXISTS (SELECT 1 FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = ''PRETNP43'')
    INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN) VALUES (''PRETNP43'', ''Retrait du role NPAI lot 43'');
-- Les parametres des diligences : 1434081 (KAPPA, ordonnance, NPAI par mention) ; 1434082 (1400423 du bloc 3 : retrait par mention).
SET IDENTITY_INSERT rcs.ParametreDiligence ON; INSERT INTO rcs.ParametreDiligence (Id, Npai, RetraitRole, RetraitRoleOrdonnanceNpai, EstTarifee) VALUES
    (1434081, ''MENTION'', ''ORDO'', ''RETROLEOP'', 0), (1434082, NULL, ''MENTION'', NULL, 0); SET IDENTITY_INSERT rcs.ParametreDiligence OFF;
UPDATE rcs.Diligence SET IdParametreDiligence = 1434082 WHERE Id = 1400423;
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance, IdParametreDiligence) VALUES
    (1434021, 1434011, ''S123-125'', ''1'', ''2'', NULL), (1434022, 1434012, ''SAGREM'', ''1'', ''2'', 1434081), (1434023, 1434013, ''S123-125'', ''1'', ''2'', NULL); SET IDENTITY_INSERT rcs.Diligence OFF;
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_NUMERO_SOURCE, INSTN_DATE_SAISINE_GREFFE)
    VALUES (1434041, ''1999SV00410'', ''SURV KAPPA SAS'', ''14340410-0000-0000-0000-000000000001'', DATEADD(DAY, -45, @aujourdhui));
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, TypeRelance, IdInstance, EstFacturee, DateRelance) VALUES
    (1434031, 1434021, 1, ''S'', NULL, 0, DATEADD(DAY, -45, @aujourdhui)), (1434032, 1434022, 2, ''ISAGREM'', 1434041, 0, DATEADD(DAY, -45, @aujourdhui)),
    (1434033, 1434023, 1, ''S'', NULL, 0, DATEADD(DAY, -45, @aujourdhui)); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE,
                                    EVNPR_NUMERO_SOURCE) VALUES
    (1434051, 1434041, 1, ''INJSURV14'', DATEADD(DAY, -40, @aujourdhui), 1, 0, ''B43-INJ-2'');
-- L''appel a venir de l''instance (le cabinet 1800051 du 15/01/2099, PROC_DBE_INJ.sql) : retire par l''ordonnance (RET / O).
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement, NoteAudience)
    VALUES (1434111, 1434041, 1, 1800051, ''CJ'', NULL); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_ID_ACTRC, DMND_ID_DSRCS, DMND_TEXTE_PARAMETRE) VALUES
    (1434061, ''01014340610'', ''V'', ''RSURV'', 0, 1434011, 1434001, NULL), (1434063, ''01014340630'', ''V'', ''RSURV'', 0, 1434013, 1434003, NULL);
INSERT INTO v2.LRAR_INFOS (LRARI_NUM_LRAR, LRARI_TYPE, LRARI_TYPE_DATE, LRARI_DATE_RECEPTION, LRARI_MODE_TRAITEMENT, LRARI_DATE_VALIDATION_RIG) VALUES
    (''2C1400000011'', ''CIPREMIUM_LRAR'', ''NPAI'', DATEADD(DAY, -8, @aujourdhui), ''SURV'', NULL),
    (''2C1400000012'', ''CIPREMIUM_LRAR'', ''NPAI'', DATEADD(DAY, -9, @aujourdhui), ''SURV'', NULL),
    (''2C1400000013'', ''CIPREMIUM_LRAR'', ''NPAI'', DATEADD(DAY, -10, @aujourdhui), ''SURV'', NULL);
INSERT INTO v2.LRAR_DEMAT (LRDMT_ID_LRDMT, LRDMT_CODE_STATUT, LRDMT_NUM_LRAR) VALUES
    (1434071, ''NP1'', ''2C1400000011''), (1434072, ''NP1'', ''2C1400000012''), (1434073, ''NP1'', ''2C1400000013'');
SELECT * INTO #EditionsNpai FROM (VALUES
    (1434091, ''2C1400000011'', CAST(NULL AS varchar(16)), CAST(NULL AS varchar(36)), 1434061), (1434092, ''2C1400000012'', ''EVT_PROC'', ''B43-INJ-2'', NULL),
    (1434093, ''2C1400000013'', NULL, NULL, 1434063)) AS e (Id, Lrar, Entite, Source, Demande);
IF COL_LENGTH(''v2.DEMANDE_EDITION'', ''DMNED_MASQUER_COFFRE_FORT'') IS NOT NULL
    EXEC (''INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE,
            DMNED_DATE_PRE_EMISSION, DMNED_NUM_LRAR, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE, DMNED_ID_DMND, DMNED_HAS_NUMLRAR,
            DMNED_IS_NON_SUPPRESSIBLE, DMNED_HAS_NUMLR, DMNED_MASQUER_COFFRE_FORT)
          SELECT Id, ''''T'''', ''''Notification du banc 43'''', ''''SURVEILLANCE BANC 43'''', ''''20260301 08:00'''', Lrar, Entite, Source, Demande, 0, 0, 0, 0
          FROM #EditionsNpai'');
ELSE
    INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE,
                                    DMNED_DATE_PRE_EMISSION, DMNED_NUM_LRAR, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE, DMNED_ID_DMND)
    SELECT Id, ''T'', ''Notification du banc 43'', ''SURVEILLANCE BANC 43'', ''20260301 08:00'', Lrar, Entite, Source, Demande FROM #EditionsNpai;',
    N'@aujourdhui datetime', @aujourdhui;
