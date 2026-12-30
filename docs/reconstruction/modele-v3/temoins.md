# Les réponses témoins : le changement de base ne change aucune réponse du serveur

Lot 13 du plan « RIG V3 : modèle de données neuf, import à sens unique, plus rien de la V2 » (`plan-ed72ac5b`, fil chef `conv-3033`),
22/12/2026. Avant ce lot, chaque lot comparait à la main 8 à 17 réponses du serveur. Le banc les compare maintenant **toutes** :
2 041 réponses, en 7 à 15 minutes selon la charge du poste.

| | |
|---|---|
| Vérifier son lot | `.\tests.ps1 Temoins` : code 0 si rien n'a changé, code 1 avec la route, la clé et le champ sinon |
| Première fois sur un poste | `dotnet run --project Outils\Temoins\RigV3.Temoins.csproj -- figer` (36 minutes, une seule fois) |
| Voir ce qui est couvert | `Outils\Temoins\routes.tsv` : chaque route du serveur, chaque écran généré |
| Un changement voulu | une ligne du tableau « Écarts inscrits », plus bas |

Outil : `Outils/Temoins`. Banc : `tests/TemoinsCheck`. Il faut le SQL Server Docker du poste (127.0.0.1,14330). Rien n'est écrit
dans les bases de `donnees-dev.ps1`, ni par le serveur partagé du port 5080.

## Ce qui est comparé à quoi

Trois choses sont figées (1 à 3), une seule bouge (4) :

1. **La base figée** : trois sauvegardes (copie V2, base V3, base commune) sur le SQL Server du poste, décrites par
   `%LOCALAPPDATA%\RigV3\temoins\jeu.json`. Chaque passage en restaure ses propres copies (`rigv3_banc_Temoins*`), puis les supprime.
2. **Le code de référence** : le commit de `Outils/Temoins/reference.json` : `eff0f585`, le `main` du 25/12/2026 (lots 1 à 27 compris).
3. **Les questions** : les routes publiées par le serveur, avec les clés de `Outils/Temoins/cles.json`.
4. **Le code d'ici**, celui qu'on vérifie. Ses migrations nouvelles et l'import de ses domaines nouveaux sont joués sur la base restaurée,
   puis son serveur démarre sur un port libre et reçoit les mêmes questions, dans le même ordre.

**Pourquoi les témoins se refont chaque jour.** Beaucoup de lectures dépendent de la date (retards, « depuis neuf mois », audiences à
venir) : une réponse gardée hier est fausse aujourd'hui sans que rien n'ait changé. Le premier banc du jour rejoue donc le code de
référence, seul, avant de vérifier le tien. Il le joue **deux fois**, la seconde avec d'autres choix de SQL Server (un seul fil, ancienne
estimation) : une liste sans ordre garanti change alors d'ordre et se voit. Toute valeur instable que `cles.json` ne nomme pas arrête
l'enregistrement.

