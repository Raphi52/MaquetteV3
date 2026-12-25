-- Données du lot 60 du plan-0b5d53ce (15/12/2026), posées JUSTE AVANT Jeux/Apres/PROC_MJUD.gestes (Program.cs, Jeux/Apres/<PROCEDURE>.sql) :
-- l'article de l'événement EV60 (CEP_ARTICLE « I ») posé avant TOUS les gestes ferait facturer chaque événement EV60 des jeux ordinaires.
-- Identifiants 1 260 0xx, sous ceux des autres jeux (MAX + 1 des écrivains inchangé). Tables et colonnes : celles des jeux joués avant
-- (PROC_ARTICLE.sql, PROC_DCA.sql : CEP_ARTICLE ; Retires/PROC_NUM.sql, PROC_SURVIP.sql : DOCUMENT_OCERISE et sa file ; PROC_IPE.sql :
-- DEMAT_TRIBUNAL_DIGITAL_CREFO, DEMAT_ORIGINE ; PROC_IPSUIVI.sql : IOIP et son futur IPAROPOS ; PROC_MJUD.sql : l'instance 1200001).

-- 1. LES ARTICLES D'UN ÉVÉNEMENT (OPE_EVENEMENT.DoGenererLesArticles, :1780-1793 ; EvenementProcedure.CreateArticles, :2457-2497) : EV60 porte
--    l'article 26-23 (dans les tarifs du banc depuis le 01/01/2025, Apres\PROC_MJUD.gestes bloc 3), EV60X l'article 24-EXORD, absent des tarifs
--    (bloc 2) : CreateArticles l'écarte (Article.GetArticle null), l'événement n'apporte rien.
EXEC sp_executesql N'
INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_UTILISABLE_SAISIE) VALUES
    (''EV60'', ''Jugement du banc lot 60'', 1), (''EV60X'', ''Ordonnance du banc lot 60'', 1);
INSERT INTO v2.CEP_ARTICLE (CEPAR_ID_CEPAR, CEPAR_CODE_EVE_PRO, CEPAR_CODE_ARTICLE, CEPAR_TYPE_EP, CEPAR_NOMBRE, CEPAR_NUM_ORDRE) VALUES
    (1260001, ''EV60'', ''26-23'', ''I'', ''1'', 1), (1260002, ''EV60X'', ''24-EXORD'', ''I'', ''1'', 1);';

-- 2. LA PIÈCE SCANNÉE D'UNE DÉCISION NEUVE (OPE_SCAN, « Import. » ; OPE_PREP_DECISION.DoAfterSauve, :612-627) : le type JGP60 porte une pièce
--    numérisée (R_TYPEDECISI_AVEC_PIECE_NUMERISE, sa nature GED et son déposant, comme IPAT de PROC_IPE.sql) ; 1260011 est un PDF marqué pour
--    l'OCR différé (tag OCR_DIFFERE « 1 », comme les documents de PROC_SURVIP.sql). La file reçoit le numéro source de la décision
--    (VidigedTmpOCR.CreateVidigedTmpOCRFromDecision, :100 : VITOC_NUM_SOURCE_DECISION, colonne de RIG_DEV).
IF COL_LENGTH('v2.VIDIGED_INDEX_TMP_OCR', 'VITOC_NUM_SOURCE_DECISION') IS NULL ALTER TABLE v2.VIDIGED_INDEX_TMP_OCR ADD VITOC_NUM_SOURCE_DECISION varchar(50) NULL;
-- VITOC_IS_ERREUR_CRITIQUE : NOT NULL, et SANS le DEFAULT 0 de RIG_DEV, comme dans la copie de dev (mesure du 15/12/2026 : l'insertion de la V3
-- qui l'omettait y echouait, « Cannot insert the value NULL ») -- RIG v2 l'ecrit a faux (VIDIGED_INDEX_TMP_OCR.cs:184-185) ; la contrainte
-- posee pour les lignes deja la est retiree aussitot.
IF COL_LENGTH('v2.VIDIGED_INDEX_TMP_OCR', 'VITOC_IS_ERREUR_CRITIQUE') IS NULL
BEGIN
    ALTER TABLE v2.VIDIGED_INDEX_TMP_OCR ADD VITOC_IS_ERREUR_CRITIQUE bit NOT NULL CONSTRAINT DF_BANC_LOT60_ERREUR_CRITIQUE DEFAULT (0);
    ALTER TABLE v2.VIDIGED_INDEX_TMP_OCR DROP CONSTRAINT DF_BANC_LOT60_ERREUR_CRITIQUE;
END
EXEC sp_executesql N'
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NATURE_DOC_GED, R_TYPEDECISI_TYPE_DEPOSANT_GED,
    R_TYPEDECISI_NOM_DEPOSANT_GED, R_TYPEDECISI_AVEC_PIECE_NUMERISE, R_TYPEDECISI_UTILISABLE_SAISIE) VALUES
    (''JGP60'', ''Jugement numérisé du banc lot 60'', ''JGT'', ''AUTRE'', ''Tribunal'', 1, 1);
