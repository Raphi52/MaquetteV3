-- Jeu de LecteurTiersPayeurs / EcrivainTiersPayeursExpresso (« Tiers payeurs », PROC_GESTTIERSPAYEURS), lot 21 du plan-0b5d53ce
-- (Expresso 2/6, 04/12/2026), source VB6 frmPayeurListe / frmPayeurFiche. Identifiants 24002xx (payeurs), 2400291 (ventilation),
-- 2400361 (mandataire PC), abreges « L14... ». Ce qui est retenu ou ecarte, et pourquoi : .attendu, .recherches, .gestes.
-- Les tables aux types de RIG_DEV (PAYEUR.cs, VENTILATION.cs, MANDATAIRE_PC.cs de RigBaseGreffe). Ce jeu est joue APRES PROC_DCA.sql et
-- PROC_DEP.sql (ordre ordinal des fichiers) : ceux-ci creent FACTURE et ajoutent FACTU_ID_PYEUR. Ce jeu ajoute a PAYEUR les colonnes qui
-- lui manquent et des DEFAULT sur ses colonnes NOT NULL, cree VENTILATION (la definition exacte de PROC_JCAISSE.sql : celui-ci ne la
-- recrée pas), et garde chaque colonne du mandataire PC qu'il insere (un jeu precedent peut ne pas les avoir ajoutees).
IF OBJECT_ID(N'v2.PAYEUR') IS NULL
    CREATE TABLE v2.PAYEUR (PYEUR_ID_PYEUR int NOT NULL PRIMARY KEY, PYEUR_LIBELLE varchar(100) NULL, PYEUR_IS_PRINCIPAL bit NOT NULL);
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_ABREGE') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_ABREGE varchar(10) NOT NULL CONSTRAINT DF_L14_PYEUR_ABREGE DEFAULT ('');
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_LIGNE_ADRESSE') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_LIGNE_ADRESSE varchar(255) NULL;
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_SUITE_ADRESSE') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_SUITE_ADRESSE varchar(255) NULL;
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_CODE_POSTAL') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_CODE_POSTAL varchar(32) NULL;
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_LOCALITE_POSTALE') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_LOCALITE_POSTALE varchar(255) NULL;
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_EMAIL') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_EMAIL varchar(255) NULL;
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_ID_MNDPC') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_ID_MNDPC int NULL;
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_IS_ACTIF') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_IS_ACTIF bit NOT NULL CONSTRAINT DF_L14_PYEUR_ACTIF DEFAULT (1);
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_DATE_CREATION') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_DATE_CREATION datetime NOT NULL CONSTRAINT DF_L14_PYEUR_DATE DEFAULT ('20000101');
IF OBJECT_ID(N'v2.VENTILATION') IS NULL
    CREATE TABLE v2.VENTILATION (VENTI_ID_VENTI int NOT NULL PRIMARY KEY, VENTI_ID_PYEUR int NULL, VENTI_ID_ENCMT int NULL,
        VENTI_ID_AFFRE int NULL, VENTI_ID_CLIEN int NULL, VENTI_MONTANT money NOT NULL, VENTI_DATE_VENTILATION datetime NULL);

