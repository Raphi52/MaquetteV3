-- FAC-006 : LES FACTURES, LES ENCAISSEMENTS ET CE QUI LES RAPPROCHE (lot 7 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/facturation.md, modele-cible.md § 4.11).
-- apres: FAC-005, RCS-014
--
--     fac.Facture             une facture ou un avoir, avec le nom et l'adresse factures ecrits dessus
--     fac.LigneFacture        une prestation facturee, ou a facturer (sans numero de facture)
--     fac.FactureAvoir        l'avoir qui annule une facture
--     fac.EnteteFacture       l'en-tete legal du greffe a partir d'une date
--     fac.Encaissement        un paiement recu
--     fac.Ventilation         la part d'un encaissement versee a une affaire
--     fac.Lettrage            le rapprochement d'une facture et d'un paiement
--     fac.EncaissementRejete  un paiement emis ou recu qui a echoue
--     fac.ProvisionReprise    une provision reprise d'un ancien logiciel
--     fac.PaiementEnLigne     un paiement par carte et la reponse de la banque
--     fac.RelanceFacture      une relance d'une facture impayee
--     fac.FraisAFacturer      des frais de reclamation ou de refus a facturer
--     fac.ReversementInpi     un reversement de l'INPI
--
-- Une facture se designe partout par son NUMERO (NumeroFacture) : il est legal, unique et ne change jamais. Les cles etrangeres le visent. Son Id n'est que son rang.
-- Le numero de demande imprime sur la facture reste un texte : RIG v2 a donne 584 fois le meme a deux demandes, et 22 factures survivent a leur demande.

