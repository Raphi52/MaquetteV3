-- apres: RCS-012_passages
-- RCS-013 -- LES SURETES (lot 28 du plan-ed72ac5b, 25/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.5, explique dans registre.md § 11).
--   RIG v2 range une inscription de privilege dans une quinzaine de tables. Ici :
--     rcs.Surete                 l'inscription, SA creance et, d'un warrant, ses clauses (INSCRIPTION, CREANCE_END, WARRANT : une ligne)
--     rcs.PartieSurete           qui y est partie : debiteur, creancier et son domicile elu, societe emettrice, autre acteur (six tables). Son nom est une identite (rcs.Identite), celui de
--                                l'epoque ; lue avec lui par rcs.PartieSureteNommee
--     rcs.BienGreve, rcs.PartsNanties (son nom : rcs.PartsNantiesNommees)
--     rcs.FormaliteSurete        chaque passage au registre : l'inscription, une mention en marge, la radiation (trois tables)
--     rcs.ActeSurete             l'acte presente a l'appui
--     rcs.CommandeEtatSurete     un etat d'endettement commande
--     rcs.Navire, rcs.CoproprieteNavire
--     rcs.ReglageSurete, rcs.ActeParTypeSurete et cinq listes de codes
--   UNE DETTE SE RELIE A UN DOSSIER PAR LA PERSONNE (PersonnesRcs.MemePersonne), jamais par le numero de l'identite.
--   Et le reste du registre que RIG v2 gardait encore : rcs.ContratAppui, rcs.PieceParForme, rcs.TypeRegistre, rcs.TypePatrimoine.

-- ---------------------------------------------------------------------------------------------------- Les listes
CREATE TABLE rcs.TypeSurete (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeSurete PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeSurete_EstActif DEFAULT 1,
    CodeNational nvarchar(2) NULL,              -- sa categorie au registre national des suretes mobilieres (RSM)
    CodeCommandeWeb nvarchar(16) NULL,          -- le code que porte une commande du site ; un code peut couvrir deux types
    -- Ses reglages d'origine, lus quand rcs.ReglageSurete n'en a pas.
    SerieNumero nvarchar(5) NULL,
    ValiditeAnnees nvarchar(2) NULL,
    ValiditeMois nvarchar(2) NULL,
    MoisAvantDiffusion nvarchar(2) NULL,
    JoursAvantDiffusion nvarchar(3) NULL,
    AvecFraisPostaux bit NOT NULL CONSTRAINT DF_TypeSurete_AvecFraisPostaux DEFAULT 0,
    EstRenouvelable bit NOT NULL CONSTRAINT DF_TypeSurete_EstRenouvelable DEFAULT 0,
    EstMontantObligatoire bit NULL
);
CREATE TABLE rcs.TypeMentionSurete (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeMentionSurete PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeMentionSurete_EstActif DEFAULT 1,
    TexteParDefaut nvarchar(1020) NULL,
    -- Ce que la mention fait : l'article a facturer en depend.
    EstRenouvellement bit NULL,
    EstContestation bit NULL,
    EstSubrogation bit NULL,
    EstRadiationPartielle bit NULL
);
CREATE TABLE rcs.TypeActeSurete (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeActeSurete PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeActeSurete_EstActif DEFAULT 1,
    TexteParDefaut nvarchar(max) NULL,
    EstDateObligatoire bit NOT NULL CONSTRAINT DF_TypeActeSurete_EstDateObligatoire DEFAULT 0,
    TypesPiece nvarchar(250) NULL               -- les pieces d'une demande dematerialisee qui le donnent, « ;RSM-CESSION_AUTH; »
);
CREATE TABLE rcs.CategorieBien (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_CategorieBien PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_CategorieBien_EstActif DEFAULT 1
);
CREATE TABLE rcs.TypeBien (
    Code nvarchar(3) NOT NULL CONSTRAINT PK_TypeBien PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeBien_EstActif DEFAULT 1
);
CREATE TABLE rcs.TypeRegistre (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_TypeRegistre PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeRegistre_EstActif DEFAULT 1,
    CodeInfogreffe nvarchar(10) NULL
);
CREATE TABLE rcs.TypePatrimoine (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypePatrimoine PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypePatrimoine_EstActif DEFAULT 1,
    TexteDeLoi nvarchar(250) NULL
);

