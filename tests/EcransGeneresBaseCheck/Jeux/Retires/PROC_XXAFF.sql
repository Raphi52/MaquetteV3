-- Jeu de LecteurSuppressionInstance et EcrivainSuppressionInstance (« Supprimer une instance », PROC_XXAFF), lot 4 du plan
-- « RIG v3 100 % fonctionnel » (plan-676a4b19). Identifiants 14xx xxx. Tables aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de
-- SQL-DEV\DEV, lu le 26/11/2026), creees si absentes (seules les colonnes lues ou ecrites), completees sinon ; lignes par
-- sp_executesql. La liste montre aussi les instances des autres jeux dont le type est dans la recherche de XXAFF (dont celles
-- de PROC_JOIN.sql) ; PROC_XXAFF.attendu dit pourquoi chacune est bloquee ou non.
-- Le compteur JRMDE 2026 (num.Compteur, la V3 de NUMERO_METIER) : structure « ALC » (annee sur 4, lettre M, chrono sur 5) --
-- dbo.VerifTypeMetier le lit.
-- Les instances JRMDE (code MDE14 de PROC_JOIN.sql), hors de « Instance judiciaire » :
--   1400351 XXAFF ALPHA : supprimable (le jumeau accepte de chaque refus), avec une ligne dans chaque table que DeleteCascade
--           efface (Instance.cs:4237-4670) -- sauf PARTIE, DILIGENCE_RCS, RELANCE_RCS, DEMAT_*, WEB_DEMANDE, qu'un autre ecran
--           liste en entier -- son dossier judiciaire (sans autre instance) et trois demandes 2J (validee ; facturee ; liee a une
--           PC) ; deux correspondances Oracle (RIG v2 n'efface que la premiere) ;
--   1400352 XXAFF BETA : un document en GED (VIDIGED_INDEX, type INSTANCE) -> bloquee ;
--   1400353 XXAFF GAMMA : une decision au repertoire sans document, une facture et une provision sur son affaire -> bloquee ;
--   1400354 XXAFF DELTA : tenue par une demande en cours sur 2J -> verrouillee ;
--   1400355 XXAFF EPSILON : role 2025, saisie en 2026 -> annee incoherente ;
--   1400356 XXAFF ZETA : role « 2026X... » (lettre X, la structure attend M) -> numero non conforme ;
--   1400357 XXAFF ETA : une decision dont le jugement a un document (REDA) et sa mesure -> bloquee.
IF OBJECT_ID(N'v2.VIDIGED_INDEX') IS NULL
    CREATE TABLE v2.VIDIGED_INDEX (VGIDX_ID_VGIDX int NOT NULL PRIMARY KEY, VGIDX_ID_ENTITE int NULL, VGIDX_TYPE_ENTITE varchar(50) NULL, VGIDX_ID_DCJDC int NULL);
IF OBJECT_ID(N'v2.DOCUMENT_DOSSIER') IS NULL
    CREATE TABLE v2.DOCUMENT_DOSSIER (DCMDS_ID_DCMDS int NOT NULL PRIMARY KEY, DCMDS_VALEUR_ID_METIER int NULL);
IF OBJECT_ID(N'v2.OODRIVE_DOCUMENT_SIGNE') IS NULL
    CREATE TABLE v2.OODRIVE_DOCUMENT_SIGNE (OODDS_ID_OODDS int NOT NULL PRIMARY KEY, OODDS_ID_DCJDC int NULL, OODDS_ID_INSTN int NULL);
IF OBJECT_ID(N'v2.CORRESP_ORACLE_RIG') IS NULL
    CREATE TABLE v2.CORRESP_ORACLE_RIG (ORARI_ID_ORARI int NOT NULL PRIMARY KEY, ORARI_ID_RIG int NULL);
IF OBJECT_ID(N'v2.DESTINATAIRES_EDITIONS_LOT2') IS NULL
    CREATE TABLE v2.DESTINATAIRES_EDITIONS_LOT2 (DESED_ID_DESED int NOT NULL PRIMARY KEY, DESED_ID_INSTN int NULL);
IF OBJECT_ID(N'v2.DEMEURE_RCS') IS NULL
    CREATE TABLE v2.DEMEURE_RCS (DEMRCS_ID_DEMRCS int NOT NULL PRIMARY KEY, DEMRCS_ID_INSTN int NULL);
IF OBJECT_ID(N'v2.SITE_LOCAL_RETOUR_AUDIENCE') IS NULL
    CREATE TABLE v2.SITE_LOCAL_RETOUR_AUDIENCE (SLRAU_ID_SLRAU int NOT NULL PRIMARY KEY, SLRAU_ID_INSTN int NOT NULL);
IF OBJECT_ID(N'v2.VIDIGED_DJ') IS NULL
    CREATE TABLE v2.VIDIGED_DJ (VGDDJ_ID_VGDDJ int NOT NULL PRIMARY KEY, VGDDJ_GUID_DOCUMENT varchar(50) NULL, VGDDJ_ID_DCJDC int NULL, VGDDJ_NUM_ORDRE int NULL, VGDDJ_ID_INSTN int NOT NULL);
-- Les tables de la cascade que d'autres jeux ont deja posees avec leurs seules colonnes : la colonne qui les relie a l'instance
-- (la base V3 du greffe, copie de RIG_DEV, les a toutes).
IF OBJECT_ID(N'v2.DEMAT_TRIBUNAL_DIGITAL_CREFO') IS NOT NULL AND COL_LENGTH('v2.DEMAT_TRIBUNAL_DIGITAL_CREFO', 'DTDCREFO_ID_INSTN') IS NULL
    ALTER TABLE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO ADD DTDCREFO_ID_INSTN int NULL;
IF OBJECT_ID(N'v2.DEMAT_TRIBUNAL_DIGITAL_CREFO') IS NOT NULL AND COL_LENGTH('v2.DEMAT_TRIBUNAL_DIGITAL_CREFO', 'DTDCREFO_MOTIF_REJET') IS NULL
    ALTER TABLE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO ADD DTDCREFO_MOTIF_REJET varchar(300) NULL;
IF OBJECT_ID(N'v2.DEMAT_RPJC_ENR') IS NOT NULL AND COL_LENGTH('v2.DEMAT_RPJC_ENR', 'RPJCE_ID_INSTN') IS NULL ALTER TABLE v2.DEMAT_RPJC_ENR ADD RPJCE_ID_INSTN int NULL;
IF OBJECT_ID(N'v2.WEB_DEMANDE') IS NOT NULL AND COL_LENGTH('v2.WEB_DEMANDE', 'WDMND_ID_INSTN') IS NULL ALTER TABLE v2.WEB_DEMANDE ADD WDMND_ID_INSTN int NULL;
IF OBJECT_ID(N'v2.RELANCE_RCS') IS NOT NULL AND COL_LENGTH('v2.RELANCE_RCS', 'RLCRC_ID_INSTN') IS NULL ALTER TABLE v2.RELANCE_RCS ADD RLCRC_ID_INSTN int NULL;
IF OBJECT_ID(N'v2.RELANCE_RCS') IS NOT NULL AND COL_LENGTH('v2.RELANCE_RCS', 'RLCRC_TYPE_RELANCE') IS NULL ALTER TABLE v2.RELANCE_RCS ADD RLCRC_TYPE_RELANCE varchar(16) NULL;
IF OBJECT_ID(N'v2.DILIGENCE_RCS') IS NOT NULL AND COL_LENGTH('v2.DILIGENCE_RCS', 'DLGRC_ETAT_RELANCE') IS NULL ALTER TABLE v2.DILIGENCE_RCS ADD DLGRC_ETAT_RELANCE varchar(1) NULL;

EXEC sp_executesql N'
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono) VALUES (''JRMDE'', 2026, ''ALC'', 4, ''M'', 5);
INSERT INTO jeu.DossierJudiciaireV2 (DSJUD_ID_DSJUD, DSJUD_NUM_DOSSIER, DSJUD_NOM_DOSSIER) VALUES (1400451, ''26DJ14451'', ''DOSSIER XXAFF ALPHA'');
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_DATE_SAISINE_GREFFE, INSTN_NUM_REP_GENERAL,
    INSTN_ID_DSJUD, INSTN_ID_AFFRE, INSTN_TOP_EXPERIAN) VALUES
    (1400351, ''2026M14351'', ''XXAFF ALPHA'', ''MDE14'', ''20260302'', ''RG14351'', 1400451, 1400351, 0),
    (1400352, ''2026M14352'', ''XXAFF BETA'', ''MDE14'', ''20260302'', NULL, NULL, 1400352, 0),
    (1400353, ''2026M14353'', ''XXAFF GAMMA'', ''MDE14'', ''20260303'', NULL, NULL, 1400853, 0),
    (1400354, ''2026M14354'', ''XXAFF DELTA'', ''MDE14'', ''20260304'', NULL, NULL, 1400354, 0),
    (1400355, ''2025M14355'', ''XXAFF EPSILON'', ''MDE14'', ''20260305'', NULL, NULL, 1400355, 0),
    (1400356, ''2026X14356'', ''XXAFF ZETA'', ''MDE14'', ''20260306'', NULL, NULL, 1400356, 0),
    (1400357, ''2026M14357'', ''XXAFF ETA'', ''MDE14'', ''20260307'', NULL, NULL, 1400357, 0);
