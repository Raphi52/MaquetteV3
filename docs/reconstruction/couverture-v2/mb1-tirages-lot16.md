# MB1 et MD1 : les tirages du lot 16 (plan-30d57fd7, 25 et 26/12/2026)

Écran « Modification d'une société » (PROC_MB1). Rejeu : `RigV3.Repetition rejouer-formalite` (`Outils/Repetition/RejouerModification.cs`).
Code 0 : aucun écart ; 5 : aucun écart une fois ressaisi le texte que l'agent a retouché ; le reste est un écart, y compris ce que l'outil ne sait pas rejouer.

## Comment les demandes sont tirées

Sur RIG_DEV, 20 par code, hors de toutes les demandes déjà jouées, une graine neuve par tirage :

```sql
ROW_NUMBER() OVER (PARTITION BY DMND_CODE_PROSS ORDER BY HASHBYTES('SHA2_256', CONCAT('<graine>', DMND_ID_DMND)))
-- FROM dbo.DEMANDE WHERE DMND_CODE_PROSS IN ('MB1', 'MD1') AND DMND_ETAT_DEMANDE = 'V'
--   AND DMND_DATE_VALIDATION >= '20250901' AND DMND_DATE_VALIDATION < '20260325'
```

## Le premier passage de chaque tirage (celui qui compte)

| Graine | Sans écart | Avec le texte ressaisi |
|---|---|---|
| `lot16-preuve-` | 23 sur 40 | 27 (67 %) |
| `lot16-preuve-2-` | 26 | 28 (70 %) |
| `lot16-preuve-3-` | 28 | 31 (77 %) |
| `lot16-preuve-4-` | 29 | 31 (77 %) |
| `lot16-preuve-5-` | 29 | **33 (82 %)** |

La barre est à 90 % : MB1 et MD1 restent « partiel ». Rejoués après correction, les cinq tirages rendent de 85 à 90 % : ce chiffre-là ne prouve rien, les corrections viennent d'eux.
Dernier passage du tirage du chef (25 demandes, avec 6922071 qui est au lot 14) : 24 sur 25 (96 %).

## Ce qui reste, par cause

- **Fonds, location-gérance, fusions** (lot 14) : 321 des 7 768 demandes de la période (4 %). Un tirage de 40 en contient un ou deux.
- **Un dirigeant rouvert sans rien changer** : RIG v2 marque sa ligne « M » sans rien en dire (6837916, 6965352, 6994595). L'écran n'a pas ce geste.
- **La facture retouchée par l'agent** : un article retiré ou sa quantité changée (6795092, 6821741, 6932769, 6962445, 6968652, 6781406, 6887111). L'écran le permet (« Facturation › Articles ») ; l'outil ne le ressaisit pas.
- **Des parts de bénéficiaire données au seul total** (32 sur 6 642 : 6880442, 6903201) et le total faux de 6945393.
- **Données corrigées dans RIG v2 après la validation** : prénoms (6967724), naissance (6865138), adresse (6754273), bénéficiaires retirés (6867871).
- **Cas isolés** : objet du dépôt d'une déclaration de bénéficiaires accompagnée (6968324, 6788700, 6783358), établissements fermés par une dissolution seule (6750085), MD1 d'un dossier B1 (6789806),
  capital « modifié » sans changer (6820207), capital variable au minimum statutaire (6800098), conjoint collaborateur (COLPM, 6884904), mentions des dirigeants et des commissaires échangées (6819293),
  « À l'attention de » de la facture (6973150), nature d'activité de l'ancien lieu (6839065), rang choisi d'un dirigeant inchangé (6982842), acte sans évènement qui le dépose (6848420).

## Les demandes que le chef avait nommées

| Demande | Cause | Où |
|---|---|---|
| 6854446 | la fonction ajoutée gardait l'ancienne adresse | V3, corrigé |
| 6987197 | « 5-7 Rue » coupé en « 5 » et « -7 » | V3, corrigé |
| 6859759 | rang des casiers | V3, corrigé |
| 6817525 | intitulé d'acte corrigé à la main, non saisissable | V3, colonne « Intitulé » |
| 6809959 | date d'entrée d'un associé société : non saisissable | V3, colonne « Date d'entrée » |
| 6809959 | « même activité » : une case de l'agent, que la V3 déduisait | V3, « oui ou non » |
| 6809959 | rang 100003 : RIG v2 saute parfois un rang de fermé (25 sur 225) qu'aucune ligne ne porte | l'outil le dit |
| 6809959 | activité corrigée après la validation ; phrase écrite à la main | l'outil les reconnaît |
| 6801906 | société renommée par une demande suivante | outil, reprend le nom d'alors |
| 6850920 | représentant de la société qui part | outil, corrigé |
| 6904542 | nom d'usage vide dans RIG v2 | l'outil le dit |

