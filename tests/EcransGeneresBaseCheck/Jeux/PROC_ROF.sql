-- Ses lignes sont celles de PROC_EDI_MOF.sql (la demande RY 9120006) : un seul jeu pour les trois écrans du lot 9 du plan-9ec7f16d.
-- Ce que les immatriculations et les radiations d'office lisent et écrivent depuis le lot 23 du plan-9ec7f16d (24/12/2026) : l'avis de l'URSSAF, les salariés et le début de l'établissement.
IF OBJECT_ID(N'v2.AVISIR') IS NULL
    CREATE TABLE v2.AVISIR (AVSIR_ID_AVSIR int NOT NULL PRIMARY KEY, AVSIR_SIREN varchar(9) NULL, AVSIR_DATERECU datetime NULL, AVSIR_DATEEVT varchar(14) NULL, AVSIR_EVENEMENT varchar(3) NULL, AVSIR_MOTIFS_EMETTEUR varchar(max) NULL);
