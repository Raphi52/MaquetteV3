-- Jeu de LecteurStatistiquesClientsDivers et EcrivainStatistiquesClientsDivers (« Statistiques des clients divers », PROC_CLIDIVSTATS), lot 45 du
-- plan-0b5d53ce (11/12/2026). Source : frmGestClienDivers.frm, onglets « Stats globales » et « Stats de création » (cmdRechStats_Click :2154-2459,
-- cmdFusionStats_Click :1683-1880, CmdCharger_Click :1417-1447) et « Export excel » (cmdExporter_Click :1504-1578). Identifiants 25456xx (clients et
-- adresses de base). Les factures et ventilations de DI45S07 à DI45S09 sont écrites par PROC_TROPPERCU.sql (leurs tables v2.* naissent dans des
-- jeux joués après celui-ci). Les noms commencent tous par STATQ (le texte des recherches) :
--   2545601 DI45S01  M. STATQCINQ Paul, actif, modifié le 02/11/2026, 12 rue Stat 45 38000 GRENOBLE -- DEUX liens vers la même adresse de base ;
--   2545602 DI45S02  M. STATQCINQ Paul, même nom, même adresse (une autre adresse de base, mêmes champs), modifié le 03/11/2026 ;
--   2545603 DI45S03  M. STATQCINQ Paul, idem, modifié le 04/11/2026 : DI45S01 à DI45S03 font un groupe de doublons de 4 lignes ;
--   2545606 DI45S06  M. STATQUNUTIL Marc, actif, modifié le 05/11/2026, aucune ligne ne le cite (inutilisé) ;
--   2545607 DI45S07  M. STATQUSAGE Marc, actif, modifié le 06/11/2026, une ventilation le cite (utilisé) ;
--   2545608 DI45S08  M. STATQDORT Leo, actif, modifié le 01/01/2019, une facture de 10 € et son encaissement de 10 € en 2019 (sans mouvement, soldé) ;
--   2545609 DI45S09  M. STATQDU Leo, actif, modifié le 01/01/2019, une facture de 10 € impayée (pas soldé) ;
--   2545610 DI45S10  MME STATQCREA Ana, EN SOMMEIL, modifié le 11/03/2019 par l'agent du banc ;
--   2545611 DI45S11  MME STATQCREB Eva, EN SOMMEIL, modifié le 11/03/2019 par l'agent du banc ;
--   2545612 DI45S12  MME STATQCREC Ida, EN SOMMEIL, modifié le 12/03/2019 par l'agent du banc, SANS adresse de base (CmdCharger ne le compte pas).
EXEC sp_executesql N'
SET IDENTITY_INSERT rec.Adresse ON;
INSERT INTO rec.Adresse (Id, NumeroVoie, NomVoie, CodePostal, Localite, Pays, EtatInfo) VALUES
    (2545601, ''12'', ''rue Stat 45'', ''38000'', ''GRENOBLE'', ''FRA'', ''1''),
    (2545602, ''12'', ''rue Stat 45'', ''38000'', ''GRENOBLE'', ''FRA'', ''1''),
    (2545603, ''12'', ''rue Stat 45'', ''38000'', ''GRENOBLE'', ''FRA'', ''1''),
    (2545606, ''3'', ''rue Seule 45'', ''69001'', ''LYON'', ''FRA'', ''1''),
    (2545607, ''4'', ''rue Seule 45'', ''69001'', ''LYON'', ''FRA'', ''1''),
    (2545608, ''5'', ''rue Dort 45'', ''13001'', ''MARSEILLE'', ''FRA'', ''1''),
    (2545609, ''6'', ''rue Dort 45'', ''13001'', ''MARSEILLE'', ''FRA'', ''1''),
    (2545610, ''7'', ''rue Crea 45'', ''59000'', ''LILLE'', ''FRA'', ''1''),
    (2545611, ''8'', ''rue Crea 45'', ''59000'', ''LILLE'', ''FRA'', ''1'');
