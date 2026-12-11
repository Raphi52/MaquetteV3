-- Jeu de LecteurProvisionsClients et EcrivainProvisionsClients (« Provisionner un compte », PROC_CLIPROVI), lot 45 du plan-0b5d53ce (11/12/2026).
-- Source : FrmAddProviCliCmpte.frm (m_Controle_Client :528-619, AjoutProvision :234-405). Identifiants 25452xx (clients) ; le mode L45CH, les deux
-- provisions déjà saisies (affaires 25453xx, demandes 25454xx, EXPRIMER, encaissement, ventilation) et la procédure du compte PC sont écrits par
-- PROC_TROPPERCU.sql (MODE_PAIEMENT, AFFAIRE et EXPRIMER naissent dans des jeux joués après celui-ci). Les clients :
--   2545211 L45CPA  client EN COMPTE actif, mode de paiement L45CH (son mode par défaut), compte 41145001 ;
--   2545212 L45CPB  client en compte BLOQUÉ (statut B) : refusé sans la case « Accepter un client bloqué » ;
--   2545213 L45CPS  client en compte EN SOMMEIL : refusé ;
--   2545214 L45DIV  client DIVERS (type D) : pas un client en compte, refusé ;
--   2545215 26PC0045 compte PC (EstComptePc) : « 26PC45 » se complète en son abrégé (m_AutoCreeNumPC), sa ventilation porte le tiers payeur de sa PC.
EXEC sp_executesql N'
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, EstComptePc, EstCompteWeb, ModePaiement) VALUES
    (2545211, ''L45CPA'', ''41145001'', ''COMPTE PROVISION A'', NULL, ''M.'', ''C'', ''A'', 0, 0, ''L45CH''),
    (2545212, ''L45CPB'', ''41145002'', ''COMPTE PROVISION B'', NULL, ''M.'', ''C'', ''B'', 0, 0, ''L45CH''),
    (2545213, ''L45CPS'', ''41145003'', ''COMPTE PROVISION S'', NULL, ''M.'', ''C'', ''S'', 0, 0, ''L45CH''),
    (2545214, ''L45DIV'', ''41100100'', ''DIVERS PROVISION'', NULL, ''M.'', ''D'', ''A'', 0, 0, NULL),
    (2545215, ''26PC0045'', ''26PC0045'', ''PC PROVISION 45'', NULL, ''PM'', ''C'', ''A'', 1, 0, ''L45CH'');
SET IDENTITY_INSERT rec.Client OFF;
',
    N'@aujourdhui datetime', @aujourdhui;
