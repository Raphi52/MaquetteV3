-- « Modification d'une société » (PROC_MB1, processus MB1 de RIG v2) : les demandes MB1 du greffe 9201 (lot 32 du plan-0b5d53ce, 07/12/2026).
-- Lues par LecteurModificationRcs.cs, ecrites par EcrivainModificationRcs.cs (PROC_MB1.gestes : les refus ; Apres/PROC_MB1.gestes : les
-- validations et les decisions, qui facturent ou numerotent). Identifiants 3 20x xxx. Les tables sont celles de PROC_DAS, PROC_DBE_INJ,
-- PROC_DCA et PROC_IMMAT (joues avant) ; les colonnes qui manquent au banc sont ajoutees aux types de RIG_DEV (SQL-DEV\DEV, 07/12/2026).
-- Le dossier modifie : 3201001 « MB1 ALPHA DISTRIBUTION », SAS, 2020 B 03201, B1 ; siege et etablissement principal au 1 rue de l'Ancien
-- Siege 38000 GRENOBLE ; dirigeants PRPM MARTIN Paul et DG DURAND Julie ; capital 10 000 EUR. Le dossier 3201002 est un B2 (refus).
-- Les demandes (une ligne de l'ecran chacune, sauf la supprimee) :
--   3201001 D2632001001  Q  guichet unique J00263200001, dossier 3201001, action 3201001  -- DSTE (Apres)
--   3201002 D2632001002  Q  guichet unique J00263200002, dossier 3201001, action 3201002  -- TSSEP (Apres)
--   3201003 D2632001003  A  guichet, dossier 3201001, sans action                       -- CAPI (Apres)
--   3201004 D2632001004  V  dossier 3201001                                              -- « Modifiée » ; refus « déjà validée »
--   3201005 D2632001005  O  dossier 3201001                                              -- « Refusée »
--   3201006 D2632001006  N  dossier 3201001                                              -- « Réclamation »
--   3201007 D2632001007  X  supprimee                                                    -- pas de ligne (filtre)
--   3201008 D2632001008  I  sans dossier                                                 -- « En cours », marche 0 seule
--   3201009 D2632001009  A  dossier 3201002 (B2)                                         -- refus « type B2 »
--   3201010 D2632001010  A  dossier 3201001                                              -- reclamee puis refusee (Apres)
-- Lot 44 (09/12/2026) : DOMID, CESM et DISS. Le dossier 3200901 « MB1 DELTA SERVICES », SARL, 2022 B 03203, B1 ; siege et etablissement
-- principal au 7 avenue des Liquidations 38000 GRENOBLE ; gerant LEROY Marc ; capital 5 000 EUR. Ids SOUS ceux deja semes (3200 9xx) : les
-- compteurs des autres jeux ne bougent pas. Les demandes :
--   3200911 D2632000911  A  guichet, dossier 3201001, sans action                       -- DOMID de MARTIN Paul (Apres)
--   3200912 D2632000912  Q  guichet unique J00263200912, dossier 3200901, action 3200901 -- CESM + DISS + DSTE (Apres)
-- Lot 44 (10/12/2026) : DENO. La demande :
--   3200913 D2632000913  A  guichet, dossier 3201001, sans action                       -- DENO : « ALPHA DISTRIBUTION GROUPE » (Apres, en dernier)
-- Lot 44 (11/12/2026) : l'annonce d'une societe DISPENSEE de publication (ULT_GESTBTNBOD.cs:41-78). Le dossier 3200921 « MB1 EPSILON
-- UNIPERSONNELLE », SARL, 2022 B 03204, B1, INSCRIT_PM.BODACC_PUBLIER 6 (associe unique dirigeant, comme la CESM D2607601747 de RIG_DEV) ;
-- siege et etablissement principal au 15 rue des Associes 38100 GRENOBLE ; capital 1 000 EUR. Sans demande a lui : les « Verifier » de
-- PROC_MB1.gestes le saisissent sur la demande D2632001008 (I, sans dossier) ; rien n'est ecrit, la liste ne change pas. De meme le dossier
-- 3200931 « MB1 ZETA NON PUBLIEE », SAS, 2022 B 03205, BODACC_PUBLIER 0 (« jamais », IsPubliable de ULT_GERBODIMR.cls:4131-4138).
-- Les inscrits PM 3201001 et 3200901 portent BODACC_PUBLIER 1 (« toujours » : la case de l'agent decide), comme les 1 041 MB1 « pas 6 »
-- de RIG_DEV (lot44-bodacc6.txt, R2 et R3 : aucune autre valeur).

-- ---------------------------------------------------------------- LES COLONNES (types de RIG_DEV)
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_PRENOMS_ETAT_CIVIL') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_PRENOMS_ETAT_CIVIL varchar(100) NULL;
IF COL_LENGTH('v2.DIRIGEANT', 'DRGNT_SUPPRIM_DATE_FIN') IS NULL ALTER TABLE v2.DIRIGEANT ADD DRGNT_SUPPRIM_DATE_FIN datetime NULL;
IF COL_LENGTH('v2.DIRIGEANT', 'DRGNT_DATE_ENTREE') IS NULL ALTER TABLE v2.DIRIGEANT ADD DRGNT_DATE_ENTREE datetime NULL;
IF COL_LENGTH('v2.DIRIGEANT', 'DRGNT_NUM_INFOGREFFE') IS NULL ALTER TABLE v2.DIRIGEANT ADD DRGNT_NUM_INFOGREFFE int NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_SUPPRIM_DATE_FIN') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_SUPPRIM_DATE_FIN datetime NULL;
IF COL_LENGTH('v2.CAPITAL', 'CPTL_VARIABLE') IS NULL ALTER TABLE v2.CAPITAL ADD CPTL_VARIABLE bit NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_DESCRIPTIF') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_DESCRIPTIF varchar(max) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_MONTANT') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_MONTANT money NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_MONNAIE') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_MONNAIE varchar(3) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_ID_ADRBS_SP') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_ID_ADRBS_SP int NULL;
-- Lot 44 : le dirigeant modifie (DOMID « M », changement de fonction « F » / « Z »), l'etablissement ferme par une cessation, l'inscrit PM
-- dissous, la mention diffusable selon son code (CODE_MENTION), les journaux d'annonces legales (types de RIG_DEV).
IF COL_LENGTH('v2.DIRIGEANT', 'DRGNT_ANC_FONCTION_DIRIGEANT') IS NULL ALTER TABLE v2.DIRIGEANT ADD DRGNT_ANC_FONCTION_DIRIGEANT varchar(5) NULL;
IF COL_LENGTH('v2.DIRIGEANT', 'DRGNT_DATE_EFFET_MODIF') IS NULL ALTER TABLE v2.DIRIGEANT ADD DRGNT_DATE_EFFET_MODIF datetime NULL;
IF COL_LENGTH('v2.DIRIGEANT', 'DRGNT_MODIF_DIRIGEANT_CFE') IS NULL ALTER TABLE v2.DIRIGEANT ADD DRGNT_MODIF_DIRIGEANT_CFE varchar(5) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_ID_ACTRC_FIN') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_ID_ACTRC_FIN int NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_ETAT_ETBLS_CFE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_ETAT_ETBLS_CFE varchar(5) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_DESTINATION_ETBLS_CFE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_DESTINATION_ETBLS_CFE varchar(5) NULL;
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_DATE_DISSOLUTION') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_DATE_DISSOLUTION datetime NULL;
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_DATE_FORMALITE_DISSOLUTION') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_DATE_FORMALITE_DISSOLUTION datetime NULL;
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_JOURNAL_ANNONCES') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_JOURNAL_ANNONCES varchar(5) NULL;
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_DISSO_JAL_DATE') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_DISSO_JAL_DATE datetime NULL;
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_LIEU_LIQUIDATION_CFE') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_LIEU_LIQUIDATION_CFE varchar(5) NULL;
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_ID_ADRBS') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_ID_ADRBS int NULL;
-- DENO : l'ancienne dénomination de l'inscrit PM (INSCRIT_PM.INSPM_DENOMINATION_USAGE_ANC, varchar(max) dans RIG_DEV).
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_DENOMINATION_USAGE_ANC') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_DENOMINATION_USAGE_ANC varchar(max) NULL;
IF OBJECT_ID(N'v2.JOURNAL_ANNONCES') IS NULL
    CREATE TABLE v2.JOURNAL_ANNONCES (R_JOURNALANN_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_JOURNALANN_LIBELLE_ECRAN varchar(35) NOT NULL);
