# Tirages au sort des codes déclarés « couverts » par les lots 3 et 9 (lot 23 du plan-9ec7f16d, 24/12/2026)

La preuve de ces codes reposait sur des demandes **choisies**. Elles sont ici **tirées au sort** dans RIG_DEV (la copie du greffe au 24/03/2026), rejouées
dans la V3, et comparées table par table : demande, dossier, action, évènements, mentions, établissements, personnes, casier, dépôt, annonce, facture, éditions.

Les deux tirages ont servi à trouver des défauts : le second a encore fait corriger D1 (12 sur 20 à son premier passage), RB1, RADAC et ROF. Les taux de ces deux tirages sont donc ceux d'APRÈS correction, sur des demandes connues. Le troisième, fait par le lot 34, donne la mesure sur des demandes neuves : voir « Troisième tirage » à la fin.

## Rejouer le tirage

`RigV3.Repetition` = `Outils/Repetition`. Même graine, même base : mêmes demandes. Les demandes citées dans `ecrans.md` sont exclues.

```
RigV3.Repetition tirer-demandes --codes A1_C,B1_C,D1,REPRIPP,RA1,RB1,ROF,RY,MOF,CHJCM --nombre 20 --avant 2026-03-25 --graine lot23 --exclure docs/reconstruction/couverture-v2/ecrans.md
RigV3.Repetition tirer-demandes --codes IAC,REPRIPM2,RADAC,RD1 --nombre 10 --avant 2026-03-25 --graine lot23 --exclure docs/reconstruction/couverture-v2/ecrans.md
RigV3.Repetition tirer-demandes --codes EDI_MOF,EDI_ROF --nombre 20 --poste "" --avant 2026-03-25 --graine lot23 --exclure docs/reconstruction/couverture-v2/ecrans.md
RigV3.Repetition tirer-demandes --codes OPE --nombre 20 --sans-mere --avant 2026-03-25 --graine lot23 --exclure docs/reconstruction/couverture-v2/ecrans.md
```

