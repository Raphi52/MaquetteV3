-- Jeu du LOT 24 du plan-0b5d53ce (suite, 10/12/2026) : « Gestion des comptes PC » (PROC_RELCPTEPC, frmReleveCptePC.frm). Il reprend les neuf
-- comptes PC de PROC_PCORDTRESOR.sql (joué avant : 26RJ7401 à 26RJ7409) et les fait recevoir un relevé, comme tout compte PC de RIG v2
-- (CLIEN_RELEVE_FACTURE = 1 : la liste de m_RemplirLsv les filtre ainsi, :2726 ; la V3 crée ses comptes PC ainsi, CreationPcV2.cs). Aucune
-- autre liste ne lit ce champ (PROC_GCLIENT.attendu n'en montre rien).
UPDATE rec.Client SET ReleveFacture = 1 WHERE Id BETWEEN 2470001 AND 2470009;
