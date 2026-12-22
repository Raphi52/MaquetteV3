-- Jeu de LecteurCabinets / EcrivainCabinets (« Cabinets », PROC_CABINET), lot 14 du plan-676a4b19. Identifiants 24004xx. Ce jeu est joue
-- AVANT ceux qui creent AUDIENCE_CABINET (PROC_COMPO, le premier), APPEL_AFFAIRE (PROC_COMPO) et CODE_CABINET (PROC_PREAUD) : il leur
-- donne la definition de ces jeux, plus les colonnes de RIG_DEV (AUDIENCE_CABINET.cs de RigBaseGreffe) que la creation d'un cabinet
-- ecrit, avec leur valeur par defaut de la V2 (les INSERT des autres jeux ne les nomment pas). TYPE_AUD_CAB : aucun autre jeu.
-- Le juge 1400501 (JUN14) et 1400502 (JDE14) sont ceux de PROC_CHM.sql, le greffier 1702511 (G17A) celui de PROC_COMPO.sql : joues apres
-- ce jeu, ils sont la quand le lecteur lit. Les lignes AUDNC_AUDIENCE = 0 des autres jeux n'ont pas de type : elles restent hors de l'ecran.

EXEC sp_executesql N'
-- L14T1 exige un code cabinet (R_TYPEAUDCAB_PARAMETRAGE_CABINET), L14T2 non (jumeau).
INSERT INTO pcol.TypeAudience (Code, Libelle, AParametrageCabinet) VALUES
    (''L14T1'', ''TYPE BANC CODE EXIGE'', 1), (''L14T2'', ''TYPE BANC LIBRE'', 0);
INSERT INTO pcol.Cabinet (Code, Libelle) VALUES (''L14C1'', ''CABINET BANC UN''), (''L14C2'', ''CABINET BANC DEUX'');
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, TypeAudience, Cabinet, DateAudience, Heure, IdJuge, IdGreffierAssermente) VALUES
    -- Son greffier 1702511 (G17A) est pose par PROC_COMPO.sql, qui le cree : la cle etrangere vers ref.GreffierAssermente l''exige.
    (2400401, 0, ''L14T1'', ''L14C1'', ''20990310'', ''09:00'', 1400501, NULL),
    (2400402, 0, ''L14T2'', NULL, ''20200106'', ''14:00'', NULL, NULL),
    (2400403, 0, ''L14T2'', NULL, ''20200107'', NULL, NULL, NULL),
    -- Ecartee : une AUDIENCE (AUDNC_AUDIENCE = 1), jumelle de 2400401.
    (2400404, 1, ''L14T1'', ''L14C1'', ''20990311'', ''09:00'', 1400501, NULL),
    -- Un cabinet aux affaires appelees (APPEL_AFFAIRE 2400451) : date, type, code et juge actif en lecture seule.
    (2400405, 0, ''L14T1'', ''L14C2'', ''20200203'', ''09:30'', 1400502, NULL); SET IDENTITY_INSERT pcol.Audience OFF;
SET IDENTITY_INSERT pcol.AppelAffaire ON; INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement) VALUES (2400451, NULL, 1, 2400405, ''''); SET IDENTITY_INSERT pcol.AppelAffaire OFF;
';
