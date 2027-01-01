-- Jeu de LecteurGestionCommerciale et EcrivainGestionCommerciale (« Gestion commerciale », PROC_GCOM), lot 22 du plan-0b5d53ce (09/12/2026).
-- Identifiants 22600xx (encaissements), 22601xx (ventilations), 22602xx (clients fac.ClientNomme), 22603xx (affaires). Types : RIG_DEV (SSDT
-- RigDatabase\dbo\Tables\ENCAISSEMENT.sql, VENTILATION.sql, ENCAISSEMENT_RECUS_REJETES.sql, MODE_PAIEMENT.sql) ; les tables sont partagées
-- avec PROC_CLIBALANCE.sql, PROC_EDCHQEMIS.sql, PROC_REJET.sql, PROC_REMBANQ.sql (même forme, colonnes ajoutées NULLables).
--   2260001 chèque du JOUR, ventilé sur l'affaire libre 2260301 : la ligne d'ici de la liste du jour (gestes : reçu, commentaire) ;
--   2260002 chèque d'il y a 10 jours, deux ventilations dont une au client d'attente (compte 99999999 : 2204203 de PROC_REJET.sql, qui
--           crée aussi le client 2204204 « Client Divers Special ANNULATION ») : le rejet le contre-passe (mode
--           « R » + son mode, RL22CH de type REG), la ventilation d'attente passe au client « Client Divers Special ANNULATION » ;
--   2260003 un remboursement (montant négatif, mode L12RBT de PROC_EDCHQEMIS.sql) : son rejet est refusé (FrmGestionGene.frm:4957-4962) -- jumeau accepté 2260002 ;
--   2260004 ventilé sur l'affaire 2260302 tenue par un utilisateur : rejet refusé (m_VerifierLiberteTouteVenti) -- jumeau accepté 2260002 ;
--   2260005 espèces d'il y a 12 jours : l'annulation le contre-passe en mode REG (FrmSaisieEncmtEvol.frm:1056-1066).
-- ECARTES de la liste du jour (LireAsync) : 2260002 à 2260005, datés d'avant -- jumeau retenu 2260001 ; 2260006, du jour mais sans
-- ventilation sur une affaire (l'arbre de FrmGestionGene ne montre que les encaissements d'une affaire, ExpandAffaire) -- jumeau 2260001.
-- Le droit de mettre à jour les encaissements (ENCUPDDEL, FrmSaisieEncmtEvol.frm, AllowMiseAJour :3876-3897) : sur le rôle BANC.
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'ENCUPDDEL')
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) VALUES ('ENCUPDDEL', N'Modification des encaissements non utilisés', 'EXE', 1);
IF NOT EXISTS (SELECT 1 FROM soc.RoleFonction WHERE Role = 'BANC' AND Fonction = 'ENCUPDDEL') INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC', 'ENCUPDDEL');

EXEC sp_executesql N'
INSERT INTO fac.ModePaiement (Code, Libelle, EstActif, TypeMode, EstRemisVisible) VALUES
    (''L22CH'', ''Chèque (banc 22)'', 0, ''CH'', 1),
    (''RL22CH'', ''Rejet chèque (banc 22)'', 0, ''REG'', 0),
    (''L22ES'', ''Espèces (banc 22)'', 0, ''ES'', 1);
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Statut, EstComptePc, EstCompteWeb) VALUES
    (2260201, ''L22CLIA'', ''411L22CLIA'', ''GCOM ALPHA'', ''Anne'', ''D'', ''A'', 0, 0);
INSERT INTO jeu.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut) VALUES
    (2260201, ''12 rue des Encaissements'', ''Bâtiment B'', ''38000'', ''GRENOBLE'', 1);
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle, IdCompteEnCours) VALUES
    (2260301, DATEADD(DAY, -40, @aujourdhui), ''AFF GCOM 22'', NULL),
    (2260302, DATEADD(DAY, -40, @aujourdhui), ''AFF GCOM 22 VERROU'', (SELECT Id FROM soc.Compte WHERE CompteWindows = ''banc.ecrans''));
INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, NomPayeur, NumeroTitre, ModePaiement,
    NomBanque, DateComptabilisation, IdArrivee, NumeroRemise, Commentaire) VALUES
    (2260001, 120.00, DATEADD(HOUR, 9, @aujourdhui), ''PAYEUR G22A'', ''G22CH01'', ''L22CH'', ''BANQUE G22'', NULL, NULL, NULL, NULL),
    (2260002, 80.00, DATEADD(HOUR, 10, DATEADD(DAY, -10, @aujourdhui)), ''PAYEUR G22B'', ''G22CH02'', ''L22CH'', ''BANQUE G22'', NULL, 2260901, NULL, NULL),
    (2260003, -40.00, DATEADD(HOUR, 10, DATEADD(DAY, -5, @aujourdhui)), ''PAYEUR G22C'', ''G22RB03'', ''L12RBT'', NULL, NULL, NULL, NULL, NULL),
    (2260004, 25.00, DATEADD(HOUR, 10, DATEADD(DAY, -8, @aujourdhui)), ''PAYEUR G22D'', ''G22CH04'', ''L22CH'', ''BANQUE G22'', NULL, NULL, NULL, NULL),
    (2260005, 60.00, DATEADD(HOUR, 10, DATEADD(DAY, -12, @aujourdhui)), ''PAYEUR G22E'', NULL, ''L22ES'', NULL, NULL, NULL, NULL, ''especes au guichet''),
    (2260006, 15.00, DATEADD(HOUR, 11, @aujourdhui), ''PAYEUR G22F'', ''G22CH06'', ''L22CH'', NULL, NULL, NULL, NULL, NULL);
INSERT INTO jeu.Ventilation (Id, IdPayeur, IdEncaissement, IdAffaire, IdClient, Montant, DateVentilation) VALUES
    (2260101, NULL, 2260001, 2260301, 2260201, 120.00, DATEADD(HOUR, 9, @aujourdhui)),
    (2260102, NULL, 2260002, 2260301, 2260201, 50.00, DATEADD(DAY, -10, @aujourdhui)),
    (2260103, NULL, 2260002, 2260301, 2204203, 30.00, DATEADD(DAY, -10, @aujourdhui)),
    (2260104, NULL, 2260003, 2260301, 2260201, -40.00, DATEADD(DAY, -5, @aujourdhui)),
    (2260105, NULL, 2260004, 2260302, 2260201, 25.00, DATEADD(DAY, -8, @aujourdhui)),
    (2260106, NULL, 2260005, 2260301, 2260201, 60.00, DATEADD(DAY, -12, @aujourdhui)),
    (2260107, NULL, 2260006, NULL, 2260201, 15.00, DATEADD(HOUR, 11, @aujourdhui));
',
    N'@aujourdhui datetime', @aujourdhui;
