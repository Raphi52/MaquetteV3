-- Le jeu des COMPTES DE L'ACCUEIL (Alertes.cs, plan-000b8029, 17/12/2026) : une base a lui, jouee en un seul lot.
--   1. les tables V2 lues : les colonnes lues, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de la copie, lu le 17/12/2026) ;
--   2. les lignes. « compte N » : la ligne que compte l'alerte N ; les autres ne s'en ecartent que par ce que dit leur commentaire.

-- ============================================================ 1. LES TABLES
CREATE TABLE v2.DEMANDE (DMND_ID_DMND int NOT NULL PRIMARY KEY, DMND_ID_CTGR int NULL, DMND_NUM_DEMANDE varchar(11) NOT NULL, DMND_NOM varchar(255) NULL,
    DMND_ETAT_DEMANDE varchar(1) NOT NULL, DMND_CODE_PROSS varchar(40) NULL, DMND_NUM_LIAISON varchar(14) NULL);
CREATE TABLE v2.DEMAT_LIASSE_CFE (DMTLCF_ID_DMTLCF int NOT NULL PRIMARY KEY, DMTLCF_ID_DMND int NULL, DMTLCF_ORIGINE varchar(16) NULL, DMTLCF_NUM_LIAISON_EMETTEUR varchar(14) NULL, DMTLCF_ID_DMND_PJ int NULL);
CREATE TABLE v2.DEMAT_DAS (DMTDAS_ID_DMTDAS int NOT NULL PRIMARY KEY, DMTDAS_ID_DMND int NULL, DMTDAS_CODE_EMETTEUR varchar(20) NOT NULL);
CREATE TABLE v2.DEMAT_CREFO_PJ (DMCOPJ_ID_DMTLCF int NULL, DMCOPJ_ID_DMTDAS int NULL, DMCOPJ_GUID_GED_RIG uniqueidentifier NULL);
CREATE TABLE v2.DEMAT_MAJFO (MAJFO_ID_DMND int NULL, MAJFO_ID_DMTLCF int NULL, MAJFO_ID_DMTDAS int NULL, MAJFO_SENS varchar(1) NOT NULL, MAJFO_DATE_CREATION datetime NOT NULL);
CREATE TABLE v2.DEMAT_MAJFO_DCA (MAJFO_ID_DMND int NULL, MAJFO_SENS varchar(1) NOT NULL, MAJFO_DATE_CREATION datetime NOT NULL);
CREATE TABLE v2.EVENEMENT_ATTENDU (EVNAT_ID_EVNAT int NOT NULL PRIMARY KEY, EVNAT_ID_DMND int NULL);
CREATE TABLE v2.EVENEMENT_ATTENDU_DETAIL (EVATDT_ID_EVNAT int NULL, EVATDT_DATE_TRAITEMENT datetime NULL, EVATDT_DATE_RECEPTION datetime NULL);
CREATE TABLE v2.MOTIF_EVENEMENT (MTFEV_ID_EVNAT int NULL, MTFEV_ETAT_SURVENU bit NOT NULL);
CREATE TABLE v2.DEMAT_NOTIF (DMTNTF_ID_DMND int NULL);
CREATE TABLE v2.BRIS_NOTIF (BRSNTF_ID_DMND int NULL, BRSNTF_ETAT_TRAITEMENT varchar(2) NULL);
CREATE TABLE v2.NOTIFICATION_RCS_XML (NTFXML_ETAT_TRAITMENT varchar(2) NULL);
CREATE TABLE v2.RBE_DATA (ID int IDENTITY NOT NULL PRIMARY KEY, idDmnd int NULL);
CREATE TABLE v2.AVISIR (AVSIR_SIREN varchar(9) NULL, AVSIR_DATERECU datetime NULL, AVSIR_EVENEMENT varchar(3) NULL, AVSIR_INHIBE_EVENEMENT bit NOT NULL);
CREATE TABLE v2.INSCRIT_PM (INSPM_ID_DSRCS int NULL, INSPM_DENOMINATION_USAGE varchar(255) NULL);
CREATE TABLE v2.INSCRIT_PP (INSPP_ID_DSRCS int NULL, INSPP_PATRONYME varchar(100) NULL, INSPP_PRENOM_USAGE varchar(100) NULL);
CREATE TABLE v2.MENTION_OBSERVATION (MNTOB_ID_DSRCS int NULL, MNTOB_ID_ACTRC int NULL, MNTOB_CODE_MENTION varchar(5) NULL, MNTOB_DIFFUSABLE bit NOT NULL, MNTOB_DATE_MENTION datetime NULL);
CREATE TABLE v2.PASSAGE_CFE (PSSGC_ID_PSSCF int NOT NULL PRIMARY KEY);
CREATE TABLE v2.DIVERGENCE (DIVER_ID_DSRCS int NOT NULL, DIVER_STATUS int NOT NULL, DIVER_DATE_CREATION datetime NOT NULL);
CREATE TABLE v2.EXERCICE (EXRCC_ID_EXRCC int NOT NULL PRIMARY KEY, EXRCC_DATE_CLOTURE datetime NULL);
CREATE TABLE v2.CATEGORIE_DEPOT (R_CATEGORIED_VALEUR varchar(3) NOT NULL PRIMARY KEY, R_CATEGORIED_COMPTES_ANNUEL bit NULL);
CREATE TABLE v2.DEPOT_RCS (DPTRC_ID_DPTRC int NOT NULL PRIMARY KEY, DPTRC_ID_EXRCC int NULL, DPTRC_NUM_DEPOT varchar(12) NOT NULL, DPTRC_NUM_DEPOT_REMPLACE varchar(12) NULL,
    DPTRC_DATE datetime NOT NULL, DPTRC_CATEGORIE_DEPOT varchar(1) NOT NULL, DPTRC_DIFFUSABILITE_CONFIDENTIELLE bit NOT NULL, DPTRC_RESULTAT_CONFIDENTIEL bit NOT NULL,
    DPTRC_PRESENTATION_SIMPLIFIEE bit NULL, DPTRC_HISTO_DIFFU_CONFI bit NULL, DPTRC_HISTO_RESULTAT_CONFI bit NULL, DPTRC_HISTO_PRESENTATION_SIMPLIFIEE bit NULL);
