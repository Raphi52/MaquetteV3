# Répétition du jour J sans la base V2 — 19/12/2026

Lot 7 du plan-72560f4a « Finir la V3 pour couper la base V2 — première passe mesurée » (fil conv-2884). Le résumé et la liste de ce
qui casse sont dans `README.md` ; ici, le déroulé, les commandes et les chiffres lus.

## En bref

| Étape | Résultat lu |
|---|---|
| Transfert de la copie de dev | **fini** — 859 tables, dont **367 par une règle provisoire**, 980 510 lignes, 0 rejet, 304,6 s ; contrôle des deux bases : 283 341 lignes comparées, **0 écart, 0 lien orphelin, 0 ligne sans correspondance** |
| Feu vert du jour J (`RigV3.Repetition feu`) | **ROUGE, code 4** — 4 rouges, 3 tenus (liste plus bas) |
| Base V2 de la copie mise hors ligne | `ALTER DATABASE … SET OFFLINE`, état relu : `OFFLINE` |
| Serveur et app par `.\verifier-copie.ps1`, base V2 hors ligne | d'abord **refusés** (outil de dev, code 1) → corrigé → **démarrés**, code 0 ; 4 captures lues |
| Balayage des lectures du serveur (277 appels), avec puis sans la base V2 | **276 identiques**, **1 cassée** : la liste des scanners (500) → corrigée, banc `SansV2Check` rouge puis vert ; rejoué après correction : **277 identiques, 0 écart** |
| `tests/ParcoursCompletCheck` (`.\tests.ps1 ParcoursComplet`), base V2 hors ligne | **166 lignes vertes sur 193**, code 1 ; aucun des 27 rouges ne vient de la base V2 (détail plus bas) |
| Base V2 remise en ligne | `SET ONLINE`, état relu à 14:20 : les trois bases du jeu `ONLINE` ; même dossier relu à l'écran, identique |

## Où, et pourquoi pas le SQL partagé

Tout s'écrit sur un **SQL Server Docker à part**, créé pour ce lot : conteneur `rigv3-lot7-run0f01`, `127.0.0.1,14338` (SQL Server
2022, collation du serveur `French_CI_AS`, 4 Go, comme `docker-compose.yml`). Le SQL partagé du poste (`127.0.0.1,14330`, conteneur
`rigv3-sql`) n'est que **lu** (SELECT) : sa copie de dev `rigv3_rep_RIGDEV_20261201_195429` sert l'application de l'utilisateur et les
autres fils ; la mettre hors ligne les aurait coupés. Aucune écriture hors de ce poste ; RIG_DEV n'est pas lu.

Pour que `verifier-copie.ps1` et `donnees-dev.ps1` servent ce jeu sans toucher celui de l'utilisateur, ils lisent désormais
`RIGV3_DONNEES_DEV` (le fichier du jeu, défaut `%LOCALAPPDATA%\RigV3\donnees-dev.json`) avec `RIGV3_SQL` (son serveur).

## Le déroulé

1. **Conteneur** : `docker run -d --name rigv3-lot7-run0f01 -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e MSSQL_SA_PASSWORD=… -e
   MSSQL_COLLATION=French_CI_AS -e MSSQL_MEMORY_LIMIT_MB=4096 -p 127.0.0.1:14338:1433 mcr.microsoft.com/mssql/server:2022-latest`.
