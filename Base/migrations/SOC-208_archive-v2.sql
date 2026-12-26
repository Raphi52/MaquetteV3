-- apres: SOC-007_catalogue, SOC-900_regles-modele
-- SOC-208 -- LE PASSAGE D'UN GREFFE A SENS UNIQUE (lot 8 du plan-30d57fd7, 25/12/2026 ; Outils/Passage/MoteurPassage.cs).
-- 1. La base RIG v2 d'un greffe passe est une ARCHIVE en lecture seule. L'etat se tient ici, a cote du nom de la base, et non en vidant ce nom : UQ_Greffe_BaseV2
--    (Serveur, BaseV2) refusait le deuxieme greffe vide d'un meme serveur (erreur 2627, docs/reconstruction/couverture-v2/repetition-jour-j.md), et la recherche
--    nationale a encore besoin du nom (VisibiliteNationale.NomDansIndex). Dans la base COMMUNE, comme le reste du catalogue.
ALTER TABLE soc.Greffe ADD ArchiveLe datetime2(0) NULL;
ALTER TABLE soc.GreffeHistorique ADD ArchiveLe datetime2(0) NULL;
GO
ALTER TABLE soc.Greffe ADD CONSTRAINT CK_Greffe_ArchiveApresPassage CHECK (ArchiveLe IS NULL OR PassageLocal IS NOT NULL);
GO
-- Les regles de SOC-007, plus une : une archive ne se rouvre pas (aucun retour vers RIG v2, decision du 21/12/2026).
CREATE OR ALTER TRIGGER soc.TR_Greffe_Regles ON soc.Greffe AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM inserted)
    BEGIN
        IF EXISTS (SELECT 1 FROM deleted)
            THROW 51704, N'SOC-007 : un greffe ne se retire pas du catalogue (son historique resterait sans fiche).', 1;
        RETURN;
    END;
    IF EXISTS (SELECT 1 FROM deleted)
    BEGIN
        IF UPDATE(CodeGreffe)
            THROW 51700, N'SOC-007 : le code d''un greffe ne change pas.', 1;
        IF NOT UPDATE(ModifiePar) OR NOT UPDATE(ModifieLe)
            THROW 51701, N'SOC-007 CA06 : une modification du catalogue pose son auteur (ModifiePar) et sa date (ModifieLe).', 1;
    END;
    IF EXISTS (SELECT 1 FROM inserted i
               WHERE i.Fuseau IS NOT NULL
                 AND NOT EXISTS (SELECT 1 FROM sys.time_zone_info z WHERE z.name = i.Fuseau))
        THROW 51702, N'SOC-007 : fuseau inconnu de SQL Server (sys.time_zone_info), ex. « SA Western Standard Time ».', 1;
    IF EXISTS (SELECT 1 FROM inserted i
               JOIN deleted d ON d.CodeGreffe = i.CodeGreffe
               WHERE d.PassageLocal IS NOT NULL
                 AND d.PassageLocal <= CAST(SYSUTCDATETIME() AT TIME ZONE 'UTC' AT TIME ZONE d.Fuseau AS datetime2(0))
                 AND (i.PassageLocal IS NULL OR i.PassageLocal <> d.PassageLocal
                      OR i.Fuseau IS NULL OR i.Fuseau <> d.Fuseau))
        THROW 51703, N'SOC-007 CA05 : le passage de ce greffe est fait ; sa date et son fuseau ne changent plus.', 1;
    IF EXISTS (SELECT 1 FROM inserted i
               JOIN deleted d ON d.CodeGreffe = i.CodeGreffe
               WHERE d.ArchiveLe IS NOT NULL AND (i.ArchiveLe IS NULL OR i.ArchiveLe <> d.ArchiveLe))
        THROW 51705, N'SOC-208 : ce greffe est passé, sa base RIG v2 est en archive ; cet état ne change plus.', 1;

    INSERT INTO soc.GreffeHistorique (Operation, CodeGreffe, Nom, Serveur, BaseV2, BaseV3, BaseV3CreeeLe,
                                      EstBeta, EstOutreMer, Fuseau, PassageLocal, ArchiveLe, ModifiePar, ModifieLe)
    SELECT CASE WHEN EXISTS (SELECT 1 FROM deleted) THEN 'M' ELSE 'C' END,
           i.CodeGreffe, i.Nom, i.Serveur, i.BaseV2, i.BaseV3, i.BaseV3CreeeLe,
           i.EstBeta, i.EstOutreMer, i.Fuseau, i.PassageLocal, i.ArchiveLe, i.ModifiePar, i.ModifieLe
    FROM inserted i;
END;
GO
-- 2. Ce que le passage a deja fait dans la base V3 du GREFFE : une etape coupee se relance sans refaire les precedentes. Empreinte : l'etat de RIG v2 que l'etape a lu
--    (SHA-256), pour voir si un agent y a ecrit depuis. FiniLe vide : commencee, pas finie.
CREATE TABLE soc.PassageEtape (
    Etape     nvarchar(30)  NOT NULL CONSTRAINT PK_PassageEtape PRIMARY KEY,
    DebutLe   datetime2(3)  NOT NULL CONSTRAINT DF_PassageEtape_DebutLe DEFAULT SYSDATETIME(),
    FiniLe    datetime2(3)  NULL,
    Empreinte nvarchar(64)  NULL,
    Detail    nvarchar(max) NULL
);
