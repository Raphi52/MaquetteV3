<!-- fix-ok: notice écrite en deux temps (les résultats de la suite complète .\tests.ps1, longue d'environ 1 h 20, ajoutés après coup) -->
# Imprimer : files, lots, imprimantes du greffe, impressions retenues (SED-004 à SED-007)

Lot 13 du plan-78e3a1ea (« Reconstruction de RIG — phase 3 », fil chef conv-892), 21/12/2026. Stories de `R\carnet\socle-editions.json` :
SED-004 (accumuler des documents dans une file et l'imprimer en une fois), SED-005 (regrouper les impressions par lot, suivre un lot et le
relancer), SED-006 (déclarer les imprimantes du greffe et les noms que les documents utilisent), SED-007 (libérer ses impressions en attente sur
l'imprimante partagée du greffe).

> **Le carnet n'est pas sur ce poste** (décision du chef : ne plus le chercher). Les critères cités par les bancs (`SED-004 CA01` à `CA05`,
> `SED-005 CA01` à `CA05`, `SED-006 CA01` à `CA05`, `SED-007 CA01` à `CA05`) sont numérotés d'après le comportement de RIG v2 décrit ici :
> **à recaler sur les CAxx du carnet**, et la mesure `avancement_carnet.py --fichier socle-editions.json --reste` reste à jouer sur un poste
> qui a le carnet.

## Impression simulée (le défaut)

**Sans réglage, l'impression physique est simulée : une « imprimante fichier ».** Chaque envoi — une file, un lot relancé, une impression
libérée — est le PDF tel qu'il partirait, **écrit dans un dossier** : `<dossier>\<imprimante physique>\<horodatage> <titre>.pdf`
(`Serveur\Socle\Impression\ImprimanteFichier.cs`). Le dossier est le réglage `Impression:Dossier` du serveur (variable
`Impression__Dossier`) ; sans lui, `%LOCALAPPDATA%\RigV3\Imprimantes`. Les messages des gestes le disent (« … (Amitel Plieuse12, imprimante
simulée (fichier)) ») et la partie « Lots » de l'écran montre, pour chaque travail réussi, le chemin du fichier écrit.

Pourquoi : RIG v2 remet le PostScript ou le PDF au spouleur Windows de son serveur d'impression (`ImpressionPdfTools`, `PrintVintasoft`,
`GestionnaireImpressions`) ou à PaperCut ; ni l'un ni l'autre ne se joint depuis un poste de développement, et la V3 n'a pas encore de serveur
d'impression chez Amitel. **Tout le reste est réel** : les groupes et leurs phases, les documents produits par le moteur commun, le PDF
assemblé, le travail d'impression (`commun.TRAVAIL_IMPRESSION`), la retenue PaperCut (`commun.PAPERCUT`), le journal des gestes. Seul le dernier
pas — donner le PDF à une file Windows — est remplacé par un fichier qu'on peut ouvrir.

## Imprimer pour de vrai : le service d'impression de Windows (lot 8 du plan-9ec7f16d, 23/12/2026)

`Serveur\Socle\Impression\ImprimanteWindows.cs` est la seconde `IImprimantePhysique`. **Elle est éteinte par défaut.** Pour l'allumer : réglage
`Impression:Mode` = `Windows` du serveur (variable `Impression__Mode`), puis redémarrer le serveur. Absent, vide ou mal écrit, il laisse l'imprimante
simulée ; le message de chaque geste dit laquelle a servi (« imprimante Windows » ou « imprimante simulée (fichier) »).

