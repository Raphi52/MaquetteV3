-- apres: SOC-029_lignes-supprimees
-- SOC-031 -- LES DEPOTS, LES ACTES ET LES SURETES SUPPRIMES DANS RIG v2 (lot 28 du plan-ed72ac5b, 25/12/2026 ; modele-cible.md § 2.4).
-- Les tables DEPOT_RCS_HISTO et ACTE_DEPOSE_HISTO de RIG v2 gardent la ligne supprimee sans dire qui l'a retiree ni quand ; INSCRIPTION_HISTO dit quand, pas qui. soc.LigneSupprimee les recoit
-- telles quelles : un auteur ou un jour inconnu est NULL, jamais invente. Une ligne que la V3 range porte toujours les deux (EcrivainEcran.RangerSupprimeeAsync).
ALTER TABLE soc.LigneSupprimee ALTER COLUMN SupprimeePar nvarchar(255) NULL;
ALTER TABLE soc.LigneSupprimee ALTER COLUMN SupprimeeLe datetime2(3) NULL;
