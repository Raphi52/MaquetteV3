# Le registre : dossiers, dépôts, exercices, événements, mentions

Lot 18 du plan-ed72ac5b, 22/12/2026. Migration `RCS-005`, import `Serveur/Import/ReglesRegistre.cs`.

**Le registre est entier** depuis le lot 28 : dossiers et passages au registre (§ 1 à 7), établissements (§ 8), casier (§ 9), passages au centre de formalités, notes et registres
scellés (§ 10, lot 27), sûretés (§ 11). Dans « dossiers RCS », il ne reste que le guichet (lots 19 et 29). Les écrans d'un dossier entier, avant et après, sont à juger dans
[`dossier-rcs-a-juger.md`](dossier-rcs-a-juger.md).

## 1. Ce qui change, en clair

| Avant (RIG v2) | Maintenant |
|---|---|
| Le texte d'une mention est dans une autre table que la mention, parmi trois possibles. | **Une mention et son texte : une ligne.** |
| Les chiffres d'un exercice (bilan, chiffre d'affaires, salariés) sont dans une table à part. | **Un exercice et ses chiffres : une ligne.** |
| Un code absent de sa liste s'enregistre : un dépôt peut porter une catégorie qui n'existe pas. | La base le refuse. L'écran « Modifier une diligence » dit en rouge quels états d'action existent. |
| Un dépôt, un acte, une mention peuvent viser une ligne disparue. | Impossible : chaque lien est tenu par la base. |
| L'état d'un envoi à Infogreffe ou à l'INPI est écrit sur le dossier, le dépôt et l'acte. | Il n'y est plus, sauf ce qu'un écran ou un envoi lit encore. Les envois auront leur table (lot 24). |

Rien ne change pour l'agent : mêmes écrans, mêmes valeurs, mêmes numéros.

## 2. Les tables

```mermaid
erDiagram
    Dossier ||--o{ Exercice : "ses comptes, année par année"
    Dossier ||--o{ Mention : "ce que dit le Kbis"
    Dossier |o--o{ Action : "chaque passage au registre"
    Action }o--o| Depot : "ce qui a été déposé"
    Action }o--o| InscriptionRegistre : "le numéro d'inscription"
    Action ||--o{ EvenementRegistre : "ce qui s'est passé"
    Depot ||--o{ ActeDepose : "les pièces"
    Depot }o--o| Exercice : "un dépôt de comptes"
```

| Table | Une ligne = | Remplace | Lignes dans RIG_DEV |
|---|---|---|---:|
| `rcs.Dossier` | un dossier du registre | `rec.DossierRcs` (`DOSSIER_RCS`) | 210 873 |
| `rcs.Action` | un passage au registre | `rec.ActionRegistre` (`ACTION_RCS`) | 1 522 933 |
| `rcs.Depot` | un dépôt, avec son numéro | `DEPOT_RCS` | 1 011 380 |
| `rcs.ActeDepose` | une pièce d'un dépôt | `ACTE_DEPOSE` | 1 923 355 |
| `rcs.Exercice` | un exercice social et ses chiffres | `EXERCICE`, `CHIFFRES_SEUILS` | 648 368 |
| `rcs.InscriptionRegistre` | une inscription numérotée | `INSCRIPTION_RCS` | 571 520 |
| `rcs.EvenementRegistre` | un événement d'un passage | `EVENEMENT_RCS` | 1 587 561 |
| `rcs.Mention` | une mention et son texte | `MENTION_OBSERVATION`, `OBSERVATION_RCS`, `OFFICE_PC`, `OFFICE_AUTRE`, `MENTION_SPECIAL` | 880 644 |

Dix listes de codes ont la forme commune (`regles.md`, R17) : `rcs.TypeRcs`, `MotifImmatriculation`, `TypeActe`, `CategorieDepot`, `TypeExercice`,
`TypeInscriptionRegistre`, `FormePiece`, `NatureActe`, `TypeEvenementRegistre`, `TypeMention`.

Les trois liens que le lot 5 attendait sont posés : une diligence vers son action, une exclusion vers son dossier et vers son exercice.

## 3. Ce que la mesure de RIG_DEV entier a décidé

Lecture seule, 22/12/2026.

| Mesuré | Décidé |
|---|---|
| Aucun lien cassé, aucun code hors liste dans ces tables | Liens obligatoires là où RIG v2 en a toujours un |
| 43 806 actions sans dossier ni non-inscrit ; 27 avec les deux | `IdDossier` reste facultatif ; `IdNonInscrit` est posé par le lot 26 (`personnes.md` § 6) |
| 1 557 lignes de chiffres sans exercice ; 5 partagées par deux exercices | Les premières restent en archive ; chaque exercice garde sa copie des secondes |
| 20 mentions sur 880 644 ont leur texte dans `OFFICE_PC` ou `OFFICE_AUTRE` | Le texte est dans la mention, comme les autres. La fiche le montre avec les observations |
| L'état d'une action vaut 1, 2 ou 3 (1 522 933 lignes) | La base n'accepte que ceux-là |
| « Présentation simplifiée » est toujours remplie (1 011 380 dépôts) | Oui ou non, plus de « ne sait pas » |

## 4. Trois lecteurs que l'inventaire ne voyait pas

`LecturesV2Check` cherche `v2.<TABLE>` dans le code. Il ne voyait pas :

