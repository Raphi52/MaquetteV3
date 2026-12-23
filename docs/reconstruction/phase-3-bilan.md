# Phase 3 — bilan : verdict, suite complète, mesure, parcours (réécrit au lot 38, mis à jour aux lots 42 et 45)

Plan « Reconstruction de RIG — phase 3 : socle commun des métiers et documents » (`plan-78e3a1ea`, fil chef `conv-892`), poste
d'arthur.lepley. Écrit au lot 18 (21/12/2026), repris aux lots 27 et 31, **réécrit d'un seul tenant au lot 38** (fil `conv-958`,
22/12/2026, 10:47-14:05) après les objections du juge final : suite complète non rejouée depuis le lot 27, EditionsCheck et EchangesCheck
non rejoués depuis le lot 31, sections qui se contredisaient, lots 32 à 37 absents. Sauf mention d'un autre lot, tout est mesuré sur
**`main` 9d292089** (lots 32 à 37 compris ; à 10:47, `main` avait 105 commits d'avance sur `origin/main` et 0 de retard), dans la copie
`run-f53753470d8b-1`. `main` a reçu ensuite f709366d (2 commits du plan-2e5c5f29 : `docker-compose.yml`, jeu `Jeux\Apres\PROC_DCA_INJ`,
aucun code de l'application ni du serveur), pris en avance rapide à 13:37 ; les deux bancs corrigés au § 1.4 ont été rejoués sur cet état.

**Mis à jour au lot 42** (fil `conv-970`, 22/12/2026, 16:05-17:10) sur `main` d5774f95 : lots 39 à 41, 43 et 44 dedans. `origin/main`
11f0fe02 y est aussi, 3c118957 compris (`git merge-base --is-ancestor origin/main HEAD` vrai) : rien n'était à réunir. Ce qui change :
la copie de dev partagée ne se migre plus à moitié, et elle est réimportée (§ 1.5) ; les bancs nommés par le chef sont rejoués
(§ 1.5) ; TRA-015 est faite sur des bancs verts (§ 2) ; 10 captures (§ 5) ; le reste sous le but (§ 6). La suite complète n'a pas été
rejouée au lot 42 : pour un banc qu'il ne rejoue pas, l'état est celui du lot 38 (§ 1.3).

**Mis à jour au lot 45** (fil `conv-971`, 22/12/2026, 17:05-19:51) : **la suite complète est rejouée en entier sur `main` 6afe2d88**,
l'état final du plan (lots 39 à 44 dedans ; `main` a 10 commits d'avance sur `origin/main` et 0 de retard), dans la copie
`run-9c4b1ae08dfd-1`, partie de 6afe2d88 sans aucun changement de code. Le § 1 (comment elle a été jouée, totaux, tableau des rouges)
et le verdict ci-dessous sont à cet état ; les § 1.2, 1.4 et 1.5 gardent l'historique des lots 38 et 42.

**Mis à jour au lot 47** (fil `conv-973`, 22/12/2026, 20:36-21:05) : **le parcours de bout en bout, du pli reçu au courriel envoyé, est
rejoué à l'écran sur `main` 7f9d4ac9** (lot 46 dedans), sur un dossier dont l'adresse est dans `rcs.Adresse`, palette (Ctrl+K) comprise
(§ 4.0) ; la cause de l'adresse absente de 2026B00914 est établie (§ 4.0) ; `ParcoursCompletCheck` et `.\compiler.ps1` rejoués sur ce sha.

## Verdict : partiel

**Tenu**
- `.\compiler.ps1` : **code 0** (application, serveur, écrans React) sur 7f9d4ac9 (lot 47, 20:55) et sur 6afe2d88 (lot 45, 19:51) ; avant :
  sur 9d292089 (lot 38, 10:49), sur f709366d avec les corrections du § 1.4 (13:38), sur d5774f95 (lot 42, 16:44).
- `.\tests.ps1` complet **rejoué en entier** sur **6afe2d88** (lot 45) : 114 bancs .NET, `WebVitest`, `NodeOutils`, seul sur le SQL de dev
  (§ 1.1). **Code 1 : 12 bancs rouges sur 114** (102 verts) ; `WebVitest` **2 444 tests, code 0** ; `NodeOutils` **22 tests, code 0**. Chaque
  rouge a sa cause prouvée et le nom de qui peut la lever (§ 1.3). **Aucun n'est causé par le code de ce plan** : rien n'était à corriger.
- Depuis le lot 38 (13 rouges sur 9d292089) : **3 levés**, `AnalyseDcaJarvitelCheck`, `EcransGeneresBaseCheck` et `LecturesV2Check` ;
  **2 nouveaux, hors de ce plan, causes prouvées** : `FenetreVueCheck` (la session Windows du poste est déconnectée, écran de 540 px de
  large) et `ImportCheck` (contrôle de 3c118957, R. VILAIN, qui dépend de la seconde où il tombe : rouge dans la suite, puis un vert et un rouge rejoué seul) ;
  les 10 autres sont ceux du lot 38, avec la même cause (§ 1.3).
- **Deux rouges venaient d'une erreur de ce plan** — un jeu et une sonde de banc restés sur l'ancien modèle aux réunions d'origin des lots 32
  et 37 : **corrigés au lot 38**, bancs rejoués, lignes vertes (§ 1.4). **Les deux rouges qui touchaient encore du code de ce plan sont levés** :
  `LecturesV2Check` (lectures inscrites avec leur commit, aucun plafond monté : lots 41 et 44) et la ligne PROC_RCS_RAPP
  d'`EcransGeneresBaseCheck` (rapprochement porté sur `rcs.Personne` et `rcs.Identite` : lot 39) ; verts au rejeu du lot 42 et **dans la
  suite du lot 45**.
- EditionsCheck et EchangesCheck rejoués seuls puis dans la suite, comptes avant/après et cause de chaque famille d'échecs (§ 1.2) ;
  au lot 45, les mêmes lignes qu'au lot 42 (EditionsCheck, 353) et qu'au lot 38 (EchangesCheck, 5).
- Mesure : `python -I docs\reconstruction\phase-3-mesure.py` → **code 1** : 46 stories, **44 faites**, 2 restantes (SED-012, SED-014) ;
  **256 critères déclarés, 256 cités** par un banc ; TRA-015 est faite sur des bancs verts depuis le lot 39 (§ 2) ; même résultat aux lots 42
  et 45 (6afe2d88) ; au lot 48, **257 et 257** (TRA-005 CA06 ajouté). Le script ne lit plus les binaires des bancs (`binverif`), même résultat (§ 2).
- Lots 32 à 37 (réunion d'origin, modèle `sed`/`tra`, identité du greffe, heure du greffe, verrous, étiquettes) livrés avec leurs preuves
  (§ 3) ; 197 captures de ce plan au dépôt (§ 5).
- **Le parcours de bout en bout, rejoué à l'écran au lot 47 sur `main` 7f9d4ac9** (lot 46 dedans ; application et serveur de cette copie,
  bureau caché, agent `adminjouguet`, `RIGV3_ETAT` copié), sur **2024B00408 BANDE JAUNE GROUPE**, dont l'adresse est dans `rcs.Adresse` :
  pli enregistré (D2635600005), demande rattachée à l'affaire 5516223, dossier trouvé par la palette (Ctrl+K) et ouvert, « Courrier Divers
  RCS » avec l'adresse du destinataire remplie (13 Avenue Louis Bonnet Eymard 38700 CORENC), canal Courriel sur
  `parcours.lot47@exemple.invalid`, courrier écrit (D2635600006, édition 4454840, PDF à cette adresse), « Documents produits », « Envoyer par
  courriel » (hors production : `.eml` dans la boîte de dépôt, aucun courriel n'a quitté le poste) ; 14 captures lues, base relue à chaque
  étape (§ 4.0). Les parcours d'avant (lots 18, 24, 31 : § 4.1 à 4.3) l'ont été sur 2026B00914, avant d3fe8fcf ; ce dossier n'a plus
  d'adresse depuis (cause au § 4.0).
- **Le premier pas du parcours, relevé par le juge, est corrigé (lot 48, § 4.0 bis)** : serveur branché, le clic sur une arrivée ouvre SA
  demande (écran « Demandes » sur elle, sa fiche TRA-001 dépliée) au lieu de « Dossier introuvable », et la palette trouve un n° de demande
  et l'ouvre au même endroit. TRA-005 CA06, bancs et Vitest verts, contre-épreuves rouges, 5 captures lues.
- **La copie de dev partagée est prête à l'emploi** (lot 42, § 1.5) : `rcs.Personne` 11 564, `rcs.Identite` 11 578, `rcs.Adresse`
  61 642, `rcs.ReglageDiligence` 228 ; `ref.DateTravail` 12 lignes, avec les 7 libellés que porte RIG_DEV ; l'outil d'import en contrôle
  seul : `ref` sans écart, entreprises, adresses et personnes sans écart. Le banc qui la défaisait (`AnalyseDcaStockageCheck`) ne joue
  plus que sa migration : rouge prouvé avec l'ancien code, refus puis jumeau vert avec le nouveau. Dans la suite du lot 45, il est vert
  (75 contrôles) : aucune autre migration n'attendait sur la copie partagée, il n'y a rien joué.

**Non tenu**
- `.\tests.ps1` à 0. Les 12 rouges du lot 45 viennent de la copie de dev partagée et du poste (arthur.lepley), d'évolutions de RIG v2 non
  reprises et de commits et bancs d'origin (R. VILAIN), de la procédure `GENERER_NUMERO` de RIG_DEV (DBA d'Amitel), du choix du compte
  VidiGED (R. VILAIN et arthur.lepley), d'écrans d'autres plans (lots Expresso, plan-2e5c5f29) et du carnet absent (§ 1.3).
- L'import « seulement les nouveaux » de `donnees-dev.ps1` laisse des trous dans une copie déjà importée (une colonne remise, des
  lignes ajoutées) : réparé pour `ref.DateTravail` au lot 42, 21 écarts restent (§ 1.5, § 6).
