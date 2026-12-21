# Phase 3 — bilan : mesure, parcours de bout en bout, bancs (lot 18)

Lot 18 du plan « Reconstruction de RIG — phase 3 : socle commun des métiers et documents » (`plan-78e3a1ea`, fil chef `conv-892`),
21/12/2026, poste d'arthur.lepley. Copie de travail partie d'`origin/main` (`170dd5ea`) puis réunie avec `main` (`dbc9b70c`, lots 1 à 17,
19 à 23) : `aab5e03c`, sans conflit (`git merge-tree` vide).

## En bref

| Demandé | Résultat | Preuve |
| --- | --- | --- |
| (1) `avancement_carnet.py --reste` : TRA, SED et EXP-013 à 0 | **Mesure de remplacement** : le carnet et le script ne sont pas sur ce poste. Même règle, appliquée aux critères que chaque lot a déclarés dans sa notice : **44 stories sur 44 faites, 249 critères tous cités par un banc**. Une story restait (TRA-019 CA04), corrigée ici | tableau § 1, script en annexe |
| (2) parcours pli → demande → affaire → courrier → courriel → GED, sur la copie de dev, bureau caché | **Joué à l'écran, chaque étape capturée et relue**. Un trou entre lots **corrigé** (adresse du courrier d'un dossier RCS). Un trou **non comblé**, faute de choix produit : un courrier écrit depuis la barre d'un dossier RCS ne s'envoie pas par courriel et ne se retrouve pas dans la GED à l'écran. La fin de chaîne (courrier → GED → retrouvé → courriel) est prouvée sur une instance judiciaire | § 2 et § 3, 15 captures |
| (3) `.\compiler.ps1` et `.\tests.ps1` complets | `compiler.ps1` : **code 0**. `tests.ps1` : **code 1** : 16 bancs rouges sur 110 ; **aucun ne vient de ce lot** — 2 venaient de mon environnement (verts rejoués), 14 sont rouges à l'identique sur une copie propre du même commit (rouges d'avant le plan). Le critère « à 0 » n'est **pas tenu** | § 4 |
| (4) ce document | écrit | — |

## 1. La mesure du carnet

**Ce qui n'a pas pu être fait.** `python -I R\controles\avancement_carnet.py --reste` ne se lance pas depuis ce poste :
`C:\Users\raphael.vilain\Documents\Autowin\refonte-rig` n'existe pas (constaté le 21/12/2026, `ls` : « No such file or directory »), et le chef
du plan a décidé de ne plus le chercher. Les critères des stories ne sont donc pas ceux du carnet : chaque lot les a déduits des sources de
RIG v2, numérotés lui-même, et marqués « à recaler sur le carnet » dans sa notice.

