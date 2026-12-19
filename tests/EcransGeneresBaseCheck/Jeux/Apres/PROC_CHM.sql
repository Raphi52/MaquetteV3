-- « Changer le juge-commissaire » (PROC_CHM) : LA FACTURE D'UNE PC HORS FORFAIT (lot 8 du plan-72560f4a, 19/12/2026 ; EcrivainChangementJuge.cs,
-- en-tete CE QUI S'ECRIT). Pose JUSTE AVANT Jeux/Apres/PROC_CHM.gestes (en-tete de Jeux/Apres dans Program.cs) : joue avec les jeux ordinaires,
-- l'evenement de creation du code affaire ferait ecrire un evenement de plus aux autres jeux qui le lisent.
--
-- Le parametrage de RIG_DEV (SQL-DEV\DEV, lu le 19/12/2026) : CHJCM_CODE_AFFAIRE = OPCHJCM, dont l'evenement de creation est NJCCHJC ;
-- CEP_ARTICLE NJCCHJC / I / CHGTJC, condition « +HF » (la PC n'est pas au forfait) ; CHGTJC est un TITRE (TI, 0 EUR) que la facture compose
-- (demande D2518201677 : 21-CHGTJC 0,00, 21-30 3,35, 21-23 6,69 HT, facture 25-044411 au compte PC 487966). Ici, a la structure de RIG_DEV :
--   - OPCHJ20 (PROC_MMA.sql, « sans evenement de creation ») recoit l'evenement NJCHJ8 ; la PC au forfait 1400107 (bloc 1) l'ecrit sans article ;
--   - NJCHJ8 / I / CHGTJ8 « +HF », le titre CHGTJ8 compose de 21-30J8 (3,35) et 21-23J8 (6,69), groupe 2300191 (PROC_ARTICLE.sql) ;
--   - la PC hors forfait 1400101 (CHM ALPHA, compte PC 1400601 CHMCPT, PROC_CHM.sql) recoit son numero source : la facture est editee a la PC.
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_NUMERO_SOURCE') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_NUMERO_SOURCE varchar(40) NULL;
IF COL_LENGTH('v2.CODE_AFFAIRE', 'R_CODEAFFAIR_CODE_EVE_PRO_CREA') IS NULL ALTER TABLE v2.CODE_AFFAIRE ADD R_CODEAFFAIR_CODE_EVE_PRO_CREA varchar(255) NULL;
EXEC sp_executesql N'
UPDATE v2.PROCEDURE_COLLECTIVE SET PRCLL_NUMERO_SOURCE = ''14001010-0000-0000-0000-000000000101'' WHERE PRCLL_ID_PRCLL = 1400101;
IF NOT EXISTS (SELECT 1 FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = ''NJCHJ8'')
    INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN) VALUES (''NJCHJ8'', ''Changement de JC du banc lot 8'');
UPDATE v2.CODE_AFFAIRE SET R_CODEAFFAIR_CODE_EVE_PRO_CREA = ''NJCHJ8'' WHERE R_CODEAFFAIR_VALEUR = ''OPCHJ20'';
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1400861, ''CHGTJ8'', N''Changement de juge commissaire par ordonnance présidentielle'', 0, ''TI'', ''20210101'', ''A'', ''CHGTJ8'', 2300191),
    (1400862, ''21-30J8'', N''Diligences en cas de saisine d''''office'', 3.35, ''PR'', ''20210101'', ''A'', ''21-30J8'', 2300191),
    (1400863, ''21-23J8'', N''Ordonnances autres que référés et injonctions de payer'', 6.69, ''PR'', ''20210101'', ''A'', ''21-23J8'', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES (1400861, 1400862, 1), (1400861, 1400863, 1);
INSERT INTO v2.CEP_ARTICLE (CEPAR_ID_CEPAR, CEPAR_CODE_EVE_PRO, CEPAR_TYPE_EP, CEPAR_CODE_ARTICLE, CEPAR_NOMBRE, CEPAR_CONDITION, CEPAR_NUM_ORDRE) VALUES
    (1400851, ''NJCHJ8'', ''I'', ''CHGTJ8'', ''1'', ''+HF'', 1);';
