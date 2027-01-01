-- EDI-027 : LES ANNONCES LEGALES, AU BODACC ET DANS LES JOURNAUX, ET CE QUE LES PARTENAIRES EN ACCUSENT (lot 24 du plan-ed72ac5b, 01/01/2027 ; docs/reconstruction/modele-v3/echanges.md § 4, modele-cible.md § 4.14).
-- apres: EDI-900, EDI-115, EDI-026, RCS-017
--
--     edi.JournalAnnonces       un journal habilite a recevoir les annonces legales
--     edi.CategorieAnnonce      ce qu'une annonce du registre raconte : immatriculation, vente, depot des comptes...
--     edi.MotifRejetAnnonce     pourquoi le BODACC rejette une annonce
--     edi.ZoneRectifiee         la partie d'une annonce qu'un rectificatif corrige
--     edi.TypeAnnonce           un type d'annonce, au BODACC ou dans un journal : son tarif, son texte
--     edi.Bordereau             un envoi groupe d'annonces
--     edi.Annonce               une annonce
--     edi.AnnonceContenu        ce que l'annonce dit de la societe, fige
--     edi.AnnoncePersonne       une personne que l'annonce nomme, figee
--     edi.RectificatifAnnonce   un bloc corrige d'une annonce deja envoyee
--     edi.PaiementAnnonce       le paiement d'une facture du BODACC
--     edi.Transmission          l'envoi d'un acte, d'une inscription ou d'une annonce a un partenaire, et sa reponse
--
-- RIG v2 avait deux jeux de tables pour le meme objet : BODACC et BORDEREAU, PUBLICITE et BORDEREAU_JAL. Une seule table ici, Support dit laquelle. Une annonce du BODACC garde son numero ;
-- celle d'un journal en prend un neuf (les deux suites se croisaient), le sien reste dans IdV2.

-- ------------------------------------------------------------------------------------------------------------ LES LISTES

CREATE TABLE edi.JournalAnnonces (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_JournalAnnonces PRIMARY KEY,
    Libelle nvarchar(200) NOT NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_JournalAnnonces_EstActif DEFAULT 1
);

CREATE TABLE edi.CategorieAnnonce (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_CategorieAnnonce PRIMARY KEY,
    Libelle nvarchar(200) NOT NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    TypeCategorie nvarchar(1) NULL,             -- C creation, V vente, M modification, D depot des comptes, R radiation
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_CategorieAnnonce_EstActif DEFAULT 1
);

CREATE TABLE edi.MotifRejetAnnonce (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_MotifRejetAnnonce PRIMARY KEY,
    Libelle nvarchar(200) NOT NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_MotifRejetAnnonce_EstActif DEFAULT 1
);

CREATE TABLE edi.ZoneRectifiee (
    Code nvarchar(32) NOT NULL CONSTRAINT PK_ZoneRectifiee PRIMARY KEY,
    Libelle nvarchar(200) NOT NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_ZoneRectifiee_EstActif DEFAULT 1
);

CREATE TABLE edi.TypeAnnonce (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_TypeAnnonce PRIMARY KEY,
    Support nvarchar(7) NOT NULL CONSTRAINT CK_TypeAnnonce_Support CHECK (Support IN (N'Bodacc', N'Journal')),
    Code nvarchar(5) NOT NULL,
    Libelle nvarchar(200) NOT NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeAnnonce_EstActif DEFAULT 1,
    CodeIso nvarchar(20) NULL,                  -- le code que le fichier du BODACC porte
    TypeParution nvarchar(1) NULL,
    NumeroBodacc nvarchar(2) NULL,
    Rubrique nvarchar(2) NULL,
    CodeTarif nvarchar(10) NULL,                -- fac.TarifBodacc
    CodeTarifPrecedent nvarchar(10) NULL,
    Domaine nvarchar(3) NULL,                   -- JUD : judiciaire ; RCS : registre
    FamilleJugement nvarchar(50) NULL,          -- leur libelle chez le partenaire : edi.EquivalenceCode
    NatureJugement nvarchar(50) NULL,
    TexteJugement nvarchar(max) NULL,           -- le texte a trous de l'annonce
    EstPourPersonnePhysique bit NOT NULL CONSTRAINT DF_TypeAnnonce_EstPourPersonnePhysique DEFAULT 0,
    EstPourPersonneMorale bit NOT NULL CONSTRAINT DF_TypeAnnonce_EstPourPersonneMorale DEFAULT 0,
    TypeBordereau nvarchar(3) NULL,             -- le bordereau du registre qui l'emporte : AP, AU, ANU, B, BR, C
    TableV2 nvarchar(128) NULL,
    IdV2 nvarchar(50) NULL,
    CONSTRAINT UQ_TypeAnnonce_Code UNIQUE (Support, Code)
);
CREATE UNIQUE INDEX UX_TypeAnnonce_IdV2 ON edi.TypeAnnonce (TableV2, IdV2) WHERE IdV2 IS NOT NULL;

