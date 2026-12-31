# Couverture de RIG v2 par la V3 — inventaire rejouable

## Passe 4 du 21/12/2026 — peut-on couper la base V2 ?

<!-- fix-ok: chiffres de la passe 4 remesurés par `.\tests.ps1 CouvertureV2 -Detail` (code 0, 21/12/2026) : reprise 22 restantes dont 0 P1, dépendances 24 restantes dont 20 P1, total P1 1 025 ; feu vert code 4 lu dans repetition-jour-j.md (lot 7). -->

**Non. La coupure est refusée (code 4).** Les 26 tables prioritaires ont maintenant une règle définitive.
Il reste 22 tables provisoires. La reprise des paramètres d’échange a été refusée. Les 20 dépendances
prioritaires ne sont pas toutes des connexions à l’ancienne base. Certaines correspondent à des fonctions
encore assurées par RIG v2 ou à une comparaison qui manque.

[Déroulé et codes de sortie de la répétition](repetition-jour-j.md) · [Dépendances](dependances-v2.md) ·
[Règles de transfert](reprise.md) · [Écrans](ecrans.md) · [Traitements](traitements.md) · [Éditions](editions.md)

### Couverture mesurée

`.\tests.ps1 CouvertureV2 -Detail` a rendu **0** sur `39734fc6` (lots 1 à 6 de `plan-e7d4ca9f`, fil conv-3042).
Ce code valide la cohérence de l’inventaire. La décision de coupure dépend aussi du transfert et des essais.
Le taux exclut les éléments sans objet. Pour un traitement ou une édition, « couvert » exige que la V3
produise le résultat depuis sa base et le compare sans écart à RIG v2 sur la même affaire.

| Famille | Éléments | Couvert | Partiel | Absent | Sans objet | Taux | Couverts en passe 3 |
|---|---:|---:|---:|---:|---:|---:|---:|
| Écrans — codes PROC_ | 437 | 93 | 104 | 196 | 44 | 23,7 % | 93 |
| Écrans — processus du catalogue | 502 | 39 | 60 | 403 | 0 | 7,8 % | 39 |
| Traitements — programmes | 123 | 1 | 12 | 92 | 18 | 1,0 % | 1 |
| Traitements — échanges | 12 | 0 | 5 | 7 | 0 | 0,0 % | 0 |
| Éditions — maquettes Crystal | 548 | 3 | 74 | 471 | 0 | 0,5 % | 3 |
| Éditions — modèles MAQUETTE | 1 096 | 135 | 218 | 743 | 0 | 12,3 % | 135 |
| Éditions — codes lot 1 | 59 | 2 | 10 | 47 | 0 | 3,4 % | 2 |
| Reprise — tables | 863 | 840 | 22 | 0 | 1 | 97,4 % | 492 |
| Dépendances à la base V2 | 104 | 60 | 24 | 0 | 20 | 71,4 % | 59 |
| **Total** | **3 744** | **1 173** | **529** | **1 959** | **83** | **32,0 %** | **824** |

Le taux passe de **22,5 % à 32,0 %**. Les 349 lignes couvertes en plus sont les 348 règles de transfert et
le pont de numérotation. Deux lignes ont rejoint l’inventaire, le lecteur `PiecesNumerisees.cs` (partiel)
et le script `coupure.sql` (sans objet en fonctionnement courant).

### Ce qui reste à terminer

Le reste additionne les lignes « partiel » et « absent ». P1 désigne les usages les plus critiques
(usage × gravité ≥ 6), P2 les scores de 3 à 5, P3 ceux de 1 à 2 et P4 ceux sans usage observé.
Les neuf familles ont toutes leurs priorités renseignées.

| Famille | P1 | P2 | P3 | P4 | Reste | P1 / reste en passe 3 |
|---|---:|---:|---:|---:|---:|---:|
| Écrans — codes PROC_ | 74 | 7 | 27 | 192 | 300 | 74 / 300 |
| Écrans — processus du catalogue | 241 | 52 | 93 | 77 | 463 | 241 / 463 |
| Traitements — programmes | 38 | 14 | 49 | 3 | 104 | 38 / 104 |
| Traitements — échanges | 11 | 1 | 0 | 0 | 12 | 11 / 12 |
| Éditions — maquettes Crystal | 1 | 0 | 0 | 544 | 545 | 1 / 545 |
| Éditions — modèles MAQUETTE | 583 | 0 | 29 | 349 | 961 | 583 / 961 |
| Éditions — codes lot 1 | 57 | 0 | 0 | 0 | 57 | 57 / 57 |
| Reprise — tables | 0 | 3 | 6 | 13 | 22 | 26 / 370 |
| Dépendances à la base V2 | 20 | 4 | 0 | 0 | 24 | 20 / 24 |
| **Total** | **1 025** | **81** | **204** | **1 178** | **2 488** | **1 051 / 2 836** |

**Dépendances P1, 20 → 20.** Le pont `pont-v3.sql` est désormais retiré à la coupure. Le nouveau lecteur
`PiecesNumerisees.cs` compte en P1 tant que la reprise de pièces réelles reste à comparer. Le détail explique
pourquoi le retrait des lectures directes de VidiGED ne change pas le total.

| Fonctions encore partielles | P1 | Ce qu’il reste à prouver ou à réaliser |
|---|---:|---|
| Pièces numérisées | 10 | Les écrans lisent désormais la GED de la V3. Reprendre les fichiers VidiGED et comparer les scans sur les mêmes affaires. |
| Actes INPI | 1 | Le PDF se lit en V3. L’original du dépôt 1956558 manque pour la comparaison. |
| Éditions | 5 | « Visualiser » range les documents fabriqués en GED et les relie à leur demande. D’autres modèles, l’impression et l’envoi restent à terminer. |
| BODACC, CFE, messages de traitement | 3 | Retours DILA et autres destinataires, émission de la liasse REGENT, Kbis XML complet et corrections. |
| Retours LRAR | 1 | Les paramètres sont lus dans `commun.RIG_PARAMETRE` de la V3, vide sur la copie répétée faute de REC-016. Les statuts La Poste viennent encore de la base commune du centre d’impression. |
| **Total** | **20** | |

### Répétition du jour J sur le port 14347

Le transfert depuis une copie fraîche de `RIG_DEV` a rendu **0** sans les paramètres d’échange.
Les 862 tables transférées représentent 1 017 752 lignes, sans rejet. Le contrôle a comparé 286 731 lignes
sans écart. **Le feu vert reste rouge (code 4)**, avec une seule base sur 40, une copie réduite,
22 règles provisoires et aucun retard de recopie mesuré. Avec `--echanges`, le transfert rend **1** (REC-016).

La V2 d’essai a été mise hors ligne, les quatre objets de numérotation retirés et le nom de la V2 vidé
au catalogue. Le serveur a répondu 200, BODACC activé en sortie locale uniquement. Aucun envoi réel.

- **Éditions 0** (1 466 contrôles) et **SansV2 0**. La facture, le Kbis et la minute REDA sont archivés
  et relus sans doublon. Les 10 gabarits de test de 3899 ont été repris au transfert, ceux de 3801 manquent.
- **ParcoursComplet 1** sur les jeux du test. Avant et après la coupure, **165 réussites sur 193**
  et les mêmes 28 échecs.
- **Échanges 1** sur la copie coupée. Le test lit la V2 comme référence. Sur le témoin séparé en lecture seule,
  **code 1** aussi, avec 11 dépôts sur 14 et l’acte INPI 1956558 absent. Après complément des seules
  bases de comparaison, **code 0** (350 contrôles). Le PDF de cet acte est reconstitué et la plieuse utilise un jeu fabriqué.

### Ce qui empêche encore de couper la base V2

