-- Jeu de LecteurChangementJuge (« Changer le juge-commissaire », PROC_CHM), lot 4 du plan « RIG v3 100 % fonctionnel »
-- (plan-676a4b19). Identifiants 14xx xxx. Tables aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le
-- 26/11/2026), creees si absentes, completees sinon ; lignes par sp_executesql (les colonnes ajoutees dans le meme lot).
-- Ce jeu pose aussi les PC du lot 4, que lisent « Changer les organes » (PROC_CHORGANESENMASSE.sql), « Débiteurs multiples »
-- (PROC_DEBITEURS_MULTIPLES.sql) et « Liens entre PC » (PROC_XLIEN.sql). Numeros 1990P14xxx : ils se rangent apres les PC des
-- autres jeux dans la liste de PROC_MPC (numero decroissant), qui les montre toutes (PROC_MPC.attendu, PROC_MPC.gestes).
IF OBJECT_ID(N'v2.PREVENTION') IS NULL
    CREATE TABLE v2.PREVENTION (PREVE_ID_PREVE int NOT NULL PRIMARY KEY, PREVE_NUM_PRV varchar(10) NULL, PREVE_NOM_AFFAIRE varchar(250) NULL);
IF COL_LENGTH('v2.PREVENTION', 'PREVE_TYPE_PRV') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_TYPE_PRV varchar(5) NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_OUVERTURE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_OUVERTURE datetime NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_CLOTURE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_CLOTURE datetime NULL;

-- Les juges : J1 a remplacer (titulaire), J2 suppleant, J3 juge en fin de mission.
-- Les clients (rec.Client, REC-013 ; CLIEN_TYPE, CLIEN_STATUT, CLIEN_IS_COMPTE_PC de RIG v2) :
--   1400601 en compte (C), actif (A), compte PC, avec une adresse ; 1400602 divers (D), pas en compte PC ;
--   1400603 en compte, en sommeil (S), compte PC, avec une adresse.
EXEC sp_executesql N'
INSERT INTO jeu.JugeV2 (JUG_ID_JUG, JUG_ABREGE, JUG_CIVILITE, JUG_NOM, JUG_PRENOM) VALUES
    (1400501, ''JUN14'', ''MR'', ''JUGEUN'', ''Jean''), (1400502, ''JDE14'', ''MME'', ''JUGEDEUX'', ''Paule''), (1400503, ''JTR14'', ''MR'', ''JUGETROIS'', ''Luc'');
INSERT INTO jeu.MandataireNommeV2 (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM, MNDPC_COMPLEMENT_NOM) VALUES (1400551, ''ME'', ''MANDAUN'', ''Selarl'');
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Type, Statut, EstComptePc, EstCompteWeb) VALUES
    (1400601, ''CHMCPT'', ''1400601'', ''CLIENT EN COMPTE CHM'', ''C'', ''A'', 1, 0),
    (1400602, ''CHMDIV'', ''1400602'', ''CLIENT DIVERS CHM'', ''D'', ''A'', 0, 0),
    (1400603, ''CHMSOM'', ''1400603'', ''CLIENT EN SOMMEIL CHM'', ''C'', ''S'', 1, 0);
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, ParDefaut) VALUES (1400601, ''1 rue du banc'', 1), (1400603, ''3 rue du banc'', 1);
INSERT INTO jeu.SolutionV2 (R_CODESOLUTI_VALEUR, R_CODESOLUTI_SURVEILLANCE_RCS, R_CODESOLUTI_LIBELLE_ECRAN) VALUES (''S14'', 0, ''plan du banc'');

