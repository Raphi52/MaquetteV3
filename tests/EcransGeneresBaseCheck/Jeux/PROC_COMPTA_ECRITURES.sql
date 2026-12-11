-- Jeu de LecteurEcrituresComptables et EcrivainEcrituresComptables (« Saisie des écritures », PROC_COMPTA_ECRITURES), lot 23 du plan-0b5d53ce
-- (10/12/2026). Les pièces, journaux, comptes et compteurs sont ceux du jeu commun de la comptabilité, PROC_CLOTJOURNAUX.sql.
-- 11/12/2026 : l'équilibrage et le contrôle de la TVA ventilée (frmComptaEcritures.frm cmdEquilibrer :988-1114, m_VerifVentilTVA :3325-3430)
-- demandent un compte de charge qui a un taux de TVA : 60623000, au taux DL15D20 de PROC_ARTTVA.sql (1500101 : 20 %, compte 44566000, joué
-- avant ; ses gestes ne le touchent pas). Ses pièces s'écrivent en 2090 (L23E90) : les listes et les numéros de L23EX ne bougent pas.
SET NOCOUNT ON;
EXEC sp_executesql N'
INSERT INTO v2.COMPTA_COMPTE (CCPTE_NUMERO_COMPTE, CCPTE_LIBELLE, CCPTE_NATURE, CCPTE_CENTRALISABLE, CCPTE_POINTABLE, CCPTE_SENS_SAISIE, CCPTE_DATE_SOMMEIL, CCPTE_ID_TVA)
VALUES (''60623000'', ''Achats avec TVA banc 23'', ''CHA'', 0, 0, ''D'', NULL, 1500101);
';
-- 11/12/2026 : le transfert vers SAGE (PIECE.cls:296-368) : EXPRESSO_TYPE_COMPTA (« EXPRESSO » par défaut) et SAGE_IMPORT_PATH, que les blocs
-- 17 à 20 changent (« reglage: » ne fait que mettre à jour une ligne qui existe) ; le bloc 20 remet « EXPRESSO ».
INSERT INTO soc.Reglage (Code, Libelle, Valeur)
SELECT c, 'Banc EcransGeneresBase lot 23 (plan-0b5d53ce)', v FROM (VALUES ('EXPRESSO_TYPE_COMPTA', 'EXPRESSO'), ('SAGE_IMPORT_PATH', '')) AS r (c, v)
WHERE NOT EXISTS (SELECT 1 FROM soc.Reglage AS x WHERE x.Code = r.c);
