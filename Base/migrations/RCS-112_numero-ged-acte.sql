-- RCS-112 : LE NUMERO GED D'UN ACTE DEPOSE (lot 12 du plan-9ec7f16d, 23/12/2026).
-- apres: RCS-005
--
-- ACTE_DEPOSE.ACTDP_ID_GED (« 3801W01088988 »), que RCS-005 avait laisse de cote : le bordereau d'une commande d'actes (DASL_1_IMP) l'imprime pour chaque acte
-- (Serveur\Socle\Editions\DocumentsRequisition.cs). L'import (Serveur\Import\ReglesRegistre.cs) le remplit ; une base deja importee le garde vide jusqu'a son prochain import, et le
-- bordereau laisse alors la colonne blanche, comme RIG v2 pour un acte sans numero.
ALTER TABLE rcs.ActeDepose ADD NumeroGed nvarchar(16) NULL;
