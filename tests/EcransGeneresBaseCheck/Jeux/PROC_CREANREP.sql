-- Jeu de LecteurCreanciersRepertories et EcrivainCreanciersRepertories (« Créanciers répertoriés », PROC_CREANREP), lot 6 du plan-502d009e. Identifiants 22030xx
-- (repertoire, personnes, identites), 22031xx (adresses), 22032xx (inscriptions). Les listes de codes : celles du registre, completees ici de ce que le jeu porte.
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('PM'), ('MR'), ('MME')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
INSERT INTO ref.FormeJuridique (Code) SELECT 'RL' WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = 'RL');
INSERT INTO ref.Greffe (Code) SELECT '7501' WHERE NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = '7501');
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES
    (2203101, '1', 'R', 'du Banc', '75001', 'PARIS', 'FRA'), (2203102, '3', 'R', 'Haute', '21000', 'DIJON', 'FRA'), (2203105, '8', 'AV', 'de la Gare', '69002', 'LYON', 'FRA');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature, Siren, EstEntreprise) VALUES
    (2203001, 'Morale', '912003019', 0), (2203002, 'Physique', NULL, 0), (2203003, 'Morale', NULL, 0), (2203004, 'Morale', NULL, 0),
    (2203005, 'Morale', '912003027', 1);   -- une entreprise du greffe, hors du repertoire : ce que « Vérifier » connait de son SIREN
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (Id, IdPersonne, EstCourante, SirenDeclare, Civilite, Denomination, Prenoms, FormeJuridique, IdAdresse) VALUES
    (2203001, 2203001, 1, '912003019', 'PM', 'BANQUE BANC ALPHA', NULL, 'RL', 2203101),
    (2203006, 2203001, 0, '912003019', 'PM', 'ANCIENNE BANQUE ALPHA', NULL, 'RL', 2203101),   -- son nom d'avant, celui de son inscription de 2020
    (2203002, 2203002, 1, NULL, 'MR', 'MARTIN BANC', 'Paul', NULL, 2203102),
    (2203003, 2203003, 1, NULL, 'PM', 'CREDIT BANC BETA', NULL, NULL, NULL),                    -- repris sans adresse
    (2203004, 2203004, 1, NULL, 'PM', 'CREDIT BANC GAMMA', NULL, NULL, NULL),                   -- le meme abrege, repris de l'ancien logiciel
    (2203005, 2203005, 1, '912003027', 'PM', 'CONNUE DU GREFFE', NULL, 'RL', 2203105);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Repertoire ON;
INSERT INTO rcs.Repertoire (Id, Usage, Abrege, IdIdentite, CodeGreffe, EstActif) VALUES
    (2203001, 'Creancier', 'L6BQA', 2203001, '7501', 1), (2203002, 'Creancier', 'L6MART', 2203002, NULL, 0),
    (2203003, 'Creancier', 'L6DBL', 2203003, NULL, 1), (2203004, 'Creancier', 'L6DBL', 2203004, NULL, 1),
    (2203005, 'Intervenant', 'L6AUTRE', 2203005, NULL, 1);   -- un autre usage du repertoire : jamais un creancier
SET IDENTITY_INSERT rcs.Repertoire OFF;
SET IDENTITY_INSERT rcs.Surete ON;
INSERT INTO rcs.Surete (Id, NumeroInscription, TypeSurete, DateInscription, DateDiffusion) VALUES
    (2203201, '2010ZL60001', 'L', '20100115', '20100115'), (2203202, '2010ZL60002', 'L', '20100220', '20100220');
SET IDENTITY_INSERT rcs.Surete OFF;
INSERT INTO rcs.PartieSurete (IdSurete, Qualite, Ordre, IdIdentite) VALUES
    (2203201, 'Creancier', 1, 2203006), (2203201, 'Debiteur', 1, 2203005), (2203202, 'Creancier', 1, 2203002), (2203202, 'Debiteur', 1, 2203005);
