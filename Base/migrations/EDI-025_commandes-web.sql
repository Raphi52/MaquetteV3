-- EDI-025 : LES COMMANDES PASSEES SUR LE SITE, AU GUICHET OU CHEZ INFOGREFFE (lot 24 du plan-ed72ac5b, 01/01/2027 ; docs/reconstruction/modele-v3/echanges.md § 2, modele-cible.md § 4.15).
-- apres: EDI-024, RCS-017
--
-- Ce que le client a tape (SIREN, denomination, son nom) reste ecrit sur la commande : il ne designe un dossier qu'une fois la commande validee, par sa demande.

CREATE TABLE edi.CommandeWeb (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_CommandeWeb PRIMARY KEY,
    IdDemande int NULL CONSTRAINT FK_CommandeWeb_Demande REFERENCES rcs.Demande (Id),
    IdFluxEntrant int NULL,                     -- le fichier recu d'Infogreffe, dans la base commune
    CodeGreffe nvarchar(4) NOT NULL,
    Origine nvarchar(3) NOT NULL CONSTRAINT CK_CommandeWeb_Origine CHECK (Origine IN (N'IG', N'SL', N'MAN')),   -- Infogreffe, le site du greffe, une saisie au guichet
    Reference nvarchar(100) NOT NULL,           -- la meme pour toutes les commandes d'une enveloppe
    NumeroSuivi nvarchar(100) NOT NULL,
    CommandeeLe datetime2(3) NOT NULL,
    TypeMedia nvarchar(50) NULL,
    Famille tinyint NOT NULL CONSTRAINT CK_CommandeWeb_Famille CHECK (Famille IN (2, 5, 11, 12, 13)),           -- eTypeCommande (InfogreffeXsd.cs)
    TypeProduit nvarchar(10) NOT NULL,
    NombreExemplaires smallint NOT NULL CONSTRAINT DF_CommandeWeb_NombreExemplaires DEFAULT 1,
    Commentaire nvarchar(500) NULL,
    Siren nvarchar(9) NULL,
    Denomination nvarchar(255) NULL,
    NomRequerant nvarchar(255) NULL,
    IdAdresse int NULL CONSTRAINT FK_CommandeWeb_Adresse REFERENCES rcs.Adresse (Id),
    IdAdresseCorrigee int NULL CONSTRAINT FK_CommandeWeb_AdresseCorrigee REFERENCES rcs.Adresse (Id),           -- corrigee par un agent : c'est elle qu'on imprime
    Flux varbinary(max) NULL,                   -- le XML recu
    Etat nvarchar(1) NOT NULL CONSTRAINT CK_CommandeWeb_Etat CHECK (Etat IN (N'S', N'A', N'T', N'V', N'R')),    -- en saisie, a traiter, en attente, validee, rejetee
    Motif nvarchar(500) NULL,
    TraiteeLe datetime2(3) NULL,
    RepondueLe datetime2(3) NULL,               -- la reponse est partie a Infogreffe
    IdCompte int NULL CONSTRAINT FK_CommandeWeb_Compte REFERENCES soc.Compte (Id),
    CreeLe datetime2(3) NOT NULL,
    ModifieeLe datetime2(3) NOT NULL,
    IdV2 int NULL,
    CONSTRAINT UQ_CommandeWeb_Suivi UNIQUE (CodeGreffe, Reference, NumeroSuivi)
);
CREATE UNIQUE INDEX UX_CommandeWeb_IdV2 ON edi.CommandeWeb (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_CommandeWeb_IdDemande ON edi.CommandeWeb (IdDemande) WHERE IdDemande IS NOT NULL;
CREATE INDEX IX_CommandeWeb_IdAdresse ON edi.CommandeWeb (IdAdresse) WHERE IdAdresse IS NOT NULL;
CREATE INDEX IX_CommandeWeb_IdAdresseCorrigee ON edi.CommandeWeb (IdAdresseCorrigee) WHERE IdAdresseCorrigee IS NOT NULL;
CREATE INDEX IX_CommandeWeb_IdCompte ON edi.CommandeWeb (IdCompte) WHERE IdCompte IS NOT NULL;
CREATE INDEX IX_CommandeWeb_Etat ON edi.CommandeWeb (Etat, CommandeeLe) INCLUDE (Origine, Famille);
