-- Les maquettes des etats d'endettement (RIG_DEV, PARAMETRE_EDITION, lues le 24/12/2026), que PROC_GESTDATE.gestes edite : lot 25 du plan-9ec7f16d. Le Kbis est celui de
-- PROC_GCONV.sql ou PROC_IPE.sql ; LOT2_CERT_NON_FAILLI n'existe pas a RIG_DEV : RIG v2 se passe alors du certificat (OPE_DATE_TRAVAIL.cs:283-284).
-- Les colonnes de RIG_DEV que les autres jeux n'ont pas.
EXEC sp_executesql N'
INSERT INTO jeu.ParametreEditionV2 (PRMED_CODE, PRMED_LIBELLE, PRMED_LISTE, PRMED_NOMBRE_EXEMPLAIRES, PRMED_READ_ONLY, PRMED_IMPRESSION)
SELECT p.Code, p.Libelle, p.Liste, 1, 0, 1 FROM (VALUES
    (''LOT2_RECAP_INS_1_IMP'', N''récapitulatif inscription'', ''<PARAMETRES CODE_MAQUETTE="LOT2_RECAP_INS_1_IMP" TYPE_GENERATION="FUSION_RIG" />''),
    (''LOT2_ETAT_END_RSM'', N''Etat d''''endettement par débiteur'', ''<PARAMETRES CODE_MAQUETTE="LOT2_ETAT_END_RSM" CODE_PROCESSUS="ETAT_ENDETTEMENT" TYPE_GENERATION="FUSION_RIG" TYPE_PAPIER="SECURISE" />''),
    (''LOT2_ETAT_END_BATEAU'', N''Etat d''''endettement par bateau HM'', ''<PARAMETRES CODE_MAQUETTE="LOT2_ETAT_END_BATEAU_HM" CODE_PROCESSUS="ETAT_ENDETTEMENT" TYPE_GENERATION="FUSION_RIG" />'')) AS p (Code, Libelle, Liste)
WHERE NOT EXISTS (SELECT 1 FROM jeu.ParametreEditionV2 AS e WHERE e.PRMED_CODE = p.Code);
IF NOT EXISTS (SELECT 1 FROM soc.Reglage WHERE Code = ''GESTDATE_EDIT_LETTRE_ENVOI'') INSERT INTO soc.Reglage (Code, Libelle, Valeur) VALUES (''GESTDATE_EDIT_LETTRE_ENVOI'', N''Récapitulatif avec les états libérés'', ''1'');
';
