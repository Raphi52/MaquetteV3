-- « Suivi dématérialisation » (LecteurSuiviDematerialisation) : des publicites JAL et des annonces BODACC d'evenements de
-- procedure, aux colonnes de RIG_DEV (INFORMATION_SCHEMA lu le 27/11/2026). Les evenements du jeu ne sont rattaches a aucune
-- affaire (PC ni prevention) : « Dossier judiciaire » compte les evenements d'une affaire (LecteurDossierJudiciaire), il ne doit
-- pas les voir ; l'affaire d'une ligne (PC, sinon prevention, MetierSdematJud.cs:556-564) se voit sur la base de developpement.
-- Ces annonces n'ont ni cout ni controle qualite : FIBEN et la surveillance
-- BODACC ne les voient pas. PROC_XXAFF.sql cree v2.VIDIGED_INDEX APRES ce jeu : ses colonnes sont posees ici aussi.
IF OBJECT_ID(N'v2.DESTINATAIRE_INSTITUTIONNEL') IS NULL
    CREATE TABLE v2.DESTINATAIRE_INSTITUTIONNEL (DTINS_CODE varchar(10) NOT NULL PRIMARY KEY, DTINS_LIBELLE varchar(100) NOT NULL);
IF OBJECT_ID(N'v2.VIDIGED_INDEX') IS NULL
    CREATE TABLE v2.VIDIGED_INDEX (VGIDX_ID_VGIDX int NOT NULL PRIMARY KEY, VGIDX_ID_ENTITE int NULL, VGIDX_TYPE_ENTITE varchar(50) NULL,
        VGIDX_ID_DCJDC int NULL, VGIDX_ID_PBLCT int NULL, VGIDX_NATURE_DOC varchar(50) NULL, VGIDX_DATE_RECEPTION datetime NULL);
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_ID_PBLCT') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_ID_PBLCT int NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_NATURE_DOC') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_NATURE_DOC varchar(50) NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_DATE_RECEPTION') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_DATE_RECEPTION datetime NULL;

-- Les evenements : la plage par defaut est la date de decision du jour moins un mois (0 h) a aujourd'hui (24 h), ou sans date
-- (OPE_DATE_SDEMATJUD.cs:70-75, MetierSdematJud.cs:293-304). 1908001 il y a 10 jours, 1908002 sans date, 1908004 la borne basse
-- (un mois tout juste), 1908006 aujourd'hui a 23 h : dans la plage ; jumeaux refuses : 1908003 il y a deux mois, 1908005 demain.
-- Publicites JAL. 1908101 pas envoyee (« Non envoyée »), journal « Chambre de commerce » (PROC_GDEST_INST.sql) ; 1908102 envoyee,
-- pas parue (« Sans retour de parution », :309-312), son bordereau EDI ; 1908103 parue, parution ET facture recues le meme jour :
-- UNE ligne (:638-658) ; 1908104 deux documents de parution : doublon (:619-635), « Publicité déjà existante » ; 1908105 parution
-- et facture recues a deux dates : DEUX lignes (le regroupement par date de reception, :641) ; 1908108 un document d'une autre
-- nature, que la jointure de RIG v2 ne prend pas (JAL ou FACTJAL, :271) ; 1908109 deux documents de facture : doublon aussi (la
-- seconde moitie de la regle, :628-635) ; 1908106 et 1908107 hors plage (jumeaux de 1908101).
-- Annonces BODACC, de type « P… » seulement (:428-436) : 1908301 pas envoyee ; 1908302 envoyee, pas publiee, son bordereau ;
-- 1908303 publiee ; 1908304 rejetee (etat « 9 », SdematJudDetail.cs:175). Jumeaux refuses : 1908305 de type « A » (jumeau de
-- 1908301, meme evenement), 1908306 hors plage.
EXEC sp_executesql N'
INSERT INTO jeu.TypeEvenementV2 (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN) VALUES (''BANC9DMT'', N''Jugement du banc 9'');
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_CODE_EVE_PRO, EVNPR_DATE) VALUES
    (1908001, ''BANC9DMT'', DATEADD(day, -10, @aujourdhui)), (1908002, ''BANC9DMT'', NULL),
    (1908003, ''BANC9DMT'', DATEADD(month, -2, @aujourdhui)), (1908004, ''BANC9DMT'', DATEADD(month, -1, @aujourdhui)),
    (1908005, ''BANC9DMT'', DATEADD(day, 1, @aujourdhui)), (1908006, ''BANC9DMT'', DATEADD(hour, 23, @aujourdhui));
