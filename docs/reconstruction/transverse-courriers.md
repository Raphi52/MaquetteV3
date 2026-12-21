# Courriers d'un dossier (TRA-013) et étiquettes des déclarations et des instances (TRA-014)

<!-- fix-ok: notice écrite en plusieurs temps (création au lot 9, preuves rejouées sur main f99aaaa8, puis la barre « Écrire » au lot 23), pas un correctif : les seuls rouges du banc sont ses contre-épreuves voulues (lot 9 : code 1, 4 échecs ; lot 23 : code 1, 2 échecs), et le rouge RecopieTransfertCheck est mesuré hors lot (section Preuves). -->

Lot 9 du plan-78e3a1ea (« Reconstruction de RIG — phase 3 », fil chef conv-892), 20/12/2026, puis lot 23 (la barre « Écrire » du plan de
travail branchée sur ces routes). Stories TRA-013 et TRA-014 de `R\carnet\socle-transverse.json`.

> **Le carnet n'est pas sur ce poste** (décision du chef : ne plus le chercher). Les critères cités par le banc (`TRA-013 CA01` à `CA07`,
> `TRA-014 CA01` à `CA04`) sont numérotés par ce lot d'après le comportement de RIG v2 décrit ici : **à recaler sur les CAxx du carnet**.
> La mesure `avancement_carnet.py --fichier socle-transverse.json --reste` reste à jouer sur un poste qui a le carnet.

## Pour les autres lots

