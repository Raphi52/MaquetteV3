-- apres: PCOL-002_modele-cible, RCS-018_saisies-traitements
-- PCOL-003 -- LES PROCEDURES COLLECTIVES ET LEURS EVENEMENTS (lot 20 du plan-ed72ac5b, 29/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.7, mesures et decisions dans
-- procedures.md).
--     pcol.ProcedureCollective   une procedure ouverte contre un debiteur : le debiteur est son dossier (IdDossier, inscrit ou non) et son nom ce jour-la (IdIdentite), jamais recopies
--     pcol.Evenement             ce qui arrive a une procedure, a une prevention, a une instance ou a une mesure : une seule des quatre
--     pcol.EvenementEnAttente    un evenement prepare a l'audience, a creer une fois la decision prise
--     pcol.HistoriqueEtat        chaque etat qu'une procedure a pris, a sa date ; SuiteEtat et EffetEtat : les passages permis et ce qu'ils entrainent
--   et onze listes de codes a la forme unique (modele-cible.md § 2.3). ETAT_PC, MODALITE_INSOLVABILITE et PC_ETAT_MODALITE sont des listes fermees : un CHECK, leurs libelles dans
--   ListeDeCodes.Fermees.

-- ---------------------------------------------------------------------------------------------------- Les listes de codes
CREATE TABLE pcol.FamilleEvenement (
    Code nvarchar(1) NOT NULL CONSTRAINT PK_FamilleEvenement PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_FamilleEvenement_EstActif DEFAULT 1
);

CREATE TABLE pcol.MotifCloture (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_MotifCloture PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_MotifCloture_EstActif DEFAULT 1,
    Famille nvarchar(2) NULL CONSTRAINT CK_MotifCloture_Famille CHECK (Famille IN (N'PC', N'PR')), -- le code vaut pour une procedure collective (PC) ou pour une prevention (PR)
    EstArretDiffusion bit NOT NULL CONSTRAINT DF_MotifCloture_EstArretDiffusion DEFAULT 0,
    EstSurveilleRcs bit NOT NULL CONSTRAINT DF_MotifCloture_EstSurveilleRcs DEFAULT 0,
    EstSurveilleDissolution bit NOT NULL CONSTRAINT DF_MotifCloture_EstSurveilleDissolution DEFAULT 0,
    EstSurveilleComptes bit NOT NULL CONSTRAINT DF_MotifCloture_EstSurveilleComptes DEFAULT 0,
    RubriqueCng nvarchar(5) NULL -- le chiffre de l'observatoire statistique (RCS-217) que ce motif compte
);

CREATE TABLE pcol.Solution (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_Solution PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_Solution_EstActif DEFAULT 1,
    Famille nvarchar(2) NULL CONSTRAINT CK_Solution_Famille CHECK (Famille IN (N'PC', N'PR')), -- le code vaut pour une procedure collective (PC) ou pour une prevention (PR)
    EstSurveilleeRcs bit NOT NULL CONSTRAINT DF_Solution_EstSurveilleeRcs DEFAULT 0,
    EstSurveilleeDissolution bit NOT NULL CONSTRAINT DF_Solution_EstSurveilleeDissolution DEFAULT 0,
    EstSurveilleeComptes bit NOT NULL CONSTRAINT DF_Solution_EstSurveilleeComptes DEFAULT 0
);

CREATE TABLE pcol.TypeProcedure (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeProcedure PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeProcedure_EstActif DEFAULT 1
);

CREATE TABLE pcol.RegimeProcedure (
    Code nvarchar(1) NOT NULL CONSTRAINT PK_RegimeProcedure PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_RegimeProcedure_EstActif DEFAULT 1
);

CREATE TABLE pcol.LienProcedure (
    Code nvarchar(3) NOT NULL CONSTRAINT PK_LienProcedure PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_LienProcedure_EstActif DEFAULT 1
);

CREATE TABLE pcol.CategorieTae (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_CategorieTae PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_CategorieTae_EstActif DEFAULT 1,
    AObservation bit NOT NULL CONSTRAINT DF_CategorieTae_AObservation DEFAULT 0
);

CREATE TABLE pcol.RoleProcedure (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_RoleProcedure PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_RoleProcedure_EstActif DEFAULT 1,
    Entites nvarchar(120) NULL,
    TypeDeposant nvarchar(50) NULL
);

CREATE TABLE pcol.TypeActeProcedure (
    Code nvarchar(3) NOT NULL CONSTRAINT PK_TypeActeProcedure PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeActeProcedure_EstActif DEFAULT 1,
    CodeActe nvarchar(20) NULL,
    CodeStatistique nvarchar(16) NULL,
    AuteurSaisine nvarchar(1) NULL,
    RoleDemandeur nvarchar(10) NULL CONSTRAINT FK_TypeActeProcedure_RoleDemandeur REFERENCES pcol.RoleProcedure (Code)
);
CREATE INDEX IX_TypeActeProcedure_RoleDemandeur ON pcol.TypeActeProcedure (RoleDemandeur);

