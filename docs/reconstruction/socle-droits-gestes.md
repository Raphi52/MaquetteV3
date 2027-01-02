<!-- fix-ok: notice ecrite en deux temps (le fonctionnement, puis les preuves de la suite complete) ; aucun correctif apres un banc rouge -->
# Socle — le droit RIG v2 de chaque écran sur les gestes et les lots

Lot 20 du plan « Reconstruction de RIG — phase 3 : socle commun des métiers et documents » (plan-78e3a1ea, 20/12/2026).

## Le besoin

La route commune des gestes des écrans générés (`POST RoutesEcransGeneres.Gestes`) et celle des lots (`POST RoutesEcransGeneres.Lots`),
dans `Serveur\Socle\EcransGeneres\ModuleEcransGeneres.cs`, n'exigeaient que l'agent admis du greffe. Mesuré au lot 7 : « Libérer une
affaire » (`PROC_LIBAFFAIRE`) s'y jouait sans la fonction `LIBAFFAIRE`. `EcrivainEcran.cs` gardait ce droit « à décider avec le référent
Socle ». Règles du plan appliquées : (2) le droit est une fonction V2 vérifiée par `ServiceDroits.VerifierAsync` ; (6) coder comme la V2.

## La règle de RIG v2

- Un écran ne s'ouvre que depuis une entrée du menu (`dbo.PROCESSUS_ET_FONCTIONALITE`). L'accueil n'exécute l'entrée que si l'agent a
  la fonction de son code : `D:\RigApplication\Source\RIG\EXE\Accueil\RigClientAccueil\Formulaires\FormRigClientAccueil.cs:1925`
  (`ALaFonctionnalite(codeProcessus)`), sinon « Vous n'êtes pas autorisé à exécuter le processus '<code>'. » (`:1947`). L'ancien accueil
  fait de même : `RIG\DLL\Processus\PROC_ACCUEIL\FORM_ACCUEIL.cs:1619` et `:1630`.
- Les outils d'Expresso (`Rig_Factu_Expresso.exe`, lancés avec `frm=<code>`) contrôlent en plus leur propre menu
  (`VB6\Exe\Rig\RIG_Factu_Expresso\ModGeneral.bas:237`, table `EXPRESSO_DROITS`). La reprise des droits a déjà mis ces menus dans
  `soc.Droit` (origine « comptabilite », `Serveur\Socle\Comptes\RepriseDroits.cs`).
- Sans l'écran, aucun de ses gestes. La V3 exige donc ce droit avant de jouer un geste ou un lot.

## Ce que fait la V3

- **Table** : `Serveur\Socle\EcransGeneres\DroitsDesGestes.cs` donne à chaque écrivain (`IEcrivainEcran`) sa fonction V2 et sa source
  (chemin:ligne sous `D:\RigApplication\Source`, ou « menu » quand seule la ligne du menu de RIG_DEV fait foi). Trois écrans n'ont pas
  de fonction au menu V2 : ils sont rangés dans `DroitsDesGestes.SansFonctionV2` avec leur raison.
- **Routes** : après l'identification de l'agent, `ModuleEcransGeneres.NonAutoriseAsync` vérifie chaque fonction de l'écran par
  `ServiceDroits.VerifierAsync`. Une seule suffit. Sinon : **403**, corps `{ motif }` = le refus de RIG v2 au mot près (la première
  fonction est nommée). L'écrivain n'est pas joué : rien d'écrit, rien au journal. « Vérifier » est refusé de même (la V2 n'ouvre pas
  l'écran). Un lot est refusé en entier, avant toute ligne.
