-- EDI-106 : LES MODELES « LOT 1 » DE RIG v2 repris dans la base V3 (lot 6 du plan-9ec7f16d, 23/12/2026 : lettres de reclamation et de retour des
-- comptes annuels ARECLAREJ_6_IMP, ARECLAREJ_7_IMP, ARECLARET_8_IMP, bordereau d'inscription BORDACTE_1_IMP).
-- apres: EDI-900, SOC-900
--
-- La V2 : une edition RIG_LOT_UN (RigEditionLot2\Generation\PlugIn_G_RIG_LOT_UN.cs) fusionne un modele qui n'est dans AUCUNE base : un fichier du dossier
-- d'edition du greffe (GREFFE.GRF_PATH_MAQUETTE_LOT1, \\ged2\PartageEdition$\<greffe>\maquettes), a defaut celui du dossier Commun
-- (RigTools\TOOLS\RigGreffe.cs, GetMaquetteLot1) : « <code>.docx » s'il y est, sinon « <code>.ht2 » et son dossier « <code>_fichiers »
-- (RigMetier\Edition\LigneEdition.cs, FusionnerDocument). Chaque greffe a les siens (releve du 23/12/2026 : une dizaine de versions differentes de
-- ARECLAREJ_7). La V3, qui ne lit rien hors de sa base, les reprend ici (Serveur\Socle\Editions\ModelesLotUn.cs, ReprendreAsync).
-- Pas dans v2.MAQUETTE ni v2.GED_RIG : un nouveau transfert efface et recree les tables v2.*. A cote de edi.VersionModele et edi.ModeleCourrier, en
-- attendant edi.Maquette (docs/reconstruction/modele-v3/modele-cible.md, 4.13).
--
-- Une ligne par modele et par version : une reprise qui relit le meme contenu (meme empreinte) n'ajoute rien ; un modele change ajoute une version,
-- l'ancienne reste ; la fabrication prend la plus recente.
CREATE TABLE edi.ModeleLotUn (
    Id        int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ModeleLotUn PRIMARY KEY,
    Code      nvarchar(40)   NOT NULL,  -- DEMANDE_EDITION.DMNED_CODE_MAQUETTE : ARECLAREJ_7_IMP
    Version   int            NOT NULL CONSTRAINT CK_ModeleLotUn_Version CHECK (Version >= 1),
    Fichier   nvarchar(260)  NOT NULL,  -- « ARECLAREJ_7_IMP.docx » : un modele Word ; « ARECLAREJ_7_IMP.ht2 » : un modele HTML
    Contenu   varbinary(max) NOT NULL,  -- le .docx tel quel ; pour un .ht2, l'archive ZIP du .ht2 et de son dossier « _fichiers »
    Empreinte binary(32)     NOT NULL,  -- SHA-256 des noms et des octets repris
    Origine   nvarchar(400)  NOT NULL,  -- le chemin d'ou la reprise l'a lu
    ReprisLe  datetime2(3)   NOT NULL CONSTRAINT DF_ModeleLotUn_ReprisLe DEFAULT SYSDATETIME(),
    CONSTRAINT UQ_ModeleLotUn_Code_Version UNIQUE (Code, Version)
);
