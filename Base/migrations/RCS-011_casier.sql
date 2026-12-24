-- apres: RCS-010_etablissements
-- RCS-011 -- LES DEMANDES AU CASIER JUDICIAIRE ET LES INTERDICTIONS DE GERER (lot 27 du plan-ed72ac5b, 24/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.4, explique dans
-- registre.md § 9).
--   RIG v2 recopie l'etat civil d'un dirigeant sur chaque demande. Ici, c'est une identite, qui ne change jamais (rcs.Identite) : la demande vise celle qu'elle a envoyee, et une demande
--   corrigee en vise une nouvelle.
--     rcs.DemandeCasier            une demande de casier judiciaire, d'une formalite (IdAction) ou d'un evenement de procedure (IdEvenement) ; lue avec son nom par rcs.DemandeCasierNommee
--     rcs.InterdictionGerer        un jugement declare au fichier national des interdits de gerer (FNIG) ; lue avec son nom par rcs.InterdictionGererNommee
--     rcs.InterdictionEntreprise   une entreprise que ce jugement vise ; lue avec son nom par rcs.InterdictionEntrepriseNommee

CREATE TABLE rcs.MotifRejetCasier (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_MotifRejetCasier PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_MotifRejetCasier_EstActif DEFAULT 1
);

CREATE TABLE rcs.DemandeCasier (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DemandeCasier PRIMARY KEY,
    IdAction int NULL CONSTRAINT FK_DemandeCasier_Action REFERENCES rcs.Action (Id),
    IdEvenement int NULL,                       -- l'evenement de procedure qui la fait naitre ; vise v2.EVENEMENT_PROCEDURE jusqu'a pcol.Evenement (lot 20)
    IdIdentite int NOT NULL CONSTRAINT FK_DemandeCasier_Identite REFERENCES rcs.Identite (Id), -- l'etat civil envoye
    IdAdresse int NULL CONSTRAINT FK_DemandeCasier_Adresse REFERENCES rcs.Adresse (Id),
    IdCompte int NULL CONSTRAINT FK_DemandeCasier_Compte REFERENCES soc.Compte (Id),
    Ordre int NULL,
    Numero nvarchar(11) NULL,                   -- « 2026CJ00012 »
    Registre nvarchar(5) NULL CONSTRAINT CK_DemandeCasier_Registre CHECK (Registre IN (N'IRC', N'IRAC')), -- inscrit au RCS, agent commercial
    Etat nvarchar(2) NULL CONSTRAINT CK_DemandeCasier_Etat CHECK (Etat IN (N'0', N'1', N'2', N'3', N'4', N'5', N'6', N'7', N'8', N'9')), -- ListeDeCodes.Fermees (ETAT_CJN)
    Sexe nvarchar(1) NULL CONSTRAINT CK_DemandeCasier_Sexe CHECK (Sexe IN (N'M', N'F')),
    CommuneNaissance nvarchar(6) NULL,          -- son code INSEE ; « 00000 » : inconnue
    NomPere nvarchar(30) NULL,
    PrenomsPere nvarchar(25) NULL,
    NomMere nvarchar(30) NULL,
    PrenomsMere nvarchar(25) NULL,
    CreeLe datetime2(3) NULL,
    EnvoyeeLe datetime2(3) NULL,
    RecueLe datetime2(3) NULL,
    RejeteeLe datetime2(3) NULL,
    CodesRejet nvarchar(10) NULL,               -- les codes de rcs.MotifRejetCasier que le casier national rend, colles deux a deux : « 3622000000 »
    LibelleRejet nvarchar(500) NULL,            -- ce que RIG v2 ecrivait du rejet ; la liste des demandes rejetees l'imprime
    NumeroTransmission int NULL,                -- le fichier qui l'a envoyee dans RIG v2, dans la reference qu'imprime la liste des agents commerciaux
    EtatFnig nvarchar(32) NULL CONSTRAINT CK_DemandeCasier_EtatFnig CHECK (EtatFnig IN (N'AEnvoyer', N'Envoye', N'Erreur', N'ADesactiver')),
    NumeroFnig nvarchar(16) NULL,
    NumeroSource nvarchar(36) NULL,             -- ce que cite une edition
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DemandeCasier_IdV2 ON rcs.DemandeCasier (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DemandeCasier_IdAction ON rcs.DemandeCasier (IdAction, Ordre);
CREATE INDEX IX_DemandeCasier_IdEvenement ON rcs.DemandeCasier (IdEvenement) WHERE IdEvenement IS NOT NULL;
CREATE INDEX IX_DemandeCasier_IdIdentite ON rcs.DemandeCasier (IdIdentite);
CREATE INDEX IX_DemandeCasier_IdAdresse ON rcs.DemandeCasier (IdAdresse);
CREATE INDEX IX_DemandeCasier_IdCompte ON rcs.DemandeCasier (IdCompte);
CREATE INDEX IX_DemandeCasier_Etat ON rcs.DemandeCasier (Etat, RejeteeLe);
CREATE INDEX IX_DemandeCasier_Numero ON rcs.DemandeCasier (Numero);
CREATE INDEX IX_DemandeCasier_NumeroSource ON rcs.DemandeCasier (NumeroSource) WHERE NumeroSource IS NOT NULL;

CREATE TABLE rcs.InterdictionGerer (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_InterdictionGerer PRIMARY KEY,
    IdDemandeCasier int NULL CONSTRAINT FK_InterdictionGerer_DemandeCasier REFERENCES rcs.DemandeCasier (Id), -- NULL : saisie a la main, jugee par une autre juridiction
    IdIdentite int NOT NULL CONSTRAINT FK_InterdictionGerer_Identite REFERENCES rcs.Identite (Id),
    IdCompte int NULL CONSTRAINT FK_InterdictionGerer_Compte REFERENCES soc.Compte (Id),
    TypeDemande nvarchar(32) NULL CONSTRAINT CK_InterdictionGerer_TypeDemande CHECK (TypeDemande IN (N'Ajout', N'Modification', N'Desactivation')),
    Etat nvarchar(32) NULL CONSTRAINT CK_InterdictionGerer_Etat CHECK (Etat IN (N'AEnvoyer', N'Envoye', N'Erreur', N'ADesactiver')), -- NULL : jamais validee
    TypeProhibition nvarchar(2) NULL CONSTRAINT CK_InterdictionGerer_TypeProhibition CHECK (TypeProhibition IN (N'FP', N'IG')), -- faillite personnelle, interdiction de gerer
    DateJugement date NULL,
    DateDebut date NULL,
    DateFin date NULL,
    Sanction nvarchar(2000) NULL,
    Juridiction nvarchar(1000) NULL,
    RaisonAnnulation nvarchar(max) NULL,
    -- Tels que le FNIG les recoit : des codes a deux lettres et des textes libres, hors des listes du greffe.
    PaysNaissance nvarchar(3) NULL,
    Nationalite nvarchar(35) NULL,
    Adresse nvarchar(255) NULL,
    SuiteAdresse nvarchar(255) NULL,
    CodePostal nvarchar(10) NULL,
    Ville nvarchar(70) NULL,
    Pays nvarchar(2) NULL,
    Utilisateur nvarchar(255) NULL,
    NumeroFnig nvarchar(16) NULL,
    CreeLe datetime2(3) NULL,
    EnvoyeeLe datetime2(3) NULL,
    ErreurEnvoi nvarchar(max) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_InterdictionGerer_IdV2 ON rcs.InterdictionGerer (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_InterdictionGerer_IdDemandeCasier ON rcs.InterdictionGerer (IdDemandeCasier);
CREATE INDEX IX_InterdictionGerer_IdIdentite ON rcs.InterdictionGerer (IdIdentite);
CREATE INDEX IX_InterdictionGerer_IdCompte ON rcs.InterdictionGerer (IdCompte);
CREATE INDEX IX_InterdictionGerer_Etat ON rcs.InterdictionGerer (Etat);

CREATE TABLE rcs.InterdictionEntreprise (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_InterdictionEntreprise PRIMARY KEY,
    IdInterdictionGerer int NOT NULL CONSTRAINT FK_InterdictionEntreprise_InterdictionGerer REFERENCES rcs.InterdictionGerer (Id),
    IdIdentite int NOT NULL CONSTRAINT FK_InterdictionEntreprise_Identite REFERENCES rcs.Identite (Id),
    Adresse nvarchar(255) NULL,
    CodePostal nvarchar(10) NULL,
    Ville nvarchar(70) NULL,
    Pays nvarchar(2) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_InterdictionEntreprise_IdV2 ON rcs.InterdictionEntreprise (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_InterdictionEntreprise_IdInterdictionGerer ON rcs.InterdictionEntreprise (IdInterdictionGerer);
CREATE INDEX IX_InterdictionEntreprise_IdIdentite ON rcs.InterdictionEntreprise (IdIdentite);
GO
-- Les noms se lisent ici, et ne s'ecrivent que par Serveur/Socle/EcransGeneres/PersonnesRcs.cs.
CREATE VIEW rcs.DemandeCasierNommee AS
SELECT d.Id, d.IdAction, d.IdEvenement, d.IdIdentite, i.IdPersonne, i.Patronyme, i.Prenoms, i.NomUsage, i.DateNaissance, i.NaissanceNonControlee, i.LieuNaissance, i.DepartementNaissance,
       i.ArrondissementNaissance, i.PaysNaissance, i.Nationalite, d.IdAdresse, d.IdCompte, d.Ordre, d.Numero, d.Registre, d.Etat, d.Sexe, d.CommuneNaissance, d.NomPere, d.PrenomsPere,
       d.NomMere, d.PrenomsMere, d.CreeLe, d.EnvoyeeLe, d.RecueLe, d.RejeteeLe, d.CodesRejet, d.LibelleRejet, d.NumeroTransmission, d.EtatFnig, d.NumeroFnig, d.NumeroSource
FROM rcs.DemandeCasier AS d JOIN rcs.Identite AS i ON i.Id = d.IdIdentite;
GO
CREATE VIEW rcs.InterdictionGererNommee AS
SELECT g.Id, g.IdDemandeCasier, g.IdIdentite, i.IdPersonne, i.Civilite, i.Patronyme, i.NomUsage, i.Prenoms, i.DateNaissance, i.LieuNaissance, g.PaysNaissance, g.Nationalite, g.IdCompte,
       g.TypeDemande, g.Etat, g.TypeProhibition, g.DateJugement, g.DateDebut, g.DateFin, g.Sanction, g.Juridiction, g.RaisonAnnulation, g.Adresse, g.SuiteAdresse, g.CodePostal, g.Ville,
       g.Pays, g.Utilisateur, g.NumeroFnig, g.CreeLe, g.EnvoyeeLe, g.ErreurEnvoi
FROM rcs.InterdictionGerer AS g JOIN rcs.Identite AS i ON i.Id = g.IdIdentite;
GO
CREATE VIEW rcs.InterdictionEntrepriseNommee AS
SELECT e.Id, e.IdInterdictionGerer, e.IdIdentite, i.IdPersonne, i.Denomination, i.SirenDeclare AS Siren, e.Adresse, e.CodePostal, e.Ville, e.Pays
FROM rcs.InterdictionEntreprise AS e JOIN rcs.Identite AS i ON i.Id = e.IdIdentite;