**Quand la référence avance.** Un autre plan ajoute ses écrans dans `main` : ses réponses changent exprès, et tout banc les voit en rouge. Le lot 18 a
ainsi avancé la référence de `93396e37` à `efa8090c`, après la réunion de 107 commits (`82c57665`) ; avant elle, ce lot était vert face à l'ancienne. Les
écarts des lots 16 et 17 sont entrés dans la référence, leurs lignes sont retirées (elles restent dans l'historique de ce fichier). Le lot 26 l'a
portée à `bdf369fd`, le `main` d'avant lui, et a retiré 41 lignes de même. Le lot 28, à `eff0f585`, a retiré les 82 lignes devenues la référence : un champ « choix » ajouté par un
autre plan à chaque ligne des écrans générés faisait 30 000 écarts d'un coup. Commande :
`dotnet run --project Outils\Temoins\RigV3.Temoins.csproj -- enregistrer --commit <main avant ton lot>`, jamais un commit de ton propre lot.

**Si une route tombe en erreur technique une fois sur deux** : le SQL partagé manque de mémoire (vu sur « Destinataires de rédaction », 106 s d'attente).
`RIGV3_SQL` vise un autre SQL Server du poste, où les trois sauvegardes de `jeu.json` sont copiées ; ajouter `;Command Timeout=600`.

**Pourquoi une base préparée à part**, et pas une sauvegarde de la base V3 de dev : les lots y posent des migrations en cours, et
l'application y écrit des lignes que la copie V2 n'a pas (piège noté par le lot 5). Chaque lot aurait vu de faux écarts.

## Lire un rouge

```
ECHEC : 3 valeur(s) changée(s) sans écart inscrit (route | clé | champ) ; valeurs avant et après : <fichier hors du dépôt>
  GET /ecrans-main/{greffe}/dossiers/{numero} | numero=2022B00004 | dossier.adresse : valeur changée, 3 fois ; d'abord en dossier.adresse
```

Les valeurs avant et après sont des données de personnes : elles sont dans `%LOCALAPPDATA%\RigV3\temoins\ecarts-<date>.md`, jamais à
l'écran ni dans le dépôt. Natures possibles : valeur changée, champ absent ou ajouté, ligne absente ou ajoutée, ordre changé, statut
changé (une lecture qui tombe en erreur).

1. C'est une régression : corrige la requête, rejoue.
2. C'est voulu (le modèle cible le demande) : inscris-le ci-dessous.

## Écarts inscrits

Une ligne par champ changé exprès. Toutes les colonnes sont obligatoires. `Route` et `Champ` se recopient du message du banc ; `Clé` est
celle du message, ou `*` pour toutes ; `Au plus` est le nombre de valeurs couvertes : une de plus est une régression, et refusée. Un écart
qui ne sert plus est refusé aussi : retire sa ligne.

| Route | Clé | Champ | Au plus | Raison | Lot |
|---|---|---|---|---|---|
| GET /ecrans-main/{greffe}/affaires/{numero} | * | `affaire.evenements[].cle` | 11 | une mention sur une inscription est maintenant une formalité de la sûreté (rcs.FormaliteSurete), sous son numéro neuf ; c'est une clé interne, jamais montrée : mêmes événements, mêmes dates, même ordre | lot 28 |
| GET /ecrans-generes/{greffe}/PROC_REN/fiches/{id} | * | `sections[].champs[].valeur` | 1 | la même chose dans la liste des mentions d'une inscription à renouveler : seul le numéro interne de la ligne change, le type, le texte et la date sont les mêmes | lot 28 |
| POST /ecrans-main/{greffe}/arrivees | * | `(ordre) modes[]` | 8 | la liste des modes d'arrivée est triée par libellé dans une table au format Unicode (rcs.ModeArrivee) : « Edi » passe avant « e-Mail » ; les huit modes et leurs libellés sont les mêmes | lot 19 |
| POST /ecrans-main/{greffe}/demandes | demande=D200400212 | `lignes[].etat` | 1 | une demande de 2002 porte un état « C » que RIG v2 n'a pas dans sa liste (deux demandes sur 5 084 090) : sans date de validation, l'import la dit supprimée, et l'écran écrit « Supprimé » au lieu d'une lettre nue | lot 19 |
| GET /ecrans-generes/{greffe}/PROC_GCOM/lignes | * | `lignes[].precisions` | 1 | la même demande, dans la recherche de la gestion commerciale : son état y a maintenant un nom | lot 19 |
| GET /ecrans-generes/{greffe}/PROC_MB1/lignes | * | `lignes[]` | 34 | la liste montre aussi les modifications d'établissement secondaire (MB2) et les notifications d'un autre greffe (MY), ajoutées par un autre plan : 16 demandes plus récentes prennent la place de 16 anciennes, dont la demande supprimée du lot 19 | 07c1ebeb (conv-3231), réuni le 29/12/2026 |
| GET /ecrans-generes/{greffe}/PROC_MB1/lignes | * | `total` | 1 | les mêmes MB2 et MY, moins la demande supprimée du lot 19 : 809 au lieu de 657 | 07c1ebeb (conv-3231) et lot 19 |
| GET /socle/supervision/etat | * | `planifies[]` | 5 | cinq échanges ajoutés par d'autres plans (INSEE, enrôlements du site web ; puis activité et réponse aux surveillances de l'Observatoire ; puis l'interconnexion des juridictions) : la supervision les montre | lot 30 du plan-9ec7f16d (conv-3191), réuni le 26/12/2026 ; 1d116094 (conv-3263), réuni le 29/12/2026 ; 9b303403 (conv-3280), réuni le 30/12/2026 |
| GET /ecrans-generes/{greffe}/editions/{id}/document | id=4452905 | `contenu.archive.word/document.xml` | 1 | un certificat d'opposition dont la demande ne nomme pas son dossier dans DOSSIER_DEMANDE : la société, vide avant, y est maintenant (guichet.md § 5) ; RIG v2 n'a jamais produit ces 7 éditions | lot 19 |
| GET /socle/greffes | * | `[].archiveLe` | 1 | la date d'archivage de l'ancienne base, ajoutée par le passage en 11 étapes (442f8be5) : déjà là sur main sans ce plan | conv-3189 |
| GET /socle/greffes/{code} | * | `archiveLe` | 1 | la même, sur la fiche d'un greffe | conv-3189 |
| GET /ecrans-generes/{greffe}/PROC_MB1/lignes | * | `lignes[].saisies.Demande reçue › N° de la demande` | 2 | le numéro de la demande modifiée, rappelé à la première étape : déjà là sur main sans ce plan | réuni avant le 28/12/2026 |
| GET /socle/greffes/{greffe}/arrivees/choix | * | `(ordre) types[]` | 1 | les types de demande sont triés par libellé dans une table au format Unicode (rcs.TypeDemande) : tirets et apostrophes s'y rangent autrement ; les 239 types sont les mêmes | lot 29 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/pieces | * | `rubriques[].elements[].elements[].document.confidentiel` | 739 | chaque pièce dit si elle est confidentielle, ajouté par un autre plan : déjà là sur main sans ce plan | 70c88e95 (conv-3132), réuni le 28/12/2026 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/pieces | * | `rubriques[].elements[].document.confidentiel` | 427 | la même marque de confidentialité | 70c88e95 (conv-3132), réuni le 28/12/2026 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/pieces | * | `rubriques[].elements[].elements[].elements[].document.confidentiel` | 217 | la même marque de confidentialité | 70c88e95 (conv-3132), réuni le 28/12/2026 |
| GET /ecrans-main/{greffe}/affaires/{numero} | * | `affaire.documents[].document.confidentiel` | 131 | la même marque de confidentialité, sur la fiche d'une affaire | 70c88e95 (conv-3132), réuni le 28/12/2026 |
| GET /ecrans-main/{greffe}/affaires/{numero} | * | `affaire.editions[].document.confidentiel` | 12 | la même marque de confidentialité, sur la fiche d'une affaire | 70c88e95 (conv-3132), réuni le 28/12/2026 |
| GET /ecrans-main/{greffe}/acteurs | * | `lignes[].id` | 36 | les parquetiers et les intervenants habituels ont un numéro neuf : c'est une clé interne, jamais montrée ; mêmes noms, mêmes coordonnées | lot 30 |
| GET /ecrans-main/{greffe}/acteurs | * | `(ordre) lignes[]` | 1 | les acteurs sont triés par abrégé dans une table au format Unicode (pcol, rcs) : tirets et apostrophes s'y rangent autrement ; ce sont les mêmes acteurs | lot 30 |
| POST /ecrans-main/{greffe}/cloture | * | `huissiers[]` | 8 | les deux huissiers proposés ont un numéro neuf (rcs.Repertoire), clé interne, jamais montrée : mêmes noms, même ordre | lot 30 |
| GET /ecrans-generes/{greffe}/PROC_IMMAT/lignes | * | `total` | 1 | les mêmes lignes ajoutées | 9cbb564d (conv-3277), réuni le 30/12/2026 |
| GET /ecrans-generes/{greffe}/PROC_IMMATPP/lignes | * | `lignes[]` | 29 | la liste montre aussi les commerçants qui reprennent un fonds, ajoutés par un autre plan : déjà là sur main sans ce plan | 9cbb564d (conv-3277), réuni le 30/12/2026 |
| GET /ecrans-generes/{greffe}/PROC_IMMATPP/lignes | * | `total` | 1 | les mêmes lignes ajoutées | 9cbb564d (conv-3277), réuni le 30/12/2026 |
| GET /ecrans-generes/{greffe}/PROC_IMMATSEC/lignes | * | `lignes[]` | 1 | la liste montre aussi les secondaires d'un groupement ou d'une société civile, ajoutés par un autre plan : déjà là sur main sans ce plan | 9cbb564d (conv-3277), réuni le 30/12/2026 |
| GET /ecrans-generes/{greffe}/PROC_IMMATSEC/lignes | * | `total` | 1 | les mêmes lignes ajoutées | 9cbb564d (conv-3277), réuni le 30/12/2026 |
| GET /ecrans-generes/{greffe}/PROC_RADIATION/lignes | * | `lignes[]` | 3 | la liste montre aussi les radiations de formes rares, ajoutés par un autre plan : déjà là sur main sans ce plan | 9cbb564d (conv-3277), réuni le 30/12/2026 |
| GET /ecrans-generes/{greffe}/PROC_RADIATION/lignes | * | `total` | 1 | les mêmes lignes ajoutées | 9cbb564d (conv-3277), réuni le 30/12/2026 |

Exemple : `| GET /ecrans-main/{greffe}/clients/{id} | * | nomBrut | 4 | blancs de fin retirés à l'import | lot 17 |`

## Ce qui est neutralisé

Règles écrites dans `Outils/Temoins/Normalisation.cs`, chacune avec son contrôle dans la partie A du banc :

| Règle | Ce qui devient neutre | Ce qui reste comparé |
|---|---|---|
| N1 | un instant (date **et** heure) tombé pendant le passage : l'heure de l'appel | une date seule, même celle du jour ; toute heure antérieure |
| N2 | le nom des bases du passage et l'adresse de son serveur | |
| N3 | les octets d'un document : un PDF devient le texte de ses pages, une archive l'empreinte de ses entrées | ce que le document dit |
| N4 | les champs nommés dans `cles.json` (`neutralises`), chacun avec sa raison | tout autre champ |
| N5 | l'ordre des listes nommées dans `cles.json` (`ordreLibre`, aucune aujourd'hui) | l'ordre de toutes les autres |

La durée de chaque réponse est gardée dans les fichiers de témoins (`ms`), pour retrouver une lecture devenue lente ; elle n'est pas comparée.

N4 aujourd'hui :

| Route | Champ | Raison |
|---|---|---|
| `GET /socle/greffes/{code}/base` | `migrationsJouees` | le nombre de migrations jouées change à chaque lot, par nature (le banc dit lesquelles sont nouvelles) |
| `GET /socle/greffes/{code}/base` | `derniereMigration` | la même chose : le nom de la dernière |
| `POST /ecrans-main/{greffe}/commandes-web/*` | `commandes[].decision.version` | jeton de concurrence : son empreinte contient le nom de la base ouverte (DecisionsCommandesWeb.cs:180), différent à chaque passage |
| `POST /ecrans-main/{greffe}/commandes-web/decision` | `version` | le même jeton, rendu seul |
| `GET /ecrans-main/{greffe}/dossiers/{numero}/informations` | `circuit.version` | jeton de concurrence : empreinte des noms de tables et des lignes brutes (EcritureInformationsDossier.cs:60) ; il change dès qu'une table change de nom, sans rien changer de ce que l'agent voit, comparé champ par champ |

## L'échantillon

`cles.json` porte 309 clés en 23 familles, chacune avec sa raison : 49 dossiers (chaque type et état, personne physique et
morale, radié, sans dirigeant, sans SIREN, procédure ouverte, sûretés, bénéficiaires), 14 procédures collectives, 16 affaires, 17
inscriptions, 8 factures (la plus élevée, avoirs, montant nul), des demandes, clients, commandes web, éditions.

Les **routes** ne sont pas écrites à la main : l'outil lit celles que le serveur publie, et ses 149 lecteurs d'écrans générés. Pour chaque
écran généré il demande la liste de départ, une recherche par critère, les fiches des premières lignes de chaque groupe et trois
recherches par texte. `cles.json` ne porte que ce que le code ne dit pas :

| Section | Contenu |
|---|---|
| `parametres` | les clés d'une route qui en demande |
| `recherches` | les `POST` qui lisent, avec leur corps |
| `ecrans` | les recherches d'un écran généré qui ne liste rien sans elles (une date d'audience, un exercice) |
| `ecritures`, `ecartees` | les routes qui écrivent ; les lectures non appelées, avec la raison |

