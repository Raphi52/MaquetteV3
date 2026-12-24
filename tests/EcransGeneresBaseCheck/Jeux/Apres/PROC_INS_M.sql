-- La table DEMANDE reduite des jeux n'a pas ces deux colonnes de RIG v2, que la validation d'un lot ecrit (EdiImValidation.sql) :
-- posees ici, juste avant les gestes de PROC_INS_M, pour ne rien changer aux jeux joues avant.
IF COL_LENGTH('v2.DEMANDE', 'DMND_ETAT_PROSS') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ETAT_PROSS varchar(4) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_INHIBEE') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_INHIBEE bit NULL;
-- L'article de la saisie en masse d'un credit-bail ou d'une location (EDI_IM_TARIF : 24-PNLM), a sa version de la date de travail.
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR)
SELECT 1101801, '26-PNLM', 'Inscription de crédit-bail ou de location (banc)', 4.86, 'PR', '20250101', 'A', '26-PNLM', 2300191
WHERE NOT EXISTS (SELECT 1 FROM v2.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = '26-PNLM');
-- Le motif du non-inscrit cree par « Nouvelle entreprise » (TYPE_NON_INSCRIT de RIG v2 : « transfert inscription »).
IF NOT EXISTS (SELECT 1 FROM rcs.MotifNonInscrit WHERE Code = N'TRIN') INSERT INTO rcs.MotifNonInscrit (Code, Libelle) VALUES (N'TRIN', N'transfert inscription');
