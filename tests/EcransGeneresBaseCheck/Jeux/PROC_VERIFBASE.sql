-- Jeu de la « Vérification de la base » (PROC_VERIFBASE ; LecteurSupervisionBase et EcrivainSupervisionBase), lot 26 du plan-0b5d53ce. Factures
-- « 06-… » et articles 26393xx en 2006 : aucun autre jeu n'y écrit. FACTURE et ARTICLE_UTILISE : PROC_CLIBALANCE.sql ; DateTva ajoutée ici.
-- frmSupervisionBase.frm, sur 2006 (millésime « 06 ») :
--   06-000001 (100, comptabilisée, article KBIS06 TVA faite) ; 06-000002 (0, non comptabilisée, article KBIS06 x2 sans TVA) ;
--   06-000005 (avoir -20, comptabilisée, article DCA06 TVA faite) -> manquent 3 et 4 ; 06-000006 (50, non comptabilisée, sans article) ;
--   06-000010 le 15/12/2006 (hors période : ni trou 7 à 9, ni facture sans article). Lignes tarifées (sans facture) : D06007 (KBIS06) et D06008 (DCA06 x3).
EXEC sp_executesql N'
INSERT INTO jeu.Facture (NumeroFacture, NumeroDemande, DateFacture, MontantTtc, DateComptabilisation) VALUES
    (''06-000001'', ''D06001'', ''20060201 10:00'', 100, ''20060202''), (''06-000002'', ''D06002'', ''20060201 11:00'', 0, NULL),
    (''06-000005'', ''D06005'', ''20060315'', -20, ''20060316''), (''06-000006'', ''D06006'', ''20060315 16:00'', 50, NULL),
    (''06-000010'', ''D06010'', ''20061215'', 30, NULL);
INSERT INTO jeu.LigneFacture (Id, MontantTtc, NumeroFacture, CreeLe, DateTva, NumeroDemande, CodeArticle, Quantite) VALUES
    (2639301, 100, ''06-000001'', ''20060201 10:00'', ''20060301'', ''D06001'', ''KBIS06'', 1),
    (2639302, 0, ''06-000002'', ''20060201 11:00'', NULL, ''D06002'', ''KBIS06'', 2),
    (2639303, -20, ''06-000005'', ''20060315'', ''20060401'', ''D06005'', ''DCA06'', 1),
    (2639304, 30, NULL, ''20060420'', NULL, ''D06007'', ''KBIS06'', 1),
    (2639305, 30, NULL, ''20060421'', NULL, ''D06008'', ''DCA06'', 3);
';