**Une route nouvelle** sans clé est annoncée par le banc (« route sans témoin, à classer »). Toute retouche de `cles.json` ou de l'outil
refait les témoins du jour, seule.

## Ce qui est couvert

Mesuré le 22/12/2026 (`Outils/Temoins/routes.tsv` donne le détail).

| | Total | Couvertes (données rendues) | Toujours vides | Non couvertes |
|---|---:|---:|---:|---:|
| Routes de lecture du serveur | 123 | 81 (66 %) | 20 | 22 |
| Listes d'écrans générés | 149 | 119 (80 %) | 30 | 0 |
| Fiches d'écrans générés | 37 écrans | 37 | 0 | 0 |

Réponses comparées : **1984**, dont **1345 avec des données**, 639 vides et 0 en erreur dans le témoin. Les 88 routes d'écriture
ne sont jamais appelées. « Toujours vide » : la réponse est comparée, mais elle prouve seulement qu'elle reste vide. Une réponse en erreur
dans le témoin est listée à part par le banc, jamais comptée comme verte.

### Lectures non couvertes (22)

| Route | Pourquoi |
|---|---|
| `GET /ecrans-generes/{greffe}/retours-demat/{id}/pieces/{nature}` | aucun accusé de La Poste dans la base figée (edi.PieceLrar est vide) : rien à demander (banc EcransGeneresBaseCheck) |
| `GET /jarvitel/mains/{fil}/demandes/{demande}` | échange vivant avec Jarvitel, en mémoire du serveur : rien n'est lu dans la base |
| `GET /jarvitel/mains/{fil}/outils` | échange vivant avec Jarvitel, en mémoire du serveur : rien n'est lu dans la base |
| `GET /jarvitel/relais/messages` | échange vivant avec Jarvitel, en mémoire du serveur : rien n'est lu dans la base |
| `GET /recherche/nationale/{greffe}` | lit l'index national (autre conteneur Docker), pas la base du greffe : bancs RechercheNationaleCheck et RechercheNationaleRouteCheck |
| `GET /recherche/nationale/{greffe}/greffes` | lit l'index national (autre conteneur Docker), pas la base du greffe : bancs RechercheNationaleCheck et RechercheNationaleRouteCheck |
| `GET /recopie/{greffe}/anciennes-reprises` | n'ouvre que si la recopie V2/V3 est en service, ce qu'aucune base de dev n'a ; le lot 10 la retire (bancs Recopie*Check) |
| `GET /recopie/{greffe}/anciens-numeros` | n'ouvre que si la recopie V2/V3 est en service, ce qu'aucune base de dev n'a ; le lot 10 la retire (bancs Recopie*Check) |
| `GET /recopie/{greffe}/arrivees/{numero}` | n'ouvre que si la recopie V2/V3 est en service, ce qu'aucune base de dev n'a ; le lot 10 la retire (bancs Recopie*Check) |
| `GET /recopie/{greffe}/demandes/{id}` | n'ouvre que si la recopie V2/V3 est en service, ce qu'aucune base de dev n'a ; le lot 10 la retire (bancs Recopie*Check) |
| `GET /recopie/{greffe}/historique` | n'ouvre que si la recopie V2/V3 est en service, ce qu'aucune base de dev n'a ; le lot 10 la retire (bancs Recopie*Check) |
| `GET /recopie/{greffe}/retour` | n'ouvre que si la recopie V2/V3 est en service, ce qu'aucune base de dev n'a ; le lot 10 la retire (bancs Recopie*Check) |
| `GET /sante` | dit le nombre de migrations jouées et la dernière : change à chaque lot, par nature |
| `GET /socle/greffes/{greffe}/courriels/{suivi:guid}` | aucun courriel envoyé dans la base figée : rien à demander (banc SocleCourrielsCheck) |
| `GET /socle/supervision/erreurs/{suivi}` | aucune erreur au journal de la base figée : rien à demander (banc SocleSupervisionCheck) |
| `GET /socle/{greffe}/boite-jarvitel/joignable` | échange vivant avec Jarvitel, en mémoire du serveur : rien n'est lu dans la base |
| `GET /socle/{greffe}/boite-jarvitel/messages/{message:long}/reponse` | échange vivant avec Jarvitel, en mémoire du serveur : rien n'est lu dans la base |
| `GET /socle/{greffe}/documents/{id:int}` | lit un fichier du disque du poste, pas la base |
| `GET /socle/{greffe}/mains-jarvitel/appels` | échange vivant avec Jarvitel, en mémoire du serveur : rien n'est lu dans la base |
| `POST /ecrans-main/{greffe}/commandes-web/consultation` | appelle Infogreffe, hors du poste (banc CommandesWebCheck) |
| `POST /jarvitel/mains/{fil}/lire/{outil}` | échange vivant avec Jarvitel : ses lectures passent par les routes ci-dessus |
| `POST /socle/greffes/{code}/aiguillage` | dit si une affaire vit en V2 ou en V3 pendant la bêta, que le lot 10 retire (banc SocleAiguillageCheck) |

