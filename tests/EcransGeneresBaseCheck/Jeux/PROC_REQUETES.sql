-- « Requêtes métier » (PROC_REQUETES, LecteurRequetesMetier.cs et EcrivainRequetesMetier.cs) : jeu du lot 4 du plan « Copie de dev de
-- RIG v3 enrichie », identifiants 400 0xx. Joue APRES Communs\PROC_REQUETES.sql (requetes 300001-300004 du lot 3, greffe 9201 de
-- commun.Reprise) ; ajoute au catalogue COMMUN_RIG repris (schema commun) les requetes qu'il faut pour jouer « Exécuter » :
--   400001 « Affaires du banc lot 4 » : trois criteres a valeur par defaut -- deux entiers et une date « PatternDate=LastDayOfCurrentYear; »
--          (la valeur calculee d'OPE_CRITERES.cs:192-195) -- sur les affaires 2205301-2205303 du jeu PROC_GINPI.sql (dont les gestes ne
--          changent que le montant INPI, pas le libelle) : « #TOP# » y devient TOP(n) ;
--   400002 un SELECT puis un DELETE (le controle de securite de la V2 le refuse : mot-cle interdit ; un DELETE seul serait refuse avant,
--          faute de SELECT) ;
--   400003 deux instructions, DECLARE puis SELECT (la V2 l'accepte, la V3 n'execute qu'un SELECT seul) ;
--   400004 une table absente de la base de RIG v3 (SQL Server refuse le texte, gravite 16).
-- Les requetes 300003 (greffe 7501) et 300004 (desactivee) du lot 3 restent hors de l'ecran du greffe 9201 (leurs jumelles : 300002,
-- du greffe 9201, et 300001, active).
SET IDENTITY_INSERT commun.REQUETE ON;
INSERT INTO commun.REQUETE (REQ_ID_REQ, REQ_CODE_GREFFE, REQ_NOM, REQ_DOMAINE, REQ_SQL, REQ_DESCRIPTION, REQ_DESACTIVEE, REQ_DATE_CREATION,
    REQ_USER_CREATION) VALUES
(400001, NULL, 'Affaires du banc lot 4', 'BANC',
    'SELECT #TOP# AFFRE_ID_AFFRE AS [Affaire], AFFRE_LIBELLE AS [Libellé] FROM AFFAIRE WHERE AFFRE_ID_AFFRE BETWEEN @Premiere AND @Derniere AND AFFRE_DATE_CREATION <= @Jusquau ORDER BY AFFRE_ID_AFFRE',
    'Les affaires d''un intervalle de numeros, creees au plus tard a une date.', 0, DATEADD(day, -10, @aujourdhui), 'banc'),
(400002, NULL, 'Requete qui supprime (banc lot 4)', 'BANC', 'SELECT AFFRE_ID_AFFRE AS [Affaire] FROM AFFAIRE WHERE AFFRE_ID_AFFRE = 0; DELETE FROM AFFAIRE WHERE AFFRE_ID_AFFRE = 0', NULL, 0, DATEADD(day, -10, @aujourdhui), 'banc'),
(400003, NULL, 'Requete en deux instructions (banc lot 4)', 'BANC', 'DECLARE @n int = 1; SELECT @n AS [Un]', NULL, 0, DATEADD(day, -10, @aujourdhui), 'banc'),
(400004, NULL, 'Requete sur une table absente (banc lot 4)', 'BANC', 'SELECT COUNT(*) AS [Nombre] FROM TABLE_ABSENTE_DU_BANC', NULL, 0,
    DATEADD(day, -10, @aujourdhui), 'banc');
SET IDENTITY_INSERT commun.REQUETE OFF;

SET IDENTITY_INSERT commun.REQUETE_CRITERE ON;
INSERT INTO commun.REQUETE_CRITERE (REQCRIT_ID_REQCRIT, REQCRIT_REQUETE_ID, REQCRIT_NOM, REQCRIT_LIBELLE, REQCRIT_TYPE_DATA,
    REQCRIT_DEFAULT_VALUE, REQCRIT_DESCRIPTION, REQCRIT_NUM_ORDRE) VALUES
(400011, 400001, 'Premiere', 'Première affaire', 'Int', '2205301', NULL, 1),
(400012, 400001, 'Derniere', 'Dernière affaire', 'Int', '2205303', NULL, 2),
(400013, 400001, 'Jusquau', 'Créée au plus tard le', 'Date', 'PatternDate=LastDayOfCurrentYear;', NULL, 3);
SET IDENTITY_INSERT commun.REQUETE_CRITERE OFF;

-- Lot 16 du plan-0b5d53ce (04/12/2026) : les FAVORIS de l'agent (OPE_REQUETE.cs:115-159) dans v2.PARAMETRE_UTILISATEUR, la table de
-- RIG_DEV (colonnes et identite lues le 04/12/2026). L'agent du banc est l'utilisateur RIG v2 2000901 (PROC_FNIG.sql). Le favori d'un
-- autre agent (2000902) et un autre parametre de l'agent du banc (ConsoleAccueil_Fav_01) ne bougent pas (controles de PROC_REQUETES.gestes).
IF OBJECT_ID(N'v2.PARAMETRE_UTILISATEUR') IS NULL
    CREATE TABLE v2.PARAMETRE_UTILISATEUR (PRMTR_ID_PRMTR int IDENTITY(1,1) NOT NULL PRIMARY KEY, PRMTR_ID_UTLST int NULL,
        PRMTR_NOM_PARAMETRE varchar(255) NOT NULL, PRMTR_VALEUR_PARAMETRE varchar(8000) NULL);
INSERT INTO v2.PARAMETRE_UTILISATEUR (PRMTR_ID_UTLST, PRMTR_NOM_PARAMETRE, PRMTR_VALEUR_PARAMETRE) VALUES
(2000902, 'ProcRequetes_Fav_01', '300001;Requete d''un autre agent'),
(2000901, 'ConsoleAccueil_Fav_01', 'P;REQUETES;REQUETES');
