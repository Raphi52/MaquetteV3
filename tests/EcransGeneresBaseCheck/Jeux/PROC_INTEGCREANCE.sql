-- « Intégrer des créances » (PROC_INTEGCREANCE) : ses lignes sont les creances transitoires de PROC_ADDCREANCE.sql (memes tables,
-- un seul jeu les pose ; voir son en-tete). Ce fichier n'ajoute pas de ligne.
-- Lot 8 du plan-0b5d53ce (03/12/2026) : l'IMPORT d'un fichier de creances ecrit les colonnes que PROC_ADDCREANCE.sql ne cree pas -- types de
-- RIG_DEV (SSDT RigDatabase\dbo\Tables\CREANCE_TRANSITOIRE.sql), toutes NULL comme dans RIG_DEV.
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_SUITE_ADRESSE_CR') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_SUITE_ADRESSE_CR varchar(255) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_CIVILITE_MAND') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_CIVILITE_MAND varchar(7) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_NOM_MAND') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_NOM_MAND varchar(128) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_LIGNE_ADRESSE_MAND') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_LIGNE_ADRESSE_MAND varchar(255) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_SUITE_ADRESSE_MAND') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_SUITE_ADRESSE_MAND varchar(255) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_CP_MAND') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_CP_MAND varchar(32) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_VILLE_MAND') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_VILLE_MAND varchar(255) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_REF_MAND') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_REF_MAND varchar(32) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_ARTICLE') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_ARTICLE varchar(20) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_DATE_CONVOCATION') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_DATE_CONVOCATION datetime NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_HEURE_CONVOC') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_HEURE_CONVOC varchar(20) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_NATURE_PRIVI') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_NATURE_PRIVI varchar(50) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_NATURE_CHIRO') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_NATURE_CHIRO varchar(50) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_NATURE_PROVI') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_NATURE_PROVI varchar(50) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_NATURE_NONECHU') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_NATURE_NONECHU varchar(50) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_NATURE_CONTESTATION') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_NATURE_CONTESTATION varchar(50) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_LIEU_CONTEST_CREANCE') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_LIEU_CONTEST_CREANCE varchar(255) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_TOTAL_DECLARE') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_TOTAL_DECLARE money NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_ID_ADRBS_MAND') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_ID_ADRBS_MAND int NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_PAYS_CR') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_PAYS_CR varchar(3) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_PAYS_MAND') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_PAYS_MAND varchar(3) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_ERREUR_INTEGRATION') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_ERREUR_INTEGRATION varchar(max) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_TYPE_FICHIER') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_TYPE_FICHIER varchar(10) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_AUTEUR_IMPORT') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_AUTEUR_IMPORT varchar(128) NULL;
-- CRTRA_INTEG_APRES : bit NOT NULL dans RIG_DEV (la classe generee de RIG v2, RigBaseGreffe\GREFFE\CREANCE_TRANSITOIRE.cs:494-498), absent du
-- SSDT ; DEFAULT (1), le CONTRAIRE de RIG v2, pour que le controle du bloc 7 de PROC_INTEGCREANCE.gestes voie un import qui ne l ecrirait pas.
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_INTEG_APRES') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_INTEG_APRES bit NOT NULL CONSTRAINT DF_BANC_CRTRA_INTEG_APRES DEFAULT (1);
-- Les reglages du greffe que l'import lit (PARAMETRAGE de RIG v2, repris dans soc.Reglage, FacturationV2.ReglageAsync) : civilite par defaut
-- du CREANCIER et lieu de contestation ; PAS celle du mandataire, pour que le bloc 7 garde un mandataire neuf sans civilite. RIG_DEV porte
-- PM, PM et « la salle d'audience n°7 au 2ème étage du palais de justice » (lu le 03/12/2026).
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_CR_CIVILITE_CREANCIER')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_CR_CIVILITE_CREANCIER', 'Banc EcransGeneresBase lot 8', 'PM');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_LIEU_CONTEST')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_LIEU_CONTEST', 'Banc EcransGeneresBase lot 8', 'la salle d’audience du banc');
-- ============================================================ LOT 8 (suite, 03/12/2026) : CE QUE L'INTEGRATION ECRIT AVEC LA CREANCE
-- La demande : sa categorie (Metier.CategorieId(« INTCREA ») : rcs.TypeDemande de reference INTCREA, IdTypeDemande) et sa ligne du rapport
-- general, ouverte (LIGNE_RAPP_GENE, colonnes de RIG_DEV ; Demande.CreateLigneRappGene). Le creancier : la reference du mandataire
-- (CREPC_REFERENCES_MAND). La transitoire 2202110 n'a que les LIGNES de son mandataire et de l'adresse du creancier (ni CRTRA_ID_MNDTR ni
-- CRTRA_ID_ADRBS_CR) : l'integration cree leurs fiches (IntegrationCreances.cs:146-150, ChargerAdresseCreancier).
IF COL_LENGTH('v2.CREANCIER_PC', 'CREPC_REFERENCES_MAND') IS NULL ALTER TABLE v2.CREANCIER_PC ADD CREPC_REFERENCES_MAND varchar(32) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_LIGNE_ADRESSE_CR') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_LIGNE_ADRESSE_CR varchar(255) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_CP_CR') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_CP_CR varchar(32) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_VILLE_CR') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_VILLE_CR varchar(255) NULL;
IF NOT EXISTS (SELECT 1 FROM rcs.TypeDemande WHERE Reference = 'INTCREA')
BEGIN
    SET IDENTITY_INSERT rcs.TypeDemande ON;
    INSERT INTO rcs.TypeDemande (Id, Reference, Niveau, LibelleEcran, EstRegistreArrivee) VALUES (2202901, 'INTCREA', 1, 'Intégration créances banc', 0);
    SET IDENTITY_INSERT rcs.TypeDemande OFF;
