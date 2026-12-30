-- « Rédaction en masse » (LecteurRedactionEnMasse, EcrivainRedactionEnMasse), lot 10 du plan « RIG v3 100 % fonctionnel » (plan-676a4b19).
-- Identifiants 2 000 8xx, roles 2026RM208xx (instances CX sans code affaire), audience du 18/07/1990 : hors des fenetres des autres ecrans
-- d'audience ; la recherche par sa date la choisit (PROC_REDA_MASSE.recherches). Ce qui est retenu ou ecarte : PROC_REDA_MASSE.attendu.
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_CAT_DECISION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_CAT_DECISION varchar(1) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_APPAF_DELIBERER') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_APPAF_DELIBERER int NULL;
IF OBJECT_ID(N'v2.ETAT_REDACTION') IS NULL
    CREATE TABLE v2.ETAT_REDACTION (R_ETATREDACT_VALEUR varchar(1) NOT NULL PRIMARY KEY, R_ETATREDACT_LIBELLE_ECRAN varchar(100) NOT NULL);

-- Les etats de redaction (ETAT_REDACTION de RIG_DEV), un type a minute (JGRMX, un compteur par jour), un type sans serie, un type « avec
-- redaction » pour la decision sans prononce.
EXEC sp_executesql N'
INSERT INTO v2.ETAT_REDACTION (R_ETATREDACT_VALEUR, R_ETATREDACT_LIBELLE_ECRAN)
SELECT v, l FROM (VALUES (''0'', ''à créer''), (''1'', ''brouillon''), (''2'', ''projet en révision''), (''3'', ''projet révisé à rendre''),
    (''4'', ''jugement rendu avant signature''), (''5'', ''jugement rendu et signé'')) AS x (v, l)
WHERE NOT EXISTS (SELECT 1 FROM v2.ETAT_REDACTION AS e WHERE e.R_ETATREDACT_VALEUR = x.v);
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_DECISION_AVEC_REDACTION) VALUES
    (''RMJUG20'', ''Jugement rédigé du banc'', ''JGRMX'', 0), (''RMSANS20'', ''Jugement sans série du banc'', NULL, 0),
    (''RMAVEC20'', ''Ordonnance avec rédaction du banc'', ''JGRMX'', 1);
INSERT INTO num.Compteur (Type, Annee, Jour, Structure, CodageAnnee, TailleChrono, Debut) VALUES (''JGRMX'', 1990, 1, ''AQC'', 2, 5, 1);';