-- La dispense de publication (ULT_GESTBTNBOD.cs:41-78) : INSCRIT_PM.INSPM_BODACC_PUBLIER (tinyint dans RIG_DEV ; PROC_IMMAT.sql l'ajoute
-- avant, en varchar(1)) et CODE_EVENEMENT_RCS.R_CODEEVENEM_BODACC_ASSOCIE_UNIQUE (bit, defaut 0, RigDatabase\dbo\Tables\CODE_EVENEMENT_RCS.sql:106).
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_BODACC_PUBLIER') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_BODACC_PUBLIER tinyint NULL;

-- Lot 56 (12/12/2026) : les actes deposes d'une MB1 (2RACT, ACTE_DEPOSE). Les pieces, au libelle developpe de RIG_DEV (ABREGE_PIECE :
-- DASU garde ses deux blancs de fin, d'ou « Décision(s) de l'associé unique   du 08/09/2025 » du depot A2025/012461) ; les colonnes de
-- ACTE_DEPOSE que l'ecrivain pose, aux types de RIG_DEV (RigDatabase\dbo\Tables\ACTE_DEPOSE.sql), si les jeux d'avant ne les ont pas.
IF NOT EXISTS (SELECT 1 FROM rcs.TypeActe WHERE Code = 'STMJ')
    INSERT INTO rcs.TypeActe (Code, LibelleDeveloppe) VALUES ('STMJ', N'Statuts mis à jour');
IF NOT EXISTS (SELECT 1 FROM rcs.TypeActe WHERE Code = 'DASU')
    INSERT INTO rcs.TypeActe (Code, LibelleDeveloppe) VALUES ('DASU', N'Décision(s) de l''associé unique  ');
-- Lot 56 (14/12/2026) : le passage CFE d'une demande du guichet (PassageCfeV2.cs), joue par les MB1 et l'immatriculation (Apres). Les tables et
-- colonnes que l'ecrivain pose, aux types de RIG_DEV (RigDatabase\dbo\Tables\PASSAGE_CFE.sql, INFO_CFE.sql) ; memes definitions que
-- PROC_RNSURVDEMAT.sql, joue apres celui-ci (ses CREATE sont gardes, ses colonnes ajoutees si elles manquent). La serie LIAI du greffe et son
-- code de liaison G9201 sont ceux de PROC_RNSURVDEMAT.sql : ses controles lisent la liaison par son debut (LIKE 'G9201%').
IF OBJECT_ID(N'v2.INFO_CFE') IS NULL
    CREATE TABLE v2.INFO_CFE (INFCF_ID_INFCF int NOT NULL PRIMARY KEY, INFCF_SIGNAL_INCOMPLET bit NOT NULL, INFCF_NON_DIFFUSION_PUBLIC bit NOT NULL,
        INFCF_SIGNATAIRE varchar(120) NULL, INFCF_DATE_SIGNATURE datetime NULL, INFCF_ID_ADRBS_SIGNATAIRE int NULL,
        INFCF_DENOMINATION_CORRESPONDANCE varchar(100) NULL, INFCF_ID_ADRBS_CORRESPONDANCE int NULL);
