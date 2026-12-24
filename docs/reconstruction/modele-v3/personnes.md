# Les personnes, leurs noms et leurs adresses

Lot 17 du plan-ed72ac5b, 22/12/2026. Première vraie refonte : on part de la personne, plus de la table de RIG v2.

Fini le 23/12/2026 par le lot 26 : les inscrits, les non-inscrits, les dirigeants et les bénéficiaires sont à leur tour des personnes (§ 6). Plus aucun écran
ne lit leurs tables de RIG v2.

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

## 6. Qui est au registre (lot 26, 23/12/2026)

RIG v2 recopiait un nom dans chaque table. Pour lire celui d'un dirigeant, il fallait en ouvrir trois. Maintenant, chaque ligne dit un **rôle** dans un dossier et
vise un **nom**.

```mermaid
erDiagram
    Dossier ||--o| DossierMorale : "une société : sa vie, son capital"
    Dossier ||--o| DossierPhysique : "un commerçant"
    Dossier ||--o{ Dirigeant : "ses fonctions"
    Dirigeant ||--o{ RepresentantPermanent : "si c'est une société"
    Dossier ||--o{ BeneficiaireEffectif : "qui la contrôle"
    BeneficiaireEffectif ||--o{ BeneficiaireEffectifVersion : "ses états passés"
    BeneficiaireEffectif }o--o| Dirigeant : "quand c'est le même"
    Dirigeant }o--|| Identite : "son nom"
    BeneficiaireEffectif }o--|| Identite : "son nom"
    Dossier ||--o{ Divergence : "ce qu'on conteste"
```

| Migration | Ce qu'elle range | Tables de RIG v2 remplacées |
|---|---|---|
| `RCS-006` | l'inscrit et son capital, l'insaisissabilité | `INSCRIT_PM`, `INSCRIT_PP`, `CAPITAL`, `INSAISISSABILITE`, `CODE_DUREE_SOCIETE` |
| `RCS-007` | le non-inscrit : un dossier comme un autre, de genre `NonInscrit` ; le lien `rcs.Action.IdNonInscrit` ; `RCS-128` y ajoute le greffe où il est immatriculé (`rcs.Dossier.CodeGreffe`) | `NON_INSCRIT`, `TYPE_NON_INSCRIT` |
| `RCS-008` | le dirigeant, le représentant d'une société dirigeante, la situation matrimoniale et le conjoint | `DIRIGEANT`, `DIRIGEANT_PP`, `DIRIGEANT_PM`, `REPRESENTANT_PM`, `SITUATION_MATRIMO`, `FONCTION_DIRIGEANT`, `TYPE_COLLEGIAL`, `CODE_REGIME_MAT`, `ENGAGE_STE` |
| `RCS-009` | le bénéficiaire et ce qu'il détient, ses états passés, les divergences, les réponses du registre des bénéficiaires | `BENEFICIAIRE_EFFECTIF`, `BEN_EFFEC_MODAL_CTRL`, leurs `_HISTO`, `DIVERGENCE`, `DIVERGENCE_DETAIL`, `DIVERGENCE_REFERENCE`, `DIVERGENCE_TYPE_MOTIF`, `DIVERGENCE_LIGNE_RAPPORT`, `RBE_DATA` |
| `DOC-001` | les pièces d'une divergence : première source de `doc.Piece`, la table de toutes les pièces | `DIVERGENCE_PJ` |

**Qui est la même personne ?** Toujours la règle du § 3, jamais une ressemblance :

- un **dirigeant personne physique** a sa personne à lui. RIG_DEV en a 328 324 pour 168 757 combinaisons de nom, prénoms et naissance : rien d'écrit ne dit
  lesquels sont la même. Deux homonymes restent deux personnes ;
- une **société dirigeante** rejoint l'entreprise qui porte le même SIREN valide **et** le même nom ;
- un **bénéficiaire** que RIG v2 dit être tel dirigeant (39 291 sur 74 535) est la même personne que lui. Les autres ont la leur.

**La recherche d'entreprises ne les montre pas.** `rcs.Personne.EstEntreprise` vaut 0 pour quelqu'un que le greffe ne connaît que par sa fonction. Il passe à 1 le
jour où une entreprise de même SIREN et de même nom est créée.

**Ce que la mesure sur RIG_DEV entier a tranché** (lecture seule, 23/12/2026) :

| Constat | Décision |
|---|---|
| 27 actions du registre sur 803 visent à la fois un dossier et un non-inscrit | les deux liens restent |
| 171 dirigeants visent une action supprimée | le lien est vide |
| 2 dirigeants ont une ligne physique et une ligne morale | la morale fait foi, comme leur case « personne physique » décochée |
| 313 situations matrimoniales ne sont à personne | écartées |
| 130 dirigeants portent l'ancienne case « engage seul la société », remplacée depuis | écartée |
| 13 589 états passés de bénéficiaires et 13 604 modalités passées, que rien ne relie | le n-ième état va avec la n-ième modalité ; 21 modalités de 17 bénéficiaires sont écartées, on ne sait pas à quel état elles vont |
| 22 points contestés ont plusieurs lignes de rapport | une table `rcs.DivergenceRapport`, pas des colonnes |
| 11 textes de `CAS_PARTICULIER_PM` sur 6 032 lignes, des restes de reprise | archivés |