-- NF525 (lot 22, SignatureNf525V2.cs) : le remboursement 2260003 est DÉJÀ signé par le service de RIG v2 -- son commentaire modifié ne le
-- remet pas dans la file (garde « SignatureV2 IS NULL OR = '' » de trg_AfterInsertEncaissement) ; jumeau : 2260001,
-- pas signé, qui y entre (PROC_GCOM.gestes, blocs 7 et 9).
EXEC sp_executesql N'UPDATE fac.Encaissement SET SignatureV2 = N''SIGNATURE-G22-2260003'' WHERE Id = 2260003';
-- L'ARBRE D'UNE AFFAIRE ET SES GESTES (lot 22, 09/12/2026 ; ArbreGestionCommerciale.cs, GestesGestionCommerciale.cs). Tout est daté de mars 2014
-- (aucun autre écran ne lit cette période ; aucun encaissement du jour, aucun mode neuf, aucun client neuf : les listes des autres jeux ne
-- changent pas). Identifiants 22600xx (encaissements), 22601xx (ventilations), 22603xx (affaires), 22604xx (demandes, code XGC22 qu'aucun
-- écran ne liste), 22605xx (articles). Client 2260201 (L22CLIA) ; client de destination d'un transfert : L22EAB (2272202, PROC_ETATAFFAIRE.sql).
--   2260303 : les demandes D22GC0001 (facture 26-GC22-01, 50,00, COMPTABILISÉE), D22GC0002 (facture 26-GC22-02, 30,00, non comptabilisée :
--             ses articles 2260502 et 2260505, ce dernier d'une autre demande), D22GC0003 (tarification non facturée : 12,00 + 6,00 -- sa
--             suppression), D22GC0004 (tarification « MAIS facturée » par 26-GC22-02 : sa suppression est refusée) ; les encaissements
--             2260007 (comptabilisé, une ventilation : son transfert), 2260009 (comptabilisé, deux ventilations : transfert refusé) et 2260011
--             (non remis, « déjà utilisé » par les factures de l'affaire : sa modification est refusée sans le droit ENCUPDEDU). Solde du client
--             2260201 : 10 + 10 + 5 - 50 - 30 = -55 (débiteur : le passage en profit est refusé).
--   2260304 : la facture 26-GC22-04 (20,00, comptabilisée) et le chèque 2260010 de 30,00 : solde +10 -- le passage en profit.
--   2260305 : la facture 26-GC22-05 (45,00, non comptabilisée) et le chèque 2260012 de 15,00 : solde -30 -- « Solder la facture » écrit 30,00.
--   2260306 : sans facture ; le chèque 2260008 de 40,00 (non remis) ventilé 25,00 sur 2260306 et 15,00 sur 2260301 -- la modification de ses
--             ventilations et de l'encaissement.

EXEC sp_executesql N'
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES
    (2260303, ''20140301'', ''AFF GCOM 22 FACTURES''), (2260304, ''20140301'', ''AFF GCOM 22 PROFIT''),
    (2260305, ''20140301'', ''AFF GCOM 22 SOLDE''), (2260306, ''20140301'', ''AFF GCOM 22 VENTIL'');
-- Lot 24 du plan-30d57fd7 : l''instance de l''affaire 2260302 (catégorie de rôle « QZ », chrono sur 4 chiffres) et l''édition de 26-GC22-01.
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES (''JRMDE'', 1994, ''ALC'', 4, ''QZ'', 4, 1);
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_ID_AFFRE, INSTN_NUM_ROLE, INSTN_NOM_COURANT) VALUES (2260951, 2260302, CONCAT(YEAR(GETDATE()), ''QZ0002''), ''GCOM INSTANCE'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, IdAffaire, IdArrivee, Nom) VALUES
    (2260401, ''D22GC0001'', ''V'', ''XGC22'', 2260303, 2260901, ''Dépôt GC 22 un''),
    (2260402, ''D22GC0002'', ''V'', ''XGC22'', 2260303, 2260901, ''Dépôt GC 22 deux''),
    (2260403, ''D22GC0003'', ''V'', ''XGC22'', 2260303, 2260901, ''Tarif GC 22''),
    (2260404, ''D22GC0004'', ''V'', ''XGC22'', 2260303, 2260901, ''Tarif GC 22 facturé ailleurs''),
    (2260405, ''D22GC0005'', ''V'', ''XGC22'', 2260304, 2260902, ''Dépôt GC 22 profit''),
    (2260406, ''D22GC0006'', ''V'', ''XGC22'', 2260305, 2260903, ''Dépôt GC 22 solde'');
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, MontantTtc, DateFacture, DateComptabilisation) VALUES
    (''26-GC22-01'', ''D22GC0001'', 2260201, 50.00, ''20140310'', ''20140320''),
    (''26-GC22-02'', ''D22GC0002'', 2260201, 30.00, ''20140311'', NULL),
    (''26-GC22-04'', ''D22GC0005'', 2260201, 20.00, ''20140312'', ''20140325''),
    (''26-GC22-05'', ''D22GC0006'', 2260201, 45.00, ''20140313'', NULL);
INSERT INTO jeu.LigneFacture (Id, IdAffaire, MontantTtc, IdClient, CodeArticle, PrixUnitaire, Quantite,
                                CreeLe, NumeroFacture, NumeroDemande) VALUES
    (2260501, 2260303, 50.00, 2260201, ''LIBRE'', 41.67, 1, ''20140310'', ''26-GC22-01'', ''D22GC0001''),
    (2260502, 2260303, 25.00, 2260201, ''LIBRE'', 20.83, 1, ''20140311'', ''26-GC22-02'', ''D22GC0002''),
    (2260503, 2260303, 12.00, 2260201, ''LIBRE'', 10.00, 1, ''20140312'', NULL, ''D22GC0003''),
    (2260504, 2260303, 6.00, 2260201, ''LIBRE'', 5.00, 1, ''20140312'', NULL, ''D22GC0003''),
    (2260505, 2260303, 5.00, 2260201, ''LIBRE'', 4.17, 1, ''20140309'', ''26-GC22-02'', ''D22GC0004''),
    (2260506, 2260304, 20.00, 2260201, ''LIBRE'', 16.67, 1, ''20140312'', ''26-GC22-04'', ''D22GC0005''),
    (2260507, 2260305, 45.00, 2260201, ''LIBRE'', 37.50, 1, ''20140313'', ''26-GC22-05'', ''D22GC0006'');
INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, NomPayeur, NumeroTitre, ModePaiement,
    NomBanque, DateComptabilisation, IdArrivee, NumeroRemise, Commentaire) VALUES
    (2260007, 10.00, ''20140313 10:00'', ''PAYEUR G22G'', ''G22CH07'', ''L22CH'', ''BANQUE G22'', ''20140331'', 2260901, NULL, NULL),
    (2260008, 40.00, ''20140318 10:00'', ''PAYEUR G22H'', ''G22CH08'', ''L22CH'', ''BANQUE G22'', NULL, 2260901, NULL, NULL),
    (2260009, 20.00, ''20140314 10:00'', ''PAYEUR G22I'', ''G22CH09'', ''L22CH'', ''BANQUE G22'', ''20140331'', 2260901, NULL, NULL),
    (2260010, 30.00, ''20140315 10:00'', ''PAYEUR G22J'', ''G22CH10'', ''L22CH'', ''BANQUE G22'', ''20140331'', 2260902, NULL, NULL),
    (2260011, 5.00, ''20140317 10:00'', ''PAYEUR G22K'', ''G22CH11'', ''L22CH'', ''BANQUE G22'', NULL, 2260901, NULL, NULL),
    (2260012, 15.00, ''20140316 10:00'', ''PAYEUR G22L'', ''G22CH12'', ''L22CH'', ''BANQUE G22'', ''20140331'', 2260903, NULL, NULL);
INSERT INTO jeu.Ventilation (Id, IdPayeur, IdEncaissement, IdAffaire, IdClient, Montant, DateVentilation) VALUES
    (2260110, NULL, 2260007, 2260303, 2260201, 10.00, ''20140313''),
    (2260111, NULL, 2260008, 2260306, 2260201, 25.00, ''20140318''),
    (2260114, NULL, 2260008, 2260301, 2260201, 15.00, ''20140318''),
    (2260112, NULL, 2260009, 2260303, 2260201, 10.00, ''20140314''),
    (2260113, NULL, 2260009, 2260306, 2260201, 10.00, ''20140314''),
    (2260115, NULL, 2260010, 2260304, 2260201, 30.00, ''20140315''),
    (2260118, NULL, 2260011, 2260303, 2260201, 5.00, ''20140317''),
    (2260117, NULL, 2260012, 2260305, 2260201, 15.00, ''20140316'');
';
-- L'avoir total et la refacturation (GestesGestionCommerciale.AvoirTotalAsync, RefacturerAsync) : l'affaire 2260307 et sa facture 26-GC22-06,
-- COMPTABILISÉE, de deux articles du catalogue du banc (26-2 « Certificat. » et 26-50, PROC_DCA.sql, actifs depuis 2025) : 2 x 1,03 + 5,05 HT, TVA
-- 20 % (1,42) -> 8,53. Le droit d'avoir EXPAVOIR (AvoirDeLaFacture :3326-3333), comme ENCUPDDEL plus haut, sur le rôle BANC.
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'EXPAVOIR')
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) VALUES ('EXPAVOIR', N'Avoir sur une facture (Expresso)', 'EXE', 1);
IF NOT EXISTS (SELECT 1 FROM soc.RoleFonction WHERE Role = 'BANC' AND Fonction = 'EXPAVOIR') INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC', 'EXPAVOIR');
EXEC sp_executesql N'
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES (2260307, ''20140301'', ''AFF GCOM 22 AVOIR'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, IdAffaire, IdArrivee, Nom) VALUES
    (2260407, ''D22GC0007'', ''V'', ''XGC22'', 2260307, 2260904, ''Dépôt GC 22 avoir'');
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, MontantTtc, DateFacture, DateComptabilisation) VALUES
    (''26-GC22-06'', ''D22GC0007'', 2260201, 8.53, ''20140314'', ''20140326'');
INSERT INTO jeu.LigneFacture (Id, IdAffaire, MontantTtc, IdClient, CodeArticle, PrixUnitaire, Quantite,
                                CreeLe, NumeroFacture, NumeroDemande, TauxTva, MontantInpi, MontantBodacc,
                                MontantAutre) VALUES
    (2260508, 2260307, 2.47, 2260201, ''26-2'', 1.03, 2, ''20140314'', ''26-GC22-06'', ''D22GC0007'', 20, 0, 0, 0),
    (2260509, 2260307, 6.06, 2260201, ''26-50'', 5.05, 1, ''20140314'', ''26-GC22-06'', ''D22GC0007'', 20, 0, 0, 0);
