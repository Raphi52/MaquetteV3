-- Jeu de LecteurLettrage / EcrivainLettrage (« Lettrage », PROC_VLETTRAGE), lot 13 du plan-676a4b19. Identifiants 23005xx, factures
-- « L13LF... ». Ce qui est retenu ou ecarte, et pourquoi : PROC_VLETTRAGE.attendu, .recherches et .gestes.
-- Types : ceux de RIG_DEV (INFORMATION_SCHEMA de SQL-DEV\DEV, lu le 27/11/2026 : LETTRAGE, CLIENT_SOLDE, FACTURE, ARTICLE_UTILISE,
-- ENCAISSEMENT, VENTILATION, DEMANDE), colonnes lues ou ecrites. LETTRAGE garde son IDENTITY (Id, comme RIG_DEV).
-- FACTURE, ARTICLE_UTILISE, ENCAISSEMENT et VENTILATION ont la definition de PROC_JVENTE.sql et PROC_JCAISSE.sql (joues avant) :
-- recreees ou completees ici s'il le faut. CLIENT est la fiche rec.Client (REC-013 : Type C / D, EstComptePc).
IF OBJECT_ID(N'v2.CLIENT_SOLDE') IS NULL
    CREATE TABLE v2.CLIENT_SOLDE (CLISO_ID_CLISO int NOT NULL PRIMARY KEY, CLISO_DATE_SOLDE datetime NOT NULL, CLISO_MONTANT money NOT NULL,
        CLISO_ID_CLIEN int NOT NULL, CLISO_ID_UTLST int NOT NULL);

INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Type, EstComptePc, EstCompteWeb) VALUES
    (2300571, 'L13LCA', '411L13LCA', 'LETTRAGE COMPTE A', 'C', 0, 0),
    (2300572, 'L13LDV', '411L13LDV', 'LETTRAGE DIVERS', 'D', 0, 0),
    (2300573, 'L13LPC', '411L13LPC', 'LETTRAGE PC', 'C', 1, 0),
    (2300574, 'L13LATT', '99999999', 'LETTRAGE ATTENTE', 'C', 0, 0),
    (2300575, 'L13LCB', '411L13LCB', 'LETTRAGE COMPTE B', 'C', 0, 0),
    (2300576, 'L13LCC', '411L13LCC', 'LETTRAGE DU JOUR', 'C', 0, 0);

EXEC sp_executesql N'
-- Des lettrages deja faits.
INSERT INTO jeu.Lettrage (IdAffaire, IdClient, DateLettrage, MontantFacture, MontantEncaissement, FactureHt, FactureTva,
    FactureBodacc, FactureInpi, FactureAutre, RegleHt, RegleTva, RegleBodacc, RegleInpi,
    RegleAutre, NumeroFacture, IdVentilation) VALUES
    -- compte A : un lettrage de 2019 (avant la periode du banc) -- Lettrer fera le COMPLEMENT apres cette date
    (NULL, 2300571, ''20190101'', 100, 0, 100, 0, 0, 0, 0, 0, 0, 0, 0, 0, NULL, NULL),
    -- PC : une facture de 30 et son reglement, le 01/03/2025 : « Soldé »
    (NULL, 2300573, ''20250301'', 30, 0, 25, 5, 0, 0, 0, 0, 0, 0, 0, 0, ''L13LF09'', NULL),
    (NULL, 2300573, ''20250302'', 0, 30, 0, 0, 0, 0, 0, 25, 5, 0, 0, 0, NULL, 2300599),
    -- ECARTE : le client d''attente (CLIEN_NUMERO_COMPTE 99999999), que la V2 ne lettre pas -- jumeau retenu 2300573
    (NULL, 2300574, ''20250301'', 10, 0, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, NULL, NULL),
    -- ECARTE de la periode du banc : le 31/12/2024 -- jumeau retenu 2300573 (01/03/2025)
    (NULL, 2300573, ''20241231'', 1, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, NULL, NULL),
    -- le lettrage du jour (la liste a l''ouverture) : une facture de 15, rien de regle : « Lettré, non soldé »
    (NULL, 2300576, DATEADD(HOUR, 8, @aujourdhui), 15, 0, 15, 0, 0, 0, 0, 0, 0, 0, 0, 0, NULL, NULL);

