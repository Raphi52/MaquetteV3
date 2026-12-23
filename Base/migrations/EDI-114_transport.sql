-- apres: EDI-900_regles-modele, EDI-001_bodacc-transmission
-- EDI-114 -- LE TRANSPORT DES FICHIERS SORTANTS (lot 14 du plan-9ec7f16d, 23/12/2026 ; Serveur/Socle/Echanges/TransportFichiers.cs).
-- Une ligne par fichier confié au transport du partenaire (CFT, SFTP) : c'est elle qui empêche le double envoi. Elle est écrite AVANT le dépôt ; une reprise après
-- panne la relit et sait si le fichier est parti. La V2 (EdiSortant.EnvoyerFichier, EdiSortant.cs:430-503) n'avait que l'état du fichier, changé après le dépôt :
-- une coupure entre les deux renvoyait le fichier. Base commune.
CREATE TABLE edi.Transport (
    IdFichier    int            NOT NULL CONSTRAINT PK_Transport PRIMARY KEY CONSTRAINT FK_Transport_Fichier REFERENCES edi.FichierSortant (Id),
    Empreinte    binary(32)     NOT NULL,  -- SHA-256 des octets confiés : le fichier ne change plus après
    Dossier      nvarchar(400)  NOT NULL,  -- le dossier surveillé par le transport
    Essai        int            NOT NULL CONSTRAINT DF_Transport_Essai DEFAULT 1 CONSTRAINT CK_Transport_Essai CHECK (Essai >= 1),
    ReserveLe    datetime2(3)   NOT NULL,  -- le fichier est prêt à côté du dossier, pas encore dedans
    DeposeLe     datetime2(3)   NULL,      -- le fichier est entré dans le dossier : le transport peut l'avoir pris
    RetourLe     datetime2(3)   NULL,      -- l'accusé du transport est lu
    EstReussi    bit            NULL,      -- ce que dit l'accusé (« Resultat=1 »)
    IdEnvoi      nvarchar(128)  NULL,      -- FICSOR_IDT_CFT (« Id= »)
    InfosEnvoi   nvarchar(128)  NULL,      -- FICSOR_IDF_CFT (« Infos= »)
    CONSTRAINT CK_Transport_Retour CHECK ((RetourLe IS NULL AND EstReussi IS NULL) OR (RetourLe IS NOT NULL AND EstReussi IS NOT NULL AND DeposeLe IS NOT NULL))
);
