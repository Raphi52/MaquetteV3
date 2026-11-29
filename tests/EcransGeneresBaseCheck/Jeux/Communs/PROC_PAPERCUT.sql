-- « File d'impression » (PROC_PAPERCUT) : la table PAPERCUT de COMMUN_RIG et les travaux d'impression dont viennent ses documents
-- (TRAVAIL_IMPRESSION), au schema commun de la base du greffe (Base\migrations\REC-001_base-commune.sql). Lot 3 du plan « Copie de
-- dev de RIG v3 enrichie » : identifiants 300 00x (les travaux de PROC_SUIVI_IMPRESSION.sql sont en 300 01x). Lues par
-- LectureCommune.FileImpressionAsync (Serveur\Recopie\LectureCommune.cs), le filtre de OPE_RECHERCHE.cs (PROC_PAPERCUT, :49-93),
-- triees par ordre d'impression puis date de creation (Papercut.cs:54). Le greffe : par le travail d'impression (la V2 passe par les
-- imprimantes du greffe, table IMPRIMANTE_WINDOWS non reprise). Lignes attendues pour le greffe 9201, controlees par
-- tests\RepriseCommuneCheck :
--   non imprimes (defaut V2)                 300005, 300001, 300004   refus : 300002 (imprime), 300003 (travail du greffe 7501)
--   tout                                     300005, 300001, 300002, 300004
--   agent banc.ecrans, non imprimes          300005, 300001           refus : 300004 (autre.agent), jumeau 300001
--   imprimante IMP-GREFFE, non imprimes      300005, 300004           refus : 300001 (IMP-ACCUEIL)
--   cree depuis la veille a 0 h              300001                   refus : 300005 (cree il y a 5 jours), 300004 (il y a 3 jours)
-- Le document de 300001 (PPC_FICHIER) : les 5 octets « %PDF- » ; 300004 n'en a pas.
IF NOT EXISTS (SELECT 1 FROM commun.Reprise WHERE TableV2 = 'PAPERCUT')
    INSERT INTO commun.Reprise (TableV2, Source, CodeGreffe, Lues, Ecrites, Issue, Detail, Auteur) VALUES
    ('PAPERCUT', N'jeu du banc', '9201', 5, 5, 'reprise', N'tests\EcransGeneresBaseCheck\Jeux\Communs\PROC_PAPERCUT.sql', N'banc');

SET IDENTITY_INSERT commun.TRAVAIL_IMPRESSION ON;
INSERT INTO commun.TRAVAIL_IMPRESSION (TRVIMPR_ID, TRVIMPR_DESCRIPTION_LOT, TRVIMPR_NOM_IMPRIMANTE, TRVIMPR_DATE_SOUMISSION,
    TRVIMPR_DATE_DEBUT_ETAPE, TRVIMPR_DATE_FIN, TRVIMPR_STATUS, TRVIMPR_NB_FICHIERS, TRVIMPR_NB_FICHIERS_RECUPERES, TRVIMPR_NB_PAGES,
    TRVIMPR_NB_FICHIERS_IMPRIMES, TRVIMPR_TIMEOUT_ETAPE, TRVIMPR_RAISON_ECHEC, TRVIMPR_MACHINE_SERVEUR, TRVIMPR_MACHINE_EMETTRICE,
    TRVIMPR_UTILISATEUR, TRVIMPR_CODE_GREFFE, TRVIMPR_TITRE, TRVIMPR_PROGRAMME_EMETTEUR, TRVIMPR_FULLTEXT) VALUES
(300001, 'Lot PaperCut du greffe 9201', 'IMP-ACCUEIL', DATEADD(hour, -40, @aujourdhui), NULL, DATEADD(hour, -39, @aujourdhui), 'ImpressionReussie',
    3, 3, 6, 3, 0, NULL, 'SRV-IMP1', 'POSTE-12', 'banc.ecrans', '9201', 'File PaperCut', 'RIG.exe', NULL),
(300002, 'Lot PaperCut du greffe 7501', 'IMP-ACCUEIL', DATEADD(hour, -30, @aujourdhui), NULL, NULL, 'Refuse',
    1, 0, 0, 0, 0, 'Imprimante inconnue', 'SRV-IMP1', 'POSTE-75', 'banc.ecrans', '7501', 'File PaperCut', 'RIG.exe', NULL);
SET IDENTITY_INSERT commun.TRAVAIL_IMPRESSION OFF;

SET IDENTITY_INSERT commun.PAPERCUT ON;
INSERT INTO commun.PAPERCUT (PPC_ID_PPC, PPC_ID_TRVIMPR, PPC_NUM_ORDRE, PPC_DATE_CREATION, PPC_UTILISATEUR, PPC_NOM_IMPRIMANTE,
    PPC_DATE_IMPRESSION, PPC_TITRE_LOT, PPC_TITRE, PPC_NB_DOCUMENTS, PPC_NB_FEUILLES, PPC_NE_PAS_IMPRIMER, PPC_FICHIER) VALUES
(300001, 300001, 1, DATEADD(hour, -10, CAST(CAST(@aujourdhui AS date) AS datetime)), 'banc.ecrans', 'IMP-ACCUEIL', NULL, 'Kbis du jour', 'Kbis 552 100 554', 1, 2, 0, 0x255044462D),
(300002, 300001, 2, DATEADD(hour, -9, CAST(CAST(@aujourdhui AS date) AS datetime)), 'banc.ecrans', 'IMP-ACCUEIL', DATEADD(hour, -8, CAST(CAST(@aujourdhui AS date) AS datetime)), 'Kbis du jour', 'Kbis 542 065 479', 1, 2, 0, NULL),
(300003, 300002, 1, DATEADD(hour, -10, CAST(CAST(@aujourdhui AS date) AS datetime)), 'banc.ecrans', 'IMP-ACCUEIL', NULL, 'Lot du greffe 7501', 'Certificat', 1, 1, 0, NULL),
(300004, 300001, 3, DATEADD(day, -3, CAST(CAST(@aujourdhui AS date) AS datetime)), 'autre.agent', 'IMP-GREFFE', NULL, 'Courriers', 'Convocation', 2, 4, 1, NULL),
(300005, 300001, 1, DATEADD(day, -5, CAST(CAST(@aujourdhui AS date) AS datetime)), 'banc.ecrans', 'IMP-GREFFE', NULL, 'Courriers', 'Relance', 1, 1, 0, NULL);
SET IDENTITY_INSERT commun.PAPERCUT OFF;
