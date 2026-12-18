-- SOC-026 : L'ANALYSE DES DEPOTS DE COMPTES ANNUELS DEMATERIALISES (DCA) et l'AVIS DU GREFFIER sur chacun de ses controles
-- (plan-d1e0a60a, lot 4, 18/12/2026 ; cadrage : docs/analyse-dca/cadrage.md).
-- apres: SOC-025
--
-- Le moteur (Serveur/Socle/AnalyseDepots/MoteurAnalyse.cs) LIT les tables v2.* du flux (v2.DEMAT_DCA, v2.DEMANDE, le dossier RCS, ses
-- exercices) et n'ecrit QUE dans ces deux tables. Rien dans v2.* : v2 est ce que le transfert de la base du greffe ecrit, et l'analyse
-- IA de RIG v2 (DMTDCA_JSON_IA) reste telle quelle, score de depart du banc de fiabilite. Lecture et ecriture :
-- Serveur/Socle/AnalyseDepots/StockageAnalyses.cs ; routes : ModuleAnalyseDepots.cs.
--
-- Aucune cle etrangere vers v2.DEMAT_DCA (la recopie V2 <-> V3 reecrit v2.*) ni vers soc.Compte (un compte qui n'a jamais agi
-- ailleurs se supprime, ServiceComptes.SupprimerAsync : son avis doit lui survivre, avec son nom).

-- UNE ANALYSE d'un flux v2.DEMAT_DCA. Plusieurs par flux (relance, nouvelle version du moteur) : la plus recente fait foi.
--   - EmpreinteFlux / EmpreintePieces : ce que le moteur a lu du flux au lancement (la ligne v2.DEMAT_DCA telle que FluxDca la lit, et
--     son JSON INPI ; la liste des pieces : nom, taille, date). Une empreinte qui a change depuis = analyse PERIMEE (cadrage, « Une analyse
--     ancienne apres une correction du flux »). Les colonnes de suivi de RIG v2 (etat de traitement, archivage, JSON de son IA) n'y
--     entrent pas : valider le depot ne perime pas l'analyse.
--   - EnCours : une seule par flux (UX_AnalyseDepot_EnCours) -- une seconde demande rend celle-ci (cadrage, « Analyse demandee deux fois »).
--   - Impossible : toujours avec sa Raison (pieces introuvables, erreur du moteur, analyse interrompue) ; Finie : toujours avec sa Synthese.
--   - Resultats : le detail des controles (ResultatControle[] de Modele.cs, en JSON), tel que la version du moteur l'a ecrit.
CREATE TABLE soc.AnalyseDepot (
    Id                int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_AnalyseDepot PRIMARY KEY,
    IdFlux            int            NOT NULL,   -- v2.DEMAT_DCA.DMTDCA_ID_DMTDCA
    VersionMoteur     varchar(20)    NOT NULL,   -- MoteurAnalyse.Version (« dca-1.0.0 »)
    EmpreinteFlux     char(64)       NOT NULL,   -- SHA-256 en hexadecimal
    EmpreintePieces   char(64)       NOT NULL,
    Etat              varchar(10)    NOT NULL CONSTRAINT CK_AnalyseDepot_Etat CHECK (Etat IN ('EnCours', 'Finie', 'Impossible')),
    Raison            nvarchar(max)  NULL,
    Synthese          varchar(12)    NULL CONSTRAINT CK_AnalyseDepot_Synthese CHECK (Synthese IN ('PretAValider', 'AReviser', 'AReclamer')),
    TexteReclamation  nvarchar(max)  NULL,
    Resultats         nvarchar(max)  NULL CONSTRAINT CK_AnalyseDepot_Resultats CHECK (ISJSON(Resultats) = 1),
    LanceePar         varchar(35)    NOT NULL,   -- soc.Compte.CompteWindows de l'agent qui l'a demandee
    DebutLe           datetime2(0)   NOT NULL CONSTRAINT DF_AnalyseDepot_DebutLe DEFAULT (SYSDATETIME()),
    FinLe             datetime2(0)   NULL,
    CONSTRAINT CK_AnalyseDepot_Fin CHECK ((Etat = 'EnCours' AND FinLe IS NULL) OR (Etat <> 'EnCours' AND FinLe IS NOT NULL)),
    CONSTRAINT CK_AnalyseDepot_Raison CHECK (Etat <> 'Impossible' OR Raison IS NOT NULL),
    CONSTRAINT CK_AnalyseDepot_Finie CHECK ((Etat = 'Finie' AND Synthese IS NOT NULL) OR (Etat <> 'Finie' AND Synthese IS NULL))
);
GO
CREATE INDEX IX_AnalyseDepot_Flux ON soc.AnalyseDepot (IdFlux, Id);
GO
CREATE UNIQUE INDEX UX_AnalyseDepot_EnCours ON soc.AnalyseDepot (IdFlux) WHERE Etat = 'EnCours';
GO

-- L'AVIS DU GREFFIER sur UN controle d'une analyse : d'accord ou pas, et pourquoi. Il remplace l'avis Tally de RIG v2
-- (OPE_AVIS_USER.cs:24), relie a rien : celui-ci est relie a l'analyse, a sa version du moteur et au controle, et sert de reference au
-- banc de fiabilite (lot 6). Un nouvel avis sur le meme controle REMPLACE le precedent : le dernier fait foi (RemplaceLe nul, un seul par
-- controle : UX_AvisAnalyseDepot_Actuel), les precedents restent, dates (cadrage, « un second avis ... remplace le premier, l'historique
-- est garde »).
CREATE TABLE soc.AvisAnalyseDepot (
    Id           int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_AvisAnalyseDepot PRIMARY KEY,
    IdAnalyse    int             NOT NULL CONSTRAINT FK_AvisAnalyseDepot_Analyse REFERENCES soc.AnalyseDepot (Id),
    Controle     varchar(80)     NOT NULL,   -- ResultatControle.Id, stable d'une version du moteur a l'autre
    DAccord      bit             NOT NULL,
    Commentaire  nvarchar(1000)  NULL,
    IdCompte     int             NOT NULL,   -- soc.Compte.Id de l'agent
    Agent        varchar(35)     NOT NULL,   -- soc.Compte.CompteWindows, garde tel quel
    NomAgent     nvarchar(80)    NOT NULL,
    DonneLe      datetime2(0)    NOT NULL CONSTRAINT DF_AvisAnalyseDepot_DonneLe DEFAULT (SYSDATETIME()),
    RemplaceLe   datetime2(0)    NULL        -- non nul : un avis plus recent sur le meme controle l'a remplace
);
GO
CREATE UNIQUE INDEX UX_AvisAnalyseDepot_Actuel ON soc.AvisAnalyseDepot (IdAnalyse, Controle) WHERE RemplaceLe IS NULL;
