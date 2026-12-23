# Transverse — l'accueil de l'agent : chiffres clés, alertes, menu, alertes calculées par le serveur

Lot 3 du plan « Reconstruction de RIG — phase 3 » (plan `plan-78e3a1ea`, fil chef `conv-892`), 2026-12-18.
Stories **TRA-003**, **TRA-018**, **TRA-019** (`R\carnet\socle-transverse.json`) et **EXP-013** (`R\carnet\exploitation.json`).
Banc : `.\tests.ps1 TransverseAccueil` (35 contrôles) ; écrans : `web\src\accueil\Chiffres.test.tsx`, `web\src\accueil\Menu.test.tsx`.

> **Le carnet n'est pas sur ce poste** (décision du chef, lots 1 et 11) : les critères ci-dessous sont **déduits des
> sources V2** et numérotés par ce lot. Leur texte et leur numérotation sont **à recaler sur le carnet**.
> L'ordre préparé à la fin du plan précédent (`D:\AutoWinOS\.autowin-tmp\conv-2153\ordre-lot18-tuiles-accueil.md`)
> n'existe pas sur ce poste (`D:\AutoWinOS` absent) : il n'a pas pu être relu.

## Ce qui existait, ce que fait ce lot

- Les **comptes des listes en attente** (« 182 dossiers attendent », par famille) lisaient déjà la base du greffe
  (plan-000b8029, `Serveur\Socle\EcransMain\LectureAlertes.cs`), recomptés à la demande d'un accueil (une lecture par
  greffe et par 45 s, `ComptesPartages`).
- La **tuile Performance**, les chiffres **« Dossiers traités »** et **« Hors délai légal »** et la liste dépliée sous ce
  dernier venaient de la démonstration (`MesuresPerf.cs`, `JeuDemo`) **sans la mention « exemple »**, branché ou non.
  Ils lisent maintenant la base du greffe (TRA-003) ; sans serveur, la démonstration est marquée « exemple ».
- Les **alertes adressées à un agent** de RIG v2 (`ALERTE_UTILISATEUR`) n'étaient pas reprises : l'agent les reçoit,
  les lit et les acquitte sur l'accueil (TRA-018).
- Le **menu** ouvrait tout écran, quel que soit le droit de l'agent : un écran interdit est grisé et refusé avec le
  message de RIG v2 (TRA-019).
- Le **serveur calcule** maintenant les comptes de chaque greffe en tâche de fond et les sert aux écrans sans recompter
  (EXP-013).

## La V2

- **Tableau de bord** (`RIG\DLL\Processus\PROC_ACCUEIL\GraphiqueTableauDeBord.cs`) : une jauge par famille
  (formalités, DCA, inscriptions de privilèges, radiations, réquisitions) compte les demandes **validées aujourd'hui**
  (ligne du rapport général sortie en « v » depuis minuit, `_ConstruireRequeteSQL` :393-497), pour l'agent ou pour tout
  le greffe (service CDG d'office, `RigConsoleAccueilConnexion.cs:63-79`) ; le haut de la jauge est un réglage
  (`MAXVALUE_ONLYUSER_GRAPH_*`, `MAXVALUE_GRAPH_*`) sinon un défaut (:176-221) ; ses couleurs vont du rouge au vert
  (:225-286) ; sous les formalités et les DCA, « Réclamations : n / Refus : n » du jour (:537-556).
- **Alertes de l'agent** (`RigMetier\Divers\AlerteUtilisateur.cs`, `PROC_ACCUEIL\FORM_ACCUEIL.cs`) : ses alertes non
  acquittées, créées au plus tard maintenant, sauf celle d'une actualité terminée (:1725-1752) ; non lue en gras
  (:1815-1817) ; l'ouvrir la marque lue et montre son texte (:1979-1985, :2016-2025) ; « Marquer comme lue / non lue »
  et « Marquer comme traitée » (:2054-2079, :2163-2170) ; la marque de l'onglet (non lues, erreur ou avertissement,
  :1720-1723) ; relecture chaque minute (:2146-2149).
- **Menu** (`FORM_ACCUEIL._ExecuteProcessusFromMenu` :1634-1650, `ProcessusEtFonctionalite.isEnable/isVisible`) : une
  fonction que l'agent n'a pas reste au menu si `PROCF_VISIBLE_SI_INTERDIT` (589 des 607 fonctions du menu de RIG_DEV,
  lu le 18/12/2026), grisée, et son ouverture est refusée : « Vous n'êtes pas autorisé à exécuter le processus 'X'. »