- **la fiche « Informations du dossier »** (523 champs) : elle nomme ses colonnes en donnée. 222 colonnes que `modele-cible.tsv` disait « sans lecteur » y
  sont montrées et corrigées. Elle passe maintenant par la carte de l'import (`ModeleNeuf`) ;
- **`Serveur/Recopie`**, que ce banc écarte exprès. Une de ses classes sert pourtant tous les soirs : l'envoi des dépôts à l'INPI relit chaque acte par
  `ReprisePiecesDepot.LireAsync`. Sans sa conversion, **aucun acte neuf ne serait parti à l'INPI**. Les trois colonnes que l'envoi vérifie sont gardées sur
  l'acte : taille, empreinte, page de garde.

- **les requêtes composées** : dans la console des surveillances, le `FROM v2.EXERCICE` est dans un fichier et sa condition dans un autre. Une fois la
  condition convertie, « Relances » et « Injonctions » des comptes annuels seraient tombées en erreur, et aucun banc ne les jouait. Deux gestes de
  `Jeux/Apres/PROC_SURV.gestes` les tiennent maintenant.

**Le registre chronologique** (écran arrivé de `main` pendant le lot) reconnaît une formalité déjà certifiée par RIG v2 à son lien vers le registre
authentique (`INSRC_ID_RGAUT`), que `modele-cible.tsv` disait sans lecteur. La colonne est donc gardée : `rcs.InscriptionRegistre.IdRegistreAuthentique`. Sans
elle, les 563 955 formalités déjà certifiées de RIG_DEV auraient été proposées une seconde fois.

Pour un lot suivant : chercher les trois avant de déclarer une colonne sans lecteur, et relancer `v2\.<TABLE>` sur tout le code après la conversion.

### Rapprocher, dissocier, corriger une entreprise

Ces gestes sont arrivés de `main` pendant le lot, écrits sur l'ancienne table des entreprises. Ils travaillent maintenant sur les personnes et leurs noms
(`Serveur/Socle/EcransGeneres/PersonnesRcs.cs`). Mêmes refus et mêmes reports que RIG v2, avec trois différences à valider :

- **rapprocher** : les noms de l'entreprise rapprochée deviennent d'anciens noms de la gardée ; son ancien numéro y mène ;
- **corriger** : un nom de plus. Les dossiers prennent le nouveau ; une procédure ou une partie déjà écrite garde celui de sa date (RIG v2 la renommait) ;
- **SIREN** : une seule personne le porte. Quand deux fiches au même SIREN sont rapprochées, la gardée le prend.

## 5. Le contrôle