CREATE TABLE v2.ACTE_DEPOSE (ACTDP_ID_ACDPS int IDENTITY NOT NULL PRIMARY KEY, ACTDP_ID_DPTRC int NULL, ACTDP_ABREGE_PIECE varchar(16) NOT NULL, ACTDP_GUID_VIDIGED uniqueidentifier NULL,
    ACTDP_SANS_DOCUMENT bit NOT NULL, ACTDP_CMDWEB_FLUX_ID int NULL, ACTDP_EDI_INFOGREFFE_Etat_GEIDE varchar(2) NULL, ACTDP_EDI_INFOGREFFE_Image_ATransferer bit NULL,
    ACTDP_SAISIE_BILAN_CodeRejet varchar(2) NULL, ACTDP_SAISIE_BILAN_DateSaisieTerminee datetime NULL);
CREATE TABLE v2.BODACC (BDCCR_ETAT_BODACC varchar(2) NULL, BDCCR_ID_EVNPR int NULL, BDCCR_CONTROLE_QUALITE varchar(255) NULL, BDCCR_CONTROLE_QUALITE_VERIFIE bit NOT NULL,
    BDCCR_TYPE_BODACC varchar(5) NULL, BDCCR_DATE_PUBLICITE datetime NULL);
CREATE TABLE v2.TYPE_BODACC (R_TYPEBODACC_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEBODACC_BORDEREAU varchar(3) NULL);
CREATE TABLE v2.KBIS_XML (KBIS_LIBELLE_ERREUR varchar(max) NULL, KBIS_IS_LAST bit NOT NULL, KBIS_CATEGORIE_ERREUR varchar(2) NULL);
CREATE TABLE v2.LIGNE_RAPP_GENE (LRPGN_ID_DMND int NULL, LRPGN_HEURE_FIN datetime NULL);
CREATE TABLE v2.TRANSACTION_BANQUE (TRSCT_ID_DMND int NULL, TRSCT_RESULTAT_TRSCT nvarchar(100) NULL);
CREATE TABLE v2.DEMANDE_EDITION (DMNED_ID_DMNED int NOT NULL PRIMARY KEY, DMNED_ID_DMND int NULL, DMNED_PHASE_TRAITEMENT varchar(10) NOT NULL, DMNED_ID_EMAIL_ENVOYE int NULL);
CREATE TABLE v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMEEE int NOT NULL PRIMARY KEY, DMEEE_ID_DMNED int NULL, DMEEE_ERREUR varchar(1000) NULL, DMEEE_DATE_ENVOI datetime NULL);
CREATE TABLE v2.DEMANDE_EDITION_EMAIL_RETRY (DMEER_ID_DMEEE int NOT NULL, DMEER_DATE_ENVOI datetime NULL, DMEER_IS_A_RENVOYER bit NOT NULL);
CREATE TABLE v2.MENU_ONGLET (MONGL_NOM varchar(40) NOT NULL PRIMARY KEY);
CREATE TABLE v2.MENU_SOUSMENU (MSSMNU_NOM varchar(40) NOT NULL PRIMARY KEY);
CREATE TABLE v2.MENU_ONGLET_SOUSMENU (MOSM_MONGL_NOM varchar(40) NOT NULL, MOSM_MSSMNU_NOM varchar(40) NOT NULL);
CREATE TABLE v2.MENU_SOUSMENU_PROCESSUS (MSMP_MSSMNU_NOM varchar(40) NOT NULL, MSMP_PROCF_CODE_PROC varchar(40) NOT NULL);

