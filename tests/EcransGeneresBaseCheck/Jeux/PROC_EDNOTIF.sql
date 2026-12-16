-- Jeu de LecteurNotificationsLc et EcrivainNotificationsLc (« Lettres-chèques des notifications », PROC_EDNOTIF), lot 24 du plan-0b5d53ce
-- (10/12/2026). Source : frmEditionNotification.frm (ChargementDonnees :811-967, RetournerMontantNotif :970-999). Identifiants 24761xx
-- (dossiers et entreprises), 24762xx (inscriptions), 24763xx (actions), 24764xx (affaires), 24765xx (demandes, au code XNTF24 qu'aucun écran ne
-- liste), 24767xx (articles utilisés), 24768xx (notifications), 24769xx (clients, banque). Les factures et les notifications sont de
-- MARS 1978 : aucun autre jeu n'y porte de mouvement (grep du 10/12/2026). Les notifications n'ont pas d'état de traitement (NULL) : la liste
-- « Notifications » (PROC_VNOTIF, INNER JOIN ETAT_TRAITMENT) ne les voit pas.
-- Les greffes destinataires (v2.CODE_GREFFE) :
--   N241 « TGI DE BANC NORD », TVA 20 %, 12 rue des Notifications 59000 LILLE : aucun client -> mode normal ;
--   N242 « TC DE BANC SUD », TVA 8,5 %, avec CEDEX et boîte postale : aucun client -> mode normal ;
--   E243 « TC DE BANC EST », TVA 20 % : un client actif (CodeGreffe E243) -> mode EDI. Client DIVERS (D) : la liste des clients en compte
--   (PROC_GCLIENT) ne le voit pas ; RIG v2 ne lit que son code greffe et son statut (ChargementDonnees :838-857).
-- Le type N24, code tarif 21-98, et LA CORRESPONDANCE de PROC_MMA.sql (regroupement R-327 : 21-98 -> 24-98 à la période 5 « Tarif 2024 »,
-- 24-98 -> 26-98 à la période 6, périodes de PROC_DCA.sql ; articles 21-98 à 3,35 HT depuis 2020, 24-98 à 3,19 depuis 2023, qu'aucun geste
-- ne modifie). À la date d'arrivée (10/03/1978, période 1 « Tarif origine ») : 21-98, 3,35 HT ; à la date CFE du 15/01/2025 (période 5, seule
-- 2476801 en a une) : 24-98, 3,19 HT. AU TAUX DU GREFFE DESTINATAIRE : 3,19 x 1,20 = 3,83 (2476801) ; 3,35 x 1,20 = 4,02 (N241, E243) ;
-- 3,35 x 1,085 = 3,63 (N242). Le type G24 (sans code tarif, montant 0) : gratuite. Aucun article n'est ajouté ici : la liste des articles
-- (PROC_ARTICLE.attendu) les montre tous.
-- Les notifications (factures du 14/03/1978, sauf 2476809) :
--   2476801 N241 N24 à régler (NULL)             -- retenue, 3,83 (24-98 à la date CFE) ;
--   2476802 N242 N24 à régler                     -- retenue, 3,63 (21-98, TVA du greffe destinataire) ;
--   2476803 N241 G24 gratuite                     -- ECARTEE sans « Inclure les gratuites » (R_TYPENOTIFI_MONTANT = 0), jumeau 2476801 ;
--   2476804 N241 N24 rejetée (-1)                 -- retenue (« Inclure les rejets », coché par défaut), en rouge ;
--   2476805 N241 N24 supprimée (1)                -- ECARTEE sans « Inclure les supprimées », jumeau 2476801 ;
--   2476806 N241 N24 payée (encaissement 2476999)  -- ECARTEE sans « Inclure les payées », jumeau 2476801 ;
--   2476807 E243 N24 à régler en EDI (0)          -- EDI seulement ; 2476808 E243 N24 (0) : la même lettre-chèque (cumul 8,04) ;
--   2476809 N241 N24 à régler, facture du 20/03   -- ECARTEE hors période (14 au 15/03), jumeau 2476801 ;
--   2476810 E243 N24 NULL                         -- ECARTEE des deux modes : greffe EDI mais pas à 0 (jumeau 2476807).
-- La banque de remboursement est BQ22 de PROC_LCGROUPEES.sql (mode L22RBT, modèle Expresso_LC_BQ22 ; les gestes y saisissent le numéro de la
-- lettre) : une banque de plus entrerait dans les listes des banques et des modes (PROC_GESTBANQ, PROC_GESTMODEPAIEMENT). Le client DGREFFE des
-- notifications EDI est celui de PROC_EDCHQEMIS.sql (2209202) ; la ville du greffe 9201 (« BANC ») est celle de PROC_DEP.sql.
-- Types de RIG_DEV (SSDT NOTIFICATION_RCS_XML.sql, TYPE_NOTIFICATION.sql, CODE_GREFFE.sql, INSCRIPTION_RCS.sql, EXPRIMER.sql, PASSAGE_CFE.sql).
IF OBJECT_ID(N'v2.NOTIFICATION_RCS_XML') IS NULL
    CREATE TABLE v2.NOTIFICATION_RCS_XML (NTFXML_ID_NTFXML int NOT NULL PRIMARY KEY, NTFXML_ID_ACTRC int NULL,
        NTFXML_TYPE_NOTIFICATION varchar(3) NOT NULL, NTFXML_CODE_GREFFE varchar(4) NOT NULL, NTFXML_ETAT_TRAITMENT varchar(2) NULL,
        NTFXML_DATE_GENERATION datetime NULL, NTFXML_DATE_RECEPTION datetime NULL, NTFXML_DATE_ENVOI datetime NULL,
        NTFXML_LIBELLE_REJET varchar(200) NULL);
