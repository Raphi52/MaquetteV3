-- « Requetes metier » (PROC_REQUETES) : les tables REQUETE et REQUETE_CRITERE de COMMUN_RIG, au schema commun de la base du greffe
-- (Base\migrations\REC-001_base-commune.sql). Lot 3 du plan « Copie de dev de RIG v3 enrichie » : identifiants 300 0xx. Lues par
-- LectureCommune.RequetesAsync (Serveur\Recopie\LectureCommune.cs), le filtre de Requete.GetAllRequetes / GetRequetes /
-- GetRequetesByDomaine (Requete.cs:118-167) selon OPE_REQUETE.cs:301-303, triees par nom. Lignes attendues, controlees par
-- tests\RepriseCommuneCheck :
--   agent du greffe 9201 (actives seules)      300001, 300002          refus : 300003 (greffe 7501), 300004 (desactivee)
--   greffe 9201, desactivees comprises         300001, 300004, 300002  jumeau de 300004 (meme greffe, sans « actives seules »)
--   agent d'Amitel (tous greffes, toutes)      300001, 300004, 300002, 300003   jumeau de 300003
--   greffe 9201, domaine « bilan »             300002                  refus : 300001 (domaine RCS seul) ; casse indifferente
-- Criteres de 300002 par numero d'ordre : 300012 (DateDebut), 300011 (DateFin).
IF NOT EXISTS (SELECT 1 FROM commun.Reprise WHERE TableV2 = 'REQUETE')
    INSERT INTO commun.Reprise (TableV2, Source, CodeGreffe, Lues, Ecrites, Issue, Detail, Auteur) VALUES
    ('REQUETE', N'jeu du banc', '9201', 4, 4, 'reprise', N'tests\EcransGeneresBaseCheck\Jeux\Communs\PROC_REQUETES.sql', N'banc'),
    ('REQUETE_CRITERE', N'jeu du banc', '9201', 2, 2, 'reprise', N'tests\EcransGeneresBaseCheck\Jeux\Communs\PROC_REQUETES.sql', N'banc');

SET IDENTITY_INSERT commun.REQUETE ON;
INSERT INTO commun.REQUETE (REQ_ID_REQ, REQ_CODE_GREFFE, REQ_NOM, REQ_DOMAINE, REQ_SQL, REQ_DESCRIPTION, REQ_DESACTIVEE, REQ_DATE_CREATION,
    REQ_USER_CREATION) VALUES
(300001, NULL, 'Affaires ouvertes du jour', 'RCS', 'SELECT AFFRE_ID_AFFRE FROM AFFAIRE WHERE AFFRE_DATE_CREATION >= CAST(GETDATE() AS date)',
    'Toutes les affaires creees aujourd''hui.', 0, DATEADD(day, -400, @aujourdhui), 'support'),
(300002, '3801;9201', 'Bilans deposes', 'RCS;BILAN', 'SELECT COUNT(*) FROM DEPOT_COMPTE WHERE DPTCP_DATE_DEPOT BETWEEN @DateDebut AND @DateFin',
    'Bilans deposes sur une periode.', 0, DATEADD(day, -300, @aujourdhui), 'support'),
(300003, '7501', 'Creances PC', 'JUDICIAIRE', 'SELECT COUNT(*) FROM CREANCE', NULL, 0, DATEADD(day, -200, @aujourdhui), 'support'),
(300004, NULL, 'Ancienne requete', 'RCS', 'SELECT 1', 'Remplacee par « Affaires ouvertes du jour ».', 1, DATEADD(day, -900, @aujourdhui), NULL);
SET IDENTITY_INSERT commun.REQUETE OFF;

SET IDENTITY_INSERT commun.REQUETE_CRITERE ON;
INSERT INTO commun.REQUETE_CRITERE (REQCRIT_ID_REQCRIT, REQCRIT_REQUETE_ID, REQCRIT_NOM, REQCRIT_LIBELLE, REQCRIT_TYPE_DATA,
    REQCRIT_DEFAULT_VALUE, REQCRIT_DESCRIPTION, REQCRIT_NUM_ORDRE) VALUES
(300011, 300002, 'DateFin', 'Au', 'DATE', NULL, 'Fin de la periode', 2),
(300012, 300002, 'DateDebut', 'Du', 'DATE', NULL, 'Debut de la periode', 1);
SET IDENTITY_INSERT commun.REQUETE_CRITERE OFF;