| Contrôle | Résultat |
|---|---|
| Import, jeu figé des témoins | 387 contrôles, 0 écart |
| Import, copie de développement | 34 tables du registre, 500 contrôles, 0 écart |
| Numéros (gestion, dépôt, inscription, SIREN) | comparés caractère pour caractère par ces contrôles (R9) |
| Réponses du serveur (TemoinsCheck) | 2 038 comparées à celles de `main` (efa8090c). Écarts inscrits un par un dans `temoins.md` : la fiche « Informations », un ordre de liste, et « Rapprocher des entreprises » (les doublons déjà réunis n'y sont plus proposés) |
| Échanges : RIG v2 et V3 jouées sur les mêmes données | BODACC et INPI identiques, octets compris |

Écarts de la fiche « Informations » : quinze champs techniques ont quitté la réponse du serveur, aucun n'était à l'écran ; le texte d'une mention porte le
numéro de la mention, plus celui du texte.

**Face à RIG v2, sur la copie de développement** (modes de `EcransMainBaseCheck`, qui acceptent maintenant `RIGV3_DONNEES_DEV`) :

| Comparé | Résultat |
|---|---|
| La page de 400 dossiers, 6 champs chacun (`dossier-copie`) | aucun écart |
| La fiche « Informations » de 71 dossiers : 1 454 lignes, 22 109 champs (`informations-copie`) | aucun écart |
| L'extrait Kbis de 10 dossiers (`kbis-v2`) | aucun écart |
| Les pièces de 150 dossiers : 118 dépôts d'actes, 280 actes, 28 dépôts de comptes, 103 formalités (`pieces-copie`) | 2 écarts, sur des éditions, **les mêmes avant le lot** |
| Les alertes de l'accueil (`alertes-copie`) et les pages judiciaires (`judiciaire-copie`) | aucun écart |

**Un dossier entier, avant et après.** Même base, même application ; seul le serveur change. 1995B00907 : 27 exercices, 56 mentions, 69 dépôts, 313 pièces.

| | Avant | Après | Points différents sur 2 073 600 |
|---|---|---|---:|
| La page et le Kbis | ![avant](registre/avant-dossier.png) | ![après](registre/apres-dossier.png) | 1 |
| Ses mentions | ![avant](registre/avant-mentions.png) | ![après](registre/apres-mentions.png) | 13 |

Ces points sont sur l'arrondi des cadres, aucun sur un texte. Revu après la réunion avec `main` : même Kbis, mêmes 3 805 champs, mêmes 313 pièces.

**Les bancs**, rejoués après la réunion avec `main` (efa8090c, 22/12/2026) :

| Banc | Résultat |
|---|---|
| ImportCheck, ModeleV3Check, ReecritureCheck, SansV2Check, LecturesV2Check | verts, code 0 |
| EcransGeneresBaseCheck (13 248 contrôles), EcransMainBaseCheck (757), CommandesWebCheck (672), ServeurCheck, GedCheck | verts, code 0 |
| Les sept AnalyseDca\*, EditionsMoteur, EditionsGed, EditionsSuivi, EditionsChronologique, EditionsEnvoi, EditionsExploitation, EditionsImpression | verts, code 0 |
| Les dix Transverse\*, Recopie\*, CompleterCopie, Copie, PlanTravail, NouvelAccueil, MenuGestes, ModelesCourriers, SaisiesGardees | verts, code 0 |
| TemoinsCheck | vert, code 0 : 2 038 réponses, 27 écarts inscrits, aucun inutile |
| EditionsCheck | toutes ses sections vertes (1 352 contrôles), sauf « courrier LRAR » : 77 contrôles verts et un « délai de conversion dépassé », le poste saturé le soir du 22/12. À rejouer au calme |
| ParcoursCompletCheck | rouge : 27 écrans, **ceux de `main` moins deux** (les deux lignes « Commandes web » sont réparées) |
| EchangesCheck | rouge sur trois points, **les mêmes sur `main`** : les annonces d'une créance (RIG v2 du 13/11 pas encore reproduit) et le témoin des retours La Poste, qui ne se compile plus avec ces sources |

`EchangesCheck` a besoin des sources de RIG v2 du 13/11/2026 (`df33255ff`) : `D:\RigApplication` s'arrête en septembre sur ce poste. Les extraire à part
(`git -C D:\RigApplication archive df33255ff Source/Edi Source/Outils`) et les donner par `RIGV2_SOURCES`, **au moment de construire le banc** aussi.
Depuis le 31/12/2026, tous les bancs lisent par défaut la version livrée (`tests/Communs/SourcesV2.cs`) : ce geste ne sert plus.

## 6. Pour les lots suivants

- **Un jeu d'essai qui pose des lignes du registre** passe par `tests/Communs/LiensDuJeu.cs` : il pose les lignes dans l'ordre qui l'arrange, puis la base vérifie
  tout. Les codes que les gestes de la V3 écrivent y sont ajoutés aux listes.
- **Le SQL de RIG v2 rangé en donnée** (requêtes métier, surveillances) garde ses noms : `ModeleNeuf.AvecTablesCommunes` lui rend les tables neuves.
- **Le témoin de RIG v2 dans les bancs** (`tests/EchangesCheck/OracleV2`, tables `dbo.*`) ne se convertit pas : c'est lui, la référence.
- **Pas sur la base de développement partagée** avant que ce code soit dans `main`. Les bancs AnalyseDca acceptent maintenant `RIGV3_DONNEES_DEV`.
- **Retirées, à reprendre de la V2 par le lot 24** (envois) : `ETAT_VAX`, `ETAT_INFO`, `DATE_MAJ_*` et `DATE_MODIF_FLAG_TRANS` des dépôts et des dossiers,
  `ETAT_TRANSMISSION` des actions, les états INPI du dossier. La V3 les écrivait sans jamais les relire.
- **Lignes saisies à la main dans la base de développement.** RIG v2 ne les connaît pas, l'import ne les reprend pas : 4 dossiers (2026B00891 à 2026B00894),
  25 dépôts, 21 exercices, 267 actions, 7 mentions. Elles restent dans `rec.*` et `v2.*`, mais plus à l'écran.

- **Un code qu'un jeu d'essai pose hors de sa liste** (`rcs` ou `ref`) y entre inactif, par `LiensDuJeu` ; un jeu qui veut son libellé l'écrit.
- **Lectures arrivées avec un autre plan** : `tests/LecturesV2Check/inscrites.tsv`, une ligne par lecture avec son commit. Trois sont marquées « À REPRENDRE » :
  leur domaine est déjà au modèle cible (`ref.Commune`, `soc.Reglage`, et les alertes d'un agent, qui n'ont pas de table neuve).

## 7. Ce qui reste

**Le guichet** : la demande et ce qu'elle concerne sont passées au lot 19 (`guichet.md`), le reste (affaire, arrivée, passages, réclamations, commandes,
saisie en cours, traitements) au lot 29. **Plus aucune lecture** du domaine « dossiers RCS » dans `v2` depuis le 29/12/2026 (259 avant ces deux lots).

**Sans lecteur, et dans aucun lot** : `PASSAGE_CFE_COR` (5 454 lignes, les corrections de liasse que RIG v2 a renvoyées), `DEMEURE_RCS`, `COMPATIBILITE_FJUR_FDIR`.
Aucun écran de la V3 ne les lit. `rcs.Repertoire` (RCS-218) est lue par « Créanciers répertoriés », et depuis le lot 30 par les écrans des procédures collectives pour les intervenants.

**Sept tables étaient rangées dans « dossiers RCS » à tort** ; `inventaire.md` les a remises dans leur domaine : `DEBITEUR_AUTRE`, `AUTRE_CHIFFRE` et `CODE_CHIFFRE` aux procédures collectives ;
`BRIS_NOTIF`, `DEBITEUR_TRANSCOD_NUMDEB`, `CODE_MOTIF_INPI` et `DIVERGENCE_DEMAT` aux éditions et échanges.

## 8. Les établissements et ce qui s'y exerce

Lot 27 du plan-ed72ac5b, 24/12/2026. Migration `RCS-010`, import `Serveur/Import/ReglesEtablissements.cs`.

