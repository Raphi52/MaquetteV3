-- « Ordonnances du juge-commissaire » (PROC_ORDOJC, lot 3 du plan-2e5c5f29, 21/12/2026) : les donnees posees JUSTE AVANT Jeux/Apres/PROC_ORDOJC.gestes.
-- Dans Jeux/Apres : les demandes MJUD et les editions ecrites ici decaleraient les numeros que les jeux ordinaires attendent. Identifiants 1 295 0xx,
-- sous ceux des autres jeux (le MAX + 1 des ecrivains des jeux suivants ne bouge pas). Constats et sources : en tete de
-- Serveur/Socle/EcransGeneres/EcrivainOrdonnancesJugeCommissaire.cs. Le code affaire KCC7 (JRJC, type d'instance JC) : PROC_INTEGCREANCE.sql.
-- Les colonnes que les jeux joues avant n'ont pas creees sont ajoutees avec leur type de RIG_DEV (INFORMATION_SCHEMA.COLUMNS, 21/12/2026).

IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_NOM_DEBITEUR') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_NOM_DEBITEUR varchar(100) NULL;
IF COL_LENGTH('v2.CREANCE_TRANSITOIRE', 'CRTRA_TOTAL_DECLARE') IS NULL ALTER TABLE v2.CREANCE_TRANSITOIRE ADD CRTRA_TOTAL_DECLARE money NULL;
-- Le type de decision, tel que CboTypeDecision_ChangementValeur le lit (EtapesInstanceV2.TypeAsync).
-- Ce que la MJUD ecrit et que le banc compare a RIG_DEV (Apres/PROC_ORDOJC.gestes).

-- 1. LE JUGE-COMMISSAIRE ET LE GREFFIER (JUGE 3071 « BAZES » et GREFFIER_ASSERMENTE 31 « SANTOS » de RIG_DEV, la serie du 10/03/2026) : JCB3 signe
--    les instances JC en dematerialise (JUG_SIGNATURE_DEMAT_TYPE_INSTANCES de 3071 : « RP;JC;08;07;RC;PR; ») -> l'edition de ses ordonnances n'est
--    pas imprimee ; JCB3P non (« RP;PR; ») -> elle l'est (le jumeau : OPE_PREP_DECISION.cs:483-487).
EXEC sp_executesql N'
INSERT INTO jeu.JugeV2 (JUG_ID_JUG, JUG_ABREGE, JUG_CIVILITE, JUG_NOM, JUG_PRENOM, JUG_ACTIF, JUG_SIGNATURE_DEMAT_TYPE_INSTANCES) VALUES
    (1295001, ''JCB3'', ''M.'', ''JUGE COMMISSAIRE BANC'', ''Paul'', 1, ''RP;JC;08;07;RC;PR;''),
    (1295002, ''JCB3P'', ''MME'', ''JUGE PAPIER BANC'', ''Lea'', 1, ''RP;PR;'');
SET IDENTITY_INSERT ref.GreffierAssermente ON;
-- Id = l''identifiant V2, comme l''import et REF-002 (main) : la decision ecrite porte Id (EtapesInstanceV2), le controle relit IdV2.
INSERT INTO ref.GreffierAssermente (Id, IdV2, Abrege, Civilite, Nom, EstActif) VALUES (1295003, 1295003, ''GRB3'', ''MME'', ''GREFFIER BANC'', 1);
SET IDENTITY_INSERT ref.GreffierAssermente OFF;';

-- 2. LES TYPES D'ORDONNANCE, LEURS EDITIONS, LEURS MOTIFS -- les lignes de RIG_DEV (TYPE_DECISION, PARAMETRE_EDITION, CODE_CHEF, lues le 21/12/2026) :
--    OJC.DR (dernier ressort, accepte, sans redaction, piece ORDJC deposee par le JUGE, edition ORDO_JC1_DR, sans serie de minute) ; JCCREACCP
--    (premier ressort, edition ORDO_JC1, minute JGJC posee a la signature) ; les motifs 30J0 et DAC (texte de demande vide dans RIG_DEV).
EXEC sp_executesql N'
IF NOT EXISTS (SELECT 1 FROM jeu.TypeDecisionV2 WHERE R_TYPEDECISI_VALEUR = ''OJC.DR'')
    INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_PARAMETRE_EDITION, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_RESSORT,
        R_TYPEDECISI_ACCEPTE, R_TYPEDECISI_DECISION_AVEC_REDACTION, R_TYPEDECISI_AVEC_PIECE_NUMERISE, R_TYPEDECISI_NATURE_DOC_GED, R_TYPEDECISI_TYPE_DEPOSANT_GED,
        R_TYPEDECISI_DECISION_PUBLIQUE, R_TYPEDECISI_DEBAT_PUBLIC, R_TYPEDECISI_UTILISABLE_SAISIE) VALUES
        (''OJC.DR'', N''Ordo juge commissaire défaut réponse Dernier ressort'', ''ORDO_JC1_DR'', NULL, ''2'', 1, 0, 1, ''ORDJC'', ''JUGE'', 0, 0, 1);
