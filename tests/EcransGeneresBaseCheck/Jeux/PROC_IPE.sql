-- Jeu de LecteurInjonctionsDePayer et EcrivainInjonctionsDePayer (« Injonction de payer », PROC_IPE), lot 5 du plan « RIG v3 100 %
-- fonctionnel » (plan-676a4b19). Identifiants 1 500 1xx (lot 5 : 1 500 000 a 1 599 999).
-- Ce jeu est joue AVANT ceux de JOIN, LIBAFFAIRE et MJUD (ordre des noms) : les tables qu'ils creent aussi le sont ici a
-- l'IDENTIQUE de leur CREATE (PROC_JOIN.sql, PROC_MJUD.sql, PROC_LIBAFFAIRE.sql), puis recoivent les colonnes de ce lot
-- (nullables, types de RIG_DEV, INFORMATION_SCHEMA.COLUMNS de la copie de dev, lu le 26/11/2026).
-- Le code affaire du banc IP15 numerote dans la serie JRI15 : aucun autre ecran ne lit ce type de numero de role (MJUD, JOIN,
-- XXAFF, XAFF, mots directeurs : listes fermees), et les parties de ce jeu n'ont pas de designation (PROC_PARTIES ne lit que
-- les parties designees) -- ce jeu n'entre dans l'ecran d'aucun autre.
IF OBJECT_ID(N'v2.PARTIE') IS NULL
    CREATE TABLE v2.PARTIE (PRT_ID_PRT int NOT NULL PRIMARY KEY, PRT_ID_INSTN int NOT NULL, PRT_NUM_ORDRE smallint NOT NULL,
        PRT_CIVILITE varchar(7) NOT NULL, PRT_DESIGNATION varchar(512) NULL, PRT_NOM varchar(512) NULL, PRT_SIREN varchar(10) NULL,
        PRT_MODE_PRESENTATION varchar(3) NULL, PRT_QUALIF_PARTIE varchar(5) NOT NULL, PRT_DATE_ACTE datetime NULL);
IF COL_LENGTH('v2.PARTIE', 'PRT_NOM') IS NULL ALTER TABLE v2.PARTIE ADD PRT_NOM varchar(512) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_EDITION_JUGEMENT') IS NULL ALTER TABLE v2.PARTIE ADD PRT_EDITION_JUGEMENT varchar(5) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_MANDATAIRE_EDITION_JUGEMENT') IS NULL ALTER TABLE v2.PARTIE ADD PRT_MANDATAIRE_EDITION_JUGEMENT varchar(5) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT') IS NULL ALTER TABLE v2.PARTIE ADD PRT_MANDATAIRE_PLAI_EDITION_JUGEMENT varchar(5) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_COPIE_DECISION') IS NULL ALTER TABLE v2.PARTIE ADD PRT_COPIE_DECISION bit NULL;

-- Les compteurs (num.Compteur, NUM-001) : la serie JRI15 du code affaire IP15 (structure « ALC », lettre IP, chrono sur 5,
-- comme JRIP dans la copie de dev), le repertoire general JGAFF (« AC », 6) et les demandes DMD (« LAQC », lettre D) s'ils
-- manquent. Chrono NULL : le premier numero donne est Debut (0 par defaut : 2026IP00000 n'est pas lisible, d'ou Debut = 1).
EXEC sp_executesql N'
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JRI15'', 2026, ''ALC'', 4, ''IP'', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''JGAFF'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES (''JGAFF'', 2026, ''AC'', 4, 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''DMD'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''DMD'', 2026, ''LAQC'', 2, ''D'', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''ARRD'') INSERT INTO num.Compteur (Type, Annee, Jour, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''ARRD'', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), ''LAQC'', 2, ''A'', 5, 1);';

-- Les references : IP15 (type IP, repertoire general), CT15 (contentieux : refuse pour une IP, OPE_INSTANCE.cs:1663-1664),
-- IPX15 (type IP, serie JRX15 sans compteur : num.Attribuer refuse). Actes : R15 requete (ISO 02), A15 assignation (ISO 01).
EXEC sp_executesql N'
INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE,
    R_CODEAFFAIR_NUM_REPERTOIRE, R_CODEAFFAIR_NAT_AFF_PART) VALUES
    (''IP15'', ''Injonction du banc lot 5'', ''JRI15'', ''IP'', 1, ''0A''),
    (''CT15'', ''Contentieux du banc lot 5'', ''JRC15'', ''07'', 0, ''0A''),
    (''IPX15'', ''Injonction sans compteur'', ''JRX15'', ''IP'', 0, ''0A'');
