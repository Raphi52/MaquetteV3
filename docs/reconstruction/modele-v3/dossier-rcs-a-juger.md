# Un dossier RCS entier, à juger : HYDROKARST, 1977B00240

Lot 28 du plan « RIG V3 : modèle de données neuf, import à sens unique, plus rien de la V2 » (`plan-ed72ac5b`, fil `conv-3180`), 25/12/2026.

C'est la première tranche complète : la société, ses dirigeants, ses établissements, ses dépôts, ses mentions, ses sûretés, son Kbis et son état d'endettement se lisent **dans les tables neuves de la V3**.
À gauche, RIG v2 (le vrai programme, base `RIG_DEV`) ; à droite, la V3 du jour. Les personnes physiques sont masquées : ce dépôt est public.

**Pour l'ouvrir vous-même** : `.\dev.ps1`, puis chercher `1977B00240` sur l'accueil. Ses inscriptions 2014N001082 et 2004O000252 sont celles montrées plus bas.

## En bref

| | Résultat |
|---|---|
| Kbis (4 pages) | Mêmes mots, mêmes pages. Seuls changent le nom et l'adresse du greffe : le poste RIG v2 de développement s'appelle « Ville Amitel Dev » |
| État d'endettement (13 pages, 51 inscriptions) | Mêmes mots (5 868), mêmes 3 images, même nombre de pages. Une ligne passe de la page 2 à la page 3 |
| Pièces du dossier | Les mêmes : 104 actes, 43 dépôts de comptes, 56 formalités, 158 inscriptions, 348 réquisitions |
| Ce qui manque encore à l'écran | Trois choses, **toutes déjà vraies avant ce chantier** : voir « À trancher » |

## 1. Société, dirigeants, établissements, mentions : le Kbis

RIG v2 montre ces informations par le Kbis. Les deux documents sont produits au même instant.

![Kbis, pages 1 et 2](dossier-rcs-a-juger/kbis-pages-1-2.png)

![Kbis, pages 3 et 4](dossier-rcs-a-juger/kbis-pages-3-4.png)

| Différence visible | Pourquoi |
|---|---|
| « Greffe … de Ville Amitel Dev » → « Greffe … de Grenoble », en tête, en pied et après le SIREN | Réglage du poste RIG v2 de développement (greffe 9995). Les Kbis que RIG v2 a imprimés sous le vrai greffe (3801) portent Grenoble, et `EditionsCheck` les compare déjà |
| L'adresse du greffe paraît sous son nom | Le greffe de développement de RIG v2 n'en a pas |
| Les longs textes ne sont plus alignés à droite, et quelques lignes se coupent un mot plus tôt ou plus tard | Mise en page de la V3, déjà ainsi avant ce chantier. Les pages commencent et finissent au même endroit |

Dans la V3, les mêmes informations se lisent aussi, et se demandent en modification, à côté du Kbis. RIG v2 n'a pas pu être photographié ici : son écran « Visualiser un dossier » reste vide sur ce poste
(`VK`, ancien écran VB6) ou n'est pas ouvert au compte (`VDOSSIER`).

![Informations du dossier dans la V3](dossier-rcs-a-juger/informations-v3.png)

## 2. Les pièces du dossier

![Les rubriques](dossier-rcs-a-juger/pieces.png)

Les deux programmes ne comptent pas la même chose, mais rangent les mêmes pièces :

| Rubrique | RIG v2 | V3 | Vérifié dans les deux arbres |
|---|---|---|---|
| Dépôts d'actes | 104 actes | 150 documents | 62 dépôts ; 104 actes, plus une pièce non diffusable et les éditions |
| Dépôts des comptes annuels | 43 dépôts | 184 documents | 43 dépôts |
| Formalités | 56 formalités | 415 documents | 56 formalités |
| Inscriptions privilèges | 158 inscriptions, chargées par 50 | 160 documents | 158 inscriptions |
| Réquisitions | 348 | 348 | 348 |
| « Divers » de RIG v2, « Pièces jointes » de la V3 | 91 éditions, 14 Kbis internes, 3 courriers, 1 pièce jointe | 108 documents | 91, 14 et 3. La pièce jointe (21/04/2020) n'est pas dans la copie de développement |

| Différence visible | Pourquoi |
|---|---|
| « Judiciaire » (les affaires où la société est demandeur ou défendeur) n'y est pas | **À trancher, n° 3** |
| « Signalements de divergences BE » n'y est pas | La V3 ne montre la rubrique que si elle contient quelque chose ; elle est vide aussi dans RIG v2 |
| « Divers » s'appelle « Pièces jointes » et vient en premier | Choix de la V3 |

### Dépôts d'actes

