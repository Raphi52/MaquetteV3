-- « Immatriculation d'un commerçant » (PROC_IMMATPP, processus A1_C de RIG v2, MODELE_PROCESSUS 875) : les demandes A1_C du greffe 9201 (lot 29
-- du plan-0b5d53ce, 09/12/2026). Lues par LecteurImmatriculationCommercant (LecteurImmatriculation.cs), ecrites par
-- EcrivainImmatriculation.Commercant.cs (PROC_IMMATPP.gestes : les refus et les verifications ; Apres/PROC_IMMATPP.gestes : les validations et
-- les decisions, qui ecrivent une demande, une facture et des numeros de plus). Identifiants 29x xxxx. Joue APRES PROC_IMMAT.sql (ordre des
-- noms) : son client L11DEPOT, ses motifs (9LIB), ses articles de decision (26-RCREJ, 26-RCRET, 26-1, 806, 26-9), ses tables d'editions, de
-- saisie VB6 (ETAPE / OPERATION / ULT) et de casier judiciaire servent ici tels quels.
-- Les demandes (une ligne de l'ecran chacune, sauf la supprimee ; plus l'A1_C 1101007 « IMMAT11 UN COMMERCANT » de PROC_IMMAT.sql) :
--   2901001 D2629001001  A  guichet, sans nom                               « À saisir »   -- validee au guichet (Apres, hors micro-entreprise : facturee)
--   2901002 D2629001002  Q  guichet unique J00262900002, saisie de l'INPI    « À saisir »   -- validee sur son seul numero (Apres, par lot : micro, sans facture)
--   2901003 D2629001003  V  dossier 2026 A 02800 (SIREN 290100015)          « Immatriculé » -- refus « déjà validée » ; SIREN deja porte
--   2901004 D2629001004  O  refusee                                         « Refusée »    -- refus « elle ne se valide plus »
--   2901005 D2629001005  X  supprimee                                       pas de ligne (filtre ; jumeau 2901001, meme guichet)
--   2901006 D2629001006  A  guichet « DURAND Paul »                         « À saisir »   -- reclamee puis validee avec ses frais (Apres)
--   2901007 D2629001007  A  guichet « MARTIN Lucie »                        « À saisir »   -- refusee sans reclamation (Apres)
--   2901008 D2629001008  A  guichet « PETIT Jean »                          « À saisir »   -- mise en attente (Apres)

-- ---------------------------------------------------------------- LES TABLES (types de RIG_DEV, sys.columns de la copie de dev du 04/12/2026)
-- L'inscrit personne physique (v2.INSCRIT_PP) : les colonnes que la validation ecrit.
IF OBJECT_ID(N'v2.INSCRIT_PP') IS NULL
    CREATE TABLE v2.INSCRIT_PP (INSPP_ID_INSPP int NOT NULL PRIMARY KEY, INSPP_ID_DSRCS int NULL, INSPP_ID_ADRBS int NULL, INSPP_CIVILITE varchar(7) NOT NULL,
        INSPP_PATRONYME varchar(70) NOT NULL, INSPP_PRENOMS_ETAT_CIVIL varchar(70) NOT NULL, INSPP_NOM_USAGE varchar(70) NULL, INSPP_PRENOM_USAGE varchar(70) NULL,
        INSPP_NOM_COMMERCIAL varchar(512) NULL, INSPP_DATE_NAISSANCE datetime NULL, INSPP_LIEU_NAISSANCE varchar(50) NULL, INSPP_DEPARTEMENT_NAISS varchar(3) NULL,
        INSPP_PAYS varchar(3) NULL, INSPP_NATIONALITE varchar(15) NULL, INSPP_CONJOINT_COLLABO bit NOT NULL, INSPP_ETAT_INFO varchar(1) NOT NULL,
        INSPP_CESS_DECES bit NULL, INSPP_TUTELLE bit NOT NULL, INSPP_CURATELLE bit NOT NULL, INSPP_CONJOINT_SALARIE bit NOT NULL, INSPP_FORAIN bit NOT NULL);
