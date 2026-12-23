<!-- fix-ok: notice écrite en plusieurs temps : passe 1 au lot 19, passe 2 (code) au lot 25, bancs restants et état final au lot 26 (section écrite, puis la suite complète ajoutée à la fin de son passage) -->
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

## Passe 2 — les bancs restants (lot 26, 21/12/2026)

Copie partie de main `c62d877d` (lot 28, qui contient origin `7648ba37`) : main était à jour au départ. Main `d512762f` (écran PROC_MJUD
par métier) est fusionné avant la suite complète (`23e7ca78`), sans conflit (`git merge-tree --write-tree` d'abord). Les sorties citées
sont celles des bancs de ce lot, rejoués un par un sur la copie.

### Corrigés

| Banc | Rouge avant (commande → sortie) | Cause prouvée | Correction | Après |
|---|---|---|---|---|
| ParcoursCompletCheck, PROC_SURVIP | `.\tests.ps1 ParcoursCompletCheck` → « Appliquer les traitements » : « Le serveur de RIG n'a pas rendu les lignes (500) ». Le banc rend maintenant l'exception du serveur : `SqlException : Invalid column name 'GDRG_DATE_FICHIER_PDF'` | `d00eac77` (R. VILAIN, 21/12) fait lire les pièces numérisées dans `v2.GED_RIG` (`Serveur\Socle\EcransGeneres\PiecesNumerisees.cs:31`). Le banc des jeux ajoute cette colonne et reprend la GED VidiGED **après** la garde qu'il prend pour le parcours (`RIGV3_BANC_GARDER`, `tests\EcransGeneresBaseCheck\Program.cs`, ancienne ligne 628) : le parcours jouait le titre exécutoire sur une GED sans la colonne. La présomption du juge sur `d00eac77` est juste ; `TitreExecutoireV2.cs` n'y est pour rien (inchangé) | la garde se prend juste avant les gestes, après la GED reprise et les pièces LRAR ; le parcours rend l'exception du serveur d'un geste d'écran généré (`tests\ParcoursCompletCheck\Program.cs`) | ligne verte ; `.\tests.ps1 EcransGeneresBaseCheck` code 0 (13 099 contrôles) |
| ParcoursCompletCheck, PROC_COMMANDES_WEB (écran fait main) et porte de Jarvitel | 403 « Commande inaccessible pour cet agent ou ce greffe. » | les données des deux sondes précèdent trois changements voulus : contrôle d'accès `53cce24f` (droit PROC_COMMANDES_WEB, `CMDWB_CODE_GREFFE`) ; contrôle de délivrance `6ac61261` (siège du dossier dans le ressort, sinon Valider demande de confirmer « Adresse de l'établissement introuvable », puis « hors ressort » : Grenoble est au ressort de 3801 dans les jeux) ; la sonde Jarvitel cherchait « refusé par l'agent » dans le JSON brut, où le pont écrit `refus\u00E9 par l\u0027agent` | `Sondes\CommandesWeb.cs` : `Acces(greffe)` et `Ressort(greffe)` (même alignement que `f430466f` pour EcransMainBaseCheck ; siège au Paradou, 13520) ; `Sondes\JarvitelMains.cs` les joue et lit la raison dans le JSON lu | `RIGV3_PARCOURS=PROC_COMMANDES_WEB` : 2/2 lignes vertes |
| ActualitesCheck | 1 échec « la tuile lit le dépôt partagé, et l'ensemence au premier démarrage » | banc figé sur une forme du code : depuis `918059d6` (conv-2907, 20/12) la lecture est `LireActualites()` (statique, contre les gels), même comportement | les mêmes exigences sur la forme actuelle | code 0 ; contre-épreuve : ensemencement retiré de `Pont\Accueil.cs` → code 1, même échec ; fichier remis |
| EchangesCheck, envoi LRAR | ne se construisait plus : `OraclePlieuse.proj`, 8 `error CS` (`DecoupageEnveloppe`, `VerifieLongueurMax`, `GetNumeroReferenceCourrier`, `IENV_CIP_REF_CLIENT_LENGTH`) | la V3 de l'envoi LRAR (20/12) reproduit RigPlieuse d'avant deux évolutions de RIG v2 (B. BENIER), présentes dans `Release/2026.6.2` et `Development` : `ddc54e7cd` (04/11, référence du pli) et `4a5abbc7e` (28/10, découpage des demandes mères) | référence du pli portée dans la V3 (`Serveur\Socle\Echanges\LrarEnvoi.cs`, requête `Editions` : rôle, n° indicatif, n° de gestion du dossier RCS, n° de demande ; rognée à 35 caractères, jamais le « / » ni les initiales) et dans l'oracle (`ProgrammePlieuse.cs`, d'après `DemandeEdition.cs:1124-1158` et `Importation.cs:195-231`). Cas ajouté : demande sans rôle, n° indicatif blanc → `2020B00020/XX` | les 4 plis identiques V2/V3, référence comprise |
| EditionsCheck et EchangesCheck : plantages | Editions : `Unhandled exception … LRAR 4435276 : extraction impossible` (code -532462766, aucune ligne ECHEC) ; Échanges : `KeyNotFoundException '1615738'` (`Demat.cs:135`) | une donnée absente de la copie de dev levait une exception qui arrêtait le banc et cachait la suite | Editions : une section qui lève est un échec nommé, les suivantes se jouent ; Échanges : la section démat s'arrête dès qu'un dépôt manque (l'échec reste) | Editions va au bout (684 contrôles) ; Échanges joue LRAR, BODACC et INPI |

### La copie de dev Docker, complétée

`dotnet run --project Outils\Repetition\RigV3.Repetition.csproj -- donnees-dev --fichier %LOCALAPPDATA%\RigV3\donnees-dev.json --completer`
(l'étape « données » de `.\donnees-dev.ps1 -Completer`, sans relancer le serveur partagé) → code 0 : « 66 lignes ajoutées à la copie, 60 à la
base V3, 6 rejetées de la base V3 » (871 s ; RIG_DEV lu en SELECT, rien écrit sur SQL-DEV). Cela ne suffit pas : la base V3 de dev a perdu
des lignes que sa copie a, et la complétion ne reprend que ce qui manque à la copie (`Outils\Repetition\CompleterCopie.cs`, en-tête).
Mesure sur 127.0.0.1,14330, lignes de `rigv3_rep_RIGDEV_20261204_110028` absentes de `rigv3_rep_RIGDEV_v3_20261204_110028` : EVENEMENT_PROCEDURE
5 680, INSTANCE 1 519, DEMANDE 546, DEMANDE_EDITION 237, PROCEDURE_COLLECTIVE 69, LRAR_INFOS 44 ; aucune n'est dans `rec.Rejet`. Exemple :
l'événement 1699317 dont l'imprimé LRAR 4435276 a besoin est dans la copie, pas dans la base V3.

### Encore rouges sur main — état final

Aucun n'est un défaut de l'application **prouvé et laissé** ; deux écarts à la V2 récente restent à porter (EchangesCheck), et 55 comparaisons
d'EditionsCheck ne sont pas tranchées : ils sont dits tels quels.

| Banc | Échecs | Cause (commande → sortie) | Nature | Qui peut la lever |
|---|---|---|---|---|
| ParcoursCompletCheck | 25 lignes (173/198 vertes) | **22 écrans Expresso** : `.\tests.ps1 EcransGeneresBaseCheck` → code 0 joue et relit leurs blocs dans sa séquence. Le parcours ne rejoue que le premier bloc « fait », hors séquence (limite écrite en tête de son `Program.cs`) : 13 écrans (COMPTA_EDIT, JTVA, EXPERTBALANCE, RELVEBOD, EDIFIBEN, STATS, STATINTERNES, VERIFBASE, PCETAT, PCREPART, COMPTA_IMPORT, CENTRAVOC, PCLENCAISS) agissent sans ligne de la base, « démonstration » (`Pont\EcranGenere.cs:229-230` ; l'écran État envoie les lignes de la base qu'il montre, `web\src\ecrans\formes\FormeEtat.tsx:104-112`) ; RELCPTEPC, PCCHANGEPYEUR, CREANCESREEDIT, RECAPPCPYEUR ont leurs blocs « fait » dans `Jeux\Apres` (joués après tous les autres) ; EXPERTECRITURES relit des lignes posées par la séquence ; CLIDIVSTATS et COMPTA_RECHERCHE ont un bloc « fait » qui ne déclare rien à relire ; CREANCESCLI et MOULINETTEPC n'ont aucun bloc « fait » (écriture non prouvée). **OUVERTURE_DOSSIER** : « Ouvrir » n'a pas de geste RIG v2 (la sonde le dit). **PROC_PREMIERS_PAS, PROC_TOUCHES** : écrans d'aide sans lecture du serveur ni sonde | jeux du banc (`tests\EcransGeneresBaseCheck\Jeux`) et règle du parcours, pas le code de l'application | les lots Expresso (jeux à compléter, plan-0b5d53ce) ; R. VILAIN et arthur.lepley : garder OUVERTURE_DOSSIER au menu, et une sonde ou une exception pour les écrans d'aide |
| EchangesCheck | 5 | **démat** : « les 14 dépôts du jeu sont dans la copie de dev (trouvés : 12) », manquent 1615738 et 2700727 (`DEMAT_DCA` de la copie) ; **INPI** : « acte 1956558 de la répétition présent dans la copie », absent. Les deux jeux ont été tirés de la copie de dev d'un autre poste (19-20/12). **BODACC** (2) : l'oracle se construit désormais avec `BodaccCbcEdiSortant.cs` (V2 `df33255ff`, 13/11, PR 1641 : annonces CBC hors du fichier C) et la V3 diffère de la V2 actuelle (« ligne 21, caractère 31 ») ; `grep CBC Serveur\Socle\Echanges` : rien. **Retours LRAR** : l'oracle ne se construit pas sur la V2 depuis `1e3f39e7c` (07/10, PR 1227 « renvoi pli perdu », `LrarInfo.cs:396`) : la comparaison n'est pas jouée | démat, INPI : donnée de la copie de dev ; BODACC : **écart de code**, évolution V2 non reproduite ; retours : oracle à mettre à jour, reprise du renvoi non tranchée | démat, INPI : élargir `Outils\Repetition\DonneesDev.cs` à ces dépôts et cet acte puis `-Completer`, ou rejouer sur le poste de R. VILAIN ; BODACC et retours LRAR : R. VILAIN (plan-e9308773, lots 5 et 6) |
| EditionsCheck | 353 sur 684 | 284 échecs disent « absent de la base V3 » (base V3 de dev, ci-dessus) ; 14 viennent du poste (`C:\RIG\Reda\3801\Editions` absent : « Gabarit REDA absent pour ce greffe » ; décision 449921 et facture de la demande absentes) ; **55 comparaisons V2/V3 non tranchées** : factures 17, bordereaux CDCA 16, `LOT2_ENVOI_FORMA_RCS` 15, Kbis 7 (exemple : bordereau 4448513, demande 7072426 et son dossier présents dans la base V3, « Personne » vide côté V3) | base de dev ; 55 non prouvées | refaire la base V3 de dev (`.\donnees-dev.ps1 -Refaire`, efface les préférences des agents de ce poste : décision d'arthur.lepley) puis rejouer ; les 55 restantes : plan des éditions (plan-e7d4ca9f, R. VILAIN) |
| CouvertureV2Check | 3 | l'inventaire (relevé du 19/12, plan-72560f4a) ne connaît pas 33 codes PROC_, 2 projets, 77 maquettes Crystal des sources V2 de ce poste (serveur au 02/12). Première apparition dans `origin/Development` (`git log --diff-filter=A` / `-S`) : `Expresso_EtatTresor_NET.rpt` 14/09 (`9ad513147`), PROC_ARTCAT 30/09, PROC_DIAG_SDCA 09/10, PROC_BORCOR 30/10, PROC_CERTIF 10/11, EdiRsm et EdiSerpent 16/11, PROC_BORDLRAR 17/11, PROC_FIMP 24/11 : l'inventaire a été relevé sur une copie de RIG v2 antérieure au 14/09 | documentation, pas code | relever l'inventaire sur la V2 de référence (`Release/2026.6.2`) : R. VILAIN (plan-e7d4ca9f), après mise à jour de son `D:\RigApplication` |
| NumerotationSeriesCheck | 1 | « le GENERER_NUMERO déployé dans RIG_DEV est celui de la source code_v2, au caractère près » : la source contient `e806f8fee` (11/09, « 1583 - Correctif NOCOUNT OFF après les SCOPE_IDENTITY », 5 lignes), présent dans `Release/2026.6.2` et `Development` (`git merge-base --is-ancestor` → 0) ; la procédure de RIG_DEV ne l'a pas | déploiement de RIG_DEV | DBA d'Amitel (ce poste n'écrit pas sur SQL-DEV) |
| SoclePassageCheck | 1 | « SOC-022 CA01 : sur le carnet réel -- `C:\Users\raphael.vilain\Documents\Autowin\refonte-rig\carnet` est absent de ce poste ». Passage de ce lot : 5 échecs, dont 4 issus de SOC-025 CA04 « durées instables : 6901 (656,8 s contre 100,5 s en moyenne) » : 3e répétition en 21 min contre 2 min 49 pour la 1re, SQL de dev chargé par deux SoclePassageCheck (un autre fil, 16:30) et la complétion de la copie | carnet absent ; charge du poste | rejouer là où est le carnet (`RIGV3_CARNET`), seul sur le SQL de dev |
| SocleIdentiteCheck | 2 | SOC-001 CA08 (`VIDB_PWD_BD`, `VIDB_PWD_DIRECT` de REC-013) | choix de sécurité du jour J | R. VILAIN et arthur.lepley (choix A/B/C, passe 2 ci-dessus) |

Le découpage des demandes mères (`4a5abbc7e`) n'est pas reproduit par la V3 et ne rougit aucun banc : il ne joue que pour un greffe où le
paramètre plieuse `IMPORT_LOT2_DECOUPAGE_MERE_ACTIF` vaut 1 (`DecoupageEnveloppe.cs:25-30`). Ce paramètre est dans `COMMUN_RIG`, que le
garde-fou de ce poste traite comme une base de production : non lu ici. L'oracle le dit inactif et lèverait s'il était joué.

### La suite complète (21/12/2026, sur `23e7ca78` puis `3008879f`)

`.\tests.ps1` sur la copie à jour de main a été arrêté par la limite de 2 h des tâches de fond de ce poste, pendant SoclePassageCheck
(92 bancs passés en 2 h). La fin de la liste (SoclePassageCheck à VisibiliteRechercheCheck, puis `.\tests.ps1 Vitest` et `.\tests.ps1 Node`)
a été jouée banc par banc dans la foulée. Le SQL de dev était partagé tout du long avec d'autres fils (SoclePassageCheck de
`run-5e8d65c29540-1`, RecopieTransfertCheck de `lot2-main`, RecopieRepriseCheck : `Get-Process *Check`, SQL Docker à 200-257 % de processeur).

Elle a fait apparaître des rouges hors de la liste du bilan. Chacun est rejoué sur une copie propre de main `d512762f` (sans ce lot) :

| Banc | Rouge (suite complète) | Sur main propre | Cause prouvée | Correction (ce lot) | Après |
|---|---|---|---|---|---|
| CharteCheck | 1 « le bloc de la fenêtre porte la roue « Paramètres », qui ouvre l'écran par le code du C# » | même échec | banc figé sur une forme du code : `f1da50b8` (lot 24, 21/12) écrit `EcranParametres.Code) { EcritureCourrier = … }` dans `Pont\PlanTravailVue.cs:401` ; le banc cherchait le texte `EcranParametres.Code);` | même exigence, les deux formes (`tests\CharteCheck\Program.cs`) | code 0 ; contre-épreuve (la vue passe un autre code) → rouge |
| ApercuEditionCheck | 6 (« Visualiser » d'une minute : `pdf, 0 octets` …) | mêmes 6 | bisection sur origin : `ccaafea7` vert → `39734fc6` (fusion de **`58059fb3`**, plan-e7d4ca9f lot 5) rouge. Depuis ce commit, la minute assemblée par Word est renvoyée au serveur (POST, `Pont\EcranGenereEditions.cs`, `DocumentEditionAsync`) ; le faux serveur du banc répondait au POST par le paquet d'origine | le faux serveur rend la minute reçue, comme `ProductionV3.RangerMinuteAsync` ; contrôle ajouté : un POST pour l'édition 23 | code 0 (main propre et copie du lot) |
| RecopieRepriseCheck | plantage `SqlException 515` « Cannot insert the value NULL into column 'Quand' … JOURNAL_SANS_CLE_REC008 » | — | le banc copie `TOP (1234)` arrivées de son extrait de RIG_DEV, sans ordre, dans sa colonne `NOT NULL` ; RIG_DEV a des arrivées sans `ARRV_DATEHEURE` (36 dans la copie du 04/12) | l'échantillon ne prend que des arrivées datées (`tests\RecopieRepriseCheck\Program.cs:537`) | code 0 sur main propre (885 s) |
| LecturesV2Check | 7 plafonds dépassés (référentiels 216/206, dossiers RCS 824/787, procédures collectives 855/831, facturation 361/349, éditions et échanges 429/364, documents 103/81, lectures dynamiques 50/37) | mêmes 7 | banc né sur origin le 21/12 à 12:07 (`542fb7aa`, plan-ed72ac5b « la base V3 ne garde plus rien de l'organisation de RIG v2 ») : ses plafonds ont été mesurés sur origin, sans les lots de ce plan (TRA, SED), qui lisent le schéma v2 comme la règle 2 du plan le demande. Réunis dans main, chaque domaine dépasse | **non corrigé** : relever un plafond, c'est accepter ces lectures dans la dette du modèle neuf | R. VILAIN (plan-ed72ac5b) et le chef de ce plan : plafonds recalés sur main, ou lectures portées au modèle neuf |
| GelsCheck | 1 « l'attente du minuteur porte le nom de son gestionnaire Tick » | vert | dépend de la charge : vert seul sur main propre et sur la copie du lot | aucune | code 0 (copie du lot, rejoué seul) |
| RecopieTransfertCheck | 2, REC-001 CA06 (« -3422 écriture physique comptée par SQL Server ») | — | instabilité connue du plan (décision du lot 9 : compteurs d'index remis à zéro sous charge, vert au lancement suivant) | aucune | rejoué ci-dessous |
| SoclePassageCheck, VisibiliteRechercheCheck | plantage : délai SQL dépassé à la création de la base jetable (`Base\BaseJetable.cs:100`) | — | SQL de dev saturé par les autres fils | aucune | rejoués ci-dessous |

Bilan de la suite complète, bancs de ce lot compris :

| | Code | Bancs |
|---|---|---|
| Rouges, cause prouvée hors du code de l'application | 1 | ParcoursCompletCheck 25, CouvertureV2Check 3, NumerotationSeriesCheck 1, SocleIdentiteCheck 2, LecturesV2Check 7 (plafonds, décision) |
| Rouges, données de dev du poste | 1 | EditionsCheck 353 (dont 55 comparaisons non tranchées), EchangesCheck démat et INPI |
| **Rouges, écart de code restant** | 1 | EchangesCheck BODACC (évolution V2 `df33255ff` non reproduite) ; retours LRAR (oracle à mettre à jour sur `1e3f39e7c`, reprise du renvoi non tranchée) |
| Rouges d'environnement, rejoués | — | GelsCheck (vert seul), RecopieTransfertCheck, SoclePassageCheck, VisibiliteRechercheCheck (ci-dessous) |
| Verts | 0 | tous les autres, dont ActualitesCheck, EcransGeneresBaseCheck, CharteCheck, ApercuEditionCheck, WebVitest, NodeOutils |

Reprises des rouges d'environnement, une fois les autres fils partis (copie du lot, `3008879f`) :

| Banc | Reprise | Résultat |
|---|---|---|
| VisibiliteRechercheCheck | `.\tests.ps1 VisibiliteRechercheCheck` à 20:0x (deux fois plantée sur le délai de `CREATE DATABASE`, `Base\BaseJetable.cs:100`, tant que d'autres bancs tournaient) | **code 0** (64 s) |
| RecopieTransfertCheck | `.\tests.ps1 RecopieTransfertCheck`, 20:12-20:25 | code 1, **1 échec** REC-001 CA06 : « -1358 écriture physique comptée par SQL Server ». Le banc compte par `sys.dm_db_index_operational_stats` (`tests\RecopieTransfertCheck\Program.cs:261`), dont Microsoft écrit que les compteurs « sont remis à zéro chaque fois que les métadonnées du tas ou de l'arbre B sont rechargées dans le cache », « en particulier sous pression mémoire » (learn.microsoft.com, page de la vue, section « How the counters in the metadata cache are reset »). Un écart négatif ne prouve donc pas une écriture dans la V2 ; l'empreinte des 840 tables, elle, ne bouge pas. C'est l'instabilité déjà notée par le lot 9. Qui : le propriétaire de REC-001 (recopie), pour compter autrement (`sys.dm_db_index_usage_stats` que la même page recommande, ou l'empreinte seule) |
| SoclePassageCheck | `.\tests.ps1 SoclePassageCheck` lancé seul à 20:25 | **pas de résultat** : arrêté par moi après 96 min (son propre processus) pour libérer le SQL de dev, où il faisait échouer la création des bases du parcours. Le seul passage complet de ce lot (16:24, sous charge, 48 min) : 5 échecs, 1 carnet absent et 4 de durée instable |

Après la fusion de main `72ae96be` (`.\compiler.ps1` code 0), `.\tests.ps1 ParcoursCompletCheck` : 173/198 lignes vertes, les 25 rouges de la
liste ci-dessus ; PROC_SURVIP et les deux lignes Commandes web restent vertes.

Le critère « `.\tests.ps1` complet à 0 » n'est donc **pas tenu**, et le critère « seuls des rouges hors code » non plus pour EchangesCheck
(BODACC) et pour 55 comparaisons d'EditionsCheck.

Commits du lot : `636e2700` (parcours, Actualités, référence du pli, Editions), `5b37313a` (oracles BODACC et retours LRAR, démat),
`23e7ca78` (fusion de main `d512762f`), `3008879f` (CharteCheck, ApercuEditionCheck, RecopieRepriseCheck).

### Intégration dans main (lot 29, 21/12/2026)

Le contrôle final d'Autowin avait refusé le lot 26 pour les reprises de cette notice : son travail est resté sur
`autowin/recovery/run-2537bdd274fc-1` (`1563d3ba`). Le lot 29 le fait entrer sans retoucher ses commits. Copie partie d'origin `93396e37`
(règle d'Autowin quand main et origin divergent) : quatre commits de plus qu'au lot 28, dont `114904f0` (REF-001, référentiels au schéma
`ref`) et `529e1817` (RCS-001), de R. VILAIN. Fusion de main `e67b938f` : **`3d530dcb`**, trois conflits tranchés par contenu, les deux côtés
gardés (`Pont\MenuAccueil.cs`, `tests\MenuGestesCheck\Program.cs`, `Serveur\Socle\EcransGeneres\DestinataireDossierV2.cs` : signature
`(cn, tx)` de main, tables `ref` d'origin). Puis fusion de `1563d3ba` : **`076d3a02`**, sans conflit (`git merge-tree --write-tree` d'abord).
Contrôle : `git merge-base --is-ancestor 1563d3ba HEAD` → 0.

Réunir REF-001 et main a cassé trois lignes de bancs, corrigées à leur cause sans toucher aux commits du lot 26 :
- `a67de1ac` : l'écran « Dates de travail » (lot 5) lisait et écrivait `v2.DATE_TRAVAIL`, que REF-001 remplace par `ref.DateTravail`, la
  table que lisent les traitements (`EcrivainMentionsEnMarge`, `CreationNonInscritCommandesWeb`, `LectureEntreprisesRequi`). Portés :
  `DatesTravail.cs`, `LecteurDatesTravail.cs`, `PROC_GESTDATE.gestes`, `TransverseReglagesCheck`. Le jeu `Apres\PROC_ORDOJC` (main
  `e67b938f`) pose son greffier dans `ref.GreffierAssermente` ;
- `13a51567` : la sonde Commandes web du lot 26 posait le ressort du siège dans `v2.INFO_GREFFE`, `v2.COMMUNE` et `v2.TYPE_ADRESSE` ; le
  serveur lit `ref.InformationGreffe`, `ref.Commune` et `ref.TypeAdresse`.

Rejoué un banc après l'autre, seul sur le SQL de dev (`Get-Process *Check` avant chacun) :

| Commande | Code | Détail |
|---|---|---|
| `.\compiler.ps1` | 0 | sur `076d3a02`, `a67de1ac` et `13a51567` |
| `.\tests.ps1 ActualitesCheck` | 0 | `076d3a02` |
| `.\tests.ps1 CharteCheck` | 0 | `076d3a02` |
| `.\tests.ps1 EcransGeneresBaseCheck` | 0 | `a67de1ac`, 217 s. Avant : plantage « Invalid object name 'v2.DATE_TRAVAIL' », puis 4 échecs PROC_ORDOJC (`v2.GREFFIER_ASSERMENTE`) |
| `.\tests.ps1 TransverseReglagesCheck` | 0 | TRA-017 sur `ref.DateTravail` |
| `.\tests.ps1 ParcoursCompletCheck` | 1 | `13a51567` : 173 lignes vertes sur **200** (29 rouges avant `13a51567`). Les 25 rouges de la liste ci-dessus ; PROC_SURVIP et les deux lignes Commandes web vertes. Deux lignes nées après la mesure du lot 26, rouges par la règle du parcours : PROC_MODELES_COURRIERS (origin `93396e37`, conv-3050, écran en essai sans pont C# ni sonde, comme PROC_PREMIERS_PAS) et PROC_ORDOJC (main `e67b938f`, plan-2e5c5f29 lot 3 : son jeu n'est que dans `Jeux\Apres\`, le parcours exige `Jeux\PROC_ORDOJC.gestes`, `tests\ParcoursCompletCheck\Program.cs:409`) |
| `.\tests.ps1 ApercuEditionCheck` | -532462766 | plantage, deux fois ici (22:16 et 22:52) et une fois chez le chef sur `1563d3ba` : `MissingMemberException` « Could not get dispatch ID for Close (0x800706BA) », `Pont\AssemblageMinuteReda.cs:153`. **Word du poste plante** : journal Windows Application, événement 1000, `WINWORD.EXE`, module `wwlib.dll`, code 0xc0000005, décalage 0x6857ce, à 22:11:17, 22:26:32 et 22:56:57, un par passage (aucun les trois jours d'avant). Le code compilé par ce banc est celui de `3008879f`, vert à 19:03 (seul `Contrats\EcransGeneres\FicheEcran.cs` diffère, 5 lignes) ; Office, ses compléments et OneDrive n'ont pas changé aujourd'hui. Défaut vu en chemin, non corrigé ici : `Assembler` (`:153-156`) et `AssemblerAsync` (`:116`) n'attrapent pas `MissingMemberException` ; quand Word meurt, l'exception sort au lieu de « Word n'a pas assemblé la minute » |

Reste : Word de ce poste (Word lancé à la main, ou rejeu sur un autre poste, puis `.\tests.ps1 ApercuEditionCheck`) ; une sonde ou une exception
pour PROC_MODELES_COURRIERS (R. VILAIN et arthur.lepley, comme les écrans d'aide) ; un jeu `Jeux\PROC_ORDOJC.gestes` (plan-2e5c5f29). Les autres
lectures de main sur des tables qu'origin a portées vérifient d'abord que la table existe et ne plantent pas (`DescriptionGreffe.cs`,
`DonneesEdition.cs`, `ReferencesCommunes.cs`) : à porter avec les lectures de `LecturesV2Check` (décision de R. VILAIN, ci-dessus).

## Passe 3 — la suite complète après les lots 32 à 37 (lot 38, 22/12/2026)

`.\tests.ps1` complet rejoué sur `main` 9d292089, banc par banc avec les commandes de `tests.ps1`, seul sur le SQL de dev :
**code 1, 13 bancs rouges sur 114** (101 verts), `WebVitest` 2 320 tests et `NodeOutils` 22 tests verts. Le tableau des rouges, leur cause
prouvée et qui peut la lever est dans `phase-3-bilan.md` § 1.3 ; il remplace l'état des passes précédentes pour tout banc qu'il nomme.
Ce qui change depuis le lot 29 :

- **Levés** : `ModeleV3Check` (lot 33), `SansV2Check` et le 4e échec de `CouvertureV2Check` (lot 32), `TransverseAccueilCheck` et
  `TransverseRecommandesCheck` (lot 30), `ApercuEditionCheck` (Word a tenu : 63 s), et 5 des 6 bancs de copie que la mémoire du SQL de dev
  bloquait au lot 27 (6 144 Mo depuis le 22/12 ; de 2 656 à 3 368 Mo disponibles mesurés avant chacun) ; le 6e, `RecopieTransfertCheck`, va
  au bout et reste rouge pour une autre cause (d3fe8fcf). `SoclePassageCheck` est allé au bout (1 238 s).
- **Corrigés ici**, deux rouges venus de ce plan : le jeu `tests\EcransGeneresBaseCheck\Jeux\PROC_GESTDATE.sql` (libellés et anciennes dates
  perdus à la réunion du lot 32 : `EcransGeneresBaseCheck` 11 → 4 échecs) et la sonde `tests\ParcoursCompletCheck\Sondes\CommandesWeb.cs`
  (siège posé dans `rec.Adresse`, lu dans `rcs.Adresse` depuis d3fe8fcf : `ParcoursCompletCheck` 172 → 174/201).
- **Corrigé ici, la mesure** : `docs\reconstruction\phase-3-mesure.py` lisait aussi `tests\<banc>\binverif\`, la sortie de `tests.ps1`
  (31 Go après une suite) : plusieurs minutes, et un binaire périmé pouvait garder la citation d'un critère retiré du source. `binverif`
  rejoint `bin`, `obj` et `node_modules` dans ses exclusions ; même résultat, en 1,3 s (code 1, 44 stories sur 46, 256 critères cités sur 256).
- **Nouveaux rouges, tous d'origin** : `AnalyseDcaJarvitelCheck`, `RecopieTransfertCheck` et PROC_RCS_RAPP (RCS-004, d3fe8fcf) ;
  `TemoinsCheck` (c82c7d1e, base figée du poste à préparer) ; la fiche de formation de `SoclePassageCheck` (e67b938f, plan-2e5c5f29).
- **Effet de la suite sur la copie de dev partagée** : `AnalyseDcaStockageCheck` y a joué REF-002, RCS-002 à 004, PCOL-002, TRA-017,
  SED-900, TRA-900 et SOC-029 (11:02) ; `rcs.Identite`, `rcs.Adresse`, `rcs.Personne` et `rcs.ReglageDiligence` y sont à 0 ligne jusqu'au
  prochain import de `donnees-dev.ps1` (geste d'arthur.lepley). **Levé au lot 42** (passe 4).

## LecturesV2Check vert : les lectures v2 du plan inscrites, aucun plafond monté (lot 41, 22/12/2026)

Sur `main` 0812f3d4 (lots 39 et 40 dedans), `.\tests.ps1 LecturesV2Check` rendait le code 1, avec 6 échecs : dossiers RCS 748/706, procédures
collectives et audiences 782/743, facturation 362/349, éditions et échanges 428/364, documents 101/81, lectures dynamiques 41/35.
Le lot s'est fait en deux passes :
- **première passe** (fc6dab57) : 182 lectures inscrites et deux plafonds baissés. Il restait 1 échec, les lectures dynamiques (41/35) ;
- **deuxième passe**, sur la réponse du chef (msg-9b017202, option 1) : les 6 lectures dynamiques sont écrites en clair et 29 lectures
  inscrites. **Code 0, VERT** : « VERT : reste 367 fichiers qui lisent le schéma v2 — […] dynamiques 22 f./35 occ., hors inventaire 1 l. ».

`.\compiler.ps1` = 0.

Méthode. 191 lectures (fichier, table) du code manquent à la colonne « Lue par » de `docs\reconstruction\modele-v3\inventaire.md`
(relevé `LecturesV2Check --lecteurs`), dont 9 déjà inscrites. Pour chacune, on a relevé :
- sa table V3 (`modele-v3\modele-cible.tsv`) et l'existence de celle-ci dans `Base\migrations` ;
- le plus ancien commit qui pose `v2.<TABLE>` dans le fichier (`git log -S`), contrôlé pour les 191 : son diff ajoute la lecture, son parent
  ne l'a pas.

Les 29 lectures écrites en clair à la deuxième passe portent le commit qui avait posé leur lecture dynamique : son diff ajoute le nom de la
table, et son parent n'a pas le fichier (dernière sous-section).

### Lectures portées : aucune

Aucune des 78 tables lues n'a sa table V3 remplie par l'import :
- les cibles (rcs.Demande, rcs.Affaire, pcol.Instance, pcol.ProcedureCollective, pcol.Decision, edi.Edition, edi.Imprimante, doc.Document,
  fac.Facture…) ne sont créées par aucune migration ;
- les quatre qui existent ne reçoivent pas ces tables. soc.CourrielEnvoye (DEMANDE_EDITION_EMAIL, DEMANDE_EMAIL) et soc.Reglage
  (WEB_PARAMETRAGE) n'ont pas de règle d'import. soc.LigneSupprimee ne reçoit que les audiences (`Serveur\Import\ReglesLignesSupprimees.cs`).
  ref.InformationGreffe vient d'INFO_GREFFE, pas de PARAM_EDITIONS (`Serveur\Import\ReglesReferentiels.cs:414`) ;
- rcs.Personne, Identite et Adresse ne sont qu'une part de DEBITEUR_END, EXPRIMER, JUGE, MANDATAIRE et PARTIE, dont la table principale
  manque (rcs.PartieSurete, rcs.Demande, pcol.Magistrat, pcol.Mandataire, pcol.Partie) ;
- SED-008 et SED-009 gardent par choix le fichier dans v2.GED_RIG et le classement judiciaire dans v2.VIDIGED_*
  (`Base\migrations\SED-009_ged-greffe.sql`, en tête).

Aucun banc de fichier porté n'est donc à rejouer.

### Lectures inscrites de ce plan : 190, par domaine et par commit

| Commit | Plan, lot | RCS | PCOL | Fact. | Éd. | Doc. | Total | Tables |
|---|---|--:|--:|--:|--:|--:|--:|---|
| `5e62f6ae` | plan-78e3a1ea, lot 1 (SED-001, moteur commun des documents) | 1 | 4 |  | 3 | 2 | 10 | CODE_CLOTURE, CODE_SOLUTION, DEMANDE, DEMANDE_EDITION, GED_RIG, MAQUETTE, PARAM_EDITIONS, PROCEDURE_COLLECTIVE, TYPE_PC |
| `cfbaa5d3` | plan-78e3a1ea, lot 2 (TRA-001, TRA-002, TRA-021, demandes) | 6 |  | 2 | 5 |  | 13 | AFFAIRE, DEMANDE, DEMAT_CFEC_AJMJ, DEMAT_DAS, DEMAT_DCA, DEMAT_LIASSE_CFE, DEMAT_TRIBUNAL_DIGITAL_CREFO, ENCAISSEMENT, ETAT_DEMANDE, LIGNE_RAPP_GENE, VENTILATION |
| `95605c6b` | plan-78e3a1ea, lot 3 (TRA-003, chiffres de l'accueil) | 4 |  |  |  |  | 4 | DEMANDE, DEPOT_RCS, INSCRIPTION_RCS, LIGNE_RAPP_GENE |
| `ffdb7776` | plan-78e3a1ea, lot 4 (TRA-022, listes de référence) |  | 1 |  |  |  | 1 | PC_ETAT |
| `24255910` | plan-78e3a1ea, lot 5 (TRA-017, dates de travail) |  | 1 |  | 2 |  | 3 | NATURE_AFFAIRE, PARAM_EDITIONS, WEB_PARAMETRAGE |
| `2c9928e2` | plan-78e3a1ea, lot 6 (TRA-004, arrivées) | 4 |  |  | 3 | 1 | 8 | AFFAIRE, ARRIVEE, DEMANDE, DEMAT_DAS, DEMAT_LIASSE_CFE, GED_RIG, MAQUETTE, MODE_ARRIVEE |
| `fe9825c5` | plan-78e3a1ea, lot 7 (TRA-006, affaires) | 7 | 2 | 6 |  |  | 15 | AFFAIRE, ARTICLE_UTILISE, DEMANDE, ENCAISSEMENT, EXPRIMER, FACTURE, INSTANCE, PROCEDURE_COLLECTIVE, VENTILATION |
| `f1f92e18` | plan-78e3a1ea, lot 8 (TRA-009, lettres recommandées) | 3 |  |  | 6 |  | 9 | DEMANDE, DEMANDE_EDITION, LRAR_INFOS, MODELE_PROCESSUS, PARAM_LRAR_INFOS |
| `a89bb706` | plan-78e3a1ea, lot 9 (TRA-013, courriers) | 2 | 8 |  | 2 | 1 | 13 | COURRIER_JUDICIAIRE, GED_RIG, INSCRIPTION_RCS, INSTANCE, MANDATAIRE, MAQUETTE, MODE_PRESENTATION, PARAMETRE_EDITION, PARTIE, PROCEDURE_COLLECTIVE, TYPE_INS_RCS |
| `0188c0fe` | plan-78e3a1ea, lot 10 (TRA-015, entreprises et postes), dont 10 écrites en clair au lot 41 | 5 | 6 |  | 2 | 2 | 15 | AVOIR_INSCRIPTION, DEBITEUR_END, DEMANDE, SCANNER ; lot 41 : DEBITEUR_END, EDI_IM_DEBITEUR, EDI_IS_DEBITEUR, NON_INSCRIT, PARTIE, PREVENTION, PROCEDURE_COLLECTIVE |
| `d6989d61` | plan-78e3a1ea, lot 12 (SED-003, documents produits) | 1 |  |  | 6 | 2 | 9 | DEMANDE, DEMANDE_EDITION, DEMANDE_EDITION_EMAIL, DEMANDE_EDITION_SUPPRIMEE, GED_RIG |
| `3fb8b385` | plan-78e3a1ea, lot 13 (SED-004, impression) |  |  |  | 17 | 1 | 18 | DEMANDE_EDITION, GED_RIG, GROUPE_IMPRESSION, IMPRIMANTE_EDITION, IMPRIMANTE_PS, LOT, TAG_POSTSCRIPT |
| `97ef877f` | plan-78e3a1ea, lot 14 (SED-008, envoi par courriel) |  |  |  | 4 | 1 | 5 | DEMANDE_EDITION, DEMANDE_EDITION_EMAIL, GED_RIG |
| `ec428ec6` | plan-78e3a1ea, lot 15 (SED-009, GED du greffe) |  | 10 |  | 2 | 8 | 20 | DECISION_JUDICIAIRE, DEMANDE_EDITION, DEMANDE_EDITION_EMAIL, GED_RIG, INSTANCE, MESURE, PREVENTION, PROCEDURE_COLLECTIVE, TYPE_DECISION, VIDIGED_DJ, VIDIGED_HISTO, VIDIGED_INDEX, VIDIGED_PARAMETRAGE |
| `c6eb09d9` | plan-78e3a1ea, lot 16 (SED-017, lettres à facturer) | 4 |  | 1 | 1 | 1 | 7 | DEMANDE, GED_RIG, INSCRIPTION_RCS, MAQUETTE, RECLAMATION_REFUS_A_FACTURER, REGISTRE_AUTHENTIQUE, TYPE_INS_RCS |
| `e67579a7` | plan-78e3a1ea, lot 17 (SED-015, SED-016, outre-mer et purge), dont 19 écrites en clair au lot 41 | 7 |  | 4 | 23 | 4 | 38 | ARTICLE_UTILISE, BORDEREAU, DEMANDE, DEMANDE_EDITION, DEMANDE_EMAIL, DEMAT_CFEC_AJMJ, DEMAT_CFEC_AJMJ_VIDIGED, DEMAT_DAS, DEMAT_DCA, DEMAT_LIASSE_CFE, DEMAT_NOTIF, DEMAT_RSM, EVENEMENT_ATTENDU, EVENEMENT_ATTENDU_DETAIL, FACTURE, GED_RIG, INFO_DESTINATAIRE, LIGNE_EDITION, VENTILATION ; lot 41 : DEMANDE_EDITION_EMAIL, DEMANDE_EDITION_EMAIL_HISTO, DEMANDE_EDITION_HISTO, DEMANDE_EDITION_SUPPRIMEE, DEMANDE_EDITION_TRIBUNAL_DIGITAL, DEMAT_CFEC_DMNED, DOCUMENT_DOSSIER, ELEMENT_FUSION, EXPRIMER, INDUIRE, LETTRE_RECOMMANDEE, LIGNE_RAPP_GENE, MAQUETTE, PARAPHE, PRECISER_SELECTION, RECLAMATION_REFUS_A_FACTURER, REGISTRE_AUTHENTIQUE, SIREN_EN_LIGNE, VIDIGED_INDEX_TMP_OCR |
| `f1da50b8` | plan-78e3a1ea, lot 24 (TRA-013, courrier de la barre) | 1 |  |  | 1 |  | 2 | DEMANDE, DEMANDE_EDITION |
| **total** | | **45** | **32** | **13** | **77** | **23** | **190** | dont 161 à la première passe, 29 à la deuxième |

### Lectures du plan-2e5c5f29 : 21, à part

| Commit | Plan, lot | RCS | PCOL | Fact. | Éd. | Doc. | Total | Tables |
|---|---|--:|--:|--:|--:|--:|--:|---|
| `e67b938f` | plan-2e5c5f29, lot 3 (ordonnances du juge-commissaire) | 3 | 10 |  |  |  | 13 | CHEF_DEMANDE, CODE_AFFAIRE, CREANCE_TRANSITOIRE, DECISION_JUDICIAIRE, DEMANDE, DOSSIER_DEMANDE, INSTANCE, JUGE, PARTIE, PROCEDURE_COLLECTIVE |
| `95359899` | plan-2e5c5f29, lot 4 (ordonnances présidentielles) | 2 | 4 |  |  |  | 6 | DECISION_JUDICIAIRE, DEMANDE, DOSSIER_DEMANDE, INSTANCE, TYPE_DECISION |
| `2762c94e` | plan-2e5c5f29, lot 5 |  | 1 |  |  |  | 1 | NATURE_AFFAIRE |
| `025c4238` | plan-2e5c5f29, lot 7 |  |  | 1 |  |  | 1 | FACTURE |
| **total** | | **5** | **15** | **1** |  |  | **21** | |

Ces 21 lectures ne viennent pas de ce plan mais du plan-2e5c5f29 (MJUD par métier, ordonnances par lot, fil chef conv-931). Elles sont
arrivées sur main les 21 et 22/12, après le relevé. Elles sont inscrites avec leur vrai commit, comme l'en-tête du banc le prévoit pour le
travail d'un autre plan. Le chef l'a accepté (msg-9b017202). Sans elles, les procédures collectives restaient rouges (741 + 15).

Avec les 9 d'avant (plan-e7d4ca9f, lots 4 et 40 de ce plan), 220 lectures sont inscrites. Le banc les compte ainsi :

| Domaine | Inscrites | Lectures comptées | Plafond |
|---|--:|--:|--:|
| dossiers RCS | 50 | 704 | 704 |
| procédures collectives | 52 | 741 | 741 |
| facturation | 14 | 349 | 349 |
| éditions et échanges | 79 | 364 | 364 |
| documents | 25 | 81 | 81 |

La liste nominative (fichier, table) -> commit est `Inscrites` dans `tests\LecturesV2Check\Program.cs`.

### Plafonds baissés

| Plafond | Avant | Après | Pourquoi |
|---|--:|--:|---|
| dossiers RCS | 706 | 704 | le lot 6 a sorti ARRIVEE et MODE_ARRIVEE de `EcritureArrivee.cs` (vers `PlisArrivee.cs`, inscrites) |
| procédures collectives et audiences | 743 | 741 | le lot 23 a sorti COURRIER_JUDICIAIRE de `CourrierJudiciairePcV2.cs` et `EtapesMjudV2.cs` (vers `CourriersDuDossier.cs`, inscrite) |
| facturation, éditions et échanges, documents | 349, 364, 81 | inchangés | |
| lectures dynamiques | 35 | 35 | le compte revient à 35 : égal au plafond, il ne descend pas dessous |
| tables hors inventaire | 1 | 1 | |

Aucun plafond n'est monté : le diff de `Plafonds`, `PlafondDynamiques` et `PlafondHorsInventaire` ne porte que les deux baisses.

Deux contre-épreuves rendent le banc rouge. Dans les deux cas, le fichier est ensuite restitué à l'octet près (`cmp`).
1. Sans l'inscription (`PlisArrivee.cs`, ARRIVEE), le banc rend (code 1) : `ECHEC : dossiers RCS : 705 lectures et 43 inscrite(s), plafond
   704 — nouvelles lectures de l'ancienne organisation : ARRIVEE dans Serveur/Socle/Arrivees/PlisArrivee.cs`.
2. On remet une dynamique : `Effacer` de `PurgeDemandes.cs` écrit `DELETE FROM v2.{NomV2(table)}`. C'est le même SQL, mais le schéma
   n'est plus suivi de sa table. Le banc rend (code 1) : `ECHEC : lectures dynamiques du schéma v2 : 36, plafond 35`.

### Lectures dynamiques : 41 -> 35, écrites en clair (option 1 du chef)

Relevé du banc sur `90b3b15a` (origin, dernier état du banc vert à 35, sans le code de ce plan) contre `main` : il y a 6 occurrences de plus,
toutes de ce plan. Les quatre fichiers que nommait la demande du lot ont le même compte sur `90b3b15a`, donc ils font partie des 35. On ne
les a pas touchés, sur consigne du chef : `ValeursGreffe.cs` (2), `EcrivainRequetesMetier.cs` (3), `LecteurEditionsAttente.cs` (3),
`EcrivainEditionsAttente.cs` (2).

Les 6 occurrences sont écrites en clair, sur le modèle du lot 40 (`TenueReferences.NomV2`) : chaque table est nommée avec son schéma, en
littéral (`"v2.INDUIRE"`), lisible tel quel par la regex `Nommee` du banc. Aucun préfixe n'est recollé.

| Fichier | Avant (dynamique) | Après (en clair) | Lectures inscrites | Commit |
|---|---|---|--:|---|
| `Serveur\Socle\Exploitation\PurgeDemandes.cs` | `Effacer` : `DELETE FROM v2.{table}` (17 tables) | `Effacer("v2.INDUIRE", …)`, `DELETE FROM {table}` | 13 | `e67579a7` (lot 17) |
| `PurgeDemandes.cs` | `ReferencesGed` : `FROM v2.{r.Table}` (8 tables) | `("v2.DEMANDE_EDITION_SUPPRIMEE", …)`, `FROM {r.Table}` | 6 | `e67579a7` |
| `PurgeDemandes.cs` | `ColonnesV2Async` : `SCHEMA_ID(N'v2')`, colonnes de toutes les tables v2 | `TablesV2` (38 tables nommées), relevées une à une par `OBJECT_ID(N'v2.X', N'U')` ; une table absente ne rend rien, comme avant | 0 (déjà nommées) | `e67579a7` |
| `Serveur\Socle\Entreprises\LectureEntreprises.cs` | `TableV2Async` : `"v2." + table` ; `CompterAsync` : `v2.[{table}]` | l'appelant passe `"v2.PARTIE"`… ; `OBJECT_ID(@t)` et `FROM {table}` | 5 | `0188c0fe` (lot 10) |
| `Serveur\Socle\Entreprises\GestesEntreprises.cs` | `ReporterV2Async` : `v2.[{table}]` | l'appelant passe `"v2.PROCEDURE_COLLECTIVE"`… ; `UPDATE {table}` | 5 | `0188c0fe` |

Commits vérifiés pour les 29 (fichier, table) :
- **purge** : le diff de `e67579a7` ajoute une ligne qui porte `"<TABLE>"` dans `PurgeDemandes.cs`, et `e67579a7^` n'a pas le fichier.
  `c6eb09d9` (lot 16) n'a ajouté que la garde `RECLAMATION_REFUS_A_FACTURER.RRAFA_NUMERO_FACTURE`, pas son `Effacer` ;
- **entreprises** : même contrôle pour `0188c0fe` dans les deux fichiers. Le lot 39 (`65d62ed7`) a réécrit ces appels sans en ajouter : les
  mêmes tables y sont retirées puis remises.

Une garde s'ajoute. `ColonnesV2.Contains` refuse une table que la purge teste sans qu'elle soit dans `TablesV2`, au lieu de la tenir pour
absente sans rien dire (essai : `TABLE_HORS_LISTE.*` -> `InvalidOperationException`).

Le comportement reste identique (mêmes tables, même ordre, mêmes DELETE). Preuves :
- **SQL de la purge** : `SqlDuLot` de la DLL d'avant (fc6dab57) et de celle d'après donne un SQL identique au caractère près dans 42
  configurations : complète, sans `tra.Interruption`, chacune des 38 tables absente à tour de rôle, sans les colonnes de date et
  d'inhibition de DEMANDE, aucune table. Outil hors dépôt : `%TEMP%\lot41-sql\comparer`, code 0 ;
- **relevé des colonnes**, sur la vraie base V3 de dev (`rigv3_rep_RIGDEV_v3_20261204_110028`, en lecture) : l'ancien `ColonnesV2Async`,
  restreint aux 38 tables, et le nouveau rendent les mêmes 834 entrées. Sur une base sans tables v2 (`rigv3_rep_dev_commun_…`), tous deux
  rendent 0 (`%TEMP%\lot41-sql\base`, code 0) ;
- **bancs des trois fichiers** : `EditionsExploitationCheck` = 0 (SED-015, SED-016 : la purge), `EditionsChronologiqueCheck` = 0 (garde
  des lettres à facturer, lot 16), `TransverseEntreprisesAgentsCheck` = 0 (58 contrôles OK, dont la fiche d'ALPHA BANC : 2 PC,
  2 préventions, 1 partie, 1 débiteur, rapprochement, dissociation), `EcransGeneresBaseCheck` = 0 (13 239 contrôles OK ; jeu PROC_RCS_RAPP : 92 contrôles OK, lignes, recherches et gestes).

## Passe 4 — la copie de dev partagée ne se migre plus à moitié (lot 42, 22/12/2026)

**À l'attention de R. VILAIN : ton banc `tests\AnalyseDcaStockageCheck` change de comportement.** Jusqu'ici, `MigrationCopieDevAsync`
jouait sur la copie de dev partagée (`%LOCALAPPDATA%\RigV3\donnees-dev.json` : `rigv3_rep_RIGDEV_v3_20261204_110028` et sa base
commune) **toute** migration en attente, depuis n'importe quelle copie de travail ; la décision du lot 15 était d'y jouer SOC-026. Le 22/12
à 11:02, dans la suite du lot 38, il y a joué SED-900, SOC-029, REF-002, PCOL-002, RCS-002 à 004, TRA-017 et TRA-900, sans l'import.
Résultat pour toutes les copies du poste : `rcs.Identite`, `rcs.Adresse`, `rcs.Personne` et `rcs.ReglageDiligence` à 0 ligne,
`ref.DateTravail` sans libellé (`phase-3-bilan.md` § 1.1). Chaque suite complète l'aurait refait après une migration nouvelle.

Désormais :
- il joue **SOC-026 seule**, si elle attend (`SaMigration`) ;
- si **une autre migration attend** sur la base V3 ou la base commune, un contrôle `ECHEC` les nomme, puis « ROUGE : la copie de dev
  partagée n'est pas à jour de ce code ; rien n'y a été joué », code 1, avant tout le reste. Le remède est dit : « .\donnees-dev.ps1
  depuis le dossier principal, à jour de main ; puis relancer ce banc ». C'est le seul chemin qui fait trois choses : jouer une migration
  sur la copie partagée **puis** l'import (`Outils\Repetition\DonneesDev.cs`, `MettreAJourAsync` et `ImporterAsync`) ; donner un jeu à
  part à une copie de travail dont une migration retire ou renomme (`JeuDeCopie.cs`) ; raccorder les brouillons (`BrouillonJoue.cs`) ;
- le reste du banc ne change pas : base jetable, routes, lancement réel, `v2.*` inchangé.

Le chef proposait deux options. « Refuser » est retenue plutôt qu'« enchaîner l'import », pour deux raisons. L'import « seulement les
nouveaux » n'aurait pas rendu les libellés des dates de travail : il saute un domaine déjà importé (`Serveur\Import\MoteurImport.cs:104-110`).
Et le banc aurait continué de contourner les garde-fous de `donnees-dev.ps1`.

Preuve. Le journal `rigv3.Migration` de la copie a été relu avant et après chaque essai : 83 lignes à chaque fois.

| Essai | Code | Ce que le banc a dit |
| --- | --- | --- |
| ancien code + migration d'essai `ESSAI-999_lot42.sql` (passe sur une base jetable, lève une erreur ailleurs ; jamais commitée, retirée après) | plantage (exception non rattrapée) | « Unhandled exception. RigV3.Base.ErreurMigration: ESSAI-999_lot42.sql, lot 1/1 (ligne 3) : ESSAI-999 : migration d'essai du lot 42, jamais sur une base partagee » : il la jouait sur la copie partagée, et son erreur l'a annulée |
| nouveau code + la même migration | **1** | « ECHEC la copie de dev partagée attend 2 migration(s) de ce code qui ne sont pas celle de ce banc (rigv3_rep_RIGDEV_v3_20261204_110028 : ESSAI-999_lot42, rigv3_rep_dev_commun_20261204_111846 : ESSAI-999_lot42) : le banc n'y joue rien » ; aucune tentative |
| nouveau code, migration d'essai retirée (jumeau) | **0** | « OK aucune autre migration que SOC-026 n'attend sur la copie de dev partagée », « rien à jouer » sur les deux bases, « VERT : 75 contrôles » |

**Aussi pour R. VILAIN (`Serveur\Import`)** : sur une copie déjà importée, l'import « seulement les nouveaux » ne remplit pas une colonne
remise à une table importée (TRA-017 après REF-002). Le lot 42 a réparé `ref.DateTravail` à la main : 12 lignes, puis `--controle-seul`
sur `ref` sans écart. Il ne reprend pas non plus, c'est une hypothèse, les lignes ajoutées depuis : 21 écarts sur `pcol` et les
diligences RCS, laissés tels quels. Réimport, captures et détail : `phase-3-bilan.md` § 1.5.

**Rejeu du lot 42** (16 bancs, sur d5774f95 avec ce correctif). **14 verts** : `AnalyseDcaStockageCheck`, `AnalyseDcaJarvitelCheck`
(rouge au lot 38), `LecturesV2Check`, `EcransGeneresBaseCheck` (rouge au lot 38) et les 10 `Transverse*`. **2 rouges**, pour des causes
hors de ce plan : `ParcoursCompletCheck` (les 27 du lot 38) et `EditionsCheck` (353 : 275 copie partielle, 14 poste, 64 comparaisons ;
bilan § 1.5). `SocleIdentiteCheck` n'a pas été rejoué ; il reste rouge jusqu'au choix A/B/C du compte VidiGED (plus haut).

## Passe 5 — la suite complète sur l'état final de `main` (lot 45, 22/12/2026)

`.\tests.ps1` complet rejoué sur `main` **6afe2d88** (lots 39 à 44 dedans), banc par banc avec les commandes de `tests.ps1`, seul sur le
SQL de dev, 17:05-19:50 : **code 1, 12 bancs rouges sur 114** (102 verts), `WebVitest` 2 444 tests et `NodeOutils` 22 tests verts,
`.\compiler.ps1` code 0. Le tableau des rouges, leur cause prouvée et qui peut la lever est dans `phase-3-bilan.md` § 1.3 ; il remplace
celui de la passe 3 pour tout banc qu'il nomme. Ce qui change depuis la passe 3 (lot 38, 13 rouges) :

- **Levés** : `AnalyseDcaJarvitelCheck` (copie de dev réimportée, passe 4), `EcransGeneresBaseCheck` (`PROC_RCS_RAPP`, lot 39) et
  `LecturesV2Check` (lots 41 et 44).
- **Nouveaux, hors de ce plan** :
  - `FenetreVueCheck` (2 échecs). La session Windows du poste était déconnectée : un seul écran de remplacement, large de 540 px. La
    fenêtre du banc, large de 820 px, y est retaillée (`Metier\PlacementDocument.cs:94`). Aucun fichier de ce chemin n'a changé depuis
    9d292089, où le banc était vert. Qui : arthur.lepley, rejouer session ouverte.
  - `ImportCheck` (1 échec). Le contrôle N, ajouté par 3c118957 (R. VILAIN), dépend de la seconde où il tombe. Deux instantanés pris
    dans la même seconde portent le même nom (`Serveur\Recopie\Instantane.cs:45`), et le banc relit l'état par ce nom
    (`tests\ImportCheck\Program.cs:737`). Rejoué seul deux fois : un vert, un rouge, avec les lignes du journal qui le prouvent.
    **À l'attention de R. VILAIN** : relire l'état par l'`Id` de la ligne que le banc insère.
- **Les 10 autres**, comparés ligne à ligne : mêmes lignes et même cause qu'aux lots 38 ou 42. `SocleSupervisionCheck` nomme
  désormais `MoteurImport.cs:217` au lieu de `:213`, parce que 3c118957 a ajouté 4 lignes au-dessus du même `catch` (110c2d4a).
- **Rien de ce plan à corriger** : aucun rouge n'est causé par le code des lots 1 à 44 ; aucune assertion ni aucun plafond touché.
- **Effet sur la copie de dev partagée** : aucun. `AnalyseDcaStockageCheck` est vert (75 contrôles) et n'y a rien joué : aucune
  migration n'attendait.
