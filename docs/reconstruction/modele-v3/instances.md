# Les instances, ceux qui y siègent et leurs codes

Lot 21 du plan-ed72ac5b (30/12/2026). Une affaire portée devant le tribunal, la formation qui la juge et leurs codes sont dans le schéma
`pcol`. Le lot 31 y ajoute ce qui se passe dans l'instance (§ 6) ; ce qui reste en `v2` est au § 5.

## 1. Ce qui est en place

| Pièce | Fichier |
|---|---|
| Migrations : 9 tables | `Base/migrations/PCOL-008_codes-des-instances.sql`, `PCOL-009_instances.sql`, `RCS-019_intervenants-des-relances.sql` |
| Règles d'import et de contrôle | `Serveur/Import/ReglesInstances.cs` ; `ReglesDiligencesRcs.cs` pour les intervenants : chaque colonne V2, sa colonne V3, ou la raison de son abandon |
| Une colonne nommée par morceaux | `Import.Instances.ColonneV3("INSTN_" + nom)` : une colonne non reprise lève une erreur, au lieu d'être lue vide |
| Les jeux d'essai | `tests/Communs/LiensDuJeu.Procedures.cs` : un jeu écrit et relit ces tables sous leurs noms de RIG v2, dans `jeu.<table V3>V2` |

| Table de RIG v2 | Table V3 |
|---|---|
| `INSTANCE` | `pcol.Instance` |
| `COMPOSITION`, `SIEGER` | `pcol.Composition`, `pcol.Siege` |
| `CODE_AFFAIRE`, `NATURE_AFFAIRE` | `pcol.TypeAffaire`, `pcol.NatureAffaire` |
| `TYPE_DECISION`, `CODE_PLUMITIF`, `TYPE_CLASSEMENT` | `pcol.TypeDecision`, `pcol.TypePlumitif`, `pcol.TypeClassement` |
| `INTERVENANT`, `AUTEUR` | `rcs.IntervenantRelance` |
| `TITRE_SIEGEANT` | liste fermée : un CHECK de `pcol.Siege` (président, juge) |

Clés étrangères posées sur les liens qui attendaient ces tables : `pcol.AppelAffaire` (instance, composition, classement, plumitif),
`pcol.Evenement`, `rcs.Relance`, `rcs.Action` et `rcs.DemandeObjet` (instance), `pcol.EffetEtat` et `rcs.SaisineJuge` (type de décision),
`rcs.Relance` (auteur, intervenant).

## 2. Ce que RIG_DEV contient (lecture seule, 30/12/2026)

- 495 005 instances, toutes d'une affaire ; aucun lien vers une ligne absente. Deux numéros de rôle servent deux fois : pas d'unicité.
- 9 456 compositions, dont 1 666 avec un parquetier ; 25 836 sièges.
- 227 types d'affaire, 530 natures, 389 types de décision, 327 codes de plumitif, 34 classements, 6 intervenants (dont les 3 auteurs).
- Codes portés et absents de leur liste : un plumitif d'appel (`01-01-2026`) et le classement `N` d'un type d'affaire. Ils entrent inactifs.
- 12 jonctions et 3 enrôlements portent une heure, que rien ne lit : ce sont des jours.

## 3. Décisions

1. **L'instance, la composition et le siège gardent leur numéro de RIG v2** : les parties, les décisions et les mesures, encore en `v2`, les visent par lui.
2. **Le parquetier d'une composition est un magistrat** (`pcol.Magistrat`), comme les juges. Son numéro de RIG v2 se relit par `pcol.Parquetier.Numero`.
3. **Le timbre et l'aide juridictionnelle sont gardés** (`EstTimbreAideJuridictionnelle`, `EstExonereeTimbre`, `EstTimbreDematerialise`,
   `DateSaisieAideJuridictionnelle`), avec `RubriqueCng` et `CodeIso` du type de décision : aucun écran ne les lit, les requêtes de l'observatoire que le greffe a enregistrées les nomment.
4. **Le libellé exhaustif d'un type de décision est gardé** : 40 des 389 codes en ont un différent du libellé développé, et les lettres de notification l'impriment.
5. **Non repris de l'instance** : l'état de saisie et de transmission, la reprise des tribunaux de grande instance, le rang, la cause, le type et
   les dépens d'une jonction (l'instance principale et la date la disent), le jour du timbre et l'avis du ministère public. Aucun écran ne les lit.
