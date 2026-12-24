-- Jeu de LecteurDemandesFnig (« Demandes FNIG », PROC_FNIG), lot 3 du plan « ecrans retrouves branches sur la base ».
-- Identifiants 3003xx (lot 3 : a partir de 300000). Ce qui est retenu ou ecarte, et pourquoi : PROC_FNIG.attendu.
-- Une demande se pose avec son nom par jeu.InterdictionGerer (tests/Communs/LiensDuJeu.cs) ; le casier du greffe qu'elle cite et l'agent qui l'a faite existent.
INSERT INTO jeu.InterdictionGerer (Id, DateJugement, DateFin, Patronyme, Prenoms,
    EnvoyeeLe, Etat, ErreurEnvoi, TypeDemande, DateNaissance) VALUES
    -- ajout envoye, deux entreprises renseignees : Validee, entreprises franchies
    (300301, DATEADD(DAY, -30, @aujourdhui), DATEADD(YEAR, 5, @aujourdhui), 'FNIGBANC', 'Alice', DATEADD(DAY, -3, @aujourdhui), 'Envoye', NULL, 'Ajout', '19700501'),
    -- ajout envoye, sans entreprise : Validee sans la marche des entreprises
    (300302, DATEADD(DAY, -28, @aujourdhui), NULL, 'FNIGBANC', 'Bruno', DATEADD(DAY, -2, @aujourdhui), 'Envoye', NULL, 'Ajout', NULL),
    -- ajout en erreur, avec son message : Rejetee
    (300303, DATEADD(DAY, -25, @aujourdhui), NULL, 'FNIGBANC', 'Chloé', NULL, 'Erreur', 'Date de naissance absente', 'Ajout', '19800101'),
    -- modification a envoyer, une entreprise laissee VIDE (ni denomination ni SIREN) : EnCours, entreprises NON franchies
    -- -- jumeau retenu 300301 (entreprises renseignees)
    (300304, DATEADD(DAY, -20, @aujourdhui), NULL, 'FNIGBANC', 'David', NULL, 'AEnvoyer', NULL, 'Modification', NULL),
    -- desactivation a envoyer, une entreprise par son SIREN seul : EnAttente, entreprises franchies
    (300305, DATEADD(DAY, -400, @aujourdhui), NULL, 'FNIGBANC', 'Emma', NULL, 'ADesactiver', NULL, 'Desactivation', NULL),
    -- ni etat ni type (jamais validee) : AFaire, groupe « Ajout »
    (300306, NULL, NULL, 'FNIGBANC', 'Fanny', NULL, NULL, NULL, NULL, NULL),
    -- modification envoyee, en erreur sans message : Rejetee, « envoi refusé »
    (300307, DATEADD(DAY, -15, @aujourdhui), NULL, 'FNIGBANC', 'Gilles', NULL, 'Erreur', '', 'Modification', DATEADD(DAY, -10, @aujourdhui)),
    -- lot 16 : ajout envoye dont l'interdiction debute APRES sa fin (controle 4 d'EcrivainDemandesFnig) : Validee, sa fin affichee
    (2600308, DATEADD(DAY, -12, @aujourdhui), DATEADD(DAY, -20, @aujourdhui), 'FNIGBANC', 'Hugo', DATEADD(DAY, -1, @aujourdhui), 'Envoye', NULL, 'Ajout', NULL),
    -- lot 16 du plan-0b5d53ce : une demande d'une autre juridiction (sans casier du greffe) dont l'interdiction dure trois ans (la duree
    -- que RIG v2 recalcule, annee de fin moins annee de debut, OPE_EDITION_JUGEMENT.cs:276-280) : Validee
    (2600309, DATEADD(DAY, -12, @aujourdhui), DATEADD(YEAR, 3, @aujourdhui), 'FNIGBANC', 'Inès', DATEADD(DAY, -1, @aujourdhui), 'Envoye', NULL, 'Ajout', NULL),
    -- lot 16 du plan-0b5d53ce : la meme, SANS date de fin, donc sans duree : Validee (la liste la lit envoyee)
    (2600307, DATEADD(DAY, -12, @aujourdhui), NULL, 'FNIGBANC', 'Jules', DATEADD(DAY, -1, @aujourdhui), 'Envoye', NULL, 'Ajout', NULL);

