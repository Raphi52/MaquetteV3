-- Les donnees des gestes de « Paraphe des livres » : une societe au registre, un client en compte, le titre PARAPH et le droit de visa 10 de la periode en vigueur (2,03 HT, RIG_DEV).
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
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle)
SELECT v.i, v.c, v.l, v.p, v.t, ''20260302'', ''A'', 2300191 FROM (VALUES (9710001, ''26-PARAPH'', ''Paraphe d''''un livre'', 0, ''TI''), (9710002, ''26-10'', ''Visa, cote et paraphe des livres.'', 2.03, ''PR'')) AS v (i, c, l, p, t)
WHERE NOT EXISTS (SELECT 1 FROM fac.Article AS x WHERE x.CodeArticle = v.c);
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticle, CodeArticleRemplace, DateDebut, Regroupement, IdPeriodeTarif) VALUES
    (9710001, ''21-PARAPH'', ''24-PARAPH'', ''20240501'', ''R-PARAPH'', 5), (9710002, ''24-PARAPH'', ''26-PARAPH'', ''20260302'', ''R-PARAPH'', 6), (9710003, ''21-10'', ''24-10'', ''20240501'', ''R-PARA10'', 5), (9710004, ''24-10'', ''26-10'', ''20260302'', ''R-PARA10'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
', N'@aujourdhui date', @aujourdhui;
EXEC sp_executesql N'
INSERT INTO jeu.InscritMoral (IdDossier, IdInscrit, Denomination) VALUES (9710001, 9710001, ''PARAPHE BETA'');
INSERT INTO jeu.Etablissement (Id, IdDossier, IdAdresse, TypeAdresse, EstSupprime, Ordre) VALUES (9710001, 9710001, 9710001, ''SPM'', 0, 1);';
