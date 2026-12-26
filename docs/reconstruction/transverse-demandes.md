# Socle transverse — le traitement d'une demande (TRA-001, TRA-002, TRA-021)

Lot 2 du plan « Reconstruction de RIG — phase 3 : socle commun des métiers et documents » (plan-78e3a1ea, 18/12/2026).

- **TRA-001** — retrouver une demande et corriger ses informations (« Modifier » de RIG v2 : processus `MDEMANDE`).
- **TRA-002** — voir l'historique de traitement d'une demande (« Rapport » : `RAP_DEM`) et contrôler l'activité d'un agent (`CTRLACT`).
- **TRA-021** — interrompre une demande et la reprendre là où on l'a laissée (bouton « Interrompre » du moteur, menu « Traiter »).

Le carnet `R\carnet\socle-transverse.json` n'est pas sur ce poste (décision du chef du plan) : les critères ci-dessous sont
**déduits des sources V2 et numérotés par le lot — à recaler sur le carnet**. Chacun est un contrôle du banc
`tests\TransverseDemandesCheck` qui cite « TRA-xxx CAyy ».

## Ce qui est livré

| Couche | Fichier |
|---|---|
| Contrat | `Contrats\Socle\Demandes.cs` (`RoutesSocleDemandes`, fiche, correction, rapport, activité, interruption, reprise) |
| Base | `Base\migrations\TRA-021_interruptions.sql` : `tra.Interruption`, la saisie gardée d'une demande interrompue |
| Serveur | `Serveur\Socle\Demandes\ModuleDemandes.cs` (routes, droits, transaction, journal), `LectureDemande.cs`, `GestesDemande.cs` |
| Point d'entrée lots 6 et 7 | `Serveur\Socle\Demandes\DemandesDuGreffe.cs` : `CreerAsync`, `RattacherAffaireAsync` |
| Pont | `Pont\EcranDemandesBase.cs` : `EcranDemandes.Fiche`, `.Corriger`, `.Historique`, `.Activite`, `.Interrompre`, `.Reprendre` |
| Écran | `web\src\ecrans\EcranDemandes.tsx` (menu de la ligne, bouton « Activité des agents »), `demandes\TraitementDemande.tsx` (panneaux) |
| Saisie guidée | `web\src\plan\Etapes.tsx` : bouton « Interrompre » au pied des étapes |
| Bancs | `tests\TransverseDemandesCheck` (37 contrôles), `web\src\ecrans\demandes\TraitementDemande.test.tsx` |

Routes (toutes `POST`, `{greffe}`, `PolitiquesSocle.AgentAdmis`, base V3 du greffe par `CatalogueGreffes.OuvrirBaseV3Async`) :

| Route | Fonction V2 exigée | Écrit |
|---|---|---|
| `/socle/greffes/{greffe}/demandes/fiche` | aucune (comme la liste) ; la fiche dit si l'agent a `MDEMANDE` | non |
| `/socle/greffes/{greffe}/demandes/corriger` | `MDEMANDE` | `rcs.Demande`, `v2.LIGNE_RAPP_GENE`, journal |
| `/socle/greffes/{greffe}/demandes/liasses` | aucune | non : la liasse XML de la demande, montrée dans « Corriger la demande » |
| `/socle/greffes/{greffe}/demandes/historique` | `RAP_DEM` | non |
| `/socle/greffes/{greffe}/demandes/activite` | `CTRLACT` | non |
| `/socle/greffes/{greffe}/demandes/interrompre` | le traitement de la demande (`DMND_CODE_PROSS`) | `tra.Interruption`, `rcs.Demande`, `v2.LIGNE_RAPP_GENE`, `v2.AFFAIRE`, journal |
| `/socle/greffes/{greffe}/demandes/reprendre` | le traitement de la demande ; `MDEMANDE` pour une demande arrivée | `rcs.Demande`, `v2.LIGNE_RAPP_GENE`, `v2.AFFAIRE`, journal |

Un droit manquant : 403 « Vous n'êtes pas autorisé à exécuter le processus 'X'. » (message de RIG v2,
`FormRigClientAccueil.cs:1946`). Un refus métier : 422 avec le message de RIG v2, rien d'écrit (une transaction par geste ; le
journal des gestes, famille « demande », est écrit dans la même transaction).

## Les critères (déduits des sources V2 — à recaler sur le carnet)