6. **« Envoyée à l'interconnexion des juridictions »** (`EstEnvoyeeExperian`, `EnvoyeeExperianLe`) reste sur l'instance. Celle des listes de codes est dans `edi.EnvoiListe`.
7. **Une seule liste d'intervenants de relance**, visée deux fois par la relance : `AUTEUR` répétait trois codes d'`INTERVENANT`.
8. **Le SQL de RIG v2 rangé en donnée** (procès-verbaux de non-dépôt, recherches de surveillances) garde ses noms V2, servis par `ModeleNeuf`.
9. **Une ligne posée à la main dans la base de développement n'est pas reprise** (`procedures.md`, décision 16) : 17 instances, numéros 498465 à 498481.
   Leurs 34 parties et 16 décisions restent en `v2` ; le compteur des instances repart après 498499, donc aucun numéro n'est donné deux fois.
10. **Une instance a toujours son affaire, son type et sa nature ; un appel a toujours son classement.** C'est vrai de toutes les lignes de RIG_DEV : la base l'exige maintenant.
    Un « code affaire absent » n'est donc plus un cas à traiter.

## 4. Ce qui le garde

| Contrôle | Ce qu'il prouve |
|---|---|
| `ImportCheck` | chaque colonne reprise, comparée valeur par valeur à RIG v2, jours compris |
| `LecturesV2Check` | plus aucune lecture des tables de V2 remplacées ; plafond des procédures collectives 398 → 232, puis 202 au lot 31 |
| `ModeleV3Check` | noms, clés étrangères, colonnes que rien ne lit |
| `TemoinsCheck` | les réponses du serveur, dont celles de 16 instances, avant et après |
| `EchangesCheck` (`--judiciaire`, `--interjct`, `--infogreffe`, `--lrar`, `--decisions`), `EditionsCheck` | les flux et les documents comparés à ceux de RIG v2 |

## 5. Ce qui reste en `v2`

| Tables | Lot |
|---|---|
| `DOSSIER_JUDICIAIRE`, `INSTANCE_JUGE`, `QUALIF_JURIDICTION`, `QUALIF_PROCEDURE`, `DEMAT_ORIGINE` | aucun : à attribuer |
| `PREVENTION`, `CREANCE_PC`, `CREANCE_TRANSITOIRE`, `MESURE`, `TYPE_MESURE` | 22, fait le 31/12/2026 : [procedures.md](procedures.md) § 6 |

La clé étrangère vers la décision se pose avec elle, au lot 31.

## 6. Ce qui se passe dans l'instance (lot 31, 31/12/2026)

Règles d'import : `Serveur/Import/ReglesDecisions.cs`.

### 6.1 Les codes, les notes et les réponses

| Table de RIG v2 | Table V3 | Migration |
|---|---|---|
| `QUALIF_PARTIE`, `NAT_AFF_PART`, `SENS_GENERAL`, `CODE_CHEF`, `DELIVRANCE` | `pcol.QualitePartie`, `NatureParticuliere`, `SensDecision`, `TypeChef`, `ModeDelivrance` | `PCOL-010` |
| `TYPE_RECOURS`, `AVANT_DIRE_DROIT`, `CONTRADICTOIRE`, `EXECUTION_PROVISOIRE`, `CODE_REPONSE` | `pcol.TypeRecours`, `AvantDireDroit`, `Contradictoire`, `ExecutionProvisoire`, `TypeReponse` | `PCOL-010` |
| `RESSORT` | liste fermée : un CHECK, et `ListeDeCodes.Fermees` | `PCOL-010` |
| `NOTE_PROCEDURE`, `REPONSE_DEFENDEUR` | `pcol.Note`, `pcol.ReponseDefendeur` | `PCOL-011` |

1. **Le camp d'une partie se lit à la première lettre de son code** (D, F ou I) : c'est ce que fait l'application. Les trois cases de `QUALIF_PARTIE` ne sont pas reprises.
2. **Les motifs et dispositifs tout prêts de RIG v2 ne sont pas repris** (`CODE_CHEF`, `SENS_GENERAL`) : ils servaient sa rédaction automatique. La V3 rédige par ses modèles.
3. **La case « diffusable » d'une note n'est pas reprise** : jamais cochée, jamais lue.
4. **Une note est d'un jour** : cinq sur 199 597 portent une heure, que rien ne lit.

