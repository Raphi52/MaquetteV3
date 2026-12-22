-- Jeu Apres de « Injonctions comptes annuels » (PROC_DCA_INJ), pose JUSTE AVANT Jeux/Apres/PROC_DCA_INJ.gestes (Program.cs, lot 49 du
-- plan-0b5d53ce, 12/12/2026) : l'injonction FACTUREE d'une nature reglee « Facturer ».
-- RIG v2 du 02/12/2026 (PROC_ISURV.cs:567-568) : « seul un mode de facturation explicitement paramétré à "Facturer" génère une facture » ;
-- NatureDiligence.ModeFacturation lit le reglage ModeFactu (CritereMetier, NatureDiligence.parametre.cs:304-330). Dans RIG_DEV (R10 du
-- chef, 12/12/2026) : SDCA, SDUREE, SADIRPM, SDEADBE, SDEADPM, SDENODI, SFORMDIR en F ; SDBE, SAGREM, SASSOSCI, SPERT, SRCAP en T.
-- Le banc regle deja SDCA en F (PROC_DBE_INJ.sql) mais l'evenement DCAI18 de son type de decision OPDCA18 n'a aucun article : aucune
-- injonction des jeux ordinaires n'est facturee ni tarifee. Ici, et ici seulement (sinon toutes le seraient, et les numeros de facture des
-- jeux suivants decaleraient) :
--   - DCAI18 recoit l'article 26-2 (CEP_ARTICLE de type « I », comme DCAINJF -> 16-TDCAINJF dans RIG_DEV) ;
--   - 1800613 « INJ NU SAS » a enjoindre, comme 1800605 (PROC_DCA_RELANCE.sql) : forme D18A, siege SPM (adresse 1800788), gerant GER18,
--     relance 1 echue hier, exercice 2023 en retard.
-- Le jumeau « Tarifer » (SDBE en T) : Jeux/Apres/PROC_DBE_INJ.sql et .gestes.
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1800613, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination) VALUES (1800613, 1800613, '518006613', NULL, N'INJ NU SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise)
VALUES (1800613, 1800613, 'B1', '2026B18613', '518006613', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES (1800613, 1800613, NULL, 'SDCA', '1', '2', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, BoitePostale, Cedex) VALUES
    (1800788, '13', NULL, 'RUE', 'DU SIEGE NU', '80000', 'AMIENS', 'FRA', NULL, NULL);
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO v2.INSCRIT_PM (INSPM_ID_DSRCS, INSPM_FORME_JURIDIQUE_UTI, INSPM_DATE_DISSOLUTION, INSPM_DENOMINATION_USAGE) VALUES (1800613, 'D18A', NULL, 'INJ NU');
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME) VALUES (1800788, 1800788, 1800613, 'SPM', 0);
SET IDENTITY_INSERT rcs.Diligence ON; INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES (1800713, 1800613, 'SDCA', '1', '2'); SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON; INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance,
    IdInstance, EstFacturee, Auteur, Intervenant)
VALUES (1800733, 1800713, 1, DATEADD(DAY, -31, @aujourdhui), DATEADD(DAY, -1, @aujourdhui), 'S', NULL, 0, '3', '1'); SET IDENTITY_INSERT rcs.Relance OFF;
INSERT INTO v2.EXERCICE (EXRCC_ID_EXRCC, EXRCC_DATE_CLOTURE, EXRCC_ID_DSRCS, EXRCC_ID_DLGRC, EXRCC_ID_DMND_RECLA, EXRCC_DEPOSE,
    EXRCC_NON_APPROBATION_COMPTES, EXRCC_LIMITE_DEPOT, EXRCC_ETAT_DCA)
VALUES (1800753, '20231231', 1800613, 1800713, NULL, 0, 0, DATEADD(DAY, -500, @aujourdhui), '22');
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT) VALUES (1800773, 1800613, 1, 0, 'GER18');
INSERT INTO v2.DIRIGEANT_PP (DRGPP_ID_DRGPP, DRGPP_ID_DRGNT, DRGPP_CIVILITE, DRGPP_PATRONYME, DRGPP_PRENOM_USAGE) VALUES (1800773, 1800773, 'MR', 'NUGERANT', 'Noe');
INSERT INTO v2.CEP_ARTICLE (CEPAR_ID_CEPAR, CEPAR_CODE_EVE_PRO, CEPAR_TYPE_EP, CEPAR_CODE_ARTICLE, CEPAR_NOMBRE, CEPAR_CONDITION, CEPAR_NUM_ORDRE)
VALUES (2601654, 'DCAI18', 'I', '26-2', '1', NULL, 1);

