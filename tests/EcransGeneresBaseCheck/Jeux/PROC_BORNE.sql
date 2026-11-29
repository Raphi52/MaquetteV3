-- « Bornes d'accueil » (PROC_BORNE, LecteurJournalBornes.cs) : jeu du lot 4 du plan « Copie de dev de RIG v3 enrichie », identifiants
-- 400 0xx. Joue APRES Communs\PROC_BORNE.sql (essais 300001-300003 du lot 3, fonctions « GetKbis » et « Paiement », qui ne sont pas des
-- appels du service de la V2 : groupe « Autres appels ») ; ajoute trois essais aux fonctions que le service des bornes de RIG v2 ecrit
-- (BorneLog.CreateLog, RIG_FactExterne\FactService.cs : BRNLG_CODE_GREFFE « COMMO », la base COMMON tronquee a 5 caracteres) :
--   400001 FactService.PrixKbis               -> « Calcul de prix », sans erreur ;
--   400002 FactService.getRechercheEntreprise -> « Recherches », une valeur « Erreur : ... » (le filtre de la V2 : « erreur ») ;
--   400003 FactService.NouvelleDemandeBorne   -> « Commandes », sans erreur.
-- Jumeaux : 400002 (en erreur) et 400001 (meme service, aucune valeur « erreur » ni « impossible »).
SET IDENTITY_INSERT commun.BORNE_LOG ON;
INSERT INTO commun.BORNE_LOG (BRNLG_ID, BRNLG_FONCTION, BRNLG_CODE_GREFFE, BRNLG_DATE_CREATION) VALUES
(400001, 'FactService.PrixKbis', 'COMMO', DATEADD(hour, -5, @aujourdhui)),
(400002, 'FactService.getRechercheEntreprise', 'COMMO', DATEADD(hour, -4, @aujourdhui)),
(400003, 'FactService.NouvelleDemandeBorne', 'COMMO', DATEADD(hour, -3, @aujourdhui));
SET IDENTITY_INSERT commun.BORNE_LOG OFF;

SET IDENTITY_INSERT commun.BORNE_LOG_PARAMETRE ON;
INSERT INTO commun.BORNE_LOG_PARAMETRE (BRNLP_ID, BRNLP_BORNE_LOG_ID, BRNLP_NOM_PARAMETRE, BRNLP_VALEUR_PARAMETRE, BRNLP_DATE_CREATION) VALUES
(400011, 400001, 'codeGreffe', '9201', DATEADD(hour, -5, @aujourdhui)),
(400012, 400001, 'PrixKbis', '3.94', DATEADD(hour, -5, @aujourdhui)),
(400013, 400001, 'réponse', 'Ok', DATEADD(hour, -5, @aujourdhui)),
(400021, 400002, 'codeGreffe', '9201', DATEADD(hour, -4, @aujourdhui)),
(400022, 400002, 'siren', '552100554', DATEADD(hour, -4, @aujourdhui)),
(400023, 400002, 'erreur', 'Erreur : dossier introuvable', DATEADD(hour, -4, @aujourdhui)),
(400031, 400003, 'codeGreffe', '9201', DATEADD(hour, -3, @aujourdhui)),
(400032, 400003, 'réponse', 'Ok', DATEADD(hour, -3, @aujourdhui));
SET IDENTITY_INSERT commun.BORNE_LOG_PARAMETRE OFF;

-- « Calculer un prix » (EcrivainBornes.cs, PROC_BORNE.gestes) : les CHARGES d'un article (Article.ConstruitRequete, RigMetier\Facture\
-- Article.cs:655-667 : la charge d'un type DE, IN ou BO de sa composition, la plus recente par identifiant, active et deja appliquee),
-- posees sous L13BO06 (2300106, PROC_ARTICLE.sql : groupe de TVA 2300191, 20 %), qu'aucun geste du banc ne modifie. Des types DE, IN et BO :
-- ni la grille des articles (PR, TI) ni les Tarifs (TI, ou le type cherche) ne les montrent.
--   400101 L4DE01 DE 1,20 -> retenue ; jumeau ecarte 400100 L4DE00 DE 9,99 (identifiant plus petit : TOP 1 ... ORDER BY ARTCL_ID_ARTCL DESC) ;
--   400102 L4IN01 IN 0,50 -> retenue ;
--   400104 L4BO04 BO 7,00 en sommeil (S) -> ecartee : BODACC = 0.
-- Les titres et principaux du calcul sont ceux de PROC_TARIFS.sql (L6TI05 = 4 x L6PR02 5,50 ; L6TI01, qui a une correspondance).
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE) VALUES
    (400100, 'L4DE00', 'Debours banc ancien', 9.99, 'DE', '20250101', 'A', 'L4DE00'),
    (400101, 'L4DE01', 'Debours banc', 1.20, 'DE', '20250101', 'A', 'L4DE01'),
    (400102, 'L4IN01', 'INPI banc', 0.50, 'IN', '20250101', 'A', 'L4IN01'),
    (400104, 'L4BO04', 'BODACC banc en sommeil', 7.00, 'BO', '20250101', 'S', 'L4BO04');
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE, X_ARTCP_CLASSEMENT) VALUES
    (2300106, 400100, 1, 1), (2300106, 400101, 1, 2), (2300106, 400102, 1, 3), (2300106, 400104, 1, 4);
