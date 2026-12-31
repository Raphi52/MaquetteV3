-- Jeu de LecteurRemplacementActeur / EcrivainRemplacementActeur (« Remplacer un acteur », PROC_SUPP_ACTEUR_JUD), lot 14 du plan-676a4b19.
-- Identifiants 24005xx, abreges « ...14... ». Les tables de liaison des cinq types d'acteurs (LiaisonsActeur.cs) sont creees par les jeux
-- joues avant (PROC_CHM, PROC_COMPO, PROC_COURRIERM, PROC_DEST_REDA, PROC_GCONV, PROC_RAPPACTEUR...) ; ce jeu ajoute les colonnes qui
-- manquent (nullables : les INSERT des autres jeux ne les nomment pas), et cree celles qu'aucun jeu ne cree avant lui : INSTANCE_JUGE (la
-- definition de PROC_XXAFF.sql, joue apres, plus JUGIN_ID_JUG), DEMAT_CFEC et INTERVENANT_PC (aucun autre jeu). Les lignes : un juge lie
-- par deux « juges d'instance » (INSTANCE_JUGE, sans lecteur ailleurs) aux affaires de PROC_IMPLEG.sql, son remplacant actif et un juge
-- inactif ; un intervenant PC lie a la PC 1400101 de PROC_CHM.sql et son remplacant ; un mandataire PC lie par un depot CFEC et son
-- remplacant ; un remplacement deja fait (ACTEUR_SUPP).
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_ID_DEPOSANT') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_ID_DEPOSANT int NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_TYPE_DEPOSANT') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_TYPE_DEPOSANT varchar(50) NULL;
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_ID_MNDPC') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_ID_MNDPC int NULL;
IF OBJECT_ID(N'v2.DEMAT_CFEC') IS NULL
    CREATE TABLE v2.DEMAT_CFEC (CFEC_ID_CFEC int NOT NULL PRIMARY KEY, CFEC_ID_MANDATAIRE_PC int NULL);

EXEC sp_executesql N'
INSERT INTO jeu.JugeV2 (JUG_ID_JUG, JUG_ABREGE, JUG_CIVILITE, JUG_NOM, JUG_PRENOM, JUG_ACTIF) VALUES
    (2400501, ''J14R'', ''MR'', ''REMPLACE'', ''Jules'', 1), (2400502, ''J14K'', ''MME'', ''GARDE'', ''Karine'', 1),
    (2400503, ''J14X'', ''MR'', ''INACTIF'', ''Xavier'', 0);
INSERT INTO jeu.InstanceMagistratV2 (JUGIN_ID_JUGIN, JUGIN_ID_INSTN, JUGIN_ID_JUG) VALUES (2400551, 2000701, 2400501), (2400552, 2000702, 2400501);
INSERT INTO jeu.IntervenantHabituelV2 (INTRPR_ID_INTRPR, INTRPR_CIVILITE, INTRPR_NOM, INTRPR_QUALIF_PROFESSION, INTRPR_ABREGE) VALUES
    (2400511, ''ME'', ''INTERV REMPLACE'', ''AJ'', ''I14R''), (2400512, ''ME'', ''INTERV GARDE'', ''AJ'', ''I14K'');
INSERT INTO jeu.IntervenantProcedureV2 (INTRP_ID_INTRP, INTRP_ID_PRCLL, INTRP_NOM, INTRP_ID_INTRPR) VALUES (2400561, 1400101, ''INTERV REMPLACE'', 2400511);
INSERT INTO jeu.MandataireNommeV2 (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM, MNDPC_COMPLEMENT_NOM, MNDPC_ABREGE, MNDPC_ACTIF) VALUES
    (2400531, ''ME'', ''MANDA REMPLACE'', ''Selarl'', ''M14R'', 1), (2400532, ''ME'', ''MANDA GARDE'', ''Selarl'', ''M14K'', 1);
INSERT INTO v2.DEMAT_CFEC (CFEC_ID_CFEC, CFEC_ID_MANDATAIRE_PC) VALUES (2400571, 2400531);
INSERT INTO v2.ACTEUR_SUPP (ACTSUP_ID_ACTSUP, ACTSUP_TABLE_SUPP, ACTSUP_ID_SUPP, ACTSUP_ID_REMPL, ACTSUP_REQUETE, ACTSUP_DATE_CREATION, ACTSUP_AUTEUR,
                            ACTSUP_SUPP_DESIGNATION, ACTSUP_REMPL_DESIGNATION) VALUES
    (2400591, ''JUGE'', 2400599, 2400502, ''Aucune mise à jour à faire'', ''20260115'', ''BANC'', ''ANCIEN Juge (J14A)'', ''GARDE Karine (J14K)'');
';
