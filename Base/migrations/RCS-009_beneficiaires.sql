-- apres: RCS-008_dirigeants
-- RCS-009 -- LES BENEFICIAIRES EFFECTIFS ET LEURS DIVERGENCES (lot 26 du plan-ed72ac5b, 23/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.1, explique dans personnes.md).
--   RIG v2 rangeait un beneficiaire dans deux tables (BENEFICIAIRE_EFFECTIF : qui ; BEN_EFFEC_MODAL_CTRL : ce qu'il detient), une ligne pour une : 74 535 pour 74 535. Une seule ici.
--     rcs.BeneficiaireEffectif         un beneficiaire declare pour un dossier, et ce qu'il detient ; son nom est une identite, celle de la personne du dirigeant quand RIG v2 les lie
--     rcs.BeneficiaireEffectifVersion  un etat que la ligne a eu avant d'etre modifiee
--     rcs.Divergence, DivergenceDetail un signalement (quelqu'un conteste ce que le greffe a inscrit), et chaque point conteste
--     rcs.DivergenceRapport            ce que le controle automatique a dit d'un point : il en dit parfois plusieurs choses, d'ou une table (ecart avec le modele cible)
--     rcs.DeclarationRbe               une reponse recue du registre des beneficiaires, telle quelle : l'agent la valide a la reprise d'une societe

-- ---------------------------------------------------------------------------------------------------- Les listes
CREATE TABLE rcs.TypeDivergence (
    Code nvarchar(20) NOT NULL CONSTRAINT PK_TypeDivergence PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeDivergence_EstActif DEFAULT 1,
    CodeInfogreffe int NULL
);
CREATE TABLE rcs.MotifDivergence (
    Code nvarchar(9) NOT NULL CONSTRAINT PK_MotifDivergence PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_MotifDivergence_EstActif DEFAULT 1,
    CodeInfogreffe nvarchar(2) NULL,
    EstAccepte bit NOT NULL CONSTRAINT DF_MotifDivergence_EstAccepte DEFAULT 0     -- le greffe retient le signalement, ou le refuse
);

-- ---------------------------------------------------------------------------------------------------- BENEFICIAIRE_EFFECTIF, BEN_EFFEC_MODAL_CTRL
CREATE TABLE rcs.BeneficiaireEffectif (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_BeneficiaireEffectif PRIMARY KEY,
    IdDossier int NOT NULL CONSTRAINT FK_BeneficiaireEffectif_Dossier REFERENCES rcs.Dossier (Id),
    IdIdentite int NOT NULL CONSTRAINT FK_BeneficiaireEffectif_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_BeneficiaireEffectif_Adresse REFERENCES rcs.Adresse (Id),
    IdDirigeant int NULL CONSTRAINT FK_BeneficiaireEffectif_Dirigeant REFERENCES rcs.Dirigeant (Id),
    DateEffet date NULL,
    DateDepart date NULL,
    EstSupprime bit NOT NULL CONSTRAINT DF_BeneficiaireEffectif_EstSupprime DEFAULT 0,
    TypeModification nvarchar(1) NULL CONSTRAINT CK_BeneficiaireEffectif_TypeModification CHECK (TypeModification IN (N'N', N'M', N'P', N'X')),   -- nouveau, modifie, parti, inconnu
    CreeLe datetime2(0) NULL,
    ModifieLe datetime2(0) NULL,
    PartCapital decimal(9, 4) NULL,             -- part totale du capital, en pour cent ; puis chaque part : directe, en indivision, par une societe ; pleine propriete, nue-propriete, usufruit
    PartVotes decimal(9, 4) NULL,
    CapitalDirectPlein decimal(9, 4) NULL,
    CapitalDirectNu decimal(9, 4) NULL,
    CapitalIndivision decimal(9, 4) NULL,
    CapitalIndivisionPlein decimal(9, 4) NULL,
    CapitalIndivisionNu decimal(9, 4) NULL,
    CapitalSociete decimal(9, 4) NULL,
    CapitalSocietePlein decimal(9, 4) NULL,
    CapitalSocieteNu decimal(9, 4) NULL,
    VotesDirectPlein decimal(9, 4) NULL,
    VotesDirectNu decimal(9, 4) NULL,
    VotesDirectUsufruit decimal(9, 4) NULL,
    VotesIndivision decimal(9, 4) NULL,
    VotesIndivisionPlein decimal(9, 4) NULL,
    VotesIndivisionNu decimal(9, 4) NULL,
    VotesIndivisionUsufruit decimal(9, 4) NULL,
    VotesSociete decimal(9, 4) NULL,
    VotesSocietePlein decimal(9, 4) NULL,
    VotesSocieteNu decimal(9, 4) NULL,
    VotesSocieteUsufruit decimal(9, 4) NULL,
    CapitalDirect decimal(9, 4) NULL,           -- les totaux que RIG v2 n'ecrit pas a Grenoble, et la declaration d'un placement collectif : la fiche les montre
    VotesDirect decimal(9, 4) NULL,
    VotesIndirect decimal(9, 4) NULL,
    PartPlacement decimal(9, 4) NULL,
    PartPlacementDirecte decimal(9, 4) NULL,
    PartPlacementIndirecte decimal(9, 4) NULL,
    EstTitulaire bit NULL,                      -- NULL : la declaration ne le dit pas
    AVocation bit NULL,
    PeutNommer bit NULL,                        -- pouvoir de nommer ou de revoquer
    ParAutreMoyen bit NULL,
    EstRepresentantLegal bit NULL,
    DecideEnAssemblee bit NULL,                 -- determine en fait les decisions des assemblees generales
    EstGestionDeleguee bit NULL,                -- un placement collectif : sa gestion deleguee a une societe, nommee ci-dessous
    DenominationGestion nvarchar(200) NULL,
    SirenGestion nvarchar(9) NULL,
    CodeGreffe nvarchar(4) NULL,
    IdAdresseGestion int NULL CONSTRAINT FK_BeneficiaireEffectif_AdresseGestion REFERENCES rcs.Adresse (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_BeneficiaireEffectif_IdV2 ON rcs.BeneficiaireEffectif (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_BeneficiaireEffectif_IdDossier ON rcs.BeneficiaireEffectif (IdDossier);
CREATE INDEX IX_BeneficiaireEffectif_IdIdentite ON rcs.BeneficiaireEffectif (IdIdentite);
CREATE INDEX IX_BeneficiaireEffectif_IdAdresse ON rcs.BeneficiaireEffectif (IdAdresse);
CREATE INDEX IX_BeneficiaireEffectif_IdDirigeant ON rcs.BeneficiaireEffectif (IdDirigeant);
CREATE INDEX IX_BeneficiaireEffectif_IdAdresseGestion ON rcs.BeneficiaireEffectif (IdAdresseGestion);

-- ---------------------------------------------------------------------------------------------------- BENEFICIAIRE_EFFECTIF_HISTO, BEN_EFFEC_MODAL_CTRL_HISTO
CREATE TABLE rcs.BeneficiaireEffectifVersion (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_BeneficiaireEffectifVersion PRIMARY KEY,
    IdBeneficiaireEffectif int NOT NULL CONSTRAINT FK_BeneficiaireEffectifVersion_BeneficiaireEffectif REFERENCES rcs.BeneficiaireEffectif (Id),
    IdIdentite int NOT NULL CONSTRAINT FK_BeneficiaireEffectifVersion_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_BeneficiaireEffectifVersion_Adresse REFERENCES rcs.Adresse (Id),
    IdDirigeant int NULL CONSTRAINT FK_BeneficiaireEffectifVersion_Dirigeant REFERENCES rcs.Dirigeant (Id),
    DateEffet date NULL,
    DateDepart date NULL,
    TypeModification nvarchar(1) NULL CONSTRAINT CK_BeneficiaireEffectifVersion_TypeModification CHECK (TypeModification IN (N'N', N'M', N'P', N'X')),
    CreeLe datetime2(0) NULL,
    ModifieLe datetime2(0) NULL,
    PartCapital decimal(9, 4) NULL,             -- part totale du capital, en pour cent ; puis chaque part : directe, en indivision, par une societe ; pleine propriete, nue-propriete, usufruit
    PartVotes decimal(9, 4) NULL,
    CapitalDirectPlein decimal(9, 4) NULL,
    CapitalDirectNu decimal(9, 4) NULL,
    CapitalIndivision decimal(9, 4) NULL,
    CapitalIndivisionPlein decimal(9, 4) NULL,
    CapitalIndivisionNu decimal(9, 4) NULL,
    CapitalSociete decimal(9, 4) NULL,
    CapitalSocietePlein decimal(9, 4) NULL,
    CapitalSocieteNu decimal(9, 4) NULL,
    VotesDirectPlein decimal(9, 4) NULL,
    VotesDirectNu decimal(9, 4) NULL,
    VotesDirectUsufruit decimal(9, 4) NULL,
    VotesIndivision decimal(9, 4) NULL,
    VotesIndivisionPlein decimal(9, 4) NULL,
    VotesIndivisionNu decimal(9, 4) NULL,
    VotesIndivisionUsufruit decimal(9, 4) NULL,
    VotesSociete decimal(9, 4) NULL,
    VotesSocietePlein decimal(9, 4) NULL,
    VotesSocieteNu decimal(9, 4) NULL,
    VotesSocieteUsufruit decimal(9, 4) NULL,
    CapitalDirect decimal(9, 4) NULL,           -- les totaux que RIG v2 n'ecrit pas a Grenoble, et la declaration d'un placement collectif : la fiche les montre
    VotesDirect decimal(9, 4) NULL,
    VotesIndirect decimal(9, 4) NULL,
    PartPlacement decimal(9, 4) NULL,
    PartPlacementDirecte decimal(9, 4) NULL,
    PartPlacementIndirecte decimal(9, 4) NULL,
    EstTitulaire bit NULL,                      -- NULL : la declaration ne le dit pas
    AVocation bit NULL,
    PeutNommer bit NULL,                        -- pouvoir de nommer ou de revoquer
    ParAutreMoyen bit NULL,
    EstRepresentantLegal bit NULL,
    DecideEnAssemblee bit NULL,                 -- determine en fait les decisions des assemblees generales
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_BeneficiaireEffectifVersion_IdV2 ON rcs.BeneficiaireEffectifVersion (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_BeneficiaireEffectifVersion_IdBeneficiaireEffectif ON rcs.BeneficiaireEffectifVersion (IdBeneficiaireEffectif);
CREATE INDEX IX_BeneficiaireEffectifVersion_IdIdentite ON rcs.BeneficiaireEffectifVersion (IdIdentite);
CREATE INDEX IX_BeneficiaireEffectifVersion_IdAdresse ON rcs.BeneficiaireEffectifVersion (IdAdresse);
CREATE INDEX IX_BeneficiaireEffectifVersion_IdDirigeant ON rcs.BeneficiaireEffectifVersion (IdDirigeant);

-- ---------------------------------------------------------------------------------------------------- DIVERGENCE, DIVERGENCE_DETAIL, DIVERGENCE_LIGNE_RAPPORT
CREATE TABLE rcs.Divergence (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Divergence PRIMARY KEY,
    IdDossier int NOT NULL CONSTRAINT FK_Divergence_Dossier REFERENCES rcs.Dossier (Id),
    IdAction int NULL CONSTRAINT FK_Divergence_Action REFERENCES rcs.Action (Id),
    IdDemande int NULL,                         -- v2.DEMANDE, jusqu'a rcs.Demande
    Demandeur nvarchar(50) NULL,
    SirenDemandeur nvarchar(9) NULL,
    CourrielDemandeur nvarchar(254) NULL,
    Description nvarchar(max) NULL,
    Statut smallint NOT NULL CONSTRAINT CK_Divergence_Statut CHECK (Statut IN (-1, 0, 1, 2)),     -- receptionnee, en attente de la societe, traitee, terminee par le greffe
    EstErreurMaterielle bit NOT NULL CONSTRAINT DF_Divergence_EstErreurMaterielle DEFAULT 0,
    EstSansCourrier bit NOT NULL CONSTRAINT DF_Divergence_EstSansCourrier DEFAULT 0,
    Origine nvarchar(20) NULL,
    Emetteur nvarchar(20) NULL,
    MotifDivergence nvarchar(9) NULL CONSTRAINT FK_Divergence_MotifDivergence REFERENCES rcs.MotifDivergence (Code),
    CommentaireMotif nvarchar(max) NULL,
    EtatTraitement nvarchar(10) NULL,
    DateTraitement datetime2(0) NULL,
    EtatAvancement nvarchar(10) NULL,
    CreeLe datetime2(0) NULL,
    ModifieLe datetime2(0) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Divergence_IdV2 ON rcs.Divergence (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Divergence_IdDossier ON rcs.Divergence (IdDossier);
CREATE INDEX IX_Divergence_IdAction ON rcs.Divergence (IdAction);
CREATE INDEX IX_Divergence_MotifDivergence ON rcs.Divergence (MotifDivergence);

CREATE TABLE rcs.DivergenceDetail (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DivergenceDetail PRIMARY KEY,
    IdDivergence int NOT NULL CONSTRAINT FK_DivergenceDetail_Divergence REFERENCES rcs.Divergence (Id),
    TypeDivergence nvarchar(20) NOT NULL CONSTRAINT FK_DivergenceDetail_TypeDivergence REFERENCES rcs.TypeDivergence (Code),
    IdBeneficiaireEffectif int NULL CONSTRAINT FK_DivergenceDetail_BeneficiaireEffectif REFERENCES rcs.BeneficiaireEffectif (Id),
    NomSignale nvarchar(200) NULL,              -- le beneficiaire tel que le signalement le nomme
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DivergenceDetail_IdV2 ON rcs.DivergenceDetail (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DivergenceDetail_IdDivergence ON rcs.DivergenceDetail (IdDivergence);
CREATE INDEX IX_DivergenceDetail_TypeDivergence ON rcs.DivergenceDetail (TypeDivergence);
CREATE INDEX IX_DivergenceDetail_IdBeneficiaireEffectif ON rcs.DivergenceDetail (IdBeneficiaireEffectif);

CREATE TABLE rcs.DivergenceRapport (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DivergenceRapport PRIMARY KEY,
    IdDivergenceDetail int NOT NULL CONSTRAINT FK_DivergenceRapport_DivergenceDetail REFERENCES rcs.DivergenceDetail (Id),
    TypeRapport nvarchar(20) NULL,
    CodeRapport int NULL,
    Description nvarchar(max) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DivergenceRapport_IdV2 ON rcs.DivergenceRapport (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DivergenceRapport_IdDivergenceDetail ON rcs.DivergenceRapport (IdDivergenceDetail);

-- ---------------------------------------------------------------------------------------------------- RBE_DATA
-- Un message recu, garde tel que l'emetteur l'a ecrit (ses libelles, pas nos codes) : rien n'y vise nos listes.
CREATE TABLE rcs.DeclarationRbe (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DeclarationRbe PRIMARY KEY,
    IdDossier int NULL CONSTRAINT FK_DeclarationRbe_Dossier REFERENCES rcs.Dossier (Id),
    IdDemande int NULL,                         -- v2.DEMANDE, jusqu'a rcs.Demande
    NumeroDemande nvarchar(11) NULL,
    TypeDeclaration nvarchar(3) NULL,
    CodeRetour nvarchar(3) NULL,
    DateActe date NULL,
    DateDepot date NULL,
    Siren nvarchar(9) NULL,
    Denomination nvarchar(255) NULL,
    CodeGreffe nvarchar(4) NULL,
    CodeFormeJuridique nvarchar(10) NULL,
    FormeJuridique nvarchar(128) NULL,
    AdresseSiege nvarchar(128) NULL,
    CodePostalSiege nvarchar(10) NULL,
    CommuneSiege nvarchar(60) NULL,
    PaysSiege nvarchar(30) NULL,
    CommuneInseeSiege nvarchar(5) NULL,
    NombreBeneficiaires int NULL,
    Civilite nvarchar(5) NULL,
    Patronyme nvarchar(100) NULL,
    NomUsage nvarchar(100) NULL,
    Prenoms nvarchar(100) NULL,
    PremierPrenom nvarchar(50) NULL,
    AutresPrenoms nvarchar(100) NULL,
    DateNaissance date NULL,
    CommuneNaissance nvarchar(60) NULL,
    CommuneInseeNaissance nvarchar(5) NULL,
    DepartementNaissance nvarchar(3) NULL,
    PaysNaissance nvarchar(30) NULL,
    CodePaysNaissance nvarchar(3) NULL,
    Nationalite nvarchar(30) NULL,
    Adresse nvarchar(128) NULL,
    CodePostal nvarchar(10) NULL,
    Commune nvarchar(60) NULL,
    CommuneInsee nvarchar(5) NULL,
    Pays nvarchar(30) NULL,
    DateEffet date NULL,
    DetentionCapital nvarchar(20) NULL,
    PartCapital decimal(9, 4) NULL,
    DetentionVotes nvarchar(20) NULL,
    PartVotes decimal(9, 4) NULL,
    AutreMoyenControle nvarchar(3) NULL,
    EstRepresentantLegal nvarchar(3) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DeclarationRbe_IdV2 ON rcs.DeclarationRbe (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DeclarationRbe_IdDossier ON rcs.DeclarationRbe (IdDossier);
CREATE INDEX IX_DeclarationRbe_IdDemande ON rcs.DeclarationRbe (IdDemande);
GO

-- ---------------------------------------------------------------------------------------------------- La vue
CREATE VIEW rcs.BeneficiaireNomme AS
SELECT b.Id, b.IdDossier, b.IdIdentite, i.IdPersonne, b.IdDirigeant,
       i.Civilite, i.Patronyme, i.Prenoms, i.NomUsage, i.DateNaissance, i.NaissanceNonControlee, i.LieuNaissance, i.DepartementNaissance, i.PaysNaissance, i.Nationalite,
       b.IdAdresse, b.DateEffet, b.DateDepart, b.EstSupprime, b.TypeModification, b.CreeLe, b.ModifieLe, b.CodeGreffe,
       b.PartCapital, b.PartVotes, b.CapitalDirectPlein, b.CapitalDirectNu, b.CapitalIndivision, b.CapitalIndivisionPlein, b.CapitalIndivisionNu, b.CapitalSociete,
       b.CapitalSocietePlein, b.CapitalSocieteNu, b.VotesDirectPlein, b.VotesDirectNu, b.VotesDirectUsufruit, b.VotesIndivision, b.VotesIndivisionPlein, b.VotesIndivisionNu,
       b.VotesIndivisionUsufruit, b.VotesSociete, b.VotesSocietePlein, b.VotesSocieteNu, b.VotesSocieteUsufruit, b.EstTitulaire, b.AVocation, b.PeutNommer, b.ParAutreMoyen,
       b.EstRepresentantLegal, b.DecideEnAssemblee, b.CapitalDirect, b.VotesDirect, b.VotesIndirect, b.PartPlacement, b.PartPlacementDirecte, b.PartPlacementIndirecte,
       b.EstGestionDeleguee, b.DenominationGestion, b.SirenGestion, b.IdAdresseGestion
FROM rcs.BeneficiaireEffectif AS b JOIN rcs.Identite AS i ON i.Id = b.IdIdentite;
