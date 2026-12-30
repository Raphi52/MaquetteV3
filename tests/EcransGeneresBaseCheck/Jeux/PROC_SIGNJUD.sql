-- « Signature électronique » (LecteurSignatureElectronique, EcrivainSignatureElectronique), lot 10 du plan « RIG v3 100 % fonctionnel »
-- (plan-676a4b19). Identifiants 2 000 3xx, roles 2026SJ203xx. Ce qui est retenu ou ecarte, et pourquoi : PROC_SIGNJUD.attendu.
-- Ce jeu porte AUSSI les lignes de « Éditions différées » (PROC_EDT_DIFF.attendu, en fin de fichier) : elles s'appuient sur le lot Amitel
-- AMI_BANC9 et son groupe BANC9-G07 que PROC_GESTLOT.sql et PROC_RELANCELOT.sql creent, joues avant celui-ci (et apres PROC_EDT_DIFF.sql).
-- Ses demandes d'edition entrent dans « File des éditions » (PROC_POOLEDITION.attendu, qui les liste).
IF COL_LENGTH('v2.INSTANCE', 'INSTN_TYPE_INSTANCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_TYPE_INSTANCE varchar(2) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_TOP_EXPERIAN') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_TOP_EXPERIAN bit NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_MAJ_INFOG') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_MAJ_INFOG datetime NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ETAT_REDACTION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ETAT_REDACTION varchar(1) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_APPAF_PRONONCER') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_APPAF_PRONONCER int NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_APPAF_DELIBERER') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_APPAF_DELIBERER int NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_JUG') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_JUG int NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_GRASS') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_GRASS int NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_AVEC_PIECE_NUMERISE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_AVEC_PIECE_NUMERISE bit NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_NUMERO_SOURCE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_DECISION_AVEC_REDACTION') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_DECISION_AVEC_REDACTION bit NULL;
IF OBJECT_ID(N'v2.DOCUMENT_DOSSIER') IS NULL
    CREATE TABLE v2.DOCUMENT_DOSSIER (DCMDS_ID_DCMDS int NOT NULL PRIMARY KEY, DCMDS_CODE_ENTITE varchar(16) NULL, DCMDS_VALEUR_ID_METIER int NULL,
        DCMDS_CODE_MODELE_DOCUMENT varchar(30) NULL, DCMDS_ID_JUG int NULL, DCMDS_ID_GRASS int NULL, DCMDS_DATE_IMPRESSION_MINUTE datetime NULL,
        DCMDS_SUPPLEMENT_GROSSE varchar(100) NOT NULL DEFAULT (''), DCMDS_SUPPLEMENT_COPIE varchar(100) NOT NULL DEFAULT (''),
        DCMDS_SUPPLEMENT_EXPEDI varchar(100) NOT NULL DEFAULT (''));
IF OBJECT_ID(N'v2.OODRIVE_DOCUMENT_SIGNE') IS NULL
    CREATE TABLE v2.OODRIVE_DOCUMENT_SIGNE (OODDS_ID_OODDS int NOT NULL PRIMARY KEY, OODDS_DATE_CREATION datetime NULL, OODDS_ETAT varchar(30) NULL,
        OODDS_NOM_FICHIER varchar(200) NULL, OODDS_GUID_DOSSIER_OO_JUGE uniqueidentifier NULL, OODDS_DATE_MAJ_JUGE datetime NULL,
        OODDS_ABREGE_JUGE varchar(32) NULL, OODDS_SIGNATURE_JUGE varchar(32) NULL, OODDS_DATE_MAJ_GREFFIER datetime NULL,
        OODDS_ABREGE_GREFFIER varchar(32) NULL, OODDS_SIGNATURE_GREFFIER varchar(32) NULL, OODDS_ID_DCJDC int NULL, OODDS_ID_INSTN int NULL,
        OODDS_MOTIF_REJET varchar(max) NULL);
IF OBJECT_ID(N'v2.OODRIVE_DOCUMENT_SIGNE_ETAT') IS NULL
    CREATE TABLE v2.OODRIVE_DOCUMENT_SIGNE_ETAT (OODDS_ETAT varchar(30) NOT NULL PRIMARY KEY, OODDS_LIBELLE varchar(100) NOT NULL);
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NUM_GROUPE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NUM_GROUPE varchar(40) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_IMPRESSION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_IMPRESSION bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_SOURCE varchar(16) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_SOURCE varchar(40) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_MAQUETTE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_MAQUETTE varchar(40) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_DOCUMENT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_DOCUMENT varchar(10) NULL;

