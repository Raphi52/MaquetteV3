-- apres: RCS-013_suretes, SOC-001_comptes, TRA-900_regles-modele
-- RCS-014 -- LES DEMANDES DU GUICHET (lot 19 du plan-ed72ac5b, 25/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.6, explique dans guichet.md).
--   RIG v2 dit ce qu'une demande concerne a trois endroits : sept colonnes de DEMANDE, dont une (DMND_ID_AUTRE) vise une table differente selon le type de demande, et trois millions de couples
--   code/valeur EN TEXTE dans DOSSIER_DEMANDE (« 2J », « 158204 » : l'instance 158204). Rien n'y verifie que l'objet existe. Ici :
--     rcs.Demande          la demande : son numero, son etat (dix etats, un CHECK), qui, quand
--     rcs.DemandeObjet     UNE chose que la demande concerne : une colonne par sorte d'objet, une seule remplie, une vraie cle des que sa table existe
--     rcs.LienDemande      une demande nee d'une autre, ou bloquee par elle (DMND_ID_DMND_MERE, DMND_ID_DMND_INHIBITRICE)
--     rcs.ModeArrivee      par quel moyen une arrivee est venue (MODE_ARRIVEE)
--   LIRE une demande avec ce qu'elle concerne : la vue rcs.DemandeLiee, une ligne par demande. ECRIRE un objet ou un lien : Serveur/Socle/EcransGeneres/DemandesRcs.cs, jamais la vue.
--   L'affaire, l'arrivee, le type de demande, le demandeur et les passages des agents suivent au lot 29.

CREATE TABLE rcs.ModeArrivee (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_ModeArrivee PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_ModeArrivee_EstActif DEFAULT 1,
    CodeInfogreffe nvarchar(15) NULL            -- le meme moyen, tel que le Kbis XML l'ecrit a Infogreffe (P, I)
);

-- ---------------------------------------------------------------------------------------------------- La demande
CREATE TABLE rcs.Demande (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Demande PRIMARY KEY,
    NumeroDemande nvarchar(11) NOT NULL,        -- « D2636000123 ». PAS unique : 584 numeros de RIG v2 sont portes par deux a six demandes (jusqu'au 02/11/2026) ; un numero donne ne change pas
    IdArrivee int NULL,                         -- vise v2.ARRIVEE, jusqu'a rcs.Arrivee (lot 29)
    IdAffaire int NULL,                         -- vise v2.AFFAIRE, jusqu'a rcs.Affaire (lot 29)
    IdTypeDemande int NULL,                     -- le numero RIG v2 du type (CATEGORIE), jusqu'a rcs.TypeDemande (lot 29)
    CodeFonction nvarchar(40) NULL,             -- le traitement (soc.Fonction ; les anciens traitements de RIG v2 n'y sont pas)
    -- Ou elle en est. ListeDeCodes.Fermees (ETAT_DEMANDE) porte les libelles.
    Etat nvarchar(1) NOT NULL CONSTRAINT CK_Demande_Etat CHECK (Etat IN (N'A', N'Q', N'I', N'N', N'W', N'V', N'T', N'O', N'R', N'X')),
    EstEnCours bit NOT NULL CONSTRAINT DF_Demande_EstEnCours DEFAULT 0,             -- un agent l'a ouverte
    EstBloquee bit NOT NULL CONSTRAINT DF_Demande_EstBloquee DEFAULT 0,             -- par une autre (rcs.LienDemande, Bloquante)
    MotifBlocage nvarchar(255) NULL,
    -- Ce que l'agent lit.
    Nom nvarchar(255) NULL,                     -- de qui elle parle
    NumeroIndicatif nvarchar(14) NULL,          -- le numero du dossier, du role, de l'inscription
    Numeros nvarchar(128) NULL,                 -- les autres numeros, a la suite
    NumeroLiaison nvarchar(14) NULL,            -- la liasse du centre de formalites
    Libelle nvarchar(70) NULL,
    LibelleEcran nvarchar(35) NULL,
    -- Qui et quand.
    IdCompte int NULL CONSTRAINT FK_Demande_Compte REFERENCES soc.Compte (Id),
    NomAgent nvarchar(255) NULL,                -- l'agent tel qu'ecrit ce jour-la, ou le programme (« EDI »)
    IdClientExpedition int NULL,                -- vise v2.CLIENT, jusqu'a fac.Client (lot 23)
    EstArriveeSaisie bit NOT NULL CONSTRAINT DF_Demande_EstArriveeSaisie DEFAULT 0,
    EstEditee bit NOT NULL CONSTRAINT DF_Demande_EstEditee DEFAULT 0,
    EstFacturee bit NOT NULL CONSTRAINT DF_Demande_EstFacturee DEFAULT 0,
    Parametre nvarchar(max) NULL,               -- ce que le traitement garde pour lui
    SaisieInterrompue nvarchar(max) NULL,       -- la saisie d'une demande interrompue dans RIG v2, relue par ses editions ; celle de la V3 : tra.Interruption
    CreeLe datetime2(3) NOT NULL CONSTRAINT DF_Demande_CreeLe DEFAULT SYSDATETIME(),
    ModifieeLe datetime2(3) NULL,
    ValideeLe datetime2(3) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_Demande_IdV2 ON rcs.Demande (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_Demande_NumeroDemande ON rcs.Demande (NumeroDemande);
CREATE INDEX IX_Demande_IdArrivee ON rcs.Demande (IdArrivee);
CREATE INDEX IX_Demande_IdAffaire ON rcs.Demande (IdAffaire) INCLUDE (Etat, CodeFonction);
CREATE INDEX IX_Demande_IdTypeDemande ON rcs.Demande (IdTypeDemande);
CREATE INDEX IX_Demande_IdCompte ON rcs.Demande (IdCompte, CreeLe);
CREATE INDEX IX_Demande_IdClientExpedition ON rcs.Demande (IdClientExpedition) WHERE IdClientExpedition IS NOT NULL;
CREATE INDEX IX_Demande_Etat ON rcs.Demande (Etat, CodeFonction) INCLUDE (CreeLe, IdAffaire);
CREATE INDEX IX_Demande_EstEnCours ON rcs.Demande (EstEnCours, Etat) WHERE EstEnCours = 1;
CREATE INDEX IX_Demande_CodeFonction ON rcs.Demande (CodeFonction, Etat);
CREATE INDEX IX_Demande_NumeroIndicatif ON rcs.Demande (NumeroIndicatif);
CREATE INDEX IX_Demande_NumeroLiaison ON rcs.Demande (NumeroLiaison) WHERE NumeroLiaison IS NOT NULL;
CREATE INDEX IX_Demande_Nom ON rcs.Demande (Nom);
CREATE INDEX IX_Demande_CreeLe ON rcs.Demande (CreeLe);
CREATE INDEX IX_Demande_ValideeLe ON rcs.Demande (ValideeLe);

-- ---------------------------------------------------------------------------------------------------- Ce qu'elle concerne
-- Role : Principal, l'objet de la demande ; Secondaire, la seconde action d'une formalite qui en fait deux ; Cite, un objet que ses editions nomment en plus de celui-la.
CREATE TABLE rcs.DemandeObjet (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_DemandeObjet PRIMARY KEY,
    IdDemande int NOT NULL CONSTRAINT FK_DemandeObjet_Demande REFERENCES rcs.Demande (Id) ON DELETE CASCADE,
    Nature nvarchar(16) NOT NULL,
    Role nvarchar(10) NOT NULL CONSTRAINT DF_DemandeObjet_Role DEFAULT N'Principal' CONSTRAINT CK_DemandeObjet_Role CHECK (Role IN (N'Principal', N'Secondaire', N'Cite')),
    IdDossier int NULL CONSTRAINT FK_DemandeObjet_Dossier REFERENCES rcs.Dossier (Id),
    IdAction int NULL CONSTRAINT FK_DemandeObjet_Action REFERENCES rcs.Action (Id),
    IdSurete int NULL CONSTRAINT FK_DemandeObjet_Surete REFERENCES rcs.Surete (Id),
    IdFormaliteSurete int NULL CONSTRAINT FK_DemandeObjet_FormaliteSurete REFERENCES rcs.FormaliteSurete (Id),
    IdDemandeCasier int NULL CONSTRAINT FK_DemandeObjet_DemandeCasier REFERENCES rcs.DemandeCasier (Id),
    IdIdentite int NULL CONSTRAINT FK_DemandeObjet_Identite REFERENCES rcs.Identite (Id),
    IdDemandeVisee int NULL CONSTRAINT FK_DemandeObjet_DemandeVisee REFERENCES rcs.Demande (Id),-- la demande qu'une correction vise (XACTION, XDEMANDE, REPRIPM...)
    IdInstance int NULL,                        -- INSTANCE, jusqu'a pcol.Instance (lot 21)
    IdProcedure int NULL,                       -- PROCEDURE_COLLECTIVE, jusqu'a pcol.ProcedureCollective (lot 20)
    IdPrevention int NULL,                      -- PREVENTION, jusqu'a pcol.Prevention (lot 22)
    IdEvenement int NULL,                       -- EVENEMENT_PROCEDURE, jusqu'a pcol.Evenement (lot 20)
    IdDecision int NULL,                        -- DECISION_JUDICIAIRE, jusqu'a pcol.Decision (lot 21)
    IdMesure int NULL,                          -- MESURE, jusqu'a pcol.Mesure (lot 22)
    IdDepotProcedure int NULL,                  -- DEPOT_PC, jusqu'a pcol.DepotProcedure (lot 20)
    IdAnnonceBodacc int NULL,                   -- BODACC, jusqu'a edi.Annonce (lot 24)
    IdAnnonceJournal int NULL,                  -- PUBLICITE, jusqu'a edi.Annonce (lot 24)
    IdEnrolement int NULL,                      -- DEMAT_RPJC_ENR, jusqu'a edi.DepotDemat (lot 24)
    IdInscriptionRecue int NULL,                -- EDI_IM_INSCRIPTION, jusqu'a edi.InscriptionRecue (lot 8)
    IdEncaissement int NULL,                    -- ENCAISSEMENT, jusqu'a sa table du domaine fac : la somme dont la demande edite le recu
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT UQ_DemandeObjet_Objet UNIQUE (IdDemande, Nature, Role),
    -- Une seule colonne remplie, et c'est celle que la nature dit.
    CONSTRAINT CK_DemandeObjet_Objet CHECK (CASE Nature
        WHEN N'Dossier' THEN IdDossier
        WHEN N'NonInscrit' THEN IdDossier
        WHEN N'Action' THEN IdAction
        WHEN N'Surete' THEN IdSurete
        WHEN N'FormaliteSurete' THEN IdFormaliteSurete
        WHEN N'DemandeCasier' THEN IdDemandeCasier
        WHEN N'Entreprise' THEN IdIdentite
        WHEN N'Demande' THEN IdDemandeVisee
        WHEN N'Instance' THEN IdInstance
        WHEN N'Procedure' THEN IdProcedure
        WHEN N'Prevention' THEN IdPrevention
        WHEN N'Evenement' THEN IdEvenement
        WHEN N'Decision' THEN IdDecision
        WHEN N'Mesure' THEN IdMesure
        WHEN N'DepotProcedure' THEN IdDepotProcedure
        WHEN N'AnnonceBodacc' THEN IdAnnonceBodacc
        WHEN N'AnnonceJournal' THEN IdAnnonceJournal
        WHEN N'Enrolement' THEN IdEnrolement
        WHEN N'InscriptionRecue' THEN IdInscriptionRecue
        WHEN N'Encaissement' THEN IdEncaissement
        END IS NOT NULL
        AND CASE WHEN IdDossier IS NULL THEN 0 ELSE 1 END + CASE WHEN IdAction IS NULL THEN 0 ELSE 1 END + CASE WHEN IdSurete IS NULL THEN 0 ELSE 1 END + CASE WHEN IdFormaliteSurete IS NULL THEN 0 ELSE 1 END + CASE WHEN IdDemandeCasier IS NULL THEN 0 ELSE 1 END + CASE WHEN IdIdentite IS NULL THEN 0 ELSE 1 END + CASE WHEN IdDemandeVisee IS NULL THEN 0 ELSE 1 END + CASE WHEN IdInstance IS NULL THEN 0 ELSE 1 END + CASE WHEN IdProcedure IS NULL THEN 0 ELSE 1 END + CASE WHEN IdPrevention IS NULL THEN 0 ELSE 1 END + CASE WHEN IdEvenement IS NULL THEN 0 ELSE 1 END + CASE WHEN IdDecision IS NULL THEN 0 ELSE 1 END + CASE WHEN IdMesure IS NULL THEN 0 ELSE 1 END + CASE WHEN IdDepotProcedure IS NULL THEN 0 ELSE 1 END + CASE WHEN IdAnnonceBodacc IS NULL THEN 0 ELSE 1 END + CASE WHEN IdAnnonceJournal IS NULL THEN 0 ELSE 1 END + CASE WHEN IdEnrolement IS NULL THEN 0 ELSE 1 END + CASE WHEN IdInscriptionRecue IS NULL THEN 0 ELSE 1 END + CASE WHEN IdEncaissement IS NULL THEN 0 ELSE 1 END = 1)
);
CREATE UNIQUE INDEX UX_DemandeObjet_IdV2 ON rcs.DemandeObjet (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdDossier ON rcs.DemandeObjet (IdDossier) INCLUDE (IdDemande, Nature, Role) WHERE IdDossier IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdAction ON rcs.DemandeObjet (IdAction) INCLUDE (IdDemande, Nature, Role) WHERE IdAction IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdSurete ON rcs.DemandeObjet (IdSurete) INCLUDE (IdDemande, Nature, Role) WHERE IdSurete IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdFormaliteSurete ON rcs.DemandeObjet (IdFormaliteSurete) INCLUDE (IdDemande, Nature, Role) WHERE IdFormaliteSurete IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdDemandeCasier ON rcs.DemandeObjet (IdDemandeCasier) INCLUDE (IdDemande, Nature, Role) WHERE IdDemandeCasier IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdIdentite ON rcs.DemandeObjet (IdIdentite) INCLUDE (IdDemande, Nature, Role) WHERE IdIdentite IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdDemandeVisee ON rcs.DemandeObjet (IdDemandeVisee) INCLUDE (IdDemande, Nature, Role) WHERE IdDemandeVisee IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdInstance ON rcs.DemandeObjet (IdInstance) INCLUDE (IdDemande, Nature, Role) WHERE IdInstance IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdProcedure ON rcs.DemandeObjet (IdProcedure) INCLUDE (IdDemande, Nature, Role) WHERE IdProcedure IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdPrevention ON rcs.DemandeObjet (IdPrevention) INCLUDE (IdDemande, Nature, Role) WHERE IdPrevention IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdEvenement ON rcs.DemandeObjet (IdEvenement) INCLUDE (IdDemande, Nature, Role) WHERE IdEvenement IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdDecision ON rcs.DemandeObjet (IdDecision) INCLUDE (IdDemande, Nature, Role) WHERE IdDecision IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdMesure ON rcs.DemandeObjet (IdMesure) INCLUDE (IdDemande, Nature, Role) WHERE IdMesure IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdDepotProcedure ON rcs.DemandeObjet (IdDepotProcedure) INCLUDE (IdDemande, Nature, Role) WHERE IdDepotProcedure IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdAnnonceBodacc ON rcs.DemandeObjet (IdAnnonceBodacc) INCLUDE (IdDemande, Nature, Role) WHERE IdAnnonceBodacc IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdAnnonceJournal ON rcs.DemandeObjet (IdAnnonceJournal) INCLUDE (IdDemande, Nature, Role) WHERE IdAnnonceJournal IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdEnrolement ON rcs.DemandeObjet (IdEnrolement) INCLUDE (IdDemande, Nature, Role) WHERE IdEnrolement IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdInscriptionRecue ON rcs.DemandeObjet (IdInscriptionRecue) INCLUDE (IdDemande, Nature, Role) WHERE IdInscriptionRecue IS NOT NULL;
CREATE INDEX IX_DemandeObjet_IdEncaissement ON rcs.DemandeObjet (IdEncaissement) INCLUDE (IdDemande, Nature, Role) WHERE IdEncaissement IS NOT NULL;

-- ---------------------------------------------------------------------------------------------------- Une demande et une autre
CREATE TABLE rcs.LienDemande (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_LienDemande PRIMARY KEY,
    IdDemande int NOT NULL CONSTRAINT FK_LienDemande_Demande REFERENCES rcs.Demande (Id),
    IdDemandeOrigine int NOT NULL CONSTRAINT FK_LienDemande_DemandeOrigine REFERENCES rcs.Demande (Id),
    Nature nvarchar(9) NOT NULL CONSTRAINT CK_LienDemande_Nature CHECK (Nature IN (N'Fille', N'Bloquante')),   -- Fille : nee de l'origine ; Bloquante : l'origine la bloque, ou l'a bloquee
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL,
    CONSTRAINT UQ_LienDemande_Nature UNIQUE (IdDemande, Nature),
    CONSTRAINT CK_LienDemande_Soi CHECK (IdDemande <> IdDemandeOrigine)
);
CREATE UNIQUE INDEX UX_LienDemande_IdV2 ON rcs.LienDemande (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_LienDemande_IdDemandeOrigine ON rcs.LienDemande (IdDemandeOrigine, Nature) INCLUDE (IdDemande);

-- ---------------------------------------------------------------------------------------------------- Les liens qui attendaient la demande
-- Ils la visaient par son numero de RIG v2, qui est le sien ici. Une base deja importee les recoit sans relire ses lignes : les demandes n'arrivent qu'a l'import suivant, qui les rend fiables
-- (MoteurImport.FiabiliserClesAsync).
-- Une declaration recue se garde quand sa demande n'existe plus (ReglesBeneficiaires) ; une base importee avant cette regle a garde le numero disparu : 191 des 205 du poste de dev, dont la copie
-- n'a pas toutes les demandes. Aucun orphelin pour les quatre autres tables.
IF OBJECT_ID(N'v2.DEMANDE') IS NOT NULL
    EXEC (N'UPDATE x SET IdDemande = NULL FROM rcs.DeclarationRbe AS x WHERE x.IdDemande IS NOT NULL AND NOT EXISTS (SELECT 1 FROM v2.DEMANDE AS d WHERE d.DMND_ID_DMND = x.IdDemande);');
IF EXISTS (SELECT 1 FROM rcs.DeclarationRbe WHERE IdDemande IS NOT NULL)
    ALTER TABLE rcs.DeclarationRbe WITH NOCHECK ADD CONSTRAINT FK_DeclarationRbe_Demande FOREIGN KEY (IdDemande) REFERENCES rcs.Demande (Id);
ELSE
    ALTER TABLE rcs.DeclarationRbe ADD CONSTRAINT FK_DeclarationRbe_Demande FOREIGN KEY (IdDemande) REFERENCES rcs.Demande (Id);
IF EXISTS (SELECT 1 FROM rcs.Divergence WHERE IdDemande IS NOT NULL)
    ALTER TABLE rcs.Divergence WITH NOCHECK ADD CONSTRAINT FK_Divergence_Demande FOREIGN KEY (IdDemande) REFERENCES rcs.Demande (Id);
ELSE
    ALTER TABLE rcs.Divergence ADD CONSTRAINT FK_Divergence_Demande FOREIGN KEY (IdDemande) REFERENCES rcs.Demande (Id);
IF EXISTS (SELECT 1 FROM rcs.CommandeEtatSurete WHERE IdDemande IS NOT NULL)
    ALTER TABLE rcs.CommandeEtatSurete WITH NOCHECK ADD CONSTRAINT FK_CommandeEtatSurete_Demande FOREIGN KEY (IdDemande) REFERENCES rcs.Demande (Id);
ELSE
    ALTER TABLE rcs.CommandeEtatSurete ADD CONSTRAINT FK_CommandeEtatSurete_Demande FOREIGN KEY (IdDemande) REFERENCES rcs.Demande (Id);
IF EXISTS (SELECT 1 FROM rcs.Exercice WHERE IdDemandeReclamation IS NOT NULL)
    ALTER TABLE rcs.Exercice WITH NOCHECK ADD CONSTRAINT FK_Exercice_DemandeReclamation FOREIGN KEY (IdDemandeReclamation) REFERENCES rcs.Demande (Id);
ELSE
    ALTER TABLE rcs.Exercice ADD CONSTRAINT FK_Exercice_DemandeReclamation FOREIGN KEY (IdDemandeReclamation) REFERENCES rcs.Demande (Id);
IF EXISTS (SELECT 1 FROM tra.Interruption WHERE IdDemande IS NOT NULL)
    ALTER TABLE tra.Interruption WITH NOCHECK ADD CONSTRAINT FK_Interruption_Demande FOREIGN KEY (IdDemande) REFERENCES rcs.Demande (Id);
ELSE
    ALTER TABLE tra.Interruption ADD CONSTRAINT FK_Interruption_Demande FOREIGN KEY (IdDemande) REFERENCES rcs.Demande (Id);
CREATE INDEX IX_Divergence_IdDemande ON rcs.Divergence (IdDemande);
CREATE INDEX IX_Exercice_IdDemandeReclamation ON rcs.Exercice (IdDemandeReclamation) WHERE IdDemandeReclamation IS NOT NULL;
GO

-- ---------------------------------------------------------------------------------------------------- La vue
-- Une ligne par demande : elle, ses objets principaux, la demande dont elle est nee et celle qui la bloque. Chaque jointure rend une ligne au plus (UQ_DemandeObjet_Objet, UQ_LienDemande_Nature) :
-- SQL Server n'en fait que celles dont la requete lit une colonne.
CREATE VIEW rcs.DemandeLiee AS
SELECT d.Id, d.NumeroDemande, d.IdArrivee, d.IdAffaire, d.IdTypeDemande, d.CodeFonction, d.Etat, d.EstEnCours, d.EstBloquee, d.MotifBlocage, d.Nom, d.NumeroIndicatif, d.Numeros, d.NumeroLiaison, d.Libelle, d.LibelleEcran, d.IdCompte, d.NomAgent, d.IdClientExpedition, d.EstArriveeSaisie, d.EstEditee, d.EstFacturee, d.Parametre, d.SaisieInterrompue, d.CreeLe, d.ModifieeLe, d.ValideeLe,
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