SET IDENTITY_INSERT rec.Adresse OFF;
DECLARE @agent int = (SELECT Id FROM soc.Compte WHERE CompteWindows = ''banc.ecrans'');
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Prenom, Civilite, Type, Statut, EstComptePc, EstCompteWeb, DateDerniereModification, IdCompteRattachement, Email) VALUES
    (2545601, ''DI45S01'', ''41100100'', ''STATQCINQ'', ''Paul'', ''M.'', ''D'', ''A'', 0, 0, ''2026-11-02T10:00:00'', NULL, ''paul@stat45.example''),
    (2545602, ''DI45S02'', ''41100100'', ''STATQCINQ'', ''Paul'', ''M.'', ''D'', ''A'', 0, 0, ''2026-11-03T10:00:00'', NULL, NULL),
    (2545603, ''DI45S03'', ''41100100'', ''STATQCINQ'', ''Paul'', ''M.'', ''D'', ''A'', 0, 0, ''2026-11-04T10:00:00'', NULL, NULL),
    (2545606, ''DI45S06'', ''41100100'', ''STATQUNUTIL'', ''Marc'', ''M.'', ''D'', ''A'', 0, 0, ''2026-11-05T10:00:00'', NULL, NULL),
    (2545607, ''DI45S07'', ''41100100'', ''STATQUSAGE'', ''Marc'', ''M.'', ''D'', ''A'', 0, 0, ''2026-11-06T10:00:00'', NULL, NULL),
    (2545608, ''DI45S08'', ''41100100'', ''STATQDORT'', ''Leo'', ''M.'', ''D'', ''A'', 0, 0, ''2019-01-01T10:00:00'', NULL, NULL),
    (2545609, ''DI45S09'', ''41100100'', ''STATQDU'', ''Leo'', ''M.'', ''D'', ''A'', 0, 0, ''2019-01-01T11:00:00'', NULL, NULL),
    (2545610, ''DI45S10'', ''41100100'', ''STATQCREA'', ''Ana'', ''MME'', ''D'', ''S'', 0, 0, ''2019-03-11T10:00:00'', @agent, NULL),
    (2545611, ''DI45S11'', ''41100100'', ''STATQCREB'', ''Eva'', ''MME'', ''D'', ''S'', 0, 0, ''2019-03-11T11:00:00'', @agent, NULL),
    (2545612, ''DI45S12'', ''41100100'', ''STATQCREC'', ''Ida'', ''MME'', ''D'', ''S'', 0, 0, ''2019-03-12T09:00:00'', @agent, NULL);
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, TypeAdresse, IdAdresse) VALUES
    (2545601, ''12 rue Stat 45'', NULL, ''38000'', ''GRENOBLE'', 1, ''P'', 2545601),
    (2545601, ''12 rue Stat 45'', NULL, ''38000'', ''GRENOBLE'', 0, ''P'', 2545601),
    (2545602, ''12 rue Stat 45'', NULL, ''38000'', ''GRENOBLE'', 1, ''P'', 2545602),
    (2545603, ''12 rue Stat 45'', NULL, ''38000'', ''GRENOBLE'', 1, ''P'', 2545603),
    (2545606, ''3 rue Seule 45'', NULL, ''69001'', ''LYON'', 1, ''P'', 2545606),
    (2545607, ''4 rue Seule 45'', NULL, ''69001'', ''LYON'', 1, ''P'', 2545607),
    (2545608, ''5 rue Dort 45'', NULL, ''13001'', ''MARSEILLE'', 1, ''P'', 2545608),
    (2545609, ''6 rue Dort 45'', NULL, ''13001'', ''MARSEILLE'', 1, ''P'', 2545609),
    (2545610, ''7 rue Crea 45'', NULL, ''59000'', ''LILLE'', 1, ''P'', 2545610),
    (2545611, ''8 rue Crea 45'', NULL, ''59000'', ''LILLE'', 1, ''P'', 2545611),
    (2545612, ''9 rue Crea 45'', NULL, ''59000'', ''LILLE'', 1, ''P'', NULL);
',
    N'@aujourdhui datetime', @aujourdhui;