-- Les etats Oodrive (OODRIVE_DOCUMENT_SIGNE_ETAT de RIG_DEV), le juge (mail et cle electronique pour CX, ou sans mail), deux greffiers
-- (l'utilisateur RIG v2 2000901 = l'agent du banc, soc.Compte.IdV2 ; 2000902 un autre), deux types de decision (sans redaction, avec).
EXEC sp_executesql N'
INSERT INTO v2.OODRIVE_DOCUMENT_SIGNE_ETAT (OODDS_ETAT, OODDS_LIBELLE)
SELECT e, l FROM (VALUES (''A_CORRIGER'', ''Le document doit être corrigée''), (''EN_ATTENTE'', ''Attente de signature''),
    (''EN_COURS_GREFFIER'', ''En cours de signature (Oodrive)''), (''EN_COURS_JUGE'', ''En cours de signature (Oodrive)''), (''ERREUR_AUTRE'', ''Erreur''),
    (''ERREUR_GREFFIER'', ''Erreur de signature greffier''), (''ERREUR_JUGE'', ''Erreur de signature juge''), (''SIGNE_GREFFIER'', ''Signé par le greffier''),
    (''SIGNE_JUGE'', ''Signé par le juge'')) AS x (e, l) WHERE NOT EXISTS (SELECT 1 FROM v2.OODRIVE_DOCUMENT_SIGNE_ETAT AS y WHERE y.OODDS_ETAT = x.e);
INSERT INTO jeu.JugeV2 (JUG_ID_JUG, JUG_CIVILITE, JUG_NOM, JUG_PRENOM, JUG_ABREGE, JUG_ADRESSE_MAIL, JUG_SIGNATURE_DEMAT_TYPE_INSTANCES) VALUES
    (2000301, ''M.'', ''JUGESIGN'', ''Paul'', ''JSIGN'', ''juge.banc@greffe.test'', ''CX,RP''), (2000302, ''MME'', ''JUGESANSMAIL'', ''Lea'', ''JSANS'', NULL, ''CX'');
SET IDENTITY_INSERT ref.GreffierAssermente ON; INSERT INTO ref.GreffierAssermente (Id, Abrege, Civilite, Nom, Prenom) VALUES
    (2000301, ''GSIGN'', ''M.'', ''GREFFSIGN'', ''Marc''), (2000302, ''GAUTRE'', ''MME'', ''GREFFAUTRE'', ''Ines''); SET IDENTITY_INSERT ref.GreffierAssermente OFF;
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_DECISION_AVEC_REDACTION) VALUES
    (''SJSANS20'', ''Ordonnance à signer du banc'', 0), (''SJREDA20'', ''Jugement rédigé du banc'', 1);
UPDATE soc.Compte SET IdV2 = 2000901 WHERE CompteWindows = ''banc.ecrans'' AND IdV2 IS NULL;
INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, IdV2)
SELECT ''banc.greffautre'', ''GREFFAUTRE'', ''Ines'', ''BANCGRA'', ''Mme'', c.CodeGreffe, c.IdService, 0, 2000902 FROM soc.Compte AS c WHERE c.IdV2 = 2000901;
UPDATE ref.GreffierAssermente SET IdCompte = (SELECT Id FROM soc.Compte WHERE IdV2 = 2000901) WHERE Id = 2000301;
UPDATE ref.GreffierAssermente SET IdCompte = (SELECT Id FROM soc.Compte WHERE IdV2 = 2000902) WHERE Id = 2000302;';

-- Les instances (type CX, sans code affaire) et leurs decisions, prevues le 10/03/1990 ; juge 2000301 et greffier 2000301 sauf mention.
EXEC sp_executesql N'
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE)
SELECT n, ''2026SJ2'' + RIGHT(CONVERT(varchar(7), n), 4), ''SIGN '' + CHAR(64 + n - 2000300), ''CX'' FROM (VALUES (2000301), (2000302), (2000303), (2000304),
    (2000305), (2000306), (2000307), (2000308), (2000309), (2000310), (2000311), (2000312), (2000313)) AS x (n);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_ETAT_REDACTION,
                                    DCJDC_ID_JUG, DCJDC_ID_GRASS, DCJDC_AVEC_PIECE_NUMERISE, DCJDC_NUMERO_SOURCE)