| Avant (RIG v2) | Maintenant |
|---|---|
| Un établissement pointe son activité, sa mutation, sa location-gérance. 252 854 activités sur 449 248 ne disent pas à quel dossier elles sont. | **Le lien va dans l'autre sens** : chaque ligne dit son dossier et son établissement. |
| Une branche d'activité a sa table, avec les mêmes colonnes qu'une activité. | Une activité dit son **niveau** : celle de l'inscrit, celle d'un établissement, ou une branche. |
| Un achat, un apport et une location-gérance sont dans deux tables. | **Une table**, `rcs.OrigineFonds`, et sa nature. |
| Un nom de domaine est sur la société ou sur l'établissement. | Une table, `rcs.NomDomaine`. |
| Qui est lié au dossier (précédent propriétaire, loueur…) a son nom et son état civil recopiés sur sa ligne. | C'est une personne, comme un dirigeant (`personnes.md` § 1). |

| Table | Une ligne = | Remplace | Lignes dans RIG_DEV |
|---|---|---|---:|
| `rcs.Etablissement` | un lieu d'exercice, d'un inscrit ou d'un non-inscrit | `ETABLISSEMENT` | 509 184 |
| `rcs.Activite` | une activité, ou une branche | `ACTIVITE`, `BRANCHE_ACTIVITE` | 451 985 |
| `rcs.Entourage` (son nom : la vue `rcs.EntourageNomme`) | une personne liée au dossier sans le diriger | `ENTOURAGE` | 87 127 |
| `rcs.OrigineFonds` | d'où vient le fonds | `MUTATION_FONDS`, `LOI_1956` | 42 118 |
| `rcs.ImmatriculationExterieure` | la même personne, immatriculée ailleurs | `HORS_RESSORT` | 15 627 |
| `rcs.PatrimoineAffecte` | le patrimoine affecté d'un entrepreneur | `AFFECTATION_PATRIMOINE` | 635 |
| `rcs.NomDomaine` | un nom de domaine déclaré | `NOMDOMAINE_PM`, une colonne d'`ETABLISSEMENT` | 473 |
| `rcs.ConditionExercice` | une autorisation d'exercer | `ACTIVITE_CONDITIONS_EXERCICE` | 9 |

Huit listes ont la forme commune : `rcs.ModeExploitation`, `TypeOrigineFonds`, `RoleEntourage`, `CategorieEtablissement`, `EtatEtablissement`,
`DestinationEtablissement`, `NatureActivite`, `LieuExercice`. Neuf petites listes sont fermées par la base (`ListeDeCodes.Fermees`).

### Lire et écrire

- **L'activité d'un établissement** : `rcs.Activite` par `IdEtablissement`, hors branche. Une au plus, la base le garantit. Celle de l'inscrit : `IdDossier` et
  `Niveau = 'Inscrit'`. Les deux conditions sont écrites une fois : `EtablissementsRcs.DeLEtablissement`, `DeLInscrit`.
- **L'origine de son fonds** : `rcs.OrigineFonds` par `IdEtablissement`, `IdActivite IS NULL` (une branche a la sienne), et la nature.
- **Le non-inscrit d'un établissement** est un dossier : `IdDossier`. Son ancien numéro mène à lui par `rcs.Dossier.NumeroNonInscrit`.
- **Écrire** : l'établissement d'abord, puis son activité (`EtablissementsRcs.AjouterActiviteAsync`).
- **Un établissement recopié** (un siège transféré, une enseigne changée) emporte son activité, l'origine de son fonds et son nom de domaine en lignes à lui, comme RIG v2.

### Ce que la mesure de RIG_DEV entier a décidé

| Mesuré (lecture seule, 24/12/2026) | Décidé |
|---|---|
| 38 485 établissements d'un non-inscrit, 6 de personne | Les premiers visent leur dossier ; les 6 sont écartés, avec leur raison |
| 2 450 activités, 97 mutations et 15 locations ne sont à rien ; 2 788 personnes liées à aucun dossier | Écartées, avec leur raison (`imp.Correspondance`) ; elles restent en archive |
| 2 activités pointées par deux établissements | Chacun a la sienne |
| 46 mutations au prix de -1 | Reprises telles quelles : le Kbis et la fiche les ignorent, comme RIG v2 |
| `BRACT_ID_ACTVT` (l'activité d'une branche) n'est jamais rempli | La branche est l'activité |

### Trois différences à connaître

- **Un code hors liste est refusé en clair.** Un code NAF, une nature d'activité ou un greffe absent de sa liste : la base le refuse, donc l'écran le dit en rouge.
- **Une diligence dont l'action a ouvert ou fermé un établissement, ou inscrit un dirigeant ou un nom de domaine, ne se supprime plus** : RIG v2 laissait la ligne sans son action.
- **Écarts avec `modele-cible.md` § 4.2.** Une condition d'exercice vise son établissement, et la branche seulement si c'est elle : les 9 de RIG_DEV sont dites d'un lieu. Une activité garde
  « permanente », « foraine » et ses codes NAF et APE : la fiche les montre. Le journal d'annonces reste un code en texte jusqu'au lot 24.

### Le contrôle

Rejoué le 24/12/2026 après la réunion avec `main` (c624061b).