END;
EXEC sp_executesql N'
INSERT INTO v2.CREANCE_TRANSITOIRE (CRTRA_ID_CRTRA, CRTRA_DATE_CREATION, CRTRA_DATE_INSERTION_RIG, CRTRA_NATURE_ERREUR, CRTRA_NUM_PC, CRTRA_CIVILITE_CR,
    CRTRA_NOM_CR, CRTRA_ADMIS_CHIRO_ECHU, CRTRA_ETAT_CREANCE, CRTRA_CREANCE_IS_CONTESTE, CRTRA_DEFAUT_REPONSE, CRTRA_NOM_FICHIER,
    CRTRA_CIVILITE_MAND, CRTRA_NOM_MAND, CRTRA_LIGNE_ADRESSE_MAND, CRTRA_CP_MAND, CRTRA_VILLE_MAND, CRTRA_REF_MAND,
    CRTRA_LIGNE_ADRESSE_CR, CRTRA_CP_CR, CRTRA_VILLE_CR) VALUES
    (2202110, DATEADD(DAY, -5, CAST(GETDATE() AS date)), NULL, NULL, ''L12PC0001'', ''SOCIETE'', ''CREANCIER EN LIGNES F'', 42.00, ''0'', 0, 0, ''AMITEL'',
     ''ME'', ''WAGNER LIGNES'', ''5 rue des Lignes'', ''38100'', ''GRENOBLE France'', ''REF-M110'',
     ''7 rue du Creancier'', ''38000'', ''GRENOBLE'');';
-- ============================================================ LOT 8 (suite, 03/12/2026) : LES AVIS D'ADMISSION (CreancesPcV2.AvisAsync)
-- La PC 2202001 recoit ses organes : un LIQ a coffre-fort (MANDAUN 1400551 : coffre COFFRE-MANDAUN, courriel, adresse -- PROC_GESTBOD.sql),
-- un ADJ sans coffre (ADMINISTRATEUR NPC 1516372, PROC_NPC.sql) et un MDJ en FIN de mission (ignore). Les reglages d'edition des creances
-- (PARAMETRAGE de RIG v2, ParametrageCreance.cs:320-337) mettent les avis du creancier ET des mandataires sans coffre dans la file
-- Amitel AMICREANCES ; l'avis au LIQ part au coffre (code CFEC AVIS_ADM_CREANCE, sans impression), comme EditionCreances.cs:991-1006.
EXEC sp_executesql N'
INSERT INTO jeu.MandataireDesigneV2 (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION, GRRPC_NUMERO_INTERNE) VALUES
    (2202951, 1400551, 2202001, 1, ''LIQ'', 0, ''LIQ-2202''), (2202952, 1516372, 2202001, 2, ''ADJ'', 0, NULL), (2202953, 1516372, 2202001, 3, ''MDJ'', 1, NULL);';
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_EDITION_FILE_AMITEL')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_EDITION_FILE_AMITEL', 'Banc EcransGeneresBase lot 8', 'AMICREANCES');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_EDITION_ADMISSIONS_AMITEL')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_EDITION_ADMISSIONS_AMITEL', 'Banc EcransGeneresBase lot 8', '1');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_EDITION_AVIS_MANDATAIRE_AMITEL')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_EDITION_AVIS_MANDATAIRE_AMITEL', 'Banc EcransGeneresBase lot 8', '1');

