-- FAC-005 : LES CLIENTS ET LES PAYEURS (lot 23 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/facturation.md, modele-cible.md § 4.10).
-- apres: FAC-004, RCS-221
--
--     fac.Client          un compte client ; qui il est : rcs.Identite (son nom, sa civilite, son SIREN, sa date de naissance), donc rcs.Personne
--     fac.ClientAdresse   une adresse d'un client : la ligne de rcs.Adresse qu'elle vise
--     fac.ClientContact   une personne a joindre chez un client
--     fac.GroupeClient    la liste des groupes (avocats, huissiers, procedures collectives...)
--     fac.SoldeClient     le solde d'un client arrete a une date
--     fac.Payeur          celui qui paie pour un client : son nom est une identite, son adresse une ligne de rcs.Adresse
--
-- Le nom d'un client ou d'un payeur, et son adresse, ne se modifient pas en place : un changement ajoute une identite, ou une adresse (Serveur/Socle/EcransGeneres/ClientsFac.cs).
-- Le code lit les vues fac.ClientNomme, fac.AdresseDeClient et fac.PayeurNomme.

CREATE TABLE fac.GroupeClient (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_GroupeClient PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_GroupeClient_EstActif DEFAULT 1
);

CREATE TABLE fac.Client (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Client PRIMARY KEY,
    Abrege nvarchar(10) NULL,
    IdIdentite int NOT NULL CONSTRAINT FK_Client_Identite REFERENCES rcs.Identite (Id),
    NumeroCompte nvarchar(20) NOT NULL,         -- son compte auxiliaire : un texte, « TEST » en est un
    CompteCollectif nvarchar(20) NULL,
    TypeClient nvarchar(1) NOT NULL CONSTRAINT CK_Client_TypeClient CHECK (TypeClient IN (N'C', N'D')),     -- en compte, divers
    Statut nvarchar(1) NULL CONSTRAINT CK_Client_Statut CHECK (Statut IN (N'A', N'B', N'S')),               -- actif, bloque, en sommeil
    GroupeClient nvarchar(5) NULL CONSTRAINT FK_Client_GroupeClient REFERENCES fac.GroupeClient (Code),
    ModePaiement nvarchar(8) NULL CONSTRAINT FK_Client_ModePaiement REFERENCES fac.ModePaiement (Code),
    SeuilCompte decimal(19,4) NULL,
    MontantReport decimal(19,4) NULL,
    DateReport date NULL,
    EstAssujettiTva bit NOT NULL CONSTRAINT DF_Client_EstAssujettiTva DEFAULT 1,
    AvecReleveFacture bit NOT NULL CONSTRAINT DF_Client_AvecReleveFacture DEFAULT 0,
    EstComptePc bit NOT NULL CONSTRAINT DF_Client_EstComptePc DEFAULT 0,
    EstCompteWeb bit NOT NULL CONSTRAINT DF_Client_EstCompteWeb DEFAULT 0,
    Courriel nvarchar(255) NULL,
    Telephone nvarchar(20) NULL,
    TelephonePortable nvarchar(20) NULL,
    Fax nvarchar(20) NULL,
    Siret nvarchar(14) NULL,
    TvaIntracommunautaire nvarchar(20) NULL,
    CodeGreffe nvarchar(4) NULL,
    EtatEdi nvarchar(2) NULL,                   -- 1 : a envoyer a Infogreffe ; 2 : envoye, sous NumeroEdi, le DateEdi
    NumeroEdi int NULL,
    DateEdi datetime2(3) NULL,
    BlocNotes nvarchar(2500) NULL,
    ModifieLe datetime2(3) NULL,
    IdCompte int NULL CONSTRAINT FK_Client_Compte REFERENCES soc.Compte (Id),           -- l'agent qui l'a modifie
    EstDoublon bit NOT NULL CONSTRAINT DF_Client_EstDoublon DEFAULT 0,                  -- RIG v2 donnait parfois deux fois le meme code abrege : les suivants du premier
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Client_IdV2 ON fac.Client (IdV2) WHERE IdV2 IS NOT NULL;
CREATE UNIQUE INDEX UX_Client_Abrege ON fac.Client (Abrege) WHERE Abrege IS NOT NULL AND EstDoublon = 0;
CREATE INDEX IX_Client_IdIdentite ON fac.Client (IdIdentite);
CREATE INDEX IX_Client_NumeroCompte ON fac.Client (NumeroCompte);
CREATE INDEX IX_Client_GroupeClient ON fac.Client (GroupeClient) WHERE GroupeClient IS NOT NULL;
CREATE INDEX IX_Client_ModePaiement ON fac.Client (ModePaiement) WHERE ModePaiement IS NOT NULL;
CREATE INDEX IX_Client_IdCompte ON fac.Client (IdCompte) WHERE IdCompte IS NOT NULL;

CREATE TABLE fac.ClientAdresse (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ClientAdresse PRIMARY KEY,
    IdClient int NOT NULL CONSTRAINT FK_ClientAdresse_Client REFERENCES fac.Client (Id),
    IdAdresse int NOT NULL CONSTRAINT FK_ClientAdresse_Adresse REFERENCES rcs.Adresse (Id),
    TypeAdresse nvarchar(1) NULL,               -- P (principale), S (secondaire), T (toque), B (boite au greffe)
    EstParDefaut bit NOT NULL CONSTRAINT DF_ClientAdresse_EstParDefaut DEFAULT 0,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ClientAdresse_IdV2 ON fac.ClientAdresse (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ClientAdresse_IdClient ON fac.ClientAdresse (IdClient) INCLUDE (IdAdresse, TypeAdresse, EstParDefaut);
CREATE INDEX IX_ClientAdresse_IdAdresse ON fac.ClientAdresse (IdAdresse);

CREATE TABLE fac.ClientContact (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ClientContact PRIMARY KEY,
    IdClient int NOT NULL CONSTRAINT FK_ClientContact_Client REFERENCES fac.Client (Id),
    Nom nvarchar(100) NULL,
    Prenom nvarchar(100) NULL,
    Fonction nvarchar(50) NULL,
    Service nvarchar(50) NULL,
    Telephone nvarchar(20) NULL,
    Portable nvarchar(20) NULL,
    Fax nvarchar(20) NULL,
    Email nvarchar(100) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ClientContact_IdV2 ON fac.ClientContact (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ClientContact_IdClient ON fac.ClientContact (IdClient);

CREATE TABLE fac.SoldeClient (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_SoldeClient PRIMARY KEY,
    IdClient int NOT NULL CONSTRAINT FK_SoldeClient_Client REFERENCES fac.Client (Id),
    DateSolde date NOT NULL,
    Montant decimal(19,4) NOT NULL,
    IdCompte int NULL CONSTRAINT FK_SoldeClient_Compte REFERENCES soc.Compte (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_SoldeClient_IdV2 ON fac.SoldeClient (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_SoldeClient_IdClient ON fac.SoldeClient (IdClient, DateSolde) INCLUDE (Montant);
CREATE INDEX IX_SoldeClient_IdCompte ON fac.SoldeClient (IdCompte) WHERE IdCompte IS NOT NULL;

CREATE TABLE fac.Payeur (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Payeur PRIMARY KEY,
    IdClient int NULL CONSTRAINT FK_Payeur_Client REFERENCES fac.Client (Id),           -- vide : un payeur connu avant son client
    Abrege nvarchar(10) NOT NULL,
    IdIdentite int NOT NULL CONSTRAINT FK_Payeur_Identite REFERENCES rcs.Identite (Id),
    IdAdresse int NULL CONSTRAINT FK_Payeur_Adresse REFERENCES rcs.Adresse (Id),
    IdMandataireJudiciaire int NULL CONSTRAINT FK_Payeur_MandataireJudiciaire REFERENCES pcol.MandataireJudiciaire (Id),
    Courriel nvarchar(255) NULL,
    EstPrincipal bit NOT NULL CONSTRAINT DF_Payeur_EstPrincipal DEFAULT 0,
    EstActif bit NOT NULL CONSTRAINT DF_Payeur_EstActif DEFAULT 1,
    CreeLe datetime2(3) NOT NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Payeur_IdV2 ON fac.Payeur (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Payeur_IdClient ON fac.Payeur (IdClient) WHERE IdClient IS NOT NULL;
CREATE INDEX IX_Payeur_IdIdentite ON fac.Payeur (IdIdentite);
CREATE INDEX IX_Payeur_IdAdresse ON fac.Payeur (IdAdresse) WHERE IdAdresse IS NOT NULL;
CREATE INDEX IX_Payeur_IdMandataireJudiciaire ON fac.Payeur (IdMandataireJudiciaire) WHERE IdMandataireJudiciaire IS NOT NULL;
GO

-- Ce que le code lit : le compte et le nom de qui le tient.
CREATE VIEW fac.ClientNomme AS
SELECT c.Id, c.Abrege, c.IdIdentite, i.IdPersonne, i.Civilite, i.Denomination AS Nom, i.Prenom, i.SirenDeclare AS Siren, i.DateNaissance, c.NumeroCompte, c.CompteCollectif, c.TypeClient AS Type, c.Statut,
       c.GroupeClient AS Groupe, c.ModePaiement, c.SeuilCompte, c.MontantReport, c.DateReport, c.EstAssujettiTva AS AssujettiTva, c.AvecReleveFacture AS ReleveFacture, c.EstComptePc, c.EstCompteWeb,
       c.Courriel AS Email, c.Telephone, c.TelephonePortable, c.Fax, c.Siret, c.TvaIntracommunautaire, c.CodeGreffe, c.EtatEdi, c.NumeroEdi, c.DateEdi, c.BlocNotes,
       c.ModifieLe AS DateDerniereModification, c.IdCompte AS IdCompteRattachement
FROM fac.Client AS c JOIN rcs.Identite AS i ON i.Id = c.IdIdentite;
GO
-- L'adresse d'un client comme RIG v2 l'imprime (ClientAdresse.cs:22-47) : la voie, puis « BP » ; la ville, puis « CEDEX » ; « . » : pas de voie, tout est dans la suite.
CREATE VIEW fac.AdresseDeClient AS
SELECT x.Id, x.IdClient, CONCAT(ISNULL(NULLIF(CONCAT_WS(N' ', NULLIF(a.NumeroVoie, N''), NULLIF(a.ComplementNumero, N''), v.Libelle, a.NomVoie), N''), N'.'), N' BP ' + NULLIF(a.BoitePostale, N'')) AS LigneAdresse,
       a.SuiteAdresse, a.CodePostal, CASE WHEN a.Cedex <> N'' THEN CONCAT(a.Localite, N' CEDEX ', a.Cedex) ELSE a.Localite END AS Localite,
       a.Pays, x.EstParDefaut AS ParDefaut, x.TypeAdresse, x.IdAdresse
FROM fac.ClientAdresse AS x JOIN rcs.Adresse AS a ON a.Id = x.IdAdresse LEFT JOIN ref.TypeVoie AS v ON v.Code = a.TypeVoie;
GO
CREATE VIEW fac.PayeurNomme AS
SELECT p.Id, p.IdClient, p.Abrege, p.IdIdentite, i.IdPersonne, i.Denomination AS Libelle, p.IdAdresse,
       NULLIF(CONCAT(CONCAT_WS(N' ', NULLIF(a.NumeroVoie, N''), NULLIF(a.ComplementNumero, N''), v.Libelle, a.NomVoie), N' BP ' + NULLIF(a.BoitePostale, N'')), N'') AS LigneAdresse,
       a.SuiteAdresse, a.CodePostal, CASE WHEN a.Cedex <> N'' THEN CONCAT(a.Localite, N' CEDEX ', a.Cedex) ELSE a.Localite END AS Localite,
       p.IdMandataireJudiciaire, p.Courriel, p.EstPrincipal, p.EstActif, p.CreeLe
FROM fac.Payeur AS p JOIN rcs.Identite AS i ON i.Id = p.IdIdentite LEFT JOIN rcs.Adresse AS a ON a.Id = p.IdAdresse LEFT JOIN ref.TypeVoie AS v ON v.Code = a.TypeVoie;
GO
-- Le compte ou le payeur que nommaient deja les tables passees avant ce lot. Une base deja importee recoit la cle sans relire ses lignes ; l'import suivant la rend fiable (comme PCOL-005).
IF EXISTS (SELECT 1 FROM rcs.Affaire WHERE IdClient IS NOT NULL)
    ALTER TABLE rcs.Affaire WITH NOCHECK ADD CONSTRAINT FK_Affaire_Client FOREIGN KEY (IdClient) REFERENCES fac.Client (Id);
ELSE
    ALTER TABLE rcs.Affaire ADD CONSTRAINT FK_Affaire_Client FOREIGN KEY (IdClient) REFERENCES fac.Client (Id);
IF EXISTS (SELECT 1 FROM rcs.Demande WHERE IdClient IS NOT NULL)
    ALTER TABLE rcs.Demande WITH NOCHECK ADD CONSTRAINT FK_Demande_Client FOREIGN KEY (IdClient) REFERENCES fac.Client (Id);
ELSE
    ALTER TABLE rcs.Demande ADD CONSTRAINT FK_Demande_Client FOREIGN KEY (IdClient) REFERENCES fac.Client (Id);
IF EXISTS (SELECT 1 FROM rcs.Demande WHERE IdClientExpedition IS NOT NULL)
    ALTER TABLE rcs.Demande WITH NOCHECK ADD CONSTRAINT FK_Demande_Client_IdClientExpedition FOREIGN KEY (IdClientExpedition) REFERENCES fac.Client (Id);
ELSE
    ALTER TABLE rcs.Demande ADD CONSTRAINT FK_Demande_Client_IdClientExpedition FOREIGN KEY (IdClientExpedition) REFERENCES fac.Client (Id);
IF EXISTS (SELECT 1 FROM rcs.Repertoire WHERE IdClient IS NOT NULL)
    ALTER TABLE rcs.Repertoire WITH NOCHECK ADD CONSTRAINT FK_Repertoire_Client FOREIGN KEY (IdClient) REFERENCES fac.Client (Id);
ELSE
    ALTER TABLE rcs.Repertoire ADD CONSTRAINT FK_Repertoire_Client FOREIGN KEY (IdClient) REFERENCES fac.Client (Id);
CREATE INDEX IX_Repertoire_IdClient ON rcs.Repertoire (IdClient) WHERE IdClient IS NOT NULL;
IF EXISTS (SELECT 1 FROM pcol.Mandataire WHERE IdClient IS NOT NULL)
    ALTER TABLE pcol.Mandataire WITH NOCHECK ADD CONSTRAINT FK_Mandataire_Client FOREIGN KEY (IdClient) REFERENCES fac.Client (Id);
ELSE
    ALTER TABLE pcol.Mandataire ADD CONSTRAINT FK_Mandataire_Client FOREIGN KEY (IdClient) REFERENCES fac.Client (Id);
CREATE INDEX IX_Mandataire_IdClient ON pcol.Mandataire (IdClient) WHERE IdClient IS NOT NULL;
IF EXISTS (SELECT 1 FROM pcol.Partie WHERE IdClient IS NOT NULL)
    ALTER TABLE pcol.Partie WITH NOCHECK ADD CONSTRAINT FK_Partie_Client FOREIGN KEY (IdClient) REFERENCES fac.Client (Id);
ELSE
    ALTER TABLE pcol.Partie ADD CONSTRAINT FK_Partie_Client FOREIGN KEY (IdClient) REFERENCES fac.Client (Id);
CREATE INDEX IX_Partie_IdClient ON pcol.Partie (IdClient) WHERE IdClient IS NOT NULL;
IF EXISTS (SELECT 1 FROM pcol.Prevention WHERE IdClient IS NOT NULL)
    ALTER TABLE pcol.Prevention WITH NOCHECK ADD CONSTRAINT FK_Prevention_Client FOREIGN KEY (IdClient) REFERENCES fac.Client (Id);
ELSE
    ALTER TABLE pcol.Prevention ADD CONSTRAINT FK_Prevention_Client FOREIGN KEY (IdClient) REFERENCES fac.Client (Id);
IF EXISTS (SELECT 1 FROM pcol.Prevention WHERE IdPayeur IS NOT NULL)
    ALTER TABLE pcol.Prevention WITH NOCHECK ADD CONSTRAINT FK_Prevention_Payeur FOREIGN KEY (IdPayeur) REFERENCES fac.Payeur (Id);
ELSE
    ALTER TABLE pcol.Prevention ADD CONSTRAINT FK_Prevention_Payeur FOREIGN KEY (IdPayeur) REFERENCES fac.Payeur (Id);
CREATE INDEX IX_Prevention_IdPayeur ON pcol.Prevention (IdPayeur) WHERE IdPayeur IS NOT NULL;
IF EXISTS (SELECT 1 FROM pcol.ProcedureCollective WHERE IdClient IS NOT NULL)
    ALTER TABLE pcol.ProcedureCollective WITH NOCHECK ADD CONSTRAINT FK_ProcedureCollective_Client FOREIGN KEY (IdClient) REFERENCES fac.Client (Id);
ELSE
    ALTER TABLE pcol.ProcedureCollective ADD CONSTRAINT FK_ProcedureCollective_Client FOREIGN KEY (IdClient) REFERENCES fac.Client (Id);
IF EXISTS (SELECT 1 FROM pcol.ProcedureCollective WHERE IdPayeur IS NOT NULL)
    ALTER TABLE pcol.ProcedureCollective WITH NOCHECK ADD CONSTRAINT FK_ProcedureCollective_Payeur FOREIGN KEY (IdPayeur) REFERENCES fac.Payeur (Id);
ELSE
    ALTER TABLE pcol.ProcedureCollective ADD CONSTRAINT FK_ProcedureCollective_Payeur FOREIGN KEY (IdPayeur) REFERENCES fac.Payeur (Id);
CREATE INDEX IX_ProcedureCollective_IdPayeur ON pcol.ProcedureCollective (IdPayeur) WHERE IdPayeur IS NOT NULL;