-- ---------------------------------------------------------------------------------------------------- Les reglages et les regles du greffe
CREATE TABLE rcs.ReglageSurete (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ReglageSurete PRIMARY KEY,
    TypeSurete nvarchar(5) NULL CONSTRAINT FK_ReglageSurete_TypeSurete REFERENCES rcs.TypeSurete (Code),   -- NULL : tous les types
    Nom nvarchar(25) NOT NULL,
    Valeur nvarchar(1024) NOT NULL,
    DateActivation date NOT NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ReglageSurete_IdV2 ON rcs.ReglageSurete (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_ReglageSurete_Nom ON rcs.ReglageSurete (TypeSurete, Nom, DateActivation);

CREATE TABLE rcs.ActeParTypeSurete (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ActeParTypeSurete PRIMARY KEY,
    TypeSurete nvarchar(5) NOT NULL CONSTRAINT FK_ActeParTypeSurete_TypeSurete REFERENCES rcs.TypeSurete (Code),
    TypeActe nvarchar(5) NOT NULL CONSTRAINT FK_ActeParTypeSurete_TypeActe REFERENCES rcs.TypeActeSurete (Code),
    EstAdmisInscription bit NOT NULL CONSTRAINT DF_ActeParTypeSurete_EstAdmisInscription DEFAULT 0,
    EstAdmisRadiation bit NOT NULL CONSTRAINT DF_ActeParTypeSurete_EstAdmisRadiation DEFAULT 0,
    EstAuteurObligatoire bit NOT NULL CONSTRAINT DF_ActeParTypeSurete_EstAuteurObligatoire DEFAULT 0,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ActeParTypeSurete_IdV2 ON rcs.ActeParTypeSurete (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_ActeParTypeSurete_Couple ON rcs.ActeParTypeSurete (TypeSurete, TypeActe);
CREATE INDEX IX_ActeParTypeSurete_TypeActe ON rcs.ActeParTypeSurete (TypeActe);

CREATE TABLE rcs.PieceParForme (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PieceParForme PRIMARY KEY,
    FormeJuridique nvarchar(10) NOT NULL CONSTRAINT FK_PieceParForme_FormeJuridique REFERENCES ref.FormeJuridique (Code),
    TypeActe nvarchar(16) NOT NULL CONSTRAINT FK_PieceParForme_TypeActe REFERENCES rcs.TypeActe (Code),
    Ordre int NOT NULL,
    Exigence nvarchar(1) NOT NULL CONSTRAINT CK_PieceParForme_Exigence CHECK (Exigence IN (N'0', N'1', N'2', N'3', N'4', N'5', N'6', N'7')),   -- ListeDeCodes.Fermees (COMPATIBLE_DCA)
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_PieceParForme_IdV2 ON rcs.PieceParForme (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_PieceParForme_Couple ON rcs.PieceParForme (FormeJuridique, TypeActe);
CREATE INDEX IX_PieceParForme_TypeActe ON rcs.PieceParForme (TypeActe);

-- ---------------------------------------------------------------------------------------------------- Le navire
CREATE TABLE rcs.Navire (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Navire PRIMARY KEY,
    EstNavire bit NULL,                         -- un navire (de mer) ; faux : un bateau (de riviere)
    EstDerniere bit NULL,                       -- sa derniere fiche : RIG v2 en ecrit une a chaque changement
    Nom nvarchar(70) NOT NULL,
    Abrege nvarchar(12) NOT NULL,               -- l'immatriculation d'un bateau de riviere
    NumeroEnregistrement nvarchar(6) NULL,
    NumeroMatriculeDouane nvarchar(5) NULL,
    NumeroOmi nvarchar(7) NULL,
    NumeroCoque nvarchar(15) NULL,              -- CIN, HIN ou WIN
    DateImmatriculation date NULL,
    LieuImmatriculation nvarchar(35) NULL,
    Port nvarchar(2) NULL,
    Registre nvarchar(50) NULL,
    DomaineCommerce nvarchar(50) NULL CONSTRAINT CK_Navire_DomaineCommerce CHECK (DomaineCommerce IN (N'AQUACULT', N'COMMERCE', N'NAVIREETAT', N'PECHE', N'PLAISANCE')),   -- ListeDeCodes.Fermees
    Longueur decimal(18, 6) NULL,
    Jauge decimal(18, 6) NULL,
    Nationalite nvarchar(15) NULL,
    NomGardien nvarchar(70) NULL,
    Proprietaire nvarchar(max) NULL,
    Historique nvarchar(max) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Navire_IdV2 ON rcs.Navire (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Navire_NumeroEnregistrement ON rcs.Navire (NumeroEnregistrement);

CREATE TABLE rcs.CoproprieteNavire (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_CoproprieteNavire PRIMARY KEY,
    IdNavire int NOT NULL CONSTRAINT FK_CoproprieteNavire_Navire REFERENCES rcs.Navire (Id),
    IdIdentite int NOT NULL CONSTRAINT FK_CoproprieteNavire_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_CoproprieteNavire_Adresse REFERENCES rcs.Adresse (Id),
    Part decimal(18, 6) NOT NULL,               -- en pour cent
    EstGerant bit NOT NULL CONSTRAINT DF_CoproprieteNavire_EstGerant DEFAULT 0,
    DateDebut date NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_CoproprieteNavire_IdV2 ON rcs.CoproprieteNavire (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_CoproprieteNavire_IdNavire ON rcs.CoproprieteNavire (IdNavire);
CREATE INDEX IX_CoproprieteNavire_IdIdentite ON rcs.CoproprieteNavire (IdIdentite);
CREATE INDEX IX_CoproprieteNavire_IdAdresse ON rcs.CoproprieteNavire (IdAdresse);

-- ---------------------------------------------------------------------------------------------------- La surete
CREATE TABLE rcs.Surete (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Surete PRIMARY KEY,
    TypeSurete nvarchar(5) NOT NULL CONSTRAINT FK_Surete_TypeSurete REFERENCES rcs.TypeSurete (Code),
    NumeroInscription nvarchar(11) NOT NULL,    -- « 2026V000008 »
    NumeroRegistre nvarchar(10) NULL,           -- « 26e0001994 » ; NULL avant 2001
    IdSuretePrecedente int NULL CONSTRAINT FK_Surete_Precedente REFERENCES rcs.Surete (Id),   -- celle qu'elle renouvelle
    IdNavire int NULL CONSTRAINT FK_Surete_Navire REFERENCES rcs.Navire (Id),
    DateInscription date NOT NULL,
    DateEffet date NULL,
    DatePeremption date NULL,
    DateDiffusion date NOT NULL,
    EstRenouvelable bit NOT NULL CONSTRAINT DF_Surete_EstRenouvelable DEFAULT 0,
    EstParTransfert bit NOT NULL CONSTRAINT DF_Surete_EstParTransfert DEFAULT 0,
    ModifieeLe date NULL,
    -- La creance garantie. EstLiquide NULL : l'inscription n'en a pas (65 000 sur 258 700, d'avant 2001).
    EstLiquide bit NULL,
    MontantTotal decimal(19, 4) NULL,
    MontantPrincipal decimal(19, 4) NULL,
    MontantAccessoires decimal(19, 4) NULL,
    Monnaie nvarchar(3) NULL CONSTRAINT FK_Surete_Monnaie REFERENCES ref.Monnaie (Code),
    TauxInteret nvarchar(64) NULL,              -- « 4,85 », ou une phrase
    DateExpiration date NULL,                   -- son exigibilite
    DateEcheance date NULL,
    Duree nvarchar(35) NULL,
    EstSaufMemoire bit NOT NULL CONSTRAINT DF_Surete_EstSaufMemoire DEFAULT 0,
    CreancesFutures nvarchar(256) NULL,
    AvecArticle244 bit NOT NULL CONSTRAINT DF_Surete_AvecArticle244 DEFAULT 0,                             -- code des douanes
    AvecDispositionsParticulieres bit NOT NULL CONSTRAINT DF_Surete_AvecDispositionsParticulieres DEFAULT 0,
    SontChosesAlienables bit NOT NULL CONSTRAINT DF_Surete_SontChosesAlienables DEFAULT 0,                 -- choses fongibles
    SontChosesDeplacables bit NOT NULL CONSTRAINT DF_Surete_SontChosesDeplacables DEFAULT 0,
    SontPartsAlienables bit NOT NULL CONSTRAINT DF_Surete_SontPartsAlienables DEFAULT 0,                   -- parts sociales
    AvecActionResolutoire bit NOT NULL CONSTRAINT DF_Surete_AvecActionResolutoire DEFAULT 0,
    AvecPacteCommissoire bit NOT NULL CONSTRAINT DF_Surete_AvecPacteCommissoire DEFAULT 0,
    AvecProprieteIndustrielle bit NOT NULL CONSTRAINT DF_Surete_AvecProprieteIndustrielle DEFAULT 0,       -- marque, brevet, dessin, modele
    -- Les clauses d'un warrant. EstProprietaireAvise NULL : ce n'en est pas un.
    EstProprietaireAvise bit NULL,
    EstDispenseEscompteur bit NOT NULL CONSTRAINT DF_Surete_EstDispenseEscompteur DEFAULT 0,
    QualiteDebiteur nvarchar(24) NULL CONSTRAINT CK_Surete_QualiteDebiteur CHECK (QualiteDebiteur IN (N'PROPRIETAIRE', N'LOCAT_SANS_AVIS', N'LOCAT_AVEC_AVIS')),
    DateEnvoiRecommande date NULL,
    DateOpposition date NULL,
    AvecNumeroOrdre bit NOT NULL CONSTRAINT DF_Surete_AvecNumeroOrdre DEFAULT 0,
    EstGardeAcceptee bit NOT NULL CONSTRAINT DF_Surete_EstGardeAcceptee DEFAULT 0,
    EstAlienationInterdite bit NOT NULL CONSTRAINT DF_Surete_EstAlienationInterdite DEFAULT 0,
    EstWarrantTransfere bit NOT NULL CONSTRAINT DF_Surete_EstWarrantTransfere DEFAULT 0,
    NumeroInitial nvarchar(32) NULL,            -- l'inscription d'origine d'un warrant transfere
    DateInitiale date NULL,
    LieuInitial nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Surete_IdV2 ON rcs.Surete (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_Surete_Numero ON rcs.Surete (NumeroInscription);
CREATE INDEX IX_Surete_TypeSurete ON rcs.Surete (TypeSurete, DateInscription);
CREATE INDEX IX_Surete_DateInscription ON rcs.Surete (DateInscription);
CREATE INDEX IX_Surete_IdSuretePrecedente ON rcs.Surete (IdSuretePrecedente);
CREATE INDEX IX_Surete_IdNavire ON rcs.Surete (IdNavire);
CREATE INDEX IX_Surete_Monnaie ON rcs.Surete (Monnaie);

-- ---------------------------------------------------------------------------------------------------- Qui y est partie
CREATE TABLE rcs.PartieSurete (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PartieSurete PRIMARY KEY,
    IdSurete int NOT NULL CONSTRAINT FK_PartieSurete_Surete REFERENCES rcs.Surete (Id),
    Qualite nvarchar(16) NOT NULL CONSTRAINT CK_PartieSurete_Qualite CHECK (Qualite IN (N'Debiteur', N'Creancier', N'SocieteEmettrice', N'Autre')),
    Ordre int NOT NULL,
    IdIdentite int NOT NULL CONSTRAINT FK_PartieSurete_Identite REFERENCES rcs.Identite (Id), -- son nom a la date de l'inscription
    IdAdresse int NULL CONSTRAINT FK_PartieSurete_Adresse REFERENCES rcs.Adresse (Id),
    Designation nvarchar(128) NULL,             -- le nom entier que le bordereau ecrit, a cote du patronyme et des prenoms
    CodeGreffe nvarchar(4) NULL,                -- le greffe ou elle est elle-meme immatriculee
    -- Un debiteur.
    MatriculeEmployeur nvarchar(32) NULL,
    IdCoproprieteNavire int NULL CONSTRAINT FK_PartieSurete_CoproprieteNavire REFERENCES rcs.CoproprieteNavire (Id),   -- sa part du navire greve
    -- Un creancier.
    EstSubroge bit NOT NULL CONSTRAINT DF_PartieSurete_EstSubroge DEFAULT 0,
    AvecResolution bit NOT NULL CONSTRAINT DF_PartieSurete_AvecResolution DEFAULT 0,
    DomicileElu nvarchar(max) NULL,
    IdAdresseDomicileElu int NULL CONSTRAINT FK_PartieSurete_AdresseDomicileElu REFERENCES rcs.Adresse (Id),
    -- La societe emettrice des parts nanties : son dossier au greffe, s'il en a un.
    IdDossier int NULL CONSTRAINT FK_PartieSurete_Dossier REFERENCES rcs.Dossier (Id),
    -- Un autre acteur : le depot de l'acte de sa societe.
    NumeroDepot nvarchar(32) NULL,
    DateDepot date NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_PartieSurete_IdV2 ON rcs.PartieSurete (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_PartieSurete_IdSurete ON rcs.PartieSurete (IdSurete, Qualite, Ordre) INCLUDE (IdIdentite);
CREATE INDEX IX_PartieSurete_IdIdentite ON rcs.PartieSurete (IdIdentite, Qualite) INCLUDE (IdSurete);
CREATE INDEX IX_PartieSurete_IdAdresse ON rcs.PartieSurete (IdAdresse);
CREATE INDEX IX_PartieSurete_IdAdresseDomicileElu ON rcs.PartieSurete (IdAdresseDomicileElu);
CREATE INDEX IX_PartieSurete_IdDossier ON rcs.PartieSurete (IdDossier);
CREATE INDEX IX_PartieSurete_IdCoproprieteNavire ON rcs.PartieSurete (IdCoproprieteNavire);

-- ---------------------------------------------------------------------------------------------------- Ce qui est donne en garantie
CREATE TABLE rcs.BienGreve (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_BienGreve PRIMARY KEY,
    IdSurete int NOT NULL CONSTRAINT FK_BienGreve_Surete REFERENCES rcs.Surete (Id),
    Ordre int NULL,                             -- NULL : une inscription d'avant leur numerotation, ou recue en masse
    CategorieBien nvarchar(5) NULL CONSTRAINT FK_BienGreve_CategorieBien REFERENCES rcs.CategorieBien (Code),
    TypeBien nvarchar(3) NULL CONSTRAINT FK_BienGreve_TypeBien REFERENCES rcs.TypeBien (Code),
    Description nvarchar(max) NULL,
    Nombre nvarchar(10) NULL,                   -- « 3 », « INVENTAIRE »
    Qualite nvarchar(256) NULL,
    Valeur decimal(19, 4) NULL,
    Marque nvarchar(128) NULL,
    NumeroSerie nvarchar(128) NULL,
    NumeroImmatriculation nvarchar(128) NULL,
    Gardien nvarchar(256) NULL,
    DesignationContrat nvarchar(256) NULL,
    AutresElements nvarchar(2000) NULL,
    PrixMateriel decimal(19, 4) NULL,
    PrixMarchandise decimal(19, 4) NULL,
    PrixElementIncorporel decimal(19, 4) NULL,
    PrixTotal decimal(19, 4) NULL,
    IdAdresse int NULL CONSTRAINT FK_BienGreve_Adresse REFERENCES rcs.Adresse (Id),
    EstDeplacable bit NOT NULL CONSTRAINT DF_BienGreve_EstDeplacable DEFAULT 0,
    AvecFactureAnnexee bit NOT NULL CONSTRAINT DF_BienGreve_AvecFactureAnnexee DEFAULT 0,
    AvecDiminutionStocks bit NOT NULL CONSTRAINT DF_BienGreve_AvecDiminutionStocks DEFAULT 0,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_BienGreve_IdV2 ON rcs.BienGreve (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_BienGreve_IdSurete ON rcs.BienGreve (IdSurete, Ordre) INCLUDE (CategorieBien);
CREATE INDEX IX_BienGreve_CategorieBien ON rcs.BienGreve (CategorieBien);
CREATE INDEX IX_BienGreve_TypeBien ON rcs.BienGreve (TypeBien);
CREATE INDEX IX_BienGreve_IdAdresse ON rcs.BienGreve (IdAdresse);

CREATE TABLE rcs.PartsNanties (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PartsNanties PRIMARY KEY,
    IdBienGreve int NOT NULL CONSTRAINT FK_PartsNanties_BienGreve REFERENCES rcs.BienGreve (Id),
    IdIdentite int NOT NULL CONSTRAINT FK_PartsNanties_Identite REFERENCES rcs.Identite (Id), -- la societe dont les parts sont nanties
    IdAdresse int NULL CONSTRAINT FK_PartsNanties_Adresse REFERENCES rcs.Adresse (Id),
    CodeGreffe nvarchar(4) NULL,
    Nombre nvarchar(64) NULL,
    ValeurNominale decimal(19, 4) NULL,
    Monnaie nvarchar(3) NULL CONSTRAINT FK_PartsNanties_Monnaie REFERENCES ref.Monnaie (Code),
    Numeros nvarchar(64) NULL,                  -- « 751 a 950 »
    EstCreancierAgree bit NOT NULL CONSTRAINT DF_PartsNanties_EstCreancierAgree DEFAULT 0,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_PartsNanties_IdV2 ON rcs.PartsNanties (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_PartsNanties_IdBienGreve ON rcs.PartsNanties (IdBienGreve);
CREATE INDEX IX_PartsNanties_IdIdentite ON rcs.PartsNanties (IdIdentite);
CREATE INDEX IX_PartsNanties_IdAdresse ON rcs.PartsNanties (IdAdresse);
CREATE INDEX IX_PartsNanties_Monnaie ON rcs.PartsNanties (Monnaie);

-- ---------------------------------------------------------------------------------------------------- Les passages au registre et les actes
CREATE TABLE rcs.FormaliteSurete (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_FormaliteSurete PRIMARY KEY,
    IdSurete int NOT NULL CONSTRAINT FK_FormaliteSurete_Surete REFERENCES rcs.Surete (Id),
    Nature nvarchar(11) NOT NULL CONSTRAINT CK_FormaliteSurete_Nature CHECK (Nature IN (N'Inscription', N'Mention', N'Radiation')),
    Ordre int NOT NULL,                         -- son rang parmi celles de meme nature
    NumeroRegistre nvarchar(10) NULL,
    DateFormalite date NULL,                    -- le jour ou le greffe l'a faite ; NULL : une mention ou une radiation pas encore passee au registre, ou reprise d'un ancien logiciel
    DateEffet date NULL,                        -- la date que la mention ou la radiation porte
    TypeMention nvarchar(5) NULL CONSTRAINT FK_FormaliteSurete_TypeMention REFERENCES rcs.TypeMentionSurete (Code),
    Texte nvarchar(max) NULL,                   -- d'une mention ou d'une radiation
    EstEditee bit NOT NULL CONSTRAINT DF_FormaliteSurete_EstEditee DEFAULT 0,   -- une mention deja imprimee : le certificat de la suivante ne la reprend pas
    -- Ses fichiers dans la GED, comme rcs.PassageCfe, jusqu'a doc.Document (lot 9).
    GuidDocument uniqueidentifier NULL,
    PagesDocument int NULL,
    GuidPieces uniqueidentifier NULL,
    PagesPieces int NULL,
    EtatArchivage nvarchar(1) NULL CONSTRAINT CK_FormaliteSurete_EtatArchivage CHECK (EtatArchivage IN (N'1', N'2', N'6')),   -- le bordereau d'un lot recu : 1 a ranger dans la GED, 2 range, 6 en erreur
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_FormaliteSurete_Texte CHECK (Nature <> N'Inscription' OR Texte IS NULL AND TypeMention IS NULL AND DateEffet IS NULL)
);
CREATE UNIQUE INDEX UX_FormaliteSurete_IdV2 ON rcs.FormaliteSurete (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_FormaliteSurete_IdSurete ON rcs.FormaliteSurete (IdSurete, Nature, Ordre) INCLUDE (DateEffet);
CREATE INDEX IX_FormaliteSurete_TypeMention ON rcs.FormaliteSurete (TypeMention);
CREATE INDEX IX_FormaliteSurete_NumeroRegistre ON rcs.FormaliteSurete (NumeroRegistre);

CREATE TABLE rcs.ActeSurete (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ActeSurete PRIMARY KEY,
    IdSurete int NULL CONSTRAINT FK_ActeSurete_Surete REFERENCES rcs.Surete (Id),               -- l'inscription a l'appui de laquelle il est presente
    IdFormalite int NULL CONSTRAINT FK_ActeSurete_Formalite REFERENCES rcs.FormaliteSurete (Id), -- la mention ou la radiation ; avant 2023, RIG v2 ne disait qu'elle
    TypeActe nvarchar(5) NOT NULL CONSTRAINT FK_ActeSurete_TypeActe REFERENCES rcs.TypeActeSurete (Code),
    Designation nvarchar(max) NULL,
    DateActe date NULL,
    Auteur nvarchar(128) NULL,
    LocalisationAuteur nvarchar(128) NULL,
    DateEnregistrement date NULL,
    LieuEnregistrement nvarchar(35) NULL,
    ReponseImpaye nvarchar(35) NULL,
    DureeValidite nvarchar(2) NULL,             -- en annees
    AvecCertificatDepot bit NOT NULL CONSTRAINT DF_ActeSurete_AvecCertificatDepot DEFAULT 0,
    IdPieceDemat int NULL,                      -- la piece d'une demande dematerialisee dont il vient ; vise v2.DEMAT_CREFO_PJ (lot 24)
    IdV2 int NULL,
    CONSTRAINT CK_ActeSurete_Objet CHECK (IdSurete IS NOT NULL OR IdFormalite IS NOT NULL)
);
CREATE UNIQUE INDEX UX_ActeSurete_IdV2 ON rcs.ActeSurete (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ActeSurete_IdSurete ON rcs.ActeSurete (IdSurete);
CREATE INDEX IX_ActeSurete_IdFormalite ON rcs.ActeSurete (IdFormalite);
CREATE INDEX IX_ActeSurete_TypeActe ON rcs.ActeSurete (TypeActe);

-- ---------------------------------------------------------------------------------------------------- L'etat d'endettement
CREATE TABLE rcs.CommandeEtatSurete (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_CommandeEtatSurete PRIMARY KEY,
    IdDemande int NOT NULL,                     -- vise v2.DEMANDE, jusqu'a rcs.Demande (lot 19)
    Objet nvarchar(11) NOT NULL CONSTRAINT CK_CommandeEtatSurete_Objet CHECK (Objet IN (N'Entreprise', N'Debiteur', N'Navire', N'Inscription')),
    IdIdentite int NULL CONSTRAINT FK_CommandeEtatSurete_Identite REFERENCES rcs.Identite (Id),
    IdPartieSurete int NULL CONSTRAINT FK_CommandeEtatSurete_PartieSurete REFERENCES rcs.PartieSurete (Id), -- le debiteur commande
    IdSurete int NULL CONSTRAINT FK_CommandeEtatSurete_Surete REFERENCES rcs.Surete (Id),                   -- l'inscription avec laquelle l'etat est commande
    NumeroNavire nvarchar(6) NULL,
    IdAdresse int NULL CONSTRAINT FK_CommandeEtatSurete_Adresse REFERENCES rcs.Adresse (Id),                -- l'adresse demandee
    TypesSurete nvarchar(max) NOT NULL,         -- « A,B,C » : les types a dire, dans cet ordre
    AvecKbis bit NOT NULL CONSTRAINT DF_CommandeEtatSurete_AvecKbis DEFAULT 0,
    AvecCertificatNonFaillite bit NOT NULL CONSTRAINT DF_CommandeEtatSurete_AvecCertificatNonFaillite DEFAULT 0,
    Etat nvarchar(2) NOT NULL CONSTRAINT CK_CommandeEtatSurete_Etat CHECK (Etat IN (N'1', N'2', N'3', N'4', N'5')),
    DateEdition date NULL,                      -- la date a laquelle l'etat est arrete : une reedition rend le meme
    NumeroFacture nvarchar(20) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_CommandeEtatSurete_IdV2 ON rcs.CommandeEtatSurete (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_CommandeEtatSurete_IdDemande ON rcs.CommandeEtatSurete (IdDemande);
CREATE INDEX IX_CommandeEtatSurete_IdIdentite ON rcs.CommandeEtatSurete (IdIdentite);
CREATE INDEX IX_CommandeEtatSurete_IdPartieSurete ON rcs.CommandeEtatSurete (IdPartieSurete);
CREATE INDEX IX_CommandeEtatSurete_IdSurete ON rcs.CommandeEtatSurete (IdSurete);
CREATE INDEX IX_CommandeEtatSurete_IdAdresse ON rcs.CommandeEtatSurete (IdAdresse);

-- ---------------------------------------------------------------------------------------------------- Le contrat d'appui (couveuse d'entreprise)
CREATE TABLE rcs.ContratAppui (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ContratAppui PRIMARY KEY,
    IdDossier int NOT NULL CONSTRAINT FK_ContratAppui_Dossier REFERENCES rcs.Dossier (Id),
    IdIdentiteResponsable int NULL CONSTRAINT FK_ContratAppui_Responsable REFERENCES rcs.Identite (Id), -- la societe qui accompagne
    IdAdresse int NULL CONSTRAINT FK_ContratAppui_Adresse REFERENCES rcs.Adresse (Id),
    DateFin date NULL,
    EstResilie bit NOT NULL CONSTRAINT DF_ContratAppui_EstResilie DEFAULT 0,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ContratAppui_IdV2 ON rcs.ContratAppui (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ContratAppui_IdDossier ON rcs.ContratAppui (IdDossier);
CREATE INDEX IX_ContratAppui_IdIdentiteResponsable ON rcs.ContratAppui (IdIdentiteResponsable);
CREATE INDEX IX_ContratAppui_IdAdresse ON rcs.ContratAppui (IdAdresse);

-- ---------------------------------------------------------------------------------------------------- Les notes d'une surete
-- Elles la visaient par son numero de RIG v2 (RCS-012) ; elles la visent maintenant par une cle.
DROP INDEX IX_Note_IdInscription ON rcs.Note;
ALTER TABLE rcs.Note DROP CONSTRAINT CK_Note_Objet;
EXEC sp_rename N'rcs.Note.IdInscription', N'IdSurete', N'COLUMN';
GO
ALTER TABLE rcs.Note ADD CONSTRAINT CK_Note_Objet CHECK (CASE WHEN IdDossier IS NULL THEN 0 ELSE 1 END + CASE WHEN IdAction IS NULL THEN 0 ELSE 1 END + CASE WHEN IdSurete IS NULL THEN 0 ELSE 1 END <= 1);
CREATE INDEX IX_Note_IdSurete ON rcs.Note (IdSurete) WHERE IdSurete IS NOT NULL;
-- Une base deja importee la recoit sans relire ses lignes : les suretes n'arrivent qu'a l'import suivant, qui la rend fiable (MoteurImport.FiabiliserClesAsync).
IF EXISTS (SELECT 1 FROM rcs.Note WHERE IdSurete IS NOT NULL)
    ALTER TABLE rcs.Note WITH NOCHECK ADD CONSTRAINT FK_Note_Surete FOREIGN KEY (IdSurete) REFERENCES rcs.Surete (Id);
ELSE
    ALTER TABLE rcs.Note ADD CONSTRAINT FK_Note_Surete FOREIGN KEY (IdSurete) REFERENCES rcs.Surete (Id);
GO

-- ---------------------------------------------------------------------------------------------------- Les vues
-- Les noms se lisent ici, et ne s'ecrivent que par Serveur/Socle/EcransGeneres/PersonnesRcs.cs.
CREATE VIEW rcs.PartieSureteNommee AS
SELECT p.Id, p.IdSurete, p.Qualite, p.Ordre, p.IdIdentite, i.IdPersonne, i.Civilite, i.Denomination, p.Designation, i.Patronyme, i.Prenoms, i.NomUsage, i.Sigle, i.Enseigne, i.FormeJuridique,
       i.SirenDeclare AS Siren, i.DateNaissance, i.LieuNaissance, i.DepartementNaissance, i.ArrondissementNaissance, i.PaysNaissance, i.Nationalite, p.IdAdresse, p.CodeGreffe, p.MatriculeEmployeur,
       p.IdCoproprieteNavire, p.EstSubroge, p.AvecResolution, p.DomicileElu, p.IdAdresseDomicileElu, p.IdDossier, p.NumeroDepot, p.DateDepot
FROM rcs.PartieSurete AS p JOIN rcs.Identite AS i ON i.Id = p.IdIdentite;
GO
CREATE VIEW rcs.PartsNantiesNommees AS
SELECT n.Id, n.IdBienGreve, n.IdIdentite, i.IdPersonne, i.Denomination, i.FormeJuridique, i.SirenDeclare AS Siren, n.IdAdresse, n.CodeGreffe, n.Nombre, n.ValeurNominale, n.Monnaie, n.Numeros,
       n.EstCreancierAgree
FROM rcs.PartsNanties AS n JOIN rcs.Identite AS i ON i.Id = n.IdIdentite;
GO
CREATE VIEW rcs.ContratAppuiNomme AS
SELECT c.Id, c.IdDossier, c.IdIdentiteResponsable, i.IdPersonne, i.Denomination, i.SirenDeclare AS Siren, c.IdAdresse, c.DateFin, c.EstResilie
FROM rcs.ContratAppui AS c LEFT JOIN rcs.Identite AS i ON i.Id = c.IdIdentiteResponsable;