IF COL_LENGTH('v2.INFO_CFE', 'INFCF_QUALITE_SIGNATAIRE') IS NULL ALTER TABLE v2.INFO_CFE ADD INFCF_QUALITE_SIGNATAIRE varchar(20) NULL;
IF COL_LENGTH('v2.INFO_CFE', 'INFCF_LIEU_SIGNATURE') IS NULL ALTER TABLE v2.INFO_CFE ADD INFCF_LIEU_SIGNATURE varchar(32) NULL;
IF COL_LENGTH('v2.INFO_CFE', 'INFCF_REPRSENTANT_LEGAL') IS NULL ALTER TABLE v2.INFO_CFE ADD INFCF_REPRSENTANT_LEGAL bit NULL;
IF COL_LENGTH('v2.INFO_CFE', 'INFCF_MANDATAIRE') IS NULL ALTER TABLE v2.INFO_CFE ADD INFCF_MANDATAIRE bit NULL;
IF COL_LENGTH('v2.INFO_CFE', 'INFCF_AUTRE_PERSONNE') IS NULL ALTER TABLE v2.INFO_CFE ADD INFCF_AUTRE_PERSONNE bit NULL;
IF COL_LENGTH('v2.INFO_CFE', 'INFCF_LE_DECLARANT') IS NULL ALTER TABLE v2.INFO_CFE ADD INFCF_LE_DECLARANT bit NULL;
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
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_RM') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_RM bit NULL;
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_CCI') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_CCI bit NULL;
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_CA') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_CA bit NULL;
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'LIAI' AND Annee = YEAR(GETDATE()))
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, CodeGreffe, Debut) VALUES ('LIAI', YEAR(GETDATE()), 'LGACK', 1, 'G', 5, '9201', 1);
IF NOT EXISTS (SELECT 1 FROM num.CodeLiaison WHERE Code = 'G9201') INSERT INTO num.CodeLiaison (Code) VALUES ('G9201');

