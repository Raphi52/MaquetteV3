-- « Registre des réquisitions » (RRME de RIG v2 ; débiteurs et inscriptions : PROC_ETATEND.sql) : un état d'avant 2023 (ITREU_1_IMP, facturé), un d'aujourd'hui (ETAT_ENDETTEMENT) le 31/12 à 18 h, édité
-- deux fois et compté une, au nom que le débiteur avait ; un ITREU du 01/01/1989, hors du mois ; un autre modèle, jamais. Les colonnes et les tables que RIG_DEV a et que le banc n'aurait pas (types de RIG_DEV, lus le 30/12/2026).
IF OBJECT_ID(N'v2.PRECISER_SELECTION') IS NULL CREATE TABLE v2.PRECISER_SELECTION (X_SLCTN_ID_LGEDT int NOT NULL, X_SLCTN_TYPE varchar(32) NOT NULL);
EXEC sp_executesql N'
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, EstEnCours, IdEntreprise) VALUES (5028101, ''D9902810001'', ''Réquisition'', ''V'', ''REQUI'', ''19881205'', 0, 5028001), (5028102, ''D9902810002'', ''État'', ''V'', ''LPLURI'', ''19881231'', 0, NULL),
    (5028103, ''D9902810003'', ''Réquisition'', ''V'', ''REQUI'', ''19890101'', 0, 5028001);
INSERT INTO jeu.LigneEditionV2 (LGEDT_ID_LGEDT, LGEDT_ID_DMND, LGEDT_CODE_MODELE_DOC, LGEDT_DATE_EDT) VALUES (5028101, 5028101, ''ITREU_1_IMP'', ''1988-12-05T14:30:00''), (5028102, 5028101, ''LTRAN_1_IMP'', ''1988-12-05T14:30:00''), (5028103, 5028103, ''ITREU_1_IMP'', ''1989-01-01T00:00:00'');
INSERT INTO v2.PRECISER_SELECTION (X_SLCTN_ID_LGEDT, X_SLCTN_TYPE) VALUES (5028101, ''C''), (5028101, ''T''), (5028101, ''ADRESSE''), (5028103, ''C'');
SET IDENTITY_INSERT rcs.CommandeEtatSurete ON;
INSERT INTO rcs.CommandeEtatSurete (Id, IdDemande, Objet, IdIdentite, TypesSurete, Etat) VALUES (5028201, 5028102, N''Entreprise'', 5028002, N''C'', N''4'');
SET IDENTITY_INSERT rcs.CommandeEtatSurete OFF;
INSERT INTO jeu.DemandeEditionV2 (DMNED_ID_DMNED, DMNED_ID_DMND, DMNED_CODE_PROCESSUS, DMNED_CODE_ENTITE_SOURCE, DMNED_VALEUR_ID_SOURCE, DMNED_DATE_CREATION, DMNED_DESIGNATION_DESTINATAIRE, DMNED_LIBELLE_SOURCE, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_HAS_NUMLRAR, DMNED_IS_NON_SUPPRESSIBLE, DMNED_HAS_NUMLR, DMNED_MASQUER_COFFRE_FORT) VALUES
    (5028201, 5028102, ''ETAT_ENDETTEMENT'', ''CMD_ETAT_END'', ''5028201'', ''1988-12-31T18:00:00'', ''Client du banc'', ''BETA, SON NOM D''''ALORS'', ''E'', ''État d''''endettement'', 0, 0, 0, 0), (5028202, 5028102, ''ETAT_ENDETTEMENT'', ''CMD_ETAT_END'', ''5028201'', ''1989-01-05T09:00:00'', ''Client du banc'', ''ENDETTEMENT BETA'', ''E'', ''État d''''endettement'', 0, 0, 0, 0);';
