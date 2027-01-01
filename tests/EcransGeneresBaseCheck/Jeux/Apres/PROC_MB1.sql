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
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, IdDossier, EstEnCours) VALUES
    (3200916, 'D2632000916', NULL, 'A', 'MD1', DATEADD(day, -1, @aujourdhui), 3200941, 0), (3200917, 'D2632000917', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3200921, 0),
    (3200918, 'D2632000918', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3200921, 0), (3200919, 'D2632000919', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3200921, 0),
    (3200920, 'D2632000920', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3201001, 0), (3200921, 'D2632000921', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3201001, 0),
    (3200922, 'D2632000922', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3201001, 0), (3200923, 'D2632000923', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3201001, 0),
    -- Lot 16 du plan-30d57fd7 (25/12/2026) : l'ancien siege qui reste secondaire, puis le siege transfere chez ce secondaire, et les choix de l'agent.
    (3200924, 'D2632000924', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3200921, 0), (3200925, 'D2632000925', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3200921, 0),
    (3200926, 'D2632000926', NULL, 'A', 'MB1', DATEADD(day, -1, @aujourdhui), 3200921, 0),
    (3200927, 'D2632000927', NULL, 'A', 'MD1', DATEADD(day, -1, @aujourdhui), 3200941, 0); -- lot 27 : le conjoint qui travaille avec un dirigeant
INSERT INTO rcs.TypeEvenementRegistre (Code, EstObjetDepot, TypesRcs, LibelleDeveloppe) SELECT 'COLPM', 0, 'B1;C1;D1', N'Conjoint collaborateur (PM)' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = 'COLPM');
INSERT INTO rcs.TypeMention (Code, Nature, EstDiffusableKbis, EstDiffusableHistorique, LibelleDeveloppe, TexteParDefaut) SELECT 'COLPM', 'O', 0, 1, N'Conjoint collaborateur (PM)', N'[CONJOINT_DIRIGEANT]' + CHAR(13) + CHAR(10) + N'à compter du [DATE_EFFET]'
    WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = 'COLPM');
