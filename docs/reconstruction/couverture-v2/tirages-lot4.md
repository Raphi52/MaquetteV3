# Lot 4 du plan-30d57fd7 : les tirages de MA1, MB2, XDAS, MY, DPR, MAC et XDCA (28/12/2026)

Écrans : « Modification d'un commerçant » (PROC_MA1 : MA1, MAC), « Modification d'une société » (PROC_MB1 : MB2, MY), « Correction d'un dépôt d'actes »
(PROC_XDAS), « Correction d'un dépôt de comptes » (PROC_XDCA), « Ordonnances à signer » (PROC_ORDOSIGN : DPR). Chaque demande est tirée dans RIG_DEV, rejouée
dans la V3 et comparée colonne par colonne.

## Comment les demandes sont tirées

```sql
SELECT TOP 20 DMND_ID_DMND FROM DEMANDE
WHERE DMND_CODE_PROSS = '<code>' AND DMND_DATE_VALIDATION >= '20250101' AND DMND_ID_ACTRC IS NOT NULL AND DMND_ID_DMND NOT IN (<déjà vues>)
ORDER BY HASHBYTES('MD5', CONCAT('<graine>', DMND_ID_DMND))
```

## Le premier passage du dernier tirage (celui qui compte)

« Avec le texte ressaisi » : l'agent avait retouché la mention que RIG v2 compose ; la V3 compose la même, et son texte à lui y est ressaisi.

| Code | Graine | Sans écart | Avec le texte ressaisi | Ce qui reste |
|---|---|---|---|---|
| MA1 | `lot4-reception-5` | 15 sur 20 | 18 sur 20 (90 %) | 6892936 : articles facturés ; 6884714 : NIC effacé par l'agent |
| MB2 | `lot4-reception-5` | 11 sur 20 | 18 sur 20 (90 %) | 6781994 : devenir de l'établissement ; 6817389 : établissement gardé en ancien, et son activité |
| MAC | toute la population depuis le 01/12/2023 | 94 sur 118 | 111 sur 118 (94 %) | 6324546, 6491577, 6493885, 6506565, 6930898, 7014285 ; 6266525 non rejouable (MORCA, RMROF) |
| MY | `lot4-reception-4` | 5 sur 20 | 19 sur 20 (95 %) | 7004168 |
| XDAS | `lot4-reception-4` | 17 sur 20 | 18 sur 20 (90 %) | 6638927 excusée (dossier renuméroté six mois après) ; 6627163, 6796090 : édition au nom d'un autre agent (5 sur 484) |
| XDCA | `lot4-reception-4` | 18 sur 20 (90 %) | — | 6946448 : étape sautée (2 cas depuis 2025) ; 6790062 : édition au nom d'un autre agent |
| DPR | demandes nées d'une signature | 43 sur 46 (93 %) | — | 6813584, 6933351, 6927038 |

MAC : la population entière contient des demandes qui ont servi à corriger ; il n'en restait que 2 jamais tirées. Avant novembre 2023, RIG v2 éditait un autre
certificat (CDAS_4_IMP) : ces demandes ne se comparent plus.

## Les tirages d'avant, qui ont fait trouver des défauts

| Code | Premiers passages | Après correction |
|---|---|---|
| MA1 | 12, 11 puis 15 sur 20 | 16, 18 puis 18 |
| MB2 | 10 sur 20 | 18 |
| MAC | 14 sur 17, 7 puis 12 sur 20 | 16, 9 (certificat d'avant 2023) puis 18 |
| XDAS, XDCA | 20 et 19 sur 20 | — |

## Demandes du dernier tirage

- **MA1** : 6892936, 6703071, 6521628, 6676484, 6679525, 6689021, 6634252, 6807102, 6655955, 6873582, 6840311, 6623972, 6859373, 6863529, 6884714, 6544019, 6892667, 6616432, 6817816, 6733325
- **MB2** : 6710907, 6795404, 6947593, 6833800, 6765357, 6586797, 6994937, 6963997, 6671936, 6781994, 6905391, 6925087, 6535550, 6946413, 6945389, 6817389, 6572602, 6863414, 6726670, 6712402
- **MY** : 6833835, 6803736, 6904576, 7004168, 6663249, 6732445, 6676269, 6617702, 6728983, 7014786, 6865053, 6667699, 6521157, 6852726, 6903858, 6996678, 6881099, 6706286, 6788740, 6591414
- **XDAS** : 6627163, 6545187, 6849429, 6962113, 6699131, 6699127, 6616475, 6654776, 6644549, 6963927, 6608081, 6964382, 6638927, 6957268, 6901337, 7004227, 6796090, 6897428, 6681975, 6631587
- **XDCA** : 6753303, 6757485, 6633983, 6609611, 6946448, 6840002, 6753846, 6629445, 6719962, 6661855, 6825692, 6745463, 6679946, 6625869, 6925156, 6728789, 6811136, 6790062, 6588333, 6565709
- **MAC** : 6074621, 6105983, 6132508, 6137190, 6153899, 6176622, 6208601, 6220639, 6234521, 6253571, 6256181, 6266525, 6269510, 6270978, 6272957, 6291968, 6324546, 6351585, 6356073, 6365454, 6398214, 6409145, 6415123, 6415129, 6417564, 6434221, 6439606, 6456554, 6484024, 6491577, 6493885, 6506140, 6506565, 6517539, 6518732, 6522766, 6528113, 6555542, 6558772, 6561417, 6567556, 6567557, 6580058, 6590386, 6597365, 6601988, 6603712, 6604290, 6608174, 6625274, 6632632, 6638871, 6642840, 6647629, 6651400, 6657695, 6658167, 6662715, 6678903, 6679506, 6681632, 6695969, 6699324, 6726887, 6730584, 6734810, 6736232, 6753788, 6759577, 6773458, 6774282, 6776261, 6783818, 6788802, 6796262, 6800183, 6811340, 6849574, 6851509, 6851933, 6856182, 6857220, 6866911, 6867870, 6869050, 6870538, 6882074, 6882867, 6884903, 6897051, 6905427, 6906258, 6910209, 6914034, 6914223, 6915832, 6923064, 6923570, 6924193, 6930898, 6934833, 6937918, 6937951, 6939771, 6940122, 6945398, 6946812, 6948424, 6963633, 6974077, 6976315, 6976498, 6987359, 6988491, 6988761, 6990257, 6998801, 7014285

## Rejouer

`demandes-a-soi` charge un jeu à soi. Une prorogation (DPR) a besoin de la signature dont elle naît : chargez le jeu normal, puis complétez-le avec `--judiciaires`
(cette option REMPLACE le chargement normal, elle ne s'y ajoute pas), avant tout rejeu. Puis `rejouer-formalite` (MA1, MB2, MY, MAC), `rejouer-correction-depot`
(XDAS, XDCA) ou `rejouer-prorogation` (DPR), avec `--demandes <liste> --serveur <url> --fichier <jeu>`.

## Restés « partiel »

- **A1_T** : 13 sur 20 (6697735, 6612517, 6616427, 6603086, 6553686, 6561758, 6730055 en écart).
- **I1** : 1 sur 1, la seule validée depuis 2025.
