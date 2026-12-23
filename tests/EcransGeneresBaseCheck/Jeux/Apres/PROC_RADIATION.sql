-- Les articles de « Radiation d'une entreprise » (lot 9 du plan-9ec7f16d). Posés juste avant ses gestes Apres : dans Jeux/, ils entreraient dans les lignes de PROC_ARTICLE et de PROC_ARTGROUPE.
EXEC sp_executesql N'
-- Les articles de RIG_DEV (tarif 2026) : 26-RCRPM et 26-RCRPP, titres sans prix ni composition, et leur lignee.
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION, ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (9120101, ''26-RCRPM'', ''Radiation d''''une personne morale'', 0, ''TI'', ''20260302'', ''A'', ''26-RCRPM'', 2300191), (9120102, ''26-RCRPP'', ''Radiation d''''une personne physique'', 0, ''TI'', ''20260302'', ''A'', ''26-RCRPP'', 2300191);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (9120101, ''21-RCRPM'', ''24-RCRPM'', ''20240501'', ''R-RCRPM'', 5), (9120102, ''24-RCRPM'', ''26-RCRPM'', ''20260302'', ''R-RCRPM'', 6),
    (9120103, ''21-RCRPP'', ''24-RCRPP'', ''20240501'', ''R-RCRPP'', 5), (9120104, ''24-RCRPP'', ''26-RCRPP'', ''20260302'', ''R-RCRPP'', 6);';