IF NOT EXISTS (SELECT 1 FROM jeu.TypeDecisionV2 WHERE R_TYPEDECISI_VALEUR = ''JCCREACCP'')
    INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_PARAMETRE_EDITION, R_TYPEDECISI_NUM_REPERTOIRE, R_TYPEDECISI_RESSORT,
        R_TYPEDECISI_ACCEPTE, R_TYPEDECISI_DECISION_AVEC_REDACTION, R_TYPEDECISI_AVEC_PIECE_NUMERISE, R_TYPEDECISI_NATURE_DOC_GED, R_TYPEDECISI_TYPE_DEPOSANT_GED,
        R_TYPEDECISI_DECISION_PUBLIQUE, R_TYPEDECISI_DEBAT_PUBLIC, R_TYPEDECISI_UTILISABLE_SAISIE) VALUES
        (''JCCREACCP'', N''Ordo. JC admission créance acceptée premier ressort'', ''ORDO_JC1'', ''JGJC'', ''1'', 1, 0, 1, ''ORDJC'', ''JUGE'', 0, 0, 1);
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''ORDO_JC1'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE) VALUES
        (''ORDO_JC1'', ''ordonnance JC 1'', ''<PARAMETRES AGRAFAGE="0" CODE_ENTITE_SOURCE="DECI_JUDICIAIRE" CODE_PROCESSUS="EDIT_DJ" CODE_MAQUETTE="3801_ORDO_JC1" RECTO_VERSO="1" TYPE_GENERATION="FUSION_RIG" NOMBRE_EXEMPLAIRES="1" IMPRESSION="1" AFFICHER_AVANT_IMPRESSION="0" LIBELLE_DOCUMENT="ordonnance JC 1" TYPE_PAPIER="SECURISE" READ_ONLY="0" NE_PAS_GENERER="0" GROUPAGE_AUTOMATIQUE="0" NON_SUPPRESSIBLE="0" HAS_OBSERVATION="0" />'');
IF NOT EXISTS (SELECT 1 FROM v2.PARAMETRE_EDITION WHERE PRMED_CODE = ''ORDO_JC1_DR'')
    INSERT INTO v2.PARAMETRE_EDITION (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE) VALUES
        (''ORDO_JC1_DR'', N''ordonnance JC défaut réponse'', N''<PARAMETRES AFFICHER_AVANT_IMPRESSION="0" AGRAFAGE="0" CODE_ENTITE_SOURCE="DECI_JUDICIAIRE" CODE_MAQUETTE="3801_ORDO_JC1_DR" CODE_PROCESSUS="EDIT_DJ" GROUPAGE_AUTOMATIQUE="0" HAS_OBSERVATION="0" IMPRESSION="1" LIBELLE_DOCUMENT="Ordo JC adm. creance défaut rep" NE_PAS_GENERER="0" NOMBRE_EXEMPLAIRES="1" NON_SUPPRESSIBLE="0" READ_ONLY="0" RECTO_VERSO="1" TYPE_GENERATION="FUSION_RIG" TYPE_PAPIER="SECURISE" />'');
IF NOT EXISTS (SELECT 1 FROM jeu.TypeChefV2 WHERE R_CODECHEF_VALEUR = ''30J0'')
    INSERT INTO jeu.TypeChefV2 (R_CODECHEF_VALEUR, R_CODECHEF_LIBELLE_ECRAN, R_CODECHEF_TEXTE_DEMANDE) VALUES (''30J0'', ''Attendu que le mandataire judiciair'', NULL);
IF NOT EXISTS (SELECT 1 FROM jeu.TypeChefV2 WHERE R_CODECHEF_VALEUR = ''DAC'')
    INSERT INTO jeu.TypeChefV2 (R_CODECHEF_VALEUR, R_CODECHEF_LIBELLE_ECRAN, R_CODECHEF_TEXTE_DEMANDE) VALUES (''DAC'', N''Attendu que les intéressés Nous rap'', NULL);';

