# Socle transverse — les affaires (TRA-006, TRA-007, TRA-008)

Lot 7 du plan « Reconstruction de RIG — phase 3 : socle commun des métiers et documents » (plan-78e3a1ea, 18/12/2026).

- **TRA-006** — rechercher une affaire et y rattacher une demande (« Recherche Affaire » de RIG v2 : processus `RECHAFF`).
- **TRA-007** — libérer une affaire restée verrouillée par un agent (« Libération d'affaire » : `LIBAFFAIRE`).
- **TRA-008** — chercher un dossier, une affaire ou une instance depuis n'importe quel écran (la palette Ctrl K).

Le carnet `R\carnet\socle-transverse.json` n'est pas sur ce poste (décision du chef du plan) : les critères ci-dessous sont
**déduits des sources V2 et numérotés par le lot — à recaler sur le carnet**. Chacun est un contrôle qui cite « TRA-xxx CAyy » :
`tests\TransverseAffairesCheck` (serveur, base jetable) et les bancs d'écran `web\src\ecrans\affaires\*.test.tsx`,
`web\src\composants\PaletteAffaires.test.tsx`.

## Ce qui est livré

| Couche | Fichier |
|---|---|
| Contrat | `Contrats\Socle\Affaires.cs` (`RoutesSocleAffaires`, critères, affaires trouvées et tenues, ce que porte un texte) |
| Serveur | `Serveur\Socle\Affaires\ModuleAffaires.cs` (routes, droits, transaction, journal), `LectureAffaires.cs`, `RattachementAffaire.cs` |
| Point d'entrée des demandes (lot 2) | `Serveur\Socle\Demandes\DemandesDuGreffe.cs` — **copie à l'identique** de la copie du lot 2 (même empreinte git `4dbfb8a4`), absente de la base de ce lot : à la réunion, les deux ajouts sont le même fichier |
| Pont | `Pont\EcranRechAffairesBase.cs` (`EcranRechAffaires.Rechercher`, `.Rattacher`, `.TrouverDossiers`), `Pont\EcranVerrousBase.cs` (`EcranVerrous.Affaires`, `.Liberer`) |
| Écrans | `web\src\ecrans\affaires\RechercheAffaire.tsx` (panneau « Rattacher à une affaire… » de l'écran Demandes), `affaires\AffairesTenues.tsx` (bascule « Affaires verrouillées » de « Dossiers verrouillés »), `affaires\dossiersTrouves.ts` + `web\src\composants\Palette.tsx` (onglet « Dossiers et affaires ») |
| Bancs | `tests\TransverseAffairesCheck` (15 contrôles), `web\src\ecrans\affaires\RechercheAffaire.test.tsx`, `AffairesTenues.test.tsx`, `web\src\composants\PaletteAffaires.test.tsx` |

Routes (toutes `POST`, `{greffe}`, `PolitiquesSocle.AgentAdmis`, base V3 du greffe par `CatalogueGreffes.OuvrirBaseV3Async`) :

| Route | Fonction V2 exigée | Écrit |
|---|---|---|
| `/socle/greffes/{greffe}/affaires/rechercher` | `RECHAFF` | non |
| `/socle/greffes/{greffe}/affaires/rattacher` | `RECHAFF` ; `EXPCOMPTA` en plus pour une affaire liée à l'INPI | `rcs.Demande`, `v2.ARTICLE_UTILISE`, `v2.VENTILATION`, `v2.AFFAIRE` (verrous), journal |
| `/socle/greffes/{greffe}/affaires/verrouillees` | aucune (comme la liste des dossiers verrouillés) | non |
| `/socle/greffes/{greffe}/affaires/liberer` | `LIBAFFAIRE` | `v2.AFFAIRE.AFFRE_ID_UTLST_EN_COURS`, journal |
| `/socle/greffes/{greffe}/affaires/trouver` | aucune (comme la palette) | non |

Un droit manquant : 403 « Vous n'êtes pas autorisé à exécuter le processus 'X'. » (`FormRigClientAccueil.cs:1946`). Un refus
métier : 422 avec le message de RIG v2, rien d'écrit (une transaction par geste, `EcrivainsEcrans.JouerAsync` ; le journal des
gestes est écrit dans la même transaction).

**Pas de doublon.** Le rattachement passe par `DemandesDuGreffe.RattacherAffaireAsync` (décision du lot 2 : la demande, les
verrous) ; la libération passe par l'écrivain déjà existant de l'écran « Libérer une affaire » (`EcrivainAffairesVerrouillees`,
`PROC_LIBAFFAIRE`), joué par la nouvelle route qui y ajoute le droit `LIBAFFAIRE` ; l'écran « Mes affaires » (`PROC_RECHAFF`),
retiré de la V3 le 03/12/2026 à la demande de l'utilisateur (`Pont\MenuAccueil.cs`, `Retires`), **n'est pas recréé** : la
recherche d'affaire vit là où RIG v2 l'ouvre, sur une demande (écran Demandes).

## Les critères (déduits des sources V2 — à recaler sur le carnet)

Sources V2 lues : `D:\RigApplication\Source` ; en lecture seule sur `SQL-DEV\DEV / RIG_DEV`, `PROCESSUS_ET_FONCTIONALITE`
(`RECHAFF` DLL « Recherche Affaire », `LIBAFFAIRE` DLL « Libération d'affaire », `EXPCOMPTA`) et les types de colonnes.

### TRA-006 — rechercher une affaire et y rattacher une demande

| CA | Critère | Source V2 |
|---|---|---|
| CA01 | Chaque critère trouve l'affaire : n° d'affaire, n° de demande, n° de facture (« 123 » → « AA-000123 », « 25-45 » → « 25-000045 »), titre ET payeur d'un même encaissement, client (nom contient ou abrégé égal) par l'intervenant, le client facturé ou le client d'un article, dates de création du/au comprises ; tous ensemble | `PROC_RECHAFF\Operations\OPE_CRITERES.cs:30-125` |
| CA02 | Les colonnes : n°, libellé, création, solde (ventilations − articles TTC), demandes, factures, qui la tient ; la plus récente d'abord ; « N affaires trouvées » ; 50 par défaut, 1 à 200 | `OPE_RESULTATS.cs:46-67`, `Affaire.GetSolde` (`Facture\Affaire.cs:318-336`), `frmFusion.frm` (`m_sldInitialiser`) |
| CA03 | Aucun critère : « Vous n'avez pas saisi de critères de recherche. Saisissez au moins un critère. » ; rien : « Aucune affaire ne correspond au(x) critère(s) saisi(s). » ; numéro illisible, dates à l'envers : refus | `frmFusion.frm:441-444`, `:1086` |
| CA04 | Rattachée : la demande, ses articles et — seule de son affaire — ses ventilations passent à l'affaire choisie ; l'ancienne est déverrouillée ; au journal ; relue par une nouvelle recherche | `PROC_RECHAFF.cs:47-60`, `frmFusion.frm:1276-1284`, `Demande.ChangementAffaire` |
| CA05 | Refus, rien d'écrit : déjà dans l'affaire, demande d'avoir, affaire tenue (« … actuellement verrouillée par NOM Prénom (ABRÉGÉ) »), demande ou affaire absente | `PROC_RECHAFF.cs:40-46`, `frmFusion.frm:653-667` |
| CA06 | Une affaire liée à l'INPI (choisie ou quittée) ne se rejoint ni ne se quitte sans `EXPCOMPTA` ; avec, le rattachement passe | `frmFusion.frm:1194-1235`, `IsAffINPI :1490-1503` |
| CA07 | Sans `RECHAFF`, ni recherche ni rattachement | `FormRigClientAccueil.cs:1946` |
| CA08 | À l'écran : « Rattacher à une affaire… » sur la seule demande cochée ; les critères partent au serveur ; confirmation ; fait, la recherche est relue ; un refus s'affiche en refus | `frmFusion.frm:1238-1248` (confirmation) |

### TRA-007 — libérer une affaire restée verrouillée par un agent

| CA | Critère | Source V2 |
|---|---|---|
| CA01 | Les affaires tenues, par numéro : « CIVILITÉ Prénom NOM », son compte, ses demandes ; ni une affaire libre, ni une affaire tenue par un compte inconnu de la V3 | `OPE_LISTAFFAIRE.cs:41-58` |
| CA02 | Libérée : `AFFRE_ID_UTLST_EN_COURS` vide, au journal ; relue, elle sort de la liste | `OPE_LISTAFFAIRE.cs:74-86` |
| CA03 | Aucune cochée ou déjà libre : refus, rien d'écrit ; une déjà libre parmi d'autres : les autres sont libérées, elle est signalée | `FrmLibereAffaire.frm:149-179` |
| CA04 | Sans `LIBAFFAIRE`, rien n'est libéré ; la liste se lit sans fonction | `FormRigClientAccueil.cs:1946` |
| CA05 | À l'écran : la bascule « Affaires verrouillées » de « Dossiers verrouillés » liste, « Libérer » libère et la liste relue ne la montre plus ; un refus s'affiche | — |
| CA06 | À l'écran : « Mon login » part de l'agent connecté, tel que ses demandes le portent (son compte Windows ; « POSTE/login » et son nom affiché reconnus) ; ses verrous et ses affaires tenues sont écartés tant que « Inclure mes propres dossiers » est éteint ; il peut taper un autre nom (lot 36, à recaler sur le carnet) | `Demande.MajUtilisateur` (`Demande.cs:608-619`) |

### TRA-008 — chercher un dossier, une affaire ou une instance depuis n'importe quel écran

| CA | Critère | Source V2 |
|---|---|---|
| CA01 | Un n° de rôle ou de répertoire général trouve l'instance (espaces et casse ignorés) ; elle s'ouvre par son n° de rôle | `Numero.GetTypesNumero`, « Envoyer vers VGED » (`PROC_DEMANDE\RESULTATS\OPE_RESULTATS.cs:1031-1110`) |
| CA02 | Un n° de procédure collective la trouve ; elle s'ouvre par son numéro | idem |
| CA03 | Un n° d'affaire la trouve (demandes, qui la tient) ; elle s'ouvre par son instance, sinon par le dossier de sa demande la plus récente, sinon rien (on copie son numéro) | `RECHAFF` (`NoAffaire`) |
| CA04 | À partir de trois caractères, le nom trouve instances et procédures (dix au plus par nature) ; un caractère : un n° d'affaire seulement | — |
| CA05 | La palette (Ctrl K, tout écran) montre l'onglet « Dossiers et affaires » quand la base trouve, et Entrée ouvre la page ; branchée à la base, elle et la page « Recherche » ne montrent rien de la démonstration (lot 46, à recaler sur le carnet) | — |

Le **dossier RCS** (n° de gestion, SIREN) était déjà trouvé par la palette (`Pont\PlanTravailPalette.cs`, écran « Dossier RCS ») :
la route `trouver` ne le redemande pas.

## Écarts code ↔ métier « à valider »

- **Client (TRA-006 CA01)** : RIG v2 joint le client facturé et le client d'article par `UNION` *sans les autres critères*
  (`OPE_CRITERES.cs:104-120`) ; la V3 applique tous les critères à chacune des trois voies.
- **Articles déplacés** : `PROC_RECHAFF` déplace les articles de *la facture* de la demande, `frmFusion` ceux dont
  `ARTUT_NUM_DEMANDE` est la demande ; la V3 suit `frmFusion` (la demande sans facture a aussi ses articles).
- **Affaire choisie verrouillée** : refusée quel que soit l'agent qui la tient (`PROC_RECHAFF.cs:44`), le message corrigé
  (« acturellement » → « actuellement »).
- **Confirmation INPI** : avec `EXPCOMPTA`, RIG v2 demande une seconde confirmation « liée à l'INPI » ; la V3 n'a que la
  confirmation commune du rattachement.
- **Fonction de la libération** : `LIBAFFAIRE` (DLL `PROC_LIBAFFAIRE`) ; Expresso a aussi `EXPLIBAFF` et l'EXE `LIBEREAFFAIRE`.
- **Fonction du rattachement** : `RECHAFF` ; dans RIG v2 la fenêtre `frmFusion` s'ouvre aussi depuis l'étape de facturation de
  tout processus (le droit du processus de la demande y suffit).

## Signalé hors périmètre

- La route générique des gestes des écrans générés (`Serveur\Socle\EcransGeneres\ModuleEcransGeneres.cs:84-101`) ne vérifie
  aucune fonction : « Libérer une affaire » (`PROC_LIBAFFAIRE`) s'y joue sans `LIBAFFAIRE`. La route de ce lot l'exige ; la
  générique est à traiter à part (elle sert tous les écrans générés).
- `Serveur\Socle\EcransGeneres\GestesGestionCommerciale.cs:1149-1218` (Expresso, « Déplacer la demande ») refait le même
  déplacement sans passer par `DemandesDuGreffe` ni refuser une affaire tenue : à rapprocher.

## Preuves (18/12/2026)

- `.\tests.ps1 TransverseAffaires` : 15 contrôles verts, code 0. **Contre-épreuve rouge** : la ventilation de la demande seule
  de son affaire n'est plus déplacée (`RattachementAffaire.cs`, `demandes == 1` → `== -1`) → `ECHEC : TRA-006 CA04`, code 1 ;
  rétablie → vert.
- vitest : `web\src\ecrans\affaires`, `PaletteAffaires.test.tsx`, `Palette.test.tsx`, `EcranVerrous.test.tsx`,
  `EcranDemandes.test.tsx` : 76 tests verts.
- À l'écran (bureau caché, application et serveur de la copie, `verifier-copie.ps1`, agent ADMINTEXIER, base de développement
  Docker `rigv3_rep_RIGDEV_v3_20261204_110028`) :
  - **verrou** : l'affaire 5474390, tenue par « MME Patricia BAROU » (verrou posé pour l'essai), libérée par « Libérer » —
    message, liste relue vide ; base : libre ; journal « affaire … a modifie {verrou: MME Patricia BAROU} → {verrou: null} » ;
    après redémarrage complet de l'application et du serveur, la liste reste vide ;
  - **rattachement** : la demande D2634500031 rattachée de l'affaire 5480789 à 5480697 (« 8 articles suivent ») ; après
    redémarrage, la recherche par n° de demande la trouve dans 5480697 ; puis remise dans 5480789 par le même écran (base
    rendue telle qu'elle était, journal des deux gestes) ;
  - **palette** : « 2026JC01356 » tapé sur l'accueil → onglet « Dossiers et affaires », l'instance (RG 2026004409) ; Entrée
    ouvre sa page judiciaire.

## Captures sur les données de dev au modèle neuf (lot 31, 22/12/2026)

`.\verifier-copie.ps1 -Compte adminjouguet` (copie du lot 31, `main` f7d285ab), base de dev **après l'import du modèle neuf**
(`phase-3-bilan.md` § 0), bureau caché, `RIGV3_ETAT` copié, agent de test `adminjouguet` (il a `RECHAFF` et `LIBAFFAIRE` ; `arthur.lepley`
n'a pas `LIBAFFAIRE`). Images relues :

- **Palette** : [lot07-1-palette](captures/lot07-1-palette.png), « 2026B00914 » → « 2026B00914 LOT56D GRILLE CONSEIL — Affaire RCS · SIREN
  988562005 » puis 29 entreprises approchantes du greffe ; [lot07-2-palette-instance](captures/lot07-2-palette-instance.png),
  « 2026JC01356 » → onglet « Dossiers et affaires » : l'instance LOT57 CREANCIER DEFAUT # PHARMACIE DE LA PIERRE PERCEE, RG 2026004409.
- **Rechercher et rattacher** (parcours du lot 31) : [fenêtre](captures/lot31-parcours-04-rattacher-fenetre.png) au-dessus de la liste ;
  [n° de demande D2634856103 → « 1 affaire trouvée »](captures/lot31-parcours-05-recherche-affaire.png) (5516327, créée le 14/12/2026,
  solde −173,97 €, facture V3-26-000135) ; [« Rattacher la demande D2635600002 à l'affaire 5516327 ? »](captures/lot31-parcours-06-rattacher-confirmer.png) ;
  [« Demande D2635600002 rattachée à l'affaire 5516327 (elle était dans l'affaire 5516346). »](captures/lot31-parcours-07-demande-rattachee.png),
  bouton « Déjà ici ». Base : `DMND_ID_AFFRE` 5516327 ; journal 31492.
- **Verrou** : comme au 18/12, un verrou posé pour l'essai (`v2.AFFAIRE.AFFRE_ID_UTLST_EN_COURS` = 260, MME Patricia BAROU) sur l'affaire
  5516345, née du pli du jour ; [lot07-3-verrou-tenu](captures/lot07-3-verrou-tenu.png) : « Affaires verrouillées », « Affaire n° 5516345
  — tenue par MME Patricia BAROU — D2635600001 » ; [lot07-4-verrou-libere](captures/lot07-4-verrou-libere.png) : « Libérer » → « Affaire
  n° 5516345 libérée (elle était tenue par MME Patricia BAROU). », liste vide. Base relue : verrou `NULL`, 0 affaire verrouillée dans la
  base ; journal 31497 « a modifie {verrou: null} ».

Écarts vus, hors des fichiers du lot 31, non corrigés :

- « Dossiers verrouillés » ouvre avec le filtre « Mon login : R. VILAIN » quel que soit l'agent (vu pour `adminjouguet` et
  `arthur.lepley`) : valeur écrite en dur, `web\src\ecrans\EcranVerrous.tsx:67` (`useState('R. VILAIN')`, depuis le 18/11). « Inclure mes
  propres dossiers » écarte donc les verrous de R. VILAIN, pas ceux de l'agent. Le login de la session est attendu à sa place. **Corrigé au lot 36** (section suivante).
- La palette, **sans texte tapé**, liste « À traiter maintenant » des demandes de la démonstration (004151 « Depot de bilan - TRANSNORD
  SA », « Raphael a validé… ») même branchée au serveur : `Pont\PlanTravail.cs:1360-1368` ajoute `FondsDemo` au fonds lu (commentaire :
  « la démonstration reste l'affaire cherchée par défaut »). Dès qu'on tape, les résultats sont ceux de la base. **Corrigé au lot 46**
  (section « La palette branchée à la base »).

## « Mon login » part de l'agent connecté (lot 36, 22/12/2026 — TRA-007 CA06)

Objection du juge final : `web\src\ecrans\EcranVerrous.tsx:67` démarrait sur `useState('R. VILAIN')` (reste de la maquette `47e04add`).
« Inclure mes propres dossiers » et les affaires tenues écartaient donc les verrous de R. VILAIN, quel que soit l'agent.

- **Le format de « Détenu par »** (`DMND_NOM_UTILISATEUR`, lu par `Serveur\Socle\EcransMain\LectureVerrous.cs`) : RIG v2 y écrit
  « POSTE/login » ou « POSTE/login/MOTEUR » (`Demande.MajUtilisateur`, `Demande.cs:608-619`), la V3 aussi par `AuteurV2`
  (`DemandeClotureeV2`, `GestesDemande`). Base de dev lue le 22/12 : `RIGAPP19/berger`, `PCKPOZEHOUEW11/andre.kpozehoue`,
  `RIGAPP2/amiservice/MOTEUR`, `ADMIN ADMINISTRATEUR`… ; aucune valeur au format « R. VILAIN », qui est celui de la démonstration
  (`CompteRig.Signature`).
- **Le pont** (`Pont\EcranVerrousBase.cs`) : `EcranVerrous.MonLogin` (nouveau) rend le compte Windows de l'agent admis
  (`IdentiteAgent.Compte`, même règle que `Accueil.Signature`) ; sans agent (démonstration), la signature du compte de départ,
  `JeuDemo.Comptes[0].Signature` = « R. VILAIN », celle que `Exemple` compare, comme avant. `EstAMoi` : une demande est à
  « Mon login » si sa valeur entière l'égale, si son login (après le poste) l'égale, ou si elle porte le nom affiché de l'agent de la
  session ; sans casse ; un « Mon login » vide n'est personne. Les affaires tenues comparaient déjà au compte
  (`AffaireVerrouillee.Compte`) : inchangé. Le widget « Ouverts par un collègue » de l'accueil passe par le même calcul
  (`Pont\WidgetsAccueil.cs`, avec `Accueil.Signature`) : il écarte désormais aussi les demandes « POSTE/login » de l'agent.
- **L'écran** : le champ part vide et rien n'est lu avant la réponse du pont (la liste filtrerait sur un autre agent) ; une frappe
  arrivée avant est gardée ; l'agent peut taper un autre nom. Les quatre autres tests qui montent l'écran (`PanneauxProcedures`,
  `PanneauxVues`, `affaires\AffairesTenues`, `racine`) répondent à `EcranVerrous.MonLogin` ; `AffairesTenues.test.tsx` attendait
  « R. VILAIN ».

| Preuve | Résultat |
|---|---|
| `web\src\ecrans\EcranVerrous.test.tsx`, « TRA-007 CA06 : l'agent connecté « A. MARTIN » voit son nom dans « Mon login » et ses propres verrous écartés » (ses affaires tenues au même nom, un autre nom tapé), plus « une frappe arrivée avant la réponse du pont est gardée » | 16/16 verts ; contre-épreuve `useState('R. VILAIN')` remis : rouge, `expected 'R. VILAIN' to be 'A. MARTIN'` |
| `.\tests.ps1 EcransMainBaseCheck -Detail`, 3 contrôles « TRA-007 CA06 (pont) » : la demande `RIGAPP19/banc.moi/MOTEUR` écartée pour `BANC.MOI`, rendue par la bascule, montrée à un autre agent ; `MonLoginDe` ; `EstAMoi` et ses jumeaux refusés | 0 ; contre-épreuve (ancienne comparaison, valeur entière seule) : 1 échec, B9V03 non écartée |
| `.\tests.ps1 TransverseAffairesCheck` ; `AlertesCheck` ; `PlanTravailCheck` | 0 ; 0 ; 0 |
| `.\compiler.ps1` ; `npx vitest run` (web) | 0 ; 175 fichiers, 2 321 tests verts |

**Captures** : `.\verifier-copie.ps1 -Compte adminsenez -Fil conv-947 -Id run-run-12003aa96f45-1 -Theme clair`, puis `-Theme sombre`
(copie du lot 36 ; bureau caché, `RIGV3_ETAT` copié ; `adminsenez` pris dans `GET /socle/3801/comptes` : id 232, service Amitel,
actif ; pas `arthur.lepley`). « Dossiers verrouillés » ouvert depuis le widget « Ouverts par un collègue », « Filtres » déplié :
[clair](captures/lot36-verrous-mon-login-clair.png), [sombre](captures/lot36-verrous-mon-login-sombre.png) — champ « Mon login » =
`adminsenez`, étiquette « Mon login : adminsenez », « Inclure mes propres dossiers » éteint, « Aucun dossier n'est retenu par un
autre poste » (la base de dev n'a aucune demande en cours ou W/I/N liée le 22/12).

Ce qui s'est passé pendant les captures : REF-002, PCOL-002 et RCS-002 retirent des tables, la copie a donc eu son propre jeu de
bases. Le SQL de dev était saturé (4 096 Mo sur 4 096, 72 bases `rigv3_banc_*`) : le complément et l'import de `donnees-dev.ps1`
attendaient sans fin une mémoire de 338 Mo sur 312 accordables (`RESOURCE_SEMAPHORE`). Seules les sessions de mon
`RigV3.Repetition.exe` ont été arrêtées ; le repli prévu (`Outils\Repetition\DonneesDev.cs:278-282` et `:327-330`) a ouvert le
jeu en place tel quel.

À valider (règle 6), non corrigé ici :

- La V3 écrit `DMND_NOM_UTILISATEUR` sous deux formes : « POSTE/login » comme RIG v2 (`AuteurV2`), ou « Prénom Nom » (`NomAffiche` :
  `EcritureRequisitions.cs:212`, `CreationV2.cs:418`, `EditionsV2.cs:82`, `PlisArrivee.cs:293`…). `EstAMoi` reconnaît les deux.
- En démonstration, le champ part du compte de départ (rvilain). Il ne suit pas le login choisi dans le sélecteur : `Accueil.LoginCourant`
  est propre à la fenêtre, alors que le pont des écrans est statique. C'était déjà le cas avant ce lot.

## La palette branchée à la base ne montre plus la démonstration (lot 46, 22/12/2026 — TRA-008 CA05)

Objection du juge final : branchée au vrai serveur, la palette (Ctrl K, `web\src\composants\Palette.tsx`) montrait encore
« 004151 Dépôt de bilan – TRANSNORD SA » et « Raphael a validé… ». Causes lues dans le code : `Fonds` ajoutait toujours `FondsDemo`
(`Pont\PlanTravail.cs`), et `Recherche` (`Pont\PlanTravailPalette.cs`) prenait le travail (demandes, courrier, actes), les agents,
l'activité et le bilan dans `JeuDemo` et `JournalActions`, et cherchait les pièces dans l'arbre de démonstration de la première affaire
du fonds (`ArbreDemo`, « 2026B01067 AMIENS BILLARDS »), sans regarder si un serveur était branché.

Avec un serveur et un greffe (`Base()` non nul) :

- **Le fonds** (`Fonds`) = les seuls dossiers RCS de la base déjà ouverts (`DossiersRcsRetenus`) ; vide tant qu'aucun n'est ouvert.
  Sans serveur : la démonstration, comme avant (`FondsDeDemonstration`). Les usages qui ne sont pas la palette gardent toutes les affaires
  connues (`AffairesConnues` = démonstration + dossiers retenus, l'ancien fonds) : une affaire du jeu ouverte par son numéro depuis un
  écran de la démonstration (`AffaireDeDemonstration` ; `DossierReelCheck` : « 004176 » reste la démonstration), la reprise des fiches
  enregistrées (`ReprendreAnciensDefauts`), la pile des dossiers à valider (`Pont\PlanTravailScellement.cs`).
- **« Mon travail »** (`RecherchePalette.Travail(…, demonstration: false)`) : les dossiers de la base (déjà ouverts, ou trouvés par le
  numéro tapé), sans demande, courrier ni acte du jeu ; aucune activité (le journal de la tuile Activité est celui du jeu).
- **Les agents** : liste vide. Elle ne sert qu'à « Attribuer à » une demande du jeu (`JeuDemo.Attribuer`) ; aucune demande du jeu
  n'est proposée et aucune route n'attribue une demande. « Moi » est l'agent admis par le serveur (son compte Windows, comme
  `Accueil.Signature`), jamais un compte du jeu.
- **Le bilan** : « hors délai » = les chiffres de l'accueil lus dans la base (TRA-003, `RoutesAccueil.Chiffres`,
  `DonneesAccueil.Chiffres`) ; jamais le compte du jeu, même si l'accueil est resté en démonstration. Aucune route ne sert les arrivées
  du jour, les demandes confiées à l'agent ni la plus ancienne : `null`, et la palette masque un chiffre `null`
  (`BilanPaletteVue` en `int?`, `web\src\plan\types.ts`, `Palette.tsx`).
- **L'arbre cherché** (`AffaireCherchee`, ex-`Fonds[0]`) : seulement le dossier du greffe ouvert (son arbre est celui que la base a
  rendu) ; aucun dossier ouvert : `null`, aucune pièce cherchée, et « Ouvrir la pièce » / « Joindre » ne font rien (plus d'index hors
  limites sur un fonds vide).
- **Un numéro du greffe qui est aussi celui d'une affaire du jeu** (« 2026B01067 ») : la palette propose et ouvre le dossier de la base,
  comme l'ouverture par son numéro le faisait déjà (`VientDuGreffe`, `DossierReelCheck` section 6). La règle du plan-8b84ee34 lot 4
  (« un numéro de la démonstration n'est jamais rapproché d'un dossier réel ») tombe avec la démonstration : le contrôle F de
  `PaletteCheck` est réécrit dans ce sens.

| Preuve | Résultat |
|---|---|
| `.\tests.ps1 PaletteCheck -Detail` : 14 contrôles « TRA-008 CA05 » (`JouerSansLaDemonstration` + contrôle F) — faux serveur, état neuf, aucun dossier ouvert : la vue JSON de la palette et de la page ne porte aucun numéro, société, agent ni jour du jeu (FondsDemo, `JeuDemo.Demandes`, `Arrivees`, `Actes`, `Comptes`), ni vide, ni après « transnord », « dupont », « billards », « 004151 », « Raphael » ; « 2000 b 00131 » ne rend que ALEX K de la base ; « 2026B01067 » rend HOMONYME REEL ; une pièce demandée sans dossier ouvert ne plante pas ; sans serveur, la démonstration reste | avant correctif : 10 échecs, code 1 ; après : 0 ; **contre-épreuve** (ancien `Fonds` remis) : 6 échecs (`J-00931`, `TRANSNORD`, `2026J00087`, `AMIENS BILLARDS`…), code 1 |
| `web\src\composants\PaletteAffaires.test.tsx`, « TRA-008 CA05 : branchée à la base, un chiffre du bilan que la base ne sert pas est masqué » ; avec `Palette.test.tsx`, `accueil\Recherche.test.tsx` | 3 fichiers, 48 tests verts ; contre-épreuve (ancien rendu) : `expected '3hors delaim attendent' to be '3hors delai'` |
| `.\tests.ps1` `TransverseAffairesCheck` ; `PlanTravailCheck` ; `DossierReelCheck` ; `EcransMainBaseCheck` ; `TransverseCourriersCheck` ; `EcransGeneresCheck` | 0 ; 0 ; 0 ; 0 ; 0 ; 0 |
| `.\compiler.ps1` | 0 |

**Captures** : `.\verifier-copie.ps1 -Compte adminjouguet -Fil conv-972 -Id run-run-7127f5583df3-1 -Theme clair`, puis `-Theme sombre`
(copie du lot 46, `main` 2b96dc53 ; bureau caché, `RIGV3_ETAT` copié ; serveur de la copie sur la base de dev
`rigv3_rep_dev_commun_20261204_111846`, greffe 3801 ; pas `arthur.lepley`), 22/12 vers 20:30. Palette ouverte par la barre de l'accueil :

- vide : « À traiter maintenant 0 — Rien à traiter avec ce filtre », aucun agent, aucune affaire du jeu — [clair](captures/lot46-1-palette-vide-clair.png),
  [sombre](captures/lot46-4-palette-vide-sombre.png) ; bout de la barre des onglets : « 15 hors délai » (le chiffre de la base, le
  même que « Délais à tenir · 15 en retard » de l'accueil), « m attendent » masqué — [clair](captures/lot46-2-palette-bilan-clair.png),
  [sombre](captures/lot46-5-palette-bilan-sombre.png) ;
- « 2024B00408 » : « 2024B00408 BANDE JAUNE — Affaire RCS · SIREN 984398883 », puis « Dans le greffe DEV » (41 fiches) —
  [clair](captures/lot46-3-palette-2024B00408-clair.png), [sombre](captures/lot46-6-palette-2024B00408-sombre.png) ;
- « Ouvrir en page » : « 45 résultats pour « 2024B00408 » · 1 à traiter · 41 dans les greffes · 3 hors du greffe », « Aucune pièce
  ne contient « 2024B00408 » » — [sombre](captures/lot46-7-page-recherche-sombre.png).

Reste, hors de ce lot : les demandes du greffe (TRA-001) ne sont pas encore dans « Mon travail » — aucune route ne liste les demandes
en cours d'un agent (« m'attendent ») ; la section reste masquée jusque-là.

## Ce qui ne se fait pas depuis ce poste

- La mesure `avancement_carnet.py --fichier socle-transverse.json --reste` : le carnet n'est pas sur ce poste.
