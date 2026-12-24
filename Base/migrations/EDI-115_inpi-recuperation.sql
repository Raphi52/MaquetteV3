-- apres: EDI-900, SOC-900
-- EDI-115 : ce que la V3 a RECUPERE sur l'API de l'INPI, et l'ACCUSE qu'elle lui en a donne (lot 15 du plan-9ec7f16d, 23/12/2026).
--
-- La V2 n'en garde rien de propre : elle retient le fichier recu (FICHIER_ENTRANT) et note la reponse de l'INPI dans FICENT_ERREUR ; un arret
-- entre les deux laisse un depot recu et jamais accuse. Ici, une ligne par depot et par version : la reprise sait ce qui est recu, ce dont
-- l'accuse est parti, et ce dont on ne sait pas s'il est arrive (AccuseTenteLe sans AccuseLe : on interroge l'INPI avant de recommencer).
-- Serveur/Socle/Echanges/InpiConnecteur.cs.
CREATE TABLE edi.RecuperationInpi (
    Id            int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_RecuperationInpi PRIMARY KEY,
    CodeEdi       nvarchar(20)   NOT NULL,  -- INPI_FORMA, INPI_FORMA_MAJ, INPI_DAS, INPI_DAS_MAJ, INPI_DCA, INPI_DCA_MAJ
    CodeGreffe    nvarchar(20)   NOT NULL,
    IdDemande     int            NOT NULL,  -- « id » de la demande de validation chez l'INPI
    Version       nvarchar(40)   NOT NULL,  -- son « updated » : une regularisation revient sous le meme id
    RecuLe        datetime2(3)   NOT NULL,
    Refus         nvarchar(4000) NULL,      -- pourquoi la V3 ne l'a pas pris (l'accuse le dit a l'INPI)
    AccuseTenteLe datetime2(3)   NULL,
    AccuseLe      datetime2(3)   NULL,
    CONSTRAINT UQ_RecuperationInpi_Demande UNIQUE (CodeEdi, IdDemande, Version),
    CONSTRAINT CK_RecuperationInpi_Accuse CHECK (AccuseLe IS NULL OR AccuseTenteLe IS NOT NULL)
);
CREATE INDEX IX_RecuperationInpi_AAccuser ON edi.RecuperationInpi (CodeGreffe, CodeEdi) WHERE AccuseLe IS NULL;