### Lectures toujours vides (20 routes, 30 écrans générés)

Aucune des questions posées n'y trouve de donnée. Pour les écrans générés, essayé le 22/12/2026 sans mieux : périodes de 1980 à 2026, les
cinq exercices, 1 832 numéros de procédure, 1 191 demandes, 492 factures. Trouver une valeur qui répond : l'ajouter à `ecrans` de `cles.json`.

- `GET /ecrans-main/{greffe}/actualites`
- `GET /ecrans-main/{greffe}/bodacc`
- `GET /ecrans-main/{greffe}/commandes-web/automate`
- `GET /ecrans-main/{greffe}/depots-jud/{role}/codes`
- `GET /ecrans-main/{greffe}/taches`
- `GET /ecrans-main/{greffe}/verrous`
- `GET /recopie/{greffe}/ecarts`
- `GET /recopie/{greffe}/ecarts/alerte`
- `GET /recopie/{greffe}/mises-de-cote`
- `GET /socle/greffes/{greffe}/chaines/totaux`
- `GET /socle/greffes/{greffe}/editions-attente`
- `GET /socle/greffes/{greffe}/listes-diffusion`
- `GET /socle/supervision/defauts`
- `GET /socle/supervision/erreurs`
- `GET /socle/{greffe}/analyses-depots/{flux?}`
- `GET /socle/{greffe}/documents`
- `GET /socle/{greffe}/droits/journal`
- `GET /socle/{greffe}/preferences`
- `POST /ecrans-main/{greffe}/bodacc/recherche`
- `POST /ecrans-main/{greffe}/controle-vidiged`

