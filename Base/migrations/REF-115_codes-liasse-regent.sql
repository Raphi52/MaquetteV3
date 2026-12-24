-- REF-115 : LES CODES QUE PORTE UNE LIASSE REGENT (lot 15 du plan-9ec7f16d, 24/12/2026).
-- apres: REF-002
--
-- REF-002 les avait laisses de cote : le guichet unique de l'INPI remplace les centres de formalites pour ce qu'on RECOIT, mais RIG v2 EMET encore ses liasses
-- chaque soir (7 370 depuis 2025, 545 en mars 2026 dans RIG_DEV). Serveur/Socle/Echanges/LiassesRegent.cs les redige et lit ces colonnes.
-- L'import (Serveur/Import/ReglesReferentiels.cs) les remplit ; une base deja importee les garde vides jusqu'a son prochain import, et la redaction le dit.
ALTER TABLE ref.Civilite ADD CodeNfeaiEmission nvarchar(32) NULL;        -- R_CIVILITE_VALEUR_NFEAI_EMIS
ALTER TABLE ref.TypeVoie ADD CodeNfeaiEmission nvarchar(16) NULL;        -- R_TYPEVOIE_VALEUR_NFEAI_EMIS ; « IMPO » : le type s'ecrit dans le nom de la voie
ALTER TABLE ref.Pays ADD CodeGeographiqueNfeai nvarchar(5) NULL;         -- R_PAYS_CODE_NFEAI_EMIS : le code INSEE d'un pays etranger (99109)
ALTER TABLE ref.FormeJuridique ADD CodeNfeaiEmission nvarchar(4) NULL;   -- R_FORMEJURID_VALEUR_NFEAI_EMIS
ALTER TABLE ref.Greffe ADD CodeNfeaiEmission nvarchar(64) NULL;          -- R_CODEGREFFE_VALEUR_NFEAI_EMIS : le greffe emetteur (G3802 pour 3801)
ALTER TABLE ref.Commune ADD
    DestinataireMetiers nvarchar(5) NULL,       -- R_COMMUNE_CFE_M : la chambre de metiers
    DestinataireUrssaf nvarchar(5) NULL,        -- R_COMMUNE_CFE_U
    DestinataireInsee nvarchar(5) NULL,         -- R_COMMUNE_CFE_D
    DestinataireAgriculture nvarchar(5) NULL,   -- R_COMMUNE_CFE_X : la chambre d'agriculture
    DestinataireRsi nvarchar(5) NULL;           -- R_COMMUNE_CFE_F