-- Pas de colonnes R_CODEAFFAIR_QUALIF_* dans ce jeu : le schema du banc ne les porte pas (le depot ne les reference nulle part). Sans elles,
-- ContestationsCreancesV2 prend les qualifications par defaut de RIG v2 (K/7, CJC/PS). Un INSERT qui les nomme ferait echouer tout le jeu.
-- Lot 12 (plan-9ec7f16d, 23/12/2026) : la liste des creances contestees (ListeCreancesContestees.cs), eteinte ici ; Apres/PROC_INTEGCREANCE.gestes l'allume (bloc 15c).
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_EDITION_CONTEST_LISTE_CREANCES_DEBITEUR')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_EDITION_CONTEST_LISTE_CREANCES_DEBITEUR', 'Banc EcransGeneresBase lot 12', '0');
-- Lot 27 (plan-0b5d53ce, 05/12/2026) : la contestation et le defaut de reponse (ContestationsCreancesV2.cs). Les reglages ETCREA_* de RIG_DEV
-- (ParametrageCreance.cs:126-153) : KCC7 pour la contestation (nature CEC, acte QRE, evenement du debiteur 2CONCECDEB, evenements de creation
-- du code affaire 2CONCEC) ; JCCREANR pour le defaut (acte SVP) ; decisions JCCRENRRJT (rejet total) et JCCRENRRJP (rejet partiel), « Ordo. JC
-- non reponse » de RIG_DEV (TYPE_DECISION). Le cabinet CJDIV a le 15/01/2099 a 12:00 : la contestation le trouve par son code et sa date.
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_CODE_AFFAIRE_CONTEST')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_CODE_AFFAIRE_CONTEST', 'Banc EcransGeneresBase lot 27', 'KCC7');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_NATURE_AFFAIRE_CONTEST')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_NATURE_AFFAIRE_CONTEST', 'Banc EcransGeneresBase lot 27', 'CEC');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_CODE_ACTE_CONTEST')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_CODE_ACTE_CONTEST', 'Banc EcransGeneresBase lot 27', 'QRE');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_CODE_EVE_PRO_CONTEST_DEBITEUR')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_CODE_EVE_PRO_CONTEST_DEBITEUR', 'Banc EcransGeneresBase lot 27', '2CONCECDEB');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_CODE_AFFAIRE_DEFAUT_REPONSE')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_CODE_AFFAIRE_DEFAUT_REPONSE', 'Banc EcransGeneresBase lot 27', 'JCCREANR');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_NATURE_AFFAIRE_DEFAUT_REPONSE')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_NATURE_AFFAIRE_DEFAUT_REPONSE', 'Banc EcransGeneresBase lot 27', 'JCCREANR');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_CODE_ACTE_DEFAUT_REPONSE')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_CODE_ACTE_DEFAUT_REPONSE', 'Banc EcransGeneresBase lot 27', 'SVP');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_TYPE_DECISION_REJET_TOTAL_DEFAUT_REPONSE')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_TYPE_DECISION_REJET_TOTAL_DEFAUT_REPONSE', 'Banc EcransGeneresBase lot 27', 'JCCRENRRJT');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_TYPE_DECISION_REJET_PARTIEL_DEFAUT_REPONSE')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_TYPE_DECISION_REJET_PARTIEL_DEFAUT_REPONSE', 'Banc EcransGeneresBase lot 27', 'JCCRENRRJP');

-- Leurs deux natures : l'instance creee les vise par une cle etrangere (PCOL-009). Libelles de RIG_DEV (NATURE_AFFAIRE).
IF NOT EXISTS (SELECT 1 FROM jeu.NatureAffaireV2 WHERE R_NATUREAFFA_VALEUR = 'CEC')
    INSERT INTO jeu.NatureAffaireV2 (R_NATUREAFFA_VALEUR, R_NATUREAFFA_LIBELLE_ECRAN) VALUES ('CEC', N'JC : contestation sur état créances');
IF NOT EXISTS (SELECT 1 FROM jeu.NatureAffaireV2 WHERE R_NATUREAFFA_VALEUR = 'JCCREANR')
    INSERT INTO jeu.NatureAffaireV2 (R_NATUREAFFA_VALEUR, R_NATUREAFFA_LIBELLE_ECRAN) VALUES ('JCCREANR', N'JC : Non réponse à contestation de créance');

-- Leurs deux actes, de meme (CODE_ACTE_PROCE de RIG_DEV), inactifs : aucune liste montree ne change.
INSERT INTO pcol.TypeActeProcedure (Code, Libelle, EstActif) SELECT v.Code, v.Libelle, 0
    FROM (VALUES (N'QRE', N'requête du représentant créanciers'), (N'SVP', N'saisine du JC vérification passif')) AS v (Code, Libelle)
    WHERE NOT EXISTS (SELECT 1 FROM pcol.TypeActeProcedure AS t WHERE t.Code = v.Code);

-- Les series de numeros de role (JRJC) et de repertoire (JGAFF), comme celles des autres codes du banc (PROC_DBE_INJ.sql:175-177).
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'JRJC')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES ('JRJC', YEAR(GETDATE()), 'JC', 4, 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'JGAFF')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES ('JGAFF', YEAR(GETDATE()), 'AC', 4, 6, 1);

