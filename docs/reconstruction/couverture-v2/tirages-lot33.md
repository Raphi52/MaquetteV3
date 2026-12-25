# Les cinq écrans les plus lourds, tirés au sort (lot 33 du plan-9ec7f16d, 24/12/2026)

PROC_DCA, PROC_ORDOSIGN, PROC_MJUD, PROC_INTEGCREANCE et PROC_MPC étaient « couverts » par un parcours vert, jamais comparés à de vraies demandes.
Ici : 20 demandes validées depuis 2025 tirées au sort par code (40 pour PROC_DCA : 20 DCA, 20 DCADEMAT), rejouées **par la route de l'écran** de la V3, puis
comparées ligne à ligne : demande et ses liens, dossier, évènements, dépôts, décisions, facture et articles, éditions. **Mesure seulement : aucun écran n'est corrigé par ce lot.**

« Identique » se compte **par demande** : aucun écart, sur aucune ligne. Un écart n'est excusé que s'il vient d'un choix de l'agent, ou d'une donnée ou d'un réglage changé depuis.

## Résultat

| Écran | Codes | Tirées | Identiques | Entièrement excusées | Taux | Statut | Refusées par la V3 |
|---|---|---:|---:|---:|---:|---|---:|
| PROC_DCA | DCA, DCADEMAT | 40 | 0 | 0 | 0 % | partiel | 0 |
| PROC_ORDOSIGN | ORDOSIGN | 20 | 0 | 0 | 0 % | partiel | 0 |
| PROC_MJUD | MJUD | 20 | 14 | 2 | 80 % | partiel | 0 |
| PROC_INTEGCREANCE | INTCREA | 20 | 0 | 0 | 0 % | partiel ; **couvert depuis** (lot 37, en fin de page) | 0 |
| PROC_MPC | MPC | 20 | 0 | 0 | 0 % | partiel | 2 |

Un 0 % ne dit pas que l'écran ne marche pas : l'acte s'enregistre (118 sur 120, dont 3 contestations après que l'outil a posé la date que l'écran ne laisse pas saisir), mais il manque à **chaque** demande au moins une valeur que RIG v2 écrit, souvent la même.
INTCREA le montre : sur 15 des 20, le seul écart est la date de validation de la demande.
Pour MJUD, 8 des 20 demandes ne disent pas ce que l'agent a modifié : l'outil y ressaisit une valeur neutre (note ou date de saisine), ces 8-là prouvent la demande créée, pas le geste d'origine.

## Rejouer

`RigV3.Repetition` = `Outils/Repetition`. Même graine, même base : mêmes demandes.

```
RigV3.Repetition tirer-demandes --codes DCA,DCADEMAT,ORDOSIGN,MJUD,INTCREA,MPC --nombre 20 --avant 2026-03-25 --graine lot33 --exclure docs/reconstruction/couverture-v2/ecrans.md,docs/reconstruction/couverture-v2/tirages-lot23.md
```

(`ecrans.md` tel qu'au commit a00574f3.) Sur un jeu à soi (`demandes-a-soi`, avec `--judiciaires` pour les codes autres que DCA et DCADEMAT ; `RIGV3_SQL` et `soc.Greffe.Serveur` vers son propre SQL),
un jeu neuf avant chaque passe, `--demandes <liste> --serveur <url> --fichier <jeu>` : `rejouer-comptes-annuels`, `rejouer-signature`, `rejouer-affaire` (MJUD), `rejouer-creances`, `rejouer-procedure` (MPC).

- **DCA** : 6571901, 6665038, 6781973, 6948405, 6770435, 6569755, 6781049, 6979762, 6816833, 6824953, 6943938, 6724941, 6763784, 6765488, 6815993, 6672962, 6763397, 6710060, 6702134, 6575796.
- **DCADEMAT** : 6577375, 6762681, 6741480, 6589949, 6731457, 6790862, 6883225, 6934123, 6963374, 6978344, 6724573, 6840668, 6554442, 6903536, 6987021, 6717745, 6958884, 6781529, 6798804, 6762320.
- **ORDOSIGN** : 6753725, 6834307, 6764032, 6800631, 6587334, 6734334, 6546660, 6837560, 6886619, 6709766, 6998922, 6803421, 6944045, 6635033, 6734376, 6760621, 6782341, 6908354, 6538850, 7020556.
- **MJUD** : 6983484, 6970777, 6576662, 6704638, 6636255, 6947302, 6810129, 6682625, 6851267, 6830331, 6790987, 6805306, 6814768, 6640695, 6633873, 6670574, 6868956, 6869945, 6895992, 6674167.
- **INTCREA** : 6836227, 6810500, 6540329, 6938385, 6810632, 6579035, 6801678, 6540448, 6938379, 6801707, 6801705, 6715409, 6788646, 6915091, 6678960, 6803556, 6935337, 6766899, 6580769, 6938282.
- **MPC** : 6750477, 6687585, 6882427, 6782896, 6937304, 6984175, 6642685, 6808589, 6758150, 6984697, 6620385, 6924687, 6986905, 6809700, 6764065, 6698807, 6939217, 6817694, 6606738, 6815233.

## Lot 36 : PROC_ORDOSIGN repris (plan-9ec7f16d, 24/12/2026, conv-3165)

Tirage **neuf** de 20 demandes, mesuré le **24/12/2026 à 19 h 23, avant toute retouche tirée de lui** : **12 identiques, 6 entièrement excusées = 18 sur 20, 90 %**.

```
RigV3.Repetition tirer-demandes --codes ORDOSIGN --nombre 20 --avant 2026-03-25 --graine lot36 --exclure docs/reconstruction/couverture-v2/ecrans.md,docs/reconstruction/couverture-v2/tirages-lot33.md
```

- **ORDOSIGN** : 6538275, 6676596, 6587341, 6720971, 6971335, 6599176, 6890688, 6782764, 6898487, 6607580, 6919718, 6577786, 6710688, 6944099, 6884014, 6573822, 6909442, 6574009, 6990545, 6829046.

| Tirage | Avant le lot | Premier passage | Après la dernière retouche |
|---|---:|---:|---:|
| lot 33 (20) | 0 | 16 identiques | 17 identiques + 3 excusées = 20 |
| lot 36, neuf (20) | | **12 identiques + 6 excusées = 18 (90 %)** | 14 identiques + 6 excusées = 20 |

Les excuses du tirage neuf, une par une, chacune lue dans RIG_DEV :

| Demande | Ce qui diffère | Preuve |
|---|---|---|
| 6676596 | courriers de l'astreinte à 1 500 EUR | réédition faite après la signature (`Rééditer`) ; maquette retirée et avis à la préfecture changé en notification en octobre 2025 |
| 6587341 | destinataires de la procédure | procédure convertie en liquidation le 01/04/2025, après la signature du 20/02/2025 : les organes d'alors ne sont plus en mission |
| 6971335 | quatre éditions de plus en V3 | réédition d'une partie des courriers ; la signature d'origine, 6951302, a tous les destinataires |
| 6599176 | un organe de plus, une lettre de plus | commissaire nommé par le plan du 04/08/2025, après la signature ; lettre retirée par l'agent (numéro d'ordre 142 absent) |
| 6782764 | courrier au second dirigeant ; une adresse | courrier retiré par l'agent (numéros d'ordre 143, 144 et 146 absents) ; adresse du dirigeant changée depuis |
| 6829046 | un imprimé de recommandé | réédition du même jour que 6828259 ; imprimé ajouté à la main (type LIBRE) |

