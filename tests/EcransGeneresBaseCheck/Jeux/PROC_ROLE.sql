-- « Rôles et droits » (LecteurRoles.cs, EcrivainRoles.cs) : ses rôles, fonctions et comptes sont ceux de PROC_UTILISATEUR.sql ; ici, un rôle sans fonction.
INSERT INTO soc.Role (Nom, Libelle, ReserveAmitel, ReserveAdministrateur) VALUES ('L26_NU', 'Sans fonction', 0, 0);