-- La table des types de classement : creee ici comme PROC_LISTE_DELIBERES.sql:24-26 (qui la cree plus tard dans l'ordre des jeux).
IF NOT EXISTS (SELECT 1 FROM jeu.TypeClassementV2 WHERE R_TYPECLASSE_VALEUR = 'CCBER')
    INSERT INTO jeu.TypeClassementV2 (R_TYPECLASSE_VALEUR, R_TYPECLASSE_LIBELLE_ECRAN, R_TYPECLASSE_PRONONCE) VALUES ('CCBER', 'Classement contestation (banc)', 0);

-- Les colonnes que la contestation et le defaut ecrivent sur l'instance, ses parties et la decision (RIG_DEV : SSDT RigDatabase\dbo\Tables).
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_MNDTR_POS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_MNDTR_POS int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_ADRBS') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_ADRBS int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_ID_RPRTR') IS NULL ALTER TABLE v2.PARTIE ADD PRT_ID_RPRTR int NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_MODE_PRESENTATION') IS NULL ALTER TABLE v2.PARTIE ADD PRT_MODE_PRESENTATION varchar(1) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_REFERENCES') IS NULL ALTER TABLE v2.PARTIE ADD PRT_REFERENCES varchar(64) NULL;
IF COL_LENGTH('v2.PARTIE', 'PRT_REFERENCES_MANDATAIRE') IS NULL ALTER TABLE v2.PARTIE ADD PRT_REFERENCES_MANDATAIRE varchar(64) NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_JUG') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_JUG int NULL;
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_GRASS') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_GRASS int NULL;

IF NOT EXISTS (SELECT 1 FROM jeu.TypeDecisionV2 WHERE R_TYPEDECISI_VALEUR = 'JCCRENRRJT')
    INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_ACCEPTE, R_TYPEDECISI_NATURE_DOC_GED,
        R_TYPEDECISI_TYPE_DEPOSANT_GED, R_TYPEDECISI_NOM_DEPOSANT_GED)
    VALUES ('JCCRENRRJT', 'Ordo. JC non réponse rejet total créance (banc)', 0, 'OPHP', 'AUTRE', 'Juge commissaire');
IF NOT EXISTS (SELECT 1 FROM jeu.TypeDecisionV2 WHERE R_TYPEDECISI_VALEUR = 'JCCRENRRJP')
    INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_ACCEPTE, R_TYPEDECISI_NATURE_DOC_GED,
        R_TYPEDECISI_TYPE_DEPOSANT_GED, R_TYPEDECISI_NOM_DEPOSANT_GED)
    VALUES ('JCCRENRRJP', 'Ordo. JC non réponse rejet partiel créance (banc)', 0, 'OPHP', 'AUTRE', 'Juge commissaire');

IF NOT EXISTS (SELECT 1 FROM jeu.TypeEvenementV2 WHERE R_CODEEVEPRO_VALEUR = '2CONCECDEB')
    INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_DEVELOPPE_EDIT)
    VALUES ('2CONCECDEB', 'Contestation débiteur (banc)', 'convocation du débiteur devant le Juge Commissaire pour contestation de créances');
IF NOT EXISTS (SELECT 1 FROM jeu.TypeEvenementV2 WHERE R_CODEEVEPRO_VALEUR = '2CONCEC')
    INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_DEVELOPPE_EDIT)
    VALUES ('2CONCEC', 'Contestation créanciers (banc)', 'convocation devant le Juge Commissaire pour admission de créances');
IF NOT EXISTS (SELECT 1 FROM jeu.TypeEvenementV2 WHERE R_CODEEVEPRO_VALEUR = '2DEFREP')
    INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_DEVELOPPE_EDIT)
    VALUES ('2DEFREP', 'Défaut de réponse (banc)', 'défaut de réponse à la déclaration de créance');

IF NOT EXISTS (SELECT 1 FROM jeu.TypeAffaireV2 WHERE R_CODEAFFAIR_VALEUR = 'KCC7')
    INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE,
        R_CODEAFFAIR_NUM_REPERTOIRE, R_CODEAFFAIR_NAT_AFF_PART, R_CODEAFFAIR_CODE_EVE_PRO_CREA)
    VALUES ('KCC7', 'Contestation de créance (banc)', 'JRJC', 'JC', 1, '0A', '2CONCEC');
IF NOT EXISTS (SELECT 1 FROM jeu.TypeAffaireV2 WHERE R_CODEAFFAIR_VALEUR = 'JCCREANR')
    INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE,
        R_CODEAFFAIR_NUM_REPERTOIRE, R_CODEAFFAIR_NAT_AFF_PART, R_CODEAFFAIR_CODE_EVE_PRO_CREA)
    VALUES ('JCCREANR', 'Défaut de réponse (banc)', 'JRJC', 'JC', 1, '0A', '2DEFREP');

-- LOT 27, LA FACTURE D'UNE CONTESTATION (OPE_CREANCES_CONTESTATION.cs:550-585) : un second code affaire, KCC8 (reglage ETCREA_CODE_AFFAIRE_CONTEST,
-- pose par « reglage: » dans Jeux/Apres/PROC_INTEGCREANCE.gestes), dont l'evenement de creation 2CONCEC8 porte l'article 26-2 (1,03 EUR HT, PR, seede
-- par PROC_DCA.sql:203 ; aucun geste ne le modifie). Un article ajoute ici decalerait les listes d'articles des autres jeux.
-- KCC7 (2CONCEC, sans article) reste sans facture, comme 497611 de RIG_DEV : les deux cas se jouent dans la meme passe, l'un apres l'autre.
-- LIBELLES : R_CODEEVEPRO_LIBELLE_ECRAN tient 35 caracteres (CODE_EVE_PRO.cs, RIG v2 ; le banc le confirme : une troncature fait echouer le jeu entier).
-- Les libelles restent courts, comme KCC7 (30 caracteres).
IF NOT EXISTS (SELECT 1 FROM jeu.TypeEvenementV2 WHERE R_CODEEVEPRO_VALEUR = '2CONCEC8')
    INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_DEVELOPPE_EDIT)
    VALUES ('2CONCEC8', 'Contestation avec article (banc)', 'convocation devant le Juge Commissaire pour admission de créances');
