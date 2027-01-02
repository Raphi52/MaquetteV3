-- « Notification à un autre greffe » (PROC_NOTIF ; NOTIF de RIG v2, lot 32 du plan-30d57fd7, 02/01/2027) : les demandes déjà saisies. Une validée, une commencée, une abandonnée (X, hors de la liste). Identifiants 9793xxx.
-- Les données des gestes : Apres/PROC_NOTIF.sql.
EXEC sp_executesql N'
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, EstEnCours) VALUES
    (9793901, ''D2600197901'', NULL, ''V'', ''NOTIF'', ''20260102'', 0), (9793902, ''D2600197902'', NULL, ''Q'', ''NOTIF'', ''20260103'', 0), (9793903, ''D2600197903'', NULL, ''X'', ''NOTIF'', ''20260104'', 0);';