Celles du tirage du lot 33 : 6734334 (22 des 43 affaires de la demande et 2 relances n'existent plus dans RIG_DEV), 6803421 (même réglage d'octobre 2025 que 6676596, à 3 000 EUR),
6944045 (le mandataire est à la fois mandataire et commissaire au plan : RIG v2 a préparé les deux courriers, l'agent en a retiré un, trou dans les numéros d'ordre).

Les deux défauts vus au tirage neuf, corrigés ensuite : l'exemplaire du greffe sans « Document interne » (6710688), la facture marquée pour le coffre-fort (6884014).

| Défaut | Suite |
|---|---|
| O1 | corrigé : colonne « Date de décision » par ligne, préremplie par la date prévue, modifiable ; décision, minute, mesure, coffre et arrivée du dépôt la suivent, l'évènement reste au jour comme dans RIG v2 ; la lettre imprimée la cite |
| O2 | corrigé : lien `2V` de la demande à l'évènement |
| O3 | corrigé : la facture est verrouillée pour tous les écrans (`EditionsV2.VerrouillerFacture`, lot 35). Le recto verso marchait déjà : les relances manquaient au jeu du lot 33 |
| O4 | corrigé : mandataires et intervenants dont le coffre était ouvert à la date de la décision ; dépôt préparé, rien n'est envoyé |
| O5 | corrigé : numéro de la procédure sur les éditions de l'évènement |
| de plus | IP européenne refusée, case LRAR par ligne, comme dans RIG v2 |

6998922 et 6803421, **le nombre d'exemplaires** : la V3 a raison. Le réglage vaut 2 et RIG v2 le garde presque toujours (1 617 fois sur la même maquette) ; ici l'agent a mis 1 au tableau (le lot 6676578 porte 1 et 2 pour la même maquette).

Fait par le lot 34 : cocher une ligne coche aussi les suivantes de même date, comme RIG v2 (Ctrl : elle seule) ; vu à l'écran, un clic sur 2026OP01525 a coché 1527, 1529 et 1531.

**Secondes signatures sans facture depuis mai 2025 (247)** : 228 sont des astreintes (128 DCAASTR15, 100 OPDCAASTRE) signées du 16/05 au 12/09/2025. RIG v2 ne les facturait pas alors ; toutes le sont depuis le 02/10/2025, et la V3 suit cette règle. Restent 18 retraits du rôle épars sur environ 1 300 (RETROLNPAI 13, RETROLELIQ 5) et une seule OPDCAINJF (6750364). `SURV_NO_FACT_BY_TYPE_DEC` ne vise qu'OPDCAINJF : l'outil de rejeu ne cache donc rien pour les astreintes.

Reste différent de RIG v2, à l'écran : ses colonnes Intervenant, Modif DJ et Modifier facture ouvrent d'autres écrans.
**À vérifier avant la bascule** : `SURV_NO_FACT_BY_TYPE_DEC` vaut 1 dans RIG_DEV depuis le 18/04/2025, alors que les 3 691 injonctions de juin 2025 à mars 2026 ont leur facture ; avec 1, la V3 n'en met pas.

## Lot 35 : PROC_DCA repris (plan-9ec7f16d, 24/12/2026, conv-3164)

Le taux qui fait foi est celui du **troisième tirage**, jamais regardé avant, première passe du **24/12/2026 à 20 h 46, avant toute retouche tirée de lui** :
**31 identiques, 5 entièrement excusées = 36 sur 40, 90 %**, juste au critère. Les quatre autres : trois défauts, corrigés ensuite, et un écart non expliqué (801 de janvier 2026).

| Tirage | Avant le lot | Premier passage | Après la dernière retouche |
|---|---:|---:|---:|
| lot 33 (40) | 0 | (a servi aux corrections) | 38 identiques + 2 excusées = 40 |
| deuxième (40, graine `lot35`) | | 32 (80 %), une refusée | 39 |
| **troisième (40, graine `lot35b`)** | | **31 identiques + 5 excusées = 36 (90 %)** | 39 |

**À la réception (25/12/2026)** : « identiques » veut dire « aucun écart hors des excuses générales de l'outil ». **Aucune des 40 n'est strictement identique** : toutes ont l'agrafage (guichet), ou le texte HTML et la copie du courriel (dématérialisé).
Les deux tirages et les cinq excuses ont été refaits dans RIG_DEV : confirmés. Le taux tient tout juste : une excuse de moins, et il passe à 87,5 %.

« Après retouche », l'outil retape aussi ce que l'agent avait choisi et remet les réglages du jour ; ses excuses automatiques sont dans `ExcuseComptes` (`Outils/Repetition/RejouerComptesAnnuels.cs`). Ces colonnes ne servent pas de taux.

```
RigV3.Repetition tirer-demandes --codes DCA,DCADEMAT --nombre 20 --avant 2026-03-25 --graine lot35  --exclure docs/reconstruction/couverture-v2/ecrans.md,docs/reconstruction/couverture-v2/tirages-lot33.md
RigV3.Repetition tirer-demandes --codes DCA,DCADEMAT --nombre 20 --avant 2026-03-25 --graine lot35b --exclure (les mêmes, et la liste du deuxième tirage)
```

Deuxième tirage :

