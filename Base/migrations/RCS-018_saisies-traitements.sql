-- apres: RCS-017_types-commandes
-- RCS-018 -- CE QU'UNE DEMANDE OUVERTE PORTE DEJA, ET LE TRAITEMENT QUI LA FAIT (lot 29 du plan-ed72ac5b, 29/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.6, explique dans guichet.md).
--     rcs.SaisieDemande      une valeur tapee dans une demande pas encore validee (ETAPE, OPERATION et ULT, les trois etages de l'ecran de RIG v2)
--     rcs.Traitement         le nom d'un traitement de RIG v2, et le registre qu'il tient (MODELE_PROCESSUS)
--     rcs.DepotOrdonnance    le depot qu'une ordonnance signee entraine au registre (PARAMETRAGE_OP_RCS)

CREATE TABLE rcs.SaisieDemande (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_SaisieDemande PRIMARY KEY,
    IdDemande int NOT NULL CONSTRAINT FK_SaisieDemande_Demande REFERENCES rcs.Demande (Id),
    Rang int NOT NULL,                          -- l'ordre des champs a l'ecran, dans toute la demande
    Etape nvarchar(10) NOT NULL,                -- « ETB_SIEGE », et la combientieme : un transfert a deux sieges
    Occurrence int NOT NULL,
    Operation nvarchar(10) NOT NULL,
    Champ nvarchar(10) NOT NULL,
    TableVisee nvarchar(32) NULL,               -- la table et la colonne de RIG v2 que la valeur remplit (« INSCRIT_PM », « DUREE ») : ce qui dit ce que la valeur est
    ColonneVisee nvarchar(32) NULL,
    Valeur nvarchar(max) NULL,
    IdV2 int NULL,
    CONSTRAINT UQ_SaisieDemande_Rang UNIQUE (IdDemande, Rang)
);
CREATE UNIQUE INDEX UX_SaisieDemande_IdV2 ON rcs.SaisieDemande (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_SaisieDemande_TableVisee ON rcs.SaisieDemande (TableVisee) INCLUDE (IdDemande);      -- « ce client est-il choisi dans une demande ouverte ? »

CREATE TABLE rcs.Traitement (
    Code nvarchar(40) NOT NULL CONSTRAINT PK_Traitement PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Traitement_EstActif DEFAULT 1,
    TypeRegistre nvarchar(10) NULL CONSTRAINT FK_Traitement_TypeRegistre REFERENCES rcs.TypeRegistre (Code),
    CodesArticles nvarchar(max) NULL            -- les articles que ses operations ajoutent a la demande (code RIG, separes par « | ») : l'edition des tarifs les rapproche
);
CREATE INDEX IX_Traitement_TypeRegistre ON rcs.Traitement (TypeRegistre);

CREATE TABLE rcs.DepotOrdonnance (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_DepotOrdonnance PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_DepotOrdonnance_EstActif DEFAULT 1,
    CodeFonction nvarchar(40) NULL,             -- le traitement qui ecrit le depot (« DAS », « DPR »)
    CodesTarif nvarchar(256) NULL               -- les articles que le depot facture en plus, separes par « ; »
);
GO

-- L'evenement du registre nommait deja son depot (OPDAS, OPDPR). Comme FK_Demande_TypeDemande (RCS-017) : une base deja importee recoit la cle sans relire ses lignes, l'import suivant la rend fiable.
IF EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE ParametreOperation IS NOT NULL)
    ALTER TABLE rcs.TypeEvenementRegistre WITH NOCHECK ADD CONSTRAINT FK_TypeEvenementRegistre_DepotOrdonnance FOREIGN KEY (ParametreOperation) REFERENCES rcs.DepotOrdonnance (Code);
ELSE
    ALTER TABLE rcs.TypeEvenementRegistre ADD CONSTRAINT FK_TypeEvenementRegistre_DepotOrdonnance FOREIGN KEY (ParametreOperation) REFERENCES rcs.DepotOrdonnance (Code);
CREATE INDEX IX_TypeEvenementRegistre_ParametreOperation ON rcs.TypeEvenementRegistre (ParametreOperation);
