# Lot 23 du plan-30d57fd7 : les tirages de DCA, DAS, CINS et DEPPCM (31/12/2026)

Ce que RIG v2 a changé depuis le 31/08/2026 est porté (`changements-v2.md`) ; ces tirages disent si le reste du geste écrit les mêmes lignes que RIG v2 2026.6.6.

## Comment les demandes sont tirées

Toutes les demandes validées depuis le 01/09/2026, quand il y en a peu, plus un tirage au hasard :

```sql
SELECT TOP 20 DMND_ID_DMND FROM DEMANDE
WHERE DMND_CODE_PROSS = '<code>' AND DMND_DATE_VALIDATION >= '20250101' AND DMND_DATE_VALIDATION < '20260325'
ORDER BY HASHBYTES('MD5', CONCAT('<graine>', DMND_ID_DMND))
```

RIG_DEV n'a presque plus de vraies demandes après mars 2026. Validées depuis le 01/09/2026 : DAS 12, CINS 4, DCA 4, DCADEMAT 123, DEPPCM 0, RSURV 0.

## Résultat

Deux passages au plus par écran, puis un dernier pour DAS, CINS et DEPPCM ; le chiffre reste celui du dernier passage.

| Code | Rejouées | Sans écart | Non rejouables | Ce qui reste |
|---|---|---|---|---|
| DCA (guichet) | 24 | 18 (75 %) | 0 | voir plus bas |
| DCADEMAT | 28 | 24 (86 %) | 0 | voir plus bas |
| DAS | 22 | 9 (41 %) | 10 | voir plus bas |
| CINS | 22 | 7 (32 %) | 2, et 1 refusée | voir plus bas |
| DEPPCM | 18 | 0 (0 %) | 2 ; 4 des 18 refusées | deux défauts trouvés par ce passage, corrigés depuis, non remesurés |
| RSURV | — | — | — | aucune demande depuis la livraison ; relances non rejouées dans ce lot |

Au deuxième passage de DCA et DCADEMAT, l'outil a rejoué un jeu déjà servi : le « numéro du dépôt annulé » (52 demandes) désignait le dépôt créé par le premier passage. Les chiffres du tableau sont ceux sans cet effet.

Les demandes DAS non rejouables (7058249, 7058251, 7058255, 7058260, 7058265, 7091869, 7091886, 7091991, 7091994, 7091995) n'ont que leur en-tête dans la copie. Les CINS D2634100095 et D2634400060 sont vidées dans RIG_DEV.

## Écarts, cause par cause

| Code | Demandes | Écart | Cause |
|---|---|---|---|
| DEPPCM | 14 | la liste du lot n'a pas de maquette | **défaut V3, corrigé** (`EcrivainDepotsPcEnMasse.cs`) : 1 290 listes sur 1 290 l'ont dans RIG_DEV |
| DEPPCM | 7 | date du dépôt | **défaut V3, corrigé** (`DepotsPcV2.cs`) : RIG v2 prend la date de l'événement (OPE_DEPOT.cs:193) ; si l'agent tape la date avant le code, il garde le jour, ce que la V3 ne distingue pas |
| DEPPCM | 2 | commentaire de la facture vide | à reprendre |
| DEPPCM | 4 | refus : « n'a pas de pièce numérisée » | déposant d'une pièce sur les codes 4RCP, 4RAPFM et 4INV (deux fois) ; à reprendre |
| DAS | 7013245, 7018469, 6994911 | frais de réclamation et leurs articles | réglage DCA_INPI_CODE_ARTICLE_RECLAM passé à « - » depuis ; l'outil les saisit désormais, non remesuré |
| DAS | 6589225, 6693813, 6654847 | même cause, plus la lettre de réclamation (courriel, second envoi) et, pour 6654847, une description retouchée | à reprendre pour la lettre |
| DAS | 6596755, 6708783 | V3 facture un dépôt que RIG v2 ne facture pas | dépôt « suite à OPE » au guichet |
| DAS | 7058267, 7058256 | tarif 26-RCDAS au lieu de 26-RIMPO ; file et références | à reprendre |
| DAS | 7021360 | un courriel de plus, sur la lettre d'envoi | à reprendre |
| DAS | 6552896, 6542679 | nom sur l'article | société renommée depuis |
| CINS | D2502300832, D2503400997, D2506500900 | « NOTRE GREFFE » au débiteur | non écrit par la V3 ; à reprendre |
| CINS | D2526500551, D2600600610 | rang et source des éditions, adresse | inscription dans un lot : le rang dépend des autres lignes du lot |
| CINS | D2524500643, D2519900545 | adresse du destinataire | fiche client changée depuis |
| CINS | D2517400762 | 7 éditions au lieu de 4 | éditions refaites par l'agent |
| CINS | D2511900894 | 802 en trop | frais postaux ; à reprendre |
| CINS | D2531800925, D2632300111 | nom du débiteur, rapport, prix total | à reprendre |
| CINS | D2502900627 (6), D2603600646 (3) | écarts comptés, détail non imprimé | l'outil n'imprime que les trois premiers de chaque colonne ; à reprendre |
| CINS | D2629200324 | 10 colonnes | demande d'essai de RIG_DEV (« SARL TEST LOT CINSM »), sans édition |
| DCA | 6797729, 6924558, 6564082, 7036791, 7038226, 7038273 | adresse changée, éditions refaites, numéros échangés, diligence ADCA, tarif BODACC | 7036791 et 7038226 : RIG v2 attend aussi cette diligence (ControleValidationDca.cs:497-506) |
| DCADEMAT | 6902752, 6755491, 6631521, 7050458 | tarif des réclamations, adresse de facture, commune du BODACC, dirigeant absent | à reprendre |