-- =====================================================================================================================================
-- « FACTURER LES ORDONNANCES » (lot 4 du plan-2e5c5f29, 21/12/2026 ; Serveur/Socle/EcransGeneres/OrdonnancesPresidentV2.cs), blocs 2 a 8
-- des gestes. Cinq injonctions SDCA du banc (code POP18, injonction OPDCA18 : reglages ISURV de PROC_DBE_INJ.sql), chacune sa societe,
-- sa diligence SDCA et sa relance IDCA qui porte l'instance (InjonctionsIsurv) :
--   1296041, 1296042, 1296043 : l'astreinte liquidee (OPDCAASTRE, decision posterieure a l'injonction), rien de facture -- la SERIE du
--     bloc 6 ; 41 porte aussi la demande OPE FACTUREE de l'injonction elle-meme (1296096) : la regle ne la compte pas ; 43 est tenue par la
--     MJUD EN COURS d'un collegue (1296090) : refusee seule, en rouge ;
--   1296044 : encore a l'injonction (OPDCA18 seule) -- refus « pas d'ordonnance » (bloc 4) ;
--   1296045 : astreinte deja facturee par une MJUD (1296095) -- refus « deja facturee » (bloc 5).
-- Comme RIG_DEV (OrdonnancesPresidentV2.cs, constats) : le president en demandeur (sans adresse), la societe en defenderesse avec son
-- client (celui de l'injonction) et l'adresse de son siege ; saisine du 15/10/2025 (tarif 24-). Les tarifs de la facture d'astreinte de
-- RIG_DEV (lus le 21/12/2026) : le titre 24-DCAINJF_ASTR « Procédure injonction dca : liquidation astreinte » (TI, 0), compose de 24-12 x 2,
-- 24-23, 24-35, 24-53, 24-9. Le x 2 date de la demande ARTICLE D2607801279 « Modification de la composition de l'article 24-DCAINJF_ASTR
-- (id 6171) » du 19/03/2026 15:33 (21- et 26- dans la meme minute, D2607801278 et D2607801280) : les 815 factures du titre jusqu'au
-- 06/03/2026 portent 24-12 x 1, les 18 factures MJUD qui suivent (26-018367 a 26-018387, 19/03/2026, jusqu'a la fin de la copie le
-- 24/03/2026) portent 26-12 x 2. RIG v2 applique la composition du jour (Facture.cs:1031-1034, Article.LitComposition) : le banc pose
-- celle de RIG_DEV, x 2, pour que la quantite du composant soit vraiment controlee (bloc 6) ; correspondances 21- -> 24- (01/05/2024, periode 5) -> 26- (02/03/2026, periode 6). 24-12, 24-35 (PROC_GCONV.sql),
-- 24-9 (1313704) et 801 (PROC_DCA.sql) sont deja la.
-- Le reglage d'edition de la facture : PROC_CINS.sql le pose en colonnes, SANS sa liste PRMED_LISTE, que RIG_DEV porte et que la V3 lit
-- (EditionsEvenementV2.ReglageAsync : CODE_MAQUETTE, CODE_PROCESSUS...) ; la liste de RIG_DEV (PARAMETRE_EDITION LOT2_FACTURE, lue le 21/12/2026).
UPDATE v2.PARAMETRE_EDITION SET PRMED_LISTE = N'<PARAMETRES NON_SUPPRESSIBLE="0" GROUPAGE_AUTOMATIQUE="0" NE_PAS_GENERER="0" AGRAFAGE="0" READ_ONLY="0" LIBELLE_DOCUMENT="Facture" AFFICHER_AVANT_IMPRESSION="0" IMPRESSION="1" NOMBRE_EXEMPLAIRES="1" TYPE_GENERATION="RIG_LOT_UN" RECTO_VERSO="0" CODE_MAQUETTE="FACT_3_IMP" CODE_PROCESSUS="FACT" />'
WHERE PRMED_CODE = 'LOT2_FACTURE' AND NULLIF(CAST(PRMED_LISTE AS nvarchar(max)), N'') IS NULL;
IF NOT EXISTS (SELECT 1 FROM v2.TYPE_DECISION WHERE R_TYPEDECISI_VALEUR = 'OPDCAASTRE')
    INSERT INTO v2.TYPE_DECISION (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_ACCEPTE, R_TYPEDECISI_CODE_EVE_PRO)
    VALUES ('OPDCAASTRE', 'G38 DCA ASTR 3000', 1, 'DCAASTR30');
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
    ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (1296861, '21-DCAINJF_ASTR', N'Procédure injonction dca : liquidation astreinte', 0, 'TI', '20221027', 'A', '21-DCAINJF_ASTR', 2300191),
    (1296862, '24-DCAINJF_ASTR', N'Procédure injonction dca : liquidation astreinte', 0, 'TI', '20230101', 'A', '24-DCAINJF_ASTR', 2300191),
    (1296864, '24-53', N'Certificat négatif d''immatriculation, la communication d''act', 1.08, 'PR', '20230101', 'A', '24-53', 2300191);
-- 24-23 : le meme que Apres/PROC_DBE_INJ.sql (joue avant, la composition de 24-DBEINJF_NPAI), pose par le premier des deux.
IF NOT EXISTS (SELECT 1 FROM v2.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = '24-23')
    INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION,
        ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR)
    VALUES (1296863, '24-23', N'Ordonnances autres que référés et injonctions de payer.', 6.36, 'PR', '20230101', 'A', '24-23', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE)
