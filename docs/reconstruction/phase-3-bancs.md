<!-- fix-ok: notice écrite en plusieurs temps : passe 1 au lot 19, passe 2 (code) au lot 25 -->
# Phase 3 — les bancs rouges d'avant le plan (lot 19, plan-78e3a1ea)

18/12/2026, poste d'arthur.lepley, copie de `D:\Sources\MaquetteV3` sur `origin/main` (`d0f45599`), sans le travail
des autres lots du plan. Chaque banc rouge est pris à sa cause : défaut du code, banc qui figeait une donnée de RIG_DEV
ou une ligne de la V2 devenue fausse, ou dépendance du poste. Rien n'est desserré : un banc corrigé l'est par la donnée
ou la source qu'il relit aujourd'hui, et son contrôle garde sa force (contre-épreuves ci-dessous).

## La mesure

| | Commande | Résultat |
|---|---|---|
| Avant | `.\tests.ps1` | code 1 : 82 bancs, **16 rouges** — les mêmes que le lot 11 : JarvitelDecisions, NomMetier, NumerotationSeries, ParcoursComplet, RechercheNationale, RechercheNationaleRoute, RecopieDroits, RecopieFiches, SocleAiguillage, SocleCourriels, SocleIdentite, SoclePassage, SoclePreferences, SocleSupervision, Validite, VisibiliteRecherche |
| Après | `.\tests.ps1` | code 1 : 82 bancs, **5 rouges**, chacun ci-dessous : NumerotationSeries (1 échec), ParcoursComplet (27 ; **26** rejoué seul après la correction de la sonde fiche client), SocleIdentite (2), SoclePassage (1), SocleSupervision (1). Tous les autres verts, dont EcransGeneresBase, EcransMainBase, les six Recopie*, ChatJarvitel et WebVitest |
| Après | `.\compiler.ps1` | code 0 (application, serveur, TypeScript) |

## Corrigés

