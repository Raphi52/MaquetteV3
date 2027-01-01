<!-- fix-ok: notice ecrite en deux temps (le corps, puis les resultats de la suite complete une fois connus), pas un correctif -->
# Transverse — rapprocher, dissocier, corriger une entreprise ; administrer les agents, leurs postes, les scanners

Lot 10 du plan « Reconstruction de RIG — phase 3 » (plan `plan-78e3a1ea`, fil chef `conv-892`), 19/12/2026, repris le 20/12/2026 ; passé
sur `rcs.Personne` / `rcs.Identite` au lot 39 (22/12/2026, section « Lot 39 » ci-dessous), puis sur le code de R. VILAIN à la réunion du 23/12/2026.
Stories **TRA-015** et **TRA-016** du carnet `C:\Users\raphael.vilain\Documents\Autowin\refonte-rig\carnet\socle-transverse.json`.
Bancs : `.\tests.ps1 TransverseEntreprisesAgents` (règles et routes) et `.\tests.ps1 EcransGeneresBase` (l'écran, jeux `PROC_RCS_RAPP.*`).

> **Le carnet n'est pas sur ce poste** (décision du chef du plan : ne plus le chercher). Les critères ci-dessous sont
> **déduits des sources V2** et numérotés par ce lot : leur texte et leur numérotation sont **à recaler sur le carnet**.

## Ce qui existait, ce que fait ce lot

- La demande partait de l'écran généré « Rapprocher des acteurs » (`PROC_RAPPACTEUR`) et de l'écran « Comptes des
  agents » (`PROC_UTILISATEUR`). **Les deux sont retirés de la V3 depuis le 03/12/2026** (commit `4beff5fb`, liste `Retires` de
  `Pont\MenuAccueil.cs`) et ce lot **ne les ressuscite pas** (même décision que les lots 4 et 11). « Comptes des agents » est revenu le
  01/01/2027 (lot 26 du plan-30d57fd7), refait : `Pont\EcransGeneres\ComptesEtRoles.cs`. De plus, `PROC_RAPPACTEUR`
  rapprochait des **juges et des mandataires** (fonction V2 `RAPPACTEUR`), pas des entreprises.
- La vraie source V2 de TRA-015 est dans `PROCESSUS_ET_FONCTIONALITE` de RIG_DEV (lue en lecture seule le 19/12/2026) : trois
  processus VB6 sans fiche — **`RCS_RAPP`** « Rapprocher un dossier RCS à une entreprise », **`RCS_DISS`** « Dissociation
  d'entreprise », **`XENTREP`** « Correction d'une entreprise » — sous `D:\RigApplication\Source\VB6\Bin Ult\ULT_CMEUNIER\ULT_CMEUNIER_GENERIQ\`
  (`ULT_RAPP_VERIF.cls`, `ULT_1RAPPROCHE.cls`, `ULT_G0DISS.cls`, `ULT_DISS_VERIF.cls`, `ULT_9PRE_DISS.cls`, `ULT_9DISS.cls`) et
  `ULT_JCORRADI_RCS\ULT_XENTREP.cls`. Dans l'inventaire de couverture, ils étaient « absent », priorité P1 (1 577 et 2 856 demandes).
- **L'écran (20/12/2026)** : aucun écran de la V3 ne montrait les entreprises ; le critère demande « deux entreprises rapprochées puis
  dissociées à l'écran ». Le passage du 19/12 avait posé la question au chef (écran neuf ou preuve par le banc) ; le lot, relancé avec le
  même critère, a pris l'écran neuf : **« Rapprocher des entreprises »** (`PROC_RCS_RAPP`), écran généré de forme Opération, menu
  « Dossiers RCS ». Il réunit les trois processus en trois boutons sur les mêmes objets (les dossiers d'une entreprise), chacun avec sa
  fonction RIG v2.
- TRA-016 : la gestion des comptes (créer, modifier, désactiver, supprimer, rôles, journal des droits) est **déjà faite** par SOC-004
  et SOC-005 (`Serveur\Socle\Comptes\ServiceComptes.cs`, `ModuleComptes.cs`) : **non refaite**. Ce lot ajoute ce que « Gestion des
  utilisateurs » (`GESTUTIL`, `Outils\Exe\Processus\PROC_UTILISATEUR`) et « Gestion des scanners » (`GESTSCAN`, réservée à Amitel,
  `Outils\Exe\OutilExploit\PROC_GESTION_SCANNER`) font de plus. L'écran « Paramètres » (déclarer, activer un scanner, choisir le sien)
  n'est pas refait.

## TRA-015 — la V2

- **Rapprocher** (`RCS_RAPP`) : l'agent désigne le dossier rapproché et un dossier de l'entreprise destination. Refus de
  `ULT_RAPP_VERIF.cls`, au mot près : « Une nouvelle entreprise doit être sélectionnée. » ; « RAPPROCHEMENT IMPOSSIBLE : Les deux
  entreprises sont identiques. » ; hors agents commerciaux et EIRL (`AC`, `I1`, `I2`), le dossier rapproché doit être radié (état `5`)
  et du même genre que la destination (`A1`/`A2` = personne physique). Effet de `ULT_1RAPPROCHE.cls` : les dossiers de l'entreprise
  rapprochée, leurs procédures collectives et préventions, ses parties, ses débiteurs d'inscriptions et EDI passent sur l'entreprise
  destination ; `AVOIR_INSCRIPTION` est vidé pour les deux ; **l'entreprise rapprochée est supprimée**.
- **Dissocier** (`RCS_DISS`) : l'entreprise doit avoir au moins deux dossiers, deux non-inscrits ou un dossier et un non-inscrit
  (« DISSOCIATION IMPOSSIBLE : … ») ; le dossier désigné reçoit une **nouvelle** entreprise, avec ses procédures collectives. Les parties
  et les privilèges restent (« Attention : … ne seront pas reportées sur la nouvelle entreprise. »).
- **Corriger** (`XENTREP`) : l'identité de l'entreprise, puis l'inscription de son premier débiteur repasse à l'état VAX `0101`.

## TRA-016 — la V2

- **La liste** (`OPE_RECHERCHE_UTILISATEUR.cs`) : un agent hors Amitel ne voit pas les comptes administrateurs ; filtres Actif / Inactif
  / Tous et Amitel / Greffe / Tous (ce dernier pour Amitel seulement) ; recherche sur le compte et le prénom ; « Dernière demande ».
- **Les postes** (`OPE_EDITION_UTILISATEUR.cs`, `LinkDonnees`) : initiales, imprimantes par défaut du RCS et du judiciaire, bac de sortie,
  scanner par défaut (son numéro résolu par le nom) et profil de numérisation. Un agent hors Amitel ne touche pas une fiche Amitel.
- **Les scanners** (`OPE_SCANNER.cs`) : liste filtrée, renommer, activer ou désactiver, supprimer — refusé quand un agent l'a par défaut
  (« Le scanner à supprimer est utilisé comme scanner par défaut. »). L'outil est grisé hors Amitel.

## Le fonctionnement

- **Les règles d'entreprise** (`Serveur\Socle\Entreprises\GestesEntreprises.cs`, `LectureEntreprises.cs`, `Contrats\Socle\Entreprises.cs`) :
  routes POST `/socle/greffes/{greffe}/entreprises/{rechercher|fiche|rapprocher|dissocier|corriger}` (`ModuleEntreprises.cs`,
  `PolitiquesSocle.AgentAdmis`, `CatalogueGreffes.OuvrirBaseV3Async`, fonction par `ServiceDroits.VerifierAsync`, journal famille
  `entreprise` dans la transaction ; refus = 422 avec le motif de RIG v2, rien d'écrit). L'entreprise est une personne (`rcs.Personne`)
  montrée sous son nom courant (`rcs.Identite`), ses dossiers `rcs.Dossier` (lots 17 et 18 du plan-ed72ac5b) ; ce qui la cite est dans `v2.*` de la base V3 (une table absente compte pour zéro).
- **L'écran** « Rapprocher des entreprises » (`Pont\EcransGeneres\RapprocherEntreprises.cs`) : la liste d'ouverture montre un dossier par
  ligne, ceux des entreprises **en doublon de SIREN** (« Un seul dossier ») et ceux des entreprises **à plusieurs dossiers** (« Plusieurs
  dossiers », dissociables) ; la recherche et les critères SIREN et Numéro de gestion cherchent dans **tout** le registre (RIG v2 n'a que
  sa recherche) ; une ligne se déplie sur l'identité, les dossiers et ce qui cite l'entreprise
  (`Serveur\Socle\EcransGeneres\LecteurRapprochementEntreprises.cs`). Trois boutons (`EcrivainRapprochementEntreprises.cs`) jouent les
  règles de `GestesEntreprises.cs` **dans la transaction du geste** (aucune règle recopiée) : « Rapprocher » (numéro de gestion de
  destination saisi, avec ou sans blancs), « Dissocier » (la nouvelle entreprise prend les champs saisis de « Nouvelle identité », sinon
  l'identité de l'ancienne), « Corriger l'entreprise » (les champs saisis remplacent les siens, un champ vide garde sa valeur). L'écran
  s'ouvre avec l'une des trois fonctions (`Serveur\Socle\EcransGeneres\DroitsDesGestes.cs`) ; **chaque bouton exige la sienne**
  (« Vous n'êtes pas autorisé à exécuter le processus 'RCS_DISS'. », `EditionsEtatsV2.NonAutorise`). Un seul dossier coché à la fois.
  « Vérifier » joue les contrôles sans rien écrire (le socle annule).
- **Les agents** (`Serveur\Socle\Comptes\PostesAgents.cs`, `ScannersGreffe.cs`, `ModuleAgents.cs`, `RoutesAgents` dans
  `Contrats\Socle\Comptes.cs`) : routes POST `/socle/{greffe}/comptes/{rechercher|postes|postes/modifier}` (`GESTUTIL`) et
  `/socle/{greffe}/scanners/{rechercher|modifier|supprimer}` (`GESTSCAN` + agent d'Amitel). Un refus = 200 `{ fait: false, message }`.
  - Les **postes** sont des colonnes de la fiche `UTILISATEUR` de RIG v2, que seuls l'impression et la numérisation de RIG v2 lisent et que
    la recopie ne porte pas (REC-017 CA03) : lues et écrites dans la base V2 du greffe, comme `EcritureScannerDefaut.cs` (rangement « c »
    de `docs\reconstruction\couverture-v2\dependances-v2.md`).
  - Les **scanners** (20/12/2026) s'écrivent dans la **base V3 seule** (`v2.SCANNER`), comme l'activation de « Paramètres » depuis le
    lot 6 du plan-72560f4a : la recopie les porte dans RIG v2 (`Serveur\Recopie\ReglesParametresGreffe.cs`). Le passage du 19/12 écrivait
    les deux bases : le banc `SansV2` le refusait. Seul le nombre d'agents qui ont le scanner par défaut se lit encore dans la fiche
    `UTILISATEUR` de la base V2 (refus de la suppression) ; sans elle, zéro.
- **Migration** `Base\migrations\TRA-015_familles-journal.sql` : les familles `entreprise` et `scanner` du journal des gestes.
- **Seul changement dans SOC-004** : `ServiceComptes.CompteGerableAsync` et le texte du refus passent de `private` à `internal`, pour que
  les postes suivent la même règle Amitel ; comportement inchangé.

## Les critères (déduits, à recaler sur le carnet) et leur preuve

| CA | Ce qui est vérifié |
|---|---|
| TRA-015 CA01 | retrouver une entreprise par chaque mot (dénomination, SIREN, numéro de gestion d'un dossier) ; sa fiche dit ses dossiers, ce qui la cite et si elle est dissociable ; lecture sans fonction ; 404 absente (`TransverseEntreprisesAgentsCheck`) — à l'écran : liste d'ouverture, recherche et critères (`PROC_RCS_RAPP.attendu`, `.recherches`) |
| TRA-015 CA02 | les refus du rapprochement (destination vide ou inconnue, identiques, non radié, PP↔PM, non-inscrit, un seul dossier à l'écran), rien d'écrit ; jumeau : un agent commercial non radié se rapproche (banc du lot, `PROC_RCS_RAPP.gestes` blocs 1 à 5) |
| TRA-015 CA03 | **contrôle clé** : rapprochée puis relue par une nouvelle lecture, l'entreprise gardée a tous les dossiers, PC, préventions, parties, débiteurs, EDI ; `AVOIR_INSCRIPTION` vidé ; l'ancienne n'existe plus ; une ligne au journal avec sa fiche entière et chaque ligne reportée (banc du lot) — à l'écran : bloc 7, liste relue, journal « Rapprocher des entreprises » |
| TRA-015 CA04 | dissocier : refus d'une entreprise à un dossier ; nouvelle entreprise (identité saisie ou reprise), sa PC la suit, parties et privilèges restent avec les avertissements de RIG v2 ; rapprocher puis dissocier, relu (banc du lot ; écran : blocs 9 et 10) |
| TRA-015 CA05 | corriger : civilité et dénomination obligatoires, SIREN de RIG v2, longueurs ; jumeau accepté et relu ; état VAX `0101` ; même identité = rien d'écrit (banc du lot ; écran : blocs 12 à 14) |
| TRA-015 CA06 | 403 sans `RCS_RAPP`, `RCS_DISS`, `XENTREP` (message de RIG v2), rien d'écrit ; greffe hors catalogue 404 ; sans session refusé (banc du lot) — à l'écran : un agent qui n'a que `RCS_RAPP` ne dissocie ni ne corrige (blocs 8 et 11) |
| TRA-016 CA01 | la liste filtrée comme RIG v2 : administrateurs cachés hors Amitel, Actif/Inactif, Amitel/Greffe pour Amitel seulement, compte et prénom (pas le nom), date de la dernière demande |
| TRA-016 CA02 | les postes lus et écrits dans la fiche RIG v2 ; numéro du scanner résolu par le nom ; journal ; scanner inactif, profil d'un autre agent, valeur trop longue refusés ; une valeur vide efface |
| TRA-016 CA03 | `GESTUTIL` exigé (403) ; un agent du greffe ne lit ni ne touche les postes d'un agent d'Amitel, Amitel oui ; compte sans fiche RIG v2 : motif |
| TRA-016 CA04 | scanners : liste filtrée avec le nombre d'agents qui l'ont par défaut ; renommer et désactiver dans la base V3, journalisé, la base RIG v2 non écrite (la recopie l'y porte) ; libellé vide ou scanner inconnu refusés ; réservé à Amitel (403 même avec `GESTSCAN`) ; désactivé, il n'est plus proposé aux agents |
| TRA-016 CA05 | supprimer : refusé quand un agent l'a par défaut (message de RIG v2) ; sinon supprimé de la base V3 et journalisé ; 403 sans `GESTSCAN` |

**Contre-épreuves du 20/12/2026** (journaux `%TEMP%\lot10-run707\`) :
1. les parties **non reportées** au rapprochement (`GestesEntreprises.cs`) → `TransverseEntreprisesAgents` ROUGE, 2 échecs (TRA-015 CA03) ;
   code sain recopié, identique octet par octet → VERT ;
2. le contrôle **« chaque bouton exige sa fonction »** retiré de l'écrivain de l'écran → `EcransGeneresBase` ROUGE, 7 échecs, tous sur
   `PROC_RCS_RAPP` (bloc 8 : un agent sans `RCS_DISS` dissocie, et la suite des blocs change) ; code sain recopié → VERT.
Le 19/12, la protection des fiches Amitel retirée des postes avait rendu le banc ROUGE (TRA-016 CA03).

## Preuve à l'écran (20/12/2026)

Script de travail `%TEMP%\lot10-run707\ecran.ps1` (hors dépôt). La copie de dev (`rigv3_rep_RIGDEV_v3_20261204_110028` et sa commune)
**clonée** en bases jetables, la base V2 du catalogue du clone pointée sur une base absente (la copie V2 partagée ne peut pas être
écrite) ; le serveur et l'application **de la copie de travail**, l'application sur le bureau caché, réglages copiés (`RIGV3_ETAT`),
agent `arthur.lepley` à qui le clone donne les trois fonctions. Captures `docs\reconstruction\captures\lot10-e*.png` (les 13 `e*.png` de
`%TEMP%\lot10-run707\`, copiées au lot 27 : [e1](captures/lot10-e1.png), [e2](captures/lot10-e2-menu.png), [e4](captures/lot10-e4-coche.png),
[e5](captures/lot10-e5-consequences.png), [e6](captures/lot10-e6-confirmer.png), [e9](captures/lot10-e9-coche-dissocier.png),
[e10](captures/lot10-e10-confirmer-dissocier.png) et celles citées ci-dessous), relues :

1. Menu « Dossiers RCS » → « Rapprocher des entreprises » : 49 dossiers de la copie (21 « Un seul dossier », 28 « Plusieurs dossiers »),
   dont le vrai doublon **ELIGE** (dossier 2001 B 01278, radié) / **VINCI IMMOBILIER PROMOTION** (2011 B 00932), SIREN 339 788 309 ([`lot10-e3-ecran.png`](captures/lot10-e3-ecran.png)).
2. ELIGE coché, « Numéro de gestion de destination » = 2011B00932, Confirmer → « Rapprocher » : « Rapprochement fait : le dossier
   2001 B 01278 et son entreprise sont rapprochés de VINCI IMMOBILIER PROMOTION (2001 B 01278, 2011 B 00932) ; l'entreprise rapprochée est
   supprimée. » ; compteurs 19 / 30 ([`lot10-e7-rapproche.png`](captures/lot10-e7-rapproche.png)).
3. **Application fermée et relancée** (nouveau processus), recherche 339788309 : les deux dossiers sous VINCI IMMOBILIER PROMOTION,
   « Plusieurs dossiers » ([`lot10-e8-relu-apres-rapprochement.png`](captures/lot10-e8-relu-apres-rapprochement.png)).
4. 2001 B 01278 coché, « Nouvelle identité › Dénomination » = ELIGE, Confirmer → « Dissocier » : « Dossier 2001 B 01278 dissocié : il porte
   la nouvelle entreprise ELIGE (n° 243242). » ([`lot10-e11-dissocie.png`](captures/lot10-e11-dissocie.png)).
5. **Relancée de nouveau**, recherche 339788309 : ELIGE (2001 B 01278) et VINCI IMMOBILIER PROMOTION (2011 B 00932), deux entreprises au
   même SIREN ([`lot10-e12-relu-apres-dissociation.png`](captures/lot10-e12-relu-apres-dissociation.png)). Thème clair (porcelaine), ligne dépliée : identité (243242, PM, ELIGE, SIREN, forme AS),
   dossier, ce qui la cite ([`lot10-e13-clair-fiche.png`](captures/lot10-e13-clair-fiche.png)) ; les autres captures sont en thème sombre.
6. Journal du clone : « a supprime » 80708 puis « a cree » 243242, agent Arthur LEPLEY, écran « Rapprocher des entreprises ». La copie
   partagée est intacte (ELIGE 80708 y existe, aucune ligne `entreprise` au journal). Clones supprimés, serveur arrêté par son pid.

Le 19/12, le même doublon avait été rapproché puis dissocié par les routes sur un autre clone (mêmes identifiants, même résultat).

## La suite complète

Copie de travail du 20/12/2026 (origin/main + main `f1f92e18` fusionnés, ce lot par-dessus). `.\compiler.ps1` : **0**.
`.\tests.ps1 TransverseEntreprisesAgents` : **0**. `.\tests.ps1 EcransGeneresBase` : **0** (227 s). `.\tests.ps1 MenuGestes` : 0.
`.\tests.ps1 WebVitest` : 0 (2 134 tests ; l'icône « échange » de l'écran ajoutée dans `web\src\accueil\IconeMenu.tsx`, que
`IconeMenu.test.tsx` exige pour tout écran du menu).

`.\tests.ps1` complet (104 bancs, 4 708 s) : **1**, 14 bancs rouges, **aucun dû à ce lot** :
- dans la liste des rouges d'avant le plan ou hors lots (décisions du chef, lots 4 et 19) : NumerotationSeries, SoclePassage, SocleIdentite,
  SocleSupervision, ParcoursComplet, GedCheck, SaisieCheck, SimuEdiCheck (ne compilent plus), EcransMainBase (9), Editions ;
- rejoués sur une **copie propre de main** (`f1f92e18`, sans ce lot), rouges à l'identique : CouvertureV2 (3 écarts d'inventaire : codes,
  projets et maquettes des sources RIG v2 de ce poste absents des fichiers ; la ligne qui nommait ce lot — trois fichiers de
  `Serveur\Socle\Comptes` absents de `dependances-v2.md` — est corrigée), Actualites (« la tuile lit le dépôt partagé »), Echanges (les
  sources RigPlieuse de `D:\RigApplication` ne compilent plus : `DecoupageEnveloppe` absent), ParcoursComplet (27 échecs, **même liste
  ligne à ligne** que sur main ; la ligne de l'écran neuf y est **OK** : « PROC_RCS_RAPP … données : base (10 lignes) — geste : Confirmer
  « Rapprocher » fait, relu ») ;
- WebVitest, rouge au premier passage par ce lot (icône manquante), vert après l'ajout de l'icône.
SansV2, rouge au début du passage (les fichiers des agents absents de `dependances-v2.md`), est vert dans la suite complète.

## Écarts « à valider » et ce qui reste

- **À valider** : les procédures collectives et préventions qui citent l'entreprise rapprochée **sans** citer un de ses dossiers passent
  aussi sur la gardée (RIG v2 les laissait pointer vers l'entreprise supprimée).
- **À valider** : une valeur trop longue est **refusée** (RIG v2 la tronquait en silence).
- **À valider** : la nouvelle entreprise d'une dissociation reprend l'identité de l'ancienne quand l'agent n'en saisit pas (RIG v2 la fait
  saisir par l'ULT 9RMD) ; à l'écran, les champs saisis remplacent ceux de l'ancienne (la preuve redonne ainsi « ELIGE »).
- **À valider** : à l'écran, « Corriger l'entreprise » ne sait pas **vider** un champ (un champ laissé vide garde sa valeur) ; la route
  `/entreprises/corriger` le sait.
- **À valider** : un libellé de scanner vide est refusé avec son motif (RIG v2 ignorait la ligne sans le dire).
- **Écart de forme** : RIG v2 lance chaque processus sur un dossier, sans liste ; la V3 ouvre sur les doublons de SIREN et les entreprises
  à plusieurs dossiers. Les jeux de l'écran partagent la base de banc de tous les écrans générés : deux entreprises d'autres jeux
  (X2 DU BANC, MENTION DU BANC, deux dossiers chacune) sont dans `PROC_RCS_RAPP.attendu` ; un jeu qui ajoute un doublon ou un second
  dossier à une entreprise l'y ajoute (de même, le compte `banc.l10.rapp` est dans `PROC_GESTDROITSEXP.attendu`).
- **Non repris** (refusé avec son motif, à faire dans RIG v2) : le rapprochement d'un **non-inscrit** (cas « NI » de `RCS_RAPP`). **Non
  repris** : la renumérotation des débiteurs Docapost, la réindexation des mots directeurs ; l'export XML des comptes et le renommage
  d'un compte réservé à Amitel ; la suppression d'un agent avec transfert de ses demandes (SOC-004 CA04 a retenu la désactivation).
- **Risque en coexistence (greffe en recopie V2 ↔ V3)** : la recopie ne porte ni les personnes et leurs noms (`rcs.*`, lot 10 du
  plan-ed72ac5b), ni `v2.PROCEDURE_COLLECTIVE`, `v2.PREVENTION`, `v2.PARTIE`, `v2.DEBITEUR_END`, `v2.AVOIR_INSCRIPTION`, `v2.EDI_*`. Un
  rapprochement fait dans la V3 d'un greffe qui travaille encore dans RIG v2 n'y serait donc pas fait : tant que le greffe n'a pas
  basculé, ces trois gestes sont à faire dans RIG v2 ; la V3 ne le refuse pas encore — décision à prendre (refus en coexistence, ou
  règles de recopie pour ces tables).
- **À valider** (modèle cible, lots 17 et 18 du plan-ed72ac5b) : un nom ne se modifie ni ne s'efface plus. Rapprocher garde les noms de
  l'entreprise rapprochée comme **anciens noms** de la gardée (son ancien numéro y mène, au lieu d'un 404) ; Corriger **ajoute** un nom :
  les dossiers visent le nouveau, les procédures, parties et inscriptions déjà écrites gardent celui de leur date (RIG v2 les renommait).
  Une civilité ou une forme juridique hors de sa liste est refusée avec son motif.
- **TRA-016 n'a pas d'écran** : la liste des agents, leurs postes et les scanners sont prouvés par le banc (chaque relecture est une
  nouvelle requête au serveur) ; « Comptes des agents » restait alors retiré (il est revenu le 01/01/2027). Le critère du lot ne porte l'écran que sur les entreprises.
- **Mesure du carnet** : `avancement_carnet.py` n'est pas sur ce poste (carnet absent) ; chaque CA est cité « TRA-015 CAxx » /
  « TRA-016 CAxx » par `tests\TransverseEntreprisesAgentsCheck\Program.cs` et, pour TRA-015, par `tests\EcransGeneresBaseCheck\Jeux\PROC_RCS_RAPP.gestes`.

## Lot 39 (22/12/2026) — l'entreprise est une personne (RCS-004)

**Réunion avec `origin/main` (23/12/2026) : le code décrit dans cette section est remplacé.** R. VILAIN a fait le même passage dans sa
fusion `32943132` (lots 17 et 18 du plan-ed72ac5b), sur le registre au modèle cible : les dossiers sont dans `rcs.Dossier` (`IdIdentite`,
RCS-005), que le code du lot 39 ne lisait pas (il lisait `rec.DossierRcs`). La réunion garde donc sa version : `PersonnesRcs.ReunirAsync`,
`DetacherAsync`, `CorrigerAsync` (sur la connexion et la transaction du geste), `LectureEntreprises.Nommee` et `Contient`, le SIREN montré
étant celui que l'identité courante déclare (`SirenDeclare`). `ReunirAsync(GesteEnCours…)`, `SeparerAsync`, `ChangerPersonneAsync`,
`LectureEntreprises.Courantes` et `DossierDe` du lot 39 n'existent plus. Les écarts « à valider » ci-dessous restent ceux de la V3 ; les
preuves sont celles du lot 39 sur son propre code ; celles de la réunion sont dans le message de son commit.

**Pourquoi.** Objection du juge final : TRA-015 comptée faite, sa ligne de banc rouge (`EcransGeneresBaseCheck`, 4 échecs `PROC_RCS_RAPP` :
« total = 10 lignes attendues (6) », blocs 7 et 10). Cause : RCS-004 (`d3fe8fcf`, R. VILAIN) remplace `rec.Entreprise` par `rcs.Personne` +
`rcs.Identite` (`Base\migrations\RCS-004_personnes.sql:1-6`, numéros de `rec.Entreprise` gardés dans `Identite.Id`) et a passé les jeux des
autres écrans sur `rcs.Identite` ; le rapprochement lisait encore `rec.Entreprise` : X2 DU BANC et MENTION DU BANC n'y étaient plus.

**Ce qui change** (modèle : `modele-v3\personnes.md` §§ 3 et 7) :
- **Lire** (`LectureEntreprises.cs`, `LecteurRapprochementEntreprises.cs`) : une entreprise est une **personne**, lue sous son **identité
  courante** (`EstCourante = 1`, fragment `LectureEntreprises.Courantes`) ; son SIREN est `rcs.Personne.Siren`, à défaut le SIREN écrit
  (`Identite.SirenDeclare`, faux ou porté par une autre personne) ; ses dossiers et ce qui la cite se comptent **par la personne**, toutes
  ses identités (`PersonnesRcs.MemePersonne`). L'identifiant d'une entreprise est celui de son identité courante ; la fiche d'un nom passé
  est celle de sa personne. Les trois fichiers ne nomment plus `rec.Entreprise`.
- **Écrire** : `GestesEntreprises.cs` n'écrit plus `rcs.*` ; trois écritures ajoutées à `Serveur\Socle\EcransGeneres\PersonnesRcs.cs`, seul
  à écrire ces deux tables, dans la transaction du geste (celle de l'écran, ou celle de `ModuleEntreprises.JouerAsync`, où le journal des
  gestes est écrit) : **Rapprocher** → `ReunirAsync` (les identités de la rapprochée deviennent des noms passés de la gardée, qui prend son
  SIREN si elle n'en a pas ; la personne rapprochée est supprimée) ; **Dissocier** → `SeparerAsync` (une autre personne, de même nature,
  identité reprise de l'ancienne avec l'adresse, SIREN seulement s'il est valide et libre) ; **Corriger** → `ChangerPersonneAsync` (un nom
  de plus, courant, daté du jour, que **tous** les dossiers de la personne visent ; un SIREN changé devient celui de la personne s'il est
  valide et libre). Les reports de RIG v2 (dossiers, procédures collectives, préventions, parties, débiteurs, EDI, `AVOIR_INSCRIPTION`) sont
  inchangés, vers l'identité courante de la gardée. `GestesEntreprises` prend le geste en cours (`GesteEnCours`) : un « Vérifier » s'arrête
  à la première écriture de `PersonnesRcs`.
- **Routes** (`ModuleEntreprises.cs`) : le geste est daté à l'heure du greffe (`HorlogeGreffe`, 409 sans elle), le nom ajouté porte ce jour.
- **Refus nouveau** (V3 seule : FK de RCS-004) : une civilité ou une forme juridique hors des listes du greffe (`ref.Civilite`,
  `ref.FormeJuridique`) — « La civilité « ZZ » n'est pas dans la liste des civilités : rien n'est enregistré. » ; jumeau accepté : THETA (PM, SA).

**Écarts « à valider » (règle 6)** :
- **Le doublon.** RIG v2 (et la V3 jusqu'ici) : deux fiches `ENTREPRISE` au même SIREN. Depuis RCS-004 : deux **personnes** au même SIREN
  (celui de la personne ou celui qui est écrit). L'import réunit déjà les fiches de même SIREN valide **et** de même nom ou de même
  naissance : elles ne sont plus des doublons mais une personne, à plusieurs dossiers si elles en avaient (« Plusieurs dossiers »,
  dissociable). Restent en doublon les noms différents sous un même SIREN et les SIREN faux : les « SIREN à regarder » de l'import. Mesuré
  sur la même copie de RIG_DEV : liste d'ouverture **49 → 43** lignes, « Un seul dossier » 21 → 9, « Plusieurs dossiers » 28 → 34 ; le vrai
  doublon ELIGE / VINCI IMMOBILIER PROMOTION (SIREN 339 788 309, deux personnes) y reste.
- **Rapprocher** : RIG v2 supprime la fiche rapprochée ; la V3 supprime sa personne mais **garde ses noms** comme noms passés de la gardée,
  comme l'import le fait d'une fiche réunie. La route `/fiche` sur le numéro d'un nom passé rend la gardée (RIG v2 : introuvable).
- **Dissocier** : la nouvelle entreprise est toujours une **autre personne**, même sous le même SIREN valide et le même nom (l'import, lui,
  les réunirait) ; le SIREN reste à la personne quittée et n'est qu'écrit sur la nouvelle : à regarder par le greffe.
- **Corriger** : une identité ne se modifie plus. La correction ajoute un nom courant ; l'ancien reste, et ce qui le visait (un acte, une
  dette) garde le nom de sa date. RIG v2 écrasait la fiche.
- `FicheSommaire` et `EtatInfo` de `ENTREPRISE` ne sont pas repris par RCS-004 : le banc vérifiait que la dissociation recopiait
  `FicheSommaire`, il vérifie l'adresse et le complément de dénomination recopiés.

**Preuves** (copie du lot, `main` `eb8c663e` fusionné ; bancs sur un SQL privé, même image, port 14339) :
- `.\compiler.ps1` : **0**.
- `.\tests.ps1 EcransGeneresBaseCheck` : **0** (241 s) — « PROC_RCS_RAPP : total = 10 lignes attendues (10) », les lignes de
  `PROC_RCS_RAPP.attendu` dans l'ordre, recherches 1 à 8 et gestes 1 à 14 verts (contrôles des blocs 7, 10 et 13 passés sur `rcs.*`, sans
  en retirer un). **Contre-épreuve** : l'ancienne lecture de `rec.Entreprise` remise dans `LecteurRapprochementEntreprises.cs` → **ROUGE**,
  code 1, 19 échecs, **tous** `PROC_RCS_RAPP` (« total = 10 lignes attendues (0) ») ; le code du lot remis, identique octet pour octet.
- `.\tests.ps1 TransverseEntreprisesAgentsCheck` : **0** (58 contrôles ; jeu passé sur `rcs.*`).
- `LecturesV2Check` : identique avant et après le lot — 7 échecs, déjà sur `main`, 2 427 lectures v2, 48 dynamiques.
- **Captures** (bureau caché, `verifier-copie.ps1 -Compte adminsenez -Theme clair|sombre`, agent qui a `RCS_RAPP`, `RCS_DISS`, `XENTREP`) sur
  un jeu neuf : `RIGV3_SQL` = le SQL privé, `RIGV3_DONNEES_DEV` = un fichier à lui (copie de RIG_DEV en lecture seule, 1 238 s ; 11 560
  personnes, 11 574 identités, 10 647 dossiers). Onglet « Rapprocher des entreprises » ouvert par les préférences de l'agent, 43 lignes :
  [clair](captures/lot39-rapprochement-clair.png), [sombre](captures/lot39-rapprochement-sombre.png). La copie de dev partagée n'est pas
  réimportée (lot 42).

**Ce qui reste (hors de ce lot)** :
- Lisent encore `rec.Entreprise`, que le transfert de `donnees-dev` remplit encore : `PlisArrivee`, `RegistreChronologique`,
  `CourriersDuDossier`, `EtiquettesDuGreffe`, `ExtracteursCourriers`, `ExtracteursEdition`, `CourriersRevenus` (les 7 du plan), et aussi
  `LecteurInjonctionsComptesAnnuels`, `LecteurInjonctionsBeneficiaires`, la recopie (`Serveur\Recopie\FichesV3.cs`, `HistoriqueAffaires.cs`).
  Un rapprochement, une dissociation ou une correction faits dans la V3 n'y paraissent pas tant qu'ils ne lisent pas `rcs.*`.
- **Coexistence** : la recopie vers RIG v2 porte `rec.Entreprise`, pas `rcs.*` : ces trois gestes faits dans la V3 n'atteignent plus du
  tout RIG v2 (avant : la fiche, sans ce qui la cite). La décision du paragraphe « Risque en coexistence » ci-dessus reste à prendre.
- Les jeux `Jeux\Apres\PROC_DBE_INJ.sql` et `PROC_DCA_INJ.sql` écrivent encore `rec.Entreprise` ; le commentaire de `IdentiteEntreprise`
  (`Contrats\Socle\Entreprises.cs`) parle encore des « colonnes de rec.Entreprise ».
- Hors de la liste prévue du lot : `Serveur\Socle\Entreprises\ModuleEntreprises.cs` (le geste en cours, l'heure du greffe),
  `Serveur\Socle\EcransGeneres\EcrivainRapprochementEntreprises.cs` (trois appels), `docs\reconstruction\captures\lot39-*.png`.

## Fichiers touchés hors de la liste prévue du lot

`Pont\EcransGeneres\RapprocherEntreprises.cs` (descripteur, trouvé par réflexion), `Pont\MenuAccueil.cs` (une entrée dans « Dossiers RCS »),
`Serveur\Socle\EcransGeneres\LecteurRapprochementEntreprises.cs`, `EcrivainRapprochementEntreprises.cs`, `DroitsDesGestes.cs` (une entrée),
`tests\EcransGeneresBaseCheck\Jeux\PROC_RCS_RAPP.{sql,attendu,recherches,gestes}`, `PROC_GESTDROITSEXP.attendu` (une ligne),
`tests\MenuGestesCheck\Program.cs` (code attesté sans fiche), `web\src\accueil\IconeMenu.tsx` (l'icône de l'écran), `docs\reconstruction\couverture-v2\dependances-v2.md` (trois lignes) et
`ecrans.md` (trois lignes).