-- L'audience 2000801 (18/07/1990, quantieme 199), appels 1 a 8 ; l'appel 9 (instance 2000801) porte le delibere. 2000801 brouillon
-- (validable), 2000802 en revision SANS document REDA (refus : modele), 2000803 a creer (refus : generation), 2000804 minute validee (etat
-- 3), 2000805 et 2000806 prononcees au MEME appel (ecartees : « 1 seul prononcé »), 2000807 ordonnance de l'instance de l'appel 6, sans
-- prononce, type « avec rédaction » (retenue), 2000808 en revision sans delibere (refus), 2000809 brouillon d'un type sans serie (refus).
EXEC sp_executesql N'
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, DateAudience, Heure, EstAudience, TypeAudience) VALUES (2000801, ''1990-07-18'', ''09:30'', 1, ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE)
SELECT n, ''2026RM2'' + RIGHT(CONVERT(varchar(7), n), 4), ''REDA '' + CHAR(64 + n - 2000800), ''CX'' FROM (VALUES (2000801), (2000802), (2000803), (2000804),
    (2000805), (2000806), (2000808), (2000809)) AS x (n);
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, NumeroAppel, TypeClassement) VALUES
    (2000801, 2000801, 1, 2000801, ''1'', ''''), (2000802, 2000802, 2, 2000801, ''2'', ''''), (2000803, 2000803, 3, 2000801, ''3'', ''''), (2000804, 2000804, 4, 2000801, ''4'', ''''),
    (2000805, 2000805, 5, 2000801, ''5'', ''''), (2000806, 2000806, 6, 2000801, ''6'', ''''), (2000808, 2000808, 7, 2000801, ''7'', ''''), (2000809, 2000809, 8, 2000801, ''8'', ''''),
    (2000810, 2000801, 9, 2000801, ''9'', ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_ETAT_REDACTION,
                                    DCJDC_CAT_DECISION, DCJDC_NUM_REPERTOIRE, DCJDC_ID_APPAF_PRONONCER, DCJDC_ID_APPAF_DELIBERER) VALUES
    (2000801, 2000801, 1, ''1990-07-01'', NULL, ''RMJUG20'', ''1'', ''J'', NULL, 2000801, 2000810),
    (2000802, 2000802, 1, ''1990-07-01'', NULL, ''RMJUG20'', ''2'', ''J'', NULL, 2000802, 2000810),
    (2000803, 2000803, 1, ''1990-07-01'', NULL, ''RMJUG20'', ''0'', ''J'', NULL, 2000803, 2000810),
    (2000804, 2000804, 1, ''1990-07-18'', ''1990-07-18'', ''RMJUG20'', ''3'', ''J'', ''9019900001'', 2000804, 2000810),
    (2000805, 2000805, 1, ''1990-07-01'', NULL, ''RMJUG20'', ''1'', ''J'', NULL, 2000805, 2000810),
    (2000806, 2000805, 2, ''1990-07-01'', NULL, ''RMJUG20'', ''1'', ''J'', NULL, 2000805, 2000810),
    (2000807, 2000806, 1, ''1990-07-01'', NULL, ''RMAVEC20'', ''1'', ''O'', NULL, NULL, 2000810),
    (2000808, 2000808, 1, ''1990-07-01'', NULL, ''RMJUG20'', ''2'', ''J'', NULL, 2000808, NULL),
    (2000809, 2000809, 1, ''1990-07-01'', NULL, ''RMSANS20'', ''1'', ''J'', NULL, 2000809, 2000810);
INSERT INTO v2.DOCUMENT_DOSSIER (DCMDS_ID_DCMDS, DCMDS_CODE_ENTITE, DCMDS_VALEUR_ID_METIER, DCMDS_CODE_MODELE_DOCUMENT)
SELECT n, ''REDA_DECI_JUD'', n, ''MODRM20'' FROM (VALUES (2000801), (2000803), (2000804), (2000807), (2000808), (2000809)) AS x (n);';

-- La liste sans recherche (la fenetre du retour d'audience, J-10 a J : INTERV_AUD_DATE_MIN_RETAUD = 10, PROC_RETAUD.sql) : l'audience
-- 2000802, neuf jours avant le jour du banc, et sa decision 2000810 (brouillon, avec son document REDA : hors de « Signature
-- électronique »). L'appel n'a pas de type de classement : le retour d'audience ne le lit pas.
EXEC sp_executesql N'
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, DateAudience, Heure, EstAudience, TypeAudience) VALUES (2000802, DATEADD(day, -9, @aujourdhui), ''09:30'', 1, ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE) VALUES (2000810, ''2026RM20810'', ''REDA J'', ''CX'');
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, NumeroAppel, TypeClassement) VALUES (2000811, 2000810, 1, 2000802, ''1'', ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_ETAT_REDACTION,
                                    DCJDC_CAT_DECISION, DCJDC_NUM_REPERTOIRE, DCJDC_ID_APPAF_PRONONCER, DCJDC_ID_APPAF_DELIBERER)
VALUES (2000810, 2000810, 1, DATEADD(day, -9, @aujourdhui), NULL, ''RMJUG20'', ''1'', ''J'', NULL, 2000811, 2000811);
INSERT INTO v2.DOCUMENT_DOSSIER (DCMDS_ID_DCMDS, DCMDS_CODE_ENTITE, DCMDS_VALEUR_ID_METIER, DCMDS_CODE_MODELE_DOCUMENT) VALUES (2000810, ''REDA_DECI_JUD'', 2000810, ''MODRM20'');',
N'@aujourdhui datetime', @aujourdhui;

-- Lot 10 du plan-0b5d53ce (03/12/2026) : la LIBERATION d'une minute deja attribuee et l'EVENEMENT DE PROCEDURE du type de decision
-- (DocumentREDA._RestituerMinutes :1624-1673, _AttribuerNumeroMinute :1720-1736). Colonnes aux types de RIG_DEV, s'il manque.

-- 2000812 (role 2026RM20812, appel 10 de l'audience du 18/07/1990) : en revision, d'un type a evenement (RMEP20), avec la minute
-- 9019800001 deja attribuee le 17/07/1990 (quantieme 198 : son compteur a deja donne le chrono 1) et l'evenement RMEP20 de ce jour.
-- Sa validation libere la minute et l'evenement, puis donne 9019900002 (le 18/07/1990, apres 9019900001 de 2000801) et cree
-- l'evenement du 18/07/1990 (PROC_REDA_MASSE.gestes).
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_DEPOT, R_CODEEVEPRO_SYNONYME)
VALUES (''RMEP20'', ''Jugement rédigé du banc'', ''D'', 0, ''RMEP'');
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_DECISION_AVEC_REDACTION, R_TYPEDECISI_CODE_EVE_PRO)
VALUES (''RMEVE20'', ''Jugement à événement du banc'', ''JGRMX'', 0, ''RMEP20'');
INSERT INTO num.Compteur (Type, Annee, Jour, Structure, CodageAnnee, TailleChrono, Debut, Chrono) VALUES (''JGRMX'', 1990, 198, ''AQC'', 2, 5, 1, 1);
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE) VALUES (2000812, ''2026RM20812'', ''REDA L'', ''CX'');
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, NumeroAppel, TypeClassement) VALUES (2000812, 2000812, 10, 2000801, ''10'', ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_ETAT_REDACTION,
                                    DCJDC_CAT_DECISION, DCJDC_NUM_REPERTOIRE, DCJDC_ID_APPAF_PRONONCER, DCJDC_ID_APPAF_DELIBERER)
