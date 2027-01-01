-- Jeu de LecteurRegistresJudiciaires (« Registres judiciaires », PROC_REGJUD), lot 6 du plan-676a4b19. Identifiants 16012xx.
-- Ce qui est retenu ou ecarte, et pourquoi : PROC_REGJUD.attendu. Les instances ont un code affaire (RJ16) absent de CODE_AFFAIRE :
-- les lecteurs qui choisissent leurs instances par type de numero de role ne les voient pas. Aucune audience n'est posee (les
-- ecrans d'audiences les liront toutes) : la chambre reste vide.
-- Colonnes lues ajoutees aux tables du banc et des jeux precedents, aux types de RIG_DEV (SSDT INSTANCE.sql, NATURE_AFFAIRE.sql,
-- DECISION_JUDICIAIRE.sql, TYPE_DECISION.sql, RESSORT.sql, AUDIENCE_CABINET.sql, APPEL_AFFAIRE.sql).
-- Le geste « Impression » (EcrivainRegistresJudiciaires.cs, PROC_REGJUD.gestes) ecrit dans jeu.DemandeEditionV2 : la table et les
-- colonnes qu'il remplit, aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 26/11/2026), ajoutees NULLABLES
-- pour ne pas gener les jeux qui n'ecrivent que leurs colonnes (PROC_POOLEDITION.sql, PROC_RECHERCHE_GED.sql).
-- Les colonnes que le repertoire general recopie de son reglage d'edition (EcrivainRegistresJudiciaires.cs, en tete), aux types de
-- RIG_DEV (SSDT DEMANDE_EDITION.sql:3, :48, :65, :70).
-- Le reglage d'edition du repertoire general (REP_GENERAL) : les colonnes lues, aux types de RIG_DEV (SSDT PARAMETRE_EDITION.sql).
-- fix-ok: mesure le 26/11/2026 sur la copie de dev (serveur 5096, journal : erreur 515 « Cannot insert the value NULL into column
-- 'DMNED_HAS_NUMLRAR' ») : la base V3 garde les colonnes NOT NULL de RIG_DEV mais PAS leurs valeurs par defaut ((0)). Ces
-- colonnes sont donc posees ici NOT NULL SANS defaut (le defaut ne sert qu'a remplir les lignes deja la, puis il est retire),
-- comme dans la base V3 : un ecrivain qui les oublie echoue au banc comme sur la base.

-- Les colonnes viennent peut-etre d'etre ajoutees : insertion compilee a part.
EXEC sp_executesql N'
INSERT INTO jeu.NatureAffaireV2 (R_NATUREAFFA_VALEUR, R_NATUREAFFA_LIBELLE_ECRAN, R_NATUREAFFA_ISO) VALUES (''RJ16N'', ''Nature banc'', ''NAT-ISO'');
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_SURSIS_STATUER, R_TYPEDECISI_ADD_EXPERTISE) VALUES
    (''RJ16D'', ''Jugement banc'', 0, 0), (''RJ16S'', ''Sursis banc'', 1, 0);
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_NUM_REP_GENERAL, INSTN_NATURE_AFFAIRE,
    INSTN_DATE_SAISINE_GREFFE, INSTN_DATE_ACTE, INSTN_DATE_ENROLEMENT, INSTN_TYPE_INSTANCE) VALUES
    -- repertoire general : jugee (Validee), decision prevue (EnCours), avant-dire-droit seul (AFaire, « sans décision »).
    -- Les dates d''acte et d''enrolement servent aux recherches (PROC_REGJUD.recherches).
    (1601201, ''2026R01201'', ''REGJUD UN'', ''RJ16'', ''1201'', ''RJ16N'', ''20250305'', ''20250301'', ''20250306'', ''RJ''),
    (1601202, ''2026R01202'', ''REGJUD DEUX'', ''RJ16'', ''1202'', ''RJ16N'', ''20250306'', ''20250302'', ''20250307'', ''RJ''),
    (1601203, ''2026R01203'', ''REGJUD TROIS'', ''RJ16'', ''1203'', ''RJ16N'', ''20250307'', NULL, NULL, ''RJ''),
    -- ECARTEE : sans numero au repertoire general -- jumelle retenue 1601201
    (1601204, ''2026R01204'', ''REGJUD QUATRE'', ''RJ16'', NULL, ''RJ16N'', ''20250308'', NULL, NULL, ''RJ''),
    -- ECARTEE : sans nature (INNER JOIN NATURE_AFFAIRE) -- jumelle retenue 1601201
    (1601205, ''2026R01205'', ''REGJUD CINQ'', ''RJ16'', ''1205'', NULL, ''20250309'', NULL, NULL, ''RJ''),
    -- une injonction de payer (type IP) : ses decisions forment le registre des decisions IP
    (1601206, ''2026R01206'', ''REGJUD IP'', ''RJ16'', NULL, NULL, NULL, ''20250210'', ''20250211'', ''IP''),
    -- une ordonnance du president (type RP) : AFaire, sans decision
    (1601207, ''2026R01207'', ''REGJUD ORDO'', ''RJ16'', NULL, ''RJ16N'', NULL, ''20250115'', ''20250116'', ''RP''),
    -- ECARTEE : ordonnance sans nature (INNER JOIN NATURE_AFFAIRE) -- jumelle retenue 1601207
    (1601208, ''2026R01208'', ''REGJUD ORDO SANS'', ''RJ16'', NULL, NULL, NULL, ''20250116'', NULL, ''RP'');
