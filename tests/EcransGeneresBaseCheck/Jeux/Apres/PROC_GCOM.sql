-- L'avoir reprend de sa facture son en-tête, ses libellés et son édition (AvoirV2.cs, lot 7 du plan-9ec7f16d) : les colonnes qu'il lit et écrit, et une facture
-- 26-GC22-06 qui ne ressemble plus à son client d'aujourd'hui -- une autre adresse, une référence, un libellé d'article changé depuis au catalogue, une édition « Brouillon ».
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_DESTINATION_PHYSIQUE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_DESTINATION_PHYSIQUE varchar(50) NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_NUM_DIAGNOSTIQUE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_NUM_DIAGNOSTIQUE int NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_REGLE_DESTINATAIRE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_REGLE_DESTINATAIRE varchar(10) NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_NOMBRE_MODIF') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_NOMBRE_MODIF bit NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_PERSONNALISATION') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_PERSONNALISATION varchar(max) NULL;
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_SCEAU') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_SCEAU varchar(255) NULL;
EXEC sp_executesql N'
UPDATE fac.Facture SET LigneAdresse = ''TSA 35562'', ReferenceClient = ''2025OP08045'' WHERE NumeroFacture = ''26-GC22-06'';
UPDATE fac.LigneFacture SET Libelle = ''Libelle facture en 2014'' WHERE Id = 2260508;
INSERT INTO v2.INFO_DESTINATAIRE (INFDS_ID_INFDS, INFDS_LOT_TRANSMIS) VALUES (2260701, 0);
INSERT INTO v2.LIGNE_EDITION (LGEDT_ID_LGEDT, LGEDT_ID_DMND, LGEDT_ID_INFDS, LGEDT_CODE_MODELE_DOC, LGEDT_TRANSMISSION, LGEDT_DESTINATION_PHYSIQUE, LGEDT_NUM_ORDRE)
SELECT 2260702, Id, 2260701, ''FACT_3_IMP'', ''IMP'', ''Brouillon'', 1 FROM rcs.DemandeLiee WHERE NumeroDemande = ''D22GC0007'';
';
-- Lot 24 du plan-30d57fd7 (31/12/2026). 1. « Reprendre un encaissement » (RepriseEncaissementV2.cs) sur la facture 26-GC22-07 (affaire 2260308, client divers 2260201) :
--   2260321 sans article, encaissement 2260021 non comptabilisé : la ventilation change d'affaire ; 2260322 comptabilisé, client divers : de même ;
--   2260323 comptabilisé, d'un client en compte (1600421) : deux régularisations ; 2260324 facturée 20,00 et encaissée 50,00 : le trop-perçu de 30,00.
--   Refusées : 2260325 facturée en entier (jumeau 2260324), 2260326 un article non facturé, 2260327 deux encaissements, 2260328 un encaissement scindé, 2260329 rien.
-- 2. Le tarif de l'année (MillesimeArticles.cs) : la tarification D22GC0020 porte un 26-2 (tarif 2026) ; 24-50 et 24-2, anciens articles encore actifs du catalogue ;
--   la PC 2025RJ2497 (client L24PC, à elle seule : une facture au compte 26RJ7407 changerait les jeux PCCHANGEPYEUR et RELCPTEPC) est ouverte en 2025, au tarif de 2024.
-- 3. Refacturer à un autre client ou sur d'autres articles : 26-GC24-03 et 26-GC24-04 (affaire 2260330), comptabilisées, ont chacune leur avoir ;
--   26-GC24-05 : un titre (26-DCA, enregistré à tort à 20 %) et son 26-2 ; 26-GC24-06 : un 26-2 à l'ancien prix de 0,97. L24ER : un article sans prix, soumis à la TVA.
EXEC sp_executesql N'
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES
    (2260321, ''20140301'', ''AFF GCOM 24 REPRISE''), (2260322, ''20140301'', ''AFF GCOM 24 DIVERS''), (2260323, ''20140301'', ''AFF GCOM 24 COMPTE''),
    (2260324, ''20140301'', ''AFF GCOM 24 TROP PERCU''), (2260325, ''20140301'', ''AFF GCOM 24 CONSOMME''), (2260326, ''20140301'', ''AFF GCOM 24 TARIF''),
    (2260327, ''20140301'', ''AFF GCOM 24 DEUX''), (2260328, ''20140301'', ''AFF GCOM 24 SCINDE''), (2260329, ''20140301'', ''AFF GCOM 24 MILLESIME''),
    (2260330, ''20140301'', ''AFF GCOM 24 REFACT'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, IdAffaire, IdArrivee, Nom) VALUES
    (2260420, ''D22GC0020'', ''V'', ''XGC22'', 2260329, 2260905, ''Tarif GC 24 millésime''),
    (2260421, ''D22GC0024'', ''V'', ''FACT'', 2260330, 2260905, ''Facture GC 24 client''),
    (2260422, ''D22GC0025'', ''V'', ''FACT'', 2260330, 2260905, ''Facture GC 24 articles''),
    (2260423, ''D22GC0026'', ''V'', ''AVOIR'', 2260330, 2260905, ''Avoir de la facture N° 26-GC24-03''),
    (2260424, ''D22GC0027'', ''V'', ''AVOIR'', 2260330, 2260905, ''Avoir de la facture N° 26-GC24-04''),
    (2260425, ''D22GC0028'', ''V'', ''FACT'', 2260330, 2260905, ''Facture GC 24 titre''),
    (2260426, ''D22GC0029'', ''V'', ''FACT'', 2260330, 2260905, ''Facture GC 24 ancien prix''),
    (2260427, ''D22GC0030'', ''V'', ''AVOIR'', 2260330, 2260905, ''Avoir de la facture N° 26-GC24-05''),
    (2260428, ''D22GC0031'', ''V'', ''AVOIR'', 2260330, 2260905, ''Avoir de la facture N° 26-GC24-06'');
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, MontantTtc, DateFacture) VALUES
    (''26-GC24-01'', ''D22GC0021'', 2260201, 20.00, ''20140315''), (''26-GC24-02'', ''D22GC0022'', 2260201, 50.00, ''20140315'');
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, MontantTtc, DateFacture, DateComptabilisation, NomFacturation) VALUES
    (''26-GC24-03'', ''D22GC0024'', 2260201, 2.47, ''20140315'', ''20140331'', ''ADRESSE DE L''''ORIGINE''),
    (''26-GC24-04'', ''D22GC0025'', 2260201, 2.47, ''20140315'', ''20140331'', ''ADRESSE DE L''''ORIGINE''),
    (''26-GC24-05'', ''D22GC0028'', 2260201, 1.24, ''20140315'', ''20140331'', ''ADRESSE DE L''''ORIGINE''),
    (''26-GC24-06'', ''D22GC0029'', 2260201, 1.16, ''20140315'', ''20140331'', ''ADRESSE DE L''''ORIGINE'');
INSERT INTO jeu.LigneFacture (Id, IdAffaire, MontantTtc, IdClient, CodeArticle, PrixUnitaire, Quantite,
                                CreeLe, NumeroFacture, NumeroDemande, TauxTva, MontantInpi, MontantBodacc, MontantAutre) VALUES
    (2260521, 2260324, 20.00, 2260201, ''26-2'', 16.67, 1, ''20140315'', ''26-GC24-01'', ''D22GC0021'', 20, 0, 0, 0),
    (2260522, 2260325, 50.00, 2260201, ''26-2'', 41.67, 1, ''20140315'', ''26-GC24-02'', ''D22GC0022'', 20, 0, 0, 0),
    (2260523, 2260326, 1.24, 2260201, ''26-2'', 1.03, 1, ''20140315'', NULL, ''D22GC0023'', 20, 0, 0, 0),
    (2260524, 2260329, 1.24, 2260201, ''26-2'', 1.03, 1, ''20140315'', NULL, ''D22GC0020'', 20, 0, 0, 0),
    (2260525, 2260330, 2.47, 2260201, ''26-2'', 1.03, 2, ''20140315'', ''26-GC24-03'', ''D22GC0024'', 20, 0, 0, 0),
    (2260526, 2260330, 2.47, 2260201, ''26-2'', 1.03, 2, ''20140315'', ''26-GC24-04'', ''D22GC0025'', 20, 0, 0, 0),
    (2260527, 2260330, 0, 2260201, ''26-DCA'', 0, 1, ''20140315'', ''26-GC24-05'', ''D22GC0028'', 20, 0, 0, 0),
    (2260528, 2260330, 1.24, 2260201, ''26-2'', 1.03, 1, ''20140315'', ''26-GC24-05'', ''D22GC0028'', 20, 0, 0, 0),
    (2260529, 2260330, 1.16, 2260201, ''26-2'', 0.97, 1, ''20140315'', ''26-GC24-06'', ''D22GC0029'', 20, 0, 0, 0);
INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, NomPayeur, NumeroTitre, ModePaiement,
    NomBanque, DateComptabilisation, IdArrivee, NumeroRemise, Commentaire) VALUES
    (2260021, 100.00, ''20140318'', ''PAYEUR G24A'', ''G24CH01'', ''L22CH'', ''BANQUE G24'', NULL, 2260905, NULL, NULL),
    (2260022, 70.00, ''20140318'', ''PAYEUR G24B'', ''G24CH02'', ''L22CH'', ''BANQUE G24'', ''20140331'', 2260905, NULL, NULL),
    (2260023, 60.00, ''20140318'', ''PAYEUR G24C'', ''G24CH03'', ''L22CH'', ''BANQUE G24'', ''20140331'', 2260905, NULL, NULL),
    (2260024, 50.00, ''20140318'', ''PAYEUR G24D'', ''G24CH04'', ''L22CH'', ''BANQUE G24'', NULL, 2260905, NULL, NULL),
    (2260025, 50.00, ''20140318'', ''PAYEUR G24E'', ''G24CH05'', ''L22CH'', ''BANQUE G24'', NULL, 2260905, NULL, NULL),
    (2260026, 10.00, ''20140318'', ''PAYEUR G24F'', ''G24CH06'', ''L22CH'', ''BANQUE G24'', NULL, 2260905, NULL, NULL),
    (2260027, 10.00, ''20140318'', ''PAYEUR G24G'', ''G24CH07'', ''L22CH'', ''BANQUE G24'', NULL, 2260905, NULL, NULL),
    (2260028, 11.00, ''20140318'', ''PAYEUR G24H'', ''G24CH08'', ''L22CH'', ''BANQUE G24'', NULL, 2260905, NULL, NULL),
    (2260029, 30.00, ''20140318'', ''PAYEUR G24I'', ''G24CH09'', ''L22CH'', ''BANQUE G24'', NULL, 2260905, NULL, NULL);
INSERT INTO jeu.Ventilation (Id, IdPayeur, IdEncaissement, IdAffaire, IdClient, Montant, DateVentilation) VALUES
    (2260121, NULL, 2260021, 2260321, 2260201, 100.00, ''20140318''), (2260122, NULL, 2260022, 2260322, 2260201, 70.00, ''20140318''),
    (2260123, NULL, 2260023, 2260323, 1600421, 60.00, ''20140318''), (2260124, NULL, 2260024, 2260324, 2260201, 50.00, ''20140318''),
    (2260125, NULL, 2260025, 2260325, 2260201, 50.00, ''20140318''), (2260126, NULL, 2260026, 2260326, 2260201, 10.00, ''20140318''),
    (2260127, NULL, 2260027, 2260327, 2260201, 10.00, ''20140318''), (2260128, NULL, 2260028, 2260327, 2260201, 11.00, ''20140318''),
    (2260129, NULL, 2260029, 2260328, 2260201, 20.00, ''20140318''), (2260130, NULL, 2260029, 2260328, 2260201, 10.00, ''20140318'');
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle)
    SELECT 2260601 + ROW_NUMBER() OVER (ORDER BY v.Code), v.Code, v.Libelle, v.Prix, ''PR'', ''20240501'', ''A'', a.IdGroupeArticle
    FROM (VALUES (''24-2'', ''Certificat 2024.'', 1.01), (''24-50'', ''Dépôt des comptes annuels 2024.'', 4.95), (''L24ER'', ''Article sans prix.'', 0)) AS v (Code, Libelle, Prix)
    CROSS JOIN (SELECT IdGroupeArticle FROM fac.Article WHERE Id = 2603102) AS a;
