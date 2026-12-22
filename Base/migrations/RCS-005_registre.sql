-- apres: RCS-004_personnes, REF-002_modele-cible
-- RCS-005 -- LE REGISTRE (lot 18 du plan-ed72ac5b, 22/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md §§ 4.1 et 4.3, explique dans registre.md).
--   Le dossier, chaque passage au registre (rcs.Action), et ce qu'un passage porte : depot et ses actes, inscription numerotee, evenements, mentions ; les
--   exercices sociaux avec leurs chiffres. Remplacent rec.DossierRcs et rec.ActionRegistre (REC-012) et les tables v2 du meme sujet. Les numeros de la V2 sont
--   gardes dans Id : les tables encore en v2 (guichet, procedures, factures) visent ces lignes par eux.
--   Deux tables V2, une ligne : EXERCICE et CHIFFRES_SEUILS ; MENTION_OBSERVATION et son texte (OBSERVATION_RCS, OFFICE_PC, OFFICE_AUTRE).

-- TYPE_RCS
CREATE TABLE rcs.TypeRcs (
    Code nvarchar(3) NOT NULL CONSTRAINT PK_TypeRcs PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeRcs_EstActif DEFAULT 1
);

-- MOTIF_IMMAT
CREATE TABLE rcs.MotifImmatriculation (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_MotifImmatriculation PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_MotifImmatriculation_EstActif DEFAULT 1
);

-- ABREGE_PIECE
CREATE TABLE rcs.TypeActe (
    Code nvarchar(16) NOT NULL CONSTRAINT PK_TypeActe PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeActe_EstActif DEFAULT 1,
    Synonyme nvarchar(16) NULL,
    NomPiece nvarchar(128) NULL,
    CodeInfogreffe nvarchar(15) NULL
);

-- CATEGORIE_DEPOT
CREATE TABLE rcs.CategorieDepot (
    Code nvarchar(3) NOT NULL CONSTRAINT PK_CategorieDepot PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_CategorieDepot_EstActif DEFAULT 1,
    EstComptesAnnuels bit NULL,
    TypeNumeroDepot nvarchar(5) NULL,
    AvecCertificatDepot bit NULL
);

-- TYPE_EXERCICE
CREATE TABLE rcs.TypeExercice (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeExercice PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeExercice_EstActif DEFAULT 1
);

-- TYPE_INS_RCS
CREATE TABLE rcs.TypeInscriptionRegistre (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeInscriptionRegistre PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeInscriptionRegistre_EstActif DEFAULT 1
);

-- FORME_PIECE
CREATE TABLE rcs.FormePiece (
    Code nvarchar(3) NOT NULL CONSTRAINT PK_FormePiece PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_FormePiece_EstActif DEFAULT 1
);

-- NATURE_ACTE
CREATE TABLE rcs.NatureActe (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_NatureActe PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_NatureActe_EstActif DEFAULT 1
);

-- CODE_EVENEMENT_RCS
CREATE TABLE rcs.TypeEvenementRegistre (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeEvenementRegistre PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeEvenementRegistre_EstActif DEFAULT 1,
    SynonymesSaisie nvarchar(80) NULL,
    ActivitesCompatibles nvarchar(100) NULL,
    TypesRcs nvarchar(50) NULL,
    TypeInscription nvarchar(5) NULL,
    MotifImmatriculation nvarchar(1) NULL,
    CodeInpi nvarchar(32) NULL,
    EstObjetDepot bit NOT NULL CONSTRAINT DF_TypeEvenementRegistre_EstObjetDepot DEFAULT 0,
    RubriqueBodaccB1 nvarchar(5) NULL,
    EstNotifieAuPrincipal bit NOT NULL CONSTRAINT DF_TypeEvenementRegistre_EstNotifieAuPrincipal DEFAULT 0,
    EstNotifieAuSecondaire bit NOT NULL CONSTRAINT DF_TypeEvenementRegistre_EstNotifieAuSecondaire DEFAULT 0,
    CategorieBodaccMorale nvarchar(5) NULL,
    CategorieBodaccPhysique nvarchar(5) NULL,
    RubriqueBodaccPhysique nvarchar(5) NULL,
    RubriqueBodaccMorale nvarchar(5) NULL,
    SecondeRubriqueBodaccMorale nvarchar(5) NULL,
    CodeInfogreffe nvarchar(15) NULL,
    ParametreOperation nvarchar(5) NULL,
    EstBodaccAssocieUnique bit NOT NULL CONSTRAINT DF_TypeEvenementRegistre_EstBodaccAssocieUnique DEFAULT 0,
    EstBeneficiaire bit NULL
);