-- Le reglage REP_GENERAL : maquette et type de RIG_DEV (LOT2_REP_GEN, FUSION_CRYSTAL, relus au passage precedent du lot 6) ;
-- processus, groupe, nature Tribunal digital et nombre d''exemplaires sont des valeurs du banc, pour voir chaque colonne recopiee.
-- Le banc l''efface ensuite (Program.cs, apres les gestes) pour jouer le cas sans reglage.
INSERT INTO jeu.ParametreEditionV2 (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_CODE_ENTITE_SOURCE, PRMED_CODE_PROCESSUS, PRMED_CODE_MAQUETTE,
    PRMED_TYPE_GENERATION, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_NUM_GROUPE_IMPRESSION, PRMED_CODE_CFECP,
    PRMED_TRIBUNAL_DIGITAL_NATURE_DOC) VALUES
    (''REP_GENERAL'', ''Répertoire général'', ''<PARAMETRES CODE_MAQUETTE="LOT2_REP_GEN" TYPE_GENERATION="FUSION_CRYSTAL" />'', NULL,
     ''PROC_REGJUD'', ''LOT2_REP_GEN'', ''FUSION_CRYSTAL'', 2, 0, ''RegGeneral16'', NULL, ''RJ16TD'');
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE, DCJDC_DATE_PREVUE, DCJDC_TYPE_DECISION,
    DCJDC_NUM_REPERTOIRE, DCJDC_AVANT_DIRE_DROIT, DCJDC_RESSORT) VALUES
    (1601211, 1601201, 1, ''20250320'', ''20250320'', ''RJ16D'', NULL, NULL, ''1''),
    (1601212, 1601202, 1, NULL, ''20250315'', NULL, NULL, NULL, NULL),
    -- ECARTEE de la ligne : avant-dire-droit -- jumelle retenue 1601211 ; l''instance 1601203 reste, « sans décision »
    (1601213, 1601203, 1, ''20250318'', NULL, ''RJ16D'', NULL, ''1'', NULL),
    -- le registre des decisions IP : une ligne par decision dont le type existe
    (1601221, 1601206, 1, ''20250212'', NULL, ''RJ16D'', ''301'', NULL, NULL),
    -- ECARTEE : type de decision inconnu (INNER JOIN TYPE_DECISION) -- jumelle retenue 1601221
    (1601222, 1601206, 2, ''20250213'', NULL, ''RJ16X'', ''302'', NULL, NULL);';