INSERT INTO v2.DOCUMENT_OCERISE (DOCOC_ID_DOCOC, DOCOC_NOM_FICHIER, DOCOC_DATE_CREATION, DOCOC_NB_PAGES, DOCOC_TAILLE, DOCOC_FICHIER) VALUES
    (1260011, ''jugement du banc.pdf'', ''20261210 10:30:00'', 1, 9, 0x255044462D312E340A);
INSERT INTO v2.DOCUMENT_OCERISE_TAGS (DOCOT_ID_DOCOT, DOCOT_ID_DOCOC, DOCOT_DONNEES_OCERISEES, DOCOT_NUM_PAGE, DOCOT_TYPE) VALUES
    (1260012, 1260011, ''1'', NULL, ''OCR_DIFFERE'');';

-- 3. LE TRIBUNAL DIGITAL (le mode MJUD_TRIDIG de PROC_MJUD, :55-60, :92-102) : trois oppositions à injonction de payer posées comme le flux EDI
--    les pose (FluxGeneriqueJud._IntegrationCREFO, :176-230 ; _CreateDematTriDigCREFO, :404-432 : état demat « 1 », l'instance trouvée par le
--    numéro d'affaire ; _CreerDemandeArriveeCrefo, :335-358 : la demande MJUD_TRIDIG « TD … : n° - nom », qualifiée Q) -- deux sur 1200001
--    (D2626000031, acceptée au bloc 60-11 ; D2626000032, refusée au bloc 60-9), une sur 1200002 (D2626000033, le refus « autre instance »).
--    L'état de traitement est posé NULL : PROC_IPE.sql lui donne « A » par défaut. 1200001 attend l'opposition IOIP (futur, non survenu),
--    que l'acceptation fait survenir à l'arrivée de la formalité (ETP_TRIBUNAL_DIGITAL.cs:89-117).
EXEC sp_executesql N'
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_ID_AFFRE, DMND_DATE_CREATION, DMND_NOM) VALUES
    (1260031, ''D2626000031'', ''Q'', ''MJUD_TRIDIG'', 0, 1260051, ''20261210'', ''TD Opposition en injonction de payer : 900031 - BANC''),
    (1260032, ''D2626000032'', ''Q'', ''MJUD_TRIDIG'', 0, 1260052, ''20261210'', ''TD Opposition en injonction de payer : 900032 - BANC''),
    (1260033, ''D2626000033'', ''Q'', ''MJUD_TRIDIG'', 0, 1260053, ''20261210'', ''TD Opposition en injonction de payer : 900033 - BANC'');
INSERT INTO v2.DEMAT_TRIBUNAL_DIGITAL_CREFO (DTDCREFO_ID_DTDCREFO, DTDCREFO_DATE_CREATION, DTDCREFO_ETAT_DEMAT, DTDCREFO_ETAT_TRAITEMENT_RIG,
    DTDCREFO_TYPE_FORMALITE, DTDCREFO_NUM_CREFO, DTDCREFO_ID_DMND, DTDCREFO_NUM_AFFAIRE, DTDCREFO_ID_INSTN) VALUES
    (1260041, ''20261210 09:15:00'', ''1'', NULL, ''TD_OPP_INJ_PAYER'', ''900031'', 1260031, ''2026J12001'', 1200001),
    (1260042, ''20261210 09:20:00'', ''1'', NULL, ''TD_OPP_INJ_PAYER'', ''900032'', 1260032, ''2026J12001'', 1200001),
    (1260043, ''20261210 09:25:00'', ''1'', NULL, ''TD_OPP_INJ_PAYER'', ''900033'', 1260033, ''2026R12002'', 1200002);
INSERT INTO v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE) VALUES
    (1260061, 1200001, 60, ''IOIP'', ''20261231'', 0, 0);';
-- L'affaire de l'instance (INSTN_ID_AFFRE, que toute instance de RIG_DEV porte) : la demande traitee s'y rattache (OPE_INSTANCE.cs:254-256).
EXEC sp_executesql N'
INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE) VALUES (1260054, ''20260115'', ''Affaire du banc lot 60'');
UPDATE v2.INSTANCE SET INSTN_ID_AFFRE = 1260054 WHERE INSTN_ID_INSTN = 1200001 AND INSTN_ID_AFFRE IS NULL;';
-- 42-16 bis : le greffe de Lyon, et la colonne du greffe de la partie (varchar(4), RIG_DEV).
IF COL_LENGTH('v2.PARTIE', 'PRT_CODE_GREFFE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_CODE_GREFFE varchar(4) NULL;
INSERT INTO ref.Greffe (Code) SELECT '6901' WHERE NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = '6901');