INSERT INTO jeu.TypeActeProcedureV2 (R_CODEACTEPR_VALEUR, R_CODEACTEPR_LIBELLE_ECRAN, R_CODEACTEPR_ISO) VALUES
    (''R15'', ''Requête du banc lot 5'', ''02''), (''A15'', ''Assignation du banc lot 5'', ''01'');';

-- Les saisies existantes : 1500101 validee (V) en saisie directe ; 1500102 Tribunal digital validee ; 1500103 refusee (O) ;
-- 1500104 en attente (W) ; 1500105 interrompue (I) avec son instance et son demandeur seulement ; 1500106 supprimee (X) :
-- ecartee -- jumeau retenu : 1500105 ; 1500107 en cours (EstEnCours) sans instance : « À saisir » ; 1500108 une demande
-- d'un autre processus (MJUD) : ecartee -- jumeau : 1500101.
EXEC sp_executesql N'
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, IdAffaire, CreeLe) VALUES
    (1500101, ''D2615000101'', ''V'', ''IPE'', 0, 1500201, ''20260302''),
    (1500102, ''D2615000102'', ''V'', ''IPE_TRIDIG'', 0, 1500202, ''20260303''),
    (1500103, ''D2615000103'', ''O'', ''IPE_TRIDIG'', 0, 1500203, ''20260304''),
    (1500104, ''D2615000104'', ''W'', ''IPE_TRIDIG'', 0, 1500204, ''20260305''),
    (1500105, ''D2615000105'', ''I'', ''IPE'', 0, 1500205, ''20260306''),
    (1500106, ''D2615000106'', ''X'', ''IPE'', 0, 1500206, ''20260307''),
    (1500107, ''D2615000107'', ''Q'', ''IPE'', 1, 1500207, ''20260308''),
    (1500108, ''D2615000108'', ''V'', ''MJUD'', 0, 1500208, ''20260309'');
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_DATE_SAISINE_GREFFE, INSTN_ID_AFFRE, INSTN_TYPE_INSTANCE) VALUES
    (1500301, ''2026IP15301'', ''IPE ALPHA # IPE BETA'', ''IP15'', ''20260302'', 1500201, ''IP''),
    (1500302, ''2026IP15302'', ''IPE GAMMA # IPE DELTA'', ''IP15'', ''20260303'', 1500202, ''IP''),
    (1500303, ''2026IP15303'', ''IPE EPSILON # IPE ZETA'', ''IP15'', ''20260304'', 1500203, ''IP''),
    (1500305, ''2026IP15305'', ''IPE ETA'', ''IP15'', ''20260306'', 1500205, ''IP''),
    (1500306, ''2026IP15306'', ''IPE THETA'', ''IP15'', ''20260307'', 1500206, ''IP'');';
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_QUALIF_PARTIE) VALUES
    (1500401, 1500305, 1, 'PM', NULL, 'DOIP'), (1500402, 1500303, 1, 'PM', NULL, 'DOIP'), (1500403, 1500303, 1, 'PM', NULL, 'FOIP');

-- ============================================================ LOT 9 du plan-0b5d53ce (03/12/2026) : la requete COMPLETE
-- Ce que EcrivainInjonctionsDePayer.cs lit en plus : la decision preparee (TYPE_DECISION, OUI/NON du code affaire), les chefs de
-- demande (CODE_CHEF, CHEF_DEMANDE), le juge, la facture (articles IPREQ / IPREQSUP / IPREQREFUS, leur composition et leurs
-- correspondances : ceux de RIG_DEV, lus le 03/12/2026 ; groupe de TVA 2300191 de PROC_ARTICLE.sql, periodes 4 a 6 de
-- PROC_DCA.sql), un client avocat en compte avec adresse, le dossier RCS du defendeur (KBis), le parametre d'edition du KBis, et la
-- requete recue du tribunal digital (la demande 1500104 en attente et sa formalite non traitee). Identifiants 1 500 9xx.
-- Tables creees par des jeux joues avant (PROC_DBE_INJ, PROC_CHM, PROC_DCA, PROC_BORDLR) : seules leurs colonnes manquantes s'ajoutent,
-- types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS, 03/12/2026).
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_DSRCS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_DSRCS int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_NINSC') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_NINSC int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_RPRTR') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_RPRTR int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_ADRBS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_ADRBS int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_CLIEN') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_CLIEN int NULL;
IF OBJECT_ID(N'v2.PARAMETRE_EDITION') IS NULL
    CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(50) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(255) NOT NULL);
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_TYPE_GENERATION') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_TYPE_GENERATION varchar(30) NULL;
IF OBJECT_ID(N'v2.DEMAT_TRIBUNAL_DIGITAL_CREFO') IS NULL
    CREATE TABLE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO (DTDCREFO_ID_DTDCREFO int NOT NULL PRIMARY KEY, DTDCREFO_DATE_CREATION datetime NOT NULL,
        DTDCREFO_ID_DMND int NULL, DTDCREFO_NUM_AFFAIRE varchar(20) NULL);
