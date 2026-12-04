-- Jeu de LecteurDroitsExpresso / EcrivainDroitsExpresso (« Droits Expresso », PROC_GESTDROITSEXP), lot 15 du plan-0b5d53ce (04/12/2026).
-- Les fonctions des menus (soc.Fonction, la reprise de PROCESSUS_ET_FONCTIONALITE de RIG_DEV lue le 04/12/2026 : PROCF_TYPE ; Comptabilite =
-- PROCF_DOMAINE & 16 ; PROCF_ONLYAMITEL). Deux ecarts VOULUS a RIG_DEV, pour les refus : CLIGESTION reservee a Amitel (jumeau : CLIRELEVE,
-- libre), LIBEREAFFAIRE de type OLD (l'ancien systeme, que les menus ne donnent pas : Utilisateur.cs:317-320 ; jumeau : GESTCOMM, EXE). JCAISSE
-- est aussi posee par Retires/PROC_JCAISSE.sql (meme ligne), d'ou les IF NOT EXISTS. ENCAISSRECH n'a pas de fonction (comme dans RIG_DEV).
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'GESTCOMM')
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) VALUES ('GESTCOMM', N'Gestion commerciale', 'EXE', 1);
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'JCAISSE')
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) VALUES ('JCAISSE', N'Journal de caisse', 'DLL', 1);
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'GESTDROITSEXP')
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) VALUES ('GESTDROITSEXP', N'Gestion des droits Expresso', 'EXE', 1);
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'REMISBQ')
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) VALUES ('REMISBQ', N'Remise en banque générale', 'EXE', 1);
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'CLIRELEVE')
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) VALUES ('CLIRELEVE', N'Relevé clients en compte', 'EXE', 1);
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'CLIGESTION')
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite, ReserveAmitel) VALUES ('CLIGESTION', N'Gestion des comptes', 'EXE', 1, 1);
IF NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = 'LIBEREAFFAIRE')
    INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) VALUES ('LIBEREAFFAIRE', N'Libération d''affaire', 'OLD', 1);

-- Les comptes (soc.Compte, la reprise d'UTILISATEUR), identifiants fixes pour les .gestes, au service et au greffe de l'agent du banc :
--   l15.caisse  actif, quatre menus directs dont deux sous leur ANCIEN nom (DROITS -> GESTDROITSEXP, BORDEREAU -> REMISBQ) -> Avec droits ;
--   l15.nouveau actif, aucun menu -> Sans droit (jumeau du precedent) ;
--   l15.admin   administrateur (hors Amitel) : liste par defaut, ses droits ne se changent que par Amitel ;
--   l15.parti   desactive, un menu -> Désactivé, hors de la liste par defaut (cboStatut « Actifs ») ; jumeau : la recherche « Inactifs » ;
--   l15.amitel  compte Amitel, agent des blocs « agent: » (role BANC) : hors de la liste par defaut (chkAmitel decoche) ; jumeau : « Amitel ».
SET IDENTITY_INSERT soc.Compte ON;
INSERT INTO soc.Compte (Id, CompteWindows, Nom, Prenom, Abrege, Civilite, CodeGreffe, IdService, Desactive, EstAmitel, EstAdministrateur)
SELECT v.Id, v.Compte, v.Nom, v.Prenom, v.Abrege, v.Civilite, b.CodeGreffe, b.IdService, v.Desactive, v.Amitel, v.Admin
FROM (VALUES (1500101, 'l15.caisse', 'CAISSE', 'Alice', 'L15CAI', 'Mme', 0, 0, 0),
             (1500102, 'l15.nouveau', 'NOUVEAU', 'Bruno', 'L15NOU', 'M.', 0, 0, 0),
             (1500103, 'l15.parti', 'PARTI', 'Chloé', 'L15PAR', 'Mme', 1, 0, 0),
             (1500104, 'l15.amitel', 'AMITEL', 'David', 'L15AMI', 'M.', 0, 1, 0),
             (1500105, 'l15.admin', 'ADMIN', 'Eva', 'L15ADM', 'Mme', 0, 0, 1))
     AS v (Id, Compte, Nom, Prenom, Abrege, Civilite, Desactive, Amitel, Admin)
CROSS JOIN (SELECT CodeGreffe, IdService FROM soc.Compte WHERE CompteWindows = 'banc.ecrans') AS b;
SET IDENTITY_INSERT soc.Compte OFF;
INSERT INTO soc.CompteRole (IdCompte, Role) VALUES (1500104, 'BANC');
-- Les droits directs de comptabilite, comme la reprise les ecrit (RepriseDroits.cs : « menu X », « menu X (ancien nom) »).
INSERT INTO soc.CompteFonction (IdCompte, Fonction, Origine, Detail) VALUES
    (1500101, 'GESTCOMM', 'comptabilite', 'menu GESTCOMM'), (1500101, 'JCAISSE', 'comptabilite', 'menu JCAISSE'),
    (1500101, 'GESTDROITSEXP', 'comptabilite', 'menu DROITS (ancien nom)'), (1500101, 'REMISBQ', 'comptabilite', 'menu BORDEREAU (ancien nom)'),
    (1500103, 'GESTCOMM', 'comptabilite', 'menu GESTCOMM'), (1500104, 'GESTCOMM', 'comptabilite', 'menu GESTCOMM');