| Banc | Cause (fichier:ligne) | Nature | Geste | Preuve |
|---|---|---|---|---|
| JarvitelDecisionsCheck | deux types `EchangeJarvitel` : le contrat (`Contrats\Socle\Jarvitel.cs:32`) et l'historique des conversations, ajouté le 17/12 (`Pont\HistoriqueJarvitel.cs:13`, conv-2674). Le banc ne compilait plus (CS0104, `Program.cs:118`), et **le pont `Pont\FilJarvitel.cs:9-12` lisait les signalements avec le type de l'historique** : l'écran « Mes échanges » recevait des fils sans suivi ni état | défaut du code | le type de l'historique s'appelle `ConversationJarvitel` (seul fichier qui l'emploie) ; contrôle ajouté au banc : le pont rend à l'écran le fil avec son suivi, son état et sa révision | rouge (CS0104) → vert ; contre-épreuve : `FilJarvitel` remis sur le type de l'historique → le nouveau contrôle rougit |
| NomMetierCheck | `web\src\ecrans\analyseDca\PanneauAnalyseDca.tsx:51` et `:66` choisissaient l'écran du panneau par la chaîne `PROC_DCA` ; seul l'aiguillage décide par le code | défaut du code | `web\src\plan\Aiguillage.tsx` pose `avecAnalyseDca` (code `PROC_DCA`) ; `EcranGenere` → `FormeSaisie` le transmettent ; le panneau ne lit plus le code. Test ajouté dans `Aiguillage.test.tsx` (comptes annuels et son jumeau) | rouge (1 échec) → vert ; `npm run typecheck` 0 ; vitest 45 fichiers, 244 tests verts ; contre-épreuve : prop retirée de l'aiguillage → le test rougit |
| NumerotationSeriesCheck (2 des 3 échecs) | (a) **JRCI**, série de rôle née dans RIG_DEV le 09/12/2026 (CODE_AFFAIRE `CIEXECPV` « Exécutoire PV de non contestation », NUMERO_METIER 2026 : 21) ; la liste des stories du banc (`Program.cs:416`) ne l'avait pas. (b) **NUM-021 CA02** : `DossierRCS.cs:2138` (« numOrdre = 1 ») a changé avec la PR 1626 de la V2 (« #2440 num ordre mention », 10/11/2026) : l'ordre des mentions part du plus grand du dossier (`_NumeroOrdreMentionSuivant`, `:2076-2084`), la règle de la V3 | donnée RIG_DEV ; source V2 | JRCI rangé dans NUM-009 (**à recaler sur le carnet**, absent du poste) ; relevé recalé sur `DossierRCS.cs:2078` | JRCI désormais vérifié : la V3 continue 2026CI00022 puis 2026CI00023 comme la V2 (NUM-009 : 18/18) ; NUM-021 CA02 : 6/6 |
| RechercheNationaleCheck, RechercheNationaleRouteCheck, VisibiliteRechercheCheck, et la ligne PROC_VISIBILITE_RECHERCHE de ParcoursCompletCheck | moteur `127.0.0.1:9200` absent : le conteneur n'avait jamais été créé sur ce poste (aucune image, aucun volume) | dépendance du poste, avec son mécanisme | `.\recherche-nationale.ps1` (le mécanisme que les bancs nomment, code 3) : conteneur `rigv3-recherche` (OpenSearch 2.19.8, publié sur 127.0.0.1 seul, 2 Go), index `rig-national` chargé en 5 min 23 s par lecture seule de RIG_DEV, RIG_RECETTE et RIG_ST_ETIENNE_QUALIF : 8 515 769 fiches, égales aux COUNT SQL | code 3 → 0 pour les trois bancs ; ParcoursComplet 28 → 27 échecs. Le conteneur reste démarré (redémarre avec Docker) ; `.\recherche-nationale.ps1 -Arreter` l'arrête, l'index reste sur son volume |
| RecopieDroitsCheck | RIG_DEV a changé : (a) les rôles « FACT : RELCLI » et « FACT : GPC » donnent désormais **toutes** les fonctions de comptabilité ; le banc cherchait une fonction « qu'aucun rôle ne donne » (`Program.cs:126`, `:130`) et plantait (`ArgumentNullException`, `Program.cs:145`). (b) Des comptes Amitel récents (275, 276) ont les plus grands numéros : le compte du « refus de la V2 » devenait un compte Amitel, que le responsable ne gère pas (« Ce compte n'existe pas, ou il est géré par Amitel », `ServiceComptes.cs:284`) | donnée RIG_DEV | la condition porte sur le **compte** du banc : aucun de ses rôles ne donne la fonction (`SansRoleQuiDonne`), et les comptes modifiés par un geste sont gérables (`Gerable` : ni Amitel ni administrateur) | plantage → 1 échec (REC-005, caché derrière) → vert |
| RecopieFichesCheck | colonne apparue dans RIG_DEV : `CREANCE_END.CNEND_DEPLACABLE_CHOSES_FONGIBLES` (bit NOT NULL, défaut 0 ; 1 créance à 1 sur 196 722), laissée à la V2 sans raison | donnée RIG_DEV | migration `Base\migrations\REC-014_creance-deplacable.sql` (colonne `DeplacableChosesFongibles`, même type et défaut que la V2) et correspondance `Serveur\Recopie\FichesV3.cs:181`. **À valider** : aucun code de la V2 de ce poste ne cite encore cette colonne | rouge (1 échec) → vert |
| SocleAiguillageCheck | le code de la V2 (historique récupéré le 02/12/2026) a 4 chemins de création d'affaire de plus (RSM d'Infogreffe, maintenance de la facturation, ventilation et avoir global des comptes PC), un appel de plus dans `TpgDemandeTresor.cs` et un de moins dans `PROC_ISURV.cs` | source V2 | inventaire de `docs\reconstruction\socle-aiguillage.md` recalé (natures écrites ; « maintenance de la facturation » : usage à confirmer) | rouge (1 échec) → vert |
| SocleCourrielsCheck | le modèle `RELFACT` de RIG_DEV n'a plus d'expéditeur (`EMAILMOD_FROM` NULL). La V2 l'exige aussi (`OPE_EDIT_EMAILMODEL_ONE_CHOICE.Designer.cs:93`, MetierObligatoire) : le banc ne comptait que deux des trois champs obligatoires de la V2 | donnée RIG_DEV | l'expéditeur rejoint la liste « à compléter comme en V2 » (`Program.cs:720`) ; une adresse mal formée reste un refus | rouge (1 échec) → vert |
| SoclePreferencesCheck | le code de la V2 a 8 écrans de plus avec des raccourcis (PROC_BORDLRAR, CERTIF, CJNREJ, FIMP, GPCCP, IA_DCA, ORDOTPG, PARAMETRE), et des lignes classées à la main ont bougé (`FORM_GCOM.cs` 94 → 101, `TreeViewTabLot2.cs` 1250 → 1494) | source V2 | `tests\SoclePreferencesCheck\inventorier_touches_v2.py` : les 8 noms (libellé de RIG_DEV ou titre de la fenêtre, source en commentaire), 2 motifs et 3 lignes lues à la main, 2 lignes recalées ; `Pont\InventaireTouchesV2.cs` régénéré (203 lignes, 85 écrans ; aucune action d'une touche existante ne change) | rouge (2 échecs) → vert |
| ParcoursCompletCheck, ligne PROC_FCLIENT | la sonde `tests\ParcoursCompletCheck\Sondes\FicheClient.cs:60` attendait la demande GCLIENT à l'état V ; depuis le lot 54 du plan-0b5d53ce (15/12/2026), l'écrivain la clôt **qualifiée** (Q) comme la V2 (`Serveur\Socle\EcransMain\EcritureClients.cs:342-346` ; RIG_DEV 9 sur 9 à Q ; `tests\EcransGeneresBaseCheck\Jeux\Apres\PROC_GCLIENT.gestes:32` l'exige déjà) | banc figé sur une donnée devenue fausse | la sonde attend Q | ligne rouge (« 0 demande ») → verte ; ParcoursComplet 27 → 26 échecs |
| ValiditeCheck | le banc lisait deux formes du code devenues anciennes : le bouton Valider passe par `onValider` (scellement, 07/12, `web\src\plan\Etapes.tsx:183`) et `ValiderDossier` refuse aussi un dossier du greffe (17/12, `Pont\PlanTravail.cs:2572`). Les deux garde-fous tiennent | banc figé sur une forme du code | les deux expressions suivent la forme actuelle, mêmes exigences (`disabled={n > 0}`, refus si `TousLesDefauts().Count > 0`) | rouge (2 échecs) → vert ; contre-épreuve : `disabled={false}` et refus retiré → 2 échecs |

## Encore rouges

| Banc | Cause (fichier:ligne) | Nature | Geste | Ce qui le rend vert |
|---|---|---|---|---|
| NumerotationSeriesCheck (1 échec) | le `GENERER_NUMERO` déployé dans RIG_DEV n'a pas le correctif V2 « 1583 - Correctif NOCOUNT OFF » (commit `e806f8fee` du 11/09/2026, branche Development) : 5 lignes d'écart, le commentaire et `SET NOCOUNT OFF` (comparaison `OBJECT_DEFINITION` de RIG_DEV ↔ `GENERER_NUMERO.sql`, `Program.cs:201-205`) | donnée (déploiement de RIG_DEV) | aucun : ce poste n'écrit pas sur SQL-DEV | déployer `GENERER_NUMERO` de Development sur RIG_DEV (DBA) |
| SoclePassageCheck (1 échec) | le carnet `C:\Users\raphael.vilain\Documents\Autowin\refonte-rig\carnet` est absent de ce poste (décision du chef) | carnet | l'absence plantait le banc (`DirectoryNotFoundException`, `Program.cs:547`) et cachait **2 échecs** : `docs\formation\ecrans-par-metier.md` et `libelles-qui-changent.md` périmés (menu renommé depuis le 14/12). Le contrôle du carnet est maintenant un ÉCHEC nommé, le reste se joue ; les deux fiches sont régénérées par le mode du banc (`RIGV3_ECRIRE_FORMATION=1 .\tests.ps1 SoclePassage`) | rejouer sur le poste du carnet (`RIGV3_CARNET`) |
| SocleIdentiteCheck (2 échecs : CA08 et son jumeau compté 4/2) | `Base\migrations\REC-013_vidiged-base.sql:26` et `:30` (`VIDB_PWD_BD`, `VIDB_PWD_DIRECT`, lot 20 du plan-0b5d53ce, 04/12/2026) : deux colonnes de mot de passe, contraires à SOC-001 CA08 (aucun mot de passe dans la V3) ; `Serveur\Socle\EcransGeneres\TitreExecutoireV2.cs:324-346` les lit pour ouvrir VidiGED | **défaut du code**, non corrigé ici | aucun : le corriger, c'est choisir où vivent les identifiants VidiGED (configuration du serveur, authentification Windows du service…) ; ce choix d'architecture et de sécurité revient au chef ou à l'utilisateur | une migration qui retire les deux colonnes, et la lecture VidiGED branchée sur la solution choisie |
| SocleSupervisionCheck (1 échec, 10 blocs) | **8 blocs `catch` de l'analyse DCA** transforment une exception en verdict « je ne sais pas » sans journal technique (SOC-017 CA03) : `Serveur\Socle\AnalyseDepots\LecturePdf.cs:162`, `:226`, `:237` ; `MoteurAnalyse.cs:74`, `:146`, `:158`, `:182` ; `ReglesDca.cs:196`. **2 faux positifs** du détecteur (`tests\SocleSupervisionCheck\Program.cs:615-616`), qui ne suit pas un délégué : `EcrivainEcran.cs:561` et `AutomateCommandesWeb.cs:225` passent l'erreur à `signaler`, journalisé par `LogError` (`ModuleEcransGeneres.cs:125`, `AutomateCommandesWeb.cs:170`) | défaut du code (8) ; détecteur (2) | aucun : l'analyse DCA est le chantier en cours du plan-d1e0a60a (modifiée le jour même par d'autres fils) | journaliser ces erreurs (journal injecté dans `MoteurAnalyse`, `LecturePdf`, `ReglesDca`) ou ne capter que les exceptions attendues ; pour les délégués, un journal passé à la place du délégué, ou un détecteur qui suit l'appel |
| ParcoursCompletCheck (26 échecs) | **22 écrans générés Expresso** sans geste prouvé (bloc « fait » absent du jeu, ligne d'exemple seule, contrôle non déclaré, ou refus faute de donnée du jeu) : PROC_CENTRAVOC, CLIDIVSTATS, COMPTA_EDIT, COMPTA_IMPORT, COMPTA_RECHERCHE, CREANCESCLI, CREANCESREEDIT, EDIFIBEN, EXPERTBALANCE, EXPERTECRITURES, JTVA, MOULINETTEPC, PCCHANGEPYEUR, PCETAT, PCLENCAISS, PCREPART, RECAPPCPYEUR, RELCPTEPC, RELVEBOD, STATINTERNES, STATS, VERIFBASE — écrivains et jeux à faire (`Pont\EcransGeneres\Expresso*.cs`, `tests\EcransGeneresBaseCheck\Jeux\<PROC>.gestes`). **4 écrans faits main** : OUVERTURE_DOSSIER (voulu : la V2 n'a pas de geste à reproduire, la sonde le dit), PROC_PREMIERS_PAS et PROC_TOUCHES (écrans d'aide, ni lecture au serveur ni sonde), **PROC_CLOT** (erreur 500 du serveur à l'enrôlement sur saisine d'office, `tests\ParcoursCompletCheck\Sondes\Cloture.cs:429` → `EcranCloture.CreerEnrolementsAsync` ; ligne fautive du serveur **non localisée** dans ce lot ; le banc propre `EcransMainBaseCheck` est vert) | état de la construction (22 + 3) ; défaut possible non localisé (1) | aucun | les écrans Expresso de leurs domaines ; une sonde pour les écrans d'aide ; PROC_CLOT à rejouer avec le journal du serveur |

## Ce qui ne se fait pas depuis ce poste

- Écrire sur SQL-DEV (déployer `GENERER_NUMERO`) : interdit par le plan.
- Le carnet `R\carnet` : absent (décision du chef) ; JRCI est à y ranger dans NUM-009.
- La lecture de `EDI_GREFFE` (NUM-021) reste refusée au compte de ce poste, comme le dit déjà le banc (« RESTE »).

## Passe 2 — code (lot 25, 21/12/2026)

Le juge final du plan a refusé : `.\tests.ps1` complet rendait 1 sur main avec 14 bancs rouges. Ce lot traite les 7 qui viennent du
code ; les autres (ParcoursComplet, Actualites, CouvertureV2, Echanges, Editions, NumerotationSeries, SoclePassage) sont au lot suivant.
Copie partie d'`origin/main` (`39734fc6`), main (`84639461`) fusionné au départ (`64080f34` ; seul conflit :
`docs\reconstruction\couverture-v2\dependances-v2.md`, ligne de bilan de main et paragraphe de re-mesure d'origin gardés tous les deux).
Bisections jouées dans une copie séparée sur main, de `ee802df2` (réunion du lot 22, bancs verts) à `84639461`, une ligne
`ECHEC` du banc par signature.

| Banc | Rouge avant (commande, code, échecs) | Cause prouvée | Commit fautif | Correction | Vert après, contre-épreuve |
|---|---|---|---|---|---|
| GedCheck, SimuEdiCheck | `dotnet build tests\<banc>\<banc>.csproj` : code 1, `error CS0246` `Pont\FicheInformationsDossier.cs(329,16)` `ErreurServeur` introuvable | la fiche attrape `ErreurServeur` (défini dans `Pont\ClientServeur.cs:33`), fichier absent des deux `.csproj` | `731bbf4d` (conv-2937, origin), seul commit qui ajoute `catch (ErreurServeur erreur)` (`git log -S`) | `Pont\ClientServeur.cs` lié dans les deux `.csproj`, code de l'application inchangé | `.\tests.ps1 GedCheck` code 0 (avec EditionsGed et PersistanceGed), `.\tests.ps1 SimuEdiCheck` code 0 |
| SaisieCheck | même `CS0246` ; une fois compilé, code 1, **3 échecs** que la panne cachait | (a) « chaque saisie passe par l'historique » : 306 caractères entre `case "saisir":` et l'appel à `Saisir(` (choix du bloc sur la ligne principale), fenêtre du banc 300 ; (b, c) l'écran non maquetté posé dans un panneau : titre `rig-nonmaq__titre rig-zone__titre`, texte `{motif?.trim() ? motif : "Cet ecran n'est pas encore disponible."}` | (a) `731bbf4d` ; (b, c) `4f34b24f` (conv-2917, origin) — changements voulus | `ClientServeur.cs` lié ; `tests\SaisieCheck\Program.cs` : l'appel à `Saisir` cherché dans le corps du `case` (jusqu'au `case` suivant) ; les deux contrôles lisent le balisage du panneau, mêmes exigences | code 0. Contre-épreuves : `Saisir` remplacé par `Modifier` dans le `case` → rouge ; libellé remplacé par le code et motif par « ? » dans `EcranNonMaquette.tsx` → rouge 2 |
| EcransMainBaseCheck | sur main `84639461` : `.\tests.ps1 EcransMainBaseCheck` code 1, **9 échecs** (Commandes web : « Commande inaccessible pour cet agent ou ce greffe », « Contrôle impossible : la base du greffe ne fournit pas toutes les données nécessaires aux certificats ») | les données du banc précèdent deux règles voulues de NéoRIG : le contrôle de délivrance des certificats lit des tables que le jeu n'avait pas ; le contrôle d'accès exige le droit `PROC_COMMANDES_WEB` de l'agent et le greffe de la commande (`CMDWB_CODE_GREFFE`) | bisection : `daf4571d` vert → **`d814751b`** (conv-2961) 2 échecs ; `1f385ff7` 2 → **`53cce24f`** (conv-2961) 8 « Commande inaccessible » | déjà faite côté origin par **`f430466f`** (Raphaël VILAIN, 21/12, lot 1 plan-1a31064e : agent avec le droit, greffe de chaque commande, tables du contrôle de délivrance), absente de main ; elle y entre par ce lot. Aucun changement ici | copie du lot (main + origin) : code 0, 90 s |
| OngletsCheck | `.\tests.ps1 OngletsCheck` code 1, **27 échecs** « la pastille d'onglet de … a sa couleur (.rig-vonglet__verbe--…) » | la pastille colorée de l'onglet est remplacée par le dessin de son opération ; les règles `.rig-vonglet__verbe--<teinte>` sont retirées de `wwwroot\rig-accueil.css`, et `web\src\plan\Onglets.test.tsx` est réécrit dans le même commit : changement voulu, banc périmé | bisection : `4e6b0850` vert → **`0c7ca71e`** (conv-3004) rouge 27 | `tests\OngletsCheck\Program.cs` : chaque opération du menu (`MenuAccueil.Moments`) a son dessin dans `DESSINS_HAUT` (`web\src\accueil\nouveau\illustrationsBarre.tsx`, par son titre ou son domaine, règle de `cleOnglet`), et l'onglet passe par `cleOnglet(onglet.verbe)` | code 0. Contre-épreuve : clé `compta` renommée et `cleOnglet` retiré de `Onglets.tsx` → rouge 16 |
| SocleSupervisionCheck | `.\tests.ps1 SocleSupervisionCheck` code 1, **1 échec** SOC-017 CA03 sur 3 endroits : `BodaccAnnonces.cs:1028`, `EcrivainEcran.cs:565`, `AutomateCommandesWeb.cs:221` | les 8 `catch` de l'analyse DCA du lot 19 ne sont plus relevés (fichiers repris par le plan DCA le 19/12, dernier : `cb0c52be`). Les 3 restants ne perdent pas l'erreur : les deux premiers la passent au délégué `signaler` de l'appelant, qui fait `LogError` (`ModuleEcransGeneres.cs:152`, `AutomateCommandesWeb.cs:169`) ; le troisième la garde dans `erreurs`, écrite au journal technique après la boucle (`BodaccAnnonces.cs:1038-1040`). Le détecteur ne suivait pas ces détours | détecteur ; l'endroit BODACC vient de `731bbf4d` | `tests\SocleSupervisionCheck\Program.cs` (`Avalement`) : il suit l'erreur jusqu'au journal. (1) Délégué : chaque appel de la méthode passe à cette place un délégué qui journalise. (2) Liste : une boucle, dans sa portée et après le `catch`, journalise chaque élément. Deux témoins acceptés, deux jumeaux sans journal refusés | code 0. Contre-épreuve dans le code : les deux délégués vidés et la boucle BODACC sur `erreurs.Take(0)` → les 3 endroits nommés, rouge |
| SocleIdentiteCheck | `.\tests.ps1 SocleIdentiteCheck` code 1, **2 échecs** : SOC-001 CA08 et son jumeau (4 trouvées sur 2) | `Base\migrations\REC-013_vidiged-base.sql:26` et `:30` (`VIDB_PWD_BD`, `VIDB_PWD_DIRECT`), seules colonnes de mot de passe des migrations (`grep` sur `Base\migrations`) | `REC-013` (lot 20 du plan-0b5d53ce, 04/12) | **choix hors de ce lot, non corrigé** : voir ci-dessous | reste rouge |

### SocleIdentiteCheck : le choix à faire, et par qui

Constat (commandes de ce lot) :
- `grep -rln VIDB_PWD Serveur Pont Metier Contrats Outils Lanceur` → un seul lecteur : `Serveur\Recopie\ReprisePiecesNumerisees.cs:166`
  (`CatalogueAsync`, mot de passe déchiffré à la clé de RIG v2). Il n'est appelé que par la commande du jour J
  `RigV3.Transfert pieces --v3 … --greffe … --exploitation` (`Outils\Transfert\LigneDeCommande.cs:127`) et par deux bancs.
- À l'exécution, la V3 ne lit plus VidiGED : `Serveur\Socle\EcransGeneres\TitreExecutoireV2.cs` ne cite le catalogue qu'en commentaire
  (lignes 21-23), depuis le lot 1 du plan-e7d4ca9f.
- Ce lecteur a été écrit aujourd'hui par ce plan (`d00eac77`, Raphaël VILAIN, 21/12), qui est encore en cours (`f430466f`, `57758081`,
  `58059fb3` le même jour). Le catalogue est recopié de `COMMUN_RIG` par `RigV3.Transfert commun` (`Serveur\Recopie\RepriseCommune.cs`).

Retirer les deux colonnes, c'est décider **où la reprise des pièces prend le compte VidiGED au jour J** :
- **A** : `RigV3.Transfert pieces` lit le catalogue dans `COMMUN_RIG` de la V2 au moment du transfert. La V3 ne garde rien. Il faut une
  migration qui retire `VIDB_PWD_BD` et `VIDB_PWD_DIRECT`, `RepriseCommune` sans ces colonnes, et les jeux de `EcransGeneresBaseCheck`
  (`Program.cs:707`) et `SansV2Check` (`Program.cs:491`) à revoir. C'est du code seul.
- **B** : le compte Windows du service de transfert lit VidiGED, sans mot de passe nulle part. Le droit est à poser par l'exploitation
  d'Amitel sur chaque serveur VidiGED. Les colonnes sont retirées comme en A.
- **C** : le catalogue chiffré reste dans la V3 jusqu'à la reprise des pièces, puis `Base\v2\coupure.sql` l'efface. CA08 reste alors
  un écart accepté sur une base neuve, à écrire dans le banc avec sa date de fin.

Qui décide : Raphaël VILAIN (reprise V2→V3 et plan-e7d4ca9f, dont c'est le code du jour), avec arthur.lepley. En cas de B, l'exploitation
d'Amitel pose le droit. Ce lot ne l'a pas tranché : le code visé change aujourd'hui sous un autre plan, et A comme C engagent la sécurité
du jour J.

### Après

| | Commande | Résultat |
|---|---|---|
| Bancs du lot | `.\tests.ps1 <banc>`, un par un, sur l'état final (`f0f172bc` : main `f1da50b8` et origin `1e3c4d07` fusionnés) | GedCheck 0, SaisieCheck 0, SimuEdiCheck 0, EcransMainBaseCheck 0, OngletsCheck 0, SocleSupervisionCheck 0 ; SocleIdentiteCheck 1 (les 2 échecs CA08 ci-dessus, choix ci-dessus) |
| Compilation | `.\compiler.ps1`, même état | code 0 (application, serveur, TypeScript) |
| Contre-épreuves rejouées | copie séparée de `decd5f94` : clé `compta` renommée et `cleOnglet` retiré de `Onglets.tsx` ; délégué de `ModuleEcransGeneres.cs:152` vidé | OngletsCheck code 1, 16 échecs ; SocleSupervisionCheck code 1, endroit `EcrivainEcran.cs:565` nommé |

Commits du lot : `64080f34` (fusion de main), `e27e6519` (Ged, Saisie, SimuEdi), `6b2f059b` (Onglets), `cda77850` (Supervision),
`decd5f94` (reprise sur origin `1e3c4d07`, sans conflit), `f0f172bc` (fusion de main `f1da50b8`, lot 24, avant de rendre).
`dependances-v2.md` : le conflit de `64080f34` est revenu à la fusion de `f1da50b8`. Il était déjà tranché dans main par le lot 24
(`9a62679a`, re-mesure 110 ; 63 / 27 / 0 / 20) : version de main prise telle quelle. `CouvertureV2Check` est le banc du lot suivant.

### Intégration dans main (lot 28, 21/12/2026)

Le contrôle final d'Autowin avait refusé le lot 25 à tort : son travail est resté sur `autowin/recovery/run-2acb3fbadf24-1`
(`c992eee2`). Le lot 28 le fait entrer tel quel, sans retoucher ses commits. Copie partie d'origin `7648ba37` (3 commits de plus
qu'en `1e3c4d07` : `dc78ff1e`, `133588a4`, `7648ba37`), puis fusion **`071de2a5`** de `c992eee2`, qui contient main `f1da50b8`.
Aucun conflit (`git merge-tree --write-tree` d'abord, puis la fusion). Contrôle : `git merge-base --is-ancestor c992eee2 HEAD` → 0.

Rejoué sur `071de2a5`, un banc après l'autre :

| Commande | Code | Détail |
|---|---|---|
| `.\compiler.ps1` | 0 | application, serveur, TypeScript |
| `.\tests.ps1 GedCheck` | 0 | EditionsGedCheck 31 contrôles, GedCheck, PersistanceGedCheck |
| `.\tests.ps1 SaisieCheck` | 0 | |
| `.\tests.ps1 SimuEdiCheck` | 0 | |
| `.\tests.ps1 EcransMainBaseCheck` | 0 | 745 OK, 0 échec, 119 s |
| `.\tests.ps1 OngletsCheck` | 0 | |
| `.\tests.ps1 SocleSupervisionCheck` | 0 | SOC-017 et SOC-011 |
| `.\tests.ps1 SocleIdentiteCheck` | 1 | les 2 échecs SOC-001 CA08 et son jumeau (4 trouvées sur 2), et rien d'autre : le choix A/B/C ci-dessus, non tranché |
| `npx vitest run src/accueil/nouveau/styles.test.ts src/accueil/nouveau/NouvelAccueil.test.tsx` (dans `web\`) | 0 | 22 tests ; le premier vient du lot 25, le second d'origin `133588a4` |
