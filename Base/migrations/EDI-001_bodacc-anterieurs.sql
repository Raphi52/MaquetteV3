-- apres: EDI-001_flux-sortants
-- Meme dependance que bodacc-transmission. Le tri ordinal du Migrateur place ce
-- releve AVANT la creation de BodaccSource. Ni CreeLe (horloge du serveur de
-- traitement) ni une source manquante ne prouvent qu'un flux est ancien.
CREATE TABLE edi.BodaccAnterieur (
    IdFlux int NOT NULL PRIMARY KEY REFERENCES edi.FluxSortant(Id),
    CodeEdi varchar(20) NOT NULL CHECK (CodeEdi IN ('BODACC_A','BODACC_B','BODACC_PCL','BODACC_C')),
    CodeGreffe varchar(20) NOT NULL,
    RigId int NULL,
    CreeLe datetime NOT NULL,
    Flux varbinary(max) NULL,
    Reference varchar(1024) NULL,
    ReleveLe datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
    JustificatifNonEnvoi nvarchar(256) NULL CHECK (LEN(LTRIM(JustificatifNonEnvoi)) > 0),
    ReprisLe datetime2 NULL,
    CHECK (ReprisLe IS NULL OR JustificatifNonEnvoi IS NOT NULL)
);

IF OBJECT_ID('edi.BodaccSource') IS NULL
   AND NOT EXISTS (SELECT 1 FROM rigv3.Migration WHERE Id = 'EDI-001_bodacc-transmission')
    INSERT edi.BodaccAnterieur (IdFlux, CodeEdi, CodeGreffe, RigId, CreeLe, Flux, Reference)
    SELECT Id, CodeEdi, CodeGreffe, RigId, CreeLe, Flux, Reference
    FROM edi.FluxSortant
    WHERE Etat = 1 AND IdFichier IS NULL AND FichierLe IS NULL
      AND CodeEdi IN ('BODACC_A','BODACC_B','BODACC_PCL','BODACC_C');
GO

-- Seul le flux constate, intact et jamais repris peut attendre a part.
CREATE VIEW edi.BodaccEnAttenteDeReprise AS
SELECT h.IdFlux, h.CodeEdi, h.CodeGreffe, h.RigId, h.JustificatifNonEnvoi
FROM edi.BodaccAnterieur h JOIN edi.FluxSortant f ON f.Id = h.IdFlux
WHERE h.ReprisLe IS NULL AND f.Etat = 1 AND f.IdFichier IS NULL AND f.FichierLe IS NULL
  AND f.CodeEdi = h.CodeEdi AND f.CodeGreffe = h.CodeGreffe AND f.CreeLe = h.CreeLe
  AND (f.RigId = h.RigId OR (f.RigId IS NULL AND h.RigId IS NULL))
  AND (f.Flux = h.Flux OR (f.Flux IS NULL AND h.Flux IS NULL))
  AND (f.Reference = h.Reference OR (f.Reference IS NULL AND h.Reference IS NULL));
GO

-- Base deja migree : par defaut tout orphelin reste une anomalie bloquante.
-- Pour retrouver le releve, appliquer les migrations a une restauration ISOLEE
-- de la meme base d'avant bodacc-transmission. Hors traitement, ne reprendre
-- dans cette table que les lignes du releve de cette sauvegarde correspondant
-- exactement aux flux restes extraits (identite, date, XML, sans fichier ni
-- source). Ne jamais alimenter le releve depuis les seuls orphelins actuels.
--
-- File de rapprochement : SELECT * FROM edi.BodaccAnterieur WHERE ReprisLe IS NULL.
-- L'ancien extracteur pouvait clore le bordereau avant tout envoi. Verifier
-- le transport et le greffe. Envoi possible ou incertain : ne rien debloquer.
-- Uniquement apres non-envoi etabli, consigner la reference de cette preuve
-- dans JustificatifNonEnvoi sur la seule ligne controlee (IdFlux, CodeEdi,
-- CodeGreffe, RigId). Le greffe doit lui-meme rendre la source eligible.
-- L'extraction normale la relit, la valide et conserve ici le XML anterieur.