IF COL_LENGTH('v2.NOTIFICATION_RCS_XML', 'NTFXML_ID_ENCMT') IS NULL ALTER TABLE v2.NOTIFICATION_RCS_XML ADD NTFXML_ID_ENCMT int NULL;
IF OBJECT_ID(N'v2.TYPE_NOTIFICATION') IS NULL
    CREATE TABLE v2.TYPE_NOTIFICATION (R_TYPENOTIFI_VALEUR varchar(3) NOT NULL PRIMARY KEY, R_TYPENOTIFI_LIBELLE_ECRAN varchar(128) NULL,
        R_TYPENOTIFI_MONTANT money NULL, R_TYPENOTIFI_CODE_TARIF varchar(32) NULL);
IF OBJECT_ID(N'v2.INSCRIPTION_RCS') IS NULL CREATE TABLE v2.INSCRIPTION_RCS (INSRC_ID_INSRC int NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.INSCRIPTION_RCS', 'INSRC_NUM_CHRONO') IS NULL ALTER TABLE v2.INSCRIPTION_RCS ADD INSRC_NUM_CHRONO varchar(10) NULL;
IF OBJECT_ID(N'v2.PASSAGE_CFE') IS NULL CREATE TABLE v2.PASSAGE_CFE (PSSGC_ID_PSSCF int NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_DATE_CFE') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_DATE_CFE datetime NULL;
IF OBJECT_ID(N'v2.EXPRIMER') IS NULL
    CREATE TABLE v2.EXPRIMER (X_EXPRM_ID_DMND int NOT NULL, X_EXPRM_ID_CLIEN int NULL, X_EXPRM_REFERENCES varchar(100) NULL);
IF OBJECT_ID(N'v2.TYPE_VOIE') IS NULL
    CREATE TABLE v2.TYPE_VOIE (R_TYPEVOIE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_TYPEVOIE_LIBELLE_ECRAN varchar(35) NOT NULL);
IF OBJECT_ID(N'v2.CODE_GREFFE') IS NULL
    CREATE TABLE v2.CODE_GREFFE (R_CODEGREFFE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_CODEGREFFE_TYPE_GREFFE varchar(15) NULL);
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_LIBELLE_ECRAN') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_LIBELLE_ECRAN varchar(128) NULL;
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_NOM_GREFFE') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_NOM_GREFFE varchar(100) NULL;
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_TAUX_TVA') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_TAUX_TVA real NULL;
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_VILLE') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_VILLE varchar(70) NULL;
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_NUM_VOIE') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_NUM_VOIE varchar(15) NULL;
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_COMPLEMENT_NO') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_COMPLEMENT_NO varchar(7) NULL;
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_TYPE_VOIE') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_TYPE_VOIE varchar(4) NULL;
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_NOM_VOIE') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_NOM_VOIE varchar(70) NULL;
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_CODE_POSTAL') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_CODE_POSTAL varchar(10) NULL;
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_LOCALITE_POSTALE') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_LOCALITE_POSTALE varchar(70) NULL;
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_SUITE_ADRESSE') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_SUITE_ADRESSE varchar(255) NULL;
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_BOITE_POSTALE') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_BOITE_POSTALE varchar(7) NULL;
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_CEDEX') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_CEDEX varchar(4) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_AFFRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_AFFRE int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_ARRV') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_ARRV int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM varchar(255) NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_CLIEN') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_CLIEN int NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_MONTANT_TTC') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_MONTANT_TTC money NULL;
IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_CREATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_CREATION datetime NULL;
-- Les factures sont comptabilisées (fin mars 1978) : une facture non comptabilisée de 1978 arrêterait la validation des soldes des relevés de
-- clients à février 1978 (EcrivainRelevesClients : la plus ancienne pièce non comptabilisée du greffe, Apres/PROC_RELCLI.gestes bloc 4).
IF COL_LENGTH('v2.FACTURE', 'FACTU_DATE_COMPTABILISATION') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_DATE_COMPTABILISATION datetime NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUMERO_FACTURE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUMERO_FACTURE varchar(25) NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_NUM_DEMANDE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_NUM_DEMANDE varchar(11) NULL;
-- Les colonnes que les encaissements de remboursement écrivent (comme PROC_LCGROUPEES.sql, joué après celui-ci).
IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_ORIGINE') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_ORIGINE varchar(3) NULL;
IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_DATE_TVA') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_DATE_TVA datetime NULL;
IF COL_LENGTH('v2.ENCAISSEMENT', 'ENCMT_SIGN_ELEC') IS NULL ALTER TABLE v2.ENCAISSEMENT ADD ENCMT_SIGN_ELEC nvarchar(max) NULL;
IF OBJECT_ID(N'v2.FILE_TRAITEMENT') IS NULL
    CREATE TABLE v2.FILE_TRAITEMENT (ID_FILE_TRAITEMENT int IDENTITY(1, 1) NOT NULL PRIMARY KEY, ID_DOCUMENT nvarchar(25) NOT NULL,
        TABLE_SOURCE nvarchar(15) NOT NULL, DATE_CREATION datetime NOT NULL, STATUT tinyint NOT NULL, DATE_TRAITEMENT datetime NULL);

