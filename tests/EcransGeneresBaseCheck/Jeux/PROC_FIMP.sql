-- fix-ok: cause mesurée au banc (04/12/2026, banc-ecrans : « jeu PROC_FIMP.sql : Incorrect syntax near '@aujourdhui' ») : sp_executesql
-- ne prend pas une expression en paramètre ; la date du jour passe par la variable @jourDu, déclarée avant l'appel.
-- Jeu de PROC_FIMP (relance des factures impayées de l'Expresso, plan-0b5d53ce, lot 21, 04/12/2026). Lecteur : LecteurRelancesFactures.cs ;
-- écrivain : EcrivainRelancesFactures.cs. Source : frmRelFacImp.frm (#LA :2538-2557, imputation :2714-2810) et RIG v2 (PROC_FIMP,
-- ImputationFacturesImpayees.cs). Types : RIG_DEV (FACTURE, VENTILATION, DEMANDE), comme PROC_DCA, PROC_GCLIENT et PROC_RELCLI.
--
-- LES COUPLES (affaire / client) :
--   A = affaire 2100701, client « FIMPA » (divers) : factures FIMPF1 (900, niveau 0), FIMPF2 (500, niveau 1), FIMPF6 (300, datée du
--       15/06/2025, hors de la période par défaut) ; un encaissement de 300 ventilé sur le couple. Reste dû du couple : 1 400.
--   B = affaire 2100702, client « FIMPB » (divers) : FIMPF3 (200, niveau 0), FIMPF4 (800, niveau 2) et l'avoir FIMPF5 (-100) ; aucune
--       ventilation : l'avoir devient un règlement de 100 sur le couple. Reste dû du couple : 900.
--   C = affaire 2100703, client « FIMPC » : un client EN COMPTE (CLIEN_TYPE « C ») : FIMPF7 (900) ne sort jamais de la liste.
--   D = affaire 2100704, client « FIMPD » (divers) : FIMPF8 (50, niveau 3), FIMPF9 (60, niveau 1), FIMPF10 (70, niveau 0) ; sans règlement.
--       L'écrivain agit sur ces trois factures (les gestes ne touchent pas les blocs de recherche, qui tournent avant eux).
--   E = client « FIMPE » (divers), affaires 2100705 et 2100706 : FIMPG00001 (40, niveau 2, du 10/03/2025, hors période par défaut ; 9 caractères ou plus :
--       une saisie plus courte se complète) a une demande, DFIMP0005, rattachée aux DEUX affaires : elle n'a qu'UNE ligne, sur 2100705, la demande
--       retenue de RIG v2 2026.6.6. Sur la même affaire : FIMPG00002 (25), FIMPG00003 (12), les frais de relance de FIMPG00001 (lien de l'historique), et
--       FIMPG00004 (13), d'autres frais, annulés par l'avoir FIMPG00005 (-13). Une ventilation de 10 datée de 2099 : elle compte en recherche normale,
--       jamais en mode Créances (date de fin).
--
-- L'ORDRE des factures est celui du numéro en texte : FIMPF10 passe avant FIMPF8 et FIMPF9 (le tri ne reconnaît pas les nombres).
-- Les montants en TTC, les dates de création : @aujourdhui (le jour du banc), sauf FIMPF6 (15/06/2025).
-- Ids : clients 2100601-2100605, demandes 2100801-2100808, affaires 2100701-2100706, ventilations 2100901-2100902 (aucun autre jeu ne les prend).


-- Les INSERT passent par sp_executesql : ils nomment des colonnes ajoutées par ALTER ci-dessus (le lot compilé avant son exécution).
-- sp_executesql ne prend pas d'expression en paramètre : la date du jour passe par une variable (@jourDu).
DECLARE @jourDu datetime = CAST(@aujourdhui AS datetime);
EXEC sp_executesql N'
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Type, Statut, Groupe, ReleveFacture, EstComptePc, EstCompteWeb) VALUES
    (2100601, ''FIMPA'', ''411FIMPA'', ''DIVERS RELANCE A'', ''D'', ''A'', ''ST'', 0, 0, 0),
    (2100602, ''FIMPB'', ''411FIMPB'', ''DIVERS RELANCE B'', ''D'', ''A'', ''ST'', 0, 0, 0),
    (2100603, ''FIMPC'', ''411FIMPC'', ''EN COMPTE R'', ''C'', ''A'', ''ST'', 0, 0, 0),
    (2100604, ''FIMPD'', ''411FIMPD'', ''DIVERS RELANCE D'', ''D'', ''A'', ''ST'', 0, 0, 0),
    (2100605, ''FIMPE'', ''411FIMPE'', ''DIVERS RELANCE E'', ''D'', ''A'', ''ST'', 0, 0, 0);
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, IdSurete, Nom,
    CreeLe, ValideeLe, IdDemandeMere, IdAffaire) VALUES
    (2100801, ''DFIMP0001'', ''V'', ''FIMP'', 0, NULL, ''RELANCE A'', ''20260101'', ''20260101'', NULL, 2100701),
    (2100802, ''DFIMP0002'', ''V'', ''FIMP'', 0, NULL, ''RELANCE B'', ''20260101'', ''20260101'', NULL, 2100702),
    (2100803, ''DFIMP0003'', ''V'', ''FIMP'', 0, NULL, ''EN COMPTE R'', ''20260101'', ''20260101'', NULL, 2100703),
    (2100804, ''DFIMP0004'', ''V'', ''FIMP'', 0, NULL, ''RELANCE D'', ''20260101'', ''20260101'', NULL, 2100704),
    (2100805, ''DFIMP0005'', ''V'', ''FIMP'', 0, NULL, ''RELANCE E1'', ''20260101'', ''20260101'', NULL, 2100705),
    (2100806, ''DFIMP0005'', ''V'', ''FIMP'', 0, NULL, ''RELANCE E2'', ''20260101'', ''20260101'', NULL, 2100706),
    (2100807, ''DFIMP0005'', ''V'', ''FIMP'', 0, NULL, ''RELANCE E1 bis'', ''20260101'', ''20260101'', NULL, 2100705),
    (2100808, ''DFIMP0008'', ''V'', ''FIMP'', 0, NULL, ''RELANCE E FRAIS'', ''20260101'', ''20260101'', NULL, 2100705);