- **Reprise incomplète.** Les 22 tables provisoires sont bloquantes même sans P1. La copie du 1er décembre
  n’a que 860 tables. Elle est désormais refusée faute des trois tables de signature. Toute répétition doit
  partir d’une source à jour. La reprise des paramètres d’échange (REC-016) exige en plus une copie locale
  autorisée de `COMMUN_RIG`. La base commune neuve de la V3 ne fournit pas cette référence.
  La table `commun.RIG_PARAMETRE` est vide sur la V3 obtenue. Dans la GED de cette copie réduite,
  4 219 des 4 247 lignes portant un identifiant VidiGED n’ont ni fichier ni PDF. Il reste à reprendre
  et à vérifier les pièces originales.
- **Arrêt par greffe.** Le lot 6 a mesuré l’erreur 2627 dès le deuxième greffe dont on vide `BaseV2` sur
  un même serveur. La comparaison nocturne continue aussi de programmer les greffes coupés et produit une
  fausse alerte. L’arrêt par horaires du serveur de test affecterait tous les greffes d’un serveur partagé.
- **Fonctions manquantes.** Les 1 025 P1 comprennent 641 éditions, 315 écrans, 38 programmes, 11 échanges et
  20 dépendances. Aucun des 12 partenaires n’est entièrement couvert. Une archive rangée en GED ne prouve
  ni l’impression, ni l’envoi, ni la réception par le partenaire.

### Priorités de la passe 5

1. **Rendre la coupure possible greffe par greffe.** Garder un état de coupure distinct du nom de la base,
   exclure les greffes coupés de la comparaison de nuit, vérifier la recherche nationale et la réimportation
   du catalogue. Prouver la coupure de deux greffes sur une instance tout en laissant un troisième en recopie.
2. **Finir la reprise.** Traiter d’abord les trois P2 (`CHANTIER`, `DICO_RIG`, `PARAM_EDITIONS`), puis les
   six P3 et les treize P4. Vérifier les clés sur des données non vides. Obtenir une copie autorisée de
   `COMMUN_RIG`, rejouer REC-016, reprendre les pièces VidiGED et les gabarits du greffe. Mesurer les
   40 bases entières et le retard de recopie avant de décider l’arrêt.
3. **Éditions P1 (641).** Comparer les pièces des minutes REDA, rendre le code-barres `3801_JLRAR` lisible,
   traiter `ARECLAREJ_7_IMP`, `LOT2_JC_COMCC_DR` et `G38DCARELANCE1`. Prouver l’impression et l’envoi après archivage.
4. **Écrans P1 (315).** Traiter les refus des commandes web et corriger le jeu de pièces de `PROC_SURVIP`
   avant de rejouer les 28 échecs. Vérifier « Visualiser » depuis `PROC_EPENATTENTE`, puis les usages
   fréquents `CMD_WEB`, `PROC_RSURV`, `LPLURI` et `INS_M`.
5. **Échanges et traitements.** Préparer le témoin V2 indépendamment du catalogue, inclure les 14 dépôts
   et l’acte INPI dans les copies de test. Vérifier les retours LRAR, BODACC et INPI, l’émission CFE et le Kbis XML,
   puis les autres partenaires. Garder un seul émetteur BODACC au basculement.
6. **Autres priorités.** Statuer sur les 81 P2, 204 P3 et 1 178 P4, toutes familles confondues.
   Ne classer une ligne « sans objet » que sur preuve.

## Historique des passes 1 à 3

Les tableaux et comptes rendus suivants décrivent le code de chaque passe à sa date. Les chiffres en vigueur
et les priorités de la passe 5 figurent ci-dessus.

### Chiffres historiques par famille, de la passe 1 à la passe 3

Colonne « Fin passe 3 » : `.\tests.ps1 CouvertureV2 -Detail`, code 0, relancé par le lot 9 du plan-5c192605 le 20/12/2026 sur le code
réuni de la passe 3 (`a217d3f1`, lots 1 à 8 et 10 à 17), après la correction de PROC_EPENATTENTE (priorité posée). Sommes refaites à la main
sur la sortie. Les autres colonnes et le texte qui suit sont ceux de la passe 2, gardés.

Les deux colonnes sortent de la **même commande, relancée au lot 14 le 20/12/2026** : `.\tests.ps1 CouvertureV2 -Detail` (code 0), bloc
« MESURE ». « Fin de passe 2 » = le dépôt au commit `83b1dc13` (tous les lots de la passe 2 réunis, lots 11 à 13 compris) et les homonymes
d'`editions.md` alignés par le lot 14 (même maquette sous un autre nom ou code : même statut et même preuve). « Fin de
passe 1 » = la même commande sur le commit `ff45a86f` (le dernier avant le premier lot de la passe 2), jouée dans une copie séparée du dépôt
avec le banc du lot 9 (`tests/CouvertureV2Check` du commit `6a389028`, qui imprime le reste par priorité, sans la règle VidiGED du lot 12),
code 0 ; elle redonne exactement les chiffres de la re-mesure du lot 9. Statuts : couvert / partiel / absent / sans objet ; % couvert hors
« sans objet ». La ligne Total est la somme des lignes au-dessus, faite par script sur la sortie de la commande.

| Famille | Fichier | Éléments | Fin passe 1 : c / p / a / so | % | Fin passe 2 : c / p / a / so | % | Ce qui a bougé (passe 2) | **Fin passe 3 : c / p / a / so** | **%** | Ce qui a bougé (passe 3) |
|---|---|---|---|---|---|---|---|---|---|---|
| Écrans — codes PROC_ des sources | `ecrans.md` | 437 | 94 / 103 / 196 / 44 | 23,9 % | 94 / 103 / 196 / 44 | 23,9 % | — | 93 / 104 / 196 / 44 | 23,7 % | PROC_EPENATTENTE couvert → partiel (lot 17) |
| Écrans — processus du catalogue sans code source | `ecrans.md` | 502 | 39 / 60 / 403 / 0 | 7,8 % | 39 / 60 / 403 / 0 | 7,8 % | — | 39 / 60 / 403 / 0 | 7,8 % | — |
| Traitements — programmes des sources | `traitements.md` | 123 | 1 / 7 / 97 / 18 | 1,0 % | 1 / 12 / 92 / 18 | 1,0 % | 5 absents → partiels : EdiPlieuse (lot 5), EdiBodacc (lot 6), EdiINPISupDoubleOrig (lot 7), EdiFluxGenerique et EdiDematPjControle (lot 8) | 1 / 12 / 92 / 18 | 1,0 % | — |
| Traitements — échanges par partenaire | `traitements.md` | 12 | 0 / 1 / 11 / 0 | 0,0 % | 0 / 5 / 7 / 0 | 0,0 % | 4 absents → partiels : LRAR électroniques (5), BODACC (6), INPI / RNE (7), dépôts dématérialisés (8) | 0 / 5 / 7 / 0 | 0,0 % | — |
| Éditions — maquettes Crystal des sources | `editions.md` | 548 | 3 / 74 / 471 / 0 | 0,5 % | 3 / 74 / 471 / 0 | 0,5 % | — | 3 / 74 / 471 / 0 | 0,5 % | — |
| Éditions — modèles de la table MAQUETTE | `editions.md` | 1 096 | 1 / 61 / 1 034 / 0 | 0,1 % | 135 / 218 / 743 / 0 | 12,3 % | +134 couverts (détail plus bas) ; 163 absents → partiels | 135 / 218 / 743 / 0 | 12,3 % | — |
| Éditions — codes « lot 1 » demandés depuis 2025 | `editions.md` | 59 | 0 / 9 / 50 / 0 | 0,0 % | 2 / 9 / 48 / 0 | 3,4 % | +2 couverts, codes de maquettes Crystal couvertes (lot 14) ; `ETCREA_BORD_3801` absent → partiel | 2 / 10 / 47 / 0 | 3,4 % | REDA absent → partiel (conv-2904) |
| Reprise — tables de RIG_DEV | `reprise.md` | 863 | 492 / 370 / 0 / 1 | 57,1 % | 492 / 370 / 0 / 1 | 57,1 % | — | 492 / 370 / 0 / 1 | 57,1 % | — |
| Dépendances à la base V2 | `dependances-v2.md` | 86 → 102 | 54 / 13 / 0 / 19 | 80,6 % | 59 / 24 / 0 / 19 | 71,1 % | +16 endroits : `LrarRetours.cs` (lot 5, partiel, lit COMMUN_RIG) ; 15 par la règle VidiGED du lot 12 (10 partiel dont `InpiImr.cs`, 5 couvert). Le taux baisse par le relevé élargi, pas par un recul | 59 / 24 / 0 / 19 | 71,1 % | — |
| **Total** | | **3 726 → 3 742** | 684 / 698 / 2 262 / 82 | 18,8 % | 825 / 875 / 1 960 / 82 | **22,5 %** | **+141 couverts : 136 éditions, 5 dépendances (noms VidiGED)** | **824 / 877 / 1 959 / 82** | **22,5 %** | **−1 couvert, +2 partiels, −1 absent** |

