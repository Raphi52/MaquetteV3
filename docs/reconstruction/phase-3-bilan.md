# Phase 3 — bilan : mesure, parcours de bout en bout, bancs (lot 18, repris aux lots 27 et 31)

Plan « Reconstruction de RIG — phase 3 : socle commun des métiers et documents » (`plan-78e3a1ea`, fil chef `conv-892`), poste
d'arthur.lepley. Écrit par le lot 18 le 21/12/2026 ; **repris par le lot 27** (fil `conv-939`, nuit du 21 au 22/12/2026) après les lots 24,
25 et 26 (entrés dans main par les lots 28 et 29), pour lever les objections du juge final sur ce bilan : mesure fausse, captures hors du
dépôt, parcours et bancs périmés. Copie partie d'`origin/main` (`4e54a03c`) ; main (`b7168fd5`) fusionné au départ : `8cc4189c`, sans conflit
(`git merge-tree --write-tree` d'abord). Avant de rendre (22/12, 03:15) : main toujours `b7168fd5`, déjà dans la copie ; rien à fusionner.
**Complété par le lot 31** (fil `conv-941`, 22/12/2026, 04:00-05:30) sur `main` `f7d285ab` (lot 30 compris, origin non fusionné) : données
de dev au modèle neuf, parcours rejoué depuis REF-001, captures des lots 2, 3, 5, 6 et 7 — § 0.

## Verdict : partiel

**Tenu**
- La mesure est exacte et se rejoue : `python -I docs\reconstruction\phase-3-mesure.py` rend **1** tant qu'il reste une story ; sur main
  `b7168fd5` : **46 stories, 44 faites, 2 restantes (SED-012, SED-014)**, 252 critères déclarés, tous cités par un banc (§ 1).
- La base V3 de dev est **au modèle neuf** : les 40 tables `ref` remplies par l'import à sens unique (0 écart), `ref.DateTravail` = 
  `v2.DATE_TRAVAIL` = 12 lignes (lot 31, § 0.1).
- Le parcours de bout en bout est **rejoué depuis l'entrée de REF-001** : `ParcoursCompletCheck` sans rouge neuf (les 27 du lot 29), et le
  parcours du courrier sur 2026B00914 joué à l'écran jusqu'à « Envoyé le 22/12/2026 04:56 », 14 captures (lot 31, § 0.2 et § 0.3) ; premier
  passage du lot 24 au § 2.
- Les captures des notices sont au dépôt : les **77** du lot 27 (§ 5) et **33** du lot 31 (lots 2, 3, 5, 6, 7 et parcours), citées dans
  leurs notices (§ 0.4).
- TRA-010 CA01 et EXP-013 CA04, rouges depuis REF-001, sont **verts** depuis le lot 30 (jeux portés sur `ref` par le vrai import) (§ 0.5).
- `.\compiler.ps1` : **code 0** (lot 31, sur `f7d285ab`).

**Non tenu**
- SED-012 et SED-014 : aucun critère, aucun lot, aucun banc.
- `.\tests.ps1` complet : **code 1** à la mesure du lot 27 (18 bancs rouges sur 111, SoclePassageCheck non rejoué), non rejoué depuis
  (consigne du lot 31) ; `.\tests.ps1 Editions`, pris à la lettre : **rouge** (code 1, `EditionsCheck`) (§ 4).

## 0. Lot 31 (22/12/2026) : données de dev au modèle neuf, parcours rejoué, captures

### 0.1 La base V3 de dev reçoit le modèle neuf

Constat de départ (lecture seule, `sqlcmd -K ReadOnly`, base `rigv3_rep_RIGDEV_v3_20261204_110028` sur 127.0.0.1,14330) : 40 tables
`ref`, **toutes vides** ; `ref.DateTravail` 0 ligne, `v2.DATE_TRAVAIL` 12 ; `imp.Import` vide. Depuis REF-001 (lot 29), l'écran « Dates de
travail » lit `ref.DateTravail` : il était vide.

1. `dotnet run --project Outils\Repetition\RigV3.Repetition.csproj -- donnees-dev --fichier %LOCALAPPDATA%\RigV3\donnees-dev.json
   --completer` (l'étape « données » de `donnees-dev.ps1`, sans relancer le serveur partagé, jamais `-Refaire`) → **code 0** en 11 min 18 s.
   Complément : « 0 lignes de 0 tables manquent a la copie (317 lectures de SQL-DEV\DEV / RIG_DEV, 610 s) » (RIG_DEV en SELECT seul).
   Étape 6 (`ImporterAsync`) : « import a sens unique **Interrompu** (imp.Import n° 1) : SqlException : Le délai d'exécution a expiré » —
   rien d'écrit (aucune ligne `imp.ImportDomaine`), le jeu en place gardé, comme prévu par l'outil.
2. Cause cherchée avant de rejouer : le second appel a été suivi requête par requête (`sys.dm_exec_requests` toutes les 6 s) ; les contrôles
   de l'import y attendent jusqu'à 22 s en `RESOURCE_SEMAPHORE` (mémoire du SQL de dev), en même temps que les bancs d'une autre copie
   (`rigv3_banc_SSAuto…`, `…SSV3Vienne…`, `…AccueilCommune…`). Au premier appel, la suite de bancs d'une autre copie tournait aussi.
   Hypothèse, non prouvée ligne à ligne : une requête de l'import sans délai étendu (30 s par défaut) a expiré dans cette file —
   `Serveur\Import\MoteurImport.cs:769` (`ApercuAsync`) et les lectures de `Serveur\Import\CatalogueImport.cs:68-134`, quand les autres
   requêtes de l'import ont `CommandTimeout = 0`. À R. VILAIN (`Serveur\Import`).
3. Même commande sans `--completer` (le complément n'avait plus rien à chercher ; l'étape 6 est la même), SQL au calme → **code 0** :
   « imp.Import n° 2 : rcs, ref, pcol importe(s) et controle(s), 51256 lignes dans 62 table(s) neuve(s) ». Journal relu : état **Fini**,
   51 256 lues = 51 256 écrites, **0 rejet, 0 écart** ; `ref` 40 tables, 1 164 contrôles, aucun écart ; `rcs` 15 tables, 252 contrôles ;
   `pcol` 7 tables, 305 contrôles.
4. Requête en lecture seule après l'import : **40 tables `ref`, 0 vide** (de 1 ligne pour `InformationGreffe` à 39 817 pour `Commune`) ;
   **`ref.DateTravail` 12 = `v2.DATE_TRAVAIL` 12** (une seule active, WINS, comme dans RIG v2).

### 0.2 ParcoursCompletCheck, seul sur le SQL de dev

`Get-Process *Check` vide, puis `.\tests.ps1 ParcoursCompletCheck` → code 1, 199 s : **173/200 lignes vertes, 27 échecs**, la liste exacte
du lot 29 (`phase-3-bancs.md:243`) : les 22 écrans Expresso, OUVERTURE_DOSSIER, PROC_PREMIERS_PAS, PROC_TOUCHES, PROC_MODELES_COURRIERS,
PROC_ORDOJC. **Aucun rouge neuf.** Vertes, entre autres : PROC_DEMANDE, PROC_ARRIVEE, PROC_DOCUMENTS_PRODUITS, PROC_RECOMMANDES,
PROC_IMPRESSIONS, PROC_GESTDATE (« Modifier fait, relu »).

### 0.3 Le parcours du courrier sur 2026B00914, à l'écran, après REF-001

`.\verifier-copie.ps1 -Compte adminjouguet` : application et serveur de la copie du lot 31 (port 5101), base de dev au modèle neuf, bureau
caché `run-run-209deb9ac07a-1`, `RIGV3_ETAT` copié, agent de test `adminjouguet` (fonctions `ARRIVEE`, `RECHAFF`, `COURRIER`, `COURRIER_D`,
`POOL_EDIT`, `LIBAFFAIRE` ; pas `ADMINSINTES`), aucun droit ajouté ni retiré. Captures `captures\lot31-parcours-*.png`, chacune relue ;
base relue en lecture seule.

| # | Geste | Ce que l'écran a dit | Relu en base | Capture `lot31-parcours-` |
| --- | --- | --- | --- | --- |
| 1 | « Arrivée du courrier » → « Enregistrer un pli » : Poste, « Dépôt des comptes annuels », 2026B00914 | « Pli n°A2635600002 enregistré (Poste, 22/12/2026) : demande D2635600002 créée, demande d'arrivée D2635600001. » | D2635600002 : DCA, dossier 215737 ; journal 31485-31487 | `01` (saisie refaite pour la photo puis annulée), `02` |
| 2 | « Demandes » → D2635600002 cochée → « Rattacher à une affaire… » | la fenêtre s'ouvre au-dessus de la liste | — | `03`, `04` |
| 3 | n° de demande D2634856103 → « Rechercher » → « Rattacher » → « Oui » | « 1 affaire trouvée » (5516327) ; « Demande D2635600002 rattachée à l'affaire 5516327 (elle était dans l'affaire 5516346). » | `DMND_ID_AFFRE` 5516327 ; journal 31492 | `05`, `06`, `07` |
| 4 | « Ouvrir le dossier » | 2026B00914 LOT56D GRILLE CONSEIL, Kbis à jour au 22/12/2026, « Historique des pièces 27 » | — | `08` |
| 5 | barre : « Courrier Divers RCS » | fenêtre « Écrire » : LOT56D GRILLE CONSEIL, 25 Avenue Félix Viallet 38000 GRENOBLE, canal « Courrier (imprimé) » | rien d'écrit | `09` |
| 6 | canal « Courriel », `parcours.lot31@exemple.invalid`, modèle « ES RCS » → « Écrire » | 1er essai, adresse doublée par ma frappe : « Le courriel (…invalidparcours…) n'est pas correct. » — « COURRIER NON ÉCRIT » ; 2e essai : « Courrier « Courrier Divers RCS » produit pour LOT56D GRILLE CONSEIL (1 page) : demande D2635600003 rattachée à 2026B00914 … Envoi par courriel à parcours.lot31@exemple.invalid (modèle ES RCS) … » ; historique **28** | 1er essai : aucune demande COURRIER ; 2e : D2635600003 `COURRIER`, `DMND_ID_DSRCS` 215737, édition 4454839 sur elle, GED n° 8 (DOSSIER_RCS 215737) ; journal 31493-31495 | `10`, `11b`, `11` |
| 7 | « Documents produits » → n° 4454839 | « Aucun courriel envoyé pour ce document », adresse reprise, « Envoyer par courriel » actif | — | `12` |
| 8 | « Envoyer par courriel » | « Le courriel de « Courrier Divers RCS » est parti à parcours.lot31@exemple.invalid (hors production : rangé dans la boîte de dépôt, …\RigV3\courriels\1d52a129-….eml) » ; colonne « **Envoyé le 22/12/2026 04:56** » ; « Supprimer » grisé avec la règle de RIG v2 | `v2.DEMANDE_EDITION_EMAIL` 2444 (édition 4454839), envoyée 04:56:22 ; `sed.CourrielDocument` 3 lié ; `.eml` de 41 Ko présent ; journal 31496 | `13` |

Aucun courriel n'a quitté le poste (serveur de dev sans `Courriels:Production`, adresse en `.invalid`). Laissé dans la base de dev :
arrivée A2635600002, demandes D2635600001 à 003 (D2635600002 renommée « parcours lot 31 GRILLE CONSEIL » par la capture du lot 2), éditions
4454838 (registre des arrivées) et 4454839, GED n° 7 et 8, courriel 2444, journal 31485 à 31497 ; le verrou d'essai du lot 7 posé puis
libéré par l'écran (affaire 5516345 libre).

**Méthode de capture.** Sur le bureau caché, l'image de la fenêtre ne suivait plus la page (frames figées, une étape de retard) : la page
pense sa fenêtre masquée (bureau sans compositeur d'écran). L'application a été relancée avec `WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS`
(port de débogage local `127.0.0.1:9333`, détection de fenêtre masquée coupée), pour cette instance seule ; les gestes passent par de vrais
événements souris et clavier, les images par `Page.captureScreenshot` ou par `hdesk-observe.ps1` recadré sur la fenêtre, chacune comparée au
contenu de la page avant d'être gardée.

### 0.4 Captures des lots 2, 3, 5, 6 et 7, citées dans leurs notices

Sur la même base au modèle neuf, au nom d'`adminjouguet` (lots 2, 5, 6, 7) et d'`arthur.lepley` (lot 3 : ses alertes et son widget
Performance) ; 33 images au dépôt, relues une à une, chacune décrite dans la section « lot 31 » de sa notice :

| Lot | Notice | Captures | Ce qu'elles prouvent |
| --- | --- | --- | --- |
| 2 | `transverse-demandes.md` | `lot02-1` à `lot02-6` | retrouver D2635600002 (« 1 affichée(s) sur 9752 »), la corriger (« La demande D2635600002 est corrigée. »), son rapport (2 sessions), l'activité des agents du 22/12 (3 sessions) |
| 3 | `transverse-accueil.md` | `lot03-16` à `lot03-18` | chiffres lus (« 117 dossiers attendent », Performance 0 traités / 15 hors délai), cloche « 1 non lue », menu DCA (50 en attente, Bilans en rejet 48) |
| 5 | `transverse-reglages.md` | `lot05-1` à `lot05-4` | « Dates de travail » lu dans `ref.DateTravail` (WINS, vide avant l'import), « Modifier », « Vérifier » sans écriture, « Paramètres du greffe » |
| 6 | `transverse-arrivees.md` | `lot31-parcours-01`, `-02`, `lot06-1`, `lot06-2` | le pli A2635600002 enregistré, le registre produit (50 sur 8753, 3 pages) et son PDF |
| 7 | `transverse-affaires.md` | `lot07-1` à `lot07-4`, `lot31-parcours-04` à `-07` | palette (dossier et instance), rechercher et rattacher, verrou tenu puis libéré |

### 0.5 Résultats du lot 30, et ce que le lot 31 a vu en chemin

- **Lot 30** (`f7d285ab`) : TRA-010 CA01 et EXP-013 CA04, rouges depuis REF-001, verts (`TransverseRecommandesCheck`,
  `TransverseAccueilCheck` code 0, contre-épreuves rouges) : leurs jeux passent par le vrai import (`tests\Communs\ImportReferentiels.cs`).
  Signalé par lui : `DonneesEdition.cs:127-132` et `DescriptionGreffe.cs:85-105` lisent encore `v2.CODE_GREFFE` / `v2.INFO_GREFFE`
  (`transverse-recommandes.md`, « Lot 30 »).
- **Contrôle de nuit et mémoire du SQL de dev** : tout serveur démarré entre 02:00 et 06:00 lance le contrôle de nuit des deux bases
  (`Serveur\Recopie\ComparaisonNocturne.cs`). Celui du serveur de la copie, démarré à 04:16, demandait 332 Mo de mémoire SQL quand le
  serveur n'en accorde que 231 : il attendait sans fin en `RESOURCE_SEMAPHORE` et toute requête gourmande attendait derrière lui —
  « Arrivée du courrier » affichait « Base injoignable : Le serveur de RIG ne répond pas (http://127.0.0.1:5101/, TaskCanceledException) ».
  Arrêté par `KILL` de sa seule session (processus 9964, le serveur de la copie, vérifié avant) : `rec.Comparaison` n° 17 « arrete ». Les
  n° 15 et 16 (02:24 et 02:25, d'autres serveurs) sont restés « en cours ». Cause de fond : la mémoire du SQL de dev (§ 4, lot 27 : 4 Go,
  75 bases dont des bases de bancs abandonnées).
- **Défauts d'écran vus, hors des fichiers de ce lot** (détail dans les notices) : filtre « Mon login : R. VILAIN » écrit en dur dans
  « Dossiers verrouillés » (`web\src\ecrans\EcranVerrous.tsx:67`) ; palette sans texte tapé remplie par la démonstration
  (`Pont\PlanTravail.cs:1360-1368`) ; chiffre « 0 » du widget Arrivées coupé en haut (nouvel accueil) ; session de création d'une demande
  née d'un pli laissée « en cours » dans son rapport.

## Ce qui ne se lève que hors de ce poste, ou par une décision qui n'appartient pas à un lot

| Reste | Pourquoi pas ici | Qui |
| --- | --- | --- |
| Le carnet `R\carnet` : SED-012 et SED-014, la vraie mesure `avancement_carnet.py`, le recalage des 252 critères numérotés par les lots | carnet absent de ce poste (décision du chef : ne plus le chercher) | le poste qui a le carnet (R. VILAIN) |
| `GENERER_NUMERO` de RIG_DEV (`NumerotationSeriesCheck`) | la procédure déployée n'a pas le correctif V2 `e806f8fee` ; ce poste n'écrit pas sur SQL-DEV | DBA d'Amitel |
| Le moteur des documents | `Serveur\Socle\Editions` porte deux moteurs (MoteurEditions du lot 1 ; éditions d'origin, MaquettesV3) ; le point d'entrée est un choix de l'utilisateur (décision du lot 22) | arthur.lepley |
| Après REF-001 : les tables `ref` de dev sont remplies (lot 31, § 0.1) et les jeux des bancs portés sur `ref` (lot 30) ; restent `DonneesEdition.cs:127-132` et `DescriptionGreffe.cs:85-105`, qui lisent encore `v2.CODE_GREFFE`, `v2.TYPE_GREFFE`, `v2.INFO_GREFFE` | code de lots, hors des fichiers des lots 30 et 31 | R. VILAIN (REF-001) et le chef du plan |
| `ModeleV3Check` et `LecturesV2Check` : règles du modèle neuf (21/12) contre les migrations SED/TRA déjà jouées | nouvelle migration ou écart accepté : une décision | R. VILAIN et le chef du plan |
| `Serveur\Import` (`110c2d4a`) : absent de `dependances-v2.md`, une exception avalée ; délai de 30 s par défaut sur `ApercuAsync` et `CatalogueImport` (hypothèse de l'import interrompu, § 0.1) | inventaire, journal technique et délais de ce code | R. VILAIN |
| `SocleIdentiteCheck` (SOC-001 CA08) | choix A/B/C du compte VidiGED du jour J | R. VILAIN et arthur.lepley |
| SQL de dev saturé (377 Mo de mémoire de travail) : les 6 bancs de copie ne passent pas, `SoclePassageCheck` non rejoué ; entre 02:00 et 06:00, le contrôle de nuit de tout serveur démarré bloque la file mémoire (§ 0.5) | supprimer les bases de bancs abandonnées, ou donner plus de mémoire au SQL de dev, puis rejouer ; borner l'attente du contrôle de nuit | arthur.lepley ; R. VILAIN (`ComparaisonNocturne`) |
| `EditionsCheck`, `EchangesCheck` : données de dev, 55 comparaisons, BODACC CBC, retours LRAR ; `CouvertureV2Check` : inventaire ; `ParcoursCompletCheck` : jeux Expresso, écrans d'aide | voir § 4 | R. VILAIN, lots Expresso, arthur.lepley |
| Défauts d'écran vus au lot 31 : login « R. VILAIN » en dur (`EcranVerrous.tsx:67`), palette vide remplie par la démonstration (`PlanTravail.cs:1360-1368`), « 0 » coupé du widget Arrivées, session « en cours » d'une demande née d'un pli | hors des fichiers du lot 31 ; la palette est un choix | chef du plan (écrans des lots 3 et 7) ; arthur.lepley pour la palette |

## En bref

| Demandé | Résultat | Preuve |
| --- | --- | --- |
| (1) `avancement_carnet.py --reste` : TRA, SED et EXP-013 à 0 | **Non tenu : 2 restantes.** Mesure de remplacement (carnet absent) : **46 stories, 44 faites, 2 restantes — SED-012 et SED-014** (aucun critère, aucun lot) ; 252 critères déclarés, 252 cités. Le script rend **1**. Le bilan du lot 18 écrivait « 44 stories, 0 restante, code 0 » : c'était faux (son script affichait déjà 46 et 2, mais rendait toujours 0) | § 1 ; `python -I docs\reconstruction\phase-3-mesure.py` → code 1 |
| (2) parcours pli → demande → affaire → courrier → courriel → GED, copie de dev, bureau caché | **Joué à l'écran sur un même dossier jusqu'à l'envoi par courriel** (lot 24, 2026B00914, 21 captures) ; le trou du lot 18 (courrier de la barre sans demande) est **comblé** ; la chaîne GED judiciaire → retrouvé → diffusé par courriel reste prouvée par le premier passage (lot 18, 16 captures). **Rejoué au lot 31 après REF-001**, sur les données au modèle neuf : jusqu'à « Envoyé le 22/12/2026 04:56 » (14 captures), et `ParcoursCompletCheck` sans rouge neuf (173/200, les 27 du lot 29) | § 0.2, § 0.3, § 2, § 3 |
| (3) `.\compiler.ps1` et `.\tests.ps1` complets | `compiler.ps1` **code 0** (lot 27 ; lot 31 sur `f7d285ab`). `tests.ps1` complet rejoué au lot 27 : **code 1**, 18 bancs rouges sur 111, SoclePassageCheck non rejoué — chacun avec sa cause ; TRA-010 CA01 et EXP-013 CA04 verts depuis le lot 30 | § 4, § 0.5 |
| (4) captures au dépôt | **77 copiées** de `%TEMP%` vers `docs\reconstruction\captures\` (`lotNN-<nom d'origine>.png`), liens de 11 notices corrigés ; **0 disparue**. **33 de plus au lot 31** (lots 2, 3, 5, 6, 7 et parcours), sur données réelles, citées dans leurs notices | § 0.4, § 5 |
| (5) ce document | repris aux lots 27 et 31 | — |
| (6) données de dev au modèle neuf (lot 31) | **40 tables `ref` non vides**, `ref.DateTravail` = `v2.DATE_TRAVAIL` = 12 ; import n° 2 **Fini, 0 rejet, 0 écart** (le n° 1 interrompu sur un délai SQL, rien écrit) | § 0.1 |

## 1. La mesure du carnet

**Ce qui ne se fait pas d'ici.** `python -I R\controles\avancement_carnet.py --reste` ne se lance pas depuis ce poste :
`C:\Users\raphael.vilain\Documents\Autowin\refonte-rig` n'existe pas (`C:\Users\raphael.vilain` ne contient que `AppData`, relu le
22/12/2026), et le chef du plan a décidé de ne plus le chercher. Les critères des stories ne sont donc pas ceux du carnet : chaque lot les
a déduits des sources de RIG v2, numérotés lui-même, et marqués « à recaler sur le carnet » dans sa notice.

**La mesure faite à la place** applique la règle du script (« une story est faite quand chacun de ses CAxx est cité « <ID> CAxx » par un
banc, `tests\` ou `web\**\*.test.tsx` ») aux critères déclarés dans les notices `docs\reconstruction\transverse-*.md` et `editions-*.md`
(lignes de tableau `| CA01 |` sous le titre de la story, `| TRA-003 | CA01 |`, `| SED-018 CA01 |`, ou plage « `TRA-017 CA01` à `CA10` »).
Le script est maintenant un fichier du dépôt, **`docs\reconstruction\phase-3-mesure.py`** (il lit, n'écrit rien), et son code de sortie
dit le résultat : **0** si les 46 stories sont faites, **1** s'il en reste une (critère non cité, trou de numéro, aucun critère) ou si une
ligne de critère n'a pas de story attribuable.

Commande, sur main `b7168fd5` (`D:\Sources\MaquetteV3`) : `python -I docs\reconstruction\phase-3-mesure.py D:\Sources\MaquetteV3` →
**code 1** ; même sortie, ligne pour ligne, sur la copie du lot (`8cc4189c`) :

| Story | Critères | Cités | État | | Story | Critères | Cités | État |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| TRA-001 | 8 | 8 | FAIT | | SED-001 | 7 | 7 | FAIT |
| TRA-002 | 6 | 6 | FAIT | | SED-002 | 4 | 4 | FAIT |
| TRA-003 | 5 | 5 | FAIT | | SED-003 | 8 | 8 | FAIT |
| TRA-004 | 8 | 8 | FAIT | | SED-004 | 5 | 5 | FAIT |
| TRA-005 | 5 | 5 | FAIT | | SED-005 | 5 | 5 | FAIT |
| TRA-006 | 8 | 8 | FAIT | | SED-006 | 5 | 5 | FAIT |
| TRA-007 | 5 | 5 | FAIT | | SED-007 | 5 | 5 | FAIT |
| TRA-008 | 5 | 5 | FAIT | | SED-008 | 11 | 11 | FAIT |
| TRA-009 | 7 | 7 | FAIT | | SED-009 | 5 | 5 | FAIT |
| TRA-010 | 5 | 5 | FAIT | | SED-010 | 5 | 5 | FAIT |
| TRA-011 | 4 | 4 | FAIT | | SED-011 | 4 | 4 | FAIT |
| TRA-012 | 6 | 6 | FAIT | | **SED-012** | **0** | **0** | **AUCUN CRITÈRE** |
| TRA-013 | 10 | 10 | FAIT | | SED-013 | 4 | 4 | FAIT |
| TRA-014 | 4 | 4 | FAIT | | **SED-014** | **0** | **0** | **AUCUN CRITÈRE** |
| TRA-015 | 6 | 6 | FAIT | | SED-015 | 5 | 5 | FAIT |
| TRA-016 | 5 | 5 | FAIT | | SED-016 | 8 | 8 | FAIT |
| TRA-017 | 10 | 10 | FAIT | | SED-017 | 3 | 3 | FAIT |
| TRA-018 | 5 | 5 | FAIT | | SED-018 | 7 | 7 | FAIT |
| TRA-019 | 4 | 4 | FAIT | | SED-019 | 3 | 3 | FAIT |
| TRA-020 | 5 | 5 | FAIT | | EXP-013 | 5 | 5 | FAIT |
| TRA-021 | 7 | 7 | FAIT | | | | | |
| TRA-022 | 6 | 6 | FAIT | | | | | |
| TRA-023 | 6 | 6 | FAIT | | | | | |
| TRA-024 | 2 | 2 | FAIT | | | | | |
| TRA-025 | 5 | 5 | FAIT | | | | | |
| TRA-026 | 6 | 6 | FAIT | | | | | |

Sortie : « **46 stories, faites : 44, restantes : 2 (SED-012, SED-014)** » ; « critères déclarés : 252, cités par un banc : 252 » ; aucune
ligne de critère sans story ; aucune story hors du plan citée par un banc. TRA-013 a 10 critères (CA08 à CA10 ajoutés par le lot 24) : 249
au lot 18, 252 aujourd'hui.

**L'erreur du lot 18, corrigée.** Son tableau omettait SED-012 et SED-014 et concluait « 44 stories, 0 restante, code 0 » ; le script de
l'annexe affichait pourtant « 46 stories, restantes : 2 » et rendait 0 quoi qu'il arrive. Le code de sortie est prouvé des deux côtés, sur
un dépôt fictif (`%TEMP%\lot27\fixture`, une notice qui déclare CA01 et CA02 pour les 46 stories et un banc qui les cite) :

| Cas | Code | Sortie |
| --- | --- | --- |
| A — tout cité | **0** | « 46 stories, faites : 46, restantes : 0 » |
| B — « SED-014 CA02 » retiré du banc | **1** | « SED-014 \| 2 \| 1 \| RESTE CA02 » ; « restantes : 1 (SED-014) » |
| C — citation remise | **0** | |
| D — une ligne `\| CA09 \|` sous un titre qui nomme deux stories | **1** | « Lignes CA sans story attribuable : editions-ambigu.md, CA09 » |

- **TRA-019 CA04 — restait au lot 18, corrigée par lui.** La notice de l'accueil (`transverse-accueil.md`) déclare CA04 « la barre du bas
  du nouvel accueil grise les écrans interdits ; une pastille dont tous les écrans sont interdits est grisée entière ». Son test
  (`web\src\accueil\nouveau\Dock.test.tsx`) citait « TRA-019 CA03 » : CA04 n'était prouvé par rien. Le test cite maintenant CA04, et un
  second test prouve la pastille grisée entière (jumeau : un seul écran permis la laisse ouvrable) ; contre-épreuve : la classe
  `na-interdit` retirée de la pastille → 1 échec sur 13.
- **SED-012 et SED-014 restent.** Aucun lot du plan ne les porte ; aucun fichier du dépôt ne les nomme en dehors de ce bilan
  (`git grep -E "SED-01[24]"`, relu le 22/12/2026) ; la demande du plan non plus. Soit le carnet n'a pas ces numéros, soit ce sont deux
  stories à construire : **à trancher sur le poste qui a le carnet**.

## 2. Le parcours de bout en bout, à l'écran

### 2.1 Sur un même dossier, jusqu'à l'envoi par courriel (lot 24, 21/12/2026)

**Comment** (détail : `transverse-courriers.md`, « La demande, le canal, le destinataire »). `.\verifier-copie.ps1 -Compte arthur.lepley
-Id run-run-6f23b52926c5-1` : l'application **et le serveur de la copie du lot 24** (port 5101) sur la copie de dev Docker
(`rigv3_rep_RIGDEV_v3_20261204_110028`, greffe 3801), bureau caché, réglages copiés (`RIGV3_ETAT`), agent de test `arthur.lepley` (pas
`ADMINSINTES`, l'agent de l'utilisateur), **aucun droit ajouté ni retiré** (il porte déjà `COURRIER`, `COURRIER_D`, `POOL_EDIT`, `RECHAFF`,
`ARRIVEE`). Chaque étape photographiée puis relue, la base relue en lecture seule. Captures : `docs\reconstruction\captures\phase-3-parcours2-*.png`
(21 fichiers).

| # | Geste | Ce que l'écran a dit | Relu en base | Capture `phase-3-parcours2-` |
| --- | --- | --- | --- | --- |
| 1 | « Arrivée du courrier » → « Enregistrer un pli » : Poste, « Dépôt des comptes annuels », dossier 2026B00914 | « Pli n°A2635500006 enregistré (Poste, 21/12/2026) : demande D2635500006 créée, demande d'arrivée D2635500005. » | D2635500006 : DCA, Q, dossier 215737 | `01`, `02` |
| 2 | « Demandes » → la demande cochée → « Rattacher à une affaire… » | la fenêtre s'ouvre au-dessus de la liste, qui garde ses lignes | — | `03`, `04`, `07` |
| 3 | n° de demande D2634856103 → « Rechercher » → « Rattacher » → « Oui » | « 1 affaire trouvée » (5516327) ; « Demande D2635500006 rattachée à l'affaire 5516327 (elle était dans l'affaire 5516344). » | `DMND_ID_AFFRE` 5516327 ; journal 31473 | `05`, `06` |
| 4 | « Ouvrir le dossier » → 2026B00914 LOT56D GRILLE CONSEIL | « Historique des pièces » **26** | — | `08` |
| 5 | barre : « Courrier Divers RCS » | fenêtre « Écrire » : LOT56D GRILLE CONSEIL, 25 Avenue Félix Viallet 38000 GRENOBLE, canal « Courrier (imprimé) » | rien d'écrit | `09` |
| 6 | canal « Courriel », `parcours.lot24@exemple.invalid`, modèle « ES RCS » → « Écrire » | « … produit pour LOT56D GRILLE CONSEIL (1 page) : demande D2635500007 rattachée à 2026B00914 … Envoi par courriel à parcours.lot24@exemple.invalid (modèle ES RCS) … » ; PDF au « 25 AV Félix Viallet » | D2635500007 : `COURRIER`, V, `DMND_ID_DSRCS` 215737 ; édition 4454835 sur elle, `ES RCS`, adresse posée ; **GED n°4** (DOSSIER_RCS 215737) ; journal 31474-31476 | `10`, `11` |
| 7 | (relecture du dossier) | « Historique des pièces » **27** : « LOT56D GRILLE CONSEIL Courrier Divers RCS — Édition pour LOT56D GRILLE CONSEIL, demande D2635500007 », qui ouvre le PDF | — | `12`, `13` |
| 8 | « Documents produits » → le courrier | « Envoyer par courriel » **actif**, l'adresse reprise | — | `14` |
| 9 | « Envoyer par courriel » | « Le courriel de « Courrier Divers RCS » est parti à parcours.lot24@exemple.invalid (hors production : rangé dans la boîte de dépôt …\RigV3\courriels\81deacba-….eml) » ; colonne « **Envoyé le 21/12/2026 14:53** » ; « Supprimer » grisé avec la règle de RIG v2 | file SED-008 `v2.DEMANDE_EDITION_EMAIL` 2443 (édition 4454835), passée à 14:53:29 ; `sed.CourrielDocument` lié ; `.eml` relu ; journal 31477 | `15` |
| 10 | dossier → « Courrier Divers RCS », canal courrier → « Écrire » | « … demande D2635500008 rattachée à 2026B00914 … » ; l'historique passe à **28** sans rouvrir le dossier | D2635500008 ; édition 4454836 ; GED n°5 | `16` |
| 11 | « Documents produits » → D2635500008 → « Supprimer » → « Oui, supprimer » | « L'édition « Courrier Divers RCS » est supprimée : elle se restaure en cochant « Inclure les supprimées ». » | édition 4454836 dans `v2.DEMANDE_EDITION_SUPPRIMEE` ; journal 31481 | `17`, `18`, `19` |
| 12 | instance 2025R00406 → « Demande de Provision » → destinataire « Maître Test PARCOURS LOT24 », 3 rue du Palais 38000 GRENOBLE → « Écrire » | « Courrier « Demande de Provision » produit pour Maître Test PARCOURS LOT24 (1 page) : demande D2635500009 rattachée à 2025R00406 … » | D2635500009 : affaire 5381509 ; édition 4454837 ; GED n°6 (INSTANCE 489949) ; `v2.VIDIGED_INDEX` 278397 | `20`, `21` |

**Relu ici (lot 27), sur les captures du dépôt** : `-15` montre « Courrier Divers RCS — LOT56D GRILLE CONSEIL · n° 4454835 », la demande
D2635500007 et « Envoyé le 21/12/2026 14:53 à parcours.lot24@exemple.invalid » ; `-12` montre 2026B00914, l'adresse « 25 Avenue Félix Viallet
38000 GRENOBLE » et « Historique des pièces 27 » avec le courrier en tête. **Aucun courriel n'a quitté le poste** : le serveur de dev n'a pas
`Courriels:Production`, l'adresse est en `.invalid`. Ce qui reste dans la copie de dev : arrivées A2635500005 à 008, demandes D2635500005 à
009, éditions 4454835 et 4454837 (4454836 supprimée), documents GED 4 à 6, index VidiGED 278397, courriel 2443, journal 31470 à 31484.

### 2.2 Premier passage (lot 18, 21/12/2026) : la fin de chaîne GED judiciaire

Même montage (copie du lot 18, `run-run-04f5d84dfea1-1`). Captures `docs\reconstruction\captures\phase-3-parcours-*.png` (16 fichiers).
Il a fait apparaître le trou comblé au lot 24 (§ 3.2) et prouve la chaîne GED judiciaire que le lot 24 ne rejoue pas.

| # | Geste à l'écran | Ce que l'écran a dit | Relu en base | Capture `phase-3-parcours-` |
| --- | --- | --- | --- | --- |
| 1-3 | pli « Dépôt des comptes annuels » sur 2026B00914, puis la demande rattachée à l'affaire 5516327 | « Pli n°A2635500004 enregistré … demande D2635500004 créée … » ; « Demande D2635500004 rattachée à l'affaire 5516327 (elle était dans l'affaire 5516342). » | D2635500004 : DCA, Q ; `DMND_ID_AFFRE` 5516327 ; journal 31452-31462 | `01` à `05` |
| 4 | barre « Écrire » du dossier : « Courrier Divers RCS » | PDF du moteur commun au « 25 AV Félix Viallet » (après la correction du § 3.1) | édition 4454832, sans demande (le trou du § 3.2) | `06`, `07` |
| 5 | (sans geste) rangement en GED | — | `sed.DocumentGed` n°2, affaire DOSSIER_RCS 215737 ; PDF relu par `GET /socle/greffes/3801/ged/documents/{numero}/fichier` (200) | — |
| 6 | « Documents produits » → le courrier → « Envoyer par courriel » | **grisé** : pas de modèle de courriel (le trou du § 3.2, comblé au lot 24) | — | `08`, `09` |
| 7 | instance 2025R00406 → « Écrire » → « Fiche Instance » | « Courrier « Fiche Instance » produit pour Document interne (1 page). » | édition 4454833 ; `sed.DocumentGed` n°3 ; `v2.VIDIGED_INDEX` 278396 | `10` |
| 8 | « Documents judiciaires » | le document **retrouvé** en tête ; « Afficher le document » l'ouvre depuis la GED | — | `11`, `12` |
| 9 | « Envoyer par e-mail », `parcours.lot18@exemple.invalid` | 1er essai refusé par la règle de RIG v2 (`GEDJUD_EDITION` que l'agent n'a pas) ; fonction donnée le temps de l'essai puis retirée (`soc.Droit` relu : 0 ligne) : « 1 courriel(s) préparé(s) » | `v2.DEMANDE_EDITION_EMAIL` 2442 | `13`, `14` |
| 10 | passage de la file (`POST …/editions/courriel/passage`) | `{"envoyes":1,"erreurs":0}` ; « Envoyé le 21/12/2026 12:22 » | `.eml` relu, PDF « Rôle n° : 2025R00406 » | `15` |

Le premier essai (2022B01952 FORMABUZZ) s'est arrêté à l'étape 4 sur « L'adresse du destinataire est obligatoire. Courrier non écrit »
(capture `-07b-courrier-refuse-sans-adresse`) : la copie de dev n'a pas l'inscrit de ce dossier (`v2.INSCRIT_PM` : 0 ligne), et RIG v2 refuse de
même. Sur 13 dossiers interrogés, 10 n'ont pas d'adresse (copie partielle de RIG_DEV, 200 lignes par table).

## 3. Les trous entre lots

### 3.1 Corrigé au lot 18 : l'adresse imprimée sur le courrier d'un dossier RCS

**Constat.** Le premier PDF de 2026B00914 portait « 11 RUE des Grilles 38000 GRENOBLE », alors que la page du dossier, son Kbis et
l'édition elle-même disent « 25 Avenue Félix Viallet » : le siège a été transféré, la fiche entreprise a gardé l'ancienne adresse.
**Cause** (`Serveur\Socle\Courriers\ExtracteursCourriers.cs`, `ExtracteurDossierRcs`, lot 9) : l'étape « Info sur le Dossier RCS » prenait
toujours la fiche entreprise ; RIG v2 prend l'**établissement référent**, la fiche entreprise seulement sans lui
(`RIG\DLL\EtapeRCS\Rig_Etape_Dossier_Rcs\ETP_RCS\OPE_DOSSIER_RCS.cs:122-127`). **Correction sans doublon** : la règle existante
`DestinataireDossierV2.ReferentAsync` se lit aussi hors d'un geste ; l'extracteur l'appelle. **Preuve** : contrôle « TRA-013 CA06 » de
`tests\TransverseCourriersCheck`, rouge avant (1 échec « ancienne adresse imprimée »), vert après ; à l'écran, PDF au « 25 AV Félix Viallet ».

### 3.2 Comblé au lot 24 : le courrier écrit depuis la barre d'un dossier RCS

Au lot 18, le courrier de la barre « Écrire » était produit **sans demande** (écart nommé par le lot 9). Le chef a décidé les voies A
(la demande `COURRIER` close, rattachée au dossier, posée sur l'édition, `DemandeClotureeV2.EcrireAsync`) et B (canal et modèle de courriel
proposés avant d'écrire), comme `PROC_COURRIER` de RIG v2 ; le lot 24 les a faites, avec la fenêtre « Écrire » qui fait choisir le
destinataire. Les quatre conséquences relevées au lot 18, une par une :

| Conséquence au lot 18 | Où | Après le lot 24 | Preuve |
| --- | --- | --- | --- |
| ne s'envoyait pas par courriel (bouton grisé, pas de modèle) | `ReglesEnvoi.MotifNonEnvoyable` | **comblé** : le canal « Courriel », l'adresse et le modèle se choisissent avant d'écrire et sont posés sur l'édition ; « Envoyer par courriel » actif, puis « Envoyé le 21/12/2026 14:53 » | § 2.1 étapes 6, 8, 9 ; captures `-10`, `-14`, `-15` |
| absent de l'« Historique des pièces » du dossier | `LecturePiecesDossier.RequeteEditions` | **comblé** : 26 → 27 → 28 pièces, sans rouvrir le dossier | étapes 4, 7, 10 ; `-08`, `-12`, `-16` |
| « La suppression ne se vérifie pas » | lot 12 | **comblé** : « Supprimer » actif, l'édition passe dans `v2.DEMANDE_EDITION_SUPPRIMEE` | étape 11 ; `-17` à `-19` |
| rangé en GED, aucun écran ne le retrouvait | `LectureGedJud` | **retrouvé par l'« Historique des pièces »**, qui ouvre son PDF (étape 7). Il n'y a toujours pas d'écran des documents GED d'un dossier RCS (la voie D du lot 18) : « Documents judiciaires » ne lit que l'index judiciaire | étape 7 ; `-13` |

Banc : `.\tests.ps1 TransverseCourriers` → 51 contrôles, code 0 au lot 24 (dont `TRA-013 CA08` à `CA10`) ; contre-épreuve : la demande non
écrite → code 1, 6 échecs.

### 3.3 Les destinataires de la barre « Écrire »

- **Une instance — comblé au lot 24** : la fenêtre « Écrire » fait saisir le destinataire (§ 2.1 étape 12, « Demande de Provision » pour
  « Maître Test PARCOURS LOT24 »), comme RIG v2. Au lot 18, ce courrier était refusé faute de destinataire.
- **Un dossier RCS — reste à valider** : le destinataire proposé est l'établissement référent de la page (modifiable dans la fenêtre) ; le
  `PROC_COURRIER` actuel de RIG v2 propose l'adresse de la fiche entreprise (`ENTRP_ID_ADRBS`), modifiable, et nomme lui-même cet écart avec
  son ancien VB6 (« à comparer sur quelques dossiers »).

### 3.4 Petits défauts vus en chemin

- Écran « Demandes », « Rattacher à une affaire… » qui tassait la liste à trois lignes : **corrigé au lot 24** (fenêtre au-dessus de la
  liste, `web\src\ecrans\EcranDemandes.tsx` ; capture `phase-3-parcours2-07-liste-intacte`).
- Page d'un dossier pour l'agent de test : « Informations non lues » affiche « Accès au dossier refusé. » — **toujours là** au lot 24
  (capture `phase-3-parcours2-12`, relue ici). Non corrigé : hors de ce lot.
- La GED judiciaire classe une « Fiche Instance » produite en nature « Assignation » (ASS, la nature par défaut du greffe : lot 15). Non corrigé.

## 4. Compilation et bancs (lot 27, nuit du 21 au 22/12/2026)

**Comment.** Copie du lot, `8cc4189c` = main `b7168fd5` + origin `4e54a03c` (qui ne touche que l'écran des modèles de courriers :
`Pont\EcranModelesCourriers.cs` et `web\src\ecrans\…`). `.\compiler.ps1` : **code 0** (application, serveur, écrans React). `.\tests.ps1`
complet dépasse les 2 h qu'une tâche de fond peut durer ici (décision du lot 26) : il a été joué **filtre par filtre**, chaque banc une fois et
une seule, dans l'ordre de `tests.ps1` — 107 appels `.\tests.ps1 <nom>` (`CopieCheck` couvre aussi `CompleterCopieCheck`, `GedCheck` couvre
`EditionsGedCheck` et `PersistanceGedCheck`, `ServeurCheck` couvre `JarvitelServeurCheck`), puis `.\tests.ps1 Vitest` et `.\tests.ps1 Node`.
Lanceur et journaux hors dépôt : `%TEMP%\lot27\suite.ps1`, `%TEMP%\lot27\suite\<filtre>.txt` et `.exit` (code, durée, heure, bancs d'autres
copies présents). Le lanceur de fond a été arrêté à sa limite de 2 h (01:32, après `SimuEdiCheck`) ; la fin a été jouée au premier plan.

**Le SQL de dev cette nuit — cause mesurée des délais dépassés.** Deux autres suites complètes ont tourné en même temps (copie
`run-e8c4e212fd63-1` de 23:04 à 23:36 ; copie `run-8b491e141b17-1` à partir de 01:50). Le SQL Docker n'avait que **377 Mo de mémoire de
travail** (« Maximum Workspace Memory » ; cible 2 026 Mo, dont 1 281 Mo pris par la gestion de **60 bases**, parmi lesquelles **57 bases
`rigv3_banc_*` abandonnées** par des bancs arrêtés, créées le 21/12 à l'heure du SQL, en UTC : 2 à 08:32, 54 de 18:05 à 19:45 (des
`SoclePassageCheck`), 1 à 22:32 ; `MSSQL_MEMORY_LIMIT_MB=4096`). L'insertion en masse des
bancs de copie (`CopieCheck`, `CompleterCopieCheck`, `Recopie*Check`) demande **385 Mo** : elle attend sans fin (`RESOURCE_SEMAPHORE`), et
toutes les requêtes qui passent derrière, dont la création de la base jetable de chaque banc (`Base\BaseJetable.cs:100`), tombent en délai
dépassé. Vu dans `sys.dm_exec_requests` : session 68 (`CopieV2` de l'autre suite, client mort, port libre : **arrêtée par `KILL 68` à 00:01**
après vérification ; elle n'annulait qu'une insertion dans une base de banc jetable), puis RecopieReprise (le mien, 00:45), RecopieRetour (le
mien, 00:58), CompleterCopie (02:08), Copie (02:19) et RecopieFiches (03:06) de l'autre suite. Le dépôt nettoie ces bases abandonnées
(`BaseJetable.SupprimerRestesAsync`, `Base\BaseJetable.cs:105-122`), mais seulement après 24 h : pas avant le 22/12 à 18:05 UTC (19:05 à Paris) pour la plupart. Les supprimer
plus tôt, ou donner plus de mémoire au SQL de dev, est une décision d'arthur.lepley ; ce lot ne l'a pas prise.

Les 10 bancs tombés **par ricochet** ont été rejoués quand aucune requête n'attendait de mémoire (`%TEMP%\lot27\attendre.ps1`) : **verts**
`AnalyseDcaStockageCheck`, `BaseJetableCheck`, `CommandesWebCheck`, `EcransGeneresBaseCheck` (284 s), `EcransMainBaseCheck`,
`TransverseCourriersCheck`, `TransverseDemandesCheck`, `TransverseEntreprisesAgentsCheck`, `TransverseExportsCheck` ; `EchangesCheck` rouge
pour ses propres causes (ci-dessous).

**Résultat : `.\tests.ps1` complet rend 1.** Sur 111 bancs .NET : **92 verts, 18 rouges, 1 non rejoué** (SoclePassageCheck) ; `WebVitest`
**2 230 tests, code 0** ; `NodeOutils` **22 tests, code 0**. Durée cumulée des bancs : 7 531 s. Verts notamment : tous les bancs des lots de
ce plan sauf deux (TransverseAccueil, TransverseRecommandes, ci-dessous), `ApercuEditionCheck` (714 s ; Word a tenu cette fois),
`EcransGeneresBaseCheck`, `EcransMainBaseCheck`, `OngletsCheck`, `SaisieCheck`, `SimuEdiCheck`, `GedCheck`, `ActualitesCheck`, `CharteCheck`.

| Banc | Échecs | Cause (preuve) | Depuis | Qui peut la lever |
| --- | --- | --- | --- | --- |
| **TransverseAccueilCheck** (lot 3) | 1 : **EXP-013 CA04** | **REF-001** : vert sur main `e67b938f` (sans REF-001), rouge sur `3d530dcb` (la fusion du lot 29 qui le fait entrer), même banc rejoué dans une copie séparée. Hypothèse sur le mécanisme : une requête d'alerte lit maintenant `ref.MenuSousMenuProcessus` (`Serveur\Socle\EcransMain\LectureAlertes.cs`, `114904f0`), que les migrations créent dans la base du banc : elle compte 0 au lieu d'échouer, et le banc attend « sans compte » pour toutes les autres. Le 2e échec de la suite (TRA-018 CA05, à 01:56) venait de l'heure : alerte posée à `maintenant − 2 h` (`Program.cs:184`), donc la veille ; **vert rejoué à 02:00** | lot 29 | jeu du banc à porter sur le modèle `ref` : le chef du plan (code d'un lot, pas de ce lot) |
| **TransverseRecommandesCheck** (lot 8) | 1 : **TRA-010 CA01** | **REF-001** : le jeu remplit `v2.INFO_GREFFE` (`tests\TransverseRecommandesCheck\Program.cs:188-191`), l'expéditeur et le n° Coclico se lisent dans `ref.InformationGreffe` (`Serveur\Socle\Editions\GreffeEditions.cs:53-56`). Vert sur `e67b938f`, rouge sur `3d530dcb` | lot 29 | idem |
| EditionsCheck | 383 / 684 | les 353 du lot 26 (base V3 de dev incomplète, poste, 55 comparaisons non tranchées), **+30** comparaisons de bordereaux et factures : le code du greffe sort vide (DataMatrix « AB\|G-/T-DEPOT-ACTE/… » au lieu de « AB\|G-9995/… ») : `GreffeEditions.CodeGreffeAsync` lit `ref.InformationGreffe` depuis REF-001, et **les 40 tables `ref.*` de la base V3 de dev sont vides** (relu : `ref.InformationGreffe` 0 ligne, `v2.INFO_GREFFE` 1 ligne, 9995) | lot 29 | reprise des référentiels REF-001 sur la base V3 de dev (R. VILAIN) ou `.\donnees-dev.ps1 -Refaire` (arthur.lepley) ; les 55 : plan-e7d4ca9f |
| EchangesCheck | 11 | les 5 du lot 26 (démat 2 dépôts et INPI 1 acte absents de la copie de dev ; BODACC CBC `df33255ff` ; oracle des retours LRAR `1e3f39e7c`) **+6** : INPI « Forme juridique non reconnue » (`Serveur\Socle\Echanges\InpiFormalites.cs:350` lit `ref.FormeJuridique`, vide en dev) ; 5 contrôles BODACC (DPC neuve, sûreté) : même origine probable, **non prouvée** | lot 29 | R. VILAIN (plan-e9308773, REF-001) |
| ModeleV3Check | 1 (40 écarts) | banc né sur origin le 21/12 à 17:03 (`44023c60`, R. VILAIN) après les migrations SED et TRA de ce plan : 38 colonnes `varchar`/`datetime` dans `sed.*` (36) et `tra.*` (2), 2 clés étrangères sans index (`sed.CourrielDocument.IdCourriel`, `sed.RegistreChronologique.IdCle`). Migrations jouées = figées : une nouvelle migration est à décider. **Levé au lot 33 (22/12)** : `Base\migrations\SED-900_regles-modele.sql` et `TRA-900_regles-modele.sql` convertissent ces 38 colonnes en gardant les lignes (`nvarchar`, `datetime2(3)`) et posent les 2 index ; `.\tests.ps1 ModeleV3Check` vert, rouge sans elles (les mêmes 40 écarts) ; détail dans `editions-envoi.md`, `editions-ged.md`, `editions-exploitation.md`, `editions-chronologique.md` et `transverse-demandes.md` | lot 29 | levé (lot 33) |
| LecturesV2Check | 7 | plafonds des lectures de l'ancienne organisation (lot 26) | lot 26 | R. VILAIN (plan-ed72ac5b) et le chef |
| CouvertureV2Check | 4 | les 3 du lot 26 (inventaire relevé sur une V2 antérieure au 14/09) **+1** : `dependances-v2.md` ne connaît pas `Serveur\Import\JournalImport.cs`, `MoteurImport.cs`, `RapportImport.cs` (`110c2d4a`, R. VILAIN, 21/12 17:29) | lot 29 | R. VILAIN |
| SansV2Check | 1 | même cause : `Serveur\Import\*.cs` nomme la base V2 sans être dans `dependances-v2.md` | lot 29 | R. VILAIN |
| SocleSupervisionCheck | 1 | SOC-017 CA03 : exception avalée dans `Serveur\Import\MoteurImport.cs:190` (`110c2d4a`) ; vert au lot 28 | lot 29 | R. VILAIN |
| ParcoursCompletCheck | 28 lignes (172/200) | les 25 du lot 26 (22 écrans Expresso, OUVERTURE_DOSSIER, PROC_PREMIERS_PAS, PROC_TOUCHES) et les 2 du lot 29 (PROC_MODELES_COURRIERS, PROC_ORDOJC) ; **+1, PROC_ARTEDITTARIF, à cause de l'heure** : l'écrivain date le titre à l'heure locale, le contrôle du jeu compare à `GETDATE()` du SQL, en UTC (rouge à 00:26, **vert rejoué à 02:48**, « 1/1 lignes vertes ») | lots 26, 29 | lots Expresso ; R. VILAIN et arthur.lepley (écrans d'aide) ; plan-2e5c5f29 (`Jeux\PROC_ORDOJC.gestes`) |
| NumerotationSeriesCheck | 1 | `GENERER_NUMERO` de RIG_DEV sans `e806f8fee` | lot 19 | DBA d'Amitel |
| SocleIdentiteCheck | 2 | SOC-001 CA08 : `VIDB_PWD_BD`, `VIDB_PWD_DIRECT` (REC-013) | lot 19 | R. VILAIN et arthur.lepley (choix A/B/C, `phase-3-bancs.md`) |
| CompleterCopieCheck, CopieCheck, RecopieFichesCheck, RecopieRepriseCheck, RecopieRetourCheck, RecopieTransfertCheck | plantage (délai SQL) | la mémoire de travail du SQL de dev (ci-dessus). Leur propre insertion en masse a été vue en attente pour RecopieReprise et RecopieRetour (les miens), et pour Copie, CompleterCopie et RecopieFiches (les mêmes bancs de l'autre suite) ; RecopieTransfert : même signature, non observé. Non rejoués : chacun bloque 11 min la file de tout le monde | cette nuit | arthur.lepley : bases abandonnées supprimées avant 24 h, ou plus de mémoire au SQL de dev ; puis les rejouer |
| SoclePassageCheck | **non rejoué** | 48 à 96 min et une vingtaine de bases créées, alors que la file du SQL était bloquée par les Recopie* de l'autre suite (03:00-03:45) ; un passage interrompu laisse des bases abandonnées, ce qui a causé cette saturation. Son rouge connu ne passe pas au vert sur ce poste : SOC-022 CA01, carnet absent (lots 19 et 26) | — | le poste du carnet |

**Deux critères de ce plan sont cités par un banc mais rouges sur main** : TRA-010 CA01 et EXP-013 CA04. La règle de la mesure (§ 1) ne
regarde que la citation : elle les compte faits. Ils le redeviennent quand les jeux de leurs bancs passeront au modèle `ref`.

**`.\tests.ps1 Editions` (critère des lots 1 et 22), pris à la lettre : rouge.** Le filtre `*Editions*` joue 8 bancs : `EditionsCheck`,
`EditionsChronologiqueCheck`, `EditionsEnvoiCheck`, `EditionsExploitationCheck`, `EditionsGedCheck`, `EditionsImpressionCheck`,
`EditionsMoteurCheck`, `EditionsSuiviCheck`. `EditionsCheck` est rouge (ci-dessus ; rejoué par la commande elle-même à 02:53 : « ROUGE : 384
échec(s) sur 667 contrôles »), et `tests.ps1` rend 1 dès qu'un banc est rouge (`tests.ps1:197-198`). Les 7 autres, dont `EditionsMoteurCheck`
(le moteur du lot 1), sont **verts** dans la suite. Ce passage à la lettre a été coupé par ma limite de 10 min pendant `EditionsMoteurCheck`,
avant sa ligne de bilan ; son code ne pouvait pas être 0.

**Nouveaux rouges depuis le lot 29, tous venus de trois commits d'origin du 21/12 entrés dans main par le lot 29** : REF-001 (`114904f0`,
tables `ref`), `Serveur\Import` (`110c2d4a`) et les règles du modèle V3 (`44023c60`). Aucun ne vient du code d'un lot de ce plan, ni de ce lot.

## 5. Les captures des notices, au dépôt

Les notices de ce plan citaient leurs captures dans `%TEMP%` du poste (`C:\Users\arthur.lepley\AppData\Local\Temp\lot*\`), que rien ne
garde. Le lot 27 a copié **celles qu'une notice cite** dans `docs\reconstruction\captures\`, sous le nom `lotNN-<nom d'origine>.png`, et
remplacé chaque citation par un lien relatif vers `captures\lotNN-….png`, une seule modification par notice.

| Lot | Notice | Copiées de | Captures |
| --- | --- | --- | --- |
| 1 | `editions-moteur.md` | `%TEMP%\lot1-sed\` | 2 (`lot01-choix-clair`, `lot01-choix-sombre`) — la notice disait « captures en clair et en sombre » sans chemin : retrouvées à la date du lot (18/12, 17:25 et 17:28), **relues** ici (2022B02133 Bellevision, « Certificat de faillite » pour Maître Jean MANDATAIRE, « Aucun changement à enregistrer. 1 document produit. ») |
| 3 | `transverse-accueil.md` | `%TEMP%\lot3-accueil\captures\` (dossier cité) | 15 (`lot03-1-accueil` à `lot03-15-retour`) |
| 4 | `transverse-references.md` | `%TEMP%\lot4-r3\captures\` | 4 |
| 10 | `transverse-entreprises-agents.md` | `%TEMP%\lot10-run707\e*.png` (motif cité) | 13 |
| 11 | `transverse-exports.md` | `%TEMP%\lot11-tra026\` | 3 |
| 12 | `editions-suivi.md` | `%TEMP%\lot12\` | 10 |
| 13 | `editions-impression.md` | `%TEMP%\lot13\` | 9 |
| 14 | `editions-envoi.md` | `%TEMP%\lot14\` | 7 |
| 15 | `editions-ged.md` | `%TEMP%\lot15\captures\` | 6 |
| 22 | `phase-3-reunion-origin.md` | `%TEMP%\lot22\` | 4 — citées sans chemin (« nouvel accueil », « Comptes annuels ») ; retrouvées à la date du lot (20/12, 09:48), `lot22-dca-ligne` **relue** ici (6 étapes dont « Réclamation ou refus », « Saisies du greffe » 200 lignes, « Visualiser ») |
| 23 | `transverse-courriers.md` | `%TEMP%\lot23-captures\` | 4 (barre « Écrire » ouverte et aperçu du PDF, clair et sombre) — citées sans chemin, retrouvées par leur nom |

**77 copiées, 0 disparue** parmi celles que les notices citent. Contrôles : les 77 copies sont identiques octet pour octet à leur source
(empreinte SHA-256) ; les 77 liens des notices vers `captures\` mènent à un fichier présent (0 lien mort) ; plus aucune notice de ce plan
ne cite une capture sous `%TEMP%`. Déjà au dépôt avant ce lot : `tra-009-012-recommandes-*` (lot 8), `tra-019-dock-*` (lot 21),
`phase-3-parcours-*` (lot 18), `phase-3-parcours2-*` (lot 24).

Non copiées, et pourquoi :
- **Lots 2, 5, 6 et 7** : leur notice décrit la preuve à l'écran en texte et **ne cite aucune capture**. Des captures de ces lots existent
  sous `%TEMP%` (`lot2-cap\` 28, `lot5\` 12, `lot6-captures\` 11, `lot7-captures\` 24), mais aucune notice ne dit laquelle prouve quoi :
  les citer serait ajouter une preuve que le lot n'a pas écrite.
- **Notices d'autres plans** (`socle-chaines.md`, `socle-courriels.md`, `socle-droits.md`, `socle-exploitation.md`, `socle-identite.md`,
  `recopie.md`) : leurs captures sont sur le poste de R. VILAIN (`C:\Users\raphael.vilain\Documents\Autowin\refonte-rig\captures\`),
  absent de celui-ci.

## 6. Ce qui reste à valider avec un greffe

Chaque notice de lot a sa section « Écarts nommés (codé comme RIG v2, à valider) » ; en voici l'essentiel, par sujet.

| Sujet | À valider | Notice |
| --- | --- | --- |
| Le carnet | les 252 critères sont numérotés par les lots, à recaler sur `R\carnet` ; SED-012 et SED-014 ; la mesure `avancement_carnet.py` elle-même | toutes |
| Les documents | la V3 produit un **PDF**, RIG v2 un `.doc` à retoucher dans Word ; seuls `FUSION_RIG` et `FUSION_ASPOSE` ; images de fusion, datamatrix et codes-barres non posés ; extracteur `PROC_COLL` partiel ; mise en page approchée ; deux moteurs, point d'entrée à choisir (lot 22) | `editions-moteur.md`, `phase-3-reunion-origin.md` |
| Les courriers | le destinataire proposé pour un dossier RCS (§ 3.3) ; le corps du courrier libre saisi à l'écran, que la maquette `LOT2_COURRIER_LIBRE` de RIG_DEV n'imprime pas | `transverse-courriers.md` |
| Le courriel | simulé (boîte de dépôt, lien `file:///`) ; en production le paramètre `LIEN_PIECE_JOINTE_MAIL_GREFFE` ; « Relancer » envoie aussitôt ; relance automatique éteinte sans `NB_RETRY_ENVOI_MAIL` (absent de RIG_DEV) | `editions-envoi.md` |
| L'impression | simulée (un PDF par envoi) ; imprimée à la demande dans le geste | `editions-impression.md` |
| La GED | fichier dans `v2.GED_RIG`, pas dans VidiGED ; document produit classé « Validé » à la nature par défaut ; la diffusion ne crée pas la demande par entité de RIG v2 ; pas d'écran des documents GED d'un dossier RCS | `editions-ged.md` |
| Le suivi des documents | seuls les documents produits sont listés ; critères de la File des éditions non repris | `editions-suivi.md` |
| Le registre chronologique | signature ECDSA chaînée de la V3 au lieu de CertSign ; ni `REGISTRE_AUTHENTIQUE` ni `INSRC_ID_RGAUT` ; maquette de la V3 ; pas d'écran REGR | `editions-chronologique.md` |
| L'outre-mer et la purge | heures d'ouverture et fenêtre de la purge de nuit (hypothèses) ; sort d'une demande gardée | `editions-exploitation.md` |
| Les arrivées, demandes, affaires | règles de RIG v2 reprises, écarts nommés dans chaque notice | `transverse-arrivees.md`, `-demandes.md`, `-affaires.md` |
| L'accueil et les droits | les codes `PROC_…` du menu ne sont pas des fonctions de RIG_DEV : sur ces données, ni le menu ni la barre ne grisent personne | `transverse-accueil.md`, `socle-droits-gestes.md` |
| La coexistence avec RIG v2 | la recopie V3 → V2 ne porte que les fiches `rec.*` et les tables de `Serveur\Recopie` | `transverse-entreprises-agents.md` |
| Réglages, références, exports, recommandés | écarts nommés dans chaque notice | `transverse-reglages.md`, `-references.md`, `-exports.md`, `-recommandes.md` |

## 7. Ce qui ne se fait pas depuis ce poste

- `avancement_carnet.py` et le carnet `R\carnet` (absents) ; la comparaison des critères au carnet ; SED-012 et SED-014.
- Déployer `GENERER_NUMERO` sur RIG_DEV : ce poste n'écrit pas sur SQL-DEV.
- Un vrai courriel, une vraie impression : simulés hors production.
- Un parcours sur des dossiers complets : la copie de dev garde 200 lignes par table (§ 2.2, FORMABUZZ).
- Les captures des notices d'autres plans (§ 5).

## Annexe — le script de la mesure de remplacement

Le script est le fichier **`docs\reconstruction\phase-3-mesure.py`** (il n'est plus recopié ici : une seule source). À lancer par
`python -I docs\reconstruction\phase-3-mesure.py [dossier du dépôt]` (par défaut le dépôt qui le contient) ; il lit, n'écrit rien ; code 0 si
les 46 stories sont faites, 1 sinon. Différences avec la version du lot 18 : le code de sortie ; la ligne de résumé nomme les stories
restantes et compte les critères déclarés et cités.
