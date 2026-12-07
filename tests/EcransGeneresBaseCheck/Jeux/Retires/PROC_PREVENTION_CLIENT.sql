-- Fixture SANS ECRAN, jouee a son rang dans l'ordre des noms (Jeux/Retires, sans .attendu) : le refus « prévention » de la suppression d'un
-- compte (frmListeClients.frm:635 ; PROC_GCLIENT.gestes, bloc 12). La prévention 2026PV0160 du jeu PROC_ORDOSIGN (« PREVENTION DU BANC OS20 »,
-- PREVE_ID_PREVE 2000160) recoit ici le compte PC 2100124 (SUPCLI05). Un LIEN par UPDATE, et non une prevention inseree : PROC_MPC.attendu
-- liste TOUTES les preventions (sans leur client, cf. PROC_GCLIENT.sql), donc une prevention de test y ferait entrer une ligne.
-- Ce jeu se trie apres PROC_NPC.sql (qui ajoute PREVE_ID_CLIEN) et apres PROC_ORDOSIGN.sql (qui insere la prevention).
UPDATE v2.PREVENTION SET PREVE_ID_CLIEN = 2100124 WHERE PREVE_ID_PREVE = 2000160 AND PREVE_NUM_PRV = '2026PV0160';