INSERT INTO jeu.Ventilation (Id, IdPayeur, IdEncaissement, IdAffaire, IdClient, Montant, DateVentilation)
    VALUES (2100901, NULL, NULL, 2100701, 2100601, 300.00, @jour),
    (2100902, NULL, NULL, 2100705, 2100605, 10.00, ''20990101'');
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, MontantTtc, DateFacture, NiveauRelance) VALUES
    (''FIMPF1'', ''DFIMP0001'', 2100601, 900.00, @jour, 0),
    (''FIMPF2'', ''DFIMP0001'', 2100601, 500.00, @jour, 1),
    (''FIMPF6'', ''DFIMP0001'', 2100601, 300.00, ''20250615'', 0),
    (''FIMPF3'', ''DFIMP0002'', 2100602, 200.00, @jour, 0),
    (''FIMPF4'', ''DFIMP0002'', 2100602, 800.00, @jour, 2),
    (''FIMPF5'', ''DFIMP0002'', 2100602, -100.00, @jour, 0),
    (''FIMPF7'', ''DFIMP0003'', 2100603, 900.00, @jour, 0),
    (''FIMPF8'', ''DFIMP0004'', 2100604, 50.00, @jour, 3),
    (''FIMPF9'', ''DFIMP0004'', 2100604, 60.00, @jour, 1),
    (''FIMPF10'', ''DFIMP0004'', 2100604, 70.00, @jour, 0),
    (''FIMPG00001'', ''DFIMP0005'', 2100605, 40.00, ''20250310'', 2),
    (''FIMPG00002'', ''DFIMP0008'', 2100605, 25.00, ''20250311'', 0), (''FIMPG00003'', ''DFIMP0008'', 2100605, 12.00, ''20250312'', 0),
    (''FIMPG00004'', ''DFIMP0008'', 2100605, 13.00, ''20250313'', 0), (''FIMPG00005'', ''DFIMP0008'', 2100605, -13.00, ''20250314'', 0);
