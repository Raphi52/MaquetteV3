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
-- La demande : sa categorie (Metier.CategorieId(« INTCREA ») : rec.TypeDemande de reference INTCREA, DMND_ID_CTGR) et sa ligne du rapport
-- general, ouverte (LIGNE_RAPP_GENE, colonnes de RIG_DEV ; Demande.CreateLigneRappGene). Le creancier : la reference du mandataire
-- (CREPC_REFERENCES_MAND). La transitoire 2202110 n'a que les LIGNES de son mandataire et de l'adresse du creancier (ni CRTRA_ID_MNDTR ni
-- CRTRA_ID_ADRBS_CR) : l'integration cree leurs fiches (IntegrationCreances.cs:146-150, ChargerAdresseCreancier).
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_CTGR') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_CTGR int NULL;
IF COL_LENGTH('v2.CREANCIER_PC', 'CREPC_REFERENCES_MAND') IS NULL ALTER TABLE v2.CREANCIER_PC ADD CREPC_REFERENCES_MAND varchar(32) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_LIGNE_ADRESSE_CR') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_LIGNE_ADRESSE_CR varchar(255) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_CP_CR') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_CP_CR varchar(32) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_VILLE_CR') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_VILLE_CR varchar(255) NULL;
IF OBJECT_ID(N'v2.LIGNE_RAPP_GENE') IS NULL
    CREATE TABLE v2.LIGNE_RAPP_GENE (LRPGN_ID_LRPGN int NOT NULL PRIMARY KEY, LRPGN_ID_DMND int NULL, LRPGN_ID_UTLST int NULL,
        LRPGN_DATE_EFFECTIVE datetime NOT NULL, LRPGN_NUM_LIGNE smallint NULL, LRPGN_HEURE_DEBUT_SAISIE datetime NULL, LRPGN_HEURE_FIN datetime NULL,
        LRPGN_ETAT_DEMANDE_SORTIE varchar(1) NULL, LRPGN_SERVEUR_APPLI varchar(100) NULL);
IF NOT EXISTS (SELECT 1 FROM rec.TypeDemande WHERE Reference = 'INTCREA')
BEGIN
    SET IDENTITY_INSERT rec.TypeDemande ON;
    INSERT INTO rec.TypeDemande (Id, Reference, Niveau, LibelleEcran, CreationDossier, AffichageTous, DistributionAuto, AffichageDistribution,
        PrioriteGroupe, RegistreArrivee) VALUES (2202901, 'INTCREA', 1, 'Intégration créances banc', 0, 0, 0, 0, 0, 0);
    SET IDENTITY_INSERT rec.TypeDemande OFF;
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
INSERT INTO v2.GERER_PC (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION, GRRPC_NUMERO_INTERNE) VALUES
    (2202951, 1400551, 2202001, 1, ''LIQ'', 0, ''LIQ-2202''), (2202952, 1516372, 2202001, 2, ''ADJ'', 0, NULL), (2202953, 1516372, 2202001, 3, ''MDJ'', 1, NULL);';
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_EDITION_FILE_AMITEL')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_EDITION_FILE_AMITEL', 'Banc EcransGeneresBase lot 8', 'AMICREANCES');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_EDITION_ADMISSIONS_AMITEL')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_EDITION_ADMISSIONS_AMITEL', 'Banc EcransGeneresBase lot 8', '1');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_EDITION_AVIS_MANDATAIRE_AMITEL')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_EDITION_AVIS_MANDATAIRE_AMITEL', 'Banc EcransGeneresBase lot 8', '1');
-- ============================================================ LOT 27 (04/12/2026) : CONTESTATIONS ET DEFAUTS DE REPONSE (ContestationsCreancesV2)
-- fix-ok: cause mesuree au banc (lot 27, 04/12/2026) : « String or binary data would be truncated in table 'num.Compteur', column 'Type'.
-- Truncated value: 'JCRE2' » -- num.Compteur.Type tient 5 caracteres : les series sont JC27K (contestation) et JD27K (defaut de reponse).
-- Le code affaire de la contestation (KCC7, ETCREA_CODE_AFFAIRE_CONTEST) et celui du défaut de réponse (KDR7) : leur série de numéro de rôle
-- (num.Compteur, comme JRO18 de PROC_DBE_INJ), le répertoire JGAFF, leurs événements de création (2CONCEC ; 2DEFREP) et l'événement du
-- débiteur (2CONCECDEB, ETCREA_CODE_EVE_PRO_CONTEST_DEBITEUR). L'article 26-2, tarifé par PROC_DCA, porte l'événement de la contestation.
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'JC27K' AND Annee = YEAR(GETDATE()))
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('JC27K', YEAR(GETDATE()), 'ALC', 4, 'JC', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'JD27K' AND Annee = YEAR(GETDATE()))
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('JD27K', YEAR(GETDATE()), 'ALC', 4, 'JD', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'JGAFF' AND Annee = YEAR(GETDATE()))
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('JGAFF', YEAR(GETDATE()), 'ALC', 4, 'JG', 5, 1);
IF NOT EXISTS (SELECT 1 FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = 'KCC7')
    INSERT INTO v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE,
        R_CODEAFFAIR_NUM_REPERTOIRE, R_CODEAFFAIR_NAT_AFF_PART, R_CODEAFFAIR_CODE_EVE_PRO_CREA)
    VALUES ('KCC7', 'Contestation de créance (banc lot 27)', 'JC27K', 'CX', 1, '0A', '2CONCEC');
