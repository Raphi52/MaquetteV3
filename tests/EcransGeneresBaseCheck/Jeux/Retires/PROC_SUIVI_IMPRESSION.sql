-- « Suivi d'impression » (PROC_SUIVI_IMPRESSION, LecteurSuiviImpression dans Serveur\Socle\EcransGeneres\LecteursImpression.cs) : les
-- travaux du service d'impression du greffe 9201, les 200 plus recents. Ceux des jeux communs (Jeux\Communs\PROC_PAPERCUT.sql et
-- PROC_SUIVI_IMPRESSION.sql, lot 3 : descriptions en texte libre, illisibles pour le service) et du jeu PROC_PAPERCUT.sql (300031, un
-- lot PaperCut en attente), et ces deux travaux dont la description est celle que le service ecrit (DataContractSerializer de
-- DescriptionLot, IServiceImpression.cs:199-262), relancables -- lot 6 du plan « Copie de dev de RIG v3 enrichie » :
--   300021  « Relance LRAR », 2 documents, ImpressionEchouee (« Imprimante hors ligne »), la veille a 23 h -- « Relancer » l'annule
--   300022  « Plumitif », 3 documents, ImpressionReussie, la veille a 21 h -- « Relancer sur l'imprimante PS » ne l'annule pas
-- Puis les travaux des gestes du menu de la ligne du suivi des impressions de RIG v2 (Source\RIG\OUTILS\Batch\PROC_BATCH\
-- SuiviImpressions\OPE_RESULTAT_IMP.cs ; le menu : OPE_RESULTAT_IMP.designer.cs:106-116), repris au lot 6 :
--   300023  « Releve des creances », ImpressionEchouee, la veille a 20 h, relancable -- « Relancer sur l'imprimante PS » ne
--           l'annule pas (_Relancer, :402-406 : « on ne met pas en annulé si relancer PS ! »), jumeau de 300021
--   300024  « Bordereaux », AttenteImpression (en cours), la veille a 19 h, relancable -- « Relancer autre imprimante » ne
--           l'annule pas (un travail en cours, :402 ; « Annuler » et « Supprimer » refusent 300014, en cours)
--   300025  « Relance LRAR », ImpressionReussie, la veille a 23 h 30 -- le succes que « Verifier si traite » trouve pour 300021
--           (meme titre, soumis apres lui, :442-445) ; 300012 « Lot editions » n'en a pas (refus)
--   300026  « Statistiques », Annule -- son etat a part, « Annulé » (OPE_ETATS_IMP.cs:73) ; son document PaperCut 300008, deja
--           imprime (hors de la File d'impression), part avec lui quand « Supprimer » le detruit. 300021, annule par sa relance et sans
--           document, est celui qu'« Annuler » refuse (deja annule). La file PaperCut de 300001 reste : la File d'impression garde ses
--           lignes apres tous les gestes du banc.
--   300027  « Etiquettes », Indetermine -- en attente, pas en erreur : RIG v2 le range dans « En cours » (OPE_RECHERCHE_IMP.cs:166-173)
-- Et les imprimantes que « Relancer autre imprimante » propose (tsmiRelancer2_Click, :305-307) : « PS », puis celles du lot 1
-- (IMPRIMANTE_PS) et du lot 2 (IMPRIMANTE_EDITION) du greffe qui portent le nom de leur imprimante physique. IMP-ARCHIVES (lot 1) et
-- IMP-ETAGE (lot 2) en sont ; IMP-SOUS-SOL, imprimante physique d'une imprimante logique d'un autre nom, n'en est pas (refus). Tables
-- creees si absentes, aux types de PROC_IMP_WIN.sql (RIG_DEV).
SET IDENTITY_INSERT commun.TRAVAIL_IMPRESSION ON;
INSERT INTO commun.TRAVAIL_IMPRESSION (TRVIMPR_ID, TRVIMPR_DESCRIPTION_LOT, TRVIMPR_NOM_IMPRIMANTE, TRVIMPR_DATE_SOUMISSION,
    TRVIMPR_DATE_DEBUT_ETAPE, TRVIMPR_DATE_FIN, TRVIMPR_STATUS, TRVIMPR_NB_FICHIERS, TRVIMPR_NB_FICHIERS_RECUPERES, TRVIMPR_NB_PAGES,
    TRVIMPR_NB_FICHIERS_IMPRIMES, TRVIMPR_TIMEOUT_ETAPE, TRVIMPR_RAISON_ECHEC, TRVIMPR_MACHINE_SERVEUR, TRVIMPR_MACHINE_EMETTRICE,
    TRVIMPR_UTILISATEUR, TRVIMPR_CODE_GREFFE, TRVIMPR_TITRE, TRVIMPR_PROGRAMME_EMETTEUR, TRVIMPR_FULLTEXT) VALUES
(300021, '<DescriptionLot xmlns:i="http://www.w3.org/2001/XMLSchema-instance" xmlns="http://schemas.datacontract.org/2004/07/ServiceImpression"><CodeGreffe>9201</CodeGreffe><DescriptionsLiasses><DescriptionLiasse><DescriptionsDocuments><DescriptionDocument><IdentificationDocument i:nil="true" /><ParametresImpressionDocument><BacEntree>AUTO</BacEntree><NombreImpressions>1</NombreImpressions><RectoVerso>false</RectoVerso></ParametresImpressionDocument></DescriptionDocument><DescriptionDocument><IdentificationDocument i:nil="true" /><ParametresImpressionDocument><BacEntree>AUTO</BacEntree><NombreImpressions>1</NombreImpressions><RectoVerso>false</RectoVerso></ParametresImpressionDocument></DescriptionDocument></DescriptionsDocuments><ParametresImpressionLiasse><Agrafage>false</Agrafage><AlgorithmeOMR></AlgorithmeOMR><BacSortie>NORMAL</BacSortie><Code2D></Code2D><FormatPage>A4</FormatPage><ParFichier>false</ParFichier></ParametresImpressionLiasse><Titre>Relance LRAR</Titre></DescriptionLiasse></DescriptionsLiasses><ImpressionPapercut>false</ImpressionPapercut><MachineEmettrice>POSTE-12</MachineEmettrice><NomImprimante>IMP-GREFFE</NomImprimante><ProgrammeEmetteur>EditionLot.exe</ProgrammeEmetteur><Titre>Relance LRAR</Titre><Utilisateur>banc.ecrans</Utilisateur></DescriptionLot>',
    'IMP-GREFFE', DATEADD(hour, -1, @aujourdhui), NULL, DATEADD(minute, -59, @aujourdhui), 'ImpressionEchouee',
    2, 2, 4, 0, 0, 'Imprimante hors ligne', 'SRV-IMP2', 'POSTE-12', 'banc.ecrans', '9201', 'Relance LRAR', 'EditionLot.exe', NULL),
(300022, '<DescriptionLot xmlns:i="http://www.w3.org/2001/XMLSchema-instance" xmlns="http://schemas.datacontract.org/2004/07/ServiceImpression"><CodeGreffe>9201</CodeGreffe><DescriptionsLiasses><DescriptionLiasse><DescriptionsDocuments><DescriptionDocument><IdentificationDocument i:nil="true" /><ParametresImpressionDocument><BacEntree>AUTO</BacEntree><NombreImpressions>1</NombreImpressions><RectoVerso>true</RectoVerso></ParametresImpressionDocument></DescriptionDocument><DescriptionDocument><IdentificationDocument i:nil="true" /><ParametresImpressionDocument><BacEntree>AUTO</BacEntree><NombreImpressions>1</NombreImpressions><RectoVerso>true</RectoVerso></ParametresImpressionDocument></DescriptionDocument><DescriptionDocument><IdentificationDocument i:nil="true" /><ParametresImpressionDocument><BacEntree>AUTO</BacEntree><NombreImpressions>1</NombreImpressions><RectoVerso>true</RectoVerso></ParametresImpressionDocument></DescriptionDocument></DescriptionsDocuments><ParametresImpressionLiasse><Agrafage>true</Agrafage><AlgorithmeOMR></AlgorithmeOMR><BacSortie>NORMAL</BacSortie><Code2D></Code2D><FormatPage>A4</FormatPage><ParFichier>false</ParFichier></ParametresImpressionLiasse><Titre>Plumitif</Titre></DescriptionLiasse></DescriptionsLiasses><ImpressionPapercut>false</ImpressionPapercut><MachineEmettrice>POSTE-12</MachineEmettrice><NomImprimante>IMP-ACCUEIL</NomImprimante><ProgrammeEmetteur>RIG.exe</ProgrammeEmetteur><Titre>Plumitif</Titre><Utilisateur>banc.ecrans</Utilisateur></DescriptionLot>',
    'IMP-ACCUEIL', DATEADD(hour, -3, @aujourdhui), NULL, DATEADD(second, 41, DATEADD(hour, -3, @aujourdhui)), 'ImpressionReussie',
    3, 3, 14, 3, 0, NULL, 'SRV-IMP1', 'POSTE-12', 'banc.ecrans', '9201', 'Plumitif', 'RIG.exe', NULL);
SET IDENTITY_INSERT commun.TRAVAIL_IMPRESSION OFF;

SET IDENTITY_INSERT commun.TRAVAIL_IMPRESSION ON;
INSERT INTO commun.TRAVAIL_IMPRESSION (TRVIMPR_ID, TRVIMPR_DESCRIPTION_LOT, TRVIMPR_NOM_IMPRIMANTE, TRVIMPR_DATE_SOUMISSION,
    TRVIMPR_DATE_DEBUT_ETAPE, TRVIMPR_DATE_FIN, TRVIMPR_STATUS, TRVIMPR_NB_FICHIERS, TRVIMPR_NB_FICHIERS_RECUPERES, TRVIMPR_NB_PAGES,
    TRVIMPR_NB_FICHIERS_IMPRIMES, TRVIMPR_TIMEOUT_ETAPE, TRVIMPR_RAISON_ECHEC, TRVIMPR_MACHINE_SERVEUR, TRVIMPR_MACHINE_EMETTRICE,
    TRVIMPR_UTILISATEUR, TRVIMPR_CODE_GREFFE, TRVIMPR_TITRE, TRVIMPR_PROGRAMME_EMETTEUR, TRVIMPR_FULLTEXT) VALUES
(300023, '<DescriptionLot xmlns:i="http://www.w3.org/2001/XMLSchema-instance" xmlns="http://schemas.datacontract.org/2004/07/ServiceImpression"><CodeGreffe>9201</CodeGreffe><DescriptionsLiasses><DescriptionLiasse><DescriptionsDocuments><DescriptionDocument><IdentificationDocument i:nil="true" /><ParametresImpressionDocument><BacEntree>AUTO</BacEntree><NombreImpressions>1</NombreImpressions><RectoVerso>false</RectoVerso></ParametresImpressionDocument></DescriptionDocument></DescriptionsDocuments><ParametresImpressionLiasse><Agrafage>false</Agrafage><AlgorithmeOMR></AlgorithmeOMR><BacSortie>NORMAL</BacSortie><Code2D></Code2D><FormatPage>A4</FormatPage><ParFichier>false</ParFichier></ParametresImpressionLiasse><Titre>Releve des creances</Titre></DescriptionLiasse></DescriptionsLiasses><ImpressionPapercut>false</ImpressionPapercut><MachineEmettrice>POSTE-12</MachineEmettrice><NomImprimante>IMP-GREFFE</NomImprimante><ProgrammeEmetteur>RIG.exe</ProgrammeEmetteur><Titre>Releve des creances</Titre><Utilisateur>banc.ecrans</Utilisateur></DescriptionLot>',
    'IMP-GREFFE', DATEADD(hour, -4, @aujourdhui), NULL, NULL, 'ImpressionEchouee',
    1, 1, 3, 0, 0, 'Bourrage papier', 'SRV-IMP2', 'POSTE-12', 'banc.ecrans', '9201', 'Releve des creances', 'RIG.exe', NULL),
(300024, '<DescriptionLot xmlns:i="http://www.w3.org/2001/XMLSchema-instance" xmlns="http://schemas.datacontract.org/2004/07/ServiceImpression"><CodeGreffe>9201</CodeGreffe><DescriptionsLiasses><DescriptionLiasse><DescriptionsDocuments><DescriptionDocument><IdentificationDocument i:nil="true" /><ParametresImpressionDocument><BacEntree>AUTO</BacEntree><NombreImpressions>1</NombreImpressions><RectoVerso>false</RectoVerso></ParametresImpressionDocument></DescriptionDocument><DescriptionDocument><IdentificationDocument i:nil="true" /><ParametresImpressionDocument><BacEntree>AUTO</BacEntree><NombreImpressions>1</NombreImpressions><RectoVerso>false</RectoVerso></ParametresImpressionDocument></DescriptionDocument></DescriptionsDocuments><ParametresImpressionLiasse><Agrafage>false</Agrafage><AlgorithmeOMR></AlgorithmeOMR><BacSortie>NORMAL</BacSortie><Code2D></Code2D><FormatPage>A4</FormatPage><ParFichier>false</ParFichier></ParametresImpressionLiasse><Titre>Bordereaux</Titre></DescriptionLiasse></DescriptionsLiasses><ImpressionPapercut>false</ImpressionPapercut><MachineEmettrice>POSTE-12</MachineEmettrice><NomImprimante>IMP-ACCUEIL</NomImprimante><ProgrammeEmetteur>RIG.exe</ProgrammeEmetteur><Titre>Bordereaux</Titre><Utilisateur>banc.ecrans</Utilisateur></DescriptionLot>',
    'IMP-ACCUEIL', DATEADD(hour, -5, @aujourdhui), NULL, NULL, 'AttenteImpression',
    2, 2, 2, 0, 0, NULL, 'SRV-IMP1', 'POSTE-12', 'banc.ecrans', '9201', 'Bordereaux', 'RIG.exe', NULL),
(300025, 'Relance LRAR', 'IMP-GREFFE', DATEADD(minute, -30, @aujourdhui), NULL, DATEADD(second, 50, DATEADD(minute, -30, @aujourdhui)), 'ImpressionReussie',
    2, 2, 4, 2, 0, NULL, 'SRV-IMP2', 'POSTE-12', 'banc.ecrans', '9201', 'Relance LRAR', 'EditionLot.exe', NULL),
(300026, 'Statistiques', 'IMP-ACCUEIL', DATEADD(hour, -36, @aujourdhui), NULL, NULL, 'Annule',
    1, 1, 1, 0, 0, 'Bac 1 vide', 'SRV-IMP1', 'POSTE-03', 'autre.agent', '9201', 'Statistiques', 'RIG.exe', NULL),
(300027, 'Etiquettes', 'IMP-GREFFE', DATEADD(hour, -38, @aujourdhui), NULL, NULL, 'Indetermine',
    1, 0, 1, 0, 0, NULL, NULL, 'POSTE-03', 'autre.agent', '9201', 'Etiquettes', 'RIG.exe', NULL);
SET IDENTITY_INSERT commun.TRAVAIL_IMPRESSION OFF;

SET IDENTITY_INSERT commun.PAPERCUT ON;
INSERT INTO commun.PAPERCUT (PPC_ID_PPC, PPC_ID_TRVIMPR, PPC_NUM_ORDRE, PPC_DATE_CREATION, PPC_UTILISATEUR, PPC_NOM_IMPRIMANTE,
    PPC_DATE_IMPRESSION, PPC_TITRE_LOT, PPC_TITRE, PPC_NB_DOCUMENTS, PPC_NB_FEUILLES, PPC_NE_PAS_IMPRIMER, PPC_FICHIER) VALUES
(300008, 300026, 1, DATEADD(hour, -36, @aujourdhui), 'autre.agent', 'IMP-ACCUEIL', DATEADD(hour, -35, @aujourdhui), 'Statistiques', 'Statistiques du mois', 1, 1, 0, NULL);
SET IDENTITY_INSERT commun.PAPERCUT OFF;

IF OBJECT_ID(N'v2.IMPRIMANTE_PS') IS NULL
    CREATE TABLE v2.IMPRIMANTE_PS (R_IMPRIMANTE_VALEUR varchar(50) NOT NULL PRIMARY KEY, R_IMPRIMANTE_LIBELLE_ECRAN varchar(50) NULL,
        R_IMPRIMANTE_SYNONYME varchar(50) NULL, R_IMPRIMANTE_ETAT varchar(1) NOT NULL, R_IMPRIMANTE_UTILISABLE_SAISIE bit NOT NULL DEFAULT 0,
        R_IMPRIMANTE_CONFIG_TYPE bit NOT NULL DEFAULT 0, R_IMPRIMANTE_EMPLACEMENT_IMP varchar(100) NULL DEFAULT '',
        R_IMPRIMANTE_DIFFEREE bit NOT NULL DEFAULT 0, R_IMPRIMANTE_ACTIVATION bit NOT NULL DEFAULT 0);
IF OBJECT_ID(N'v2.IMPRIMANTE_EDITION') IS NULL
    CREATE TABLE v2.IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE varchar(255) NOT NULL PRIMARY KEY, IMPED_NOM_PHYSIQUE varchar(255) NULL,
        IMPED_ONLY_AMITEL bit NOT NULL DEFAULT 0);
EXEC sp_executesql N'
INSERT INTO v2.IMPRIMANTE_PS (R_IMPRIMANTE_VALEUR, R_IMPRIMANTE_LIBELLE_ECRAN, R_IMPRIMANTE_SYNONYME, R_IMPRIMANTE_ETAT,
    R_IMPRIMANTE_EMPLACEMENT_IMP, R_IMPRIMANTE_DIFFEREE, R_IMPRIMANTE_ACTIVATION) VALUES
    (''IMP-ARCHIVES'', ''IMP-ARCHIVES'', ''IMP-ARCHIVES'', ''0'', ''IMP-ARCHIVES'', 0, 1);
INSERT INTO v2.IMPRIMANTE_EDITION (IMPED_NOM_LOGIQUE, IMPED_NOM_PHYSIQUE, IMPED_ONLY_AMITEL) VALUES
    (''IMP-ETAGE'', ''IMP-ETAGE'', 0), (''Banc suivi sous-sol'', ''IMP-SOUS-SOL'', 0);';