| Contrôle | Résultat |
|---|---|
| Import, copie de développement | 37 tables du registre, 756 contrôles, valeurs comprises, 0 rejet, 0 écart |
| ImportCheck, ModeleV3Check, SansV2Check, ReecritureCheck, LecturesV2Check | verts, code 0. Plafond « dossiers RCS » : 386 → 340 |
| EcransGeneresBaseCheck (14 354 contrôles, lot 23 du plan-9ec7f16d réuni), EcransMainBaseCheck (775) | verts, code 0 |
| TemoinsCheck | vert, code 0 : 2 076 réponses comparées. Seule la fiche « Informations du dossier » change : des colonnes qu'elle n'affiche pas, et le numéro de trois branches d'activité (`temoins.md`) |
| Kbis XML d'Infogreffe, face à ceux que RIG v2 a envoyés | 96 sur 100 dossiers tirés au sort, 31 sur 32 non-inscrits, 4 824 sur 4 824 textes : les résultats de `main` |
| Liasses de l'INPI, face à RIG v2 (`EchangesCheck --liasses 8`) | 276 sur 276, 43 types de formalité |
| EditionsCheck, face aux documents de RIG v2 | vert. Joué en deux fois, le poste étant saturé : 1 341 contrôles, puis chaque section restante seule (Kbis 38, inscriptions 148, réclamations 62, commandes 21, réquisitions 23, production 70…). Un délai de conversion dépassé et une pagination de Word n'ont pas reparu au second passage |
| Notifications entre greffes (`EchangesCheck --notifications`) | 39 sur 42 reçues, 15 sur 16 émises : les résultats de `main` |

**Un dossier à cinq établissements, avant et après.** Même base, même application ; seul le serveur change. 2000B01089 : cinq établissements, quatre activités, deux origines de fonds, une
immatriculation hors ressort.

| | Avant | Après | Points différents sur 2 073 600 |
|---|---|---|---:|
| Le Kbis, les activités et les établissements | ![avant](registre/avant-etablissements.png) | ![après](registre/apres-etablissements.png) | 109 : l'heure d'impression |
| L'activité, l'origine du fonds, l'immatriculation hors ressort | ![avant](registre/avant-fonds.png) | ![après](registre/apres-fonds.png) | 1 : l'arrondi d'un cadre |

**Pas rejoués** : les trois outils qui refont une vraie formalité de RIG v2 (`Outils/Repetition/RejouerModification.cs`, `RejouerRadiation.cs`, `RejouerGuichet.cs`). Ils sont convertis et se compilent.

**La base figée des témoins** date d'avant ce lot, et une immatriculation extérieure y cite une adresse que la copie n'avait pas suivie. `Outils/Temoins/JeuFige.cs` la complète à chaque
passage : rien à refaire sur les postes.

## 9. Les demandes au casier judiciaire et les interdictions de gérer

Lot 27 du plan-ed72ac5b, 24/12/2026. Migration `RCS-011`, import `Serveur/Import/ReglesCasier.cs`, écriture `Serveur/Socle/EcransGeneres/CasiersRcs.cs`.

RIG v2 recopie l'état civil d'un dirigeant sur chaque demande. Ici, la demande vise **l'identité envoyée**, qui ne change jamais. Corriger une demande lui donne une identité neuve, sur la
même personne : l'ancien état civil reste lisible.

| Table (son nom : la vue `…Nommee`) | Une ligne = | Remplace | Lignes dans RIG_DEV |
|---|---|---|---:|
| `rcs.DemandeCasier` | une demande au casier judiciaire national | `CASIER_JUDICIAIRE` | 173 812 |
| `rcs.InterdictionGerer` | un jugement déclaré au fichier national des interdits de gérer (FNIG) | `CASIER_JUDICIAIRE_FNIG` | 583 |
| `rcs.InterdictionEntreprise` | une entreprise que ce jugement vise | `CASIER_JUDICIAIRE_FNIG_ENTREPRISE` | 406 |
| `rcs.MotifRejetCasier` | un motif de rejet | `CODE_REJET` | 39 |

`ETAT_CJN` est une liste fermée (`ListeDeCodes.Fermees`, un CHECK).

### Lire et écrire

- **Lire** : `rcs.DemandeCasierNommee`. Une demande vient d'une formalité (`IdAction`) ou d'un évènement de procédure (`IdEvenement`), jamais des deux.
- **Écrire** : `CasiersRcs.CreerAsync` et `CorrigerAsync`, jamais la table. Une demande faite pour un dirigeant ou un inscrit connu rejoint sa personne (`DuDirigeantAsync`, `DeLInscritAsync`).
- **Les codes de rejet** restent collés deux à deux (« 3622000000 »), comme le casier national les rend.

### Ce que la mesure de RIG_DEV entier a décidé

| Mesuré (lecture seule, 24/12/2026) | Décidé |
|---|---|
| Rien ne dit de quel dirigeant parle une demande de RIG v2 | Chacune a sa personne : un nom qui se ressemble n'est pas une preuve |
| 427 des 583 interdictions nomment leur demande | C'est la même personne |
| 337 couples action et rang sont en double | Pas de clé métier : le rang ne garantit rien |
| L'adresse, le pays et la nationalité d'une interdiction sont ceux que le FNIG a reçus | Gardés en texte, hors des listes du greffe |
| Le libellé du rejet et le numéro de transmission servent aux retours du casier et à l'édition des rejets | Repris |
| `ETAT_INFO`, naissance « forcée », numéros de lot, dates de communication au juge | Non repris, chacun avec sa raison (`ReglesCasier.cs`) |

