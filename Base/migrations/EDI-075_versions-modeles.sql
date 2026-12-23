-- EDI-075 : LES VERSIONS DES MODELES DE COURRIERS ecrites dans la V3 (ecran « Modèles de courriers », conv-3072, 22/12/2026 ; demande de
-- l'utilisateur, conv-3050 : modifier les courriers sans Word).
-- apres: EDI-900, SOC-900, SOC-006_gestion
--
-- La V2 : un modele « RIG .html » est une archive de sa GED (MAQUETTE.MQTT_NUM_DOCUMENT), reecrite en entier par Word a chaque modification,
-- sans historique : le texte d'avant est perdu. La V3 garde le modele repris de la V2 comme version 1 (il reste dans v2.GED_RIG, jamais
-- modifie) et ajoute ici une ligne par enregistrement, a partir de la version 2. La plus recente est celle que la V3 fabrique
-- (Serveur\Socle\Editions\MoteurModelesHtml.cs, ModeleAsync). Revenir a une version = en enregistrer une nouvelle au meme texte : aucune
-- ligne n'est modifiee ni supprimee.
--
-- Pas dans v2.GED_RIG : un nouveau transfert efface et recree les tables v2.* (Serveur\Recopie\CopieTelleQuelle.cs), et RIG v2 continue
-- de lire SON modele pendant la beta. CodeMaquette designe MAQUETTE.MQTT_CODE_MAQUETTE ; la cle etrangere viendra avec edi.Maquette
-- (docs/reconstruction/modele-v3/modele-cible.md, 4.13).
CREATE TABLE edi.VersionModele (
    Id            int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_VersionModele PRIMARY KEY,
    CodeMaquette  nvarchar(40)  NOT NULL,
    Numero        int           NOT NULL CONSTRAINT CK_VersionModele_Numero CHECK (Numero >= 2),  -- 1 : le modele repris de la V2
    Corps         nvarchar(max) NOT NULL,  -- le texte du modele (maquette.ht2) : styles et corps, champs et passages repetes compris
    Resume        nvarchar(400) NOT NULL,  -- « 2 paragraphes modifiés », montre dans la liste des versions
    IdCompte      int           NOT NULL CONSTRAINT FK_VersionModele_Compte REFERENCES soc.Compte (Id),
    EnregistreLe  datetime2(3)  NOT NULL CONSTRAINT DF_VersionModele_EnregistreLe DEFAULT SYSDATETIME(),
    CONSTRAINT UQ_VersionModele_CodeMaquette_Numero UNIQUE (CodeMaquette, Numero)
);
CREATE INDEX IX_VersionModele_IdCompte ON edi.VersionModele (IdCompte);
GO
-- Le journal des gestes (SOC-016) : 6 ans, comme les autres familles hors facturation.
INSERT INTO soc.FamilleJournal (Famille, Libelle, Facturation, ConservationAns) VALUES
    ('modele-courrier', 'Modele de courrier', 0, 6);
