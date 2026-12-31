-- PCOL-011 : LES NOTES DU GREFFE ET LES REPONSES DU DEFENDEUR (lot 31 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/instances.md § 6).
-- apres: PCOL-010, PCOL-003
--
--     pcol.Note              ce que le greffe note sur une instance, une procedure ou une prevention (NOTE_PROCEDURE)
--     pcol.ReponseDefendeur  ce que le defendeur oppose a la demande (REPONSE_DEFENDEUR)

CREATE TABLE pcol.Note (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Note PRIMARY KEY,
    IdInstance int NULL CONSTRAINT FK_Note_Instance REFERENCES pcol.Instance (Id),
    IdProcedure int NULL CONSTRAINT FK_Note_Procedure REFERENCES pcol.ProcedureCollective (Id),
    IdPrevention int NULL,                      -- vise v2.PREVENTION, jusqu'a pcol.Prevention (lot 22)
    NumeroOrdre smallint NOT NULL,              -- son rang chez celui qui la porte
    DateNote date NULL,
    Texte nvarchar(max) NULL,
    Origine nvarchar(100) NULL,                 -- qui l'a ecrite : un agent, ou le site d'ou elle vient
    IdV2 int NULL,
    CONSTRAINT CK_Note_Porteur CHECK (IIF(IdInstance IS NULL, 0, 1) + IIF(IdProcedure IS NULL, 0, 1) + IIF(IdPrevention IS NULL, 0, 1) = 1) -- un porteur, un seul
);
CREATE UNIQUE INDEX UX_Note_IdV2 ON pcol.Note (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Note_IdInstance ON pcol.Note (IdInstance, NumeroOrdre) WHERE IdInstance IS NOT NULL;
CREATE INDEX IX_Note_IdProcedure ON pcol.Note (IdProcedure, NumeroOrdre) WHERE IdProcedure IS NOT NULL;
CREATE INDEX IX_Note_IdPrevention ON pcol.Note (IdPrevention, NumeroOrdre) WHERE IdPrevention IS NOT NULL;

CREATE TABLE pcol.ReponseDefendeur (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ReponseDefendeur PRIMARY KEY,
    IdInstance int NOT NULL CONSTRAINT FK_ReponseDefendeur_Instance REFERENCES pcol.Instance (Id),
    TypeReponse nvarchar(10) NULL CONSTRAINT FK_ReponseDefendeur_TypeReponse REFERENCES pcol.TypeReponse (Code),
    Argumentation nvarchar(max) NOT NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ReponseDefendeur_IdV2 ON pcol.ReponseDefendeur (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ReponseDefendeur_IdInstance ON pcol.ReponseDefendeur (IdInstance);
CREATE INDEX IX_ReponseDefendeur_TypeReponse ON pcol.ReponseDefendeur (TypeReponse);