-- ------------------------------------------------------------------------------------------------------------ L'ENVOI GROUPE

CREATE TABLE edi.Bordereau (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Bordereau PRIMARY KEY,
    Support nvarchar(7) NOT NULL CONSTRAINT CK_Bordereau_Support CHECK (Support IN (N'Bodacc', N'Journal')) CONSTRAINT DF_Bordereau_Support DEFAULT N'Bodacc',
    Numero nvarchar(16) NOT NULL,
    TypeBordereau nvarchar(16) NULL,            -- au BODACC : A, B, C, A_PCL, AU, ANU...
    IdDemande int NULL CONSTRAINT FK_Bordereau_Demande REFERENCES rcs.Demande (Id),
    NombreAnnonces int NULL,
    ModeSelection nvarchar(10) NULL,            -- D : par date ; N : par numero de demande
    BorneDebut nvarchar(24) NULL,               -- une date jj/mm/aaaa, ou un numero
    BorneFin nvarchar(24) NULL,
    Destinataire nvarchar(35) NULL,             -- le journal (v2.DESTINATAIRE_INSTITUTIONNEL)
    CreeLe datetime2(3) NULL,
    Etat nvarchar(2) NULL CONSTRAINT CK_Bordereau_Etat CHECK (Etat IN (N'1', N'2', N'3', N'9', N'1Z', N'2Z', N'3Z')),               -- 1 en attente, 2 a envoyer, 3 envoye ; Z : en erreur ; 9 : une ligne de 2009, sans libelle dans RIG v2
    EtatXml nvarchar(2) NULL CONSTRAINT CK_Bordereau_EtatXml CHECK (EtatXml IN (N'1', N'2', N'3', N'1Z', N'2Z', N'3Z')),           -- 1 a controler, 2 a envoyer, 3 envoye ; Z : en erreur
    DonneesXml nvarchar(max) NULL,              -- les avis du bordereau
    XmlCreeLe datetime2(3) NULL,
    DonneesTexte nvarchar(max) NULL,            -- le fichier d'avant le XML
    TransmisLe datetime2(3) NULL,
    IdFluxSortant int NULL,                     -- le flux de la base commune (edi.FluxSortant)
    TableV2 nvarchar(128) NULL,
    IdV2 nvarchar(50) NULL,
    CONSTRAINT UQ_Bordereau_Numero UNIQUE (Support, Numero)
);
CREATE UNIQUE INDEX UX_Bordereau_IdV2 ON edi.Bordereau (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Bordereau_IdDemande ON edi.Bordereau (IdDemande) WHERE IdDemande IS NOT NULL;
CREATE INDEX IX_Bordereau_EtatXml ON edi.Bordereau (Support, EtatXml, TypeBordereau) INCLUDE (IdFluxSortant);

-- ------------------------------------------------------------------------------------------------------------ L'ANNONCE

CREATE TABLE edi.Annonce (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Annonce PRIMARY KEY,
    Support nvarchar(7) NOT NULL CONSTRAINT CK_Annonce_Support CHECK (Support IN (N'Bodacc', N'Journal')) CONSTRAINT DF_Annonce_Support DEFAULT N'Bodacc',
    TypeAnnonce nvarchar(5) NULL,
    NatureAnnonce nvarchar(1) NULL CONSTRAINT CK_Annonce_NatureAnnonce CHECK (NatureAnnonce IN (N'C', N'M', N'S')),       -- creation, modification (rectificatif), suppression (annulation)
    Etat nvarchar(2) NULL,
    IdEvenement int NULL CONSTRAINT FK_Annonce_Evenement REFERENCES pcol.Evenement (Id),                                     -- judiciaire ; une annonce du registre est nommee par rcs.Action
    IdAnnoncePrecedente int NULL CONSTRAINT FK_Annonce_Precedente REFERENCES edi.Annonce (Id),                               -- celle qu'elle rectifie ou annule
    IdAvisPrealable int NULL CONSTRAINT FK_Annonce_AvisPrealable REFERENCES edi.Annonce (Id),
    IdBordereau int NULL CONSTRAINT FK_Annonce_Bordereau REFERENCES edi.Bordereau (Id),
    NumeroBordereau nvarchar(10) NULL,          -- ENV_MANUEL : partie sans bordereau
    NumeroOrdre int NULL,
    EstAvisPrealable bit NOT NULL CONSTRAINT DF_Annonce_EstAvisPrealable DEFAULT 0,
    EstAvisSurNonInscrit bit NOT NULL CONSTRAINT DF_Annonce_EstAvisSurNonInscrit DEFAULT 0,
    NumeroAvisPrealable nvarchar(11) NULL,
    IdentifiantClient nvarchar(50) NULL,        -- le numero de l'annonce chez le partenaire
    IdentifiantReemission nvarchar(50) NULL,
    Texte nvarchar(max) NULL,
    DateLibre date NULL,                        -- saisies dans le texte a trous
    TexteLibre nvarchar(150) NULL,
    FluxXml nvarchar(max) NULL,
    EtatXml nvarchar(2) NULL CONSTRAINT CK_Annonce_EtatXml CHECK (EtatXml IN (N'1', N'2')),                                  -- 1 a envoyer, 2 envoye
    XmlCreeLe datetime2(3) NULL,
    BlocElectronique nvarchar(max) NULL,        -- le seul texte d'une annonce d'avant le XML
    BlocPapier nvarchar(max) NULL,
    GuidDocument nvarchar(36) NULL,             -- le code-barre de sa piece
    EnvoyeeLe datetime2(3) NULL,
    TeletransmiseLe datetime2(3) NULL,
    EstElectronique bit NOT NULL CONSTRAINT DF_Annonce_EstElectronique DEFAULT 0,
    Journal nvarchar(35) NULL,                  -- le journal destinataire (v2.DESTINATAIRE_INSTITUTIONNEL)
    JournalSaisi nvarchar(70) NULL,             -- son nom, quand l'agent l'a tape
    EstExterieure bit NOT NULL CONSTRAINT DF_Annonce_EstExterieure DEFAULT 0,                                                -- publiee hors du ressort
    EstGreffeExterieur bit NOT NULL CONSTRAINT DF_Annonce_EstGreffeExterieur DEFAULT 0,                                      -- par un autre greffe
    CodeGreffe nvarchar(4) NULL,                -- cet autre greffe
    DocumentEnvoi nvarchar(100) NULL,
    DatePublication datetime2(3) NULL,
    NumeroParution nvarchar(20) NULL,
    NumeroAnnonce int NULL,                     -- dans la parution
    Url nvarchar(max) NULL,
    MotifRejet1 nvarchar(255) NULL,
    MotifRejet2 nvarchar(255) NULL,
    Commentaire nvarchar(255) NULL,
    Observation nvarchar(max) NULL,
    ControleQualite nvarchar(255) NULL,
    EstControleVerifie bit NOT NULL CONSTRAINT DF_Annonce_EstControleVerifie DEFAULT 0,
    Cout decimal(19, 4) NULL,
    Monnaie nvarchar(3) NULL,
    CodeTarif nvarchar(10) NULL,
    NumeroFacture nvarchar(20) NULL,
    DateFacture date NULL,
    MontantFacture decimal(19, 4) NULL,
    DeviseFacture nvarchar(3) NULL,
    CodeEvenementSuppression nvarchar(10) NULL, -- l'evenement qui annule l'annonce
    DateEvenementSuppression date NULL,
    SecondType nvarchar(5) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 nvarchar(50) NULL,
    CONSTRAINT FK_Annonce_TypeAnnonce FOREIGN KEY (Support, TypeAnnonce) REFERENCES edi.TypeAnnonce (Support, Code),
    -- Au BODACC : 1 a envoyer, 2 envoyee, 3 rectificatif (rejet) a envoyer, 4 envoye, 5 publiee, a verifier, 6 verifiee, 7 suspendue (siren), 8 a envoyer apres suspension, 9 rejetee, 10 rectifiee, a verifier,
    -- 11 annulation a envoyer, 12 suspendue (avis prealable), 13 prepare, 14 suspendue par le greffe, 99 en erreur. Dans un journal : 1 a envoyer, 2 envoyee, 5 publiee, a verifier, 6 verifiee.
    CONSTRAINT CK_Annonce_Etat CHECK (Support = N'Bodacc' AND Etat IN (N'1', N'2', N'3', N'4', N'5', N'6', N'7', N'8', N'9', N'10', N'11', N'12', N'13', N'14', N'99') OR Support = N'Journal' AND Etat IN (N'1', N'2', N'5', N'6'))
);
CREATE UNIQUE INDEX UX_Annonce_IdV2 ON edi.Annonce (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Annonce_IdEvenement ON edi.Annonce (IdEvenement) WHERE IdEvenement IS NOT NULL;
CREATE INDEX IX_Annonce_IdAnnoncePrecedente ON edi.Annonce (IdAnnoncePrecedente) WHERE IdAnnoncePrecedente IS NOT NULL;
CREATE INDEX IX_Annonce_IdAvisPrealable ON edi.Annonce (IdAvisPrealable) WHERE IdAvisPrealable IS NOT NULL;
CREATE INDEX IX_Annonce_IdBordereau ON edi.Annonce (IdBordereau) WHERE IdBordereau IS NOT NULL;
CREATE INDEX IX_Annonce_NumeroBordereau ON edi.Annonce (NumeroBordereau) WHERE NumeroBordereau IS NOT NULL;
CREATE INDEX IX_Annonce_IdentifiantClient ON edi.Annonce (IdentifiantClient) WHERE IdentifiantClient IS NOT NULL;
CREATE INDEX IX_Annonce_GuidDocument ON edi.Annonce (GuidDocument) WHERE GuidDocument IS NOT NULL;
CREATE INDEX IX_Annonce_NumeroFacture ON edi.Annonce (NumeroFacture) INCLUDE (MontantFacture, DateFacture) WHERE NumeroFacture IS NOT NULL;
CREATE INDEX IX_Annonce_TypeAnnonce ON edi.Annonce (Support, TypeAnnonce);
CREATE INDEX IX_Annonce_Etat ON edi.Annonce (Support, Etat) INCLUDE (TypeAnnonce, IdEvenement, EnvoyeeLe);
CREATE INDEX IX_Annonce_DatePublication ON edi.Annonce (DatePublication) WHERE DatePublication IS NOT NULL;

CREATE TABLE edi.AnnonceContenu (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_AnnonceContenu PRIMARY KEY,
    IdAnnonce int NOT NULL CONSTRAINT FK_AnnonceContenu_Annonce REFERENCES edi.Annonce (Id) CONSTRAINT UQ_AnnonceContenu_Annonce UNIQUE,
    StatutRcs nvarchar(1) NULL,
    Denomination nvarchar(200) NULL,            -- l'identite telle que l'annonce l'imprime : elle ne suit pas la societe
    FormeJuridique nvarchar(10) NULL,
    MontantCapital decimal(19, 4) NULL,
    Monnaie nvarchar(3) NULL,
    EstCapitalVariable bit NOT NULL CONSTRAINT DF_AnnonceContenu_EstCapitalVariable DEFAULT 0,
    NomCommercial nvarchar(2048) NULL,
    Sigle nvarchar(128) NULL,
    Activite nvarchar(max) NULL,
    IdAdresseSiege int NULL CONSTRAINT FK_AnnonceContenu_AdresseSiege REFERENCES rcs.Adresse (Id),
    IdAdresseEtablissement int NULL CONSTRAINT FK_AnnonceContenu_AdresseEtablissement REFERENCES rcs.Adresse (Id),
    IdAdresseCedant int NULL CONSTRAINT FK_AnnonceContenu_AdresseCedant REFERENCES rcs.Adresse (Id),
    TypeAdresse nvarchar(50) NULL,
    NomPatronymique nvarchar(70) NULL,
    Prenoms nvarchar(62) NULL,
    NomUsage nvarchar(70) NULL,
    Pseudonyme nvarchar(35) NULL,
    Descriptif nvarchar(max) NULL,
    CategorieAnnonce nvarchar(5) NULL CONSTRAINT FK_AnnonceContenu_Categorie REFERENCES edi.CategorieAnnonce (Code),
    TypeFormalite nvarchar(3) NULL,
    DateEffet date NULL,
    DateDebutActivite date NULL,
    EstRadiation bit NOT NULL CONSTRAINT DF_AnnonceContenu_EstRadiation DEFAULT 0,
    DateCessationActivite date NULL,
    DateCloture date NULL,
    TitreJournal nvarchar(70) NULL,
    DateJournal date NULL,
    OrigineFonds nvarchar(128) NULL,
    Oppositions nvarchar(512) NULL,
    DeclarationCreances nvarchar(128) NULL,
    CodeGreffe nvarchar(4) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_AnnonceContenu_IdV2 ON edi.AnnonceContenu (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_AnnonceContenu_IdAdresseSiege ON edi.AnnonceContenu (IdAdresseSiege) WHERE IdAdresseSiege IS NOT NULL;
CREATE INDEX IX_AnnonceContenu_IdAdresseEtablissement ON edi.AnnonceContenu (IdAdresseEtablissement) WHERE IdAdresseEtablissement IS NOT NULL;
CREATE INDEX IX_AnnonceContenu_IdAdresseCedant ON edi.AnnonceContenu (IdAdresseCedant) WHERE IdAdresseCedant IS NOT NULL;
CREATE INDEX IX_AnnonceContenu_CategorieAnnonce ON edi.AnnonceContenu (CategorieAnnonce) WHERE CategorieAnnonce IS NOT NULL;

CREATE TABLE edi.AnnoncePersonne (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_AnnoncePersonne PRIMARY KEY,
    IdAnnonceContenu int NOT NULL CONSTRAINT FK_AnnoncePersonne_Contenu REFERENCES edi.AnnonceContenu (Id),
    Role nvarchar(4) NOT NULL CONSTRAINT CK_AnnoncePersonne_Role CHECK (Role IN (N'DIRI', N'PE', N'PPRO', N'ACQ')),       -- dirigeant, precedent exploitant, precedent proprietaire, acquereur
    Administration nvarchar(max) NULL,          -- la phrase de l'annonce sur les dirigeants
    Siren nvarchar(9) NULL,
    CodeGreffe nvarchar(4) NULL,
    NumeroGestion nvarchar(11) NULL,
    StatutRcs nvarchar(1) NULL,
    EstNonInscrite bit NOT NULL CONSTRAINT DF_AnnoncePersonne_EstNonInscrite DEFAULT 0,
    EstPersonneMorale bit NOT NULL CONSTRAINT DF_AnnoncePersonne_EstPersonneMorale DEFAULT 0,
    Denomination nvarchar(250) NULL,
    NomPatronymique nvarchar(70) NULL,
    Prenoms nvarchar(62) NULL,
    NomUsage nvarchar(70) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_AnnoncePersonne_IdV2 ON edi.AnnoncePersonne (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_AnnoncePersonne_IdAnnonceContenu ON edi.AnnoncePersonne (IdAnnonceContenu);

CREATE TABLE edi.RectificatifAnnonce (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_RectificatifAnnonce PRIMARY KEY,
    IdAnnonce int NOT NULL CONSTRAINT FK_RectificatifAnnonce_Annonce REFERENCES edi.Annonce (Id),
    Ordre int NULL,
    ZoneRectifiee nvarchar(32) NULL CONSTRAINT FK_RectificatifAnnonce_Zone REFERENCES edi.ZoneRectifiee (Code),
    RattacheA nvarchar(32) NULL,
    ZonePubliee nvarchar(32) NULL,
    BlocElectronique nvarchar(max) NULL,
    BlocPapier nvarchar(max) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_RectificatifAnnonce_IdV2 ON edi.RectificatifAnnonce (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_RectificatifAnnonce_IdAnnonce ON edi.RectificatifAnnonce (IdAnnonce, Ordre);
CREATE INDEX IX_RectificatifAnnonce_ZoneRectifiee ON edi.RectificatifAnnonce (ZoneRectifiee) WHERE ZoneRectifiee IS NOT NULL;

CREATE TABLE edi.PaiementAnnonce (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PaiementAnnonce PRIMARY KEY,
    NumeroFactureBodacc nvarchar(9) NOT NULL,
    PayeLe date NOT NULL,
    NumeroTitre nvarchar(32) NULL,
    Montant decimal(19, 4) NULL,
    NumeroPiece int NULL,                       -- l'ecriture comptable du paiement
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_PaiementAnnonce_IdV2 ON edi.PaiementAnnonce (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_PaiementAnnonce_Facture ON edi.PaiementAnnonce (NumeroFactureBodacc);
CREATE INDEX IX_PaiementAnnonce_NumeroPiece ON edi.PaiementAnnonce (NumeroPiece) WHERE NumeroPiece IS NOT NULL;

-- ------------------------------------------------------------------------------------------------------------ L'ENVOI A UN PARTENAIRE

CREATE TABLE edi.Transmission (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Transmission PRIMARY KEY,
    Partenaire nvarchar(10) NOT NULL CONSTRAINT CK_Transmission_Partenaire CHECK (Partenaire IN (N'Inpi', N'Infogreffe')),
    IdActeDepose int NULL CONSTRAINT FK_Transmission_ActeDepose REFERENCES rcs.ActeDepose (Id),
    IdInscriptionRegistre int NULL CONSTRAINT FK_Transmission_InscriptionRegistre REFERENCES rcs.InscriptionRegistre (Id),
    IdAnnonce int NULL CONSTRAINT FK_Transmission_Annonce REFERENCES edi.Annonce (Id),
    EstDerniere bit NOT NULL CONSTRAINT DF_Transmission_EstDerniere DEFAULT 1,
    Etat nvarchar(9) NOT NULL CONSTRAINT CK_Transmission_Etat CHECK (Etat IN (N'SansObjet', N'AEnvoyer', N'Envoyee', N'Acceptee', N'Rejetee', N'EnErreur')),
    EnvoyeeLe datetime2(3) NULL,
    AccuseeLe datetime2(3) NULL,                -- la plateforme a le fichier
    ControleeLe datetime2(3) NULL,              -- elle l'a controle
    RemiseLe datetime2(3) NULL,                 -- elle l'a remis au partenaire
    RecueLe datetime2(3) NULL,                  -- il l'a recu
    AccepteeLe datetime2(3) NULL,
    RejeteeLe datetime2(3) NULL,
    MotifRejet nvarchar(max) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 nvarchar(50) NULL,
    CONSTRAINT CK_Transmission_UnSeulObjet CHECK (CASE WHEN IdActeDepose IS NULL THEN 0 ELSE 1 END + CASE WHEN IdInscriptionRegistre IS NULL THEN 0 ELSE 1 END + CASE WHEN IdAnnonce IS NULL THEN 0 ELSE 1 END BETWEEN CASE WHEN IdV2 IS NULL THEN 1 ELSE 0 END AND 1)   -- un envoi repris peut avoir perdu son objet, supprime depuis par RIG v2
);
CREATE UNIQUE INDEX UX_Transmission_IdV2 ON edi.Transmission (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Transmission_IdActeDepose ON edi.Transmission (IdActeDepose) WHERE IdActeDepose IS NOT NULL;
CREATE INDEX IX_Transmission_IdInscriptionRegistre ON edi.Transmission (IdInscriptionRegistre) WHERE IdInscriptionRegistre IS NOT NULL;
CREATE INDEX IX_Transmission_IdAnnonce ON edi.Transmission (IdAnnonce) WHERE IdAnnonce IS NOT NULL;

-- ------------------------------------------------------------------------------------------------------------ CE QUI LES NOMME

-- Une base deja importee cite des journaux que la liste n'a pas encore : l'import suivant la remplit et rend la cle fiable (comme EDI-026).
IF EXISTS (SELECT 1 FROM rcs.DossierMorale WHERE JournalAnnonces IS NOT NULL)
    ALTER TABLE rcs.DossierMorale WITH NOCHECK ADD CONSTRAINT FK_DossierMorale_JournalAnnonces FOREIGN KEY (JournalAnnonces) REFERENCES edi.JournalAnnonces (Code);
ELSE
    ALTER TABLE rcs.DossierMorale ADD CONSTRAINT FK_DossierMorale_JournalAnnonces FOREIGN KEY (JournalAnnonces) REFERENCES edi.JournalAnnonces (Code);
IF EXISTS (SELECT 1 FROM rcs.OrigineFonds WHERE JournalAnnonces IS NOT NULL)
    ALTER TABLE rcs.OrigineFonds WITH NOCHECK ADD CONSTRAINT FK_OrigineFonds_JournalAnnonces FOREIGN KEY (JournalAnnonces) REFERENCES edi.JournalAnnonces (Code);
ELSE
    ALTER TABLE rcs.OrigineFonds ADD CONSTRAINT FK_OrigineFonds_JournalAnnonces FOREIGN KEY (JournalAnnonces) REFERENCES edi.JournalAnnonces (Code);

-- L'annonce d'un journal prend un numero neuf : l'objet d'une demande qui la nomme par l'ancien repart de l'import, qui le traduit.
IF OBJECT_ID(N'imp.Correspondance') IS NOT NULL
    EXEC (N'DELETE c FROM imp.Correspondance AS c WHERE c.TableV3 = N''rcs.DemandeObjet'' AND EXISTS (SELECT 1 FROM rcs.DemandeObjet AS o WHERE o.Id = c.IdV3 AND o.IdAnnonceJournal IS NOT NULL);');
DELETE FROM rcs.DemandeObjet WHERE IdAnnonceJournal IS NOT NULL;
-- Une base deja importee recoit ces cles sans relire ses lignes : les annonces n'arrivent qu'a l'import suivant, qui les rend fiables (MoteurImport.FiabiliserClesAsync).
IF EXISTS (SELECT 1 FROM rcs.Action WHERE IdAnnonceBodacc IS NOT NULL)
    ALTER TABLE rcs.Action WITH NOCHECK ADD CONSTRAINT FK_Action_AnnonceBodacc FOREIGN KEY (IdAnnonceBodacc) REFERENCES edi.Annonce (Id);
ELSE
    ALTER TABLE rcs.Action ADD CONSTRAINT FK_Action_AnnonceBodacc FOREIGN KEY (IdAnnonceBodacc) REFERENCES edi.Annonce (Id);
IF EXISTS (SELECT 1 FROM rcs.DemandeObjet WHERE IdAnnonceBodacc IS NOT NULL)
    ALTER TABLE rcs.DemandeObjet WITH NOCHECK ADD CONSTRAINT FK_DemandeObjet_AnnonceBodacc FOREIGN KEY (IdAnnonceBodacc) REFERENCES edi.Annonce (Id);
ELSE
    ALTER TABLE rcs.DemandeObjet ADD CONSTRAINT FK_DemandeObjet_AnnonceBodacc FOREIGN KEY (IdAnnonceBodacc) REFERENCES edi.Annonce (Id);
ALTER TABLE rcs.DemandeObjet ADD CONSTRAINT FK_DemandeObjet_AnnonceJournal FOREIGN KEY (IdAnnonceJournal) REFERENCES edi.Annonce (Id);

-- Le libelle d'une nature de jugement va jusqu'a 120 caracteres.
ALTER TABLE edi.EquivalenceCode ALTER COLUMN CodePartenaire nvarchar(200) NOT NULL;
CREATE INDEX IX_DossierMorale_JournalAnnonces ON rcs.DossierMorale (JournalAnnonces) WHERE JournalAnnonces IS NOT NULL;
CREATE INDEX IX_OrigineFonds_JournalAnnonces ON rcs.OrigineFonds (JournalAnnonces) WHERE JournalAnnonces IS NOT NULL;
