-- « Registre des procédures collectives » (LISTEPC, lot 39 du plan-9ec7f16d). Identifiants 392xxxx, dates de mars 1999 : aucun autre jeu n'y va. Une ouverture, une cloture le meme jour, une procedure d'un autre
-- greffe (exterieure : jamais au registre), une d'avril. MARTEL a deux homonymes ; DUROC, un seul, juge de la premiere ; sa mission dans la deuxieme est finie.
EXEC sp_executesql N'
INSERT INTO jeu.ProcedureCollectiveV2 (PRCLL_ID_PRCLL, PRCLL_NUM_PC, PRCLL_NOM_AFFAIRE, PRCLL_EXTERIEUR, PRCLL_TYPE_PC, PRCLL_DATE_OUVERTURE, PRCLL_CODE_SOLUTION, PRCLL_DATE_SOLUTION, PRCLL_CODE_CLOTURE, PRCLL_DATE_CLOTURE) VALUES
    (3920001, ''1999RJ9201'', ''REGISTRE PC ALPHA'', 0, ''1'', ''19990310'', NULL, NULL, NULL, NULL), (3920002, ''1998RJ9202'', ''REGISTRE PC BETA'', 0, ''3'', ''19980105'', ''LIJI'', ''19980105'', ''CIA'', ''19990310''),
    (3920003, ''1999RJ9203'', ''REGISTRE PC AILLEURS'', 1, ''1'', ''19990310'', NULL, NULL, NULL, NULL), (3920004, ''1999RJ9204'', ''REGISTRE PC AVRIL'', 0, ''1'', ''19990410'', NULL, NULL, NULL, NULL);

INSERT INTO jeu.JugeV2 (JUG_ID_JUG, JUG_ABREGE, JUG_CIVILITE, JUG_NOM) VALUES (3920001, ''DUR392'', ''MR'', ''DUROC''), (3920002, ''MAR392A'', ''MME'', ''MARTEL''), (3920003, ''MAR392B'', ''MR'', ''MARTEL'');


INSERT INTO jeu.JugeDesigneV2 (ETJCM_ID_ETJCM, ETJCM_ID_JUG, ETJCM_ID_PRCLL, ETJCM_FONCTION_PC, ETJCM_FIN_MISSION) VALUES (3920001, 3920001, 3920001, ''JCT'', 0), (3920002, 3920001, 3920002, ''JCT'', 1);
;';
