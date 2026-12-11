
-- ============================================================ LES FRAIS D'UN REFUS ET D'UNE RECLAMATION DU DBE (lot 47 du plan-0b5d53ce, 11/12/2026)
-- FacturationV2.ArticlesDasbenAsync (PROC_DASBEN.cs:856-915) : les reglages de RIG_DEV (lus le 11/12/2026 sur la copie de dev et la copie
-- locale de RIG_DEV) DASBEN_TARIFS_REFUS 18-DASBENRET et DASBEN_TARIFS_RECLAM 18-DASBENREC, dont le banc n'a pas les articles (le refus au
-- champ de Jeux/Apres/PROC_DASBEN.gestes bloc 1 ; le bloc 2 nomme un titre du banc). Un refus DBE non facture en lettre simple sur ZETA
-- (2601006, PROC_DCA.sql, joue apres : aucun .sql ne depend de cet ordre), de la demande supprimee 1510223 : ses articles sont ceux du
-- reglage (ArticlesDASBEN, ReclamationRefusAFacturer.cs:209-237), pas ceux du DCA -- Jeux/Apres/PROC_DASBEN.gestes bloc 3.
EXEC sp_executesql N'
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT c, ''Banc EcransGeneresBase lot 47 (plan-0b5d53ce)'', v FROM (VALUES (''DASBEN_TARIFS_REFUS'', ''18-DASBENRET''), (''DASBEN_TARIFS_RECLAM'', ''18-DASBENREC'')) AS r (c, v)
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.c);';
SET IDENTITY_INSERT v2.RECLAMATION_REFUS_A_FACTURER ON;
INSERT INTO v2.RECLAMATION_REFUS_A_FACTURER (RRAFA_ID_RRAFA, RRAFA_DATE_CREATION, RRAFA_ID_DSRCS, RRAFA_ID_DMND, RRAFA_ID_EXRCC, RRAFA_CODE_PROSS,
    RRAFA_CODE_ETAT, RRAFA_NUMERO_FACTURE, RRAFA_ID_NINSC, RRAFA_MODE_ENVOI) VALUES
    (1510291, '20261110', 2601006, 1510223, NULL, 'DASBEN', 'O', NULL, NULL, 'LS');
SET IDENTITY_INSERT v2.RECLAMATION_REFUS_A_FACTURER OFF;
