-- EDI-076 : LES COURRIERS CREES DANS LA V3 (ecran « Modèles de courriers », conv-3072, 22/12/2026 ; demande de l'utilisateur : creer un courrier neuf,
-- depuis une page blanche ou en copiant un modele, enregistre uniquement dans la V3).
-- apres: EDI-900, SOC-900, SOC-006_gestion, EDI-075_versions-modeles
--
-- La V2 : un modele neuf se creait dans Word, puis s'enregistrait a la main dans MAQUETTE, PARAMETRE_EDITION et COURRIER_JUDICIAIRE. La V3 le garde ici,
-- hors des tables v2.* (un nouveau transfert les efface et les recree, Serveur\Recopie\CopieTelleQuelle.cs). Une ligne par courrier : son texte de depart est sa version 1,
-- les suivantes vont dans edi.VersionModele (EDI-075) comme celles d'un modele repris ; Code n'y est jamais celui d'une v2.MAQUETTE (prefixe V3_).
-- EntiteSource : le genre de dossier d'ou il part, au code de RIG v2 que porte deja DEMANDE_EDITION.DMNED_CODE_ENTITE_SOURCE. CodeOrigine : le modele repris
-- dont il garde l'en-tete et les images (v2.MAQUETTE, jamais modifie) ; la cle etrangere viendra avec edi.Maquette (modele-cible.md, 4.13). Un courrier ne se
-- supprime pas (des lettres deja envoyees le citent) : il se retire (RetireLe), et se remet.
CREATE TABLE edi.ModeleCourrier (
    Id           int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ModeleCourrier PRIMARY KEY,
    Code         nvarchar(40)  NOT NULL CONSTRAINT UQ_ModeleCourrier_Code UNIQUE,
    Libelle      nvarchar(100) NOT NULL,
    EntiteSource varchar(16)   NOT NULL CONSTRAINT CK_ModeleCourrier_EntiteSource CHECK (EntiteSource IN ('INSTANCE', 'PROC_COLL', 'DOSSIER_RCS')),
    CodeOrigine  nvarchar(40)  NULL,      -- null : cree depuis une page blanche
    Corps        nvarchar(max) NOT NULL,  -- le texte de depart (la version 1), dans la forme de edi.VersionModele.Corps
    IdCompte     int           NOT NULL CONSTRAINT FK_ModeleCourrier_Compte REFERENCES soc.Compte (Id),
    CreeLe       datetime2(3)  NOT NULL CONSTRAINT DF_ModeleCourrier_CreeLe DEFAULT SYSDATETIME(),
    RetireLe     datetime2(3)  NULL       -- null : les dossiers le proposent
);
CREATE INDEX IX_ModeleCourrier_IdCompte ON edi.ModeleCourrier (IdCompte);
