-- Données du lot 60 du plan-0b5d53ce (15/12/2026), posées JUSTE AVANT Jeux/Apres/PROC_MJUD.gestes (Program.cs, Jeux/Apres/<PROCEDURE>.sql) :
-- l'article de l'événement EV60 (CEP_ARTICLE « I ») posé avant TOUS les gestes ferait facturer chaque événement EV60 des jeux ordinaires.
-- Identifiants 1 260 0xx, sous ceux des autres jeux (MAX + 1 des écrivains inchangé). Tables et colonnes : celles des jeux joués avant
-- (PROC_ARTICLE.sql, PROC_DCA.sql : CEP_ARTICLE ; Retires/PROC_NUM.sql, PROC_SURVIP.sql : DOCUMENT_OCERISE et sa file ; PROC_IPE.sql :
-- DEMAT_TRIBUNAL_DIGITAL_CREFO, DEMAT_ORIGINE ; PROC_IPSUIVI.sql : IOIP et son futur IPAROPOS ; PROC_MJUD.sql : l'instance 1200001).

-- 1. LES ARTICLES D'UN ÉVÉNEMENT (OPE_EVENEMENT.DoGenererLesArticles, :1780-1793 ; EvenementProcedure.CreateArticles, :2457-2497) : EV60 porte
--    l'article 26-23 (dans les tarifs du banc depuis le 01/01/2025, Apres\PROC_MJUD.gestes bloc 3), EV60X l'article 24-EXORD, absent des tarifs
--    (bloc 2) : CreateArticles l'écarte (Article.GetArticle null), l'événement n'apporte rien.
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_UTILISABLE_SAISIE) VALUES
    (''EV60'', ''Jugement du banc lot 60'', 1), (''EV60X'', ''Ordonnance du banc lot 60'', 1);
INSERT INTO pcol.TypeEvenement (Code, EstActif) SELECT t.c, 0 FROM (VALUES (''EV60''), (''EV60X'')) AS t (c) WHERE NOT EXISTS (SELECT 1 FROM pcol.TypeEvenement AS x WHERE x.Code = t.c);
SET IDENTITY_INSERT fac.ArticleParEvenement ON;
INSERT INTO fac.ArticleParEvenement (Id, TypeEvenement, CodeArticle, Famille, Nombre, Ordre) VALUES
    (1260001, ''EV60'', ''26-23'', ''I'', ''1'', 1), (1260002, ''EV60X'', ''24-EXORD'', ''I'', ''1'', 1);
SET IDENTITY_INSERT fac.ArticleParEvenement OFF;';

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
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NATURE_DOC_GED, R_TYPEDECISI_TYPE_DEPOSANT_GED,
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
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, IdAffaire, CreeLe, Nom) VALUES
    (1260031, ''D2626000031'', ''Q'', ''MJUD_TRIDIG'', 0, 1260051, ''20261210'', ''TD Opposition en injonction de payer : 900031 - BANC''),
    (1260032, ''D2626000032'', ''Q'', ''MJUD_TRIDIG'', 0, 1260052, ''20261210'', ''TD Opposition en injonction de payer : 900032 - BANC''),
    (1260033, ''D2626000033'', ''Q'', ''MJUD_TRIDIG'', 0, 1260053, ''20261210'', ''TD Opposition en injonction de payer : 900033 - BANC'');
INSERT INTO jeu.DepotTribunalDigitalV2 (DTDCREFO_ID_DTDCREFO, DTDCREFO_DATE_CREATION, DTDCREFO_ETAT_DEMAT, DTDCREFO_ETAT_TRAITEMENT_RIG,
    DTDCREFO_TYPE_FORMALITE, DTDCREFO_NUM_CREFO, DTDCREFO_ID_DMND, DTDCREFO_NUM_AFFAIRE, DTDCREFO_ID_INSTN) VALUES
    (1260041, ''20261210 09:15:00'', ''1'', NULL, ''TD_OPP_INJ_PAYER'', ''900031'', 1260031, ''2026J12001'', 1200001),
    (1260042, ''20261210 09:20:00'', ''1'', NULL, ''TD_OPP_INJ_PAYER'', ''900032'', 1260032, ''2026J12001'', 1200001),
    (1260043, ''20261210 09:25:00'', ''1'', NULL, ''TD_OPP_INJ_PAYER'', ''900033'', 1260033, ''2026R12002'', 1200002);
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE) VALUES
    (1260061, 1200001, 60, ''IOIP'', ''20261231'', 0, 0);';
