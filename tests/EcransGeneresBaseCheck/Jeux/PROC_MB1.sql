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
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_DESCRIPTIF') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_DESCRIPTIF varchar(max) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_MONTANT') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_MONTANT money NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_MONNAIE') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_MONNAIE varchar(3) NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_ID_ADRBS_SP') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_ID_ADRBS_SP int NULL;
-- Lot 44 : le dirigeant modifie (DOMID « M », changement de fonction « F » / « Z »), l'etablissement ferme par une cessation, l'inscrit PM
-- dissous, la mention diffusable selon son code (CODE_MENTION), les journaux d'annonces legales (types de RIG_DEV).
-- DENO : l'ancienne dénomination de l'inscrit PM (INSCRIT_PM.AncienneDenomination, varchar(max) dans RIG_DEV).
IF OBJECT_ID(N'v2.JOURNAL_ANNONCES') IS NULL
    CREATE TABLE v2.JOURNAL_ANNONCES (R_JOURNALANN_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_JOURNALANN_LIBELLE_ECRAN varchar(35) NOT NULL);
-- La dispense de publication (ULT_GESTBTNBOD.cs:41-78) : INSCRIT_PM.PublicationBodacc (tinyint dans RIG_DEV ; PROC_IMMAT.sql l'ajoute
-- avant, en varchar(1)) et CODE_EVENEMENT_RCS.R_CODEEVENEM_BODACC_ASSOCIE_UNIQUE (bit, defaut 0, RigDatabase\dbo\Tables\CODE_EVENEMENT_RCS.sql:106).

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
IF NOT EXISTS (SELECT 1 FROM rcs.FonctionDirigeant WHERE Code = ''GERAN'')
    INSERT INTO rcs.FonctionDirigeant (Code, Libelle, EstRepresentantLegal) VALUES (''GERAN'', ''Gérant'', 1);
IF NOT EXISTS (SELECT 1 FROM rcs.FonctionDirigeant WHERE Code = ''LIQ'')
    INSERT INTO rcs.FonctionDirigeant (Code, Libelle, EstRepresentantLegal) VALUES (''LIQ'', ''Liquidateur'', 0);
UPDATE rcs.FonctionDirigeant SET LibelleDeveloppe = CASE Code WHEN ''GERAN'' THEN ''gérant'' ELSE ''liquidateur'' END
WHERE Code IN (''GERAN'', ''LIQ'');

