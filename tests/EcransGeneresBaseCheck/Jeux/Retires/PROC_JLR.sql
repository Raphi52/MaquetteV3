-- Jeu de LecteurLettresRecommandees / EcrivainLettresRecommandees (« Livre de répertoire », PROC_JLR), lot 13 du plan-676a4b19.
-- Ce qui est retenu ou ecarte, et pourquoi : PROC_JLR.attendu et .gestes.
-- AUCUNE demande d'edition posee ici : toute demande d'edition entre dans la « File des éditions » (LecteurFileEditions, sans filtre),
-- dont PROC_POOLEDITION.attendu fixe les lignes. La liste du banc part donc vide ; les lettres sont creees par le geste
-- (PROC_JLR.gestes, joue apres tous les .attendu) puis relues.
-- Les tables : DEMANDE (le banc, colonnes de PROC_COURRIERM.sql et des autres jeux), DEMANDE_EDITION et PARAMETRE_EDITION (definition de
-- PROC_BORDLR.sql, joue avant), completees ici de ce que la lettre ecrit (types de RIG_DEV, lus le 27/11/2026).
-- Le parametre d'edition JLR de RIG_DEV (PARAMETRE_EDITION, lu le 27/11/2026) : « Imprimé LR La Poste », FUSION_RIG. JLRAR (« Imprimé
-- LRAR La Poste ») est pose par PROC_SURVIP.sql, a la liste de RIG_DEV : joue apres celui-ci, avant les gestes, il ne se double pas ici.
EXEC sp_executesql N'
INSERT INTO jeu.ParametreEditionV2 (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION)
SELECT ''JLR'', ''Imprimé LR La Poste'', ''FUSION_RIG'' WHERE NOT EXISTS (SELECT 1 FROM jeu.ParametreEditionV2 AS p WHERE p.PRMED_CODE = ''JLR'');';
