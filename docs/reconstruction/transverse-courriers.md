# Courriers d'un dossier (TRA-013) et étiquettes des déclarations et des instances (TRA-014)

<!-- fix-ok: notice écrite en plusieurs temps (création au lot 9, preuves rejouées sur main f99aaaa8, la barre « Écrire » au lot 23, la demande COURRIER et le canal au lot 24), pas un correctif : les seuls rouges du banc sont ses contre-épreuves voulues (lot 9 : code 1, 4 échecs ; lot 23 : code 1, 2 échecs ; lot 24 : code 1, 6 échecs ; lot 37 : code 1, 2 échecs, deux fois, et un test vitest rouge), et le rouge RecopieTransfertCheck est mesuré hors lot (section Preuves). -->

Lot 9 du plan-78e3a1ea (« Reconstruction de RIG — phase 3 », fil chef conv-892), 20/12/2026, puis lot 23 (la barre « Écrire » du plan de
travail branchée sur ces routes), puis lot 24 (21/12/2026 : le courrier sur sa demande `COURRIER`, son canal et son destinataire choisis
avant d'écrire, comme RIG v2 ; le parcours de bout en bout rejoué sur un même dossier), puis lot 37 (22/12/2026 : les étiquettes
depuis l'interface — la barre « Écrire » d'une instance et l'écran « Étiquettes des déclarations »). Stories TRA-013 et TRA-014 de
`R\carnet\socle-transverse.json`.

> **Le carnet n'est pas sur ce poste** (décision du chef : ne plus le chercher). Les critères cités par le banc (`TRA-013 CA01` à `CA10`,
> `TRA-014 CA01` à `CA07`) sont numérotés par ce lot d'après le comportement de RIG v2 décrit ici : **à recaler sur les CAxx du carnet**.
> La mesure `avancement_carnet.py --fichier socle-transverse.json --reste` reste à jouer sur un poste qui a le carnet.

## Pour les autres lots

