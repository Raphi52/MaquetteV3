# Recherche nationale souple — l'index du pilote

Lot 1 du plan « Pilote : recherche nationale souple dans tous les greffes (3 copies de dev) »
(plan `plan-d1422f81`, fil chef `conv-2430`), 10/12/2026.

**But du pilote :** prouver qu'une recherche **rapide** et **très souple** peut interroger tous les greffes
à la fois depuis la recherche de l'accueil. Trois copies de dev jouent trois greffes :

| Greffe (champ `greffe`) | Base | Serveur |
|---|---|---|
| `DEV` | `RIG_DEV` (Grenoble) | `SQL-DEV\DEV` |
| `RECETTE` | `RIG_RECETTE` (Lyon) | `SQL-DEV\DEV` |
| `ST_ETIENNE_QUALIF` | `RIG_ST_ETIENNE_QUALIF` | `DEVBD5` |

Ce lot monte le moteur, charge les trois bases et mesure. Le lot 2 ajoute la route du serveur RigV3 qui
interroge l'index ; le lot 3 branche la recherche de l'accueil sur cette route.

## Lancer, recharger, arrêter

```powershell
.\recherche-nationale.ps1            # démarre (ou reprend) le moteur, charge l'index s'il ne l'est pas
.\recherche-nationale.ps1 -Refaire   # recharge l'index depuis les trois bases (~7 min)
.\recherche-nationale.ps1 -Arreter   # arrête le conteneur rigv3-recherche, lui seul
.\tests.ps1 RechercheNationale       # les deux bancs : l'index (lot 1) et la route du serveur (lot 2)
```

Déjà chargé (même version, comptes justes), le script ne refait rien : il relit les comptes et rend 0.
Un index d'une autre version ou un chargement interrompu est supprimé et rechargé.

Chercher à la main, avec la requête même du banc et de la route :

```powershell
dotnet run --project Outils\RechercheNationale\RigV3.RechercheNationale.csproj -c Release -- chercher --texte "st etienne cocktail"
```

## Le moteur

| | |
|---|---|
| Logiciel | OpenSearch 2.19.8 (licence Apache 2.0), image `opensearchproject/opensearch:2.19.8` |
| Conteneur | `rigv3-recherche`, redémarré avec Docker (`--restart unless-stopped`) |
| Adresse | `http://127.0.0.1:9200`, publiée sur **127.0.0.1 seulement** : le script refuse un conteneur publié ailleurs |
| Sécurité | plugin coupé (`DISABLE_SECURITY_PLUGIN=true`) : acceptable parce que local seul ; à revoir hors pilote |
| Mémoire | Java 1 Go (`-Xms1g -Xmx1g`), conteneur borné à 2 Go |
| Données | volume Docker nommé `rigv3-recherche-donnees` : arrêter ou recréer le conteneur garde l'index |
| Index | `rig-national`, un fragment, aucune réplique (un seul nœud) |

Un client HTTP .NET qui l'appelle doit couper le proxy (`new SocketsHttpHandler { UseProxy = false }`) :
celui du poste ne sait pas joindre 127.0.0.1.

## Les fiches

Une fiche par ligne des cinq tables. Identifiant : `GREFFE-TABLE-id` (`RECETTE-ENTREPRISE-162567`) ;
recharger la même ligne remplace sa fiche.

| Champ | Contenu |
|---|---|
| `greffe` | `DEV`, `RECETTE`, `ST_ETIENNE_QUALIF` (le nom de la base sans `RIG_`) — le filtre des droits, posé par le serveur |
| `type` | `entreprise`, `etablissement`, `partie`, `dirigeant`, `dossier_judiciaire` |
| `libelle` | le nom affiché (voir ci-dessous) |
| `siren`, `numero` | SIREN ; numéro affiché (n° de gestion, n° de rôle, n° de dossier) |
| `adresse`, `codePostal`, `ville` | l'adresse (`ADRESSE_BASE`) quand la fiche en a une |
| `table`, `id` | la clé d'origine : table et identifiant de la ligne |
| `texte`, `numeros` | ce qui est cherché (non rendu) : libellé + autres noms + numéros ; numéros compactés |

| Type | Table | Libellé | Autres noms cherchés | Numéros cherchés | Numéro affiché |
|---|---|---|---|---|---|
| entreprise | `ENTREPRISE` | `ENTRP_DESIGNATION` (sinon nom + prénom) | sigle, nom d'usage | SIREN, n° de gestion | n° de gestion (dernier `DOSSIER_RCS`) |
| etablissement | `ETABLISSEMENT` | enseigne, sinon nom commercial, sinon nom de l'entreprise | nom commercial, nom de l'entreprise ou du non-inscrit | SIRET (SIREN + NIC) | `ETBLS_NUM_GESTION` |
| partie | `PARTIE` | `PRT_DESIGNATION` (sinon `PRT_NOM`) | `PRT_NOM` | SIREN | n° de rôle de l'instance |
| dirigeant | `DIRIGEANT` | « NOM Prénoms » (`DIRIGEANT_PP`) ou dénomination (`DIRIGEANT_PM`) | nom d'usage, dénomination d'usage, sigle | SIREN de la personne morale | n° de gestion du dossier dirigé |
| dossier_judiciaire | `DOSSIER_JUDICIAIRE` | `DSJUD_NOM_DOSSIER` | — | n° de dossier | n° de dossier |

Les bases sont lues en **SELECT seul**, authentification Windows, `ApplicationIntent=ReadOnly`, par paquets
de 5 000 lignes pris sur la clé (`id > dernier lu`, jusqu'au plus grand id du départ) : aucune lecture
longue. Le chargement refuse un serveur dont le nom contient `PROD` et tout moteur hors du poste.

## La prévention n'entre pas

Elle est confidentielle. Les clés exclues sont lues une fois par table, puis sautées à la lecture :

- **dossiers judiciaires** dont une instance est une prévention, et **parties** de ces instances. Une
  instance est une prévention si `INSTN_ID_PREVE` est rempli ou si sa nature en est une : `PRO`, `PRC`,
  `PRM`, `PRH`, `PRACCORD`, `4AA` (mandataire ad hoc), `4AB` (conciliation). Libellés lus dans
  `NATURE_AFFAIRE` de RIG_RECETTE ; les natures rattrapent les instances de prévention sans `INSTN_ID_PREVE`.
- **fiches qui n'existent qu'à cause d'une prévention**, car leur seule présence la révélerait :
  l'entreprise visée par une prévention sans dossier RCS ni procédure collective ; l'établissement ou le
  dirigeant sans dossier RCS dont le non-inscrit n'est visé que par des préventions.

Aucune colonne de la table `PREVENTION` n'est lue, seulement ses liens.

## La souplesse

Elle est dans l'index (`Outils\RechercheNationale\AnalyseurIndex.cs`), pas dans l'écran :

| Souplesse | Comment |
|---|---|
| minuscules, sans accents | `lowercase` + `asciifolding` : « Cèdre » = « cedre » |
| ponctuation ignorée | « . » retiré (« S.A.R.L. » = « sarl »), apostrophe = espace (« L'Aéroport » = « l aeroport ») |
| mots dans le désordre | chaque mot est cherché pour lui-même (opérateur « et ») |
| début de mot | `texte.debut` : débuts de 1 à 20 lettres (edge n-gram), à l'indexation seulement |
| fautes | 1 ou 2 selon la longueur du mot (`fuzziness: AUTO`) |
| numéros | `numeros` compacté (lettres et chiffres seuls) : « 552 100 554 » = « 552100554 », « 2020 OR 01152 » = « 2020or01152 » ; début de numéro dès 3 signes |
| abréviations | St = Saint, Ste = Sainte ou Société, Sts, Stes, Cie = Compagnie, Ets = Établissements |

**Classement** — trois paliers qu'aucune pertinence ne franchit : **exact** (chaque mot tel quel, ou un
numéro entier), puis **début** (chaque mot est un début de mot de la fiche), puis **approchant** (à une ou
deux fautes près). Dans un palier : le libellé identique à la recherche, puis la pertinence du libellé
(mots entiers et débuts de mot), puis, à score égal, l'ordre des types (entreprise, établissement,
dirigeant, partie, dossier). Chaque résultat dit son palier (`matched_queries` → `AnalyseurIndex.Correspondance`).

## Mesures

Chargement du 10/12/2026 à 08:04 (`.\recherche-nationale.ps1 -Refaire`, code 0), les trois bases lues en même temps.