VALUES (2000812, 2000812, 1, ''1990-07-17'', ''1990-07-17'', ''RMEVE20'', ''2'', ''J'', ''9019800001'', 2000812, 2000812);
INSERT INTO v2.DOCUMENT_DOSSIER (DCMDS_ID_DCMDS, DCMDS_CODE_ENTITE, DCMDS_VALEUR_ID_METIER, DCMDS_CODE_MODELE_DOCUMENT) VALUES (2000812, ''REDA_DECI_JUD'', 2000812, ''MODRM20'');
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE, EVNPR_TEXTE)
VALUES (2000812, 2000812, 1, ''RMEP20'', ''1990-07-17'', 1, 0, ''Le 17/07/1990, D'');';

-- Lot 50 du plan-0b5d53ce (12/12/2026) : « Générer la décision » (la case « Génération décision », PROC_REDA_MASSE.cs:241-256 ;
-- REDAGenererDoc.CreateDocument, REDAGenererDoc.cs:210-233). Colonnes et tables aux types de RIG_DEV, s'il manque. L'audience 2000813
-- (19/07/1990) est a part : la recherche du 18/07/1990 (PROC_REDA_MASSE.recherches) ne change pas ; les types sont « avec rédaction » : hors
-- de la liste de « Signature électronique » (LecteurSignatureElectronique.cs:130). 2000813 a creer d'un type a modele
-- par defaut (MODRM20, actif) ; 2000814 a creer d'un type sans modele (RMNOMOD20) ; 2000815 et 2000816 a creer, leur document DEJA PRODUIT par le
-- moteur (DCMDS_NUM_DOCUMENT_0 et _1) ; 2000817 a creer, son document en erreur (derniere erreur active) ; 2000818 a creer sans delibere.
IF COL_LENGTH('v2.DOCUMENT_DOSSIER', 'DCMDS_NUM_DOCUMENT_0') IS NULL ALTER TABLE v2.DOCUMENT_DOSSIER ADD DCMDS_NUM_DOCUMENT_0 varchar(40) NULL;
IF COL_LENGTH('v2.DOCUMENT_DOSSIER', 'DCMDS_NUM_DOCUMENT_1') IS NULL ALTER TABLE v2.DOCUMENT_DOSSIER ADD DCMDS_NUM_DOCUMENT_1 varchar(40) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ETAT_DIFFUSION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ETAT_DIFFUSION varchar(1) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ETAT_STABILITE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ETAT_STABILITE varchar(1) NULL;
IF OBJECT_ID(N'v2.MODELE_DOCUMENT') IS NULL
    CREATE TABLE v2.MODELE_DOCUMENT (MDDCM_CODE_MODELE_DOCUMENT varchar(30) NOT NULL PRIMARY KEY, MDDCM_LIBELLE varchar(70) NOT NULL,
        MDDCM_TYPE_MODELE_DOCUMENT varchar(10) NULL, MDDCM_ACTIF bit NOT NULL);
IF OBJECT_ID(N'v2.DOCUMENT_DOSSIER_ERREUR') IS NULL
    CREATE TABLE v2.DOCUMENT_DOSSIER_ERREUR (DCDERR_ID_DCDERR int NOT NULL PRIMARY KEY, DCDERR_DERNIERE_ERREUR_ACTIVE bit NOT NULL,
        DCDERR_DATE_ERREUR datetime NOT NULL, DCDERR_ID_DCMDS int NOT NULL, DCDERR_SERVEUR varchar(50) NULL, DCDERR_CLASSE varchar(100) NULL,
        DCDERR_FONCTION varchar(100) NULL, DCDERR_MACRO varchar(100) NULL, DCDERR_ERREUR varchar(max) NULL);
