-- Les dossiers 14304xx de Jeux/PROC_SURV.sql ont ici leur siege et leur dirigeant : sans eux, RIG v2 bloque la ligne (« absence dirigeants », « adresse établissement référent »,
-- TreeViewDossiersRCS.LoadDossierRCS), et la console ne relance que les dossiers coches d'office (lot 10 du plan-9ec7f16d, 23/12/2026). Poses avant les gestes : Jeux/PROC_SURV.sql est lu par d'autres jeux.
SET IDENTITY_INSERT rcs.Adresse ON;
INSERT INTO rcs.Adresse (Id, NumeroVoie, NomVoie, CodePostal, Localite, Pays) SELECT Id, '4', 'Rue du Banc', '38000', 'GRENOBLE', 'FRA' FROM rcs.Dossier WHERE Id BETWEEN 1430401 AND 1430409;
SET IDENTITY_INSERT rcs.Adresse OFF;
INSERT INTO v2.ETABLISSEMENT (ETBLS_ID_ETBLS, ETBLS_ID_ADRBS, ETBLS_ID_DSRCS, ETBLS_TYPE_ADRESSE, ETBLS_SUPPRIME, ETBLS_NUM_ORDRE) SELECT Id, Id, Id, 'SPM', 0, 1 FROM rcs.Dossier WHERE Id BETWEEN 1430401 AND 1430409;
INSERT INTO v2.DIRIGEANT (DRGNT_ID_DRGNT, DRGNT_ID_DSRCS, DRGNT_NUM_ORDRE, DRGNT_SUPPRIME, DRGNT_FONCTION_DIRIGEANT, DRGNT_ID_ADRBS) SELECT Id, Id, 1, 0, 'PRPM', Id FROM rcs.Dossier WHERE Id BETWEEN 1430401 AND 1430409;