';
-- Les menus qui ouvrent l'éditeur de facture de RIG v2 (GestesGestionCommerciale : avoir partiel, nouvelle facture, modifier la tarification,
-- consulter la facture, duplicata ; lot 22, 10/12/2026), joués dans Apres/PROC_GCOM.gestes : l'affaire 2260308, la tarification NON facturée
-- D22GC0008 (un 26-2) et la facture COMPTABILISÉE 26-GC22-07 de D22GC0009 (arrivée 2260905) : 3 x 26-2 (1,03 HT, 3,71 TTC) + 1 x 26-50 (5,05 HT,
-- 6,06 TTC) = 8,14 HT, TVA 1,63, 9,77 TTC -- des articles du catalogue du banc (PROC_DCA.sql, actifs depuis 2025), sans ligne d'édition.
EXEC sp_executesql N'
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES (2260308, ''20140301'', ''AFF GCOM 22 EDITEUR'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, IdAffaire, IdArrivee, Nom) VALUES
    (2260408, ''D22GC0008'', ''V'', ''XGC22'', 2260308, 2260905, ''Tarif GC 22 éditeur''),
    (2260409, ''D22GC0009'', ''V'', ''XGC22'', 2260308, 2260905, ''Dépôt GC 22 éditeur'');
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, MontantTtc, MontantTva, DateFacture,
                        DateComptabilisation) VALUES
    (''26-GC22-07'', ''D22GC0009'', 2260201, 9.77, 1.63, ''20140315'', ''20140327'');
INSERT INTO jeu.LigneFacture (Id, IdAffaire, MontantTtc, IdClient, CodeArticle, PrixUnitaire, Quantite,
                                CreeLe, NumeroFacture, NumeroDemande, TauxTva, MontantInpi, MontantBodacc,
                                MontantAutre, Libelle) VALUES
    (2260510, 2260308, 1.24, 2260201, ''26-2'', 1.03, 1, ''20140315'', NULL, ''D22GC0008'', 20, 0, 0, 0, ''Certificat.''),
    (2260511, 2260308, 3.71, 2260201, ''26-2'', 1.03, 3, ''20140315'', ''26-GC22-07'', ''D22GC0009'', 20, 0, 0, 0, ''Certificat.''),
    (2260512, 2260308, 6.06, 2260201, ''26-50'', 5.05, 1, ''20140315'', ''26-GC22-07'', ''D22GC0009'', 20, 0, 0, 0, ''Dépôt des comptes annuels.'');
';
-- Lot 23 du plan-0b5d53ce (11/12/2026), les restes du lot 22 :
-- 1. LA TRACE NF525 DU REÇU (TracerJET "156", FrmGestionGene.frm:4399 -> SP_INSERT_JET) : soc.EvenementTechnique, le code 156 du catalogue soc.CodeEvenement (SOC-018).
-- 2. L'ENCAISSEMENT REPRIS (mode PV, FrmSaisieEncmtEvol.frm txtNumTitre_Validate :3562-3612) : le mode PV de RIG_DEV (« utilisable en saisie »,
--    type DIV) sous le libellé « Provision » que lui donne PROC_REMBANQ.sql (joué après, qui ne le recrée pas) ; trois provisions reprises
--    (fac.ProvisionReprise = ENCAISSEMENT_REPRIS, FAC-006) : L23PV001 en euros, L23PV002 en francs (655,957 F = 100,00 €), L23PV003 déjà consommée.
EXEC sp_executesql N'
INSERT INTO fac.ModePaiement (Code, Libelle, EstActif, TypeMode)
SELECT ''PV'', ''Provision'', 1, ''DIV'' WHERE NOT EXISTS (SELECT 1 FROM fac.ModePaiement WHERE Code = ''PV'');
';
INSERT INTO fac.ProvisionReprise (NumeroTitre, Libelle, Montant, NomDossier, NomBanque, Devise, DateProvision, EstConsommee) VALUES
    ('L23PV001', 'PROVISION REPRISE 1', 120.50, 'DOSSIER REPRIS L23  ', 'BANQUE REPRISE L23', 'EUR', NULL, 0),
    ('L23PV002', 'PROVISION REPRISE 2', 655.957, 'DOSSIER FRANCS L23', 'CREDIT FRANCS', 'FRF', NULL, 0),
    ('L23PV003', 'PROVISION REPRISE 3', 40, 'DOSSIER CONSOMME L23', NULL, 'EUR', '20240102', 1);
