# Courriers d'un dossier (TRA-013) et étiquettes des déclarations et des instances (TRA-014)

<!-- fix-ok: notice écrite en plusieurs temps (création, puis preuves rejouées sur main f99aaaa8), pas un correctif : le seul rouge du banc du lot est sa contre-épreuve voulue (code 1, 4 échecs), et le rouge RecopieTransfertCheck est mesuré hors lot (section Preuves). -->

Lot 9 du plan-78e3a1ea (« Reconstruction de RIG — phase 3 », fil chef conv-892), 20/12/2026. Stories TRA-013 et TRA-014 de
`R\carnet\socle-transverse.json`.

> **Le carnet n'est pas sur ce poste** (décision du chef : ne plus le chercher). Les critères cités par le banc (`TRA-013 CA01` à `CA07`,
> `TRA-014 CA01` à `CA04`) sont numérotés par ce lot d'après le comportement de RIG v2 décrit ici : **à recaler sur les CAxx du carnet**.
> La mesure `avancement_carnet.py --fichier socle-transverse.json --reste` reste à jouer sur un poste qui a le carnet.

## Pour les autres lots

| Besoin | Point d'entrée |
| --- | --- |
| Les courriers proposés pour un dossier | `GET /socle/greffes/{greffe}/courriers/modeles?entite=&id=` (`RoutesCourriers.Modeles`) → `CourriersProposes` |
| Écrire un courrier (libre ou type) | `POST /socle/greffes/{greffe}/courriers` (`RoutesCourriers.Ecrire`, corps `DemandeCourrier`) → `ResultatGeste` ; `Editions[0].IdEdition` ouvre le PDF par `RoutesEcransGeneres.DocumentEdition` |
| Dans votre propre geste | `CourriersDuDossier.DossierAsync` puis `ModelesAsync` puis `EcrireAsync(geste, greffe, dossier, modele, demande, ct)` (`Serveur\Socle\Courriers\CourriersDuDossier.cs`) |
| Une planche d'étiquettes | `POST /socle/greffes/{greffe}/etiquettes` (`RoutesCourriers.Etiquettes`, corps `DemandeEtiquettes`) → `PlancheEtiquettes` (le PDF) |
| Les données d'une instance ou d'un dossier RCS pour une maquette | les extracteurs `INSTANCE` et `DOSSIER_RCS` (`ExtracteursCourriers.cs`), trouvés seuls par le moteur commun du lot 1 |

Tout document sort du **moteur commun du lot 1** : `MoteurEditions.ProduireUneAsync` pour un courrier (édition posée puis produite dans le
même geste), `MoteurEditions.Fabriquer` pour la planche.

## TRA-013 — écrire un courrier libre ou un courrier type à partir d'un dossier

**RIG v2.** Une affaire judiciaire : l'étape « Courrier Divers (Dont Réclamation) » (`OPE_COURRIER_RECLAMATION.cs`). Le type de courrier est un
modèle **actif** de `COURRIER_JUDICIAIRE` du type d'entité de l'affaire. Un modèle sans destinataire (`COUJU_WITH_DEST` faux) va au document
interne. L'édition prend le paramètre (`COUJU_CODE_PRMED`) et le libellé du modèle, source l'entité. Un dossier RCS : `PROC_COURRIER.cs`, son
courrier divers `COURRIER_DIV` au destinataire saisi. Le **courrier libre** est le modèle `COU_LIBRE` de RIG_DEV (paramètre `COURR_LIBRE`,
maquette `LOT2_COURRIER_LIBRE`) : RIG v2 l'affiche avant impression et l'agent en écrit le corps dans Word.

**La V3** (`Serveur\Socle\Courriers\CourriersDuDossier.cs`, `ModuleCourriers.cs`) :

