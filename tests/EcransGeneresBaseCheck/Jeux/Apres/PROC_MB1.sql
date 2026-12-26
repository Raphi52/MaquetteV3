-- LA REPRISE DU LOT 1 (23/12/2026, 24 demandes tirees au hasard) : la fonction ajoutee, le pays d'une adresse, la mention libre (D2632000916, MD1 du dossier 3200941) ; le domiciliataire de l'ancien
-- siege, jamais recopie (D2632000917), et celui du nouveau (D2632000918), sur le dossier 3200921 ; la modification
-- gratuite de beneficiaires et le signalement de divergence regle (D2632000919) ; le representant permanent de MB1 HOLDING, dossier 3201001 (D2632000920 a 923). L'ordre des fonctions : rcs.FonctionDirigeant.Ordre, comme dans RIG_DEV (gerant 1, associe 50).
UPDATE rcs.FonctionDirigeant SET Ordre = CASE Code WHEN 'GERAN' THEN 1 ELSE 50 END WHERE Code IN ('GERAN', 'ASSO');
EXEC sp_executesql N'
UPDATE rcs.Etablissement SET StatutLocal = ''D'', Domiciliataire = ''ANCIEN DOMICILIATAIRE'', SirenDomiciliataire = ''320094105'' WHERE Id = 3200921;
INSERT INTO ref.Pays (Code, Libelle, EstCee) SELECT ''ITA'', N''Italie'', 1 WHERE NOT EXISTS (SELECT 1 FROM ref.Pays WHERE Code = ''ITA'');
UPDATE ref.Pays SET Libelle = N''Italie'' WHERE Code = ''ITA'';
INSERT INTO rcs.DestinationEtablissement (Code, Libelle) SELECT ''SEC'', N''Devient établissement secondaire'' WHERE NOT EXISTS (SELECT 1 FROM rcs.DestinationEtablissement WHERE Code = ''SEC'');
INSERT INTO rcs.EtatEtablissement (Code, Libelle) SELECT c.Code, c.Code FROM (VALUES (''C''), (''S'')) AS c (Code) WHERE NOT EXISTS (SELECT 1 FROM rcs.EtatEtablissement AS x WHERE x.Code = c.Code);
INSERT INTO rcs.ModeExploitation (Code, Libelle) SELECT ''D'', N''Exploitation directe'' WHERE NOT EXISTS (SELECT 1 FROM rcs.ModeExploitation WHERE Code = ''D'');
INSERT INTO rcs.CategorieEtablissement (Code, Libelle) SELECT c.Code, c.Code FROM (VALUES (''SEP''), (''EP''), (''S''), (''ES'')) AS c (Code) WHERE NOT EXISTS (SELECT 1 FROM rcs.CategorieEtablissement AS x WHERE x.Code = c.Code);
INSERT INTO rcs.TypeMention (Code, Nature, EstDiffusableKbis, EstDiffusableHistorique, LibelleEdition, LibelleDeveloppe, AgregatInfogreffe) SELECT ''OBS'', ''O'', 1, 1, ''1'', ''1'', ''1'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = ''OBS'')';
UPDATE rcs.TypeMention SET TexteParDefaut = N'Adresse personnelle confidentielle :[TEXTE_OCCULTATION]' WHERE Code = 'OCDOM' AND TexteParDefaut IS NULL;
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_ID_DSRCS, DMND_EN_COURS) VALUES
    (3200916, 'D2632000916', NULL, 'A', 'MD1', DATEADD(day, -1, @aujourdhui), 3200941, 0), (3200917, 'D2632000917', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3200921, 0),
    (3200918, 'D2632000918', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3200921, 0), (3200919, 'D2632000919', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3200921, 0),
    (3200920, 'D2632000920', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3201001, 0), (3200921, 'D2632000921', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3201001, 0),
    (3200922, 'D2632000922', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3201001, 0), (3200923, 'D2632000923', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3201001, 0),
    -- Lot 16 du plan-30d57fd7 (25/12/2026) : l'ancien siege qui reste secondaire, puis le siege transfere chez ce secondaire, et les choix de l'agent.
    (3200924, 'D2632000924', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3200921, 0), (3200925, 'D2632000925', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3200921, 0),
    (3200926, 'D2632000926', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3200921, 0);
INSERT INTO rcs.Divergence (IdDossier, Demandeur, Statut, EstErreurMaterielle, CreeLe) VALUES (3200921, N'BANQUE FICTIVE', 0, 1, @aujourdhui);
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION, ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR)
SELECT 3203199, '21-MBEG', 'Modification gratuite des bénéficiaires effectifs', 0, 'TI', '20210101', 'A', '21-MBEG', 2300191 WHERE NOT EXISTS (SELECT 1 FROM v2.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = '21-MBEG');
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie, LibelleEdition, CodeInpi) SELECT 'MBEG', NULL, '1', '1' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = 'MBEG');