SELECT 1296862, a.ARTCL_ID_ARTCL, c.q FROM (VALUES ('24-12', 2), ('24-23', 1), ('24-35', 1), ('24-53', 1), ('24-9', 1)) AS c(code, q)
CROSS APPLY (SELECT TOP (1) ARTCL_ID_ARTCL FROM v2.ARTICLE WHERE ARTCL_CODE_ARTICLE_RIG = c.code ORDER BY ARTCL_DATE_APPLICATION DESC, ARTCL_ID_ARTCL) AS a;
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (1296871, '21-DCAINJF_ASTR', '24-DCAINJF_ASTR', '20240501', 'R-21-DCAINJF_ASTR', 5), (1296872, '24-DCAINJF_ASTR', '26-DCAINJF_ASTR', '20260302', 'R-21-DCAINJF_ASTR', 6);
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire) VALUES
    (1296001, '512960001', 'PM', N'ASTREINTE UN SAS', 'C', 0), (1296002, '512960002', 'PM', N'ASTREINTE DEUX SAS', 'C', 0),
    (1296003, '512960003', 'PM', N'ASTREINTE TROIS SAS', 'C', 0), (1296004, '512960004', 'PM', N'INJONCTION QUATRE SAS', 'C', 0),
    (1296005, '512960005', 'PM', N'ASTREINTE CINQ SAS', 'C', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise) VALUES
    (1296001, 1296001, 'B1', '2026B96001', '512960001', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
    (1296002, 1296002, 'B1', '2026B96002', '512960002', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
    (1296003, 1296003, 'B1', '2026B96003', '512960003', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
    (1296004, 1296004, 'B1', '2026B96004', '512960004', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0),
    (1296005, 1296005, 'B1', '2026B96005', '512960005', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES
    (1296001, 1296001, NULL, 'SDCA', '1', '2', 0), (1296002, 1296002, NULL, 'SDCA', '1', '2', 0), (1296003, 1296003, NULL, 'SDCA', '1', '2', 0),
    (1296004, 1296004, NULL, 'SDCA', '1', '2', 0), (1296005, 1296005, NULL, 'SDCA', '1', '2', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
SET IDENTITY_INSERT rec.Adresse ON;
INSERT INTO rec.Adresse (Id, NumeroVoie, ComplementNumero, TypeVoie, NomVoie, CodePostal, Localite, Pays, BoitePostale, Cedex, EtatInfo) VALUES
    (1296031, '1', NULL, 'RUE', 'DE L''ASTREINTE', '38000', 'GRENOBLE', 'FRA', NULL, NULL, 'C'), (1296032, '2', NULL, 'RUE', 'DE L''ASTREINTE', '38000', 'GRENOBLE', 'FRA', NULL, NULL, 'C'),
    (1296033, '3', NULL, 'RUE', 'DE L''ASTREINTE', '38000', 'GRENOBLE', 'FRA', NULL, NULL, 'C'), (1296034, '4', NULL, 'RUE', 'DE L''ASTREINTE', '38000', 'GRENOBLE', 'FRA', NULL, NULL, 'C'),
    (1296035, '5', NULL, 'RUE', 'DE L''ASTREINTE', '38000', 'GRENOBLE', 'FRA', NULL, NULL, 'C');
SET IDENTITY_INSERT rec.Adresse OFF;
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Type, Statut, EstComptePc, EstCompteWeb) VALUES
    (1296051, 'AST41', '1296051', N'ASTREINTE UN SAS', 'D', 'A', 0, 0), (1296052, 'AST42', '1296052', N'ASTREINTE DEUX SAS', 'D', 'A', 0, 0),
    (1296053, 'AST43', '1296053', N'ASTREINTE TROIS SAS', 'D', 'A', 0, 0), (1296054, 'INJ44', '1296054', N'INJONCTION QUATRE SAS', 'D', 'A', 0, 0),
    (1296055, 'AST45', '1296055', N'ASTREINTE CINQ SAS', 'D', 'A', 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, CodePostal, Localite, Pays, ParDefaut) VALUES
    (1296051, N'1 RUE DE L''ASTREINTE', '38000', 'GRENOBLE', 'FRA', 1), (1296052, N'2 RUE DE L''ASTREINTE', '38000', 'GRENOBLE', 'FRA', 1),
    (1296053, N'3 RUE DE L''ASTREINTE', '38000', 'GRENOBLE', 'FRA', 1), (1296054, N'4 RUE DE L''ASTREINTE', '38000', 'GRENOBLE', 'FRA', 1),
    (1296055, N'5 RUE DE L''ASTREINTE', '38000', 'GRENOBLE', 'FRA', 1);
-- rcs.Diligence et rcs.Relance ont une cle IDENTITY depuis RCS-002 (main d224b6df) : leurs numeros sont poses par IDENTITY_INSERT.
SET IDENTITY_INSERT rcs.Diligence ON;
INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES
    (1296011, 1296001, 'SDCA', '1', '4'), (1296012, 1296002, 'SDCA', '1', '4'), (1296013, 1296003, 'SDCA', '1', '4'),
    (1296014, 1296004, 'SDCA', '1', '4'), (1296015, 1296005, 'SDCA', '1', '4');
SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON;
INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance,
    IdInstance, EstFacturee, Auteur, Intervenant) VALUES
    (1296021, 1296011, 2, '20251015', NULL, 'IDCA', 1296041, 0, '4', '1'), (1296022, 1296012, 2, '20251015', NULL, 'IDCA', 1296042, 0, '4', '1'),
    (1296023, 1296013, 2, '20251015', NULL, 'IDCA', 1296043, 0, '4', '1'), (1296024, 1296014, 2, '20251015', NULL, 'IDCA', 1296044, 0, '4', '1'),
    (1296025, 1296015, 2, '20251015', NULL, 'IDCA', 1296045, 0, '4', '1');
SET IDENTITY_INSERT rcs.Relance OFF;
EXEC sp_executesql N'
INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE) VALUES
    (1296061, ''20251015'', ''Injonction B4 41''), (1296062, ''20251015'', ''Injonction B4 42''), (1296063, ''20251015'', ''Injonction B4 43''),
    (1296064, ''20251015'', ''Injonction B4 44''), (1296065, ''20251015'', ''Injonction B4 45'');
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NUM_REP_GENERAL, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_CODE_ACTE_PROCE,
    INSTN_DATE_ACTE, INSTN_DATE_SAISINE_GREFFE, INSTN_DATE_ENROLEMENT, INSTN_IP_EUROPEENNE, INSTN_TYPE_INSTANCE, INSTN_TOP_EXPERIAN, INSTN_ID_AFFRE,
    INSTN_NUMERO_SOURCE) VALUES
    (1296041, ''L4OP00041'', ''2696300041'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # ASTREINTE UN SAS'', ''POP18'', ''QP8'', ''20251015'', ''20251015'', ''20251015'', 0, ''RP'', 0, 1296061, ''S1296041''),
    (1296042, ''L4OP00042'', ''2696300042'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # ASTREINTE DEUX SAS'', ''POP18'', ''QP8'', ''20251015'', ''20251015'', ''20251015'', 0, ''RP'', 0, 1296062, ''S1296042''),
    (1296043, ''L4OP00043'', ''2696300043'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # ASTREINTE TROIS SAS'', ''POP18'', ''QP8'', ''20251015'', ''20251015'', ''20251015'', 0, ''RP'', 0, 1296063, ''S1296043''),
    (1296044, ''L4OP00044'', ''2696300044'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # INJONCTION QUATRE SAS'', ''POP18'', ''QP8'', ''20251015'', ''20251015'', ''20251015'', 0, ''RP'', 0, 1296064, ''S1296044''),
    (1296045, ''L4OP00045'', ''2696300045'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # ASTREINTE CINQ SAS'', ''POP18'', ''QP8'', ''20251015'', ''20251015'', ''20251015'', 0, ''RP'', 0, 1296065, ''S1296045'');
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_NOM, PRT_QUALIF_PARTIE, PRT_ID_DSRCS, PRT_ID_ADRBS, PRT_ID_CLIEN) VALUES
    (1296101, 1296041, 1, ''MR'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', ''D'', NULL, NULL, NULL),
    (1296102, 1296041, 2, ''PM'', N''ASTREINTE UN SAS'', N''ASTREINTE UN SAS'', ''F'', 1296001, 1296031, 1296051),
    (1296103, 1296042, 1, ''MR'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', ''D'', NULL, NULL, NULL),
    (1296104, 1296042, 2, ''PM'', N''ASTREINTE DEUX SAS'', N''ASTREINTE DEUX SAS'', ''F'', 1296002, 1296032, 1296052),
    (1296105, 1296043, 1, ''MR'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', ''D'', NULL, NULL, NULL),
    (1296106, 1296043, 2, ''PM'', N''ASTREINTE TROIS SAS'', N''ASTREINTE TROIS SAS'', ''F'', 1296003, 1296033, 1296053),
    (1296107, 1296044, 1, ''MR'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', ''D'', NULL, NULL, NULL),
    (1296108, 1296044, 2, ''PM'', N''INJONCTION QUATRE SAS'', N''INJONCTION QUATRE SAS'', ''F'', 1296004, 1296034, 1296054),
    (1296109, 1296045, 1, ''MR'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', ''D'', NULL, NULL, NULL),
    (1296110, 1296045, 2, ''PM'', N''ASTREINTE CINQ SAS'', N''ASTREINTE CINQ SAS'', ''F'', 1296005, 1296035, 1296055);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION) VALUES
    (1296071, 1296041, 1, ''20251015'', ''20251015'', ''OPDCA18''), (1296072, 1296042, 1, ''20251015'', ''20251015'', ''OPDCA18''),
    (1296073, 1296043, 1, ''20251015'', ''20251015'', ''OPDCA18''), (1296074, 1296044, 1, ''20251015'', ''20251015'', ''OPDCA18''),
    (1296075, 1296045, 1, ''20251015'', ''20251015'', ''OPDCA18''),
    (1296081, 1296041, 2, ''20260306'', ''20260306'', ''OPDCAASTRE''), (1296082, 1296042, 2, ''20260306'', ''20260306'', ''OPDCAASTRE''),
    (1296083, 1296043, 2, ''20260306'', ''20260306'', ''OPDCAASTRE''), (1296085, 1296045, 2, ''20260306'', ''20260306'', ''OPDCAASTRE'');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_ID_AFFRE, DMND_DATE_CREATION, DMND_NOM,
    DMND_NOM_UTILISATEUR, DMND_FACTURE) VALUES
    (1296090, ''D2696300090'', ''I'', ''MJUD'', 1, 1296063, @aujourdhui, N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # ASTREINTE TROIS SAS'', ''COLLEGUE B4'', 0),
    (1296095, ''D2696300095'', ''V'', ''MJUD'', 0, 1296065, ''20260310'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # ASTREINTE CINQ SAS'', ''COLLEGUE B4'', 1),
    (1296096, ''D2696300096'', ''V'', ''OPE'', 0, 1296061, ''20251015'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # ASTREINTE UN SAS'', ''COLLEGUE B4'', 1);
INSERT INTO v2.DOSSIER_DEMANDE (DSSDM_ID_DSSDM, DSSDM_ID_DMND, DSSDM_CODE_SEQUENCEUR, DSSDM_VALEUR_SEQUENCEUR) VALUES
    (1296091, 1296090, ''2J'', ''1296043''), (1296097, 1296095, ''2J'', ''1296045''), (1296098, 1296096, ''2J'', ''1296041'');', N'@aujourdhui datetime', @aujourdhui;

-- 1296046 : le retrait du role OPRETDCA rendu au DEPOT, la surveillance PAYEE AU DEPOT (FT 18040, RegularisationInjonctionV2) : la demande DCA
-- facturee (1296099) est passee dans l'affaire de l'injonction, SANS lien 2J a l'instance -- refus « deja facturee » (bloc 5 bis). RIG_DEV : 102 des
-- 507 ordonnances que le seul lien 2J laisserait a facturer sont ainsi payees au depot (OrdonnancesPresidentV2.cs, la regle).
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire) VALUES (1296006, '512960006', 'PM', N'DEPOT SIX SAS', 'C', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise) VALUES
    (1296006, 1296006, 'B1', '2026B96006', '512960006', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES (1296006, 1296006, NULL, 'SDCA', '1', '2', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
SET IDENTITY_INSERT rcs.Diligence ON;
INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES (1296016, 1296006, 'SDCA', '9', '4');
SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON;
INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance,
    IdInstance, EstFacturee, Auteur, Intervenant) VALUES (1296026, 1296016, 2, '20251015', NULL, 'IDCA', 1296046, 0, '4', '1');
SET IDENTITY_INSERT rcs.Relance OFF;
EXEC sp_executesql N'
INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE) VALUES (1296066, ''20251015'', ''Injonction B4 46'');
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NUM_REP_GENERAL, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_CODE_ACTE_PROCE,
    INSTN_DATE_ACTE, INSTN_DATE_SAISINE_GREFFE, INSTN_DATE_ENROLEMENT, INSTN_IP_EUROPEENNE, INSTN_TYPE_INSTANCE, INSTN_TOP_EXPERIAN, INSTN_ID_AFFRE,
    INSTN_NUMERO_SOURCE) VALUES
    (1296046, ''L4OP00046'', ''2696300046'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # DEPOT SIX SAS'', ''POP18'', ''QP8'', ''20251015'', ''20251015'', ''20251015'', 0, ''RP'', 0, 1296066, ''S1296046'');
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_NOM, PRT_QUALIF_PARTIE, PRT_ID_DSRCS, PRT_ID_ADRBS, PRT_ID_CLIEN) VALUES
    (1296111, 1296046, 1, ''MR'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', ''D'', NULL, NULL, NULL),
    (1296112, 1296046, 2, ''PM'', N''DEPOT SIX SAS'', N''DEPOT SIX SAS'', ''F'', 1296006, 1296035, 1296055);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION) VALUES
    (1296076, 1296046, 1, ''20251015'', ''20251015'', ''OPDCA18''), (1296086, 1296046, 2, ''20260115'', ''20260115'', ''OPRETDCA'');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_ID_AFFRE, DMND_ID_DSRCS, DMND_DATE_CREATION,
    DMND_NOM, DMND_NOM_UTILISATEUR, DMND_FACTURE) VALUES
    (1296099, ''D2696300099'', ''V'', ''DCA'', 0, 1296066, 1296006, ''20260115'', N''DEPOT SIX SAS'', ''COLLEGUE B4'', 1);';

-- 1296047 (lot 7 du plan-2e5c5f29, 22/12/2026) : l'astreinte FACTUREE par une MJUD dont DMND_FACTURE est reste a 0 (1296093 : sa facture
-- BANC-2696300093 existe) -- refus « deja facturee » (bloc 5 ter). RIG_DEV : 45 des 2 305 MJUD facturees depuis 2025 ont l'indicateur a 0, dont
-- D2534501988 (facture 25-087435) de l'instance 487548 ; par l'indicateur seul, 47 des 611 ordonnances de la regle etaient deja facturees.
SET IDENTITY_INSERT rec.Entreprise ON;
INSERT INTO rec.Entreprise (Id, Siren, Civilite, Denomination, EtatInfo, FicheSommaire) VALUES (1296007, '512960007', 'PM', N'ASTREINTE SEPT SAS', 'C', 0);
SET IDENTITY_INSERT rec.Entreprise OFF;
SET IDENTITY_INSERT rec.DossierRcs ON;
INSERT INTO rec.DossierRcs (Id, IdEntreprise, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation,
    ProvisoirementSans, CompteurMaj, DateMaj, EtatDossier, EtatInfo, InscritRegistreMetiers, ModificationInterne,
    SirenProvisoire, Accre, AutoEntrepreneur, Eirl, AutoEntrepreneurRegularise) VALUES
    (1296007, 1296007, 'B1', '2026B96007', '512960007', '20180101', 'C', 0, 0, '20180101', 'A', 'C', 0, 0, 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rec.DossierRcs OFF;
SET IDENTITY_INSERT rec.ActionRegistre ON;
INSERT INTO rec.ActionRegistre (Id, IdDossier, IdDepot, CodeProcessus, EtatInfo, EtatAction, SurNotification) VALUES (1296007, 1296007, NULL, 'SDCA', '1', '2', 0);
SET IDENTITY_INSERT rec.ActionRegistre OFF;
SET IDENTITY_INSERT rcs.Diligence ON;
INSERT INTO rcs.Diligence (Id, IdActionRcs, NatureDiligence, EtatDiligence, EtatRelance) VALUES (1296017, 1296007, 'SDCA', '1', '4');
SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON;
INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, DateRelance, DateLimite, TypeRelance,
    IdInstance, EstFacturee, Auteur, Intervenant) VALUES (1296027, 1296017, 2, '20251015', NULL, 'IDCA', 1296047, 0, '4', '1');
SET IDENTITY_INSERT rcs.Relance OFF;
EXEC sp_executesql N'
INSERT INTO v2.AFFAIRE (AFFRE_ID_AFFRE, AFFRE_DATE_CREATION, AFFRE_LIBELLE) VALUES (1296067, ''20251015'', ''Injonction B4 47'');
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NUM_REP_GENERAL, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_CODE_ACTE_PROCE,
    INSTN_DATE_ACTE, INSTN_DATE_SAISINE_GREFFE, INSTN_DATE_ENROLEMENT, INSTN_IP_EUROPEENNE, INSTN_TYPE_INSTANCE, INSTN_TOP_EXPERIAN, INSTN_ID_AFFRE,
    INSTN_NUMERO_SOURCE) VALUES
    (1296047, ''L4OP00047'', ''2696300047'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # ASTREINTE SEPT SAS'', ''POP18'', ''QP8'', ''20251015'', ''20251015'', ''20251015'', 0, ''RP'', 0, 1296067, ''S1296047'');
INSERT INTO v2.PARTIE (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_NOM, PRT_QUALIF_PARTIE, PRT_ID_DSRCS, PRT_ID_ADRBS, PRT_ID_CLIEN) VALUES
    (1296113, 1296047, 1, ''MR'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC'', ''D'', NULL, NULL, NULL),
    (1296114, 1296047, 2, ''PM'', N''ASTREINTE SEPT SAS'', N''ASTREINTE SEPT SAS'', ''F'', 1296007, 1296035, 1296055);
INSERT INTO v2.DECISION_JUDICIAIRE (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION) VALUES
    (1296077, 1296047, 1, ''20251015'', ''20251015'', ''OPDCA18''), (1296087, 1296047, 2, ''20260306'', ''20260306'', ''OPDCAASTRE'');
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_EN_COURS, DMND_ID_AFFRE, DMND_DATE_CREATION, DMND_NOM,
    DMND_NOM_UTILISATEUR, DMND_FACTURE) VALUES
    (1296093, ''D2696300093'', ''V'', ''MJUD'', 0, 1296067, ''20260310'', N''Le PRESIDENT DU TRIBUNAL DE COMMERCE DU BANC # ASTREINTE SEPT SAS'', ''COLLEGUE B4'', 0);
INSERT INTO v2.DOSSIER_DEMANDE (DSSDM_ID_DSSDM, DSSDM_ID_DMND, DSSDM_CODE_SEQUENCEUR, DSSDM_VALEUR_SEQUENCEUR) VALUES (1296094, 1296093, ''2J'', ''1296047'');
INSERT INTO v2.FACTURE (FACTU_NUMERO_FACTURE, FACTU_NUM_DEMANDE, FACTU_ID_CLIEN, FACTU_MONTANT_TTC, FACTU_DATE_CREATION, FACTU_DATE_COMPTABILISATION) VALUES
    (''BANC-2696300093'', ''D2696300093'', 1296055, 35.33, ''20260310'', ''20260311'');';