-- Les articles de la facture d''une MB1 (factures 26-019364 et 26-019169 de RIG_DEV ; groupe de TVA 2300191 de PROC_ARTICLE.sql) : 26-RCMPM titre sans
-- composition, 26-44 (42,26 HT), la taxe 833 (25,62 HT dans ARTICLE comme dans RIG_DEV, facturée sans prix : sa charge B630 de 116 seule) ; 26-52 et les titres du refus sont ceux de PROC_IMMAT.sql.
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES
    (3203101, ''26-RCMPM'', ''Modification d''''une personne morale'', 0, ''TI'', ''20260302'', ''A'', 2300191),
    (3203102, ''26-44'', ''Inscriptions modificatives pour les personnes visées au numéro 1'', 42.26, ''PR'', ''20260302'', ''A'', 2300191),
    (3203103, ''833'', ''TAXES BODACC (Modification Société)'', 25.62, ''PR'', ''20070203'', ''A'', 2300191),
    (3203104, ''B630'', ''Taxe BODACC de la modification d''''une société'', 116.00, ''BO'', ''20180101'', ''A'', 1500291);
SET IDENTITY_INSERT fac.Article OFF;
INSERT INTO fac.ArticleComposant (IdArticle, IdArticleCompris, Quantite) VALUES (3203103, 3203104, 1);
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticle, CodeArticleRemplace, DateDebut, Regroupement, IdPeriodeTarif) VALUES
    (3203401, ''21-RCMPM'', ''24-RCMPM'', ''20240501'', ''R-RCMPM'', 5), (3203402, ''24-RCMPM'', ''26-RCMPM'', ''20260302'', ''R-RCMPM'', 6),
    (3203403, ''21-44'', ''24-44'', ''20240501'', ''R-201'', 5), (3203404, ''24-44'', ''26-44'', ''20260302'', ''R-201'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;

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
INSERT INTO jeu.InscritMoral (IdDossier, Denomination, FormeJuridique, PublicationBodacc) VALUES (3201001, ''MB1 ALPHA DISTRIBUTION'', ''SAS'', 1);
INSERT INTO jeu.Capital (IdInscrit, MonnaieCapital, MontantCapital, EstCapitalVariable)
SELECT pm.IdInscrit, ''EUR'', 10000, 0 FROM rcs.InscritMoral AS pm WHERE pm.IdDossier = 3201001;
INSERT INTO jeu.InscritMoral (IdDossier, Denomination, FormeJuridique, PublicationBodacc) VALUES (3200901, ''MB1 DELTA SERVICES'', ''SARL'', 1);
INSERT INTO jeu.Capital (IdInscrit, MonnaieCapital, MontantCapital, EstCapitalVariable)
SELECT pm.IdInscrit, ''EUR'', 5000, 0 FROM rcs.InscritMoral AS pm WHERE pm.IdDossier = 3200901;

-- Le siege et l''etablissement principal (NIC 00011, l''activite 3201001 de l''etablissement).
INSERT INTO jeu.Etablissement (Id, IdAdresse, IdDossier, TypeAdresse, EstSupprime, Ordre, Nic) VALUES
    (3201001, 3201501, 3201001, ''SPM'', 0, 1, ''00011''), (3201002, 3201501, 3201001, ''EPM'', 0, 1, ''00011''),
    (3200901, 3201503, 3200901, ''SPM'', 0, 1, ''00019''), (3200902, 3201503, 3200901, ''EPM'', 0, 1, ''00019'');
INSERT INTO jeu.Activite (Id, IdEtablissement, ActiviteDeclaree, CodeNaf, EstPermanente) VALUES
    (3201001, 3201002, ''Commerce de gros de fournitures'', ''4690Z'', 1), (3200901, 3200902, ''Nettoyage courant des batiments'', ''8121Z'', 1);

-- Les dirigeants : PRPM MARTIN Paul (rang 1) et DG DURAND Julie (rang 2).
INSERT INTO jeu.Dirigeant (Id, IdDossier, Ordre, EstSupprime, Fonction, IdAdresse, NumeroInfogreffe) VALUES
    (3201001, 3201001, 1, 0, ''PRPM'', 3201502, 1), (3201002, 3201001, 2, 0, ''DG'', 3201502, 2);
INSERT INTO jeu.DirigeantPhysique (Id, Civilite, Patronyme, Prenoms, NomUsage) VALUES
    (3201001, ''MR'', ''MARTIN'', ''Paul André'', ''MARTIN''), (3201002, ''MME'', ''DURAND'', ''Julie'', NULL);
-- Le gerant du dossier 3200901 : GERAN LEROY Marc (rang 1), qui devient liquidateur a la dissolution.
INSERT INTO jeu.Dirigeant (Id, IdDossier, Ordre, EstSupprime, Fonction, IdAdresse, NumeroInfogreffe) VALUES
    (3200901, 3200901, 1, 0, ''GERAN'', 3201504, 1);
INSERT INTO jeu.DirigeantPhysique (Id, Civilite, Patronyme, Prenoms, NomUsage) VALUES
    (3200901, ''MR'', ''LEROY'', ''Marc'', ''LEROY'');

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
INSERT INTO jeu.InscritMoral (IdDossier, Denomination, FormeJuridique, PublicationBodacc) VALUES
    (3200921, ''MB1 EPSILON UNIPERSONNELLE'', ''SARL'', 6), (3200931, ''MB1 ZETA NON PUBLIEE'', ''SAS'', 0);
INSERT INTO jeu.Capital (IdInscrit, MonnaieCapital, MontantCapital, EstCapitalVariable)
SELECT pm.IdInscrit, ''EUR'', 1000, 0 FROM rcs.InscritMoral AS pm WHERE pm.IdDossier IN (3200921, 3200931);
INSERT INTO jeu.Etablissement (Id, IdAdresse, IdDossier, TypeAdresse, EstSupprime, Ordre, Nic) VALUES
    (3200921, 3201505, 3200921, ''SPM'', 0, 1, ''00013''), (3200922, 3201505, 3200921, ''EPM'', 0, 1, ''00013''),
    (3200931, 3201505, 3200931, ''SPM'', 0, 1, ''00017''), (3200932, 3201505, 3200931, ''EPM'', 0, 1, ''00017'');

-- Les actions d''arrivee des demandes du guichet unique (numeros RA1 « 2026003201 », « 2026003202 »).
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, NumeroArrivee, DateArrivee, CodeProcessus, EtatAction) VALUES
    (3201001, 3201001, ''2026003201'', DATEADD(day, -3, CAST(@aujourdhui AS date)), ''MB1'', ''1''),
    (3201002, 3201001, ''2026003202'', DATEADD(day, -4, CAST(@aujourdhui AS date)), ''MB1'', ''1''),
    (3200901, 3200901, ''2026003209'', DATEADD(day, -1, CAST(@aujourdhui AS date)), ''MB1'', ''1'');
