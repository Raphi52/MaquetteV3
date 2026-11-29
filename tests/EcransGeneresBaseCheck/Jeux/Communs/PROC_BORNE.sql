-- « Bornes d'accueil » (PROC_BORNE) : les tables BORNE_LOG et BORNE_LOG_PARAMETRE de COMMUN_RIG, au schema commun de la base du
-- greffe (Base\migrations\REC-001_base-commune.sql). Lot 3 du plan « Copie de dev de RIG v3 enrichie » : identifiants 300 0xx.
-- Lues par LectureCommune.JournalBornesAsync (Serveur\Recopie\LectureCommune.cs), le journal de OPE_BORNE_LOG.cs:23-30 : par essai
-- decroissant puis parametre croissant. La V2 NE FILTRE PAS par greffe (tout COMMUN_RIG) : l'essai 300002 du greffe 7501 y est.
-- Lignes attendues, controlees par tests\RepriseCommuneCheck :
--   tout (V2)                    300031, 300032, 300021, 300022, 300011, 300012
--   erreurs seules (V2)          300031, 300032, 300021, 300022     refus : l'essai 300001 (aucune valeur « erreur » / « impossible »)
--   greffe 9201 (choix V3)       300031, 300032, 300011, 300012     refus : l'essai 300002 du greffe 7501, jumeau 300001 (9201)
--   greffe 9201, erreurs seules  300031, 300032
IF NOT EXISTS (SELECT 1 FROM commun.Reprise WHERE TableV2 = 'BORNE_LOG')
    INSERT INTO commun.Reprise (TableV2, Source, CodeGreffe, Lues, Ecrites, Issue, Detail, Auteur) VALUES
    ('BORNE_LOG', N'jeu du banc', '9201', 3, 3, 'reprise', N'tests\EcransGeneresBaseCheck\Jeux\Communs\PROC_BORNE.sql', N'banc'),
    ('BORNE_LOG_PARAMETRE', N'jeu du banc', '9201', 6, 6, 'reprise', N'tests\EcransGeneresBaseCheck\Jeux\Communs\PROC_BORNE.sql', N'banc');

SET IDENTITY_INSERT commun.BORNE_LOG ON;
INSERT INTO commun.BORNE_LOG (BRNLG_ID, BRNLG_FONCTION, BRNLG_CODE_GREFFE, BRNLG_DATE_CREATION) VALUES
(300001, 'GetKbis', '9201', DATEADD(hour, -50, @aujourdhui)),
(300002, 'GetKbis', '7501', DATEADD(hour, -26, @aujourdhui)),
(300003, 'Paiement', '9201', DATEADD(hour, -2, @aujourdhui));
SET IDENTITY_INSERT commun.BORNE_LOG OFF;

SET IDENTITY_INSERT commun.BORNE_LOG_PARAMETRE ON;
INSERT INTO commun.BORNE_LOG_PARAMETRE (BRNLP_ID, BRNLP_BORNE_LOG_ID, BRNLP_NOM_PARAMETRE, BRNLP_VALEUR_PARAMETRE, BRNLP_DATE_CREATION) VALUES
(300011, 300001, 'Siren', '552100554', DATEADD(hour, -50, @aujourdhui)),
(300012, 300001, 'Retour', 'Kbis delivre', DATEADD(hour, -50, @aujourdhui)),
(300021, 300002, 'Siren', '542065479', DATEADD(hour, -26, @aujourdhui)),
(300022, 300002, 'Retour', 'Erreur : societe introuvable', DATEADD(hour, -26, @aujourdhui)),
(300031, 300003, 'Montant', '3.10', DATEADD(hour, -2, @aujourdhui)),
(300032, 300003, 'Retour', 'Paiement impossible : carte refusee', DATEADD(hour, -2, @aujourdhui));
SET IDENTITY_INSERT commun.BORNE_LOG_PARAMETRE OFF;
