-- Jeu de LecteurInscriptionsEndettement et EcrivainInscriptionsEndettement (« Inscriptions d'endettement », PROC_CINS), lot 13 du plan-0b5d53ce
-- (03/12/2026). Identifiants 1 313 xxx. Tables aux colonnes de RIG_DEV (SQL-DEV\DEV, lues le 03/12/2026), creees si absentes, completees
-- sinon ; lignes par sp_executesql. L'inscription et sa creance sont les fiches reprises rec.Inscription et rec.Creance (migrations,
-- Serveur/Recopie/FichesV3.cs:175, :196). DEBITEUR_END, BIEN_CONCERNE et FORMALITE_ENDETTEMENT sont aussi creees par PROC_MMA.sql et
-- PROC_VDOSSIER.sql, joues APRES ce jeu (ordre des noms) et qui ne les completent pas toutes : ce jeu les cree avec LEURS colonnes (le piege
-- de DEBITEUR_END, PROC_MMA.sql:60-62), puis ajoute les siennes. Les inscriptions des gestes sont datees de 2025 : leurs series (ELM, EAR
-- 2025) ne decalent pas le registre « 26e0000001 » que PROC_MMA.gestes attend pour 2026.
-- fix-ok: lot 28 -- cause mesuree (grep du 04/12/2026) : aucun CREATE TABLE de COMMANDE_ETAT_ENDETTEMENT ni de PSEUDO_VARIABLE dans tests/EcransGeneresBaseCheck
-- (seul tests/CommandesWebCheck/BaseAutomate.cs:173-177 les crée) ; aucun INS_MAX_FEUILLES_ENVELOPPE_* dans ce jeu, que FacturationV2.ReglageAsync lit
-- (soc.Reglage, FacturationV2.cs:749-753) : la commande CINS et le poids des S/T n'avaient donc pas de table ni de réglage au banc.
-- La commande d'etat d'endettement (COMMANDE_ETAT_ENDETTEMENT) et la pseudo-variable DATE_CERTIFICAT (PSEUDO_VARIABLE) de PROC_CINS.cs:286-310 : creees
-- comme CommandesWebCheck (BaseAutomate.cs:173-177) quand elles manquent, completees de leurs colonnes CINS (CMDEND_ID_INEDT, CMDEND_NUMERO_FACTURE,
-- CMDEND_ID_ADRBS_DBEND, aux noms de CommandeEtatEndettement.cs:175-184).
IF OBJECT_ID(N'v2.COMMANDE_ETAT_ENDETTEMENT') IS NULL
    CREATE TABLE v2.COMMANDE_ETAT_ENDETTEMENT (CMDEND_ID_CMDEND int IDENTITY(3190601, 1) NOT NULL PRIMARY KEY, CMDEND_ID_ENTRP int NULL,
        CMDEND_ID_DMND int NOT NULL, CMDEND_TYPE_INS_CMND varchar(max) NOT NULL, CMDEND_KBIS bit NOT NULL, CMDEND_ETAT_TRAITEMENT varchar(2) NOT NULL,
        CMDEND_ORIGINE varchar(50) NULL, CMDEND_ID_DBEND int NULL, CMDEND_ID_ADRBS_CONCERNANT int NULL, CMDEND_CERTIF_NON_FAILLITE bit NOT NULL);
IF COL_LENGTH('v2.COMMANDE_ETAT_ENDETTEMENT', 'CMDEND_ID_INEDT') IS NULL ALTER TABLE v2.COMMANDE_ETAT_ENDETTEMENT ADD CMDEND_ID_INEDT int NULL;
IF COL_LENGTH('v2.COMMANDE_ETAT_ENDETTEMENT', 'CMDEND_NUMERO_FACTURE') IS NULL ALTER TABLE v2.COMMANDE_ETAT_ENDETTEMENT ADD CMDEND_NUMERO_FACTURE varchar(32) NULL;
IF COL_LENGTH('v2.COMMANDE_ETAT_ENDETTEMENT', 'CMDEND_ID_ADRBS_DBEND') IS NULL ALTER TABLE v2.COMMANDE_ETAT_ENDETTEMENT ADD CMDEND_ID_ADRBS_DBEND int NULL;
IF OBJECT_ID(N'v2.PSEUDO_VARIABLE') IS NULL
    CREATE TABLE v2.PSEUDO_VARIABLE (PSDVR_CPT int IDENTITY(3190701, 1) NOT NULL PRIMARY KEY, PSDVR_ID_DEMANDE int NOT NULL,
        PSDVR_NOM_VARIABLE varchar(50) NOT NULL, PSDVR_VALEUR_VARIABLE varchar(max) NULL);

