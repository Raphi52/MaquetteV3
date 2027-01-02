-- Les demandes reçues d'Infogreffe à radier et à renouveler (DemandeRsmV2 ; lot 23 du plan-30d57fd7, 31/12/2026) : inscriptions 1102021 (à radier) et 1102022 (à renouveler). Aucune donnée réelle.
-- 1102621 radiation, une mainlevée et un acte qui n'y sert pas ; 1102622 radiation, une pièce à qualifier ; 1102623 renouvellement, un acte non admis ; 1102624 renouvellement, un acte admis.
EXEC(N'
INSERT INTO jeu.TypePieceDepotV2 (R_TYPEPJCREF_VALEUR, R_TYPEPJCREF_LIBELLE_ECRAN, R_TYPEPJCREF_CATEG_PJ) SELECT v.a, v.b, v.c FROM (VALUES
    (''RSM-MAINLEVEE'', ''Mainlevée (banc)'', ''2-ACTE''), (''RSM-AQUALIFIER'', ''Pièce à qualifier (banc)'', ''4-QUALIF'')) AS v (a, b, c) WHERE NOT EXISTS (SELECT 1 FROM jeu.TypePieceDepotV2 AS t WHERE t.R_TYPEPJCREF_VALEUR = v.a);
UPDATE rcs.TypeActeSurete SET TypesPiece = '';RSM-MAINLEVEE;'' WHERE Code = ''BR'';
INSERT INTO rcs.ReglageSurete (TypeSurete, Nom, Valeur, DateActivation) SELECT ''C'', ''EtatActeEnd'', ''4'', ''18000101'' WHERE NOT EXISTS (SELECT 1 FROM rcs.ReglageSurete WHERE TypeSurete = ''C'' AND Nom = ''EtatActeEnd'');
SET IDENTITY_INSERT rcs.Surete ON;
INSERT INTO rcs.Surete (Id, NumeroInscription, TypeSurete, EstParTransfert, DateInscription, DatePeremption, DateEffet, EstRenouvelable, DateDiffusion, NumeroRegistre) VALUES
    (1102021, ''2022C910021'', ''C'', 0, ''20220321'', ''21000321'', ''20220321'', 1, ''20220321'', ''22e0910021''), (1102022, ''2022C910022'', ''C'', 0, ''20220322'', ''21000322'', ''20220322'', 1, ''20220322'', ''22e0910022'');
SET IDENTITY_INSERT rcs.Surete OFF;
UPDATE rcs.Surete SET EstLiquide = 1, Monnaie = ''EUR'', MontantTotal = 1000 WHERE Id IN (1102021, 1102022);
INSERT INTO jeu.PartieSurete (Id, IdSurete, Qualite, Ordre, Civilite, Denomination, Siren, IdAdresse) VALUES
    (1102221, 1102021, ''Debiteur'', 1, ''PM'', ''DEBITEUR 21'', ''511020021'', 1102502), (1102222, 1102022, ''Debiteur'', 1, ''PM'', ''DEBITEUR 22'', ''511020022'', 1102502),
    (1102321, 1102021, ''Creancier'', 1, ''PM'', ''CREANCIER 21'', NULL, 1102501), (1102322, 1102022, ''Creancier'', 1, ''PM'', ''CREANCIER 22'', NULL, 1102501);
SET IDENTITY_INSERT rcs.FormaliteSurete ON;
INSERT INTO rcs.FormaliteSurete (Id, IdSurete, DateEffet, Texte, NumeroRegistre, Nature, TypeMention, Ordre) VALUES (1102721, 1102022, ''20230601'', ''Mention du banc avec son acte'', ''23e0910022'', ''Mention'', ''ADR'', 1);
SET IDENTITY_INSERT rcs.FormaliteSurete OFF;
INSERT INTO rcs.ActeSurete (IdSurete, IdFormalite, TypeActe, DateActe, Designation, IdPieceDemat) VALUES (1102022, NULL, ''SSP'', ''20220301'', ''acte de l''''inscription'', NULL), (1102022, 1102721, ''SSP'', ''20230501'', ''acte de la mention'', NULL);
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, IdSurete, Nom, CreeLe) VALUES
    (1102621, ''26911020621'', ''Q'', ''RAD_INS'', 0, NULL, ''RAD26FC21'', ''20260105''), (1102622, ''26911020622'', ''Q'', ''RAD_INS'', 0, NULL, ''RAD26FC22'', ''20260105''),
    (1102623, ''26911020623'', ''Q'', ''REN'', 0, NULL, ''REN26FC23'', ''20260105''), (1102624, ''26911020624'', ''Q'', ''REN'', 0, NULL, ''REN26FC24'', ''20260105'');
INSERT INTO jeu.SureteRecueV2 (DMTRSM_ID_DMTRSM, DMTRSM_ID_DMND, DMTRSM_UUID_FORMALITE, DMTRSM_NUM_INFOGREFFE, DMTRSM_CODE_GREFFE, DMTRSM_TYPE_FORMALITE, DMTRSM_DATE_CREATION, DMTRSM_JSON_FORMALITE) VALUES
    (1102921, 1102621, ''00000000-0000-0000-0000-000001102921'', ''RAD26FC21'', ''3801'', ''FORMALITE_RAD_RSM'', ''20260105'', ''{"body":{"client":{"numero_compte_greffe":"L3CPT"},"bordereau":{"numero_inscription_initiale":"2022C910099"}}}''),
    (1102922, 1102622, ''00000000-0000-0000-0000-000001102922'', ''RAD26FC22'', ''3801'', ''FORMALITE_RAD_RSM'', ''20260105'', ''illisible''),
    (1102923, 1102623, ''00000000-0000-0000-0000-000001102923'', ''REN26FC23'', ''3801'', ''FORMALITE_REN_RSM'', ''20260105'', NULL),
    (1102924, 1102624, ''00000000-0000-0000-0000-000001102924'', ''REN26FC24'', ''3801'', ''FORMALITE_REN_RSM'', ''20260105'', ''{"body":{"client":{"numero_compte_greffe":"L3CPT"}}}'');
INSERT INTO jeu.PieceDepotV2 (DMCOPJ_ID_DMCOPJ, DMCOPJ_DATE_CREATION, DMCOPJ_TYPE_PJ_CREFO, DMCOPJ_INDICE, DMCOPJ_NUM_ORDRE, DMCOPJ_NOM_FICHIER, DMCOPJ_DATE_PIECE, DMCOPJ_SUPPRIME, DMCOPJ_ID_DMTRSM) VALUES
    (1102931, ''20260105'', ''RSM-MAINLEVEE'', 1, 1, ''mainlevee.pdf'', ''20251215'', 0, 1102921), (1102932, ''20260105'', ''ABR-ASSP'', 1, 2, ''acte.pdf'', ''20251214'', 0, 1102921),
    (1102933, ''20260105'', ''RSM-AQUALIFIER'', 1, 1, ''inconnue.pdf'', NULL, 0, 1102922), (1102934, ''20260105'', ''RSM-MAINLEVEE'', 1, 1, ''mainlevee.pdf'', ''20251215'', 0, 1102923),
    (1102935, ''20260105'', ''ABR-ASSP'', 1, 1, ''avenant.pdf'', ''20251216'', 0, 1102924), (1102936, ''20260105'', ''RSM-BORDEREAU'', 1, 2, ''bordereau.pdf'', NULL, 0, 1102924);');
