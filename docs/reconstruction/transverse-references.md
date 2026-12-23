<!-- fix-ok: notice écrite en plusieurs temps — le lot a été repris trois fois sur une base neuve (18/12, 20/12 matin, 20/12 après-midi) sans changer son code ; chaque reprise rejoue et date ses preuves -->
# Transverse — les listes de référence communes, la saisie d'une adresse et d'une identité, les codes judiciaires

Lot 4 du plan « Reconstruction de RIG — phase 3 » (plan `plan-78e3a1ea`, fil chef `conv-892`), 2026-12-18 ; repris le 2026-12-20 (copie `run-b6e5acb56029-1`) : le
commit du 18/12 (`34c2b3d3`) n'avait pas été intégré (dossier principal sale) ; il est réappliqué tel quel sur origin
(`f7692947`) + main fusionné (`7825a761`, décision du chef), et toutes les preuves ci-dessous sont rejouées sur cette base.
Repris encore le 2026-12-20 après-midi (copie `run-18c0a64d32ab-1`) : l'intégration de `d4af58f3` avait échoué sur un conflit
de `Pont/Accueil.cs` (fichier hors de ce lot). Le même code (`git cherry-pick d4af58f3`, sans retouche) est posé sur origin
(`be2a9a80`) + main à jour fusionné au départ (`caba2ab4`, main `24255910` avec le lot 5, sans conflit) ; les preuves sont
rejouées sur cette base (journaux : `%TEMP%\lot4-r3\`).
Stories **TRA-022** (tenir les listes de référence communes à tous les domaines), **TRA-023** (saisir une adresse et une
identité avec les listes postales et d'état civil), **TRA-024** (créer un code judiciaire en reprenant un code existant) du
carnet `socle-transverse.json`, et **SED-019** (reprendre les référentiels communs que lisent les éditions et les
statistiques) de `socle-editions.json`.
Banc : `.\tests.ps1 TransverseReferences` ; écran : `web\src\composants\SaisieAdresse.test.tsx`.

> **Le carnet n'est pas sur ce poste** (décision du chef du plan : ne plus le chercher). Les critères ci-dessous sont
> **déduits des sources V2** et numérotés par ce lot : **à recaler sur le carnet**. `avancement_carnet.py --reste` ne
> peut donc pas être joué ici ; chaque critère est cité « `<ID> CAxx` » par un contrôle de banc, comme la mesure l'attend.

## Ce qui existait, ce qui a été retiré, ce que fait ce lot

- La demande partait de l'écran **« Tables de référence » (`PROC_GTABREF`)** de `Pont\EcransGeneres\Configurer.cs` et de
  `LecteurTablesReference.cs` / `EcrivainTablesReference.cs`. **Ils n'existent plus** : retirés de la V3 le 03/12/2026 à la
  demande de l'utilisateur (commit `4beff5fb`, conv-2336 ; `Pont\MenuAccueil.cs`, liste `Retires`). Comme le lot 11, ce lot
  **ne ressuscite pas l'écran** : le rétablir est une décision de l'utilisateur. Ses **règles**, elles, sont reprises de
  l'écrivain retiré (`git show 4beff5fb^:Serveur/Socle/EcransGeneres/EcrivainTablesReference.cs`), dans un module du socle
  appelable par toute route ou tout écran : `Serveur\Socle\References\TenueReferences.cs`. `Configurer.cs` n'est pas touché.
- **Aucun service commun ne lisait les listes de référence** : chaque écrivain relisait `v2.CIVILITE`, `v2.PAYS`,
  `v2.COMMUNE`… à sa façon (`DepotsPcV2.ValeurInconnueAsync`, `EcrivainBeneficiairesDossier.CommuneAsync`,
  `EcrivainCorrectionCasier`, `EcrivainInscriptionsEndettement.HorsRessortAsync`…). Ce lot en fait **un** :
  `Serveur\Socle\References\ReferencesCommunes.cs`. Les écrivains existants ne sont pas réécrits (hors périmètre) ; un
  domaine qui enregistre une adresse ou une personne l'appelle dans sa transaction.
- **Aucune saisie d'adresse n'avait de liste postale** : « Code postal » et « Commune » étaient deux champs texte libres.
  Ce lot fait **le composant unique** `web\src\composants\SaisieAdresse.tsx`, et les formulaires générés l'utilisent
  d'office (voir plus bas).

## La V2

- **La saisie d'adresse commune** : `D:\RigApplication\Source\RCS\DLL\RigAdresse\frmSaisieAdresseRig.cs`. Pays « FRA » par
  défaut (`:665-669`) ; en France, dès deux caractères du code postal, la liste des localités (`:130-163`, procédure
  `RigChargerCodePostal` : communes du fichier de La Poste dont le code postal commence par la saisie, sans les périmées,
  « NOM (CP) », par nom, au ressort du greffe sur demande) ; la localité se **choisit** dans la liste (`_bloqué`, `:535`) ;
  Valider reste grisé sans code postal ou sans localité, ou avec un numéro sans voie (`:219-223`) ; la ville est mise en
  majuscules (`:463-473`) ; les lignes de l'adresse (`Adresse()`, `:166-225`).
- **La saisie d'identité** : `RIG\DLL\Processus\PROC_BE\OPE_IDENTITE.cs` (`DoVerifier`, `:69-95`) : pays de naissance « FRA »
  par défaut ; en France, département obligatoire et compatible avec la commune de naissance ; à l'étranger, département
  interdit et lieu de naissance libre. Les listes : `RigChargerPays`, `RigChargerTypeVoie` (valeurs utilisables en saisie, par
  libellé), `CIVILITE`, `NATIONALITE`, `DEPARTEMENT`.
- **Tables de référence** : `PROC_GTABREF` (`Documentation\reference\proc\proc_gtabref.md`) : `PC_ETAT`, `PC_ETAT_ZONE`,
  `DEMAT_CFEC_AJMJ_TYPE_DEPOT` ; liste par code, « (! Non saisissable) » devant une valeur hors saisie
  (`FactoryHelper.TEXTE_REQUETE_VALEUR`, `:4-9`) ; Nouveau, Dupliquer (`SQLBase_Handler_PC_Etat.Copie`), Supprimer.

## Les critères (déduits, à recaler sur le carnet) et leur preuve

| CA | Ce qui est vérifié | Contrôle |
|---|---|---|
| TRA-022 CA01 | en saisie, une liste ne porte que ses valeurs utilisables en saisie, par libellé ; pour la tenir, toutes, par code, « (! Non saisissable) » devant une valeur hors saisie | banc |
| TRA-022 CA02 | la recherche lit code et libellé sans casse ni accents ; une liste inconnue est refusée | banc |
| TRA-022 CA03 | tenir une liste exige la fonction **GTABREF** (403 sinon) ; « utilisable en saisie » d'un type de dépôt AJMJ se modifie, au journal des gestes ; son libellé, équipe Amitel seule | banc |
| TRA-022 CA04 | une liste commune à tous les greffes (civilités, pays, nationalités, types de voie, départements) ne se tient que par un agent d'Amitel, avec date et auteur de la modification | banc |
| TRA-022 CA05 | modifier un code judiciaire (rien qui change, code introuvable, libellé vide ou trop long refusés) ; créer un état de procédure collective (`PC_ETAT.CreateEtat`) ; code déjà porté, trop long, vide ou liste sans création refusés, messages de RIG v2 | banc |
| TRA-022 CA06 | un code judiciaire cité ailleurs ne se supprime pas (message de RIG v2 + la citation) ; un code libre se supprime avec ses collections liées | banc |
| TRA-023 CA01 | la liste postale : communes dont le code postal commence par la saisie, sans doublon ni commune périmée, « NOM (CP) », par nom ; rien sous deux chiffres ni à l'étranger ; au ressort du greffe sur demande | banc |
| TRA-023 CA02 | une adresse française prise dans la liste postale : pays France par défaut, commune en majuscules et son code INSEE, type de voie de sa liste, lignes comme RIG v2 les imprime | banc |
| TRA-023 CA03 | commune hors de la liste postale du code postal, code postal français incomplet ou absent, numéro sans voie, type de voie ou pays hors saisie, commune hors ressort : refusés champ par champ | banc |
| TRA-023 CA04 | une adresse à l'étranger : commune libre, pays de sa liste (code ou libellé), son nom en dernière ligne | banc |
| TRA-023 CA05 | l'identité : nom exigé ; civilité et nationalité de leurs listes ; né en France, département exigé et compatible avec la commune (homonymes départagés) ; né à l'étranger, département interdit ; commune inconnue et date impossible refusées | banc |
| TRA-023 CA06 | le composant unique : la liste postale du code postal tapé, prendre une commune pose la commune et le code postal, une commune seule est prise d'office, pas de liste à l'étranger, motif sans serveur ; les listes d'état civil ; dans les formulaires générés, « Commune » + « Code postal » d'une section prennent la liste | `SaisieAdresse.test.tsx` |
| TRA-024 CA01 | un état de procédure collective neuf reprend tous les champs de l'état copié sauf sa clé, sans ses collections (états suivants, saisie), au journal avec le code copié ; sans libellé saisi, celui de la source | banc |
| TRA-024 CA02 | code copié introuvable, code neuf déjà porté, vide ou trop long, liste qui ne se copie pas, agent sans GTABREF : refusés, rien d'écrit | banc |
| SED-019 CA01 | une édition lit les formes d'une valeur (abrégé, simplifié, développé, majuscule : les libellés d'édition de `ref`, repris des colonnes `*_EDIT` de RIG v2) par `ReferencesCommunes.PourEditionAsync`, même hors saisie ; un code absent : rien | banc |
| SED-019 CA02 | le régime d'un état de procédure collective pour les statistiques (`R_PCETAT_REGIME_PC_STATS`) se lit avec l'état ; il ne se modifie que par l'équipe Amitel (`OPE_AFFICHE_SQLBASE_PC_ETAT.cs:52-55`) | banc |
| SED-019 CA03 | chaque liste du catalogue est dite reprise ou non dans la base du greffe, avec ses valeurs et qui la tient ; une liste non reprise le dit, sans erreur | banc |

**Résultat** (20/12/2026 après-midi, copie `run-18c0a64d32ab-1`, base `caba2ab4`) : `.\compiler.ps1` → **0** ;
`.\tests.ps1 TransverseReferences` → **0**, 25 contrôles verts (`banc-detail.log`) ; `npx vitest run
src/composants/SaisieAdresse.test.tsx` → **0**, 8 tests verts (le premier vérifie aussi que la liste se referme une fois la commune
prise). Journaux : `%TEMP%\lot4-r3\`. Les 17 critères sont cités « `<ID> CAxx` » par un banc (`grep` sur `tests\` et
`web\src\**\*.test.tsx`).

**Contre-épreuves** (20/12/2026 après-midi) :
- une commune hors de la liste postale n'est plus refusée (`ReferencesCommunes.ControlerAsync`, ligne du `HorsListePostale`)
  → banc **ROUGE**, 1 échec : TRA-023 CA03 — `contre1.log` ;
- prendre une commune ne pose plus le code postal (`SaisieAdresse`, `choisir`) → vitest **ROUGE**, 1 échec (TRA-023 CA06) —
  `vitest-contre.log`.
Chaque fois, le fichier sain remis à l'identique (`cmp`) → vert. Le 18/12, même résultat, plus la copie d'un état qui ne
reprend plus ses champs (`TenueReferences.DupliquerAsync`) → 2 échecs TRA-024 CA01 (`%TEMP%\lot4-ref\`).

**Suite complète** (20/12/2026 après-midi, 101 bancs, 4 500 s) : `.\tests.ps1` → **1**, 14 bancs rouges,
TransverseReferencesCheck et WebVitest verts (`suite.log`) : ActualitesCheck (1), CharteCheck (317), CouvertureV2Check (3),
EchangesCheck (l'oracle V2 ne compile plus sur `D:\RigApplication`), EcransMainBaseCheck (9, puis arrêt), EditionsCheck (arrêt :
« LRAR 4435276 : extraction impossible »), GedCheck, SaisieCheck et SimuEdiCheck (ne compilent pas : voir plus bas),
NumerotationSeriesCheck (1), ParcoursCompletCheck (27), SocleIdentiteCheck (2), SoclePassageCheck (1), SocleSupervisionCheck (1).
Les **mêmes 14**, avec le **même nombre d'échecs** et le même code de sortie, sur une copie propre du même commit `caba2ab4` sans
les fichiers du lot (`propre-<banc>.log`) ; les lignes d'échec de CharteCheck (317), ParcoursCompletCheck (27),
EcransMainBaseCheck (9), SocleIdentiteCheck et CouvertureV2Check sont identiques, aux tirets et identifiants près. CharteCheck rend
aussi 317 sur origin seul (`be2a9a80`) et sur main seul (`24255910`). Aucun n'est donc dû à ce lot.
GedCheck, SaisieCheck et SimuEdiCheck ne compilent plus depuis `731bbf4d` (sur main et sur origin) :
`Pont\FicheInformationsDossier.cs:329` attrape `ErreurServeur`, défini dans `Pont\ClientServeur.cs`, que leurs `.csproj` n'incluent pas.
Fichiers hors de ce lot : non corrigé ici.

## Le fonctionnement

- **Routes** (`Contrats\Socle\References.cs`, `RoutesReferences` ; `Serveur\Socle\References\ModuleReferences.cs`), dans la
  base V3 du greffe de l'adresse, `PolitiquesSocle.AgentAdmis` :
  - `POST /socle/greffes/{greffe}/references/catalogue` — les listes et leur reprise (SED-019) ;
  - `POST …/references/liste` `{ liste, texte?, avecNonSaisissables }` — une liste (sans fonction : toute saisie la lit) ;
  - `POST …/references/communes` `{ codePostal, pays?, ressortSeulement }` — la liste postale ;
  - `POST …/references/adresse` `{ adresse?, identite?, ressortSeulement }` — le contrôle, l'adresse mise en forme, ses lignes ;
  - `POST …/references/tenir` `{ liste, code, libelle?, saisissable?, regimeStatistiques?, creer, supprimer }` — fonction
    **GTABREF**, une transaction, `JournalGestes.EcrireAsync` (famille « reglage ») dans la transaction, 422 sur un refus ;
  - `POST …/references/dupliquer` `{ liste, source, code, libelle? }` — TRA-024, mêmes règles.
- **Les listes** (`CatalogueReferences.cs`) : `civilites`, `pays`, `nationalites`, `typesVoie`, `departements` (tenues par
  l'équipe Amitel), `etatsPc` (créées, copiées, modifiées, supprimées par le greffe), `typesDepotAjmj` (modifiées seulement).
  Depuis le lot 40, les listes communes sont lues et tenues dans `ref.*` (`ref.Civilite`, `ref.Pays`, `ref.Nationalite`,
  `ref.TypeVoie`, `ref.Departement`, modèle cible REF-002 : `Code`, `Libelle`, `EstActif` = « utilisable en saisie »), la liste
  postale dans `ref.Commune` ; les états de PC et les types de dépôt AJMJ, sans table neuve, restent dans `v2.PC_ETAT`,
  `v2.DEMAT_CFEC_AJMJ_TYPE_DEPOT` (`ListeRef.Source`).
- **Pour un domaine** (décision notée au plan) : `ReferencesCommunes.ControlerAsync(cn, tx, saisie, greffe, ct)` rejoue le
  contrôle dans **sa** transaction ; `ListeAsync`, `CommunesAsync`, `PourEditionAsync(cn, tx, liste, code, ct)` pour une
  édition ou une statistique.
- **Pont** `Pont\ReferencesCommunes.cs` : `References.Communes`, `References.Liste`, `References.Controler`, dans le greffe de
  la session ; sans serveur ou sans greffe, le motif est rendu (la saisie reste libre).
- **Écran** `web\src\composants\SaisieAdresse.tsx` : `SaisieAdresse` (l'adresse entière et, avec `identite`, l'identité, leurs
  listes, l'aperçu des lignes imprimées), `ChampCommune` (la liste postale), `controlerAdresse`, `lignesAdresse`. Les
  formulaires générés (`web\src\ecrans\formes\commun.tsx`, `Sections`) rendent `ChampCommune` pour tout champ texte
  « Commune », « Ville », « Localité » (ou « Domicile — commune ») que suit le « Code postal » (« Domicile — code postal »)
  de sa section : « Immatriculation d'une société » (Siège et établissement), « Immatriculation d'un commerçant »… sans
  toucher à leurs descripteurs. Styles : fin de `wwwroot\rig-ecrans-generes.css` (jetons du thème).

## Preuve sur la copie de dev (20/12/2026)

`.\verifier-copie.ps1 -Compte GERMAIN -Fil conv-900 -Id run-run-18c0a64d32ab-1` (thème clair de GERMAIN) puis `-Theme sombre` :
l'application et le serveur de cette copie sur les données de développement (greffe 3801), bureau caché, agent GERMAIN (pas
celui de l'utilisateur). « Immatriculation d'une société », étape « Siège et établissement » : n° 12, Rue, des Alpes, code
postal **38320** → la commune propose **BRESSON, BRIE-ET-ANGONNES, EYBENS, HERBEYS, POISAT (38320)** (invite « 5 communes pour
38320 : choisir… ») ; EYBENS prise au clavier (flèche bas × 3, Entrée), la liste se referme, le code postal reste 38320,
« Champs requis » passe de 2 à 3 sur 4. Rien n'est enregistré (ni « Créer » ni « Valider »). La route répond de même :
`POST /socle/greffes/3801/references/communes {"codePostal":"38320"}` → 200, ces cinq communes avec leur code INSEE.
Captures (copiées de `%TEMP%\lot4-r3\captures\` dans `docs\reconstruction\captures\` au lot 27) :
- clair : [`lot04-05-liste-postale-clair.png`](captures/lot04-05-liste-postale-clair.png), [`lot04-06-commune-choisie-clair.png`](captures/lot04-06-commune-choisie-clair.png) ;
- sombre : [`lot04-13-liste-postale-sombre.png`](captures/lot04-13-liste-postale-sombre.png), [`lot04-14-commune-choisie-sombre.png`](captures/lot04-14-commune-choisie-sombre.png).
GERMAIN est remis comme avant (thème « clair », ses six onglets, « Journal des ventes » actif) : ses préférences relues sur un
serveur relancé après la fermeture ne diffèrent d'avant sur aucune clé (`germain-avant.json` / `germain-apres.json`).

## Écarts à valider, non repris, et ce qui ne se fait pas depuis ce poste

- **À valider** : les listes communes (civilités, pays…) ne s'ouvrent dans aucun écran de greffe de RIG v2 (seule l'équipe
  Amitel les tient) ; la V3 n'en laisse la modification (libellé, utilisable en saisie) qu'à un agent d'Amitel, sans création
  ni suppression.
- **À valider** : la liste postale lit `ref.Commune` (la table du greffe importée, lot 40), pas la base MediaPoste (`FIC_HEXCOM`) de
  `RigChargerCodePostal`, absente de la base V3 — même choix qu'`EcrivainInscriptionsEndettement`.
- **Non repris** : l'écran « Tables de référence » (retiré, voir plus haut) ; les zones d'état de PC (`PC_ETAT_ZONE` : neuf
  champs à la création, unicité table/attribut) ; les quatre tables codées mais désactivées dans RIG v2 (`NATURE_AFFAIRE`,
  `CODE_ACTE_PROCE`, `JOURNAL_ANNONCES`, `JURIDICTION_EXTERIEURE`) ; les modalités et collections d'un état (lues, copiées non) ;
  la liste des voies d'une commune (`RigChargerVoieDeLaCommune`) ; le type spécial d'adresse (toque, boîte, case) ; les
  propositions de mise en forme (« Chez », majuscules des mots) ; l'enregistrement de l'adresse elle-même (`ADRESSE_BASE` :
  l'écrivain du domaine l'enregistre, le composant ne fait que la saisir et la contrôler).
- **Les écrivains existants** qui relisent les listes à leur façon ne sont pas branchés sur `ReferencesCommunes` (hors du
  périmètre de ce lot : un lot de domaine le fera en reprenant son écran).
- **RIG v2 d'un greffe en coexistence ne voit pas** une valeur tenue ou copiée en V3 : `TenueReferences` écrit `ref.*` (listes
  communes, lot 40) et `v2.PC_ETAT`, `v2.DEMAT_CFEC_AJMJ_TYPE_DEPOT` de la base V3, que la recopie V3→V2 ne porte pas (elle ne porte
  que les fiches `rec.*` et les tables de `Serveur\Recopie`, décision du lot 10).
- **L'heure de modification** d'une valeur (date de l'historique) est l'heure du greffe (`HorlogeGreffe.MaintenantAsync` dans
  `ModuleReferences`, SED-015 CA05, lot 35), plus `DateTime.Now` du serveur ; un greffe sans fuseau au catalogue est refusé (409). Le
  journal des gestes, lui, garde l'instant en UTC (`soc.Journal`, affiché à l'heure du poste).
- **Depuis ce poste** : `python -I R\controles\avancement_carnet.py … --reste` ne se joue pas (carnet absent) ; la
  numérotation des CAxx est à recaler sur le carnet quand il sera là.

## Lot 40 (22/12/2026) : les listes communes et la liste postale lues dans `ref`

**Pourquoi.** Objection du juge final (vérifiée par le chef, `%TEMP%\lot38\suite\LecturesV2Check.txt`) : le domaine « référentiels » est au
modèle neuf (REF-001/REF-002, plafond 0 dans `tests\LecturesV2Check\Program.cs`), mais ce module lisait encore `v2.COMMUNE` et, par
`v2.{table}`, `v2.CIVILITE`, `v2.PAYS`… Sur une base V3 aux référentiels dans `ref.*` seulement, la liste répondait « non reprise ».

**Ce qui change** (écrans, routes, droit GTABREF et journal des gestes inchangés) :
- `CatalogueReferences.cs` : chaque liste nomme sa table V3 (`ListeRef.Source`). Civilités, pays, nationalités, types de voie,
  départements : `ref.Civilite`, `ref.Pays`, `ref.Nationalite`, `ref.TypeVoie`, `ref.Departement`, forme unique `Code`, `Libelle`, `EstActif`
  (« utilisable en saisie ») et libellés d'édition (`LibelleAbrege`, `LibelleEdition`, `LibelleDeveloppe` ; `MajusculeSansAccent` d'un pays,
  `LibelleMajuscule` d'une nationalité, `NomMinuscule` d'un département). Les états de PC et les types de dépôt AJMJ n'ont pas de table
  neuve (domaines « procédures collectives » et « éditions et échanges ») : `v2.PC_ETAT`, `v2.DEMAT_CFEC_AJMJ_TYPE_DEPOT`, avec leurs
  collections `v2.PC_ETAT_HISTO`, `_SUIVANT`, `_DJ_EP`, `_SAISIE` nommées dans `TenueReferences.cs` (6 lectures inscrites dans `Inscrites` de
  LecturesV2Check, commit `ffdb7776` du lot 4 qui les lisait par `v2.{table}` : décision du chef pour les lots 39-42, aucun plafond monté).
- `ReferencesCommunes.cs` : liste, catalogue, liste postale et départements de naissance lisent `ref.*` et `ref.Commune` (`Nom`,
  `NomMajuscule`, `CodePostal`, `CodeInsee`, `CodeGreffe`, `Departement`, `EstPerime`). **« Reprise »** : une liste de `ref` (sa table est
  dans toute base V3) est reprise quand l'import l'a remplie ; une table du schéma `v2`, quand elle est dans la base.
- `TenueReferences.cs` : modifier, créer, supprimer, dupliquer écrivent dans `ListeRef.Source` (`ref.*` pour les listes communes).
- Le journal garde `CIVILITE|MLLE`, `PC_ETAT|RS`… (le nom RIG v2 de la liste, `ListeRef.Table`).

**Écarts au comportement d'avant, venus du modèle cible** (`Serveur\Import\ReglesReferentiels.cs`, `EcartsDeListe`) :
- l'**historique** d'une valeur de liste commune (date et auteur) n'est plus dans ses colonnes `R_*_DATE_MODIF` / `_AUTEUR_MODIF`, non
  reprises (« la V3 journalise ses gestes dans soc.Journal ») : c'est sa ligne au journal des gestes (banc : TRA-022 CA04 lit `soc.Journal`) ;
- l'**abrégé français d'un pays** (`R_PAYS_ABREGE_FRANCAIS`, vide dans RIG_DEV, non importé) et le **nom d'un département en majuscules**
  (`R_DEPARTEMEN_NOM_MAJUSCULE`, « forme de libellé qu'aucun document de la V3 n'emploie ») ne sont plus rendus : SED-019 CA01 attend
  `null` pour eux, les quatre formes restent prouvées (abrégé « AV » et « M. », simplifié, développé, majuscule « FRANCE »).

**Bancs.** `TransverseReferencesCheck` : les lignes V2 du jeu (civilités, pays, nationalités, types de voie, puis départements et communes
ensemble) passent par le vrai import (`tests\Communs\ImportReferentiels.cs`, décision du lot 30), puis leurs copies `v2.*` sont retirées :
une lecture restée sur `v2` ne trouverait rien. `ImportReferentiels.cs` corrigé : une source de codes hors liste posée vide (CODE_GREFFE,
ADRESSE_BASE) reçoit la colonne de chaque liste qui la relève (TYPE_VOIE et PAYS) ; avant, la seconde liste arrêtait l'import
(« Invalid column name 'R_CODEGREFFE_TYPE_VOIE' »).

**Preuves** (22/12/2026, copie `run-5b5631587b92-1`, main `eb8c663e` fusionné ; bancs sur un SQL privé, même image, port 14340, décision du
lot 33) : `.\compiler.ps1` → **0** ; `.\tests.ps1 TransverseReferencesCheck` → **0**, 25 contrôles verts ; `TransverseAccueilCheck` → **0**
(35) ; `TransverseArriveesCheck` → **0** (55) ; voisins de l'import partagé : `ModeleV3Check`, `TransverseRecommandesCheck`,
`TransverseReglagesCheck`, `EditionsMoteurCheck` → **0**. `LecturesV2Check` : « référentiels » **0 lecture (OK)**, lectures dynamiques
**48 → 41**, procédures collectives 782 et éditions 428 comme avant (les 6 nommées sont inscrites) ; le banc reste rouge sur cinq autres
domaines et le plafond des dynamiques (35), comme avant ce lot. **Contre-épreuve** : `v2.COMMUNE` remise dans `ReferencesCommunes`
(copie jetable du code, même binaire du banc) → **ROUGE** « référentiels : 1 lectures, plafond 0 — COMMUNE dans
Serveur/Socle/References/ReferencesCommunes.cs ».

**À l'écran** (`.\verifier-copie.ps1 -Compte arthur.lepley`, données neuves : RIG_DEV recopié en lecture seule sur le SQL privé 14340 puis
importé au modèle neuf, 864 tables, 135 284 lignes, aucun écart ; bureau caché ; la copie de dev partagée n'est pas touchée). L'écran
« Tables de référence » est retiré de la V3 (plus haut) : les listes se voient dans la saisie d'adresse. « Immatriculation d'une société »,
étape « Siège et établissement », code postal 38320 : la commune propose **BRESSON, BRIE-ET-ANGONNES, EYBENS, HERBEYS, POISAT (38320)**
(« 5 communes pour 38320 : choisir… »). La requête exécutée sur le SQL privé (`sys.dm_exec_query_stats`) est
`… FROM ref.Commune WHERE CodePostal LIKE @cp + N'%' …` ; aucune sur `v2.COMMUNE`.
Captures : clair [`lot40-02-liste-postale-clair.png`](captures/lot40-02-liste-postale-clair.png), sombre
[`lot40-04-liste-postale-sombre.png`](captures/lot40-04-liste-postale-sombre.png).