-- ============================================================ 2. LES LIGNES
DECLARE @j date = CONVERT(date, GETDATE()), @g uniqueidentifier = NEWID();

-- Les types de demande : 101 immatriculation, 102 range sous elle, 103 ni l'un ni l'autre. La V3 a ses propres numeros.
SET IDENTITY_INSERT rec.TypeDemande ON;
INSERT INTO rec.TypeDemande (Id, Reference, Niveau, IdActivite, LibelleEcran, CreationDossier, AffichageTous, DistributionAuto, AffichageDistribution, PrioriteGroupe, RegistreArrivee)
    VALUES (1, 'IMMAT', 3, NULL, 'Immatriculation', 0, 0, 0, 0, 0, 0), (2, 'CREA', 4, 1, 'Creation', 0, 0, 0, 0, 0, 0), (3, 'DEPOT', 3, NULL, 'Depot', 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.TypeDemande OFF;
INSERT INTO rec.Correspondance (BaseV2, TableV2, IdV2, TableV3, IdV3, IdTransfert)
    VALUES ('RIG_BANC_ALERTES', 'CATEGORIE', '101', 'rec.TypeDemande', '1', 1), ('RIG_BANC_ALERTES', 'CATEGORIE', '102', 'rec.TypeDemande', '2', 1), ('RIG_BANC_ALERTES', 'CATEGORIE', '103', 'rec.TypeDemande', '3', 1);

INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ID_CTGR, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_NUM_LIAISON) VALUES
    (1, 'D1', 103, 'Q', NULL, NULL),          -- compte 243 : arrivee du guichet, sans piece
    (2, 'D2', 103, 'Q', NULL, NULL),          -- sa piece est la, mais ce n'est pas une formalite du registre
    (3, 'D3', 103, 'V', NULL, NULL),          -- sans piece, mais validee
    (4, 'D4', NULL, 'Q', NULL, NULL),         -- sans piece, mais sans type
    (5, 'D5', 102, 'Q', NULL, NULL),          -- compte 235, une fois pour ses deux pieces
    (6, 'D6', 101, 'A', NULL, NULL),          -- compte 235
    (7, 'D7', 101, 'A', NULL, NULL),          -- sa piece n'est pas dans la GED
    (8, 'D8', NULL, 'Q', NULL, NULL),         -- compte 236
    (9, 'D9', NULL, 'A', NULL, NULL),         -- depot d'acte arrive, pas encore qualifie
    (10, 'D10', 101, 'N', NULL, NULL),        -- compte 245, deux fois : deux motifs pas encore survenus
    (11, 'D11', 101, 'N', NULL, NULL),        -- rien n'a ete recu
    (20, 'D20', NULL, 'Q', NULL, NULL),       -- compte 270, une fois pour ses deux liasses
    (21, 'D21', NULL, 'A', NULL, NULL),       -- pas du guichet unique
    (22, 'D22', NULL, 'V', NULL, NULL),       -- validee
    (23, 'D23', NULL, 'Q', NULL, 'B123'),     -- compte 282
    (24, 'D24', NULL, 'A', NULL, 'A1'),       -- compte 261
    (25, 'D25', NULL, 'Q', NULL, 'A2'),       -- compte 261
    (26, 'D26', NULL, 'Q', NULL, 'A3'),       -- un autre emetteur
    (27, 'D27', NULL, 'V', NULL, 'B9'),       -- validee
    (30, 'D30', NULL, 'W', NULL, NULL),       -- compte 217 : reponse apres la relance
    (31, 'D31', NULL, 'W', NULL, NULL),       -- reponse avant la DERNIERE relance
    (32, 'D32', NULL, 'I', NULL, NULL),       -- liasse rattachee comme piece
    (33, 'D33', NULL, 'N', NULL, NULL),       -- jamais relancee
    (34, 'D34', NULL, 'N', NULL, NULL),       -- compte 181
    (35, 'D35', NULL, 'N', NULL, NULL),       -- message du greffe, pas du declarant
    (36, 'D36', NULL, 'N', NULL, NULL),       -- compte 59
    (37, 'D37', NULL, 'I', NULL, NULL),       -- reponse avant la relance
    (38, 'D38', NULL, 'Q', 'DCADEMAT', NULL), -- compte 36
    (39, 'D39', NULL, 'A', 'DCADEMAT', NULL), -- pas encore qualifiee
    (40, 'D40', NULL, 'Q', NULL, NULL),       -- compte 37
    (41, 'D41', NULL, 'V', NULL, NULL),       -- validee
    (42, 'D42', NULL, 'A', NULL, NULL),       -- compte 37
    (43, 'D43', NULL, 'Q', NULL, NULL),       -- compte 191
    (44, 'D44', NULL, 'Q', NULL, NULL),       -- notification deja traitee
    (45, 'D45', NULL, 'Q', 'REPRIPM', NULL),  -- compte 223, une fois pour ses deux beneficiaires
    (46, 'D46', NULL, 'Q', 'REPRIPM', NULL),  -- sans beneficiaire a reprendre
    (47, 'D47', NULL, 'V', 'REPRIPM', NULL),  -- validee
    (48, 'D48', NULL, 'I', 'ALERTRCS', NULL), -- compte 38, une fois pour ses deux sous-menus
    (49, 'D49', NULL, 'I', 'ALERTJUD', NULL), -- range dans un autre onglet
    (50, 'D50', NULL, 'Q', 'ALERTRCS', NULL), -- pas interrompue
    (51, 'D51', NULL, 'N', 'ALERTREG', NULL), -- compte 33, une fois pour ses deux dernieres lignes ; compte 251
    (52, 'D52', NULL, 'N', 'ALERTMIX', NULL), -- compte 33 : registre et tribunal
    (53, 'D53', NULL, 'N', 'ALERTREG', NULL), -- compte 33 : finie la veille du quinzieme jour, une minute avant minuit
    (54, 'D54', NULL, 'N', 'ALERTREG', NULL), -- compte 33 : sa ligne pas encore finie n'efface pas la precedente
    (55, 'D55', NULL, 'N', 'ALERTREG', NULL), -- finie il y a quinze jours, pas plus
    (56, 'D56', NULL, 'N', 'ALERTREG', NULL), -- reprise depuis : sa DERNIERE ligne est d'hier
    (57, 'D57', NULL, 'N', 'ALERTREG', NULL), -- aucune ligne finie
    (58, 'D58', NULL, 'Q', 'ALERTREG', NULL), -- plus en reclamation
    (59, 'D59', NULL, 'N', 'ALERTJUD', NULL), -- un traitement du tribunal
    (60, 'D60', NULL, 'N', 'ALERTNUL', NULL), -- un traitement sans domaine : RIG v2 lit 1, « non defini »
    (61, 'D61', NULL, 'N', 'ALERTXXX', NULL), -- un traitement absent du catalogue
    (62, 'D62', NULL, 'W', 'ALERTREG', NULL), -- compte 251, une fois pour ses deux paiements
    (63, 'D63', NULL, 'I', 'ALERTREG', NULL), -- compte 251
    (64, 'D64', NULL, 'W', 'ALERTMIX', NULL), -- payee, mais registre ET tribunal : 251 veut le registre seul
    (65, 'D65', NULL, 'W', 'ALERTNUL', NULL), -- payee, sans domaine
    (66, 'D66', NULL, 'W', NULL, NULL),       -- payee, sans traitement
    (67, 'D67', NULL, 'W', 'ALERTREG', NULL), -- paiement refuse
    (68, 'D68', NULL, 'V', 'ALERTREG', NULL); -- payee, deja validee