- **Écrivain sans droit décidé** (absent des deux listes) : refusé (403, « Aucun droit RIG v2 n'est décidé pour l'écran … »). Le banc
  le nomme. Brancher un écrivain inclut donc son droit (`EcrivainEcran.cs`, mode d'emploi, point 9).
- **Pont** : `Pont\EcranGenere.cs` affiche le motif d'un 403 (« Rien n'est enregistré : Vous n'êtes pas autorisé … ») au lieu de
  « Vous n'avez pas accès aux données du greffe », comme le font déjà `Pont\LectureEcranMain.cs` et `Pont\AnalyseDca.cs`.

### Comment la fonction d'un écran est trouvée

- **DLL** : l'entrée du menu dont `PROCF_DLL` = `<procédure>.dll`. Source citée : la ligne où la DLL pose ce code
  (`MetierCodeProcessus = "X"`), ou « menu » quand la DLL ne le pose pas, ou en pose un autre (`PROC_ACTREJ` pose `DEMANDE`).
- **Outil d'Expresso** : la clé de `frmLeft.frm` qui ouvre la fenêtre (`Case "X"`, ou `AjouterMenu(…, "X")` quand une clé emprunte le
  droit d'une autre : `PROC_PCLENCAISS` → `PCETAT`, `frmLeft.frm:1255`).
- **Processus VB6** (formalités) : son code au menu (« menu ») : `PROC_IMMAT` → `B1_C` (ou `B1_T`, `D1`, `D1_T`), `PROC_IMMATPP` → `A1_C` (ou `A1_T`, `I1`), `PROC_IMMATAC` → `IAC`, `PROC_IMMATSEC` → `B2`.
- **Plusieurs entrées ouvrent la même DLL** (un mode : `DCA` et `DCADEMAT`) : l'une ou l'autre suffit, comme en V2. Exceptions : les
  entrées que la V3 porte comme un écran à part (`EPENATTENTE`, `MPCS`, `MODCREA`, `RNSURVDEMAT`) et les anciens processus (code en `_`).

## Les critères (déduits, à recaler sur le carnet) et leur preuve

Le carnet n'est pas sur ce poste. Les critères sont numérotés par le lot sous l'identifiant local `DROITS-GESTES` (sans doute à ranger
sous SOC-002, la vérification d'un droit). `SOC-020` n'est pas pris : il désigne déjà une autre story (`numerotation-series.md`).

| CA | Ce qui est vérifié | Contrôle |
|---|---|---|
| CA01 | chaque écrivain trouvé par le serveur a sa fonction citée, ou sa raison d'en être sans ; aucune entrée sans écrivain ; `PROC_LIBAFFAIRE` → `LIBAFFAIRE` | banc |
| CA02 | chaque ligne V2 citée existe et porte le code entre guillemets ; la règle de l'accueil (`:1925`, `:1947`) est là | banc (sources V2 du poste) |
| CA03 | chaque fonction est au menu de RIG v2 (RIG_DEV, lecture seule) : absente, elle serait refusée à tous | banc (RIG_DEV) |
| CA04 | une fonction de l'écran suffit ; sans elle, le refus nomme la première ; écran sans fonction V2 : agent admis ; écrivain non décidé : refusé | banc |
| CA05 | sans `LIBAFFAIRE`, « Libérer une affaire » par la route : 403 et le motif V2, affaire toujours tenue, rien au journal ; « Vérifier » aussi ; l'écran (pont) affiche ce motif ; avec la fonction, le même geste passe | banc, serveur réel, base jetable |
| CA06 | même chose pour un lot : refusé en entier sans la fonction ; avec, chaque ligne est jouée et tracée | banc |

## Les écrans sans fonction V2 (rien d'inventé)

| Écran | Pourquoi |
|---|---|
| `PROC_BODACCGESTION` | Expresso, clé `BODACC` (`frmLeft.frm:953` et `:1320`) : droit du seul menu d'Expresso ; `BODACC` n'est pas au menu de RIG v2 |
| `PROC_EDI_MOF` | `MOF`, `ROF` | menu V2 (RIG_DEV) |
| `PROC_INS_M` | `INS_M` | menu |
| `PROC_MOF` | `MOF` | menu V2 (RIG_DEV) |
| `PROC_MOULINETTEPC` | Expresso, clé `MOULINETTEPC` (`frmLeft.frm:977`) : ni au menu de RIG v2, ni au menu d'Expresso (aucun `AjouterMenu`) |
| `PROC_RADIATION` | `RA1`, `RB1`, `RB2`, `RD1`, `RADAC` | menu V2 (RIG_DEV) |
| `PROC_RADINS` | `RAD_INS` | `RIG\DLL\Processus\Inscriptions\PROC_RADINS\PROC_RADINS.Designer.cs:119` |
| `PROC_REN` | `REN` | `RIG\DLL\Processus\Inscriptions\PROC_REN\PROC_REN.Designer.cs:121` |
| `PROC_ROF` | `ROF`, `RY` | menu V2 (RIG_DEV) |
| `PROC_ROLE` | `GESTROLE` | `Outils\Exe\Processus\PROC_ROLE\PROC_ROLE.Designer.cs:85` |
| `PROC_UTILISATEUR` | `GESTUTIL` | `Outils\Exe\Processus\PROC_UTILISATEUR\PROC_UTILISATEUR.Designer.cs:71` |
| `PROC_VERIFBASE` | Expresso, clé `VERIFBASE` (`frmLeft.frm:633`) : ni au menu de RIG v2, ni au menu d'Expresso |

La route n'exige pour eux que l'agent admis, comme avant ce lot.

## Écarts code ↔ métier « à valider » (codés comme la V2)

- **Le mode de l'entrée n'est pas repris.** En V2, une entrée ouvre la DLL dans un mode (`DCADEMAT`, `MJUD_TRIDIG`, `MODIPR`, `RETCAB`,
  `MJUDS`…). La V3 accepte toute entrée qui ouvre l'écran, sans restreindre les gestes au mode. Restreindre par geste reste à décider.
- **Expresso** : la V3 juge la fonction par `soc.Droit` (rôle, ancien système, menu d'Expresso). Expresso ne regardait que son menu
  (`EXPRESSO_DROITS`). Un rôle qui porte la fonction suffit donc en V3, comme à l'accueil de RIG v2 (`ALaFonctionnalite`).
- **`PROC_DEST_REDA`** : RIG v2 l'ouvre aussi depuis l'impression légale et le retour d'audience sans vérifier de droit
  (`RigAutomate.GetFormProcessus("DEST_REDA", …)`, `OPE_IMPLEG.cs:249`, `OPE_LIST_EVE_PRO_EN_ATTENTE.cs:919`). La V3 exige `DEST_REDA`.
- **`PROC_IMMAT`** porte la création `B1_C` seule (descripteur) : les autres variantes B1 (`B1_A`, `B1_L`, `B1_T`…) ne sont pas acceptées.
- **Non retenus** : `INJDCA` pour `PROC_DCA_INJ` (son entrée
  ouvre `PROC_SDCA.dll`, pas cet écran) ; `PARAMJUD` pour `PROC_PARAM` (l'écran V3 est l'outil d'Expresso `PARAM`, « Paramètres globaux »).
- **Défense en profondeur gardée** : `EcrivainChequesEmis`, `EcrivainJournalCaisse`, `EcrivainDatesTravail` vérifiaient déjà la fonction
  de leur écran. La route refuse maintenant avant eux ; leur contrôle reste pour les autres chemins qui les jouent.
- **Hors de ce lot** : la lecture (`GET` lignes et fiche) n'exige toujours que l'agent admis (réserve de `LecteurEcran.cs`). Le menu de
  l'accueil (TRA-019) envoie des codes `PROC_…` absents de `soc.Fonction` et ne grise donc personne (`transverse-accueil.md`) : cette
  table donne la correspondance écran → fonction qui lui manque.

## Les bancs adaptés (le droit donné dans LEUR base jetable, la route jamais desserrée)

- `tests\EcransGeneresBaseCheck` : le rôle `BANC` reçoit la première fonction de chaque écran après les jeux (`DroitsDesEcrans`), avant
  la garde dont se sert `ParcoursCompletCheck` ; la base du greffe 5902 reçoit `FIGER_EXP`. Les blocs qui attendent le refus « sans la
  fonction de l'écran » (`banc.l4.sansdroit` : `EDCHQEMIS`, `JCAISSE`, `GESTDATE`) l'attendent désormais en 403 (refus de la route).
  `Jeux\Apres\PROC_PCCHANGEPYEUR.sql` donne à `banc.l4.sansdroit` le menu d'Expresso `PAYEURCHANGE` sans `EXPCOMPTA`, comme un agent de
  RIG v2 qui ouvre l'écran par ce menu (bloc 4 : « sans le droit EXPCOMPTA »).
- `tests\TransverseReglagesCheck` : l'écran « Dates de travail » sans `GESTDATE` est refusé par la route (403, même motif).
- `tests\TransverseExportsCheck` : l'agent du banc reçoit `LISTES` (lancer une requête préparée, `PROC_REQUETES.Designer.cs:57`).

## Ce qui ne se fait pas depuis ce poste

- Vérifier sur la base d'un vrai greffe que chaque agent garde l'accès qu'il avait en V2 : les droits repris (`soc.Droit`) sont ceux de
  RIG_DEV ; la comparaison V2 ↔ V3 agent par agent est celle de la reprise (`RecopieDroitsCheck`).

## Preuves (20/12/2026, copie du lot partie d'origin/main + main fusionnée, d52b23cf)

- `.\compiler.ps1` : code 0 (application, serveur, écrans React).
- `.\tests.ps1 -Filtre SocleDroitsGestes` : vert, code 0 — 143 écrivains, 140 avec leur fonction, 3 sans ; les 125 lignes V2 citées
  vérifiées dans `D:\RigApplication\Source` ; les fonctions toutes au menu de RIG_DEV (878 entrées) ; sans `LIBAFFAIRE`, 403
  « Vous n'êtes pas autorisé à exécuter le processus 'LIBAFFAIRE'. », affaire toujours tenue, journal 0 → 0 ; avec, 200 et journal +1.
  Ce banc a attrapé une citation fausse en cours de lot (le message de l'accueil est à `:1947`, pas `:1946` comme l'écrivait le lot 7).
- **Contre-épreuve** : les deux appels `NonAutoriseAsync` retirés de la route → `ROUGE SocleDroitsGestesCheck, 6 echec(s), code 1`
  (l'agent sans `LIBAFFAIRE` libère l'affaire, le lot passe, le pont ne montre aucun refus) ; remis → vert.
- Bancs qui jouent des gestes par la route, avant (même commit, sans ce lot) → après : `EcransGeneresBaseCheck` vert → vert (après
  le droit donné au rôle `BANC`) ; `TransverseReglagesCheck`, `TransverseExportsCheck`, `TransverseAffairesCheck`,
  `AnalyseDcaJarvitelCheck` vert → vert ; `ParcoursCompletCheck` 27 échecs → les 27 mêmes ; `CommandesWebCheck` 1 échec → le même.
- `.\tests.ps1` complet : 102 bancs, 14 rouges, tous rouges sans ce lot : `NumerotationSeriesCheck`, `SoclePassageCheck`,
  `SocleIdentiteCheck`, `SocleSupervisionCheck`, `ParcoursCompletCheck` (liste du lot 19) ; `GedCheck`, `SaisieCheck`, `SimuEdiCheck`,
  `EcransMainBaseCheck` (9 échecs, les mêmes), `EditionsCheck` (liste du lot 4) ; `CommandesWebCheck` (le même échec) ;
  `ActualitesCheck` (dépôt partagé), `CouvertureV2Check` et `EchangesCheck` (sources V2 de `D:\RigApplication` modifiées : codes
  `PROC_` nouveaux, `RigPlieuse\MetierRig\Importation.cs` ne compile plus) — ces trois-là rejoués rouges à l'identique sur une copie
  propre du même commit.

## La table complète (140 écrans, source V2 sous `D:\RigApplication\Source`)

| Écran | Fonction(s) — la première nomme le refus | Source |
|---|---|---|
| `PROC_ACTREJ` | `ACTREJ` | menu V2 (RIG_DEV) |
| `PROC_ACTREJ_CMD_WEB` | `ACTREJ_CMDWEB` | menu V2 (RIG_DEV) |
| `PROC_ARTCAT` | `ARTCAT` | `RIG\DLL\Processus\PROC_ARTCAT\PROC_ARTCAT.Designer.cs:42` |
| `PROC_ARTEDITTARIF` | `ARTEDITTARIF` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:726` |
| `PROC_ARTGESTION2` | `ARTGESTION2` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:717` |
| `PROC_ARTGROUPE` | `ARTGROUPE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:712` |
| `PROC_ARTICLE` | `ARTICLE` | `RIG\DLL\Processus\PROC_ARTICLE\PROC_ARTICLE.Designer.cs:60` |
| `PROC_ARTTVA` | `ARTTVA` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:722` |
| `PROC_BATEAU` | `CNAV`, `XNAV` | `RIG\DLL\Processus\Inscriptions\PROC_BATEAU\PROC_BATEAU\PROC_BATEAU.cs:82` |
| `PROC_BE` | `CDIBE` | `RIG\DLL\Processus\PROC_BE\FORM_BE.cs:44` |
| `PROC_CENTRAVOC` | `CENTRAVOC` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:948` |
| `PROC_CHM` | `CHJCM` | `RIG\DLL\Processus\PROC_CHM\PROC_CHJCM\PROC_CHJCM.Designer.cs:88` |
| `PROC_CINS` | `CINS` | `RIG\DLL\Processus\Inscriptions\PROC_CINS\PROC_CINS.Designer.cs:112` |
| `PROC_CJRECT` | `CJRECT` | menu V2 (RIG_DEV) |
| `PROC_CLIBALANCE` | `CLIBALANCE`, `CLIBALANCEW` | menu V2 (RIG_DEV) |
| `PROC_CLIDIVERS` | `CLIDIVERS` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:684` |
| `PROC_CLIDIVSTATS` | `CLIDIVERS` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:684` |
| `PROC_CLIETIQUETTE` | `CLIETIQUETTE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:691` |
| `PROC_CLIEVOLSOLDE` | `CLIEVOLSOLDEW` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1006` |
| `PROC_CLILISTE` | `CLILISTE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:678` |
| `PROC_CLIPROVI` | `CLIPROVI` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:578` |
| `PROC_CLOTJOURNAUX` | `CLOTJOURNAUX` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1114` |
| `PROC_COMPO` | `COMPO`, `COMPOM` | `RIG\DLL\Processus\PROC_COMPO\PROC_COMPO\PROC_COMPO.Designer.cs:54` |
| `PROC_COMPTAFOURN` | `COMPTA_FOURN` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1094` |
| `PROC_COMPTA_ECRITURES` | `COMPTA_ECRITURES` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1084` |
| `PROC_COMPTA_EDIT` | `COMPTA_EDIT` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1109` |
| `PROC_COMPTA_EXERCICE` | `COMPTA_EXERCICE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1079` |
| `PROC_COMPTA_IMPORT` | `COMPTA_IMPORT` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1129` |
| `PROC_COMPTA_JOURNAUX` | `COMPTA_JOURNAUX` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1074` |
| `PROC_COMPTA_LCFOURN` | `LCFOURNISSEUR` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1099` |
| `PROC_COMPTA_MODELES` | `COMPTA_MODELE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1124` |
| `PROC_COMPTA_PIECES` | `COMPTA_ECRITURES` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1084` |
| `PROC_COMPTA_RECHERCHE` | `RECHECRITURE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1119` |
| `PROC_CPTEMANDATAIRE` | `CPTEMANDATAIRE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:806` |
| `PROC_CPTPLAN` | `CPTPLAN` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1069` |
| `PROC_CREANCECTRL` | `INTCREANCE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:962` |
| `PROC_CREANCEPC` | `INTCREANCE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:962` |
| `PROC_CREANCESCLI` | `RELFACIMP` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1319` |
| `PROC_CREANCESREEDIT` | `INTCREANCE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:962` |
| `PROC_DAS` | `DAS` | `RIG\DLL\Processus\PROC_DAS\PROC_DAS.Designer.cs:121` |
| `PROC_DASBEN` | `DASBEN`, `DASBENDEMAT` | `RIG\DLL\Processus\PROC_DASBEN\PROC_DASBEN.Designer.cs:108` |
| `PROC_DBEN_ALERT` | `DBEN_ALERT` | menu V2 (RIG_DEV) |
| `PROC_DBE_INJ` | `IDBE` | `RIG\DLL\Processus\SURVEILLANCES\PROC_SRBE\PROC_SRBE\PROC_DBE_INJ\PROC_IDBE.Designer.cs:81` |
| `PROC_DBE_RELANCE` | `RDBE` | `RIG\DLL\Processus\SURVEILLANCES\PROC_SRBE\PROC_SRBE\PROC_DBE_RELANCE\PROC_RDBE.Designer.cs:58` |
| `PROC_DCA` | `DCA`, `DCADEMAT` | `RIG\DLL\Processus\PROC_DCA\PROC_DCA.designer.cs:110` |
| `PROC_DCA_INJ` | `IDCA` | `RIG\DLL\Processus\SURVEILLANCES\PROC_SDCA\PROC_DCA_INJ\PROC_INJDCA.Designer.cs:85` |
| `PROC_DCA_RELANCE` | `RDCA` | `RIG\DLL\Processus\SURVEILLANCES\PROC_SDCA\PROC_DCA_RELANCE\PROC_RDCA.Designer.cs:58` |
| `PROC_DEP` | `DEPPC`, `DEPPR` | `RIG\DLL\Processus\PROC_DEP\PROC_DEPPC\PROC_DEPPC.Designer.cs:151` |
| `PROC_DEPPCM` | `DEPPCM` | `RIG\DLL\Processus\PROC_DEPPCM\PROC_DEPPCM.Designer.cs:58` |
| `PROC_DEST_REDA` | `DEST_REDA` | menu V2 (RIG_DEV) |
| `PROC_EDCHQEMIS` | `EDCHQEMIS`, `VCHEQEMI` | `RIG\DLL\Processus\PROC_EDCHQEMIS\PROC_EDCHQEMIS.Designer.cs:43` |
| `PROC_EDIFIBEN` | `EDIFIBEN` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:943` |
| `PROC_EDNOTIF` | `EDNOTIF` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:764` |
| `PROC_EDT_DIFF` | `EDT_DIFF` | `RIG\DLL\Processus\PROC_EDT_DIFF\PROC_EDT_DIFF.Designer.cs:52` |
| `PROC_ENCPERDUS` | `ENCPERDUS` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:779` |
| `PROC_EPENATTENTE` | `RETAUD`, `EPENATTENTE` | `RIG\DLL\Processus\PROC_RETAUD\Processus\PROC_RETAUD.Designer.cs:46` |
| `PROC_ETATAFFAIRE` | `GESTCOMM` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:548` |
| `PROC_ETAT_RAPPROCHEMENT` | `ETAT_RAPPROCHEMENT` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1104` |
| `PROC_EXPERTBALANCE` | `EXPERTBALANCE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1049` |
| `PROC_EXPERTCOMPTES` | `EXPERTCOMPTES` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1038` |
| `PROC_EXPERTECRITURES` | `EXPERTCOMPTES` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1038` |
| `PROC_EXPERTERB` | `EXPERTERB` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1044` |
| `PROC_EXPERTTRANSFERT` | `EXPERTTRANSFERT` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1060` |
| `PROC_FACTPCMASSE` | `FACTPCMASSE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:841` |
| `PROC_FACTPCMASSEACTE` | `FACTPCMASSEACTE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:846` |
| `PROC_FIGER_EXP` | `FIGER_EXP` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:735` |
| `PROC_FIMP` | `FIMP` | `RIG\DLL\Processus\PROC_FIMP\PROC_FIMP.Designer.cs:53` |
| `PROC_FNIG` | `FNIG` | `RIG\DLL\Processus\PROC_FNIG\PROC_FNIG.Designer.cs:67` |
| `PROC_GCLIENT` | `GCLIENT` | menu V2 (RIG_DEV) |
| `PROC_GCOM` | `GCOM` | `RIG\DLL\Processus\PROC_GCOM\PROC_GCOM.Designer.cs:60` |
| `PROC_GCONV` | `GCONV` | `RIG\DLL\Processus\PROC_GCONV\PROC_GCONV\PROC_GCONV.Designer.cs:47` |
| `PROC_GESTBANQ` | `GBANQUE`, `GESTBANQ` | menu V2 (RIG_DEV) |
| `PROC_GESTBANQEXP` | `GESTBANQEXP` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1054` |
| `PROC_GESTDATE` | `GESTDATE` | `RIG\DLL\Processus\PROC_GESTDATE\PROC_GESTDATE.Designer.cs:46` |
| `PROC_GESTDROITSEXP` | `GESTDROITSEXP` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:648` |
| `PROC_GESTMODEPAIEMENT` | `GPAIEMENT`, `GESTMODEPAIEMENT` | `RIG\DLL\Processus\PROC_GESTMODEPAIEMENT\PROC_GESTMODEPAIEMENT.Designer.cs:66` |
| `PROC_GESTTIERSPAYEURS` | `GPAYEUR` | `RIG\DLL\Processus\PROC_GESTTIERSPAYEURS\PROC_GESTTIERSPAYEURS.Designer.cs:54` |
| `PROC_IMMAT` | `B1_C`, `B1_T`, `D1`, `D1_T` | menu V2 (RIG_DEV) |
| `PROC_IMMATAC` | `IAC` | menu V2 (RIG_DEV) |
| `PROC_IMMATPP` | `A1_C`, `A1_T`, `I1` | menu V2 (RIG_DEV) |
| `PROC_IMMATSEC` | `B2` | menu V2 (RIG_DEV) |
| `PROC_IMPLEG` | `IMPLEG` | `RIG\DLL\Processus\PROC_IMPLEG\PROC_IMPLEG\Processus\PROC_IMPLEG.Designer.cs:59` |
| `PROC_INTEGCREANCE` | `INTCREA`, `ADDCREA`, `INTCREA_EXE` | `RIG\DLL\Processus\PROC_INTEGCREANCE\INTCREA\PROC_INTEGCREANCE.Designer.cs:56` |
| `PROC_IPE` | `IPE`, `IPE_TRIDIG` | `RIG\DLL\Processus\PROC_IPE\PROC_IPE.Designer.cs:188` |
| `PROC_IPSUIVI` | `IPSUIVI` | `RIG\DLL\Processus\PROC_IPSUIVI\PROC_IPSUIVI.Designer.cs:54` |
| `PROC_JCAISSE` | `JCAISSE` | `RIG\DLL\Processus\PROC_JCAISSE\PROC_JCAISSE\PROC_JCAISSE.Designer.cs:53` |
| `PROC_JTVA` | `JTVA` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:905` |
| `PROC_JVENTE` | `JVENTE` | `RIG\DLL\Processus\PROC_JVENTE\PROC_JVENTE\PROC_JVENTE.Designer.cs:52` |
| `PROC_LCCLTCPTE` | `LCCLTCPTE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:775` |
| `PROC_LCGROUPEES` | `LCGROUPEES` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:759` |
| `PROC_LIBAFFAIRE` | `LIBAFFAIRE` | `RIG\DLL\Processus\PROC_LIBAFFAIRE\PROC_LIBAFFAIRE.Designer.cs:44` |
| `PROC_LISTE_DELIBERES` | `LSTDELIB` | menu V2 (RIG_DEV) |
| `PROC_MB1` | `MB1`, `MD1` | menu V2 (RIG_DEV) |
| `PROC_MDIL` | `MDIL` | `RIG\DLL\Processus\SURVEILLANCES\PROC_MDIL\PROC_MDIL\PROC_MDIL.Designer.cs:62` |
| `PROC_MESIN` | `MESIN` | `RIG\DLL\Processus\PROC_MESIN\PROC_MESIN\Processus\PROC_MESIN.Designer.cs:196` |
| `PROC_MJUD` | `MJUD`, `MJUD_TRIDIG`, `MODIPR` | `RIG\DLL\Processus\PROC_MJUD\Processus\PROC_MJUD.Designer.cs:321` |
| `PROC_MMA` | `MMA` | `RIG\DLL\Processus\Inscriptions\PROC_MMA\PROC_MMA.Designer.cs:162` |
| `PROC_MODCREANCE` | `MODCREA` | `RIG\DLL\Processus\PROC_INTEGCREANCE\MODCREA\PROC_MODCREANCE.Designer.cs:108` |
| `PROC_MPC` | `MPC`, `MODPR`, `MPR` | `RIG\DLL\Processus\PROC_MPC\PROC_MPC.Designer.cs:511` |
| `PROC_MPCS` | `MPCS` | `RIG\DLL\Processus\PROC_RETAUD\PROC_MPCS\PROC_MPCS.Designer.cs:266` |
| `PROC_NONUTIL` | `NONUTIL` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:925` |
| `PROC_NPC` | `NPC`, `NPR` | `RIG\DLL\Processus\PROC_NPC\PROC_NPC.Designer.cs:221` |
| `PROC_ORDOSIGN` | `ORDOSIGN`, `ORDOSIGN_EXE` | `RIG\DLL\Processus\PROC_ORDOSIGN\PROC_ORDOSIGN.Designer.cs:135` |
| `PROC_PARAM` | `PARAM` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:604` |
| `PROC_PARAMEXPRESSO` | `PARAMEXPRESSO` | menu V2 (RIG_DEV) |
| `PROC_PASSAGE_COMPTA` | `PASSAGE_COMPTA` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1089` |
| `PROC_PAYEURAFFECT` | `PAYEURAFFECT` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:791` |
| `PROC_PCCHANGEPYEUR` | `PAYEURCHANGE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:801` |
| `PROC_PCENCAISS` | `PCENCAISS` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:826` |
| `PROC_PCETAT` | `PCETAT` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:831` |
| `PROC_PCLENCAISS` | `PCETAT` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1255` |
| `PROC_PCORDTRESOR` | `PCORDTRESOR` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:816` |
| `PROC_PCREPART` | `PCREPART` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:811` |
| `PROC_PCTPG` | `PCORDTRESOR` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:1250` |
| `PROC_PREAUD` | `PREAUD`, `PREAUDPC`, `PRECAB` | `RIG\DLL\Processus\PROC_PREAUD\PREAUD\PROC_PREAUD.Designer.cs:45` |
| `PROC_RECAPPCPYEUR` | `CPTEMANDATAIRE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:806` |
| `PROC_RECHENC` | `RECHENC` | `RIG\DLL\Processus\PROC_RECHENC\PROC_RECHENC.Designer.cs:53` |
| `PROC_RECHERCHE_INSCRIPTIONS` | `RECH_INS`, `VINS` | `RIG\DLL\Processus\Inscriptions\PROC_RECHERCHE_INSCRIPTIONS\PROC_RECHERCHE_INSCRIPTIONS.Designer.cs:61` |
| `PROC_REDA_MASSE` | `REDA_MASSE` | `RIG\DLL\Processus\PROC_REDA_MASSE\PROC_REDA_MASSE.Designer.cs:47` |
| `PROC_REGENLIGNE` | `REGENLIGNE` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:638` |
| `PROC_REJET` | `REJET` | `RIG\DLL\Processus\PROC_REJET\PROC_REJET.Designer.cs:42` |
| `PROC_REJETS_BILANS` | `VDCAREJ` | `RIG\DLL\Processus\PROC_REJETS_BILANS\PROC_REJETS_BILANS.designer.cs:55` |
| `PROC_RELCLI` | `RELCLI` | `RIG\DLL\Processus\PROC_RELCLI\PROC_RELCLI.Designer.cs:70` |
| `PROC_RELCPTEPC` | `RELCPTEPC`, `GPC`, `GPR` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:796` |
| `PROC_RELVEBOD` | `RELVEBOD` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:929` |
| `PROC_REMBANQ` | `REMBANQ` | `RIG\DLL\Processus\PROC_REMBANQ\PROC_REMBANQ.Designer.cs:43` |
| `PROC_REPRIPM` | `REPRIPM`, `REPRIPM2`, `REPRIPP` | menu V2 (RIG_DEV) |
| `PROC_REQUETES` | `LISTES` | `RIG\DLL\Processus\PROC_REQUETES\PROC_REQUETES.Designer.cs:57` |
| `PROC_RETAUD` | `RETAUD`, `MJUDS`, `RETCAB` | `RIG\DLL\Processus\PROC_RETAUD\Processus\PROC_RETAUD.Designer.cs:46` |
| `PROC_RETOURLRAR` | `RETOURLRAR`, `POSTE_STATUTS`, `RNDBE`, `RNDCA`, `RNSURV`, `SUIVI_LRAR_DEMAT` | `RIG\DLL\Processus\PROC_RETOURLRAR\PROC_RETOURLRAR.Designer.cs:109` |
| `PROC_RNSURVDEMAT` | `RNSURVDEMAT` | `RIG\DLL\Processus\PROC_RETOURLRAR\Resources\Constantes.cs:17` |
| `PROC_SDEMATJUD` | `SDEMATJUD` | `RIG\DLL\Processus\PROC_SDEMATJUD\PROC_SDEMATJUD.Designer.cs:78` |
| `PROC_SIGNJUD` | `SIGNJUD` | `RIG\DLL\Processus\PROC_SIGNJUD\PROC_SIGNJUD.Designer.cs:78` |
| `PROC_SRBE_RAPPEL` | `SRBE` | `RIG\DLL\Processus\PROC_SRBE_RAPPEL\PROC_SRBE\PROC_SRBE_RAPPEL.Designer.cs:58` |
| `PROC_STATINTERNES` | `STATINTERNES` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:967` |
| `PROC_STATS` | `STAT_EXP` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:643` |
| `PROC_SUIVIENCAISS` | `SUIVIENCAISS` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:972` |
| `PROC_SURV` | `SURV` | `RIG\DLL\Processus\SURVEILLANCES\PROC_SURV\PROC_SURV.Designer.cs:55` |
| `PROC_SURVIP` | `SURVIP` | `RIG\DLL\Processus\PROC_SURVIP\PROC_SURVIP.Designer.cs:75` |
| `PROC_TRANSDOC` | `TRANSDOC`, `DCOFFRE`, `DCOFFRE_GED`, `DOC_TRIDIG`, `DOC_TRIDIG_GED` | `RIG\DLL\Processus\PROC_TRANSDOC\PROC_TRANSDOC\PROC_TRANSDOC.Designer.cs:53` |
| `PROC_TROPPERCU` | `TROPPERCU` | `VB6\Exe\Rig\RIG_Factu_Expresso\frmLeft.frm:754` |
| `PROC_XACTION` | `XACTION` | menu V2 (RIG_DEV) |
| `PROC_XAFF` | `XAFF`, `XAFFPR` (une affaire de prévention, `PROC_XAFF.cs:48`) | `RIG\DLL\Processus\PROC_XAFF\PROC_XAFF.Designer.cs:269` |
| `PROC_XEX` | `XEX` | `RIG\DLL\Processus\PROC_XEX\PROC_XEX.Designer.cs:56` |
| `PROC_XINS` | `XINS` | `RIG\DLL\Processus\Inscriptions\PROC_XINS\PROC_XINS.Designer.cs:95` |
| `PROC_RSERP` | `XINS` (RSERP n'est pas au menu de RIG v2) | `RIG\DLL\Processus\Inscriptions\PROC_RSERP\PROC_RSERP.Designer.cs:43` |
| `PROC_XXINS` | `XXINS` | `RIG\DLL\Processus\Inscriptions\PROC_XXINS\PROC_XXINS.Designer.cs:68` |
| `PROC_XXAFF` | `XXAFF`, `XXAFFPR`, `XXPC`, `XXPRV`, `XXMESURE`, `XXSURV`, `XXSDCA` (le geste exige ensuite le sien) | `RIG\DLL\Processus\PROC_XXAFF\PROC_XXAFF.Designer.cs:102` |
| `PROC_BORENV` | `BORENV`, `TRANSBOD`, `BORCOR`, `XXBORENV` (le geste exige ensuite le sien) | `RIG\DLL\Processus\BODACC\PROC_BORENV\PROC_BORENV.Designer.cs:36` |
| `PROC_XLIENPC` | `XLIENPC`, `XLIENPR`, `CSDA`, `XXEXE`, `XNUMERO`, `XPARAPH` (le geste exige ensuite le sien) | `RIG\DLL\Processus\PROC_XLIEN\PROC_XLIENPC\PROC_XLIENPC.Designer.cs:70` |
| `PROC_TRA_INS` | `TRA_INS` | menu V2 (RIG_DEV) |
| `PROC_RENTP` | `RENTP` | menu V2 (RIG_DEV) |
