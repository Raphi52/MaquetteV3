-- « Registres du RCS » (PROC_REGR de RIG v2, lot 24 du plan-9ec7f16d, 24/12/2026) : les demandes deja editees. Un registre certifie, un des depots d'actes, un commence. Les gestes : Apres/PROC_REGR.gestes.
EXEC sp_executesql N'
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, EstEnCours) VALUES
    (2740001, ''D2600274001'', ''Registre des formalités certifié : du F26/000001 au F26/000009'', ''V'', ''REGR'', ''20260103'', 0),
    (2740002, ''D2600274002'', ''registre des dépôts d''''actes'', ''V'', ''REGR'', ''20260102'', 0), (2740003, ''D2600274003'', NULL, ''Q'', ''REGR'', ''20260101'', 0);
INSERT INTO jeu.LigneEditionV2 (LGEDT_ID_LGEDT, LGEDT_ID_DMND, LGEDT_CODE_MODELE_DOC) VALUES (2740001, 2740001, ''LCHRORC_3_IMP''), (2740002, 2740001, ''CORRINT_1_IMP''), (2740003, 2740002, ''PDAS_1_IMP'');';
-- Lot 11 du plan-30d57fd7 : chaque registre est une fonction de RIG v2 (soc.Droit) ; le role de l'agent du banc a les deux nouvelles.
INSERT INTO soc.Fonction (Code, Libelle, TypeV2) SELECT x.c, x.l, 'PROCVB6' FROM (VALUES ('REGE', N'Registre général de l''endettement'), ('VCJNETAT', N'Casiers judiciaires par état')) AS x(c, l)
    WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = x.c);
INSERT INTO soc.RoleFonction (Role, Fonction) SELECT 'BANC', x.c FROM (VALUES ('REGE'), ('VCJNETAT')) AS x(c) WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction WHERE Role = 'BANC' AND Fonction = x.c);