- **La file** est celle que le greffe déclare (Impressions › Imprimantes, « Redirigée vers l'imprimante physique »), au nom que Windows lui donne **pour le
  compte du serveur** : une imprimante ajoutée dans la session d'un agent n'est pas visible d'un service. Une file inconnue met le groupe en erreur,
  avec son motif ; rien ne sort.
- **Un envoi = un travail Windows**, ses pages dans l'ordre du PDF assemblé, exemplaires compris. Chaque page est dessinée par PDFium, à sa taille et dans
  son sens ; elle n'est réduite que si elle dépasse la feuille. Un travail interrompu est retiré de la file.
- **Une file qui écrit un fichier** (« Microsoft Print to PDF », ports `PORTPROMPT:` et `FILE:`) ouvrirait une fenêtre pour demander son nom : le fichier va
  dans le dossier des impressions (`Impression:Dossier`), et le geste attend qu'il soit écrit (60 secondes au plus).

**Preuve** (`tests\EditionsImpressionCheck\VraieImprimante.cs`, `.\tests.ps1 EditionsImpression`) : « Microsoft Print to PDF » **seulement**, aucune vraie
imprimante n'est nommée dans le code. Une file de trois documents, le deuxième en deux exemplaires, sort par le serveur réglé sur « Windows » en un seul PDF ;
rouvert, il porte quatre pages, UN, DEUX, DEUX, TROIS, chacune égale au dessin de son document. Aussi joués : portrait, paysage et A2 réduit ; file inconnue,
envoi vide et PDF illisible refusés ; sans réglage, l'imprimante reste simulée. `EditionsImpressionCheck --imprimante` joue la file seule, sans base.

**Ce qui reste avant le premier greffe** : un essai sur une vraie imprimante, avec quelqu'un devant ; le recto verso, l'agrafage et le bac de chaque édition
(`DMNED_RECTO_VERSO`, `DMNED_AGRAFAGE`, `TAG_POSTSCRIPT`) ne sont pas transmis, l'imprimante applique ses réglages par défaut ; un document Word
(.doc : une minute REDA, un imprimé de La Poste) passe en PDF par `ConversionCourrier.exe`, qui demande les composants Aspose de RIG v2
(`C:\RIG\Bin Dot Net Gac`) sur le serveur, sinon le groupe est en erreur avec ce motif ; une minute jamais ouverte n'a pas encore de document :
« Visualiser » la fait d'abord assembler ; PaperCut reste retenu et libéré par la V3, sans parler au serveur PaperCut.

## Ce qui existe maintenant

| Couche | Fichier | Rôle |
| --- | --- | --- |
| Contrat | `Contrats\Socle\Impression.cs` | `RoutesImpression` (files, mettre en file, imprimer une file, lots, relancer, imprimantes, supprimer une imprimante, en attente, libérer ; les quatre fonctions de RIG v2), `MessagesImpression` (refus de RIG v2 au mot près), `PhasesImpression` |
| Serveur | `Serveur\Socle\Impression\ModuleImpression.cs` | les routes : `{greffe}`, agent admis, base V3 du catalogue, droit V2 par partie (`ServiceDroits.VerifierAsync`), geste en transaction et journal (`EcrivainsEcrans.JouerAsync`) |
| | `ImprimeurGroupes.cs` | **le service d'impression de la V3** : un groupe imprimé en un seul envoi (documents produits par le moteur commun, PDF assemblés, exemplaires), nom logique → imprimante physique, retenue PaperCut, travail d'impression, phases E / PZ |
| | `ImprimanteFichier.cs` | `IImprimantePhysique` et l'imprimante simulée (ci-dessus) |
| | `ImprimanteWindows.cs` | la vraie impression, éteinte par défaut (ci-dessus) |
| | `FilesDifferees.cs` | SED-004 : les files ouvertes (requête de « Éditions différées »), mettre en file (groupe ouvert repris ou créé), imprimer la file (clôture de « Éditions différées » puis impression) |
| | `LotsEtGroupes.cs` | SED-005 : les lots et leurs groupes, les erreurs, les derniers travaux ; relancer (« Imprimer », « Tout réimprimer ») |
| | `DeclarationsImprimantes.cs` | SED-006 : les imprimantes logiques, les noms à déclarer ; déclarer, rediriger, supprimer |
| | `RetenuesPaperCut.cs` | SED-007 : mes impressions retenues et les imprimantes partagées ; libérer |
| Pont | `Pont\EcranImpressions.cs` | `Lire` (les quatre parties, chacune lue à part), `Agir` (un geste) ; « Retenir mes impressions » écrit la préférence par la route des préférences |
| Écran | `web\src\ecrans\EcranImpressions.tsx` | écran NEUF « Impressions » (`PROC_IMPRESSIONS`) au style des écrans générés : quatre onglets (Files, Lots, Imprimantes, En attente), la saisie de la partie ouverte, sa liste (filtre, cases à cocher, « Tout cocher ») ; la ligne cliquée porte ses gestes, les lignes cochées partent ensemble ; une partie refusée dit son motif sans masquer les autres |
| Inscriptions | `Pont\MenuAccueil.cs` (hors opérations, près de « Paramètres » : « Formalités », « Décisions » et « Suivis » ont leurs 8 écrans), `Pont\CatalogueEcrans.cs` (Documents), `web\src\plan\Aiguillage.tsx`, `tests\MenuGestesCheck\Program.cs` (écran sans fiche V2), `web\src\plan\PanneauxVues.test.tsx` | |

**Rien n'est dupliqué** : la file elle-même est celle du panneau Éditions et de l'écran « Éditions différées » (`v2.DEMANDE_EDITION` dans un
`v2.GROUPE_IMPRESSION` ouvert, `Contrats\Socle\EditionsAttente.cs`) ; les files ouvertes se lisent par la requête même de
`LecteurEditionsDifferees` ; « Imprimer la file » joue la **clôture de l'écrivain de « Éditions différées »** (`EcrivainEditionsDifferees`,
« Clôturer le lot ») dans sa transaction (`GesteEnCours.Pour`) avant d'imprimer ; chaque document à produire passe par le **moteur commun du
lot 1** (`MoteurEditions.ProduireUneAsync`, règle 8 du plan) ; le fichier d'un document de la GED se lit comme partout (`FichierGed.Extraire`) ;
le réglage PaperCut est celui du lot 5 (`ReglagesTraitement.PaperCut`) ; la préférence « retenir » s'écrit par la route des préférences
(`RoutesPreferences.Preferences`). **Aucune migration** : les tables écrites sont des tables V2 recopiées (`v2.LOT`, `v2.GROUPE_IMPRESSION`,
`v2.DEMANDE_EDITION`, `v2.IMPRIMANTE_EDITION`, `v2.TAG_POSTSCRIPT`) et les tables communes déjà posées par `REC-001_base-commune.sql`
(`commun.TRAVAIL_IMPRESSION`, `commun.PAPERCUT`).

