-- Les articles de « PROC_IMMATPP » (prix de RIG_DEV au 22/12/2026) : le 201 (39), la notification (46, 48), la taxe 832, l'EIRL (I1, 78). Posés juste avant ses gestes Apres : dans Jeux/, ils entreraient dans
-- les lignes de PROC_ARTICLE et de PROC_ARTGROUPE.
EXEC sp_executesql N'
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION, ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR)
SELECT v.i, v.c, v.l, v.p, v.t, ''20260302'', ''A'', v.c, 2300191 FROM (VALUES (9033101, ''26-39'', ''Immatriculation principale d''''une personne physique'', 36.23, ''PR''),
    (9033102, ''26-46'', ''Mise à jour des renseignements (personne physique)'', 18.12, ''PR''), (9033103, ''26-48'', ''Notification (personne physique)'', 6.05, ''PR''),
    (9033104, ''832'', ''TAXES BODACC (Immatriculation commerçant)'', 0, ''PR''), (9033105, ''26-I1'', ''Immatriculation EIRL'', 0, ''TI''),
    (9033106, ''26-78'', ''Immatriculation (EIRL)'', 36.23, ''PR'')) AS v (i, c, l, p, t)
WHERE NOT EXISTS (SELECT 1 FROM v2.ARTICLE AS x WHERE x.ARTCL_CODE_ARTICLE_RIG = v.c);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP)
SELECT 9033400 + ROW_NUMBER() OVER (ORDER BY v.c, p.a), CONCAT(p.a, ''-'', v.c), CONCAT(p.b, ''-'', v.c), p.d, CONCAT(''R-LOT3-'', v.c), p.p
FROM (VALUES (''39''), (''46''), (''48''), (''I1''), (''78'')) AS v (c) CROSS JOIN (VALUES (''21'', ''24'', ''20240501'', 5), (''24'', ''26'', ''20260302'', 6)) AS p (a, b, d, p)
WHERE NOT EXISTS (SELECT 1 FROM v2.ARTICLE_CORRESP AS x WHERE x.ARTCO_CODE_ARTICLE_BASE = CONCAT(p.a, ''-'', v.c));';
