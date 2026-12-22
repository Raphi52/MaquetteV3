# Les personnes, leurs noms et leurs adresses

Lot 17 du plan-ed72ac5b, 22/12/2026. Première vraie refonte : on part de la personne, plus de la table de RIG v2.

**Le lot n'est pas fini.** Les adresses et les personnes sont passées au nouveau modèle. Les dossiers, les inscrits, les dirigeants et les
bénéficiaires n'y sont pas encore : ils recopient toujours leur propre nom. Le détail est au § 6.

## 1. Ce qui change, en clair

| Avant (RIG v2) | Maintenant |
|---|---|
| Une société est une fiche. Si elle est saisie deux fois, elle existe deux fois. | **Une personne existe une seule fois.** Ses fiches y sont rattachées. |
| Changer son nom écrase l'ancien. Un acte de 2012 affiche le nom d'aujourd'hui. | **Un nom ne s'efface plus.** Le changement ajoute un nom daté ; ce qui visait l'ancien garde l'ancien. |
| Une adresse sert à plusieurs fiches. La corriger pour l'une la change pour toutes, sans prévenir. | **Une adresse ne se modifie plus.** Déménager, c'est viser une autre adresse. |
| Un type de voie inconnu s'enregistre. | L'écran le refuse et le dit. |

## 2. Le schéma, avant et après

```mermaid
erDiagram
    AVANT_DossierRcs }o--|| AVANT_Entreprise : "sa fiche"
    AVANT_Entreprise }o--o| AVANT_Adresse : "partagée et modifiable"
```

```mermaid
erDiagram
    Personne ||--o{ Identite : "ses noms, un seul courant"
    Identite }o--o| Adresse : "celle de cette époque"
    DossierRcs }o--|| Identite : "le nom courant"
    Dette }o--|| Identite : "le nom du jour de la dette"
```

| Table | Une ligne = | Remplace |
|---|---|---|
| `rcs.Personne` | quelqu'un, une seule fois : personne physique ou société, et son SIREN | — |
| `rcs.Identite` | son nom **et son adresse** à partir d'une date ; jamais modifiée | `rec.Entreprise` (`ENTREPRISE`) |
| `rcs.Adresse` | un lieu ; jamais modifié | `rec.Adresse` (`ADRESSE_BASE`) |

