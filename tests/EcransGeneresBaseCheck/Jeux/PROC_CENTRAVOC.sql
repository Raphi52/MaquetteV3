-- Jeu de LecteurCentralisationAvocats et EcrivainCentralisationAvocats (« Centralisation des avocats », PROC_CENTRAVOC), lot 45 du plan-0b5d53ce
-- (11/12/2026). Source : FrmCentralisationCOmpteAvocat.frm (Form_Activate :905-993, cmdValPer_Click :764-857, cmdImprimer_Click :387-435,
-- cmdVisuPeriode_Click :863-903). Le paramétrage (GREFFE_PARAMETRE, soc.ParametreGreffe) : la centralisation active, le compte central 45450000 ;
-- les clients : CENTRAL45 (le compte central, groupe AV), AV45A et AV45B (deux avocats, groupe AV). Leurs factures, la provision du compte central, les
-- encaissements et le dernier solde validé (01/03/2020) sont écrits par PROC_TROPPERCU.sql (FACTURE, CLIENT_SOLDE... naissent après ce jeu).
IF NOT EXISTS (SELECT 1 FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_CENTRALISATION')
    INSERT INTO soc.ParametreGreffe (Colonne, Valeur, TypeV2) VALUES ('GRPAR_CENTRALISATION', CAST(CAST(1 AS bit) AS sql_variant), 'bit');
ELSE UPDATE soc.ParametreGreffe SET Valeur = CAST(CAST(1 AS bit) AS sql_variant) WHERE Colonne = 'GRPAR_CENTRALISATION';
IF NOT EXISTS (SELECT 1 FROM soc.ParametreGreffe WHERE Colonne = 'GRPAR_CENTRALISATION_COMPTE')
    INSERT INTO soc.ParametreGreffe (Colonne, Valeur, TypeV2) VALUES ('GRPAR_CENTRALISATION_COMPTE', CAST(CAST('45450000' AS varchar(15)) AS sql_variant), 'varchar');
ELSE UPDATE soc.ParametreGreffe SET Valeur = CAST(CAST('45450000' AS varchar(15)) AS sql_variant) WHERE Colonne = 'GRPAR_CENTRALISATION_COMPTE';
EXEC sp_executesql N'
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, Groupe, EstComptePc, EstCompteWeb) VALUES
    (2545241, ''CENTRAL45'', ''45450000'', ''CENTRALISATION AVOCATS 45'', NULL, ''PM'', ''C'', ''A'', ''AV'', 0, 0),
    (2545242, ''AV45A'', ''41145042'', ''ALPHA45'', ''Anne'', ''ME'', ''C'', ''A'', ''AV'', 0, 0),
    (2545243, ''AV45B'', ''41145043'', ''BETA45'', ''Bruno'', ''ME'', ''C'', ''A'', ''AV'', 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
',
    N'@aujourdhui datetime', @aujourdhui;
