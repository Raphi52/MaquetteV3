-- apres: REC-001
-- REC-013 : le CATALOGUE DES BASES VIDIGED de l'ancien RIG (COMMUN_RIG.dbo.VIDIGED_BASE), transfere TEL QUEL dans le schema commun
-- de la base V3 du greffe, comme les tables de REC-001_base-commune.sql. Lot 20 du plan-0b5d53ce, 04/12/2026.
--
-- Pourquoi : le titre executoire d'une injonction de payer (SURVIP TrtTitreExecu, IPSUIVI) relit le PDF de l'ordonnance NUMERISEE
-- dans VidiGED. RIG v2 y va par ce catalogue (RigVidigedbase.GetRigVidigedbase(code greffe, « JUDICIAIRE ») : serveur, base, compte
-- de lecture directe et son mot de passe chiffre -- RigMetierService\Vidiged\VidiGedReadOnly.cs:17-54 ; RigTools\TOOLS\
-- RigVidiged.cs:73-99), puis lit le fichier .bin du support (CD.CHEMIN) a l'emplacement du document (VidiGedReadOnly.cs:57-111) :
-- Serveur\Socle\EcransGeneres\TitreExecutoireV2.cs fait de meme a partir de cette table.
--
-- Comment : colonnes, types, tailles et NULL de la classe generee de RIG v2
-- (D:\RigApplication\Source\Outils\DLL\RigTools\SQL\COMMON\VIDIGED_BASE.cs:40-134), cle VIDB_ID_VIDB en IDENTITY (HaveAutoIdentity,
-- :15-18) ; reprise par Serveur\Recopie\RepriseCommune.cs (famille Commun), controlee colonne par colonne par tests\RepriseCommuneCheck.
-- Les mots de passe restent CHIFFRES comme dans la V2 (RigStringTools.RigCrypter) : la V3 ne les dechiffre qu'au moment de lire.

IF SCHEMA_ID(N'commun') IS NULL EXEC (N'CREATE SCHEMA [commun]');
GO

CREATE TABLE commun.VIDIGED_BASE (
    VIDB_ID_VIDB            int             IDENTITY(1, 1) NOT NULL CONSTRAINT PK_commun_VIDIGED_BASE PRIMARY KEY,
    VIDB_CODE_GREFFE        varchar(16)     NOT NULL,
    VIDB_NOM                varchar(50)     NOT NULL,
    VIDB_NOMBASE_BD         varchar(40)     NOT NULL,
    VIDB_SERVEUR_BD         varchar(40)     NOT NULL,
    VIDB_USER_BD            varchar(20)     NOT NULL,
    VIDB_PWD_BD             varchar(40)     NOT NULL,
    VIDB_WRITABLE           bit             NOT NULL,
    VIDB_GUID_DOSSIER       varchar(40)     NULL,
    VIDB_USER_DIRECT        varchar(20)     NULL,
    VIDB_PWD_DIRECT         varchar(40)     NULL,
    VIDB_MUTEX              varchar(80)     NULL,
    VIDB_REPLIQUEE          bit             NOT NULL CONSTRAINT DF_commun_VIDIGED_BASE_REPLIQUEE DEFAULT (0)
);
