-- PCOL-224 : LA COPIE EXECUTOIRE DU PREMIER DEMANDEUR, REGLEE PAR TYPE DE DECISION (lot 24 du plan-30d57fd7, 31/12/2026).
-- apres: PCOL-003, PCOL-008
--
-- Une decision neuve, ou dont le type change, prend cette valeur (RIG v2, OPE_DECISION_JUDICIAIRE_MJUDS.cs:453-459) ; la decision la garde
-- ensuite dans pcol.Decision.ACopieExecutoireDemandeur, que la signature lit pour preparer la copie.
-- Une base importee avant cette migration a cette colonne vide : le prochain import la remplit.
ALTER TABLE pcol.TypeDecision ADD ACopieExecutoireDemandeur bit NULL;
