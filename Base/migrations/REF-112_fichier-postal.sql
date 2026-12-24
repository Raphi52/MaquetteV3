-- REF-112 : LE FICHIER POSTAL NATIONAL (lot 12 du plan-9ec7f16d, 23/12/2026).
-- apres: REF-002
--
-- La V2 lit une base a part, MEDIA_POSTE, la meme pour tous les greffes : FIC_HEXCOM (chaque nom de commune a chacun de ses codes postaux, CEDEX et anciens noms compris) et
-- FIC_HEXAVIA (les voies d'une commune et leur orthographe). ref.Commune n'a qu'un code postal par commune et aucune voie : l'adresse d'un demandeur d'Infogreffe
-- (Serveur\Socle\Echanges\InfogreffeAdresse.cs) y differait sur 19 commandes de RIG_DEV. Ce n'est pas une table du greffe : l'import des domaines ne la voit pas ; la reprise est
-- RigV3.Import --fichier-postal (Serveur\Import\FichierPostal.cs), qui remplace tout le fichier. Vides, les deux tables laissent la recherche d'avant (ref.Commune, rcs.Adresse).
CREATE TABLE ref.CommunePostale (
    Id         int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_CommunePostale PRIMARY KEY,
    CodePostal nvarchar(6)   NOT NULL,  -- les largeurs de FIC_HEXCOM : une ligne y porte 6 chiffres
    Nom        nvarchar(128) NOT NULL,  -- en majuscules sans accent : « SAINT-MARTIN-D'HERES »
    CodeInsee  nvarchar(6)   NOT NULL
);
CREATE INDEX IX_CommunePostale_CodePostal ON ref.CommunePostale (CodePostal) INCLUDE (Nom, CodeInsee);

CREATE TABLE ref.VoiePostale (
    Id        int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_VoiePostale PRIMARY KEY WITH (DATA_COMPRESSION = PAGE),
    CodeInsee nvarchar(5)  NOT NULL,
    TypeVoie  nvarchar(7)  NULL,      -- le code de ref.TypeVoie ; vide : une voie sans type (« Grande Rue »)
    Nom       nvarchar(70) NOT NULL   -- l'orthographe a ecrire : « de Créqui »
);
CREATE INDEX IX_VoiePostale_CodeInsee ON ref.VoiePostale (CodeInsee, TypeVoie) INCLUDE (Nom) WITH (DATA_COMPRESSION = PAGE);