EXEC sp_executesql N'
INSERT INTO v2.TYPE_VOIE (R_TYPEVOIE_VALEUR, R_TYPEVOIE_LIBELLE_ECRAN)
SELECT ''RN24'', ''rue'' WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_VOIE WHERE R_TYPEVOIE_VALEUR = ''RN24'');
INSERT INTO v2.CODE_GREFFE (R_CODEGREFFE_VALEUR, R_CODEGREFFE_LIBELLE_ECRAN, R_CODEGREFFE_NOM_GREFFE, R_CODEGREFFE_TAUX_TVA, R_CODEGREFFE_NUM_VOIE,
    R_CODEGREFFE_TYPE_VOIE, R_CODEGREFFE_NOM_VOIE, R_CODEGREFFE_CODE_POSTAL, R_CODEGREFFE_LOCALITE_POSTALE, R_CODEGREFFE_CEDEX, R_CODEGREFFE_BOITE_POSTALE) VALUES
    (''N241'', ''TGI DE BANC NORD'', ''Greffe du TGI de Banc Nord'', 20, ''12'', ''RN24'', ''DES NOTIFICATIONS'', ''59000'', ''LILLE'', NULL, NULL),
    (''N242'', ''TC DE BANC SUD'', ''Greffe du TC de Banc Sud'', 8.5, ''4'', ''RN24'', ''DU MIDI'', ''13001'', ''MARSEILLE'', ''01'', ''24''),
    (''E243'', ''TC DE BANC EST'', ''Greffe du TC de Banc Est'', 20, ''8'', ''RN24'', ''DE L EST'', ''67000'', ''STRASBOURG'', NULL, NULL);
