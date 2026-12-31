-- PCOL-220 : A QUI UN DOCUMENT SE REMET PAR LE COFFRE-FORT ELECTRONIQUE (lot 20 du plan-30d57fd7, 31/12/2026).
-- apres: PCOL-003, PCOL-008
--
-- RIG v2 regle par type de decision et par type d'evenement les destinataires que « Transmettre » (EdiCoffreFort) propose :
-- des fonctions de mandataire (MDJ, ADJ, CEP, MACO...) et des institutions (PROC, TPG, COP), separees par « ; ».
-- Une base importee avant cette migration a ces colonnes vides : le prochain import les remplit.
ALTER TABLE pcol.TypeEvenement ADD DestinatairesCoffre nvarchar(100) NULL;
ALTER TABLE pcol.TypeDecision ADD
    DestinatairesCoffre nvarchar(100) NULL,             -- d'une decision redigee, une fois signee
    DestinatairesCoffreNumerisation nvarchar(100) NULL, -- d'une decision numerisee
    ParametreEditionCoffre nvarchar(20) NULL;           -- la lettre d'accompagnement du depot
