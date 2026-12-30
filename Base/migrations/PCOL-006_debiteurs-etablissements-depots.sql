-- PCOL-006 : CE QUE PORTE UNE PROCEDURE A SON OUVERTURE ET AU FIL DE L'EAU (lot 30 du plan-ed72ac5b, 30/12/2026 ; docs/reconstruction/modele-v3/procedures.md, « Les personnes autour de la procedure »).
-- apres: PCOL-005, RCS-018_saisies-traitements
--     pcol.DebiteurEtendu           une personne a qui une procedure est etendue (DEBITEUR_AUTRE)
--     pcol.EtablissementProcedure   un etablissement tel que declare a l'ouverture d'une procedure ou d'une prevention (ETABLISSEMENT_PC) : fige, jamais fondu dans rcs.Etablissement
--     pcol.DepotProcedure           un depot numerote au greffe pour un evenement de la procedure (DEPOT_PC) : un registre a part de celui du RCS

CREATE TABLE pcol.DebiteurEtendu (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DebiteurEtendu PRIMARY KEY,
    IdProcedure int NOT NULL CONSTRAINT FK_DebiteurEtendu_Procedure REFERENCES pcol.ProcedureCollective (Id),
    Ordre int NOT NULL,
    IdDossier int NULL CONSTRAINT FK_DebiteurEtendu_Dossier REFERENCES rcs.Dossier (Id),       -- son dossier, inscrit ou non
    IdIdentite int NOT NULL CONSTRAINT FK_DebiteurEtendu_Identite REFERENCES rcs.Identite (Id),
    NomDebiteur nvarchar(250) NOT NULL,         -- son nom au jour de l'extension
    IdAdresse int NOT NULL CONSTRAINT FK_DebiteurEtendu_Adresse REFERENCES rcs.Adresse (Id),
    DateExtension date NOT NULL,
    LienProcedure nvarchar(3) NULL CONSTRAINT FK_DebiteurEtendu_LienProcedure REFERENCES pcol.LienProcedure (Code),
    EstInscritMetiers bit NOT NULL CONSTRAINT DF_DebiteurEtendu_EstInscritMetiers DEFAULT 0,
    NumeroMetiers nvarchar(10) NULL,
    DepartementMetiers nvarchar(3) NULL,
    DependanceMetiers nvarchar(10) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DebiteurEtendu_IdV2 ON pcol.DebiteurEtendu (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DebiteurEtendu_IdProcedure ON pcol.DebiteurEtendu (IdProcedure);
CREATE INDEX IX_DebiteurEtendu_IdDossier ON pcol.DebiteurEtendu (IdDossier);
CREATE INDEX IX_DebiteurEtendu_IdIdentite ON pcol.DebiteurEtendu (IdIdentite);
CREATE INDEX IX_DebiteurEtendu_IdAdresse ON pcol.DebiteurEtendu (IdAdresse);
CREATE INDEX IX_DebiteurEtendu_LienProcedure ON pcol.DebiteurEtendu (LienProcedure);

CREATE TABLE pcol.EtablissementProcedure (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EtablissementProcedure PRIMARY KEY,
    IdProcedure int NULL CONSTRAINT FK_EtablissementProcedure_Procedure REFERENCES pcol.ProcedureCollective (Id),
    IdPrevention int NULL,                      -- v2.PREVENTION, jusqu'a sa table neuve
    IdDebiteurEtendu int NULL CONSTRAINT FK_EtablissementProcedure_DebiteurEtendu REFERENCES pcol.DebiteurEtendu (Id),    -- celui d'un debiteur a qui la procedure est etendue
    Ordre smallint NOT NULL,
    IdAdresse int NULL CONSTRAINT FK_EtablissementProcedure_Adresse REFERENCES rcs.Adresse (Id),
    TypeAdresse nvarchar(10) NULL CONSTRAINT FK_EtablissementProcedure_TypeAdresse REFERENCES ref.TypeAdresse (Code),
    EstCommercial bit NULL,                     -- vide : la declaration ne le dit pas (1 058 lignes), et la fiche l'affiche vide
    DateDebut date NULL,
    DateFin date NULL,
    OrigineFonds nvarchar(5) NULL CONSTRAINT FK_EtablissementProcedure_OrigineFonds REFERENCES rcs.TypeOrigineFonds (Code),
    TexteOrigine nvarchar(max) NULL,
    ModeExploitation nvarchar(5) NULL CONSTRAINT FK_EtablissementProcedure_ModeExploitation REFERENCES rcs.ModeExploitation (Code),
    TexteExploitation nvarchar(max) NULL,
    Activite nvarchar(max) NULL,
    CodeNaf nvarchar(6) NULL CONSTRAINT FK_EtablissementProcedure_CodeNaf REFERENCES ref.CodeNaf (Code),
    Enseigne nvarchar(512) NULL,
    Sigle nvarchar(128) NULL,
    NomCommercial nvarchar(512) NULL,
    Nic nvarchar(5) NULL,
    NombreSalaries int NULL,
    CodeGreffe nvarchar(4) NULL CONSTRAINT FK_EtablissementProcedure_CodeGreffe REFERENCES ref.Greffe (Code),   -- le greffe d'un etablissement hors du ressort
    NumeroGestion nvarchar(10) NULL,            -- son numero de gestion chez ce greffe
    IdV2 int NULL,
    CONSTRAINT CK_EtablissementProcedure_Porteur CHECK (IdProcedure IS NOT NULL AND IdPrevention IS NULL OR IdProcedure IS NULL AND IdPrevention IS NOT NULL)
);
CREATE UNIQUE INDEX UX_EtablissementProcedure_IdV2 ON pcol.EtablissementProcedure (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EtablissementProcedure_IdProcedure ON pcol.EtablissementProcedure (IdProcedure, Ordre);
CREATE INDEX IX_EtablissementProcedure_IdPrevention ON pcol.EtablissementProcedure (IdPrevention) WHERE IdPrevention IS NOT NULL;
CREATE INDEX IX_EtablissementProcedure_IdDebiteurEtendu ON pcol.EtablissementProcedure (IdDebiteurEtendu);
CREATE INDEX IX_EtablissementProcedure_IdAdresse ON pcol.EtablissementProcedure (IdAdresse);
CREATE INDEX IX_EtablissementProcedure_TypeAdresse ON pcol.EtablissementProcedure (TypeAdresse);
CREATE INDEX IX_EtablissementProcedure_OrigineFonds ON pcol.EtablissementProcedure (OrigineFonds);
CREATE INDEX IX_EtablissementProcedure_ModeExploitation ON pcol.EtablissementProcedure (ModeExploitation);
CREATE INDEX IX_EtablissementProcedure_CodeNaf ON pcol.EtablissementProcedure (CodeNaf);
CREATE INDEX IX_EtablissementProcedure_CodeGreffe ON pcol.EtablissementProcedure (CodeGreffe);

CREATE TABLE pcol.DepotProcedure (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DepotProcedure PRIMARY KEY,
    IdEvenement int NOT NULL CONSTRAINT FK_DepotProcedure_Evenement REFERENCES pcol.Evenement (Id),
    NumeroDepot nvarchar(15) NULL,
    DateDepot date NOT NULL,
    CategorieDepot nvarchar(3) NULL CONSTRAINT FK_DepotProcedure_CategorieDepot REFERENCES rcs.CategorieDepot (Code),
    NumeroSource nvarchar(36) NULL,             -- ce que cite une edition ou un partenaire
    EstEnvoyeExperian bit NOT NULL CONSTRAINT DF_DepotProcedure_EstEnvoyeExperian DEFAULT 0,
    EnvoyeExperianLe datetime2(3) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DepotProcedure_IdV2 ON pcol.DepotProcedure (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DepotProcedure_IdEvenement ON pcol.DepotProcedure (IdEvenement);
CREATE INDEX IX_DepotProcedure_NumeroDepot ON pcol.DepotProcedure (NumeroDepot);
CREATE INDEX IX_DepotProcedure_DateDepot ON pcol.DepotProcedure (DateDepot);
CREATE INDEX IX_DepotProcedure_CategorieDepot ON pcol.DepotProcedure (CategorieDepot);