SELECT n, n, 1, DATEADD(day, n - 2000300, ''1990-03-09''), NULL, CASE WHEN n IN (2000311, 2000312, 2000313) THEN ''SJREDA20'' ELSE ''SJSANS20'' END,
       CASE n WHEN 2000311 THEN ''3'' WHEN 2000312 THEN ''2'' ELSE ''0'' END, CASE n WHEN 2000302 THEN 2000302 ELSE 2000301 END,
       CASE n WHEN 2000307 THEN 2000302 ELSE 2000301 END, CASE WHEN n = 2000307 THEN 1 WHEN n = 2000306 THEN 1 ELSE 0 END,
       ''00000000-0000-0000-0000-00000'' + CONVERT(varchar(7), n)
FROM (VALUES (2000301), (2000302), (2000303), (2000304), (2000305), (2000306), (2000307), (2000308), (2000309), (2000310), (2000311), (2000312), (2000313)) AS x (n);';

-- Le document REDA de 2000311 (etat 3, signable) et de 2000312 (etat 2, pas encore). Les lignes Oodrive : 2000303 a corriger, 2000304 et
-- 2000305 chez le juge (meme dossier Oodrive), 2000306 et 2000307 signees par le juge, 2000308 contresignee le jour du banc, 2000309 l'an
-- dernier, 2000310 en erreur. Une edition hors REDA de la decision pour 2000301, 2000302 et 2000303 (emise, sans date).
EXEC sp_executesql N'
INSERT INTO v2.DOCUMENT_DOSSIER (DCMDS_ID_DCMDS, DCMDS_CODE_ENTITE, DCMDS_VALEUR_ID_METIER, DCMDS_CODE_MODELE_DOCUMENT, DCMDS_ID_JUG, DCMDS_ID_GRASS) VALUES
    (2000311, ''REDA_DECI_JUD'', 2000311, ''MODSJ20'', 2000301, 2000301), (2000312, ''REDA_DECI_JUD'', 2000312, ''MODSJ20'', 2000301, 2000301);
INSERT INTO v2.OODRIVE_DOCUMENT_SIGNE (OODDS_ID_OODDS, OODDS_DATE_CREATION, OODDS_ETAT, OODDS_GUID_DOSSIER_OO_JUGE, OODDS_DATE_MAJ_GREFFIER, OODDS_ID_DCJDC, OODDS_ID_INSTN, OODDS_MOTIF_REJET) VALUES
    (2000303, ''2026-01-03'', ''A_CORRIGER'', NULL, NULL, 2000303, 2000303, ''Mauvaise date''),
    (2000304, ''2026-01-04'', ''EN_ATTENTE'', ''00000000-0000-0000-0000-000002000304'', NULL, 2000304, 2000304, NULL),
    (2000305, ''2026-01-04'', ''EN_COURS_JUGE'', ''00000000-0000-0000-0000-000002000304'', NULL, 2000305, 2000305, NULL),
    (2000306, ''2026-01-06'', ''SIGNE_JUGE'', NULL, NULL, 2000306, 2000306, NULL),
    (2000307, ''2026-01-07'', ''SIGNE_JUGE'', NULL, NULL, 2000307, 2000307, NULL),
    (2000308, ''2026-01-08'', ''SIGNE_GREFFIER'', NULL, @aujourdhui, 2000308, 2000308, NULL),
    (2000309, ''2025-01-09'', ''SIGNE_GREFFIER'', NULL, DATEADD(year, -1, @aujourdhui), 2000309, 2000309, NULL),
    (2000310, ''2026-01-10'', ''ERREUR_JUGE'', NULL, NULL, 2000310, 2000310, NULL);
