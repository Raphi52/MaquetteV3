-- Jeu des cinq écrans des EXPERTISES de l'Expresso (lot 26 du plan-0b5d53ce, 11/12/2026) : PROC_EXPERTBALANCE, PROC_EXPERTCOMPTES, PROC_EXPERTERB,
-- PROC_GESTBANQEXP et PROC_EXPERTTRANSFERT lisent ces lignes (premier de leurs jeux dans l'ordre des noms ; les autres .sql sont vides). Identifiants
-- 26260xx. Types de RIG_DEV (lus le 11/12/2026 sur la copie de dev : COMPTE_MESURE, BANQUE_EXPERTISE, TYPE_OPERATION, EVENEMENT_PROCEDURE).
-- Dates en 2001 : aucun autre jeu n'y écrit. Les tables INSTANCE, MESURE et QUALIF_PROFESSION sont créées ici à la forme de leur premier jeu
-- (PROC_GCONV.sql, PROC_MESIN.sql, Retires/PROC_MANDATAIRE.sql), qui passent après.
--   Instances : 2626001 2001R26001 ALPHA c/ BETA ; 2626002 2001R26002 GAMMA c/ DELTA ; 2626003 EXPERTISE (le compte général) ; 2626004 2001R26004,
--     rattachée à 2626001 (INSTN_ID_INSTN_INSTANCE_PRINCIPA : sa partie OMEGA se choisit pour approvisionner 2626011, frmRecConsign :160-176).
--   Mesures : 2626011 2001E26011 EXP ouverte le 10/01/2001 ; 2626012 2001E26012 EXP clôturée le 30/06/2001 ; 2626013 EXPERTISE ;
--     2626014 2001M26014 AUT (une « autre » mesure) ; 2626015 2001E26015 EXP ouverte le 01/08/2001, sans écriture.
--   Banques d'expertises : 2626051 CDC26 (par défaut, lettres-chèques n° 120), 2626052 CAT26, 2626053 VIDE26 (aucune écriture).
--   Écritures : 2626061 RCI 1500 (ALPHA, CDC26, non pointée), 2626062 VA 600 (expert, pointée REL26 le 31/03/2001), 2626063 RCI 200 (GAMMA),
--     2626064 DECONS 200 (GAMMA), 2626065 DEBIT 2000 et 2626066 CREDIT 2000 (le transfert CDC26 -> CAT26 du 01/04/2001), 2626067 RCC 800 (2626014, CAT26).
-- TYPE_OPERATION à la forme de PROC_MESIN.sql (joué après, qui n'écrit ni le libellé ni nos codes) ; le libellé (NOT NULL dans RIG_DEV) ajouté NULL.

EXEC sp_executesql N'
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_ID_INSTN_INSTANCE_PRINCIPA) VALUES
    (2626001, ''2001R26001'', ''ALPHA c/ BETA'', NULL), (2626002, ''2001R26002'', ''GAMMA c/ DELTA'', NULL),
    (2626003, ''EXPERTISE'', ''Instance créée pour le compte expertise général'', NULL), (2626004, ''2001R26004'', ''ALPHA appel'', 2626001);
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_ETAT_REDACTION, DCJDC_ETAT_DIFFUSION, DCJDC_ETAT_STABILITE) VALUES
    (2626021, 2626001, 1, ''19910201'', ''19910201'', ''3'', ''3'', ''2''),
    (2626022, 2626002, 1, ''19910201'', ''19910201'', ''3'', ''3'', ''2''),
    (2626023, 2626003, 1, ''19910201'', ''19910201'', ''3'', ''3'', ''2''),
    (2626024, 2626002, 2, ''19910201'', ''19910201'', ''3'', ''3'', ''2''),
    (2626025, 2626002, 3, ''19910201'', ''19910201'', ''3'', ''3'', ''2'');
INSERT INTO jeu.MesureV2 (MSINS_ID_MSINS, MSINS_ID_INSTN, MSINS_ID_DCJDC, MSINS_NUM_MESURE, MSINS_TYPE_MESURE, MSINS_DATE_OUVERTURE, MSINS_DATE_CLOTURE) VALUES
    (2626011, 2626001, 2626021, ''2001E26011'', ''EXP'', ''20010110'', NULL), (2626012, 2626002, 2626022, ''2001E26012'', ''EXP'', ''20010201'', ''20010630''),
    (2626013, 2626003, 2626023, ''EXPERTISE'', ''EXP'', NULL, NULL), (2626014, 2626002, 2626024, ''2001M26014'', ''AUT'', ''20010301'', NULL),
    (2626015, 2626002, 2626025, ''2001E26015'', ''EXP'', ''20010801'', NULL);