INSERT INTO v2.DEMAT_LIASSE_CFE (DMTLCF_ID_DMTLCF, DMTLCF_ID_DMND, DMTLCF_ORIGINE, DMTLCF_NUM_LIAISON_EMETTEUR, DMTLCF_ID_DMND_PJ) VALUES
    (1, 1, 'ARRIVEE', NULL, NULL), (2, 2, 'ARRIVEE', NULL, NULL), (3, 3, 'ARRIVEE', NULL, NULL), (4, 4, 'ARRIVEE', NULL, NULL), (5, 5, 'ARRIVEE', NULL, NULL), (6, 6, 'ARRIVEE', NULL, NULL),
    (7, 7, 'ARRIVEE', NULL, NULL), (10, 10, 'ARRIVEE', NULL, NULL), (11, 11, 'ARRIVEE', NULL, NULL),
    (20, 20, NULL, 'J1', NULL), (120, 20, NULL, 'J2', NULL), (21, 21, NULL, 'X1', NULL), (22, 22, NULL, 'J3', NULL),
    (30, 30, NULL, 'J4', NULL), (31, 31, NULL, 'J5', NULL), (32, 32, NULL, 'J6', 99), (33, 33, NULL, 'J7', NULL);
INSERT INTO v2.DEMAT_DAS (DMTDAS_ID_DMTDAS, DMTDAS_ID_DMND, DMTDAS_CODE_EMETTEUR) VALUES (8, 8, 'ARRIVEE'), (9, 9, 'ARRIVEE'), (23, 23, 'J0001'), (24, 24, 'J0001'), (25, 25, 'J0001'),
    (26, 26, 'AUTRE'), (27, 27, 'J0001'), (34, 34, 'AUTRE'), (35, 35, 'AUTRE');