IF COL_LENGTH('v2.DEMAT_TRIBUNAL_DIGITAL_CREFO', 'DTDCREFO_ETAT_DEMAT') IS NULL ALTER TABLE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO ADD DTDCREFO_ETAT_DEMAT varchar(2) NULL;
-- Ce jeu cree la table avant PROC_TRANSDOC.sql, dont les lignes ignorent l'etat de traitement : par defaut « A » (acceptee), comme
-- PROC_VTRID.sql les dit acceptees quand il ajoute lui-meme la colonne -- sinon elles entreraient dans ses « Demandes reçues ».
IF COL_LENGTH('v2.DEMAT_TRIBUNAL_DIGITAL_CREFO', 'DTDCREFO_ETAT_TRAITEMENT_RIG') IS NULL
    ALTER TABLE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO ADD DTDCREFO_ETAT_TRAITEMENT_RIG varchar(2) NULL CONSTRAINT DF_BANC_IPE_ETAT_TRAITEMENT DEFAULT ('A');
IF COL_LENGTH('v2.DEMAT_TRIBUNAL_DIGITAL_CREFO', 'DTDCREFO_DATE_TRAITEMENT_RIG') IS NULL ALTER TABLE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO ADD DTDCREFO_DATE_TRAITEMENT_RIG datetime NULL;
IF COL_LENGTH('v2.DEMAT_TRIBUNAL_DIGITAL_CREFO', 'DTDCREFO_TYPE_FORMALITE') IS NULL ALTER TABLE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO ADD DTDCREFO_TYPE_FORMALITE varchar(20) NULL;
IF COL_LENGTH('v2.DEMAT_TRIBUNAL_DIGITAL_CREFO', 'DTDCREFO_NUM_CREFO') IS NULL ALTER TABLE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO ADD DTDCREFO_NUM_CREFO varchar(30) NULL;
IF COL_LENGTH('v2.DEMAT_TRIBUNAL_DIGITAL_CREFO', 'DTDCREFO_ID_DMND') IS NULL ALTER TABLE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO ADD DTDCREFO_ID_DMND int NULL;
IF COL_LENGTH('v2.DEMAT_TRIBUNAL_DIGITAL_CREFO', 'DTDCREFO_TYPE_REJET') IS NULL ALTER TABLE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO ADD DTDCREFO_TYPE_REJET varchar(20) NULL;
IF COL_LENGTH('v2.DEMAT_TRIBUNAL_DIGITAL_CREFO', 'DTDCREFO_MOTIF_REJET') IS NULL ALTER TABLE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO ADD DTDCREFO_MOTIF_REJET varchar(300) NULL;
IF COL_LENGTH('v2.DEMAT_TRIBUNAL_DIGITAL_CREFO', 'DTDCREFO_ID_INSTN') IS NULL ALTER TABLE v2.DEMAT_TRIBUNAL_DIGITAL_CREFO ADD DTDCREFO_ID_INSTN int NULL;
IF OBJECT_ID(N'v2.DEMAT_ORIGINE') IS NULL
    CREATE TABLE v2.DEMAT_ORIGINE (DEMOR_VALEUR varchar(40) NOT NULL PRIMARY KEY, DEMOR_LIBELLE varchar(200) NOT NULL, DEMOR_IPDEMAT bit NOT NULL,
        DEMOR_RPVA bit NOT NULL, DEMOR_TRIDIG bit NOT NULL);

