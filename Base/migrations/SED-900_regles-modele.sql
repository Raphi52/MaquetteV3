-- apres: SED-008_envois-documents, SED-009_ged-greffe, SED-016_purges, SED-018_registre-chronologique
-- Regles du modele neuf (docs/reconstruction/modele-v3/regles.md) pour le schema sed (socle des editions), comme SOC-900, NUM-900 et EDI-900 pour
-- le leur : lot 33 du plan-78e3a1ea, 22/12/2026. Les migrations SED-008, SED-009, SED-016 et SED-018 sont jouees (copie de dev partagee),
-- donc figees : la conversion est ici. Releve sur une base ou toutes les migrations precedentes sont jouees ; banc tests/ModeleV3Check.
--   types : 36 colonne(s) de 8 table(s) (9 datetime, 27 varchar) :
--     varchar(n) -> nvarchar(n), datetime -> datetime2(3) (regles.md § 1 : .NET lit un datetime a la milliseconde, datetime2(3) garde
--     exactement cette valeur ; les bornes et les dates d'un registre chronologique certifie, signees au millieme, se relisent donc
--     identiques et sa signature reste juste).
--   Les index et contraintes (UQ, CHECK) qui tiennent une colonne changee sont defaits puis refaits a l'identique, sous le meme nom
--   (litteraux des CHECK en N'...'). Les declencheurs d'inalterabilite du registre (AFTER UPDATE, DELETE) ne jouent pas : ALTER COLUMN
--   n'est pas une ecriture de lignes. Les lignes en place sont gardees.
--   index : 2 cle(s) etrangere(s) sans index en recoivent un (IX_<Table>_<Colonne>).

-- sed.AnomalieGed : Numero varchar(50) -> nvarchar(50), Nature varchar(10) -> nvarchar(10)
ALTER TABLE sed.AnomalieGed DROP CONSTRAINT [CK_AnomalieGed_Nature];
ALTER TABLE sed.AnomalieGed ALTER COLUMN [Numero] nvarchar(50) NOT NULL;
ALTER TABLE sed.AnomalieGed ALTER COLUMN [Nature] nvarchar(10) NOT NULL;

-- sed.ControleGed : Le datetime -> datetime2(3), Par varchar(80) -> nvarchar(80)
ALTER TABLE sed.ControleGed ALTER COLUMN [Le] datetime2(3) NOT NULL;
ALTER TABLE sed.ControleGed ALTER COLUMN [Par] nvarchar(80) NOT NULL;

-- sed.CourrielDocument : EnvoyeLe datetime -> datetime2(3), Agent varchar(80) -> nvarchar(80)
ALTER TABLE sed.CourrielDocument ALTER COLUMN [EnvoyeLe] datetime2(3) NOT NULL;
ALTER TABLE sed.CourrielDocument ALTER COLUMN [Agent] nvarchar(80) NULL;

-- sed.DocumentGed : Numero varchar(50) -> nvarchar(50), Extension varchar(10) -> nvarchar(10), Origine varchar(10) -> nvarchar(10),
-- Reference varchar(100) -> nvarchar(100), TypeEntite varchar(30) -> nvarchar(30), DateDocument datetime -> datetime2(3),
-- RangeLe datetime -> datetime2(3), RangePar varchar(80) -> nvarchar(80), BaseVidiged varchar(50) -> nvarchar(50)
DROP INDEX [IX_DocumentGed_Entite] ON sed.DocumentGed;
DROP INDEX [IX_DocumentGed_Source] ON sed.DocumentGed;
ALTER TABLE sed.DocumentGed DROP CONSTRAINT [UQ_DocumentGed_Numero];
ALTER TABLE sed.DocumentGed DROP CONSTRAINT [CK_DocumentGed_Origine];
ALTER TABLE sed.DocumentGed ALTER COLUMN [Numero] nvarchar(50) NOT NULL;
ALTER TABLE sed.DocumentGed ALTER COLUMN [Extension] nvarchar(10) NOT NULL;
ALTER TABLE sed.DocumentGed ALTER COLUMN [Origine] nvarchar(10) NOT NULL;
ALTER TABLE sed.DocumentGed ALTER COLUMN [Reference] nvarchar(100) NULL;
ALTER TABLE sed.DocumentGed ALTER COLUMN [TypeEntite] nvarchar(30) NULL;
ALTER TABLE sed.DocumentGed ALTER COLUMN [DateDocument] datetime2(3) NOT NULL;
ALTER TABLE sed.DocumentGed ALTER COLUMN [RangeLe] datetime2(3) NOT NULL;
ALTER TABLE sed.DocumentGed ALTER COLUMN [RangePar] nvarchar(80) NOT NULL;
ALTER TABLE sed.DocumentGed ALTER COLUMN [BaseVidiged] nvarchar(50) NULL;