- **Service d'alertes** (`Outils\Exe\SERVICES\ServiceAlertes\METIER\GestionnaireAlertes\GestionnaireAlertes.cs`) : un
  service tient en mémoire les comptes de chaque greffe, les recalcule sans cesse, et les postes ne font que les lire
  (:16, :322-379) ; une alerte en échec ne retient pas les autres (:396-411).

## Les critères (déduits, à recaler sur le carnet) et leur preuve

| Story | CA | Ce qui est vérifié | Contrôles |
|---|---|---|---|
| TRA-003 | CA01 | les cinq jauges comptent les demandes validées depuis minuit, pour l'agent et pour le greffe ; hier, un autre traitement, une autre catégorie de dépôt, « INS » face à « ins_% » sont écartés ; une demande sortie deux fois compte deux fois (comme RIG v2) | banc |
| TRA-003 | CA02 | réclamations et refus du jour sous les formalités (passage CFE seulement) et sous les DCA | banc |
| TRA-003 | CA03 | haut de jauge = réglage du greffe (non entier ignoré) sinon défaut de RIG v2 ; le service CDG voit tout le greffe | banc |
| TRA-003 | CA04 | « Dossiers traités » (chaque demande validée une fois) ; « Hors délai légal » : demandes à traiter (A, Q, I, W, 90 jours, hors commandes web) créées il y a plus de 7 jours, la plus ancienne en tête, à 7 jours pas encore ; la liste dépliée | banc |
| TRA-003 | CA05 | route (401, 404, 503, 403) ; l'accueil branché montre la base sans « exemple » ; sans serveur « exemple » ; en panne aucun chiffre, jamais la démonstration ; les tuiles encore calculées sur la démonstration portent « exemple » | banc, `Chiffres.test.tsx` |
| TRA-018 | CA01 | l'agent reçoit SES alertes non acquittées, créées au plus tard maintenant, hors actualité terminée, la plus récente d'abord ; une alerte déposée arrive à la relève suivante | banc |
| TRA-018 | CA02 | texte = suite du libellé ou description de l'actualité (RTF lu en clair) ; ouvrir = lue (base, journal) ; marquer non lue ; déjà lue : rien n'est écrit ; non lue en gras à l'écran | banc, `Chiffres.test.tsx` |
| TRA-018 | CA03 | « Marquer comme traitée » acquitte : elle quitte la liste, ne revient pas à la relecture ; un second acquittement ne réécrit rien | banc, `Chiffres.test.tsx` |
| TRA-018 | CA04 | l'alerte d'un autre agent : 404, rien d'écrit (son destinataire la marque) ; journal (écran, geste, alerte, identifiant) ; 401, 404 | banc |
| TRA-018 | CA05 | la marque : nombre de non lues, couleur de la plus grave ; heure du jour ou date | banc |
| TRA-019 | CA01 | chacun des 155 écrans du menu ouvre un écran porté (fait main ou généré), jamais « à venir » | banc |
| TRA-019 | CA02 | le serveur dit ce que l'agent ouvre (soc.Droit) ; l'écran interdit est refusé avec le message de RIG v2 ; le permis s'ouvre et efface le refus ; un écran de la V3 hors catalogue des fonctions est ouvert à tous | banc |
| TRA-019 | CA03 | le menu grise l'écran interdit (infobulle = refus), affiche le refus en tête ; le clic remonte au pont | banc, `Menu.test.tsx` |
| TRA-019 | CA04 | la barre du bas du nouvel accueil grise de même les écrans interdits (`menu.interdites`, même source que le menu ; infobulle = refus de RIG v2) ; une pastille dont tous les écrans sont interdits est grisée entière | `nouveau\Dock.test.tsx` (deux tests « TRA-019 CA04 » ; contre-épreuves : sans `interdites`, rouge ; pastille entière jamais grisée, rouge — lot 18) |
| EXP-013 | CA01 | un passage compte chaque greffe dont la base V3 existe ; base muette notée, n'arrête pas les autres ; greffe sans base V3 non compté | banc |
| EXP-013 | CA02 | la route sert les comptes calculés sans recompter (une demande ajoutée attend le passage suivant) ; le passage suivant la compte ; le pont reçoit comptes et date | banc |
| EXP-013 | CA03 | une alerte réservée à d'autres greffes n'est ni calculée ni servie | banc |
| EXP-013 | CA04 | une alerte en échec est servie sans compte, les autres gardent le leur | banc |
| EXP-013 | CA05 | des comptes périmés ne sont plus servis : la route recompte | banc |