CREATE TABLE fac.Facture (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Facture PRIMARY KEY,
    NumeroFacture nvarchar(25) NOT NULL CONSTRAINT UQ_Facture_NumeroFacture UNIQUE,
    TypePiece nvarchar(1) NOT NULL CONSTRAINT DF_Facture_TypePiece DEFAULT N'F' CONSTRAINT CK_Facture_TypePiece CHECK (TypePiece IN (N'F', N'A')),  -- facture, avoir
    DateFacture datetime2(3) NOT NULL,
    NumeroDemande nvarchar(32) NOT NULL,
    IdClient int NULL CONSTRAINT FK_Facture_Client REFERENCES fac.Client (Id),           -- vide : une facture ecrite sans client (depot d'un document judiciaire)
    IdPayeur int NULL CONSTRAINT FK_Facture_Payeur REFERENCES fac.Payeur (Id),
    MontantTtc decimal(19,4) NOT NULL,
    MontantTva decimal(19,4) NULL,
    NomFacturation nvarchar(255) NULL,
    LigneAdresse nvarchar(255) NULL,
    SuiteAdresse nvarchar(255) NULL,
    CodePostal nvarchar(10) NULL,
    Localite nvarchar(255) NULL,
    Pays nvarchar(3) NULL CONSTRAINT FK_Facture_Pays REFERENCES ref.Pays (Code),
    IdAdresse int NULL CONSTRAINT FK_Facture_Adresse REFERENCES rcs.Adresse (Id),
    ReferenceClient nvarchar(100) NULL,
    AttentionClient nvarchar(100) NULL,
    Commentaire nvarchar(255) NULL,
    SirenClient nvarchar(9) NULL,
    SiretClient nvarchar(14) NULL,
    TvaClient nvarchar(20) NULL,
    NiveauRelance tinyint NOT NULL CONSTRAINT DF_Facture_NiveauRelance DEFAULT 0,
    DateComptabilisation datetime2(3) NULL,
    DateDemandeTresor datetime2(3) NULL,        -- demandee au Tresor public ce jour-la
    NumeroDocument nvarchar(40) NULL,           -- son flux d'edition, dans les documents
    IdCompte int NULL CONSTRAINT FK_Facture_Compte REFERENCES soc.Compte (Id),
    SignatureV2 nvarchar(max) NULL,             -- la signature de RIG v2 : elle se verifie dans sa base ; celles de la V3 sont dans soc.FactureSignee
    RangSignatureV2 bigint NULL,
    IdV2 nvarchar(25) NULL
);
CREATE UNIQUE INDEX UX_Facture_IdV2 ON fac.Facture (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Facture_NumeroDemande ON fac.Facture (NumeroDemande) INCLUDE (NumeroFacture, DateFacture, MontantTtc, IdClient);
CREATE INDEX IX_Facture_IdClient ON fac.Facture (IdClient, DateFacture) INCLUDE (NumeroFacture, NumeroDemande, MontantTtc, IdPayeur, DateComptabilisation);
CREATE INDEX IX_Facture_DateFacture ON fac.Facture (DateFacture) INCLUDE (NumeroFacture, NumeroDemande, IdClient, MontantTtc, MontantTva);
CREATE INDEX IX_Facture_DateComptabilisation ON fac.Facture (DateComptabilisation) INCLUDE (NumeroFacture, DateFacture);
CREATE INDEX IX_Facture_IdPayeur ON fac.Facture (IdPayeur) WHERE IdPayeur IS NOT NULL;
CREATE INDEX IX_Facture_Pays ON fac.Facture (Pays) WHERE Pays IS NOT NULL;
CREATE INDEX IX_Facture_IdAdresse ON fac.Facture (IdAdresse) WHERE IdAdresse IS NOT NULL;
CREATE INDEX IX_Facture_IdCompte ON fac.Facture (IdCompte) WHERE IdCompte IS NOT NULL;

CREATE TABLE fac.LigneFacture (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_LigneFacture PRIMARY KEY,
    NumeroFacture nvarchar(25) NULL CONSTRAINT FK_LigneFacture_Facture REFERENCES fac.Facture (NumeroFacture),  -- vide : a facturer
    NumeroDemande nvarchar(11) NULL,
    IdAffaire int NULL CONSTRAINT FK_LigneFacture_Affaire REFERENCES rcs.Affaire (Id),
    IdClient int NULL CONSTRAINT FK_LigneFacture_Client REFERENCES fac.Client (Id),
    IdInstance int NULL CONSTRAINT FK_LigneFacture_Instance REFERENCES pcol.Instance (Id),
    CodeArticle nvarchar(32) NOT NULL,          -- un texte : 122 articles factures ne sont plus au tarif
    Libelle nvarchar(512) NOT NULL,
    Commentaire nvarchar(4000) NULL,
    Quantite smallint NOT NULL,
    PrixUnitaire decimal(19,4) NULL,            -- hors taxe
    TauxTva decimal(5,2) NOT NULL,
    MontantTtc decimal(19,4) NOT NULL,
    MontantInpi decimal(19,4) NULL,
    MontantBodacc decimal(19,4) NULL,
    MontantAutre decimal(19,4) NULL,
    MontantHorsRessort decimal(19,4) NULL,      -- la part d'un greffe hors ressort
    EstProvisionnelle bit NOT NULL CONSTRAINT DF_LigneFacture_EstProvisionnelle DEFAULT 0,
    DateTva datetime2(3) NULL,
    IdLigneLiee int NULL CONSTRAINT FK_LigneFacture_LigneLiee REFERENCES fac.LigneFacture (Id),    -- le titre dont cette ligne depend
    CreeLe datetime2(3) NULL,
    IdCompte int NULL CONSTRAINT FK_LigneFacture_Compte REFERENCES soc.Compte (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_LigneFacture_IdV2 ON fac.LigneFacture (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_LigneFacture_NumeroFacture ON fac.LigneFacture (NumeroFacture) INCLUDE (NumeroDemande, IdAffaire, IdClient, CodeArticle, Quantite, PrixUnitaire, TauxTva, MontantTtc, MontantInpi, MontantBodacc, MontantAutre, DateTva);
CREATE INDEX IX_LigneFacture_NumeroDemande ON fac.LigneFacture (NumeroDemande) INCLUDE (NumeroFacture, IdAffaire, IdClient, CodeArticle, MontantTtc);
CREATE INDEX IX_LigneFacture_IdAffaire ON fac.LigneFacture (IdAffaire) INCLUDE (NumeroFacture, NumeroDemande, IdClient, MontantTtc);
CREATE INDEX IX_LigneFacture_IdClient ON fac.LigneFacture (IdClient) INCLUDE (NumeroFacture, IdAffaire, MontantTtc);
CREATE INDEX IX_LigneFacture_IdInstance ON fac.LigneFacture (IdInstance) WHERE IdInstance IS NOT NULL;
CREATE INDEX IX_LigneFacture_IdLigneLiee ON fac.LigneFacture (IdLigneLiee) WHERE IdLigneLiee IS NOT NULL;
CREATE INDEX IX_LigneFacture_IdCompte ON fac.LigneFacture (IdCompte) WHERE IdCompte IS NOT NULL;

CREATE TABLE fac.FactureAvoir (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_FactureAvoir PRIMARY KEY,
    NumeroFacture nvarchar(25) NOT NULL CONSTRAINT FK_FactureAvoir_Facture REFERENCES fac.Facture (NumeroFacture),
    NumeroAvoir nvarchar(25) NOT NULL CONSTRAINT FK_FactureAvoir_Avoir REFERENCES fac.Facture (NumeroFacture),
    MontantTtc decimal(19,4) NULL,
    CreeLe datetime2(3) NOT NULL,
    IdCompte int NULL CONSTRAINT FK_FactureAvoir_Compte REFERENCES soc.Compte (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_FactureAvoir_IdV2 ON fac.FactureAvoir (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_FactureAvoir_NumeroFacture ON fac.FactureAvoir (NumeroFacture);
CREATE INDEX IX_FactureAvoir_NumeroAvoir ON fac.FactureAvoir (NumeroAvoir);
CREATE INDEX IX_FactureAvoir_IdCompte ON fac.FactureAvoir (IdCompte) WHERE IdCompte IS NOT NULL;

CREATE TABLE fac.EnteteFacture (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EnteteFacture PRIMARY KEY,
    DateDebut datetime2(3) NOT NULL,
    AdresseComplete nvarchar(512) NULL,
    AdresseTitre nvarchar(512) NULL,
    TypeComptabilite nvarchar(10) NULL,
    TvaIntracommunautaire nvarchar(20) NULL,
    Siren nvarchar(9) NULL,
    Siret nvarchar(14) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_EnteteFacture_IdV2 ON fac.EnteteFacture (IdV2) WHERE IdV2 IS NOT NULL;

CREATE TABLE fac.Encaissement (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Encaissement PRIMARY KEY,
    DateEncaissement datetime2(3) NOT NULL,
    Montant decimal(19,4) NOT NULL,
    ModePaiement nvarchar(8) NULL CONSTRAINT FK_Encaissement_ModePaiement REFERENCES fac.ModePaiement (Code),
    NumeroTitre nvarchar(32) NULL,              -- le numero du cheque, du virement...
    NomPayeur nvarchar(100) NULL,
    NomBanque nvarchar(100) NULL,
    IdBanque int NULL CONSTRAINT FK_Encaissement_Banque REFERENCES fac.Banque (Id),
    IdArrivee int NULL CONSTRAINT FK_Encaissement_Arrivee REFERENCES rcs.Arrivee (Id),
    NumeroRemise int NULL,                      -- la remise en banque qui le porte
    CompteBancaireRemis nvarchar(50) NULL,
    DateComptabilisation datetime2(3) NULL,
    DateTva datetime2(3) NULL,
    Commentaire nvarchar(255) NULL,
    IdAdresseRecu int NULL CONSTRAINT FK_Encaissement_AdresseRecu REFERENCES rcs.Adresse (Id),     -- ou envoyer le recu
    Origine nvarchar(3) NULL,                   -- NTF (notification), WEB (guichet en ligne) ; vide : au comptoir
    Guid nvarchar(36) NULL,
    SourceExterne nvarchar(5) NULL,             -- EDI, INPI, IPDEM, RPVA, WFACT : le partenaire qui l'annonce, sous IdExterne, le DateExterne
    IdExterne nvarchar(32) NULL,
    DateExterne datetime2(3) NULL,
    SaisiLe datetime2(3) NULL,
    IdCompte int NULL CONSTRAINT FK_Encaissement_Compte REFERENCES soc.Compte (Id),
    SignatureV2 nvarchar(max) NULL,             -- comme celle d'une facture ; celles de la V3 sont dans soc.EncaissementSigne
    RangSignatureV2 bigint NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Encaissement_IdV2 ON fac.Encaissement (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Encaissement_DateEncaissement ON fac.Encaissement (DateEncaissement) INCLUDE (Montant, ModePaiement, NumeroRemise, IdBanque, DateComptabilisation);
CREATE INDEX IX_Encaissement_DateComptabilisation ON fac.Encaissement (DateComptabilisation) INCLUDE (DateEncaissement, ModePaiement, Montant);
CREATE INDEX IX_Encaissement_NumeroTitre ON fac.Encaissement (NumeroTitre) INCLUDE (ModePaiement, Montant, DateEncaissement) WHERE NumeroTitre IS NOT NULL;
CREATE INDEX IX_Encaissement_NumeroRemise ON fac.Encaissement (NumeroRemise) INCLUDE (ModePaiement, Montant, DateEncaissement, IdBanque) WHERE NumeroRemise IS NOT NULL;
CREATE INDEX IX_Encaissement_IdArrivee ON fac.Encaissement (IdArrivee) WHERE IdArrivee IS NOT NULL;
CREATE INDEX IX_Encaissement_ModePaiement ON fac.Encaissement (ModePaiement, DateEncaissement) INCLUDE (Montant, NumeroRemise, IdBanque);
CREATE INDEX IX_Encaissement_IdBanque ON fac.Encaissement (IdBanque) WHERE IdBanque IS NOT NULL;
CREATE INDEX IX_Encaissement_IdAdresseRecu ON fac.Encaissement (IdAdresseRecu) WHERE IdAdresseRecu IS NOT NULL;
CREATE INDEX IX_Encaissement_Guid ON fac.Encaissement (Guid) WHERE Guid IS NOT NULL;
CREATE INDEX IX_Encaissement_IdCompte ON fac.Encaissement (IdCompte) WHERE IdCompte IS NOT NULL;

CREATE TABLE fac.Ventilation (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Ventilation PRIMARY KEY,
    IdEncaissement int NOT NULL CONSTRAINT FK_Ventilation_Encaissement REFERENCES fac.Encaissement (Id),
    IdAffaire int NULL CONSTRAINT FK_Ventilation_Affaire REFERENCES rcs.Affaire (Id),
    IdClient int NULL CONSTRAINT FK_Ventilation_Client REFERENCES fac.Client (Id),
    IdPayeur int NULL CONSTRAINT FK_Ventilation_Payeur REFERENCES fac.Payeur (Id),
    Montant decimal(19,4) NOT NULL,
    DateVentilation datetime2(3) NULL,
    DateDemandeTresor datetime2(3) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Ventilation_IdV2 ON fac.Ventilation (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Ventilation_IdEncaissement ON fac.Ventilation (IdEncaissement) INCLUDE (IdAffaire, IdClient, IdPayeur, Montant, DateVentilation);
CREATE INDEX IX_Ventilation_IdAffaire ON fac.Ventilation (IdAffaire) INCLUDE (IdEncaissement, IdClient, IdPayeur, Montant, DateVentilation);
CREATE INDEX IX_Ventilation_IdClient ON fac.Ventilation (IdClient, DateVentilation) INCLUDE (IdEncaissement, IdAffaire, IdPayeur, Montant);
CREATE INDEX IX_Ventilation_IdPayeur ON fac.Ventilation (IdPayeur) WHERE IdPayeur IS NOT NULL;
CREATE INDEX IX_Ventilation_DateVentilation ON fac.Ventilation (DateVentilation) INCLUDE (IdEncaissement, IdAffaire, IdClient, Montant);

-- Le detail (hors taxe, TVA, debours) du du et du regle, a la date du rapprochement.
CREATE TABLE fac.Lettrage (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Lettrage PRIMARY KEY,
    NumeroFacture nvarchar(25) NULL CONSTRAINT FK_Lettrage_Facture REFERENCES fac.Facture (NumeroFacture),
    IdVentilation int NULL CONSTRAINT FK_Lettrage_Ventilation REFERENCES fac.Ventilation (Id),
    IdAffaire int NULL CONSTRAINT FK_Lettrage_Affaire REFERENCES rcs.Affaire (Id),
    IdClient int NOT NULL CONSTRAINT FK_Lettrage_Client REFERENCES fac.Client (Id),
    DateLettrage datetime2(3) NOT NULL,
    MontantFacture decimal(19,4) NOT NULL,
    MontantEncaissement decimal(19,4) NOT NULL,
    FactureHt decimal(19,4) NOT NULL,
    FactureTva decimal(19,4) NOT NULL,
    FactureBodacc decimal(19,4) NOT NULL,
    FactureInpi decimal(19,4) NOT NULL,
    FactureAutre decimal(19,4) NOT NULL,
    RegleHt decimal(19,4) NOT NULL,
    RegleTva decimal(19,4) NOT NULL,
    RegleBodacc decimal(19,4) NOT NULL,
    RegleInpi decimal(19,4) NOT NULL,
    RegleAutre decimal(19,4) NOT NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Lettrage_IdV2 ON fac.Lettrage (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Lettrage_NumeroFacture ON fac.Lettrage (NumeroFacture) WHERE NumeroFacture IS NOT NULL;
CREATE INDEX IX_Lettrage_IdVentilation ON fac.Lettrage (IdVentilation) WHERE IdVentilation IS NOT NULL;
CREATE INDEX IX_Lettrage_IdAffaire ON fac.Lettrage (IdAffaire) WHERE IdAffaire IS NOT NULL;
CREATE INDEX IX_Lettrage_IdClient ON fac.Lettrage (IdClient);

CREATE TABLE fac.EncaissementRejete (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EncaissementRejete PRIMARY KEY,
    Sens nvarchar(4) NOT NULL CONSTRAINT CK_EncaissementRejete_Sens CHECK (Sens IN (N'Emis', N'Recu')),     -- la lettre-cheque du greffe, le cheque d'un client
    NumeroTitre nvarchar(32) NULL,
    CreeLe datetime2(3) NOT NULL,
    DateEncaissement datetime2(3) NULL,         -- celui d'un cheque recu
    Montant decimal(19,4) NOT NULL,
    Raison nvarchar(150) NULL,
    IdClient int NULL CONSTRAINT FK_EncaissementRejete_Client REFERENCES fac.Client (Id),
    IdAffaire int NULL CONSTRAINT FK_EncaissementRejete_Affaire REFERENCES rcs.Affaire (Id),
    IdBanque int NULL CONSTRAINT FK_EncaissementRejete_Banque REFERENCES fac.Banque (Id),
    IdEcriture int NULL CONSTRAINT FK_EncaissementRejete_Ecriture REFERENCES fac.LigneEcriture (Id),        -- le reglement d'un fournisseur : sans client ni affaire
    NomBanque nvarchar(100) NULL,
    NomPayeur nvarchar(100) NULL,
    NomClient nvarchar(255) NULL,
    AdresseClient nvarchar(255) NULL,
    CourrielClient nvarchar(255) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT CK_EncaissementRejete_Emis CHECK (Sens = N'Recu' OR IdBanque IS NOT NULL),
    CONSTRAINT CK_EncaissementRejete_Recu CHECK (Sens = N'Emis' OR DateEncaissement IS NOT NULL)
);
CREATE UNIQUE INDEX UX_EncaissementRejete_IdV2 ON fac.EncaissementRejete (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EncaissementRejete_Sens ON fac.EncaissementRejete (Sens, CreeLe);
CREATE INDEX IX_EncaissementRejete_IdClient ON fac.EncaissementRejete (IdClient) WHERE IdClient IS NOT NULL;
CREATE INDEX IX_EncaissementRejete_IdAffaire ON fac.EncaissementRejete (IdAffaire) WHERE IdAffaire IS NOT NULL;
CREATE INDEX IX_EncaissementRejete_IdBanque ON fac.EncaissementRejete (IdBanque) WHERE IdBanque IS NOT NULL;
CREATE INDEX IX_EncaissementRejete_IdEcriture ON fac.EncaissementRejete (IdEcriture) WHERE IdEcriture IS NOT NULL;

CREATE TABLE fac.ProvisionReprise (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ProvisionReprise PRIMARY KEY,
    NumeroTitre nvarchar(14) NOT NULL CONSTRAINT UQ_ProvisionReprise_NumeroTitre UNIQUE,
    Libelle nvarchar(300) NULL,
    Montant decimal(19,4) NULL,                 -- dans sa devise : les plus anciennes sont en francs
    Devise nvarchar(4) NULL,
    NomDossier nvarchar(50) NOT NULL,
    NomBanque nvarchar(50) NULL,
    DateProvision date NULL,
    EstConsommee bit NOT NULL CONSTRAINT DF_ProvisionReprise_EstConsommee DEFAULT 0,
    IdV2 nvarchar(14) NULL
);
CREATE UNIQUE INDEX UX_ProvisionReprise_IdV2 ON fac.ProvisionReprise (IdV2) WHERE IdV2 IS NOT NULL;

CREATE TABLE fac.PaiementEnLigne (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PaiementEnLigne PRIMARY KEY,
    Resultat nvarchar(100) NULL,                -- le code de la banque ; « 00000 » : paye
    PayeLe datetime2(3) NULL,
    Montant decimal(19,4) NULL,
    NumeroTransaction nvarchar(100) NULL,
    IdPaybox nvarchar(100) NULL,
    HeureRetour nvarchar(8) NULL,
    Reference nvarchar(255) NULL,
    NumeroPiece nvarchar(50) NULL,              -- ce que le paiement regle : une facture, ou une demande
    Courriel nvarchar(255) NULL,
    EstEnvoyeParCourriel bit NOT NULL CONSTRAINT DF_PaiementEnLigne_EstEnvoyeParCourriel DEFAULT 0,
    IdEncaissement int NULL CONSTRAINT FK_PaiementEnLigne_Encaissement REFERENCES fac.Encaissement (Id),
    IdVentilation int NULL CONSTRAINT FK_PaiementEnLigne_Ventilation REFERENCES fac.Ventilation (Id),
    IdDemande int NULL CONSTRAINT FK_PaiementEnLigne_Demande REFERENCES rcs.Demande (Id),
    ReponseBanque nvarchar(max) NULL,           -- le reste de l'echange avec la banque, un objet JSON aux noms de RIG v2
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_PaiementEnLigne_IdV2 ON fac.PaiementEnLigne (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_PaiementEnLigne_IdEncaissement ON fac.PaiementEnLigne (IdEncaissement) WHERE IdEncaissement IS NOT NULL;
CREATE INDEX IX_PaiementEnLigne_IdVentilation ON fac.PaiementEnLigne (IdVentilation) WHERE IdVentilation IS NOT NULL;
CREATE INDEX IX_PaiementEnLigne_IdDemande ON fac.PaiementEnLigne (IdDemande) WHERE IdDemande IS NOT NULL;

CREATE TABLE fac.RelanceFacture (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_RelanceFacture PRIMARY KEY,
    NumeroFacture nvarchar(25) NOT NULL CONSTRAINT FK_RelanceFacture_Facture REFERENCES fac.Facture (NumeroFacture),
    Niveau tinyint NOT NULL,
    Etat nvarchar(1) NOT NULL CONSTRAINT CK_RelanceFacture_Etat CHECK (Etat IN (N'N', N'A')),               -- normale, annulee
    ModeEnvoi nvarchar(1) NOT NULL CONSTRAINT CK_RelanceFacture_ModeEnvoi CHECK (ModeEnvoi IN (N'P', N'C')),-- papier, courriel
    RelanceeLe datetime2(3) NOT NULL,
    IdCompte int NULL CONSTRAINT FK_RelanceFacture_Compte REFERENCES soc.Compte (Id),
    NumeroDemande nvarchar(11) NULL,
    IdEdition int NULL,                         -- DEMANDE_EDITION, jusqu'a edi.Edition (lot 8) : la lettre
    IdClient int NULL CONSTRAINT FK_RelanceFacture_Client REFERENCES fac.Client (Id),
    EstAutreDestinataire bit NOT NULL CONSTRAINT DF_RelanceFacture_EstAutreDestinataire DEFAULT 0,          -- envoyee a un autre que le client facture
    IdDestinataire int NULL,                    -- INFO_DESTINATAIRE, jusqu'a sa table du domaine edi (lot 8)
    Civilite nvarchar(8) NULL,
    Nom nvarchar(255) NULL,
    Prenom nvarchar(255) NULL,
    Courriel nvarchar(512) NULL,
    NumeroFactureFrais nvarchar(25) NULL CONSTRAINT FK_RelanceFacture_FactureFrais REFERENCES fac.Facture (NumeroFacture),
    NumeroAvoir nvarchar(25) NULL CONSTRAINT FK_RelanceFacture_Avoir REFERENCES fac.Facture (NumeroFacture),
    AnnuleeLe datetime2(3) NULL,
    IdCompteAnnulation int NULL CONSTRAINT FK_RelanceFacture_CompteAnnulation REFERENCES soc.Compte (Id),
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_RelanceFacture_IdV2 ON fac.RelanceFacture (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_RelanceFacture_NumeroFacture ON fac.RelanceFacture (NumeroFacture, Niveau);
CREATE INDEX IX_RelanceFacture_IdClient ON fac.RelanceFacture (IdClient) WHERE IdClient IS NOT NULL;
CREATE INDEX IX_RelanceFacture_NumeroFactureFrais ON fac.RelanceFacture (NumeroFactureFrais) WHERE NumeroFactureFrais IS NOT NULL;
CREATE INDEX IX_RelanceFacture_NumeroAvoir ON fac.RelanceFacture (NumeroAvoir) WHERE NumeroAvoir IS NOT NULL;
CREATE INDEX IX_RelanceFacture_IdCompte ON fac.RelanceFacture (IdCompte) WHERE IdCompte IS NOT NULL;
CREATE INDEX IX_RelanceFacture_IdCompteAnnulation ON fac.RelanceFacture (IdCompteAnnulation) WHERE IdCompteAnnulation IS NOT NULL;

CREATE TABLE fac.FraisAFacturer (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_FraisAFacturer PRIMARY KEY,
    IdDemande int NOT NULL CONSTRAINT FK_FraisAFacturer_Demande REFERENCES rcs.Demande (Id),
    IdDossier int NULL CONSTRAINT FK_FraisAFacturer_Dossier REFERENCES rcs.Dossier (Id),
    IdExercice int NULL CONSTRAINT FK_FraisAFacturer_Exercice REFERENCES rcs.Exercice (Id),
    CodeProcessus nvarchar(40) NULL,
    Etat nvarchar(1) NULL CONSTRAINT CK_FraisAFacturer_Etat CHECK (Etat IN (N'N', N'O')),   -- O : un refus ; N : une reclamation
    ModeEnvoi nvarchar(4) NOT NULL,             -- LS (lettre simple), D (dematerialise)...
    NumeroFacture nvarchar(25) NULL CONSTRAINT FK_FraisAFacturer_Facture REFERENCES fac.Facture (NumeroFacture),   -- vide : reste a facturer
    CreeLe datetime2(3) NOT NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_FraisAFacturer_IdV2 ON fac.FraisAFacturer (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_FraisAFacturer_IdDemande ON fac.FraisAFacturer (IdDemande) INCLUDE (NumeroFacture, Etat);
CREATE INDEX IX_FraisAFacturer_IdDossier ON fac.FraisAFacturer (IdDossier) WHERE IdDossier IS NOT NULL;
CREATE INDEX IX_FraisAFacturer_IdExercice ON fac.FraisAFacturer (IdExercice) WHERE IdExercice IS NOT NULL;
CREATE INDEX IX_FraisAFacturer_NumeroFacture ON fac.FraisAFacturer (NumeroFacture) WHERE NumeroFacture IS NOT NULL;

CREATE TABLE fac.ReversementInpi (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ReversementInpi PRIMARY KEY,
    IdentifiantPaiement nvarchar(50) NOT NULL,
    IdEncaissement int NULL CONSTRAINT FK_ReversementInpi_Encaissement REFERENCES fac.Encaissement (Id),
    IdDemande int NULL CONSTRAINT FK_ReversementInpi_Demande REFERENCES rcs.Demande (Id),
    IdCompte int NULL CONSTRAINT FK_ReversementInpi_Compte REFERENCES soc.Compte (Id),
    CreeLe datetime2(3) NOT NULL,
    DateDebut datetime2(3) NOT NULL,            -- la periode que le fichier couvre
    DateFin datetime2(3) NOT NULL,
    ProduitLe datetime2(3) NULL,
    DateTransfert datetime2(3) NULL,
    NombreReversements int NULL,
    NombreVentilations int NULL,
    MontantValide decimal(19,4) NULL,
    MontantTotal decimal(19,4) NULL,
    MontantFrais decimal(19,4) NULL,
    MontantTvaFrais decimal(19,4) NULL,
    Etat nvarchar(2) NOT NULL,                  -- 1 : recu, 2 : traite
    TraiteLe datetime2(3) NULL,
    Commentaire nvarchar(1024) NULL,
    Fichier nvarchar(max) NOT NULL,             -- le fichier XML recu, tel quel
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ReversementInpi_IdV2 ON fac.ReversementInpi (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ReversementInpi_IdEncaissement ON fac.ReversementInpi (IdEncaissement) WHERE IdEncaissement IS NOT NULL;
CREATE INDEX IX_ReversementInpi_IdDemande ON fac.ReversementInpi (IdDemande) WHERE IdDemande IS NOT NULL;
CREATE INDEX IX_ReversementInpi_IdCompte ON fac.ReversementInpi (IdCompte) WHERE IdCompte IS NOT NULL;
GO
-- La somme dont une demande edite le recu (RCS-014). Une base deja importee recoit la cle sans relire ses lignes ; l'import suivant la rend fiable (comme FAC-005).
IF EXISTS (SELECT 1 FROM rcs.DemandeObjet WHERE IdEncaissement IS NOT NULL)
    ALTER TABLE rcs.DemandeObjet WITH NOCHECK ADD CONSTRAINT FK_DemandeObjet_Encaissement FOREIGN KEY (IdEncaissement) REFERENCES fac.Encaissement (Id);
ELSE
    ALTER TABLE rcs.DemandeObjet ADD CONSTRAINT FK_DemandeObjet_Encaissement FOREIGN KEY (IdEncaissement) REFERENCES fac.Encaissement (Id);
