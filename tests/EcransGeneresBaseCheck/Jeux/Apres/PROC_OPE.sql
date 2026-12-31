-- « Nouvelle ordonnance présidentielle » (PROC_OPE, lot 2 du plan-9ec7f16d, 22/12/2026) : les données posées JUSTE AVANT Apres/PROC_OPE.gestes (ces
-- gestes créent demandes et factures : joués avant, ils décaleraient les numéros des autres jeux). Identifiants 1 402 4xx et plus. Le banc est à la
-- date du jour : la saisine 2026 prend les compteurs 2026.
-- Codes affaire : OPA2 (report d'assemblée, OPRAG de RIG_DEV : événement RCS au paramétrage d'opération -> OPREQDAS), OPD2 (défendeur obligatoire,
-- sans événement RCS -> OPREQ), OPP2 (sur une procédure collective : non proposé), OPM2 (facturation manuelle : aucun article).
IF OBJECT_ID(N'v2.DOSSIER_JUDICIAIRE') IS NULL
    CREATE TABLE v2.DOSSIER_JUDICIAIRE (DSJUD_ID_DSJUD int NOT NULL PRIMARY KEY, DSJUD_NUM_DOSSIER varchar(11) NULL, DSJUD_NOM_DOSSIER varchar(255) NULL);
EXEC sp_executesql N'
INSERT INTO ref.Motif (Code, Libelle, EstActif, EstJudiciaire) VALUES (''JUKB2'', ''Manque le Kbis'', 1, 1);
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JRO02'', 2026, ''ALC'', 4, ''OB'', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''JRDSJ'' AND Annee = 2026)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES (''JRDSJ'', 2026, ''AC'', 4, 5, 1);
INSERT INTO rcs.DepotOrdonnance (Code, CodesTarif) VALUES (''OPDA2'', NULL);
INSERT INTO rcs.TypeEvenementRegistre (Code, Libelle, ParametreOperation) VALUES (''TAS2'', ''Report assemblee'', ''OPDA2'');
INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE, R_CODEAFFAIR_NUM_REPERTOIRE,
    R_CODEAFFAIR_NAT_AFF_PART, R_CODEAFFAIR_UTILISABLE_SAISIE, R_CODEAFFAIR_OP_PC, R_CODEAFFAIR_NATURE_AFF, R_CODEAFFAIR_CODE_ACTE_PRO, R_CODEAFFAIR_TYPE_DECISION,
    R_CODEAFFAIR_DEFENDEUR_OBLIGATOIRE, R_CODEAFFAIR_CODE_EVE_RCS, R_CODEAFFAIR_TYPE_DECISION_OUI, R_CODEAFFAIR_CODE_EVE_PRO_CREA) VALUES
    (''OPA2'', ''Report assemblee du banc'', ''JRO02'', ''RP'', 1, ''0A'', 1, 0, ''OPAG2'', ''Q2'', ''RAG2'', 0, ''TAS2'', ''RAG2;REJ2'', ''NOP2;OPP2''),
    (''OPD2'', ''Ordonnance avec defendeur'', ''JRO02'', ''RP'', 0, ''0A'', 1, 0, ''OPAG2'', ''Q2'', NULL, 1, NULL, NULL, NULL),
    (''OPP2'', ''Ordonnance sur une PC'', ''JRO02'', ''RP'', 0, ''0A'', 1, 1, ''OPAG2'', ''Q2'', ''RAG2'', 0, NULL, NULL, NULL),
    (''OPM2'', ''Facturee a la main'', ''JRO02'', ''RP'', 0, ''0A'', 1, 0, ''OPAG2'', ''Q2'', ''RAG2'', 0, NULL, NULL, NULL);
INSERT INTO jeu.TypeActeProcedureV2 (R_CODEACTEPR_VALEUR, R_CODEACTEPR_LIBELLE_ECRAN, R_CODEACTEPR_ISO, R_CODEACTEPR_DEVELOPPE_EDIT, R_CODEACTEPR_AUTEUR_SAISINE)
    VALUES (''Q2'', ''requete'', ''02'', ''requête'', ''4'');
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_ACCEPTE, R_TYPEDECISI_AVEC_PIECE_NUMERISE, R_TYPEDECISI_NATURE_DOC_GED,
    R_TYPEDECISI_TYPE_DEPOSANT_GED, R_TYPEDECISI_UTILISABLE_SAISIE, R_TYPEDECISI_PARAMETRE_EDITION) VALUES
    (''RAG2'', ''Ordonnance report AG'', 1, 1, ''OPHP'', ''AUTRE'', 1, ''OP_RAG2''), (''REJ2'', ''Ordonnance de rejet'', 0, 0, NULL, NULL, 1, NULL);
INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION) VALUES (''OP_RAG2'', ''Ord. report du banc'', ''RIG_LOT_UN'');
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES, R_CODEEVEPRO_UTILISABLE_SAISIE) VALUES
    (''NOP2'', ''Nouvelle ordonnance'', ''N'', 1, 1), (''OPP2'', ''Pieces annexes'', ''N'', 0, 1);
