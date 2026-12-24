-- apres: RCS-009_beneficiaires
-- RCS-010 -- LES ETABLISSEMENTS ET CE QUI S'Y EXERCE (lot 27 du plan-ed72ac5b, 24/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.2, explique dans registre.md § 8).
--   RIG v2 : un etablissement POINTE son activite, sa mutation de fonds, sa location-gerance ; 252 854 activites sur 449 248 ne disaient donc pas a quel dossier elles sont. Ici le lien va
--   dans l'autre sens, et chaque ligne dit son dossier.
--     rcs.Etablissement            un lieu d'exercice, d'un inscrit ou d'un non-inscrit
--     rcs.Activite                 une activite : celle de l'inscrit, celle d'un etablissement, ou une branche de celle-ci (BRANCHE_ACTIVITE)
--     rcs.ConditionExercice        une autorisation d'exercer
--     rcs.OrigineFonds             d'ou vient le fonds : un achat, un apport (MUTATION_FONDS), ou une location-gerance (LOI_1956)
--     rcs.Entourage                qui est lie au dossier sans le diriger : precedent proprietaire, loueur, fonde de pouvoir ; son nom est une identite (rcs.EntourageNomme)
--     rcs.NomDomaine               un nom de domaine declare, de la societe ou d'un etablissement
--     rcs.ImmatriculationExterieure  la meme personne, immatriculee a un autre greffe ou a l'etranger (HORS_RESSORT)
--     rcs.PatrimoineAffecte        le patrimoine affecte d'un entrepreneur (EIRL)

-- ---------------------------------------------------------------------------------------------------- Les listes
CREATE TABLE rcs.ModeExploitation (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_ModeExploitation PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_ModeExploitation_EstActif DEFAULT 1,
    CodeInfogreffe nvarchar(15) NULL
);
CREATE TABLE rcs.TypeOrigineFonds (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeOrigineFonds PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeOrigineFonds_EstActif DEFAULT 1,
    CodeInfogreffe nvarchar(15) NULL,
    CodesInpi nvarchar(64) NULL                 -- ce qu'une liasse de l'INPI en dit, separe par « ; » : un code, et pour « 9 » des mots de son libelle
);
CREATE TABLE rcs.RoleEntourage (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_RoleEntourage PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_RoleEntourage_EstActif DEFAULT 1,
    CodeInfogreffe nvarchar(25) NULL
);
CREATE TABLE rcs.CategorieEtablissement (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_CategorieEtablissement PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_CategorieEtablissement_EstActif DEFAULT 1
);
CREATE TABLE rcs.EtatEtablissement (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_EtatEtablissement PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_EtatEtablissement_EstActif DEFAULT 1
);
CREATE TABLE rcs.DestinationEtablissement (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_DestinationEtablissement PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_DestinationEtablissement_EstActif DEFAULT 1,
    CodeInfogreffe nvarchar(15) NULL,
    LibelleInfogreffe nvarchar(50) NULL
);
CREATE TABLE rcs.NatureActivite (
    Code nvarchar(2) NOT NULL CONSTRAINT PK_NatureActivite PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_NatureActivite_EstActif DEFAULT 1
);
CREATE TABLE rcs.LieuExercice (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_LieuExercice PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_LieuExercice_EstActif DEFAULT 1
);

