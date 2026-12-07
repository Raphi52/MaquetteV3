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

-- ---------------------------------------------------------------- LES COLONNES (types de RIG_DEV)
IF COL_LENGTH('v2.CODE_EVENEMENT_RCS', 'R_CODEEVENEM_DEVELOPPE_EDIT') IS NULL ALTER TABLE v2.CODE_EVENEMENT_RCS ADD R_CODEEVENEM_DEVELOPPE_EDIT varchar(255) NULL;
IF COL_LENGTH('v2.CODE_EVENEMENT_RCS', 'R_CODEEVENEM_OBJET_DEPOT') IS NULL ALTER TABLE v2.CODE_EVENEMENT_RCS ADD R_CODEEVENEM_OBJET_DEPOT bit NULL;
IF COL_LENGTH('v2.DIRIGEANT_PP', 'DRGPP_PRENOMS_ETAT_CIVIL') IS NULL ALTER TABLE v2.DIRIGEANT_PP ADD DRGPP_PRENOMS_ETAT_CIVIL varchar(100) NULL;
IF COL_LENGTH('v2.DIRIGEANT', 'DRGNT_SUPPRIM_DATE_FIN') IS NULL ALTER TABLE v2.DIRIGEANT ADD DRGNT_SUPPRIM_DATE_FIN datetime NULL;
IF COL_LENGTH('v2.DIRIGEANT', 'DRGNT_DATE_ENTREE') IS NULL ALTER TABLE v2.DIRIGEANT ADD DRGNT_DATE_ENTREE datetime NULL;
IF COL_LENGTH('v2.DIRIGEANT', 'DRGNT_NUM_INFOGREFFE') IS NULL ALTER TABLE v2.DIRIGEANT ADD DRGNT_NUM_INFOGREFFE int NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_SUPPRIM_DATE_FIN') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_SUPPRIM_DATE_FIN datetime NULL;
IF COL_LENGTH('v2.CAPITAL', 'CPTL_VARIABLE') IS NULL ALTER TABLE v2.CAPITAL ADD CPTL_VARIABLE bit NULL;
IF COL_LENGTH('v2.DEPOT_RCS', 'DPTRC_SANS_BODACC') IS NULL ALTER TABLE v2.DEPOT_RCS ADD DPTRC_SANS_BODACC bit NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_DESCRIPTIF') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_DESCRIPTIF varchar(max) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_MONTANT') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_MONTANT money NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_MONNAIE') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_MONNAIE varchar(3) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_ID_ADRBS_SP') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_ID_ADRBS_SP int NULL;