| Critère (à recaler) | Ce qui est fait | Contrôle du banc |
| --- | --- | --- |
| CA01 | la liste = les modèles actifs du type d'entité du dossier, par libellé ; une instance d'une prévention a aussi `INSTANCE_PREVENTION` ; un dossier RCS a `COURRIER_DIV` | 3 contrôles |
| CA02 | un courrier que la V3 ne produit pas est listé avec son motif (sans paramètre « n'a pas de Code de Paramètre Edition », paramètre absent, état Crystal, maquette sans .docx, entité sans données) ; l'écrire est refusé (422), rien d'écrit ; un modèle inactif aussi | 4 contrôles |
| CA03 (clé) | un courrier **type** : l'édition au libellé du modèle, source le dossier, bloc adresse « \| », file du paramètre (`USER` remplacé), puis son PDF produit par le moteur (phase `P`, `G` ou `E` selon le paramètre) ; deux lignes au journal des gestes (« a créé », « a modifié ») | 4 contrôles, la vraie maquette `LOT2_DMDE_PROVISION` |
| CA04 | le courrier **libre** : son texte est exigé, puis imprimé tel quel (« + », « % », « € », lignes) ; son flux est rangé dans la GED | 3 contrôles |
| CA05 | destinataire et adresse exigés (refus champ par champ) pour un modèle qui en a un ; sinon « Document interne », ni nom ni adresse dans le PDF | 2 contrôles |
| CA06 | dossier RCS : le PDF de `COURRIER_DIV` (vraie maquette `LOT1_CDIV`) porte dénomination, SIREN, n° de gestion, adresse du siège, « RCS <ville> » | 2 contrôles |
| CA07 | droits de RIG v2 : `COURRIER` (« Edition - Courrier vide ») pour le libre, `COURRIER_D` (« Edition - Courriers divers ») pour un type, refus au mot près de RIG v2 ; dossier absent 404, entité non reprise 400 | 3 contrôles |

## TRA-014 — éditer des étiquettes pour les déclarations et les instances

**RIG v2.** Les instances (fonction `JREG`) : l'état Crystal `InstanceEtiquette.rpt` (paramètres `ETIQUETTES_INSTANCES`,
`ETIQUETTES_INS_DBL`) sur la vue `CR_SE_Etiquette` : une étiquette par partie (rôle, civilité, désignation, qualité, postulant, plaidant, mode de
présentation ; jointure interne sur le mode de présentation). Les déclarations (fonction `RETIQ1`, « étiquettes des inscriptions du RCS ») : le
processus VB6 ETIQ1 (`ULT_0CCETIQ.cls`, date de travail) et la maquette lot 1 `LETIQ1` : une étiquette par inscription au RCS du jour.

**La V3** (`Serveur\Socle\Courriers\EtiquettesDuGreffe.cs`) : une planche Word de la V3 (deux étiquettes par ligne) fusionnée par le moteur
commun ; la route rend le PDF sans rien écrire, comme RIG v2 montre l'état Crystal à l'écran.

| Critère (à recaler) | Ce qui est fait | Contrôle du banc |
| --- | --- | --- |
| CA01 (clé) | une étiquette par partie à mode de présentation, dans l'ordre des parties, plusieurs instances dans l'ordre demandé | 3 contrôles |
| CA02 | une étiquette par inscription RCS du jour (chrono, date, type, dénomination, gestion, SIREN), par chrono, pas celles de la veille | 2 contrôles |
| CA03 | la planche : deux étiquettes par ligne, 25 étiquettes sur 2 pages, aucune perdue | 2 contrôles |
| CA04 | `JREG` / `RETIQ1` exigés ; rien à étiqueter « Aucun élément trouvé » (message de RIG v2) ; nature inconnue 400, jour ou instance manquants 422 ; aucune édition écrite | 4 contrôles |

## Preuves (20/12/2026, rejouées sur `main` à jour)

Le lot a d'abord été prouvé sur `main` 47a925ae, puis reporté tel quel sur `main` aab91a91 (réunion avec origin, lot 22), et enfin avancé sur
`main` f99aaaa8 (lot 6 réuni : 15 fichiers, aucun commun avec ce lot).