- **DCA** : 7003425, 6768106, 6895065, 6773839, 6784541, 6911804, 6668089, 6816773, 6905139, 6718357, 6841921, 6768963, 6721347, 7010131, 6747401, 6999803, 6915745, 6798447, 6621076, 6610615.
- **DCADEMAT** : 6595396, 6676074, 6758645, 6665714, 6618999, 6720338, 6748510, 6563567, 6705666, 6827809, 6558763, 6909088, 6983599, 6740239, 6626851, 6783915, 6688522, 6920418, 6973741, 6784549.

Troisième tirage :

- **DCA** : 6753619, 6757987, 6697784, 6828781, 6718480, 6896720, 6816689, 6989262, 6668093, 6997003, 6610131, 6725592, 6784123, 6757751, 6814859, 6639793, 6808889, 6712737, 7004932, 6660154.
- **DCADEMAT** : 6532363, 6704294, 6773066, 6643665, 6654468, 6746834, 6633726, 6730605, 6910797, 6759494, 6858520, 6943813, 6720088, 6902280, 6588272, 6788459, 6566093, 6571373, 6701551, 6762323.

Les cinq excusées du troisième tirage, chacune lue dans RIG_DEV :

| Demande | Ce qui diffère | Preuve |
|---|---|---|
| 6668093 | nom de la société | renommée depuis : ses demandes portent l'ancien nom jusqu'en mai 2025, le nouveau à partir du 24/07/2025 |
| 6639793 | adresse mail de la lettre de réclamation | la lettre du 09/04/2025 n'en a pas, les éditions du dépôt du 22/04/2025 au même client l'ont : saisie entre les deux |
| 7004932 | demande non marquée « facturée » | facture refaite 1 h 30 après par un agent ; 126 des 150 dépôts facturés sans la marque depuis juin 2025 ont une facture refaite |
| 6746834 | lettre de réclamation sans courriel, son affranchissement facturé | réglages d'alors : courriel de réclamation à partir du 24/07/2025 (réclamée le 23), affranchissement facturé jusqu'au 29/07/2025 (déposée le 29) |
| 6858520 | article de l'injonction déposée (`24-DCAINJF_DEPO`) | tapé par l'agent : aucun code de RIG v2 ne l'ajoute, 1 fois au guichet contre 281 en dématérialisé, 11 dépôts sur 58 en septembre 2025, 69 sur 72 en janvier 2026, 45 sur 92 en février : un usage, pas une règle ; l'écran le permet (« Articles ») |

