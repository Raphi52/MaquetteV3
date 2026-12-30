-- PCOL-004 : CE QUE FONT LES ORGANES D'UNE PROCEDURE (lot 30 du plan-ed72ac5b, 30/12/2026 ; docs/reconstruction/modele-v3/procedures.md, « Les personnes autour de la procedure »).
-- apres: PCOL-003, REF-132
--     pcol.FonctionOrgane   juge-commissaire, mandataire, administrateur, controleur... (FONCTION_PC)
--     pcol.TypeMission      l'etendue de la mission d'un administrateur : assistance, surveillance... (CODE_MISSION)
CREATE TABLE pcol.FonctionOrgane (
    Code nvarchar(5) NOT NULL CONSTRAINT PK_FonctionOrgane PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_FonctionOrgane_EstActif DEFAULT 1,
    EstOrgane bit NOT NULL CONSTRAINT DF_FonctionOrgane_EstOrgane DEFAULT 0, -- un organe de la procedure ; sinon un intervenant (expert, controleur, huissier)
    -- 0 : un intervenant ; 1 : un juge de la procedure ; 2 : un mandataire de la procedure ; 3 : un juge de la prevention ; 4 : un mandataire de la prevention
    TypeFonction nvarchar(1) NOT NULL CONSTRAINT DF_FonctionOrgane_TypeFonction DEFAULT N'0' CONSTRAINT CK_FonctionOrgane_TypeFonction CHECK (TypeFonction IN (N'0', N'1', N'2', N'3', N'4')),
    TypeCoffre nvarchar(10) NULL                                              -- la famille du coffre-fort electronique qui recoit ses documents (AJMJ, Huissiers, C-Priseurs)
);

CREATE TABLE pcol.TypeMission (
    Code nvarchar(10) NOT NULL CONSTRAINT PK_TypeMission PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TypeMission_EstActif DEFAULT 1
);