INSERT INTO rcs.Divergence (IdDossier, Demandeur, Statut, EstErreurMaterielle, CreeLe) VALUES (3200921, N'BANQUE FICTIVE', 0, 1, @aujourdhui);
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle)
SELECT 3203199, '21-MBEG', 'Modification gratuite des bénéficiaires effectifs', 0, 'TI', '20210101', 'A', 2300191 WHERE NOT EXISTS (SELECT 1 FROM fac.Article WHERE CodeArticle = '21-MBEG');
SET IDENTITY_INSERT fac.Article OFF;
INSERT INTO rcs.TypeEvenementRegistre (Code, SynonymesSaisie, LibelleEdition, CodeInpi) SELECT 'MBEG', NULL, '1', '1' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = 'MBEG');
-- Lot 14 du plan-30d57fd7 (30/12/2026) : le fonds acheté, la branche, la fusion, les noms de domaine. Identifiants 90314xx. LAMBDA (9031401) exploite ; MU (9031402) est sans activité, son fonds annoncé par un avis
-- préalable dont l'annonce n'est pas encore parue (établissement « NQ », vendeur « PPRO »). Évènements, mentions et rubriques BODACC : ceux de CODE_EVENEMENT_RCS et CODE_MENTION de RIG_DEV.
EXEC sp_executesql N'
INSERT INTO rcs.TypeEvenementRegistre (Code) SELECT v.c FROM (VALUES (''OETSA''), (''ABDA''), (''FUSI''), (''NODOM''), (''DAAC'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = v.c);
UPDATE e SET EstObjetDepot = CASE WHEN e.Code IN (''NODOM'', ''DAAC'') THEN 0 ELSE 1 END, TypesRcs = ''A1;B1;B2;D1'', LibelleDeveloppe = v.l, RubriqueBodaccMorale = v.r, CategorieBodaccMorale = v.k FROM rcs.TypeEvenementRegistre AS e
JOIN (VALUES (''OETSA'', N''Ouverture d''''un nouvel éts (achat) établissement'', ''A0004'', ''VPMAS''), (''ABDA'', N''Achat d''''une branche d''''activité'', ''A0004'', ''VAAUM''), (''FUSI'', N''fusion absorption'', ''B0003'', ''MODIF''),
    (''NODOM'', N''Adj, Suppr, Modif ndm entr'', NULL, NULL), (''DAAC'', N''Déclaration de début d''''activité (achat)'', ''A0004'', ''VACTI'')) AS v (c, l, r, k) ON v.c = e.Code;
INSERT INTO rcs.TypeMention (Code, Nature) SELECT v.c, ''O'' FROM (VALUES (''OETSA''), (''ABDA''), (''FUSI''), (''NODOM''), (''DAAC'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = v.c);
UPDATE m SET EstDiffusableHistorique = 1, EstDiffusableKbis = CASE WHEN m.Code IN (''FUSI'', ''NODOM'') THEN 1 ELSE 0 END, TexteParDefaut = v.t FROM rcs.TypeMention AS m
JOIN (VALUES (''OETSA'', N''Ouverture d''''un nouvel établissement complémentaire situé : [ADR_ETAB_MOD] à compter du [DATE_EFFET]''), (''FUSI'', N''Fusion[AUGM_CAP] : sociétés ayant participé à l''''opération : [ENTOUR_INSC] avec date d''''effet au [DATE_EFFET]''),
    (''ABDA'', N''Achat d''''une branche d''''activité de [BA_ACT] sise [ADR_ETAB_MOD] au prix stipulé de [BA_MONTANT] - Vendeur : [BA_VENDEUR] - Lieu des oppositions : [BA_DOM_ELU] - Date d''''effet : [DATE_EFFET]''), (''NODOM'', N''[NOM_DOMAINE_PM]''),
    (''DAAC'', N''Déclaration de début d''''activité suite à l''''achat de l''''établissement sis à [ADR_PRI] au prix stipulé de [MUT_MONTANT] - Vendeur : [MUT_VENDEUR] - Lieu des oppositions : [MUT_DOM_ELU] - Date d''''effet : [DATE_EFFET]'')) AS v (c, t) ON v.c = m.Code;
INSERT INTO jeu.TypeAnnonceV2 (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS) SELECT ''A0004'', ''0'' WHERE NOT EXISTS (SELECT 1 FROM jeu.TypeAnnonceV2 WHERE R_TYPEBODACC_VALEUR = ''A0004'');
INSERT INTO rcs.RoleEntourage (Code, Libelle) SELECT v.c, v.c FROM (VALUES (''PPRO''), (''PE''), (''FU''), (''APA'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.RoleEntourage WHERE Code = v.c);
-- Le précédent exploitant du principal transféré (D2632001002).
INSERT INTO rcs.Entourage (IdDossier, IdEtablissement, IdIdentite, IdAdresse, Role, Ordre, EstNonInscrit, EstSupprime) VALUES (3201001, 3201002, 3201002, 3201501, ''PE'', 1, 0, 0);
INSERT INTO rcs.NatureActe (Code, Libelle) SELECT ''SSP'', N''sous seing privé'' WHERE NOT EXISTS (SELECT 1 FROM rcs.NatureActe WHERE Code = ''SSP'');
INSERT INTO rcs.TypeOrigineFonds (Code, Libelle) SELECT ''A'', ''achat'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeOrigineFonds WHERE Code = ''A'');
INSERT INTO rcs.ModeExploitation (Code, Libelle) SELECT ''D'', N''Exploitation directe'' WHERE NOT EXISTS (SELECT 1 FROM rcs.ModeExploitation WHERE Code = ''D'');
INSERT INTO rcs.EtatEtablissement (Code, Libelle) SELECT v.c, v.c FROM (VALUES (''M''), (''O''), (''S'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.EtatEtablissement WHERE Code = v.c);
INSERT INTO ref.TypeAdresse (Code) SELECT v.c FROM (VALUES (''BR''), (''ANQ'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.TypeAdresse WHERE Code = v.c);
-- Le fonds mis en location-gérance, puis son locataire changé (MLGE, MLOG).
INSERT INTO rcs.TypeEvenementRegistre (Code) SELECT v.c FROM (VALUES (''MLGE''), (''MLOG'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = v.c);
UPDATE rcs.TypeEvenementRegistre SET TypesRcs = ''A1;B1;B2;D1'' WHERE Code IN (''MLGE'', ''MLOG'');
INSERT INTO rcs.TypeMention (Code, Nature) SELECT v.c, ''O'' FROM (VALUES (''MLGE''), (''MLOG'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = v.c);
UPDATE rcs.TypeMention SET TexteParDefaut = N''Mise en location gérance d''''un établissement sis [ADR_ETAB_MOD] à compter du [DATE_EFFET]'' WHERE Code = ''MLGE'';
UPDATE rcs.TypeMention SET TexteParDefaut = N''Modification du locataire gérant :[ENTOURAGE_LG] à compter du [DATE_EFFET]'' WHERE Code = ''MLOG'';
INSERT INTO rcs.RoleEntourage (Code, Libelle) SELECT ''LG'', ''LG'' WHERE NOT EXISTS (SELECT 1 FROM rcs.RoleEntourage WHERE Code = ''LG'');
INSERT INTO rcs.ModeExploitation (Code, Libelle) SELECT ''LF'', N''Loueur de fonds'' WHERE NOT EXISTS (SELECT 1 FROM rcs.ModeExploitation WHERE Code = ''LF'');
INSERT INTO rcs.EtatEtablissement (Code, Libelle) SELECT ''L'', ''L'' WHERE NOT EXISTS (SELECT 1 FROM rcs.EtatEtablissement WHERE Code = ''L'');
INSERT INTO rcs.DestinationEtablissement (Code, Libelle) SELECT ''LGP'', ''LGP'' WHERE NOT EXISTS (SELECT 1 FROM rcs.DestinationEtablissement WHERE Code = ''LGP'');
-- Un achat déjà annoncé paraît comme un début d''activité (DACR : B0003, MODIF).
INSERT INTO rcs.TypeEvenementRegistre (Code) SELECT ''DACR'' WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = ''DACR'');
UPDATE rcs.TypeEvenementRegistre SET RubriqueBodaccMorale = ''B0003'', CategorieBodaccMorale = ''MODIF'' WHERE Code = ''DACR'';
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES (9031401, ''4'', ''R'', ''des Fontaines'', ''38000'', ''GRENOBLE'', ''FRA''), (9031402, ''8'', ''R'', ''du Vendeur'', ''38000'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (9031401, ''Morale''), (9031402, ''Morale''), (9031403, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, FormeJuridique) VALUES (9031401, 9031401, 9031401, ''903140119'', ''PM'', N''MB1 LAMBDA'', ''SAS''), (9031402, 9031402, 9031401, ''903140218'', ''PM'', N''MB1 MU'', ''SAS''),
    (9031403, 9031403, 9031402, ''903140317'', ''PM'', N''VENDEUR DU MOULIN'', ''SARL'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (9031401, 9031401, ''B1'', ''2023B91401'', ''903140119'', ''20230115'', ''C'', 0, ''20230115'', ''1'', 0, 0, 0, 0, 0), (9031402, 9031402, ''B1'', ''2023B91402'', ''903140218'', ''20230115'', ''C'', 1, ''20230115'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO jeu.InscritMoral (IdDossier, Denomination, FormeJuridique, PublicationBodacc) VALUES (9031401, ''MB1 LAMBDA'', ''SAS'', 1), (9031402, ''MB1 MU'', ''SAS'', 1);
INSERT INTO jeu.Capital (IdInscrit, MonnaieCapital, MontantCapital, EstCapitalVariable) SELECT IdInscrit, ''EUR'', 1000, 0 FROM rcs.InscritMoral WHERE IdDossier IN (9031401, 9031402);
INSERT INTO jeu.Etablissement (Id, IdAdresse, IdDossier, TypeAdresse, EstSupprime, Ordre, Nic) VALUES (9031401, 9031401, 9031401, ''SPM'', 0, 1, ''00011''), (9031402, 9031401, 9031401, ''EPM'', 0, 1, ''00011''),
    (9031403, 9031401, 9031402, ''SPM'', 0, 1, ''00012''), (9031404, 9031402, 9031402, ''NQ'', 0, 1, NULL);
INSERT INTO jeu.Activite (Id, IdEtablissement, ActiviteDeclaree, CodeNaf, EstPermanente) VALUES (9031402, 9031402, N''Vente de moulins'', ''4778C'', 1), (9031404, 9031404, N''Boulangerie'', ''1071C'', 1);
INSERT INTO rcs.OrigineFonds (Nature, IdEtablissement, DateActe, EstTaciteReconduction, NatureActe, Montant, Monnaie, ElectionDomicile) VALUES (''Mutation'', 9031404, ''20261020'', 0, ''SSP'', 40000, ''EUR'', N''4 rue des Fontaines 38000 Grenoble'');
INSERT INTO rcs.Entourage (IdDossier, IdEtablissement, IdIdentite, IdAdresse, Role, Ordre, EstNonInscrit, EstSupprime, CodeGreffe) VALUES (9031402, 9031404, 9031403, 9031402, ''PPRO'', 1, 0, 0, ''3801'');';
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, IdDossier, EstEnCours) VALUES (9031401, 'D2631400001', NULL, 'A', 'MB1', @aujourdhui, 9031401, 0), (9031402, 'D2631400002', NULL, 'A', 'MB1', @aujourdhui, 9031401, 0),
    (9031403, 'D2631400003', NULL, 'A', 'MB1', @aujourdhui, 9031401, 0), (9031404, 'D2631400004', NULL, 'A', 'MB1', @aujourdhui, 9031402, 0),
    (9031405, 'D2631400005', NULL, 'A', 'MB1', @aujourdhui, 9031401, 0), (9031406, 'D2631400006', NULL, 'A', 'MB1', @aujourdhui, 9031401, 0);
-- L'article 55, celui d'un fonds acheté (PROC_IMMATPP.sql le pose aussi).
SET IDENTITY_INSERT fac.Article ON;
INSERT INTO fac.Article (Id, CodeArticle, Libelle, PrixUnitaire, TypeArticle, DateApplication, Statut, IdGroupeArticle)
SELECT 3403102, '26-55', 'Extrait du registre du commerce et des sociétés.', 2.03, 'PR', '20260302', 'A', 2300191 WHERE NOT EXISTS (SELECT 1 FROM fac.Article WHERE CodeArticle = '26-55');
SET IDENTITY_INSERT fac.Article OFF;
SET IDENTITY_INSERT fac.CorrespondanceArticle ON;
INSERT INTO fac.CorrespondanceArticle (Id, CodeArticleRemplace, CodeArticle, DateDebut, Regroupement, IdPeriodeTarif)
SELECT v.i, v.b, v.c, v.d, 'R-213', v.p FROM (VALUES (3403403, '21-55', '24-55', '20240501', 5), (3403404, '24-55', '26-55', '20260302', 6)) AS v (i, b, c, d, p) WHERE NOT EXISTS (SELECT 1 FROM fac.CorrespondanceArticle WHERE CodeArticleRemplace = v.b);
SET IDENTITY_INSERT fac.CorrespondanceArticle OFF;

-- Lot 23 du plan-30d57fd7 (31/12/2026) : les mentions d'office rapportees de 2026 (MORNR, MOSNR, MORBE) et l'alerte d'une part de SARL sans droit de vote. 3203701 : radiee d'office, etablissement ferme ;
-- 3203702 : la seule mention d'office (etat 2, cessation) ; 3203703 : radiee pour ses beneficiaires effectifs, son activite cessee avant.
EXEC sp_executesql N'
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES (3203701, ''7'', ''R'', ''des Radiations'', ''38000'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (3203701, ''Morale''), (3203702, ''Morale''), (3203703, ''Morale'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Denomination, FormeJuridique) VALUES (3203701, 3203701, 3203701, ''320370114'', ''PM'', N''MB1 NU'', ''SAS''),
    (3203702, 3203702, 3203701, ''320370213'', ''PM'', N''MB1 XI'', ''SAS''), (3203703, 3203703, 3203701, ''320370312'', ''PM'', N''MB1 OMICRON'', ''SAS'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, DateRadiation, DateCessation, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (3203701, 3203701, ''B1'', ''2023B93701'', ''320370114'', ''20230115'', ''C'', 0, ''20230115'', ''5'', ''20260901'', NULL, 0, 0, 0, 0, 0), (3203702, 3203702, ''B1'', ''2023B93702'', ''320370213'', ''20230115'', ''C'', 0, ''20230115'', ''2'', NULL, ''20260901'', 0, 0, 0, 0, 0),
    (3203703, 3203703, ''B1'', ''2023B93703'', ''320370312'', ''20230115'', ''C'', 0, ''20230115'', ''5'', ''20260901'', ''20260301'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO jeu.InscritMoral (IdDossier, Denomination, FormeJuridique, PublicationBodacc) VALUES (3203701, ''MB1 NU'', ''SAS'', 1), (3203702, ''MB1 XI'', ''SAS'', 1), (3203703, ''MB1 OMICRON'', ''SAS'', 1);
INSERT INTO jeu.Capital (IdInscrit, MonnaieCapital, MontantCapital, EstCapitalVariable) SELECT IdInscrit, ''EUR'', 1000, 0 FROM rcs.InscritMoral WHERE IdDossier IN (3203701, 3203702, 3203703);
INSERT INTO jeu.Etablissement (Id, IdAdresse, IdDossier, TypeAdresse, EstSupprime, Ordre, Nic) VALUES (3203701, 3203701, 3203701, ''SPM'', 0, 1, ''00011''), (3203702, 3203701, 3203701, ''AEPM'', 1, 100001, ''00011''),
    (3203703, 3203701, 3203702, ''SPM'', 0, 1, ''00012''), (3203704, 3203701, 3203702, ''EPM'', 0, 1, ''00012''), (3203705, 3203701, 3203703, ''SPM'', 0, 1, ''00013''), (3203706, 3203701, 3203703, ''EPM'', 0, 1, ''00013'');
INSERT INTO rcs.TypeEvenementRegistre (Code, EstObjetDepot, TypesRcs) SELECT v.c, 0, ''B1;C1;D1'' FROM (VALUES (''MORNR''), (''MOSNR''), (''MORBE'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = v.c);
INSERT INTO rcs.TypeMention (Code, Nature, EstDiffusableKbis, EstDiffusableHistorique, LibelleDeveloppe) SELECT v.c, ''O'', 0, 1, N''Rapport de la mention d''''office'' FROM (VALUES (''MORNR''), (''MOSNR''), (''MORBE'')) AS v (c)
    WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = v.c);
INSERT INTO edi.EquivalenceCode (Partenaire, Liste, CodeGreffe, CodePartenaire) SELECT N''NfeaiEmission'', N''ref.FormeJuridique'', N''SARL'', N''5499''
    WHERE NOT EXISTS (SELECT 1 FROM edi.EquivalenceCode WHERE Partenaire = N''NfeaiEmission'' AND Liste = N''ref.FormeJuridique'' AND CodeGreffe = N''SARL'');';
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, IdDossier, EstEnCours) VALUES (3203701, 'D2632003701', NULL, 'A', 'MB1', @aujourdhui, 3203701, 0), (3203702, 'D2632003702', NULL, 'A', 'MB1', @aujourdhui, 3203702, 0),
    (3203703, 'D2632003703', NULL, 'A', 'MB1', @aujourdhui, 3203703, 0), (3203704, 'D2632003704', NULL, 'A', 'MB1', @aujourdhui, 3200921, 0);
