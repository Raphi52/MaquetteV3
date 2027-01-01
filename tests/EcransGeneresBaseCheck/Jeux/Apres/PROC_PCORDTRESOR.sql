-- Les réglages des demandes au Trésor posés par Apres/PROC_ORDOTPG.sql, retirés : « Valider la demande » (Apres/PROC_PCORDTRESOR.gestes) se joue sur les valeurs par défaut (POP4, OP2).
DELETE FROM soc.Reglage WHERE Code LIKE 'ORDOTPG[_]%';
