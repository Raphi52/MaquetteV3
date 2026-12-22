-- Jeu Apres de « Injonctions bénéficiaires » (PROC_DBE_INJ), pose JUSTE AVANT Jeux/Apres/PROC_DBE_INJ.gestes (Program.cs, lot 49 du
-- plan-0b5d53ce, 12/12/2026) : le JUMEAU « Tarifer » de l'injonction facturee (Jeux/Apres/PROC_DCA_INJ.sql). SDBE est reglee en T (comme
-- dans RIG_DEV, PROC_DBE_INJ.sql) : ses frais sont TARIFES, sans facture (PROC_ISURV.cs:567-568 ; ORDOSIGN ou le depot qui regularise les
-- facturent). L'evenement RBEI18 du type de decision OPRBE18 recoit ici l'article 26-2 (CEP_ARTICLE de type « I », comme RBEINJAAF ->
-- 24-DBEINJF dans RIG_DEV) ; le dossier a enjoindre est 1100102, reste « à enjoindre » apres PROC_DBE_INJ.gestes (bloc 7). Il recoit ici
-- son siege SPM (adresse 1800789) : sans adresse, aucune partie n'est facturable et RIG v2 ne tarife rien (« Pas de facture générée »,
-- PROC_ISURV.cs:575 ; mesure au banc du 12/12/2026 : « pas de facture : aucune partie n'a d'adresse »).
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, BoitePostale, Cedex) VALUES
    (1800789, '7', NULL, 'RUE', 'DU SIEGE BETA', '80000', 'AMIENS', 'FRA', NULL, NULL);
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME) VALUES (1800789, 1800789, 1100102, 'SPM', 0);
INSERT INTO v2.CEP_ARTICLE (CEPAR_ID_CEPAR, CEPAR_CODE_EVE_PRO, CEPAR_TYPE_EP, CEPAR_CODE_ARTICLE, CEPAR_NOMBRE, CEPAR_CONDITION, CEPAR_NUM_ORDRE)
VALUES (2601655, 'RBEI18', 'I', '26-2', '1', NULL, 1);

-- =====================================================================================================================================
-- « FACTURER LES ORDONNANCES » des injonctions DBE (lot 4 du plan-2e5c5f29, reprise du 22/12/2026 ; Serveur/Socle/EcransGeneres/
-- OrdonnancesPresidentV2.cs, constat (d)), blocs 2 a 4 des gestes. Trois injonctions SDBE du banc (code INJ18, injonction OPRBE18 : reglages
-- ISURV de PROC_DBE_INJ.sql), chacune sa societe, sa diligence SDBE et sa relance IDBE qui porte l'instance (InjonctionsIsurv) ; leur
-- ordonnance de retrait du role NPAI (OPNPAIDBE) est rendue, rien n'est facture -- la SERIE du bloc 3 ; 1297043 est tenue par la MJUD EN
-- COURS d'un collegue (1297090) : refusee seule, en rouge. Comme RIG_DEV (D2534501962, 2025OP06130 : le president en demandeur, la societe en
-- defenderesse avec son client et son adresse ; saisine 2025, tarif 24-) : le titre 24-DBEINJF_NPAI « Process INJDBE : retrait du rôle suite
-- NPAI » (TI, 0), compose de 24-23, 24-9 et 24-902 ; correspondances 21- -> 24- (01/01/2021, periode 5) -> 26- (02/03/2026, periode 6) ;
-- 24-9 (PROC_CINS.sql) et 24-902 (PROC_GCONV.sql) sont deja la, 24-23 aussi si Apres/PROC_DCA_INJ.sql l'a pose (il se joue apres ce jeu).
-- Le reglage d'edition LOT2_FACTURE recoit ici sa liste de RIG_DEV, comme dans Apres/PROC_DCA_INJ.sql (le premier des deux la pose).
UPDATE v2.PARAMETRE_EDITION SET PRMED_LISTE = N'<PARAMETRES NON_SUPPRESSIBLE="0" GROUPAGE_AUTOMATIQUE="0" NE_PAS_GENERER="0" AGRAFAGE="0" READ_ONLY="0" LIBELLE_DOCUMENT="Facture" AFFICHER_AVANT_IMPRESSION="0" IMPRESSION="1" NOMBRE_EXEMPLAIRES="1" TYPE_GENERATION="RIG_LOT_UN" RECTO_VERSO="0" CODE_MAQUETTE="FACT_3_IMP" CODE_PROCESSUS="FACT" />'
WHERE PRMED_CODE = 'LOT2_FACTURE' AND NULLIF(CAST(PRMED_LISTE AS nvarchar(max)), N'') IS NULL;
IF NOT EXISTS (SELECT 1 FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = 'OPNPAIDBE')
    INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_ACCEPTE, R_TYPEDECISI_CODE_EVE_PRO)
    VALUES ('OPNPAIDBE', N'Ordo.Prés.retrait du rôle LRAR DBE "NPAI"', 1, 'NPAIDBE');