Écrans générés : `PROC_ACTREJ`, `PROC_ACTREJ_CMD_WEB`, `PROC_ACTRET`, `PROC_BODACCGESTION`, `PROC_CLIPROVI`, `PROC_CLOTJOURNAUX`, `PROC_COMPTA_ECRITURES`, `PROC_COMPTA_IMPORT`, `PROC_COMPTA_LCFOURN`, `PROC_COMPTA_MODELES`, `PROC_COMPTA_PIECES`, `PROC_CREANCECTRL`, `PROC_CREANCEPC`, `PROC_DASBEN`, `PROC_DBE_INJ`, `PROC_DEPPCM`, `PROC_EDCHQEMIS`, `PROC_EDNOTIF`, `PROC_EDT_DIFF`, `PROC_EXPERTERB`, `PROC_EXPERTTRANSFERT`, `PROC_INTEGCREANCE`, `PROC_JTVA`, `PROC_LCGROUPEES`, `PROC_PASSAGE_COMPTA`, `PROC_PCORDTRESOR`, `PROC_RECAPPCPYEUR`, `PROC_REQUETES`, `PROC_SDEMATJUD`, `PROC_TRANSDOC`.

## Durée d'un passage

Poste de Raphaël Vilain, mesurée le 22/12/2026.

| Commande | Durée |
|---|---|
| `.\tests.ps1 Temoins`, témoins du jour déjà là | 3 minutes : construction 15 s, bases 5 à 17 s, 1 984 appels en 113 à 170 s |
| `.\tests.ps1 Temoins`, premier banc du jour | 7 minutes : les deux passages du code de référence d'abord (4 min 45) |
| `figer`, une fois par poste | 36 minutes, dont 27 de lecture de RIG_DEV ; 1,9 Go gardés sur le SQL Server du poste |

