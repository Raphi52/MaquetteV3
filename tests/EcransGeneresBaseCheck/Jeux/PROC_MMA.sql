-- Jeu de LecteurMentionsEnMarge (« Mentions en marge », PROC_MMA), lot 3 du plan « RIG v3 100 % fonctionnel » (plan-676a4b19).
-- Identifiants 1 317 xxx. Tables aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 26/11/2026), creees si
-- absentes, completees sinon ; lignes par sp_executesql (voir PROC_MJUD.sql). Les gestes : PROC_MMA.gestes (EcrivainMentionsEnMarge,
-- lot 6 du plan « RIG v3 complet », 28/11/2026 ; ses tables en fin de fichier, identifiants 3 600 xxx). L'inscription est la fiche reprise rec.Inscription
-- (migrations, Serveur/Recopie/FichesV3.cs:196) : la base V3 n'a pas de v2.INSCRIPTION. fix-ok: mesure le 26/11/2026 sur la
-- copie de dev (serveur 5231, journal) -- « Invalid object name 'v2.INSCRIPTION' » ; ce jeu creait la table que la V3 n'a pas.
IF OBJECT_ID(N'v2.MENTION_MARGINALE') IS NULL
    CREATE TABLE v2.MENTION_MARGINALE (MNMRG_ID_MNMRG int NOT NULL PRIMARY KEY, MNMRG_ID_INSCR int NULL, MNMRG_DATE datetime NULL,
        MNMRG_TEXTE_MENTION varchar(max) NULL);
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_INSCR') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_INSCR int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NOM') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NOM varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_EN_COURS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_EN_COURS bit NULL;
IF OBJECT_ID(N'v2.ETAT_DEMANDE') IS NULL
    CREATE TABLE v2.ETAT_DEMANDE (R_ETATDEMAND_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_ETATDEMAND_LIBELLE_ECRAN varchar(35) NOT NULL);

-- Les etats de demande lus, aux libelles de RIG_DEV (ETAT_DEMANDE lue le 26/11/2026), poses s'ils manquent.
EXEC sp_executesql N'
INSERT INTO v2.ETAT_DEMANDE (R_ETATDEMAND_VALEUR, R_ETATDEMAND_LIBELLE_ECRAN)
SELECT v.Valeur, v.Libelle FROM (VALUES (''A'', ''Arrivée''), (''Q'', ''Qualifiée''), (''V'', ''Validée''), (''N'', ''Réclamation''),
                                       (''O'', ''Refus''), (''W'', ''En attente''), (''T'', ''Terminée'')) AS v (Valeur, Libelle)
WHERE NOT EXISTS (SELECT 1 FROM v2.ETAT_DEMANDE AS e WHERE e.R_ETATDEMAND_VALEUR = v.Valeur);