| Besoin | Point d'entrée |
| --- | --- |
| Les courriers proposés pour un dossier | `GET /socle/greffes/{greffe}/courriers/modeles?entite=&id=` (`RoutesCourriers.Modeles`) → `CourriersProposes` |
| Écrire un courrier (libre ou type) | `POST /socle/greffes/{greffe}/courriers` (`RoutesCourriers.Ecrire`, corps `DemandeCourrier`) → `ResultatGeste` ; `Editions[0].IdEdition` ouvre le PDF par `RoutesEcransGeneres.DocumentEdition` |
| Dans votre propre geste | `CourriersDuDossier.DossierAsync` puis `ModelesAsync` puis `EcrireAsync(geste, greffe, dossier, modele, demande, ct)` (`Serveur\Socle\Courriers\CourriersDuDossier.cs`) |
| Lire les modèles de `v2.COURRIER_JUDICIAIRE` (une étape courrier d'une fiche) | `CourriersDuDossier.ModelesAsync(cn, tx, types, ct, code)` : **la seule lecture** de ces modèles (lot 23) ; les actifs des types donnés, ou un modèle par son code quel que soit son état |
| Les entités dont la V3 écrit les courriers | `RoutesCourriers.EntiteInstance`, `EntiteProcedureCollective`, `EntiteDossierRcs` (`Contrats\Socle\Courriers.cs`) |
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
| CA01 | la liste = les modèles actifs du type d'entité du dossier, par libellé ; une instance d'une prévention a aussi `INSTANCE_PREVENTION` ; un dossier RCS a `COURRIER_DIV` | 3 contrôles + 1 depuis la barre |
| CA02 | un courrier que la V3 ne produit pas est listé avec son motif (sans paramètre « n'a pas de Code de Paramètre Edition », paramètre absent, état Crystal, maquette sans .docx, entité sans données) ; l'écrire est refusé (422), rien d'écrit ; un modèle inactif aussi | 4 contrôles + 1 depuis la barre |
| CA03 (clé) | un courrier **type** : l'édition au libellé du modèle, source le dossier, bloc adresse « \| », file du paramètre (`USER` remplacé), puis son PDF produit par le moteur (phase `P`, `G` ou `E` selon le paramètre) ; deux lignes au journal des gestes (« a créé », « a modifié ») | 4 contrôles, la vraie maquette `LOT2_DMDE_PROVISION` ; 2 depuis la barre |
| CA04 | le courrier **libre** : son texte est exigé, puis imprimé tel quel (« + », « % », « € », lignes) ; son flux est rangé dans la GED | 3 contrôles |
| CA05 | destinataire et adresse exigés (refus champ par champ) pour un modèle qui en a un ; sinon « Document interne », ni nom ni adresse dans le PDF | 2 contrôles + 1 depuis la barre |
| CA06 | dossier RCS : le PDF de `COURRIER_DIV` (vraie maquette `LOT1_CDIV`) porte dénomination, SIREN, n° de gestion, adresse du siège, « RCS <ville> » ; l'adresse est celle de l'établissement référent, la fiche entreprise seulement sans lui (RIG v2 `OPE_DOSSIER_RCS.cs:122-127` ; corrigé au lot 18 : un siège transféré imprimait l'ancienne adresse, `phase-3-bilan.md`) | 3 contrôles + 2 depuis la barre |
| CA07 | droits de RIG v2 : `COURRIER` (« Edition - Courrier vide ») pour le libre, `COURRIER_D` (« Edition - Courriers divers ») pour un type, refus au mot près de RIG v2 ; dossier absent 404, entité non reprise 400 | 3 contrôles + 1 depuis la barre |

### Depuis la barre « Écrire » de la page d'un dossier (lot 23)

Jusqu'au lot 23, la barre « Écrire » de la page d'un dossier rédigeait le courrier **en texte, sur le poste**, avec la liste de démonstration
de `Metier\CourriersDivers.cs` (`CourriersDivers.Rediger`, un nœud GED « courrier » dont l'aperçu était ce texte) : jamais le moteur des
documents, jamais le serveur. Constat en partant : sur un **dossier du greffe**, la barre ne proposait en fait **aucun** courrier — la
famille « Courriers divers » ne valait que pour le judiciaire, et la page d'une affaire judiciaire du greffe n'a pas de barre
(plan-000b8029, lot 6 : `tests\DossierReelCheck\Judiciaire.cs:58`). Seules les affaires de démonstration avaient des courriers.

**Maintenant** (`Pont\PlanTravailActions.cs`) :

- un **dossier du greffe** lit ses courriers sur le serveur avec le dossier (`GET RoutesCourriers.Modeles`) : un dossier RCS
  (`Pont\DossierDuGreffe.cs`, entité `DOSSIER_RCS`) ou une instance et une procédure collective (`Pont\DossierDuGreffeJudiciaire.cs`) ; une
  inscription n'en a pas. La famille « Courriers divers » vaut aussi pour un dossier RCS (`Metier\ActionsDossier.cs`) ;
- la barre les propose, un bouton par modèle, dans l'ordre du serveur ; un modèle que la V3 ne produit pas le dit dans son infobulle. La
  page d'une instance ou d'une procédure collective du greffe n'a que ses courriers : ses écrans ne s'ouvrent pas encore pour elle ;
- un clic le fait **écrire par le serveur** (`POST RoutesCourriers.Ecrire`) : la colonne du document s'ouvre (« Écriture du courrier… »),
  puis montre **le PDF produit** (le document de l'édition, lu comme une pièce du greffe : `EcranGenere.OuvrirEditionAsync`) et le message
  du serveur (« Courrier « Courrier Divers RCS » produit pour ZEIT (1 page). ») ;
- un **refus** du serveur (droit de RIG v2, modèle non produit, destinataire manquant) s'y dit au mot près, comme les autres gestes refusés
  d'un dossier du greffe, et le document dit « Courrier non écrit » ; rien n'est écrit ;
- une **affaire de la démonstration** (sans serveur) garde sa liste et sa rédaction en texte : `CourriersDivers.Rediger` a donc encore un
  appelant, il n'est pas retiré. Un dossier du greffe n'y passe jamais ; `GreffeDuDossier`, qui ne servait qu'à l'en-tête de ce texte pour
  un dossier du greffe, est retiré ;
- **un seul calcul des courriers** : les trois lectures SQL de `v2.COURRIER_JUDICIAIRE` (celle du lot 9, l'étape courrier de la fiche PC
  `CourrierJudiciairePcV2.cs` et celle de l'instance `EtapesMjudV2.cs`) n'en font plus qu'une, `CourriersDuDossier.ModelesAsync`.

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

## Preuves

### Lot 9 (20/12/2026, rejouées sur `main` à jour)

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
  dans une base jetable. Trois PDF relus : `courrier-type-demande-de-provision.pdf` (« Demande de Provision » de l'instance 2025R00406, à
  « ME DETROYAT Sophie, Palais de Justice, 38000 GRENOBLE »), `etiquettes-instance.pdf` (9 étiquettes, une par partie) et
  `etiquettes-declarations.pdf` (les 9 inscriptions RCS du 14/12/2026).
- `.\tests.ps1` complet sur aab91a91 + ce lot : **98 bancs, 11 rouges, code 1**, chacun rejoué sur une copie propre du même commit sans ce lot :
  mêmes échecs (NumerotationSeries, ParcoursComplet, SocleIdentite, SoclePassage, SocleSupervision, Actualites, Charte, CouvertureV2,
  EditionsCheck, Echanges) ; **RecopieTransfertCheck** (REC-001 CA06) instable, pas lié au lot (SQL de dev plein, compteurs d'index de la V2
  retombés à 0 pendant le transfert ; vert au lancement suivant).

### Lot 23 (20/12/2026, copie partie d'origin 6606e76f, `main` d42513f0 réuni au départ)

- Le banc pilote la **vraie session du plan de travail** (`SessionPlanTravail`, ses gestes « ouvrirNumero » et « actionDossier », sa vue)
  contre le **vrai serveur en mémoire** : la liste des courriers, leur écriture et la lecture de leur document passent par les routes du lot 9 ;
  seule la lecture du dossier et de l'affaire (leurs bancs : `EcransMainBaseCheck`, `DossierReelCheck`, sur des dizaines de tables de RIG v2
  absentes de cette base) rend ce que la base du banc porte pour eux (`TransportDuPlan`).
- `.\tests.ps1 TransverseCourriers` : **39 contrôles, 0 échec, code 0** (32 du lot 9 + 7 de la barre). Ceux de la barre : `TRA-013 CA06` (la
  barre d'un dossier RCS propose `COURRIER_DIV` ; un clic montre son PDF : dénomination, SIREN, gestion, siège), `TRA-013 CA03` (depuis la
  barre : l'édition `DOSSIER_RCS|3950201|BANC RCS|12 RUE DU BANC 38000 GRENOBLE|P`, son PDF rangé dans `GED_RIG`, journal « a cree,a modifie »),
  `TRA-013 CA01` (la barre d'une instance : ses 7 modèles actifs par libellé et rien d'autre), `TRA-013 CA03` contrôle clé (« Fiche Instance » :
  PDF du document interne, édition `INSTANCE|3950101|Document interne|E`, journal « a cree,a modifie »), `TRA-013 CA05, CA02` (« Le courrier
  « Demande de Provision » exige un destinataire ; L'adresse du destinataire est obligatoire. », l'état Crystal refusé avec son motif, rien
  d'écrit), `TRA-013 CA07` (sans `COURRIER_D` : « Vous n'êtes pas autorisé à exécuter le processus 'COURRIER_D'. », rien d'écrit).
- **Contre-épreuve rouge** : l'ancien chemin rebranché dans `Pont\PlanTravailActions.cs` (la liste de démonstration et la rédaction en texte
  pour tout dossier) → **code 1, 2 échecs** : la barre du dossier RCS ne propose que « envoyerDossier », et le clic lève « Action
  « courrier:COURRIER_DIV » indisponible sur l'affaire 2020B09002. ». Fichier remis à l'identique (`cmp`), banc revenu vert.
- Bancs voisins **verts, code 0** : `PlanTravailCheck` (la barre de démonstration au mot près), `DossierReelCheck` (une affaire judiciaire du
  greffe sans courrier lu n'a toujours aucune action), `PaletteCheck`, `NomMetierCheck`, `PiecesClasseurCheck`, `EcransGeneresBaseCheck` (les
  étapes courrier des fiches PC et instance, messages au mot près : `Jeux\Apres\PROC_MPC.gestes:393-420`, `PROC_MJUD.gestes`).
- `.\compiler.ps1` : **code 0** (application, serveur, écrans React ; aucun avertissement venu des fichiers du lot).
- **Captures sur bureau caché** (`verifier-copie.ps1 -Compte arthur.lepley -Theme clair|sombre`, `RIGV3_ETAT` copié, agent de test autre que
  celui de l'utilisateur), dossier 2022B00004 ZEIT de la copie de dev, lues : la barre « Écrire » ouverte (« Courrier Divers RCS », « Envoyer
  le dossier par mail »), puis l'aperçu du PDF produit (« TRIBUNAL DE COMMERCE DE GRENOBLE », ZEIT, 3 R Blanc Fontaine 38000 GRENOBLE,
  « Grenoble, 20/12/2026 »), en clair et en sombre.
- **Base de dev remise en état** : les deux éditions écrites par les captures (4454829, 4454830) et leurs quatre documents GED retirés ; les
  préférences de l'agent de test remises à l'identique (thème, onglets). Les quatre lignes du journal des gestes (31444 à 31447) restent : le
  journal ne s'efface pas, par conception (`Base\migrations\SOC-016_gestes.sql:73-80`, SOC-016 CA04).

## Le « module en double » des courriers d'un événement

La demande du lot 9 signalait deux modules en double pour les courriers d'un événement. Constat sur `main` (47a925ae, revu sur f99aaaa8) : les deux
fichiers `Serveur\Socle\EcransGeneres\EditionsEvenement.cs` et `EditionsEvenementV2.cs` ont été **réunis en un seul calcul le 04/12/2026** (commit
`ef493ec4`, lot 20 du plan-0b5d53ce). `EditionsEvenementV2` calcule ; `EditionsEvenement` lit l'événement et écrit, en appelant
`EditionsEvenementV2.CalculerAsync`, `CalculerPcAsync` et `Decouper` (20 appels). Aucun calcul n'est fait deux fois ; les deux sont lus par
une trentaine d'écrivains d'écran. Ce lot n'a donc rien retiré : retirer l'un casserait l'autre.

## Écarts nommés (code comme RIG v2, à valider)

| Écart | Pourquoi |
| --- | --- |
| Courrier libre : RIG v2 fait écrire le corps dans Word, la V3 le fait saisir à l'écran | la V3 produit un PDF. Le texte va dans le flux (étape « Courrier », champ `Courrier-Courrier-Texte`). La maquette `LOT2_COURRIER_LIBRE` de RIG_DEV n'a pas ce champ : son corps reste vide tant que le greffe ne l'y ajoute pas (le banc le prouve avec une maquette qui l'a) |
| L'édition d'un courrier est posée sans la demande du processus (`COURRIER`, `COURRIER_D`) | comme les états et registres judiciaires (`EditionsEtatsV2`) : la trace est le journal des gestes. Le courrier n'est donc pas retrouvé par l'écran Demandes |
| Barre « Écrire » d'un dossier RCS : le destinataire est la société, à l'adresse de sa fiche | RIG v2 le fait saisir (`OPE_DESTINATAIRE`). Un clic de la barre n'a pas de quoi le saisir : la V3 prend la société du dossier à l'adresse de son siège ; un dossier sans adresse est refusé par le serveur (« L'adresse du destinataire est obligatoire. ») |
| Barre « Écrire » d'une instance ou d'une procédure collective : aucun destinataire à choisir | RIG v2 le choisit dans la liste de l'affaire (PC_ALL, parties). La barre n'envoie aucun destinataire : un modèle qui en exige un est refusé en le disant ; un modèle sans destinataire (Fiche Instance, Fiche PC…) est produit. Le courrier libre, dont le texte se saisit, est refusé de même |
| Page d'une affaire judiciaire du greffe : ses seuls courriers dans la barre | ses écrans (dépôts, rôle, audiences…) ne s'ouvrent pas encore pour elle (plan-000b8029, lot 6) ; ses courriers, eux, passent par le serveur |
| Étiquettes : état Crystal ou maquette lot 1 HTML dans RIG v2, planche Word de la V3 | la V3 n'a ni Crystal ni moteur lot 1. La mise en page est celle de la V3 (deux colonnes), pas celle de l'étiquette d'origine |
| ETIQ1 : options « actions RCS » et « séquence W » non reprises | toutes les inscriptions du jour sont étiquetées |
| Dossiers repris : instance, procédure collective, dossier RCS | prévention et mesure : pas d'extracteur de leurs données dans la V3, la route rend 400 en le disant |
| Lot 1 de `PROC_COURRIER` (courrier vide, retour DCA INPI, NPAI) | maquettes HTML lot 1 (`RIG_LOT_UN`) : pas produites par la V3 |
| Code-barre `{# … #}` des maquettes | non posé par le moteur du lot 1 (écart nommé dans `editions-moteur.md`) : il reste en texte |
| La date du courrier et de la planche est l'heure du serveur (`DateTime.Now`, comme `ModuleEditions`) | `HorlogeGreffe` (lot 17, heure d'un greffe d'outre-mer) n'est pas encore dans `main` : à y passer quand il le sera |

## Ce qui reste

- **Choisir le destinataire depuis la barre** (la liste de l'affaire, comme RIG v2), et saisir le texte du courrier libre : sans eux, un
  modèle qui exige un destinataire n'est écrit depuis la barre que pour un dossier RCS.
- **Les étiquettes depuis la page d'une instance** : la route existe (`RoutesCourriers.Etiquettes`), aucune action de la barre ne l'appelle.
- **Les autres actions de la page d'une affaire judiciaire du greffe** : décision du plan-000b8029 (aucune aujourd'hui, hors ses courriers).
- Ce qui ne se fait pas depuis ce poste : la mesure `avancement_carnet.py` (carnet absent).