## Les listes

- `lot16-preuve-` : 6848420, 6804628, 6974770, 6803535, 6946091, 6817470, 6750085, 6918366, 6764130, 6999861, 6916103, 6871460, 6912388, 6825338, 6858792, 6859745, 6877109, 6890208, 6809296, 6795092, 6757867, 6788699, 6787501, 6951079, 6784140, 6942101, 6821741, 7024897, 6881086, 6785892, 6920585, 6929722, 6870113, 6945393, 6840194, 6797481, 6986856, 6825704, 6832230, 6924950
- `lot16-preuve-2-` : 6942280, 6918626, 6960692, 6968652, 6979988, 6871072, 6794567, 6824309, 6878950, 6809897, 6925083, 6928895, 6835303, 6936251, 6947720, 6882572, 6989536, 6880450, 6950265, 6875594, 6878724, 6857021, 6869761, 6822828, 6934643, 6963191, 6961088, 6935840, 6882573, 6989282, 6807791, 6974495, 6829141, 6926150, 6944287, 6879125, 6956186, 6856988, 6928047, 6862448
- `lot16-preuve-3-` : 6811227, 6902681, 6806334, 6800166, 6882374, 6864932, 6854507, 7002484, 6868621, 6895633, 6778737, 6938774, 6810332, 6918011, 6979104, 6781406, 6859383, 6982274, 6848851, 6904738, 6938366, 6935841, 6842050, 6823263, 6990252, 6760893, 6941462, 6875457, 6865014, 6862083, 6791485, 6841283, 6886838, 6936253, 6930893, 6862397, 6787973, 6981560, 6847694, 6796989
- `lot16-preuve-4-` : 6932769, 6839334, 6990456, 6794546, 6859749, 6975591, 6771725, 6926989, 6795897, 6870199, 6941738, 6942283, 6904498, 6946080, 6989584, 6946141, 6800098, 6818563, 6983214, 6998986, 6823002, 6967403, 6883812, 6817468, 6985962, 6829069, 6923565, 6792668, 6899823, 6902610, 6872149, 6966333, 6866894, 6933777, 6963859, 6805264, 6796243, 6790629, 6783358, 6800165
- `lot16-preuve-5-` : 6924956, 6816660, 6956183, 6938027, 6904536, 6912243, 6840696, 6995523, 6864062, 6817545, 6787562, 6800722, 6967724, 6985868, 6909471, 6839065, 6793255, 6778962, 6782758, 6857882, 6862072, 6982842, 6884904, 6965352, 6820207, 6877669, 7000807, 6800109, 6932761, 6926154, 6941923, 6792670, 6939323, 6771013, 6800151, 6801048, 6970098, 6866992, 6929952, 6907647

Mise au point (jamais comptée) :

