-- apres: RCS-011_casier
-- RCS-012 -- LES PASSAGES AU CENTRE DE FORMALITES, LES NOTES ET LES PETITES LISTES DU REGISTRE (lot 27 du plan-ed72ac5b, 24/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.3 et
-- § 4.4, explique dans registre.md § 10).
--     rcs.PassageCfe             une liasse recue d'un centre de formalites, avec son signataire et sa correspondance (PASSAGE_CFE et INFO_CFE, une seule ligne)
--     rcs.Note                   une note du greffe sur un dossier, une action ou une inscription de suretes (trois tables de RIG v2)
--     rcs.SaisineJuge            une saisine du juge commis a la surveillance du registre
--     rcs.PieceParDefaut         une piece deposee d'office avec un evenement
--     rcs.RegistreAuthentique    un registre chronologique scelle
--   Une action et une inscription visaient deja leur passage et leur registre par leur numero de RIG v2 ; elles les visent maintenant par une cle.

CREATE TABLE rcs.PassageCfe (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PassageCfe PRIMARY KEY,
    CentreFormalites nvarchar(1) NOT NULL,      -- liste CFE de RIG v2, jusqu'a rcs.CentreFormalites (lot 24) : G le greffe, C, M, J l'INPI, X...
    TypeLiasse nvarchar(5) NULL,                -- liste TYPE_LIASSE_CFE, jusqu'a rcs.TypeLiasse (lot 24)
    NumeroLiaison nvarchar(14) NULL,
    AncienNumeroLiaison nvarchar(14) NULL,      -- celui d'avant le numero a quatorze caracteres
    SirenDeclare nvarchar(9) NULL,              -- celui que la liasse porte
    DateCfe datetime2(3) NULL,
    ModifieLe datetime2(3) NULL,                -- le jour d'une correction de la formalite
    EstDirect bit NOT NULL CONSTRAINT DF_PassageCfe_EstDirect DEFAULT 0,
    EstTransmisEdi bit NOT NULL CONSTRAINT DF_PassageCfe_EstTransmisEdi DEFAULT 0,
    EstDematerialise bit NOT NULL CONSTRAINT DF_PassageCfe_EstDematerialise DEFAULT 0,
    EstChambreCommerce bit NOT NULL CONSTRAINT DF_PassageCfe_EstChambreCommerce DEFAULT 0,          -- la liasse concerne aussi cette chambre
    EstChambreMetiers bit NOT NULL CONSTRAINT DF_PassageCfe_EstChambreMetiers DEFAULT 0,
    EstChambreAgriculture bit NOT NULL CONSTRAINT DF_PassageCfe_EstChambreAgriculture DEFAULT 0,
    -- Le signataire de la liasse et l'adresse ou lui repondre.
    Signataire nvarchar(120) NULL,
    QualiteSignataire nvarchar(20) NULL,
    EstSignataireTiers bit NULL,                -- ni le representant legal ni le declarant ; NULL : la liasse ne le dit pas
    LieuSignature nvarchar(32) NULL,
    DateSignature datetime2(3) NULL,
    IdAdresseSignataire int NULL CONSTRAINT FK_PassageCfe_AdresseSignataire REFERENCES rcs.Adresse (Id),
    Correspondant nvarchar(100) NULL,
    IdAdresseCorrespondance int NULL CONSTRAINT FK_PassageCfe_AdresseCorrespondance REFERENCES rcs.Adresse (Id),
    Telephone nvarchar(14) NULL,
    SecondTelephone nvarchar(14) NULL,
    Telecopie nvarchar(14) NULL,
    Courriel nvarchar(80) NULL,
    Observations nvarchar(300) NULL,
    EstIncomplet bit NOT NULL CONSTRAINT DF_PassageCfe_EstIncomplet DEFAULT 0,
    EstNonDiffusable bit NOT NULL CONSTRAINT DF_PassageCfe_EstNonDiffusable DEFAULT 0,  -- le declarant refuse la diffusion au public
    -- Ses fichiers dans la GED, comme rcs.ActeDepose.GuidDocument, jusqu'a doc.Document (lot 9).
    GuidLiasse uniqueidentifier NULL,
    PagesLiasse int NULL,
    GuidFeuillet1 uniqueidentifier NULL,         -- le premier feuillet de la liasse, renvoye corrige
    PagesFeuillet1 int NULL,
    GuidPieces uniqueidentifier NULL,
    PagesPieces int NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_PassageCfe_IdV2 ON rcs.PassageCfe (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_PassageCfe_NumeroLiaison ON rcs.PassageCfe (NumeroLiaison) WHERE NumeroLiaison IS NOT NULL;
CREATE INDEX IX_PassageCfe_IdAdresseSignataire ON rcs.PassageCfe (IdAdresseSignataire);
CREATE INDEX IX_PassageCfe_IdAdresseCorrespondance ON rcs.PassageCfe (IdAdresseCorrespondance);

CREATE TABLE rcs.Note (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Note PRIMARY KEY,
    IdDossier int NULL CONSTRAINT FK_Note_Dossier REFERENCES rcs.Dossier (Id),
    IdAction int NULL CONSTRAINT FK_Note_Action REFERENCES rcs.Action (Id),
    IdInscription int NULL,                     -- une inscription de suretes : vise rec.Inscription, jusqu'a rcs.Surete
    Ordre int NULL,
    Texte nvarchar(max) NULL,
    Origine nvarchar(1) NULL,                   -- d'ou vient la note d'une action : B, H (RIG v2 n'en dit pas plus)
    EstDiffusable bit NULL,                     -- NULL : la note d'un dossier, que le greffe garde pour lui
    EstDiffusablePremierExtrait bit NULL,
    EcriteLe datetime2(3) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_Note_Objet CHECK (CASE WHEN IdDossier IS NULL THEN 0 ELSE 1 END + CASE WHEN IdAction IS NULL THEN 0 ELSE 1 END + CASE WHEN IdInscription IS NULL THEN 0 ELSE 1 END <= 1)  -- aucun : la note d'une action supprimee, comme dans RIG v2
);
CREATE UNIQUE INDEX UX_Note_IdV2 ON rcs.Note (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Note_IdDossier ON rcs.Note (IdDossier) WHERE IdDossier IS NOT NULL;
CREATE INDEX IX_Note_IdAction ON rcs.Note (IdAction) WHERE IdAction IS NOT NULL;
CREATE INDEX IX_Note_IdInscription ON rcs.Note (IdInscription) WHERE IdInscription IS NOT NULL;

CREATE TABLE rcs.SaisineJuge (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_SaisineJuge PRIMARY KEY,
    IdAction int NOT NULL CONSTRAINT FK_SaisineJuge_Action REFERENCES rcs.Action (Id),
    Ordre int NOT NULL,
    Etat nvarchar(1) NOT NULL CONSTRAINT CK_SaisineJuge_Etat CHECK (Etat IN (N'2', N'3', N'5', N'6', N'7', N'8', N'9')), -- ListeDeCodes.Fermees (ETAT_JUGE_RCS)
    DateJuge date NULL,                         -- communiquee au juge
    DateParquet date NULL,                      -- communiquee au parquet
    DateDecision date NULL,
    NumeroDecision nvarchar(10) NULL,
    TypeDecision nvarchar(10) NULL,             -- liste TYPE_DECISION, jusqu'a pcol.TypeDecision (lot 21)
    SensDecision nvarchar(5) NULL,              -- liste SENS_GENERAL, jusqu'a pcol.SensDecision (lot 21)
    EstCompetenceCivile bit NOT NULL CONSTRAINT DF_SaisineJuge_EstCompetenceCivile DEFAULT 0,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_SaisineJuge_IdV2 ON rcs.SaisineJuge (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_SaisineJuge_IdAction ON rcs.SaisineJuge (IdAction, Ordre);

CREATE TABLE rcs.PieceParDefaut (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PieceParDefaut PRIMARY KEY,
    TypeEvenement nvarchar(5) NOT NULL CONSTRAINT FK_PieceParDefaut_TypeEvenement REFERENCES rcs.TypeEvenementRegistre (Code),
    TypeActe nvarchar(16) NOT NULL CONSTRAINT FK_PieceParDefaut_TypeActe REFERENCES rcs.TypeActe (Code),
    FamilleForme nvarchar(1) NULL,              -- pour les seules formes juridiques de cette famille (ref.FormeJuridique.CompatibilitePiece) ; NULL : toutes
    CodeProcessus nvarchar(10) NULL,            -- pour ce seul traitement (DAS)
    Ordre int NOT NULL,
    IdV2 nvarchar(50) NULL                      -- « AACA_PVCA »
);
CREATE UNIQUE INDEX UX_PieceParDefaut_IdV2 ON rcs.PieceParDefaut (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_PieceParDefaut_TypeEvenement ON rcs.PieceParDefaut (TypeEvenement, Ordre);
CREATE INDEX IX_PieceParDefaut_TypeActe ON rcs.PieceParDefaut (TypeActe);

CREATE TABLE rcs.RegistreAuthentique (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_RegistreAuthentique PRIMARY KEY,
    Numero nvarchar(9) NOT NULL,                -- « 2026/0056 »
    IdLigneEdition int NULL,                    -- son edition ; vise v2.LIGNE_EDITION
    IdCompte int NULL CONSTRAINT FK_RegistreAuthentique_Compte REFERENCES soc.Compte (Id),
    CertifieLe datetime2(3) NULL,
    Premier nvarchar(50) NULL,                  -- « F26/008925 », comme sed.RegistreChronologique
    Dernier nvarchar(50) NULL,
    Du datetime2(3) NULL,
    Au datetime2(3) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_RegistreAuthentique_IdV2 ON rcs.RegistreAuthentique (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_RegistreAuthentique_Numero ON rcs.RegistreAuthentique (Numero);
CREATE INDEX IX_RegistreAuthentique_IdCompte ON rcs.RegistreAuthentique (IdCompte);
CREATE INDEX IX_RegistreAuthentique_IdLigneEdition ON rcs.RegistreAuthentique (IdLigneEdition);
CREATE INDEX IX_RegistreAuthentique_Au ON rcs.RegistreAuthentique (Au);
-- Une base ou les actions et les inscriptions sont deja importees recoit ces cles SANS relire ses lignes : les passages et les registres n'arrivent qu'a l'import suivant, qui les relit alors
-- et rend la cle fiable (MoteurImport.FiabiliserClesAsync). Une base neuve les a fiables tout de suite.
IF EXISTS (SELECT 1 FROM rcs.Action WHERE IdPassageCfe IS NOT NULL)
    ALTER TABLE rcs.Action WITH NOCHECK ADD CONSTRAINT FK_Action_PassageCfe FOREIGN KEY (IdPassageCfe) REFERENCES rcs.PassageCfe (Id);
ELSE
    ALTER TABLE rcs.Action ADD CONSTRAINT FK_Action_PassageCfe FOREIGN KEY (IdPassageCfe) REFERENCES rcs.PassageCfe (Id);
IF EXISTS (SELECT 1 FROM rcs.InscriptionRegistre WHERE IdRegistreAuthentique IS NOT NULL)
    ALTER TABLE rcs.InscriptionRegistre WITH NOCHECK ADD CONSTRAINT FK_InscriptionRegistre_RegistreAuthentique FOREIGN KEY (IdRegistreAuthentique) REFERENCES rcs.RegistreAuthentique (Id);
ELSE
    ALTER TABLE rcs.InscriptionRegistre ADD CONSTRAINT FK_InscriptionRegistre_RegistreAuthentique FOREIGN KEY (IdRegistreAuthentique) REFERENCES rcs.RegistreAuthentique (Id);