- Les fiches que la V3 a écrites dans `rec.*` après la copie V2 du 04/12 (31 dossiers, 32 entreprises, 165 adresses de la copie partagée)
  n'ont ni identité dans `rcs.Identite` ni adresse dans `rcs.Adresse` : 2026B00914 affiche « Adresse non renseigné » et sa fenêtre
  « Écrire » propose une adresse vide (§ 4.0). Code d'origin (RCS-003/004, d3fe8fcf) : R. VILAIN.
- SED-012 et SED-014 : aucun critère, aucun lot, aucun banc ; le carnet `R\carnet` est absent de ce poste (§ 2, § 6).

## 1. La suite complète (lot 45, sur 6afe2d88 ; historique des lots 38 et 42)

### 1.1 Comment elle a été jouée

**Lot 45, sur `main` 6afe2d88** (22/12/2026, 17:05-19:50), comme au lot 38 :

- Par `%TEMP%\lot45\partie.ps1`, le script du lot 38 (`%TEMP%\lot38\partie.ps1`) dont seule la racine change (diff : la ligne `$racine`
  et le commentaire de tête) : pour chaque banc, dans l'ordre de `tests.ps1` (`Sort-Object Name`), **les mêmes commandes que
  `tests.ps1`** (`dotnet build -p:OutputPath=tests\<banc>\binverif\…`, puis l'exe du banc ; code de sortie = verdict), un banc une fois et
  une seule. **Partie 1**, bancs 0 à 94 (`ActiviteCheck` … `SocleLivraisonCheck`), en deux tâches de fond pour ne jamais couper un banc à la
  limite de 2 h : bancs 0 à 63, 17:05-18:05 ; bancs 64 à 94, 18:11-19:15. **Partie 2**, bancs 95 à 113 (`SoclePassageCheck` …
  `VisibiliteRechercheCheck`), 19:18-19:49. Puis `.\tests.ps1 Vitest` (19:49, code 0, 43 s) et `.\tests.ps1 Node` (19:50, code 0,
  11 s). **114 bancs joués sur 114**, durée cumulée 9 248 s. Journal par banc : `%TEMP%\lot45\suite\<banc>.txt` et `<banc>.exit` (code,
  durée, heure, nombre d'`ECHEC`, autres `*Check` présents) ; `%TEMP%\lot45\vitest.txt`, `node.txt` ; heures des parties :
  `%TEMP%\lot45\parties.log`.
- **Seul sur le SQL de dev** : `Get-Process *Check` vide avant chaque tâche (0 processus, écrit dans `parties.log`) ; le champ « autres
  `*Check` » est vide dans les 114 `.exit`. Aucun serveur de copie démarré, et rien entre 02:00 et 06:00.
- **Mémoire du SQL de dev**, lue en lecture seule (`sqlcmd -K ReadOnly`, même requête qu'au lot 38) avant les 8 bancs de copie et
  `SoclePassageCheck` (`%TEMP%\lot45\suite\<banc>.memoire.txt`) : mémoire de travail maximale de **2 773 à 3 492 Mo**, **de 2 634 à
  3 318 Mo disponibles**, **aucune demande en cours ni en attente** aux 9 mesures. Aucun banc n'a dépassé le délai à la création de sa base :
  aucun n'a eu à être rejoué seul pour cela, et le SQL privé n'a pas servi. Bases `rigv3_banc_*` laissées par des bancs coupés : 74 jusqu'à
  18:47, **59** à 19:18 (`BaseJetable` a retiré seule celles de plus de 24 h) ; ce lot n'en a supprimé aucune.
- **Rejeu seul, hors suite** : `ImportCheck` deux fois (18:08-18:12, entre les deux tâches de la partie 1, aucun autre `*Check`), avec une sonde de diagnostic posée puis
  retirée (§ 1.3) ; aucun autre banc n'a été rejoué. Aucun fichier du dépôt autre que ce bilan et `phase-3-bancs.md` n'a changé
  (`git status` relu après la sonde).
- **Rejoués au second run du lot 45** (copie `run-dd9b7ac5bf5e-1`, toujours sur 6afe2d88, 20:03-20:05), chacun seul dans sa commande
  `powershell -NoProfile -File` : `tests.ps1 Vitest` **code 0, 2 444 tests** ; `tests.ps1 Node` **code 0, 22 tests** ; `compiler.ps1`
  **code 0**, aucune `error CS` ni `error TS` (`%TEMP%\lot45\vitest-rejeu.txt`, `node-rejeu.txt`, `compiler-rejeu.txt`). Le premier run
  avait les mêmes codes, mais le contrôle final d'Autowin ne lisait pas sa forme de commande (`-Command "& .\tests.ps1 …"`) comme un test.
  Les 114 journaux de la suite y ont été recoupés : 114 `.exit`, un par `*.csproj` de `tests\`, 12 codes non nuls, les 12 du § 1.3.

**Au lot 38, sur 9d292089** :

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
  sociale ni adresse. **Levé au lot 42** : le banc ne joue plus que SOC-026, la copie est réimportée et `ref.DateTravail` réparée
  (§ 1.5).

### 1.2 EditionsCheck et EchangesCheck, avant et après

| Banc | Lot 27 (21/12, 23:59) | Seul, lot 38 (10:50-10:54) | Dans la suite, lot 38 (après les 9 migrations) | Dans la suite, lot 45 (6afe2d88) |
| --- | --- | --- | --- | --- |
| `EditionsCheck` | code 1 : 383 échecs / 684 contrôles | code 1 : **269 / 292** | code 1 : **343 / 650** (11:35, 378 s) | code 1 : **353 / 684** (17:36, 328 s), les lignes du lot 42 (§ 1.5) |
| `EchangesCheck` | code 1 : 11 échecs | code 1 : **10** | code 1 : **5** (11:23, 184 s) | code 1 : **5** (17:26, 127 s), les mêmes |

**EditionsCheck seul (269 / 292) n'était pas un progrès** : 7 sections s'arrêtaient sur la copie de dev sans les migrations d'origin —
« Invalid column name 'Libelle' » (bordereau LRAR, factures, Kbis), « 'LibelleDeveloppe' » (modèles `.html`), « Invalid object name
'rcs.Identite' » (documents Word, circuit du document) — et 358 contrôles ne se jouaient pas. Après les migrations, les sections vont au
bout. Les **343** de la suite, ligne par ligne (`%TEMP%\lot38\suite\EditionsCheck.txt`) :

| Famille | Échecs | Cause | Qui |
| --- | --- | --- | --- |
| « absent de la base V3 » / « compléter la copie de dev » | 284 | lignes que la copie partielle de RIG_DEV n'a pas : 252 (126 XML, 126 documents) pour les modèles `.html` des processus judiciaires (demandes d'édition 4448163, 4432702, 4270802… : 0 ligne dans `v2.DEMANDE_EDITION` de la copie, relu), 13 factures (dont une « adresse introuvable » : `Serveur\Socle\Editions\Facture.cs:557-563` lit `rcs.Adresse`, à 0 ligne, § 1.1), 6 avis AGS, 6 bordereaux CDCA, 3 Kbis, 4 autres | arthur.lepley : import ou `.\donnees-dev.ps1 -Completer` |
| poste | 14 | `C:\RIG\Reda\3801\Editions` absent (« Gabarit REDA absent pour ce greffe », 5) ; décision 449921 et facture de la demande D2630400685 absentes de la copie (minutes REDA 7, circuit du document 2) — les 14 « poste » du lot 26 | arthur.lepley |
| comparaisons V2/V3 non tranchées | 45 | les familles du lot 26 (`phase-3-bancs.md`) : `LOT2_ENVOI_FORMA_RCS` 15, bordereaux CDCA 20 (dont « Personne » et « Adresse » sans valeur côté V3 ; ils restent au lot 42, `rcs.Identite` et `rcs.Adresse` remplies : § 1.5), Kbis 7, factures 2 (aucune facture V3 à comparer), extraction LRAR 4435276 1 | R. VILAIN (éditions d'origin, plan-e7d4ca9f) |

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

État du lot 45, sur 6afe2d88. Chaque banc rouge a été comparé ligne à ligne (lignes `ECHEC`, accents et chemin de la copie neutralisés)
au journal de référence : celui du rejeu du lot 42 pour un banc qu'il a rejoué (`%TEMP%\l42\rejeu\`), sinon celui de la suite du lot 38
(`%TEMP%\lot38\suite\`) ; script `%TEMP%\lot45\compare.sh`, écarts dans `%TEMP%\lot45\diff-<banc>.txt`. « Mêmes lignes » = aucun écart.

| Banc | Échecs (lot 45 ; avant) | Cause prouvée | Depuis | Qui peut la lever |
| --- | --- | --- | --- | --- |
| `CouvertureV2Check` | 3 ; lot 38 : 3, mêmes lignes | inventaires `ecrans.md` (33 codes `PROC_`), `traitements.md` (EdiRsm, EdiSerpent), `editions.md` (77 maquettes) relevés sur une V2 antérieure au 14/09 | lot 26 | R. VILAIN |
| `EchangesCheck` | 5 ; lot 38 : 5, mêmes lignes | § 1.2 : démat (12 des 14 dépôts du jeu dans la copie de dev) et INPI (acte 1956558 absent de la copie) ; témoin LRAR de RIG v2 qui ne compile plus (`D:\RigApplication\Source\Outils\DLL\RigMetier\Edition\LrarInfo.cs(396,13)`, évolution `1e3f39e7c`) ; BODACC V3 = V2 ×2 (lignes 21 à 23, caractère 31 : évolution CBC `df33255ff`) | lot 26 | R. VILAIN (plan-e9308773) ; arthur.lepley (copie de dev) |
| `EditionsCheck` | 353 / 684 ; lot 42 : 353, mêmes lignes (lot 38 : 343 / 650) | § 1.5 : 275 lignes que la copie partielle de RIG_DEV n'a pas, 14 du poste (gabarit REDA `C:\RIG\Reda\3801\Editions`, décision 449921, facture de D2630400685), 64 comparaisons V2/V3 non tranchées. Aucune ne met en cause le moteur du lot 1 : les 7 autres `Editions*` sont verts dans cette suite | lot 26 | arthur.lepley (`.\donnees-dev.ps1 -Completer`, poste) ; R. VILAIN (plan-e7d4ca9f) |
| `FenetreVueCheck` | **2 ; lot 38 : 0 — nouveau** | « et garde sa taille normale, pour quand on la restaure » et « sa place normale est reposee avant l'agrandissement » (`tests\FenetreVueCheck\Program.cs:116-117` et `:125-126`). **Le poste** : la session Windows d'arthur.lepley était déconnectée pendant toute la suite (`query user` : « Déco ») ; son seul écran est alors l'écran de remplacement `WinDisc`, 540 × 1 158 px, zone de travail 540 × 1 110 (`SystemParameters.WorkArea` et `System.Windows.Forms.Screen`, relus pendant la suite). Le banc pose une fenêtre de 820 × 640 dans cette zone (`:72-73`) ; fermée agrandie, sa place normale est ramenée sur l'écran (`FenetreDocument.xaml.cs:131-132`) et retaillée à sa largeur (`Metier\PlacementDocument.cs:94`, `Math.Min(pose.Largeur, ecran.Largeur)`) : 540 au lieu de 820. Rien de ce chemin n'a changé depuis 9d292089, où le banc était vert : `git diff --stat 9d292089 6afe2d88 -- FenetreDocument.xaml.cs FenetreDocument.xaml Metier/PlacementDocument.cs tests/FenetreVueCheck` est vide ; `FenetresCheck`, qui prouve `RamenerSur` en fonction pure, est vert | 22/12, session déconnectée | arthur.lepley : rejouer `.\tests.ps1 FenetreVue` session ouverte, sur son écran |
| `ImportCheck` | **1 / 104 ; lot 38 : 0 — nouveau** | « N. l'instantane d'un import coupe est supprime par le passage suivant, celui d'un autre usage reste » (`tests\ImportCheck\Program.cs:736-738`), contrôle ajouté par **3c118957** (R. VILAIN, 22/12 11:15 ; entré dans `main` après la suite du lot 38, et le lot 42 n'a pas rejoué ce banc). **Il dépend de la seconde où il tombe.** Le nom d'un instantané est `<base>_<usage>_<heure UTC à la seconde>` (`Serveur\Recopie\Instantane.cs:45`). Le banc crée l'instantané « coupé », d'usage `import`, juste après la contre-épreuve « suite à part perdue » de sa section M, dont l'import a pris un instantané du même usage ; dans la même seconde, les deux portent le même nom, et le contrôle relit l'état par ce nom (`SELECT Etat FROM imp.Import WHERE Instantane = …`, `:737`) : il lit d'abord la ligne de la section M. Rejoué seul deux fois avec une sonde qui écrit ces lignes (posée puis retirée, jamais commitée) : essai 1 **code 0**, instantanés à 17:10:06 et 17:10:07 UTC, une ligne « 69:Interrompu » ; essai 2 **code 1**, les deux à 17:11:26 UTC, « 68:Ecart:Import:1 \| 69:Interrompu:Import:0 ». Dans les deux, l'import finit (`Fini`), l'instantané coupé est supprimé et celui de l'autre usage reste : l'import fait ce qu'il doit, c'est le contrôle qui est aléatoire | 3c118957 | R. VILAIN : relire l'état par l'`Id` de la ligne insérée par le banc |
| `NumerotationSeriesCheck` | 1 ; lot 38 : 1, mêmes lignes | `GENERER_NUMERO` de RIG_DEV sans le correctif V2 `e806f8fee` | avant le plan | DBA d'Amitel |
| `ParcoursCompletCheck` | 27 (174/201) ; lot 42 : les mêmes 27 (lot 38 : 29, puis 27 après le § 1.4) | 22 écrans Expresso sans geste prouvé ; `OUVERTURE_DOSSIER` (voulu : rien à reproduire) ; `PROC_PREMIERS_PAS`, `PROC_TOUCHES`, `PROC_MODELES_COURRIERS` (sans lecture du serveur) ; `PROC_ORDOJC` (jeu seulement dans `Jeux\Apres\`). Aucune de ces lignes ne cite une story de ce plan (« TRA-0 », « SED-0 », « EXP-013 » : 0 dans le journal) ; `PROC_RETIQ1` (lot 37), `PROC_GESTDATE` et `PROC_COMMANDES_WEB` (§ 1.4) sont verts | lots 26, 29 | lots Expresso ; R. VILAIN et arthur.lepley (écrans d'aide) ; plan-2e5c5f29 (`PROC_ORDOJC`) |
| `RecopieTransfertCheck` | 1 ; lot 38 : 1, même cause (seul le nombre de fichiers lus change : 1 461 → 1 469) | `Serveur\Import\ReglesPersonnes.cs:41` (d3fe8fcf) nomme `situer_autre_x`, table déclarée « non reprise » (`ReglesNonReprises.cs`) : « aucune des 23 tables « non reprise » n'est nommée par le code de la V3 » | d3fe8fcf | R. VILAIN |
| `SocleIdentiteCheck` | 2 ; lot 38 : 2, mêmes lignes | SOC-001 CA08 et son jumeau : `VIDB_PWD_BD`, `VIDB_PWD_DIRECT` (`Base\migrations\REC-013_vidiged-base.sql`) | avant le plan | R. VILAIN et arthur.lepley : choix A/B/C du compte VidiGED (`phase-3-bancs.md`) |
| `SoclePassageCheck` | 2 (1 260 s) ; lot 38 : 2, mêmes lignes | SOC-022 CA01 : carnet absent ; SOC-026 T03 : `docs\formation\ecrans-par-metier.md:71` range « Ordonnances du juge-commissaire » sous `PROC_MJUD`, que e67b938f (plan-2e5c5f29, 21/12 22:07) a déplacé vers `PROC_ORDOJC` sans régénérer la fiche | carnet : avant le plan ; fiche : e67b938f | le poste du carnet ; plan-2e5c5f29 : `RIGV3_ECRIRE_FORMATION=1 .\tests.ps1 SoclePassage` |
| `SocleSupervisionCheck` | 1 ; lot 38 : 1, même cause (la ligne passe de 213 à 217 : 3c118957 a ajouté 4 lignes au-dessus) | SOC-017 CA03 : exception avalée dans `Serveur\Import\MoteurImport.cs:217` (`catch (Exception e) when (e is not OperationCanceledException)` ; `git blame` : `110c2d4a`, R. VILAIN, 21/12) | lot 29 | R. VILAIN |
| `TemoinsCheck` | 1 ; lot 38 : 1, mêmes lignes | banc ajouté le 22/12 à 01:05 (`c82c7d1e`, R. VILAIN) : il exige une base « figée » sur le poste (`%LOCALAPPDATA%\RigV3\temoins\jeu.json`, absent) ; la préparer : `dotnet run --project Outils\Temoins\RigV3.Temoins.csproj -- figer` (36 min, une fois) | c82c7d1e | arthur.lepley (poste) |

**Aucun de ces 12 rouges n'est causé par le code de ce plan** (lots 1 à 44) : 10 sont ceux du lot 38 avec la même cause, les 2 nouveaux
viennent du poste et d'un contrôle d'origin. Rien n'a donc été corrigé au lot 45 ; aucune assertion ni aucun plafond n'a été touché.

**Levés depuis le lot 38, verts dans cette suite** : `AnalyseDcaJarvitelCheck` (57 contrôles ; il tombait sur la copie de dev sans
`rcs.Identite` remplie, réimportée depuis : § 1.5), `EcransGeneresBaseCheck` (13 239 contrôles, `PROC_GESTDATE` et `PROC_RCS_RAPP`
compris : § 1.4, lot 39) et `LecturesV2Check` (« VERT : reste 367 fichiers qui lisent le schéma v2 » : lectures du plan inscrites avec
leur commit aux lots 41 et 44, aucun plafond monté).

**Verts qu'il faut nommer** : 7 des 8 bancs de copie (`CompleterCopieCheck` 539 s, `CopieCheck` 55 s, `RecopieDeuxSensCheck` 106 s,
`RecopieDroitsCheck` 53 s, `RecopieFichesCheck` 467 s, `RecopieRepriseCheck` 989 s, `RecopieRetourCheck` 452 s ; le 8e,
`RecopieTransfertCheck`, va au bout, rouge pour sa cause d'origin) ; les 10 `Transverse*` ; les 7 `Editions*` autres qu'`EditionsCheck`
(`EditionsMoteurCheck` 37 contrôles) ; `AnalyseDcaStockageCheck` (75 contrôles, rien joué sur la copie partagée), `ModeleV3Check`,
`SansV2Check`, `SocleDroitsGestesCheck` (lot 20), `ApercuEditionCheck` (61 s), `EcransMainBaseCheck`, `SocleLivraisonCheck`,
`VisibiliteRechercheCheck` ; et les bancs que des commits arrivés depuis le lot 38 ont changés : `LanceursCheck`, `PlanTravailCheck`,
`NouvelAccueilCheck`, `EtapesInfoCheck`, `TransverseAccueilCheck`, `TransverseArriveesCheck`, `TransverseReferencesCheck`,
`TransverseEntreprisesAgentsCheck`.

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

### 1.5 Lot 42 : la copie de dev partagée, durablement ; les bancs rejoués

**La cause, levée.** `tests\AnalyseDcaStockageCheck\Program.cs` (`MigrationCopieDevAsync`, banc de R. VILAIN) jouait sur la copie
partagée toute migration en attente (`Migrateur.AppliquerAsync`), depuis n'importe quelle copie de travail, sans l'import ni les
garde-fous de `donnees-dev.ps1` (jeu à part d'une copie qui retire ou renomme : `Outils\Repetition\JeuDeCopie.cs` ; brouillons :
`BrouillonJoue.cs`). Il ne joue plus que SOC-026, la sienne. Une autre migration en attente sur la base V3 ou la base commune : un
contrôle `ECHEC` qui les nomme et dit « .\donnees-dev.ps1 depuis le dossier principal, à jour de main ; puis relancer ce banc », code 1,
rien n'est joué. Option « refuser » retenue plutôt qu'« enchaîner l'import » : l'import n'aurait pas rendu les libellés des dates de
travail (plus bas), et le banc aurait gardé son contournement des garde-fous. Message à R. VILAIN : `phase-3-bancs.md`, passe 4.

**Preuve jouée**, journal `rigv3.Migration` de la copie relu avant et après chaque essai (83 lignes à chaque fois). Une migration
d'essai `Base\migrations\ESSAI-999_lot42.sql` passe sur une base jetable et lève une erreur ailleurs ; elle n'a jamais été commitée et a
été retirée ensuite. Avec l'ancien code : « Unhandled exception … ErreurMigration: ESSAI-999_lot42.sql, lot 1/1 … jamais sur une base
partagee » : il la jouait sur la copie partagée (son erreur l'a annulée). Avec le nouveau : **code 1**, « ECHEC la copie de dev partagée
attend 2 migration(s) de ce code qui ne sont pas celle de ce banc (… : ESSAI-999_lot42, … : ESSAI-999_lot42) : le banc n'y joue rien »,
aucune tentative. Jumeau, la migration d'essai retirée : **code 0**, 75 contrôles, « rien à jouer » sur les deux bases.

**Les données.** Relu en lecture seule au départ (16:07) : `rcs.Identite` 11 578, `rcs.Adresse` 61 642, `rcs.Personne` 11 564,
`rcs.ReglageDiligence` 228. L'import n° 3 (`imp.Import`, 15:44, domaines `rcs, soc`, 85 212 lignes, 0 écart) les avait déjà remplies ;
il a été lancé par un `donnees-dev.ps1` hors de ce lot, juste après la migration TRA-018 (15:43). `ref.DateTravail` : 12 lignes,
**0 libellé**. Réimport du lot 42 : `dotnet run --project Outils\Repetition\RigV3.Repetition.csproj -- donnees-dev --fichier
%LOCALAPPDATA%\RigV3\donnees-dev.json` (16:15) → **code 0**, « rien de nouveau : domaine(s) pcol, rcs, ref, soc déjà importé(s) » ; il
n'a pas calé, `--completer` n'a pas servi. L'import « seulement les nouveaux » saute un domaine complet
(`Serveur\Import\MoteurImport.cs:104-110`) : une colonne remise à une table déjà importée (TRA-017 après REF-002) n'est pas une table
nouvelle, alors que `Base\migrations\TRA-017_dates-travail.sql:6` dit que l'import la remplit. `RigV3.Import --domaines ref
--controle-seul` → **code 1**, 2 écarts : `ref.DateTravail`, `Libelle` sur 7 lignes et `AncienneDateTravail` sur 9, NULL en V3.
**Réparation des 12 lignes**, dans une transaction, avec la correspondance de l'import (`Serveur\Import\ReglesReferentiels.cs:451-456`,
par code), depuis la copie V2 du jeu, là seulement où les deux colonnes étaient vides : 12 lignes. Puis `--controle-seul` → **code 0**,
« Domaine ref : Fini — 322 contrôle(s), 0 écart(s) ». C'est un pansement de données, fait une fois ; sa cause dans le code reste (§ 6).
**RIG_DEV n'a que 7 libellés sur 12** (DEPPCM, EDCP, EDS, EF, EOUV n'en ont pas ; relu en lecture seule sur `SQL-DEV\DEV`) : la cible
juste est « 12 lignes, dont les 7 que RIG_DEV libelle », pas « 12 lignes avec libellé ».

Relu après, en lecture seule : `rcs.Personne` 11 564, `rcs.Identite` 11 578, `rcs.Adresse` 61 642, `rcs.ReglageDiligence` 228 ;
`ref.DateTravail` 12 lignes, 7 avec libellé, 9 avec ancienne date, accents justes ; 83 migrations. `--controle-seul` sur `pcol, rcs,
soc` : `rcs.Personne`, `rcs.Identite`, `rcs.Adresse`, `rcs.ReglageDiligence` et `soc` sans écart ; **21 écarts ailleurs** — 4 audiences
et 22 appels (`pcol`), 3 diligences RCS, 3 paramètres et 3 relances (`rcs`). Ces lignes sont dans la copie V2 et dans `v2.*` de la base
V3, pas dans `pcol`/`rcs` (hypothèse : ajoutées par le complément après l'import n° 2 ; l'import « seulement les nouveaux » ne reprend
pas les lignes nouvelles d'une table importée). Non corrigés : code d'origin (§ 6).

**À l'écran**, `.\verifier-copie.ps1 -Compte adminjouguet` (serveur et application de la copie, port 5101 réservé, bureau caché,
`RIGV3_ETAT` copié, aucun droit ajouté), en clair puis en sombre ; pages rendues à 1 600 × 1 000 par le débogage du WebView2
(`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS`, port 9342), chaque image lue :
- l'accueil ;
- le dossier **2024B00408 BANDE JAUNE GROUPE** (RIG_DEV) : « Adresse 13 Avenue Louis Bonnet Eymard 38700 CORENC » au bandeau, raison
  sociale et adresse du siège au Kbis ;
- le rapprochement des entreprises (TRA-015) : 43 entreprises, 9 « un seul dossier » et 34 « plusieurs dossiers » ;
- les dates de travail : la seule date active de RIG_DEV, WINS, avec son libellé « Dates de travail/fraicheur domaine endettement » et
  son ancienne date 10/10/2026, vides avant la réparation ;
- la liste `ref.Commune` ouverte (code postal 38320 : BRESSON, BRIE-ET-ANGONNES, EYBENS, HERBEYS, POISAT).

L'écran de tenue des listes (« Tables de référence », PROC_GTABREF, TRA-022) n'a pas pu être montré : il est retiré de la V3
(`Pont\MenuAccueil.cs:587`, liste `Retires`) et aucune page n'appelle la route de tenue. La liste se voit dans la saisie d'adresse, comme
au lot 40. Vu en chemin : le dossier 2026B00914 (LOT56D GRILLE CONSEIL, créé par un lot le 14/12) affiche « Adresse non renseigné » ;
son adresse n'est pas dans `rcs.Adresse` (hypothèse : écrite par l'application après la copie, donc absente de la copie V2 que l'import
lit ; **vérifiée au lot 47**, cause et qui la lève au § 4.0). Captures : [`lot42-01-accueil-clair`](captures/lot42-01-accueil-clair.png), [`lot42-02-dossier-rcs-adresse-clair`](captures/lot42-02-dossier-rcs-adresse-clair.png), [`lot42-03-rapprochement-entreprises-clair`](captures/lot42-03-rapprochement-entreprises-clair.png), [`lot42-04-dates-travail-clair`](captures/lot42-04-dates-travail-clair.png), [`lot42-05-liste-ref-communes-clair`](captures/lot42-05-liste-ref-communes-clair.png), [`lot42-06-accueil-sombre`](captures/lot42-06-accueil-sombre.png), [`lot42-07-dossier-rcs-adresse-sombre`](captures/lot42-07-dossier-rcs-adresse-sombre.png), [`lot42-08-rapprochement-entreprises-sombre`](captures/lot42-08-rapprochement-entreprises-sombre.png), [`lot42-09-dates-travail-sombre`](captures/lot42-09-dates-travail-sombre.png), [`lot42-10-liste-ref-communes-sombre`](captures/lot42-10-liste-ref-communes-sombre.png).

**Le rejeu**, 16:26-16:51, avec les commandes de `tests.ps1`, un banc à la fois, aucun autre `*Check` sur le poste (journaux
`%TEMP%\l42\rejeu\`) :

| Banc | Code | Contrôles | Au lot 38 |
| --- | --- | --- | --- |
| `AnalyseDcaStockageCheck` | **0** | 75 | vert |
| `AnalyseDcaJarvitelCheck` | **0** | 57 | rouge (10, puis arrêt) |
| `LecturesV2Check` | **0** | « VERT : reste 367 fichiers qui lisent le schéma v2 », dynamiques 22 f./35 occ. | rouge (7) |
| `EcransGeneresBaseCheck` | **0** | 13 239 (PROC_RCS_RAPP compris) | rouge (4) |
| les 10 `Transverse*` | **0** chacun | Accueil 35, Affaires 15, Arrivées 55, Courriers 57, Demandes 37, EntreprisesAgents 58, Exports 19, Recommandés 36, Références 25, Réglages 41 | verts |
| `ParcoursCompletCheck` | 1 | 174/201 | 174/201, les mêmes 27 lignes |
| `EditionsCheck` | 1 | 353 échecs sur 684 | 343 sur 650 |

`EditionsCheck`, comparé ligne à ligne au journal du lot 38 :
- **275** lignes que la copie partielle de RIG_DEV n'a pas : 252 pour les modèles `.html` des processus judiciaires (leurs demandes
  d'édition sont absentes de la copie), 12 factures, 6 avis AGS, 3 Kbis, 2 autres. Qui : arthur.lepley, `.\donnees-dev.ps1 -Completer` ;
- **14** du poste, les mêmes qu'au lot 38 (gabarit REDA, décision 449921, facture de D2630400685). Qui : arthur.lepley ;
- **64** comparaisons V2/V3 non tranchées. Qui : R. VILAIN (plan-e7d4ca9f).

Effet de la copie réimportée : la facture 26-019471, qui s'arrêtait sur « L'adresse de la facture n'a pas été trouvée », est fabriquée,
ouverte par « Visualiser » et comparée à RIG v2 ; ses 16 écarts (coupon, résumé, mouvements) rejoignent les comparaisons. Les
« Personne » et « Adresse » vides des bordereaux CDCA restent avec `rcs.Identite` et `rcs.Adresse` remplies : leur cause n'est pas la
copie, contrairement à ce que disait le § 1.2.

`.\compiler.ps1` → **0** (16:44). Mesure : `python -I docs\reconstruction\phase-3-mesure.py` → code 1, même tableau qu'au § 2
(46 stories, 44 faites, 256 critères cités sur 256). `avancement_carnet.py` ne se lance pas : le carnet
`C:\Users\raphael.vilain\Documents\Autowin\refonte-rig` est absent de ce poste (re-sondé au lot 42).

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
| TRA-005 | 6 | 6 | FAIT | | SED-005 | 5 | 5 | FAIT |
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

Sortie : « 46 stories, faites : 44, restantes : 2 (SED-012, SED-014) » ; « critères déclarés : 257, cités par un banc : 257 » ; aucune ligne
de critère sans story ; aucune story hors du plan citée. 252 au lot 31 ; +1 au lot 36 (TRA-007 CA06) ; +3 au lot 37 (TRA-014 CA05 à CA07) ;
+1 au lot 48 (TRA-005 CA06, rejoué le 22/12 à 21:50 : code 1, même tableau, TRA-005 6/6).

Le code de sortie a été prouvé des deux côtés au lot 27 sur un dépôt fictif (`%TEMP%\lot27\fixture`) : tout cité → 0 ; « SED-014 CA02 »
retiré du banc → 1 (« RESTE CA02 ») ; citation remise → 0 ; une ligne `| CA09 |` sous un titre qui nomme deux stories → 1. Le bilan du lot
18 écrivait « 44 stories, 0 restante, code 0 » : c'était faux (SED-012 et SED-014 omises, script qui rendait toujours 0), corrigé au lot 27.
SED-012 et SED-014 ne sont nommées par aucun fichier du dépôt hors de ce bilan (`git grep -E "SED-01[24]"`) : soit le carnet n'a pas ces
numéros, soit ce sont deux stories à construire — **à trancher sur le poste qui a le carnet**.

Une citation compte la story faite ; elle ne dit pas que son banc est vert. Au lot 38, une ligne qui cite un critère de ce plan était
rouge : le jeu `PROC_RCS_RAPP.gestes` d'`EcransGeneresBaseCheck` (TRA-015 CA02 à CA06), depuis d3fe8fcf. **Depuis le lot 39**
(`65d62ed7`), le rapprochement lit `rcs.Personne` et `rcs.Identite` (`LecteurRapprochementEntreprises.cs`,
`LectureEntreprises.Courantes`, gestes `PersonnesRcs.ReunirAsync`, `SeparerAsync`, `ChangerPersonneAsync`). Ce jeu est vert (92
contrôles, lot 44) ; au rejeu du lot 42, `EcransGeneresBaseCheck` (13 239 contrôles) et `TransverseEntreprisesAgentsCheck` (58) sont
verts, et l'écran montre les 43 entreprises de la copie réimportée (§ 1.5, captures `lot42-03` et `lot42-08`). TRA-015 est faite sur
des bancs verts. Les rouges de `ParcoursCompletCheck` sont des lignes d'autres plans ; la ligne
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

### 4.0 Lot 47 (22/12/2026, 20:40-20:55) : sur `main` 7f9d4ac9, un dossier qui a son adresse dans `rcs.Adresse`

**Pourquoi rejoué.** Objection du juge final : le parcours n'avait pas été rejoué à l'écran depuis le lot 31 (20a35345, 22/12 05:20). À
06:26, d3fe8fcf (R. VILAIN) a déplacé la lecture de l'adresse vers `rcs.Adresse` (`Serveur\Socle\EcransMain\LectureDossier.cs:67`,
`Serveur\Socle\EcransGeneres\DestinataireDossierV2.cs:100-107`), et le dossier de ce parcours, 2026B00914, n'y a pas d'adresse.

**Sha joué : `main` 7f9d4ac9** (lot 46 dedans ; `git -C D:\Sources\MaquetteV3 rev-parse main` = 7f9d4ac9 au début et à la fin), dans la
copie `run-6f400f879f2c-1` partie de ce sha, sans aucun changement de code. `.\verifier-copie.ps1 -Compte adminjouguet -Fil conv-973 -Id
run-run-6f400f879f2c-1 -Theme clair` (20:40, code 0) : application compilée depuis cette copie, serveur de la copie sur le port 5101
(« code 7f9d4ac », base commune `rigv3_rep_dev_commun_20261204_111846`, greffe 3801), bureau caché, `RIGV3_ETAT` copié, agent
`adminjouguet` (pas arthur.lepley), aucun droit ajouté ni retiré, hors de 02:00-06:00. La fenêtre du bureau caché n'a que 540 px de large :
la page est rendue à 1 600 × 1 000 et pilotée par une seule session de débogage du WebView2 (`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS`,
port 9347) ; clics, frappe, Ctrl+K et Entrée sont envoyés à la page comme une souris et un clavier.

**Le dossier, vérifié en lecture seule avant de commencer** : 2024B00408 (`rec.DossierRcs` 198449, type B1, `rcs.Identite` 225569
BANDE JAUNE) ; siège SPM 481221 et établissement EPM 481222 non supprimés, adresse 658808 = « 13 AV Louis Bonnet Eymard 38700 CORENC »
**dans `rcs.Adresse`** (et dans `rec.Adresse`) ; présent dans la copie V2 et dans RIG_DEV. Point de départ en base : journal 31497,
demande 7088274, édition 4454839, `sed.CourrielDocument` 3 lignes, `v2.DEMANDE_EDITION_EMAIL` 2444 ; boîte de dépôt des courriels :
302 fichiers.

| Étape | Geste | Ce que l'écran a dit | Relu en base (lecture seule) | Capture |
| --- | --- | --- | --- | --- |
| 1 pli | accueil, widget « Arrivées » → « Arrivée du courrier » → « Enregistrer un pli » : Poste, « Dépôt des comptes annuels », « BANDE JAUNE comptes 2025 - parcours lot 47 », 2024B00408 → « Enregistrer » | « Pli n°A2635600005 enregistré (Poste, 22/12/2026) : demande D2635600005 créée, demande d'arrivée D2635600004. » | D2635600005 (7088276) : DCA (catégorie 892), état Q, dossier 198449, arrivée 7098276, affaire 5516348 ; D2635600004 état V ; journal 31498-31500 | [01](captures/lot47-parcours-01.png), [02](captures/lot47-parcours-02.png) |
| 2 rattacher | palette → écran « Demandes » → D2635600005 cochée → « Rattacher à une affaire… » ; n° de demande D2634500020 (un DCA du même dossier) → « Rechercher » → « Rattacher » → « Oui » | « 1 affaire trouvée » (5516223, créée le 11/12/2026, facture V3-26-000074) ; « Rattacher la demande D2635600005 à l'affaire 5516223 ? » ; « Demande D2635600005 rattachée à l'affaire 5516223 (elle était dans l'affaire 5516348). » ; la ligne dit « Déjà ici » | `DMND_ID_AFFRE` 5516348 → **5516223** ; journal 31501 (« Recherche d'affaire », a modifié) | [03](captures/lot47-parcours-03.png), [04](captures/lot47-parcours-04.png), [05](captures/lot47-parcours-05.png), [06](captures/lot47-parcours-06.png), [07](captures/lot47-parcours-07.png) |
| palette | accueil, **Ctrl+K**, « 2024B00408 » | « Le plus urgent d'abord 1 : 2024B00408 BANDE JAUNE GROUPE — Affaire RCS · SIREN 984398883 » ; « Dans le greffe DEV 41 » ; « Ouvrir l'affaire — Entrée » | lecture seule | [08](captures/lot47-parcours-08.png) |
| 3 dossier | Entrée | « 2024B00408 BANDE JAUNE GROUPE » ; bandeau « **Adresse 13 Avenue Louis Bonnet Eymard 38700 CORENC** » ; Kbis à jour au 22/12/2026 ; « Historique des pièces 32 » | — | [09](captures/lot47-parcours-09.png) |
| 4 courrier | barre : « Courrier Divers RCS » | fenêtre « Écrire « Courrier Divers RCS » » : destinataire BANDE JAUNE GROUPE, **adresse 13 Avenue Louis Bonnet Eymard 38700 CORENC** ; à la première ouverture, canal « Courrier (imprimé) » (lu à l'écran). Un clic hors de la fenêtre l'a refermée (rien d'écrit, journal resté à 31501) ; rouverte, elle reprend la saisie du même dossier et du même modèle (`Pont\PlanTravailActions.cs:326-331`) : la capture est cette seconde ouverture | rien d'écrit | [10](captures/lot47-parcours-10.png) |
| 5 canal | canal « Courriel », `parcours.lot47@exemple.invalid`, modèle « ES RCS — Envoi documents RCS ES » | les cinq champs relus dans la page : destinataire, adresse, Courriel, `parcours.lot47@exemple.invalid`, ES RCS | rien d'écrit (journal 31501, demande 7088276, édition 4454839) | [11](captures/lot47-parcours-11.png) |
| 6 écrire | « Écrire » | « Courrier « Courrier Divers RCS » produit pour BANDE JAUNE GROUPE (1 page) : demande D2635600006 rattachée à 2024B00408 BANDE JAUNE GROUPE. Envoi par courriel à parcours.lot47@exemple.invalid (modèle ES RCS) : « Envoyer par courriel » dans « Documents produits ». » ; PDF « BANDE JAUNE GROUPE / 13 AV Louis Bonnet Eymard / 38700 CORENC » ; « Historique des pièces 33 » | D2635600006 (7088277) : catégorie 880, état V, dossier 198449 ; édition **4454840** : bloc adresse « 13 Avenue Louis Bonnet Eymard 38700 CORENC », envoi par courriel 1, `parcours.lot47@exemple.invalid`, ES RCS, source DOSSIER_RCS 198449 ; `sed.DocumentGed` n° 9 (PDF, 1 page, 67 545 octets) ; journal 31502-31504 | [12](captures/lot47-parcours-12.png) |
| 7 documents | palette → écran « Documents produits » → le courrier | « Courrier Divers RCS — BANDE JAUNE GROUPE · n° 4454840 » ; « Aucun courriel envoyé pour ce document. » ; adresse `parcours.lot47@exemple.invalid` ; « Envoyer par courriel » actif | aucune ligne neuve dans `sed.CourrielDocument` ni `v2.DEMANDE_EDITION_EMAIL` | [13](captures/lot47-parcours-13.png) |
| 8 envoyer | « Envoyer par courriel » | « Le courriel de « Courrier Divers RCS » est parti à parcours.lot47@exemple.invalid (hors production : rangé dans la boîte de dépôt, …\Temp\RigV3\courriels\1246f35a-….eml). » ; « Envoyé le 22/12/2026 20:50 » ; « Supprimer » grisé : « RIG v2 ne retire pas l'édition … : un courriel y est préparé, et il en garde la trace. » | `v2.DEMANDE_EDITION_EMAIL` **2445** (à `parcours.lot47@exemple.invalid`, créé et daté envoyé 20:50:04) ; `sed.CourrielDocument` Id **4** (courriel 5, édition 4454840, ligne 2445, lien `file:///…/RigV3/liens/…`, agent philippe adminjouguet) ; édition 4454840 : envoi par courriel 1 → 0 (n'attend plus d'envoi, `EnvoiDesDocuments.cs:316-317`) ; journal 31505 ; `.eml` de 41 393 octets, `To: parcours.lot47@exemple.invalid` | [14](captures/lot47-parcours-14.png) |

**Aucun courriel n'a quitté le poste** : le serveur de la copie n'a pas `Courriels:Production` (ni dans les `appsettings` du serveur lancé, ni
dans `donnees-dev.ps1`, ni dans l'environnement) : défaut faux, remise « depot » (`Serveur\Socle\Courriels\OptionsCourriels.cs:28-35`,
`:56-58`) ; le courriel est un fichier `.eml` de `%TEMP%\RigV3\courriels` (302 → 303 fichiers) ; l'adresse est en `.invalid`, domaine
réservé que rien ne route.

**`ParcoursCompletCheck` seul sur 7f9d4ac9** : `powershell -NoProfile -File ./tests.ps1 ParcoursCompletCheck -Detail` (20:51-20:55, 243 s)
→ code 1, **174/201**, 27 `ECHEC` : **les 27 mêmes lignes qu'au lot 45** (noms triés comparés à `%TEMP%\lot45\suite\ParcoursCompletCheck.txt` :
`diff` vide) ; **aucun rouge nouveau** ; `PROC_ARRIVEE`, `PROC_DEMANDE` et `PROC_DOCUMENTS_PRODUITS` verts. **`.\compiler.ps1` → code 0**
(20:55), aucune `error CS` ni `error TS`. Journaux : `%TEMP%\l47\parcours-check.txt`, `compiler.txt`.

**Pourquoi 2026B00914 n'a pas d'adresse dans `rcs.Adresse` : l'hypothèse du lot 42 est vérifiée.** Tout relu en lecture seule :
- Le dossier est né dans la V3 : `soc.Journal` 31359, 14/12/2026 13:07, écran « Immatriculation d'une société », agent Guy ADMINTILOT,
  « a créé le dossier RCS 2026 B 00914 » (215737), puis trois modifications (31362, 31365, 31375). Ses fiches sont dans `rec.Entreprise`
  (243241) et `rec.Adresse` (954111 « 11 RUE des Grilles », 954115 « 25 AV Félix Viallet 38000 GRENOBLE ») de la base V3.
- Ni la copie V2 que l'import lit (`rigv3_rep_RIGDEV_20261204_110028`, du 04/12) ni RIG_DEV (`SQL-DEV\DEV`) ne l'ont : 0 ligne
  `DOSSIER_RCS` pour 2026B00914 ou l'id 215737, 0 `ENTREPRISE` 243241, 0 `ADRESSE_BASE` 954111/954115. Plus grand n° 2026B de RIG_DEV :
  2026B00890 ; plus grands ids de la copie V2 : adresse 953044, entreprise 242213, dossier 214710.
- `rcs.Adresse` et `rcs.Identite` (RCS-003 et RCS-004, d3fe8fcf) naissent vides ; l'import les remplit depuis la seule copie V2
  (`dbo.ENTREPRISE`, `dbo.ADRESSE_BASE` : `Serveur\Import\ReglesPersonnes.cs:145`, `:167-186`) ; aucune migration ne reprend les lignes
  de `rec.Adresse` ni de `rec.Entreprise` (`Base\migrations\RCS-003_adresses.sql`, `RCS-004_personnes.sql`). Après l'import n° 3 (22/12
  15:44, `rcs, soc`), `rcs.Adresse` n'a aucun id au-delà de 953044 et `rcs.Identite` aucun au-delà de 242213.
- La lecture a changé avec d3fe8fcf : `LectureDossier.cs:67` lisait `rec.Adresse` sur 20a35345 (lot 31 : « 25 Avenue Félix Viallet »), et
  lit `rcs.Adresse` sur 7f9d4ac9 ; l'adresse que propose la fenêtre « Écrire » vient de cette lecture (`LectureDossier.cs:84-85`,
  `Pont\PlanTravailActions.cs:336`).
