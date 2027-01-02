-- Jeu de LecteurSurveillanceIp (« Injonctions de payer », PROC_SURVIP), lot 8 du plan « RIG v3 100 % fonctionnel ».
-- Identifiants 18014xx (lot 8 : a partir de 1800000). Ce qui est retenu ou ecarte, et pourquoi : PROC_SURVIP.attendu. Les
-- instances de ce jeu sont des IP : elles entrent aussi a l'ecran « Suivi des preventions » (PROC_IPSUIVI.attendu).
-- Les tables V2 lues, aux types de RIG_DEV (sys.columns de la copie de dev, 26/11/2026), seulement les colonnes lues ; d'autres
-- jeux les creent deja en partie (PROC_MESIN.sql, PROC_MJUD.sql...) : les colonnes manquantes sont ajoutees, et les lignes
-- passent par sp_executesql (une colonne ajoutee ici n'existe pas encore quand SQL Server compile le lot).

EXEC sp_executesql N'
-- Les injonctions de payer (type IP ; 1801408 europeenne).
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_TYPE_INSTANCE, INSTN_IP_EUROPEENNE) VALUES
    (1801401, ''2026IP81401'', N''IP TITRE ALPHA'', ''IP'', 0), (1801402, ''2026IP81402'', N''IP TITRE APRES 2022'', ''IP'', 0),
    (1801403, ''2026IP81403'', N''IP NON AVENUE GAMMA'', ''IP'', 0), (1801404, ''2026IP81404'', N''IP CONSIGNEE'', ''IP'', 0),
    (1801405, ''2026IP81405'', N''IP CADUCITE EPSILON'', ''IP'', 0), (1801406, ''2026IP81406'', N''IP CERTIFICAT A VENIR'', ''IP'', 0),
    (1801407, ''2026IP81407'', N''IP CERTIFICAT ZETA'', ''IP'', 0), (1801408, ''2026IP81408'', N''IP EUROPEENNE'', ''IP'', 1),
    (1801409, ''2026IP81409'', N''IP SIGNIFICATION EXPIREE'', ''IP'', 0),
    -- 1801410 : un titre executoire que PROC_SURVIP.gestes ne traite pas (le banc veut une ligne a la fin, section 4).
    (1801410, ''2026IP81410'', N''IP TITRE OMEGA'', ''IP'', 0);

-- Les ordonnances : 1801401 rendue avant la loi du 1er mars 2022, 1801402 apres ; 1801403 il y a 60 jours.
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE) VALUES
    (1801451, 1801401, 1, ''20210601''), (1801452, 1801402, 1, ''20230601''), (1801453, 1801403, 1, DATEADD(DAY, -60, @aujourdhui));

-- Les parties de 1801401 (demandeur D, defendeur F) ; les autres IP s''affichent par leur nom courant. Ces deux parties entrent
-- aussi a l''ecran « Parties » (PROC_PARTIES lit toutes les parties) : PROC_PARTIES.attendu et .gestes les portent.
INSERT INTO jeu.PartieNommeeV2 (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_QUALIF_PARTIE) VALUES
    (1801461, 1801401, 1, ''PM'', N''CREANCIER ALPHA'', ''D''), (1801462, 1801401, 2, ''PM'', N''DEBITEUR BETA'', ''F'');

