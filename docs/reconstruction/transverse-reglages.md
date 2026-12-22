<!-- fix-ok: notice écrite en plusieurs temps -- premier passage du lot 5 (18/12, non intégré : base du dossier principal sale), récupéré de refs/autowin/integration/run-2ac329adc1dd-1, puis complété le 20/12 (écran remis, CA10, banc complet). -->
# Les réglages du greffe et ses dates de travail (TRA-017, TRA-020, TRA-025)

Lot 5 du plan-78e3a1ea (« Reconstruction de RIG — phase 3 », fil chef conv-892), 18/12/2026 ; repris le 20/12/2026 (écran « Dates de travail » remis). Stories TRA-017, TRA-020 et TRA-025 de
`R\carnet\socle-transverse.json`.

> **Le carnet n'est pas sur ce poste** (décision du chef du plan : ne plus le chercher). Les critères cités par le banc (`TRA-017 CA01` à
> `CA10`, `TRA-020 CA01` à `CA05`, `TRA-025 CA01` à `CA05`) sont numérotés d'après le comportement de RIG v2 décrit ici : **à recaler sur
> les CAxx du carnet**. La mesure `avancement_carnet.py --fichier socle-transverse.json --reste` reste à jouer sur un poste qui a le carnet.
> Le sens donné aux trois titres est lui aussi à recaler : il est tiré du code de RIG v2 (ci-dessous, « Ce que veut dire chaque story »).

## Pour les autres lots : les portes

| Besoin | Point d'entrée |
| --- | --- |
| La date de travail ou de fraîcheur qu'un traitement prend aujourd'hui | `DatesTravail.EnVigueurAsync(cn, tx, code, aujourdhui, ct)` (`Serveur\Socle\Reglages\DatesTravail.cs`) : la règle de `DateTravail.GetDateByCodeDateTravail` (RIG v2), dans votre transaction |
| Savoir si un traitement est allumé pour ce greffe (nouvelles commandes web, tribunal digital, PaperCut…) | `ReglagesTraitement.LireAsync(commune, codeGreffe, ct)` puis `.Actif(ReglagesTraitement.NouvellesCommandesWeb)` (`Serveur\Socle\Reglages\ReglagesTraitement.cs`) : la règle de lecture de la fonction de RIG v2 est dans le réglage |
| Changer une date de travail à l'écran | l'écran « Dates de travail » (`PROC_GESTDATE`, descripteur `Pont\EcransGeneres\Configurer.cs`, lignes `Serveur\Socle\EcransGeneres\LecteurDatesTravail.cs`, geste « Modifier » `EcrivainDatesTravail.cs`) : la même règle que la route, `DatesTravail.Decider` |
| Le tribunal, les réglages d'édition, les rubriques en ligne du greffe | `DescriptionDuGreffe.LireAsync(cn, code, nom, ct)` (`Serveur\Socle\Reglages\DescriptionGreffe.cs`) ou la route `GET /socle/greffes/{greffe}/description` |

## Ce que veut dire chaque story

| Story | Sens retenu | Source RIG v2 |
| --- | --- | --- |
| **TRA-017** fixer les dates de travail et de fraîcheur du greffe | l'écran « Dates de travail » (`PROC_GESTDATE`) : lire les dates actives, les modifier avec ses contrôles, et la lecture qu'en font les traitements | `RIG\DLL\Processus\PROC_GESTDATE` (`ETP_CATEGORIE.cs`, `OPE_DATE_TRAVAIL.cs`), `Outils\DLL\RigMetier\Divers\DateTravail.cs` |
| **TRA-020** garder les réglages de traitement propres à chaque greffe | la liste `CLE=valeur;…` que chaque greffe porte dans **sa** ligne de `COMMUN_RIG.dbo.GREFFE` (colonne `GRF_PARAM_TEST`, « ParamTest ») et qui choisit, greffe par greffe, le chemin d'un traitement | `RigGreffe.cs:507-612`, `AmiSystem\ListeParametre.cs`, saisie par `PROC_GREFFE` (`OPE_EDITER_GREFFE.cs:56`) |
| **TRA-025** décrire le greffe : son tribunal, ses réglages d'édition et ses demandes en ligne | `INFO_GREFFE`, la ligne `CODE_GREFFE` et son `TYPE_GREFFE` ; `PARAM_EDITIONS` (ce que lit le moteur des documents) ; les rubriques internet `WEB_PARAMETRAGE` de type `TYPE_WEB` | `RigGreffe.cs:1587-1744`, `SousOPE_INTERNET.cs:23-26` |

