# Domaine « procédures collectives et audiences » : premier sous-domaine, les audiences et leurs rôles

Lot 6 du plan-ed72ac5b (21/12/2026). Le domaine « procédures collectives et audiences » de `inventaire.md` compte 157 tables,
831 lectures dans 150 fichiers (relevé de `LecturesV2Check`). Il passe au modèle neuf **par sous-domaines**, tous les lecteurs d'une
table ensemble (méthode de `pilote.md` § 5, décisions de `dossiers-rcs.md` § 2). Ce lot fait **les audiences et leurs rôles** :
7 tables, 88 lectures. Ce qui reste est au § 5, avec les décisions du chef arrivées après la migration (§ 6).

**Ces tables ont été refondues au lot 16 : `rattrapage.md` prime sur les § 1 et 2 ci-dessous.**

## 1. Ce qui est en place

| Pièce | Fichier |
|---|---|
| Migration : 7 tables `pcol.*` | `Base/migrations/PCOL-001_audiences.sql` (après `IMP-001_journal-import`, `REF-001_referentiels`) |
| Règles d'import et de contrôle | `Serveur/Import/ReglesAudiences.cs` (`IReglesImport`, domaine `pcol`), tables ajoutées à `ModeleNeuf.Tables` (`CarteTable.cs`) |
| Contrôle des jours | depuis le lot 15, toutes les dates sont relues avec toutes les valeurs (`ControleValeurs.cs`, `regles.md` § 14) : `TableImport.Jours` et `CarteTable.Jours` n'existent plus ; banc `tests/ImportCheck`, sections C et D |
| Garde d'écriture des écrans | `EcrivainEcran.SchemasEcrits` et `TableEcrite` : `v2`, `rec`, `commun`, `ref`, `rcs`, `pcol` |
| Plafond | `tests/LecturesV2Check/Program.cs` : `["procédures collectives et audiences"] = 743` (était 831) |

Plus aucune des 7 tables n'est lue ni écrite en `v2.` dans `Serveur`, `Pont` et `Metier` : 42 fichiers réécrits (retour, préparation
et mise au point des audiences, compositions, délibérés, convocations, impression légale, rédaction en masse, signature électronique,
publicités en attente, injonctions des DCA et des bénéficiaires, suivi des IP, contestations et contrôle des créances, étapes et
sauvegarde de l'instance, fiche de l'instance, audiences et gestion des audiences, clôture, rédaction, anomalies d'enrôlement, liste
préparatoire XML, flux des étapes judiciaires, minutes d'audience, LRAR, statistiques internes).

| V2 | V3 | lignes (copie RIG_DEV) | lignes (RIG_DEV, 21/12) | Clé, liens |
|---|---|---:|---:|---|
| AUDIENCE_CABINET | pcol.Audience | 1 405 | 27 664 | Id = AUDNC_ID_ADNC ; IdGreffierAssermente → ref.GreffierAssermente |
| APPEL_AFFAIRE | pcol.AppelAffaire | 3 017 | 436 081 | Id = APPAF_ID_APPAF ; IdAudience → Audience |
| AUDIENCE_CABINET_SUPPRIMEE | pcol.AudienceSupprimee | 200 | 207 | Id = AUDNCS_ID_AUDNCS ; IdGreffierAssermente → ref.GreffierAssermente |
| TYPE_AUD_CAB | pcol.TypeAudience | 5 | 5 | Code unique |
| CHAMBRE | pcol.Chambre | 20 | 20 | Code unique |
| CODE_CABINET | pcol.Cabinet | 3 | 3 | Code unique |
| SECTION | pcol.Section | 4 | 4 | Code unique |