SET IDENTITY_INSERT rcs.Action OFF;

-- Les demandes MB1, creees il y a 1 a 12 jours : l''ordre de l''ecran est connu.
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, ValideeLe,
    NumeroLiaison, IdDossier, NumeroIndicatif, EstEnCours, IdAction) VALUES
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
IF NOT EXISTS (SELECT 1 FROM rcs.FonctionDirigeant WHERE Code = ''ASSO'')
    INSERT INTO rcs.FonctionDirigeant (Code, Libelle, EstRepresentantLegal) VALUES (''ASSO'', ''Associé'', 0);
UPDATE rcs.FonctionDirigeant SET LibelleDeveloppe = ''associé'' WHERE Code = ''ASSO'';
UPDATE rcs.FonctionDirigeant SET AvecCasier = 0 WHERE Code = ''ASSO'';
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
INSERT INTO jeu.InscritMoral (IdDossier, Denomination, FormeJuridique, PublicationBodacc) VALUES (3200941, ''SCI MD1 THETA'', ''SCI'', 1);
INSERT INTO jeu.Dirigeant (Id, IdDossier, Ordre, EstSupprime, Fonction, IdAdresse, NumeroInfogreffe) VALUES
    (3200941, 3200941, 1, 0, ''GERAN'', 3201502, 1), (3200942, 3200941, 2, 0, ''ASSO'', 3201502, 2), (3200943, 3200941, 3, 0, ''ASSO'', 3201502, 3), (3200944, 3200941, 4, 0, ''ASSO'', 3201502, 4);
INSERT INTO jeu.DirigeantPhysique (Id, Civilite, Patronyme, Prenoms, NomUsage) VALUES
    (3200941, ''MR'', ''ROUX'', ''Pierre'', ''ROUX''), (3200942, ''MR'', ''ROUX'', ''Pierre'', ''ROUX''), (3200943, ''MME'', ''ROUX'', ''Anne'', ''ROUX'');
INSERT INTO jeu.DirigeantMoral (Id, Denomination, FormeJuridique) VALUES (3200944, ''HOLDING IOTA'', ''SAS'');');
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, IdDossier, EstEnCours)
VALUES (3200914, 'D2632000914', NULL, 'A', 'MD1', DATEADD(day, -1, @aujourdhui), 3200941, 0);

-- LOT 1 du plan-30d57fd7 (23/12/2026) : l'objet social, l'exercice, l'associe unique, l'etablissement modifie et la seconde action des beneficiaires. La demande D2632000915 (guichet) du
-- dossier 3200921 « MB1 EPSILON UNIPERSONNELLE » (Apres, en dernier) ; son activite, celle du dossier ; les evenements comme dans RIG_DEV (objet du depot, sans rubrique BODACC).
EXEC sp_executesql N'
UPDATE rcs.DossierMorale SET ClotureStatutaire = ''3112'', EstAssocieUnique = 0 WHERE IdDossier = 3200921;
INSERT INTO jeu.Activite (Id, IdDossier, IdEtablissement, ActiviteDeclaree, EstPermanente) VALUES
    (3200921, 3200921, NULL, N''Vente de lampes'', 1), (3200922, 3200921, 3200922, N''Vente de lampes'', 1);
