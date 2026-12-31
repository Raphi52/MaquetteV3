-- Jeu de LecteurMesuresProvisoires et EcrivainMesuresProvisoires (« Mesure provisoire », PROC_MESIN), lot 5 du plan « RIG v3
-- 100 % fonctionnel » (plan-676a4b19). Identifiants 1 500 9xx (lot 5 : 1 500 000 a 1 599 999). Colonnes aux types de RIG v2
-- (RigBaseGreffe\GREFFE\MESURE.cs:249-287, TYPE_MESURE.cs:38-46, EVENEMENT_PROCEDURE.cs).
-- Ce jeu est joue AVANT ceux de MJUD et XXAFF (ordre des noms) : MESURE et EVENEMENT_PROCEDURE sont creees ici a l'IDENTIQUE de
-- leur CREATE (PROC_XXAFF.sql, PROC_MJUD.sql), puis recoivent les colonnes de ce lot (nullables). La liste lit TOUTES les mesures :
-- PROC_MESIN.attendu porte aussi les deux de PROC_XXAFF.sql.
-- Les instances de ce jeu sont au code affaire IP15 (PROC_IPE.sql, serie JRI15) : aucun autre ecran ne lit ce type de numero de
-- role ; leurs parties n'ont pas de designation (PROC_PARTIES ne lit que les parties designees : la fiche montre PRT_NOM) ; les
-- evenements sont rattaches a la mesure (EVNPR_ID_MSINS), pas a l'instance.

-- Les types de mesure : EXP15 (une expertise : groupe « Expertise », OPE_MESURE.cs:149), AUT15 (une autre mesure).
EXEC sp_executesql N'
INSERT INTO jeu.TypeMesureV2 (R_TYPEMESURE_VALEUR, R_TYPEMESURE_LIBELLE_ECRAN) VALUES
    (''EXP15'', ''Expertise du banc lot 5''), (''AUT15'', ''Autre mesure du banc lot 5'');';

-- Les mesures :
--   1500901 AUT15, libre : le jumeau accepte de chaque refus (bloc 6 de PROC_MESIN.gestes), avec ses parties et ses evenements ;
--   1500902 EXP15, tenue par une demande MESIN EN COURS sur le sequenceur 2F (Mesure.Sequenceur) : « Verrouillée » -- jumeau
--           libre : 1500901 ;
--   1500903 EXP15, une demande MESIN validee sur 2F : « Modifiée » -- jumeau : 1500901 (sans demande, « À modifier ») ;
--   1500904 sur l'instance 1500915, sans nom ni numero de role : nommee par son numero.
-- Les decisions qui ordonnent ces mesures (toute mesure en a une dans RIG_DEV) sont celles de 1500915 : aucune autre fiche ne montre
-- leur date. fix-ok: posees sur 1500911 a 1500914, elles changeaient PROC_IPSUIVI (« ordonnance du 01/02/1991 »).
EXEC sp_executesql N'
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_TYPE_INSTANCE) VALUES
    (1500911, ''2026IP15911'', ''MESIN ALPHA # MESIN BETA'', ''IP15'', ''IP''),
    (1500912, ''2026IP15912'', ''MESIN GAMMA'', ''IP15'', ''IP''),
    (1500913, ''2026IP15913'', ''MESIN DELTA'', ''IP15'', ''IP''),
    (1500915, NULL, NULL, ''IP15'', NULL);
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_ETAT_REDACTION, DCJDC_ETAT_DIFFUSION, DCJDC_ETAT_STABILITE) VALUES
    (1500951, 1500915, 1, ''19910201'', ''19910201'', ''3'', ''3'', ''2''),
    (1500952, 1500915, 2, ''19910201'', ''19910201'', ''3'', ''3'', ''2''),
    (1500953, 1500915, 3, ''19910201'', ''19910201'', ''3'', ''3'', ''2'');