IF NOT EXISTS (SELECT 1 FROM jeu.TypeAffaireV2 WHERE R_CODEAFFAIR_VALEUR = 'KCC8')
    INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE,
        R_CODEAFFAIR_NUM_REPERTOIRE, R_CODEAFFAIR_NAT_AFF_PART, R_CODEAFFAIR_CODE_EVE_PRO_CREA)
    VALUES ('KCC8', 'Contestation facturée (banc)', 'JRJC', 'JC', 1, '0A', '2CONCEC8');
IF NOT EXISTS (SELECT 1 FROM v2.CEP_ARTICLE WHERE CEPAR_ID_CEPAR = 2700201)
    INSERT INTO v2.CEP_ARTICLE (CEPAR_ID_CEPAR, CEPAR_CODE_EVE_PRO, CEPAR_TYPE_EP, CEPAR_CODE_ARTICLE, CEPAR_NOMBRE, CEPAR_CONDITION, CEPAR_NUM_ORDRE)
    VALUES (2700201, '2CONCEC8', 'I', '26-2', '1', NULL, 1);

-- Le client de la PC (compte PC, PRCLL_ID_CLIEN) : la facture de la contestation part a ce client (FacturationV2.PreparerAsync, clientParDefaut).
-- La facture de la contestation part a ce client (EcritureFactures.TiersPayeurPcAsync) : il lui faut une adresse (rec.ClientAdresse, ci-dessus).
IF NOT EXISTS (SELECT 1 FROM rec.Client WHERE Id = 990301)
BEGIN
    SET IDENTITY_INSERT rec.Client ON;
    INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Type, Statut, Groupe, EstComptePc, EstCompteWeb, AssujettiTva) VALUES
        (990301, '27EX0301', '41100301', N'CLIENT PC LOT 27', 'C', 'A', 'PC', 1, 0, 0);
    SET IDENTITY_INSERT rec.Client OFF;
    -- L'adresse du client : sans elle, la creation du tiers payeur de la PC refuse la facture (EcritureFactures.TiersPayeurPcAsync).
    SET IDENTITY_INSERT rcs.Adresse ON;
    INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, TypeSpecial, ValeurSpecial) VALUES
        (2700301, '2', NULL, NULL, 'rue du Facture', '38000', 'GRENOBLE', 'FRA', NULL, NULL);
    SET IDENTITY_INSERT rcs.Adresse OFF;
    SET IDENTITY_INSERT rec.ClientAdresse ON;
    INSERT INTO rec.ClientAdresse (Id, IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, TypeAdresse, Pays, IdAdresse) VALUES
        (2700302, 990301, '2 rue du Facture', NULL, '38000', 'GRENOBLE', 1, 'P', 'FRA', 2700301);
    SET IDENTITY_INSERT rec.ClientAdresse OFF;
END

-- La contestation 2202111 (facture) : une creance de contestation de la PC L12PC0001, 250,00 EUR rejetes, avec une adresse de creancier.
IF NOT EXISTS (SELECT 1 FROM v2.CREANCE_TRANSITOIRE WHERE CRTRA_ID_CRTRA = 2202111)
    INSERT INTO v2.CREANCE_TRANSITOIRE (CRTRA_ID_CRTRA, CRTRA_DATE_CREATION, CRTRA_DATE_INSERTION_RIG, CRTRA_NATURE_ERREUR, CRTRA_NUM_PC,
        CRTRA_CIVILITE_CR, CRTRA_NOM_CR, CRTRA_REJETE, CRTRA_DATE_ACTE, CRTRA_CREANCE_IS_CONTESTE, CRTRA_DEFAUT_REPONSE, CRTRA_NOM_FICHIER,
        CRTRA_LIGNE_ADRESSE_CR, CRTRA_CP_CR, CRTRA_VILLE_CR)
    VALUES (2202111, DATEADD(HOUR, 10, CAST(DATEADD(DAY, -6, CAST(GETDATE() AS date)) AS datetime)), NULL, NULL, 'L12PC0001', 'MME', 'CREANCIER FACTURE F', 250.00,
        DATEADD(DAY, -30, CAST(GETDATE() AS date)), 1, 0, 'AMITEL', '2 RUE DU FACTURE', '38000', 'GRENOBLE');