-- Les references : IP15 permet les types IPA* et IPR* (comme PDIP de la copie de dev) -- CTXIPE, connu, n'y est pas : refuse ; IPAT
-- (acceptation totale : sens ACCTT, piece numerisee IP / AUTRE / President) son jumeau ; les codes chefs IPPRIN et IPPEN (textes de
-- RIG_DEV), IPOLD inutilisable en saisie ; l'origine demat TRIDIG. Le juge des gestes est JIP18 de PROC_SURVIP.sql (les .gestes se jouent
-- apres tous les .sql) : un juge de plus entrerait dans la liste de PROC_RAPPACTEUR.
EXEC sp_executesql N'
UPDATE jeu.TypeAffaireV2 SET R_CODEAFFAIR_TYPE_DECISION_OUI = ''IPA*;IPR*'' WHERE R_CODEAFFAIR_VALEUR = ''IP15'';
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_ACCEPTE, R_TYPEDECISI_NATURE_DOC_GED, R_TYPEDECISI_TYPE_DEPOSANT_GED,
    R_TYPEDECISI_NOM_DEPOSANT_GED, R_TYPEDECISI_RESSORT, R_TYPEDECISI_AVANT_DIRE_DROIT, R_TYPEDECISI_CONTRADICTOIRE, R_TYPEDECISI_AVEC_PIECE_NUMERISE,
    R_TYPEDECISI_UTILISABLE_SAISIE)
SELECT v, l, a, n, t, p, ''0'', ''0'', NULL, 1, 1 FROM (VALUES
    (''IPAT'', ''IP acceptation totale'', 1, ''IP'', ''AUTRE'', ''Président''),
    (''CTXIPE'', ''Jugement contentieux du banc IPE'', 1, NULL, NULL, NULL)) AS x (v, l, a, n, t, p)
WHERE NOT EXISTS (SELECT 1 FROM jeu.TypeDecisionV2 AS d WHERE d.R_TYPEDECISI_VALEUR = x.v);
INSERT INTO jeu.TypeChefV2 (R_CODECHEF_VALEUR, R_CODECHEF_TEXTE_DEMANDE, R_CODECHEF_UTILISABLE_SAISIE)
SELECT v, t, u FROM (VALUES (''IPPRIN'', ''- la somme de [Somme] € en principal'', 1),
    (''IPPEN'', ''- la somme de [Somme] € au titre des pénalités de retard'', 1), (''IPOLD'', ''- ancien chef'', 0)) AS x (v, t, u)
