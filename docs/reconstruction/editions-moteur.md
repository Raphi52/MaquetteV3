# Le moteur commun des documents (SED-001) et la production à la validation (SED-002)

Lot 1 du plan-78e3a1ea (« Reconstruction de RIG — phase 3 », fil chef conv-892), 18/12/2026. Stories SED-001 et SED-002 de
`R\carnet\socle-editions.json`.

**Avant ce lot, la V3 ne fabriquait aucun document** : ses écrivains posaient les éditions dans la file (`v2.DEMANDE_EDITION`, phase C ou I)
et attendaient le service d'édition de RIG v2. Le moteur fabrique maintenant le PDF lui-même, depuis la maquette Word du greffe.

> **Le carnet n'était pas sur ce poste** (`C:\Users\raphael.vilain\Documents\Autowin\refonte-rig` absent ; aucun `socle-editions.json` ni
> `avancement_carnet.py` sur `C:\Users\arthur.lepley` ni `D:\`). Les critères cités par le banc (`SED-001 CA01` à `CA07`, `SED-002 CA01` à
> `CA04`) sont numérotés d'après le comportement de RIG v2 décrit ici : **à recaler sur les CAxx du carnet**, et la mesure
> `avancement_carnet.py --fichier socle-editions.json --reste` reste à jouer sur un poste qui a le carnet.

## Pour les autres lots : le seul chemin de production

| Besoin | Point d'entrée |
| --- | --- |
| Produire une édition que votre geste vient de poser | `MoteurEditions.ProduireUneAsync(geste, codeGreffe, idEdition, ct)` (`Serveur\Socle\Editions\MoteurEditions.cs`) : dans **votre** transaction ; ajoutez sa `Trace` à vos traces et son `Edition` à vos `Editions` |
| Produire plusieurs éditions choisies par l'agent | `MoteurEditions.ProduireAsync(geste, codeGreffe, ids, ct)` ; route `POST /socle/greffes/{greffe}/editions/produire` (`RoutesEditions.Produire`, corps `DemandeProduction`), fonction V2 `POOL_EDIT` (« Pool d'édition lot 2 » : 186 comptes de RIG_DEV la portent ; `TABEDIT3` n'est donnée à aucun rôle) |
| Fabriquer un PDF sans base (aperçu, banc) | `MoteurEditions.Fabriquer(maquetteDocx, new DonneesFusion(simples, flux))` |
| Donner les données d'une nouvelle entité source | une classe qui implémente `IExtracteurEdition` (`ExtracteursEdition.cs`) : trouvée seule, aucune liste à compléter |
| Donner les données d'une édition ponctuelle | un flux `DOCUMENT/ETAPE/OPERATION/ULT` rangé par `EditionsV2.FluxAsync`, posé dans `DMNED_NUM_DOCUMENT_FLUX` |

Ce qui est produit : l'édition doit avoir une maquette (`DMNED_CODE_MAQUETTE` → `v2.MAQUETTE.MQTT_NUM_DOCUMENT_DOCX`, un .docx de
`GED_RIG`), un type `FUSION_RIG` ou `FUSION_ASPOSE`, une phase que le service de RIG v2 prend (`C`, `I`, ou leurs erreurs `CZ`, `IZ`, `GZ`) et
pas encore de document. Le PDF va dans `GED_RIG` (archive ZIP de `<guid>.pdf`, référence `DEMANDE_EDITION.DMNED_NUM_DOCUMENT_EDITION`,
`GDRG_NB_PAGE`) ; l'édition passe en `G` si elle s'affiche avant impression, sinon `P` (prête à imprimer) si elle s'imprime, sinon `E`
(émise) ; le geste va au journal (famille `demande`, « a modifié »). La route du document produit (`RoutesEcransGeneres.DocumentEdition`)
et l'aperçu de la vue du dossier le relisent sans changement.

## Comment le document est fait

1. **Les données** (`DonneesEdition.cs`, `ExtracteursEdition.cs`) : le flux de l'édition s'il est dans la GED ; sinon l'extracteur de son
   entité source compose le flux (la V3 n'a pas le moteur C++ de RIG v2, `MoteurCPP.GenererFichierDonneesLot2`) et le range dans la GED,
   comme `PlugIn_E_FUSION_RIG.Extraire` ; plus les valeurs du greffe (`v2.PARAM_EDITIONS` : `NomMaj`, `VilleMin`… ; le type du greffe et
   de son tribunal dans `ref.Greffe` et `ref.TypeGreffe`, importés de `CODE_GREFFE`/`TYPE_GREFFE`, par `GreffeEditions.TribunalAsync` depuis
   le lot 34 : `TypeEtNomGreffeMin`, `TypeGTC`…), la date de génération et le destinataire (`DesignationDestinataire`, `AdresseDestinataire` ; « document interne » :
   ni l'un ni l'autre), comme `FusionDocx.PreparerDonneesGreffe`. Lot 1 : l'extracteur `PROC_COLL` (procédure collective : étape
   « Affichage PC », opérations « Infos PC », « Entreprise de la PC », « Infos Dossier RCS ») et l'étape commune « Info general sur la
   demande » (coordonnées du greffe des pieds de page).
2. **La fusion** (`FusionMaquette.cs`) : les règles de `RigEditionLot2\Fusion\FusionRigAspose` sans Aspose — champs `MERGEFIELD` (nom = premier
   mot du code, même coupé en plusieurs courses), régions `TableStart:X`/`TableEnd:X` (étape à la racine, opération dans une étape,
   opération orpheline), champs `Etape-Operation-Ult`, valeurs décodées et nettoyées (`;cr;;lf;` → saut de ligne), région sans donnée
   supprimée, région répétée par ligne (dans un paragraphe, une ligne de tableau ou des paragraphes).
3. **La mise en page** (`RenduPdf.cs`, PDFsharp, licence MIT) : page, en-têtes et pieds (première page différente), styles, paragraphes,
   tabulations, tableaux, images, zones de texte, champs `PAGE`/`NUMPAGES`.

## La production à la validation (SED-002)

Le panneau **Éditions** de la vue du dossier (`web\src\plan\Editions.tsx`, inchangé) est l'écran de choix : documents, destinataires
(ajouter, retirer) et canaux (impression, coffre-fort, courriel, Tribunal digital). Son bouton **Envoyer** (le « Valider » de
`PROC_TABLEAU_LOT3` de RIG v2) enregistre ces choix, puis — nouveau — fait produire par le moteur les documents des éditions de l'affaire qui
l'attendent (`ProductionALaValidation`, `Pont\PlanTravailEditions.cs`) : la barre dit « n documents produits » ou, pour chaque édition non
produite, le motif de RIG v2. Une édition en cours de traitement ou déjà produite n'est pas renvoyée. **Sans aucune retouche**, le serveur refuse
l'enregistrement (« Aucun changement : rien n'est enregistré. ») mais la production part quand même : « Valider » de RIG v2 met la file au
service dans tous les cas. Un vrai refus ne produit rien. Un serveur d'avant ce lot (route inconnue, 404) ne produit rien : « Envoyer » garde
son seul message, comme avant. Banc : `PlanTravailCheck` (« SED-002 CA04 » : Envoyer sans retouche fait produire la seule édition qui attend,
pas celle déjà produite ni celle en cours ; contre-épreuve rouge en retirant la production sans retouche → code 1).

## Preuves (18/12/2026)

- `.\tests.ps1 -Filtre EditionsMoteur` : **36 contrôles, 0 échec, code 0** (`tests\EditionsMoteurCheck`, base jetable, vrai serveur en mémoire,
  vraie maquette `3801_CERT_FAILLITE` de la copie de RIG_DEV).
- Contre-épreuves rouges : la région « Affichage_PC » qui ne retrouve plus l'étape « Affichage PC » → **code 1, 3 échecs** (SED-001 CA01,
  CA02) ; le pont qui renvoie aussi les éditions en cours ou déjà produites → **code 1, 2 échecs** (SED-002 CA04). Fichiers restaurés.
- Copie de dev : `tests\EditionsMoteurCheck\binverif\Debug\net10.0-windows\EditionsMoteurCheck.exe --copie-dev <pdf> 3801_CERT_FAILLITE 27791`
  → **code 0** : le certificat de faillite de « La SARL Bellevision » (2025RJ0445, RCS 919 084 491, LJ du 23/07/2025, clôture pour
  insuffisance d'actif du 03/03/2026), une page, logo du greffe en en-tête, pied « Palais de Justice … 04.56.58.50.50 ». La copie de dev est
  **lue** (SELECT seul) puis recopiée dans une base jetable : rien n'est écrit dans la copie partagée.
- Écran de choix, application et serveur construits depuis la copie du lot, sur le bureau caché, branchés sur une **copie jetable** des bases
  de dev (sauvegarde `COPY_ONLY` puis restauration, supprimées ensuite) : affaire 2022B02133 « Bellevision », édition « Certificat de faillite »
  pour « Maître Jean MANDATAIRE », canal Impression (IMP_GREFFE) ; « Envoyer » → barre « Aucun changement à enregistrer. 1 document produit. »,
  édition en `P` avec son PDF d'une page dans `GED_RIG`, geste au journal (« FSI ADMINSINTES a modifié l'édition « Certificat de faillite »
  pour Maître Jean MANDATAIRE »). Captures en clair et en sombre (prises avant le dernier remaniement du pont, qui garde l'envoi au
  serveur même sans retouche ; ce remaniement est prouvé par `PlanTravailCheck`) : [`lot01-choix-clair.png`](captures/lot01-choix-clair.png),
  [`lot01-choix-sombre.png`](captures/lot01-choix-sombre.png) (copiées de `%TEMP%\lot1-sed\` au lot 27, qui les a relues : 2022B02133
  Bellevision, « Certificat de faillite » pour Maître Jean MANDATAIRE, IMP_GREFFE, « Aucun changement à enregistrer. 1 document produit. »).
- Deux défauts trouvés par ce parcours et corrigés : la route exigeait `TABEDIT3`, qu'aucun rôle de RIG_DEV ne porte (→ `POOL_EDIT`) ;
  « Envoyer » sans retouche ne produisait rien (refus « Aucun changement » avant la production).

## Lot 34 (22/12/2026) : le tribunal du greffe lu dans `ref`, une seule source

Objection du juge final : `DonneesEdition` lisait le type du greffe dans `v2.CODE_GREFFE` et `v2.TYPE_GREFFE`, quand `GreffeEditions` lisait
déjà `ref.Greffe` et `ref.InformationGreffe` (REF-001 puis REF-002) : un document pouvait mélanger les deux. La lecture est maintenant
**une seule**, `GreffeEditions.TribunalAsync(cn, code, ct, tx)` (ligne `ref.Greffe` du greffe et son `ref.TypeGreffe`, jointure interne
comme `RigGreffe.ParamEdition._ChargerTypeGreffe`, `RigGreffe.cs:1685-1714`, Release/2026.6.2) : le moteur des documents, les modèles HTML
(`MoteurModelesHtml.GreffeAsync`, qui l'écrivait à part) et la description du greffe (TRA-025, `transverse-reglages.md`) la prennent. Code du
greffe : celui de l'édition (`codeGreffe` de la route), comme RIG v2 (`greffe.CodeGreffe`, `:1643`).

Le jeu du banc passe `TYPE_GREFFE` et `CODE_GREFFE` par le vrai import (`tests\Communs\ImportReferentiels.cs`, décision du lot 30), puis
réécrit la V2 en « perime » ; la lettre du banc imprime `TypeEtNomTribunalMin`, `TypeTribunalMaj` et `TypeGTC`.

- `.\tests.ps1 EditionsMoteur` sur le code d'avant, contrôle écrit d'abord : **code 1, 1 échec** (SED-001 CA02 : « TRIBUNAL Tribunal perime
  de la V2 de Grenoble / TRIBUNAL PERIME DE LA V2 / GTC perime… »). Après : **37 contrôles, 0 échec, code 0** (« TRIBUNAL Tribunal de
  Commerce de Grenoble / TRIBUNAL DE COMMERCE / GTC Banc »).
- Contre-épreuve : `TribunalAsync` rebranchée sur `v2.CODE_GREFFE` / `v2.TYPE_GREFFE` → **code 1**, le même échec ; fichier remis.
- `TransverseRecommandesCheck` (ses imprimés La Poste passent par ce moteur) : `v2.CODE_GREFFE` et `v2.TYPE_GREFFE` retirées de son jeu après
  l'import, **code 0**. `--copie-dev` copie désormais `ref.TypeGreffe` et la ligne `ref.Greffe` du greffe de la copie.
- `ImportReferentiels.cs` pose vide une table où une liste relève ses codes hors liste quand le jeu ne la nomme pas (`ADRESSE_BASE`,
  `ENTREPRISE` : origin `d3fe8fcf`, RCS-003/004) ; sans cela, `TransverseRecommandesCheck` plantait (« Invalid object name
  'dbo.ADRESSE_BASE' ») dès que `d3fe8fcf` est dans la copie.

## Écarts nommés (code comme RIG v2, à valider)

| Écart | Pourquoi |
| --- | --- |
| RIG v2 produit un `.doc` (Aspose puis Word), la V3 un **PDF** | ni Aspose (licence payante) ni Word sur le serveur ; le PDF est ce que l'impression et l'envoi utilisent ensuite |
| Une édition qui ne se produit pas **reste telle quelle**, avec son motif | RIG v2 la passe en `IZ` et écrit `JOURNAL_EVENEMENT` ; la V3 laisse l'agent corriger puis relancer |
| Seuls `FUSION_RIG` et `FUSION_ASPOSE` sont produits | états Crystal, factures, bordereaux, Kbis, émissions simples : autres moteurs de RIG v2 (lots à venir) |
| Images de fusion (sceau, logo d'élément de fusion), datamatrix `{#…#}`, codes-barres non posés | `ElementFusionMergingCallback` et polices de codes-barres ; le champ reste vide |
| Régions dupliquées mal fermées (« Bug #17 »), champs `DT(...)`, région à cheval corps/tableau | corrections propres au moteur Aspose de RIG v2 |
| Extracteur `PROC_COLL` partiel | établissement, dirigeant, organes, instances, événements de procédure non composés ; une maquette qui les lit les a vides |
| Mise en page | listes numérotées sans puce, ligne de tableau non coupée entre deux pages, pas d'habillage autour d'un objet flottant, police absente remplacée par Arial, pas de césure ; la coupure des lignes mesure avec PDFsharp |
| Ce qui ne se fait pas depuis ce poste | la mesure `avancement_carnet.py` (carnet absent) ; une comparaison au document `.doc` produit par RIG v2 (Word nécessaire pour le lire) |
| Les modèles HTML (`MoteurModelesHtml`, moteur d'origin) cherchent le tribunal par `ref.InformationGreffe.CodeGreffe`, le moteur du lot 1 par le code du greffe | relevé au lot 34, non changé (décision du lot 22 : ne pas raccorder les moteurs ; lot 35 sur ce fichier). Sur la copie de dev, `ref.InformationGreffe` dit **9995** (type `TAE`) et le greffe est **3801** (type `C`) : un modèle HTML y sortirait le tribunal de 9995. RIG v2 prend le code du greffe (`RigGreffe.cs:1643`) |
| Deux cas limites de `DonneesEdition.GreffeAsync` diffèrent de RIG v2 | relevés au lot 34, non changés (le lot change la source, pas la règle) : sans ligne `PARAM_EDITIONS`, RIG v2 ne charge pas le type (`_codeGreffe` vide, `RigGreffe.cs:1696`), la V3 si ; un type vide donne « » en V3, « de nom » précédé d'un blanc en RIG v2 (`:1706-1709`) |
