-- Les articles de « PROC_IMMATAC » (prix de RIG_DEV au 22/12/2026) : ceux d'un agent commercial (RCIAC, 61, 63, 803). Posés juste avant ses gestes Apres : dans Jeux/, ils entreraient dans
-- les lignes de PROC_ARTICLE et de PROC_ARTGROUPE.
EXEC sp_executesql N'
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION, ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR)
SELECT v.i, v.c, v.l, v.p, v.t, ''20210107'', ''A'', v.c, 2300191 FROM (VALUES (9033201, ''26-RCIAC'', ''Immatriculation d''''un agent commercial'', 0, ''TI''),
    (9033202, ''26-61'', ''Immatriculation y compris la radiation.'', 6.05, ''PR''), (9033203, ''26-63'', ''Extrait d''''inscription de la déclaration'', 2.03, ''PR''),
    (9033204, ''803'', ''Lettre simple 50g < x < 100g'', 3.14, ''PR'')) AS v (i, c, l, p, t)
WHERE NOT EXISTS (SELECT 1 FROM v2.ARTICLE AS x WHERE x.ARTCL_CODE_ARTICLE_RIG = v.c);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP)
SELECT 9033500 + ROW_NUMBER() OVER (ORDER BY v.c, p.a), CONCAT(p.a, ''-'', v.c), CONCAT(p.b, ''-'', v.c), p.d, CONCAT(''R-LOT3-'', v.c), p.p
FROM (VALUES (''RCIAC''), (''61''), (''63'')) AS v (c) CROSS JOIN (VALUES (''21'', ''24'', ''20240501'', 5), (''24'', ''26'', ''20260302'', 6)) AS p (a, b, d, p)
WHERE NOT EXISTS (SELECT 1 FROM v2.ARTICLE_CORRESP AS x WHERE x.ARTCO_CODE_ARTICLE_BASE = CONCAT(p.a, ''-'', v.c));';