-- Les creances (rec.Creance, CREANCE_END ; lot 12 du plan-0b5d53ce, 04/12/2026) : le montant qui fixe le palier de l''article d''une
-- mention (Inscription.cs:1209-1218), lu par la fiche et dit par la proposition d''articles -- 1317051 en euros (2026-13701), 1317053 en
-- dollars (2026-13703 : hors de la monnaie du greffe, premier palier) ; les autres inscriptions n''en ont pas.
SET IDENTITY_INSERT rec.Creance ON;
INSERT INTO rec.Creance (Id, LiquideEvaluee, Monnaie, MontantTotal, SaufMemoire, Article244, DispositionsParticulieres, AlienableChosesFongibles,
    AlienablePartsSociales, ActionResolutoire, PacteCommissoire, MarqueBrevetDessinModele) VALUES
    (1317051, 1, ''EUR'', 72512.78, 0, 0, 0, 0, 0, 0, 0, 0), (1317053, 1, ''USD'', 1000.00, 0, 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.Creance OFF;

-- Les inscriptions : 1317001 sans bateau, 1317002 maritime (IdBateau, l''INEDT_ID_BTEAU de la V2).
SET IDENTITY_INSERT rec.Inscription ON;
INSERT INTO rec.Inscription (Id, IdBateau, NumeroInscription, TypeInscription, ParTransfert, DateInscription, Renouvelable, EtatInfo, DateDiffusion, IdCreance) VALUES
    (1317001, NULL, ''2026-13701'', ''V'', 0, ''20260101'', 0, ''C'', ''20260101'', 1317051),
    (1317002, 1317901, ''2026-13702'', ''N'', 0, ''20260101'', 0, ''C'', ''20260101'', NULL);
SET IDENTITY_INSERT rec.Inscription OFF;

-- Les demandes. MMA validee (V), refusee (O), en reclamation (N), arrivee (A), en cours de saisie (Q, en cours). Ecartees :
-- 1317106 (processus MJUD, meme inscription) -- jumeau retenu 1317101 ; 1317107 (MMA sans inscription) -- jumeau retenu 1317101.
-- 1317104 n''a pas de nom de demande : la ligne prend celui que PROC_MMA lui donne (PROC_MMA.cs:56).
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_ID_INSCR, DMND_NOM, DMND_DATE_CREATION) VALUES
    (1317101, ''26017000001'', ''V'', ''MMA'', 0, 1317001, ''MMA sur l''''inscription 2026-13701 - Validée'', ''20260310''),
    (1317102, ''26017000002'', ''O'', ''MMA'', 0, 1317002, ''MMA sur l''''inscription 2026-13702'', ''20260309''),
    (1317103, ''26017000003'', ''N'', ''MMA'', 0, 1317001, ''MMA sur l''''inscription 2026-13701'', ''20260308''),
    (1317104, ''26017000004'', ''A'', ''MMA'', 0, 1317002, NULL, ''20260307''),
    (1317105, ''26017000005'', ''Q'', ''MMA'', 1, 1317001, ''MMA sur l''''inscription 2026-13701'', ''20260306''),
    (1317106, ''26017000006'', ''V'', ''MJUD'', 0, 1317001, ''Hors MMA'', ''20260305''),
    (1317107, ''26017000007'', ''V'', ''MMA'', 0, NULL, ''MMA sans inscription'', ''20260304''),
    -- Lot 12 du plan-0b5d53ce (04/12/2026) : la demande que les gestes reclament, puis refusent en recommande (PROC_MMA.gestes, blocs 13
    -- a 16), sur l''inscription 2026-13701 et ses deux debiteurs (le commentaire du 24-PNRET les nomme).
    (1317108, ''26017000008'', ''A'', ''MMA'', 0, 1317001, ''MMA sur l''''inscription 2026-13701'', ''20260305''),
    -- et celle qu''ils reclament puis valident avec la date de reception de la reponse (blocs 17 a 19).
    (1317109, ''26017000009'', ''A'', ''MMA'', 0, 1317001, ''MMA sur l''''inscription 2026-13701'', ''20260303''),
    -- Lot 12, reprise du 04/12/2026 : la demande dont une mention de contestation (CONS, formalite CO) n''a aucun article connu (blocs 21-22).
    (1317110, ''26017000010'', ''A'', ''MMA'', 0, 1317001, ''MMA sur l''''inscription 2026-13701'', ''20260302'');

-- Les mentions de 1317001 : la plus recente est celle que la fiche lit.
INSERT INTO v2.MENTION_MARGINALE (MNMRG_ID_MNMRG, MNMRG_ID_INSCR, MNMRG_DATE, MNMRG_TEXTE_MENTION) VALUES
    (1317201, 1317001, ''20260310'', ''Mention du banc lot 3''), (1317202, 1317001, ''20250101'', ''Ancienne mention'');';

-- ============================================================ LES GESTES (EcrivainMentionsEnMarge, lot 6 du plan « RIG v3 complet »)
-- Ce que Valider lit et ecrit, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV et ses valeurs par defaut, lus le
-- 28/11/2026) : la mention (type, numero de registre, « ne pas editer dans le certificat »), sa formalite, les types de mention, les
-- debiteurs de l'inscription, la demande (sa formalite, ses numeros, sa date de validation).
IF COL_LENGTH('v2.MENTION_MARGINALE', 'MNMRG_TYPE_MMA') IS NULL ALTER TABLE v2.MENTION_MARGINALE ADD MNMRG_TYPE_MMA varchar(5) NULL;
IF COL_LENGTH('v2.MENTION_MARGINALE', 'MNMRG_NUM_REGISTRE') IS NULL ALTER TABLE v2.MENTION_MARGINALE ADD MNMRG_NUM_REGISTRE varchar(10) NULL;
IF COL_LENGTH('v2.MENTION_MARGINALE', 'MNMRG_ETAT_EDIT_C') IS NULL ALTER TABLE v2.MENTION_MARGINALE ADD MNMRG_ETAT_EDIT_C bit NOT NULL DEFAULT 0;
IF OBJECT_ID(N'v2.FORMALITE_ENDETTEMENT') IS NULL
    CREATE TABLE v2.FORMALITE_ENDETTEMENT (FMEDT_ID_FMEDT int NOT NULL PRIMARY KEY, FMEDT_ID_INSCR int NULL, FMEDT_ID_MNMRG int NULL,
        FMEDT_DATE_FORMALITE datetime NOT NULL, FMEDT_NUM_REGISTRE varchar(10) NULL, FMEDT_TRAITEMENT_SURV bit NOT NULL DEFAULT 0,
        FMEDT_IS_DEMAT bit NOT NULL DEFAULT 0, FMEDT_VIDI_ARCHIVAGE_ETAT varchar(2) NOT NULL DEFAULT 0);
IF OBJECT_ID(N'v2.TYPE_MMA') IS NULL
    CREATE TABLE v2.TYPE_MMA (R_TYPEMMA_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEMMA_LIBELLE_ECRAN varchar(35) NOT NULL,
        R_TYPEMMA_ISO varchar(20) NOT NULL, R_TYPEMMA_SYNONYME varchar(16) NOT NULL);
-- DEBITEUR_END est partagee : PROC_VDOSSIER.sql (joue apres ce jeu) la cree aussi, avec DBEND_ID_RPRTR, et ne complete pas une
-- table deja la. Ce jeu la cree donc avec les colonnes des deux, et ajoute les siennes a une table creee par un autre. fix-ok: mesure
-- le 28/11/2026 (EcransGeneresBaseCheck) -- creee ici sans DBEND_ID_RPRTR, « jeu PROC_VDOSSIER.sql : Invalid column name 'DBEND_ID_RPRTR' ».
IF OBJECT_ID(N'v2.DEBITEUR_END') IS NULL
    CREATE TABLE v2.DEBITEUR_END (DBEND_ID_DBEND int NOT NULL PRIMARY KEY, DBEND_ID_RPRTR int NULL, DBEND_ID_INSCR int NULL);
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_NUM_ORDRE') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_NUM_ORDRE smallint NOT NULL DEFAULT 1;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_DESIGNATION') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_DESIGNATION varchar(128) NULL;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_DENOMINATION') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_DENOMINATION varchar(max) NULL;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_NUM_SIREN') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_NUM_SIREN varchar(10) NULL;
IF COL_LENGTH('v2.DEBITEUR_END', 'DBEND_CIVILITE') IS NULL ALTER TABLE v2.DEBITEUR_END ADD DBEND_CIVILITE varchar(7) NULL;
-- Les biens concernes de l'inscription (BIEN_CONCERNE, RigDatabase\dbo\Tables\BIEN_CONCERNE.sql), lus par la fiche (lot 17).
-- fix-ok: ajouts de donnees de test, pas un correctif -- mesure le 28/11/2026 (EcransGeneresBaseCheck) : les fiches PROC_MMA 1317103 /
-- 1317104 et PROC_CHM 1400102 / 1400107 rendaient « absent » pour Bateau, Débiteurs et biens, Paramètres, Nouveau juge et Décision.
IF OBJECT_ID(N'v2.BIEN_CONCERNE') IS NULL
    CREATE TABLE v2.BIEN_CONCERNE (BNCNC_ID_BNCNC int NOT NULL PRIMARY KEY, BNCNC_ID_INSCR int NULL, BNCNC_NUM_ORDRE smallint NULL,
        BNCNC_TYPE_BIEN varchar(3) NULL, BNCNC_TYPE_CATEGORIE_BIEN varchar(5) NULL, BNCNC_DESCRIPTION varchar(max) NULL,
        BNCNC_NOMBRE varchar(10) NULL, BNCNC_VALEUR money NULL);
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_FMEDT') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_FMEDT int NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_LES_NUMEROS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_LES_NUMEROS varchar(128) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_DATE_VALIDATION') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_DATE_VALIDATION datetime NULL;

EXEC sp_executesql N'
-- Deux types de mention de RIG_DEV (TYPE_MMA lue le 28/11/2026).
INSERT INTO v2.TYPE_MMA (R_TYPEMMA_VALEUR, R_TYPEMMA_LIBELLE_ECRAN, R_TYPEMMA_ISO, R_TYPEMMA_SYNONYME)
SELECT v.Valeur, v.Libelle, v.Valeur, v.Valeur FROM (VALUES (''ADR'', ''Changement d''''adresse''), (''CONS'', ''Mention de contestation (simple)''))
    AS v (Valeur, Libelle)
WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_MMA AS t WHERE t.R_TYPEMMA_VALEUR = v.Valeur);

-- Les debiteurs de l''inscription 1317001 : une societe avec son SIREN (le premier : ses numeros vont a la demande), une personne
-- sans denomination ni SIREN (sa designation).
INSERT INTO v2.DEBITEUR_END (DBEND_ID_DBEND, DBEND_ID_INSCR, DBEND_NUM_ORDRE, DBEND_DESIGNATION, DBEND_DENOMINATION, DBEND_NUM_SIREN) VALUES
    (3600101, 1317001, 1, ''ALPHA BANC'', ''Alpha Banc SARL'', ''123456789''), (3600102, 1317001, 2, ''Paul MARTIN'', NULL, NULL);
UPDATE v2.DEBITEUR_END SET DBEND_CIVILITE = ''SARL'' WHERE DBEND_ID_DBEND = 3600101;

-- Les biens concernes de 1317001 (fiche, lot 17) : la V2 les lit par numero d''ordre (Inscription.cs:752), pas par identifiant --
-- 3600152 (ordre 1) passe devant 3600151 (ordre 2).
INSERT INTO v2.BIEN_CONCERNE (BNCNC_ID_BNCNC, BNCNC_ID_INSCR, BNCNC_NUM_ORDRE, BNCNC_TYPE_BIEN, BNCNC_TYPE_CATEGORIE_BIEN, BNCNC_DESCRIPTION,
    BNCNC_NOMBRE, BNCNC_VALEUR) VALUES
    (3600151, 1317001, 2, ''MAT'', ''OUT'', ''Tour numerique du banc'', ''2'', 18000),
    (3600152, 1317001, 1, ''FDC'', ''FC'', ''Fonds de commerce du banc'', ''1'', 150000.5);

-- Le bateau de l''inscription maritime 1317002 (rec.Bateau, REC-014), lu par la fiche (lot 17). Pas un navire (EstNavire = 0) : il
-- n''entre pas dans la liste de « Navires » (PROC_RECHERCHE_BATEAU.sql, qui ne lit que les navires).
SET IDENTITY_INSERT rec.Bateau ON;
INSERT INTO rec.Bateau (Id, Abrege, Nom, NumeroEnregistrement, Port, EstDerniere, EstNavire, DateImmatriculation, LieuImmatriculation, Proprietaire)
    VALUES (1317901, ''L17BAT'', ''L17 MOUETTE'', ''137901'', ''LR'', 1, 0, ''20200615'', ''La Rochelle'', ''ARMEMENT DU BANC'');
SET IDENTITY_INSERT rec.Bateau OFF;

-- La serie du numero de registre des mentions (EAR) en 2026, a la structure de RIG_DEV (num.Compteur de la copie de dev, lu le
-- 28/11/2026 : ALC, annee sur 2, lettre « e », 7 chiffres).
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''EAR'' AND Annee = 2026)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''EAR'', 2026, ''ALC'', 2, ''e'', 7, 1);';

-- ============================================================ LE GESTE DE « CHANGER LE JUGE-COMMISSAIRE » (PROC_CHM.gestes, lot 6)
-- Le parametrage et les references qu'EcrivainChangementJuge lit, poses ICI et non dans PROC_CHM.sql : les jeux sont joues par ordre
-- de nom, et CIVILITE (PROC_CNI.sql), CODE_AFFAIRE et CODE_ACTE_PROCE (PROC_CORDJRCS.sql), NATURE_AFFAIRE (PROC_JOIN.sql),
-- TYPE_DECISION (PROC_DBE_INJ.sql) sont creees par des jeux qui passent APRES PROC_CHM.sql et avant celui-ci ; les creer avant eux
-- leur enleverait leurs colonnes (le piege de DEBITEUR_END, plus haut). Colonnes ajoutees si absentes, aux types de RIG_DEV (lus le
-- 28/11/2026) ; CIVILITE : DEVELOPPE et SIMPLIFIE en NULL (NOT NULL dans RIG_DEV pour SIMPLIFIE : la table a deja des lignes).
IF COL_LENGTH('v2.CIVILITE', 'R_CIVILITE_DEVELOPPE_EDIT') IS NULL ALTER TABLE v2.CIVILITE ADD R_CIVILITE_DEVELOPPE_EDIT varchar(70) NULL;
IF COL_LENGTH('v2.CIVILITE', 'R_CIVILITE_SIMPLIFIE_EDIT') IS NULL ALTER TABLE v2.CIVILITE ADD R_CIVILITE_SIMPLIFIE_EDIT varchar(35) NULL;
IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_NATURE_AFF') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_NATURE_AFF varchar(10) NULL;
IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_CODE_ACTE_PRO') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_CODE_ACTE_PRO varchar(3) NULL;
IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_CODE_EVE_PRO_CREA') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_CODE_EVE_PRO_CREA varchar(255) NULL;
IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_NUM_REPERTOIRE') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_NUM_REPERTOIRE bit NULL;
IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_NAT_AFF_PART') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_NAT_AFF_PART varchar(5) NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_NUM_REPERTOIRE') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_NUM_REPERTOIRE varchar(5) NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_PARAMETRE_EDITION') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_PARAMETRE_EDITION varchar(20) NULL;
-- La fiche d'une PC (lot 17) : les types de decision permis par le code affaire (CODE_AFFAIRE.GetLstCodesTypesDecisionsPossible,
-- TableRef\CODE_AFFAIRE.cs:159-185) et la nature et le deposant GED d'un type (OPE_DECISION_JUDICIAIRE.cs:182-190).
IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_TYPE_DECISION_OUI') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_TYPE_DECISION_OUI varchar(255) NULL;
IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_TYPE_DECISION_NON') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_TYPE_DECISION_NON varchar(255) NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_NATURE_DOC_GED') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_NATURE_DOC_GED varchar(50) NULL;
IF COL_LENGTH('v2.TYPE_DECISION', 'R_TYPEDECISI_NOM_DEPOSANT_GED') IS NULL ALTER TABLE v2.TYPE_DECISION ADD R_TYPEDECISI_NOM_DEPOSANT_GED varchar(100) NULL;
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_DSRCS') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_DSRCS int NULL;
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_NINSC') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_NINSC int NULL;

