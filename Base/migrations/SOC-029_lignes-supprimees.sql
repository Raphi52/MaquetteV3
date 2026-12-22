-- apres: SOC-001_comptes, IMP-002_correspondance
-- SOC-029 -- LES LIGNES SUPPRIMEES (lot 16 du plan-ed72ac5b, 22/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md §§ 2.4 et 4.18).
-- Une ligne retiree d'une table se garde ENTIERE, en JSON, dans une seule table : qui, quand, quelle table, quel numero. RIG v2 avait dix tables
-- _SUPPRIMEE ou _HISTO, chacune la copie de colonnes d'une autre. Une case « supprime » dans chaque table a ete ecartee : il suffit qu'un ecran
-- l'oublie pour qu'une ligne supprimee reapparaisse.
-- Premiere source : AUDIENCE_CABINET_SUPPRIMEE (Serveur/Import/ReglesLignesSupprimees.cs) ; les lots 8, 18 et 20 a 22 ajoutent la leur (TableV2).
CREATE TABLE soc.LigneSupprimee (
    Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_LigneSupprimee PRIMARY KEY,
    TableV3 nvarchar(128) NOT NULL,          -- « pcol.Audience »
    IdLigne int NOT NULL,                    -- son Id dans cette table (l'identifiant V2 pour une ligne importee)
    Contenu nvarchar(max) NOT NULL CONSTRAINT CK_LigneSupprimee_Contenu CHECK (ISJSON(Contenu) = 1),  -- la ligne, aux noms de colonnes de TableV3
    SupprimeePar nvarchar(255) NOT NULL,     -- le nom ecrit ce jour-la
    SupprimeeLe datetime2(3) NOT NULL CONSTRAINT DF_LigneSupprimee_SupprimeeLe DEFAULT SYSDATETIME(),
    TableV2 nvarchar(128) NULL,
    IdV2 int NULL
);
CREATE INDEX IX_LigneSupprimee_TableV3 ON soc.LigneSupprimee (TableV3, IdLigne);
CREATE UNIQUE INDEX UX_LigneSupprimee_IdV2 ON soc.LigneSupprimee (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
