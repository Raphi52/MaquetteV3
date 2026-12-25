-- Jeu de LecteurCorrectionCasier et EcrivainCorrectionCasier (« Correction du casier judiciaire », PROC_CJRECT), lot 14 du
-- plan-0b5d53ce (04/12/2026). Casiers 14001xx, numeros 2026CJ014xx. Ce qui est retenu ou ecarte, et pourquoi : PROC_CJRECT.attendu.
-- Aucune ligne n'entre dans un autre ecran branche : CASIER_JUDICIAIRE, ETAT_CJN et CODE_REJET ne sont lus par aucun autre lecteur
-- (les demandes FNIG lisent CASIER_JUDICIAIRE_FNIG) ; les communes et les pays ajoutes ne sont lus que par recherche de code.
-- La demande CJRECT d'une correction (DMND_ID_AUTRE) : v2.DEMANDE est creee par PROC_DCA_INJ.sql, joue apres ce jeu ; sa colonne
-- DMND_ID_AUTRE est ajoutee par PROC_RNSURVDEMAT.sql (joue apres eux).
-- Une demande de casier se pose avec son nom par jeu.DemandeCasier (tests/Communs/LiensDuJeu.cs).
-- Les pays, a l'identique des jeux qui les creent plus loin (PROC_DBE_INJ.sql, PROC_DBE_RELANCE.sql).
-- Les communes : la table de PROC_BE.sql (joue avant), completee des colonnes que lisent 0GCOMINSEE et 0CJNPOSTE.

EXEC sp_executesql N'
-- Les codes rejet utilises, aux libelles de RIG_DEV (CODE_REJET lu le 04/12/2026) ; les etats du casier sont une liste fermee (ListeDeCodes.Fermees).
INSERT INTO rcs.MotifRejetCasier (Code, Libelle)
SELECT v.v, v.l FROM (VALUES (''12'', ''nom patronymique alphabétique''), (''22'', ''ville étrangère alphabétique''),
    (''34'', ''code insee naissance inconnu''), (''40'', ''format date de naissance'')) AS v (v, l)
WHERE NOT EXISTS (SELECT 1 FROM rcs.MotifRejetCasier AS c WHERE c.Code = v.v);
INSERT INTO ref.Pays (Code, EstCee)
SELECT v.p, v.c FROM (VALUES (''FRA'', 1), (''AFG'', 0)) AS v (p, c) WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = v.p);
-- Les communes : TULLE (19), LYON 3e (69, arrondissement 03), FORT DE FRANCE (972, traitee par courrier par le casier national :
-- ACourrierCjn = 1), SAINT FLOUR (15) pour la recherche « ST » -> « SAINT ». Codes INSEE de RIG_DEV.
INSERT INTO ref.Departement (Code) SELECT v.d FROM (VALUES (''19''), (''69''), (''972''), (''15'')) AS v (d)
WHERE NOT EXISTS (SELECT 1 FROM ref.Departement WHERE Code = v.d);
INSERT INTO ref.Commune (IdV2, Nom, CodePostal, Departement, CodeInsee,
                        Arrondissement, ACourrierCjn) VALUES
    (1400001, ''TULLE'', ''19000'', ''19'', ''19272'', NULL, 0), (1400002, ''LYON'', ''69003'', ''69'', ''69383'', ''03'', 0),
    (1400003, ''FORT DE FRANCE'', ''97200'', ''972'', ''97209'', NULL, 1), (1400004, ''SAINT FLOUR'', ''15100'', ''15'', ''15187'', NULL, 0);
INSERT INTO jeu.DemandeCasier (Id, Ordre, Sexe, Patronyme, Prenoms, NomUsage,
    DateNaissance, LieuNaissance, DepartementNaissance, ArrondissementNaissance, PaysNaissance, NomPere, PrenomsPere,
    NomMere, PrenomsMere, RejeteeLe, CodesRejet, Etat, Numero,
    CommuneNaissance, Registre) VALUES
    -- rejete (nom patronymique alphabetique : un chiffre dans le nom), au RCS, ne a TULLE : a corriger (blocs 4 et 5 du .gestes)
    (1400101, 1, ''M'', ''DUPONT1'', ''Jean'', NULL, ''19800501'', ''TULLE'', ''19'', NULL, ''FRA'', ''DUPONT'', ''Paul'', ''MARTIN'', ''Anne'',
     DATEADD(DAY, -2, @aujourdhui), ''1200000000'', ''2'', ''2026CJ01401'', ''00000'', ''IRC''),
    -- rejete (code insee inconnu : « TULE »), agent commercial : le lieu reste en rouge (bloc 6)
    (1400102, 1, ''F'', ''LEROY'', ''Marie Claire'', ''DURAND'', ''19750312'', ''TULE'', ''19'', NULL, ''FRA'', NULL, NULL, NULL, NULL,
     DATEADD(DAY, -3, @aujourdhui), ''3400000000'', ''2'', ''2026CJ01402'', ''00000'', ''IRAC''),
    -- rejete (22 ville etrangere alphabetique, 99 inconnu de CODE_REJET), sans registre : « Registre a saisir » (bloc 7)
    (1400103, 1, ''M'', ''KARIMI'', ''Ahmad'', NULL, ''19900101'', ''KABUL 3'', NULL, NULL, ''AFG'', NULL, NULL, NULL, NULL,
     DATEADD(DAY, -4, @aujourdhui), ''2299000000'', ''2'', ''2026CJ01403'', ''00000'', NULL),
    -- pas de casier (etat 8), jamais corrige : ecarte de la file -- jumeau retenu 1400101 ; la recherche le trouve (.recherches)
    (1400105, 1, ''F'', ''BLANC'', ''Lucie'', NULL, ''19850707'', ''TULLE'', ''19'', NULL, ''FRA'', NULL, NULL, NULL, NULL,
     NULL, NULL, ''8'', ''2026CJ01405'', ''19272'', ''IRC''),
    -- rejete sans motif (que des « 00 »), ne a FORT DE FRANCE (972) : corrige « a envoyer CJN », il passe « a envoyer par la poste » (bloc 10)
    (1400106, 1, ''M'', ''LUCIEN'', ''Marc'', NULL, ''19700220'', ''FORT DE FRANCE'', ''972'', NULL, ''FRA'', NULL, NULL, NULL, NULL,
     DATEADD(DAY, -5, @aujourdhui), ''0000000000'', ''2'', ''2026CJ01406'', ''00000'', ''IRC''),
    -- rejete (format date de naissance), ne a LYON : un arrondissement hors 1-20 reste en rouge (bloc 8)
    (1400107, 1, ''F'', ''GIRARD'', ''Julie'', NULL, ''19920909'', ''LYON'', ''69'', ''03'', ''FRA'', NULL, NULL, NULL, NULL,
     DATEADD(DAY, -6, @aujourdhui), ''4000000000'', ''2'', ''2026CJ01407'', ''00000'', ''IRAC'');',
    N'@aujourdhui datetime', @aujourdhui;