SET IDENTITY_INSERT fac.Article OFF;
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Civilite, Type, Statut, EstComptePc, EstCompteWeb) VALUES (2260497, ''L24PC'', ''411L24PC'', ''PC AU TARIF 2024'', ''PM'', ''C'', ''A'', 0, 0);
-- L6ALPHA (1600421, PROC_RECHENC.sql) n''a pas d''adresse, exigée par « Refacturer » à un autre client.
INSERT INTO jeu.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut) VALUES
    (2260497, ''97 rue du Tarif'', NULL, ''38000'', ''GRENOBLE'', 1), (1600421, ''21 rue ALPHA'', NULL, ''38000'', ''GRENOBLE'', 1);
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_ID_CLIEN, PRCLL_NOM_AFFAIRE, PRCLL_DATE_OUVERTURE) VALUES (2260497, ''2025RJ2497'', 2260497, ''PC AU TARIF 2024'', ''20250110'');
';
-- Le SIREN, le SIRET et la TVA du client, repris sur sa facture (Facture._ReprendreIdentiteClient, #2677) : le client de la PC 2025RJ2497 les a, le client divers non.
IF COL_LENGTH('fac.Facture', 'SirenClient') IS NULL ALTER TABLE fac.Facture ADD SirenClient varchar(9) NULL;
IF COL_LENGTH('fac.Facture', 'SiretClient') IS NULL ALTER TABLE fac.Facture ADD SiretClient nvarchar(14) NULL;
IF COL_LENGTH('fac.Facture', 'TvaClient') IS NULL ALTER TABLE fac.Facture ADD TvaClient nvarchar(20) NULL;
UPDATE c SET Siret = N'55210055400013', TvaIntracommunautaire = N'FR82552100554' FROM fac.Client AS c INNER JOIN pcol.ProcedureCollective AS p ON p.IdClient = c.Id WHERE p.Id = 2260497;
UPDATE i SET SirenDeclare = '552100554' FROM rcs.Identite AS i INNER JOIN fac.Client AS c ON c.IdIdentite = i.Id INNER JOIN pcol.ProcedureCollective AS p ON p.IdClient = c.Id WHERE p.Id = 2260497;
-- « Visualiser le document » (lot 24, VisualisationFacture.cs) : la facture 26-GC22-01 a deux éditions de facture, la dernière s'ouvre ; 26-GC22-02 n'en a pas.
EXEC sp_executesql N'
INSERT INTO v2.DEMANDE_EDITION (DMNED_ID_DMNED, DMNED_ID_DMND, DMNED_CODE_PROCESSUS, DMNED_LIBELLE_DOCUMENT, DMNED_DESIGNATION_DESTINATAIRE, DMNED_PHASE_TRAITEMENT, DMNED_HAS_NUMLRAR, DMNED_IS_NON_SUPPRESSIBLE, DMNED_HAS_NUMLR, DMNED_MASQUER_COFFRE_FORT)
SELECT v.Id, d.Id, v.Processus, v.Libelle, ''GCOM ALPHA Anne'', ''E'', 0, 0, 0, 0 FROM rcs.DemandeLiee AS d
CROSS JOIN (VALUES (2260801, ''FACT'', ''Facture''), (2260802, ''FACT'', ''Facture''), (2260803, ''DCA'', ''Récépissé'')) AS v (Id, Processus, Libelle) WHERE d.NumeroDemande = ''D22GC0001'';';
-- L'édition de la facture (LOT2_FACTURE), sa liste de RIG_DEV comme dans Apres/PROC_DBE_INJ.sql. Lot 24 du plan-30d57fd7.
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = 'LOT2_FACTURE') INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE) VALUES ('LOT2_FACTURE', 'Facture');
UPDATE v2.PARAMETRE_EDITION SET PRMED_LISTE = N'<PARAMETRES NON_SUPPRESSIBLE="0" GROUPAGE_AUTOMATIQUE="0" NE_PAS_GENERER="0" AGRAFAGE="0" READ_ONLY="0" LIBELLE_DOCUMENT="Facture" AFFICHER_AVANT_IMPRESSION="0" IMPRESSION="1" NOMBRE_EXEMPLAIRES="1" TYPE_GENERATION="RIG_LOT_UN" RECTO_VERSO="0" CODE_MAQUETTE="FACT_3_IMP" CODE_PROCESSUS="FACT" />'
WHERE PRMED_CODE = 'LOT2_FACTURE' AND NULLIF(CAST(PRMED_LISTE AS nvarchar(max)), N'') IS NULL;
