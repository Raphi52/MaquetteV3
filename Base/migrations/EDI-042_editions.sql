-- apres: EDI-041
-- LES EDITIONS (lot 34 du plan-ed72ac5b, 01/01/2027) : ce qui est commande (edi.LigneEdition), le document produit (edi.Edition), a qui il part (edi.DestinataireEdition).
-- Leur numero est celui de RIG v2. Explique : docs/reconstruction/modele-v3/editions-modele.md.
SET XACT_ABORT ON;

-- A qui part ce qu'une demande produit : un client, un interlocuteur ou une adresse saisie, figes ce jour-la.
CREATE TABLE edi.DestinataireEdition (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DestinataireEdition PRIMARY KEY,
    IdImpression int NULL CONSTRAINT FK_DestinataireEdition_Impression REFERENCES edi.Impression (Id),    -- le passage qui l'imprime
    IdAdresse int NULL CONSTRAINT FK_DestinataireEdition_Adresse REFERENCES rcs.Adresse (Id),
    IdClient int NULL CONSTRAINT FK_DestinataireEdition_Client REFERENCES fac.Client (Id),
    Transmission nvarchar(3) NOT NULL,    -- IMP : imprime ; EMA : par courriel
    ModeEnvoi int NULL,
    Civilite nvarchar(7) NULL,
    Nom nvarchar(255) NULL,    -- son nom et son adresse tels qu'ecrits ce jour-la
    ComplementNom nvarchar(50) NULL,
    BlocAdresse nvarchar(800) NULL,
    NumeroVoie nvarchar(7) NULL,
    ComplementNumero nvarchar(7) NULL,
    TypeVoie nvarchar(3) NULL,
    NomVoie nvarchar(35) NULL,
    BoitePostale nvarchar(7) NULL,
    CodePostal nvarchar(9) NULL,
    Localite nvarchar(35) NULL,
    Cedex nvarchar(3) NULL,
    Pays nvarchar(3) NULL,
    TypeAdresse nvarchar(1) NULL,    -- C : du client ; I : de l'interlocuteur ; P : saisie pour ce pli
    ReferencesClient nvarchar(100) NULL,
    Attention nvarchar(100) NULL,
    DateEnTete datetime2(3) NULL,
    TriDiffere nvarchar(50) NULL,
    EstAdresseLibre bit NOT NULL CONSTRAINT DF_DestinataireEdition_EstAdresseLibre DEFAULT 0,
    EstClient bit NOT NULL CONSTRAINT DF_DestinataireEdition_EstClient DEFAULT 1,
    EstPret bit NOT NULL CONSTRAINT DF_DestinataireEdition_EstPret DEFAULT 0,
    EstTransmis bit NOT NULL CONSTRAINT DF_DestinataireEdition_EstTransmis DEFAULT 0,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_DestinataireEdition_IdV2 ON edi.DestinataireEdition (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DestinataireEdition_IdImpression ON edi.DestinataireEdition (IdImpression) WHERE IdImpression IS NOT NULL;
CREATE INDEX IX_DestinataireEdition_IdAdresse ON edi.DestinataireEdition (IdAdresse) WHERE IdAdresse IS NOT NULL;
CREATE INDEX IX_DestinataireEdition_IdClient ON edi.DestinataireEdition (IdClient) WHERE IdClient IS NOT NULL;

-- Ce qui est COMMANDE : un document, un nombre, une destination. L'edition (ci-dessous) est le document PRODUIT ; IdLigneEdition les relie.
CREATE TABLE edi.LigneEdition (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_LigneEdition PRIMARY KEY,
    IdDemande int NULL CONSTRAINT FK_LigneEdition_Demande REFERENCES rcs.Demande (Id),
    IdDestinataire int NULL CONSTRAINT FK_LigneEdition_Destinataire REFERENCES edi.DestinataireEdition (Id),
    IdCompte int NULL CONSTRAINT FK_LigneEdition_Compte REFERENCES soc.Compte (Id),    -- l'agent qui l'a commandee
    RegleDestinataire nvarchar(10) NULL,
    CodeModele nvarchar(50) NOT NULL,    -- le document commande
    Transmission nvarchar(20) NOT NULL,
    Destination nvarchar(50) NULL,    -- l'imprimante
    Ordre int NOT NULL,
    NombreExemplaires int NOT NULL CONSTRAINT DF_LigneEdition_NombreExemplaires DEFAULT 1,
    EstNombreModifiable bit NOT NULL CONSTRAINT DF_LigneEdition_EstNombreModifiable DEFAULT 0,
    EtatEdition nvarchar(1) NULL CONSTRAINT CK_LigneEdition_EtatEdition CHECK (EtatEdition IN (N'I', N'E', N'A', N'T')),    -- I : a faire ; E : faite
    EtatTransmission nvarchar(1) NULL CONSTRAINT CK_LigneEdition_EtatTransmission CHECK (EtatTransmission IN (N'I', N'E', N'A', N'T')),
    EstPrete bit NOT NULL CONSTRAINT DF_LigneEdition_EstPrete DEFAULT 1,    -- 0 : encore en preparation, le service d'edition ne la prend pas
    EditeeLe datetime2(3) NULL,
    TransmiseLe datetime2(3) NULL,
    NumeroDiagnostic int NULL,    -- ce qui a empeche l'edition
    Diagnostic nvarchar(max) NULL,
    EstDifferee bit NOT NULL CONSTRAINT DF_LigneEdition_EstDifferee DEFAULT 0,
    NomFile nvarchar(80) NULL,
    EstAEditer bit NOT NULL CONSTRAINT DF_LigneEdition_EstAEditer DEFAULT 0,
    EstImprimee bit NOT NULL CONSTRAINT DF_LigneEdition_EstImprimee DEFAULT 1,
    EstRectoVerso bit NOT NULL CONSTRAINT DF_LigneEdition_EstRectoVerso DEFAULT 0,
    Bac nvarchar(10) NULL,
    EstWordVisible bit NOT NULL CONSTRAINT DF_LigneEdition_EstWordVisible DEFAULT 0,
    EstPdf bit NOT NULL CONSTRAINT DF_LigneEdition_EstPdf DEFAULT 0,
    EstCertifiee bit NOT NULL CONSTRAINT DF_LigneEdition_EstCertifiee DEFAULT 0,
    Personnalisation nvarchar(max) NULL,
    Parametres nvarchar(max) NULL,
    Sceau nvarchar(255) NULL,
    EstNonSupprimable bit NOT NULL CONSTRAINT DF_LigneEdition_EstNonSupprimable DEFAULT 0,
    EstNonModifiable bit NOT NULL CONSTRAINT DF_LigneEdition_EstNonModifiable DEFAULT 0,
    IdCourriel int NULL,    -- le courriel qui l'a portee (v2.EMAIL_ENVOYE), jusqu'a son arrivee dans soc.CourrielEnvoye
    TypeCourriel nvarchar(40) NULL,
    NumeroDocument nvarchar(40) NULL,    -- le document produit, dans la GED
    GuidDocument uniqueidentifier NULL,
    ImprimeeLe datetime2(3) NULL,    -- les trois dates, le prix et le poids que rend la plieuse
    AffranchieLe datetime2(3) NULL,
    RemiseLe datetime2(3) NULL,
    PrixAffranchissement decimal(19, 4) NULL,
    Poids int NULL,
    NombreFeuilles int NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_LigneEdition_IdV2 ON edi.LigneEdition (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_LigneEdition_IdDemande ON edi.LigneEdition (IdDemande);
CREATE INDEX IX_LigneEdition_IdDestinataire ON edi.LigneEdition (IdDestinataire) WHERE IdDestinataire IS NOT NULL;
CREATE INDEX IX_LigneEdition_IdCompte ON edi.LigneEdition (IdCompte) WHERE IdCompte IS NOT NULL;
CREATE INDEX IX_LigneEdition_CodeModele_EtatTransmission ON edi.LigneEdition (CodeModele, EtatTransmission);
CREATE INDEX IX_LigneEdition_IdCourriel ON edi.LigneEdition (IdCourriel) WHERE IdCourriel IS NOT NULL;

-- Un document a produire ou produit : sa maquette, ses valeurs, a qui, par ou il part, ou il en est.
CREATE TABLE edi.Edition (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Edition PRIMARY KEY,
    IdDemande int NULL CONSTRAINT FK_Edition_Demande REFERENCES rcs.Demande (Id),
    IdLigneEdition int NULL CONSTRAINT FK_Edition_LigneEdition REFERENCES edi.LigneEdition (Id),    -- la ligne commandee dont elle sort
    IdDestinataire int NULL CONSTRAINT FK_Edition_Destinataire REFERENCES edi.DestinataireEdition (Id),
    IdEditionRefaite int NULL CONSTRAINT FK_Edition_EditionRefaite REFERENCES edi.Edition (Id),    -- celle qu'elle refait
    EntiteSource nvarchar(16) NULL,    -- ce dont elle parle : un evenement, une instance, un dossier, et son numero
    ValeurSource nvarchar(40) NULL,
    LibelleSource nvarchar(max) NULL,
    TypeDestinataire nvarchar(10) NULL,
    EntiteDestinataire nvarchar(16) NULL,
    ValeurDestinataire nvarchar(40) NULL,
    NomDestinataire nvarchar(255) NULL,    -- son nom et son adresse tels qu'ecrits ce jour-la
    BlocAdresse nvarchar(max) NULL,
    CourrielDestinataire nvarchar(1000) NULL,
    ReferenceDestinataire nvarchar(max) NULL,
    Numeros nvarchar(255) NULL,    -- les numeros ecrits dans les listes : role, repertoire
    TypeDocument nvarchar(15) NULL,
    LibelleDocument nvarchar(255) NOT NULL,
    NatureEdition nvarchar(32) NULL,
    NatureTribunalDigital nvarchar(50) NULL,
    CodeMaquette nvarchar(40) NULL,
    CodeProcessus nvarchar(40) NULL,
    TypeGeneration nvarchar(32) NOT NULL,
    Parametres nvarchar(max) NULL,    -- les valeurs que la maquette recoit
    NumeroDocument nvarchar(40) NULL,    -- le document produit, dans la GED
    NumeroDonnees nvarchar(40) NULL,    -- les donnees qui l'ont produit
    Etat nvarchar(10) NOT NULL CONSTRAINT CK_Edition_Etat CHECK (Etat IN (N'I', N'IT', N'IZ', N'C', N'CT', N'CZ', N'G', N'GT', N'GZ', N'P', N'PT', N'PZ', N'E', N'EZ')),    -- les 14 phases de RIG v2 : I prevue, C creee, G en fabrication, P a imprimer, E faite ; T en cours, Z en erreur
    NomFile nvarchar(255) NULL,
    NumeroGroupe nvarchar(40) NULL,    -- le passage qui l'imprime (edi.Impression.NumeroGroupe) : RIG v2 purge les siens, le numero reste
    OrdreGroupe int NULL,
    NomImprimante nvarchar(255) NULL,
    TypePapier nvarchar(10) NULL,
    NombreExemplaires int NOT NULL CONSTRAINT DF_Edition_NombreExemplaires DEFAULT 1,
    EstImprimee bit NOT NULL CONSTRAINT DF_Edition_EstImprimee DEFAULT 1,
    EstAgrafee bit NOT NULL CONSTRAINT DF_Edition_EstAgrafee DEFAULT 0,
    EstRectoVerso bit NOT NULL CONSTRAINT DF_Edition_EstRectoVerso DEFAULT 0,
    EstAfficheeAvantImpression bit NOT NULL CONSTRAINT DF_Edition_EstAfficheeAvantImpression DEFAULT 0,
    EstGroupeeAutomatiquement bit NOT NULL CONSTRAINT DF_Edition_EstGroupeeAutomatiquement DEFAULT 1,
    EstResume bit NOT NULL CONSTRAINT DF_Edition_EstResume DEFAULT 0,    -- le bordereau ou le recapitulatif de son groupe
    EstLectureSeule bit NOT NULL CONSTRAINT DF_Edition_EstLectureSeule DEFAULT 0,
    EstNonSupprimable bit NOT NULL CONSTRAINT DF_Edition_EstNonSupprimable DEFAULT 0,
    CopieConforme nvarchar(50) NULL,
    TraitementSuivant nvarchar(80) NULL,    -- ce qui la reprend une fois produite
    ModeEnvoi int NULL,
    NumeroRecommande nvarchar(13) NULL,
    EstEnvoyeeParCourriel bit NOT NULL CONSTRAINT DF_Edition_EstEnvoyeeParCourriel DEFAULT 0,
    TypeCourriel nvarchar(40) NULL,
    SujetCourriel nvarchar(200) NULL,
    CorpsCourriel nvarchar(4000) NULL,
    IdCourriel int NULL,    -- le courriel parti (v2.EMAIL_ENVOYE), jusqu'a son arrivee dans soc.CourrielEnvoye
    EstCourrielALaValidation bit NOT NULL CONSTRAINT DF_Edition_EstCourrielALaValidation DEFAULT 0,    -- le courriel part quand la demande est validee
    EstEnvoyeeAuCoffre bit NOT NULL CONSTRAINT DF_Edition_EstEnvoyeeAuCoffre DEFAULT 0,
    NomCoffre nvarchar(max) NULL,
    CodePieceCoffre nvarchar(50) NULL,
    Observation nvarchar(max) NULL,
    CreePar nvarchar(32) NOT NULL,    -- le compte Windows de l'agent, ou le traitement
    CreeLe datetime2(3) NULL,
    PreGenereeLe datetime2(3) NULL,
    PreEmiseLe datetime2(3) NULL,
    ImprimeeLe datetime2(3) NULL,    -- les trois dates que rend la plieuse
    AffranchieLe datetime2(3) NULL,
    RemiseLe datetime2(3) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Edition_IdV2 ON edi.Edition (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Edition_IdDemande ON edi.Edition (IdDemande);
CREATE INDEX IX_Edition_IdLigneEdition ON edi.Edition (IdLigneEdition) WHERE IdLigneEdition IS NOT NULL;
CREATE INDEX IX_Edition_IdDestinataire ON edi.Edition (IdDestinataire) WHERE IdDestinataire IS NOT NULL;
CREATE INDEX IX_Edition_IdEditionRefaite ON edi.Edition (IdEditionRefaite) WHERE IdEditionRefaite IS NOT NULL;
CREATE INDEX IX_Edition_EntiteSource_ValeurSource ON edi.Edition (EntiteSource, ValeurSource);
CREATE INDEX IX_Edition_NumeroGroupe_OrdreGroupe ON edi.Edition (NumeroGroupe, OrdreGroupe);
CREATE INDEX IX_Edition_CreeLe_CreePar ON edi.Edition (CreeLe, CreePar);
CREATE INDEX IX_Edition_PreEmiseLe ON edi.Edition (PreEmiseLe) WHERE PreEmiseLe IS NOT NULL;
CREATE INDEX IX_Edition_NomFile ON edi.Edition (NomFile);
CREATE INDEX IX_Edition_NumeroDocument ON edi.Edition (NumeroDocument);
CREATE INDEX IX_Edition_NumeroDonnees ON edi.Edition (NumeroDonnees) WHERE NumeroDonnees IS NOT NULL;
CREATE INDEX IX_Edition_NumeroRecommande ON edi.Edition (NumeroRecommande) WHERE NumeroRecommande IS NOT NULL;
CREATE INDEX IX_Edition_CodeMaquette ON edi.Edition (CodeMaquette);
CREATE INDEX IX_Edition_CodeProcessus ON edi.Edition (CodeProcessus);
CREATE INDEX IX_Edition_IdCourriel ON edi.Edition (IdCourriel) WHERE IdCourriel IS NOT NULL;
CREATE INDEX IX_Edition_Etat ON edi.Edition (Etat) INCLUDE (IdDemande, NomFile) WHERE Etat <> N'E';
CREATE INDEX IX_Edition_EstEnvoyeeAuCoffre ON edi.Edition (IdDemande) WHERE EstEnvoyeeAuCoffre = 1;