Les 136 éditions passées « couvert » (statut comparé ligne par ligne entre les deux états) :
- **128 absent → couvert** : 126 modèles « RIG .html » des processus judiciaires dont la V3 extrait les données de SA base (lot 10 :
  EDIT_EPI 45, EDIT_INS 36, EDIT_EP 26, EDIT_EPRI 19), plus `3801_CODE_BARRE` et `3801_DEPOT_PC` (lot 1) ;
- **5 partiel → couvert** : `LOT2_ENVOI_FORMA_RCS` et `LOT2_CDCA_CERTIF_DEP` (lot 1), `FACT_3_IMP` (lot 2), `KBISXML_1_PDF` (lot 3),
  `CDCA_2_IMP` (lot 4) ;
- **3 homonymes alignés au lot 14** sur leur maquette Crystal couverte au lot 4 du plan-72560f4a (même document, même banc) :
  `BORDLRAR_LOT2` (partiel → couvert, jumelle `BordLRAR.rpt`), `ETCREA_AVIS_3801` (partiel → couvert, jumelle `ETCREA_Avis.rpt`, variante
  3801 seule) et `EXPRESSO_RELCPTEPC_NET` (absent → couvert, jumelle `Expresso_RelCptePC.rpt`).

### Reste à la fin de la passe 3 et comparaison avec les passes 1 et 2

Même commande, bloc « RESTE PAR PRIORITÉ » (ajouté au banc par le lot 9 : `tests/CouvertureV2Check/Program.cs`, il range partiel + absent par
la colonne « Priorité » de chaque ligne ; aucune ligne n'est sans priorité). Priorité = usage mesuré sur RIG_DEV × gravité si absent au jour J :
P1 ≥ 6, P2 3 à 5, P3 1 à 2, P4 0 (aucune trace d'usage). La colonne « fin passe 1 » est la même commande sur `ff45a86f` (banc du lot 9),
relancée au lot 13.

| Famille | P1 | P2 | P3 | P4 | Reste | Fin passe 2 : P1 / reste | Fin passe 1 : P1 / reste |
|---|---|---|---|---|---|---|---|
| Écrans — codes PROC_ | 74 | 7 | 27 | 192 | 300 | 73 / 299 | 73 / 299 |
| Écrans — processus du catalogue | 241 | 52 | 93 | 77 | 463 | 241 / 463 | 241 / 463 |
| Traitements — programmes | 38 | 14 | 49 | 3 | 104 | 38 / 104 | 40 / 104 |
| Traitements — échanges | 11 | 1 | 0 | 0 | 12 | 11 / 12 | 11 / 12 |
| Éditions — maquettes Crystal | 1 | 0 | 0 | 544 | 545 | 1 / 545 | 1 / 545 |
| Éditions — modèles MAQUETTE | 583 | 0 | 29 | 349 | 961 | 583 / 961 | 717 / 1 095 |
| Éditions — codes lot 1 | 57 | 0 | 0 | 0 | 57 | 57 / 57 | 59 / 59 |
| Reprise — tables | 26 | 79 | 222 | 43 | 370 | 26 / 370 | 26 / 370 |
| Dépendances à la base V2 | 20 | 4 | 0 | 0 | 24 | 20 / 24 | 10 / 13 |
| **Total** | **1 051** | **157** | **420** | **1 208** | **2 836** | **1 050 / 2 835** | **1 178 / 2 960** |

Fin de passe 3 (lot 9 du plan-5c192605, même commande, code 0) : +1 P1, PROC_EPENATTENTE repassée « partiel » au lot 17 (usage 3 × gravité 3 = 9). Aucun
élément n'est sorti du reste à la passe 3 : ses lots ont fait avancer des lignes déjà « partiel » (REDA, LRAR, BODACC, INPI, reprise
REC-016) sans en fermer aucune.

Entre les passes 1 et 2, les échanges restent à 11 P1 sur 12. Côté programmes, P1 baisse de 2 parce que les lots 5, 7
et 8 ont mesuré l'usage réel : EdiDemandeSaisieDCA, EdiDematDCA et EdiImrINPI passent P4 (aucun usage), EdiDocaPost P3 (dates d'immatriculation,
pas des LRAR) ; EdiPlieuse et EdiINPISupDoubleOrig montent de P3 à P1. Côté dépendances, P1 passe de 10 à 20 : `LrarRetours.cs` (lot 5),
puis 9 endroits VidiGED relevés au lot 12 (le 10e est P2) ; ces endroits dépendaient déjà de VidiGED, la règle ne les voyait pas.

## Passe 3 (plan-5c192605, 20/12/2026) : critère de chaque lot, tenu ou non

Relu par le lot 9 (fil conv-3021) sur le code réuni `a217d3f1`, critères relus dans le plan déposé, bancs rejoués ce jour (codes dans
`repetition-jour-j.md`, passe 3). Tous les lots sont marqués « faits » au plan ; « tenu » ci-dessous veut dire : chaque exigence du critère
est rejouée et verte aujourd'hui. **Aucun lot n'a fait passer une ligne en « couvert »**.

| Lot | Critère (résumé) | Rejoué le 20/12 | Tenu ? |
|---|---|---|---|
| 1 Minutes REDA | 5 décisions comparées à RIG v2 ; pièces activées, désactivées, absentes ; Editions, ApercuEdition, EcransGeneresBase, CouvertureV2 à 0 | 5 minutes identiques et cas de pièces verts, base V2 coupée ; Editions = **1** (le seul échec est le Kbis, sans lien avec REDA), puis **0, 0** sur une copie neuve après la correction du banc Kbis (lot 18, `tests/EditionsCheck/Kbis.cs`) ; ApercuEdition = 0 (maillon Word du poste), EcransGeneresBase = 0 ; contenu des scans non comparé (26 / 26 numéros seulement) | **En partie** : comparaison et critère de bancs tenus sur une copie neuve (Editions 0 deux fois) ; contenu des scans non comparé : reste « partiel », sous le but comme le critère le prévoit |
| 2 Plieuse de test | plis et PDF de la file V3 reçus par une plieuse de test, mêmes regroupements que la V2 ; relance et panne sans perte ni doublon ; Echanges, CouvertureV2 à 0 | Echanges = 0 (LRAR 94 contrôles : témoin `OraclePlieuse` V2, doublons, interruption entre les deux bases) | **Tenu** sur les bases du banc ; pas joué sur la copie de répétition (échanges inactifs) |
| 3 Courrier V3 → plieuse | courrier V3 archivé, rouvert, un seul PDF à la plieuse, comparé à la V2, 3801_JLRAR à part ; Editions, Echanges, CouvertureV2 à 0 | lettre 4427122 sans écart, un pli, un PDF ; rouverte sur le serveur coupé de la V2 ; 3801_JLRAR comparé (701 / 701 glyphes) mais **code-barres illisible** des deux côtés ; Editions = **1** (Kbis), puis **0, 0** sur une copie neuve après la correction du banc Kbis (lot 18) | **En partie** : bancs du critère et parcours du courrier verts sur une copie neuve (Editions 0 deux fois) ; code-barres 3801_JLRAR illisible des deux côtés : reste « partiel » |
| 4 Preuves, AR, incidents | preuves et AR sur le bon pli, remboursements et renvois une seule fois, comparés au témoin V2 ; Echanges, CouvertureV2 à 0 | Echanges = 0 : preuve EDT0000001010, remboursement 1012 rejoué sans doublon, pli perdu 1601, remise en file sans second pli | **Tenu** sur les bases du banc ; « LRAR électroniques » reste « partiel » (envoi réel, autres incidents) |
| 5 BODACC XML et bordereau | annonce neuve saisie en V3, XML et bordereau sans VB6, XSD, comparés à la V2, sans doublon, par famille, faute PCL ; Echanges, EcransGeneresBase, CouvertureV2 à 0 | Echanges = 0 : RCI, RCM, DPC, PCL, XSD DILA, bordereau PCL 2 puis 3, second passage sans doublon ; EcransGeneresBase = 0 | **Tenu** sur les bases du banc ; `BodaccV2.cs` reste « partiel » (non joué par SansV2, retours DILA) |
| 6 Liasses CFE | formalité reçue sans V2 consultable avec pièces et état ; correspondance V2 ; rejet motivé, nouvelle présentation sans doublon ; Echanges, CouvertureV2 à 0 | Echanges = 0 : C 15 / 15 pièces, M 12 / 12, 0 écart ; zip mal nommé rejeté, zip déjà reçu non repris | **Tenu** pour les créations et modifications ; les autres formalités restent à faire (« partiel ») |
| 7 Paramètres communs (REC-016) | base fraîche, paramètres repris, deux passages, lus sans V2, sans ajout manuel ; RepriseCommune, RecopieTransfert, CouvertureV2 à 0 | RepriseCommune 0 / 0, RecopieTransfert 0 / 0 (deux passages) ; **à la répétition, `--echanges` refusé (code 1)** : aucune copie locale de COMMUN_RIG | **Tenu au banc, pas à la répétition** : la référence manque sur ce poste, rien n'a été injecté |
| 8 PDF de l'acte sans VidiGED | V2 et VidiGED de test indisponibles, fichier Extelia de test avec le PDF et le bordereau, comparé à la V2 ; pièce manquante bloque ; Echanges, SansV2, CouvertureV2 à 0 | Echanges = 0 (« base V2 du témoin hors ligne, dossier de reprise retiré et catalogue VidiGED vide », 24 mêmes actes, 1 zip) ; SansV2 = 0 | **Tenu** ; aucun PDF authentique d'un dépôt n'existe pour comparer au-delà du PDF refait |

