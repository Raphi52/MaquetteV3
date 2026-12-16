-- Jeu de LecteurClientsExpresso et EcrivainClientsExpresso (« Clients en compte », PROC_GCLIENT, menu Expresso CLIGESTION), lot 21 du
-- plan-0b5d53ce (05/12/2026). Identifiants rec.Client 2208101 a 2208106 (aucun autre jeu n'en prend). La fiche est la fiche partagee
-- rec.Client (REC-012, EcransMain/EcritureClients.cs) ; le groupe vient de v2.CLIENT_GROUPE_REF, absente des migrations : ce jeu la cree
-- si elle manque, avec les codes de groupe des jeux (plus bas).
-- fix-ok: cause MESURÉE (ParcoursCompletCheck, PROC_FCLIENT) : la table, creee ici puis partagee avec le parcours (il joue cette base), ne portait
-- pas le code « CL » de la sonde FicheClient ; « Le groupe « CL » n'est pas dans la liste » (2479fa4 sans ce jeu : passe ; avec : refuse).
-- Jeu :
--   BCLI01  standard, actif, compte 41100101, a un SIREN, une provision de 1 500,00 et un releve de factures (le client modifie) ;
--   BCLI02  standard, BLOQUE (statut B) : sert a la recherche et a l'abrege deja porte ;
--   BCLI03  compte PC (groupe PC, EstComptePc = 1) : la liste le range dans « Compte PC » ;
--   BCLI04  SANS NOM (Nom vide, la colonne est NOT NULL) : la ligne de liste prend l'abrege, son etat est « Sans nom » ;
--   BCLI05  transmis a Infogreffe (EtatEdi « 2 ») : son abrege ne se change plus ;
--   BCLIX   debiteur (type D) : il n'est PAS un client en compte, il n'est ni liste ni modifiable par cette fiche.
-- Les groupes : CLIENT_GROUPE_REF est partagee par TOUS les jeux (le parcours complet joue cette meme base) : elle porte donc chaque code
-- que les jeux posent sur un client (GR, PC, PR, ST, STD, et CL pour la sonde FicheClient du parcours). Le libelle est le code lui-meme :
-- RIG_DEV n'est pas lue (garde-fou, base non declaree hors production), donc aucun libelle reel n'est connu ici. « ZZ » n'y est pas : il reste refuse.
IF OBJECT_ID(N'v2.CLIENT_GROUPE_REF') IS NULL
    CREATE TABLE v2.CLIENT_GROUPE_REF (R_CLIENTGROU_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_CLIENTGROU_LIBELLE_ECRAN varchar(60) NOT NULL);
IF NOT EXISTS (SELECT 1 FROM v2.CLIENT_GROUPE_REF WHERE R_CLIENTGROU_VALEUR = 'STD')
    INSERT INTO v2.CLIENT_GROUPE_REF (R_CLIENTGROU_VALEUR, R_CLIENTGROU_LIBELLE_ECRAN) VALUES ('STD', 'STD');
IF NOT EXISTS (SELECT 1 FROM v2.CLIENT_GROUPE_REF WHERE R_CLIENTGROU_VALEUR = 'GR')
    INSERT INTO v2.CLIENT_GROUPE_REF (R_CLIENTGROU_VALEUR, R_CLIENTGROU_LIBELLE_ECRAN) VALUES ('GR', 'GR');
IF NOT EXISTS (SELECT 1 FROM v2.CLIENT_GROUPE_REF WHERE R_CLIENTGROU_VALEUR = 'PC')
    INSERT INTO v2.CLIENT_GROUPE_REF (R_CLIENTGROU_VALEUR, R_CLIENTGROU_LIBELLE_ECRAN) VALUES ('PC', 'PC');
IF NOT EXISTS (SELECT 1 FROM v2.CLIENT_GROUPE_REF WHERE R_CLIENTGROU_VALEUR = 'PR')
    INSERT INTO v2.CLIENT_GROUPE_REF (R_CLIENTGROU_VALEUR, R_CLIENTGROU_LIBELLE_ECRAN) VALUES ('PR', 'PR');
IF NOT EXISTS (SELECT 1 FROM v2.CLIENT_GROUPE_REF WHERE R_CLIENTGROU_VALEUR = 'ST')
    INSERT INTO v2.CLIENT_GROUPE_REF (R_CLIENTGROU_VALEUR, R_CLIENTGROU_LIBELLE_ECRAN) VALUES ('ST', 'ST');
IF NOT EXISTS (SELECT 1 FROM v2.CLIENT_GROUPE_REF WHERE R_CLIENTGROU_VALEUR = 'CL')
    INSERT INTO v2.CLIENT_GROUPE_REF (R_CLIENTGROU_VALEUR, R_CLIENTGROU_LIBELLE_ECRAN) VALUES ('CL', 'CL');

-- Le solde du premier mois, ecrit a la creation (EcritureClients, Client.Sauve :534-560) : meme DDL que PROC_RELCLI.sql.
IF OBJECT_ID(N'v2.CLIENT_SOLDE') IS NULL
    CREATE TABLE v2.CLIENT_SOLDE (CLISO_ID_CLISO int IDENTITY PRIMARY KEY, CLISO_DATE_SOLDE datetime NOT NULL, CLISO_MONTANT money NOT NULL,
        CLISO_ID_CLIEN int NOT NULL, CLISO_ID_UTLST int NOT NULL);

-- L'agent du banc doit avoir un identifiant RIG v2 (son premier solde le porte) : meme ligne que PROC_RELCLI.sql.
UPDATE soc.Compte SET IdV2 = 2000901 WHERE CompteWindows = 'banc.ecrans' AND IdV2 IS NULL;

SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, Statut, Groupe, ModePaiement, SeuilCompte, ReleveFacture,
                        EstComptePc, EstCompteWeb, Siren, Email, BlocNotes, EtatEdi, CodeGreffe, DateDerniereModification) VALUES
    (2208101, 'BCLI01', '41100101', 'ALPHA SERVICES', NULL, 'C', 'PM', 'A', 'STD', 'CH', 1500.00, 1, 0, 0, '123456789', 'alpha@exemple.test', NULL, NULL, NULL, '2026-11-01'),
    (2208102, 'BCLI02', '41100102', 'BETA INDUSTRIE', NULL, 'C', 'PM', 'B', 'STD', 'CH', NULL, 0, 0, 0, NULL, NULL, NULL, NULL, NULL, '2026-11-02'),
    (2208103, 'BCLI03', '41100103', 'GAMMA PC', NULL, 'C', 'PM', 'A', 'PC', 'VIR', NULL, 1, 1, 0, NULL, NULL, NULL, NULL, NULL, '2026-11-03'),
    (2208104, 'BCLI04', '41100104', '', NULL, 'C', 'PM', 'A', 'STD', 'CH', NULL, 0, 0, 0, NULL, NULL, NULL, NULL, NULL, '2026-11-04'),
    (2208105, 'BCLI05', '41100105', 'DELTA SARL', NULL, 'C', 'PM', 'A', 'STD', 'CH', NULL, 0, 0, 0, NULL, NULL, NULL, '2', NULL, '2026-11-05'),
    (2208106, 'BCLIX', '41100106', 'DEBITEUR BANC', NULL, 'D', 'PM', 'A', 'STD', 'CH', NULL, 0, 0, 0, NULL, NULL, NULL, NULL, NULL, '2026-11-06');
