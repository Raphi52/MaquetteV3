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
2. **Le code de référence** : le commit de `Outils/Temoins/reference.json` : `efa8090c`, le `main` du 22/12/2026 (lots 1 à 17 compris).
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
écarts des lots 16 et 17 sont entrés dans la référence, leurs lignes sont retirées (elles restent dans l'historique de ce fichier). Commande :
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
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.COMPTEUR_MAJ` | 49 | n'est plus dans le modèle neuf : compteur ou drapeau technique de RIG v2, qu'aucun champ de la fiche ne montre (la fiche a 523 champs, celui-ci n'en est pas) | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.ETAT_INFO` | 515 | n'est plus dans le modèle neuf : compteur ou drapeau technique de RIG v2, qu'aucun champ de la fiche ne montre (la fiche a 523 champs, celui-ci n'en est pas) | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.INSCRIT_REGISTRE_METIER` | 49 | n'est plus dans le modèle neuf : compteur ou drapeau technique de RIG v2, qu'aucun champ de la fiche ne montre (la fiche a 523 champs, celui-ci n'en est pas) | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.NOINT` | 49 | n'est plus dans le modèle neuf : compteur ou drapeau technique de RIG v2, qu'aucun champ de la fiche ne montre (la fiche a 523 champs, celui-ci n'en est pas) | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.TOP_MODIFINT` | 49 | n'est plus dans le modèle neuf : compteur ou drapeau technique de RIG v2, qu'aucun champ de la fiche ne montre (la fiche a 523 champs, celui-ci n'en est pas) | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.DPT_RM` | 49 | n'est plus dans le modèle neuf : compteur ou drapeau technique de RIG v2, qu'aucun champ de la fiche ne montre (la fiche a 523 champs, celui-ci n'en est pas) | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.BUG_RENVOI_EXPERIAN` | 49 | n'est plus dans le modèle neuf : compteur ou drapeau technique de RIG v2, qu'aucun champ de la fiche ne montre (la fiche a 523 champs, celui-ci n'en est pas) | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.DATE_DEBUT` | 49 | n'est plus sur le dossier : copie de la date de début de l'établissement, qu'aucun champ de la fiche ne montre | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.OBS_CLOTURE` | 116 | n'est plus sur l'exercice : vide sur les 648 368 exercices de RIG_DEV, et aucun champ de la fiche ne la montre | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.ETAT_VAX` | 49 | n'est plus sur le dossier : état d'un envoi à un partenaire, qu'aucun champ de la fiche ne montre ; les envois auront leur table (lot 24) | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.ETAT_INFOG_ANT` | 49 | n'est plus sur le dossier : état d'un envoi à un partenaire, qu'aucun champ de la fiche ne montre ; les envois auront leur table (lot 24) | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.INPI_ETAT` | 49 | n'est plus sur le dossier : état d'un envoi à un partenaire, qu'aucun champ de la fiche ne montre ; les envois auront leur table (lot 24) | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.INPI_IO_DATE_ENVOI` | 49 | n'est plus sur le dossier : état d'un envoi à un partenaire, qu'aucun champ de la fiche ne montre ; les envois auront leur table (lot 24) | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.NUM_INFOGREFFE` | 155 | n'est plus sur le dossier : état d'un envoi à un partenaire, qu'aucun champ de la fiche ne montre ; les envois auront leur table (lot 24) | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.ARTICLE60_DATE_ENVOI` | 155 | n'est plus sur le dossier : état d'un envoi à un partenaire, qu'aucun champ de la fiche ne montre ; les envois auront leur table (lot 24) | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[]` | 728 | le texte d'une mention est sur la ligne de la mention (rcs.Mention) : sa ligne porte le numéro de la mention, plus celui du texte (155 anciens numéros, 155 nouveaux) ; même texte, même ordre ; de même (lot 26) pour un capital, un dirigeant ou les modalités d'un bénéficiaire, dont RIG v2 numérotait la deuxième ligne à part : mêmes noms, mêmes valeurs, même ordre | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `circuit.modifiables[]` | 1630 | la même chose : la liste des champs corrigeables nomme le texte par le numéro de sa mention ; de même (lot 26) pour ces deuxièmes lignes. « Personne physique » d'un dirigeant ne se corrige plus : c'est la nature de sa personne (32 champs) | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `(ordre) circuit.modifiables[]` | 34 | la liste des champs corrigeables suit l'ordre des colonnes de la table neuve ; mêmes champs, l'écran ne s'en sert que pour savoir si un champ y est | lot 18 |
| POST /ecrans-main/{greffe}/actes | * | `(ordre) categories[]` | 15 | le libellé est passé de varchar à nvarchar (rcs.CategorieDepot) : SQL Server range autrement les libellés à tiret ou apostrophe ; mêmes catégories | lot 18 |
| GET /ecrans-generes/{greffe}/PROC_RCS_RAPP/lignes | * | `lignes[]` | 6 | deux fiches ENTREPRISE au même SIREN et au même nom sont une seule personne (lot 17) : l'écran ne les propose plus à rapprocher, il montre leurs dossiers et ce qui les cite ensemble, sous le nom courant | lot 18 |
| GET /ecrans-generes/{greffe}/PROC_RCS_RAPP/lignes | * | `lignes[].precisions` | 7 | deux fiches ENTREPRISE au même SIREN et au même nom sont une seule personne (lot 17) : l'écran ne les propose plus à rapprocher, il montre leurs dossiers et ce qui les cite ensemble, sous le nom courant | lot 18 |
| GET /ecrans-generes/{greffe}/PROC_RCS_RAPP/lignes | * | `lignes[].etat` | 6 | deux fiches ENTREPRISE au même SIREN et au même nom sont une seule personne (lot 17) : l'écran ne les propose plus à rapprocher, il montre leurs dossiers et ce qui les cite ensemble, sous le nom courant | lot 18 |
| GET /ecrans-generes/{greffe}/PROC_RCS_RAPP/lignes | * | `(ordre) lignes[]` | 1 | deux fiches ENTREPRISE au même SIREN et au même nom sont une seule personne (lot 17) : l'écran ne les propose plus à rapprocher, il montre leurs dossiers et ce qui les cite ensemble, sous le nom courant | lot 18 |
| GET /ecrans-generes/{greffe}/PROC_RCS_RAPP/lignes | * | `total` | 1 | deux fiches ENTREPRISE au même SIREN et au même nom sont une seule personne (lot 17) : l'écran ne les propose plus à rapprocher, il montre leurs dossiers et ce qui les cite ensemble, sous le nom courant | lot 18 |
| GET /ecrans-generes/{greffe}/PROC_RCS_RAPP/fiches/{id} | * | `sections[].champs[].lignes[][]` | 14 | deux fiches ENTREPRISE au même SIREN et au même nom sont une seule personne (lot 17) : l'écran ne les propose plus à rapprocher, il montre leurs dossiers et ce qui les cite ensemble, sous le nom courant | lot 18 |
| GET /ecrans-generes/{greffe}/PROC_RCS_RAPP/fiches/{id} | * | `sections[].champs[].lignes[]` | 4 | deux fiches ENTREPRISE au même SIREN et au même nom sont une seule personne (lot 17) : l'écran ne les propose plus à rapprocher, il montre leurs dossiers et ce qui les cite ensemble, sous le nom courant | lot 18 |
| GET /ecrans-generes/{greffe}/PROC_RCS_RAPP/fiches/{id} | * | `(ordre) sections[].champs[].lignes[][]` | 2 | deux fiches ENTREPRISE au même SIREN et au même nom sont une seule personne (lot 17) : l'écran ne les propose plus à rapprocher, il montre leurs dossiers et ce qui les cite ensemble, sous le nom courant | lot 18 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.ANNEE_CLOTURE_STATUT` | 9 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.ARROND_SITMAT` | 1 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.BODACC_OUI_X` | 9 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.CAPITAL_DIRECT` | 5 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.CAPITAL_INDIRECT` | 5 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.CARTE_SEJOUR` | 2 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.CODEINSEE_NAISSANCE` | 16 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.CODE_GREFFE` | 81 | le greffe d'une société dirigeante, sur la ligne « Dirigeants » de la fiche, est celui de sa ligne personne morale, que le Kbis imprime. RIG v2 y laissait vide, ou le greffe du dossier (751 cas contraires sur 36 100) | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.CODE_SITUATION` | 2 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.DATE_AGREMENT` | 9 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.DATE_PIECE_IDENT` | 2 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.DENOMINATION` | 16 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.DPT_DOM_ANC` | 2 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.DROITVOTE_DIRECT` | 5 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.DROITVOTE_INDIRECT` | 5 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.ENG_SEUL_STE_NON` | 192 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.ENG_SEUL_STE_OUI` | 192 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.EXODETTE` | 192 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.FORME_JURIDIQUE_UTI_2` | 9 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.FUSION_AUGM_CAP` | 9 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.FUSION_SCISSION_CFE` | 9 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.INSAI_AUTRES_BIENS_LIEU` | 2 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.NATIONALITE_2` | 2 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.NOM_USAGE_ANC` | 2 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.NUM_PIECE_IDENT` | 2 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.NUM_SIREN` | 47 | le SIREN d'une société dirigeante se lit aussi sur la ligne « Dirigeants » de la fiche : celui de sa ligne personne morale, que le Kbis imprime. RIG v2 ne l'y recopiait qu'une fois sur dix (4 103 sur 35 663) | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.ORIGINE` | 16 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.PAS_SUR_MINITEL` | 236 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.PATRONYME_ANC` | 2 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.PMTXT` | 5 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.POUVOIRAUTRETXT` | 5 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.PRENOMS_ETAT_CIVIL_ANC` | 2 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.PSEUDONYME` | 16 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.PSEUDONYME_ANC` | 2 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.SIEGE` | 21 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.TEXTE_FORME_JURIDIQUE` | 9 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.TYPE_BEN_MODAL_CTRL` | 5 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/dossiers/{numero}/informations | * | `informations.blocs[].lignes[].valeurs.TYPE_PIECE_IDENT` | 2 | n'est plus dans le modèle neuf : une colonne de RIG v2 qu'aucun champ de la fiche ne montre (saisie, dette, Minitel, ancienne case ou colonne jamais remplie) ; les champs montrés sont les mêmes | lot 26 |
| GET /ecrans-main/{greffe}/affaires/{numero} | * | `affaire.editions` | 47 | champ neuf : les courriers et les éditions d'une procédure sont dans son dossier (commit af6a3323, conv-3072), sans rien changer aux autres | lot 26 |
| GET /socle/greffes/{greffe}/modeles-courriers | * | `[].entite` | 904 | champ neuf : un courrier créé dans l'application dit de quel genre de dossier il part (commit 198ff225, conv-3072) | lot 26 |
| GET /socle/greffes/{greffe}/modeles-courriers | * | `[].retire` | 904 | champ neuf : un courrier créé dans l'application peut être retiré (commit 198ff225, conv-3072) | lot 26 |
| GET /socle/greffes/{greffe}/modeles-courriers/modele | * | `versions[].auteur` | 2 | l'écran « Modèles de courriers » nomme l'auteur et le dossier d'essai autrement, et sait créer un courrier (commit 198ff225, conv-3072) | lot 26 |
| GET /socle/greffes/{greffe}/modeles-courriers/modele | * | `versions[].resume` | 2 | l'écran « Modèles de courriers » nomme l'auteur et le dossier d'essai autrement, et sait créer un courrier (commit 198ff225, conv-3072) | lot 26 |
| GET /socle/greffes/{greffe}/modeles-courriers/modele | * | `dossiers[].edition` | 20 | l'écran « Modèles de courriers » nomme l'auteur et le dossier d'essai autrement, et sait créer un courrier (commit 198ff225, conv-3072) | lot 26 |
| GET /socle/greffes/{greffe}/modeles-courriers/modele | * | `dossiers[].cle` | 20 | l'écran « Modèles de courriers » nomme l'auteur et le dossier d'essai autrement, et sait créer un courrier (commit 198ff225, conv-3072) | lot 26 |
| GET /socle/greffes/{greffe}/modeles-courriers/modele | * | `entite` | 2 | l'écran « Modèles de courriers » nomme l'auteur et le dossier d'essai autrement, et sait créer un courrier (commit 198ff225, conv-3072) | lot 26 |
| GET /socle/greffes/{greffe}/modeles-courriers/modele | * | `retire` | 2 | l'écran « Modèles de courriers » nomme l'auteur et le dossier d'essai autrement, et sait créer un courrier (commit 198ff225, conv-3072) | lot 26 |
| GET /ecrans-generes/{greffe}/PROC_CHM/fiches/{id} | * | `sections[].champs[]` | 12 | champ neuf : « Greffier de la décision » (lot 2 du plan-9ec7f16d, commit 5c403ebc) | lot 26 |
| GET /ecrans-generes/{greffe}/PROC_IMMAT/lignes | * | `lignes[]` | 112 | les reprises REPRIPP et REPRIPM2, A1_C, B1_C, D1 et IAC sont sur cet écran : il rend plus de sortes de demandes, donc d'autres lignes et d'autres étapes (lot 3 du plan-9ec7f16d, commits f2fddf42 et 7c719a71) | lot 26 |
| GET /ecrans-generes/{greffe}/PROC_IMMAT/lignes | * | `total` | 1 | les reprises REPRIPP et REPRIPM2, A1_C, B1_C, D1 et IAC sont sur cet écran : il rend plus de sortes de demandes, donc d'autres lignes et d'autres étapes (lot 3 du plan-9ec7f16d, commits f2fddf42 et 7c719a71) | lot 26 |
| GET /ecrans-generes/{greffe}/PROC_IMMATPP/lignes | * | `(ordre) lignes[].faites[]` | 34 | les reprises REPRIPP et REPRIPM2, A1_C, B1_C, D1 et IAC sont sur cet écran : il rend plus de sortes de demandes, donc d'autres lignes et d'autres étapes (lot 3 du plan-9ec7f16d, commits f2fddf42 et 7c719a71) | lot 26 |
| GET /ecrans-generes/{greffe}/PROC_IMMATPP/lignes | * | `lignes[]` | 3 | les reprises REPRIPP et REPRIPM2, A1_C, B1_C, D1 et IAC sont sur cet écran : il rend plus de sortes de demandes, donc d'autres lignes et d'autres étapes (lot 3 du plan-9ec7f16d, commits f2fddf42 et 7c719a71) | lot 26 |
| GET /ecrans-generes/{greffe}/PROC_IMMATPP/lignes | * | `lignes[].faites[]` | 36 | les reprises REPRIPP et REPRIPM2, A1_C, B1_C, D1 et IAC sont sur cet écran : il rend plus de sortes de demandes, donc d'autres lignes et d'autres étapes (lot 3 du plan-9ec7f16d, commits f2fddf42 et 7c719a71) | lot 26 |
| GET /ecrans-generes/{greffe}/PROC_IMMATPP/lignes | * | `total` | 1 | les reprises REPRIPP et REPRIPM2, A1_C, B1_C, D1 et IAC sont sur cet écran : il rend plus de sortes de demandes, donc d'autres lignes et d'autres étapes (lot 3 du plan-9ec7f16d, commits f2fddf42 et 7c719a71) | lot 26 |
| GET /ecrans-generes/{greffe}/PROC_MB1/lignes | * | `lignes[]` | 100 | la modification d'une société civile (MD1) est sur cet écran : d'autres lignes, et une étape de plus dans leur suite (lot 4 du plan-9ec7f16d, commit 15229e90) | lot 26 |
| GET /ecrans-generes/{greffe}/PROC_MB1/lignes | * | `lignes[].faites[]` | 148 | la modification d'une société civile (MD1) est sur cet écran : d'autres lignes, et une étape de plus dans leur suite (lot 4 du plan-9ec7f16d, commit 15229e90) | lot 26 |
| GET /ecrans-generes/{greffe}/PROC_MB1/lignes | * | `total` | 1 | la modification d'une société civile (MD1) est sur cet écran : d'autres lignes, et une étape de plus dans leur suite (lot 4 du plan-9ec7f16d, commit 15229e90) | lot 26 |
| GET /ecrans-generes/{greffe}/PROC_REPRIPM/lignes | * | `lignes[]` | 9 | les reprises REPRIPP et REPRIPM2, A1_C, B1_C, D1 et IAC sont sur cet écran : il rend plus de sortes de demandes, donc d'autres lignes et d'autres étapes (lot 3 du plan-9ec7f16d, commits f2fddf42 et 7c719a71) | lot 26 |
| GET /ecrans-generes/{greffe}/PROC_REPRIPM/lignes | * | `total` | 1 | les reprises REPRIPP et REPRIPM2, A1_C, B1_C, D1 et IAC sont sur cet écran : il rend plus de sortes de demandes, donc d'autres lignes et d'autres étapes (lot 3 du plan-9ec7f16d, commits f2fddf42 et 7c719a71) | lot 26 |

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