WHERE NOT EXISTS (SELECT 1 FROM jeu.TypeChefV2 AS c WHERE c.R_CODECHEF_VALEUR = x.v);
INSERT INTO v2.DEMAT_ORIGINE (DEMOR_VALEUR, DEMOR_LIBELLE, DEMOR_IPDEMAT, DEMOR_RPVA, DEMOR_TRIDIG)
SELECT ''TRIDIG'', ''Enrôlement d''''instance dématerialisée via Tribunal Digital'', 0, 0, 1 WHERE NOT EXISTS (SELECT 1 FROM v2.DEMAT_ORIGINE WHERE DEMOR_VALEUR = ''TRIDIG'');
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION)
SELECT ''LOT1_KBISXML_1_PDF'', ''KBiX'', ''RIG_LOT_UN'' WHERE NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''LOT1_KBISXML_1_PDF'');';

-- Les articles de l'IP (RIG_DEV) : 26-IPREQ (titre : 26-14, 26-15, 26-16), 26-IPREQSUP (26-12, 26-9) ; les correspondances 18- -> 21- ->
-- 24- -> 26- (regroupements R-IPREQ, R-IPREQSUP, periodes de PROC_DCA.sql). PROC_ARTICLE et PROC_TARIFS listent tout article : leurs
-- .attendu et .recherches portent ces sept-la (lot 9). IPREQREFUS et JRECLAM (requete refusee du tribunal digital) : fin de ce jeu.
EXEC sp_executesql N'
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1500911, ''26-IPREQ'', ''Injonction sur requête'', 0, ''TI'', ''20250101'', ''A'', ''26-IPREQ'', 2300191),
    (1500912, ''26-IPREQSUP'', ''Avis communication ou notification supplémentaire de l''''injonction'', 0, ''TI'', ''20250101'', ''A'', ''26-IPREQSUP'', 2300191),
    (1500914, ''26-14'', ''Ordonnance d''''injonction de payer.'', 9.07, ''PR'', ''20250101'', ''A'', ''26-14'', 2300191),
    (1500915, ''26-15'', ''Forfait de transmission des ordonnances d''''injonction de payer.'', 7.05, ''PR'', ''20250101'', ''A'', ''26-15'', 2300191),
    (1500916, ''26-16'', ''Diligences relatives à l''''ordonnance, y compris l''''extrait d''''immatriculation (K bis ou L bis) ou un certificat de non-inscription, réception et conservation de la requête.'', 9.07, ''PR'', ''20250101'', ''A'', ''26-16'', 2300191),
    (1500917, ''26-12'', ''Copie certifiée conforme d''''une ordonnance'', 2.03, ''PR'', ''20250101'', ''A'', ''26-12'', 2300191),
    (1500918, ''26-9'', ''Convocation ou avis.'', 1.03, ''PR'', ''20250101'', ''A'', ''26-9'', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES
    (1500911, 1500914, 1), (1500911, 1500915, 1), (1500911, 1500916, 1), (1500912, 1500917, 1), (1500912, 1500918, 1);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1500921, ''18-IPREQ'', ''21-IPREQ'', ''20200501'', ''R-IPREQ'', 4), (1500922, ''21-IPREQ'', ''24-IPREQ'', ''20240501'', ''R-IPREQ'', 5),
    (1500923, ''24-IPREQ'', ''26-IPREQ'', ''20260302'', ''R-IPREQ'', 6),
    (1500924, ''18-IPREQSUP'', ''21-IPREQSUP'', ''20200501'', ''R-IPREQSUP'', 4), (1500925, ''21-IPREQSUP'', ''24-IPREQSUP'', ''20240501'', ''R-IPREQSUP'', 5),
    (1500926, ''24-IPREQSUP'', ''26-IPREQSUP'', ''20260302'', ''R-IPREQSUP'', 6);';

-- Le client avocat en compte IPEAVOCAT (adresse 1500931) ; le defendeur IPE DOSSIER SA, SIREN 515009001 : son dossier RCS 1500941
-- (entreprise 1500941, adresse 1500932) -- le KBis ; un SIREN sans dossier ni non-inscrit (515009999) : aucun lien, jumeau.
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, TypeSpecial, ValeurSpecial) VALUES
    (1500931, '9', NULL, NULL, 'rue du Palais', '38000', 'GRENOBLE', 'FRA', NULL, NULL),
    (1500932, '12', NULL, NULL, 'avenue du Dossier', '38000', 'GRENOBLE', 'FRA', NULL, NULL);
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, Statut, ModePaiement, AssujettiTva, ReleveFacture, EstComptePc, EstCompteWeb) VALUES
    (1500933, 'IPEAVOCAT', '411IPEAV', 'CABINET DU BANC IPE', NULL, 'C', 'ME', 'A', 'CH', 1, 1, 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
SET IDENTITY_INSERT rec.ClientAdresse ON;
INSERT INTO rec.ClientAdresse (Id, IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, TypeAdresse, Pays, IdAdresse) VALUES
    (1500934, 1500933, '9 rue du Palais', NULL, '38000', 'GRENOBLE', 1, 'P', 'FRA', 1500931);
SET IDENTITY_INSERT rec.ClientAdresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1500941, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, IdAdresse) VALUES (1500941, 1500941, '515009001', NULL, N'IPE DOSSIER SA', 1500932);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
VALUES (1500941, 1500941, 'B1', '2001B15941', '515009001', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;

-- La requete du tribunal digital : la demande 1500104 (IPE_TRIDIG en attente, sans instance) et sa formalite 1500951 non traitee
-- (etat de traitement NULL ; PROC_VTRID la liste dans ses « Demandes reçues », PROC_VTRID.attendu) ; 1500952 deja acceptee (A) :
-- refusee par le geste, jumeau 1500951.
EXEC sp_executesql N'
INSERT INTO v2.DEMAT_TRIBUNAL_DIGITAL_CREFO (DTDCREFO_ID_DTDCREFO, DTDCREFO_DATE_CREATION, DTDCREFO_ETAT_DEMAT, DTDCREFO_ETAT_TRAITEMENT_RIG,
    DTDCREFO_TYPE_FORMALITE, DTDCREFO_NUM_CREFO, DTDCREFO_ID_DMND) VALUES
    (1500951, DATEADD(DAY, -3, @aujourdhui), ''1'', NULL, ''TD_RQT_INJ_PAYER'', ''26001500951'', 1500104),
    (1500952, DATEADD(DAY, -3, @aujourdhui), ''1'', ''A'', ''TD_RQT_INJ_PAYER'', ''26001500952'', 1500103);', N'@aujourdhui datetime', @aujourdhui;

-- Lot 9 (plan-0b5d53ce, 03/12/2026) : les EVENEMENTS de creation du code affaire et leurs EDITIONS, l'ORDONNANCE de la decision
-- preparee, comme la demande 7032256 de RIG_DEV (NIP et IPPIECES survenus avec piece ; « Code barre : NIP », placet, « Code barre :
-- IPPIECES », KBis, ordonnance). Codes du banc : NIP15 (piece, nature IPREQ, sa maquette PLACET15 au document interne), IPP15 (piece,
-- sans maquette), IPA15 (sans piece, utilisable : l'evenement que l'agent ajoute), IPI15 (inutilisable en saisie : refuse, bloc 9b).
-- CODE_EVE_PRO, CEP_EDITION, PARAMETRE_EDITION et EVENEMENT_PROCEDURE existent deja (PROC_DBE_INJ, PROC_DEP, PROC_GCONV, tries avant).
-- Le parametre CODE_BARRE au format de RIG_DEV (lu le 03/12/2026) ; l'ordonnance ORDO15 du type IPAT (R_TYPEDECISI_PARAMETRE_EDITION).
IF COL_LENGTH('v2.CEP_EDITION', 'CEPED_CONDITION') IS NULL ALTER TABLE v2.CEP_EDITION ADD CEPED_CONDITION varchar(max) NULL;
EXEC sp_executesql N'
UPDATE jeu.TypeAffaireV2 SET R_CODEAFFAIR_CODE_EVE_PRO_CREA = ''NIP15;IPP15'' WHERE R_CODEAFFAIR_VALEUR = ''IP15'';
UPDATE jeu.TypeDecisionV2 SET R_TYPEDECISI_PARAMETRE_EDITION = ''ORDO15'' WHERE R_TYPEDECISI_VALEUR = ''IPAT'';
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES,
    R_CODEEVEPRO_NATURE_DOC_GED, R_CODEEVEPRO_TYPE_DEPOSANT_GED, R_CODEEVEPRO_UTILISABLE_SAISIE) VALUES
    (''NIP15'', ''Nouvelle IP (banc)'', ''I'', 1, ''IPREQ'', ''AUTRE'', 1), (''IPP15'', ''Pieces de l IP (banc)'', ''I'', 1, ''IPPIECES'', ''AUTRE'', 1),
    (''IPA15'', ''Evenement ajoute (banc)'', ''I'', 0, NULL, NULL, 1), (''IPI15'', ''Evenement hors saisie (banc)'', ''I'', 0, NULL, NULL, 0);
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI, CEPED_CONDITION) VALUES
    (1500961, ''NIP15'', ''I'', ''PLACET15'', ''DI'', NULL);
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''CODE_BARRE'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION, PRMED_LISTE) VALUES
    (''CODE_BARRE'', N''Code barre'', ''FUSION_RIG'', N''<PARAMETRES CODE_PROCESSUS="EDIT_EPI" CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="3801_CODE_BARRE" AGRAFAGE="0" RECTO_VERSO="0" TYPE_GENERATION="FUSION_RIG" NOMBRE_EXEMPLAIRES="1" IMPRESSION="1" AFFICHER_AVANT_IMPRESSION="0" LIBELLE_DOCUMENT="Code barre" READ_ONLY="0" NE_PAS_GENERER="0" GROUPAGE_AUTOMATIQUE="0" NON_SUPPRESSIBLE="0" />'');
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION, PRMED_LISTE) VALUES
    (''PLACET15'', N''Placet des injonctions de payer'', ''FUSION_RIG'', N''<PARAMETRES LIBELLE_DOCUMENT="Placet des injonctions de payer" TYPE_GENERATION="FUSION_RIG" CODE_MAQUETTE="LOT2_IP_PLACET_A4" CODE_PROCESSUS="EDIT_INS" CODE_ENTITE_SOURCE="INSTANCE" IMPRESSION="1" NOMBRE_EXEMPLAIRES="1" />''),
    (''ORDO15'', N''Ordonnance IP acceptation totale'', ''FUSION_RIG'', N''<PARAMETRES LIBELLE_DOCUMENT="Ordonnance IP acceptation totale" TYPE_GENERATION="FUSION_RIG" CODE_MAQUETTE="3801_IP_ACCTT" CODE_PROCESSUS="EDIT_DJ" CODE_ENTITE_SOURCE="DECI_JUDICIAIRE" />'');';