UPDATE rcs.Etablissement SET NomCommercial = ''EPSI'' WHERE Id = 3200922;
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
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, IdDossier, EstEnCours)
VALUES (3200915, 'D2632000915', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3200921, 0);
-- Lot 4 du plan-30d57fd7 (28/12/2026) : un établissement secondaire dont le siège est tenu à Chambéry (MB2, 9030201) et la notification de Chambéry sur une société d'ici (MY, 9030202, dossier 9030202). Identifiants 90302xx.
EXEC sp_executesql N'
INSERT INTO rcs.TypeEvenementRegistre (Code) SELECT v.c FROM (VALUES (''ENSE''), (''OETSN''), (''FETSN'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = v.c);
UPDATE rcs.TypeEvenementRegistre SET EstObjetDepot = 1, LibelleDeveloppe = CASE Code WHEN ''ENSE'' THEN N''Modification de l''''enseigne'' WHEN ''OETSN'' THEN N''Ouverture établissement secondaire sur notification'' ELSE N''Fermeture ets secondaire sur notification'' END,
    TypesRcs = CASE Code WHEN ''ENSE'' THEN ''A1;A2;AC;B1;B2;C1;C2;D1;D2'' ELSE ''A1;B1;C1;D1'' END WHERE Code IN (''ENSE'', ''OETSN'', ''FETSN'');
INSERT INTO rcs.TypeMention (Code, Nature, EstDiffusableKbis, EstDiffusableHistorique) SELECT v.c, ''O'', 0, 1 FROM (VALUES (''ENSE''), (''OETSN''), (''FETSN'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = v.c);
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES
    (9030201, ''26-MY'', ''Modification sur notification'', 0, ''TI'', ''20260302'', ''A'', 2300191);
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticle, CodeArticleRemplace, DateDebut, Regroupement, IdPeriodeTarif) VALUES (9030201, ''21-MY'', ''24-MY'', ''20240501'', ''R-MY'', 5), (9030202, ''24-MY'', ''26-MY'', ''20260302'', ''R-MY'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES (9030201, ''2'', ''R'', ''du Lac'', ''73000'', ''CHAMBERY'', ''FRA''), (9030202, ''6'', ''R'', ''des Ateliers'', ''38000'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (9030201, ''Morale''), (9030202, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, FormeJuridique) VALUES (9030201, 9030201, 9030201, ''903020100'', ''PM'', N''MB2 IOTA'', ''SAS''), (9030202, 9030202, 9030202, ''903020209'', ''PM'', N''MY KAPPA'', ''SAS'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (9030201, 9030201, ''B2'', ''2023B90321'', ''903020100'', ''20230115'', ''5'', 0, ''20230115'', ''1'', 0, 0, 0, 0, 0), (9030202, 9030202, ''B1'', ''2023B90322'', ''903020209'', ''20230115'', ''C'', 0, ''20230115'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO jeu.InscritMoral (IdDossier, Denomination, FormeJuridique, PublicationBodacc) VALUES (9030201, ''MB2 IOTA'', ''SAS'', 1), (9030202, ''MY KAPPA'', ''SAS'', 1);
INSERT INTO ref.Greffe (Code, Libelle) SELECT ''7301'', ''Chambery'' WHERE NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = ''7301'');
INSERT INTO jeu.Etablissement (Id, IdAdresse, IdDossier, TypeAdresse, EstSupprime, Ordre, Nic, Categorie, CodeGreffe) VALUES (9030201, 9030201, 9030201, ''HRM'', 0, 1, NULL, ''S'', ''7301''), (9030202, 9030202, 9030201, ''ESM'', 0, 1, ''00029'', ''ES'', NULL),
    (9030203, 9030202, 9030202, ''SPM'', 0, 1, ''00011'', NULL, NULL), (9030204, 9030202, 9030202, ''EPM'', 0, 1, ''00011'', NULL, NULL);
INSERT INTO jeu.Activite (Id, IdEtablissement, ActiviteDeclaree, CodeNaf, EstPermanente) VALUES (9030202, 9030202, N''Vente de skis'', ''4764Z'', 1), (9030204, 9030204, N''Atelier de bois'', ''1623Z'', 1)';
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, IdDossier, EstEnCours) VALUES (9030201, 'D2690302001', NULL, 'A', 'MB2', @aujourdhui, 9030201, 0), (9030202, 'D2690302002', NULL, 'A', 'MY', @aujourdhui, 9030202, 0),
    (9030203, 'D2690302003', NULL, 'A', 'MY', @aujourdhui, 9030202, 0);
