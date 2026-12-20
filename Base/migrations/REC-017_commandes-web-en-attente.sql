-- Commandes web. Les choix validés sont nécessaires tant que l'enveloppe attend.
-- NéoRIG 75b5223b3 TraiterLotCommandesWebService.cs:243-258 : aucune reconstruction depuis le flux.
-- Les clés V2 ne sont disponibles qu'après la reprise du greffe (ReglesLuesParLaV3.cs:564-568).
-- apres: REC-012
CREATE TABLE rec.EditionCommandeWeb (
    IdCommande int NOT NULL,
    IdDemande int NOT NULL,
    Choix nvarchar(max) NOT NULL,
    CONSTRAINT PK_EditionCommandeWeb PRIMARY KEY (IdCommande, IdDemande),
    CONSTRAINT CK_EditionCommandeWeb_Choix CHECK (ISJSON(Choix) = 1)
);