- Même cas, dans la copie partagée : **31 dossiers** (`rec.DossierRcs` 214711 à 215737), **32 entreprises** (`rec.Entreprise` sans
  `rcs.Identite`, 242214 à 243241) et **165 adresses** (`rec.Adresse` sans `rcs.Adresse`).
- À l'écran, sans rien écrire (journal resté à 31505) : 2026B00914, ouvert par la palette, affiche « Adresse non renseigné », et « Courrier
  Divers RCS » propose une adresse vide — [capture](captures/lot47-2026B00914-adresse-vide.png).
- Le PDF du courrier lit encore `rec.Adresse` (`Serveur\Socle\Courriers\ExtracteursCourriers.cs:59-65`, reste « RCS-004 » du § 6) : pour
  2024B00408, les deux tables portent la même adresse (658808, relue).

**Qui peut la lever : hors de ce plan, code d'origin (RCS-003/004 et l'import des personnes, d3fe8fcf) — R. VILAIN** : reprendre dans `rcs.*`
les fiches que la V3 a écrites dans `rec.*`, ou décider qu'une copie de dev refaite les abandonne (alors arthur.lepley, `.\donnees-dev.ps1`
sur une copie neuve). Rien n'est corrigé ni écrit en dur ici.

**Vus en chemin, non corrigés** (hors du critère de ce lot) :
- Sur un écran de liste (« Demandes »), Ctrl+K va au champ de recherche de la liste (`web\src\composants\BarreListe.tsx:134`) : la palette
  s'ouvre par Ctrl+K depuis l'accueil ou un dossier.