Lots 10 à 17 (corrections sur objections) : 10 annexes REDA au « Visualiser » ; 11 lettre, pièce et facture dans le même pli ; 12 preuves du
bon pli et incidents comparés à la V2 ; 13 adresses BODACC des quatre familles ; 14 code-barres de 3801_JLRAR (**0 / 3 lu**, police Code 128
amitel absente : reste « partiel ») ; 15 sauts de page des 5 minutes du 24/03 ; 16 Impression légale par audience (**a écrit par erreur dans
la base partagée 14330** : demandes 7088278-7088280, éditions 4451406-4451407, jamais comptées comme référence) ; 17 Publicités en attente
après une réponse perdue (PROC_EPENATTENTE **repassée « partiel »** : « Visualiser » prouvé seulement par `OuvrirEditionAsync`). Leurs bancs
(Editions, Echanges, ParcoursComplet) sont rejoués ci-dessus ; aucun n'a fermé de ligne.

## Répétition du jour J sans la base V2 — passe 3 (lot 9, 20/12/2026, 20:57 → 22:25)

Déroulé et codes : `repetition-jour-j.md`, passe 3. SQL Server Docker à soi (`rigv3-sql-lot9p3`, `127.0.0.1,14319`), identité vérifiée avant
chaque bascule, base V2 de la copie remise en ligne et relue après chaque phase ; le SQL partagé (14330) et RIG_DEV n'ont été que lus.

- Transfert : 859 tables (**367 provisoires**), 999 157 lignes, **0 rejet**, 288,3 s ; contrôle 286 967 lignes, **0 écart**. Avec
  `--echanges` : **code 1**, pas de copie de COMMUN_RIG. **Feu vert : ROUGE (code 4)**, mêmes 4 rouges qu'aux passes 1 et 2, fenêtre de nuit 4 min 48 s.