-- L'affaire de l'instance (INSTN_ID_AFFRE, que toute instance de RIG_DEV porte) : la demande traitee s'y rattache (OPE_INSTANCE.cs:254-256).
EXEC sp_executesql N'
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES (1260054, ''20260115'', ''Affaire du banc lot 60'');
UPDATE jeu.InstanceV2 SET INSTN_ID_AFFRE = 1260054 WHERE INSTN_ID_INSTN = 1200001 AND ISNULL(INSTN_ID_AFFRE, 0) = 0;';
-- 42-16 bis : le greffe de Lyon, et la colonne du greffe de la partie (varchar(4), RIG_DEV).
INSERT INTO ref.Greffe (Code) SELECT '6901' WHERE NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = '6901');

-- 6. LOT 38 DU PLAN-9ec7f16d (25/12/2026) : ce qu'une modification d'affaire ou de procedure enregistre avec l'evenement. Identifiants 1 338 xxx. La PC 1338001 (client en compte MPCCPT : non facturee) a une
--    affaire, 1338101, et deux parties. L38DEP depose sur une INSTANCE (categorie S5C : serie et certificat de PROC_DEP.sql) ; L38LET ecrit au demandeur et au defendeur ; L38PRO, evenement de la PROCEDURE,
--    ecrit a la PC (source PROC_COLL, comme la demande de provision PROVPC) ; L38ART porte un article par demandeur (« D », GetNombreArticles).
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_LIBELLE') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_LIBELLE varchar(255) NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_ETAT') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_ETAT varchar(1) NULL;
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Type, EstComptePc, EstCompteWeb, Email) VALUES
    (1338601, 'L38CPT', '1338601', 'COMPTE DE LA PC DU LOT 38', 'C', 1, 0, NULL), (1338602, 'L38DIV', '1338602', 'ALPHA LOT 38', 'D', 0, 0, 'compta@banc.example');
INSERT INTO jeu.ClientAdresse (IdClient, LigneAdresse, CodePostal, Localite, Pays, ParDefaut) VALUES (1338602, '1 rue du banc', '38000', 'GRENOBLE', 'FRA', 1);
EXEC sp_executesql N'
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_TYPE_PC, PRCLL_ETAT_PC, PRCLL_ETAT_INFO, PRCLL_DATE_CREATION, PRCLL_DATE_OUVERTURE, PRCLL_FORFAIT_FACTURE,
    PRCLL_ID_CLIEN, PRCLL_ID_ADRBS, PRCLL_ID_RPRTR, PRCLL_COMPTEUR_MAJ, PRCLL_INSCRIT_REGISTRE_METIER, PRCLL_EXTERIEUR, PRCLL_NUMERO_SOURCE) VALUES
    (1338001, ''2027P38001'', ''PROCEDURE DU LOT 38'', ''1'', ''1'', ''1'', ''20260301'', ''20260305'', 0, 1338601, 1, 1, 1, 0, 0, ''L38-PC'');
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_ID_PRCLL, INSTN_TYPE_INSTANCE, INSTN_CODE_AFFAIRE, INSTN_CODE_ACTE_PROCE, INSTN_DATE_ACTE, INSTN_DATE_SAISINE_GREFFE, INSTN_NUMERO_SOURCE) VALUES
    (1338101, ''2027J38101'', ''ALPHA LOT 38 # BETA LOT 38'', 1338001, ''07'', ''CT12'', ''R12'', ''20260402'', ''20260403'', ''L38-INS'');
INSERT INTO jeu.PartieNommeeV2 (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_QUALIF_PARTIE, PRT_NUMERO_SOURCE) VALUES
    (1338301, 1338101, 1, ''PM'', ''ALPHA LOT 38'', ''D'', ''L38-D''), (1338302, 1338101, 2, ''PM'', ''BETA LOT 38'', ''F'', ''L38-F'');
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_DEPOT, R_CODEEVEPRO_CATEGORIE_DEPOT_INS, R_CODEEVEPRO_UTILISABLE_SAISIE) VALUES
    (''L38DEP'', ''Signification du lot 38'', ''1'', 1, ''S5C'', 1), (''L38LET'', ''Convocation du lot 38'', ''1'', 0, NULL, 1), (''L38PRO'', ''Appel de provision du lot 38'', ''1'', 0, NULL, 1),
    (''L38ART'', ''Acte du lot 38 par demandeur'', ''1'', 0, NULL, 1), (''L24CR25'', ''Acte du lot 24 par créances'', ''1'', 0, NULL, 1);