', N'@aujourdhui datetime', @aujourdhui;
-- Les editions : avec les colonnes NOT NULL sans defaut de la base V3 (DMNED_HAS_NUMLRAR..., posees par PROC_REGJUD.sql) a 0, comme
-- PROC_RELANCELOT.sql. 2000301 a 2000303 : une edition hors REDA de chaque decision ; 2000304 : celle du groupe BANC10-G01 (en fin de fichier).
DECLARE @colonnes nvarchar(200) = CASE WHEN COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_MASQUER_COFFRE_FORT') IS NULL THEN N'' ELSE N', DMNED_HAS_NUMLRAR, DMNED_IS_NON_SUPPRESSIBLE, DMNED_HAS_NUMLR, DMNED_MASQUER_COFFRE_FORT' END;
DECLARE @zeros nvarchar(50) = CASE WHEN @colonnes = N'' THEN N'' ELSE N', 0, 0, 0, 0' END;
DECLARE @sql nvarchar(max) = N'INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE, DMNED_CODE_MAQUETTE' + @colonnes + N')
SELECT n, ''E'', ''Ordonnance du banc 10'', ''DECI_JUDICIAIRE'', ''00000000-0000-0000-0000-00000'' + CONVERT(varchar(7), n), ''OS20''' + @zeros + N' FROM (VALUES (2000301), (2000302), (2000303)) AS x (n);';
EXEC sp_executesql @sql;

-- « Éditions différées » (PROC_EDT_DIFF.attendu) : le lot Amitel AMI_BANC9 (PROC_GESTLOT.sql) devient visible des editions differees ; son
-- groupe BANC9-G07 (PROC_RELANCELOT.sql : emis, 1 edition, sans date de fin, imprimante « Imprimante Amitel ») est a cloturer. Deux groupes
-- de plus : BANC10-G01 sans imprimante (une edition « ne pas imprimer »), BANC10-G02 sans edition (ecarte : « having count > 0 »). La
-- liste de « Relancer un lot » ecarte les files Amitel : ces groupes n'y entrent pas.
UPDATE v2.LOT SET LOT_VISIBLE_EDTDIFF = 1 WHERE LOT_NOM = 'AMI_BANC9';
INSERT INTO v2.GROUPE_IMPRESSION (GPIMP_NUM_GROUPE, GPIMP_NOM_LOT, GPIMP_DATE_DEBUT, GPIMP_DATE_FIN, GPIMP_NOM_IMPRIMANTE, GPIMP_PHASE_TRAITEMENT) VALUES
    ('BANC10-G01', 'AMI_BANC9', DATEADD(day, -2, @aujourdhui), NULL, NULL, 'I'),
    ('BANC10-G02', 'AMI_BANC9', DATEADD(day, -2, @aujourdhui), NULL, 'Imprimante banc 10', 'I');
SET @sql = N'INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_LOT, DMNED_NUM_GROUPE, DMNED_IMPRESSION' + @colonnes + N')
VALUES (2000304, ''E'', ''Courrier différé du banc 10'', ''AMI_BANC9'', ''BANC10-G01'', 0' + @zeros + N');';
EXEC sp_executesql @sql;
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM v2.IMPRIMANTE_EDITION WHERE IMPED_NOM_LOGIQUE = ''Imprimante Amitel'')
    INSERT INTO v2.IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE, IMPED_NOM_PHYSIQUE, IMPED_ONLY_AMITEL) VALUES (''Imprimante Amitel'', ''RL'', 1);';

-- Lot 10 du plan-0b5d53ce, 3e passage (03/12/2026) : les controles de RIG v2 sur les requetes en GED et les deux juges, et l'envoi au juge
-- par paquets (EcrivainSignatureElectronique). Colonnes de RIG_DEV : positions et texte des signatures, juge remplacant, acte de saisine.
IF COL_LENGTH('v2.OODRIVE_DOCUMENT_SIGNE', 'OODDS_X_JUGE') IS NULL ALTER TABLE v2.OODRIVE_DOCUMENT_SIGNE ADD OODDS_X_JUGE int NULL;
IF COL_LENGTH('v2.OODRIVE_DOCUMENT_SIGNE', 'OODDS_JUGE_Y') IS NULL ALTER TABLE v2.OODRIVE_DOCUMENT_SIGNE ADD OODDS_JUGE_Y int NULL;
IF COL_LENGTH('v2.OODRIVE_DOCUMENT_SIGNE', 'OODDS_X_GREFFIER') IS NULL ALTER TABLE v2.OODRIVE_DOCUMENT_SIGNE ADD OODDS_X_GREFFIER int NULL;
IF COL_LENGTH('v2.OODRIVE_DOCUMENT_SIGNE', 'OODDS_GREFFIER_Y') IS NULL ALTER TABLE v2.OODRIVE_DOCUMENT_SIGNE ADD OODDS_GREFFIER_Y int NULL;
IF COL_LENGTH('v2.OODRIVE_DOCUMENT_SIGNE', 'OODDS_TEXT_SIGNATURE_JUGE') IS NULL ALTER TABLE v2.OODRIVE_DOCUMENT_SIGNE ADD OODDS_TEXT_SIGNATURE_JUGE varchar(255) NULL;
IF COL_LENGTH('v2.DOCUMENT_DOSSIER', 'DCMDS_POUR_LE_PRESIDENT') IS NULL ALTER TABLE v2.DOCUMENT_DOSSIER ADD DCMDS_POUR_LE_PRESIDENT bit NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_CODE_ACTE_PROCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_CODE_ACTE_PROCE varchar(3) NULL;
-- Les tables de la GED et des actes de saisine, deja creees par PROC_CORDJRCS, PROC_GED_NATURE_DOC et PROC_ORDOSIGN (joues avant), aux
-- memes definitions si ce jeu est joue seul.
IF OBJECT_ID(N'v2.VIDIGED_PARAMETRAGE') IS NULL
    CREATE TABLE v2.VIDIGED_PARAMETRAGE (VGPRM_ID_VGPRM int NOT NULL PRIMARY KEY, VGPRM_TYPE varchar(50) NULL, VGPRM_CODE varchar(50) NULL,
        VGPRM_LIBELLE varchar(1000) NULL);
IF COL_LENGTH('v2.VIDIGED_PARAMETRAGE', 'VGPRM_EXPERIAN_GEIDE') IS NULL ALTER TABLE v2.VIDIGED_PARAMETRAGE ADD VGPRM_EXPERIAN_GEIDE varchar(50) NULL;
IF OBJECT_ID(N'v2.VIDIGED_INDEX') IS NULL
    CREATE TABLE v2.VIDIGED_INDEX (VGIDX_ID_VGIDX int NOT NULL PRIMARY KEY, VGIDX_ID_ENTITE int NULL, VGIDX_TYPE_ENTITE varchar(50) NULL,
        VGIDX_ID_DCJDC int NULL, VGIDX_ID_PBLCT int NULL, VGIDX_NATURE_DOC varchar(50) NULL, VGIDX_DATE_RECEPTION datetime NULL);

-- Un envoi au juge par paquets de 2 au plus (SIGNJUD_NB_DJ_LOT_ENVOI_JUGE ; RIG_DEV : 70). Le bloc 6 des .gestes (2 decisions) reste un
-- seul paquet ; le bloc 13 (3 decisions du meme juge) en fait deux.
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'SIGNJUD_NB_DJ_LOT_ENVOI_JUGE')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('SIGNJUD_NB_DJ_LOT_ENVOI_JUGE', N'Nombre de décisions par envoi au juge (banc)', '2');
-- Une nature de document « requête » de la GED (VGPRM_EXPERIAN_GEIDE REQUETE, comme REQUETE de RIG_DEV) ; l'acte de saisine S15 (ISO 03,
-- une requete) de PROC_CORDJRCS.sql, cree ici s'il manque.
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM jeu.TypeActeProcedureV2 WHERE R_CODEACTEPR_VALEUR = ''S15'')
    INSERT INTO jeu.TypeActeProcedureV2 (R_CODEACTEPR_VALEUR, R_CODEACTEPR_LIBELLE_ECRAN, R_CODEACTEPR_ISO) VALUES (''S15'', ''Saisine du banc lot 5'', ''03'');
INSERT INTO v2.VIDIGED_PARAMETRAGE (VGPRM_ID_VGPRM, VGPRM_TYPE, VGPRM_CODE, VGPRM_LIBELLE, VGPRM_EXPERIAN_GEIDE) VALUES
    (2000301, ''NATURE_DOC'', ''SJREQ20'', N''Requête du banc 10'', ''REQUETE'');';
-- Les instances CX 2000315 a 2000319 (SIGN O a SIGN S), juge et greffier 2000301 sauf mention, prevues les 24 a 28/03/1990 :
--   2000315 (SIGN O) : saisie par requete (S15), DEUX requetes en GED -> « Plusieurs requêtes en GED » ; jumeau 2000317 ;
--   2000316 (SIGN P) : document REDA a l'etat 3 du juge 2000301, decision du juge 2000302 -> « Il y a deux juges différents ... » ;
--     jumeau 2000311 (SIGN K : meme juge des deux cotes) ;
--   2000317 (SIGN Q) : saisie par requete, UNE requete en GED ; 2000318 et 2000319 (SIGN R, S) : sans acte de saisine (une requete pour
--     RIG v2, mais une instance CX : la requete n'est exigee que d'une IP). Les trois s'envoient (bloc 13).
-- « Pas de requête en GED » (une IP) ne se joue pas ici : une instance IP de plus entrerait dans le suivi des IP et les registres
-- judiciaires des autres jeux ; il se lit sur la copie de dev.
EXEC sp_executesql N'
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_CODE_ACTE_PROCE)
SELECT n, ''2026SJ2'' + RIGHT(CONVERT(varchar(7), n), 4), ''SIGN '' + CHAR(64 + n - 2000300), ''CX'', CASE WHEN n IN (2000315, 2000317) THEN ''S15'' END
FROM (VALUES (2000315), (2000316), (2000317), (2000318), (2000319)) AS x (n);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_ETAT_REDACTION,
                                    DCJDC_ID_JUG, DCJDC_ID_GRASS, DCJDC_AVEC_PIECE_NUMERISE, DCJDC_NUMERO_SOURCE)
SELECT n, n, 1, DATEADD(day, n - 2000315, ''1990-03-24''), NULL, CASE WHEN n = 2000316 THEN ''SJREDA20'' ELSE ''SJSANS20'' END,
       CASE WHEN n = 2000316 THEN ''3'' ELSE ''0'' END, CASE WHEN n = 2000316 THEN 2000302 ELSE 2000301 END, 2000301, 0,
       ''00000000-0000-0000-0000-00000'' + CONVERT(varchar(7), n)
FROM (VALUES (2000315), (2000316), (2000317), (2000318), (2000319)) AS x (n);
INSERT INTO v2.DOCUMENT_DOSSIER (DCMDS_ID_DCMDS, DCMDS_CODE_ENTITE, DCMDS_VALEUR_ID_METIER, DCMDS_CODE_MODELE_DOCUMENT, DCMDS_ID_JUG, DCMDS_ID_GRASS) VALUES
    (2000316, ''REDA_DECI_JUD'', 2000316, ''MODSJ20'', 2000301, 2000301);
INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_ID_ENTITE, VGIDX_TYPE_ENTITE, VGIDX_NATURE_DOC) VALUES
    (2000315, 2000315, ''INSTANCE'', ''SJREQ20''), (2000316, 2000315, ''INSTANCE'', ''SJREQ20''), (2000317, 2000317, ''INSTANCE'', ''SJREQ20'');';
SET @sql = N'INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE, DMNED_CODE_MAQUETTE' + @colonnes + N')
SELECT n, ''E'', ''Ordonnance du banc 10'', ''DECI_JUDICIAIRE'', ''00000000-0000-0000-0000-00000'' + CONVERT(varchar(7), n), ''OS20''' + @zeros + N'
FROM (VALUES (2000315), (2000317), (2000318), (2000319)) AS x (n);';
EXEC sp_executesql @sql;

