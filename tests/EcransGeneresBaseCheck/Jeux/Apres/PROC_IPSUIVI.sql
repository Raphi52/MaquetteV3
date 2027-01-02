-- L'OPPOSITION FACTUREE (lot 32 du plan-30d57fd7, 02/01/2027) : 1803201 (2026IP83201, repertoire 2026083201), rendue et signifiee il y a 20 jours, opposee, LRAR recue, provision
-- attendue : sa provision l'enrole au fond et facture l'article de l'opposition, ici au tarif du greffe (16-IPOPPDR -> 26-IPOPPDR, titre compose du 26-9). Les jeux ordinaires n'ont pas
-- ce tarif : leur bloc 17a attend son absence. 1803202 est son jumeau, dont l'agent repasse par le tableau des articles et qui porte deux oppositions.
EXEC sp_executesql N'
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES
    (1803211, ''26-IPOPPDR'', ''Opposition à injonction de payer'', 0, ''TI'', ''20250101'', ''A'', 2300191);
SET IDENTITY_INSERT fac.Article OFF;
INSERT INTO fac.ArticleComposant (IdArticle, IdArticleCompris, Quantite) SELECT TOP (1) 1803211, Id, 1 FROM fac.Article WHERE CodeArticle = ''26-9'' ORDER BY DateApplication DESC, Id DESC;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticleRemplace, CodeArticle, DateDebut, Regroupement, IdPeriodeTarif) VALUES
    (1803212, ''16-IPOPPDR'', ''21-IPOPPDR'', ''20200501'', ''R-IPOPPDR'', 4), (1803213, ''21-IPOPPDR'', ''24-IPOPPDR'', ''20240501'', ''R-IPOPPDR'', 5),
    (1803214, ''24-IPOPPDR'', ''26-IPOPPDR'', ''20260302'', ''R-IPOPPDR'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NUM_REP_GENERAL, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_IP_EUROPEENNE) VALUES
    (1803201, ''2026IP83201'', ''2026083201'', N''CREANCIER TAU # DEBITEUR TAU'', ''IP'', 0), (1803202, ''2026IP83202'', ''2026083202'', N''CREANCIER PSI # DEBITEUR PSI'', ''IP'', 0);
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION) VALUES
    (1803221, 1803201, 1, NULL, DATEADD(DAY, -20, @aujourdhui), ''IPACC18''), (1803222, 1803202, 1, NULL, DATEADD(DAY, -20, @aujourdhui), ''IPACC18'');
INSERT INTO jeu.PartieNommeeV2 (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_QUALIF_PARTIE, PRT_NUMERO_SOURCE, PRT_ID_ADRBS) VALUES
    (1803231, 1803201, 1, ''PM'', N''CREANCIER TAU'', ''D'', ''PRT-1803231'', 1801991), (1803232, 1803201, 2, ''PM'', N''DEBITEUR TAU'', ''F'', ''PRT-1803232'', NULL),
    (1803233, 1803202, 1, ''PM'', N''CREANCIER PSI'', ''D'', ''PRT-1803233'', 1801991), (1803234, 1803202, 2, ''PM'', N''DEBITEUR PSI'', ''F'', ''PRT-1803234'', NULL);
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE, EVNPR_DATE_MAXI, EVNPR_SIGNIF_A_PERSONNE, EVNPR_NUMERO_SOURCE) VALUES
    (1803241, 1803201, 1, ''IPSIGNIF'', DATEADD(DAY, -15, @aujourdhui), 1, 0, NULL, 0, ''SRC-1803241''), (1803242, 1803201, 2, ''IPOPOS'', DATEADD(DAY, -10, @aujourdhui), 1, 0, NULL, NULL, ''SRC-1803242''),
    (1803243, 1803201, 3, ''IPAROPOS'', DATEADD(DAY, -5, @aujourdhui), 1, 0, NULL, NULL, ''SRC-1803243''), (1803244, 1803201, 4, ''IPCONSOPOS'', NULL, 0, 0, ''20990204'', NULL, ''SRC-1803244''),
    (1803245, 1803202, 1, ''IPSIGNIF'', DATEADD(DAY, -15, @aujourdhui), 1, 0, NULL, 0, ''SRC-1803245''), (1803246, 1803202, 2, ''IPOPOS'', DATEADD(DAY, -10, @aujourdhui), 1, 0, NULL, NULL, ''SRC-1803246''),
    (1803247, 1803202, 3, ''IPAROPOS'', DATEADD(DAY, -5, @aujourdhui), 1, 0, NULL, NULL, ''SRC-1803247''), (1803248, 1803202, 4, ''IPCONSOPOS'', NULL, 0, 0, ''20990204'', NULL, ''SRC-1803248''),
    (1803249, 1803202, 5, ''IPOPOS'', DATEADD(DAY, -9, @aujourdhui), 1, 0, NULL, NULL, ''SRC-1803249'');
IF NOT EXISTS (SELECT 1 FROM jeu.ParametreEditionV2 WHERE PRMED_CODE = ''LOT2_FACTURE'') INSERT INTO jeu.ParametreEditionV2 (PRMED_CODE, PRMED_LIBELLE) VALUES (''LOT2_FACTURE'', ''Facture'');
UPDATE jeu.ParametreEditionV2 SET PRMED_LISTE = N''<PARAMETRES NON_SUPPRESSIBLE="0" GROUPAGE_AUTOMATIQUE="0" NE_PAS_GENERER="0" AGRAFAGE="0" READ_ONLY="0" LIBELLE_DOCUMENT="Facture" AFFICHER_AVANT_IMPRESSION="0" IMPRESSION="1" NOMBRE_EXEMPLAIRES="1" TYPE_GENERATION="RIG_LOT_UN" RECTO_VERSO="0" CODE_MAQUETTE="FACT_3_IMP" CODE_PROCESSUS="FACT" />''
WHERE PRMED_CODE = ''LOT2_FACTURE'' AND NULLIF(CAST(PRMED_LISTE AS nvarchar(max)), N'''') IS NULL;',
    N'@aujourdhui datetime', @aujourdhui;