Tirage 2 : `--graine lot23b`, et `--exclure` reçoit aussi la liste du tirage 1 (celle de ce fichier, `ecrans.md` d'avant le lot 23).

Puis, sur un jeu à soi (`demandes-a-soi`, `RIGV3_SQL` et `soc.Greffe.Serveur` vers son propre SQL), un jeu neuf avant chaque passe :
`rejouer-formalite` (tous les codes ; les radiations ROSS), `rejouer-radiations-console` (ROF et MOF nées à la console des surveillances),
`rejouer-ordonnance` (OPE), `rejouer-changement-juge` (CHJCM), tous avec `--demandes <liste> --serveur <url> --fichier <jeu>`.

## Demandes tirées

- **A1_C** — tirage 1 : 6572616, 6549747, 6770992, 6589202, 6847146, 6556065, 6566810, 6608179, 6914975, 6940995, 6785191, 6833931, 6646405, 6659842, 7002760, 6794503, 6835689, 6807273, 6529160, 6965610. Tirage 2 : 6817613, 6656326, 6827507, 6874513, 6654108, 6960767, 6647622, 6647766, 6658270, 6806599, 6629737, 6965615, 6621831, 7010380, 6658281, 7010943, 6607236, 6703478, 6814867, 6688775.
- **B1_C** — tirage 1 : 6678300, 6673645, 6831106, 6897423, 6767308, 6987245, 6593206, 6662114, 6577149, 6909460, 6553691, 6785054, 6748181, 6812321, 6867852, 6616378, 6663318, 6833408, 6661750, 6669745. Tirage 2 : 6570333, 6763799, 6928251, 6861037, 6935018, 6964029, 6984585, 6637420, 6539943, 6718689, 6879020, 6597820, 6801584, 6840167, 6758448, 6942553, 6850482, 6920095, 6600011, 6590687.
- **D1** — tirage 1 : 6974954, 6731639, 7019362, 6810058, 6571445, 6785023, 6995835, 6661343, 6741878, 6532241, 6692662, 6734621, 6761857, 6847678, 6747976, 6788678, 6899226, 6666855, 6924219, 6987026. Tirage 2 : 6570028, 6634163, 6947900, 6723020, 6765369, 6549760, 6704570, 6672841, 6959297, 6791543, 6884707, 6754492, 6997927, 6741148, 6999520, 6681757, 6966315, 6651396, 6661023, 6572971.
- **IAC** — tirage 1 : 6544149, 6684667, 6563365, 6552468, 6977693, 6938364, 6692647, 6759644, 6605095, 6659688. Tirage 2 : 6663323, 6635363, 6745433, 6812621, 6793475, 6856985, 6693916, 6652626, 6970274, 6742177.
- **REPRIPP** — tirage 1 : 7000291, 6577574, 6886154, 6960935, 6850233, 6612404, 7013265, 6899765, 6547303, 6817910, 7015776, 6942128, 7028325, 6868197, 6851610, 6882347, 6867276, 6854605, 6989040, 6895850. Tirage 2 : 6796346, 7021518, 6927772, 6956993, 6525830, 6830604, 6790230, 6800468, 6773941, 6880025, 6640724, 6959057, 6861528, 6809565, 6841990, 6882478, 6932602, 6956923, 6978519, 6859992.
- **REPRIPM2** — tirage 1 : 6861634, 6601301, 6869592, 6869318, 6697369, 6869541, 7024043, 6904750, 6972935, 6890818. Tirage 2 : 6750857, 6635256, 6573199, 6697229, 6869298, 6956038, 6741787, 6585929, 6884094, 6573202.
- **RA1** — tirage 1 : 6947989, 6730625, 6613433, 6913227, 6899374, 6921217, 6658284, 6948587, 6643848, 6692630, 6592562, 6575030, 7019200, 6899239, 6760311, 6981541, 7020235, 6935623, 6710042, 6933128. Tirage 2 : 6897387, 6619352, 6926143, 6987313, 6928241, 6934439, 6906269, 6877163, 6549289, 6878175, 6526148, 6549295, 6966331, 6881613, 6563428, 6846823, 6937176, 6864155, 6673384, 6857815.
- **RB1** — tirage 1 : 6946500, 6965616, 6983603, 6828395, 6585956, 6949372, 6858786, 6958070, 6771570, 6584170, 6660462, 6935015, 6761917, 6764885, 6987870, 6630700, 6633942, 6755512, 6882077, 6757409. Tirage 2 : 6785001, 6627029, 6630684, 6693629, 6917928, 6708694, 6770501, 6989286, 6737509, 6748178, 6665735, 6726652, 6792849, 6553690, 6949124, 6588855, 6647563, 6803223, 6830408, 6849117.
- **RD1** — tirage 1 : 6792504, 6682953, 6996985, 6949247, 6747097, 6637872, 6690913, 6962848, 6872520, 6767779. Tirage 2 : 6972317, 6582657, 6667043, 6698499, 6655458, 6631547, 6552336, 6704733, 6575078, 6983885.
- **RADAC** — tirage 1 : 6922498, 6605252, 6977453, 7000519, 6616385, 6781094, 6604318, 6825577, 6782720, 6563432. Tirage 2 : 6545986, 6740803, 6900003, 6984686, 6902567, 6525279, 6853255, 6662096, 6668251, 6916955.
- **ROF** — tirage 1 : 6552665, 6553991, 7016106, 6998328, 6552636, 6554223, 6998308, 6556661, 6560913, 6560908, 7016082, 6556644, 6553318, 7016038, 6891524, 6883630, 6556615, 6558249, 6891571, 6554078. Tirage 2 : 6560826, 6554542, 6891499, 6966976, 6554007, 7016033, 6558277, 6556611, 6552586, 6654903, 6558279, 6558264, 6908220, 6995131, 6891528, 6954855, 6556667, 6908218, 7011977, 6552664.
- **RY** — tirage 1 : 7016439, 6971959, 6859821, 6840954, 6884750, 6777236, 6989918, 6957119, 6774860, 6742343, 6754496, 6568051, 6947983, 6605200, 6635808, 6680347, 6939439, 6859820, 6601757, 6568064. Tirage 2 : 6635432, 6600610, 6706275, 7016455, 6865067, 6867023, 6859819, 6545873, 6696996, 7011850, 6867022, 6692705, 6722803, 6842101, 6949164, 6703067, 6829073, 6882866, 6854482, 6766394.
- **MOF** — tirage 1 : 6976414, 6891709, 6920291, 7004502, 6904294, 6688159, 6672538, 6771578, 6589788, 6903935, 6767662, 6668416, 6624965, 6768119, 6921759, 6672705, 6767539, 6872065, 6896641, 6904358. Tirage 2 : 6876417, 7004298, 6904359, 6765862, 6647772, 6582976, 6738328, 6951579, 6609912, 6891757, 6538746, 7004300, 6542877, 6903809, 6668373, 6818237, 7004336, 7004350, 6632867, 6905843.
- **EDI_MOF** — tirage 1 : 6764654, 6764879, 6764453, 6967204, 6950762, 6764696, 6935732, 6943613, 6604193, 6608121, 6611586, 6611580, 6778350, 6943593, 6917885, 6569338, 6759348, 6577964, 6827282, 6908813. Tirage 2 : 6764612, 6983146, 6733889, 6983148, 6742124, 6904221, 6904228, 6878919, 6754132, 6762509, 6560841, 6567914, 6764532, 6764832, 6840817, 6768624, 6772914, 6759358, 6525385, 6791381.
- **EDI_ROF** — tirage 1 : 6877055, 6998163, 6692564, 6574889, 6814304, 6959050, 6666336, 6840847, 6591356, 6706088, 6791403, 6687653, 6742129, 7030070, 6895241, 6998146, 7005629, 6935765, 7030051, 6529585. Tirage 2 : 6940583, 6608139, 6870087, 6840831, 6998152, 7005628, 6574885, 7005644, 7005633, 6791393, 6638679, 6870090, 6706097, 6935762, 6687645, 6715989, 6574893, 6750500, 6983173, 6814299.
- **OPE** (saisies à la main : sans demande mère) : 6866611, 6858706, 6686135, 6599915, 6582240, 6665571, 6674215, 6722032, 6591005, 6697140, 6598799, 6698110, 6723733, 6581892, 6615162, 6789711, 7020668, 6754044, 6572096, 6672329.
- **CHJCM** : 6562733, 6563308, 6562896, 6527064, 6527866, 6574522, 6527074, 6527705, 6527842, 6527286, 6582171, 6574412, 6691418, 6574521, 6527022, 6563239, 6574441, 6562855, 6527270, 6527633.

## Résultats, sur la version corrigée

« Taux » = (identiques + excusés) / tirées. Un écart n'est excusé que s'il vient d'un texte tapé par l'agent, ou d'une donnée ou d'un réglage changé depuis ; les autres comptent contre la V3.

| Code | Tirage 1 : tirées, identiques, excusés | Taux | Tirage 2 : tirées, identiques, excusés | Taux | Statut | Écarts qui restent |
|---|---|---:|---|---:|---|---|
| A1_C | 20, 18, 1 | 95 % | 20, 17, 2 | 95 % | couvert | 6847146 (régularisation d'un micro-entrepreneur, sans activité), 6817613 (commerçant ambulant, case absente de l'écran) |
| B1_C | 20, 18, 1 | 95 % | 20, 16, 2 | 90 % | couvert | 6831106 (indicateur « facturé »), 6861037 (état de l'action), 6637420 (résumé d'une activité très longue) |
| D1 | 20, 18, 2 | 100 % | 20, 16, 2 | 90 % | couvert | 6634163 (état de l'action), 6549760 (sexe au casier) |
| IAC | 10, 9, 1 | 100 % | 10, 9, 1 | 100 % | couvert | aucun |
| REPRIPP | 20, 20, 0 | 100 % | 20, 19, 0 | 95 % | couvert | 6841990 (date de mise à jour du dossier) |
| REPRIPM2 | 10, 10, 0 | 100 % | 10, 10, 0 | 100 % | couvert | aucun |
| RA1 | 20, 16, 4 | 100 % | 20, 14, 6 | 100 % | couvert | aucun |
| RB1 | 20, 19, 1 | 100 % | 20, 18, 0 | 90 % | couvert | 6627029 (destination de l'établissement), 6693629 (cessation que RIG v2 n'a pas écrite) |
| RD1 | 10, 8, 2 | 100 % | 10, 10, 0 | 100 % | couvert | aucun |
| RADAC | 10, 10, 0 | 100 % | 10, 9, 0 | 90 % | couvert | 6525279 (état de l'action) |
| ROF | 20, 20, 0 | 100 % | 20, 17, 2 | 95 % | couvert | 6908218 (rang de la mention) |
| RY | 20, 18, 0 | 90 % | 20, 19, 1 | 100 % | couvert | 6635808 (établissement fermé en trop), 6680347 (siège déjà remplacé) |
| MOF | 20, 12, 6 | 90 % | 20, 12, 7 | 95 % | couvert | 6904294, 6904358, 6904359 (dissolutions par lot à la console : la surveillance S123-124 n'a pas de réglage de radiation dans RIG_DEV) |
| EDI_MOF | 20, 19, 0 | 95 % | 20, 18, 0 | 90 % | couvert | 6525385 (RIG v2 n'a plus la mention) ; 6935732 et 6772914 non rejouables (plus de ligne EDI_MOF) |
| EDI_ROF | 20, 19, 0 | 95 % | 20, 19, 0 | 95 % | couvert | 6935765 et une autre non rejouables (plus de ligne EDI_MOF) |
| CHJCM | 20, 19, 0 | 95 % | — | — | couvert | 6562733 (la facture) |
| OPE | 16, 5, 1 | 38 % | — | — | **partiel** | voir plus bas |

## Écarts excusés, un par un

- **A1_C** — 6529160, 6656326, 6607236 : adresse changée.
- **B1_C** — 6577149, 6539943 : adresse changée ; 6920095 : texte tapé.
- **D1** — 6810058 : adresse changée ; 6924219 : date et texte tapés ; 6884707 : capital vidé ; 6999520 : prix mis à zéro.
- **IAC** — 6552468 : date effacée du texte ; 6970274 : adresse changée.
- **RA1** — 6643848, 6760311, 7020235, 6710042, 6897387, 6549295, 6966331, 6864155, 6673384 : point final tapé ; 6881613 : « commerciale » tapé.
- **RB1** — 6771570 : point final tapé.
- **RD1** — 6690913 : point final tapé ; 6767779 : texte tapé.
- **ROF** — 6891528, 6954855 : réglage changé.
- **RY** — 6696996 : texte tapé (le lot 23 avait écrit 6905843, une demande MOF ; rectifié par le lot 34).
- **MOF** — 12 CES40 : ancien texte par défaut ; 6582976 : date tapée.

Les preuves :

- **Adresse changée** : la mention de RIG v2 ne redonne pas l'adresse que RIG v2 a aujourd'hui dans sa propre base (ADRESSE_BASE) pour cet établissement ; elle a été corrigée ensuite.
- **Point final** : les deux formes coexistent les mêmes mois ; elles suivent l'agent (un agent le tape 8 fois sur 10, les autres 2 fois sur 33). Le texte par défaut n'en a pas.
- **CES40** : le point final faisait partie du texte jusqu'en août 2025 ; aucune des 19 mentions tirées depuis septembre 2025 ne l'a.
- **ROF, réglage changé** : la surveillance S123-136 ne prend plus que les dossiers B, C et D ; ces deux-là sont des A1.
- **OPE 6582240** : l'ordonnance OP_MAH partait en un exemplaire en 2025 ; son paramètre en donne deux aujourd'hui (4 sur 4 en 2026).

## Ce que l'outil ne compare plus, et pourquoi

RIG v2 a changé ces règles depuis les demandes tirées ; la V3 suit celles d'aujourd'hui. Chaque rejeu l'écrit (« NON COMPARE », « VECU »).

- Tarifs : la grille 24- est devenue 26- le 02/03/2026 ; l'affranchissement des réclamations n'est plus facturé depuis juillet 2025.
- La radiation d'office de la console ne ferme plus l'établissement depuis la livraison du 11/08/2026 (`fa604777a`, PROC_ROFSURV.cs).
- RO442 : apostrophe courbe dans les 32 mentions depuis juin 2024, droite dans le texte par défaut de la copie.
- `DMNED_MODE_ENVOI` = 8 : posé par RIG v2 tant que MODE_ENVOI_LRAR_ACTIF l'était.
- Ordonnances : imprimées à la validation jusqu'à l'automne 2025, signées à l'écran depuis. Le juge parti et le code affaire IPCADSO, retiré de la saisie le 18/03/2026, sont remis dans le jeu avant le rejeu.
- Greffe signataire : « GTC DEV » dans RIG_DEV.
- Dates de mise à jour et états qu'une demande suivante a changés : dits, avec la demande.

## PROC_OPE : partiel au lot 23, fermé par le lot 34

Sur les 20 tirées, 4 (IPCADSO : 6665571, 6591005, 6698110, 7020668) naissent de la surveillance des injonctions, un autre écran. Des 16 saisies à la main, 5 sont identiques et une excusée. Restent :

- un avocat **sans abrégé** ne se désigne pas à l'écran (6722032, 6789711, 6581892) ;
- le **courriel du client** n'est pas mis sur l'édition de la facture, et l'affranchissement 802 est facturé quand même (6674215, 6697140, 6581892, 6615162, 6754044, 6858706) ;
- le greffe d'une partie hors du ressort (6572096), les copies pour les intervenants (6858706), une seconde partie et sa naissance (6686135).

## Défauts trouvés et corrigés

- **Immatriculations** : emploi de salariés, date d'effet distincte du début d'activité, évènement des bénéficiaires daté de l'immatriculation, date d'effet propre à un bénéficiaire, « décide en assemblée », activité identique, forme et nature des pièces (migration RCS-123), rang des observations, nom du père, prénom d'usage, engagement et mandat du dirigeant, mention avant la voie, domicile à l'étranger, première immatriculation d'une reprise, dépôt gratuit à l'INPI, ordre du casier.
- **Agent commercial** : activité et débuts propres à l'établissement, fonds créé, date d'effet du dossier, ordre des articles.
- **Radiations et mentions d'office** : ROSS prononcée sur l'avis de l'URSSAF (seconde mention), notification à un autre greffe, établissement principal fermé avec le siège, personne nommée en entier à la facture et à la demande, date de modification des demandes validées.

Garde : `tests/EcransGeneresBaseCheck/Jeux/Apres` (PROC_IMMAT, PROC_IMMATPP, PROC_IMMATAC, PROC_RADIATION, PROC_ROF) : 51 contrôles rouges sur le code d'avant (`15f11bd1`), verts après.

## Troisième tirage, sur des demandes neuves (lot 34 du plan-9ec7f16d, 24/12/2026)

Graine `lot23c`, `--exclure` reçoit `ecrans.md` et ce fichier. Mêmes commandes que plus haut ; pour OPE, `--sans-mere --hors-affaire IPCADSO` (les IPCADSO naissent de la surveillance des injonctions).

- **A1_C** : 6812752, 7014118, 6557964, 6807532, 6701601, 6780598, 6735993, 6868281, 6668759, 6849570, 6692702, 6629780, 6938354, 6724599, 6938038, 6784534, 6983804, 6955365, 6811679, 6717187.
- **B1_C** : 6909603, 6854703, 6608233, 6808386, 6814406, 6601713, 6625264, 6858798, 7002896, 6978739, 6989920, 6850478, 6969103, 6571826, 7002795, 6730626, 6873584, 6930878, 6692664, 6703030.
- **D1** : 6846020, 6835688, 6736233, 7016647, 6566958, 6764977, 6591266, 6746986, 6812132, 6866914, 6785354, 6801262, 6966040, 6702079, 6564251, 6680340, 6746370, 6975829, 6911490, 6763618.
- **RADAC** : 6568042, 6759189, 6801881, 6792123, 6870112, 6560333, 6556868, 6613437, 6551542, 6775393.
- **RB1** : 6906286, 6540713, 6800045, 6603701, 6702083, 6764484, 6544241, 6695505, 6873755, 6579216, 6976151, 6780785, 6984852, 6840177, 6902575, 6940613, 6709215, 7004102, 6612760, 6787707.
- **RY** : 6768782, 6778410, 6652748, 6863401, 6988475, 6832248, 6678415, 6659716, 6599491, 6811391, 6960626, 6914281, 6761121, 6773648, 6680367, 7008813, 6854481, 6668685, 6561066, 6988486.
- **MOF** : 6542944, 6861218, 6876711, 6947751, 6769118, 6896596, 6705126, 6982099, 6880921, 6904697, 6542883, 6672738, 6735829, 6589914, 6880758, 6738330, 6767663, 6981974, 6657964, 6920233.
- **EDI_MOF** : 6764805, 6835509, 6764676, 6760870, 6931777, 6764491, 6961975, 6764490, 6779428, 6846655, 6525390, 6651009, 6591343, 6895220, 6689521, 6764723, 6611587, 6764598, 6693828, 6947871.
- **OPE** : 6572140, 6747020, 6672158, 6766067, 6723697, 6848436, 6575429, 6721930, 6575540, 6766221, 6598845, 6825212, 6672093, 6615709, 6758198, 6614010, 6737346, 6689396, 6875263, 6567461.

### Premier passage, 24/12/2026 vers 22 h, AVANT toute correction. Ce tableau ne se remplace pas

| Code | Tirées | Identiques | Excusées | **Premier taux** |
|---|---:|---:|---:|---:|
| A1_C | 20 | 15 | 3 | **90 %** |
| B1_C | 20 | 16 | 4 | **100 %** |
| D1 | 20 | 19 | 1 | **100 %** |
| RADAC | 10 | 7 | 1 | **80 %** |
| RB1 | 20 | 17 | 2 | **95 %** |
| RY | 20 | 19 | 0 | **95 %** |
| MOF | 20 | 12 | 7 | **95 %** |
| EDI_MOF | 20 | 17 | 2 | **95 %** |
| OPE | 20 | 6 | 1 | **35 %** |

### Après correction, mêmes demandes

Ces taux-ci sont mesurés sur des demandes connues : ils disent que les défauts trouvés sont fermés, pas ce que vaut l'écran sur des demandes neuves.

| Code | Identiques | Excusées | Taux | Statut | Ce qui reste |
|---|---:|---:|---:|---|---|
| A1_C | 17 | 2 | 95 % | couvert | 6983804 : ordre des évènements NODET et ICRE |
| B1_C | 16 | 4 | 100 % | couvert | aucun |
| D1 | 19 | 1 | 100 % | couvert | aucun |
| RADAC | 9 | 1 | 100 % | couvert | aucun |
| RB1 | 17 | 2 | 95 % | couvert | 6984852 : cessation que RIG v2 n'a pas écrite |
| RY | 19 | 0 | 95 % | couvert | 6768782 : établissement fermé en trop (1 RAFU de dossier B2 sur environ 41) |
| MOF | 13 | 6 | 95 % | couvert | 6705126 (MOREC) |
| EDI_MOF | 17 | 2 | 95 % | couvert | 6591343 (MOPC) : « redressement » au lieu de « sauvegarde » dans l'observation du passage CFE |
| OPE | 10 | 9 | 95 % | couvert | 6737346 : date de jonction d'une OPR (2 OPR sur 10) |

Tirages 1 et 2 rejoués sur la version corrigée : OPE **94 %** (13 identiques et 2 excusées sur 16 ; reste 6686135, indicateur « facturé », 20 OPE sur 332) ;
A1_C, B1_C, D1, RB1, RY, RADAC, MOF et EDI_MOF : aucun recul sur les nombres du tableau du lot 23. 6525279 (RADAC) n'a plus qu'un point final ; 6817613 (ambulant) n'a plus qu'une adresse changée depuis.

### Excuses, une par une

- **A1_C** : 6938354, la date du jour du rejeu dans un nom de domaine (l'outil, corrigé) ; 6938038, naissance changée depuis sur la fiche de l'inscrit ; 6868281, article 24-1 mis à zéro par l'agent (16 cas sur environ 1 253).
- **B1_C** : 6808386, nom changé depuis ; 6608233, publication changée par une modification ultérieure (17 cas sur 17) ; 6692664, dirigeant remplacé depuis ; 6703030, rang renuméroté par la demande 6757908.
- **D1** : 6966040, dirigeante modifiée depuis par l'action 1542439.
- **RADAC** : 6775393, point final tapé.
- **RB1** : 6695505, point final tapé ; 6709215, date tapée la veille.
- **MOF** : 6542944, 6769118, 6896596, 6542883, 6767663, 6657964, point final tapé (même agent, mêmes matinées, les deux formes) ; 6880921, cessation posée depuis au 31/12/2025.
- **EDI_MOF** : 6846655, échéance au jour anniversaire, égale en vrai ; 6961975, dates posées le même jour à 15 h 56 par une autre demande.
- **OPE, un exemplaire au lieu de deux** : 6672158, 6766067, 6766221, 6758198, 6614010, 6567461, 6689396, 6672093 (et un double espace tapé). Choix de l'agent au tableau : les six maquettes ont les deux valeurs depuis 2024.
- **OPE, réglage changé** : 6875263, l'article 801 a quitté la composition d'OPREQSUP depuis (encore là en 11/2025 ; 6937753, de 01/2026, a le 802 sans le 801).
- **OPE, tirage 1** : 6582240 et 6615162, un exemplaire au lieu de deux.
- **À savoir** : dix de ces excuses d'OPE tiennent au seul nombre d'exemplaires (1 dans RIG v2, 2 proposés par la V3 d'après le réglage). L'agent le change au tableau des éditions.

**Correction du lot 23, RY** : l'écart excusé y portait le numéro 6905843, qui est une demande MOF. La vraie est **6696996** (ROFN, tirage 2). Preuve : les 15 ROFN depuis 2024 ont toutes un texte tapé par l'agent, aucune le texte par défaut. L'excuse vaut donc, et le taux de RY ne bouge pas.

### Défauts corrigés, chacun avec son jeu rouge puis vert

Jeux de `tests/EcransGeneresBaseCheck/Jeux/Apres`, 34 contrôles en échec sur le code d'avant (`6ad15121`), 0 sur le nouveau. La règle du code NAF et l'étape « Décision » (gardée par `EcransGeneresCheck`) ont été jouées à part : un échec chacune sans le correctif, 0 avec.

- **PROC_OPE** : un avocat sans abrégé se désigne par son nom exact ou « n° » et sa fiche ; des homonymes sont refusés et listés ; courriel du client sur l'édition de la facture ; « Sans frais postaux » ; greffe d'une partie hors du ressort ; copies pour les intervenants ; autres parties et leur naissance ; pièce numérisée de la requête seulement ; lien à l'évènement qui porte la pièce ; étape « Décision » facultative, comme sa consigne le dit. Le greffe d'une partie se saisit aussi sur « Instance judiciaire » et « Modifier une affaire » (jeu PROC_MJUD).
- **L'affranchissement 802** n'était pas une règle : RIG v2 le facture aussi quand la facture part par courriel, et l'agent l'efface (même client, même jour : 6721892 sans, 6722474 avec). Il manquait le moyen de le retirer.
- **PROC_IMMATPP** : case « Commerçant ambulant » ; sans code NAF, pas d'activité au niveau du dossier (339 des 341 immatriculations sans NAF ; les 3 191 avec NAF l'ont).
- **PROC_RADIATION** : une radiation d'agent commercial réclamée garde l'action à l'état 1.
