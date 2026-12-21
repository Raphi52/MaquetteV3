-- ============================================================================================
-- COUPURE DE LA BASE V2 CÔTÉ V3 : retirer le pont de numérotation de la base V3 d'un greffe dont la base V2
-- est coupée (lot 2 du plan-e7d4ca9f, passe 4 ; 2026-12-21).
--
--   cd Base\v2
--   sqlcmd -S <instance> -E -f 65001 -b -i coupure.sql -v BaseV2=RIG_AMIENS BaseV3=RIGV3_AMIENS CodeGreffe=8002
--
-- Pourquoi : bascule.sql pose dans la base V3 le pont de pont-v3.sql -- deux déclencheurs (num.TR_Compteur_RecopieV2,
-- num.TR_NumeroRendu_RecopieV2) qui recopient chaque numéro dans NUMERO_METIER de la V2, DANS la transaction de
-- l'attribution (NUM-006 CA01), par le synonyme num.NumeroMetierV2 et la vue num.EcartsV2. Rien d'autre ne les retire
-- que retour.sql (qui rend la numérotation à la V2) : fin-de-beta.sql ne touche que la base V2. Base V2 hors ligne ou
-- supprimée, chaque attribution de la V3 lève donc une erreur et s'annule (mesuré au banc NumerotationV2Check,
-- section « coupure ») : plus aucun numéro, donc plus aucun acte.
--
-- Ordre du jour J : 1. la base V2 est mise hors ligne (ou supprimée) ; 2. ce script, aussitôt. Entre les deux, la
-- V3 refuse de numéroter (l'erreur annule tout, aucun numéro n'est perdu ni doublé). Le script REFUSE (51024) tant
-- que la base V2 est en ligne : retirer le pont d'une V2 vivante laisserait NUMERO_METIER en retard sur la V3, et la
-- V2 relirait des compteurs faux. Rejoué après coup, il ne fait rien et le dit.
-- 3. Annonces BODACC (décision utilisateur du 21/12/2026, lot 2) : à la coupure, et pas avant, la V3 les envoie.
-- Régler Echanges:Bodacc:Greffes=* (avec Echanges:DossierSortie) dans la configuration du serveur V3 et arrêter
-- l'envoi BODACC du programme de RIG v2. Avant la coupure, ce réglage reste vide : le programme V2 lit les mêmes
-- annonces le même soir, elles partiraient deux fois à la DILA.
-- ============================================================================================
:on error exit
SET XACT_ABORT ON;
SET NOCOUNT ON;
GO

-- Lu en UTF-8, sinon ses messages seraient écrits abîmés (sqlcmd -f 65001 ; voir bascule.sql).
IF UNICODE(N'é') <> 233
    THROW 51022, N'Refusé : le script n''a pas été lu en UTF-8 ; relancer sqlcmd avec -f 65001.', 1;
GO

-- 1. La base V2 est-elle coupée ? Absente (DB_ID nul) ou hors ligne : oui. En ligne, même en lecture seule : non.
IF DATABASEPROPERTYEX(N'$(BaseV2)', 'Status') = 'ONLINE'
    THROW 51024, N'Coupure refusée : la base V2 $(BaseV2) est encore en ligne. Mettre d''abord la base V2 hors ligne (ALTER DATABASE [$(BaseV2)] SET OFFLINE), puis rejouer ce script : tant qu''elle vit, la V3 doit y recopier ses numéros (NUM-006).', 1;
GO

-- 2. Côté V3, dans une transaction : les déclencheurs, la vue et le synonyme du pont.
USE [$(BaseV3)];
IF OBJECT_ID(N'num.Compteur', N'U') IS NULL
    THROW 51024, N'Coupure refusée : $(BaseV3) n''est pas une base V3 (pas de num.Compteur).', 1;
GO
BEGIN TRANSACTION;
DECLARE @Retires int = 0;
IF OBJECT_ID(N'num.TR_Compteur_RecopieV2', N'TR') IS NOT NULL BEGIN DROP TRIGGER num.TR_Compteur_RecopieV2; SET @Retires += 1; END;
IF OBJECT_ID(N'num.TR_NumeroRendu_RecopieV2', N'TR') IS NOT NULL BEGIN DROP TRIGGER num.TR_NumeroRendu_RecopieV2; SET @Retires += 1; END;
IF OBJECT_ID(N'num.EcartsV2', N'V') IS NOT NULL BEGIN DROP VIEW num.EcartsV2; SET @Retires += 1; END;
IF OBJECT_ID(N'num.NumeroMetierV2', N'SN') IS NOT NULL BEGIN DROP SYNONYM num.NumeroMetierV2; SET @Retires += 1; END;
COMMIT TRANSACTION;
IF @Retires = 0
    PRINT N'Coupure : $(BaseV3) n''a pas (ou plus) de pont vers la V2 ; rien à faire.';
ELSE
    PRINT CONCAT(N'Coupure faite : ', @Retires, N' objet(s) du pont vers $(BaseV2) retiré(s) de $(BaseV3) ; le greffe $(CodeGreffe) numérote sans la base V2.');
GO
