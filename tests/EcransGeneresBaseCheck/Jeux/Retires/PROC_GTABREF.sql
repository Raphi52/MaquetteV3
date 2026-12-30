-- Jeu de LecteurTablesReference / EcrivainTablesReference (« Tables de référence », PROC_GTABREF), lot 14 du plan-676a4b19.
-- Codes « G14... ». Les tables aux types de RIG_DEV (RigBaseGreffe\GREFFE\PC_ETAT.cs, PC_ETAT_ZONE.cs, DEMAT_CFEC_AJMJ_TYPE_DEPOT.cs ;
-- Source\BaseDeDonnées\RigDatabase\dbo\Tables\PC_ETAT_HISTO.sql, PC_ETAT_SUIVANT.sql, PC_ETAT_SAISIE.sql, PC_ETAT_DJ_EP.sql), sans
-- leurs cles etrangeres (la base V3 ne les a pas recopiees : l'ecrivain controle les citations avant d'ecrire). Les codes d'evenement
-- G14EV1 / G14EV0 (avec / sans depot PC) servent a l'evenement de procedure d'un type AJMJ ; CODE_EVE_PRO et CATEGORIE_DEPOT aux
-- colonnes de PROC_DEP.sql (DepotsPcV2.CodeAsync les lit).
-- fix-ok: 3e reprise du lot 14 (27/11/2026) -- le controle final a releve qu'un etat de PC refusait tous ses champs hors libelle et
-- case ; lu dans la copie de dev (jeu.EtatProcedureV2) : 4 etats coches sur resolution du plan sans code cloture (RPRLJSF, RPRLJSO, RPSLJSF,
-- RPSLJSO), que la V2 refuse d'enregistrer -- d'ou G14P et le code cloture G14CL, joues par PROC_GTABREF.gestes.
IF OBJECT_ID(N'v2.PC_ETAT_ZONE') IS NULL
    CREATE TABLE v2.PC_ETAT_ZONE (R_PCETATZONE_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_PCETATZONE_LIBELLE_ECRAN varchar(50) NOT NULL,
        R_PCETATZONE_SYNONYME varchar(16) NOT NULL, R_PCETATZONE_ISO varchar(20) NOT NULL, R_PCETATZONE_ABREGE_EDIT varchar(5) NULL,
        R_PCETATZONE_SIMPLIFIE_EDIT varchar(100) NOT NULL, R_PCETATZONE_DEVELOPPE_EDIT varchar(1000) NOT NULL,
        R_PCETATZONE_EXHAUSTIF_EDIT varchar(max) NULL, R_PCETATZONE_DATE_CREATION datetime NOT NULL, R_PCETATZONE_AUTEUR_CREATION varchar(50) NULL,
        R_PCETATZONE_DATE_MODIF datetime NULL, R_PCETATZONE_AUTEUR_MODIF varchar(50) NULL, R_PCETATZONE_DATE_DESACTIVATION datetime NULL,
        R_PCETATZONE_ETAT varchar(1) NOT NULL, R_PCETATZONE_UTILISABLE_SAISIE bit NOT NULL, R_PCETATZONE_TABLE varchar(50) NOT NULL,
        R_PCETATZONE_ATTRIBUT varchar(50) NOT NULL, R_PCETATZONE_TYPE varchar(50) NOT NULL);
IF OBJECT_ID(N'v2.DEMAT_CFEC_AJMJ_TYPE_DEPOT') IS NULL
    CREATE TABLE v2.DEMAT_CFEC_AJMJ_TYPE_DEPOT (CFECAJTD_VALEUR varchar(10) NOT NULL PRIMARY KEY, CFECAJTD_LIBELLE_ECRAN varchar(500) NOT NULL,
        CFECAJTD_UTILISABLE_SAISIE bit NOT NULL DEFAULT 1, CFECAJTD_CODE_EVE_PRO varchar(10) NULL, CFECAJTD_DATE_CREATION datetime NOT NULL,
        CFECAJTD_AUTEUR_CREATION varchar(255) NOT NULL, CFECAJTD_DATE_MODIFICATION datetime NULL, CFECAJTD_AUTEUR_MODIFICATION varchar(255) NULL);
