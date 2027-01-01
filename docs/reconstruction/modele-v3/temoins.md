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
2. **Le code de référence** : le commit de `Outils/Temoins/reference.json` : `c414b3a1`, le `main` du 30/12/2026 d'avant le lot 21 (lot 30 compris).
3. **Les questions** : les routes publiées par le serveur, avec les clés de `Outils/Temoins/cles.json`.
4. **Le code d'ici**, celui qu'on vérifie. Ses migrations nouvelles et l'import de ses domaines nouveaux sont joués sur la base restaurée,
   puis son serveur démarre sur un port libre et reçoit les mêmes questions, dans le même ordre.

**Pourquoi les témoins se refont chaque jour.** Beaucoup de lectures dépendent de la date (retards, « depuis neuf mois », audiences à
venir) : une réponse gardée hier est fausse aujourd'hui sans que rien n'ait changé. Le premier banc du jour rejoue donc le code de
référence, seul, avant de vérifier le tien. Il le joue **deux fois**, la seconde avec d'autres choix de SQL Server (un seul fil, ancienne
estimation) : une liste sans ordre garanti change alors d'ordre et se voit. Toute valeur instable que `cles.json` ne nomme pas arrête
l'enregistrement. Une route qui dépasse le délai SQL (120 s) sous l'ancienne estimation est redemandée avec l'estimation normale, toujours
sur un seul fil, et nommée dans le journal ; un second échec reste une différence.