-- 3. DEUX PC, LEURS CONTESTATIONS ET LE CABINET DU JUGE-COMMISSAIRE, comme l'integration les laisse (constat (a) ; ContestationsCreancesV2) : une
--    instance KCC7 par creance transitoire, sa PC, son affaire, le creancier en demandeur (D) et le debiteur en defendeur (F), un appel au cabinet
--    (type CJ, code CJDIV, juge JCB3). Le cabinet 1295030 est passe (il y a 7 jours) : « À rendre » ; 1295031 est a venir : « Cabinet à venir ».
EXEC sp_executesql N'
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE) VALUES (1295010, ''L3PC0010'', ''DEBITEUR LOT B3''), (1295011, ''L3PC0011'', ''AUTRE DEBITEUR B3'');
INSERT INTO jeu.Affaire (Id, CreeLe, Libelle) VALUES
    (1295051, @aujourdhui, ''Contestation B3 41''), (1295052, @aujourdhui, ''Contestation B3 42''), (1295053, @aujourdhui, ''Contestation B3 43''),
    (1295054, @aujourdhui, ''Contestation B3 44''), (1295055, @aujourdhui, ''Contestation B3 45''), (1295056, @aujourdhui, ''Requete B3 46''),
    (1295057, @aujourdhui, ''Contestation B3 47''), (1295058, @aujourdhui, ''Contestation B3 48''), (1295059, @aujourdhui, ''Contestation B3 49'');
INSERT INTO v2.CREANCE_TRANSITOIRE (CRTRA_ID_CRTRA, CRTRA_DATE_CREATION, CRTRA_NUM_PC, CRTRA_NOM_CR, CRTRA_NOM_DEBITEUR, CRTRA_TOTAL_DECLARE, CRTRA_CREANCE_IS_CONTESTE, CRTRA_DEFAUT_REPONSE) VALUES
    (1295021, DATEADD(day, -40, @aujourdhui), ''L3PC0010'', ''CREANCIER UN B3'', ''DEBITEUR LOT B3'', 1200.00, 1, 0),
    (1295022, DATEADD(day, -40, @aujourdhui), ''L3PC0010'', ''CREANCIER DEUX B3'', ''DEBITEUR LOT B3'', 2500.00, 1, 0),
    (1295023, DATEADD(day, -40, @aujourdhui), ''L3PC0010'', ''CREANCIER TROIS B3'', ''DEBITEUR LOT B3'', 5000.00, 1, 0),
    (1295024, DATEADD(day, -40, @aujourdhui), ''L3PC0010'', ''CREANCIER QUATRE B3'', ''DEBITEUR LOT B3'', 800.00, 1, 0),
    (1295025, DATEADD(day, -40, @aujourdhui), ''L3PC0011'', ''CREANCIER CINQ B3'', ''AUTRE DEBITEUR B3'', 5000.01, 1, 0),
    (1295027, DATEADD(day, -40, @aujourdhui), ''L3PC0011'', ''CREANCIER SEPT B3'', ''AUTRE DEBITEUR B3'', 640.00, 1, 0),
    (1295028, DATEADD(day, -40, @aujourdhui), ''L3PC0011'', ''CREANCIER HUIT B3'', ''AUTRE DEBITEUR B3'', 300.00, 1, 0),
    (1295029, DATEADD(day, -40, @aujourdhui), ''L3PC0011'', ''CREANCIER NEUF B3'', ''AUTRE DEBITEUR B3'', 450.00, 1, 0);
-- Les cabinets du juge-commissaire dans pcol.Audience, leurs appels dans pcol.AppelAffaire (PCOL-001_audiences.sql : les tables v2 y sont passees,
-- main b1724ddf) ; le classement CCBER, le plus frequent des appels KCC7 enroles depuis 2025 sur RIG_DEV (1 680, lu le 22/12/2026). Leurs cles
-- sont IDENTITY depuis PCOL-002 : les numeros sont poses par IDENTITY_INSERT ; le type et le code du cabinet y sont des cles etrangeres vers
-- leurs listes, posees ici si le jeu ne les a pas (RIG_DEV, lus le 22/12/2026 : TYPE_AUD_CAB CJ « cabinet de juge », parametrage cabinet 1 ;
-- CODE_CABINET CJDIV « cabinet divers »).
IF NOT EXISTS (SELECT 1 FROM pcol.TypeAudience WHERE Code = ''CJ'')
    INSERT INTO pcol.TypeAudience (Code, Libelle, AParametrageCabinet) VALUES (''CJ'', ''cabinet de juge'', 1);
IF NOT EXISTS (SELECT 1 FROM pcol.Cabinet WHERE Code = ''CJDIV'')
    INSERT INTO pcol.Cabinet (Code, Libelle) VALUES (''CJDIV'', ''cabinet divers'');
