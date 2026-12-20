-- SOC-064 : les GABARITS D'EN-TETE ET DE FIN des documents REDA du greffe (minute, projet, grosse, expedition, copie), repris dans la base V3
-- (lot 4 du plan-e9308773, 19/12/2026 : « Impression des minutes (REDA) », docs\reconstruction\couverture-v2\editions.md ; decision de
-- Raphael Vilain, conv-2904 : « reprendre les gabarits REDA en base et assembler avec le Word du poste »).
--
-- La V2 : RIG v2 encadre le jugement redige de deux documents Word, « $edi_Entete_<Type>.doc » et « $edi_Fin_<Type>.doc »
-- (RigEditionLot2\REDA\TemplateDocumentREDA.cs:268-288, _GetCheminDebutFinDocument). Il les cherche d'abord dans sa base (PARAMETRE_EDITION
-- « Entete_<Type> » / « Fin_<Type> », leur MAQUETTE, sa GED : aucun dans RIG_DEV, mesure du 19/12/2026), sinon dans le dossier
-- <REDA_MAIN_PATH>\<greffe>\Editions du serveur qui fabrique les minutes (C:\RIG\Reda\ dans RIG_DEV). Ces fichiers ne sont donc dans AUCUNE
-- base : la V3, qui ne lit rien hors de sa base, les reprend ici (Serveur\Socle\Editions\MinutesAudience.cs, GabaritsReda.ReprendreAsync).
-- Pas dans v2.MAQUETTE ni v2.GED_RIG : un nouveau transfert efface et recree les tables v2.* (Serveur\Recopie\CopieTelleQuelle.cs:437).
--
-- Une ligne par fichier et par version : une reprise qui relit les memes octets (meme empreinte) n'ajoute rien ; un fichier change ajoute
-- une version, l'ancienne reste ; la fabrication prend la plus recente (comme GedRig.GetLatestVersion de RIG v2).
CREATE TABLE soc.GabaritReda (
    Id           int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_GabaritReda PRIMARY KEY,
    TypeEdition  varchar(20)    NOT NULL,  -- eTypeEdition de RIG v2 : Projet, Minute, Grosse, Expedition, Copie
    Partie       varchar(6)     NOT NULL CONSTRAINT CK_GabaritReda_Partie CHECK (Partie IN ('Entete', 'Fin')),
    Version      int            NOT NULL,
    NomFichier   nvarchar(260)  NOT NULL,  -- « $edi_Entete_Minute.doc »
    Fichier      varbinary(max) NOT NULL,  -- le document Word, octet pour octet
    Empreinte    char(32)       NOT NULL,  -- MD5 du fichier, en hexadecimal
    Origine      nvarchar(400)  NOT NULL,  -- le chemin d'ou la reprise l'a lu
    ReprisLe     datetime2(0)   NOT NULL CONSTRAINT DF_GabaritReda_ReprisLe DEFAULT SYSDATETIME(),
    CONSTRAINT UQ_GabaritReda UNIQUE (TypeEdition, Partie, Version)
);
