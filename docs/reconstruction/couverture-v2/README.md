# Couverture de RIG v2 par la V3 — inventaire rejouable

Relevé du 19/12/2026 (lot 1 du plan-72560f4a « Finir la V3 pour couper la base V2 — première passe mesurée », fil conv-2849),
**re-mesuré le même jour par le lot 7** (fil conv-2884) après les lots 2 à 6 et 8, puis **recalé par le lot 10** (fil conv-2890) sur la
sortie de `.\tests.ps1 CouvertureV2 -Detail` (bordereau LRAR couvert, PROC_IMPLEG repassé partiel, impression des minutes ajoutée).
But : savoir, élément par élément, ce que la V3 doit encore faire pour qu'on puisse couper la base V2 d'un greffe au jour J.

## Les chiffres par famille : avant (lot 1) → après (lots 7 et 10)

Mesure du banc `.\tests.ps1 CouvertureV2` (code 0), relue dans sa sortie « MESURE » ; « avant » = les mêmes fichiers au commit du lot 1
(`2862de4d`), relus avec la même règle. Statuts : couvert / partiel / absent / sans objet ; % couvert hors « sans objet ».

| Famille | Fichier | Éléments | Avant : c / p / a / so | Avant | Après : c / p / a / so | **Après** | Ce qui a bougé |
|---|---|---|---|---|---|---|---|
| Écrans — codes PROC_ des sources | `ecrans.md` | 437 | 87 / 106 / 200 / 44 | 22,1 % | 94 / 103 / 196 / 44 | **23,9 %** | +7 couverts (lots 2 et 8) ; PROC_IMPLEG partiel (impression des minutes) |
| Écrans — processus du catalogue sans code source | `ecrans.md` | 502 | 39 / 60 / 403 / 0 | 7,8 % | 39 / 60 / 403 / 0 | **7,8 %** | — |
| Traitements — programmes des sources | `traitements.md` | 123 | 1 / 4 / 100 / 18 | 1,0 % | 1 / 7 / 97 / 18 | **1,0 %** | 3 absents → partiels (lot 3) |
| Traitements — échanges par partenaire | `traitements.md` | 12 | 0 / 0 / 12 / 0 | 0,0 % | 0 / 1 / 11 / 0 | **0,0 %** | Banque de France → partiel (lot 3) |
| Éditions — maquettes Crystal des sources | `editions.md` | 548 | 0 / 76 / 472 / 0 | 0,0 % | 3 / 74 / 471 / 0 | **0,5 %** | +3 couvertes (lot 4) |
| Éditions — modèles MAQUETTE | `editions.md` | 1 096 | 0 / 61 / 1 035 / 0 | 0,0 % | 1 / 61 / 1 034 / 0 | **0,1 %** | +1 couvert (lot 4) |
| Éditions — codes lot 1 demandés depuis 2025 | `editions.md` | 59 | 0 / 9 / 49 / 0 | 0,0 % | 0 / 9 / 50 / 0 | **0,0 %** | +1 ligne : impression des minutes (REDA) |
| Reprise — tables de RIG_DEV | `reprise.md` | 863 | 47 / 815 / 0 / 1 | 5,5 % | 492 / 370 / 0 / 1 | **57,1 %** | +445 règles définitives (lot 5) |
| Dépendances à la base V2 | `dependances-v2.md` | 86 | 50 / 11 / 7 / 18 | 73,5 % | 54 / 13 / 0 / 19 | **80,6 %** | plus aucun « absent » (lot 6) |
| **Total** | | **3 726** | 224 / 1 142 / 2 278 / 81 | 6,1 % | 684 / 698 / 2 262 / 82 | **18,8 %** | +460 couverts |