-- 1400351 : une ligne par table de la cascade. La decision 1400363 n''a pas de type (hors de ListeDecisionJudiciaire : elle ne
-- bloque pas, DeleteCascade l''efface quand meme), avec sa voie de recours, son document signe (lien mis a NULL) et sa mesure.
INSERT INTO jeu.EtapeCalendrierV2 (ETPCA_ID_ETPCA, ETPCA_ID_INSTN) VALUES (1400361, 1400351);
-- L''appel vise son audience (cle etrangere depuis PCOL-001) : une audience du jeu, 1400360.
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, DateAudience, TypeAudience) VALUES (1400360, ''20260301'', ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement) VALUES (1400362, 1400351, 1, 1400360, ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_TYPE_DECISION, DCJDC_NUM_REPERTOIRE) VALUES
    (1400363, 1400351, 1, NULL, NULL), (1400394, 1400353, 1, ''ORD'', ''R14394''), (1400395, 1400357, 1, ''ORD'', NULL);
INSERT INTO jeu.VoieRecoursV2 (VRCRS_ID_VRCRS, VRCRS_ID_DCJDC) VALUES (1400364, 1400363);
INSERT INTO v2.OODRIVE_DOCUMENT_SIGNE (OODDS_ID_OODDS, OODDS_ID_DCJDC, OODDS_ID_INSTN) VALUES (1400365, 1400363, NULL);
INSERT INTO jeu.MesureV2 (MSINS_ID_MSINS, MSINS_ID_INSTN, MSINS_ID_DCJDC, MSINS_NUM_MESURE) VALUES
    (1400366, 1400351, 1400363, ''M14366''), (1400397, 1400357, 1400395, ''M14397'');