INSERT INTO v2.DEMAT_CREFO_PJ (DMCOPJ_ID_DMTLCF, DMCOPJ_ID_DMTDAS, DMCOPJ_GUID_GED_RIG) VALUES (2, NULL, @g), (5, NULL, @g), (5, NULL, NEWID()), (6, NULL, @g), (7, NULL, NULL), (10, NULL, @g), (11, NULL, @g), (NULL, 8, @g), (NULL, 9, @g);
INSERT INTO v2.EVENEMENT_ATTENDU (EVNAT_ID_EVNAT, EVNAT_ID_DMND) VALUES (10, 10), (11, 11), (30, 30), (31, 31), (32, 32), (34, 34), (35, 35), (36, 36), (37, 37);
INSERT INTO v2.EVENEMENT_ATTENDU_DETAIL (EVATDT_ID_EVNAT, EVATDT_DATE_TRAITEMENT, EVATDT_DATE_RECEPTION) VALUES (10, '20260110', '20260115'), (11, '20260110', NULL),
    (30, '20260110', NULL), (31, '20260110', NULL), (31, '20260120', NULL), (32, '20260110', NULL), (34, '20260110', NULL), (35, '20260110', NULL), (36, '20260110', NULL), (37, '20260110', NULL);
INSERT INTO v2.MOTIF_EVENEMENT (MTFEV_ID_EVNAT, MTFEV_ETAT_SURVENU) VALUES (10, 0), (10, 0), (10, 1), (11, 0);
INSERT INTO v2.DEMAT_MAJFO (MAJFO_ID_DMND, MAJFO_ID_DMTLCF, MAJFO_ID_DMTDAS, MAJFO_SENS, MAJFO_DATE_CREATION) VALUES
    (30, 30, NULL, 'E', '20260112'), (31, 31, NULL, 'E', '20260112'), (32, 32, NULL, 'E', '20260112'), (33, 33, NULL, 'E', '20260112'), (34, NULL, 34, 'E', '20260112'), (35, NULL, 35, 'S', '20260112');
INSERT INTO v2.DEMAT_MAJFO_DCA (MAJFO_ID_DMND, MAJFO_SENS, MAJFO_DATE_CREATION) VALUES (36, 'E', '20260112'), (37, 'E', '20260108');
INSERT INTO v2.DEMAT_NOTIF (DMTNTF_ID_DMND) VALUES (40), (41), (42);
INSERT INTO v2.BRIS_NOTIF (BRSNTF_ID_DMND, BRSNTF_ETAT_TRAITEMENT) VALUES (43, '1'), (44, '2');
INSERT INTO v2.NOTIFICATION_RCS_XML (NTFXML_ETAT_TRAITMENT) VALUES ('5'), ('8'), ('9'), ('1'), (NULL);   -- compte 63 : les trois premieres
INSERT INTO v2.RBE_DATA (idDmnd) VALUES (45), (45), (47);
-- Le domaine est celui de RIG v2 : 2 registre, 4 tribunal, 6 les deux, vide non renseigne. ALERTREG n'est dans aucun menu (alerte 38).
INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Domaine) VALUES ('ALERTRCS', 'Un traitement du registre', 'DLL', 2), ('ALERTJUD', 'Un traitement du tribunal', 'DLL', 4),
    ('ALERTREG', 'Un traitement du registre, hors menu', 'DLL', 2), ('ALERTMIX', 'Un traitement du registre et du tribunal', 'DLL', 6), ('ALERTNUL', 'Un traitement sans domaine', 'DLL', NULL);
INSERT INTO v2.LIGNE_RAPP_GENE (LRPGN_ID_DMND, LRPGN_HEURE_FIN) VALUES
    (51, DATEADD(day, -40, @j)), (51, DATEADD(day, -40, @j)), (51, DATEADD(day, -60, @j)), (52, DATEADD(day, -40, @j)), (53, DATEADD(minute, -1, CONVERT(datetime, DATEADD(day, -15, @j)))),
    (54, DATEADD(day, -40, @j)), (54, NULL), (55, DATEADD(day, -15, @j)), (56, DATEADD(day, -40, @j)), (56, DATEADD(day, -1, @j)), (57, NULL),
    (58, DATEADD(day, -40, @j)), (59, DATEADD(day, -40, @j)), (60, DATEADD(day, -40, @j)), (61, DATEADD(day, -40, @j)), (NULL, DATEADD(day, -40, @j));
INSERT INTO v2.TRANSACTION_BANQUE (TRSCT_ID_DMND, TRSCT_RESULTAT_TRSCT) VALUES (51, N'00000'), (62, N'00000'), (62, N'00000'), (63, N'00000'), (63, N'00008'), (64, N'00000'), (65, N'00000'),
    (66, N'00000'), (67, N'00008'), (67, NULL), (68, N'00000'), (NULL, N'00000');
INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_ID_DMND, DMNED_PHASE_TRAITEMENT, DMNED_ID_EMAIL_ENVOYE) VALUES
    (1, 62, 'E', NULL), (2, 52, 'P', 900), (3, 62, 'G', NULL), (4, 59, 'E', NULL), (5, NULL, 'E', NULL), (6, 60, 'E', NULL), (7, 61, 'E', NULL);
INSERT INTO v2.DEMANDE_EDITION_EMAIL (DMEEE_ID_DMEEE, DMEEE_ID_DMNED, DMEEE_ERREUR, DMEEE_DATE_ENVOI) VALUES
    (1, 1, 'boite pleine', NULL), (2, 1, 'adresse inconnue', NULL),   -- compte 252, deux fois : deux envois en erreur de la meme edition
    (3, 2, 'refuse', '20260110'),        -- compte 252, une fois pour ses deux relances : registre et tribunal, envoi refuse, pas a renvoyer
    (4, 1, 'refuse', '20260110'),        -- compte 252 : la meme edition, envoi refuse, pas a renvoyer
    (5, 1, 'boite pleine', NULL),        -- compte 252
    (10, 1, NULL, NULL),                 -- sans erreur
    (11, 2, 'boite pleine', NULL),       -- pas envoye, mais l'edition est partie par un autre courriel
    (12, 1, 'refuse', '20260110'),       -- envoye, jamais relance
    (13, 1, 'refuse', '20260110'),       -- envoye, a renvoyer
    (14, 1, 'refuse', '20260110'),       -- envoye, relance deja partie
    (15, 3, 'boite pleine', NULL),       -- edition pas encore prete
    (16, 4, 'boite pleine', NULL),       -- un traitement du tribunal
    (17, 5, 'boite pleine', NULL),       -- une edition sans demande
    (18, 6, 'boite pleine', NULL),       -- un traitement sans domaine
    (19, 7, 'boite pleine', NULL);       -- un traitement absent du catalogue
INSERT INTO v2.DEMANDE_EDITION_EMAIL_RETRY (DMEER_ID_DMEEE, DMEER_DATE_ENVOI, DMEER_IS_A_RENVOYER) VALUES (3, NULL, 0), (3, NULL, 0), (4, NULL, 0), (13, NULL, 1), (14, '20260111', 0);
INSERT INTO v2.MENU_ONGLET (MONGL_NOM) VALUES ('RCS'), ('JUDICIAIRE');
INSERT INTO v2.MENU_SOUSMENU (MSSMNU_NOM) VALUES ('FORMALITES'), ('SUIVI'), ('AUDIENCES');
INSERT INTO v2.MENU_ONGLET_SOUSMENU (MOSM_MONGL_NOM, MOSM_MSSMNU_NOM) VALUES ('RCS', 'FORMALITES'), ('RCS', 'SUIVI'), ('JUDICIAIRE', 'AUDIENCES');
INSERT INTO v2.MENU_SOUSMENU_PROCESSUS (MSMP_MSSMNU_NOM, MSMP_PROCF_CODE_PROC) VALUES ('FORMALITES', 'ALERTRCS'), ('SUIVI', 'ALERTRCS'), ('AUDIENCES', 'ALERTJUD');

-- Les dossiers : 1 a deux inscrits (il compte deux fois), 2 radie, 3 sans activite, 4 immatricule en 2024.
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire) VALUES (1, '100000001', '', 'UN', 'C', 0), (2, '100000002', '', 'DEUX', 'C', 0), (3, '100000003', '', 'TROIS', 'C', 0), (4, '100000004', '', 'QUATRE', 'C', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, DateRadiation, MotifImmatriculation, ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo,
    InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
    SELECT Id, Id, CASE Id WHEN 3 THEN 'AC' ELSE 'B1' END, '2015B0000' + CONVERT(varchar, Id), Siren, CASE Id WHEN 4 THEN '20240101' ELSE '20150101' END, CASE Id WHEN 2 THEN '20200101' END,
           'C', 0, 0, '20150101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0 FROM rec.Entreprise;
SET IDENTITY_INSERT rec.DossierRcs OFF;
INSERT INTO v2.INSCRIT_PP (INSPP_ID_DSRCS) VALUES (1), (1);
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS) VALUES (4);
INSERT INTO v2.AVISIR (AVSIR_SIREN, AVSIR_DATERECU, AVSIR_EVENEMENT, AVSIR_INHIBE_EVENEMENT) VALUES
    ('100000001', '20210101', '90P', 0),    -- compte 231
    ('100000002', '20210101', '90P', 0),    -- radie
    ('100000003', '20210101', '90P', 0),    -- sans activite
    ('100000004', '20210101', '90P', 0),    -- recu avant l'immatriculation
    ('100000001', '20190101', '90P', 0),    -- avant 2020
    ('100000001', '20210101', '90P', 1),    -- ecarte par un agent
    ('100000001', '20210101', '10P', 0);    -- un autre evenement