| Besoin | Point d'entrée |
| --- | --- |
| Les courriers proposés pour un dossier | `GET /socle/greffes/{greffe}/courriers/modeles?entite=&id=` (`RoutesCourriers.Modeles`) → `CourriersProposes` |
| Écrire un courrier (libre ou type) | `POST /socle/greffes/{greffe}/courriers` (`RoutesCourriers.Ecrire`, corps `DemandeCourrier`) → `ResultatGeste` ; `Editions[0].IdEdition` ouvre le PDF par `RoutesEcransGeneres.DocumentEdition` |
| Dans votre propre geste | `CourriersDuDossier.DossierAsync` puis `ModelesAsync` puis `EcrireAsync(geste, greffe, dossier, modele, demande, ct)` (`Serveur\Socle\Courriers\CourriersDuDossier.cs`) : la demande `COURRIER` close et rattachée au dossier est écrite avec l'édition (lot 24) |
| Écrire par courriel | `DemandeCourrier.Canal = RoutesCourriers.CanalCourriel`, `Courriel` (adresses « ; ») et `ModeleCourriel` (un type de `v2.EMAIL_MODEL`, ceux de `CourriersProposes.ModelesCourriel`) : l'édition porte l'envoi, « Envoyer par courriel » des « Documents produits » l'accepte (lot 24) |
| Lire les modèles de `v2.COURRIER_JUDICIAIRE` (une étape courrier d'une fiche) | `CourriersDuDossier.ModelesAsync(cn, tx, types, ct, code)` : **la seule lecture** de ces modèles (lot 23) ; les actifs des types donnés, ou un modèle par son code quel que soit son état |
| Les entités dont la V3 écrit les courriers | `RoutesCourriers.EntiteInstance`, `EntiteProcedureCollective`, `EntiteDossierRcs` (`Contrats\Socle\Courriers.cs`) |
| Une planche d'étiquettes | `POST /socle/greffes/{greffe}/etiquettes` (`RoutesCourriers.Etiquettes`, corps `DemandeEtiquettes`) → `PlancheEtiquettes` (le PDF) |
| Une planche depuis le pont (barre, écran) | `EcranEtiquettes.PlancheAsync(serveur, greffe, demande)` (`Pont\EcranEtiquettes.cs`) → `PlancheLue` : `Mode` « serveur » (la planche), « refuse » (403, motif du serveur), « rejete » (400/422, refus de RIG v2), « erreur » ; jamais une planche de démonstration (lot 37) |
| Griser une action de la barre sans le droit de RIG v2 | `ActionDossierVue.Refus` (`Pont\PlanTravailVue.cs`) : le motif du serveur ; `web\src\plan\ActionsDossier.tsx` la montre grisée (`aria-disabled`, motif en infobulle), le clic remonte et la session dit le refus (lot 37) |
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
| CA08 (clé du lot 24) | le courrier est posé sur **sa demande `COURRIER`**, écrite dans le même geste et close (« V », plus en cours, date de validation, arrivée `AUT`, ligne du rapport : `DemandeClotureeV2.EcrireAsync`) ; un dossier RCS : rattachée par `DMND_ID_DSRCS`, son n° de gestion en indicatif et son nom (`PROC_COURRIER._RattacherDemande`, :128-147) ; une instance : l'affaire de l'instance, son n° de rôle et son `DOSSIER_DEMANDE` (2J, avec 2P sa procédure collective ou 2R sa prévention) ; une procédure collective : son affaire, son n° et 2P (conv-3072, 23/12/2026). Le courrier est alors dans les éditions des demandes du dossier ou de l'affaire (l'« Historique des pièces ») et « Documents produits » le dit supprimable | 4 contrôles + 2 depuis la barre |
| CA09 | le **canal** choisi avant d'écrire (le tableau d'édition lot 2 de RIG v2) : par courriel, l'édition porte l'envoi, les adresses nettoyées et le modèle de courriel, n'est pas imprimée (« E ») ; « Envoyer par courriel » l'accepte, le jumeau écrit par courrier reste « sans modèle » ; adresse fausse ou vide, modèle manquant ou inconnu (règles et mots de `OPE_TAB_LOT3._VerifierLot2`, :644-660), document interne ou canal inconnu : refus champ par champ, ni demande ni édition. La barre propose les modèles du greffe (sans ceux d'Amitel pour un autre agent) et ouvre une fenêtre « Écrire » avant tout envoi | 5 contrôles + 2 depuis la barre |
| CA10 | depuis la page d'une **instance**, le destinataire se choisit dans la fenêtre « Écrire » (RIG v2 le fait choisir) : « Demande de Provision » s'écrit à ce destinataire, sur la demande `COURRIER` rattachée à l'affaire de l'instance ; la saisie refusée se rouvre telle quelle | 1 contrôle depuis la barre |
| Lot 24 du plan-30d57fd7 (01/01/2027) | plusieurs courriers cochés s'écrivent en une fois ; « Recommandé électronique » se propose si le greffe l'a réglé (MODE_ENVOI_LRAR_ACTIF) et refuse une adresse à l'étranger, comme RIG v2 2026.6.6 ; écarté : le bouton de facturation (0 facture sur 10 870 demandes depuis 2020) ; écart : le représentant légal n'est pas proposé | `tests/TransverseCourriersCheck` ; vitest |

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

### La demande, le canal, le destinataire : comme RIG v2 (lot 24)

**Le défaut** (juge final du plan, `phase-3-bilan.md` § 3.2) : sur 2026B00914, le courrier écrit par la barre ne partait pas par courriel
(bouton grisé, pas de modèle), ne se supprimait pas (« La suppression ne se vérifie pas ») et n'était pas dans l'« Historique des pièces ».
**La cause** : l'édition était posée sans demande (`DemandeEditionWordAsync(geste, null, …)`, lots 9 et 23), et rien ne choisissait le canal.

**Décision du chef** (règle 6, voies A + B) : comme `PROC_COURRIER` de RIG v2
(`RIG\DLL\Processus\PROC_COURRIER\contexte.md`, `PROC_COURRIER.cs:128-147`, `PROC_COURRIER.Designer.cs:91-94`).

- **(A) La demande** (`CourriersDuDossier.DemandeAsync`) : écrite au code `COURRIER` (celui de `PROC_COURRIER` pour le courrier vide comme
  pour le courrier divers), close par `DemandeClotureeV2.EcrireAsync` (numéro DMD, arrivée AUT, catégorie, ligne du rapport, date de
  validation), au nom du dossier ; rattachée comme `_RattacherDemande` (dossier RCS : `DMND_ID_DSRCS` et n° de gestion) ; l'édition est
  posée sur elle. Trace au journal : « a créé la demande Dxxxx du courrier… », puis l'édition, puis son document.
- **(B) Le canal** (`CourriersDuDossier.CanalAsync`) : `courrier` (imprimé, le paramètre d'édition décide) ou `courriel` — l'adresse et un
  modèle de `v2.EMAIL_MODEL`, contrôlés par les règles du panneau Éditions (`EcrivainEditionsAttente.CourrielIncorrect`, `CourrielVide`,
  `SansModeleCourriel`, `ModeleCourrielInconnu`, `ModeleExisteAsync` : la même règle, pas une copie) ; posés sur l'édition
  (`DMNED_ENVOI_PAR_MAIL`, `DMNED_ADRESSE_MAIL_DESTINATAIRE`, `DMNED_EMAIL_TYPE`), que l'envoi du lot 14 relit.
- **(C) Le destinataire** : la barre ouvre une **fenêtre « Écrire »** (`web\src\plan\Modales.tsx`, `EcritureCourrier` ; pont
  `Pont\PlanTravailActions.cs`, gestes « courrier… » de `Pont\PlanTravailVue.cs`) pour tout courrier que la V3 produit et qui a un
  destinataire : la société et l'adresse de la page pour un dossier RCS (modifiables), à saisir pour une instance ; le texte d'un courrier
  libre ; le canal, puis l'adresse et le modèle de courriel. Un document interne s'écrit au clic, comme avant. Après un courrier écrit, la
  page d'un dossier RCS relit ses pièces : le courrier rejoint l'« Historique des pièces » sans rouvrir le dossier.
- **(D) Écran « Demandes »** : « Rattacher à une affaire… » s'ouvre en fenêtre au-dessus de la liste (`web\src\ecrans\EcranDemandes.tsx`,
  `wwwroot\rig-accueil.css` `.rig-impression--rattacher`) ; glissé dans la liste, il la tassait à trois lignes sous un titre qui chevauchait
  la troisième.

**Le parcours de bout en bout, rejoué sur un même dossier** (21/12/2026). `.\verifier-copie.ps1 -Compte arthur.lepley -Id
run-run-6f23b52926c5-1` : l'application **et le serveur de cette copie** (port 5101) sur la copie de dev Docker
(`rigv3_rep_RIGDEV_v3_20261204_110028`, greffe 3801), bureau caché, réglages copiés (`RIGV3_ETAT`), agent de test `arthur.lepley` (pas
`ADMINSINTES`, l'agent de l'utilisateur). Il porte déjà `COURRIER`, `COURRIER_D`, `POOL_EDIT`, `RECHAFF`, `ARRIVEE` (`soc.RoleFonction`, lu) :
**aucun droit ajouté ni retiré**. Chaque étape photographiée puis relue (`captures\phase-3-parcours2-*.png`), la base relue en lecture seule.

| # | Geste | Ce que l'écran a dit | Relu en base | Capture |
| --- | --- | --- | --- | --- |
| 1 | « Arrivée du courrier » → « Enregistrer un pli » : Poste, « Dépôt des comptes annuels », dossier 2026B00914 | « Pli n°A2635500006 enregistré (Poste, 21/12/2026) : demande D2635500006 créée, demande d'arrivée D2635500005. » | D2635500006 : DCA, Q, dossier 215737 | `-01`, `-02` |
| 2 | « Demandes » → la demande cochée → « Rattacher à une affaire… » | la fenêtre s'ouvre **au-dessus** de la liste, qui garde ses lignes (D) | — | `-03`, `-04` |
| 3 | n° de demande D2634856103 → « Rechercher » → « Rattacher » → « Oui » | « 1 affaire trouvée » (5516327) ; « Demande D2635500006 rattachée à l'affaire 5516327 (elle était dans l'affaire 5516344). » | `DMND_ID_AFFRE` 5516327 ; journal 31473 | `-05`, `-06`, `-07` |
| 4 | « Ouvrir le dossier » → page de 2026B00914 LOT56D GRILLE CONSEIL | « Historique des pièces » **26** | — | `-08` |
| 5 | barre : « Courrier Divers RCS » | la fenêtre « Écrire » : LOT56D GRILLE CONSEIL, 25 Avenue Félix Viallet 38000 GRENOBLE, canal « Courrier (imprimé) » | rien d'écrit | `-09` |
| 6 | canal « Courriel », `parcours.lot24@exemple.invalid`, modèle « ES RCS » → « Écrire » | « Courrier « Courrier Divers RCS » produit pour LOT56D GRILLE CONSEIL (1 page) : demande D2635500007 rattachée à 2026B00914 LOT56D GRILLE CONSEIL. Envoi par courriel à parcours.lot24@exemple.invalid (modèle ES RCS) : « Envoyer par courriel » dans « Documents produits ». » ; le PDF au « 25 AV Félix Viallet » | D2635500007 : `COURRIER`, V, plus en cours, validée 14:50:25, `DMND_ID_DSRCS` 215737, indicatif 2026B00914, arrivée A2635500007 ; édition 4454835 sur elle, `ES RCS`, adresse posée, non imprimée, phase E ; GED n°4 (DOSSIER_RCS 215737) ; journal 31474-31476 | `-10`, `-11` |
| 7 | (relecture du dossier) | « Historique des pièces » **27** : « LOT56D GRILLE CONSEIL Courrier Divers RCS — Édition pour LOT56D GRILLE CONSEIL, demande D2635500007 », qui ouvre le PDF | — | `-12`, `-13` |
| 8 | « Documents produits » → le courrier | « Envoyer par courriel » **actif**, l'adresse reprise ; « Supprimer » actif | — | `-14` |
| 9 | « Envoyer par courriel » | « Le courriel de « Courrier Divers RCS » est parti à parcours.lot24@exemple.invalid (hors production : rangé dans la boîte de dépôt, …\RigV3\courriels\81deacba-….eml). » ; colonne « **Envoyé le 21/12/2026 14:53** à parcours.lot24@… » ; « Supprimer » se grise alors avec la règle de RIG v2 (« un courriel y est préparé, et il en garde la trace ») | file SED-008 `v2.DEMANDE_EDITION_EMAIL` 2443 (édition 4454835, type ES RCS, préparée et passée à 14:53:29 par `EnvoiDesDocuments.EnvoyerAsync`) ; `sed.CourrielDocument` lié ; `.eml` relu (To, objet « RCS ») ; journal 31477 | `-15` |
| 10 | dossier → « Courrier Divers RCS » → canal courrier → « Écrire » | « … demande D2635500008 rattachée à 2026B00914 … » ; l'historique passe à **28** sans rouvrir le dossier | D2635500008 : `COURRIER`, V, dossier 215737 ; édition 4454836 ; GED n°5 ; journal 31478-31480 | `-16` |
| 11 | « Documents produits » → D2635500008 → « Supprimer » → « Oui, supprimer » | « Supprimer » actif (le verdict se vérifie), « Envoyer par courriel » grisé (écrit par courrier) ; puis « L'édition « Courrier Divers RCS » est supprimée : elle se restaure en cochant « Inclure les supprimées ». » | édition 4454836 dans `v2.DEMANDE_EDITION_SUPPRIMEE` (sa demande 7088270), plus dans `v2.DEMANDE_EDITION` ; journal 31481 | `-17`, `-18`, `-19` |
| 12 | (C) instance 2025R00406 → « Demande de Provision » → destinataire « Maître Test PARCOURS LOT24 », 3 rue du Palais / 38000 GRENOBLE → « Écrire » | « Courrier « Demande de Provision » produit pour Maître Test PARCOURS LOT24 (1 page) : demande D2635500009 rattachée à 2025R00406 … » ; le PDF à ce destinataire | D2635500009 : `COURRIER`, V, affaire 5381509 (= `INSTN_ID_AFFRE`), indicatif 2025R00406 ; édition 4454837 ; GED n°6 (INSTANCE 489949) ; `v2.VIDIGED_INDEX` 278397 | `-20`, `-21` |