- 1 : 6985906, 6800013, 6937369, 6881594, 6833085, 6801578, 6900000, 6926155, 6895620, 6945734, 6862920, 6771681, 6926172, 6830486, 6873917, 6796986, 6904481, 7012636, 6979854, 6899224, 6926173, 6941943, 6873756, 6806557, 6859761, 6962445, 6859763, 6841849, 6811444, 6791526
- 2 : 6815666, 6766858, 6951018, 6803684, 6789806, 6764475, 6968324, 6907651, 6986611, 6959390, 6918425, 6824311, 6782629, 6939773, 6979014, 6955390, 6790479, 6918090, 6892765, 6974776, 6787201, 6935279, 6959387, 6771704, 6961265, 6849360, 6869966, 6981536, 6771414, 7009664, 6831954, 6861304, 6835300, 6923578, 6905781, 6981563, 6868277, 6853007, 6796252, 6961519, 6868280, 6965400, 6833739, 6868294, 6935443, 6788890, 6922293, 6934300, 6961478
- 3 : 6801871, 6930899, 6988410, 6880442, 6792667, 6789990, 6969504, 6811224, 6779835, 6827326, 6979984, 6866224, 6840867, 6816667, 6943823, 6800191, 6849361, 6960641, 6813648, 6865016, 6895702, 6944397, 6886342, 6928246, 6951053, 6773748, 6819391, 6804635, 6786971, 6805490, 6958770, 6817516, 6829463, 6841850, 6861305, 6972324, 6933672, 6956491, 6943306, 6787196, 6915838, 6800037, 6827491, 6895727, 7000226, 7012640, 6927968, 6884443, 6788686, 6933702, 6856982, 6812899, 6854701, 6942568, 6943834, 6858795, 6813647, 6926147, 6950921, 7013659, 6856763, 6836493, 6811676, 6796253, 6923721, 6815547, 6835861, 6994721, 6986037, 6792672, 6760128, 6926659, 6901534, 6884445, 6982254, 6925826, 6958507, 6830637, 6962468, 6971504, 6832144, 6918620, 6881603, 6830259, 6859385
- 4 : 6848183, 6785008, 6957066, 6790046, 6921136, 6973812, 6807542, 6864642, 6974116, 6815874, 6823683, 7008822, 6960716, 6987612, 6910190, 6755744, 6785010, 6795180, 6898997, 6854460, 6943835, 6837916, 6937368, 6988952, 6959637, 6806556, 6937248, 6936403, 6797497, 6955465, 6840979, 6819293, 6948431, 6773786, 6830642, 6938744, 6905424, 6990097, 6924160, 6788700, 6875460, 6835620, 6865693, 6874326, 6802923, 6939349, 6907180, 6875459, 6853519, 6790288, 6850248, 6837121, 6800436, 6866923, 6899012, 6896053, 6845889, 6989861, 6907645, 6784760, 6950094, 6801923, 6956387, 6812456, 6875465, 6792801, 6958335
- 5 : 6995495, 6910567, 6910205, 6824153, 6915763, 6906276, 6857889, 6778740, 6867871, 6947166, 6855232, 6887111, 6994595, 6933062, 6960763, 6989164, 7011125, 6901043, 6855234, 6980404, 6967771, 6949132, 6965866, 6973150, 6960715, 6817524, 6897089, 6790481, 6857809, 6929949, 6981504, 6912384, 6854100, 6919314, 6870200, 6903201, 6778743, 6887859, 6824448, 6970636, 6907226, 6865138, 6787976, 6829469, 6884371, 6773460, 6943295, 6754273, 6856532, 6933053

# Le lot 27 (01/01/2027) : 82 % au mieux, la barre de 90 % n'est pas atteinte

Même requête, 20 demandes par code, hors des 2 703 numéros déjà cités dans ce dossier (7 768 demandes dans la période). Deux tirages mesurés, aucun corrigé après coup :

| Graine | Version | Sans écart | Avec le texte ressaisi |
|---|---|---|---|
| `lot27-preuve-1-` | 88908a211 | 30 sur 40 | **33 (82 %)** |
| `lot27-preuve-2-` | 794d13a36 | 26 | 30 (75 %) |

Ensemble : 63 sur 80 (79 %). Mesure : `Outils/Repetition/rejouer-liste.ps1 -Fichier <jeu> -Demandes <liste>`.
Rejoués après les corrections, les tirages 4 et 5 du lot 16 donnent 38 (95 %) et 35 (87 %) sur 40 : ce chiffre ne prouve rien, les corrections viennent d'eux.

## Ce que le lot 27 a fermé

- Le dirigeant rouvert sans rien changer, la facture retouchée par l'agent, les parts de bénéficiaire au seul total : l'écran a le geste, l'outil le rejoue.
- L'établissement transféré : pas d'autre destination (0 sur 66), « N » au nouveau siège ; l'ancien principal devenu secondaire perd sa nature d'activité (0 sur 4).
- Un total de détention au-dessus de 100 % (12 dossiers sur 4 277) s'accepte avec un avertissement ; au-delà de 300 %, refusé.
- L'établissement rouvert sans catégorie devient « SEP » (10 sur 10 ; 6855589, corrigé après le premier tirage).
- L'outil rejoue seule, une fois, une demande tombée en erreur 500 parce que le compteur de numéros était tenu par un autre rejeu.

## Les écarts du premier tirage

