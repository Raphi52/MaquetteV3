-- « Registres du RCS » (PROC_REGR de RIG v2, lot 24 du plan-9ec7f16d, 24/12/2026) : les demandes deja editees. Un registre certifie, un des depots d'actes, un commence. Les gestes : Apres/PROC_REGR.gestes.
EXEC sp_executesql N'
INSERT INTO v2.DEMANDE (DMND_ID_DMND, DMND_NUM_DEMANDE, DMND_NOM, DMND_ETAT_DEMANDE, DMND_CODE_PROSS, DMND_DATE_CREATION, DMND_EN_COURS) VALUES
    (2740001, ''D2600274001'', ''Registre des formalités certifié : du F26/000001 au F26/000009'', ''V'', ''REGR'', ''20260103'', 0),
    (2740002, ''D2600274002'', ''registre des dépôts d''''actes'', ''V'', ''REGR'', ''20260102'', 0), (2740003, ''D2600274003'', NULL, ''Q'', ''REGR'', ''20260101'', 0);
INSERT INTO v2.LIGNE_EDITION (LGEDT_ID_LGEDT, LGEDT_ID_DMND, LGEDT_CODE_MODELE_DOC) VALUES (2740001, 2740001, ''LCHRORC_3_IMP''), (2740002, 2740001, ''CORRINT_1_IMP''), (2740003, 2740002, ''PDAS_1_IMP'');';