-- Le cabinet de la contestation : sa chambre CJDIV, a J+30 a 12:00 (AUDNC_AUDIENCE = 0 : un cabinet, pas une audience tenue).
IF NOT EXISTS (SELECT 1 FROM pcol.Cabinet WHERE Code = 'CJDIV') INSERT INTO pcol.Cabinet (Code) VALUES ('CJDIV');
IF NOT EXISTS (SELECT 1 FROM pcol.Audience WHERE Id = 990101)
    BEGIN SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, Cabinet, DateAudience, Heure, TypeAudience)
    VALUES (990101, 0, 'CJDIV', '2099-01-15', '12:00', 'CAB'); SET IDENTITY_INSERT pcol.Audience OFF; END;

-- La creance contestee 2202104 a une adresse de creancier (lignes), comme une creance importee : sans elle, RIG v2 la refuse (HasAddress).
UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_LIGNE_ADRESSE_CR = '1 RUE DU PORT', CRTRA_CP_CR = '38000', CRTRA_VILLE_CR = 'GRENOBLE'
WHERE CRTRA_ID_CRTRA = 2202104 AND CRTRA_CP_CR IS NULL;

-- Les colonnes d'audience que la contestation ecrit (CRTRA_ID_CAB, CRTRA_TYPE_CLASSEMENT, CRTRA_ID_ADRBS_CR, CRTRA_ID_MNDTR) : RIG_DEV les porte, le banc non.
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_ID_CAB') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_ID_CAB int NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_TYPE_CLASSEMENT') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_TYPE_CLASSEMENT varchar(5) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_ID_ADRBS_CR') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_ID_ADRBS_CR int NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_ID_MNDTR') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_ID_MNDTR int NULL;

-- La creance de defaut de reponse 2202108 : rien d'admis, un rejet de 300 EUR, la PC L12PC0001 ; une creance a l'onglet « Défauts de réponse ».
IF NOT EXISTS (SELECT 1 FROM v2.CREANCE_TRANSITOIRE WHERE CRTRA_ID_CRTRA = 2202108)
    INSERT INTO v2.CREANCE_TRANSITOIRE (CRTRA_ID_CRTRA, CRTRA_DATE_CREATION, CRTRA_NUM_PC, CRTRA_CIVILITE_CR, CRTRA_NOM_CR, CRTRA_REJETE,
        CRTRA_ETAT_CREANCE, CRTRA_DATE_ACTE, CRTRA_CREANCE_IS_CONTESTE, CRTRA_DEFAUT_REPONSE, CRTRA_NOM_FICHIER,
        CRTRA_LIGNE_ADRESSE_CR, CRTRA_CP_CR, CRTRA_VILLE_CR)
    VALUES (2202108, DATEADD(HOUR, 9, CAST(DATEADD(DAY, -1, CAST(GETDATE() AS date)) AS datetime)), 'L12PC0001', 'PM', 'CREANCIER DEFAUT H', 300.00,
        '0', DATEADD(DAY, -20, CAST(GETDATE() AS date)), 0, 1, 'AMITEL', '1 RUE DU PORT', '38000', 'GRENOBLE');

-- Le debiteur de la PC L12PC0001 (contestation et defaut) : une entreprise et son non-inscrit, comme PROC_NPC.sql:62-77. La PC le porte
-- par PRCLL_ID_RPRTR (l'entreprise) et PRCLL_ID_NINSC (le non-inscrit) : CreationPcV2.DebiteurDePartieAsync le lit par ces liens.
IF NOT EXISTS (SELECT 1 FROM rcs.Identite WHERE Id = 990201)
BEGIN
    INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('PM')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
    SET IDENTITY_INSERT rcs.Personne ON;
    INSERT INTO rcs.Personne (Id, Nature) VALUES (990201, 'Morale');
    SET IDENTITY_INSERT rcs.Personne OFF;
    SET IDENTITY_INSERT rcs.Identite ON;
    INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, Patronyme, Prenom)
    VALUES (990201, 990201, NULL, NULL, 'PM', N'DEBITEUR DU BANC SAS', NULL, NULL);
    SET IDENTITY_INSERT rcs.Identite OFF;
END
IF NOT EXISTS (SELECT 1 FROM rcs.NonInscrit WHERE Id = 990201)
    INSERT INTO jeu.NonInscrit (Id, Numero, IdIdentite) VALUES (990201, 'NI990201', 990201);