Les deux autres vus en chemin -- le clic sur une arrivée qui affichait « Dossier introuvable » pour D2635600005, et la palette qui ne
trouvait pas un n° de demande -- sont **corrigés au lot 48** (§ 4.0 bis).

### 4.0 bis Lot 48 (22/12/2026, 21:38-21:43) : une arrivée et la palette ouvrent la demande

**Le défaut** (relevé par le juge du plan au premier pas du parcours, vu par le lot 47) : « Arrivée du courrier » dit « Clic sur une arrivee
pour ouvrir sa demande. », et le clic ouvrait un onglet « D2635600005 » : « Dossier introuvable — Aucun dossier RCS… ». Cause :
`web\src\ecrans\EcranArrivee.tsx` (`ouvrir`) passait le n° de la DEMANDE à `ouvrirDossier` (geste « ouvrirNumero »), qui ne cherche que des
dossiers (`Pont\DossierDuGreffe.cs`, `VientDuGreffe`). La palette proposait « un n° de demande » mais ne cherchait que des dossiers.

**La correction**, sans écran ni moteur neuf (`transverse-arrivees.md`, « Une arrivée ouvre sa demande ») : l'écran remonte le n° de la
demande (« ouvrirDemande ») ; avec le serveur, la page ouvre l'écran « Demandes » sur elle, sa ligne dépliée sur sa fiche (TRA-001,
`RoutesSocleDemandes.Fiche`) ; sans serveur, le dossier de la démonstration, comme avant ; une arrivée sans demande reste sans action. La
palette cherche un n° de demande tapé en entier par la même route, Entrée l'ouvre au même endroit, un n° inconnu donne « Aucun resultat »,
rien de la démonstration ne revient. Le commentaire périmé de `Pont\DossierDuGreffe.cs` (« OuvrirParNumero, exemple: true ») est récrit,
et le paramètre `exemple` qu'il décrivait, que plus aucun appel ne passait depuis le lot 46, est retiré avec `OublierDuGreffe`.