Sources V2 lues : `D:\RigApplication\Source` et, en lecture seule sur `SQL-DEV\DEV / RIG_DEV`, la définition des processus
(`MODELE_PROCESSUS`, `ADAPTATEUR_ETAPE`, `ADAPTATEUR_OPERATION`, `ADAPTATEUR_ULT`) : `MDEMANDE` = étapes `E_DEM`, `M_DMND`
(opération `M_DMD`) ; `RAP_DEM` = `E_DEM`, `RAP_DEM` (opération `AFF_RAPP`) ; `CTRLACT` = `PARCTRL`, `ACTIVITE`.

### TRA-001 — retrouver une demande et corriger ses informations

| CA | Critère | Source V2 |
|---|---|---|
| CA01 | Une demande se retrouve par son numéro, son numéro de dossier ou un mot de son nom ; corrigée, par ses nouvelles informations | `MetierProcDemande.cs` (recherche déjà en place, `LectureDemandes.cs`) |
| CA02 | La fiche montre nom, libellés, dossier, liaison, traitement, état, agent, les états permis et si le traitement se change ; un agent sans `MDEMANDE` la lit sans pouvoir la corriger | `M_DMD` (`ADAPTATEUR_ULT`), `ULT_CTRETADMD.cls` |
| CA03 | La correction (nom, libellé complet, libellé écran, dossier affecté, n° de liaison) est écrite, relue après rechargement, avec `DMND_DATE_MODIFICATION`, une ligne close au rapport général à l'état de la demande, et le journal des gestes | `M_DMD` (ULT `4AJT` à `5ID_UTLST` sur `LIGNE_RAPP_GENE`), déclencheur `T_DEMANDE_VALIDATION` |
| CA04 | L'état ne passe que par les chemins de RIG v2 : A → Q ; Q → T, X ; I → Q, T, X ; R → V ; tout autre état est figé ; avec un encaissement à elle seule ou une formalité dématérialisée, ni T ni X (I → Q seulement) ; une validation pose la date de validation | `ULT_CTRETADMD.cls` (`SQLEtatDemande`, cas « M » ; `ExisteEncaissement`, `ExisteDemat`) |
| CA05 | Le traitement ne se change que pour une demande arrivée ou qualifiée, vers un traitement connu | `ULT_CTRETADMD.ChangementFocus` (`booLectureSeule`) |
| CA06 | Une correction partie d'une version périmée (corrigée depuis par un autre, ou par RIG v2) est refusée, rien n'est écrit ; rouverte, elle passe | `ULT_CTRMDMODIF.cs` (fiche 2274) |
| CA07 | Sans la fonction `MDEMANDE`, la correction est refusée | `FormRigClientAccueil.cs:1925-1946` |
| CA08 | Une demande en cours se corrige, avec l'avertissement « indiquée en cours par l'utilisateur … » ; les longueurs de RIG v2 (255, 70, 35, 14, 14) | `ULT_CTRMDMODIF.cs`, `ADPUL_TAILLE_MAXI` de `M_DMD` |

Complété le 23/12/2026 (lot 2 du plan-30d57fd7) : l'évènement attendu de l'étape `1DMDATT` (type, date de réception, suites, motifs), l'agent de la
demande et la date d'arrivée de l'action au registre se corrigent dans « Modifier la demande » (`Serveur\Socle\Demandes\EvenementsAttendusV2.cs`). La
comparaison avec de vrais passages de RIG v2 : `RigV3.Repetition rejouer-correction` (résultats dans `couverture-v2\ecrans.md`). La correction d'une formalité
(`XACTION`) a son écran : `PROC_XACTION`, « Correction d'une formalité ».

### TRA-002 — l'historique de traitement d'une demande, l'activité d'un agent