**Contre-épreuves** (18/12/2026, journaux sous `%TEMP%\lot3-accueil\`) : les alertes lues **sans le filtre de l'agent**
→ banc ROUGE, 4 échecs (TRA-018 CA01, CA02, CA03, CA05) ; les jauges **sans « depuis minuit »** → ROUGE, 3 échecs
(TRA-003 CA01, CA03, CA05) ; la route des comptes **recomptant à chaque appel** → ROUGE, 1 échec (EXP-013 CA02).
Chaque fois, le code sain remis → VERT.

## Le fonctionnement

- **Routes** (`Contrats\Socle\Accueil.cs`, `Serveur\Socle\Accueil\ModuleAccueil.cs`), toutes `PolitiquesSocle.AgentAdmis`,
  dans la base V3 du greffe de l'adresse (`CatalogueGreffes.OuvrirBaseV3Async`), au nom de l'agent de la session :
  `GET /socle/greffes/{greffe}/accueil/chiffres` → `ChiffresAccueil` ;
  `GET …/accueil/alertes` → `AlertesAgent` ; `POST …/accueil/alertes/{id}/lue` (`{ lue }`) et
  `POST …/accueil/alertes/{id}/acquitter` → `AlerteAgent` (404 si elle n'est pas à l'agent) ;
  `POST …/accueil/menu` (`{ codes }`) → `DroitsDuMenu`. RIG v2 ne demande aucun droit pour son accueil : la V3 non plus
  (le droit d'ouvrir un écran est celui de SOC-002, `ServiceDroits.FonctionsAutoriseesAsync`).
- **Journal** : lire, remettre non lue ou acquitter une alerte s'écrit au journal des gestes du greffe dans la transaction
  du geste (`JournalGestes.EcrireAsync`, famille `alerte-agent`, migration `Base\migrations\TRA-018_alertes-agent.sql`).
- **Les alertes sont rangées dans `tra.AlerteAgent`** depuis le lot 40 (`Base\migrations\TRA-018_alertes-agents.sql` ; avant, dans
  `v2.ALERTE_UTILISATEUR` recopiée) : une ligne par alerte, son destinataire `IdCompte` (`soc.Compte`), `Libelle`, `Categorie`,
  `CreeeLe`, `LueLe`, `AcquitteeLe`, `IdActualite`. Un autre geste de la V3 en dépose une par
  `AlertesDesAgents.DeposerAsync(cn, tx, idCompte, libelle, categorie, creeeLe, idActualite, ct)`, dans sa transaction.
  Écart au modèle cible : section « Lot 40 » plus bas.
- **Calcul de fond** (`Serveur\Socle\Accueil\CalculAlertesGreffes.cs`) : un passage par minute
  (`Accueil:CalculAlertesSecondes`), quatre greffes à la fois, dépose les comptes dans `ComptesPartages` pour deux
  périodes ; la route `RoutesAlertes.Alertes` les sert tels quels, avec `AlertesLues.CalculesLe` ; sans eux (avant le
  premier passage, passage manqué), elle recompte à la demande comme avant.
- **Écran** : `Pont\ChiffresAccueil.cs` (`DonneesAccueil`) lit chiffres, alertes et droits au démarrage puis chaque minute
  (`SessionAccueil`) ; une panne garde les derniers chiffres lus et le dit, jamais la démonstration.
  - ancien accueil : « Mes alertes » au-dessus des chiffres (`Chiffres.tsx`, `AlertesAgent`), la note « exemple » des
    chiffres sans serveur, la mention « exemple » sur les tuiles encore calculées sur la démonstration (« Mes tâches du
    jour », « Activité des utilisateurs », `Grille.tsx`), les écrans interdits grisés et le refus (`Menu.tsx`) ;
  - nouvel accueil : une cloche dans l'en-tête compte les non lues (couleur de la plus grave) et ouvre la même liste
    (`NouvelAccueil.tsx`) ; le widget Performance n'est plus marqué « exemple » quand il lit la base (`contenus.tsx`) ;
    le refus d'un écran interdit s'affiche dans l'en-tête ; la barre du bas grise ces écrans (lot 21).

## Écarts à valider (règle 6 : coder comme la V2, le noter)

- **« Hors délai légal »** n'existe pas dans RIG v2 : le délai de **7 jours** après la création est celui de la maquette
  (`JeuDemo.DelaiLegalJours`), déjà appliqué aux vraies demandes par le widget « Délais à tenir » ; le chiffre suit la
  même règle (`ChiffresAccueil.DelaiLegalJours`). Le délai réel (par type de formalité ?) est **à valider** par le métier.
- **« Dossiers traités »** : RIG v2 n'a pas de total ; la V3 compte chaque demande validée depuis minuit une fois.
- **Agent ou greffe** : RIG v2 montre l'un OU l'autre (préférence `ConsoleAccueil_TB_CompteurView` de l'agent, non reprise) ;
  la V3 montre les chiffres de l'agent avec ceux du greffe en regard (`greffe : n aujourd'hui`), tout le greffe au CDG.
- **Les onglets du tableau de bord par service** (RCS, INS, JUD, ACC, FAC, `GetTabPages`) et le graphique de facturation
  (`BatonsTableauDeBord`, droit de pilotage) ne sont pas repris : les cinq jauges sont montrées à tous.
- **Menu** : RIG v2 cache les 18 fonctions sans `PROCF_VISIBLE_SI_INTERDIT` ; la V3 ne garde pas ce drapeau
  (`soc.Fonction`) et les grise toutes. Le nouvel accueil (dock) grise aussi (lot 21, `web\src\accueil\nouveau\Dock.tsx`, règle du menu réutilisée : `menu.interdites` et `refus` de `Menu.tsx`) ; le clic remonte, le pont refuse, le refus s'affiche en tête.
- **Tuiles encore sur la démonstration** : « Mes tâches du jour » (constats calculés de la maquette, recettes de tâches)
  et « Activité des utilisateurs » de l'ancien accueil sont marquées « exemple » ; les brancher reste à faire (le
  nouvel accueil a déjà ses tâches lues dans la base, `LectureTaches.cs`).