**Preuves** : `.\compiler.ps1` 0. `TransverseArriveesCheck` 0 (TRA-005 CA06, 4 contrôles, vrai serveur en mémoire) ; `PaletteCheck` 0
(8 contrôles) ; contre-épreuve `OuvrirDemande` rendu à `OuvrirParNumero` : les deux à 1 (« dossier « D2635600002 » Dossier non lu »,
5 échecs palette). Vitest : `EcranArrivee.test.tsx` (le clic monté par l'aiguillage réel) rouge avec l'ancien `ouvrir` (« 'ouvrirNumero' »
reçu au lieu de « 'ouvrirDemande' »), suite complète 179 fichiers, 2 449 tests, 0. `TransverseDemandesCheck` 0 ; `SaisieCheck`, qui figeait
l'ancien câblage dans le texte du code, mis au nouveau : 0 ; `TransverseAffairesCheck`, `DossierReelCheck`, `PlanTravailCheck`,
`EcransMainBaseCheck` et 10 autres bancs qui lisent ces fichiers (`AlertesCheck`, `NomMetierCheck`, `MotifCheck`, `OuvertureCheck`,
`ClavierCheck`, `SoclePreferencesCheck`, `SimuEdiCheck`, `RequiCheck`, `CommandesWebCheck`, `EtapesInfoCheck`) : 0 ; `ParcoursCompletCheck` : les 27 mêmes lignes rouges qu'au lot 45
(noms comparés), lignes PROC_ARRIVEE et PROC_DEMANDE vertes.

**À l'écran** : `.\verifier-copie.ps1 -Compte adminjouguet -Fil conv-974 -Id run-run-392302d71376-1 -Theme clair` (copie du lot 48 sur
`main` 671b1409, serveur de la copie sur le port 5101, base `rigv3_rep_dev_commun_20261204_111846`, greffe 3801, bureau caché,
`RIGV3_ETAT` copié, agent `adminjouguet`, rien d'écrit en base), page rendue à 1 600 × 1 000 et pilotée par le port de débogage du
WebView2, comme au lot 47 :

| Pas | Geste | Vu | Capture |
| --- | --- | --- | --- |
| 1 | widget « Arrivées » → « Arrivée du courrier » | A2635600005, « DCA dépôt des comptes annuels », Poste, N Demande D2635600005 ; pied « Clic sur une arrivee pour ouvrir sa demande. » | [01](captures/lot48-01-arrivee-a-cliquer.png) |
| 2 | clic sur l'arrivée A2635600005 | onglet « Demandes », filtre « Demande : D2635600005 », 1 demande « parcours lot 47 », Qualifiée ; fiche « Modifier la demande » dépliée : BANDE JAUNE comptes 2025 - parcours lot 47, dossier 2024B00408, Dépôt de comptes annuels ; « introuvable » absent de la page | [02](captures/lot48-02-demande-ouverte.png) |
| 3 | accueil, barre de recherche, « D2635600005 » | palette : « D2635600005 BANDE JAUNE comptes 2025 - parcours lot 47 · Demande du 22/12/2026 · Dépôt de comptes annuels · Dossier 2024B00408 », Qualifiée ; gestes « Ouvrir la demande » (Entrée), « Copier le n° », pas de « M'attribuer » | [03](captures/lot48-03-palette-numero-demande.png) |
| 4 | Entrée | la même demande, au même endroit que le clic du pas 2 | [04](captures/lot48-04-palette-entree-ouvre-la-demande.png) |
| 5 | « D2635699999 » | « Aucun resultat pour « D2635699999 » » | [05](captures/lot48-05-palette-demande-inconnue.png) |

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

`docs\reconstruction\captures\` : 210 images au lot 48, dont **203 de ce plan** (204 et 197 au lot 47) (les 7 `mjud-*` sont du plan-2e5c5f29). Contrôle du lot 38 : chaque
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
| 39 | `transverse-entreprises-agents.md` | 2 (`lot39-rapprochement-clair`, `-sombre`) |
| 40 | `transverse-references.md`, `transverse-accueil.md` | 4 (`lot40-01` à `-04`) |
| 42 | ce bilan, § 1.5 | 10 (`lot42-01` à `-05` en clair, `lot42-06` à `-10` en sombre) |
| 46 | `transverse-affaires.md` | 7 (`lot46-1` à `-7`) |
| 47 | ce bilan, § 4.0 | 15 (`lot47-parcours-01` à `-14`, `lot47-2026B00914-adresse-vide`) |
| 48 | ce bilan, § 4.0 bis ; `transverse-arrivees.md` | 5 (`lot48-01` à `-05`) |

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
| **Bancs et chantiers de R. VILAIN** : `CouvertureV2Check` (inventaires) ; `EchangesCheck` (évolutions de RIG v2 CBC `df33255ff` et plis perdus `1e3f39e7c`, plus le découpage des demandes mères `4a5abbc7e`, non reproduites : plan-e9308773) ; les 64 comparaisons d'`EditionsCheck` (plan-e7d4ca9f ; 45 au lot 38) ; `RecopieTransfertCheck`, `SocleSupervisionCheck`, `TemoinsCheck` ; `ImportCheck`, dont le contrôle N (3c118957) dépend de la seconde où il tombe (§ 1.3) ; `AnalyseDcaJarvitelCheck`, vert depuis le lot 42, qui s'arrête au lieu d'écrire un échec quand il tombe (plan-d1e0a60a) | code et bancs d'origin | R. VILAIN |
| **RCS-004 remplace `rec.Entreprise` et `rec.Adresse`** (d3fe8fcf) : le rapprochement et les gestes des entreprises sont portés (lot 39) ; 11 fichiers du serveur lisent encore `rec.Entreprise` (relu au lot 42), dont 7 de ce plan (`Arrivees\PlisArrivee.cs`, `Chronologique\RegistreChronologique.cs`, `Courriers\CourriersDuDossier.cs`, `EtiquettesDuGreffe.cs`, `ExtracteursCourriers.cs`, `Editions\ExtracteursEdition.cs`, `Recommandes\CourriersRevenus.cs`) ; `rec.Entreprise` existe encore dans la copie de dev (11 477 lignes) : aucun banc ne rougit | portage en cours dans le chantier RCS-004 (plan-ed72ac5b, lot 17) ; le faire ici, c'était choisir à sa place comment lire `rcs.Personne` et `rcs.Identite` | R. VILAIN avec le chef du plan |
| **Les fiches écrites par la V3 dans `rec.*` avant RCS-003/004** : 31 dossiers, 32 entreprises et 165 adresses de la copie partagée (2026B00914 compris) n'ont rien dans `rcs.Identite`/`rcs.Adresse` ; l'adresse du dossier et celle proposée au courrier y sont vides (§ 4.0) | RCS-003/004 naissent vides, l'import ne lit que la copie V2 (`ReglesPersonnes.cs:145`, `:167-186`) ; code d'origin | R. VILAIN (reprendre ces fiches dans `rcs.*`) ; sinon arthur.lepley (copie de dev refaite, qui les abandonne) |
| **Les lectures `v2` de ce plan** : inscrites avec leur commit dans `LecturesV2Check` (lots 41 et 44 ; banc vert au lot 42), à porter vers `ref`/`rcs`/`pcol` | aucune des 78 tables lues n'a encore sa table V3 remplie par l'import (`phase-3-bancs.md`, lot 41) | R. VILAIN et le chef du plan |
| **La copie de dev partagée** : réimportée et `ref.DateTravail` réparée au lot 42, le banc qui la migrait à moitié corrigé (§ 1.5) ; restent les 275 lignes que la copie partielle de RIG_DEV n'a pas (`EditionsCheck`) et le gabarit REDA du poste | geste sur le poste | arthur.lepley : `.\donnees-dev.ps1 -Completer` |
| **L'import « seulement les nouveaux »** (`Serveur\Import\MoteurImport.cs:104-110`) : il ne remplit ni une colonne remise à une table déjà importée (TRA-017 après REF-002 : `ref.DateTravail` réparée à la main au lot 42 ; `TRA-017_dates-travail.sql:6` dit le contraire) ni, hypothèse, les lignes ajoutées depuis à une table importée (21 écarts `pcol` et `rcs`, § 1.5) | code d'origin | R. VILAIN |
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
- `FenetreVueCheck` vert, tant que la session Windows du poste est déconnectée : son écran de remplacement n'a que 540 px de large
  (§ 1.3). À rejouer session ouverte, sur l'écran d'arthur.lepley.

## Annexe — le script de la mesure

`docs\reconstruction\phase-3-mesure.py` (une seule source, il n'est pas recopié ici). À lancer par `python -I
docs\reconstruction\phase-3-mesure.py [dossier du dépôt]` (par défaut le dépôt qui le contient) ; il lit, n'écrit rien ; code 0 si les 46
stories sont faites, 1 sinon.