2. **Transfert de la copie de dev** (13:37 → 13:49), `RIGV3_SQL` = le conteneur :
   `dotnet run --project Outils\Repetition\RigV3.Repetition.csproj -- donnees-dev --source "Server=127.0.0.1,14330;Database=rigv3_rep_RIGDEV_20261201_195429;…"
   --max-lignes 100000000 --fichier %TEMP%\lot7\donnees-dev.json --rapport %TEMP%\lot7\rapports`. Le même chemin que `donnees-dev.ps1`,
   avec pour source la copie de dev : **copie** 405,5 s, 860 tables, 0 anomalie, clone exact (0 ligne ajoutée par la fermeture et
   l'élargissement) ; **transfert** dans une base V3 neuve avec les règles du jour (lots 5 et 6 compris) : 304,6 s, 859 tables,
   367 provisoires, 0 rejet ; **contrôle** 26,0 s, 0 écart ; base commune et catalogue ; agent ADMINSINTES. Rapport :
   `%TEMP%\lot7\rapports\repetition-20261219-133703.md` (hors dépôt).
3. **Feu vert** : `RigV3.Repetition feu --rapports %TEMP%\lot7\rapports` → code 4 :
   - ROUGE : 1 base répétée jusqu'au bout sur 40 attendues ;
   - ROUGE : copie réduite (la durée mesurée n'est pas celle d'une base entière) — c'est la copie de dev, réduite à 200 lignes par
     table et leurs liens ; le feu la reconnaît ici parce que `--max-lignes` est posé (le défaut « `--copie` ne dit pas qu'elle est
     réduite », relevé par le lot 5, reste) ;
   - ROUGE : 367 tables transférées par une règle provisoire, sans règle de reprise écrite ;
   - ROUGE : retard de recopie non mesuré (la recopie continue et le simulateur d'une journée d'écritures manquent, REC-008 T04) ;
   - tenu : fenêtre de nuit (5 min 04 s pour 10 h) ; tenu : chaque rejet a sa règle ; tenu : le contrôle des deux bases sans écart.
4. **Référence, base V2 en ligne** : `.\verifier-copie.ps1 -Compte arthur.lepley -Capture …` (avec `RIGV3_DONNEES_DEV`, `RIGV3_SQL`) →
   code 0, serveur `http://127.0.0.1:5102`, 41 migrations ; capture lue : Commandes web, 183 à traiter, 58 validées. Balayage
   (`%TEMP%\lot7\scripts\balayage.sh`, en-tête `X-RigV3-Compte: arthur.lepley`) : les lignes de 149 écrans générés
   (`/ecrans-generes/3801/<procédure>/lignes`) et les 128 routes de lecture à seul paramètre de greffe → 199 × 200, 69 × 405
   (routes d'écriture appelées en GET), 6 × 400, 1 × 404, 2 × 409 (paramètre manquant, recopie hors service), **0 × 500**.
5. **Base V2 hors ligne** : `ALTER DATABASE [rigv3_rep_rigv3repRIGDEV20261201195429_20261219_123703] SET OFFLINE WITH ROLLBACK
   IMMEDIATE`, sur le conteneur du lot seulement (`%TEMP%\lot7\scripts\etat-v2.ps1`, qui refuse tout autre serveur et toute autre base) ;
   état relu dans `sys.databases` : `OFFLINE`.
6. **Serveur et app sans la base V2** : `.\verifier-copie.ps1` → **code 1** : « Cannot open database … Login failed », levé par
   l'outil des données de dev, qui relisait la copie V2 (modèles de courriel, complément) avant de lancer le serveur. **Corrigé** :
   `Outils/Repetition/DonneesDev.cs` saute ces deux lectures, le dit, et sert le jeu en place quand la copie est injoignable. Relancé :
   **code 0**, même serveur, même app. Captures lues :
   - accueil sur Commandes web : identique à la référence (183 à traiter, 58 validées, 14 manuelles) ;
   - Demandes : 50 affichées sur 9 525, toutes validées, colonnes Traitement et Création remplies ;
   - dossier `2026B00490` ADDAD GROUP : en-tête, 523 champs (15 renseignés), fil, historique de 7 pièces, extrait Kbis à jour fabriqué par
     la V3. La fiche affiche « Lecture seule — RIG V3 lit ce dossier dans la base du greffe sans le modifier : une modification se fait
     dans RIG v2 » (`web/src/composants/FicheInformationsDossier.tsx:248`) : sans RIG v2, la fiche d'un dossier ne se modifie plus.
   Balayage : **276 appels sur 277 au même statut** qu'avec la base V2 ; **1 cassé** : `GET /ecrans-main/3801/scanners` 200 → **500**
   « Database … cannot be opened because it is offline » (`Serveur/Socle/EcransMain/LectureScanners.cs:58` →
   `EcritureScannerDefaut.EtatBaseV2Async`). Cause : l'état de la base V2 se testait par `DB_ID` seul ; une base supprimée rend NULL, une
   base **hors ligne** garde son identifiant, et le `OBJECT_ID` qui suit lève l'erreur 942. Le banc du lot 6 ne jouait que la base
   supprimée. **Corrigé** : `IF DB_ID(@base) IS NULL OR DATABASEPROPERTYEX(@base, 'Status') <> N'ONLINE' SELECT 0; ELSE …`. Preuve :
   `tests/SansV2Check`, section 5 ajoutée (base V2 de la recopie mise hors ligne : liste des scanners et choix du scanner en 200) —
   **rouge avant** la correction (« la liste des scanners -> 500 ; le scanner choisi -> 500 », code 1), **vert après** (code 0,
   29 contrôles). Le jumeau, base V2 en ligne et fiche écrite, reste celui de `tests/EcransMainBaseCheck/Scanners.cs` (section E).

7. **Rejoué après correction**, base V2 toujours hors ligne : `.\verifier-copie.ps1` (code 0, serveur `http://127.0.0.1:5101`) ;
   `GET /ecrans-main/3801/scanners` → 200 ; balayage : les 277 appels au même statut qu'avec la base V2, **0 écart**.

## Parcours complet

`.\tests.ps1 ParcoursComplet -Detail`, `RIGV3_SQL` = le conteneur du lot, base V2 de la copie hors ligne (14:01 → 14:05, 218 s) :
**166 lignes vertes sur 193**, code 1. Les bases du parcours sont celles de ses jeux (`tests/EcransGeneresBaseCheck`, mode garde) et leur
catalogue nomme une base V2 qui n'existe pas (`RIG_BANC_<greffe>`, `tests/EcransGeneresBaseCheck/Program.cs:149`) : **le parcours tourne
toujours sans base V2**, et aucun de ses rouges n'en vient. Les 27 rouges, lus un par un :

- 22 écrans Expresso (`Pont/EcransGeneres/ExpressoExpertises.cs` 7, `ExpressoPc.cs` 7, `ExpressoComptabilite.cs` 5, `ExpressoClients.cs` 3) :
  leurs jeux n'ont pas de ligne, le geste joue la démonstration, ou il est fait sans rien déclarer à relire ;
- `OUVERTURE_DOSSIER` : l'écran renvoie, comme RIG v2, à la formalité d'immatriculation (aucun geste à reproduire) ;
- `PROC_FCLIENT` : « Valider la fiche client » fait, mais relu faux ;
- `PROC_PREMIERS_PAS`, `PROC_TOUCHES` : écrans d'aide sans lecture au serveur ni sonde ;
- `PROC_COMMANDES_WEB` par la porte de Jarvitel : la demande est refusée par l'agent.

## Fin

- Base V2 de la copie : `ALTER DATABASE … SET ONLINE` (`%TEMP%\lot7\scripts\etat-v2.ps1 -Etat ONLINE`), état relu à 14:20 :
  `rigv3_rep_rigv3repRIGDEV20261201195429_20261219_123703 = ONLINE` (et la base V3, la base commune). Le dossier 2026B00490 relu à
  l'écran : identique à sa lecture sans la base V2. L'extrait Kbis à jour n'y montre que son en-tête et sa fin, **dans les deux cas** :
  ce n'est pas un effet de la coupure ; sa cause n'est pas cherchée ici (à voir sur RIG_DEV avant d'accuser l'extrait).
- `.\verifier-copie.ps1 -Fermer` : application, bureau caché et serveur du lot refermés ; aucun serveur sur 5101-5109.
- Le conteneur `rigv3-lot7-run0f01` est arrêté (`docker stop`), ses bases gardées : `docker start rigv3-lot7-run0f01` le reprend,
  `docker rm -f rigv3-lot7-run0f01` le supprime. Le SQL partagé (14330) et la copie de dev de l'utilisateur n'ont rien reçu.
- Bancs après les deux corrections : `.\compiler.ps1` = 0 ; `.\tests.ps1 SansV2` = 0 (1 rouge avant la correction) ;
  `.\tests.ps1 EcransMainBase` = 0 (le jumeau : base V2 en ligne, la fiche est écrite).

## Ce que cette répétition ne voit pas

Le balayage prouve que les **lectures** de la V3 tiennent sans la base V2. Il ne voit pas le travail que RIG v2 fait **après** la V3
(aucune lecture n'échoue, le travail n'est simplement plus fait) : documents, échanges, numérotation de bêta. Ces trous sont chiffrés
dans `README.md`, « Ce qui reste pour 100 % ». Le pont de numérotation (`Base/v2/pont-v3.sql`) n'est posé que sur un greffe en bêta :
ce jeu de dev ne l'est pas, sa coupure (`Base/v2/fin-de-beta.sql`, `docs/reconstruction/numerotation-v2.md`) n'est donc pas répétée ici.
