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
-- L'evenement en personne physique (ICRE, IRCRE : R_CODEEVENEM_BODACC_PP1 = A0010, categorie CPP ; leurs colonnes PM sont vides dans RIG_DEV).
-- L'annonce d'un commercant : son identite, son nom commercial, l'adresse de son etablissement principal (annonce 743901 de RIG_DEV).
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_PATRONYME') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_PATRONYME varchar(70) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_PRENOMS_ETAT_CIVIL') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_PRENOMS_ETAT_CIVIL varchar(62) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_NOM_USAGE') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_NOM_USAGE varchar(70) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_NOM_COMMERCIAL') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_NOM_COMMERCIAL varchar(2048) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_ID_ADRBS_EP') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_ID_ADRBS_EP int NULL;
-- L'etablissement d'un commercant (ETBLS_ORIGINE_FONDS C, MODE_EXPLOITATION D, NOM_COMMERCIAL).

-- ---------------------------------------------------------------- LES DONNEES
EXEC sp_executesql N'
-- Le compteur du numero de gestion d''un commercant (RGA « 2026A00932 » dans RIG_DEV : type A, comme RGB pour une societe).
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RGA'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''RGA'', YEAR(@aujourdhui), ''ALC'', 4, ''A'', 5, 2901);

-- Les evenements ICRE (« nouveau commercant ») et IRCRE (« reprise apres cessation ») et leur annonce A0010 (tarif 0), comme RIG_DEV.
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie, LibelleEdition, CodeInpi)
SELECT v.c, NULL, ''1'', ''1'' FROM (VALUES (''ICRE''), (''IRCRE'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre AS x WHERE x.Code = v.c);
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccPhysique = ''A0010'', CategorieBodaccPhysique = ''CPP'' WHERE Code IN (''ICRE'', ''IRCRE'');
IF NOT EXISTS (SELECT 1 FROM v2.TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = ''A0010'')
    INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS) VALUES (''A0010'', ''0'');

-- Les articles de la facture d''un commercant (RIG_DEV, facture 26-019280 de D2608300090) : le titre 26-RCIPP sans composition (son
-- commentaire « PP <NOM> »), l''immatriculation par creation 26-41 (18,12 HT, le 201 BIS de RIG v2 ; libelles de RIG_DEV) ; correspondances 21 -> 24 -> 26.
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES
    (2903101, ''26-RCIPP'', ''Immatriculation d''''une personne physique'', 0, ''TI'', ''20260302'', ''A'', 2300191),
    (2903102, ''26-41'', ''Immatriculation principale par création d''''une entreprise, personne physique'', 18.12, ''PR'', ''20260302'', ''A'', 2300191);
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticle, CodeArticleRemplace, DateDebut, Regroupement, IdPeriodeTarif) VALUES
    (2903401, ''21-RCIPP'', ''24-RCIPP'', ''20240501'', ''R-RCIPP'', 5), (2903402, ''24-RCIPP'', ''26-RCIPP'', ''20260302'', ''R-RCIPP'', 6),
    (2903403, ''21-41'', ''24-41'', ''20240501'', ''R-201bis'', 5), (2903404, ''24-41'', ''26-41'', ''20260302'', ''R-201bis'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
-- L''acte de greffe 21-1 (26-1, pose par PROC_IMMAT.sql) que le refus d''une A1_C ou d''une B1_T facture sans le titre en composition (refus
-- D2607900022 et D2605400965 de RIG_DEV : RCRET, 1, 806) ; correspondances 21 -> 24 -> 26 de RIG_DEV (R-101).
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticle, CodeArticleRemplace, DateDebut, Regroupement, IdPeriodeTarif)
SELECT v.i, v.b, v.c, v.d, ''R-101'', v.p FROM (VALUES (2903405, ''21-1'', ''24-1'', ''20240501'', 5), (2903406, ''24-1'', ''26-1'', ''20260302'', 6)) AS v (i, b, c, d, p)
WHERE NOT EXISTS (SELECT 1 FROM fac.CorrespondanceArticle AS x WHERE x.CodeArticleRemplace = v.b AND x.DateDebut = v.d);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;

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
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
VALUES (2901003, 2901003, ''A1'', ''2026A02800'', ''290100015'', DATEADD(day, -20, CAST(@aujourdhui AS date)), ''1'', 0,
    DATEADD(day, -20, CAST(@aujourdhui AS date)), ''1'', 0, 0, 1, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;

-- L''action d''arrivee de la demande de l''INPI (comme l''action 1550498 de la demande 7035488 : A1_C, sans dossier, etat 1).
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, NumeroArrivee, DateArrivee, CodeProcessus, EtatAction) VALUES
    (2901002, ''2026002902'', DATEADD(day, -2, CAST(@aujourdhui AS date)), ''A1_C'', ''1'');
SET IDENTITY_INSERT rcs.Action OFF;

-- Les demandes A1_C, creees il y a 1 a 21 jours : l''ordre de l''ecran est connu.
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, ValideeLe,
    NumeroLiaison, IdDossier, NumeroIndicatif, IdAction, EstEnCours) VALUES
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
INSERT INTO rcs.SaisieDemande (IdDemande, Rang, Etape, Occurrence, Operation, Champ, TableVisee, ColonneVisee, Valeur) VALUES
    (2901002, 1, ''1RA1'', 1, ''RACR_1A'', ''1DT02'', ''ACTION_RCS'', ''DATE_ARRIVEE'', ''01/12/2026''),
    (2901002, 2, ''1RA1'', 1, ''RDOS_1C'', ''1CD22'', ''DOSSIER_RCS'', ''MOTIF_IMMAT'', ''1''),
    (2901002, 3, ''1RA1'', 1, ''RDOS_1C'', ''G1SIR02'', ''DOSSIER_RCS'', ''SIREN'', ''290100023''),
    (2901002, 4, ''1RA1'', 1, ''RDOS_1C'', ''1CC01'', ''DOSSIER_RCS'', ''AUTO_ENTREPRENEUR'', ''1''),
    (2901002, 5, ''2RIPP_S'', 1, ''RIPP_1C'', ''1CV01'', ''INSCRIT_PP'', ''CIVILITE'', ''MME''),
    (2901002, 6, ''2RIPP_S'', 1, ''RIPP_1C'', ''1APUSAG'', ''INSCRIT_PP'', ''PATRONYME'', ''MARCHAND''),
    (2901002, 7, ''2RIPP_S'', 1, ''RIPP_1C'', ''1AP13'', ''INSCRIT_PP'', ''PRENOMS_ETAT_CIVIL'', ''Léa Marie''),
    (2901002, 8, ''2RIPP_S'', 1, ''RIPP_1C'', ''1AP11'', ''INSCRIT_PP'', ''NOM_USAGE'', ''MARCHAND''),
    (2901002, 9, ''2RIPP_S'', 1, ''RIPP_1C'', ''S6EF01'', ''ADRESSE_BASE'', ''ID_ADRBS'', ''2903990@3 rue des Lilas'' + CHAR(13) + CHAR(10) + ''38000 GRENOBLE''),
    (2901002, 10, ''2RIPP_S'', 1, ''RIPP_1C'', ''1DTNC'', ''INSCRIT_PP'', ''DATE_NAISSANCE'', ''12/05/1995''),
    (2901002, 11, ''2RIPP_S'', 1, ''RIPP_1C'', ''1LI01'', ''INSCRIT_PP'', ''LIEU_NAISSANCE'', ''GRENOBLE''),
    (2901002, 12, ''2RIPP_S'', 1, ''RIPP_1C'', ''1LI11'', ''INSCRIT_PP'', ''DEPARTEMENT_NAISS'', ''38''),
    (2901002, 13, ''2RIPP_S'', 1, ''RIPP_1C'', ''G1ADR21'', ''INSCRIT_PP'', ''PAYS'', ''FRA''),
    (2901002, 14, ''2RIPP_S'', 1, ''RIPP_1C'', ''1NT01'', ''INSCRIT_PP'', ''NATIONALITE'', ''FRA''),
    (2901002, 15, ''2RPAC_PP'', 1, ''RPAC_PP'', ''1CD02'', ''ACTIVITE'', ''CODE_NAF'', ''5320Z''),
    (2901002, 16, ''ETB_PCPEC'', 1, ''ETB_PCPEC'', ''1DT01'', ''ETABLISSEMENT'', ''DATE_DEBUT'', ''28/11/2026''),
    (2901002, 17, ''ETB_PCPEC'', 1, ''ETB_PCPEC'', ''1AP01'', ''ETABLISSEMENT'', ''NOM_COMMERCIAL'', ''Livraisons Léa''),
    (2901002, 18, ''ETB_PCPEC'', 1, ''ETB_PCPEC'', ''1AP01'', ''ETABLISSEMENT'', ''NIC'', ''00014''),
    (2901002, 19, ''ETB_PCPEC'', 1, ''RAEE_1C'', ''1TL01'', ''ACTIVITE'', ''ACTIVITE_DECLAREE'', ''Livraison de repas à domicile.''),
    (2901002, 20, ''ETB_PCPEC'', 1, ''RAEE_1C'', ''1CD02'', ''ACTIVITE'', ''CODE_NAF'', ''5320Z'');', N'@aujourdhui datetime', @aujourdhui;