**À connaître.** Un évènement de procédure dont la demande de casier a servi à déclarer un interdit de gérer ne se supprime pas : l'écran le dit en rouge. La base de RIG v2 le refusait déjà, par
une clé.

### Le contrôle

**Une demande de casier, avant et après.** Écran « Correction du casier judiciaire », même base, même application ; seul le serveur change. Les noms et les numéros sont masqués.

| | Avant | Après | Points différents, onglets exceptés, sur 1 805 760 |
|---|---|---|---:|
| L'identité envoyée | ![avant](registre/avant-casier-identite.png) | ![après](registre/apres-casier-identite.png) | 63 : une nuance de couleur sur 255 |
| Le registre et l'état de la demande | ![avant](registre/avant-casier-etat.png) | ![après](registre/apres-casier-etat.png) | 63 : une nuance de couleur sur 255 |

La liste (74 points), la naissance (65) et la filiation (63) sont pareilles ; elles ne sont pas montrées, elles ne contiennent que des données personnelles.

**Une correction d'essai n'est pas reprise.** Cette demande avait été corrigée dans RigV3 le 04/12 : registre, commune et arrondissement de naissance. RIG v2 ne l'a jamais reçue. L'import part
de RIG v2, donc l'efface, comme au lot 18. Les trois valeurs ont été reposées à la main avant la capture. Sur la base de développement, 1 demande corrigée et 5 créées à l'essai sont concernées.

## 10. Les passages au centre de formalités, les notes et les registres scellés

Lot 27 du plan-ed72ac5b, 24/12/2026. Migration `RCS-012`, import `Serveur/Import/ReglesPassages.cs`.

| Table | Une ligne = | Remplace | Lignes dans RIG_DEV |
|---|---|---|---:|
| `rcs.PassageCfe` | une liasse reçue, avec son signataire et l'adresse où lui répondre | `PASSAGE_CFE`, `INFO_CFE` | 523 103 |
| `rcs.Note` | une note du greffe sur un dossier, une action **ou** une inscription de sûretés | `NOTE_DOSSIER_RCS`, `NOTE_ACTION_RCS`, `ZONE_NOTE` | 230 549 |
| `rcs.RegistreAuthentique` | un registre chronologique scellé | `REGISTRE_AUTHENTIQUE` | 3 194 |
| `rcs.PieceParDefaut` | une pièce déposée d'office avec un événement | `ABREGE_PIECE_DEFAUT` | 254 |
| `rcs.SaisineJuge` | une saisine du juge commis à la surveillance du registre | `PROCEDURE_JUGE_RCS` | 42 |

Une action et une inscription visaient déjà leur passage et leur registre par leur numéro de RIG v2, qui ne change pas : ce sont maintenant des clés, que la base vérifie.
`ETAT_JUGE_RCS` est une liste fermée (`ListeDeCodes.Fermees`, un CHECK).

### Ce que la mesure de RIG_DEV entier a décidé

| Mesuré (lecture seule, 24/12/2026) | Décidé |
|---|---|
| 251 906 passages n'ont pas de signataire ; 7 762 signataires n'ont pas de passage | Le signataire est facultatif ; les seconds restent en archive : leur liasse n'existe plus |
| Le SIREN de la liasse, le second téléphone, la télécopie et le signataire tiers servent aux liasses de l'INPI | Repris |
| L'état d'un passage vaut « 0 » partout ; un registre a toujours le même type et le même état | Non repris |
| La qualité du signataire est écrite en toutes lettres, et redite par quatre cases | Le texte seul ; 165 lignes n'ont que la case, qu'aucun écran ne lit |
| 2 pièces par défaut sur 254 visent un événement que la liste n'a pas | Écartées : RIG v2 ne les propose jamais |
| 230 549 notes, toutes rattachées | Une note a un seul objet au plus, la base le garantit |

### À connaître

- **Un registre scellé garde ses formalités.** La purge des demandes abandonnées retire l'édition d'un registre, plus le registre lui-même s'il a certifié une formalité. RIG v2 l'effaçait : ses
  formalités auraient été à certifier une seconde fois.
- **La copie de développement** suit maintenant le registre de chaque inscription (`Outils/Repetition/DonneesDev.cs`) : elle n'en avait que 200 sur les 1 081 que ses inscriptions citent.
- **Le centre de formalités et le type de liasse** restent des codes en texte jusqu'au lot 24.

### Le contrôle

Joué le 24 et le 25/12/2026, casier compris, sur le code réuni avec `main` (lots 28, 31, 34, 35 et 36 du plan-9ec7f16d).

| Contrôle | Résultat |
|---|---|
| Import, copie de développement du jour | 0 rejet, 0 écart, valeurs comprises : registre 17 tables et 241 contrôles, casier 47 tables et 892 contrôles |
| `compiler.ps1`, LecturesV2Check, ModeleV3Check, ImportCheck | verts, code 0. Plafonds : « dossiers RCS » 326 → 322, « éditions et échanges » 360 → 350 |
| EcransGeneresBaseCheck (14 594 contrôles), EcransMainBaseCheck (775), CommandesWebCheck (827) | verts, code 0 |
| TemoinsCheck | vert, code 0 : 2 076 réponses comparées ; les changements voulus sont dans `temoins.md` |
| EditionsCheck, face aux documents de RIG v2 | 2 224 sur 2 227. Un état d'endettement (pagination de Word) est redevenu vert au second passage, 148 sur 148. Restent 2 contrôles, **dus à l'écran du poste** : voir dessous |
| EchangesCheck : INPI, guichet, Infogreffe, dématérialisation, notifications | verts, code 0 |

