-- « Comptes d'expertises » (PROC_EXPERTCOMPTES) : ses lignes sont celles de PROC_EXPERTBALANCE.sql (le jeu des cinq écrans des expertises).
-- La date limite d'une demande de consignation (frmDemConsign.frm m_CreateDC :503-525), absente des tables créées par PROC_EXPERTBALANCE.sql.
IF COL_LENGTH('v2.COMPTE_MESURE', 'CPTME_DATE_LIMITE') IS NULL ALTER TABLE v2.COMPTE_MESURE ADD CPTME_DATE_LIMITE datetime NULL;
-- La gestion du compte d'une mesure (CLI_FACTURATION\frmMesureInstruction.frm et ses fenêtres) : la TVA d'une taxation (frmTaxation.frm m_Create
-- :335-366), l'expert actif (m_remplirCboExpert :278-301), la demande liée d'un évènement (m_SupprimerLigne :2123-2159), types de RIG_DEV.
IF COL_LENGTH('v2.COMPTE_MESURE', 'CPTME_MONTANT_TVA') IS NULL ALTER TABLE v2.COMPTE_MESURE ADD CPTME_MONTANT_TVA money NULL;
IF COL_LENGTH('v2.PARTICIPANT', 'PRTCP_ACTIF') IS NULL ALTER TABLE v2.PARTICIPANT ADD PRTCP_ACTIF bit NULL;
IF COL_LENGTH('v2.EVENEMENT_PROCEDURE', 'EVNPR_ID_CPTME_LIE') IS NULL ALTER TABLE v2.EVENEMENT_PROCEDURE ADD EVNPR_ID_CPTME_LIE int NULL;
-- La mesure 2001E26015 (2626015, instance 2001R26002, partie GAMMA 2626033), sans écriture au débit ni au crédit (son solde reste 0 pour les
-- .recherches) : deux experts, EXPERT DEUX inactif puis EXPERT TROIS actif (le défaut : le premier actif) ; deux demandes de consignation de
-- GAMMA, la DCI 2626081 de 400 du 02/08/2001 et la DCC 2626082 de 300 du 01/09/2001 (ni crédit ni débit : les autres écrans ne les lisent pas).
-- Les évènements des opérations, comme RIG_DEV (lu le 11/12/2026 : DCI EXDCI, DCC EXDCC, DVA EXDVA, TAXE* EXORDOTAXE, VA EXVA, DECONS EXDECONS ;
-- OP et PFE sans évènement).
EXEC sp_executesql N'
INSERT INTO v2.PARTICIPANT (PRTCP_ID_PRTCP, PRTCP_ID_MSINS, PRTCP_NOM, PRTCP_CIVILITE, PRTCP_TYPE_PARTICIPANT, PRTCP_QUALIF_PROFESSION, PRTCP_ACTIF) VALUES
    (2626042, 2626015, ''EXPERT DEUX'', ''MME'', ''EXP'', ''ARC26'', 0), (2626043, 2626015, ''EXPERT TROIS'', ''M.'', ''EXP'', ''ARC26'', 1);
INSERT INTO v2.TYPE_OPERATION (R_TYPEOPERAT_VALEUR, R_TYPEOPERAT_SIMPLIFIE_EDIT, R_TYPEOPERAT_CODE_EVE_PRO)
SELECT v, s, c FROM (VALUES (''DCI'', ''demande de consignation initiale'', ''EXDCI''), (''DCC'', ''demande de consignation comp.'', ''EXDCC''),
    (''DVA'', ''demande de versement d''''un acompte'', ''EXDVA''), (''TAXEINF'', ''taxation des frais inf. consi.'', ''EXORDOTAXE''),
    (''TAXEEGA'', ''taxation des frais égaux consi.'', ''EXORDOTAXE''), (''TAXESUP'', ''taxation des frais sup. consi.'', ''EXORDOTAXE''),
    (''OP'', ''ordre de paiement'', NULL), (''PFE'', ''paiement frais'', NULL)) AS t(v, s, c)
WHERE NOT EXISTS (SELECT 1 FROM v2.TYPE_OPERATION WHERE R_TYPEOPERAT_VALEUR = t.v);
INSERT INTO v2.CODE_EVE_PRO (R_CODEEVEPRO_VALEUR, R_CODEEVEPRO_LIBELLE_ECRAN, R_CODEEVEPRO_SIMPLIFIE_EDIT)
SELECT v, l, s FROM (VALUES (''EXDCI'', ''Demande de consignation init.'', ''demande de consignation initiale''),
    (''EXDCC'', ''Demande de consignation comp.'', ''demande de consignation complémentaire''),
    (''EXDVA'', ''Demande de versement acompte'', ''demande de versement d''''un acompte''), (''EXORDOTAXE'', ''Ordonnance de taxe'', ''ordonnance de taxe''),
    (''EXVA'', ''Versement d''''un acompte'', ''versement d''''un acompte''), (''EXDECONS'', ''Déconsignation'', ''déconsignation'')) AS t(v, l, s)
WHERE NOT EXISTS (SELECT 1 FROM v2.CODE_EVE_PRO WHERE R_CODEEVEPRO_VALEUR = t.v);
INSERT INTO v2.COMPTE_MESURE (CPTME_ID_CPTME, CPTME_ID_MSINS, CPTME_ID_PRT, CPTME_TYPE_OPERATION, CPTME_DATE, CPTME_DATE_LIMITE, CPTME_MONTANT_TTC, CPTME_ACQUITTE) VALUES
    (2626081, 2626015, 2626033, ''DCI'', ''20010802'', ''20010817'', 400, 0), (2626082, 2626015, 2626033, ''DCC'', ''20010901'', ''20010916'', 300, 0);
';
