-- EDI-220 : LES COURRIERS PROPOSES DANS UN DOSSIER JUDICIAIRE (lot 22 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.10).
-- apres: PCOL-015
--
-- Un modele : a quelle sorte de dossier il se propose et le parametre d'edition qui le compose. Seul lecteur : Serveur/Socle/Courriers/CourriersDuDossier.cs.
CREATE TABLE edi.CourrierJudiciaire (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_CourrierJudiciaire PRIMARY KEY,
    Code nvarchar(20) NOT NULL,
    Libelle nvarchar(100) NOT NULL,
    ParametreEdition nvarchar(40) NULL,  -- v2.PARAMETRE_EDITION, jusqu'a edi.ModeleEdition (lot 8)
    AvecDestinataire bit NOT NULL CONSTRAINT DF_CourrierJudiciaire_AvecDestinataire DEFAULT 0,
    EstActif bit NOT NULL CONSTRAINT DF_CourrierJudiciaire_EstActif DEFAULT 1,
    TypeEntite nvarchar(100) NULL,  -- la fiche qui le propose
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_CourrierJudiciaire_IdV2 ON edi.CourrierJudiciaire (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_CourrierJudiciaire_Code ON edi.CourrierJudiciaire (Code);
