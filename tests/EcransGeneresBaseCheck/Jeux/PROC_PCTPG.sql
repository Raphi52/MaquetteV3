-- Jeu du LOT 24 du plan-0b5d53ce : « PC demandées au Trésor » (PROC_PCTPG, frmPCTPG.frm). Il REPREND les comptes PC, factures et ventilations
-- de PROC_PCORDTRESOR.sql (joué avant : les demandes de 26RJ7401 à 26RJ7403 à J-10, la ventilation de 26RJ7404 à J-500) et ajoute une demande
-- datée à la seconde, comme celle que « Valider la demande » des ordonnances pose (DateDemandeTresor = l'instant) : le compte 26RJ7407 a une
-- facture TPG de 15,00 (24-PCM-007) et sa ventilation TPG de 15,00, demandées au Trésor à J-30 10:15:00. L'encaissement est daté de J-400 : hors
-- de la période de la liste des encaissements PC (du 1er janvier à aujourd'hui) ; payée, la facture n'entre ni dans la grille de la provision
-- multi-compte (restant dû nul) ni, demandée, dans la liste du Trésor. Sa ventilation est sur l'affaire 2470401 (pas « VENTILATION du mandataire »).
-- Le code affaire POP4, défaut d'ORDOTPG_CODE_AFFAIRE (frmOrdonnanceTresor) que l'ordonnance d'Apres/PROC_PCORDTRESOR.gestes prend : RIG v2 ne
-- supprime l'ordonnance d'une demande que si son code affaire est dans CODE_AFFAIRE (m_supprimerInstance :1172-1185, INNER JOIN CODE_AFFAIRE ;
-- sinon « If strRoleComplet = "" Then Exit Sub ») -- type de rôle JROP, celui que la V3 prend par défaut. RIG_DEV porte OPTRESPC (lu le 10/12/2026
-- dans la copie rigv3_rep_RIGDEV_20261204_110028 : 2026OP01716, enrôlée le 06/10/2026).

EXEC sp_executesql N'
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, IdClient, IdPayeur, MontantTtc, DateFacture, DateDemandeTresor,
        DateComptabilisation) VALUES
    (''24-PCM-007'', ''24PC0000797'', 2470007, 2400206, 15.00, DATEADD(DAY, -40, @aujourdhui), DATEADD(MINUTE, 615, DATEADD(DAY, -30, @aujourdhui)),
     DATEADD(DAY, -35, @aujourdhui));
INSERT INTO jeu.Encaissement (Id, Montant, DateEncaissement, NomPayeur, NumeroTitre, ModePaiement,
        DateComptabilisation) VALUES
    (2470503, 15.00, DATEADD(DAY, -400, @aujourdhui), ''TRESOR BANC'', ''L24T07'', ''L15CH'', DATEADD(DAY, -400, @aujourdhui));
INSERT INTO jeu.Ventilation (Id, IdPayeur, IdEncaissement, IdAffaire, IdClient, Montant, DateVentilation, DateDemandeTresor) VALUES
    (2470603, 2400206, 2470503, 2470401, 2470007, 15.00, DATEADD(DAY, -400, @aujourdhui), DATEADD(MINUTE, 615, DATEADD(DAY, -30, @aujourdhui)));
IF NOT EXISTS (SELECT 1 FROM jeu.TypeAffaireV2 WHERE R_CODEAFFAIR_VALEUR = ''POP4'')
    INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE)
    VALUES (''POP4'', ''Ordonnance au Trésor du banc'', ''JROP'', ''RP'');',
    N'@aujourdhui datetime', @aujourdhui;
-- Lot 24 du plan-30d57fd7 : le tiers payeur verrouillé (PROC_PAYEURAFFECT.gestes) ; la PC 2470102 est dans une demande transmise, 2470107 dans une demande annulée (jumeau).
SET IDENTITY_INSERT fac.DemandeTresor ON;
INSERT INTO fac.DemandeTresor (Id, NumeroDemande, Etat, ValideeLe) VALUES (2470801, '26TPG000801', 'T', '20260601'), (2470802, '26TPG000802', 'A', '20260601');
SET IDENTITY_INSERT fac.DemandeTresor OFF;
INSERT INTO fac.LigneDemandeTresor (IdDemandeTresor, IdProcedure, TotalDemande) VALUES (2470801, 2470102, 50), (2470802, 2470107, 15);
-- Lot 25 du plan-30d57fd7 : le mandataire en mission sans lequel une PC n'est pas proposée à une demande (PROC_ORDOTPG.recherches) ; 2470106, créditrice, ne l'est pas non plus avec lui.
EXEC (N'INSERT INTO jeu.MandataireDesigneV2 (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION) VALUES
    (2470851, 2400361, 2470104, 1, ''LIQ'', 0), (2470852, 2400361, 2470105, 1, ''LIQ'', 1), (2470853, 2400361, 2470106, 1, ''MDJ'', 0);');
