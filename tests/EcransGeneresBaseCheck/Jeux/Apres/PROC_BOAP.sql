-- « Avis préalable au BODACC » (lot 39 du plan-9ec7f16d). Identifiants 393xxxx. Deux acheteurs : une société (siège, SIREN, déjà un établissement principal) et un commerçant. Une demande en cours par avis reçu.
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = ''RAP'' AND Annee = YEAR(@aujourdhui))
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Separateur, TailleChrono, Debut, Lettre) VALUES (''RAP'', YEAR(@aujourdhui), ''ALC'', 2, NULL, 5, 1, ''AP'');
INSERT INTO rcs.RoleEntourage (Code, Libelle) SELECT ''PPRO'', ''précédent propriétaire'' WHERE NOT EXISTS (SELECT 1 FROM rcs.RoleEntourage WHERE Code = ''PPRO'');
INSERT INTO rcs.NatureActe (Code, Libelle) SELECT ''SSP'', ''sous seing privé'' WHERE NOT EXISTS (SELECT 1 FROM rcs.NatureActe WHERE Code = ''SSP'');
INSERT INTO rcs.NatureActe (Code, Libelle) SELECT ''AUT'', ''authentique'' WHERE NOT EXISTS (SELECT 1 FROM rcs.NatureActe WHERE Code = ''AUT'');
INSERT INTO rcs.TypeOrigineFonds (Code, Libelle) SELECT ''A'', ''achat'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeOrigineFonds WHERE Code = ''A'');
INSERT INTO rcs.ModeExploitation (Code, Libelle) SELECT ''D'', ''direct'' WHERE NOT EXISTS (SELECT 1 FROM rcs.ModeExploitation WHERE Code = ''D'');
INSERT INTO jeu.JournalAnnoncesV2 (R_JOURNALANN_VALEUR, R_JOURNALANN_LIBELLE_ECRAN) SELECT ''AG'', ''Les Affiches de Grenoble'' WHERE NOT EXISTS (SELECT 1 FROM jeu.JournalAnnoncesV2 WHERE R_JOURNALANN_VALEUR = ''AG'');
INSERT INTO edi.TypeAnnonce (Support, Code, Libelle, EstActif) SELECT N''Bodacc'', v.c, v.c, 1 FROM (VALUES (N''A0001''), (N''A0002'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM edi.TypeAnnonce WHERE Support = N''Bodacc'' AND Code = v.c);
UPDATE jeu.JournalAnnoncesV2 SET R_JOURNALANN_DEVELOPPE_EDIT = ''Les Affiches de Grenoble et du Dauphiné'' WHERE R_JOURNALANN_VALEUR = ''AG'';
SET IDENTITY_INSERT fac.Article ON;
IF NOT EXISTS (SELECT 1 FROM fac.Article WHERE CodeArticle = ''26-BOAP'')
    INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES (3930001, ''26-BOAP'', ''Avis préalable au BODACC'', 0, ''TI'', ''20260302'', ''A'', 2300191);
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
IF NOT EXISTS (SELECT 1 FROM fac.CorrespondanceArticle WHERE CodeArticleRemplace = ''21-BOAP'')
    INSERT INTO fac.CorrespondanceArticle (Id, CodeArticleRemplace, CodeArticle, DateDebut, Regroupement, IdPeriodeTarif) VALUES (3930001, ''21-BOAP'', ''24-BOAP'', ''20240501'', ''R-BOAP'', 5), (3930002, ''24-BOAP'', ''26-BOAP'', ''20260302'', ''R-BOAP'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
SET IDENTITY_INSERT fac.Article ON;
IF NOT EXISTS (SELECT 1 FROM fac.Article WHERE CodeArticle = ''26-140'')
    INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES (3930002, ''26-140'', ''Avis concernant une vente de fonds'', 7.05, ''PR'', ''20260302'', ''A'', 2300191);
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
IF NOT EXISTS (SELECT 1 FROM fac.CorrespondanceArticle WHERE CodeArticleRemplace = ''21-140'')
    INSERT INTO fac.CorrespondanceArticle (Id, CodeArticleRemplace, CodeArticle, DateDebut, Regroupement, IdPeriodeTarif) VALUES (3930003, ''21-140'', ''24-140'', ''20240501'', ''R-140'', 5), (3930004, ''24-140'', ''26-140'', ''20260302'', ''R-140'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
SET IDENTITY_INSERT fac.Article ON;
IF NOT EXISTS (SELECT 1 FROM fac.Article WHERE CodeArticle = ''26-902'')
    INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle) VALUES (3930003, ''26-902'', ''Remise par voie électronique sécurisée'', 1.6, ''PR'', ''20260302'', ''A'', 2300191);
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
IF NOT EXISTS (SELECT 1 FROM fac.CorrespondanceArticle WHERE CodeArticleRemplace = ''21-902'')
    INSERT INTO fac.CorrespondanceArticle (Id, CodeArticleRemplace, CodeArticle, DateDebut, Regroupement, IdPeriodeTarif) VALUES (3930005, ''21-902'', ''24-902'', ''20240501'', ''R-902'', 5), (3930006, ''24-902'', ''26-902'', ''20260302'', ''R-902'', 6);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES (3930001, ''5'', NULL, ''Place du Siège'', ''38000'', ''GRENOBLE'', ''FRA''), (3930002, ''9'', NULL, ''Place du Domicile'', ''38600'', ''FONTAINE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON; INSERT INTO rcs.Personne (Id, Nature) VALUES (3930001, ''Morale''), (3930002, ''Physique''); SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, Civilite, Denomination, Patronyme, NomUsage, Prenom) VALUES (3930001, 3930001, 3930001, ''PM'', N''AVIS ALPHA'', NULL, NULL, NULL), (3930002, 3930002, 3930002, ''MR'', NULL, N''AVISBETA'', N''AVISBETA'', N''Luc'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (3930001, 3930001, ''B1'', ''2026B39301'', ''393000112'', ''20260102'', ''C'', 0, ''20260102'', ''1'', 0, 0, 0, 0, 0), (3930002, 3930002, ''A1'', ''2026A39302'', ''393000211'', ''20260102'', ''C'', 0, ''20260102'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO jeu.InscritMoral (IdDossier, IdInscrit, Denomination, FormeJuridique) VALUES (3930001, 3930001, ''AVIS ALPHA'', ''RL'');
INSERT INTO jeu.InscritPhysique (IdInscrit, IdDossier, Civilite, Patronyme, NomUsage, Prenoms, EstConjointCollaborateur, EstSousTutelle, EstSousCuratelle, EstConjointSalarie, EstForain) VALUES (3930002, 3930002, ''MR'', ''AVISBETA'', ''AVISBETA'', ''Luc'', 0, 0, 0, 0, 0);
UPDATE rcs.DossierPhysique SET IdAdresseDomicile = 3930002 WHERE IdDossier = 3930002;
INSERT INTO jeu.Etablissement (Id, IdAdresse, IdDossier, TypeAdresse, EstSupprime, Ordre) VALUES (3930001, 3930001, 3930001, ''SPM'', 0, 1), (3930002, 3930001, 3930001, ''EPM'', 0, 1);
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, EstEnCours, IdDossier) VALUES
    (3930011, ''D2639300011'', ''PM AVIS ALPHA'', ''Q'', ''BOAP'', ''20261201'', 0, 3930001), (3930012, ''D2639300012'', ''PM AVIS ALPHA'', ''Q'', ''BOAP'', ''20261201'', 0, 3930001), (3930013, ''D2639300013'', ''AUTRE'', ''Q'', ''MB1'', ''20261201'', 0, 3930001);
', N'@aujourdhui date', @aujourdhui;