IF NOT EXISTS (SELECT 1 FROM v2.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = '24-23')
    INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
        ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR)
    VALUES (1296863, '24-23', N'Ordonnances autres que référés et injonctions de payer.', 6.36, 'PR', '20230101', 'A', '24-23', 2300191);
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1297861, '21-DBEINJF_NPAI', N'Process INJDBE : retrait du rôle suite NPAI', 0, 'TI', '20241205', 'A', '21-DBEINJF_NPAI', 2300191),
    (1297862, '24-DBEINJF_NPAI', N'Process INJDBE : retrait du rôle suite NPAI', 0, 'TI', '20241205', 'A', '24-DBEINJF_NPAI', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE)
SELECT 1297862, a.ARTCL_ID_ARTCL, c.q FROM (VALUES ('24-23', 1), ('24-9', 1), ('24-902', 1)) AS c(code, q)
CROSS APPLY (SELECT TOP (1) ARTCL_ID_ARTCL FROM v2.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = c.code ORDER BY ARTCL_DATE_APPLICATION DESC, ARTCL_ID_ARTCL) AS a;
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1297871, '21-DBEINJF_NPAI', '24-DBEINJF_NPAI', '20210101', 'R-21-DBEINJF_NPAI', 5), (1297872, '24-DBEINJF_NPAI', '26-DBEINJF_NPAI', '20260302', 'R-21-DBEINJF_NPAI', 6);
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire) VALUES
    (1297001, '512970001', 'PM', N'NPAI UN SAS', 'C', 0), (1297002, '512970002', 'PM', N'NPAI DEUX SAS', 'C', 0), (1297003, '512970003', 'PM', N'NPAI TROIS SAS', 'C', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise) VALUES
    (1297001, 1297001, 'B1', '2026B97001', '512970001', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
    (1297002, 1297002, 'B1', '2026B97002', '512970002', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
    (1297003, 1297003, 'B1', '2026B97003', '512970003', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
    (1297001, 1297001, NULL, 'RDBE', '1', '2', 0), (1297002, 1297002, NULL, 'RDBE', '1', '2', 0), (1297003, 1297003, NULL, 'RDBE', '1', '2', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
SET IDENTITY_INSERT rec.Adresse ON;
INSERT INTO rec.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, BoitePostale, Cedex, EtatInfo) VALUES
    (1297031, '1', NULL, 'RUE', 'DU RETOUR', '80000', 'AMIENS', 'FRA', NULL, NULL, 'C'), (1297032, '2', NULL, 'RUE', 'DU RETOUR', '80000', 'AMIENS', 'FRA', NULL, NULL, 'C'),
    (1297033, '3', NULL, 'RUE', 'DU RETOUR', '80000', 'AMIENS', 'FRA', NULL, NULL, 'C');
SET IDENTITY_INSERT rec.Adresse OFF;
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Type, Statut, EstComptePc, EstCompteWeb) VALUES
    (1297051, 'NPA41', '1297051', N'NPAI UN SAS', 'D', 'A', 0, 0), (1297052, 'NPA42', '1297052', N'NPAI DEUX SAS', 'D', 'A', 0, 0),
    (1297053, 'NPA43', '1297053', N'NPAI TROIS SAS', 'D', 'A', 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, CodePostal, Localite, Pays, ParDefaut) VALUES
    (1297051, N'1 RUE DU RETOUR', '80000', 'AMIENS', 'FRA', 1), (1297052, N'2 RUE DU RETOUR', '80000', 'AMIENS', 'FRA', 1),
    (1297053, N'3 RUE DU RETOUR', '80000', 'AMIENS', 'FRA', 1);
-- rcs.Diligence et rcs.Relance ont une cle IDENTITY depuis RCS-002 (main d224b6df) : leurs numeros sont poses par IDENTITY_INSERT.
SET IDENTITY_INSERT rcs.Diligence ON;
INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES
    (1297011, 1297001, 'SDBE', '1', '4'), (1297012, 1297002, 'SDBE', '1', '4'), (1297013, 1297003, 'SDBE', '1', '4');
SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON;
INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance, IdInstance, EstFacturee, Auteur, Intervenant) VALUES
    (1297021, 1297011, 2, '20251015', NULL, 'IDBE', 1297041, 0, '4', '1'), (1297022, 1297012, 2, '20251015', NULL, 'IDBE', 1297042, 0, '4', '1'),
    (1297023, 1297013, 2, '20251015', NULL, 'IDBE', 1297043, 0, '4', '1');
SET IDENTITY_INSERT rcs.Relance OFF;
EXEC sp_executesql N'
INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE) VALUES
    (1297061, ''20251015'', ''Injonction DBE B4 41''), (1297062, ''20251015'', ''Injonction DBE B4 42''), (1297063, ''20251015'', ''Injonction DBE B4 43'');
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NUM_REP_GENERAL, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_CODE_ACTE_PROCE,
    INSTN_DATE_ACTE, INSTN_DATE_SAISINE_GREFFE, INSTN_DATE_ENROLEMENT, INSTN_IP_EUROPEENNE, INSTN_TYPE_INSTANCE, INSTN_TOP_EXPERIAN, INSTN_ID_AFFRE,
    INSTN_NUMERO_SOURCE) VALUES
    (1297041, ''L4RB00041'', ''2697300041'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE # NPAI UN SAS'', ''INJ18'', ''QP8'', ''20251015'', ''20251015'', ''20251015'', 0, ''RP'', 0, 1297061, ''S1297041''),
    (1297042, ''L4RB00042'', ''2697300042'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE # NPAI DEUX SAS'', ''INJ18'', ''QP8'', ''20251015'', ''20251015'', ''20251015'', 0, ''RP'', 0, 1297062, ''S1297042''),
    (1297043, ''L4RB00043'', ''2697300043'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE # NPAI TROIS SAS'', ''INJ18'', ''QP8'', ''20251015'', ''20251015'', ''20251015'', 0, ''RP'', 0, 1297063, ''S1297043'');
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_NOM, PRT_QUALIF_PARTIE, PRT_ID_DSRCS, PRT_ID_ADRBS, PRT_ID_CLIEN) VALUES
    (1297101, 1297041, 1, ''MR'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE'', ''D'', NULL, NULL, NULL),
    (1297102, 1297041, 2, ''PM'', N''NPAI UN SAS'', N''NPAI UN SAS'', ''F'', 1297001, 1297031, 1297051),
    (1297103, 1297042, 1, ''MR'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE'', ''D'', NULL, NULL, NULL),
    (1297104, 1297042, 2, ''PM'', N''NPAI DEUX SAS'', N''NPAI DEUX SAS'', ''F'', 1297002, 1297032, 1297052),
    (1297105, 1297043, 1, ''MR'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE'', ''D'', NULL, NULL, NULL),
    (1297106, 1297043, 2, ''PM'', N''NPAI TROIS SAS'', N''NPAI TROIS SAS'', ''F'', 1297003, 1297033, 1297053);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION) VALUES
    (1297071, 1297041, 1, ''20251015'', ''20251015'', ''OPRBE18''), (1297072, 1297042, 1, ''20251015'', ''20251015'', ''OPRBE18''),
    (1297073, 1297043, 1, ''20251015'', ''20251015'', ''OPRBE18''),
    (1297081, 1297041, 2, ''20251201'', ''20251201'', ''OPNPAIDBE''), (1297082, 1297042, 2, ''20251201'', ''20251201'', ''OPNPAIDBE''),
    (1297083, 1297043, 2, ''20251201'', ''20251201'', ''OPNPAIDBE'');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_ID_AFFRE, DMND_DATE_CREATION, DMND_NOM,
    DMND_NOM_UTILISATEUR, DMND_FACTURE) VALUES
    (1297090, ''D2697300090'', ''I'', ''MJUD'', 1, 1297063, @aujourdhui, N''Le PRESIDENT DU TRIBUNAL DE COMMERCE # NPAI TROIS SAS'', ''COLLEGUE B4'', 0);
INSERT INTO v2.DOSSIER_DEMANDE (DSSDM_ID_DSSDM, DSSDM_ID_DMND, DSSDM_CODE_SEQUENCEUR, DSSDM_VALEUR_SEQUENCEUR) VALUES
    (1297091, 1297090, ''2J'', ''1297043'');', N'@aujourdhui datetime', @aujourdhui;

-- LE DROIT MJUD (bloc 2 des gestes) : banc.l4.sansdroit (PROC_JCAISSE.sql, role BANC_L4 sans fonction) recoit IDBE en droit direct (ancien
-- systeme) : il ouvre l'ecran, comme un agent de RIG v2 qui a la fonction de l'ecran sans celle de la MJUD. Pose JUSTE AVANT ces gestes : dans
-- les jeux d'avant, il n'a aucune fonction (les refus EDCHQEMIS, JCAISSE, GESTDATE) ; aucun geste joue ensuite en son nom ne vise PROC_DBE_INJ.
INSERT INTO soc.CompteFonction (IdCompte, Fonction, Origine, Detail)
SELECT Id, 'IDBE', 'ancien', 'banc : IDBE sans MJUD' FROM soc.Compte WHERE CompteWindows = 'banc.l4.sansdroit';