- Base V2 coupée : `EditionsCheck` **1 414 OK, 1 échec** (Kbis : demande absente d'une copie neuve), **repris par le lot 18** : **0** puis **0** sur une copie neuve (1 417 contrôles, `tests/EditionsCheck/Kbis.cs`) ; serveur de la copie démarré,
  277 lectures, **0 × 500** ; minute REDA 4432476 et lettres LRAR 4427122, 4435276 rendues par le « Visualiser ». Plieuse, preuves et AR,
  BODACC, INPI : `.\tests.ps1 Echanges` = 0 (350 contrôles) sur les bases jetables du banc, pas sur la copie de répétition.
- Parcours complet : **166 / 193**, PROC_DCA vert ; **1 ligne nouvellement rouge**, « Formalités › Commandes web » (contrôle d'accès des
  commandes web ajouté le 20/12 hors de la passe 3 ; signalé à conv-2999), compensée par PROC_FCLIENT devenu vert.
- `.\tests.ps1 CouvertureV2 -Detail` a d'abord laissé passer une ligne « partiel » sans priorité (PROC_EPENATTENTE) : banc durci, ligne corrigée.


## La passe 2, famille par famille : fait, preuve, écarts, pas fait

Relu dans le compte rendu de chaque lot (`run-livrables` d'Autowin) et dans son commit. Les preuves citées sont celles que le lot a rejouées ;
celles de ce lot sont marquées « lot 9 ».

### Éditions des lots 1, 2, 3, 4 et 10 — 133 modèles avant les trois homonymes du lot 14

- **Lot 1 (conv-2895) — moteur des modèles « RIG .html »** (`Serveur/Socle/Editions/MoteurModelesHtml.cs`, données par
  `FluxModelesHtml.cs`). Fait : la fusion de RIG v2 refaite (étapes, opérations, balises du greffe, images, balises spéciales) ; 4 modèles
  « couvert », champs et mots identiques à RIG v2 (`LOT2_ENVOI_FORMA_RCS` 18 champs / 91 mots, `LOT2_CDCA_CERTIF_DEP` 18 / 118,
  `3801_CODE_BARRE` 6 / 33, `3801_DEPOT_PC` 13 / 144) ; « Visualiser » d'une édition non produite rend le document V3. Preuve :
  `.\tests.ps1 Editions` = 0 (194 contrôles), défaut injecté dans le code-barre → 2 échecs, capture lue. Série sur les 690 modèles P1 :
  247 identiques mot à mot, 62 en écart, 55 non refaits (DataMatrix), 6 qui ne sont pas une fusion HTML, 5 absents de la base V3, 315 sans
  document V2 lisible. **Écarts** : les causes des 62 écarts sont relevées sur des exemples, pas prouvées ligne par ligne (date d'un document
  régénéré, ville du greffe « . » sur RIG_DEV, montant « XXX€ » complété à la main) ; « Visualiser » non rejoué pour `3801_DEPOT_PC` ;
  2 lignes ajoutées hors de sa liste (`EditionsV2.cs`). **Lot 9** : les deux demandes de référence du banc (4435248 et 4433365) ne sont ni
  dans la copie de dev partagée (ses deux bases, lues en SELECT) ni donc dans la répétition ; celle-ci a pris 4436119 et 2869290.
- **Lot 10 (conv-2908) — données des modèles judiciaires extraites de la base V3** (`FluxEtapesJudiciaires.cs`, `FluxEpi.cs`,
  `FluxIns.cs`, `FluxEp.cs`, `FluxEpri.cs`). Fait : 126 modèles « couvert » (XML de la V3 = XML de RIG v2 champ par champ, puis document
  identique mot à mot). Preuve : `.\tests.ps1 Editions` = 0 (1 043 contrôles), série 126 / 161. **Écarts** : 35 modèles restent « partiel »,
  écart nommé sur leur ligne (8 : greffe passé « tribunal des activités économiques » ; 5 : instance supprimée ; 1 : XML rangé 9 jours après ;
  4 : éditions nées après la copie du 01/12 ; 3 : initiales de l'agent, la table des utilisateurs de RIG v2 manque ; coûts d'injonction,
  chiffres de la PC, capital et établissements suivants non refaits) ; le banc compare les champs que le modèle lit, pas le XML entier ;
  `FluxInscriptions.cs` nommé `FluxIns.cs`, `FluxEvenementInstance.cs` (lot 1) retiré ; Word relancé une fois sur « serveur RPC non
  disponible ». **Pas fait** : EDIT_PC (15 modèles) et ALL_INSCRIPTIONS_LOT2 (12).
- **Lot 2 (conv-2901) — la facture `FACT_3_IMP`** (`Serveur/Socle/Editions/Facture.cs`). Fait : flux de la facture et PDF à la mise en page
  de la maquette `Commun`, depuis la base V3. Preuve : `.\tests.ps1 Editions` = 0 (562 contrôles) ; 8 factures identiques mot à mot et au
  centime, 5 anciennes identiques par données ; écart d'un centime injecté → 32 échecs ; route du document HTTP 200. **Écarts** : maquettes
  propres à une dizaine de greffes non reprises (1304, 1801, 4202, 5103, 5401, 5501, 5802, 6901, 7606, et 9995, celle de RIG_DEV) ; logo ISO
  du pied absent ; Garamond rendu en Times (PDFsharp ne la trouve pas) ; aucun avoir comparable.
- **Lot 3 (conv-2909) — le Kbis `KBISXML_1_PDF`** (`Serveur/Socle/Editions/Kbis.cs`). Fait : l'extrait composé depuis la base V3 à chaque
  impression. Preuve : `.\tests.ps1 Editions` = 0 (1 065 contrôles, 22 pour le Kbis) ; 6 Kbis identiques de bout en bout (personne morale avec
  mentions, deux radiés dont un en procédure collective, personne physique, établissement secondaire, personne morale) et 14 mises en page ;
  `.\tests.ps1 SansV2` = 0 vérifie que le Kbis ne lit plus la V2 (défaut injecté → rouge). **Écarts** : l'image du sceau diffère (partage des
  éditions chez RIG v2, base chez la V3 : **décision attendue**) ; police et justification des mentions ; coupure des lignes (le banc recolle
  les mots coupés). **Pas fait** : `MessagesBatchV2.cs` reste, il sert le Kbis XML complet d'Infogreffe (EdiKbisXml) et les corrections
  internes.
- **Lot 4 (conv-2904) — documents Word** (`BordereauNumerisation.cs`, `FusionDocx.cs`, `FusionAspose.cs`, `DataMatrix.cs`). Fait : le
  bordereau de numérisation `CDCA_2_IMP` « couvert » (12 éditions identiques, DataMatrix module par module). Preuve : `.\tests.ps1 Editions` = 0
  (789 contrôles, 227 pour la section). **Écarts** : `.docx` au lieu du `.doc` de RIG v2 ; bordereau « ARRIVEE » non repris ; cas « dépôt
  annulé », « dématérialisé », « entrepreneur individuel » sans document comparable ; les 5 listes Aspose identiques sur le flux de RIG v2
  restent « partiel » (aucun banc ne compare le flux écrit par les écrans V3 ; SURVBOD : flux vides). **Pas fait** : les minutes d'audience
  REDA (gabarits posés sur le poste, `.doc` non assemblable, variables REDA) ; PROC_IMPLEG reste partiel. Le lot s'est déclaré « partiel » :
  **sous son critère**, voir « Sous le but ». **Lot 9** : son bordereau faisait rougir le parcours complet sur PROC_DCA ; **corrigé au
  lot 11**, voir « Ce que la répétition a trouvé », point 4.
- **Commun aux lots 1, 2, 3, 4 et 10** : leurs bancs lisent la **copie de dev partagée** (SQL du port 14330), qu'ils ont complétée
  (43, 553, 947, 180 et 15 914 lignes ajoutées, aucune modifiée) au lieu d'un SQL Server à soi comme le voulait la règle du plan. Écart de
  méthode, dit par chacun ; la répétition de ce lot (ci-dessous) a été jouée sur un SQL à soi.

### Échanges (lots 5, 6, 7 et 8) — 4 partenaires passés « partiel », aucun « couvert »

- **Lot 5 (conv-2896) — LRAR électroniques.** Prémisse corrigée : EdiDocaPost n'envoie pas de LRAR ; les LRAR électroniques sont les « LRAR
  Premium » du centre d'impression d'Amitel, et les 181 298 lignes LRAR_DEMAT sont des **statuts** La Poste (25 177 lettres depuis 2025).
  Choix du chef (chemin A) : les **retours** sont refaits (`Serveur/Socle/Echanges/LrarRetours.cs`, EDI POSTE_STATUTS). Preuve : témoin V2
  compilé tel quel (6 fichiers), 0 écart sur 80 lignes et 4 passages de paramètres, 12 branches et 21 cas limites, défaut injecté → 8 échecs ;
  `.\tests.ps1 Echanges` = 0. **Écarts** : jeu de test fabriqué depuis le code V2 (la COMMUN_RIG de dev n'a pas ces tables, la base EDI 2025
  est refusée) ; le tri V2 n'est pas joué, il est comparé à une liste écrite à la main (preuve plus faible). **Pas fait** : l'envoi vers la
  plieuse, les preuves de dépôt et AR numériques, le remboursement La Poste, le renvoi automatique d'un pli perdu : **sous son critère**,
  voir « Sous le but ». Le rouge de `SocleSupervisionCheck` qu'il cite (`EcrivainEcran.cs:561`, `AutomateCommandesWeb.cs:222`) existait
  avant lui. **Lot 12** : `LrarRetours.cs` écrivait lui-même dans `edi.FluxEntrant` ; il passe désormais par les écritures communes de
  `FluxEntrants.cs` (voir plus bas).
- **Lot 6 (conv-2903) — BODACC.** Fait : l'**envoi** vers la DILA (`BodaccAnnonces.cs`, classes des schémas régénérées depuis
  `\\ged2\Schema_RIG_XSD$\BODACC`), 0 écart contre le code V2 compilé sur 26 annonces réelles (4 fichiers, 25 flux) ; contre-épreuve rouge puis
  vert. **Écarts** : aucune procédure collective dans la copie (bordereau fabriqué) ; défaut V2 des PCL reproduit (le fichier part sans annonce,
  à corriger des deux côtés). **Pas fait** : retours DILA (BodaccEdiEntrant), envoi à Infogreffe (EdiInfogBodacc), envoi CFT, Polynésie, et le
  XML de l'annonce et son bordereau, encore faits par le VB6 de RIG v2 : `BodaccV2.cs` n'est pas fermé.
