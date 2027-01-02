-- Les documents des gestes de « Dépôts reçus au coffre-fort », deposes par MANDAUN, le mandataire judiciaire de 1990P14101 (PROC_DEP.sql : code D15GED, D15GEDA sans deposant mandataire).
EXEC sp_executesql N'
INSERT INTO jeu.TypeDepotMandataireV2 (CFECAJTD_VALEUR, CFECAJTD_LIBELLE_ECRAN, CFECAJTD_CODE_EVE_PRO) VALUES (''BANCR'', ''Rapport du mandataire'', ''D15GED'');
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, EstEnCours) VALUES
    (9720011, ''D2697100011'', ''1990P14101 réception dépôt coffre : rapport.pdf'', ''Q'', ''DCOFFRE'', DATEADD(day, -2, @aujourdhui), 0), (9720012, ''D2697100012'', ''1990P14101 réception dépôt coffre : illisible.pdf'', ''Q'', ''DCOFFRE'', DATEADD(day, -1, @aujourdhui), 0);
INSERT INTO jeu.DepotMandataireV2 (CFECAJ_ID_CFECAJ, CFECAJ_DATE_CREATION, CFECAJ_NUMERO_AFF, CFECAJ_ID_DMND, CFECAJ_DEMAT_ETAT, CFECAJ_DEMAT_CFEC_AJMJ_TYPE_DEPOT, CFECAJ_DATE_DEPOT, CFECAJ_NOM_DEPOSANT, CFECAJ_COFFRE_DEPOSANT)
SELECT v.i, DATEADD(day, -2, @aujourdhui), ''1990P14101'', v.d, ''1'', ''BANCR'', DATEADD(day, -2, CONVERT(date, @aujourdhui)), ''Etude MANDAUN'', (SELECT TOP (1) MNDPC_NOM_COFFRE FROM jeu.MandataireNommeV2 WHERE MNDPC_ID_MNDPC = 1400551) FROM (VALUES (9720011, 9720011), (9720012, 9720012)) AS v (i, d);
', N'@aujourdhui datetime', @aujourdhui;
-- Le document de 9720011 est aux archives (DematMandataires : GDRG_NUM_DOCUMENT = CFECAJ_GUID_VIDIGED) ; celui de 9720012 n'y est pas (lot 24 du plan-30d57fd7).
UPDATE jeu.DepotMandataireV2 SET CFECAJ_GUID_VIDIGED = '24240000-0000-4000-8000-000009720011' WHERE CFECAJ_ID_CFECAJ = 9720011;
INSERT INTO v2.GED_RIG (GDRG_NUM_DOCUMENT, GDRG_EXTENSION, GDRG_LOGIN_NT_ARCHIVAGE, GDRG_DATE_ARCHIVAGE) VALUES ('24240000-0000-4000-8000-000009720011', 'pdf', 'banc', GETDATE());
