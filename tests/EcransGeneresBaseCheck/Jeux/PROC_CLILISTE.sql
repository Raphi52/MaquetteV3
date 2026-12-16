-- « Liste des clients » (PROC_CLILISTE, lot 40 du plan-0b5d53ce, 09/12/2026) : les clients de la liste imprimée de frmEditionListeClient.frm.
-- Ces clients servent aussi aux étiquettes (PROC_CLIETIQUETTE.attendu : clients en compte ACTIFS hors PC) ; ils entrent dans la liste des clients
-- en compte (PROC_GCLIENT.attendu, abrégés L40...). Deux groupes propres au lot, L40A et L40B : une recherche par ces groupes ne voit que ces clients.
-- Chaque règle de m_PreparerCritere (:737-821) et de m_RemplirCrystal (:825-994) a son client :
--   2540001 L40STD1  en compte, actif, standard, L40A, DEUX adresses (une par défaut, une toque) : deux lignes avec adresses
--   2540002 L40STD2  en compte, actif, standard, L40A, une adresse
--   2540003 L40SOM   en compte, EN SOMMEIL (S), standard, L40A, une adresse : hors « Actif », dans « En sommeil »
--   2540004 L40PC    en compte, actif, compte PC, L40B, une adresse : hors « Standard », dans « PC »
--   2540005 L40WEB   en compte, actif, compte WEB, L40B, sans adresse : hors « Standard », dans « WEB » (sans adresse seulement)
--   2540006 L40NOAD  en compte, actif, standard, L40A, SANS adresse : dans la liste sans adresse, hors de la liste avec adresses (jointure interne)
--   2540007 L40DIV   client DIVERS (D), L40A : jamais (CLIEN_TYPE = 'C')
--   2540008 L40BLQ   en compte, BLOQUÉ (B), standard, L40B, une adresse, compte 41140000 (le premier au tri par compte) : « Actif » = statut <> 'S'
--   2540009 L40NOGR  en compte, actif, standard, groupe ZZ40 ABSENT du référentiel : jamais (CLIENT_GROUPE_REF INNER JOIN CLIENT, :723)
-- Adresses : identifiants fixes 2540101 à 2540106 (la ligne avec adresses a pour identifiant « client-adresse »).
-- v2.CLIENT_GROUPE_REF est créée ici si aucun jeu ne l'a fait (ce jeu passe avant PROC_GCLIENT.sql, même définition : PROC_GCLIENT.sql:17-18).

IF OBJECT_ID(N'v2.CLIENT_GROUPE_REF') IS NULL
    CREATE TABLE v2.CLIENT_GROUPE_REF (R_CLIENTGROU_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CLIENTGROU_LIBELLE_ECRAN varchar(60) NOT NULL);
IF NOT EXISTS (SELECT 1 FROM v2.CLIENT_GROUPE_REF WHERE R_CLIENTGROU_VALEUR = 'L40A')
    INSERT INTO v2.CLIENT_GROUPE_REF (R_CLIENTGROU_VALEUR, R_CLIENTGROU_LIBELLE_ECRAN) VALUES ('L40A', 'GROUPE LISTE A');
IF NOT EXISTS (SELECT 1 FROM v2.CLIENT_GROUPE_REF WHERE R_CLIENTGROU_VALEUR = 'L40B')
    INSERT INTO v2.CLIENT_GROUPE_REF (R_CLIENTGROU_VALEUR, R_CLIENTGROU_LIBELLE_ECRAN) VALUES ('L40B', 'GROUPE LISTE B');

SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, Groupe, ReleveFacture, EstComptePc, EstCompteWeb, Telephone, Email) VALUES
    (2540001, 'L40STD1', '41140001', 'LISTE ALPHA', 'Jean', 'M.', 'C', 'A', 'L40A', 0, 0, 0, '0100000001', 'alpha@exemple.test'),
    (2540002, 'L40STD2', '41140002', 'LISTE BETA', NULL, NULL, 'C', 'A', 'L40A', 0, 0, 0, NULL, NULL),
    (2540003, 'L40SOM', '41140003', 'LISTE SOMMEIL', NULL, NULL, 'C', 'S', 'L40A', 0, 0, 0, NULL, NULL),
    (2540004, 'L40PC', '41140004', 'LISTE PC', NULL, NULL, 'C', 'A', 'L40B', 0, 1, 0, NULL, NULL),
    (2540005, 'L40WEB', '41140005', 'LISTE WEB', NULL, NULL, 'C', 'A', 'L40B', 0, 0, 1, NULL, NULL),
    (2540006, 'L40NOAD', '41140006', 'LISTE SANS ADRESSE', 'Anne', 'Mme', 'C', 'A', 'L40A', 0, 0, 0, NULL, NULL),
    (2540007, 'L40DIV', '41140007', 'LISTE DIVERS', NULL, NULL, 'D', 'A', 'L40A', 0, 0, 0, NULL, NULL),
    (2540008, 'L40BLQ', '41140000', 'LISTE BLOQUE', NULL, NULL, 'C', 'B', 'L40B', 0, 0, 0, NULL, NULL),
    (2540009, 'L40NOGR', '41140009', 'LISTE SANS GROUPE', NULL, NULL, 'C', 'A', 'ZZ40', 0, 0, 0, NULL, NULL);
SET IDENTITY_INSERT rec.Client OFF;

SET IDENTITY_INSERT rec.ClientAdresse ON;
INSERT INTO rec.ClientAdresse (Id, IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, TypeAdresse, Pays) VALUES
    (2540101, 2540001, '1 RUE DES LILAS', 'BATIMENT A', '75001', 'PARIS', 1, NULL, 'FRANCE'),
    (2540102, 2540001, 'TOQUE C 40', NULL, '75004', 'PARIS', 0, 'T', NULL),
    (2540103, 2540002, '2 AVENUE FOCH', NULL, '69001', 'LYON', 1, NULL, NULL),
    (2540104, 2540003, '3 QUAI EST', NULL, '33000', 'BORDEAUX', 1, NULL, NULL),
    (2540105, 2540004, '4 PLACE NORD', NULL, '59000', 'LILLE', 1, NULL, NULL),
    (2540106, 2540008, '8 COURS SUD', NULL, NULL, 'MARSEILLE', 1, NULL, NULL);
SET IDENTITY_INSERT rec.ClientAdresse OFF;
