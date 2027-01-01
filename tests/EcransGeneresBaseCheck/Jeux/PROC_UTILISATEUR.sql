-- « Comptes des agents » (LecteurComptes.cs, EcrivainComptes.cs ; lot 26 du plan-30d57fd7). Aucun compte ACTIF DU GREFFE ici : « Droits Expresso » et cet écran montrent tous ceux du banc.
--   l26.parti  désactivé, un rôle, jamais agi -> se supprime ; l26.auteur désactivé, a fait une demande -> ne se supprime pas (jumeau) ; l26.amitel compte d'Amitel, agent des blocs « agent: ».
-- LA CONSULTATION d'un rôle réservé à Amitel, pour les refus ; L26_AGENT et L26_LECTURE, libres (jumeaux).
INSERT INTO soc.Role (Nom, Libelle, ReserveAmitel, ReserveAdministrateur) VALUES ('L26_AGENT', 'Agent du registre', 0, 0), ('L26_AMITEL', 'Exploitation', 1, 0), ('L26_LECTURE', 'Lecture seule', 0, 0), ('L26_VIDE', 'À supprimer', 0, 0);
INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite, ReserveAmitel) VALUES ('L26OUVRIR', 'Ouvrir un dossier', 'DLL', 0, 0), ('L26CAISSE', 'Tenir la caisse', 'DLL', 1, 0), ('L26EXPLOIT', 'Exploitation', 'DLL', 0, 1);
INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('L26_AGENT', 'L26OUVRIR'), ('L26_AMITEL', 'L26EXPLOIT'), ('L26_VIDE', 'L26OUVRIR');
SET IDENTITY_INSERT soc.Compte ON;
INSERT INTO soc.Compte (Id, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
SELECT v.Id, v.Compte, v.Nom, v.Prenom, v.Abrege, v.Civilite, b.CodeGreffe, b.IdService, v.Desactive, v.Amitel, 0
FROM (VALUES (2600101, 'l26.parti', 'PARTI', 'Nina', 'L26PAR', 'MME', 1, 0), (2600102, 'l26.auteur', 'AUTEUR', 'Omar', 'L26AUT', 'MR', 1, 0), (2600103, 'l26.amitel', 'AMITEL', 'Paula', 'L26AMI', 'MME', 0, 1)) AS v (Id, Compte, Nom, Prenom, Abrege, Civilite, Desactive, Amitel)
CROSS JOIN (SELECT CodeGreffe, IdService FROM soc.Compte WHERE CompteWindows = 'banc.ecrans') AS b;
SET IDENTITY_INSERT soc.Compte OFF;
INSERT INTO soc.CompteRole (IdCompte, Role) VALUES (2600101, 'L26_AGENT'), (2600101, 'L26_VIDE'), (2600102, 'L26_AGENT'), (2600103, 'BANC');
INSERT INTO jeu.Demande (Id, NumeroDemande, Nom, Etat, CodeFonction, CreeLe, EstEnCours, IdCompte) VALUES (2600101, 'D2600260101', 'PM AUTEUR', 'V', 'MOD', '20261215', 0, 2600102);
