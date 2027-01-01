-- Les deux jugements qui rendent définitif un nantissement judiciaire (JugementDefinitifV2 ; lot 4 du plan-502d009e, 30/12/2026) : identifiants 1317 3xx. Aucune donnée réelle.
-- 301 judiciaire (J) ; 302 de parts (Z), sa société émettrice au dossier ; 303 J non renouvelable ; 304 crédit-bail à mentionner. WINS du banc : 10/02/2026.
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'INS_NJD') INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) VALUES ('INS_NJD', N'Nantissement judiciaire définitif', 'DLL', 0);
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'INS_NJSCD') INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) VALUES ('INS_NJSCD', N'Nantissement judiciaire de parts définitif', 'DLL', 0);
INSERT INTO soc.RoleFonction (Role, Fonction) SELECT 'BANC', f.Code FROM soc.Fonction AS f WHERE f.Code IN ('INS_NJD', 'INS_NJSCD') AND NOT EXISTS (SELECT 1 FROM soc.RoleFonction AS r WHERE r.Role = 'BANC' AND r.Fonction = f.Code);
EXEC(N'
INSERT INTO rcs.TypeSurete (Code, Libelle, SerieNumero, ValiditeAnnees, EstRenouvelable, EstMontantObligatoire)
    SELECT v.a, v.b, v.c, 3, 1, 0 FROM (VALUES (''J'', ''Nantissement judiciaire'', ''ENJ''), (''Z'', ''Nantissement judiciaire de parts sociales'', ''ENZ'')) AS v (a, b, c) WHERE NOT EXISTS (SELECT 1 FROM rcs.TypeSurete AS t WHERE t.Code = v.a);
SET IDENTITY_INSERT rcs.Surete ON;
INSERT INTO rcs.Surete (Id, NumeroInscription, TypeSurete, EstParTransfert, DateInscription, DatePeremption, EstRenouvelable, DateDiffusion) VALUES
    (1317301, ''2026J013301'', ''J'', 0, ''20260105'', ''21000105'', 1, ''20260105''), (1317302, ''2026Z013302'', ''Z'', 0, ''20260106'', ''21000106'', 1, ''20260106''),
    (1317303, ''2026J013303'', ''J'', 0, ''20260107'', ''21000107'', 0, ''20260107''), (1317304, ''2026V013304'', ''V'', 0, ''20260108'', ''21000108'', 1, ''20260108'');
SET IDENTITY_INSERT rcs.Surete OFF;
INSERT INTO jeu.PartieSurete (Id, IdSurete, Ordre, Civilite, Denomination, Siren, Qualite)
    SELECT 1317310 + n, 1317300 + n, 1, ''PM'', CONCAT(''JUGE DU BANC '', n), CONCAT(''51317330'', n), ''Debiteur'' FROM (VALUES (1), (2), (3), (4)) AS v (n);
INSERT INTO rcs.PartieSurete (IdSurete, Qualite, Ordre, IdDossier, IdIdentite) SELECT 1317302, ''SocieteEmettrice'', 1, (SELECT MIN(Id) FROM rcs.Dossier), (SELECT MIN(Id) FROM rcs.Identite);');
-- Les demandes de mention reçues d'Infogreffe (DemandeRsmV2 ; lot 23 du plan-30d57fd7, 31/12/2026) : 1317121 un acte admis, 1317122 un acte qu'une inscription de crédit-bail n'admet pas.
EXEC(N'
SET IDENTITY_INSERT rcs.Surete ON;
INSERT INTO rcs.Surete (Id, NumeroInscription, TypeSurete, EstParTransfert, DateInscription, DatePeremption, EstRenouvelable, DateDiffusion) VALUES (1317305, ''2026V013305'', ''V'', 0, ''20260108'', ''21000108'', 1, ''20260108'');
SET IDENTITY_INSERT rcs.Surete OFF;
INSERT INTO jeu.PartieSurete (Id, IdSurete, Ordre, Civilite, Denomination, Siren, Qualite) VALUES (1317315, 1317305, 1, ''PM'', ''JUGE DU BANC 5'', ''513173305'', ''Debiteur'');
INSERT INTO rcs.ActeParTypeSurete (TypeSurete, TypeActe, EstAdmisInscription, EstAdmisRadiation, EstAuteurObligatoire) SELECT ''V'', ''SSP'', 1, 0, 0 WHERE NOT EXISTS (SELECT 1 FROM rcs.ActeParTypeSurete WHERE TypeSurete = ''V'' AND TypeActe = ''SSP'');
INSERT INTO rcs.ReglageSurete (TypeSurete, Nom, Valeur, DateActivation) SELECT ''V'', ''EtatActeEnd'', ''4'', ''18000101'' WHERE NOT EXISTS (SELECT 1 FROM rcs.ReglageSurete WHERE TypeSurete = ''V'' AND Nom = ''EtatActeEnd'');
INSERT INTO jeu.TypePieceDepotV2 (R_TYPEPJCREF_VALEUR, R_TYPEPJCREF_LIBELLE_ECRAN, R_TYPEPJCREF_CATEG_PJ) SELECT ''RSM-SANSNATURE'', ''Acte sans nature (banc)'', ''2-ACTE'' WHERE NOT EXISTS (SELECT 1 FROM jeu.TypePieceDepotV2 WHERE R_TYPEPJCREF_VALEUR = ''RSM-SANSNATURE'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, IdSurete, Nom, CreeLe) VALUES
    (1317121, ''26017000121'', ''Q'', ''MMA'', 0, NULL, ''MO26FC121'', ''20260105''), (1317122, ''26017000122'', ''Q'', ''MMA'', 0, NULL, ''MO26FC122'', ''20260105'');
INSERT INTO jeu.SureteRecueV2 (DMTRSM_ID_DMTRSM, DMTRSM_ID_DMND, DMTRSM_UUID_FORMALITE, DMTRSM_NUM_INFOGREFFE, DMTRSM_CODE_GREFFE, DMTRSM_TYPE_FORMALITE, DMTRSM_CATEGORIE_SURETE, DMTRSM_DATE_CREATION, DMTRSM_JSON_FORMALITE) VALUES
    (1317921, 1317121, ''00000000-0000-0000-0000-000001317921'', ''MO26FC121'', ''3801'', ''FORMALITE_MOD_RSM'', NULL, ''20260105'', ''{"body":{"client":{"numero_compte_greffe":"L3CPT"}}}''),
    (1317922, 1317122, ''00000000-0000-0000-0000-000001317922'', ''MO26FC122'', ''3801'', ''FORMALITE_MOD_RSM'', ''CL'', ''20260105'', NULL);
INSERT INTO jeu.PieceDepotV2 (DMCOPJ_ID_DMCOPJ, DMCOPJ_DATE_CREATION, DMCOPJ_TYPE_PJ_CREFO, DMCOPJ_INDICE, DMCOPJ_NUM_ORDRE, DMCOPJ_NOM_FICHIER, DMCOPJ_DATE_PIECE, DMCOPJ_SUPPRIME, DMCOPJ_ID_DMTRSM) VALUES
    (1317931, ''20260105'', ''ABR-ASSP'', 1, 1, ''avenant.pdf'', ''20251220'', 0, 1317921), (1317932, ''20260105'', ''RSM-SANSNATURE'', 1, 1, ''divers.pdf'', NULL, 0, 1317922);');
