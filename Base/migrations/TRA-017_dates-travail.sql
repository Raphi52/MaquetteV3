-- apres: REF-002_modele-cible
-- TRA-017 -- LES DATES DE TRAVAIL GARDENT LEUR LIBELLE, LEUR ANCIENNE DATE ET LEUR FRAICHEUR AUTOMATIQUE (lot 32 du plan-78e3a1ea, 22/12/2026).
-- REF-002 les avait ecartees (« qu'aucun ecran ne lit ») sans voir le code de main : l'ecran « Dates de travail » (PROC_GESTDATE,
-- Serveur/Socle/EcransGeneres/LecteurDatesTravail.cs) les montre et ses regles (Serveur/Socle/Reglages/DatesTravail.cs, TRA-017 et TRA-025)
-- les lisent et les ecrivent, comme OPE_DATE_TRAVAIL de RIG v2 (LinkDonnees, l. 40-44). Memes types qu'en REF-001.
-- Une base ou REF-002 a deja joue les retrouve vides (fraicheur : non automatique) : l'import (ReglesReferentiels.cs, DATE_TRAVAIL) les remplit.
ALTER TABLE ref.DateTravail ADD
    Libelle nvarchar(70) NULL,
    AncienneDateTravail datetime2(3) NULL,
    EstAutomatiqueFraicheur bit NOT NULL CONSTRAINT DF_DateTravail_EstAutomatiqueFraicheur DEFAULT 0;