INSERT INTO jeu.NoteV2 (NTPRC_ID_NTPRC, NTPRC_ID_INSTN) VALUES (1400367, 1400351);
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_CODE_EVE_PRO) VALUES (1400368, 1400351, ''EV14'');
INSERT INTO jeu.ChefDemandeV2 (CHFDM_ID_CHFDM, CHFDM_ID_INSTN) VALUES (1400369, 1400351);
INSERT INTO jeu.ChefDecisionV2 (CHDCS_ID_CHFDC, CHDCS_ID_CHFDM) VALUES (1400370, 1400369);
INSERT INTO v2.CORRESP_ORACLE_RIG (ORARI_ID_ORARI, ORARI_ID_RIG) VALUES (1400371, 1400351), (1400372, 1400351);
INSERT INTO v2.DESTINATAIRES_EDITIONS_LOT2 (DESED_ID_DESED, DESED_ID_INSTN) VALUES (1400373, 1400351);
INSERT INTO v2.DEMEURE_RCS (DEMRCS_ID_DEMRCS, DEMRCS_ID_INSTN) VALUES (1400374, 1400351);
INSERT INTO jeu.ReponseDefendeurV2 (RPNDF_ID_RPNDF, RPNDF_ID_INSTN) VALUES (1400375, 1400351);
INSERT INTO v2.SITE_LOCAL_RETOUR_AUDIENCE (SLRAU_ID_SLRAU, SLRAU_ID_INSTN) VALUES (1400378, 1400351);
INSERT INTO v2.VIDIGED_DJ (VGDDJ_ID_VGDDJ, VGDDJ_ID_INSTN) VALUES (1400379, 1400351);
INSERT INTO jeu.InstanceMagistratV2 (JUGIN_ID_JUGIN, JUGIN_ID_INSTN, JUGIN_ID_JUG) VALUES (1400380, 1400351, 1400501);
-- Les demandes de 1400351 (sequenceur 2J) : 1400381 validee -> « Supprimée » ; 1400382 facturee -> gardee ; 1400383 liee aussi a
-- une PC (2P) -> gardee. Toutes renommees et sans le role (Instance.cs:4590-4619). 1400384 : la demande EN COURS qui tient 1400354.
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, Nom, Numeros, NomAgent) VALUES
    (1400381, ''26014000381'', ''V'', ''MJUD'', 0, ''Demande alpha'', ''2026M14351 RG14351'', ''M. BANC''),
    (1400382, ''26014000382'', ''V'', ''MJUD'', 0, ''Demande facturée'', ''2026M14351'', ''M. BANC''),
    (1400383, ''26014000383'', ''V'', ''XXAFF'', 0, ''Demande PC'', ''2026M14351'', ''M. BANC''),
    (1400384, ''26014000384'', ''Q'', ''MJUD'', 1, NULL, NULL, ''M. AUTRE BANC'');
