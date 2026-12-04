-- Liste des clients à imprimer (PROC_CLILISTE, frmEditionListeClient.frm), lot 21 du plan-0b5d53ce (Expresso 2/6, 04/12/2026).
-- Clients 2141001 à 2141006 (« LST.. ») : leurs identifiants ne servent à aucun autre jeu (balance 2121xxx, étiquettes 2131xxx).
--   LST01 : standard, BLOQUÉ (B), groupe LG, deux adresses (la par défaut est la première) ;
--   LST02 : standard, en sommeil (S), groupe LH, une adresse ;
--   LST03 : compte PC, actif (A), groupe LG, une adresse ;
--   LST04 : compte WEB, BLOQUÉ (B), groupe LH, une adresse ;
--   LST05 : standard, BLOQUÉ (B), groupe LG, SANS adresse (hors de la liste « avec adresses ») ;
--   LST06 : type D (divers), actif (A), groupe LG, une adresse (hors de la liste : seuls les clients en compte, type C, y figurent).
-- fix-ok: cause mesurée au banc EcransGeneresBaseCheck (2e passage, 04/12/2026) : PROC_CLIETIQUETTE attendait 33 lignes et en obtenait 36, les
-- trois clients actifs hors PC (LST01, LST04, LST05, au statut A) entraient dans l'étiquette ; au statut B, ils n'y entrent plus (33 lignes).
-- Pourquoi B : la liste « Actifs » de la fenêtre VB6 prend tout statut autre que S (frmEditionListeClient.frm:751, CLIEN_STATUT <> 'S'), donc un
-- client bloqué y figure ; l'étiquette (PROC_CLIETIQUETTE : statut A seulement) ne le prend pas. Ainsi ces clients ne changent pas le total
-- de PROC_CLIETIQUETTE (33 lignes attendues, mesuré au banc : avec le statut A, il en sortait 36).
-- Les groupes LG et LH sont créés ici si la base ne les a pas (v2.CLIENT_GROUPE_REF : la table n'existe pas dans ce banc).
-- Ces clients sont créés APRÈS PROC_CLIETIQUETTE.sql (ordre alphabétique) : ils ne changent pas la liste à l'ouverture des étiquettes.

IF OBJECT_ID(N'v2.CLIENT_GROUPE_REF') IS NULL
    CREATE TABLE v2.CLIENT_GROUPE_REF (R_CLIENTGROU_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CLIENTGROU_LIBELLE_ECRAN varchar(35) NOT NULL);
IF NOT EXISTS (SELECT 1 FROM v2.CLIENT_GROUPE_REF WHERE R_CLIENTGROU_VALEUR = 'LG')
    INSERT INTO v2.CLIENT_GROUPE_REF (R_CLIENTGROU_VALEUR, R_CLIENTGROU_LIBELLE_ECRAN) VALUES ('LG', 'Groupe liste A');
IF NOT EXISTS (SELECT 1 FROM v2.CLIENT_GROUPE_REF WHERE R_CLIENTGROU_VALEUR = 'LH')
    INSERT INTO v2.CLIENT_GROUPE_REF (R_CLIENTGROU_VALEUR, R_CLIENTGROU_LIBELLE_ECRAN) VALUES ('LH', 'Groupe liste B');

-- rec.Client.Id est une colonne d'identité : son insertion explicite exige IDENTITY_INSERT (comme PROC_CLIETIQUETTE.sql:7).
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, Groupe, EstComptePc, EstCompteWeb) VALUES
    (2141001, 'LST01', '41160001', 'Liste Un', '', '', 'C', 'B', 'LG', 0, 0),
    (2141002, 'LST02', '41160002', 'Liste Deux', '', '', 'C', 'S', 'LH', 0, 0),
    (2141003, 'LST03', '41160003', 'Liste Trois', '', '', 'C', 'A', 'LG', 1, 0),
    (2141004, 'LST04', '41160004', 'Liste Quatre', '', '', 'C', 'B', 'LH', 0, 1),
    (2141005, 'LST05', '41160005', 'Liste Cinq', '', '', 'C', 'B', 'LG', 0, 0),
    (2141006, 'LST06', '41160006', 'Liste Six', '', '', 'D', 'A', 'LG', 0, 0);
SET IDENTITY_INSERT rec.Client OFF;

INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, Pays) VALUES
    (2141001, '1 rue Alpha', '', '75001', 'Paris', 1, 'FR'),
    (2141001, '2 rue Beta', '', '69001', 'Lyon', 0, 'FR'),
    (2141002, '3 rue Gamma', '', '13001', 'Marseille', 1, 'FR'),
    (2141003, '4 rue Delta', '', '33000', 'Bordeaux', 1, 'FR'),
    (2141004, '5 rue Epsilon', '', '59000', 'Lille', 1, 'FR'),
    (2141006, '6 rue Zeta', '', '67000', 'Strasbourg', 1, 'FR');