-- Lot 10 du plan-0b5d53ce, 5e passage (03/12/2026) : les criteres de RIG v2 (SignJudRechercheParam) de PROC_SIGNJUD.recherches. Deux
-- audiences le 02/04/1990 (hors de toute fenetre par defaut), chambres SJ1 et SJ2 : SIGN A et SIGN B y sont deliberees a la premiere
-- (B appelee avant A : le tri par appel les inverse), SIGN C a la seconde. Le delibere passe APRES la date prevue dans la date de la
-- decision (COALESCE, MetierSignJud.cs:450) : la liste sans recherche ne change pas. SIGN E a une affaire (SJ20) de type de role SJR20.
IF COL_LENGTH('v2.INSTANCE', 'INSTN_CODE_AFFAIRE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_CODE_AFFAIRE varchar(10) NULL;
EXEC sp_executesql N'
INSERT INTO pcol.Chambre (Code) VALUES (''SJ1''), (''SJ2'');
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, DateAudience, Heure, Chambre, TypeAudience) VALUES
    (2000391, ''1990-04-02'', ''09:00'', ''SJ1'', ''AUD''), (2000392, ''1990-04-02'', ''14:00'', ''SJ2'', ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, NumeroAppel, TypeClassement) VALUES
    (2000391, 2000301, 2, 2000391, ''002'', ''''), (2000392, 2000302, 1, 2000391, ''001'', ''''), (2000393, 2000303, 1, 2000392, ''001'', ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
UPDATE v2.DECISION_JUDICIAIRE SET DCJDC_ID_APPAF_DELIBERER = DCJDC_ID_INSTN + 90 WHERE DCJDC_ID_DCJDC IN (2000301, 2000302, 2000303);
INSERT INTO v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE) VALUES
    (''SJ20'', ''Affaire signée du banc lot 10'', ''SJR20'', ''CX'');
