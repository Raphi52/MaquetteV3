-- Le jeu de « Surveillances reçues » (PROC_INS_S ; écran du lot 6 du plan-30d57fd7, jeu ajouté le 25/12/2026, conv-3115) : identifiants 1104xxx. Joue apres PROC_INS_M.sql, dont il reprend
-- l'entreprise 1101301 et ses adresses. Les lignes recues se posent par les vues jeu.*V2. Aucune donnee reelle.
-- Lots : 90000001 a traiter (quatre surveillances), 90000002 traite, 90000003 valide, 90000004 emis.
EXEC(N'
INSERT INTO edi.EquivalenceCode (Partenaire, Liste, CodeGreffe, CodePartenaire) VALUES (''Surveillances'', ''privilege'', ''71'', ''G''), (''Surveillances'', ''privilege'', ''50'', ''S'');
INSERT INTO edi.MotifRejetSurveillance (Code, Libelle) VALUES (''10'', ''Surveillance impossible car société radiée''), (''14'', ''Adresse erronée'');
-- L''entreprise 1101301 est deja surveillee a son siege (1101503) : un privilege general reprend cette adresse.
INSERT INTO jeu.SocieteSurveilleeV2 (DEB_TRSCOD_ID_TRSCOD, DEB_TRSCOD_ID_ENTRP, DEB_TRSCOD_ID_ADRBS) VALUES (1104601, 1101301, 1101503);
INSERT INTO jeu.LotSurveillanceV2 (ISLOT_ID_ISLOT, ISLOT_NUMERO_EDI, ISLOT_ETAT_TRAITEMENT, ISLOT_DATE_ARRIVEE, ISLOT_CODE_CLIENT, ISLOT_NOM_CLIENT) VALUES
    (1104001, ''90000001'', ''A'', ''20250602'', ''BANC'', ''ORGANISME DU BANC''), (1104002, ''90000002'', ''T'', ''20250603'', ''BANC'', ''ORGANISME DU BANC''), (1104003, ''90000003'', ''V'', ''20250604'', ''BANC'', ''ORGANISME DU BANC''),
    (1104004, ''90000004'', ''E'', ''20250605'', ''BANC'', ''ORGANISME DU BANC'');
INSERT INTO jeu.DebiteurSurveilleV2 (ISDEB_ID_ISDEB, ISDEB_ID_ISLOT, ISDEB_ID_ADRBS, ISDEB_ID_RPRTR, ISDEB_ID_ADRBS_CIBLE, ISDEB_ID_TRSCOD, ISDEB_ETAT_TRAITEMENT, ISDEB_NUM_SURVEILLANCE, ISDEB_DATE_DEMANDE, ISDEB_REF_CLIENT,
    ISDEB_CODE_CATALOGUE_IP, ISDEB_TYPE_MOUVEMENT, ISDEB_SIREN, ISDEB_DENOMINATION) VALUES
    (1104101, 1104001, 1101502, NULL, NULL, NULL, ''A'', ''8101'', ''20250530'', ''REF-1'', ''71'', ''00'', ''511010301'', ''PRENEUR DU BANC''), (1104102, 1104001, 1101502, NULL, NULL, NULL, ''A'', ''8102'', ''20250530'', ''REF-2'', ''50'', ''00'', ''511010301'', ''PRENEUR DU BANC''),
    (1104103, 1104001, 1101502, NULL, NULL, NULL, ''A'', ''8103'', ''20250530'', ''REF-3'', ''71'', ''00'', ''511040303'', ''INCONNUE DU BANC''), (1104104, 1104001, 1101502, NULL, NULL, NULL, ''A'', ''8104'', ''20250530'', ''REF-4'', ''71'', ''00'', ''511040304'', ''RADIEE DU BANC''),
    (1104105, 1104002, 1101502, 1101301, 1101503, 1104601, ''V'', ''8105'', ''20250530'', ''REF-5'', ''71'', ''02'', ''511010301'', ''PRENEUR DU BANC''), (1104106, 1104003, 1101502, 1101301, 1101503, 1104601, ''V'', ''8106'', ''20250530'', ''REF-6'', ''71'', ''02'', ''511010301'', ''PRENEUR DU BANC''),
    (1104107, 1104004, 1101502, NULL, NULL, NULL, ''N'', ''8107'', ''20250530'', ''REF-7'', ''71'', ''14'', ''511040307'', ''REJETEE DU BANC'');');
-- Le motif des non-inscrits crees par cet ecran (TYPE_NON_INSCRIT de RIG_DEV ; EdiIsNouvelleEntreprise.sql).
INSERT INTO rcs.MotifNonInscrit (Code, Libelle) SELECT 'INS_S', 'Surveillance des inscriptions' WHERE NOT EXISTS (SELECT 1 FROM rcs.MotifNonInscrit WHERE Code = 'INS_S');
