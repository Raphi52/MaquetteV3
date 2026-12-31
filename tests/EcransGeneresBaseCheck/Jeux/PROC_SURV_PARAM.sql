-- PROC_SURV_PARAM, « Réglages des surveillances » (lot 23 du plan-30d57fd7, 31/12/2026). Deux surveillances à soi, dans un groupe à soi INACTIF : la console et les relances des autres jeux ne les voient pas.
-- SREGLA : gestion RELROF, tous les réglages que RIG v2 montre, sauf MotifDateDissolution et NbEditionBdx (absents : lus, jamais créés). SDIVBE48 : une divergence, sans délai de radiation.
INSERT INTO rcs.GroupeDiligence (GestionDiligence, Code, Libelle, Ordre, EstActif) VALUES ('RELROF', 'Banc23', 'Surveillances du banc 23', 9, 0);
INSERT INTO rcs.NatureDiligence (Code, Libelle, GroupeDiligence, GestionDiligence, EstActif) VALUES ('SREGLA', 'Surveillance réglée du banc 23', 'Banc23', 'RELROF', 1), ('SDIVBE48', 'Divergence du banc 23', 'Banc23', 'RELROF', 1);
INSERT INTO rcs.ReglageDiligence (Niveau, GroupeDiligence, Nom, Valeur) VALUES ('Groupe', 'Banc23', 'LettreProcureurParDefaut', '0'), ('Groupe', 'Banc23', 'DelaiInjonction', 'Mois=2');
INSERT INTO rcs.ReglageDiligence (Niveau, NatureDiligence, CodeProcessus, Ordre, TypeParametre, Nom, Valeur) VALUES
    ('Nature', 'SREGLA', 'SURV', NULL, 'ParamMetier', 'VisibleConsole', '1'), ('Nature', 'SREGLA', 'SURV', NULL, 'ParamMetier', 'ArticlesLoi', 'R. 123-125'), ('Nature', 'SREGLA', 'SURV', NULL, 'ParamMetier', 'ReglesMetier', ''),
    ('Nature', 'SREGLA', NULL, NULL, 'Metier', 'SansRelance', '0'), ('Nature', 'SREGLA', NULL, NULL, 'Metier', 'IsTypeInscriptionMof', '1'),
    ('Nature', 'SREGLA', 'RSURV', 1, 'Metier', 'DelaiRelance', 'Mois=3'),
    ('Nature', 'SREGLA', 'MOFSURV', NULL, 'CritereMetier', 'MotifDateRadiation', 'BLOCAGE'), ('Nature', 'SREGLA', 'MOFSURV', NULL, 'CritereMetier', 'MotifDateCessation', 'AVERTISSEMENT'),
    ('Nature', 'SREGLA', 'MOFSURV', NULL, 'CritereMetier', 'MotifDernierDepotComptes', 'AUCUN'), ('Nature', 'SREGLA', 'MOFSURV', NULL, 'CritereMetier', 'DelaiLeveeMention', '60'),
    ('Nature', 'SREGLA', 'MOFSURV', NULL, 'CritereMetier', 'SeulementDejaRelanceParDefaut', '0'),
    ('Nature', 'SREGLA', 'MOFSURV', NULL, 'Maquette', 'NbEditionMof', '2'), ('Nature', 'SREGLA', 'MOFSURV', NULL, 'Maquette', 'NbEditionRof', '7'), ('Nature', 'SREGLA', 'MOFSURV', NULL, 'Maquette', 'NbEditionKbis', '0'),
    ('Nature', 'SREGLA', 'MOFSURV', NULL, 'Maquette', 'EnvoiCoffreFort', '0'),
    ('Nature', 'SDIVBE48', 'RSURV', 1, 'Metier', 'DelaiRelance', 'Mois=1');