**Un écart avec `modele-cible.md`** : l'adresse est sur l'identité. Le modèle ne la mettait que sur les rôles, or huit lectures cherchent celle d'une
personne sans dossier (le débiteur d'une inscription).

## 3. Quand deux fiches sont-elles la même personne ?

Jamais parce qu'elles se ressemblent. Il faut **le même SIREN valide** (neuf chiffres, clé de contrôle juste) **et le même nom ou la même date de
naissance**. Sinon chacune garde la sienne, et le SIREN écrit reste lisible.

| Compté sur la copie de RIG_DEV | |
|---|---:|
| Fiches entreprise de RIG v2 | 11 565 |
| **Personnes** | **11 551** |
| Fiches réunies à une autre | 14 |
| SIREN écrits sur une fiche mais non attribués, à regarder par le greffe | 15 |
| Adresses reprises | 61 553 |
| Adresses écartées : aucune fiche ne les vise | 83 |

Chaque ligne V2 a une arrivée et une seule, inscrite dans `imp.Correspondance`. L'import relit chaque valeur : **0 écart**, sur deux copies différentes.

Ces nombres viennent d'une copie réduite. Sur RIG_DEV entier, `modele-cible.md` § 3.2 compte 11 261 fiches en trop, dont 4 087 à réunir.

## 4. Trois dossiers réels

Les trois donnent les mêmes réponses qu'avant, octet pour octet, sur leur page et leurs informations.

**2004B01330 — la même société saisie deux fois.**

| Avant | Maintenant |
|---|---|
| Deux fiches (96365, 96366), même nom, même SIREN, deux adresses. Rien ne dit que c'est la même société. | Une personne, deux noms datés, chacun avec son adresse. Le dossier vise le nom courant. |

**2011B00932 — un même SIREN sur deux sociétés aux noms différents.**

| Avant | Maintenant |
|---|---|
| Deux fiches (80708, 145412), même SIREN, deux noms. | **Deux personnes : on ne les réunit pas.** Une seule porte le SIREN. L'autre garde celui qui est écrit, parmi les 15 à regarder. |

**2001B00727 — une adresse partagée.**

| Avant | Maintenant |
|---|---|
| 37 personnes visent la même ligne d'adresse. La corriger pour l'une la change pour les 36 autres. | Elles la visent toujours, mais elle ne se modifie plus : si l'une déménage, les 36 autres ne bougent pas. |

## 5. Le Kbis est le même

Même base, même application ; seul le serveur change. Noms, naissances et domiciles masqués.

| | Avant | Après | Dans la page du Kbis |
|---|---|---|---|
| Un commerçant | ![avant](personnes/avant-kbis-personne-physique.png) | ![après](personnes/apres-kbis-personne-physique.png) | 0 pixel différent |
| Une société | ![avant](personnes/avant-kbis-societe.png) | ![après](personnes/apres-kbis-societe.png) | 0 pixel différent (2 à côté de la page, dans la liste) |

**1 984 réponses du serveur comparées** (banc Temoins) : une seule change, l'ordre de deux noms dans la recherche des réquisitions. Les noms passent en
`nvarchar`, et SQL Server y range autrement les tirets et les apostrophes. Écart inscrit dans `temoins.md`.

## 6. Ce qui reste

| À faire | Tables V2 | Lectures à changer, environ |
|---|---|---:|
| Le dossier, immatriculé ou non | `DOSSIER_RCS` (lu par `rec.DossierRcs`), `NON_INSCRIT`, et leurs listes de codes | 290 |
| Les inscrits | `INSCRIT_PM`, `INSCRIT_PP`, `CAPITAL`, `INSAISISSABILITE`, `SITUATION_MATRIMO` | 140 |
| Les dirigeants | `DIRIGEANT`, `DIRIGEANT_PP`, `DIRIGEANT_PM`, `REPRESENTANT_PM`, `CAS_PARTICULIER_PM`, `FONCTION_DIRIGEANT` | 100 |
| Les bénéficiaires | `BENEFICIAIRE_EFFECTIF`, `BEN_EFFEC_MODAL_CTRL`, leurs historiques, `DIVERGENCE*`, `RBE_DATA` | 45 |

Tant que ce n'est pas fait, un dirigeant garde sa propre copie de nom : « une personne = une ligne » n'est vrai que pour les titulaires de dossier et les
débiteurs. `ENTOURAGE` est au lot 18 dans `modele-cible.tsv`.

**Un point non éprouvé sur des données réelles.** RIG v2 gardait à part des compléments d'adresse (bâtiment, boîte postale) : 1 611 dans RIG_DEV
(`modele-cible.md` § 3.3). L'import les remet dans l'adresse ; s'il y en a plusieurs différents, il s'arrête et le dit. La copie n'a aucun de ces cas.

## 7. Pour les lots suivants

- **Relier une dette ou une procédure à un dossier : par la personne**, avec `PersonnesRcs.MemePersonne`, jamais en comparant les numéros. Après un changement
  de nom, le dossier vise un nouveau numéro et l'égalité perdrait ses anciennes dettes sans erreur. Quinze requêtes étaient dans ce cas ; le jeu
  `PROC_VDOSSIER.sql` le tient (la dette y vise l'ancien nom).
- **Créer ou renommer une personne** : `PersonnesRcs.CreerAsync`, `ChangerAsync`, `ChangerDossierAsync`. Aucun autre endroit n'écrit ces deux tables.
- **Une conversion d'import qui lit une autre table** : `OrigineV2.Jointure`. En sous-requête, le contrôle la recopiait à chaque emploi (342 s).
- **Une liste de codes déjà importée** reçoit seule les codes qu'une table neuve porte et qu'elle n'a pas (`MoteurImport.cs`) : la forme juridique `ADM`,
  portée par 8 fiches, manquait.
- **Pas sur la base de développement partagée** avant que ce code soit dans `main` : l'ancien serveur continue de remplir `rec.*`.

## 8. Bancs

Joués le 22/12/2026 sur l'état livré, sur des bases jetables.

| Banc | Résultat |
|---|---|
| compiler.ps1, ModeleV3Check, ImportCheck (section M ajoutée), LecturesV2Check, ReecritureCheck, ServeurCheck, SansV2Check | verts |
| TemoinsCheck | vert, 1 984 réponses, un écart inscrit |
| EcransGeneresBaseCheck, EcransMainBaseCheck, CommandesWebCheck, EchangesCheck | verts |
| EditionsCheck | 1 467 contrôles verts, 1 rouge : les images de la lettre recommandée 4427122. **Même rouge sur le code d'avant le lot** |
| RecopieFichesCheck | 1 rouge : `CNEND_DEPLACABLE_CHOSES_FONGIBLES` absente de la correspondance. **Même rouge avant le lot** |
| AnalyseDcaCheck, AnalyseDcaFiabiliteCheck, AnalyseDcaStockageCheck, AnalyseDcaJarvitelCheck | **non joués** : ils lisent la base de développement partagée sans tenir compte de `RIGV3_DONNEES_DEV`, et les deux derniers y joueraient ces migrations |

Le plafond de `LecturesV2Check` ne bouge pas (706) : ce lot a remplacé des lectures de `rec.*`, que ce banc ne compte pas. Il baissera avec le § 6.

Quatre dossiers et huit établissements ont été créés à la main dans la base de développement après sa copie. RIG v2 ne les connaît pas, l'import ne les
reprend donc pas : leur nom ou leur adresse ne s'y affichera plus.
