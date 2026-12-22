-- Jeu de LecteurInscriptionsEndettement et EcrivainInscriptionsEndettement (« Inscriptions d'endettement », PROC_CINS), lot 13 du plan-0b5d53ce
-- (03/12/2026). Identifiants 1 313 xxx. Tables aux colonnes de RIG_DEV (SQL-DEV\DEV, lues le 03/12/2026), creees si absentes, completees
-- sinon ; lignes par sp_executesql. L'inscription et sa creance sont les fiches reprises rec.Inscription et rec.Creance (migrations,
-- Serveur/Recopie/FichesV3.cs:175, :196). DEBITEUR_END, BIEN_CONCERNE et FORMALITE_ENDETTEMENT sont aussi creees par PROC_MMA.sql et
-- PROC_VDOSSIER.sql, joues APRES ce jeu (ordre des noms) et qui ne les completent pas toutes : ce jeu les cree avec LEURS colonnes (le piege
-- de DEBITEUR_END, PROC_MMA.sql:60-62), puis ajoute les siennes. Les inscriptions des gestes sont datees de 2025 : leurs series (ELM, EAR
-- 2025) ne decalent pas le registre « 26e0000001 » que PROC_MMA.gestes attend pour 2026.
IF OBJECT_ID(N'v2.DEBITEUR_END') IS NULL
    CREATE TABLE v2.DEBITEUR_END (DBEND_ID_DBEND int NOT NULL PRIMARY KEY, DBEND_ID_RPRTR int NULL, DBEND_ID_INSCR int NULL);
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_NUM_ORDRE') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_NUM_ORDRE smallint NOT NULL DEFAULT 1;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_DESIGNATION') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_DESIGNATION varchar(128) NULL;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_DENOMINATION') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_DENOMINATION varchar(max) NULL;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_NUM_SIREN') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_NUM_SIREN varchar(10) NULL;
-- Lot 28 (05/12/2026) : la commande d'etat d'endettement (OPEG_DEBITEUR.cs:672-680, CommandeEtatEndettement.cs:173-192, colonnes de RIG_DEV) et
-- la pseudo-variable DATE_CERTIFICAT (PseudoVariable.cs:18-20) ; les colonnes que la commande web n'a pas (son jeu CommandesWebCheck) sont ajoutees.
IF OBJECT_ID(N'v2.COMMANDE_ETAT_ENDETTEMENT') IS NULL
    CREATE TABLE v2.COMMANDE_ETAT_ENDETTEMENT (CMDEND_ID_CMDEND int IDENTITY(3190601, 1) NOT NULL PRIMARY KEY, CMDEND_ID_ENTRP int NULL,
        CMDEND_ID_DMND int NOT NULL, CMDEND_TYPE_INS_CMND varchar(max) NOT NULL, CMDEND_KBIS bit NOT NULL, CMDEND_ETAT_TRAITEMENT varchar(2) NOT NULL,
        CMDEND_ORIGINE varchar(50) NULL, CMDEND_ID_DBEND int NULL, CMDEND_ID_ADRBS_CONCERNANT int NULL, CMDEND_CERTIF_NON_FAILLITE bit NOT NULL);
IF COL_LENGTH('v2.COMMANDE_ETAT_ENDETTEMENT', 'CMDEND_ID_ADRBS_DBEND') IS NULL ALTER TABLE v2.COMMANDE_ETAT_ENDETTEMENT ADD CMDEND_ID_ADRBS_DBEND int NULL;
IF COL_LENGTH('v2.COMMANDE_ETAT_ENDETTEMENT', 'CMDEND_ID_INEDT') IS NULL ALTER TABLE v2.COMMANDE_ETAT_ENDETTEMENT ADD CMDEND_ID_INEDT int NULL;
IF COL_LENGTH('v2.COMMANDE_ETAT_ENDETTEMENT', 'CMDEND_NUMERO_FACTURE') IS NULL ALTER TABLE v2.COMMANDE_ETAT_ENDETTEMENT ADD CMDEND_NUMERO_FACTURE varchar(20) NULL;
IF OBJECT_ID(N'v2.PSEUDO_VARIABLE') IS NULL
    CREATE TABLE v2.PSEUDO_VARIABLE (PSDVR_CPT int IDENTITY(3190701, 1) NOT NULL PRIMARY KEY, PSDVR_ID_DEMANDE int NOT NULL,
        PSDVR_NOM_VARIABLE varchar(50) NOT NULL, PSDVR_VALEUR_VARIABLE varchar(255) NULL);
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_CIVILITE') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_CIVILITE varchar(7) NULL;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_ID_ADRBS') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_ID_ADRBS int NULL;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_DATE_NAISS_FORCEE') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_DATE_NAISS_FORCEE bit NOT NULL DEFAULT 0;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_FORME_JURIDIQUE_UTI') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_FORME_JURIDIQUE_UTI varchar(5) NULL;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_PATRONYME') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_PATRONYME varchar(255) NULL;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_PRENOMS') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_PRENOMS varchar(255) NULL;
IF OBJECT_ID(N'v2.BIEN_CONCERNE') IS NULL
    CREATE TABLE v2.BIEN_CONCERNE (BNCNC_ID_BNCNC int NOT NULL PRIMARY KEY, BNCNC_ID_INSCR int NULL, BNCNC_NUM_ORDRE smallint NULL,
        BNCNC_TYPE_BIEN varchar(3) NULL, BNCNC_TYPE_CATEGORIE_BIEN varchar(5) NULL, BNCNC_DESCRIPTION varchar(max) NULL,
        BNCNC_NOMBRE varchar(10) NULL, BNCNC_VALEUR money NULL);
IF COL_LENGTH('v2.BIEN_CONCERNE', 'BNCNC_SAISIE_PARTIELLE') IS NULL ALTER TABLE v2.BIEN_CONCERNE ADD BNCNC_SAISIE_PARTIELLE bit NOT NULL DEFAULT 0;
IF COL_LENGTH('v2.BIEN_CONCERNE', 'BNCNC_DEPLACEMENT') IS NULL ALTER TABLE v2.BIEN_CONCERNE ADD BNCNC_DEPLACEMENT bit NOT NULL DEFAULT 0;
IF COL_LENGTH('v2.BIEN_CONCERNE', 'BNCNC_FACT_ANNEXEE') IS NULL ALTER TABLE v2.BIEN_CONCERNE ADD BNCNC_FACT_ANNEXEE bit NOT NULL DEFAULT 0;
IF COL_LENGTH('v2.BIEN_CONCERNE', 'BNCNC_DIMINUTION_PART_STOCKS') IS NULL ALTER TABLE v2.BIEN_CONCERNE ADD BNCNC_DIMINUTION_PART_STOCKS bit NOT NULL DEFAULT 0;
IF OBJECT_ID(N'v2.FORMALITE_ENDETTEMENT') IS NULL
    CREATE TABLE v2.FORMALITE_ENDETTEMENT (FMEDT_ID_FMEDT int NOT NULL PRIMARY KEY, FMEDT_ID_INSCR int NULL, FMEDT_ID_MNMRG int NULL,
        FMEDT_DATE_FORMALITE datetime NOT NULL, FMEDT_NUM_REGISTRE varchar(10) NULL, FMEDT_TRAITEMENT_SURV bit NOT NULL DEFAULT 0,
        FMEDT_IS_DEMAT bit NOT NULL DEFAULT 0, FMEDT_VIDI_ARCHIVAGE_ETAT varchar(2) NOT NULL DEFAULT 0);
IF OBJECT_ID(N'v2.CREANCIER') IS NULL
    CREATE TABLE v2.CREANCIER (CREND_ID_CREND int NOT NULL PRIMARY KEY, CREND_ID_CRRPR int NULL, CREND_ID_INSCR int NULL, CREND_ID_DMCEL int NULL,
        CREND_ID_ADRBS int NULL, CREND_NUM_ORDRE smallint NOT NULL, CREND_SUBROGE bit NOT NULL, CREND_CIVILITE varchar(7) NULL,
        CREND_NOM varchar(255) NULL, CREND_RESOLUTION bit NOT NULL, CREND_FORME_JURIDIQUE_UTI varchar(5) NULL, CREND_NUM_SIREN varchar(9) NULL,
        CREND_RCS_VILLE varchar(4) NULL);
IF OBJECT_ID(N'v2.DOMICILE_ELU') IS NULL
    CREATE TABLE v2.DOMICILE_ELU (DMCEL_ID_DMCEL int NOT NULL PRIMARY KEY, DMCEL_TEXTE varchar(255) NULL, DMCEL_LIGNE_ADRESSE_1 varchar(255) NULL,
        DMCEL_LIGNE_ADRESSE_2 varchar(255) NULL, DMCEL_CODE_POSTAL varchar(10) NULL, DMCEL_LOCALITE_POSTALE varchar(70) NULL, DMCEL_ID_ADRBS int NULL);
IF OBJECT_ID(N'v2.TYPE_INSCRIPTION') IS NULL
    CREATE TABLE v2.TYPE_INSCRIPTION (R_TYPEINSCRI_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEINSCRI_LIBELLE_ECRAN varchar(35) NOT NULL,
        R_TYPEINSCRI_FILE_NUMERO varchar(5) NULL, R_TYPEINSCRI_VALIDITE_ANNEES smallint NULL, R_TYPEINSCRI_RENOUVELABLE bit NULL,
        R_TYPEINSCRI_MONTANT_OBLIGATOIRE bit NULL, R_TYPEINSCRI_ARTICLE_INS_SANS_PALIER varchar(32) NULL, R_TYPEINSCRI_ARTICLE_INS_PALIER1 varchar(32) NULL,
        R_TYPEINSCRI_ARTICLE_INS_PALIER2 varchar(32) NULL, R_TYPEINSCRI_ARTICLE_INS_PALIER3 varchar(32) NULL, R_TYPEINSCRI_ARTICLE_INS_PALIER4 varchar(32) NULL,
        R_TYPEINSCRI_ARTICLE_REN_SANS_PALIER varchar(32) NULL);