### Pour les autres lots

| Besoin | Point d'entrée |
| --- | --- |
| Imprimer un groupe d'impression dans votre geste | `ImprimeurGroupes.ImprimerAsync(geste, greffe, groupe, tout, contexte, ct)` : sorti, retenu, ou le groupe en erreur avec son motif (jamais un refus) |
| Imprimer les pièces d'un dossier depuis sa page (dossier RCS ou affaire du tribunal) | `SortiePieces.ImprimerAsync` (`Serveur\Socle\EcransMain`), route `RoutesSortiePieces.Imprimer` : une demande VGED et une édition par pièce, chacune sa copie du PDF ; fonction exigée VGED, ou VJUD pour une affaire ; banc `SortiePiecesCheck` |
| Ranger une édition dans la file ouverte d'un lot | `FilesDifferees.GroupeOuvertAsync(geste, lot, imprimante, ct)` (le groupe repris ou créé), puis `DMNED_NUM_GROUPE` |
| Savoir sur quelle imprimante physique sort un nom | `ImprimeurGroupes.ImprimanteAsync(geste, nomLogique, ct)` |
| Brancher une vraie imprimante | le réglage `Impression:Mode` = `Windows` (`ModuleImpression.Choisir`) ; un autre moyen : une autre `IImprimantePhysique` |

## Sources RIG v2 (D:\RigApplication\Source)

