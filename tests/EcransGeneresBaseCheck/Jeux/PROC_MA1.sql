-- « Modification d'un commerçant » (PROC_MA1 : MA1 et MAC de RIG v2), lot 4 du plan-30d57fd7, 28/12/2026. Identifiants 90301xx, noms fictifs. Joué après PROC_IMMAT et PROC_IMMATPP (client L11DEPOT).
--   9030101 : MA1 de MARTEL Lucie, qui paie ;  9030102 : MA1 de NOIRET Paul, micro-entrepreneur ;  9030103 : MAC de VASSEUR Ana, agent commercial ;  9030104 : MA1 validée ;  9030105 : supprimée (pas de ligne).
EXEC sp_executesql N'
INSERT INTO rcs.TypeEvenementRegistre (Code) SELECT v.c FROM (VALUES (''TSPP''), (''DOMI''), (''NOCOP''), (''CTEM''), (''COLL''), (''NUSA'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeEvenementRegistre WHERE Code = v.c);
-- Les libellés, le type d''annonce et l''objet du dépôt de RIG_DEV (CODE_EVENEMENT_RCS, 28/12/2026).
UPDATE e SET LibelleDeveloppe = v.l, EstObjetDepot = 1, RubriqueBodaccPhysique = v.b, CategorieBodaccPhysique = CASE WHEN v.b IS NOT NULL THEN ''MODIF'' END, TypesRcs = v.t
FROM rcs.TypeEvenementRegistre AS e JOIN (VALUES (''TSPP'', N''Transfert du principal établissement'', ''B0001'', ''A1;A2;AC''), (''DOMI'', N''Modification du domicile personnel'', NULL, ''A1;AC''), (''NOCOP'', N''Modification du nom commercial'', ''B0001'', ''A1;A2;AC''),
    (''CTEM'', N''Cessation temporaire d''''activité avec maintien d''''inscription au RCS'', ''B0001'', ''A1''), (''COLL'', N''Modification relative au conjoint collaborateur'', NULL, ''A1;AC''), (''NUSA'', N''Modification du nom d''''usage'', ''B0001'', ''A1;A2;AC'')) AS v (c, l, b, t) ON v.c = e.Code;
INSERT INTO rcs.TypeMention (Code, Nature, EstDiffusableKbis, EstDiffusableHistorique) SELECT v.c, ''O'', v.k, 1 FROM (VALUES (''TSPP'', 1), (''DOMIP'', 0), (''NOCOP'', 0), (''CTEM'', 1), (''COLL'', 0), (''NUSA'', 0)) AS v (c, k) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeMention WHERE Code = v.c);
IF NOT EXISTS (SELECT 1 FROM v2.CODE_TARIF_BODACC WHERE R_CODETARIFB_VALEUR = ''1'')
    INSERT INTO v2.CODE_TARIF_BODACC (R_CODETARIFB_VALEUR, R_CODETARIFB_LIBELLE_ECRAN, R_CODETARIFB_MONTANT, R_CODETARIFB_MONNAIE) VALUES (''1'', ''Modification RCS A'', 45.00, ''EUR'');
IF NOT EXISTS (SELECT 1 FROM v2.TYPE_BODACC WHERE R_TYPEBODACC_VALEUR = ''B0001'') INSERT INTO v2.TYPE_BODACC (R_TYPEBODACC_VALEUR, R_TYPEBODACC_TARIF_EN_COURS) VALUES (''B0001'', ''1'');
-- Les articles de RIG_DEV : 26-RCMPP et 26-43 (32,20 HT), la taxe 831 sans prix ; 26-RCMAC, 26-62 et 26-63 (2,03 HT). Le 802 est celui de PROC_MMA.sql, joué après : posé ici s''il manque, aux mêmes valeurs.
INSERT INTO v2.ARTICLE (ARTCL_ID_ARTCL, ARTCL_CODE_ARTICLE_RIG, ARTCL_LIBELLE, ARTCL_PRIX_UHT, ARTCL_TYPE_ARTICLE, ARTCL_DATE_APPLICATION, ARTCL_STATUT, ARTCL_CODE_ARTICLE_GREFFE, ARTCL_ID_ARTGR) VALUES
    (9030101, ''26-RCMPP'', ''Modification d''''une personne physique'', 0, ''TI'', ''20260302'', ''A'', ''26-RCMPP'', 2300191), (9030102, ''26-43'', ''Inscriptions modificatives pour les personnes visées au numéro 39'', 32.20, ''PR'', ''20260302'', ''A'', ''26-43'', 2300191),
    (9030103, ''831'', ''TAXES BODACC (Modification Commerçant)'', 0, ''PR'', ''20070203'', ''A'', ''831'', 2300191), (9030104, ''26-RCMAC'', ''Modification d''''un agent commercial'', 0, ''TI'', ''20260302'', ''A'', ''26-RCMAC'', 2300191),
    (9030107, ''B260'', ''MODIFICATION COMMERCANT'', 45.00, ''BO'', ''20180101'', ''A'', ''B260'', NULL),
    (9030105, ''26-62'', ''Inscription modificative'', 2.03, ''PR'', ''20260302'', ''A'', ''26-62'', 2300191), (9030106, ''26-63'', ''Extrait d''''inscription de la déclaration'', 2.03, ''PR'', ''20260302'', ''A'', ''26-63'', 2300191);
INSERT INTO v2.ARTICLE_COMPOSITION (X_ARTCP_ID_ARTCL_PERE, X_ARTCP_ID_ARTCL_FILS, X_ARTCP_QUANTITE) VALUES (9030103, 9030107, 1);
INSERT INTO v2.ARTICLE_CORRESP (ARTCO_ID_ARTCO, ARTCO_CODE_ARTICLE_BASE, ARTCO_CODE_ARTICLE_CORRESP, ARTCO_DATE_DEBUT, ARTCO_REGROUPEMENT, ARTCO_ID_ARCOP)
SELECT 9030100 + ROW_NUMBER() OVER (ORDER BY v.a, p.d), p.de + v.a, p.vers + v.a, p.d, ''R-'' + v.a, p.r FROM (VALUES (''RCMPP''), (''43''), (''RCMAC''), (''62''), (''63'')) AS v (a) CROSS JOIN (VALUES (''21-'', ''24-'', ''20240501'', 5), (''24-'', ''26-'', ''20260302'', 6)) AS p (de, vers, d, r);

INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES (''MR''), (''MME'')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES (9030101, ''4'', ''R'', ''des Tilleuls'', ''38000'', ''GRENOBLE'', ''FRA''), (9030102, ''8'', ''AV'', ''du Marché'', ''38000'', ''GRENOBLE'', ''FRA'');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (9030101, ''Physique''), (9030102, ''Physique''), (9030103, ''Physique'');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, IdAdresse, SirenDeclare, Civilite, Patronyme, Prenom) VALUES (9030101, 9030101, 9030102, ''903010101'', ''MME'', N''MARTEL'', N''Lucie''), (9030102, 9030102, 9030102, ''903010200'', ''MR'', N''NOIRET'', N''Paul''), (9030103, 9030103, 9030102, ''903010309'', ''MME'', N''VASSEUR'', N''Ana'');
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise) VALUES
    (9030101, 9030101, ''A1'', ''2020A90301'', ''903010101'', ''20200115'', ''C'', 0, ''20200115'', ''1'', 0, 0, 0, 0, 0), (9030102, 9030102, ''A1'', ''2021A90302'', ''903010200'', ''20210115'', ''C'', 0, ''20210115'', ''1'', 0, 0, 1, 0, 0),
    (9030103, 9030103, ''AC'', ''2022AC90303'', ''903010309'', ''20220115'', ''C'', 0, ''20220115'', ''1'', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
INSERT INTO jeu.InscritPhysique (IdDossier, Civilite, Patronyme, Prenoms, Prenom) VALUES (9030101, ''MME'', N''MARTEL'', N''Lucie Anne'', N''Lucie''), (9030102, ''MR'', N''NOIRET'', N''Paul'', N''Paul''), (9030103, ''MME'', N''VASSEUR'', N''Ana'', N''Ana'');
UPDATE rcs.DossierPhysique SET IdAdresseDomicile = 9030101 WHERE IdDossier IN (9030101, 9030102, 9030103);
INSERT INTO jeu.Etablissement (Id, IdAdresse, IdDossier, TypeAdresse, EstSupprime, Ordre, Nic, NomCommercial) VALUES (9030101, 9030102, 9030101, ''EPP'', 0, 1, ''00011'', N''AU FIL DE LUCIE''), (9030102, 9030102, 9030102, ''EPP'', 0, 1, ''00011'', NULL), (9030103, 9030102, 9030103, ''APA'', 0, 1, ''00011'', NULL);
INSERT INTO jeu.Activite (Id, IdEtablissement, ActiviteDeclaree, CodeNaf, EstPermanente) VALUES (9030101, 9030101, N''Mercerie'', ''4751Z'', 1), (9030102, 9030102, N''Vente de jouets'', ''4765Z'', 1), (9030103, 9030103, N''Agent commercial'', ''4619B'', 1)';
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, ValideeLe, IdDossier, EstEnCours) VALUES
    (9030101, 'D2690301001', NULL, 'A', 'MA1', DATEADD(day, -1, @aujourdhui), NULL, 9030101, 0), (9030102, 'D2690301002', NULL, 'A', 'MA1', DATEADD(day, -2, @aujourdhui), NULL, 9030102, 0),
    (9030103, 'D2690301003', NULL, 'A', 'MAC', DATEADD(day, -3, @aujourdhui), NULL, 9030103, 0), (9030104, 'D2690301004', NULL, 'V', 'MA1', DATEADD(day, -5, @aujourdhui), DATEADD(day, -4, @aujourdhui), 9030101, 0),
    (9030105, 'D2690301005', NULL, 'X', 'MA1', DATEADD(day, -5, @aujourdhui), NULL, 9030101, 0);
