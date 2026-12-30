-- La location-gérance et l'établissement principal d'une B2 (lot 21 du plan-9ec7f16d, 23/12/2026) : leurs évènements avec le type BODACC B2 de
-- CODE_EVENEMENT_RCS (IEPCB B0003 : PROC_IMMATSEC.sql ; IEPLG B0003 ; ISLGB et OETSL aucun), l'extrait 26-55 d'un fonds repris (posé par
-- Apres/PROC_IMMATPP.sql) et deux demandes du guichet. Posés ici : un .sql de Jeux/ ajouterait deux lignes à PROC_IMMATSEC.attendu.
EXEC sp_executesql N'
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie, LibelleEdition, CodeInpi)
    SELECT v.e, NULL, ''1'', ''1'' FROM (VALUES (''ISLGB''), (''OETSL''), (''IEPLG'')) AS v(e) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre AS c WHERE c.Code = v.e);
UPDATE rcs.TypeEvenementRegistre SET SecondeRubriqueBodaccMorale = ''B0003'' WHERE Code = ''IEPLG'';
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie, LibelleEdition, CodeInpi)
    SELECT v.e, NULL, ''1'', ''1'' FROM (VALUES (''ISCRD''), (''TEPPM'')) AS v(e) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre AS c WHERE c.Code = v.e);
INSERT INTO rcs.TypeMention (Code) SELECT ''ISCRD'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = ''ISCRD'');
INSERT INTO rcs.TypeMention (Code) SELECT ''TEPPM'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = ''TEPPM'');
INSERT INTO ref.TypeAdresse (Code) SELECT ''AESM'' WHERE NOT EXISTS (SELECT 1 FROM ref.TypeAdresse WHERE Code = ''AESM'');
INSERT INTO rcs.DestinationEtablissement (Code) SELECT ''SI'' WHERE NOT EXISTS (SELECT 1 FROM rcs.DestinationEtablissement WHERE Code = ''SI'');
INSERT INTO rcs.EtatEtablissement (Code) SELECT ''T'' WHERE NOT EXISTS (SELECT 1 FROM rcs.EtatEtablissement WHERE Code = ''T'');
INSERT INTO rcs.TypeRcs (Code) SELECT ''D2'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeRcs WHERE Code = ''D2'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, CreeLe, EstEnCours) VALUES
    (3401007, ''D2634001007'', ''A'', ''B2'', DATEADD(day, -1, @aujourdhui), 0), (3401008, ''D2634001008'', ''A'', ''B2'', DATEADD(day, -1, @aujourdhui), 0);', N'@aujourdhui datetime', @aujourdhui;