INSERT INTO jeu.BordereauJournalV2 (BRDRJ_ID_BRDRJ, BRDRJ_NUM_BORDEREAU, BRDRJ_DATE_CREA_XML) VALUES (1908401, ''B9BJ01'', DATEADD(day, -5, @aujourdhui));
INSERT INTO jeu.BordereauV2 (BRDRC_ID_BRDRC, BRDRC_NUMERO_BORDEREAU, BRDRC_DATE_CREA_XML) VALUES (1908402, ''B9BC01'', DATEADD(day, -5, @aujourdhui));
INSERT INTO jeu.AnnonceJournalV2 (PBLCT_ID_PBLCT, PBLCT_ID_EVNPR, PBLCT_DATE_REALISATION, PBLCT_DATE_ENVOI_ELECTRONIQUE, PBLCT_NUM_PARUTION,
    PBLCT_NUM_BORDEREAU, PBLCT_DESTINATAIRE) VALUES
    (1908101, 1908001, NULL, NULL, NULL, NULL, ''B3VIDE''),
    (1908102, 1908002, NULL, DATEADD(day, -5, @aujourdhui), NULL, ''B9BJ01'', NULL),
    (1908103, 1908004, DATEADD(day, -15, @aujourdhui), DATEADD(day, -20, @aujourdhui), ''B9P103'', NULL, NULL),
    (1908104, 1908001, DATEADD(day, -4, @aujourdhui), DATEADD(day, -12, @aujourdhui), NULL, NULL, NULL),
    (1908105, 1908001, DATEADD(day, -7, @aujourdhui), DATEADD(day, -9, @aujourdhui), NULL, NULL, NULL),
    (1908106, 1908003, NULL, NULL, NULL, NULL, NULL),
    (1908107, 1908005, NULL, NULL, NULL, NULL, NULL),
    (1908108, 1908006, NULL, NULL, NULL, NULL, NULL),
    (1908109, 1908001, NULL, DATEADD(day, -8, @aujourdhui), NULL, NULL, NULL);
INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_ID_PBLCT, VGIDX_NATURE_DOC, VGIDX_DATE_RECEPTION) VALUES
    (1908201, 1908103, ''JAL'', DATEADD(day, -14, @aujourdhui)), (1908202, 1908103, ''FACTJAL'', DATEADD(day, -14, @aujourdhui)),
    (1908203, 1908104, ''JAL'', DATEADD(day, -3, @aujourdhui)), (1908204, 1908104, ''JAL'', DATEADD(day, -3, @aujourdhui)),
    (1908206, 1908105, ''JAL'', DATEADD(day, -6, @aujourdhui)), (1908207, 1908105, ''FACTJAL'', DATEADD(day, -2, @aujourdhui)),
    (1908205, 1908108, ''AUTRE'', DATEADD(day, -1, @aujourdhui)),
    (1908208, 1908109, ''FACTJAL'', DATEADD(day, -1, @aujourdhui)), (1908209, 1908109, ''FACTJAL'', DATEADD(day, -1, @aujourdhui));
INSERT INTO jeu.AnnonceV2 (BDCCR_ID_BDCRC, BDCCR_TYPE_BODACC, BDCCR_ID_EVNPR, BDCCR_DATE_ENVOI, BDCCR_DATE_PUBLICITE,
    BDCCR_ETAT_BODACC, BDCCR_NUM_BORDEREAU, BDCCR_NUM_PARUTION) VALUES
    (1908301, ''P1'', 1908001, NULL, NULL, NULL, NULL, NULL),
    (1908302, ''PA'', 1908002, DATEADD(day, -5, @aujourdhui), NULL, NULL, ''B9BC01'', NULL),
    (1908303, ''P'', 1908004, DATEADD(day, -20, @aujourdhui), DATEADD(day, -10, @aujourdhui), NULL, NULL, ''B9N303''),
    (1908304, ''P2'', 1908001, NULL, NULL, ''9'', NULL, NULL),
    (1908305, ''A'', 1908001, NULL, NULL, NULL, NULL, NULL),
    (1908306, ''P1'', 1908003, NULL, NULL, NULL, NULL, NULL);', N'@aujourdhui datetime', @aujourdhui;

