# Phase 3 — bilan : verdict, suite complète, mesure, parcours (réécrit au lot 38)

Plan « Reconstruction de RIG — phase 3 : socle commun des métiers et documents » (`plan-78e3a1ea`, fil chef `conv-892`), poste
d'arthur.lepley. Écrit au lot 18 (21/12/2026), repris aux lots 27 et 31, **réécrit d'un seul tenant au lot 38** (fil `conv-958`,
22/12/2026, 10:47-14:05) après les objections du juge final : suite complète non rejouée depuis le lot 27, EditionsCheck et EchangesCheck
non rejoués depuis le lot 31, sections qui se contredisaient, lots 32 à 37 absents. Sauf mention d'un autre lot, tout est mesuré sur
**`main` 9d292089** (lots 32 à 37 compris ; à 10:47, `main` avait 105 commits d'avance sur `origin/main` et 0 de retard), dans la copie
`run-f53753470d8b-1`. `main` a reçu ensuite f709366d (2 commits du plan-2e5c5f29 : `docker-compose.yml`, jeu `Jeux\Apres\PROC_DCA_INJ`,
aucun code de l'application ni du serveur), pris en avance rapide à 13:37 ; les deux bancs corrigés au § 1.4 ont été rejoués sur cet état.

## Verdict : partiel

**Tenu**
- `.\compiler.ps1` : **code 0** (application, serveur, écrans React) sur 9d292089 (10:49), puis sur f709366d avec les corrections du § 1.4 (13:38).
- `.\tests.ps1` complet **rejoué en entier** sur 9d292089 : 114 bancs .NET, `WebVitest`, `NodeOutils`, seul sur le SQL de dev (§ 1.1).
  **Code 1 : 13 bancs rouges sur 114** (101 verts) ; `WebVitest` **2 320 tests, code 0** ; `NodeOutils` **22 tests, code 0**. Chaque rouge a sa
  cause prouvée et le nom de qui peut la lever (§ 1.3).
- **Deux rouges venaient d'une erreur de ce plan** — un jeu et une sonde de banc restés sur l'ancien modèle aux réunions d'origin des lots 32
  et 37 : **corrigés ici**, bancs rejoués, lignes vertes (§ 1.4). **Deux rouges touchent encore du code de ce plan et sont nommés comme tels** :
  `LecturesV2Check` (lectures de l'ancien schéma `v2` au-dessus de plafonds posés après coup sur origin : une décision de modèle) et la ligne
  PROC_RCS_RAPP d'`EcransGeneresBaseCheck` (écran TRA-015 que le chantier RCS-004 d'origin n'a pas encore porté) (§ 1.3, § 6).
- EditionsCheck et EchangesCheck rejoués seuls puis dans la suite, comptes avant/après et cause de chaque famille d'échecs (§ 1.2).
- Mesure : `python -I docs\reconstruction\phase-3-mesure.py` → **code 1** : 46 stories, **44 faites**, 2 restantes (SED-012, SED-014) ;
  **256 critères déclarés, 256 cités** par un banc ; TRA-015 est comptée faite alors qu'une ligne de son banc est rouge (§ 2). Le script
  ne lit plus les binaires des bancs (`binverif`), même résultat (§ 2).
- Lots 32 à 37 (réunion d'origin, modèle `sed`/`tra`, identité du greffe, heure du greffe, verrous, étiquettes) livrés avec leurs preuves
  (§ 3) ; parcours de bout en bout joué à l'écran (lots 18, 24, 31 ; § 4) ; 160 captures de ce plan au dépôt, toutes citées (§ 5).

**Non tenu**
- `.\tests.ps1` à 0. Les 13 rouges viennent de la copie de dev partagée, d'évolutions de RIG v2 non reprises, de commits et bancs d'origin
  (R. VILAIN), du poste, ou d'une décision à prendre (§ 1.3).
- SED-012 et SED-014 : aucun critère, aucun lot, aucun banc ; le carnet `R\carnet` est absent de ce poste (§ 2, § 6).

## 1. La suite complète (lot 38)

### 1.1 Comment elle a été jouée

- Une tâche de fond s'arrête à 2 h ici, et la suite les dépasse (décision du lot 26). Elle a été jouée par `%TEMP%\lot38\partie.ps1`, qui
  lance pour chaque banc, dans l'ordre de `tests.ps1` (`Sort-Object Name`), **les mêmes commandes que `tests.ps1`** (`dotnet build
  -p:OutputPath=tests\<banc>\binverif\…`, puis l'exe du banc ; code de sortie = verdict), un banc une fois et une seule. Partie 1 : bancs 0
  à 94 (`ActiviteCheck` … `SocleLivraisonCheck`), 10:55-13:06, en deux tâches — mon lanceur a été arrêté à 12:33:38, entre la fin de
  `RecopieRepriseCheck` et la compilation de `RecopieRetourCheck`, pour qu'aucun banc ne soit coupé à la limite de 2 h pendant qu'il tient
  une base, puis repris au banc 76. Partie 2 : bancs 95 à 113 (`SoclePassageCheck` … `VisibiliteRechercheCheck`), 13:07-13:36 ; puis
  `.\tests.ps1 Vitest` (13:36) et `.\tests.ps1 Node` (13:37). Durée cumulée des bancs .NET : 9 546 s. Journal par banc :
  `%TEMP%\lot38\suite\<banc>.txt` et `<banc>.exit` (code, durée, heure, nombre d'`ECHEC`, autres `*Check` présents).
- **Seul sur le SQL de dev** : `Get-Process *Check` vide avant chaque partie ; le champ « autres `*Check` » est vide dans les 114 `.exit`.
- **Mémoire du SQL de dev**, lue en lecture seule (`sqlcmd -K ReadOnly` : `sys.dm_exec_query_memory_grants`,
  `sys.dm_exec_query_resource_semaphores`, compteurs du gestionnaire de mémoire, `sys.databases`) avant chacun des 8 bancs de copie et
  avant `SoclePassageCheck` (`%TEMP%\lot38\suite\<banc>.memoire.txt`). Le conteneur `rigv3-sql` tourne depuis le 22/12 08:04 avec
  `MSSQL_MEMORY_LIMIT_MB=6144` (15d9cb3d, plan-2e5c5f29 ; 4096 au lot 27). Mesuré : mémoire de travail maximale de **2 796 à 3 546 Mo** (377
  au lot 27), **de 2 656 à 3 368 Mo disponibles**, **0 demande en attente** à chacune des 9 mesures, **74 bases `rigv3_banc_*`** laissées par des bancs coupés (du
  21/12 18:05 au 22/12 06:31 ; 81 bases en tout). La mémoire ne manque plus : les 8 bancs de copie sont allés au bout (§ 1.3). Ce lot n'a
  supprimé aucune base ; `BaseJetable` retire seule les restes de plus de 24 h (`Base\BaseJetable.cs:105-122`).
- **Ce que la suite a changé dans la copie de dev partagée** (`rigv3_rep_RIGDEV_v3_20261204_110028`). `AnalyseDcaStockageCheck` y joue
  toute migration nouvelle (`MigrationCopieDevAsync` ; décision du lot 15). À 11:02, il a joué les 9 que cette copie n'avait pas
  (`rigv3.Migration`, relu) : SED-900, SOC-029, REF-002, TRA-017, TRA-900, PCOL-002, RCS-002, RCS-003, RCS-004. Relu ensuite en lecture
  seule : 30 tables `ref`, toutes avec des lignes (REF-002 recopie les siennes) ; **`rcs.Identite`, `rcs.Adresse`, `rcs.Personne` et
  `rcs.ReglageDiligence` à 0 ligne** (RCS-002 à 004 les créent, seul l'import les remplit) ; `ref.DateTravail.Libelle` à NULL (REF-002 retirait
  la colonne, TRA-017 la remet, l'import la remplit). Ces données reviennent par l'import de `donnees-dev.ps1` (étape « données », comme au
  lot 31, § 4.1) : geste d'arthur.lepley sur la base partagée, non fait ici. Jusque-là, l'écran de dev montre des dossiers sans raison
  sociale ni adresse.

### 1.2 EditionsCheck et EchangesCheck, avant et après

| Banc | Lot 27 (21/12, 23:59) | Seul, lot 38 (10:50-10:54) | Dans la suite, lot 38 (après les 9 migrations) |
| --- | --- | --- | --- |
| `EditionsCheck` | code 1 : 383 échecs / 684 contrôles | code 1 : **269 / 292** | code 1 : **343 / 650** (11:35, 378 s) |
| `EchangesCheck` | code 1 : 11 échecs | code 1 : **10** | code 1 : **5** (11:23, 184 s) |

**EditionsCheck seul (269 / 292) n'était pas un progrès** : 7 sections s'arrêtaient sur la copie de dev sans les migrations d'origin —
« Invalid column name 'Libelle' » (bordereau LRAR, factures, Kbis), « 'LibelleDeveloppe' » (modèles `.html`), « Invalid object name
'rcs.Identite' » (documents Word, circuit du document) — et 358 contrôles ne se jouaient pas. Après les migrations, les sections vont au
bout. Les **343** de la suite, ligne par ligne (`%TEMP%\lot38\suite\EditionsCheck.txt`) :

| Famille | Échecs | Cause | Qui |
| --- | --- | --- | --- |
| « absent de la base V3 » / « compléter la copie de dev » | 284 | lignes que la copie partielle de RIG_DEV n'a pas : 252 (126 XML, 126 documents) pour les modèles `.html` des processus judiciaires (demandes d'édition 4448163, 4432702, 4270802… : 0 ligne dans `v2.DEMANDE_EDITION` de la copie, relu), 13 factures (dont une « adresse introuvable » : `Serveur\Socle\Editions\Facture.cs:557-563` lit `rcs.Adresse`, à 0 ligne, § 1.1), 6 avis AGS, 6 bordereaux CDCA, 3 Kbis, 4 autres | arthur.lepley : import ou `.\donnees-dev.ps1 -Completer` |
| poste | 14 | `C:\RIG\Reda\3801\Editions` absent (« Gabarit REDA absent pour ce greffe », 5) ; décision 449921 et facture de la demande D2630400685 absentes de la copie (minutes REDA 7, circuit du document 2) — les 14 « poste » du lot 26 | arthur.lepley |
| comparaisons V2/V3 non tranchées | 45 | les familles du lot 26 (`phase-3-bancs.md`) : `LOT2_ENVOI_FORMA_RCS` 15, bordereaux CDCA 20 (dont « Personne » et « Adresse » sans valeur côté V3 : `rcs.Identite`, `rcs.Adresse` à 0 ligne), Kbis 7, factures 2 (aucune facture V3 à comparer), extraction LRAR 4435276 1 | R. VILAIN (éditions d'origin, plan-e7d4ca9f) |

Les **+30 du lot 27** (code du greffe absent des DataMatrix, `ref` sans ligne) ont disparu : bordereau LRAR 8 → 1 échec. Aucune de ces 343
lignes ne met en cause le moteur du lot 1 ni les lots 34 et 35 : `EditionsMoteurCheck` (37 contrôles), `EditionsSuiviCheck`,
`EditionsGedCheck`, `EditionsEnvoiCheck`, `EditionsImpressionCheck`, `EditionsChronologiqueCheck` et `EditionsExploitationCheck` sont
**verts** dans la même suite.

**EchangesCheck : 10 → 5, cause prouvée.** Les 5 contrôles BODACC « DPC neuve » (×2) et « sûreté » PCL (×3), que le lot 27 disait « même
origine probable, non prouvée », **passent dès que la copie de dev a REF-002** : le banc recopie `ref.TypeGreffe`, `Greffe`,
`FormeJuridique`, `TypeVoie`, `Departement`, `Commune` et `Pays` de la copie de dev par leurs colonnes communes
(`tests\EchangesCheck\Bodacc.cs:638-641`, `CopierLignes` :1437-1442) ; sans REF-002, `LibelleExhaustif`, `LibelleDeveloppe` et
`CodeGreffeBodacc` (lus par `Serveur\Socle\Echanges\BodaccBordereau.cs:112-151` et `:294-302`) n'existaient pas dans la copie et
arrivaient NULL. Même code : rouges à 10:51, verts à 11:23, après les migrations de 11:02. L'échec INPI « Forme juridique non reconnue » du
lot 27 avait disparu dès l'import du lot 31. **Restent les 5 du lot 26** : démat (12 des 14 dépôts du jeu dans la copie de dev), INPI
(acte 1956558 absent de la copie), témoin LRAR de RIG v2 qui ne compile plus
(`D:\RigApplication\Source\Outils\DLL\RigMetier\Edition\LrarInfo.cs(396,13)` : `DossierRCS` introuvable, évolution `1e3f39e7c`), BODACC
V3 = V2 ×2 (écarts ligne 21 à 23, caractère 31 : évolution CBC `df33255ff`).

### 1.3 Les rouges de cette suite

| Banc | Échecs | Cause prouvée | Depuis | Qui peut la lever |
| --- | --- | --- | --- | --- |
| `AnalyseDcaJarvitelCheck` | 10, puis arrêt (code -532462766) | section C (10:57, avant les migrations) : la copie de dev n'avait pas `rcs.Identite` → `dca-a-traiter` en erreur 500 « Invalid object name 'rcs.Identite' » (`Serveur\Socle\Greffes\LectureV2.cs:42` via `ModuleEcransGeneres.cs:54`) ; section D (base jetable restaurée de la copie, RCS-003/004 jouées sur elle) : `rcs.Identite` à 0 ligne → « Aucun client n'est proposé » (`FacturationV2.cs:661` ; le siège se lit dans `rcs.Identite` depuis d3fe8fcf, `:919-923`), 9 contrôles en chaîne, puis l'exception non rattrapée du banc (`tests\AnalyseDcaJarvitelCheck\Program.cs:475`). Vert au lot 27 | d3fe8fcf (22/12 06:26) | arthur.lepley : import de la copie de dev ; R. VILAIN : RCS-004, et le banc qui s'arrête au lieu d'écrire un échec (plan-d1e0a60a) |
| `CouvertureV2Check` | 3 | inventaires `ecrans.md` (33 codes `PROC_`), `traitements.md` (EdiRsm, EdiSerpent), `editions.md` (77 maquettes) relevés sur une V2 antérieure au 14/09 ; le 4e du lot 27 (`Serveur\Import` absent de `dependances-v2.md`) est levé (lot 32) | lot 26 | R. VILAIN |
| `EchangesCheck` | 5 | § 1.2 : démat et INPI (copie de dev) ; témoin LRAR de RIG v2 (`1e3f39e7c`) ; BODACC CBC ×2 (`df33255ff`) | lot 26 | R. VILAIN (plan-e9308773) ; arthur.lepley (copie de dev) |
| `EcransGeneresBaseCheck` | 11 ; **4** après le § 1.4 | PROC_GESTDATE (7) : **jeu de ce plan**, corrigé (§ 1.4). PROC_RCS_RAPP (4) : d3fe8fcf a passé les entreprises « X2 DU BANC » et « MENTION DU BANC » du jeu `PROC_CINS.sql` de `rec.Entreprise` à `rcs.Identite` ; le lecteur du rapprochement, **code de ce plan** (`Serveur\Socle\EcransGeneres\LecteurRapprochementEntreprises.cs:52-59`, lot 10, TRA-015), lit encore `rec.Entreprise` : 6 lignes au lieu de 10 ; ce jeu cite TRA-015 CA02 à CA06 | d3fe8fcf | R. VILAIN avec le chef du plan : porter le rapprochement sur RCS-004 (§ 6) |
| `EditionsCheck` | 343 / 650 | § 1.2 : 284 copie de dev, 14 poste, 45 comparaisons non tranchées | lot 26 | arthur.lepley ; R. VILAIN (plan-e7d4ca9f) |
| `LecturesV2Check` | 7 | **code de ce plan, nommé comme tel** : le banc, né sur origin après les lots du plan (plan-ed72ac5b, 21/12), plafonne les lectures de l'ancien schéma `v2` par domaine ; les lectures au-dessus des plafonds sont surtout celles des routes de ce plan (`Serveur\Socle\Accueil`, `Affaires`, `Arrivees`, `Chronologique`, `Comptes`, `Courriers`, `Demandes`, `Editions`, `EnvoiDocuments`, `Entreprises`, `Exploitation`, `Ged`, `Impression`, `Recommandes`, `References`), construites quand la règle du plan était de lire les tables de RIG v2 | lot 26 | décision : inscrire ces lectures ou les porter vers `ref`/`rcs`/`pcol` — R. VILAIN et le chef du plan |
| `NumerotationSeriesCheck` | 1 | `GENERER_NUMERO` de RIG_DEV sans le correctif V2 `e806f8fee` | avant le plan | DBA d'Amitel |
| `ParcoursCompletCheck` | 29 (172/201) ; **27** après le § 1.4 (174/201) | 2 lignes Commandes web : **sonde de ce plan**, corrigée (§ 1.4). Les 27 du lot 29 : 22 écrans Expresso sans geste prouvé, `OUVERTURE_DOSSIER` (voulu : rien à reproduire), `PROC_PREMIERS_PAS`, `PROC_TOUCHES`, `PROC_MODELES_COURRIERS` (sans lecture du serveur), `PROC_ORDOJC` (jeu seulement dans `Jeux\Apres\`). `PROC_RETIQ1` (lot 37) et `PROC_GESTDATE` verts | lots 26, 29 | lots Expresso ; R. VILAIN et arthur.lepley (écrans d'aide) ; plan-2e5c5f29 (`PROC_ORDOJC`) |
| `RecopieTransfertCheck` | 1 | `Serveur\Import\ReglesPersonnes.cs:41` (d3fe8fcf) nomme `situer_autre_x`, table déclarée « non reprise » (`ReglesNonReprises.cs`) : « aucune des 23 tables « non reprise » n'est nommée par le code de la V3 » | d3fe8fcf | R. VILAIN |
| `SocleIdentiteCheck` | 2 | SOC-001 CA08 et son jumeau : `VIDB_PWD_BD`, `VIDB_PWD_DIRECT` (`Base\migrations\REC-013_vidiged-base.sql`) | avant le plan | R. VILAIN et arthur.lepley : choix A/B/C du compte VidiGED |
| `SoclePassageCheck` | 2 (1 238 s) | SOC-022 CA01 : carnet absent ; SOC-026 T03 : `docs\formation\ecrans-par-metier.md:71` range « Ordonnances du juge-commissaire » sous `PROC_MJUD`, que e67b938f (plan-2e5c5f29, 21/12 22:07) a déplacé vers `PROC_ORDOJC` sans régénérer la fiche | carnet : avant le plan ; fiche : e67b938f | le poste du carnet ; plan-2e5c5f29 : `RIGV3_ECRIRE_FORMATION=1 .\tests.ps1 SoclePassage` |
| `SocleSupervisionCheck` | 1 | SOC-017 CA03 : exception avalée dans `Serveur\Import\MoteurImport.cs:213` (`110c2d4a`) | lot 29 | R. VILAIN |
| `TemoinsCheck` | 1 | banc ajouté le 22/12 à 01:05 (`c82c7d1e`, R. VILAIN) : il exige une base « figée » sur le poste (`%LOCALAPPDATA%\RigV3\temoins\jeu.json`, absent) ; la préparer : `dotnet run --project Outils\Temoins\RigV3.Temoins.csproj -- figer` (36 min, une fois) | c82c7d1e | arthur.lepley (poste) |

**Verts qu'il faut nommer**, rouges ou non joués au lot 27 : les 5 bancs de copie qui y plantaient sur la mémoire (`CompleterCopieCheck`
559 s, `CopieCheck` 58 s, `RecopieFichesCheck` 462 s, `RecopieRepriseCheck` 1 012 s, `RecopieRetourCheck` 409 s ; le 6e,
`RecopieTransfertCheck`, va au bout et reste rouge pour une autre cause) ; `SoclePassageCheck` joué jusqu'au bout ; `TransverseAccueilCheck` (EXP-013 CA04) et `TransverseRecommandesCheck` (TRA-010 CA01) ;
`ModeleV3Check` (lot 33) ; `SansV2Check`. Verts aussi : `RecopieDeuxSensCheck`, `RecopieDroitsCheck`, les 10 `Transverse*`, les 7 `Editions*` autres qu'`EditionsCheck`,
`ApercuEditionCheck` (63 s), `AnalyseDcaStockageCheck`, `EcransMainBaseCheck`, `SocleLivraisonCheck`, `VisibiliteRechercheCheck`.

### 1.4 Les deux rouges venus de ce plan, corrigés

- **Jeu `tests\EcransGeneresBaseCheck\Jeux\PROC_GESTDATE.sql`.** À la réunion d'origin du lot 32 (`919b22fd`), le jeu a pris la version de
  REF-002 (`d224b6df`), sans `Libelle`, `AncienneDateTravail` ni `EstAutomatiqueFraicheur` ; le lot 32 a rendu ces colonnes à
  `ref.DateTravail` (`TRA-017_dates-travail.sql`), pas leurs valeurs au jeu. L'écran montrait « DATW » au lieu de « RCS » et les gestes
  disaient « Mise à jour  : … » au lieu de « Mise à jour RCS : … » (7 échecs). Correction : l'insertion d'avant la réunion (`3d530dcb`),
  telle quelle. Preuve : `EcransGeneresBaseCheck` 11 → **4** échecs (les 4 de PROC_RCS_RAPP), PROC_GESTDATE vert (lignes attendues et 60
  contrôles de gestes) ; la ligne `PROC_GESTDATE` de `ParcoursCompletCheck` reste verte.
- **Sonde `tests\ParcoursCompletCheck\Sondes\CommandesWeb.cs` (`Ressort`, lot 26).** Elle posait le siège du dossier visé dans `rec.Adresse` ;
  depuis RCS-003 (d3fe8fcf), le contrôle de délivrance le lit dans `rcs.Adresse` (`Serveur\Socle\EcransMain\DecisionsCommandesWeb.cs:323-341`) :
  « Adresse de l'établissement introuvable. Confirmez le certificat choisi. », et la porte de Jarvitel n'avait « rien à valider ». La
  réunion de `main` dans la copie du lot 37 (`a68125b2`) avait gardé `rec.Adresse`. Correction : le siège dans `rcs.Adresse` (type de voie
  seulement s'il est au référentiel, pays `FRA` posé s'il manque : ce sont des clés depuis RCS-003). Preuve : les deux lignes
  `PROC_COMMANDES_WEB` vertes (« Commande SONDE-LOT7-1 validée et rattachée au dossier 2001B00002 … » ; carte de la porte « Valider 1
  commande(s) web … »), `ParcoursCompletCheck` 172 → **174/201**.
- Rejoués seuls (`Get-Process *Check` vide) sur f709366d avec ces deux corrections : `EcransGeneresBaseCheck` 292 s (13:38, y compris le jeu
  `Jeux\Apres\PROC_DCA_INJ` modifié par f709366d), `ParcoursCompletCheck` 224 s (13:43) ; journaux `%TEMP%\lot38\rejeu\`. Le rouge d'avant
  est celui de la suite, au même endroit.

## 2. La mesure du carnet

**Ce qui ne se fait pas d'ici.** `python -I R\controles\avancement_carnet.py --reste` ne se lance pas depuis ce poste :
`C:\Users\raphael.vilain\Documents\Autowin\refonte-rig` n'existe pas, et le chef du plan a décidé de ne plus le chercher. Les critères ne
sont donc pas ceux du carnet : chaque lot les a déduits des sources de RIG v2, numérotés lui-même et marqués « à recaler sur le carnet ».

**La mesure faite à la place** applique la règle du script (« une story est faite quand chacun de ses CAxx est cité « <ID> CAxx » par un
banc, `tests\` ou `web\**\*.test.tsx` ») aux critères déclarés dans les notices `transverse-*.md` et `editions-*.md`. Le script est
`docs\reconstruction\phase-3-mesure.py` (il lit, n'écrit rien) ; son code de sortie dit le résultat : 0 si les 46 stories sont faites, 1 s'il
en reste une ou si une ligne de critère n'a pas de story attribuable. **Corrigé au lot 38** : il lisait aussi `tests\<banc>\binverif\`, la
sortie de `tests.ps1` (31 Go après la suite : plusieurs minutes, et un binaire périmé pouvait garder la citation d'un critère retiré du
source) ; `binverif` rejoint `bin`, `obj` et `node_modules` dans ses exclusions. Rejoué ensuite sur f709366d : même tableau, en 1,3 s.

`python -I docs\reconstruction\phase-3-mesure.py`, lot 38, sur 9d292089 → **code 1** :

| Story | Critères | Cités | État | | Story | Critères | Cités | État |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| TRA-001 | 8 | 8 | FAIT | | SED-001 | 7 | 7 | FAIT |
| TRA-002 | 6 | 6 | FAIT | | SED-002 | 4 | 4 | FAIT |
| TRA-003 | 5 | 5 | FAIT | | SED-003 | 8 | 8 | FAIT |
| TRA-004 | 8 | 8 | FAIT | | SED-004 | 5 | 5 | FAIT |
| TRA-005 | 5 | 5 | FAIT | | SED-005 | 5 | 5 | FAIT |
| TRA-006 | 8 | 8 | FAIT | | SED-006 | 5 | 5 | FAIT |
| TRA-007 | 6 | 6 | FAIT | | SED-007 | 5 | 5 | FAIT |
| TRA-008 | 5 | 5 | FAIT | | SED-008 | 11 | 11 | FAIT |
| TRA-009 | 7 | 7 | FAIT | | SED-009 | 5 | 5 | FAIT |
| TRA-010 | 5 | 5 | FAIT | | SED-010 | 5 | 5 | FAIT |
| TRA-011 | 4 | 4 | FAIT | | SED-011 | 4 | 4 | FAIT |
| TRA-012 | 6 | 6 | FAIT | | **SED-012** | **0** | **0** | **AUCUN CRITÈRE** |
| TRA-013 | 10 | 10 | FAIT | | SED-013 | 4 | 4 | FAIT |
| TRA-014 | 7 | 7 | FAIT | | **SED-014** | **0** | **0** | **AUCUN CRITÈRE** |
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

Sortie : « 46 stories, faites : 44, restantes : 2 (SED-012, SED-014) » ; « critères déclarés : 256, cités par un banc : 256 » ; aucune ligne
de critère sans story ; aucune story hors du plan citée. 252 au lot 31 ; +1 au lot 36 (TRA-007 CA06) ; +3 au lot 37 (TRA-014 CA05 à CA07).

Le code de sortie a été prouvé des deux côtés au lot 27 sur un dépôt fictif (`%TEMP%\lot27\fixture`) : tout cité → 0 ; « SED-014 CA02 »
retiré du banc → 1 (« RESTE CA02 ») ; citation remise → 0 ; une ligne `| CA09 |` sous un titre qui nomme deux stories → 1. Le bilan du lot
18 écrivait « 44 stories, 0 restante, code 0 » : c'était faux (SED-012 et SED-014 omises, script qui rendait toujours 0), corrigé au lot 27.
SED-012 et SED-014 ne sont nommées par aucun fichier du dépôt hors de ce bilan (`git grep -E "SED-01[24]"`) : soit le carnet n'a pas ces
numéros, soit ce sont deux stories à construire — **à trancher sur le poste qui a le carnet**.

Une citation compte la story faite ; elle ne dit pas que son banc est vert. Dans la suite du § 1, les bancs qui citent des critères de ce
plan sont verts, **sauf une ligne** : le jeu `PROC_RCS_RAPP.gestes` d'`EcransGeneresBaseCheck` cite TRA-015 CA02 à CA06, et sa liste
attendue et 2 de ses blocs sont rouges depuis d3fe8fcf (§ 1.3). TRA-015 est donc comptée faite sur une ligne de banc rouge ; elle le
redevient quand le rapprochement lira `rcs.Identite` (§ 6). Les rouges de `ParcoursCompletCheck` sont des lignes d'autres plans ; la ligne
qui cite TRA-014 CA01 est verte.

## 3. Les lots 32 à 37

| Lot | Ce qu'il a fait | Preuves (relues ou rejouées au lot 38) | Commits |
| --- | --- | --- | --- |
| 32 — réunion d'origin (REF-002) | `main` réuni avec origin `d224b6df` (REF-002, modèle cible des référentiels), `e87a572d` et `844590c5` : 2 conflits tranchés par contenu, les deux ajouts gardés (`PROC_GESTDROITSEXP.attendu`, `dependances-v2.md`) ; `Base\migrations\TRA-017_dates-travail.sql` rend à `ref.DateTravail` le libellé, l'ancienne date et la fraîcheur automatique que l'écran « Dates de travail » lit ; `tests\Communs\ImportReferentiels.cs` pose l'identifiant V2 sous `IDENTITY_INSERT` (`TransverseAccueilCheck` plantait) | `.\tests.ps1 CouvertureV2 -Detail` re-mesuré (116 endroits ; 64 / 27 / 0 / 25) ; dans cette suite, `TransverseAccueilCheck`, `TransverseReglagesCheck` et `SansV2Check` verts. **Reste corrigé ici** : le jeu `PROC_GESTDATE.sql` pris côté origin à la réunion (§ 1.4) | `919b22fd`, `e89f6e5a`, `c6363c35` |
| 33 — `sed.*` et `tra.*` au modèle neuf | `Base\migrations\SED-900_regles-modele.sql` et `TRA-900_regles-modele.sql` : 38 colonnes `varchar`/`datetime` passées en `nvarchar`/`datetime2(3)` en gardant les lignes, 2 index de clé étrangère ; code suivi (`PurgeNocturne`, `RegistreChronologique`, `GestesDemande`, `ControleStockage`) | `ModeleV3Check` rouge sans les deux migrations (les 40 écarts), vert avec ; **vert dans cette suite** (30 s), comme les bancs des notices touchées (`EditionsEnvoiCheck`, `EditionsGedCheck`, `EditionsExploitationCheck`, `EditionsChronologiqueCheck`, `TransverseDemandesCheck`) | `880cfc19` |
| 34 — identité du greffe | le tribunal du greffe se lit en un seul endroit, `GreffeEditions.TribunalAsync` (`ref.Greffe`, `ref.TypeGreffe`), par la description du greffe, `DonneesEdition` et `MoteurModelesHtml` | TRA-025 CA01 : `TransverseReglagesCheck` code 1 (5 échecs) sur l'ancienne lecture, 0 après ; contre-épreuve (`TribunalAsync` rebranché sur `v2`) : 4 échecs ; `grep -rnE "v2\.(CODE_GREFFE\|TYPE_GREFFE\|INFO_GREFFE)" Serveur` → **0 ligne**, relu sur 9d292089 ; `TransverseReglagesCheck` et `EditionsMoteurCheck` (37 contrôles) **verts dans cette suite** | `864a43bc` |
| 35 — heure du greffe | les 14 modules des sujets du plan (arrivées, courriers, recommandés, éditions, suivi, envoi, impression, GED, réglages, références, demandes, affaires, accueil, chronologique), « Visualiser » des écrans générés et le moteur des documents datent par `HorlogeGreffe.MaintenantAsync` ; un greffe sans fuseau est refusé (409) | SED-015 CA05 dans `TransverseArriveesCheck`, `TransverseCourriersCheck`, `TransverseRecommandesCheck` et `EditionsChronologiqueCheck` (horloge du banc au 21/12 21:30 UTC, greffe à Mayotte → daté le 22/12 00:30), contre-épreuve rouge avec `DateTime.Now` remis ; relu sur 9d292089 : 0 `DateTime.Now`/`Today` hors commentaires dans ces 14 `Module*.cs`, chacun appelle `HorlogeGreffe.MaintenantAsync` (`ModuleEcransGeneres.cs` aussi, pour « Visualiser » ; ses lectures, fiche et gestes, `:55-58`, `:73`, `:133`, restent à l'heure du serveur, § 6) ; les quatre bancs **verts dans cette suite** | `e934967a`, `2ae6fd42`, `9d292089` |
| 36 — verrous | « Mon login » de « Dossiers verrouillés » part de l'agent connecté (`EcranVerrous.MonLogin`) au lieu de « R. VILAIN » écrit en dur | TRA-007 CA06 : `EcranVerrous.test.tsx` 16/16, contre-épreuve rouge (`expected 'R. VILAIN' to be 'A. MARTIN'`) ; 3 contrôles « TRA-007 CA06 (pont) » d'`EcransMainBaseCheck` ; `EcransMainBaseCheck` et `WebVitest` **verts dans cette suite** ; captures `lot36-verrous-mon-login-clair` et `-sombre` | `ca9f4a7f`, `68de9cf7` |
| 37 — étiquettes (TRA-014) | « Étiquettes des parties » dans la barre « Écrire » d'une instance ; écran « Étiquettes des déclarations » (`PROC_RETIQ1`) ; refus grisé avec son motif sans `JREG`/`RETIQ1` | TRA-014 CA05 à CA07 : `TransverseCourriersCheck` 56 contrôles, contre-épreuves rouges (2 et 2 échecs) ; Vitest `ActionsDossier.test.tsx`, `EcranEtiquettes.test.tsx` ; 7 captures `lot37-*` ; dans cette suite, `TransverseCourriersCheck` vert et **ligne `PROC_RETIQ1` de `ParcoursCompletCheck` verte** (« Planche du 1999-12-31 éditée par le pont : 3 étiquettes »), que le lot 37 n'avait pas pu mesurer | `c3acf6fb`, `2223e1cb`, `39a93836`, `e934967a` |

## 4. Le parcours de bout en bout, à l'écran

### 4.1 Lot 31 (22/12/2026, 04:00-05:30) : sur les données de dev au modèle de REF-001

**Les données.** Constat de départ, en lecture seule : 40 tables `ref` sans ligne, `ref.DateTravail` 0 ligne contre 12 dans
`v2.DATE_TRAVAIL`, `imp.Import` sans ligne. `dotnet run --project Outils\Repetition\RigV3.Repetition.csproj -- donnees-dev --fichier
%LOCALAPPDATA%\RigV3\donnees-dev.json --completer` → code 0 en 11 min 18 s ; son import (étape 6) s'est interrompu sur un délai SQL, rien
écrit (hypothèse : une requête sans délai étendu, `Serveur\Import\MoteurImport.cs:769`, `CatalogueImport.cs:68-134`, dans la file mémoire
du SQL de dev d'alors). Rejoué sans `--completer`, SQL au calme → code 0 : import n° 2 **Fini, 51 256 lignes lues = écrites, 0 rejet,
0 écart** (`ref` 40 tables, `rcs` 15, `pcol` 7). Relu : 40 tables `ref` avec des lignes, `ref.DateTravail` 12 = `v2.DATE_TRAVAIL` 12. Depuis,
REF-002, PCOL-002 et RCS-002 à 004 ont changé ce modèle et ont été jouées sur la copie (§ 1.1).

**`ParcoursCompletCheck`** seul : 173/200 lignes vertes, les 27 rouges du lot 29, aucune neuve.

**Le parcours du courrier sur 2026B00914**, `.\verifier-copie.ps1 -Compte adminjouguet` (application et serveur de la copie, bureau caché,
`RIGV3_ETAT` copié, aucun droit ajouté ni retiré) ; captures `captures\lot31-parcours-*.png`, base relue en lecture seule :

| # | Geste | Ce que l'écran a dit | Relu en base | Capture `lot31-parcours-` |
| --- | --- | --- | --- | --- |
| 1 | « Arrivée du courrier » → « Enregistrer un pli » : Poste, « Dépôt des comptes annuels », 2026B00914 | « Pli n°A2635600002 enregistré (Poste, 22/12/2026) : demande D2635600002 créée, demande d'arrivée D2635600001. » | D2635600002 : DCA, dossier 215737 ; journal 31485-31487 | `01`, `02` |
| 2 | « Demandes » → D2635600002 cochée → « Rattacher à une affaire… » | la fenêtre s'ouvre au-dessus de la liste | — | `03`, `04` |
| 3 | D2634856103 → « Rechercher » → « Rattacher » → « Oui » | « 1 affaire trouvée » (5516327) ; « Demande D2635600002 rattachée à l'affaire 5516327 (elle était dans l'affaire 5516346). » | `DMND_ID_AFFRE` 5516327 ; journal 31492 | `05`, `06`, `07` |
| 4 | « Ouvrir le dossier » | LOT56D GRILLE CONSEIL, Kbis à jour au 22/12/2026, « Historique des pièces 27 » | — | `08` |
| 5 | barre : « Courrier Divers RCS » | fenêtre « Écrire » : 25 Avenue Félix Viallet 38000 GRENOBLE, canal « Courrier (imprimé) » | rien d'écrit | `09` |
| 6 | canal « Courriel », `parcours.lot31@exemple.invalid`, modèle « ES RCS » → « Écrire » | 1er essai, adresse mal frappée : « Le courriel (…) n'est pas correct. » — « COURRIER NON ÉCRIT » ; 2e : « Courrier « Courrier Divers RCS » produit … demande D2635600003 rattachée à 2026B00914 … Envoi par courriel … (modèle ES RCS) » ; historique 28 | 1er essai : aucune demande ; 2e : D2635600003 `COURRIER`, édition 4454839, GED n° 8 ; journal 31493-31495 | `10`, `11b`, `11` |
| 7 | « Documents produits » → n° 4454839 | « Aucun courriel envoyé pour ce document », « Envoyer par courriel » actif | — | `12` |
| 8 | « Envoyer par courriel » | « Le courriel … est parti à parcours.lot31@exemple.invalid (hors production : rangé dans la boîte de dépôt …) » ; « Envoyé le 22/12/2026 04:56 » | `v2.DEMANDE_EDITION_EMAIL` 2444 ; `sed.CourrielDocument` 3 ; `.eml` de 41 Ko ; journal 31496 | `13` |

Aucun courriel n'a quitté le poste (serveur de dev sans `Courriels:Production`, adresse en `.invalid`). Sur le bureau caché, la page se
croyait masquée et l'image ne suivait plus : l'application a été relancée pour cette instance avec la détection de fenêtre masquée coupée
(`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS`, débogage sur `127.0.0.1:9333`) ; chaque image a été comparée au contenu de la page avant d'être
gardée. Le contrôle de nuit d'un serveur démarré entre 02:00 et 06:00 (`Serveur\Recopie\ComparaisonNocturne.cs`) bloquait alors la file
mémoire du SQL de dev (332 Mo demandés, 231 accordés) : arrêté par `KILL` de sa seule session.

### 4.2 Lot 24 (21/12/2026) : sur un même dossier, jusqu'à l'envoi par courriel

`.\verifier-copie.ps1 -Compte arthur.lepley` (copie du lot 24, port 5101, bureau caché, `RIGV3_ETAT` copié, aucun droit ajouté ni retiré) ;
captures `captures\phase-3-parcours2-*.png` (21 fichiers) ; détail dans `transverse-courriers.md`.

| # | Geste | Ce que l'écran a dit | Relu en base | Capture `phase-3-parcours2-` |
| --- | --- | --- | --- | --- |
| 1-3 | pli « Dépôt des comptes annuels » sur 2026B00914, demande rattachée à l'affaire 5516327 | « Pli n°A2635500006 enregistré … » ; « Demande D2635500006 rattachée à l'affaire 5516327 … » | D2635500006 : DCA ; `DMND_ID_AFFRE` 5516327 ; journal 31473 | `01` à `07` |
| 4 | « Ouvrir le dossier » | « Historique des pièces » 26 | — | `08` |
| 5-6 | barre « Courrier Divers RCS », canal « Courriel », modèle « ES RCS » → « Écrire » | « … produit pour LOT56D GRILLE CONSEIL (1 page) : demande D2635500007 rattachée à 2026B00914 … » ; PDF au « 25 AV Félix Viallet » | D2635500007 `COURRIER` ; édition 4454835 ; GED n° 4 ; journal 31474-31476 | `09` à `11` |
| 7 | relecture du dossier | « Historique des pièces » 27, le courrier en tête, qui ouvre le PDF | — | `12`, `13` |
| 8-9 | « Documents produits » → « Envoyer par courriel » | « Le courriel … est parti … » ; « Envoyé le 21/12/2026 14:53 » ; « Supprimer » grisé avec la règle de RIG v2 | `v2.DEMANDE_EDITION_EMAIL` 2443 ; `.eml` relu ; journal 31477 | `14`, `15` |
| 10-11 | 2e courrier, puis « Supprimer » → « Oui, supprimer » | historique 28 ; « L'édition … est supprimée : elle se restaure en cochant « Inclure les supprimées ». » | édition 4454836 dans `v2.DEMANDE_EDITION_SUPPRIMEE` ; journal 31481 | `16` à `19` |
| 12 | instance 2025R00406 → « Demande de Provision » → destinataire saisi → « Écrire » | « … produit pour Maître Test PARCOURS LOT24 (1 page) : demande D2635500009 rattachée à 2025R00406 … » | D2635500009 ; édition 4454837 ; GED n° 6 ; `v2.VIDIGED_INDEX` 278397 | `20`, `21` |

### 4.3 Lot 18 (21/12/2026) : la fin de chaîne GED judiciaire

Copie du lot 18 ; captures `captures\phase-3-parcours-*.png` (16 fichiers). Pli et rattachement (D2635500004, affaire 5516327), courrier
de la barre (PDF du moteur commun, `sed.DocumentGed` n° 2), « Fiche Instance » de 2025R00406 (édition 4454833, GED n° 3,
`v2.VIDIGED_INDEX` 278396), **retrouvée** par « Documents judiciaires » et ouverte depuis la GED, diffusée par courriel (refusée d'abord par
la règle de RIG v2, `GEDJUD_EDITION` ; fonction donnée le temps de l'essai puis retirée, `soc.Droit` relu), passage de la file → « Envoyé le
21/12/2026 12:22 », `.eml` relu. Le premier essai (2022B01952) s'est arrêté sur « L'adresse du destinataire est obligatoire » : la copie de
dev n'a pas l'inscrit de ce dossier, et RIG v2 refuse de même.

### 4.4 Les trous entre lots

- **Corrigé au lot 18** — adresse imprimée sur le courrier d'un dossier RCS : l'extracteur prenait la fiche entreprise ; RIG v2 prend
  l'établissement référent (`OPE_DOSSIER_RCS.cs:122-127`). `DestinataireDossierV2.ReferentAsync` réutilisé ; contrôle « TRA-013 CA06 »
  rouge avant, vert après.
- **Comblé au lot 24** — courrier de la barre écrit sans demande : demande `COURRIER` close, rattachée au dossier, posée sur l'édition, canal
  et modèle de courriel choisis avant d'écrire (voies A et B décidées par le chef) ; il s'envoie par courriel, entre dans l'« Historique
  des pièces », se supprime ; `.\tests.ps1 TransverseCourriers` 51 contrôles au lot 24 (56 au lot 37), contre-épreuve : 6 échecs.
- **Destinataire d'un dossier RCS — à valider** : la V3 propose l'établissement référent (modifiable) ; le `PROC_COURRIER` actuel de RIG v2
  propose l'adresse de la fiche entreprise, et nomme lui-même cet écart avec son ancien VB6.
- **Vus en chemin, non corrigés** : « Informations non lues » d'un dossier affiche « Accès au dossier refusé. » pour l'agent de test (lot
  24) ; la GED judiciaire classe une « Fiche Instance » en nature « Assignation » (nature par défaut du greffe, lot 15) ; au lot 31 : palette
  sans texte tapé remplie par la démonstration (`Pont\PlanTravail.cs:1360-1368`), « 0 » du widget Arrivées coupé en haut, session de
  création d'une demande née d'un pli laissée « en cours ». Le login « R. VILAIN » écrit en dur des verrous est levé au lot 36.

## 5. Les captures, au dépôt

`docs\reconstruction\captures\` : 167 images, dont **160 de ce plan** (les 7 `mjud-*` sont du plan-2e5c5f29). Contrôle du lot 38 : chaque
lien relatif `captures/….png` des notices mène à un fichier présent ; aucune notice de ce plan ne renvoie plus une image vers `%TEMP%`.

| Lot | Notice | Captures |
| --- | --- | --- |
| 1 | `editions-moteur.md` | 2 (`lot01-choix-clair`, `-sombre`) |
| 2 | `transverse-demandes.md` | 6 (`lot02-1` à `-6`, lot 31) |
| 3 | `transverse-accueil.md` | 18 (`lot03-1` à `-15`, lot 27 ; `lot03-16` à `-18`, lot 31) |
| 4 | `transverse-references.md` | 4 |
| 5 | `transverse-reglages.md` | 4 (`lot05-1` à `-4`, lot 31) |
| 6 | `transverse-arrivees.md` | 2 (`lot06-1`, `-2`, lot 31), plus `lot31-parcours-01` et `-02` |
| 7 | `transverse-affaires.md` | 4 (`lot07-1` à `-4`, lot 31), plus `lot31-parcours-04` à `-07` |
| 8 | `transverse-recommandes.md` | 2 (`tra-009-012-recommandes-*`) |
| 10 | `transverse-entreprises-agents.md` | 13 |
| 11 | `transverse-exports.md` | 3 |
| 12 | `editions-suivi.md` | 10 |
| 13 | `editions-impression.md` | 9 |
| 14 | `editions-envoi.md` | 7 |
| 15 | `editions-ged.md` | 6 |
| 18 | ce bilan, § 4.3 | 16 (`phase-3-parcours-*`) |
| 21 | `transverse-accueil.md` | 2 (`tra-019-dock-*`) |
| 22 | `phase-3-reunion-origin.md` | 4 |
| 23 | `transverse-courriers.md` | 4 |
| 24 | ce bilan, § 4.2 ; `transverse-courriers.md` | 21 (`phase-3-parcours2-*`) |
| 31 | ce bilan, § 4.1 ; `transverse-arrivees.md`, `transverse-affaires.md` | 14 (`lot31-parcours-*`) |
| 36 | `transverse-affaires.md` | 2 (`lot36-verrous-mon-login-clair`, `-sombre`) |
| 37 | `transverse-courriers.md` | 7 (`lot37-01` à `-07`) |

Les lots 16, 17, 20, 25 à 30 et 32 à 35 n'ont pas d'écran neuf : leur preuve est un banc (§ 3 et leurs notices). Le lot 9 a complété
l'écran des courriers, antérieur au plan (20/11) ; ses gestes sont montrés par les captures des lots 23, 24 et 37. Les notices d'autres
plans (`socle-chaines.md`, `socle-courriels.md`, `socle-droits.md`, `socle-exploitation.md`, `socle-identite.md`, `recopie.md`) citent des
images du poste de R. VILAIN, absent d'ici.

## 6. Ce qui reste sous le but

| Reste | Pourquoi pas dans ce plan | Qui |
| --- | --- | --- |
| **Le carnet `R\carnet`** : SED-012 et SED-014, la vraie mesure `avancement_carnet.py`, le recalage des 256 critères numérotés par les lots (« à recaler sur le carnet » dans chaque notice) | carnet absent de ce poste (décision du chef : ne plus le chercher) | le poste qui a le carnet (R. VILAIN) |
| **VidiGED** : `SocleIdentiteCheck`, SOC-001 CA08 (`VIDB_PWD_BD`, `VIDB_PWD_DIRECT` de `Base\migrations\REC-013_vidiged-base.sql`) | choix A/B/C du compte VidiGED du jour J (`phase-3-bancs.md`, décision du lot 25) | R. VILAIN et arthur.lepley |
| **`GENERER_NUMERO`** de RIG_DEV (`NumerotationSeriesCheck`) | la procédure déployée n'a pas le correctif V2 `e806f8fee` ; ce poste n'écrit pas sur SQL-DEV | DBA d'Amitel |
| **Bancs et chantiers de R. VILAIN** : `CouvertureV2Check` (inventaires) ; `EchangesCheck` (évolutions de RIG v2 CBC `df33255ff` et plis perdus `1e3f39e7c`, plus le découpage des demandes mères `4a5abbc7e`, non reproduites : plan-e9308773) ; les 45 comparaisons d'`EditionsCheck` (plan-e7d4ca9f) ; `RecopieTransfertCheck`, `SocleSupervisionCheck`, `TemoinsCheck` ; `AnalyseDcaJarvitelCheck`, qui s'arrête au lieu d'écrire un échec (plan-d1e0a60a) | code et bancs d'origin | R. VILAIN |
| **RCS-004 remplace `rec.Entreprise` et `rec.Adresse`** (d3fe8fcf) : 14 fichiers du serveur lisent encore `rec.Entreprise`, dont 10 de ce plan (`Arrivees\PlisArrivee.cs`, `Chronologique\RegistreChronologique.cs`, `Courriers\CourriersDuDossier.cs`, `EtiquettesDuGreffe.cs`, `ExtracteursCourriers.cs`, `EcransGeneres\LecteurRapprochementEntreprises.cs`, `Editions\ExtracteursEdition.cs`, `Entreprises\GestesEntreprises.cs`, `LectureEntreprises.cs`, `Recommandes\CourriersRevenus.cs`) ; seule la ligne PROC_RCS_RAPP rougit aujourd'hui | portage en cours dans le chantier RCS-004 (plan-ed72ac5b, lot 17) ; le faire ici, c'était choisir à sa place comment lire `rcs.Personne` et `rcs.Identite` | R. VILAIN avec le chef du plan |
| **`LecturesV2Check`** : lectures de l'ancien schéma `v2` au-dessus des plafonds (§ 1.3) | décision : inscrire ces lectures ou les porter vers `ref`/`rcs`/`pcol` au fil des domaines | R. VILAIN et le chef du plan |
| **La copie de dev partagée** : `rcs.Identite`, `rcs.Adresse`, `rcs.Personne`, `rcs.ReglageDiligence` à 0 ligne et `ref.DateTravail.Libelle` à NULL depuis les migrations jouées par la suite (§ 1.1) ; 284 lignes que la copie partielle de RIG_DEV n'a pas (`EditionsCheck`) ; le gabarit REDA du poste | geste sur la base partagée et sur le poste | arthur.lepley : import de `donnees-dev.ps1`, `-Completer` |
| **`SoclePassageCheck`**, fiche de formation périmée (`PROC_ORDOJC`) | menu changé par un autre plan | plan-2e5c5f29 : `RIGV3_ECRIRE_FORMATION=1 .\tests.ps1 SoclePassage` |
| **`ParcoursCompletCheck`**, 27 lignes : 22 écrans Expresso sans geste prouvé ; `OUVERTURE_DOSSIER` (voulu) ; `PROC_PREMIERS_PAS`, `PROC_TOUCHES`, `PROC_MODELES_COURRIERS` (écrans d'aide ou d'essai, sans lecture du serveur) ; `PROC_ORDOJC` (jeu seulement dans `Jeux\Apres\`) | écrans d'autres plans | lots Expresso ; R. VILAIN et arthur.lepley (écrans d'aide) ; plan-2e5c5f29 (`PROC_ORDOJC`) |
| **Deux moteurs des documents** dans `Serveur\Socle\Editions` : `MoteurEditions` (lot 1, produit et range) et les éditions d'origin (`MaquettesV3`, « Visualiser » à la volée) | le point d'entrée est un choix (décision du lot 22) | arthur.lepley |
| **L'heure du serveur, hors des routes de ce plan** : routes communes des écrans générés (lectures, fiche, geste, lot), `ModuleEditionsAttente`, lectures faites main, certification, ménage des courriels (`editions-exploitation.md`, limite 6) ; doublon `ModuleExploitation.SansHeure` (`Serveur\Socle\Exploitation\ModuleExploitation.cs:84-85`) | autres plans (plan-676a4b19, plan-0b5d53ce) | le lot qui branchera ces routes |
| **`Serveur\Import`** : délais de 30 s par défaut (`MoteurImport.cs:769`, `CatalogueImport.cs:68-134`, hypothèse de l'import interrompu au lot 31) ; **contrôle de nuit** (`ComparaisonNocturne`) sans borne d'attente mémoire | code d'origin | R. VILAIN |

## 7. Ce qui reste à valider avec un greffe

Chaque notice a sa section « Écarts nommés (codé comme RIG v2, à valider) » ; l'essentiel :

| Sujet | À valider | Notice |
| --- | --- | --- |
| Le carnet | les 256 critères, numérotés par les lots ; SED-012 et SED-014 | toutes |
| Les documents | la V3 produit un **PDF**, RIG v2 un `.doc` à retoucher dans Word ; seuls `FUSION_RIG` et `FUSION_ASPOSE` ; images de fusion, datamatrix et codes-barres non posés ; extracteur `PROC_COLL` partiel ; mise en page approchée ; deux moteurs, point d'entrée à choisir | `editions-moteur.md`, `phase-3-reunion-origin.md` |
| Les courriers | le destinataire proposé pour un dossier RCS (§ 4.4) ; le corps du courrier libre saisi à l'écran, que la maquette `LOT2_COURRIER_LIBRE` de RIG_DEV n'imprime pas ; les étiquettes à la mise en page de la V3 (deux colonnes) | `transverse-courriers.md` |
| Le courriel | simulé (boîte de dépôt, lien `file:///`) ; en production `LIEN_PIECE_JOINTE_MAIL_GREFFE` ; « Relancer » envoie aussitôt ; relance automatique éteinte sans `NB_RETRY_ENVOI_MAIL` | `editions-envoi.md` |
| L'impression | simulée (un PDF par envoi) ; imprimée à la demande dans le geste | `editions-impression.md` |
| La GED | fichier dans `v2.GED_RIG`, pas dans VidiGED ; document produit « Validé » à la nature par défaut ; pas d'écran des documents GED d'un dossier RCS | `editions-ged.md` |
| Le suivi des documents | seuls les documents produits sont listés | `editions-suivi.md` |
| Le registre chronologique | signature ECDSA chaînée de la V3 au lieu de CertSign ; ni `REGISTRE_AUTHENTIQUE` ni `INSRC_ID_RGAUT` ; pas d'écran REGR | `editions-chronologique.md` |
| L'outre-mer et la purge | heures d'ouverture et fenêtre de la purge de nuit ; sort d'une demande gardée | `editions-exploitation.md` |
| L'accueil et les droits | les codes `PROC_…` du menu ne sont pas des fonctions de RIG_DEV : sur ces données, ni le menu ni la barre ne grisent personne | `transverse-accueil.md`, `socle-droits-gestes.md` |
| Arrivées, demandes, affaires, réglages, références, exports, recommandés, entreprises | règles de RIG v2 reprises, écarts nommés dans chaque notice | `transverse-*.md` |

## 8. Ce qui ne se fait pas depuis ce poste

- `avancement_carnet.py` et le carnet `R\carnet` ; la comparaison des critères au carnet ; SED-012 et SED-014.
- Déployer `GENERER_NUMERO` sur RIG_DEV : ce poste n'écrit pas sur SQL-DEV.
- Un vrai courriel, une vraie impression : simulés hors production.
- Un parcours sur des dossiers complets : la copie de dev est une copie partielle de RIG_DEV (§ 4.3).
- Les captures des notices d'autres plans (§ 5).

## Annexe — le script de la mesure

`docs\reconstruction\phase-3-mesure.py` (une seule source, il n'est pas recopié ici). À lancer par `python -I
docs\reconstruction\phase-3-mesure.py [dossier du dépôt]` (par défaut le dépôt qui le contient) ; il lit, n'écrit rien ; code 0 si les 46
stories sont faites, 1 sinon.