INSERT INTO jeu.DemandeObjet (IdObjet, IdDemande, Nature, Valeur) VALUES
    (1400385, 1400381, ''Instance'', ''1400351''), (1400386, 1400382, ''Instance'', ''1400351''), (1400387, 1400383, ''Instance'', ''1400351''),
    (1400388, 1400383, ''Procedure'', ''1400111''), (1400389, 1400384, ''Instance'', ''1400354'');
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande) VALUES (''F14382'', ''26014000382'');
-- 1400352 : un document en GED ; 1400353 : facture et provision sur son affaire 1400853 (PROC_LIBAFFAIRE.sql) ; 1400357 : un
-- document du dossier sur sa decision 1400395.
INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_ID_ENTITE, VGIDX_TYPE_ENTITE, VGIDX_ID_DCJDC) VALUES (1400391, 1400352, ''INSTANCE'', NULL);
INSERT INTO jeu.LigneFacture (Id, IdAffaire, MontantTtc) VALUES (1400392, 1400853, 120);
-- 1400351 : une ligne de facture sans montant la nomme (fac.LigneFacture.IdInstance) : gardee, sans le lien.
INSERT INTO jeu.LigneFacture (Id, IdInstance, MontantTtc) VALUES (1400398, 1400351, 0);
INSERT INTO jeu.Ventilation (Id, IdAffaire, Montant) VALUES (1400393, 1400853, 50);
INSERT INTO v2.DOCUMENT_DOSSIER (DCMDS_ID_DCMDS, DCMDS_VALEUR_ID_METIER) VALUES (1400396, 1400395);';
