-- « Mentions d'office du tribunal » (PROC_EDI_MOF : EDI_MOF et EDI_ROF de RIG v2), « Mention d'office » (PROC_MOF) et « Radiation d'office » (PROC_ROF : ROF et RY) : lot 9 du
-- plan-9ec7f16d, 23/12/2026. Joue apres PROC_DEP.sql (EDI_MOF, CODE_EVE_PRO, EVENEMENT_PROCEDURE). Identifiants 912xxxx, noms fictifs ; evenements de procedure 412xxxx, sous ceux des autres jeux (PROC_EPENATTENTE compte les siens).
--   Dossiers : 9120001 B1 en cours (procedure 9120001) ; 9120002 A1 (procedure 9120002) ; 9120003 B1 deja radie (procedure 9120003) ; 9120004 B1 a cesser ; 9120005 A1 a radier ;
--              9120006 B1 vise par une notification ; 9120007 B1 deja cesse, sans etablissement.
--   EDI_MOF  : 9120001 R du 9120001 ; 9120002 C avec interdiction de 120 mois ; 9120003 R d'un dossier radie ; 9120004 a venir ; 9120005 dossier d'une autre procedure ;
--              9120006 evenement supprime ; 9120007 dossier inconnu ; 9120008 deja inscrite pour son dossier.
IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_CODE_EVENEMENT_RCS') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_CODE_EVENEMENT_RCS varchar(5) NULL;
IF COL_LENGTH('v2.CODE_EVE_PRO', 'R_CODEEVEPRO_CODE_MENTION') IS NULL ALTER TABLE v2.CODE_EVE_PRO ADD R_CODEEVEPRO_CODE_MENTION varchar(5) NULL;
IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_MOF_ENREGISTRE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_MOF_ENREGISTRE bit NULL;
IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_NUM_CHRONO_MOF') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_NUM_CHRONO_MOF varchar(50) NULL;
IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_NUM_CHRONO_ROF') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_NUM_CHRONO_ROF varchar(50) NULL;
IF COL_LENGTH('v2.PROCEDURE_COLLECTIVE', 'PRCLL_ID_DSRCS') IS NULL ALTER TABLE v2.PROCEDURE_COLLECTIVE ADD PRCLL_ID_DSRCS int NULL;
IF OBJECT_ID(N'v2.INFO_CFE') IS NULL
    CREATE TABLE v2.INFO_CFE (INFCF_ID_INFCF int NOT NULL PRIMARY KEY, INFCF_SIGNAL_INCOMPLET bit NOT NULL, INFCF_NON_DIFFUSION_PUBLIC bit NOT NULL,
        INFCF_SIGNATAIRE varchar(120) NULL, INFCF_DATE_SIGNATURE datetime NULL, INFCF_ID_ADRBS_SIGNATAIRE int NULL, INFCF_DENOMINATION_CORRESPONDANCE varchar(100) NULL,
        INFCF_ID_ADRBS_CORRESPONDANCE int NULL);