-- Les evenements. Un evenement FUTUR : ni survenu ni expire ; echu si sa date maxi, fixe ou mini est passee.
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_ID_INSTN, EVNPR_NUM_ORDRE, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_SURVENU,
    EVNPR_DELAI_EXPIRE, EVNPR_DATE_MAXI, EVNPR_DATE_FIXE, EVNPR_SIGNIF_A_PERSONNE) VALUES
    -- 1801401 : opposition attendue (IOIP), echue il y a 5 jours, ordonnance de 2021 : titre executoire, retenue ; signifiee
    (1801471, 1801401, 1, ''ISIGNI'', DATEADD(DAY, -40, @aujourdhui), 1, 0, NULL, NULL, 1),
    (1801472, 1801401, 2, ''IOIP'', NULL, 0, 0, DATEADD(DAY, -5, @aujourdhui), NULL, NULL),
    -- 1801402 : la meme, mais ordonnance de 2023 : ecartee (plus d''executoire apres la loi de 2022) -- jumeau 1801401
    (1801473, 1801402, 1, ''IOIP'', NULL, 0, 0, DATEADD(DAY, -5, @aujourdhui), NULL, NULL),
    -- 1801403 : signification attendue (ISIGNI) a date fixe passee : non avenue, retenue
    (1801474, 1801403, 1, ''ISIGNI'', NULL, 0, 0, NULL, DATEADD(DAY, -3, @aujourdhui), NULL),
    -- 1801404 : consignation attendue echue, mais une consignation est SURVENUE : ecartee (elle clot la caducite) -- jumeau 1801405
    (1801475, 1801404, 1, ''ICONSOIP'', NULL, 0, 0, DATEADD(DAY, -1, @aujourdhui), NULL, NULL),
    (1801476, 1801404, 2, ''ICONSOIP'', DATEADD(DAY, -2, @aujourdhui), 1, 0, NULL, NULL, NULL),
    -- 1801405 : consignation attendue echue il y a 2 jours : caducite, retenue
    (1801477, 1801405, 1, ''IPCONSOPOS'', NULL, 0, 0, DATEADD(DAY, -2, @aujourdhui), NULL, NULL),
    -- 1801406 : certificat attendu dans 3 jours : ecarte (pas echu) -- jumeau 1801407
    (1801478, 1801406, 1, ''IPCERTNOPP'', NULL, 0, 0, DATEADD(DAY, 3, @aujourdhui), NULL, NULL),
    -- 1801407 : certificat attendu echu il y a 4 jours : retenu
    (1801479, 1801407, 1, ''IPCERTNOPP'', NULL, 0, 0, DATEADD(DAY, -4, @aujourdhui), NULL, NULL),
    -- 1801408 : IP europeenne, opposition echue : ecartee (INSTN_IP_EUROPEENNE)
    (1801480, 1801408, 1, ''IOIP'', NULL, 0, 0, DATEADD(DAY, -5, @aujourdhui), NULL, NULL),
    -- 1801409 : signification attendue mais deja EXPIREE : ecartee (EVNPR_DELAI_EXPIRE) -- jumeau 1801403
    (1801481, 1801409, 1, ''ISIGNI'', NULL, 0, 1, DATEADD(DAY, -3, @aujourdhui), NULL, NULL),
    -- 1801410 : opposition attendue echue il y a 7 jours, sans decision : titre executoire, retenue (jamais traitee)
    (1801482, 1801410, 1, ''IOIP'', NULL, 0, 0, DATEADD(DAY, -7, @aujourdhui), NULL, NULL);
',
    N'@aujourdhui datetime', @aujourdhui;

-- LE TRAITEMENT (EcrivainSurveillanceIp, « Appliquer les traitements », lot 8, 27/11/2026) : ce qu'il lit et ecrit en plus, aux types
-- de RIG_DEV (SQL-DEV\DEV, lu le 27/11/2026). Les tables deja creees par un jeu plus tot dans l'ordre le sont ici A L'IDENTIQUE
-- (CODE_AFFAIRE et DOSSIER_DEMANDE de PROC_IPE.sql, PARAMETRE_EDITION de PROC_DBE_INJ.sql) : leur IF OBJECT_ID les saute.

-- Les compteurs : le role des oppositions JROP (structure « ALC », lettre OP, chrono sur 5 -- celle de JRO18, PROC_DBE_INJ.sql), le
-- dossier judiciaire JRDSJ (« AC », chrono sur 6 comme JGAFF), JGAFF et DMD aux definitions de PROC_IPE.sql.
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'JROP')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('JROP', YEAR(@aujourdhui), 'ALC', 4, 'OP', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'JRDSJ')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES ('JRDSJ', YEAR(@aujourdhui), 'AC', 4, 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'JGAFF')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, TailleChrono, Debut) VALUES ('JGAFF', YEAR(@aujourdhui), 'AC', 4, 6, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'DMD')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('DMD', YEAR(@aujourdhui), 'LAQC', 2, 'D', 5, 1);
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'ARRD') INSERT INTO num.Compteur (Type, Annee, Jour, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('ARRD', YEAR(GETDATE()), DATEPART(dayofyear, GETDATE()), 'LAQC', 2, 'A', 5, 1);

-- Le reglage de RIG_DEV : la non avenue sans enrolement d'OP cree IPCNAV (IP_NONAVENUE_EVT_SI_PAS_ENROLER_OP) ; la caducite n'a pas
-- de reglage (NULL dans RIG_DEV) : elle enrole une OP IPCADSO.
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = 'IP_NONAVENUE_EVT_SI_PAS_ENROLER_OP')
    INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES ('IP_NONAVENUE_EVT_SI_PAS_ENROLER_OP', 'Non avenue sans OP (banc lot 8)', 'IPCNAV');

EXEC sp_executesql N'
-- Les codes d''evenement de RIG_DEV (CODE_EVE_PRO, R_CODEEVEPRO_CODE_EVE_PRO_EXPIRE lu le 27/11/2026) : IOIP expire en IPEXECUT,
-- ISIGNI en IPNAV, ICONSOIP et IPCONSOPOS en IPCAD ; IPOPOS et IPSIGNIF n''ont pas de code « expire ».
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO, R_CODEEVEPRO_CODE_EVE_PRO_EXPIRE)
SELECT v.c, v.l, ''I'', v.e FROM (VALUES
    (''IOIP'', ''Opposition attendue'', ''IPEXECUT''), (''IPOPOS'', ''Opposition attendue (2022)'', NULL),
    (''ISIGNI'', ''Signification attendue'', ''IPNAV''), (''IPSIGNIF'', ''Signification (2022)'', NULL),
    (''ICONSOIP'', ''Consignation attendue'', ''IPCAD''), (''IPCONSOPOS'', ''Consignation (2022)'', ''IPCAD''),
    (''IPCERTNOPP'', ''Certificat de non-opposition'', NULL), (''IPEXECUT'', ''Executoire'', NULL), (''IPEXECUTLR'', ''Executoire LRAR'', NULL),
    (''IPEXECUTR'', ''Executoire LR'', NULL), (''IPNAV'', ''Non avenue'', NULL), (''IPCAD'', ''Caducite'', NULL),
    (''IPCNAV'', ''Non avenue sans OP'', NULL), (''IPCNAVLR'', ''Non avenue sans OP LRAR'', NULL), (''IPCNAVR'', ''Non avenue sans OP LR'', NULL),
    (''IPDESIN'', ''Desistement'', NULL)) AS v (c, l, e)
