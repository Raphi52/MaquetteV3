-- « Occultations » (LecteurOccultations, EcrivainOccultations), lot 10 du plan « RIG v3 100 % fonctionnel » (plan-676a4b19). Identifiants
-- 2 000 5xx, roles 2026OC205xx (instances CX sans code affaire, decisions de 1990 : hors des listes des autres lots). Les tables des
-- consignes, aux definitions de RIG_DEV (DJOC_ID_DJOC et DJOM_ID_DJOM IDENTITY). Ce qui est retenu ou ecarte : PROC_DJ_OCCULTATIONS.attendu.

-- Le reglage des cases par defaut (DJ_OCCULTATION_PAR_DEFAUT de la copie de dev : « 0;0;1;1;1;1;1;1;1;0;0;0 »).
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'DJ_OCCULTATION_PAR_DEFAUT')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('DJ_OCCULTATION_PAR_DEFAUT', 'Banc EcransGeneresBase lot 10', '0;0;1;1;1;1;1;1;1;0;0;0');

-- 2000501 jugement aux consignes saisies (2 cases, un mot a masquer, un a conserver) ; 2000502 ordonnance aux cases seules ; 2000503
-- jugement sans consignes (absent de la liste sans recherche, retrouve par son role) ; 2000504 ordonnance sans consignes.
EXEC sp_executesql N'
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE) VALUES
    (2000501, ''2026OC20501'', ''OCCULT A'', ''CX''), (2000502, ''2026OC20502'', ''OCCULT B'', ''CX''),
    (2000503, ''2026OC20503'', ''OCCULT C'', ''CX''), (2000504, ''2026OC20504'', ''OCCULT D'', ''CX'');
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_CAT_DECISION) VALUES
    (2000501, 2000501, 1, ''1990-04-02'', ''1990-04-02'', NULL, ''J''), (2000502, 2000502, 1, ''1990-04-03'', ''1990-04-03'', NULL, ''O''),
    (2000503, 2000503, 1, ''1990-04-04'', ''1990-04-04'', NULL, ''J''), (2000504, 2000504, 1, ''1990-04-05'', NULL, NULL, ''O'');
INSERT INTO jeu.OccultationV2 (DJOC_ID_DCJDC, DJOC_INTERET_PARTICULIER, DJOC_OCCULTER_PM, DJOC_OCCULTER_PPM, DJOC_OCCULTER_ADRESSE,
    DJOC_OCCULTER_DATE_CIVILES, DJOC_OCCULTER_PLAQUE_IMMATRICULATION, DJOC_OCCULTER_CADASTRE, DJOC_OCCULTER_NUMERO_IDENTIFICATION,
    DJOC_OCCULTER_COORDONNEES_ELECTRONIQUES, DJOC_OCCULTER_NOM_JUGE_GREFFIER, DJOC_OCCULTER_MOTIFS, DJOC_OCCULTER_MOTIFS_SECRET_AFFAIRES) VALUES
    (2000501, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0), (2000502, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
INSERT INTO jeu.MotOcculteV2 (DJOM_ID_DJOC, DJOM_MOTS, DJOM_A_MASQUER)
SELECT o.DJOC_ID_DJOC, m.mot, m.masquer FROM jeu.OccultationV2 AS o
CROSS JOIN (VALUES (''Dupont'', 1), (''Tribunal'', 0)) AS m (mot, masquer) WHERE o.DJOC_ID_DCJDC = 2000501;';