INSERT INTO pcol.TypeEvenement (Code, EstActif) SELECT t.c, 0 FROM (VALUES (''L38ART''), (''L24CR25'')) AS t (c) WHERE NOT EXISTS (SELECT 1 FROM pcol.TypeEvenement AS x WHERE x.Code = t.c);
SET IDENTITY_INSERT fac.ArticleParEvenement ON;
INSERT INTO fac.ArticleParEvenement (Id, TypeEvenement, CodeArticle, Famille, Nombre, Ordre) VALUES (1338001, ''L38ART'', ''26-23'', ''I'', ''D'', 1), (1338002, ''L24CR25'', ''26-23'', ''I'', ''1+CR25'', 1);
SET IDENTITY_INSERT fac.ArticleParEvenement OFF;
INSERT INTO jeu.ChiffresProcedureV2 (CHFPC_ID_CHFFP, CHFPC_ID_PRCLL, CHFPC_NB_CREANCES) VALUES (1338001, 1338001, 30);
INSERT INTO jeu.EditionParEvenementV2 (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI) VALUES
    (1338001, ''L38LET'', ''I'', ''L38LTR'', ''D,LS;F,LS''), (1338002, ''L38PRO'', ''P'', ''L38PRV'', ''PC,LS'');
INSERT INTO jeu.ParametreEditionV2 (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_CODE_MAQUETTE, PRMED_CODE_PROCESSUS, PRMED_TYPE_GENERATION) VALUES
    (''L38LTR'', ''Convocation du lot 38'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="3801_L38LTR" CODE_PROCESSUS="EDIT_EPI" IMPRESSION="1" LIBELLE_DOCUMENT="Convocation du lot 38" TYPE_GENERATION="FUSION_RIG" />'', ''3801_L38LTR'', ''EDIT_EPI'', ''FUSION_RIG''),
    (''L38PRV'', ''Provision du lot 38'', ''<PARAMETRES CODE_ENTITE_SOURCE="PROC_COLL" CODE_MAQUETTE="3801_L38PRV" CODE_PROCESSUS="EDIT_PC" IMPRESSION="1" LIBELLE_DOCUMENT="Provision du lot 38" TYPE_GENERATION="FUSION_RIG" />'', ''3801_L38PRV'', ''EDIT_PC'', ''FUSION_RIG'');
IF NOT EXISTS (SELECT 1 FROM jeu.ParametreEditionV2 WHERE PRMED_CODE = ''CODE_BARRE'')
    INSERT INTO jeu.ParametreEditionV2 (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_CODE_MAQUETTE, PRMED_CODE_PROCESSUS, PRMED_TYPE_GENERATION) VALUES
    (''CODE_BARRE'', ''Code barre'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="3801_CODE_BARRE" CODE_PROCESSUS="EDIT_EPI" IMPRESSION="1" LIBELLE_DOCUMENT="Code barre" TYPE_GENERATION="FUSION_RIG" />'', ''3801_CODE_BARRE'', ''EDIT_EPI'', ''FUSION_RIG'');
INSERT INTO jeu.ParametreEditionV2 (PRMED_CODE, PRMED_LIBELLE, PRMED_CODE_MAQUETTE, PRMED_CODE_PROCESSUS, PRMED_TYPE_GENERATION)
    SELECT ''DEPOT_INS'', ''certificat de dépôt'', ''3801_DEPOT_INS'', ''EDIT_DEPOT'', ''FUSION_RIG'' WHERE NOT EXISTS (SELECT 1 FROM jeu.ParametreEditionV2 WHERE PRMED_CODE = ''DEPOT_INS'');
INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_ID_ENTITE, VGIDX_TYPE_ENTITE, VGIDX_NATURE_DOC, VGIDX_DATE_RECEPTION, VGIDX_LIBELLE, VGIDX_ETAT) VALUES
    (1338901, 1338101, ''INSTANCE'', ''REQ'', ''20260403'', ''2027J38101-REQUETE'', ''V''), (1338902, 1338001, ''PROCEDURE_COLLECTIVE'', ''DCP'', ''20260305'', ''2027P38001-DCP'', ''V''),
    (1338903, 1200001, ''INSTANCE'', ''REQ'', ''20260110'', ''2026J12001-REQUETE'', ''V'');';