IF NOT EXISTS (SELECT 1 FROM v2.CODE_AFFAIRE WHERE R_CODEAFFAIR_VALEUR = 'KDR7')
    INSERT INTO v2.CODE_AFFAIRE (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE,
        R_CODEAFFAIR_NUM_REPERTOIRE, R_CODEAFFAIR_NAT_AFF_PART, R_CODEAFFAIR_CODE_EVE_PRO_CREA)
    VALUES ('KDR7', 'Défaut de réponse de créance (banc lot 27)', 'JD27K', 'CX', 0, 'DRP', '2DEFREP');
-- fix-ok: cause mesuree au banc (lot 27, 04/12/2026) : « String or binary data would be truncated ... 'R_CODEEVEPRO_LIBELLE_ECRAN'. Truncated value:
-- 'Contestation de créance, débiteur ( » -- ce libellé d'écran tient une trentaine de caractères : libellés courts.
IF NOT EXISTS (SELECT 1 FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = '2CONCECDEB')
    INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN) VALUES ('2CONCECDEB', 'Contest. créance débiteur');
IF NOT EXISTS (SELECT 1 FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = '2CONCEC')
    INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN) VALUES ('2CONCEC', 'Contest. créance');
IF NOT EXISTS (SELECT 1 FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = '2DEFREP')
    INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN) VALUES ('2DEFREP', 'Défaut réponse créance');
