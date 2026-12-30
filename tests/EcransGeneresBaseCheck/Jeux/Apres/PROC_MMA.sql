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