-- sed.FormaliteRegistre : Numero varchar(40) -> nvarchar(40), DateFormalite datetime -> datetime2(3)
ALTER TABLE sed.FormaliteRegistre ALTER COLUMN [Numero] nvarchar(40) NULL;
ALTER TABLE sed.FormaliteRegistre ALTER COLUMN [DateFormalite] datetime2(3) NOT NULL;

-- sed.Purge : CodeGreffe varchar(20) -> nvarchar(20), Fuseau varchar(64) -> nvarchar(64), Site varchar(40) -> nvarchar(40),
-- Origine varchar(10) -> nvarchar(10), Auteur varchar(35) -> nvarchar(35)
DROP INDEX [IX_Purge_Greffe] ON sed.Purge;
ALTER TABLE sed.Purge DROP CONSTRAINT [CK_Purge_Origine];
ALTER TABLE sed.Purge ALTER COLUMN [CodeGreffe] nvarchar(20) NOT NULL;
ALTER TABLE sed.Purge ALTER COLUMN [Fuseau] nvarchar(64) NOT NULL;
ALTER TABLE sed.Purge ALTER COLUMN [Site] nvarchar(40) NOT NULL;
ALTER TABLE sed.Purge ALTER COLUMN [Origine] nvarchar(10) NOT NULL;
ALTER TABLE sed.Purge ALTER COLUMN [Auteur] nvarchar(35) NOT NULL;

-- sed.PurgeDemande : Numero varchar(11) -> nvarchar(11), Nom varchar(255) -> nvarchar(255), Decision varchar(10) -> nvarchar(10),
-- Motif varchar(80) -> nvarchar(80)
DROP INDEX [IX_PurgeDemande_Numero] ON sed.PurgeDemande;
ALTER TABLE sed.PurgeDemande DROP CONSTRAINT [CK_PurgeDemande_Decision];
ALTER TABLE sed.PurgeDemande DROP CONSTRAINT [CK_PurgeDemande_Motif];
ALTER TABLE sed.PurgeDemande ALTER COLUMN [Numero] nvarchar(11) NOT NULL;
ALTER TABLE sed.PurgeDemande ALTER COLUMN [Nom] nvarchar(255) NULL;
ALTER TABLE sed.PurgeDemande ALTER COLUMN [Decision] nvarchar(10) NOT NULL;
ALTER TABLE sed.PurgeDemande ALTER COLUMN [Motif] nvarchar(80) NULL;