| Greffe | Table | Lignes (COUNT SQL) | Prévention exclue | Fiches attendues | Fiches dans l'index |
|---|---|---:|---:|---:|---:|
| DEV | ENTREPRISE | 237 358 | 52 | 237 306 | 237 306 |
| DEV | ETABLISSEMENT | 509 178 | 110 | 509 068 | 509 068 |
| DEV | PARTIE | 1 047 740 | 11 171 | 1 036 569 | 1 036 569 |
| DEV | DIRIGEANT | 367 522 | 0 | 367 522 | 367 522 |
| DEV | DOSSIER_JUDICIAIRE | 17 687 | 0 | 17 687 | 17 687 |
| RECETTE | ENTREPRISE | 573 672 | 293 | 573 379 | 573 379 |
| RECETTE | ETABLISSEMENT | 1 281 797 | 443 | 1 281 354 | 1 281 354 |
| RECETTE | PARTIE | 2 364 375 | 25 616 | 2 338 759 | 2 338 759 |
| RECETTE | DIRIGEANT | 985 140 | 0 | 985 140 | 985 140 |
| RECETTE | DOSSIER_JUDICIAIRE | 14 372 | 3 | 14 369 | 14 369 |
| ST_ETIENNE_QUALIF | ENTREPRISE | 154 400 | 13 | 154 387 | 154 387 |
| ST_ETIENNE_QUALIF | ETABLISSEMENT | 303 263 | 26 | 303 237 | 303 237 |
| ST_ETIENNE_QUALIF | PARTIE | 456 276 | 2 782 | 453 494 | 453 494 |
| ST_ETIENNE_QUALIF | DIRIGEANT | 236 619 | 0 | 236 619 | 236 619 |
| ST_ETIENNE_QUALIF | DOSSIER_JUDICIAIRE | 6 813 | 13 | 6 800 | 6 800 |
| **DEV** | 5 tables | 2 179 485 | 11 333 | 2 168 152 | 2 168 152 |
| **RECETTE** | 5 tables | 5 219 356 | 26 355 | 5 193 001 | 5 193 001 |
| **ST_ETIENNE_QUALIF** | 5 tables | 1 157 371 | 2 834 | 1 154 537 | 1 154 537 |
| **Total** | | **8 556 212** | **40 522** | **8 515 690** | **8 515 690** |

Contrôle croisé, hors outil : `SELECT COUNT_BIG(*)` des cinq tables relus à 08:12 (2 179 485, 5 219 356 et
1 157 371) moins la prévention exclue égalent `rig-national/_count?q=greffe:<greffe>` (2 168 152, 5 193 001,
1 154 537). Des clés de prévention de RIG_RECETTE (2 parties, 2 entreprises, 1 dossier) sont absentes de
l'index (`"found":false`) ; une partie témoin hors prévention y est.

| Mesure | Valeur |
|---|---|
| Taille de l'index sur disque (`_cat/indices`, `store.size`) | **2,08 Go** (2 237 370 615 octets), un segment |
| Durée du chargement (lecture SQL + envoi `_bulk`) | **5 min 25 s** (4 min 37 s à 5 min 40 s sur les quatre chargements du jour) |
| Fusion des segments, enregistrement, libération des anciens fichiers | 2 min 42 s |
| Débit | ~26 000 fiches/s (8,5 M en 5 min 25 s) |
| Temps de réponse d'une recherche (banc, index chaud) | médiane **25 ms**, maximum 32 ms ; côté moteur 6 à 26 ms |
| Première recherche après un démarrage (index froid) | 150 à 340 ms |
| Mémoire du conteneur pendant le chargement | 1,67 Go sur 2 Go |

Mesurée juste après la fusion, la taille comptait encore les fichiers d'avant la fusion, effacés quelques
secondes plus tard (4,55 Go lus, 2,27 Go réels). Le chargement attend donc qu'ils soient libérés avant de
mesurer (`ChargementIndex.AttendreSegmentsLiberesAsync`).

## Les recherches

25 recherches tirées de fiches réelles des trois bases (lues le 10/12/2026), tapées comme un agent le
ferait. Le banc `tests\RechercheNationaleCheck` les rejoue avec la requête même de l'outil et de la route,
et rend 0 si l'attendu est dans les 3 premiers pour **chacune**. L'attendu est une fiche précise, ou une fiche
**identique** du même greffe et du même type : les bases portent des doublons légitimes, par exemple un
dirigeant inscrit dans plusieurs dossiers ou deux établissements sous la même enseigne. Un établissement au
nom de l'entreprise attendue ne compte pas pour elle.

Relevé du 10/12/2026 à 08:13 (`RechercheNationaleCheck.exe --markdown`, code 0) ; temps vu du client,
entre parenthèses celui du moteur (`took`) :

