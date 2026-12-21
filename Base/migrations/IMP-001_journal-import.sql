-- IMP-001 : le JOURNAL DE L'IMPORT A SENS UNIQUE d'une base RIG v2 dans le modele neuf de sa base V3 (lot 3 du plan plan-ed72ac5b,
-- « RIG V3 : modele de donnees neuf, import a sens unique, plus rien de la V2 », 21/12/2026). Il remplacera le journal du transfert
-- (rec.Transfert, REC-001), retire avec la recopie au lot 10.
--
-- Qui l'ecrit : Serveur\Import\JournalImport.cs, pour le moteur Serveur\Import\MoteurImport.cs (outil Outils\Import, RigV3.Import ;
-- donnees-dev.ps1). Une ligne d'imp.Import par passage (un import ou un controle seul), une ligne par domaine, une par table ecrite,
-- les lignes V2 rejetees avec leur motif, les ecarts du controle. Le journal s'ecrit HORS de la transaction des donnees : un import
-- refuse sur un ecart annule ses lignes, son journal reste et dit pourquoi.
-- Regles du modele neuf (docs\reconstruction\modele-v3\regles.md) : tenues par tests\ModeleV3Check.

CREATE TABLE imp.Import (
    Id            int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_Import PRIMARY KEY,
    Mode          nvarchar(10)   NOT NULL CONSTRAINT CK_Import_Mode CHECK (Mode IN (N'Import', N'Controle')),
    BaseV2        nvarchar(128)  NOT NULL,  -- le nom de la base V2 lue (RIG_<GREFFE>, ou la copie de dev)
    ServeurV2     nvarchar(256)  NOT NULL,
    Instantane    nvarchar(128)  NULL,      -- l'instantane de la base V2 d'ou tout est lu (Serveur\Recopie\Instantane.cs)
    InstantaneLe  datetime2(3)   NULL,      -- sa date : ce que la V2 a ecrit apres n'est pas importe
    Domaines      nvarchar(400)  NOT NULL,  -- les domaines demandes, « ref, rcs » ; vide : aucun
    EstRefait     bit            NOT NULL CONSTRAINT DF_Import_EstRefait DEFAULT 0,  -- --refaire : domaines deja importes remplaces
    Lanceur       nvarchar(256)  NOT NULL,  -- poste et compte Windows
    Debut         datetime2(3)   NOT NULL CONSTRAINT DF_Import_Debut DEFAULT SYSDATETIME(),
    Fin           datetime2(3)   NULL,
    Etat          nvarchar(10)   NOT NULL CONSTRAINT CK_Import_Etat CHECK (Etat IN (N'EnCours', N'Fini', N'Ecart', N'Refuse', N'Interrompu')),
    Motif         nvarchar(max)  NULL,
    Lues          bigint         NULL,
    Ecrites       bigint         NULL,
    Rejetees      bigint         NULL,
    Ecarts        int            NULL,
    DureeMs       bigint         NULL
);

-- Un domaine par passage : c'est lui l'unite de l'import (une transaction ; refuse en entier sur un ecart). « Deja importe » se lit ici.
CREATE TABLE imp.ImportDomaine (
    IdImport  int           NOT NULL CONSTRAINT FK_ImportDomaine_Import REFERENCES imp.Import (Id),
    Domaine   nvarchar(5)   NOT NULL,  -- le schema du domaine : ref, rcs, pcol, fac, edi, doc (regles.md § 7)
    Rang      int           NOT NULL,  -- l'ordre de passage (cles etrangeres entre domaines)
    Etat      nvarchar(10)  NOT NULL CONSTRAINT CK_ImportDomaine_Etat CHECK (Etat IN (N'EnCours', N'Fini', N'Ecart', N'Refuse', N'Interrompu', N'NonTente')),
    Debut     datetime2(3)  NOT NULL CONSTRAINT DF_ImportDomaine_Debut DEFAULT SYSDATETIME(),
    Fin       datetime2(3)  NULL,
    Motif     nvarchar(max) NULL,
    CONSTRAINT PK_ImportDomaine PRIMARY KEY (IdImport, Domaine)
);
CREATE INDEX IX_ImportDomaine_Domaine ON imp.ImportDomaine (Domaine, Etat);

-- Les totaux d'une table neuve : lignes lues dans la V2, ecrites dans la V3, rejetees.
CREATE TABLE imp.ImportTable (
    IdImport  int            NOT NULL CONSTRAINT FK_ImportTable_Import REFERENCES imp.Import (Id),
    TableV3   nvarchar(128)  NOT NULL,  -- « ref.FormeJuridique »
    Domaine   nvarchar(5)    NOT NULL,
    Rang      int            NOT NULL,
    Lues      bigint         NOT NULL,
    Ecrites   bigint         NOT NULL,
    Rejetees  bigint         NOT NULL,
    DureeMs   bigint         NOT NULL,
    Fin       datetime2(3)   NOT NULL CONSTRAINT DF_ImportTable_Fin DEFAULT SYSDATETIME(),
    CONSTRAINT PK_ImportTable PRIMARY KEY (IdImport, TableV3)
);

-- Une ligne V2 non ecrite, et pourquoi (lien vers une ligne absente, contrainte refusee...). Les 10 000 premieres par table :
-- imp.ImportTable.Rejetees les compte toutes.
CREATE TABLE imp.ImportRejet (
    Id        bigint IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ImportRejet PRIMARY KEY,
    IdImport  int            NOT NULL CONSTRAINT FK_ImportRejet_Import REFERENCES imp.Import (Id),
    TableV3   nvarchar(128)  NOT NULL,
    IdV2      nvarchar(400)  NULL,
    Motif     nvarchar(2000) NOT NULL
);
CREATE INDEX IX_ImportRejet_IdImport ON imp.ImportRejet (IdImport, TableV3);

-- Un ecart du controle : ce qui devait etre egal a la V2 (nombre de lignes, somme d'un montant, ensemble des numeros legaux, liens) et
-- ne l'est pas. Un ecart = import refuse.
CREATE TABLE imp.ImportEcart (
    Id        int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ImportEcart PRIMARY KEY,
    IdImport  int            NOT NULL CONSTRAINT FK_ImportEcart_Import REFERENCES imp.Import (Id),
    Domaine   nvarchar(5)    NOT NULL,
    TableV3   nvarchar(128)  NOT NULL,
    Controle  nvarchar(200)  NOT NULL,  -- « lignes », « somme MontantTtc », « numeros NumeroFacture », « liens IdClient »
    ValeurV2  nvarchar(400)  NULL,
    ValeurV3  nvarchar(400)  NULL,
    Detail    nvarchar(max)  NOT NULL
);
CREATE INDEX IX_ImportEcart_IdImport ON imp.ImportEcart (IdImport, Domaine);
