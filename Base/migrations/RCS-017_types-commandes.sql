-- apres: RCS-016_reclamations
-- RCS-017 -- CE QU'UNE DEMANDE DEMANDE, ET QUI LA FAIT (lot 29 du plan-ed72ac5b, 29/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.6, explique dans guichet.md).
--     rcs.TypeDemande     ce que l'on peut demander au greffe, range par domaine, famille et activite (CATEGORIE)
--     rcs.TypeCommande    le document qu'un requerant commande (COMMANDE_TYPE)
--     rcs.Commande        un document commande au guichet, sur le site ou par une requisition (COMMANDE)
--     rcs.Demande         recoit son demandeur : le client, sa reference, la personne a qui l'adresser (EXPRIMER)
--     rcs.LienDemande     recoit les demandes qu'une autre entraine (INDUIRE) : Induite, plusieurs origines possibles

CREATE TABLE rcs.TypeDemande (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_TypeDemande PRIMARY KEY,
    Reference nvarchar(10) NOT NULL,            -- « IMMAT », « DCA ». PAS unique : AMITEL, EDIT_PRV et PREVENTION sont portees par deux ou trois types ; le plus ancien fait foi
    Niveau tinyint NOT NULL,
    IdDomaine int NULL CONSTRAINT FK_TypeDemande_Domaine REFERENCES rcs.TypeDemande (Id),
    IdFamille int NULL CONSTRAINT FK_TypeDemande_Famille REFERENCES rcs.TypeDemande (Id),
    IdActivite int NULL CONSTRAINT FK_TypeDemande_Activite REFERENCES rcs.TypeDemande (Id),
    CodeDateTravail nvarchar(10) NULL CONSTRAINT FK_TypeDemande_DateTravail REFERENCES ref.DateTravail (Code),
    Abrege nvarchar(10) NULL,
    Nom nvarchar(35) NULL,                      -- celui que le guichet propose a l'arrivee
    Libelle nvarchar(70) NULL,
    LibelleEcran nvarchar(35) NOT NULL,
    LibelleEdition nvarchar(70) NULL,
    FamilleDossier nvarchar(60) NULL,           -- le classement de ses documents dans la GED
    EstSaisieArrivee bit NOT NULL CONSTRAINT DF_TypeDemande_EstSaisieArrivee DEFAULT 0,         -- le guichet le propose a l'arrivee d'un pli
    EstRegistreArrivee bit NOT NULL CONSTRAINT DF_TypeDemande_EstRegistreArrivee DEFAULT 0,     -- il figure au registre des arrivees
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_TypeDemande_IdV2 ON rcs.TypeDemande (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_TypeDemande_Reference ON rcs.TypeDemande (Reference, Id) INCLUDE (IdActivite, IdFamille, IdDomaine);
CREATE INDEX IX_TypeDemande_IdDomaine ON rcs.TypeDemande (IdDomaine);
CREATE INDEX IX_TypeDemande_IdFamille ON rcs.TypeDemande (IdFamille);
CREATE INDEX IX_TypeDemande_IdActivite ON rcs.TypeDemande (IdActivite);
CREATE INDEX IX_TypeDemande_CodeDateTravail ON rcs.TypeDemande (CodeDateTravail);

CREATE TABLE rcs.TypeCommande (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_TypeCommande PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeCommande_EstActif DEFAULT 1
);

CREATE TABLE rcs.Commande (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Commande PRIMARY KEY,
    IdDemande int NULL CONSTRAINT FK_Commande_Demande REFERENCES rcs.Demande (Id),              -- NULL : RIG v2 a efface la demande et garde la commande (1 389)
    TypeCommande nvarchar(10) NULL CONSTRAINT FK_Commande_TypeCommande REFERENCES rcs.TypeCommande (Code),
    Quantite int NULL,
    CommandeeLe datetime2(3) NOT NULL CONSTRAINT DF_Commande_CommandeeLe DEFAULT SYSDATETIME(),
    IdDossier int NULL CONSTRAINT FK_Commande_Dossier REFERENCES rcs.Dossier (Id),              -- du registre, ou d'un non-inscrit (Genre) ; NULL : ne vise personne, ou une fiche effacee
    EstAuGuichet bit NOT NULL CONSTRAINT DF_Commande_EstAuGuichet DEFAULT 0,
    Provenance nvarchar(10) NULL,               -- le programme qui l'a passee (« REQUI », « ASTRA »...)
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Commande_IdV2 ON rcs.Commande (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Commande_IdDemande ON rcs.Commande (IdDemande, Id) INCLUDE (TypeCommande, Quantite);
CREATE INDEX IX_Commande_TypeCommande ON rcs.Commande (TypeCommande);
CREATE INDEX IX_Commande_IdDossier ON rcs.Commande (IdDossier);

-- ---------------------------------------------------------------------------------------------------- Le demandeur
-- Un seul par demande dans RIG v2 (1 513 145 lignes d'EXPRIMER, une par demande) : il est sur la demande. Son nom et son adresse, saisis avant 2003, restent dans l'archive.
ALTER TABLE rcs.Demande ADD
    IdClient int NULL,                          -- vise v2.CLIENT, jusqu'a fac.Client (lot 23)
    ReferenceClient nvarchar(100) NULL,         -- sa reference a lui, reprise sur ses courriers
    AttentionClient nvarchar(100) NULL;         -- « a l'attention de »
GO
CREATE INDEX IX_Demande_IdClient ON rcs.Demande (IdClient) WHERE IdClient IS NOT NULL;

-- Le type de la demande etait son numero de RIG v2, qui est le sien ici. Une base deja importee recoit la cle sans relire ses lignes : les types n'arrivent qu'a l'import suivant, qui la rend
-- fiable (MoteurImport.FiabiliserClesAsync).
IF EXISTS (SELECT 1 FROM rcs.Demande WHERE IdTypeDemande IS NOT NULL)
    ALTER TABLE rcs.Demande WITH NOCHECK ADD CONSTRAINT FK_Demande_TypeDemande FOREIGN KEY (IdTypeDemande) REFERENCES rcs.TypeDemande (Id);
ELSE
    ALTER TABLE rcs.Demande ADD CONSTRAINT FK_Demande_TypeDemande FOREIGN KEY (IdTypeDemande) REFERENCES rcs.TypeDemande (Id);

-- ---------------------------------------------------------------------------------------------------- Une demande et une autre
-- Une demande n'a qu'une mere et qu'une bloquante, mais plusieurs demandes peuvent en entrainer une meme (783).
ALTER TABLE rcs.LienDemande DROP CONSTRAINT UQ_LienDemande_Nature;
ALTER TABLE rcs.LienDemande DROP CONSTRAINT CK_LienDemande_Nature;
ALTER TABLE rcs.LienDemande ADD
    CONSTRAINT CK_LienDemande_Nature CHECK (Nature IN (N'Fille', N'Bloquante', N'Induite')),
    CONSTRAINT UQ_LienDemande_Origine UNIQUE (IdDemande, Nature, IdDemandeOrigine);
CREATE UNIQUE INDEX UX_LienDemande_Nature ON rcs.LienDemande (IdDemande, Nature) INCLUDE (IdDemandeOrigine) WHERE Nature IN (N'Fille', N'Bloquante');
GO

-- La vue de RCS-014, avec le demandeur.
ALTER VIEW rcs.DemandeLiee AS
SELECT d.Id, d.NumeroDemande, d.IdArrivee, d.IdAffaire, d.IdTypeDemande, d.CodeFonction, d.Etat, d.EstEnCours, d.EstBloquee, d.MotifBlocage, d.Nom, d.NumeroIndicatif, d.Numeros, d.NumeroLiaison, d.Libelle, d.LibelleEcran, d.IdCompte, d.NomAgent, d.IdClientExpedition, d.IdClient, d.ReferenceClient, d.AttentionClient, d.EstArriveeSaisie, d.EstEditee, d.EstFacturee, d.Parametre, d.SaisieInterrompue, d.CreeLe, d.ModifieeLe, d.ValideeLe,
       dos.IdDossier, nin.IdDossier AS IdNonInscrit, act.IdAction, ac2.IdAction AS IdActionSecondaire, sur.IdSurete, fmt.IdFormaliteSurete, cas.IdDemandeCasier, ent.IdIdentite AS IdEntreprise,
       vis.IdDemandeVisee, mer.IdDemandeOrigine AS IdDemandeMere, blo.IdDemandeOrigine AS IdDemandeBloquante
FROM rcs.Demande AS d
LEFT JOIN rcs.DemandeObjet AS dos ON dos.IdDemande = d.Id AND dos.Nature = N'Dossier' AND dos.Role = N'Principal'
LEFT JOIN rcs.DemandeObjet AS nin ON nin.IdDemande = d.Id AND nin.Nature = N'NonInscrit' AND nin.Role = N'Principal'
LEFT JOIN rcs.DemandeObjet AS act ON act.IdDemande = d.Id AND act.Nature = N'Action' AND act.Role = N'Principal'
LEFT JOIN rcs.DemandeObjet AS ac2 ON ac2.IdDemande = d.Id AND ac2.Nature = N'Action' AND ac2.Role = N'Secondaire'
LEFT JOIN rcs.DemandeObjet AS sur ON sur.IdDemande = d.Id AND sur.Nature = N'Surete' AND sur.Role = N'Principal'
LEFT JOIN rcs.DemandeObjet AS fmt ON fmt.IdDemande = d.Id AND fmt.Nature = N'FormaliteSurete' AND fmt.Role = N'Principal'
LEFT JOIN rcs.DemandeObjet AS cas ON cas.IdDemande = d.Id AND cas.Nature = N'DemandeCasier' AND cas.Role = N'Principal'
LEFT JOIN rcs.DemandeObjet AS ent ON ent.IdDemande = d.Id AND ent.Nature = N'Entreprise' AND ent.Role = N'Principal'
LEFT JOIN rcs.DemandeObjet AS vis ON vis.IdDemande = d.Id AND vis.Nature = N'Demande' AND vis.Role = N'Principal'
LEFT JOIN rcs.LienDemande AS mer ON mer.IdDemande = d.Id AND mer.Nature = N'Fille'
LEFT JOIN rcs.LienDemande AS blo ON blo.IdDemande = d.Id AND blo.Nature = N'Bloquante';
