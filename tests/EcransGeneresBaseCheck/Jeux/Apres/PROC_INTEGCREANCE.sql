-- « Intégrer des créances » (lot 37 du plan-9ec7f16d, 24/12/2026) : les donnees posees JUSTE AVANT Jeux/Apres/PROC_INTEGCREANCE.gestes.
-- Les colonnes que RIG v2 remplit sur l'instance d'une contestation (types de RIG_DEV) et le texte de son acte (CODE_ACTE_PROCE « QRE » de RIG_DEV).
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM jeu.TypeActeProcedureV2 WHERE R_CODEACTEPR_VALEUR = ''QRE'') INSERT INTO jeu.TypeActeProcedureV2 (R_CODEACTEPR_VALEUR, R_CODEACTEPR_LIBELLE_ECRAN, R_CODEACTEPR_ISO) VALUES (''QRE'', ''Requête du représentant'', ''02'');
UPDATE jeu.TypeActeProcedureV2 SET R_CODEACTEPR_DEVELOPPE_EDIT = ''requête du représentant des créanciers'' WHERE R_CODEACTEPR_VALEUR = ''QRE'';
-- La contestation 2202114 : son audience est saisie, mais le fichier du mandataire ne porte pas la date de son acte introductif (81 % des contestations de RIG_DEV).
INSERT INTO jeu.CreanceRecueV2 (CRTRA_ID_CRTRA, CRTRA_DATE_CREATION, CRTRA_DATE_INSERTION_RIG, CRTRA_NATURE_ERREUR, CRTRA_NUM_PC,
    CRTRA_CIVILITE_CR, CRTRA_NOM_CR, CRTRA_REJETE, CRTRA_DATE_ACTE, CRTRA_CREANCE_IS_CONTESTE, CRTRA_DEFAUT_REPONSE, CRTRA_NOM_FICHIER,
    CRTRA_LIGNE_ADRESSE_CR, CRTRA_CP_CR, CRTRA_VILLE_CR, CRTRA_ID_CAB, CRTRA_TYPE_CLASSEMENT, CRTRA_HEURE_CONVOC, CRTRA_LIEU_CONTEST_CREANCE)
VALUES (2202114, DATEADD(DAY, -2, @aujourdhui), NULL, NULL, ''L12PC0001'', ''PM'', ''CREANCIER SANS DATE'', 90.00, NULL, 1, 0, ''AMITEL'',
    ''5 RUE DU LOT'', ''38000'', ''GRENOBLE'', 990101, ''CCBER'', ''12:00'', ''la salle du banc'');
-- Son creancier a un avocat de la base : le controle de la civilite « ND » (lot 24 du plan-30d57fd7) lit sa fiche, et l''erreur 500 de 7010202 (RIG_DEV) venait de la.
UPDATE jeu.CreanceRecueV2 SET
    CRTRA_ID_MNDTR = (SELECT TOP (1) MNDTR_ID_MNDTR FROM jeu.AvocatNommeV2 WHERE MNDTR_CIVILITE = ''ME'' AND MNDTR_ID_ADRBS IS NOT NULL ORDER BY MNDTR_ID_MNDTR),
    CRTRA_ID_ADRBS_MAND = (SELECT TOP (1) MNDTR_ID_ADRBS FROM jeu.AvocatNommeV2 WHERE MNDTR_CIVILITE = ''ME'' AND MNDTR_ID_ADRBS IS NOT NULL ORDER BY MNDTR_ID_MNDTR)
WHERE CRTRA_ID_CRTRA = 2202114;
', N'@aujourdhui date', @aujourdhui;
-- La lettre recommandee d'un creancier a l'etranger (Apres, bloc 17) : le code affaire KCC9, dont l'evenement 2CONCEC9 envoie au creancier (D,LRAR) une convocation dont le reglage met les
-- recommandes dans la file Amitel AMIJUD, comme CCREAN_CONV_CRE de RIG_DEV ; l'imprime JLRAR est celui de PROC_SURVIP.sql. 2202115 vient d'Allemagne, 2202116 (son jumeau) de Grenoble.
INSERT INTO ref.Pays (Code, EstCee) SELECT 'DEU', 1 WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = 'DEU');
EXEC sp_executesql N'
INSERT INTO jeu.LotV2 (LOT_NOM, LOT_ACTIF) SELECT ''AMIJUD'', 1 WHERE NOT EXISTS (SELECT 1 FROM jeu.LotV2 WHERE LOT_NOM = ''AMIJUD'');
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_DEVELOPPE_EDIT) VALUES (''2CONCEC9'', ''Contestation en LRAR (banc)'', ''convocation devant le Juge Commissaire pour admission de créances'');
INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE, R_CODEAFFAIR_NUM_REPERTOIRE, R_CODEAFFAIR_NAT_AFF_PART,
    R_CODEAFFAIR_CODE_EVE_PRO_CREA) VALUES (''KCC9'', ''Contestation en LRAR (banc)'', ''JRJC'', ''JC'', 1, ''0A'', ''2CONCEC9'');
