# Transverse — exporter une liste vers un tableur, lancer une requête préparée

Lot 11 du plan « Reconstruction de RIG — phase 3 » (plan `plan-78e3a1ea`, fil chef `conv-892`), 2026-12-18.
Story **TRA-026** du carnet `C:\Users\raphael.vilain\Documents\Autowin\refonte-rig\carnet\socle-transverse.json`.
Banc : `.\tests.ps1 TransverseExports` ; écran : `web\src\composants\BarreListe.test.tsx`.

> **Le carnet n'est pas sur le poste qui a construit ce lot** (ni `refonte-rig\carnet`, ni
> `refonte-rig\controles\avancement_carnet.py` : `C:\Users\raphael.vilain\Documents` absent, disque entier et
> archives des conversations fouillés). Les critères ci-dessous sont **déduits des sources V2** et numérotés par
> ce lot : leur texte et leur numérotation sont **à confronter au carnet** (question posée au fil chef).

## Ce qui existait, ce qui a été retiré, ce que fait ce lot

- La demande partait des écrans `PROC_PARAM_LISTEEXCEL` (Listes Excel) et `PROC_LISTEEXCEL` (Export Excel) et de
  `LecteurParametrageListesExcel.cs` / `EcrivainParametrageListesExcel.cs`. **Ils n'existent plus** : retirés de la V3
  le 03/12/2026 à la demande de l'utilisateur (commit `4beff5fb`, conv-2336 ; `Pont\MenuAccueil.cs`, liste
  `Retires`). Ce lot **ne les ressuscite pas** : les rétablir est une décision de l'utilisateur (comme Expresso,
  rétabli « EN ENTIER » le 03/12). Leur classeur, lui, est resté : `Serveur\Socle\EcransGeneres\ClasseurExcel.cs`.
- **Lancer une requête préparée** existait déjà : « Requêtes métier » (`PROC_REQUETES`,
  `EcrivainRequetesMetier.cs`, lot 4 du plan « Copie de dev de RIG v3 enrichie »). Ce lot le **prouve** pour
  TRA-026 (CA05, CA06), sans le modifier.
- **Exporter une liste** n'existait qu'en CSV (`actionsExportCopie`, export de la **sélection**) : un texte
  qu'Excel devine. Ce lot ajoute « **Exporter** » à la barre des listes : la liste **affichée** en vrai classeur
  `.xlsx`.

## La V2

Toute grille de RIG v2 (`RigDataGridView.Exporter` / `ToCsv`,
`D:\RigApplication\Source\Outils\DLL\RigControls\RigDataGridView.cs:1269-1365`, raccourci Ctrl Maj X `:458`)
écrit ce que l'agent **voit** — colonnes visibles et leurs entêtes, lignes visibles, valeur **affichée** de chaque
cellule — dans un fichier `.csv` (« Fichier Excel (*.csv) »), au séparateur du poste. Aucun droit n'est demandé.
L'export d'une requête (`PROC_REQUETES\OPE_RESULTAT.cs:227-262`) refuse une liste vide : « Il n'y a aucune donnée
à exporter. » (`:235-238`).

## Les critères (déduits, à confronter au carnet) et leur preuve

| CA | Ce qui est vérifié | Contrôles |
|---|---|---|
| CA01 | la liste affichée (colonnes, lignes filtrées, ordre) revient en classeur `.xlsx`, **relu sans le code qui l'écrit** : titre en A1, entêtes ligne 3, lignes dans l'ordre, tableau, volets figés, tableau croisé ; un paquet OOXML, pas un CSV | banc (serveur, pont), `BarreListe.test.tsx` |
| CA02 | chaque cellule garde son **type** : nombre, montant (« 1 234,50 € »), décimal du serveur (« 18.60 »), date, date et heure ; restent texte : zéro de tête (« 004151 », « 01000 »), numéro de gestion, date impossible, date avant 1900, plus de 15 chiffres, « 1.1 » ; « — » est une cellule vide | banc |
| CA03 | rien n'est exporté d'une liste vide (message de RIG v2), sans colonne, ou dont une ligne est boiteuse ; l'écran affiche le motif, sans fichier ; sans serveur ou sans greffe, le motif le dit | banc, `BarreListe.test.tsx` |
| CA04 | seul un agent admis dans le greffe exporte : 401 sans session, 404 greffe hors catalogue | banc |
| CA05 | une requête préparée se lance avec ses critères (par défaut ou saisis) : résultat en classeur relu, exécution dans la file des éditions (`REPORT_SQL`, processus `REQUETES`) et au journal | banc |
| CA06 | une requête qui écrit (`DELETE`) ou qui ne rend rien est refusée avec le message de RIG v2, rien n'est écrit | banc |

