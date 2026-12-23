-- L'IMPRESSION LEGALE DE « Publicités en attente » (colonne « Impleg » de RIG v2, OPE_LIST_EVE_PRO_EN_ATTENTE.cs:1458-1545 ; EcrivainPublicitesEnAttente,
-- conv-2904, 20/12/2026) : les decisions des publicites, posees JUSTE AVANT les gestes de Jeux/Apres/PROC_EPENATTENTE.gestes (en-tete de Jeux/Apres
-- dans Program.cs) -- jouees dans Jeux/, elles entreraient dans les listes d'autres ecrans avant leurs gestes. Les tables et colonnes de la decision
-- sont celles de PROC_IMPLEG.sql et PROC_REDA_MASSE.sql, joues avant ; le type ILSANS20 (sans mesure liee) est celui de PROC_IMPLEG.sql. Le reglage
-- REDA_MINUTE_IMPLEG est absent du banc : la minute est imprimee et gardee (DocumentREDA.cs:1883) ; le reglage a 0 (RIG_DEV) et la nature Tribunal
-- digital sont mesures par tests/EditionsCheck/Minutes.cs.
-- Identifiants 7 201 9xx (sous les plus grands des jeux : un geste qui cree une ligne prend la plus grande + 1), roles 2025J721xx ;
-- audiences de plus d'un an (hors des fenetres des autres ecrans d'audience), numerotees 7 201 95x : un geste qui cree une audience prend la
-- plus grande + 1 (7202008 est deja pris quand ce jeu est joue).
--   - EPA ALPHA (7202301) : sa decision 7201941 « Révisé à rendre » (3) -> impression legale d'office ;
--   - EPA BETA (7202302) : sa decision 7201942 « Rendu avant signature » (4) -> sur demande, pas d'office ;
--   - EPA ZETA (7201936) : sa decision 7201943 « Rendu avant signature » (4), cochee sur demande ; son type ILEXP20 a une expertise liee :
--     sa mesure 2000799, sans numero, recoit le JMEXP de 1991 (l'annee de la decision ; compteur 1991 pose ici, celui de 1990 sert a
--     PROC_IMPLEG, joue apres), ajoute aux numeros de la demande de l'instance (:1525-1531). Mesure 2000799 : sous le plus grand identifiant
--     des jeux, un geste qui cree une mesure (MAX + 1) n'est pas decale ;
--   - EPA ETA (7201937) : AUCUNE decision -> jamais (« Pas de DJ associée ») ;
--   - EPA THETA (7201938) : sa decision 7201944 a l'etat 1 (brouillon) -> jamais, meme sur demande ;
--   - EPA IOTA (7201939) : sa decision 7201945 « Révisé à rendre » (3), l'impression legale decochee (« Aucune »).
-- Les quatre dernieres ont leurs evenements deja crees (comme BETA) : le geste ne cree que la demande, le traitement et l'impression legale.
-- Toutes sur la PC BETA 1400102 : le bloc 3 compte les evenements EPA72 de la PC EPSILON 1400105.
IF COL_LENGTH('v2.DECISION_JUDICIAIRE', 'DCJDC_ID_APPAF_DELIBERER') IS NULL ALTER TABLE v2.DECISION_JUDICIAIRE ADD DCJDC_ID_APPAF_DELIBERER int NULL;
EXEC sp_executesql N'
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, DateAudience, Heure, EstAudience, TypeAudience) VALUES
    (7201951, DATEADD(day, -370, @aujourdhui), ''09:30'', 1, ''AUD''), (7201952, DATEADD(day, -368, @aujourdhui), ''14:00'', 1, ''AUD''),
    (7201953, DATEADD(day, -375, @aujourdhui), ''09:30'', 1, ''AUD''), (7201954, DATEADD(day, -373, @aujourdhui), ''14:00'', 1, ''AUD''),
    (7201955, DATEADD(day, -380, @aujourdhui), ''09:30'', 1, ''AUD''), (7201956, DATEADD(day, -378, @aujourdhui), ''14:00'', 1, ''AUD''),
    (7201957, DATEADD(day, -385, @aujourdhui), ''09:30'', 1, ''AUD''), (7201958, DATEADD(day, -383, @aujourdhui), ''14:00'', 1, ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_ID_PRCLL, INSTN_NUM_REP_GENERAL, INSTN_TYPE_INSTANCE) VALUES
    (7201906, ''2025J72106'', ''EPA ZETA'', 1400102, ''2025072106'', ''CX''),
    (7201907, ''2025J72107'', ''EPA ETA'', 1400102, ''2025072107'', ''CX''),
    (7201908, ''2025J72108'', ''EPA THETA'', 1400102, ''2025072108'', ''CX''),
    (7201909, ''2025J72109'', ''EPA IOTA'', 1400102, ''2025072109'', ''CX'');
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, NumeroAppel, CodePlumitif, TypeClassement) VALUES
    (7201911, 7201906, 1, 7201951, ''J_1'', ''DEL'', ''''), (7201912, 7201906, 2, 7201952, ''J_1'', NULL, ''''),
    (7201913, 7201907, 1, 7201953, ''J_1'', ''DEL'', ''''), (7201914, 7201907, 2, 7201954, ''J_1'', NULL, ''''),
    (7201915, 7201908, 1, 7201955, ''J_1'', ''DEL'', ''''), (7201916, 7201908, 2, 7201956, ''J_1'', NULL, ''''),
    (7201917, 7201909, 1, 7201957, ''J_1'', ''DEL'', ''''), (7201918, 7201909, 2, 7201958, ''J_1'', NULL, ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_ID_PRCLL, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU,
    EVNPR_DELAI_EXPIRE, EVNPR_NUMERO_SOURCE) VALUES
    (7201923, 7201906, NULL, 1, ''EPA72'', DATEADD(day, -368, @aujourdhui), 1, 0, ''72022030-0000-0000-0000-000000000000''),
    (7201924, NULL, 1400102, 4, ''EPA72'', DATEADD(day, -368, @aujourdhui), 1, 0, ''72022040-0000-0000-0000-000000000000''),
    (7201925, 7201907, NULL, 1, ''EPA72'', DATEADD(day, -373, @aujourdhui), 1, 0, ''72022050-0000-0000-0000-000000000000''),
    (7201926, NULL, 1400102, 2, ''EPA72'', DATEADD(day, -373, @aujourdhui), 1, 0, ''72022060-0000-0000-0000-000000000000''),
    (7201927, 7201908, NULL, 1, ''EPA72'', DATEADD(day, -378, @aujourdhui), 1, 0, ''72022070-0000-0000-0000-000000000000''),
    (7201928, NULL, 1400102, 5, ''EPA72'', DATEADD(day, -378, @aujourdhui), 1, 0, ''72022080-0000-0000-0000-000000000000''),
    (7201929, 7201909, NULL, 1, ''EPA72'', DATEADD(day, -383, @aujourdhui), 1, 0, ''72022090-0000-0000-0000-000000000000''),
    (7201930, NULL, 1400102, 3, ''EPA72'', DATEADD(day, -383, @aujourdhui), 1, 0, ''72022100-0000-0000-0000-000000000000'');
INSERT INTO v2.EVENEMENT_PROCEDURE_EN_ATTENTE (EVNPA_ID_EVNPA, EVNPA_ID_APPAF_DELIBERER, EVNPA_ID_APPAF_PRONONCER, EVNPA_CODE_EVE_PRO,
    EVNPA_DATE_TRAITEMENT, EVNPA_EP_FUTUR_PC_A_CREER, EVNPA_ID_EVNPR_INST, EVNPA_ID_EVNPR_PC) VALUES
    (7201936, 7201911, 7201912, ''EPA72'', NULL, 0, 7201923, 7201924),
    (7201937, 7201913, 7201914, ''EPA72'', NULL, 0, 7201925, 7201926),
    (7201938, 7201915, 7201916, ''EPA72'', NULL, 0, 7201927, 7201928),
    (7201939, 7201917, 7201918, ''EPA72'', NULL, 0, 7201929, 7201930);
UPDATE v2.INSTANCE SET INSTN_TYPE_INSTANCE = ''CX'' WHERE INSTN_ID_INSTN IN (7202101, 7202102);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION, DCJDC_ETAT_REDACTION,
                                    DCJDC_ETAT_DIFFUSION, DCJDC_ETAT_STABILITE, DCJDC_NUM_REPERTOIRE, DCJDC_ID_APPAF_DELIBERER, DCJDC_ID_APPAF_PRONONCER) VALUES
    (7201941, 7202101, 1, DATEADD(day, -390, @aujourdhui), DATEADD(day, -390, @aujourdhui), ''ILSANS20'', ''3'', ''3'', ''2'', ''2507250001'', 7202401, 7202402),
    (7201942, 7202102, 1, DATEADD(day, -290, @aujourdhui), DATEADD(day, -290, @aujourdhui), ''ILSANS20'', ''4'', ''1'', ''2'', ''2507250002'', 7202403, 7202404),
    (7201943, 7201906, 1, ''1991-05-14'', ''1991-05-14'', ''ILEXP20'', ''4'', ''1'', ''2'', ''2507250003'', 7201911, 7201912),
    (7201944, 7201908, 1, DATEADD(day, -378, @aujourdhui), NULL, ''ILSANS20'', ''1'', ''1'', ''1'', NULL, 7201915, 7201916),
    (7201945, 7201909, 1, DATEADD(day, -383, @aujourdhui), DATEADD(day, -383, @aujourdhui), ''ILSANS20'', ''3'', ''3'', ''2'', ''2507250005'', 7201917, 7201918);',
    N'@aujourdhui datetime', @aujourdhui;
EXEC sp_executesql N'
-- La décision d''expertise porte une grosse supplémentaire (EditionsLegalesV2 : « 1 ») : sa minute, cette grosse à imprimer, et la copie gardée non imprimée.
UPDATE v2.TYPE_DECISION SET R_TYPEDECISI_SUPPLEMENT_GROSSE = ''1'' WHERE R_TYPEDECISI_VALEUR = ''ILEXP20'';
INSERT INTO v2.MESURE (MSINS_ID_MSINS, MSINS_ID_INSTN, MSINS_ID_DCJDC, MSINS_NUM_MESURE) VALUES (2000799, 7201906, 7201943, NULL);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''JMEXP'' AND Annee = 1991)
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JMEXP'', 1991, ''ALC'', 4, ''X'', 5, 1);';