**Les deux contrôles de la lettre recommandée 4427122.** Le logo y mesure 247,15 points au lieu de 246,75. Word arrondit une image au pixel de l'écran de la session Windows ; une connexion à
distance depuis un téléphone (24/12, 23 h 30) l'a laissée à 192 points par pouce, au lieu de 96. Le code d'avant ces sous-groupes donne le même écart ce soir, et le contrôle était vert dans une
autre copie à 22 h 09. Il se rejoue depuis une session à 96 points par pouce.

## 11. Les sûretés

Lot 28 du plan-ed72ac5b, 25/12/2026. Migration `RCS-013`, import `Serveur/Import/ReglesSuretes.cs`, écriture `Serveur/Socle/EcransGeneres/SuretesRcs.cs`.

| Table | Une ligne = | Remplace | Lignes dans RIG_DEV |
|---|---|---|---:|
| `rcs.Surete` | une inscription, **avec** la créance qu'elle garantit et les clauses du warrant | `INSCRIPTION`, `CREANCE_END`, `WARRANT` | 258 707 |
| `rcs.PartieSurete` | qui y est partie : débiteur, créancier (et son domicile élu), société émettrice, autre acteur | `DEBITEUR_END`, `CREANCIER`, `DOMICILE_ELU`, `EMETTRICE`, `ACTEUR_INSCRIPTION` | 265 186 débiteurs |
| `rcs.FormaliteSurete` | un passage au registre : l'inscription, **une mention et son texte**, une radiation | `FORMALITE_ENDETTEMENT`, `MENTION_MARGINALE`, `RADIATION_TOTALE` | 230 891 |
| `rcs.BienGreve`, `rcs.PartsNanties` | un bien donné en garantie ; un lot de parts nanties | `BIEN_CONCERNE`, `PARTS_NANTIES` | |
| `rcs.ActeSurete` | l'acte présenté à l'appui | `ACTE_ENDETTEMENT` | |
| `rcs.CommandeEtatSurete` | un état d'endettement commandé | `COMMANDE_ETAT_ENDETTEMENT` | |
| `rcs.Navire`, `rcs.CoproprieteNavire`, `rcs.ContratAppui` | le bateau grevé, ses copropriétaires, le contrat d'appui | `BATEAU`, `COPROPRIETE_BATEAU`, `CONTRAT_APPUI` | |
| Listes et réglages | `TypeSurete`, `TypeMentionSurete`, `TypeActeSurete`, `CategorieBien`, `TypeBien`, `ReglageSurete`, `ActeParTypeSurete`, `PieceParForme`, `TypeRegistre`, `TypePatrimoine` | dix listes de RIG v2 | |

### Ce qui change pour l'agent

- **Une dette se retrouve par la personne**, plus par le numéro de fiche. Une société qui a deux fiches, ou qui a changé de nom, montre toutes ses dettes : à l'écran, sur l'état d'endettement et
  dans les réquisitions. RIG v2 perdait celles de l'autre fiche.
- **Un code absent de sa liste est refusé en rouge** : forme juridique, monnaie, pays, nationalité, civilité, type de bien, qualité du débiteur d'un warrant. RIG v2 l'enregistrait.
- **Un seul warrant par inscription** : aucune n'en a deux dans RIG_DEV.
- **« À retransmettre »** : corriger une entreprise ne marque plus une de ses inscriptions (`INEDT_ETAT_VAX`), que plus rien ne lisait. Les envois ont leur suivi (`edi.Transmission`, lot 24).

### Lire et écrire

- **Lire un nom** : `rcs.PartieSureteNommee` et `rcs.PartsNantiesNommees`. Relier une dette à un dossier : `PersonnesRcs.MemePersonne`, jamais une égalité de numéros.
- **Écrire** : `SuretesRcs` (une partie, une formalité, son retrait), `PersonnesRcs.AjouterRoleAsync` pour le nom, jamais la table. `rcs.Note.IdSurete` remplace `IdInscription`.
- **Savoir si l'inscription est passée au registre** : `SuretesRcs.PasseInscription`. RIG v2 n'écrivait parfois qu'une formalité pour l'inscription et sa mention du même jour (613).
- **Un jeu d'essai** pose une partie par `jeu.PartieSurete` ; sa colonne `IdEntreprise` dit de quelle entreprise elle est.

### Ce que la mesure de RIG_DEV entier a décidé

| Mesuré (lecture seule, 25/12/2026) | Décidé |
|---|---|
| 193 710 créances, chacune à une seule inscription | Sur la ligne de l'inscription ; les 65 000 autres n'en ont pas, et le disent (`EstLiquide` vide) |
| Une mention et sa formalité vont par deux, une pour une | Une seule ligne ; la mention pas encore passée au registre n'a pas de date de formalité |
| 613 formalités couvrent l'inscription **et** sa mention, 611 le même jour | Une ligne de mention, qui vaut aussi passage de l'inscription |
| 15 159 actes d'avant 2023 ne sont rattachés qu'à la radiation | Gardés tels quels ; retirer la radiation rend l'acte à l'inscription |
| 36 040 domiciles élus n'ont ni texte ni adresse | Non repris : rien à dire |
| L'état d'archivage du bordereau vaut 0 sur 181 921 formalités, 1, 2 ou 6 sur le reste | Repris (`EtatArchivage`) : le rangement des bordereaux reçus, arrivé avec le lot 6 du plan-30d57fd7, le lit |
| `AVOIR_INSCRIPTION` : « cette table n'est plus utilisée » (RIG v2, `Inscription.cs:1662`) | Archivée |
| Le nom du conjoint d'un débiteur (lots reçus), les dates de lot | Non repris : aucun lecteur |
| L'état de transmission à Experian (`INEDT_ETAT_TRANSMISSION`) | Repris dans `rcs.EnvoiExperian` (EDI-228, lot 28 du plan-30d57fd7) : l'envoi du soir le lit ; tout geste d'inscription y pose « à transmettre » (`SuretesRcs.AEnvoyerAsync`) |

