-- REF-117 : DEUX CODES QUE LA DEMANDE AU CASIER JUDICIAIRE NATIONAL PORTE (lot 17 du plan-9ec7f16d, 24/12/2026).
-- apres: REF-002
--
-- REF-002 les avait laisses de cote : rien ne les lisait. Serveur/Socle/Echanges/CasierJudiciaireNational.cs les ecrit dans chaque ligne envoyee :
--   CODE_GREFFE.R_CODEGREFFE_CODE_CJN   l'identifiant du greffe demandeur au casier (32 greffes sur 275 dans RIG_DEV) ;
--   PAYS.R_PAYS_CODE_PAYS_NUM           le code du pays de naissance, sur trois chiffres.
-- L'import (Serveur/Import/ReglesReferentiels.cs) les remplit. Une base deja importee les garde vides jusqu'a son prochain import : sans identifiant du greffe,
-- aucune demande ne part et le journal technique le dit.
ALTER TABLE ref.Greffe ADD CodeCasierJudiciaire nvarchar(15) NULL;
ALTER TABLE ref.Pays ADD CodeNumerique nvarchar(3) NULL;
