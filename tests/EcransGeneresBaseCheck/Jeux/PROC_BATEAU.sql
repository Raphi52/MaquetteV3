-- Jeu de LecteurBateaux, EcrivainBateaux (« Bateaux et navires », PROC_BATEAU) et de l'etape « Bateau » de PROC_CINS, lot 7 du plan-502d009e (30/12/2026). Identifiants 23070xx a 23072xx.
-- DONNEES FABRIQUEES : la base de dev n'a aucune inscription sur bateau ni aucun navire. Seuls les types et leurs reglages sont ceux de RIG_DEV (lus le 30/12/2026).
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('PM'), ('MR')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
INSERT INTO ref.FormeJuridique (Code) SELECT 'SARL' WHERE NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = 'SARL');
-- Les cinq types sur bateau : hypotheque et saisie de navire (Q, SM), hypotheque, saisie et jugement de propriete d'un bateau fluvial (H, SF, JF).
INSERT INTO rcs.TypeSurete (Code, Libelle, SerieNumero, ValiditeAnnees, EstRenouvelable, EstMontantObligatoire)
SELECT v.a, v.b, v.c, v.d, 1, 0 FROM (VALUES ('H', 'Hypothèque fluviale', 'EHF', 10), ('Q', 'Hypothèque maritime', 'EHM', 10), ('SF', 'Saisie de bateau fluvial', 'ESF', 5), ('SM', 'Saisie de navire', 'ESM', 5),
    ('JF', 'Jugement translatif de propriété de bateau fluvial', 'EJF', 5)) AS v (a, b, c, d) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeSurete AS t WHERE t.Code = v.a);
INSERT INTO rcs.ReglageSurete (TypeSurete, Nom, Valeur, DateActivation) VALUES
    ('Q', 'TypeNumeroMetier', 'EHM', '18000101'), ('H', 'TypeNumeroMetier', 'EHF', '18000101'), ('Q', 'EtatBateau', '1', '18000101'), ('SM', 'EtatBateau', '1', '18000101'),
    ('H', 'EtatBateauHF', '1', '18000101'), ('SF', 'EtatBateauHF', '1', '18000101'), ('JF', 'EtatBateauHF', '1', '18000101'), (NULL, 'EtatBateau', '0', '18000101'), (NULL, 'EtatBateauHF', '0', '18000101'),
    ('Q', 'EtatBienCon', '0', '18000101'), ('SM', 'EtatBienCon', '0', '18000101'), ('SF', 'EtatBienCon', '0', '18000101'), ('JF', 'EtatBienCon', '0', '18000101'),
    ('Q', 'NbAnneeDeValidite', '10', '18000101'), ('H', 'NbAnneeDeValidite', '10', '18000101');
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) SELECT v.t, 2025, 'ALC', 4, v.l, 6, 1 FROM (VALUES ('EHF', 'H'), ('EHM', 'Q')) AS v (t, l)
    WHERE NOT EXISTS (SELECT 1 FROM num.Compteur AS c WHERE c.Type = v.t AND c.Annee = 2025);

SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NomVoie, CodePostal, Localite, Pays) VALUES (2307101, '6 avenue du Banc', '38000', 'GRENOBLE', 'FRA'), (2307102, '2 quai des Essais', '33000', 'BORDEAUX', 'FRA');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature, EstEntreprise) VALUES (2307001, 'Morale', 0), (2307002, 'Physique', 0);
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (Id, IdPersonne, EstCourante, SirenDeclare, Civilite, Denomination, Patronyme, Prenoms, FormeJuridique, IdAdresse) VALUES
    (2307001, 2307001, 1, '513133010', 'PM', 'LOCATAIRE DU BANC', NULL, NULL, 'SARL', 2307101),   -- le SIREN du debiteur de PROC_CINS
    (2307002, 2307002, 1, NULL, 'MR', NULL, 'MARIN DU BANC', 'Yves', NULL, 2307102);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Navire ON;
INSERT INTO rcs.Navire (Id, Abrege, Nom, NumeroEnregistrement, Port, DomaineCommerce, Longueur, EstDerniere, EstNavire, DateImmatriculation, LieuImmatriculation, Proprietaire) VALUES
    (2307001, 'BX7001', 'ANCIEN MISTRAL', 'BX7001', 'BX', NULL, NULL, 0, 1, NULL, NULL, NULL),          -- sa fiche d'avant, qui garde l'inscription de 2024
    (2307002, 'BX7001', 'MISTRAL DU BANC', 'BX7001', 'LR', 'PECHE', 12.5, 1, 1, NULL, NULL, NULL),
    (2307003, 'BX000701F', 'PENICHE DU BANC', NULL, NULL, NULL, NULL, 1, 0, '20150401', 'BORDEAUX', 'LOCATAIRE DU BANC'),
    (2307004, 'AC7004', 'PINASSE DU BANC', 'AC7004', 'AC', NULL, NULL, 1, NULL, NULL, NULL, NULL);       -- une vieille fiche sans nature : son numero d'enregistrement en fait un navire
SET IDENTITY_INSERT rcs.Navire OFF;
INSERT INTO rcs.CoproprieteNavire (IdNavire, IdIdentite, IdAdresse, Part, EstGerant, DateDebut) VALUES
    (2307001, 2307001, 2307101, 100, 1, NULL), (2307002, 2307001, 2307101, 60, 1, '20240601'), (2307002, 2307002, 2307102, 40, 0, '20240601');
SET IDENTITY_INSERT rcs.Surete ON;
INSERT INTO rcs.Surete (Id, IdNavire, NumeroInscription, TypeSurete, EstParTransfert, DateInscription, DatePeremption, EstRenouvelable, DateDiffusion, NumeroRegistre) VALUES
    (2307201, 2307001, '2024Q700001', 'Q', 0, '20240312', '21000312', 1, '20240312', '24e0700001');
SET IDENTITY_INSERT rcs.Surete OFF;
UPDATE rcs.Surete SET EstLiquide = 1, Monnaie = 'EUR', MontantTotal = 80000 WHERE Id = 2307201;
INSERT INTO rcs.PartieSurete (IdSurete, Qualite, Ordre, IdIdentite, IdCoproprieteNavire) SELECT 2307201, 'Debiteur', 1, 2307001, Id FROM rcs.CoproprieteNavire WHERE IdNavire = 2307001;
INSERT INTO rcs.PartieSurete (IdSurete, Qualite, Ordre, IdIdentite) VALUES (2307201, 'Creancier', 1, 2307002);