UPDATE v2.INSTANCE SET INSTN_CODE_AFFAIRE = ''SJ20'' WHERE INSTN_ID_INSTN = 2000305;';

-- Lot 10 du plan-0b5d53ce, 6e passage (03/12/2026) : l'avertissement de la grille et les alertes d'envoi de RIG v2.
--   2000320 (SIGN Q, 2e decision) : l'instance 2000317, saisie par requete, UNE requete en GED, decision de rang 2 (DCJDC_NUM_ORDRE) ->
--     « La requête ne sera pas ajoutée à la décision, ce n'est pas la première » (SignJudDecision._UpdateAvertissementMetier,
--     SignJudDecision.cs:558-568) dans les precisions ; jumeau : 2000317, la meme instance, rang 1, sans avertissement ;
--   un document en GED pour la decision 2000318 (VGIDX_ID_DCJDC) : l'envoi du bloc 14 dit qu'il sera remplace (GetAlertesDecision,
--     MetierSignJud.cs:328-331) ; jumeaux : 2000317 et 2000319, sans document.
EXEC sp_executesql N'
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_ETAT_REDACTION,
                                    DCJDC_ID_JUG, DCJDC_ID_GRASS, DCJDC_AVEC_PIECE_NUMERISE, DCJDC_NUMERO_SOURCE)