CREATE TABLE pcol.TypeEvenement (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_TypeEvenement PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    LibelleExhaustif nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeEvenement_EstActif DEFAULT 1,
    FamilleEvenement nvarchar(1) NULL CONSTRAINT FK_TypeEvenement_FamilleEvenement REFERENCES pcol.FamilleEvenement (Code),
    TypeEvenementProcedure nvarchar(10) NULL CONSTRAINT FK_TypeEvenement_TypeEvenementProcedure REFERENCES pcol.TypeEvenement (Code),
    TypeEvenementFutur nvarchar(10) NULL CONSTRAINT FK_TypeEvenement_TypeEvenementFutur REFERENCES pcol.TypeEvenement (Code),
    TypeEvenementExpire nvarchar(10) NULL CONSTRAINT FK_TypeEvenement_TypeEvenementExpire REFERENCES pcol.TypeEvenement (Code),
    TypeEvenementProcedureFutur nvarchar(10) NULL CONSTRAINT FK_TypeEvenement_TypeEvenementProcedureFutur REFERENCES pcol.TypeEvenement (Code),
    TypeEvenementProcedureExpire nvarchar(10) NULL CONSTRAINT FK_TypeEvenement_TypeEvenementProcedureExpire REFERENCES pcol.TypeEvenement (Code),
    MoisDateFixe tinyint NULL,
    SemainesDateFixe tinyint NULL,
    JoursDateFixe tinyint NULL,
    MoisDateMaximale tinyint NULL,
    SemainesDateMaximale tinyint NULL,
    JoursDateMaximale tinyint NULL,
    MoisDateMinimale tinyint NULL,
    SemainesDateMinimale tinyint NULL,
    JoursDateMinimale tinyint NULL,
    MoisDateFixeProcedure tinyint NULL,
    SemainesDateFixeProcedure tinyint NULL,
    JoursDateFixeProcedure tinyint NULL,
    MoisDateMaximaleProcedure tinyint NULL,
    SemainesDateMaximaleProcedure tinyint NULL,
    JoursDateMaximaleProcedure tinyint NULL,
    MoisDateMinimaleProcedure tinyint NULL,
    SemainesDateMinimaleProcedure tinyint NULL,
    JoursDateMinimaleProcedure tinyint NULL,
    AConvocation bit NOT NULL CONSTRAINT DF_TypeEvenement_AConvocation DEFAULT 0,
    TexteConvocation nvarchar(max) NULL,
    ADepot bit NOT NULL CONSTRAINT DF_TypeEvenement_ADepot DEFAULT 0,
    CategorieDepot nvarchar(3) NULL,
    ADepotProcedure bit NOT NULL CONSTRAINT DF_TypeEvenement_ADepotProcedure DEFAULT 0,
    CategorieDepotProcedure nvarchar(3) NULL,
    AAnnonceBodacc bit NOT NULL CONSTRAINT DF_TypeEvenement_AAnnonceBodacc DEFAULT 0,
    TypeBodacc nvarchar(5) NULL,
    APublicationRessort bit NOT NULL CONSTRAINT DF_TypeEvenement_APublicationRessort DEFAULT 0,
    TypePublicationRessort nvarchar(5) NULL,
    TypeAnnonceJournal nvarchar(5) NULL,
    ACasierJudiciaire bit NOT NULL CONSTRAINT DF_TypeEvenement_ACasierJudiciaire DEFAULT 0,
    TypeEvenementRegistre nvarchar(10) NULL,
    CodeMention nvarchar(5) NULL,
    TypeMention nvarchar(2) NULL,
    AMentionDuree bit NOT NULL CONSTRAINT DF_TypeEvenement_AMentionDuree DEFAULT 0,
    DureeMention nvarchar(4) NULL,
    CodeJugementBanqueFrance nvarchar(3) NULL,
    MasqueNarratif nvarchar(1000) NULL,
    APieceNumeriseeInstance bit NOT NULL CONSTRAINT DF_TypeEvenement_APieceNumeriseeInstance DEFAULT 0,
    APieceNumeriseeProcedure bit NOT NULL CONSTRAINT DF_TypeEvenement_APieceNumeriseeProcedure DEFAULT 0,
    NaturePiece nvarchar(50) NULL,
    TypeDeposant nvarchar(50) NULL,
    NomDeposant nvarchar(100) NULL,
    ANotificationGreffe bit NOT NULL CONSTRAINT DF_TypeEvenement_ANotificationGreffe DEFAULT 0,
    EstCompatibleOrdonnance bit NOT NULL CONSTRAINT DF_TypeEvenement_EstCompatibleOrdonnance DEFAULT 0,
    EstCompatibleInjonctionPayer bit NOT NULL CONSTRAINT DF_TypeEvenement_EstCompatibleInjonctionPayer DEFAULT 0,
    EstCompatibleJugeCommissaire bit NOT NULL CONSTRAINT DF_TypeEvenement_EstCompatibleJugeCommissaire DEFAULT 0,
    EstCompatibleContentieux bit NOT NULL CONSTRAINT DF_TypeEvenement_EstCompatibleContentieux DEFAULT 0,
    EstCompatibleRefere bit NOT NULL CONSTRAINT DF_TypeEvenement_EstCompatibleRefere DEFAULT 0,
    EstCompatibleProcedure bit NOT NULL CONSTRAINT DF_TypeEvenement_EstCompatibleProcedure DEFAULT 0,
    EstCompatiblePrevention bit NOT NULL CONSTRAINT DF_TypeEvenement_EstCompatiblePrevention DEFAULT 0,
    EstCompatibleExpertise bit NOT NULL CONSTRAINT DF_TypeEvenement_EstCompatibleExpertise DEFAULT 0,
    RubriqueCng nvarchar(5) NULL -- le chiffre de l'observatoire statistique que cet evenement compte
);
CREATE INDEX IX_TypeEvenement_FamilleEvenement ON pcol.TypeEvenement (FamilleEvenement);
CREATE INDEX IX_TypeEvenement_TypeEvenementProcedure ON pcol.TypeEvenement (TypeEvenementProcedure);
CREATE INDEX IX_TypeEvenement_TypeEvenementFutur ON pcol.TypeEvenement (TypeEvenementFutur);
CREATE INDEX IX_TypeEvenement_TypeEvenementExpire ON pcol.TypeEvenement (TypeEvenementExpire);
CREATE INDEX IX_TypeEvenement_TypeEvenementProcedureFutur ON pcol.TypeEvenement (TypeEvenementProcedureFutur);
CREATE INDEX IX_TypeEvenement_TypeEvenementProcedureExpire ON pcol.TypeEvenement (TypeEvenementProcedureExpire);

