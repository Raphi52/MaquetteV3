-- REF-132 : LES AUTRES JURIDICTIONS (lot 30 du plan-ed72ac5b, 30/12/2026 ; docs/reconstruction/modele-v3/procedures.md, « Les personnes autour de la procedure »).
-- apres: REF-131, PCOL-003
--
-- ref.Juridiction reprend JURIDICTION_EXTERIEURE : le tribunal ou la cour a qui une procedure ou un recours est renvoye, son greffe et son adresse, que les courriers impriment. Meme forme que
-- ref.Greffe. Les formules de politesse et le vocatif, vides partout dans RIG_DEV, ne passent pas.
CREATE TABLE ref.Juridiction (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_Juridiction PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Juridiction_EstActif DEFAULT 1,
    Nom nvarchar(128) NULL,
    NomGreffe nvarchar(128) NULL,
    NomTribunal nvarchar(128) NULL,
    Ville nvarchar(35) NULL,
    NumeroVoie nvarchar(15) NULL,
    ComplementNumero nvarchar(7) NULL,
    TypeVoie nvarchar(4) NULL CONSTRAINT FK_Juridiction_TypeVoie REFERENCES ref.TypeVoie (Code),
    NomVoie nvarchar(35) NULL,
    SuiteAdresse nvarchar(max) NULL,
    BoitePostale nvarchar(7) NULL,
    CodePostal nvarchar(9) NULL,
    LocalitePostale nvarchar(35) NULL,
    Cedex nvarchar(3) NULL
);
CREATE INDEX IX_Juridiction_TypeVoie ON ref.Juridiction (TypeVoie);
GO

-- La procedure ouverte ailleurs la vise. Une base deja importee recoit la cle sans relire ses lignes, l'import suivant la rend fiable (comme PCOL-003).
CREATE INDEX IX_ProcedureCollective_JuridictionExterieure ON pcol.ProcedureCollective (JuridictionExterieure);
IF EXISTS (SELECT 1 FROM pcol.ProcedureCollective WHERE JuridictionExterieure IS NOT NULL)
    ALTER TABLE pcol.ProcedureCollective WITH NOCHECK ADD CONSTRAINT FK_ProcedureCollective_JuridictionExterieure FOREIGN KEY (JuridictionExterieure) REFERENCES ref.Juridiction (Code);
ELSE
    ALTER TABLE pcol.ProcedureCollective ADD CONSTRAINT FK_ProcedureCollective_JuridictionExterieure FOREIGN KEY (JuridictionExterieure) REFERENCES ref.Juridiction (Code);