WHERE NOT EXISTS (SELECT 1 FROM jeu.TypeEvenementV2 AS x WHERE x.R_CODEEVEPRO_VALEUR = v.c);
-- Les codes affaire de l''OP (RIG_DEV) : JROP, RP, repertoire, acte SO, nature OPCAD / OPNAV, 0A, decision IPCAD / IPNAV ; IPNAVSO cree
-- OPPIECES (ici sans effet : la non avenue du jeu suit le reglage).
INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE,
    R_CODEAFFAIR_NUM_REPERTOIRE, R_CODEAFFAIR_NAT_AFF_PART, R_CODEAFFAIR_CODE_EVE_PRO_CREA, R_CODEAFFAIR_CODE_ACTE_PRO, R_CODEAFFAIR_NATURE_AFF,
    R_CODEAFFAIR_TYPE_DECISION) VALUES
    (''IPCADSO'', ''Opposition caducite'', ''JROP'', ''RP'', 1, ''0A'', NULL, ''SO'', ''OPCAD'', ''IPCAD''),
    (''IPNAVSO'', ''Opposition non avenue'', ''JROP'', ''RP'', 1, ''0A'', ''OPPIECES'', ''SO'', ''OPNAV'', ''IPNAV'');
INSERT INTO jeu.TypeDecisionV2 (R_TYPEDECISI_VALEUR, R_TYPEDECISI_LIBELLE_ECRAN, R_TYPEDECISI_ACCEPTE, R_TYPEDECISI_PARAMETRE_EDITION) VALUES
    (''IPCAD'', ''Ordonnance de caducite'', 1, ''OP_IP_CAD''), (''IPNAV'', ''Ordonnance de non avenue'', 1, ''OP_IP_NAV'');
INSERT INTO jeu.ParametreEditionV2 (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION) VALUES (''OP_IP_CAD'', ''Ordonnance de caducite'', ''FUSION_RIG'');
-- Le juge du traitement : abrege JIP18, statut J18 « Juge » (code a 3 caracteres, comme STATUT dans RIG v2) (le demandeur de l''OP) ; JSS18 n''a pas de statut ; JIN18 est inactif.
INSERT INTO ref.Statut (Code, Libelle) VALUES (''J18'', ''Juge'');
INSERT INTO jeu.JugeV2 (JUG_ID_JUG, JUG_CIVILITE, JUG_NOM, JUG_PRENOM, JUG_ABREGE, JUG_ACTIF, JUG_STATUT) VALUES
    (1801701, ''MR'', ''JUGEIP'', ''Paul'', ''JIP18'', 1, ''J18''), (1801702, ''MME'', ''JUGESANS'', ''Ana'', ''JSS18'', 1, NULL),
    (1801703, ''MR'', ''JUGEOFF'', ''Leo'', ''JIN18'', 0, ''J18'');
-- Lot 9 (plan-0b5d53ce) : JIP18 signe en demat les IP et les oppositions (JUG_SIGNATURE_DEMAT_TYPE_INSTANCES) : l''ordonnance d''une IP preparee ou d''une OP n''est pas imprimee (OPE_PREP_DECISION.cs:483-485, Instance.cs:3517-3519).
UPDATE jeu.JugeV2 SET JUG_SIGNATURE_DEMAT_TYPE_INSTANCES = ''IP;RP'' WHERE JUG_ABREGE = ''JIP18'';
-- Les numeros source des echeances (EVNPR_NUMERO_SOURCE) : l''evenement survenu cree depuis un expire les porte en EP_LIE.
UPDATE jeu.EvenementV2 SET EVNPR_NUMERO_SOURCE = ''SRC-'' + CAST(EVNPR_ID_EVNPR AS varchar(10)) WHERE EVNPR_ID_EVNPR BETWEEN 1801471 AND 1801481;
',
    N'@aujourdhui datetime', @aujourdhui;