| CA | Critère | Source V2 |
|---|---|---|
| CA01 | Le rapport général d'une demande : ses lignes dans l'ordre (numéro, date, état en sortie, début, fin, poste, agent) | `AFF_RAPP` (`LIGNE_RAPP_GENE`) |
| CA02 | Chaque geste de la V3 sur la demande y est (correction, reprise, interruption) ; une session encore ouverte n'a pas d'état de sortie | `LigneRappGene.cs:53-92` |
| CA03 | Sans `RAP_DEM`, le rapport est refusé ; une demande absente : 404 | — |
| CA04 | L'activité : période obligatoire et dans l'ordre ; sessions par agent puis heure de début ; filtres agent (comparé par nom et prénom : deux fiches d'une même personne comptent ensemble), traitement, état, service de l'agent, dossier | `ULT_NBACTIVITE.cls`, `ULT_CTRLACT.cls` (`ConstruireRequete`) |
| CA05 | Au-delà de 600 sessions, le nombre seul et aucune ligne ; 600, toutes listées | `ULT_NBACTIVITE.cls` (`NB > 600` cache le bouton) |
| CA06 | Sans `CTRLACT`, l'activité est refusée | — |

### TRA-021 — interrompre une demande et la reprendre là où on l'a laissée

| CA | Critère | Source V2 |
|---|---|---|
| CA01 | Interrompue : état I, plus en cours, la session close à « I », l'affaire déverrouillée, l'étape et la saisie gardées, au journal | `Processus.Interrompre` / `InterrompreGenerer` (`Processus.moteur.cs:1447-1492`), `Demande.Cloturer` (`Demande.cs:749-789`) |
| CA02 | Refus : une demande pas en cours, en cours chez un autre agent, une saisie illisible ; rien n'est écrit ; l'agent qui l'a en cours l'interrompt | idem |
| CA03 | « Traiter » : en cours au nom de l'agent, une nouvelle session ouverte, l'affaire verrouillée, l'étape et la saisie gardées rendues — y compris à un autre agent sur un autre poste ; la demande reste « I » jusqu'à sa sortie | `_ReprendreProcessus` (`FormRigClientAccueil.Accueil.cs:216-249`), `_ChargementInterrompu` (`Processus.moteur.cs:1050-1110`) |
| CA04 | Refus de RIG v2 au mot près : « … déjà en cours d'exécution par l'utilisateur … », « Cette demande ne peut pas être traitée. », « … l'affaire N est verrouillée par … » ; une demande arrivée se qualifie d'abord (« Modifier la demande ») | `_ReprendreProcessus`, `Demande.IsExecutable`, `Affaire.VerrouillageAffaire` (`Affaire.cs:230-257`) |
| CA05 | Une demande inhibée est reprise sans sa saisie | `modeReprise = !DMND_INHIBEE` |
| CA06 | Sans le droit du traitement de la demande, ni reprise ni interruption ; une arrivée demande `MDEMANDE` | `FormRigClientAccueil.cs:1925-1946` |
| CA07 | Deux agents qui reprennent la même demande au même instant : un seul la prend | le `SqlLock` « DMND{greffe}_{id} » de RIG v2 ; ici `UPDLOCK` sur la ligne |

## Le point d'entrée des lots 6 (arrivées) et 7 (affaires)

`Serveur\Socle\Demandes\DemandesDuGreffe.cs`, appelé **dans le geste de l'appelant** (`GesteEnCours` : sa transaction, ses
traces au journal) :

- `CreerAsync(geste, codeProcessus, etat, nom, dossier, ct)` → `(DemandeDuGreffe? Demande, string? Refus)` : le chemin commun du
  socle (`CreationV2.CreerDemandeAvecArriveeAsync` : numéro DMD, affaire neuve, arrivée AUT, catégorie, agent, ligne du rapport
  général), puis `DMND_NOM` et `DMND_NUM_INDICATIF`. « Q » laisse la demande ouverte (session ouverte, affaire verrouillée) ;
- `RattacherAffaireAsync(geste, numeroDemande, idAffaire, ct)` → `(TraceGeste? Trace, string? Refus)` : `Demande.ChangementAffaire`
  (`Demande.cs:2013-2019`) — l'ancienne affaire déverrouillée, la nouvelle verrouillée si la demande est en cours, refus si elle est
  verrouillée par un autre agent. La trace s'ajoute à celles du geste.

La demande créée ou rattachée se retrouve aussitôt dans l'écran Demandes (recherche, fiche, rapport, reprise) : contrôlé par le banc.
Décision notée au plan (plan_de_lots, « noter »).

## Écarts code ↔ métier — à valider