-- L'evenement en personne physique (ICRE, IRCRE : R_CODEEVENEM_BODACC_PP1 = A0010, categorie CPP ; leurs colonnes PM sont vides dans RIG_DEV).
IF COL_LENGTH('v2.CODE_EVENEMENT_RCS', 'R_CODEEVENEM_BODACC_PP1') IS NULL ALTER TABLE v2.CODE_EVENEMENT_RCS ADD R_CODEEVENEM_BODACC_PP1 varchar(5) NULL;
IF COL_LENGTH('v2.CODE_EVENEMENT_RCS', 'R_CODEEVENEM_BODACC_CATEGORIE_PP') IS NULL ALTER TABLE v2.CODE_EVENEMENT_RCS ADD R_CODEEVENEM_BODACC_CATEGORIE_PP varchar(5) NULL;
-- L'annonce d'un commercant : son identite, son nom commercial, l'adresse de son etablissement principal (annonce 743901 de RIG_DEV).
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_PATRONYME') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_PATRONYME varchar(70) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_PRENOMS_ETAT_CIVIL') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_PRENOMS_ETAT_CIVIL varchar(62) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_NOM_USAGE') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_NOM_USAGE varchar(70) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_NOM_COMMERCIAL') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_NOM_COMMERCIAL varchar(2048) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_ID_ADRBS_EP') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_ID_ADRBS_EP int NULL;
-- L'etablissement d'un commercant (ETBLS_ORIGINE_FONDS C, MODE_EXPLOITATION D, NOM_COMMERCIAL) et son casier (nom du pere, departement, nationalite).
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_ORIGINE_FONDS') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_ORIGINE_FONDS varchar(5) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_MODE_EXPLOITATION') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_MODE_EXPLOITATION varchar(5) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_NOM_COMMERCIAL') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_NOM_COMMERCIAL varchar(2048) NULL;
IF COL_LENGTH('v2.CASIER_JUDICIAIRE', 'CSRJD_DEPARTEMENT_NAISS') IS NULL ALTER TABLE v2.CASIER_JUDICIAIRE ADD CSRJD_DEPARTEMENT_NAISS varchar(3) NULL;
IF COL_LENGTH('v2.CASIER_JUDICIAIRE', 'CSRJD_NOM_PERE') IS NULL ALTER TABLE v2.CASIER_JUDICIAIRE ADD CSRJD_NOM_PERE varchar(100) NULL;
IF COL_LENGTH('v2.CASIER_JUDICIAIRE', 'CSRJD_NATIONALITE') IS NULL ALTER TABLE v2.CASIER_JUDICIAIRE ADD CSRJD_NATIONALITE varchar(15) NULL;

-- ---------------------------------------------------------------- LES DONNEES
EXEC sp_executesql N'
-- Le compteur du numero de gestion d''un commercant (RGA « 2026A00932 » dans RIG_DEV : type A, comme RGB pour une societe).
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RGA'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''RGA'', YEAR(@aujourdhui), ''ALC'', 4, ''A'', 5, 2901);