-- sed.RegistreChronologique : Numero varchar(40) -> nvarchar(40), Du datetime -> datetime2(3), Au datetime -> datetime2(3),
-- Premier varchar(40) -> nvarchar(40), Dernier varchar(40) -> nvarchar(40), Document varchar(50) -> nvarchar(50),
-- SuiteDe varchar(40) -> nvarchar(40), Signature varchar(120) -> nvarchar(120), CertifieLe datetime -> datetime2(3),
-- CertifiePar varchar(80) -> nvarchar(80)
ALTER TABLE sed.RegistreChronologique DROP CONSTRAINT [UQ_RegistreChronologique_Numero];
ALTER TABLE sed.RegistreChronologique DROP CONSTRAINT [CK_RegistreChronologique_Periode];
ALTER TABLE sed.RegistreChronologique ALTER COLUMN [Numero] nvarchar(40) NOT NULL;
ALTER TABLE sed.RegistreChronologique ALTER COLUMN [Du] datetime2(3) NOT NULL;
ALTER TABLE sed.RegistreChronologique ALTER COLUMN [Au] datetime2(3) NOT NULL;
ALTER TABLE sed.RegistreChronologique ALTER COLUMN [Premier] nvarchar(40) NULL;
ALTER TABLE sed.RegistreChronologique ALTER COLUMN [Dernier] nvarchar(40) NULL;
ALTER TABLE sed.RegistreChronologique ALTER COLUMN [Document] nvarchar(50) NOT NULL;
ALTER TABLE sed.RegistreChronologique ALTER COLUMN [SuiteDe] nvarchar(40) NULL;
ALTER TABLE sed.RegistreChronologique ALTER COLUMN [Signature] nvarchar(120) NOT NULL;
ALTER TABLE sed.RegistreChronologique ALTER COLUMN [CertifieLe] datetime2(3) NOT NULL;
ALTER TABLE sed.RegistreChronologique ALTER COLUMN [CertifiePar] nvarchar(80) NOT NULL;

GO
-- Ce qui a ete defait est refait a l'identique, sous le meme nom.

-- sed.AnomalieGed
ALTER TABLE sed.AnomalieGed WITH CHECK ADD CONSTRAINT [CK_AnomalieGed_Nature] CHECK ([Nature]=N'VIDIGED' OR [Nature]=N'ALTERE' OR [Nature]=N'ILLISIBLE' OR [Nature]=N'ABSENT');

-- sed.DocumentGed
ALTER TABLE sed.DocumentGed ADD CONSTRAINT [UQ_DocumentGed_Numero] UNIQUE NONCLUSTERED ([Numero]);
ALTER TABLE sed.DocumentGed WITH CHECK ADD CONSTRAINT [CK_DocumentGed_Origine] CHECK ([Origine]=N'REPRIS' OR [Origine]=N'RECU' OR [Origine]=N'PRODUIT');
CREATE NONCLUSTERED INDEX [IX_DocumentGed_Entite] ON sed.DocumentGed ([TypeEntite], [IdEntite]);
CREATE NONCLUSTERED INDEX [IX_DocumentGed_Source] ON sed.DocumentGed ([Reference], [IdSource]);

-- sed.Purge
ALTER TABLE sed.Purge WITH CHECK ADD CONSTRAINT [CK_Purge_Origine] CHECK ([Origine]=N'nuit' OR [Origine]=N'agent');
CREATE NONCLUSTERED INDEX [IX_Purge_Greffe] ON sed.Purge ([CodeGreffe], [DebutLocal] DESC);

-- sed.PurgeDemande
ALTER TABLE sed.PurgeDemande WITH CHECK ADD CONSTRAINT [CK_PurgeDemande_Decision] CHECK ([Decision]=N'gardee' OR [Decision]=N'purgee');
ALTER TABLE sed.PurgeDemande WITH CHECK ADD CONSTRAINT [CK_PurgeDemande_Motif] CHECK ([Decision]=N'gardee' AND [Motif] IS NOT NULL OR [Decision]=N'purgee' AND [Motif] IS NULL);
CREATE NONCLUSTERED INDEX [IX_PurgeDemande_Numero] ON sed.PurgeDemande ([Numero]);

-- sed.RegistreChronologique
ALTER TABLE sed.RegistreChronologique ADD CONSTRAINT [UQ_RegistreChronologique_Numero] UNIQUE NONCLUSTERED ([Numero]);
ALTER TABLE sed.RegistreChronologique WITH CHECK ADD CONSTRAINT [CK_RegistreChronologique_Periode] CHECK ([Au]>=[Du]);

-- R4 : un index pour chaque cle etrangere qui n'en avait pas (2).
CREATE INDEX [IX_CourrielDocument_IdCourriel] ON sed.CourrielDocument ([IdCourriel]);           -- FK_CourrielDocument_Courriel
CREATE INDEX [IX_RegistreChronologique_IdCle] ON sed.RegistreChronologique ([IdCle]);           -- FK_RegistreChronologique_Cle
