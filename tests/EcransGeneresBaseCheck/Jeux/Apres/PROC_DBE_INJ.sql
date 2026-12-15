-- Jeu Apres de « Injonctions bénéficiaires » (PROC_DBE_INJ), pose JUSTE AVANT Jeux/Apres/PROC_DBE_INJ.gestes (Program.cs, lot 49 du
-- plan-0b5d53ce, 12/12/2026) : le JUMEAU « Tarifer » de l'injonction facturee (Jeux/Apres/PROC_DCA_INJ.sql). SDBE est reglee en T (comme
-- dans RIG_DEV, PROC_DBE_INJ.sql) : ses frais sont TARIFES, sans facture (PROC_ISURV.cs:567-568 ; ORDOSIGN ou le depot qui regularise les
-- facturent). L'evenement RBEI18 du type de decision OPRBE18 recoit ici l'article 26-2 (CEP_ARTICLE de type « I », comme RBEINJAAF ->
-- 24-DBEINJF dans RIG_DEV) ; le dossier a enjoindre est 1100102, reste « à enjoindre » apres PROC_DBE_INJ.gestes (bloc 7). Il recoit ici
-- son siege SPM (adresse 1800789) : sans adresse, aucune partie n'est facturable et RIG v2 ne tarife rien (« Pas de facture générée »,
-- PROC_ISURV.cs:575 ; mesure au banc du 12/12/2026 : « pas de facture : aucune partie n'a d'adresse »).
SET IDENTITY_INSERT rec.Adresse ON;
INSERT INTO rec.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, BoitePostale, Cedex, EtatInfo) VALUES
    (1800789, '7', NULL, 'RUE', 'DU SIEGE BETA', '80000', 'AMIENS', 'FRA', NULL, NULL, 'C');
SET IDENTITY_INSERT rec.Adresse OFF;
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME) VALUES (1800789, 1800789, 1100102, 'SPM', 0);
INSERT INTO v2.CEP_ARTICLE (CEPAR_ID_CEPAR, CEPAR_CODE_EVE_PRO, CEPAR_TYPE_EP, CEPAR_CODE_ARTICLE, CEPAR_NOMBRE, CEPAR_CONDITION, CEPAR_NUM_ORDRE)
VALUES (2601655, 'RBEI18', 'I', '26-2', '1', NULL, 1);
