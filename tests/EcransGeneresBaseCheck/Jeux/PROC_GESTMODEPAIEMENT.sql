-- Jeu de LecteurModesPaiement / EcrivainModesPaiement (« Modes de paiement », PROC_GESTMODEPAIEMENT), lot 15 du plan-676a4b19.
-- Codes « L15.. » (modes), banques 25001xx, encaissement 25002xx. Ce qui est retenu ou ecarte, et pourquoi : .attendu, .recherches,
-- .gestes.
-- Types : ceux de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de SQL-DEV\DEV, lu le 27/11/2026 : MODE_PAIEMENT, MODE_PAIEMENT_BANQUE, BANQUE,
-- ENCAISSEMENT ; defauts de RIG_DEV : UTILISABLE_SAISIE 0, GROUPE 1, REMIS_VISIBLE 1, TYPE 'CH'). Ce jeu est joue AVANT ceux qui creent
-- MODE_PAIEMENT et ENCAISSEMENT (PROC_JCAISSE, PROC_RECHENC, PROC_VLETTRAGE) : ENCAISSEMENT recoit la definition exacte de
-- PROC_JCAISSE.sql et PROC_RECHENC.sql (rien ne change pour eux) ; MODE_PAIEMENT ses colonnes de RIG_DEV, et des DEFAULT de banc sur
-- les colonnes NOT NULL que RIG_DEV laisse sans defaut (ISO, synonyme, date et auteur de creation) : PROC_JCAISSE et PROC_RECHENC y
-- inserent sans elles (leurs modes CH, ES, CB, VI, RBT, CHQ, VIR entrent donc dans cette liste : .attendu).
-- Deja creee par un jeu joue avant celui-ci (PROC_EDCHQEMIS.sql, lot 12 : valeur et libelle seuls) : ses autres colonnes, memes types et
-- memes DEFAULT de banc (une colonne NOT NULL ajoutee prend son DEFAULT sur les lignes deja la).
IF OBJECT_ID(N'v2.ENCAISSEMENT') IS NULL
    CREATE TABLE v2.ENCAISSEMENT (ENCMT_ID_ENCMT int NOT NULL PRIMARY KEY, ENCMT_MONTANT money NOT NULL, ENCMT_DATE_ENCAISSEMENT datetime NOT NULL,
        ENCMT_DESIGNATION_PAYEUR varchar(100) NULL, ENCMT_NUMERO_TITRE varchar(32) NULL, ENCMT_MODE_PAIEMENT varchar(8) NULL,
        ENCMT_DESIGNATION_BANQUE varchar(100) NULL, ENCMT_DATE_COMPTABILISATION datetime NULL, ENCMT_ID_UTLST int NULL,
        ENCMT_REMIS int NULL, ENCMT_COMMENTAIRE varchar(255) NULL);

-- Les lignes, dans un lot compile APRES l'ajout des colonnes ci-dessus (SQL Server resout les colonnes d'une table existante a la
-- compilation du lot entier : sans EXEC, « Invalid column name » quand PROC_EDCHQEMIS a cree MODE_PAIEMENT avant ce jeu).
EXEC sp_executesql N'
SET IDENTITY_INSERT fac.Banque ON;
INSERT INTO fac.Banque (Id, Code, Nom, Usage) VALUES (2500101, ''L15LCL'', ''BANQUE BANC LCL'', ''Greffe''), (2500102, ''L15CIC'', ''BANQUE BANC CIC'', ''Greffe'');
SET IDENTITY_INSERT fac.Banque OFF;
INSERT INTO fac.ModePaiement (Code, Libelle, EstActif, EstGroupe, EstRemisVisible, TypeMode) VALUES
    -- actif, banque associee, libelle de 6 caracteres et plus : « Enregistré » ; un encaissement le porte (ci-dessous) : sa suppression
    -- et le changement de son type sont refuses
    (''L15CH'', ''Chèque banc'', 1, 1, 1, ''CH''),
    -- banque requise mais absente : « Banque à associer » -- jumeau : L15CH (banque associee)
    (''L15CB'', ''Carte banc'', 1, 1, 1, ''CB''),
    -- code REG : sans banque (OPE_MODEPAIEMENTDETAIL.cs:70), « Enregistré » sans lien -- jumeau : L15CB (meme absence, banque requise)
    (''REG'', ''Régularisation banc'', 1, 1, 1, ''REG''),
    -- libelle de 5 caracteres : « À compléter » (ControlsValidation, :299) -- jumeau : L15CB (10 caracteres)
    (''L15ES'', ''Espèc'', 1, 1, 1, ''ES''),
    -- inactif : groupe « Inactifs » -- jumeau : L15CH (actif)
    (''L15VI'', ''Virement banc'', 0, 0, 1, ''VI'');
UPDATE fac.ModePaiement SET IdBanque = 2500101 WHERE Code = ''L15CH''; UPDATE fac.ModePaiement SET IdBanque = 2500102 WHERE Code = ''L15ES''; UPDATE fac.ModePaiement SET IdBanque = 2500101 WHERE Code = ''L15VI'';
-- l''encaissement qui porte L15CH, date fixe de 2019 (aucun autre ecran ne le lit : la caisse et les encaissements lisent le jour du
-- banc ou leurs periodes de 2024 et 2025)
INSERT INTO v2.ENCAISSEMENT (ENCMT_ID_ENCMT, ENCMT_MONTANT, ENCMT_DATE_ENCAISSEMENT, ENCMT_MODE_PAIEMENT) VALUES (2500201, 15, ''20190115'', ''L15CH'');
';
-- La categorie « GPAIEMENT » (rcs.TypeDemande par sa Reference, Metier.CategorieId, Divers\Metier.cs:116-140) : les demandes d'un mode de
-- paiement la recoivent (Demande.CreateDemande, Demande.cs:491) ; « ARTICLE » et « PARAMEXPRESSO » n'ont pas de type ici : leurs demandes
-- restent sans categorie, comme RIG v2 sans CATEGORIE de ce code (jumeau, Jeux/Apres/PROC_ARTICLE.gestes).
SET IDENTITY_INSERT rcs.TypeDemande ON;
INSERT INTO rcs.TypeDemande (Id, Reference, Niveau, LibelleEcran, EstRegistreArrivee)
SELECT 2500901, 'GPAIEMENT', 3, 'Modes de paiement banc lot 15', 0 WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeDemande WHERE Reference = 'GPAIEMENT');
SET IDENTITY_INSERT rcs.TypeDemande OFF;
-- L'utilisateur RIG v2 d'une demande (IdCompte int NULL de RIG_DEV, que Demande.MajUtilisateur pose, Demande.cs:594-609) : la table des
-- demandes du banc ne l'a pas ; ajoutee ici (nullable : les autres jeux inserent sans elle).