- `.\compiler.ps1` : **code 0** sur aab91a91 et sur f99aaaa8 (application, serveur, écrans React ; aucun avertissement venu des fichiers du lot).
- `.\tests.ps1 TransverseCourriers` : **32 contrôles, 0 échec, code 0** sur les deux bases (`tests\TransverseCourriersCheck`, bases jetables,
  vrai serveur en mémoire, vraies maquettes de RIG_DEV dans `tests\TransverseCourriersCheck\Maquettes`). Les 32 contrôles citent `TRA-013 CA01`
  à `CA07` (21) et `TRA-014 CA01` à `CA04` (11).
- **Contre-épreuve rouge** : l'extracteur d'instance qui nomme mal l'ULT « n° de rôle » et la jointure externe au lieu d'interne sur le mode
  de présentation → **code 1, 4 échecs** (TRA-013 CA03, CA05 ; TRA-014 CA01 ×2). Fichiers remis à l'identique (`cmp`), banc revenu vert (32/0).
- **Copie de dev** : `tests\TransverseCourriersCheck\binverif\Debug\net10.0-windows\TransverseCourriersCheck.exe --copie-dev <dossier> 489949 2026-12-14`
  → **code 0, 8 contrôles**. La copie de dev (`rigv3_rep_RIGDEV_v3_20261204_110028`, 127.0.0.1,14330) est lue en SELECT seul, puis recopiée
  dans une base jetable. Trois PDF relus :
  - `courrier-type-demande-de-provision.pdf` : « Demande de Provision » de l'instance **2025R00406** « La SAS GCA POMPAGE # La SAS 3B », à
    « ME DETROYAT Sophie, Palais de Justice, 38000 GRENOBLE » (postulant de la 1re partie), daté « Grenoble, le 20 décembre 2026 », corps de
    la maquette du greffe. Le « ** euros » du corps est écrit tel quel dans la maquette `LOT2_DMDE_PROVISION` (RIG v2 le fait compléter dans
    Word) ; le code-barre `{# 35, 2025R00406 #}` reste en texte (écart nommé plus bas) ;
  - `etiquettes-instance.pdf` : 9 étiquettes, une par partie. L'instance en a bien 9 dans la copie de dev, dont 3 « La SAS 3B » et 3 « La SA
    GCA LOGISTIQUE » aux identifiants distincts (`v2.PARTIE`, relue le 20/12) : ce ne sont pas des doublons de jointure ;
  - `etiquettes-declarations.pdf` : les 9 inscriptions RCS du 14/12/2026 (F26/009993 à F26/010001, « LOT56C PASSAGE CONSEIL » gestion
    2026B00913 RCS 988 560 116, puis « LOT56D GRILLE CONSEIL »), deux par ligne.
- `.\tests.ps1` complet sur aab91a91 + ce lot : **98 bancs, 11 rouges, code 1** ; TransverseCourriers, PlanTravail verts. Chaque rouge est
  rejoué sur une copie propre du même commit, sans ce lot :
  - mêmes bancs, mêmes échecs : NumerotationSeries (1), ParcoursComplet (26), SocleIdentite (2), SoclePassage (1), SocleSupervision (1) — la
    liste du chef après le lot 19 — et quatre arrivés avec la réunion d'origin : Actualites (1), Charte (1), CouvertureV2 (3), EditionsCheck
    (338, les mêmes lignes au mot près : « absent de la base V3, compléter la copie de dev ») ; Echanges (la compilation des sources RIG v2
    `D:\RigApplication\...\RigPlieuse` échoue, `DecoupageEnveloppe` inconnu) ;
  - **RecopieTransfertCheck** (REC-001 CA06, 1 échec) : **instable, pas lié au lot**. Mesuré par un relevé des compteurs ajouté au banc dans
    une copie jetable, avec les fichiers du lot : l'empreinte de la V2 reste identique, mais tous ses compteurs d'index retombent à 0 pendant
    le transfert (166 624 → 594). Au lancement suivant, même binaire et mêmes fichiers, le banc est vert (166 624 → 166 624). Le SQL de dev
    tourne à 100 % de ses 4 Go : pendant les ~40 s du transfert, la V2 n'est pas utilisée (l'outil lit son instantané), et le serveur peut
    vider son cache, donc ces compteurs. Décision notée au plan pour les autres lots.