-- La colonne que la sonde des commandes web du parcours complet lit et remplit (tests/ParcoursCompletCheck/Sondes/CommandesWeb.cs:79-86) :
-- elle ne cree TYPE_INSCRIPTION que si elle manque. fix-ok: mesure le 03/12/2026 (ParcoursCompletCheck) -- « Invalid column name
-- 'R_TYPEINSCRI_PARIS' » quand ce jeu creait la table sans elle.
IF COL_LENGTH('v2.TYPE_INSCRIPTION', 'R_TYPEINSCRI_PARIS') IS NULL ALTER TABLE v2.TYPE_INSCRIPTION ADD R_TYPEINSCRI_PARIS varchar(16) NULL;
IF OBJECT_ID(N'v2.INSCRIPTION_PARAMETRE') IS NULL
    CREATE TABLE v2.INSCRIPTION_PARAMETRE (INEDTP_ID_INEDTP int NOT NULL PRIMARY KEY, INEDTP_TYPE_INSCRIPTION varchar(5) NULL,
        INEDTP_PARAM_NOM varchar(50) NOT NULL, INEDTP_PARAM_VALEUR varchar(max) NULL, INEDTP_PARAM_DATE_ACTIVATION datetime NOT NULL);
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_INSCR') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_INSCR int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_FMEDT') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_FMEDT int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_EN_COURS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_EN_COURS bit NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NUM_INDICATIF') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NUM_INDICATIF varchar(14) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_LES_NUMEROS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_LES_NUMEROS varchar(128) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_DMND_MERE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_DMND_MERE int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_AFFRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_AFFRE int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM_UTILISATEUR') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM_UTILISATEUR varchar(128) NULL;
-- ARTICLE_CORRESP a la definition de PROC_DCA.sql (joue apres, qui ne la cree que s'il la trouve absente), pour les correspondances de
-- l'article de la location ; ARTICLE et ARTICLE_COMPOSITION sont de Retires/PROC_ARTICLE.sql (joue avant), les periodes de PROC_DCA.sql.
IF OBJECT_ID(N'v2.ARTICLE_CORRESP') IS NULL
    CREATE TABLE v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO int NOT NULL PRIMARY KEY, ARTCO_CODE_ARTICLE_BASE varchar(18) NULL,
        ARTCO_CODE_ARTICLE_CORRESP varchar(18) NULL, ARTCO_DATE_DEBUT date NOT NULL, ARTCO_REGROUPEMENT varchar(512) NULL);
IF COL_LENGTH('v2.ARTICLE_CORRESP', 'ARTCO_ID_ARCOP') IS NULL ALTER TABLE v2.ARTICLE_CORRESP ADD ARTCO_ID_ARCOP int NULL;
-- PARAMETRE_EDITION : la definition de Retires/PROC_BORDLR.sql (joue avant) si elle manque, et le libelle du document de PROC_DASBEN.sql
-- (joue apres, qui ne l'ajoute que s'il le trouve absent). Les tables de la reclamation et du refus (EVENEMENT_ATTENDU, son detail,
-- MOTIF_EVENEMENT, CODE_MOTIF et son motif 9LIB, LETTRE_RECOMMANDEE) sont celles de PROC_DCA.sql, joue avant les gestes.
IF OBJECT_ID(N'v2.PARAMETRE_EDITION') IS NULL
    CREATE TABLE v2.PARAMETRE_EDITION (PRMED_CODE varchar(40) NOT NULL PRIMARY KEY, PRMED_LIBELLE varchar(100) NOT NULL,
        PRMED_RECTO_VERSO bit NOT NULL DEFAULT 0, PRMED_AFFICHER_AVANT_IMPRESSION bit NOT NULL DEFAULT 0, PRMED_CODE_CFECP varchar(50) NULL,
        PRMED_LISTE varchar(4000) NOT NULL DEFAULT '', PRMED_CODE_ENTITE_SOURCE varchar(16) NULL, PRMED_CODE_PROCESSUS varchar(40) NULL,
        PRMED_CODE_MAQUETTE varchar(40) NULL, PRMED_TYPE_GENERATION varchar(15) NULL, PRMED_NOMBRE_EXEMPLAIRES int NOT NULL DEFAULT 1,
        PRMED_READ_ONLY bit NOT NULL DEFAULT 0, PRMED_NUM_GROUPE_IMPRESSION varchar(30) NULL, PRMED_TRIBUNAL_DIGITAL_NATURE_DOC varchar(50) NULL);
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_LIBELLE_DOCUMENT') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_LIBELLE_DOCUMENT varchar(255) NULL;
-- Le renouvellement d'une inscription du Tresor (blocs 11 a 15 des gestes) : ses mentions en marge et la radiation de l'ancienne, aux
-- colonnes de RIG_DEV. MENTION_MARGINALE est aussi creee par PROC_MMA.sql (joue apres, qui la complete) ; RADIATION_TOTALE par la sonde
-- des requisitions du parcours complet (tests/ParcoursCompletCheck/Sondes/Requisitions.cs:34-36, si elle manque), avec la meme cle IDENTITY.
IF OBJECT_ID(N'v2.MENTION_MARGINALE') IS NULL
    CREATE TABLE v2.MENTION_MARGINALE (MNMRG_ID_MNMRG int NOT NULL PRIMARY KEY, MNMRG_ID_INSCR int NULL, MNMRG_DATE datetime NULL,
        MNMRG_TEXTE_MENTION varchar(max) NULL, MNMRG_TYPE_MMA varchar(5) NULL, MNMRG_NUM_REGISTRE varchar(10) NULL, MNMRG_ETAT_EDIT_C bit NOT NULL DEFAULT 0);
-- fix-ok: extension (lot 28, 05/12/2026) -- cause mesuree : Inscription.cs:1883 ecrit le commentaire de l inscription dans ZONE_NOTE (colonnes
-- de RigBaseGreffe/GREFFE/ZONE_NOTE.cs : ZNNT_ID_ZNNT identite, ZNNT_DATE datetime NOT NULL, ZNNT_PUBLIABLE bit NOT NULL) ; le banc n avait pas la table.
IF OBJECT_ID(N'v2.ZONE_NOTE') IS NULL
    CREATE TABLE v2.ZONE_NOTE (ZNNT_ID_ZNNT int IDENTITY(1315001, 1) NOT NULL PRIMARY KEY, ZNNT_ID_INSCR int NULL, ZNNT_DATE datetime NOT NULL,
        ZNNT_TEXTE varchar(max) NULL, ZNNT_PUBLIABLE bit NOT NULL DEFAULT 0);
