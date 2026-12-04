-- Jeu de LecteurEtiquettesClients (« Etiquettes client », PROC_CLIETIQUETTE), lot 21 du plan-0b5d53ce (Expresso 2/6, 04/12/2026). Source VB6 :
-- frmClientEtiquettes.frm (ChargeList :164 : CLIEN_TYPE = 'C', CLIEN_STATUT = 'A', CLIEN_IS_COMPTE_PC = 0 ; m_insereClient :446 : l'adresse par defaut).
-- Identifiants 2131001-2131005, abreges « ETQ.. ». Le jeu s'ajoute a la base commune : la liste complete (les clients des autres jeux compris) est
-- dans PROC_CLIETIQUETTE.attendu, comme PROC_GESTTIERSPAYEURS.attendu. ETQ02 : son adresse par defaut est la DEUXIEME (le cas de l'ecart nomme).
-- ETQ04 (compte PC) et ETQ05 (bloque) ne s'impriment pas. ETQ03 n'a aucune adresse. CLIENT et ADRESSE : la fiche rec.Client (REC-012), comme FicheClient.cs.

SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, Groupe, EstComptePc, EstCompteWeb) VALUES
    (2131001, 'ETQ01', 'EQ01', 'ETIQ ALPHA', 'Jean', 'M', 'C', 'A', 'ST', 0, 0),
    (2131002, 'ETQ02', 'EQ02', 'ETIQ BETA', NULL, NULL, 'C', 'A', 'ST', 0, 0),
    (2131003, 'ETQ03', 'EQ03', 'ETIQ GAMMA', 'Anne', 'Mme', 'C', 'A', 'ST', 0, 0),
    (2131004, 'ETQ04', 'EQ04', 'ETIQ PC', NULL, NULL, 'C', 'A', 'PC', 1, 0),
    (2131005, 'ETQ05', 'EQ05', 'ETIQ BLOQUE', NULL, NULL, 'C', 'B', 'ST', 0, 0);
SET IDENTITY_INSERT rec.Client OFF;

INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, Pays) VALUES
    (2131001, '1 RUE DU TEST', NULL, '75001', 'PARIS', 1, 'FRA'),
    (2131001, '2 AVENUE JUMELLE', NULL, '75002', 'PARIS', 0, 'FRA'),
    (2131002, 'AAA NON PAR DEFAUT', NULL, '13001', 'MARSEILLE', 0, 'FRA'),
    (2131002, 'BBB PAR DEFAUT', NULL, '69001', 'LYON', 1, 'FRA');
