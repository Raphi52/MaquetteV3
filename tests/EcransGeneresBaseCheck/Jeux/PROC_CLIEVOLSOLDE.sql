-- fix-ok: pansement temporaire — cause reelle : PROC_CLIETIQUETTE.attendu compare la liste COMPLETE a l'ouverture (33 lignes, tous les jeux).
-- Mesure le 04/12/2026 : EVO01 et EVO03 en statut « A » donnent 35 lignes et un ECHEC de PROC_CLIETIQUETTE (sortie du banc, exit 1).
-- Passes en « S » (sommeil) pour ne pas casser ce test seul ; la VB6 de l'evolution ne filtre pas le statut (frmClientEvolSolde.frm:192-206),
-- donc le calcul ne change pas.
-- Jeu de LecteurEvolutionSoldeClients (« Evolution du CA des clients », PROC_CLIEVOLSOLDE), lot 21 du plan-0b5d53ce (Expresso 2/6, 04/12/2026).
-- Source VB6 : frmClientEvolSolde.frm (cmdImprimer_Click :171-249 : SUM(ARTUT_MONTANT_TTC) par client, annee, mois ; populations :195-201).
-- Identifiants 2131201-2131203 (clients, abreges « EVO.. »), 2131401-2131409 (articles). Types : RIG_DEV (comme JeuComptable.cs).
-- Le jeu ajoute ses colonnes qui manquent (ARTUT_CODE_ARTICLE, la date, le TTC) : une table creee par un autre jeu peut etre plus etroite.
-- Attendu : standard EVO01 janvier (100 + 50) et EVO03 fevrier (45) ; les articles WEB et sans code de EVO01 n'entrent pas (quirk VB6, nommee) ;
-- PC : EVO02 janvier (300) ; WEB : tout client avec un article WEB, fevrier (EVO01 200, EVO03 80). Hors periode : 2025-12-31 et 2026-03-02.

IF OBJECT_ID(N'v2.ARTICLE_UTILISE') IS NULL
    CREATE TABLE v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT int NOT NULL PRIMARY KEY, ARTUT_MONTANT_TTC money NULL);
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_CODE_ARTICLE') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_CODE_ARTICLE varchar(32) NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_DATE_CREATION') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_DATE_CREATION datetime NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_ID_CLIEN') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_ID_CLIEN int NULL;
IF COL_LENGTH('v2.ARTICLE_UTILISE', 'ARTUT_MONTANT_TTC') IS NULL ALTER TABLE v2.ARTICLE_UTILISE ADD ARTUT_MONTANT_TTC money NULL;

EXEC sp_executesql N'
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Type, Statut, Groupe, EstComptePc, EstCompteWeb) VALUES
    (2131201, ''EVO01'', ''EVO01'', ''EVO ALPHA'', ''C'', ''S'', ''ST'', 0, 0),
    (2131202, ''EVO02'', ''EVO02'', ''EVO DEUX'', ''C'', ''A'', ''PC'', 1, 0),
    (2131203, ''EVO03'', ''EVO03'', ''EVO TROIS'', ''C'', ''S'', ''ST'', 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO v2.ARTICLE_UTILISE (ARTUT_ID_ARTUT, ARTUT_ID_CLIEN, ARTUT_DATE_CREATION, ARTUT_CODE_ARTICLE, ARTUT_MONTANT_TTC) VALUES
    (2131401, 2131201, ''2026-01-10'', ''ART1'', 100.00),
    (2131402, 2131201, ''2026-01-20'', ''ART1'', 50.00),
    (2131403, 2131201, ''2026-02-05'', ''WEB'', 200.00),
    (2131404, 2131201, ''2026-02-10'', NULL, 30.00),
    (2131405, 2131202, ''2026-01-15'', ''ART1'', 300.00),
    (2131406, 2131203, ''2026-02-12'', ''WEB'', 80.00),
    (2131407, 2131203, ''2026-02-14'', ''ART1'', 45.00),
    (2131408, 2131201, ''2025-12-31'', ''ART1'', 999.00),
    (2131409, 2131201, ''2026-03-02'', ''ART1'', 70.00);
';
