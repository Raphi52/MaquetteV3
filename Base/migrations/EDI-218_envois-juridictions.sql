-- EDI-218 : CE QUE L'INTERCONNEXION DES JURIDICTIONS A DEJA RECU DES LISTES DU GREFFE (lot 18 du plan-30d57fd7, 29/12/2026).
-- apres: EDI-115_equivalence-code, EDI-900, PCOL-002_modele-cible
--
-- RIG v2 tient deux colonnes par liste (..._TOP_EXPERIAN, ..._DATE_EXPERIAN sur quinze listes) : un code part au partenaire (INTERJCT_PARAJUD) tant qu'il n'est pas marque envoye, et repart quand son
-- libelle change ou quand il sert plus de cent jours apres son dernier envoi. Ici une seule table ; un code sans ligne n'est jamais parti. Lecteur : Serveur/Socle/Echanges/InterJuridictionsExtractions.cs.
-- L'import (Serveur/Import/ReglesInterJuridictions.cs) la remplit ; une base deja importee la garde vide jusqu'a son prochain import : tout repartirait une fois.
CREATE TABLE edi.EnvoiListe (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EnvoiListe PRIMARY KEY,
    Liste nvarchar(128) NOT NULL,               -- la liste de RIG v2 : « NATURE_AFFAIRE »
    CodeGreffe nvarchar(20) NOT NULL,           -- le code dans cette liste, ou le numero du juge, du greffier, du parquetier
    Libelle nvarchar(400) NULL,                 -- celui du dernier envoi ; NOM|PRENOM pour une personne
    EstEnvoye bit NOT NULL CONSTRAINT DF_EnvoiListe_EstEnvoye DEFAULT 0,
    EnvoyeLe datetime2(3) NULL,
    TableV2 nvarchar(128) NULL,
    IdV2 nvarchar(50) NULL,
    CONSTRAINT UQ_EnvoiListe_Code UNIQUE (Liste, CodeGreffe)
);
CREATE UNIQUE INDEX UX_EnvoiListe_IdV2 ON edi.EnvoiListe (TableV2, IdV2) WHERE IdV2 IS NOT NULL;

-- AUDNC_DATE_DIFFUSION : une audience diffusee il y a plus de cent jours repart avec l'affaire qui la nomme.
ALTER TABLE pcol.Audience ADD DiffuseeLe datetime2(3) NULL;

-- Ce que le partenaire montre d'une audience : la salle, et si elle s'annonce ou recoit les affaires nouvelles (R_CHAMBRE_SALLE_AUDIENCE, _AUDIENCE_PLACEMENT, _AUDIENCE_DIFFUSABLE, et leurs pareilles de SECTION).
ALTER TABLE pcol.Chambre ADD SalleAudience nvarchar(500) NULL, EstDePlacement bit NOT NULL CONSTRAINT DF_Chambre_EstDePlacement DEFAULT 0, EstDiffusable bit NOT NULL CONSTRAINT DF_Chambre_EstDiffusable DEFAULT 0;
ALTER TABLE pcol.Section ADD SalleAudience nvarchar(500) NULL, EstDePlacement bit NOT NULL CONSTRAINT DF_Section_EstDePlacement DEFAULT 0, EstDiffusable bit NOT NULL CONSTRAINT DF_Section_EstDiffusable DEFAULT 0;