### 6.2 Les demandes, les décisions et les recours

| Table de RIG v2 | Table V3 | Migration |
|---|---|---|
| `CHEF_DEMANDE`, `CHEF_DECISION` | `pcol.ChefDemande`, `pcol.ChefDecision` | `PCOL-012` |
| `DECISION_JUDICIAIRE` | `pcol.Decision` | `PCOL-012` |
| `ANNOTATION`, `DESTINATAIRE_DIVERS` | `pcol.Annotation`, `pcol.DestinataireDecision` | `PCOL-012` |
| `VOIE_RECOURS` | `pcol.VoieRecours` | `PCOL-012` |

1. **Une décision a une date rendue et une date prévue, et aucune heure** : 446 662 décisions mesurées dans RIG_DEV, 418 707 datées, aucune heure, aucune décision sans instance.
2. **Une décision de 1900 est gardée telle quelle** : ce sont les 3 660 clôtures sans date du changement de logiciel (`ZCLOT`). Les corriger serait inventer une date.
3. **Un code vide devient « rien »** : contradictoire et ressort, 635 décisions chacun.
4. **La monnaie d'un chef n'est pas reprise** : toujours l'euro.
5. **L'archivage, la rédaction par le greffe et la validité d'une décision ne sont pas repris** : écrits par RIG v2, jamais lus, ou la même valeur partout.
6. **La juridiction extérieure d'une décision n'est pas reprise** : vide partout. Celle d'un recours l'est.
7. **La pièce d'une décision reste dans la GED** (`VIDIGED_*`), dont la reprise est un autre lot.
8. **Une annotation garde son heure** : elle range deux annotations du même jour.
9. **Supprimer une décision retire d'abord ce qui ne tient qu'à elle** (`DemandesRcs.SupprimerDecisionsAsync`).

### 6.3 Les parties et leurs avocats

| Table de RIG v2 | Table V3 | Migration |
|---|---|---|
| `PARTIE` | `pcol.Partie`, `pcol.Representation`, et son nom dans `rcs.Identite` | `PCOL-013` |
| `MANDATAIRE` | `pcol.Mandataire`, et son nom dans `rcs.Identite` | `PCOL-013` |
| `REPERTORIE` | `rcs.Repertoire` (`Usage` = « Partie »), et son nom dans `rcs.Identite` | `RCS-221` |

Le code lit trois vues, le nom à côté : `pcol.PartieNommee`, `pcol.AvocatNomme`, `rcs.PartieHabituelle`. Il écrit par `Serveur/Socle/EcransGeneres/Parties.cs` et `PersonnesRcs.cs`. Règles d'import : `Serveur/Import/ReglesParties.cs`.

1. **Une partie garde le nom et l'adresse de sa date** : chacune a sa ligne d'`Identite`, qui ne bouge pas quand l'entreprise change de nom.
2. **Une partie rejoint une personne connue sur un lien écrit, jamais sur une ressemblance** : l'entreprise qu'elle nomme (242 003 parties sur 1 047 825), sinon la partie habituelle dont elle vient (41 949, dont 285 ont les deux). Les 73 127 parties qui déclarent un SIREN sans nommer d'entreprise restent seules.
3. **Les parties d'une entreprise se cherchent par la personne** (`PersonnesRcs.MemePersonne`), pas par un numéro de fiche.
4. **Le non-inscrit et le dossier du registre sont une seule colonne**, `IdDossier` (72 983 et 4 573 parties).
5. **L'avocat est une ligne à part** (`pcol.Representation`) : 285 505 postulants, 7 582 plaidants. L'exemplaire du jugement d'un avocat que la partie n'a pas (89 parties) n'est pas repris.
6. **Le nom de RIG v2 est sa désignation** : `NOM` la répète, sauf une partie et 17 parties habituelles.
7. **Quatre instances portent deux fois le même rang** : le rang n'est donc pas unique.
8. **Ne sont pas repris** : la qualité de l'avocat (142 et 50 parties), la profession et l'organe (2 chacun), le fax et le complément d'un avocat (12 et 19 sur 83 039), qu'aucun écran ne lit ; et ce qui est vide partout.