EXEC sp_executesql N'
-- Le parametrage du processus (PARAMETRAGE, repris dans soc.Reglage ; valeurs de RIG_DEV, lues le 28/11/2026) : le demandeur en
-- saisine d''office et le mode facture. CHJCM_CODE_AFFAIRE : OPCHJ20, la valeur que PROC_ORDOSIGN.sql pose aussi (joue apres).
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT c, ''Banc EcransGeneresBase lot 6'', v FROM (VALUES (''DEMANDEUR_SO_CIVILITE'', ''PM''), (''DEMANDEUR_SO_DESIGNATION'', ''Saisine d''''office''),
    (''CHJCM_MODE_FACTU'', ''F''), (''CHJCM_CODE_AFFAIRE'', ''OPCHJ20'')) AS r (c, v)
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.c);
IF NOT EXISTS (SELECT 1 FROM v2.CIVILITE WHERE R_CIVILITE_VALEUR = ''PM'')
    INSERT INTO v2.CIVILITE (R_CIVILITE_VALEUR, R_CIVILITE_ABREGE_EDIT) VALUES (''PM'', '''');
-- Le code affaire de l''ordonnance (OPCHJCM de RIG_DEV : ordonnance du president RP, repertoire general, nature OPCHJC, saisine
-- d''office ; sans evenement de creation, comme RIG_DEV ou son NJCCHJC n''est pas dans CODE_EVE_PRO), son acte, sa nature. Son role :
-- JROP6, une serie du banc a la structure de JROP, et non JROP (celle de RIG_DEV) : OPCHJ20 est aussi le code de l''instance ORDO G
-- de PROC_ORDOSIGN.sql, et un type JROP la mettrait -- avec l''ordonnance du geste -- dans les listes JOIN, XAFF, MJUD, XLIEN, XXAFF
-- (CODE_AFFAIRE.R_CODEAFFAIR_TYPE_NUM_ROLE, LecteurJonctions.TypesMere...), et prendrait un numero JROP aux oppositions des jeux IP.
IF NOT EXISTS (SELECT 1 FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = ''OPCHJ20'')
    INSERT INTO v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE,
        R_CODEAFFAIR_NUM_REPERTOIRE, R_CODEAFFAIR_NATURE_AFF, R_CODEAFFAIR_CODE_ACTE_PRO, R_CODEAFFAIR_NAT_AFF_PART, R_CODEAFFAIR_CODE_EVE_PRO_CREA)
    VALUES (''OPCHJ20'', ''Changement de juge-commissaire du banc'', ''JROP6'', ''RP'', 1, ''OPCHJC6'', ''SO6'', ''0A'', NULL);
IF NOT EXISTS (SELECT 1 FROM v2.CODE_ACTE_PROCE WHERE R_CODEACTEPR_VALEUR = ''SO6'')
    INSERT INTO v2.CODE_ACTE_PROCE (R_CODEACTEPR_VALEUR, R_CODEACTEPR_LIBELLE_ECRAN, R_CODEACTEPR_ISO) VALUES (''SO6'', ''Saisine d''''office du banc'', ''20'');
IF NOT EXISTS (SELECT 1 FROM v2.NATURE_AFFAIRE WHERE R_NATUREAFFA_VALEUR = ''OPCHJC6'')
    INSERT INTO v2.NATURE_AFFAIRE (R_NATUREAFFA_VALEUR, R_NATUREAFFA_LIBELLE_ECRAN) VALUES (''OPCHJC6'', ''Changement de juge-commissaire du banc'');
-- Les types de decision : celui de l''ordonnance (minutes JGOP, son edition) et un type a la serie de minutes fausse (le refus).
INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_PARAMETRE_EDITION) VALUES
    (''OPCHJ6'', ''Ordonnance de changement de juge-commissaire'', ''JGOP'', ''ORDO_CHJCM6''),
    (''OPCHJ6X'', ''Ordonnance du banc mal numerotee'', ''JGAFF'', ''ORDO_CHJCM6'');
-- La fiche d''une PC (lot 17) : OPCHJ20 ne permet que « OPCHJ6* » sans « OPCHJ6X » (un seul type : la V2 le presaisit,
-- OPE_DECISION_JUDICIAIRE.cs:160-161), dont la nature et le deposant GED se presaisissent aussi (:184-185).
UPDATE v2.CODE_AFFAIRE SET R_CODEAFFAIR_TYPE_DECISION_OUI = ''OPCHJ6*'', R_CODEAFFAIR_TYPE_DECISION_NON = ''OPCHJ6X''
WHERE R_CODEAFFAIR_VALEUR = ''OPCHJ20'';
UPDATE v2.TYPE_DECISION SET R_TYPEDECISI_NATURE_DOC_GED = ''ORDO'', R_TYPEDECISI_NOM_DEPOSANT_GED = ''Greffe du tribunal''
WHERE R_TYPEDECISI_VALEUR = ''OPCHJ6'';
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION) VALUES
    (''ORDO_CHJCM6'', ''Ordonnance de changement de juge-commissaire'', ''FUSION_RIG'');
-- Les series de l''ordonnance, a la structure de RIG_DEV (num.Compteur de la copie de dev, lu le 28/11/2026) : role JROP6 (celle de
-- JROP : annee sur 4, « OP », 5 chiffres), repertoire general JGAFF (annee sur 4, 6 chiffres). Les numeros sont ceux de l''annee de
-- saisine (CreationV2.CreerInstanceAsync) : le geste (PROC_CHM.gestes) saisit un acte de 2022, annee qu''aucun autre jeu ne numerote,
-- pour ne pas decaler les repertoires 2026 qu''attendent PROC_IPE, PROC_IPSUIVI et PROC_SURVIP. JGAFF 2026 : la definition de
-- PROC_DBE_INJ.sql et PROC_IPE.sql, dont le IF NOT EXISTS (tout JGAFF) saute ensuite.
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''JROP6'' AND Annee = 2022)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JROP6'', 2022, ''ALC'', 4, ''OP'', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''JGAFF'' AND Annee = 2022)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES (''JGAFF'', 2022, ''AC'', 4, 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''JGAFF'' AND Annee = 2026)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES (''JGAFF'', 2026, ''AC'', 4, 6, 1);';
-- La lettre de mise en attente d''une inscription (LOT2_ATTENTE_INS, PROC_INSCRIPTION_GENERIQUE.cs:646-651), aux colonnes de RIG_DEV
-- (PARAMETRE_EDITION lue le 04/12/2026) ; les lettres de reclamation, de refus et la facture sont de PROC_CINS.sql, LRAR_RCS de PROC_DCA.sql.
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''LOT2_ATTENTE_INS'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_CODE_MAQUETTE, PRMED_TYPE_GENERATION, PRMED_CODE_PROCESSUS,
        PRMED_RECTO_VERSO, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_CODE_ENTITE_SOURCE) VALUES
        (''LOT2_ATTENTE_INS'', ''Lettre de mise en attente - inscriptions'', ''Lettre de mise en attente - inscriptions'', ''LOT2_ATTENTE_INS'', ''FUSION_RIG'',
         ''ALL_INSCRIPTIONS_LOT2'', 1, 1, ''INSCRIPTION'');';

-- ============================================================ LA FACTURE ET LES EDITIONS DE LA VALIDATION (lot 12 du plan-0b5d53ce, reprise du 04/12/2026)
-- EcrivainMentionsEnMarge (en-tete) : les cases de formalite de TYPE_MMA (bit NULL dans RIG_DEV, lu le 04/12/2026 : ADR sans case, CONS
-- contestation) ; le premier creancier de l'inscription 2026-13701, client propose (PROC_MMA.cs:90-97) ; la derniere mention validee et
-- facturee du greffe sur une inscription V de formalite MM (1317101, comme D2601900366 de RIG_DEV : 24-PNVFMMC titre, puis ses lies) ; les
-- articles et correspondances de RIG_DEV (ARTICLE, ARTICLE_COMPOSITION, ARTICLE_CORRESP lus le 04/12/2026 : 26-PNVFMMC = 802 + 26-101 ;
-- 21-98 -> 24-98 -> 26-98, regroupement R-327) ; le parametre d'edition du certificat de mention en marge (LOT2_CMMA_1_IMP de RIG_DEV).
-- LETTRE_ENVOI_ENDETTE, LOT2_FACTURE et LOT1_BORDACTE_1_IMP sont de PROC_CINS.sql, ARTICLE_CORRESP_PERIODE (periodes 5 et 6) de PROC_DCA.sql.
IF COL_LENGTH('v2.TYPE_MMA', 'R_TYPEMMA_CONTESTATION') IS NULL ALTER TABLE v2.TYPE_MMA ADD R_TYPEMMA_CONTESTATION bit NULL;
IF COL_LENGTH('v2.TYPE_MMA', 'R_TYPEMMA_SUBROGATION') IS NULL ALTER TABLE v2.TYPE_MMA ADD R_TYPEMMA_SUBROGATION bit NULL;
IF COL_LENGTH('v2.TYPE_MMA', 'R_TYPEMMA_RAD_PARTIEL') IS NULL ALTER TABLE v2.TYPE_MMA ADD R_TYPEMMA_RAD_PARTIEL bit NULL;
IF COL_LENGTH('v2.TYPE_MMA', 'R_TYPEMMA_RENOUVELLEMENT') IS NULL ALTER TABLE v2.TYPE_MMA ADD R_TYPEMMA_RENOUVELLEMENT bit NULL;
EXEC sp_executesql N'
UPDATE v2.TYPE_MMA SET R_TYPEMMA_CONTESTATION = 1, R_TYPEMMA_SUBROGATION = 0, R_TYPEMMA_RAD_PARTIEL = 0, R_TYPEMMA_RENOUVELLEMENT = 0
WHERE R_TYPEMMA_VALEUR = ''CONS'';
UPDATE v2.TYPE_MMA SET R_TYPEMMA_RENOUVELLEMENT = 0 WHERE R_TYPEMMA_VALEUR = ''ADR'';

SET IDENTITY_INSERT rec.Adresse ON;
INSERT INTO rec.Adresse (Id, NomVoie, CodePostal, Localite, Pays, EtatInfo) VALUES (3600311, ''12 quai du Banc'', ''69002'', ''LYON'', ''FRA'', ''1'');
SET IDENTITY_INSERT rec.Adresse OFF;
INSERT INTO v2.CREANCIER (CREND_ID_CREND, CREND_ID_INSCR, CREND_ID_ADRBS, CREND_NUM_ORDRE, CREND_SUBROGE, CREND_CIVILITE, CREND_NOM, CREND_RESOLUTION)
    VALUES (3600301, 1317001, 3600311, 1, 0, ''PM'', ''BANQUE DU BANC MMA'', 0);

UPDATE v2.MENTION_MARGINALE SET MNMRG_TYPE_MMA = ''ADR'' WHERE MNMRG_ID_MNMRG = 1317201;
INSERT INTO v2.FORMALITE_ENDETTEMENT (FMEDT_ID_FMEDT, FMEDT_ID_MNMRG, FMEDT_DATE_FORMALITE, FMEDT_NUM_REGISTRE) VALUES (3600201, 1317201, ''20260310'', ''26e0000901'');
UPDATE v2.DEMANDE SET DMND_ID_FMEDT = 3600201, DMND_DATE_VALIDATION = ''20260310'' WHERE DMND_ID_DMND = 1317101;
INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_MONTANT_TTC, ARTUT_CODE_ARTICLE, ARTUT_PRIX_UHT, ARTUT_QUANTITE, ARTUT_DATE_CREATION,
    ARTUT_NUM_DEMANDE, ARTUT_NUMERO_FACTURE, ARTUT_ID_TITRE_LIE) VALUES
    (3600401, 0, ''24-PNVFMMC'', 0, 1, ''20260310'', ''26017000001'', ''26-990001'', NULL),
    (3600402, 3.83, ''24-98'', 3.19, 1, ''20260310'', ''26017000001'', ''26-990001'', 3600401);

INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (3600501, ''24-PNVFMMC'', ''Mention en marge de vendeur de fonds de commerce par courrier'', 0, ''TI'', ''20230101'', ''A'', ''24-PNVFMMC'', 2300191),
    (3600502, ''26-PNVFMMC'', ''Mention en marge de vendeur de fonds de commerce par courrier'', 0, ''TI'', ''20250101'', ''A'', ''26-PNVFMMC'', 2300191),
    (3600503, ''24-101'', ''Mention de changement de siège de fonds'', 1.08, ''PR'', ''20230101'', ''A'', ''24-101'', 2300191),
    (3600504, ''26-101'', ''Mention de changement de siège de fonds'', 1.03, ''PR'', ''20250101'', ''A'', ''26-101'', 2300191),
    (3600505, ''21-98'', ''Ensemble des formalités liées au procès-verbal de dépôt, certificat de dépôt et certificat constatant une transcription'', 3.35, ''PR'', ''20200101'', ''A'', ''21-98'', 2300191),
    (3600506, ''24-98'', ''Ensemble des formalités liées au procès-verbal de dépôt, certificat de dépôt et certificat constatant une transcription'', 3.19, ''PR'', ''20230101'', ''A'', ''24-98'', 2300191),
    (3600507, ''26-98'', ''Ensemble des formalités liées au procès-verbal de dépôt, certificat de dépôt et certificat constatant une transcription'', 3.04, ''PR'', ''20250101'', ''A'', ''26-98'', 2300191),
    (3600508, ''802'', ''Lettre simple 20g < x < 50g'', 2.16, ''PR'', ''20210107'', ''A'', ''802'', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES
    (3600501, 3600508, 1), (3600501, 3600503, 1), (3600502, 3600508, 1), (3600502, 3600504, 1);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (3600511, ''24-PNVFMMC'', ''26-PNVFMMC'', ''20260302'', ''R-PNVFMMC'', 6), (3600512, ''21-98'', ''24-98'', ''20240501'', ''R-327'', 5),
    (3600513, ''24-98'', ''26-98'', ''20260302'', ''R-327'', 6), (3600514, ''24-101'', ''26-101'', ''20260302'', ''R-330'', 6);

IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''LOT2_CMMA_1_IMP'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_CODE_MAQUETTE, PRMED_TYPE_GENERATION, PRMED_CODE_PROCESSUS,
        PRMED_RECTO_VERSO, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_CODE_ENTITE_SOURCE) VALUES
        (''LOT2_CMMA_1_IMP'', ''certificat de mention en marge'', ''certificat de mention en marge'', ''LOT2_CMMA_1_IMP'', ''FUSION_RIG'',
         ''ALL_INSCRIPTIONS_LOT2'', 1, 0, ''INSCRIPTION'');';

-- ============================================================ LA PROPOSITION DES ARTICLES (lot 12 du plan-0b5d53ce, reprise du 04/12/2026)
-- EcrivainMentionsEnMarge.PropositionAsync : RIG v2 lit l'article d'une mention dans RIG_PARAMETRE, que la V3 n'a pas ; la V3 propose les
-- lignes que le greffe a le plus souvent facturees pour la meme cle (type, formalite, meuble de l'unique bien pour G et NP), et l'agent
-- confirme (PROC_MMA.gestes, blocs 1 bis, 23 a 26). Mesure dans RIG_DEV le 04/12/2026 :
--   - O : D2520301145, facturee « 24-98, 24-101, 802 », sans article de tete (ARTICLE_UTILISE dans cet ordre, aucun lie a un titre) :
--     inscription 2026-13703 (1317003), sa mention validee 1317111 facturee de meme, et la demande a valider 1317112 ;
--   - G : 26-PNGDMMC (TI = 802 + 26-101) pour un bien corporel, 26-PNSCMMC pour des parts sociales (categorie 12, incorporelle,
--     TYPE_CATEGORIE_BIEN.cs:15-20) : 2026-13705 (1317005, un bien de categorie 1 « Animaux »), sa mention validee 1317114 facturee
--     24-PNGDMMC, 24-98, et la demande a valider 1317115 ; 2026-13704 (1317004, des parts sociales), jamais facturee, la demande 1317113.
-- TYPE_CATEGORIE_BIEN aux types de RIG_DEV (R_TYPECATEGO_VALEUR varchar(3), LIBELLE_ECRAN varchar(35), ABREGE_EDIT varchar(5)), creee si
-- absente ; chaque inscription a un debiteur (le commentaire de l'article le nomme) et un premier creancier (le client propose ; celui de 2026-13705 a son nom : le client divers du bloc 24 ne lui est pas propose).
IF OBJECT_ID(N'v2.TYPE_CATEGORIE_BIEN') IS NULL
    CREATE TABLE v2.TYPE_CATEGORIE_BIEN (R_TYPECATEGO_VALEUR varchar(3) NOT NULL PRIMARY KEY, R_TYPECATEGO_LIBELLE_ECRAN varchar(35) NULL,
        R_TYPECATEGO_ABREGE_EDIT varchar(5) NULL);
EXEC sp_executesql N'
INSERT INTO v2.TYPE_CATEGORIE_BIEN (R_TYPECATEGO_VALEUR, R_TYPECATEGO_LIBELLE_ECRAN, R_TYPECATEGO_ABREGE_EDIT)
SELECT v.Valeur, v.Libelle, v.Abrege FROM (VALUES (''1'', ''Animaux'', ''ANM''), (''12'', ''Parts sociales'', ''PS'')) AS v (Valeur, Libelle, Abrege)
WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_CATEGORIE_BIEN AS c WHERE c.R_TYPECATEGO_VALEUR = v.Valeur);

SET IDENTITY_INSERT rec.Inscription ON;
INSERT INTO rec.Inscription (Id, IdBateau, NumeroInscription, TypeInscription, ParTransfert, DateInscription, Renouvelable, EtatInfo, DateDiffusion, IdCreance) VALUES
    (1317003, NULL, ''2026-13703'', ''O'', 0, ''20260101'', 0, ''C'', ''20260101'', 1317053),
    (1317004, NULL, ''2026-13704'', ''G'', 0, ''20260101'', 0, ''C'', ''20260101'', NULL),
    (1317005, NULL, ''2026-13705'', ''G'', 0, ''20260101'', 0, ''C'', ''20260101'', NULL);
SET IDENTITY_INSERT rec.Inscription OFF;
INSERT INTO v2.DEBITEUR_END (DBEND_ID_DBEND, DBEND_ID_INSCR, DBEND_NUM_ORDRE, DBEND_DESIGNATION, DBEND_DENOMINATION, DBEND_NUM_SIREN) VALUES
    (3600111, 1317003, 1, ''OMEGA BANC'', ''Omega Banc SAS'', ''987654321''), (3600112, 1317004, 1, ''GAMMA BANC'', ''Gamma Banc SAS'', ''987654322''),
    (3600113, 1317005, 1, ''DELTA BANC'', ''Delta Banc SAS'', ''987654323'');
INSERT INTO v2.CREANCIER (CREND_ID_CREND, CREND_ID_INSCR, CREND_ID_ADRBS, CREND_NUM_ORDRE, CREND_SUBROGE, CREND_CIVILITE, CREND_NOM, CREND_RESOLUTION) VALUES
    (3600302, 1317003, 3600311, 1, 0, ''PM'', ''CREDIT DU BANC MMA'', 0), (3600303, 1317004, 3600311, 1, 0, ''PM'', ''CREDIT DU BANC MMA'', 0),
    (3600304, 1317005, 3600311, 1, 0, ''PM'', ''BANQUE DELTA MMA'', 0);
INSERT INTO v2.BIEN_CONCERNE (BNCNC_ID_BNCNC, BNCNC_ID_INSCR, BNCNC_NUM_ORDRE, BNCNC_TYPE_BIEN, BNCNC_TYPE_CATEGORIE_BIEN, BNCNC_DESCRIPTION,
    BNCNC_NOMBRE, BNCNC_VALEUR) VALUES
    (3600161, 1317004, 1, ''PS'', ''12'', ''Parts sociales du banc'', ''100'', 5000), (3600162, 1317005, 1, ''ANI'', ''1'', ''Cheptel du banc'', ''12'', 9000);

INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_ID_INSCR, DMND_NOM, DMND_DATE_CREATION) VALUES
    (1317111, ''26017000011'', ''V'', ''MMA'', 0, 1317003, ''MMA sur l''''inscription 2026-13703'', ''20260210''),
    (1317112, ''26017000012'', ''A'', ''MMA'', 0, 1317003, ''MMA sur l''''inscription 2026-13703'', ''20260211''),
    (1317113, ''26017000013'', ''A'', ''MMA'', 0, 1317004, ''MMA sur l''''inscription 2026-13704'', ''20260211''),
    (1317114, ''26017000014'', ''V'', ''MMA'', 0, 1317005, ''MMA sur l''''inscription 2026-13705'', ''20260210''),
    (1317115, ''26017000015'', ''A'', ''MMA'', 0, 1317005, ''MMA sur l''''inscription 2026-13705'', ''20260211'');
INSERT INTO v2.MENTION_MARGINALE (MNMRG_ID_MNMRG, MNMRG_ID_INSCR, MNMRG_DATE, MNMRG_TEXTE_MENTION, MNMRG_TYPE_MMA) VALUES
    (1317211, 1317003, ''20260210'', ''Mention du banc O'', ''ADR''), (1317214, 1317005, ''20260210'', ''Mention du banc G'', ''ADR'');
INSERT INTO v2.FORMALITE_ENDETTEMENT (FMEDT_ID_FMEDT, FMEDT_ID_MNMRG, FMEDT_DATE_FORMALITE, FMEDT_NUM_REGISTRE) VALUES
    (3600211, 1317211, ''20260210'', ''26e0000911''), (3600214, 1317214, ''20260210'', ''26e0000914'');
UPDATE v2.DEMANDE SET DMND_ID_FMEDT = 3600211, DMND_DATE_VALIDATION = ''20260210'' WHERE DMND_ID_DMND = 1317111;
UPDATE v2.DEMANDE SET DMND_ID_FMEDT = 3600214, DMND_DATE_VALIDATION = ''20260210'' WHERE DMND_ID_DMND = 1317114;
INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_MONTANT_TTC, ARTUT_CODE_ARTICLE, ARTUT_PRIX_UHT, ARTUT_QUANTITE, ARTUT_DATE_CREATION,
    ARTUT_NUM_DEMANDE, ARTUT_NUMERO_FACTURE, ARTUT_ID_TITRE_LIE) VALUES
    (3600411, 3.83, ''24-98'', 3.19, 1, ''20260210'', ''26017000011'', ''26-990011'', NULL),
    (3600412, 1.30, ''24-101'', 1.08, 1, ''20260210'', ''26017000011'', ''26-990011'', NULL),
    (3600413, 2.59, ''802'', 2.16, 1, ''20260210'', ''26017000011'', ''26-990011'', NULL),
    (3600414, 0, ''24-PNGDMMC'', 0, 1, ''20260210'', ''26017000014'', ''26-990014'', NULL),
    (3600415, 2.59, ''802'', 2.16, 1, ''20260210'', ''26017000014'', ''26-990014'', 3600414),
    (3600416, 1.30, ''24-101'', 1.08, 1, ''20260210'', ''26017000014'', ''26-990014'', 3600414),
    (3600417, 3.83, ''24-98'', 3.19, 1, ''20260210'', ''26017000014'', ''26-990014'', NULL);
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (3600521, ''24-PNGDMMC'', ''Mention en marge de gage sans dépossession par courrier'', 0, ''TI'', ''20230101'', ''A'', ''24-PNGDMMC'', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES (3600521, 3600508, 1), (3600521, 3600503, 1);';

-- ============================================================ LOT 39 (plan-0b5d53ce, 09/12/2026) : L'ARTICLE CALCULE, LES FRAIS POSTAUX, LA PEREMPTION NJD
-- EcrivainMentionsEnMarge (en-tete) et ArticlesInscriptionV2 : l'article de la mention se CALCULE depuis commun.RIG_PARAMETRE (REC-016). Ses lignes ici
-- sont des VALEURS DE BANC : la table de COMMUN_RIG n'existe qu'en production (Serveur/Recopie/RepriseCommune.cs), seule sa forme est celle de RIG v2
-- (Inscription.parametre.cs:597-612, :1503-1522) -- les bornes 7 800 / 20 800 / 41 600 communes (PARAM_CODE_GREFFE NULL) ; V et MM a quatre paliers
-- (le 4e, 24-PNVFMM, celui de la creance de 72 512,78 EUR de 2026-13701 ; « C » avec les frais postaux : 24-PNVFMMC, deja la) ; N et MM et G corporel
-- et MM sans palier (24-PNFCMM, 24-PNGDMM) ; aucune ligne pour V et CO, O et MM, G incorporel et MM (les refus, blocs 21, 23, 25). Les articles
-- 24-PNVFMM et 24-PNFCMMC (titres a 0 de la copie de RIG_DEV, lue le 09/12/2026 : 24-PNVFMM = 24-101 ; 24-PNFCMMC = 802 + 24-101).
-- La peremption NJD (PROC_MMA.cs:272-286) : 2026-13706 (N, perime le 01/01/2031), sa demande 1317116 ; 2026-13707 (N, une NJD deja inscrite le
-- 01/01/2025), sa demande 1317117 -- le jumeau qui ne recalcule pas. Le type NJD et NJP de TYPE_MMA, a leurs textes par defaut de RIG_DEV.
IF COL_LENGTH('v2.TYPE_MMA', 'R_TYPEMMA_TEXTE_PAR_DEFAUT') IS NULL ALTER TABLE v2.TYPE_MMA ADD R_TYPEMMA_TEXTE_PAR_DEFAUT varchar(max) NULL;
EXEC sp_executesql N'
INSERT INTO v2.TYPE_MMA (R_TYPEMMA_VALEUR, R_TYPEMMA_LIBELLE_ECRAN, R_TYPEMMA_ISO, R_TYPEMMA_SYNONYME, R_TYPEMMA_TEXTE_PAR_DEFAUT, R_TYPEMMA_CONTESTATION,
    R_TYPEMMA_SUBROGATION, R_TYPEMMA_RAD_PARTIEL, R_TYPEMMA_RENOUVELLEMENT)
SELECT v.Valeur, v.Libelle, v.Valeur, v.Valeur, v.Texte, 0, 0, 0, 0 FROM (VALUES
    (''NJP'', ''Précision  judiciaire provisoire'', ''Inscription de nantissement judiciaire provisoire''),
    (''NJD'', ''Précision nant judiciaire définitif'', ''Nantissement judiciaire provisoire signifié au Débiteur le *. Inscription de nantissement judiciaire définitif suivant *'')) AS v (Valeur, Libelle, Texte)
WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_MMA AS t WHERE t.R_TYPEMMA_VALEUR = v.Valeur);

INSERT INTO commun.RIG_PARAMETRE (PARAM_NOM, PARAM_CODE_GREFFE, PARAM_VALEUR_STRING, PARAM_VALEUR_INT, PARAM_VALEUR_TEXT, PARAM_TYPE) VALUES
    (''BORNE_PALIER_1'', NULL, NULL, 7800, NULL, ''INSCRIPTION_BORNE_PALIER''), (''BORNE_PALIER_2'', NULL, NULL, 20800, NULL, ''INSCRIPTION_BORNE_PALIER''),
    (''BORNE_PALIER_3'', NULL, NULL, 41600, NULL, ''INSCRIPTION_BORNE_PALIER''),
    (''INSCRIPTION_CODE_ARTICLE'', NULL, ''24-PNVFMM1'', 1, ''TypeInscr=V;TypeForma=MM'', ''INSCRIPTION_CODE_ARTICLE''),
    (''INSCRIPTION_CODE_ARTICLE'', NULL, ''24-PNVFMM2'', 2, ''TypeInscr=V;TypeForma=MM'', ''INSCRIPTION_CODE_ARTICLE''),
    (''INSCRIPTION_CODE_ARTICLE'', NULL, ''24-PNVFMM3'', 3, ''TypeInscr=V;TypeForma=MM'', ''INSCRIPTION_CODE_ARTICLE''),
    (''INSCRIPTION_CODE_ARTICLE'', NULL, ''24-PNVFMM'', 4, ''TypeInscr=V;TypeForma=MM'', ''INSCRIPTION_CODE_ARTICLE''),
    (''INSCRIPTION_CODE_ARTICLE'', NULL, ''24-PNFCMM'', 0, ''TypeInscr=N;TypeForma=MM'', ''INSCRIPTION_CODE_ARTICLE''),
    (''INSCRIPTION_CODE_ARTICLE'', NULL, ''24-PNGDMM'', 0, ''TypeInscr=G;TypeForma=MM;TypeMeuble=Corporel'', ''INSCRIPTION_CODE_ARTICLE'');

INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (3600531, ''24-PNVFMM'', ''Mention en marge de vendeur de fonds de commerce'', 0, ''TI'', ''20230101'', ''A'', ''24-PNVFMM'', 2300191),
    (3600532, ''24-PNFCMMC'', ''Mention en marge d''''un nantissement de fonds de commerce par courrier'', 0, ''TI'', ''20230101'', ''A'', ''24-PNFCMMC'', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES
    (3600531, 3600503, 1), (3600532, 3600508, 1), (3600532, 3600503, 1);

SET IDENTITY_INSERT rec.Inscription ON;
INSERT INTO rec.Inscription (Id, IdBateau, NumeroInscription, TypeInscription, ParTransfert, DateInscription, DatePeremption, Renouvelable, EtatInfo, DateDiffusion, IdCreance) VALUES
    (1317006, NULL, ''2026-13706'', ''N'', 0, ''20260101'', ''20310101'', 0, ''C'', ''20260101'', NULL),
    (1317007, NULL, ''2026-13707'', ''N'', 0, ''20250101'', ''20300101'', 0, ''C'', ''20250101'', NULL);
SET IDENTITY_INSERT rec.Inscription OFF;
INSERT INTO v2.DEBITEUR_END (DBEND_ID_DBEND, DBEND_ID_INSCR, DBEND_NUM_ORDRE, DBEND_DESIGNATION, DBEND_DENOMINATION, DBEND_NUM_SIREN) VALUES
    (3600116, 1317006, 1, ''EPSILON BANC'', ''Epsilon Banc SARL'', ''987654326''), (3600117, 1317007, 1, ''ZETA BANC'', ''Zeta Banc SARL'', ''987654327'');
INSERT INTO v2.CREANCIER (CREND_ID_CREND, CREND_ID_INSCR, CREND_ID_ADRBS, CREND_NUM_ORDRE, CREND_SUBROGE, CREND_CIVILITE, CREND_NOM, CREND_RESOLUTION) VALUES
    (3600306, 1317006, 3600311, 1, 0, ''PM'', ''BANQUE DU BANC MMA'', 0), (3600307, 1317007, 3600311, 1, 0, ''PM'', ''BANQUE DU BANC MMA'', 0);
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_ID_INSCR, DMND_NOM, DMND_DATE_CREATION) VALUES
    (1317116, ''26017000016'', ''A'', ''MMA'', 0, 1317006, ''MMA sur l''''inscription 2026-13706'', ''20260202''),
    (1317117, ''26017000017'', ''A'', ''MMA'', 0, 1317007, ''MMA sur l''''inscription 2026-13707'', ''20260201'');
INSERT INTO v2.MENTION_MARGINALE (MNMRG_ID_MNMRG, MNMRG_ID_INSCR, MNMRG_DATE, MNMRG_TEXTE_MENTION, MNMRG_TYPE_MMA) VALUES
    (1317217, 1317007, ''20250101'', ''Nantissement judiciaire definitif du banc'', ''NJD'');';

-- ============================================================ LOT 39 : CE QUE LES GESTES DE PROC_CINS LISENT EN PLUS (joues apres tous les .sql)
-- Ici et non dans PROC_CINS.sql : ARTICLE_CORRESP et ses periodes sont posees par PROC_DCA.sql, joue apres PROC_CINS.sql. Valeurs de la copie de RIG_DEV
-- (rigv3_rep_RIGDEV_v3_20261204_110028, lue le 09/12/2026) : les parametres d'edition des editions sur demande (PROC_INSCRIPTION_GENERIQUE.cs:929-940),
-- le choix des editions de la demande (DMND_TEXTE_PARAMETRE varchar(max)), le titre 26-REQUI du certificat de non-faillite d'une commande d'etat
-- (CommandeEtatEndettement.cs:368-374 ; TI a 0, sans composition, comme dans RIG_DEV -- 26-1 est deja au banc, 26-2 y passe en 24-2, absent des
-- tarifs du banc comme PROC_DCA.gestes bloc 13 l'attend : sans correspondance R-REQUI ici, pour ne rien changer aux autres jeux), le 16-98 du
-- certificat de depot (regroupement R-327 : 16-98 -> 18-98 -> 21-98 -> 24-98 en 2025), la serie EFA 2025 du nantissement N (valeur de banc, lettre A,
-- comme EWA dans PROC_CINS.sql) et le certificat de transfert de warrant (LOT2_CERTI_TRANSF_WA).
IF COL_LENGTH('v2.DEMANDE', 'DMND_TEXTE_PARAMETRE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_TEXTE_PARAMETRE varchar(max) NULL;
EXEC sp_executesql N'
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LIBELLE_DOCUMENT, PRMED_CODE_MAQUETTE, PRMED_TYPE_GENERATION, PRMED_CODE_PROCESSUS,
    PRMED_RECTO_VERSO, PRMED_AFFICHER_AVANT_IMPRESSION, PRMED_CODE_ENTITE_SOURCE)
SELECT v.Code, v.Libelle, v.Document, v.Code, ''FUSION_RIG'', ''ALL_INSCRIPTIONS_LOT2'', v.RectoVerso, v.Avant, ''INSCRIPTION'' FROM (VALUES
    (''LOT2_CINPI_2_IMP'', ''Certificat d''''inscription'', ''Certificat d''''inscription'', 0, 1),
    (''LOT2_CDEPACT_1_IMP'', ''certificat de dépôt annexé au bordereau '', ''certificat de dépôt annexé au bordereau '', 1, 0),
    (''LOT2_ARECLAE_4_IMP'', ''lettre de rclamation sans rejet'', ''lettre de réclamation sans rejet'', 0, 0),
    (''LOT2_REQMMA_1_IMP'', ''certificat de dépôt annexé au bordereau '', ''réquisition de mention en marge'', 0, 0),
    (''LOT2_CERTI_TRANSF_WA'', ''certificat de transfert de WA'', ''certificat de transfert de WA'', 1, 0)) AS v (Code, Libelle, Document, RectoVerso, Avant)
WHERE NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION AS p WHERE p.PRMED_CODE = v.Code);

INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (3900501, ''26-REQUI'', ''Commande de pièces diverses'', 0, ''TI'', ''20250101'', ''A'', ''26-REQUI'', 2300191);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (3900605, ''16-98'', ''18-98'', ''20180228'', ''R-327'', 3);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''EFA'' AND Annee = 2025)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''EFA'', 2025, ''ALC'', 4, ''A'', 6, 1);';

-- ============================================================ LOT 52 : CE QUE LES GESTES DE PROC_CINS LISENT EN PLUS (joues apres tous les .sql)
-- Ici et non dans PROC_CINS.sql : CODE_MOTIF est cree par PROC_DCA.sql, joue apres PROC_CINS.sql. Le motif RSMPIECE, a son code Infogreffe 1 : une formalite
-- RSM ne prend que les motifs traduisibles vers Infogreffe (R_CODEMOTIF_ID_CMIFG renseigne, ULT_COMBO_CODE_MOTIF.cs:26 ; VALEUR DE BANC, comme les RSM... de la
-- copie de RIG_DEV : RSMATTAUT 15, RSMAUTRE 6...).
-- LA VILLE DU RCS : 7501 et 3801, greffes utilisables en saisie (ULT_COMBO_CODE_GREFFE.cs:9-10), aux libellés de la copie de RIG_DEV ; la table a la forme des
-- autres jeux (PROC_DEP.sql) si aucun ne l'a encore créée.
IF OBJECT_ID(N'v2.CODE_GREFFE') IS NULL
    CREATE TABLE v2.CODE_GREFFE (R_CODEGREFFE_VALEUR varchar(4) NOT NULL PRIMARY KEY, R_CODEGREFFE_TYPE_GREFFE varchar(15) NULL);
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_LIBELLE_ECRAN') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_LIBELLE_ECRAN varchar(128) NULL;
IF COL_LENGTH('v2.CODE_GREFFE', 'R_CODEGREFFE_UTILISABLE_SAISIE') IS NULL ALTER TABLE v2.CODE_GREFFE ADD R_CODEGREFFE_UTILISABLE_SAISIE bit NULL;
IF COL_LENGTH('v2.CODE_MOTIF', 'R_CODEMOTIF_ID_CMIFG') IS NULL ALTER TABLE v2.CODE_MOTIF ADD R_CODEMOTIF_ID_CMIFG int NULL;
EXEC sp_executesql N'
INSERT INTO v2.CODE_MOTIF (R_CODEMOTIF_VALEUR, R_CODEMOTIF_LIBELLE_ECRAN, R_CODEMOTIF_DEVELOPPE_EDIT, R_CODEMOTIF_UTILISABLE_SAISIE, R_CODEMOTIF_ID_CMIFG)
SELECT ''RSMPIECE'', ''Pièce manquante (RSM)'', ''Une pièce manque à la formalité'', 1, 1
WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_MOTIF WHERE R_CODEMOTIF_VALEUR = ''RSMPIECE'');
UPDATE v2.CODE_GREFFE SET R_CODEGREFFE_UTILISABLE_SAISIE = 1, R_CODEGREFFE_LIBELLE_ECRAN = ISNULL(R_CODEGREFFE_LIBELLE_ECRAN, CASE R_CODEGREFFE_VALEUR
    WHEN ''7501'' THEN ''GTAE Paris'' ELSE ''GTC Grenoble'' END) WHERE R_CODEGREFFE_VALEUR IN (''7501'', ''3801'');
INSERT INTO v2.CODE_GREFFE (R_CODEGREFFE_VALEUR, R_CODEGREFFE_LIBELLE_ECRAN, R_CODEGREFFE_UTILISABLE_SAISIE)
SELECT v.c, v.l, 1 FROM (VALUES (''7501'', ''GTAE Paris''), (''3801'', ''GTC Grenoble'')) AS v (c, l)
WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_GREFFE AS g WHERE g.R_CODEGREFFE_VALEUR = v.c);';