-- Un compte PC SANS LIEN (ni facture, ni encaissement, ni PC, ni prevention, ni repertoire) : la suppression d'une ligne le retire (frmListeClients.frm:591-697).
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Civilite, Statut, Groupe, ModePaiement, SeuilCompte, ReleveFacture,
                        EstComptePc, EstCompteWeb, Siren, Email, BlocNotes, EtatEdi, CodeGreffe, DateDerniereModification) VALUES
    (2208107, 'BCLIPC9', '41100109', 'PC SANS LIEN', NULL, 'C', 'PM', 'A', 'PC', 'VIR', NULL, 0, 1, 0, NULL, NULL, NULL, NULL, NULL, '2026-11-07');
SET IDENTITY_INSERT rec.Client OFF;
-- Un contact de BCLI01 (lot 21, 07/12/2026) : la liste « Personnes de contact » le lit, le corrige et le retire (Jeux/Apres/PROC_GCLIENT.gestes).
SET IDENTITY_INSERT rec.ClientContact ON;
INSERT INTO rec.ClientContact (Id, IdClient, Nom, Prenom, Telephone, Fonction, Service, Fax, Email, Portable) VALUES
    (930001, 2208101, 'Martin', 'Paul', '0102030405', 'Comptable', 'Compta', NULL, 'martin@exemple.test', NULL);
SET IDENTITY_INSERT rec.ClientContact OFF;

-- Compte PC : deux procedures collectives SANS CLIENT, fermees (solution S14 et evenement 4CLO, comme les CLOT de Program.cs) : la liste
-- MPC ne les rend pas (PROC_MPC.attendu ne les nomme pas). 1990P19501 : le numero d'un compte PC cree au banc ; 1990P19502 : le numero
-- du compte BCLI04, passe en compte PC. Le rattachement (frmClient.frm, m_MAJ_PC :6291-6312) les prend tant qu'elles n'ont pas de client.
SET IDENTITY_INSERT v2.PROCEDURE_COLLECTIVE ON;
INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_FORFAIT_FACTURE, PRCLL_EXTERIEUR, PRCLL_ID_CLIEN,
    PRCLL_CODE_SOLUTION, PRCLL_DATE_SOLUTION, PRCLL_CODE_CLOTURE) VALUES
    (1521001, '1990P19501', 'PC BANC COMPTE PC', 0, 0, NULL, 'S14', '20260115', NULL),
    (1521002, '1990P19502', 'PC BANC PASSAGE PC', 0, 0, NULL, 'S14', '20260115', NULL);
SET IDENTITY_INSERT v2.PROCEDURE_COLLECTIVE OFF;
INSERT INTO v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR, EVNPR_ID_PRCLL, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE, EVNPR_DATE_MAXI)
    VALUES (1521011, 1521001, '4CLO', '20260115', 0, 0, DATEADD(DAY, 10, GETDATE())), (1521012, 1521002, '4CLO', '20260115', 0, 0, DATEADD(DAY, 10, GETDATE()));