-- Lot 27, revue du juge (04/12/2026, 4e) : le TEXTE des évènements (EvenementProcedure.ConstructionTexte, :1332-1347 : « Le jj/mm/aaaa, » suivi du
-- développé pour édition du code ; Sauve, :2226-2233 : la convocation du code, seulement si le code porte « avec convocation »). Colonnes de RIG v2 que
-- le banc ne porte pas, ajoutées comme les autres fixtures (PROC_DEP.sql:151). Textes : 2CONCECDEB et 2CONCEC reprennent ceux de RIG_DEV (instance
-- 497611, relevé du chef) ; 2DEFREP, sans convocation, un texte de test. Les UPDATE passent par sp_executesql : ce lot compilerait l'ALTER après.
IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_DEVELOPPE_EDIT') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_DEVELOPPE_EDIT varchar(1000) NULL;
IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_AVEC_CONVOC') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_AVEC_CONVOC bit NULL;
IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_TEXTE_CONVOC') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_TEXTE_CONVOC varchar(max) NULL;
IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_TEXTE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_TEXTE varchar(max) NULL;
IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_TEXTE_CONVOC') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_TEXTE_CONVOC varchar(max) NULL;
EXEC sp_executesql N'UPDATE v2.CODE_EVE_PRO SET R_CODEEVEPRO_DEVELOPPE_EDIT = @d, R_CODEEVEPRO_AVEC_CONVOC = @a, R_CODEEVEPRO_TEXTE_CONVOC = @t WHERE R_CODEEVEPRO_VALEUR = @c;',
    N'@c varchar(10), @d varchar(1000), @a bit, @t varchar(max)', @c = '2CONCECDEB', @d = N'convocation du débiteur devant le Juge Commissaire pour contestation de créances', @a = 1,
    @t = N'Je vous précise à toutes fins utiles, qu''en cas d''absence de votre part, le Juge-commissaire statuera sur votre déclaration de créance en fonction des seuls éléments que lui fourniront les parties présentes. La séance se déroulera dans la salle';
EXEC sp_executesql N'UPDATE v2.CODE_EVE_PRO SET R_CODEEVEPRO_DEVELOPPE_EDIT = @d, R_CODEEVEPRO_AVEC_CONVOC = @a, R_CODEEVEPRO_TEXTE_CONVOC = @t WHERE R_CODEEVEPRO_VALEUR = @c;',
    N'@c varchar(10), @d varchar(1000), @a bit, @t varchar(max)', @c = '2CONCEC', @d = N'convocation devant le Juge Commissaire pour admission de créances', @a = 1,
    @t = N'Je vous précise à toutes fins utiles, qu''en cas d''absence de votre part, le Juge-commissaire statuera sur votre déclaration de créance en fonction des seuls éléments que lui fourniront les parties présentes. La séance se déroulera dans la salle';
EXEC sp_executesql N'UPDATE v2.CODE_EVE_PRO SET R_CODEEVEPRO_DEVELOPPE_EDIT = @d WHERE R_CODEEVEPRO_VALEUR = @c;',
    N'@c varchar(10), @d varchar(1000)', @c = '2DEFREP', @d = N'défaut de réponse à la déclaration de créance';
IF NOT EXISTS (SELECT 1 FROM v2.CEP_ARTICLE WHERE CEPAR_ID_CEPAR = 2701001)
    INSERT INTO v2.CEP_ARTICLE (CEPAR_ID_CEPAR, CEPAR_CODE_EVE_PRO, CEPAR_TYPE_EP, CEPAR_CODE_ARTICLE, CEPAR_NOMBRE, CEPAR_CONDITION, CEPAR_NUM_ORDRE)
    VALUES (2701001, '2CONCECDEB', 'I', '26-2', '1', NULL, 1), (2701002, '2CONCEC', 'I', '26-2', '1', NULL, 1);
-- Le juge et le greffier de la décision du défaut (abrégés utilisables en saisie : JGC27, GRC27).
IF NOT EXISTS (SELECT 1 FROM v2.JUGE WHERE JUG_ABREGE = 'JGC27')
    INSERT INTO v2.JUGE (JUG_ID_JUG, JUG_ABREGE, JUG_CIVILITE, JUG_NOM, JUG_PRENOM) VALUES (2703001, 'JGC27', 'MR', 'JUGECONT', 'Paul');
IF NOT EXISTS (SELECT 1 FROM v2.GREFFIER_ASSERMENTE WHERE GRASS_ABREGE = 'GRC27')
    INSERT INTO v2.GREFFIER_ASSERMENTE (GRASS_ID_GRASS, GRASS_ABREGE, GRASS_CIVILITE, GRASS_NOM, GRASS_PRENOM, GRASS_ACTIF)
    VALUES (2703002, 'GRC27', 'MME', 'GREFFCONT', 'Lou', 1);
