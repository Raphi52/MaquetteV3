-- EDI-060 : LES DEPOTS DEMATERIALISES (lot 33 du plan-ed72ac5b, 01/01/2027 ; docs/reconstruction/modele-v3/echanges.md § 8, modele-cible.md § 4.15).
-- apres: EDI-900, EDI-024, EDI-026, EDI-027, EDI-028, EDI-029, EDI-030, RCS-012, RCS-013, RCS-014, RCS-016, PCOL-012, PCOL-013, FAC-006_factures-et-encaissements
--
--     edi.DepotDemat      ce qu'un portail (Infogreffe, INPI, RPVA, Tribunal Digital, coffre des mandataires, site du greffe) depose : quinze tables de RIG v2, un tronc
--     edi.DepotComptes, edi.DemandeRenvoi, edi.MiseAJourAvocat   ce qui est propre a des comptes annuels, a une demande de renvoi, aux coordonnees d'un avocat (une ligne par depot)
--     edi.DepotContenu    les fichiers XML, JSON ou binaires d'un depot ou d'un echange, tels que recus ou envoyes
--     edi.EchangeDepot    les messages echanges ensuite : avec le portail, la suite d'un renvoi, le journal d'une formalite des suretes
--     edi.PieceDepot, edi.ControlePiece   les pieces jointes, et leurs controles
--     edi.TarifDepot, edi.PaiementDepot   ce que le deposant annonce avoir paye
--     edi.StructureAvocat, edi.Emetteur, edi.TypePieceDepot, edi.TypeDepotMandataire, edi.MotifRenvoi
--
-- Chaque nature de depot a sa VUE (edi.ComptesRecus, edi.LiasseRecue...), qui ne montre que ses colonnes : les ecrans la lisent et la corrigent ; l'ajout passe par GesteEnCours.InsererAsync.
-- Un depot de comptes garde son numero de RIG v2 (les analyses et rcs.Depot le citent) ; les autres natures en prennent un neuf.
-- Les listes restent vides : l'import les remplit.

CREATE TABLE edi.Emetteur (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_Emetteur PRIMARY KEY,
    Libelle nvarchar(100) NULL,
    CodeClient nvarchar(10) NULL,
    CodeAbonne nvarchar(10) NULL,
    Partenaire nvarchar(100) NULL,              -- l'adresse du portail a qui l'on repond
    EstDemat bit NOT NULL CONSTRAINT DF_Emetteur_EstDemat DEFAULT 0,
    EnvoieFormalites bit NOT NULL CONSTRAINT DF_Emetteur_EnvoieFormalites DEFAULT 0,
    RecoitFormalites bit NOT NULL CONSTRAINT DF_Emetteur_RecoitFormalites DEFAULT 0,        -- il attend la reponse du greffe
    EnvoieComptes bit NOT NULL CONSTRAINT DF_Emetteur_EnvoieComptes DEFAULT 0,
    RecoitComptes bit NOT NULL CONSTRAINT DF_Emetteur_RecoitComptes DEFAULT 0,
    EnvoieActes bit NOT NULL CONSTRAINT DF_Emetteur_EnvoieActes DEFAULT 0,
    RecoitActes bit NOT NULL CONSTRAINT DF_Emetteur_RecoitActes DEFAULT 0,
    EstActif bit NOT NULL CONSTRAINT DF_Emetteur_EstActif DEFAULT 1
);

CREATE TABLE edi.TypePieceDepot (
    Code nvarchar(50) NOT NULL CONSTRAINT PK_TypePieceDepot PRIMARY KEY,
    Libelle nvarchar(100) NULL,
    LibelleDeveloppe nvarchar(300) NULL,
    Categorie nvarchar(10) NULL,
    EstVisualisable bit NOT NULL CONSTRAINT DF_TypePieceDepot_EstVisualisable DEFAULT 1,
    TypeActe nvarchar(16) NULL,                 -- le type d'acte qu'elle devient au depot
    Ordre int NULL,
    TypeAcis nvarchar(50) NULL,
    LibelleInpi nvarchar(250) NULL,             -- comment l'INPI la nomme
    LibelleInfogreffe nvarchar(250) NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypePieceDepot_EstActif DEFAULT 1
);

CREATE TABLE edi.TypeDepotMandataire (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_TypeDepotMandataire PRIMARY KEY,
    Libelle nvarchar(500) NULL,
    TypeEvenement nvarchar(10) NULL,            -- l'evenement que ce depot inscrit a la procedure ; saisi sans controle
    EstActif bit NOT NULL CONSTRAINT DF_TypeDepotMandataire_EstActif DEFAULT 1
);

CREATE TABLE edi.MotifRenvoi (
    Code nvarchar(50) NOT NULL CONSTRAINT PK_MotifRenvoi PRIMARY KEY,
    Libelle nvarchar(100) NULL,
    EstDateObligatoire bit NOT NULL CONSTRAINT DF_MotifRenvoi_EstDateObligatoire DEFAULT 0,
    EstActif bit NOT NULL CONSTRAINT DF_MotifRenvoi_EstActif DEFAULT 1
);
GO