- **Lot 7 (conv-2905) — INPI / RNE.** Écart déclaré : la table nommée par la demande est écrite par EdiINPISupDoubleOrig, pas EdiImrINPI (qui
  n'a jamais marqué un dépôt envoyé dans la copie) ; c'est elle qui est refaite (`InpiImr.cs`, migration `EDI-067`). Preuve : 0 écart sur
  115 lignes (14 dépôts réels et 6 jumeaux, zip compris) ; `.\tests.ps1 Echanges` = 0 (117 contrôles) ; défaut injecté → rouge. **Écarts** :
  le témoin relit les données métier avec les mêmes requêtes que la V3 ; réglages Extelia fabriqués (les vrais, dont une clé par greffe, sont
  à recopier de la base EDI au jour J) ; paramètre de versement absent de la copie ; dépôts de personnes physiques mis en erreur nommée.
  **Pas fait** : réception des liasses CFE (INPI_FORMA, 37 358 depuis 2025), émission CFE (`PassageCfeV2.cs` non fermé), inscriptions,
  historique, retours de l'INPI, envoi CFT.
- **Lot 8 (conv-2898) — dépôts dématérialisés.** Fait : réception et intégration des comptes annuels déposés à l'INPI (INPI_DCA) et des
  réponses du contrôle des pièces (`DematReception.cs`, `DematComptesAnnuels.cs`, `DematControlePieces.cs`, tables `edi.FluxEntrant`…,
  migration `EDI-068`). Preuve : 14 dépôts réels et 26 contrôles comparés à ce que RIG v2 a écrit ; `.\tests.ps1 Echanges` = 0 ; défaut
  injecté → 1 échec. **Écarts** : pas de témoin V2 compilé (la référence est l'écriture réelle de RIG v2) ; zips refabriqués et PDF
  fabriqués ; 8 noms de demande sur 14 non comparés ; 3 montants INPI comparés au panier reçu. **Pas fait** : récupération sur l'API de
  l'INPI et accusé de réception, régularisations INPI_DCA_MAJ (118 579 fichiers en 2025, mises en erreur nommée), dépôt différé des pièces,
  notifications entre greffes (36 262 reçues et 35 796 envoyées en 2025).

### Corrections de fin de passe (lots 11 et 12), sur objections du juge

Relu dans leur compte rendu (`run-livrables` d'Autowin : run-c23836cb1ca0-1, run-94223156068a-1) et leur commit (`9a9420e9`, `ffac2a5a`).

- **Lot 11 (conv-2911) — PROC_DCA « Créer »** (`BordereauNumerisation.cs`, `EcrivainEcran.cs`, `ModuleEcransGeneres.cs`, jeux
  `PROC_DCA_RELANCE.sql`, `PROC_DEP.sql`, `Retires/PROC_GESTBOD.sql`). Fait : savoir si le bordereau est fabricable se fait en une requête
  de présence, sans composer le document (plus de lecture de `PRMED_VILLE_MAJ`) ; une erreur en cherchant les documents à montrer, après
  la validation, n'annule plus le geste : l'édition reste sans « Visualiser » et l'erreur va au journal technique ; les jeux créent
  `v2.PARAM_EDITIONS` avec ses 17 colonnes de RIG v2. Preuve du lot : parcours complet 165 → **166 / 193**, contre-épreuve (jeux sans la
  colonne) 166 / 193 sans « Rien n'est enregistré » ; `.\tests.ps1 EcransGeneresBase` = 0, `Editions` = 0 (1 065 contrôles). **Rejoué au
  lot 13** : voir point 4 plus bas. **Écart** : une ligne ajoutée hors de sa liste (`ModuleEcransGeneres.cs`).
- **Lot 12 (conv-2912) — retours La Poste et VidiGED** (`LrarRetours.cs`, `FluxEntrants.cs`, `tests/CouvertureV2Check/Program.cs`,
  `dependances-v2.md`). Fait : `LrarRetours.cs` passe par `FluxEntrants.cs` (InscrireFluxAsync et RigIdsInscritsAsync ajoutés, AIntegrerAsync,
  FinirFluxAsync, ModifierFluxAsync) ; la règle du banc relève VidiGED, 15 endroits de plus à l'inventaire dont `InpiImr.cs` (10 partiel,
  5 couvert). Preuve du lot : `.\tests.ps1 Echanges -Detail` = 0 (117 contrôles), contre-épreuve sans la ligne `InpiImr.cs` → rouge puis
  vert, `SansV2` = 0. **Relu au lot 13** : aucun ordre SQL sur `edi.FluxEntrant` dans `LrarRetours.cs` (grep vide), cinq appels à
  `FluxEntrants` ; mesure 102 ; 59 / 24 / 0 / 19 ; 71,1 %. **Signalé, non corrigé** : `tests/EchangesCheck/Bodacc.cs:256` rougit un passage
  qui traverse minuit (faux rouge).

## Sous le but : les lots de la passe 2 dont le critère n'est pas tenu

Critère de chaque lot relu dans le plan déposé (plan-e9308773) ; état relu dans les fichiers de famille et le code. Ces lots sont marqués
« faits » au plan, mais ce qui suit manque à leur critère ou au but (couper la base V2) :

- **Lot 4 — minutes d'audience REDA non fabriquées.** Critère : « minutes d'audience fabriquées par la V3 et comparées aux minutes RIG v2
  de la même audience (PROC_IMPLEG « couvert » seulement dans ce cas) ». Fait : `CDCA_2_IMP` couvert ; listes Aspose P1 en écart nommé.
  Pas fait : aucun `Serveur/Socle/Editions/MinutesAudience.cs` sur main ; la ligne « Impression des minutes (REDA) » d'`editions.md`
  est `absent`, PROC_IMPLEG reste `partiel` dans `ecrans.md`. **Décision du chef de plan** : rien ne reste à RIG v2, puisque le but est de
  couper sa base ; la V3 fabriquera les minutes en passe 3 (gabarits REDA repris en base V3, technique d'assemblage au choix du lot qui
  les fera). Un essai existe, non réuni, dans une copie séparée (run-1075fc3249eb-1 : `MinutesAudience.cs`, migration `SOC-064`, banc
  `Minutes.cs`) : il n'est compté nulle part ici.
- **Lot 5 — l'envoi LRAR n'est pas fait.** Critère : « lot d'envoi LRAR fabriqué par la V3 depuis sa base, identique au résultat du code
  V2 sur les mêmes lettres ». Fait, sur choix du chef (chemin A) : les retours La Poste (statuts des plis), 0 écart. Pas fait : **l'envoi
  vers la plieuse**, **les preuves de dépôt et les AR numériques**, **le remboursement** La Poste, **le renvoi automatique** d'un pli
  perdu. Au jour J sans RIG v2, aucune LRAR Premium ne part.
- **Lot 6 — BODACC : les annonces neuves ne partiraient pas.** Critère : flux fabriqué depuis la base V3, identique au code V2 sur
  toutes les familles présentes, « BodaccV2.cs fermé dans dependances-v2.md ou écart nommé ». Fait : l'envoi vers la DILA, 0 écart sur 26 annonces réelles.
  Écarts nommés : le XML de l'annonce et son bordereau restent faits par le VB6 de RIG v2 (`BodaccV2.cs` non fermé : la répétition n'a
  envoyé que des annonces dont RIG v2 avait fait le XML) ; aucune procédure collective dans la copie (bordereau fabriqué) ; défaut V2 des
  PCL reproduit (fichier parti sans annonce) ; retours DILA, envoi à Infogreffe, CFT et Polynésie absents.
- **Lot 7 — INPI : seule la transmission des dépôts est refaite.** Critère : transmission IMR identique au code V2, « réception d'au
  moins 5 liasses CFE intégrée comme RIG v2 l'a fait, ou écart nommé », « `PassageCfeV2.cs` fermé ou écart nommé ». Fait : la
  transmission des dépôts (EdiINPISupDoubleOrig, la table nommée par la demande), 0 écart sur 14 dépôts réels. Écarts nommés : aucune
  liasse CFE reçue (INPI_FORMA, 37 358 depuis 2025) ; émission CFE absente (`PassageCfeV2.cs` non fermé) ; le témoin relit les données
  métier avec les mêmes requêtes que la V3 (preuve plus faible) ; le PDF de chaque acte est lu dans VidiGED, la GED de RIG v2 (à la
  répétition, flux en erreur sans elle) ; réglages Extelia fabriqués ; dépôts de personnes physiques en erreur nommée.

Les lots 6 et 7 tiennent leur critère à la lettre par ses « ou écart nommé », mais pas le but : sans RIG v2, une annonce BODACC neuve et
une liasse CFE ne passent pas. Les autres lots (1, 2, 3, 8, 10, 11, 12) tiennent leur critère, écarts nommés à leur fiche ci-dessus.

## Répétition du jour J sans la base V2 — passe 2 (lot 9, 19/12/2026, 22:57 → 23:35)

Déroulé, commandes et chiffres : `repetition-jour-j.md`. Jouée sur un SQL Server Docker créé pour ce lot (`rigv3-sql-lot9p2`,
`127.0.0.1,14309`) ; le SQL partagé (14330) n'a été que lu.

- **Transfert** de la copie de dev : fini, 859 tables (367 par une règle provisoire), 998 625 lignes, 0 rejet, 198,2 s ; contrôle des deux
  bases : 286 852 lignes, 0 écart. **Feu vert : ROUGE, code 4** (1 base sur 40, copie réduite, 367 provisoires, retard de recopie non mesuré).
- **Base V2 hors ligne**, serveur de la copie démarré : **133 demandes d'édition des lots 1 à 4 et 10 rendent
  133 documents fabriqués par la V3** (130 archives web des modèles HTML, 0 balise de fusion restante ; 2 PDF : facture, Kbis ; 1 `.docx` :
  bordereau de numérisation).
- **Un flux de chaque partenaire refait est déposé**, base V2 hors ligne : Banque de France (1 flux, 1 fichier), BODACC (3 flux, 2 fichiers),
  INPI (1 flux, 1 fichier **en erreur** : PDF dans VidiGED), comptes annuels (1 dépôt intégré), contrôle des pièces (1 réponse intégrée),
  retours La Poste (2 statuts intégrés). Aucune erreur du serveur ne cite la base V2.
- Balayage des lectures du serveur (277 appels) : même statut sans et avec la base V2, 0 × 500 ; capture de l'accueil lue (le dépôt de
  comptes annuels reçu pendant la répétition y est). Parcours complet : 165 lignes vertes sur 193 (166 à la passe 1) ; **166 / 193 après
  la correction du lot 11**, rejoué au lot 13 (point 4). Base V2 remise en ligne, état relu `ONLINE`.