SET IDENTITY_INSERT pcol.Audience ON;
INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, IdJuge, TypeAudience, Cabinet) VALUES
    (1295030, 0, DATEADD(day, -7, @aujourdhui), ''09:00'', 1295001, ''CJ'', ''CJDIV''),
    (1295031, 0, DATEADD(day, 14, @aujourdhui), ''09:00'', 1295001, ''CJ'', ''CJDIV'');
SET IDENTITY_INSERT pcol.Audience OFF;', N'@aujourdhui datetime', @aujourdhui;

-- 3 bis. LES NATURES (lot 5 du plan-2e5c5f29, 22/12/2026 : le filtre « Nature » de la liste, LecteurOrdonnancesJugeCommissaire.FiltresDe) : CEC,
--    que l'integration pose a une contestation, JCCREANR a un defaut de reponse (reglages ETCREA_NATURE_AFFAIRE_CONTEST et _DEFAUT_REPONSE,
--    ContestationsCreancesV2) ; leurs libelles de RIG_DEV (NATURE_AFFAIRE, lus le 22/12/2026). 49 est un defaut de reponse, les autres des contestations.
IF NOT EXISTS (SELECT 1 FROM jeu.NatureAffaireV2 WHERE R_NATUREAFFA_VALEUR = 'CEC')
    INSERT INTO jeu.NatureAffaireV2 (R_NATUREAFFA_VALEUR, R_NATUREAFFA_LIBELLE_ECRAN) VALUES ('CEC', N'JC : contestation sur état créances');
IF NOT EXISTS (SELECT 1 FROM jeu.NatureAffaireV2 WHERE R_NATUREAFFA_VALEUR = 'JCCREANR')
    INSERT INTO jeu.NatureAffaireV2 (R_NATUREAFFA_VALEUR, R_NATUREAFFA_LIBELLE_ECRAN) VALUES ('JCCREANR', N'JC : Non réponse à contestation de créance');

-- 4. LES INSTANCES. 41, 42, 43 : la serie rendue en une fois (bloc 5 des gestes) ; 44 : verrouillee par la MJUD EN COURS d'un collegue (1295090) --
--    refusee seule, en rouge (VerrouDemandeV2) ; 45 : cabinet a venir, premier ressort (5 000,01 EUR) -- rendue seule par un juge qui signe sur papier
--    (bloc 7) ; 46 : une requete au juge-commissaire SANS creance transitoire (refus « pas une contestation », jumeau 41) ; 47 : une contestation qui
--    a DEJA sa decision (refus « déjà sa décision », jumeau 41) ; 48 (cabinet passe) et 49 (cabinet a venir) restent a rendre : la liste relue
--    apres les gestes (Program.cs, 3i) les montre « À rendre » et « Cabinet à venir ».
EXEC sp_executesql N'
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NUM_REP_GENERAL, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_NATURE_AFFAIRE, INSTN_CODE_ACTE_PROCE,
    INSTN_DATE_ACTE, INSTN_DATE_SAISINE_GREFFE, INSTN_DATE_ENROLEMENT, INSTN_IP_EUROPEENNE, INSTN_TYPE_INSTANCE, INSTN_TOP_EXPERIAN, INSTN_ID_PRCLL,
    INSTN_ID_CRTRA, INSTN_ID_AFFRE) VALUES
    (1295041, ''L3JC00041'', ''2695300041'', ''CREANCIER UN B3'', ''KCC7'', ''CEC'', ''QRE'', DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), 0, ''JC'', 0, 1295010, 1295021, 1295051),
    (1295042, ''L3JC00042'', ''2695300042'', ''CREANCIER DEUX B3'', ''KCC7'', ''CEC'', ''QRE'', DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), 0, ''JC'', 0, 1295010, 1295022, 1295052),
    (1295043, ''L3JC00043'', ''2695300043'', ''CREANCIER TROIS B3'', ''KCC7'', ''CEC'', ''QRE'', DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), 0, ''JC'', 0, 1295010, 1295023, 1295053),
    (1295044, ''L3JC00044'', ''2695300044'', ''CREANCIER QUATRE B3'', ''KCC7'', ''CEC'', ''QRE'', DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), 0, ''JC'', 0, 1295010, 1295024, 1295054),
    (1295045, ''L3JC00045'', ''2695300045'', ''CREANCIER CINQ B3'', ''KCC7'', ''CEC'', ''QRE'', DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), 0, ''JC'', 0, 1295011, 1295025, 1295055),
    (1295046, ''L3JC00046'', ''2695300046'', ''REQUERANT SIX B3'', ''KCC7'', ''CEC'', ''QRE'', DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), 0, ''JC'', 0, 1295011, NULL, 1295056),
    (1295047, ''L3JC00047'', ''2695300047'', ''CREANCIER SEPT B3'', ''KCC7'', ''CEC'', ''QRE'', DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), 0, ''JC'', 0, 1295011, 1295027, 1295057),
    (1295048, ''L3JC00048'', ''2695300048'', ''CREANCIER HUIT B3'', ''KCC7'', ''CEC'', ''QRE'', DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), 0, ''JC'', 0, 1295011, 1295028, 1295058),
    (1295049, ''L3JC00049'', ''2695300049'', ''CREANCIER NEUF B3'', ''KCC7'', ''JCCREANR'', ''QRE'', DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), DATEADD(day, -40, @aujourdhui), 0, ''JC'', 0, 1295011, 1295029, 1295059);
