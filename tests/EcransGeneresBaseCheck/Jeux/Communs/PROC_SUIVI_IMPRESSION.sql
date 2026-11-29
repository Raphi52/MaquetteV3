-- « Suivi d'impression » (PROC_SUIVI_IMPRESSION) : la table TRAVAIL_IMPRESSION du service d'impression (lue par la V2 dans la base
-- commune, TravailImpressionBD.cs:256), au schema commun de la base du greffe (Base\migrations\REC-001_base-commune.sql). Lot 3 du
-- plan « Copie de dev de RIG v3 enrichie » : identifiants 300 01x, apres les travaux 300 00x de PROC_PAPERCUT.sql (joue avant, ordre
-- alphabetique) qui comptent aussi ici. Lues par LectureCommune.TravauxImpressionAsync (Serveur\Recopie\LectureCommune.cs), le
-- filtre de OPE_RECHERCHE.cs (PROC_SUIVI_IMPRESSION, :100-164), par date de soumission decroissante (OPE_RESULTAT.cs:51).
-- Lignes attendues, controlees par tests\RepriseCommuneCheck :
--   greffe 9201 (agent du greffe, :58-61)      300012, 300011, 300001, 300014   refus : 300013 et 300002 (greffe 7501)
--   tous greffes (agent d'Amitel)              300013, 300012, 300011, 300002, 300001, 300014
--   9201, en erreur                            300012                           refus : 300011 (ImpressionReussie), 300014 (AttenteImpression)
--   tous greffes, en erreur                    300013, 300012, 300002           (Refuse, ImpressionEchouee, Refuse)
--   9201, soumis depuis la veille a 0 h        300012, 300011                   refus : 300001 (il y a 40 h)
--   9201, soumis au plus tard avant-hier 23 h 59  300001, 300014                refus : 300011
--   9201, programme « Lot »                    300012                           refus : 300011 (RIG.exe)
--   9201, imprimante IMP-GREFFE                300012, 300014                   refus : 300011 (IMP-ACCUEIL)
--   9201, utilisateur banc.ecrans              300011, 300001                   refus : 300012 (autre.agent)
IF NOT EXISTS (SELECT 1 FROM commun.Reprise WHERE TableV2 = 'TRAVAIL_IMPRESSION')
    INSERT INTO commun.Reprise (TableV2, Source, CodeGreffe, Lues, Ecrites, Issue, Detail, Auteur) VALUES
    ('TRAVAIL_IMPRESSION', N'jeu du banc', '9201', 6, 6, 'reprise', N'tests\EcransGeneresBaseCheck\Jeux\Communs\PROC_SUIVI_IMPRESSION.sql', N'banc');

SET IDENTITY_INSERT commun.TRAVAIL_IMPRESSION ON;
INSERT INTO commun.TRAVAIL_IMPRESSION (TRVIMPR_ID, TRVIMPR_DESCRIPTION_LOT, TRVIMPR_NOM_IMPRIMANTE, TRVIMPR_DATE_SOUMISSION,
    TRVIMPR_DATE_DEBUT_ETAPE, TRVIMPR_DATE_FIN, TRVIMPR_STATUS, TRVIMPR_NB_FICHIERS, TRVIMPR_NB_FICHIERS_RECUPERES, TRVIMPR_NB_PAGES,
    TRVIMPR_NB_FICHIERS_IMPRIMES, TRVIMPR_TIMEOUT_ETAPE, TRVIMPR_RAISON_ECHEC, TRVIMPR_MACHINE_SERVEUR, TRVIMPR_MACHINE_EMETTRICE,
    TRVIMPR_UTILISATEUR, TRVIMPR_CODE_GREFFE, TRVIMPR_TITRE, TRVIMPR_PROGRAMME_EMETTEUR, TRVIMPR_FULLTEXT) VALUES
(300011, 'Kbis', 'IMP-ACCUEIL', DATEADD(hour, -15, CAST(CAST(@aujourdhui AS date) AS datetime)), NULL, DATEADD(hour, -15, CAST(CAST(@aujourdhui AS date) AS datetime)), 'ImpressionReussie',
    1, 1, 2, 1, 0, NULL, 'SRV-IMP1', 'POSTE-12', 'banc.ecrans', '9201', 'Kbis 552 100 554', 'RIG.exe', NULL),
(300012, 'Lot des editions du soir', 'IMP-GREFFE', DATEADD(hour, -14, CAST(CAST(@aujourdhui AS date) AS datetime)), NULL, NULL, 'ImpressionEchouee',
    12, 12, 30, 4, 1, 'Bac 2 vide', 'SRV-IMP2', 'POSTE-03', 'autre.agent', '9201', 'Lot editions', 'EditionLot.exe', NULL),
(300013, 'Lot du greffe 7501', 'IMP-75', DATEADD(hour, -13, CAST(CAST(@aujourdhui AS date) AS datetime)), NULL, NULL, 'Refuse',
    1, 0, 0, 0, 0, 'Imprimante inconnue', 'SRV-IMP1', 'POSTE-75', 'agent.7501', '7501', 'Certificat', 'RIG.exe', NULL),
(300014, 'Convocations', 'IMP-GREFFE', DATEADD(day, -3, CAST(CAST(@aujourdhui AS date) AS datetime)), NULL, NULL, 'AttenteImpression',
    5, 5, 5, 0, 0, NULL, 'SRV-IMP2', 'POSTE-03', 'autre.agent', '9201', 'Convocations', 'RIG.exe', NULL);
SET IDENTITY_INSERT commun.TRAVAIL_IMPRESSION OFF;