INSERT INTO v2.TYPE_NOTIFICATION (R_TYPENOTIFI_VALEUR, R_TYPENOTIFI_LIBELLE_ECRAN, R_TYPENOTIFI_MONTANT, R_TYPENOTIFI_CODE_TARIF) VALUES
    (''N24'', ''notification payante (banc 24)'', 4.02, ''21-98''),
    (''G24'', ''notification gratuite (banc 24)'', 0, NULL);
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Civilite, Type, Statut, EstComptePc, EstCompteWeb, CodeGreffe, Groupe) VALUES
    (2476901, ''L24DEPOS'', ''411L24DEPOS'', ''DEPOSANT NOTIF'', ''M.'', ''D'', ''A'', 0, 0, NULL, NULL),
    (2476902, ''L24GREST'', ''411L24GREST'', ''TC DE BANC EST'', ''PM'', ''D'', ''A'', 0, 0, ''E243'', NULL);
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut) VALUES
    (2476902, ''8 rue de l Est'', NULL, ''67000'', ''STRASBOURG'', 1);
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire) VALUES
    (2476101, ''524761010'', ''PM'', N''ALPHA NOTIF SARL'', ''C'', 0),
    (2476102, ''524761020'', ''PM'', N''BETA NOTIF SAS'', ''C'', 0),
    (2476103, ''524761030'', ''M.'', N''GAMMA Paul'', ''C'', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise) VALUES
    (2476101, 2476101, ''B1'', ''1978B76101'', ''524761010'', ''19780101'', ''C'', 0, 0, ''19780101'', ''A'', ''C'', 0, 0, 0, 0, 0, 0, 0),
    (2476102, 2476102, ''B1'', ''1978B76102'', ''524761020'', ''19780101'', ''C'', 0, 0, ''19780101'', ''A'', ''C'', 0, 0, 0, 0, 0, 0, 0),
    (2476103, 2476103, ''A1'', ''1978A76103'', ''524761030'', ''19780101'', ''C'', 0, 0, ''19780101'', ''A'', ''C'', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
-- Une notification par action ; chacune son inscription, son affaire, sa demande et sa facture (n = 01 à 10).
INSERT INTO v2.PASSAGE_CFE (PSSGC_ID_PSSCF, PSSGC_DATE_CFE) VALUES (2476251, ''20250115'');
INSERT INTO v2.INSCRIPTION_RCS (INSRC_ID_INSRC, INSRC_NUM_CHRONO)
SELECT 2476200 + v.n, ''1978M768'' + RIGHT(''0'' + CAST(v.n AS varchar(2)), 2) FROM (VALUES (1), (2), (3), (4), (5), (6), (7), (8), (9), (10)) AS v (n);
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdInscriptionRegistre, IdPassageCfe, DateArrivee, CodeProcessus, EtatInfo, EtatAction, SurNotification)
SELECT 2476300 + v.n, v.d, 2476200 + v.n, CASE WHEN v.n = 1 THEN 2476251 END, ''19780310'', ''BANCNTF24'', ''C'', ''V'', 1
FROM (VALUES (1, 2476101), (2, 2476102), (3, 2476103), (4, 2476103), (5, 2476101), (6, 2476102), (7, 2476101), (8, 2476102), (9, 2476101), (10, 2476103)) AS v (n, d);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE)
SELECT 2476400 + v.n, ''19780310'', ''NOTIF24 '' + CAST(v.n AS varchar(2)) FROM (VALUES (1), (2), (3), (4), (5), (6), (7), (8), (9), (10)) AS v (n);
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_ID_AFFRE, DMND_ID_ACTRC, DMND_ID_DSRCS, DMND_ID_ARRV)
SELECT 2476500 + v.n, ''782476500'' + RIGHT(''0'' + CAST(v.n AS varchar(2)), 2), ''V'', ''XNTF24'', 2476400 + v.n, 2476300 + v.n, a.IdDossier, NULL
FROM (VALUES (1), (2), (3), (4), (5), (6), (7), (8), (9), (10)) AS v (n) INNER JOIN rec.ActionRegistre AS a ON a.Id = 2476300 + v.n;
INSERT INTO v2.EXPRIMER (X_EXPRM_ID_DMND, X_EXPRM_ID_CLIEN) SELECT 2476500 + v.n, 2476901 FROM (VALUES (1), (2), (3), (4), (5), (6), (7), (8), (9), (10)) AS v (n);
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN, FACTU_MONTANT_TTC, FACTU_DATE_CREATION, FACTU_DATE_COMPTABILISATION)
SELECT ''78-NT24-0'' + RIGHT(''0'' + CAST(v.n AS varchar(2)), 2), ''782476500'' + RIGHT(''0'' + CAST(v.n AS varchar(2)), 2), 2476901, 100.00,
       CASE WHEN v.n = 9 THEN ''19780320 10:00'' ELSE ''19780314 10:00'' END, ''19780331''