IF OBJECT_ID(N'v2.RADIATION_TOTALE') IS NULL
    CREATE TABLE v2.RADIATION_TOTALE (RDTTL_ID_INSCR int NOT NULL, RDTTL_DATE_RADIATION datetime NOT NULL, RDTTL_TEXTE_RADIATION varchar(max) NULL,
        RDTTL_NUM_REGISTRE varchar(10) NULL, RDTTL_ID_RDTTL int IDENTITY(1313901, 1) NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.RADIATION_TOTALE', 'RDTTL_TEXTE_RADIATION') IS NULL ALTER TABLE v2.RADIATION_TOTALE ADD RDTTL_TEXTE_RADIATION varchar(max) NULL;
IF COL_LENGTH('v2.RADIATION_TOTALE', 'RDTTL_NUM_REGISTRE') IS NULL ALTER TABLE v2.RADIATION_TOTALE ADD RDTTL_NUM_REGISTRE varchar(10) NULL;
-- fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée : grep de ce fichier avant ajout, 0 occurrence de WARRANT ni d''EtatWarrant ; le banc n''avait ni
-- la table du warrant (RigBaseGreffe/GREFFE/WARRANT.cs) ni le paramètre qui la rend visible (InscriptionParametre.cs:539).
-- Le WARRANT de l''inscription (RIG v2 : RigBaseGreffe/GREFFE/WARRANT.cs, les 13 colonnes WARRAN_* de son mapping ; WARRAN_ID_INSCR = rec.Inscription.Id).
IF OBJECT_ID(N'v2.WARRANT') IS NULL
    CREATE TABLE v2.WARRANT (WARRAN_ID_WARRAN int IDENTITY(1, 1) NOT NULL PRIMARY KEY, WARRAN_IS_AVIS bit NOT NULL DEFAULT 0,
        WARRAN_DISPENSE_A_ESCOMPTE bit NOT NULL DEFAULT 0, WARRAN_QUALITE_DEBITEUR varchar(24) NULL, WARRAN_DATE_ENVOI_LRAR datetime NULL,
        WARRAN_DATE_OPPOSITION datetime NULL, WARRAN_ID_INSCR int NOT NULL, WARRAN_IS_TRANSFERT bit NULL, WARRAN_NUM_INITIAL varchar(32) NULL,
        WARRAN_DATE_INITIAL datetime NULL, WARRAN_LIEU_INITIAL varchar(128) NULL, WARRAN_NUM_ORDRE_ATTRIB bit NULL,
        WARRAN_ACCEPTATION_GARDE bit NULL, WARRAN_INTERDICTION_ALIENER bit NULL);

EXEC sp_executesql N'
-- Les parametres d''edition des inscriptions, aux colonnes de RIG_DEV (PARAMETRE_EDITION lue le 03/12/2026) ; LRAR_RCS est de PROC_DCA.sql.
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_CODE_MAQUETTE, PRMED_TYPE_GENERATION, PRMED_CODE_PROCESSUS,
    PRMED_RECTO_VERSO, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_CODE_ENTITE_SOURCE) VALUES
    (''LETTRE_ENVOI_ENDETTE'', ''lettre d''''envoi des endettements'', ''lettre d''''envoi des endettements'', ''LETTRE_ENVOI_ENDETTE'', ''FUSION_RIG'', ''ALL_INSCRIPTIONS_LOT2'', 1, 0, ''INSCRIPTION''),
    (''LOT1_BORDACTE_1_IMP'', ''bordereau de numérisation des inscriptions pour impression en mode LOT2'', ''Bordereau de numérisation'', ''BORDACTE_1_IMP'', ''RIG_LOT_UN'', ''BORDACTE'', 0, 0, NULL),
    (''LOT2_RECEPISSE_INS'', ''Récépissé d''''inscription'', ''Récépissé d''''inscription'', ''LOT2_RECEPISSE_INS'', ''FUSION_RIG'', ''ALL_INSCRIPTIONS_LOT2'', 1, 0, ''INSCRIPTION''),
    (''LOT2_FACTURE'', ''Facture pour impression en mode LOT2'', ''Facture'', ''FACT_3_IMP'', ''RIG_LOT_UN'', ''FACT'', 0, 0, NULL),
    (''LOT2_RECLAM_INS'', ''Lettre de réclam - inscriptions'', ''Lettre de réclam - inscriptions'', ''LOT2_RECLAM_INS'', ''FUSION_RIG'', ''ALL_INSCRIPTIONS_LOT2'', 1, 1, ''INSCRIPTION''),
    (''LOT2_ATTENTE_INS'', ''Lettre de mise en attente - inscriptions'', ''Lettre de mise en attente - inscriptions'', ''LOT2_ATTENTE_INS'', ''FUSION_RIG'', ''ALL_INSCRIPTIONS_LOT2'', 1, 1, ''INSCRIPTION''), -- libellé de banc : RIG v2 ne le porte pas (PROC_INSCRIPTION_GENERIQUE.cs:981) ; la base du greffe le fixe, non lu : à reconfirmer au lot 17
    (''LOT2_REFUS_INS'', ''Lettre de refus des inscriptions'', ''Lettre de refus des inscriptions'', ''LOT2_REFUS_INS'', ''FUSION_RIG'', ''ALL_INSCRIPTIONS_LOT2'', 1, 1, ''INSCRIPTION'');
-- Les reglages des inscriptions de RIG_DEV (PARAMETRAGE lu le 03/12/2026) : le bordereau de numerisation imprime, le nom de l''agent sur le
-- recommande (pas ses initiales).
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT r.c, r.l, r.v FROM (VALUES (''INS_IMPRIMER_BORDEREAU_NUM'', ''Edition des bordereaux de numérisation dans les inscriptions'', ''1''),
                                  (''INITIALES_LRAR_INSCRIPTIONS'', ''1 : seulement les initiales de l''''utilisateur dans le LRAR des inscriptions'', ''0'')) AS r (c, l, v)
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.c);
-- Le refus en recommande (RIG_DEV, facture 26-016942 de D2607200492 : 26-PNRET titre, 26-1, 26-9, 807) : 24-PNRET (DoGetArticlesRefus) passe
-- a 26-PNRET le 02/03/2026 ; leur composition reduite ici a l''avis 9 de la periode.
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1313703, ''24-PNRET'', ''Refus de formalité sur le registre des sûretés mobilières'', 0, ''TI'', ''20240501'', ''A'', ''24-PNRET'', 2300191),
    (1313704, ''24-9'', ''Convocation ou avis.'', 1.08, ''PR'', ''20240501'', ''A'', ''24-9'', 2300191),
    (1313705, ''26-PNRET'', ''Refus de formalité sur le registre des sûretés mobilières'', 0, ''TI'', ''20260302'', ''A'', ''26-PNRET'', 2300191),
    (1313706, ''26-9'', ''Convocation ou avis.'', 1.03, ''PR'', ''20260302'', ''A'', ''26-9'', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES (1313703, 1313704, 1), (1313705, 1313706, 1);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1313714, ''24-PNRET'', ''26-PNRET'', ''20260302'', ''R-PNRET'', 6);

-- Les types d''inscription et leurs articles, aux valeurs de RIG_DEV (TYPE_INSCRIPTION lue le 03/12/2026) ; H, maritime, est refuse par la V3.
INSERT INTO v2.TYPE_INSCRIPTION (R_TYPEINSCRI_VALEUR, R_TYPEINSCRI_LIBELLE_ECRAN, R_TYPEINSCRI_FILE_NUMERO, R_TYPEINSCRI_VALIDITE_ANNEES,
    R_TYPEINSCRI_RENOUVELABLE, R_TYPEINSCRI_MONTANT_OBLIGATOIRE, R_TYPEINSCRI_ARTICLE_INS_SANS_PALIER, R_TYPEINSCRI_ARTICLE_INS_PALIER1,
    R_TYPEINSCRI_ARTICLE_INS_PALIER2, R_TYPEINSCRI_ARTICLE_INS_PALIER3, R_TYPEINSCRI_ARTICLE_INS_PALIER4, R_TYPEINSCRI_ARTICLE_REN_SANS_PALIER)
SELECT v.* FROM (VALUES
    (''L'', ''Location'', ''ELM'', 5, 1, 0, ''16-PNLM'', NULL, NULL, NULL, NULL, NULL),
    (''N'', ''Nantissement fonds de commerce'', ''EFC'', 10, 1, 1, NULL, ''16-PNFC1'', ''16-PNFC1'', ''16-PNFC2'', ''16-PNFC3'', NULL),
    (''H'', ''Hypothèque fluviale'', ''EHF'', 10, 1, 1, NULL, ''16-PNHF1'', ''16-PNHF1'', ''16-PNHF2'', ''16-PNHF2'', NULL),
    -- Le type W (warrant) : VALEURS DE BANC (libellé de l''écran, série, durée) non lues dans RIG_DEV (interdit) : à reconfirmer au lot 17 ;
    -- son article n''est pas semé, la saisie le donne (« Facturation › Articles »).
    (''W'', ''Warrant'', ''EWA'', 5, 1, 0, NULL, NULL, NULL, NULL, NULL, NULL))
    AS v (a, b, c, d, e, f, g, h, i, j, k, l)
WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_INSCRIPTION AS t WHERE t.R_TYPEINSCRI_VALEUR = v.a);

-- Les parametres d''inscription de RIG_DEV (INSCRIPTION_PARAMETRE lue le 03/12/2026) : le defaut et la location ; le nantissement n''a pas de
-- ligne pour IsObliCreEndMontant ici, qui se lit donc dans la colonne d''origine R_TYPEINSCRI_MONTANT_OBLIGATOIRE (montant exige).
INSERT INTO v2.INSCRIPTION_PARAMETRE (INEDTP_ID_INEDTP, INEDTP_TYPE_INSCRIPTION, INEDTP_PARAM_NOM, INEDTP_PARAM_VALEUR, INEDTP_PARAM_DATE_ACTIVATION) VALUES
    (1313801, NULL, ''TypeNumeroMetier'', ''EFA'', ''18000101''), (1313802, ''L'', ''TypeNumeroMetier'', ''ELM'', ''18000101''),
    (1313803, NULL, ''NbAnneeDeValidite'', ''5'', ''18000101''), (1313804, NULL, ''NbMoisDeValidite'', '''', ''18000101''),
    (1313805, ''L'', ''NbMoisDeValidite'', ''0'', ''18000101''), (1313806, NULL, ''NbMoisAvantDiffusion'', ''0'', ''18000101''),
    (1313807, NULL, ''NbJoursAvantDiffusion'', ''0'', ''18000101''), (1313808, NULL, ''IsRenouvelable'', ''1'', ''18000101''),
    (1313809, NULL, ''FacturerFraisPostaux'', ''1'', ''18000101''), (1313810, ''L'', ''FacturerFraisPostaux'', ''0'', ''18000101''),
    (1313811, ''L'', ''IsObliCreEndMontant'', ''0'', ''18000101''), (1313812, NULL, ''IsObliCreancierAdresse'', ''1'', ''18000101''),
-- Le paramètre EtatWarrant des types à warrant (W, WA) : VALEURS DE BANC (2 = visible, non obligatoire ; RIG v2 : EtatWarrant, InscriptionParametre.cs:539).
-- Non lues dans RIG_DEV (interdit) : à reconfirmer au lot 17. Un type sans ligne (L) n''a pas l''étape warrant.
    (1314001, ''W'', ''EtatWarrant'', ''2'', ''18000101''), (1314002, ''WA'', ''EtatWarrant'', ''2'', ''18000101''),
    (1314003, ''W'', ''TypeNumeroMetier'', ''EWA'', ''18000101'');

-- Le debiteur : PEAC LOCATAIRE, dossier 2013B13301 ; son entreprise, son adresse.
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NomVoie, CodePostal, Localite, Pays) VALUES (1313501, ''6 avenue du Banc'', ''38000'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES (''PM'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
INSERT INTO ref.FormeJuridique (Code) SELECT v.c FROM (VALUES (''SARL'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1313301, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, FormeJuridique, IdAdresse)
    VALUES (1313301, 1313301, ''513133010'', ''PM'', ''LOCATAIRE DU BANC'', ''SARL'', 1313501);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ProvisoirementSans, CompteurMaj,
    DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
    VALUES (1313301, 1313301, ''B1'', ''2013B13301'', ''513133010'', ''20130101'', ''C'', 0, 0, ''20130101'', ''A'', ''C'', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;

-- Trois inscriptions deja saisies (lues par la liste) : 1313101 location validee seule, 1313102 credit-bail d''une saisie en masse (demande
-- mere 1313200), 1313103 nantissement en reclamation (sans inscription encore).
SET IDENTITY_INSERT rec.Creance ON;
INSERT INTO rec.Creance (Id, LiquideEvaluee, Monnaie, MontantTotal, SaufMemoire, Article244, DispositionsParticulieres, AlienableChosesFongibles,
    AlienablePartsSociales, ActionResolutoire, PacteCommissoire, MarqueBrevetDessinModele) VALUES
    (1313151, 1, ''EUR'', 72512.78, 0, 0, 0, 0, 0, 0, 0, 0), (1313152, 1, ''EUR'', 15000.00, 0, 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.Creance OFF;
SET IDENTITY_INSERT rec.Inscription ON;
INSERT INTO rec.Inscription (Id, IdCreance, NumeroInscription, TypeInscription, ParTransfert, DateInscription, DatePeremption, Renouvelable, EtatInfo, DateDiffusion) VALUES
    (1313101, 1313151, ''2026L000101'', ''L'', 0, ''20260323'', ''20310323'', 1, ''1'', ''20260323''),
    (1313102, 1313152, ''2026C000201'', ''C'', 0, ''20260320'', ''20310320'', 1, ''1'', ''20260320'');
SET IDENTITY_INSERT rec.Inscription OFF;
INSERT INTO v2.DEBITEUR_END (DBEND_ID_DBEND, DBEND_ID_RPRTR, DBEND_ID_INSCR, DBEND_NUM_ORDRE, DBEND_CIVILITE, DBEND_DENOMINATION, DBEND_NUM_SIREN) VALUES
    (1313161, 1313301, 1313101, 1, ''PM'', ''LOCATAIRE DU BANC'', ''513133010''),
    (1313162, NULL, 1313102, 1, ''PM'', ''CREDIT PRENEUR'', ''513133020'');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_ID_INSCR, DMND_NOM, DMND_DATE_CREATION,
    DMND_DATE_VALIDATION, DMND_ID_DMND_MERE) VALUES
    (1313201, ''D2601313201'', ''V'', ''CINS'', 0, 1313101, ''LOCATAIRE DU BANC (513133010) (INS_LM)'', ''20260323'', ''20260323'', NULL),
    (1313200, ''D2601313200'', ''V'', ''CINSM'', 0, NULL, NULL, ''20260320'', ''20260320'', NULL),
    (1313202, ''D2601313202'', ''V'', ''CINS'', 0, 1313102, ''CREDIT PRENEUR (513133020) (INS_CB)'', ''20260320'', ''20260320'', 1313200),
    (1313203, ''D2601313203'', ''N'', ''CINS'', 0, NULL, ''Réclamée à l''''encontre de FONDS DU BANC'', ''20260318'', ''20260319'', NULL);

-- Le tarif de la location en 2025 (RIG_DEV, facture 26-018767 de D2608200613 : 26-PNLM titre, 26-121-1 a 16,91 TTC) : le code de
-- TYPE_INSCRIPTION (16-PNLM) passe par ses correspondances jusqu''a la periode 5 (2024 -> 02/03/2026) : 24-PNLM, sa composition 24-121-1.
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1313701, ''24-PNLM'', ''Inscription d''''un contrat de location'', 0, ''TI'', ''20240501'', ''A'', ''24-PNLM'', 2300191),
    (1313702, ''24-121-1'', ''Inscription des contrats de location'', 14.09, ''PR'', ''20240501'', ''A'', ''24-121-1'', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES (1313701, 1313702, 1);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1313711, ''16-PNLM'', ''21-PNLM'', ''20210101'', ''R-PNLM'', 4), (1313712, ''21-PNLM'', ''24-PNLM'', ''20240501'', ''R-PNLM'', 5),
    (1313713, ''24-PNLM'', ''26-PNLM'', ''20260302'', ''R-PNLM'', 6);

-- Les series des inscriptions de 2025 : la location (ELM, « 2025L000001 ») et le registre (EAR, « 25e0000001 »), aux structures de RIG_DEV.
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''ELM'' AND Annee = 2025)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''ELM'', 2025, ''ALC'', 4, ''L'', 6, 1);
-- La série du warrant (type W, TypeNumeroMetier EWA) : valeur de banc, lettre W ; non lue dans RIG_DEV (interdit), à reconfirmer au lot 17.
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''EWA'' AND Annee = 2025)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''EWA'', 2025, ''ALC'', 4, ''W'', 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''EAR'' AND Annee = 2025)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''EAR'', 2025, ''ALC'', 2, ''e'', 7, 1);

-- Le privilege du Tresor (T), aux valeurs de RIG_DEV (TYPE_INSCRIPTION et INSCRIPTION_PARAMETRE lus le 03/12/2026) : serie EPT (« 2025T000001 »,
-- comme 2025T000001 de RIG_DEV), 4 ans, montant facultatif ; sa colonne d''article de renouvellement vaut 16-PNPTRE, comme dans RIG_DEV, que
-- RIG v2 ne lit plus (ancien traitement, PROC_CINS.cs:412-413) : il facture 24-PNPTRS (titre, « Subrogation d''une inscription de tresor »)
-- et sa composition 24-86 a 2,13 HT (D2501401438 et D2401801021 de RIG_DEV, lus le 04/12/2026), l''article que l''agent saisit au bloc 14.
INSERT INTO v2.TYPE_INSCRIPTION (R_TYPEINSCRI_VALEUR, R_TYPEINSCRI_LIBELLE_ECRAN, R_TYPEINSCRI_FILE_NUMERO, R_TYPEINSCRI_VALIDITE_ANNEES,
    R_TYPEINSCRI_RENOUVELABLE, R_TYPEINSCRI_MONTANT_OBLIGATOIRE, R_TYPEINSCRI_ARTICLE_INS_SANS_PALIER, R_TYPEINSCRI_ARTICLE_REN_SANS_PALIER)
SELECT ''T'', ''Privilège du trésor'', ''EPT'', 4, 1, 0, ''16-PNPT'', ''16-PNPTRE'' WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_INSCRIPTION WHERE R_TYPEINSCRI_VALEUR = ''T'');
INSERT INTO v2.INSCRIPTION_PARAMETRE (INEDTP_ID_INEDTP, INEDTP_TYPE_INSCRIPTION, INEDTP_PARAM_NOM, INEDTP_PARAM_VALEUR, INEDTP_PARAM_DATE_ACTIVATION) VALUES
    (1313813, ''T'', ''TypeNumeroMetier'', ''EPT'', ''18000101''), (1313814, ''T'', ''NbAnneeDeValidite'', ''4'', ''18000101''),
    (1313815, ''T'', ''NbMoisDeValidite'', ''0'', ''18000101''), (1313816, ''T'', ''IsObliCreEndMontant'', ''0'', ''18000101'');
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''EPT'' AND Annee = 2025)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''EPT'', 2025, ''ALC'', 4, ''T'', 6, 1);
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1313707, ''24-PNPTRS'', ''Subrogation d''''une inscription de trésor'', 0, ''TI'', ''20240501'', ''A'', ''24-PNPTRS'', 2300191),
    (1313708, ''24-86'', ''Inscription suivante, le renouvellement d''''une inscription ou la subrogation'', 2.13, ''PR'', ''20240501'', ''A'', ''24-86'', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES (1313707, 1313708, 1);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1313715, ''16-PNPTRS'', ''21-PNPTRS'', ''20210101'', ''R-PNPTRS'', 4), (1313716, ''21-PNPTRS'', ''24-PNPTRS'', ''20240501'', ''R-PNPTRS'', 5),
    (1313717, ''24-PNPTRS'', ''26-PNPTRS'', ''20260302'', ''R-PNPTRS'', 6);