Celles du tirage du lot 33 : 6672962 (arrondi du TTC d'un tarif changé depuis), 6717745 (siège déménagé depuis).

| Défaut | Suite | Demandes touchées |
|---|---|---|
| D1 évènement « objet du dépôt » | corrigé | 40/40 (lot 33) |
| D2 facture modifiable | corrigé pour tout écran (`EditionsV2.VerrouillerFacture`) : DCA, DCADEMAT, ORDOSIGN, MPC, MJUD | 40/40 |
| D3 date de clôture dans le nom | corrigé | 26/40 |
| D4 courriel du déposant INPI | corrigé : modèle, objet, texte et ligne dans la file, **jamais envoyé** (passage `EnvoiDocuments`, éteint hors `Courriels:Production`) ; les pièces jointes restent à la file d'envoi | 20 DCADEMAT |
| D5 déjà à l'INPI | corrigé | 20 DCADEMAT |
| D6 « . » dans l'adresse | corrigé, et « 570A » collé | ~18/40 |
| D7 références du client | corrigé : celles du paiement du flux, proposées à l'écran | 12/40 |
| D8 demande du guichet doublée | corrigé : champ « Demande en attente », montré par « Vérifier » ; « neuve » pour en ouvrir une autre | 48 % des DCA |
| D9 adresse mail du dépôt | corrigé | 6/20 |
| D10 frais de réclamation | corrigé : champ « Frais de réclamation », proposé d'après `DCA_INPI_CODE_ARTICLE_RECLAM` | 4/4 |
| D11 réclamation facturée deux fois | **pas un défaut** : RIG v2 propose les deux, l'agent en retire (13 dépôts du guichet sur 62) ; la V3 le permet dans « Articles » | 1/40 |
| D12 destinataire de la demande (`EXPRIMER`) non écrit, vu par ce lot | corrigé ; 30 128 dépôts sur 30 139 | tous |
| D13 exercice différent de celui du flux : refusé | corrigé, avec avertissement à confirmer | 180 sur 15 107 depuis juin 2025 |
| D14 XML de la facture non rangé en GED | corrigé pour toute facture (`EcritureFactures.RangerFluxAsync`) ; RIG v2 le range depuis le 09/03/2026 | toutes les factures d'aujourd'hui |
| D15 un seul motif par réclamation | corrigé : champ « Autres motifs » | 2 299 décisions sur 8 983 |
| D16 comptes consolidés annoncés par le seul XML pris pour des comptes sociaux | corrigé | 47 depuis juin 2025 |
| D17 réclamée sur un exercice, déposée sur un autre : refusée | corrigé | 37 depuis juin 2025 |
| Confidentialité perdue (RIG v2 laisse les colonnes à 0) | corrigé : relue dans le XML ; montrée dans la liste, cochée par « Vérifier » même quand il refuse, à confirmer si l'agent la retire | ~11 300 dépôts de juin 2025 à mars 2026 |

**Affranchissement 801.** Il vient de la composition du titre (table `ARTICLE_COMPOSITION`, `Facture.cs:680-738`). RIG_DEV l'avait encore en juillet 2026 ; elle a été vidée depuis, RIG_RECETTE la garde. La V3 suit la composition
importée : avant la bascule, vérifier que celle de production a bien le 801. **Reste inexpliqué** : du 5 au 22 janvier 2026, une relance d'un dépôt de l'INPI est facturée sans 801 plus d'une fois sur deux (123 titres sur 190 du 5 au 25), le guichet jamais ; 6909088 et 6943813 en sont, comptées en écart.

**Agrafage.** Ce n'est pas un choix de l'agent ni de son imprimante : du 25/02 au 24/03/2026, les 512 bordereaux de numérisation du guichet sont tous agrafés, les réclamations du guichet presque toutes (509 sur 539 en février et mars), celles du dématérialisé jamais, sur les mêmes imprimantes.
Le réglage `PRMED_AGRAFAGE` (`LOT1_CDCA_2_IMP`, `BDX_MANDA_DCA`, `LOT1_ARECLAREJ_6_IMP`) vaut 0 dans RIG_DEV aujourd'hui, et la V3 le suit : avant la bascule, vérifier qu'il vaut 1 en production, sinon plus rien n'est agrafé.

**Écran.** Lu sur capture le 24/12/2026, sur un vrai dépôt dont RIG v2 a laissé les colonnes à 0 : la liste dit « Flux INPI · comptes confidentiels », « Vérifier » coche « Bilan confidentiel ». L'agent peut saisir comme dans RIG v2 : demande en attente, frais,
plusieurs motifs, références, courriel. Manquent encore les deux libellés d'OPE_ACTES « holding » et « rapport du commissaire aux comptes » (affichage seul).

**Jeux.** `tests/EcransGeneresBaseCheck/Jeux/Apres/PROC_DCA` blocs 13 à 24, plus un contrôle de facture verrouillée dans `Apres/PROC_MJUD`, `Apres/PROC_MPC` et `PROC_ORDOSIGN`. Blocs 13 à 21 joués sur le code d'avant (a0bc6de4) : 28 échecs ; verts sur le nouveau.

## Défauts des écrans

Taille : P = petite (une ligne ou une valeur), M = moyenne, G = grosse. « Touchées » = parmi les demandes tirées ; la fréquence dans RIG_DEV est dite quand elle a été mesurée.
Chemins V3 : `EG/` = `Serveur/Socle/EcransGeneres/`, `EM/` = `Serveur/Socle/EcransMain/`. Chemins RIG v2 : sous `D:\RigApplication\Source`.

### PROC_DCA

| # | Ce que l'agent verrait | V3 | RIG v2 | Touchées | Taille |
|---|---|---|---|---:|---|
| D1 | rien ; l'évènement est marqué « objet du dépôt » à tort | `EG/DepotsRcsV2.cs:214` (`EstObjetDepot` = true) | `DossierRCS.cs` (~:266, AddEvenementRcs) ; 0 sur environ 30 000 dépôts depuis 2025 | 40/40 | P |
| D2 | la facture en file reste modifiable, RIG v2 la verrouille | `EG/EditionsV2.cs:151` (`DMNED_READ_ONLY` = false) | `DemandeEdition.cs:1297` | 40/40 | P |
| D3 | nom de la demande sans la date de clôture (« SOCIÉTÉ (31/12/2024) ») | `EG/EcrivainComptesAnnuels.cs` | `ETP_EXERCICES.cs:114`, `:127` ; règle en service depuis fin juillet 2025 | 26/40 | P |
| D4 | **le déposant dématérialisé ne reçoit plus son courriel** : ni objet, ni corps, ni pièces jointes, ni envoi à la validation | `EG/EcrivainComptesAnnuels.cs` ne lit pas les réglages `INPI_MODELE_EMAIL_DCA` et `_RECLA`, pourtant repris dans `soc.Reglage` | `PROC_DCA.cs:1167-1200` | 20/20 DCADEMAT | M |
| D5 | dépôt reçu de l'INPI non marqué « déjà à l'INPI » : il risque de lui être renvoyé | `EG/DepotsRcsV2.cs:199` (`EstEnvoyeInpi` = `s.EnvoiInpi`, non posé par `EcrivainComptesAnnuels.cs`) | `ActionRcs.cs:240-241` | 20/20 DCADEMAT | P |
| D6 | « . » imprimé dans l'adresse de la facture quand la voie est dans le complément | `EM/EcritureFactures.cs:185` | `Facture.cs:839-848` (un blanc) | ~18/40 | P |
| D7 | références du client absentes de la facture | `EM/EcritureFactures.cs:177-180` (colonne `FACTU_REFERENCES_CLIENT` non écrite) | `Facture.cs:178` | 12/40 | P |
| D8 | **une demande déjà en attente au guichet reste en attente, la V3 en crée une seconde** | `EG/EcrivainComptesAnnuels.cs` (toujours une demande neuve) | la demande ouverte est reprise ; 48 % des 8 838 DCA depuis 2025 naissent d'une demande mère | 7/20 DCA | M |
| D9 | l'édition part à l'adresse mail du client, pas à celle du dépôt reçu | `EG/EcrivainComptesAnnuels.cs` | le courriel du flux (`DMTDCA_XML`) | 6/20 DCADEMAT | P |
| D10 | frais de réclamation non notés sur l'évènement attendu | `EG/EcrivainComptesAnnuels.cs` | `PROC_DCA.cs:620-630`, `:768-780` | 4/4 réclamations INPI | P |
| D11 | réclamation facturée deux fois (6672962), à confirmer | `EG/EcrivainComptesAnnuels.cs` | une seule facture dans RIG_DEV | 1/40 | P |

À prévoir le jour de la bascule : RIG v2 ne remplit pas `DMTDCA_CONFIDENTIALITE` et relit la confidentialité dans le flux (`FluxGeneriqueDca.cs:201-206`) ; la V3 l'écrit à la réception (`DematComptesAnnuels.cs:395`).
Un dépôt reçu par RIG v2 et traité dans la V3 paraîtrait **non confidentiel**. L'outil pose la valeur pour comparer le reste.

### PROC_ORDOSIGN

| # | Ce que l'agent verrait | V3 | RIG v2 | Touchées | Taille |
|---|---|---|---|---:|---|
| O1 | **l'ordonnance est datée du jour de la signature, pas de la date prévue**, et aucun champ ne permet de la changer ; le numéro de minute suit | `EG/EcrivainOrdonnancesASigner.cs:234`, `Pont/EcransGeneres/ModifierEnvois.cs:165-197` | `OPE_LISTE_ORDONNANCES.cs:1000-1002` (préremplie par `DCJDC_DATE_PREVUE`), `:2705` ; date prévue gardée sur 1 086 des 1 087 de février 2026, 833 des 847 de mars | 19/20 | M |
| O2 | rien ; la demande n'est pas reliée à l'évènement de la notification | `EG/EcrivainOrdonnancesASigner.cs:465` (LierAsync ne pose que la procédure) | lien `2V` sur 99 % des ORDOSIGN | 19/20 | P |
| O3 | facture modifiable (12), et pas en recto verso (6) | `EG/EditionsV2.cs:151` | `OPE_LISTE_ORDONNANCES.cs:2814` | 12/20 | P |
| O4 | **le courrier du mandataire est imprimé au lieu d'être déposé à son coffre-fort** | `EG/EcrivainOrdonnancesASigner.cs:1076` (ne connaît que les destinataires `INST_`) | `DecisionJudiciaire.cs:1840-1872` (ADeposerCoffre) | ~9/20 (procédures collectives) | M |
| O5 | numéro de la procédure collective absent des éditions | `EG/EcrivainOrdonnancesASigner.cs:465` | rôle, RJ et répertoire dans RIG_DEV | ~9/20 | P |

### PROC_INTEGCREANCE

| # | Ce que l'agent verrait | V3 | RIG v2 | Touchées | Taille |
|---|---|---|---|---:|---|
| C1 | demande validée **sans date de validation** : absente des listes par date | `EG/EcrivainIntegrationCreances.cs:125`, `:138` (l'état seul) | `OPE_CREANCES_BASE.cs:373-380` ; 0 sans date sur environ 13 860 | 19/20, seul écart de 15 | P |
| C2 | contestation refusée : « date de l'acte introductif » exigée, **aucun champ pour la saisir** | `EG/ContestationsCreancesV2.cs:190`, `Pont/EcransGeneres/Facturer.cs:78` (le champ n'existe que dans `ExpressoPc.cs:493`) | `OPE_INFOS_PC_CREANCES.cs:163` ; 3 372 créances contestées sur 4 147 arrivent sans date (81 %) | 3/5 contestations | M |
| C3 | la demande de contestation n'a ni numéro, ni lien vers son affaire et sa procédure : introuvable par le numéro de rôle | `EG/ContestationsCreancesV2.cs:315-321` (`RattacherAsync`, `CreationV2.cs:457`, n'est pas appelée) | 5 163 sur 5 163 ont leur numéro et leur procédure, 4 235 l'instance | 4/4 | P |
| C4 | la demande du lot (« Contestations de 15 créances pour… ») n'existe pas | `EG/EcrivainIntegrationCreances.cs` | `OPE_CREANCES_CONTESTATION.cs:327-337` ; 589 depuis 2025 | 1/1 | P |
| C5 | nom de l'affaire « CRÉANCIER # DÉBITEUR » au lieu du créancier seul ; mode de présentation du débiteur, texte de l'acte et première audience vides | `EG/ContestationsCreancesV2.cs:327-353` | `IntegrationCreances.cs:232`, `:278`, `:302`, `:313` | 4/4 | P |

