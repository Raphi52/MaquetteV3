-- apres: EDI-025, RCS-012, RCS-016, DOC-001
-- Ce qui part chez un partenaire, ou en revient (lot 24 du plan-ed72ac5b, 01/01/2027) :
--     edi.KbisTransmis            un Kbis envoye a Infogreffe, et son retour
--     edi.LiasseEnvoyee           une liasse de formalite envoyee aux partenaires sociaux et fiscaux, ancien et nouveau format
--     edi.LiasseDestinataire      un destinataire d'une liasse, avec ses trois retours
--     edi.AvisInsee               un avis recu de l'INSEE sur un SIREN
--     edi.DemandeSiren            une demande de SIREN a l'INSEE, et sa reponse
--     edi.EnvoiTribunalDigital    une edition destinee au Tribunal digital, son envoi et son accuse
--     edi.NatureDocumentTribunal  la nature d'un document, au sens du Tribunal digital
--     rcs.CentreFormalites, rcs.TypeLiasse, ref.ChambreMetier   trois listes de codes
-- Le contenu d'un fichier envoye ou recu se garde tel quel. Explique : docs/reconstruction/modele-v3/echanges.md § 3.
SET XACT_ABORT ON;

CREATE TABLE rcs.CentreFormalites (
    Code nvarchar(1) NOT NULL CONSTRAINT PK_CentreFormalites PRIMARY KEY,
    Libelle nvarchar(200) NOT NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_CentreFormalites_EstActif DEFAULT 1
);

CREATE TABLE rcs.TypeLiasse (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_TypeLiasse PRIMARY KEY,
    Libelle nvarchar(200) NOT NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeLiasse_EstActif DEFAULT 1
);

CREATE TABLE ref.ChambreMetier (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_ChambreMetier PRIMARY KEY,
    Libelle nvarchar(200) NOT NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_ChambreMetier_EstActif DEFAULT 1
);

CREATE TABLE edi.NatureDocumentTribunal (
    Code nvarchar(50) NOT NULL CONSTRAINT PK_NatureDocumentTribunal PRIMARY KEY,
    Libelle nvarchar(200) NOT NULL,
    EstPourCoffre bit NOT NULL CONSTRAINT DF_NatureDocumentTribunal_EstPourCoffre DEFAULT 0,     -- le document va aussi au coffre-fort du destinataire
    EstActif bit NOT NULL CONSTRAINT DF_NatureDocumentTribunal_EstActif DEFAULT 1
);