Types (`regles.md` § 1) : `varchar` → `nvarchar` de même longueur, `datetime` → `datetime2(3)`, **le jour de l'audience en `date`**
(`DateAudience` ; l'heure est à part, `Heure` « 14:00 », comme en V2), drapeaux `bit NOT NULL` avec défaut nommé, états d'une lettre
bornés par `CHECK (… LIKE N'[0-9A-Z]')`. L'ordre des appels d'une instance reste unique (`UX_AppelAffaire_IdInstance_NumeroOrdre`,
filtré sur l'instance renseignée). Aucun montant `decimal(19,4)` ni numéro légal dans ce sous-domaine.

## 2. Décisions

1. **Le jour exact, contrôlé.** L'import relit chaque ligne : la paire (IdV2, date) de la V3 doit être celle de la V2. Une
   date V2 sans heure se lit « 2023-01-19 », une date qui porte une heure se lit en entier : une heure que le type `date` aurait perdue
   est un écart nommé, pas une troncature muette. Jumeau accepté et deux rouges (un jour décalé, une heure perdue) dans `ImportCheck`.
   Mesuré sur la copie : aucune des 1 405 audiences ni des 200 audiences supprimées n'avait d'heure dans `AUDNC_DATE`.
2. **Le greffier de l'audience est une clé étrangère** vers `ref.GreffierAssermente` (RIG v2 la posait) : la colonne porte l'Id V3,
   traduit à l'import par l'IdV2. Les écrans qui le désignent encore par son identifiant V2 (saisie de l'injonction, décision encore
   en v2) le traduisent dans les deux sens (`InjonctionsIsurv.cs`), la gestion des audiences joint par `Id` (`LectureGestionAudiences.cs`).
3. **Un appel vise toujours son audience** (`FK_AppelAffaire_Audience`, `NOT NULL` comme en V2) : le cas « appel sans audience » de la
   rédaction (`LectureRedaction.AppelSansAudience`, titre de RIG v2) ne peut plus se produire ; le banc de la rédaction l'a perdu.
4. **Les codes sans clé étrangère en V2** (type, chambre, section, cabinet de l'audience) en ont une depuis le lot 16 (`rattrapage.md` § 2).
5. **SQL de RIG v2 écrit dans le code** (statistiques internes, `LecteurStatistiquesInternesExpresso.cs`) : la requête des jugements
   nomme maintenant `pcol.AppelAffaire` et `pcol.Audience` ; la règle qui préfixe « v2. » ne les vise plus.

## 3. Mesures

| Mesure | Résultat |
|---|---|
| Essais sur bases jetables (`rigv3_lot6_essai1`, `rigv3_lot6_essai2`) | 7 tables, 4 654 lignes lues = écrites, 0 rejet, 12 contrôles (7 lignes, 3 liens, 2 jours), **0 écart** |
| Migration PCOL-001 sur la base de dev partagée (`rigv3_rep_RIGDEV_v3_20261201_195429`) | jouée en 90 ms, code 0 |
| Import `RigV3.Import --domaines pcol` sur la base partagée | imp.Import n° 6 : 7 tables, 4 654 lignes, 12 contrôles, **0 écart**, code 0 |
| Contrôle seul `--domaines pcol,rcs,ref --controle-seul` | imp.Import n° 7 : pcol 12, rcs 24, ref 48 contrôles, **0 écart**, code 0 |
| `ModeleV3Check` | vert : pcol (7 tables) contrôlé, 0 écart |
| `LecturesV2Check` | procédures collectives et audiences : 743 lectures (831 au relevé), 0 lecture des 7 tables |

## 4. Même procédure, avant et après

Procédure collective **2023RJ0021** (La SAS GROUPE GO SPORT, liquidation judiciaire après RJ, fiche `P-25511`). Avant = le serveur
partagé du port 5080 (code d'avant le lot, tables `v2`) ; après = le serveur de la copie du lot (port 5102, tables `pcol`), même base
de dev, même application, même agent de test.

**Réponses du serveur, octet pour octet : 17 sur 20 identiques** — les fiches des 8 instances de la procédure et de sa sœur GO SPORT
FRANCE (`PROC_MJUD` 443784, 445136, 447799, 447800, 449209, 480309, 475625, 455035 : leurs appels, dates d'audience, heures, chambres,
classements), la liste des 99 instances « GO SPORT », la fiche de la PC, et les listes des délibérés, compositions, rédaction en masse,
impression légale, signature électronique, publicités en attente, convocations. Les trois autres (retour d'audience, préparation,
mise au point des chambres) ne diffèrent que par **une audience, n° 29437 (18/12/2026 14:00)**, que la base de dev porte en `v2` et
pas l'import : elle n'est pas dans la copie de RIG_DEV — le contrôle des jours de l'import (0 écart) relit les IdV2 de toutes les
audiences de la copie, et 29437 n'y est pas ; c'est la suivante de 29436 (présente, identique des deux côtés), écrite en dev après
la copie du 01/12. Même cas qu'au lot 5 (`dossiers-rcs.md` § 4) : en production, l'import part de la base V2 du greffe.

**Captures** (affaire 2022F01533, instance d'ouverture de la procédure, section « Appels d'affaire » : 4 appels du 19/12/2022 au
19/01/2023) : **0 pixel différent** sous la barre du haut (lignes 172 à 2 303 d'une capture 1 080 × 2 304) ; les seuls écarts sont
dans la barre de Jarvitel et des onglets (lignes 0 à 171).

| Avant (tables `v2`) | Après (tables `pcol`) |
|---|---|
| ![avant](audiences/avant-appels.png) | ![après](audiences/apres-appels.png) |

## 5. Ce qui reste du domaine

150 tables, 88 lues, **743 lectures dans 149 fichiers** (relevé de `LecturesV2Check` du 21/12/2026), à faire par les lots 20 à 22 du
plan (procédures et événements ; instances, parties et décisions ; prévention, créances, mesures et reste). Les plus lues : INSTANCE (79 fichiers), PROCEDURE_COLLECTIVE (65), EVENEMENT_PROCEDURE (52), DECISION_JUDICIAIRE (43),
PARTIE (33), PREVENTION (31), JUGE (29), TYPE_DECISION (28), CODE_EVE_PRO (27), MANDATAIRE_PC (23), CODE_AFFAIRE (22),
ETRE_JUGE_COMM (16), GERER_PC (15), TYPE_CLASSEMENT (14), MESURE (12), MANDATAIRE (11), ETABLISSEMENT_PC (11), COMPOSITION (9),
SIEGER (4)… Liens que ce lot laisse ouverts, sans clé étrangère jusqu'au passage de leur table : `AppelAffaire.IdInstance` (INSTANCE),
`IdComposition` (COMPOSITION), `IdMesure` (MESURE), `Audience.IdJuge` (JUGE), `IdParquetier` (PARQUETIER). Tables du sous-domaine
sans lecteur, laissées en `v2` : ETAT_AUDIENCE (6 lignes), AUDIENCE_CABINET_INVITATION_MAIL (0), SITE_LOCAL_RETOUR_AUDIENCE (0).

Pour les suivants, en plus de `pilote.md` § 5 et `dossiers-rcs.md` § 5 :

- **Deux colonnes de sortie du même nom.** `aa.Id` et `a.Id` dans une même liste : `r["Id"]` lit la première, sans erreur ; dans une
  table dérivée, SQL Server refuse. Quatre cas ici (mise au point, retour d'audience, rédaction en masse, flux judiciaire). Les
  repérer avant les bancs : relever, chaîne par chaîne, les listes `SELECT` qui sortent deux fois le même nom.
- **Les jeux d'essai des écrans RETIRÉS sont joués** (`EcransGeneresBaseCheck`, `Jeux/Retires`) : leurs lignes servent aux autres.
- **Une clé étrangère change l'ordre des jeux** : un jeu qui posait un appel sur l'audience d'un jeu joué après (PROC_MPCS sur
  PROC_RETAUD) ne le peut plus ; l'appel est écrit par le jeu de son audience.
- **La garde d'écriture a deux listes** : `SchemasEcrits` et l'expression `TableEcrite` (`EcrivainEcran.cs`) ; sans la seconde,
  toute insertion dans le schéma neuf rend une erreur 500 (« insertion illisible »).
- **Un nom dans un trou de chaîne interpolée** (`$"{Convert.ToString(r["AUDNC_HEURE"])}"`) échappe à un renommage qui découpe
  les chaînes : la clôture (enrôlement sur saisine d'office) rendait une erreur 500, vue par `ParcoursCompletCheck`. Chercher les noms
  V2 restants dans tout le code hors commentaires, pas seulement dans les chaînes.
- **Une base de simulation d'un banc** (plieuse LRAR, `tests/EditionsCheck/CourrierLrar.cs`) recrée les schémas et ses synonymes
  vers la base de dev : le schéma neuf s'y ajoute.

## 6. Décisions du chef arrivées après la migration (faites au lot 16)

Le 21/12 à 22:43, le chef a demandé, pour ce lot et les suivants : `Id int IDENTITY(1,1)` repris par `SET IDENTITY_INSERT` à l'import
puis compteur recalé (`DBCC CHECKIDENT`), jamais MAX + 1 ; ne pas reprendre une colonne V2 sans lecteur ni valeur, trancher et
écrire celles sans lecteur mais avec valeurs. `PCOL-001` était déjà jouée sur la base de dev partagée (22:43:00) : ces deux
corrections passent par une migration nouvelle (`PCOL-002`, `regles.md` R11), avec le moteur de l'import (identité reprise) et le
relevé des valeurs de chaque colonne sans lecteur sur la copie de RIG_DEV. Rien de cela n'est fait dans ce lot : le plan les porte
(lot 15 : identifiants automatiques à l'import ; lot 16 : rattrapage des audiences au modèle cible). Dans ce fil, le relevé des valeurs
n'était pas faisable : la lecture SQL directe de la copie est refusée au terminal de l'agent (garde « base non déclarée hors production »).

## 7. Bancs

Passés le 21/12/2026 sur la copie du lot (`.\tests.ps1 <Nom>`, code de sortie lu) :

| Banc | Résultat |
|---|---|
| `compiler.ps1` | 0 (application, serveur, écrans React) |
| ModeleV3Check | vert |
| ImportCheck | vert, 39 contrôles (section H neuve : 5) |
| EcransGeneresBaseCheck | vert (540 s) ; rouge avant la garde `TableEcrite` (« insertion illisible dans pcol.AppelAffaire »), vert corrigé |
| EcransMainBaseCheck | vert (124 s) |
| ServeurCheck | vert |
| EditionsCheck | vert (1 342 s) ; rouge d'abord (« Invalid object name 'pcol.AppelAffaire' » : schéma absent de la base de simulation LRAR), vert corrigé |
| LecturesV2Check | procédures collectives et audiences 743 = plafond ; rouge sur deux autres domaines, déjà rouges avant le lot (éditions 365 > 364, documents 83 > 81 : `pilote.md` § 6) |
