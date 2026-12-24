-- REF-115 : LES ORGANISMES QUI RECOIVENT LES LIASSES D'UNE COMMUNE (lot 15 du plan-9ec7f16d, 24/12/2026).
-- apres: REF-002
--
-- COMMUNE.R_COMMUNE_CFE_M, _U, _D, _X, _F de RIG v2 : un organisme de chaque reseau par commune, qu'aucune equivalence de code (edi.EquivalenceCode) ne peut dire. Lue par
-- Serveur/Socle/Echanges/LiassesRegent.cs, remplie par Serveur/Import/ReglesEquivalences.cs. « IMPO » : aucun organisme de ce reseau.
CREATE TABLE ref.CommuneOrganisme (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_CommuneOrganisme PRIMARY KEY,
    IdCommune int NOT NULL CONSTRAINT FK_CommuneOrganisme_Commune REFERENCES ref.Commune (Id),
    ChambreMetiers nvarchar(5) NULL,
    Urssaf nvarchar(5) NULL,
    Insee nvarchar(5) NULL,
    ChambreAgriculture nvarchar(5) NULL,
    Rsi nvarchar(5) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_CommuneOrganisme_IdCommune ON ref.CommuneOrganisme (IdCommune);
CREATE UNIQUE INDEX UX_CommuneOrganisme_IdV2 ON ref.CommuneOrganisme (IdV2) WHERE IdV2 IS NOT NULL;
