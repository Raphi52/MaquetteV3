-- EDI-029 : LES INSCRIPTIONS ET LES SURVEILLANCES RECUES DES CREANCIERS, CE QUE LE GREFFE A TRANSMIS DES INSTANCES (lot 8 du plan-ed72ac5b, 01/01/2027 ;
-- docs/reconstruction/modele-v3/echanges.md § 6, modele-cible.md § 4.16).
-- apres: EDI-900, EDI-028, EDI-115_equivalence-code, RCS-014, RCS-017, PCOL-012
--
--     edi.CreancierEmetteur       qui envoie des lots d'inscriptions
--     edi.LotInscription          un lot d'inscriptions recu ; edi.InscriptionRecue ses lignes ; edi.DebiteurRecu leurs debiteurs
--     edi.TarifInscription        l'article a facturer, selon le type de surete
--     edi.LotSurveillance         un lot de surveillances recu ; edi.DebiteurSurveille ses lignes
--     edi.SocieteSurveillee       le numero sous lequel les partenaires connaissent une entreprise a une adresse
--     edi.EvenementTransmis       un evenement d'instance deja transmis, et son numero chez le partenaire
--     edi.MotifRejetInscription, edi.MotifRejetSurveillance : deux listes
--
-- Ce que le creancier a envoye reste ecrit sur la ligne (colonnes « Recu ») a cote de ce que le greffe en a retenu : sa reponse porte les deux. Dans RIG v2, c'etait une seconde table (EDI_IM_ORIGINE), une ligne
-- pour une ligne.

CREATE TABLE edi.MotifRejetInscription (
    Code nvarchar(3) NOT NULL CONSTRAINT PK_MotifRejetInscription PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    EstActif bit NOT NULL CONSTRAINT DF_MotifRejetInscription_EstActif DEFAULT 1,
    EstListe bit NOT NULL CONSTRAINT DF_MotifRejetInscription_EstListe DEFAULT 1
);

CREATE TABLE edi.MotifRejetSurveillance (
    Code nvarchar(2) NOT NULL CONSTRAINT PK_MotifRejetSurveillance PRIMARY KEY,
    Libelle nvarchar(255) NULL,
    EstActif bit NOT NULL CONSTRAINT DF_MotifRejetSurveillance_EstActif DEFAULT 1,
    EstListe bit NOT NULL CONSTRAINT DF_MotifRejetSurveillance_EstListe DEFAULT 1
);