UPDATE jeu.TypeEvenementV2 SET R_CODEEVEPRO_DEVELOPPE_EDIT = ''nouvelle ordonnance du banc'' WHERE R_CODEEVEPRO_VALEUR = ''NOP2'';
INSERT INTO jeu.JugeV2 (JUG_ID_JUG, JUG_CIVILITE, JUG_NOM, JUG_PRENOM, JUG_ACTIF, JUG_ABREGE, JUG_SIGNATURE_DEMAT_TYPE_INSTANCES)
    VALUES (1402401, ''MR'', ''PRESIDENTBANC'', ''Ode'', 1, ''PRESB2'', ''IP;RP;'');
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION, ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1402911, ''18-OPREQDAS'', ''Ordonnance deposee'', 20, ''PR'', ''20250101'', ''A'', ''18-OPREQDAS'', 2300191),
    (1402912, ''18-OPREQ'', ''Ordonnance sur requete'', 10, ''PR'', ''20250101'', ''A'', ''18-OPREQ'', 2300191),
    (1402913, ''18-OPREQSUP'', ''Copie supplementaire'', 3, ''PR'', ''20250101'', ''A'', ''18-OPREQSUP'', 2300191),
    (1402914, ''18-OPREQREFUS'', ''Requete refusee'', 5, ''PR'', ''20250101'', ''A'', ''18-OPREQREFUS'', 2300191);
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = ''OPE_LISTE_CODE_AFFAIRE_FACT_MANUELLE'')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES (''OPE_LISTE_CODE_AFFAIRE_FACT_MANUELLE'', N''Codes facturés à la main (banc)'', ''OPM2'');
INSERT INTO v2.DEMAT_TRIBUNAL_DIGITAL_CREFO (DTDCREFO_ID_DTDCREFO, DTDCREFO_DATE_CREATION, DTDCREFO_ETAT_DEMAT, DTDCREFO_ETAT_TRAITEMENT_RIG, DTDCREFO_TYPE_FORMALITE, DTDCREFO_NUM_CREFO, DTDCREFO_ID_DMND) VALUES
    (1402951, ''20260304'', ''1'', NULL, ''TD_RQT_PRESIDENT'', ''26001402951'', 1402003), (1402952, ''20260305'', ''1'', NULL, ''TD_RQT_PRESIDENT'', ''26001402952'', 1402004);';
-- LOT 34 (24/12/2026), blocs 24 à 29 : trois avocats SANS ABRÉGÉ, comme RIG v2 en choisit dans sa liste (35 de 200 ordonnances facturées de RIG_DEV) : deux homonymes (1402601,
-- 1402602) et une seule de son nom (1402603, avec son courriel) ; un client et son courriel ; un code affaire aux vrais événements NOP et OPPIECES, chacun avec sa pièce.
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ADRESSE_MAIL_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ADRESSE_MAIL_DESTINATAIRE varchar(1000) NULL;
INSERT INTO ref.Greffe (Code) SELECT '6901' WHERE NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = '6901');
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NomVoie, CodePostal, Localite, Pays) VALUES (1402601, N''10 rue des Avocats'', ''38000'', N''GRENOBLE'', ''FRA''), (1402602, N''20 rue des Avocats'', ''69001'', N''LYON'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO jeu.AvocatNommeV2 (MNDTR_ID_MNDTR, MNDTR_CIVILITE, MNDTR_NOM, MNDTR_ABREGE, MNDTR_ACTIF, MNDTR_ID_ADRBS, MNDTR_ADRESSE_MAIL) VALUES
    (1402601, ''ME'', ''AVOCAT HOMONYME'', NULL, 1, 1402601, NULL), (1402602, ''ME'', ''AVOCAT HOMONYME'', NULL, 1, 1402602, NULL), (1402603, ''ME'', ''AVOCATE SEULE'', NULL, 1, 1402601, ''seule@avocat.test'');
UPDATE rec.Client SET Email = ''depot@client.test'' WHERE Abrege = ''L11DEPOT'';
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES, R_CODEEVEPRO_UTILISABLE_SAISIE)
    SELECT v.Code, v.Libelle, ''N'', 1, 1 FROM (VALUES (''NOP'', ''Notification ordonnance''), (''OPPIECES'', ''Pieces de la requete'')) AS v (Code, Libelle) WHERE NOT EXISTS (SELECT 1 FROM jeu.TypeEvenementV2 WHERE R_CODEEVEPRO_VALEUR = v.Code);
UPDATE jeu.TypeEvenementV2 SET R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES = 1 WHERE R_CODEEVEPRO_VALEUR IN (''NOP'', ''OPPIECES'');
INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE, R_CODEAFFAIR_NUM_REPERTOIRE,
    R_CODEAFFAIR_NAT_AFF_PART, R_CODEAFFAIR_UTILISABLE_SAISIE, R_CODEAFFAIR_OP_PC, R_CODEAFFAIR_NATURE_AFF, R_CODEAFFAIR_CODE_ACTE_PRO, R_CODEAFFAIR_TYPE_DECISION,
    R_CODEAFFAIR_DEFENDEUR_OBLIGATOIRE, R_CODEAFFAIR_CODE_EVE_PRO_CREA) VALUES (''OPN2'', ''Ordonnance aux deux pieces'', ''JRO02'', ''RP'', 0, ''0A'', 1, 0, ''OPAG2'', ''Q2'', ''RAG2'', 0, ''NOP;OPPIECES'');';