### Ce que la répétition a trouvé

1. **Les paramètres communs manquent à la copie** : `commun.RIG_PARAMETRE` de la base V3 transférée est **vide** (la copie de RIG_DEV
   n'emporte pas COMMUN_RIG, que la reprise REC-016 transfère). Premier passage : retours La Poste refusés (« Le paramètre
   (DELAI_VALIDATION_48_H_LRAR_PREMIUM) n'existe pas »), INPI refusé (« identifiant de versement »). Posés comme les bancs, ils passent. Au
   jour J : vérifier que REC-016 a bien repris ces paramètres de COMMUN_RIG.
2. **L'envoi INPI dépend de VidiGED** (la GED de RIG v2) : le fichier part sans le PDF de l'acte et en erreur (« La base VidiGED DEPOT du
   greffe 3801 n'est pas au catalogue commun.VIDIGED_BASE »). `InpiImr.cs` n'était pas à l'inventaire de `dependances-v2.md` : sa règle ne
   cherchait que la base V2, COMMUN_RIG et la numérotation, pas VidiGED (comme `TitreExecutoireV2.cs`, relevé par son seul nom). **Relevé
   depuis par le lot 12** : la règle cherche aussi VidiGED ; `InpiImr.cs` et 14 autres endroits sont à l'inventaire (10 `partiel`, dont 9
   P1, et 5 `couvert`). La dépendance elle-même reste : sans VidiGED, l'acte part sans son PDF.
3. **Les nouvelles annonces BODACC du jour J ne partiraient pas** : leur XML est encore fait par le VB6 de RIG v2 (`BodaccV2.cs`). La
   répétition n'a envoyé que des annonces dont RIG v2 avait fait le XML ; la clôture des 2 277 annonces déjà envoyées (2 235 relevées par le
   lot 6) a été jouée.
