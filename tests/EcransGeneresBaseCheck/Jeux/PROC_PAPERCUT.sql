-- « File d'impression » (PROC_PAPERCUT, LecteurFileImpression dans Serveur\Socle\EcransGeneres\LecteursImpression.cs) : la vue globale de
-- RIG v2, une ligne par imprimante et par agent (OPE_VUE_GLOBALE.cs:158-167). Les documents du greffe 9201 sont ceux du jeu commun
-- (Jeux\Communs\PROC_PAPERCUT.sql, lot 3 : 300001 a 300005) et ceux-ci, lot 6 du plan « Copie de dev de RIG v3 enrichie » :
--   300006  autre.agent, IMP-GREFFE, 3 feuilles      la file d'un autre agent (la V2 ne la montre qu'a lui : refus des gestes)
--   300007  banc.ecrans, IMP-GREFFE, travail 300011  une 2e impression sur la meme file (300005 vient du travail 300001)
-- et un lot PaperCut en attente du service d'impression (travail 300031, autre.agent, IMP-GREFFE) : la description XML que le
-- service ecrit pour « Imprimer » (ServiceImpression.svc.cs:83-104, ImpressionPapercut = true) -- sa file est « Impression demandée ».
-- Les travaux du lot 6 sont en 300 03x (ceux du Suivi d'impression en 300 02x, PROC_SUIVI_IMPRESSION.sql).
SET IDENTITY_INSERT commun.TRAVAIL_IMPRESSION ON;
INSERT INTO commun.TRAVAIL_IMPRESSION (TRVIMPR_ID, TRVIMPR_DESCRIPTION_LOT, TRVIMPR_NOM_IMPRIMANTE, TRVIMPR_DATE_SOUMISSION,
    TRVIMPR_DATE_DEBUT_ETAPE, TRVIMPR_DATE_FIN, TRVIMPR_STATUS, TRVIMPR_NB_FICHIERS, TRVIMPR_NB_FICHIERS_RECUPERES, TRVIMPR_NB_PAGES,
    TRVIMPR_NB_FICHIERS_IMPRIMES, TRVIMPR_TIMEOUT_ETAPE, TRVIMPR_RAISON_ECHEC, TRVIMPR_MACHINE_SERVEUR, TRVIMPR_MACHINE_EMETTRICE,
    TRVIMPR_UTILISATEUR, TRVIMPR_CODE_GREFFE, TRVIMPR_TITRE, TRVIMPR_PROGRAMME_EMETTEUR, TRVIMPR_FULLTEXT) VALUES
(300031, '<DescriptionLot xmlns:i="http://www.w3.org/2001/XMLSchema-instance" xmlns="http://schemas.datacontract.org/2004/07/ServiceImpression"><CodeGreffe>9201</CodeGreffe><DescriptionsLiasses><DescriptionLiasse><DescriptionsDocuments /><ParametresImpressionLiasse><Agrafage>false</Agrafage><AlgorithmeOMR></AlgorithmeOMR><BacSortie>NORMAL</BacSortie><Code2D></Code2D><FormatPage>A4</FormatPage><ParFichier>false</ParFichier></ParametresImpressionLiasse><Titre>Impression papercut</Titre></DescriptionLiasse></DescriptionsLiasses><ImpressionPapercut>true</ImpressionPapercut><MachineEmettrice>SRV-IMP2</MachineEmettrice><NomImprimante>IMP-GREFFE</NomImprimante><ProgrammeEmetteur></ProgrammeEmetteur><Titre></Titre><Utilisateur>autre.agent</Utilisateur></DescriptionLot>',
    'IMP-GREFFE', DATEADD(hour, -2, @aujourdhui), NULL, NULL, 'AttenteTraitement', 0, 0, 0, 0, 0, NULL, NULL, 'SRV-IMP2', 'autre.agent', '9201', '', '', NULL);
SET IDENTITY_INSERT commun.TRAVAIL_IMPRESSION OFF;

SET IDENTITY_INSERT commun.PAPERCUT ON;
INSERT INTO commun.PAPERCUT (PPC_ID_PPC, PPC_ID_TRVIMPR, PPC_NUM_ORDRE, PPC_DATE_CREATION, PPC_UTILISATEUR, PPC_NOM_IMPRIMANTE,
    PPC_DATE_IMPRESSION, PPC_TITRE_LOT, PPC_TITRE, PPC_NB_DOCUMENTS, PPC_NB_FEUILLES, PPC_NE_PAS_IMPRIMER, PPC_FICHIER) VALUES
(300006, 300001, 4, DATEADD(hour, -12, CAST(CAST(@aujourdhui AS date) AS datetime)), 'autre.agent', 'IMP-GREFFE', NULL, 'Courriers', 'Convocation bis', 1, 3, 0, 0x255044462D),
(300007, 300011, 1, DATEADD(hour, -11, CAST(CAST(@aujourdhui AS date) AS datetime)), 'banc.ecrans', 'IMP-GREFFE', NULL, 'Kbis du jour', 'Kbis 552 100 554', 1, 2, 0, 0x255044462D);
SET IDENTITY_INSERT commun.PAPERCUT OFF;