### PROC_MPC

| # | Ce que l'agent verrait | V3 | RIG v2 | Touchées | Taille |
|---|---|---|---|---:|---|
| P1 | une modification faite depuis la procédure sur une de ses affaires sort en demande **MJUD**, sans le numéro de la procédure | `EG/LecteurProceduresCollectives.cs:88` (choix écrit : l'affaire s'ouvre dans la fiche MJUD) | `PROC_MPC.cs:194-306` | 13/20 (9 283 demandes MPC sur 14 318 depuis 2025) | M |
| P2 | **un évènement « avec dépôt » saisi sur une affaire ne crée ni le dépôt ni son certificat**, sans le dire | `EG/EtapesInstanceV2.cs:1856` | `OPE_DEPOT.cs:174-276` ; 2 433 demandes depuis 2025 | 7/20 | G |
| P3 | l'auteur et le texte de l'évènement ne se saisissent pas : le texte standard remplace celui de l'agent | `Pont/EcransGeneres/ModifierAffaire.cs:203-218` (aucun champ) | étape « Événements » de PROC_MPC | 3/20 | P |
| P4 | demande MPC sans date de validation ni numéro d'arrivée | `EG/EcrivainProceduresCollectives.cs:970` (`CreerDemandeAsync`, sans l'arrivée) | `Demande.cs:476-517` | 3/3 (sur la procédure, avec demande) | P |
| P5 | aucune demande quand rien n'est facturé ni édité | `EG/EcrivainProceduresCollectives.cs:71` (décision du chef déjà écrite) | RIG v2 en pose toujours une | 2/20 | P |
| P6 | **modification refusée : « Aucun article facturé »**, sans moyen de dire « rien à facturer » | `EG/EcrivainProceduresCollectives.cs:881` | 1 675 des 2 481 demandes sur une procédure hors forfait n'ont aucun article (68 %) | 1/20 | P |
| P7 | évènement à publier au journal d'annonces légales (3PLSAUV) refusé | `EG/EcrivainProceduresCollectives.cs`, refus écrit « ne la pose pas encore » | RIG v2 pose l'annonce | 1/20 | M |
| P8 | facture modifiable et imprimée d'office | `EG/EditionsV2.cs:151` | `DemandeEdition.cs:1297` | 3/3 factures | P |

### PROC_MJUD

| # | Ce que l'agent verrait | V3 | RIG v2 | Touchées | Taille |
|---|---|---|---|---:|---|
| J1 | facture modifiable | `EG/EditionsV2.cs:151` | `DemandeEdition.cs:1297` | 2/3 factures | P |
| J2 | **articles facturés tout de suite** ; RIG v2 sait les noter et les facturer plus tard, avec la facture finale : le client recevrait deux factures | `EG/EcrivainInstanceJudiciaire.cs:40` (une facture à chaque fois) | étape Facturation, réglages `MJUD_TYPE_FACTURATION_…` (`OPE_FACTU_JUD.cs:372-374`) ; 326 des 1 956 demandes avec articles n'ont pas de facture à elles (17 %) | 1/20 | M |
| J3 | rien ; la demande n'est pas reliée à l'évènement, et un placet est édité en plus | `EG/EcrivainInstanceJudiciaire.cs` | lien `2V` | 1/20 | P |

## Écarts excusés, un par un

