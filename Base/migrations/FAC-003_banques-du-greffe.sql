-- FAC-003 : LES BANQUES DU GREFFE, LES MODES DE PAIEMENT, LE TARIF DU BODACC ET LES REGLAGES DE LA FACTURATION (lot 23 du plan-ed72ac5b, 31/12/2026 ; docs/reconstruction/modele-v3/modele-cible.md § 4.10).
-- apres: FAC-002, PCOL-017
--
--     fac.Banque               celles du greffe (BANQUE, Usage = Greffe) rejoignent celles des expertises, avec leur compte et leur journal
--     fac.ModePaiement         comment un client paie (MODE_PAIEMENT), et la banque qui recoit ce mode (MODE_PAIEMENT_BANQUE : une ligne par mode, donc une colonne)
--     fac.TarifBodacc          ce que coute une annonce au BODACC (CODE_TARIF_BODACC) ; une annonce parue garde le montant ecrit sur elle
--     fac.ModeleLettreCheque   les mises en page des lettres-cheques (CODE_LC_MODELE)
--     fac.ReglageFacturation   un reglage ou un arrete de la facturation, a partir d'une date (PARAMETRE_FACTURATION : les recapitulatifs de TVA y sont)
--
-- Les encaissements (v2.ENCAISSEMENT, lot 7) designent la banque du greffe par son numero de RIG v2 : elle le garde. Les banques des expertises l'avaient aussi (1 a 13, comme
-- celles du greffe) et rien ne les lit plus par lui : elles prennent un numero au-dela de 1000, leur IdV2 reste.
ALTER TABLE fac.Banque ADD
    NumeroCompte nvarchar(20) NULL,         -- le compte du plan comptable ; du texte, comme les comptes des taux de TVA
    CodeJournal nvarchar(20) NULL,
    EstPourLettreChequeNotification bit NOT NULL CONSTRAINT DF_Banque_EstPourLettreChequeNotification DEFAULT 0,
    EstPourLettreChequeFournisseur bit NOT NULL CONSTRAINT DF_Banque_EstPourLettreChequeFournisseur DEFAULT 0;

EXEC(N'
SET IDENTITY_INSERT fac.Banque ON;
INSERT INTO fac.Banque (Id, Usage, Code, Nom, LigneAdresse, SuiteAdresse, CodePostal, Localite, EstPourLettreCheque, CompteurLettreCheque, ModeleLettreCheque, EstParDefaut)
SELECT Id + 1000, Usage, Code, Nom, LigneAdresse, SuiteAdresse, CodePostal, Localite, EstPourLettreCheque, CompteurLettreCheque, ModeleLettreCheque, EstParDefaut FROM fac.Banque WHERE Usage = N''Expertise'' AND Id < 1000;
SET IDENTITY_INSERT fac.Banque OFF;
UPDATE pcol.OperationMesure SET IdBanque = IdBanque + 1000 WHERE IdBanque < 1000;
SELECT Id + 1000 AS Id, TableV2, IdV2 INTO #origine FROM fac.Banque WHERE Id < 1000 AND Usage = N''Expertise'';
DELETE FROM fac.Banque WHERE Id < 1000 AND Usage = N''Expertise'';
UPDATE b SET TableV2 = o.TableV2, IdV2 = o.IdV2 FROM fac.Banque AS b INNER JOIN #origine AS o ON o.Id = b.Id;
UPDATE imp.Correspondance SET IdV3 = IdV3 + 1000 WHERE TableV3 = N''fac.Banque'' AND TableV2 = N''BANQUE_EXPERTISE'' AND IdV3 < 1000;
');

CREATE TABLE fac.ModeleLettreCheque (
    Code nvarchar(60) NOT NULL CONSTRAINT PK_ModeleLettreCheque PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_ModeleLettreCheque_EstActif DEFAULT 1
);

CREATE TABLE fac.ModePaiement (
    Code nvarchar(8) NOT NULL CONSTRAINT PK_ModePaiement PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_ModePaiement_EstActif DEFAULT 1,
    TypeMode nvarchar(3) NOT NULL CONSTRAINT DF_ModePaiement_TypeMode DEFAULT N'CH',            -- CB, CH, DIV, ES, RBT (remboursement), REG (regularisation), VI
    EstRemisVisible bit NOT NULL CONSTRAINT DF_ModePaiement_EstRemisVisible DEFAULT 1,          -- le bordereau de remise montre ses encaissements un par un
    EstGroupe bit NOT NULL CONSTRAINT DF_ModePaiement_EstGroupe DEFAULT 1,                      -- un seul montant par jour au transfert en comptabilite
    IdBanque int NULL CONSTRAINT FK_ModePaiement_Banque REFERENCES fac.Banque (Id)
);
CREATE INDEX IX_ModePaiement_IdBanque ON fac.ModePaiement (IdBanque) WHERE IdBanque IS NOT NULL;

CREATE TABLE fac.TarifBodacc (
    Code nvarchar(1) NOT NULL CONSTRAINT PK_TarifBodacc PRIMARY KEY,
    Libelle nvarchar(200) NULL,
    LibelleAbrege nvarchar(50) NULL,
    LibelleEdition nvarchar(200) NULL,
    LibelleDeveloppe nvarchar(1000) NULL,
    Ordre int NULL,
    EstActif bit NOT NULL CONSTRAINT DF_TarifBodacc_EstActif DEFAULT 1,
    Montant decimal(19,4) NULL,
    MontantRectificatif decimal(19,4) NULL,
    Monnaie nvarchar(3) NULL
);

CREATE TABLE fac.ReglageFacturation (
    Id int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ReglageFacturation PRIMARY KEY,
    Code nvarchar(20) NOT NULL,             -- « T0120254 » : le quatrieme taux du recapitulatif de TVA de janvier 2025 ; T0120259 : ce mois est valide
    DateEffet date NULL,
    Libelle nvarchar(200) NULL,
    Valeur nvarchar(200) NULL,
    IdV2 int NULL
);
CREATE UNIQUE INDEX UX_ReglageFacturation_IdV2 ON fac.ReglageFacturation (IdV2) WHERE IdV2 IS NOT NULL;
CREATE INDEX IX_ReglageFacturation_Code ON fac.ReglageFacturation (Code, DateEffet);