L'« Historique des pièces » à 27 (`-12`) est lu après une relance de l'application (le correctif de relecture des pièces est venu après
l'étape 6) ; la relecture dans la session est prouvée à l'étape 10 (26 → 27 → **28** sans rouvrir). **Aucun courriel n'a quitté le poste** :
le serveur de dev n'a pas `Courriels:Production`, l'adresse est en `.invalid`.

**Ce qui reste dans la copie de dev** (données de dev, jamais SQL-DEV ni la production) : arrivées A2635500005 à A2635500008 et demandes
D2635500005 à D2635500009 (`DMND_ID_DMND` 7088267 à 7088271), le rattachement de D2635500006 à l'affaire 5516327, les éditions 4454835 et
4454837 (4454836 supprimée, dans `DEMANDE_EDITION_SUPPRIMEE`), les documents GED 4 à 6 et l'index VidiGED 278397, le courriel 2443 et son lien,
les lignes 31470 à 31484 du journal (le journal ne s'efface pas, par conception : SOC-016 CA04). Aucun droit n'a été touché.

### Preuves du lot 24 (21/12/2026, copie partie d'origin, `main` réuni au départ 9a62679a)

- `.\tests.ps1 TransverseCourriers` : **51 contrôles, 0 échec, code 0** (39 d'avant + 12 du lot 24 : `TRA-013 CA08` ×5, `CA09` ×6, `CA10`).
  Les contrôles d'avant qui comptaient le journal à deux lignes en comptent trois (la demande, l'édition, son document).
- **Contre-épreuve rouge** sur la création de la demande : `DemandeClotureeV2.EcrireAsync` remplacé dans `CourriersDuDossier.DemandeAsync` par
  une demande non écrite → **code 1, 6 échecs** (`CA08` clé, `CA08` historique avec « La suppression ne se vérifie pas : l'édition n'est rattachée
  à aucune demande de la base du greffe. », `CA09` sur la demande, `CA08` de l'instance et de la barre, `CA10`). Fichier remis à l'identique
  (`cmp`), banc revenu vert (51/0).
- Bancs voisins **verts, code 0** : `PlanTravailCheck`, `NomMetierCheck`, `DossierReelCheck`, `EditionsSuiviCheck`, `EditionsEnvoiCheck`,
  `TransverseAffairesCheck`, `TransverseDemandesCheck` ; `.\tests.ps1 Vitest` : **2 179 tests, code 0** (dont la fenêtre « Écrire »,
  `web\src\plan\Modales.test.tsx`, et « Rattacher » en fenêtre, `web\src\ecrans\EcranDemandes.test.tsx`).
- `.\compiler.ps1` : **code 0** (application, serveur, écrans React).

### Les courriers créés dans l'application (22/12/2026, conv-3072)

L'écran « Modèles de courriers » crée un courrier : depuis une page blanche (l'en-tête du greffe au choix) ou en copiant un modèle, avec son
nom et le genre de dossier où il s'écrit (affaire, procédure collective, dossier RCS). Il n'existe que dans la V3 : table
`edi.ModeleCourrier` (migration `EDI-076`), code préfixé `V3_`, jamais dans `edi.Maquette` ni renvoyé à RIG v2.

- **Où il apparaît** : tout de suite dans la barre « Écrire » d'un dossier de son genre, après les modèles du greffe
  (`CourriersDuDossier.ModelesAsync`, `ModeleCourrierLu.Neuf`). Retiré, il n'y est plus ; ses éditions passées restent.
- **Ce qu'il lit** : les champs de son dossier, extraits par la V3 (`Serveur/Socle/Editions/CourriersNeufs.cs`, processus `COURRIER_V3`) : les
  étapes d'une affaire (`FluxIns.EtapesAsync`), d'une procédure ou d'un dossier du registre (`FluxEditionsRcs.DossierSeulAsync`).
- **Ce que l'agent obtient** : un document Word sur sa demande `COURRIER`, que la page ouvre dans son logiciel ; l'« Historique des pièces »
  le montre pour un dossier RCS, pas pour une affaire (comme tout courrier, lot 24). La fabrication est vérifiée avant le geste : un courrier qui
  ne se fabrique pas est refusé, rien n'est écrit. Canal et destinataire : ceux de tout courrier (lot 24).
- **Preuves** : `tests/ModelesCourriersCheck` (section « Creer un courrier » : créer, copier, remplir, écrire depuis un dossier, retirer) et
  `web/src/ecrans/EcranModelesCourriers.test.tsx`. Dans la vraie application (bureau caché, 22/12/2026) : « Courrier essai 3072 » créé à
  l'en-tête du greffe, proposé dans la liste « Écrire » de l'affaire 2026IP00319, écrit (demande D2635600001, document de 23 Ko en base).

## TRA-014 — éditer des étiquettes pour les déclarations et les instances

**RIG v2.** Les instances (fonction `JREG`) : l'état Crystal `InstanceEtiquette.rpt` (paramètres `ETIQUETTES_INSTANCES`,
`ETIQUETTES_INS_DBL`) sur la vue `CR_SE_Etiquette` : une étiquette par partie (rôle, civilité, désignation, qualité, postulant, plaidant, mode de
présentation ; jointure interne sur le mode de présentation). Les déclarations (fonction `RETIQ1`, « étiquettes des inscriptions du RCS ») : le
processus VB6 ETIQ1 (`ULT_0CCETIQ.cls`, date de travail) et la maquette lot 1 `LETIQ1` : une étiquette par inscription au RCS du jour.

**La V3** (`Serveur\Socle\Courriers\EtiquettesDuGreffe.cs`) : une planche Word de la V3 (deux étiquettes par ligne) fusionnée par le moteur
commun ; la route rend le PDF sans rien écrire, comme RIG v2 montre l'état Crystal à l'écran.

**Depuis l'interface (lot 37).** Là où RIG v2 les offre (menu de RIG_DEV, lu en lecture seule : `MENU_SOUSMENU_PROCESSUS`) :
- **les étiquettes des parties d'une instance** — JREG est l'écran « Consultations, statistiques, surveillance, éditions en masse » du menu
  JUD (`CONSJUD`) ; la V3 les donne **depuis la page de l'instance** : « Étiquettes des parties », dernière action de la barre « Écrire »
  (après ses courriers, touche E ; `Metier\ActionsDossier.cs` `EtiquettesDesParties`, `Pont\PlanTravailActions.cs`). Un clic fait produire
  la planche par la route, et la colonne du document (la visionneuse de la page) montre le PDF ;
- **les étiquettes des déclarations d'un jour** — RETIQ1 est au menu RCS, « Administration du RCS » (`ADMI_RCS`) ; la V3 en fait un
  **écran neuf fait main**, « Étiquettes des déclarations » (`PROC_RETIQ1`, menu « Dossiers RCS » ; `Pont\EcranEtiquettes.cs`,
  `web\src\ecrans\EcranEtiquettes.tsx`) : le jour des formalités (pré-rempli du jour), « Éditer les étiquettes », la planche dans
  `VisionneuseDocument` (`web\src\plan\Visionneuse.tsx`, sans rotation : rien ne garde la planche). Mode/Message de l'écran : le droit lu
  au serveur ; sonde du parcours complet `tests\ParcoursCompletCheck\Sondes\Etiquettes.cs`.
- **Sans le droit** (JREG ou RETIQ1, lu au serveur par `RoutesDroits.Verifier` à l'ouverture, ou refusé au clic par la route, 403) : le
  bouton est **grisé, le motif du serveur en infobulle** (« Vous n'êtes pas autorisé à exécuter le processus 'JREG'. ») ; son clic dit ce
  motif sans rien demander au serveur. La route serveur n'est pas modifiée.

| Critère (à recaler) | Ce qui est fait | Contrôle du banc |
| --- | --- | --- |
| CA01 (clé) | une étiquette par partie à mode de présentation, dans l'ordre des parties, plusieurs instances dans l'ordre demandé | 3 contrôles |
| CA02 | une étiquette par inscription RCS du jour (chrono, date, type, dénomination, gestion, SIREN), par chrono, pas celles de la veille | 2 contrôles |
| CA03 | la planche : deux étiquettes par ligne, 25 étiquettes sur 2 pages, aucune perdue | 2 contrôles |
| CA04 | `JREG` / `RETIQ1` exigés ; rien à étiqueter « Aucun élément trouvé » (message de RIG v2) ; nature inconnue 400, jour ou instance manquants 422 ; aucune édition écrite | 4 contrôles |
| CA05 (clé, lot 37) | depuis la page d'une instance, « Étiquettes des parties » (barre « Écrire », après les courriers) appelle la route et la colonne du document montre le PDF, une étiquette par partie ; rien d'écrit | 1 contrôle de banc (vraie session du plan de travail), 1 test vitest |
| CA06 (lot 37) | sans JREG, le bouton est grisé avec le motif du serveur avant tout clic, et le clic le dit sans appeler la route ; refusé au clic (403), le motif du serveur est affiché et grise le bouton | 2 contrôles de banc, 1 test vitest |
| CA07 (lot 37) | l'écran « Étiquettes des déclarations » du menu édite par le pont la planche du jour choisi ; jour vide « Aucun élément trouvé » ; sans RETIQ1, bouton grisé avec le motif du serveur, refus 403 rendu tel quel ; rien d'écrit | 2 contrôles de banc, 3 tests vitest |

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
  « Grenoble, 20/12/2026 »), en clair et en sombre : [`lot23-03-barre-ecrire-ouverte-clair.png`](captures/lot23-03-barre-ecrire-ouverte-clair.png),
  [`lot23-04-apercu-pdf-clair.png`](captures/lot23-04-apercu-pdf-clair.png), [`lot23-06-barre-ecrire-ouverte-sombre.png`](captures/lot23-06-barre-ecrire-ouverte-sombre.png),
  [`lot23-07-apercu-pdf-sombre.png`](captures/lot23-07-apercu-pdf-sombre.png) (copiées de `%TEMP%\lot23-captures\` au lot 27).
- **Base de dev remise en état** : les deux éditions écrites par les captures (4454829, 4454830) et leurs quatre documents GED retirés ; les
  préférences de l'agent de test remises à l'identique (thème, onglets). Les quatre lignes du journal des gestes (31444 à 31447) restent : le
  journal ne s'efface pas, par conception (`Base\migrations\SOC-016_gestes.sql:73-80`, SOC-016 CA04).

### Lot 37 (22/12/2026, copie partie d'origin f37f556b, `main` c6363c35 puis 864a43bc réunis)

- `.\compiler.ps1` : **code 0** (application, serveur, écrans React), après la réunion de `main` 864a43bc.
- `.\tests.ps1 TransverseCourriers` : **56 contrôles, 0 échec, code 0** (51 avant le lot) : `TRA-014 CA05` (contrôle clé : la vraie session du
  plan de travail ouvre l'instance 2025R09001 ; « Étiquettes des parties », dernière action de « Écrire », touche E ; un clic = un appel à la
  route ; PDF affiché : « Rôle n° 2025R09001 », « La SAS BANC DEMANDE », « Monsieur Jean DUPONT », « Postulant : Maître Paul POSTULANT », pas la
  partie sans mode de présentation ; « 2 étiquettes sur 1 page(s) pour l'instance 2025R09001 » ; ni édition ni ligne au journal des gestes),
  `TRA-014 CA06` ×2 (sans JREG : `Refus` = « Vous n'êtes pas autorisé à exécuter le processus 'JREG'. », clic sans appel ; JREG retiré entre
  l'ouverture et le clic : 403, motif affiché, bouton grisé), `TRA-014 CA07` ×2 (le pont de l'écran : jour du jour proposé, planche du
  14/12/2026 = 2 étiquettes avec gestion et SIREN, entrée du menu « Dossiers RCS » ; jour vide « Aucun élément trouvé » ; sans RETIQ1 refus
  et 403 au motif du serveur ; rien d'écrit). `TRA-013 CA01` dit désormais « puis ses seules étiquettes » (la barre d'une instance).
- **Contre-épreuves rouges** : l'ancienne barre rebranchée dans `Pont\PlanTravailActions.cs` (courriers seuls) → **code 1, 2 échecs**
  (`TRA-013 CA01`, puis « Action « etiquettesInstance » indisponible sur l'affaire 2025R09001. » au clic de CA05) ; le refus jamais retenu par
  la session → **code 1, 2 échecs** (`TRA-014 CA06` ×2 : bouton actif, 1 appel à la route). Fichier remis à l'identique (`cmp`), banc revenu vert.
- **Vitest** : `web\src\plan\ActionsDossier.test.tsx` (« TRA-014 CA05 », « TRA-014 CA06 » : grisé, infobulle = motif, clic remonté ; jumeau
  actif) et `web\src\ecrans\EcranEtiquettes.test.tsx` (trois « TRA-014 CA07 » : jour envoyé au pont, planche dans la visionneuse sans
  rotation ; grisé sans appel ; 403 au clic qui grise, jour vide). Suite complète : **176 fichiers, 2 324 tests, code 0**. Contre-épreuve :
  sans le marquage du refus dans `ActionsDossier.tsx` → **1 échec** (« TRA-014 CA06 »), fichier remis à l'identique.
- Bancs voisins **verts, code 0**, sur l'état réuni : `MenuGestesCheck` (`PROC_RETIQ1` déclaré sans fiche RIG v2), `PlanTravailCheck`,
  `NomMetierCheck`, `PaletteCheck`, `SaisieCheck`, `SimuEdiCheck` (qui compilent `Pont\CatalogueEcrans.cs` seul), `DossierReelCheck`,
  `EcransGeneresCheck` ; icône du menu (`web\src\accueil\IconeMenu.tsx`, exigée par `IconeMenu.test.tsx`).
- **Rouges hors lot**, rejoués sans ce lot : `ParcoursCompletCheck` (code 2) — `EcransGeneresBaseCheck` n'y garde pas ses bases : « Invalid
  object name 'rcs.ParametreNatureDiligence' », table retirée par RCS-002 et encore lue par `Serveur\Socle\EcransGeneres\OrdonnancesPresidentV2.cs:98`
  dans `main` (décision du lot 32) : **la sonde de `PROC_RETIQ1` n'a pas pu être mesurée** ; `CouvertureV2Check` (code 1, 3 échecs identiques
  avec et sans ce lot : codes et maquettes des sources de RIG v2 du poste absents de l'inventaire). Les lignes JREG et RETIQ1 de
  `couverture-v2\ecrans.md` passent d'« absent » à « partiel ».
- **Captures sur bureau caché** (`verifier-copie.ps1 -Theme clair|sombre`, `RIGV3_ETAT` copié). Le SQL de dev partagé était saturé (le
  complément de mon jeu de copie attendait 338 Mo de mémoire et bloquait la file d'un autre travail : arrêté, lui seul) ; captures prises sur
  un **SQL privé** (décision du lot 33 : même image, port 14337, conteneur supprimé après), jeu de dev recopié de RIG_DEV en lecture seule.
  Agent arthur.lepley (JREG, RETIQ1) : la barre « Écrire » de l'instance 2025R00406 ouverte, puis sa planche (« 9 étiquettes sur 1 page(s) »,
  « PM La SAS GCA POMPAGE — Demandeur — Représenté(e) par — Postulant : ME DETROYAT Sophie… ») ; l'écran des déclarations, planche du
  18/06/2026 (2 étiquettes : chrono, « Modification », ACSTRADUCTION, « Gestion 2016B00248 — RCS 802 383 026 » ; le jeu est une copie
  réduite). Agent WEB (sans JREG) : l'action grisée et le refus dit au clic.
  [`lot37-01-barre-etiquettes-clair.png`](captures/lot37-01-barre-etiquettes-clair.png),
  [`lot37-02-planche-instance-clair.png`](captures/lot37-02-planche-instance-clair.png),
  [`lot37-03-declarations-clair.png`](captures/lot37-03-declarations-clair.png),
  [`lot37-04-barre-etiquettes-sombre.png`](captures/lot37-04-barre-etiquettes-sombre.png),
  [`lot37-05-planche-instance-sombre.png`](captures/lot37-05-planche-instance-sombre.png),
  [`lot37-06-declarations-sombre.png`](captures/lot37-06-declarations-sombre.png),
  [`lot37-07-sans-jreg-grise-clair.png`](captures/lot37-07-sans-jreg-grise-clair.png). Une planche ne s'écrit nulle part : rien à remettre en état.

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
| ~~L'édition d'un courrier est posée sans la demande du processus~~ — **levé au lot 24** | le courrier est posé sur sa demande `COURRIER` close, rattachée au dossier (CA08) |
| Courrier d'une instance ou d'une procédure collective : sa demande `COURRIER` est rattachée à l'affaire de l'entité, son numéro en indicatif (lot 24) | RIG v2 écrit ce courrier dans la demande du processus judiciaire ouvert (MJUD, CJUD… : l'étape « Courrier Divers (Dont Réclamation) ») ; la barre de la V3 n'en ouvre aucun. À valider : garder `COURRIER`, ou un code du judiciaire |
| Le canal est un choix unique : par courriel, l'édition n'est pas imprimée (lot 24) | le tableau d'édition lot 2 de RIG v2 a des cases indépendantes (impression, courriel, coffre) ; la barre propose l'un **ou** l'autre, pour qu'un courriel ne parte pas aussi en impression. LRAR, LR et le mode premium de `PROC_COURRIER` (`OPE_ENVOI`) ne sont pas dans la barre : la lettre recommandée se fait par l'écran du lot 8 |
| Barre « Écrire » d'un dossier RCS : la société, à l'adresse de sa page, proposée dans la fenêtre « Écrire » (modifiable) | RIG v2 propose l'entreprise (adresse de la fiche, `ENTRP_ID_ADRBS`) ou le représentant légal (`OPE_DESTINATAIRE`) ; la V3 prend l'établissement référent (lot 18). Le représentant légal n'est pas proposé |
| Barre « Écrire » d'une instance : le destinataire se saisit (désignation, adresse) dans la fenêtre « Écrire » (lot 24) | RIG v2 le choisit dans la liste de l'instance (INS_ALL : parties, postulants, plaidants) ou « Autre destinataire » saisi ; la V3 n'offre que la saisie libre (l'« Autre destinataire »), la liste de l'instance n'est lue que dans un geste (`EditionsEvenementV2.ListeAsync`) |
| Page d'une affaire judiciaire du greffe : ses seuls courriers dans la barre | ses écrans (dépôts, rôle, audiences…) ne s'ouvrent pas encore pour elle (plan-000b8029, lot 6) ; ses courriers, eux, passent par le serveur |
| Étiquettes : état Crystal ou maquette lot 1 HTML dans RIG v2, planche Word de la V3 | la V3 n'a ni Crystal ni moteur lot 1. La mise en page est celle de la V3 (deux colonnes), pas celle de l'étiquette d'origine |
| ETIQ1 : options « actions RCS » et « séquence W » non reprises | toutes les inscriptions du jour sont étiquetées |
| Dossiers repris : instance, procédure collective, dossier RCS | prévention et mesure : pas d'extracteur de leurs données dans la V3, la route rend 400 en le disant |
| Lot 1 de `PROC_COURRIER` (courrier vide, retour DCA INPI, NPAI) | maquettes HTML lot 1 (`RIG_LOT_UN`) : pas produites par la V3 |
| Code-barre `{# … #}` des maquettes | non posé par le moteur du lot 1 (écart nommé dans `editions-moteur.md`) : il reste en texte |
| JREG : l'écran des « éditions en masse » de RIG v2 (choix de plusieurs instances, registres du judiciaire) | la V3 donne les étiquettes d'**une** instance depuis sa page (lot 37) ; la route accepte jusqu'à `InstancesAuPlus` instances, aucun écran ne les choisit en masse ; les registres ne sont pas repris |
| RETIQ1 : le jour proposé est celui du poste | RIG v2 pré-remplit la date de travail du processus (`ULT_0CCETIQ.cls`, `FonctionMoteur.DateTravail`) ; RETIQ1 n'a pas de code de date de travail dans RIG_DEV (`PROCF_CODE_DATE_TRAVAIL` NULL, lu le 22/12/2026) : la règle exacte de `FonctionsDates.RecuperationDate` reste à valider |
| « Étiquettes des déclarations » au menu « Dossiers RCS » | RIG v2 la range sous « Administration du RCS » ; la V3 n'a pas cette opération, et « Formalités » a ses huit écrans (`MenuGestesCheck`) |
| La date du courrier et de la planche est l'heure du greffe (`HorlogeGreffe.MaintenantAsync` : `TimeProvider` du serveur lu au fuseau de sa fiche du catalogue ; SED-015 CA05, lot 35), plus `DateTime.Now` du serveur | un greffe sans fuseau au catalogue est refusé (409, `HorlogeGreffe.SansHeure`) ; preuve : `TransverseCourriersCheck` « SED-015 CA05 » (Mayotte, horloge à 21:30 UTC : demande COURRIER et édition datées du lendemain 00:30 ; rouge si la route relit `DateTime.Now`) |

## Ce qui reste

- **Proposer la liste de l'affaire** dans la fenêtre « Écrire » d'une instance ou d'une PC (parties, postulants, mandataires, comme RIG v2) :
  le destinataire s'y saisit aujourd'hui librement (lot 24). Le représentant légal d'un dossier RCS de même.
- **Rouvrir la fenêtre sur un refus** : un courrier refusé par le serveur le dit dans la colonne du document ; un nouveau clic rouvre la
  saisie telle qu'elle était (lot 24), mais la fenêtre ne reste pas ouverte d'elle-même.
- **Mesurer la sonde de `PROC_RETIQ1` au parcours complet** (`tests\ParcoursCompletCheck\Sondes\Etiquettes.cs`) dès que
  `EcransGeneresBaseCheck` garde ses bases (`OrdonnancesPresidentV2.cs:98` lit encore `rcs.ParametreNatureDiligence`).
- **Les autres actions de la page d'une affaire judiciaire du greffe** : décision du plan-000b8029 (aucune aujourd'hui, hors ses courriers).
- Ce qui ne se fait pas depuis ce poste : la mesure `avancement_carnet.py` (carnet absent).
