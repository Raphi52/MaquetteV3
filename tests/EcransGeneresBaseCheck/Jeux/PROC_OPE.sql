-- Jeu de LecteurOrdonnancesPresident (« Nouvelle ordonnance présidentielle », PROC_OPE), lot 2 du plan-9ec7f16d (22/12/2026). Identifiants 1 402 0xx.
-- Les tables et colonnes communes sont créées par les jeux joués avant (PROC_IPE.sql, PROC_CINS.sql). Le code affaire du banc OPB2 numérote dans la
-- série JRO02, qu'aucun autre écran ne lit : ce jeu n'entre dans la liste d'aucun autre. Les gestes et leurs données : Apres/PROC_OPE.*.
EXEC sp_executesql N'
INSERT INTO jeu.TypeAffaireV2 (R_CODEAFFAIR_VALEUR, R_CODEAFFAIR_LIBELLE_ECRAN, R_CODEAFFAIR_TYPE_NUM_ROLE, R_CODEAFFAIR_TYPE_INSTANCE, R_CODEAFFAIR_NAT_AFF_PART)
    VALUES (''OPB2'', ''Ordonnance du banc'', ''JRO02'', ''RP'', ''0A'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, EstEnCours, IdAffaire, CreeLe, Nom, IdDemandeMere) VALUES
    (1402001, ''D2614020001'', ''V'', ''OPE'', 0, 1402101, ''20260302'', NULL, NULL),
    (1402002, ''D2614020002'', ''I'', ''OPE'', 0, 1402102, ''20260303'', NULL, NULL),
    (1402003, ''D2614020003'', ''W'', ''OPE_TRIDIG'', 0, 1402103, ''20260304'', ''TD Requete au president 0003'', NULL),
    (1402004, ''D2614020004'', ''W'', ''OPE_TRIDIG'', 0, 1402104, ''20260305'', ''TD Requete au president 0004'', NULL),
    -- Ecartees : 1402005 fille d une injonction en masse (jumeau retenu : 1402001, sans mere) ; 1402006 supprimee (jumeau : 1402002).
    (1402005, ''D2614020005'', ''V'', ''OPE'', 0, 1402105, ''20260306'', NULL, 1402001),
    (1402006, ''D2614020006'', ''X'', ''OPE'', 0, 1402106, ''20260307'', NULL, NULL);
INSERT INTO jeu.InstanceV2 (INSTN_ID_INSTN, INSTN_NUM_ROLE, INSTN_NOM_COURANT, INSTN_CODE_AFFAIRE, INSTN_DATE_SAISINE_GREFFE, INSTN_ID_AFFRE, INSTN_TYPE_INSTANCE) VALUES
    (1402201, ''2026OB20001'', ''OPE ALPHA'', ''OPB2'', ''20260302'', 1402101, ''RP''),
    (1402202, ''2026OB20002'', ''OPE BETA # OPE GAMMA'', ''OPB2'', ''20260303'', 1402102, ''RP'');
INSERT INTO jeu.PartieNommeeV2 (PRT_ID_PRT, PRT_ID_INSTN, PRT_NUM_ORDRE, PRT_CIVILITE, PRT_DESIGNATION, PRT_QUALIF_PARTIE) VALUES
    (1402301, 1402202, 1, ''PM'', NULL, ''D''), (1402302, 1402202, 1, ''PM'', NULL, ''F'');';
