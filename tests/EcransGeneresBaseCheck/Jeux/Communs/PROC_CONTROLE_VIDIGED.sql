-- « Controle des scans » (PROC_CONTROLE_VIDIGED) : les tables CONTROLE_VIDIGED et CONTROLE_VIDIGED_EN_COURS de COMMUN_RIG, au
-- schema commun de la base du greffe (Base\migrations\REC-001_base-commune.sql). Lot 3 du plan « Copie de dev de RIG v3 enrichie » :
-- identifiants 300 0xx. Bases VidiGED : celles de RIG.TOOLS.RIGVIDIGED.eBaseVidiged (RigVidiged.cs:15). Lues par
-- LectureCommune.ControlesVidigedAsync (Serveur\Recopie\LectureCommune.cs), le filtre de GetAllControlVidigedBD
-- (ControleVidigedBD.cs:82-91) : greffe parmi ceux choisis ET base parmi celles choisies, par cle decroissante. Lignes attendues,
-- controlees par tests\RepriseCommuneCheck :
--   9201 / DEPOT                 300004, 300001        refus : 300002 (base JUDICIAIRE), 300003 (greffe 7501)
--   9201 / DEPOT + JUDICIAIRE    300004, 300002, 300001
--   9201 + 7501 / DEPOT          300004, 300003, 300001
--   aucun greffe                 rien (la V2 ne cherche pas sans greffe, :101-103)
--   en cours, 9201               300001                refus : 300002 (greffe 7501)
IF NOT EXISTS (SELECT 1 FROM commun.Reprise WHERE TableV2 = 'CONTROLE_VIDIGED')
    INSERT INTO commun.Reprise (TableV2, Source, CodeGreffe, Lues, Ecrites, Issue, Detail, Auteur) VALUES
    ('CONTROLE_VIDIGED', N'jeu du banc', '9201', 4, 4, 'reprise', N'tests\EcransGeneresBaseCheck\Jeux\Communs\PROC_CONTROLE_VIDIGED.sql', N'banc'),
    ('CONTROLE_VIDIGED_EN_COURS', N'jeu du banc', '9201', 2, 2, 'reprise', N'tests\EcransGeneresBaseCheck\Jeux\Communs\PROC_CONTROLE_VIDIGED.sql', N'banc');

SET IDENTITY_INSERT commun.CONTROLE_VIDIGED ON;
INSERT INTO commun.CONTROLE_VIDIGED (CTRVD_KEY_CTRVD, CTRVD_GUID, CTRVD_GREFFE, CTRVD_TYPE, CTRVD_CD, CTRVD_ID_CD, CTRVD_DATE,
    CTRVD_DATE_ARCHIVAGE, CTRVD_TAILLE, CTRVD_INFO) VALUES
(300001, '6F1C1E2A-0000-4000-8000-000000300001', '9201', 'DEPOT', 'CD-2026-11', 41, DATEADD(day, -3, @aujourdhui), NULL, 182044, 'PDF lisible'),
(300002, '6F1C1E2A-0000-4000-8000-000000300002', '9201', 'JUDICIAIRE', 'CD-2026-11', 42, DATEADD(day, -2, @aujourdhui), NULL, 95210, NULL),
(300003, '6F1C1E2A-0000-4000-8000-000000300003', '7501', 'DEPOT', 'CD-2026-10', 7, DATEADD(day, -2, @aujourdhui), NULL, 30111, NULL),
(300004, '6F1C1E2A-0000-4000-8000-000000300004', '9201', 'DEPOT', 'CD-2026-09', 12, DATEADD(day, -60, @aujourdhui), DATEADD(day, -30, @aujourdhui), 77001, 'Archive');
SET IDENTITY_INSERT commun.CONTROLE_VIDIGED OFF;

SET IDENTITY_INSERT commun.CONTROLE_VIDIGED_EN_COURS ON;
INSERT INTO commun.CONTROLE_VIDIGED_EN_COURS (CTRVE_ID_CTRVE, CTRVE_GUID_BASE, CTRVE_GREFFE, CTRVE_TYPE, CTRVE_ID_DERNIER_TRAITEMENT, CTRVE_INFO) VALUES
(300001, '6F1C1E2A-0000-4000-8000-000000300101', '9201', 'DEPOT', 300004, 'Dernier passage : 300004'),
(300002, '6F1C1E2A-0000-4000-8000-000000300102', '7501', 'DEPOT', NULL, NULL);
SET IDENTITY_INSERT commun.CONTROLE_VIDIGED_EN_COURS OFF;