IF COL_LENGTH('v2.INFO_CFE', 'INFCF_OBSERV_DECLARANT') IS NULL ALTER TABLE v2.INFO_CFE ADD INFCF_OBSERV_DECLARANT varchar(300) NULL;
IF OBJECT_ID(N'v2.PASSAGE_CFE') IS NULL CREATE TABLE v2.PASSAGE_CFE (PSSGC_ID_PSSCF int NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_DATE_MAJ') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_DATE_MAJ datetime NULL;
IF COL_LENGTH('v2.PASSAGE_CFE', 'PSSGC_TYPE_LIASSE_CFE') IS NULL ALTER TABLE v2.PASSAGE_CFE ADD PSSGC_TYPE_LIASSE_CFE varchar(5) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_NUM_ORDRE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_NUM_ORDRE int NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_ETAT_ETBLS_CFE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_ETAT_ETBLS_CFE varchar(5) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_DESTINATION_ETBLS_CFE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_DESTINATION_ETBLS_CFE varchar(5) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_CATEGORIE_ETBLS_CFE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_CATEGORIE_ETBLS_CFE varchar(5) NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_ID_ACTRC_FIN') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_ID_ACTRC_FIN int NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_SUPPRIM_DATE_FIN') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_SUPPRIM_DATE_FIN datetime NULL;
IF COL_LENGTH('v2.ETABLISSEMENT', 'ETBLS_DATE_CES_EMPLOI_SALARIE') IS NULL ALTER TABLE v2.ETABLISSEMENT ADD ETBLS_DATE_CES_EMPLOI_SALARIE datetime NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_NUM_LIAISON') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_NUM_LIAISON varchar(30) NULL;
IF COL_LENGTH('v2.DEMANDE', 'DMND_ID_ACTRC') IS NULL ALTER TABLE v2.DEMANDE ADD DMND_ID_ACTRC int NULL;
EXEC sp_executesql N'
-- Les codes de RIG_DEV : l''evenement au registre (son texte, son objet de depot, ses types de dossier) et la mention (son texte par defaut).
MERGE rcs.TypeEvenementRegistre AS c USING (VALUES
    (''ROIA'', N''Radiation d''''office pour insuffisance d''''actif'', 0, ''A1;B1;C1;D1''), (''MOIG'', N''Interdiction de gérer'', 0, ''A1;B1;C1;D1''),
    (''MOTER'', N''Modification d''''office, dissolution par survenance du terme statutaire'', 1, ''AC;B1;B2;C1;C2;D1;D2''), (''CES40'', N''Cessation d''''office d''''activité (art R 123-125)'', 1, ''A1;A2;AC;B1;B2;C1;C2;D1;D2;I1;I2''), (''MORIA'', N''Immatriculation auprès de l''''ORIAS'', 0, ''A1;A2;AC;B1;B2;D1;D2;I1;I2''),
    (''ROSS'', N''Radiation d''''office (Article L. 613-4 du code de la sécurité sociale)'', 1, ''A1;A2;AC;I1;I2''), (''RATSS'', N''Radiation d''''office suite notification'', 1, ''B1;B2;C1;C2;D1;D2;A2;I2'')
    ) AS v (c, t, o, ty) ON c.Code = v.c
WHEN MATCHED THEN UPDATE SET LibelleDeveloppe = v.t, EstObjetDepot = v.o, TypesRcs = v.ty
WHEN NOT MATCHED THEN INSERT (Code, LibelleDeveloppe, EstObjetDepot, TypesRcs) VALUES (v.c, v.t, v.o, v.ty);
INSERT INTO rcs.TypeMention (Code, Nature, TexteParDefaut) SELECT v.c, ''O'', v.t FROM (VALUES
    (''JCILJ'', N''Clôture pour insuffisance d''''actif''), (''JIG'', N''Interdiction de gérer''),
    (''CES40'', N''Mention d''''office de cessation d''''activité en application de l''''article R 123-125 du code de commerce à compter du [DATE_CESSATION]''),
    (''MOTER'', N''Dissolution par la survenance du terme statutaire à compter du [DATE_DISSOLUTION]''),
    (''IORIA'', N''Immatriculation au registre des intermédiaires en assurance sous le numéro :''),
    (''ROSS'', N''Radiation d''''office en application des articles R. 123-128 du code de commerce et L. 613-4 du code de la sécurité sociale à compter du [DATE_EFFET].''),
    (''ROTSS'', N''Radiation d''''office sur réquisition du Greffier du Greffe du Tribunal de Commerce de [*] par suite du transfert du siège social du [ADR_SIEGE] au [*] à compter du [*].'')
    ) AS v (c, t) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention AS x WHERE x.Code = v.c);
INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_CODE_EVENEMENT_RCS, R_CODEEVEPRO_CODE_MENTION) VALUES
    (''B9CIA'', ''Clôture insuffisance d''''actif'', ''ROIA'', ''JCILJ''), (''B9IG'', ''Interdiction de gérer'', ''MOIG'', ''JIG'');

INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES (''PM''), (''M.'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES (9120001, ''5'', ''R'', ''des Radiations'', ''38000'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (9120001, ''Morale''), (9120002, ''Physique''), (9120003, ''Morale''), (9120004, ''Morale''), (9120005, ''Physique''), (9120006, ''Morale''), (9120007, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, Civilite, Denomination, Patronyme, NomUsage, Prenom) VALUES
    (9120001, 9120001, 9120001, ''PM'', N''OFFICE ALPHA'', NULL, NULL, NULL), (9120002, 9120002, 9120001, ''M.'', NULL, N''OFFICE'', N''OFFICE'', N''Bruno''),
    (9120003, 9120003, 9120001, ''PM'', N''OFFICE GAMMA'', NULL, NULL, NULL), (9120004, 9120004, 9120001, ''PM'', N''OFFICE DELTA'', NULL, NULL, NULL),
    (9120005, 9120005, 9120001, ''M.'', NULL, N''OFFICE'', N''OFFICE'', N''Emile''), (9120006, 9120006, 9120001, ''PM'', N''OFFICE ZETA'', NULL, NULL, NULL),
    (9120007, 9120007, 9120001, ''PM'', N''OFFICE ETA'', NULL, NULL, NULL);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise, DateRadiation, DateCessation) VALUES
    (9120001, 9120001, ''B1'', ''2024B91201'', ''20240115'', ''C'', 0, ''20240115'', ''1'', 0, 0, 0, 0, 0, NULL, NULL), (9120002, 9120002, ''A1'', ''2021A91202'', ''20210115'', ''C'', 0, ''20210115'', ''1'', 0, 0, 0, 0, 0, NULL, NULL),
    (9120003, 9120003, ''B1'', ''2019B91203'', ''20190115'', ''C'', 0, ''20190115'', ''5'', 0, 0, 0, 0, 0, ''20260105'', NULL), (9120004, 9120004, ''B1'', ''2020B91204'', ''20200115'', ''C'', 0, ''20200115'', ''1'', 0, 0, 0, 0, 0, NULL, NULL),
    (9120005, 9120005, ''A1'', ''2022A91205'', ''20220115'', ''C'', 0, ''20220115'', ''1'', 0, 0, 1, 0, 0, NULL, NULL), (9120006, 9120006, ''B1'', ''2017B91206'', ''20170115'', ''C'', 0, ''20170115'', ''1'', 0, 0, 0, 0, 0, NULL, NULL),
    (9120007, 9120007, ''B1'', ''2018B91207'', ''20180115'', ''C'', 0, ''20180115'', ''2'', 0, 0, 0, 0, 0, NULL, ''20250630'');
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME, ETBLS_NUM_ORDRE) VALUES
    (9120011, 9120001, 9120001, ''SPM'', 0, 1), (9120012, 9120001, 9120001, ''EPM'', 0, 1), (9120021, 9120001, 9120002, ''EPP'', 0, 1), (9120031, 9120001, 9120003, ''SPM'', 0, 1),
    (9120041, 9120001, 9120004, ''SPM'', 0, 1), (9120042, 9120001, 9120004, ''EPM'', 0, 1), (9120051, 9120001, 9120005, ''EPP'', 0, 1), (9120061, 9120001, 9120006, ''SPM'', 0, 1);
IF OBJECTPROPERTY(OBJECT_ID(N''v2.PROCEDURE_COLLECTIVE''), ''TableHasIdentity'') = 1 SET IDENTITY_INSERT v2.PROCEDURE_COLLECTIVE ON;
INSERT INTO v2.PROCEDURE_COLLECTIVE (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_ID_DSRCS) VALUES
    (9120001, ''2026RJ9121'', ''OFFICE ALPHA'', 9120001), (9120002, ''2026RJ9122'', ''OFFICE Bruno'', 9120002), (9120003, ''2026RJ9123'', ''OFFICE GAMMA'', 9120003);
IF OBJECTPROPERTY(OBJECT_ID(N''v2.PROCEDURE_COLLECTIVE''), ''TableHasIdentity'') = 1 SET IDENTITY_INSERT v2.PROCEDURE_COLLECTIVE OFF;
INSERT INTO v2.EVENEMENT_PROCEDURE (EVNPR_ID_EVNPR, EVNPR_ID_PRCLL, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_NUM_CHRONO_MOF) VALUES
    (4120001, 9120001, 1, ''B9CIA'', @aujourdhui, NULL), (4120002, 9120002, 1, ''B9IG'', @aujourdhui, NULL), (4120003, 9120003, 1, ''B9CIA'', @aujourdhui, NULL), (4120008, 9120002, 2, ''B9IG'', @aujourdhui, ''F25/091208'');
SET IDENTITY_INSERT rcs.InscriptionRegistre ON;
INSERT INTO rcs.InscriptionRegistre (Id, NumeroChrono, TypeInscription, DateFormalite, EstEnvoyeeInpi) VALUES (9120008, ''F25/091208'', ''M'', ''20251201'', 0);
SET IDENTITY_INSERT rcs.InscriptionRegistre OFF;
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, IdInscriptionRegistre, NumeroArrivee, DateArrivee, CodeProcessus, EtatAction) VALUES
    (9120008, 9120002, 9120008, ''25r091208'', ''20251201'', ''EDI_MOF'', ''2''), (9120009, NULL, NULL, ''26r091209'', DATEADD(day, -3, CONVERT(date, @aujourdhui)), ''RY'', ''1'');
SET IDENTITY_INSERT rcs.Action OFF;
INSERT INTO v2.EDI_MOF (EDIMOF_ID_EDIMOF, EDIMOF_NUM_PC, EDIMOF_NUM_GESTION, EDIMOF_ID_EVEPRO, EDIMOF_CODE_EVE_PRO, EDIMOF_DATE_EFFET, EDIMOF_TYPE_MOF, EDIMOF_TEXTE_MOF, EDIMOF_XML_GENERE,
    EDIMOF_DATE_JUGEMENT, EDIMOF_DUREE_MENTION, EDIMOF_VERIF_MO, EDIMOF_EP_SUPPRIME) VALUES
    (9120001, ''2026RJ9121'', ''2024B91201'', 4120001, ''B9CIA'', ''20260105'', ''R'', ''Jugement prononçant la clôture pour insuffisance d''''actif.'', 0, NULL, NULL, 0, 0),
    (9120002, ''2026RJ9122'', ''2021A91202'', 4120002, ''B9IG'', ''20260106'', ''C'', ''Jugement prononçant une interdiction de gérer de 10 ans.'', 0, ''20260106'', ''120'', 0, 0),
    (9120003, ''2026RJ9123'', ''2019B91203'', 4120003, ''B9CIA'', ''20260107'', ''R'', ''Jugement de clôture du dossier radié.'', 0, NULL, NULL, 0, 0),
    (9120004, ''2026RJ9121'', ''2024B91201'', 4120001, ''B9IG'', DATEADD(day, 9, CONVERT(date, @aujourdhui)), ''C'', ''À venir.'', 0, NULL, NULL, 0, 0),
    (9120005, ''2026RJ9121'', ''2021A91202'', 4120001, ''B9IG'', ''20260108'', ''C'', ''Mauvais dossier.'', 0, NULL, NULL, 0, 0),
    (9120006, ''2026RJ9121'', ''2024B91201'', 4120001, ''B9IG'', ''20260109'', ''C'', ''Supprimé.'', 0, NULL, NULL, 0, 1),
    (9120007, ''2026RJ9121'', ''1900B00000'', 4120001, ''B9IG'', ''20260110'', ''C'', ''Dossier inconnu.'', 0, NULL, NULL, 0, 0),
    (9120008, ''2026RJ9122'', ''2021A91202'', 4120008, ''B9IG'', ''20260111'', ''C'', ''Déjà inscrite.'', 0, NULL, NULL, 0, 0);
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_DENOMINATION_USAGE, INSPM_FORME_JURIDIQUE_UTI, INSPM_BODACC_PUBLIER) VALUES (9120006, ''OFFICE ZETA'', ''SARL'', 1);
-- La notification reçue du greffe du nouveau siège (RY), son action et son numéro de liaison ; une RY supprimée n''est pas une ligne.
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_EN_COURS, DMND_ID_DSRCS, DMND_ID_ACTRC, DMND_NUM_LIAISON) VALUES
    (9120006, ''D2691200006'', ''Notification OFFICE ZETA'', ''Q'', ''RY'', DATEADD(day, -3, @aujourdhui), 0, 9120006, 9120009, ''G92016091206''),
    (9120007, ''D2691200007'', ''Notification SUPPRIMEE'', ''X'', ''RY'', DATEADD(day, -4, @aujourdhui), 0, 9120006, NULL, NULL),
    (9120009, ''D2691200009'', ''Notification RECLAMEE'', ''Q'', ''RY'', DATEADD(day, -5, @aujourdhui), 0, 9120007, NULL, NULL), (9120010, ''D2691200010'', ''Notification REFUSEE'', ''Q'', ''RY'', DATEADD(day, -6, @aujourdhui), 0, 9120007, NULL, NULL),
    (9120004, ''D2691200004'', ''OFFICE ANCIENNE'', ''V'', ''MOF'', ''20260102'', 0, 9120007, NULL, NULL);', N'@aujourdhui datetime', @aujourdhui;
