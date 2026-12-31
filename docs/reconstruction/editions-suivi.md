<!-- fix-ok: notice écrite en plusieurs temps (preuves de la suite complète ajoutées après coup, menu déplacé de « Suivis » à « Formalités » sur mesure de MenuGestesCheck) -->
# Suivre les documents produits (SED-003) et les voir pivoter (SED-013)

Lot 12 du plan-78e3a1ea (« Reconstruction de RIG — phase 3 », fil chef conv-892), 20/12/2026. Stories SED-003 (suivre, rééditer, supprimer ou
restaurer un document déjà produit) et SED-013 (afficher un document produit, un PDF ou une image, et en faire pivoter les pages) de
`R\carnet\socle-editions.json`.

> **Le carnet n'est pas sur ce poste** (décision du chef : ne plus le chercher). Les critères cités par les bancs (`SED-003 CA01` à `CA08`,
> `SED-013 CA01` à `CA04`) sont numérotés d'après le comportement de RIG v2 décrit ici : **à recaler sur les CAxx du carnet**, et la mesure
> `avancement_carnet.py --fichier socle-editions.json --reste` reste à jouer sur un poste qui a le carnet.

## Ce qui existe maintenant

| Couche | Fichier | Rôle |
| --- | --- | --- |
| Contrat | `Contrats\Socle\EditionsSuivi.cs` | `RoutesEditionsSuivi` (liste, rééditer, supprimer, restaurer, pivoter ; fonction `POOL_EDIT`), `DocumentProduit`, `ModesReedition` |
| Serveur | `Serveur\Socle\Editions\Suivi\ModuleSuiviEditions.cs` | les routes : `{greffe}`, agent admis, base V3 du catalogue, droit V2 `POOL_EDIT` (`ServiceDroits.VerifierAsync`), geste en transaction et journal (`EcrivainsEcrans.JouerAsync`) |
| | `LectureDocumentsProduits.cs` | la « File des éditions » de RIG v2 restreinte aux éditions dont le document est produit, et les supprimées sur demande |
| | `GestesDocumentsProduits.cs` | rééditer (trois reprises), supprimer, restaurer, pivoter une page |
| | `RotationPdf.cs` | la rotation d'une page d'un PDF (PDFsharp, attribut `/Rotate`, sans perte) |
| Pont | `Pont\EcranDocumentsProduits.cs` | `Lire`, `Agir` (un geste), `Document` (le document produit, et le nombre de pages d'un PDF) |
| Écran | `web\src\ecrans\EcranDocumentsProduits.tsx` | écran NEUF « Documents produits » (`PROC_DOCUMENTS_PRODUITS`), au style des écrans générés (critères derrière « Filtres », cases à cocher et « Tout cocher » comme toute liste) : la ligne cliquée porte les gestes, les lignes cochées se suppriment ou se restaurent ensemble (un geste serveur par édition) |
| Affichage | `web\src\plan\Visionneuse.tsx` | `VisionneuseDocument` : la zone document de la visionneuse, seule, page par page, avec les rotations |
| Inscriptions | `Pont\MenuAccueil.cs` (« Formalités », après « Demandes reçues » : en V2 la console des demandes ouvre la File des éditions ; « Suivis » est plein, 8 écrans au plus), `Pont\CatalogueEcrans.cs` (GED), `web\src\plan\Aiguillage.tsx`, `web\src\accueil\IconeMenu.tsx`, `tests\MenuGestesCheck\Program.cs` (écran sans fiche V2) | |

**Rien n'est dupliqué** : le verdict de suppression est celui du panneau Éditions (`LecteurEditionsAttente.MotifsSuppressionAsync`, ajouté au
fichier, les sept règles d'`IsEditionSupprimable` dans leur ordre, au mot près), l'écriture de la suppression aussi
(`EcrivainEditionsAttente.SupprimerAsync`, passée de `private` à `internal`) ; le document se lit par la route du document produit
(`RoutesEcransGeneres.DocumentEdition`, `EditionsV2.DocumentAsync`) et s'ouvre comme dans le tableau des éditions
(`EcranGenere.OuvrirEditionAsync` : PDF ou image à l'écran, Word par Windows comme RIG v2) ; le fichier réécrit dans une archive de la GED est
celui que `FichierGed` choisit (`FichierGed.Remplacer`, même règle qu'`Extraire`). Une reprise qui refait le document passe par le **moteur
commun du lot 1** (`MoteurEditions.ProduireUneAsync`, règle 8 du plan). Aucune migration : toutes les tables lues et écrites sont des tables
V2 recopiées (`v2.DEMANDE_EDITION`, `v2.DEMANDE_EDITION_SUPPRIMEE`, `v2.GED_RIG`…).

### Pour les autres lots

| Besoin | Point d'entrée |
| --- | --- |
| Savoir si une édition se supprime, quelle que soit sa phase | `LecteurEditionsAttente.MotifsSuppressionAsync(base, ids, ct)` : par édition, `null` ou le motif de RIG v2 |
| Supprimer une édition dans votre geste | `EcrivainEditionsAttente.SupprimerAsync(geste, id, colonnes, ct)` (copie dans les supprimées, rééditées détachées, historique, événements) |
| Réécrire le fichier d'un document de la GED | `FichierGed.Remplacer(archive, nomFichier, fichier, out motif)` |
| Montrer un document produit dans un écran | `VisionneuseDocument` (`web\src\plan\Visionneuse.tsx`) avec ce que rend `EcranDocumentsProduits.Document` |

## Sources RIG v2 (D:\RigApplication\Source)

- `RIG\EXE\Accueil\PROC_PoolEdition\PoolEdition.cs` — la « File des éditions » (`PROC_POOLEDITION`, fonction `POOL_EDIT`,
  `RigConsoleAccueil.cs:35`) : la recherche (`_GetRequete` :345-516, `_GetCriteresRecherche` :520-664), les supprimées (:666-672), la colonne
  « Réédition » (:1507-1514), « Supprimer une édition » (:930-967, :1043-1091), « Restaurer une édition supprimée » (:1214-1238).
- `PoolEditionProprietes.cs._Valider` (:206-317) — la reprise : « Simple réémission », « Régénération du document », « Régénération des
  données », « Voulez-vous supprimer l'ancienne édition ? ».
- `Outils\DLL\RigMetier\Edition\DemandeEditionSupprimee.cs:45-67` — la restauration (chaque `DMNES_` en `DMNED_`).
- `Outils\AmiDLL\AmiDocumentViewer\DocumentViewer.cs:1217-1222` (Rotate : 90° à chaque clic, horaire ou anti-horaire, à l'écran) et
  `RIG\DLL\Processus\PROC_PDF_WRITER\OPE_ROTATION.cs:49-71` (90°, -90°, 180° sur les pages choisies, écrits dans le PDF par
  `AmiAsposePdf.RotationPagesPdf`).

## Les critères (numérotés par le lot, à recaler sur le carnet) et leurs preuves

| Critère | Ce qui est prouvé | Banc |
| --- | --- | --- |
| SED-003 CA01 | la liste des documents produits, les plus récents d'abord, sans l'édition qui n'a pas de document ; sa demande, son état, sa réédition, ses pages, son type ; les critères (libellé, n° de demande, de dossier ou d'édition, destinataire ou courriel, date de création, « Uniquement mes éditions ») ; le pont de l'écran | `EditionsSuiviCheck` ; `EcranDocumentsProduits.test.tsx` |
| SED-003 CA02 | « Inclure les supprimées » : l'édition supprimée, son auteur et sa date ; sans la case, elle n'y est pas | `EditionsSuiviCheck` ; vitest |
| SED-003 CA03 | simple réémission : la réédition marquée de l'originale, son document recopié sous un numéro neuf, « générée », au nom de l'agent ; « Originale Rééditée » / « Réédition » ; au journal ; refus (sans document, en cours, reprise inconnue), rien d'écrit | `EditionsSuiviCheck` ; vitest |
| SED-003 CA03, lot 24 du plan-30d57fd7 | une réédition s'imprime au greffe : elle ne repart jamais au lot de la plieuse (`OPE_TABLOT2.cs:762-766` de la 2026.6.6) | `EditionsSuiviCheck` |
| SED-003 CA04 | régénération du document : le PDF refait par le moteur commun depuis la copie du flux ; régénération des données : le flux retiré, la réédition attend « à générer » avec le motif du moteur | `EditionsSuiviCheck` |
| SED-003 CA05 | « Supprimer l'ancienne édition » : non supprimable, elle est conservée (message de RIG v2) et la nouvelle est une réédition ; supprimable, elle est supprimée et la nouvelle ne la réédite pas | `EditionsSuiviCheck` ; vitest |
| SED-003 CA06 | supprimer : refusé au mot près (coffre-fort, courriel préparé, en cours…), rien d'écrit ; la liste grise « Supprimer » avec le même motif ; accepté : copie dans `v2.DEMANDE_EDITION_SUPPRIMEE` à son auteur, réédition détachée, journal — **contre-épreuve** | `EditionsSuiviCheck` ; vitest |
| SED-003 CA07 | restaurer : l'édition revient (nouvel identifiant, mêmes valeurs et document), retirée des supprimées, au journal ; pas deux fois | `EditionsSuiviCheck` ; vitest |
| SED-003 CA08 | sans `POOL_EDIT` : 403 sur la liste et sur chaque geste, rien d'écrit ; le pont dit le refus | `EditionsSuiviCheck` |
| SED-013 CA01 | le document produit s'ouvre : un PDF (avec son nombre de pages), une image ; par le pont de l'écran | `EditionsSuiviCheck` |
| SED-013 CA02 | une page pivote de 90°, écrite dans le PDF de la GED sous le même numéro, les autres pages intactes ; la rotation inverse rend la page d'avant ; 180° et -90° ; au journal — **contre-épreuve** | `EditionsSuiviCheck` |
| SED-013 CA03 | ne pivotent pas, rien d'écrit : un angle hors des trois, une page absente, une image, une édition sans document ou en cours | `EditionsSuiviCheck` |
| SED-013 CA04 | la visionneuse montre la page choisie d'un PDF, la fait pivoter par le serveur puis relit le document ; une image pivote à l'écran seulement | `EcranDocumentsProduits.test.tsx` |

## Preuves (20/12/2026)

- `.\tests.ps1 EditionsSuivi` : **25 contrôles, 0 échec, code 0** (base jetable, vrai serveur en mémoire, PDF de trois pages produit par la
  route du moteur commun, relu par PdfPig).
- Contre-épreuve : le verdict de suppression retiré du geste (`GestesDocumentsProduits.SupprimerAsync`) et la rotation calculée mais non posée
  (`RotationPdf.Pivoter`) → **code 1, 4 échecs** (SED-013 CA02 ×2, SED-003 CA06, puis une exception en cascade : l'édition au coffre-fort
  supprimée à tort n'est plus dans la liste). Code remis, banc rejoué : 25/25, code 0.
- `web` : `npx vitest run src/ecrans/EcranDocumentsProduits.test.tsx` → **8 tests, 0 échec** ; `.\tests.ps1 WebVitest` → **2 159 tests, 0 échec** (2 150 sur la copie propre du même commit).
- `.\tests.ps1 ParcoursComplet` avec `RIGV3_PARCOURS=PROC_DOCUMENTS_PRODUITS` → **1/1 ligne verte, code 0** (sonde
  `tests\ParcoursCompletCheck\Sondes\DocumentsProduits.cs` : pivoter de 45° refusé sans rien écrire, puis supprimer et restaurer par le pont,
  relus dans la liste ; données lues depuis la base).
- **À l'écran**, application et serveur construits depuis la copie du lot, bureau caché, agent `adminjouguet` (porteur de `POOL_EDIT`, pas
  l'agent de l'utilisateur), branchés sur une **copie jetable** des trois bases de dev (sauvegarde `COPY_ONLY` puis restauration, supprimées
  ensuite ; la base partagée n'a pas bougé : journal 1 583 lignes, 2 956 documents produits, 200 supprimées, avant comme après). Trois
  documents produits par la route du moteur commun (demande D2634600087), puis sur l'écran « Documents produits » : le certificat de dépôt
  d'actes ouvert dans la visionneuse, sa page pivotée de 90° (« La page 1 du document … a pivoté de 90° : elle est enregistrée ainsi. »),
  réédité en régénérant le document (« … est rééditée (n° 4454831). Son document est produit. », « Réédition » / « Originale Rééditée »),
  la réédition supprimée après confirmation, retrouvée par « Inclure les supprimées » (« Supprimée le 20/12/2026 par adminjouguet »), puis
  restaurée (n° 4454832) ; en sombre, le même document rouvert toujours pivoté, redressé de -90°, une réédition supprimée puis restaurée
  (n° 4454833). Chaque geste est au journal des gestes de la copie (« philippe adminjouguet a modifié le document de l'édition … »,
  « a créé », « a supprimé »). Captures (copiées de `%TEMP%\lot12\` au lot 27) — clair : [`lot12-pivot-clair.png`](captures/lot12-pivot-clair.png),
  [`lot12-reedite-clair.png`](captures/lot12-reedite-clair.png), [`lot12-supprime-clair.png`](captures/lot12-supprime-clair.png),
  [`lot12-supprimees-clair.png`](captures/lot12-supprimees-clair.png), [`lot12-restaure-clair.png`](captures/lot12-restaure-clair.png) ;
  sombre : [`lot12-ecran-sombre-1.png`](captures/lot12-ecran-sombre-1.png), [`lot12-visionneuse-sombre-1.png`](captures/lot12-visionneuse-sombre-1.png),
  [`lot12-pivot-sombre.png`](captures/lot12-pivot-sombre.png), [`lot12-supprimees-sombre.png`](captures/lot12-supprimees-sombre.png),
  [`lot12-restaure-sombre.png`](captures/lot12-restaure-sombre.png).

- `.\compiler.ps1` → **code 0** (application, serveur, écrans React).
- `.\tests.ps1` complet (105 bancs, 23 h 10 → 0 h 31) : 19 rouges. **Deux venaient de ce lot**, corrigés et rejoués verts :
  `MenuGestesCheck` (« Suivis » à 9 écrans → l'écran va dans « Formalités ») et `WebVitest` (la règle des listes en tableau exige les cases à
  cocher ; le test des panneaux ne connaissait pas `EcranDocumentsProduits.Lire`). Les autres, **rejoués sur une copie propre du même commit
  de départ (0bc490d1, sans ce lot)** : identiques des deux côtés — `TransverseAccueilCheck` (TRA-018 CA05), `OngletsCheck` (couleurs des
  pastilles), `EcransMainBaseCheck` (9), `CouvertureV2Check` (3), `EchangesCheck` (sources V2 qui ne compilent plus) — ou verts des deux
  côtés une fois loin de minuit — `EcransGeneresBaseCheck`, `SocleCourrielsCheck` (contrôles « du jour ») ; et les rouges déjà nommés par
  le plan : `ActualitesCheck`, `EditionsCheck` (origin), `GedCheck`, `SaisieCheck`, `SimuEdiCheck` (ne compilent plus), `NumerotationSeriesCheck`,
  `SoclePassageCheck`, `SocleIdentiteCheck`, `SocleSupervisionCheck`, `ParcoursCompletCheck` (169/197, la ligne `PROC_DOCUMENTS_PRODUITS` verte).
  Après les deux corrections : `EditionsSuiviCheck`, `MenuGestesCheck`, `NouvelAccueilCheck`, `PlanTravailCheck` verts.
- Les captures ont été prises **avant** l'ajout des cases à cocher et le déplacement de l'écran dans « Formalités » (il s'ouvrait par
  « Suivis ») : ces deux retouches sont prouvées par `EcranDocumentsProduits.test.tsx` et `MenuGestesCheck`, pas par une capture.

## Écarts nommés (codé comme RIG v2, à valider)

| Écart | Pourquoi |
| --- | --- |
| La liste ne montre que les éditions **dont le document est produit** (et les supprimées) | celles qui attendent se suivent au panneau Éditions de la vue du dossier ; la File des éditions de RIG v2 les mêle |
| Critères non repris : file différée, jugements seuls, courriels seuls, date d'émission, spool d'impression ; la recherche du courriel est un `LIKE` | files et lots d'impression : lot 13 ; RIG v2 cherche le courriel par `CONTAINS` sur un index plein texte que la base V3 n'a pas |
| Une édition **en cours de traitement** (phase en T) ne se reprend ni ne pivote | RIG v2 ne le vérifie pas ; le programme qui la tient la réécrirait |
| Une simple réémission d'une édition **sans document** est refusée | RIG v2 la passerait « générée » sans rien à montrer |
| La reprise ne rejoint ni groupe d'impression ni numéro de recommandé (`TableauEditionLot2Parametre.SauveDiffere`) | files et lots d'impression : lot 13 |
| Une reprise « document » ou « données » qui ne se produit pas **attend** (phase I ou C) avec le motif du moteur | RIG v2 la laisse au service d'édition ; la V3 la produit tout de suite par le moteur commun quand elle le peut |
| La rotation d'un PDF est **écrite dans le document**, sous le même numéro (toutes les éditions qui le portent le voient pivoté) ; une **image** pivote à l'écran seulement | comme `OPE_ROTATION` (PDF) et la visionneuse de RIG v2 (image, à l'écran) ; la rotation inverse rend la page d'avant |
| Supprimer ou restaurer **plusieurs** lignes cochées | RIG v2 le fait une à une (menu de la ligne) ; ici un geste par édition, chacune jugée seule, chaque refus dit avec son motif |
| Restaurer crée une **nouvelle** édition (nouvel identifiant) | comme RIG v2 (`DemandeEditionSupprimee.CreateDemandeEdition`) ; RIG v2 le fait en deux ordres sans transaction, la V3 en une |
| Une édition **non produite** ouverte par la route du document passe par l'autre moteur (`MaquettesV3`, « Visualiser » d'origin) | décision du lot 22 : les deux points d'entrée coexistent ; ce lot ne suit que les documents produits |
| Coexistence | la recopie V3 → V2 ne porte pas `v2.DEMANDE_EDITION` ni `v2.GED_RIG` (décision du lot 10) : un geste fait ici n'atteint pas RIG v2 d'un greffe en coexistence |
| Heure du geste (rééditer, supprimer, restaurer, pivoter) : l'heure du greffe (`HorlogeGreffe.MaintenantAsync` : `TimeProvider` du serveur lu au fuseau de sa fiche du catalogue ; SED-015 CA05, lot 35), plus `DateTime.Now` du serveur | un greffe sans fuseau au catalogue est refusé (409, `HorlogeGreffe.SansHeure`) |
| Ce qui ne se fait pas depuis ce poste | la mesure `avancement_carnet.py` (carnet absent) |