INSERT INTO v2.PASSAGE_CFE (PSSGC_ID_PSSCF) VALUES (1);
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdPassageCfe, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES (1001, 4, 1, 'IMMAT', 'C', 'V', 0), (1002, 4, NULL, 'IMMAT', 'C', 'V', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
INSERT INTO v2.MENTION_OBSERVATION (MNTOB_ID_DSRCS, MNTOB_ID_ACTRC, MNTOB_CODE_MENTION, MNTOB_DIFFUSABLE, MNTOB_DATE_MENTION) VALUES
    (1, NULL, 'AAAAC', 1, DATEADD(day, -40, @j)),   -- compte 165, deux fois (deux inscrits)
    (4, NULL, 'ASCS', 1, NULL),                     -- compte 165
    (1, NULL, 'ASCS', 1, DATEADD(day, -5, @j)),     -- trop recente
    (1, NULL, 'ASCS', 0, DATEADD(day, -40, @j)),    -- pas diffusable
    (2, NULL, 'ASCS', 1, DATEADD(day, -40, @j)),    -- dossier radie
    (4, 1001, 'AIRM', 1, DATEADD(day, -40, @j)),    -- compte 279
    (4, 1001, 'AIRM', 1, DATEADD(day, -28, @j)),    -- moins de 30 jours
    (4, 1002, 'ASCS2', 1, DATEADD(day, -40, @j));   -- sans passage au guichet
-- CWMOIS : un mois en arriere, la valeur de RIG_DEV.
MERGE soc.Reglage AS r USING (VALUES ('CWMOIS', '-1'), ('VDCAREJ_DATE_DEBUT', '01/01/2020')) AS x (Code, Valeur) ON r.Code = x.Code
    WHEN MATCHED THEN UPDATE SET Valeur = x.Valeur, AuteurModif = 'banc', DateModif = GETDATE() WHEN NOT MATCHED THEN INSERT (Code, Libelle, Valeur) VALUES (x.Code, x.Code, x.Valeur);
INSERT INTO v2.DIVERGENCE (DIVER_ID_DSRCS, DIVER_STATUS, DIVER_DATE_CREATION) VALUES
    (1, 0, DATEADD(day, -90, @j)),          -- compte 210
    (1, 0, @j),                             -- moins d'un mois
    (1, 1, DATEADD(day, -90, @j)),          -- deja traitee
    (2, 0, DATEADD(day, -90, @j));          -- dossier radie

-- Les depots : A un acte, C des comptes annuels. Dates de 2024, sauf le 4, d'hier.
INSERT INTO v2.CATEGORIE_DEPOT (R_CATEGORIED_VALEUR, R_CATEGORIED_COMPTES_ANNUEL) VALUES ('A', NULL), ('C', 1);
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC) VALUES (1);
INSERT INTO v2.DEPOT_RCS (DPTRC_ID_DPTRC, DPTRC_ID_EXRCC, DPTRC_NUM_DEPOT, DPTRC_NUM_DEPOT_REMPLACE, DPTRC_DATE, DPTRC_CATEGORIE_DEPOT, DPTRC_DIFFUSABILITE_CONFIDENTIELLE, DPTRC_RESULTAT_CONFIDENTIEL, DPTRC_PRESENTATION_SIMPLIFIEE) VALUES
    (1, NULL, 'A1', NULL, '20240101', 'A', 0, 0, 0), (2, NULL, 'A2', NULL, '20240101', 'A', 0, 0, 0), (3, NULL, 'A3', NULL, '20240101', 'A', 0, 0, 0), (4, NULL, 'A4', NULL, DATEADD(day, -1, @j), 'A', 0, 0, 0),
    (11, 1, 'C1', NULL, '20240101', 'C', 0, 0, 0),     -- compte 212 : sans bilan
    (12, 1, 'C2', NULL, '20240101', 'C', 0, 0, 0),     -- en ordre
    (13, 1, 'C3', NULL, '20240101', 'C', 1, 0, 0),     -- compte 212 : declaration de confidentialite absente
    (14, 1, 'C4', NULL, '20240101', 'C', 0, 0, 0),     -- compte 212 : declaration de confidentialite en trop
    (15, 1, 'C5', NULL, '20240101', 'C', 0, 1, 0),     -- compte 212 : compte de resultat pas numerise
    (16, 1, 'C6', NULL, '20240101', 'C', 0, 0, 1),     -- compte 212 : declaration de presentation simplifiee absente
    (17, 1, 'C7', NULL, '20240101', 'C', 0, 0, NULL),  -- un bilan simplifie, sans savoir s'il en fallait un
    (18, 1, 'C8', NULL, '20240101', 'C', 0, 0, 0),     -- sans bilan, mais sans document non plus
    (19, 1, 'C9', 'C1', '20240101', 'C', 0, 0, 0),     -- sans bilan, mais remplace
    (20, 1, 'C1', NULL, '20240101', 'C', 0, 0, 0),     -- sans bilan, du meme dossier et du meme numero que le premier : une fois
    (21, 1, 'C11', NULL, '20240101', 'C', 0, 0, 0),    -- compte 212 : compte de resultat en trop
    (22, 1, 'C12', NULL, '20240101', 'C', 1, 0, 0);    -- confidentiel, en ordre