VALUES (2000320, 2000317, 2, ''1990-03-29'', NULL, ''SJSANS20'', ''0'', 2000301, 2000301, 0, ''00000000-0000-0000-0000-000002000320'');
INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_ID_DCJDC) VALUES (2000320, 2000318);';
-- 6e passage du lot 10 : l'adresse du destinataire du document 2000304 des editions differees (LecteurEditionsDifferees : l'info-bulle de
-- RIG v2, DataGridViewListeLot.cs:122 -- INFO_DESTINATAIRE de la demande d'edition et son adresse de base). INFO_DESTINATAIRE et
-- DMNED_ID_INFDS a la definition de PROC_DCA.sql (joue avant). Jumeau : « Courrier Amitel du banc 9 », sans info destinataire.
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite) VALUES (2000304, '12', 'RUE', 'du Lot', '38000', 'GRENOBLE');
SET IDENTITY_INSERT rcs.Adresse OFF;
EXEC sp_executesql N'
INSERT INTO v2.INFO_DESTINATAIRE (INFDS_ID_INFDS, INFDS_ID_ADRBS) VALUES (2000304, 2000304);
UPDATE v2.DEMANDE_EDITION SET DMNED_ID_INFDS = 2000304 WHERE DMNED_ID_DMNED = 2000304;';

-- Lot 10 du plan-0b5d53ce, 7e passage (03/12/2026) : le greffier de l'agent pour une decision sans greffier (MetierSignJud.cs:845-853).
--   2000321 (SIGN U) : signee par le juge, SANS greffier, piece numerisee, UNE edition hors REDA (IsEditionHorsREDA) -> « Signer les
--     décisions » prend le greffier de l'agent du banc (GREFFSIGN Marc, 2000301 : utilisateur RIG v2 2000901), son abrege sur la ligne
--     Oodrive, son nom dans la demande, l'alerte « Greffier signataire » (GetAlertesDecision, :321-326) ; la liste, qui ne sait pas qui la
--     lit, ne la met pas en rouge ;
--   2000322 (SIGN V) : la meme sans edition (pas hors REDA) -> « Pas de greffier », jumeau refuse.
EXEC sp_executesql N'
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE)
SELECT n, ''2026SJ2'' + RIGHT(CONVERT(varchar(7), n), 4), ''SIGN '' + CHAR(64 + n - 2000300), ''CX'' FROM (VALUES (2000321), (2000322)) AS x (n);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_ETAT_REDACTION,
                                    DCJDC_ID_JUG, DCJDC_ID_GRASS, DCJDC_AVEC_PIECE_NUMERISE, DCJDC_NUMERO_SOURCE)
