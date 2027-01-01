-- Jeu de LecteurBordereauxLr (« Bordereaux LR », PROC_BORDLR), lot 2 du plan « brancher sur la base les procedures
-- encore en exemple » (plan-f7ba4de2). Identifiants 12003xx. Ce qui est retenu ou ecarte, et pourquoi : PROC_BORDLR.attendu.
-- Aucune ligne n'entre dans un autre ecran branche : code processus BORDLR (et un voisin, BORDLRAR), sans dossier, et
-- AUCUNE ligne dans jeu.DemandeEditionV2 : elle entrerait dans PROC_POOLEDITION (PROC_POOLEDITION.sql l. 5-6). Ce jeu ne
-- couvre donc que les demandes sans edition ; le lecteur lit l'edition par une jointure, et jeu.DemandeEditionV2 est creee
-- par PROC_POOLEDITION.sql (joue avant toute lecture) : ce jeu ne la cree pas, pour ne pas lui imposer ses colonnes.
-- Les demandes passent par jeu.Demande (tests/Communs/LiensDuJeu.cs), aux noms de rcs.Demande.

EXEC sp_executesql N'
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, CreeLe,
                        ValideeLe, NomAgent) VALUES
    -- validee sans edition : en cours, la periode ; utilisateur ecrit « poste/utilisateur » comme la V2
    (1200301, ''26001200301'', ''V'', ''BORDLR'', DATEADD(DAY, -3, @aujourdhui), DATEADD(DAY, -3, @aujourdhui), ''RIGAPP19/GESA''),
    -- qualifiee (Q), pas encore validee : a preparer ; « poste/utilisateur/MOTEUR » comme la V2 sous le moteur
    (1200302, ''26001200302'', ''Q'', ''BORDLR'', DATEADD(DAY, -1, @aujourdhui), NULL, ''RIGAPP2/lesniewski/MOTEUR''),
    -- interrompue (I) : a preparer ; sans utilisateur
    (1200303, ''26001200303'', ''I'', ''BORDLR'', DATEADD(DAY, -10, @aujourdhui), NULL, NULL),
    -- supprimee (X) : ecartee -- jumelle retenue 1200302
    (1200304, ''26001200304'', ''X'', ''BORDLR'', DATEADD(DAY, -2, @aujourdhui), NULL, ''RIGAPP2/lesniewski/MOTEUR''),
    -- code voisin BORDLRAR, validee : ecartee (egalite stricte du code) -- jumelle retenue 1200301
    (1200305, ''26001200305'', ''V'', ''BORDLRAR'', DATEADD(DAY, -3, @aujourdhui), DATEADD(DAY, -3, @aujourdhui), ''RIGAPP19/GESA''),
    -- validee sans date de validation : la date de creation, pour la date affichee et pour l''ordre ; utilisateur d''un
    -- seul morceau : tel quel
    (1200306, ''26001200306'', ''V'', ''BORDLR'', DATEADD(DAY, -20, @aujourdhui), NULL, ''GPOURADIER''),
    -- validee le meme jour que 1200301 : la demande la plus recente (plus grand numero) d''abord
    (1200307, ''26001200307'', ''V'', ''BORDLR'', DATEADD(DAY, -4, @aujourdhui), DATEADD(DAY, -3, @aujourdhui), ''RIGAPP19/GESA'');',
    N'@aujourdhui datetime', @aujourdhui;

-- LOT 11 du plan « RIG v3 100 % fonctionnel » (plan-676a4b19) : les PLIS que le bordereau a editer compte, et les reglages
-- d'edition BORD_LRAR / BORD_LR. Identifiants 2110xxx, plis 1A21100xx, a des dates FIXES (le 15/03/2001) : les criteres d'un
-- .recherches s'ecrivent en dates, pas en {J-n}. Les tables aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le
-- 27/11/2026) ; jeu.DemandeEditionV2 et jeu.LettreSuivieV2 sont creees comme dans PROC_GCONV.sql si ce jeu passe le premier, et recoivent
-- les colonnes lues ou ecrites ici. Ces plis sont des demandes d'edition : ils entrent aussi dans la « File des editions »
-- (PROC_POOLEDITION.attendu, sans date de creation, par numero decroissant).

EXEC sp_executesql N'
-- Les deux reglages de RIG_DEV (PARAMETRE_EDITION, lus le 27/11/2026), leur liste reduite aux attributs qui ne sont pas le SQL.
INSERT INTO jeu.ParametreEditionV2 (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_CODE_MAQUETTE, PRMED_TYPE_GENERATION)
SELECT v.Code, v.Libelle, v.Liste, ''BORDLRAR_LOT2'', ''FUSION_CRYSTAL'' FROM (VALUES
    (''BORD_LRAR'', ''BORDEREAU DE LETTRES RECOMMANDEES AVEC AR'',
     ''<PARAMETRES TYPE_GENERATION="FUSION_CRYSTAL" LIBELLE_DOCUMENT="bordereau LRAR" CODE_MAQUETTE="BORDLRAR_LOT2" SQL="SELECT 1" />''),
    (''BORD_LR'', ''BORDEREAU DE LETTRES RECOMMANDEES SANS AR'',
     ''<PARAMETRES TYPE_GENERATION="FUSION_CRYSTAL" LIBELLE_DOCUMENT="bordereau LR" CODE_MAQUETTE="BORDLRAR_LOT2" SQL="SELECT 1" />''))
    AS v (Code, Libelle, Liste)
WHERE NOT EXISTS (SELECT 1 FROM jeu.ParametreEditionV2 AS p WHERE p.PRMED_CODE = v.Code);
INSERT INTO jeu.LettreSuivieV2 (LRARI_NUM_LRAR, LRARI_TYPE, LRARI_TYPE_DATE, LRARI_DATE_RECEPTION) VALUES
    (''1A2110001'', ''LRAR'', NULL, NULL), (''1A2110002'', ''LRAR'', NULL, NULL), (''1A2110003'', ''LR'', NULL, NULL),
    (''1A2110004'', ''LRAR'', NULL, NULL), (''1A2110005'', ''CIPREMIUM_LRAR'', NULL, NULL), (''1A2110006'', ''LRAR'', NULL, NULL);
INSERT INTO jeu.DemandeEditionV2 (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_DATE_PRE_EMISSION, DMNED_NUM_LRAR,
                                DMNED_UTILISATEUR) VALUES
    -- le 15/03/2001, LRAR, GESA : 10 h et 16 h ; sans AR (LR) a 11 h ; un autre utilisateur a 9 h
    (2110001, ''E'', ''Convocation du banc 11'', ''20010315 10:00'', ''1A2110001'', ''GESA''),
    (2110002, ''E'', ''Convocation du banc 11'', ''20010315 16:00'', ''1A2110002'', ''GESA''),
    (2110003, ''E'', ''Lettre simple du banc 11'', ''20010315 11:00'', ''1A2110003'', ''GESA''),
    (2110004, ''E'', ''Convocation du banc 11'', ''20010315 09:00'', ''1A2110004'', ''LESNIEWSKI''),
    -- lettre electronique (CIPREMIUM_LRAR) le meme jour : hors des deux types -- jumeau compte 2110001
    (2110005, ''E'', ''Lettre electronique du banc 11'', ''20010315 12:00'', ''1A2110005'', ''GESA''),
    -- le lendemain a 0 h : hors de la journee du 15 (borne 23:59:59.998) -- jumeau compte 2110002 (16 h le 15)
    (2110006, ''E'', ''Convocation du banc 11'', ''20010316 00:00'', ''1A2110006'', ''GESA'');';
