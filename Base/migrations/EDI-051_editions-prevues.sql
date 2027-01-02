-- EDI-051 : CE QUI EST PREVU A L'EDITION (lot 35 du plan-ed72ac5b, 01/01/2027 ; docs/reconstruction/modele-v3/maquettes-modele.md).
-- apres: EDI-050, EDI-042, PCOL-003, RCS-014
--
--     edi.EditionParEvenement   les documents qu'un evenement de procedure fait partir
--     edi.EditionParEcran       les documents qu'un ecran propose d'office, et leurs reglages
--     edi.VariableEdition       une valeur saisie pour les documents d'une demande
--     edi.ModeleEdition         recoit les types de document de la premiere generation de RIG v2 (Genre « Ligne »)
--     edi.LigneEdition          recoit les types de surete choisis pour un etat (Selection)
--     rcs.Demande               recoit « arrivee par un echange » (EstRecueParEchange)
SET XACT_ABORT ON;

CREATE TABLE edi.EditionParEvenement (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EditionParEvenement PRIMARY KEY,
    TypeEvenement nvarchar(10) NOT NULL CONSTRAINT FK_EditionParEvenement_TypeEvenement REFERENCES pcol.TypeEvenement (Code),
    Famille nvarchar(1) NOT NULL,               -- la famille de l'evenement : P procedure, J jugement, B, C...
    CodeModele nvarchar(40) NOT NULL,           -- edi.ModeleEdition.Code ; RIG v2 en nomme que le greffe n'a plus
    Destinataires nvarchar(250) NULL,           -- a qui et comment (« DEBITEUR=LRAR »)
    Condition nvarchar(250) NULL,
    Parametres nvarchar(100) NULL,              -- remplace un reglage du modele
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_EditionParEvenement_IdV2 ON edi.EditionParEvenement (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EditionParEvenement_TypeEvenement ON edi.EditionParEvenement (TypeEvenement, Famille);

CREATE TABLE edi.EditionParEcran (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EditionParEcran PRIMARY KEY,
    CodeProcessus nvarchar(40) NOT NULL,
    CodeModele nvarchar(50) NOT NULL,
    ModeSelection nvarchar(40) NOT NULL,        -- quand elle part (« Validee »)
    NomImprimante nvarchar(50) NULL,
    Sceau nvarchar(50) NULL,
    Bac nvarchar(10) NOT NULL,
    TypeCourriel nvarchar(40) NULL,             -- le courriel qui l'accompagne (soc.ModeleMessage.Type)
    Ordre int NULL,
    NombreExemplaires int NULL,
    EstDifferee bit NOT NULL CONSTRAINT DF_EditionParEcran_EstDifferee DEFAULT 0,
    EstRectoVerso bit NOT NULL CONSTRAINT DF_EditionParEcran_EstRectoVerso DEFAULT 0,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_EditionParEcran_IdV2 ON edi.EditionParEcran (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EditionParEcran_CodeProcessus ON edi.EditionParEcran (CodeProcessus, ModeSelection);

CREATE TABLE edi.VariableEdition (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_VariableEdition PRIMARY KEY,
    IdDemande int NOT NULL CONSTRAINT FK_VariableEdition_Demande REFERENCES rcs.Demande (Id) ON DELETE CASCADE,
    Nom nvarchar(50) NOT NULL,                  -- RIG v2 en a laisse huit sans nom
    Valeur nvarchar(max) NOT NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_VariableEdition_IdV2 ON edi.VariableEdition (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_VariableEdition_IdDemande ON edi.VariableEdition (IdDemande, Nom);

-- « Edition » : un type du moteur actuel. « Ligne » : un type de la premiere generation, que les lignes d'edition designent ; il n'est pas au catalogue.
ALTER TABLE edi.ModeleEdition ADD
    Genre nvarchar(10) NOT NULL CONSTRAINT DF_ModeleEdition_Genre DEFAULT N'Edition' CONSTRAINT CK_ModeleEdition_Genre CHECK (Genre IN (N'Edition', N'Ligne')),
    EstPieceDuDossier bit NOT NULL CONSTRAINT DF_ModeleEdition_EstPieceDuDossier DEFAULT 0;              -- son document se montre parmi les pieces du dossier

ALTER TABLE edi.LigneEdition ADD Selection nvarchar(1000) NULL;                                          -- « GAGE,WARRANT » : les types choisis, dans l'ordre ; vide : tous

ALTER TABLE rcs.Demande ADD EstRecueParEchange bit NOT NULL CONSTRAINT DF_Demande_EstRecueParEchange DEFAULT 0;
GO
CREATE INDEX IX_Demande_EstRecueParEchange ON rcs.Demande (Id) WHERE EstRecueParEchange = 1;

-- Une base deja importee garde ses lignes : ces deux colonnes se remplissent depuis sa copie des tables de RIG v2. Une base neuve n'a rien ici, l'import les donne.
IF OBJECT_ID(N'v2.EDI_DOSSIER') IS NOT NULL
    EXEC (N'UPDATE d SET EstRecueParEchange = 1 FROM rcs.Demande AS d WHERE d.IdV2 IS NOT NULL AND EXISTS (SELECT 1 FROM v2.EDI_DOSSIER AS e WHERE e.EDIDO_ID_DMND = d.IdV2);');
IF OBJECT_ID(N'v2.PRECISER_SELECTION') IS NOT NULL
    EXEC (N'UPDATE l SET Selection = c.Types FROM edi.LigneEdition AS l JOIN (
        SELECT X_SLCTN_ID_LGEDT AS Id, STRING_AGG(CONVERT(varchar(max), RTRIM(X_SLCTN_TYPE)), '','') WITHIN GROUP (ORDER BY X_SLCTN_ID_X_SLCTN) AS Types
        FROM v2.PRECISER_SELECTION WHERE X_SLCTN_TYPE <> ''ADRESSE'' GROUP BY X_SLCTN_ID_LGEDT) AS c ON c.Id = l.IdV2;');