-- « Valider » (EcrivainSuiviDematerialisation, PROC_SDEMATJUD.gestes) : des publicites dont les documents sont recus, sur des
-- affaires d'autres jeux que leurs lecteurs ne comptent pas en evenements -- la PC 1400103 « CHM GAMMA » et la prevention 1400201
-- « XLIEN PRV ALPHA » (PROC_CHM.sql), qu'aucun jeu n'ouvre le jour du banc (« Dossier judiciaire » ne les montre pas). Les
-- colonnes et tables que le geste ecrit ou lit, aux types de RIG_DEV (sys.columns lu le 27/11/2026) : la reference GED
-- (GED_RIG, creee par PROC_IMAGE.sql sans sa cle GDRG_ID_GED_RIG, identite dans RIG_DEV), la demande d'edition, le libelle des
-- natures (VIDIGED_PARAMETRAGE, les deux lignes de RIG_DEV) et l'imprimante par defaut de l'agent du banc (sa preference).
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_GUID_DOCUMENT') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_GUID_DOCUMENT uniqueidentifier NULL;
IF COL_LENGTH('v2.VIDIGED_INDEX', 'VGIDX_EXTENSION') IS NULL ALTER TABLE v2.VIDIGED_INDEX ADD VGIDX_EXTENSION varchar(10) NULL;
IF OBJECT_ID(N'v2.VIDIGED_PARAMETRAGE') IS NULL
    CREATE TABLE v2.VIDIGED_PARAMETRAGE (VGPRM_ID_VGPRM int NOT NULL PRIMARY KEY, VGPRM_TYPE varchar(50) NULL, VGPRM_CODE varchar(50) NULL,
        VGPRM_LIBELLE varchar(1000) NULL);
IF COL_LENGTH('v2.GED_RIG', 'GDRG_ID_GED_RIG') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_ID_GED_RIG int NULL;
IF COL_LENGTH('v2.GED_RIG', 'GDRG_GUID_VIDIGED') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_GUID_VIDIGED uniqueidentifier NULL;
IF COL_LENGTH('v2.GED_RIG', 'GDRG_BASE_VIDIGED') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_BASE_VIDIGED varchar(50) NULL;
IF COL_LENGTH('v2.GED_RIG', 'GDRG_VIDIGED_X') IS NULL ALTER TABLE v2.GED_RIG ADD GDRG_VIDIGED_X int NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_DATE_CREATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_DATE_CREATION datetime NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_PAPIER') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_PAPIER varchar(10) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_MEDIA') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_MEDIA varchar(10) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_ETAT_EMISSION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_ETAT_EMISSION varchar(5) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_UTILISATEUR') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_UTILISATEUR varchar(32) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_INTERLOCUTEUR') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_INTERLOCUTEUR varchar(32) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NOMBRE_EXEMPLAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NOMBRE_EXEMPLAIRE smallint NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_IMPRESSION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_IMPRESSION bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_PAPIER_TRAME') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_PAPIER_TRAME bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_AGRAFAGE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_AGRAFAGE bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_RECTO_VERSO') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_RECTO_VERSO bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_AFF_AVANT_IMPRESSION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_AFF_AVANT_IMPRESSION bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_TYPE_GENERATION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_TYPE_GENERATION varchar(32) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_GROUPAGE_AUTOMATIQUE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_GROUPAGE_AUTOMATIQUE bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_RESUME') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_RESUME bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_READ_ONLY') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_READ_ONLY bit NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_PARAMETRAGE_COPIE_CONFORME') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_PARAMETRAGE_COPIE_CONFORME varchar(50) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_CODE_ENTITE_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_CODE_ENTITE_SOURCE varchar(16) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_VALEUR_ID_SOURCE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_VALEUR_ID_SOURCE varchar(40) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_NUM_DOCUMENT_EDITION') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_NUM_DOCUMENT_EDITION varchar(40) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_IMPRIMANTE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_IMPRIMANTE varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_LOT') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_LOT varchar(255) NULL;
IF COL_LENGTH('v2.DEMANDE_EDITION', 'DMNED_DESIGNATION_DESTINATAIRE') IS NULL ALTER TABLE v2.DEMANDE_EDITION ADD DMNED_DESIGNATION_DESTINATAIRE varchar(255) NULL;