-- fix-ok: cause mesuree au banc du 04/12/2026 : « Invalid column name 'MNDPC_ABREGE' » au jeu PROC_GESTTIERSPAYEURS.sql. Un INSERT qui
-- nomme une colonne ajoutee par un ALTER TABLE du MEME lot SQL echoue a la compilation du lot (la colonne n'existe pas encore) : les
-- insertions qui suivent un ALTER passent donc dans EXEC sp_executesql, comme celle des payeurs (et comme les jeux voisins). MANDATAIRE_PC
-- n'a son abrege qu'au jeu PROC_NPC.sql, joue apres celui-ci (ordre ordinal, Program.cs:466-467) : ce jeu cree les colonnes qu'il insere.
-- Le mandataire PC rattache au payeur L14F : MANDATAIRE_PC (civilite, nom, abrege, actif), colonnes gardees si un jeu precedent les a.
IF OBJECT_ID(N'v2.MANDATAIRE_PC') IS NULL
    CREATE TABLE v2.MANDATAIRE_PC (MNDPC_ID_MNDPC int NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.MANDATAIRE_PC', 'MNDPC_CIVILITE') IS NULL ALTER TABLE v2.MANDATAIRE_PC ADD MNDPC_CIVILITE varchar(4) NULL;
IF COL_LENGTH('v2.MANDATAIRE_PC', 'MNDPC_NOM') IS NULL ALTER TABLE v2.MANDATAIRE_PC ADD MNDPC_NOM varchar(255) NULL;
IF COL_LENGTH('v2.MANDATAIRE_PC', 'MNDPC_ABREGE') IS NULL ALTER TABLE v2.MANDATAIRE_PC ADD MNDPC_ABREGE varchar(16) NULL;
IF COL_LENGTH('v2.MANDATAIRE_PC', 'MNDPC_ACTIF') IS NULL ALTER TABLE v2.MANDATAIRE_PC ADD MNDPC_ACTIF bit NOT NULL CONSTRAINT DF_L21_MNDPC_ACTIF DEFAULT (1);
-- La facture du payeur L14G (FACTU_ID_PYEUR, ajoute par PROC_DEP.sql) : sa suppression est refusee (frmPayeurListe.frm:247).
IF COL_LENGTH('v2.FACTURE', 'FACTU_ID_PYEUR') IS NULL ALTER TABLE v2.FACTURE ADD FACTU_ID_PYEUR int NULL;

EXEC sp_executesql N'
-- Payeurs : colonnes de la fiche VB6 (PYEUR_ABREGE, PYEUR_LIBELLE, adresse, CP, ville, courriel, mandataire PC) ; PYEUR_IS_ACTIF
-- n est pas saisi par la fiche VB6 : il vaut 1 (DEFAULT).
INSERT INTO v2.PAYEUR (PYEUR_ID_PYEUR, PYEUR_ABREGE, PYEUR_LIBELLE, PYEUR_LIGNE_ADRESSE, PYEUR_CODE_POSTAL, PYEUR_LOCALITE_POSTALE, PYEUR_EMAIL,
    PYEUR_ID_MNDPC, PYEUR_IS_PRINCIPAL, PYEUR_IS_ACTIF, PYEUR_DATE_CREATION) VALUES
    -- principal, adresse complete : « Enregistré »
    (2400201, ''L14A'', ''TIERS BANC ALPHA'', ''1 rue du Banc'', ''75001'', ''Paris'', ''alpha@exemple.test'', NULL, 1, 1, ''20240101''),
    -- ni code postal ni ville : « Adresse à compléter » ; une ventilation le cite (ci-dessous) : sa suppression est refusee
    (2400202, ''L14B'', ''TIERS BANC BETA'', NULL, NULL, NULL, NULL, NULL, 1, 1, ''20240101''),
    -- sans designation : « Sans désignation » ; l''abrege tient lieu de nom
    (2400203, ''L14C'', NULL, NULL, ''69001'', ''Lyon'', NULL, NULL, 1, 1, ''20240101''),
    -- principal, rien ne le lie : sa suppression est permise
    (2400204, ''L14D'', ''TIERS BANC SUPPRIMABLE'', NULL, ''13001'', ''Marseille'', NULL, NULL, 1, 1, ''20240101''),
    -- ECARTE : non principal (un payeur de procedure collective, Payeur.cs:191) : la liste VB6 ne le montre pas (frmPayeurListe.frm:161)
    (2400205, ''L14E'', ''TIERS BANC PC'', NULL, ''75001'', ''Paris'', NULL, NULL, 0, 1, ''20240101''),
    -- l''abrege reserve TPG : verrouille dans la fiche VB6 (frmPayeurFiche.frm:407), non supprimable (frmPayeurListe.frm:210)
    (2400206, ''TPG'', ''TRESOR PUBLIC BANC'', NULL, ''75001'', ''Paris'', NULL, NULL, 1, 1, ''20240101''),
    -- rattache au mandataire PC L14MND (2400361)
    (2400207, ''L14F'', ''TIERS BANC MANDATE'', NULL, ''75008'', ''Paris'', NULL, 2400361, 1, 1, ''20240101''),
    -- une facture le cite (ci-dessus) : sa suppression est refusee (frmPayeurListe.frm:247)
    (2400208, ''L14G'', ''TIERS BANC FACTURE'', NULL, ''75009'', ''Paris'', NULL, NULL, 1, 1, ''20240101'');
-- La ventilation du payeur L14B, rattachee a aucun encaissement ni affaire : aucun autre ecran ne la lit (ils la cherchent par
-- encaissement ou par affaire).
INSERT INTO v2.MANDATAIRE_PC (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM, MNDPC_ABREGE, MNDPC_ACTIF) VALUES (2400361, ''M'', ''MANDATAIRE BANC'', ''L14MND'', 1);
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_ID_PYEUR) VALUES (''F14G0001'', ''D14G0001'', 2400208);
INSERT INTO v2.VENTILATION (VENTI_ID_VENTI, VENTI_ID_PYEUR, VENTI_ID_ENCMT, VENTI_MONTANT) VALUES (2400291, 2400202, 2400999, 10);';