-- Le cabinet du 10/06/2099, chambre CC27, 12:00, qui n'admet que le classement CCBER (sans saisie de classement, il est pris seul).
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM v2.AUDIENCE_CABINET WHERE AUDNC_ID_ADNC = 2702001)
    INSERT INTO v2.AUDIENCE_CABINET (AUDNC_ID_ADNC, AUDNC_AUDIENCE, AUDNC_DATE, AUDNC_HEURE, AUDNC_CHAMBRE, AUDNC_ID_JUG, AUDNC_ID_GRASS,
        AUDNC_TYPE_CLASSEMENT_ADMIS) VALUES (2702001, 0, ''20990610'', ''12:00'', ''CC27'', 2703001, 2703002, ''CCBER'');';
-- La contestation 2202104 porte sa date d'acte introductif (obligatoire, OPE_CREANCES_CONTESTATION.cs:431-437) ; la liste n'en change pas.
UPDATE v2.CREANCE_TRANSITOIRE SET CRTRA_DATE_ACTE = '20260210' WHERE CRTRA_ID_CRTRA = 2202104 AND CRTRA_DATE_ACTE IS NULL;
-- fix-ok: cause mesuree au banc (lot 27, 04/12/2026) : la facture d'une contestation prend le client de la PC (ContestationsCreancesV2, clientParDefaut
-- = pc.IdClient) ; sortie « Facturation > Client : Aucun client n'est proposé » : L12PC0001 n'en avait aucun. Client 2603602 (L3CPT, en compte, PROC_DCA).
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_CLIEN') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_CLIEN int NULL;
EXEC sp_executesql N'UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ID_CLIEN = 2603602 WHERE PRCLL_NUM_PC = ''L12PC0001'' AND PRCLL_ID_CLIEN IS NULL;';
-- Une créance SANS RÉPONSE (défaut de réponse, état 3 : rejet total), la plus ancienne de la liste : sa décision OJC.REJ.
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM v2.CREANCE_TRANSITOIRE WHERE CRTRA_ID_CRTRA = 2202130)
    INSERT INTO v2.CREANCE_TRANSITOIRE (CRTRA_ID_CRTRA, CRTRA_DATE_CREATION, CRTRA_DATE_INSERTION_RIG, CRTRA_NATURE_ERREUR, CRTRA_NUM_PC, CRTRA_CIVILITE_CR,
        CRTRA_NOM_CR, CRTRA_REJETE, CRTRA_ETAT_CREANCE, CRTRA_CREANCE_IS_CONTESTE, CRTRA_DEFAUT_REPONSE, CRTRA_NOM_FICHIER, CRTRA_DATE_ACTE)
    VALUES (2202130, DATEADD(DAY, -6, CAST(GETDATE() AS date)), NULL, NULL, ''L12PC0001'', ''PM'', ''CREANCIER DEFAUT F'', 300.00, ''3'', 0, 1,
        ''AMITEL'', ''20260115'');';
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_CODE_EVE_PRO_CONTEST_DEBITEUR')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_CODE_EVE_PRO_CONTEST_DEBITEUR', 'Banc EcransGeneresBase lot 27', '2CONCECDEB');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_CODE_AFFAIRE_DEFAUT_REPONSE')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_CODE_AFFAIRE_DEFAUT_REPONSE', 'Banc EcransGeneresBase lot 27', 'KDR7');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_NATURE_AFFAIRE_DEFAUT_REPONSE')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_NATURE_AFFAIRE_DEFAUT_REPONSE', 'Banc EcransGeneresBase lot 27', 'DRP');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_CODE_ACTE_DEFAUT_REPONSE')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_CODE_ACTE_DEFAUT_REPONSE', 'Banc EcransGeneresBase lot 27', 'QRE');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_TYPE_DECISION_REJET_TOTAL_DEFAUT_REPONSE')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_TYPE_DECISION_REJET_TOTAL_DEFAUT_REPONSE', 'Banc EcransGeneresBase lot 27', 'OJC.REJ');
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'ETCREA_TYPE_DECISION_REJET_PARTIEL_DEFAUT_REPONSE')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('ETCREA_TYPE_DECISION_REJET_PARTIEL_DEFAUT_REPONSE', 'Banc EcransGeneresBase lot 27', 'OJC.REJP');
-- fix-ok: ajout de la convocation de la contestation (lot 27, revue du juge du 04/12/2026) -- cause mesuree : aucune maquette d'edition n'etait
-- reglee pour l'evenement 2CONCEC ; EditionsEvenement.CreerAsync n'ecrivait donc rien et aucun controle ne le voyait.
-- Maquette CEP_EDITION de type I sans destinataire coche (CEPED_DESTI_MODE_ENVOI vide = document interne, EditionsEvenementV2.MaquetteAsync) :
-- une seule ligne DEMANDE_EDITION par contestation, libelle = LIBELLE_DOCUMENT de PRMED_LISTE. Meme forme que CITATION de PROC_GCONV.sql.
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = 'CONVCONT27')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_CODE_DOCUMENT, PRMED_IMPRESSION)
    VALUES ('CONVCONT27', 'Convocation de contestation (banc lot 27)', '<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="Convocation contestation banc" />', 1, 0, NULL, 1);