-- Les evenements ICRE (« nouveau commercant ») et IRCRE (« reprise apres cessation ») et leur annonce A0010 (tarif 0), comme RIG_DEV.
INSERT INTO v2.CODE_EVENEMENT_RCS (R_CODEEVENEM_VALEUR, R_CODEEVENEM_AMITEL)
SELECT v.c, NULL FROM (VALUES (''ICRE''), (''IRCRE'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_EVENEMENT_RCS AS x WHERE x.R_CODEEVENEM_VALEUR = v.c);
UPDATE v2.CODE_EVENEMENT_RCS SET R_CODEEVENEM_BODACC_PP1 = ''A0010'', R_CODEEVENEM_BODACC_CATEGORIE_PP = ''CPP'' WHERE R_CODEEVENEM_VALEUR IN (''ICRE'', ''IRCRE'');
IF NOT EXISTS (SELECT 1 FROM v2.TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = ''A0010'')
    INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS) VALUES (''A0010'', ''0'');

-- Les articles de la facture d''un commercant (RIG_DEV, facture 26-019280 de D2608300090) : le titre 26-RCIPP sans composition (son
-- commentaire « PP <NOM> »), l''immatriculation par creation 26-41 (18,12 HT, le 201 BIS de RIG v2 ; libelles de RIG_DEV) ; correspondances 21 -> 24 -> 26.
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (2903101, ''26-RCIPP'', ''Immatriculation d''''une personne physique'', 0, ''TI'', ''20260302'', ''A'', ''26-RCIPP'', 2300191),
    (2903102, ''26-41'', ''Immatriculation principale par création d''''une entreprise, personne physique'', 18.12, ''PR'', ''20260302'', ''A'', ''26-41'', 2300191);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (2903401, ''21-RCIPP'', ''24-RCIPP'', ''20240501'', ''R-RCIPP'', 5), (2903402, ''24-RCIPP'', ''26-RCIPP'', ''20260302'', ''R-RCIPP'', 6),
    (2903403, ''21-41'', ''24-41'', ''20240501'', ''R-201bis'', 5), (2903404, ''24-41'', ''26-41'', ''20260302'', ''R-201bis'', 6);
-- L''acte de greffe 21-1 (26-1, pose par PROC_IMMAT.sql) que le refus d''une A1_C ou d''une B1_T facture sans le titre en composition (refus
-- D2607900022 et D2605400965 de RIG_DEV : RCRET, 1, 806) ; correspondances 21 -> 24 -> 26 de RIG_DEV (R-101).
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP)
SELECT v.i, v.b, v.c, v.d, ''R-101'', v.p FROM (VALUES (2903405, ''21-1'', ''24-1'', ''20240501'', 5), (2903406, ''24-1'', ''26-1'', ''20260302'', 6)) AS v (i, b, c, d, p)
WHERE NOT EXISTS (SELECT 1 FROM v2.ARTICLE_CORRESP AS x WHERE x.ARTCO_CODE_ARTICLE_BASE = v.b AND x.ARTCO_DATE_DEBUT = v.d);

-- Le commercant deja immatricule (demande 2901003) : son SIREN 290100015 est deja porte.
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES
    (2903501, ''2'', ''R'', ''des Commerçants'', ''38000'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES (''MME'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
INSERT INTO ref.FormeJuridique (Code) SELECT v.c FROM (VALUES (''PP'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (2901003, ''Physique'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, Patronyme, Prenom, FormeJuridique)
VALUES (2901003, 2901003, 2903501, ''290100015'', ''MME'', N''BERNARD Anne'', N''BERNARD'', N''Anne'', ''PP'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ProvisoirementSans, CompteurMaj,
    DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
VALUES (2901003, 2901003, ''A1'', ''2026A02800'', ''290100015'', DATEADD(day, -20, CAST(@aujourdhui AS date)), ''1'', 0, 0,
    DATEADD(day, -20, CAST(@aujourdhui AS date)), ''1'', ''1'', 0, 0, 0, 0, 1, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;

-- L''action d''arrivee de la demande de l''INPI (comme l''action 1550498 de la demande 7035488 : A1_C, sans dossier, etat 1).
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, NumeroArrivee, DateArrivee, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
    (2901002, ''2026002902'', DATEADD(day, -2, CAST(@aujourdhui AS date)), ''A1_C'', ''1'', ''1'', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;

-- Les demandes A1_C, creees il y a 1 a 21 jours : l''ordre de l''ecran est connu.
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_DATE_VALIDATION,
    DMND_NUM_LIAISON, DMND_ID_DSRCS, DMND_NUM_INDICATIF, DMND_ID_ACTRC, DMND_EN_COURS) VALUES
    (2901001, ''D2629001001'', NULL, ''A'', ''A1_C'', DATEADD(day, -1, @aujourdhui), NULL, NULL, NULL, NULL, NULL, 0),
    (2901002, ''D2629001002'', ''Léa Marchand J00262900002'', ''Q'', ''A1_C'', DATEADD(day, -2, @aujourdhui), NULL, ''J00262900002'', NULL, NULL, 2901002, 0),
    (2901003, ''D2629001003'', ''Anne BERNARD'', ''V'', ''A1_C'', DATEADD(day, -21, @aujourdhui), DATEADD(day, -20, @aujourdhui), NULL, 2901003, ''2026A02800'', NULL, 0),
    (2901004, ''D2629001004'', ''Marc ROUX J00262900004'', ''O'', ''A1_C'', DATEADD(day, -6, @aujourdhui), DATEADD(day, -5, @aujourdhui), ''J00262900004'', NULL, NULL, NULL, 0),
    (2901005, ''D2629001005'', ''IMMATPP SUPPRIMEE'', ''X'', ''A1_C'', DATEADD(day, -3, @aujourdhui), NULL, NULL, NULL, NULL, NULL, 0),
    (2901006, ''D2629001006'', ''DURAND Paul'', ''A'', ''A1_C'', DATEADD(day, -4, @aujourdhui), NULL, NULL, NULL, NULL, NULL, 0),
    (2901007, ''D2629001007'', ''MARTIN Lucie'', ''A'', ''A1_C'', DATEADD(day, -5, @aujourdhui), NULL, NULL, NULL, NULL, NULL, 0),
    (2901008, ''D2629001008'', ''PETIT Jean'', ''A'', ''A1_C'', DATEADD(day, -7, @aujourdhui), NULL, NULL, NULL, NULL, NULL, 0);

-- Ce que le flux du guichet unique a pose dans la saisie de la demande D2629001002, a la forme de l''A1_C D2608300073 de RIG_DEV (7028670,
-- non validee) : 1RA1 (arrivee ; RDOS_1C : SIREN, motif 1, micro-entrepreneur), 2RIPP_S (RIPP_1C : l''identite, le domicile lu dans ses lignes),
-- ETB_PCPEC (le debut, l''enseigne, le nom commercial, le NIC de l''INSEE ; RAEE_1C : l''activite declaree), 2RPAC_PP (le NAF). L''etablissement
-- est au domicile : aucune adresse propre (comme D2608300073).
INSERT INTO v2.ETAPE (ETP_ID_ETP, ETP_CODE, ETP_NUM_ORDRE, ETP_NUM_OCCURENCE, ETP_IDDMD) VALUES
    (2905001, ''1RA1'', 4, 1, 2901002), (2905002, ''2RIPP_S'', 8, 1, 2901002), (2905003, ''2RPAC_PP'', 9, 1, 2901002), (2905004, ''ETB_PCPEC'', 10, 1, 2901002);
INSERT INTO v2.OPERATION (OPRTN_ID_OPRTN, OPRTN_ID_ETP, OPRTN_CODE, OPRTN_NUM_ORDRE) VALUES
    (2906001, 2905001, ''RACR_1A'', 1), (2906002, 2905001, ''RDOS_1C'', 3), (2906003, 2905002, ''RIPP_1C'', 1), (2906004, 2905003, ''RPAC_PP'', 1),
    (2906005, 2905004, ''ETB_PCPEC'', 1), (2906006, 2905004, ''RAEE_1C'', 2);
INSERT INTO v2.ULT (ULT_ID_ULT, ULT_ID_OPRTN, ULT_CODE, ULT_NUM_ORDRE, ULT_TABLE, ULT_ATTRIBUT, ULT_VALEUR) VALUES
    (2907001, 2906001, ''1DT02'', 1, ''ACTION_RCS'', ''DATE_ARRIVEE'', ''01/12/2026''),
    (2907002, 2906002, ''1CD22'', 1, ''DOSSIER_RCS'', ''MOTIF_IMMAT'', ''1''),
    (2907003, 2906002, ''G1SIR02'', 2, ''DOSSIER_RCS'', ''SIREN'', ''290100023''),
    (2907004, 2906002, ''1CC01'', 3, ''DOSSIER_RCS'', ''AUTO_ENTREPRENEUR'', ''1''),
    (2907005, 2906003, ''1CV01'', 1, ''INSCRIT_PP'', ''CIVILITE'', ''MME''),
    (2907006, 2906003, ''1APUSAG'', 2, ''INSCRIT_PP'', ''PATRONYME'', ''MARCHAND''),
    (2907007, 2906003, ''1AP13'', 3, ''INSCRIT_PP'', ''PRENOMS_ETAT_CIVIL'', ''Léa Marie''),
    (2907008, 2906003, ''1AP11'', 4, ''INSCRIT_PP'', ''NOM_USAGE'', ''MARCHAND''),
    (2907009, 2906003, ''S6EF01'', 5, ''ADRESSE_BASE'', ''ID_ADRBS'', ''2903990@3 rue des Lilas'' + CHAR(13) + CHAR(10) + ''38000 GRENOBLE''),
    (2907010, 2906003, ''1DTNC'', 6, ''INSCRIT_PP'', ''DATE_NAISSANCE'', ''12/05/1995''),
    (2907011, 2906003, ''1LI01'', 7, ''INSCRIT_PP'', ''LIEU_NAISSANCE'', ''GRENOBLE''),
    (2907012, 2906003, ''1LI11'', 8, ''INSCRIT_PP'', ''DEPARTEMENT_NAISS'', ''38''),
    (2907013, 2906003, ''G1ADR21'', 9, ''INSCRIT_PP'', ''PAYS'', ''FRA''),
    (2907014, 2906003, ''1NT01'', 10, ''INSCRIT_PP'', ''NATIONALITE'', ''FRA''),
    (2907015, 2906004, ''1CD02'', 1, ''ACTIVITE'', ''CODE_NAF'', ''5320Z''),
    (2907016, 2906005, ''1DT01'', 1, ''ETABLISSEMENT'', ''DATE_DEBUT'', ''28/11/2026''),
    (2907017, 2906005, ''1AP01'', 2, ''ETABLISSEMENT'', ''NOM_COMMERCIAL'', ''Livraisons Léa''),
    (2907018, 2906005, ''1AP01'', 3, ''ETABLISSEMENT'', ''NIC'', ''00014''),
    (2907019, 2906006, ''1TL01'', 1, ''ACTIVITE'', ''ACTIVITE_DECLAREE'', ''Livraison de repas à domicile.''),
    (2907020, 2906006, ''1CD02'', 2, ''ACTIVITE'', ''CODE_NAF'', ''5320Z'');', N'@aujourdhui datetime', @aujourdhui;
-- ================================================================ LE TRANSFERT (A1_T) ET L'EIRL (I1) ; lot 3 du plan-9ec7f16d, 22/12/2026
-- Les demandes : 9030003 D2690300003 (A1_T du guichet unique, sa saisie : l'ANCIEN etablissement AEPP en occurrence 1, le nouveau EPP en 2, comme les
-- quatre A1_T de RIG_DEV qui la gardent), 9030004 D2690300004 (I1, guichet), 9030007 D2690300007 (A1_C, guichet, dont le SIREN est celui d'un dossier
-- RADIE : la reprise apres cessation). Validees dans Apres/PROC_IMMATPP.gestes.
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_DESTINATION_ETBLS_CFE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_DESTINATION_ETBLS_CFE varchar(5) NULL;
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RGI'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''RGI'', YEAR(@aujourdhui), ''ALC'', 4, ''I'', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RC5'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut) VALUES (''RC5'', YEAR(@aujourdhui), ''LASC'', 2, ''F'', ''/'', 6, 1);
INSERT INTO v2.CODE_EVENEMENT_RCS (R_CODEEVENEM_VALEUR, R_CODEEVENEM_AMITEL)
SELECT v.c, NULL FROM (VALUES (''ITRCA''), (''IEIRL'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_EVENEMENT_RCS AS x WHERE x.R_CODEEVENEM_VALEUR = v.c);
UPDATE v2.CODE_EVENEMENT_RCS SET R_CODEEVENEM_BODACC_PP1 = ''A0022'', R_CODEEVENEM_BODACC_CATEGORIE_PP = ''IPPT'' WHERE R_CODEEVENEM_VALEUR = ''ITRCA'';
IF NOT EXISTS (SELECT 1 FROM v2.CODE_TARIF_BODACC WHERE R_CODETARIFB_VALEUR = ''2'')
    INSERT INTO v2.CODE_TARIF_BODACC (R_CODETARIFB_VALEUR, R_CODETARIFB_LIBELLE_ECRAN, R_CODETARIFB_MONTANT) VALUES (''2'', ''Transfert, mutation RCS A'', 70);
IF NOT EXISTS (SELECT 1 FROM v2.TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = ''A0022'')
    INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS) VALUES (''A0022'', ''2'');
-- Les articles (prix de RIG_DEV au 22/12/2026) : le 201 (39), la notification (46, 48), la taxe 832, l''EIRL (I1, 78).
-- Le dossier radie d''un ancien commercant : son SIREN 903000073 revient (motif 2, « reprise apres cessation »).
SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) VALUES (9031007, ''Physique''); SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, Patronyme, Prenom, FormeJuridique)
VALUES (9031007, 9031007, 2903501, ''903000073'', ''MME'', N''RETOUR Nadia'', N''RETOUR'', N''Nadia'', ''PP'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ProvisoirementSans, CompteurMaj,
    DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise, DateRadiation)
VALUES (9031007, 9031007, ''A1'', ''2015A09007'', ''903000073'', ''20150105'', ''1'', 0, 0, ''20200630'', ''1'', ''1'', 0, 0, 0, 0, 0, 0, 0, ''20200630'');
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, NumeroArrivee, DateArrivee, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
    (9030003, ''2026009303'', DATEADD(day, -12, CAST(@aujourdhui AS date)), ''A1_T'', ''1'', ''1'', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_NUM_LIAISON, DMND_ID_ACTRC, DMND_EN_COURS) VALUES
    (9030003, ''D2690300003'', ''Elsa VOYAGE J00269030003'', ''Q'', ''A1_T'', DATEADD(day, -12, @aujourdhui), ''J00269030003'', 9030003, 0),
    (9030004, ''D2690300004'', ''CONSEIL Luc'', ''A'', ''I1'', DATEADD(day, -13, @aujourdhui), NULL, NULL, 0),
    (9030007, ''D2690300007'', ''RETOUR Nadia'', ''A'', ''A1_C'', DATEADD(day, -14, @aujourdhui), NULL, NULL, 0);
INSERT INTO v2.ETAPE (ETP_ID_ETP, ETP_CODE, ETP_NUM_ORDRE, ETP_NUM_OCCURENCE, ETP_IDDMD) VALUES
    (9035101, ''1RA1'', 4, 1, 9030003), (9035102, ''2RIPP_S'', 8, 1, 9030003), (9035103, ''ETB_PCPEC'', 10, 1, 9030003), (9035104, ''ETB_PCPEC'', 10, 2, 9030003);
INSERT INTO v2.OPERATION (OPRTN_ID_OPRTN, OPRTN_ID_ETP, OPRTN_CODE, OPRTN_NUM_ORDRE) VALUES
    (9036101, 9035101, ''RDOS_1C'', 1), (9036102, 9035102, ''RIPP_1C'', 1), (9036103, 9035103, ''ETB_PCPEC'', 1), (9036104, 9035104, ''ETB_PCPEC'', 1), (9036105, 9035104, ''RAEE_1C'', 2);
INSERT INTO v2.ULT (ULT_ID_ULT, ULT_ID_OPRTN, ULT_CODE, ULT_NUM_ORDRE, ULT_TABLE, ULT_ATTRIBUT, ULT_VALEUR)
SELECT 9037100 + v.n, 9036100 + v.o, ''BANC'', v.n, v.t, v.a, v.v FROM (VALUES
    (1, 1, ''ACTION_RCS'', ''DATE_ARRIVEE'', ''20/11/2026''), (2, 1, ''DOSSIER_RCS'', ''SIREN'', ''903000032''), (3, 1, ''DOSSIER_RCS'', ''AUTO_ENTREPRENEUR'', ''1''),
    (4, 1, ''DOSSIER_RCS'', ''DATE_PREMIERE_IMMATRICULATION'', ''05/09/2020''), (5, 1, ''EVENEMENT_RCS'', ''DATE_EFFET'', ''18/11/2026''),
    (6, 2, ''INSCRIT_PP'', ''CIVILITE'', ''MME''), (7, 2, ''INSCRIT_PP'', ''PATRONYME'', ''VOYAGE''), (8, 2, ''INSCRIT_PP'', ''PRENOMS_ETAT_CIVIL'', ''Elsa Sonia''),
    (9, 2, ''INSCRIT_PP'', ''NOM_USAGE'', ''VOYAGE-DEPART''), (10, 2, ''INSCRIT_PP'', ''DATE_NAISSANCE'', ''05/09/1990''), (11, 2, ''INSCRIT_PP'', ''LIEU_NAISSANCE'', ''ECHIROLLES''),
    (12, 2, ''ADRESSE_BASE'', ''ID_ADRBS'', ''9033996@9 chemin Neuf'' + CHAR(13) + CHAR(10) + ''38210 MONTAUD''),
    (13, 3, ''ETABLISSEMENT'', ''TYPE_ADRESSE'', ''AEPP''), (14, 3, ''ETABLISSEMENT'', ''CODE_GREFFE'', ''1704''), (15, 3, ''ETABLISSEMENT'', ''NIC'', ''00019''),
    (16, 3, ''ADRESSE_BASE'', ''ID_ADRBS'', ''9033995@2 quai Vieux'' + CHAR(13) + CHAR(10) + ''17000 LA ROCHELLE''),
    (17, 4, ''ETABLISSEMENT'', ''TYPE_ADRESSE'', ''EPP''), (18, 4, ''ETABLISSEMENT'', ''DATE_DEBUT'', ''18/11/2026''), (19, 4, ''ETABLISSEMENT'', ''NIC'', ''00027''),
    (20, 4, ''ADRESSE_BASE'', ''ID_ADRBS'', ''9033996@9 chemin Neuf'' + CHAR(13) + CHAR(10) + ''38210 MONTAUD''),
    (21, 5, ''ACTIVITE'', ''ACTIVITE_DECLAREE'', ''Vente de bijoux fantaisie.'')) AS v (n, o, t, a, v);', N'@aujourdhui datetime', @aujourdhui;