Les réglages `PARAMETRAGE` du greffe (`soc.Reglage`) et `GREFFE_PARAMETRE` (`soc.ParametreGreffe`) sont déjà repris et modifiables
(SOC-003, `socle-greffes.md` ; écran « Paramètres du greffe ») : ce lot ne les refait pas.

## Les routes (`Serveur\Socle\Reglages\ModuleReglages.cs`, types : `Contrats\Socle\Reglages.cs`)

| Verbe | Adresse | Rôle | Droit |
| --- | --- | --- | --- |
| GET | `/socle/greffes/{greffe}/dates-travail` | les dates **actives** du greffe, par code, ce qu'un traitement en lit aujourd'hui, l'état (« À jour », « Date à corriger », « Fraîcheur à vérifier ») et `peutModifier` | agent admis |
| PUT | `/socle/greffes/{greffe}/dates-travail/{date}` | `{"dateTravail":"18/12/2026","dateFraicheur":"","automatique":true,"fraicheurAutomatique":false,"ecran":"…"}`, chaque champ facultatif ; 422 = refus de RIG v2 (rien d'écrit), 404 = code inconnu ou inactif | fonction `GESTDATE` (403 sinon) |
| GET | `/socle/greffes/{code}/traitement` | chaque réglage de traitement connu de RIG v2 (présent ou non, sa valeur, ce que la fonction en tire, sa règle, sa source), puis les clés qu'aucune fonction ne lit | agent admis |
| PUT | `/socle/greffes/{code}/traitement/{reglage}` | `{"valeur":"1","ecran":"…"}` ; `null` retire la clé ; 400 une valeur avec « ; » ou une clé avec « = » ; 409 la même valeur | droit de modifier le greffe (`OPE_EDITER_GREFFE.cs:30-38`) |
| GET | `/socle/greffes/{greffe}/description` | tribunal, réglages d'édition (première ligne de `PARAM_EDITIONS` et ce qu'une maquette en compose), rubriques en ligne, et ce qui manque | agent admis |

`{greffe}` : l'agent est jugé dans la base V3 du greffe (404 greffe inconnu, 503 base muette, sans repli). `{code}` : route commune, les
réglages de traitement vivent dans la base commune (`soc.GreffeInfoV2`, ligne `GRF_PARAM_TEST`), comme dans `COMMUN_RIG` pour RIG v2.
Une modification s'écrit au journal des gestes dans **sa** transaction : base du greffe, famille `reglage`, pour une date de travail ;
base commune, famille `greffe`, pour un réglage de traitement.

**L'écran « Dates de travail »** (`PROC_GESTDATE`) passe par les routes communes des écrans générés : ses lignes par
`GET /ecrans-generes/{greffe}/PROC_GESTDATE/lignes` (`LecteurDatesTravail.cs`), sa modification par
`POST /ecrans-generes/{greffe}/PROC_GESTDATE/gestes` (`EcrivainDatesTravail.cs`, geste « Modifier » d'une ligne de la grille). L'écrivain
exige la fonction `GESTDATE` (« Vous n'êtes pas autorisé à exécuter le processus 'GESTDATE'. », comme la route PUT) et joue la même
décision, `DatesTravail.Decider` : un refus de RIG v2 rend 422, rien d'écrit ; le geste fait va au journal de la base du greffe
(famille `reglage`). Retiré le 03/12/2026 (`4beff5fb`), il est **remis** tel qu'en `4beff5fb^` (comme les écrans refaits le 19/12 par
`0a4b4470`) : la story exige une date changée à l'écran. Il est rangé hors des opérations du menu (`MenuAccueil.HorsOperations`,
retiré de `Retires`), trouvé par la recherche de l'accueil (« Dates de travail »).

## Les règles reprises

### TRA-017 — dates de travail et de fraîcheur