INSERT INTO jeu.MesureV2 (MSINS_ID_MSINS, MSINS_ID_INSTN, MSINS_ID_DCJDC, MSINS_NUM_MESURE, MSINS_TYPE_MESURE, MSINS_DATE_OUVERTURE,
    MSINS_DATE_LIM_DEPOT_RAPPORT, MSINS_INFORMATIONS) VALUES
    (1500901, 1500911, 1500951, ''2026M15901'', ''AUT15'', ''20260302'', ''20260601'', ''Mesure du banc''),
    (1500902, 1500912, 1500952, ''2026M15902'', ''EXP15'', ''20260303'', NULL, NULL),
    (1500903, 1500913, 1500953, ''2026M15903'', ''EXP15'', ''20260304'', NULL, NULL),
    (1500904, 1500915, 1500951, ''2026M15904'', ''AUT15'', NULL, NULL, NULL);
INSERT INTO jeu.PartieNommeeV2 (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_NOM, PRT_QUALIF_PARTIE) VALUES
    (1500921, 1500911, 1, ''PM'', NULL, ''MESIN ALPHA'', ''D''), (1500922, 1500911, 1, ''M.'', NULL, ''MESIN BETA'', ''F'');
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_MSINS, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE) VALUES
    (1500931, 1500901, 1, ''DESIG15'', ''20260302'', 1, 0), (1500932, 1500901, 2, ''RAPP15'', ''20260601'', 0, 0),
    (1500933, 1500901, 3, ''EXPI15'', ''20260310'', 0, 1);
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, NomAgent, CreeLe) VALUES
    (1500941, ''D2615000941'', ''Q'', ''MESIN'', 1, ''M. AUTRE MESIN'', ''20260305''),
    (1500942, ''D2615000942'', ''V'', ''MESIN'', 0, ''M. AUTRE MESIN'', ''20260306'');
INSERT INTO jeu.DemandeObjet (IdObjet, IdDemande, Nature, Valeur) VALUES
    (1500941, 1500941, ''Mesure'', ''1500902''), (1500942, 1500942, ''Mesure'', ''1500903'');';