-- L''inscription du Tresor a renouveler (comme 2024T000016 de RIG_DEV, renouvelee par D2501401439) : prise contre LOCATAIRE DU BANC,
-- renouvelable, perimee le 15/01/2027, non radiee ; son registre 23e0000101 sera celui de sa radiation.
SET IDENTITY_INSERT rec.Creance ON;
INSERT INTO rec.Creance (Id, LiquideEvaluee, Monnaie, MontantTotal, SaufMemoire, Article244, DispositionsParticulieres, AlienableChosesFongibles,
    AlienablePartsSociales, ActionResolutoire, PacteCommissoire, MarqueBrevetDessinModele) VALUES (1313153, 1, ''EUR'', 1234.56, 0, 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.Creance OFF;
SET IDENTITY_INSERT rec.Inscription ON;
INSERT INTO rec.Inscription (Id, IdCreance, NumeroInscription, TypeInscription, ParTransfert, DateInscription, DatePeremption, Renouvelable, EtatInfo,
    DateDiffusion, NumeroRegistre, DateMaj) VALUES (1313104, 1313153, ''2023T000101'', ''T'', 0, ''20230115'', ''20270115'', 1, ''1'', ''20230115'', ''23e0000101'', ''20230115'');
SET IDENTITY_INSERT rec.Inscription OFF;
INSERT INTO v2.DEBITEUR_END (DBEND_ID_DBEND, DBEND_ID_RPRTR, DBEND_ID_INSCR, DBEND_NUM_ORDRE, DBEND_CIVILITE, DBEND_DENOMINATION, DBEND_NUM_SIREN) VALUES
    (1313163, 1313301, 1313104, 1, ''PM'', ''LOCATAIRE DU BANC'', ''513133010'');';

-- L'acte d'endettement (lot 28, 05/12/2026 ; OPE_ACTE_ENDETTEMENT.cs) : les tables ACTE_ENDETTEMENT, CODE_ACTE_END et COMPATIBILITE_TYPEINS_ACTEEND, aux colonnes
-- des classes generees de RIG v2 (RigBaseGreffe\GREFFE\ACTE_ENDETTEMENT.cs, CODE_ACTE_END.cs, COMPATIBILITE_TYPEINS_ACTEEND.cs). Aucun jeu ne les creait : la lecture
-- de l'acte echouait sur une table absente. Les codes du banc (NOT, SSP, CPT) sont des donnees de test, pas des lectures de RIG_DEV.
IF OBJECT_ID(N'v2.ACTE_ENDETTEMENT') IS NULL
    CREATE TABLE v2.ACTE_ENDETTEMENT (ACEND_ID_ACEND int IDENTITY(1, 1) NOT NULL PRIMARY KEY, ACEND_ID_MNMRG int NULL, ACEND_ID_RDTTL int NULL,
        ACEND_ID_INSCR int NULL, ACEND_ID_DMCOPJ int NULL, ACEND_DATE_ACTE datetime NULL, ACEND_AUTEUR varchar(128) NULL, ACEND_QUALIF_PROFESSION varchar(5) NULL,
        ACEND_LOCALISATION_AUTEUR varchar(128) NULL, ACEND_LIEU_ENREGISTREMENT varchar(35) NULL, ACEND_DATE_ENREGISTREMENT datetime NULL,
        ACEND_REFERENCES_ENREGIST varchar(35) NULL, ACEND_REPONSE_IMPAYE varchar(35) NULL, ACEND_CODE_ACTE_END varchar(5) NULL,
        ACEND_DESIGNATION varchar(max) NULL, ACEND_ETAT_EDIT_C bit NOT NULL DEFAULT 0, ACEND_CERTIFICAT_DEPOT bit NOT NULL DEFAULT 0,
        ACEND_DUREE_VALIDITE varchar(2) NULL);
IF OBJECT_ID(N'v2.CODE_ACTE_END') IS NULL
    CREATE TABLE v2.CODE_ACTE_END (R_CODEACTEEN_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CODEACTEEN_LIBELLE_ECRAN varchar(60) NULL,
        R_CODEACTEEN_SYNONYME varchar(16) NULL, R_CODEACTEEN_TEXTE_PAR_DEFAUT varchar(max) NULL, R_CODEACTEEN_DATE_PIECE_OBLIG bit NOT NULL DEFAULT 0,
        R_CODEACTEEN_CERTIFICAT_DEPOT bit NOT NULL DEFAULT 0, R_CODEACTEEN_CATEGORIE varchar(3) NULL);
IF OBJECT_ID(N'v2.COMPATIBILITE_TYPEINS_ACTEEND') IS NULL
    CREATE TABLE v2.COMPATIBILITE_TYPEINS_ACTEEND (CPBTA_ID_CPBTA_COMPATIBILITE_TYPEINS_ACTEEND int IDENTITY(1, 1) NOT NULL PRIMARY KEY,
        CPBTA_TYPE_INSCRIPTION varchar(5) NOT NULL, CPBTA_CODE_ACTE_ENDETTEMENT varchar(5) NOT NULL, CPBTA_COMPATIBLE_INS bit NULL,
        CPBTA_COMPATIBLE_RAD bit NULL, CPBTA_COMPATIBLE_AUTEUR bit NULL);
-- Donnees du banc : NOT (acte notarie : date obligatoire, auteur exige pour L), SSP (sous seing prive : ni date ni auteur), CPT (contrat, compatible avec aucun type
-- ici). Le type E exige un acte (EtatActeEnd = 1), L en accepte un (2). Le type E est ajoute : sa péremption part de la date de l'acte.
EXEC sp_executesql N'
INSERT INTO v2.CODE_ACTE_END (R_CODEACTEEN_VALEUR, R_CODEACTEEN_LIBELLE_ECRAN, R_CODEACTEEN_SYNONYME, R_CODEACTEEN_TEXTE_PAR_DEFAUT, R_CODEACTEEN_DATE_PIECE_OBLIG, R_CODEACTEEN_CERTIFICAT_DEPOT, R_CODEACTEEN_CATEGORIE)
SELECT v.Valeur, v.Libelle, v.Valeur, v.Texte, v.DateOblig, 0, ''ACT'' FROM (VALUES (''NOT'', ''Acte notarié'', ''acte notarié de prêt'', 1), (''SSP'', ''Acte sous seing privé'', ''acte sous seing privé'', 0), (''CPT'', ''Contrat de prêt'', ''contrat de prêt'', 0))
    AS v (Valeur, Libelle, Texte, DateOblig)
WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_ACTE_END AS c WHERE c.R_CODEACTEEN_VALEUR = v.Valeur);
INSERT INTO v2.COMPATIBILITE_TYPEINS_ACTEEND (CPBTA_TYPE_INSCRIPTION, CPBTA_CODE_ACTE_ENDETTEMENT, CPBTA_COMPATIBLE_INS, CPBTA_COMPATIBLE_RAD, CPBTA_COMPATIBLE_AUTEUR)
SELECT v.TypeIns, v.Code, v.Ins, 0, v.Auteur FROM (VALUES (''L'', ''NOT'', 1, 1), (''L'', ''SSP'', 1, 0), (''L'', ''CPT'', 0, 0), (''E'', ''SSP'', 1, 0))
    AS v (TypeIns, Code, Ins, Auteur)
