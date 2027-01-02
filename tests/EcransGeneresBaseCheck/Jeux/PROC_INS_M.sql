-- Le jeu de « Inscriptions en masse » (PROC_INS_M ; lot 11 du plan-9ec7f16d, 23/12/2026) : identifiants 1101xxx. Joue apres PROC_CINS.sql, dont il garde les types
-- (L, C, R, S), les series et les tables d'inscription. Les lignes recues se posent par les vues jeu.*V2 (Communs/LiensDuJeu.InscriptionsRecues.cs). Aucune donnee reelle.
-- Lots : E9001 a traiter (quatre inscriptions de types differents), E9002 arrive apres la date de travail, E9003 traite, E9004 valide, E9005 facture, E9006 tout rejete et valide.
EXEC(N'
INSERT INTO rcs.TypeSurete (Code, Libelle, SerieNumero, ValiditeAnnees, EstRenouvelable, EstMontantObligatoire)
    SELECT v.a, v.b, v.c, 5, 1, 0 FROM (VALUES (''L'', ''Location'', ''ELM''), (''C'', ''Crédit bail'', ''ECB''), (''R'', ''Réserve de propriété'', ''ERP''), (''S'', ''Sécurité sociale'', ''ESS'')) AS v (a, b, c)
    WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeSurete AS t WHERE t.Code = v.a);
UPDATE rcs.TypeSurete SET LibelleDeveloppe = ''Contrat du banc '' + Code WHERE Code IN (''L'', ''C'', ''R'', ''S'');
INSERT INTO rcs.ReglageSurete (TypeSurete, Nom, Valeur, DateActivation)
    SELECT v.t, v.n, v.v, ''18000101'' FROM (VALUES (1101901, ''C'', ''TypeNumeroMetier'', ''ECB''), (1101902, ''R'', ''TypeNumeroMetier'', ''ERP''), (1101903, ''S'', ''TypeNumeroMetier'', ''ESS''), (1101904, ''S'', ''NbAnneeDeValidite'', ''2''),
        (1101905, ''S'', ''NbMoisDeValidite'', ''6''), (1101906, ''S'', ''IsRenouvelable'', ''0''), (1101907, ''C'', ''NbAnneeDeValidite'', ''5''), (1101908, ''R'', ''NbAnneeDeValidite'', ''5''), (1101909, ''C'', ''IsRenouvelable'', ''1''),
        (1101910, ''L'', ''TypeNumeroMetier'', ''ELM''), (1101911, ''L'', ''NbAnneeDeValidite'', ''5''), (1101912, ''C'', ''IsObliCreEndMontant'', ''0''), (1101913, ''R'', ''IsObliCreEndMontant'', ''0''), (1101914, ''L'', ''IsObliCreEndMontant'', ''0''),
        (1101915, ''S'', ''IsObliCreEndMontant'', ''1'')) AS v (i, t, n, v)
    WHERE NOT EXISTS (SELECT 1 FROM rcs.ReglageSurete AS p WHERE p.TypeSurete = v.t AND p.Nom = v.n);');
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut)
    SELECT v.t, a.a, 'ALC', 4, v.l, 6, 1 FROM (VALUES ('ELM', 'L'), ('ECB', 'C'), ('ERP', 'R'), ('ESS', 'S')) AS v (t, l) CROSS JOIN (VALUES (YEAR(@aujourdhui)), (YEAR(@aujourdhui) - 1)) AS a (a)
    WHERE NOT EXISTS (SELECT 1 FROM num.Compteur AS c WHERE c.Type = v.t AND c.Annee = a.a);
INSERT INTO ref.Civilite (Code) SELECT v.c FROM (VALUES ('PM'), ('MME')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM ref.Civilite WHERE Code = v.c);
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NomVoie, CodePostal, Localite, Pays) VALUES (1101501, '1 rue du Bailleur', '75001', 'PARIS', 'FRA'), (1101502, '2 rue du Preneur', '38000', 'GRENOBLE', 'FRA'), (1101503, '3 rue du Siege', '38000', 'GRENOBLE', 'FRA');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rcs.Personne ON;
INSERT INTO rcs.Personne (Id, Nature) VALUES (1101301, 'Morale');
SET IDENTITY_INSERT rcs.Personne OFF;
SET IDENTITY_INSERT rcs.Identite ON;
INSERT INTO rcs.Identite (IdPersonne, Id, SirenDeclare, Civilite, Denomination, IdAdresse) VALUES (1101301, 1101301, '511010301', 'PM', 'PRENEUR DU BANC', 1101503);
SET IDENTITY_INSERT rcs.Identite OFF;
SET IDENTITY_INSERT rcs.Dossier ON;
INSERT INTO rcs.Dossier (Id, IdIdentite, TypeRcs, NumeroGestion, Siren, DateImmatriculation, MotifImmatriculation, EstSansActivite, ModifieLe, EtatDossier, EstSirenProvisoire, EstAccre, EstAutoEntrepreneur, EstEirl, EstAutoEntrepreneurRegularise)
    VALUES (1101301, 1101301, 'B1', '2016B11301', '511010301', '20160101', 'C', 0, '20160101', '1', 0, 0, 0, 0, 0);
