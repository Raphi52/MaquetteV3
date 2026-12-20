-- apres: EDI-068
-- Base du greffe. Un document par enveloppe et nature, indépendamment du nombre
-- de flux rejoués. Aucun lien vers une file d'envoi ou de règlement.
CREATE TABLE edi.PieceLrar (
    IdEnveloppe int NOT NULL,
    Nature varchar(16) NOT NULL CHECK (Nature IN ('PreuveDepot','AvisReception')),
    Numero varchar(13) NOT NULL,
    IdFlux int NOT NULL,
    Nom nvarchar(255) NOT NULL,
    DatePiece datetime NOT NULL,
    Contenu varbinary(max) NOT NULL,
    CONSTRAINT PK_PieceLrar PRIMARY KEY (IdEnveloppe, Nature),
    CONSTRAINT UQ_PieceLrar_Numero UNIQUE (Numero, Nature)
);

CREATE TABLE edi.DemandeLrar (
    IdEnveloppe int NOT NULL,
    Nature varchar(16) NOT NULL CHECK (Nature IN ('Remboursement','Renvoi')),
    CodeGreffe varchar(5) NOT NULL,
    Numero varchar(13) NOT NULL,
    DateStatut datetime NOT NULL,
    IdDiligence int NULL,
    Editions nvarchar(max) NULL,
    CONSTRAINT PK_DemandeLrar PRIMARY KEY (IdEnveloppe, Nature),
    CONSTRAINT CK_DemandeLrar CHECK (
        (Nature='Remboursement' AND IdDiligence IS NULL AND Editions IS NULL) OR
        (Nature='Renvoi' AND IdDiligence IS NOT NULL AND Editions IS NOT NULL AND ISJSON(Editions)=1 AND Editions <> '[]'))
);
