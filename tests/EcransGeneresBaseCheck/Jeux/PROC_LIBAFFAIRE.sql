-- Jeu de LecteurAffairesVerrouillees et EcrivainAffairesVerrouillees (« Libérer une affaire », PROC_LIBAFFAIRE), lot 4 du plan
-- « RIG v3 100 % fonctionnel » (plan-676a4b19). Identifiants 14xx xxx. AFFAIRE aux types de RIG_DEV (lu le 26/11/2026).
-- L'utilisateur qui tient l'affaire est un compte de la V3 (UTILISATEUR -> soc.Compte, REC-017), retrouve par soc.Compte.IdV2.
--   1400851 LIB ALPHA : tenue par le compte IdV2 1400951, deux demandes -> « Avec une demande » ;
--   1400852 LIB BETA : tenue par le compte IdV2 1400952, sans demande -> « Sans demande » ;
--   1400853 LIB GAMMA : libre (IdCompteEnCours NULL) -> ecartee (jumeau : 1400851) ; elle porte aussi les factures et la
--           provision de l'instance 1400353 de PROC_XXAFF.sql ;
INSERT INTO soc.Compte (IdV2, CompteWindows, Nom, Prenom, Abrege, Civilite, Desactive) VALUES
    (1400951, 'banc.lib.alpha', 'ALPHA', 'Lib', 'LIBALPHA', 'MR', 0),
    (1400952, 'banc.lib.beta', 'BETA', 'Lise', 'LIBBETA', 'MME', 0);
INSERT INTO jeu.Affaire (Id, IdCompteEnCours, CreeLe, Libelle) VALUES
    (1400851, 1400951, '20260301', 'LIB ALPHA'), (1400852, 1400952, '20260302', 'LIB BETA'),
    (1400853, NULL, '20260303', 'LIB GAMMA');
EXEC sp_executesql N'
INSERT INTO jeu.Demande (Id, NumeroDemande, Etat, CodeFonction, IdAffaire) VALUES
    (1400861, ''26014000861'', ''V'', ''MJUD'', 1400851), (1400862, ''26014000862'', ''V'', ''MJUD'', 1400851);';