-- 1908007 (PC 1400103) et 1908008 (prevention 1400201), il y a 3 jours ; 1908009 sur aucune affaire (la V3 tient la cle vers la prevention) :
-- RIG v2 n'y cree pas de demande (Prevention.GetPrevention rend null, OPE_RESULTAT_JAL.cs:156-161). Publicites : 1908110 parution
-- (TIF) et facture (sans extension : « pdf », DemandeEdition.cs:2618-2620) recues le meme jour, sur la PC ; 1908113 une facture,
-- sur la meme PC (une seule demande pour l'affaire, :152-153) ; 1908111 une parution, sur la prevention ; 1908112 une parution,
-- sur la prevention absente ; 1908114 une parution sans GUID VIDIGED, sur la PC.
EXEC sp_executesql N'
INSERT INTO jeu.EvenementV2 (EVNPR_ID_EVNPR, EVNPR_CODE_EVE_PRO, EVNPR_DATE, EVNPR_ID_PRCLL, EVNPR_ID_PREVE) VALUES
    (1908007, ''BANC9DMT'', DATEADD(day, -3, @aujourdhui), 1400103, NULL), (1908008, ''BANC9DMT'', DATEADD(day, -3, @aujourdhui), NULL, 1400201),
    (1908009, ''BANC9DMT'', DATEADD(day, -3, @aujourdhui), NULL, NULL);
INSERT INTO jeu.AnnonceJournalV2 (PBLCT_ID_PBLCT, PBLCT_ID_EVNPR, PBLCT_DATE_REALISATION, PBLCT_DATE_ENVOI_ELECTRONIQUE) VALUES
    (1908110, 1908007, DATEADD(day, -2, @aujourdhui), DATEADD(day, -3, @aujourdhui)), (1908111, 1908008, DATEADD(day, -2, @aujourdhui), NULL),
    (1908112, 1908009, NULL, NULL), (1908113, 1908007, NULL, NULL), (1908114, 1908007, NULL, NULL);
INSERT INTO v2.VIDIGED_INDEX (VGIDX_ID_VGIDX, VGIDX_ID_PBLCT, VGIDX_NATURE_DOC, VGIDX_DATE_RECEPTION, VGIDX_GUID_DOCUMENT, VGIDX_EXTENSION) VALUES
    (1908210, 1908110, ''JAL'', DATEADD(day, -1, @aujourdhui), ''19082100-0000-4000-8000-000000000210'', ''TIF''),
    (1908211, 1908110, ''FACTJAL'', DATEADD(day, -1, @aujourdhui), ''19082110-0000-4000-8000-000000000211'', NULL),
    (1908212, 1908111, ''JAL'', DATEADD(day, -1, @aujourdhui), ''19082120-0000-4000-8000-000000000212'', ''pdf''),
    (1908213, 1908112, ''JAL'', DATEADD(day, -1, @aujourdhui), ''19082130-0000-4000-8000-000000000213'', ''pdf''),
    (1908214, 1908113, ''FACTJAL'', DATEADD(day, -1, @aujourdhui), ''19082140-0000-4000-8000-000000000214'', ''pdf''),
    (1908215, 1908114, ''JAL'', DATEADD(day, -1, @aujourdhui), NULL, ''pdf'');
INSERT INTO v2.VIDIGED_PARAMETRAGE (VGPRM_ID_VGPRM, VGPRM_TYPE, VGPRM_CODE, VGPRM_LIBELLE) VALUES
    (1908501, ''NATURE_DOC'', ''JAL'', N''Journal d''''annonces légales''),
    (1908502, ''NATURE_DOC'', ''FACTJAL'', N''Justificatif de facture journal d''''annonces légales'');
INSERT INTO soc.Preference (IdCompte, Nom, Valeur)
    SELECT Id, ''Imprimante'', N''"Imprimante banc 9"'' FROM soc.Compte
    WHERE CompteWindows = ''banc.ecrans'' AND NOT EXISTS (SELECT 1 FROM soc.Preference AS p WHERE p.IdCompte = soc.Compte.Id AND p.Nom = ''Imprimante'');', N'@aujourdhui datetime', @aujourdhui;
