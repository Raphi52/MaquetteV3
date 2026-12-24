-- EDI-115 : UN CODE DU GREFFE, ET CELUI QU'UN PARTENAIRE LUI DONNE (lot 15 du plan-9ec7f16d, 24/12/2026 ; modele-cible.md § 2.3).
-- apres: EDI-900, REF-002, RCS-010
--
-- Une seule table pour toutes les listes, jamais une colonne par liste. Premier lecteur : les liasses REGENT, que RIG v2 EMET encore chaque soir (7 370 depuis 2025 dans RIG_DEV) ;
-- Serveur/Socle/Echanges/LiassesRegent.cs les redige avec les codes de la norme NFEAI (colonnes ..._NFEAI_EMIS de RIG v2). Serveur/Import/ReglesEquivalences.cs la remplit : une base deja
-- importee la garde vide jusqu'a son prochain import, et la redaction le dit.
CREATE TABLE edi.EquivalenceCode (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EquivalenceCode PRIMARY KEY,
    Partenaire nvarchar(20) NOT NULL,           -- « NfeaiEmission » : la norme des liasses, dans le sens greffe vers organismes
    Liste nvarchar(128) NOT NULL,               -- la table du code du greffe : « ref.Civilite »
    CodeGreffe nvarchar(20) NOT NULL,
    CodePartenaire nvarchar(64) NOT NULL,       -- « IMPO » : la norme n'a pas de code pour celui-la ; plusieurs, separes par « ; »
    TableV2 nvarchar(128) NULL,
    IdV2 nvarchar(50) NULL,
    CONSTRAINT UQ_EquivalenceCode_Code UNIQUE (Partenaire, Liste, CodeGreffe)
);
CREATE UNIQUE INDEX UX_EquivalenceCode_IdV2 ON edi.EquivalenceCode (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