-- ---------------------------------------------------------------- LES DONNEES
EXEC sp_executesql N'
-- Les evenements RCS de RIG_DEV (CODE_EVENEMENT_RCS : libelle developpe, objet du depot, type BODACC B0003 categorie MODIF) et le type
-- BODACC B0003 au tarif 3 (116 EUR, la taxe 833 « TAXES BODACC (Modification Société) »).
INSERT INTO v2.CODE_EVENEMENT_RCS (R_CODEEVENEM_VALEUR, R_CODEEVENEM_AMITEL)
SELECT v.c, NULL FROM (VALUES (''DSTE''), (''TSSEP''), (''CAPI'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_EVENEMENT_RCS AS x WHERE x.R_CODEEVENEM_VALEUR = v.c);
UPDATE v2.CODE_EVENEMENT_RCS SET R_CODEEVENEM_BODACC_PM1 = ''B0003'', R_CODEEVENEM_BODACC_CATEGORIE_PM = ''MODIF'', R_CODEEVENEM_OBJET_DEPOT = 1,
    R_CODEEVENEM_DEVELOPPE_EDIT = CASE R_CODEEVENEM_VALEUR WHEN ''DSTE'' THEN ''Modification relative aux dirigeants d''''une société''
                                                             WHEN ''TSSEP'' THEN ''Transfert siège social et établissement principal''
                                                             ELSE ''Décision sur la modification du capital social'' END
WHERE R_CODEEVENEM_VALEUR IN (''DSTE'', ''TSSEP'', ''CAPI'');
IF NOT EXISTS (SELECT 1 FROM v2.CODE_TARIF_BODACC WHERE R_CODETARIFB_VALEUR = ''3'')
    INSERT INTO v2.CODE_TARIF_BODACC (R_CODETARIFB_VALEUR, R_CODETARIFB_LIBELLE_ECRAN, R_CODETARIFB_MONTANT, R_CODETARIFB_MONNAIE) VALUES (''3'', ''Modification'', 116.00, ''EUR'');
IF NOT EXISTS (SELECT 1 FROM v2.TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = ''B0003'')
    INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS) VALUES (''B0003'', ''3'');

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
SET IDENTITY_INSERT rec.Adresse ON;
INSERT INTO rec.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays, EtatInfo) VALUES
    (3201501, ''1'', ''R'', ''de l''''Ancien Siège'', ''38000'', ''GRENOBLE'', ''FRA'', ''1''),
    (3201502, ''3'', NULL, ''place des Dirigeants'', ''38100'', ''GRENOBLE'', ''FRA'', ''1'');
SET IDENTITY_INSERT rec.Adresse OFF;

-- Les dossiers : 3201001 (B1, modifie) et 3201002 (B2, refuse).
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, IdAdresse, Siren, Civilite, Denomination, FormeJuridique, EtatInfo, FicheSommaire) VALUES
    (3201001, 3201501, ''320100106'', ''PM'', N''MB1 ALPHA DISTRIBUTION'', ''SAS'', ''3'', 0),
    (3201002, 3201501, ''320100205'', ''PM'', N''MB1 BETA SECONDAIRE'', ''SAS'', ''3'', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ProvisoirementSans, CompteurMaj,
    DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise) VALUES
    (3201001, 3201001, ''B1'', ''2020B03201'', ''320100106'', ''20200315'', ''C'', 0, 0, ''20200315'', ''1'', ''1'', 0, 0, 0, 0, 0, 0, 0),
    (3201002, 3201002, ''B2'', ''2021B03202'', ''320100205'', ''20210315'', ''C'', 0, 0, ''20210315'', ''1'', ''1'', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_DENOMINATION_USAGE, INSPM_FORME_JURIDIQUE_UTI) VALUES (3201001, ''MB1 ALPHA DISTRIBUTION'', ''SAS'');
INSERT INTO v2.CAPITAL (CPTL_ID_CPTL, CPTL_ID_INSPM, CPTL_MONNAIE, CPTL_MONTANT, CPTL_VARIABLE)
SELECT 3201001, pm.INSPM_ID_INSPM, ''EUR'', 10000, 0 FROM v2.INSCRIT_PM AS pm WHERE pm.INSPM_ID_DSRCS = 3201001;

-- Le siege et l''etablissement principal (NIC 00011, l''activite 3201001 de l''etablissement).
INSERT INTO v2.ACTIVITE (ACTVT_ID_ACTVT, ACTVT_ID_DSRCS, ACTVT_ACTIVITE_DECLAREE, ACTVT_CODE_NAF, ACTVT_ETAT_INFO, ACTVT_PERMANENTE)
VALUES (3201001, NULL, ''Commerce de gros de fournitures'', ''4690Z'', ''1'', 1);
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME, ETBLS_NUM_ORDRE, ETBLS_NIC, ETBLS_ID_ACTVT) VALUES
    (3201001, 3201501, 3201001, ''SPM'', 0, 1, ''00011'', NULL), (3201002, 3201501, 3201001, ''EPM'', 0, 1, ''00011'', 3201001);

-- Les dirigeants : PRPM MARTIN Paul (rang 1) et DG DURAND Julie (rang 2).
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT, DRGNT_ID_ADRBS, DRGNT_PERSONNE_PHYSIQUE, DRGNT_NUM_INFOGREFFE) VALUES
    (3201001, 3201001, 1, 0, ''PRPM'', 3201502, 1, 1), (3201002, 3201001, 2, 0, ''DG'', 3201502, 1, 2);
INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT, DRGPP_CIVILITE, DRGPP_PATRONYME, DRGPP_PRENOMS_ETAT_CIVIL, DRGPP_NOM_USAGE) VALUES
    (3201001, 3201001, ''MR'', ''MARTIN'', ''Paul André'', ''MARTIN''), (3201002, 3201002, ''MME'', ''DURAND'', ''Julie'', NULL);

-- Les actions d''arrivee des demandes du guichet unique (numeros RA1 « 2026003201 », « 2026003202 »).
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, NumeroArrivee, DateArrivee, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
    (3201001, 3201001, ''2026003201'', DATEADD(day, -3, CAST(@aujourdhui AS date)), ''MB1'', ''1'', ''1'', 0),
    (3201002, 3201001, ''2026003202'', DATEADD(day, -4, CAST(@aujourdhui AS date)), ''MB1'', ''1'', ''1'', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;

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
    (3201010, ''D2632001010'', NULL, ''A'', ''MB1'', DATEADD(day, -1, @aujourdhui), NULL, NULL, 3201001, NULL, 0, NULL);', N'@aujourdhui datetime', @aujourdhui;