| Souplesse | Recherche tapée | Premier attendu | Premier obtenu [greffe, type, palier] | Rang de l'attendu | Temps (moteur) |
|---|---|---|---|---:|---:|
| accent manquant | `SCI Generations de Fondaumiere` | SCI Générations de Fondaumière [DEV, entreprise] | SCI Générations de Fondaumière [DEV, entreprise, exact] | 1 | 30 ms (25 ms) |
| accent manquant | `union generale des achats de sante` | Union Générale des Achats de Santé [DEV, entreprise] | Union Générale des Achats de Santé [DEV, entreprise, exact] | 1 | 31 ms (26 ms) |
| mots inversés | `Ludovic Troesch` | TROESCH Ludovic Del [DEV, entreprise] | TROESCH Ludovic Del [DEV, entreprise, exact] | 1 | 27 ms (22 ms) |
| début de mot | `camisul mich christ` | CAMISULI Michel Christophe [DEV, entreprise] | CAMISULI Michel Christophe [DEV, entreprise, debut] | 1 | 25 ms (19 ms) |
| SIREN avec espaces | `421 760 612` | PAGANON Suzanne née BALME [DEV, entreprise] | PAGANON Suzanne née BALME [DEV, entreprise, exact] | 1 | 12 ms (7 ms) |
| St = Saint | `boucherie de st robert` | BOUCHERIE DE SAINT ROBERT [DEV, etablissement] | BOUCHERIE DE SAINT ROBERT [DEV, etablissement, exact] | 1 | 25 ms (20 ms) |
| une faute | `compagnie de saint hugin` | COMPAGNIE DE SAINT HUGON [DEV, entreprise] | COMPAGNIE DE SAINT HUGON [DEV, entreprise, approchant] | 1 | 12 ms (7 ms) |
| accent manquant, mots inversés | `stephane girollet` | GIROLLET Stéphane [DEV, dirigeant] | GIROLLET Stéphane [DEV, dirigeant, exact] | 1 | 29 ms (25 ms) |
| numéro avec espaces | `2020 OR 01152` | ESPACE ALUMINIUM [DEV, dossier_judiciaire] | ESCUDIER [RECETTE, dossier_judiciaire, exact] | 2 | 11 ms (6 ms) |
| accent manquant | `cabinet d'orthodontie du cedre` | Cabinet d'Orthodontie du Cèdre [RECETTE, entreprise] | Cabinet d'Orthodontie du Cèdre [RECETTE, entreprise, exact] | 1 | 28 ms (23 ms) |
| mots inversés, accent manquant | `therese brylinski` | BRYLINSKI Thérèse [RECETTE, dirigeant] | BRYLINSKI Thérèse [RECETTE, dirigeant, exact] | 1 (fiche identique) | 28 ms (23 ms) |
| une faute | `rognart myriame` | ROGNARD Myriame [RECETTE, dirigeant] | ROGNARD Myriame [RECETTE, dirigeant, approchant] | 1 | 27 ms (22 ms) |
| SIREN avec espaces | `922 091 145` | NOTAMIONS Valérie JACQUE et Associés [RECETTE, entreprise] | NOTAMIONS Valérie JACQUE et Associés [RECETTE, entreprise, exact] | 1 | 11 ms (6 ms) |
| St = Saint | `buron de st pierre` | LE BURON DE SAINT PIERRE [RECETTE, entreprise] | LE BURON DE SAINT PIERRE [RECETTE, entreprise, exact] | 1 | 17 ms (12 ms) |
| début de mot, accent manquant | `aphe consul` | APHÉE CONSULTING [RECETTE, entreprise] | APHÉE CONSULTING [RECETTE, entreprise, debut] | 1 | 15 ms (11 ms) |
| mots inversés | `fils dettinger` | DETTINGER ET FILS [RECETTE, entreprise] | DETTINGER ET FILS [RECETTE, entreprise, exact] | 1 | 20 ms (14 ms) |
| accent manquant | `servissimmo drome ardeche` | SERVISSIMMO Drôme Ardèche [ST_ETIENNE_QUALIF, entreprise] | SERVISSIMMO Drôme Ardèche [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 31 ms (26 ms) |
| St = Saint | `manufacture de st etienne` | MANUFACTURE DE SAINT-ETIENNE [ST_ETIENNE_QUALIF, entreprise] | MANUFACTURE DE SAINT-ETIENNE [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 32 ms (26 ms) |
| mots inversés | `muriel santoro` | SANTORO Muriel [ST_ETIENNE_QUALIF, entreprise] | SANTORO Muriel [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 22 ms (18 ms) |
| une faute | `pourtoyen georges` | POURTOYAN Georges [ST_ETIENNE_QUALIF, entreprise] | POURTOYAN Georges [ST_ETIENNE_QUALIF, entreprise, approchant] | 1 | 25 ms (20 ms) |
| début de mot | `imprim forezi` | IMPRIMERIE FOREZIENNE [ST_ETIENNE_QUALIF, etablissement] | IMPRIMERIE FOREZIENNE [ST_ETIENNE_QUALIF, entreprise, debut] | 2 (fiche identique) | 20 ms (15 ms) |
| SIREN avec espaces | `517 528 204` | TDA (travaux décoration agencement) [ST_ETIENNE_QUALIF, entreprise] | TDA (travaux décoration agencement) [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 12 ms (7 ms) |
| une faute | `imprimerie foresienne` | IMPRIMERIE FOREZIENNE [ST_ETIENNE_QUALIF, etablissement] | IMPRIMERIE FOREZIENNE [ST_ETIENNE_QUALIF, entreprise, approchant] | 2 (fiche identique) | 27 ms (22 ms) |
| accent manquant, une faute | `frederique bonifase` | BONIFACE Frédérique [ST_ETIENNE_QUALIF, dirigeant] | BONIFACE Frédérique [ST_ETIENNE_QUALIF, dirigeant, approchant] | 1 (fiche identique) | 26 ms (22 ms) |
| ponctuation ignorée | `S.O.A saint etienne` | S.O.A. SAINT-ETIENNE [ST_ETIENNE_QUALIF, entreprise] | S.O.A. SAINT-ETIENNE [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 24 ms (19 ms) |

Résultat : 25/25, temps médian 25 ms, maximum 32 ms. Par `.\tests.ps1 RechercheNationale` juste après le
chargement : 25/25, médiane 43 ms, maximum 337 ms (index froid).

Ce que les essais ont montré :
- **Le banc voit un défaut** : sans la tolérance aux fautes (palier « approchant » sans `fuzziness`), les
  5 recherches « une faute » sortent sans résultat et le banc rend 1.
- **Deux greffes, une même entreprise** : « 2020 OR 01152 » trouve d'abord le dossier de même numéro à
  RECETTE (ESCUDIER), puis celui de DEV ; « servissimmo » trouve la société à Saint-Étienne et à Lyon.
  C'est le but : un seul geste interroge les trois greffes.
- Deux recherches ont été précisées, parce qu'elles avaient deux bonnes réponses :
  - `camisul mich` rend d'abord CAMISULI MICHEL, une autre fiche de la même personne ;
  - `imprim forez` rend d'abord « IMPRIMERIE DU FOREZ », où « forez » est un mot entier.

  Elles sont devenues `camisul mich christ` et `imprim forezi`.
- Le classement a été corrigé deux fois sur mesure :
  - la pertinence portait sur le texte cherché, qui contient aussi les numéros : l'entreprise, plus longue
    d'un numéro, passait derrière ses établissements. Elle porte désormais sur le seul libellé ;
  - à score égal, l'ordre entre types changeait d'un chargement à l'autre. Il est désormais fixé :
    entreprise, établissement, dirigeant, partie, dossier.

## La route du serveur

Lot 2, 10/12/2026 : deux routes du serveur RigV3 (`Serveur\Socle\RechercheNationale\`, module trouvé tout
seul au démarrage). Le serveur cherche avec la requête même du chargement et du banc (`AnalyseurIndex.cs`,
lié au projet du serveur). Les types échangés sont dans `Contrats\Socle\RechercheNationale.cs`
(`RoutesRechercheNationale.Pour(greffe, texte, n, greffes, depuis)` et `GreffesPour(greffe)` construisent les adresses).

| Route | Rend |
|---|---|
| `GET /recherche/nationale/{greffe}?q=<texte>&n=<max>&depuis=<k>&greffes=<A,B>` | `texte`, `greffes` (ceux interrogés), `fiches` : des **lignes** depuis le lot 5 (une par société, une par fiche sans SIREN, voir « Une ligne par société ») : `id`, `greffe`, `type`, `libelle`, `siren`, `numero`, `ville`, `correspondance` (`exact`, `debut`, `approchant`), `regroupe`, `detail`, la plus exacte d'abord, dans l'ordre même du moteur ; `total` (le nombre de lignes, toutes pages comprises), `totalEstime`, `suite` (d'autres lignes après cette page) — voir « Toutes les lignes, page par page » |
| `GET /recherche/nationale/{greffe}/greffes` | `greffe` (le greffe de la session, tel que l'index le nomme) et `visibles` : chaque greffe visible et ses types de fiche — le choix des greffes à offrir à l'écran |

| Paramètre | Effet |
|---|---|
| `{greffe}` | le greffe de la **session** de l'agent, son code au catalogue (`3801`), comme les autres routes du greffe |
| `q` | le texte tapé ; vide ou d'un caractère (bords retirés) : liste vide, l'index n'est **pas** interrogé |
| `n` | nombre de lignes (sociétés ou fiches seules, pas de fiches brutes), 20 si absent, ramené entre 1 et 100 |
| `depuis` | la première ligne voulue (0 si absent) : la page suivante part de `depuis` = lignes déjà reçues |
| `greffes` | un ou plusieurs greffes visibles séparés par des virgules (casse ignorée), **croisés** avec les greffes visibles, jamais au-delà ; absent = tous les visibles |

| Réponse | Quand |
|---|---|
| 200 | la recherche, même sans fiche |
| 401 | aucune session d'agent |
| 403 | l'agent n'est pas admis dans le greffe `{greffe}` : il ne peut pas chercher au nom d'un autre greffe ; ou aucun des greffes demandés n'est visible (le motif les nomme et dit les visibles) |
| 404 | `{greffe}` n'est pas au catalogue |
| 503 | l'index ne répond pas : moteur arrêté ou injoignable, index absent, réponse en erreur, plus de 10 s ; le motif (`{"motif": ...}`) dit la cause. Jamais une liste vide à la place |

### Qui voit quoi

Décision du chef du plan (10/12/2026) : le greffe qui cherche est celui de la session de l'agent, jamais un
paramètre libre. La politique `agent-admis` juge l'agent dans la base de **ce** greffe ; un agent qui n'y est
pas déclaré reçoit 403. Ce greffe voit :
- **lui-même, en entier** ;
- de chaque autre greffe, les types de fiche que sa règle « greffe qui cherche → greffe vu » lui ouvre, dans
  la base commune (lot 4, ci-dessous « Les règles de qui voit quoi ») ;
- **rien d'autre** : sans règle, aucun autre greffe. La prévention n'est jamais dans l'index.

Le filtre est posé dans la requête du moteur (greffe, et type quand le greffe n'est vu qu'en partie), et le
serveur écarte encore à la sortie toute fiche qu'il ne laisse pas voir. L'écran ne décide de rien.

| Réglage du serveur | Effet |
|---|---|
| `RechercheNationale:NomDansIndex:<code>` | le nom dans l'index du greffe `<code>` du catalogue. Sans lui : sa base V2 sans `RIG_` (`RIG_AMIENS` → `AMIENS`), la règle du chargement |
| `RechercheNationale:Adresse` | le moteur, `http://127.0.0.1:9200` par défaut ; une adresse non http(s) empêche le serveur de démarrer |

`Serveur\appsettings.Development.json`, lu en développement seulement (le serveur de `donnees-dev.ps1`), nomme
DEV dans l'index le greffe 3801 du catalogue de dev, dont la base V2 est une copie (`rigv3_rep_RIGDEV_...`).
La configuration `RechercheNationale:Visibilite` du lot 2 n'existe plus : elle est remplacée par les règles.

### Les règles de qui voit quoi (lot 4)

Lot 4, 10/12/2026. Les règles vivent dans la **base commune** (celle du catalogue des greffes), table
`soc.VisibiliteRecherche` (`Base\migrations\SOC-023_visibilite_recherche.sql`) : une ligne par paire « greffe
qui cherche → greffe vu » (noms de l'index), un bit par type de fiche (`Entreprise`, `Etablissement`,
`Dirigeant`, `DossierJudiciaire`, `Partie`), le dernier auteur (« Prénom Nom ») et sa date (UTC). Pas de ligne :
rien de l'autre greffe. Une ligne sans type est gardée : elle dit qui a retiré la visibilité, et quand. Une ligne
ne règle jamais son propre greffe (contrainte de la table). Le serveur les relit à **chaque recherche**, sans
cache : un changement vaut dès la recherche suivante, sans redémarrer (`Serveur\Socle\RechercheNationale\
VisibiliteGreffes.cs`).

| Route | Rend |
|---|---|
| `GET /recherche/visibilite` | `greffes` (ceux de l'index, et ceux qu'une règle nomme encore), `regles` (`quiCherche`, `vu`, `types`, `modifiePar`, `modifieLe`), `familles` (`RCS` = entreprise, établissement, dirigeant ; `Procédures` = dossier judiciaire, partie), `peutModifier`, `quiPeutModifier` |
| `PUT /recherche/visibilite` | corps `{ "regles": [{ "quiCherche", "vu", "types" }], "ecran" }` : toutes les paires écrites ensemble, ou aucune ; rend la grille relue |

| Réponse du PUT | Quand |
|---|---|
| 200 | écrit ; une paire déjà réglée ainsi n'est pas réécrite (ni son auteur, ni le journal) |
| 400 | une paire illisible, et rien n'est écrit, pas même les paires lisibles de la saisie : son propre greffe, un type inconnu, un greffe que l'index ne connaît pas, une paire donnée deux fois, aucune paire |
| 401 | aucun agent reconnu dans la base commune |
| 403 | un compte qui n'est ni d'Amitel ni administrateur (`Appelant.EstAmitel` ; un administrateur en est un, règle de la V2 ; un compte « marqué administrateur » hors Amitel n'en est pas un). **Hypothèse du chef du plan, à confirmer par l'utilisateur** |
| 503 | l'index ne répond pas : il dit quels greffes existent (le GET aussi) |

Les deux routes n'ont pas de greffe dans l'adresse : l'agent y est jugé dans la base commune, comme pour le
catalogue des greffes. Chaque paire changée a sa ligne au **journal des gestes** de la base commune : famille
`visibilite`, objet « ce que DEV voit de RECETTE », `a cree` (avant vide) ou `a modifie`, avant et après
(`{"types":[...]}`), l'agent et l'écran.

**L'écran « Qui voit quoi »** (`PROC_VISIBILITE_RECHERCHE`, `web\src\ecrans\EcranVisibiliteRecherche.tsx`, pont
`Pont\EcranVisibiliteRecherche.cs`) : une ligne par greffe qui cherche, une colonne par greffe vu ; dans chaque
case « RCS » et « Procédures » (une case cochée en partie quand quelques types seulement le sont), le détail
par type en dépliant ; la diagonale cochée et grisée ; « Toute la ligne… » et « Toute la colonne… » donnent le
même réglage à toutes les cases d'un greffe ; l'auteur et la date en infobulle. Chaque clic est enregistré
aussitôt. Un agent qui ne peut pas modifier voit la grille grisée et la règle. Il s'ouvre par la recherche
(Ctrl K, « Qui voit quoi ») : il est rangé avec « Paramètres » parmi les écrans hors opération, l'écran
« Réglages du greffe » près duquel il devait aller étant retiré de la V3 depuis le 03/12/2026.

**Le pilote** (10/12/2026, 10 h 01) : posé par la route `PUT` dans la base commune de dev
(`rigv3_rep_dev_commun_...`), au nom de l'agent de dev : DEV, RECETTE et ST_ETIENNE_QUALIF voient le RCS des
autres, pas leurs procédures (six lignes, six gestes au journal). Depuis 3801 (DEV), « tresorerie st just st
rambert », une partie de ST_ETIENNE_QUALIF, ne sort plus. Le serveur de `donnees-dev.ps1` applique ces règles
dès qu'il tourne sur ce code (il se relance seul quand le code du serveur change).

**Le banc** `tests\VisibiliteRechercheCheck` (le vrai serveur, bases jetables, l'index chargé ; code 0 vert,
1 rouge, 3 moteur absent) : sans ligne, DEV ne voit que lui (« servissimmo drome ardeche » ne sort pas,
« saint » rend 20 fiches de DEV) ; un agent d'un greffe et un compte marqué administrateur hors Amitel reçoivent
403, rien n'est écrit ; le pilote posé par un agent d'Amitel : aussitôt, DEV voit l'entreprise de
ST_ETIENNE_QUALIF en tête, et une partie de ST_ETIENNE_QUALIF que le moteur porte bien pour ce texte ne sort pas
depuis DEV mais sort depuis ST_ETIENNE_QUALIF ; le journal porte les six créations, puis une modification
avant/après ; une règle redonnée n'écrit rien ; une ligne sans type retire le greffe ; un administrateur le
rouvre ; six saisies illisibles rendent 400 sans rien écrire ; moteur arrêté : 503. Il voit les défauts :
tout compte autorisé à modifier, ou les types ignorés, rougissent 7 contrôles (code 1).

**Dans le parcours complet** (`tests\ParcoursCompletCheck`, ligne `PROC_VISIBILITE_RECHERCHE`) : la vue du pont
porte le `Mode` et le `Message` des écrans faits main (`Pont\LectureEcranMain.cs`) : `serveur` (grille lue dans
la base commune), `demo` (sans serveur, rien à montrer), `refuse` (agent non reconnu), `erreur` (serveur ou index
muet). Sa sonde `tests\ParcoursCompletCheck\Sondes\VisibiliteRecherche.cs` coche « Procédures » d'une paire au
nom d'un compte d'Amitel, et relit la grille, la ligne de la base commune et le journal ; son jumeau, la même
saisie par un agent ni d'Amitel ni administrateur, est refusé sans rien écrire. Il faut l'index joignable : sans
lui, la ligne reste rouge et dit « erreur ». Tout compte autorisé à modifier la rougit (« jumeau », code 1).

### Le banc de la route

`tests\RechercheNationaleRouteCheck` démarre le vrai serveur sur un port libre de 127.0.0.1 et l'appelle en
HTTP au nom d'agents admis. Sa base commune jetable porte deux greffes au catalogue, chacun avec sa base V3
jetable : 9001, base V2 `RIG_DEV` (nommé DEV par le catalogue), et 9002, nommé ST_ETIENNE_QUALIF par
`NomDansIndex`. Il lui faut le moteur (`recherche-nationale.ps1`) et le SQL Server des bancs
(`docker compose up -d`). Les 25 recherches sont celles du lot 1 (`tests\RechercheNationaleCheck\Recherches.cs`,
un seul jeu pour les deux bancs). Depuis le lot 4, les règles sont posées tour à tour dans sa base commune
jetable (`soc.VisibiliteRecherche`), sur un même serveur ; D est un second serveur, moteur sur un port fermé :

| Règles | Réglage | Ce qu'il prouve |
|---|---|---|
| A | les trois greffes se voient en entier | les 25 recherches depuis DEV : attendu dans les 3 premiers, ordre même du moteur, exact puis début puis approchant, champs tels que l'index les porte ; filtre à un greffe (`greffes=ST_ETIENNE_QUALIF` : 20 fiches, toutes de ce greffe) ; `greffes=DEV,PARIS` n'interroge que DEV ; n de 1 à 100 |
| B | aucun | sans réglage, DEV ne voit que DEV : « servissimmo drome ardeche » (RECETTE et ST_ETIENNE_QUALIF) ne sort plus, « saint » rend 20 fiches de DEV ; 9002 trouve la société chez lui |
| C | DEV → ST_ETIENNE_QUALIF = dirigeants ; RECETTE retiré | « cabinet d'orthodontie du cedre » ne sort plus (RECETTE retiré) ; « manufacture de st etienne » ne rend plus l'entreprise de Saint-Étienne, « frederique bonifase » rend sa dirigeante ; « saint » à ST_ETIENNE_QUALIF : 20 dirigeants ; `greffes=RECETTE` : 403 |
| D | le pilote, moteur sur un port fermé du poste | 503 avec la cause (ce que voit le serveur quand le conteneur est arrêté : plus rien n'écoute ; le conteneur réel n'est pas arrêté, les lots voisins s'en servent) ; texte vide ou d'un caractère : 200 et liste vide sans appel ; deux caractères : 503 |

S'y ajoutent : 401 sans session, 404 hors catalogue, 403 pour un agent admis à 9002 qui cherche au nom de
9001 (et 200 depuis son greffe), et le greffe 3801 du serveur de dev nommé DEV par le fichier du pilote.
(Le contrôle « un type inconnu empêche le démarrage » est parti avec la configuration ; le refus d'un type
inconnu est au `PUT`, prouvé par `VisibiliteRechercheCheck`.)

Le banc voit les défauts : sans le filtre dans la requête, 3 contrôles rougissent (les pages ne sont plus
pleines) ; sans aucun filtre, 9 (des fiches d'autres greffes et d'autres types sortent) ; un 503 changé en
liste vide, 2. Code 1 dans chaque cas, 0 une fois le code remis.

### Temps de réponse de la route

Relevé du 10/12/2026 à 08:43 (`RechercheNationaleRouteCheck.exe --markdown`, code 0), index chaud, depuis le
greffe DEV du pilote (trois greffes visibles), `n` absent (20 fiches au plus, ce que reçoit l'écran).
« Route » : l'appel HTTP complet vu du client (agent admis reconnu dans la base de son greffe, fiche du greffe
lue au catalogue, requête au moteur, réponse) ; « Moteur seul » : la même requête posée directement au moteur.

| | Route | Moteur seul |
|---|---:|---:|
| Médiane des 25 recherches | **26 ms** | 20 ms |
| Maximum | **32 ms** | 26 ms |
| Moteur arrêté (port refusé) : délai du 503 | ~2,0 s | — |

Le serveur ajoute 5 à 10 ms. Les 2 s du 503 sont les nouvelles tentatives de connexion de Windows vers un port
refusé, pas un délai du serveur (qui abandonne au bout de 10 s). Un relevé précédent du même jour (08:31, une
première version de la route sans base de greffe à lire) donnait 37 ms pour la route et 28 ms pour le moteur
seul : le moteur seul variant d'autant, ces écarts suivent la charge du poste.

| Souplesse | Recherche tapée | Premier obtenu [greffe, type, palier] | Rang de l'attendu | Fiches | Route | Moteur seul |
|---|---|---|---:|---:|---:|---:|
| accent manquant | `SCI Generations de Fondaumiere` | SCI Générations de Fondaumière [DEV, entreprise, exact] | 1 | 3 | 31 ms | 25 ms |
| accent manquant | `union generale des achats de sante` | Union Générale des Achats de Santé [DEV, entreprise, exact] | 1 | 6 | 28 ms | 26 ms |
| mots inversés | `Ludovic Troesch` | TROESCH Ludovic Del [DEV, entreprise, exact] | 1 | 7 | 29 ms | 20 ms |
| début de mot | `camisul mich christ` | CAMISULI Michel Christophe [DEV, entreprise, debut] | 1 | 3 | 25 ms | 21 ms |
| SIREN avec espaces | `421 760 612` | PAGANON Suzanne née BALME [DEV, entreprise, exact] | 1 | 2 | 12 ms | 10 ms |
| St = Saint | `boucherie de st robert` | BOUCHERIE DE SAINT ROBERT [DEV, etablissement, exact] | 1 | 1 | 28 ms | 17 ms |
| une faute | `compagnie de saint hugin` | COMPAGNIE DE SAINT HUGON [DEV, entreprise, approchant] | 1 | 9 | 11 ms | 6 ms |
| accent manquant, mots inversés | `stephane girollet` | GIROLLET Stéphane [DEV, dirigeant, exact] | 1 | 20 | 28 ms | 22 ms |
| numéro avec espaces | `2020 OR 01152` | ESCUDIER [RECETTE, dossier_judiciaire, exact] | 2 | 2 | 13 ms | 7 ms |
| accent manquant | `cabinet d'orthodontie du cedre` | Cabinet d'Orthodontie du Cèdre [RECETTE, entreprise, exact] | 1 | 3 | 26 ms | 20 ms |
| mots inversés, accent manquant | `therese brylinski` | BRYLINSKI Thérèse [RECETTE, dirigeant, exact] | 1 (fiche identique) | 2 | 28 ms | 21 ms |
| une faute | `rognart myriame` | ROGNARD Myriame [RECETTE, dirigeant, approchant] | 1 | 1 | 28 ms | 20 ms |
| SIREN avec espaces | `922 091 145` | NOTAMIONS Valérie JACQUE et Associés [RECETTE, entreprise, exact] | 1 | 3 | 13 ms | 6 ms |
| St = Saint | `buron de st pierre` | LE BURON DE SAINT PIERRE [RECETTE, entreprise, exact] | 1 | 3 | 17 ms | 12 ms |
| début de mot, accent manquant | `aphe consul` | APHÉE CONSULTING [RECETTE, entreprise, debut] | 1 | 20 | 17 ms | 13 ms |
| mots inversés | `fils dettinger` | DETTINGER ET FILS [RECETTE, entreprise, exact] | 1 | 12 | 24 ms | 15 ms |
| accent manquant | `servissimmo drome ardeche` | SERVISSIMMO Drôme Ardèche [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 20 | 31 ms | 23 ms |
| St = Saint | `manufacture de st etienne` | MANUFACTURE DE SAINT-ETIENNE [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 20 | 32 ms | 25 ms |
| mots inversés | `muriel santoro` | SANTORO Muriel [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 2 | 27 ms | 21 ms |
| une faute | `pourtoyen georges` | POURTOYAN Georges [ST_ETIENNE_QUALIF, entreprise, approchant] | 1 | 2 | 26 ms | 19 ms |
| début de mot | `imprim forezi` | IMPRIMERIE FOREZIENNE [ST_ETIENNE_QUALIF, entreprise, debut] | 2 (fiche identique) | 20 | 24 ms | 16 ms |
| SIREN avec espaces | `517 528 204` | TDA (travaux décoration agencement) [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 7 | 15 ms | 8 ms |
| une faute | `imprimerie foresienne` | IMPRIMERIE FOREZIENNE [ST_ETIENNE_QUALIF, entreprise, approchant] | 2 (fiche identique) | 20 | 27 ms | 22 ms |
| accent manquant, une faute | `frederique bonifase` | BONIFACE Frédérique [ST_ETIENNE_QUALIF, dirigeant, approchant] | 1 (fiche identique) | 12 | 29 ms | 21 ms |
| ponctuation ignorée | `S.O.A saint etienne` | S.O.A. SAINT-ETIENNE [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 16 | 22 ms | 14 ms |

## Pour le lot 3

- L'écran connaît le greffe de sa session (celui de ses autres appels au serveur, `RIGV3_GREFFES` en dev) et
  appelle par `Pont/ClientServeur.cs` :
  - `LireAsync<GreffesNationaux>(RoutesRechercheNationale.GreffesPour(greffe))` pour le choix des greffes
    (« tous, un, ou quelques-uns cochés ») ;
  - `LireAsync<ResultatRechercheNationale>(RoutesRechercheNationale.Pour(greffe, texte, greffes: choisis))` ; le
    titre de la section se lit dans `greffes` (ceux interrogés).
- Un 503 lève `ErreurServeur` (code 503, `Corps` = `{"motif": ...}`) : à montrer comme « recherche nationale
  indisponible », pas comme « aucun résultat ».
- Le serveur de dev (`donnees-dev.ps1`, port 5080) prend les routes et le réglage du pilote au prochain
  démarrage sur ce code (il se reconstruit quand `Serveur\` change).
- Le rapport du dernier chargement est dans le `_meta` de l'index (`GET rig-national/_mapping`) et dans
  `%LOCALAPPDATA%\RigV3\recherche-nationale\chargement.json`.

## La recherche de l'accueil (lot 3)

Lot 3, 10/12/2026 : la recherche de l'accueil (la palette accrochée à sa barre) et la page « Recherche »
ont une section **« Dans tous les greffes »**. Avec le serveur, ce qui est tapé part vers
`/recherche/nationale/{greffe de la session}` ; sans serveur, pas de section, la palette est celle d'avant.

| Où | Quoi |
|---|---|
| `Pont\RechercheNationale.cs` | l'appel par `ClientServeur`, la réponse gardée par texte (et par choix de greffes), la vue de la section, la ligne d'indisponibilité |
| `Pont\PlanTravailPalette.cs` | la section dans la vue de la palette et de la page (`PaletteVue.Nationale`) ; les gestes `paletteNationale` (la frappe posée) et `paletteGreffes` (le choix des greffes) |
| `web\src\accueil\RechercheNationale.tsx` | l'attente de la frappe, le choix des greffes, la ligne d'état, les libellés (type, SIREN, correspondance) |
| `web\src\composants\Palette.tsx`, `web\src\ecrans\EcranRecherche.tsx` | la section dans la palette (lignes au clavier, gestes « Ouvrir le dossier / l'affaire », « Chercher ce SIREN », « Copier le SIREN / le nom / le n° », aperçu) et dans la page |

**Une ligne par fiche** : le libellé (mots tapés surlignés), puis type · SIREN · n° · ville, le greffe en
pastille, et le genre de correspondance (`exact`, `debut de mot`, `approchant`) en petit au bout. L'ordre est
celui du serveur : la plus exacte d'abord.

**Le clic ouvre le dossier** (10/12/2026 ; avant, il copiait le SIREN et rien ne s'ouvrait) : une ligne qui porte
un numéro ouvre son dossier au clic ou à Entrée (geste `paletteFiche`, `Pont\RechercheNationale.cs`,
`OuvrirFicheNationale`), à son nom, son SIREN et son numéro. Une ligne du greffe de la session avec un numéro de
gestion est un dossier RCS de sa base, retenu comme un numéro tapé (ses éditions en attente se lisent). Une ligne
d'un autre greffe, ou un numéro d'affaire judiciaire, s'ouvre pour la session sans être retenu ni rapproché de la
base de la session (« Envoyer » écrirait dans la mauvaise base). Limites : les onglets se rangent par numéro (un
dossier de la session au même numéro passe devant) et, après un redémarrage, l'onglet d'un autre greffe ne connaît
plus que son numéro. Les copies passent après : Ctrl C copie le SIREN (sinon le nom).

**Tous les cas du clic** (10/12/2026, règle unique `clicFiche` de `web\src\accueil\RechercheNationale.tsx`, pour la
palette et la page « Recherche ») :

| La ligne (ou la sous-ligne dépliée) | Le clic, ou Entrée |
|---|---|
| entreprise, établissement ou dirigeant avec un n° de gestion | « Ouvrir le dossier » : le dossier RCS (de la base si c'est le greffe de la session) |
| partie ou dossier judiciaire (n° de rôle ou de dossier) | « Ouvrir l'affaire » : une affaire **judiciaire** (type JUD, sans dossier RCS) — c'est le type de la ligne qui décide, un n° de rôle « 2026J00087 » ayant la forme d'un n° de gestion |
| sans numéro, avec un SIREN | « Chercher ce SIREN » : la recherche se recentre sur lui (ses dossiers dans ton greffe et les autres, ou « Ouvrir un dossier pour ce SIREN ») |
| ni numéro ni SIREN (fiche seule) | rien à ouvrir : la palette copie le nom, la page laisse la ligne inerte |

Une sous-ligne du détail déplié se clique comme une ligne, avec le SIREN de sa société quand elle n'en porte pas ; son
clic ne joue pas la ligne du dessus.

Les autres résultats de la recherche (même date) : une **annonce BODACC** ouvre son dossier, comme un clic dans
l'écran BODACC (l'écran ne montre que la période de RIG v2, la recherche trouve aussi les plus anciennes ; l'écran
reste un geste plus loin). Une ligne **« Hors du greffe »** (FIBEN, interdits de gérer, bénéficiaires) ouvre la page
« Hors du greffe » de la société (`Pont\PlanTravailHorsGreffe.cs`, `web\src\ecrans\EcranHorsGreffe.tsx`) : aucun de
ces fichiers n'est branché, la page le dit pour chacun et donne son dossier, la copie du SIREN, et l'écran de RIG qui
s'y rapporte quand le profil le voit (Demandes FNIG, Bénéficiaires d'un dossier). Le travail, les écrans, l'arbre, les
pièces et « Ouvrir un dossier pour ce SIREN » s'ouvraient déjà.

**Pas d'appel par touche** : la page attend que la frappe se pose **250 ms**, et rien ne part sous **deux
caractères**. Une réponse est gardée : retaper un texte déjà cherché ne rappelle pas le serveur.

**Choix des greffes** : au bout du titre, « Tous » puis un bouton par greffe visible (lu sur
`/recherche/nationale/{greffe}/greffes`). Depuis « Tous », un clic ne garde que ce greffe ; ensuite un clic en
ajoute ou en retire un ; retirer le dernier revient à tous. Le titre dit le choix : « Dans tous les greffes »,
« Dans le greffe RECETTE », « Dans 2 greffes ». Le choix est retenu d'une recherche à l'autre **pendant la
session** (pas d'un démarrage à l'autre).

**Jamais une section vide** : tant que la réponse n'est pas arrivée, « Recherche en cours… » ; aucune fiche,
« Aucune fiche dans ces greffes. » ; index ou serveur muet, une ligne rouge qui le dit, avec la cause, et
l'aperçu l'explique (la palette ne dit alors ni « Aucun resultat », ni « vérifie l'orthographe ») :

| Panne | Ligne affichée |
|---|---|
| index muet (503 de la route) | « Recherche dans les greffes indisponible : l index ne repond pas » + le motif du serveur |
| serveur injoignable | « Recherche dans les greffes indisponible : le serveur ne repond pas » + l'erreur réseau |
| autre refus (403...) | « Recherche dans les greffes indisponible : le serveur a refuse (403) » + le motif |

Une recherche en panne n'est pas gardée : la retaper la relance.

**Bancs** : `tests\PaletteCheck` (partie « Dans tous les greffes », faux serveur aux routes et au format du
lot 2 : rien sans serveur, rien sous deux caractères ni avant la frappe posée, ordre du serveur, réponse
gardée, filtre à un greffe retenu, 503 et serveur muet, page « Recherche ») et
`web\src\accueil\Recherche.test.tsx` (la barre de l'accueil : une ligne par fiche, une seule recherche
250 ms après la dernière touche, lignes d'attente et de panne, choix des greffes). Défauts réinjectés : un
appel dès un caractère, la ligne de panne retirée, « Aucun resultat » affiché pendant une panne — chacun
rend le banc rouge.

### Preuve à l'écran (10/12/2026)

Application de cette version (`bin\Debug` de la copie de travail du lot) lancée sur un bureau caché, données
de dev (`donnees-dev.ps1`, serveur de dev relancé sur `34cf495`, qui contient la réunion du lot 2
`8b506fc`), réglages de l'écran sur
une copie (`RIGV3_ETAT`), au nom d'un autre agent que celui de l'utilisateur (`RIGV3_COMPTE=ADMINISTRATEUR`,
greffe 3801 nommé DEV dans l'index). Recherches tapées dans la barre de l'accueil, tirées du tableau
ci-dessus. Captures : `%TEMP%\lot3-preuve\` du poste de Raphaël Vilain.

| Capture | Tapé | Ce que montre la palette |
|---|---|---|
| `02-faute.png` | `imprimerie foresienne` (une faute) | « Dans tous les greffes 20 » : en tête IMPRIMERIE FOREZIENNE, Entreprise · SIREN 311 596 167 · n° 1977B50084 · FEURS [ST_ETIENNE_QUALIF, approchant], puis ses établissements, et des parties de RECETTE |
| `03-sans-accents.png` | `servissimmo drome ardeche` (sans accents) | « Dans tous les greffes 20 » : en tête SERVISSIMMO Drôme Ardèche, Entreprise · SIREN 809 288 293 · n° 2015B01318 · SAINT-ETIENNE [ST_ETIENNE_QUALIF, exact], puis la même société à RECETTE (LYON) |
| `04-un-greffe.png` | la même, bouton « RECETTE » | « Dans le greffe RECETTE 5 » : cinq fiches, toutes de RECETTE, l'entreprise (n° 2020B07437, LYON) en tête |
| `05-index-coupe.png` | `imprimerie foresienne`, serveur dont le moteur est un port fermé | ligne rouge « l index ne repond pas », cause « le moteur de recherche http://127.0.0.1:9299/ est injoignable » ; l'aperçu le redit |
| `06-serveur-coupe.png` | `servissimmo drome ardeche`, ce serveur arrêté | ligne rouge « le serveur ne repond pas », cause « connexion refusée (127.0.0.1:5091) » |

Pour les deux pannes, le conteneur `rigv3-recherche` n'a pas été arrêté (les autres lots s'en servent) : un
second serveur de dev, lancé à part sur le port 5091 avec `RechercheNationale__Adresse=http://127.0.0.1:9299`
(rien n'y écoute), joue le moteur arrêté ; l'arrêter joue le serveur coupé.

**Temps perçu** : la liste arrive environ **0,3 à 0,4 s** après la dernière touche — 250 ms d'attente de la
frappe, plus la route (37 à 40 ms index chaud, 120 ms pour une première recherche, mesurés au même moment
depuis le poste avec le même agent), plus le dessin. Les captures, terminées 0,6 à 0,8 s après la dernière
touche, montrent déjà la liste complète. Pendant la frappe, la section dit « Recherche en cours… » sans
clignoter de liste en liste. Panne : la ligne d'indisponibilité vient au bout d'environ **2 s** (le délai de
Windows vers un port refusé, déjà mesuré au lot 2), « Recherche en cours… » entre-temps.

## Une ligne par société (lot 5)

Lot 5, 10/12/2026 : la recherche « Dans tous les greffes » répétait une même société (constat du chef du plan
sur les captures du lot 3 : pour « servissimmo drome ardeche », 11 lignes visibles du même SIREN 809 288 293,
l'entreprise, ses établissements puis les parties de ses dossiers). Le **serveur** rend maintenant une ligne par
société et par greffe ; l'écran ne trie rien.

**Une ligne** = les fiches d'un même greffe qui portent le même SIREN (l'entreprise, ses établissements, les
parties de ses dossiers, ses mandats de dirigeant d'une personne morale), ou une fiche sans SIREN, seule. Un SIREN
ne regroupe que s'il a neuf chiffres pas tous égaux : l'index porte des SIREN de remplissage (« 000000000 » sur 41
fiches, « 999999999 », « 0 ») et des SIREN tronqués à 8 chiffres (536 fiches), qui mêleraient des sociétés sans
rapport (`AnalyseurIndex.SirenRegroupable`).

| Champ de la ligne | Contenu |
|---|---|
| `id`, `type`, `libelle`, `siren`, `numero` | ceux de sa fiche de **tête** : l'entreprise du groupe, sinon sa fiche la mieux placée |
| `ville` | celle de la tête, sinon la première ville du groupe |
| `correspondance` | celle de sa fiche la **mieux placée** (exact, debut, approchant) |
| `regroupe` | ce qu'elle regroupe en plus de sa tête, par type : `[{type: etablissement, nombre: 4}, {type: partie, nombre: 11}]`. Compté sur **toutes** les fiches visibles du groupe qui répondent au texte, listées ou non |
| `detail` | ces fiches, par type (établissements, dirigeants, parties) puis la mieux placée d'abord, chacune avec son numéro ; au plus 30 (`RoutesRechercheNationale.DetailMax`) |

**Le classement ne bouge pas** : une ligne prend la place de sa fiche la mieux placée dans l'ordre du moteur.
**`n` compte des lignes** : 20 lignes montrent 20 sociétés ou personnes différentes quand l'index en a autant.

**Qui voit quoi passe avant** : le filtre des droits est dans la requête, puis repassé fiche par fiche avant tout
regroupement ; une fiche qu'un greffe ne voit pas n'entre ni dans une ligne, ni dans un détail, ni dans un compte.
Depuis DEV (règles du pilote : le RCS des autres greffes, pas leurs procédures), SERVISSIMMO de Saint-Étienne
regroupe ses 4 établissements et **aucune** de ses 11 parties.

### La technique : demande élargie puis regroupement

`IndexNational.ChercherAsync` (serveur) :
1. demande au moteur **5 fiches par ligne voulue** (100 pour 20 lignes), même requête et même filtre que le lot 1 ;
2. regroupe ces fiches dans l'ordre du moteur ; si elles font moins de lignes que voulu et que le moteur en a
   d'autres, redemande une fenêtre **4 fois plus grande** (au plus 10 000 fiches, la limite du moteur, depuis les pages du 10/12/2026) ;
3. compte ce que chaque société regroupe : dans la fenêtre quand elle contient toutes les fiches du texte, sinon
   par une **seconde requête** (`AnalyseurIndex.RequeteComptes` : même texte, même filtre, limitée aux SIREN des
   lignes gardées, comptes par SIREN, greffe et type), car une société peut avoir des fiches au-delà de la fenêtre.

Écarté : le « collapse » d'OpenSearch. Il ne regroupe que sur **un** champ : sur le SIREN seul, il mêle les greffes
(SERVISSIMMO sort en un groupe de 21 fiches pour Lyon et Saint-Étienne) et met **toutes** les fiches sans SIREN dans
un seul groupe ; avec le détail (inner_hits), il pose une recherche par groupe : 236 ms sur « saint », contre 53 ms
pour la fenêtre de 100 fiches. Un champ « greffe + SIREN » dans l'index aurait demandé de tout recharger (~10 min
d'index indisponible pour les lots voisins), et une mise à jour sur place est impossible : le texte cherché n'est pas
gardé dans `_source`.

Mesures du moteur seul (10/12/2026, index chaud) : fenêtre de 20 fiches → 100 fiches, 26 → 53 ms sur « saint »,
24 → 24 ms sur « banque populaire », 21 → 21 ms sur « imprimerie foresienne » ; seconde requête de comptes (20 SIREN) :
3 à 17 ms. 5 fiches par ligne suffisent pour 20 lignes sur les 25 recherches de référence et sur « saint », « sarl »,
« credit agricole », « banque populaire » ; « societe generale » demande un élargissement (ses 100 premières fiches
ne sont que 3 sociétés : la Société Générale, une fois par greffe).

### Temps de la route avec le regroupement

Relevé du 10/12/2026 à 13:55 (`RechercheNationaleRouteCheck.exe --markdown`, code 0), mêmes conditions que le relevé
du lot 2 (index chaud, depuis DEV, trois greffes vus en entier, `n` absent) :

| | Route | Moteur seul (20 fiches) |
|---|---:|---:|
| Médiane des 25 recherches | **31 ms** (26 ms avant le lot 5) | 21 ms |
| Maximum | **46 ms** | 31 ms |

Par `.\tests.ps1 RechercheNationale` juste après : vert, la route sous les mêmes temps. Recherches larges, au serveur
de dev de la copie du lot 5 (port 5093, journal des requêtes actif, règles du pilote), médiane de 5 appels :
« credit agricole » 49 ms, « saint » 93 ms, « banque populaire » 99 ms, « sarl » 106 ms, « societe generale » 148 ms
(une fenêtre de 100, puis de 400 fiches, puis les comptes). Ce sont des recherches d'un mot très courant, que la
frappe d'un agent dépasse vite.

| Souplesse | Recherche tapée | Première ligne [greffe, type, palier] | Rang de l'attendu | Lignes (fiches) | Route | Moteur seul |
|---|---|---|---:|---:|---:|---:|
| accent manquant | `SCI Generations de Fondaumiere` | SCI Générations de Fondaumière [DEV, entreprise, exact] | 1 | 1 (3) | 37 ms | 29 ms |
| accent manquant | `union generale des achats de sante` | Union Générale des Achats de Santé [DEV, entreprise, exact] | 1 | 1 (6) | 34 ms | 26 ms |
| mots inversés | `Ludovic Troesch` | TROESCH Ludovic Del [DEV, entreprise, exact] | 1 | 4 (7) | 43 ms | 23 ms |
| début de mot | `camisul mich christ` | CAMISULI Michel Christophe [DEV, entreprise, debut] | 1 | 1 (3) | 31 ms | 21 ms |
| SIREN avec espaces | `421 760 612` | PAGANON Suzanne née BALME [DEV, entreprise, exact] | 1 | 1 (2) | 22 ms | 8 ms |
| St = Saint | `boucherie de st robert` | BOUCHERIE DE SAINT ROBERT [DEV, etablissement, exact] | 1 | 1 (1) | 30 ms | 19 ms |
| une faute | `compagnie de saint hugin` | COMPAGNIE DE SAINT HUGON [DEV, entreprise, approchant] | 1 | 1 (9) | 20 ms | 8 ms |
| accent manquant, mots inversés | `stephane girollet` | GIROLLET Stéphane [DEV, dirigeant, exact] | 1 | 17 (22) | 34 ms | 25 ms |
| numéro avec espaces | `2020 OR 01152` | ESCUDIER [RECETTE, dossier_judiciaire, exact] | 2 | 2 (2) | 20 ms | 7 ms |
| accent manquant | `cabinet d'orthodontie du cedre` | Cabinet d'Orthodontie du Cèdre [RECETTE, entreprise, exact] | 1 | 1 (3) | 37 ms | 21 ms |
| mots inversés, accent manquant | `therese brylinski` | BRYLINSKI Thérèse [RECETTE, dirigeant, exact] | 1 (fiche identique) | 2 (2) | 37 ms | 23 ms |
| une faute | `rognart myriame` | ROGNARD Myriame [RECETTE, dirigeant, approchant] | 1 | 1 (1) | 30 ms | 24 ms |
| SIREN avec espaces | `922 091 145` | NOTAMIONS Valérie JACQUE et Associés [RECETTE, entreprise, exact] | 1 | 1 (3) | 19 ms | 8 ms |
| St = Saint | `buron de st pierre` | LE BURON DE SAINT PIERRE [RECETTE, entreprise, exact] | 1 | 1 (3) | 24 ms | 13 ms |
| début de mot, accent manquant | `aphe consul` | APHÉE CONSULTING [RECETTE, entreprise, debut] | 1 | 7 (22) | 28 ms | 17 ms |
| mots inversés | `fils dettinger` | DETTINGER ET FILS [RECETTE, entreprise, exact] | 1 | 4 (12) | 30 ms | 19 ms |
| accent manquant | `servissimmo drome ardeche` | SERVISSIMMO Drôme Ardèche [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 2 (21) | 38 ms | 31 ms |
| St = Saint | `manufacture de st etienne` | MANUFACTURE DE SAINT-ETIENNE [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 7 (38) | 46 ms | 28 ms |
| mots inversés | `muriel santoro` | SANTORO Muriel [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 1 (2) | 29 ms | 20 ms |
| une faute | `pourtoyen georges` | POURTOYAN Georges [ST_ETIENNE_QUALIF, entreprise, approchant] | 1 | 1 (2) | 35 ms | 22 ms |
| début de mot | `imprim forezi` | IMPRIMERIE FOREZIENNE [ST_ETIENNE_QUALIF, entreprise, debut] | 1 | 14 (35) | 31 ms | 18 ms |
| SIREN avec espaces | `517 528 204` | TDA (travaux décoration agencement) [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 2 (7) | 17 ms | 8 ms |
| une faute | `imprimerie foresienne` | IMPRIMERIE FOREZIENNE [ST_ETIENNE_QUALIF, entreprise, approchant] | 1 | 15 (36) | 36 ms | 24 ms |
| accent manquant, une faute | `frederique bonifase` | BONIFACE Frédérique [ST_ETIENNE_QUALIF, dirigeant, approchant] | 1 (fiche identique) | 12 (12) | 40 ms | 25 ms |
| ponctuation ignorée | `S.O.A saint etienne` | S.O.A. SAINT-ETIENNE [ST_ETIENNE_QUALIF, entreprise, exact] | 1 | 5 (16) | 28 ms | 17 ms |

« Rang de l'attendu » : la ligne qui porte la fiche attendue, en tête ou dans son détail. « imprim forezi » et
« imprimerie foresienne » attendent un établissement d'IMPRIMERIE FOREZIENNE : il est maintenant dans la ligne 1,
celle de l'entreprise (rang 2 avant le lot 5).

### Les bancs

`tests\RechercheNationaleRouteCheck` refait les lignes à sa façon depuis les fiches brutes du moteur (fenêtre de
1 000, même requête) et exige, pour les 25 recherches : mêmes lignes dans le même ordre, chaque couple greffe + SIREN
une fois, chaque fiche dans une seule ligne, les champs de la tête, la correspondance de la meilleure fiche, le détail
et les comptes du groupe. Puis : « servissimmo drome ardeche » = deux lignes, ST_ETIENNE_QUALIF (4 établissements,
11 parties, détail de 15 fiches, chaque partie avec son n° de rôle) et RECETTE (4 établissements) ; « societe
generale » = 20 lignes différentes ; les sociétés dont des fiches dépassent la fenêtre (« societe generale »,
« saint » à ST_ETIENNE_QUALIF) ont leurs comptes recomptés par `_count` ; règles A' (DEV voit le RCS de
ST_ETIENNE_QUALIF) : aucune partie de ST_ETIENNE_QUALIF dans une ligne, un détail ou un compte, alors que les mêmes
recherches en comptent sous les règles A. Défauts réinjectés, chacun rend le banc rouge (code 1) : SIREN seul comme
clé (greffes mêlés, 10 contrôles), ni élargissement ni seconde requête de comptes (3), comptes sans le filtre des
droits (1). `tests\VisibiliteRechercheCheck` regarde aussi le détail de chaque ligne.

`web\src\accueil\Recherche.test.tsx` : la ligne d'une société dit « 4 établissements · 11 dossiers », se déplie
sous elle (type, libellé, n°, ville de chaque fiche, « … et 12 autres fiches, non listées » quand le serveur n'en
liste qu'une partie), l'aperçu dit ce qu'elle regroupe ; une fiche sans SIREN n'a rien à déplier. Bouton retiré :
le test rougit.

### L'écran

Palette de l'accueil et page « Recherche » : sous le type, le SIREN, le n° et la ville de la tête, un bouton
**« ▸ 4 établissements · 11 dossiers »** (les parties comptent comme dossiers, « mandats de dirigeant » pour un
dirigeant personne morale) déplie le détail sous la ligne ; l'aperçu de droite de la palette dit « Regroupe · … » et
liste le même détail. Le clic sur le bouton ne copie rien (la ligne, elle, garde ses gestes).

### Preuve à l'écran (10/12/2026)

Application de la copie du lot 5 (`bin\Debug` de la copie, construite à 14:13) sur un bureau caché ; serveur de la
copie lancé à part sur le port 5093, sur les données de dev (base commune `rigv3_rep_dev_commun_...`, règles du pilote
inchangées) ; réglages de l'écran sur une copie (`RIGV3_ETAT`) ; agent `ADMINISTRATEUR`, pas celui de l'utilisateur.
Captures : `%TEMP%\lot5-essais\preuve\` du poste de Raphaël Vilain.

| Capture | Tapé | Ce que montre la palette |
|---|---|---|
| `01-servissimmo.png` | `servissimmo drome ardeche` | « Dans tous les greffes 2 » (11 lignes au lot 3) : SERVISSIMMO Drôme Ardèche, Entreprise · SIREN 809 288 293 · n° 2015B01318 · SAINT-ETIENNE [ST_ETIENNE_QUALIF, exact] « ▸ 4 établissements », puis la même à RECETTE (n° 2020B07437, LYON) « ▸ 4 établissements » ; l'aperçu « Regroupe · 4 établissements » et leur liste |
| `02-servissimmo-deplie.png` | la même, ligne 1 dépliée | les 4 établissements sous la ligne (SAINT-ETIENNE, LYON, ROIFFIEUX, SAINT-ETIENNE) ; les 11 parties ne sont pas là : DEV ne voit pas les procédures de ST_ETIENNE_QUALIF |
| `03-imprimerie.png` | `imprimerie foresienne` | « Dans tous les greffes 2 » : IMPRIMERIE FOREZIENNE [ST_ETIENNE_QUALIF, approchant] en tête, « ▸ 2 établissements », une seule ligne ; puis une partie de DEV sans SIREN |
| `04-imprimerie-deplie.png` | la même, ligne 1 dépliée | ses 2 établissements (FEURS) sous la ligne |
| `05-dev-dossiers.png` | `union generale des achats de sante`, dépliée | une société de DEV, qui voit ses propres procédures : « ▾ 2 établissements · 3 dossiers », chaque partie avec son n° (2021F00535, 2021F01118, 2025OP00145) |

## Toutes les lignes, page par page (10/12/2026)

Constat de l'utilisateur sur la palette : « Dans le greffe RECETTE 20 » pour `pizza to`, alors que le moteur y
trouve 60 fiches (119 dans les trois greffes, soit 74 lignes). Le titre disait le nombre de lignes **chargées**,
pas le nombre de lignes qui répondent, et rien ne permettait d'aller au-delà de la première page.

- **Le total** : la route rend `total`, le nombre de lignes, compté par le moteur sans lire de fiche
  (`AnalyseurIndex.RequeteTotal`) : fiches seules + SIREN distincts de chaque greffe parmi les fiches qui se
  regroupent (même règle que le regroupement, `AnalyseurIndex.SirenRegroupable`). Exact sous 40 000 sociétés par
  greffe ; au-delà le moteur l'estime (`totalEstime`, l'écran écrit « ≈ »). 28 ms sur `sa` (1,4 M fiches) moteur
  chaud, 0,9 s à froid ; posée en même temps que la page.
- **Les pages** : `depuis=k` rend les lignes k à k+n. Une société prend la place de sa première fiche : la page
  relit la fenêtre depuis le début et saute les k premières lignes, si bien que deux pages ne se chevauchent pas
  et ne laissent pas de trou. `suite` dit s'il reste des lignes que la route peut rendre.
- **La limite du moteur** : il ne rend pas plus de 10 000 fiches (`IndexNational.FenetreMax`). Les lignes dont la
  première fiche est au-delà sont hors d'atteinte : la dernière page dit `suite: false`, et l'écran écrit « Les N
  premières lignes sur ≈ M : précise la recherche ».
- **L'écran** (`SuiteNationale`, `accueil/RechercheNationale.tsx`) : le titre de la section dit le total ; le pont
  demande 50 lignes par page (`SessionPlanTravail.PageNationale`) ; quand le bas de la liste arrive à 300 px de
  l'écran, le geste `paletteNationaleSuite` demande les suivantes, qui s'ajoutent à la fin. Un bouton « Afficher
  la suite » fait la même chose à la main ; une suite en panne garde les lignes déjà là et offre « Réessayer ».
  Arrivée en bas, la molette ne fait plus défiler la page d'accueil (`overscroll-behavior: contain` sur la liste) :
  avant, la barre et sa palette partaient avec elle hors de l'écran.
- **Bancs** : `RechercheNationaleRouteCheck` (trois pages de `saint` = les 60 premières lignes d'un coup ; le total
  de `pizza to`, `pizza lyon` et `rognard` refait depuis toutes leurs fiches, et toutes leurs pages lues jusqu'au
  bout ; `sa` estimé, page vide au-delà de 10 000 fiches) ; `PaletteCheck` (pages ajoutées dans l'ordre, plus de
  suite à la fin, suite en panne) ; `web/src/accueil/Recherche.test.tsx` (titre, bas de liste, « Réessayer »).

## Limites connues

- **Droits entre greffes** : chaque fiche porte son greffe, le serveur filtre selon « qui voit quoi »
  (ci-dessus), réglé dans la base commune par l'écran « Qui voit quoi » (lot 4). Pour le pilote, les trois
  greffes voient le RCS des autres, pas leurs procédures. Qui peut modifier (comptes d'Amitel et
  administrateurs) reste une hypothèse à confirmer par l'utilisateur.
- **Doublons légitimes** : depuis le lot 5, les fiches d'un greffe qui portent le même SIREN font une seule
  ligne ; une société présente dans deux greffes fait une ligne par greffe (SERVISSIMMO Drôme Ardèche à Lyon et à
  Saint-Étienne). Une fiche sans SIREN valable reste seule : une personne partie à dix instances sans SIREN,
  ou les quatre parties « IMPRIMERIE FOREZIENNE » de RECETTE, sortent chacune sur sa ligne.
- **Faute et début de mot dans la même recherche** (« lumbrozo jea ») : non couvert ; chaque mot doit être
  soit entier à une faute près, soit un début de mot exact.
- **La ville n'est pas cherchée** : elle est rendue, pas indexée dans `texte`.
- **Index figé** : il reflète les bases au moment du chargement ; aucune mise à jour au fil de l'eau.