INSERT INTO rec.ActionRegistre (IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification) SELECT 1, DPTRC_ID_DPTRC, 'DEPOT', 'C', 'V', 0 FROM v2.DEPOT_RCS;
INSERT INTO v2.ACTE_DEPOSE (ACTDP_ID_DPTRC, ACTDP_ABREGE_PIECE, ACTDP_GUID_VIDIGED, ACTDP_SANS_DOCUMENT, ACTDP_CMDWEB_FLUX_ID, ACTDP_EDI_INFOGREFFE_Etat_GEIDE, ACTDP_SAISIE_BILAN_CodeRejet, ACTDP_SAISIE_BILAN_DateSaisieTerminee) VALUES
    (1, 'STAT', NULL, 0, NULL, '8', NULL, NULL),       -- compte 213
    (2, 'STAT', @g, 0, NULL, '9', NULL, NULL),         -- compte 185 ; numerise
    (3, 'STAT', NULL, 1, 7, NULL, NULL, NULL),         -- compte 190 ; sans document
    (4, 'STAT', NULL, 0, NULL, NULL, NULL, NULL),      -- depose hier
    (11, 'RAPP', @g, 0, NULL, NULL, NULL, NULL),
    (12, 'BILA', @g, 0, NULL, NULL, '3', '20240601'),  -- compte 55, deux fois (deux inscrits)
    (13, 'BILA', @g, 0, NULL, NULL, 'C7', '20190601'), -- saisi avant la date du reglage
    (14, 'BILA', @g, 0, NULL, NULL, NULL, NULL), (14, 'CONFI', @g, 0, NULL, NULL, NULL, NULL),
    (15, 'DAPCPT', @g, 0, NULL, NULL, NULL, NULL), (15, 'CONFI', @g, 0, NULL, NULL, NULL, NULL), (15, 'RESUL', NULL, 0, NULL, NULL, NULL, NULL),
    (16, 'BILA', @g, 0, NULL, NULL, NULL, NULL), (16, 'BILAS', @g, 0, NULL, NULL, NULL, NULL),
    (17, 'BILA', @g, 0, NULL, NULL, NULL, NULL), (17, 'BILAS', @g, 0, NULL, NULL, NULL, NULL),
    (18, 'RAPP', NULL, 1, NULL, NULL, NULL, NULL),
    (19, 'RAPP', @g, 0, NULL, NULL, NULL, NULL), (20, 'RAPP', @g, 0, NULL, NULL, NULL, NULL),
    (21, 'BILA', @g, 0, NULL, NULL, NULL, NULL), (21, 'RESUL', @g, 0, NULL, NULL, NULL, NULL),
    (22, 'BILA', @g, 0, NULL, NULL, '4', '20240601'),  -- un code qui n'est pas un rejet
    (22, 'CONFI', @g, 0, NULL, NULL, NULL, NULL);

INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_BORDEREAU) VALUES ('T1', 'AP'), ('T2', 'ZZ');
INSERT INTO v2.BODACC (BDCCR_ETAT_BODACC, BDCCR_ID_EVNPR, BDCCR_CONTROLE_QUALITE, BDCCR_CONTROLE_QUALITE_VERIFIE, BDCCR_TYPE_BODACC, BDCCR_DATE_PUBLICITE) VALUES
    ('9', NULL, NULL, 0, 'T1', '20250101'),                  -- compte 31 ; rien au controle
    ('9', 5, NULL, 0, 'T1', '20250101'),                     -- rejet d'une procedure, pas du registre
    ('1', NULL, 'ecart', 0, 'T1', '20250101'),               -- compte 127
    ('1', NULL, 'ecart', 1, 'T1', '20250101'),               -- deja verifie
    ('1', NULL, 'ecart', 0, 'T2', '20250101'),               -- un autre bordereau
    ('1', NULL, 'ecart', 0, 'T1', DATEADD(day, 30, @j));     -- pas encore publie
INSERT INTO v2.KBIS_XML (KBIS_LIBELLE_ERREUR, KBIS_IS_LAST, KBIS_CATEGORIE_ERREUR) VALUES ('rejet', 1, 'A'), ('rejet', 1, 'I'), ('rejet', 1, 'H'), ('rejet', 1, NULL), ('rejet', 0, 'A'), (NULL, 1, 'A');   -- compte 32 : la premiere
