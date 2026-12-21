-- apres: SOC-006_courriels
-- SED-008 « Envoyer un document produit par courriel et relancer les envois en échec » (lot 14 du plan-78e3a1ea, 21/12/2026).
--
-- CHAQUE ENVOI D'UN DOCUMENT : le courriel parti et l'edition dont il porte le document. RIG v2 garde ce lien dans
-- DEMANDE_EDITION_EMAIL_HISTO (DMEEH_ID_DMNED, DMEEH_ID_EMAILENV : un envoi par ligne, EditionLot2EnvoieMail.cs et
-- DemandeEditionEmail.ValiderEnvoiMail) et dans DEMANDE_EDITION.DMNED_ID_EMAIL_ENVOYE (le dernier), deux renvois vers SON
-- EMAIL_ENVOYE. Le courriel parti de la V3 est dans soc.CourrielEnvoye (SOC-006), dont les identifiants ne sont pas ceux
-- d'EMAIL_ENVOYE : ecrire l'un dans une colonne qui designe l'autre ferait lire a « Courriels envoyés » (TracesCourriels) le
-- courriel d'un autre. D'ou ce lien a part, une ligne par document et par envoi, jamais effacee (le menage de SOC-006 n'efface
-- que les traces, soc.TraceEnvoi).
CREATE TABLE sed.CourrielDocument (
    Id               int            IDENTITY(1, 1) NOT NULL CONSTRAINT PK_CourrielDocument PRIMARY KEY,
    IdCourriel       int            NOT NULL CONSTRAINT FK_CourrielDocument_Courriel REFERENCES soc.CourrielEnvoye (Id),
    IdEdition        int            NOT NULL,   -- v2.DEMANDE_EDITION.DMNED_ID_DMNED
    IdLigneCourriel  int            NULL,       -- v2.DEMANDE_EDITION_EMAIL.DMEEE_ID_DMEEE
    Lien             nvarchar(1000) NOT NULL,   -- le lien du document dans le courriel (EmailEnvoye._getLienHttp)
    EnvoyeLe         datetime       NOT NULL,
    Agent            varchar(80)    NULL        -- l'agent du geste ; null pour un passage de la file (traitement sans agent)
);
GO
CREATE INDEX IX_CourrielDocument_Edition ON sed.CourrielDocument (IdEdition);