INSERT INTO jeu.PartieNommeeV2 (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_QUALIF_PARTIE) VALUES
    (1295101, 1295041, 1, ''PM'', ''CREANCIER UN B3'', ''D''), (1295102, 1295041, 1, ''PM'', ''DEBITEUR LOT B3'', ''F''),
    (1295103, 1295042, 1, ''PM'', ''CREANCIER DEUX B3'', ''D''), (1295104, 1295042, 1, ''PM'', ''DEBITEUR LOT B3'', ''F''),
    (1295105, 1295043, 1, ''PM'', ''CREANCIER TROIS B3'', ''D''), (1295106, 1295043, 1, ''PM'', ''DEBITEUR LOT B3'', ''F''),
    (1295107, 1295044, 1, ''PM'', ''CREANCIER QUATRE B3'', ''D''), (1295108, 1295044, 1, ''PM'', ''DEBITEUR LOT B3'', ''F''),
    (1295109, 1295045, 1, ''PM'', ''CREANCIER CINQ B3'', ''D''), (1295110, 1295045, 1, ''PM'', ''AUTRE DEBITEUR B3'', ''F''),
    (1295111, 1295046, 1, ''PM'', ''REQUERANT SIX B3'', ''D''), (1295112, 1295046, 1, ''PM'', ''AUTRE DEBITEUR B3'', ''F''),
    (1295113, 1295047, 1, ''PM'', ''CREANCIER SEPT B3'', ''D''), (1295114, 1295047, 1, ''PM'', ''AUTRE DEBITEUR B3'', ''F''),
    (1295115, 1295048, 1, ''PM'', ''CREANCIER HUIT B3'', ''D''), (1295116, 1295048, 1, ''PM'', ''AUTRE DEBITEUR B3'', ''F''),
    (1295117, 1295049, 1, ''PM'', ''CREANCIER NEUF B3'', ''D''), (1295118, 1295049, 1, ''PM'', ''AUTRE DEBITEUR B3'', ''F'');
SET IDENTITY_INSERT pcol.AppelAffaire ON;
INSERT INTO pcol.AppelAffaire (Id, IdInstance, NumeroOrdre, IdAudience, TypeClassement) VALUES
    (1295201, 1295041, 1, 1295030, ''CCBER''), (1295202, 1295042, 1, 1295030, ''CCBER''), (1295203, 1295043, 1, 1295030, ''CCBER''), (1295204, 1295044, 1, 1295030, ''CCBER''),
    (1295205, 1295045, 1, 1295031, ''CCBER''), (1295206, 1295046, 1, 1295030, ''CCBER''), (1295207, 1295047, 1, 1295030, ''CCBER''), (1295208, 1295048, 1, 1295030, ''CCBER''),
    (1295209, 1295049, 1, 1295031, ''CCBER'');
SET IDENTITY_INSERT pcol.AppelAffaire OFF;
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE_PREVUE, DCJDC_DATE, DCJDC_TYPE_DECISION) VALUES
    (1295061, 1295047, 1, NULL, NULL, ''OJC.DR'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, IdAffaire, CreeLe, Nom, NomAgent) VALUES
    (1295090, ''D2695300090'', ''I'', ''MJUD'', 1, 1295054, @aujourdhui, ''CREANCIER QUATRE B3 # DEBITEUR LOT B3'', ''COLLEGUE B3'');
INSERT INTO jeu.DemandeObjet (IdObjet, IdDemande, Nature, Valeur) VALUES (1295091, 1295090, ''Instance'', ''1295044'');', N'@aujourdhui datetime', @aujourdhui;
