-- Jeu de LecteurRejetsEncaissement et EcrivainRejetsEncaissement (« Rejets d'encaissement », PROC_REJET), lot 12 du plan-676a4b19.
-- Identifiants 22040xx (encaissements), 22041xx (ventilations), 22042xx (clients fac.ClientNomme), 22043xx (affaires), 22044xx (rejets).
-- Types : RIG_DEV (SSDT RigDatabase\dbo\Tables\ENCAISSEMENT.sql, VENTILATION.sql, ENCAISSEMENT_RECUS_REJETES.sql, MODE_PAIEMENT.sql,
-- INPI_REVERSEMENTS.sql) ; les tables ENCAISSEMENT, VENTILATION et MODE_PAIEMENT sont partagees avec PROC_RECHENC.sql et
-- PROC_REMBANQ.sql (meme forme, colonnes ajoutees NULLables). Les encaissements d'ici sont DATES DANS LE PASSE : ils n'entrent ni
-- dans « Encaissements » (le jour) ni dans « Remise en banque » (le jour) ; leurs modes ont un type que les autres n'ont pas (CH).

EXEC sp_executesql N'
INSERT INTO fac.ModePaiement (Code, Libelle, EstActif, TypeMode) VALUES
    (''L12CHQ'', ''Chèque (banc 12)'', 0, ''CH''),
    -- pas un cheque : son encaissement 2204004 n est pas liste, et son rejet est refuse
    (''L12ESPJ'', ''Espèces rejet (banc 12)'', 0, ''ES'');
-- Les clients : un actif (son adresse client pre-remplit le destinataire), un en sommeil (statut S), le client d attente
-- (compte 99999999) et le client des annulations (Client.cs:176-215).
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Type, Statut, Email, EstComptePc, EstCompteWeb) VALUES
    (2204201, ''L12CLIA'', ''411L12CLIA'', ''CLI REJET A'', ''C'', ''A'', ''cli.a@banc12.test'', 0, 0),
    (2204202, ''L12CLIS'', ''411L12CLIS'', ''CLI SOMMEIL'', ''C'', ''S'', NULL, 0, 0),
    (2204203, ''L12ATT'', ''99999999'', ''CLIENT ATTENTE BANC'', ''C'', ''A'', NULL, 0, 0),
    (2204204, ''L12ANN'', ''411L12ANN'', ''Client Divers Special ANNULATION'', ''D'', ''A'', NULL, 0, 0);
INSERT INTO jeu.ClientAdresse (IdClient, LigneAdresse, CodePostal, Localite, ParDefaut) VALUES (2204201, ''5 rue du Rejet'', ''69001'', ''LYON'', 1);
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle, IdCompteEnCours) VALUES
    (2204301, DATEADD(DAY, -40, @aujourdhui), ''AFF REJET 12'', NULL),
    -- tenue par un utilisateur : l encaissement qui y est ventile ne se supprime pas (MenuEncaissement.cs:255-259)
    (2204302, DATEADD(DAY, -40, @aujourdhui), ''AFF REJET 12 VERROU'', (SELECT Id FROM soc.Compte WHERE CompteWindows = ''banc.ecrans''));

INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, NomPayeur, NumeroTitre, ModePaiement,
    NomBanque, DateComptabilisation, IdArrivee, Guid) VALUES
    -- non comptabilise : le rejet le SUPPRIME avec sa ventilation (gestes, bloc 7)
    (2204001, 150.00, DATEADD(HOUR, 10, DATEADD(DAY, -10, @aujourdhui)), ''PAYEUR J12A'', ''J12CHQ01'', ''L12CHQ'', ''BANQUE J12'', NULL, NULL, NULL),
    -- comptabilise, deux ventilations dont une au client d attente : le rejet l ANNULE (gestes, bloc 8)
    (2204002, 80.00, DATEADD(HOUR, 10, DATEADD(DAY, -20, @aujourdhui)), ''PAYEUR J12B'', ''J12CHQ02'', ''L12CHQ'', ''BANQUE J12'', DATEADD(DAY, -15, @aujourdhui), 2204901, ''G12-0002''),
    -- ventile a un client en sommeil : liste, mais son rejet est refuse
    (2204003, 40.00, DATEADD(HOUR, 10, DATEADD(DAY, -5, @aujourdhui)), ''PAYEUR J12C'', ''J12CHQ03'', ''L12CHQ'', ''BANQUE J12'', NULL, NULL, NULL),
    -- ECARTE : pas un cheque -- jumeau retenu 2204003
    (2204004, 60.00, DATEADD(HOUR, 10, DATEADD(DAY, -7, @aujourdhui)), ''PAYEUR J12D'', ''J12ESP04'', ''L12ESPJ'', NULL, NULL, NULL, NULL),
    -- ventile a une affaire verrouillee : liste, mais son rejet est refuse
    (2204005, 25.00, DATEADD(HOUR, 10, DATEADD(DAY, -8, @aujourdhui)), ''PAYEUR J12E'', ''J12CHQ05'', ''L12CHQ'', ''BANQUE J12'', NULL, NULL, NULL),
    -- ECARTE : deja rejete (le rejet 2204401 au meme titre, meme date, meme montant) -- jumeau retenu 2204005
    (2204006, 90.00, DATEADD(HOUR, 10, DATEADD(DAY, -30, @aujourdhui)), ''PAYEUR J12F'', ''J12CHQ06'', ''L12CHQ'', ''BANQUE J12'', NULL, NULL, NULL);
INSERT INTO jeu.Ventilation (Id, IdPayeur, IdEncaissement, IdAffaire, IdClient, Montant, DateVentilation) VALUES
    (2204101, NULL, 2204001, 2204301, 2204201, 150.00, DATEADD(DAY, -10, @aujourdhui)),
    (2204102, NULL, 2204002, 2204301, 2204201, 50.00, DATEADD(DAY, -20, @aujourdhui)),
    (2204103, NULL, 2204002, 2204301, 2204203, 30.00, DATEADD(DAY, -20, @aujourdhui)),
    (2204104, NULL, 2204003, 2204301, 2204202, 40.00, DATEADD(DAY, -5, @aujourdhui)),
    (2204105, NULL, 2204005, 2204302, 2204201, 25.00, DATEADD(DAY, -8, @aujourdhui));
INSERT INTO jeu.EncaissementRejete (Id, Sens, NumeroTitre, CreeLe, DateEncaissement, Montant, Raison,
    NomPayeur) VALUES
    (2204401, ''Recu'', ''J12CHQ06'', DATEADD(DAY, -25, @aujourdhui), DATEADD(HOUR, 10, DATEADD(DAY, -30, @aujourdhui)), 90.00, ''Provision insuffisante'', ''PAYEUR J12F''),
    -- rejeté aujourd''hui, d''un chèque que la base n''a pas : il est de l''année en cours toute l''année, la liste d''ouverture n''est donc jamais vide, même en janvier
    (2204402, ''Recu'', ''J12CHQ07'', @aujourdhui, @aujourdhui, 35.00, ''Compte clôturé'', ''PAYEUR J12G'');
',
    N'@aujourdhui datetime', @aujourdhui;
