-- Les articles de « PROC_IMMATAC » (prix de RIG_DEV au 22/12/2026) : ceux d'un agent commercial (RCIAC, 61, 63, 803). Posés juste avant ses gestes Apres : dans Jeux/, ils entreraient dans
-- les lignes de PROC_ARTICLE et de PROC_ARTGROUPE.
EXEC sp_executesql N'
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle)
SELECT v.i, v.c, v.l, v.p, v.t, ''20210107'', ''A'', 2300191 FROM (VALUES (9033201, ''26-RCIAC'', ''Immatriculation d''''un agent commercial'', 0, ''TI''),
    (9033202, ''26-61'', ''Immatriculation y compris la radiation.'', 6.05, ''PR''), (9033203, ''26-63'', ''Extrait d''''inscription de la déclaration'', 2.03, ''PR''),
    (9033204, ''803'', ''Lettre simple 50g < x < 100g'', 3.14, ''PR'')) AS v (i, c, l, p, t)
WHERE NOT EXISTS (SELECT 1 FROM fac.Article AS x WHERE x.CodeArticle = v.c);
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticle, CodeArticleRemplace, DateDebut, Regroupement, IdPeriodeTarif)
SELECT 9033500 + ROW_NUMBER() OVER (ORDER BY v.c, p.a), CONCAT(p.a, ''-'', v.c), CONCAT(p.b, ''-'', v.c), p.d, CONCAT(''R-LOT3-'', v.c), p.p
FROM (VALUES (''RCIAC''), (''61''), (''63'')) AS v (c) CROSS JOIN (VALUES (''21'', ''24'', ''20240501'', 5), (''24'', ''26'', ''20260302'', 6)) AS p (a, b, d, p)
WHERE NOT EXISTS (SELECT 1 FROM fac.CorrespondanceArticle AS x WHERE x.CodeArticleRemplace = CONCAT(p.a, ''-'', v.c));
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;';