### Un défaut de l'import, trouvé par l'état d'endettement

L'état ne disait plus « Renouvelle l'inscription n° … ». **Refaire un import effaçait les liens d'une table vers elle-même** : chaque domaine refait vidait ceux que le précédent venait de poser, après
son contrôle, donc sans un écart au rapport. Corrigé dans `MoteurImport.Ordonner`, tenu par `ImportCheck` (partie I). Un premier import, sans `--refaire`, n'a jamais été touché.

### Trois défauts des bases complétées après coup

Une base de développement reçoit des lignes de RIG v2 après son premier import. L'ordre d'arrivée changeait alors le résultat. Un import neuf n'a jamais été touché.

| Ce qui arrivait après | Avant | Maintenant |
|---|---|---|
| La fiche d'une société déjà connue comme dirigeante | Import refusé : deux personnes pour un SIREN. Les données ajoutées par le lot 27 du plan-9ec7f16d auraient bloqué tous les postes au démarrage suivant (corrigé sur `main` le jour même) | La personne en place devient celle de la fiche, sous le même numéro ; d'un autre nom, elle lui rend le SIREN |
| La formalité d'une mention ou d'une radiation | Deux lignes pour une | La ligne en place prend sa formalité (18 fois sur le dossier 1977B00240) |
| Le capital d'une société | Ignoré, sans un mot : le Kbis n'avait plus sa ligne « Capital social » | La ligne en place est complétée ; une valeur posée par un agent reste |

`LignesEnPlace.AdopterAsync`, `LignesEnPlace.EnAttenteAsync` et `SocietesArrivees` ; `ImportCheck`, parties S et T, rouge sans chacun d'eux.

### Des demandes réelles rejouées contre RIG v2

`RigV3.Repetition rejouer-inscriptions`, tirage au sort depuis 2025, comparaison ligne à ligne de tout ce que RIG v2 avait écrit.

| | Rejouées | Écarts sur les sûretés |
|---|---:|---|
| Radiations | 22 | aucun |
| Renouvellements | 21 | 1 : le greffe du débiteur, choisi par l'agent de RIG v2 et que l'écran de la V3 ne demande pas (déjà vrai avant ce lot) |
| Corrections | 27 | aucun ; 2 hors sûretés : une édition cochée par l'agent, les prénoms du créancier dans l'adresse d'un courrier (déjà vrais avant ce lot) |

Les lots d'inscriptions reçus des partenaires (`INS_M`), mêmes règles, `RigV3.Repetition rejouer-lots`, sur un jeu neuf :

| | Rejoués | Identiques |
|---|---:|---:|
| Inscriptions | 125 | 125 |
| Validations | 45 | 45 |
| Facturations | 6 | 6 |

2 lots n'ont pas été comparés : un agent les a repris dans RIG v2 depuis. L'entreprise que l'agent avait choisie est dans la liste proposée 122 fois sur 122.

Les articles des factures ont été saisis d'après RIG v2 : la copie de développement n'a pas les paramètres communs qui les calculent (`commun.RIG_PARAMETRE`, REC-016). Leur calcul n'est donc pas prouvé
ici ; `EcransGeneresBaseCheck` le couvre.

### Le contrôle

25/12/2026, sur le code réuni avec `main`.

| Contrôle | Résultat |
|---|---|
| `compiler.ps1` | code 0, l'application, le serveur et les écrans |
| Import d'un jeu neuf, et d'un jeu complété après coup | code 0, 0 rejet, 0 écart |
| LecturesV2Check | vert ; « dossiers RCS » : 259 lectures (322 avant), 20 tables, toutes du guichet (lots 19 et 29) |
| ModeleV3Check, SansV2Check, ImportCheck | verts |
| EcransGeneresBaseCheck, EcransMainBaseCheck, CommandesWebCheck | verts |
| EditionsCheck, en entier | vert, 2 643 contrôles : l'état d'endettement est identique à celui de RIG v2, champ par champ et mot à mot |
| Réponses témoins | vert : 2 214 réponses, 12 valeurs changées exprès (le numéro interne d'une mention) |
| EchangesCheck | 756 contrôles sans un échec, puis les parties réelles une par une : reçus, dépôts, inscriptions, notifications, mandataires, divergences, coffre, connecteur, Infogreffe, judiciaire (112) |
| TransverseAccueilCheck, TransverseEntreprisesAgentsCheck | verts |

**Non terminé** : les retours réels de l'INPI, dans EchangesCheck. Le banc y lit la base d'échanges de RIG v2 sur SQL-DEV, plusieurs millions de lignes ; coupé après 40 minutes sans un échec. Cette partie ne lit
aucune table de ce lot.