-- A LETTRER : la facture du compte A (comptabilisee en 2025, apres son dernier lettrage), TTC 120 dont TVA 20 et BODACC 10 ;
-- la facture du divers sur l''affaire 2300581 (par sa demande) ; une facture NON comptabilisee du compte A (jamais lettree) ;
-- la facture du compte B, apres son premier solde.
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, IdAffaire) VALUES
    (2300561, ''L13DL0001'', ''V'', 2300581), (2300562, ''L13DL0002'', ''V'', NULL);
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, DateFacture, DateComptabilisation, IdClient, MontantTtc, MontantTva) VALUES
    (''L13LF01'', ''L13DL0002'', ''20250105'', ''20250106'', 2300571, 120, 20),
    (''L13LF02'', ''L13DL0001'', ''20250201'', ''20250202'', 2300572, 60, 10),
    (''L13LF03'', ''L13DL0002'', ''20250107'', NULL, 2300571, 40, 0),
    (''L13LF04'', ''L13DL0002'', ''20250120'', ''20250121'', 2300575, 50, 0);
INSERT INTO jeu.LigneFacture (Id, MontantTtc, NumeroFacture, MontantBodacc, MontantInpi, MontantAutre) VALUES
    (2300551, 120, ''L13LF01'', 10, 0, 0);
-- Les reglements : compte A 50 le 10/01/2025 (comptabilise) ; divers 60 sur l''affaire le 03/02/2025 ; compte B 20 le 22/01/2025.
INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, DateComptabilisation) VALUES
    (2300541, 50, ''20250110'', ''20250111''), (2300542, 60, ''20250203'', ''20250204''), (2300543, 20, ''20250122'', ''20250123'');
INSERT INTO jeu.Ventilation (Id, IdEncaissement, IdAffaire, IdClient, Montant, DateVentilation) VALUES
    (2300531, 2300541, NULL, 2300571, 50, ''20250110''), (2300532, 2300542, 2300581, 2300572, 60, ''20250203''),
    (2300533, 2300543, NULL, 2300575, 20, ''20250122'');
-- Le premier solde du compte B (au plus tard le 01/01/2019) : crediteur de 25.
-- CLISO_ID_CLISO est un IDENTITY dans RIG v2 (RigDatabase/dbo/Tables/CLIENT_SOLDE.sql) : PROC_RELCLI.sql (lot 12), joue avant, cree la
-- table ainsi ; les numeros explicites de ce jeu passent alors par IDENTITY_INSERT (sans lui : « Cannot insert explicit value for
-- identity column », mesure a la reunion des lots 12 et 13).
IF COLUMNPROPERTY(OBJECT_ID(N''v2.CLIENT_SOLDE''), ''CLISO_ID_CLISO'', ''IsIdentity'') = 1 SET IDENTITY_INSERT v2.CLIENT_SOLDE ON;
INSERT INTO v2.CLIENT_SOLDE (CLISO_ID_CLISO, CLISO_DATE_SOLDE, CLISO_MONTANT, CLISO_ID_CLIEN, CLISO_ID_UTLST) VALUES
    (2300521, ''20181231'', 25, 2300575, 7), (2300522, ''20190601'', 999, 2300575, 7);
IF COLUMNPROPERTY(OBJECT_ID(N''v2.CLIENT_SOLDE''), ''CLISO_ID_CLISO'', ''IsIdentity'') = 1 SET IDENTITY_INSERT v2.CLIENT_SOLDE OFF;', N'@aujourdhui datetime', @aujourdhui;
