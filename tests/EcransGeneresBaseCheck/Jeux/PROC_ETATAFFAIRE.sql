-- Jeu de LecteurEtatAffaire et EcrivainEtatAffaire (« État d'une affaire », PROC_ETATAFFAIRE), lot 22 du plan-0b5d53ce (09/12/2026), et du geste
-- « Éditer l'état de l'affaire » de la gestion commerciale. Identifiants 22720xx (encaissements), 22721xx (ventilations), 22722xx (clients),
-- 22723xx (affaires), 22724xx (demandes, code XEA22 qu'aucun écran ne liste), 22725xx (articles). Types : RIG_DEV (SSDT ARTICLE_UTILISE.sql,
-- FACTURE.sql, DEMANDE.sql, EXPRIMER.sql). Tout est daté de mai 2016 (aucun autre jeu n'y écrit). Modes L22CH et L22ES : PROC_GCOM.sql.
--   2272301 : deux clients divers. L22EAA (M. Jean ETAT ALPHA, adresse par défaut) : la facture 26-EA22-001 (100,00, demande D22EA0001,
--             références EXPRIMER « REF-ALPHA », premier article « Dépôt des comptes »), l'avoir 26-EA22-002 (-20,00, demande D22EA0002, sans
--             EXPRIMER ni article : référence et commentaire « » -- jumeau 26-EA22-001), le chèque EA22CH1 de 50,00, et la demande D22EA0004
--             tarifée non facturée (3 x 3,33 à 20 % : HT 9,99, TVA 1,998 arrondie 2,00 -> 11,99) ; L22EAB (ETAT BETA, sans adresse) : 15,00 en
--             espèces sans titre (« NO »), et la demande D22EA0003 EN COURS (état A) tarifée non facturée : 10,00 x 1 et 5,00 x 2 à 20 % (HT 20,00,
--             TVA 4,00), 7,00 à 0 % (n'entre pas : AjouteTVATableau ignore un taux nul) et 2,50 de BODACC -> 26,50. La dernière facture (26-EA22-002)
--             est à L22EAA : le client de l'état ; les demandes non terminées : « D22EA0003 ».
--   2272302 : une affaire sans article ni ventilation -- « Aucun client correspondant à votre saisie n'a été retrouvé. » (jumeau 2272301).

EXEC sp_executesql N'
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, EstComptePc, EstCompteWeb) VALUES
    (2272201, ''L22EAA'', ''411L22EAA'', ''ETAT ALPHA'', ''Jean'', ''M.'', ''D'', ''A'', 0, 0),
    (2272202, ''L22EAB'', ''411L22EAB'', ''ETAT BETA'', NULL, NULL, ''D'', ''A'', 0, 0);
INSERT INTO jeu.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut) VALUES
    (2272201, ''3 rue de l''''Etat'', ''Bâtiment A'', ''38000'', ''GRENOBLE'', 1);
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES
    (2272301, ''20160501'', ''EA22 A''), (2272302, ''20160501'', ''EA22 VIDE'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, IdAffaire) VALUES
    (2272401, ''D22EA0001'', ''V'', ''XEA22'', 2272301), (2272402, ''D22EA0002'', ''V'', ''XEA22'', 2272301),
    (2272403, ''D22EA0003'', ''A'', ''XEA22'', 2272301), (2272404, ''D22EA0004'', ''V'', ''XEA22'', 2272301);
INSERT INTO jeu.DemandeurV2 (X_EXPRM_ID_DMND, X_EXPRM_ID_CLIEN, X_EXPRM_REFERENCES) VALUES (2272401, 2272201, ''REF-ALPHA'');
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, MontantTtc, DateFacture) VALUES
    (''26-EA22-001'', ''D22EA0001'', 2272201, 100.00, ''20160502''),
    (''26-EA22-002'', ''D22EA0002'', 2272201, -20.00, ''20160503'');
INSERT INTO jeu.LigneFacture (Id, IdAffaire, MontantTtc, IdClient, PrixUnitaire, Quantite, MontantInpi,
                                MontantBodacc, MontantAutre, CreeLe, NumeroFacture, NumeroDemande, Commentaire,
                                TauxTva) VALUES
    (2272501, 2272301, 100.00, 2272201, 83.33, 1, 0.00, 0.00, 0.00, ''20160502'', ''26-EA22-001'', ''D22EA0001'', ''Dépôt des comptes'', 20),
    (2272502, 2272301, 12.00, 2272202, 10.00, 1, 0.00, 0.00, 0.00, ''20160506'', NULL, ''D22EA0003'', NULL, 20),
    (2272503, 2272301, 12.00, 2272202, 5.00, 2, 0.00, 0.00, 0.00, ''20160507'', NULL, ''D22EA0003'', NULL, 20),
    (2272504, 2272301, 7.00, 2272202, 7.00, 1, 0.00, 0.00, 0.00, ''20160507'', NULL, ''D22EA0003'', NULL, 0),
    (2272505, 2272301, 2.50, 2272202, 0.00, 1, 0.00, 2.50, 0.00, ''20160507'', NULL, ''D22EA0003'', NULL, 20),
    (2272506, 2272301, 11.99, 2272201, 3.33, 3, 0.00, 0.00, 0.00, ''20160510'', NULL, ''D22EA0004'', NULL, 20);
INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, NomPayeur, NumeroTitre, ModePaiement) VALUES
    (2272001, 50.00, ''20160504 10:30'', ''PAYEUR ALPHA'', ''EA22CH1'', ''L22CH''), (2272002, 15.00, ''20160505 11:00'', ''PAYEUR BETA'', NULL, ''L22ES'');
INSERT INTO jeu.Ventilation (Id, IdEncaissement, IdAffaire, IdClient, Montant, DateVentilation) VALUES
    (2272101, 2272001, 2272301, 2272201, 50.00, ''20160504''), (2272102, 2272002, 2272301, 2272202, 15.00, ''20160505'');
';
