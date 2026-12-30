-- EDI-219 : CE QUE LE PORTAIL DES SURETES MOBILIERES A RECU D'UNE HYPOTHEQUE MARITIME (lot 19 du plan-30d57fd7, 30/12/2026).
-- apres: EDI-115_equivalence-code, EDI-900, PCOL-002_modele-cible, RCS-013_suretes
--
-- RIG v2 le tient sur l'inscription (INEDT_ETAT_TRAITEMENT, INEDT_DATE_TRAITEMENT, INEDT_UUID), vide pour les autres types. Ici une ligne par inscription suivie : son etat dit ce qui reste a envoyer, et le
-- numero que le portail lui a donne sert a la modifier ou a la radier. Ecrivains : Serveur/Socle/EcransGeneres/EtatMaritimeV2.cs (les gestes de l'agent), Serveur/Socle/Echanges/HypothequesMaritimes.cs (l'envoi).
CREATE TABLE edi.EnvoiHypothequeMaritime (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_EnvoiHypothequeMaritime PRIMARY KEY,
    IdSurete int NOT NULL CONSTRAINT FK_EnvoiHypothequeMaritime_Surete REFERENCES rcs.Surete (Id) CONSTRAINT UQ_EnvoiHypothequeMaritime_IdSurete UNIQUE,
    Etat nvarchar(20) NOT NULL CONSTRAINT CK_EnvoiHypothequeMaritime_Etat CHECK (Etat IN (N'Nouveau', N'EnvoyeBlockchain', N'Modifie', N'Radie', N'ModifieEtRadie')),   -- les mots de RIG v2
    TraiteLe datetime2(3) NULL,                 -- le dernier changement d'etat
    Uuid nvarchar(512) NULL,                    -- le numero donne par le portail ; vide : il ne la connait pas encore
    TableV2 nvarchar(128) NULL,
    IdV2 nvarchar(50) NULL
);
CREATE UNIQUE INDEX UX_EnvoiHypothequeMaritime_IdV2 ON edi.EnvoiHypothequeMaritime (TableV2, IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_EnvoiHypothequeMaritime_Etat ON edi.EnvoiHypothequeMaritime (Etat);
