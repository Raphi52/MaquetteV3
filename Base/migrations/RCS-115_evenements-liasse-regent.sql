-- RCS-115 : LES EVENEMENTS D'UNE LIASSE REGENT (lot 15 du plan-9ec7f16d, 24/12/2026).
-- apres: RCS-005_registre
--
-- CODE_EVENEMENT_RCS.R_CODEEVENEM_VALEUR_NFEAI_EMIS : l'evenement (ou les evenements, « 29P;29M ») de la norme que declenche un code du registre.
-- Lu par Serveur/Socle/Echanges/LiassesRegent.cs. Une base deja importee le garde vide jusqu'a son prochain import.
ALTER TABLE rcs.TypeEvenementRegistre ADD EvenementsNfeaiEmission nvarchar(32) NULL;
