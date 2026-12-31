-- La déclaration d'affectation du patrimoine modifiée (MDAP) : l'évènement, son texte et son article 26-65 de RIG_DEV (28/12/2026), le patrimoine de MARTEL Lucie et deux demandes. Posés juste avant
-- les gestes Apres : dans Jeux/, l'article entrerait dans les lignes de PROC_ARTICLE et de PROC_ARTGROUPE.
--   9030106 : MA1 de MARTEL Lucie, qui a un patrimoine affecté ;  9030107 : MA1 de NOIRET Paul, qui n'en a pas.
EXEC sp_executesql N'
INSERT INTO rcs.TypeEvenementRegistre (Code) SELECT ''MDAP'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = ''MDAP'');
UPDATE rcs.TypeEvenementRegistre SET LibelleDeveloppe = N''Modification de la déclaration d''''affectation du patrimoine'', EstObjetDepot = 1, TypesRcs = ''A1;A2'' WHERE Code = ''MDAP'';
INSERT INTO rcs.TypeMention (Code, Nature, EstDiffusableKbis, EstDiffusableHistorique) SELECT ''MDAP'', ''O'', 1, 1 WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = ''MDAP'');
UPDATE rcs.TypeMention SET TexteParDefaut = CONCAT(N''Modification d''''une déclaration d''''affectation du patrimoine :'', CHAR(13), CHAR(10), N''Dénomination : [DAP_DENO]'', CHAR(13), CHAR(10), N''à compter du [DATE_EFFET]'') WHERE Code = ''MDAP'';
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle)
SELECT 9030110, ''26-65'', N''Dépôt de la déclaration modificative d''''affectation du patrimoine'', 32.20, ''PR'', ''20260302'', ''A'', 2300191 WHERE NOT EXISTS (SELECT 1 FROM fac.Article WHERE CodeArticle = ''26-65'');
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticleRemplace, CodeArticle, DateDebut, Regroupement, IdPeriodeTarif)
SELECT p.i, p.a, p.b, p.d, ''R-65'', p.r FROM (VALUES (9030121, ''21-65'', ''24-65'', ''20240501'', 5), (9030122, ''24-65'', ''26-65'', ''20260302'', 6)) AS p (i, a, b, d, r)
WHERE NOT EXISTS (SELECT 1 FROM fac.CorrespondanceArticle AS x WHERE x.CodeArticleRemplace = p.a);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
INSERT INTO rcs.PatrimoineAffecte (IdDossier, Ordre, Denomination, Registre) VALUES (9030101, 1, N''LES LAINES DE LUCIE'', N''RCS'');';
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, ValideeLe, IdDossier, EstEnCours) VALUES
    (9030106, 'D2690301006', NULL, 'A', 'MA1', DATEADD(day, -1, @aujourdhui), NULL, 9030101, 0), (9030107, 'D2690301007', NULL, 'A', 'MA1', DATEADD(day, -1, @aujourdhui), NULL, 9030102, 0);
