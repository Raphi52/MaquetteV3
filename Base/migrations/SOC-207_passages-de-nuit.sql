-- apres: SOC-011_supervision, SOC-007_catalogue
-- SOC-207 -- LES PASSAGES DES TRAITEMENTS DE NUIT (lot 7 du plan-30d57fd7, 25/12/2026 ; Serveur/Socle/Exploitation/TraitementDeNuit.cs).
-- RIG v2 : une tache Windows lance le programme (RIG_TMS_FACTURATION.exe) ; ce qu'il a fait ne se lit que dans son journal, sur le serveur, et une nuit manquee (serveur
-- eteint) n'est jamais rattrapee. La V3 garde un passage par traitement, greffe et periode : commence, fini, combien d'essais, ce qu'il a fait. Un passage commence et pas
-- fini est repris ; un passage fini n'est jamais refait. La supervision le publie (route /socle/supervision/etat). Dans la base COMMUNE, comme soc.FileTraitement.
CREATE TABLE soc.PassageTraitement (
    Id           bigint IDENTITY(1, 1) NOT NULL CONSTRAINT PK_PassageTraitement PRIMARY KEY,
    Traitement   nvarchar(100)  NOT NULL,
    CodeGreffe   nvarchar(20)   NOT NULL,
    Periode      nvarchar(100)  NOT NULL,   -- « 2026-03-19 » (une nuit), « file 85962 » (un lot d'editions)
    Essais       int            NOT NULL CONSTRAINT DF_PassageTraitement_Essais DEFAULT (0),
    DebutLe      datetime2(3)   NOT NULL,   -- le dernier essai (UTC)
    FinLe        datetime2(3)   NULL,       -- vide : interrompu ou en cours
    NombreErreurs int           NOT NULL CONSTRAINT DF_PassageTraitement_NombreErreurs DEFAULT (0),
    Bilan        nvarchar(1000) NULL
);
CREATE UNIQUE INDEX UX_PassageTraitement_Periode ON soc.PassageTraitement (Traitement, CodeGreffe, Periode);