INSERT INTO jeu.PartieNommeeV2 (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_NOM, PRT_QUALIF_PARTIE) VALUES
    (2626031, 2626001, 1, ''M.'', ''ALPHA'', ''ALPHA'', ''DEM''), (2626032, 2626001, 2, ''PM'', ''BETA SARL'', ''BETA SARL'', ''DEF''),
    (2626033, 2626002, 1, ''MME'', ''GAMMA'', ''GAMMA'', ''DEM''), (2626034, 2626004, 1, ''M.'', ''OMEGA'', ''OMEGA'', ''DEM'');
IF NOT EXISTS (SELECT 1 FROM ref.QualificationProfession WHERE Code = ''ARC26'')
    INSERT INTO ref.QualificationProfession (Code, Libelle) VALUES (''ARC26'', ''Architecte'');
INSERT INTO jeu.ParticipantNommeV2 (PRTCP_ID_PRTCP, PRTCP_ID_MSINS, PRTCP_NOM, PRTCP_CIVILITE, PRTCP_TYPE_PARTICIPANT, PRTCP_QUALIF_PROFESSION) VALUES
    (2626041, 2626011, ''EXPERT UN'', ''M.'', ''EXP'', ''ARC26'');
INSERT INTO jeu.BanqueV2 (BNQEX_ID_BNQEX, BNQEX_CODE, BNQEX_NOM, BNQEX_POUR_LC, BNQEX_LC_COMPTEUR, BNQEX_LC_MODELE, BNQEX_DEFAUT) VALUES
    (2626051, ''CDC26'', ''CAISSE DES DEPOTS 26'', 1, 120, ''Expresso_LC_CDC'', 1), (2626052, ''CAT26'', ''COMPTE A TERME 26'', 0, 1, NULL, 0),
    (2626053, ''VIDE26'', ''BANQUE VIDE 26'', 0, 1, NULL, 0);
INSERT INTO jeu.TypeOperationMesureV2 (R_TYPEOPERAT_VALEUR, R_TYPEOPERAT_SIMPLIFIE_EDIT, R_TYPEOPERAT_CODE_EVE_PRO)
SELECT v, s, c FROM (VALUES (''RCI'', ''consignation initiale'', ''EXRCI''), (''RCC'', ''consignation comp.'', ''EXRCC''), (''VA'', ''acompte'', ''EXVA''),
    (''DECONS'', ''déconsignation'', ''EXDECONS''), (''DEBIT'', ''écriture au débit'', NULL), (''CREDIT'', ''écriture au crédit'', NULL)) AS t(v, s, c)
WHERE NOT EXISTS (SELECT 1 FROM jeu.TypeOperationMesureV2 WHERE R_TYPEOPERAT_VALEUR = t.v);
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_SIMPLIFIE_EDIT)
SELECT v, l, s FROM (VALUES (''EXRCI'', ''Consignation initiale'', ''réception d''''une consignation initiale''),
    (''EXRCC'', ''Consignation complémentaire'', ''réception d''''une consignation complémentaire'')) AS t(v, l, s)
WHERE NOT EXISTS (SELECT 1 FROM jeu.TypeEvenementV2 WHERE R_CODEEVEPRO_VALEUR = t.v);
INSERT INTO jeu.OperationMesureV2 (CPTME_ID_CPTME, CPTME_ID_MSINS, CPTME_ID_PRT, CPTME_ID_PRTCP, CPTME_TYPE_OPERATION, CPTME_DATE, CPTME_MONTANT_TTC, CPTME_ACQUITTE,
    CPTME_DATE_POINTAGE, CPTME_REFERENCE_POINTAGE, CPTME_LIBELLE, CPTME_NOM_TIREUR, CPTME_BANQUE_TIREUR, CPTME_NUM_TITRE, CPTME_ID_BANQU, CPTME_MODE_PAIEMENT) VALUES
    (2626061, 2626011, 2626031, NULL, ''RCI'', ''20010115'', 1500, 0, NULL, NULL, '''', ''ALPHA'', ''LCL'', ''0045871'', 2626051, ''CH''),
    (2626062, 2626011, NULL, 2626041, ''VA'', ''20010310'', 600, 0, ''20010331'', ''REL26'', '''', '''', '''', '''', 2626051, NULL),
    (2626063, 2626012, 2626033, NULL, ''RCI'', ''20010205'', 200, 0, NULL, NULL, '''', ''GAMMA'', '''', '''', 2626051, ''VI''),
    (2626064, 2626012, 2626033, NULL, ''DECONS'', ''20010615'', 200, 0, NULL, NULL, '''', '''', '''', '''', 2626051, NULL),
    (2626065, 2626013, NULL, NULL, ''DEBIT'', ''20010401'', 2000, 0, NULL, NULL, ''Placement'', '''', '''', ''T26'', 2626051, NULL),
    (2626066, 2626013, NULL, NULL, ''CREDIT'', ''20010401'', 2000, 0, NULL, NULL, ''Placement'', '''', '''', ''T26'', 2626052, NULL),
    (2626067, 2626014, 2626033, NULL, ''RCC'', ''20010501'', 800, 0, NULL, NULL, '''', ''GAMMA'', '''', '''', 2626052, ''CH'');
';