EXEC sp_executesql N'
INSERT INTO v2.MODELE_DOCUMENT (MDDCM_CODE_MODELE_DOCUMENT, MDDCM_LIBELLE, MDDCM_TYPE_MODELE_DOCUMENT, MDDCM_ACTIF)
SELECT c, l, ''CX'', a FROM (VALUES (''MODRM20'', ''Jugement rédigé du banc'', 1), (''MODRM2X'', ''Modèle retiré du banc'', 0)) AS x (c, l, a)
WHERE NOT EXISTS (SELECT 1 FROM v2.MODELE_DOCUMENT AS m WHERE m.MDDCM_CODE_MODELE_DOCUMENT = x.c);
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_DECISION_AVEC_REDACTION,
                              R_TYPEDECISI_CODE_MODELE_DOC) VALUES (''RMGEN20'', ''Jugement à modèle du banc'', ''JGRMX'', 1, ''MODRM20''),
    (''RMNOMOD20'', ''Jugement sans modèle du banc'', ''JGRMX'', 1, NULL);
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, DateAudience, Heure, EstAudience, TypeAudience) VALUES (2000813, ''1990-07-19'', ''09:30'', 1, ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE)
SELECT n, ''2026RM2'' + RIGHT(CONVERT(varchar(7), n), 4), ''REDA GEN '' + CHAR(64 + n - 2000812), ''CX''
FROM (VALUES (2000813), (2000814), (2000815), (2000816), (2000817), (2000818)) AS x (n);
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, NumeroAppel, TypeClassement)
SELECT n, n, n - 2000812, 2000813, CONVERT(varchar(5), n - 2000812), '''' FROM (VALUES (2000813), (2000814), (2000815), (2000816), (2000817), (2000818)) AS x (n); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_ETAT_REDACTION,
                                    DCJDC_CAT_DECISION, DCJDC_NUM_REPERTOIRE, DCJDC_ID_APPAF_PRONONCER, DCJDC_ID_APPAF_DELIBERER, DCJDC_ETAT_DIFFUSION, DCJDC_ETAT_STABILITE) VALUES
    (2000813, 2000813, 1, ''1990-07-01'', NULL, ''RMGEN20'', ''0'', ''J'', NULL, 2000813, 2000813, ''0'', ''0''),
    (2000814, 2000814, 1, ''1990-07-01'', NULL, ''RMNOMOD20'', ''0'', ''J'', NULL, 2000814, 2000814, ''0'', ''0''),
    (2000815, 2000815, 1, ''1990-07-01'', NULL, ''RMGEN20'', ''0'', ''J'', NULL, 2000815, 2000815, ''0'', ''0''),
    (2000816, 2000816, 1, ''1990-07-01'', NULL, ''RMGEN20'', ''0'', ''J'', NULL, 2000816, 2000816, ''0'', ''0''),
    (2000817, 2000817, 1, ''1990-07-01'', NULL, ''RMGEN20'', ''0'', ''J'', NULL, 2000817, 2000817, ''0'', ''0''),
    (2000818, 2000818, 1, ''1990-07-01'', NULL, ''RMGEN20'', ''0'', ''J'', NULL, 2000818, NULL, ''0'', ''0'');
INSERT INTO v2.DOCUMENT_DOSSIER (DCMDS_ID_DCMDS, DCMDS_CODE_ENTITE, DCMDS_VALEUR_ID_METIER, DCMDS_CODE_MODELE_DOCUMENT, DCMDS_NUM_DOCUMENT_0, DCMDS_NUM_DOCUMENT_1)
VALUES (2000815, ''REDA_DECI_JUD'', 2000815, ''MODRM20'', ''2000815-0'', ''2000815-1''), (2000816, ''REDA_DECI_JUD'', 2000816, ''MODRM20'', ''2000816-0'', ''2000816-1''),
       (2000817, ''REDA_DECI_JUD'', 2000817, ''MODRM20'', NULL, NULL);
INSERT INTO v2.DOCUMENT_DOSSIER_ERREUR (DCDERR_ID_DCDERR, DCDERR_DERNIERE_ERREUR_ACTIVE, DCDERR_DATE_ERREUR, DCDERR_ID_DCMDS, DCDERR_CLASSE, DCDERR_FONCTION,
                                        DCDERR_MACRO, DCDERR_ERREUR)
VALUES (2000817, 1, ''1990-07-19 10:00'', 2000817, ''REDAGenererDoc'', ''CreateDocument'', ''AutoOpen'', ''Maquette introuvable'');';