**Quand la référence avance.** Un autre plan ajoute ses écrans dans `main` : ses réponses changent exprès, et tout banc les voit en rouge. Le lot 18 a
ainsi avancé la référence de `93396e37` à `efa8090c`, après la réunion de 107 commits (`82c57665`) ; avant elle, ce lot était vert face à l'ancienne. Les
écarts des lots 16 et 17 sont entrés dans la référence, leurs lignes sont retirées (elles restent dans l'historique de ce fichier). Le lot 26 l'a
portée à `bdf369fd`, le `main` d'avant lui, et a retiré 41 lignes de même. Le lot 28, à `eff0f585`, a retiré les 82 lignes devenues la référence : un champ « choix » ajouté par un
autre plan à chaque ligne des écrans générés faisait 30 000 écarts d'un coup. Le lot 21, à `c414b3a1`, a retiré les 28 lignes devenues la référence :
la saisie de l'endettement, réunie le 30/12/2026, ajoute deux champs (« gestesInactifs », « numeroDeLaPage ») à chaque écran généré. Commande :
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
| GET /ecrans-main/{greffe}/audiences | * | `(ordre) classements[]` | 1 | les classements d'audience sont triés par libellé dans une table au format Unicode (pcol.TypeClassement) : tirets et apostrophes s'y rangent autrement ; ce sont les mêmes classements | lot 21 |
| GET /ecrans-main/{greffe}/audiences | * | `(ordre) options[]` | 1 | les classements d'audience sont triés par libellé dans une table au format Unicode (pcol.TypeClassement) : tirets et apostrophes s'y rangent autrement ; ce sont les mêmes classements | lot 21 |
| GET /ecrans-main/{greffe}/coffre-fort | * | `(ordre) lignes[]` | 1 | l'historique se lit du plus récent au plus ancien : au-delà du plafond, l'ancien ordre cachait les dépôts du jour | lot 20 du plan-30d57fd7 |
| GET /ecrans-main/{greffe}/coffre-fort | * | `lignes[].coffre` | 500 | le nom du coffre du destinataire, champ neuf | lot 20 du plan-30d57fd7 |
| GET /ecrans-main/{greffe}/coffre-fort | * | `lignes[].envois` | 500 | les envois de la V3 (base commune), champ neuf | lot 20 du plan-30d57fd7 |
| GET /ecrans-main/{greffe}/coffre-fort | * | `lignes[].nomDestinataire` | 20 | le nom d'une institution (procureur, trésor), vide avant | lot 20 du plan-30d57fd7 |
| GET /ecrans-main/{greffe}/redaction | * | `lignes[].imprimable` | 500 | l'impression légale est possible, champ neuf | lot 20 du plan-30d57fd7 |
| GET /ecrans-main/{greffe}/redaction | * | `lignes[].remettable` | 500 | une expédition ou une copie est possible, champ neuf | lot 20 du plan-30d57fd7 |
| GET /ecrans-main/{greffe}/redaction | * | `lignes[].signee` | 500 | une grosse est possible, champ neuf | lot 20 du plan-30d57fd7 |
| GET /socle/supervision/etat | * | `planifies[]` | 4 | traitements neufs : coffre-fort et indicateurs Infogreffe (lot 20), notification BRIS et hypothèques maritimes, sans rapport avec la base | lot 20 du plan-30d57fd7, commits ba9da6ed et 1cd72a79 |
| GET /ecrans-main/{greffe}/redaction/listes | * | `(ordre) [].valeurs[]` | 1 | les huit sens d'une décision sont triés par code dans une table au format Unicode (pcol.SensDecision) : le tiret de « AC-DI » s'y range autrement ; ce sont les mêmes codes | lot 31 |
| GET /socle/greffes/{greffe}/accueil/chiffres | * | `plusAnciennes[].nom` | 2 | le nom d'une demande d'inscription dit le type en clair (« Mention en marge ») au lieu de son code (« MMA », « INS_GD »), et les libellés des types ont été repris ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| POST /ecrans-main/{greffe}/arrivees | * | `lignes[].nomDemande` | 24 | le nom d'une demande d'inscription dit le type en clair (« Mention en marge ») au lieu de son code (« MMA », « INS_GD »), et les libellés des types ont été repris ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| POST /ecrans-main/{greffe}/demandes | * | `lignes[].nom` | 4 | le nom d'une demande d'inscription dit le type en clair (« Mention en marge ») au lieu de son code (« MMA », « INS_GD »), et les libellés des types ont été repris ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_CREANREP/fiches/{id} | * | `sections[].champs[].lignes[][]` | 12 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_INS_M/lignes | * | `lignes[].precisions` | 50 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_INS_M/lignes | * | `lignes[].valeurs[]` | 50 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_INS_M/lignes | * | `lignes[].filtres.Nature` | 50 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_INS_M/fiches/{id} | * | `sections[].champs[].lignes[][]` | 20 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_MMA/lignes | * | `lignes[].precisions` | 144 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_MMA/lignes | * | `lignes[].valeurs[]` | 144 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_MMA/lignes | * | `lignes[].filtres.Type` | 144 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_MMA/fiches/{id} | * | `precisions` | 8 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_MMA/fiches/{id} | * | `sections[].champs[].lignes[][]` | 1 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_RADINS/lignes | * | `lignes[].precisions` | 135 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_RADINS/lignes | * | `lignes[].valeurs[]` | 135 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_RADINS/lignes | * | `lignes[].filtres.Type` | 135 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_RADINS/fiches/{id} | * | `precisions` | 9 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_RECHERCHE_INSCRIPTIONS/lignes | * | `lignes[].valeurs[]` | 150 | la recherche montre les types repris, le montant en « € », « Non renseigné », et les plus récentes en tête ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_RECHERCHE_INSCRIPTIONS/lignes | * | `(ordre) lignes[].valeurs[]` | 56 | la recherche montre les types repris, le montant en « € », « Non renseigné », et les plus récentes en tête ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_RECHERCHE_INSCRIPTIONS/lignes | * | `lignes[].precisions` | 94 | la recherche montre les types repris, le montant en « € », « Non renseigné », et les plus récentes en tête ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_RECHERCHE_INSCRIPTIONS/fiches/{id} | * | `sections[].champs[].valeur` | 18 | la recherche montre les types repris, le montant en « € », « Non renseigné », et les plus récentes en tête ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_RECHERCHE_INSCRIPTIONS/fiches/{id} | * | `nom` | 7 | la recherche montre les types repris, le montant en « € », « Non renseigné », et les plus récentes en tête ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_REN/lignes | * | `lignes[].precisions` | 129 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_REN/lignes | * | `lignes[].valeurs[]` | 129 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_REN/lignes | * | `lignes[].filtres.Type` | 129 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_REN/fiches/{id} | * | `sections[].champs[].valeur` | 9 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_REN/fiches/{id} | * | `precisions` | 11 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_REN/fiches/{id} | * | `effet` | 9 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_REN/fiches/{id} | * | `sections[]` | 2 | la fiche dit la nouvelle inscription avant l'action, section neuve ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_RENTP/lignes | * | `lignes[].valeurs[]` | 7 | la liste montre ses colonnes (numéro, type, débiteur, créancier, montant, dates), neuves ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_RENTP/fiches/{id} | * | `sections[].champs[].lignes[][]` | 1 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_STATNANTI/lignes | * | `lignes[].nom` | 11 | les libellés des types d'inscription et l'écriture « 100 % » ont été repris pour les écrans d'endettement ; la liste, triée par libellé, suit ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_STATNANTI/lignes | * | `lignes[].valeurs[]` | 12 | les libellés des types d'inscription et l'écriture « 100 % » ont été repris pour les écrans d'endettement ; la liste, triée par libellé, suit ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_STATNANTI/lignes | * | `(ordre) lignes[]` | 2 | les libellés des types d'inscription et l'écriture « 100 % » ont été repris pour les écrans d'endettement ; la liste, triée par libellé, suit ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_TRA_INS/lignes | * | `lignes[].precisions` | 13 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_TRA_INS/lignes | * | `lignes[].valeurs[]` | 112 | la liste montre ses colonnes (numéro, type, débiteur, créancier, montant, dates), neuves ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_TRA_INS/fiches/{id} | * | `sections[].champs[].lignes[][]` | 1 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_VDOSSIER/fiches/{id} | * | `sections[].champs[].lignes[][]` | 8 | la nature d'une inscription se lit en clair (« Location ») au lieu de son code ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_XINS/lignes | * | `lignes[].precisions` | 147 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_XINS/lignes | * | `lignes[].valeurs[]` | 147 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_XINS/lignes | * | `lignes[].filtres.Type` | 147 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_XINS/fiches/{id} | * | `precisions` | 7 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_XXINS/lignes | * | `lignes[].valeurs[]` | 133 | la liste montre ses colonnes (numéro, type, débiteur, créancier, montant, dates), neuves ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_XXINS/lignes | * | `lignes[].precisions` | 15 | les libellés des types d'inscription ont été repris (« Crédit-bail », « Privilège du Trésor », « Nantissement de fonds de commerce ») ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-generes/{greffe}/PROC_XXINS/fiches/{id} | * | `sections[].champs[].lignes[][]` | 6 | le nom d'une demande d'inscription dit le type en clair (« Mention en marge ») au lieu de son code (« MMA », « INS_GD »), et les libellés des types ont été repris ; sans rapport avec la base | plan-502d009e, lots 9 et 10, commits fe44b336 et b1800062 |
| GET /ecrans-main/{greffe}/clients | * | `(ordre) lignes[]` | 1 | le nom des clients est au format Unicode (rcs.Identite) : tirets et apostrophes s'y rangent autrement ; ce sont les mêmes clients | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_ARTEDITTARIF/lignes | * | `lignes[]` | 24 | les codes d'articles sont dans une table au format Unicode (fac.Article) : le tiret s'y range autrement (« 161 » avant « 16-64 ») ; ce sont les mêmes articles, le plafond de 200 lignes en montre d'autres | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_ARTEDITTARIF/lignes | * | `(ordre) lignes[]` | 1 | les codes d'articles sont dans une table au format Unicode (fac.Article) : le tiret s'y range autrement ; ce sont les mêmes articles | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_ARTICLE/lignes | * | `lignes[]` | 20 | les codes d'articles sont dans une table au format Unicode (fac.Article) : le tiret s'y range autrement (« 161 » avant « 16-64 ») ; ce sont les mêmes articles, le plafond de 200 lignes en montre d'autres | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_ARTICLE/lignes | * | `(ordre) lignes[]` | 4 | les codes d'articles sont dans une table au format Unicode (fac.Article) : le tiret s'y range autrement ; ce sont les mêmes articles | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_CLIDIVERS/lignes | * | `(ordre) lignes[]` | 1 | le nom des clients est au format Unicode (rcs.Identite) : tirets et apostrophes s'y rangent autrement ; ce sont les mêmes clients | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_CLIDIVSTATS/lignes | * | `(ordre) lignes[]` | 1 | le nom des clients est au format Unicode (rcs.Identite) : tirets et apostrophes s'y rangent autrement ; ce sont les mêmes clients | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_CLIETIQUETTE/lignes | * | `(ordre) lignes[]` | 2 | le nom des clients est au format Unicode (rcs.Identite) : tirets et apostrophes s'y rangent autrement ; ce sont les mêmes clients | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_GESTBANQEXP/lignes | * | `lignes[]` | 40 | les banques d'expertise et celles du greffe sont dans une seule table (fac.Banque) : une banque d'expertise a un numéro neuf, son ancien numéro est dans IdV2 ; ce sont les mêmes douze banques | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_GESTBANQEXP/lignes | * | `lignes[].nom` | 12 | les banques d'expertise et celles du greffe sont dans une seule table (fac.Banque) : une banque d'expertise a un numéro neuf, son ancien numéro est dans IdV2 ; ce sont les mêmes douze banques | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_GESTBANQEXP/lignes | * | `lignes[].precisions` | 12 | les banques d'expertise et celles du greffe sont dans une seule table (fac.Banque) : une banque d'expertise a un numéro neuf, son ancien numéro est dans IdV2 ; ce sont les mêmes douze banques | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_GESTBANQEXP/lignes | * | `lignes[].valeurs[]` | 38 | les banques d'expertise et celles du greffe sont dans une seule table (fac.Banque) : une banque d'expertise a un numéro neuf, son ancien numéro est dans IdV2 ; ce sont les mêmes douze banques | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_GESTBANQEXP/lignes | * | `lignes[].etat` | 2 | les banques d'expertise et celles du greffe sont dans une seule table (fac.Banque) : une banque d'expertise a un numéro neuf, son ancien numéro est dans IdV2 ; ce sont les mêmes douze banques | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_GESTBANQEXP/lignes | * | `(ordre) lignes[].valeurs[]` | 3 | les banques d'expertise et celles du greffe sont dans une seule table (fac.Banque) : une banque d'expertise a un numéro neuf, son ancien numéro est dans IdV2 ; ce sont les mêmes douze banques | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_GESTBANQEXP/lignes | * | `(ordre) lignes[]` | 1 | les banques d'expertise et celles du greffe sont dans une seule table (fac.Banque) : une banque d'expertise a un numéro neuf, son ancien numéro est dans IdV2 ; ce sont les mêmes douze banques | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_GESTBANQEXP/fiches/{id} | * | `nom` | 6 | les banques d'expertise et celles du greffe sont dans une seule table (fac.Banque) : une banque d'expertise a un numéro neuf, son ancien numéro est dans IdV2 ; ce sont les mêmes douze banques | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_GESTBANQEXP/fiches/{id} | * | `sections[].champs[].valeur` | 26 | les banques d'expertise et celles du greffe sont dans une seule table (fac.Banque) : une banque d'expertise a un numéro neuf, son ancien numéro est dans IdV2 ; ce sont les mêmes douze banques | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_GESTBANQEXP/fiches/{id} | * | `(statut)` | 6 | les banques d'expertise et celles du greffe sont dans une seule table (fac.Banque) : une banque d'expertise a un numéro neuf, son ancien numéro est dans IdV2 ; ce sont les mêmes douze banques | lot 23 |
| GET /editions/{greffe}/releve-compte-pc/{client:int} | * | `pdf[][]` | 8 | le relevé imprime l'adresse telle qu'elle est écrite sur la fiche du client (facturation.md, décision 3), au lieu de l'adresse de base liée : même voie, casse ou abréviation différente (« 28 R de Belledonne » pour « 28 R DE BELLEDONNE ») | lot 23 |
| GET /ecrans-generes/{greffe}/PROC_ENCPERDUS/lignes | * | `lignes[].precisions` | 464 | la base figée n'a pas l'affaire de ces chèques (copie réduite) ; fac.EncaissementRejete ne garde pas un numéro d'affaire qui ne mène à rien. Dans RIG_DEV, 2 chèques perdus sur 2 772 sont dans ce cas | lot 7 |
| GET /ecrans-generes/{greffe}/PROC_ENCPERDUS/lignes | * | `lignes[].groupe` | 464 | la base figée n'a pas l'affaire de ces chèques (copie réduite) ; fac.EncaissementRejete ne garde pas un numéro d'affaire qui ne mène à rien. Dans RIG_DEV, 2 chèques perdus sur 2 772 sont dans ce cas | lot 7 |
| GET /ecrans-generes/{greffe}/PROC_ENCPERDUS/lignes | * | `lignes[].etat` | 464 | la base figée n'a pas l'affaire de ces chèques (copie réduite) ; fac.EncaissementRejete ne garde pas un numéro d'affaire qui ne mène à rien. Dans RIG_DEV, 2 chèques perdus sur 2 772 sont dans ce cas | lot 7 |
| GET /ecrans-generes/{greffe}/PROC_ENCPERDUS/lignes | * | `lignes[].valeurs[]` | 464 | la base figée n'a pas l'affaire de ces chèques (copie réduite) ; fac.EncaissementRejete ne garde pas un numéro d'affaire qui ne mène à rien. Dans RIG_DEV, 2 chèques perdus sur 2 772 sont dans ce cas | lot 7 |
| GET /ecrans-generes/{greffe}/PROC_ENCPERDUS/fiches/{id} | * | `sections[].champs[].valeur` | 12 | la base figée n'a pas l'affaire de ces chèques (copie réduite) ; fac.EncaissementRejete ne garde pas un numéro d'affaire qui ne mène à rien. Dans RIG_DEV, 2 chèques perdus sur 2 772 sont dans ce cas | lot 7 |
| GET /ecrans-generes/{greffe}/PROC_ENCPERDUS/fiches/{id} | * | `sections[].champs[].modifiable` | 12 | la base figée n'a pas l'affaire de ces chèques (copie réduite) ; fac.EncaissementRejete ne garde pas un numéro d'affaire qui ne mène à rien. Dans RIG_DEV, 2 chèques perdus sur 2 772 sont dans ce cas | lot 7 |
| GET /ecrans-generes/{greffe}/PROC_REJET/lignes | * | `lignes[]` | 222 | les chèques reçus rejetés et les lettres-chèques perdues sont dans une seule table (fac.EncaissementRejete) : un chèque rejeté a un numéro neuf, son ancien numéro est dans IdV2 ; ce sont les mêmes chèques | lot 7 |
| GET /ecrans-generes/{greffe}/PROC_REJET/fiches/{id} | * | `(statut)` | 8 | les chèques reçus rejetés et les lettres-chèques perdues sont dans une seule table (fac.EncaissementRejete) : un chèque rejeté a un numéro neuf, son ancien numéro est dans IdV2 ; ce sont les mêmes chèques | lot 7 |
| GET /socle/greffes/{greffe}/lettres-a-facturer | * | `[]` | 160 | la base figée n'a pas la facture de ces réclamations (copie réduite) : JeuFige.cs retire le lien, elles passent donc « à facturer ». Dans RIG_DEV, toutes ont leur facture | lot 7 |
| GET /ecrans-main/{greffe}/depots-jud | * | `lignes[].aFacturer` | 1 | la base figée n'a pas le client de la facture 26-014816 (copie réduite) : JeuFige.cs lui pose une fiche vide, l'instance a donc un client facturé, comme dans RIG_DEV | lot 7 |
| GET /socle/greffes/{greffe}/courriels | * | `[].suivi` | 43 | le suivi d'un courriel déjà envoyé porte le numéro de sa ligne dans soc.CourrielEnvoye, neuf à l'import (l'ancien numéro reste dans IdV2) ; ce sont les mêmes courriels | lot 34 |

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