CREATE TABLE pcol.EtatProcedure (
    Code nvarchar(20) NOT NULL CONSTRAINT PK_EtatProcedure PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_EtatProcedure_EstActif DEFAULT 1,
    EstOuverture bit NOT NULL CONSTRAINT DF_EtatProcedure_EstOuverture DEFAULT 0,
    EstCloture bit NOT NULL CONSTRAINT DF_EtatProcedure_EstCloture DEFAULT 0,
    ModaliteRegime nvarchar(1) NULL CONSTRAINT CK_EtatProcedure_ModaliteRegime CHECK (ModaliteRegime IN (N'F', N'G', N'O')),
    ModalitePoursuiteActivite nvarchar(1) NULL CONSTRAINT CK_EtatProcedure_ModalitePoursuiteActivite CHECK (ModalitePoursuiteActivite IN (N'0', N'1', N'2', N'3')),
    ModaliteAdministrateur nvarchar(1) NULL CONSTRAINT CK_EtatProcedure_ModaliteAdministrateur CHECK (ModaliteAdministrateur IN (N'0', N'1', N'2', N'3')),
    RegimeStatistique nvarchar(10) NULL,
    TraitementsInduits nvarchar(40) NULL,
    EstResolutionPlan bit NOT NULL CONSTRAINT DF_EtatProcedure_EstResolutionPlan DEFAULT 0,
    EstMajProcedure bit NOT NULL CONSTRAINT DF_EtatProcedure_EstMajProcedure DEFAULT 0,
    AAudienceFuture bit NOT NULL CONSTRAINT DF_EtatProcedure_AAudienceFuture DEFAULT 0,
    MotifCloture nvarchar(5) NULL CONSTRAINT FK_EtatProcedure_MotifCloture REFERENCES pcol.MotifCloture (Code),
    EstConversionLiquidation bit NOT NULL CONSTRAINT DF_EtatProcedure_EstConversionLiquidation DEFAULT 0,
    EstExtension bit NOT NULL CONSTRAINT DF_EtatProcedure_EstExtension DEFAULT 0,
    EstASauver bit NOT NULL CONSTRAINT DF_EtatProcedure_EstASauver DEFAULT 0
);
CREATE INDEX IX_EtatProcedure_MotifCloture ON pcol.EtatProcedure (MotifCloture);
-- ---------------------------------------------------------------------------------------------------- La procedure
CREATE TABLE pcol.ProcedureCollective (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ProcedureCollective PRIMARY KEY,
    NumeroProcedure nvarchar(10) NULL,          -- « 2023RJ0021 » ; pas unique : un numero de RIG_DEV sert deux fois
    IdDossier int NULL CONSTRAINT FK_ProcedureCollective_Dossier REFERENCES rcs.Dossier (Id), -- le debiteur, inscrit ou non
    IdIdentite int NOT NULL CONSTRAINT FK_ProcedureCollective_Identite REFERENCES rcs.Identite (Id), -- son nom a l'ouverture ; sa personne est celle de cette identite
    IdAdresse int NULL CONSTRAINT FK_ProcedureCollective_Adresse REFERENCES rcs.Adresse (Id),
    IdClient int NULL,                          -- vise v2.CLIENT, jusqu'a fac.Client (lot 23) ; vide : aucun compte ouvert, l'ecran « Correction d'erreur » la liste
    IdPayeur int NULL,                          -- vise v2.PAYEUR, jusqu'a fac.Payeur (lot 23)
    IdProcedureJointe int NULL CONSTRAINT FK_ProcedureCollective_ProcedureJointe REFERENCES pcol.ProcedureCollective (Id),
    Etat nvarchar(5) NOT NULL CONSTRAINT CK_ProcedureCollective_Etat CHECK (Etat IN (N'1', N'2', N'3', N'4', N'5', N'8', N'9', N'N', N'10', N'14', N'15')), -- ListeDeCodes.Fermees (ETAT_PC)
    TypeProcedure nvarchar(5) NOT NULL CONSTRAINT FK_ProcedureCollective_TypeProcedure REFERENCES pcol.TypeProcedure (Code),
    RegimeOuverture nvarchar(1) NULL CONSTRAINT FK_ProcedureCollective_RegimeOuverture REFERENCES pcol.RegimeProcedure (Code),
    RegimeProcedure nvarchar(1) NULL CONSTRAINT FK_ProcedureCollective_RegimeProcedure REFERENCES pcol.RegimeProcedure (Code),
    TypeActeProcedure nvarchar(3) NULL CONSTRAINT FK_ProcedureCollective_TypeActeProcedure REFERENCES pcol.TypeActeProcedure (Code), -- l'acte qui a saisi le tribunal
    DateActe date NULL,
    DateOuverture date NULL,
    DateSauvegarde date NULL,
    DateSortieCrise date NULL,
    DateRetablissementProfessionnel date NULL,
    DateCessationPaiements date NULL,
    Solution nvarchar(5) NULL CONSTRAINT FK_ProcedureCollective_Solution REFERENCES pcol.Solution (Code),
    DateSolution date NULL,
    SecondeSolution nvarchar(5) NULL CONSTRAINT FK_ProcedureCollective_SecondeSolution REFERENCES pcol.Solution (Code),
    DateSecondeSolution date NULL,
    MotifCloture nvarchar(5) NULL CONSTRAINT FK_ProcedureCollective_MotifCloture REFERENCES pcol.MotifCloture (Code),
    DateCloture date NULL,
    SecondMotifCloture nvarchar(5) NULL CONSTRAINT FK_ProcedureCollective_SecondMotifCloture REFERENCES pcol.MotifCloture (Code),
    DateSecondeCloture date NULL,
    LienProcedure nvarchar(3) NULL CONSTRAINT FK_ProcedureCollective_LienProcedure REFERENCES pcol.LienProcedure (Code), -- son lien avec la procedure principale (extension, confusion...)
    NomAffaire nvarchar(500) NOT NULL,          -- le nom que porte l'affaire au tribunal, ce jour-la : il fait foi sur les actes
    NomAffaireFichier nvarchar(250) NULL,       -- le nom qu'un mandataire lui donne dans son fichier de creances
    NomDebiteurPrincipal nvarchar(250) NULL,
    InformationsComplementaires nvarchar(max) NULL,
    CategorieJuridique nvarchar(5) NULL CONSTRAINT FK_ProcedureCollective_CategorieJuridique REFERENCES ref.CategorieJuridique (Code),
    TypePatrimoine nvarchar(5) NULL CONSTRAINT FK_ProcedureCollective_TypePatrimoine REFERENCES rcs.TypePatrimoine (Code),
    NombreEtablissements int NULL,
    EstInscriteMetiers bit NOT NULL CONSTRAINT DF_ProcedureCollective_EstInscriteMetiers DEFAULT 0, -- au repertoire des metiers
    NumeroMetiers nvarchar(10) NULL,
    DepartementMetiers nvarchar(3) NULL,
    DependanceMetiers nvarchar(10) NULL,
    EstExterieure bit NOT NULL CONSTRAINT DF_ProcedureCollective_EstExterieure DEFAULT 0, -- ouverte devant une autre juridiction
    JuridictionExterieure nvarchar(10) NULL,    -- vise v2.JURIDICTION_EXTERIEURE, jusqu'a ref.Juridiction (lot 30)
    EstTribunalSpecialise bit NOT NULL CONSTRAINT DF_ProcedureCollective_EstTribunalSpecialise DEFAULT 0,
    EstInsolvabiliteEuropeenne bit NOT NULL CONSTRAINT DF_ProcedureCollective_EstInsolvabiliteEuropeenne DEFAULT 0,
    ModaliteInsolvabilite nvarchar(30) NULL CONSTRAINT CK_ProcedureCollective_ModaliteInsolvabilite CHECK (ModaliteInsolvabilite IN (N'1', N'2', N'3', N'4')), -- ListeDeCodes.Fermees (MODALITE_INSOLVABILITE)
    EstTae bit NOT NULL CONSTRAINT DF_ProcedureCollective_EstTae DEFAULT 0, -- competence du tribunal des activites economiques
    CategorieTae nvarchar(5) NULL CONSTRAINT FK_ProcedureCollective_CategorieTae REFERENCES pcol.CategorieTae (Code),
    ObservationTae nvarchar(500) NULL,
    EstAuForfait bit NOT NULL CONSTRAINT DF_ProcedureCollective_EstAuForfait DEFAULT 0, -- le forfait de la procedure est deja facture
    EstNonDiffusable bit NOT NULL CONSTRAINT DF_ProcedureCollective_EstNonDiffusable DEFAULT 0,
    EstRetenue bit NOT NULL CONSTRAINT DF_ProcedureCollective_EstRetenue DEFAULT 0, -- a ne pas transmettre
    EstEnvoyeeExperian bit NOT NULL CONSTRAINT DF_ProcedureCollective_EstEnvoyeeExperian DEFAULT 0, -- le suivi des deux envois reste sur la procedure jusqu'a edi.Transmission (lot 24)
    EnvoyeeExperianLe datetime2(3) NULL,
    EstEnvoyeeInfogreffe bit NOT NULL CONSTRAINT DF_ProcedureCollective_EstEnvoyeeInfogreffe DEFAULT 0,
    EnvoyeeInfogreffeLe datetime2(3) NULL,
    NumeroSource nvarchar(36) NULL,             -- ce que cite une edition
    ModifieeLe datetime2(3) NOT NULL CONSTRAINT DF_ProcedureCollective_ModifieeLe DEFAULT SYSDATETIME(),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ProcedureCollective_IdV2 ON pcol.ProcedureCollective (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ProcedureCollective_NumeroProcedure ON pcol.ProcedureCollective (NumeroProcedure);
CREATE INDEX IX_ProcedureCollective_IdDossier ON pcol.ProcedureCollective (IdDossier);
CREATE INDEX IX_ProcedureCollective_IdIdentite ON pcol.ProcedureCollective (IdIdentite);
CREATE INDEX IX_ProcedureCollective_IdAdresse ON pcol.ProcedureCollective (IdAdresse);
CREATE INDEX IX_ProcedureCollective_IdClient ON pcol.ProcedureCollective (IdClient);
CREATE INDEX IX_ProcedureCollective_IdProcedureJointe ON pcol.ProcedureCollective (IdProcedureJointe) WHERE IdProcedureJointe IS NOT NULL;
CREATE INDEX IX_ProcedureCollective_TypeProcedure ON pcol.ProcedureCollective (TypeProcedure);
CREATE INDEX IX_ProcedureCollective_RegimeOuverture ON pcol.ProcedureCollective (RegimeOuverture);
CREATE INDEX IX_ProcedureCollective_RegimeProcedure ON pcol.ProcedureCollective (RegimeProcedure);
CREATE INDEX IX_ProcedureCollective_TypeActeProcedure ON pcol.ProcedureCollective (TypeActeProcedure);
CREATE INDEX IX_ProcedureCollective_Solution ON pcol.ProcedureCollective (Solution, DateSolution);
CREATE INDEX IX_ProcedureCollective_SecondeSolution ON pcol.ProcedureCollective (SecondeSolution) WHERE SecondeSolution IS NOT NULL;
CREATE INDEX IX_ProcedureCollective_MotifCloture ON pcol.ProcedureCollective (MotifCloture, DateCloture);
CREATE INDEX IX_ProcedureCollective_SecondMotifCloture ON pcol.ProcedureCollective (SecondMotifCloture) WHERE SecondMotifCloture IS NOT NULL;
CREATE INDEX IX_ProcedureCollective_LienProcedure ON pcol.ProcedureCollective (LienProcedure) WHERE LienProcedure IS NOT NULL;
CREATE INDEX IX_ProcedureCollective_CategorieJuridique ON pcol.ProcedureCollective (CategorieJuridique);
CREATE INDEX IX_ProcedureCollective_TypePatrimoine ON pcol.ProcedureCollective (TypePatrimoine) WHERE TypePatrimoine IS NOT NULL;
CREATE INDEX IX_ProcedureCollective_CategorieTae ON pcol.ProcedureCollective (CategorieTae) WHERE CategorieTae IS NOT NULL;
CREATE INDEX IX_ProcedureCollective_DateCloture ON pcol.ProcedureCollective (DateCloture);

-- ---------------------------------------------------------------------------------------------------- Ce qui lui arrive
CREATE TABLE pcol.Evenement (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Evenement PRIMARY KEY,
    NumeroSource nvarchar(36) NULL,             -- ce que cite une edition ou un partenaire, et ce qu'un evenement lie nomme
    IdProcedure int NULL CONSTRAINT FK_Evenement_Procedure REFERENCES pcol.ProcedureCollective (Id),
    IdPrevention int NULL,                      -- vise v2.PREVENTION, jusqu'a pcol.Prevention (lot 22)
    IdInstance int NULL,                        -- vise v2.INSTANCE, jusqu'a pcol.Instance (lot 21)
    IdMesure int NULL,                          -- vise v2.MESURE, jusqu'a pcol.Mesure (lot 22)
    IdOperationMesure int NULL,                 -- vise v2.COMPTE_MESURE, jusqu'a pcol.OperationMesure (lot 22)
    IdOperationMesureLiee int NULL,             -- de meme
    NumeroOrdre smallint NULL,
    TypeEvenement nvarchar(10) NOT NULL CONSTRAINT FK_Evenement_TypeEvenement REFERENCES pcol.TypeEvenement (Code),
    FamilleEvenement nvarchar(1) NULL CONSTRAINT FK_Evenement_FamilleEvenement REFERENCES pcol.FamilleEvenement (Code),
    DateEvenement date NULL,
    DateMinimale date NULL,
    DateMaximale date NULL,
    DateFixe date NULL,
    DatePact date NULL,
    EstSurvenu bit NOT NULL CONSTRAINT DF_Evenement_EstSurvenu DEFAULT 0,
    EstDelaiExpire bit NOT NULL CONSTRAINT DF_Evenement_EstDelaiExpire DEFAULT 0,
    EstSignifieAPersonne bit NULL,              -- vide : la signification n'a pas eu lieu, ou l'huissier ne l'a pas dit
    Auteur nvarchar(128) NULL,
    Texte nvarchar(max) NULL,
    TexteConvocation nvarchar(max) NULL,
    TexteNarratif nvarchar(2000) NULL,
    EstMentionOffice bit NOT NULL CONSTRAINT DF_Evenement_EstMentionOffice DEFAULT 0, -- la mention d'office au registre est enregistree
    NumeroMention nvarchar(500) NULL,           -- le numero que le registre lui a donne ; plusieurs, colles
    NumeroRadiation nvarchar(500) NULL,         -- de meme pour la radiation d'office
    NumeroSourceLie nvarchar(36) NULL,          -- l'evenement qu'il suit : son NumeroSource (sur 204 089 de RIG_DEV, 2 881 ne sont plus la, d'ou l'absence de cle)
    NumeroSourceRecours nvarchar(36) NULL,      -- la voie de recours qu'il suit ; VOIE_RECOURS part au lot 31
    DureeMention nvarchar(4) NULL,              -- la duree d'une interdiction de gerer, et qui elle frappe
    CiviliteSanctionne nvarchar(7) NULL,
    NomSanctionne nvarchar(50) NULL,
    PrenomSanctionne nvarchar(50) NULL,
    APieceNumerisee bit NOT NULL CONSTRAINT DF_Evenement_APieceNumerisee DEFAULT 0, -- la piece attendue, connue avant d'etre numerisee ; une fois la, elle est dans doc.Piece
    NaturePiece nvarchar(50) NULL,
    TypeDeposant nvarchar(50) NULL,
    IdDeposant int NULL,                        -- la ligne que TypeDeposant dit (partie, mandataire, juge...)
    NomDeposant nvarchar(100) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_Evenement_Porteur CHECK (IIF(IdProcedure IS NULL, 0, 1) + IIF(IdPrevention IS NULL, 0, 1) + IIF(IdInstance IS NULL, 0, 1) + IIF(IdMesure IS NULL, 0, 1) = 1)
);
CREATE UNIQUE INDEX UX_Evenement_IdV2 ON pcol.Evenement (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Evenement_IdProcedure ON pcol.Evenement (IdProcedure) INCLUDE (TypeEvenement, DateEvenement, EstSurvenu) WHERE IdProcedure IS NOT NULL;
CREATE INDEX IX_Evenement_IdPrevention ON pcol.Evenement (IdPrevention) WHERE IdPrevention IS NOT NULL;
CREATE INDEX IX_Evenement_IdInstance ON pcol.Evenement (IdInstance) INCLUDE (TypeEvenement, DateEvenement, EstSurvenu) WHERE IdInstance IS NOT NULL;
CREATE INDEX IX_Evenement_IdMesure ON pcol.Evenement (IdMesure) WHERE IdMesure IS NOT NULL;
CREATE INDEX IX_Evenement_IdOperationMesure ON pcol.Evenement (IdOperationMesure) WHERE IdOperationMesure IS NOT NULL;
CREATE INDEX IX_Evenement_IdOperationMesureLiee ON pcol.Evenement (IdOperationMesureLiee) WHERE IdOperationMesureLiee IS NOT NULL;
CREATE INDEX IX_Evenement_TypeEvenement ON pcol.Evenement (TypeEvenement, DateEvenement) INCLUDE (EstSurvenu);
CREATE INDEX IX_Evenement_FamilleEvenement ON pcol.Evenement (FamilleEvenement);
CREATE INDEX IX_Evenement_NumeroSource ON pcol.Evenement (NumeroSource) WHERE NumeroSource IS NOT NULL;
CREATE INDEX IX_Evenement_NumeroSourceLie ON pcol.Evenement (NumeroSourceLie) WHERE NumeroSourceLie IS NOT NULL;

CREATE TABLE pcol.EvenementEnAttente (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EvenementEnAttente PRIMARY KEY,
    IdAppelDelibere int NOT NULL CONSTRAINT FK_EvenementEnAttente_AppelDelibere REFERENCES pcol.AppelAffaire (Id), -- l'appel ou l'affaire a ete mise en delibere
    IdAppelPrononce int NOT NULL CONSTRAINT FK_EvenementEnAttente_AppelPrononce REFERENCES pcol.AppelAffaire (Id), -- celui ou la decision se prononce
    TypeEvenement nvarchar(10) NOT NULL CONSTRAINT FK_EvenementEnAttente_TypeEvenement REFERENCES pcol.TypeEvenement (Code),
    TexteMention nvarchar(2000) NULL,
    NomJournal nvarchar(35) NULL,
    TexteBodacc nvarchar(max) NULL,
    DatePact date NULL,
    AEvenementFutur bit NOT NULL CONSTRAINT DF_EvenementEnAttente_AEvenementFutur DEFAULT 1, -- l'evenement futur de la procedure est a creer avec lui
    TraiteLe datetime2(3) NULL,
    IdCompte int NULL CONSTRAINT FK_EvenementEnAttente_Compte REFERENCES soc.Compte (Id),
    IdEvenementInstance int NULL CONSTRAINT FK_EvenementEnAttente_EvenementInstance REFERENCES pcol.Evenement (Id), -- les deux evenements crees : l'un sur l'instance, l'autre sur la procedure
    IdEvenementProcedure int NULL CONSTRAINT FK_EvenementEnAttente_EvenementProcedure REFERENCES pcol.Evenement (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_EvenementEnAttente_IdV2 ON pcol.EvenementEnAttente (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EvenementEnAttente_IdAppelDelibere ON pcol.EvenementEnAttente (IdAppelDelibere);
CREATE INDEX IX_EvenementEnAttente_IdAppelPrononce ON pcol.EvenementEnAttente (IdAppelPrononce);
CREATE INDEX IX_EvenementEnAttente_TypeEvenement ON pcol.EvenementEnAttente (TypeEvenement);
CREATE INDEX IX_EvenementEnAttente_IdCompte ON pcol.EvenementEnAttente (IdCompte);
CREATE INDEX IX_EvenementEnAttente_IdEvenementInstance ON pcol.EvenementEnAttente (IdEvenementInstance);
CREATE INDEX IX_EvenementEnAttente_IdEvenementProcedure ON pcol.EvenementEnAttente (IdEvenementProcedure);

-- ---------------------------------------------------------------------------------------------------- Ses etats
CREATE TABLE pcol.HistoriqueEtat (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_HistoriqueEtat PRIMARY KEY,
    IdProcedure int NOT NULL CONSTRAINT FK_HistoriqueEtat_Procedure REFERENCES pcol.ProcedureCollective (Id),
    EtatProcedure nvarchar(20) NOT NULL CONSTRAINT FK_HistoriqueEtat_EtatProcedure REFERENCES pcol.EtatProcedure (Code),
    DateEtat date NULL,
    CreeLe datetime2(3) NOT NULL CONSTRAINT DF_HistoriqueEtat_CreeLe DEFAULT SYSDATETIME(),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_HistoriqueEtat_IdV2 ON pcol.HistoriqueEtat (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_HistoriqueEtat_IdProcedure ON pcol.HistoriqueEtat (IdProcedure, DateEtat);
CREATE INDEX IX_HistoriqueEtat_EtatProcedure ON pcol.HistoriqueEtat (EtatProcedure);

CREATE TABLE pcol.SuiteEtat (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_SuiteEtat PRIMARY KEY,
    EtatAvant nvarchar(20) NOT NULL CONSTRAINT FK_SuiteEtat_EtatAvant REFERENCES pcol.EtatProcedure (Code),
    EtatApres nvarchar(20) NOT NULL CONSTRAINT FK_SuiteEtat_EtatApres REFERENCES pcol.EtatProcedure (Code),
    EstParDefaut bit NOT NULL CONSTRAINT DF_SuiteEtat_EstParDefaut DEFAULT 0,
    IdV2 int NULL,
    CONSTRAINT UQ_SuiteEtat_EtatAvant_EtatApres UNIQUE (EtatAvant, EtatApres)
);
CREATE UNIQUE INDEX UX_SuiteEtat_IdV2 ON pcol.SuiteEtat (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_SuiteEtat_EtatApres ON pcol.SuiteEtat (EtatApres);

CREATE TABLE pcol.EffetEtat (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EffetEtat PRIMARY KEY,
    EtatProcedure nvarchar(20) NOT NULL CONSTRAINT FK_EffetEtat_EtatProcedure REFERENCES pcol.EtatProcedure (Code),
    ModalitePoursuiteActivite nvarchar(1) NOT NULL CONSTRAINT CK_EffetEtat_ModalitePoursuiteActivite CHECK (ModalitePoursuiteActivite IN (N'0', N'1', N'2', N'3')),
    ModaliteAdministrateur nvarchar(1) NOT NULL CONSTRAINT CK_EffetEtat_ModaliteAdministrateur CHECK (ModaliteAdministrateur IN (N'0', N'1', N'2', N'3')),
    TypeActeProcedure nvarchar(3) NULL CONSTRAINT FK_EffetEtat_TypeActeProcedure REFERENCES pcol.TypeActeProcedure (Code),
    TypeDecision nvarchar(50) NULL,             -- vise v2.TYPE_DECISION_JUDICIAIRE, jusqu'au lot 21
    TypeEvenement nvarchar(10) NULL CONSTRAINT FK_EffetEtat_TypeEvenement REFERENCES pcol.TypeEvenement (Code),
    TypeEvenementNonInscrit nvarchar(10) NULL CONSTRAINT FK_EffetEtat_TypeEvenementNonInscrit REFERENCES pcol.TypeEvenement (Code), -- selon le debiteur : non-inscrit, morale, physique
    TypeEvenementMorale nvarchar(10) NULL CONSTRAINT FK_EffetEtat_TypeEvenementMorale REFERENCES pcol.TypeEvenement (Code),
    TypeEvenementPhysique nvarchar(10) NULL CONSTRAINT FK_EffetEtat_TypeEvenementPhysique REFERENCES pcol.TypeEvenement (Code),
    IdV2 int NULL,
    CONSTRAINT UQ_EffetEtat_Cas UNIQUE (EtatProcedure, ModalitePoursuiteActivite, ModaliteAdministrateur, TypeActeProcedure)
);
CREATE UNIQUE INDEX UX_EffetEtat_IdV2 ON pcol.EffetEtat (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EffetEtat_TypeActeProcedure ON pcol.EffetEtat (TypeActeProcedure);
CREATE INDEX IX_EffetEtat_TypeEvenement ON pcol.EffetEtat (TypeEvenement);
CREATE INDEX IX_EffetEtat_TypeEvenementNonInscrit ON pcol.EffetEtat (TypeEvenementNonInscrit);
CREATE INDEX IX_EffetEtat_TypeEvenementMorale ON pcol.EffetEtat (TypeEvenementMorale);
CREATE INDEX IX_EffetEtat_TypeEvenementPhysique ON pcol.EffetEtat (TypeEvenementPhysique);
GO

-- ---------------------------------------------------------------------------------------------------- Ceux qui les visaient deja
-- Comme FK_Demande_TypeDemande (RCS-017) : une base deja importee recoit les cles sans relire ses lignes, l'import suivant les rend fiables.
IF EXISTS (SELECT 1 FROM rcs.DemandeObjet WHERE IdProcedure IS NOT NULL)
    ALTER TABLE rcs.DemandeObjet WITH NOCHECK ADD CONSTRAINT FK_DemandeObjet_Procedure FOREIGN KEY (IdProcedure) REFERENCES pcol.ProcedureCollective (Id);
ELSE
    ALTER TABLE rcs.DemandeObjet ADD CONSTRAINT FK_DemandeObjet_Procedure FOREIGN KEY (IdProcedure) REFERENCES pcol.ProcedureCollective (Id);
IF EXISTS (SELECT 1 FROM rcs.DemandeObjet WHERE IdEvenement IS NOT NULL)
    ALTER TABLE rcs.DemandeObjet WITH NOCHECK ADD CONSTRAINT FK_DemandeObjet_Evenement FOREIGN KEY (IdEvenement) REFERENCES pcol.Evenement (Id);
ELSE
    ALTER TABLE rcs.DemandeObjet ADD CONSTRAINT FK_DemandeObjet_Evenement FOREIGN KEY (IdEvenement) REFERENCES pcol.Evenement (Id);
IF EXISTS (SELECT 1 FROM rcs.DemandeCasier WHERE IdEvenement IS NOT NULL)
    ALTER TABLE rcs.DemandeCasier WITH NOCHECK ADD CONSTRAINT FK_DemandeCasier_Evenement FOREIGN KEY (IdEvenement) REFERENCES pcol.Evenement (Id);
ELSE
    ALTER TABLE rcs.DemandeCasier ADD CONSTRAINT FK_DemandeCasier_Evenement FOREIGN KEY (IdEvenement) REFERENCES pcol.Evenement (Id);