CREATE TABLE edi.KbisTransmis (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_KbisTransmis PRIMARY KEY,
    IdDossier int NOT NULL CONSTRAINT FK_KbisTransmis_Dossier REFERENCES rcs.Dossier (Id),
    IdDemande int NULL CONSTRAINT FK_KbisTransmis_Demande REFERENCES rcs.Demande (Id),
    Contenu nvarchar(max) NULL,                          -- le Kbis, tel qu'envoye (XML)
    Differences nvarchar(max) NULL,                      -- ce qu'il change au precedent (XML)
    EstDernier bit NOT NULL CONSTRAINT DF_KbisTransmis_EstDernier DEFAULT 1,
    EstValide bit NOT NULL CONSTRAINT DF_KbisTransmis_EstValide DEFAULT 1,
    EstHorsRegistre bit NOT NULL CONSTRAINT DF_KbisTransmis_EstHorsRegistre DEFAULT 0,          -- ni son envoi ni son contenu ne comptent au registre des actes
    GenereLe datetime2(3) NOT NULL,
    TransmisLe datetime2(3) NULL,
    RetourLe datetime2(3) NULL,
    CategorieErreur nvarchar(2) NULL,
    Erreur nvarchar(max) NULL,
    GuidDocument uniqueidentifier NULL,                  -- son PDF dans la GED, comme rcs.ActeDepose.GuidDocument, jusqu'a doc.Document (lot 9)
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_KbisTransmis_IdV2 ON edi.KbisTransmis (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_KbisTransmis_IdDossier ON edi.KbisTransmis (IdDossier, Id) INCLUDE (EstDernier, GenereLe, TransmisLe, EstValide);
CREATE INDEX IX_KbisTransmis_IdDemande ON edi.KbisTransmis (IdDemande) WHERE IdDemande IS NOT NULL;
CREATE INDEX IX_KbisTransmis_GenereLe ON edi.KbisTransmis (GenereLe);
CREATE INDEX IX_KbisTransmis_CategorieErreur ON edi.KbisTransmis (CategorieErreur, IdDossier) WHERE EstDernier = 1 AND CategorieErreur IS NOT NULL;

CREATE TABLE edi.LiasseEnvoyee (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_LiasseEnvoyee PRIMARY KEY,
    IdAction int NOT NULL CONSTRAINT FK_LiasseEnvoyee_Action REFERENCES rcs.Action (Id),
    Etat nvarchar(2) NOT NULL CONSTRAINT DF_LiasseEnvoyee_Etat DEFAULT N'P',
    CodesEvenement nvarchar(200) NOT NULL,               -- « 12M;15M », dans l'ordre de la liasse
    Contenu nvarchar(max) NULL,                          -- la liasse, telle qu'envoyee (XML) ; NULL : l'ancien format la gardait par destinataire
    NumeroOrdre smallint NULL,                           -- le rang de la liasse dans son action, a l'ancien format
    CreeLe datetime2(3) NOT NULL,
    EnvoyeeLe datetime2(3) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_LiasseEnvoyee_Etat CHECK (Etat IN (N'P', N'PZ', N'E', N'EZ', N'X'))            -- prete, en erreur a la preparation, emise, en erreur a l'envoi, en attente d'un SIREN
);
CREATE UNIQUE INDEX UX_LiasseEnvoyee_IdV2 ON edi.LiasseEnvoyee (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_LiasseEnvoyee_IdAction ON edi.LiasseEnvoyee (IdAction) INCLUDE (CodesEvenement, EnvoyeeLe, CreeLe);

CREATE TABLE edi.LiasseDestinataire (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_LiasseDestinataire PRIMARY KEY,
    IdLiasseEnvoyee int NOT NULL CONSTRAINT FK_LiasseDestinataire_LiasseEnvoyee REFERENCES edi.LiasseEnvoyee (Id),
    Destinataire nvarchar(10) NULL,                      -- sa lettre et son departement : « U6907 », l'Urssaf ; « D2116 », l'INSEE
    Etat nvarchar(20) NOT NULL CONSTRAINT DF_LiasseDestinataire_Etat DEFAULT N'AEnvoyer',
    CreeLe datetime2(3) NULL,                            -- NULL : l'ancien format ne la disait pas
    EnvoyeeLe datetime2(3) NULL,
    Contenu nvarchar(max) NULL,                          -- la part du destinataire, a l'ancien format (XML)
    -- Ses trois retours : la prise en charge, l'avis de validite, l'accuse de traitement.
    PriseEnChargeLe datetime2(3) NULL,
    PriseEnChargeFichier nvarchar(128) NULL,
    AvisLe datetime2(3) NULL,
    AvisFichier nvarchar(128) NULL,
    AvisEtat nvarchar(10) NULL,
    AvisLot nvarchar(10) NULL,
    AccuseLe datetime2(3) NULL,
    AccuseFichier nvarchar(128) NULL,
    AccuseEtat nvarchar(10) NULL,
    AccuseLot nvarchar(10) NULL,
    -- Le retour de CFE-Net : ce que le destinataire refuse, et ce qui en a ete fait.
    RetourLe datetime2(3) NULL,
    RetourXmlLe datetime2(3) NULL,
    RetourPdfLe datetime2(3) NULL,
    RetourTraiteLe datetime2(3) NULL,
    RetourEtat nvarchar(20) NULL,
    RetourDetail nvarchar(max) NULL,
    RetourIndice int NULL,
    RetourCorrigeLe datetime2(3) NULL,
    IdCompteCorrection int NULL CONSTRAINT FK_LiasseDestinataire_CompteCorrection REFERENCES soc.Compte (Id),
    RetourSuiviLe datetime2(3) NULL,
    IdCompteSuivi int NULL CONSTRAINT FK_LiasseDestinataire_CompteSuivi REFERENCES soc.Compte (Id),
    RetourCommentaire nvarchar(500) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_LiasseDestinataire_Etat CHECK (Etat IN (N'AEnvoyer', N'Envoye', N'ErreurPreparation', N'ErreurEnvoi', N'AttenteSiren'))
);
CREATE UNIQUE INDEX UX_LiasseDestinataire_IdV2 ON edi.LiasseDestinataire (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_LiasseDestinataire_IdLiasseEnvoyee ON edi.LiasseDestinataire (IdLiasseEnvoyee) INCLUDE (Destinataire, Etat, EnvoyeeLe);
CREATE INDEX IX_LiasseDestinataire_Etat ON edi.LiasseDestinataire (Etat) WHERE Etat = N'AEnvoyer';
CREATE INDEX IX_LiasseDestinataire_IdCompteCorrection ON edi.LiasseDestinataire (IdCompteCorrection) WHERE IdCompteCorrection IS NOT NULL;
CREATE INDEX IX_LiasseDestinataire_IdCompteSuivi ON edi.LiasseDestinataire (IdCompteSuivi) WHERE IdCompteSuivi IS NOT NULL;

CREATE TABLE edi.AvisInsee (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_AvisInsee PRIMARY KEY,
    NumeroLiaison nvarchar(12) NOT NULL,
    CodeGreffe nvarchar(16) NULL,
    Siren nvarchar(9) NULL,
    Nic nvarchar(5) NULL,
    NicSiege nvarchar(5) NULL,
    Evenement nvarchar(3) NULL,
    DateEvenement nvarchar(14) NULL,                     -- telle que l'INSEE l'ecrit : « 2026-03-31 », « 31/03/2026 »
    RecuLe datetime2(3) NULL,
    Statut nvarchar(2) NULL,
    EstEcarte bit NOT NULL CONSTRAINT DF_AvisInsee_EstEcarte DEFAULT 0,                          -- son evenement ne se propose plus
    Denomination nvarchar(40) NULL,
    Sigle nvarchar(20) NULL,
    NomNaissance nvarchar(100) NULL,
    NomUsage nvarchar(100) NULL,
    Prenom nvarchar(100) NULL,
    CategorieJuridique nvarchar(4) NULL,
    CodeNaf nvarchar(6) NULL,
    CodeNafEtablissement nvarchar(6) NULL,
    Effectif nvarchar(6) NULL,
    EffectifEtablissement nvarchar(6) NULL,
    NombreEtablissements int NULL,
    Adresse nvarchar(215) NULL,                          -- telle qu'imprimee sur l'avis
    MotifsEmetteur nvarchar(max) NULL,
    Commentaires nvarchar(max) NULL,
    SirenMisAJourLe datetime2(3) NULL,
    EstSirenMisAJour nvarchar(1) NULL,
    EstApeMisAJour nvarchar(1) NULL,
    ProblemeLe datetime2(3) NULL,
    Probleme nvarchar(2048) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_AvisInsee_IdV2 ON edi.AvisInsee (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_AvisInsee_Siren ON edi.AvisInsee (Siren, Evenement) INCLUDE (EstEcarte, DateEvenement, RecuLe, NumeroLiaison);
CREATE INDEX IX_AvisInsee_NumeroLiaison ON edi.AvisInsee (NumeroLiaison);

CREATE TABLE edi.DemandeSiren (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DemandeSiren PRIMARY KEY,
    NumeroLiaison nvarchar(14) NOT NULL,
    EnvoyeeLe datetime2(3) NULL,
    DocumentEnvoye nvarchar(40) NULL,                    -- le fichier envoye, par son numero de GED, jusqu'a doc.Document (lot 9)
    RecueLe datetime2(3) NULL,
    DocumentRecu nvarchar(40) NULL,
    Etat nvarchar(2) NULL,
    Message nvarchar(256) NULL,
    Siren nvarchar(9) NULL,
    Nic nvarchar(5) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_DemandeSiren_Etat CHECK (Etat IN (N'01', N'02', N'03', N'04', N'05'))
);
CREATE UNIQUE INDEX UX_DemandeSiren_IdV2 ON edi.DemandeSiren (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DemandeSiren_NumeroLiaison ON edi.DemandeSiren (NumeroLiaison);
CREATE INDEX IX_DemandeSiren_DocumentEnvoye ON edi.DemandeSiren (DocumentEnvoye) WHERE DocumentEnvoye IS NOT NULL;
CREATE INDEX IX_DemandeSiren_DocumentRecu ON edi.DemandeSiren (DocumentRecu) WHERE DocumentRecu IS NOT NULL;

CREATE TABLE edi.EnvoiTribunalDigital (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EnvoiTribunalDigital PRIMARY KEY,
    IdEdition int NULL,                                  -- la demande d'edition (v2.DEMANDE_EDITION), jusqu'a edi.Edition (lot 8)
    Siren nvarchar(9) NULL,                              -- le destinataire : son SIREN, ou son identite numerique
    IdentiteNumerique nvarchar(36) NULL,
    NumeroCnbf nvarchar(6) NULL,
    EstParCnbf bit NULL,                                 -- le compte d'un avocat, trouve par son numero CNBF
    Etat nvarchar(20) NULL,                              -- NULL : pas encore parti
    NumeroEnvoi nvarchar(30) NULL,
    NumeroAffaire nvarchar(20) NULL,
    EnvoyeLe datetime2(3) NULL,
    AccuseLe datetime2(3) NULL,
    CompteRenduLe datetime2(3) NULL,
    ActionRecue nvarchar(20) NULL,
    Erreur nvarchar(max) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_EnvoiTribunalDigital_Etat CHECK (Etat IN (N'2', N'3', N'4', N'8', N'9'))       -- pret, envoye, depose, impossible a construire, refuse par le portail
);
CREATE UNIQUE INDEX UX_EnvoiTribunalDigital_IdV2 ON edi.EnvoiTribunalDigital (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EnvoiTribunalDigital_IdEdition ON edi.EnvoiTribunalDigital (IdEdition) INCLUDE (Etat);
CREATE INDEX IX_EnvoiTribunalDigital_Etat ON edi.EnvoiTribunalDigital (Etat, EnvoyeLe);
CREATE INDEX IX_EnvoiTribunalDigital_NumeroEnvoi ON edi.EnvoiTribunalDigital (NumeroEnvoi) WHERE NumeroEnvoi IS NOT NULL;
GO

-- Une base deja importee cite des centres et des types que la liste n'a pas encore : l'import suivant la remplit et rend la cle fiable (comme RCS-012).
IF EXISTS (SELECT 1 FROM rcs.PassageCfe)
    ALTER TABLE rcs.PassageCfe WITH NOCHECK ADD CONSTRAINT FK_PassageCfe_CentreFormalites FOREIGN KEY (CentreFormalites) REFERENCES rcs.CentreFormalites (Code);
ELSE
    ALTER TABLE rcs.PassageCfe ADD CONSTRAINT FK_PassageCfe_CentreFormalites FOREIGN KEY (CentreFormalites) REFERENCES rcs.CentreFormalites (Code);
IF EXISTS (SELECT 1 FROM rcs.PassageCfe WHERE TypeLiasse IS NOT NULL)
    ALTER TABLE rcs.PassageCfe WITH NOCHECK ADD CONSTRAINT FK_PassageCfe_TypeLiasse FOREIGN KEY (TypeLiasse) REFERENCES rcs.TypeLiasse (Code);
ELSE
    ALTER TABLE rcs.PassageCfe ADD CONSTRAINT FK_PassageCfe_TypeLiasse FOREIGN KEY (TypeLiasse) REFERENCES rcs.TypeLiasse (Code);
CREATE INDEX IX_PassageCfe_CentreFormalites ON rcs.PassageCfe (CentreFormalites);
CREATE INDEX IX_PassageCfe_TypeLiasse ON rcs.PassageCfe (TypeLiasse) WHERE TypeLiasse IS NOT NULL;