WHERE NOT EXISTS (SELECT 1 FROM v2.COMPATIBILITE_TYPEINS_ACTEEND AS p WHERE p.CPBTA_TYPE_INSCRIPTION = v.TypeIns AND p.CPBTA_CODE_ACTE_ENDETTEMENT = v.Code);';
-- Le type E (« Certificat de non paiement ») : absent du jeu ; sa série EFE et son compteur 2025.
EXEC sp_executesql N'
INSERT INTO v2.TYPE_INSCRIPTION (R_TYPEINSCRI_VALEUR, R_TYPEINSCRI_LIBELLE_ECRAN, R_TYPEINSCRI_FILE_NUMERO, R_TYPEINSCRI_VALIDITE_ANNEES,
    R_TYPEINSCRI_RENOUVELABLE, R_TYPEINSCRI_MONTANT_OBLIGATOIRE, R_TYPEINSCRI_ARTICLE_INS_SANS_PALIER, R_TYPEINSCRI_ARTICLE_INS_PALIER1,
    R_TYPEINSCRI_ARTICLE_INS_PALIER2, R_TYPEINSCRI_ARTICLE_INS_PALIER3, R_TYPEINSCRI_ARTICLE_INS_PALIER4, R_TYPEINSCRI_ARTICLE_REN_SANS_PALIER)
SELECT ''E'', ''Certificat de non paiement'', ''EFE'', 5, 0, 0, ''16-PNLM'', NULL, NULL, NULL, NULL, NULL
WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_INSCRIPTION AS t WHERE t.R_TYPEINSCRI_VALEUR = ''E'');
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''EFE'' AND Annee = 2025)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''EFE'', 2025, ''ALC'', 4, ''E'', 6, 1);';
-- Les paramètres du type : l'acte visible (2) pour L, obligatoire (1) pour E ; la série de E.
INSERT INTO v2.INSCRIPTION_PARAMETRE (INEDTP_ID_INEDTP, INEDTP_TYPE_INSCRIPTION, INEDTP_PARAM_NOM, INEDTP_PARAM_VALEUR, INEDTP_PARAM_DATE_ACTIVATION) VALUES
    (1313960, 'L', 'EtatActeEnd', '2', '18000101'), (1313961, 'E', 'EtatActeEnd', '1', '18000101'), (1313962, 'E', 'TypeNumeroMetier', 'EFE', '18000101');

-- Les reglages du poids des inscriptions (lot 28, 07/12/2026 ; PROC_CINS.cs:984-1007) : feuilles admises par enveloppe, valeurs de BANC (non lues sur RIG_DEV).
-- 2 feuilles dans une enveloppe DL -> 15 g -> 801 (Article.GetArticleCourrierByPoids, Article.cs:350-362).
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'INS_MAX_FEUILLES_ENVELOPPE_DL')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('INS_MAX_FEUILLES_ENVELOPPE_DL', 'Feuilles maximum dans une enveloppe DL (banc)', '2');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'INS_MAX_FEUILLES_ENVELOPPE_C5')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('INS_MAX_FEUILLES_ENVELOPPE_C5', 'Feuilles maximum dans une enveloppe C5 (banc)', '4');

