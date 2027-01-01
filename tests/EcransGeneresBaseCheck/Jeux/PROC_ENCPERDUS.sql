-- Jeu de LecteurChequesPerdus et EcrivainChequesPerdus (« Chèques émis perdus », PROC_ENCPERDUS), lot 22 du plan-0b5d53ce (09/12/2026).
-- Identifiants 22670xx (chèques perdus), 22671xx (clients fac.ClientNomme), 22672xx (affaires), 22673xx (banque), 22674xx (fournisseur et ligne
-- d'écriture). Types : RIG_DEV (ENCAISSEMENT_EMIS_RATES : Id identité, titre varchar(32), montant money, motif varchar(150)).
--   2267001 du jour à 0 h, client 2267101 et affaire 2267201 : Validee « Enregistré » ;
--   2267002 du jour à 1 h, sans client (celui de 196 des 200 lignes de la copie de RIG_DEV n'existe plus : l'import le retire) : AFaire « Sans client » ;
--   2267003 du jour à 2 h, une lettre-chèque de fournisseur (sans affaire, ligne d'écriture 2267401 du fournisseur 2267402) : EnCours ;
-- ECARTE de la liste à l'ouverture (du 1er janvier à aujourd'hui, frmEncRemisRates.frm:269-270) : 2267004, il y a un an (l'année d'avant) --
-- jumeau retenu 2267001 (du jour) ; la recherche par son numéro de titre le retrouve (PROC_ENCPERDUS.recherches).

EXEC sp_executesql N'
SET IDENTITY_INSERT fac.Banque ON;
INSERT INTO fac.Banque (Id, Code, Nom, Usage) VALUES (2267301, ''L22PERD'', ''BANQUE PERTES 22'', ''Greffe'');
SET IDENTITY_INSERT fac.Banque OFF;
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES (2267201, DATEADD(DAY, -60, @aujourdhui), ''AFF PERDUS 22'');
INSERT INTO jeu.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Type, Statut, EstComptePc, EstCompteWeb) VALUES
    (2267101, ''L22PER1'', ''411L22PER1'', ''PERDU ALPHA'', ''Paul'', ''D'', ''A'', 0, 0);
SET IDENTITY_INSERT fac.Fournisseur ON;
INSERT INTO fac.Fournisseur (Id, Code, Designation) VALUES (2267402, ''L22PERD'', ''FOURNISSEUR PERDU 22'');
SET IDENTITY_INSERT fac.Fournisseur OFF;
INSERT INTO fac.Compte (Code, EstActif) VALUES (''40100000'', 0);
INSERT INTO fac.JournalComptable (Code, EstActif) VALUES (''L22SANS'', 0);
SET IDENTITY_INSERT fac.LigneEcriture ON;
INSERT INTO fac.LigneEcriture (Id, NumeroCompte, IdFournisseur, CodeExercice, CodeJournal, NumeroPiece, DateComptable, CreeLe, ModifieLe) VALUES (2267401, ''40100000'', 2267402, ''L23EC'', ''L22SANS'', 1, ''20110101'', ''20110101'', ''20110101'');
SET IDENTITY_INSERT fac.LigneEcriture OFF;
INSERT INTO jeu.EncaissementRejete (Id, Sens, NumeroTitre, CreeLe, Montant, Raison, IdClient,
    IdAffaire, IdBanque, IdEcriture) VALUES
    (2267001, ''Emis'', ''7806901'', @aujourdhui, 38.87, ''Problème lors de l''''impression (Lettres chèques des trop perçus)'',
        2267101, 2267201, 2267301, NULL),
    (2267002, ''Emis'', ''7806902'', DATEADD(HOUR, 1, @aujourdhui), 12.40, ''Chèque déchiré'', NULL, 2267201, 2267301, NULL),
    (2267003, ''Emis'', ''0045903'', DATEADD(HOUR, 2, @aujourdhui), 420.00, ''Problème lors de l''''impression (Lettres chèques des fournisseurs)'',
        NULL, NULL, 2267301, 2267401),
    (2267004, ''Emis'', ''7806904'', DATEADD(YEAR, -1, @aujourdhui), 7.72, ''Erreur de montant'', 2267101, 2267201, 2267301, NULL);
',
    N'@aujourdhui datetime', @aujourdhui;
