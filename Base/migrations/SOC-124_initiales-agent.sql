-- SOC-124 : LES INITIALES DE L'AGENT (lot 24 du plan-9ec7f16d, 23/12/2026).
-- apres: SOC-001_comptes
--
-- SOC-001 les avait laissees de cote : aucun document de la V3 ne les employait. Le registre chronologique les imprime a
-- chaque formalite (UTILISATEUR.UTLST_INITIALES, trois lettres au plus). Une sur deux n'est pas « premiere lettre du prenom,
-- premiere lettre du nom » (MCL, HSI...) : elles se reprennent, elles ne se calculent pas. Vide pour un compte cree par la
-- V3 et sur une base deja reprise : le document retombe alors sur ces deux premieres lettres.
ALTER TABLE soc.Compte ADD Initiales nvarchar(50) NULL;   -- UTLST_INITIALES