IF NOT EXISTS (SELECT 1 FROM v2.CEP_EDITION WHERE CEPED_ID_CEPED = 2704001)
    INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI)
    VALUES (2704001, '2CONCEC', 'I', 'CONVCONT27', '');
-- Lot 27, revue du juge (04/12/2026) : la PC porte son DEBITEUR (PRCLL_ID_RPRTR, NOT NULL dans RIG_DEV, PROC_NPC). Sans lui, la contestation n'a pas
-- de defendeur et le geste se refuse. Le defendeur est cette entreprise, designee comme elle (IntegrationCreances.cs:286-291 : ENTRP_DESIGNATION).
IF NOT EXISTS (SELECT 1 FROM rec.Entreprise WHERE Id = 2702101)
BEGIN
    SET IDENTITY_INSERT rec.Entreprise ON;
    INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire) VALUES (2702101, '270210101', 'PM', N'BANC LOT27 DEBITEUR SAS', 'C', 0);
    SET IDENTITY_INSERT rec.Entreprise OFF;
END;
-- Lot 27, revue du juge (04/12/2026, 4e) : l'entreprise débitrice a une ADRESSE (rec.Entreprise.IdAdresse = ENTRP_ID_ADRBS) que le défendeur reprend
-- (IntegrationCreances.cs:293-299 : PRT_ID_ADRBS = ENTRP_ID_ADRBS). Adresse 2702102 posée comme PROC_CINS.sql:141-146 (IDENTITY_INSERT).
IF NOT EXISTS (SELECT 1 FROM rec.Adresse WHERE Id = 2702102)
BEGIN
    SET IDENTITY_INSERT rec.Adresse ON;
    INSERT INTO rec.Adresse (Id, NomVoie, CodePostal, Localite, Pays, EtatInfo) VALUES (2702102, N'1 RUE DU BANC LOT27', '38000', 'GRENOBLE', 'FRA', '1');
    SET IDENTITY_INSERT rec.Adresse OFF;
END;
UPDATE rec.Entreprise SET IdAdresse = 2702102 WHERE Id = 2702101 AND IdAdresse IS NULL;
-- Le banc ne porte pas encore cette colonne (son schema de PROCEDURE_COLLECTIVE est celui des fixtures) : ajoutee comme les autres colonnes de PC ici.
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_RPRTR') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_RPRTR int NULL;
EXEC sp_executesql N'UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_ID_RPRTR = 2702101 WHERE PRCLL_NUM_PC = ''L12PC0001'' AND PRCLL_ID_RPRTR IS NULL;';