| Demande | Ce qui diffère | Nature |
|---|---|---|
| 6909599, 6806338 | erreur 500 : compteur d'inscriptions tenu plus de 10 s par les rejeux simultanés | voulu : le verrou tient jusqu'à la fin de la validation, pour ne pas trouer la numérotation (`Base/migrations/NUM-001_compteurs.sql`). Le défaut : au-delà de 10 s, les écrans générés rendent une erreur 500, seul `Serveur/Numerotation/Compteur/ModuleCompteur.cs` dit « compteur occupé » |
| 6946411 | total d'indivision vide dans RIG v2 (5 sur 673) | cas isolé |
| 6956185 | DAAC et OETSA sur le même établissement : l'outil envoie une ligne vide, refusée | outil |
| 6820159 | demande sans numéro d'arrivée dans RIG v2 (1 sur 7 782) | donnée RIG v2 |
| 7028379 | adresse masquée : date d'effet gardée (6 sur 32) et nom écrit autrement | selon l'agent |
| 6855589 | catégorie « SEP » | V3, corrigé |

## Les écarts du second tirage (rien n'a été corrigé)

| Demande | Ce qui diffère | Piste |
|---|---|---|
| 6979990 | DOMID refusé dans « Autres évènements » : il a sa propre grille | outil : il ne reconnaît pas l'adresse du dirigeant |
| 6873571 | l'évènement DOMID n'est pas rejoué (7 évènements contre 6) | même famille, avec un changement de forme |
| 6900970 | DOMID et DSTE avec changement de forme : textes du dirigeant vides ou incomplets (gérant devenu président) | même famille |
| 6862071 | fusion avec augmentation de capital : ordre de la phrase, et annonce sans les sociétés apporteuses | V3 |
| 6758315 | radiation d'office rapportée : code NAF de l'activité, 4619B contre 6820B | à lire |
| 7027094 | article 801 à 1,30 dans RIG v2 (777 sur 790), 1,05 dans la V3 | donnée : la table ARTICLE de RIG_DEV s'arrête à 1,05 (version du 01/01/2020), la version à 1,30 n'y est pas (déjà dit dans `Serveur/Socle/EcransGeneres/FacturationV2.cs`) |
| 7014028 | même article 801 ; et « la rue » de trop devant l'ancienne adresse | même donnée absente ; le texte vient de la V3 |
| 7001513 | transmission de patrimoine : date de l'associé unique vide dans RIG v2 | à lire |
| 6932791 | location-gérance : nom commercial en trop dans l'annonce, statut et numéro « 9999B99999 » absents | V3 |
| 6917919 | départ d'un représentant : pièce d'identité et naissance perdues, texte vide dans RIG v2 | V3 pour la pièce d'identité |

Trois familles pèsent le plus : l'adresse du dirigeant avec un changement de forme (3), l'article 801 (2), les fonds et fusions (2).

## Les listes du lot 27

- `lot27-preuve-1-` : 6983451, 6909599, 6946411, 6956185, 6806338, 6887854, 6867004, 6853523, 6820159, 6935014, 6956662, 6967445, 6972291, 6838463, 6847676, 6822865, 6926865, 6812709, 7028379, 6824931, 6763800, 6872148, 6854511, 6994912, 6923058, 6809119, 6854947, 6829023, 6962036, 6789994, 6840958, 6767778, 6965260, 6797394, 6926192, 6964454, 6938747, 6855589, 6904543, 6882073
- `lot27-preuve-2-` : 6847862, 6979990, 6929957, 6921140, 6873571, 6819656, 6862071, 6978759, 6948992, 6758315, 7027094, 7001513, 6947894, 6913215, 6932791, 7014028, 6939710, 6846777, 6921111, 6851470, 6865712, 6917919, 6968856, 6957606, 6734150, 6896041, 6837772, 6796990, 6885081, 6926803, 6971079, 6866978, 6869047, 6900970, 6803707, 6960476, 6952057, 6797292, 7016134, 6841852
- Mise au point (jamais comptée) : 6856181, 6918627, 6899236, 6983676, 6772803, 6977217, 6986006, 6771713, 6770106, 6779752, 6881179, 7000562, 6882845, 6914030, 6909601, 6987093, 6881551, 6830255, 6784356, 6842086, 6998496, 6812455, 6789803, 6857219, 6759466, 6915333, 6856122, 6872551, 6800169, 6960825, 6856742, 6877088, 6938347, 6858781, 6945232, 6965736, 6800435, 6984342, 6949599, 6992505, 6813388, 6870208, 6921139, 6829819, 6909728, 6818051, 6800715, 6983724, 6912390, 6775811, 6862391, 6875501, 6794547, 6804787, 6958463, 6963153, 6903198, 6842077, 6868623, 6865009