| Règle | RIG v2 |
| --- | --- |
| Liste : les dates `DTTRV_ACTIF = 1` seulement, par code (la V2 n'a pas d'`ORDER BY`) | `ETP_CATEGORIE.cs:18`, `DateTravail.cs:48` |
| Lecture par un traitement : le jour si le code est vide ou absent ; sinon la date saisie, ou le jour si elle est automatique ; la fraîcheur saisie, ou la date de travail retenue si elle est automatique ; une fraîcheur vide non automatique vaut 01/01/1800 ; une date inactive se lit quand même | `DateTravail.cs:63-80`, `DBObject.cs:531` |
| WINS et DATW : une date de travail après aujourd'hui est **refusée** (« La date de travail ne peut pas être supérieure à la date du jour ») ; une fraîcheur après aujourd'hui **avertit** (« Attention : Il est très dangereux… ») et passe | `OPE_DATE_TRAVAIL.cs:78-102` |
| Cocher « automatique » met la date du jour ; une date automatique ne se saisit plus ; la fraîcheur automatique suit la date de travail, et la cocher avertit (« Attention, cette solution comporte des risques… ») | `:429-442`, `:496-505` |
| L'ancienne date de travail est gardée quand elle change, et seulement alors | `:112-114` |
| Le compte rendu dit chaque changement « ancien => nouveau » (le nom de la demande de RIG v2) | `:122-137` |

Ces règles sont écrites **une fois**, dans `DatesTravail.Decider` (la décision, sans écriture) : la route PUT (`DatesTravail.ModifierAsync`)
et l'écran (`EcrivainDatesTravail.cs`, qui lit et écrit par le geste du socle pour que « Vérifier » s'arrête avant l'écriture) l'appellent.
L'état d'une ligne (« À jour », « Date à corriger », « Fraîcheur à vérifier ») vient de `DatesTravail.EtatDe`, pour la route et l'écran.

### TRA-020 — réglages de traitement propres à chaque greffe