CREATE TABLE edi.CreancierEmetteur (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_CreancierEmetteur PRIMARY KEY,
    NumeroEdi nvarchar(4) NULL,                 -- son numero chez le transmetteur ; un creancier qui change d'adresse y prend une ligne de plus
    IdAdresse int NOT NULL CONSTRAINT FK_CreancierEmetteur_Adresse REFERENCES rcs.Adresse (Id),
    Civilite nvarchar(7) NOT NULL CONSTRAINT FK_CreancierEmetteur_Civilite REFERENCES ref.Civilite (Code),
    Nom nvarchar(128) NOT NULL,
    NomAbrege nvarchar(16) NULL,
    Groupe nvarchar(100) NOT NULL,              -- le groupe auquel il appartient
    ComplementAdresse nvarchar(255) NULL,
    ModifieLe datetime2(3) NOT NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_CreancierEmetteur_IdV2 ON edi.CreancierEmetteur (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_CreancierEmetteur_IdAdresse ON edi.CreancierEmetteur (IdAdresse);
CREATE INDEX IX_CreancierEmetteur_Civilite ON edi.CreancierEmetteur (Civilite);
CREATE INDEX IX_CreancierEmetteur_NumeroEdi ON edi.CreancierEmetteur (NumeroEdi, ModifieLe);

CREATE TABLE edi.LotInscription (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_LotInscription PRIMARY KEY,
    IdCreancierEmetteur int NOT NULL CONSTRAINT FK_LotInscription_CreancierEmetteur REFERENCES edi.CreancierEmetteur (Id),
    NumeroEdi nvarchar(15) NULL,
    Etat nvarchar(1) NULL CONSTRAINT CK_LotInscription_Etat CHECK (Etat IN (N'A', N'T', N'V', N'F', N'E')),     -- a traiter, traite, valide, facture, emis
    RecuLe datetime2(3) NULL,
    IdDemande int NULL CONSTRAINT FK_LotInscription_Demande REFERENCES rcs.Demande (Id),
    IdCompte int NULL CONSTRAINT FK_LotInscription_Compte REFERENCES soc.Compte (Id),
    NumeroFacture nvarchar(20) NULL,
    IdFluxArrivee int NULL,                     -- le flux recu (base commune)
    IdFichierReponse int NULL,                  -- la reponse partie au creancier (base commune)
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_LotInscription_IdV2 ON edi.LotInscription (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_LotInscription_NumeroEdi ON edi.LotInscription (NumeroEdi);
CREATE INDEX IX_LotInscription_IdCreancierEmetteur ON edi.LotInscription (IdCreancierEmetteur);
CREATE INDEX IX_LotInscription_IdDemande ON edi.LotInscription (IdDemande) WHERE IdDemande IS NOT NULL;
CREATE INDEX IX_LotInscription_IdCompte ON edi.LotInscription (IdCompte) WHERE IdCompte IS NOT NULL;
CREATE INDEX IX_LotInscription_Etat ON edi.LotInscription (Etat, RecuLe);

CREATE TABLE edi.InscriptionRecue (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_InscriptionRecue PRIMARY KEY,
    IdLotInscription int NOT NULL CONSTRAINT FK_InscriptionRecue_LotInscription REFERENCES edi.LotInscription (Id) ON DELETE CASCADE,
    IdSurete int NULL CONSTRAINT FK_InscriptionRecue_Surete REFERENCES rcs.Surete (Id),               -- l'inscription prise
    IdDemande int NULL CONSTRAINT FK_InscriptionRecue_Demande REFERENCES rcs.Demande (Id),
    NumeroEdi nvarchar(15) NULL,
    NumeroInscription nvarchar(11) NULL,        -- le numero que le greffe lui a donne
    TypeSurete nvarchar(5) NULL CONSTRAINT FK_InscriptionRecue_TypeSurete REFERENCES rcs.TypeSurete (Code),
    Etat nvarchar(1) NOT NULL CONSTRAINT CK_InscriptionRecue_Etat CHECK (Etat IN (N'A', N'V', N'N', N'R')),     -- en attente, acceptee, rejetee, reservee
    MotifRejet nvarchar(3) NULL CONSTRAINT FK_InscriptionRecue_MotifRejet REFERENCES edi.MotifRejetInscription (Code),
    DateInscription date NULL,
    DateExpiration date NULL,
    DescriptionBien nvarchar(1396) NULL,
    MontantTotal decimal(19, 4) NULL,
    Monnaie nvarchar(3) NULL CONSTRAINT DF_InscriptionRecue_Monnaie DEFAULT N'EUR',
    ReferenceContrat nvarchar(32) NULL,
    DateCommentaire date NULL,
    TexteCommentaire nvarchar(500) NULL,
    EstCommentairePubliable bit NULL,
    -- Ce que le creancier a envoye, rendu tel quel dans la reponse du greffe.
    IdAdresseRecue int NULL CONSTRAINT FK_InscriptionRecue_AdresseRecue REFERENCES rcs.Adresse (Id),
    CiviliteRecue nvarchar(7) NULL,
    DesignationRecue nvarchar(128) NULL,
    PatronymeRecu nvarchar(70) NULL,
    PrenomsRecus nvarchar(62) NULL,
    DenominationRecue nvarchar(500) NULL,
    SirenRecu nvarchar(10) NULL,
    DateExpirationRecue date NULL,
    DescriptionRecue nvarchar(1396) NULL,
    MontantRecu decimal(19, 4) NULL,
    MonnaieRecue nvarchar(3) NULL CONSTRAINT DF_InscriptionRecue_MonnaieRecue DEFAULT N'EUR',
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_InscriptionRecue_IdV2 ON edi.InscriptionRecue (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_InscriptionRecue_IdLotInscription ON edi.InscriptionRecue (IdLotInscription);
CREATE INDEX IX_InscriptionRecue_IdSurete ON edi.InscriptionRecue (IdSurete) WHERE IdSurete IS NOT NULL;
CREATE INDEX IX_InscriptionRecue_IdDemande ON edi.InscriptionRecue (IdDemande) WHERE IdDemande IS NOT NULL;
CREATE INDEX IX_InscriptionRecue_TypeSurete ON edi.InscriptionRecue (TypeSurete) WHERE TypeSurete IS NOT NULL;
CREATE INDEX IX_InscriptionRecue_MotifRejet ON edi.InscriptionRecue (MotifRejet) WHERE MotifRejet IS NOT NULL;
CREATE INDEX IX_InscriptionRecue_IdAdresseRecue ON edi.InscriptionRecue (IdAdresseRecue) WHERE IdAdresseRecue IS NOT NULL;
CREATE INDEX IX_InscriptionRecue_AAccepter ON edi.InscriptionRecue (Id) WHERE Etat = N'A';

CREATE TABLE edi.DebiteurRecu (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DebiteurRecu PRIMARY KEY,
    IdInscriptionRecue int NOT NULL CONSTRAINT FK_DebiteurRecu_InscriptionRecue REFERENCES edi.InscriptionRecue (Id) ON DELETE CASCADE,
    Ordre smallint NOT NULL,
    NumeroEdi nvarchar(8) NULL,
    IdAdresse int NULL CONSTRAINT FK_DebiteurRecu_Adresse REFERENCES rcs.Adresse (Id),
    IdIdentite int NULL CONSTRAINT FK_DebiteurRecu_Identite REFERENCES rcs.Identite (Id),             -- l'entreprise du greffe qui a ete reconnue
    IdPartieSurete int NULL CONSTRAINT FK_DebiteurRecu_PartieSurete REFERENCES rcs.PartieSurete (Id), -- le debiteur de l'inscription prise
    Civilite nvarchar(7) NULL,
    Designation nvarchar(128) NULL,
    Patronyme nvarchar(70) NULL,
    Prenoms nvarchar(62) NULL,
    NomConjoint nvarchar(35) NULL,
    FormeJuridique nvarchar(10) NULL,           -- le code recu, qui peut ne pas etre dans la liste du greffe
    LibelleFormeJuridique nvarchar(92) NULL,
    Denomination nvarchar(500) NULL,
    Activite nvarchar(128) NULL,
    Siren nvarchar(10) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DebiteurRecu_IdV2 ON edi.DebiteurRecu (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DebiteurRecu_IdInscriptionRecue ON edi.DebiteurRecu (IdInscriptionRecue, Ordre);
CREATE INDEX IX_DebiteurRecu_IdAdresse ON edi.DebiteurRecu (IdAdresse) WHERE IdAdresse IS NOT NULL;
CREATE INDEX IX_DebiteurRecu_IdIdentite ON edi.DebiteurRecu (IdIdentite) WHERE IdIdentite IS NOT NULL;
CREATE INDEX IX_DebiteurRecu_IdPartieSurete ON edi.DebiteurRecu (IdPartieSurete) WHERE IdPartieSurete IS NOT NULL;
CREATE INDEX IX_DebiteurRecu_Siren ON edi.DebiteurRecu (Siren) WHERE Siren IS NOT NULL;

CREATE TABLE edi.TarifInscription (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_TarifInscription PRIMARY KEY,
    CodeArticle nvarchar(15) NOT NULL,
    TypesSurete nvarchar(50) NOT NULL,          -- « C;L » : ses types de surete, separes par « ; »
    EstParCourrier bit NULL,                    -- vide : sans objet
    EstRenouvellement bit NULL,
    EstSousSeuil bit NULL,
    IdV2 nvarchar(70) NULL
);
CREATE UNIQUE INDEX UX_TarifInscription_IdV2 ON edi.TarifInscription (IdV2) WHERE IdV2 IS NOT NULL;

CREATE TABLE edi.SocieteSurveillee (
    Id int IDENTITY(1000, 1) NOT NULL CONSTRAINT PK_SocieteSurveillee PRIMARY KEY,    -- LE NUMERO que les partenaires connaissent : il ne change jamais
    IdIdentite int NULL CONSTRAINT FK_SocieteSurveillee_Identite REFERENCES rcs.Identite (Id),        -- vide : l'entreprise a disparu, son numero reste pris
    IdAdresse int NULL CONSTRAINT FK_SocieteSurveillee_Adresse REFERENCES rcs.Adresse (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_SocieteSurveillee_IdV2 ON edi.SocieteSurveillee (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_SocieteSurveillee_Identite ON edi.SocieteSurveillee (IdIdentite, IdAdresse) WHERE IdIdentite IS NOT NULL AND IdAdresse IS NOT NULL;
CREATE INDEX IX_SocieteSurveillee_IdAdresse ON edi.SocieteSurveillee (IdAdresse) WHERE IdAdresse IS NOT NULL;

CREATE TABLE edi.LotSurveillance (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_LotSurveillance PRIMARY KEY,
    NumeroEdi nvarchar(8) NULL,                 -- pas unique : le transmetteur recommence ses numeros
    Etat nvarchar(1) NULL CONSTRAINT CK_LotSurveillance_Etat CHECK (Etat IN (N'A', N'T', N'V', N'F', N'E')),
    RecuLe datetime2(3) NULL,
    ClosLe datetime2(3) NULL,
    CodeClient nvarchar(8) NULL,
    NomClient nvarchar(42) NULL,
    IdDemande int NULL CONSTRAINT FK_LotSurveillance_Demande REFERENCES rcs.Demande (Id),
    IdCompte int NULL CONSTRAINT FK_LotSurveillance_Compte REFERENCES soc.Compte (Id),
    IdFluxArrivee int NULL,                     -- le flux recu (base commune)
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_LotSurveillance_IdV2 ON edi.LotSurveillance (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_LotSurveillance_NumeroEdi ON edi.LotSurveillance (NumeroEdi);
CREATE INDEX IX_LotSurveillance_IdDemande ON edi.LotSurveillance (IdDemande) WHERE IdDemande IS NOT NULL;
CREATE INDEX IX_LotSurveillance_IdCompte ON edi.LotSurveillance (IdCompte) WHERE IdCompte IS NOT NULL;
CREATE INDEX IX_LotSurveillance_Etat ON edi.LotSurveillance (Etat, RecuLe);

CREATE TABLE edi.DebiteurSurveille (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DebiteurSurveille PRIMARY KEY,
    IdLotSurveillance int NOT NULL CONSTRAINT FK_DebiteurSurveille_LotSurveillance REFERENCES edi.LotSurveillance (Id) ON DELETE CASCADE,
    IdAdresse int NULL CONSTRAINT FK_DebiteurSurveille_Adresse REFERENCES rcs.Adresse (Id),           -- l'adresse recue
    IdIdentite int NULL CONSTRAINT FK_DebiteurSurveille_Identite REFERENCES rcs.Identite (Id),
    IdAdresseSurveillee int NULL CONSTRAINT FK_DebiteurSurveille_AdresseSurveillee REFERENCES rcs.Adresse (Id),
    IdSocieteSurveillee int NULL CONSTRAINT FK_DebiteurSurveille_SocieteSurveillee REFERENCES edi.SocieteSurveillee (Id),
    Etat nvarchar(1) NOT NULL CONSTRAINT CK_DebiteurSurveille_Etat CHECK (Etat IN (N'A', N'V', N'N')),
    NumeroSurveillance nvarchar(10) NULL,
    DemandeeLe date NULL,
    ReferenceClient nvarchar(15) NULL,
    CodeCatalogue nvarchar(6) NULL,             -- ce qui est surveille, chez le partenaire : hors de toute liste du greffe
    TypeMouvement nvarchar(2) NULL,             -- recu : le mouvement demande ; rendu : 02 ou 03 si accepte, sinon le motif de rejet
    Siren nvarchar(10) NULL,
    Denomination nvarchar(64) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DebiteurSurveille_IdV2 ON edi.DebiteurSurveille (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DebiteurSurveille_IdLotSurveillance ON edi.DebiteurSurveille (IdLotSurveillance);
CREATE INDEX IX_DebiteurSurveille_IdAdresse ON edi.DebiteurSurveille (IdAdresse) WHERE IdAdresse IS NOT NULL;
CREATE INDEX IX_DebiteurSurveille_IdIdentite ON edi.DebiteurSurveille (IdIdentite) WHERE IdIdentite IS NOT NULL;
CREATE INDEX IX_DebiteurSurveille_IdAdresseSurveillee ON edi.DebiteurSurveille (IdAdresseSurveillee) WHERE IdAdresseSurveillee IS NOT NULL;
CREATE INDEX IX_DebiteurSurveille_IdSocieteSurveillee ON edi.DebiteurSurveille (IdSocieteSurveillee) WHERE IdSocieteSurveillee IS NOT NULL;

CREATE TABLE edi.EvenementTransmis (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EvenementTransmis PRIMARY KEY,
    IdInstance int NOT NULL CONSTRAINT FK_EvenementTransmis_Instance REFERENCES pcol.Instance (Id) ON DELETE CASCADE,
    IdAppel int NULL CONSTRAINT FK_EvenementTransmis_Appel REFERENCES pcol.AppelAffaire (Id) ON DELETE SET NULL,         -- l'appel a l'audience transmis
    IdDecision int NULL CONSTRAINT FK_EvenementTransmis_Decision REFERENCES pcol.Decision (Id) ON DELETE SET NULL,       -- la decision transmise
    Numero int NOT NULL,                        -- son rang dans l'histoire de l'instance, que le partenaire garde
    Reference nvarchar(25) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_EvenementTransmis_IdV2 ON edi.EvenementTransmis (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EvenementTransmis_IdInstance ON edi.EvenementTransmis (IdInstance) INCLUDE (IdAppel, IdDecision, Numero);
CREATE INDEX IX_EvenementTransmis_IdAppel ON edi.EvenementTransmis (IdAppel) WHERE IdAppel IS NOT NULL;
CREATE INDEX IX_EvenementTransmis_IdDecision ON edi.EvenementTransmis (IdDecision) WHERE IdDecision IS NOT NULL;
GO

-- L'inscription recue qu'une demande vise (RCS-014). Une base deja importee recoit la cle sans relire ses lignes, l'import suivant la rend fiable (comme PCOL-003).
IF EXISTS (SELECT 1 FROM rcs.DemandeObjet WHERE IdInscriptionRecue IS NOT NULL)
    ALTER TABLE rcs.DemandeObjet WITH NOCHECK ADD CONSTRAINT FK_DemandeObjet_InscriptionRecue FOREIGN KEY (IdInscriptionRecue) REFERENCES edi.InscriptionRecue (Id);
ELSE
    ALTER TABLE rcs.DemandeObjet ADD CONSTRAINT FK_DemandeObjet_InscriptionRecue FOREIGN KEY (IdInscriptionRecue) REFERENCES edi.InscriptionRecue (Id);