SET IDENTITY_INSERT rcs.Dossier OFF;
EXEC(N'
INSERT INTO edi.MotifRejetInscription (Code, Libelle) VALUES (''67'', ''Divers / contacter le greffe''), (''80'', ''Défaut de montant'');
INSERT INTO jeu.CreancierEmetteurV2 (IMCRN_ID_IMCRN, IMCRN_ID_ADRBS, IMCRN_NUMERO_EDI, IMCRN_CIVILITE, IMCRN_NOM) VALUES (1101401, 1101501, ''BANC'', ''PM'', ''BAILLEUR DU BANC'');');
DECLARE @hier datetime = DATEADD(day, -1, CONVERT(date, @aujourdhui)), @demain datetime = DATEADD(day, 400, CONVERT(date, @aujourdhui));
EXEC sp_executesql N'
INSERT INTO jeu.LotInscriptionV2 (IMLOT_ID_IMLOT, IMLOT_ID_IMCRN, IMLOT_NUMERO_EDI, IMLOT_ETAT_TRAITEMENT, IMLOT_DATE_ARRIVEE, IMLOT_NUMERO_FACTURE) VALUES
    (1101001, 1101401, ''E9001'', ''A'', ''20250602'', NULL), (1101002, 1101401, ''E9002'', ''A'', @demain, NULL), (1101003, 1101401, ''E9003'', ''T'', ''20250603'', NULL), (1101004, 1101401, ''E9004'', ''V'', ''20250604'', NULL),
    (1101005, 1101401, ''E9005'', ''F'', ''20250605'', ''25-009005''), (1101006, 1101401, ''E9006'', ''V'', ''20250606'', NULL);
INSERT INTO jeu.InscriptionRecueV2 (IMINS_ID_IMINS, IMINS_ID_IMLOT, IMINS_NUMERO_EDI, IMINS_TYPE_INSCRIPTION, IMINS_DATE_INSCRIPTION, IMINS_DATE_EXPIRATION, IMINS_ETAT_TRAITEMENT, IMINS_MOTIF_REJET, IMINS_DESCRIPTION_BIEN,
    IMINS_MONTANT_TOTAL, IMINS_MONNAIE, IMINS_REFERENCE_CONTRAT) VALUES
    (1101101, 1101001, ''9101'', ''C'', NULL, ''20300630'', ''A'', NULL, ''1 PRESSE DU BANC'', 12000, ''EUR'', ''CTR-1''), (1101102, 1101001, ''9102'', ''L'', NULL, ''20290630'', ''A'', NULL, ''1 CHARIOT DU BANC'', NULL, ''EUR'', ''CTR-2''),
    (1101103, 1101001, ''9103'', ''R'', NULL, ''20280630'', ''A'', NULL, ''1 FOUR DU BANC'', NULL, ''EUR'', ''CTR-3''), (1101104, 1101001, ''9104'', ''S'', NULL, NULL, ''A'', NULL, NULL, NULL, ''EUR'', ''CTR-4''),
    (1101105, 1101002, ''9105'', ''C'', NULL, NULL, ''A'', NULL, ''1 PRESSE DU BANC'', 1, ''EUR'', NULL), (1101106, 1101003, ''9106'', ''C'', ''20250610'', NULL, ''V'', NULL, ''1 PRESSE DU BANC'', 500, ''EUR'', NULL),
    (1101107, 1101004, ''9107'', ''C'', ''20250610'', NULL, ''V'', NULL, ''1 PRESSE DU BANC'', 500, ''EUR'', NULL), (1101108, 1101004, ''9108'', ''C'', ''20250610'', NULL, ''V'', NULL, ''1 TOUR DU BANC'', 500, ''EUR'', NULL),
    (1101109, 1101005, ''9109'', ''C'', ''20250610'', NULL, ''V'', NULL, ''1 PRESSE DU BANC'', 500, ''EUR'', NULL), (1101110, 1101006, ''9110'', ''C'', ''20250610'', NULL, ''N'', ''67'', ''1 PRESSE DU BANC'', 500, ''EUR'', NULL);
INSERT INTO jeu.DebiteurRecuV2 (IMDEB_ID_IMDEB, IMDEB_ID_ADRBS, IMDEB_ID_IMINS, IMDEB_ID_RPRTR, IMDEB_NUM_ORDRE, IMDEB_CIVILITE, IMDEB_DENOMINATION, IMDEB_NUM_SIREN)
    SELECT IMINS_ID_IMINS + 100, 1101502, IMINS_ID_IMINS, CASE WHEN IMINS_ETAT_TRAITEMENT = ''V'' AND IMINS_ID_IMINS <> 1101106 THEN 1101301 END, 1, ''PM'', ''PRENEUR DU BANC'', ''511010301''
    FROM jeu.InscriptionRecueV2 WHERE IMINS_ID_IMINS BETWEEN 1101101 AND 1101110;', N'@demain datetime', @demain;
INSERT INTO soc.Reglage (Code, Libelle, Valeur) SELECT v.c, v.l, v.v FROM (VALUES ('IM_EDITER_BORDEREAU', 'Bordereaux des inscriptions en masse (banc)', '1111'), ('IM_CODE_ARTICLE_AVEC_COURRIER', 'Article avec courrier (banc)', 'NON'),
    ('IM_ID_CLIENT_EXPERIAN', 'Client facture des inscriptions en masse (banc)', '2603602'), ('IM_AFFICHER_LOT_SUIVANT', 'Enchainer sur le lot suivant (banc)', 'OUI')) AS v (c, l, v)
    WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS r WHERE r.Code = v.c);
EXEC(N'INSERT INTO edi.TarifInscription (CodeArticle, TypesSurete, EstParCourrier, EstRenouvellement, EstSousSeuil) VALUES (''24-PNLM'', ''C;L'', 0, NULL, NULL), (''24-PNLMC'', ''C;L'', 1, NULL, NULL), (''24-PNLM'', ''R'', 0, NULL, 1);
INSERT INTO jeu.ParametreEditionV2 (PRMED_CODE, PRMED_LIBELLE) SELECT ''IM_FACTURE'', ''facture des inscriptions en masse'' WHERE NOT EXISTS (SELECT 1 FROM jeu.ParametreEditionV2 WHERE PRMED_CODE = ''IM_FACTURE'');');
