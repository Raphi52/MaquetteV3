-- « Radiation d'office » sur l'avis de l'URSSAF, et la mention d'office d'un commerçant (lot 23 du plan-9ec7f16d, 24/12/2026). Posé juste avant les gestes. Identifiants 91201xx, noms fictifs.
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (9120111, ''Physique'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, Civilite, Patronyme, NomUsage, Prenom) VALUES (9120111, 9120111, 9120001, ''M.'', N''AVISEE'', N''DUBOIS'', N''Lise'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (9120111, 9120111, ''A1'', ''2018A91221'', ''912011102'', ''20180115'', ''C'', 0, ''20180115'', ''1'', 0, 0, 1, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME, ETBLS_NUM_ORDRE) VALUES (9120311, 9120001, 9120111, ''EPP'', 0, 1), (9120062, 9120001, 9120006, ''EPM'', 0, 1);
INSERT INTO v2.AVISIR (AVSIR_ID_AVSIR, AVSIR_SIREN, AVSIR_DATERECU, AVSIR_DATEEVT, AVSIR_EVENEMENT, AVSIR_MOTIFS_EMETTEUR) VALUES
    (9120001, ''912011102'', ''20251101'', ''20250930'', ''90P'', ''Avis plus ancien.''), (9120002, ''912011102'', ''20251201'', ''20251130'', ''90P'', ''Radiation notifiee par un avis de test.''), (9120003, ''912011102'', ''20251215'', ''20251130'', ''51P'', ''Autre avis.'');';