-- ================================================================ LE TRANSFERT (A1_T) ET L'EIRL (I1) ; lot 3 du plan-9ec7f16d, 22/12/2026
-- Les demandes : 9030003 D2690300003 (A1_T du guichet unique, sa saisie : l'ANCIEN etablissement AEPP en occurrence 1, le nouveau EPP en 2, comme les
-- quatre A1_T de RIG_DEV qui la gardent), 9030004 D2690300004 (I1, guichet), 9030007 D2690300007 (A1_C, guichet, dont le SIREN est celui d'un dossier
-- RADIE : la reprise apres cessation). Validees dans Apres/PROC_IMMATPP.gestes.
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RGI'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''RGI'', YEAR(@aujourdhui), ''ALC'', 4, ''I'', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RC5'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, Separateur, TailleChrono, Debut) VALUES (''RC5'', YEAR(@aujourdhui), ''LASC'', 2, ''F'', ''/'', 6, 1);
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie)
SELECT v.c, NULL FROM (VALUES (''ITRCA''), (''IEIRL'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre AS x WHERE x.Code = v.c);
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccPhysique = ''A0022'', CategorieBodaccPhysique = ''IPPT'' WHERE Code = ''ITRCA'';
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
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise, DateRadiation)
VALUES (9031007, 9031007, ''A1'', ''2015A09007'', ''903000073'', ''20150105'', ''1'', 0, ''20200630'', ''1'', 0, 0, 0, 0, 0, ''20200630'');
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO ref.Pays (Code, EstCee) SELECT ''DZA'', 0 WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = ''DZA'');
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, NumeroArrivee, DateArrivee, CodeProcessus, EtatAction) VALUES
    (9030003, ''2026009303'', DATEADD(day, -12, CAST(@aujourdhui AS date)), ''A1_T'', ''1'');