1. **La saisie gardée n'est pas dans `DMND_INTERROMPU`.** RIG v2 y écrit le XML de son moteur ; la V3 garde SA saisie dans
   `tra.Interruption` (JSON envoyé par l'écran). Écrire la saisie V3 dans `DMND_INTERROMPU` ferait tomber la reprise dans RIG v2
   (`XDocument.Load` sans garde) si le greffe y revenait. Une demande interrompue dans RIG v2 et reprise dans la V3 n'en relit donc
   pas la saisie V2.
2. **Version d'une demande.** RIG v2 compare `DMND_DATE_MODIFICATION` (écrite par son déclencheur) ; la base V3 n'a pas ce
   déclencheur et tous ses écrivains ne datent pas leur geste : l'empreinte compare aussi les valeurs montrées par la fiche. Les gestes
   de ce lot écrivent `DMND_DATE_MODIFICATION` comme le déclencheur.
3. **Ce que « Modifier » ne reprend pas.** `M_DMD` montre aussi l'action RCS, le passage CFE, le dossier RCS ou l'inscription
   rattachés et la case « Demande en cours » : non repris (la case a son propre geste, « Supprimer l'état en cours »).
4. **Activité, numéro de dossier.** RIG v2 cherche aussi les numéros « compatibles » (`RecupererListeNumerosCompatibles`) : la V3
   compare le numéro exact.
5. **Interrompre depuis la saisie guidée.** Le bouton envoie la demande saisie (étape Demande), l'étape courante et les champs des
   étapes **dépliées** ; la saisie complète reste aussi gardée sur le poste (`accueil.json`). La reprise montre l'étape et la saisie
   gardées dans l'écran Demandes et ouvre le dossier ; elle ne réinjecte pas la saisie dans les étapes (fichiers du plan de travail
   tenus par d'autres travaux, `Pont\PlanTravail*.cs`). La saisie guidée ne s'affiche aujourd'hui que pour les dossiers de
   démonstration (`Pont\PlanTravailVue.cs:515`).
6. **Catégorie au changement de traitement.** Même règle que `CreationV2.NumeroCategorieV2Async` (privée dans un fichier tenu par
   d'autres lots) : à réunir quand `Serveur\Socle\EcransGeneres\CreationV2.cs` sera libre.

## Ce qui ne se fait pas depuis ce poste

- `python -I R\controles\avancement_carnet.py --fichier socle-transverse.json --reste` : le carnet `R` n'est pas sur ce poste ; les
  CAxx ci-dessus sont à recaler sur le carnet, puis la mesure à rejouer.
- Aucune écriture sur SQL-DEV ni PROD : RIG_DEV n'a été lu qu'en lecture seule (`sqlcmd -K ReadOnly`).

## Preuves (18/12/2026, copie run-ae5b0b400ae9-1, commit de départ d0f45599)

- `.\compiler.ps1` → 0 (C# de l'application et du serveur, TypeScript strict).
- `.\tests.ps1 TransverseDemandes` → 0 : 37 contrôles verts sur une base jetable (toutes les migrations jouées).
- Contre-épreuves rouges, fichier restauré à l'identique ensuite : contrôle de version retiré de `GestesDemande.CorrigerAsync` →
  `TRA-001 CA06` rouge (2 échecs, code 1) ; contrôle des états permis retiré → `TRA-001 CA04` rouge (2 échecs, code 1).
- `.\tests.ps1 Vitest` → 0 (1 697 tests web, dont `demandes\TraitementDemande.test.tsx`).
- `.\tests.ps1` → 1 : 13 bancs rouges, **tous rouges aussi sur une copie propre du même commit, mêmes échecs** (JarvitelDecisions,
  NomMetier, NumerotationSeries, ParcoursComplet — 27 échecs des deux côtés —, RecopieDroits, RecopieFiches, SocleAiguillage,
  SocleCourriels, SocleIdentite, SoclePassage, SoclePreferences, SocleSupervision, Validite) : déjà rouges avant le plan (décision du
  chef, lot 19). Trois rouges venus de ce lot (PlanTravailCheck, SaisieCheck, WebVitest : le fichier des panneaux posé dans
  `web\src\ecrans\` passait pour un écran) sont corrigés et verts.
- Écran Demandes sur la copie de dev (`verifier-copie.ps1`, bureau caché, agent `adminjouguet`, base `rigv3_rep_RIGDEV_v3`) :
  D2632000017 corrigée (libellé écran « GUICHET LOT2 CORRIGE ») par « Modifier la demande » → « La demande D2632000017 est corrigée. » ;
  la base relue : `DMND_LIBELLE_ECRAN` écrit, `DMND_DATE_MODIFICATION` posée, ligne 1 du rapport général (Q, `PCLEPLEYW11/adminjouguet`),
  journal « a modifie » ; application ET serveur relancés, la fiche rouverte relit « GUICHET LOT2 CORRIGE » ; « Rapport de la demande »
  montre la session.

## Captures sur les données de dev au modèle neuf (lot 31, 22/12/2026)

`.\verifier-copie.ps1 -Compte adminjouguet` : application et serveur de la copie du lot 31 (`main` f7d285ab, lot 30 compris) sur la base
de dev `rigv3_rep_RIGDEV_v3_20261204_110028` **après l'import du modèle neuf** (40 tables `ref` remplies, `phase-3-bilan.md` § 0), bureau
caché, réglages copiés (`RIGV3_ETAT`), agent de test `adminjouguet` (pas `ADMINSINTES`, l'agent de l'utilisateur). Les gestes portent sur
D2635600002, créée le même jour par le pli A2635600002 (`transverse-arrivees.md`). Chaque image relue :

| Capture | Ce qu'elle montre |
| --- | --- |
| [lot02-1-retrouver](captures/lot02-1-retrouver.png) | « D2635600002 » dans « Aller à une demande… » : « 1 affichée(s) sur 9752 », LOT56D GRILLE CONSEIL, Qualifiée, Dépôt de comptes annuels, dossier 2026B00914 |
| [lot02-2-menu-ligne](captures/lot02-2-menu-ligne.png) | menu de la ligne : Ouvrir le dossier, Déplier, Modifier la demande, Rapport de la demande, Traiter ; « Supprimer l'état en cours » grisé (aucun état en cours) |
| [lot02-3-corriger](captures/lot02-3-corriger.png) | « Modifier la demande » : n° 2026B00914, SIREN 988562005, nom, libellés, dossier, liaison, traitement, état |
| [lot02-4-corrigee](captures/lot02-4-corrigee.png) | nom changé en « parcours lot 31 GRILLE CONSEIL » → « La demande D2635600002 est corrigée. », la ligne relue porte le nouveau nom |
| [lot02-5-historique](captures/lot02-5-historique.png) | « Rapport général · 2 session(s) · Qualifiée » : création par le pli (04:41, `RIG v3/adminjouguet`), correction (04:45, `PCLEPLEYW11/adminjouguet`) |
| [lot02-6-activite](captures/lot02-6-activite.png) | « Activité des agents » du 22/12/2026 : 3 sessions (D2635600001 ARRIVEE validée ; D2635600002 DCA créée puis corrigée, dossier 2026B00914) |

Base relue en lecture seule : `DMND_DATE_MODIFICATION` de D2635600002 à 04:50, journal des gestes 31491 « a modifie {nom: "parcours lot 31
GRILLE CONSEIL"} ». Observé, non tranché ici : la session de création par le pli reste « en cours », sans fin, dans le rapport (à comparer
au rapport de RIG v2 d'une demande née d'un pli).

## Au modèle neuf (lot 33, 22/12/2026)

`TRA-021_interruptions.sql` est jouée, donc figée : `Base\migrations\TRA-900_regles-modele.sql` passe `tra.Interruption.NumeroDemande`
(`varchar(11)`) et `Agent` (`varchar(35)`) en `nvarchar` (`docs\reconstruction\modele-v3\regles.md`, R1), lignes en place gardées. Le code
suit : dans `GestesDemande.InterrompreAsync`, `@numero` et `@agent`, qui ne visent que `tra.Interruption`, passent en `NVarChar` ;
`@maintenant` reste `DateTime`, il écrit aussi `rcs.Demande`. La clé `tra.Interruption.IdDemande` (le numéro de la demande dans RIG v2, sans
clé étrangère possible tant qu'elle est en `v2`) est inscrite avec sa raison dans `Refonte.ClesSansIdentite` de `tests\ModeleV3Check`.
Preuves : `.\tests.ps1 ModeleV3Check` vert ; `.\tests.ps1 TransverseDemandesCheck` vert.

## La trace d'un passage et « Corriger » (lot 4 du plan-9ec7f16d, 23/12/2026)

- **« Modifier » (MDEMANDE) laisse sa demande**, comme RIG v2 : validée, nommée du numéro de la demande corrigée, liée à elle (`DMND_ID_AUTRE`), avec
  son affaire, son arrivée et sa ligne au rapport général. Une demande du registre reçoit aussi son dossier (par le numéro affecté), son action RCS
  (numéro d'arrivée, état 2) et, si elle a un numéro de liaison, son passage CFE.
- **« Corriger la demande » (XDEMANDE)** : le même panneau, avec les numéros, le poste, les cases et la reprise sans saisie, et les états que la correction
  seule rouvre. Règles et sources : en tête de `Serveur\Socle\Demandes\CorrectionDemandeV2.cs`. L'ancienne valeur est au journal des gestes.
- La ligne du rapport d'une correction porte le **numéro 1**, comme RIG v2 (`1NU61`, défaut 1), et non plus le suivant.
- Reste : saisir l'évènement attendu (étape 1DMDATT), l'agent de la demande et la date d'arrivée RCS dans « Modifier ».
