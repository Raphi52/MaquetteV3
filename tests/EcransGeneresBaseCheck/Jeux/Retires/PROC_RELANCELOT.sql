-- « Relancer un lot » (LecteurGroupesImpression, EcrivainGroupesImpression) : des groupes d'impression des lots de
-- PROC_GESTLOT.sql (joue avant celui-ci), une phase par etat de RIG v2 (DemandeEditionPourServices.cs : I, P, PT, PZ, IZ, E).
-- Types de RIG_DEV (lu le 26/11/2026) ; les tables sont creees ici aussi si ce jeu est seul.

-- G02 (emis, AUCUNE edition) n'est pas affiche (OPE_LISTVIEWGRP.cs:154-155) ; jumeau : G01, emis avec une edition. G03 (initial,
-- aucune edition) l'est : la regle ne vise que l'emis. G07 est dans la file Amitel AMI_BANC9 : ecarte (OPE_RECHERCHELOT.cs:38-39) ;
-- jumeau : G01. G09 est d'un lot absent de la table LOT : RIG v2 ne l'atteint par aucun lot ; jumeau : G01.
INSERT INTO jeu.GroupeImpressionV2 (GPIMP_NUM_GROUPE, GPIMP_NOM_LOT, GPIMP_DATE_DEBUT, GPIMP_DATE_FIN, GPIMP_NOM_IMPRIMANTE, GPIMP_PHASE_TRAITEMENT) VALUES
    ('BANC9-G01', 'BANC9_COURRIERS', DATEADD(hour, 10, DATEADD(day, -3, @aujourdhui)), DATEADD(hour, 18, DATEADD(day, -3, @aujourdhui)), 'Imprimante 1er étage', 'E'),
    ('BANC9-G02', 'BANC9_COURRIERS', DATEADD(hour, 9, DATEADD(day, -3, @aujourdhui)), DATEADD(hour, 17, DATEADD(day, -3, @aujourdhui)), 'Imprimante 1er étage', 'E'),
    ('BANC9-G03', 'BANC9_COURRIERS', DATEADD(hour, 10, DATEADD(day, -1, @aujourdhui)), NULL, 'Imprimante 1er étage', 'I'),
    ('BANC9-G04', 'BANC9_RELANCES', DATEADD(hour, 10, DATEADD(day, -2, @aujourdhui)), NULL, 'Imprimante 2e étage', 'PZ'),
    ('BANC9-G05', 'BANC9_RELANCES', DATEADD(hour, 10, DATEADD(day, -4, @aujourdhui)), NULL, 'Imprimante 2e étage', 'P'),
    ('BANC9-G06', 'BANC9_DIRECT', DATEADD(hour, 10, DATEADD(day, -5, @aujourdhui)), NULL, 'Imprimante accueil', 'PT'),
    ('BANC9-G07', 'AMI_BANC9', DATEADD(hour, 10, DATEADD(day, -1, @aujourdhui)), NULL, 'Imprimante Amitel', 'E'),
    ('BANC9-G08', 'BANC9_DIRECT', DATEADD(hour, 10, DATEADD(day, -6, @aujourdhui)), NULL, 'Imprimante accueil', 'IZ'),
    ('BANC9-G09', 'BANC9_SANS_LOT', DATEADD(hour, 10, DATEADD(day, -1, @aujourdhui)), NULL, 'Imprimante 1er étage', 'E');

-- Les editions des groupes (DMNED_NUM_GROUPE) : une pour G01, deux pour G04 (« Tout réimprimer » les remet a imprimer), une pour
-- G07 et une pour G09, qui restent ecartes. Elles entrent aussi dans « File des éditions » (PROC_POOLEDITION.attendu).
-- (sp_executesql : DMNED_NUM_GROUPE peut etre ajoutee par ce meme jeu, ci-dessus.) Les quatre cases NOT NULL sans defaut que
-- PROC_REGJUD.sql pose comme dans la base V3 (DMNED_HAS_NUMLRAR...) recoivent 0, la valeur par defaut de RIG_DEV.
IF COL_LENGTH('jeu.DemandeEditionV2', 'DMNED_MASQUER_COFFRE_FORT') IS NOT NULL
EXEC sp_executesql N'
INSERT INTO jeu.DemandeEditionV2 (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_NUM_GROUPE, DMNED_HAS_NUMLRAR,
                                DMNED_IS_NON_SUPPRESSIBLE, DMNED_HAS_NUMLR, DMNED_MASQUER_COFFRE_FORT) VALUES
    (1900401, ''E'', ''Courrier du banc 9'', ''BANC9-G01'', 0, 0, 0, 0),
    (1900402, ''PZ'', ''Relance du banc 9'', ''BANC9-G04'', 0, 0, 0, 0),
    (1900403, ''E'', ''Relance du banc 9'', ''BANC9-G04'', 0, 0, 0, 0),
    (1900404, ''E'', ''Courrier Amitel du banc 9'', ''BANC9-G07'', 0, 0, 0, 0),
    (1900405, ''E'', ''Courrier sans lot du banc 9'', ''BANC9-G09'', 0, 0, 0, 0);';
ELSE
EXEC sp_executesql N'
INSERT INTO jeu.DemandeEditionV2 (DMNED_ID_DMNED, DMNED_PHASE_TRAITEMENT, DMNED_LIBELLE_DOCUMENT, DMNED_NUM_GROUPE) VALUES
    (1900401, ''E'', ''Courrier du banc 9'', ''BANC9-G01''),
    (1900402, ''PZ'', ''Relance du banc 9'', ''BANC9-G04''),
    (1900403, ''E'', ''Relance du banc 9'', ''BANC9-G04''),
    (1900404, ''E'', ''Courrier Amitel du banc 9'', ''BANC9-G07''),
    (1900405, ''E'', ''Courrier sans lot du banc 9'', ''BANC9-G09'');';