-- Lot 9 (plan-0b5d53ce, 03/12/2026) : une requete du tribunal digital REFUSEE et ses FRAIS DE REJET (DoGenererLesArticlesRefusee,
-- PROC_IPE.cs:290-298) : la demande 1500109 en attente (W) et sa formalite 1500953 non traitee ; son evenement attendu JURECLAM
-- a deux reclamations (EVENEMENT_ATTENDU_DETAIL), precede d'un RETOURNER sans detail, qu'ecarte Demande.EvenementAttendu
-- (Demande.cs:1852-1860) : JRECLAM x 2. Tables et lignes au format de RIG_DEV (demande 4905425 : JURECLAM et RETOURNER, lu le
-- 03/12/2026). Les articles 26-IPREQREFUS (titre : 26-1, 26-9) et 26-JRECLAM (titre : 26-1), leur composition et leurs
-- correspondances 18- -> 21- -> 24- -> 26- : ceux de RIG_DEV (ARTICLE, ARTICLE_COMPOSITION, ARTICLE_CORRESP, lus le 03/12/2026).
-- Les deux tables : la definition de PROC_DAS.sql et PROC_DCA.sql, joues avant (identifiants IDENTITY, comme RIG_DEV) ; leurs lignes
-- inserees sans identifiant, celui de l'evenement JURECLAM relu par SCOPE_IDENTITY pour ses reclamations.
EXEC sp_executesql N'
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, IdAffaire, CreeLe) VALUES
    (1500109, ''D2615000109'', ''W'', ''IPE_TRIDIG'', 0, 1500209, ''20260310'');
