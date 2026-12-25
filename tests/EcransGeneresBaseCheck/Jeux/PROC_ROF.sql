-- Ses lignes sont celles de PROC_EDI_MOF.sql (la demande RY 9120006) : un seul jeu pour les trois écrans du lot 9 du plan-9ec7f16d.
-- Ce que les immatriculations et les radiations d'office lisent et écrivent depuis le lot 23 du plan-9ec7f16d (24/12/2026) : l'avis de l'URSSAF, les salariés et le début de l'établissement.
IF OBJECT_ID(N'v2.AVISIR') IS NULL
    CREATE TABLE v2.AVISIR (AVSIR_ID_AVSIR int NOT NULL PRIMARY KEY, AVSIR_SIREN varchar(9) NULL, AVSIR_DATERECU datetime NULL, AVSIR_DATEEVT varchar(14) NULL, AVSIR_EVENEMENT varchar(3) NULL, AVSIR_MOTIFS_EMETTEUR varchar(max) NULL);
IF COL_LENGTH(N'v2.AVISIR', 'AVSIR_INHIBE_EVENEMENT') IS NULL ALTER TABLE v2.AVISIR ADD AVSIR_INHIBE_EVENEMENT bit NOT NULL CONSTRAINT DF_AVISIR_INHIBE DEFAULT 0;
-- La liste annuelle de l'INSEE (lot 30 du plan-9ec7f16d, 25/12/2026) : proposé ; ses refus : avis écarté, établissement secondaire (AC), avis reçu avant la réimmatriculation.
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (9130111, ''Physique''), (9130112, ''Physique''), (9130113, ''Physique''), (9130114, ''Physique'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, Civilite, Patronyme, Prenom) VALUES (9130111, 9130111, 9120001, ''M.'', N''MICRO'', N''Paul''), (9130112, 9130112, 9120001, ''M.'', N''ECARTE'', N''Jean''),
    (9130113, 9130113, 9120001, ''M.'', N''AGENTCO'', N''Luc''), (9130114, 9130114, 9120001, ''M.'', N''REVENU'', N''Marc'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (9130111, 9130111, ''A1'', ''2019A91301'', ''913011101'', ''20190115'', ''C'', 0, ''20190115'', ''1'', 0, 0, 1, 0, 0), (9130112, 9130112, ''A1'', ''2019A91302'', ''913011202'', ''20190115'', ''C'', 0, ''20190115'', ''1'', 0, 0, 1, 0, 0),
    (9130113, 9130113, ''AC'', ''2019AC9133'', ''913011303'', ''20190115'', ''C'', 0, ''20190115'', ''1'', 0, 0, 1, 0, 0), (9130114, 9130114, ''A1'', ''2026A91304'', ''913011404'', ''20260301'', ''C'', 0, ''20260301'', ''1'', 0, 0, 1, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO v2.AVISIR (AVSIR_ID_AVSIR, AVSIR_SIREN, AVSIR_DATERECU, AVSIR_DATEEVT, AVSIR_EVENEMENT, AVSIR_MOTIFS_EMETTEUR, AVSIR_INHIBE_EVENEMENT) VALUES
    (9130001, ''913011101'', ''20260219'', ''2025-12-31'', ''90P'', ''Sortie du dispositif'', 0), (9130002, ''913011202'', ''20260219'', ''2025-12-31'', ''90P'', ''Sortie du dispositif'', 1),
    (9130003, ''913011303'', ''20260219'', ''2025-12-31'', ''90P'', ''Sortie du dispositif'', 0), (9130004, ''913011404'', ''20260219'', ''2025-12-31'', ''90P'', ''Sortie du dispositif'', 0);';