**La mesure faite à la place** applique la règle du script (« une story est faite quand chacun de ses CAxx est cité « <ID> CAxx » par un banc,
`tests\` ou `web\**\*.test.tsx` ») aux critères déclarés dans les notices `docs\reconstruction\transverse-*.md` et `editions-*.md` (lignes de
tableau `| CA01 |` sous le titre de la story, `| TRA-003 | CA01 |`, `| SED-018 CA01 |`, ou plage « `TRA-017 CA01` à `CA10` »). Script en annexe.

Commande : `python -I mesure.py <copie>` (annexe), **code 0** :

| Story | Critères | Cités | | Story | Critères | Cités |
| --- | --- | --- | --- | --- | --- | --- |
| TRA-001 | 8 | 8 | | SED-001 | 7 | 7 |
| TRA-002 | 6 | 6 | | SED-002 | 4 | 4 |
| TRA-003 | 5 | 5 | | SED-003 | 8 | 8 |
| TRA-004 | 8 | 8 | | SED-004 | 5 | 5 |
| TRA-005 | 5 | 5 | | SED-005 | 5 | 5 |
| TRA-006 | 8 | 8 | | SED-006 | 5 | 5 |
| TRA-007 | 5 | 5 | | SED-007 | 5 | 5 |
| TRA-008 | 5 | 5 | | SED-008 | 11 | 11 |
| TRA-009 | 7 | 7 | | SED-009 | 5 | 5 |
| TRA-010 | 5 | 5 | | SED-010 | 5 | 5 |
| TRA-011 | 4 | 4 | | SED-011 | 4 | 4 |
| TRA-012 | 6 | 6 | | SED-013 | 4 | 4 |
| TRA-013 | 7 | 7 | | SED-015 | 5 | 5 |
| TRA-014 | 4 | 4 | | SED-016 | 8 | 8 |
| TRA-015 | 6 | 6 | | SED-017 | 3 | 3 |
| TRA-016 | 5 | 5 | | SED-018 | 7 | 7 |
| TRA-017 | 10 | 10 | | SED-019 | 3 | 3 |
| TRA-018 | 5 | 5 | | EXP-013 | 5 | 5 |
| TRA-019 | 4 | 4 | | | | |
| TRA-020 | 5 | 5 | | | | |
| TRA-021 | 7 | 7 | | | | |
| TRA-022 | 6 | 6 | | | | |
| TRA-023 | 6 | 6 | | | | |
| TRA-024 | 2 | 2 | | | | |
| TRA-025 | 5 | 5 | | | | |
| TRA-026 | 6 | 6 | | | | |

**44 stories, 0 restante, 249 critères.** Aucune ligne de critère sans story ; aucun banc ne cite une story hors de ce plan.

- **TRA-019 CA04 — restait, corrigée.** La notice de l'accueil (`transverse-accueil.md`) déclare CA04 « la barre du bas du nouvel accueil grise
  les écrans interdits ; une pastille dont tous les écrans sont interdits est grisée entière ». Son test (`web\src\accueil\nouveau\Dock.test.tsx`)
  citait « TRA-019 CA03 » (le menu) : CA04 n'était prouvé par rien, et la pastille grisée entière n'avait aucun test. Le test cite maintenant
  CA04, et un second test « TRA-019 CA04 » prouve la pastille grisée entière (jumeau : un seul écran permis la laisse ouvrable).
  `npx vitest run src/accueil/nouveau/Dock.test.tsx` : **13 verts**. Contre-épreuve : la classe `na-interdit` retirée de la pastille
  (`Dock.tsx`) → **1 échec sur 13**, fichier restauré à l'identique (`git diff` vide).
- **SED-012 et SED-014** : aucun lot du plan ne les porte, aucun fichier du dépôt ne les nomme, ni la demande du plan. Soit le carnet n'a pas
  ces numéros, soit elles restent : **à vérifier sur le poste qui a le carnet**.

## 2. Le parcours de bout en bout, à l'écran

**Comment.** `.\verifier-copie.ps1 -Compte arthur.lepley -Id run-run-04f5d84dfea1-1` : l'application **et le serveur de cette copie**
(port 5101), branchés sur la copie de dev Docker (`rigv3_rep_RIGDEV_v3_20261204_110028`, greffe 3801), sur le bureau caché d'Autowin,
réglages copiés (`RIGV3_ETAT`). Agent de test `arthur.lepley` (pas l'agent de l'utilisateur, `ADMINSINTES`). Les écrans sont pilotés par
l'arbre d'accessibilité (`hdesk-arbre.ps1`, `hdesk-act.ps1`), chaque étape photographiée (`hdesk-observe.ps1`) puis relue, et la base de
dev relue en lecture après chaque geste. Captures : `docs\reconstruction\captures\phase-3-parcours-*.png`.

| # | Geste à l'écran | Ce que l'écran a dit | Relu en base | Capture |
| --- | --- | --- | --- | --- |
| 1 | « Courrier du jour » → « Enregistrer un pli » : Poste, « Dépôt des comptes annuels », nom, dossier 2026B00914 | « Pli n°A2635500004 enregistré (Poste, 21/12/2026) : demande D2635500004 créée, demande d'arrivée D2635500003. » | D2635500004 : DCA, Q, dossier 215737, affaire 5516342 (neuve) ; journal 31452-31454 | `-01-pli-saisi`, `-02-pli-enregistre` |
| 2 | « Demandes reçues » | la demande en tête : Qualifiée, Dépôt de comptes annuels, dossier 2026B00914, LEPLEY Arthur | — | `-03-demande` |
| 3 | demande cochée → « Rattacher à une affaire… » → n° de demande D2634856103 (une demande antérieure du même dossier) → « Rattacher » → « Oui » | « 1 affaire trouvée » (5516327, 14/12/2026, −173,97 €, V3-26-000135) ; puis « Demande D2635500004 rattachée à l'affaire 5516327 (elle était dans l'affaire 5516342). » | `DMND_ID_AFFRE` 5516327, `DMND_DATE_MODIFICATION` 11:54:45 ; journal 31462 | `-04-recherche-affaire`, `-05-demande-rattachee` |
| 4 | « Ouvrir le dossier » → page de 2026B00914 LOT56D GRILLE CONSEIL → barre « Écrire » : « Courrier Divers RCS » | « Courrier « Courrier Divers RCS » produit pour LOT56D GRILLE CONSEIL (1 page). » ; le PDF du moteur commun s'affiche : TRIBUNAL DE COMMERCE DE GRENOBLE, LOT56D GRILLE CONSEIL, 25 AV Félix Viallet, 38000 GRENOBLE | édition 4454832 (`LOT1_CDIV`, phase E, destinataire « 25 Avenue Félix Viallet 38000 GRENOBLE ») ; journal 31465-31466 | `-06-dossier`, `-07-courrier-produit` |
| 5 | (sans geste) rangement en GED | — | `sed.DocumentGed` n°2 : `B26124D7-…`, origine PRODUIT, affaire DOSSIER_RCS 215737, empreinte posée ; le PDF se relit par `GET /socle/greffes/3801/ged/documents/{numero}/fichier` (200) | — |
| 6 | « Documents produits » → le courrier → adresse saisie → « Envoyer par courriel » | **bouton grisé** : « L'édition « Courrier Divers RCS » n'a pas de modèle de courriel : choisissez le canal Courriel et son modèle dans le panneau Éditions. » — et le panneau Éditions du dossier dit « Aucune édition en attente » | — | `-08-documents-produits`, `-09-courriel-rcs-grise` |
| 7 | page de l'instance 2025R00406 → « Écrire » → « Fiche Instance » | « Courrier « Fiche Instance » produit pour Document interne (1 page). » (« Rôle n° : 2025R00406 ») | édition 4454833 ; `sed.DocumentGed` n°3 (INSTANCE 489949) ; `v2.VIDIGED_INDEX` 278396 (nature ASS, état V) ; journal 31467-31468 | `-10-courrier-instance` |
| 8 | « Documents judiciaires » | le document **retrouvé** en tête : « Fiche Instance · 2025R00406 · Assignation · Validé » ; « Afficher le document » l'ouvre depuis la GED (« PDF · 1 page », « Rôle n° : 2025R00406 ») | — | `-11-ged-retrouve`, `-12-ged-affiche` |
| 9 | « Envoyer par e-mail » : modèle « Jugement », destinataire, adresse `parcours.lot18@exemple.invalid` → « Envoyer » | 1er essai : « Rien n'est enregistré : Vous n'êtes pas autorisé à exécuter le processus 'GEDJUD_EDITION'. » (règle de RIG v2 ; l'agent de test ne l'a pas). Fonction donnée le temps de l'essai, puis : « 1 document(s) diffusé(s) à 1 destinataire(s) : 1 courriel(s) préparé(s), envoyés au prochain passage de la file. » | `v2.DEMANDE_EDITION_EMAIL` 2442 (édition 4454834, type Jugement), journal 31469 | `-13-diffusion-refus-droit`, `-14-courriel-prepare` |
| 10 | passage de la file (`POST …/editions/courriel/passage`, 5 minutes après la préparation : règle SED-008 CA08) | `{"groupes":1,"envoyes":1,"erreurs":0, … "Courriel parti à parcours.lot18@exemple.invalid (1 document(s))."}` ; « Documents produits » : « Fiche Instance — Maitre Test Parcours — Envoyé le 21/12/2026 12:22 à parcours.lot18@… » | ligne 2442 datée 12:22:46 ; `%TEMP%\RigV3\courriels\77ffad7e-….eml` (To, Subject « Jugement », lien `file:///…/RigV3/liens/20261221/17cdbeb4-….pdf`, PDF relu : « Rôle n° : 2025R00406 ») | `-15-courriel-envoye` |

**Aucun courriel n'a quitté le poste** : le serveur de dev n'a pas `Courriels:Production`, chaque courriel est un `.eml` dans la boîte de
dépôt, et l'adresse est en `.invalid`.

**Le premier essai (dossier 2022B01952 FORMABUZZ)** s'est arrêté à l'étape 4 : « L'adresse du destinataire est obligatoire. Courrier non
écrit » (capture `-07b-courrier-refuse-sans-adresse`). C'est la donnée : la copie de dev n'a pas l'inscrit personne morale de ce dossier
(`v2.INSCRIT_PM` : 0 ligne), donc pas d'établissement référent ni d'adresse sur sa page, et RIG v2 refuse de même. Sur 13 dossiers interrogés
par la route de la page, 10 n'ont pas d'adresse (copie partielle de RIG_DEV, 200 lignes par table) ; le parcours a été rejoué sur 2026B00914.

**Ce qui reste dans la copie de dev** (données de dev, jamais SQL-DEV ni la production) : les plis A2635500002 et A2635500004 et leurs
quatre demandes (D2635500001 à 004), deux rattachements (D2635500002 → affaire 5516291, D2635500004 → 5516327), les éditions 4454831 à
4454834, les documents GED 1 à 3 et l'index 278396, le courriel 2442, leurs lignes de journal. La fonction `GEDJUD_EDITION` donnée à
`arthur.lepley` (`soc.CompteFonction`, origine « ancien », détail « LOT18-PARCOURS a retirer ») a été **retirée** aussitôt après l'étape 9
(`soc.Droit` relu : 0 ligne).

## 3. Les trous entre lots

### 3.1 Corrigé : l'adresse imprimée sur le courrier d'un dossier RCS

**Constat à l'étape 4.** Le premier PDF de 2026B00914 portait « 11 RUE des Grilles 38000 GRENOBLE », alors que la page du dossier, son
Kbis et l'édition elle-même (`DMNED_BLOC_ADRESSE_DESTINATAIRE`) disent « 25 Avenue Félix Viallet » : le siège a été transféré, la fiche
entreprise (`rec.Entreprise.IdAdresse`) a gardé l'ancienne adresse. Le courrier serait parti à l'ancien siège.

**Cause** (`Serveur\Socle\Courriers\ExtracteursCourriers.cs`, `ExtracteurDossierRcs`, lot 9) : l'étape « Info sur le Dossier RCS » prenait
toujours la fiche entreprise. RIG v2 prend l'**établissement référent**, et la fiche entreprise seulement sans lui
(`RIG\DLL\EtapeRCS\Rig_Etape_Dossier_Rcs\ETP_RCS\OPE_DOSSIER_RCS.cs:122-127`, FDDA 14179) — la règle que la page du dossier
(`LectureDossier`) et les relances (`DestinataireDossierV2`) appliquaient déjà.

**Correction, sans doublon** : la règle existante `DestinataireDossierV2.ReferentAsync` se lit maintenant aussi hors d'un geste
(connexion + transaction, la version « geste » délègue) ; ses deux sondes de schéma (`DemandeClotureeV2.TableAsync`, `.ColonneAsync`) de
même. L'extracteur l'appelle. Fichiers : `ExtracteursCourriers.cs`, `Serveur\Socle\EcransGeneres\DestinataireDossierV2.cs`,
`Serveur\Socle\EcransMain\DemandeClotureeV2.cs`.

**Preuve.** Contrôle ajouté au banc du lot 9 (`tests\TransverseCourriersCheck`, « TRA-013 CA06 : un dossier dont le siège a été transféré
reçoit son courrier à l'adresse de son établissement siège… ») : **rouge avant la correction** (`.\tests.ps1 TransverseCourriers` code 1,
1 échec « ancienne adresse imprimée », 39 autres verts), **vert après** (code 0, 40 contrôles). Le jumeau (un dossier sans établissement :
la fiche entreprise) est le contrôle CA06 existant, resté vert. À l'écran, rejoué après la correction : PDF au « 25 AV Félix Viallet »
(capture `-07-courrier-produit`).

### 3.2 Non comblé — choix produit : le courrier écrit depuis la barre d'un dossier RCS

> **Comblé au lot 24** (21/12/2026, voies A + B décidées par le chef, et C, D) : le courrier est posé sur sa demande `COURRIER` close,
> rattachée au dossier ; son canal et son destinataire se choisissent avant d'écrire ; le parcours a été rejoué sur 2026B00914 jusqu'à
> « Envoyé le » et une suppression. Détail et preuves : `transverse-courriers.md`, section « La demande, le canal, le destinataire ».

Écrit par la barre « Écrire » (lots 9 et 23), le courrier est produit **sans demande** : c'est l'écart que le lot 9 a nommé
(`CourriersDuDossier.cs`, « L'édition est posée sans la demande du processus (COURRIER, COURRIER_D) »). Le parcours en montre le prix,
sur trois lots :

| Conséquence | Où | Constaté |
| --- | --- | --- |
| il **ne s'envoie pas par courriel** : le lot 14 exige un modèle de courriel choisi dans le panneau Éditions (lot 1), qui ne montre que les éditions **en attente d'une demande** ; la diffusion de la GED (lot 15) ne vaut que pour une affaire judiciaire | `ReglesEnvoi.MotifNonEnvoyable`, `ClasseurJudiciaire.DiffuserAsync` | étape 6, bouton grisé |
| il **n'apparaît pas dans l'« Historique des pièces »** du dossier, qui liste les éditions des demandes du dossier | `LecturePiecesDossier.RequeteEditions` | 26 pièces avant et après le courrier (captures `-06` et `-07`) |
| sa **suppression ne se vérifie pas** | lot 12 | « La suppression ne se vérifie pas : l'édition n'est rattachée à aucune demande de la base du greffe. » |
| rangé en GED (`sed.DocumentGed`, affaire DOSSIER_RCS), **aucun écran ne le retrouve** : « Documents judiciaires » ne lit que l'index judiciaire | `LectureGedJud` | seule la route `RoutesGed.Documents` le rend |

Dans RIG v2, `PROC_COURRIER` crée la demande `COURRIER` rattachée au dossier (`DMND_ID_DSRCS`), et le tableau d'édition lot 2 propose à la
validation le canal (courrier, courriel et son modèle) (`RIG\DLL\Processus\PROC_COURRIER\contexte.md`). Trancher demande un choix que ce
lot ne fait pas seul :

- **A.** écrire la demande `COURRIER` close, rattachée au dossier, et la poser sur l'édition (`DemandeClotureeV2.EcrireAsync` existe) :
  règle l'historique des pièces et la suppression, pas le courriel ;
- **B.** proposer dans la barre, avant d'écrire, le canal et le modèle de courriel (le tableau lot 2 de RIG v2) : règle le courriel ;
- **C.** dans « Documents produits », laisser choisir un modèle quand l'édition n'en a pas (RIG v2 ouvre alors un envoi manuel,
  `PROC_DEMANDE\RESULTATS\OPE_RESULTATS.cs:513-523`) : règle le courriel, change la règle SED-008 CA03 ;
- **D.** un écran des documents GED d'un dossier RCS (la route `RoutesGed.Documents` existe) : règle « retrouvé ».

### 3.3 À valider : les destinataires de la barre « Écrire »

- **Une instance** : la barre n'envoie aucun destinataire ; « Demande de Provision » est refusée (« Le courrier « Demande de Provision »
  exige un destinataire ; L'adresse du destinataire est obligatoire. »). Seuls les courriers sans destinataire (document interne) s'écrivent
  depuis la page d'une instance. RIG v2 fait choisir le destinataire.
- **Un dossier RCS** : le destinataire est l'établissement référent de la page ; le `PROC_COURRIER` actuel de RIG v2 propose l'adresse de la
  fiche entreprise (`ENTRP_ID_ADRBS`), modifiable, et nomme lui-même cet écart avec son ancien VB6 (« à comparer sur quelques dossiers »).

### 3.4 Petits défauts vus en chemin (signalés, non corrigés : hors de ce lot)

- Écran « Demandes », panneau « Rattacher à une affaire… » : il réduit la liste à trois lignes et son titre chevauche la troisième
  (`web\src\ecrans\EcranDemandes.tsx:554`, capture `-05`).
- Page d'un dossier pour l'agent de test : la colonne « Informations non lues » affiche « Accès au dossier refusé » (captures `-06`, `-07`).
- La GED judiciaire classe une « Fiche Instance » produite en nature « Assignation » (ASS, la nature par défaut du greffe : lot 15).

## 4. Compilation et bancs

| Commande | Résultat |
| --- | --- |
| `.\compiler.ps1` (après chaque changement, et à la fin) | **code 0** : application, serveur, écrans React ; 0 `error CS`, 0 `error TS` |
| `npx vitest run src/accueil/nouveau/Dock.test.tsx` | **13 verts** ; contre-épreuve 1 échec (§ 1) |
| `.\tests.ps1 TransverseCourriers` | **rouge avant la correction** (1 échec, § 3.1), **code 0 après** : 40 contrôles |
| `.\tests.ps1` complet (110 bancs, 4 893 s) | **code 1 — 16 rouges**, détaillés ci-dessous |

Les 16 rouges de la suite complète :

- **2 venaient de mon environnement, verts rejoués seuls** : `NouvelAccueilCheck` ne se construisait pas (MSB3021 : son exécutable était
  celui de l'application que j'avais ouverte sur le bureau caché) → rejoué après fermeture, **code 0** ; `AnalyseDcaStockageCheck` vérifie
  que la copie de dev partagée ne bouge pas pendant qu'il tourne, et mon passage de la file des courriels (12:22, étape 10) a écrit
  `DEMANDE_EDITION` et `DEMANDE_EDITION_EMAIL` pendant ce temps → rejoué seul, **code 0** (74 contrôles).
- **14 sont rouges à l'identique sur une copie propre du même commit** (`aab5e03c`, sans les changements de ce lot ; mêmes codes, mêmes
  nombres d'échecs) — ceux d'avant le plan ou d'`origin`, que les lots 16, 17 et 19 ont déjà nommés : `ActualitesCheck` 1,
  `CouvertureV2Check` 3, `EchangesCheck` (code 1), `EcransMainBaseCheck` 9, `EditionsCheck` (plantage), `GedCheck`, `SaisieCheck` et
  `SimuEdiCheck` (ne compilent plus), `NumerotationSeriesCheck` 1, `OngletsCheck` 27, `ParcoursCompletCheck` 28 (la même liste d'échecs
  sur les deux copies : 22 écrans Expresso, 4 écrans faits main, `PROC_SURVIP` « Appliquer les traitements » en 500, la porte de Jarvitel des
  commandes web en 403), `SocleIdentiteCheck` 2, `SoclePassageCheck` 1, `SocleSupervisionCheck` 1.

**Le critère « `tests.ps1` complet à 0 » n'est donc pas tenu** : aucun rouge ne vient de ce lot, mais ces 14 bancs restent rouges sur
`main` ; le lot 19 en a nommé les causes (`phase-3-bancs.md`).

## 5. Ce qui reste à valider avec un greffe

Chaque notice de lot a sa section « Écarts nommés (codé comme RIG v2, à valider) » ; en voici l'essentiel, par sujet.

| Sujet | À valider | Notice |
| --- | --- | --- |
| Le carnet | les 249 critères sont numérotés par les lots, à recaler sur `R\carnet` ; SED-012 et SED-014 ; la mesure `avancement_carnet.py` elle-même | toutes |
| Les documents | la V3 produit un **PDF**, RIG v2 un `.doc` à retoucher dans Word ; seuls `FUSION_RIG` et `FUSION_ASPOSE` ; images de fusion, datamatrix et codes-barres non posés ; extracteur `PROC_COLL` partiel ; mise en page approchée | `editions-moteur.md` |
| Les courriers | le courrier sans demande (§ 3.2) ; le corps du courrier libre saisi à l'écran, que la maquette `LOT2_COURRIER_LIBRE` de RIG_DEV n'imprime pas ; les destinataires de la barre (§ 3.3) | `transverse-courriers.md` |
| Le courriel | simulé (boîte de dépôt, lien `file:///`) ; en production le paramètre `LIEN_PIECE_JOINTE_MAIL_GREFFE` ; « Relancer » envoie aussitôt ; relance automatique éteinte sans `NB_RETRY_ENVOI_MAIL` (absent de RIG_DEV) | `editions-envoi.md` |
| L'impression | simulée (un PDF par envoi) ; imprimée à la demande dans le geste | `editions-impression.md` |
| La GED | fichier dans `v2.GED_RIG`, pas dans VidiGED ; document produit classé « Validé » à la nature par défaut ; la diffusion ne crée pas la demande par entité de RIG v2 | `editions-ged.md` |
| Le suivi des documents | seuls les documents produits sont listés ; critères de la File des éditions non repris | `editions-suivi.md` |
| Le registre chronologique | signature ECDSA chaînée de la V3 au lieu de CertSign ; ni `REGISTRE_AUTHENTIQUE` ni `INSRC_ID_RGAUT` ; maquette de la V3 ; pas d'écran REGR | `editions-chronologique.md` |
| L'outre-mer et la purge | heures d'ouverture et fenêtre de la purge de nuit (hypothèses) ; sort d'une demande gardée | `editions-exploitation.md` |
| Les arrivées, demandes, affaires | règles de RIG v2 reprises, écarts nommés dans chaque notice | `transverse-arrivees.md`, `-demandes.md`, `-affaires.md` |
| L'accueil et les droits | les codes `PROC_…` du menu ne sont pas des fonctions de RIG_DEV : sur ces données, ni le menu ni la barre ne grisent personne ; correspondance à valider avec le métier | `transverse-accueil.md`, `socle-droits-gestes.md` |
| La coexistence avec RIG v2 | la recopie V3 → V2 ne porte que les fiches `rec.*` et les tables de `Serveur\Recopie` : un geste V3 sur `PROCEDURE_COLLECTIVE`, `PREVENTION`, `PARTIE`, `DEBITEUR_END`… n'atteint pas RIG v2 d'un greffe en coexistence | `transverse-entreprises-agents.md` |
| Réglages, références, exports, recommandés | écarts nommés dans chaque notice | `transverse-reglages.md`, `-references.md`, `-exports.md`, `-recommandes.md` |

## 6. Ce qui ne se fait pas depuis ce poste

- `avancement_carnet.py` et le carnet `R\carnet` (absents) ; la comparaison des critères au carnet.
- Un vrai courriel, une vraie impression : simulés hors production.
- Un parcours sur des dossiers complets : la copie de dev garde 200 lignes par table (§ 2, FORMABUZZ).

## Annexe — le script de la mesure de remplacement

À lancer par `python -I mesure.py <dossier de la copie>` ; il lit, n'écrit rien.

```python
"""Mesure de remplacement d'avancement_carnet.py (carnet absent du poste).
Critères déclarés = tableaux des notices docs/reconstruction/{transverse,editions}-*.md.
Fait = chaque CAxx cité « <ID> CAxx » par un banc (tests/** ou web/**/*.test.tsx)."""
import os, re, sys, glob, json
depot = sys.argv[1]
ID = r'(?:TRA|SED|EXP)-0\d\d'
perimetre = [f'TRA-{i:03d}' for i in range(1, 27)] + [f'SED-{i:03d}' for i in range(1, 20)] + ['EXP-013']
declares, ambigus = {}, []
for doc in sorted(glob.glob(os.path.join(depot, 'docs/reconstruction/transverse-*.md')) + glob.glob(os.path.join(depot, 'docs/reconstruction/editions-*.md'))):
    txt = open(doc, encoding='utf-8').read()
    ids_doc = sorted(set(re.findall(ID, txt)))
    courant = ids_doc[0] if len(ids_doc) == 1 else None
    for i, a, b in re.findall(rf'({ID}) (CA\d\d)`?\s*à[\s>]*`?(CA\d\d)', txt):
        for k in range(int(a[2:]), int(b[2:]) + 1): declares.setdefault(i, set()).add(f'CA{k:02d}')
    for ligne in txt.splitlines():
        if ligne.startswith('#'):
            h = sorted(set(re.findall(ID, ligne)))
            if len(h) == 1: courant = h[0]
            elif len(h) > 1: courant = None
            continue
        m = re.match(rf'^\|\s*\**({ID})\**\s+(CA\d\d)\s*\|', ligne) or re.match(rf'^\|\s*\**({ID})\**\s*\|\s*(CA\d\d)\s*\|', ligne)
        if m:
            declares.setdefault(m.group(1), set()).add(m.group(2)); continue
        m = re.match(r'^\|\s*\**(CA\d\d)\**\s*\|', ligne)
        if m:
            if courant: declares.setdefault(courant, set()).add(m.group(1))
            else: ambigus.append((os.path.basename(doc), m.group(1), ligne[:90]))
cites = {}
fichiers = [p for p in glob.glob(os.path.join(depot, 'tests/**/*'), recursive=True) if os.path.isfile(p) and not re.search(r'[\\/](bin|obj|node_modules)[\\/]', p)]
fichiers += glob.glob(os.path.join(depot, 'web/src/**/*.test.tsx'), recursive=True)
for p in fichiers:
    try: txt = open(p, encoding='utf-8', errors='ignore').read()
    except Exception: continue
    for i, ca in re.findall(rf'({ID}) (CA\d\d)', txt):
        cites.setdefault(i, {}).setdefault(ca, set()).add(os.path.relpath(p, depot))
print(f'{"Story":8} | {"déclarés":8} | {"cités":5} | reste')
print('-' * 60)
reste_total = 0
for s in perimetre:
    d = declares.get(s, set()); c = set(cites.get(s, {}))
    manque = sorted(d - c)
    trous = []
    if c:
        n = max(int(x[2:]) for x in c | d)
        trous = [f'CA{k:02d}' for k in range(1, n + 1) if f'CA{k:02d}' not in c and f'CA{k:02d}' not in d]
    etat = 'FAIT' if d and not manque and not trous else ('AUCUN CRITÈRE' if not d and not c else 'RESTE')
    if etat != 'FAIT': reste_total += 1
    print(f'{s:8} | {len(d):8} | {len(c):5} | {etat} {" ".join(manque)} {"trous:" + " ".join(trous) if trous else ""}')
print('-' * 60)
print(f'{len(perimetre)} stories, restantes : {reste_total}')
if ambigus:
    print('\nLignes CA sans story attribuable :')
    for a in ambigus: print('  ', a)
extra = sorted(set(cites) - set(perimetre))
print('\nAutres stories citées par des bancs (hors plan) :', len(extra))
```
