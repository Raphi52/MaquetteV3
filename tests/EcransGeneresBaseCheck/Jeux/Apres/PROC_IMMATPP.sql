-- Les articles de « PROC_IMMATPP » (prix de RIG_DEV au 22/12/2026) : le 201 (39), la notification (46, 48), la taxe 832, l'EIRL (I1, 78). Posés juste avant ses gestes Apres : dans Jeux/, ils entreraient dans
-- les lignes de PROC_ARTICLE et de PROC_ARTGROUPE.
IF COL_LENGTH('v2.LIGNE_EDITION', 'LGEDT_TEXTE_PARAMETRE') IS NULL ALTER TABLE v2.LIGNE_EDITION ADD LGEDT_TEXTE_PARAMETRE varchar(max) NULL;
EXEC sp_executesql N'
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle)
SELECT v.i, v.c, v.l, v.p, v.t, ''20260302'', ''A'', 2300191 FROM (VALUES (9033101, ''26-39'', ''Immatriculation principale d''''une personne physique'', 36.23, ''PR''),
    (9033102, ''26-46'', ''Mise à jour des renseignements (personne physique)'', 18.12, ''PR''), (9033103, ''26-48'', ''Notification (personne physique)'', 6.05, ''PR''),
    (9033104, ''832'', ''TAXES BODACC (Immatriculation commerçant)'', 0, ''PR''), (9033105, ''26-I1'', ''Immatriculation EIRL'', 0, ''TI''),
    (9033106, ''26-78'', ''Immatriculation (EIRL)'', 36.23, ''PR'')) AS v (i, c, l, p, t)
WHERE NOT EXISTS (SELECT 1 FROM fac.Article AS x WHERE x.CodeArticle = v.c);
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticleRemplace, CodeArticle, DateDebut, Regroupement, IdPeriodeTarif)
SELECT 9033400 + ROW_NUMBER() OVER (ORDER BY v.c, p.a), CONCAT(p.a, ''-'', v.c), CONCAT(p.b, ''-'', v.c), p.d, CONCAT(''R-LOT3-'', v.c), p.p
FROM (VALUES (''39''), (''46''), (''48''), (''I1''), (''78'')) AS v (c) CROSS JOIN (VALUES (''21'', ''24'', ''20240501'', 5), (''24'', ''26'', ''20260302'', 6)) AS p (a, b, d, p)
WHERE NOT EXISTS (SELECT 1 FROM fac.CorrespondanceArticle AS x WHERE x.CodeArticleRemplace = CONCAT(p.a, ''-'', v.c));
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
INSERT INTO rcs.TypeOrigineFonds (Code) SELECT ''A'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeOrigineFonds WHERE Code = ''A'');
INSERT INTO rcs.ModeExploitation (Code) SELECT ''D'' WHERE NOT EXISTS (SELECT 1 FROM rcs.ModeExploitation WHERE Code = ''D'');
INSERT INTO rcs.NatureActe (Code) SELECT ''SSP'' WHERE NOT EXISTS (SELECT 1 FROM rcs.NatureActe WHERE Code = ''SSP'');
INSERT INTO rcs.RoleEntourage (Code) SELECT ''PE'' WHERE NOT EXISTS (SELECT 1 FROM rcs.RoleEntourage WHERE Code = ''PE'');
INSERT INTO ref.Civilite (Code) SELECT ''PM'' WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = ''PM'');
INSERT INTO ref.Monnaie (Code, Libelle) SELECT ''EUR'', ''Euro'' WHERE NOT EXISTS (SELECT 1 FROM ref.Monnaie WHERE Code = ''EUR'');
INSERT INTO rcs.TypeMention (Code, Nature) SELECT ''IACH'', ''O'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = ''IACH'');
-- Le fonds repris (lot 11 du plan-30d57fd7) : l''évènement d''un achat et son annonce A0003 (RIG_DEV), l''extrait 26-55 (2,03 HT, lignée R-213).
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie, LibelleEdition, CodeInpi) SELECT ''IACH'', NULL, ''1'', ''1'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = ''IACH'');
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccPhysique = ''A0003'', CategorieBodaccPhysique = ''CPP'' WHERE Code = ''IACH'';
INSERT INTO jeu.TypeAnnonceV2 (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS) SELECT ''A0003'', ''0'' WHERE NOT EXISTS (SELECT 1 FROM jeu.TypeAnnonceV2 WHERE R_TYPEBODACC_VALEUR = ''A0003'');
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES
    (3403102, ''26-55'', ''Extrait du registre du commerce et des sociétés.'', 2.03, ''PR'', ''20260302'', ''A'', 2300191);
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticleRemplace, CodeArticle, DateDebut, Regroupement, IdPeriodeTarif) VALUES
    (3403403, ''21-55'', ''24-55'', ''20240501'', ''R-213'', 5), (3403404, ''24-55'', ''26-55'', ''20260302'', ''R-213'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;';