## Preuve sur la copie de dev (18/12/2026)

`.\verifier-copie.ps1 -Compte arthur.lepley` (serveur de la copie de travail sur `127.0.0.1:5101`, migrations jouées sur
les bases de dev, application sur le bureau caché, réglages copiés) ; captures `docs\reconstruction\captures\lot03-*.png` (copiées de
`%TEMP%\lot3-accueil\captures\` au lot 27) : [1](captures/lot03-1-accueil.png), [2](captures/lot03-2-accueil.png),
[3](captures/lot03-3-cloche.png), [4](captures/lot03-4-cloche.png), [5](captures/lot03-5-ajouter.png), [6](captures/lot03-6-performance.png),
[7](captures/lot03-7-cloche.png), [8](captures/lot03-8-lue.png), [9](captures/lot03-9-traitee.png), [10](captures/lot03-10-relue.png),
[11](captures/lot03-11-reglages.png), [12](captures/lot03-12-ancien.png), [13](captures/lot03-13-ancien.png), [14](captures/lot03-14-menu.png),
[15](captures/lot03-15-retour.png).
La copie de RIG_DEV (`rigv3_rep_RIGDEV_v3_20261204_110028`) n'avait aucune alerte d'agent (RIG_DEV non plus) : deux ont été
déposées pour `arthur.lepley` (IdV2 275), une erreur et un avertissement, comme le ferait une actualité de livraison.

- **Chiffres lus de la base** : widget Performance du nouvel accueil sans « exemple » — « Dossiers traités 0 » (aucune
  validation aujourd'hui dans la copie) et « Hors délai légal 12 » (12 mesuré en SQL sur la copie, sur 16 demandes à
  traiter, le nombre du widget « Délais à tenir ») ; l'ancien accueil dit « 12 dossiers dépassent le délai légal · 0 arrivée
  à traiter · 0 traités », chiffres 0 / 0 / 12, sans note ; « Activité des utilisateurs » et « Mes tâches du jour » y
  portent « exemple ».
- **Alertes** : la cloche compte « 2 » en rouge ; ouverte, « Mes alertes · 2 non lues », en gras, 21:23 et 21:03. Ouvrir la
  première la déplie (« À reprendre avant 17 h. »), la passe en lue (cloche « 1 » orange) : `ALRTUTIL_DATE_LECTURE` posée,
  journal « a modifie ». « Marquer comme traitée » : elle quitte la liste, `ALRTUTIL_DATE_ACQUITEMENT` posée, journal
  « a valide ». **Relue** après relance complète de l'application : une seule alerte, l'acquittée ne revient pas.
- **Menu** : l'agent `arthur.lepley` (Amitel) a toutes les fonctions du menu (aucune absente de `soc.Droit`, requête sur la
  copie) : aucun écran grisé à montrer ; le grisage est prouvé par le banc et `Menu.test.tsx`.

**Reste dans la copie de dev** (données de dev, jamais SQL-DEV ni la production) : les deux alertes d'`arthur.lepley`
(l'une acquittée), leurs deux lignes du journal des gestes (en ajout seul), et le widget Performance ajouté à sa grille.

## Lot 21 : la barre du bas grise les écrans interdits (TRA-019)

- Test : `web\src\accueil\nouveau\Dock.test.tsx`, « TRA-019 CA04 » : écran interdit grisé (`aria-disabled`, infobulle = refus), permis intact (jumeau), clic remonté au pont. Contre-épreuve : sans la prop `interdites` donnée au dock, le test est rouge.
- Lot 18 (bilan) : le test citait « TRA-019 CA03 » (le menu) pour ce que le tableau appelle CA04 ; la mesure lisait donc CA04 sans preuve. Il cite maintenant CA04, et un second test « TRA-019 CA04 » prouve la pastille grisée entière quand tous ses écrans sont interdits (jumeau : un écran permis la laisse ouvrable). Contre-épreuve : la classe `na-interdit` retirée de la pastille dans `Dock.tsx` → 1 échec sur 13, fichier restauré.
- Captures (agent `grenoble_interim5`, bureau caché, `RIGV3_ETAT`) : `docs\reconstruction\captures\tra-019-dock-clair.png` et `tra-019-dock-sombre.png` : « Relances comptes annuels » grisé dans le volet DCA.
- **Constat sur les données de dev** : `soc.Fonction` de RIG_DEV ne porte aucun code `PROC_…` (codes V2 sans préfixe : `DCA`, `A1_`…), alors que le menu de l'accueil envoie des codes `PROC_…`. Le serveur les dit « inconnus » et donc ouverts à tous : sur ces données, ni le menu ni le dock ne grisent personne. Pour la capture, la ligne `PROC_DCA_RELANCE` a été ajoutée à `soc.Fonction` de la base Docker de dev, puis supprimée. Correspondance codes du menu ↔ fonctions V2 : à valider avec le métier.

## Lot 30 (22/12/2026) : EXP-013 CA04 rouge depuis REF-001 — cause et correction

- **Symptôme.** EXP-013 CA04 (« une alerte dont la requête échoue est servie sans compte… ») est rouge sur main depuis la fusion `3d530dcb`
  (lot 29 : REF-001, commit d'origin `114904f0`), vert sur `e67b938f`. Rejoué dans la copie du lot 30 : seul échec du banc.
- **Cause** (diff `e67b938f..3d530dcb`, `Serveur\Socle\EcransMain\LectureAlertes.cs`, alerte 38 « demandes interrompues de l'onglet RCS ») :
  la requête lisait le menu de RIG v2 dans `v2.MENU_SOUSMENU_PROCESSUS`, `v2.MENU_SOUSMENU`, `v2.MENU_ONGLET_SOUSMENU`, `v2.MENU_ONGLET`, absentes
  de la base « autre » du banc : elle échouait, et le contrôle attendait toutes les alertes sauf la 36 sans compte. Elle lit maintenant
  `ref.MenuSousMenuProcessus`, `ref.MenuSousMenu`, `ref.MenuOngletSousMenu`, `ref.MenuOnglet`, que la migration REF-001 crée dans **toute** base
  V3 : la requête réussit et rend 0. Le code est juste (changement voulu de REF-001, règle d'échec intacte) ; le jeu le précédait.
- **Correction (banc seul, critère resserré, pas desserré).** La base « autre » reçoit le menu de RIG v2 (deux onglets, RCS et JUDICIAIRE) et
  trois demandes : interrompue d'un traitement de l'onglet RCS (comptée), interrompue d'un autre onglet, en attente d'un traitement RCS (non
  comptées). Le menu passe par le **vrai import** (`tests\Communs\ImportReferentiels.cs`, règles de `ReglesReferentiels.cs` limitées aux quatre
  tables du menu), puis les copies `v2.MENU_*` sont retirées : la V3 ne les lit plus. Le contrôle exige maintenant 36 = 2 **et** 38 = 1, et
  toutes les autres sans compte ; son message liste les alertes comptées.
- **Preuves** (copie partie d'origin/main `e84b2072`, main `babaf401` fusionné) : `.\tests.ps1 TransverseAccueilCheck` rouge avant (1 échec,
  EXP-013 CA04), vert après (code 0, « comptées : 36 = 2, 38 = 1 »). Contre-épreuves, défaut réinjecté puis retiré (fichier revenu sans
  différence) :
  - une requête en échec servie avec un compte 0 (`nombre = 0` dans le `catch` de `LectureAlertes.LireAsync`) : **rouge** EXP-013 CA04 ;
  - l'alerte 38 revenue à sa requête d'avant REF-001 (`v2.MENU_*`, texte de `e67b938f`) : **rouge** EXP-013 CA04 (« comptées : 36 = 2 »).
  `.\compiler.ps1` : 0 ; `.\tests.ps1 TransverseRecommandesCheck` et `TransverseReglagesCheck` : 0. Les 12 commits d'origin du 21-22/12 :
  voir `transverse-recommandes.md`, section « Lot 30 ».

## Recapture sur les données de dev au modèle neuf (lot 31, 22/12/2026)

`.\verifier-copie.ps1 -Compte arthur.lepley` : application et serveur de la copie du lot 31 (`main` f7d285ab, lot 30 compris, donc la
lecture des menus par `ref.*`), base de dev **après l'import du modèle neuf** (`phase-3-bilan.md` § 0), bureau caché, `RIGV3_ETAT` copié,
agent de test `arthur.lepley` (thème sombre de son profil ; pas `ADMINSINTES`). Images relues :

- [lot03-16-accueil-chiffres](captures/lot03-16-accueil-chiffres.png) — **chiffres** lus de la base : « 117 dossiers attendent » ; widget
  Performance sans « exemple » : « Dossiers traités 0 », « Hors délai légal 15 », « 6 en cours » ; Délais à tenir 20 (15 en retard),
  Ordonnances à signer 39, Arrivées 3 (dont le pli du jour du lot 31), Mes tâches du jour 10.
- [lot03-17-cloche-alertes](captures/lot03-17-cloche-alertes.png) — **alertes** : cloche « 1 » orange → « Mes alertes · 1 non lue » :
  « Livraison 2026.1 : l'accueil lit les chiffres du greffe », 18/12/2026 21:03, « Marquer comme lue » et « Marquer comme traitée » (alerte
  déposée au lot 3 ; non touchée ici).
- [lot03-18-menu-dca](captures/lot03-18-menu-dca.png) — **menu** par la barre du bas, volet DCA « 50 en attente » : Ordonnances
  présidentielles, Chiffres d'un dossier (2), Bilans en rejet (48), Injonctions et Relances comptes annuels, Comptes annuels ; aperçu
  « 48 en attente · Bilans non numérisés 48 ». Rien de grisé : sur ces données, `soc.Fonction` n'a pas les codes `PROC_…` du menu (constat
  du lot 21, inchangé).

Observé, hors de ce lot : sur l'accueil d'`adminjouguet` (même session), le chiffre « 0 » du widget Arrivées est coupé en haut (il se lit
« U ») ; le « 3 » d'`arthur.lepley`, avec son histogramme, est entier. Composant du nouvel accueil (`web\src\accueil\nouveau`), non
diagnostiqué ici.

## Lot 40 (22/12/2026) : les alertes d'agent rangées dans `tra.AlerteAgent` — écart au modèle cible

**Pourquoi.** Objection du juge final : `AlertesDesAgents` lisait et écrivait `v2.ALERTE_UTILISATEUR`, une table du domaine « référentiels »
(plafond 0 de LecturesV2Check) que le modèle cible range en **archive** (`docs\reconstruction\modele-v3\modele-cible.md`, « Les 17
référentiels sans lecteur » : « Vide dans RIG_DEV et sans écran V3 : les alertes de la V3 sont calculées, pas rangées »). Aucune table V3
ne tenait les alertes d'un agent (seule `soc.AlerteExploitation`, EXP-013, par greffe).

**Ce qui change** : `Base\migrations\TRA-018_alertes-agents.sql` crée `tra.AlerteAgent` (`Id`, `IdCompte` → `soc.Compte`, `Libelle`
nvarchar(1024), `Categorie` Information | Warning | Erreur, `CreeeLe`, `LueLe`, `AcquitteeLe`, `IdActualite` vers `commun.NEWS_RIG` sans clé
étrangère : table de la base commune recopiée, hors du modèle neuf ; index `IdCompte, AcquitteeLe, CreeeLe`). `AlertesDesAgents` la lit, la
marque, l'acquitte et y dépose (`DeposerAsync(cn, tx, idCompte, …)` : l'agent V3, plus son numéro V2). Routes, écran, pont et journal
des gestes (famille `alerte-agent`, mêmes verbes et objet) inchangés. `ModeleV3Check` → 0 (types, clé primaire, clé étrangère indexée,
colonnes nommées par le code).

**Écart au modèle cible, à valider** (R. VILAIN, auteur du modèle) : une alerte de TRA-018 **se range**, elle ne se calcule pas. Un geste
la dépose pour un agent (comme `RelaisAlerte.CreeAlerteUtilisateur` de RIG v2 ou une actualité de livraison) ; l'agent la lit, la remet non
lue, l'acquitte : ces dates n'existent que rangées. Rien n'est repris de `ALERTE_UTILISATEUR` (archive, vide dans RIG_DEV) ; RIG v2 et la V3
ne partagent plus leurs alertes pendant la coexistence (avant, la V3 acquittait les lignes de RIG v2).

**Bancs.** `TransverseAccueilCheck` pose les alertes du jeu dans `tra.AlerteAgent` (mêmes identifiants, l'agent par `soc.Compte`) et ne
crée plus `v2.ALERTE_UTILISATEUR` : une lecture restée sur `v2` planterait. TRA-018 CA01 à CA05 restent cités, mêmes attentes, lues dans
`LueLe` / `AcquitteeLe`. `TransverseArriveesCheck` pose `ARRIVEE_NB_EX_BDXNUM` dans `soc.Reglage` (lot 40 : `PlisArrivee` ne lit plus
`v2.PARAMETRAGE`) : TRA-004 CA06 attend toujours 2 exemplaires du bordereau. Résultats : `.\tests.ps1 TransverseAccueilCheck` → **0**
(35 contrôles), `TransverseArriveesCheck` → **0** (55), SQL privé 14340 ; `LecturesV2Check` : « référentiels » à 0 lecture (plus de
`ALERTE_UTILISATEUR`, `COMMUNE`, `PARAMETRAGE`), voir `transverse-references.md`, section « Lot 40 ».

**À l'écran** (`.\verifier-copie.ps1 -Compte arthur.lepley`, données neuves sur le SQL privé 14340 : RIG_DEV recopié en lecture seule et
importé au modèle neuf ; bureau caché ; la copie de dev partagée n'est pas touchée). Deux alertes déposées en SQL pour `arthur.lepley`
(`soc.Compte` 241) : la cloche compte « 2 » en rouge ; ouvrir la première la déplie et la marque lue (« 1 non lue », cloche orange ;
`tra.AlerteAgent.LueLe` posée, journal « a modifie » 1) ; « Marquer comme traitée » sur la seconde la retire (« 0 non lue » ; `AcquitteeLe`
posée, journal « a valide » 2). En sombre, une troisième non lue en tête, la lue en dessous, l'acquittée absente.
Captures : clair [`lot40-01-alertes-clair.png`](captures/lot40-01-alertes-clair.png), sombre
[`lot40-03-alertes-sombre.png`](captures/lot40-03-alertes-sombre.png).
Constat en route, hors de ce lot : deux `verifier-copie.ps1` lancés en même temps ont pris le même port (5101, choisi avant que le serveur
écoute) et le second a remplacé le serveur du premier ; repassé sur un autre port, rien arrêté chez l'autre copie (signalé au chef).