-- PETHT_ID_PETHT est une IDENTITE dans RIG_DEV (lu le 08/12/2026 sur la copie de dev, sys.columns.is_identity = 1) : la sauvegarde d'une PC y ajoute
-- ses etats sans identifiant (ProcedureCollective.Sauve, MajListPcEtatHisto ; SuitePcV2.cs, lot 30). fix-ok: cause mesuree au banc du 08/12/2026 --
-- sans IDENTITY, toute modification d'une PC non exterieure (PROC_MPC.gestes bloc 11) echouait sur « Cannot insert the value NULL into PETHT_ID_PETHT ».
IF OBJECT_ID(N'v2.PC_ETAT_SAISIE') IS NULL
    CREATE TABLE v2.PC_ETAT_SAISIE (PETSA_ID_PETSA int NOT NULL PRIMARY KEY, PETSA_ETAT varchar(20) NOT NULL, PETSA_MODALITE_PA varchar(10) NULL,
        PETSA_MODALITE_AJ varchar(10) NULL, PETSA_NUM_ORDRE smallint NOT NULL, PETSA_OBLI bit NOT NULL DEFAULT 0, PETSA_TYPE_SAISIE varchar(10) NOT NULL,
        PETSA_PC_ETAT_ZONE varchar(10) NULL, PETSA_ORGANE_CODE varchar(20) NULL, PETSA_CODE_EVE_PRO_FUTUR varchar(20) NULL,
        PETSA_CODE_EVE_PRO_DELAI smallint NULL, PETSA_CODE_EVE_PRO_PERIODE varchar(10) NULL);
-- Le code cloture d'un etat sur resolution du plan : la liste de RIG v2 (ULT_COMBO_CODE_CLOTURE.cs:31-45, table CODE_CLOTURE ; la
-- table du banc, Program.cs:143, si aucun jeu ne l'a creee avant).