4. **Rouge nouveau du parcours complet : PROC_DCA « Créer » → 500** (vert à la passe 1). Cause mesurée (exception du serveur lue par un
   affichage temporaire du banc, retiré ensuite) : `SqlException : Invalid column name 'PRMED_VILLE_MAJ'`. Le geste pose le bordereau
   `CDCA_2_IMP` ; après validation, `EditionsV2.VisualisablesAsync` → `MaquettesV3.FabricablesAsync` → `BordereauNumerisation.FabricablesAsync`
   prépare le document entier (`Serveur/Socle/Editions/BordereauNumerisation.cs:150-151` → `:218` → `:308`, lecture de
   `v2.PARAM_EDITIONS.PRMED_VILLE_MAJ`) ; les bases de jeu du parcours créent `v2.PARAM_EDITIONS` sans cette colonne
   (`tests/EcransGeneresBaseCheck/Jeux/PROC_DEP.sql:236-237`, `PROC_DCA_RELANCE.sql:170-171`). Sur la copie de dev, la colonne existe. Mais
   une erreur levée **après** la validation fait répondre « Rien n'est enregistré » au pont : à corriger des deux côtés (jeu complet ; un
   document non fabricable ne doit pas faire échouer le geste). Non corrigé par le lot 9 (hors de ses fichiers). **Corrigé au lot 11**
   (conv-2911, commit `9a9420e9`) : présence testée en une requête sans composer le document, erreur après validation journalisée sans
   annuler le geste, jeux complétés (17 colonnes de `v2.PARAM_EDITIONS`). **Rejoué au lot 13** (20/12/2026, commit `5cedd37f`) :
   `.\tests.ps1 ParcoursComplet`, `RIGV3_SQL` = un SQL Server Docker à soi (`127.0.0.1,14313`, réglé à l'heure de Paris) → **166 / 193**,
   code 1, PROC_DCA « Créer fait, relu » ; les 27 rouges sont ceux de la passe 1 (22 écrans Expresso, OUVERTURE_DOSSIER, PROC_FCLIENT,
   PROC_PREMIERS_PAS, PROC_TOUCHES, PROC_COMMANDES_WEB). Un premier passage, sur un conteneur à l'heure universelle lancé à 00:46, a donné
   165 / 193 : PROC_ARTEDITTARIF compare son titre à `GETDATE()` du serveur SQL, encore au 19/12 ; à l'heure de Paris, il est vert.

## Le plan de la passe 3, écrit à la fin de la passe 2 (gardé ; le reclassement à jour est plus haut)

Rangé par ce qui empêche de couper la base V2 au jour J. Volumes « depuis 2025 » lus dans les fichiers de famille (relevés de RIG_DEV).

0. **Le rouge PROC_DCA : fait au lot 11** (point 4 ci-dessus) : jeu `v2.PARAM_EDITIONS` complet et geste qui ne casse plus sur un document
   non fabricable ; `.\tests.ps1 ParcoursComplet` revenu à 166 / 193, rejoué au lot 13. Reste au parcours : les 27 rouges de la passe 1.
1. **Éditions restantes — 641 P1** (583 modèles MAQUETTE, 57 codes lot 1, 1 maquette Crystal). Par volume : `3801_JLRAR` imprimé LRAR La
   Poste (9 170), `ARECLAREJ_7_IMP` lettre de réclamation DCA (8 189), impression des
   minutes REDA (8 149 ; décision du chef : la V3 les fabrique, gabarits REDA repris en base V3, rien ne reste à RIG v2), `LOT2_JC_COMCC_DR` (7 895), `G38DCARELANCE1` (7 669), `LOT2_JC_NOTIFCC_DR` (7 337),
   `LOT2_JC_COMCC_PR` (6 109), `LOT2_ETAT_END_RSM` (5 943), `LOT2_JC_NOTIFCC_PR` (5 446), `IM_BORD_INS_ACC` (5 281), `3801_CODE_BARRE_DJ`
   (4 981). Par chemin : les extracteurs qui manquent sur la partie commune du lot 10 (EDIT_PC, ALL_INSCRIPTIONS_LOT2, EDIT_MESUR, EDIT_CMD,
   EDIT_BODAC…) ; les 35 partiels du lot 10 ; les 55 modèles à DataMatrix (`DataMatrix.cs` existe désormais) ; un banc des flux écrits par
   les écrans V3 pour les 5 listes Aspose ; le sceau du Kbis et les maquettes de facture propres à un greffe. **Et surtout le circuit du
   document** : la V3 fabrique au « Visualiser », mais ne range pas en GED, n'imprime pas et n'envoie pas (relevé par le lot 1) ; tant qu'il
   manque, `EditionsV2.cs`, `EditionsRcsV2.cs`, `EditionsEvenementV2.cs`, `EditionsEtatsV2.cs` et `LignesEditionV2.cs` restent des fils P1.
2. **Échanges restants — 11 partenaires P1**, un lot par partenaire, sur le chemin de la passe 2 (`Serveur/Socle/Echanges/`, flux en `edi.*`,
   témoin V2 compilé, `Echanges:<Partenaire>:Greffes`) :
   - **LRAR** : l'envoi vers la plieuse (la V3 fabrique maintenant 135 modèles de la table MAQUETTE, dont 130 en archive web .doc et non en PDF), preuves de
     dépôt et AR numériques, remboursement, renvoi d'un pli perdu ;
   - **Banque de France** : le reste (jugements EDI_BDF 2 698, MOF/ROF 2 989, correctifs, envoi CFT) ;
   - **Infogreffe** : 3 409 fichiers EDI, 3 513 commandes web, le Kbis XML complet (ferme `MessagesBatchV2.cs`) ;
   - **BODACC** : XML de l'annonce et bordereau (ferme `BodaccV2.cs`), retours DILA, envoi à Infogreffe, CFT, Polynésie, défaut PCL ;
   - **INPI / RNE** : réception des liasses CFE INPI_FORMA (37 358), émission CFE (ferme `PassageCfeV2.cs`), dépôts de personnes physiques,
     inscriptions, retours ; la lecture VidiGED commune à `InpiImr.cs` et `TitreExecutoireV2.cs` ;
   - **dépôts dématérialisés** : API INPI et accusé de réception, régularisations INPI_DCA_MAJ, dépôt différé, notifications entre greffes
     (36 262 / 35 796), DAS (2 240) ;
   - **avocats RPVA** (521 enrôlements, 302 inscriptions), **tribunal digital** (644), **site web et commandes** (420 demandes web,
     94 751 commandes), **journaux d'annonces légales** (67), **FNIG / casier** (32) ; INSEE en P2 (aucun flux depuis 2025).
3. **Écrans P1 — 314** (73 codes PROC_ : 38 650 demandes depuis 2025 ; 241 processus du catalogue : 95 062), inchangés à la passe 2. Par
   volume : `CMD_WEB` (27 557, partiel), `PROC_RSURV` (9 968), `LPLURI` (9 142), `INS_M` (8 557), `PROC_MJUDS` (6 775), `A1_C` (5 649), `MD1`
   (5 646), `PROC_MDEMANDE` (5 289), `PROC_OPE` (4 649), `B1_C` (3 583), `AVOIR` (2 796), `ROF` (2 123) ; 57 sont `partiel`, le moins cher à
   gagner. S'y ajoute la **modification de la fiche d'un dossier** : la V3 l'affiche en lecture seule et renvoie à RIG v2
   (`web/src/composants/FicheInformationsDossier.tsx:248`, relu ce jour).
4. **Reprise — 26 tables P1** (19,4 M lignes : `RIG_MOTS_DIRECTEURS_ENTRP` 5,0 M, `LIGNE_FIGEE` 4,0 M, `SESSION_VALIDATION` 2,4 M,
   `CFE_LOT_XML` 2,2 M, `LETTRAGE` 0,6 M) ; les 25 tables lues sans clé primaire, dont `PARAM_EDITIONS` ; **une répétition qui emporte
   COMMUN_RIG** (paramètres communs, point 1 de la répétition) ; puis 79 P2, 222 P3, 43 P4. Le feu vert refuse toute table encore
   provisoire (367).
5. **Couper les derniers fils vers RIG v2 — 20 dépendances P1** : `Base/v2/pont-v3.sql` (numérotation d'un greffe en bêta, à retirer par
   `Base/v2/fin-de-beta.sql`, à répéter sur un greffe en bêta) ; VidiGED, 10 endroits : `TitreExecutoireV2.cs` (déjà compté à la passe 1)
   et 9 relevés au lot 12 (`InpiImr.cs`, `DossierDuGreffePieces.cs`, `LecturePiecesDossier.cs`, `LectureDossierJudiciaire.cs`,
   `EcrivainSuiviIp.cs`, `EcrivainSurveillanceIp.cs`, `EcrivainOrdonnancesASigner.cs`, `EcrivainSuiviDematerialisation.cs`,
   `EcritureCloture.cs`) ; `LrarRetours.cs` (COMMUN_RIG du centre d'impression) ; les cinq fils des éditions (point 1) ;
   `MessagesBatchV2.cs`, `BodaccV2.cs`, `PassageCfeV2.cs` (point 2). En P2 (4) : `EcritureScannerDefaut.cs`, `LectureScanners.cs`,
   `ModuleParametres.cs`, `EcritureControleVidiged.cs`.
6. **P2 et P3 — 577 éléments** (157 + 420), mêmes chemins.
7. **P4 — 1 208 éléments sans aucune trace d'usage** (192 codes PROC_, 77 processus, 3 programmes, 544 maquettes Crystal, 349 modèles,
   43 tables) : à **statuer** plutôt qu'à porter — « sans objet » sur preuve (aucune demande sur RIG_DEV ni sur 2 ou 3 greffes en lecture).

Décision attendue, reprise des lots : l'image du sceau du Kbis (lot 3). La voie des minutes REDA (lot 4) est tranchée par le chef de plan :
la V3 les fabrique en passe 3, rien ne reste à RIG v2 (voir « Sous le but »).

## Passe 1 : design des quatre écrans neufs

Les quatre écrans neufs de la passe 1 (Publicités en attente, Changer le juge-commissaire, Documents à transmettre, Impression légale) ont la
peinture du thème et des panneaux qui suivent le réglage Panneaux (lot 9 de la passe 1, tenu par `web/src/ecrans/EcranGenere.test.tsx`
« habit des references »), comparés à Commandes web dans 6 états (compte rendu conv-2887). **Écarts connus**, non corrigés : la tuile sombre
« À saisir » de Changer le juge-commissaire ne suit pas le réglage Panneaux ; recherche, pastilles, tableau et pied tiennent dans un seul
panneau (la liste commune d'une soixantaine d'écrans) ; captures en fenêtre étroite seulement.

## Rejouer

- `.\tests.ps1 CouvertureV2` : refait le relevé des sources V2 (la version livrée, `D:\Temp\rig-v2-2026.6.6\Source`, ou `RIGV2_SOURCES` ; le banc imprime la version lue et signale un tag `Release/` plus récent) et des endroits de la V3
  qui touchent la V2, relit les règles de transfert déclarées, et rougit (code 1) si un élément manque à l'inventaire ou si une ligne
  `couvert` cite un fichier V3 qui n'existe pas. `-Detail` imprime la **mesure** par famille et le **reste par priorité** (les deux tableaux
  ci-dessus). Contre-épreuve du 19/12/2026 : une ligne retirée de `ecrans.md` → rouge (code 1) ; remise → vert (code 0).
- Un lot qui comble un trou met à jour **sa** ligne dans **son** fichier de famille (statut, preuve), jamais ce README : la re-mesure
  reprend les chiffres du banc.
- Pour rejouer la [coupure sur une copie](repetition-jour-j.md), diriger `RIGV3_SQL` et `RIGV3_DONNEES_DEV` vers
  le même serveur isolé. Vérifier aussi `soc.Greffe.Serveur`. Passer `--gabarits-reda` au transfert.
  Depuis le lot 18 de la passe 3, le test Kbis crée puis retire la demande manquante sur une copie neuve.
- Les volumes d'usage viennent de RIG_DEV (SQL-DEV\DEV, lecture seule, 19/12/2026) : `DEMANDE` groupée par `DMND_CODE_PROSS` ;
  `DEMANDE_EDITION` par `DMND_CODE_MAQUETTE` ; `PROCESSUS_ET_FONCTIONALITE` et `MENU_SOUSMENU_PROCESSUS` ; `MAQUETTE` ; `sys.tables` et
  `sys.partitions` pour les volumes ; tables d'échange (BODACC, INPI_TRANS_DEPOT_IMR, DEMAT_*, LRAR_DEMAT, EDI_*…) pour la dernière date et
  le compte depuis le 01/01/2025. Le relevé terrain est `docs/reconstruction/operations-terrain.md` (02/12/2026).
