-- Le banc ne donne à l'agent que BORENV, la première fonction de l'écran : les trois autres gestes demandent la leur. banc.l4.sansdroit n'a que BORENV : il prépare, il ne supprime pas.
INSERT INTO soc.Fonction (Code, Libelle, TypeV2, Comptabilite) SELECT v.c, v.c, 'DLL', 0 FROM (VALUES ('BORCOR'), ('TRANSBOD'), ('XXBORENV')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM soc.Fonction WHERE Code = v.c);
INSERT INTO soc.RoleFonction (Role, Fonction) SELECT 'BANC', v.c FROM (VALUES ('BORCOR'), ('TRANSBOD'), ('XXBORENV')) AS v (c) WHERE NOT EXISTS (SELECT 1 FROM soc.RoleFonction WHERE Role = 'BANC' AND Fonction = v.c);
IF NOT EXISTS (SELECT 1 FROM soc.RoleFonction WHERE Role = 'BANC_L4' AND Fonction = 'BORENV') INSERT INTO soc.RoleFonction (Role, Fonction) VALUES ('BANC_L4', 'BORENV');