-- LES EDITIONS DES EVENEMENTS (EditionsEvenement.cs, lot 8, 27/11/2026 ; controle final : OPE_TRAITEMENTS.cs:822-835 les cree).
-- Les maquettes CEP_EDITION de RIG_DEV (lues le 27/11/2026) : IPEXECUTLR -> IP_ENVOI_EXECUT, destinataire « AVD,LRAR » (l'avocat
-- du demandeur, sinon le demandeur, en LRAR) ; ses parametres d'edition et celui de l'imprime JLRAR, a la liste de RIG_DEV.
-- Trois maquettes du banc de plus, chacune pour une regle : une condition que la V3 n'evalue pas (« +TF701 », tranches de salaries
-- d'une PC : nommee, rien n'est cree) ; une maquette de type « M » (mesure : jamais pour une instance) ; IPCAD -> une note « DI »
-- (le document interne) ; et IPCERTNOPP -> un parametre SANS liste (GetAllEditions n'edite rien). Les parties de 1801401 recoivent
-- un numero source (PART_D / PART_AV.. : RecupDestEditLot2FROMInstance ne prend qu'une partie qui en a un).
IF COL_LENGTH('v2.CEP_EDITION', 'CEPED_CONDITION') IS NULL ALTER TABLE v2.CEP_EDITION ADD CEPED_CONDITION varchar(max) NULL;
IF COL_LENGTH('v2.CEP_EDITION', 'CEPED_AUTRE_PARAMETRE') IS NULL ALTER TABLE v2.CEP_EDITION ADD CEPED_AUTRE_PARAMETRE varchar(max) NULL;
-- Le bloc adresse du destinataire (varchar(max) dans RIG_DEV, lu le 27/11/2026).
EXEC sp_executesql N'
UPDATE jeu.PartieNommeeV2 SET PRT_NUMERO_SOURCE = ''PRT-'' + CAST(PRT_ID_PRT AS varchar(10)) WHERE PRT_ID_PRT IN (1801461, 1801462);
INSERT INTO jeu.ParametreEditionV2 (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION, PRMED_LISTE) VALUES
    (''IP_ENVOI_EXECUT'', N''IP envoi exécutoire'', ''FUSION_RIG'', N''<PARAMETRES NON_SUPPRESSIBLE="0"  NE_PAS_GENERER="0" AGRAFAGE="0" READ_ONLY="0" LIBELLE_DOCUMENT="IP envoi exécutoire" AFFICHER_AVANT_IMPRESSION="0" IMPRESSION="1" NOMBRE_EXEMPLAIRES="1" TYPE_GENERATION="FUSION_RIG" RECTO_VERSO="1" CODE_DOCUMENT="NOTIF" CODE_MAQUETTE="LOT2_IP_ENVOI_EXECUT" CODE_PROCESSUS="EDIT_EPI" CODE_ENTITE_SOURCE="EVT_PROC" />''),
    (''JLRAR'', N''Imprimé LRAR La Poste'', ''FUSION_RIG'', N''<PARAMETRES NUMLRAR="" CODE_PROCESSUS="EDIT_LRAR" CODE_ENTITE_SOURCE="EVT_PROC" CODE_MAQUETTE="3801_JLRAR" TYPE_PAPIER="LRAR" LOT="LRAR_USER" AGRAFAGE="0" RECTO_VERSO="0" TYPE_GENERATION="FUSION_RIG" NOMBRE_EXEMPLAIRES="1" IMPRESSION="1" AFFICHER_AVANT_IMPRESSION="0" LIBELLE_DOCUMENT="Imprimé LRAR La Poste" READ_ONLY="0" NE_PAS_GENERER="0" GROUPAGE_AUTOMATIQUE="0" NON_SUPPRESSIBLE="0" />''),
    (''IP_NOTE_CAD18'', N''Note de caducite'', ''FUSION_RIG'', N''<PARAMETRES CODE_ENTITE_SOURCE="EVT_PROC" LIBELLE_DOCUMENT="Note de caducite" TYPE_GENERATION="FUSION_RIG" CODE_PROCESSUS="EDIT_EPI" />''),
    (''IP_SANS_LISTE18'', N''Certificat sans liste'', ''FUSION_RIG'', N'''');
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI, CEPED_CONDITION) VALUES
    (1801491, ''IPEXECUTLR'', ''I'', ''IP_ENVOI_EXECUT'', ''AVD,LRAR'', NULL),
    (1801492, ''IPEXECUTLR'', ''I'', ''IP_ENVOI_EXECUT'', ''AVF'', ''+TF701''),
    (1801493, ''IPEXECUTLR'', ''M'', ''IP_ENVOI_EXECUT'', ''AVD'', NULL),
    (1801494, ''IPCAD'', ''I'', ''IP_NOTE_CAD18'', ''DI'', NULL),
    (1801495, ''IPCERTNOPP'', ''I'', ''IP_SANS_LISTE18'', ''AVD'', NULL);';

-- LES REFERENCES DU SUIVI DES PREVENTIONS (PROC_IPSUIVI.gestes : provision et 2e executoire ; EcrivainSuiviIp, controle final du
-- lot 8, 27/11/2026) -- ici parce que ce jeu passe apres PROC_IPSUIVI.sql et pose deja les tables communes. A la ligne de RIG_DEV (lue
-- le 27/11/2026) : le code affaire TIP1 de l'instance au fond (serie JRCT, type d'instance « 07 », repertoire, nature particuliere
-- 1B, acte LOI, evenement de creation NOIP, nature 59X) ; NOIP -> IP_CONV_DE_OPPO (« D,LRAR » : la convocation du demandeur) et
-- IPEXECU2 -> IP_2ND_EXECUT (« AVD »), a leurs listes de RIG_DEV. La serie JRCT du banc : « ALC », lettre J, chrono sur 5, debut
-- 81901 (un role lisible, a cote des IP du jeu). Le type de voie BD18 « Boulevard » sert au bloc adresse des editions.
IF NOT EXISTS (SELECT 1 FROM num.Compteur WHERE Type = 'JRCT')
    INSERT INTO num.Compteur (Type, Annee, Structure, CodageAnnee, Lettre, TailleChrono, Debut) VALUES ('JRCT', YEAR(@aujourdhui), 'ALC', 4, 'J', 5, 81901);
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_TYPE_EVE_PRO)
SELECT v.c, v.l, v.t FROM (VALUES (''NOIP'', ''Creation opposition IP'', ''N''), (''IPEXECU2'', ''Second executoire'', ''I''),
    (''IPEXECU2LR'', ''Second executoire LRAR'', ''I'')) AS v (c, l, t)
WHERE NOT EXISTS (SELECT 1 FROM jeu.TypeEvenementV2 AS x WHERE x.R_CODEEVEPRO_VALEUR = v.c);
INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE,
    R_CODEAFFAIR_NUM_REPERTOIRE, R_CODEAFFAIR_NAT_AFF_PART, R_CODEAFFAIR_CODE_EVE_PRO_CREA, R_CODEAFFAIR_CODE_ACTE_PRO, R_CODEAFFAIR_NATURE_AFF)
VALUES (''TIP1'', ''Opposition a injonction de payer'', ''JRCT'', ''07'', 1, ''1B'', ''NOIP'', ''LOI'', ''59X'');
INSERT INTO jeu.ParametreEditionV2 (PRMED_CODE, PRMED_LIBELLE, PRMED_TYPE_GENERATION, PRMED_LISTE) VALUES
    (''IP_CONV_DE_OPPO'', N''Convo dem. suite à opposition'', ''FUSION_RIG'', N''<PARAMETRES NON_SUPPRESSIBLE="0" NE_PAS_GENERER="0" AGRAFAGE="0" READ_ONLY="0" LIBELLE_DOCUMENT="Convo dem. suite à opposition" AFFICHER_AVANT_IMPRESSION="0" IMPRESSION="1" NOMBRE_EXEMPLAIRES="2" TYPE_GENERATION="FUSION_RIG" RECTO_VERSO="1" CODE_MAQUETTE="LOT2_IP_CONV_DE_OPPO" CODE_PROCESSUS="EDIT_EPI" CODE_ENTITE_SOURCE="EVT_PROC" GROUPAGE_AUTOMATIQUE="1" />''),
    (''IP_2ND_EXECUT'', N''IP envoi 2nd exécutoire'', ''FUSION_RIG'', N''<PARAMETRES NON_SUPPRESSIBLE="0" NE_PAS_GENERER="0" AGRAFAGE="0" READ_ONLY="0" LIBELLE_DOCUMENT="IP envoi 2nd exécutoire" AFFICHER_AVANT_IMPRESSION="0" IMPRESSION="1" NOMBRE_EXEMPLAIRES="1" TYPE_GENERATION="FUSION_RIG" RECTO_VERSO="1" CODE_DOCUMENT="NOTIF" CODE_MAQUETTE="LOT2_IP_2ND_EXECUT" CODE_PROCESSUS="EDIT_EPI" CODE_ENTITE_SOURCE="EVT_PROC" GROUPAGE_AUTOMATIQUE="1" HAS_OBSERVATION="0" />'');
INSERT INTO v2.CEP_EDITION (CEPED_ID_CEPED, CEPED_CODE_EVE_PRO, CEPED_TYPE_EP, CEPED_CODE_EDITION, CEPED_DESTI_MODE_ENVOI, CEPED_CONDITION) VALUES
    (1801996, ''NOIP'', ''I'', ''IP_CONV_DE_OPPO'', ''D,LRAR'', NULL), (1801997, ''IPEXECU2'', ''I'', ''IP_2ND_EXECUT'', ''AVD'', NULL);
INSERT INTO ref.TypeVoie (Code, Libelle) SELECT ''BD18'', ''Boulevard'' WHERE NOT EXISTS (SELECT 1 FROM ref.TypeVoie WHERE Code = ''BD18'');';

-- L'APPEL A L'AUDIENCE DE L'INSTANCE AU FOND (PROC_IPSUIVI.gestes, blocs 16a a 17 ; EcrivainSuiviIp.AppelAuFondAsync, controle final
-- du lot 8, 27/11/2026) : le type de classement de TIP1, « ANL » (affaires nouvelles), a la ligne de RIG_DEV ; un second type TC18
-- pour la saisie ; les audiences (AUDNC_AUDIENCE = 1) : 1802001 seule le 16/02/2099 ; 1802002 et 1802003 le 17/02/2099, chambres
-- CH18A et CH18B ; 1802004 le 16/02/2001, passee ; aucune le 18/02/2099. Dates fixes : les valeurs saisies d'un .gestes sont
-- litterales. fix-ok: mesure le 27/11/2026 -- l'enrolement au fond ne creait pas l'appel que RIG v2 rend obligatoire
-- (OPE_IPSUIVI.cs:3211-3225, OPE_APP_AFFAIRE.cs:324-337) ; RIG_DEV : 161 instances TIP1 enrolees depuis 2024, 161 avec appel n° 1.
EXEC sp_executesql N'
UPDATE jeu.TypeAffaireV2 SET R_CODEAFFAIR_TYPE_CLASSEMENT = ''ANL'' WHERE R_CODEAFFAIR_VALEUR = ''TIP1'';
INSERT INTO jeu.TypeClassementV2 (R_TYPECLASSE_VALEUR, R_TYPECLASSE_LIBELLE_ECRAN, R_TYPECLASSE_PRONONCE)
SELECT v.c, v.l, 0 FROM (VALUES (''ANL'', ''affaires nouvelles''), (''TC18'', ''Classement IP du banc'')) AS v (c, l)
WHERE NOT EXISTS (SELECT 1 FROM jeu.TypeClassementV2 AS x WHERE x.R_TYPECLASSE_VALEUR = v.c);
INSERT INTO pcol.Chambre (Code, Libelle, AComposition) VALUES
    (''CH18A'', ''Contentieux IP du banc'', 0), (''CH18B'', ''Seconde chambre IP du banc'', 0);
SET IDENTITY_INSERT pcol.Audience ON; INSERT INTO pcol.Audience (Id, EstAudience, DateAudience, Heure, Chambre, TypeAudience) VALUES
    (1802001, 1, ''20990216'', ''09:00'', ''CH18A'', ''AUD''), (1802002, 1, ''20990217'', ''09:00'', ''CH18A'', ''AUD''),
    (1802003, 1, ''20990217'', ''14:00'', ''CH18B'', ''AUD''), (1802004, 1, ''20010216'', ''09:00'', ''CH18A'', ''AUD''); SET IDENTITY_INSERT pcol.Audience OFF;';

-- Lot 9 (plan-0b5d53ce, 03/12/2026) : les PIECES SCANNEES du suivi des IP (EcrivainSuiviIp.DocumentScanneAsync), ici parce que
-- DOCUMENT_OCERISE, ses tags et VIDIGED_INDEX_TMP_OCR sont crees par Retires/PROC_NUM.sql (trie apres PROC_IPSUIVI.sql). 1801995 :
-- un PDF marque pour le traitement differe (tag OCR_DIFFERE « 1 », comme les 467 de RIG_DEV) -- rattache au bloc 23 ; 1801996 : un PDF
-- sans ce tag -- RIG v2 l'archiverait aussitot dans VidiGED par son service, la V3 le pose dans la meme file marque sans OCR (bloc 23b,
-- l'opposition de 1801704). Les colonnes de la file d'attente de RIG_DEV.
IF COL_LENGTH('v2.VIDIGED_INDEX_TMP_OCR', 'VITOC_NUM_SOURCE_EVENEMENT') IS NULL ALTER TABLE v2.VIDIGED_INDEX_TMP_OCR ADD VITOC_NUM_SOURCE_EVENEMENT varchar(50) NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX_TMP_OCR', 'VITOC_PAGES_BLANCHES') IS NULL ALTER TABLE v2.VIDIGED_INDEX_TMP_OCR ADD VITOC_PAGES_BLANCHES bit NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX_TMP_OCR', 'VITOC_IENTITE_KEY') IS NULL ALTER TABLE v2.VIDIGED_INDEX_TMP_OCR ADD VITOC_IENTITE_KEY varchar(255) NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX_TMP_OCR', 'VITOC_COMMENTAIRE') IS NULL ALTER TABLE v2.VIDIGED_INDEX_TMP_OCR ADD VITOC_COMMENTAIRE varchar(1000) NULL;
EXEC sp_executesql N'
INSERT INTO v2.DOCUMENT_OCERISE (DOCOC_ID_DOCOC, DOCOC_NOM_FICHIER, DOCOC_DATE_CREATION, DOCOC_NB_PAGES, DOCOC_TAILLE, DOCOC_FICHIER) VALUES
    (1801995, ''signification du banc.pdf'', ''20990115 10:30:00'', 1, 9, 0x255044462D312E340A),
    (1801996, ''signification sans OCR.pdf'', ''20990115 10:31:00'', 1, 9, 0x255044462D312E340A);
INSERT INTO v2.DOCUMENT_OCERISE_TAGS (DOCOT_ID_DOCOT, DOCOT_ID_DOCOC, DOCOT_DONNEES_OCERISEES, DOCOT_NUM_PAGE, DOCOT_TYPE) VALUES
    (1801997, 1801995, ''1'', NULL, ''OCR_DIFFERE'');';

-- Lot 9 (plan-0b5d53ce, 03/12/2026) : les ORDONNANCES NUMERISEES (la ligne v2.VIDIGED_INDEX de la premiere decision de l'IP,
-- VGIDX_ID_DCJDC : djIP.VidigedIndex de TrtTitreExecu ; la table vient de PROC_ORDOSIGN.sql, trie avant celui-ci), reeditees en TITRE
-- EXECUTOIRE par le lot 20 (TitreExecutoireV2 : le PDF relu dans VidiGED, la formule et le sceau, la GED). Le GUID VidiGED, les pages
-- et la place du datamatrix aux colonnes de RIG_DEV (sys.columns de SQL-DEV\DEV, lu le 04/12/2026) ; leurs documents sont dans la base
-- VidiGED du banc (Program.cs, avant les gestes) :
--   1801997 (1801401, decision 1801451) : un PDF, datamatrix a 560 sur 842 -- titre en GED (PROC_SURVIP.gestes, bloc 5) ;
--   1801998 (1801410, decision 1801460) : une image TIFF -- RIG v2 ne sait pas la passer en PDF : refus (bloc 9), la ligne reste ;
--   1801999 (1801704, decision 1801754) : un PDF a l'echelle d'un scan, datamatrix a 3170 sur 3508 (comme RIG_DEV 236421 : 2481 sur
--     3497) -- la place manque, la page est reduite (PROC_IPSUIVI.gestes, bloc 29b). Jumeau sans ordonnance numerisee : 1801904 (bloc 30).
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_GUID_DOCUMENT') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_GUID_DOCUMENT uniqueidentifier NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_LIBELLE') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_LIBELLE varchar(200) NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_NB_PAGES') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_NB_PAGES int NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_NUMERO_DERNIERE_PAGE_ORDO') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_NUMERO_DERNIERE_PAGE_ORDO int NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_HAUTEUR_DOCUMENT') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_HAUTEUR_DOCUMENT int NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_POSITION_DATAMATRIX_FIN') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_POSITION_DATAMATRIX_FIN int NULL;
-- Le sceau du greffe (TYPE_SCEAU_TITRE_EXECUTOIRE_IP, « SCEAU_SEUL » par defaut ; RIG_DEV : SCEAU_SEUL, 24 x 24 mm, rogne 0, son document
-- « sceau.png » en ZIP dans GED_RIG) ; ELEMENT_FUSION et GED_RIG viennent de Retires/PROC_SCEAU.sql (joue avant). Le rangement du titre tel
-- quel (ORDOSIGN_EDITION_TITRE_EXECUTOIRE_IP = 1, la valeur de RIG_DEV) et le papier securise (IP_EXECUTOIRE_PAPIER_SECURISE = 1, comme
-- les titres de RIG_DEV 3108582 et 4215024), au PARAMETRAGE repris dans soc.Reglage.
INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES
    ('ORDOSIGN_EDITION_TITRE_EXECUTOIRE_IP', 'Rangement du titre executoire IP', '1'),
    ('IP_EXECUTOIRE_PAPIER_SECURISE', 'Executoire IP sur papier securise', '1');
EXEC sp_executesql N'
INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_FICHIER, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE, GDRG_NOM_FICHIER) VALUES
    (''L20-SCEAU-01'', ''png'', 0x504B03041400000008003B24845D983BC1E200050000110500000900000073636561752E706E6775546B50130710BEBB3C0912428C98628A07C61246A2A28258140F924CC2A321802DA288D14114212582554C5BB8581CC44709F80011316A001154840689851A301DA0804A282F05AB212A389544846114303DB4D37FFDB1DFCEEECE7EDFEEFED81C8958E84071A10000E0102CE24762BE75CEC8440CAF6FBE510200F8FE607EE0A6F447AF87BA6483C83CBCE46B53486495BF36942C2D3EB0EE9E10F9AB8B3A75CEF85CAC702D3D1D19E289C177939396E997A7B2F93D0ABC95C3544720C015352A08048F1F6E068F43380681C8A1503633986ACE4A24428E5CD60302E533804025B1A57899B364D30431CF9EED8B88BA7711B389ED34AAC3990A975EFEBAF698EE35A163459A4085DABBE8F2E2A24B4E8A2B60739FC7D2FDB3C69B4E3B42632C782FE90646956432AAB0F9CFBEC61F875CD53E41EEF52D99D581EED59570DD6E48884832C6286D232ADF27BCE48E2A97D604E6FDEB692BC8E6DC2451C750093ADCF33665F4A746276ABCF1D0DAF0FDD3F74C7D4D85777ACF88E82D2F7B6D8D174ABE5F9AAF214C8F3D98657D032636BDF1E28ABCE854D1B812BD353F844BF38395ECF408A9D91C4DC25345B0921768D492FD6AF20C38258E2EA216AF67A9D863B5A201F9845B4EB1BBFC2A9F1D81888BA35EBD08D91AFA47E9D9D18819546BD056612520FF447CCF84E8EECB3D33C1A3A319B9413B15C0CE6385AE68A1FB40EAD680FBB28CAACEFD6C14805A2BD63F03F0F912385C2E4B2772615278D9EB4AF62265836EE10DC07B03E02D087344C2F296C3E18132454CD8525A378E166598000C8C3642CDAC0FFEF5FC341F2CA7CAF2348D536848C0859BEDCB90D8045D03646080781AF20A4D4ECF7284D396D79A2C1B4B9A1F51CC273FB80ED562CA47A71D91C1EC7868609C1C81045978B17160CD9B55F6340498EB8B1BBC1DD004193C623EE139C4B711D8EDAF6A6DF7FA540740F3F545BA4E128CFA01A00124C318E3FF8109301CBCF5C3C2F683B7E65A371642F1DC9FC9701919AEE81EEEB7184150333E37FB47DEF50A86AA418BDB790CC89FB13B1B5E03BCB173C628526DDCA8311E50D160932FFE3839A6BF9C5610836A62E37E87122FBAA31D85AE9901587EDFA1E7D81205D13AA4A8BCF500DC55107D4AB9C626901152535358435730D5B26C4FE8E8689E8366DFB16442EA92BBD1693E02ECD4614E48586E002CCBDC761E2D7E428ABE48B7B383E5731B4C8929F99F2365C3E9DC07891EBDF57946E5E0C83B32EB3FAAAEF2FA445E2914ACDFE7D592B57641E9B7D7F8F0EDF7FE74A1919198093E88372795B7788433E97E91535BAAF68A1472BE38173FA0D27B5F9E52E941A1D51D6EEBAC85C86CB91EB463C92756EC7D3C6D8B5C5D8987B088153BF8D81EBF2BCE37789A44F77B5ADD6FBBB88C293FB1DD9A234839B26AC354085C91B9A0EEEEF3C4BD2FB48E75A26D3375E52CF17DDD7BDD8ED1E1DA7705199E03BD1B0FD5B81D357CA135EB4C3D34AE52B3DDB92CA1DEF49BF5A434F27CF1074B8A257313729BA748DBB66A0B3E9E2791E8DDAA9BA4132EF98FCA1DB72C61096D770242B61FF10C9B655C934E5A857AA8D7BFF1575B4EAE66327424A8CFE35912FA644F56C24876D143C6C92E9C8391AD4B3A5BD6F619E3ABD31545FD0F1D1C652A3776A50B77B52419D05DFDA5D3FA8238D070402BAD4DFEF26F898825474D008E4162AAFC9E4AD4E82504E435414720C23C02854971E630BC249C9E1302E1829508678F546245D4FFFE28FB570BAB3B386FD399632ED8AB03820562FE8D20E9E17F00504B010214001400000008003B24845D983BC1E2000500001105000009000000000000000000000080010000000073636561752E706E67504B0506000000000100010037000000270500000000, ''banc'', ''20261204'', ''sceau.png'');
INSERT INTO v2.ELEMENT_FUSION (ELMFS_ID_ELMFS, ELMFS_REFERENCE, ELMFS_NUM_DOCUMENT, ELMFS_HAUTEUR_MAX_MM, ELMFS_LARGEUR_MAX_MM, ELMFS_ROGNER_MM,
    ELMFS_VERSION, ELMFS_PAR_DEFAUT) VALUES (1801990, ''SCEAU_SEUL'', ''L20-SCEAU-01'', 24, 24, 0, '' '', 1);
INSERT INTO jeu.DecisionV2 (DCJDC_ID_DCJDC, DCJDC_ID_INSTN, DCJDC_NUM_ORDRE, DCJDC_DATE) VALUES (1801460, 1801410, 1, ''20210601'');
INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_ID_DCJDC, VGIDX_NATURE_DOC, VGIDX_GUID_DOCUMENT, VGIDX_LIBELLE, VGIDX_NB_PAGES,
    VGIDX_NUMERO_DERNIERE_PAGE_ORDO, VGIDX_HAUTEUR_DOCUMENT, VGIDX_POSITION_DATAMATRIX_FIN) VALUES
    (1801997, 1801451, ''ORDONNANCE'', ''B20A0000-0000-4000-8000-000001801997'', ''2026IP81401-IP-PRÉSIDENT-01/06/2021 09:00:00'', 2, 1, 842, 560),
    (1801998, 1801460, ''ORDONNANCE'', ''B20A0000-0000-4000-8000-000001801998'', ''2026IP81410-IP-PRÉSIDENT-01/06/2021 09:00:00'', 2, 1, 842, 560),
    (1801999, 1801754, ''ORDONNANCE'', ''B20A0000-0000-4000-8000-000001801999'', ''2026IP81704-IP-PRÉSIDENT-01/06/2021 09:00:00'', 2, 1, 3508, 3170);';
