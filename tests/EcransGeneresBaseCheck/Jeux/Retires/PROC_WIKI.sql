-- « Aide du greffe » (PROC_WIKI, LecteurAideGreffe.cs et EcrivainAideGreffe.cs) : jeu du lot 4 du plan « Copie de dev de RIG v3 enrichie »,
-- identifiants 400 0xx. Joue APRES Communs\PROC_WIKI.sql (articles 300001-300004 du lot 3 : 300003 archive, 300004 verrouille par
-- l'utilisateur 14) ; ajoute ce qu'il faut pour les gestes de la V2 (« Archiver », « Remettre en vigueur », « Supprimer ») :
--   - le domaine « Utilisateurs » (eWikiDomaine 3, WikiDomaine.cs:150-155) ;
--   - 400001 archive ET verrouille par l'utilisateur 21 : sa suppression est refusee (Wiki.cs:199-201) ; jumeau 400002 ;
--   - 400002 archive, non verrouille, avec une categorie et un fichier : sa suppression les emporte (Wiki.cs:207-218) ;
--   - l'agent d'Amitel du banc « banc.amitel.l4 » (les trois gestes sont reserves a Amitel, Wiki.cs:344-371) ; l'agent du banc
--     « banc.ecrans », qui n'est pas d'Amitel, est refuse (jumeau).
IF NOT EXISTS (SELECT 1 FROM soc.Compte WHERE CompteWindows = 'banc.amitel.l4')
BEGIN
    INSERT INTO soc.Compte (CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
    SELECT 'banc.amitel.l4', 'AMITELL4', 'Banc', 'BANCAL4', 'M.', CodeGreffe, IdService, 0, 1, 0 FROM soc.Compte WHERE CompteWindows = 'banc.ecrans';
    INSERT INTO soc.CompteRole (IdCompte, Role) SELECT Id, 'BANC' FROM soc.Compte WHERE CompteWindows = 'banc.amitel.l4';
END;

SET IDENTITY_INSERT commun.WIKI_DOMAINE ON;
INSERT INTO commun.WIKI_DOMAINE (WDOM_ID_DOMAINE, WDOM_LIBELLE) VALUES (400001, 'Utilisateurs');
SET IDENTITY_INSERT commun.WIKI_DOMAINE OFF;

SET IDENTITY_INSERT commun.WIKI_ARTICLE ON;
INSERT INTO commun.WIKI_ARTICLE (WART_ID_ARTICLE, WART_TITRE, WART_MOTS_CLES, WART_DATE_CREATION, WART_DATE_MODIFICATION, WART_FICHE_TEAM,
    WART_ID_UTLST, WART_ID_DOMAINE, WART_ID_UTLST_EN_COURS, WART_DATE_ARCHIVAGE) VALUES
(400001, 'Archive verrouillee (banc lot 4)', 'banc', DATEADD(day, -40, @aujourdhui), NULL, NULL, 21, 300002, 21, DATEADD(day, -6, @aujourdhui)),
(400002, 'Archive a supprimer (banc lot 4)', 'banc', DATEADD(day, -30, @aujourdhui), NULL, NULL, 21, 400001, NULL, DATEADD(day, -5, @aujourdhui));
SET IDENTITY_INSERT commun.WIKI_ARTICLE OFF;

SET IDENTITY_INSERT commun.WIKI_ARTICLE_CATEGORIE ON;
INSERT INTO commun.WIKI_ARTICLE_CATEGORIE (WARTC_ID_CATEGORIE_ARTICLE, WARTC_ID_ARTICLE, WARTC_ID_CATEGORIE) VALUES (400001, 400002, 300001);
SET IDENTITY_INSERT commun.WIKI_ARTICLE_CATEGORIE OFF;

SET IDENTITY_INSERT commun.WIKI_ARTICLE_FILE ON;
INSERT INTO commun.WIKI_ARTICLE_FILE (WARTF_ID_FILE, WARTF_TYPE, WARTF_DATE_CREATION, WARTF_DATE_MODIFICATION, WARTF_ID_ARTICLE, WARTF_FILE, WARTF_FILETEXT) VALUES
(400001, 'RTF', DATEADD(day, -30, @aujourdhui), NULL, 400002, 0x7B5C727466317D, 'texte de l''archive');
SET IDENTITY_INSERT commun.WIKI_ARTICLE_FILE OFF;
