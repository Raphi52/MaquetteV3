-- Les lettres de relance et le passage en perte (Apres/PROC_FIMP.gestes, lot 25 du plan-30d57fd7, 01/01/2027) : les affaires des factures, les articles des frais
-- de 1re et de 3e relance (10,00 HT) et les réglages de RIG v2 (FIMP_*, EXPRESSO_MODE_PAIEMENT_*). Posés après les autres jeux : ils liraient ces articles.
-- L'avoir des frais lit la ligne d'edition de la facture (AvoirV2.LigneFactureAsync) : les colonnes que Apres/PROC_GCOM.sql ajoute aussi.
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_DESTINATION_PHYSIQUE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_DESTINATION_PHYSIQUE varchar(50) NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_REGLE_DESTINATAIRE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_REGLE_DESTINATAIRE varchar(10) NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_PERSONNALISATION') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_PERSONNALISATION varchar(max) NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_SCEAU') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_SCEAU varchar(255) NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_TEXTE_PARAMETRE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_TEXTE_PARAMETRE varchar(max) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ID_LGEDT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ID_LGEDT int NULL;
-- fix-ok: les factures du jeu n'avaient ni adresse de base ni auteur (mesuré au banc : « Factures non jointes »), et la base ni PERTE ni PROFI (FK_Encaissement_ModePaiement).
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_NUM_DIAGNOSTIQUE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_NUM_DIAGNOSTIQUE int NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_NOMBRE_MODIF') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_NOMBRE_MODIF bit NULL;
EXEC sp_executesql N'
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES (2100701, ''20260101'', ''RELANCE A''), (2100702, ''20260101'', ''RELANCE B''), (2100704, ''20260101'', ''RELANCE D'');
-- Le solde de chaque affaire se lit par les lignes de ses factures (GestesGestionCommerciale.SoldeAsync).
UPDATE jeu.LigneFacture SET IdAffaire = 2100701, IdClient = 2100601, NumeroDemande = ''DFIMP0001'' WHERE NumeroFacture = ''FIMPF1'';
INSERT INTO jeu.LigneFacture (Id, IdAffaire, IdClient, NumeroFacture, NumeroDemande, Libelle, PrixUnitaire, Quantite, MontantBodacc, MontantInpi, MontantAutre, TauxTva, MontantTtc) VALUES
    (2100955, 2100701, 2100601, ''FIMPF2'', ''DFIMP0001'', ''Dépôt'', 416.67, 1, 0, 0, 0, 20, 500.00), (2100956, 2100704, 2100604, ''FIMPF9'', ''DFIMP0004'', ''Dépôt'', 50, 1, 0, 0, 0, 20, 60.00),
    (2100957, 2100704, 2100604, ''FIMPF10'', ''DFIMP0004'', ''Dépôt'', 58.33, 1, 0, 0, 0, 20, 70.00), (2100958, 2100704, 2100604, ''FIMPF8'', ''DFIMP0004'', ''Dépôt'', 41.67, 1, 0, 0, 0, 20, 50.00);
SET IDENTITY_INSERT rcs.Adresse ON; INSERT INTO rcs.Adresse (Id, NomVoie, CodePostal, Localite, Pays) VALUES (2100621, ''10 rue des Impayés'', ''38000'', ''GRENOBLE'', ''FRA''); SET IDENTITY_INSERT rcs.Adresse OFF;
UPDATE fac.Facture SET IdAdresse = 2100621, IdCompte = (SELECT MIN(Id) FROM soc.Compte) WHERE NumeroFacture IN (''FIMPF1'', ''FIMPF2'', ''FIMPF10'');
INSERT INTO fac.ModePaiement (Code, Libelle, EstActif, TypeMode) SELECT v.c, v.l, 1, ''DIV'' FROM (VALUES (''PERTE'', ''Passage en perte''), (''PROFI'', ''Passage en profit'')) AS v (c, l)
    WHERE NOT EXISTS (SELECT 1 FROM fac.ModePaiement AS m WHERE m.Code = v.c);
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle)
    SELECT v.Id, v.Code, v.Libelle, CASE v.Id WHEN 2100973 THEN 0 ELSE 10.00 END, ''PR'', ''20240501'', ''A'', a.IdGroupeArticle
    FROM (VALUES (2100971, ''26-TFREL1'', ''Frais de première relance.''), (2100973, ''26-TFREL3'', ''Frais de troisième relance.'')) AS v (Id, Code, Libelle)
    CROSS JOIN (SELECT IdGroupeArticle FROM fac.Article WHERE Id = 2603102) AS a;
SET IDENTITY_INSERT fac.Article OFF;
DELETE FROM soc.Reglage WHERE Code IN (''FIMP_ARTICLES_TITRES_RELANCE'', ''FIMP_FRAIS_RELANCE_FREQUENCE'', ''FIMP_JOINDRE_FACTURE'', ''FIMP_MODE_PAIEMENT_PERTE'',
    ''EXPRESSO_MODE_PAIEMENT_PERTE'', ''EXPRESSO_MODE_PAIEMENT_PROFIT'');