-- Les frais de relance sont comptabilises : sans cela, l''ecran « Figer les exports » (PROC_FIGER_EXP, meme base) les compterait.
UPDATE fac.Facture SET DateComptabilisation = ''20250331'' WHERE NumeroFacture IN (''FIMPG00002'', ''FIMPG00003'', ''FIMPG00004'', ''FIMPG00005'');
INSERT INTO fac.RelanceFacture (NumeroFacture, Niveau, Etat, ModeEnvoi, RelanceeLe, NumeroDemande, IdClient, EstAutreDestinataire, Nom, NumeroFactureFrais) VALUES
    (''FIMPG00001'', 1, ''A'', ''P'', ''20250312'', ''DFIMP0008'', 2100605, 0, ''DIVERS RELANCE E'', ''FIMPG00003''),
    (''FIMPG00001'', 2, ''N'', ''P'', ''20250313'', ''DFIMP0008'', 2100605, 0, ''DIVERS RELANCE E'', ''FIMPG00004'');
', N'@jour datetime', @jour = @jourDu;

-- LES LETTRES DE RELANCE (lot 40 du plan-0b5d53ce, 09/12/2026 ; Jeux/Apres/PROC_FIMP.gestes) : ce que la lettre d'une facture imprime
-- (frmRelFacImp.frm, m_RemplirLigneLsv :986-1005 et m_RemplirCrystal :1494-1641). Colonnes et types : ceux de PROC_DCA.sql (RIG_DEV).
--   - FIMPA n'a pas d'adresse client : ses lettres prennent la désignation et l'adresse de FACTURATION de la facture (:999-1004) ;
--   - FIMPD a une adresse client (2100611) : ses lettres prennent civilité nom prénom du client et cette adresse (:986-997) ;
--   - FIMPF1 a deux articles (2100951, 2100952) : libellés « - libellé - commentaire », HT = prix x quantité, débours ; TVA = TTC - le reste
--     (900 - 700 - 50 = 150, :1019) ; ses références client « REF-A1 ».
EXEC sp_executesql N'
UPDATE fac.Facture SET NomFacturation = ''PM SOCIETE RELANCE A'', LigneAdresse = ''10 RUE DES IMPAYES'',
    SuiteAdresse = ''ESCALIER B'', CodePostal = ''38000'', Localite = ''GRENOBLE''
WHERE NumeroFacture IN (''FIMPF1'', ''FIMPF2'');
UPDATE fac.Facture SET ReferenceClient = ''REF-A1'' WHERE NumeroFacture = ''FIMPF1'';
UPDATE jeu.Client SET Civilite = ''M.'', Prenom = ''Luc'' WHERE Id = 2100604;
INSERT INTO jeu.ClientAdresse (Id, IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut) VALUES
    (2100611, 2100604, ''4 PLACE DES RELANCES'', NULL, ''69002'', ''LYON'', 1);
INSERT INTO jeu.LigneFacture (Id, NumeroFacture, Libelle, Commentaire, PrixUnitaire, Quantite,
    MontantBodacc, MontantInpi, MontantAutre, MontantTtc) VALUES
    (2100951, ''FIMPF1'', ''Dépôt des comptes annuels'', ''exercice 2025'', 350.00, 2, 0, 0, 0, 840.00),
    (2100952, ''FIMPF1'', ''Frais de port'', NULL, 0, 1, 0, 0, 50.00, 60.00);
INSERT INTO jeu.LigneFacture (Id, IdAffaire, IdClient, NumeroFacture, NumeroDemande, CodeArticle, Libelle, Commentaire, PrixUnitaire, Quantite, MontantBodacc, MontantInpi,
    MontantAutre, TauxTva, MontantTtc, CreeLe) VALUES
    (2100953, 2100705, 2100605, ''FIMPG00003'', ''DFIMP0008'', ''26-50'', ''Frais de relance'', ''Frais de relance 1 - facture FIMPG00001'', 10.00, 1, 0, 0, 0, 20, 12.00, ''20250312''),
    (2100954, 2100705, 2100605, ''FIMPG00005'', ''DFIMP0008'', ''26-TFREL2'', ''Frais de relance'', N''Avoir de la facture N° FIMPG00004'', -10.83, 1, 0, 0, 0, 20, -13.00, ''20250314'');';