- Sur f99aaaa8 : TransverseCourriers (32/0), TransverseArrivees et PlanTravail **verts, code 0**.

## Le « module en double » des courriers d'un événement

La demande du lot signalait deux modules en double pour les courriers d'un événement. Constat sur `main` (47a925ae, revu sur f99aaaa8) : les deux fichiers
`Serveur\Socle\EcransGeneres\EditionsEvenement.cs` et `EditionsEvenementV2.cs` ont été **réunis en un seul calcul le 04/12/2026** (commit
`ef493ec4`, lot 20 du plan-0b5d53ce). `EditionsEvenementV2` calcule ; `EditionsEvenement` lit l'événement et écrit, en appelant
`EditionsEvenementV2.CalculerAsync`, `CalculerPcAsync` et `Decouper` (20 appels). Aucun calcul n'est fait deux fois ; les deux sont lus par
une trentaine d'écrivains d'écran. Ce lot n'a donc rien retiré : retirer l'un casserait l'autre.

## Écarts nommés (code comme RIG v2, à valider)

| Écart | Pourquoi |
| --- | --- |
| Courrier libre : RIG v2 fait écrire le corps dans Word, la V3 le fait saisir à l'écran | la V3 produit un PDF. Le texte va dans le flux (étape « Courrier », champ `Courrier-Courrier-Texte`). La maquette `LOT2_COURRIER_LIBRE` de RIG_DEV n'a pas ce champ : son corps reste vide tant que le greffe ne l'y ajoute pas (le banc le prouve avec une maquette qui l'a) |
| L'édition d'un courrier est posée sans la demande du processus (`COURRIER`, `COURRIER_D`) | comme les états et registres judiciaires (`EditionsEtatsV2`) : la trace est le journal des gestes. Le courrier n'est donc pas retrouvé par l'écran Demandes |
| Étiquettes : état Crystal ou maquette lot 1 HTML dans RIG v2, planche Word de la V3 | la V3 n'a ni Crystal ni moteur lot 1. La mise en page est celle de la V3 (deux colonnes), pas celle de l'étiquette d'origine |
| ETIQ1 : options « actions RCS » et « séquence W » non reprises | toutes les inscriptions du jour sont étiquetées |
| Dossiers repris : instance, procédure collective, dossier RCS | prévention et mesure : pas d'extracteur de leurs données dans la V3, la route rend 400 en le disant |
| Lot 1 de `PROC_COURRIER` (courrier vide, retour DCA INPI, NPAI) | maquettes HTML lot 1 (`RIG_LOT_UN`) : pas produites par la V3 |
| Code-barre `{# … #}` des maquettes | non posé par le moteur du lot 1 (écart nommé dans `editions-moteur.md`) : il reste en texte |
| La date du courrier et de la planche est l'heure du serveur (`DateTime.Now`, comme `ModuleEditions`) | `HorlogeGreffe` (lot 17, heure d'un greffe d'outre-mer) n'est pas encore dans `main` : à y passer quand il le sera |

## Ce qui reste

- **L'écran.** La barre « Écrire » de la page du dossier (`Pont\PlanTravailActions.cs`, `ActionsDisponibles` et `ProduireCourrier`) lit
  toujours la liste de démonstration de `Metier\CourriersDivers.cs`, pour toute affaire. La brancher sur `RoutesCourriers.Modeles` et
  `RoutesCourriers.Ecrire` pour un dossier du greffe est la suite. L'écran « Courriers divers » (`PROC_COURRIER_DIVERS`), retiré le 03/12, n'est
  pas ressuscité (décision du chef).
- `CourrierJudiciairePcV2.cs` (étape courrier de la fiche PROC_MPC) relit lui aussi `COURRIER_JUDICIAIRE`, avec ses destinataires « DI » et
  « AUTRE » et le courriel. Le faire passer par `CourriersDuDossier.ModelesAsync` éviterait une seconde lecture des modèles.
- Ce qui ne se fait pas depuis ce poste : la mesure `avancement_carnet.py` (carnet absent).
