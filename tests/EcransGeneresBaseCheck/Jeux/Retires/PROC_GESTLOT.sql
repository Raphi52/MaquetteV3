-- « Lots » (LecteurLots, EcrivainLots) : la table des lots d'impression. Les tables jeu.LotV2 et jeu.GroupeImpressionV2 aux colonnes
-- et aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 26/11/2026). Les lots des groupes de
-- PROC_RELANCELOT.sql sont poses ICI : RIG v2 liste TOUS les lots (Lot.GetListeLot), ils sont donc dans cet ecran.

-- AMI_BANC9 : une file Amitel (le nom commence par « AMI ») -- listee ici comme dans RIG v2 (GESTLOT n'ecarte pas les files
-- Amitel), ecartee de « Relancer un lot ». BANC9_ANCIEN_DIRECT : un second lot direct (inactif), que l'enregistrement du lot
-- direct BANC9_DIRECT doit retirer (PROC_GESTLOT.gestes).
INSERT INTO jeu.LotV2 (LOT_NOM, LOT_NUM_ORDRE, LOT_ACTIF, LOT_IMPRESSION_AUTO, LOT_HEURE_IMPRESSION_AUTO, LOT_NOM_IMPRIMANTE, LOT_DIRECT,
                    LOT_CODE_PARAMETRE_EDITION, LOT_TRI_AUTO, LOT_VISIBLE_EDTDIFF, LOT_IS_IMPRESSION_SUPPLEMENTAIRE_ACTIVE) VALUES
    ('AMI_BANC9', 0, 1, 0, NULL, 'Imprimante Amitel', 0, '', 0, 0, 0),
    ('BANC9_ANCIEN_DIRECT', 0, 0, 0, NULL, 'Imprimante accueil', 1, '', 0, 0, 0),
    ('BANC9_COURRIERS', 0, 1, 1, '20160101 08:30', 'Imprimante 1er étage', 0, '', 0, 0, 0),
    ('BANC9_DIRECT', 0, 1, 0, NULL, 'Imprimante accueil', 1, '', 0, 0, 0),
    ('BANC9_INACTIF', 0, 0, 0, NULL, NULL, 0, '', 0, 0, 0),
    ('BANC9_RELANCES', 0, 1, 0, '20160101 00:00', 'Imprimante 2e étage', 0, '', 0, 0, 0);