-- ============================================================ LES EVENEMENTS DES DATES, LA DEMANDE MESIN ET LA FACTURE (lot 16 du plan-0b5d53ce)
-- Les codes de RIG_DEV (SQL-DEV\DEV, lus le 04/12/2026) : TYPE_OPERATION DEPOTRAP -> EXDEPOTRAP, DEPOTDIL -> EXDEPOTDIL, PROROMIS ->
-- EXPROROMIS (type E, developpes « dépot du rapport de l'expert », « dépot de l'état des diligences », « prorogation du délai de
-- mission », sans futur ni piece) ; TYPE_OPERATION_MESURE est vide dans RIG_DEV et n'est pas reprise (lot 22 du plan-ed72ac5b) :
-- le code des diligences est celui de l'operation, quel que soit le type de mesure. L'article EXORD (titre 0 EUR, groupe de TVA 7) et sa chaine de
-- correspondances jusqu'a 26-EXORD (R-EXORD, periodes 2 a 6 de PROC_DCA.sql), compose de 26-1 et 26-9 (PROC_IPE.sql) et de 26-23
-- (6,05 EUR), comme 24-EXORD et 26-EXORD de RIG_DEV.
-- 1616901 : mesure EXP15 de l'instance 1500914 (saisie le 05/03/2026, affaire 1616921), limite du rapport au 01/06/2026 et son futur
-- EXDEPOTRAP (date maxi, sans date, comme l'evenement 1558759 de RIG_DEV) ; un demandeur sans adresse : aucun client propose.
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PIECE_NUMERISE_INSMES,
    R_CODEEVEPRO_DEVELOPPE_EDIT) VALUES
    (''EXDEPOTRAP'', ''Dépôt du rapport'', ''E'', 0, ''dépot du rapport de l''''expert''),
    (''EXDEPOTDIL'', ''Dépôt de l''''état des diligences'', ''E'', 0, ''dépot de l''''état des diligences''),
    (''EXPROROMIS'', ''Prorogation du délai de mission'', ''E'', 0, ''prorogation du délai de mission'');
INSERT INTO jeu.TypeOperationMesureV2 (R_TYPEOPERAT_VALEUR, R_TYPEOPERAT_CODE_EVE_PRO) VALUES
    (''DEPOTRAP'', ''EXDEPOTRAP''), (''DEPOTDIL'', ''EXDEPOTDIL''), (''PROROMIS'', ''EXPROROMIS'');
INSERT INTO jeu.Affaire (Id, CreeLe) VALUES (1616921, ''20260305'');
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_TYPE_INSTANCE, INSTN_DATE_SAISINE_GREFFE,
    INSTN_ID_AFFRE, INSTN_NUM_REP_GENERAL) VALUES
    (1500914, ''2026IP15914'', ''MESIN EPSILON'', ''IP15'', ''IP'', ''20260305'', 1616921, ''2026015914'');
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_ETAT_REDACTION, DCJDC_ETAT_DIFFUSION, DCJDC_ETAT_STABILITE) VALUES
    (1616951, 1500915, 4, ''19910201'', ''19910201'', ''3'', ''3'', ''2'');
INSERT INTO jeu.MesureV2 (MSINS_ID_MSINS, MSINS_ID_INSTN, MSINS_ID_DCJDC, MSINS_NUM_MESURE, MSINS_TYPE_MESURE, MSINS_DATE_OUVERTURE,
    MSINS_DATE_LIM_DEPOT_RAPPORT) VALUES
    (1616901, 1500914, 1616951, ''2026M16901'', ''EXP15'', ''20260305'', ''20260601'');
INSERT INTO jeu.PartieNommeeV2 (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_NOM, PRT_QUALIF_PARTIE) VALUES
    (1616941, 1500914, 1, ''PM'', ''MESIN EPSILON SARL'', ''MESIN EPSILON'', ''D'');
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_MSINS, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_DATE_MAXI, EVNPR_SURVENU,
    EVNPR_DELAI_EXPIRE, EVNPR_NUMERO_SOURCE, EVNPR_TEXTE, EVNPR_TYPE_EVE_PRO, EVNPR_AVEC_PIECE_NUMERISE) VALUES
    (1616931, 1616901, 1, ''EXDEPOTRAP'', NULL, ''20260601'', 0, 0, ''B0000000-0000-0000-0000-000001616931'',
     ''Au plus tard le 01/06/2026, dépot du rapport de l''''expert'', ''E'', 0);
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1616952, ''EXORD'', ''Ordonnance juge aux expertises'', 0, ''TI'', ''20070604'', ''A'', ''EXORD'', 2300191),
    (1616953, ''26-EXORD'', ''Ordonnance juge aux expertises'', 0, ''TI'', ''20250101'', ''A'', ''26-EXORD'', 2300191),
    (1616954, ''26-23'', ''Ordonnances autres que référés et injonctions de payer.'', 6.05, ''PR'', ''20250101'', ''A'', ''26-23'', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES
    (1616953, 1500983, 1), (1616953, 1616954, 1), (1616953, 1500918, 1);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1616961, ''EXORD'', ''16-EXORD'', ''20160501'', ''R-EXORD'', 2), (1616962, ''16-EXORD'', ''18-EXORD'', ''20180228'', ''R-EXORD'', 3),
    (1616963, ''18-EXORD'', ''21-EXORD'', ''20200501'', ''R-EXORD'', 4), (1616964, ''21-EXORD'', ''24-EXORD'', ''20240501'', ''R-EXORD'', 5),
    (1616965, ''24-EXORD'', ''26-EXORD'', ''20260302'', ''R-EXORD'', 6);';

-- Le mode de facturation de la mesure (lot 16 du plan-0b5d53ce, 04/12/2026) : les reglages MESIN_TYPE_FACTURATION_CLIENT_EN_COMPTE et
-- _DIVERS valent « R » (ne rien faire) dans RIG_DEV : l'agent choisit Facturer ou Tarifer (OPE_FACTU_GESTCOM.cs:947-957, :1882-1903).
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT c, 'Banc EcransGeneresBase lot 16 (plan-0b5d53ce)', v FROM (VALUES ('MESIN_TYPE_FACTURATION_CLIENT_EN_COMPTE', 'R'), ('MESIN_TYPE_FACTURATION_CLIENT_DIVERS', 'R')) AS r (c, v)
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.c);