- **MJUD 6814768** : l'agent a coché l'impression de l'ordonnance (case de l'édition). **MJUD 6869945** (et une ligne de 6947302) : « ressort » choisi par l'agent ; pour ce type RIG_DEV en compte 375 à « 0 » et 396 à « 2 », aucune règle ; l'étape Décision de la V3 a la valeur, l'outil ne la ressaisit pas.
- **Affranchissement 801 manquant** (relances DCA, MJUD 6970777 et 6947302, MPC 6817694) : la composition de ces titres dans RIG_DEV n'a pas le 801, alors que les demandes l'ont (858 sur 866 pour 24-DCAINJF_DEPO). La V3 suit la composition ; **la source du 801 n'a pas été trouvée**, l'écart ne compte pour aucune demande devenue identique.
- **DCA** : agrafage (réglage `PRMED_AGRAFAGE`, à 0 dans RIG_DEV aujourd'hui ; voir « Agrafage », lot 35) ; impression des éditions INPI de 7 demandes (réglage passé à 0 fin juillet 2025) ; lettre de réclamation, exemplaires et impression (réglage changé) ; pièce de résultat « commandable » sur 5 (`DepotRcs.cs:105` la crée non commandable) ; bordereau du mandataire décoché par l'agent (3) ; lettre d'avertissement de 6577375 (case de l'agent) ; adresse, client ou dossier changés depuis : 6569755, 6762681, 6731457, 6717745.
- **ORDOSIGN** : titre exécutoire des 3 injonctions de payer (le PDF n'est pas dans le jeu) et sa nature au Tribunal digital ; mandataires ou procureur renommés, adresses mail complétées depuis ; 6734334 (43 décisions, 21 présentes dans le jeu) ; 6734376 (rejouée après sa demande mère). À confirmer : 2 exemplaires au lieu d'un sur 6998922 et 6803421.
- **INTCREA** : convocations du débiteur et liste des contestations en plus : les contestations tirées appartiennent à un lot dont RIG v2 ne convoque le débiteur qu'une fois ; rejouée seule, chacune est la première. Adresse mail d'un mandataire complétée depuis (6803556). L'audience est celle notée sur la créance.
- **MPC** : indicateur et date EXPERIAN (un service les pose après) ; adresses mail de mandataires complétées ; pièces numérisées jointes par l'agent (6882427, 6782896, 6984175) ; montant libre des débours de 6606738 et 6815233 (tapé par l'agent, non ressaisi par l'outil).
- Aucune de ces excuses ne rend identique une demande de DCA, ORDOSIGN, INTCREA ou MPC : chacune garde au moins un défaut du tableau de son écran.

## Limites

- Une valeur que seul l'agent connaissait (texte libre, case cochée puis décochée) est ressaisie depuis ce que RIG v2 a enregistré, quand l'écran a le champ.
- Dates : la V3 enregistre au jour du rejeu ; les dates du jour de la demande sont comparées entre elles.
- Rien n'est parti vers l'extérieur ; ni nom ni adresse ne figure ici.

## INTCREA corrigé et remesuré (lot 37, 24/12/2026)

Demandes de RIG_DEV validées avant le 25/03/2026, rejouées par la route de l'écran, une contestation avec tout son lot. Une base à soi, remise à neuf avant chaque rejeu.

| Tirage | Quand | Demandes | Identiques | Excusées | Taux |
|---|---|---:|---:|---:|---:|
| Lot 33, rejoué | code final | 20 | 19 | 1 | 100 % |
| Neuf, graine `lot37` | 19 h 22, avant les corrections 8 et 9 ci-dessous | 20 | 12 | 5 | 85 % |
| Le même, rejoué | code final | 20 | 12 | 8 | 100 % |
| **Neuf, graine `lot37b`** | **19 h 42, premier et seul passage, avant toute retouche** | **20** | **17** | **3** | **100 %** |
| 10 contestations, graine `lot37` | 19 h 22 | 10 | 4 | 6 | 100 % |
| 10 contestations, graine `lot37b` | 19 h 42, premier passage | 10 | 8 | 2 | 100 % |

Le tirage `lot37` a trouvé de vrais défauts : il ne compte plus pour le code corrigé. C'est le tirage `lot37b`, tiré après coup et sans rien changer ensuite au comportement rejoué, qui fait foi.
Sans aucune excuse, il donne 85 % (17 sur 20).

```
RigV3.Repetition tirer-demandes --codes INTCREA --nombre 20 --avant 2026-03-25 --graine lot37  --exclure ecrans.md,tirages-lot33.md
RigV3.Repetition tirer-demandes --codes INTCREA --nombre 10 --avant 2026-03-25 --graine lot37  --nom Contestation --exclure ecrans.md,tirages-lot33.md,<les 20>
RigV3.Repetition tirer-demandes --codes INTCREA --nombre 20 --avant 2026-03-25 --graine lot37b --exclure ecrans.md,tirages-lot33.md,<les 30>
RigV3.Repetition tirer-demandes --codes INTCREA --nombre 10 --avant 2026-03-25 --graine lot37b --nom Contestation --exclure ecrans.md,tirages-lot33.md,<les 50>
RigV3.Repetition demandes-a-soi --judiciaires --demandes <ids> --fichier <jeu a soi> ; RigV3.Repetition rejouer-creances --demandes <ids> --serveur <url> --fichier <jeu a soi>
```

- `lot37` : 6804645, 6560676, 6803603, 6723214, 6680029, 6874445, 6784879, 6679478, 6595523, 6548774, 6671452, 6909990, 6943559, 6909293, 6594976, 6679642, 6714760, 6560102, 6766965, 6714639.
- `lot37`, contestations : 6909875, 6724435, 6986529, 6910049, 6648261, 6937620, 6725970, 6874482, 6770189, 6821551.
- `lot37b` : 6993948, 6548766, 6602691, 6775309, 6595516, 6993886, 6919876, 6992925, 6818911, 6960134, 6549594, 6855310, 6715190, 6767108, 6540882, 6646032, 6788243, 6968123, 7022544, 6993437.
- `lot37b`, contestations : 6769193, 7019929, 6770202, 6774881, 6995697, 6549728, 6823094, 6962870, 6854714, 6549604.

### Défauts corrigés, chacun avec son jeu rouge puis vert (Jeux/Apres/PROC_INTEGCREANCE, sauf mention)

1. **Demande validée sans date** : posée par `CreationV2.InsererAsync` à la création, par `CreationV2.DaterValidationAsync` ailleurs (10 écritures de Serveur/Socle). Garde : `EcransGeneresCheck/ValidationDatee.cs`.
2. **Date de l'acte introductif** : l'écran la demande ; sans elle le champ est rouge, une seule fois pour tout le lot. RIG v2, lui, écrit la date du jour sans rien dire.
3. **Numéro et liens** : le rôle de l'affaire ; liée à l'affaire, à la procédure et à l'évènement de sa première édition.
4. **Demande du lot** « Contestations de N créances pour… », avec la facture et la liste des contestations.
5. **L'affaire** : nommée du créancier seul, texte de l'acte, première audience, débiteur présenté « A ».
6. **Un créancier sans mandataire n'était convoqué par aucun courrier** : la partie n'avait pas de numéro source.
7. **Qui convoquer** : le débiteur ou son dirigeant, le créancier ou son mandataire, ou aucune édition, au choix de l'agent.
8. **Recommandé vers l'étranger** : il part du greffe, jamais de la file Amitel (177 convocations de RIG_DEV depuis 2024, 0 dans la file).
9. **Avis et bordereau d'admission** : type et maquette que RIG v2 enregistre (`EMISSION_SIMPLE`, `ETCREA_Avis_<greffe>` ; Jeux/PROC_INTEGCREANCE).

### Écarts excusés, un par un

- **Adresse, courriel ou nom d'un mandataire changés depuis** (éditions de RIG_DEV du même mandataire avant et après) : 6803556 ; 6803603, 6671452, 6714760, 6909990, 6560102 ; 6910049, 6648261 ; 6769193.
- **Références du mandataire** (`CREPC_REFERENCES_MAND`, `PRT_REFERENCES_MANDATAIRE`) : RIG v2 ne les a écrites qu'à partir d'octobre 2025, 0 fois sur 206 contestations et 0 fois sur 455 admissions de janvier à septembre 2025 ; la V3 suit la version actuelle : 6594976, 6767108, 6788243, 6774881.
- **Mode de présentation « RA » du débiteur** : posé à l'audience. Affaires de contestation dont l'audience est à venir : 403, toutes « A » ; audience tenue : 508 « RA ». Chacune des demandes ci-après a son audience tenue et sa décision : 6784879 ; 6937620, 6821551 ; 6855310, 6774881.
- **Bordereau non imprimé** : 0 jusqu'en août 2025, 1 depuis novembre 2025 : 6560102.
- **Imprimé de La Poste d'un créancier étranger** (6714639, 24/06/2025) : RIG v2 ne l'enregistre plus depuis juillet 2025.
- **Second liquidateur** (6714639) : RIG v2 et la V3 proposent les deux ; l'agent en a décoché un. Sur les procédures à plusieurs liquidateurs, certains lots en convoquent deux, d'autres un seul, pas toujours le premier.
- **Convocation retirée de la file Amitel** (6986529, 13/02/2026) : choix de l'agent ce jour-là, 42 convocations sans file contre 168 dans la file le même mois.
- **Éditions effacées depuis** (6725970) : ses liens prouvent qu'elles ont existé.

### L'écran, comparé à celui de RIG v2

- Demandé comme dans RIG v2 : date de l'acte introductif, cabinet, heure, type de classement, lieu, juge, greffier, date prévue. Vu à l'écran : deux contestations sans date refusées en rouge, puis intégrées au 15/01/2026.
- RIG v2 choisit les destinataires au tableau des éditions, avant l'enregistrement ; la V3 le fait par trois choix avant l'intégration, puis au tableau des éditions en attente (un liquidateur, la file).
- **Limite** : un lot de 149 contestations s'intègre en 53 s (plus de 5 min avant ce lot), mais l'application n'attend une réponse que 30 s. Au-delà d'environ 85 contestations elle dit « Résultat inconnu » alors que l'intégration aboutit ; 5 à 10 lots sur 589 depuis 2025.
- Non repris : une admission à l'état 6 ou sur une procédure ouverte avant le 15/02/2009 (RIG v2 crée une instance) est refusée, avec son motif.

## MPC et MJUD repris (lot 38, plan-9ec7f16d, 25/12/2026, conv-3178)

Demandes de RIG_DEV validées avant le 25/03/2026, rejouées par la route de l'écran. Une base à soi, remise à neuf avant chaque rejeu. « Sans écart » compte les écarts excusés ci-dessous.

| Tirage | Quand | MPC | MJUD |
|---|---|---:|---:|
| Lot 33, avant ce lot | 24/12/2026 | 0/20 | 14/20 |
| Neuf, graine `lot38` | premier passage | 15/20 | 18/20 |
| Neuf, graine `lot38b` | premier passage | 16/20 | 16/20 |
| Neuf, graine `lot38c` | premier passage | 16/20 | 20/20 |
| **Neuf, graine `lot38d`** | **25/12/2026, 8 h 48, premier passage, avant toute retouche** | **19/20 (95 %), dont 9 excusées** | **19/20 (95 %), dont 3 excusées** |
| `lot38d`, rejoué | code final, main réuni | 19/20 | 19/20 |
| Lot 33, rejoué | code final, main réuni | 20/20, dont 10 excusées | 20/20, dont 4 excusées |

Les trois premiers tirages ont trouvé de vrais défauts, corrigés ensuite : ils ne comptent plus. `lot38d`, tiré après, fait foi. Sans aucune excuse, il donne 50 % (MPC) et 80 % (MJUD).
Le choix des destinataires fait par l'agent est ressaisi depuis la demande d'origine, comme il l'a fait à l'écran. Sans cette ressaisie (`RIGV3_REJEU_SANS_CHOIX=1`) : MPC 16/20, MJUD 19/20.

**Règle de tirage MJUD** (`--geste-connu`) : ne sont tirées que les demandes qui disent ce que l'agent a fait, c'est-à-dire liées à une décision (2W), un évènement (2V) ou un dépôt (2D), ou portant un article. Une modification de partie, d'appel ou de note ne laisse aucune trace de l'ancienne valeur : rien ne permet de la rejouer.

```
RigV3.Repetition tirer-demandes --codes MPC  --nombre 20 --avant 2026-03-25 --graine lot38d --exclure ecrans.md,tirages-lot33.md,<les tirages precedents>
RigV3.Repetition tirer-demandes --codes MJUD --nombre 20 --avant 2026-03-25 --graine lot38d --geste-connu --exclure ecrans.md,tirages-lot33.md,<les tirages precedents>
RigV3.Repetition demandes-a-soi --judiciaires --demandes <ids> --fichier <jeu a soi>
RigV3.Repetition rejouer-procedure | rejouer-affaire --demandes <ids> --serveur <url> --fichier <jeu a soi>
```

- `lot38` MPC : 6799437, 6691827, 6638331, 6536038, 6906751, 6656654, 6809705, 6817860, 6684781, 6626369, 6961583, 6992397, 6730904, 6727227, 6569195, 6676134, 6765530, 6886598, 6557292, 6576144.
- `lot38` MJUD : 6841161, 6779575, 6904860, 6610774, 6923037, 6696122, 6806965, 6792519, 6670466, 6741820, 6917650, 6947221, 6690702, 6799403, 6917483, 6799373, 6869977, 6947500, 6581809, 6742395.
- `lot38b` MPC : 7003623, 6718456, 6978626, 6778899, 6763924, 7027016, 6615208, 6991112, 6934621, 6723411, 6893031, 6963696, 6699896, 6745693, 6727714, 6920785, 6626390, 6827083, 6705659, 6819669.
- `lot38b` MJUD : 6581471, 6557707, 6922985, 6878943, 6773472, 6895843, 6914725, 6922417, 6674752, 6652276, 6798877, 6609363, 6905094, 7012477, 6670525, 6903559, 6989970, 6914665, 6579355, 6646278.
- `lot38c` MPC : 6553396, 6722704, 6617294, 6820080, 6874919, 6704779, 6749089, 6849436, 6858078, 6667167, 7001840, 6851073, 6694228, 6646305, 6717240, 6579695, 6534175, 6541573, 6956718, 6944995.
- `lot38c` MJUD : 6928712, 6989500, 6917742, 6553490, 6783696, 6572144, 6788946, 6583826, 6814852, 6886029, 6863660, 6629889, 6878968, 6827193, 6608012, 6878747, 6966296, 6780092, 6832388, 6935041.
- `lot38d` MPC : 6989750, 6573797, 6581309, 6945463, 6679329, 6532191, 6703428, 6817732, 6898145, 6557768, 6551287, 6661214, 7001613, 6811524, 6824111, 6796904, 7020277, 6862789, 6913413, 7027028.
- `lot38d` MJUD : 6923693, 6623293, 6799463, 6615594, 6791116, 6670473, 6547537, 6681787, 7010134, 6611135, 6859212, 6945961, 6583030, 6905851, 6682675, 7009455, 6555452, 6969804, 6861736, 6930784.

### Défauts corrigés, avec leur jeu rouge puis vert (Jeux/Apres/PROC_MPC et PROC_MJUD)

Rouge : les mêmes jeux sur le main d'avant (e7a2717a), 95 échecs, dont 7 dus aux seuls numéros du banc partiel. Vert : le banc entier.

1. **P1** — une affaire ouverte depuis sa procédure sort une demande MPC, au rôle de l'affaire et au numéro de la procédure (MJUD, blocs 73 à 80).
2. **P2** — un évènement « avec dépôt » sur une affaire crée le dépôt et son certificat (MJUD 73 à 75).
3. **P3** — auteur et texte de l'évènement, texte de la mention d'office et de l'annonce légale (MPC 194, 195).
4. **P4, P5** — chaque modification a sa demande, datée et avec son arrivée, même sans facture ni édition (MPC 1 à 4, 12, 14, 18, 33).
5. **P6** — « Rien à facturer » (MPC 193, MJUD 89).
6. **P7** — un code avec annonce légale est accepté : la publicité est posée, rien n'est envoyé (MPC 25).
7. **J2** — articles tarifés sans facture, repris par la facture finale ; débours au montant libre (MJUD 84, 85).
8. **J3** — la demande est reliée à l'évènement, au dépôt et à la décision ; plus de placet en trop (MJUD 73).
9. **Destinataires** des éditions et des certificats au choix, plusieurs évènements à la fois, pièces numérisées de l'affaire jointes (MJUD 76 à 83, MPC 195 à 197).
10. **Article compté par demandeur** : erreur technique (MJUD 88).

Aussi : la « Correction d'instance » (PROC_XAFF), qui partage ces rubriques, montre les mêmes champs d'évènement et de décision.

### Écarts excusés, un par un

- **Coordonnées ou nom changés depuis** (la V3 lit la fiche d'aujourd'hui) : lot 33 MPC 6882427, 6984175, 6764065 (courriel), 6782896 (procureur), 6620385 (adresse), 6986905, 6698807 (nom), 6817694 (civilité) ; `lot38d` MPC 6679329, 6551287, 6913413 (courriel), 6817732 (civilité).
- **Nombre d'exemplaires, impression ou envoi, réglés autrement depuis** : lot 33 MPC 6882427, 6984175, 6620385, 6698807, MJUD 6814768 ; `lot38d` MPC 6573797, 6679329, 6551287, 6913413.
- **Édition XML de la version du moment** : lot 33 MPC 6817694, 6606738, 6815233, MJUD 6970777, 6947302 ; `lot38d` MPC 6581309 (et coffre), 6532191, 6898145, 6817732, MJUD 7010134, 6969804.
- **Procédure ouverte après la demande** : lot 33 MPC 6606738 ; `lot38d` MPC 7020277.
- **Article facturé par une autre demande, un autre jour** : lot 33 MJUD 6633873 ; `lot38d` MJUD 6682675.

### Écarts restants de `lot38d`

- MPC 6862789 : le libellé source de la « Fiche Président » porte le nom de l'affaire en plus de celui de la procédure.
- MJUD 6615594 : quatre articles facturés trois mois plus tard ; la V3 les a facturés le jour même.

### L'écran, comparé à celui de RIG v2

- Joué à l'écran : procédure 2022RJ0288, affaire 2022JC01646 cochée dans « Instances liées », évènement 4DREQJC du 24/12/2026 : dépôt DIV2026/00887, certificat DEPOT_INS au document interne, une demande MPC validée. La fiche dit « cette modification s'enregistre au nom de la procédure ».
- Même contenu saisissable que RIG v2 : code, date, auteur, texte, catégorie de dépôt, certificat, destinataires, pièce.
- **Différence** : RIG v2 coche les destinataires et les évènements dans des tableaux ; la V3 les fait taper, une ligne chacun (code et date), sans liste où choisir. C'est complet mais moins commode.

### Non repris (rares)

- L'édition « Suppr. EP » quand un évènement est supprimé depuis une affaire (39 MPC sur 14 328).
- Un destinataire libre au tableau des éditions ; un créancier absent de la liste de l'affaire.
- Le débours placé en colonne BODACC (7027969) ; « Me » devant l'avocat facturé.
- Le mandataire d'une mission déjà finie (6649916, 7029940).
- Le courriel type PROV ajouté à la main ; plusieurs évènements à courriers distincts avec un destinataire ajouté ; le casier judiciaire dans « Autres évènements survenus ».
