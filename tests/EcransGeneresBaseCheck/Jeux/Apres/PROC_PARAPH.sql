-- Les donnees des gestes de « Paraphe des livres » : une societe au registre, un client en compte, le titre PARAPH et le droit de visa 10 de la periode en vigueur (2,03 HT, RIG_DEV).
IF OBJECT_ID(N'v2.EXPRIMER') IS NULL CREATE TABLE v2.EXPRIMER (X_EXPRM_ID_CLIEN int NOT NULL, X_EXPRM_ID_DMND int NOT NULL);
IF COL_LENGTH('v2.EXPRIMER', 'X_EXPRM_DESIGNATION') IS NULL ALTER TABLE v2.EXPRIMER ADD X_EXPRM_DESIGNATION varchar(255) NULL;
IF COL_LENGTH('v2.EXPRIMER', 'X_EXPRM_LOCALITE_POSTALE') IS NULL ALTER TABLE v2.EXPRIMER ADD X_EXPRM_LOCALITE_POSTALE varchar(35) NULL;
IF COL_LENGTH('v2.EXPRIMER', 'X_EXPRM_CATEGORIE_CLIENT') IS NULL ALTER TABLE v2.EXPRIMER ADD X_EXPRM_CATEGORIE_CLIENT varchar(15) NULL;
IF COL_LENGTH('v2.EXPRIMER', 'X_EXPRM_TYPE_ADRESSE') IS NULL ALTER TABLE v2.EXPRIMER ADD X_EXPRM_TYPE_ADRESSE varchar(1) NULL;
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''PARA'')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES (''PARA'', YEAR(@aujourdhui), ''AC'', 2, 5, 1);
INSERT INTO ref.Civilite (Code) SELECT ''PM'' WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = ''PM'');
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES (9710001, ''7'', ''R'', ''des Registres'', ''38000'', ''GRENOBLE'', ''FRA''), (9710002, ''9'', ''R'', ''du Conseil'', ''38100'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) VALUES (9710001, ''Morale''); SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON; INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, Civilite, Denomination) VALUES (9710001, 9710001, 9710001, ''PM'', N''PARAPHE BETA''); SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
VALUES (9710001, 9710001, ''B1'', ''2020B97101'', ''597100019'', ''20200101'', ''C'', 0, ''20200101'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Civilite, Type, Statut, EstComptePc, EstCompteWeb) VALUES (9710001, ''PARACPT'', ''9710001'', ''CONSEIL PARAPHE'', ''PM'', ''C'', ''A'', 0, 0), (9710002, ''PARAEXP'', ''9710002'', ''EXPEDITION PARAPHE'', ''PM'', ''C'', ''A'', 0, 0);
SET IDENTITY_INSERT rec.Client OFF;
INSERT INTO rec.ClientAdresse (IdClient, LigneAdresse, CodePostal, Localite, Pays, ParDefaut, IdAdresse) VALUES (9710001, ''9 Rue du Conseil'', ''38100'', ''GRENOBLE'', ''FRA'', 1, 9710002), (9710002, ''7 Rue des Registres'', ''38000'', ''GRENOBLE'', ''FRA'', 1, 9710001);
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION, ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR)
SELECT v.i, v.c, v.l, v.p, v.t, ''20260302'', ''A'', v.c, 2300191 FROM (VALUES (9710001, ''26-PARAPH'', ''Paraphe d''''un livre'', 0, ''TI''), (9710002, ''26-10'', ''Visa, cote et paraphe des livres.'', 2.03, ''PR'')) AS v (i, c, l, p, t)
WHERE NOT EXISTS (SELECT 1 FROM v2.ARTICLE AS x WHERE x.ARTCL_CODE_ARTICLE_RIG = v.c);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP) VALUES
    (9710001, ''21-PARAPH'', ''24-PARAPH'', ''20240501'', ''R-PARAPH'', 5), (9710002, ''24-PARAPH'', ''26-PARAPH'', ''20260302'', ''R-PARAPH'', 6), (9710003, ''21-10'', ''24-10'', ''20240501'', ''R-PARA10'', 5), (9710004, ''24-10'', ''26-10'', ''20260302'', ''R-PARA10'', 6);
', N'@aujourdhui date', @aujourdhui;
EXEC sp_executesql N'
IF OBJECTPROPERTY(OBJECT_ID(N''v2.INSCRIT_PM''), ''TableHasIdentity'') = 1 SET IDENTITY_INSERT v2.INSCRIT_PM ON;
INSERT INTO v2.INSCRIT_PM (INSPM_ID_INSPM, INSPM_ID_DSRCS, INSPM_DENOMINATION_USAGE) VALUES (9710001, 9710001, ''PARAPHE BETA'');
IF OBJECTPROPERTY(OBJECT_ID(N''v2.INSCRIT_PM''), ''TableHasIdentity'') = 1 SET IDENTITY_INSERT v2.INSCRIT_PM OFF;
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_DSRCS, ETBLS_ID_ADRBS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME, ETBLS_NUM_ORDRE) VALUES (9710001, 9710001, 9710001, ''SPM'', 0, 1);';
