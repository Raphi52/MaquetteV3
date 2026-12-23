-- REF-106 : DEUX VALEURS DU GREFFE QUE LES LETTRES DE RECLAMATION ET DE RETOUR IMPRIMENT (lot 6 du plan-9ec7f16d, 23/12/2026).
-- apres: REF-002
--
-- REF-002 les avait laissees de cote : aucun document de la V3 ne les employait. Deux en ont besoin :
--   INFO_GREFFE.DE_VILLE_TGI          « de Grenoble » : « Président du tribunal judiciaire de ... » (lettre de retour LOT2_ARECLARET_23, _24) ;
--   CODE_GREFFE.R_CODEGREFFE_EMAIL    le courriel ou renvoyer un depot refuse (lettres ARECLAREJ, ARECLARET du lot 1).
-- L'import (Serveur/Import/ReglesReferentiels.cs) les remplit. Une base deja importee les garde vides jusqu'a son prochain import : la ville retombe alors
-- sur la forme « de <greffe> » du greffe, comme en V2 quand DE_VILLE_TGI est vide ; la ligne du courriel ne s'imprime pas.
ALTER TABLE ref.InformationGreffe ADD DeVilleTgi nvarchar(70) NULL;
ALTER TABLE ref.Greffe ADD Courriel nvarchar(128) NULL;
