-- « Impression légale » (LecteurImpressionLegale, EcrivainImpressionLegale), lot 10 du plan « RIG v3 100 % fonctionnel » (plan-676a4b19).
-- Identifiants 2 000 7xx, roles 2026IL207xx (instances CX sans code affaire), audiences de juin 1990 : hors des fenetres des autres ecrans
-- d'audience ; la recherche par leur date les choisit (PROC_IMPLEG.recherches). Ce qui est retenu ou ecarte : PROC_IMPLEG.attendu.
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ETAT_REDACTION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ETAT_REDACTION varchar(1) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ETAT_DIFFUSION') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ETAT_DIFFUSION varchar(1) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ETAT_STABILITE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ETAT_STABILITE varchar(1) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_NUM_REPERTOIRE') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_NUM_REPERTOIRE varchar(10) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_APPAF_PRONONCER') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_APPAF_PRONONCER int NULL;
IF OBJECT_ID(N'v2.MESURE') IS NULL
    CREATE TABLE v2.MESURE (MSINS_ID_MSINS int NOT NULL PRIMARY KEY, MSINS_ID_INSTN int NOT NULL, MSINS_ID_DCJDC int NOT NULL, MSINS_NUM_MESURE varchar(11) NULL);
IF COL_LENGTH('v2.MESURE', 'MSINS_DATE_OUVERTURE') IS NULL ALTER TABLE v2.MESURE ADD MSINS_DATE_OUVERTURE datetime NULL;

-- Les types : avec une expertise liee (EXP) ou sans. Le compteur JMEXP de l'annee 1990 (les decisions sont de 1990), s'il manque.
EXEC sp_executesql N'
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_TYPE_MESURE_LIE) VALUES
    (''ILEXP20'', ''Désignation d''''expert du banc'', ''EXP''), (''ILSANS20'', ''Jugement du banc lot 10'', NULL);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''JMEXP'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JMEXP'', 1990, ''ALC'', 4, ''X'', 5, 1);';

-- L'audience 2000701 (11/06/1990) : 2000701 minute editee avec expertise sans numero, 2000702 impression legale faite et non diffusable,
-- 2000703 brouillon (etat 1 : ecartee), 2000704 sans prononce (ecartee : pas d'appel du prononce). L'audience 2000702 (12/06/1990) :
-- 2000705 minute editee.
EXEC sp_executesql N'
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, DateAudience, Heure, EstAudience, TypeAudience) VALUES (2000701, ''1990-06-11'', ''10:00'', 1, ''AUD''), (2000702, ''1990-06-12'', ''10:00'', 1, ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE) VALUES
    (2000701, ''2026IL20701'', ''IMPLEG A'', ''CX''), (2000702, ''2026IL20702'', ''IMPLEG B'', ''CX''), (2000703, ''2026IL20703'', ''IMPLEG C'', ''CX''),
    (2000704, ''2026IL20704'', ''IMPLEG D'', ''CX''), (2000705, ''2026IL20705'', ''IMPLEG E'', ''CX'');
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement) VALUES
    (2000701, 2000701, 1, 2000701, ''''), (2000702, 2000702, 2, 2000701, ''''), (2000703, 2000703, 3, 2000701, ''''), (2000704, 2000704, 4, 2000701, ''''), (2000705, 2000705, 1, 2000702, ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_ETAT_REDACTION,
                                    DCJDC_ETAT_DIFFUSION, DCJDC_ETAT_STABILITE, DCJDC_NUM_REPERTOIRE, DCJDC_ID_APPAF_PRONONCER) VALUES
    (2000701, 2000701, 1, ''1990-06-11'', ''1990-06-11'', ''ILEXP20'', ''3'', ''3'', ''2'', ''9016200001'', 2000701),
    (2000702, 2000702, 1, ''1990-06-11'', ''1990-06-11'', ''ILSANS20'', ''4'', ''1'', ''2'', ''9016200002'', 2000702),
    (2000703, 2000703, 1, ''1990-06-11'', NULL, ''ILSANS20'', ''1'', ''1'', ''1'', NULL, 2000703),
    (2000704, 2000704, 1, ''1990-06-11'', ''1990-06-11'', ''ILSANS20'', ''3'', ''3'', ''2'', ''9016200004'', NULL),
    (2000705, 2000705, 1, ''1990-06-12'', ''1990-06-12'', ''ILSANS20'', ''3'', ''3'', ''2'', ''9016300001'', 2000705);
INSERT INTO v2.MESURE (MSINS_ID_MSINS, MSINS_ID_INSTN, MSINS_ID_DCJDC, MSINS_NUM_MESURE) VALUES (2000701, 2000701, 2000701, NULL);';

-- La liste sans recherche (la fenetre de RIG v2, J-3 a J+3) : l'audience 2000703, la veille du jour du banc (hors de la fenetre [J+1 ; J+15] de « Composition », PROC_COMPO), et sa decision 2000706
-- (minute editee). L'appel n'a pas de type de classement : le retour d'audience ne le lit pas.
EXEC sp_executesql N'
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, DateAudience, Heure, EstAudience, TypeAudience) VALUES (2000703, DATEADD(day, -1, @aujourdhui), ''11:00'', 1, ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE) VALUES (2000706, ''2026IL20706'', ''IMPLEG F'', ''CX'');
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement) VALUES (2000706, 2000706, 1, 2000703, ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_ETAT_REDACTION,
                                    DCJDC_ETAT_DIFFUSION, DCJDC_ETAT_STABILITE, DCJDC_NUM_REPERTOIRE, DCJDC_ID_APPAF_PRONONCER)
VALUES (2000706, 2000706, 1, DATEADD(day, -1, @aujourdhui), DATEADD(day, -1, @aujourdhui), ''ILSANS20'', ''3'', ''3'', ''2'', ''9016400001'', 2000706);',
N'@aujourdhui datetime', @aujourdhui;