Une seule lecture prend 38 s : `PROC_TROPPERCU`, « Toute la base ». Deux lots qui vérifient en même temps se partagent les témoins du
jour : le second attend ceux du premier.

## Changer le code de référence

`dotnet run --project Outils\Temoins\RigV3.Temoins.csproj -- enregistrer --commit <commit>` réécrit `reference.json` et `routes.tsv`. À faire
seulement quand :

- l'outil ne se construit plus sur l'ancienne référence (l'interface d'import ou du serveur a changé) ;
- une évolution des écrans, étrangère au changement de base, change trop de réponses pour être inscrite.

Toujours vers un commit où le banc **était vert** contre l'ancienne référence : une régression présente dans la nouvelle référence ne se
verrait plus jamais. Les écarts inscrits deviennent alors inutiles : le banc les fait retirer.

`figer` prépare toujours la base avec le code de référence, extrait du dépôt, même quand le dépôt n'a plus l'outil de préparation (lot 10).
Une base figée plus récente que la référence ne rejouerait ni les migrations ni l'import à vérifier.

## Limites

- **Une réponse vide ne prouve presque rien.** La base figée est une copie réduite de RIG_DEV (200 premières lignes par table, plus leurs
  parents) : 639 réponses sur 1984 sont vides, et 30 écrans générés sur 149 n'y ont aucune ligne. **Un lot qui touche un de ces écrans
  n'est pas prouvé par ce banc** : ce sont les lignes d'essai de `tests/EcransGeneresBaseCheck/Jeux` qui le couvrent, puis le lot 11 sur le vrai volume.
- Les **écritures** ne sont pas rejouées : bancs `EcransGeneresBaseCheck`, `EcransMainBaseCheck`, `ParcoursCompletCheck`.
- Les services de fond du serveur (automate, courriels, supervision) sont coupés pendant un passage : ils écriraient à leur heure.
- Un enregistrement ou un rejeu qui passe minuit s'arrête et demande d'être relancé.
- Les fichiers de `%LOCALAPPDATA%\RigV3\temoins` portent des noms de personnes : ils ne se copient ni dans le dépôt, ni dans un message. Le banc
  efface ceux de plus de sept jours. Refaire `figer` laisse les sauvegardes d'avant (`rigv3_temoins_<date>_*.bak`, dossier de données du SQL Server).
