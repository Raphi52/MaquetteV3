-- Jeu de LecteurNouvelleInstance et EcrivainNouvelleInstance (« Correction d'instance », PROC_XAFF), lot 5 du plan « RIG v3 100 %
-- fonctionnel » (plan-676a4b19). Joue en dernier (ordre des noms) : il n'ajoute AUCUNE instance -- tout type de numero de role
-- de XAFF est lu aussi par d'autres ecrans (JOIN, XXAFF, MJUD, mots directeurs) -- et lit celles des autres jeux (MJUD, JOIN,
-- XXAFF...), qu'il liste dans PROC_XAFF.attendu. Il ajoute seulement les colonnes que la fiche de XAFF lit (OPE_CORRECT_INSTANCE.cs:33-43),
-- aux types de RIG_DEV (copie de dev, INFORMATION_SCHEMA.COLUMNS, 26/11/2026).

-- LE CODE AFFAIRE, LES NATURES ET L'ACTE (lot 16 du plan-0b5d53ce, 04/12/2026) : les listes que GetLstNaturesAffairesPossible et
-- GetLstCodesActesProcePossible lisent (TableRef\CODE_AFFAIRE.cs:89-157), aux types de RigBaseGreffe\GREFFE\CODE_AFFAIRE.cs:255-309, et la
-- table NAT_AFF_PART (NAT_AFF_PART.cs:38-46). Trois codes du type 07 de 1200005 (CT12, PROC_MJUD.sql) : CT13 avec « plus », natures N1*
-- sauf N13, acte par defaut R12 seul ; CT14 sans « plus », nature par defaut N13, tous les actes. Aucune instance n'en porte.
EXEC sp_executesql N'
INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE,
                             R_CODEAFFAIR_NATURE_AFF, R_CODEAFFAIR_NATURE_AFF_PLUS, R_CODEAFFAIR_NATURE_AFF_OUI, R_CODEAFFAIR_NATURE_AFF_NON,
                             R_CODEAFFAIR_CODE_ACTE_PRO, R_CODEAFFAIR_CODE_ACTE_PRO_PLUS, R_CODEAFFAIR_CODE_ACTE_PRO_OUI, R_CODEAFFAIR_CODE_ACTE_PRO_NON) VALUES
    (''CT13'', ''Contentieux N1 du banc'', ''JRCT'', ''07'', NULL, 1, ''N1*'', ''N13'', ''R12'', 0, NULL, NULL),
    (''CT14'', ''Contentieux N13 du banc'', ''JRCT'', ''07'', ''N13'', 0, NULL, NULL, NULL, 1, NULL, NULL);
INSERT INTO jeu.NatureAffaireV2 (R_NATUREAFFA_VALEUR, R_NATUREAFFA_LIBELLE_ECRAN) VALUES (''N13'', ''Autre nature du banc'');
INSERT INTO jeu.NatureParticuliereV2 (R_NATAFFPART_VALEUR, R_NATAFFPART_LIBELLE_ECRAN) VALUES (''P12'', ''Nature particulière du banc'');';
-- Lot 10 du plan-30d57fd7 (31/12/2026) : l'écran corrige aussi une affaire de prévention (XAFFPR) ; le banc ne donne à l'agent que la première fonction de l'écran (XAFF).
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'XAFFPR') INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) VALUES ('XAFFPR', N'Correction de prévention', 'DLL', 0);
IF NOT EXISTS (SELECT 1 FROM soc.RoleFonction WHERE Role = 'BANC' AND Fonction = 'XAFFPR') INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC', 'XAFFPR');