-- La table WARRANT (le warrant d'une inscription, Inscription.cs:1876-1881) : absente du banc. Colonnes de la classe generee de la base du greffe
-- (Outils\DLL\RigBaseGreffe\GREFFE\WARRANT.cs) ; le DDL du depot (BaseDeDonnées\RigDatabase\dbo\Tables\WARRANT.sql) n'en a que onze. Les trois
-- colonnes d'attribution (WARRAN_NUM_ORDRE_ATTRIB, WARRAN_ACCEPTATION_GARDE, WARRAN_INTERDICTION_ALIENER, booleens, OPE_WARRANT.cs:104-135) : NOT NULL
-- DEFAUT 0 ICI, a confirmer sur RIG_DEV (nullabilite et defaut ne sont pas dans la classe generee).
IF OBJECT_ID(N'v2.WARRANT') IS NULL
    CREATE TABLE v2.WARRANT (WARRAN_ID_WARRAN int IDENTITY(1, 1) NOT NULL PRIMARY KEY, WARRAN_IS_AVIS bit NOT NULL DEFAULT 0,
        WARRAN_DISPENSE_A_ESCOMPTE bit NOT NULL DEFAULT 0, WARRAN_QUALITE_DEBITEUR varchar(24) NULL, WARRAN_DATE_ENVOI_LRAR datetime NULL,
        WARRAN_DATE_OPPOSITION datetime NULL, WARRAN_ID_INSCR int NOT NULL, WARRAN_IS_TRANSFERT bit NULL, WARRAN_NUM_INITIAL varchar(32) NULL,
        WARRAN_DATE_INITIAL datetime NULL, WARRAN_LIEU_INITIAL varchar(128) NULL, WARRAN_NUM_ORDRE_ATTRIB bit NOT NULL DEFAULT 0,
        WARRAN_ACCEPTATION_GARDE bit NOT NULL DEFAULT 0, WARRAN_INTERDICTION_ALIENER bit NOT NULL DEFAULT 0);

IF OBJECT_ID(N'v2.DEBITEUR_END') IS NULL
    CREATE TABLE v2.DEBITEUR_END (DBEND_ID_DBEND int NOT NULL PRIMARY KEY, DBEND_ID_RPRTR int NULL, DBEND_ID_INSCR int NULL);
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_NUM_ORDRE') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_NUM_ORDRE smallint NOT NULL DEFAULT 1;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_DESIGNATION') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_DESIGNATION varchar(128) NULL;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_DENOMINATION') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_DENOMINATION varchar(max) NULL;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_NUM_SIREN') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_NUM_SIREN varchar(10) NULL;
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
-- fix-ok: extension du jeu (lot 28, 05/12/2026) -- cause nommee au banc : la table ZONE_NOTE (commentaire de l'inscription, OPEGS_COMMENTAIRE) n'existait
-- dans aucun jeu : le socle refusait le geste (« la colonne v2.ZONE_NOTE.ZNNT_ID_ZNNT n'existe pas »). Colonnes : ZONE_NOTE.cs (ZNNT_TEXTE varchar(max), ZNNT_PUBLIABLE bit).
IF OBJECT_ID(N'v2.ZONE_NOTE') IS NULL
    CREATE TABLE v2.ZONE_NOTE (ZNNT_ID_ZNNT int IDENTITY(1, 1) NOT NULL PRIMARY KEY, ZNNT_ID_INSCR int NULL, ZNNT_DATE datetime NULL,
        ZNNT_TEXTE varchar(max) NULL, ZNNT_PUBLIABLE bit NOT NULL DEFAULT 0);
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
-- fix-ok: extension (lot 28, 05/12/2026) -- cause mesurée au banc : la mention saisie valide son type contre v2.TYPE_MMA (OPE_MENTION_MARGINALE.cs:118) ; ce
-- jeu ne créait pas la table (seul PROC_MMA.sql la crée, joué après). Création idempotente, colonnes et deux types de RIG_DEV comme PROC_MMA.sql.
IF OBJECT_ID(N'v2.TYPE_MMA') IS NULL
    CREATE TABLE v2.TYPE_MMA (R_TYPEMMA_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEMMA_LIBELLE_ECRAN varchar(35) NOT NULL,
        R_TYPEMMA_ISO varchar(20) NOT NULL, R_TYPEMMA_SYNONYME varchar(16) NOT NULL);
EXEC sp_executesql N'
INSERT INTO v2.TYPE_MMA (R_TYPEMMA_VALEUR, R_TYPEMMA_LIBELLE_ECRAN, R_TYPEMMA_ISO, R_TYPEMMA_SYNONYME)
SELECT v.Valeur, v.Libelle, v.Valeur, v.Valeur FROM (VALUES (''ADR'', ''Changement d''''adresse''), (''CONS'', ''Mention de contestation (simple)''))
    AS v (Valeur, Libelle)
WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_MMA AS t WHERE t.R_TYPEMMA_VALEUR = v.Valeur);';
IF OBJECT_ID(N'v2.RADIATION_TOTALE') IS NULL
    CREATE TABLE v2.RADIATION_TOTALE (RDTTL_ID_INSCR int NOT NULL, RDTTL_DATE_RADIATION datetime NOT NULL, RDTTL_TEXTE_RADIATION varchar(max) NULL,
        RDTTL_NUM_REGISTRE varchar(10) NULL, RDTTL_ID_RDTTL int IDENTITY(1313901, 1) NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.RADIATION_TOTALE', 'RDTTL_TEXTE_RADIATION') IS NULL ALTER TABLE v2.RADIATION_TOTALE ADD RDTTL_TEXTE_RADIATION varchar(max) NULL;
IF COL_LENGTH('v2.RADIATION_TOTALE', 'RDTTL_NUM_REGISTRE') IS NULL ALTER TABLE v2.RADIATION_TOTALE ADD RDTTL_NUM_REGISTRE varchar(10) NULL;

-- Le debiteur hors RCS (lot 28, 04/12/2026) : la table des non-inscrits (v2.NON_INSCRIT, comme PROC_NPC.sql), creee si absente ; son
-- entreprise et son numero sont inseres plus bas, dans le lot.
IF OBJECT_ID(N'v2.NON_INSCRIT') IS NULL
    CREATE TABLE v2.NON_INSCRIT (NINSC_ID_NINSC int NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.NON_INSCRIT', 'NINSC_NUM_NON_INSCRIT') IS NULL ALTER TABLE v2.NON_INSCRIT ADD NINSC_NUM_NON_INSCRIT varchar(11) NULL;
IF COL_LENGTH('v2.NON_INSCRIT', 'NINSC_ID_RPRTR') IS NULL ALTER TABLE v2.NON_INSCRIT ADD NINSC_ID_RPRTR int NULL;
EXEC sp_executesql N'
-- Les parametres d''edition des inscriptions, aux colonnes de RIG_DEV (PARAMETRE_EDITION lue le 03/12/2026) ; LRAR_RCS est de PROC_DCA.sql.
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_CODE_MAQUETTE, PRMED_TYPE_GENERATION, PRMED_CODE_PROCESSUS,
    PRMED_RECTO_VERSO, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_CODE_ENTITE_SOURCE) VALUES
    (''LETTRE_ENVOI_ENDETTE'', ''lettre d''''envoi des endettements'', ''lettre d''''envoi des endettements'', ''LETTRE_ENVOI_ENDETTE'', ''FUSION_RIG'', ''ALL_INSCRIPTIONS_LOT2'', 1, 0, ''INSCRIPTION''),
    (''LOT1_BORDACTE_1_IMP'', ''bordereau de numérisation des inscriptions pour impression en mode LOT2'', ''Bordereau de numérisation'', ''BORDACTE_1_IMP'', ''RIG_LOT_UN'', ''BORDACTE'', 0, 0, NULL),
    (''LOT2_RECEPISSE_INS'', ''Récépissé d''''inscription'', ''Récépissé d''''inscription'', ''LOT2_RECEPISSE_INS'', ''FUSION_RIG'', ''ALL_INSCRIPTIONS_LOT2'', 1, 0, ''INSCRIPTION''),
    (''LOT2_FACTURE'', ''Facture pour impression en mode LOT2'', ''Facture'', ''FACT_3_IMP'', ''RIG_LOT_UN'', ''FACT'', 0, 0, NULL),
    (''LOT2_RECLAM_INS'', ''Lettre de réclam - inscriptions'', ''Lettre de réclam - inscriptions'', ''LOT2_RECLAM_INS'', ''FUSION_RIG'', ''ALL_INSCRIPTIONS_LOT2'', 1, 1, ''INSCRIPTION''),
    (''LOT2_REFUS_INS'', ''Lettre de refus des inscriptions'', ''Lettre de refus des inscriptions'', ''LOT2_REFUS_INS'', ''FUSION_RIG'', ''ALL_INSCRIPTIONS_LOT2'', 1, 1, ''INSCRIPTION'');
-- Les reglages des inscriptions de RIG_DEV (PARAMETRAGE lu le 03/12/2026) : le bordereau de numerisation imprime, le nom de l''agent sur le
-- recommande (pas ses initiales).
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT r.c, r.l, r.v FROM (VALUES (''INS_IMPRIMER_BORDEREAU_NUM'', ''Edition des bordereaux de numérisation dans les inscriptions'', ''1''),
                                  (''INITIALES_LRAR_INSCRIPTIONS'', ''1 : seulement les initiales de l''''utilisateur dans le LRAR des inscriptions'', ''0''),
                                  -- Feuilles admises par enveloppe (CINS, PROC_CINS.cs:984-1005) : valeurs de BANC, non lues sur RIG_DEV. 2 feuilles
                                  -- dans une enveloppe DL -> 15 g -> 801 ; le bloc 802 du jeu Apres les abaisse a 1 (25 g -> 802).
                                  (''INS_MAX_FEUILLES_ENVELOPPE_DL'', ''Feuilles maximum dans une enveloppe DL (banc)'', ''2''),
                                  (''INS_MAX_FEUILLES_ENVELOPPE_C5'', ''Feuilles maximum dans une enveloppe C5 (banc)'', ''4'')) AS r (c, l, v)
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
    (''H'', ''Hypothèque fluviale'', ''EHF'', 10, 1, 1, NULL, ''16-PNHF1'', ''16-PNHF1'', ''16-PNHF2'', ''16-PNHF2'', NULL))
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
    (1313811, ''L'', ''IsObliCreEndMontant'', ''0'', ''18000101''), (1313812, NULL, ''IsObliCreancierAdresse'', ''1'', ''18000101'');

-- Le debiteur : PEAC LOCATAIRE, dossier 2013B13301 ; son entreprise, son adresse.
SET IDENTITY_INSERT rec.Adresse ON;
INSERT INTO rec.Adresse (Id, NomVoie, CodePostal, Localite, Pays, EtatInfo) VALUES (1313501, ''6 avenue du Banc'', ''38000'', ''GRENOBLE'', ''FRA'', ''1'');
SET IDENTITY_INSERT rec.Adresse OFF;
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, FormeJuridique, IdAdresse, EtatInfo, FicheSommaire)
    VALUES (1313301, ''513133010'', ''PM'', ''LOCATAIRE DU BANC'', ''SARL'', 1313501, ''C'', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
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
-- Le warrant (W) et le warrant agricole (WA) : absents du banc jusqu''ici. Valeurs du BANC, non lues sur RIG_DEV : a confirmer par le greffe
-- (TYPE_INSCRIPTION W et WA, INSCRIPTION_PARAMETRE EtatWarrant). EtatWarrant = 1 : la fiche montre la partie Warrant (OPEG_INSCRIPTION.cs:395-396).
-- Sans article au type : l''agent saisit l''article (« Articles »), comme pour un renouvellement (RIG_PARAMETRE, table commune, non reprise par la V3).
INSERT INTO v2.TYPE_INSCRIPTION (R_TYPEINSCRI_VALEUR, R_TYPEINSCRI_LIBELLE_ECRAN, R_TYPEINSCRI_FILE_NUMERO, R_TYPEINSCRI_VALIDITE_ANNEES,
    R_TYPEINSCRI_RENOUVELABLE, R_TYPEINSCRI_MONTANT_OBLIGATOIRE)
SELECT ''W'', ''Warrant'', ''EWA'', 5, 1, 0 WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_INSCRIPTION WHERE R_TYPEINSCRI_VALEUR = ''W'');
INSERT INTO v2.TYPE_INSCRIPTION (R_TYPEINSCRI_VALEUR, R_TYPEINSCRI_LIBELLE_ECRAN, R_TYPEINSCRI_FILE_NUMERO, R_TYPEINSCRI_VALIDITE_ANNEES,
    R_TYPEINSCRI_RENOUVELABLE, R_TYPEINSCRI_MONTANT_OBLIGATOIRE)
SELECT ''WA'', ''Warrant agricole'', ''EWAG'', 5, 1, 0 WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_INSCRIPTION WHERE R_TYPEINSCRI_VALEUR = ''WA'');
INSERT INTO v2.INSCRIPTION_PARAMETRE (INEDTP_ID_INEDTP, INEDTP_TYPE_INSCRIPTION, INEDTP_PARAM_NOM, INEDTP_PARAM_VALEUR, INEDTP_PARAM_DATE_ACTIVATION) VALUES
    (1313951, ''W'', ''EtatWarrant'', ''1'', ''18000101''), (1313952, ''WA'', ''EtatWarrant'', ''1'', ''18000101''),
    (1313953, ''W'', ''TypeNumeroMetier'', ''EWA'', ''18000101''), (1313954, ''WA'', ''TypeNumeroMetier'', ''EWAG'', ''18000101'');
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''EWA'' AND Annee = 2025)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''EWA'', 2025, ''ALC'', 4, ''W'', 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''EWAG'' AND Annee = 2025)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''EWAG'', 2025, ''ALC'', 4, ''W'', 6, 1);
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
    (1313163, 1313301, 1313104, 1, ''PM'', ''LOCATAIRE DU BANC'', ''513133010'');
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, FormeJuridique, IdAdresse, EtatInfo, FicheSommaire)
    VALUES (1313371, ''513133071'', ''PM'', ''NON-INSCRIT DU BANC'', ''SARL'', 1313501, ''C'', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
INSERT INTO v2.NON_INSCRIT (NINSC_ID_NINSC, NINSC_NUM_NON_INSCRIT, NINSC_ID_RPRTR) VALUES (1313371, ''NI13371'', 1313371);';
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
-- Le blocage du certificat de non-faillite (lot 28, 05/12/2026 ; CommandeEtatEndettement.BlocageCNF, :477-560 ; VerifSiPC, :567-612) lit la procédure collective, le code
-- de clôture, les mentions PC du dossier et les débiteurs autres. Ces tables sont créées si absentes, et leurs colonnes lues par le blocage ajoutées si un autre jeu
-- les a créées plus étroites (types de PROC_ORDOSIGN.sql, PROC_VJUD.sql pour les colonnes qu'ils ajoutent). Aucune ligne de procédure ni de mention n'est posée ici :
-- une ligne de test ferait entrer des lignes dans l'écran des procédures ou des mentions d'autres jeux, ce que le banc interdit.
IF OBJECT_ID(N'v2.PROCEDURE_COLLECTIVE') IS NULL
    CREATE TABLE v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL int NOT NULL PRIMARY KEY, PRCLL_ID_RPRTR int NULL, PRCLL_ID_DSRCS int NULL, PRCLL_ID_NINSC int NULL,
        PRCLL_NUM_PC varchar(11) NULL, PRCLL_NON_DIFFUSABLE bit NULL, PRCLL_ETAT_PC varchar(5) NULL, PRCLL_CODE_CLOTURE varchar(5) NULL,
        PRCLL_DATE_OUVERTURE datetime NULL, PRCLL_DATE_SAUVEGARDE datetime NULL);
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_RPRTR') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_RPRTR int NULL;
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_DSRCS') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_DSRCS int NULL;
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_NINSC') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_NINSC int NULL;
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_NUM_PC') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_NUM_PC varchar(11) NULL;
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_NON_DIFFUSABLE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_NON_DIFFUSABLE bit NULL;
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ETAT_PC') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ETAT_PC varchar(5) NULL;
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_CODE_CLOTURE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_CODE_CLOTURE varchar(5) NULL;
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_DATE_OUVERTURE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_DATE_OUVERTURE datetime NULL;
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_DATE_SAUVEGARDE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_DATE_SAUVEGARDE datetime NULL;
IF OBJECT_ID(N'v2.CODE_CLOTURE') IS NULL
    CREATE TABLE v2.CODE_CLOTURE (R_CODECLOTUR_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CODECLOTUR_ARRET_DIFF_INFO bit NULL);
IF COL_LENGTH('v2.CODE_CLOTURE', 'R_CODECLOTUR_ARRET_DIFF_INFO') IS NULL ALTER TABLE v2.CODE_CLOTURE ADD R_CODECLOTUR_ARRET_DIFF_INFO bit NULL;
IF OBJECT_ID(N'v2.CODE_MENTION') IS NULL
    CREATE TABLE v2.CODE_MENTION (R_CODEMENTIO_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CODEMENTIO_TYPE_MENTION varchar(1) NULL);
IF COL_LENGTH('v2.CODE_MENTION', 'R_CODEMENTIO_TYPE_MENTION') IS NULL ALTER TABLE v2.CODE_MENTION ADD R_CODEMENTIO_TYPE_MENTION varchar(1) NULL;
IF OBJECT_ID(N'v2.OBSERVATION_RCS') IS NULL
    CREATE TABLE v2.OBSERVATION_RCS (OBSRC_ID_OBSRC int NOT NULL PRIMARY KEY);
IF OBJECT_ID(N'v2.MENTION_OBSERVATION') IS NULL
    CREATE TABLE v2.MENTION_OBSERVATION (MNTOB_ID_MNTOB int NOT NULL PRIMARY KEY, MNTOB_ID_DSRCS int NULL, MNTOB_CODE_MENTION varchar(5) NULL,
        MNTOB_ID_OBSRC int NULL, MNTOB_DIFFUSABLE bit NULL, MNTOB_DATE_MENTION datetime NULL, MNTOB_ID_ACTRC int NULL, MNTOB_ID_MNOBS int NULL,
        MNTOB_NUM_MENTION varchar(12) NULL, MNTOB_NUM_ORDRE smallint NULL);
IF COL_LENGTH('v2.MENTION_OBSERVATION', 'MNTOB_ID_DSRCS') IS NULL ALTER TABLE v2.MENTION_OBSERVATION ADD MNTOB_ID_DSRCS int NULL;
IF COL_LENGTH('v2.MENTION_OBSERVATION', 'MNTOB_CODE_MENTION') IS NULL ALTER TABLE v2.MENTION_OBSERVATION ADD MNTOB_CODE_MENTION varchar(5) NULL;
IF COL_LENGTH('v2.MENTION_OBSERVATION', 'MNTOB_ID_OBSRC') IS NULL ALTER TABLE v2.MENTION_OBSERVATION ADD MNTOB_ID_OBSRC int NULL;
IF COL_LENGTH('v2.MENTION_OBSERVATION', 'MNTOB_DIFFUSABLE') IS NULL ALTER TABLE v2.MENTION_OBSERVATION ADD MNTOB_DIFFUSABLE bit NULL;
-- DEBITEUR_AUTRE : la définition de PROC_DEBITEURS_MULTIPLES (Retires), complète, pour que le premier jeu à la créer ne prive pas l'autre de ses colonnes.
IF OBJECT_ID(N'v2.DEBITEUR_AUTRE') IS NULL
    CREATE TABLE v2.DEBITEUR_AUTRE (DBTAT_ID_DBTAT int NOT NULL PRIMARY KEY, DBTAT_ID_PRCLL int NOT NULL, DBTAT_ID_NINSC int NULL,
        DBTAT_ID_DSRCS int NULL, DBTAT_ID_RPRTR int NOT NULL, DBTAT_NUM_ORDRE int NOT NULL, DBTAT_NOM_DEBITEUR varchar(250) NOT NULL,
        DBTAT_ID_ADRBS int NOT NULL, DBTAT_DATE_EXTENSION datetime NOT NULL, DBTAT_LIEN_PRINCIPALE varchar(3) NULL,
        DBTAT_INSCRIT_REGISTRE_METIER bit NOT NULL, DBTAT_NUM_RM varchar(10) NULL, DBTAT_DEPARTEMENT_RM varchar(3) NULL,
        DBTAT_RM_DEPENDANT varchar(10) NULL);
IF COL_LENGTH('v2.DEBITEUR_AUTRE', 'DBTAT_ID_DSRCS') IS NULL ALTER TABLE v2.DEBITEUR_AUTRE ADD DBTAT_ID_DSRCS int NULL;
IF COL_LENGTH('v2.DEBITEUR_AUTRE', 'DBTAT_ID_PRCLL') IS NULL ALTER TABLE v2.DEBITEUR_AUTRE ADD DBTAT_ID_PRCLL int NULL;
IF COL_LENGTH('v2.DEBITEUR_AUTRE', 'DBTAT_ID_RPRTR') IS NULL ALTER TABLE v2.DEBITEUR_AUTRE ADD DBTAT_ID_RPRTR int NULL;
IF COL_LENGTH('v2.DEBITEUR_AUTRE', 'DBTAT_ID_NINSC') IS NULL ALTER TABLE v2.DEBITEUR_AUTRE ADD DBTAT_ID_NINSC int NULL;