SELECT n, n, 1, DATEADD(day, n - 2000321, ''1990-03-30''), NULL, ''SJSANS20'', ''0'', 2000301, NULL, 1, ''00000000-0000-0000-0000-00000'' + CONVERT(varchar(7), n)
FROM (VALUES (2000321), (2000322)) AS x (n);
INSERT INTO v2.OODRIVE_DOCUMENT_SIGNE (OODDS_ID_OODDS, OODDS_DATE_CREATION, OODDS_ETAT, OODDS_GUID_DOSSIER_OO_JUGE, OODDS_DATE_MAJ_GREFFIER, OODDS_ID_DCJDC, OODDS_ID_INSTN, OODDS_MOTIF_REJET) VALUES
    (2000321, ''2026-01-21'', ''SIGNE_JUGE'', NULL, NULL, 2000321, 2000321, NULL),
    (2000322, ''2026-01-22'', ''SIGNE_JUGE'', NULL, NULL, 2000322, 2000322, NULL);';
SET @sql = N'INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE, DMNED_CODE_MAQUETTE' + @colonnes + N')
VALUES (2000321, ''E'', ''Ordonnance du banc 10'', ''DECI_JUDICIAIRE'', ''00000000-0000-0000-0000-000002000321'', ''OS20''' + @zeros + N');';
EXEC sp_executesql @sql;

-- Lot 10 du plan-0b5d53ce, 8e passage (03/12/2026) : ce que « Signer les décisions » ecrit avant CertSign (MetierSignJud.cs:1039-1053) --
-- le dossier CertSign du greffier et le texte de sa signature. Colonnes et tailles de RIG v2 (RigDatabase\dbo\Tables : OODRIVE_DOCUMENT_SIGNE,
-- GREFFIER_ASSERMENTE, DOCUMENT_DOSSIER, STATUT ; ref.Statut a la definition de PROC_SURVIP.sql, joue apres, si elle manque).
--   le greffier GREFFSIGN Marc (2000301) a le statut GSJ : 2000321 (bloc 16) est signee « ..., <statut developpe> » ;
--   2000306 (bloc 7) a un document REDA « pour le greffier » (DCMDS_POUR_LE_GREFFIER) : « ..., un greffier ayant assuré la mise à
--   disposition », le meme greffier -- le jumeau du statut.
IF COL_LENGTH('v2.OODRIVE_DOCUMENT_SIGNE', 'OODDS_GUID_DOSSIER_OO_GREFFIER') IS NULL ALTER TABLE v2.OODRIVE_DOCUMENT_SIGNE ADD OODDS_GUID_DOSSIER_OO_GREFFIER uniqueidentifier NULL;
IF COL_LENGTH('v2.OODRIVE_DOCUMENT_SIGNE', 'OODDS_TEXT_SIGNATURE_GREFFIER') IS NULL ALTER TABLE v2.OODRIVE_DOCUMENT_SIGNE ADD OODDS_TEXT_SIGNATURE_GREFFIER varchar(200) NULL;
IF COL_LENGTH('v2.DOCUMENT_DOSSIER', 'DCMDS_POUR_LE_GREFFIER') IS NULL ALTER TABLE v2.DOCUMENT_DOSSIER ADD DCMDS_POUR_LE_GREFFIER bit NOT NULL DEFAULT (0);
EXEC sp_executesql N'
INSERT INTO ref.Statut (Code, Libelle, LibelleDeveloppe) VALUES (''GSJ'', ''Greffier du banc'', ''Greffier associé du banc de signature'');
UPDATE ref.GreffierAssermente SET Statut = ''GSJ'' WHERE Id = 2000301;
INSERT INTO v2.DOCUMENT_DOSSIER (DCMDS_ID_DCMDS, DCMDS_CODE_ENTITE, DCMDS_VALEUR_ID_METIER, DCMDS_CODE_MODELE_DOCUMENT, DCMDS_ID_JUG, DCMDS_ID_GRASS, DCMDS_POUR_LE_GREFFIER)
VALUES (2000306, ''REDA_DECI_JUD'', 2000306, ''MODSJ20'', 2000301, 2000301, 1);';