EXEC sp_executesql N'
-- Les etats de PC : G14A (avec ses etats suivants, sa decision et sa saisie, supprimes avec lui), G14B (etat suivant de G14A : supprime
-- refuse tant que G14A le cite, puis accepte), G14H (dans l''historique d''une PC : suppression refusee), G14N (non saisissable : EnCours),
-- G14V (libelle vide : AFaire, nom = le code).
INSERT INTO jeu.EtatProcedureV2 (R_PCETAT_VALEUR, R_PCETAT_LIBELLE_ECRAN, R_PCETAT_OUVERTURE, R_PCETAT_CLOTURE, R_PCETAT_UTILISABLE_SAISIE, R_PCETAT_MODALITE_REGIME) VALUES
    (''G14A'', ''ETAT BANC ALPHA'', 1, 0, 1, ''G''), (''G14B'', ''ETAT BANC SUIVANT'', 0, 0, 1, NULL), (''G14H'', ''ETAT BANC HISTO'', 0, 1, 1, NULL),
    (''G14N'', ''ETAT BANC FIGE'', 0, 0, 0, NULL), (''G14V'', '''', 0, 0, 1, NULL);
-- G14P : un etat d ouverture coche sur resolution du plan, SANS code cloture (comme RPRLJSF et trois autres dans RIG_DEV, lus le
-- 27/11/2026) -- RIG v2 y montre le code cloture, obligatoire : tout enregistrement est refuse tant qu il est vide. G14CL : le code
-- cloture saisi.
INSERT INTO jeu.EtatProcedureV2 (R_PCETAT_VALEUR, R_PCETAT_LIBELLE_ECRAN, R_PCETAT_OUVERTURE, R_PCETAT_CLOTURE, R_PCETAT_RESOLUTION_PLAN, R_PCETAT_UTILISABLE_SAISIE)
    VALUES (''G14P'', ''ETAT BANC PLAN'', 1, 0, 1, 1);
INSERT INTO jeu.MotifClotureV2 (R_CODECLOTUR_VALEUR, R_CODECLOTUR_SURVEILLANCE_RCS) VALUES (''G14CL'', 1);
INSERT INTO jeu.SuiteEtatV2 (PETSV_ID_PETSV, PETSV_AVANT, PETSV_APRES) VALUES (2400971, ''G14A'', ''G14B'');
INSERT INTO jeu.EffetEtatV2 (PETDJ_ID_PETDJ, PETDJ_ETAT, PETDJ_MODALITE_PA, PETDJ_MODALITE_AJ) VALUES (2400972, ''G14A'', ''A'', ''A'');
INSERT INTO v2.PC_ETAT_SAISIE (PETSA_ID_PETSA, PETSA_ETAT, PETSA_NUM_ORDRE, PETSA_TYPE_SAISIE, PETSA_PC_ETAT_ZONE) VALUES
    (2400973, ''G14A'', 1, ''DATE'', NULL), (2400974, ''G14H'', 1, ''DATE'', ''GZ1'');
-- La procedure 1521001 est celle de PROC_GCLIENT.sql (cle etrangere de pcol.HistoriqueEtat).
INSERT INTO jeu.HistoriqueEtatV2 (PETHT_ID_PETHT, PETHT_ID_PRCLL, PETHT_DATE_CREATION, PETHT_PCETAT) VALUES (2400975, 1521001, @aujourdhui, ''G14H'');
-- Les zones : GZ1 (citee par la saisie de G14H : suppression refusee ; copiee par « Dupliquer », sa creation du 03/02/2001 par
-- « BANC ORIGINE » reprise), GZ2 (libre : supprimee). L''etat, le rang de la liste RIG v2 (« 1 » = En vigueur pour tout,
-- SousOPE_HISTORIQUE.cs:39-47) ; une table et un attribut par zone (UX_R_PCETATZONE_TABLE_R_PCETATZONE_ATTRIBUT, PC_ETAT_ZONE.sql).
INSERT INTO v2.PC_ETAT_ZONE (R_PCETATZONE_VALEUR, R_PCETATZONE_LIBELLE_ECRAN, R_PCETATZONE_SYNONYME, R_PCETATZONE_ISO, R_PCETATZONE_SIMPLIFIE_EDIT,
    R_PCETATZONE_DEVELOPPE_EDIT, R_PCETATZONE_DATE_CREATION, R_PCETATZONE_AUTEUR_CREATION, R_PCETATZONE_ETAT, R_PCETATZONE_UTILISABLE_SAISIE,
    R_PCETATZONE_TABLE, R_PCETATZONE_ATTRIBUT, R_PCETATZONE_TYPE) VALUES
    (''GZ1'', ''ZONE BANC CITEE'', ''GZ1'', ''GZ1'', ''zone citee'', ''zone citee'', ''20010203'', ''BANC ORIGINE'', ''1'', 1, ''PROCEDURE_COLLECTIVE'', ''PRCLL_DATE'', ''DATE''),
    (''GZ2'', ''ZONE BANC LIBRE'', ''GZ2'', ''GZ2'', ''zone libre'', ''zone libre'', @aujourdhui, NULL, ''1'', 1, ''PROCEDURE_COLLECTIVE'', ''PRCLL_DATE_FIN'', ''DATE'');
-- Les types de depot AJMJ (RIG v2 ne fait que les modifier : OPE_AFFICHE_REF_CFEC_AJMJ_TYPE_DEPOT.cs:31-33) : GT1, GT2 (son evenement de
-- procedure modifie : date et auteur de modification).
INSERT INTO v2.DEMAT_CFEC_AJMJ_TYPE_DEPOT (CFECAJTD_VALEUR, CFECAJTD_LIBELLE_ECRAN, CFECAJTD_UTILISABLE_SAISIE, CFECAJTD_DATE_CREATION, CFECAJTD_AUTEUR_CREATION) VALUES
    (''GT1'', ''TYPE BANC CITE'', 1, @aujourdhui, ''BANC''), (''GT2'', ''TYPE BANC LIBRE'', 1, @aujourdhui, ''BANC'');
-- L''evenement d''un type AJMJ : un code avec depot PC (G14EV1), un sans (G14EV0 : refuse, ULT_COMBO_CODE_EVE_PRO.cs:79).
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_DEPOT_PC) VALUES
    (''G14EV1'', ''Évènement du banc avec dépôt PC'', ''1'', 1), (''G14EV0'', ''Évènement du banc sans dépôt PC'', ''2'', 0);
', N'@aujourdhui datetime', @aujourdhui;
