# Lot 11 du plan-30d57fd7 : les tirages des transformations et des formes rares (30/12/2026)

Chaque demande est tirée dans RIG_DEV, rejouée dans la V3 et comparée colonne par colonne. Quand RIG_DEV en compte moins de 20 depuis 2025, toutes sont prises.

## Comment les demandes sont tirées

```sql
SELECT TOP 20 DMND_ID_DMND FROM DEMANDE
WHERE DMND_CODE_PROSS = '<code>' AND DMND_DATE_VALIDATION >= '20250101'
ORDER BY HASHBYTES('MD5', CONCAT('lot11-1', DMND_ID_DMND))
```

## Résultat

« Avec le texte ressaisi » : l'agent avait retouché la mention que RIG v2 compose ; la V3 compose la même, et son texte à lui y est ressaisi.

| Code | Sans écart | Avec le texte ressaisi | Ce qui reste |
|---|---|---|---|
| REGE | 15 sur 15 | — | — |
| VCJNETAT | 20 sur 20 | — | — |
| PROC_GED_LIER_DJ | 20 sur 20 | — | — |
| PROC_VGED | 18 sur 20 (90 %) | — | 6595897, 6809722 |
| REPRIAC | 8 sur 10 | — | 6604907, 6755890 : seule la date de mise à jour de la caducité diffère (RIG v2 la compte depuis le jour du geste, l'essai depuis un autre jour) |
| REPRIPP2 | 1 sur 1 | — | — |
| RD2 | 2 sur 2 | — | — |
| RI1 | 3 sur 3 | — | — |
| MA2 | 2 sur 2 | — | — |
| C2 | 2 sur 2 | — | — |
| MC2 | 1 sur 1 | — | — |
| MD2B2 | 1 sur 1 | — | — |
| MD1D2 | 0 sur 3 | 3 sur 3 | — |
| MA1A2 | 0 sur 3 | 3 sur 3 | — |
| MD2 | 6 sur 16 | 14 sur 16 (87 %) | 6967769, 6521819 |
| B1_L | 9 sur 19 | — | Kbis de l'ancien exploitant (6561012, 6584730), mode d'exploitation (6535531, 6771726, 7012539), 6608674, 6811860, 6627536 ; refusées : 6647807, 6663325 |
| B1_A | 7 sur 15 | — | Kbis de l'ancien exploitant (6726882, 6605255, 6531532), état du dépôt des bénéficiaires (7002871, 6614885, 6811335), 6658625 ; refusée : 7035484 |
| B1_TA | 0 sur 3 | — | 6972879, 6561060 ; refusée : 6656091 |
| B1_TL | 1 sur 2 | — | refusée : 6663337 |
| A1_A | 2 sur 10 | — | Kbis de l'ancien exploitant (7 demandes, leur seul écart) ; 6603729 |
| A1_L | 0 sur 1 | — | 6978369 |
| MB1D1 | 12 sur 20 | 13 sur 20 | 6959179, 6724606 (dirigeants modifiés en même temps), 6764966, 6841212, 6857890, 6588143 ; refusée : 6606111 |
| MD1B1 | 7 sur 20 | — | activité réécrite, pouvoir d'engager la société, 6863390, 6982146 |
| MB1B2 | 0 sur 20 | 11 sur 20 | 6824405, 6830544, 6549302, 6904546, 6967427, 6664001, 6777237, 6592871 ; refusée : 6991868 |
| MC1 | 7 sur 20 | — | 4 refusées ; article 822 et envoi à l'INPI d'avant janvier 2025 |
| MI1 | 2 sur 3 | — | 6619455 |
| D2 | 7 sur 18 | — | plus aucune refusée (avant : 6 sans écart, 4 refusées sur une erreur 500) ; 11 avec écart, voir « Ce qui manque » |
| C1 | 0 sur 5 | 1 sur 5 (6867867, type de voie abrégé pour l'essai) | plus aucune refusée (avant : 1) ; casiers de tous les membres, clôture statutaire, état du dépôt des bénéficiaires |
| RC1 | 1 sur 3 | — | 6615158, 6840173 : dissolution abîmée dans le jeu par MC1 rejoué avant |
| RA2 | 0 sur 1 | — | 6755320 : nom tronqué par RIG v2 |
| OIPE | 0 sur 20 | — | 20 enregistrées, aucune refusée ; 9 à 13 écarts chacune, les mêmes partout : voir « Ce qui manque » |
| MB2B1 | non rejoué | — | voir « Ce qui manque » |

Écartés du tirage : A2 (3 demandes : 6559373, 6603709, 6899217), LDEC (14 sur 20, tirage d'un autre lot, voir ecrans.md) et les navires (aucun dans RIG_DEV).

## Ce qui manque

- **MB2B1** : l'écran n'enregistre que la fin de location-gérance (évènement SEPR). Sur les 46 demandes validées depuis 2025, 16 ne portent que SEPR, TEPMH, DOMID ou OCDOM ;
  les 30 autres portent en plus un transfert de siège, une dénomination, un capital, un exercice, un dirigeant… (TSSM, MSTA, DSTE, DENO, EXER, CAPI). Il faut les modifications de MB1 dans cet écran. Sur les 20 tirées : 9 simples, 11 avec d'autres
  modifications, donc 45 % au mieux aujourd'hui.
- **SURVPC** : aucune liste par date de fin de période d'observation ni par évènement attendu. 39 demandes depuis 2025, qui ne gardent ni le choix ni le résultat.
- **NOTIF** : pas d'écran pour notifier à la main un établissement à un autre greffe (lettre ANOTIF_1, Kbis, facture). 9 demandes depuis 2025.
- **SSAC2A** : la liste et la relance existent (« Relances des surveillances ») ; aucune des 33 relances depuis 2025 n'est rejouée, et la lettre de l'ancien processus n'est pas comparée.
- **Précédent exploitant du commerçant** : 6603729 (A1_A), l'ancien exploitant n'est pas repris comme dans RIG v2.
- **Kbis de l'ancien exploitant sur les autres écrans** : RIG v2 l'édite aussi, depuis 2025, pour MB1 (352), MB2 (16), B2 (12), MB1B2 (8), MD1 (7), MB2B1 (3) et MA1 (2). La V3 ne le fait que pour les immatriculations principales.
- **Longueur de la voie** : RIG v2 compte 70 caractères pour le nom de la voie seul, la V3 pour la ligne entière (numéro, type et voie). Au-delà, la V3 refuse en clair. Pour 6867867 (C1), l'essai
  abrège le type de voie (« ZA ») afin de passer sous 70 : elle n'est donc pas comptée comme identique.
- **D2** : NIC du siège non saisi (6 demandes) ; complément d'adresse dans la mention (5) ; marque « annonce BODACC » à 1 en V3 quand RIG v2 la laisse vide sans annonce (7022593, 7022928, 6941089) ;
  transfert du principal : dépôt, diffusion et adresse de l'annonce (6874323, 6634346, 6698530) ; article 833 à 116 € dans RIG v2, 115,70 € en V3 (6944532, 6978765) ; dates du transfert (6634346) ; mention retouchée (6861050).
- **C1** : RIG v2 demande le casier de tous les membres, la V3 des seuls dirigeants (6999910 : 8 contre 3 ; 7001683 : 6 contre 4) ; clôture statutaire non reprise (3 demandes) ; montant de l'annonce (6800724).
- **OIPE** : sur les 20, la facture n'est pas éditée et la demande n'est pas marquée facturée ; les deux convocations ne portent pas leur mode d'envoi (64) ; le second objet de la demande manque et son numéro
  n'est pas dans la liste des numéros. Souvent : mode de présentation des parties (19 : RA dans RIG v2, A ou R en V3), article 801 absent (8), commentaire et taux de TVA d'un article (11 et 9). Rarement : un chef de demande
  (3) ou des parties (2) en moins, désignation (2). Le numéro de recommandé que La Poste attribue diffère aussi : l'essai n'en a pas de vrai.
- **Taux sous 90 %** : les codes du tableau « Résultat » qui n'y arrivent pas, avec les demandes en cause.

## Le Kbis de l'ancien exploitant

L'immatriculation par achat ou location l'édite maintenant quand l'ancien exploitant est inscrit au greffe. Preuve : `Jeux/Apres/PROC_IMMATPP.gestes`, bloc 12 (édité) et bloc 13 (vendeur d'un autre greffe : rien),
rouge sur l'ancien code, vert sur le nouveau. Le rejeu, lui, ne le montre pas : le jeu d'essai ne porte pas le dossier des vendeurs (vérifié pour 5 d'entre eux, présents dans RIG_DEV), donc la règle
« inscrit au greffe » n'édite rien. Les chiffres d'A1_A, B1_A et B1_L ci-dessus comptent encore cet écart.

## Les autres codes n'ont pas reculé

Dix demandes au hasard par code (`HASHBYTES('MD5', CONCAT('lot11-nonreg', DMND_ID_DMND))`, validées depuis 2025), rejouées sur le code d'avant le lot et sur celui d'après.

| Code | Sans écart avant | Après | Demandes |
|---|---|---|---|
| B1_C | 9 | 8 | 7001243, 6782732, 6648392, 6856025, 6563431, 6589426, 6750696, 6796366, 6692862, 6935018 |
| A1_C | 7 | 7 | 6849108, 6846788, 6554948, 6862387, 6531794, 6779240, 6530936, 6758452, 6781100, 6773518 |
| D1 | 9 | 9 | 6865144, 6668670, 6855857, 6800997, 6602854, 6547570, 6622455, 6658295, 6933058, 6909668 |
| MB1 | 4 | 4 | 6648395, 6914212, 6720628, 6553071, 6998620, 6529601, 6498548, 6940129, 6897072, 6827845 |

B1_C 6563431 : ce n'est pas un recul. Elle porte une vente de fonds (deux mutations, deux entourages) que l'ancien outil d'essai ne comparait pas ; le nouveau la compare et montre ce que le rejeu ne saisit pas.

## Demandes tirées

- **MA1A2** : 6897813, 6747116, 6918079
- **MA2** : 6760898, 6595684
- **MB1B2** : 6654572, 6698562, 6549302, 6805690, 6991868, 6554302, 6824405, 6692700, 6556106, 6904546, 6747122, 6547624, 6967427, 6999533, 6664001, 6830544, 6796205, 6777237, 6915867, 6592871
- **MB1D1** : 6792800, 6606111, 6788726, 6851785, 6764966, 6850493, 6959179, 6770496, 6828466, 6841212, 6724606, 6857890, 6932480, 6909669, 6788729, 6824132, 6955175, 6762607, 6846786, 6588143
- **MC1** : 6799995, 6891937, 6925097, 6499780, 6728872, 6497798, 6770089, 6502263, 6696751, 6739849, 6515147, 6867011, 7000992, 6787193, 6816668, 6929705, 6503965, 6515051, 6658166, 6515110
- **MC2** : 6873572
- **MD1B1** : 6590187, 6922881, 6856991, 6696380, 6945247, 6986444, 6900005, 6639650, 6768915, 6863390, 6802920, 6572776, 6939884, 6520329, 6603882, 6696622, 6982146, 6959258, 6664688, 6490600
- **MD1D2** : 6967441, 6681653, 6546951
- **MD2** : 6619448, 6564949, 6564936, 6967769, 6701473, 6521819, 6631382, 6594483, 6604952, 6693845, 6613189, 6629742, 6883511, 6696376, 6824407, 6654426
- **MD2B2** : 6773807
- **MI1** : 6589200, 6663324, 6619455
- **MB2B1** : 6902051, 6661165, 6584805, 6613199, 6874901, 6655962, 6587742, 6599493, 6515982, 6862450, 6912236, 6968673, 6899033, 6685664, 6566579, 6515992, 6641282, 6532578, 6525819, 6981987
- **A1_A** : 6529609, 6762050, 6698933, 6534162, 6560331, 6603729, 6772801, 6526756, 6607444, 6983344
- **A1_L** : 6978369
- **A2** : 6559373, 6899217, 6603709
- **B1_A** : 6904482, 7002871, 6643738, 6568041, 6636320, 6614885, 6658625, 7016462, 6831109, 6726882, 6605255, 6831107, 6531532, 7035484, 6811335
- **B1_L** : 6561012, 6584730, 6608674, 6627536, 6621457, 7018850, 6814541, 6716129, 6905407, 6535531, 6811860, 6771726, 6878483, 6881164, 6998579, 6647807, 6525283, 7012539, 6663325
- **B1_TA** : 6656091, 6972879, 6561060
- **B1_TL** : 6949325, 6663337
- **C1** : 6584585, 6867867, 6999910, 6800724, 7001683
- **C2** : 6931481, 6814685
- **D2** : 6666762, 6923229, 6688974, 7022593, 6857808, 7022928, 6861050, 6552469, 6944532, 6561633, 6978765, 6874323, 6634346, 6698530, 6545709, 6641239, 6794580, 6941089
- **RA2** : 6755320
- **RC1** : 6615158, 6749628, 6840173
- **RD2** : 6914214, 6914262
- **REPRIAC** : 6693506, 6895844, 6541673, 6912631, 6779502, 6604907, 6541080, 6937896, 6675698, 6755890
- **REPRIPP2** : 6568467
- **RI1** : 7002936, 6838825, 6876911
- **REGE** : 6941245, 6525961, 6597234, 6941240, 6941246, 6525960, 6941234, 6941241, 6941242, 6941236, 6597236, 6941237, 6941235, 6525959, 6941244
- **VCJNETAT** : 6752540, 6601811, 6942385, 6605839, 6531940, 6742369, 6992180, 6687837, 6604703, 6982676, 6540066, 6575460, 6650738, 7010936, 6733832, 6870506, 6965815, 6875733, 6642314, 6773162
- **OIPE** : 6603965, 6982857, 6887593, 6680797, 6580932, 6859236, 6633427, 6860943, 6716522, 6920767, 7014241, 6777592, 6874370, 6920821, 6960513, 6971161, 6654888, 6777616, 6796476, 6874334
- **PROC_GED_LIER_DJ** : 195, 214, 207, 189, 199, 169, 196, 198, 205, 158, 178, 208, 165, 177, 213, 192, 159, 164, 157, 184
- **PROC_VGED** : 6769708, 6825849, 6990963, 6595897, 6779702, 6828306, 6945235, 6829919, 6767318, 6945215, 7003669, 7003326, 6991025, 6809722, 6894905, 6588833, 6961694, 6946455, 6594380, 6980895

## Rejouer

`demandes-a-soi` charge un jeu à soi (avec `--judiciaires` en second pour OIPE), puis `rejouer-formalite` (formalités), `rejouer-editions` (REGE, VCJNETAT),
`rejouer-opposition` (OIPE), `rejouer-impression` (PROC_VGED) ou `rejouer-lien-decision` (PROC_GED_LIER_DJ), avec `--demandes <liste> --serveur <url> --fichier <jeu>`.
RC1 se rejoue dans un jeu où MC1 n'a pas été joué : les deux touchent les mêmes dossiers.