-- Le dossier de travail d'un depot porte son numero : celui de RIG v2 s'il en vient, le sien sinon. Les numeros de la V3 partent de dix millions pour n'etre jamais ceux d'un dossier de RIG v2
-- (les comptes annuels, eux, gardent le numero de RIG v2).
CREATE TABLE edi.DepotDemat (
    Id int IDENTITY(10000000, 1) NOT NULL CONSTRAINT PK_DepotDemat PRIMARY KEY,
    Nature nvarchar(20) NOT NULL CONSTRAINT CK_DepotDemat_Nature CHECK (Nature IN (N'Comptes', N'Liasse', N'Actes', N'Surete', N'Notification', N'ReponseNotification', N'Mandataire', N'Enrolement', N'Avocat',
        N'Renvoi', N'Conclusions', N'TribunalDigital', N'SiteWeb', N'Divergence', N'RetourAudience')),
    Portail nvarchar(16) NULL,                  -- par ou il est arrive (INPI_FORMA, ARRIVEE...)
    Emetteur nvarchar(20) NULL,                 -- qui l'envoie : un portail, ou le greffe qui notifie
    NumeroExterne nvarchar(100) NULL,           -- son numero chez l'emetteur
    Type nvarchar(50) NULL,                     -- la formalite, la notification ou la demande
    RecuLe datetime2(3) NULL,                   -- l'arrivee dans la base
    DeposeLe datetime2(3) NULL,                 -- la date qu'annonce le deposant ou le portail
    AccuseLe datetime2(3) NULL,                 -- l'accuse de reception du portail
    Etat nvarchar(2) NULL,                      -- ListeDeCodes.Fermees["DEMAT_ETAT"] ; le site du greffe : A en attente, V validee, R rejetee
    Suite nvarchar(2) NULL CONSTRAINT CK_DepotDemat_Suite CHECK (Suite IN (N'A', N'R')),      -- ce que le greffe en a fait : accepte ou rejete
    TraiteLe datetime2(3) NULL,
    TraitePar nvarchar(255) NULL,
    PrisPar nvarchar(255) NULL,                 -- l'agent qui le traite en ce moment
    TypeRejet nvarchar(100) NULL,
    MotifRejet nvarchar(max) NULL,
    MotifRejetPortail nvarchar(max) NULL,       -- pourquoi le portail a refuse la reponse du greffe
    EtatArchivage nvarchar(2) NULL CONSTRAINT CK_DepotDemat_EtatArchivage CHECK (EtatArchivage IN (N'0', N'1', N'2', N'6', N'7', N'99')),      -- ListeDeCodes.Fermees["DEMAT_ARCHIVAGE_ETAT"]
    ArchiveLe datetime2(3) NULL,
    IdDemande int NULL CONSTRAINT FK_DepotDemat_Demande REFERENCES rcs.Demande (Id),                     -- la demande qu'il ouvre
    IdDemandePieces int NULL CONSTRAINT FK_DepotDemat_DemandePieces REFERENCES rcs.Demande (Id),         -- celle qui attend ses pieces
    IdDossier int NULL CONSTRAINT FK_DepotDemat_Dossier REFERENCES rcs.Dossier (Id),
    IdPassageCfe int NULL CONSTRAINT FK_DepotDemat_PassageCfe REFERENCES rcs.PassageCfe (Id),
    IdDivergence int NULL CONSTRAINT FK_DepotDemat_Divergence REFERENCES rcs.Divergence (Id),
    IdInstance int NULL CONSTRAINT FK_DepotDemat_Instance REFERENCES pcol.Instance (Id),
    IdAudience int NULL CONSTRAINT FK_DepotDemat_Audience REFERENCES pcol.Audience (Id),
    IdFluxEntrant int NULL,                     -- le flux recu, dans la base commune
    NomFichier nvarchar(200) NULL,
    GuidPiece nvarchar(36) NULL,                -- le document range a la GED
    NumeroGestion nvarchar(10) NULL,
    Siren nvarchar(255) NULL,                   -- neuf chiffres ; un mandataire l'ecrit librement
    NumeroNational nvarchar(50) NULL,           -- le numero de l'INPI
    IdRequete nvarchar(30) NULL,                -- celui de sa demande de depot
    NumeroLiaison nvarchar(14) NULL,
    NumeroFormalite nvarchar(80) NULL,          -- la formalite dont il depend, chez l'emetteur
    NumeroAffaire nvarchar(255) NULL,           -- le numero de role ou de procedure annonce
    Cnbf nvarchar(6) NULL,                      -- l'avocat qui depose
    TypeDocument nvarchar(255) NULL,
    -- Une liasse du guichet.
    EstAvecPaiement bit NULL,
    SaisiLe datetime2(3) NULL,
    TransmisLe datetime2(3) NULL,
    RecuEdiLe datetime2(3) NULL,
    -- Une formalite des suretes.
    UuidFormalite nvarchar(36) NULL,
    CategorieSurete nvarchar(2) NULL,
    -- La notification d'un autre greffe.
    CodeIdentifiant nvarchar(9) NULL,
    Texte nvarchar(max) NULL,                   -- la mention, ou le mot du mandataire
    -- Le depot d'un mandataire judiciaire.
    TypeDepot nvarchar(10) NULL CONSTRAINT FK_DepotDemat_TypeDepot REFERENCES edi.TypeDepotMandataire (Code),
    NomDeposant nvarchar(100) NULL,
    CoffreDeposant nvarchar(100) NULL,
    NumeroAffaireDeposant nvarchar(20) NULL,
    NomAffaire nvarchar(255) NULL,
    -- Des conclusions d'avocat.
    NombrePieces int NULL,
    -- Le Tribunal Digital et son serveur d'echanges (SES).
    IndiceTransmission int NULL,
    SesAccuseLe datetime2(3) NULL,
    SesAccepteLe datetime2(3) NULL,
    SesRejeteLe datetime2(3) NULL,
    SesTransmisLe datetime2(3) NULL,
    PortailRecuLe datetime2(3) NULL,
    ErreurSes nvarchar(max) NULL,
    -- Une demande du site du greffe.
    Courriel nvarchar(100) NULL,
    IdV2 int NULL,
    TableV2 nvarchar(128) NULL,
    NumeroDossier AS ISNULL(IdV2, Id),          -- celui de son dossier de travail et de ses flux (RigId)
    CONSTRAINT CK_DepotDemat_Etat CHECK (Nature = N'SiteWeb' AND Etat IN (N'A', N'V', N'R') OR Nature <> N'SiteWeb' AND (Etat IS NULL OR Etat IN (N'0', N'1', N'2', N'3', N'4', N'8', N'9', N'10', N'99')))
);
CREATE UNIQUE INDEX UX_DepotDemat_IdV2 ON edi.DepotDemat (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DepotDemat_Etat ON edi.DepotDemat (Nature, Etat) INCLUDE (EtatArchivage);
CREATE INDEX IX_DepotDemat_EtatArchivage ON edi.DepotDemat (Nature, EtatArchivage) INCLUDE (IdDemande);
CREATE INDEX IX_DepotDemat_NumeroExterne ON edi.DepotDemat (Nature, NumeroExterne) INCLUDE (Emetteur, Type) WHERE NumeroExterne IS NOT NULL;
CREATE INDEX IX_DepotDemat_RecuLe ON edi.DepotDemat (Nature, RecuLe);
CREATE INDEX IX_DepotDemat_Siren ON edi.DepotDemat (Nature, Siren) WHERE Siren IS NOT NULL;
CREATE INDEX IX_DepotDemat_IdDemande ON edi.DepotDemat (IdDemande) INCLUDE (Nature, Portail, Emetteur) WHERE IdDemande IS NOT NULL;
CREATE INDEX IX_DepotDemat_IdFluxEntrant ON edi.DepotDemat (IdFluxEntrant) WHERE IdFluxEntrant IS NOT NULL;
CREATE INDEX IX_DepotDemat_IdDemandePieces ON edi.DepotDemat (IdDemandePieces) WHERE IdDemandePieces IS NOT NULL;
CREATE INDEX IX_DepotDemat_IdDossier ON edi.DepotDemat (IdDossier) WHERE IdDossier IS NOT NULL;
CREATE INDEX IX_DepotDemat_IdPassageCfe ON edi.DepotDemat (IdPassageCfe) WHERE IdPassageCfe IS NOT NULL;
CREATE INDEX IX_DepotDemat_IdDivergence ON edi.DepotDemat (IdDivergence) WHERE IdDivergence IS NOT NULL;
CREATE INDEX IX_DepotDemat_IdInstance ON edi.DepotDemat (IdInstance) WHERE IdInstance IS NOT NULL;
CREATE INDEX IX_DepotDemat_IdAudience ON edi.DepotDemat (IdAudience) WHERE IdAudience IS NOT NULL;
CREATE INDEX IX_DepotDemat_TypeDepot ON edi.DepotDemat (TypeDepot) WHERE TypeDepot IS NOT NULL;

CREATE TABLE edi.DepotComptes (
    IdDepotDemat int NOT NULL CONSTRAINT PK_DepotComptes PRIMARY KEY CONSTRAINT FK_DepotComptes_DepotDemat REFERENCES edi.DepotDemat (Id) ON DELETE CASCADE,
    RaisonSociale nvarchar(50) NULL,            -- ce que le deposant declare
    FormeJuridique nvarchar(10) NULL,
    Contact nvarchar(50) NULL,
    TypeComptes nvarchar(5) NULL,
    Millesime nvarchar(4) NULL,
    DureeExercice int NULL,
    DateCloture datetime2(3) NULL,
    EstConfidentiel bit NULL,
    EstResultatConfidentiel bit NOT NULL CONSTRAINT DF_DepotComptes_EstResultatConfidentiel DEFAULT 0,
    EstPresentationSimplifiee bit NOT NULL CONSTRAINT DF_DepotComptes_EstPresentationSimplifiee DEFAULT 0,
    EstDispenseAnnexe bit NOT NULL CONSTRAINT DF_DepotComptes_EstDispenseAnnexe DEFAULT 0,
    FichierConfidentialite nvarchar(128) NULL,
    FichierResultatConfidentiel nvarchar(128) NULL,
    FichierPresentationSimplifiee nvarchar(128) NULL,
    FichierRapportCommissaire nvarchar(128) NULL,
    FichierBordereauMandataire nvarchar(128) NULL,
    NumeroSignature nvarchar(150) NULL,
    DetenteurSignature nvarchar(150) NULL,
    EstPurge bit NOT NULL CONSTRAINT DF_DepotComptes_EstPurge DEFAULT 0,       -- ses fichiers sont effaces du serveur
    ReponseZippeeLe datetime2(3) NULL,
    EtatAnalyse nvarchar(20) NULL,              -- l'analyse automatique de RIG v2 (edi.DepotContenu, Analyse)
    AnalyseLe datetime2(3) NULL,
    ValideAutoLe datetime2(3) NULL,
    IdCompteValidation int NULL CONSTRAINT FK_DepotComptes_CompteValidation REFERENCES soc.Compte (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DepotComptes_IdV2 ON edi.DepotComptes (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DepotComptes_IdCompteValidation ON edi.DepotComptes (IdCompteValidation) WHERE IdCompteValidation IS NOT NULL;

CREATE TABLE edi.DemandeRenvoi (
    IdDepotDemat int NOT NULL CONSTRAINT PK_DemandeRenvoi PRIMARY KEY CONSTRAINT FK_DemandeRenvoi_DepotDemat REFERENCES edi.DepotDemat (Id) ON DELETE CASCADE,
    DateAudienceInitiale datetime2(3) NULL,
    DateRenvoiDemandee datetime2(3) NULL,
    IdAudienceChoisie int NULL CONSTRAINT FK_DemandeRenvoi_AudienceChoisie REFERENCES pcol.Audience (Id),
    DatePrononce datetime2(3) NULL,             -- le rejet prononce a l'audience
    AccuseRetourLe datetime2(3) NULL,           -- l'accuse de la plateforme des avocats sur la reponse
    -- Ce que le Tribunal Digital annonce : sa partie, et ses audiences sous leur numero a lui.
    NatureRenvoi nvarchar(20) NULL,
    NomNaissance nvarchar(70) NULL,
    Prenom nvarchar(70) NULL,
    ReferenceSaisine nvarchar(5) NULL,
    NumeroAudienceInitiale nvarchar(20) NULL,
    HeureAudienceInitiale nvarchar(5) NULL,
    HeureConvocationInitiale nvarchar(5) NULL,
    ChambreInitiale nvarchar(150) NULL,
    NumeroAudienceDemandee nvarchar(20) NULL,
    HeureAudienceDemandee nvarchar(5) NULL,
    HeureConvocationDemandee nvarchar(5) NULL,
    ChambreDemandee nvarchar(150) NULL,
    Motif nvarchar(50) NULL CONSTRAINT FK_DemandeRenvoi_Motif REFERENCES edi.MotifRenvoi (Code),
    AutreMotif nvarchar(500) NULL,
    IdV2 int NULL,
    TableV2 nvarchar(128) NULL
);
CREATE UNIQUE INDEX UX_DemandeRenvoi_IdV2 ON edi.DemandeRenvoi (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DemandeRenvoi_DateAudienceInitiale ON edi.DemandeRenvoi (DateAudienceInitiale);
CREATE INDEX IX_DemandeRenvoi_IdAudienceChoisie ON edi.DemandeRenvoi (IdAudienceChoisie) WHERE IdAudienceChoisie IS NOT NULL;
CREATE INDEX IX_DemandeRenvoi_Motif ON edi.DemandeRenvoi (Motif) WHERE Motif IS NOT NULL;

-- L'avocat se decrit lui-meme : ces noms attendent que le greffe les reprenne au repertoire (pcol.Mandataire), ils n'y entrent pas d'office.
CREATE TABLE edi.MiseAJourAvocat (
    IdDepotDemat int NOT NULL CONSTRAINT PK_MiseAJourAvocat PRIMARY KEY CONSTRAINT FK_MiseAJourAvocat_DepotDemat REFERENCES edi.DepotDemat (Id) ON DELETE CASCADE,
    TypeMaj nvarchar(1) NULL,
    TypeIntervenant nvarchar(1) NULL,
    EstPersonnePhysique bit NULL,
    Nom nvarchar(50) NULL,
    Prenom nvarchar(50) NULL,
    FormeJuridique nvarchar(10) NULL,
    Denomination nvarchar(200) NULL,
    CnbfStructure nvarchar(6) NULL,
    IdAdresse int NULL CONSTRAINT FK_MiseAJourAvocat_Adresse REFERENCES rcs.Adresse (Id),
    Telephone nvarchar(30) NULL,
    Telephone2 nvarchar(30) NULL,
    Telephone3 nvarchar(30) NULL,
    Fax nvarchar(30) NULL,
    Fax2 nvarchar(30) NULL,
    Fax3 nvarchar(30) NULL,
    Courriel nvarchar(80) NULL,
    Courriel2 nvarchar(80) NULL,
    Courriel3 nvarchar(80) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_MiseAJourAvocat_IdV2 ON edi.MiseAJourAvocat (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_MiseAJourAvocat_IdAdresse ON edi.MiseAJourAvocat (IdAdresse) WHERE IdAdresse IS NOT NULL;

CREATE TABLE edi.StructureAvocat (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_StructureAvocat PRIMARY KEY,
    NumeroCnbf nvarchar(6) NULL,
    NumeroCnbfStructure nvarchar(6) NULL,
    Siren nvarchar(9) NULL,
    IdDepotDemat int NULL CONSTRAINT FK_StructureAvocat_DepotDemat REFERENCES edi.DepotDemat (Id),       -- la mise a jour qui l'a annoncee
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_StructureAvocat_IdV2 ON edi.StructureAvocat (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_StructureAvocat_IdDepotDemat ON edi.StructureAvocat (IdDepotDemat) WHERE IdDepotDemat IS NOT NULL;

CREATE TABLE edi.EchangeDepot (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EchangeDepot PRIMARY KEY,
    IdDepotDemat int NOT NULL CONSTRAINT FK_EchangeDepot_DepotDemat REFERENCES edi.DepotDemat (Id),
    Nature nvarchar(10) NOT NULL CONSTRAINT CK_EchangeDepot_Nature CHECK (Nature IN (N'Formalite', N'Comptes', N'Renvoi', N'Surete')),
    Sens nvarchar(1) NULL CONSTRAINT CK_EchangeDepot_Sens CHECK (Sens IN (N'E', N'S', N'I')),            -- entrant, sortant, interne au greffe
    Ordre int NULL,
    CreeLe datetime2(3) NULL,
    Emetteur nvarchar(20) NULL,
    IndiceTransmission nvarchar(9) NULL,
    EstCloture bit NULL,
    IdDemande int NULL CONSTRAINT FK_EchangeDepot_Demande REFERENCES rcs.Demande (Id),
    IdDemandePieces int NULL CONSTRAINT FK_EchangeDepot_DemandePieces REFERENCES rcs.Demande (Id),
    IdInscriptionRegistre int NULL CONSTRAINT FK_EchangeDepot_InscriptionRegistre REFERENCES rcs.InscriptionRegistre (Id),
    IdDepot int NULL CONSTRAINT FK_EchangeDepot_Depot REFERENCES rcs.Depot (Id),
    IdReclamationSuite int NULL CONSTRAINT FK_EchangeDepot_ReclamationSuite REFERENCES rcs.ReclamationSuite (Id),
    IdFluxSortant int NULL,                     -- les flux vivent dans la base commune
    IdFluxEntrant int NULL,
    -- La suite donnee a un renvoi.
    Suite nvarchar(2) NULL CONSTRAINT CK_EchangeDepot_Suite CHECK (Suite IN (N'A', N'R')),
    TraitePar nvarchar(255) NULL,
    DateRenvoi datetime2(3) NULL,
    -- Le journal d'une formalite des suretes.
    IdEchange int NULL CONSTRAINT FK_EchangeDepot_Echange REFERENCES edi.EchangeDepot (Id),              -- le message dont il parle
    TypeMouvement nvarchar(40) NULL,
    Gravite int NULL,
    EstVisibleGreffe bit NULL,
    Libelle nvarchar(1000) NULL,
    Etat nvarchar(30) NULL,
    CodeEvenement nvarchar(40) NULL,
    AuteurEvenement nvarchar(64) NULL,
    EvenementLe datetime2(3) NULL,
    EtatDemande nvarchar(1) NULL,
    IdCompte int NULL CONSTRAINT FK_EchangeDepot_Compte REFERENCES soc.Compte (Id),
    IdV2 int NULL,
    TableV2 nvarchar(128) NULL
);
CREATE UNIQUE INDEX UX_EchangeDepot_IdV2 ON edi.EchangeDepot (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EchangeDepot_IdDepotDemat ON edi.EchangeDepot (IdDepotDemat, Nature, Sens, Ordre);
CREATE INDEX IX_EchangeDepot_AEnvoyer ON edi.EchangeDepot (Nature, Emetteur) WHERE Sens = N'S' AND IdFluxSortant IS NULL;
CREATE INDEX IX_EchangeDepot_IdDemande ON edi.EchangeDepot (IdDemande) WHERE IdDemande IS NOT NULL;
CREATE INDEX IX_EchangeDepot_IdDemandePieces ON edi.EchangeDepot (IdDemandePieces) WHERE IdDemandePieces IS NOT NULL;
CREATE INDEX IX_EchangeDepot_IdInscriptionRegistre ON edi.EchangeDepot (IdInscriptionRegistre) WHERE IdInscriptionRegistre IS NOT NULL;
CREATE INDEX IX_EchangeDepot_IdDepot ON edi.EchangeDepot (IdDepot) WHERE IdDepot IS NOT NULL;
CREATE INDEX IX_EchangeDepot_IdReclamationSuite ON edi.EchangeDepot (IdReclamationSuite) WHERE IdReclamationSuite IS NOT NULL;
CREATE INDEX IX_EchangeDepot_IdEchange ON edi.EchangeDepot (IdEchange) WHERE IdEchange IS NOT NULL;
CREATE INDEX IX_EchangeDepot_IdCompte ON edi.EchangeDepot (IdCompte) WHERE IdCompte IS NOT NULL;
CREATE INDEX IX_EchangeDepot_IdFluxSortant ON edi.EchangeDepot (IdFluxSortant) WHERE IdFluxSortant IS NOT NULL;
CREATE INDEX IX_EchangeDepot_IdFluxEntrant ON edi.EchangeDepot (IdFluxEntrant) WHERE IdFluxEntrant IS NOT NULL;

CREATE TABLE edi.DepotContenu (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DepotContenu PRIMARY KEY,
    IdDepotDemat int NULL CONSTRAINT FK_DepotContenu_DepotDemat REFERENCES edi.DepotDemat (Id) ON DELETE CASCADE,
    IdEchangeDepot int NULL CONSTRAINT FK_DepotContenu_EchangeDepot REFERENCES edi.EchangeDepot (Id) ON DELETE CASCADE,
    Nature nvarchar(12) NOT NULL CONSTRAINT CK_DepotContenu_Nature CHECK (Nature IN (N'Technique', N'Fonctionnel', N'Paiement', N'Complement', N'Json', N'Analyse', N'Flux')),
    Texte nvarchar(max) NULL,
    Binaire varbinary(max) NULL,
    IdV2 int NULL,
    TableV2 nvarchar(128) NULL,
    CONSTRAINT CK_DepotContenu_Porteur CHECK (IdDepotDemat IS NOT NULL AND IdEchangeDepot IS NULL OR IdDepotDemat IS NULL AND IdEchangeDepot IS NOT NULL),
    CONSTRAINT CK_DepotContenu_Valeur CHECK (Nature = N'Flux' AND Binaire IS NOT NULL AND Texte IS NULL OR Nature <> N'Flux' AND Texte IS NOT NULL AND Binaire IS NULL)
);
CREATE UNIQUE INDEX UX_DepotContenu_IdV2 ON edi.DepotContenu (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_DepotContenu_IdDepotDemat ON edi.DepotContenu (IdDepotDemat, Nature) WHERE IdDepotDemat IS NOT NULL;
CREATE UNIQUE INDEX UX_DepotContenu_IdEchangeDepot ON edi.DepotContenu (IdEchangeDepot, Nature) WHERE IdEchangeDepot IS NOT NULL;

CREATE TABLE edi.PieceDepot (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PieceDepot PRIMARY KEY,
    IdDepotDemat int NOT NULL CONSTRAINT FK_PieceDepot_DepotDemat REFERENCES edi.DepotDemat (Id),
    TypePiece nvarchar(50) NULL CONSTRAINT FK_PieceDepot_TypePiece REFERENCES edi.TypePieceDepot (Code),
    TypeDocument nvarchar(50) NULL,             -- le type que l'emetteur donne a un fichier de notification ou au document d'un mandataire
    Indice int NULL,
    Ordre int NULL,
    NomFichier nvarchar(128) NULL,
    DatePiece date NULL,
    RecueLe datetime2(3) NULL,
    ModifieeLe datetime2(3) NULL,
    EstSupprimee bit NOT NULL CONSTRAINT DF_PieceDepot_EstSupprimee DEFAULT 0,
    SupprimeeLe datetime2(3) NULL,
    EtatPortail nvarchar(15) NULL,
    ReferencePortail nvarchar(30) NULL,
    BaseGed nvarchar(50) NULL,
    GuidPiece nvarchar(36) NULL,                -- le document range a la GED
    -- Le document d'un mandataire judiciaire, une fois traite.
    Etat nvarchar(2) NULL CONSTRAINT CK_PieceDepot_Etat CHECK (Etat IN (N'0', N'1', N'2', N'3', N'4', N'8', N'9', N'10', N'99')),
    TraiteeLe datetime2(3) NULL,
    IdEvenement int NULL CONSTRAINT FK_PieceDepot_Evenement REFERENCES pcol.Evenement (Id),
    IdDepotProcedure int NULL CONSTRAINT FK_PieceDepot_DepotProcedure REFERENCES pcol.DepotProcedure (Id),
    IdEdition int NULL,                         -- v2.DEMANDE_EDITION, jusqu'au lot 8
    EstSansEdition bit NULL,
    TypeDeposant nvarchar(50) NULL,
    NumeroDeposant int NULL,                    -- le juge ou le mandataire, selon TypeDeposant
    NomDeposant nvarchar(100) NULL,
    IdV2 int NULL,
    TableV2 nvarchar(128) NULL
);
CREATE UNIQUE INDEX UX_PieceDepot_IdV2 ON edi.PieceDepot (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_PieceDepot_IdDepotDemat ON edi.PieceDepot (IdDepotDemat, EstSupprimee) INCLUDE (TypePiece, Ordre, NomFichier);
CREATE INDEX IX_PieceDepot_TypePiece ON edi.PieceDepot (TypePiece) WHERE TypePiece IS NOT NULL;
CREATE INDEX IX_PieceDepot_IdEvenement ON edi.PieceDepot (IdEvenement) WHERE IdEvenement IS NOT NULL;
CREATE INDEX IX_PieceDepot_IdDepotProcedure ON edi.PieceDepot (IdDepotProcedure) WHERE IdDepotProcedure IS NOT NULL;
CREATE INDEX IX_PieceDepot_IdEdition ON edi.PieceDepot (IdEdition) WHERE IdEdition IS NOT NULL;

CREATE TABLE edi.ControlePiece (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ControlePiece PRIMARY KEY,
    IdPieceDepot int NOT NULL CONSTRAINT FK_ControlePiece_PieceDepot REFERENCES edi.PieceDepot (Id) ON DELETE CASCADE,
    Etat nvarchar(2) NULL CONSTRAINT CK_ControlePiece_Etat CHECK (Etat IN (N'1', N'2', N'3')),            -- demande, controlee, vue par un agent
    Resultat nvarchar(max) NULL,
    CodeErreur int NULL,
    MessageErreur nvarchar(2048) NULL,
    CreeLe datetime2(3) NULL,
    TraiteLe datetime2(3) NULL,
    IdCompte int NULL CONSTRAINT FK_ControlePiece_Compte REFERENCES soc.Compte (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ControlePiece_IdV2 ON edi.ControlePiece (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ControlePiece_IdPieceDepot ON edi.ControlePiece (IdPieceDepot, Etat);
CREATE INDEX IX_ControlePiece_IdCompte ON edi.ControlePiece (IdCompte) WHERE IdCompte IS NOT NULL;

CREATE TABLE edi.TarifDepot (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_TarifDepot PRIMARY KEY,
    IdDepotDemat int NULL CONSTRAINT FK_TarifDepot_DepotDemat REFERENCES edi.DepotDemat (Id) ON DELETE CASCADE,
    Nomenclature nvarchar(15) NULL,
    Rubrique nvarchar(15) NULL,
    MontantHt decimal(19, 4) NULL,
    MontantTva decimal(19, 4) NULL,
    MontantTtc decimal(19, 4) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_TarifDepot_IdV2 ON edi.TarifDepot (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_TarifDepot_IdDepotDemat ON edi.TarifDepot (IdDepotDemat) WHERE IdDepotDemat IS NOT NULL;

-- Le payeur est celui que le portail annonce : un nom declare, sans dossier ni identite verifiee.
CREATE TABLE edi.PaiementDepot (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PaiementDepot PRIMARY KEY,
    IdDepotDemat int NULL CONSTRAINT FK_PaiementDepot_DepotDemat REFERENCES edi.DepotDemat (Id) ON DELETE CASCADE,     -- vide : annonce sans depot
    TypeClient nvarchar(1) NULL,
    CompteClient nvarchar(10) NULL,
    ModePaiement nvarchar(8) NULL,
    NomPayeur nvarchar(150) NULL,
    PrenomPayeur nvarchar(150) NULL,
    IdAdressePayeur int NULL CONSTRAINT FK_PaiementDepot_AdressePayeur REFERENCES rcs.Adresse (Id),
    CourrielPayeur nvarchar(80) NULL,
    Montant decimal(19, 4) NULL,
    PayeLe datetime2(3) NULL,
    Reference nvarchar(15) NULL,
    ReferenceVirement nvarchar(150) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_PaiementDepot_IdV2 ON edi.PaiementDepot (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_PaiementDepot_IdDepotDemat ON edi.PaiementDepot (IdDepotDemat) WHERE IdDepotDemat IS NOT NULL;
CREATE INDEX IX_PaiementDepot_IdAdressePayeur ON edi.PaiementDepot (IdAdressePayeur) WHERE IdAdressePayeur IS NOT NULL;
GO

-- Une vue par nature : un contenu absent y est NULL. Une correction touche le tronc OU ce qui lui est propre, pas les deux dans la meme instruction.
-- Des comptes annuels.
CREATE VIEW edi.ComptesRecus AS
SELECT d.Id, d.NumeroDossier, d.RecuLe, d.Etat, d.TraiteLe, d.EtatArchivage, d.ArchiveLe, d.AccuseLe, d.DeposeLe, d.NomFichier, d.Siren, d.NumeroGestion, d.Portail, d.Emetteur, d.NumeroExterne,
       d.NumeroNational, d.IdRequete, d.MotifRejet, d.IdDemande, p.RaisonSociale, p.FormeJuridique, p.Contact, p.TypeComptes, p.Millesime, p.DureeExercice, p.DateCloture,
       p.EstConfidentiel, p.EstResultatConfidentiel, p.EstPresentationSimplifiee, p.EstDispenseAnnexe, p.FichierConfidentialite, p.FichierResultatConfidentiel,
       p.FichierPresentationSimplifiee, p.FichierRapportCommissaire, p.FichierBordereauMandataire, p.NumeroSignature, p.DetenteurSignature, p.EstPurge, p.ReponseZippeeLe,
       p.EtatAnalyse, p.AnalyseLe, p.ValideAutoLe, p.IdCompteValidation,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Fonctionnel') AS Fonctionnel,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Technique') AS Technique,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Paiement') AS Paiement,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Analyse') AS Analyse
FROM edi.DepotDemat AS d LEFT JOIN edi.DepotComptes AS p ON p.IdDepotDemat = d.Id
WHERE d.Nature = N'Comptes';
GO
-- Une liasse du guichet.
CREATE VIEW edi.LiasseRecue AS
SELECT d.Id, d.NumeroDossier, d.RecuLe, d.Etat, d.EtatArchivage, d.ArchiveLe, d.Portail, d.Emetteur, d.NumeroExterne, d.NumeroLiaison, d.NumeroGestion, d.NumeroNational, d.EstAvecPaiement,
       d.SaisiLe, d.TransmisLe, d.RecuEdiLe, d.IdFluxEntrant, d.IdDemande, d.IdDemandePieces, d.IdDossier,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Fonctionnel') AS Fonctionnel,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Technique') AS Technique,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Complement') AS Complement,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Paiement') AS Paiement,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Json') AS Json,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Analyse') AS Analyse
FROM edi.DepotDemat AS d
WHERE d.Nature = N'Liasse';
GO
-- Des actes de societe.
CREATE VIEW edi.ActesRecus AS
SELECT d.Id, d.NumeroDossier, d.RecuLe, d.Etat, d.EtatArchivage, d.ArchiveLe, d.Emetteur, d.NumeroExterne, d.NumeroFormalite, d.NumeroLiaison, d.Siren, d.NumeroGestion, d.NumeroNational,
       d.IdRequete, d.IdDemande, d.IdDemandePieces,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Fonctionnel') AS Fonctionnel,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Technique') AS Technique,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Paiement') AS Paiement
FROM edi.DepotDemat AS d
WHERE d.Nature = N'Actes';
GO
-- Une formalite du registre des suretes.
CREATE VIEW edi.SureteRecue AS
SELECT d.Id, d.NumeroDossier, d.RecuLe, d.DeposeLe, d.EtatArchivage, d.ArchiveLe, d.UuidFormalite, d.NumeroExterne, d.Type, d.CategorieSurete, d.IdDemande,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Json') AS Json
FROM edi.DepotDemat AS d
WHERE d.Nature = N'Surete';
GO
-- La notification d'un autre greffe.
CREATE VIEW edi.NotificationRecue AS
SELECT d.Id, d.NumeroDossier, d.RecuLe, d.AccuseLe, d.Etat, d.TraiteLe, d.EtatArchivage, d.ArchiveLe, d.Emetteur, d.NumeroExterne, d.NumeroFormalite, d.Type, d.CodeIdentifiant, d.Siren,
       d.NumeroGestion, d.Texte, d.MotifRejet, d.IdDemande, d.IdPassageCfe
FROM edi.DepotDemat AS d
WHERE d.Nature = N'Notification';
GO
-- La reponse d'un autre greffe a une notification.
CREATE VIEW edi.ReponseNotificationRecue AS
SELECT d.Id, d.NumeroDossier, d.RecuLe, d.EtatArchivage, d.ArchiveLe, d.Emetteur, d.IdDemande, d.IdPassageCfe
FROM edi.DepotDemat AS d
WHERE d.Nature = N'ReponseNotification';
GO
-- Le depot d'un mandataire judiciaire.
CREATE VIEW edi.DepotMandataire AS
SELECT d.Id, d.NumeroDossier, d.RecuLe, d.DeposeLe, d.Etat, d.Suite, d.TraiteLe, d.MotifRejet, d.NumeroExterne, d.NomFichier, d.TypeDepot, d.TypeDocument, d.Texte, d.NomDeposant, d.CoffreDeposant,
       d.NumeroAffaireDeposant, d.NumeroAffaire, d.NomAffaire, d.Siren, d.GuidPiece, d.IdDemande
FROM edi.DepotDemat AS d
WHERE d.Nature = N'Mandataire';
GO
-- L'enrolement d'un avocat.
CREATE VIEW edi.EnrolementRecu AS
SELECT d.Id, d.NumeroDossier, d.RecuLe, d.DeposeLe, d.AccuseLe, d.Etat, d.Suite, d.TraiteLe, d.TypeRejet, d.MotifRejet, d.MotifRejetPortail, d.NumeroExterne, d.Cnbf, d.NomFichier, d.GuidPiece,
       d.IdDemande, d.IdInstance,
       (SELECT c.Binaire FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Flux') AS Flux
FROM edi.DepotDemat AS d
WHERE d.Nature = N'Enrolement';
GO
-- Les coordonnees d'un avocat.
CREATE VIEW edi.AvocatRecu AS
SELECT d.Id, d.NumeroDossier, d.RecuLe, d.DeposeLe, d.AccuseLe, d.Etat, d.Suite, d.TraiteLe, d.TraitePar, d.PrisPar, d.MotifRejet, d.MotifRejetPortail, d.NumeroExterne, d.Cnbf, d.Siren,
       d.NomFichier, p.TypeMaj, p.TypeIntervenant, p.EstPersonnePhysique, p.Nom, p.Prenom, p.FormeJuridique, p.Denomination, p.CnbfStructure, p.IdAdresse, p.Telephone,
       p.Telephone2, p.Telephone3, p.Fax, p.Fax2, p.Fax3, p.Courriel, p.Courriel2, p.Courriel3,
       (SELECT c.Binaire FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Flux') AS Flux
FROM edi.DepotDemat AS d LEFT JOIN edi.MiseAJourAvocat AS p ON p.IdDepotDemat = d.Id
WHERE d.Nature = N'Avocat';
GO
-- La demande de renvoi d'un avocat.
CREATE VIEW edi.RenvoiRecu AS
SELECT d.Id, d.NumeroDossier, d.RecuLe, d.DeposeLe, d.AccuseLe, d.Etat, d.Suite, d.TraiteLe, d.TraitePar, d.PrisPar, d.TypeRejet, d.MotifRejet, d.MotifRejetPortail, d.NumeroExterne, d.Cnbf,
       d.NumeroAffaire, d.NomFichier, p.DateAudienceInitiale, p.DateRenvoiDemandee, p.IdAudienceChoisie, p.DatePrononce, p.AccuseRetourLe,
       (SELECT c.Binaire FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Flux') AS Flux
FROM edi.DepotDemat AS d LEFT JOIN edi.DemandeRenvoi AS p ON p.IdDepotDemat = d.Id
WHERE d.Nature = N'Renvoi';
GO
-- Les conclusions et pieces d'un avocat.
CREATE VIEW edi.ConclusionsRecues AS
SELECT d.Id, d.NumeroDossier, d.RecuLe, d.DeposeLe, d.AccuseLe, d.Etat, d.Suite, d.TraiteLe, d.TraitePar, d.PrisPar, d.MotifRejet, d.MotifRejetPortail, d.NumeroExterne, d.Cnbf, d.NumeroAffaire,
       d.TypeDocument, d.NombrePieces, d.NomFichier, d.GuidPiece,
       (SELECT c.Binaire FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Flux') AS Flux
FROM edi.DepotDemat AS d
WHERE d.Nature = N'Conclusions';
GO
-- Un depot du Tribunal Digital.
CREATE VIEW edi.DepotTribunalDigital AS
SELECT d.Id, d.NumeroDossier, d.RecuLe, d.Etat, d.Suite, d.TraiteLe, d.TypeRejet, d.MotifRejet, d.Type, d.Emetteur, d.NumeroExterne, d.NumeroAffaire, d.GuidPiece, d.IndiceTransmission,
       d.SesAccuseLe, d.SesAccepteLe, d.SesRejeteLe, d.SesTransmisLe, d.PortailRecuLe, d.ErreurSes, d.IdDemande, d.IdInstance
FROM edi.DepotDemat AS d
WHERE d.Nature = N'TribunalDigital';
GO
-- Une demande du site du greffe.
CREATE VIEW edi.DemandeSiteWeb AS
SELECT d.Id, d.NumeroDossier, d.RecuLe, d.Etat, d.MotifRejet, d.NumeroExterne, d.Type, d.Courriel, d.IdInstance
FROM edi.DepotDemat AS d
WHERE d.Nature = N'SiteWeb';
GO
-- Un signalement de divergence.
CREATE VIEW edi.DivergenceRecue AS
SELECT d.Id, d.NumeroDossier, d.RecuLe, d.DeposeLe, d.NumeroExterne, d.IdDivergence,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdDepotDemat = d.Id AND c.Nature = N'Json') AS Json
FROM edi.DepotDemat AS d
WHERE d.Nature = N'Divergence';
GO
-- Un message echange avec le portail sur une liasse, des actes ou une surete.
CREATE VIEW edi.MessageFormalite AS
SELECT m.Id, m.IdDepotDemat, m.Sens, m.Ordre, m.CreeLe, m.Emetteur, m.IndiceTransmission, m.EstCloture, m.IdDemandePieces, m.IdInscriptionRegistre, m.IdDemande, m.IdDepot, m.IdReclamationSuite, m.IdFluxSortant, m.IdFluxEntrant,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdEchangeDepot = m.Id AND c.Nature = N'Technique') AS Technique,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdEchangeDepot = m.Id AND c.Nature = N'Fonctionnel') AS Fonctionnel,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdEchangeDepot = m.Id AND c.Nature = N'Complement') AS Complement,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdEchangeDepot = m.Id AND c.Nature = N'Paiement') AS Paiement,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdEchangeDepot = m.Id AND c.Nature = N'Json') AS Json
FROM edi.EchangeDepot AS m
WHERE m.Nature = N'Formalite';
GO
-- Le meme, sur des comptes annuels.
CREATE VIEW edi.MessageComptes AS
SELECT m.Id, m.IdDepotDemat, m.Sens, m.Ordre, m.CreeLe, m.Emetteur, m.IndiceTransmission, m.IdDemande, m.IdDepot, m.IdReclamationSuite, m.IdFluxSortant, m.IdFluxEntrant,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdEchangeDepot = m.Id AND c.Nature = N'Technique') AS Technique,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdEchangeDepot = m.Id AND c.Nature = N'Fonctionnel') AS Fonctionnel,
       (SELECT c.Texte FROM edi.DepotContenu AS c WHERE c.IdEchangeDepot = m.Id AND c.Nature = N'Paiement') AS Paiement
FROM edi.EchangeDepot AS m
WHERE m.Nature = N'Comptes';
GO

-- Ce qui citait un depot par son numero de RIG v2. Une base deja importee recoit ces cles sans relire ses lignes : les depots n'arrivent qu'a l'import suivant, qui les rend fiables (comme EDI-027).
-- Les comptes et les pieces gardent leur numero ; l'enrolement et la notification en changent : ces liens-la repartent de l'import, qui les traduit.
IF OBJECT_ID(N'imp.Correspondance') IS NOT NULL
    EXEC (N'DELETE c FROM imp.Correspondance AS c WHERE c.TableV3 = N''rcs.DemandeObjet'' AND EXISTS (SELECT 1 FROM rcs.DemandeObjet AS o WHERE o.Id = c.IdV3 AND o.IdEnrolement IS NOT NULL);');
DELETE FROM rcs.DemandeObjet WHERE IdEnrolement IS NOT NULL;
UPDATE edi.MentionTransmise SET IdNotification = NULL WHERE IdNotification IS NOT NULL;
ALTER TABLE rcs.DemandeObjet ADD CONSTRAINT FK_DemandeObjet_Enrolement FOREIGN KEY (IdEnrolement) REFERENCES edi.DepotDemat (Id);
ALTER TABLE edi.MentionTransmise ADD CONSTRAINT FK_MentionTransmise_Notification FOREIGN KEY (IdNotification) REFERENCES edi.DepotDemat (Id);
IF EXISTS (SELECT 1 FROM rcs.Depot WHERE IdDepotDemat IS NOT NULL)
    ALTER TABLE rcs.Depot WITH NOCHECK ADD CONSTRAINT FK_Depot_DepotDemat FOREIGN KEY (IdDepotDemat) REFERENCES edi.DepotDemat (Id);
ELSE
    ALTER TABLE rcs.Depot ADD CONSTRAINT FK_Depot_DepotDemat FOREIGN KEY (IdDepotDemat) REFERENCES edi.DepotDemat (Id);
CREATE INDEX IX_Depot_IdDepotDemat ON rcs.Depot (IdDepotDemat) WHERE IdDepotDemat IS NOT NULL;
IF EXISTS (SELECT 1 FROM rcs.ActeSurete WHERE IdPieceDemat IS NOT NULL)
    ALTER TABLE rcs.ActeSurete WITH NOCHECK ADD CONSTRAINT FK_ActeSurete_PieceDemat FOREIGN KEY (IdPieceDemat) REFERENCES edi.PieceDepot (Id);
ELSE
    ALTER TABLE rcs.ActeSurete ADD CONSTRAINT FK_ActeSurete_PieceDemat FOREIGN KEY (IdPieceDemat) REFERENCES edi.PieceDepot (Id);
CREATE INDEX IX_ActeSurete_IdPieceDemat ON rcs.ActeSurete (IdPieceDemat) WHERE IdPieceDemat IS NOT NULL;