INSERT INTO v2.DEMAT_TRIBUNAL_DIGITAL_CREFO (DTDCREFO_ID_DTDCREFO, DTDCREFO_DATE_CREATION, DTDCREFO_ETAT_DEMAT, DTDCREFO_ETAT_TRAITEMENT_RIG,
    DTDCREFO_TYPE_FORMALITE, DTDCREFO_NUM_CREFO, DTDCREFO_ID_DMND) VALUES
    (1500953, DATEADD(DAY, -2, @aujourdhui), ''1'', NULL, ''TD_RQT_INJ_PAYER'', ''26001500953'', 1500109);
INSERT INTO rcs.Reclamation (IdDemande, TypeReclamation, EstSurvenue) VALUES (1500109, ''RETOURNER'', 1);
INSERT INTO rcs.Reclamation (IdDemande, TypeReclamation, EstSurvenue) VALUES (1500109, ''JURECLAM'', 1);
DECLARE @jureclam int = SCOPE_IDENTITY();
INSERT INTO rcs.ReclamationSuite (IdReclamation, TraiteeLe, EtatDemande) VALUES
    (@jureclam, ''20260311'', ''O''), (@jureclam, ''20260312'', ''O'');
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1500981, ''26-IPREQREFUS'', ''Injonction sur requête refusée'', 0, ''TI'', ''20250101'', ''A'', ''26-IPREQREFUS'', 2300191),
    (1500982, ''26-JRECLAM'', ''Frais de réclamation'', 0, ''TI'', ''20250101'', ''A'', ''26-JRECLAM'', 2300191),
    (1500983, ''26-1'', ''Acte de greffe.'', 1.03, ''PR'', ''20250101'', ''A'', ''26-1'', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES
    (1500981, 1500983, 1), (1500981, 1500918, 1), (1500982, 1500983, 1);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1500984, ''18-IPREQREFUS'', ''21-IPREQREFUS'', ''20200501'', ''R-IPREQREFUS'', 4), (1500985, ''21-IPREQREFUS'', ''24-IPREQREFUS'', ''20240501'', ''R-IPREQREFUS'', 5),
    (1500986, ''24-IPREQREFUS'', ''26-IPREQREFUS'', ''20260302'', ''R-IPREQREFUS'', 6),
    (1500987, ''18-JRECLAM'', ''21-JRECLAM'', ''20200501'', ''R-JRECLAM'', 4), (1500988, ''21-JRECLAM'', ''24-JRECLAM'', ''20240501'', ''R-JRECLAM'', 5),
    (1500989, ''24-JRECLAM'', ''26-JRECLAM'', ''20260302'', ''R-JRECLAM'', 6);', N'@aujourdhui datetime', @aujourdhui;