FROM (VALUES (1), (2), (3), (4), (5), (6), (7), (8), (9), (10)) AS v (n);
INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_ID_AFFRE, ARTUT_MONTANT_TTC, ARTUT_ID_CLIEN, ARTUT_CODE_ARTICLE, ARTUT_NUMERO_FACTURE, ARTUT_NUM_DEMANDE)
SELECT 2476700 + v.n, 2476400 + v.n, 100.00, 2476901, ''L24NT01'', ''78-NT24-0'' + RIGHT(''0'' + CAST(v.n AS varchar(2)), 2),
       ''782476500'' + RIGHT(''0'' + CAST(v.n AS varchar(2)), 2)
FROM (VALUES (1), (2), (3), (4), (5), (6), (7), (8), (9), (10)) AS v (n);
INSERT INTO v2.NOTIFICATION_RCS_XML (NTFXML_ID_NTFXML, NTFXML_ID_ACTRC, NTFXML_TYPE_NOTIFICATION, NTFXML_CODE_GREFFE, NTFXML_ETAT_TRAITMENT,
    NTFXML_DATE_GENERATION, NTFXML_ID_ENCMT) VALUES
    (2476801, 2476301, ''N24'', ''N241'', NULL, ''19780312'', NULL),
    (2476802, 2476302, ''N24'', ''N242'', NULL, ''19780312'', NULL),
    (2476803, 2476303, ''G24'', ''N241'', NULL, ''19780312'', NULL),
    (2476804, 2476304, ''N24'', ''N241'', NULL, ''19780312'', -1),
    (2476805, 2476305, ''N24'', ''N241'', NULL, ''19780312'', 1),
    (2476806, 2476306, ''N24'', ''N241'', NULL, ''19780312'', 2476999),
    (2476807, 2476307, ''N24'', ''E243'', NULL, ''19780312'', 0),
    (2476808, 2476308, ''N24'', ''E243'', NULL, ''19780312'', 0),
    (2476809, 2476309, ''N24'', ''N241'', NULL, ''19780312'', NULL),
    (2476810, 2476310, ''N24'', ''E243'', NULL, ''19780312'', NULL);
',
    N'@aujourdhui datetime', @aujourdhui;
