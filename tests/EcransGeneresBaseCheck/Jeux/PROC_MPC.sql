-- Jeu de LecteurProceduresCollectives et EcrivainProceduresCollectives (« Procédure collective », PROC_MPC), lot 3 du plan
-- « RIG v3 100 % fonctionnel » (plan-676a4b19). Identifiants 1 316 xxx. Tables aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS
-- de SQL-DEV\DEV, lu le 26/11/2026), creees si absentes, completees sinon ; lignes par sp_executesql (voir PROC_MJUD.sql).
-- MPC propose TOUTES les PC et toutes les preventions (« ProcedureCollective=* », « Prevention=* ») : celles de Program.cs, de
-- PROC_VNOTIF.sql et de PROC_MDJUD.sql sont aussi dans sa liste (PROC_MPC.attendu les cite). Gestes : PROC_MPC.gestes.
IF OBJECT_ID(N'v2.PREVENTION') IS NULL
    CREATE TABLE v2.PREVENTION (PREVE_ID_PREVE int NOT NULL PRIMARY KEY, PREVE_NUM_PRV varchar(10) NULL, PREVE_NOM_AFFAIRE varchar(250) NULL);
IF COL_LENGTH('v2.PREVENTION', 'PREVE_TYPE_PRV') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_TYPE_PRV varchar(5) NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_CREATION') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_CREATION datetime NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_OUVERTURE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_OUVERTURE datetime NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_CESS_PAIEMENT') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_CESS_PAIEMENT datetime NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_SOLUTION') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_SOLUTION datetime NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_CLOTURE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_CLOTURE datetime NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_ID_ADRBS') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_ID_ADRBS int NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_ID_DSRCS') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_ID_DSRCS int NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_ID_NINSC') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_ID_NINSC int NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_COMPTEUR_MAJ') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_COMPTEUR_MAJ smallint NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_MAJ') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_MAJ datetime NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_CODE_ACTE_PROCE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_CODE_ACTE_PROCE varchar(3) NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_ACTE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_ACTE datetime NULL;
IF OBJECT_ID(N'v2.INSTANCE') IS NULL
    CREATE TABLE v2.INSTANCE (INSTN_ID_INSTN int NOT NULL PRIMARY KEY, INSTN_NUM_ROLE varchar(11) NULL, INSTN_NOM_COURANT varchar(250) NULL);
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_PRCLL') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_PRCLL int NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_ID_PREVE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_ID_PREVE int NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_TYPE_INSTANCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_TYPE_INSTANCE varchar(2) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_CODE_ACTE_PROCE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_CODE_ACTE_PROCE varchar(3) NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_ACTE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_ACTE datetime NULL;
IF COL_LENGTH('v2.INSTANCE', 'INSTN_DATE_SAISINE_GREFFE') IS NULL ALTER TABLE v2.INSTANCE ADD INSTN_DATE_SAISINE_GREFFE datetime NULL;
IF OBJECT_ID(N'v2.TYPE_PRV') IS NULL
    CREATE TABLE v2.TYPE_PRV (R_TYPEPRV_VALEUR varchar(5) NOT NULL PRIMARY KEY, R_TYPEPRV_LIBELLE_ECRAN varchar(35) NULL);
-- Les libelles de RIG_DEV (TYPE_PC, TYPE_PRV) ; le type « 0 » de 1316103 n'y est pas : la liste montre le code. fix-ok: mesure le
-- 26/11/2026 -- le premier jet de ce jeu posait des types inventes (« RJ », « LJ », « MAH ») ; RIG_DEV n'a que des codes
-- (PRCLL_TYPE_PC « 0 » a « 15 », PREVE_TYPE_PRV « 1 » a « 3 »), que la liste montrait bruts : elle lit maintenant leur libelle.
INSERT INTO jeu.TypeProcedureV2 (R_TYPEPC_VALEUR, R_TYPEPC_LIBELLE_ECRAN) VALUES ('1', 'redressement judiciaire'), ('2', 'liquidation judiciaire après RJ');
-- Les codes que les gestes ecrivent sans qu'une ligne de jeu les nomme : leurs listes de RIG_DEV les portent tous (lot 20 du plan-ed72ac5b) ; ici
-- sans libelle et inactifs, pour ne changer aucune liste montree.
INSERT INTO pcol.TypeProcedure (Code, EstActif) SELECT v.Code, 0 FROM (VALUES (N'0'), (N'3'), (N'5'), (N'6'), (N'7'), (N'9'), (N'10'), (N'14'), (N'15')) AS v (Code)
    WHERE NOT EXISTS (SELECT 1 FROM pcol.TypeProcedure AS t WHERE t.Code = v.Code);
INSERT INTO pcol.TypeActeProcedure (Code, EstActif) SELECT N'ASS', 0 WHERE NOT EXISTS (SELECT 1 FROM pcol.TypeActeProcedure WHERE Code = N'ASS');
INSERT INTO pcol.TypeEvenement (Code, EstActif) SELECT N'4NOTOPTPG', 0 WHERE NOT EXISTS (SELECT 1 FROM pcol.TypeEvenement WHERE Code = N'4NOTOPTPG');
-- Les etats que l'historique calcule (SuitePcV2.Consolider), tous dans PC_ETAT de RIG_DEV (lus le 30/12/2026).
INSERT INTO pcol.EtatProcedure (Code, EstActif) SELECT v.Code, 0 FROM (VALUES (N'CEP'), (N'CIA'), (N'CLORP'), (N'CLOTSC'), (N'CRLJ'), (N'CRLJS12'), (N'CRLJS6'), (N'CRLJSF'), (N'CRLJSO'), (N'CRPLJ'), (N'CRPLJS12'), (N'CRPLJS6'), (N'CRPLJSF'), (N'CRPLJSO'), (N'CSLJ'), (N'CSLJS12'), (N'CSLJS6'), (N'CSLJSF'), (N'CSLJSO'), (N'CSRJ'), (N'EXPLRED'), (N'EXPLS'), (N'EXPLTSC'), (N'FINRED'), (N'FINSAUV'), (N'LJ'), (N'LJS12'), (N'LJS12TSC'), (N'LJS6'), (N'LJS6TSC'), (N'LJSF'), (N'LJSO'), (N'LJTSC'), (N'PLCS'), (N'PLCSLJ'), (N'PLCSLJS12'), (N'PLCSLJS6'), (N'PLCSLJSF'), (N'PLCSLJSO'), (N'PLCSPART'), (N'PLCSPARTLJ'), (N'PLRED'), (N'PLS'), (N'PLTSC'), (N'RJ'), (N'RJTSC'), (N'RP'), (N'RPLTSC'), (N'SAUV'), (N'TSC')) AS v (Code)
    WHERE NOT EXISTS (SELECT 1 FROM pcol.EtatProcedure AS t WHERE t.Code = v.Code);
INSERT INTO v2.TYPE_PRV (R_TYPEPRV_VALEUR, R_TYPEPRV_LIBELLE_ECRAN) VALUES ('1', 'prévention'), ('2', 'mandat ad hoc');

-- La facturation de la modification d'une PC hors forfait (PROC_MPC.cs:482-500) : client en compte (CLIEN_TYPE « C ») ->
-- MPC_TYPE_FACTURATION_CLIENT_EN_COMPTE, sinon _DIVERS ; « F » ou « T » = facturee. RIG_DEV a les deux a « F » ; ici le client
-- en compte a « N » (toute autre valeur que F ou T), le jumeau non facture.
INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES
    ('MPC_TYPE_FACTURATION_CLIENT_DIVERS', 'Banc EcransGeneresBase lot 3', 'F'),
    ('MPC_TYPE_FACTURATION_CLIENT_EN_COMPTE', 'Banc EcransGeneresBase lot 3', 'N');
SET IDENTITY_INSERT rec.Client ON;
INSERT INTO rec.Client (Id, Abrege, NumeroCompte, Nom, Type, EstComptePc, EstCompteWeb) VALUES
    -- Le compte de la PC 1316102 (EstComptePc = 1 : la facture de sa modification porte son tiers payeur, TiersPayeurPcAsync, lot 30).
    (1316601, 'MPCDIV', '1316601', 'CLIENT DIVERS MPC', 'D', 1, 0),
    (1316602, 'MPCCPT', '1316602', 'CLIENT EN COMPTE MPC', 'C', 0, 0);
SET IDENTITY_INSERT rec.Client OFF;

-- Les PC (etat et type aux codes de RIG_DEV, recupEtatPC / recupTypePC).
--   1316101 tenue par une demande MPC EN COURS sur 2P (PROC_MPC.cs:141, Demande.cs:1290-1297), au forfait : le verrou refuse ;
--   1316102 deja modifiee (une demande MPC validee), hors forfait, client divers (reglage « F ») : modification FACTUREE ;
--   1316103 hors forfait, client en compte (reglage « N ») : non facturee, ecrite. Etat « 9 » et type « 0 » perimes (ouverte
--           le 10/02/2026, sans solution : recupEtatPC -> 1, recupTypePC -> 1), etat info « 3 » (-> 2), registre des metiers
--           et juridiction exterieure poses sans leur case (vides a la sauvegarde), acte vide copie de l'instance 1316303 (08) ;
--   1316104 au forfait, sans adresse : refus ; 1316105 au forfait (tours de PROC_TAXESETTOURS.sql) ;
--   1316106 au forfait, complete : ecrite (la PC au forfait n'est jamais facturee).
-- L'instance 1316301 est rattachee a 1316101 (le critere « Instance liée ») ; sans code affaire, elle reste hors de MJUD.
-- L'adresse 1 des PC (lot 20 du plan-ed72ac5b) : pcol.ProcedureCollective.IdAdresse a une cle etrangere, elle doit exister.
IF NOT EXISTS (SELECT 1 FROM rcs.Adresse WHERE Id = 1)
BEGIN
    SET IDENTITY_INSERT rcs.Adresse ON;
    INSERT INTO rcs.Adresse (Id) VALUES (1);
    SET IDENTITY_INSERT rcs.Adresse OFF;
END;
EXEC sp_executesql N'
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_TYPE_PC, PRCLL_ETAT_PC, PRCLL_ETAT_INFO,
    PRCLL_DATE_CREATION, PRCLL_DATE_OUVERTURE, PRCLL_DATE_CESS_PAIEMENT, PRCLL_DATE_SOLUTION, PRCLL_DATE_CLOTURE, PRCLL_FORFAIT_FACTURE,
    PRCLL_ID_CLIEN, PRCLL_ID_ADRBS, PRCLL_ID_RPRTR, PRCLL_COMPTEUR_MAJ, PRCLL_INSCRIT_REGISTRE_METIER, PRCLL_DEPARTEMENT_RM, PRCLL_NUM_RM,
    PRCLL_RM_DEPENDANT, PRCLL_EXTERIEUR, PRCLL_JURIDICTION_EXTERIEURE) VALUES
    (1316101, ''2027P16101'', ''MPC ALPHA'', ''1'', ''1'', ''1'', ''20260105'', ''20260110'', ''20251201'', NULL, NULL, 1, NULL, 1, 1, 1, 0, NULL, NULL, NULL, 0, NULL),
    (1316102, ''2027P16102'', ''MPC BETA'', ''2'', ''2'', ''1'', NULL, NULL, NULL, NULL, NULL, 0, 1316601, 1, 1, 1, 0, NULL, NULL, NULL, 0, NULL),
    (1316103, ''2027P16103'', ''MPC GAMMA'', ''0'', ''9'', ''3'', ''20260201'', ''20260210'', NULL, NULL, NULL, 0, 1316602, 1, 1, 4, 0, ''59'', ''RM1'', ''RMD'', 0, ''JUREX''),
    (1316104, ''2027P16104'', ''MPC DELTA'', ''1'', ''1'', ''1'', NULL, ''20260301'', NULL, NULL, NULL, 1, NULL, NULL, 1, 1, 0, NULL, NULL, NULL, 0, NULL),
    (1316105, ''2027P16105'', ''MPC EPSILON'', ''1'', ''1'', ''1'', NULL, ''20260302'', NULL, NULL, NULL, 1, NULL, 1, NULL, 1, 0, NULL, NULL, NULL, 0, NULL),
    (1316106, ''2027P16106'', ''MPC ZETA'', ''1'', ''1'', ''2'', NULL, ''20260303'', NULL, NULL, NULL, 1, NULL, 1, 1, NULL, 1, ''62'', ''RM6'', NULL, 1, ''JUREX'');
