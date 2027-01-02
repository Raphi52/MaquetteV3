-- « Statistiques des nantissements » : les inscriptions, mentions, radiations et états de PROC_ETATEND.sql et PROC_RRME.sql. Ici, l'état complet de 1988 : 14 types hors H et Y, qui comptent à part.
EXEC sp_executesql N'
INSERT INTO jeu.LigneEditionV2 (LGEDT_ID_LGEDT, LGEDT_ID_DMND, LGEDT_CODE_MODELE_DOC, LGEDT_DATE_EDT) VALUES (5028301, 5028101, ''ITREU_2_IMP'', ''1988-06-01T10:00:00'');
INSERT INTO v2.PRECISER_SELECTION (X_SLCTN_ID_LGEDT, X_SLCTN_TYPE) SELECT 5028301, t FROM (VALUES (''A''), (''C''), (''D''), (''E''), (''I''), (''L''), (''N''), (''O''), (''P''), (''R''), (''S''), (''T''), (''V''), (''W''), (''H''), (''ADRESSE'')) AS x(t);';
