-- IMP-002 : OU EST PASSEE UNE LIGNE DE LA V2 (lot 15 du plan plan-ed72ac5b, 21/12/2026 ; modele-cible.md § 2.7).
-- apres: IMP-001_journal-import
--
-- La colonne IdV2 d'une ligne V3 ne nomme qu'UNE ligne V2. Quand plusieurs lignes V2 deviennent une seule ligne V3 (deux fiches de la meme
-- personne), la seconde ne se retrouverait nulle part, et les liens qui la visaient seraient perdus. Cette table repond pour toutes :
--   Reprise  la ligne V3 vient d'elle (son IdV2) ;
--   Reunie   elle a rejoint la ligne V3 qui porte une autre ligne V2 ; les liens qui la visaient visent cette ligne-la ;
--   Ecartee  elle n'a pas ete reprise ; Raison dit pourquoi (aucune ligne V3).
-- Lignes lues = reprises + reunies + ecartees, controle a chaque import (Serveur\Import\ControleOrigines.cs).
--
-- Qui l'ecrit : Serveur\Import\Correspondances.cs, dans la transaction des donnees (un domaine refuse n'y laisse rien). Pas de cle etrangere
-- vers la ligne V3 : elle vise une table differente a chaque ligne, et une ligne V3 supprimee apres la bascule garde ici sa provenance.
-- Une liste de codes (cle primaire Code) n'y est pas : son code est l'identifiant V2.

CREATE TABLE imp.Correspondance (
    TableV3  nvarchar(128)  NOT NULL,  -- « rcs.Personne »
    TableV2  nvarchar(128)  NOT NULL,  -- la source : « ENTREPRISE », ou « DOSSIER_RCS:Siege » quand une ligne V2 en donne plusieurs
    IdV2     nvarchar(400)  NOT NULL,  -- la cle V2 de la ligne ; plusieurs colonnes : leurs valeurs separees par « | »
    IdV3     bigint         NULL,      -- la ligne V3 ; NULL : ecartee
    Sort     nvarchar(10)   NOT NULL CONSTRAINT CK_Correspondance_Sort CHECK (Sort IN (N'Reprise', N'Reunie', N'Ecartee')),
    Raison   nvarchar(400)  NULL,      -- pourquoi elle est reunie ou ecartee
    CONSTRAINT PK_Correspondance PRIMARY KEY (TableV3, TableV2, IdV2) WITH (DATA_COMPRESSION = PAGE),
    CONSTRAINT CK_Correspondance_IdV3 CHECK ((Sort = N'Ecartee' AND IdV3 IS NULL AND Raison IS NOT NULL) OR (Sort = N'Reunie' AND IdV3 IS NOT NULL AND Raison IS NOT NULL)
                                             OR (Sort = N'Reprise' AND IdV3 IS NOT NULL))
);
-- De la ligne V3 vers les lignes V2 qui l'ont rejointe (la premiere est deja dans son IdV2).
CREATE INDEX IX_Correspondance_IdV3 ON imp.Correspondance (TableV3, IdV3) INCLUDE (TableV2, IdV2) WHERE Sort = N'Reunie';