INSERT INTO v2.PREVENTION (PREVE_ID_PREVE, PREVE_NUM_PRV, PREVE_NOM_AFFAIRE, PREVE_TYPE_PRV, PREVE_DATE_OUVERTURE, PREVE_DATE_CLOTURE,
    PREVE_ID_ADRBS, PREVE_ID_DSRCS, PREVE_ID_NINSC, PREVE_COMPTEUR_MAJ) VALUES
    (1316201, ''2027V16201'', ''MPC PRV GAMMA'', ''1'', ''20260115'', ''20260630'', 1, 1, NULL, 2),
    (1316202, ''2027V16202'', ''MPC PRV DELTA'', ''1'', NULL, NULL, 1, 1, NULL, 1),
    (1316203, ''2027V16203'', ''MPC PRV ETA'', ''2'', NULL, NULL, 1, NULL, NULL, 1);
INSERT INTO v2.INSTANCE (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_ID_PRCLL, INSTN_ID_PREVE, INSTN_TYPE_INSTANCE,
    INSTN_CODE_ACTE_PROCE, INSTN_DATE_ACTE, INSTN_DATE_SAISINE_GREFFE) VALUES
    (1316301, ''2027J16301'', ''MPC ALPHA'', 1316101, NULL, NULL, NULL, NULL, NULL),
    (1316302, ''2027J16302'', ''MPC PRV GAMMA'', NULL, 1316201, ''PR'', ''REQ'', ''20260112'', ''20260113''),
    (1316303, ''2027J16303'', ''MPC GAMMA'', 1316103, NULL, ''08'', ''ASS'', ''20260205'', ''20260206'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, NomAgent) VALUES
    (1316401, ''27016000001'', ''Q'', ''MPC'', 1, ''M. AUTRE BANC''),
    (1316402, ''27016000002'', ''V'', ''MPC'', 0, ''M. AUTRE BANC''),
    (1316403, ''27016000003'', ''W'', ''MODPR'', 0, ''M. AUTRE BANC''),
    (1316404, ''27016000004'', ''W'', ''MODPR'', 0, ''M. AUTRE BANC'');
INSERT INTO jeu.DemandeObjet (IdObjet, IdDemande, Nature, Valeur) VALUES
    (1316501, 1316401, ''Procedure'', ''1316101''), (1316502, 1316402, ''Procedure'', ''1316102''),
    (1316503, 1316403, ''Prevention'', ''1316202''), (1316504, 1316404, ''Instance'', ''1316201'');';

-- Lot 8 du plan-0b5d53ce (03/12/2026) : les ETABLISSEMENTS de la PC 1316106, que la sauvegarde recompte (ProcedureCollective.Sauve,
-- :2971 ; ListeEtablissementsPC :945-951 : ceux qui ont un type d'adresse) -- deux avec un type (siege, secondaire), un sans, un au type '' (vide pour la V2, DBString) ; le
-- nombre garde (7) est faux expres : bloc 10 de PROC_MPC.gestes le recompte a 2. La table et la colonne sont celles de PROC_NPC.sql
-- (joue apres : ses ALTER ajoutent les autres colonnes) ; les lignes se posent par EXEC, apres les ALTER du meme lot.
EXEC (N'INSERT INTO jeu.EtablissementProcedureV2 (ETBPC_ID_ETBPC, ETBPC_ID_PRCLL, ETBPC_TYPE_ADRESSE) VALUES
    (1316601, 1316106, ''SPM''), (1316602, 1316106, ''SEC''), (1316603, 1316106, NULL), (1316604, 1316106, '''');
UPDATE jeu.ProcedureCollectiveV2 SET PRCLL_NOMBRE_ETABLISSEMENT = 7 WHERE PRCLL_ID_PRCLL = 1316106;');

-- Lot 30 du plan-0b5d53ce (05/12/2026) : la MODIFICATION FACTUREE d'une PC (PROC_MPC.cs:474-503). Ses articles sont ceux de PROC_IMMAT.sql
-- (26-42 et 26-52, groupe de TVA 2300191, correspondances 21 -> 24 -> 26) : aucun article n'est ajoute ici.
-- fix-ok: cause mesuree au banc du 05/12/2026 -- PROC_ARTICLE.attendu et PROC_ARTGROUPE.attendu comptent chaque ligne ARTICLE du greffe : 78 attendues,
-- 80 lues (ECHEC de la sortie du banc) avec les deux articles qu'ajoutait ce jeu. Le compte de la PC (1316601, EstComptePc = 1) porte la facture :
-- EcritureFactures.TiersPayeurPcAsync ne pose le payeur d'une PC que pour un compte PC (EcritureFactures.cs:124-135), et sa facture refuse sans adresse.
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES
    (1316611, '3', NULL, 'rue de la Procédure', '38000', 'GRENOBLE', 'FRA');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rec.ClientAdresse ON;
INSERT INTO rec.ClientAdresse (Id, IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, TypeAdresse, Pays, IdAdresse) VALUES
    (1316621, 1316601, '3 rue de la Procédure', NULL, '38000', 'GRENOBLE', 1, 'P', 'FRA', 1316611);
SET IDENTITY_INSERT rec.ClientAdresse OFF;
-- Le client EN COMPTE MPCCPT (1316602) peut etre choisi comme client facture d'une modification (Apres/PROC_MPC.gestes, bloc 30) : son
-- adresse, sans laquelle sa facture refuse. GRPAR_EDIT_FACT_COMPTE_PC n'est PAS pose ici : absent, il vaut faux (OPE_FACTU_GESTCOM.cs:1537-1546),
-- et PROC_PARAMEXPRESSO.attendu attend « non renseigne ».
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, TypeVoie, NomVoie, CodePostal, Localite, Pays) VALUES
    (1316612, '5', NULL, 'rue du Compte en compte', '38000', 'GRENOBLE', 'FRA');
SET IDENTITY_INSERT rcs.Adresse OFF;
SET IDENTITY_INSERT rec.ClientAdresse ON;
INSERT INTO rec.ClientAdresse (Id, IdClient, LigneAdresse, SuiteAdresse, CodePostal, Localite, ParDefaut, TypeAdresse, Pays, IdAdresse) VALUES
    (1316622, 1316602, '5 rue du Compte en compte', NULL, '38000', 'GRENOBLE', 1, 'P', 'FRA', 1316612);
SET IDENTITY_INSERT rec.ClientAdresse OFF;

-- Lot 30 (chiffres economiques de la PC ou de la prevention, ETP_CHIFFRES_PC) : v2.CHIFFRES_PC porte, dans RIG_DEV, toutes les colonnes que la fiche
-- lit et ecrit (BASE CHIFFRES_PC.cs ; OPE_CHIFFRES_PC.cs:83-108). PROC_NPC.sql n'en cree que les colonnes de la creation, et ce jeu passe AVANT lui (ordre des
-- noms) : il cree la table si elle manque, puis ajoute chaque colonne qui manque, nullable. Les autres jeux n'en ont pas besoin.
IF OBJECT_ID(N'v2.CHIFFRES_PC') IS NULL CREATE TABLE v2.CHIFFRES_PC (CHFPC_ID_CHFFP int IDENTITY(1, 1) NOT NULL PRIMARY KEY, CHFPC_ID_CHFPC int NULL, CHFPC_ID_PRCLL int NULL);
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_ID_PRCLL') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_ID_PRCLL int NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_ID_PREVE') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_ID_PREVE int NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_SALARIES_OUVERTURE') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_SALARIES_OUVERTURE int NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_SALARIES_PLAN') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_SALARIES_PLAN int NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_CHIFFRE_AFFAIRE') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_CHIFFRE_AFFAIRE money NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_MONNAIE') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_MONNAIE varchar(3) NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_AGE_ENTREPRISE') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_AGE_ENTREPRISE smallint NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_NB_CREANCES') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_NB_CREANCES int NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_ACTIF_DECLARE') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_ACTIF_DECLARE money NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_ACTIF_VERIFIE') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_ACTIF_VERIFIE money NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_DECLARE_TOTAL') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_DECLARE_TOTAL money NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_VERIFIE_TOTAL') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_VERIFIE_TOTAL money NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_DECLARE_SUPERPRIVI') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_DECLARE_SUPERPRIVI money NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_VERIFIE_SUPERPRIVI') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_VERIFIE_SUPERPRIVI money NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_DECLARE_PRIVI') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_DECLARE_PRIVI money NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_VERIFIE_PRIVI') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_VERIFIE_PRIVI money NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_DECLARE_CHIRO') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_DECLARE_CHIRO money NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_VERIFIE_CHIRO') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_VERIFIE_CHIRO money NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_POURSUITE_ACTIVITE') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_POURSUITE_ACTIVITE bit NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_COMITE_ENTREPRISE') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_COMITE_ENTREPRISE bit NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_COMITE_CREANCIER') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_COMITE_CREANCIER bit NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_DELEGUES_PERSONNEL') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_DELEGUES_PERSONNEL bit NULL;
IF COL_LENGTH('v2.CHIFFRES_PC', 'CHFPC_DEMANDE_LJ') IS NULL ALTER TABLE v2.CHIFFRES_PC ADD CHFPC_DEMANDE_LJ bit NULL;
-- Les elements d'actif de la PC (lot 30 du plan-0b5d53ce, 07/12/2026) : v2.ELEMENT_ACTIF, colonnes de RIG_DEV (RigBaseGreffe ELEMENT_ACTIF.cs).
IF OBJECT_ID(N'v2.ELEMENT_ACTIF') IS NULL CREATE TABLE v2.ELEMENT_ACTIF (ELMAC_ID_ELMAC int IDENTITY(1, 1) NOT NULL PRIMARY KEY, ELMAC_ID_PRCLL int NOT NULL, ELMAC_NUM_ORDRE smallint NOT NULL, ELMAC_AREPRENDRE bit NOT NULL DEFAULT 0, ELMAC_CEDE bit NOT NULL DEFAULT 0);
IF COL_LENGTH('v2.ELEMENT_ACTIF', 'ELMAC_DATE_LIMITE') IS NULL ALTER TABLE v2.ELEMENT_ACTIF ADD ELMAC_DATE_LIMITE datetime NULL;
IF COL_LENGTH('v2.ELEMENT_ACTIF', 'ELMAC_MONNAIE') IS NULL ALTER TABLE v2.ELEMENT_ACTIF ADD ELMAC_MONNAIE varchar(3) NULL;
-- Les organes de la PC (lot 30 du plan-0b5d53ce, 07/12/2026) : deux mandataires actifs et un inactif du repertoire (MANDATAIRE_PC), un juge
-- commissaire actif (JUGE), et un liquidateur en mission sur la PC 1316106 (GERER_PC) et un juge-commissaire (ETRE_JUGE_COMM). Les colonnes sont
-- celles des autres jeux (PROC_NPC.sql, PROC_PREAUD.sql) : nulles ou a defaut, sauf la cle. Les INSERT passent par EXEC : leurs colonnes sont
-- ajoutees par les ALTER ci-dessus, et un lot ne compile pas un INSERT avant le ALTER qui cree sa colonne (comme PROC_MPC.sql plus haut).
EXEC (N'INSERT INTO jeu.MandataireNommeV2 (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM, MNDPC_ABREGE, MNDPC_ACTIF) VALUES
    (1316901, ''PM'', ''LIQUIDATEUR DU BANC'', ''MPCLIQ'', 1), (1316902, ''PM'', ''LIQUIDATEUR QUALIFIE DU BANC'', ''MPCLQJ'', 1),
    (1316903, ''PM'', ''MANDATAIRE INACTIF DU BANC'', ''MPCINACT'', 0);');
EXEC (N'INSERT INTO jeu.JugeV2 (JUG_ID_JUG, JUG_CIVILITE, JUG_NOM, JUG_ABREGE, JUG_ACTIF, JUG_JUGE_COMMISSAIRE) VALUES (1316911, ''M.'', ''JUGE DU BANC'', ''MPCJCT'', 1, 1);');
EXEC (N'INSERT INTO jeu.MandataireDesigneV2 (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_FIN_MISSION) VALUES (1316951, 1316901, 1316106, 1, ''LIQ'', 0);');
EXEC (N'INSERT INTO jeu.JugeDesigneV2 (ETJCM_ID_ETJCM, ETJCM_ID_JUG, ETJCM_ID_PRCLL, ETJCM_FONCTION_PC, ETJCM_NUM_ORDRE, ETJCM_FIN_MISSION) VALUES (1316961, 1316911, 1316106, ''JCT'', 1, 0);');
-- Le juge du banc est aussi juge suppleant (JUG_JUGE_COMMISS_SUPPLEANT, la qualite que lit la recherche d'un juge JCS : DepotsPcV2.JugeActifAsync).
EXEC (N'UPDATE jeu.JugeV2 SET JUG_JUGE_COMMISS_SUPPLEANT = 1 WHERE JUG_ID_JUG = 1316911;');
-- Lot 30 (07/12/2026) : les informations de diffusion d'une PC (DiffusionPcV2.cs ; RIG v2 : OPE_PROCEDURE_COLLECTIVE.cs:179-205 ; longueurs :
-- RigBaseGreffe/GREFFE/PROCEDURE_COLLECTIVE.cs:395-403 et :631).
-- Lot 30 (07/12/2026) : la PC 1316107 des blocs 43 a 61 de PROC_MPC.gestes, au forfait et complete comme 1316106, avec ses propres organes : trois juges
-- JCS (N° 1 a 3 du tableau de la fiche), un administrateur ADJ (N° 4) et trois COP (N° 5 a 7). Les INSERT passent par EXEC : leurs colonnes (ci-dessus
-- ou ajoutees par ALTER plus haut) ne sont connues qu'a l'execution du lot.
EXEC sp_executesql N'
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_TYPE_PC, PRCLL_ETAT_PC, PRCLL_ETAT_INFO,
    PRCLL_DATE_CREATION, PRCLL_DATE_OUVERTURE, PRCLL_DATE_CESS_PAIEMENT, PRCLL_DATE_SOLUTION, PRCLL_DATE_CLOTURE, PRCLL_FORFAIT_FACTURE,
    PRCLL_ID_CLIEN, PRCLL_ID_ADRBS, PRCLL_ID_RPRTR, PRCLL_COMPTEUR_MAJ, PRCLL_INSCRIT_REGISTRE_METIER, PRCLL_DEPARTEMENT_RM, PRCLL_NUM_RM,
    PRCLL_RM_DEPENDANT, PRCLL_EXTERIEUR, PRCLL_JURIDICTION_EXTERIEURE) VALUES
    (1316107, ''2027P16107'', ''MPC ETA'', ''1'', ''1'', ''2'', NULL, ''20260304'', NULL, NULL, NULL, 1, NULL, 1, 1, NULL, 1, ''62'', ''RM6'', NULL, 1, ''JUREX'');
';
EXEC (N'INSERT INTO jeu.MandataireNommeV2 (MNDPC_ID_MNDPC, MNDPC_CIVILITE, MNDPC_NOM, MNDPC_ABREGE, MNDPC_ACTIF) VALUES
    (1316904, ''PM'', ''MANDATAIRE COP UN DU BANC'', ''MPCCOP1'', 1), (1316905, ''PM'', ''MANDATAIRE COP DEUX DU BANC'', ''MPCCOP2'', 1),
    (1316906, ''PM'', ''MANDATAIRE COP TROIS DU BANC'', ''MPCCOP3'', 1), (1316907, ''PM'', ''ADMINISTRATEUR DU BANC'', ''MPCADJ'', 1);');
EXEC (N'INSERT INTO jeu.JugeV2 (JUG_ID_JUG, JUG_CIVILITE, JUG_NOM, JUG_ABREGE, JUG_ACTIF, JUG_JUGE_COMMISS_SUPPLEANT) VALUES
    (1316912, ''M.'', ''JUGE SUPPLEANT DU BANC'', ''MPCJCS2'', 1, 1), (1316913, ''M.'', ''JUGE SUPPLEANT TROIS DU BANC'', ''MPCJCS3'', 1, 1);');
EXEC (N'INSERT INTO jeu.JugeDesigneV2 (ETJCM_ID_ETJCM, ETJCM_ID_JUG, ETJCM_ID_PRCLL, ETJCM_FONCTION_PC, ETJCM_NUM_ORDRE, ETJCM_FIN_MISSION) VALUES
    (1316964, 1316911, 1316107, ''JCS'', 1, 0), (1316965, 1316911, 1316107, ''JCS'', 2, 0), (1316966, 1316913, 1316107, ''JCS'', 3, 0);');
EXEC (N'INSERT INTO jeu.MandataireDesigneV2 (GRRPC_ID_GRRPC, GRRPC_ID_MNDPC, GRRPC_ID_PRCLL, GRRPC_NUM_ORDRE, GRRPC_FONCTION_PC, GRRPC_CODE_MISSION, GRRPC_FIN_MISSION) VALUES
    (1316953, 1316904, 1316107, 1, ''COP'', NULL, 0), (1316954, 1316905, 1316107, 2, ''COP'', NULL, 0), (1316955, 1316906, 1316107, 3, ''COP'', NULL, 0),
    (1316956, 1316907, 1316107, 1, ''ADJ'', ''ASS'', 0);');
-- Lot 30 (07/12/2026) : l'intervenant de la PC (IntervenantsPcV2.cs) sur la PC 1316107. Le répertoire (INTERVENANT_PC_REPER : MPCEXP, expert ; MPCCTRL, contrôleur),
-- les colonnes que la V3 lit ou écrit, créées ici si un autre banc ne les a pas créées. Les insertions
-- passent par EXEC : leurs colonnes sont ajoutées par ALTER plus haut dans le même fichier (le lot est compilé d'un bloc).
IF OBJECT_ID(N'v2.INTERVENANT_PC_REPER') IS NULL
    CREATE TABLE v2.INTERVENANT_PC_REPER (INTRPR_ID_INTRPR int NOT NULL PRIMARY KEY, INTRPR_CIVILITE varchar(7) NOT NULL, INTRPR_NOM varchar(100) NOT NULL,
        INTRPR_QUALIF_PROFESSION varchar(10) NOT NULL);
IF COL_LENGTH('v2.INTERVENANT_PC_REPER', 'INTRPR_ABREGE') IS NULL ALTER TABLE v2.INTERVENANT_PC_REPER ADD INTRPR_ABREGE varchar(16) NULL;
IF COL_LENGTH('v2.INTERVENANT_PC_REPER', 'INTRPR_COMPLEMENT_NOM') IS NULL ALTER TABLE v2.INTERVENANT_PC_REPER ADD INTRPR_COMPLEMENT_NOM varchar(35) NULL;
IF COL_LENGTH('v2.INTERVENANT_PC_REPER', 'INTRPR_ID_ADRBS') IS NULL ALTER TABLE v2.INTERVENANT_PC_REPER ADD INTRPR_ID_ADRBS int NULL;
IF COL_LENGTH('v2.INTERVENANT_PC_REPER', 'INTRPR_ADRESSE_MAIL') IS NULL ALTER TABLE v2.INTERVENANT_PC_REPER ADD INTRPR_ADRESSE_MAIL varchar(70) NULL;
IF COL_LENGTH('v2.INTERVENANT_PC_REPER', 'INTRPR_TELEPHONE') IS NULL ALTER TABLE v2.INTERVENANT_PC_REPER ADD INTRPR_TELEPHONE varchar(20) NULL;
IF COL_LENGTH('v2.INTERVENANT_PC_REPER', 'INTRPR_FAX') IS NULL ALTER TABLE v2.INTERVENANT_PC_REPER ADD INTRPR_FAX varchar(20) NULL;
IF COL_LENGTH('v2.INTERVENANT_PC_REPER', 'INTRPR_NOM_COFFRE') IS NULL ALTER TABLE v2.INTERVENANT_PC_REPER ADD INTRPR_NOM_COFFRE varchar(100) NULL;
IF OBJECT_ID(N'v2.INTERVENANT_PC') IS NULL
    CREATE TABLE v2.INTERVENANT_PC (INTRP_ID_INTRP int NOT NULL PRIMARY KEY, INTRP_ID_PRCLL int NOT NULL, INTRP_NOM varchar(35) NOT NULL, INTRP_ID_INTRPR int NULL);
IF COL_LENGTH('v2.INTERVENANT_PC', 'INTRP_CIVILITE') IS NULL ALTER TABLE v2.INTERVENANT_PC ADD INTRP_CIVILITE varchar(7) NULL;
IF COL_LENGTH('v2.INTERVENANT_PC', 'INTRP_FONCTION_PC') IS NULL ALTER TABLE v2.INTERVENANT_PC ADD INTRP_FONCTION_PC varchar(5) NULL;
IF COL_LENGTH('v2.INTERVENANT_PC', 'INTRP_COMPLEMENT_NOM') IS NULL ALTER TABLE v2.INTERVENANT_PC ADD INTRP_COMPLEMENT_NOM varchar(35) NULL;
IF COL_LENGTH('v2.INTERVENANT_PC', 'INTRP_ID_ADRBS') IS NULL ALTER TABLE v2.INTERVENANT_PC ADD INTRP_ID_ADRBS int NULL;
IF COL_LENGTH('v2.INTERVENANT_PC', 'INTRP_NUM_ORDRE') IS NULL ALTER TABLE v2.INTERVENANT_PC ADD INTRP_NUM_ORDRE smallint NULL;
IF COL_LENGTH('v2.INTERVENANT_PC', 'INTRP_ADRESSE_MAIL') IS NULL ALTER TABLE v2.INTERVENANT_PC ADD INTRP_ADRESSE_MAIL varchar(70) NULL;
IF COL_LENGTH('v2.INTERVENANT_PC', 'INTRP_TELEPHONE') IS NULL ALTER TABLE v2.INTERVENANT_PC ADD INTRP_TELEPHONE varchar(20) NULL;
IF COL_LENGTH('v2.INTERVENANT_PC', 'INTRP_FAX') IS NULL ALTER TABLE v2.INTERVENANT_PC ADD INTRP_FAX varchar(20) NULL;
IF COL_LENGTH('v2.INTERVENANT_PC', 'INTRP_DATE_DEBUT') IS NULL ALTER TABLE v2.INTERVENANT_PC ADD INTRP_DATE_DEBUT datetime NULL;
IF COL_LENGTH('v2.INTERVENANT_PC', 'INTRP_DATE_FIN') IS NULL ALTER TABLE v2.INTERVENANT_PC ADD INTRP_DATE_FIN datetime NULL;
EXEC (N'INSERT INTO v2.INTERVENANT_PC_REPER (INTRPR_ID_INTRPR, INTRPR_CIVILITE, INTRPR_NOM, INTRPR_QUALIF_PROFESSION, INTRPR_ABREGE) VALUES
    (1316981, ''MR'', ''EXPERT DU BANC'', ''EXP'', ''MPCEXP''), (1316982, ''ME'', ''CONTROLEUR DU BANC'', ''CTRL'', ''MPCCTRL'');');


-- Famille « autres champs de la PC » (lot 30, 07/12/2026) : l'ouverture et le forfait (OPE_PROCEDURE_COLLECTIVE.cs:141-165, :693-733 ; recupForfaitPC,
-- ProcedureCollective.cs:3310-3352). 1316171 : hors forfait, sans solution, ouverte le 01/03/2026 ; 1316172 : LJ du 01/06/2026 pour une ouverture du
-- 10/01/2026 (plus de quatre mois), au forfait (decochee au recalcul) ; 1316173 : LIJI du 01/02/2026, hors forfait (recochee d'office). Solutions posees ici.
EXEC sp_executesql N'
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_TYPE_PC, PRCLL_ETAT_PC, PRCLL_ETAT_INFO,
    PRCLL_DATE_OUVERTURE, PRCLL_DATE_CESS_PAIEMENT, PRCLL_DATE_SOLUTION, PRCLL_DATE_SOLUTION_2, PRCLL_CODE_SOLUTION, PRCLL_CODE_CLOTURE,
    PRCLL_FORFAIT_FACTURE, PRCLL_ID_CLIEN, PRCLL_ID_ADRBS, PRCLL_ID_RPRTR, PRCLL_COMPTEUR_MAJ, PRCLL_EXTERIEUR) VALUES
    (1316171, ''2027P16171'', ''MPC OUVERTURE'', ''1'', ''2'', ''1'', ''20260301'', NULL, NULL, NULL, NULL, NULL, 0, NULL, 1, 1, NULL, 0),
    (1316172, ''2027P16172'', ''MPC LJ TARDIVE'', ''2'', ''2'', ''1'', ''20260110'', NULL, ''20260601'', NULL, ''LJ'', NULL, 1, 1316602, 1, 1, NULL, 0),
    (1316173, ''2027P16173'', ''MPC LIJI'', ''2'', ''2'', ''1'', ''20260110'', NULL, ''20260201'', NULL, ''LIJI'', NULL, 0, NULL, 1, 1, NULL, 0);
';

-- La devise (lot 30, 07/12/2026) : le referentiel MONNAIE (ULT_COMBO_MONNAIE : SAISIE = EstActif) et la devise du greffe
-- (ref.Greffe.Monnaie, ChiffresPc.Sauve). Le greffe 9201 porte CHF : une ligne de chiffres creee sans devise la prend (la V3
-- ecrivait EUR en dur, le bloc 36 le voit). XPF n'est pas posee : DepotsPcV2 lit XPF pour les tranches de PC, les autres jeux en changeraient.

IF NOT EXISTS (SELECT 1 FROM ref.Monnaie WHERE Code = 'EUR')
    INSERT INTO ref.Monnaie (Code, Libelle, Symbole, EstActif)
    VALUES ('EUR', 'Euro', 'EUR', 1), ('CHF', 'Franc suisse', 'CHF', 1), ('ZZZ', 'Hors saisie (banc)', 'ZZZ', 0);


EXEC (N'UPDATE ref.Greffe SET Monnaie = ''CHF'' WHERE Code = ''9201''');
-- Lot 30 (tiers payeur de la FACTURE MPC, blocs 50-53 de Apres/PROC_MPC.gestes) : la PC 1316102 a pour payeur L14A (2400201, principal, GESTTIERS).
-- Les payeurs du choix sont ceux de GESTTIERS (PROC_GESTTIERSPAYEURS.sql) : TPG 2400206 (principal), L14E 2400205 (non principal).
IF OBJECT_ID(N'v2.PAYEUR') IS NULL CREATE TABLE v2.PAYEUR (PYEUR_ID_PYEUR int NOT NULL PRIMARY KEY, PYEUR_LIBELLE varchar(100) NULL, PYEUR_IS_PRINCIPAL bit NOT NULL);
IF COL_LENGTH('v2.PAYEUR', 'PYEUR_ABREGE') IS NULL ALTER TABLE v2.PAYEUR ADD PYEUR_ABREGE varchar(10) NOT NULL CONSTRAINT DF_L30_PYEUR_ABREGE DEFAULT ('');
EXEC (N'UPDATE jeu.ProcedureCollectiveV2 SET PRCLL_ID_PYEUR = 2400201 WHERE PRCLL_ID_PRCLL = 1316102 AND PRCLL_ID_PYEUR IS NULL;');
-- Lot 30 (établissements de la PC, EtablissementsPcV2.cs) : les colonnes que la fiche lit et modifie, aux types de RIG_DEV (dbo.ETABLISSEMENT_PC).
-- Les quatre établissements de la PC 1316106 (posés plus haut) : rangs 1 à 4 ; le premier a une date de début, des salariés, un NIC et une enseigne.
EXEC (N'UPDATE jeu.EtablissementProcedureV2 SET ETBPC_NUM_ORDRE = 1, ETBPC_DATE_DEBUT = ''20240101'', ETBPC_NB_SALARIES = 12, ETBPC_NIC = ''00011'', ETBPC_ENSEIGNE = ''ENSEIGNE BANC'' WHERE ETBPC_ID_ETBPC = 1316601;
UPDATE jeu.EtablissementProcedureV2 SET ETBPC_NUM_ORDRE = 2 WHERE ETBPC_ID_ETBPC = 1316602;
UPDATE jeu.EtablissementProcedureV2 SET ETBPC_NUM_ORDRE = 3 WHERE ETBPC_ID_ETBPC = 1316603;
UPDATE jeu.EtablissementProcedureV2 SET ETBPC_NUM_ORDRE = 4 WHERE ETBPC_ID_ETBPC = 1316604;');
-- Lot 30 (établissements de la PC, EtablissementsPcV2.cs) : les colonnes que la fiche lit et modifie, aux types de RIG_DEV (dbo.ETABLISSEMENT_PC).
-- Les quatre établissements de la PC 1316106 (posés plus haut) : rangs 1 à 4 ; le premier a une date de début, des salariés, un NIC et une enseigne.
EXEC (N'UPDATE jeu.EtablissementProcedureV2 SET ETBPC_NUM_ORDRE = 1, ETBPC_DATE_DEBUT = ''20240101'', ETBPC_NB_SALARIES = 12, ETBPC_NIC = ''00011'', ETBPC_ENSEIGNE = ''ENSEIGNE BANC'' WHERE ETBPC_ID_ETBPC = 1316601;
UPDATE jeu.EtablissementProcedureV2 SET ETBPC_NUM_ORDRE = 2 WHERE ETBPC_ID_ETBPC = 1316602;
UPDATE jeu.EtablissementProcedureV2 SET ETBPC_NUM_ORDRE = 3 WHERE ETBPC_ID_ETBPC = 1316603;
UPDATE jeu.EtablissementProcedureV2 SET ETBPC_NUM_ORDRE = 4 WHERE ETBPC_ID_ETBPC = 1316604;');
-- Lot 30 (08/12/2026) : les AUTRES CHAMPS DE L'ÉTAPE PC (ChampsPcV2.cs ; blocs 62 a 91 de Apres/PROC_MPC.gestes). Les colonnes de la PC et les tables de
-- référence aux types de RIG_DEV (lus le 08/12/2026 sur la copie de dev : REGIME_PC.R_REGIMEPC_VALEUR varchar(1), MODALITE_INSOLVABILITE.R_MODALITE_VALEUR
-- tinyint, les autres varchar(5) ou (10) ; R_*_UTILISABLE_SAISIE bit), créées si absentes. Lignes : le régime 1 (utilisable) et 3 (plus utilisable),
-- la catégorie juridique MPCSA, la juridiction extérieure MPCJX, la modalité 2, le type de patrimoine 2, les catégories TAE MPCT1 (sans observation)
-- et MPCT2 (avec), le registre des métiers MPCRM. La PC 1316107 est déjà TAE (catégorie MPCT1) et entreprise individuelle (non-inscrit 1316991,
-- personne physique : EstMorale = 0, ProcedureCollective.IsEI) ; la PC 1316106 ne l'est pas. Le registre MPCRM est INACTIF : la liste « RM dépendant »
-- de RIG v2 ne filtre que le type (DTINS_TYPE = 'RM', OPE_PROCEDURE_COLLECTIVE.cs:126), mais un RM ACTIF entre dans les destinataires de toute PC
-- (« RMPC », « INST_RM », EditionsEvenementV2.cs:1052). fix-ok: mesure au banc du 08/12/2026, PROC_DEP.gestes bloc 28 en ECHEC avec MPCRM actif.
-- Le régime en varchar(5) et non varchar(1) comme RIG_DEV, et les colonnes R_REGIMEPC_DEVELOPPE_EDIT et TexteDeLoi (de RIG v2) : le bloc 3k
-- du banc (lot 37, Program.cs, « les balises de la PC ») crée ces tables seulement si elles sont absentes et y écrit le régime « R15 », son développé
-- et le texte de loi. fix-ok: cause mesurée le 09/12/2026 à la réunion avec main 7b4a5f34 -- « Invalid column name 'R_REGIMEPC_DEVELOPPE_EDIT' », le
-- banc s'arrêtait. Aucun contrôle de la modification ne lit la longueur du régime (ChampsPcV2 : la liste REGIME_PC seule).
IF OBJECT_ID(N'v2.DESTINATAIRE_INSTITUTIONNEL') IS NULL
    CREATE TABLE v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE varchar(10) NOT NULL PRIMARY KEY, DTINS_LIBELLE varchar(100) NOT NULL, DTINS_TYPE varchar(10) NULL);
IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_TYPE') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_TYPE varchar(10) NULL;
IF COL_LENGTH('v2.DESTINATAIRE_INSTITUTIONNEL', 'DTINS_ACTIF') IS NULL ALTER TABLE v2.DESTINATAIRE_INSTITUTIONNEL ADD DTINS_ACTIF bit NULL;
EXEC (N'INSERT INTO jeu.RegimeProcedureV2 (R_REGIMEPC_VALEUR, R_REGIMEPC_UTILISABLE_SAISIE) VALUES (''1'', 1), (''3'', 0);
INSERT INTO ref.CategorieJuridique (Code, EstActif) VALUES (''MPCSA'', 1);
INSERT INTO ref.Juridiction (Code, Libelle, EstActif) VALUES (''MPCJX'', ''JURIDICTION DU BANC'', 1);
INSERT INTO rcs.TypePatrimoine (Code, EstActif) VALUES (''2'', 1);
INSERT INTO jeu.CategorieTaeV2 (R_CATTAE_VALEUR, R_CATTAE_UTILISABLE_SAISIE, R_CATTAE_AVEC_OBSERVATION) VALUES (''MPCT1'', 1, 0), (''MPCT2'', 1, 1);
INSERT INTO v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE, DTINS_LIBELLE, DTINS_TYPE, DTINS_ACTIF) VALUES (''MPCRM'', ''REGISTRE DES METIERS DU BANC'', ''RM'', 0);
INSERT INTO jeu.NonInscrit (Id, EstMorale) VALUES (1316991, 0);
UPDATE jeu.ProcedureCollectiveV2 SET PRCLL_TAE = 1, PRCLL_CATEGORIE_TAE = ''MPCT1'', PRCLL_ID_NINSC = 1316991 WHERE PRCLL_ID_PRCLL = 1316107;');
-- Lot 30 (08/12/2026) : la SUITE DE LA PC et l'HISTORIQUE D'ÉTAT (SuitePcV2.cs ; blocs 92 et suivants de Apres/PROC_MPC.gestes). Colonnes et tables aux types
-- de RIG_DEV (lus le 08/12/2026 sur la copie de dev : CODE_SOLUTION et CODE_CLOTURE, R_*_TYPE_PC varchar(2) ; PC_ETAT.R_PCETAT_VALEUR varchar(20) ;
-- PC_ETAT_HISTO : PETHT_ID_PETHT identité, PETHT_PCETAT varchar(20), PETHT_DATE datetime NULL), créées si absentes. La PC 1316108 est NON extérieure
-- (la consolidation de l'historique, MajListPcEtatHisto, ne joue pas sur une PC extérieure comme 1316106 et 1316107), au forfait, ouverte le 05/03/2026,
-- régime d'ouverture 1. Codes : LJ, RJ, CT (solution PC), LJRES (plus utilisable), BIL (solution de prévention), CIA (clôture PC), ASS (clôture de
-- prévention). États « à sauver » : RJ, CRLJ, CIA, CRJ, ZOLD (plus utilisable) ; ZNON n'est pas « à sauver ».
IF COL_LENGTH('v2.PREVENTION', 'PREVE_CODE_SOLUTION') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_CODE_SOLUTION varchar(5) NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_SOLUTION') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_SOLUTION datetime NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_CODE_CLOTURE') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_CODE_CLOTURE varchar(5) NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_CODE_SOLUTION_2') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_CODE_SOLUTION_2 varchar(5) NULL;
IF COL_LENGTH('v2.PREVENTION', 'PREVE_DATE_SOLUTION_2') IS NULL ALTER TABLE v2.PREVENTION ADD PREVE_DATE_SOLUTION_2 datetime NULL;
EXEC (N'MERGE jeu.SolutionV2 AS c USING (VALUES (''LJ'', ''PC'', 1), (''RJ'', ''PC'', 1), (''CT'', ''PC'', 1), (''LJRES'', ''PC'', 0), (''BIL'', ''PR'', 1))
    AS v (code, typ, saisie) ON c.R_CODESOLUTI_VALEUR = v.code
WHEN MATCHED THEN UPDATE SET R_CODESOLUTI_TYPE_PC = v.typ, R_CODESOLUTI_UTILISABLE_SAISIE = v.saisie
WHEN NOT MATCHED THEN INSERT (R_CODESOLUTI_VALEUR, R_CODESOLUTI_SURVEILLANCE_RCS, R_CODESOLUTI_TYPE_PC, R_CODESOLUTI_UTILISABLE_SAISIE) VALUES (v.code, 0, v.typ, v.saisie);
MERGE jeu.MotifClotureV2 AS c USING (VALUES (''CIA'', ''PC'', 1), (''ASS'', ''PR'', 1)) AS v (code, typ, saisie) ON c.R_CODECLOTUR_VALEUR = v.code
WHEN MATCHED THEN UPDATE SET R_CODECLOTUR_TYPE_PC = v.typ, R_CODECLOTUR_UTILISABLE_SAISIE = v.saisie
WHEN NOT MATCHED THEN INSERT (R_CODECLOTUR_VALEUR, R_CODECLOTUR_SURVEILLANCE_RCS, R_CODECLOTUR_TYPE_PC, R_CODECLOTUR_UTILISABLE_SAISIE) VALUES (v.code, 0, v.typ, v.saisie);
MERGE jeu.EtatProcedureV2 AS e USING (VALUES (''RJ'', ''redressement judiciaire'', 1, 1), (''CRLJ'', ''conversion du redressement judiciaire en liquidation judiciaire'', 1, 1),
        (''CIA'', ''clôture pour insuffisance d''''actif'', 1, 1), (''CRJ'', ''conversion de la sauvegarde en redressement judiciaire'', 1, 1),
        (''ZOLD'', ''état du banc plus utilisable'', 0, 1), (''ZNON'', ''état du banc non historisé'', 1, 0)) AS v (code, lib, saisie, asauver)
    ON e.R_PCETAT_VALEUR = v.code
WHEN MATCHED THEN UPDATE SET R_PCETAT_UTILISABLE_SAISIE = v.saisie, R_PCETAT_ASAUVER = v.asauver
WHEN NOT MATCHED THEN INSERT (R_PCETAT_VALEUR, R_PCETAT_LIBELLE_ECRAN, R_PCETAT_UTILISABLE_SAISIE, R_PCETAT_ASAUVER, R_PCETAT_CLOTURE)
    VALUES (v.code, v.lib, v.saisie, v.asauver, CASE WHEN v.code = ''CIA'' THEN 1 ELSE 0 END);');
EXEC sp_executesql N'
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_TYPE_PC, PRCLL_ETAT_PC, PRCLL_ETAT_INFO,
    PRCLL_DATE_CREATION, PRCLL_DATE_OUVERTURE, PRCLL_DATE_CESS_PAIEMENT, PRCLL_DATE_SOLUTION, PRCLL_DATE_CLOTURE, PRCLL_FORFAIT_FACTURE,
    PRCLL_ID_CLIEN, PRCLL_ID_ADRBS, PRCLL_ID_RPRTR, PRCLL_COMPTEUR_MAJ, PRCLL_INSCRIT_REGISTRE_METIER, PRCLL_DEPARTEMENT_RM, PRCLL_NUM_RM,
    PRCLL_RM_DEPENDANT, PRCLL_EXTERIEUR, PRCLL_JURIDICTION_EXTERIEURE, PRCLL_REGIME_PC_OUV) VALUES
    (1316108, ''2027P16108'', ''MPC THETA'', ''1'', ''1'', ''1'', NULL, ''20260305'', NULL, NULL, NULL, 1, NULL, 1, 1, 1, 0, NULL, NULL, NULL, 0, NULL, ''1'');
';
-- Lot 30 (08/12/2026) : LES ÉVÈNEMENTS DÉJÀ SAISIS de la PC 1316108 (EvenementsSaisisPcV2.cs ; blocs 113 et suivants de Apres/PROC_MPC.gestes). Colonnes aux
-- types de RIG_DEV (lus le 08/12/2026 sur la copie de dev), ajoutées si absentes ; tables absentes créées comme le jeu qui les crée d'habitude (PROC_RETAUD,
-- PROC_ORDOSIGN). Le tableau (survenus d'abord, puis par date) : 1 = 1316881 MPCSV du 10/03 (son à venir lié : 1316882) ; 2 = 1316883 MPCSV du 12/03 (son dépôt
-- 2026MD00003 de la série MPCDP, une annonce BODACC non envoyée, un casier, un évènement en attente ; son à venir lié : 1316884) ; 3 = 1316885 du 14/03 (une
-- pièce numérisée : RIG v2 refuse de le supprimer) ; 4 = 1316886 du 16/03 (son annonce est envoyée : sa suppression pose l'évènement SUPBOD et l'annonce de suppression, bloc 132) ; 5 = 1316887
-- SUPBOD du 18/03 (non supprimable) ; 6 = 1316888 MPCSV du 20/03 (dépôt 15MD00004 : l'année 2026 n'est pas dans son numéro, RIG v2 s'arrête) ; 7 = 1316882
-- MPCFU au plus tard le 10/05 ; 8 = 1316884 MPCFU au plus tard le 12/06. MPCSV porte un délai PC de 2 mois (date au plus tard) : les à venir liés en suivent.
IF COL_LENGTH('v2.BODACC', 'BDCCR_ID_BDCRC') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_ID_BDCRC int NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_ID_EVNPR') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_ID_EVNPR int NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_NUM_BORDEREAU') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_NUM_BORDEREAU varchar(10) NULL;
IF OBJECT_ID(N'v2.VIDIGED_INDEX') IS NULL
    CREATE TABLE v2.VIDIGED_INDEX (VGIDX_ID_VGIDX int NOT NULL PRIMARY KEY, VGIDX_ID_ENTITE int NULL, VGIDX_TYPE_ENTITE varchar(50) NULL,
        VGIDX_ID_DCJDC int NULL, VGIDX_ID_PBLCT int NULL, VGIDX_NATURE_DOC varchar(50) NULL, VGIDX_DATE_RECEPTION datetime NULL);
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_ID_EVNPR') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_ID_EVNPR int NULL;
EXEC (N'MERGE jeu.TypeEvenementV2 AS c USING (VALUES (''MPCSV'', ''Survenu de banc MPC'', 2, ''survenu de banc''), (''MPCFU'', ''À venir de banc MPC'', NULL, ''fin de période de banc''),
        (''SUPBOD'', ''Suppression BODACC'', NULL, ''suppression BODACC'')) AS v (code, lib, mois, dev) ON c.R_CODEEVEPRO_VALEUR = v.code
WHEN NOT MATCHED THEN INSERT (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_MOIS_DATE_MAXI_PC, R_CODEEVEPRO_DEVELOPPE_EDIT) VALUES (v.code, v.lib, v.mois, v.dev);
INSERT INTO rcs.CategorieDepot (Code, TypeNumeroDepot) VALUES (''MPD'', ''MPCDP'');
INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut, Chrono, GestionRendus) VALUES (''MPCDP'', 2026, ''ALC'', 4, ''MD'', 5, 1, 5, 1);
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_PRCLL, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE,
    EVNPR_DATE_MAXI, EVNPR_TEXTE, EVNPR_NUMERO_SOURCE, EVNPR_NUMERO_SOURCE_EP_LIE) VALUES
    (1316881, 1316108, 3, ''MPCSV'', ''20260310'', 1, 0, NULL, ''Le 10/03/2026, survenu de banc'', ''MPC-EV-1316881'', NULL),
    (1316882, 1316108, 1, ''MPCFU'', NULL, 0, 0, ''20260510'', ''Au plus tard le 10/05/2026, fin de période de banc'', ''MPC-EV-1316882'', ''MPC-EV-1316881''),
    (1316883, 1316108, 4, ''MPCSV'', ''20260312'', 1, 0, NULL, ''Le 12/03/2026, survenu de banc'', ''MPC-EV-1316883'', NULL),
    (1316884, 1316108, 2, ''MPCFU'', NULL, 0, 0, ''20260612'', ''Au plus tard le 12/06/2026, fin de période de banc'', ''MPC-EV-1316884'', ''MPC-EV-1316883''),
    (1316885, 1316108, 5, ''MPCSV'', ''20260314'', 1, 0, NULL, ''Le 14/03/2026, survenu de banc'', ''MPC-EV-1316885'', NULL),
    (1316886, 1316108, 6, ''MPCSV'', ''20260316'', 1, 0, NULL, ''Le 16/03/2026, survenu de banc'', ''MPC-EV-1316886'', NULL),
    (1316887, 1316108, 7, ''SUPBOD'', ''20260318'', 1, 0, NULL, ''Le 18/03/2026, suppression BODACC'', ''MPC-EV-1316887'', NULL),
    (1316888, 1316108, 8, ''MPCSV'', ''20260320'', 1, 0, NULL, ''Le 20/03/2026, survenu de banc'', ''MPC-EV-1316888'', NULL);
INSERT INTO jeu.DepotProcedureV2 (DPTPC_ID_DPTPC, DPTPC_ID_EVNPR, DPTPC_NUM_DEPOT, DPTPC_DATE, DPTPC_CATEGORIE_DEPOT) VALUES
    (1316896, 1316883, ''2026MD00003'', ''20260312'', ''MPD''), (1316897, 1316888, ''15MD00004'', ''20260320'', ''MPD'');
INSERT INTO v2.BODACC (BDCCR_ID_BDCRC, BDCCR_ID_EVNPR, BDCCR_TYPE_BODACC, BDCCR_NUM_BORDEREAU) VALUES (1316891, 1316883, ''MPCB'', NULL), (1316892, 1316886, ''MPCB'', ''B1316892'');
INSERT INTO jeu.DemandeCasier (Id, Ordre, Sexe, Patronyme, Prenoms, IdEvenement)
    VALUES (1316893, 1, ''M'', ''BANC'', ''MPC'', 1316883);
INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_ID_EVNPR) VALUES (1316894, 1316885);
INSERT INTO jeu.EvenementEnAttenteV2 (EVNPA_ID_EVNPA, EVNPA_ID_APPAF_DELIBERER, EVNPA_ID_APPAF_PRONONCER, EVNPA_DATE_TRAITEMENT, EVNPA_CODE_EVE_PRO, EVNPA_ID_EVNPR_PC)
    VALUES (1316895, 1700504, 1700504, ''20260312'', ''MPCSV'', 1316883);  -- l''appel : celui de PROC_RETAUD.sql ; traitee, donc hors de PROC_EPENATTENTE');

-- ============================================================ LOT 30 (09/12/2026) : LE COURRIER JUDICIAIRE de la fiche (CourrierJudiciairePcV2.cs ; RIG v2 :
-- ETP_COURRIER_RECLAMATION, OPE_COURRIER_RECLAMATION.cs). La table COURRIER_JUDICIAIRE aux types de RIG_DEV (INFORMATION_SCHEMA.COLUMNS de la copie de dev
-- rigv3_rep_RIGDEV_v3_20261204_110028, lue le 09/12/2026 : COUJU_CODE_PRMED varchar(40) NOT NULL). Ses modeles de PC et de prevention, copies de la meme
-- copie : FICHE_PC (11, sans destinataire, parametre FICHE_PC), CDF (18, « Certif_FAillite », avec destinataire, CERT_FAILLI), FICHE_PRV (12, prevention) ;
-- et trois du banc : MPCSANSP (parametre vide, que RIG v2 refuse d'editer : :423-426), MPCINACT (inactif), MPCABSENT (parametre absent de PARAMETRE_EDITION).
-- Les parametres d'edition FICHE_PC, CERT_FAILLI et FICHE_PRV de la copie de dev (maquette, processus, type de generation).
IF OBJECT_ID(N'v2.COURRIER_JUDICIAIRE') IS NULL
    CREATE TABLE v2.COURRIER_JUDICIAIRE (COUJU_ID_COUJU int NOT NULL PRIMARY KEY, COUJU_CODE varchar(20) NOT NULL, COUJU_LIBELLE varchar(100) NOT NULL,
        COUJU_CODE_PRMED varchar(40) NOT NULL, COUJU_WITH_DEST bit NOT NULL, COUJU_ACTIF bit NOT NULL, COUJU_TYPE_ENTITE varchar(100) NULL);
EXEC sp_executesql N'
INSERT INTO v2.COURRIER_JUDICIAIRE (COUJU_ID_COUJU, COUJU_CODE, COUJU_LIBELLE, COUJU_CODE_PRMED, COUJU_WITH_DEST, COUJU_ACTIF, COUJU_TYPE_ENTITE) VALUES
    (11, ''FICHE_PC'', ''Fiche PC'', ''FICHE_PC'', 0, 1, ''PROCEDURE_COLLECTIVE''),
    (12, ''FICHE_PRV'', ''Fiche Prévention'', ''FICHE_PRV'', 0, 1, ''PREVENTION''),
    (18, ''CDF'', ''Certif_FAillite'', ''CERT_FAILLI'', 1, 1, ''PROCEDURE_COLLECTIVE''),
    (1316971, ''MPCSANSP'', ''Courrier sans paramètre du banc'', '''', 0, 1, ''PROCEDURE_COLLECTIVE''),
    (1316972, ''MPCINACT'', ''Courrier inactif du banc'', ''FICHE_PC'', 0, 0, ''PROCEDURE_COLLECTIVE''),
    (1316973, ''MPCABSENT'', ''Courrier au paramètre absent'', ''MPC_ABSENT'', 0, 1, ''PROCEDURE_COLLECTIVE'');
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''FICHE_PC'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_CODE_MAQUETTE, PRMED_CODE_PROCESSUS, PRMED_TYPE_GENERATION) VALUES
        (''FICHE_PC'', ''Fiche PC'', ''3801_FICHE_PC'', ''EDIT_PC'', ''FUSION_RIG'');
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''CERT_FAILLI'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_CODE_MAQUETTE, PRMED_CODE_PROCESSUS, PRMED_TYPE_GENERATION) VALUES
        (''CERT_FAILLI'', ''certificat de failllite v3'', ''LOT2_CERT_FAILLITE'', ''EDIT_PC'', ''FUSION_RIG'');
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''FICHE_PRV'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_CODE_MAQUETTE, PRMED_CODE_PROCESSUS, PRMED_TYPE_GENERATION) VALUES
        (''FICHE_PRV'', ''Fiche Prévention'', ''3801_FICHE_PRV'', ''EDIT_PRV'', ''FUSION_RIG'');';

-- LOT 30 (09/12/2026) : un code « avec casier judiciaire » (R_CODEEVEPRO_AVEC_CASIER_JUDICIAIRE, bit dans RIG_DEV : 12 codes sur 645 dans la copie de dev,
-- 4ECJN, 7CEPPP...) : la V3 cree le casier de l'evenement (lot 30b, CasierEvenementPcV2.cs ; Apres/PROC_MPC.gestes, blocs 22 bis et 131 a 133).
EXEC (N'INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_CASIER_JUDICIAIRE)
    VALUES (''MPCCJ'', ''Casier du banc MPC'', ''7'', 1);');

-- LOT 30 (09/12/2026) : un code a publicite JAL (R_CODEEVEPRO_AVEC_PUB_RESSORT = '1', varchar(1) dans RIG_DEV, OPE_EVENEMENT.cs:592-603) : la modification
-- d'une PC ne pose pas la publicite (lot 37) et refuse ce code en rouge (Apres/PROC_MPC.gestes, bloc 22 ter).
EXEC (N'INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_AVEC_PUB_RESSORT)
    VALUES (''MPCJAL'', ''Publicité JAL du banc MPC'', ''3'', ''1'');');
-- ============================================================ LOT 30 (09/12/2026) : LES EDITIONS D'UN EVENEMENT SURVENU AJOUTE par la fiche (OPE_EVENEMENT,
-- DoGenererLesEditions :1729-1731 : Evenement.CreateDemandeEdition d'un survenu pas encore enregistre ; EditionsEvenement.CreerPcAsync). Le code MPCED porte
-- une maquette « P » (evenement de PC) au document interne ; son parametre d'edition, source EVT_PROC. Libelle et modele du banc, pas ceux de RIG_DEV.
IF OBJECT_ID(N'v2.CEP_EDITION') IS NULL
    CREATE TABLE v2.CEP_EDITION (CEPED_ID_CEPED int NOT NULL PRIMARY KEY, CEPED_CODE_EVE_PRO varchar(10) NOT NULL, CEPED_TYPE_EP varchar(1) NOT NULL,
        CEPED_CODE_EDITION varchar(32) NOT NULL, CEPED_DESTI_MODE_ENVOI varchar(max) NULL);
EXEC (N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_DEVELOPPE_EDIT) VALUES (''MPCED'', ''Survenu édité de banc MPC'', ''survenu édité de banc'');
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI) VALUES (1316990, ''MPCED'', ''P'', ''MPCEDP'', ''DI'');
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''MPCEDP'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE) VALUES (''MPCEDP'', ''Avis de banc MPC'',
        ''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" IMPRESSION="1" LIBELLE_DOCUMENT="Avis de banc MPC" TYPE_GENERATION="FUSION_RIG" />'');');
-- ============================================================ LOT 30b (09/12/2026) : L'ANNONCE DE SUPPRESSION, L'EXPIRATION, LE COURRIEL D'UN COURRIER.
-- Colonnes de RIG v2 aux types de RIG_DEV (INFORMATION_SCHEMA de la copie de dev rigv3_rep_RIGDEV_v3_20261204_110028, lue le 09/12/2026), ajoutees si
-- absentes : l'annonce « S » d'un evenement supprime (BDCCR_ID_PREC_BOD, BDCCR_CODE_EP_SUPPR, BDCCR_DATE_EP_SUPPR ; OPE_BODACC.cs:518-547), le courriel
-- d'une edition (DMNED_ENVOI_PAR_MAIL, DMNED_EMAIL_SUJET, DMNED_EMAIL_CORPS ; OPE_COURRIER_RECLAMATION.cs:346-361) et le code d'expiration d'un evenement
-- a venir (R_CODEEVEPRO_CODE_EVE_PRO_PC_EXPIRE ; EvenementProcedure.cs:1816-1846) : MPCFU expire en MPCXP, un survenu du banc (Apres/PROC_MPC.gestes,
-- blocs 131 a 145). Le casier d'un evenement (CasierJudiciaire.Sauve) : sa date de naissance forcee, son numero source, sa date de creation et
-- son etat FNIG, aux types de RIG_DEV.
IF COL_LENGTH('v2.BODACC', 'BDCCR_ID_PREC_BOD') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_ID_PREC_BOD int NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_CODE_EP_SUPPR') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_CODE_EP_SUPPR varchar(10) NULL;
IF COL_LENGTH('v2.BODACC', 'BDCCR_DATE_EP_SUPPR') IS NULL ALTER TABLE v2.BODACC ADD BDCCR_DATE_EP_SUPPR datetime NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ENVOI_PAR_MAIL') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ENVOI_PAR_MAIL bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_EMAIL_SUJET') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_EMAIL_SUJET varchar(200) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_EMAIL_CORPS') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_EMAIL_CORPS varchar(4000) NULL;
EXEC (N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_DEVELOPPE_EDIT) VALUES (''MPCXP'', ''Expiration de banc MPC'', ''expiration de banc'');
UPDATE jeu.TypeEvenementV2 SET R_CODEEVEPRO_CODE_EVE_PRO_PC_EXPIRE = ''MPCXP'' WHERE R_CODEEVEPRO_VALEUR = ''MPCFU'';');
-- Lot 30b (09/12/2026) : une mention d'office (EDI_MOF, table de PROC_DEP.sql) de l'evenement 1316881 (MPCSV du 21/03 de P-1316108) : RIG v2 en marque la
-- suppression (EDIMOF_EP_SUPPRIME, OPE_PROCEDURE_COLLECTIVE.cs:1121-1130), que la V3 ne fait pas encore : la suppression est refusee en rouge (bloc 146).
IF OBJECT_ID(N'v2.EDI_MOF') IS NOT NULL
    EXEC (N'INSERT INTO v2.EDI_MOF (EDIMOF_ID_EDIMOF, EDIMOF_NUM_PC, EDIMOF_NUM_GESTION, EDIMOF_ID_EVEPRO, EDIMOF_CODE_EVE_PRO, EDIMOF_DATE_EFFET, EDIMOF_TYPE_MOF,
        EDIMOF_TEXTE_MOF, EDIMOF_XML_GENERE, EDIMOF_VERIF_MO, EDIMOF_EP_SUPPRIME) VALUES (1316899, ''2027P16108'', ''B1316108'', 1316881, ''MPCSV'', ''20260310'', ''P'',
        ''Mention de banc MPC'', 0, 0, 0);');

-- LOT 48 (10/12/2026, plan-0b5d53ce) : la fin de la modification d'une PC (Apres/PROC_MPC.gestes, blocs 146 a 166).
-- 1. LES SUITES EDI DE LA SUPPRESSION (SuitesSuppressionPcV2.cs ; OPE_PROCEDURE_COLLECTIVE.cs:1013-1052, :1121-1172 ; ProcedureCollective.cs:6199-6240).
--    MPCSV prend un type de mention « P » (R_CODEEVEPRO_TYPE_MENTION, colonne de PROC_DEP.sql) et la mention 1316899 de l'evenement 1316881 est deja
--    GENEREE (EDIMOF_XML_GENERE = 1) : sa suppression la marque (EDIMOF_EP_SUPPRIME) et pose l'edition PRCS_SUPM (son PARAMETRE_EDITION, copie de la copie
--    de dev rigv3_rep_RIGDEV_v3_20261204_110028, lue le 10/12/2026). L'evenement a une notification au greffe exterieur 7501 (NOTIFICATION_JUD_XML 1316898,
--    validee, generee le 10/03/2026 : hors de la liste par defaut de PROC_VNOTIF) : elle recoit sa notification de suppression « PCS ». Colonnes de
--    NOTIFICATION_JUD_XML aux types de la copie de dev ; NTFJUDXML_ID_DMND y est NOT NULL, laissee nullable ici pour les lignes de PROC_VNOTIF.sql.
--    Un code a jugement Banque de France (MPCBDF, « J10 ») porte l'annulation EDI_BDF « A » : l'evenement 1316889 (survenu du 22/03/2026, texte narratif
--    « Jugement de banc ») de la PC 1316173 (non exterieure, sans autre debiteur), dont la suppression pose une ligne pour la PC (bloc 149).
EXEC (N'UPDATE jeu.TypeEvenementV2 SET R_CODEEVEPRO_TYPE_MENTION = ''P'' WHERE R_CODEEVEPRO_VALEUR = ''MPCSV'';
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_DEVELOPPE_EDIT, R_CODEEVEPRO_TYPE_MENTION, R_CODEEVEPRO_CODE_JGT_BDF)
    VALUES (''MPCBDF'', ''Jugement BDF de banc MPC'', ''jugement de banc'', ''P'', ''J10'');');
EXEC (N'INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_PRCLL, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE,
    EVNPR_TEXTE, EVNPR_NUMERO_SOURCE, EVNPR_TEXTE_NARRATIF) VALUES (1316889, 1316173, 1, ''MPCBDF'', ''20260322'', 1, 0, ''Le 22/03/2026, jugement de banc'',
    ''MPC-EV-1316889'', ''Jugement de banc'');');
-- Un evenement dont la demande de casier a servi a declarer un interdit de gerer : il ne se supprime pas (bloc 147 bis). PC 1316172, evenement 1316920, demande 1316921.
EXEC (N'INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_PRCLL, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU, EVNPR_DELAI_EXPIRE, EVNPR_TEXTE, EVNPR_NUMERO_SOURCE)
    VALUES (1316920, 1316172, 1, ''MPCSV'', ''20260324'', 1, 0, ''Le 24/03/2026, survenu de banc'', ''MPC-EV-1316920'');
INSERT INTO jeu.DemandeCasier (Id, Ordre, Sexe, Patronyme, Prenoms, IdEvenement) VALUES (1316921, 1, ''M'', ''BANC'', ''FNIG'', 1316920);
INSERT INTO jeu.InterdictionGerer (Id, IdDemandeCasier, Patronyme, Prenoms, TypeDemande, Etat) VALUES (1316922, 1316921, ''BANC'', ''FNIG'', ''Ajout'', ''Envoye'');');
EXEC (N'UPDATE v2.EDI_MOF SET EDIMOF_XML_GENERE = 1 WHERE EDIMOF_ID_EDIMOF = 1316899;');
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = 'PRCS_SUPM')
    EXEC (N'INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE) VALUES (''PRCS_SUPM'', ''Suppr. EP donc suppr. mentions RCS'',
        ''<PARAMETRES CODE_ENTITE_SOURCE="PROC_COLL" CODE_PROCESSUS="EDIT_PC" CODE_MAQUETTE="3801_PRCS_SUPM" RECTO_VERSO="0" TYPE_GENERATION="FUSION_RIG" NOMBRE_EXEMPLAIRES="2" IMPRESSION="1" AFFICHER_AVANT_IMPRESSION="1" LIBELLE_DOCUMENT="Suppr. EP donc suppr. mentions RCS" READ_ONLY="0" AGRAFAGE="0" NE_PAS_GENERER="0" GROUPAGE_AUTOMATIQUE="0" NON_SUPPRESSIBLE="0" />'');');
IF OBJECT_ID(N'v2.NOTIFICATION_JUD_XML') IS NULL
    CREATE TABLE v2.NOTIFICATION_JUD_XML (NTFJUDXML_ID_NTFJUDXML int NOT NULL PRIMARY KEY, NTFJUDXML_ID_PRCLL int NOT NULL,
        NTFJUDXML_ID_DSRCS int NULL, NTFJUDXML_ID_NINSC int NULL, NTFJUDXML_CODE_GREFFE varchar(4) NOT NULL,
        NTFJUDXML_TYPE_NOTIFICATION varchar(3) NOT NULL, NTFJUDXML_ETAT_TRAITMENT varchar(5) NOT NULL,
        NTFJUDXML_DATE_GENERATION datetime NOT NULL, NTFJUDXML_DATE_ENVOI datetime NULL, NTFJUDXML_DATE_RECEPTION datetime NULL,
        NTFJUDXML_ERREUR varchar(200) NULL);
IF COL_LENGTH('v2.NOTIFICATION_JUD_XML', 'NTFJUDXML_ID_DMND') IS NULL ALTER TABLE v2.NOTIFICATION_JUD_XML ADD NTFJUDXML_ID_DMND int NULL;
IF COL_LENGTH('v2.NOTIFICATION_JUD_XML', 'NTFJUDXML_ID_EVNPR') IS NULL ALTER TABLE v2.NOTIFICATION_JUD_XML ADD NTFJUDXML_ID_EVNPR int NULL;
IF COL_LENGTH('v2.NOTIFICATION_JUD_XML', 'NTFJUDXML_ID_AFFPA') IS NULL ALTER TABLE v2.NOTIFICATION_JUD_XML ADD NTFJUDXML_ID_AFFPA int NULL;
IF COL_LENGTH('v2.NOTIFICATION_JUD_XML', 'NTFJUDXML_TYPE_DESTINATAIRE') IS NULL ALTER TABLE v2.NOTIFICATION_JUD_XML ADD NTFJUDXML_TYPE_DESTINATAIRE varchar(3) NULL;
IF COL_LENGTH('v2.NOTIFICATION_JUD_XML', 'NTFJUDXML_CODE_EVE_PRO') IS NULL ALTER TABLE v2.NOTIFICATION_JUD_XML ADD NTFJUDXML_CODE_EVE_PRO varchar(10) NULL;
IF COL_LENGTH('v2.NOTIFICATION_JUD_XML', 'NTFJUDXML_TEXTE_NARRATIF') IS NULL ALTER TABLE v2.NOTIFICATION_JUD_XML ADD NTFJUDXML_TEXTE_NARRATIF varchar(2000) NULL;
IF COL_LENGTH('v2.NOTIFICATION_JUD_XML', 'NTFJUDXML_AUTEUR_SUPPRESSION') IS NULL ALTER TABLE v2.NOTIFICATION_JUD_XML ADD NTFJUDXML_AUTEUR_SUPPRESSION varchar(100) NULL;
IF COL_LENGTH('v2.NOTIFICATION_JUD_XML', 'NTFJUDXML_DATE_SUPRESSION') IS NULL ALTER TABLE v2.NOTIFICATION_JUD_XML ADD NTFJUDXML_DATE_SUPRESSION datetime NULL;
IF COL_LENGTH('v2.NOTIFICATION_JUD_XML', 'NTFJUDXML_ID_EVNPR_SUPPR') IS NULL ALTER TABLE v2.NOTIFICATION_JUD_XML ADD NTFJUDXML_ID_EVNPR_SUPPR int NULL;
IF COL_LENGTH('v2.NOTIFICATION_JUD_XML', 'NTFJUDXML_ID_NTFJUDXML_SUPPR') IS NULL ALTER TABLE v2.NOTIFICATION_JUD_XML ADD NTFJUDXML_ID_NTFJUDXML_SUPPR int NULL;
EXEC (N'INSERT INTO v2.NOTIFICATION_JUD_XML (NTFJUDXML_ID_NTFJUDXML, NTFJUDXML_ID_DMND, NTFJUDXML_ID_EVNPR, NTFJUDXML_ID_PRCLL, NTFJUDXML_CODE_GREFFE,
    NTFJUDXML_TYPE_NOTIFICATION, NTFJUDXML_TYPE_DESTINATAIRE, NTFJUDXML_CODE_EVE_PRO, NTFJUDXML_TEXTE_NARRATIF, NTFJUDXML_ETAT_TRAITMENT, NTFJUDXML_DATE_GENERATION)
    VALUES (1316898, 1316108, 1316881, 1316108, ''7501'', ''PC'', ''ETB'', ''MPCSV'', ''Survenu de banc'', ''6'', ''20260310'');');
-- 2. LES ETABLISSEMENTS (EtablissementsPcV2.cs ; OPE_ETABLISSEMENT_PC.cs) : les autres colonnes de l'etape, aux types de la copie de dev, et une valeur
--    utilisable (et une qui ne l'est plus) de chaque liste de reference. L'adresse de l'annuaire reprise par l'ajout : rcs.Adresse 1313501 de PROC_CINS.sql
--    (« 6 avenue du Banc, 38000 GRENOBLE »), posee avant les gestes.
EXEC (N'INSERT INTO ref.TypeAdresse (Code, EstActif) VALUES (''MPCET'', 1), (''MPCOLD'', 0);
INSERT INTO ref.CodeNaf (Code, EstActif) VALUES (''4711B'', 1);
INSERT INTO rcs.TypeOrigineFonds (Code, EstActif) VALUES (''A'', 1);
INSERT INTO rcs.ModeExploitation (Code, EstActif) VALUES (''D'', 1);
IF NOT EXISTS (SELECT 1 FROM ref.Greffe WHERE Code = ''7501'') INSERT INTO ref.Greffe (Code, TypeGreffe) VALUES (''7501'', ''C'');
UPDATE ref.Greffe SET EstActif = 1 WHERE Code = ''7501'';');
-- 3. LA LISTE « AUTRE CHIFFRE » (AutresChiffresPcV2.cs ; OPE_AUTRE_CHIFFRE) : AUTRE_CHIFFRE et CODE_CHIFFRE aux types de la copie de dev, sous la forme que le jeu
--    Retires/PROC_TAXESETTOURS.sql leur donne aussi (identifiant pose par le banc, colonnes nullables : il y ecrit des lignes sans chiffres de PC), et trois
--    codes : TAXE (R_CODECHIFFR_TAXE), A40 (montant des dettes de l'article 40) et MPCOF (plus utilisable en saisie).
IF OBJECT_ID(N'v2.CODE_CHIFFRE') IS NULL
    CREATE TABLE v2.CODE_CHIFFRE (R_CODECHIFFR_VALEUR varchar(10) NOT NULL PRIMARY KEY, R_CODECHIFFR_LIBELLE_ECRAN varchar(35) NOT NULL,
        R_CODECHIFFR_TAXE bit NULL, R_CODECHIFFR_ACOMPTE bit NULL);
IF COL_LENGTH('v2.CODE_CHIFFRE', 'R_CODECHIFFR_UTILISABLE_SAISIE') IS NULL ALTER TABLE v2.CODE_CHIFFRE ADD R_CODECHIFFR_UTILISABLE_SAISIE bit NULL;
IF OBJECT_ID(N'v2.AUTRE_CHIFFRE') IS NULL
    CREATE TABLE v2.AUTRE_CHIFFRE (ACHFF_ID_ACHFF int NOT NULL PRIMARY KEY, ACHFF_ID_CHFFP int NULL, ACHFF_NUM_ORDRE smallint NULL,
        ACHFF_CODE_CHIFFRE varchar(10) NULL, ACHFF_LOGIQUE_EXERCICE bit NULL, ACHFF_DATE datetime NULL, ACHFF_DUREE varchar(2) NULL, ACHFF_NOMBRE float NULL,
        ACHFF_MONNAIE varchar(3) NULL, ACHFF_HORS_TAXE bit NULL, ACHFF_MONTANT money NULL, ACHFF_MONTANT_ANTERIEUR money NULL, ACHFF_FONCTION_PC varchar(5) NULL,
        ACHFF_ABREGE_ORGANE varchar(16) NULL);
EXEC (N'INSERT INTO v2.CODE_CHIFFRE (R_CODECHIFFR_VALEUR, R_CODECHIFFR_LIBELLE_ECRAN, R_CODECHIFFR_UTILISABLE_SAISIE, R_CODECHIFFR_TAXE, R_CODECHIFFR_ACOMPTE) VALUES
    (''TAXE'', ''taxe'', 1, 1, 0), (''A40'', ''montant dettes article 40'', 1, 0, 0), (''MPCOF'', ''code chiffre ancien du banc'', 0, 0, 0);');
-- 4. LES DIRIGEANTS de la PC 1316108 (lot 48 du 10/12/2026 ; DirigeantsPcV2.cs, ETP_DIRIGEANTS_PC) : la table aux colonnes et aux types de la copie de dev
--    (PROC_DEST_REDA.sql la cree, PROC_NPC.sql, joue apres, la complete aux memes types ; le telephone, le courriel, l'arrondissement et l'etat info, que
--    la fiche lit, n'y etaient pas), et deux dirigeants : PDIR (GER18, MR DUPONT Jean) et DIR2 (CAC18, PM AUDIT LOT48, sigle AL48), que les blocs 164 a 171
--    de Apres/PROC_MPC.gestes refusent, reecrivent, completent et suppriment.
IF OBJECT_ID(N'v2.DIRIGEANT_PC') IS NULL CREATE TABLE v2.DIRIGEANT_PC (DRGPC_ID_DRGPC int NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_ID_PRCLL') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_ID_PRCLL int NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_NUM_ORDRE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_NUM_ORDRE smallint NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_CIVILITE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_CIVILITE varchar(7) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_FONCTION_DIRIGEANT') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_FONCTION_DIRIGEANT varchar(5) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_PATRONYME') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_PATRONYME varchar(35) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_PRENOMS') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_PRENOMS varchar(62) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_NOM_USAGE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_NOM_USAGE varchar(35) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_DENOMINATION') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_DENOMINATION varchar(max) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_SIGLE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_SIGLE varchar(35) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_DATE_NAISSANCE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_DATE_NAISSANCE datetime NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_LIEU_NAISSANCE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_LIEU_NAISSANCE varchar(50) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_DEPARTEMENT_NAISS') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_DEPARTEMENT_NAISS varchar(3) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_ARROND_NAISSANCE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_ARROND_NAISSANCE varchar(2) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_PAYS') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_PAYS varchar(3) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_NATIONALITE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_NATIONALITE varchar(15) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_ID_ADRBS') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_ID_ADRBS int NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_TELEPHONE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_TELEPHONE varchar(15) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_ADRESSE_MAIL') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_ADRESSE_MAIL varchar(70) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_FONCTION_CLAIR') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_FONCTION_CLAIR varchar(128) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_TEXTE_REPPM') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_TEXTE_REPPM varchar(max) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_ETAT_INFO') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_ETAT_INFO varchar(1) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_NUMERO_SOURCE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_NUMERO_SOURCE varchar(36) NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_CONSENT_TRANSMISS_ELECT') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_CONSENT_TRANSMISS_ELECT bit NULL;
IF COL_LENGTH('v2.DIRIGEANT_PC', 'DRGPC_ID_PREVE') IS NULL ALTER TABLE v2.DIRIGEANT_PC ADD DRGPC_ID_PREVE int NULL;
EXEC (N'INSERT INTO v2.DIRIGEANT_PC (DRGPC_ID_DRGPC, DRGPC_ID_PRCLL, DRGPC_NUM_ORDRE, DRGPC_FONCTION_DIRIGEANT, DRGPC_CIVILITE, DRGPC_PATRONYME, DRGPC_PRENOMS,
    DRGPC_NOM_USAGE, DRGPC_DENOMINATION, DRGPC_SIGLE, DRGPC_ETAT_INFO, DRGPC_NUMERO_SOURCE, DRGPC_CONSENT_TRANSMISS_ELECT) VALUES
    (1316981, 1316108, 1, ''GER18'', ''MR'', ''DUPONT'', ''Jean'', ''DUPONT'', NULL, NULL, ''1'', ''A1316981-0000-0000-0000-000000000000'', 0),
    (1316982, 1316108, 2, ''CAC18'', ''PM'', NULL, NULL, NULL, ''AUDIT LOT48'', ''AL48'', ''1'', ''A1316982-0000-0000-0000-000000000000'', 0);');
-- 5. LES NOTIFICATIONS RECUES d'un autre greffe que la modification de la PC 1316107 traite (lot 48 ; ETP_NOTIF_JUD_INFO) : DEMAT_NOTIF aux types de
--    PROC_NPC.sql (joue apres, il ne recree rien) ; 1316991 a refuser, 1316992 a accepter, toutes deux a l'etat 1 sans demande, recues en 2020 (hors des
--    30 jours de la liste « Notifications » : PROC_VNOTIF.attendu ne change pas).
IF OBJECT_ID(N'v2.DEMAT_NOTIF') IS NULL CREATE TABLE v2.DEMAT_NOTIF (DMTNTF_ID_DMTNTF int NOT NULL PRIMARY KEY);
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_DATE_CREATION') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_DATE_CREATION datetime NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_ETAT_TRAITEMENT') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_ETAT_TRAITEMENT varchar(2) NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_ID_DMND') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_ID_DMND int NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_TYPE_NOTIF') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_TYPE_NOTIF varchar(5) NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_DATE_TRAITEMENT_RIG') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_DATE_TRAITEMENT_RIG datetime NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_MOTIF_REJET') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_MOTIF_REJET varchar(max) NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_SIREN') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_SIREN varchar(9) NULL;
IF COL_LENGTH('v2.DEMAT_NOTIF', 'DMTNTF_REFERENCE_FORMALITE') IS NULL ALTER TABLE v2.DEMAT_NOTIF ADD DMTNTF_REFERENCE_FORMALITE varchar(80) NULL;
EXEC (N'INSERT INTO v2.DEMAT_NOTIF (DMTNTF_ID_DMTNTF, DMTNTF_DATE_CREATION, DMTNTF_ETAT_TRAITEMENT, DMTNTF_TYPE_NOTIF, DMTNTF_SIREN, DMTNTF_REFERENCE_FORMALITE) VALUES
    (1316991, ''20200101'', ''1'', ''PCL'', ''316991000'', ''2026JUD048991''), (1316992, ''20200101'', ''1'', ''PCL'', ''316992000'', ''2026JUD048992'');');