INSERT INTO soc.Reglage (Code, Libelle, Valeur) SELECT v.c, ''Banc EcransGeneresBase lot 25 (plan-30d57fd7)'', v.v FROM (VALUES (''FIMP_ARTICLES_TITRES_RELANCE'', ''26-TFREL1;26-TFREL3''), (''FIMP_FRAIS_RELANCE_FREQUENCE'', ''RELANCE''),
    (''FIMP_JOINDRE_FACTURE'', ''O''), (''FIMP_MODE_PAIEMENT_PERTE'', ''PERTE''), (''EXPRESSO_MODE_PAIEMENT_PERTE'', ''PERTE''), (''EXPRESSO_MODE_PAIEMENT_PROFIT'', ''PROFI'')) AS v (c, v);
-- Les relances par courriel (blocs 13 a 16) : FIMPH a une adresse Amitel sans adresse postale, FIMPI une adresse hors Amitel et une adresse postale.
-- Le titre de la 3e relance a une composition : un article de courrier (26-TFRBC) et un article fixe (26-TFRBF).
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Type, Statut, Groupe, ReleveFacture, EstComptePc, EstCompteWeb, Email) VALUES
    (2100606, ''FIMPH'', ''411FIMPH'', ''DIVERS RELANCE H'', ''D'', ''A'', ''ST'', 0, 0, 0, ''relance.banc@amitel.fr''),
    (2100607, ''FIMPI'', ''411FIMPI'', ''DIVERS RELANCE I'', ''D'', ''A'', ''ST'', 0, 0, 0, ''relance.banc@amitel.fr;client@exemple.fr'');
INSERT INTO jeu.ClientAdresse (Id, IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut) VALUES (2100612, 2100607, ''6 PLACE DES RELANCES'', NULL, ''69002'', ''LYON'', 1);
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES (2100707, ''20260101'', ''RELANCE H''), (2100708, ''20260101'', ''RELANCE I'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, IdSurete, Nom, CreeLe, ValideeLe, IdDemandeMere, IdAffaire) VALUES
    (2100809, ''DFIMP0009'', ''V'', ''FIMP'', 0, NULL, ''RELANCE H'', ''20260101'', ''20260101'', NULL, 2100707), (2100810, ''DFIMP0010'', ''V'', ''FIMP'', 0, NULL, ''RELANCE I'', ''20260101'', ''20260101'', NULL, 2100708);
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, MontantTtc, DateFacture, NiveauRelance, DateComptabilisation) VALUES
    (''FIMPH1'', ''DFIMP0009'', 2100606, 80.00, ''20260105'', 2, ''20260106''), (''FIMPI1'', ''DFIMP0010'', 2100607, 90.00, ''20260105'', 2, ''20260106'');
INSERT INTO jeu.LigneFacture (Id, IdAffaire, IdClient, NumeroFacture, NumeroDemande, Libelle, PrixUnitaire, Quantite, MontantBodacc, MontantInpi, MontantAutre, TauxTva, MontantTtc) VALUES
    (2100959, 2100707, 2100606, ''FIMPH1'', ''DFIMP0009'', ''Dépôt'', 66.67, 1, 0, 0, 0, 20, 80.00), (2100960, 2100708, 2100607, ''FIMPI1'', ''DFIMP0010'', ''Dépôt'', 75, 1, 0, 0, 0, 20, 90.00);
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle)
    SELECT v.Id, v.Code, v.Libelle, v.Prix, ''PR'', ''20240501'', ''A'', a.IdGroupeArticle
    FROM (VALUES (2100974, ''26-TFRBC'', ''Frais postaux de la relance'', 5.00), (2100975, ''26-TFRBF'', ''Frais fixes de la relance'', 40.00)) AS v (Id, Code, Libelle, Prix)
    CROSS JOIN (SELECT IdGroupeArticle FROM fac.Article WHERE Id = 2603102) AS a;
SET IDENTITY_INSERT fac.Article OFF;
UPDATE fac.Article SET TypeArticle = ''TI'' WHERE Id = 2100973;
INSERT INTO fac.ArticleComposant (IdArticle, IdArticleCompris, Quantite) VALUES (2100973, 2100974, 1), (2100973, 2100975, 1);
-- v2.EMAIL_MODEL et v2.DEMANDE_EDITION_EMAIL : les colonnes de Jeux/PROC_RELCLI.sql, joue avant.
INSERT INTO v2.EMAIL_MODEL (EMAILMOD_TYPE, EMAILMOD_SUJET, EMAILMOD_CORPS, EMAILMOD_FROM, EMAILMOD_CORPS_HTML, EMAILMOD_COPY_TO) VALUES
    (''RELFACT'', ''Relance facture'', N''Bonjour,'' + CHAR(13) + CHAR(10) + N''facture $$demande.facture.factu_numero_facture.'', '''', 1, '''');
DELETE FROM soc.Reglage WHERE Code IN (''FIMP_ENVOI_COURRIEL'', ''FIMP_MODEL_EMAIL_DEFAUT'', ''FIMP_ARTICLES_FRAIS_COURRIER'', ''EXPRESSO_RELEVE_MAIL_ENVOI'', ''EXPRESSO_RELEVE_MAIL_COPIE'');
INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES (''FIMP_ENVOI_COURRIEL'', ''Banc EcransGeneresBase lot 25 (plan-30d57fd7)'', ''N''),
    (''FIMP_MODEL_EMAIL_DEFAUT'', ''Banc EcransGeneresBase lot 25 (plan-30d57fd7)'', ''AUCUN''), (''FIMP_ARTICLES_FRAIS_COURRIER'', ''Banc EcransGeneresBase lot 25 (plan-30d57fd7)'', ''TFRBC;806'');
';