Lecture comme `AmiSystem.ListeParametre` : guillemets d'entourage ôtés, morceaux coupés au « ; », chaque morceau coupé au **premier** « = » ;
clé comparée sans casse, sans accent ni espace de bord ; valeur au caractère près (« 1 » avec un espace devant n'est pas « 1 ») ; une clé
répétée : la dernière valeur gagne ; une clé absente vaut « » ; un morceau sans « = » (« /g 9999 ») reste dans le texte, ignoré.

Les 19 réglages lus par une fonction de RIG v2 (grep `ParamTest.GetParametre(` du dépôt V2), avec leur règle :

| Règle | Réglages |
| --- | --- |
| actif si « 1 » (absent : inactif) | `TRIBUNAL_DIGITAL`, `IMPRIMER_SI_TD`, `WORD_BY_BD`, `CMDWEB_NEW`, `NewProcDasBen`, `OLD_OCX_ADRESSE`, `PAPERCUT_ACTIF`, `OLD_TAB`, `XSIGN_APP`, `SVC_IMP_DIRECT`, `SVRIMPNODB`, `LIGNE_EN_GED_RIG`, `CACHE_GED_RIG_PDF`, `REDA_PDF_IMAGE`, `MAQ_ASPOSE_AUTO`, `DCA_PRESENTATION_SIMPLIFIEE`, `ALERTE_DEPASSEMENT_MEMOIRE` |
| actif sauf si « 0 » (absent : actif) | `FUSION_IMAGES_DEMAT` |
| actif si vide ou « 1 » (absent : actif) | `ArriveeNumerisationAllowed` |

Hors liste : `FULL_DEMAT` (toujours vrai depuis le 29/05/2020, `RigGreffe.cs:581-591`) et `CACHE_GED_RIG_PS` (lecture en commentaire).

Modifier une clé ne touche que **cette** clé de **ce** greffe : les autres morceaux restent tels quels et dans leur ordre ; une clé absente
s'ajoute à la fin ; une valeur nulle retire toutes ses occurrences ; un greffe sans ligne la reçoit à la première modification.

### TRA-025 — décrire le greffe

| Partie | Ce qui est lu |
| --- | --- |
| Tribunal | au modèle cible REF-002 depuis le lot 34 : la ligne `ref.InformationGreffe` (`INFO_GREFFE` importé ; la première ; plusieurs : dit dans les manques), **sans** `USER_SQL`, `PWD_SQL`, `PWD_GREFFE` ; la ligne `ref.Greffe` du code du greffe et son `ref.TypeGreffe` (`CODE_GREFFE`, `TYPE_GREFFE` importés : nom du greffe et du tribunal, en lettres et en capitales), lues par `GreffeEditions.TribunalAsync`, **la même lecture que le moteur des documents** |
| Réglages d'édition | la **première** ligne de `PARAM_EDITIONS`, ses 17 colonnes dans l'ordre de `RigGreffe.ParamEdition`, et ce qu'une maquette en lit : type du greffe et du tribunal, « type + de nom » (`TypeEtNomGreffeMin`…), `TypeGTC` (`RigGreffe.cs:1702-1711`) ; aucune ligne ou plusieurs : l'anomalie est dite |
| Demandes en ligne | les rubriques `WEB_PARAMETRAGE` de type `TYPE_WEB`, par code, et les natures d'affaire qui s'y rangent (`NATURE_AFFAIRE.R_NATUREAFFA_TYPE_WEB`) |

**La forme des réglages d'édition** (consigne du lot : celle qui sert au moteur du lot 1) : ils restent la table `v2.PARAM_EDITIONS` de la
base du greffe, **une** ligne lue en premier — celle que lit le moteur des documents et `RigGreffe.ParamEdition`. La description la lit
**par la lecture du moteur lui-même** (`DonneesEdition.ParametresEditionAsync`, lot 1, `TOP (1)`) : elle ne peut pas montrer une autre ligne
que celle qui sort sur les documents. Aucune copie, aucune autre table : une valeur changée dans la base sort au document suivant. Le banc
compare la description à un `SELECT TOP (1)` indépendant, deux lignes posées (TRA-025 CA03).

## Écarts nommés (codés comme RIG v2, à valider)

| Écart | Pourquoi |
| --- | --- |
| L'écran « Dates de travail », retiré le 03/12/2026 à la demande de l'utilisateur (`4beff5fb`), est **remis** (hors des opérations du menu) | la story et son critère exigent une date changée à l'écran ; « Réglages du greffe » (`PROC_REGLAGES_GREFFE`) reste retiré. À valider : le garder ainsi, ou le ranger dans une opération |
| La date du jour des dates de travail (contrôle des dates futures, case « automatique ») est l'heure du greffe (`HorlogeGreffe.MaintenantAsync` : `TimeProvider` du serveur lu au fuseau de sa fiche du catalogue ; SED-015 CA05, lot 35), plus `DateTime.Now` du serveur | un greffe d'outre-mer change de jour à son heure ; un greffe sans fuseau au catalogue est refusé (409, `HorlogeGreffe.SansHeure`). Les routes communes des écrans générés (`ModuleEcransGeneres`) restent, elles, à l'heure du serveur : hors de ce plan (`editions-exploitation.md`, limite 6) |
| D'autres traitements lisent encore `v2.DATE_TRAVAIL` à leur façon : `EcrivainMentionsEnMarge.cs:624-629` (la date WINS saisie, même automatique), `CreationNonInscritCommandesWeb.cs:229-238` (la règle `_GetDateTravail`), `LectureEntreprisesRequi.cs:83-86` | hors des fichiers de ce lot ; la porte commune est `DatesTravail.EnVigueurAsync` (`GetDateByCodeDateTravail`). Pour cette raison le banc des écrans générés ne change pas la date WINS de son jeu : `PROC_MMA.gestes` la lit (10/02/2026) |
| La date de travail **automatique** ne se saisit pas : refus en clair | RIG v2 rend le champ en lecture seule (`:438`) |
| Une fraîcheur vide s'écrit « vide » dans le compte rendu | RIG v2 écrivait 01/01/1800 (sa date nulle) dans le nom de la demande |
| La lecture d'un traitement (`EnVigueurAsync`) reprend `GetDateByCodeDateTravail`, pas `_GetDateTravail` | `_GetDateTravail` (`DateTravail.cs:19-46`) passe par la catégorie, son domaine et son activité ; à reprendre par le lot qui en a besoin (fraîcheur automatique = le jour, pas la date de travail, dans cette autre lecture) |
| L'édition des commandes d'état d'endettement que la fraîcheur WINS rend diffusables n'est pas faite | ce sont des documents (`OPE_DATE_TRAVAIL.cs:170-416`) : à faire par le moteur des éditions du lot 1 |
| La demande RIG v2 `GESTDATE`, le mail à la hotline sur un plantage | la trace est le journal des gestes ; une erreur remonte au serveur |
| `TRIBUNAL_DIGITAL` : seule la clé est lue | RIG v2 exige aussi `RIG_PARAMETRE.DESACTIVER_IDENUM` à faux (`RigGreffe.cs:543-548`) ; `commun.RIG_PARAMETRE` est repris (REC-016), le lot qui branche le tribunal digital combine les deux |
| Une reprise du catalogue (`RepriseCatalogue`) réécrit la ligne `GRF_PARAM_TEST` depuis RIG v2 | c'est le sens de la reprise tant que la V2 fait foi ; après le passage, seule la route la modifie |
| Description en lecture seule | RIG v2 n'a aucun écran qui écrive `PARAM_EDITIONS` ni `INFO_GREFFE` (grep du dépôt V2) |
| La description ne montre plus le téléphone, le courriel ni le site du greffe (`CODE_GREFFE`), ni les colonnes d'`INFO_GREFFE` que l'import ne reprend pas (`BASE_GREFFE`, `SIREN`, `NOM_COUR_APPEL`, `GESTION_ARCHIVE`, `DEBUT_ANNEE_GREFFE`…) | lot 34 : elle lit `ref.*`, et le modèle cible les écarte avec leur raison (`Serveur\Import\ReglesReferentiels.cs` : « telephones, telecopie et courriel des autres greffes », « identite fiscale du greffe : soc.Greffe et soc.ParametreGreffe »…). RIG v2 n'a pas d'écran de description : c'est le lot 5 qui les montrait. À valider : s'il les faut, ils entrent d'abord au modèle cible (règles d'import) |
| Les courriels lisent `ref.InformationGreffe` (étiquettes d'adresse) et `v2.PARAM_EDITIONS` dans la base V3 (`Serveur\Socle\Courriels\ValeursGreffe.cs`) | depuis REF-001 ; plus aucune base V2 ouverte |

## Ce qui ne se fait pas depuis ce poste

- la mesure `avancement_carnet.py` (carnet absent) ; à sa place, la règle qu'il applique : `grep -rhoE "TRA-0(17|20|25) CA[0-9]+" tests web`
  liste chaque critère cité par un banc ;
- relire les valeurs réelles de `GRF_PARAM_TEST`, `PARAM_EDITIONS` et `WEB_PARAMETRAGE` des greffes : la lecture SQL de `SQL-DEV` est fermée
  aux agents de ce poste ; le banc pose ses propres lignes, aux types de RIG v2.

## Preuves (20/12/2026, copie du lot sur `origin/main` 6606e76f + `main` d42513f0 fusionnés, puis `main` 4df4fbef du lot 23)

- `.\compiler.ps1` : **code 0** (application, serveur, écrans React).
- `.\tests.ps1 TransverseReglages` : **code 0** (CA01 à CA10 des trois stories ; deux bases jetables, vrai serveur en mémoire, arrêté puis
  relancé pour la relecture après rechargement, par la route ET par les lignes de l'écran : date de travail et fraîcheur changées par la
  route de l'écran, relues après rechargement avec l'ancienne date gardée). Rejoué vert après la fusion de `main` 4df4fbef, avec
  `EcransGeneresBase`, `MenuGestes` et `EcransGeneresCheck` (codes 0).
- `.\tests.ps1 EcransGeneresBase` : **code 0** ; les 17 blocs de `tests\EcransGeneresBaseCheck\Jeux\PROC_GESTDATE.gestes` (chaque refus
  avec son jumeau accepté, « Vérifier » sans écriture, agent sans `GESTDATE` refusé) et les lignes de `PROC_GESTDATE.attendu`.
- Contre-épreuves rouges, fichiers remis à l'identique ensuite (SHA-1 relus) :
  - refus d'une date de travail future retiré de `DatesTravail.Decider` → `TransverseReglages` **code 1, 12 échecs** (CA03 à CA10, dont
    l'écran) ;
  - contrôle de la fonction `GESTDATE` retiré de `EcrivainDatesTravail.cs` → `TransverseReglages` **code 1, 1 échec** (TRA-017 CA10 :
    l'agent sans droit modifiait la date à l'écran).
- À l'écran, sur le bureau caché (`.\verifier-copie.ps1 -Compte arthur.lepley`, données de développement du greffe 3801) : « Dates de
  travail » ouvert par la recherche de l'accueil, ligne WINS « Modifier », fraîcheur 20/10/2026 → 19/10/2026, « Enregistrer » : message
  « Mise à jour Dates de travail/fraicheur domaine endettement : Date fraicheur 20/10/2026 => 19/10/2026; ». Application ET serveur
  refermés puis relancés : la ligne relue porte 19/10/2026 (la route lit `WINS 2026-10-20 2026-10-19 2026-10-10`). Puis la fraîcheur
  remise à 20/10/2026 par le même écran (valeurs d'origine relues), l'onglet refermé (onglets de l'agent comme avant). La fraîcheur, et non
  la date de travail, a été changée pour pouvoir rendre la copie de développement à l'identique : changer la date de travail réécrit
  l'ancienne date, qui ne se saisit pas.
- `.\tests.ps1` complet (100 bancs, 4 505 s, sur 6ab59a11 + ce lot) : **code 1**, 15 bancs rouges. `TransverseReglagesCheck`,
  `EcransGeneresBaseCheck`, `MenuGestesCheck`, `EcransGeneresCheck` verts ; dans `ParcoursCompletCheck`, la ligne `PROC_GESTDATE` est verte
  (« données : base (4 lignes) — geste : Modifier fait, relu »). Rejoués un par un sur une copie propre du même commit 6ab59a11 **sans ce
  lot** : 14 sont rouges aussi, mêmes nombres d'échecs — ActualitesCheck (1), CharteCheck (317), CouvertureV2Check (3), EchangesCheck
  (compilation des sources V2 : `DecoupageEnveloppe` absent de `D:\RigApplication\…\RigPlieuse`), EcransMainBaseCheck (8, arrêt sur
  exception), EditionsCheck (arrêt : « LRAR 4435276 : extraction impossible »), GedCheck, SaisieCheck et SimuEdiCheck (compilation :
  `ErreurServeur` introuvable dans `Pont\FicheInformationsDossier.cs:329`), NumerotationSeriesCheck (1), ParcoursCompletCheck (les 27
  mêmes lignes), SocleIdentiteCheck (2), SoclePassageCheck (1), SocleSupervisionCheck (1). Le 15e, AnalyseDcaStockageCheck, a vu
  `DEMANDE_EDITION` et `GED_RIG` changer dans la copie de développement partagée pendant ses 30 secondes (tables que ce lot n'écrit pas) :
  vert sur la copie propre et vert rejoué dans la copie du lot.
- Critères cités par un banc (la règle d'`avancement_carnet.py`) : `grep -rhoE "TRA-0(17|20|25) CA[0-9]+" tests web` → TRA-017 CA01 à
  CA10, TRA-020 CA01 à CA05, TRA-025 CA01 à CA05.

## Une seule source pour l'identité du greffe (lot 34, 22/12/2026)

Objection du juge final : la description lisait `v2.INFO_GREFFE`, `v2.CODE_GREFFE` et `v2.TYPE_GREFFE`, le moteur des documents
`v2.CODE_GREFFE` et `v2.TYPE_GREFFE`, quand `GreffeEditions` lisait déjà `ref.Greffe` et `ref.InformationGreffe` : un même greffe pouvait
sortir deux tribunaux. Depuis ce lot, le tribunal (ligne `ref.Greffe` du greffe et son `ref.TypeGreffe`) se lit **en un seul endroit**,
`GreffeEditions.TribunalAsync` (`Serveur\Socle\Editions\GreffeEditions.cs`), par la description, le moteur des documents
(`DonneesEdition.GreffeAsync`) et les modèles HTML (`MoteurModelesHtml.GreffeAsync`) ; `INFO_GREFFE` est `ref.InformationGreffe`. Les tables,
colonnes et libellés de la description nomment `ref.*` (« ref.Greffe / NomGreffe », « ref.TypeGreffe / Type du greffe »…).
`PARAM_EDITIONS`, `WEB_PARAMETRAGE` et `NATURE_AFFAIRE` restent lues dans `v2.*` (inchangé). La V2 lit le type du greffe par le code du
greffe lui-même (`RigGreffe.ParamEdition._ChargerTypeGreffe`, `RigGreffe.cs:1685-1714`, Release/2026.6.2) : la V3 de même, aucun écart.

Le critère est **TRA-025 CA01** : la description du greffe est TRA-025 dans ce lot (TRA-017 = les dates de travail ; la demande du lot 34
disait « TRA-017 (description du greffe) »). Le jeu passe ses lignes V2 par le vrai import (`tests\Communs\ImportReferentiels.cs`, décision du
lot 30), puis réécrit `v2.TYPE_GREFFE`, `v2.CODE_GREFFE` et `v2.INFO_GREFFE` en « perime » : la description doit montrer `ref`.

- `.\tests.ps1 TransverseReglages` sur le code d'avant (lecture v2), contrôles écrits d'abord : **code 1, 5 échecs** (TRA-025 CA01 ×3,
  CA02, CA05 ; tables lues « CODE_GREFFE, INFO_GREFFE, TYPE_GREFFE »). Après : **code 0, VERT** (« tables ref.Greffe, ref.InformationGreffe,
  ref.TypeGreffe »).
- Contre-épreuve : `GreffeEditions.TribunalAsync` rebranchée sur `v2.CODE_GREFFE` / `v2.TYPE_GREFFE` → **code 1, 4 échecs** (TRA-025 CA01 ×2,
  CA02, CA05) ; fichier remis, empreinte identique (`daf43089`).
- `grep -rnE "v2\.(CODE_GREFFE|TYPE_GREFFE|INFO_GREFFE)" Serveur` : **0 ligne** (commentaires compris).
- Un greffe sans import (T002) : « ref.InformationGreffe (INFO_GREFFE) est vide… l'import des référentiels ne l'a pas remplie » et « pas de
  ligne dans ref.Greffe » (TRA-025 CA05).

## Captures sur les données de dev au modèle neuf (lot 31, 22/12/2026)

Depuis REF-001 (lot 29), l'écran et les routes lisent les dates dans `ref.DateTravail`, qui était **vide** dans la base de dev : l'écran
n'avait aucune ligne. Après l'import du modèle neuf (`phase-3-bilan.md` § 0) : 12 lignes, autant que `v2.DATE_TRAVAIL`, dont une seule
active (WINS), comme dans RIG v2 (`EstActif = 1`, `LecteurDatesTravail.cs:47`). `.\verifier-copie.ps1 -Compte adminjouguet` (copie du
lot 31, `main` f7d285ab), bureau caché, `RIGV3_ETAT` copié ; images relues :

- [lot05-1-dates-de-travail](captures/lot05-1-dates-de-travail.png) : « Dates de travail », 1 ligne WINS « Dates de travail/fraicheur
  domaine endettement », 20/10/2026, fraîcheur 20/10/2026, ancienne date 10/10/2026, « Lignes de la base du greffe 3801 ».
- [lot05-2-dates-modifier](captures/lot05-2-dates-modifier.png) : « Modifier » ouvre la ligne avec ses règles (fonction GESTDATE, date
  postérieure à aujourd'hui bloquante pour WINS et DATW, ancienne date archivée, « Automatique »).
- [lot05-3-dates-verifier](captures/lot05-3-dates-verifier.png) : « Vérifier » sans changement → « Aucune colonne n'est modifiée : « Dates de
  travail/fraicheur domaine endettement » garde les valeurs de la base. » ; puis « Annuler » : rien d'écrit.
- [lot05-4-parametres-greffe](captures/lot05-4-parametres-greffe.png) : « Paramètres du greffe » (SOC-003), les 8 onglets du greffe 3801
  lus de sa base (Facturation, Taux de base, Relevés et publicité, Lettres-chèques, Trésor public, RIB du Trésor, Comptabilité, Comptes).
- TRA-020 et TRA-025 n'ont pas d'écran (« Réglages du greffe » reste retiré, écart ci-dessus) ; leurs routes, lues sur le serveur de la
  copie avec `X-RigV3-Compte: adminjouguet` : `GET /socle/greffes/3801/description` → « Greffe du Tribunal de Commerce de Grenoble » et ses
  valeurs `INFO_GREFFE` ; `GET /socle/greffes/3801/dates-travail` → WINS « À jour », `peutModifier: true`.