![Dépôts d'actes](dossier-rcs-a-juger/depots.png)

### Comptes annuels

![Dépôts des comptes annuels](dossier-rcs-a-juger/comptes.png)

### Formalités

![Formalités](dossier-rcs-a-juger/formalites.png)

### Réquisitions (les demandeurs sont masqués)

![Réquisitions](dossier-rcs-a-juger/requisitions.png)

### Divers

![Divers et pièces jointes](dossier-rcs-a-juger/divers.png)

| Différence visible | Pourquoi |
|---|---|
| La colonne « Informations » n'y est pas : l'objet du dépôt ou de la formalité (« Transfert d'un établissement, effet le 01/02/2025 »), « Dépôt des comptes consolidés », « Document non diffusable » en rouge, le demandeur d'une réquisition | **À trancher, n° 1** |
| Les documents sont dépliés d'emblée, avec leur nombre de pages, les éditions comprises | Choix de la V3 |
| Un titre long est coupé (« Bilans du dépôt n°B2025/015935 (date … ») | L'arbre est plus étroit. Le titre entier est le même |

## 3. Les sûretés

![Inscriptions privilèges](dossier-rcs-a-juger/suretes.png)

| Différence visible | Pourquoi |
|---|---|
| « 2026C000722 Crédit bail » → « Inscription n°2026C000722 » : le type n'y est pas | **À trancher, n° 1** |
| « Date de péremption : 17/03/2031 » ou « Date de radiation » n'y est pas | **À trancher, n° 1** |
| La formalité de chaque inscription est dépliée | Choix de la V3 |

### Une inscription en cours : le nantissement 2014N001082, avec sa mention

![Nantissement 2014N001082](dossier-rcs-a-juger/inscription-nantissement.png)

### Une inscription radiée : le nantissement d'outillage 2004O000252, deux mentions

![Nantissement 2004O000252](dossier-rcs-a-juger/inscription-outillage.png)

| Différence visible | Pourquoi |
|---|---|
| Identiques : numéro, type, dates d'inscription, d'effet, de péremption et de radiation, montant, nom du créancier, débiteurs, mention et son texte | |
| N'y sont pas : l'adresse et le numéro de répertoire du créancier, le domicile élu, le bien (type, description, adresse), l'acte (nature, date), le commentaire | **À trancher, n° 2**. Rien n'est perdu : ces informations sont dans la base neuve, et l'état d'endettement ci-dessous les imprime |
| « périmée le 08/12/2024 », « radiée le 21/10/2008 » en rouge | La V3 le dit en toutes lettres |
| Le créancier de 2004O000252 est derrière « Fiche +3 » | Le bandeau replie ce qui ne tient pas |

## 4. L'état d'endettement

L'état 4448435, demandé pour HYDROKARST. À gauche celui que RIG v2 a rangé, à droite celui que la V3 fabrique de sa base neuve : pages 1 et 2 sur 13.

![État d'endettement](dossier-rcs-a-juger/etat-endettement.png)

| Différence visible | Pourquoi |
|---|---|
| La dernière ligne de la page 2 (« Description : FACTURE NUMER… ») passe en page 3, et les sauts de page suivants bougent d'autant | Mise en page de Word : le texte, l'ordre et les 13 pages sont les mêmes |

## À trancher

Aucun de ces points ne vient du chantier : la V3 d'avant répondait déjà ainsi (réponses comparées avant et après, plus bas). Ils se voient en mettant les deux programmes côte à côte.

| N° | Ce que RIG v2 montre et pas la V3 | Ce que je propose |
|---|---|---|
| 1 | Dans l'arbre : l'objet d'un dépôt ou d'une formalité, « non diffusable », le type et la péremption d'une inscription | Les ajouter sous le titre, en petit |
| 2 | Sur la page d'une inscription : le bien, l'acte, le domicile élu, l'adresse du créancier, le commentaire | Une fiche au centre de la page, vide aujourd'hui |
| 3 | Dans le dossier : les affaires judiciaires de la société | Une rubrique « Judiciaire », un lien par affaire |

## Comment c'est prouvé

| Contrôle | Résultat |
|---|---|
| Kbis : `EditionsCheck --kbis-de=1977B00240;<PDF de RIG v2>;3801` | 4 pages des deux côtés ; tous les mots sont les mêmes, sauf le nom et l'adresse du greffe |
| État d'endettement : `EditionsCheck --inscriptions=LOT2_ETAT_END_RSM` | Code 0 : 1 900 champs et 5 868 mots identiques |
| Écrans avant et après le chantier : `.\tests.ps1 Temoins` | 2 214 réponses comparées ; 12 valeurs changent, le numéro interne d'une mention, jamais montré |

La V3 est photographiée sur une copie de développement à part, avec l'import de ce lot. RIG v2 garde une ligne par Kbis demandé : deux lignes sont donc nées dans `RIG_DEV` (`KBIS_XML` 1339213 et 1339214), sans
autre écriture.

### Deux défauts trouvés en préparant ce dossier, corrigés

Tous deux ne touchaient que les bases de développement complétées après leur premier import. Un import neuf n'a jamais été touché.

- **Le capital manquait au Kbis.** La société était déjà dans la V3 quand son capital est arrivé dans la copie, et l'import l'ignorait sans un mot. Il complète maintenant la ligne en place, sans toucher à ce
  qu'un agent a écrit.
- **Une mention et sa formalité auraient fait deux lignes**, une société dirigeante et sa fiche deux personnes, si la seconde arrivait après la première. La ligne en place devient maintenant celle qui arrive.

`ImportCheck` tient les deux (parties S et T).
