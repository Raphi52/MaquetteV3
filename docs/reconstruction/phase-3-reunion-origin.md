# Phase 3 — main local réuni avec origin/main (lot 22, plan-78e3a1ea)

20/12/2026, fil conv-906, confié par le chef (conv-892). Commit de fusion **`ee802df2`** : parents `26cc2073` (main local) et
`ab2369e7` (origin/main). Rien n'est poussé.

## Ce qui a été réuni

| | Valeur |
|---|---|
| Base commune | `e0b1c2c0` (18/12, 19:56) |
| origin/main au moment de la fusion | `ab2369e7`, **144 commits** depuis la base (123 de Raphaël VILAIN, 21 d'Autowin sur son poste) : 3 de plus que les 141 comptés par le chef, arrivés le 20/12 au matin (LRAR Premium, README) |
| main local | `26cc2073`, **11 commits** absents d'origin : lots 1 (SED-001/002), 2 (TRA-001/002/021), 3 (TRA-003…), 7 (TRA-006…), 11 (TRA-026), 19 (bancs) et leurs fusions |
| Sens | `git merge origin/main` depuis main (premier parent = main), un commit de fusion ; ni rebase, ni reset, ni `-X ours/theirs` |
| **Fichiers intégrés dans main** | **363** (`git diff --name-only main ee802df2`, +70 472 / −2 980 lignes) — plus ce document : 364. Sous le seuil d'environ 600 où l'intégration d'Autowin a déjà refusé à tort |
| Écart avec origin/main | 104 fichiers (`git diff --name-only origin/main ee802df2`) : l'apport des lots du plan |
| Conflits | les **10** annoncés par le chef (`git merge-tree`), aucun autre |

Contrôle : `git merge-base --is-ancestor origin/main ee802df2` → 0 ; `git merge-base --is-ancestor main ee802df2` → 0.

## Les 10 conflits et comment chacun est tranché

| # | Fichier | Côté main (lot) | Côté origin | Tranché |
|---|---|---|---|---|
| 1 | `Serveur\Socle\Editions\ModuleEditions.cs` (ajouté des deux côtés) | lot 1 : `POST /socle/greffes/{greffe}/editions/produire` (MoteurEditions.ProduireAsync dans un geste, droit POOL_EDIT, journal des gestes) | plan-72560f4a lot 4 : `GET /editions/{greffe}/bordereau-lrar/{groupe}` et `GET /editions/{greffe}/releve-compte-pc/{client}` (lecture seule, agent admis) | **Un seul module `ModuleEditions`, les trois routes gardées telles que chaque auteur les a écrites** : la route POST du lot 1, les deux GET d'origin et leur `SurLaBase` privé (le POST appelle `ModuleEcransMain.SurLaBase`, nommé en entier : aucune ambiguïté). Les `using` des deux côtés réunis, les deux résumés gardés en tête. Un seul fichier : les renvois « ModuleEditions.cs (la route) » de `Contrats\Socle\Editions.cs` et `MoteurEditions.cs` restent justes. Aucun moteur fusionné |
| 2 | `Pont\Accueil.cs` | lot 3 : `MesuresExemple = Donnees.Demo` sur la vue du nouvel accueil | `Panneaux = Etat.Panneaux` (matière des panneaux) | **Les deux** : `with { Widgets = …, MesuresExemple = Donnees.Demo, Panneaux = Etat.Panneaux }` |
| 3 | `Pont\NouvelAccueil.cs` | lot 3 : propriété `MesuresExemple` | propriété `Panneaux` | **Les deux propriétés**, l'une sous l'autre |
| 4 | `web\src\accueil\nouveau\NouvelAccueil.tsx` | lot 3 : `vue: { entete, comptes, chiffres, menu }` (cloche des alertes TRA-018, refus TRA-019) | `habitDe(theme, nouveau.panneaux)` | **Les deux** sur les deux lignes : la déstructuration du lot 3 et l'habit à panneaux d'origin |
| 5 | `web\src\composants\BarreListe.tsx` (2 blocs) | lot 11 : propriété `exporter` (bouton « Exporter », TRA-026) | propriété `classe` (« rig-panneau ») | **Les deux** dans la signature (`…, dessous, exporter, classe, children`) et dans le type |
| 6 | `Pont\HistoriqueJarvitel.cs` | lot 19 : record renommé `EchangeJarvitel` → `ConversationJarvitel` (collision avec `Contrats\Socle\Jarvitel.cs`) | messages rangés par instant, écran repris par l'échange ouvert par une écriture | **Version origin + nom du lot 19** (décision du chef, 20/12) : seul `new EchangeJarvitel(` devient `new ConversationJarvitel(` ; `git diff origin/main` ne montre que ce renommage |
| 7 | `web\src\ecrans\analyseDca\PanneauAnalyseDca.tsx` (2 blocs) | lot 19 : le panneau ne lit plus le code `PROC_DCA`, l'aiguillage décide (`avecAnalyseDca`) | panneau reconnu par l'étape « Réclamation ou refus » du descripteur, flux analysé, `pourquoiPasCeFlux` (relecture finale du plan DCA) | **Version origin** (décision du chef : panneau DCA = origin/main) |
| 8 | `web\src\ecrans\analyseDca\PanneauAnalyseDca.test.tsx` (2 blocs) | lot 19 : `ecranDca(descripteur, avecAnalyseDca)` | `ecranDca(descripteur, plus)`, jumeau sans l'étape « Réclamation ou refus » | **Version origin** |
| 9 | `web\src\ecrans\formes\FormeSaisie.tsx` | lot 19 : prop `avecAnalyseDca` | `reclamerAvec(texte, idFlux)` | **Version origin** |
| 10 | `web\src\ecrans\EcranGenere.tsx` | lot 19 : prop `avecAnalyseDca` relayée à FormeSaisie | `HabitDesListes.Provider value="rig-panneau"` | **Version origin** : le seul apport de main ici était le relais `avecAnalyseDca` du lot 19, qui n'a plus de destinataire |

**Conséquence des n° 7 à 10, hors des 10 fichiers** : `web\src\plan\Aiguillage.tsx` et `Aiguillage.test.tsx` (fusionnés sans
conflit) portaient encore le relais du lot 19 (`avecAnalyseDca={proc.code === 'PROC_DCA'}` et son test). Origin résout le même
rouge de NomMetierCheck autrement (le panneau reconnaît le descripteur, aucun code d'écran). Garder les deux ferait deux mécanismes
pour une même décision, et `EcranGenere` d'origin n'accepte plus la prop (erreur TypeScript). Ces deux fichiers reprennent donc la
version d'origin, identique à la base : le lot 19 était seul à les avoir touchés. La ligne NomMetierCheck de
`docs\reconstruction\phase-3-bancs.md` décrit le correctif du lot 19 tel qu'il était le 18/12 : il est remplacé par celui d'origin.

## Preuves sur l'arbre réuni (`ee802df2`)

| Preuve | Commande | Résultat |
|---|---|---|
| Compilation de l'application, du serveur et des écrans React | `.\compiler.ps1` | **code 0** (« Compilation OK (C# et TypeScript) »), aucune `error CS` / `error TS` |
| Bancs des lots déjà dans main | `.\tests.ps1 Transverse` | **code 0** : TransverseAccueil (lot 3), TransverseAffaires (lot 7), TransverseDemandes (lot 2), TransverseExports (lot 11) VERTS |
| Banc du moteur des éditions du lot 1 | `.\tests.ps1 Editions` | EditionsMoteurCheck **VERT** (36 contrôles, 0 échec) ; EditionsCheck (banc d'origin) rouge, déjà rouge sur origin/main seul (plus bas) |
| Écrans React (dont `PanneauAnalyseDca.test.tsx`, accueil, barre de liste) | `.\tests.ps1 Vitest` | **code 0**, 2 024 tests verts |
| Les deux jeux de routes | `Serveur\Socle\Editions\ModuleEditions.cs` | `MapPost(RoutesEditions.Produire …)` + `RequireAuthorization` ; `MapGet("/editions/{greffe}/bordereau-lrar/{groupe}" …)` ; `MapGet("/editions/{greffe}/releve-compte-pc/{client:int}" …)` ; serveur de la copie démarré sur `ee802df` par `verifier-copie.ps1` (49 migrations) : il a servi l'accueil et l'écran généré des captures |
| 31 bancs qui lisent les fichiers en conflit (grep de leurs noms dans `tests\`) | `.\tests.ps1 <banc>`, un par un | **25 verts** : NouvelAccueil, Alertes, EcransMainBase, JarvitelDecisions, ChatJarvitel, CommandesWeb, ApercuEdition, DossierReel, PlanTravail, EcransGeneres, Saisie, NomMetier, Theme, Activite, EcransGeneresBase, Ged, MenuGestes, Onglets, Perf, RecopieDeuxSens, RecopieDroits, RecopieFiches, Requi, SocleAiguillage, SoclePreferences. AnalyseDcaJarvitel : rouge au premier passage (5 échecs, une analyse du flux 89220 « en cours » dans la base de dev partagée), **vert au second** (57 contrôles). 5 rouges, tous déjà présents d'un côté (plus bas) |
| Captures, bureau caché | `.\verifier-copie.ps1 -Compte arthur.lepley` (agent de test, pas celui de l'utilisateur) | **nouvel accueil** lu : widgets en panneaux (origin) et cloche des alertes du lot 3 avec sa pastille « 1 », barre du bas des familles ; **écran généré « Comptes annuels »** (PROC_DCA, forme Saisie, celui du panneau DCA) lu : 6 étapes dont « Réclamation ou refus », liste « Saisies du greffe » (200 lignes de la base 3801), récapitulatif d'une saisie dématérialisée avec son tableau des éditions et « Visualiser ». Captures (copiées de `%TEMP%\lot22\` au lot 27) : [`lot22-accueil.png`](captures/lot22-accueil.png), [`lot22-menu-dca.png`](captures/lot22-menu-dca.png), [`lot22-menu-dca2.png`](captures/lot22-menu-dca2.png), [`lot22-dca-ligne.png`](captures/lot22-dca-ligne.png) |

## Les éditions qu'origin apporte, en face des stories du plan

Le carnet R est absent de ce poste (décision du chef) : les stories sont nommées par le titre de leur lot dans le plan. « Recouvre »
veut dire : origin fabrique déjà ce que le titre de la story demande, par un autre chemin que le moteur du lot 1.

### Deux moteurs, côte à côte

| | Moteur du lot 1 (main) | Éditions d'origin (Raphaël, plans 72560f4a et e9308773) |
|---|---|---|
| Fichiers | `MoteurEditions.cs`, `FusionMaquette.cs`, `RenduPdf.cs`, `ExtracteursEdition.cs`, `DonneesEdition.cs`, `Contrats\Socle\Editions.cs` | `MaquettesV3.cs` (aiguille), `MoteurModelesHtml.cs`, `FluxModelesHtml.cs`, `FluxEditionsRcs.cs`, `FluxDepotPc.cs`, `FluxEtapesJudiciaires.cs`, `FluxEp/Epi/Epri/Ins.cs`, `FusionDocx.cs`, `FusionAspose.cs`, `DocumentPdf.cs`, `GreffeEditions.cs`, `Facture.cs`, `Kbis.cs`, `BordereauNumerisation.cs`, `DataMatrix.cs`, `BordereauLrar.cs`, `ReleveComptePc.cs`, `AvisAdmissionCreance.cs`, `AnnexesMinuteReda.cs` |
| Ce qu'il fait | **produit et range** : fusionne la maquette `.docx` (MQTT_NUM_DOCUMENT_DOCX), met en PDF, range dans GED_RIG, attache à l'édition (DMNED_NUM_DOCUMENT_EDITION), avance sa phase | **fabrique à la volée pour l'afficher** : rien n'est rangé en GED ni écrit sur l'édition |
| Entrée | `POST /socle/greffes/{greffe}/editions/produire` : droit V2 POOL_EDIT, transaction d'un geste, journal des gestes | `GET /ecrans-generes/{greffe}/editions/{id}/document` (« Visualiser » d'une édition non produite : `EditionsV2.DocumentAsync` → `MaquettesV3.DocumentEditionAsync`), `GET /editions/{greffe}/bordereau-lrar/{groupe}`, `GET /editions/{greffe}/releve-compte-pc/{client}` : agent admis, sans droit V2 |
| Données | un `IExtracteurEdition` par entité source, trouvé seul | un extracteur par processus d'édition V2 (EDIT_EPI, EDIT_INS, EDIT_EP, EDIT_EPRI, EDIT_DEPOT, EFORMA_LOT2, CDAS_LOT2…) |
| Doublons à trancher | fusion `.docx` : `FusionMaquette` ↔ `FusionDocx` ; données : `ExtracteursEdition` (et ceux des lots 9 : INSTANCE, DOSSIER_RCS) ↔ `FluxEtapesJudiciaires` / `FluxEditionsRcs` | |

La règle (8) du plan (« tout document passe par le moteur du lot 1, jamais par un moteur à part ») n'est pas tenue par l'apport
d'origin. Choisir le point d'entrée revient à l'utilisateur : ce lot ne retire ni ne raccorde rien.

### Édition par édition

| Édition d'origin | Fichiers | Entrée | Sortie | Story du plan recouverte |
|---|---|---|---|---|
| Modèles « RIG .html » (690 des 717 modèles prioritaires) : lettres d'envoi RCS, certificats de dépôt, EP d'instance, convocations… | `MoteurModelesHtml.cs`, `FluxModelesHtml.cs`, `FluxEditionsRcs.cs`, `FluxDepotPc.cs`, `FluxEtapesJudiciaires.cs`, `FluxEp.cs`, `FluxEpi.cs`, `FluxEpri.cs`, `FluxIns.cs` | Visualiser (`/ecrans-generes/{greffe}/editions/{id}/document`) | `.doc` (archive web que Word ouvre) | **SED-001** (lot 1) : le même besoin, produire un document depuis sa maquette, par un autre moteur. **TRA-013/014** (lot 9, courriers) : les modèles de courrier RIG .html y passent déjà |
| Facture FACT_3_IMP | `Facture.cs`, `DocumentPdf.cs` | Visualiser | PDF | **SED-001** (un type de document) |
| Extrait Kbis KBISXML_1_PDF | `Kbis.cs`, `DocumentPdf.cs` | Visualiser | PDF | **SED-001** |
| Bordereau de numérisation CDCA_2_IMP (DataMatrix lu par le poste de numérisation) | `BordereauNumerisation.cs`, `FusionDocx.cs`, `DataMatrix.cs` | Visualiser | `.docx` | **SED-001** ; touche **SED-009** (lot 15, GED du greffe : rangement des pièces scannées) |
| Listes Word FUSION_ASPOSE (LOT2_CLOT_RECAP, LOT2_SURVBOD_LST_CQ…) | `FusionAspose.cs`, `FusionDocx.cs` | Visualiser | `.docx` | **SED-001** |
| Bordereau des LRAR BORDLRAR_LOT2 | `BordereauLrar.cs`, `GreffeEditions.cs`, `DocumentPdf.cs` | `GET /editions/{greffe}/bordereau-lrar/{groupe}?date=` | PDF | **TRA-010** (lot 8, bordereau des recommandés) |
| Envoi et retours La Poste des LRAR Premium | `Serveur\Socle\Echanges\LrarEnvoi.cs`, `LrarRetours.cs`, `Base\migrations\EDI-065_flux-entrants-statuts-la-poste.sql` | traitements de fond | — | **TRA-011** (retour), et en partie **TRA-012** (NPAI) — lot 8 |
| Avis d'admission de créance ETCREA_Avis | `AvisAdmissionCreance.cs`, `MaquettesV3.DocumentAsync` | Visualiser d'un état posé par la V3 (`ApercuEtatV2`) | PDF | SED-001 (type de document) ; domaine des créances, hors TRA/SED |
| Relevé de compte PC (Expresso) | `ReleveComptePc.cs` | `GET /editions/{greffe}/releve-compte-pc/{client}` | PDF | aucune story SED ni TRA-009 à 014 |
| Pièces de la minute REDA | `AnnexesMinuteReda.cs`, `Pont\AnnexesMinuteReda.cs` | aucune route : seul le banc EditionsCheck l'appelle | — | proche de **SED-011** (documents d'une affaire judiciaire, lot 15), à confirmer |

**Non recouvertes par origin** : SED-002 (production à la validation, lot 1), SED-003 et SED-013 (suivi des documents produits,
visionneuse — origin affiche, sans suivi), SED-004 à SED-007 (files, lots d'impression, imprimantes), SED-008 (envoi par courriel),
SED-010, SED-015 à SED-019, TRA-009 (saisie d'une LRAR).

## Rouges constatés, déjà présents d'un côté

Chaque rouge de l'arbre réuni est rejoué sur une copie séparée d'origin/main seul (`ab2369e7`) et de main seul (`26cc2073`) :
**aucun rouge n'est apporté par la fusion**.

| Banc | Arbre réuni | origin/main seul | main seul | Verdict |
|---|---|---|---|---|
| **EditionsCheck** (banc d'origin) | 338 échecs sur 508 | 338 échecs, listes **identiques ligne à ligne** (`diff` → 0), 170 OK de chaque côté | banc absent | rouge d'origin. Cause écrite par le banc : les dossiers, factures, créances et lettres comparés à RIG v2 manquent dans la base V3 de dev (« compléter la copie de dev : .\donnees-dev.ps1 -Completer ») |
| **CharteCheck** | 1 : « la barre des onglets : la maison, les onglets, le + » | même échec | VERT | rouge d'origin |
| **ActualitesCheck** | 1 : « la tuile lit le dépôt partagé, et l'ensemence au premier démarrage » | même échec | VERT | rouge d'origin |
| **SocleIdentiteCheck** | 2 : SOC-001 CA08 et son jumeau | — | les mêmes, notés par le lot 19 (`phase-3-bancs.md` : `REC-013_vidiged-base.sql`, colonnes de mot de passe) | rouge de main, connu |
| **SoclePassageCheck** | 1 : SOC-022 CA01, carnet absent du poste | — | le même, noté par le lot 19 | rouge de main, connu (carnet) |
| **ParcoursCompletCheck** | 26 | 27 = les 26 + PROC_FCLIENT (sonde corrigée par le lot 19) | 26 = 25 communs + PROC_CLOT (réparé par origin) | les 26 de la fusion sont tous rouges sur origin seul ; la fusion en répare deux (PROC_CLOT, PROC_FCLIENT). Le seul absent de main, « PROC_COMMANDES_WEB porte de Jarvitel, sans Autowin », est une sonde ajoutée par origin et rouge sur origin seul |
| AnalyseDcaJarvitelCheck (banc d'origin) | 5 au premier passage, **VERT au second** | 4 (analyse n° 76 du flux 89220 « en cours » puis « interrompue ») | banc absent | dépend de l'état des analyses du flux 89220 dans la base de dev partagée, pas du code |
- **TransverseAffairesCheck, TransverseDemandesCheck** : verts (code 0), mais le surveillant de supervision
  (`Serveur\Socle\Supervision\Surveillant.cs:81`, inchangé depuis le 21/11 des deux côtés) journalise une
  `OperationCanceledException` à l'arrêt de l'hôte de test, après le verdict. Bruit d'arrêt existant, sans effet sur le code de sortie.