**Quatre écarts avec `modele-cible.md`** : la situation matrimoniale vise le dossier du commerçant, et un dirigeant vise la sienne (rattachée à un nom, elle serait
restée sur l'ancien au premier changement) ; `rcs.DivergenceRapport` ; `rcs.Personne.EstEntreprise` ; `rcs.Dirigeant.IdPhysiqueV2`, l'ancien numéro que vise encore la
déclaration sociale (`v2.TNS`), à retirer avec elle.

**Ce que l'agent voit de différent.** Sur la fiche, la ligne « Dirigeants » d'une société dirigeante montre toujours son SIREN et son greffe : ceux de sa ligne personne
morale, que le Kbis imprime déjà. RIG v2 ne recopiait ce SIREN qu'une fois sur dix (4 103 sur 35 663), et mettait 751 fois le greffe du dossier à la place du sien.
Et « Personne physique » ne se corrige plus : c'est la nature de la personne. Tout le reste de la fiche est identique (`temoins.md`, lignes « lot 26 »).

Le même dossier (neuf dirigeants, dont trois sociétés, et trois bénéficiaires), sur la même copie de RIG_DEV. Personnes physiques masquées après la comparaison.

| | Avant | Après | Différence |
|---|---|---|---|
| La fiche et le haut du Kbis | ![avant](personnes/avant-fiche-dirigeants.png) | ![après](personnes/apres-fiche-dirigeants.png) | Kbis : 0 pixel. Fiche : les compteurs, deux champs de plus (SIREN, greffe) par société dirigeante |
| La suite du Kbis et les bénéficiaires | ![avant](personnes/avant-kbis-dirigeants.png) | ![après](personnes/apres-kbis-dirigeants.png) | Kbis : l'heure d'impression. Fiche : le même compteur |

**Une saisie faite dans la base de développement ne suit pas.** L'import part de RIG v2 : la divergence n° 8, terminée à la main dans la V3 le 03/12/2026,
est de nouveau à traiter ; les quatre dossiers créés à la main (§ 8) perdent leurs cinq dirigeants et leurs quatre bénéficiaires.

**Un signalement dématérialisé se reconnaît à son origine**, `Signalement`. RIG v2 cherchait son message dans `DIVERGENCE_DEMAT` ; or il n'écrit cette origine qu'en
recevant ce message (`BeDivergenceEdiEntrant.cs:741` et 1056 ; 288 pour 288 dans RIG_DEV). La V3 ne lit donc plus cette table. Le message lui-même va dans
`edi.DepotDemat`, avec les autres dépôts reçus (lot 24).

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
- **Lire un rôle et son nom d'un coup** : les vues `rcs.InscritMoral`, `InscritPhysique`, `NonInscrit`, `DirigeantNomme`, `RepresentantNomme`, `SituationNommee`,
  `BeneficiaireNomme`. Une vue ne s'écrit pas : le rôle s'écrit dans sa table, le nom par `PersonnesRcs`.
- **Chercher un dossier du registre dit `Genre = 'Rcs'`.** `rcs.Dossier` porte aussi les non-inscrits. Un écran nomme un non-inscrit par son numéro de RIG v2 :
  `rcs.Dossier.NumeroNonInscrit`.
- **Nommer quelqu'un par sa seule fonction** : `PersonnesRcs.CreerAsync(…, entreprise: false)`. Un code de civilité, de pays ou de nationalité hors de sa liste est refusé en
  clair (`EtatCivilInconnuAsync`) : la base ne le prendrait pas.
- **Une table V2 fondue dans une autre** (une société et son capital) se déclare par `OrigineV2.Jointes` : ses colonnes et ses lignes sont contrôlées comme les siennes.
- **Un lien vers une table qui arrive plus tard** se pose tout seul au passage suivant de l'import, sans toucher ce qu'un agent a déjà mis.
- **Un jeu d'essai pose une personne et son rôle d'un coup** dans `jeu.InscritMoral`, `jeu.Dirigeant`, `jeu.Beneficiaire`… (`tests/Communs/LiensDuJeu.cs`).
- **Une liste fermée** (`ENGAGE_STE`) n'a pas de table : ses libellés sont dans `ListeDeCodes.Fermees`, ses codes dans un `CHECK`.
- **`doc.Piece` existe** (`DOC-001`, `Serveur/Import/ReglesPieces.cs`), avec une seule source : les pièces d'une divergence. Le lot 9 y ajoute les siennes : une colonne de lien par
  objet, une règle d'import par table de RIG v2, et les deux `CHECK` élargis.
- **Un banc qui copie des lignes de RIG v2 copie ses listes de codes d'abord** : poser une personne ajoute à sa liste le code qui y manque, et la recopie de la liste entière le
  doublerait. S'il crée des raccourcis (synonymes) vers la base V3, il y met aussi les vues ; une colonne calculée (`rcs.Dossier.NumeroNonInscrit`) ne se recopie pas.
- **Pas sur la base de développement partagée** avant que ce code soit dans `main` : l'ancien serveur continue de remplir `rec.*`.

## 8. Bancs

### Inscrits, dirigeants, bénéficiaires (lot 26)

Joués dans la nuit du 23 au 24/12/2026 sur le code réuni avec `main`, sur des bases jetables.

| Banc | Résultat |
|---|---|
| Import de la copie de RIG_DEV | refait en entier (référentiels, registre, audiences, pièces) : 108 tables, 195 404 lignes, 1 647 contrôles, **0 écart**, valeurs comprises |
| Mise à jour d'une base de développement déjà importée (`donnees-dev`) | seule `doc.Piece` y est ajoutée : 200 pièces, 0 écart |
| compiler.ps1, ModeleV3Check, ImportCheck, ReecritureCheck, SansV2Check | verts |
| LecturesV2Check | vert : plus aucune lecture `v2.*` des tables du lot, pièces et messages des divergences compris. Plafond « dossiers RCS » : 537 → **386** |
| TemoinsCheck | vert, 2 076 réponses comparées au `main` d'avant le lot ; écarts voulus inscrits dans `temoins.md` |
| EcransGeneresBaseCheck, EcransMainBaseCheck | verts (14 328 et 769 contrôles) |
| EditionsCheck | vert (2 171 contrôles) |
| EchangesCheck | ses sections jouées une à une, toutes vertes. Quatre ne tournaient plus avec le registre neuf : BODACC, Banque de France, retours BODACC, transmissions Infogreffe |
| Vraies lettres recommandées de RIG_DEV rejouées (`EchangesCheck --lrar-reel`) | 69 lettres, dont 9 d'une divergence : l'accusé rangé dans `doc.Piece` au même rang que dans RIG v2, 0 écart inexpliqué |
| Dix-sept vraies formalités de RIG v2 rejouées (`Outils/Repetition/RejouerFormalite.cs` : B1_C, D1, A1_C, MD1, reprises) | personnes, capital, dirigeants, bénéficiaires et modalités : mêmes lignes que RIG v2, hors le SIREN d'une société dirigeante (§ 6). Le code d'avant le lot rend les mêmes autres écarts, de facture et de casier : ils viennent de la copie d'essai |

Joués le 23/12/2026, avant la dernière réunion : CommandesWebCheck, CompleterCopieCheck, EditionsMoteurCheck, EditionsChronologiqueCheck, EditionsGedCheck, RecopieFichesCheck,
RechercheNationaleCheck, ServeurCheck, AnalyseDcaCheck, AnalyseDcaStockageCheck, ModelesCourriersCheck et les bancs Transverse, tous verts. SocleSupervisionCheck a un rouge qui était
déjà sur `main` avant le lot : un `catch` de `Serveur/Import/MoteurImport.cs`.

### Personnes, noms, adresses (lot 17)

Joués le 22/12/2026 sur l'état livré, sur des bases jetables.

| Banc | Résultat |
|---|---|
| compiler.ps1, ModeleV3Check, ImportCheck (section M ajoutée), LecturesV2Check, ReecritureCheck, ServeurCheck, SansV2Check | verts |
| TemoinsCheck | vert, 1 984 réponses, un écart inscrit |
| EcransGeneresBaseCheck, EcransMainBaseCheck, CommandesWebCheck, EchangesCheck | verts |
| EditionsCheck | 1 467 contrôles verts, 1 rouge : les images de la lettre recommandée 4427122. **Même rouge sur le code d'avant le lot** |
| RecopieFichesCheck | 1 rouge : `CNEND_DEPLACABLE_CHOSES_FONGIBLES` absente de la correspondance. **Même rouge avant le lot** |
| AnalyseDcaCheck, AnalyseDcaFiabiliteCheck, AnalyseDcaStockageCheck, AnalyseDcaJarvitelCheck | **non joués** : ils lisent la base de développement partagée sans tenir compte de `RIGV3_DONNEES_DEV`, et les deux derniers y joueraient ces migrations |

Le plafond de `LecturesV2Check` ne bouge pas (706) : ce lot a remplacé des lectures de `rec.*`, que ce banc ne compte pas. Le lot 26 (§ 6) l'a baissé.

Quatre dossiers et huit établissements ont été créés à la main dans la base de développement après sa copie. RIG v2 ne les connaît pas, l'import ne les
reprend donc pas : leur nom ou leur adresse ne s'y affichera plus.