-- ---------------------------------------------------------------- LES DONNEES
EXEC sp_executesql N'
-- Les evenements RCS de RIG_DEV (CODE_EVENEMENT_RCS : libelle developpe, objet du depot, type BODACC B0003 categorie MODIF) et le type
-- BODACC B0003 au tarif 3 (116 EUR, la taxe 833 « TAXES BODACC (Modification Société) »).
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie, LibelleEdition, CodeInpi)
SELECT v.c, NULL, ''1'', ''1'' FROM (VALUES (''DSTE''), (''TSSEP''), (''CAPI'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre AS x WHERE x.Code = v.c);
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccMorale = ''B0003'', CategorieBodaccMorale = ''MODIF'', EstObjetDepot = 1,
    LibelleDeveloppe = CASE Code WHEN ''DSTE'' THEN ''Modification relative aux dirigeants d''''une société''
                                                             WHEN ''TSSEP'' THEN ''Transfert siège social et établissement principal''
                                                             ELSE ''Décision sur la modification du capital social'' END
WHERE Code IN (''DSTE'', ''TSSEP'', ''CAPI'');
IF NOT EXISTS (SELECT 1 FROM v2.CODE_TARIF_BODACC WHERE R_CODETARIFB_VALEUR = ''3'')
    INSERT INTO v2.CODE_TARIF_BODACC (R_CODETARIFB_VALEUR, R_CODETARIFB_LIBELLE_ECRAN, R_CODETARIFB_MONTANT, R_CODETARIFB_MONNAIE) VALUES (''3'', ''Modification'', 116.00, ''EUR'');
IF NOT EXISTS (SELECT 1 FROM v2.TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = ''B0003'')
    INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS) VALUES (''B0003'', ''3'');

-- Lot 44 : DOMID (pas objet du depot, pas de type BODACC), CESM (pas objet du depot) et DISS, aux valeurs de RIG_DEV ; leurs mentions
-- (CODE_MENTION : type O, diffusables au Kbis CESM, DISS, TSSEP ; a l''historique toutes) ; les journaux AF.FR et INFO ; les fonctions GERAN et LIQ.
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie, LibelleEdition, CodeInpi)
SELECT v.c, NULL, ''1'', ''1'' FROM (VALUES (''DOMID''), (''CESM''), (''DISS'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre AS x WHERE x.Code = v.c);
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccMorale = NULL, CategorieBodaccMorale = NULL, EstObjetDepot = 0,
    LibelleDeveloppe = ''Modification adresse personnelle dirigeant'' WHERE Code = ''DOMID'';
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccMorale = ''B0003'', CategorieBodaccMorale = ''MODIF'', EstObjetDepot = 0,
    LibelleDeveloppe = ''Cessation totale d''''activité sans disparition de la personne morale'' WHERE Code = ''CESM'';
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccMorale = ''B0003'', CategorieBodaccMorale = ''MODIF'', EstObjetDepot = 1,
    LibelleDeveloppe = ''Dissolution de la personne morale'' WHERE Code = ''DISS'';
INSERT INTO rcs.TypeMention (Code, Nature, LibelleEdition, LibelleDeveloppe, AgregatInfogreffe)
SELECT v.c, ''O'', ''1'', ''1'', ''1'' FROM (VALUES (''DSTE''), (''TSSEP''), (''CAPI''), (''DOMID''), (''CESM''), (''DISS'')) AS v (c)
WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention AS x WHERE x.Code = v.c);
UPDATE rcs.TypeMention SET EstDiffusableKbis = CASE WHEN Code IN (''CESM'', ''DISS'', ''TSSEP'') THEN 1 ELSE 0 END,
    EstDiffusableHistorique = 1 WHERE Code IN (''DSTE'', ''TSSEP'', ''CAPI'', ''DOMID'', ''CESM'', ''DISS'');
INSERT INTO v2.JOURNAL_ANNONCES (R_JOURNALANN_VALEUR, R_JOURNALANN_LIBELLE_ECRAN)
SELECT v.c, v.l FROM (VALUES (''AF.FR'', ''Affiches.fr''), (''INFO'', ''MESINFO/l''''essor38.fr'')) AS v (c, l)
WHERE NOT EXISTS (SELECT 1 FROM v2.JOURNAL_ANNONCES AS x WHERE x.R_JOURNALANN_VALEUR = v.c);
-- DENO, aux valeurs de RIG_DEV (lot44-deno.txt : objet du dépôt dans les 4 DENO seuls relevés, annonce B0003 MODIF, texte « Modification de
-- la dénomination de la personne morale du <date> ») ; sa mention (Kbis 0, historique 1 : D2628600015, D2604700617, D2603701519).
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie, LibelleEdition, CodeInpi)
SELECT ''DENO'', NULL, ''1'', ''1'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre AS x WHERE x.Code = ''DENO'');
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccMorale = ''B0003'', CategorieBodaccMorale = ''MODIF'', EstObjetDepot = 1,
    LibelleDeveloppe = ''Modification de la dénomination de la personne morale'' WHERE Code = ''DENO'';
INSERT INTO rcs.TypeMention (Code, Nature, EstDiffusableKbis, EstDiffusableHistorique, LibelleEdition, LibelleDeveloppe, AgregatInfogreffe)
SELECT ''DENO'', ''O'', 0, 1, ''1'', ''1'', ''1'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention AS x WHERE x.Code = ''DENO'');
IF NOT EXISTS (SELECT 1 FROM v2.FONCTION_DIRIGEANT WHERE R_FONCTIONDI_VALEUR = ''GERAN'')
    INSERT INTO v2.FONCTION_DIRIGEANT (R_FONCTIONDI_VALEUR, R_FONCTIONDI_LIBELLE_ECRAN, R_FONCTIONDI_REP_LEGAL) VALUES (''GERAN'', ''Gérant'', 1);
IF NOT EXISTS (SELECT 1 FROM v2.FONCTION_DIRIGEANT WHERE R_FONCTIONDI_VALEUR = ''LIQ'')
    INSERT INTO v2.FONCTION_DIRIGEANT (R_FONCTIONDI_VALEUR, R_FONCTIONDI_LIBELLE_ECRAN, R_FONCTIONDI_REP_LEGAL) VALUES (''LIQ'', ''Liquidateur'', 0);
UPDATE v2.FONCTION_DIRIGEANT SET R_FONCTIONDI_DEVELOPPE_EDIT = CASE R_FONCTIONDI_VALEUR WHEN ''GERAN'' THEN ''gérant'' ELSE ''liquidateur'' END
WHERE R_FONCTIONDI_VALEUR IN (''GERAN'', ''LIQ'');

-- Les articles de la facture d''une MB1 (factures 26-019364 et 26-019169 de RIG_DEV ; groupe de TVA 2300191 de PROC_ARTICLE.sql) : 26-RCMPM titre sans
-- composition, 26-44 (42,26 HT), la taxe 833 (25,62 HT dans ARTICLE comme dans RIG_DEV, facturée sans prix : sa charge B630 de 116 seule) ; 26-52 et les titres du refus sont ceux de PROC_IMMAT.sql.
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (3203101, ''26-RCMPM'', ''Modification d''''une personne morale'', 0, ''TI'', ''20260302'', ''A'', ''26-RCMPM'', 2300191),
    (3203102, ''26-44'', ''Inscriptions modificatives pour les personnes visées au numéro 1'', 42.26, ''PR'', ''20260302'', ''A'', ''26-44'', 2300191),
    (3203103, ''833'', ''TAXES BODACC (Modification Société)'', 25.62, ''PR'', ''20070203'', ''A'', ''833'', 2300191),
    (3203104, ''B630'', ''Taxe BODACC de la modification d''''une société'', 116.00, ''BO'', ''20180101'', ''A'', ''B630'', NULL);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES (3203103, 3203104, 1);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (3203401, ''21-RCMPM'', ''24-RCMPM'', ''20240501'', ''R-RCMPM'', 5), (3203402, ''24-RCMPM'', ''26-RCMPM'', ''20260302'', ''R-RCMPM'', 6),
    (3203403, ''21-44'', ''24-44'', ''20240501'', ''R-201'', 5), (3203404, ''24-44'', ''26-44'', ''20260302'', ''R-201'', 6);

-- Les adresses : le siege actuel, le domicile des dirigeants.
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES
    (3201501, ''1'', ''R'', ''de l''''Ancien Siège'', ''38000'', ''GRENOBLE'', ''FRA''),
    (3201502, ''3'', NULL, ''place des Dirigeants'', ''38100'', ''GRENOBLE'', ''FRA''),
    (3201503, ''7'', ''AV'', ''des Liquidations'', ''38000'', ''GRENOBLE'', ''FRA''),
    (3201504, ''9'', ''R'', ''du Gérant'', ''38100'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;

-- Les dossiers : 3201001 (B1, modifie) et 3201002 (B2, refuse).
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES (''PM'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
INSERT INTO ref.FormeJuridique (Code) SELECT v.c FROM (VALUES (''SARL''), (''SAS'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (3201001, ''Morale''), (3201002, ''Morale''), (3200901, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, FormeJuridique) VALUES
    (3201001, 3201001, 3201501, ''320100106'', ''PM'', N''MB1 ALPHA DISTRIBUTION'', ''SAS''),
    (3201002, 3201002, 3201501, ''320100205'', ''PM'', N''MB1 BETA SECONDAIRE'', ''SAS''),
    (3200901, 3200901, 3201503, ''320090108'', ''PM'', N''MB1 DELTA SERVICES'', ''SARL'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (3201001, 3201001, ''B1'', ''2020B03201'', ''320100106'', ''20200315'', ''C'', 0, ''20200315'', ''1'', 0, 0, 0, 0, 0),
    (3201002, 3201002, ''B2'', ''2021B03202'', ''320100205'', ''20210315'', ''C'', 0, ''20210315'', ''1'', 0, 0, 0, 0, 0),
    (3200901, 3200901, ''B1'', ''2022B03203'', ''320090108'', ''20220315'', ''C'', 0, ''20220315'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_DENOMINATION_USAGE, INSPM_FORME_JURIDIQUE_UTI, INSPM_BODACC_PUBLIER) VALUES (3201001, ''MB1 ALPHA DISTRIBUTION'', ''SAS'', 1);
INSERT INTO v2.CAPITAL (CPTL_ID_CPTL, CPTL_ID_INSPM, CPTL_MONNAIE, CPTL_MONTANT, CPTL_VARIABLE)
SELECT 3201001, pm.INSPM_ID_INSPM, ''EUR'', 10000, 0 FROM v2.INSCRIT_PM AS pm WHERE pm.INSPM_ID_DSRCS = 3201001;
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_DENOMINATION_USAGE, INSPM_FORME_JURIDIQUE_UTI, INSPM_BODACC_PUBLIER) VALUES (3200901, ''MB1 DELTA SERVICES'', ''SARL'', 1);
INSERT INTO v2.CAPITAL (CPTL_ID_CPTL, CPTL_ID_INSPM, CPTL_MONNAIE, CPTL_MONTANT, CPTL_VARIABLE)
SELECT 3200901, pm.INSPM_ID_INSPM, ''EUR'', 5000, 0 FROM v2.INSCRIT_PM AS pm WHERE pm.INSPM_ID_DSRCS = 3200901;

-- Le siege et l''etablissement principal (NIC 00011, l''activite 3201001 de l''etablissement).
INSERT INTO v2.ACTIVITE (ACTVT_ID_ACTVT, ACTVT_ID_DSRCS, ACTVT_ACTIVITE_DECLAREE, ACTVT_CODE_NAF, ACTVT_ETAT_INFO, ACTVT_PERMANENTE)
VALUES (3201001, NULL, ''Commerce de gros de fournitures'', ''4690Z'', ''1'', 1);
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME, ETBLS_NUM_ORDRE, ETBLS_NIC, ETBLS_ID_ACTVT) VALUES
    (3201001, 3201501, 3201001, ''SPM'', 0, 1, ''00011'', NULL), (3201002, 3201501, 3201001, ''EPM'', 0, 1, ''00011'', 3201001);
INSERT INTO v2.ACTIVITE (ACTVT_ID_ACTVT, ACTVT_ID_DSRCS, ACTVT_ACTIVITE_DECLAREE, ACTVT_CODE_NAF, ACTVT_ETAT_INFO, ACTVT_PERMANENTE)
VALUES (3200901, NULL, ''Nettoyage courant des batiments'', ''8121Z'', ''1'', 1);
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME, ETBLS_NUM_ORDRE, ETBLS_NIC, ETBLS_ID_ACTVT) VALUES
    (3200901, 3201503, 3200901, ''SPM'', 0, 1, ''00019'', NULL), (3200902, 3201503, 3200901, ''EPM'', 0, 1, ''00019'', 3200901);

-- Les dirigeants : PRPM MARTIN Paul (rang 1) et DG DURAND Julie (rang 2).
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT, DRGNT_ID_ADRBS, DRGNT_PERSONNE_PHYSIQUE, DRGNT_NUM_INFOGREFFE) VALUES
    (3201001, 3201001, 1, 0, ''PRPM'', 3201502, 1, 1), (3201002, 3201001, 2, 0, ''DG'', 3201502, 1, 2);
INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT, DRGPP_CIVILITE, DRGPP_PATRONYME, DRGPP_PRENOMS_ETAT_CIVIL, DRGPP_NOM_USAGE) VALUES
    (3201001, 3201001, ''MR'', ''MARTIN'', ''Paul André'', ''MARTIN''), (3201002, 3201002, ''MME'', ''DURAND'', ''Julie'', NULL);
-- Le gerant du dossier 3200901 : GERAN LEROY Marc (rang 1), qui devient liquidateur a la dissolution.
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT, DRGNT_ID_ADRBS, DRGNT_PERSONNE_PHYSIQUE, DRGNT_NUM_INFOGREFFE) VALUES
    (3200901, 3200901, 1, 0, ''GERAN'', 3201504, 1, 1);
INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT, DRGPP_CIVILITE, DRGPP_PATRONYME, DRGPP_PRENOMS_ETAT_CIVIL, DRGPP_NOM_USAGE) VALUES
    (3200901, 3200901, ''MR'', ''LEROY'', ''Marc'', ''LEROY'');

-- Lot 44 (11/12/2026) : la dispense de publication. CESM et DISS n''ont pas R_CODEEVENEM_BODACC_ASSOCIE_UNIQUE, comme les 7 codes de la V3
-- dans RIG_DEV (lot44-bodacc6.txt, R0 : 21 autres codes l''ont, achats, apports, disparitions) ; AU BANC SEULEMENT, CAPI le porte, pour jouer
-- la branche publiee d''une societe dispensee (aucun code de la V3 ne l''ouvre dans RIG_DEV).
UPDATE rcs.TypeEvenementRegistre SET EstBodaccAssocieUnique = CASE Code WHEN ''CAPI'' THEN 1 ELSE 0 END
WHERE Code IN (''DSTE'', ''TSSEP'', ''CAPI'', ''DOMID'', ''CESM'', ''DISS'', ''DENO'');
-- Les dossiers 3200921 (BODACC_PUBLIER 6) et 3200931 (BODACC_PUBLIER 0) : siege et etablissement principal ouverts (une CESM en ferme un).
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES
    (3201505, ''15'', ''R'', ''des Associés'', ''38100'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES (''PM'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
INSERT INTO ref.FormeJuridique (Code) SELECT v.c FROM (VALUES (''SARL''), (''SAS'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (3200921, ''Morale''), (3200931, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, FormeJuridique) VALUES
    (3200921, 3200921, 3201505, ''320092109'', ''PM'', N''MB1 EPSILON UNIPERSONNELLE'', ''SARL''),
    (3200931, 3200931, 3201505, ''320093107'', ''PM'', N''MB1 ZETA NON PUBLIEE'', ''SAS'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (3200921, 3200921, ''B1'', ''2022B03204'', ''320092109'', ''20220315'', ''C'', 0, ''20220315'', ''1'', 0, 0, 0, 0, 0),
    (3200931, 3200931, ''B1'', ''2022B03205'', ''320093107'', ''20220315'', ''C'', 0, ''20220315'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_DENOMINATION_USAGE, INSPM_FORME_JURIDIQUE_UTI, INSPM_BODACC_PUBLIER) VALUES
    (3200921, ''MB1 EPSILON UNIPERSONNELLE'', ''SARL'', 6), (3200931, ''MB1 ZETA NON PUBLIEE'', ''SAS'', 0);
INSERT INTO v2.CAPITAL (CPTL_ID_CPTL, CPTL_ID_INSPM, CPTL_MONNAIE, CPTL_MONTANT, CPTL_VARIABLE)
SELECT pm.INSPM_ID_DSRCS, pm.INSPM_ID_INSPM, ''EUR'', 1000, 0 FROM v2.INSCRIT_PM AS pm WHERE pm.INSPM_ID_DSRCS IN (3200921, 3200931);
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME, ETBLS_NUM_ORDRE, ETBLS_NIC, ETBLS_ID_ACTVT) VALUES
    (3200921, 3201505, 3200921, ''SPM'', 0, 1, ''00013'', NULL), (3200922, 3201505, 3200921, ''EPM'', 0, 1, ''00013'', NULL),
    (3200931, 3201505, 3200931, ''SPM'', 0, 1, ''00017'', NULL), (3200932, 3201505, 3200931, ''EPM'', 0, 1, ''00017'', NULL);

-- Les actions d''arrivee des demandes du guichet unique (numeros RA1 « 2026003201 », « 2026003202 »).
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, NumeroArrivee, DateArrivee, CodeProcessus, EtatAction) VALUES
    (3201001, 3201001, ''2026003201'', DATEADD(day, -3, CAST(@aujourdhui AS date)), ''MB1'', ''1''),
    (3201002, 3201001, ''2026003202'', DATEADD(day, -4, CAST(@aujourdhui AS date)), ''MB1'', ''1''),
    (3200901, 3200901, ''2026003209'', DATEADD(day, -1, CAST(@aujourdhui AS date)), ''MB1'', ''1'');
SET IDENTITY_INSERT rcs.Action OFF;

-- Les demandes MB1, creees il y a 1 a 12 jours : l''ordre de l''ecran est connu.
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_DATE_VALIDATION,
    DMND_NUM_LIAISON, DMND_ID_DSRCS, DMND_NUM_INDICATIF, DMND_EN_COURS, DMND_ID_ACTRC) VALUES
    (3201001, ''D2632001001'', ''MB1 ALPHA DISTRIBUTION J00263200001'', ''Q'', ''MB1'', DATEADD(day, -3, @aujourdhui), NULL, ''J00263200001'', 3201001, NULL, 0, 3201001),
    (3201002, ''D2632001002'', ''MB1 ALPHA DISTRIBUTION J00263200002'', ''Q'', ''MB1'', DATEADD(day, -4, @aujourdhui), NULL, ''J00263200002'', 3201001, NULL, 0, 3201002),
    (3201003, ''D2632001003'', NULL, ''A'', ''MB1'', DATEADD(day, -5, @aujourdhui), NULL, NULL, 3201001, NULL, 0, NULL),
    (3201004, ''D2632001004'', ''MB1 ALPHA DISTRIBUTION'', ''V'', ''MB1'', DATEADD(day, -12, @aujourdhui), DATEADD(day, -11, @aujourdhui), NULL, 3201001, ''2020B03201'', 0, NULL),
    (3201005, ''D2632001005'', ''MB1 ALPHA DISTRIBUTION'', ''O'', ''MB1'', DATEADD(day, -10, @aujourdhui), DATEADD(day, -9, @aujourdhui), NULL, 3201001, NULL, 0, NULL),
    (3201006, ''D2632001006'', ''MB1 ALPHA DISTRIBUTION'', ''N'', ''MB1'', DATEADD(day, -8, @aujourdhui), NULL, NULL, 3201001, NULL, 0, NULL),
    (3201007, ''D2632001007'', ''MB1 SUPPRIMEE'', ''X'', ''MB1'', DATEADD(day, -7, @aujourdhui), NULL, NULL, NULL, NULL, 0, NULL),
    (3201008, ''D2632001008'', ''MB1 GAMMA EN COURS'', ''I'', ''MB1'', DATEADD(day, -6, @aujourdhui), NULL, NULL, NULL, NULL, 0, NULL),
    (3201009, ''D2632001009'', NULL, ''A'', ''MB1'', DATEADD(day, -2, @aujourdhui), NULL, NULL, 3201002, NULL, 0, NULL),
    (3201010, ''D2632001010'', NULL, ''A'', ''MB1'', DATEADD(day, -1, @aujourdhui), NULL, NULL, 3201001, NULL, 0, NULL),
    (3200911, ''D2632000911'', NULL, ''A'', ''MB1'', DATEADD(day, -1, @aujourdhui), NULL, NULL, 3201001, NULL, 0, NULL),
    (3200912, ''D2632000912'', ''MB1 DELTA SERVICES J00263200912'', ''Q'', ''MB1'', DATEADD(day, -1, @aujourdhui), NULL, ''J00263200912'', 3200901, NULL, 0, 3200901),
    (3200913, ''D2632000913'', NULL, ''A'', ''MB1'', DATEADD(day, -1, @aujourdhui), NULL, NULL, 3201001, NULL, 0, NULL);', N'@aujourdhui datetime', @aujourdhui;

-- ---------------------------------------------------------------- MD1, la societe CIVILE (lot 4 du plan-9ec7f16d, 23/12/2026)
-- Le dossier 3200941 « SCI MD1 THETA », SCI, 2022 D 03206, D1 : gerant ROUX Pierre, associes ROUX Pierre (100001 : homonyme d'un second associe ROUX
-- Anne) et la societe HOLDING IOTA (SAS). La demande 3200914 D2632000914 (A, guichet) : ASCI + CPAR + MSTA (PROC_MB1.gestes : ses refus ;
-- Apres : sa validation). Textes de mention : ceux de CODE_MENTION de RIG_DEV ; ni CPAR ni MSTA n'en ont (aucune mention pour eux).
EXEC(N'
UPDATE rcs.TypeMention SET TexteParDefaut = CASE Code
    WHEN ''DSTE'' THEN CONCAT(''Modification relative aux dirigeants'', CHAR(13), CHAR(10), ''[TEXTE_DIRIGEANT]à compter du [DATE_EFFET]'')
    WHEN ''DOMID'' THEN ''Modification du domicile personnel de dirigeants :[DIRI_ADR_MOD]''
    WHEN ''CAPI'' THEN CONCAT(''Modification du capital social :'', CHAR(13), CHAR(10), ''Ancien capital : [CAPITAL_ANC] '', CHAR(13), CHAR(10), ''Nouveau capital : [CAPITAL]'', CHAR(13), CHAR(10), ''à compter du [DATE_EFFET]'')
    WHEN ''TSSEP'' THEN ''Transfert du siège social et du principal établissement du [ADR_SIEGE_ANC] au [ADR_SIEGE] à compter du [DATE_EFFET]''
    WHEN ''CESM'' THEN ''Cessation totale d''''activité à compter du [DATE_CESSATION]''
    WHEN ''DISS'' THEN ''Dissolution anticipée de la société à compter du [DATE_DISSOLUTION] - Siège de la liquidation : [ADR_LIQUIDATION][JAL_DISSOLUTION]''
    WHEN ''DENO'' THEN CONCAT(''Ancienne mention : [DENO_ANC]'', CHAR(13), CHAR(10), ''Nouvelle mention : [DENO]'') ELSE TexteParDefaut END
WHERE Code IN (''DSTE'', ''DOMID'', ''CAPI'', ''TSSEP'', ''CESM'', ''DISS'', ''DENO'');
INSERT INTO rcs.TypeMention (Code, Nature, EstDiffusableKbis, EstDiffusableHistorique, LibelleEdition, LibelleDeveloppe, AgregatInfogreffe, TexteParDefaut)
SELECT ''ASCI'', ''O'', 0, 1, ''1'', ''1'', ''1'', ''Modification relative aux associés de société civile : [TEXTE_DIRIGEANT]'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = ''ASCI'');
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie, LibelleEdition, CodeInpi, EstObjetDepot, LibelleDeveloppe, TypesRcs)
SELECT v.c, NULL, ''1'', ''1'', 1, v.l, v.t FROM (VALUES (''ASCI'', N''Modification relative aux associés de société civile'', ''D1''), (''CPAR'', N''Cession de parts'', ''B1;C1;D1''),
    (''MSTA'', N''Modification des statuts'', ''B1;C1;D1'')) AS v (c, l, t) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre AS x WHERE x.Code = v.c);
UPDATE rcs.TypeEvenementRegistre SET EstObjetDepot = 1, TypesRcs = ''B1;C1;D1'', LibelleDeveloppe = CASE Code WHEN ''CPAR'' THEN N''Cession de parts'' ELSE N''Modification des statuts'' END WHERE Code IN (''CPAR'', ''MSTA'');
UPDATE rcs.TypeEvenementRegistre SET TypesRcs = ''D1'' WHERE Code = ''ASCI'';
INSERT INTO rcs.TypeRcs (Code) SELECT ''D1'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeRcs WHERE Code = ''D1'');
INSERT INTO ref.FormeJuridique (Code) SELECT ''SCI'' WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = ''SCI'');
IF NOT EXISTS (SELECT 1 FROM v2.FONCTION_DIRIGEANT WHERE R_FONCTIONDI_VALEUR = ''ASSO'')
    INSERT INTO v2.FONCTION_DIRIGEANT (R_FONCTIONDI_VALEUR, R_FONCTIONDI_LIBELLE_ECRAN, R_FONCTIONDI_REP_LEGAL) VALUES (''ASSO'', ''Associé'', 0);
UPDATE v2.FONCTION_DIRIGEANT SET R_FONCTIONDI_DEVELOPPE_EDIT = ''associé'' WHERE R_FONCTIONDI_VALEUR = ''ASSO'';
IF COL_LENGTH(''v2.FONCTION_DIRIGEANT'', ''R_FONCTIONDI_SAISIE_CASIER'') IS NOT NULL
    EXEC(N''UPDATE v2.FONCTION_DIRIGEANT SET R_FONCTIONDI_SAISIE_CASIER = 0 WHERE R_FONCTIONDI_VALEUR = ''''ASSO'''''');
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (3200941, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, FormeJuridique) VALUES (3200941, 3200941, 3201505, ''320094106'', ''PM'', N''SCI MD1 THETA'', ''SCI'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (3200941, 3200941, ''D1'', ''2022D03206'', ''320094106'', ''20220315'', ''C'', 0, ''20220315'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_DENOMINATION_USAGE, INSPM_FORME_JURIDIQUE_UTI, INSPM_BODACC_PUBLIER) VALUES (3200941, ''SCI MD1 THETA'', ''SCI'', 1);
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT, DRGNT_ID_ADRBS, DRGNT_PERSONNE_PHYSIQUE, DRGNT_NUM_INFOGREFFE) VALUES
    (3200941, 3200941, 1, 0, ''GERAN'', 3201502, 1, 1), (3200942, 3200941, 2, 0, ''ASSO'', 3201502, 1, 2), (3200943, 3200941, 3, 0, ''ASSO'', 3201502, 1, 3), (3200944, 3200941, 4, 0, ''ASSO'', 3201502, 0, 4);
INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT, DRGPP_CIVILITE, DRGPP_PATRONYME, DRGPP_PRENOMS_ETAT_CIVIL, DRGPP_NOM_USAGE) VALUES
    (3200941, 3200941, ''MR'', ''ROUX'', ''Pierre'', ''ROUX''), (3200942, 3200942, ''MR'', ''ROUX'', ''Pierre'', ''ROUX''), (3200943, 3200943, ''MME'', ''ROUX'', ''Anne'', ''ROUX'');
INSERT INTO v2.DIRIGEANT_PM (DRGPM_ID_DRGPM, DRGPM_ID_DRGNT, DRGPM_DENOMINATION_USAGE, DRGPM_FORME_JURIDIQUE_UTI) VALUES (3200944, 3200944, ''HOLDING IOTA'', ''SAS'');');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_ID_DSRCS, DMND_EN_COURS)
VALUES (3200914, 'D2632000914', NULL, 'A', 'MD1', DATEADD(day, -1, @aujourdhui), 3200941, 0);

-- LOT 1 du plan-30d57fd7 (23/12/2026) : l'objet social, l'exercice, l'associe unique, l'etablissement modifie et la seconde action des beneficiaires. La demande D2632000915 (guichet) du
-- dossier 3200921 « MB1 EPSILON UNIPERSONNELLE » (Apres, en dernier) ; son activite, celle du dossier ; les evenements comme dans RIG_DEV (objet du depot, sans rubrique BODACC).
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_CLOTURE_STATUTAIRE') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_CLOTURE_STATUTAIRE varchar(4) NULL;
IF COL_LENGTH('v2.INSCRIT_PM', 'INSPM_ASSOCIE_UNIQUE') IS NULL ALTER TABLE v2.INSCRIT_PM ADD INSPM_ASSOCIE_UNIQUE bit NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_NOM_COMMERCIAL') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_NOM_COMMERCIAL varchar(255) NULL;
EXEC sp_executesql N'
UPDATE v2.INSCRIT_PM SET INSPM_CLOTURE_STATUTAIRE = ''3112'', INSPM_ASSOCIE_UNIQUE = 0 WHERE INSPM_ID_DSRCS = 3200921;
INSERT INTO v2.ACTIVITE (ACTVT_ID_ACTVT, ACTVT_ID_DSRCS, ACTVT_ACTIVITE_DECLAREE, ACTVT_ETAT_INFO, ACTVT_PERMANENTE) VALUES
    (3200921, 3200921, N''Vente de lampes'', ''1'', 1), (3200922, NULL, N''Vente de lampes'', ''1'', 1);
UPDATE v2.ETABLISSEMENT SET ETBLS_ID_ACTVT = 3200922, ETBLS_NOM_COMMERCIAL = ''EPSI'' WHERE ETBLS_ID_ETBLS = 3200922;
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie, LibelleEdition, CodeInpi, EstObjetDepot, LibelleDeveloppe, TypesRcs)
SELECT v.c, NULL, ''1'', ''1'', 1, v.l, ''B1;C1;D1'' FROM (VALUES (''MACTM'', N''Modification de l''''objet social''), (''EXER'', N''Changement de la date de cloture''), (''RLUNI'', N''Societe devenue unipersonnelle''),
    (''NOCOM'', N''Nom commercial''), (''FETS'', N''Fermeture d''''etablissement secondaire''), (''FORM'', N''Changement de forme juridique''), (''MBE'', N''Beneficiaires effectifs'')) AS v (c, l)
WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre AS x WHERE x.Code = v.c);
UPDATE rcs.TypeEvenementRegistre SET EstObjetDepot = 1, TypesRcs = ''B1;C1;D1'' WHERE Code IN (''MACTM'', ''EXER'', ''RLUNI'', ''NOCOM'', ''FETS'', ''FORM'', ''MBE'');
INSERT INTO rcs.TypeMention (Code, Nature, EstDiffusableKbis, EstDiffusableHistorique, LibelleEdition, LibelleDeveloppe, AgregatInfogreffe)
SELECT v.c, ''O'', 0, 1, ''1'', ''1'', ''1'' FROM (VALUES (''MACTM''), (''EXER''), (''RLUNI''), (''NOCOM''), (''FORM'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention AS x WHERE x.Code = v.c);
UPDATE rcs.TypeMention SET TexteParDefaut = CASE Code WHEN ''MACTM'' THEN N''Ancienne : [ACT_PRI_ANC] ; nouvelle : [ACT_PRI] au [DATE_EFFET]'' WHEN ''EXER'' THEN N''Ancienne date : [DATE_EXER_ANC] ; nouvelle date : [DATE_EXER]''
    WHEN ''RLUNI'' THEN N''Société devenue unipersonnelle à compter du [DATE_EFFET]'' WHEN ''NOCOM'' THEN N''Ancien nom : [NOM_COMM_ANC] ; nouveau nom : [NOM_COMM]'' ELSE N''Ancienne forme : [FORM_JURI_ANC] ; nouvelle : [FORM_JURI]'' END
WHERE Code IN (''MACTM'', ''EXER'', ''RLUNI'', ''NOCOM'', ''FORM'')';
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_ID_DSRCS, DMND_EN_COURS)
VALUES (3200915, 'D2632000915', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3200921, 0);