« couvert » est **mesuré, pas déclaré** : un écran l'est s'il est VERT au parcours complet de la V3 ; un traitement ou une édition s'il est
fait par la V3 elle-même ; une table si sa règle de transfert est déclarée dans le code ; une dépendance si l'endroit vit sans la base V2.
Chaque fichier de famille écrit sa règle en tête. Les pourcentages sont des **planchers** (un écran porté sous un autre code reste
`partiel` tant qu'une preuve ne le dit pas couvert). Le total est tiré par la reprise ; famille par famille, **les écrans, les
traitements et les éditions restent presque entièrement à faire**.

« Avant » des codes lot 1 : 58 lignes (la ligne des minutes n'existait pas).

**Design** : les quatre écrans neufs (Publicités en attente, Changer le juge-commissaire, Documents à transmettre, Impression légale)
ont la peinture du thème et des panneaux qui suivent le réglage Panneaux (lot 9, tenu par `web/src/ecrans/EcranGenere.test.tsx`
« habit des references »). **Comparaison faite** par le lot 9 : chaque écran à côté de Commandes web dans 6 états (Porcelaine et
Abysses × Verre, Clair, Sombre) ; 30 captures, 6 planches et 24 paires côte à côte, hors dépôt, dans `%TEMP%\lot9\cap` et
`%TEMP%\lot9\paires` (compte rendu du lot 9 : conv-2887). **Écarts connus**, non corrigés :
- la tuile sombre « À saisir » de l'étape Conséquences (Changer le juge-commissaire ; formes Fiche et Saisie) reste aux couleurs du
  menu et ne suit pas le réglage Panneaux (environ 60 règles d'habit à refaire) ;
- recherche, pastilles, tableau et pied tiennent dans **un seul panneau**, là où Commandes web les sépare : les séparer demande de
  refaire la liste commune, partagée par une soixantaine d'écrans ; pas de titre de liste en couleur d'accent avec son nombre ;
- captures en **fenêtre étroite seulement** : une fenêtre 1920 × 1080 reste à capturer (le bureau caché de ce poste ne la permettait pas).

Reste à faire : ces trois écarts, puis le même design sur toute vue refaite ou à venir (`web/README.md`, « Habit des écrans : références »).

## Ce qui reste pour 100 % : 2 960 éléments, rangés par priorité

Priorité de chaque ligne = usage mesuré sur RIG_DEV × gravité si absent au jour J (règle en tête de chaque fichier) : P1 ≥ 6, P2 3 à 5,
P3 1 à 2, P4 0 (aucune trace d'usage). Reste = partiel + absent.

| Famille | P1 | P2 | P3 | P4 | Reste | (avant : P1) |
|---|---|---|---|---|---|---|
| Écrans — codes PROC_ | 73 | 7 | 27 | 192 | 299 | (80) |
| Écrans — processus du catalogue | 241 | 52 | 93 | 77 | 463 | (241) |
| Traitements — programmes | 40 | 14 | 50 | 0 | 104 | (40) |
| Traitements — échanges | 11 | 1 | 0 | 0 | 12 | (11) |
| Éditions — maquettes Crystal | 1 | 0 | 0 | 544 | 545 | (4) |
| Éditions — modèles MAQUETTE | 717 | 0 | 29 | 349 | 1 095 | (717) |
| Éditions — codes lot 1 | 59 | 0 | 0 | 0 | 59 | (58) |
| Reprise — tables | 26 | 79 | 222 | 43 | 370 | (220) |
| Dépendances à la base V2 | 10 | 3 | 0 | 0 | 13 | (18) |
| **Total** | **1 178** | **156** | **421** | **1 205** | **2 960** | (1 389) |

### Le plan suivant, dans cet ordre

Rangé par ce qui empêche de couper la base V2 au jour J. Volumes « depuis 2025 » lus sur RIG_DEV (ordre de grandeur d'un greffe).

1. **Fabriquer les documents sans RIG v2 — 777 éditions P1** (717 modèles MAQUETTE, 59 codes lot 1, 1 maquette Crystal ; 499 742
   demandes d'édition depuis 2025). Sans la V2, aucun courrier, certificat, Kbis ni facture ne sort. Par volume : `FACT_3_IMP` facture
   (72 117), `KBISXML_1_PDF` Kbis (38 905), `LOT2_ENVOI_FORMA_RCS` lettre d'envoi RCS (33 957), `LOT2_CDCA_CERTIF_DEP` certificat de dépôt
   des comptes (32 168), `ETCREA_AVIS_3801` avis de créance (19 877), `CDCA_2_IMP` bordereau de numérisation (19 470), `3801_CODE_BARRE`
   (15 828), `3801_DEPOT_PC` (12 831). Y compris l'**impression des minutes** par REDA (8 149), qui laisse PROC_IMPLEG partiel. Chemin tracé par le lot 4 (`Serveur/Socle/Editions/`, `tests/EditionsCheck` : document V3 comparé
   au document V2). Ferme aussi 6 dépendances P1 qui laissent le document à RIG v2 (`EditionsV2.cs`, `EditionsRcsV2.cs`,
   `EditionsEvenementV2.cs`, `EditionsEtatsV2.cs`, `LignesEditionV2.cs`, et `MessagesBatchV2.cs` : la régénération des Kbis par
   KBisXML2PDF).
2. **Échanges avec l'extérieur — 11 partenaires P1, 40 programmes P1.** LRAR électroniques (181 298 envois), BODACC (55 988 annonces ;
   ferme `BodaccV2.cs`), INPI / RNE (25 879 transmissions IMR, 37 358 liasses CFE ; ferme `PassageCfeV2.cs`), dépôts dématérialisés
   (23 804 comptes annuels, 80 671 contrôles de pièces), Banque de France (le reste : envoi CFT, avis judiciaires, correctifs, MOF/ROF), Infogreffe (3 409 fichiers, Kbis XML), tribunal digital (644),
   avocats RPVA (521), site web (420), journaux d'annonces légales (67), FNIG (32). Un lot par partenaire, sur le chemin du lot 3
   (`Serveur/Socle/Echanges/`, flux en `edi.*`, témoin V2 compilé tel quel), mise en service greffe par greffe
   (`Echanges:<Partenaire>:Greffes`).
3. **Écrans de saisie P1 — 314** (73 codes PROC_ : 38 650 demandes depuis 2025 ; 241 processus du catalogue : 95 062). Par volume :
   `CMD_WEB` (27 557, partiel), `PROC_RSURV` relances des surveillances (9 968), `LPLURI` (9 142), `INS_M` inscriptions en masse (8 557),
   `PROC_MJUDS` (6 775), `A1_C` (5 649), `MD1` (5 646), `PROC_MDEMANDE` modifier une demande (5 289), `PROC_OPE` (4 649), `B1_C` (3 583),
   `AVOIR` (2 796), `ROF` (2 123). **57 d'entre eux sont `partiel`** (36 + 21) : souvent un rattachement à prouver au parcours complet,
   le moins cher à gagner. S'y ajoute la **modification de la fiche d'un dossier** : la V3 l'affiche en lecture seule et renvoie à RIG v2
   (`web/src/composants/FicheInformationsDossier.tsx:248`, vu à la répétition).
4. **Reprise — 26 tables P1** (19,4 M lignes : `RIG_MOTS_DIRECTEURS_ENTRP` 5,0 M, `LIGNE_FIGEE` 4,0 M, `SESSION_VALIDATION` 2,4 M,
   `CFE_LOT_XML` 2,2 M, `LETTRAGE` 0,6 M) ; les 25 tables lues par la V3 sans clé primaire, dont `PARAM_EDITIONS` (décision du lot 6) ;
   puis 79 P2, 222 P3, 43 P4. Le feu vert du jour J refuse toute table encore provisoire (367 au transfert de la copie de dev).
5. **Couper les deux derniers fils vers RIG v2** (dépendances P1) — `Base/v2/pont-v3.sql` : sur un greffe en bêta, chaque numéro de la V3
   est recopié dans la base V2 dans la même transaction ; à retirer par `Base/v2/fin-de-beta.sql` avant de couper la V2, et à répéter sur
   un greffe mis en bêta (`RigV3.Repetition retour`) : la répétition de ce lot ne le voit pas (jeu de dev hors bêta).
   `TitreExecutoireV2.cs` : le PDF du titre exécutoire se lit dans la GED de RIG v2 (base VidiGED du greffe).
6. **P2 et P3 — 577 éléments** (156 + 421), mêmes chemins.
7. **P4 — 1 205 éléments sans aucune trace d'usage** (192 codes PROC_, 77 processus, 544 maquettes Crystal, 349 modèles, 43 tables) : à
   **statuer** plutôt qu'à porter — « sans objet » sur preuve (aucune demande sur RIG_DEV ni sur 2 ou 3 greffes en lecture).

## Répétition du jour J sans la base V2 (19/12/2026)

Déroulé, commandes et chiffres : `repetition-jour-j.md`. Jouée sur un SQL Server Docker du poste créé pour le lot (`127.0.0.1,14338`) ;
la copie de dev du SQL partagé (14330), qui sert l'app de l'utilisateur, n'a été que lue.

- **Transfert de la copie de dev** : fini, 859 tables, 980 510 lignes, 0 rejet, 304,6 s ; contrôle des deux bases : 0 écart.
- **Feu vert** (`RigV3.Repetition feu`) : **ROUGE, code 4** — 1 base répétée sur 40 attendues ; copie réduite ; **367 tables en règle
  provisoire** ; retard de recopie non mesuré. Tenus : fenêtre de nuit (5 min 04 s), rejets, contrôle sans écart.
- **Base V2 hors ligne**, serveur et app lancés par `.\verifier-copie.ps1`, 4 captures lues (Commandes web, Demandes 50 sur 9 525,
  dossier 2026B00490) ; balayage de 277 lectures du serveur avec puis sans la base V2.
- **`tests/ParcoursCompletCheck`** : 166 lignes vertes sur 193 ; ses bases n'ont jamais de base V2, aucun de ses 27 rouges n'en vient
  (22 écrans Expresso sans jeu, aide, ouverture de dossier, fiche client, porte Jarvitel).
- **Base V2 remise en ligne** : état relu `ONLINE`.

### Ce qui casse sans la base V2

Mesuré à la répétition (et corrigé dans ce lot) :

1. **La liste des scanners et le choix du scanner de l'agent** (Paramètres) : **500** quand la base V2 est **hors ligne** — le jour J la
   coupe ainsi. L'état de la base se testait par `DB_ID` seul : une base supprimée passait, une base hors ligne non (erreur 942).
   Corrigé : `Serveur/Socle/EcransMain/EcritureScannerDefaut.cs` (`EtatBaseV2Async` teste aussi son état). Preuve : `tests/SansV2Check`,
   section 5 ajoutée, rouge avant (code 1), vert après (code 0) ; jumeau base V2 en ligne : `.\tests.ps1 EcransMainBase` = 0. Balayage
   rejoué : 277 lectures sur 277 au même statut avec et sans la base V2.
2. **Les données de dev refusaient de démarrer** sans la base V2 (`verifier-copie.ps1` code 1, l'outil relisait la copie V2 avant de
   lancer le serveur). Corrigé : `Outils/Repetition/DonneesDev.cs` saute ces lectures et le dit. Outil de dev, pas le produit.

Vu à la répétition, à faire au plan suivant :

3. **La fiche d'un dossier ne se modifie pas dans la V3** : « une modification se fait dans RIG v2 » (point 3 du plan suivant).

Ce qu'aucune lecture ne montre, parce que le travail n'est simplement plus fait sans RIG v2 (points 1, 2 et 5 du plan suivant) :

4. **aucun document** n'est fabriqué : les demandes d'édition sont posées, rien ne les produit ;
5. **aucun échange** ne part ni n'arrive, hors les avis RCS de la Banque de France (lot 3), et seulement pour les greffes déclarés ;
6. **la numérotation d'un greffe en bêta** passe par la base V2 tant que `Base/v2/pont-v3.sql` n'est pas retiré.

## Rejouer

- `.\tests.ps1 CouvertureV2` : refait le relevé des sources V2 (`D:\RigApplication\Source`, ou `RIGV2_SOURCES`) et des endroits de
  la V3 qui touchent la V2, relit les règles de transfert déclarées, et rougit (code 1) si un élément manque à l'inventaire ou si une
  ligne `couvert` cite un fichier V3 qui n'existe pas. `-Detail` imprime la **mesure** par famille (celle du tableau ci-dessus).
  Contre-épreuve du 19/12/2026 : une ligne retirée de `ecrans.md` → rouge (code 1) ; remise → vert (code 0).
- Un lot qui comble un trou met à jour **sa** ligne dans **son** fichier de famille (statut, preuve), jamais ce README : la re-mesure
  reprend les chiffres du banc.
- La répétition sans la base V2, sur un SQL Server à soi : `RIGV3_SQL` (le serveur) et `RIGV3_DONNEES_DEV` (le fichier du jeu) pour
  `donnees-dev.ps1` et `verifier-copie.ps1` ; pas à pas dans `repetition-jour-j.md`.
- Les volumes d'usage viennent de RIG_DEV (SQL-DEV\DEV, lecture seule, 19/12/2026) : `DEMANDE` groupée par `DMND_CODE_PROSS` ;
  `DEMANDE_EDITION` par `DMND_CODE_MAQUETTE` ; `PROCESSUS_ET_FONCTIONALITE` et `MENU_SOUSMENU_PROCESSUS` ; `MAQUETTE` ; `sys.tables` et
  `sys.partitions` pour les volumes ; tables d'échange (BODACC, INPI_TRANS_DEPOT_IMR, DEMAT_*, LRAR_DEMAT, EDI_*…) pour la dernière date et
  le compte depuis le 01/01/2025. Le relevé terrain est `docs/reconstruction/operations-terrain.md` (02/12/2026).
