-- La location-gérance et l'établissement principal d'une B2 (lot 21 du plan-9ec7f16d, 23/12/2026) : leurs évènements avec le type BODACC B2 de
-- CODE_EVENEMENT_RCS (IEPCB B0003 : PROC_IMMATSEC.sql ; IEPLG B0003 ; ISLGB et OETSL aucun), l'extrait 26-55 d'un fonds repris (2,03 HT, lignée
-- R-213 de RIG_DEV) et deux demandes du guichet. Posés ici : un .sql de Jeux/ ajouterait deux lignes à PROC_IMMATSEC.attendu.
EXEC sp_executesql N'
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie, LibelleEdition, CodeInpi)
    SELECT v.e, NULL, ''1'', ''1'' FROM (VALUES (''ISLGB''), (''OETSL''), (''IEPLG'')) AS v(e) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre AS c WHERE c.Code = v.e);
UPDATE rcs.TypeEvenementRegistre SET SecondeRubriqueBodaccMorale = ''B0003'' WHERE Code = ''IEPLG'';
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (3403102, ''26-55'', ''Extrait du registre du commerce et des sociétés.'', 2.03, ''PR'', ''20260302'', ''A'', ''26-55'', 2300191);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (3403403, ''21-55'', ''24-55'', ''20240501'', ''R-213'', 5), (3403404, ''24-55'', ''26-55'', ''20260302'', ''R-213'', 6);
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_EN_COURS) VALUES
    (3401007, ''D2634001007'', ''A'', ''B2'', DATEADD(day, -1, @aujourdhui), 0), (3401008, ''D2634001008'', ''A'', ''B2'', DATEADD(day, -1, @aujourdhui), 0);', N'@aujourdhui datetime', @aujourdhui;
