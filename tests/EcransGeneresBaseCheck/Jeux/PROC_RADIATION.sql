-- « Radiation d'une entreprise » (PROC_RADIATION : RA1, RB1, RB2, RD1 et RADAC de RIG v2), lot 9 du plan-9ec7f16d, 23/12/2026. Joue apres PROC_IMMAT, PROC_IMMATPP, PROC_IMMATSEC (articles,
-- client L11DEPOT, inscrit personne physique) et PROC_EDI_MOF (adresse 9120001). Identifiants 91201xx, noms fictifs. Le dossier porte le numero de sa demande.
--   9120101 RA1 A1 commercant (guichet unique) ; 9120102 RB1 B1 dissoute, avec actes ; 9120103 RB2 secondaire ; 9120104 RD1 societe civile ; 9120105 RADAC agent commercial ;
--   9120106 RA1 reclamee puis validee ; 9120107 RB1 d'un dossier deja radie ; 9120108 RB1 supprimee, pas une ligne ; 9120109 RB1 absorbee ; 9120110 RA1 refusee.
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_DATE_CESSATION_ACTIVITE') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_DATE_CESSATION_ACTIVITE datetime NULL;
IF COL_LENGTH('v2.BODACC_RCS_XML', 'BDCRCX_RADIATION') IS NULL ALTER TABLE v2.BODACC_RCS_XML ADD BDCRCX_RADIATION bit NULL;
EXEC sp_executesql N'
MERGE rcs.TypeEvenementRegistre AS c USING (VALUES
    (''RADI'', N''Radiation suite à cessation totale d''''activité'', 1, NULL, NULL, ''B0010'', ''RADPP''), (''RAC'', N''Radiation d''''un agent commercial'', 0, NULL, NULL, NULL, NULL),
    (''RAPM'', N''Radiation de la personne morale'', 1, ''B0020'', ''RADPM'', NULL, NULL), (''RTUPA'', N''Radiation transmission universelle du patrimoine'', 0, ''B0020'', ''RADPM'', NULL, NULL),
    (''RAFU'', N''Radiation de la personne morale par suite de fusion'', 1, ''B0020'', ''RADPM'', NULL, NULL), (''RAPM2'', N''Radiation de la personne morale 2'', 0, NULL, NULL, NULL, NULL),
    (''CESM2'', N''Cessation d''''activité B2 Ets principal'', 0, NULL, ''MODIF'', NULL, NULL)
    ) AS v (c, t, o, pm, cpm, pp, cpp) ON c.Code = v.c
WHEN MATCHED THEN UPDATE SET LibelleDeveloppe = v.t, EstObjetDepot = v.o, RubriqueBodaccMorale = v.pm, CategorieBodaccMorale = v.cpm, RubriqueBodaccPhysique = v.pp, CategorieBodaccPhysique = v.cpp
WHEN NOT MATCHED THEN INSERT (Code, LibelleDeveloppe, EstObjetDepot, RubriqueBodaccMorale, CategorieBodaccMorale, RubriqueBodaccPhysique, CategorieBodaccPhysique) VALUES (v.c, v.t, v.o, v.pm, v.cpm, v.pp, v.cpp);
MERGE rcs.TypeMention AS c USING (VALUES
    (''RADI'', N''Radiation en date du [DATE_RADIATION] - Cessation totale d''''activité à compter du [DATE_CESSATION]''),
    (''RAPM'', N''Radiation en date du [DATE_RADIATION] - Clôture des opérations de liquidation [DATE_EFFET] (Assemblée générale[DATE_AG]).''),
    (''RAPM2'', N''Radiation en date du [DATE_RADIATION] par suite de cessation complète d''''activité, dans le ressort du Tribunal où la société est immatriculée à titre secondaire, à compter du [DATE_EFFET]''),
    (''RAFU'', N''Radiation en date du [DATE_RADIATION] par suite de [FUSION_SCISSION] : [ENTOUR_INSC]avec date d''''effet au [DATE_EFFET]''),
    (''RTUPA'', N''Radiation par suite de transmission universelle du patrimoine de la société à l''''associé unique à compter du [DATE_EFFET]'')
    ) AS v (c, t) ON c.Code = v.c
WHEN MATCHED THEN UPDATE SET TexteParDefaut = v.t WHEN NOT MATCHED THEN INSERT (Code, Nature, TexteParDefaut) VALUES (v.c, ''O'', v.t);
INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS) SELECT v.c, ''0'' FROM (VALUES (''B0010''), (''B0020'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = v.c);
INSERT INTO rcs.TypeActe (Code, LibelleDeveloppe) SELECT v.c, v.t FROM (VALUES (''AGE'', N''Procès-verbal d''''assemblée générale extraordinaire''), (''CCLO'', N''Comptes de clôture'')) AS v (c, t)
WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeActe WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (9120101, ''Physique''), (9120102, ''Morale''), (9120103, ''Morale''), (9120104, ''Morale''), (9120105, ''Physique''), (9120106, ''Physique''), (9120107, ''Morale''), (9120109, ''Morale''), (9120110, ''Physique'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, Civilite, Denomination, Patronyme, NomUsage, Prenom) VALUES
    (9120101, 9120101, 9120001, ''M.'', NULL, N''RADIE'', N''RADIE'', N''Alain''), (9120102, 9120102, 9120001, ''PM'', N''RADIATION BETA'', NULL, NULL, NULL), (9120103, 9120103, 9120001, ''PM'', N''RADIATION GAMMA'', NULL, NULL, NULL),
    (9120104, 9120104, 9120001, ''PM'', N''SCI RADIATION DELTA'', NULL, NULL, NULL), (9120105, 9120105, 9120001, ''M.'', NULL, N''AGENT'', N''AGENT'', N''Eric''), (9120106, 9120106, 9120001, ''M.'', NULL, N''RECLAME'', N''RECLAME'', N''Fanny''),
    (9120107, 9120107, 9120001, ''PM'', N''RADIATION ETA'', NULL, NULL, NULL), (9120109, 9120109, 9120001, ''PM'', N''RADIATION IOTA'', NULL, NULL, NULL), (9120110, 9120110, 9120001, ''M.'', NULL, N''REFUSE'', N''REFUSE'', N''Guy'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise, DateRadiation, DateCessation) VALUES
    (9120101, 9120101, ''A1'', ''2021A91211'', ''912010104'', ''20210115'', ''C'', 0, ''20210115'', ''1'', 0, 0, 1, 0, 0, NULL, NULL), (9120102, 9120102, ''B1'', ''2015B91212'', ''912010203'', ''20150115'', ''C'', 0, ''20150115'', ''1'', 0, 0, 0, 0, 0, NULL, ''20251130''),
    (9120103, 9120103, ''B2'', ''2016B91213'', ''912010302'', ''20160115'', ''C'', 0, ''20160115'', ''1'', 0, 0, 0, 0, 0, NULL, NULL), (9120104, 9120104, ''D1'', ''2012D91214'', NULL, ''20120115'', ''C'', 0, ''20120115'', ''1'', 0, 0, 0, 0, 0, NULL, NULL),
    (9120105, 9120105, ''AC'', ''2022AC9121'', ''912010500'', ''20220115'', ''C'', 0, ''20220115'', ''1'', 0, 0, 0, 0, 0, NULL, NULL), (9120106, 9120106, ''A1'', ''2020A91216'', ''912010609'', ''20200115'', ''C'', 0, ''20200115'', ''1'', 0, 0, 0, 0, 0, NULL, NULL),
    (9120107, 9120107, ''B1'', ''2010B91217'', ''912010708'', ''20100115'', ''C'', 0, ''20100115'', ''5'', 0, 0, 0, 0, 0, ''20260105'', ''20260105''),
    (9120109, 9120109, ''B1'', ''2011B91219'', ''912010906'', ''20110115'', ''C'', 0, ''20110115'', ''1'', 0, 0, 0, 0, 0, NULL, NULL), (9120110, 9120110, ''A1'', ''2019A91220'', ''912011003'', ''20190115'', ''C'', 0, ''20190115'', ''1'', 0, 0, 0, 0, 0, NULL, NULL);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO v2.INSCRIT_PP (INSPP_ID_INSPP, INSPP_ID_DSRCS, INSPP_CIVILITE, INSPP_PATRONYME, INSPP_NOM_USAGE, INSPP_PRENOMS_ETAT_CIVIL, INSPP_CONJOINT_COLLABO, INSPP_ETAT_INFO, INSPP_TUTELLE, INSPP_CURATELLE, INSPP_CONJOINT_SALARIE, INSPP_FORAIN) VALUES
    (9120101, 9120101, ''MR'', ''RADIE'', ''RADIE'', ''Alain Marc'', 0, ''1'', 0, 0, 0, 0), (9120105, 9120105, ''MR'', ''AGENT'', ''AGENT'', ''Eric'', 0, ''1'', 0, 0, 0, 0), (9120106, 9120106, ''MME'', ''RECLAME'', ''RECLAME'', ''Fanny'', 0, ''1'', 0, 0, 0, 0);
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME, ETBLS_NUM_ORDRE) VALUES
    (9120111, 9120001, 9120101, ''EPP'', 0, 1), (9120121, 9120001, 9120102, ''SPM'', 0, 1), (9120122, 9120001, 9120102, ''EPM'', 0, 1), (9120131, 9120001, 9120103, ''SPM'', 0, 1), (9120132, 9120001, 9120103, ''ESM'', 0, 1),
    (9120141, 9120001, 9120104, ''SPM'', 0, 1), (9120142, 9120001, 9120104, ''EPM'', 0, 1), (9120151, 9120001, 9120105, ''APA'', 0, 1), (9120161, 9120001, 9120106, ''EPP'', 0, 1), (9120171, 9120001, 9120107, ''SPM'', 0, 1),
    (9120191, 9120001, 9120109, ''SPM'', 0, 1), (9120192, 9120001, 9120109, ''EPM'', 0, 1), (9120193, 9120001, 9120109, ''EC'', 0, 2), (9120201, 9120001, 9120110, ''EPP'', 0, 1);
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, NumeroArrivee, DateArrivee, CodeProcessus, EtatAction) VALUES
    (9120101, 9120101, ''26r091211'', DATEADD(day, -2, CONVERT(date, @aujourdhui)), ''RA1'', ''1''), (9120102, 9120102, ''26r091212'', DATEADD(day, -2, CONVERT(date, @aujourdhui)), ''RB1'', ''1''),
    (9120103, 9120103, ''26r091213'', DATEADD(day, -2, CONVERT(date, @aujourdhui)), ''RB2'', ''1''), (9120105, 9120105, ''26r091215'', DATEADD(day, -2, CONVERT(date, @aujourdhui)), ''RADAC'', ''1'');
SET IDENTITY_INSERT rcs.Action OFF;
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_EN_COURS, DMND_ID_DSRCS, DMND_ID_ACTRC, DMND_NUM_LIAISON) VALUES
    (9120101, ''D2691201101'', ''RADIE Alain'', ''Q'', ''RA1'', DATEADD(day, -2, @aujourdhui), 0, 9120101, 9120101, ''J00269120101''), (9120102, ''D2691201102'', ''RADIATION BETA'', ''Q'', ''RB1'', DATEADD(day, -3, @aujourdhui), 0, 9120102, 9120102, ''J00269120102''),
    (9120103, ''D2691201103'', ''RADIATION GAMMA'', ''Q'', ''RB2'', DATEADD(day, -4, @aujourdhui), 0, 9120103, 9120103, ''J00269120103''), (9120104, ''D2691201104'', ''SCI RADIATION DELTA'', ''A'', ''RD1'', DATEADD(day, -5, @aujourdhui), 0, 9120104, NULL, NULL),
    (9120105, ''D2691201105'', ''AGENT Eric'', ''Q'', ''RADAC'', DATEADD(day, -6, @aujourdhui), 0, 9120105, 9120105, ''J00269120105''), (9120106, ''D2691201106'', ''RECLAME Fanny'', ''A'', ''RA1'', DATEADD(day, -7, @aujourdhui), 0, 9120106, NULL, NULL),
    (9120107, ''D2691201107'', ''RADIATION ETA'', ''A'', ''RB1'', DATEADD(day, -8, @aujourdhui), 0, 9120107, NULL, NULL), (9120109, ''D2691201109'', ''RADIATION IOTA'', ''A'', ''RB1'', DATEADD(day, -10, @aujourdhui), 0, 9120109, NULL, NULL), (9120110, ''D2691201110'', ''REFUSE Guy'', ''A'', ''RA1'', DATEADD(day, -11, @aujourdhui), 0, 9120110, NULL, NULL), (9120108, ''D2691201108'', ''RADIATION SUPPRIMEE'', ''X'', ''RB1'', DATEADD(day, -9, @aujourdhui), 0, 9120107, NULL, NULL);
', N'@aujourdhui datetime', @aujourdhui;