EXEC (N'UPDATE jeu.ProcedureCollectiveV2 SET PRCLL_ID_NINSC = 990201, PRCLL_ID_RPRTR = 990201 WHERE PRCLL_NUM_PC = ''L12PC0001''');
-- Lot 27 : la CONVOCATION d'un evenement survenu d'instance (EvenementProcedure.Sauve, RigMetier\JUDICIAIRE\EvenementProcedure.cs:2227-2234) :
-- le modele du code (R_CODEEVEPRO_TEXTE_CONVOC) est recopie tel quel quand le code porte la convocation (R_CODEEVEPRO_AVEC_CONVOC = 1),
-- sinon le texte est vide. Colonnes ajoutees comme RIG_DEV (BIT NOT NULL, VARCHAR(MAX) NULL). Le UPDATE passe par EXEC : une colonne
-- ajoutee dans ce meme lot ne se nomme pas dans une instruction compilee avec lui.
-- Convocation : les codes de creation la portent (R_CODEEVEPRO_AVEC_CONVOC, modele R_CODEEVEPRO_TEXTE_CONVOC) ; RIG v2 la recopie a la survenance (EvenementProcedure.cs:2227-2234).
EXEC (N'UPDATE jeu.TypeEvenementV2 SET R_CODEEVEPRO_AVEC_CONVOC = 1, R_CODEEVEPRO_TEXTE_CONVOC = N''Convocation du banc : la séance se déroulera dans la salle du banc.'' WHERE R_CODEEVEPRO_VALEUR IN (N''2CONCECDEB'', N''2CONCEC'', N''2CONCEC8'')');
-- Le client de la PC du lot 27 (facture) : la colonne est ajoutee plus haut, la mise a jour passe par EXEC (la colonne n'existe pas a la compilation du jeu).
EXEC (N'UPDATE jeu.ProcedureCollectiveV2 SET PRCLL_ID_CLIEN = 990301 WHERE PRCLL_NUM_PC = ''L12PC0001''');
-- Le juge d'un defaut de reponse se choisit parmi les juges EN MISSION de la PC (RIG v2 : UltDGV_DefautReponse.cs:163-174, ETJCM_FIN_MISSION = 0).
-- JEN27 est en mission sur L12PC0001 (juge du defaut, bloc 15) ; JMIS27 a sa mission finie sur la meme PC (refuse, bloc 14c). La table
-- jeu.JugeDesigneV2 est creee par Retires/PROC_CHM.sql, joue avant ce jeu. Les INSERT passent par EXEC : la colonne JUG_ABREGE est ajoutee ci-dessus.
EXEC (N'INSERT INTO jeu.JugeV2 (JUG_ID_JUG, JUG_ABREGE, JUG_CIVILITE, JUG_NOM, JUG_PRENOM, JUG_ACTIF) VALUES (2202611, ''JEN27'', ''M.'', ''JUGE EN MISSION 27'', ''Hugo'', 1), (2202612, ''JMIS27'', ''MME'', ''JUGE MISSION FINIE 27'', ''Ida'', 1)');
EXEC (N'INSERT INTO jeu.JugeDesigneV2 (ETJCM_ID_ETJCM, ETJCM_ID_JUG, ETJCM_ID_PRCLL, ETJCM_FONCTION_PC, ETJCM_FIN_MISSION) VALUES (2202621, 2202611, (SELECT PRCLL_ID_PRCLL FROM jeu.ProcedureCollectiveV2 WHERE PRCLL_NUM_PC = ''L12PC0001''), ''JC'', 0), (2202622, 2202612, (SELECT PRCLL_ID_PRCLL FROM jeu.ProcedureCollectiveV2 WHERE PRCLL_NUM_PC = ''L12PC0001''), ''JC'', 1)');

-- LOT 27 (06/12/2026) : LES EDITIONS DE LA CONTESTATION ET DU DEFAUT. Maquettes DU BANC, comme celles des autres jeux (PROC_GCONV.sql) : la
-- convocation du debiteur (2CONCECDEB), celle du creancier (2CONCEC, 2CONCEC8 de la facture) et l'ordonnance du type JCCRENRRJT. Destinataire
-- « DI » : un document interne par evenement. Libelles, destinataires et modeles NE SONT PAS ceux de RIG_DEV (non lus) : le socle
-- (EditionsEvenement.CreerAsync, EditionsEvenementV2) les lit comme RIG v2, et sans maquette il ne cree rien.
IF OBJECT_ID(N'v2.CEP_EDITION') IS NULL
    CREATE TABLE v2.CEP_EDITION (CEPED_ID_CEPED int NOT NULL PRIMARY KEY, CEPED_CODE_EVE_PRO varchar(10) NOT NULL, CEPED_TYPE_EP varchar(1) NOT NULL,
        CEPED_CODE_EDITION varchar(32) NOT NULL, CEPED_DESTI_MODE_ENVOI varchar(max) NULL);
EXEC (N'
IF NOT EXISTS (SELECT 1 FROM v2.CEP_EDITION WHERE CEPED_ID_CEPED = 2270101)
    INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI) VALUES
        (2270101, ''2CONCECDEB'', ''I'', ''CONVDEB27'', ''DI''), (2270102, ''2CONCEC'', ''I'', ''CONVCRE27'', ''DI''),
        (2270103, ''2CONCEC8'', ''I'', ''CONVCRE27'', ''DI'');
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''CONVDEB27'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE) VALUES
        (''CONVDEB27'', ''Convocation au débiteur (banc)'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="CONVDEB27" IMPRESSION="1" LIBELLE_DOCUMENT="Convocation au débiteur (banc)" TYPE_GENERATION="FUSION_RIG" />''),
        (''CONVCRE27'', ''Convocation au créancier (banc)'', ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" IMPRESSION="1" LIBELLE_DOCUMENT="Convocation au créancier (banc)" TYPE_GENERATION="FUSION_RIG" />''),
        (''ORDJC27'', ''Ordonnance JC non-réponse (banc)'', ''<PARAMETRES CODE_ENTITE_SOURCE="DECI_JUDICIAIRE" IMPRESSION="1" LIBELLE_DOCUMENT="Ordonnance JC non-réponse (banc)" TYPE_GENERATION="FUSION_RIG" />'');
UPDATE jeu.TypeDecisionV2 SET R_TYPEDECISI_PARAMETRE_EDITION = ''ORDJC27'' WHERE R_TYPEDECISI_VALEUR = ''JCCRENRRJT'';
');
-- Lot 12 (plan-9ec7f16d, 23/12/2026) : le parametre d'edition de la liste, comme RIG_DEV (lu le 23/12/2026) ; la convocation du debiteur se reconnait a la maquette d'un parametre
-- dont le code porte CONV et DEB (EditionCreances.cs:1169-1206).
IF COL_LENGTH('v2.PARAMETRE_EDITION', 'PRMED_CODE_MAQUETTE') IS NULL ALTER TABLE v2.PARAMETRE_EDITION ADD PRMED_CODE_MAQUETTE varchar(64) NULL;
EXEC (N'
UPDATE v2.PARAMETRE_EDITION SET PRMED_CODE_MAQUETTE = ''CONVDEB27'' WHERE PRMED_CODE = ''CONVDEB27'';
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''CCREAN_LST_CONTEST'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_CODE_MAQUETTE) VALUES
        (''CCREAN_LST_CONTEST'', ''Liste des créances contestées'', ''<PARAMETRES LIBELLE_DOCUMENT="Liste des créances contestées" IMPRESSION="1" TYPE_GENERATION="FUSION_ASPOSE" CODE_MAQUETTE="LOT2_CCREAN_LST_CONT" />'', ''LOT2_CCREAN_LST_CONT'');
');

-- LOT 27 : le MODE PAR LOT des contestations (EditionCreances.cs:1138-1157) : deux contestations de la PC L12PC0001, sans facture (KCC7), saisies
-- puis integrees ENSEMBLE (Apres, blocs 15a a 15c) ; la convocation du debiteur ne part qu'avec la premiere, chacune a ses evenements.
IF NOT EXISTS (SELECT 1 FROM v2.CREANCE_TRANSITOIRE WHERE CRTRA_ID_CRTRA = 2202112)
    INSERT INTO v2.CREANCE_TRANSITOIRE (CRTRA_ID_CRTRA, CRTRA_DATE_CREATION, CRTRA_DATE_INSERTION_RIG, CRTRA_NATURE_ERREUR, CRTRA_NUM_PC,
        CRTRA_CIVILITE_CR, CRTRA_NOM_CR, CRTRA_REJETE, CRTRA_DATE_ACTE, CRTRA_CREANCE_IS_CONTESTE, CRTRA_DEFAUT_REPONSE, CRTRA_NOM_FICHIER,
        CRTRA_LIGNE_ADRESSE_CR, CRTRA_CP_CR, CRTRA_VILLE_CR)
    VALUES (2202112, DATEADD(HOUR, 11, CAST(DATEADD(DAY, -2, CAST(GETDATE() AS date)) AS datetime)), NULL, NULL, 'L12PC0001', 'SOCIETE', 'CREANCIER BATCH G',
        120.00, DATEADD(DAY, -40, CAST(GETDATE() AS date)), 1, 0, 'AMITEL', '3 RUE DU LOT', '38000', 'GRENOBLE');
IF NOT EXISTS (SELECT 1 FROM v2.CREANCE_TRANSITOIRE WHERE CRTRA_ID_CRTRA = 2202113)
    INSERT INTO v2.CREANCE_TRANSITOIRE (CRTRA_ID_CRTRA, CRTRA_DATE_CREATION, CRTRA_DATE_INSERTION_RIG, CRTRA_NATURE_ERREUR, CRTRA_NUM_PC,
        CRTRA_CIVILITE_CR, CRTRA_NOM_CR, CRTRA_REJETE, CRTRA_DATE_ACTE, CRTRA_CREANCE_IS_CONTESTE, CRTRA_DEFAUT_REPONSE, CRTRA_NOM_FICHIER,
        CRTRA_LIGNE_ADRESSE_CR, CRTRA_CP_CR, CRTRA_VILLE_CR)
    VALUES (2202113, DATEADD(HOUR, 12, CAST(DATEADD(DAY, -2, CAST(GETDATE() AS date)) AS datetime)), NULL, NULL, 'L12PC0001', 'SOCIETE', 'CREANCIER BATCH H',
        80.00, DATEADD(DAY, -40, CAST(GETDATE() AS date)), 1, 0, 'AMITEL', '4 RUE DU LOT', '38000', 'GRENOBLE');