-- CODE_MENTION
CREATE TABLE rcs.TypeMention (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeMention PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeMention_EstActif DEFAULT 1,
    Nature nvarchar(1) NULL,
    TexteParDefaut nvarchar(max) NULL,
    EstDiffusableKbis bit NOT NULL CONSTRAINT DF_TypeMention_EstDiffusableKbis DEFAULT 0,
    EstDiffusableHistorique bit NOT NULL CONSTRAINT DF_TypeMention_EstDiffusableHistorique DEFAULT 0,
    AgregatInfogreffe nvarchar(50) NULL
);

-- DOSSIER_RCS
CREATE TABLE rcs.Dossier (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Dossier PRIMARY KEY,
    IdIdentite int NULL CONSTRAINT FK_Dossier_Identite REFERENCES rcs.Identite (Id),
    TypeRcs nvarchar(3) NOT NULL CONSTRAINT FK_Dossier_TypeRcs REFERENCES rcs.TypeRcs (Code),
    NumeroGestion nvarchar(10) NOT NULL,
    Siren nvarchar(9) NULL,
    DateImmatriculation date NOT NULL,
    MotifImmatriculation nvarchar(5) NOT NULL CONSTRAINT FK_Dossier_MotifImmatriculation REFERENCES rcs.MotifImmatriculation (Code),
    DateEffet date NULL,
    NumeroAnterieur nvarchar(11) NULL,
    EstSansActivite bit NOT NULL CONSTRAINT DF_Dossier_EstSansActivite DEFAULT 0,
    DateCessation date NULL,
    DateFormaliteCessation datetime2(3) NULL,
    DateRadiation date NULL,
    ModifieLe datetime2(3) NOT NULL,
    EtatDossier nvarchar(1) NOT NULL CONSTRAINT CK_Dossier_EtatDossier CHECK (EtatDossier IN (N'1', N'2', N'3', N'5')),
    ProcedureCollective nvarchar(3) NULL,
    EstAutoEntrepreneur bit NOT NULL CONSTRAINT DF_Dossier_EstAutoEntrepreneur DEFAULT 0,
    EstAutoEntrepreneurRegularise bit NOT NULL CONSTRAINT DF_Dossier_EstAutoEntrepreneurRegularise DEFAULT 0,
    EstAccre bit NOT NULL CONSTRAINT DF_Dossier_EstAccre DEFAULT 0,
    FinalGestion nvarchar(1) NULL,
    NumeroArchivage nvarchar(10) NULL,
    DateCaducite date NULL,
    DateMajInfogreffe datetime2(3) NULL,
    DateMajIntergreffe datetime2(3) NULL,
    EstEirl bit NOT NULL CONSTRAINT DF_Dossier_EstEirl DEFAULT 0,
    EstSirenProvisoire bit NOT NULL CONSTRAINT DF_Dossier_EstSirenProvisoire DEFAULT 0,
    DatePremiereImmatriculation date NULL,
    EtatInpi nvarchar(30) NULL,
    Euid nvarchar(16) NULL,
    Genre nvarchar(10) NOT NULL CONSTRAINT DF_Dossier_Genre DEFAULT N'Rcs' CONSTRAINT CK_Dossier_Genre CHECK (Genre IN (N'Rcs', N'NonInscrit')),
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Dossier_IdV2 ON rcs.Dossier (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Dossier_IdIdentite ON rcs.Dossier (IdIdentite);
CREATE INDEX IX_Dossier_TypeRcs ON rcs.Dossier (TypeRcs);
CREATE INDEX IX_Dossier_MotifImmatriculation ON rcs.Dossier (MotifImmatriculation);
CREATE UNIQUE INDEX UX_Dossier_NumeroGestion ON rcs.Dossier (Genre, NumeroGestion);
CREATE INDEX IX_Dossier_Siren ON rcs.Dossier (Siren) WHERE Siren IS NOT NULL;

-- EXERCICE
CREATE TABLE rcs.Exercice (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Exercice PRIMARY KEY,
    IdDossier int NOT NULL CONSTRAINT FK_Exercice_Dossier REFERENCES rcs.Dossier (Id),
    IdDiligence int NULL CONSTRAINT FK_Exercice_Diligence REFERENCES rcs.Diligence (Id),
    Ordre smallint NOT NULL,
    TypeExercice nvarchar(5) NOT NULL CONSTRAINT FK_Exercice_TypeExercice REFERENCES rcs.TypeExercice (Code),
    Duree nvarchar(2) NULL,
    EstClotureDerogatoire bit NOT NULL CONSTRAINT DF_Exercice_EstClotureDerogatoire DEFAULT 0,
    DateCloture date NOT NULL,
    EstAssembleeProrogee bit NOT NULL CONSTRAINT DF_Exercice_EstAssembleeProrogee DEFAULT 0,
    DateLimiteAssemblee date NULL,
    DateLimiteDepot date NULL,
    EstDepose bit NOT NULL CONSTRAINT DF_Exercice_EstDepose DEFAULT 0,
    EstPrecedentRessort bit NOT NULL CONSTRAINT DF_Exercice_EstPrecedentRessort DEFAULT 0,
    DateRelance datetime2(3) NULL,
    EtatDca nvarchar(2) NOT NULL CONSTRAINT CK_Exercice_EtatDca CHECK (EtatDca LIKE N'[0-9]' OR EtatDca LIKE N'[0-9][0-9]'),
    EstNonApprouve bit NULL,
    IdDemandeReclamation int NULL,
    DureeBilan nvarchar(2) NULL,
    Monnaie nvarchar(3) NULL CONSTRAINT FK_Exercice_Monnaie REFERENCES ref.Monnaie (Code),
    TotalActif decimal(19,4) NULL,
    ChiffreAffaires decimal(19,4) NULL,
    Resultat decimal(19,4) NULL,
    NombreSalaries int NULL,
    CapitauxPropres decimal(19,4) NULL,
    AutresFondsPropres decimal(19,4) NULL,
    CapitalSocial decimal(19,4) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Exercice_IdV2 ON rcs.Exercice (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Exercice_IdDossier ON rcs.Exercice (IdDossier);
CREATE INDEX IX_Exercice_IdDiligence ON rcs.Exercice (IdDiligence);
CREATE INDEX IX_Exercice_TypeExercice ON rcs.Exercice (TypeExercice);
CREATE INDEX IX_Exercice_Monnaie ON rcs.Exercice (Monnaie);

-- DEPOT_RCS
CREATE TABLE rcs.Depot (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Depot PRIMARY KEY,
    IdExercice int NULL CONSTRAINT FK_Depot_Exercice REFERENCES rcs.Exercice (Id),
    NumeroDepot nvarchar(12) NOT NULL,
    DateDepot date NOT NULL,
    CategorieDepot nvarchar(3) NOT NULL CONSTRAINT FK_Depot_CategorieDepot REFERENCES rcs.CategorieDepot (Code),
    EstSaisieSimplifiee bit NOT NULL CONSTRAINT DF_Depot_EstSaisieSimplifiee DEFAULT 0,
    EstEnvoyeInpi bit NOT NULL CONSTRAINT DF_Depot_EstEnvoyeInpi DEFAULT 0,
    EstGratuit bit NOT NULL CONSTRAINT DF_Depot_EstGratuit DEFAULT 0,
    NumeroDepotAnnule nvarchar(12) NULL,
    NumeroDepotRemplace nvarchar(12) NULL,
    EstSansBodacc bit NOT NULL CONSTRAINT DF_Depot_EstSansBodacc DEFAULT 0,
    IdDepotDemat int NULL,
    GuidBordereauMandataire uniqueidentifier NULL,
    NombrePages int NULL,
    EstConfidentiel bit NOT NULL CONSTRAINT DF_Depot_EstConfidentiel DEFAULT 0,
    EstDispenseAnnexe bit NOT NULL CONSTRAINT DF_Depot_EstDispenseAnnexe DEFAULT 0,
    EstResultatConfidentiel bit NOT NULL CONSTRAINT DF_Depot_EstResultatConfidentiel DEFAULT 0,
    EstPresentationSimplifiee bit NOT NULL CONSTRAINT DF_Depot_EstPresentationSimplifiee DEFAULT 0,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Depot_IdV2 ON rcs.Depot (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Depot_IdExercice ON rcs.Depot (IdExercice);
CREATE INDEX IX_Depot_CategorieDepot ON rcs.Depot (CategorieDepot);
CREATE INDEX IX_Depot_NumeroDepot ON rcs.Depot (NumeroDepot);

-- ACTE_DEPOSE
CREATE TABLE rcs.ActeDepose (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ActeDepose PRIMARY KEY,
    IdDepot int NOT NULL CONSTRAINT FK_ActeDepose_Depot REFERENCES rcs.Depot (Id),
    Ordre int NOT NULL,
    TypeActe nvarchar(16) NOT NULL CONSTRAINT FK_ActeDepose_TypeActe REFERENCES rcs.TypeActe (Code),
    FormePiece nvarchar(3) NULL CONSTRAINT FK_ActeDepose_FormePiece REFERENCES rcs.FormePiece (Code),
    NatureActe nvarchar(5) NULL CONSTRAINT FK_ActeDepose_NatureActe REFERENCES rcs.NatureActe (Code),
    Nombre nvarchar(1) NULL,
    DateActe date NULL,
    Description nvarchar(256) NULL,
    NombrePages smallint NULL,
    EstCommandable bit NOT NULL CONSTRAINT DF_ActeDepose_EstCommandable DEFAULT 0,
    EstSansDocument bit NOT NULL CONSTRAINT DF_ActeDepose_EstSansDocument DEFAULT 0,
    EstNumeriseTransfere bit NULL,
    GuidDocument uniqueidentifier NULL,
    TailleDocument int NULL,
    EmpreinteMd5 nvarchar(32) NULL,
    AvecPageGarde bit NULL,
    GuidBordereauMandataire uniqueidentifier NULL,
    SaisieBilanTermineeLe datetime2(3) NULL,
    CodeRejetBilan nvarchar(2) NULL,
    MotifRejetBilan nvarchar(255) NULL,
    EtatInfogreffe nvarchar(2) NULL,
    EnvoyeInfogreffeLe datetime2(3) NULL,
    CompteRenduInfogreffeLe datetime2(3) NULL,
    MotifRejetInfogreffe nvarchar(400) NULL,
    EstImageATransferer bit NULL,
    EtatInpi nvarchar(2) NULL,
    EtatInpiDonnees nvarchar(2) NULL,
    IdFluxCommandeWeb int NULL,
    CommandeWebLe datetime2(3) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ActeDepose_IdV2 ON rcs.ActeDepose (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ActeDepose_IdDepot ON rcs.ActeDepose (IdDepot);
CREATE INDEX IX_ActeDepose_TypeActe ON rcs.ActeDepose (TypeActe);
CREATE INDEX IX_ActeDepose_FormePiece ON rcs.ActeDepose (FormePiece);
CREATE INDEX IX_ActeDepose_NatureActe ON rcs.ActeDepose (NatureActe);

-- INSCRIPTION_RCS
CREATE TABLE rcs.InscriptionRegistre (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_InscriptionRegistre PRIMARY KEY,
    NumeroChrono nvarchar(10) NOT NULL,
    TypeInscription nvarchar(5) NOT NULL CONSTRAINT FK_InscriptionRegistre_TypeInscription REFERENCES rcs.TypeInscriptionRegistre (Code),
    DateFormalite datetime2(3) NOT NULL,
    EstEnvoyeeInpi bit NOT NULL CONSTRAINT DF_InscriptionRegistre_EstEnvoyeeInpi DEFAULT 0,
    EtatInpi nvarchar(2) NULL,
    EtatEnvoiInpi nvarchar(30) NULL,
    IdRegistreAuthentique int NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_InscriptionRegistre_IdV2 ON rcs.InscriptionRegistre (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_InscriptionRegistre_TypeInscription ON rcs.InscriptionRegistre (TypeInscription);
CREATE INDEX IX_InscriptionRegistre_IdRegistreAuthentique ON rcs.InscriptionRegistre (IdRegistreAuthentique);
CREATE INDEX IX_InscriptionRegistre_NumeroChrono ON rcs.InscriptionRegistre (NumeroChrono);

-- ACTION_RCS
CREATE TABLE rcs.Action (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Action PRIMARY KEY,
    IdDossier int NULL CONSTRAINT FK_Action_Dossier REFERENCES rcs.Dossier (Id),
    IdDepot int NULL CONSTRAINT FK_Action_Depot REFERENCES rcs.Depot (Id),
    IdAnnonceBodacc int NULL,
    IdInscriptionRegistre int NULL CONSTRAINT FK_Action_InscriptionRegistre REFERENCES rcs.InscriptionRegistre (Id),
    IdPassageCfe int NULL,
    IdNonInscrit int NULL,
    IdInstance int NULL,
    NumeroArrivee nvarchar(10) NULL,
    DateArrivee datetime2(3) NULL,
    CodeProcessus nvarchar(40) NOT NULL,
    EtatAction nvarchar(1) NOT NULL CONSTRAINT CK_Action_EtatAction CHECK (EtatAction IN (N'1', N'2', N'3')),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Action_IdV2 ON rcs.Action (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Action_IdDossier ON rcs.Action (IdDossier);
CREATE INDEX IX_Action_IdDepot ON rcs.Action (IdDepot);
CREATE INDEX IX_Action_IdAnnonceBodacc ON rcs.Action (IdAnnonceBodacc);
CREATE INDEX IX_Action_IdInscriptionRegistre ON rcs.Action (IdInscriptionRegistre);
CREATE INDEX IX_Action_IdPassageCfe ON rcs.Action (IdPassageCfe);
CREATE INDEX IX_Action_IdNonInscrit ON rcs.Action (IdNonInscrit);
CREATE INDEX IX_Action_IdInstance ON rcs.Action (IdInstance);

-- EVENEMENT_RCS
CREATE TABLE rcs.EvenementRegistre (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EvenementRegistre PRIMARY KEY,
    IdAction int NOT NULL CONSTRAINT FK_EvenementRegistre_Action REFERENCES rcs.Action (Id),
    Ordre smallint NOT NULL,
    TypeEvenement nvarchar(5) NOT NULL CONSTRAINT FK_EvenementRegistre_TypeEvenement REFERENCES rcs.TypeEvenementRegistre (Code),
    DateEffet date NULL,
    EstObjetDepot bit NOT NULL CONSTRAINT DF_EvenementRegistre_EstObjetDepot DEFAULT 0,
    Texte nvarchar(max) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_EvenementRegistre_IdV2 ON rcs.EvenementRegistre (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EvenementRegistre_IdAction ON rcs.EvenementRegistre (IdAction);
CREATE INDEX IX_EvenementRegistre_TypeEvenement ON rcs.EvenementRegistre (TypeEvenement);

-- MENTION_OBSERVATION
CREATE TABLE rcs.Mention (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Mention PRIMARY KEY,
    IdDossier int NOT NULL CONSTRAINT FK_Mention_Dossier REFERENCES rcs.Dossier (Id),
    IdAction int NULL CONSTRAINT FK_Mention_Action REFERENCES rcs.Action (Id),
    Ordre smallint NOT NULL,
    DateMention datetime2(3) NULL,
    TypeMention nvarchar(5) NULL CONSTRAINT FK_Mention_TypeMention REFERENCES rcs.TypeMention (Code),
    NumeroMention nvarchar(10) NULL,
    EstDiffusable bit NOT NULL CONSTRAINT DF_Mention_EstDiffusable DEFAULT 0,
    EstDiffusableHistorique bit NOT NULL CONSTRAINT DF_Mention_EstDiffusableHistorique DEFAULT 0,
    EstArticle60AEnvoyer bit NOT NULL CONSTRAINT DF_Mention_EstArticle60AEnvoyer DEFAULT 0,
    Texte nvarchar(max) NULL,
    DateJugement date NULL,
    DureeInterdiction int NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Mention_IdV2 ON rcs.Mention (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Mention_IdDossier ON rcs.Mention (IdDossier);
CREATE INDEX IX_Mention_IdAction ON rcs.Mention (IdAction);
CREATE INDEX IX_Mention_TypeMention ON rcs.Mention (TypeMention);

-- Les cles que le lot 5 avait laissees en attente de ces tables. Une base ou les diligences sont deja importees les recoit SANS relire ses lignes : les actions
-- n'arrivent qu'a l'import suivant, qui les relit alors et rend la cle fiable (MoteurImport.FiabiliserClesAsync). Une base neuve les a fiables tout de suite.
IF EXISTS (SELECT 1 FROM rcs.Diligence)
    ALTER TABLE rcs.Diligence WITH NOCHECK ADD CONSTRAINT FK_Diligence_ActionRcs FOREIGN KEY (IdActionRcs) REFERENCES rcs.Action (Id);
ELSE
    ALTER TABLE rcs.Diligence ADD CONSTRAINT FK_Diligence_ActionRcs FOREIGN KEY (IdActionRcs) REFERENCES rcs.Action (Id);
IF EXISTS (SELECT 1 FROM rcs.DiligenceExclue)
    ALTER TABLE rcs.DiligenceExclue WITH NOCHECK ADD CONSTRAINT FK_DiligenceExclue_Dossier FOREIGN KEY (IdDossier) REFERENCES rcs.Dossier (Id),
        CONSTRAINT FK_DiligenceExclue_Exercice FOREIGN KEY (IdExercice) REFERENCES rcs.Exercice (Id);
ELSE
    ALTER TABLE rcs.DiligenceExclue ADD CONSTRAINT FK_DiligenceExclue_Dossier FOREIGN KEY (IdDossier) REFERENCES rcs.Dossier (Id),
        CONSTRAINT FK_DiligenceExclue_Exercice FOREIGN KEY (IdExercice) REFERENCES rcs.Exercice (Id);
CREATE INDEX IX_DiligenceExclue_IdExercice ON rcs.DiligenceExclue (IdExercice);
