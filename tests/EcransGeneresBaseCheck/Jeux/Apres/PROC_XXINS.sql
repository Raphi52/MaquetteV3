-- Le jeu du dernier bloc de PROC_XXINS.gestes (lot 23 du plan-30d57fd7) : une inscription ZZ numerotee en 2026, sa date corrigee en 2025. Posee ici et non dans PROC_TRA_INS.sql :
-- les listes de MMA, REN, RADINS et XINS sont lues avant les jeux Apres et l'auraient montree.
SET IDENTITY_INSERT rcs.Surete ON;
INSERT INTO rcs.Surete (Id, NumeroInscription, TypeSurete, EstParTransfert, DateInscription, DatePeremption, EstRenouvelable, DateDiffusion, NumeroRegistre, ModifieeLe) VALUES
    (1106012, '2026Z000015', 'ZZ', 0, '20250515', '21000515', 1, '20250515', '26e0920012', '20260515');
SET IDENTITY_INSERT rcs.Surete OFF;