-- ---------------------------------------------------------------------------------------------------- ETABLISSEMENT
CREATE TABLE rcs.Etablissement (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Etablissement PRIMARY KEY,
    IdDossier int NOT NULL CONSTRAINT FK_Etablissement_Dossier REFERENCES rcs.Dossier (Id),
    Ordre int NOT NULL,                         -- le rang a l'edition ; un etablissement supprime est apres 100000
    TypeAdresse nvarchar(10) NOT NULL CONSTRAINT FK_Etablissement_TypeAdresse REFERENCES ref.TypeAdresse (Code),
    IdAdresse int NULL CONSTRAINT FK_Etablissement_Adresse REFERENCES rcs.Adresse (Id),
    IdActionOuverture int NULL CONSTRAINT FK_Etablissement_ActionOuverture REFERENCES rcs.Action (Id), -- le passage au registre qui l'a inscrit, ou modifie
    IdActionFermeture int NULL CONSTRAINT FK_Etablissement_ActionFermeture REFERENCES rcs.Action (Id),
    DateDebut date NULL,
    DateFin datetime2(3) NULL,
    EstSupprime bit NOT NULL CONSTRAINT DF_Etablissement_EstSupprime DEFAULT 0,
    Etat nvarchar(5) NULL CONSTRAINT FK_Etablissement_Etat REFERENCES rcs.EtatEtablissement (Code),
    Categorie nvarchar(5) NULL CONSTRAINT FK_Etablissement_Categorie REFERENCES rcs.CategorieEtablissement (Code),
    Destination nvarchar(5) NULL CONSTRAINT FK_Etablissement_Destination REFERENCES rcs.DestinationEtablissement (Code), -- ce qu'il devient quand il ferme
    AutreDestination nvarchar(65) NULL,
    OrigineFonds nvarchar(5) NULL CONSTRAINT FK_Etablissement_OrigineFonds REFERENCES rcs.TypeOrigineFonds (Code),
    TexteOrigine nvarchar(max) NULL,
    ModeExploitation nvarchar(5) NULL CONSTRAINT FK_Etablissement_ModeExploitation REFERENCES rcs.ModeExploitation (Code),
    TexteExploitation nvarchar(max) NULL,
    StatutLocal nvarchar(1) NULL CONSTRAINT FK_Etablissement_StatutLocal REFERENCES ref.StatutLocal (Code),
    DateFinDerogation date NULL,
    DateDomiciliation date NULL,
    Domiciliataire nvarchar(128) NULL,
    SirenDomiciliataire nvarchar(9) NULL,
    GreffeDomiciliataire nvarchar(4) NULL CONSTRAINT FK_Etablissement_GreffeDomiciliataire REFERENCES ref.Greffe (Code),
    RcsDomiciliataire nvarchar(35) NULL,
    Enseigne nvarchar(512) NULL,
    NomCommercial nvarchar(2048) NULL,
    Nic nvarchar(5) NULL,
    CodeGreffe nvarchar(4) NULL CONSTRAINT FK_Etablissement_CodeGreffe REFERENCES ref.Greffe (Code),
    NumeroGestion nvarchar(10) NULL,
    CodeAdresseBodacc nvarchar(3) NULL,
    NumeroInfogreffe smallint NULL,
    TexteLibre nvarchar(800) NULL,
    EstActiviteIdentique bit NOT NULL CONSTRAINT DF_Etablissement_EstActiviteIdentique DEFAULT 0, -- son activite est celle de l'inscrit
    EstAdresseIdentique bit NOT NULL CONSTRAINT DF_Etablissement_EstAdresseIdentique DEFAULT 0, -- son adresse est celle du siege
    EstCommercial bit NOT NULL CONSTRAINT DF_Etablissement_EstCommercial DEFAULT 1,
    EstPremierEnFrance bit NOT NULL CONSTRAINT DF_Etablissement_EstPremierEnFrance DEFAULT 0,
    EstAmbulant bit NOT NULL CONSTRAINT DF_Etablissement_EstAmbulant DEFAULT 0,
    EstDejaConnu bit NULL,                      -- NULL : la formalite ne le dit pas ; de meme les reponses par oui ou par non ci-dessous
    ResteEnActivite bit NULL,
    CesseActivite bit NULL,
    AvecPea bit NULL,
    SansPea bit NULL,
    AvecSalarie bit NULL,
    SansSalarie bit NULL,
    NombreSalaries int NULL,
    NombreSalariesEntreprise int NULL,
    NombreApprentis int NULL,
    DateEmbauche date NULL,
    DateFinEmploi date NULL,
    EstEnAttentePiece bit NOT NULL CONSTRAINT DF_Etablissement_EstEnAttentePiece DEFAULT 0,
    PieceAttendue nvarchar(128) NULL,
    LieuEtranger nvarchar(256) NULL,
    NumeroEtranger nvarchar(50) NULL,
    FormeJuridiqueEtrangere nvarchar(256) NULL,
    Euid nvarchar(256) NULL,
    CodeRegistreEtranger nvarchar(256) NULL,
    LibelleRegistreEtranger nvarchar(256) NULL,
    LangueRegistreEtranger nvarchar(10) NULL,
    DenominationEtrangere nvarchar(1000) NULL,
    LangueDenominationEtrangere nvarchar(10) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Etablissement_IdV2 ON rcs.Etablissement (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Etablissement_IdDossier ON rcs.Etablissement (IdDossier, Ordre);
CREATE INDEX IX_Etablissement_TypeAdresse ON rcs.Etablissement (TypeAdresse);
CREATE INDEX IX_Etablissement_IdAdresse ON rcs.Etablissement (IdAdresse);
CREATE INDEX IX_Etablissement_IdActionOuverture ON rcs.Etablissement (IdActionOuverture);
CREATE INDEX IX_Etablissement_IdActionFermeture ON rcs.Etablissement (IdActionFermeture);
CREATE INDEX IX_Etablissement_Etat ON rcs.Etablissement (Etat);
CREATE INDEX IX_Etablissement_Categorie ON rcs.Etablissement (Categorie);
CREATE INDEX IX_Etablissement_Destination ON rcs.Etablissement (Destination);
CREATE INDEX IX_Etablissement_OrigineFonds ON rcs.Etablissement (OrigineFonds);
CREATE INDEX IX_Etablissement_ModeExploitation ON rcs.Etablissement (ModeExploitation);
CREATE INDEX IX_Etablissement_StatutLocal ON rcs.Etablissement (StatutLocal);
CREATE INDEX IX_Etablissement_GreffeDomiciliataire ON rcs.Etablissement (GreffeDomiciliataire);
CREATE INDEX IX_Etablissement_CodeGreffe ON rcs.Etablissement (CodeGreffe);

-- ---------------------------------------------------------------------------------------------------- ACTIVITE, BRANCHE_ACTIVITE
CREATE TABLE rcs.Activite (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Activite PRIMARY KEY,
    IdDossier int NOT NULL CONSTRAINT FK_Activite_Dossier REFERENCES rcs.Dossier (Id),
    IdEtablissement int NULL CONSTRAINT FK_Activite_Etablissement REFERENCES rcs.Etablissement (Id), -- NULL : l'activite de l'inscrit, qu'aucun etablissement ne reprend
    Niveau nvarchar(13) NOT NULL CONSTRAINT CK_Activite_Niveau CHECK (Niveau IN (N'Inscrit', N'Etablissement', N'Branche')),
    Ordre int NULL,                             -- le rang d'une branche
    ActiviteDeclaree nvarchar(max) NULL,
    Resume nvarchar(140) NULL,
    NatureActivite nvarchar(2) NULL CONSTRAINT FK_Activite_NatureActivite REFERENCES rcs.NatureActivite (Code),
    AutreNature nvarchar(50) NULL,
    CodeNaf nvarchar(6) NULL CONSTRAINT FK_Activite_CodeNaf REFERENCES ref.CodeNaf (Code),
    CodeApe nvarchar(4) NULL CONSTRAINT FK_Activite_CodeApe REFERENCES ref.CodeApe (Code),
    DateDebut date NULL,
    DateFin date NULL,
    EstAmbulante bit NOT NULL CONSTRAINT DF_Activite_EstAmbulante DEFAULT 0,
    EstForaine bit NOT NULL CONSTRAINT DF_Activite_EstForaine DEFAULT 0,
    EstReglementee bit NOT NULL CONSTRAINT DF_Activite_EstReglementee DEFAULT 0,
    EstPermanente bit NOT NULL CONSTRAINT DF_Activite_EstPermanente DEFAULT 0,
    EstSaisonniere bit NOT NULL CONSTRAINT DF_Activite_EstSaisonniere DEFAULT 0,
    LieuExercice nvarchar(5) NULL CONSTRAINT FK_Activite_LieuExercice REFERENCES rcs.LieuExercice (Code),
    AutreLieuExercice nvarchar(50) NULL,
    Surface int NULL,
    Modification nvarchar(5) NULL CONSTRAINT CK_Activite_Modification CHECK (Modification IN (N'A', N'AD', N'AR', N'AU', N'AV', N'C', N'D', N'L', N'M', N'R', N'U', N'V', N'X')), -- ce que la formalite change a l'activite (ListeDeCodes.Fermees)
    AutreModification nvarchar(20) NULL,
    Importance nvarchar(1) NULL CONSTRAINT CK_Activite_Importance CHECK (Importance IN (N'1', N'2', N'3')), -- une branche : principale, accessoire, inconnu ; de meme tout ce qui suit
    TypeAdresse nvarchar(10) NULL CONSTRAINT FK_Activite_TypeAdresse REFERENCES ref.TypeAdresse (Code),
    Enseigne nvarchar(128) NULL,
    OrigineFonds nvarchar(5) NULL CONSTRAINT FK_Activite_OrigineFonds REFERENCES rcs.TypeOrigineFonds (Code),
    ModeExploitation nvarchar(5) NULL CONSTRAINT FK_Activite_ModeExploitation REFERENCES rcs.ModeExploitation (Code),
    ModifieLe date NULL,
    EstSupprimee bit NOT NULL CONSTRAINT DF_Activite_EstSupprimee DEFAULT 0,
    EstEnAttentePiece bit NOT NULL CONSTRAINT DF_Activite_EstEnAttentePiece DEFAULT 0,
    PieceAttendue nvarchar(128) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_Activite_Etablissement CHECK (Niveau = N'Inscrit' OR IdEtablissement IS NOT NULL)
);
CREATE UNIQUE INDEX UX_Activite_IdV2 ON rcs.Activite (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Activite_IdDossier ON rcs.Activite (IdDossier, Niveau);
CREATE INDEX IX_Activite_IdEtablissement ON rcs.Activite (IdEtablissement, Niveau, Ordre);
CREATE UNIQUE INDEX UX_Activite_Etablissement ON rcs.Activite (IdEtablissement) WHERE IdEtablissement IS NOT NULL AND Niveau <> N'Branche';
CREATE INDEX IX_Activite_NatureActivite ON rcs.Activite (NatureActivite);
CREATE INDEX IX_Activite_CodeNaf ON rcs.Activite (CodeNaf);
CREATE INDEX IX_Activite_CodeApe ON rcs.Activite (CodeApe);
CREATE INDEX IX_Activite_LieuExercice ON rcs.Activite (LieuExercice);
CREATE INDEX IX_Activite_TypeAdresse ON rcs.Activite (TypeAdresse);
CREATE INDEX IX_Activite_OrigineFonds ON rcs.Activite (OrigineFonds);
CREATE INDEX IX_Activite_ModeExploitation ON rcs.Activite (ModeExploitation);

-- ---------------------------------------------------------------------------------------------------- ACTIVITE_CONDITIONS_EXERCICE
CREATE TABLE rcs.ConditionExercice (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ConditionExercice PRIMARY KEY,
    IdEtablissement int NOT NULL CONSTRAINT FK_ConditionExercice_Etablissement REFERENCES rcs.Etablissement (Id),
    IdActivite int NULL CONSTRAINT FK_ConditionExercice_Activite REFERENCES rcs.Activite (Id), -- la branche qui en a besoin ; NULL : tout l'etablissement
    Autorite nvarchar(500) NOT NULL,
    DateDelivrance date NOT NULL,
    DateEcheance date NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ConditionExercice_IdV2 ON rcs.ConditionExercice (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ConditionExercice_IdEtablissement ON rcs.ConditionExercice (IdEtablissement);
CREATE INDEX IX_ConditionExercice_IdActivite ON rcs.ConditionExercice (IdActivite);

-- ---------------------------------------------------------------------------------------------------- ENTOURAGE
CREATE TABLE rcs.Entourage (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Entourage PRIMARY KEY,
    IdDossier int NOT NULL CONSTRAINT FK_Entourage_Dossier REFERENCES rcs.Dossier (Id),
    IdEtablissement int NULL CONSTRAINT FK_Entourage_Etablissement REFERENCES rcs.Etablissement (Id), -- NULL : lie au dossier entier, ou a l'origine du fonds qui le vise
    IdActivite int NULL CONSTRAINT FK_Entourage_Activite REFERENCES rcs.Activite (Id), -- la branche concernee ; NULL : tout l'etablissement
    IdIdentite int NOT NULL CONSTRAINT FK_Entourage_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_Entourage_Adresse REFERENCES rcs.Adresse (Id),
    Role nvarchar(5) NOT NULL CONSTRAINT FK_Entourage_Role REFERENCES rcs.RoleEntourage (Code),
    TypeRole nvarchar(1) NULL CONSTRAINT CK_Entourage_TypeRole CHECK (TypeRole IN (N'A', N'B')), -- 1 241 lignes de fusion ou de scission dans RIG_DEV ; le code de RIG v2 ne dit pas ce que A et B veulent dire
    Ordre int NOT NULL,
    DateRole date NULL,
    SensDateRole nvarchar(5) NULL CONSTRAINT FK_Entourage_SensDateRole REFERENCES ref.SensDateEntourage (Code),
    Texte nvarchar(max) NULL,
    CodeGreffe nvarchar(4) NULL CONSTRAINT FK_Entourage_CodeGreffe REFERENCES ref.Greffe (Code), -- le greffe ou il est lui-meme immatricule
    NumeroGestion nvarchar(11) NULL,
    EstNonInscrit bit NOT NULL CONSTRAINT DF_Entourage_EstNonInscrit DEFAULT 0,
    EstSupprime bit NOT NULL CONSTRAINT DF_Entourage_EstSupprime DEFAULT 0,
    ModificationCfe nvarchar(1) NULL CONSTRAINT CK_Entourage_ModificationCfe CHECK (ModificationCfe IN (N'C', N'F', N'M', N'N', N'P', N'T', N'X', N'Z')),
    DateEffet date NULL,
    LieuEtranger nvarchar(256) NULL,
    NumeroEtranger nvarchar(256) NULL,
    FormeJuridiqueEtrangere nvarchar(256) NULL,
    Euid nvarchar(256) NULL,
    CodeRegistreEtranger nvarchar(256) NULL,
    LibelleRegistreEtranger nvarchar(256) NULL,
    LangueRegistreEtranger nvarchar(10) NULL,
    DenominationEtrangere nvarchar(1000) NULL,
    LangueDenominationEtrangere nvarchar(10) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Entourage_IdV2 ON rcs.Entourage (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Entourage_IdDossier ON rcs.Entourage (IdDossier, Ordre);
CREATE INDEX IX_Entourage_IdEtablissement ON rcs.Entourage (IdEtablissement, Ordre);
CREATE INDEX IX_Entourage_IdActivite ON rcs.Entourage (IdActivite);
CREATE INDEX IX_Entourage_IdIdentite ON rcs.Entourage (IdIdentite);
CREATE INDEX IX_Entourage_IdAdresse ON rcs.Entourage (IdAdresse);
CREATE INDEX IX_Entourage_Role ON rcs.Entourage (Role);
CREATE INDEX IX_Entourage_SensDateRole ON rcs.Entourage (SensDateRole);
CREATE INDEX IX_Entourage_CodeGreffe ON rcs.Entourage (CodeGreffe);

-- ---------------------------------------------------------------------------------------------------- MUTATION_FONDS, LOI_1956
CREATE TABLE rcs.OrigineFonds (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_OrigineFonds PRIMARY KEY,
    IdEtablissement int NOT NULL CONSTRAINT FK_OrigineFonds_Etablissement REFERENCES rcs.Etablissement (Id),
    IdActivite int NULL CONSTRAINT FK_OrigineFonds_Activite REFERENCES rcs.Activite (Id), -- la branche qui en vient ; NULL : tout l'etablissement
    Nature nvarchar(15) NOT NULL CONSTRAINT CK_OrigineFonds_Nature CHECK (Nature IN (N'Mutation', N'LocationGerance')),
    IdEntourage int NULL CONSTRAINT FK_OrigineFonds_Entourage REFERENCES rcs.Entourage (Id), -- le precedent proprietaire, ou le loueur
    DateActe date NULL,
    TexteActe nvarchar(200) NULL,
    JournalAnnonces nvarchar(5) NULL,           -- v2.JOURNAL_ANNONCES, jusqu'a edi.JournalAnnonces (lot 24)
    DateAnnonce date NULL,
    LienAnnonces nvarchar(2) NULL CONSTRAINT CK_OrigineFonds_LienAnnonces CHECK (LienAnnonces IN (N'au', N'et', N'RE')), -- entre les deux annonces : du ... au, et, rectificatif du
    DateSecondeAnnonce date NULL,
    NatureActe nvarchar(5) NULL CONSTRAINT FK_OrigineFonds_NatureActe REFERENCES rcs.NatureActe (Code), -- une mutation ; de meme jusqu'a ABodaccPrealable
    DateJouissance date NULL,
    Montant decimal(19, 4) NULL,                -- -1 : pas une mutation (la regle de RIG v2)
    EstPrixEvalue bit NOT NULL CONSTRAINT DF_OrigineFonds_EstPrixEvalue DEFAULT 0,
    Monnaie nvarchar(3) NULL CONSTRAINT FK_OrigineFonds_Monnaie REFERENCES ref.Monnaie (Code),
    ElectionDomicile nvarchar(512) NULL,
    GreffeCreances nvarchar(4) NULL CONSTRAINT FK_OrigineFonds_GreffeCreances REFERENCES ref.Greffe (Code), -- ou les creances se declarent
    DateEnregistrement date NULL,
    Perception nvarchar(50) NULL,
    Volume nvarchar(50) NULL,
    Reference nvarchar(128) NULL,
    ABodaccPrealable bit NOT NULL CONSTRAINT DF_OrigineFonds_ABodaccPrealable DEFAULT 0,
    DateEffet date NULL,                        -- une location-gerance ; de meme tout ce qui suit
    DateExpiration date NULL,
    EstTaciteReconduction bit NOT NULL CONSTRAINT DF_OrigineFonds_EstTaciteReconduction DEFAULT 0,
    EstDispenseConditions bit NOT NULL CONSTRAINT DF_OrigineFonds_EstDispenseConditions DEFAULT 0,
    TexteDerogation nvarchar(156) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_OrigineFonds_IdV2 ON rcs.OrigineFonds (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_OrigineFonds_IdEtablissement ON rcs.OrigineFonds (IdEtablissement, Nature);
CREATE UNIQUE INDEX UX_OrigineFonds_Etablissement ON rcs.OrigineFonds (IdEtablissement, Nature) WHERE IdActivite IS NULL;
CREATE INDEX IX_OrigineFonds_IdActivite ON rcs.OrigineFonds (IdActivite);
CREATE INDEX IX_OrigineFonds_IdEntourage ON rcs.OrigineFonds (IdEntourage);
CREATE INDEX IX_OrigineFonds_NatureActe ON rcs.OrigineFonds (NatureActe);
CREATE INDEX IX_OrigineFonds_Monnaie ON rcs.OrigineFonds (Monnaie);
CREATE INDEX IX_OrigineFonds_GreffeCreances ON rcs.OrigineFonds (GreffeCreances);

-- ---------------------------------------------------------------------------------------------------- NOMDOMAINE_PM, et les deux colonnes d'ETABLISSEMENT
CREATE TABLE rcs.NomDomaine (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_NomDomaine PRIMARY KEY,
    IdDossier int NOT NULL CONSTRAINT FK_NomDomaine_Dossier REFERENCES rcs.Dossier (Id),
    IdEtablissement int NULL CONSTRAINT FK_NomDomaine_Etablissement REFERENCES rcs.Etablissement (Id), -- NULL : celui de la societe
    IdAction int NULL CONSTRAINT FK_NomDomaine_Action REFERENCES rcs.Action (Id),
    Nom nvarchar(120) NOT NULL,
    Etat nvarchar(8) NULL CONSTRAINT CK_NomDomaine_Etat CHECK (Etat IN (N'Nouveau', N'Remplace', N'Supprime')),
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_NomDomaine_IdV2 ON rcs.NomDomaine (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_NomDomaine_IdDossier ON rcs.NomDomaine (IdDossier);
CREATE INDEX IX_NomDomaine_IdEtablissement ON rcs.NomDomaine (IdEtablissement);
CREATE INDEX IX_NomDomaine_IdAction ON rcs.NomDomaine (IdAction);

-- ---------------------------------------------------------------------------------------------------- HORS_RESSORT
CREATE TABLE rcs.ImmatriculationExterieure (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ImmatriculationExterieure PRIMARY KEY,
    IdDossier int NOT NULL CONSTRAINT FK_ImmatriculationExterieure_Dossier REFERENCES rcs.Dossier (Id),
    Ordre int NOT NULL,
    CodeGreffe nvarchar(4) NULL CONSTRAINT FK_ImmatriculationExterieure_CodeGreffe REFERENCES ref.Greffe (Code),
    NumeroGestion nvarchar(10) NULL,
    TypeRcs nvarchar(3) NULL CONSTRAINT FK_ImmatriculationExterieure_TypeRcs REFERENCES rcs.TypeRcs (Code),
    DateImmatriculation date NULL,
    Etat nvarchar(1) NULL CONSTRAINT CK_ImmatriculationExterieure_Etat CHECK (Etat IN (N'0', N'1', N'2', N'3', N'4')), -- ancien siege supprime, secondaire actif... (ListeDeCodes.Fermees)
    SuiteTransfert nvarchar(1) NULL CONSTRAINT CK_ImmatriculationExterieure_SuiteTransfert CHECK (SuiteTransfert IN (N'0', N'1', N'2', N'3', N'4')), -- ce que l'etablissement devient apres un transfert
    EstAncienSiege bit NOT NULL CONSTRAINT DF_ImmatriculationExterieure_EstAncienSiege DEFAULT 0,
    EstSupprimee bit NOT NULL CONSTRAINT DF_ImmatriculationExterieure_EstSupprimee DEFAULT 0,
    DateFin date NULL,
    Texte nvarchar(max) NULL,
    NumeroInfogreffe smallint NULL,
    EstEtrangere bit NOT NULL CONSTRAINT DF_ImmatriculationExterieure_EstEtrangere DEFAULT 0,
    Pays nvarchar(3) NULL CONSTRAINT FK_ImmatriculationExterieure_Pays REFERENCES ref.Pays (Code),
    IdAdresse int NULL CONSTRAINT FK_ImmatriculationExterieure_Adresse REFERENCES rcs.Adresse (Id),
    NomRegistre nvarchar(70) NULL,
    LieuRegistre nvarchar(max) NULL,
    NumeroEtranger nvarchar(50) NULL,
    LoiEtrangere nvarchar(128) NULL,
    Activite nvarchar(255) NULL,
    Euid nvarchar(256) NULL,
    CodeRegistreEtranger nvarchar(256) NULL,
    LibelleRegistreEtranger nvarchar(256) NULL,
    LangueRegistreEtranger nvarchar(10) NULL,
    DenominationEtrangere nvarchar(1000) NULL,
    LangueDenominationEtrangere nvarchar(10) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ImmatriculationExterieure_IdV2 ON rcs.ImmatriculationExterieure (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ImmatriculationExterieure_IdDossier ON rcs.ImmatriculationExterieure (IdDossier, Ordre);
CREATE INDEX IX_ImmatriculationExterieure_CodeGreffe ON rcs.ImmatriculationExterieure (CodeGreffe);
CREATE INDEX IX_ImmatriculationExterieure_TypeRcs ON rcs.ImmatriculationExterieure (TypeRcs);
CREATE INDEX IX_ImmatriculationExterieure_Pays ON rcs.ImmatriculationExterieure (Pays);
CREATE INDEX IX_ImmatriculationExterieure_IdAdresse ON rcs.ImmatriculationExterieure (IdAdresse);

-- ---------------------------------------------------------------------------------------------------- AFFECTATION_PATRIMOINE
CREATE TABLE rcs.PatrimoineAffecte (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PatrimoineAffecte PRIMARY KEY,
    IdDossier int NOT NULL CONSTRAINT FK_PatrimoineAffecte_Dossier REFERENCES rcs.Dossier (Id),
    Ordre int NOT NULL,
    Denomination nvarchar(max) NULL,
    Objet nvarchar(max) NULL,
    IdAdresse int NULL CONSTRAINT FK_PatrimoineAffecte_Adresse REFERENCES rcs.Adresse (Id),
    ClotureExercice nvarchar(4) NULL,           -- jour et mois : 3112
    Registre nvarchar(20) NOT NULL,             -- RCS, RM, RSEIRL
    LieuRegistre nvarchar(50) NULL,
    DateDepotInitial date NULL,
    NumeroDepotInitial nvarchar(12) NULL,
    EstOpposable bit NOT NULL CONSTRAINT DF_PatrimoineAffecte_EstOpposable DEFAULT 0,
    DateRenoncement date NULL,
    TypeRenoncement nvarchar(10) NULL,
    EstSupprime bit NOT NULL CONSTRAINT DF_PatrimoineAffecte_EstSupprime DEFAULT 0,
    DateSuppression date NULL,
    ImpositionBenefices nvarchar(5) NULL CONSTRAINT CK_PatrimoineAffecte_ImpositionBenefices CHECK (ImpositionBenefices IN (N'BNC', N'DCON', N'MIC', N'RF', N'RNBIC', N'RNIS', N'RSBIC', N'RSIS')),
    RegimeTva nvarchar(5) NULL CONSTRAINT CK_PatrimoineAffecte_RegimeTva CHECK (RegimeTva IN (N'FRAN', N'MR', N'RN', N'RS')),
    OptionTva nvarchar(5) NULL CONSTRAINT CK_PatrimoineAffecte_OptionTva CHECK (OptionTva IN (N'AOIO', N'AOIO2', N'DANN', N'DTRI', N'DTTV', N'DTTV2')),
    AvecVersementLiberatoire bit NOT NULL CONSTRAINT DF_PatrimoineAffecte_AvecVersementLiberatoire DEFAULT 0,
    AvecImpotSocietes bit NOT NULL CONSTRAINT DF_PatrimoineAffecte_AvecImpotSocietes DEFAULT 0,
    AvecCreancesDettes bit NOT NULL CONSTRAINT DF_PatrimoineAffecte_AvecCreancesDettes DEFAULT 0,
    NumeroInfogreffe smallint NULL,
    IdActionDebut int NULL CONSTRAINT FK_PatrimoineAffecte_ActionDebut REFERENCES rcs.Action (Id),
    IdActionFin int NULL CONSTRAINT FK_PatrimoineAffecte_ActionFin REFERENCES rcs.Action (Id),
    IdIdentiteHeritier int NULL CONSTRAINT FK_PatrimoineAffecte_IdentiteHeritier REFERENCES rcs.Identite (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_PatrimoineAffecte_IdV2 ON rcs.PatrimoineAffecte (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_PatrimoineAffecte_IdDossier ON rcs.PatrimoineAffecte (IdDossier, Ordre);
CREATE INDEX IX_PatrimoineAffecte_IdAdresse ON rcs.PatrimoineAffecte (IdAdresse);
CREATE INDEX IX_PatrimoineAffecte_IdActionDebut ON rcs.PatrimoineAffecte (IdActionDebut);
CREATE INDEX IX_PatrimoineAffecte_IdActionFin ON rcs.PatrimoineAffecte (IdActionFin);
CREATE INDEX IX_PatrimoineAffecte_IdIdentiteHeritier ON rcs.PatrimoineAffecte (IdIdentiteHeritier);
GO

-- ---------------------------------------------------------------------------------------------------- La vue
CREATE VIEW rcs.EntourageNomme AS
SELECT e.Id, e.IdDossier, e.IdEtablissement, e.IdActivite, e.IdIdentite, i.IdPersonne, i.Civilite, i.Patronyme, i.Prenoms, i.NomUsage, i.Denomination, i.Sigle, i.FormeJuridique,
       i.DateNaissance, i.NaissanceNonControlee, i.LieuNaissance, i.DepartementNaissance, i.ArrondissementNaissance, i.PaysNaissance, i.Nationalite, i.SirenDeclare AS Siren,
       e.IdAdresse, e.Role, e.TypeRole, e.Ordre, e.DateRole, e.SensDateRole, e.Texte, e.CodeGreffe, e.NumeroGestion, e.EstNonInscrit, e.EstSupprime, e.ModificationCfe, e.DateEffet,
       e.LieuEtranger, e.NumeroEtranger, e.FormeJuridiqueEtrangere, e.Euid, e.CodeRegistreEtranger, e.LibelleRegistreEtranger, e.LangueRegistreEtranger, e.DenominationEtrangere,
       e.LangueDenominationEtrangere
FROM rcs.Entourage AS e JOIN rcs.Identite AS i ON i.Id = e.IdIdentite;
