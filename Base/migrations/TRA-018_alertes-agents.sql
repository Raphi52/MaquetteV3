-- apres: TRA-018_alertes-agent, SOC-001_comptes, TRA-900_regles-modele
-- TRA-018 « Recevoir, lire et acquitter ses alertes sur l'accueil » : LA TABLE DES ALERTES DE LA V3 (lot 40 du plan-78e3a1ea, 22/12/2026).
-- TRA-018_alertes-agent.sql (lot 3, jouee donc figee) laissait les alertes dans la table de RIG v2 recopiee (v2.ALERTE_UTILISATEUR). Le modele
-- cible la range en archive (docs/reconstruction/modele-v3/modele-cible.md, « Les 17 referentiels sans lecteur » : vide dans RIG_DEV) : la V3
-- range ici les siennes, une ligne par alerte adressee a un agent, et rien n'est repris de RIG v2.
-- ECART AU MODELE CIBLE, ecrit dans docs/reconstruction/transverse-accueil.md (TRA-018) : le modele dit « les alertes de la V3 sont calculees,
-- pas rangees ». Celles de TRA-018 ne se calculent pas : une alerte est DEPOSEE pour un agent par un geste (AlertesDesAgents.DeposerAsync,
-- comme RelaisAlerte.CreeAlerteUtilisateur de RIG v2), puis lue, remise non lue ou acquittee par LUI ; ces dates n'existent que rangees.
-- Lue et ecrite par le serveur seul (Serveur/Socle/Accueil/AlertesDesAgents.cs), chaque marque dans la transaction du geste et au journal des
-- gestes (famille « alerte-agent », TRA-018_alertes-agent.sql).
CREATE TABLE tra.AlerteAgent (
    Id          int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_AlerteAgent PRIMARY KEY,
    -- Le destinataire : l'agent de la V3 (RIG v2 : ALRTUTIL_ID_UTLST, son numero d'utilisateur).
    IdCompte    int            NOT NULL CONSTRAINT FK_AlerteAgent_Compte REFERENCES soc.Compte (Id),
    -- La premiere ligne est le libelle, les suivantes son texte (FORM_ACCUEIL.cs:1786-1793) ; 1024 comme ALRTUTIL_LIBELLE.
    Libelle     nvarchar(1024) NOT NULL,
    -- Son niveau (EnumCategorieAlerteUtilisateur de RIG v2) : Information, Warning ou Erreur.
    Categorie   nvarchar(32)   NOT NULL CONSTRAINT CK_AlerteAgent_Categorie CHECK (Categorie IN (N'Information', N'Warning', N'Erreur')),
    -- Creee (montree a partir de cet instant), lue (null : en gras) et acquittee (« Marquer comme traitee » : elle quitte la liste).
    CreeeLe     datetime2(3)   NOT NULL,
    LueLe       datetime2(3)   NULL,
    AcquitteeLe datetime2(3)   NULL,
    -- L'actualite de livraison qui l'a creee (commun.NEWS_RIG.NEWSR_ID_NEWS_RIG) : son texte et sa fin. Sans cle etrangere : commun.NEWS_RIG
    -- est la table de la base commune recopiee telle quelle (REC-001_base-commune.sql), hors du modele neuf ; la V3 n'y accroche pas une table
    -- neuve. L'alerte d'une actualite absente reste montree, avec son libelle.
    IdActualite int            NULL
);
-- La lecture de l'accueil : les alertes non acquittees d'un agent, la plus recente d'abord (et la cle etrangere vers soc.Compte).
CREATE INDEX IX_AlerteAgent_IdCompte ON tra.AlerteAgent (IdCompte, AcquitteeLe, CreeeLe DESC);