- `RIG\DLL\Processus\PROC_EDT_DIFF` — les files différées : `Metier\MetierEdtDiff.cs` (`GetLotEdtActifs` :19-24, `Cloturer` :31-35),
  `EDT_DIFF_LOT\OPE_EDT_DIFF_LOT.cs` (une imprimante pour clôturer :52-54, la file d'Amitel `_ClotureAutorisee` :79-96), `OPE_LISTE_LOT.cs`.
- `Outils\DLL\RigTableauEditionLot2\TableauEditionLot2Parametre.cs` — accumuler : `_creerNumGroupe` (:447-506 : le groupe en cours du lot,
  créé s'il n'y en a pas, sans numéro d'ordre pour un lot différé, pas de groupe sans impression).
- `Outils\DLL\RigMetier\Edition\GroupeImpression.cs` (`GetGroupeImpressionEnCoursParLot` :63-71, `Utilisateur` :124-138, `Phase` :216-231,
  `GetGroupeImpression(…TOP5…)` :233-300, `CreateGroupeImpression` :331-386, `NombreGroupesEnErreur` :466-470), `Lot.cs`, `ImprimanteLot2.cs`.
- `RIG\DLL\Processus\PROC_RELANCELOT` — relancer : `ETP_EDITGRP_\OPE_EDITGRP.cs` (`_enabledButtons` :127-139, `_basculerEtatP` :168-207,
  `RelancerEditionsManquantes` :219-237), `FORM_RELANCELOT.cs` (le bouton « N erreurs », `TraceAction`).
- `Outils\Impression\PROC_IMP_WIN` — les imprimantes lot 2 (`OPE_SAISIE_IMP_LOT2`, `OPE_IMP_LOT2._Supprimer`) ; règles déjà reprises par
  l'écran généré `PROC_IMP_WIN` retiré le 03/12/2026 (`git show 4beff5fb^:Serveur/Socle/EcransGeneres/EcrivainImprimantesGreffe.cs`).
- `RIG\DLL\Processus\PROC_PAPERCUT` (`FORM_PAPERCUT.cs` : actif :30-34, `_Imprimer` :96-131, la confirmation :67-71),
  `Outils\DLL\RigMetierService\RigTools\Papercut.cs`, `Outils\DLL\ServiceImpression\RigPrint\Enveloppe.cs` (`_IsImpressionPapercut` :252-275),
  `ImpressionPdfTools.cs` (:280-291), `RIG\DLL\Processus\PROC_ACCUEIL_PARAM\FORM_SKIN_ACCUEIL_PARAM.cs` (la préférence :280-340).
- Le service d'impression : `Outils\Exe\SERVICES\ServiceImpression` (`Planificateur.cs`, `GestionnaireImpressions.cs`, `ServiceImpression.svc.cs`
  :82-104) et ses statuts (`Outils\DLL\ServiceImpression\ServiceImpressionBD\IServiceImpression.cs:121-146`).

## Les critères (numérotés par le lot, à recaler sur le carnet) et leurs preuves

| Critère | Ce qui est prouvé | Banc |
| --- | --- | --- |
| SED-004 CA01 | les files ouvertes (lots différés actifs et visibles), leurs documents dans l'ordre du groupe, ceux à produire ; les files où accumuler (ni le lot direct ni l'inactif), les imprimantes | `EditionsImpressionCheck` ; `EcranImpressions.test.tsx` |
| SED-004 CA02 | mettre en file : le groupe ouvert du lot créé au premier document (phase I, l'imprimante du lot), repris ensuite ; refusés : lot direct, inconnu, inactif, édition émise, en cours, déjà en file — une seule refusée, rien d'écrit | `EditionsImpressionCheck` ; vitest |
| SED-004 CA03 | **une file de trois documents imprimée en une fois** : un seul envoi, dans l'ordre, le deuxième en deux exemplaires (UN, DEUX, DEUX, TROIS lus dans le PDF), chaque document produit par le moteur commun ; la barrée quitte la file ; file et documents émis, travail réussi, journal — **contre-épreuve** | `EditionsImpressionCheck` ; vitest |
| SED-004 CA04 | refus au mot près de RIG v2, rien d'écrit ni imprimé : file sans imprimante, imprimante inconnue, file d'Amitel par un agent du greffe | `EditionsImpressionCheck` |
| SED-004 CA05 | sans `EDT_DIFF` : 403 sur la lecture et les gestes, rien d'écrit | `EditionsImpressionCheck` |
| SED-005 CA01 | les lots et leurs groupes (émis 3/3, en erreur avec son motif), le nombre d'erreurs, les derniers travaux avec leur sortie ; le pont lit les quatre parties | `EditionsImpressionCheck` ; vitest |
| SED-005 CA02 | une impression qui ne part pas (imprimante non déclarée) : groupe en erreur (PZ), motif au travail d'impression, rien d'imprimé | `EditionsImpressionCheck` |
| SED-005 CA03 | l'imprimante déclarée, le groupe en erreur relancé **par le pont de l'écran** sort et passe émis ; « Tout réimprimer » renvoie toute la file — **contre-épreuve** | `EditionsImpressionCheck` ; vitest |
| SED-005 CA04 | ne se relancent pas, rien d'écrit : une file encore ouverte, un groupe en cours d'émission, un groupe inconnu, un « Imprimer » sans document manquant | `EditionsImpressionCheck` |
| SED-005 CA05 | sans `RELANCELOT` : 403, rien d'écrit | `EditionsImpressionCheck` |
| SED-006 CA01 | les imprimantes déclarées (nom, physique, types de papier, réservée à Amitel) et les noms que les lots utilisent sans déclaration | `EditionsImpressionCheck` ; vitest |
| SED-006 CA02 | déclarer : les trois types de papier de RIG v2, au journal, le nom n'est plus à déclarer ; refus (nom, physique, longueur, type en double) au mot près | `EditionsImpressionCheck` ; vitest |
| SED-006 CA03 | redéclarer le même nom (casse ignorée) change la redirection et les types ; sans changement, refusé | `EditionsImpressionCheck` |
| SED-006 CA04 | une imprimante qu'un lot appelle ne se supprime pas ; une imprimante libre part avec ses étiquettes | `EditionsImpressionCheck` |
| SED-006 CA05 | sans `IMP_WIN` : 403, rien d'écrit | `EditionsImpressionCheck` ; vitest (partie refusée) |
| SED-007 CA01 | PaperCut actif et l'agent qui retient sur l'imprimante : l'impression y est retenue (rien ne sort, le PDF attend) ; ailleurs elle sort | `EditionsImpressionCheck` |
| SED-007 CA02 | mes impressions en attente (pas celles d'un autre agent), les imprimantes partagées où je retiens (sans celle d'Amitel pour un agent du greffe) | `EditionsImpressionCheck` |
| SED-007 CA03 | libérer : l'impression sort telle qu'elle était retenue, l'autre est écartée ; une impression déjà sortie ne ressort que confirmée — **contre-épreuve** | `EditionsImpressionCheck` ; vitest |
| SED-007 CA04 | PaperCut inactif (« Papercut n'est pas actif pour le moment. »), sans imprimante, sans choix, l'impression d'un autre agent : rien ne sort | `EditionsImpressionCheck` ; vitest |
| SED-007 CA05 | sans `PROC_PAPERCUT` : 403, rien d'écrit | `EditionsImpressionCheck` |

## Preuves (21/12/2026)

- `.\tests.ps1 EditionsImpression` : **26 contrôles, 0 échec, code 0** (bases jetables, vrai serveur en mémoire, documents produits par le
  moteur commun depuis une maquette du banc, imprimante simulée dans un dossier jetable, PDF relus par PdfPig).
- **Contre-épreuve** : les exemplaires ignorés à l'assemblage (`ImprimeurGroupes.Assembler`) et la sélection PaperCut non écrite
  (`RetenuesPaperCut.LibererAsync`) → **code 1, 4 échecs** (SED-004 CA03, SED-005 CA03, SED-007 CA03 ×2). Code remis à l'identique, banc rejoué
  vert.
- `web` : `npx vitest run src/ecrans/EcranImpressions.test.tsx src/regles.test.ts` → **17 tests, 0 échec** ; `src/plan/PanneauxVues.test.tsx`
  et `src/accueil` → **428 tests, 0 échec**.
- `.\tests.ps1 ParcoursComplet` avec `RIGV3_PARCOURS=PROC_IMPRESSIONS` → **1/1 ligne verte, code 0** (sonde
  `tests\ParcoursCompletCheck\Sondes\Impressions.cs` : déclarer sans imprimante physique refusé sans rien écrire, puis déclarer, relire, retirer
  par le pont) ; `.\tests.ps1 MenuGestes` → vert.
- `.\compiler.ps1` → **code 0** (application, serveur, écrans React).
- **À l'écran**, application et serveur construits depuis la copie du lot, bureau caché, agent `adminjouguet` (pas l'agent de l'utilisateur),
  branchés sur une **copie jetable** des trois bases de dev (sauvegarde `COPY_ONLY` puis restauration, catalogue de la copie pointé sur elle,
  supprimées ensuite ; la base partagée n'a rien reçu : 0 ligne « Impressions » au journal, 0 groupe du lot LR, avant comme après). Sur l'écran
  « Impressions » : trois éditions réelles jamais produites (4454752, 4454754, 4454757 : lettre d'envoi, certificat de dépôt d'actes,
  notification de refus) mises dans la file LR (« 3 éditions mises dans la file LR (file ouverte pour l'occasion). »), l'imprimante « Amitel
  Plieuse12 » choisie, puis « Imprimer la file en une fois » → « File LR imprimée en une fois : 3 documents, 4 pages sur « Amitel Plieuse12 »
  (Amitel Plieuse12, imprimante simulée (fichier)). » — un seul PDF de 4 pages écrit (`/Count 4`), les trois éditions émises avec leur document
  produit par le moteur commun ; puis, dans « Lots », le lot LR (Emis, 3/3) relancé par « Tout réimprimer » → « Lot LR relancé (tout
  réimprimer) : 3 documents, 4 pages… », un deuxième travail réussi avec son fichier. La partie « En attente » dit « Accès refusé : Vous n'êtes
  pas autorisé à exécuter le processus 'PROC_PAPERCUT'. » (l'agent n'a pas cette fonction) sans masquer les autres. Le même parcours en sombre
  (thème Abysses) avec trois autres éditions (4454725, 4454727, 4454736). Captures (copiées de `%TEMP%\lot13\` au lot 27) :
  [`lot13-file-ouverte.png`](captures/lot13-file-ouverte.png), [`lot13-file-choisie.png`](captures/lot13-file-choisie.png),
  [`lot13-file-imprimee-clair.png`](captures/lot13-file-imprimee-clair.png), [`lot13-lots.png`](captures/lot13-lots.png),
  [`lot13-lot-relance-clair.png`](captures/lot13-lot-relance-clair.png), [`lot13-attente-refusee-clair.png`](captures/lot13-attente-refusee-clair.png),
  [`lot13-file-sombre.png`](captures/lot13-file-sombre.png), [`lot13-file-imprimee-sombre.png`](captures/lot13-file-imprimee-sombre.png),
  [`lot13-lot-relance-sombre.png`](captures/lot13-lot-relance-sombre.png).
- `.\tests.ps1` complet (106 bancs, 5 008 s, sur la copie du lot) : **15 rouges, aucun venu de ce lot**. `EditionsImpressionCheck` 26/26,
  `WebVitest`, `MenuGestesCheck`, `PlanTravailCheck`, `EcransGeneresBaseCheck`, `TransverseAccueilCheck` verts ; `ParcoursCompletCheck` 171/198
  (lot 12 : 169/197), ses lignes `PROC_IMPRESSIONS` et `PROC_EDT_DIFF` vertes, les 27 rouges hors du lot (écrans Expresso, commandes web,
  ouverture de dossier, aide, touches, SOC-001 CA08). Les autres rouges sont ceux que le plan et le lot 12 ont déjà nommés hors lots, rejoués par
  le lot 12 sur une copie propre : `ActualitesCheck`, `CouvertureV2Check` (3), `EchangesCheck`, `EcransMainBaseCheck` (9), `EditionsCheck`,
  `GedCheck`, `SaisieCheck`, `SimuEdiCheck`, `NumerotationSeriesCheck`, `OngletsCheck`, `SocleIdentiteCheck`, `SoclePassageCheck`,
  `SocleSupervisionCheck`. Un seul n'était pas nommé : `AnalyseDcaJarvitelCheck` (« copie de dev : aucune table … n'a bougé — CHANGÉES :
  rec.Comparaison ») — il vérifie que la copie de dev PARTAGÉE ne bouge pas pendant qu'il tourne, et une autre écriture l'a touchée (ce lot
  n'écrit pas `rec.Comparaison` et ses vérifications à l'écran tournaient sur une copie jetable) ; **rejoué sur le même binaire : 57/57, code 0**.
- `.\compiler.ps1` rejoué après les dernières retouches de l'écran (onglets hors du panneau replié, une colonne, compte rendu effacé au
  changement d'onglet) → **code 0**.

## Écarts nommés (codé comme RIG v2, à valider)

| Écart | Pourquoi |
| --- | --- |
| L'impression physique est **simulée** par défaut (un PDF par envoi dans un dossier) | la vraie s'allume par réglage (« Imprimer pour de vrai ») ; elle n'a été essayée que sur « Microsoft Print to PDF » |
| La V3 imprime **à la demande** (le geste qui clôture ou relance), dans la transaction du geste, avant sa validation | RIG v2 imprime par son service, qui scrute les groupes « prêts » ; une base qui refuserait la validation laisserait un fichier écrit |
| « Imprimer » s'offre aussi sur un groupe **prêt à l'émission** (P) | un groupe clos par « Éditions différées » attend le service de RIG v2, que la V3 n'a pas ; RIG v2 ne l'offre que sur un groupe émis ou en erreur |
| Un « Imprimer » sans document manquant est **refusé** (« choisissez « Tout réimprimer » ») | RIG v2 enverrait une demande au lanceur qui ne trouverait rien ; la V3 ne passe pas le groupe en erreur pour rien |
| Une édition qui ne se produit pas, ou dont le document n'est ni un PDF ni un .doc de Word, **arrête l'envoi** (groupe en erreur avec son motif) | la V3 n'envoie qu'un PDF assemblé ; RIG v2 imprime aussi du PostScript |
| Mettre en file **crée** la file ouverte si le lot n'en a pas ; le panneau Éditions, lui, refuse (« … ne peut pas y être rangée (rien n'est créé ici) ») | comme `_creerNumGroupe` de RIG v2 ; le refus du panneau est tenu par un autre banc (`EcransGeneresBaseCheck`), il n'est pas changé ici : à trancher par le chef |
| Le repli de RIG v2 sur un groupe « en erreur ou intermédiaire » du lot quand il n'a pas de groupe en cours (`GetGroupeImpression(…TOP5…)`) n'est pas repris | il peut rendre un groupe déjà clos ; la V3 crée un groupe neuf |
| Mettre en file exige un **lot actif** | la liste des lots de RIG v2 ne propose que les actifs (`CboUtilisableEnSaisie`) |
| La suppression d'une imprimante encore appelée est **refusée** au lieu de renvoyer ses appels vers une imprimante de remplacement | comme l'écran généré `PROC_IMP_WIN` le faisait ; la redirection (même nom, autre imprimante physique) couvre le besoin |
| Les imprimantes **lot 1** (`IMPRIMANTE_PS`) ne se déclarent pas ici ; un nom lot 1 n'est pas « à déclarer » | les impressions de la V3 sont des PDF lot 2 (`IMPRIMANTE_EDITION`) |
| PaperCut : l'agent du groupe est celui de sa **première édition** (`GroupeImpression.Utilisateur`), à défaut celui qui imprime | comme RIG v2 ; la préférence est un JSON « 1 » de `soc.Preference` (V2 : `PARAMETRE_UTILISATEUR`) |
| Les imprimantes partagées proposées sont les imprimantes physiques des imprimantes d'édition du greffe | RIG v2 croise aussi les imprimantes Windows du serveur (`ImprimanteWindows`, base commune), que la base V3 n'a pas |
| Coexistence | la recopie V3 → V2 ne porte pas `v2.GROUPE_IMPRESSION`, `v2.IMPRIMANTE_EDITION`, ni `commun.*` (décision du lot 10) : un geste fait ici n'atteint pas RIG v2 d'un greffe en coexistence |
| Heure des gestes : l'heure du greffe (`HorlogeGreffe.MaintenantAsync` : `TimeProvider` du serveur lu au fuseau de sa fiche du catalogue ; SED-015 CA05, lot 35), plus `DateTime.Now` du serveur ; l'imprimante simulée horodate ses fichiers à l'heure du geste (`IImprimantePhysique.ImprimerAsync` la reçoit) | un greffe sans fuseau au catalogue est refusé (409, `HorlogeGreffe.SansHeure`) |
| Ce qui ne se fait pas depuis ce poste | la mesure `avancement_carnet.py` (carnet absent) ; une feuille sortie d'une vraie imprimante |