-- Lot 16 : ce que les gestes lisent et copient (PROC_FNIG.gestes), sans effet sur la liste (le lecteur ne le lit pas).
--   300301 : rattachee a un casier du greffe ; debut = jugement (borne acceptee de « debut avant le jugement »), debut avant la
--            fin (borne acceptee de « debut apres la fin »), naissance avant le jugement ; numero FNIG et auteur d'origine.
--   300302 : debut la VEILLE du jugement -> « Désactiver » refuse (jumeau accepte : 300301).
--   300303 : naissance avant le jugement -> « Renvoyer » accepte.
--   300307 : naissance APRES le jugement -> « Renvoyer » refuse (jumeau accepte : 300303).
--   2600308 : rattachee a un casier, debut apres la fin -> « Désactiver » refuse (jumeau accepte : 300301, debut avant la fin).
--   2600309 : SANS casier (autre juridiction : la V2 n'affiche pas la fin, OPE_EDITION_JUGEMENT.cs:99, mais calcule la duree), trois
--            ans d'interdiction -> « Désactiver » accepte (jumeau refuse : 2600307).
--   2600307 : SANS casier, sans date de fin : duree 0 -> « Désactiver » refuse, « Durée d'interdiction : Champ obligatoire »
--            (OPE_EDITION_JUGEMENT.cs:211-212 ; jumeau accepte : 2600309).
INSERT INTO jeu.DemandeCasier (Id, Ordre, Sexe, Patronyme, Prenoms) VALUES (300391, 1, 'F', 'FNIGBANC', 'Alice'), (300392, 1, 'M', 'FNIGBANC', 'Bruno'),
    (300393, 1, 'F', 'FNIGBANC', 'Chloé'), (300397, 1, 'M', 'FNIGBANC', 'Gilles'), (300398, 1, 'M', 'FNIGBANC', 'Hugo');
INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, Desactive) VALUES (2000909, 'banc.origine', 'ORIGINE', 'Agent', 'ORIG', 'M.', 0);
UPDATE rcs.InterdictionGerer SET IdDemandeCasier = 300391, CreeLe = DATEADD(DAY, -30, @aujourdhui),
    DateDebut = DATEADD(DAY, -30, @aujourdhui), NumeroFnig = 'FNIG0300301',
    Utilisateur = 'banc.origine : ORIGINE Agent', IdCompte = (SELECT Id FROM soc.Compte WHERE CompteWindows = 'banc.origine'), Sanction = 'Interdiction de gerer'
WHERE Id = 300301;
UPDATE rcs.InterdictionGerer SET IdDemandeCasier = 300392, DateDebut = DATEADD(DAY, -29, @aujourdhui)
WHERE Id = 300302;
UPDATE rcs.InterdictionGerer SET IdDemandeCasier = 300393 WHERE Id = 300303;
UPDATE rcs.InterdictionGerer SET IdDemandeCasier = 300397 WHERE Id = 300307;
UPDATE rcs.InterdictionGerer SET IdDemandeCasier = 300398, DateDebut = DATEADD(DAY, -10, @aujourdhui)
WHERE Id = 2600308;
UPDATE rcs.InterdictionGerer SET DateDebut = DATEADD(DAY, -10, @aujourdhui) WHERE Id IN (2600309, 2600307);
-- L'agent du banc porte un utilisateur RIG v2, l'auteur d'une desactivation (OPE_EDITION.cs:237-240), comme dans PROC_RELCLI.sql.
UPDATE soc.Compte SET IdV2 = 2000901 WHERE CompteWindows = 'banc.ecrans' AND IdV2 IS NULL;

INSERT INTO jeu.InterdictionEntreprise (Id, IdInterdictionGerer, Denomination, Siren) VALUES
    (300311, 300301, 'FNIG ALPHA SARL', '512300311'),
    (300312, 300301, 'FNIG BETA SAS', NULL),
    (300313, 300304, '', NULL),
    (300314, 300305, NULL, '512300314');