INSERT INTO jeu.EditionParEvenementV2 (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI) VALUES (2270109, ''2CONCEC9'', ''I'', ''CONVLRAR37'', ''D,LRAR'');
INSERT INTO jeu.ParametreEditionV2 (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE) VALUES (''CONVLRAR37'', ''Convoc créancier (banc 37)'',
    ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" IMPRESSION="1" LIBELLE_DOCUMENT="Convoc créancier (banc 37)" LOT_LRAR="AMIJUD" TYPE_GENERATION="FUSION_RIG" />'');
INSERT INTO jeu.CreanceRecueV2 (CRTRA_ID_CRTRA, CRTRA_DATE_CREATION, CRTRA_NUM_PC, CRTRA_CIVILITE_CR, CRTRA_NOM_CR, CRTRA_REJETE, CRTRA_DATE_ACTE, CRTRA_CREANCE_IS_CONTESTE,
    CRTRA_DEFAUT_REPONSE, CRTRA_NOM_FICHIER, CRTRA_LIGNE_ADRESSE_CR, CRTRA_CP_CR, CRTRA_VILLE_CR, CRTRA_PAYS_CR, CRTRA_ID_CAB, CRTRA_TYPE_CLASSEMENT, CRTRA_HEURE_CONVOC, CRTRA_LIEU_CONTEST_CREANCE)
VALUES (2202115, DATEADD(DAY, -1, @aujourdhui), ''L12PC0001'', ''PM'', ''CREANCIER D ALLEMAGNE'', 70.00, @aujourdhui, 1, 0, ''AMITEL'', ''8 HAUPTSTRASSE'', ''77654'', ''OFFENBURG'', ''DEU'', 990101,
        ''CCBER'', ''12:00'', ''la salle du banc''),
       (2202117, DATEADD(DAY, -1, @aujourdhui), ''L12PC0001'', ''PM'', ''CREANCIER SANS DATE NON PLUS'', 50.00, NULL, 1, 0, ''AMITEL'', ''9 RUE DU BANC'', ''38000'', ''GRENOBLE'', NULL, 990101,
        ''CCBER'', ''12:00'', ''la salle du banc''),
       (2202116, DATEADD(DAY, -1, @aujourdhui), ''L12PC0001'', ''PM'', ''CREANCIER DE GRENOBLE'', 60.00, @aujourdhui, 1, 0, ''AMITEL'', ''8 RUE DU BANC'', ''38000'', ''GRENOBLE'', NULL, 990101,
        ''CCBER'', ''12:00'', ''la salle du banc''),
       (2202118, DATEADD(DAY, -1, @aujourdhui), ''L12PC0001'', ''SARLU'', ''CREANCIER MAL NOMME'', 40.00, @aujourdhui, 1, 0, ''AMITEL'', ''10 RUE DU BANC'', ''38000'', ''GRENOBLE'', NULL, 990101,
        ''CCBER'', ''12:00'', ''la salle du banc'');
', N'@aujourdhui date', @aujourdhui;
-- RIG v2 2026.6.6 : une civilite « ND » s'integre apres confirmation (bloc 14h, 14i) ; celle du mandataire manquante reste refusee (bloc 14j).
INSERT INTO ref.Civilite (Code) SELECT 'ND' WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = 'ND');
EXEC sp_executesql N'
INSERT INTO jeu.CreanceRecueV2 (CRTRA_ID_CRTRA, CRTRA_DATE_CREATION, CRTRA_NUM_PC, CRTRA_CIVILITE_CR, CRTRA_NOM_CR, CRTRA_REJETE, CRTRA_DATE_ACTE, CRTRA_CREANCE_IS_CONTESTE, CRTRA_DEFAUT_REPONSE,
    CRTRA_NOM_FICHIER, CRTRA_LIGNE_ADRESSE_CR, CRTRA_CP_CR, CRTRA_VILLE_CR, CRTRA_CIVILITE_MAND, CRTRA_NOM_MAND, CRTRA_LIGNE_ADRESSE_MAND, CRTRA_CP_MAND, CRTRA_VILLE_MAND, CRTRA_ID_CAB,
    CRTRA_TYPE_CLASSEMENT, CRTRA_HEURE_CONVOC, CRTRA_LIEU_CONTEST_CREANCE)
VALUES (2202119, DATEADD(DAY, -1, @aujourdhui), ''L12PC0001'', ''ND'', ''CREANCIER SANS CIVILITE'', 30.00, @aujourdhui, 1, 0, ''AMITEL'', ''11 RUE DU BANC'', ''38000'', ''GRENOBLE'', ''ND'',
        ''MANDATAIRE SANS CIVILITE'', ''12 RUE DU BANC'', ''38000'', ''GRENOBLE'', 990101, ''CCBER'', ''12:00'', ''la salle du banc''),
       (2202120, DATEADD(DAY, -1, @aujourdhui), ''L12PC0001'', ''PM'', ''CREANCIER AU MANDATAIRE SANS CIVILITE'', 20.00, @aujourdhui, 1, 0, ''AMITEL'', ''13 RUE DU BANC'', ''38000'', ''GRENOBLE'', NULL,
        ''MANDATAIRE ANONYME'', ''14 RUE DU BANC'', ''38000'', ''GRENOBLE'', 990101, ''CCBER'', ''12:00'', ''la salle du banc'');
', N'@aujourdhui date', @aujourdhui;