-- Les PC (MetierChangementJuge.cs:183-262, ChangementJugeCommissairePc.cs:191-232) :
--   1400101 hors forfait, client en compte complet : a traiter (et la PC des extensions de PROC_DEBITEURS_MULTIPLES.sql) ;
--   1400102 au forfait, client divers : a traiter (un forfait echappe aux controles du client) ;
--   1400103 exterieure : bloquee ; 1400104 hors forfait, client en sommeil : bloquee ;
--   1400105 au forfait, changement de juge en attente pour J1 : en attente ; 1400106 J1 present deux fois (JCT et JC) : bloquee ;
--   1400107 cloturee (CHM la garde, CHANGER LES ORGANES l''ecarte) ; 1400108 J1 en fin de mission : ecartee ;
--   1400109 sans client : ecartee de CHM (INNER JOIN CLIENT), gardee par CHANGER LES ORGANES ;
--   1400110 J2 suppleant seul : hors de la recherche par defaut (titulaire), trouvee en « suppléant » ;
--   1400111 hors forfait, client divers (pas en compte PC) : bloquee.
-- Une procedure a son entreprise (lot 20) : LiensDuJeu la pose, personne morale (PM), comme le debiteur sans entreprise de RIG v2.
INSERT INTO ref.Civilite (Code) SELECT ''PM'' WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = ''PM'');
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_FORFAIT_FACTURE, PRCLL_EXTERIEUR, PRCLL_ID_CLIEN,
    PRCLL_CODE_SOLUTION, PRCLL_DATE_SOLUTION, PRCLL_CODE_CLOTURE) VALUES
    (1400101, ''1990P14101'', ''CHM ALPHA'', 0, 0, 1400601, ''S14'', ''20260115'', NULL),
    (1400102, ''1990P14102'', ''CHM BETA'', 1, 0, 1400602, NULL, NULL, NULL),
    (1400103, ''1990P14103'', ''CHM GAMMA'', 1, 1, 1400602, NULL, NULL, NULL),
    (1400104, ''1990P14104'', ''CHM DELTA'', 0, 0, 1400603, NULL, NULL, NULL),
    (1400105, ''1990P14105'', ''CHM EPSILON'', 1, 0, 1400602, NULL, NULL, NULL),
    (1400106, ''1990P14106'', ''CHM ZETA'', 1, 0, 1400602, NULL, NULL, NULL),
    (1400107, ''1990P14107'', ''CHM ETA'', 1, 0, 1400602, NULL, NULL, ''CL14''),
    (1400108, ''1990P14108'', ''CHM THETA'', 1, 0, 1400602, NULL, NULL, NULL),
    (1400109, ''1990P14109'', ''CHM IOTA'', 1, 0, NULL, NULL, NULL, NULL),
    (1400110, ''1990P14110'', ''CHM KAPPA'', 1, 0, 1400602, NULL, NULL, NULL),
    (1400111, ''1990P14111'', ''CHM LAMBDA'', 0, 0, 1400602, NULL, NULL, NULL);
INSERT INTO v2.PREVENTION (PREVE_ID_PREVE, PREVE_NUM_PRV, PREVE_NOM_AFFAIRE) VALUES (1400201, ''1990V14201'', ''XLIEN PRV ALPHA'');
INSERT INTO jeu.JugeDesigneV2 (ETJCM_ID_ETJCM, ETJCM_ID_JUG, ETJCM_ID_PRCLL, ETJCM_FONCTION_PC, ETJCM_FIN_MISSION) VALUES
    (1400701, 1400501, 1400101, ''JCT'', 0), (1400702, 1400502, 1400101, ''JCS'', 0),
    (1400703, 1400501, 1400102, ''JCT'', 0), (1400704, 1400501, 1400103, ''JCT'', 0), (1400705, 1400501, 1400104, ''JCT'', 0),
    (1400706, 1400501, 1400105, ''JCT'', 0), (1400707, 1400501, 1400106, ''JCT'', 0), (1400708, 1400501, 1400106, ''JC'', 0),
    (1400709, 1400501, 1400107, ''JCT'', 0), (1400710, 1400501, 1400108, ''JCT'', 1), (1400711, 1400501, 1400109, ''JCT'', 0),
    (1400712, 1400502, 1400110, ''JCS'', 0), (1400713, 1400501, 1400111, ''JCT'', 0), (1400714, 1400503, 1400108, ''JCS'', 1);
-- Leur decision est posee plus loin (PROC_RETAUD.sql) : aucun ecran ne les relit par elle.
INSERT INTO jeu.ChangementJugeV2 (ETJCMA_ID_ETJCMA, ETJCMA_ID_DCJDC, ETJCMA_ID_PRCLL, ETJCMA_ID_JUG_A_REMPLACER, ETJCMA_ID_JUG_NOUVEAU,
    ETJCMA_TYPE_CHANGEMENT_JUGE, ETJCMA_DATE_CREATION, ETJCMA_AUTEUR_CREATION, ETJCMA_DATE_ORDOSIGN) VALUES
    (1400751, 1700703, 1400105, 1400501, 1400503, ''JCT'', ''20260301'', ''banc'', NULL),
    (1400752, 1700703, 1400102, 1400501, 1400503, ''JCT'', ''20260301'', ''banc'', ''20260302'');
INSERT INTO jeu.MandataireDesigneV2 (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION) VALUES
    (1400761, 1400551, 1400101, 1, ''MDJ'', 0), (1400762, 1400551, 1400102, 1, ''MDJ'', 1);';