**Contre-épreuves** (18/12/2026, journaux sous `%TEMP%\lot11-tra026\`) : le module rendant le **CSV d'avant** au
lieu du classeur → banc ROUGE, 7 échecs (CA01, CA02) ; cellules **non retypées** → ROUGE, 5 échecs ; sans la
reconnaissance de « 18.60 » et de « — » → ROUGE, 1 échec (CA02, formes de l'écran). Chaque fois, le module sain
remis → VERT.

## Le fonctionnement

- **Route** `POST /socle/greffes/{greffe}/exports/classeur` (`RoutesExports.Classeur`,
  `Serveur\Socle\Exports\ModuleExports.cs`) : corps `ListeAExporter { titre, colonnes[], lignes[][] }`, réponse
  `ClasseurExporte { fichier, contenu (octets), lignes }` ; 400 `RefusGreffe { motif }` sinon.
  `PolitiquesSocle.AgentAdmis` ; **aucun droit de plus** (la V2 n'en demande aucun) ; la route ne lit ni n'écrit la
  base du greffe, donc **pas de journal des gestes** (rien ne change). Bornes d'une feuille Excel :
  1 048 572 lignes de données, 16 384 colonnes.
- **Le classeur** est celui de l'Export Excel et des requêtes (`ClasseurExcel.Ecrire`) : un seul écrivain de
  `.xlsx` dans la V3. Le nom du fichier : le titre de la liste (`EcrivainRequetesMetier.Fichier`).
- **Le retypage** (`ModuleExports.Valeur`) part du texte **affiché** (Intl fr-FR de l'écran, « 0.00 » des lecteurs).
- **Pont** `Liste.ExporterClasseur` (`Pont\ExportListe.cs`) : appelle la route dans le greffe de la session, rend
  le fichier en base64 ou le motif (sans serveur : « RIG n'est pas branché sur le serveur d'un greffe… »).
- **Écran** : `EnteteListe` accepte `exporter={{ entetes, lignes: () => … }}` et le passe à `BarreListe`, qui montre
  « Exporter », enregistre le `.xlsx` (`exporterClasseur`, `ListeModerne.tsx`) et dit le résultat dans la barre
  (`role="status"`). Branché sur les formes génériques **Référentiel** et **État** (`FormeReferentiel.tsx`,
  `FormeEtat.tsx`) : tous les écrans générés de ces formes ont le bouton, avec les lignes affichées (recherche et
  onglet de groupe appliqués).

## Preuve sur la copie de dev (18/12/2026)

Script de travail `%TEMP%\lot11-tra026\preuve-dev.ps1` : la copie de dev (`rigv3_rep_RIGDEV_v3_20261204_110028` et
sa base commune) **clonée** en bases jetables (la copie partagée n'est jamais écrite), le serveur de la copie de
travail sur `127.0.0.1:5091`, puis le ménage (serveur arrêté par son pid, clones supprimés).

- **Liste exportée et rouverte** : « Taux de TVA » (`PROC_ARTTVA`, 9 lignes lues par son lecteur) → `Taux de
  TVA.xlsx` ; **Excel** (COM, invisible, lecture seule) l'ouvre : feuilles Resultat et Total, A1 « Taux de TVA »,
  dernière ligne 13 (entêtes ligne 3 + 9 lignes + total), 1 tableau, 1 tableau croisé ; code, taux (« 18,60 »),
  date d'application et comptes en **nombres et dates** (Double), libellé en texte. Le premier passage avait laissé
  le taux « 18.60 » en texte : c'est ce qui a fait reconnaître le décimal à point des lecteurs (CA02).
- **Requête préparée lancée** : le catalogue `commun.REQUETE` de la copie de dev est **vide** (`commun.Reprise`
  vide : les tables communes n'y ont jamais été reprises, et COMMUN_RIG n'existe qu'en production,
  `Serveur\Recopie\RepriseCommune.cs`). Une requête de preuve est posée **dans le clone** (« Affaires créées depuis
  une date ») et lancée par « Requêtes métier » avec le critère saisi « Créée depuis le = 01/12/2026 » : HTTP 200,
  **275 lignes** — le même nombre que `SELECT COUNT(*) FROM v2.AFFAIRE WHERE AFFRE_DATE_CREATION >= '20261201'` —,
  une demande `REPORT_SQL` dans la file du clone ; Excel rouvre le classeur (dernière ligne 279).

## L'écran (bureau caché, 18/12/2026)

Application construite depuis la copie de travail, réglages **copiés** (`RIGV3_ETAT`), sans serveur (démonstration),
onglet « Taux de TVA » ouvert : le bouton « Exporter » est à droite de la barre, après « Un dossier | Par lot », en
clair et en sombre. Un clic passe par le vrai pont et la barre affiche « RIG n'est pas branché sur le serveur d'un
greffe : la liste ne s'exporte pas en classeur. » Captures (copiées de `%TEMP%\lot11-tra026\` au lot 27) :
[`lot11-clair.png`](captures/lot11-clair.png), [`lot11-clair-clic-barre.png`](captures/lot11-clair-clic-barre.png),
[`lot11-sombre-clic-liste.png`](captures/lot11-sombre-clic-liste.png).

## La suite complète (18/12/2026)

`.\compiler.ps1` : 0. `.\tests.ps1 TransverseExports` : 0. `.\tests.ps1` : 1, avec 17 bancs rouges. Tous sauf un sont
**rouges à l'identique sur une copie propre du même commit** (`d6c289f6`, sans ce lot), ou disent une cause de poste :
données vivantes de RIG_DEV et sources V2 qui ont bougé (NumerotationSeries, RecopieFiches, SocleAiguillage,
SocleCourriels, SoclePreferences), moteur de recherche 127.0.0.1:9200 éteint (RechercheNationale, RechercheNationaleRoute,
VisibiliteRecherche), carnet absent du poste (SoclePassage), défauts déjà là (ParcoursComplet 28 échecs, RecopieDroits,
SocleIdentite, SocleSupervision, Validite, NomMetier, JarvitelDecisions qui ne compile pas). L'exception :
**JarvitelLivraisonCheck**, vert sur la copie propre, rouge ici parce qu'il compare `web\src\composants\ListeModerne.tsx`
à sa version du dernier commit (`Outils\Jarvitel\Verification\Preuves.cs:22`, `:66-71`) : il repasse vert quand ce
fichier, modifié par ce lot, est commité.

## Écarts et ce qui reste

- **À valider** : `PROC_LISTEEXCEL` / `PROC_PARAM_LISTEEXCEL` (listes prédéfinies Instance, Mesure, Procédure,
  Prévention, JAL/BODACC, colonnes paramétrées par greffe) restent **retirés** ; « Exporter » de la barre les
  remplace pour toute liste affichée. Les rétablir est à décider par l'utilisateur.
- **À valider** : la V2 écrit un CSV ; la V3 écrit un `.xlsx` typé (demande du lot : « un vrai fichier tableur
  lisible »).
- L'export de la **sélection** (`actionsExportCopie`, barre de sélection) reste en CSV : il n'a pas de place pour
  dire un motif. Le passer au classeur est l'extension suivante.
- Les écrans faits main (`web\src\ecrans\Ecran*.tsx`) et les formes File, Opération, Audience n'ont pas encore le
  bouton : chacun passe `exporter` à son `EnteteListe` (ou `BarreListe`) avec ses lignes affichées.
- La file des éditions reçoit la demande `REPORT_SQL` de la requête (comportement existant) ; elle n'est pas
  produite par le moteur des documents du lot 1 (`MoteurEditions`) : le classeur est rendu directement au poste.
  Un export de liste n'est pas un document du greffe (pas de modèle) : il ne passe pas par ce moteur.
- Ne se fait pas depuis ce poste : lancer `avancement_carnet.py` (absent) ; lire le vrai catalogue de requêtes
  (production seulement).