-- Le CERTIFICAT DE NON-FAILLITE BLOQUE (lot 28, 07/12/2026 ; CertificatBloqueAsync, CommandeEtatEndettement.BlocageCNF, RIG v2 :470-560) : des
-- entreprises, dossiers et mentions que les refus CNF-1, CNF-3, CNF-4, CNF-5 (Jeux/PROC_CINS.gestes) et leurs jumeaux acceptes (Jeux/Apres/PROC_CINS.gestes,
-- CNF-A1 et CNF-A2) lisent. Valeurs de BANC, non lues sur RIG_DEV (interdit) : identifiants 1 313 303 a 1 313 306 ; SIREN 513133080, 513133090 ;
-- numeros de gestion 2013B13303, 2013B13304, 2015B13305, 2010B13306 (libres). Le motif « PC en cours » n'a PAS de fixture ici : une PC ajoutee
-- changerait la liste de toutes les PC de PROC_MPC.attendu (fichier d'un autre lot) ; il reste au code, non prouve au banc.
-- Les colonnes que RIG v2 lit et que le banc n'a pas encore (PRCLL_NON_DIFFUSABLE, R_CODECLOTUR_ARRET_DIFF_INFO) sont ajoutees ici, comme PROC_DEP.sql
-- le fait pour les siennes (IF COL_LENGTH) : le certificat lit la PC de chaque debiteur (le contrôle PC passe avant les autres motifs).
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_NON_DIFFUSABLE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_NON_DIFFUSABLE bit NULL;
IF COL_LENGTH('v2.CODE_CLOTURE', 'R_CODECLOTUR_ARRET_DIFF_INFO') IS NULL ALTER TABLE v2.CODE_CLOTURE ADD R_CODECLOTUR_ARRET_DIFF_INFO bit NULL;
-- X2 DU BANC (1 313 303) : un B1 (2013B13303) et un B2 PLUS RECENT (2014B13304) ; MENTION DU BANC (1 313 305) : un B1 (2015B13305, le plus recent)
-- et un B2 plus ancien (2010B13306).
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('PM')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
INSERT INTO ref.FormeJuridique (Code) SELECT v.c FROM (VALUES ('SARL')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1313303, 'Morale'), (1313305, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, FormeJuridique, IdAdresse) VALUES
    (1313303, 1313303, '513133080', 'PM', 'X2 DU BANC', 'SARL', NULL),
    (1313305, 1313305, '513133090', 'PM', 'MENTION DU BANC', 'SARL', NULL);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ProvisoirementSans, CompteurMaj,
    DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise) VALUES
    (1313303, 1313303, 'B1', '2013B13303', '513133080', '20130101', 'C', 0, 0, '20130101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
    (1313304, 1313303, 'B2', '2014B13304', '513133080', '20140101', 'C', 0, 0, '20140101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
    (1313305, 1313305, 'B1', '2015B13305', '513133090', '20150101', 'C', 0, 0, '20150101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
    (1313306, 1313305, 'B2', '2010B13306', '513133090', '20100101', 'C', 0, 0, '20100101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
-- Le dossier MENTION DU BANC 2010B13306 a un lien DEBITEUR_AUTRE (il est debiteur d'une PC ; la PC elle-meme n'est pas posee, voir plus haut) : sa mention PC
-- ne le bloque pas (CommandeEtatEndettement.cs:503-512) ;
-- celle de son Kbis le bloque, parce qu'il est un X2 (CNF-5). Tables creees si elles manquent, colonnes de RIG v2 ; les INSERT passent par EXEC (ils
-- referencent une table ou une colonne creee dans ce meme lot).
-- DEBITEUR_AUTRE a la definition de RIG_DEV de Retires/PROC_DEBITEURS_MULTIPLES.sql (jouee ensuite : sa creation est sautee si la table existe, et
-- ses lignes ont TOUTES ces colonnes). Le lien de ce dossier : une extension de la PC 1313990, identifiant sans PC posee (seul le lien compte ici).
IF OBJECT_ID(N'v2.DEBITEUR_AUTRE') IS NULL
    CREATE TABLE v2.DEBITEUR_AUTRE (DBTAT_ID_DBTAT int NOT NULL PRIMARY KEY, DBTAT_ID_PRCLL int NOT NULL, DBTAT_ID_NINSC int NULL,
        DBTAT_ID_DSRCS int NULL, DBTAT_ID_RPRTR int NOT NULL, DBTAT_NUM_ORDRE int NOT NULL, DBTAT_NOM_DEBITEUR varchar(250) NOT NULL,
        DBTAT_ID_ADRBS int NOT NULL, DBTAT_DATE_EXTENSION datetime NOT NULL, DBTAT_LIEN_PRINCIPALE varchar(3) NULL,
        DBTAT_INSCRIT_REGISTRE_METIER bit NOT NULL, DBTAT_NUM_RM varchar(10) NULL, DBTAT_DEPARTEMENT_RM varchar(3) NULL,
        DBTAT_RM_DEPENDANT varchar(10) NULL);
EXEC('INSERT INTO v2.DEBITEUR_AUTRE (DBTAT_ID_DBTAT, DBTAT_ID_PRCLL, DBTAT_ID_RPRTR, DBTAT_NUM_ORDRE, DBTAT_NOM_DEBITEUR, DBTAT_ID_ADRBS, DBTAT_DATE_EXTENSION,
    DBTAT_INSCRIT_REGISTRE_METIER, DBTAT_ID_DSRCS) VALUES (1313991, 1313990, 1313305, 1, ''MENTION DU BANC'', 1, ''20100101'', 0, 1313306);');
IF OBJECT_ID(N'v2.CODE_MENTION') IS NULL
    CREATE TABLE v2.CODE_MENTION (R_CODEMENTIO_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CODEMENTIO_TYPE_MENTION varchar(1) NOT NULL);
EXEC('IF NOT EXISTS (SELECT 1 FROM v2.CODE_MENTION WHERE R_CODEMENTIO_VALEUR = ''PCVEC'') INSERT INTO v2.CODE_MENTION (R_CODEMENTIO_VALEUR, R_CODEMENTIO_TYPE_MENTION) VALUES (''PCVEC'', ''P'');');
IF OBJECT_ID(N'v2.MENTION_OBSERVATION') IS NULL
    CREATE TABLE v2.MENTION_OBSERVATION (MNTOB_ID_MNTOB int IDENTITY(1,1) NOT NULL PRIMARY KEY, MNTOB_ID_DSRCS int NULL, MNTOB_CODE_MENTION varchar(5) NULL, MNTOB_DIFFUSABLE bit NULL);
IF COL_LENGTH('v2.MENTION_OBSERVATION', 'MNTOB_ID_DSRCS') IS NULL ALTER TABLE v2.MENTION_OBSERVATION ADD MNTOB_ID_DSRCS int NULL;
IF COL_LENGTH('v2.MENTION_OBSERVATION', 'MNTOB_CODE_MENTION') IS NULL ALTER TABLE v2.MENTION_OBSERVATION ADD MNTOB_CODE_MENTION varchar(5) NULL;
IF COL_LENGTH('v2.MENTION_OBSERVATION', 'MNTOB_DIFFUSABLE') IS NULL ALTER TABLE v2.MENTION_OBSERVATION ADD MNTOB_DIFFUSABLE bit NULL;
EXEC('INSERT INTO v2.MENTION_OBSERVATION (MNTOB_ID_DSRCS, MNTOB_CODE_MENTION, MNTOB_DIFFUSABLE) VALUES (1313305, ''PCVEC'', 1), (1313306, ''PCVEC'', 1);');

-- LOT 38 (09/12/2026) : plusieurs créanciers et débiteurs, actes multiples, parts nanties, formalité RSM. Les valeurs « de RIG_DEV » sont LUES le 09/12/2026 dans
-- la copie de dev de RIG_DEV (base rigv3_rep_RIGDEV_v3_20261204_110028, 127.0.0.1,14330), pas dans RIG_DEV ; les autres sont des valeurs de BANC.
-- Les tables, aux colonnes des classes générées de RIG v2 (RigBaseGreffe\GREFFE\PARTS_NANTIES.cs, EMETTRICE.cs, DEMAT_RSM, DEMAT_CREFO_PJ ; types lus dans la copie).
IF OBJECT_ID(N'v2.PARTS_NANTIES') IS NULL
    CREATE TABLE v2.PARTS_NANTIES (PRTNA_ID_PRTNA int IDENTITY(1313601, 1) NOT NULL PRIMARY KEY, PRTNA_ID_BNCNC int NULL, PRTNA_ID_ADRBS int NULL,
        PRTNA_ID_SSADR_X int NULL, PRTNA_SIREN varchar(9) NULL, PRTNA_CODE_GREFFE varchar(4) NULL, PRTNA_DENOMINATION varchar(256) NULL,
        PRTNA_FORME_JURIDIQUE_UTI varchar(10) NULL, PRTNA_NOMBRE varchar(64) NULL, PRTNA_VALEUR_NOMINALE money NULL, PRTNA_MONNAIE varchar(3) NULL,
        PRTNA_NUM_PARTS varchar(64) NULL, PRTNA_CREANCIER_AGREE bit NOT NULL);
IF OBJECT_ID(N'v2.EMETTRICE') IS NULL
    CREATE TABLE v2.EMETTRICE (EMTTC_ID_EMTTR int IDENTITY(1313621, 1) NOT NULL PRIMARY KEY, EMTTC_ID_DSRCS int NULL, EMTTC_SIREN varchar(9) NOT NULL,
        EMTTC_TEXTE_EMETTRICE varchar(255) NULL);
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_ID_EMTTR') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_ID_EMTTR int NULL;
IF COL_LENGTH('v2.BIEN_CONCERNE', 'BNCNC_TYPE_CATEGORIE_BIEN') IS NULL ALTER TABLE v2.BIEN_CONCERNE ADD BNCNC_TYPE_CATEGORIE_BIEN varchar(5) NULL;
IF COL_LENGTH('v2.ACTE_ENDETTEMENT', 'ACEND_ID_DMCOPJ') IS NULL ALTER TABLE v2.ACTE_ENDETTEMENT ADD ACEND_ID_DMCOPJ int NULL;
IF OBJECT_ID(N'v2.DEMAT_RSM') IS NULL
    CREATE TABLE v2.DEMAT_RSM (DMTRSM_ID_DMTRSM int NOT NULL PRIMARY KEY, DMTRSM_ID_DMND int NULL, DMTRSM_UUID_FORMALITE varchar(36) NULL,
        DMTRSM_NUM_INFOGREFFE varchar(32) NULL, DMTRSM_CODE_GREFFE varchar(8) NULL, DMTRSM_TYPE_FORMALITE varchar(32) NULL, DMTRSM_CATEGORIE_SURETE varchar(2) NULL,
        DMTRSM_DATE_CREATION datetime NOT NULL, DMTRSM_ARCHIVAGE_ETAT varchar(2) NULL, DMTRSM_JSON_FORMALITE varchar(max) NULL, DMTRSM_DATE_ARCHIVAGE datetime NULL,
        DMTRSM_DATE_DEPOT datetime NULL);
IF OBJECT_ID(N'v2.DEMAT_CREFO_PJ') IS NULL
    CREATE TABLE v2.DEMAT_CREFO_PJ (DMCOPJ_ID_DMCOPJ int NOT NULL PRIMARY KEY, DMCOPJ_ID_DMTLCF int NULL, DMCOPJ_ID_DMTDAS int NULL, DMCOPJ_DATE_CREATION datetime NOT NULL,
        DMCOPJ_TYPE_PJ_CREFO varchar(50) NOT NULL, DMCOPJ_INDICE smallint NOT NULL, DMCOPJ_NUM_ORDRE smallint NOT NULL, DMCOPJ_NOM_FICHIER varchar(128) NOT NULL,
        DMCOPJ_DATE_PIECE date NULL, DMCOPJ_SUPPRIME bit NOT NULL, DMCOPJ_ID_DMTRSM int NULL);
IF COL_LENGTH('v2.DEMAT_CREFO_PJ', 'DMCOPJ_ID_DMTRSM') IS NULL ALTER TABLE v2.DEMAT_CREFO_PJ ADD DMCOPJ_ID_DMTRSM int NULL;
IF OBJECT_ID(N'v2.TYPE_PJ_CREFO') IS NULL
    CREATE TABLE v2.TYPE_PJ_CREFO (R_TYPEPJCREF_VALEUR varchar(50) NOT NULL PRIMARY KEY, R_TYPEPJCREF_LIBELLE_ECRAN varchar(100) NULL, R_TYPEPJCREF_CATEG_PJ varchar(20) NULL);
IF COL_LENGTH('v2.CODE_ACTE_END', 'R_CODEACTEEN_TYPEPJCREF_VALEUR') IS NULL ALTER TABLE v2.CODE_ACTE_END ADD R_CODEACTEEN_TYPEPJCREF_VALEUR varchar(max) NULL;
IF COL_LENGTH('v2.TYPE_INSCRIPTION', 'R_TYPEINSCRI_NATIONAL') IS NULL ALTER TABLE v2.TYPE_INSCRIPTION ADD R_TYPEINSCRI_NATIONAL varchar(2) NULL;
-- Le gage (G, « Gage sans dépossession », série EGD, 5 ans, sans article dans ses colonnes) et le nantissement de parts (NP, série ENPS), et les codes nationaux
-- des types (R_TYPEINSCRI_NATIONAL : L = CL, G = GD, NP = NP, T = TR), de RIG_DEV. Les paramètres : G admet PLUSIEURS actes, obligatoires (EtatActeEnd 3), le
-- bien est exigé par défaut (EtatBienCon 1) -- de RIG_DEV ; la série de NP (ENPS, de sa colonne R_TYPEINSCRI_FILE_NUMERO) est posée en paramètre : valeur de banc.
EXEC('INSERT INTO v2.TYPE_INSCRIPTION (R_TYPEINSCRI_VALEUR, R_TYPEINSCRI_LIBELLE_ECRAN, R_TYPEINSCRI_FILE_NUMERO, R_TYPEINSCRI_VALIDITE_ANNEES, R_TYPEINSCRI_RENOUVELABLE,
    R_TYPEINSCRI_MONTANT_OBLIGATOIRE) SELECT v.a, v.b, v.c, 5, 1, 0 FROM (VALUES (''G'', ''Gage sans dépossession'', ''EGD''),
    (''NP'', ''Nantissements de parts de sociétés'', ''ENPS'')) AS v (a, b, c) WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_INSCRIPTION AS t WHERE t.R_TYPEINSCRI_VALEUR = v.a);
UPDATE v2.TYPE_INSCRIPTION SET R_TYPEINSCRI_NATIONAL = CASE R_TYPEINSCRI_VALEUR WHEN ''L'' THEN ''CL'' WHEN ''G'' THEN ''GD'' WHEN ''NP'' THEN ''NP'' WHEN ''T'' THEN ''TR'' END
    WHERE R_TYPEINSCRI_VALEUR IN (''L'', ''G'', ''NP'', ''T'');');
-- Le code que la commande web envoie (typePrivilege) pour chacun des types de ce jeu : R_TYPEINSCRI_PARIS, aux valeurs de RIG_DEV (lues le 17/12/2026).
-- Cause mesuree (conv-2688) : sans lui, la sonde des commandes web du parcours complet, qui ne cree un type que s'il manque, trouvait « N » deja la mais
-- sans code : son « 01 » restait sans case.
EXEC('UPDATE v2.TYPE_INSCRIPTION SET R_TYPEINSCRI_PARIS = v.p
      FROM (VALUES (''N'', ''01''), (''T'', ''04''), (''E'', ''06''), (''W'', ''08''), (''L'', ''17''), (''H'', ''24''), (''G'', ''27''), (''NP'', ''38'')) AS v (t, p)
      WHERE R_TYPEINSCRI_VALEUR = v.t AND R_TYPEINSCRI_PARIS IS NULL;');
INSERT INTO v2.INSCRIPTION_PARAMETRE (INEDTP_ID_INEDTP, INEDTP_TYPE_INSCRIPTION, INEDTP_PARAM_NOM, INEDTP_PARAM_VALEUR, INEDTP_PARAM_DATE_ACTIVATION) VALUES
    (1313970, 'G', 'TypeNumeroMetier', 'EGD', '18000101'), (1313971, 'G', 'EtatActeEnd', '3', '18000101'), (1313972, NULL, 'EtatBienCon', '1', '18000101'),
    (1313973, 'NP', 'TypeNumeroMetier', 'ENPS', '18000101');
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'EGD' AND Annee = 2025)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('EGD', 2025, 'ALC', 4, 'G', 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'ENPS' AND Annee = 2025)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('ENPS', 2025, 'ALC', 4, 'NP', 5, 1);
-- Les actes du gage et du NP (valeurs de banc, sur les codes NOT et SSP du banc) ; la nature SSP projette les pièces « ABR-ASSP » et « RSM-CESSION_SSP »
-- (R_CODEACTEEN_TYPEPJCREF_VALEUR de SSP, de RIG_DEV).
EXEC('INSERT INTO v2.COMPATIBILITE_TYPEINS_ACTEEND (CPBTA_TYPE_INSCRIPTION, CPBTA_CODE_ACTE_ENDETTEMENT, CPBTA_COMPATIBLE_INS, CPBTA_COMPATIBLE_RAD, CPBTA_COMPATIBLE_AUTEUR)
    SELECT v.TypeIns, v.Code, 1, 0, v.Auteur FROM (VALUES (''G'', ''NOT'', 1), (''G'', ''SSP'', 0), (''NP'', ''SSP'', 0)) AS v (TypeIns, Code, Auteur)
    WHERE NOT EXISTS (SELECT 1 FROM v2.COMPATIBILITE_TYPEINS_ACTEEND AS p WHERE p.CPBTA_TYPE_INSCRIPTION = v.TypeIns AND p.CPBTA_CODE_ACTE_ENDETTEMENT = v.Code);
UPDATE v2.CODE_ACTE_END SET R_CODEACTEEN_TYPEPJCREF_VALEUR = '';ABR-ASSP;RSM-CESSION_SSP;'' WHERE R_CODEACTEEN_VALEUR = ''SSP'';
INSERT INTO v2.TYPE_PJ_CREFO (R_TYPEPJCREF_VALEUR, R_TYPEPJCREF_LIBELLE_ECRAN, R_TYPEPJCREF_CATEG_PJ) SELECT v.a, v.b, v.c FROM (VALUES
    (''RSM-CESSION_SSP'', ''Acte de cession sous seing privé'', ''2-ACTE''), (''ABR-ASSP'', ''Acte sous seing privé'', ''2-ACTE''),
    (''RSM-BORDEREAU'', ''Bordereau de la formalité (banc)'', ''3-JUSTIF'')) AS v (a, b, c)
    WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_PJ_CREFO AS t WHERE t.R_TYPEPJCREF_VALEUR = v.a);');
-- La société dont les parts sont nanties : PARTS DU BANC, forme RL_EL (abrégé d''édition « SELARL », comme RIG_DEV ; RL et SARL sont semées sans garde par
-- Retires/PROC_MODIF_REPER.sql, joué après), dossier 2016B13310, SIREN 513133100, son adresse
-- à Grenoble (code INSEE 38185) dont la commune est du greffe 3801 (valeurs de banc).
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NomVoie, CodePostal, Localite, Pays, CodeInsee) VALUES (1313510, '10 place des Parts', '38000', 'GRENOBLE', 'FRA', '38185');
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('PM')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
INSERT INTO ref.FormeJuridique (Code) SELECT v.c FROM (VALUES ('RL_EL')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1313310, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, FormeJuridique, IdAdresse)
    VALUES (1313310, 1313310, '513133100', 'PM', 'PARTS DU BANC', 'RL_EL', 1313510);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, ProvisoirementSans, CompteurMaj,
    DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne, SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
    VALUES (1313310, 1313310, 'B1', '2016B13310', '513133100', '20160101', 'C', 0, 0, '20160101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
EXEC('IF NOT EXISTS (SELECT 1 FROM ref.Commune WHERE IdV2 = 1313920)
    INSERT INTO ref.Commune (IdV2, Nom, CodePostal, CodeInsee, CodeGreffe, EstPerime)
    VALUES (1313920, ''GRENOBLE'', ''38000'', ''38185'', ''3801'', 0);
IF NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = ''RL_EL'') INSERT INTO ref.FormeJuridique (Code) VALUES (''RL_EL'');
UPDATE ref.FormeJuridique SET LibelleAbrege = ''SELARL'' WHERE Code = ''RL_EL'';');
-- La FORMALITÉ RSM reçue d''Infogreffe (comme D2632300111 de RIG_DEV : une demande CINS posée par le flux, sa DEMAT_RSM FORMALITE_INS_RSM) : la demande 1313204
-- (D2601313204) À SAISIR, sa démat 1313930 (catégorie de sûreté CL, une location ; non archivée ; le déclarant au compte L3CPT dans son JSON), ses pièces : un
-- acte de cession sous seing privé du 20/05/2025 (projeté en acte SSP), le bordereau (un justificatif, pas un acte) et une pièce d''acte SUPPRIMÉE (écartée).
EXEC('INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_ID_INSCR, DMND_NOM, DMND_DATE_CREATION,
    DMND_DATE_VALIDATION, DMND_ID_DMND_MERE) VALUES
    (1313204, ''D2601313204'', ''A'', ''CINS'', 0, NULL, ''Formalité RSM de LOCATAIRE DU BANC'', ''20261201'', NULL, NULL);');
EXEC('INSERT INTO v2.DEMAT_RSM (DMTRSM_ID_DMTRSM, DMTRSM_ID_DMND, DMTRSM_UUID_FORMALITE, DMTRSM_CODE_GREFFE, DMTRSM_TYPE_FORMALITE, DMTRSM_CATEGORIE_SURETE,
    DMTRSM_DATE_CREATION, DMTRSM_ARCHIVAGE_ETAT, DMTRSM_JSON_FORMALITE) VALUES (1313930, 1313204, ''00000000-0000-0000-0000-000001313930'', ''3801'',
    ''FORMALITE_INS_RSM'', ''CL'', ''20261201'', NULL, ''{"id":"banc-1313930","body":{"uuid_formalite":"00000000-0000-0000-0000-000001313930","client":{"nom":"CABINET DU BANC LOT3","numero_compte_greffe":"L3CPT"}}}'');
INSERT INTO v2.DEMAT_CREFO_PJ (DMCOPJ_ID_DMCOPJ, DMCOPJ_DATE_CREATION, DMCOPJ_TYPE_PJ_CREFO, DMCOPJ_INDICE, DMCOPJ_NUM_ORDRE, DMCOPJ_NOM_FICHIER, DMCOPJ_DATE_PIECE,
    DMCOPJ_SUPPRIME, DMCOPJ_ID_DMTRSM) VALUES
    (1313931, ''20261201'', ''RSM-CESSION_SSP'', 1, 1, ''cession.pdf'', ''20250520'', 0, 1313930),
    (1313932, ''20261201'', ''RSM-BORDEREAU'', 1, 2, ''bordereau.pdf'', NULL, 0, 1313930),
    (1313933, ''20261201'', ''ABR-ASSP'', 1, 3, ''acte-retire.pdf'', ''20250521'', 1, 1313930);');

-- ============================================================ LOT 52 (plan-0b5d53ce, 12/12/2026) : REPRISE OPUS DES LOTS 13 ET 28
-- L'ARTICLE DU TYPE se calcule dans commun.RIG_PARAMETRE (Inscription.GetCodeArticle, Inscription.cs:1220-1252 ; ArticlesInscriptionV2, lot 39), plus dans les
-- colonnes R_TYPEINSCRI_ARTICLE_INS_* de TYPE_INSCRIPTION. Ses lignes ici sont des VALEURS DE BANC à la forme de RIG v2 (Inscription.parametre.cs:597-612, :1503-1522),
-- qui reprennent les articles que TYPE_INSCRIPTION du banc portait : L, 16-PNLM sans palier ; N, 16-PNFC1, 16-PNFC1, 16-PNFC2, 16-PNFC3 aux paliers 1 à 4 ; T,
-- 16-PNPT sans palier. Aucune ligne REN pour T (le refus 14 bis), ni pour G, NP et W (leurs blocs saisissent l'article). Les bornes 7 800 / 20 800 / 41 600, si
-- PROC_MMA.sql ne les a pas posées.
-- LA VILLE DU RCS est un greffe de CODE_GREFFE utilisable en saisie (ULT_COMBO_CODE_GREFFE.cs:9-10) : 7501 et 3801, posés par PROC_MMA.sql (CODE_GREFFE est
-- créée par d'autres jeux, joués après celui-ci).
-- L'ACTEUR AVISÉ : EtatActIns du warrant W à 2 (visible, non obligatoire), VALEUR DE BANC ; sa table ACTEUR_INSCRIPTION aux colonnes de la copie de RIG_DEV.
-- LA RÉPONSE RSM : DEMAT_MAJFO et DEMAT_RSM_LOG aux colonnes de la copie de RIG_DEV (identités comprises) ; son motif RSMPIECE est posé par PROC_MMA.sql, joué
-- après PROC_DCA.sql qui crée CODE_MOTIF.
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM commun.RIG_PARAMETRE WHERE PARAM_TYPE = ''INSCRIPTION_BORNE_PALIER'')
    INSERT INTO commun.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_STRING, PARAM_VALEUR_INT, PARAM_VALEUR_TEXT, PARAM_TYPE) VALUES
        (''BORNE_PALIER_1'', NULL, NULL, 7800, NULL, ''INSCRIPTION_BORNE_PALIER''), (''BORNE_PALIER_2'', NULL, NULL, 20800, NULL, ''INSCRIPTION_BORNE_PALIER''),
        (''BORNE_PALIER_3'', NULL, NULL, 41600, NULL, ''INSCRIPTION_BORNE_PALIER'');
INSERT INTO commun.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_STRING, PARAM_VALEUR_INT, PARAM_VALEUR_TEXT, PARAM_TYPE) VALUES
    (''INSCRIPTION_CODE_ARTICLE'', NULL, ''16-PNLM'', 0, ''TypeInscr=L;TypeForma=C'', ''INSCRIPTION_CODE_ARTICLE''),
    (''INSCRIPTION_CODE_ARTICLE'', NULL, ''16-PNFC1'', 1, ''TypeInscr=N;TypeForma=C'', ''INSCRIPTION_CODE_ARTICLE''),
    (''INSCRIPTION_CODE_ARTICLE'', NULL, ''16-PNFC1'', 2, ''TypeInscr=N;TypeForma=C'', ''INSCRIPTION_CODE_ARTICLE''),
    (''INSCRIPTION_CODE_ARTICLE'', NULL, ''16-PNFC2'', 3, ''TypeInscr=N;TypeForma=C'', ''INSCRIPTION_CODE_ARTICLE''),
    (''INSCRIPTION_CODE_ARTICLE'', NULL, ''16-PNFC3'', 4, ''TypeInscr=N;TypeForma=C'', ''INSCRIPTION_CODE_ARTICLE''),
    (''INSCRIPTION_CODE_ARTICLE'', NULL, ''16-PNPT'', 0, ''TypeInscr=T;TypeForma=C'', ''INSCRIPTION_CODE_ARTICLE'');
IF OBJECT_ID(N''v2.ACTEUR_INSCRIPTION'') IS NULL
    CREATE TABLE v2.ACTEUR_INSCRIPTION (ACTINS_ID_ACTINS int NOT NULL PRIMARY KEY, ACTINS_CIVILITE varchar(7) NULL, ACTINS_PATRONYME varchar(70) NULL,
        ACTINS_NOM_USAGE varchar(70) NULL, ACTINS_PRENOMS varchar(64) NULL, ACTINS_DESIGNATION varchar(128) NULL, ACTINS_DENOMINATION varchar(max) NULL,
        ACTINS_FORME_JURIDIQUE_UTI varchar(10) NULL, ACTINS_NUM_SIREN varchar(10) NULL, ACTINS_DATE_DEPOT datetime NULL, ACTINS_NUM_DEPOT varchar(32) NULL,
        ACTINS_TYPE_ACTEUR varchar(64) NULL, ACTINS_ID_ADRBS int NULL, ACTINS_ID_INSCR int NOT NULL, ACTINS_RCS_VILLE varchar(4) NULL);
IF OBJECT_ID(N''v2.DEMAT_MAJFO'') IS NULL
    CREATE TABLE v2.DEMAT_MAJFO (MAJFO_ID_MAJFO int IDENTITY(1, 1) NOT NULL PRIMARY KEY, MAJFO_ID_DMTLCF int NULL, MAJFO_SENS varchar(1) NOT NULL,
        MAJFO_DATE_CREATION datetime NOT NULL, MAJFO_NUM_ORDRE smallint NOT NULL, MAJFO_ID_DMND int NULL, MAJFO_ID_INSRC int NULL, MAJFO_ID_EVATDT int NULL,
        MAJFO_CLOTUREE bit NOT NULL, MAJFO_ID_FLUSOR int NULL, MAJFO_ID_FLUENT int NULL, MAJFO_EMETTEUR varchar(20) NULL, MAJFO_INDICE_TRANS varchar(9) NULL,
        MAJFO_ID_DMND_PJ int NULL, MAJFO_XML_TECHNIQUE varchar(max) NULL, MAJFO_XML_FONCTIONNEL varchar(max) NULL, MAJFO_XML_COMPLEMENT varchar(max) NULL,
        MAJFO_XML_PAIEMENT varchar(max) NULL, MAJFO_ID_DMTDAS int NULL, MAJFO_ID_DPTRC int NULL, MAJFO_JSON_FONCTIONNEL varchar(max) NULL, MAJFO_ID_DMTRSM int NULL);
IF COL_LENGTH(''v2.DEMAT_MAJFO'', ''MAJFO_ID_DMTRSM'') IS NULL ALTER TABLE v2.DEMAT_MAJFO ADD MAJFO_ID_DMTRSM int NULL;
IF OBJECT_ID(N''v2.DEMAT_RSM_LOG'') IS NULL
    CREATE TABLE v2.DEMAT_RSM_LOG (DMTLOG_ID_DMTLOG int IDENTITY(1, 1) NOT NULL PRIMARY KEY, DMTLOG_UUID_FORMALITE varchar(36) NOT NULL, DMTLOG_ID_DMTRSM int NULL,
        DMTLOG_ID_MAJFO int NULL, DMTLOG_ID_FLUENT int NULL, DMTLOG_ID_FLUSOR int NULL, DMTLOG_TYPE_MOUVEMENT varchar(40) NOT NULL, DMTLOG_SENS varchar(1) NOT NULL,
        DMTLOG_GRAVITE int NOT NULL, DMTLOG_VISIBLE_GREFFE bit NOT NULL, DMTLOG_LIBELLE varchar(1000) NOT NULL, DMTLOG_ETAT_TRAITEMENT varchar(30) NOT NULL,
        DMTLOG_CODE_EVENEMENT varchar(40) NULL, DMTLOG_AUTEUR_EVENEMENT varchar(64) NULL, DMTLOG_DATE_EVENEMENT datetime NOT NULL, DMTLOG_DATE_CREATION datetime NOT NULL,
        DMTLOG_ETAT_DEMANDE varchar(1) NULL, DMTLOG_ID_UTLST int NULL);';
EXEC sp_executesql N'
INSERT INTO v2.INSCRIPTION_PARAMETRE (INEDTP_ID_INEDTP, INEDTP_TYPE_INSCRIPTION, INEDTP_PARAM_NOM, INEDTP_PARAM_VALEUR, INEDTP_PARAM_DATE_ACTIVATION) VALUES
    (1315201, ''W'', ''EtatActIns'', ''2'', ''18000101'');';
