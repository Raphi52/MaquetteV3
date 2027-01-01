-- Jeu de « Relances des surveillances » (PROC_RSURV), pose juste avant ses gestes (PROC_RSURV.gestes). Lot 10 du plan-9ec7f16d, 23/12/2026. Dossiers 14310xx : un type de relance
-- reellement faite dans RIG_DEV depuis 2025 par dossier, et le jumeau que sa requete ecarte. Les requetes SqlSelect sont celles de RIG_DEV (NATURE_DILIGENCE_PARAM, lues dans la copie du
-- 01/12/2026), bornees aux dossiers du jeu ; raccourcies : SASSOSCI (la liste des formes CI), SRCAP (les clauses « RECP » et de l'exercice redresse),
-- SDCA (formes et dirigeants : PROC_DCA_RELANCE.sql les prouve). Celle de SDUREE est posee par PROC_ISURV.sql, joue avant.
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES
    (1431001, 'Morale'),
    (1431002, 'Morale'),
    (1431003, 'Morale'),
    (1431004, 'Morale'),
    (1431005, 'Morale'),
    (1431006, 'Morale'),
    (1431007, 'Morale'),
    (1431008, 'Morale'),
    (1431009, 'Morale'),
    (1431010, 'Morale'),
    (1431011, 'Morale'),
    (1431012, 'Morale'),
    (1431013, 'Morale'),
    (1431014, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, NomVoie, CodePostal, Localite, Pays) VALUES
    (1431001, '1', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431002, '2', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431003, '3', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431004, '4', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431005, '5', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431006, '6', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431007, '7', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431008, '8', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431009, '9', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431010, '10', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431011, '11', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431012, '12', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431013, '13', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA'),
    (1431014, '14', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (Id, IdPersonne, SirenDeclare, Denomination) VALUES
    (1431001, 1431001, '514310010', N'DUREE ECHUE SAS'),
    (1431002, 1431002, '514310028', N'DUREE EN COURS SAS'),
    (1431003, 1431003, '514310036', N'SCI SANS ASSOCIE'),
    (1431004, 1431004, '514310044', N'SCI AVEC ASSOCIE'),
    (1431005, 1431005, '514310051', N'FONDS PROPRES SAS'),
    (1431006, 1431006, '514310069', N'CESSATION ANCIENNE SARL'),
    (1431007, 1431007, '514310077', N'ADRESSE PERDUE SAS'),
    (1431008, 1431008, '514310085', N'ADRESSE VERIFIEE SAS'),
    (1431009, 1431009, '514310093', N'DIVERGENCE UN SAS'),
    (1431010, 1431010, '514310101', N'DIVERGENCE CLOSE SAS'),
    (1431011, 1431011, '514310119', N'GERANT DECEDE SAS'),
    (1431012, 1431012, '514310127', N'GERANT INCONNU SAS'),
    (1431013, 1431013, '514310135', N'SANS DIRIGEANT SAS'),
    (1431014, 1431014, '514310143', N'COMPTES EN RETARD SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise, DateCessation, DateFormaliteCessation) VALUES
    (1431001, 1431001, 'B1', '2001B31001', '514310010', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431002, 1431002, 'B1', '2001B31002', '514310028', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431003, 1431003, 'D1', '2001D31003', '514310036', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431004, 1431004, 'D1', '2001D31004', '514310044', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431005, 1431005, 'B1', '2001B31005', '514310051', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431006, 1431006, 'B1', '2001B31006', '514310069', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, DATEADD(YEAR, -3, @aujourdhui), DATEADD(YEAR, -3, @aujourdhui)),
    (1431007, 1431007, 'B1', '2001B31007', '514310077', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431008, 1431008, 'B1', '2001B31008', '514310085', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431009, 1431009, 'B1', '2001B31009', '514310093', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431010, 1431010, 'B1', '2001B31010', '514310101', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431011, 1431011, 'B1', '2001B31011', '514310119', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431012, 1431012, 'B1', '2001B31012', '514310127', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431013, 1431013, 'B1', '2001B31013', '514310135', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL),
    (1431014, 1431014, 'B1', '2001B31014', '514310143', '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0, NULL, NULL);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO jeu.InscritMoral (IdDossier, FormeJuridique, Denomination) VALUES
    (1431001, 'SAS43', N'DUREE ECHUE SAS'),
    (1431002, 'SAS43', N'DUREE EN COURS SAS'),
    (1431003, 'CI', N'SCI SANS ASSOCIE'),
    (1431004, 'CI', N'SCI AVEC ASSOCIE'),
    (1431005, 'SCI43', N'FONDS PROPRES SAS'),
    (1431006, 'SAS43', N'CESSATION ANCIENNE SARL'),
    (1431007, 'SAS43', N'ADRESSE PERDUE SAS'),
    (1431008, 'SAS43', N'ADRESSE VERIFIEE SAS'),
    (1431009, 'SAS43', N'DIVERGENCE UN SAS'),
    (1431010, 'SAS43', N'DIVERGENCE CLOSE SAS'),
    (1431011, 'SAS43', N'GERANT DECEDE SAS'),
    (1431012, 'SAS43', N'GERANT INCONNU SAS'),
    (1431013, 'SAS43', N'SANS DIRIGEANT SAS'),
    (1431014, 'SAS43', N'COMPTES EN RETARD SAS');
INSERT INTO jeu.Etablissement (Id, IdAdresse, IdDossier, TypeAdresse, EstSupprime, Ordre) VALUES
    (1431001, 1431001, 1431001, 'SPM', 0, 1),
    (1431002, 1431002, 1431002, 'SPM', 0, 1),
    (1431003, 1431003, 1431003, 'SPM', 0, 1),
    (1431004, 1431004, 1431004, 'SPM', 0, 1),
    (1431005, 1431005, 1431005, 'SPM', 0, 1),
    (1431006, 1431006, 1431006, 'SPM', 0, 1),
    (1431007, 1431007, 1431007, 'SPM', 0, 1),
    (1431008, 1431008, 1431008, 'SPM', 0, 1),
    (1431009, 1431009, 1431009, 'SPM', 0, 1),
    (1431010, 1431010, 1431010, 'SPM', 0, 1),
    (1431011, 1431011, 1431011, 'SPM', 0, 1),
    (1431012, 1431012, 1431012, 'SPM', 0, 1),
    (1431013, 1431013, 1431013, 'SPM', 0, 1),
    (1431014, 1431014, 1431014, 'SPM', 0, 1);
INSERT INTO jeu.Dirigeant (Id, IdDossier, Ordre, EstSupprime, Fonction, IdAdresse, EstPhysique, Civilite, Patronyme, NomUsage, Prenom, Prenoms, DateNaissance, LieuNaissance) VALUES
    (1431001, 1431001, 1, 0, 'PRPM', 1431001, 1, 'MR', 'DURAND1', 'DURAND1', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431002, 1431002, 1, 0, 'PRPM', 1431002, 1, 'MR', 'DURAND2', 'DURAND2', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431003, 1431003, 1, 0, 'PRPM', 1431003, 1, 'MR', 'DURAND3', 'DURAND3', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431004, 1431004, 1, 0, 'PRPM', 1431004, 1, 'MR', 'DURAND4', 'DURAND4', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431005, 1431005, 1, 0, 'PRPM', 1431005, 1, 'MR', 'DURAND5', 'DURAND5', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431006, 1431006, 1, 0, 'PRPM', 1431006, 1, 'MR', 'DURAND6', 'DURAND6', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431007, 1431007, 1, 0, 'PRPM', 1431007, 1, 'MR', 'DURAND7', 'DURAND7', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431008, 1431008, 1, 0, 'PRPM', 1431008, 1, 'MR', 'DURAND8', 'DURAND8', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431009, 1431009, 1, 0, 'PRPM', 1431009, 1, 'MR', 'DURAND9', 'DURAND9', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431010, 1431010, 1, 0, 'PRPM', 1431010, 1, 'MR', 'DURAND10', 'DURAND10', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431011, 1431011, 1, 0, 'PRPM', 1431011, 1, 'MR', 'DURAND11', 'DURAND11', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431012, 1431012, 1, 0, 'PRPM', 1431012, 1, 'MR', 'DURAND12', 'DURAND12', 'Paul', 'Paul Louis', '19400512', 'LYON'),
    (1431014, 1431014, 1, 0, 'PRPM', 1431014, 1, 'MR', 'DURAND14', 'DURAND14', 'Paul', 'Paul Louis', '19400512', 'LYON');
INSERT INTO rcs.NatureDiligence (Code, Libelle, GroupeDiligence, GestionDiligence, EstActif)
SELECT v.Code, v.Libelle, v.Groupe, v.Gestion, 1 FROM (VALUES ('SRCAP', N'Capital à reconstituer', 'JugeCommis', 'INJ'), ('S123-130', N'Cessation de plus de deux ans', 'Greffe', 'RELROF'),
    ('SDIVBE47', N'Divergence bénéficiaire', 'Greffe', 'RELROF'), ('SDEADPM', N'Dirigeant décédé', 'JugeCommis', 'INJ')) AS v (Code, Libelle, Groupe, Gestion)
WHERE NOT EXISTS (SELECT 1 FROM rcs.NatureDiligence AS x WHERE x.Code = v.Code);
EXEC sp_executesql N'
-- SDUREE : la date d''expiration passee (1431001, et 1431013 sans dirigeant, bloque) ; le jumeau 1431002 expire dans un an.
UPDATE rcs.DossierMorale SET DateExpiration = CASE IdDossier WHEN 1431002 THEN DATEADD(YEAR, 1, @aujourdhui) ELSE DATEADD(MONTH, -2, @aujourdhui) END WHERE IdDossier IN (1431001, 1431002, 1431013);
-- SASSOSCI : une SCI sans associe declare (1431003) ; le jumeau 1431004 en a un.
INSERT INTO jeu.Dirigeant (Id, IdDossier, Ordre, EstSupprime, Fonction, IdAdresse) VALUES (1431054, 1431004, 2, 0, ''ASSO'', 1431004);
-- SDIVBE47 : la divergence signalee (diligence en cours et sa relance 1) attend la relance 2 (1431009) ; 1431010 : sa diligence est close.
SET IDENTITY_INSERT rcs.Action ON;
INSERT INTO rcs.Action (Id, IdDossier, CodeProcessus, EtatAction, NumeroArrivee, DateArrivee) VALUES (1431009, 1431009, ''SDIVBE47'', ''2'', ''26r900009'', ''20260301''), (1431010, 1431010, ''SDIVBE47'', ''2'', ''26r900010'', ''20260301'');
SET IDENTITY_INSERT rcs.Action OFF;
SET IDENTITY_INSERT rcs.Diligence ON;
INSERT INTO rcs.Diligence (Id, IdActionRcs, OrigineInformation, NatureDiligence, MotifDiligence, EtatDiligence, EtatRelance) VALUES (1431009, 1431009, ''G'', ''SDIVBE47'', ''NP'', ''1'', ''2''), (1431010, 1431010, ''G'', ''SDIVBE47'', ''NP'', ''9'', ''2'');
SET IDENTITY_INSERT rcs.Diligence OFF;
SET IDENTITY_INSERT rcs.Relance ON;
INSERT INTO rcs.Relance (Id, IdDiligence, NumeroOrdre, Auteur, Intervenant, DateRelance, TypeRelance, DateLimite, EstFacturee) VALUES (1431009, 1431009, 1, ''3'', ''1'', ''20260301'', ''S'', ''20260301'', 0), (1431010, 1431010, 1, ''3'', ''1'', ''20260301'', ''S'', ''20260301'', 0);
SET IDENTITY_INSERT rcs.Relance OFF;
SET IDENTITY_INSERT rcs.Divergence ON;
INSERT INTO rcs.Divergence (Id, IdAction, IdDossier, Demandeur, CreeLe, Statut) VALUES (1431009, 1431009, 1431009, ''Greffe'', ''20260301'', 0), (1431010, 1431010, 1431010, ''Greffe'', ''20260301'', 0);
SET IDENTITY_INSERT rcs.Divergence OFF;
-- Le point conteste de RIG_DEV : aucun beneficiaire declare (BE_DIV_ABS) ; la requete le lit par DIVERGENCE_DETAIL et DIVERGENCE_REFERENCE.
IF NOT EXISTS (SELECT 1 FROM rcs.TypeDivergence WHERE Code = ''BE_DIV_ABS'') INSERT INTO rcs.TypeDivergence (Code, Libelle) VALUES (''BE_DIV_ABS'', N''Aucun bénéficiaire déclaré'');
INSERT INTO rcs.DivergenceDetail (IdDivergence, TypeDivergence) VALUES (1431009, ''BE_DIV_ABS''), (1431010, ''BE_DIV_ABS'');
-- SRCAP : trois bilans consecutifs sous la moitie du capital, clos il y a plus de trois ans (1431005 ; sa forme sans depot obligatoire l''ecarte de SPERT, PROC_SURV.gestes).
-- SDCA : deux exercices non deposes, limite de depot passee ; le plus ancien n''est relance que si les criteres le proposent (« Comptes clos depuis »).
SET IDENTITY_INSERT rcs.Exercice ON;
INSERT INTO rcs.Exercice (Id, IdDossier, DateCloture, DateLimiteDepot, EstDepose, Ordre, TypeExercice, EtatDca) VALUES
    (1431051, 1431005, ''20220630'', ''20230131'', 1, 1, ''2'', ''00''), (1431052, 1431005, ''20210630'', ''20220131'', 1, 2, ''2'', ''00''), (1431053, 1431005, ''20200630'', ''20210131'', 1, 3, ''2'', ''00''),
    (1431141, 1431014, ''20040930'', ''20050430'', 0, 1, ''1'', ''00''), (1431142, 1431014, ''20240930'', ''20250430'', 0, 2, ''2'', ''00'');
SET IDENTITY_INSERT rcs.Exercice OFF;
UPDATE rcs.Exercice SET DureeBilan = ''12'', Monnaie = ''EUR'', CapitalSocial = 100000, CapitauxPropres = 20000, AutresFondsPropres = 0 WHERE IdDossier = 1431005;', N'@aujourdhui datetime', @aujourdhui;
IF NOT EXISTS (SELECT 1 FROM ref.FormeJuridique WHERE Code = 'CI') INSERT INTO ref.FormeJuridique (Code, DcaObligatoire) VALUES ('CI', '0');
IF NOT EXISTS (SELECT 1 FROM rcs.TypeRelance WHERE Code = 'A') INSERT INTO rcs.TypeRelance (Code, Libelle, EstActif) VALUES ('A', 'Recommandé', 1);
UPDATE rcs.NatureDiligence SET Libelle = N'Société civile sans associé', GroupeDiligence = 'JugeCommis', GestionDiligence = 'INJ', EstActif = 1 WHERE Code = 'SASSOSCI';
-- Les criteres SDCA de PROC_DCA_RELANCE.sql sont poses sans leur type (« CritereRecherche » dans RIG_DEV), que la recherche generique lit.
UPDATE rcs.ReglageDiligence SET TypeParametre = 'CritereRecherche' WHERE NatureDiligence = 'SDCA' AND CodeProcessus = 'RSURV' AND Nom IN ('TypeDossier', 'JusquaCeJourOuPeriode', 'DelaiSupplementaire');
-- Le modele du courrier de ces relances, comme dans RIG_DEV : sans lui, la lettre ne se fabrique pas (MoteurModelesHtml).
UPDATE jeu.ParametreEditionV2 SET PRMED_CODE_MAQUETTE = 'SURV_REGUL_123100', PRMED_CODE_PROCESSUS = 'SURVEILLANCES' WHERE PRMED_CODE = 'SURV_REGUL_123100';
-- Le jeu de donnees d'Infogreffe de SDEADPM (NDILIND_IFG_DATARECORDS) : le dirigeant de 1431011, et une personne que 1431012 n'a pas.
INSERT INTO rcs.IndicateurNatureDiligence (NatureDiligence, DateHeure, DonneesInfogreffe) VALUES ('SDEADPM', '20260324', N'[{"fields": {"siren": "514310119", "nom_patronymique": "Durand11", "prenoms": "PAUL LOUIS", "commune_naissance": "Lyon", "date_de_naissance": "1940-05-12", "date_deces": "2025-02-03"}}, {"fields": {"siren": "514310127", "nom_patronymique": "MARTIN", "prenoms": "ODETTE", "commune_naissance": "Paris", "date_de_naissance": "1931-01-02", "date_deces": "2024-12-24"}}]');
SET IDENTITY_INSERT rcs.ReglageDiligence ON;
INSERT INTO rcs.ReglageDiligence (Id, Niveau, NatureDiligence, CodeProcessus, Ordre, TypeParametre, Nom, Valeur) VALUES
    (1431001, 'Nature', 'SASSOSCI', 'RSURV', 1, 'Maquette', 'CodeParamEdition', N'SURV_REGUL_123100'),
    (1431002, 'Nature', 'SASSOSCI', 'RSURV', 1, 'Metier', 'DelaiRelance', N'Mois=1'),
    (1431003, 'Nature', 'SASSOSCI', 'RSURV', NULL, 'CritereRecherche', 'TypeDossier', N'D'),
    (1431004, 'Nature', 'SASSOSCI', 'RSURV', NULL, 'Sql', 'Select', N'DSSRC_ID_DSRCS'),
    (1431005, 'Nature', 'SASSOSCI', 'RSURV', 1, 'Maquette', 'FileImpression', N'AMIRCSRBE'),
    (1431006, 'Nature', 'SASSOSCI', 'RSURV', 1, 'Sql', 'SqlSelect', N'SELECT DISTINCT DRGNT_FONCTION_DIRIGEANT,DOSSIER_RCS.*, INSCRIT_PM.*
FROM DOSSIER_RCS WITH(NOLOCK)
INNER JOIN DIRIGEANT DIRI ON DSSRC_ID_DSRCS = DRGNT_ID_DSRCS
INNER JOIN INSCRIT_PM WITH(NOLOCK) ON DSSRC_ID_DSRCS = INSPM_ID_DSRCS
WHERE DSSRC_DATE_RADIATION IS NULL
  AND DSSRC_DATE_FORMALITE_CESS IS NULL
  AND DSSRC_DATE_CESSATION IS NULL
  AND INSPM_DATE_DISSOLUTION IS NULL
  AND NOT EXISTS
    (SELECT DRGNT_FONCTION_DIRIGEANT
     FROM DIRIGEANT
     WHERE (DRGNT_FONCTION_DIRIGEANT like ''AS%'' OR DRGNT_FONCTION_DIRIGEANT like ''AIR%'' OR DRGNT_FONCTION_DIRIGEANT like ''AISR%'')
       AND DRGNT_ID_DSRCS = DIRI.DRGNT_ID_DSRCS)
  AND DSSRC_DATE_IMMAT <= GETDATE()
  AND INSPM_FORME_JURIDIQUE_UTI in (''CI'', ''CI_A'', ''CI_ATTRI'') AND DSSRC_ID_DSRCS BETWEEN 1431001 AND 1431099'),
    (1431007, 'Nature', 'SRCAP', 'RSURV', 1, 'Maquette', 'CodeParamEdition', N'SURV_REGUL_123100'),
    (1431008, 'Nature', 'SRCAP', 'RSURV', 1, 'Metier', 'DelaiRelance', N'Mois=1'),
    (1431009, 'Nature', 'SRCAP', 'RSURV', NULL, 'CritereRecherche', 'TypeDossier', N'A,B,C,D'),
    (1431010, 'Nature', 'SRCAP', 'RSURV', NULL, 'Sql', 'Select', N'DSSRC_ID_DSRCS'),
    (1431011, 'Nature', 'SRCAP', 'RSURV', 1, 'Maquette', 'FileImpression', N'AMIRCSRBE'),
    (1431012, 'Nature', 'SRCAP', 'RSURV', 1, 'Sql', 'SqlSelect', N'SELECT DOSSIER_RCS.*, INSCRIT_PM.*
from dossier_rcs
inner join INSCRIT_PM on INSPM_ID_DSRCS= dssrc_id_dsrcs
inner join exercice on dssrc_id_dsrcs=EXRCC_ID_DSRCS
inner join chiffres_seuils on EXRCC_ID_CHPSL=CHPSL_ID_CHPSL
where EXRCC_DEPOSE=''1''
 AND EXRCC_DATE_CLOTURE >= convert(DateTime2, {0}, 103)
 AND EXRCC_DATE_CLOTURE <= DateAdd(yyyy, -3, GETDATE())
and (CHPSL_TOTAL_AUTRES_FONDS_PROPRES + CHPSL_TOTAL_CAPITAUX_PROPRES) < (CHPSL_CAPITAL_SOCIAL/2)
and DSSRC_DATE_CESSATION is null
AND DSSRC_DATE_RADIATION IS NULL
AND INSPM_DATE_DISSOLUTION is null AND DSSRC_ID_DSRCS BETWEEN 1431001 AND 1431099'),
    (1431013, 'Nature', 'SRCAP', 'RSURV', NULL, 'CritereRecherche', 'NombreDCA', N'3'),
    (1431014, 'Nature', 'S123-130', 'RSURV', 1, 'Maquette', 'CodeParamEdition', N'SURV_REGUL_123100'),
    (1431015, 'Nature', 'S123-130', 'RSURV', 1, 'Metier', 'DelaiRelance', N'Mois=3'),
    (1431016, 'Nature', 'S123-130', 'RSURV', NULL, 'CritereRecherche', 'TypeDossier', N'A,B,C,D'),
    (1431017, 'Nature', 'S123-130', 'RSURV', NULL, 'Sql', 'Select', N'DSSRC_ID_DSRCS'),
    (1431018, 'Nature', 'S123-130', 'RSURV', 1, 'Sql', 'SqlSelect', N'SELECT DOSSIER_RCS.*, INSCRIT_PM.*
from DOSSIER_RCS with(NOLOCK)
INNER join INSCRIT_PM with(NOLOCK) on DSSRC_ID_DSRCS = INSPM_ID_DSRCS
WHERE DSSRC_DATE_RADIATION is null
AND DSSRC_TYPE_RCS not in (''A2'',''B2'',''C2'',''D2'')
AND DSSRC_DATE_FORMALITE_CESS is not null
AND DSSRC_DATE_CESSATION is not null
AND (INSPM_DATE_DISSOLUTION = '''' or INSPM_DATE_DISSOLUTION is null) AND DSSRC_ID_DSRCS BETWEEN 1431001 AND 1431099'),
    (1431019, 'Nature', 'S123-125', 'RSURV', 1, 'Maquette', 'CodeParamEdition', N'SURV_REGUL_123100'),
    (1431020, 'Nature', 'S123-125', 'RSURV', 1, 'Metier', 'DelaiRelance', N'Mois=3'),
    (1431021, 'Nature', 'S123-125', 'RSURV', NULL, 'CritereRecherche', 'TypeDossier', N'A,B,C,D'),
    (1431022, 'Nature', 'S123-125', 'RSURV', NULL, 'Sql', 'Select', N'DSSRC_ID_DSRCS'),
    (1431023, 'Nature', 'S123-125', 'RSURV', 1, 'Sql', 'SqlSelect', N'SELECT DOSSIER_RCS.*
from DOSSIER_RCS with(NOLOCK)
WHERE DSSRC_DATE_RADIATION is null AND DSSRC_ID_DSRCS BETWEEN 1431001 AND 1431099'),
    (1431024, 'Nature', 'SDIVBE47', 'RSURV', 2, 'Maquette', 'CodeParamEdition', N'SURV_REGUL_123100'),
    (1431025, 'Nature', 'SDIVBE47', 'RSURV', 2, 'Metier', 'DelaiRelance', N'Mois=3'),
    (1431026, 'Nature', 'SDIVBE47', 'RSURV', NULL, 'CritereRecherche', 'TypeDossier', N'A,B,C,D'),
    (1431027, 'Nature', 'SDIVBE47', 'RSURV', NULL, 'Sql', 'Select', N'DSSRC_ID_DSRCS'),
    (1431028, 'Nature', 'SDIVBE47', 'RSURV', 2, 'Maquette', 'FileImpression', N'AMIRCSRBE'),
    (1431029, 'Nature', 'SDIVBE47', 'RSURV', 2, 'Sql', 'SqlSelect', N'SELECT DSSRC_ID_DSRCS, DSSRC_TYPE_RCS, DSSRC_EIRL, DSSRC_DATE_CESSATION, DSSRC_PROVISOIREMENT_SANS, DSSRC_PROCEDURE_PC, INSPM_DATE_DISSOLUTION, INSPM_EXPIRATION_PM
FROM DOSSIER_RCS
INNER JOIN INSCRIT_PM ON DSSRC_ID_DSRCS = INSPM_ID_DSRCS
WHERE DSSRC_DATE_RADIATION IS NULL
AND EXISTS (SELECT 1 FROM ACTION_RCS AC INNER JOIN DIVERGENCE DV ON DV.DIVER_ID_ACTRC = AC.ACTRC_ID_ACTRC AND DV.DIVER_STATUS = 0
		INNER JOIN DIVERGENCE_DETAIL DT ON DV.DIVER_ID_DIVER = DT.DIVDET_ID_DIVER
		INNER JOIN DIVERGENCE_REFERENCE DF ON DT.DIVDET_ID_DIVREF = DF.DIVREF_ID_DIVREF AND DIVREF_CODE_REFERENCE = ''BE_DIV_ABS'' WHERE AC.ACTRC_ID_DSRCS = DSSRC_ID_DSRCS)
AND NOT EXISTS (
		SELECT 1
		FROM RELANCE_RCS REL
		INNER JOIN DILIGENCE_RCS DL ON DL.DLGRC_ID_DLGRC = REL.RLCRC_ID_DLGRC AND DL.DLGRC_ETAT_DILIGENCE = 1
		INNER JOIN ACTION_RCS    AC ON AC.ACTRC_ID_ACTRC = DL.DLGRC_ID_ACTRC
		WHERE AC.ACTRC_ID_DSRCS = DSSRC_ID_DSRCS
		  AND ( REL.RLCRC_TYPE_RELANCE = ''IDBE''
		     OR (DL.DLGRC_NATURE_DILIGENCE = ''SDIVBE47'' AND REL.RLCRC_TYPE_RELANCE IN (''IDIVBE47'', ''A'')) )) AND DSSRC_ID_DSRCS BETWEEN 1431001 AND 1431099'),
    (1431030, 'Nature', 'SDIVBE47', 'RSURV', 2, 'ParamMetier', 'TypeRelance', N'A'),
    (1431031, 'Nature', 'SDEADPM', 'RSURV', 1, 'Maquette', 'CodeParamEdition', N'SURV_REGUL_123100'),
    (1431032, 'Nature', 'SDEADPM', 'RSURV', 1, 'Metier', 'DelaiRelance', N'Mois=1'),
    (1431033, 'Nature', 'SDEADPM', 'RSURV', NULL, 'CritereRecherche', 'TypeDossier', N'A,B,C,D'),
    (1431034, 'Nature', 'SDEADPM', 'RSURV', NULL, 'Sql', 'Select', N'DSSRC_ID_DSRCS'),
    (1431035, 'Nature', 'SDEADPM', 'RSURV', 1, 'Maquette', 'FileImpression', N'AMIRCSRBE'),
    (1431036, 'Nature', 'SDEADPM', 'RSURV', NULL, 'Infogreffe', 'DataSet', N'PersonnesDecedees'),
    (1431037, 'Nature', 'SDCA', 'RSURV', 1, 'Sql', 'SqlSelect', N'SELECT DOSSIER_RCS.*, INSCRIT_PM.*, EXERCICE.*
FROM DOSSIER_RCS INNER JOIN INSCRIT_PM ON INSPM_ID_DSRCS = DSSRC_ID_DSRCS INNER JOIN EXERCICE ON EXRCC_ID_DSRCS = DSSRC_ID_DSRCS
WHERE DSSRC_DATE_RADIATION IS NULL AND EXRCC_DEPOSE = 0 AND EXRCC_LIMITE_DEPOT < GETDATE() AND DSSRC_ID_DSRCS BETWEEN 1431001 AND 1431099'),
    (1431038, 'Nature', 'SDCA', 'RSURV', NULL, 'Sql', 'Select', N'DSSRC_ID_DSRCS, EXRCC_ID_EXRCC');
SET IDENTITY_INSERT rcs.ReglageDiligence OFF;
-- ExclureDossierEnRjOuPlan (RIG v2 2026.6.6, lot 23 du plan-30d57fd7) sur S123-125, procedures collectives INCLUSES comme dans RIG_DEV : 1431015 en plan (PL), 1431016 en sauvegarde non
-- resolue, ecartes ; le jumeau 1431017, en liquidation (LJ23), reste a relancer.
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1431015, 'Morale'), (1431016, 'Morale'), (1431017, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, NomVoie, CodePostal, Localite, Pays) SELECT n, '15', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA' FROM (VALUES (1431015), (1431016), (1431017)) AS v (n);
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (Id, IdPersonne, SirenDeclare, Denomination) VALUES (1431015, 1431015, '514310150', N'EN PLAN SAS'), (1431016, 1431016, '514310168', N'EN SAUVEGARDE SAS'), (1431017, 1431017, '514310176', N'EN LIQUIDATION SAS');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
SELECT Id, Id, 'B1', CONCAT('2001B', Id - 1400000), SirenDeclare, '20010101', 'C', 0, '20010101', '1', 0, 0, 0, 0, 0 FROM rcs.Identite WHERE Id BETWEEN 1431015 AND 1431017;
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO jeu.InscritMoral (IdDossier, FormeJuridique, Denomination) SELECT Id, 'SAS43', Denomination FROM rcs.Identite WHERE Id BETWEEN 1431015 AND 1431017;
INSERT INTO jeu.Etablissement (Id, IdAdresse, IdDossier, TypeAdresse, EstSupprime, Ordre) SELECT Id, Id, Id, 'SPM', 0, 1 FROM rcs.Identite WHERE Id BETWEEN 1431015 AND 1431017;
INSERT INTO jeu.Dirigeant (Id, IdDossier, Ordre, EstSupprime, Fonction, IdAdresse, EstPhysique, Civilite, Patronyme, NomUsage, Prenom, Prenoms, DateNaissance, LieuNaissance)
SELECT Id, Id, 1, 0, 'PRPM', Id, 1, 'MR', 'DURAND17', 'DURAND17', 'Paul', 'Paul Louis', '19400512', 'LYON' FROM rcs.Identite WHERE Id BETWEEN 1431015 AND 1431017;
INSERT INTO jeu.SolutionV2 (R_CODESOLUTI_VALEUR, R_CODESOLUTI_SURVEILLANCE_RCS, R_CODESOLUTI_LIBELLE_ECRAN) SELECT v.c, 0, v.l FROM (VALUES ('PL23', 'plan'), ('LJ23', 'liquidation')) AS v (c, l);
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_FORFAIT_FACTURE, PRCLL_EXTERIEUR, PRCLL_ID_DSRCS, PRCLL_CODE_SOLUTION, PRCLL_DATE_SOLUTION, PRCLL_DATE_OUVERTURE, PRCLL_DATE_SAUVEGARDE) VALUES
    (1431015, '2025P14315', 'EN PLAN SAS', 0, 0, 1431015, 'PL23', '20250901', '20250301', NULL),
    (1431016, '2025P14316', 'EN SAUVEGARDE SAS', 0, 0, 1431016, NULL, NULL, NULL, '20250301'),
    (1431017, '2025P14317', 'EN LIQUIDATION SAS', 0, 0, 1431017, 'LJ23', '20250901', '20250301', NULL);
INSERT INTO rcs.ReglageDiligence (Niveau, NatureDiligence, CodeProcessus, TypeParametre, Nom, Valeur) VALUES
    ('Nature', 'S123-125', 'RSURV', 'CritereRecherche', 'InclureDossierAvecProcedure', N'1'), ('Nature', 'S123-125', 'RSURV', 'CritereRecherche', 'ExclureDossierEnRjOuPlan', N'1');