SET IDENTITY_INSERT rcs.Action OFF;
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, NumeroLiaison, IdAction, EstEnCours) VALUES
    (9030003, ''D2690300003'', ''Elsa VOYAGE J00269030003'', ''Q'', ''A1_T'', DATEADD(day, -12, @aujourdhui), ''J00269030003'', 9030003, 0),
    (9030004, ''D2690300004'', ''CONSEIL Luc'', ''A'', ''I1'', DATEADD(day, -13, @aujourdhui), NULL, NULL, 0),
    (9030007, ''D2690300007'', ''RETOUR Nadia'', ''A'', ''A1_C'', DATEADD(day, -14, @aujourdhui), NULL, NULL, 0);
INSERT INTO rcs.SaisieDemande (IdDemande, Rang, Etape, Occurrence, Operation, Champ, TableVisee, ColonneVisee, Valeur) VALUES
    (9030003, 1, ''1RA1'', 1, ''RDOS_1C'', ''BANC'', ''ACTION_RCS'', ''DATE_ARRIVEE'', ''20/11/2026''),
    (9030003, 2, ''1RA1'', 1, ''RDOS_1C'', ''BANC'', ''DOSSIER_RCS'', ''SIREN'', ''903000032''),
    (9030003, 3, ''1RA1'', 1, ''RDOS_1C'', ''BANC'', ''DOSSIER_RCS'', ''AUTO_ENTREPRENEUR'', ''1''),
    (9030003, 4, ''1RA1'', 1, ''RDOS_1C'', ''BANC'', ''DOSSIER_RCS'', ''DATE_PREMIERE_IMMATRICULATION'', ''05/09/2020''),
    (9030003, 5, ''1RA1'', 1, ''RDOS_1C'', ''BANC'', ''EVENEMENT_RCS'', ''DATE_EFFET'', ''18/11/2026''),
    (9030003, 6, ''2RIPP_S'', 1, ''RIPP_1C'', ''BANC'', ''INSCRIT_PP'', ''CIVILITE'', ''MME''),
    (9030003, 7, ''2RIPP_S'', 1, ''RIPP_1C'', ''BANC'', ''INSCRIT_PP'', ''PATRONYME'', ''VOYAGE''),
    (9030003, 8, ''2RIPP_S'', 1, ''RIPP_1C'', ''BANC'', ''INSCRIT_PP'', ''PRENOMS_ETAT_CIVIL'', ''Elsa Sonia''),
    (9030003, 9, ''2RIPP_S'', 1, ''RIPP_1C'', ''BANC'', ''INSCRIT_PP'', ''NOM_USAGE'', ''VOYAGE-DEPART''),
    (9030003, 10, ''2RIPP_S'', 1, ''RIPP_1C'', ''BANC'', ''INSCRIT_PP'', ''DATE_NAISSANCE'', ''05/09/1990''),
    (9030003, 11, ''2RIPP_S'', 1, ''RIPP_1C'', ''BANC'', ''INSCRIT_PP'', ''LIEU_NAISSANCE'', ''ECHIROLLES''),
    (9030003, 12, ''2RIPP_S'', 1, ''RIPP_1C'', ''BANC'', ''ADRESSE_BASE'', ''ID_ADRBS'', ''9033996@9 chemin Neuf'' + CHAR(13) + CHAR(10) + ''38210 MONTAUD''),
    (9030003, 13, ''ETB_PCPEC'', 1, ''ETB_PCPEC'', ''BANC'', ''ETABLISSEMENT'', ''TYPE_ADRESSE'', ''AEPP''),
    (9030003, 14, ''ETB_PCPEC'', 1, ''ETB_PCPEC'', ''BANC'', ''ETABLISSEMENT'', ''CODE_GREFFE'', ''1704''),
    (9030003, 15, ''ETB_PCPEC'', 1, ''ETB_PCPEC'', ''BANC'', ''ETABLISSEMENT'', ''NIC'', ''00019''),
    (9030003, 16, ''ETB_PCPEC'', 1, ''ETB_PCPEC'', ''BANC'', ''ADRESSE_BASE'', ''ID_ADRBS'', ''9033995@2 quai Vieux'' + CHAR(13) + CHAR(10) + ''17000 LA ROCHELLE''),
    (9030003, 17, ''ETB_PCPEC'', 2, ''ETB_PCPEC'', ''BANC'', ''ETABLISSEMENT'', ''TYPE_ADRESSE'', ''EPP''),
    (9030003, 18, ''ETB_PCPEC'', 2, ''ETB_PCPEC'', ''BANC'', ''ETABLISSEMENT'', ''DATE_DEBUT'', ''18/11/2026''),
    (9030003, 19, ''ETB_PCPEC'', 2, ''ETB_PCPEC'', ''BANC'', ''ETABLISSEMENT'', ''NIC'', ''00027''),
    (9030003, 20, ''ETB_PCPEC'', 2, ''ETB_PCPEC'', ''BANC'', ''ADRESSE_BASE'', ''ID_ADRBS'', ''9033996@9 chemin Neuf'' + CHAR(13) + CHAR(10) + ''38210 MONTAUD''),
    (9030003, 21, ''ETB_PCPEC'', 2, ''RAEE_1C'', ''BANC'', ''ACTIVITE'', ''ACTIVITE_DECLAREE'', ''Vente de bijoux fantaisie.'');', N'@aujourdhui datetime', @aujourdhui;
