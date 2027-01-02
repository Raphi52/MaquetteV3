# Le modèle cible de la base V3

Lot 12 du plan « RIG V3 : modèle de données neuf, import à sens unique, plus rien de la V2 » (`plan-ed72ac5b`, fil chef `conv-3033`), 21/12/2026.
Ce document dit **quelles tables a la base V3 à l'arrivée, et ce qu'est une ligne de chacune**. Il prime sur `pilote.md` pour la forme des
tables. `modele-cible.tsv`, à côté, dit **où va chacune des 863 tables V2** : une ligne par table de `inventaire.md`.

Les lots 4 et 5 ont renommé des tables V2 une pour une. Ici, on part de l'objet métier (une personne, un dossier, une décision), pas de la table V2.

## 1. En bref

| | |
|---|---|
| Tables V2 | 863 dans `inventaire.md` (860 dans la copie de RIG_DEV du 01/12/2026, plus 3 créées le 11/12/2026) |
| **Tables V3 d'arrivée, venues de la V2** | **414** : 271 entités et 143 listes de codes. C'est 48 % des 860 tables V2 |
| Tables V2 sans arrivée (« archive ») | 239 (24 914 423 lignes sur 129 746 885) : elles restent dans la base V2 gardée en lecture seule |
| Tables propres à la V3, sans source V2 | 57 déjà en place (`soc`, `num`, `edi`, `imp`), 1 à créer (`imp.Correspondance`) ; `commun` (17) est hors de ce compte |

| Sort | Tables V2 | Ce que ça veut dire |
|---|---:|---|
| `reprise` | 163 | la table V2 est saine (une ligne = une chose) : même objet en V3, élagué et renommé ; une petite table peut s'y ajouter |
| `fusion` | 205 | ses lignes entrent dans une table V3 qui réunit plusieurs tables V2, ou qui existe déjà (`soc`, `num`) |
| `découpage` | 44 | chaque ligne se répartit entre plusieurs tables V3 (ex. la personne d'un côté, son rôle de l'autre) |
| `codes` | 213 | liste de codes : une table de la forme unique, ou un `CHECK` si la liste est fermée |
| `archive` | 239 | pas importée ; reste dans la base V2 gardée en lecture seule |
| **total** | **863** | |

| Schéma | Entités | Listes de codes | Total |
|---|---:|---:|---:|
| `rcs` (personnes, dossiers, sûretés, guichet) | 72 | 44 | 116 |
| `pcol` (procédures, instances, audiences) | 47 | 46 | 93 |
| `fac` (facturation, comptabilité) | 39 | 5 | 44 |
| `edi` (éditions, échanges) | 63 | 19 | 82 |
| `doc` (documents) | 14 | 3 | 17 |
| `ref` (référentiels) | 10 | 26 | 36 |
| `soc` (socle, déjà en place) | 21 | 0 | 21 |
| `num` (numérotation, déjà en place) | 4 | 0 | 4 |
| `imp` (journal d'import) | 1 | 0 | 1 |
| **total** | **271** | **143** | **414** |

Lire `modele-cible.tsv` : colonnes `TableV2`, `Sort`, `TablesV3` (séparées par `;`, `-` si aucune), `Lot`, `Motif`. Le motif finit par le compte
mesuré des colonnes : « 87 col., 5 vides, 37 sans lecteur » (`ETABLISSEMENT`) = sur 87 colonnes, 5 n'ont aucune valeur dans RIG_DEV et 37 en ont une que le
code V3 ne nomme pas. Le lot indiqué pour une archive est celui qui le constate : rien à importer, plus aucune lecture `v2.` de cette table.

## 2. Les principes

### 2.1 Une personne, ses noms, ses rôles

46 tables V2 portent un prénom, 65 un SIREN, 57 un téléphone ou un courriel. Trois tables les remplacent :

- **`rcs.Personne`** : quelqu'un, une seule fois. Nature (physique ou morale) et SIREN, rien d'autre.
- **`rcs.Identite`** : comment elle s'appelle à partir d'une date (nom, prénoms, dénomination, forme, naissance, nationalité). **Une identité ne se
  modifie jamais** : un changement de nom ajoute une ligne et la déclare courante.
- **Le rôle** (dirigeant, partie, créancier, client, juge…) reste dans la table de son domaine et vise une **identité**, pas une personne. Un acte de 2012
  montre donc toujours le nom de 2012, et un clic remonte à la personne d'aujourd'hui.

**Quand réunir deux lignes V2 en une personne ?** Deux cas seulement :

1. **un lien écrit dans la V2** (`*_ID_RPRTR`, `*_ID_PRTRP`, `BENEF_ID_DRGNT`, `CREND_ID_CRRPR`, `PRTCP_ID_EXPRT`…) ;
2. **le même SIREN valide (neuf chiffres, clé juste) ET une identité qui ne le contredit pas** : même nom ou l'un contenu dans l'autre, ou même date de naissance.

Le SIREN seul ne suffit pas : dans RIG_DEV, le même SIREN est porté par 165 lignes aux 165 noms différents (§ 3.2). Une ligne qui a le SIREN mais pas le
nom garde sa propre personne ; le SIREN tapé reste lisible dans `Identite.SirenDeclare`, et l'import la liste « à regarder ». Le SIREN de `Personne` est
unique : il va à la ligne qui porte un dossier RCS. Jamais de réunion sur nom + prénoms + naissance seuls : 328 324 dirigeants personnes physiques
donnent 168 757 combinaisons, donc beaucoup sont sans doute la même personne, mais c'est au greffe de le dire, pas à l'import.

**Exception : la facture.** `fac.Facture` garde le nom et l'adresse facturés en toutes lettres sur sa ligne : une pièce comptable signée ne dépend
d'aucune autre table. Même règle pour un Kbis délivré (`doc.DocumentFige`) et pour une édition envoyée (`edi.DestinataireEdition`).

### 2.2 Les adresses

`rcs.Adresse` : un lieu, écrit une fois pour toutes. 476 062 adresses V2 sur 843 189 servent à plusieurs lignes, 25 148 à plus de cinquante : en
corriger une change toutes les autres sans prévenir. En V3 une adresse **ne se modifie pas** ; déménager, c'est viser une autre ligne. Les adresses en clair
(clients, payeurs, domiciles élus, fournisseurs) entrent dans la même table. Les 78 746 adresses que rien ne vise ne sont pas importées. Les compléments
restés dans `SOUS_ADRESSE_X` sont remis dans l'adresse (1 611 lignes les perdraient sinon).

### 2.3 Les listes de codes : une seule forme

Une liste V2 a de 2 à 108 colonnes. Mesuré sur 256 listes : libellé d'écran rempli dans 234, libellé simplifié 155, développé 183, abrégé 71 ; genre et
nombre 101 mais lus une fois ; codes d'anciens logiciels (Agora, Gagi, Paris) presque jamais lus. D'où :

| Colonne | Type | Vient de |
|---|---|---|
| `Code` | `nvarchar(n)`, clé primaire | `…_VALEUR` |
| `Libelle` | `nvarchar(200)` | `…_LIBELLE_ECRAN` |
| `LibelleAbrege`, `LibelleEdition`, `LibelleDeveloppe` | `nvarchar`, facultatifs | `…_ABREGE_EDIT`, `…_SIMPLIFIE_EDIT`, `…_DEVELOPPE_EDIT` |
| `Ordre` | `int`, facultatif | `…_NUM_ORDRE` |
| `EstActif` | `bit` | `…_UTILISABLE_SAISIE` |

- **Une table par liste**, toutes créées de la même façon et lues par le même code (`ListeDeCodes.cs`). Une colonne en plus seulement si le code V3 la lit
  (ex. l'événement de procédure et ses réglages).
- **Une liste fermée** (états, qualités connues du code) n'a pas de table : la colonne qui la porte a un `CHECK`, les libellés sont dans le code. Dans le `.tsv`,
  sa cible est la table de cette colonne. Avant de poser le `CHECK`, compter les valeurs hors liste : 118 liens sur 605 en ont (§ 3.6).
- **Les codes des partenaires** (Infogreffe, INPI, BODACC, Banque de France, Experian) quittent les listes : `edi.EquivalenceCode` (partenaire, liste, code du
  greffe, code du partenaire) remplace quatorze tables et les colonnes `…_INFOGREFFE`, `…_INPI`, `…_NFEAI`.

### 2.4 Les tables `_HISTO` et `_SUPPRIMEE`

Quatre choses différentes portaient le même suffixe :

| Ce que c'est | Tables V2 | En V3 |
|---|---|---|
| **Lignes supprimées** mises de côté | `DEPOT_RCS_HISTO`, `ACTE_DEPOSE_HISTO`, `INSCRIPTION_HISTO`, `PROCEDURE_COLLECTIVE_SUPPRIMEE`, `INSTANCE_SUPPRIMEE`, `AUDIENCE_CABINET_SUPPRIMEE`, `PREVENTION_SUPPRIMEE`, `MESURE_SUPPRIMEE`, `DEMANDE_EDITION_SUPPRIMEE`, `VIDIGED_INDEX_SUPPR` | `soc.LigneSupprimee` : la ligne entière en JSON, qui, quand, pourquoi. Mesuré : presque aucune n'existe encore dans sa table (3 dépôts sur 237, 13 actes sur 1 293, 35 éditions sur 8 023) ; celles-là ne sont pas reprises deux fois |
| **États passés** d'une ligne vivante | `BENEFICIAIRE_EFFECTIF_HISTO`, `BEN_EFFEC_MODAL_CTRL_HISTO` | `rcs.BeneficiaireEffectifVersion`, datée |
| **Journaux** (une ligne = un événement) | `PC_ETAT_HISTO`, `DEMANDE_EDITION_HISTO`, `VIDIGED_HISTO`, `DEMAT_RPJC_REN_HISTO` | une table de suivi, sous un nom qui le dit |
| **Ancienne génération** de la même table | `AVISIR_HISTO`, `CFE_LOT_ACTION`, `CFE_LOT_DESTINATAIRE` | la même table V3 que la nouvelle ; `COMPOSITION_HISTO` (arrêtée en 2004) reste en archive |

### 2.5 « L'un ou l'autre, jamais les deux »

Une ligne qui vise une chose parmi plusieurs (une pièce, une note, un événement) porte un lien par chose possible, tous de vraies clés étrangères, et un
`CHECK` : un seul est rempli. Jamais un nom de table rangé en texte à côté d'un numéro (`DSSDM_CODE_SEQUENCEUR = '2J'`, `DCMDS_CODE_ENTITE`) : la base ne peut pas
le contrôler.

### 2.6 Les envois à un partenaire

La V2 note l'état d'un envoi en colonnes, dans des dizaines de tables : 88 colonnes remplies nomment Infogreffe (« INFOG »), 83 l'INPI, 60 Experian, 16
l'état « VAX » (en fait l'envoi du dossier à Infogreffe). `edi.Transmission` les porte toutes : quelle chose, à quel partenaire, dans quel état, envoyée,
acceptée ou rejetée quand et pourquoi. Un partenaire de plus = des lignes, pas des colonnes.

### 2.7 L'import dans ce modèle

- **Identifiant.** Chaque table a son `Id` automatique. Une table qui vient d'une seule table V2 garde les identifiants V2 (décision du chef). Quand
  plusieurs tables V2 entrent dans une seule, la première citée dans le tableau de son domaine garde les siens, les autres en reçoivent de neufs.
- **Où est passée une ligne ?** `imp.Correspondance` (table V2, identifiant V2, table V3, identifiant V3, sort : reprise, réunie, écartée). Avec `IdV2` seul, une
  personne issue de deux lignes V2 n'en montrerait qu'une, et les liens de l'autre seraient perdus.
- **Le compte.** Pour chaque table : lignes lues = reprises + réunies + écartées, chaque écartée avec sa raison.
- **Une colonne non reprise est recontrôlée dans chaque greffe.** Toutes les mesures de ce document viennent d'**un seul greffe** (RIG_DEV). Une colonne
  vide ici peut être pleine ailleurs (`BATEAU`, vide à Grenoble, a toutes les chances de servir dans un greffe côtier : non mesuré). La carte de chaque table liste ses colonnes écartées ; l'import
  s'arrête et les nomme si l'une d'elles porte une valeur que la carte n'a pas prévue.
- **Une clé étrangère vers une table d'un lot suivant** se pose dans ce lot suivant (déjà la règle du lot 5).
- **Une colonne `date` ne garde qu'un jour.** L'import relit chaque date de chaque ligne (`regles.md` § 14, lot 15) : une heure perdue est un écart, sans rien déclarer.

## 3. Mesures

Toutes sur RIG_DEV (`SQL-DEV\DEV`, une base vivante : les comptes bougent de quelques lignes d'un jour à l'autre), le 21/12/2026, `SELECT` seul, lecture sans verrou, comptes seulement (aucun nom sorti). Les requêtes sont en annexe A,
sous le même numéro.

### 3.1 Les colonnes (requête Q1)

| | Colonnes |
|---|---:|
| Dans les 863 tables | 15 616 |
| dont dans les tables non vides (66 tables sont vides) | 14 779 |
| **toujours vides** (aucune valeur sur aucune ligne) | **3 424** (23 %) |
| **remplies mais que le code V3 ne nomme jamais** | **7 476** (51 %) |

« Que le code V3 ne nomme jamais » : relevé sur les sources du commit `c8271c6d` (avant les lots 4 et 5, encore en noms V2), commentaires retirés, hors
`Serveur/Recopie` ; les fiches passées dans `rec` sont comptées par leur nom V3. Un nom de colonne construit par morceaux échappe à ce relevé : le lot
qui reprend la table refait la recherche avant d'écarter une colonne.

### 3.2 Les personnes (requêtes Q2 à Q5)

| Mesure | Résultat |
|---|---|
| `ENTREPRISE`, la « personne » de la V2 | 237 361 lignes, 219 426 SIREN de neuf chiffres, 208 165 distincts ; 233 ont une clé de contrôle fausse |
| SIREN portés par plusieurs lignes | **6 867 SIREN, 18 128 lignes, donc 11 261 en trop** ; jusqu'à 165 lignes pour un SIREN |
| Parmi ces 11 261 lignes, comparées à celle qui porte le dossier (ou à la plus ancienne) | **4 022 ont le même nom**, 65 un autre nom mais la même naissance, 50 une naissance contraire, **7 124 un autre nom et rien pour trancher** |
| Les 22 SIREN les plus répétés | 894 lignes, presque toutes des non-inscrits (861) aux noms tous différents |
| Dirigeants personnes morales | 35 646 SIREN valables pour 11 268 sociétés distinctes : chaque société est recopiée 3 fois |
| Parties aux procès | 1 047 801 lignes pour 443 572 combinaisons nom, SIREN, adresse, civilité ; 761 712 sans aucun lien vers une personne connue |
| Nom du rôle différent de celui de la personne liée | 54 526 débiteurs sur 265 185, 133 766 parties sur 241 983 : le nom porté à l'acte n'est pas le nom courant |
| Un dossier = un inscrit | vrai pour les 210 873 dossiers (133 238 sociétés, 77 635 personnes physiques) |

**Conséquence.** Sur les 11 261 lignes en trop, 4 087 rejoignent la personne qui porte le SIREN (même nom ou même naissance) ; 7 174 restent à part et sont
listées. Estimation : autour de 2,3 millions de lignes dans `rcs.Personne` à l'import, dont une moitié de parties de procès et de clients sans lien. C'est le prix
de la prudence ; l'agent réunira deux fiches quand il saura.

### 3.3 Les adresses (requête Q6)

843 189 adresses ; 78 746 jamais visées ; 293 990 visées une fois, 298 215 de deux à cinq fois, 152 699 de six à cinquante, 25 148 davantage. 19 332
lignes répètent une adresse identique. Liens cassés : 17 249 encaissements visent une adresse disparue, 13 604 modalités d'anciens bénéficiaires, 8 clients.
Compléments restés dans `SOUS_ADRESSE_X` seule : 251 établissements, 536 dirigeants, 824 entreprises.

### 3.4 Ce que la V2 a coupé en deux (requête Q7)

| Tables | Mesure | En V3 |
|---|---|---|
| `DIRIGEANT` et `DIRIGEANT_PP` / `_PM` | 367 520 dirigeants sur 367 522 ont exactement une ligne fille | `rcs.Dirigeant` |
| `INSCRIT_PM` et `CAPITAL` | 120 982 pour 120 982 | `rcs.DossierMorale` |
| `EXERCICE` et `CHIFFRES_SEUILS` | 495 022 chiffres, 495 027 liens | `rcs.Exercice` |
| `PASSAGE_CFE` et `INFO_CFE` | 271 197 pour 271 197 | `rcs.PassageCfe` |
| `INSCRIPTION` et `CREANCE_END` | 193 710 pour 193 710 | `rcs.Surete` |
| `MENTION_OBSERVATION` et `OBSERVATION_RCS` | 880 642 mentions, 880 674 textes | `rcs.Mention` |
| `BENEFICIAIRE_EFFECTIF` et `BEN_EFFEC_MODAL_CTRL` | 74 535 pour 74 535 | `rcs.BeneficiaireEffectif` |
| `CREANCE_PC` et `CREANCIER_PC` | 155 107 pour 155 107 | `pcol.Creance` |
| `EXPRIMER` (le demandeur) | exactement une par demande (1 513 136) | `rcs.Demande` |
| `BODACC` et `BODACC_RCS_XML` | 569 166 pour 569 166 | deux tables gardées : le suivi de l'envoi change, le texte de l'annonce est figé |

### 3.5 Les doubles liens (requête Q8)

| Table | dossier RCS seul | non-inscrit seul | les deux | aucun |
|---|---:|---:|---:|---:|
| `ACTION_RCS` | 1 478 324 | 776 | 27 | 43 806 |
| `ETABLISSEMENT` | 470 693 | 38 483 | 0 | 6 |
| `ACTIVITE` | 186 253 | 7 691 | 0 | 255 304 |
| `COMMANDE` | 824 641 | 39 108 | 0 | 426 |
| `PROCEDURE_COLLECTIVE` | 24 546 | 3 876 | 0 | 1 |
| `PARTIE` | 72 965 | 4 571 | 0 | 970 265 |

Même chose entre procédure et prévention, sans une seule exception sur les tables `GERER_PC`, `ETRE_JUGE_COMM`, `DIRIGEANT_PC`, `ENTOURAGE_PC`,
`ETABLISSEMENT_PC`, `CHIFFRES_PC`, `EVENEMENT_PROCEDURE`, `INSTANCE` et `NOTE_PROCEDURE`.

### 3.6 Orphelins et codes hors liste (requêtes Q9 et Q10)

- 252 854 activités sans dossier ni non-inscrit : toutes retrouvées par leur établissement. 2 450 autres ne sont reliées à rien : écartées et comptées.
- 50 965 textes de mention d'office (`OFFICE_PC`, `OFFICE_AUTRE`) sur 50 985 ne sont visés par aucune mention.
- 1 389 commandes visent une demande disparue ; 22 factures un numéro de demande inconnu ; 178 envois INPI un acte ou une inscription disparus.
- Factures sans client, créanciers sans adresse, inscriptions sans registre scellé, éditions sans document : 0.
- **Codes** : 605 liens entre une colonne et sa liste contrôlés, **118 portent des codes absents de la liste** (6 118 912 lignes). Le plus lourd : l'état de relance
  d'un exercice (`EXRCC_ETAT_DCA`), écrit sur deux chiffres là où la liste n'en a qu'un (530 042 lignes). Une clé étrangère posée sans ce contrôle ferait échouer l'import.

### 3.7 Le guichet (requête Q11)

5 082 601 demandes, dont 4 974 063 validées. Les étapes, opérations et champs d'écran (`ETAPE`, `OPERATION`, `ULT` : 1 534 676 lignes) n'existent que pour **492
demandes** interrompues, en réclamation, en attente ou refusées, et 412 697 champs seulement portent une valeur. 4 485 816 arrivées sur 4 540 377 portent une seule demande, 51 501 plusieurs : l'arrivée garde sa table.

### 3.8 Ce qui fait foi à une date (requête Q12)

Sur 1 680 851 factures, **479 539 portent une autre adresse** que celle du client aujourd'hui, 270 821 un autre nom. Relier la facture au client sans figer ces
textes changerait près d'une facture sur trois.

### 3.9 Ce qui s'est arrêté (requête Q13)

Statistiques au ministère : 2007. Notation des dossiers à prévenir : 21/11/2008. Surveillance des sociétés par fax : 20/07/2009. Infolégale : 04/01/2010. Lots INPI :
05/02/2013. Commandes Minitel : 07/11/2016. Liasses CFE à l'ancien format : 22/02/2021. Vivants à la date de la copie (mars 2026 ou après) : Banque de France, inscriptions
et surveillances d'Experian, dépôts dématérialisés, coffre des mandataires, RPVA, demandes de SIREN.

## 4. Les domaines

Dans chaque schéma : `PK` clé primaire, `UK` clé métier, `FK` lien. Une boîte `schema_Table` sans colonnes appartient à un autre domaine. Pour rester
lisibles, les schémas ne tracent pas les liens vers l'adresse, le document, le compte de l'agent et la liste de codes ; ils sont dans les tableaux. « ? » = lien facultatif.
Toute table a en plus `Id` (clé primaire automatique) et `IdV2`.

### 4.1 Personnes et adresses

```mermaid
erDiagram
    Personne ||--o{ Identite : "IdPersonne"
    ref_Commune |o--o{ Adresse : "IdCommune"
    Identite ||--o{ Repertoire : "IdIdentite"
    Adresse |o--o{ Repertoire : "IdAdresse"
    Personne ||--o{ Dossier : "IdPersonne"
    Identite ||--o{ Dossier : "IdIdentite"
    Dossier ||--o| DossierMorale : "IdDossier"
    Adresse |o--o{ DossierMorale : "IdAdresseLiquidation"
    Dossier ||--o| DossierPhysique : "IdDossier"
    Adresse |o--o{ DossierPhysique : "IdAdresseDomicile"
    Dossier ||--o{ Dirigeant : "IdDossier"
    Identite ||--o{ Dirigeant : "IdIdentite"
    Adresse |o--o{ Dirigeant : "IdAdresse"
    rcs_Action |o--o{ Dirigeant : "IdAction"
    Dirigeant ||--o{ RepresentantPermanent : "IdDirigeant"
    Identite ||--o{ RepresentantPermanent : "IdIdentite"
    Adresse |o--o{ RepresentantPermanent : "IdAdresse"
    Identite ||--o{ SituationMatrimoniale : "IdIdentite"
    Identite ||--o{ SituationMatrimoniale : "IdIdentiteConjoint"
    Adresse |o--o{ SituationMatrimoniale : "IdAdresse"
    Dossier ||--o{ Insaisissabilite : "IdDossier"
    Dossier ||--o{ BeneficiaireEffectif : "IdDossier"
    Identite ||--o{ BeneficiaireEffectif : "IdIdentite"
    Adresse ||--o{ BeneficiaireEffectif : "IdAdresse"
    Dirigeant |o--o{ BeneficiaireEffectif : "IdDirigeant"
    BeneficiaireEffectif ||--o{ BeneficiaireEffectifVersion : "IdBeneficiaireEffectif"
    Identite ||--o{ BeneficiaireEffectifVersion : "IdIdentite"
    Adresse |o--o{ BeneficiaireEffectifVersion : "IdAdresse"
    Dossier |o--o{ DeclarationRbe : "IdDossier"
    rcs_Demande |o--o{ DeclarationRbe : "IdDemande"
    Dossier ||--o{ Divergence : "IdDossier"
    rcs_Action |o--o{ Divergence : "IdAction"
    rcs_Demande |o--o{ Divergence : "IdDemande"
    Divergence ||--o{ DivergenceDetail : "IdDivergence"
    BeneficiaireEffectif |o--o{ DivergenceDetail : "IdBeneficiaireEffectif"
    Personne {
        int Id PK
        nvarchar Siren UK
    }
    Identite {
        int Id PK
        int IdPersonne FK, UK
        date DepuisLe UK
        int IdV2 UK
    }
    Adresse {
        int Id PK
        int IdCommune FK
    }
    Repertoire {
        int Id PK
        nvarchar Usage
        nvarchar Abrege
        int IdIdentite FK
        nvarchar CodeGreffe
        bit EstActif
        int IdAdresse FK
        nvarchar QualificationProfession FK
        nvarchar NomCoffre
    }
    Dossier {
        int Id PK
        nvarchar Genre UK
        nvarchar NumeroGestion UK
        int IdPersonne FK
        int IdIdentite FK
    }
    DossierMorale {
        int Id PK
        int IdDossier FK, UK
        int IdAdresseLiquidation FK
    }
    DossierPhysique {
        int Id PK
        int IdDossier FK, UK
        int IdAdresseDomicile FK
    }
    Dirigeant {
        int Id PK
        int IdDossier FK, UK
        int Ordre UK
        int IdIdentite FK
        int IdAdresse FK
        int IdAction FK
    }
    RepresentantPermanent {
        int Id PK
        int IdDirigeant FK, UK
        int Ordre UK
        int IdIdentite FK
        int IdAdresse FK
    }
    SituationMatrimoniale {
        int Id PK
        int IdIdentite FK, UK
        date DateSituation UK
        int IdIdentiteConjoint FK
        int IdAdresse FK
    }
    Insaisissabilite {
        int Id PK
        int IdDossier FK, UK
        nvarchar Nature UK
    }
    BeneficiaireEffectif {
        int Id PK
        int IdDossier FK, UK
        int IdIdentite FK, UK
        int IdAdresse FK
        int IdDirigeant FK
    }
    BeneficiaireEffectifVersion {
        int Id PK
        int IdBeneficiaireEffectif FK, UK
        date RemplaceeLe UK
        int IdIdentite FK
        int IdAdresse FK
    }
    DeclarationRbe {
        int Id PK
        int IdDossier FK, UK
        date DateDepot UK
        int IdDemande FK
    }
    Divergence {
        int Id PK
        int IdDossier FK, UK
        date CreeLe UK
        int IdAction FK
        int IdDemande FK
    }
    DivergenceDetail {
        int Id PK
        int IdDivergence FK, UK
        int Ordre UK
        int IdBeneficiaireEffectif FK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `rcs.Personne` | quelqu'un que le greffe connaît, personne physique ou morale, une seule fois | `Siren` | — | Nature : Physique, Morale (CHECK) | — |
| `rcs.Identite` | comment cette personne s'appelle et se présente à partir d'une date : nom, prénoms, dénomination, forme, naissance, nationalité. Ne se modifie jamais : un changement ajoute une ligne | `IdPersonne`, `DepuisLe`, `IdV2` | IdPersonne → `rcs.Personne` | EstCourante (une seule par personne) ; Civilite, FormeJuridique, Nationalite, Pays (ref) ; SirenDeclare = le SIREN tel qu'écrit sur l'acte | DepuisLe |
| `rcs.Adresse` | un lieu écrit une fois pour toutes. Ne se modifie jamais : un changement ajoute une ligne | — | IdCommune → `ref.Commune`? | TypeVoie, Pays (ref) ; EstInconnue | — |
| `rcs.Repertoire` | une personne souvent saisie, retrouvée par son abrégé (partie, créancier ou intervenant habituel) | `Usage`, `Abrege` | IdIdentite → `rcs.Identite` (l'adresse d'un créancier est la sienne), IdAdresse → `rcs.Adresse`? (celle d'un intervenant) | Usage : Partie, Creancier, Intervenant ; CodeGreffe ; EstActif ; profession, téléphone, courriel et coffre-fort d'un intervenant. Abrégé non unique : la reprise en porte 55 en double | — |
| `rcs.Dossier` | le dossier ouvert au greffe pour une personne : immatriculée (Genre = Rcs) ou non (Genre = NonInscrit) | `Genre`, `NumeroGestion` | IdPersonne → `rcs.Personne`, IdIdentite → `rcs.Identite` | Genre ; Etat (ouvert, radié…) ; TypeRcs, MotifImmatriculation, MotifNonInscrit | DateImmatriculation, DateEffet, DateCessation, DateRadiation, ModifieLe |
| `rcs.DossierMorale` | la vie sociale d'une société, une ligne par dossier de société (même Id que le dossier) | `IdDossier` | IdDossier → `rcs.Dossier`, IdAdresseLiquidation → `rcs.Adresse`? | EstDissoute, EstAssocieUnique, EstCotee, EstMission ; DureeSociete, Fusion, LieuLiquidation | DateExpiration, DateDissolution, DateLiquidation ; Capital et ses bornes en decimal(19,4) |
| `rcs.DossierPhysique` | la situation d'un commerçant, une ligne par dossier de personne physique (même Id que le dossier) | `IdDossier` | IdDossier → `rcs.Dossier`, IdAdresseDomicile → `rcs.Adresse`? | EstAmbulant, EstSousTutelle, EstSousCuratelle, ConjointCollaborateur | DateFinEmploi |
| `rcs.Dirigeant` | une fonction exercée par une personne dans un dossier | `IdDossier`, `Ordre` | IdDossier → `rcs.Dossier`, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`?, IdAction → `rcs.Action`? | Fonction (rcs.FonctionDirigeant), Organe ; EstSupprime, EstAdresseOccultee ; modification CFE, conjoint et engagement bornés | DateEntree, DateFin, DateEffetModification |
| `rcs.RepresentantPermanent` | la personne qui représente une société dirigeante | `IdDirigeant`, `Ordre` | IdDirigeant → `rcs.Dirigeant`, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`? | EstSupprime, EstAdresseOccultee | — |
| `rcs.SituationMatrimoniale` | une situation matrimoniale déclarée, avec son conjoint | `IdIdentite`, `DateSituation` | IdIdentite → `rcs.Identite`, IdIdentiteConjoint → `rcs.Identite`, IdAdresse → `rcs.Adresse`? | RegimeMatrimonial | DateSituation, DateRegime |
| `rcs.Insaisissabilite` | une déclaration d'insaisissabilité publiée | `IdDossier`, `Nature` | IdDossier → `rcs.Dossier` | Nature bornée | DatePublication |
| `rcs.BeneficiaireEffectif` | un bénéficiaire effectif déclaré pour un dossier, dans son état d'aujourd'hui, avec ses parts et ses droits de vote | `IdDossier`, `IdIdentite` | IdDossier → `rcs.Dossier`, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`, IdDirigeant → `rcs.Dirigeant`? | EstSupprime ; Modification bornée | DateEffet, DateDepart, ModifieLe |
| `rcs.BeneficiaireEffectifVersion` | un état passé d'un bénéficiaire, tel qu'il était avant d'être remplacé | `IdBeneficiaireEffectif`, `RemplaceeLe` | IdBeneficiaireEffectif → `rcs.BeneficiaireEffectif`, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`? | les mêmes que l'état courant | RemplaceeLe |
| `rcs.DeclarationRbe` | une réponse du registre des bénéficiaires reçue pour un dossier | `IdDossier`, `DateDepot` | IdDossier → `rcs.Dossier`?, IdDemande → `rcs.Demande`? | CodeRetour | DateActe, DateDepot |
| `rcs.Divergence` | une divergence signalée sur les bénéficiaires d'un dossier | `IdDossier`, `CreeLe` | IdDossier → `rcs.Dossier`, IdAction → `rcs.Action`?, IdDemande → `rcs.Demande`? | Etat, EtatAvancement ; MotifDivergence | CreeLe, TraiteeLe |
| `rcs.DivergenceDetail` | un point contesté dans une divergence | `IdDivergence`, `Ordre` | IdDivergence → `rcs.Divergence`, IdBeneficiaireEffectif → `rcs.BeneficiaireEffectif`? | TypeDivergence | — |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `rcs.Personne` | `ENTREPRISE` | C'est déjà la « personne » de la V2, mais un SIREN y a jusqu'à 165 lignes. Qui elle est (SIREN) va dans Personne ; comment elle s'appelle à une date, dans Identite. | 75 |
| `rcs.Adresse` | `ADRESSE_BASE`, `SOUS_ADRESSE_X` | Une ligne = un lieu écrit une fois pour toutes. 476 062 adresses sur 843 189 sont visées par plusieurs lignes à la fois : une adresse ne se modifie plus, un changement en crée une autre. 78 746 que rien ne vise ne sont pas importées. | 45 |
| `rcs.Repertoire` | `REPERTORIE`, `CREANCIER_REPERTO`, `INTERVENANT_PC_REPER` | Parties habituelles saisies par leur abrégé (2 305) : 41 945 parties s'y rattachent, donc même Personne. | 9 |
| `rcs.Dossier` | `DOSSIER_RCS`, `NON_INSCRIT` | Le dossier ouvert au greffe pour une personne inscrite. Réuni avec NON_INSCRIT : 14 tables filles portent les deux liens, jamais remplis ensemble (27 exceptions sur 1 522 933 actions). | 103 |
| `rcs.DossierMorale` | `INSCRIT_PM`, `CAPITAL` | Exactement une ligne par dossier de société (133 238). Les noms vont dans Identite, la vie sociale (durée, clôture, dissolution) dans DossierMorale. | 30 |
| `rcs.DossierPhysique` | `INSCRIT_PP` | Exactement une ligne par dossier de commerçant (77 635). L'état civil va dans Identite. | 13 |
| `rcs.Dirigeant` | `DIRIGEANT`, `CAS_PARTICULIER_PM`, `DIRIGEANT_PP`, `DIRIGEANT_PM` | La fonction reste ici ; la personne et son nom vont dans Personne et Identite. Fin des trois tables à lire pour un nom. | 17 |
| `rcs.RepresentantPermanent` | `REPRESENTANT_PM` | Une ligne = la personne qui représente une société dirigeante. Garde sa table : ce n'est pas un dirigeant du dossier. | 2 |
| `rcs.SituationMatrimoniale` | `SITUATION_MATRIMO` | Une ligne = une situation matrimoniale déclarée ; le conjoint devient une identité. | 1 |
| `rcs.BeneficiaireEffectif` | `BENEFICIAIRE_EFFECTIF`, `BEN_EFFEC_MODAL_CTRL` | Réunie avec ses modalités de contrôle (74 535 pour 74 535, une pour une). 39 291 sont liés à un dirigeant : même Personne. | 5 |
| `rcs.BeneficiaireEffectifVersion` | `BENEFICIAIRE_EFFECTIF_HISTO`, `BEN_EFFEC_MODAL_CTRL_HISTO` | 13 589 états passés de 11 069 bénéficiaires : une ligne = l'état remplacé, daté. | 1 |
| `rcs.DivergenceDetail` | `DIVERGENCE_DETAIL`, `DIVERGENCE_LIGNE_RAPPORT` | 234 lignes de rapport rattachées au même point : type, code et description deviennent des colonnes du détail. | 3 |

### 4.2 Dossiers RCS : établissements et activité

```mermaid
erDiagram
    rcs_Dossier ||--o{ Etablissement : "IdDossier"
    rcs_Action |o--o{ Etablissement : "IdActionOuverture"
    rcs_Action |o--o{ Etablissement : "IdActionFermeture"
    rcs_Dossier ||--o{ Activite : "IdDossier"
    Etablissement |o--o{ Activite : "IdEtablissement"
    Etablissement ||--o{ ConditionExercice : "IdEtablissement"
    Activite |o--o{ ConditionExercice : "IdActivite"
    Etablissement |o--o{ OrigineFonds : "IdEtablissement"
    Entourage |o--o{ OrigineFonds : "IdEntourage"
    edi_JournalAnnonces |o--o{ OrigineFonds : "IdJournal"
    rcs_Dossier ||--o{ Entourage : "IdDossier"
    Etablissement |o--o{ Entourage : "IdEtablissement"
    rcs_Identite ||--o{ Entourage : "IdIdentite"
    rcs_Dossier ||--o{ NomDomaine : "IdDossier"
    Etablissement |o--o{ NomDomaine : "IdEtablissement"
    rcs_Action |o--o{ NomDomaine : "IdAction"
    rcs_Dossier ||--o{ ImmatriculationExterieure : "IdDossier"
    rcs_Dossier ||--o{ PatrimoineAffecte : "IdDossier"
    rcs_Identite |o--o{ PatrimoineAffecte : "IdIdentiteHeritier"
    rcs_Action |o--o{ PatrimoineAffecte : "IdActionDebut"
    rcs_Action |o--o{ PatrimoineAffecte : "IdActionFin"
    rcs_Dossier ||--o| ContratAppui : "IdDossier"
    rcs_Personne |o--o{ ContratAppui : "IdPersonneResponsable"
    Etablissement {
        int Id PK
        int IdDossier FK, UK
        int Ordre UK
        int IdActionOuverture FK
        int IdActionFermeture FK
    }
    Activite {
        int Id PK
        int IdEtablissement FK, UK
        int Ordre UK
        int IdDossier FK
    }
    ConditionExercice {
        int Id PK
        int IdEtablissement FK, UK
        int IdActivite FK, UK
        nvarchar Autorite UK
    }
    OrigineFonds {
        int Id PK
        int IdEtablissement FK, UK
        date DateActe UK
        int IdEntourage FK
        int IdJournal FK
    }
    Entourage {
        int Id PK
        int IdDossier FK, UK
        int Ordre UK
        int IdEtablissement FK
        int IdIdentite FK
    }
    NomDomaine {
        int Id PK
        int IdDossier FK, UK
        nvarchar Nom UK
        int IdEtablissement FK
        int IdAction FK
    }
    ImmatriculationExterieure {
        int Id PK
        int IdDossier FK, UK
        int Ordre UK
    }
    PatrimoineAffecte {
        int Id PK
        int IdDossier FK, UK
        int Ordre UK
        int IdIdentiteHeritier FK
        int IdActionDebut FK
        int IdActionFin FK
    }
    ContratAppui {
        int Id PK
        int IdDossier FK, UK
        int IdPersonneResponsable FK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `rcs.Etablissement` | un lieu où la personne exerce, déclaré dans un dossier | `IdDossier`, `Ordre` | IdDossier → `rcs.Dossier`, IdAdresse → `rcs.Adresse`, IdActionOuverture → `rcs.Action`?, IdActionFermeture → `rcs.Action`? | TypeAdresse, ModeExploitation, StatutLocal, Categorie, Etat, Destination ; EstSupprime, EstPrincipal | DateDebut, DateFin |
| `rcs.Activite` | une activité exercée dans un établissement ; les branches d'une activité sont des lignes avec un rang | `IdEtablissement`, `Ordre` | IdDossier → `rcs.Dossier`, IdEtablissement → `rcs.Etablissement`? | NatureActivite, LieuExercice, CodeNaf ; EstPrincipale, EstAmbulante, EstReglementee, EstSaisonniere | DateDebut, DateFin |
| `rcs.ConditionExercice` | une autorisation d'exercer | `IdEtablissement`, `IdActivite`, `Autorite` | IdEtablissement → `rcs.Etablissement`, IdActivite → `rcs.Activite`? (une branche) | — | DateDelivrance, DateEcheance |
| `rcs.OrigineFonds` | l'acte par lequel le fonds est venu : achat, apport, donation, location-gérance | `IdEtablissement`, `DateActe` | IdEtablissement → `rcs.Etablissement`?, IdEntourage → `rcs.Entourage`?, IdJournal → `edi.JournalAnnonces`? | Nature (rcs.TypeOrigineFonds) ; EstTaciteReconduction | DateActe, DateJouissance, DateEffet, DateExpiration, dates de publication ; Montant decimal(19,4) |
| `rcs.Entourage` | une personne liée au dossier sans le diriger : précédent propriétaire, loueur, fondé de pouvoir | `IdDossier`, `Ordre` | IdDossier → `rcs.Dossier`, IdEtablissement → `rcs.Etablissement`?, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`? | Role (rcs.RoleEntourage), SensDate ; EstSupprime | DateRole |
| `rcs.NomDomaine` | un nom de domaine déclaré par la société ou l'établissement | `IdDossier`, `Nom` | IdDossier → `rcs.Dossier`, IdEtablissement → `rcs.Etablissement`?, IdAction → `rcs.Action`? | Etat borné | — |
| `rcs.ImmatriculationExterieure` | une immatriculation de la même personne dans un autre greffe ou à l'étranger | `IdDossier`, `Ordre` | IdDossier → `rcs.Dossier`, IdAdresse → `rcs.Adresse`? | Greffe, TypeRcs, Etat ; EstEtrangere, EstSupprimee | DateImmatriculation, DateFin |
| `rcs.PatrimoineAffecte` | un patrimoine affecté à l'activité (EIRL) | `IdDossier`, `Ordre` | IdDossier → `rcs.Dossier`, IdAdresse → `rcs.Adresse`?, IdIdentiteHeritier → `rcs.Identite`?, IdActionDebut → `rcs.Action`?, IdActionFin → `rcs.Action`? | TypeRenoncement ; EstSupprime | DateDepotInitial, DateCloture, DateRenoncement |
| `rcs.ContratAppui` | un contrat d'appui au projet d'entreprise | `IdDossier` | IdDossier → `rcs.Dossier`, IdPersonneResponsable → `rcs.Personne`?, IdAdresse → `rcs.Adresse`? | EstResilie | DateFin |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `rcs.Etablissement` | `ETABLISSEMENT` | Une ligne = un lieu d'exercice, 20 lecteurs : table saine à élaguer ; les noms de domaine et l'adresse vont à leur place. | 20 |
| `rcs.Activite` | `ACTIVITE`, `BRANCHE_ACTIVITE` | Une ligne = une activité exercée ; 252 854 ne sont reliées au dossier que par leur établissement. Réunie avec BRANCHE_ACTIVITE. | 10 |
| `rcs.OrigineFonds` | `MUTATION_FONDS`, `LOI_1956` | Achat, apport, donation du fonds : 9 colonnes communes avec la location-gérance (acte, journaux, dates). | 1 |
| `rcs.Entourage` | `ENTOURAGE` | Une ligne = une personne autour du dossier (précédent propriétaire, loueur, fondé de pouvoir). 63 163 portent un SIREN valable. | 1 |
| `rcs.NomDomaine` | `NOMDOMAINE_PM` | Un nom de domaine déclaré. Réuni avec les deux colonnes de même sujet d'ETABLISSEMENT. | 1 |

### 4.3 Dossiers RCS : registre, dépôts, comptes

```mermaid
erDiagram
    rcs_Dossier ||--o{ Action : "IdDossier"
    Depot |o--o{ Action : "IdDepot"
    InscriptionRegistre |o--o{ Action : "IdInscriptionRegistre"
    PassageCfe |o--o{ Action : "IdPassageCfe"
    edi_Annonce |o--o{ Action : "IdAnnonce"
    pcol_Instance |o--o{ Action : "IdInstance"
    RegistreAuthentique |o--o{ InscriptionRegistre : "IdRegistreAuthentique"
    Action ||--o{ EvenementRegistre : "IdAction"
    ActeDepose |o--o{ EvenementRegistre : "IdActeDepose"
    rcs_Dossier ||--o{ Mention : "IdDossier"
    Action |o--o{ Mention : "IdAction"
    rcs_Dossier |o--o{ Note : "IdDossier"
    Action |o--o{ Note : "IdAction"
    rcs_Surete |o--o{ Note : "IdSurete"
    Exercice |o--o{ Depot : "IdExercice"
    edi_DepotDemat |o--o{ Depot : "IdDepotDemat"
    Depot ||--o{ ActeDepose : "IdDepot"
    rcs_Dossier ||--o{ Exercice : "IdDossier"
    rcs_Diligence |o--o{ Exercice : "IdDiligence"
    PassageCfe ||--o{ CorrectionCfe : "IdPassageCfe"
    edi_LiasseEnvoyee |o--o{ CorrectionCfe : "IdLiasseEnvoyee"
    Action ||--o{ SaisineJuge : "IdAction"
    pcol_Instance ||--o| MiseEnDemeure : "IdInstance"
    Action {
        int Id PK
        int IdDossier FK, UK
        nvarchar NumeroArrivee UK
        int IdDepot FK
        int IdInscriptionRegistre FK
        int IdPassageCfe FK
        int IdAnnonce FK
        int IdInstance FK
    }
    InscriptionRegistre {
        int Id PK
        nvarchar NumeroChrono UK
        date DateFormalite UK
        int IdRegistreAuthentique FK
    }
    EvenementRegistre {
        int Id PK
        int IdAction FK, UK
        int Ordre UK
        int IdActeDepose FK
    }
    Mention {
        int Id PK
        int IdDossier FK, UK
        int Ordre UK
        int IdAction FK
    }
    Note {
        int Id PK
        int IdV2 UK
        nvarchar TableV2 UK
        int IdDossier FK
        int IdAction FK
        int IdSurete FK
    }
    Depot {
        int Id PK
        nvarchar NumeroDepot UK
        date DateDepot UK
        int IdExercice FK
        int IdDepotDemat FK
    }
    ActeDepose {
        int Id PK
        int IdDepot FK, UK
        int Ordre UK
    }
    Exercice {
        int Id PK
        int IdDossier FK, UK
        date DateCloture UK
        int IdDiligence FK
    }
    PassageCfe {
        int Id PK
        nvarchar NumeroLiaison
        date DateCfe
        int IdAdresseSignataire FK
        int IdAdresseCorrespondance FK
    }
    CorrectionCfe {
        int Id PK
        int IdPassageCfe FK, UK
        int Ordre UK
        int IdLiasseEnvoyee FK
    }
    RegistreAuthentique {
        int Id PK
        nvarchar Numero UK
        int IdCompte FK
    }
    SaisineJuge {
        int Id PK
        int IdAction FK
        int Ordre
    }
    MiseEnDemeure {
        int Id PK
        int IdInstance FK, UK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `rcs.Action` | un passage au registre : une arrivée traitée par un écran, qui porte un dépôt, une inscription, une annonce, un passage CFE | `IdDossier`, `NumeroArrivee` | IdDossier → `rcs.Dossier`, IdDepot → `rcs.Depot`?, IdInscriptionRegistre → `rcs.InscriptionRegistre`?, IdPassageCfe → `rcs.PassageCfe`?, IdAnnonce → `edi.Annonce`?, IdInstance → `pcol.Instance`? | Etat ; CodeFonction (soc.Fonction) ; SurNotification | DateArrivee |
| `rcs.InscriptionRegistre` | une inscription numérotée au registre | `NumeroChrono`, `DateFormalite` | IdRegistreAuthentique → `rcs.RegistreAuthentique`? | TypeInscriptionRegistre | DateFormalite, DateEffet |
| `rcs.EvenementRegistre` | un événement codé d'une action (création, modification, radiation…) | `IdAction`, `Ordre` | IdAction → `rcs.Action`, IdActeDepose → `rcs.ActeDepose`? | TypeEvenementRegistre | DateEffet |
| `rcs.Mention` | une mention portée au dossier, avec son texte | `IdDossier`, `Ordre` | IdDossier → `rcs.Dossier`, IdAction → `rcs.Action`? | TypeMention ; EstDiffusable | DateMention, DateJugement ; DureeInterdiction |
| `rcs.Note` | une note du greffe sur un dossier, une action ou une sûreté (une seule des trois) | `IdV2`, `TableV2` | IdDossier → `rcs.Dossier`?, IdAction → `rcs.Action`?, IdSurete → `rcs.Surete`? | EstDiffusable, EstDiffusablePremierExtrait ; Origine | EcriteLe |
| `rcs.Depot` | un dépôt numéroté au registre | `NumeroDepot`, `DateDepot` | IdExercice → `rcs.Exercice`?, IdDepotDemat → `edi.DepotDemat`?, IdBordereauMandataire → `doc.Document`? | CategorieDepot ; EstConfidentiel, EstGratuit, EstSimplifie, DispenseAnnexe | DateDepot |
| `rcs.ActeDepose` | une pièce d'un dépôt | `IdDepot`, `Ordre` | IdDepot → `rcs.Depot`, IdDocument → `doc.Document`? | TypeActe, FormePiece, NatureActe ; EstCommandable ; état de saisie du bilan | DateActe |
| `rcs.Exercice` | un exercice social, sa date de clôture et ses chiffres clés | `IdDossier`, `DateCloture` | IdDossier → `rcs.Dossier`, IdDiligence → `rcs.Diligence`? | TypeExercice ; EtatRelance1, EtatRelance2 (les deux chiffres de l'état V2) ; EstDepose | DateCloture, DateLimiteAssemblee, DateLimiteDepot, DateRelance ; montants decimal(19,4) |
| `rcs.PassageCfe` | une liasse de formalité reçue d'un centre de formalités, avec son signataire | — (deux passages sont sans numéro de liaison, seize sans date) | IdAdresseSignataire → `rcs.Adresse`?, IdAdresseCorrespondance → `rcs.Adresse`? ; ses trois fichiers par leur numéro de GED, jusqu'à `doc.Document` (lot 9) | CentreFormalites, TypeLiasse (lot 24) ; QualiteSignataire en texte | DateCfe, DateSignature, ModifieLe |
| `rcs.CorrectionCfe` | une correction renvoyée d'une liasse | `IdPassageCfe`, `Ordre` | IdPassageCfe → `rcs.PassageCfe`, IdLiasseEnvoyee → `edi.LiasseEnvoyee`? | TypeLiasse, EtatEnvoi | DateCfe, EnvoyeeLe |
| `rcs.RegistreAuthentique` | un registre scellé : bornes de numéros et de dates, certificat | `Numero` | IdCompte → `soc.Compte`? | — (un seul type et un seul état dans RIG_DEV) | CertifieLe, Du, Au |
| `rcs.SaisineJuge` | une saisine du juge commis à la surveillance du registre | — | IdAction → `rcs.Action` | Etat borné ; TypeDecision, SensDecision (lot 21) | DateJuge, DateParquet, DateDecision |
| `rcs.MiseEnDemeure` | une mise en demeure reliée à une instance | `IdInstance` | IdInstance → `pcol.Instance` | TypeEvenementRegistre, CentreFormalites | — |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `rcs.EvenementRegistre` | `EVENEMENT_RCS`, `OBJET_ACTE` | 91 lignes, mêmes colonnes qu'EVENEMENT_RCS, rattachées à un acte déposé. | 16 |
| `rcs.Mention` | `MENTION_OBSERVATION`, `OBSERVATION_RCS`, `OFFICE_AUTRE`, `OFFICE_PC`, `MENTION_SPECIAL` | Une mention et son texte coupés en deux tables (880 642 liens pour 880 674 textes) : le texte revient dans la mention. | 12 |
| `rcs.Note` | `NOTE_ACTION_RCS`, `NOTE_DOSSIER_RCS`, `ZONE_NOTE` | Trois tables de notes de même forme (rang, titre, texte, diffusable) : une seule, reliée à son objet. | 2 |
| `rcs.Depot` | `DEPOT_RCS` | Table saine (une ligne = un dépôt numéroté), 30 lecteurs ; ses états d'envoi et ses références de fichier vont à leur place. | 30 |
| `rcs.ActeDepose` | `ACTE_DEPOSE` | Un acte porte ici aussi son fichier (12 colonnes) et ses envois à Infogreffe et à l'INPI (10 colonnes) : trois choses, trois tables. | 23 |
| `rcs.Exercice` | `EXERCICE`, `CHIFFRES_SEUILS` | Une ligne = un exercice social. Réunie avec ses chiffres. | 28 |
| `rcs.PassageCfe` | `PASSAGE_CFE`, `INFO_CFE` | Une ligne = une liasse reçue ; réunie avec INFO_CFE (271 197 pour 271 197). Le numéro de ses trois fichiers dans la GED, jusqu'à doc (lot 9). | 8 |

### 4.4 Dossiers RCS : diligences, casier, paraphes

```mermaid
erDiagram
    rcs_Action |o--o{ DemandeCasier : "IdAction"
    pcol_Evenement |o--o{ DemandeCasier : "IdEvenement"
    rcs_Identite ||--o{ DemandeCasier : "IdIdentite"
    DemandeCasier |o--o{ InterdictionGerer : "IdDemandeCasier"
    rcs_Identite ||--o{ InterdictionGerer : "IdIdentite"
    InterdictionGerer ||--o{ InterdictionEntreprise : "IdInterdictionGerer"
    rcs_Identite ||--o{ InterdictionEntreprise : "IdIdentite"
    rcs_Action |o--o{ Diligence : "IdAction"
    ParametreDiligence |o--o{ Diligence : "IdParametreDiligence"
    Diligence ||--o{ Relance : "IdDiligence"
    pcol_Instance |o--o{ Relance : "IdInstance"
    rcs_Dossier ||--o{ DiligenceExclue : "IdDossier"
    rcs_Exercice |o--o{ DiligenceExclue : "IdExercice"
    rcs_Demande |o--o{ Paraphe : "IdDemande"
    DemandeCasier {
        int Id PK
        int IdAction FK
        int Ordre
        int IdEvenement FK
        int IdIdentite FK
    }
    InterdictionGerer {
        int Id PK
        int IdDemandeCasier FK
        int IdIdentite FK
    }
    InterdictionEntreprise {
        int Id PK
        int IdInterdictionGerer FK, UK
        int IdIdentite FK, UK
    }
    Diligence {
        int Id PK
        int IdDossier UK
        nvarchar NatureDiligence UK
        date CreeLe UK
        int IdAction FK
        int IdParametreDiligence FK
    }
    Relance {
        int Id PK
        int IdDiligence FK, UK
        int Ordre UK
        int IdInstance FK
    }
    ParametreDiligence {
        int Id PK
        nvarchar Nom UK
    }
    DiligenceExclue {
        int Id PK
        int IdDossier FK, UK
        int IdExercice FK, UK
    }
    ReglageDiligence {
        int Id PK
        int Niveau UK
        nvarchar Code UK
        nvarchar Nom UK
    }
    IndicateurNatureDiligence {
        int Id PK
        nvarchar NatureDiligence UK
        nvarchar Nom UK
    }
    PieceParDefaut {
        int Id PK
        nvarchar TypeEvenement FK
        nvarchar TypeActe FK
        nvarchar FamilleForme
        nvarchar CodeProcessus
    }
    Paraphe {
        int Id PK
        nvarchar NumeroParaphe UK
        int IdDemande FK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `rcs.DemandeCasier` | une demande de casier judiciaire d'un dirigeant, avec l'état civil et les parents tels qu'envoyés | — (337 couples `IdAction`, `Ordre` sont en double dans RIG v2) | IdAction → `rcs.Action`?, IdEvenement → `pcol.Evenement`?, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`?, IdCompte → `soc.Compte`? | Etat, EtatFnig, Registre, Sexe bornés ; CodesRejet : jusqu'à cinq codes de `rcs.MotifRejetCasier`, collés comme le casier national les rend | CreeLe, EnvoyeeLe, RecueLe, RejeteeLe |
| `rcs.InterdictionGerer` | une interdiction de gérer déclarée au fichier national | — (une désactivation est une ligne de plus, sur la même demande) | IdDemandeCasier → `rcs.DemandeCasier`?, IdIdentite → `rcs.Identite`, IdCompte → `soc.Compte`? | TypeDemande, Etat, TypeProhibition bornés ; pays, nationalité et adresse en texte, tels que le fichier national les reçoit | DateJugement, DateDebut, DateFin, CreeLe, EnvoyeeLe |
| `rcs.InterdictionEntreprise` | une entreprise visée par l'interdiction | `IdInterdictionGerer`, `IdIdentite` | IdInterdictionGerer → `rcs.InterdictionGerer`, IdIdentite → `rcs.Identite` | — ; adresse en texte, telle qu'envoyée | — |
| `rcs.Diligence` | une démarche du greffe envers un dossier (dépôt des comptes, bénéficiaires…) | `IdDossier`, `NatureDiligence`, `CreeLe` | IdAction → `rcs.Action`?, IdParametreDiligence → `rcs.ParametreDiligence`? | NatureDiligence, MotifDiligence ; Etat et EtatRelance bornés | CreeLe |
| `rcs.Relance` | une relance envoyée pour une diligence | `IdDiligence`, `Ordre` | IdDiligence → `rcs.Diligence`, IdInstance → `pcol.Instance`? | TypeRelance, IntervenantRelance | DateRelance |
| `rcs.ParametreDiligence` | les réglages d'une campagne de diligences | `Nom` | — | — | CreeLe |
| `rcs.DiligenceExclue` | un dossier ou un exercice écarté des relances | `IdDossier`, `IdExercice` | IdDossier → `rcs.Dossier`, IdExercice → `rcs.Exercice`?, IdCompte → `soc.Compte`? | — | ExclueLe |
| `rcs.ReglageDiligence` | un réglage d'une nature, d'un groupe ou d'une gestion de diligences | `Niveau`, `Code`, `Nom` | — | Niveau : Gestion, Groupe, Nature ; NatureDiligence, GroupeDiligence, GestionDiligence | — |
| `rcs.IndicateurNatureDiligence` | un compteur affiché pour une nature de diligence | `NatureDiligence`, `Nom` | — | NatureDiligence | — |
| `rcs.PieceParDefaut` | une pièce déposée d'office avec un événement du registre | — | — | TypeEvenement, TypeActe ; FamilleForme (la famille de formes juridiques, `ref.FormeJuridique.CompatibilitePiece`) ; CodeProcessus | — |
| `rcs.Paraphe` | une suite de pages paraphées d'un livre, numérotée | `NumeroParaphe` | IdDemande → `rcs.Demande`?, IdAdresse → `rcs.Adresse`? | Etat, EtatCertificat, Nature bornés | DateParaphe, DateRetrait |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `rcs.DemandeCasier` | `CASIER_JUDICIAIRE` | Une ligne = une demande de casier d'un dirigeant, avec l'état civil envoyé à cette date (figé). Les noms des parents restent sur la demande. | 9 |
| `rcs.InterdictionGerer` | `CASIER_JUDICIAIRE_FNIG` | Une ligne = une interdiction de gérer déclarée au fichier national. | 2 |
| `rcs.ReglageDiligence` | `NATURE_DILIGENCE_PARAM`, `NATURE_DILIGENCE_GESTION_PARAM`, `NATURE_DILIGENCE_GROUPE_PARAM` | Réglages de la nature, avec NATURE_DILIGENCE_GESTION_PARAM. Le SQL en noms V2 que 30 lignes portent est réécrit. | 12 |
| `rcs.Paraphe` | `PARAPHE`, `LISTE_PARAPHES` | Nombre de livres paraphés dans une demande : se compte sur rcs.Paraphe, sa demande y est déjà. | 0 |

### 4.5 Sûretés

**Fait** (lot 28, `RCS-013`, [`registre.md` § 11](registre.md)). Trois précisions par rapport au dessin : le warrant est sur la ligne de `rcs.Surete`, comme la créance ; une commande d'état vise
l'identité commandée (`IdIdentite`), sa facture reste un numéro jusqu'au lot des factures ; une formalité garde l'état d'archivage du bordereau reçu.

```mermaid
erDiagram
    Surete |o--o{ Surete : "IdSuretePrecedente"
    Navire |o--o{ Surete : "IdNavire"
    Surete ||--o{ PartieSurete : "IdSurete"
    rcs_Identite |o--o{ PartieSurete : "IdIdentite"
    Surete ||--o{ BienGreve : "IdSurete"
    BienGreve ||--o| PartsNanties : "IdBienGreve"
    rcs_Identite |o--o{ PartsNanties : "IdIdentite"
    Navire ||--o{ CoproprieteNavire : "IdNavire"
    rcs_Identite ||--o{ CoproprieteNavire : "IdIdentite"
    Surete ||--o{ FormaliteSurete : "IdSurete"
    Surete ||--o{ ActeSurete : "IdSurete"
    FormaliteSurete |o--o{ ActeSurete : "IdFormalite"
    rcs_Demande ||--o| CommandeEtatSurete : "IdDemande"
    rcs_Personne |o--o{ CommandeEtatSurete : "IdPersonne"
    Surete |o--o{ CommandeEtatSurete : "IdSurete"
    fac_Facture |o--o{ CommandeEtatSurete : "IdFacture"
    Surete {
        int Id PK
        nvarchar TypeSurete UK
        nvarchar NumeroInscription UK
        int IdSuretePrecedente FK
        int IdNavire FK
    }
    PartieSurete {
        int Id PK
        int IdSurete FK, UK
        nvarchar Qualite UK
        int Ordre UK
        int IdIdentite FK
    }
    BienGreve {
        int Id PK
        int IdSurete FK, UK
        int Ordre UK
    }
    PartsNanties {
        int Id PK
        int IdBienGreve FK, UK
        int IdIdentite FK
    }
    Navire {
        int Id PK
        nvarchar NumeroEnregistrement UK
    }
    CoproprieteNavire {
        int Id PK
        int IdNavire FK, UK
        int IdIdentite FK, UK
    }
    FormaliteSurete {
        int Id PK
        nvarchar NumeroRegistre UK
        int IdSurete FK
    }
    ActeSurete {
        int Id PK
        int IdFormalite FK, UK
        int Ordre UK
        int IdSurete FK
    }
    CommandeEtatSurete {
        int Id PK
        int IdDemande FK, UK
        int IdPersonne FK
        int IdSurete FK
        int IdFacture FK
    }
    ReglageSurete {
        int Id PK
        nvarchar TypeSurete UK
        nvarchar Nom UK
        date DateActivation UK
    }
    ActeParTypeSurete {
        int Id PK
        nvarchar TypeSurete UK
        nvarchar TypeActeSurete UK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `rcs.Surete` | une sûreté inscrite (privilège, nantissement, warrant, gage) et la créance qu'elle garantit | `TypeSurete`, `NumeroInscription` | IdSuretePrecedente → `rcs.Surete`?, IdNavire → `rcs.Navire`? | TypeSurete ; EstRenouvelable, EstParTransfert | DateInscription, DateEffet, DatePeremption ; montants decimal(19,4), taux |
| `rcs.PartieSurete` | une personne partie à une sûreté : débiteur, créancier, société émettrice, autre acteur | `IdSurete`, `Qualite`, `Ordre` | IdSurete → `rcs.Surete`, IdIdentite → `rcs.Identite`?, IdAdresse → `rcs.Adresse`?, IdAdresseDomicileElu → `rcs.Adresse`? | Qualite : Debiteur, Creancier, SocieteEmettrice, Autre ; EstSubroge | — |
| `rcs.BienGreve` | un bien donné en garantie | `IdSurete`, `Ordre` | IdSurete → `rcs.Surete`, IdAdresse → `rcs.Adresse`? | TypeBien, CategorieBien | — |
| `rcs.PartsNanties` | un lot de parts sociales nanties | `IdBienGreve` | IdBienGreve → `rcs.BienGreve`, IdIdentite → `rcs.Identite`? | Monnaie ; EstCreancierAgree | — |
| `rcs.Navire` | un navire ou un bateau grevé | `NumeroEnregistrement` | — | Domaine de commerce borné ; EstNavire | DateImmatriculation |
| `rcs.CoproprieteNavire` | une part de propriété d'un navire | `IdNavire`, `IdIdentite` | IdNavire → `rcs.Navire`, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`? | EstGerant | DateDebut |
| `rcs.FormaliteSurete` | un passage au registre des sûretés : l'inscription, une mention ou la radiation | `NumeroRegistre` | IdSurete → `rcs.Surete`, IdDocument → `doc.Document`? | Nature : Inscription, Mention, Radiation ; TypeMentionSurete | DateFormalite |
| `rcs.ActeSurete` | l'acte présenté à l'appui d'une formalité | `IdFormalite`, `Ordre` | IdSurete → `rcs.Surete`, IdFormalite → `rcs.FormaliteSurete`? | TypeActeSurete | DateActe, DateEnregistrement |
| `rcs.CommandeEtatSurete` | un état d'endettement commandé | `IdDemande` | IdDemande → `rcs.Demande`, IdPersonne → `rcs.Personne`?, IdSurete → `rcs.Surete`?, IdAdresse → `rcs.Adresse`?, IdFacture → `fac.Facture`? | TypeSurete, CategorieBien ; Etat | DateEdition |
| `rcs.ReglageSurete` | un réglage d'un type de sûreté (durée, seuil) | `TypeSurete`, `Nom`, `DateActivation` | — | TypeSurete | DateActivation |
| `rcs.ActeParTypeSurete` | un acte admis pour un type de sûreté | `TypeSurete`, `TypeActeSurete` | — | TypeSurete, TypeActeSurete | — |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `rcs.Surete` | `INSCRIPTION`, `CREANCE_END`, `WARRANT` | Une ligne = une sûreté inscrite (privilège, nantissement, warrant) ; réunie avec sa créance. | 10 |
| `rcs.PartieSurete` | `DEBITEUR_END`, `AVOIR_INSCRIPTION`, `CREANCIER`, `ACTEUR_INSCRIPTION`, `EMETTRICE`, `DOMICILE_ELU` | Débiteur, créancier, société émettrice, autre acteur : quatre tables de personnes d'une même sûreté, une seule avec sa qualité. | 9 |
| `rcs.FormaliteSurete` | `FORMALITE_ENDETTEMENT`, `MENTION_MARGINALE`, `RADIATION_TOTALE` | Inscription, mention et radiation sont trois passages au même registre, chacun déjà doublé d'une ligne de FORMALITE_ENDETTEMENT. | 7 |

### 4.6 Guichet

```mermaid
erDiagram
    fac_Client |o--o{ Affaire : "IdClient"
    TypeDemande |o--o{ TypeDemande : "IdFamille"
    TypeDemande |o--o{ TypeDemande : "IdDomaine"
    TypeDemande |o--o{ TypeDemande : "IdActivite"
    Arrivee |o--o{ Demande : "IdArrivee"
    Affaire |o--o{ Demande : "IdAffaire"
    TypeDemande |o--o{ Demande : "IdTypeDemande"
    fac_Client |o--o{ Demande : "IdClient"
    Demande ||--o{ DemandeObjet : "IdDemande"
    rcs_Dossier |o--o{ DemandeObjet : "IdDossier"
    rcs_Surete |o--o{ DemandeObjet : "IdSurete"
    rcs_Action |o--o{ DemandeObjet : "IdAction"
    pcol_Instance |o--o{ DemandeObjet : "IdInstance"
    pcol_ProcedureCollective |o--o{ DemandeObjet : "IdProcedure"
    pcol_Prevention |o--o{ DemandeObjet : "IdPrevention"
    pcol_Evenement |o--o{ DemandeObjet : "IdEvenement"
    Demande ||--o{ LienDemande : "IdDemande"
    Demande ||--o{ LienDemande : "IdDemandeOrigine"
    Demande ||--o{ DemandePassage : "IdDemande"
    Demande ||--o{ SaisieDemande : "IdDemande"
    Demande |o--o{ Commande : "IdDemande"
    rcs_Dossier |o--o{ Commande : "IdDossier"
    Demande ||--o{ Reclamation : "IdDemande"
    Reclamation ||--o{ ReclamationMotif : "IdReclamation"
    Reclamation ||--o{ ReclamationSuite : "IdReclamation"
    Arrivee {
        int Id PK
        nvarchar NumeroArrivee UK
    }
    Affaire {
        int Id PK
        int IdClient FK
    }
    TypeDemande {
        int Id PK
        nvarchar Reference
        int IdDomaine FK
        int IdFamille FK
        int IdActivite FK
    }
    Demande {
        int Id PK
        nvarchar NumeroDemande
        int IdArrivee FK
        int IdAffaire FK
        int IdTypeDemande FK
        int IdClient FK
    }
    DemandeObjet {
        int Id PK
        int IdDemande FK, UK
        nvarchar Nature UK
        nvarchar Role UK
        int IdDossier FK
        int IdSurete FK
        int IdFormaliteSurete FK
        int IdAction FK
        int IdIdentite FK
        int IdDemandeCasier FK
        int IdDemandeVisee FK
        int IdInstance FK
        int IdProcedure FK
        int IdPrevention FK
        int IdEvenement FK
    }
    LienDemande {
        int Id PK
        int IdDemande FK, UK
        int IdDemandeOrigine FK, UK
    }
    DemandePassage {
        int Id PK
        int IdDemande FK, UK
        int Ordre UK
    }
    SaisieDemande {
        int Id PK
        int IdDemande FK, UK
        nvarchar Champ UK
        int Rang UK
    }
    Commande {
        int Id PK
        int IdDemande FK
        int IdDossier FK
    }
    Reclamation {
        int Id PK
        int IdDemande FK
    }
    ReclamationMotif {
        int Id PK
        int IdReclamation FK, UK
        int Ordre UK
    }
    ReclamationSuite {
        int Id PK
        int IdReclamation FK, UK
        date TraiteeLe UK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `rcs.Arrivee` | une arrivée au greffe, numérotée (guichet, courrier, portail) | `NumeroArrivee` | — | ModeArrivee | ArriveeLe |
| `rcs.Affaire` | un ensemble de demandes facturé à un client | — | IdClient → `fac.Client`?, IdCompteCreateur → `soc.Compte`? | — | CreeLe |
| `rcs.TypeDemande` | un type de demande proposé au guichet | `Reference`, sans unicité (3 en double) | IdDomaine, IdFamille, IdActivite → `rcs.TypeDemande`?, CodeDateTravail → `ref.DateTravail`? | Niveau | — |
| `rcs.Demande` | une demande faite au greffe et le demandeur tel qu'il s'est présenté | `NumeroDemande`, sans unicité (584 doublons dans RIG_DEV) | IdArrivee → `rcs.Arrivee`?, IdAffaire → `rcs.Affaire`?, IdTypeDemande → `rcs.TypeDemande`?, IdCompte → `soc.Compte`?, IdClient → `fac.Client`? | Etat (dix états, CHECK) ; CodeFonction (soc.Fonction) | CreeLe, ModifieeLe, ValideeLe |
| `rcs.DemandeObjet` | une chose que la demande concerne : dossier, sûreté, action, entreprise, demande corrigée, casier, instance, procédure, prévention, événement, décision, mesure, dépôt, annonce, enrôlement (une seule ; `guichet.md`) | `IdDemande`, `Nature`, `Role` | IdDemande → `rcs.Demande`, IdDossier → `rcs.Dossier`?, IdSurete → `rcs.Surete`?, IdAction → `rcs.Action`?, IdInstance → `pcol.Instance`?, IdProcedure → `pcol.ProcedureCollective`?, IdPrevention → `pcol.Prevention`?, IdEvenement → `pcol.Evenement`? | CHECK : un seul lien rempli, celui que `Nature` dit ; `Role` : Principal, Secondaire, Cite | — |
| `rcs.LienDemande` | une demande née d'une autre, ou bloquée par elle | `IdDemande`, `Nature`, `IdDemandeOrigine` ; une seule `Fille` et une seule `Bloquante` par demande | IdDemande → `rcs.Demande`, IdDemandeOrigine → `rcs.Demande` | Nature : Fille, Bloquante, Induite | — |
| `rcs.DemandePassage` | un passage d'un agent sur une demande | `IdDemande`, `Ordre` | IdDemande → `rcs.Demande`, IdCompte → `soc.Compte`? | EtatSortie (mêmes valeurs que Demande.Etat) | DebuteLe, FiniLe |
| `rcs.SaisieDemande` | une valeur tapée dans une demande pas encore validée | `IdDemande`, `Rang` | IdDemande → `rcs.Demande` | — | — (RIG v2 ne date pas la saisie) |
| `rcs.Traitement` | un traitement de RIG v2 : son nom, le registre qu'il tient, les articles qu'il ajoute | `Code` | TypeRegistre → `rcs.TypeRegistre`? | — | — |
| `rcs.DepotOrdonnance` | le dépôt qu'une ordonnance signée entraîne au registre | `Code` | — | — | — |
| `rcs.Commande` | un produit commandé dans une demande | aucune (RIG v2 n'en a pas) | IdDemande → `rcs.Demande`?, IdDossier → `rcs.Dossier`? | TypeCommande (rcs.TypeCommande) ; Provenance | CommandeeLe |
| `rcs.Reclamation` | une demande mise en attente ou refusée, avec ses frais | aucune (RIG v2 n'en a pas) | IdDemande → `rcs.Demande` | TypeReclamation ; EstSurvenue | TransmiseLe |
| `rcs.ReclamationMotif` | un motif d'une réclamation | `IdReclamation`, `Ordre`, sans unicité (96 doublons) | IdReclamation → `rcs.Reclamation` | Motif (ref.Motif) ; EstLeve | — |
| `rcs.ReclamationSuite` | une suite reçue à une réclamation | `IdReclamation`, `TraiteeLe` | IdReclamation → `rcs.Reclamation` | EtatDemande | TraiteeLe, RecueLe |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `rcs.Demande` | `DEMANDE`, `EXPRIMER` | Une ligne = une demande faite au guichet, 140 lecteurs. Ses liens éparpillés (dossier, sûreté, action, « autre ») passent dans DemandeObjet. | 140 |
| `rcs.DemandeObjet` | `DOSSIER_DEMANDE` | 3 millions de couples code/valeur en texte (2J = instance, 2P = procédure…) sans contrôle : un objet relié par une vraie clé étrangère. | 18 |
| `rcs.LienDemande` | `INDUIRE` | Demande née d'une autre (140 716). Aucune n'est déjà dans la « demande mère » : les deux liens se rejoignent ici, avec leur nature. | 0 |
| `rcs.SaisieDemande` | `ULT`, `ETAPE`, `OPERATION` | Les champs de l'écran en cours : 412 697 valeurs saisies sur 1 431 636 lignes. Une ligne V3 = une valeur saisie d'une demande non validée. | 4 |
| `rcs.Traitement` | `MODELE_PROCESSUS` | Le nom d'un traitement, son registre et les articles qu'il ajoute ; 155 710 demandes en portent un que `soc.Fonction` n'a pas. | 3 |
| `rcs.DepotOrdonnance` | `PARAMETRAGE_OP_RCS` | Une liste de deux codes, que sept évènements du registre visent. | 2 |

### 4.7 Procédures collectives et prévention

```mermaid
erDiagram
    rcs_Personne ||--o{ ProcedureCollective : "IdPersonne"
    rcs_Dossier |o--o{ ProcedureCollective : "IdDossier"
    rcs_Identite ||--o{ ProcedureCollective : "IdIdentite"
    fac_Client |o--o{ ProcedureCollective : "IdClient"
    fac_Payeur |o--o{ ProcedureCollective : "IdPayeur"
    ProcedureCollective |o--o{ ProcedureCollective : "IdProcedureJointe"
    rcs_Personne ||--o{ Prevention : "IdPersonne"
    rcs_Dossier |o--o{ Prevention : "IdDossier"
    rcs_Identite ||--o{ Prevention : "IdIdentite"
    fac_Client |o--o{ Prevention : "IdClient"
    fac_Payeur |o--o{ Prevention : "IdPayeur"
    ProcedureCollective ||--o{ DebiteurEtendu : "IdProcedure"
    rcs_Personne ||--o{ DebiteurEtendu : "IdPersonne"
    rcs_Dossier |o--o{ DebiteurEtendu : "IdDossier"
    ProcedureCollective |o--o{ ActeurProcedure : "IdProcedure"
    Prevention |o--o{ ActeurProcedure : "IdPrevention"
    rcs_Identite ||--o{ ActeurProcedure : "IdIdentite"
    ProcedureCollective |o--o{ OrganeProcedure : "IdProcedure"
    Prevention |o--o{ OrganeProcedure : "IdPrevention"
    Magistrat |o--o{ OrganeProcedure : "IdMagistrat"
    MandataireJudiciaire |o--o{ OrganeProcedure : "IdMandataireJudiciaire"
    pcol_Decision ||--o{ ChangementJuge : "IdDecision"
    ProcedureCollective ||--o{ ChangementJuge : "IdProcedure"
    Magistrat |o--o{ ChangementJuge : "IdMagistratAncien"
    Magistrat |o--o{ ChangementJuge : "IdMagistratNouveau"
    rcs_Personne ||--o{ Magistrat : "IdPersonne"
    rcs_Identite ||--o{ Magistrat : "IdIdentite"
    rcs_Personne ||--o{ MandataireJudiciaire : "IdPersonne"
    rcs_Identite ||--o{ MandataireJudiciaire : "IdIdentite"
    ProcedureCollective |o--o{ EtablissementProcedure : "IdProcedure"
    Prevention |o--o{ EtablissementProcedure : "IdPrevention"
    DebiteurEtendu |o--o{ EtablissementProcedure : "IdDebiteurEtendu"
    ProcedureCollective |o--o| ChiffresProcedure : "IdProcedure"
    Prevention |o--o{ ChiffresProcedure : "IdPrevention"
    ProcedureCollective |o--o{ Evenement : "IdProcedure"
    Prevention |o--o{ Evenement : "IdPrevention"
    pcol_Instance |o--o{ Evenement : "IdInstance"
    pcol_Mesure |o--o{ Evenement : "IdMesure"
    pcol_OperationMesure |o--o{ Evenement : "IdOperationMesure"
    pcol_AppelAffaire |o--o{ EvenementEnAttente : "IdAppelDelibere"
    pcol_AppelAffaire |o--o{ EvenementEnAttente : "IdAppelPrononce"
    Evenement |o--o{ EvenementEnAttente : "IdEvenementCree"
    Evenement ||--o{ DepotProcedure : "IdEvenement"
    ProcedureCollective ||--o{ HistoriqueEtat : "IdProcedure"
    ProcedureCollective ||--o{ Creance : "IdProcedure"
    rcs_Identite ||--o{ Creance : "IdIdentite"
    pcol_Mandataire |o--o{ Creance : "IdMandataire"
    MandataireJudiciaire |o--o{ CreanceRecue : "IdMandataireJudiciaire"
    ProcedureCollective |o--o{ CreanceRecue : "IdProcedure"
    pcol_Audience |o--o{ CreanceRecue : "IdAudience"
    ProcedureCollective ||--o{ ElementActif : "IdProcedure"
    ProcedureCollective {
        int Id PK
        nvarchar NumeroProcedure UK
        int IdPersonne FK
        int IdDossier FK
        int IdIdentite FK
        int IdClient FK
        int IdPayeur FK
        int IdProcedureJointe FK
    }
    Prevention {
        int Id PK
        nvarchar NumeroPrevention UK
        int IdPersonne FK
        int IdDossier FK
        int IdIdentite FK
        int IdClient FK
        int IdPayeur FK
    }
    DebiteurEtendu {
        int Id PK
        int IdProcedure FK, UK
        int Ordre UK
        int IdPersonne FK
        int IdDossier FK
    }
    ActeurProcedure {
        int Id PK
        int IdProcedure FK, UK
        nvarchar Qualite UK
        int Ordre UK
        int IdPrevention FK
        int IdIdentite FK
    }
    OrganeProcedure {
        int Id PK
        int IdProcedure FK, UK
        nvarchar FonctionOrgane UK
        date DateDebut UK
        int IdPrevention FK
        int IdMagistrat FK
        int IdMandataireJudiciaire FK
    }
    ChangementJuge {
        int Id PK
        int IdDecision FK, UK
        int IdProcedure FK, UK
        int IdMagistratAncien FK
        int IdMagistratNouveau FK
    }
    Magistrat {
        int Id PK
        nvarchar Abrege UK
        int IdPersonne FK
        int IdIdentite FK
    }
    MandataireJudiciaire {
        int Id PK
        nvarchar Abrege UK
        int IdPersonne FK
        int IdIdentite FK
    }
    EtablissementProcedure {
        int Id PK
        int IdProcedure FK, UK
        int Ordre UK
        int IdPrevention FK
        int IdDebiteurEtendu FK
    }
    ChiffresProcedure {
        int Id PK
        int IdProcedure FK, UK
        int IdPrevention FK
    }
    Evenement {
        int Id PK
        nvarchar NumeroSource UK
        int IdProcedure FK
        int IdPrevention FK
        int IdInstance FK
        int IdMesure FK
        int IdOperationMesure FK
    }
    EvenementEnAttente {
        int Id PK
        int IdAppelAffaire UK
        nvarchar TypeEvenement UK
        int IdAppelDelibere FK
        int IdAppelPrononce FK
        int IdEvenementCree FK
    }
    DepotProcedure {
        int Id PK
        nvarchar NumeroDepot UK
        date DateDepot UK
        int IdEvenement FK
    }
    HistoriqueEtat {
        int Id PK
        int IdProcedure FK, UK
        date DateEtat UK
    }
    SuiteEtat {
        int Id PK
        nvarchar EtatAvant UK
        nvarchar EtatApres UK
    }
    EffetEtat {
        int Id PK
        nvarchar EtatProcedure UK
        int Rang UK
    }
    Creance {
        int Id PK
        int IdProcedure FK, UK
        int Ordre UK
        int IdIdentite FK
        int IdMandataire FK
    }
    CreanceRecue {
        int Id PK
        nvarchar NomFichier UK
        int Ordre UK
        int IdMandataireJudiciaire FK
        int IdProcedure FK
        int IdAudience FK
    }
    ElementActif {
        int Id PK
        int IdProcedure FK, UK
        int Ordre UK
    }
    TypeActeProcedure {
        int Id PK
        nvarchar Code UK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `pcol.ProcedureCollective` | une procédure ouverte contre un débiteur (`procedures.md`) | `NumeroProcedure` (un numéro de RIG_DEV sert deux fois : pas unique) | IdDossier → `rcs.Dossier`?, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`?, IdClient → `fac.Client`?, IdPayeur → `fac.Payeur`?, IdProcedureJointe → `pcol.ProcedureCollective`? | Etat ; TypeProcedure, RegimeOuverture, RegimeProcedure, Solution (deux), MotifCloture (deux), TypeActeProcedure, LienProcedure, CategorieTae ; EstNonDiffusable | DateOuverture, DateCessationPaiements, DateSolution, DateCloture |
| `pcol.Prevention` | une prévention des difficultés, confidentielle | `NumeroPrevention` | IdPersonne → `rcs.Personne`, IdDossier → `rcs.Dossier`?, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`?, IdClient → `fac.Client`?, IdPayeur → `fac.Payeur`? | TypePrevention, Solution, MotifCloture | DateOuverture, DateSolution, DateCloture |
| `pcol.DebiteurEtendu` | une personne à qui la procédure est étendue | `IdProcedure`, `Ordre` | IdProcedure → `pcol.ProcedureCollective`, IdPersonne → `rcs.Personne`, IdDossier → `rcs.Dossier`?, IdAdresse → `rcs.Adresse`? | LienProcedure | DateExtension |
| `pcol.ActeurProcedure` | une personne autour d'une procédure ou d'une prévention : dirigeant, entourage, intervenant | `IdProcedure`, `Qualite`, `Ordre` | IdProcedure → `pcol.ProcedureCollective`?, IdPrevention → `pcol.Prevention`?, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`? | Qualite bornée ; FonctionDirigeant, RoleEntourage, FonctionOrgane selon la qualité ; CHECK : procédure ou prévention | DateDebut, DateFin |
| `pcol.OrganeProcedure` | la nomination d'un juge-commissaire, d'un mandataire ou d'un administrateur dans une procédure ou une prévention | `IdProcedure`, `FonctionOrgane`, `DateDebut` | IdProcedure → `pcol.ProcedureCollective`?, IdPrevention → `pcol.Prevention`?, IdMagistrat → `pcol.Magistrat`?, IdMandataireJudiciaire → `pcol.MandataireJudiciaire`? | FonctionOrgane, TypeMission ; CHECK : procédure ou prévention, magistrat ou mandataire | DateDebut, DateFin |
| `pcol.ChangementJuge` | un remplacement de juge décidé, à appliquer après signature | `IdDecision`, `IdProcedure` | IdDecision → `pcol.Decision`, IdProcedure → `pcol.ProcedureCollective`, IdMagistratAncien → `pcol.Magistrat`?, IdMagistratNouveau → `pcol.Magistrat`? | Nature bornée | CreeLe, SigneLe |
| `pcol.Magistrat` | un juge ou un représentant du parquet | `Abrege` | IdPersonne → `rcs.Personne`, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`? | Statut (ref) ; EstParquet, EstActif, EstJugeCommissaire, EstJugePrevention | DateDebut, DateFin |
| `pcol.MandataireJudiciaire` | un mandataire ou un administrateur judiciaire | `Abrege` | IdPersonne → `rcs.Personne`, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`? | EstActif ; QualificationProfession | DateDebutCoffre |
| `pcol.EtablissementProcedure` | un établissement du débiteur tel que déclaré à l'ouverture | `IdProcedure`, `Ordre` | IdProcedure → `pcol.ProcedureCollective`?, IdPrevention → `pcol.Prevention`?, IdDebiteurEtendu → `pcol.DebiteurEtendu`?, IdAdresse → `rcs.Adresse`? | TypeAdresse, ModeExploitation, TypeOrigineFonds, CodeNaf | DateDebut, DateFin |
| `pcol.ChiffresProcedure` | les chiffres d'une procédure ou d'une prévention (salariés, actif, passif) | `IdProcedure` | IdProcedure → `pcol.ProcedureCollective`?, IdPrevention → `pcol.Prevention`? | TypeChiffre pour les chiffres libres ; CHECK : procédure ou prévention | montants decimal(19,4) |
| `pcol.Evenement` | un événement d'une procédure, d'une prévention, d'une instance ou d'une mesure | `NumeroSource` | IdProcedure → `pcol.ProcedureCollective`?, IdPrevention → `pcol.Prevention`?, IdInstance → `pcol.Instance`?, IdMesure → `pcol.Mesure`?, IdOperationMesure → `pcol.OperationMesure`? | TypeEvenement, FamilleEvenement ; EstSurvenu, EstDelaiExpire | DateEvenement, DateMinimale, DateMaximale, DateFixe |
| `pcol.EvenementEnAttente` | un événement préparé à l'audience, à créer une fois la décision prise | `IdAppelAffaire`, `TypeEvenement` | IdAppelDelibere → `pcol.AppelAffaire`?, IdAppelPrononce → `pcol.AppelAffaire`?, IdEvenementInstance → `pcol.Evenement`?, IdEvenementProcedure → `pcol.Evenement`?, IdCompte → `soc.Compte`? | TypeEvenement | TraiteLe |
| `pcol.DepotProcedure` | un dépôt numéroté au greffe pour une procédure | `NumeroDepot`, `DateDepot` | IdEvenement → `pcol.Evenement` | CategorieDepot | DateDepot |
| `pcol.HistoriqueEtat` | un état pris par une procédure à une date | `IdProcedure`, `DateEtat` | IdProcedure → `pcol.ProcedureCollective` | EtatProcedure | DateEtat, CreeLe |
| `pcol.SuiteEtat` | un passage permis d'un état à un autre | `EtatAvant`, `EtatApres` | — | EtatProcedure (deux fois) ; EstParDefaut | — |
| `pcol.EffetEtat` | ce qu'un état entraîne : type de décision, événement, acte | `EtatProcedure` | — | EtatProcedure, TypeDecision, TypeEvenement (selon le débiteur : inscrit, non inscrit, morale, physique), TypeActeProcedure ; modalités bornées | — |
| `pcol.Creance` | une créance déclarée et son créancier | `IdProcedure`, `Ordre` | IdProcedure → `pcol.ProcedureCollective`, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`?, IdMandataire → `pcol.Mandataire`? | EtatCreance, ModePresentation ; EstRejetee | EnvoyeeLe ; montants admis decimal(19,4) |
| `pcol.CreanceRecue` | une créance reçue d'un mandataire, telle que reçue, avant contrôle | `NomFichier`, `Ordre` | IdMandataireJudiciaire → `pcol.MandataireJudiciaire`?, IdProcedure → `pcol.ProcedureCollective`?, IdAudience → `pcol.Audience`? | EtatCreance, TypeClassement ; EstContestee | RecueLe, DateActe |
| `pcol.ElementActif` | un bien à céder dans une procédure | `IdProcedure`, `Ordre` | IdProcedure → `pcol.ProcedureCollective` | EstCede | DateLimite, DateDecision ; montants decimal(19,4) |
| `pcol.TypeActeProcedure` | un type d'acte qui saisit le tribunal | `Code` | — | liste de codes, plus RoleDemandeur | — |
| `pcol.RoleProcedure` | la qualité de qui demande un acte (débiteur, créancier, mandataire), sous laquelle l'écran le range | `Code` | — | liste de codes, plus Ordre et Entites | — |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `pcol.ActeurProcedure` | `DIRIGEANT_PC`, `ENTOURAGE_PC`, `INTERVENANT_PC` | Dirigeants, entourage et intervenants d'une procédure : trois tables de même forme (rang, personne, adresse, rôle, dates, contact), une seule avec sa qualité. | 12 |
| `pcol.OrganeProcedure` | `GERER_PC`, `ETRE_JUGE_COMM` | Mandataire judiciaire ou juge-commissaire nommé dans une procédure : mêmes colonnes (fonction, début, fin, fin de mission) dans deux tables. | 19 |
| `pcol.Magistrat` | `JUGE`, `PARQUETIER` | Juge et parquetier : 18 des 19 colonnes du second sont dans le premier. Une ligne = un magistrat, avec ses fonctions. | 29 |
| `pcol.MandataireJudiciaire` | `MANDATAIRE_PC` | Une ligne = un professionnel nommé par le tribunal, 23 lecteurs ; son nom et son adresse vont dans Identite et Adresse. | 23 |
| `pcol.ChiffresProcedure` | `CHIFFRES_PC`, `AUTRE_CHIFFRE` | Chiffre complémentaire d'une procédure, vide dans RIG_DEV ; rejoint les chiffres de la procédure (un lecteur). | 5 |
| `pcol.Evenement` | `EVENEMENT_PROCEDURE` | Table saine : une ligne = un événement d'une procédure, d'une instance, d'une prévention ou d'une mesure, 52 lecteurs. Les colonnes de la GED vont dans doc. | 52 |
| `pcol.Creance` | `CREANCE_PC`, `CREANCIER_PC` | La créance et son créancier, une ligne pour une (155 107 pour 155 107) dans deux tables : une seule. | 8 |
| `pcol.RoleProcedure` | `LIEN_CODEACTEPROCE_ENTITEPC` | Les 16 groupes sous lesquels l'écran range les 65 types d'acte : une liste à elle, que le type d'acte nomme (RoleDemandeur). | 2 |

### 4.8 Instances, parties et décisions

```mermaid
erDiagram
    rcs_Affaire |o--o{ Instance : "IdAffaire"
    pcol_ProcedureCollective |o--o{ Instance : "IdProcedure"
    pcol_Prevention |o--o{ Instance : "IdPrevention"
    pcol_Creance |o--o{ Instance : "IdCreance"
    pcol_Magistrat |o--o{ Instance : "IdMagistrat"
    DossierJudiciaire |o--o{ Instance : "IdDossierJudiciaire"
    Instance |o--o{ Instance : "IdInstancePrincipale"
    Instance ||--o{ InstanceMagistrat : "IdInstance"
    pcol_Magistrat ||--o{ InstanceMagistrat : "IdMagistrat"
    Instance ||--o{ Partie : "IdInstance"
    rcs_Identite ||--o{ Partie : "IdIdentite"
    rcs_Dossier |o--o{ Partie : "IdDossier"
    fac_Client |o--o{ Partie : "IdClient"
    Partie ||--o{ Representation : "IdPartie"
    Mandataire ||--o{ Representation : "IdMandataire"
    rcs_Personne ||--o{ Mandataire : "IdPersonne"
    rcs_Identite ||--o{ Mandataire : "IdIdentite"
    fac_Client |o--o{ Mandataire : "IdClient"
    edi_StructureAvocat |o--o{ Mandataire : "IdStructureAvocat"
    Instance ||--o{ ReponseDefendeur : "IdInstance"
    Instance ||--o{ ChefDemande : "IdInstance"
    ChefDemande ||--o| ChefDecision : "IdChefDemande"
    Decision |o--o{ ChefDecision : "IdDecision"
    Instance ||--o{ Decision : "IdInstance"
    pcol_AppelAffaire |o--o{ Decision : "IdAppelPrononce"
    pcol_AppelAffaire |o--o{ Decision : "IdAppelDelibere"
    pcol_Magistrat |o--o{ Decision : "IdMagistrat"
    ref_GreffierAssermente |o--o{ Decision : "IdGreffier"
    Decision ||--o{ Annotation : "IdDecision"
    Decision ||--o| Occultation : "IdDecision"
    Occultation ||--o{ MotOcculte : "IdOccultation"
    Decision ||--o{ VoieRecours : "IdDecision"
    ref_Juridiction |o--o{ VoieRecours : "IdJuridiction"
    Decision ||--o{ DestinataireDecision : "IdDecision"
    Instance |o--o{ Note : "IdInstance"
    Decision |o--o{ Note : "IdDecision"
    pcol_ProcedureCollective |o--o{ Note : "IdProcedure"
    pcol_Prevention |o--o{ Note : "IdPrevention"
    Instance ||--o{ EtapeCalendrier : "IdInstance"
    Instance {
        int Id PK
        nvarchar NumeroRole UK
        int IdAffaire FK
        int IdProcedure FK
        int IdPrevention FK
        int IdCreance FK
        int IdMagistrat FK
        int IdDossierJudiciaire FK
        int IdInstancePrincipale FK
    }
    DossierJudiciaire {
        int Id PK
        nvarchar Numero UK
    }
    InstanceMagistrat {
        int Id PK
        int IdInstance FK, UK
        int Ordre UK
        int IdMagistrat FK
    }
    Partie {
        int Id PK
        int IdInstance FK, UK
        nvarchar QualitePartie UK
        int Ordre UK
        int IdIdentite FK
        int IdDossier FK
        int IdClient FK
    }
    Representation {
        int Id PK
        int IdPartie FK, UK
        nvarchar Qualite UK
        int IdMandataire FK
    }
    Mandataire {
        int Id PK
        nvarchar Abrege UK
        nvarchar NumeroCnbf UK
        int IdPersonne FK
        int IdIdentite FK
        int IdClient FK
        int IdStructureAvocat FK
    }
    ReponseDefendeur {
        int Id PK
        int IdInstance FK, UK
        int Ordre UK
    }
    ChefDemande {
        int Id PK
        int IdInstance FK, UK
        int Ordre UK
    }
    ChefDecision {
        int Id PK
        int IdChefDemande FK, UK
        int IdDecision FK
    }
    Decision {
        int Id PK
        nvarchar NumeroRepertoire UK
        int IdInstance FK
        int IdAppelPrononce FK
        int IdAppelDelibere FK
        int IdMagistrat FK
        int IdGreffier FK
    }
    Annotation {
        int Id PK
        int IdDecision FK, UK
        date DateAnnotation UK
    }
    Occultation {
        int Id PK
        int IdDecision FK, UK
    }
    MotOcculte {
        int Id PK
        int IdOccultation FK, UK
        nvarchar Mot UK
    }
    VoieRecours {
        int Id PK
        int IdDecision FK, UK
        int Ordre UK
        int IdJuridiction FK
    }
    DestinataireDecision {
        int Id PK
        int IdDecision FK, UK
        int Ordre UK
    }
    Note {
        int Id PK
        int IdV2 UK
        int IdInstance FK
        int IdDecision FK
        int IdProcedure FK
        int IdPrevention FK
    }
    EtapeCalendrier {
        int Id PK
        int IdInstance FK, UK
        int Ordre UK
    }
    ModeleCalendrier {
        int Id PK
        nvarchar Calendrier UK
        nvarchar NumeroEtape UK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `pcol.Instance` | une affaire portée devant le tribunal | `NumeroRole` | IdAffaire → `rcs.Affaire`?, IdProcedure → `pcol.ProcedureCollective`?, IdPrevention → `pcol.Prevention`?, IdCreance → `pcol.Creance`?, IdMagistrat → `pcol.Magistrat`?, IdDossierJudiciaire → `pcol.DossierJudiciaire`?, IdInstancePrincipale → `pcol.Instance`? | TypeAffaire, NatureAffaire, NatureParticuliere, TypeActeProcedure, OrigineInstance ; Etat | DateEnrolement, DateActe, DateSaisine, DateJonction |
| `pcol.DossierJudiciaire` | un dossier qui réunit plusieurs instances | `Numero` | — | — | — |
| `pcol.InstanceMagistrat` | un magistrat chargé d'une instance | `IdInstance`, `Ordre` | IdInstance → `pcol.Instance`, IdMagistrat → `pcol.Magistrat` | Qualite bornée | — |
| `pcol.Partie` | la place d'une personne dans une instance, sous le nom et l'adresse portés aux actes | `IdInstance`, `QualitePartie`, `Ordre` | IdInstance → `pcol.Instance`, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`?, IdDossier → `rcs.Dossier`?, IdClient → `fac.Client`? | QualitePartie, ModePresentation, PresenceJugement, ModeDelivrance ; aide juridictionnelle | DateActe |
| `pcol.Representation` | un avocat ou un représentant d'une partie | `IdPartie`, `Qualite` | IdPartie → `pcol.Partie`, IdMandataire → `pcol.Mandataire` | Qualite : Postulant, Plaidant ; PresenceJugement | — |
| `pcol.Mandataire` | un avocat ou un représentant connu du greffe | `Abrege`, `NumeroCnbf` | IdPersonne → `rcs.Personne`, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`?, IdClient → `fac.Client`?, IdStructureAvocat → `edi.StructureAvocat`? | EstActif ; QualificationProfession | — |
| `pcol.ReponseDefendeur` | une position du défendeur dans une instance | `IdInstance`, `Ordre` | IdInstance → `pcol.Instance` | TypeReponse | — |
| `pcol.ChefDemande` | une somme ou une mesure demandée | `IdInstance`, `Ordre` | IdInstance → `pcol.Instance` | TypeChef, TypeInteret | DateDebutInteret, DateFinInteret ; Montant decimal(19,4), Taux |
| `pcol.ChefDecision` | ce que la décision accorde sur un chef de demande | `IdChefDemande` | IdChefDemande → `pcol.ChefDemande`, IdDecision → `pcol.Decision`? | SensDecision, TypeInteret | Montant decimal(19,4), Taux |
| `pcol.Decision` | une décision rendue ou attendue dans une instance | `NumeroRepertoire` | IdInstance → `pcol.Instance`, IdAppelPrononce → `pcol.AppelAffaire`?, IdAppelDelibere → `pcol.AppelAffaire`?, IdMagistrat → `pcol.Magistrat`?, IdGreffier → `ref.GreffierAssermente`? | TypeDecision, SensDecision, AvantDireDroit, Contradictoire, ExecutionProvisoire ; EtatRedaction, EtatStabilite, EtatDiffusion, Ressort bornés | DatePrevue, DateDecision |
| `pcol.Annotation` | une annotation portée sur une décision | `IdDecision`, `DateAnnotation` | IdDecision → `pcol.Decision` | Nature | DateAnnotation |
| `pcol.Occultation` | ce qu'il faut masquer avant de publier une décision | `IdDecision` | IdDecision → `pcol.Decision` | onze cases à cocher (bit) | — |
| `pcol.MotOcculte` | un mot à masquer | `IdOccultation`, `Mot` | IdOccultation → `pcol.Occultation` | AMasquer | — |
| `pcol.VoieRecours` | un recours contre une décision | `IdDecision`, `Ordre` | IdDecision → `pcol.Decision`, IdJuridiction → `ref.Juridiction`? | TypeRecours, SensDecision, QualiteJuridiction | DateActe, DateReception, DateDecision |
| `pcol.DestinataireDecision` | un destinataire ajouté à la main sur une décision, adresse figée | `IdDecision`, `Ordre` | IdDecision → `pcol.Decision` | Nature ; PresenceJugement | — |
| `pcol.Note` | une note sur une instance, une décision, une procédure ou une prévention (une seule) | `IdV2` | IdInstance → `pcol.Instance`?, IdDecision → `pcol.Decision`?, IdProcedure → `pcol.ProcedureCollective`?, IdPrevention → `pcol.Prevention`? | EstDiffusable ; Origine | DateNote |
| `pcol.EtapeCalendrier` | une étape du calendrier d'une instance | `IdInstance`, `Ordre` | IdInstance → `pcol.Instance` | TypeEtapeCalendrier | DateEtape |
| `pcol.ModeleCalendrier` | une étape type d'un calendrier, avec son délai | `Calendrier`, `NumeroEtape` | — | Calendrier, TypeEtapeCalendrier, TypeClassement, TypeEvenement, Chambre, Section | — |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `pcol.Partie` | `PARTIE` | 1 047 801 parties pour 443 572 couples nom-SIREN-adresse distincts : la personne et son nom sortent, la place au procès reste. Les deux avocats (postulant, plaidant) passent dans Representation. | 33 |
| `pcol.Mandataire` | `MANDATAIRE` | Avocats et représentants (83 039 pour 52 604 noms) : le nom sort, le numéro CNBF et l'activité restent. | 11 |
| `pcol.Decision` | `DECISION_JUDICIAIRE` | Table saine : une ligne = une décision, 43 lecteurs. Les colonnes de la GED vont dans doc. | 43 |

### 4.9 Audiences, mesures et statistiques

```mermaid
erDiagram
    pcol_Magistrat |o--o{ Audience : "IdMagistrat"
    ref_GreffierAssermente |o--o{ Audience : "IdGreffier"
    Audience ||--o{ Composition : "IdAudience"
    ref_GreffierAssermente |o--o{ Composition : "IdGreffier"
    pcol_Magistrat |o--o{ Composition : "IdParquet"
    Composition ||--o{ Siege : "IdComposition"
    pcol_Magistrat ||--o{ Siege : "IdMagistrat"
    pcol_Instance ||--o{ AppelAffaire : "IdInstance"
    Audience ||--o{ AppelAffaire : "IdAudience"
    Composition |o--o{ AppelAffaire : "IdComposition"
    pcol_Instance ||--o{ Mesure : "IdInstance"
    pcol_Decision |o--o{ Mesure : "IdDecision"
    pcol_Magistrat |o--o{ Mesure : "IdMagistrat"
    Mesure ||--o{ ParticipantMesure : "IdMesure"
    Expert |o--o{ ParticipantMesure : "IdExpert"
    rcs_Identite ||--o{ ParticipantMesure : "IdIdentite"
    rcs_Personne ||--o{ Expert : "IdPersonne"
    rcs_Identite ||--o{ Expert : "IdIdentite"
    Mesure ||--o{ OperationMesure : "IdMesure"
    pcol_Partie |o--o{ OperationMesure : "IdPartie"
    ParticipantMesure |o--o{ OperationMesure : "IdParticipant"
    fac_Banque |o--o{ OperationMesure : "IdBanque"
    OperationMesure |o--o{ OperationMesure : "IdOperationLiee"
    RubriqueStatistique ||--o{ ControleRubrique : "IdRubrique"
    Audience {
        int Id PK
        date DateAudience UK
        time Heure UK
        nvarchar Chambre UK
        nvarchar Cabinet UK
        int IdMagistrat FK
        int IdGreffier FK
    }
    Composition {
        int Id PK
        int IdAudience FK, UK
        int Ordre UK
        int IdGreffier FK
        int IdParquet FK
    }
    Siege {
        int Id PK
        int IdComposition FK, UK
        int Ordre UK
        int IdMagistrat FK
    }
    AppelAffaire {
        int Id PK
        int IdAudience FK, UK
        nvarchar NumeroAppel UK
        int IdInstance FK
        int IdComposition FK
    }
    Mesure {
        int Id PK
        nvarchar NumeroMesure UK
        int IdInstance FK
        int IdDecision FK
        int IdMagistrat FK
    }
    ParticipantMesure {
        int Id PK
        int IdMesure FK, UK
        int Ordre UK
        int IdExpert FK
        int IdIdentite FK
    }
    Expert {
        int Id PK
        nvarchar Abrege UK
        int IdPersonne FK
        int IdIdentite FK
    }
    OperationMesure {
        int Id PK
        int IdMesure FK, UK
        date DateOperation UK
        int IdPartie FK
        int IdParticipant FK
        int IdBanque FK
        int IdOperationLiee FK
    }
    TypeOperationMesure {
        int Id PK
        nvarchar Code UK
    }
    RubriqueStatistique {
        int Id PK
        nvarchar Code UK
    }
    ControleRubrique {
        int Id PK
        int IdRubrique FK, UK
        nvarchar Table UK
        nvarchar Colonne UK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `pcol.Audience` | une audience ou un cabinet à une date et une heure | `DateAudience`, `Heure`, `Chambre`, `Cabinet` | IdMagistrat → `pcol.Magistrat`?, IdGreffier → `ref.GreffierAssermente`? | TypeAudience, Chambre, Section, Cabinet, TypeClassement ; EtatAudience, EtatCabinet bornés ; EstPublique | DateAudience, Heure, DebutReel |
| `pcol.Composition` | une formation du tribunal pour une audience | `IdAudience`, `Ordre` | IdAudience → `pcol.Audience`, IdGreffier → `ref.GreffierAssermente`?, IdParquet → `pcol.Magistrat`? | EstParDefaut | — |
| `pcol.Siege` | un magistrat qui siège dans une composition | `IdComposition`, `Ordre` | IdComposition → `pcol.Composition`, IdMagistrat → `pcol.Magistrat` | Titre borné : président, assesseur | — |
| `pcol.AppelAffaire` | une instance appelée à une audience | `IdAudience`, `NumeroAppel` | IdInstance → `pcol.Instance`, IdAudience → `pcol.Audience`, IdComposition → `pcol.Composition`? | TypeClassement, TypePlumitif ; EtatPreparation borné | HeureAppel |
| `pcol.Mesure` | une mesure d'instruction ordonnée (expertise) | `NumeroMesure` | IdInstance → `pcol.Instance`, IdDecision → `pcol.Decision`?, IdMagistrat → `pcol.Magistrat`? | TypeMesure ; Etat borné | DateOuverture, dates limites, DateDepotRapport, DateCloture |
| `pcol.ParticipantMesure` | un expert ou un sachant désigné dans une mesure | `IdMesure`, `Ordre` | IdMesure → `pcol.Mesure`, IdExpert → `pcol.Expert`?, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`? | TypeParticipant ; EstActif | DateReponse |
| `pcol.Expert` | un expert de la liste du tribunal | `Abrege` | IdPersonne → `rcs.Personne`, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`? | EstActif, EstInscritCour, EstInscritCassation | — |
| `pcol.OperationMesure` | une consignation, une provision ou un paiement d'une mesure | `IdMesure`, `DateOperation` | IdMesure → `pcol.Mesure`, IdPartie → `pcol.Partie`?, IdParticipant → `pcol.ParticipantMesure`?, IdBanque → `fac.Banque`?, IdOperationLiee → `pcol.OperationMesure`? | TypeOperationMesure ; EstAcquittee | DateOperation, DateLimite, DatePointage ; montants decimal(19,4) |
| `pcol.TypeOperationMesure` | un type d'opération d'une mesure | `Code` | — | liste de codes | — |
| `pcol.RubriqueStatistique` | une rubrique des statistiques du Conseil national des greffiers | `Code` | — | — | — |
| `pcol.ControleRubrique` | un contrôle de saisie qu'impose une rubrique | `IdRubrique`, `Table`, `Colonne` | IdRubrique → `pcol.RubriqueStatistique` | EstObligatoire | — |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `pcol.ParticipantMesure` | `PARTICIPANT` | Une ligne = un expert ou sachant désigné dans une mesure ; 526 viennent de la liste des experts. | 3 |
| `pcol.Expert` | `EXPERT` | Une ligne = un expert de la liste du tribunal, avec ses spécialités. | 2 |
| `pcol.TypeOperationMesure` | `TYPE_OPERATION_MESURE` | Liste vide au même usage que TYPE_OPERATION : une seule liste, son lecteur suit. | 1 |

### 4.10 Clients et tarifs

```mermaid
erDiagram
    rcs_Personne ||--o{ Client : "IdPersonne"
    rcs_Identite ||--o{ Client : "IdIdentite"
    Client ||--o{ ClientAdresse : "IdClient"
    Client ||--o{ ClientContact : "IdClient"
    Client ||--o{ SoldeClient : "IdClient"
    Client ||--o{ Payeur : "IdClient"
    rcs_Identite ||--o{ Payeur : "IdIdentite"
    pcol_MandataireJudiciaire |o--o{ Payeur : "IdMandataireJudiciaire"
    GroupeArticle ||--o{ Article : "IdGroupeArticle"
    fac_CategorieArticle |o--o{ Article : "IdCategorieArticle"
    Article ||--o{ ArticleComposant : "IdArticle"
    Article ||--o{ ArticleComposant : "IdArticleCompris"
    Article ||--o{ ArticleVentilation : "IdArticle"
    fac_CategorieArticle ||--o{ ArticleVentilation : "IdCategorieArticle"
    TauxTva ||--o{ GroupeArticle : "IdTauxTva"
    fac_Compte |o--o{ GroupeArticle : "IdCompte"
    PeriodeTarif ||--o{ CorrespondanceArticle : "IdPeriodeTarif"
    Client {
        int Id PK
        nvarchar Abrege UK
        int IdPersonne FK
        int IdIdentite FK
    }
    ClientAdresse {
        int Id PK
        int IdClient FK, UK
        nvarchar TypeAdresse UK
    }
    ClientContact {
        int Id PK
        int IdClient FK, UK
        nvarchar Nom UK
    }
    SoldeClient {
        int Id PK
        int IdClient FK, UK
        date DateSolde UK
    }
    Payeur {
        int Id PK
        int IdClient FK, UK
        nvarchar Abrege UK
        int IdIdentite FK
        int IdMandataireJudiciaire FK
    }
    Article {
        int Id PK
        nvarchar CodeArticle UK
        date DateApplication UK
        int IdGroupeArticle FK
        int IdCategorieArticle FK
    }
    ArticleComposant {
        int Id PK
        int IdArticle FK, UK
        int IdArticleCompris FK, UK
    }
    ArticleVentilation {
        int Id PK
        int IdArticle FK, UK
        int IdCategorieArticle FK, UK
    }
    GroupeArticle {
        int Id PK
        nvarchar Libelle UK
        int IdTauxTva FK
        int IdCompte FK
    }
    TauxTva {
        int Id PK
        nvarchar Code UK
        date DateApplication UK
    }
    PeriodeTarif {
        int Id PK
        date DateDebut UK
    }
    CorrespondanceArticle {
        int Id PK
        nvarchar CodeArticle UK
        int IdPeriodeTarif FK, UK
    }
    ArticleParEvenement {
        int Id PK
        nvarchar TypeEvenement UK
        nvarchar CodeArticle UK
    }
    ReglageFacturation {
        int Id PK
        nvarchar Code UK
        date DateEffet UK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `fac.Client` | un compte client | `Abrege` | IdIdentite → `rcs.Identite` (qui dit la personne), IdCompte → `soc.Compte`? | Statut borné ; GroupeClient, ModePaiement ; EstComptePc, EstCompteWeb, EstAssujettiTva | ModifieLe |
| `fac.ClientAdresse` | une adresse d'un client | `IdClient`, `TypeAdresse` | IdClient → `fac.Client`, IdAdresse → `rcs.Adresse` | TypeAdresse ; EstParDefaut | — |
| `fac.ClientContact` | une personne à joindre chez un client | `IdClient`, `Nom` | IdClient → `fac.Client` | — | — |
| `fac.SoldeClient` | un solde de client arrêté à une date | `IdClient`, `DateSolde` | IdClient → `fac.Client`, IdCompte → `soc.Compte`? | — | DateSolde ; Montant decimal(19,4) |
| `fac.Payeur` | celui qui paie pour un client | `IdClient`, `Abrege` | IdClient → `fac.Client`, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`?, IdMandataireJudiciaire → `pcol.MandataireJudiciaire`? | EstPrincipal, EstActif | CreeLe |
| `fac.Article` | un article vendu à un prix, applicable à partir d'une date | `CodeArticle`, `DateApplication` | IdGroupeArticle → `fac.GroupeArticle`, IdCategorieArticle → `fac.CategorieArticle`? | Statut borné | DateApplication ; PrixUnitaire decimal(19,4) |
| `fac.ArticleComposant` | un article compris dans un autre | `IdArticle`, `IdArticleCompris` | IdArticle → `fac.Article`, IdArticleCompris → `fac.Article` | — | — |
| `fac.ArticleVentilation` | la part d'un article imputée à une catégorie | `IdArticle`, `IdCategorieArticle` | IdArticle → `fac.Article`, IdCategorieArticle → `fac.CategorieArticle` | — | Taux decimal(9,4) |
| `fac.GroupeArticle` | un groupe d'articles et son compte de vente | `Libelle` | IdTauxTva → `fac.TauxTva`, IdCompte → `fac.Compte`? | — | — |
| `fac.TauxTva` | un taux de TVA et sa date d'application | `Code`, `DateApplication` | — | — | DateApplication ; Taux decimal(5,2) |
| `fac.PeriodeTarif` | une période de tarif | `DateDebut` | — | — | DateDebut, DateFin |
| `fac.CorrespondanceArticle` | l'article qui en remplace un autre sur une période | `CodeArticle`, `IdPeriodeTarif` | IdPeriodeTarif → `fac.PeriodeTarif` | — | DateDebut, DateFin |
| `fac.ArticleParEvenement` | un article facturé d'office par un événement de procédure | `TypeEvenement`, `CodeArticle` | — | TypeEvenement | — |
| `fac.ReglageFacturation` | un réglage de facturation à partir d'une date | `Code`, `DateEffet` | — | — | DateEffet |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `fac.Client` | `CLIENT` | Une ligne = un compte client. Son nom devient une identité ; 6 093 portent un SIREN, donc une Personne commune avec le registre. Le mot de passe ne passe pas. | 55 |
| `fac.ClientAdresse` | `CLIENT_ADRESSE` | Le texte de l'adresse doublonne l'adresse partagée ; quand ils diffèrent (ville : 59 129 lignes), c'est le texte du client qui fait foi et crée une adresse. | 22 |
| `fac.Payeur` | `PAYEUR` | Une ligne = celui qui paie pour un client ; nom et adresse à leur place. | 15 |

Fait au lot 23, écarts compris : [facturation.md](facturation.md).

### 4.11 Factures, encaissements, Trésor

```mermaid
erDiagram
    fac_Client |o--o{ Facture : "IdClient"
    fac_Payeur |o--o{ Facture : "IdPayeur"
    rcs_Demande |o--o{ Facture : "IdDemande"
    Facture |o--o{ LigneFacture : "IdFacture"
    rcs_Affaire ||--o{ LigneFacture : "IdAffaire"
    fac_Client |o--o{ LigneFacture : "IdClient"
    pcol_Instance |o--o{ LigneFacture : "IdInstance"
    pcol_ProcedureCollective |o--o{ LigneFacture : "IdProcedure"
    rcs_Arrivee |o--o{ Encaissement : "IdArrivee"
    Banque |o--o{ Encaissement : "IdBanque"
    Encaissement ||--o{ Ventilation : "IdEncaissement"
    rcs_Affaire ||--o{ Ventilation : "IdAffaire"
    fac_Client ||--o{ Ventilation : "IdClient"
    fac_Payeur |o--o{ Ventilation : "IdPayeur"
    rcs_Affaire |o--o{ Lettrage : "IdAffaire"
    fac_Client ||--o{ Lettrage : "IdClient"
    Facture |o--o{ Lettrage : "IdFacture"
    Ventilation |o--o{ Lettrage : "IdVentilation"
    fac_Client |o--o{ EncaissementRejete : "IdClient"
    rcs_Affaire |o--o{ EncaissementRejete : "IdAffaire"
    Banque |o--o{ EncaissementRejete : "IdBanque"
    Encaissement |o--o{ PaiementEnLigne : "IdEncaissement"
    Ventilation |o--o{ PaiementEnLigne : "IdVentilation"
    Facture ||--o{ RelanceFacture : "IdFacture"
    fac_Client |o--o{ RelanceFacture : "IdClient"
    Facture |o--o{ RelanceFacture : "IdFactureFrais"
    edi_Edition |o--o{ RelanceFacture : "IdEdition"
    rcs_Demande ||--o| FraisAFacturer : "IdDemande"
    rcs_Dossier |o--o{ FraisAFacturer : "IdDossier"
    Facture |o--o{ FraisAFacturer : "IdFacture"
    Encaissement |o--o{ ReversementInpi : "IdEncaissement"
    rcs_Demande |o--o{ ReversementInpi : "IdDemande"
    Banque |o--o{ ModePaiement : "IdBanque"
    DemandeTresor ||--o{ LigneDemandeTresor : "IdDemandeTresor"
    pcol_Decision |o--o{ LigneDemandeTresor : "IdDecision"
    pcol_Instance |o--o{ LigneDemandeTresor : "IdInstance"
    pcol_ProcedureCollective |o--o{ LigneDemandeTresor : "IdProcedure"
    LigneDemandeTresor ||--o{ FactureDemandeTresor : "IdLigneDemandeTresor"
    Facture ||--o{ FactureDemandeTresor : "IdFacture"
    Ventilation |o--o{ FactureDemandeTresor : "IdVentilation"
    LigneDemandeTresor ||--o{ PaiementTresor : "IdLigneDemandeTresor"
    Ventilation ||--o{ PaiementTresor : "IdVentilation"
    DemandeTresor ||--o{ EditionDemandeTresor : "IdDemandeTresor"
    edi_Edition ||--o{ EditionDemandeTresor : "IdEdition"
    Facture {
        int Id PK
        nvarchar NumeroFacture UK
        int IdClient FK
        int IdPayeur FK
        int IdDemande FK
    }
    LigneFacture {
        int Id PK
        int IdFacture FK, UK
        int Ordre UK
        int IdAffaire FK
        int IdClient FK
        int IdInstance FK
        int IdProcedure FK
    }
    EnteteFacture {
        int Id PK
        date DateDebut UK
    }
    Encaissement {
        int Id PK
        int IdArrivee FK
        int IdBanque FK
    }
    Ventilation {
        int Id PK
        int IdEncaissement FK, UK
        int IdAffaire FK, UK
        int IdClient FK
        int IdPayeur FK
    }
    Lettrage {
        int Id PK
        int IdFacture FK, UK
        int IdVentilation FK, UK
        int IdAffaire FK
        int IdClient FK
    }
    EncaissementRejete {
        int Id PK
        nvarchar Sens UK
        nvarchar NumeroTitre UK
        int IdClient FK
        int IdAffaire FK
        int IdBanque FK
    }
    PaiementEnLigne {
        int Id PK
        nvarchar NumeroTransaction UK
        int IdEncaissement FK
        int IdVentilation FK
    }
    RelanceFacture {
        int Id PK
        int IdFacture FK, UK
        int Niveau UK
        int IdClient FK
        int IdFactureFrais FK
        int IdEdition FK
    }
    FraisAFacturer {
        int Id PK
        int IdDemande FK, UK
        int IdDossier FK
        int IdFacture FK
    }
    ReversementInpi {
        int Id PK
        nvarchar IdentifiantPaiement UK
        int IdEncaissement FK
        int IdDemande FK
    }
    ProvisionReprise {
        int Id PK
        nvarchar NumeroTitre UK
    }
    Banque {
        int Id PK
        nvarchar Usage UK
        nvarchar Code UK
    }
    ModePaiement {
        int Id PK
        nvarchar Code UK
        int IdBanque FK
    }
    DemandeTresor {
        int Id PK
        nvarchar Nature UK
        nvarchar Numero UK
    }
    LigneDemandeTresor {
        int Id PK
        int IdDemandeTresor FK, UK
        int IdDecision FK, UK
        int IdInstance FK
        int IdProcedure FK
    }
    FactureDemandeTresor {
        int Id PK
        int IdLigneDemandeTresor FK, UK
        int IdFacture FK, UK
        int IdVentilation FK
    }
    PaiementTresor {
        int Id PK
        int IdLigneDemandeTresor FK, UK
        int IdVentilation FK, UK
    }
    EditionDemandeTresor {
        int Id PK
        int IdDemandeTresor FK, UK
        int IdEdition FK, UK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `fac.Facture` | une facture ou un avoir, avec le nom et l'adresse facturés écrits dessus | `NumeroFacture` | IdClient → `fac.Client`?, IdPayeur → `fac.Payeur`?, IdDemande → `rcs.Demande`?, IdCompte → `soc.Compte`? | TypePiece : Facture, Avoir ; NiveauRelance ; SignatureV2 gardée | DateFacture, DateComptabilisation ; MontantTtc, MontantTva decimal(19,4) |
| `fac.LigneFacture` | une prestation facturée ou à facturer | `IdFacture`, `Ordre` | IdFacture → `fac.Facture`?, IdAffaire → `rcs.Affaire`, IdClient → `fac.Client`?, IdInstance → `pcol.Instance`?, IdProcedure → `pcol.ProcedureCollective`? | CodeArticle ; EstProvisionnelle | CreeLe ; montants HT, TTC, débours decimal(19,4) |
| `fac.EnteteFacture` | l'en-tête légal du greffe à partir d'une date | `DateDebut` | — | — | DateDebut |
| `fac.Encaissement` | un paiement reçu | — | IdArrivee → `rcs.Arrivee`?, IdBanque → `fac.Banque`?, IdCompte → `soc.Compte`? | ModePaiement ; EstRemis | DateEncaissement, DateComptabilisation ; Montant decimal(19,4) |
| `fac.Ventilation` | la part d'un encaissement versée à une affaire | `IdEncaissement`, `IdAffaire` | IdEncaissement → `fac.Encaissement`, IdAffaire → `rcs.Affaire`, IdClient → `fac.Client`, IdPayeur → `fac.Payeur`? | — | DateVentilation ; Montant decimal(19,4) |
| `fac.Lettrage` | le rapprochement d'une facture et d'un paiement | `IdFacture`, `IdVentilation` | IdAffaire → `rcs.Affaire`?, IdClient → `fac.Client`, IdFacture → `fac.Facture`?, IdVentilation → `fac.Ventilation`? | — | DateLettrage ; montants decimal(19,4) |
| `fac.EncaissementRejete` | un paiement émis ou reçu qui a échoué | `Sens`, `NumeroTitre` | IdClient → `fac.Client`?, IdAffaire → `rcs.Affaire`?, IdBanque → `fac.Banque`? | Sens : Emis, Recu | CreeLe ; Montant decimal(19,4) |
| `fac.PaiementEnLigne` | un paiement par carte et la réponse de la banque | `NumeroTransaction` | IdEncaissement → `fac.Encaissement`?, IdVentilation → `fac.Ventilation`? | Resultat | PayeLe ; Montant decimal(19,4) |
| `fac.RelanceFacture` | une relance d'une facture impayée | `IdFacture`, `Niveau` | IdFacture → `fac.Facture`, IdClient → `fac.Client`?, IdFactureFrais → `fac.Facture`?, IdEdition → `edi.Edition`?, IdCompte → `soc.Compte`? | Etat, ModeEnvoi | RelanceeLe, AnnuleeLe |
| `fac.FraisAFacturer` | des frais de réclamation ou de refus à facturer | `IdDemande` | IdDemande → `rcs.Demande`, IdDossier → `rcs.Dossier`?, IdFacture → `fac.Facture`? | Etat borné, ModeEnvoi | CreeLe |
| `fac.ReversementInpi` | un reversement reçu de l'INPI | `IdentifiantPaiement` | IdEncaissement → `fac.Encaissement`?, IdDemande → `rcs.Demande`? | Etat borné | DateReversement ; montants decimal(19,4) |
| `fac.ProvisionReprise` | une provision reprise d'un ancien logiciel | `NumeroTitre` | — | EstConsommee | DateProvision ; Montant decimal(19,4) |
| `fac.Banque` | une banque du greffe, ou celle qui reçoit les consignations d'expertise | `Usage`, `Code` | IdAdresse → `rcs.Adresse`? | Usage : Greffe, Expertise | — |
| `fac.ModePaiement` | un mode de paiement et la banque proposée | `Code` | IdBanque → `fac.Banque`? | liste de codes, plus IdBanque | — |
| `fac.DemandeTresor` | une demande de paiement au Trésor public | `Nature`, `Numero` | IdCompteValideur → `soc.Compte`? | Nature : ProcedureCollective, InjonctionPayer ; Etat borné | DateValidation, DateTransmission, DateAnnulation |
| `fac.LigneDemandeTresor` | une décision dont les frais sont demandés au Trésor | `IdDemandeTresor`, `IdDecision` | IdDemandeTresor → `fac.DemandeTresor`, IdDecision → `pcol.Decision`?, IdInstance → `pcol.Instance`?, IdProcedure → `pcol.ProcedureCollective`? | — | montants demandé et payé decimal(19,4) |
| `fac.FactureDemandeTresor` | une facture couverte par une ligne de la demande | `IdLigneDemandeTresor`, `IdFacture` | IdLigneDemandeTresor → `fac.LigneDemandeTresor`, IdFacture → `fac.Facture`, IdVentilation → `fac.Ventilation`? | — | — |
| `fac.PaiementTresor` | un paiement reçu du Trésor pour une ligne | `IdLigneDemandeTresor`, `IdVentilation` | IdLigneDemandeTresor → `fac.LigneDemandeTresor`, IdVentilation → `fac.Ventilation`, IdCompte → `soc.Compte`? | — | PayeLe |
| `fac.EditionDemandeTresor` | un document produit pour la demande | `IdDemandeTresor`, `IdEdition` | IdDemandeTresor → `fac.DemandeTresor`, IdEdition → `edi.Edition` | — | — |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `fac.LigneFacture` | `ARTICLE_UTILISE` | Une ligne facturée ou à facturer ; `ARTICLE_UTILISE_CHARGE`, vide, n'est pas reprise (lot 7). | 30 |
| `fac.EncaissementRejete` | `ENCAISSEMENT_EMIS_RATES`, `ENCAISSEMENT_RECUS_REJETES` | Paiement émis ou reçu qui a échoué : même forme (titre, date, montant, raison), Sens = Emis. | 6 |
| `fac.Banque` | `BANQUE_EXPERTISE`, `BANQUE` | Mêmes colonnes que BANQUE (code, nom, adresse, lettre-chèque) : fac.Banque avec Usage = Expertise. | 14 |
| `fac.ModePaiement` | `MODE_PAIEMENT_BANQUE` | La banque proposée pour un mode de paiement (18 lignes, une par mode) : une colonne du mode. | 7 |
| `fac.DemandeTresor` | `TPG_DEMANDE_TRESOR`, `OTIJ_MEMOIRE` | Demande de paiement au Trésor : même objet que OTIJ_MEMOIRE (numéro, validation, transmission, annulation, paiement). | 0 |
| `fac.LigneDemandeTresor` | `TPG_ORDONNANCE`, `OTIJ_LIGNE` | Ligne d'une demande au Trésor : même objet que OTIJ_LIGNE (décision, montant demandé, montant payé). | 1 |
| `fac.FactureDemandeTresor` | `TPG_ECRITURE`, `OTIJ_ECRITURE` | Facture couverte par une ligne : même objet que OTIJ_ECRITURE. | 0 |
| `fac.PaiementTresor` | `TPG_PAIEMENT`, `OTIJ_PAIEMENT` | Paiement reçu du Trésor : même objet que OTIJ_PAIEMENT. | 0 |
| `fac.EditionDemandeTresor` | `TPG_EDITION`, `OTIJ_EDITION` | Document produit pour la demande : même objet que OTIJ_EDITION. | 0 |

### 4.12 Comptabilité

```mermaid
erDiagram
    Compte |o--o{ JournalComptable : "IdCompteContrepartie"
    Compte ||--o{ LigneEcriture : "IdCompte"
    JournalComptable ||--o{ LigneEcriture : "IdJournal"
    ExerciceComptable ||--o{ LigneEcriture : "IdExercice"
    Fournisseur |o--o{ LigneEcriture : "IdFournisseur"
    Compte |o--o{ Fournisseur : "IdCompte"
    ModeleEcriture ||--o{ LigneModeleEcriture : "IdModeleEcriture"
    Compte ||--o{ LigneModeleEcriture : "IdCompte"
    JournalComptable ||--o{ LigneModeleEcriture : "IdJournal"
    Fournisseur |o--o{ LigneModeleEcriture : "IdFournisseur"
    Compte {
        int Id PK
        nvarchar NumeroCompte UK
    }
    ExerciceComptable {
        int Id PK
        nvarchar Code UK
    }
    JournalComptable {
        int Id PK
        nvarchar Code UK
        int IdCompteContrepartie FK
    }
    LigneEcriture {
        int Id PK
        int IdExercice FK, UK
        int IdJournal FK, UK
        nvarchar NumeroPiece UK
        int Ordre UK
        int IdCompte FK
        int IdFournisseur FK
    }
    Fournisseur {
        int Id PK
        nvarchar Code UK
        int IdCompte FK
    }
    ModeleEcriture {
        int Id PK
        nvarchar Libelle UK
    }
    LigneModeleEcriture {
        int Id PK
        int IdModeleEcriture FK, UK
        int Ordre UK
        int IdCompte FK
        int IdJournal FK
        int IdFournisseur FK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `fac.Compte` | un compte du plan comptable | `NumeroCompte` | — | Nature ; EstPointable, EstCentralisable | EnSommeilLe |
| `fac.ExerciceComptable` | un exercice comptable du greffe | `Code` | — | Etat borné | DateOuverture, DateCloture |
| `fac.CompteurPiece` | le dernier numéro donné par un compteur dans un exercice | `CodeCompteur`, `CodeExercice` | CodeExercice → `fac.ExerciceComptable` | — | — |
| `fac.JournalComptable` | un journal comptable | `Code` | IdCompteContrepartie → `fac.Compte`? | Nature | EnSommeilLe |
| `fac.LigneEcriture` | un débit ou un crédit sur un compte | `IdExercice`, `IdJournal`, `NumeroPiece`, `Ordre` | IdCompte → `fac.Compte`, IdJournal → `fac.JournalComptable`, IdExercice → `fac.ExerciceComptable`, IdFournisseur → `fac.Fournisseur`? | EstModifiable | DateComptable, DatePointage ; Debit, Credit decimal(19,4) |
| `fac.Fournisseur` | un fournisseur du greffe | `Code` | IdCompte → `fac.Compte`?, IdAdresse → `rcs.Adresse`? | — | — |
| `fac.ModeleEcriture` | une écriture à répéter | `Libelle` | — | Periodicite bornée | DateProchaine, DateFin |
| `fac.LigneModeleEcriture` | une ligne d'une écriture à répéter | `IdModeleEcriture`, `Ordre` | IdModeleEcriture → `fac.ModeleEcriture`, IdCompte → `fac.Compte`, IdJournal → `fac.JournalComptable`, IdFournisseur → `fac.Fournisseur`? | — | Debit, Credit decimal(19,4) |

### 4.13 Éditions et envois

```mermaid
erDiagram
    rcs_Demande |o--o{ Edition : "IdDemande"
    DestinataireEdition |o--o{ Edition : "IdDestinataire"
    LigneEdition |o--o{ Edition : "IdLigneEdition"
    Edition |o--o{ Edition : "IdEditionRefaite"
    rcs_Demande |o--o{ LigneEdition : "IdDemande"
    DestinataireEdition |o--o{ LigneEdition : "IdDestinataire"
    Edition |o--o{ LettreRecommandee : "IdEdition"
    Impression |o--o{ DestinataireEdition : "IdImpression"
    fac_Client |o--o{ DestinataireEdition : "IdClient"
    Edition ||--o{ EditionSuivi : "IdEdition"
    Edition |o--o{ EditionCourriel : "IdEdition"
    LigneEdition |o--o{ EditionCourriel : "IdLigneEdition"
    soc_CourrielEnvoye ||--o{ EditionCourriel : "IdCourriel"
    FileImpression |o--o{ Impression : "IdFileImpression"
    Imprimante |o--o{ Impression : "IdImprimante"
    Imprimante |o--o{ FileImpression : "IdImprimante"
    Maquette |o--o{ ModeleEdition : "IdMaquette"
    FileImpression |o--o{ ModeleEdition : "IdFileImpression"
    Maquette ||--o{ CompositionModele : "IdMaquette"
    ModeleEdition ||--o{ EditionParEcran : "IdModeleEdition"
    ModeleEdition ||--o{ EditionParEvenement : "IdModeleEdition"
    ModeleEdition ||--o{ CourrierJudiciaire : "IdModeleEdition"
    rcs_Demande ||--o{ VariableEdition : "IdDemande"
    pcol_Instance |o--o{ DestinatairePrevu : "IdInstance"
    pcol_ProcedureCollective |o--o{ DestinatairePrevu : "IdProcedure"
    pcol_Prevention |o--o{ DestinatairePrevu : "IdPrevention"
    pcol_Mesure |o--o{ DestinatairePrevu : "IdMesure"
    rcs_Action |o--o{ LettreRecommandee : "IdAction"
    rcs_Dossier |o--o{ LettreRecommandee : "IdDossier"
    LettreRecommandee ||--o{ StatutRecommande : "IdLettreRecommandee"
    pcol_MandataireJudiciaire |o--o{ EnvoiCoffre : "IdMandataireJudiciaire"
    pcol_Instance |o--o{ EnvoiCoffre : "IdInstance"
    pcol_ProcedureCollective |o--o{ EnvoiCoffre : "IdProcedure"
    EnvoiCoffre ||--o{ EnvoiCoffreEdition : "IdEnvoiCoffre"
    Edition ||--o{ EnvoiCoffreEdition : "IdEdition"
    Edition ||--o| EnvoiTribunalDigital : "IdEdition"
    Edition {
        int Id PK
        int IdDemande FK
        int IdLigneEdition FK
        int IdDestinataire FK
        int IdEditionRefaite FK
        int IdCourriel FK
    }
    LigneEdition {
        int Id PK
        int IdDemande FK
        int IdDestinataire FK
        int IdCompte FK
        int IdCourriel FK
    }
    DestinataireEdition {
        int Id PK
        int IdClient FK
    }
    EditionSuivi {
        int Id PK
        int IdEdition FK, UK
        date SurvenuLe UK
    }
    EditionCourriel {
        int Id PK
        int IdEdition FK
        int IdLigneEdition FK
        int IdCourriel FK
    }
    Impression {
        int Id PK
        nvarchar NumeroGroupe UK
        int IdFileImpression FK
        int IdImprimante FK
    }
    FileImpression {
        int Id PK
        nvarchar Nom UK
        int IdImprimante FK
    }
    Imprimante {
        int Id PK
        nvarchar NomLogique UK
    }
    ModeleEdition {
        int Id PK
        nvarchar Code UK
        int IdMaquette FK
        int IdFileImpression FK
    }
    Maquette {
        int Id PK
        nvarchar Code UK
    }
    CompositionModele {
        int Id PK
        nvarchar ModeleDocument UK
        int Rang UK
        int IdMaquette FK
    }
    SectionMaquette {
        int Id PK
        nvarchar Code UK
    }
    ElementFusion {
        int Id PK
        nvarchar Reference UK
        nvarchar Version UK
    }
    EditionParEcran {
        int Id PK
        nvarchar Fonction UK
        int Ordre UK
        int IdModeleEdition FK
    }
    EditionParEvenement {
        int Id PK
        nvarchar TypeEvenement UK
        int IdModeleEdition FK, UK
    }
    CourrierJudiciaire {
        int Id PK
        nvarchar Code UK
        int IdModeleEdition FK
    }
    VariableEdition {
        int Id PK
        int IdDemande FK, UK
        nvarchar Nom UK
    }
    DestinatairePrevu {
        int Id PK
        int IdV2 UK
        int IdInstance FK
        int IdProcedure FK
        int IdPrevention FK
        int IdMesure FK
    }
    LettreRecommandee {
        int Id PK
        nvarchar NumeroRecommande UK
        int IdAction FK
        int IdDossier FK
    }
    StatutRecommande {
        int Id PK
        int IdLettreRecommandee FK, UK
        date DateStatut UK
    }
    EnvoiCoffre {
        int Id PK
        nvarchar IdentifiantDepot UK
        int IdMandataireJudiciaire FK
        int IdInstance FK
        int IdProcedure FK
    }
    EnvoiCoffreEdition {
        int Id PK
        int IdEnvoiCoffre FK, UK
        int IdEdition FK, UK
    }
    EnvoiTribunalDigital {
        int Id PK
        int IdEdition FK, UK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `edi.Edition` | un document à produire, ou produit, pour un destinataire | — | IdDemande → `rcs.Demande`?, IdLigneEdition → `edi.LigneEdition`?, IdDestinataire → `edi.DestinataireEdition`?, IdEditionRefaite → `edi.Edition`?, IdCourriel → `soc.CourrielEnvoye`? | Etat borné (créée, en fabrication, à imprimer, partie, émise, erreur) ; ModeEnvoi ; options d'impression | CreeLe, ImprimeeLe, AffranchieLe, RemiseLe, ImpressionPrevueLe |
| `edi.LigneEdition` | un document commandé : combien, à qui, par où ; l'édition est ce qui en sort | — | IdDemande → `rcs.Demande`?, IdDestinataire → `edi.DestinataireEdition`?, IdCompte → `soc.Compte`?, IdCourriel → `soc.CourrielEnvoye`? | EtatEdition, EtatTransmission bornés | EditeeLe, TransmiseLe, ImprimeeLe |
| `edi.DestinataireEdition` | le nom et l'adresse écrits sur une édition, figés | — | IdAdresse → `rcs.Adresse`?, IdClient → `fac.Client`?, IdImpression → `edi.Impression`? | Transmission, TypeAdresse | DateEnTete |
| `edi.EditionSuivi` | un événement d'une édition dans RIG v2 : validée, réimprimée | — | IdEdition → `edi.Edition` | Nature, Etat bornés | SurvenuLe |
| `edi.EditionCourriel` | le courriel qui a porté une édition, ou une ligne commandée | — | IdEdition → `edi.Edition`?, IdLigneEdition → `edi.LigneEdition`?, IdCourriel → `soc.CourrielEnvoye`, IdCourrielPrepare → `soc.CourrielEnvoye`? | — | EnvoyeLe |
| `edi.Impression` | un paquet imprimé d'un coup | `NumeroGroupe` | IdFileImpression → `edi.FileImpression`? | Etat borné | DebuteeLe, FinieLe |
| `edi.FileImpression` | une file où attendent des éditions à imprimer | `Genre`, `Nom` | — (imprimante : son nom, clé au lot 35) | Genre borné ; EstActive, EstAutomatique | HeureAutomatique |
| `edi.Imprimante` | une imprimante déclarée, pour les éditions ou pour les lignes de la première génération | `Genre`, `Nom` | — | Genre borné ; EstActive | — |
| `edi.PapierImprimante` | un papier qu'une imprimante sert | `IdImprimante`, `TypePapier` | IdImprimante → `edi.Imprimante` | — | — |
| `edi.RequeteStatistique` | une case de l'observatoire et sa requête, propre au greffe | `Element`, `Ordre` | — | EstRequete | — |
| `edi.TypeCopie` | une copie que le guichet vend | `Code` | CodeTarif → `fac.Article` (par son code) | EstActif | — |
| `edi.ModeleEdition` | un type d'édition et ses réglages (exemplaires, file, papier) ; son code le désigne partout | `Code` | — (maquette : son code, clé au lot 35) | EstAuCatalogue | — |
| `edi.Maquette` | un modèle de courrier repris de RIG v2, jamais modifié : sa page web (896 modèles sur 904 : texte, styles, champs, images) ou son fichier Word (8) | `Code` | — (ses fichiers par leur numéro, clé au lot 9) | Genre borné ; EstWord | — |
| `edi.VersionModele` (déjà en place, `EDI-075`) | le texte d'un modèle enregistré dans l'application, sans Word (écran « Modèles de courriers ») ; la V3 fabrique avec la dernière version, la version 1 est `edi.Maquette` | `CodeMaquette`, `Numero` | CodeMaquette → `edi.Maquette` (par son code, tant que la table n'est pas là), IdCompte → `soc.Compte` | — | EnregistreLe |
| `edi.ModeleCourrier` (déjà en place, `EDI-076`) | un courrier créé dans l'application (page blanche ou copie d'un modèle), qui n'existe que dans la V3 : son texte de départ, le genre de dossier où il s'écrit ; ses versions suivantes sont dans `edi.VersionModele` | `Code` (préfixe `V3_`), `Libelle` | EntiteSource (INSTANCE, PROC_COLL, DOSSIER_RCS), CodeOrigine → `edi.Maquette` (par son code ; vide : page blanche), IdCompte → `soc.Compte` | — | CreeLe, RetireLe (retiré : plus proposé dans les dossiers) |
| `edi.ModeleLotUn` (déjà en place, `EDI-106`) | un modèle « lot 1 » du greffe (réclamation et retour des comptes annuels, bordereau d'inscription), que RIG v2 lisait dans un dossier du réseau, repris au transfert | `Code`, `Version` | — | — | — |
| `edi.CompositionModele` | une maquette d'un modèle de document, avec son rang | `IdV2` (deux maquettes peuvent avoir le même rang) | ModeleDocument → `edi.ModeleDocument`, IdMaquette → `edi.Maquette` | — | — |
| `edi.SectionMaquette` | un bloc de données fourni aux maquettes | `Code` | — | NiveauFusion, NiveauOccurrence | — |
| `edi.ElementFusion` | une image posée dans les maquettes (sceau, signature) | `Reference`, `Version` | — (son fichier par son numéro, clé au lot 9) | EstParDefaut | — |
| `edi.EditionParEcran` | une édition proposée d'office par un écran | `CodeProcessus`, `Ordre` | CodeModele → `edi.ModeleEdition` (par son code) | ModeSelection | — |
| `edi.EditionParEvenement` | une édition produite par un événement de procédure | `IdV2` | TypeEvenement → `pcol.TypeEvenement`, CodeModele → `edi.ModeleEdition` (par son code) | Famille | — |
| `edi.CourrierJudiciaire` | un courrier proposé par un écran judiciaire | `Code` | IdModeleEdition → `edi.ModeleEdition` | EstActif | — |
| `edi.VariableEdition` | une valeur tapée pour une édition en préparation | `IdDemande`, `Nom` | IdDemande → `rcs.Demande` | — | — |
| `edi.DestinatairePrevu` | la liste des destinataires choisis pour une instance, une procédure, une prévention ou une mesure (une seule) | `IdV2` | IdInstance → `pcol.Instance`?, IdProcedure → `pcol.ProcedureCollective`?, IdPrevention → `pcol.Prevention`?, IdMesure → `pcol.Mesure`? | Destinataires en JSON | — |
| `edi.LettreRecommandee` | une lettre recommandée, par son numéro de La Poste, et son retour | `NumeroRecommande` | IdEdition → `edi.Edition`?, IdAction → `rcs.Action`?, IdDossier → `rcs.Dossier`?, IdAdresse → `rcs.Adresse`? | TypeRetourRecommande ; ModeTraitement ; EstAvecAccuse | DateEnvoi, DateRetour |
| `edi.StatutRecommande` | un statut reçu de La Poste | `IdLettreRecommandee`, `DateStatut` | IdLettreRecommandee → `edi.LettreRecommandee` | CodeStatutPoste | DateStatut, RecuLe |
| `edi.EnvoiCoffre` | un document déposé au coffre d'un mandataire et son suivi | `IdentifiantDepot` | IdMandataireJudiciaire → `pcol.MandataireJudiciaire`?, IdDocument → `doc.Document`?, IdInstance → `pcol.Instance`?, IdProcedure → `pcol.ProcedureCollective`? | TypeEnvoiCoffre ; Etat borné | DeposeLe, RecuLe, LuLe |
| `edi.EnvoiCoffreEdition` | une édition contenue dans un envoi au coffre | `IdEnvoiCoffre`, `IdEdition` | IdEnvoiCoffre → `edi.EnvoiCoffre`, IdEdition → `edi.Edition` | — | — |
| `edi.EnvoiTribunalDigital` | une édition remise au Tribunal Digital et son accusé | `IdEdition` | IdEdition → `edi.Edition` | Etat borné | EnvoyeLe, AccuseLe |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `edi.Edition` | `DEMANDE_EDITION`, `DEMANDE_EDITION_IMPRESSION_DIFFEREE` | Un document à produire pour un destinataire, avec ses 56 lecteurs (lot 34 : `editions-modele.md`). | 65 |
| `edi.LigneEdition` | `LIGNE_EDITION` | Ce qui est commandé : l'édition est le document produit, qui désigne sa ligne. Deux objets reliés, pas deux générations du même. | 20 |
| `edi.DestinataireEdition` | `INFO_DESTINATAIRE` | À qui l'édition est adressée : nom et bloc d'adresse figés tels qu'envoyés. DEMANDE_EDITION porte les mêmes en colonnes. | 11 |
| `edi.EditionSuivi` | `DEMANDE_EDITION_HISTO`, `DEMANDE_EDITION_IMPRESSION_SUPPLEMENTAIRE` | Réimpression d'une édition (11 lignes) : un événement de son suivi. | 0 |
| `edi.EditionCourriel` | `DEMANDE_EDITION_EMAIL_HISTO`, `LIGNE_EDITION_EMAIL_HISTO` | Lien entre une édition et le courriel qui l'a portée. | 1 |
| `edi.Impression` | `GROUPE_IMPRESSION`, `TRAITEMENT_EDITION` | Passage d'impression de la première génération : même objet que GROUPE_IMPRESSION. | 8 |
| `edi.FileImpression` | `LOT`, `FILE_EDITION` | File d'impression (62) : même objet que FILE_EDITION pour la deuxième génération. | 6 |
| `edi.Imprimante` | `IMPRIMANTE_EDITION`, `IMPRIMANTE_PS` | Imprimantes déclarées, deux tables pour les deux générations d'éditions (`Genre`) ; leurs papiers viennent de `TAG_POSTSCRIPT` (lot 35 : `maquettes-modele.md`). | 4 |
| `edi.ModeleEdition` | `PARAMETRE_EDITION`, `CODE_MODELE_DOC`, `MODELE_LI_EDITION` | Une ligne = un type d'édition et ses réglages (exemplaires, lot, papier), 14 lecteurs. | 15 |
| `edi.LettreRecommandee` | `LRAR_INFOS`, `LETTRE_RECOMMANDEE` | Une ligne = un recommandé et son retour ; les quatre dates en _X (déjà traduites en TYPE_DATE) ne passent pas. | 20 |
| `edi.EnvoiTribunalDigital` | `DEMANDE_EDITION_TRIBUNAL_DIGITAL`, `TRIBUNAL_DIGITAL_ENVOI` | Édition remise au Tribunal Digital, avec TRIBUNAL_DIGITAL_ENVOI : le document et son envoi. | 3 |

### 4.14 Annonces et transmissions

```mermaid
erDiagram
    Bordereau |o--o{ Annonce : "IdBordereau"
    pcol_Evenement |o--o{ Annonce : "IdEvenement"
    Annonce |o--o{ Annonce : "IdAnnoncePrecedente"
    edi_JournalAnnonces |o--o{ Annonce : "IdJournal"
    Annonce ||--o| AnnonceContenu : "IdAnnonce"
    rcs_Identite |o--o{ AnnonceContenu : "IdIdentite"
    Annonce ||--o{ AnnoncePersonne : "IdAnnonce"
    rcs_Identite |o--o{ AnnoncePersonne : "IdIdentite"
    Annonce ||--o{ RectificatifAnnonce : "IdAnnonce"
    rcs_Demande |o--o{ Bordereau : "IdDemande"
    edi_FluxSortant |o--o{ Bordereau : "IdFluxSortant"
    rcs_Dossier |o--o{ Transmission : "IdDossier"
    rcs_Surete |o--o{ Transmission : "IdSurete"
    pcol_Instance |o--o{ Transmission : "IdInstance"
    pcol_ProcedureCollective |o--o{ Transmission : "IdProcedure"
    rcs_ActeDepose |o--o{ Transmission : "IdActeDepose"
    rcs_InscriptionRegistre |o--o{ Transmission : "IdInscriptionRegistre"
    rcs_Depot |o--o{ Transmission : "IdDepot"
    doc_Piece |o--o{ Transmission : "IdPiece"
    Annonce |o--o{ Transmission : "IdAnnonce"
    pcol_Decision |o--o{ Transmission : "IdDecision"
    edi_FluxSortant |o--o{ Transmission : "IdFluxSortant"
    Annonce {
        int Id PK
        nvarchar Support UK
        nvarchar NumeroAnnonce UK
        int IdBordereau FK
        int IdEvenement FK
        int IdAnnoncePrecedente FK
        int IdJournal FK
    }
    AnnonceContenu {
        int Id PK
        int IdAnnonce FK, UK
        int IdIdentite FK
    }
    AnnoncePersonne {
        int Id PK
        int IdAnnonce FK, UK
        int Ordre UK
        int IdIdentite FK
    }
    RectificatifAnnonce {
        int Id PK
        int IdAnnonce FK, UK
        int Ordre UK
    }
    PaiementAnnonce {
        int Id PK
        nvarchar NumeroFactureBodacc UK
        nvarchar NumeroTitre UK
    }
    TypeAnnonce {
        int Id PK
        nvarchar Support UK
        nvarchar Code UK
    }
    Bordereau {
        int Id PK
        nvarchar Support UK
        nvarchar Numero UK
        int IdDemande FK
        int IdFluxSortant FK
    }
    Transmission {
        int Id PK
        nvarchar Partenaire UK
        int IdV2 UK
        nvarchar TableV2 UK
        int IdDossier FK
        int IdSurete FK
        int IdInstance FK
        int IdProcedure FK
        int IdActeDepose FK
        int IdInscriptionRegistre FK
        int IdDepot FK
        int IdPiece FK
        int IdAnnonce FK
        int IdDecision FK
        int IdFluxSortant FK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `edi.Annonce` | une annonce à publier, au BODACC ou dans un journal | `Support`, `NumeroAnnonce` | IdBordereau → `edi.Bordereau`?, IdEvenement → `pcol.Evenement`?, IdAnnoncePrecedente → `edi.Annonce`?, IdJournal → `edi.JournalAnnonces`? | Support : Bodacc, Journal ; TypeAnnonce, MotifRejetAnnonce ; Etat borné | EnvoyeeLe, DatePublication, DateFacture ; montants decimal(19,4) |
| `edi.AnnonceContenu` | ce que l'annonce dit de la société, figé | `IdAnnonce` | IdAnnonce → `edi.Annonce`, IdIdentite → `rcs.Identite`?, IdAdresseSiege → `rcs.Adresse`?, IdAdresseEtablissement → `rcs.Adresse`? | CategorieAnnonce, TypeOrigineFonds | DateEffet, DateDebutActivite, DateCloture |
| `edi.AnnoncePersonne` | une personne nommée dans une annonce | `IdAnnonce`, `Ordre` | IdAnnonce → `edi.Annonce`, IdIdentite → `rcs.Identite`? | Nature bornée | — |
| `edi.RectificatifAnnonce` | un bloc corrigé d'une annonce déjà envoyée | `IdAnnonce`, `Ordre` | IdAnnonce → `edi.Annonce` | ZoneRectifiee | — |
| `edi.PaiementAnnonce` | un paiement d'une facture du BODACC | `NumeroFactureBodacc`, `NumeroTitre` | — | — | PayeLe ; Montant decimal(19,4) |
| `edi.TypeAnnonce` | un type d'annonce, avec son support | `Support`, `Code` | — | liste de codes, plus Support | — |
| `edi.Bordereau` | un envoi groupé d'annonces | `Support`, `Numero` | IdDemande → `rcs.Demande`?, IdFluxSortant → `edi.FluxSortant`? | Support, Etat bornés | CreeLe, TransmisLe |
| `edi.Transmission` | l'envoi d'une chose à un partenaire et sa réponse : dossier, acte, inscription, dépôt, sûreté, instance, procédure, décision, pièce, annonce (une seule) | `Partenaire`, `IdV2`, `TableV2` | IdDossier → `rcs.Dossier`?, IdSurete → `rcs.Surete`?, IdInstance → `pcol.Instance`?, IdProcedure → `pcol.ProcedureCollective`?, IdActeDepose → `rcs.ActeDepose`?, IdInscriptionRegistre → `rcs.InscriptionRegistre`?, IdDepot → `rcs.Depot`?, IdPiece → `doc.Piece`?, IdAnnonce → `edi.Annonce`?, IdDecision → `pcol.Decision`?, IdFluxSortant → `edi.FluxSortant`? | Partenaire : Infogreffe, Inpi, Experian… ; Etat : AEnvoyer, Envoyee, Acceptee, Rejetee | EnvoyeeLe, AccuseeLe, RejeteeLe |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `edi.Annonce` | `BODACC`, `PUBLICITE` | Une annonce à publier. BODACC et PUBLICITE (journaux) ont 18 colonnes de même nom : une seule table avec son support. | 15 |
| `edi.AnnonceContenu` | `BODACC_RCS_XML` | Ce que l'annonce dit de la société, une ligne par annonce RCS (569 166) : figé, garde sa table à côté de l'annonce. | 3 |
| `edi.AnnoncePersonne` | `BODACC_RCS_XML_DET` | Une ligne = une personne nommée dans l'annonce. | 2 |
| `edi.TypeAnnonce` | `TYPE_JAL` | Types d'annonces des journaux (91) : même liste que TYPE_BODACC, avec le support. | 2 |
| `edi.Bordereau` | `BORDEREAU`, `BORDEREAU_JAL` | Envoi groupé d'annonces : BORDEREAU et BORDEREAU_JAL décrivent le même objet pour deux supports. | 4 |
| `edi.Transmission` | `INPI_TRANS_DEPOT_IMR`, `DEMAT_GEIDE_DDE_EDITION` | Envoi d'un acte ou d'une inscription à l'INPI et ses retours : même suivi (envoyé, reçu, rejeté) que les envois à Infogreffe et à Experian, que la V2 répète en colonnes dans des dizaines de tables. | 2 |

### 4.15 Dépôts dématérialisés

Construit par EDI-060 (lot 33). Ce qui diffère de ce dessin, et pourquoi, est dans [echanges.md](echanges.md) § 8 : les noms déclarés restent écrits sur la ligne reçue (aucun lien vers `rcs.Identite`, `rcs.Personne` ni `pcol.Mandataire`), chaque nature a sa vue, et l'audience d'origine d'un renvoi reste en texte.

```mermaid
erDiagram
    rcs_Demande |o--o{ DepotDemat : "IdDemande"
    rcs_Dossier |o--o{ DepotDemat : "IdDossier"
    pcol_Instance |o--o{ DepotDemat : "IdInstance"
    edi_FluxEntrant |o--o{ DepotDemat : "IdFluxEntrant"
    DepotDemat ||--o| DepotComptes : "IdDepotDemat"
    DepotDemat |o--o{ DepotContenu : "IdDepotDemat"
    EchangeDepot |o--o{ DepotContenu : "IdEchangeDepot"
    DepotDemat ||--o{ EchangeDepot : "IdDepotDemat"
    rcs_Demande |o--o{ EchangeDepot : "IdDemande"
    rcs_ReclamationSuite |o--o{ EchangeDepot : "IdReclamationSuite"
    DepotDemat ||--o{ PieceDepot : "IdDepotDemat"
    pcol_Evenement |o--o{ PieceDepot : "IdEvenement"
    PieceDepot ||--o{ ControlePiece : "IdPieceDepot"
    DepotDemat ||--o{ TarifDepot : "IdDepotDemat"
    DepotDemat ||--o| PaiementDepot : "IdDepotDemat"
    rcs_Identite |o--o{ PaiementDepot : "IdIdentitePayeur"
    DepotDemat ||--o| DemandeRenvoi : "IdDepotDemat"
    pcol_Instance |o--o{ DemandeRenvoi : "IdInstance"
    pcol_Audience |o--o{ DemandeRenvoi : "IdAudienceInitiale"
    pcol_Audience |o--o{ DemandeRenvoi : "IdAudienceDemandee"
    DepotDemat ||--o| MiseAJourAvocat : "IdDepotDemat"
    pcol_Mandataire |o--o{ MiseAJourAvocat : "IdMandataire"
    rcs_Identite ||--o{ MiseAJourAvocat : "IdIdentite"
    rcs_Personne |o--o{ StructureAvocat : "IdPersonne"
    rcs_Demande |o--o{ CommandeWeb : "IdDemande"
    rcs_Identite |o--o{ CommandeWeb : "IdIdentite"
    DepotDemat {
        int Id PK
        nvarchar Portail UK
        nvarchar NumeroExterne UK
        int IdDemande FK
        int IdDossier FK
        int IdInstance FK
        int IdFluxEntrant FK
    }
    DepotComptes {
        int Id PK
        int IdDepotDemat FK, UK
    }
    DepotContenu {
        int Id PK
        int IdDepotDemat FK, UK
        nvarchar Nature UK
        int IdEchangeDepot FK
    }
    EchangeDepot {
        int Id PK
        int IdDepotDemat FK, UK
        int Ordre UK
        int IdDemande FK
        int IdReclamationSuite FK
    }
    PieceDepot {
        int Id PK
        int IdDepotDemat FK, UK
        int Ordre UK
        int IdEvenement FK
    }
    ControlePiece {
        int Id PK
        int IdPieceDepot FK, UK
        date ControleeLe UK
    }
    TarifDepot {
        int Id PK
        int IdDepotDemat FK, UK
        nvarchar Rubrique UK
    }
    PaiementDepot {
        int Id PK
        int IdDepotDemat FK, UK
        int IdIdentitePayeur FK
    }
    DemandeRenvoi {
        int Id PK
        int IdDepotDemat FK, UK
        int IdInstance FK
        int IdAudienceInitiale FK
        int IdAudienceDemandee FK
    }
    MiseAJourAvocat {
        int Id PK
        int IdDepotDemat FK, UK
        int IdMandataire FK
        int IdIdentite FK
    }
    StructureAvocat {
        int Id PK
        nvarchar NumeroCnbf UK
        nvarchar NumeroCnbfStructure UK
        int IdPersonne FK
    }
    Emetteur {
        int Id PK
        nvarchar Code UK
    }
    CommandeWeb {
        int Id PK
        nvarchar NumeroSuivi UK
        int IdDemande FK
        int IdIdentite FK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `edi.DepotDemat` | un dépôt reçu d'un portail (comptes, liasse, actes, RPVA, Tribunal Digital, coffre) | `Portail`, `NumeroExterne` | IdDemande → `rcs.Demande`?, IdDossier → `rcs.Dossier`?, IdInstance → `pcol.Instance`?, IdFluxEntrant → `edi.FluxEntrant`? | Nature et Etat bornés ; Emetteur ; MotifRejet | RecuLe, TraiteLe, ArchiveLe |
| `edi.DepotComptes` | ce qu'un dépôt de comptes déclare (exercice, confidentialité, dispenses) | `IdDepotDemat` | IdDepotDemat → `edi.DepotDemat` | EstConfidentiel, EstResultatConfidentiel, EstSimplifie | DateCloture |
| `edi.DepotContenu` | un fichier XML ou JSON reçu ou échangé | `IdDepotDemat`, `Nature` | IdDepotDemat → `edi.DepotDemat`?, IdEchangeDepot → `edi.EchangeDepot`? | Nature : Technique, Fonctionnel, Paiement, Complement | — |
| `edi.EchangeDepot` | un message échangé avec le portail au sujet d'un dépôt | `IdDepotDemat`, `Ordre` | IdDepotDemat → `edi.DepotDemat`, IdDemande → `rcs.Demande`?, IdReclamationSuite → `rcs.ReclamationSuite`? | Sens : Recu, Envoye ; Etat borné | EchangeLe |
| `edi.PieceDepot` | une pièce reçue avec un dépôt | `IdDepotDemat`, `Ordre` | IdDepotDemat → `edi.DepotDemat`, IdDocument → `doc.Document`?, IdEvenement → `pcol.Evenement`? | TypePieceDepot ; EstSupprimee | DatePiece, RecueLe |
| `edi.ControlePiece` | le résultat d'un contrôle d'une pièce reçue | `IdPieceDepot`, `ControleeLe` | IdPieceDepot → `edi.PieceDepot`, IdCompte → `soc.Compte`? | Resultat, Etat bornés | ControleeLe, TraiteLe |
| `edi.TarifDepot` | un montant annoncé avec un dépôt de comptes | `IdDepotDemat`, `Rubrique` | IdDepotDemat → `edi.DepotDemat` | — | montants decimal(19,4) |
| `edi.PaiementDepot` | le paiement annoncé avec un dépôt | `IdDepotDemat` | IdDepotDemat → `edi.DepotDemat`, IdIdentitePayeur → `rcs.Identite`?, IdAdressePayeur → `rcs.Adresse`? | ModePaiement | PayeLe ; Montant decimal(19,4) |
| `edi.DemandeRenvoi` | une demande de renvoi d'une audience | `IdDepotDemat` | IdDepotDemat → `edi.DepotDemat`, IdInstance → `pcol.Instance`?, IdAudienceInitiale → `pcol.Audience`?, IdAudienceDemandee → `pcol.Audience`? | MotifRenvoi ; Etat borné | DateAudienceInitiale, DateRenvoiDemandee |
| `edi.MiseAJourAvocat` | une mise à jour d'un avocat reçue du RPVA | `IdDepotDemat` | IdDepotDemat → `edi.DepotDemat`, IdMandataire → `pcol.Mandataire`?, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`? | TypeMiseAJour borné | — |
| `edi.StructureAvocat` | la structure où exerce un avocat | `NumeroCnbf`, `NumeroCnbfStructure` | IdPersonne → `rcs.Personne`? | — | — |
| `edi.Emetteur` | un portail qui envoie des dépôts, et ses règles | `Code` | — | EstActif | — |
| `edi.CommandeWeb` | une commande passée sur le site | `NumeroSuivi` | IdDemande → `rcs.Demande`?, IdIdentite → `rcs.Identite`?, IdAdresse → `rcs.Adresse`?, IdCompte → `soc.Compte`? | Etat borné | CommandeeLe, TraiteeLe |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `edi.DepotDemat` | `DEMAT_LIASSE_CFE`, `DIVERGENCE_DEMAT`, `DEMAT_DCA`, `DEMAT_DAS`, `DEMAT_RSM`, `DEMAT_NOTIF`, `DEMAT_NOTIF_CT`, `DEMAT_CFEC_AJMJ`, `DEMAT_RPJC_ENR`, `DEMAT_RPJC_INS`, `DEMAT_RPJC_REN`, `DEMAT_RPJC_TRCNC`, `DEMAT_TRIBUNAL_DIGITAL_CREFO`, `DEMAT_RAPTURE`, `WEB_DEMANDE` | Dépôt reçu d'un portail. Quinze tables d'arrivée ont le même tronc (reçu le, état, demande, motif de rejet, archivage) : une table, plus ce qui est propre aux comptes. | 33 |
| `edi.EchangeDepot` | `DEMAT_MAJFO`, `DEMAT_RPJC_REN_HISTO`, `DEMAT_MAJFO_DCA`, `DEMAT_RSM_LOG` | Message échangé avec le portail au sujet d'un dépôt (sens, rang, date, état) : trois tables de même forme. | 3 |
| `edi.PieceDepot` | `DEMAT_CREFO_PJ`, `DEMAT_CFEC_AJMJ_VIDIGED`, `DEMAT_NOTIF_FICHIERS`, `DEMAT_NOTIF_CT_FICHIERS` | Une pièce reçue avec un dépôt dématérialisé (1 233 193) ; le fichier va dans doc. | 7 |
| `edi.DemandeRenvoi` | `DEMAT_TRIBUNAL_DIGITAL_REN` | Demande de renvoi reçue du Tribunal Digital : même objet que celle du RPVA. | 0 |

### 4.16 Échanges par partenaire

```mermaid
erDiagram
    rcs_Dossier ||--o{ KbisTransmis : "IdDossier"
    rcs_Demande |o--o{ KbisTransmis : "IdDemande"
    rcs_Action ||--o{ LiasseEnvoyee : "IdAction"
    LiasseEnvoyee ||--o{ LiasseDestinataire : "IdLiasseEnvoyee"
    rcs_Personne |o--o{ AvisInsee : "IdPersonne"
    rcs_Dossier |o--o{ AvisBanqueFrance : "IdDossier"
    pcol_ProcedureCollective |o--o{ AvisBanqueFrance : "IdProcedure"
    edi_FluxSortant |o--o{ AvisBanqueFrance : "IdFluxSortant"
    pcol_Evenement |o--o| MentionTransmise : "IdEvenement"
    NotificationGreffe |o--o{ MentionTransmise : "IdNotification"
    rcs_Action |o--o{ NotificationGreffe : "IdAction"
    pcol_ProcedureCollective |o--o{ NotificationGreffe : "IdProcedure"
    pcol_Evenement |o--o{ NotificationGreffe : "IdEvenement"
    rcs_Dossier |o--o{ NotificationGreffe : "IdDossier"
    rcs_Identite |o--o{ NotificationGreffe : "IdIdentite"
    rcs_Identite |o--o{ NotificationGreffe : "IdIdentiteMandataire"
    fac_Encaissement |o--o{ NotificationGreffe : "IdEncaissement"
    NotificationGreffe ||--o{ NotificationObjet : "IdNotification"
    rcs_Demande |o--o{ NotificationBris : "IdDemande"
    CreancierEmetteur ||--o{ LotInscription : "IdCreancierEmetteur"
    rcs_Demande |o--o{ LotInscription : "IdDemande"
    fac_Facture |o--o{ LotInscription : "IdFacture"
    LotInscription ||--o{ InscriptionRecue : "IdLotInscription"
    rcs_Surete |o--o{ InscriptionRecue : "IdSurete"
    rcs_Demande |o--o{ InscriptionRecue : "IdDemande"
    rcs_Identite |o--o{ InscriptionRecue : "IdIdentiteCreancier"
    InscriptionRecue ||--o{ DebiteurRecu : "IdInscriptionRecue"
    rcs_Identite ||--o{ DebiteurRecu : "IdIdentite"
    rcs_PartieSurete |o--o{ DebiteurRecu : "IdPartieSurete"
    rcs_Identite ||--o{ CreancierEmetteur : "IdIdentite"
    rcs_Demande |o--o{ LotSurveillance : "IdDemande"
    fac_Client |o--o{ LotSurveillance : "IdClient"
    LotSurveillance |o--o{ DebiteurSurveille : "IdLotSurveillance"
    rcs_Personne |o--o{ DebiteurSurveille : "IdPersonne"
    FichierEntrant ||--o{ FluxEntrant : "IdFichier"
    KbisTransmis {
        int Id PK
        int IdDossier FK, UK
        date GenereLe UK
        int IdDemande FK
    }
    LiasseEnvoyee {
        int Id PK
        int IdAction FK, UK
        date CreeLe UK
    }
    LiasseDestinataire {
        int Id PK
        int IdLiasseEnvoyee FK, UK
        nvarchar Destinataire UK
    }
    AvisInsee {
        int Id PK
        nvarchar NumeroLiaison UK
        nvarchar Siren UK
        date RecuLe UK
        int IdPersonne FK
    }
    DemandeSiren {
        int Id PK
        nvarchar NumeroLiaison UK
    }
    AvisBanqueFrance {
        int Id PK
        nvarchar Nature UK
        int IdV2 UK
        int IdDossier FK
        int IdProcedure FK
        int IdFluxSortant FK
    }
    MentionTransmise {
        int Id PK
        int IdEvenement FK, UK
        int IdNotification FK
    }
    NotificationGreffe {
        int Id PK
        nvarchar Domaine UK
        nvarchar Identifiant UK
        int IdAction FK
        int IdProcedure FK
        int IdEvenement FK
        int IdDossier FK
        int IdIdentite FK
        int IdIdentiteMandataire FK
        int IdEncaissement FK
    }
    NotificationObjet {
        int Id PK
        int IdNotification FK, UK
        nvarchar TypeNotification UK
    }
    NotificationBris {
        int Id PK
        nvarchar IdentifiantBris UK
        int IdDemande FK
    }
    LotInscription {
        int Id PK
        nvarchar NumeroEdi UK
        int IdCreancierEmetteur FK
        int IdDemande FK
        int IdFacture FK
    }
    InscriptionRecue {
        int Id PK
        int IdLotInscription FK, UK
        nvarchar NumeroEdi UK
        int IdSurete FK
        int IdDemande FK
        int IdIdentiteCreancier FK
    }
    DebiteurRecu {
        int Id PK
        int IdInscriptionRecue FK, UK
        int Ordre UK
        int IdIdentite FK
        int IdPartieSurete FK
    }
    CreancierEmetteur {
        int Id PK
        nvarchar NumeroEdi UK
        int IdIdentite FK
    }
    TarifInscription {
        int Id PK
        nvarchar TypeSurete UK
        bit EstRenouvellement UK
        bit EstParCourrier UK
    }
    LotSurveillance {
        int Id PK
        nvarchar NumeroEdi UK
        int IdDemande FK
        int IdClient FK
    }
    DebiteurSurveille {
        int Id PK
        nvarchar NumeroSurveillance UK
        int IdLotSurveillance FK
        int IdPersonne FK
    }
    EquivalenceCode {
        int Id PK
        nvarchar Partenaire UK
        nvarchar Liste UK
        nvarchar CodeGreffe UK
    }
    FluxEntrant {
        int Id PK
        nvarchar CodeEdi UK
        int IdFichier FK
    }
    FichierEntrant {
        int Id PK
        nvarchar CodeEdi UK
        nvarchar Nom UK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `edi.KbisTransmis` | un Kbis envoyé à Infogreffe et son retour | `IdDossier`, `GenereLe` | IdDossier → `rcs.Dossier`, IdDemande → `rcs.Demande`?, IdDocument → `doc.Document`? | EstDernier, EstValide ; CategorieErreur | GenereLe, TransmisLe, RetourLe |
| `edi.LiasseEnvoyee` | une liasse envoyée aux partenaires sociaux et fiscaux | `IdAction`, `CreeLe` | IdAction → `rcs.Action` | Etat borné | CreeLe, EnvoyeeLe |
| `edi.LiasseDestinataire` | un destinataire d'une liasse et ses retours | `IdLiasseEnvoyee`, `Destinataire` | IdLiasseEnvoyee → `edi.LiasseEnvoyee` | Etat borné | EnvoyeeLe, dates de retour |
| `edi.AvisInsee` | un avis reçu de l'INSEE sur un SIREN | `NumeroLiaison`, `Siren`, `RecuLe` | IdPersonne → `rcs.Personne`? | Evenement ; EstEnProbleme | RecuLe, DateEvenement |
| `edi.DemandeSiren` | une demande de SIREN à l'INSEE et sa réponse | `NumeroLiaison` | IdDonneesEnvoyees → `doc.Document`?, IdDonneesRecues → `doc.Document`? | Etat borné | EnvoyeeLe, RecueLe |
| `edi.AvisBanqueFrance` | un avis envoyé à la Banque de France, sur un jugement ou une inscription | `Nature`, `IdV2` | IdDossier → `rcs.Dossier`?, IdProcedure → `pcol.ProcedureCollective`?, IdFluxSortant → `edi.FluxSortant`? | Nature : Jugement, Rcs ; Etat borné | EnvoyeLe, DateEffet |
| `edi.MentionTransmise` | une mention d'office transmise au greffe du siège | `IdEvenement` | IdEvenement → `pcol.Evenement`?, IdNotification → `edi.NotificationGreffe`? | TypeMention | DateEffet, DateJugement, ExtraiteLe |
| `edi.NotificationGreffe` | une notification envoyée à un autre greffe ou reçue de lui | `Domaine`, `Identifiant` | IdAction → `rcs.Action`?, IdProcedure → `pcol.ProcedureCollective`?, IdEvenement → `pcol.Evenement`?, IdDossier → `rcs.Dossier`?, IdIdentite → `rcs.Identite`?, IdIdentiteMandataire → `rcs.Identite`?, IdEncaissement → `fac.Encaissement`? | Domaine : Rcs, Judiciaire ; TypeNotification ; Etat borné ; Greffe | GenereeLe, EnvoyeeLe, RecueLe, TraiteeLe |
| `edi.NotificationObjet` | un objet d'une notification, avec sa date d'effet | `IdNotification`, `TypeNotification` | IdNotification → `edi.NotificationGreffe`, IdAdresseOrigine → `rcs.Adresse`? | TypeNotification | DateEffet |
| `edi.NotificationBris` | une notification reçue des registres européens | `IdentifiantBris` | IdDemande → `rcs.Demande`?, IdDocument → `doc.Document`? | Etat borné | RecueLe, TraiteeLe |
| `edi.LotInscription` | un envoi groupé d'inscriptions de sûretés d'un créancier | `NumeroEdi` | IdCreancierEmetteur → `edi.CreancierEmetteur`, IdDemande → `rcs.Demande`?, IdFacture → `fac.Facture`? | Etat borné | RecuLe |
| `edi.InscriptionRecue` | une inscription d'un lot, telle que reçue et telle qu'inscrite | `IdLotInscription`, `NumeroEdi` | IdLotInscription → `edi.LotInscription`, IdSurete → `rcs.Surete`?, IdDemande → `rcs.Demande`?, IdIdentiteCreancier → `rcs.Identite`? | TypeSurete, MotifRejetInscription ; Etat borné | DateInscription, DateExpiration ; montants decimal(19,4) |
| `edi.DebiteurRecu` | un débiteur d'une inscription reçue | `IdInscriptionRecue`, `Ordre` | IdInscriptionRecue → `edi.InscriptionRecue`, IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`?, IdPartieSurete → `rcs.PartieSurete`? | — | — |
| `edi.CreancierEmetteur` | un créancier autorisé à envoyer des lots | `NumeroEdi` | IdIdentite → `rcs.Identite`, IdAdresse → `rcs.Adresse`? | Groupe | ModifieLe |
| `edi.TarifInscription` | l'article facturé selon le type d'inscription reçue | `TypeSurete`, `EstRenouvellement`, `EstParCourrier` | — | TypeSurete | — |
| `edi.LotSurveillance` | un envoi groupé de demandes de surveillance | `NumeroEdi` | IdDemande → `rcs.Demande`?, IdClient → `fac.Client`? | Etat borné | RecuLe, ClosLe |
| `edi.DebiteurSurveille` | une société surveillée pour un client | `NumeroSurveillance` | IdLotSurveillance → `edi.LotSurveillance`?, IdPersonne → `rcs.Personne`?, IdAdresse → `rcs.Adresse`? | MotifRejetSurveillance ; Etat borné ; NumeroEchange | DemandeeLe |
| `edi.EquivalenceCode` | le code d'un partenaire pour un code du greffe | `Partenaire`, `Liste`, `CodeGreffe` | — | Partenaire, Liste | — |
| `edi.FluxEntrant` | une demande contenue dans un fichier reçu (déjà en place, EDI-068) | `CodeEdi` | IdFichier → `edi.FichierEntrant` | Etat borné | CreeLe, IntegreLe |
| `edi.FichierEntrant` | un fichier reçu d'un partenaire (déjà en place, EDI-068) | `CodeEdi`, `Nom` | — | Etat borné | CreeLe, TraiteLe |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `edi.LiasseEnvoyee` | `CFE_LIASSE_XML_FILE`, `CFE_LOT_ACTION` | Liasses envoyées jusqu'au 22/02/2021, ancien format : même objet, un lecteur. | 1 |
| `edi.LiasseDestinataire` | `CFE_LIASSE_XML`, `CFE_LOT_DESTINATAIRE` | Destinataires des liasses de l'ancien format. | 0 |
| `edi.AvisInsee` | `AVISIR`, `AVISIR_HISTO` | Avis reçu de l'INSEE sur un SIREN, 2 lecteurs ; réuni avec AVISIR_HISTO, de même forme. | 2 |
| `edi.AvisBanqueFrance` | `EDI_BDF_RCS`, `EDI_BDF` | Avis RCS envoyé à la Banque de France (V3 déjà branchée, 2 lecteurs) : Nature = Rcs. | 4 |
| `edi.NotificationGreffe` | `NOTIFICATION_RCS_XML`, `NOTIFICATION_RCS`, `NOTIFICATION_JUD_XML`, `NOTIFICATION_RCS_XML_DETAIL`, `NOTIFICATION_RCS_XML_MANDATAIRE` | Une ligne = une notification à un autre greffe. Réunie avec les notifications judiciaires (9 colonnes de suivi de même nom). | 7 |
| `edi.InscriptionRecue` | `EDI_IM_INSCRIPTION`, `EDI_IM_ORIGINE` | Une inscription reçue dans un lot, réunie avec EDI_IM_ORIGINE (88 678 pour 88 678). | 0 |
| `edi.DebiteurSurveille` | `EDI_IS_DEBITEUR` | Une ligne = une société surveillée pour un client. | 0 |
| `edi.SocieteSurveillee` | `DEBITEUR_TRANSCOD_NUMDEB` | Le numéro sous lequel les partenaires connaissent une entreprise à une adresse. | 2 |
| `edi.EvenementTransmis` | `EXPERIAN_HISTO_CENTRALISATION` | Un événement d'instance déjà transmis, et son rang chez le partenaire. | 2 |
| `edi.EquivalenceCode` | `CODE_EDI_BODACC_JUDICIAIRE`, `CODE_MOTIF_IFG`, `CODE_MOTIF_INPI`, `CODE_EDI_JAL_JUDICIAIRE`, `DEMAT_GEIDE_PARAMETRAGE`, `TYPE_MENTION_BDF`, `EDI_IS_CATALOGUE`, `EXPERIAN_CORRESP_EDI`, `EXPERIAN_PARAM_IP`, `CODE_EVENEMENT_EXPERIAN`, `INFOGREFFE_J22`, `INFOGREFFE_J29`, `INFOGREFFE_J32`, `TYPE_NOTIF_EVENEMENT`, `TYPE_CFEC`, `WEB_PARAMETRAGE` | Équivalences de codes avec un partenaire : seize petites tables de même forme (code RIG, code partenaire, libellé), une seule. | 3 |
| `edi.FichierEntrant` | `EDI_FICHIER` | Fichier reçu d'un partenaire : la V3 a déjà cette table (EDI-068). | 0 |

### 4.17 Documents

```mermaid
erDiagram
    Document |o--o{ Document : "IdDocumentPdf"
    Document ||--o| ContenuDocument : "IdDocument"
    Document ||--o{ Piece : "IdDocument"
    rcs_Action |o--o{ Piece : "IdAction"
    rcs_Depot |o--o{ Piece : "IdDepot"
    rcs_PassageCfe |o--o{ Piece : "IdPassageCfe"
    rcs_Surete |o--o{ Piece : "IdSurete"
    rcs_FormaliteSurete |o--o{ Piece : "IdFormaliteSurete"
    rcs_Divergence |o--o{ Piece : "IdDivergence"
    pcol_Instance |o--o{ Piece : "IdInstance"
    pcol_ProcedureCollective |o--o{ Piece : "IdProcedure"
    pcol_Decision |o--o{ Piece : "IdDecision"
    pcol_Evenement |o--o{ Piece : "IdEvenement"
    Document ||--o{ DocumentSuivi : "IdDocument"
    rcs_Dossier |o--o{ DocumentFige : "IdDossier"
    rcs_Surete |o--o{ DocumentFige : "IdSurete"
    rcs_Relance |o--o{ DocumentFige : "IdRelance"
    pcol_Decision ||--o| Minute : "IdDecision"
    Document ||--o{ Minute : "IdDocument"
    pcol_Magistrat |o--o{ Minute : "IdMagistrat"
    ref_GreffierAssermente |o--o{ Minute : "IdGreffier"
    Document ||--o{ Signature : "IdDocument"
    Document |o--o{ Signature : "IdDocumentSigne"
    pcol_Decision |o--o{ Signature : "IdDecision"
    pcol_Instance |o--o{ Signature : "IdInstance"
    pcol_Magistrat |o--o{ Signature : "IdMagistrat"
    ref_GreffierAssermente |o--o{ Signature : "IdGreffier"
    pcol_Instance |o--o{ CodeBarre : "IdInstance"
    pcol_ProcedureCollective |o--o{ CodeBarre : "IdProcedure"
    Document ||--o{ PaquetNumerise : "IdDocument"
    PaquetNumerise ||--o{ PageReconnue : "IdPaquetNumerise"
    PaquetNumerise ||--o{ DocumentReconnu : "IdPaquetNumerise"
    Document |o--o{ DocumentReconnu : "IdDocument"
    Document {
        int Id PK
        nvarchar Empreinte UK
        int IdV2 UK
        int IdDocumentPdf FK
    }
    ContenuDocument {
        int Id PK
        int IdDocument FK, UK
    }
    Piece {
        int Id PK
        int IdDocument FK, UK
        int Ordre UK
        int IdAction FK
        int IdDepot FK
        int IdPassageCfe FK
        int IdSurete FK
        int IdFormaliteSurete FK
        int IdDivergence FK
        int IdInstance FK
        int IdProcedure FK
        int IdDecision FK
        int IdEvenement FK
    }
    DocumentSuivi {
        int Id PK
        int IdDocument FK, UK
        date SurvenuLe UK
    }
    DocumentFige {
        int Id PK
        int IdDossier FK, UK
        nvarchar Nature UK
        date DelivreLe UK
        int IdSurete FK
        int IdRelance FK
    }
    Minute {
        int Id PK
        int IdDecision FK, UK
        int IdDocument FK
        int IdMagistrat FK
        int IdGreffier FK
    }
    Signature {
        int Id PK
        int IdDocument FK, UK
        nvarchar Role UK
        int Ordre UK
        int IdDocumentSigne FK
        int IdDecision FK
        int IdInstance FK
        int IdMagistrat FK
        int IdGreffier FK
    }
    CodeBarre {
        int Id PK
        nvarchar Numero UK
        int IdInstance FK
        int IdProcedure FK
    }
    PaquetNumerise {
        int Id PK
        int IdDocument FK
    }
    PageReconnue {
        int Id PK
        int IdPaquetNumerise FK, UK
        nvarchar NumeroPage UK
    }
    DocumentReconnu {
        int Id PK
        int IdPaquetNumerise FK, UK
        nvarchar Pages UK
        int IdDocument FK
    }
    MentionCopie {
        int Id PK
        nvarchar Code UK
    }
    Scanner {
        int Id PK
        nvarchar Nom UK
    }
    ProfilScanner {
        int Id PK
        int IdCompte FK, UK
        nvarchar Nom UK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `doc.Document` | un document : son nom, sa nature, sa taille, son empreinte | `Empreinte`, `IdV2` | IdDocumentPdf → `doc.Document`? | NatureDocument, CategorieDocument ; Extension | CreeLe, ArchiveLe |
| `doc.ContenuDocument` | les octets d'un document (même Id que le document) | `IdDocument` | IdDocument → `doc.Document` | — | — |
| `doc.Piece` | le rattachement d'un document à ce qu'il accompagne : action, dépôt, passage, sûreté, formalité, instance, procédure, décision, événement, divergence (un seul) | `IdDocument`, `Ordre` | IdDocument → `doc.Document`, IdAction → `rcs.Action`?, IdDepot → `rcs.Depot`?, IdPassageCfe → `rcs.PassageCfe`?, IdSurete → `rcs.Surete`?, IdFormaliteSurete → `rcs.FormaliteSurete`?, IdDivergence → `rcs.Divergence`?, IdInstance → `pcol.Instance`?, IdProcedure → `pcol.ProcedureCollective`?, IdDecision → `pcol.Decision`?, IdEvenement → `pcol.Evenement`? | Deposant borné ; Etat borné ; CHECK : un seul lien rempli | DatePiece, RecueLe, SupprimeeLe |
| `doc.DocumentSuivi` | une consultation ou un geste sur un document | `IdDocument`, `SurvenuLe` | IdDocument → `doc.Document` | Geste borné ; Auteur | SurvenuLe |
| `doc.DocumentFige` | un Kbis ou un état délivré, tel que délivré | `IdDossier`, `Nature`, `DelivreLe` | IdDossier → `rcs.Dossier`?, IdSurete → `rcs.Surete`?, IdRelance → `rcs.Relance`? | Nature : Kbis, Etat ; Contenu en JSON (rubriques, lignes) | DelivreLe |
| `doc.Minute` | la minute d'une décision : son document, ses signataires, ses suppléments | `IdDecision` | IdDecision → `pcol.Decision`, IdDocument → `doc.Document`, IdMagistrat → `pcol.Magistrat`?, IdGreffier → `ref.GreffierAssermente`? | ModeleDocument | ImprimeeLe |
| `doc.Signature` | une signature posée ou demandée sur un document | `IdDocument`, `Role`, `Ordre` | IdDocument → `doc.Document`, IdDocumentSigne → `doc.Document`?, IdDecision → `pcol.Decision`?, IdInstance → `pcol.Instance`?, IdMagistrat → `pcol.Magistrat`?, IdGreffier → `ref.GreffierAssermente`? | Role : Juge, Greffier ; Etat borné | DemandeeLe, SigneeLe |
| `doc.CodeBarre` | un code-barres imprimé, qui dit où ranger la page numérisée | `Numero` | IdInstance → `pcol.Instance`?, IdProcedure → `pcol.ProcedureCollective`? | NatureDocument | — |
| `doc.PaquetNumerise` | un paquet de pages numérisées à reconnaître | — | IdDocument → `doc.Document`, IdCompte → `soc.Compte`? | — | NumeriseLe |
| `doc.PageReconnue` | un repère lu sur une page d'un paquet | `IdPaquetNumerise`, `NumeroPage` | IdPaquetNumerise → `doc.PaquetNumerise` | Nature bornée | — |
| `doc.DocumentReconnu` | une pièce découpée d'un paquet, à valider | `IdPaquetNumerise`, `Pages` | IdPaquetNumerise → `doc.PaquetNumerise`, IdDocument → `doc.Document`? | EstEnErreur | CreeLe, TraiteLe |
| `doc.MentionCopie` | la mention imprimée sur une copie (certifiée, exécutoire) | `Code` | — | — | — |
| `doc.Scanner` | un scanner déclaré | `Nom` | — | EstActif | — |
| `doc.ProfilScanner` | les réglages de numérisation d'un agent | `IdCompte`, `Nom` | IdCompte → `soc.Compte` | EstPartage | — |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `doc.Document` | `GED_RIG` | Une ligne = un document. Les octets vont à part : une liste de pièces ne les lit jamais (regles.md § 11). | 19 |
| `doc.Piece` | `VIDIGED_INDEX`, `DIVERGENCE_PJ`, `ACTION_RCS_GED_ANNEXES`, `DEPOT_RCS_GED_ANNEXES`, `PASSAGE_CFE_GED_ANNEXES`, `INSCRIPTION_GED_ANNEXES`, `FORMALITE_ENDETTEMENT_GED_ANNEXES`, `INSCRIPTION_GED_BORDEREAU_REQUISITION`, `VIDIGED_DJ` | Pièce d'un dossier judiciaire (nature, déposant, objet) : 15 lecteurs. Le fichier va dans Document, l'envoi à Infogreffe dans Transmission. | 20 |
| `doc.DocumentFige` | `DOCUMENT_FIGE`, `LIGNE_FIGEE` | Un Kbis ou un état délivré, figé. Réuni avec ses lignes : un document délivré se relit entier, jamais ligne à ligne. | 0 |
| `doc.Signature` | `OODRIVE_DOCUMENT_SIGNE`, `SIGNATURE_DOCUMENT`, `SIGNATURE_CREANCE_COMMERCIALE_INCONTESTEE` | Deux signatures (juge, greffier) dans 12 colonnes doublées : une ligne par signature. | 2 |

### 4.18 Référentiels et socle

```mermaid
erDiagram
    MenuOnglet ||--o{ MenuOngletSousMenu : "IdMenuOnglet"
    Commune {
        int Id PK
        nvarchar CodeInsee UK
        nvarchar Nom UK
    }
    DateTravail {
        int Id PK
        nvarchar Code UK
    }
    GreffierAssermente {
        int Id PK
        nvarchar Abrege UK
    }
    InformationGreffe {
        int Id PK
        nvarchar CodeGreffe UK
    }
    MenuOnglet {
        int Id PK
        nvarchar Code UK
    }
    MenuOngletSousMenu {
        int Id PK
        nvarchar Onglet UK
        nvarchar SousMenu UK
        int IdMenuOnglet FK
    }
    MenuSousMenuProcessus {
        int Id PK
        nvarchar SousMenu UK
        nvarchar Fonction UK
    }
    FonctionParForme {
        int Id PK
        nvarchar FormeJuridique UK
        nvarchar FonctionDirigeant UK
    }
    PieceParForme {
        int Id PK
        nvarchar FormeJuridique UK
        nvarchar TypeActe UK
    }
    Institution {
        int Id PK
        nvarchar Code UK
    }
    LigneSupprimee {
        int Id PK
        nvarchar TableV3 UK
        int IdLigne UK
    }
    Correspondance {
        int Id PK
        nvarchar TableV2 UK
        int IdV2 UK
        nvarchar TableV3 UK
    }
    AncienNumero {
        int Id PK
        nvarchar Origine UK
        nvarchar AncienNumero UK
    }
```

| Table | Une ligne = | Clé métier | Liens | Statuts et codes | Ce qui est daté |
|---|---|---|---|---|---|
| `ref.Commune` | une commune de l'INSEE | `CodeInsee`, `Nom` | — | Departement | — |
| `ref.CommuneOrganisme` | les organismes qui reçoivent les liasses REGENT d'une commune (REF-115) | `IdCommune` | IdCommune → `ref.Commune` | ChambreMetiers, Urssaf, Insee, ChambreAgriculture, Rsi | — |
| `ref.DateTravail` | une date de travail nommée du greffe | `Code` | — | — | DateTravail |
| `ref.GreffierAssermente` | un greffier qui signe | `Abrege` | IdCompte → `soc.Compte`? | Civilite, Statut ; EstActif | — |
| `ref.InformationGreffe` | le greffe de la base : nom, formes pour les éditions, coordonnées | `CodeGreffe` | IdAdresse → `rcs.Adresse`? | Greffe | — |
| `ref.MenuOnglet` | un onglet du menu, lu par les alertes | `Code` | — | — | — |
| `ref.MenuOngletSousMenu` | un sous-menu rangé dans un onglet | `Onglet`, `SousMenu` | IdMenuOnglet → `ref.MenuOnglet` | MenuSousMenu | — |
| `ref.MenuSousMenuProcessus` | un écran rangé dans un sous-menu | `SousMenu`, `Fonction` | — | MenuSousMenu | — |
| `ref.FonctionParForme` | une fonction de dirigeant admise pour une forme juridique | `FormeJuridique`, `FonctionDirigeant` | — | FormeJuridique, FonctionDirigeant ; EstObligatoire | — |
| `ref.PieceParForme` | une pièce attendue pour une forme juridique | `FormeJuridique`, `TypeActe` | — | FormeJuridique, TypeActe | — |
| `ref.Institution` | une administration ou un partenaire destinataire de courriers | `Code` | — (son bloc d'adresse est du texte) | Type ; EstActive | — |
| `soc.LigneSupprimee` | une ligne retirée d'une table, gardée entière en JSON : qui, quand, pourquoi | `TableV3`, `IdLigne` | IdCompte → `soc.Compte`? | Confidentielle (prévention) | SupprimeeLe |
| `imp.Correspondance` | où est passée une ligne V2 : table et identifiant V2, table et identifiant V3 | `TableV2`, `IdV2`, `TableV3` | — | Sort : Reprise, Fusionnee, Ecartee | — |
| `imp.AncienNumero` | un numéro d'un logiciel d'avant la V2 | `Origine`, `AncienNumero` | — | — | — |

**Réunions et découpages** (fichiers : annexe B)

| Cible principale | Tables V2 | Ce que ça apporte | Fichiers |
|---|---|---|---:|
| `ref.InformationGreffe` | `INFO_GREFFE`, `PARAM_EDITIONS` | Une ligne : le nom du greffe et ses formes (majuscules, « du », « de la ») pour les éditions, 10 lecteurs ; c'est le greffe. | 26 |
| `soc.LigneSupprimee` | `DEMANDE_EDITION_SUPPRIMEE`, `DEPOT_RCS_HISTO`, `ACTE_DEPOSE_HISTO`, `INSCRIPTION_HISTO`, `PROCEDURE_COLLECTIVE_SUPPRIMEE`, `INSTANCE_SUPPRIMEE`, `AUDIENCE_CABINET_SUPPRIMEE`, `PREVENTION_SUPPRIMEE`, `MESURE_SUPPRIMEE`, `VIDIGED_INDEX_SUPPR` | 237 dépôts supprimés (3 encore présents) : une ligne supprimée se range dans la table commune des suppressions. | 2 |
| `imp.AncienNumero` | `CORRESP_GAGI_RIG`, `CORRESP_MIGRATION_RIG`, `CORRESP_ORACLE_RIG`, `MIGRATION_ID` | Anciens numéros d'avant la V2 : quatre tables de même forme, déjà réunies par REC-009 ; passent de rec à imp quand rec disparaît. | 0 |
| `num.Archive` | `NUMERO_METIER_SAVE_CDU` | Déjà reprise (NUM-005). | 0 |
| `num.CodeLiaison` | `GREFFE_NUMERO_LIAISON` | Déjà reprise par la numérotation (NUM-005). | 0 |
| `num.Compteur` | `NUMERO_METIER` | Déjà reprise : dernier numéro donné par série (NUM-001). La table visée par chaque compteur prend son nom V3 dans la migration qui la renomme. | 1 |
| `num.Signalement` | `NUMERO_CHRONO_MANQUANT` | Déjà reprise : trous de numérotation déclarés (NUM-005). | 0 |
| `soc.CodeEvenement` | `CODE_JET` | Codes du journal technique : la V3 a déjà les siens (SOC-018). | 1 |
| `soc.Compte` | `UTILISATEUR` | Déjà reprise : comptes des agents (SOC-001). | 59 |
| `soc.CompteFonction` | `EXPRESSO_DROITS` | Déjà reprise : droits directs d'un agent (SOC-002). | 0 |
| `soc.CompteRole` | `HABILIT_UTILISATEUR_ROLE_USER`, `UTILISATEUR_A_POUR_ROLE` | Déjà reprise : rôles d'un agent (SOC-002). | 0 |
| `soc.CourrielEnvoye` | `DEMANDE_EDITION_EMAIL`, `EMAIL_ENVOYE`, `DEMANDE_EMAIL` | Courriel à envoyer pour une édition : même contenu que EMAIL_ENVOYE, un état AEnvoyer / Envoye / Echec les réunit. | 6 |
| `soc.ErreurTechnique` | `BODACC_AUTO_ERREUR`, `DOCUMENT_DOSSIER_ERREUR` | Une ligne = une erreur d'édition signalée : la V3 a déjà sa table (SOC-017), son écran y passe. | 2 |
| `soc.FileTraitement` | `FILE_TRAITEMENT` | File des pièces à signer : la V3 a la sienne (SOC-011). Seules les pièces non signées à la bascule comptent, il ne doit pas en rester. | 1 |
| `soc.Fonction` | `PROCESSUS_ET_FONCTIONALITE`, `EXPRESSO_MENU` | Déjà reprise : fonctions ouvrables (SOC-002). | 0 |
| `soc.Journal` | `AUDIT_IMPORT_RAPTURE` | Trace des valeurs changées par un retour d'audience : le journal de la V3 garde l'avant et l'après. | 0 |
| `soc.ListeDiffusion` | `LISTE_DISTRIBUTION_MAIL` | Déjà la même table dans la V3 (SOC-006). | 0 |
| `soc.ModeleCourriel` | `MAIL_TEMPLATE` | Déjà la même table dans la V3 (SOC-006). | 0 |
| `soc.ModeleMessage` | `EMAIL_MODEL` | Déjà la même table dans la V3 (SOC-006). | 4 |
| `soc.ModeleMessageListe` | `EMAIL_MODEL_LISTE_DISTRIB_DEFAUT` | Déjà la même table dans la V3 (SOC-006). | 0 |
| `soc.ParametreGreffe` | `GREFFE_PARAMETRE` | Déjà reprise (SOC-003). | 0 |
| `soc.Preference` | `PARAMETRE_UTILISATEUR` | Un réglage personnel de plus : même objet que soc.Preference (SOC-013). ref.ParametreUtilisateur (lot 4) disparaît, son seul lecteur (EcrivainRequetesMetier.cs) change de table. | 2 |
| `soc.Reglage` | `PARAMETRAGE` | Déjà reprise : réglages du greffe (SOC-003), avec leur texte d'origine. | 1 |
| `soc.Role` | `HABILIT_ROLE_USER`, `UTILISATEUR_ROLE` | Déjà reprise : rôles (SOC-002). | 0 |
| `soc.RoleFonction` | `HABILIT_ROLE_USER_PROCESSUS`, `COMPOSER_HABILITATION` | Déjà reprise : droits d'un rôle (SOC-002). | 0 |
| `soc.Service` | `SERVICE` | Déjà reprise (SOC-004). | 0 |
| `soc.TraceEnvoi` | `DEMANDE_EDITION_EMAIL_RETRY`, `EMAIL_ENVOI_TRACE` | Un nouvel essai d'envoi (112 458) : une trace comme celles que la V3 écrit déjà. | 1 |

## 5. Les listes de codes

143 listes gardent une table, toutes de la forme du § 2.3. « Lignes » = lignes V2 qui portent un code de la liste.

| Liste V3 | Table V2 | Codes | Lignes | Lecteurs | Lot |
|---|---|---:|---:|---:|---|
| `ref.AncienCodeGreffe` | `ANCIEN_CODE_GREFFE` | 118 | — | 2 | 16 |
| `ref.Calendrier` | `CALENDRIER` | 3 | 7 423 | 2 | 16 |
| `ref.CategorieJuridique` | `CATEGORIE_JURIDIQUE` | 35 | 27 886 | 3 | 16 |
| `ref.ChambreMetier` | `CHAMBRE_METIER` | 152 | 9 | — | 24 |
| `ref.Civilite` | `CIVILITE` | 6 | 4 254 996 | 29 | 16 |
| `ref.CodeApe` | `CODE_APE` | 592 | 33 357 | — | 16 |
| `ref.CodeNaf` | `CODE_NAF` | 1 479 | 1 650 730 | — | 16 |
| `ref.CodeSituation` | `CODE_SITUATION` | 6 | 42 500 | — | 16 |
| `ref.Departement` | `DEPARTEMENT` | 107 | — | 1 | 16 |
| `ref.Entite` | `ENTITE` | 125 | 5 619 930 | 2 | 16 |
| `ref.FormeJuridique` | `FORME_JURIDIQUE_UTI` | 510 | 1 175 990 | 21 | 16 |
| `ref.Greffe` | `CODE_GREFFE` | 275 | 1 608 233 | 25 | 16 |
| `ref.Juridiction` | `JURIDICTION_EXTERIEURE` | 271 | 1 927 | 6 | 20 |
| `ref.MenuSousMenu` | `MENU_SOUSMENU` | 60 | 760 | 1 | 16 |
| `ref.Monnaie` | `MONNAIE` | 180 | 2 380 696 | 3 | 16 |
| `ref.Motif` | `CODE_MOTIF` | 132 | 386 013 | 1 | 19 |
| `ref.Nationalite` | `NATIONALITE` | 209 | 668 161 | 1 | 16 |
| `ref.Pays` | `PAYS` | 212 | 3 376 169 | 16 | 16 |
| `ref.PieceIdentite` | `PIECE_IDENTITE` | 5 | 41 925 | — | 16 |
| `ref.QualificationProfession` | `QUALIF_PROFESSION` | 29 | 1 505 | 1 | 16 |
| `ref.SensDateEntourage` | `SENS_DATE_ENTOURAGE` | 6 | 20 024 | — | 16 |
| `ref.Statut` | `STATUT` | 20 | 838 | 2 | 16 |
| `ref.StatutLocal` | `STATUT_LOCAL` | 6 | 62 048 | — | 16 |
| `ref.TypeAdresse` | `TYPE_ADRESSE` | 31 | 731 815 | 2 | 16 |
| `ref.TypeGreffe` | `TYPE_GREFFE` | 6 | 275 | 6 | 16 |
| `ref.TypeVoie` | `TYPE_VOIE` | 183 | 475 305 | 18 | 16 |
| `rcs.CategorieBien` | `TYPE_CATEGORIE_BIEN` | 17 | 2 368 | 1 | 18 |
| `rcs.CategorieDepot` | `CATEGORIE_DEPOT` | 49 | 1 140 798 | 7 | 18 |
| `rcs.CategorieEtablissement` | `CATEGORIE_ETBLS_CFE` | 5 | 313 889 | — | 18 |
| `rcs.CentreFormalites` | `CFE` | 8 | 523 181 | — | 24 |
| `rcs.DestinationEtablissement` | `DESTINATION_ETBLS_CFE` | 10 | 121 124 | — | 18 |
| `rcs.DureeSociete` | `CODE_DUREE_SOCIETE` | 4 | 120 | 1 | 17 |
| `rcs.EtatEtablissement` | `ETAT_ETBLS_CFE` | 10 | 235 609 | — | 18 |
| `rcs.FonctionDirigeant` | `FONCTION_DIRIGEANT` | 145 | 409 576 | 10 | 17 |
| `rcs.FormePiece` | `FORME_PIECE` | 19 | 596 725 | — | 18 |
| `rcs.GestionDiligence` | `NATURE_DILIGENCE_GESTION` | 2 | 25 | 3 | 16 |
| `rcs.GroupeDiligence` | `NATURE_DILIGENCE_GROUPE` | 3 | 22 | 3 | 16 |
| `rcs.IntervenantRelance` | `AUTEUR`, `INTERVENANT` | 9 | 427 654 | — | 16 |
| `rcs.LieuExercice` | `LIEU_EXERCICE_CFE` | 10 | 38 575 | — | 18 |
| `rcs.ModeArrivee` | `MODE_ARRIVEE` | 8 | 4 540 376 | 2 | 19 |
| `rcs.ModeExploitation` | `MODE_EXPLOITATION` | 11 | 245 505 | 3 | 18 |
| `rcs.MotifDiligence` | `MOTIF_DILIGENCE` | 6 | 156 699 | — | 16 |
| `rcs.MotifDivergence` | `DIVERGENCE_TYPE_MOTIF` | 8 | 96 | — | 17 |
| `rcs.MotifImmatriculation` | `MOTIF_IMMAT` | 12 | 210 873 | — | 17 |
| `rcs.MotifNonInscrit` | `TYPE_NON_INSCRIT` | 13 | 34 848 | — | 17 |
| `rcs.MotifRejetCasier` | `CODE_REJET` | 39 | — | 1 | 18 |
| `rcs.NatureActe` | `NATURE_ACTE` | 81 | 37 203 | — | 18 |
| `rcs.NatureActivite` | `NATURE_ACTIVITES` | 25 | 67 321 | — | 18 |
| `rcs.NatureDiligence` | `NATURE_DILIGENCE` | 43 | 157 465 | 6 | 16 |
| `rcs.OrganeCollegial` | `TYPE_COLLEGIAL` | 9 | 6 479 | — | 17 |
| `rcs.RegimeMatrimonial` | `CODE_REGIME_MAT` | 13 | 17 949 | — | 17 |
| `rcs.RoleEntourage` | `ROLE_ENTOURAGE` | 52 | 88 835 | 1 | 18 |
| `rcs.TypeActe` | `ABREGE_PIECE` | 743 | 1 925 583 | 11 | 18 |
| `rcs.TypeActeSurete` | `CODE_ACTE_END` | 39 | 76 453 | 1 | 18 |
| `rcs.TypeBien` | `TYPE_BIEN` | 17 | 33 102 | — | 18 |
| `rcs.TypeCommande` | `COMMANDE_TYPE` | 28 | 864 175 | — | 19 |
| `rcs.TypeDivergence` | `DIVERGENCE_REFERENCE` | 13 | 7 885 | 1 | 17 |
| `rcs.TypeEvenementRegistre` | `CODE_EVENEMENT_RCS` | 650 | 1 587 745 | 11 | 18 |
| `rcs.TypeExercice` | `TYPE_EXERCICE` | 5 | 648 368 | — | 18 |
| `rcs.TypeInscriptionRegistre` | `TYPE_INS_RCS` | 7 | 571 520 | — | 18 |
| `rcs.TypeLiasse` | `TYPE_LIASSE_CFE` | 32 | 495 902 | 1 | 24 |
| `rcs.TypeMention` | `CODE_MENTION` | 650 | 880 644 | 7 | 18 |
| `rcs.TypeMentionSurete` | `TYPE_MMA` | 59 | 6 710 | 3 | 18 |
| `rcs.TypeOrigineFonds` | `ORIGINE_FONDS` | 53 | 253 120 | 3 | 18 |
| `rcs.TypePatrimoine` | `TYPE_PATRIMOINE_EI` | 4 | 262 | 2 | 20 |
| `rcs.TypeRcs` | `TYPE_RCS` | 11 | 227 261 | — | 17 |
| `rcs.TypeReclamation` | `TYPE_EVENEMENT` | 17 | 273 604 | — | 19 |
| `rcs.TypeRegistre` | `TYPE_REGISTRE` | 5 | 95 | — | 18 |
| `rcs.TypeRelance` | `TYPE_RELANCE` | 38 | 213 827 | — | 16 |
| `rcs.TypeSurete` | `TYPE_INSCRIPTION` | 32 | 348 886 | 3 | 18 |
| `pcol.AvantDireDroit` | `AVANT_DIRE_DROIT` | 3 | 428 980 | 2 | 21 |
| `pcol.Cabinet` | `CODE_CABINET` | 3 | 11 345 | 3 | 16 |
| `pcol.CategorieTae` | `CATEGORIE_TAE` | 5 | — | 1 | 20 |
| `pcol.Chambre` | `CHAMBRE` | 20 | 567 331 | 8 | 16 |
| `pcol.Contradictoire` | `CONTRADICTOIRE` | 6 | 428 345 | 2 | 21 |
| `pcol.EtatCreance` | `ETAT_CREANCE` | 7 | 367 687 | 1 | 22 |
| `pcol.EtatProcedure` | `PC_ETAT` | 89 | 62 697 | 1 | 20 |
| `pcol.ExecutionProvisoire` | `EXECUTION_PROVISOIRE` | 5 | 446 654 | 2 | 21 |
| `pcol.FamilleEvenement` | `TYPE_EVE_PRO` | 21 | 1 673 534 | — | 20 |
| `pcol.FonctionOrgane` | `FONCTION_PC` | 21 | 119 093 | 5 | 20 |
| `pcol.LienProcedure` | `LIEN_PRINCIPALE` | 17 | 133 | 1 | 20 |
| `pcol.ModeDelivrance` | `DELIVRANCE` | 14 | 11 164 | 3 | 21 |
| `pcol.ModePresentation` | `MODE_PRESENTATION` | 17 | 1 203 137 | 2 | 21 |
| `pcol.MotifCloture` | `CODE_CLOTURE` | 38 | 27 503 | 7 | 20 |
| `pcol.NatureAffaire` | `NATURE_AFFAIRE` | 530 | 522 382 | 9 | 21 |
| `pcol.NatureParticuliere` | `NAT_AFF_PART` | 44 | 495 019 | 1 | 21 |
| `pcol.OrigineInstance` | `DEMAT_ORIGINE` | 3 | 5 069 | 2 | 21 |
| `pcol.PresenceJugement` | `EDITION_JUGEMENT` | 17 | 1 096 002 | — | 21 |
| `pcol.QualiteJuridiction` | `QUALIF_JURIDICTION` | 9 | 52 743 | 1 | 21 |
| `pcol.QualiteMandataire` | `QUALIF_MANDATAIRE` | 17 | 192 | — | 20 |
| `pcol.QualitePartie` | `QUALIF_PARTIE` | 24 | 1 047 801 | 2 | 21 |
| `pcol.QualiteProcedure` | `QUALIF_PROCEDURE` | 10 | 52 725 | — | 21 |
| `pcol.RegimeProcedure` | `REGIME_PC` | 10 | 25 995 | 3 | 20 |
| `pcol.Section` | `SECTION` | 4 | 2 099 | 3 | 16 |
| `pcol.SensDecision` | `SENS_GENERAL` | 8 | 410 940 | 3 | 21 |
| `pcol.Solution` | `CODE_SOLUTION` | 34 | 30 542 | 4 | 20 |
| `pcol.TypeActeProcedure` | `CODE_ACTE_PROCE`, `LIEN_CODEACTEPROCE_ENTITEPC` | 81 | 491 797 | 10 | 20 |
| `pcol.TypeAffaire` | `CODE_AFFAIRE` | 227 | 495 019 | 22 | 21 |
| `pcol.TypeAudience` | `TYPE_AUD_CAB` | 5 | 27 871 | 3 | 16 |
| `pcol.TypeChef` | `CODE_CHEF` | 358 | 239 504 | 3 | 21 |
| `pcol.TypeChiffre` | `CODE_CHIFFRE` | 25 | — | 1 | 22 |
| `pcol.TypeClassement` | `TYPE_CLASSEMENT` | 34 | 478 857 | 14 | 16 |
| `pcol.TypeDecision` | `TYPE_DECISION` | 389 | 446 730 | 28 | 21 |
| `pcol.TypeEtapeCalendrier` | `CODE_ETAPE_CALENDRIER` | 8 | 25 641 | — | 21 |
| `pcol.TypeEvenement` | `CODE_EVE_PRO` | 649 | 1 733 350 | 27 | 20 |
| `pcol.TypeInteret` | `TYPE_INTERET` | 7 | 38 656 | — | 21 |
| `pcol.TypeJonction` | `TYPE_JONCTION` | 7 | 247 | — | 21 |
| `pcol.TypeMesure` | `TYPE_MESURE` | 9 | 1 528 | 2 | 22 |
| `pcol.TypeMission` | `CODE_MISSION` | 5 | 4 307 | 1 | 20 |
| `pcol.TypeOperationMesure` | `TYPE_OPERATION`, `TYPE_OPERATION_MESURE` | 17 | 8 298 | 3 | 22 |
| `pcol.TypeParticipant` | `TYPE_PARTICIPANT` | 11 | 1 545 | — | 22 |
| `pcol.TypePlumitif` | `CODE_PLUMITIF` | 327 | 291 985 | 2 | 16 |
| `pcol.TypePrevention` | `TYPE_PRV` | 4 | 2 339 | 1 | 22 |
| `pcol.TypeProcedure` | `TYPE_PC` | 13 | 28 424 | 2 | 20 |
| `pcol.TypeRecours` | `TYPE_RECOURS` | 29 | 4 934 | 1 | 21 |
| `pcol.TypeReponse` | `CODE_REPONSE` | 22 | 43 781 | 1 | 21 |
| `fac.CategorieArticle` | `ARTICLE_CATEGORIE` | 19 | 9 990 | 6 | 23 |
| `fac.GroupeClient` | `CLIENT_GROUPE_REF` | 16 | 21 382 | 4 | 23 |
| `fac.ModePaiement` | `MODE_PAIEMENT`, `MODE_PAIEMENT_BANQUE` | 38 | 1 514 648 | 26 | 23 |
| `fac.ModeleLettreCheque` | `CODE_LC_MODELE` | 11 | 7 | — | 23 |
| `fac.TarifBodacc` | `CODE_TARIF_BODACC` | 11 | 728 725 | 4 | 23 |
| `edi.CategorieAnnonce` | `BODACC_CATEGORIE` | 41 | 566 889 | 1 | 24 |
| `edi.CodeStatutPoste` | `SUIVI_ENVELOPPE_CODE_STATUT` | 36 | 210 206 | — | 24 |
| `edi.FamilleEdition` | `CODE_DOC_JUD` | 10 | 262 | — | 8 |
| `edi.JournalAnnonces` | `JOURNAL_ANNONCES` | 113 | 53 995 | 3 | 24 |
| `edi.ModeEnvoi` | `MODE_ENVOI` | 11 | 890 494 | 1 | 8 |
| `edi.ModeleDocument` | `MODELE_DOCUMENT` | 116 | 85 792 | 1 | 8 |
| `edi.MotifRejetAnnonce` | `MOTIF_REJET_BODACC` | 23 | 486 | — | 24 |
| `edi.MotifRejetInscription` | `EDI_IM_MOTIF_REJET` | 20 | 523 | — | 8 |
| `edi.MotifRejetSurveillance` | `EDI_IS_MOTIF_REJET` | 19 | — | — | 8 |
| `edi.MotifRenvoi` | `DEMAT_RPJC_REN_MOTIF_RENVOI` | 9 | — | — | 24 |
| `edi.NatureDocumentTribunal` | `TRIBUNAL_DIGITAL_NATURE_DOC` | 71 | 460 603 | — | 24 |
| `edi.TypeAnnonce` | `TYPE_BODACC`, `TYPE_JAL` | 264 | 758 816 | 7 | 24 |
| `edi.TypeDepotMandataire` | `DEMAT_CFEC_AJMJ_TYPE_DEPOT` | 128 | 2 927 | — | 24 |
| `edi.TypeDestinataire` | `TYPE_DESTINATAIRE` | 0 | 1 983 458 | — | 8 |
| `edi.TypeEnvoiCoffre` | `DEMAT_CFEC_PARAMETRAGE` | 71 | 293 615 | 1 | 8 |
| `edi.TypeNotification` | `TYPE_NOTIFICATION` | 21 | 20 200 | 1 | 8 |
| `edi.TypePieceDepot` | `TYPE_PJ_CREFO` | 566 | 1 233 193 | 5 | 24 |
| `edi.TypeRetourRecommande` | `PARAM_LRAR_INFOS` | 7 | 239 869 | 6 | 24 |
| `edi.ZoneRectifiee` | `SYNONYME_BODACC` | 45 | 26 779 | — | 24 |
| `doc.CategorieDocument` | `CATEGORIE_VGED` | 21 | 789 | 1 | 9 |
| `doc.NatureDocument` | `VIDIGED_PARAMETRAGE` | 251 | 270 818 | 6 | 9 |
| `doc.RegroupementWeb` | `WEBS_DOC_REGROUPEMENT` | 5 | 35 | — | 9 |

**Listes fermées** (60) : pas de table, un `CHECK` sur la colonne.

| Table V3 qui porte la règle | Listes V2 |
|---|---|
| `doc.Signature` | `OODRIVE_DOCUMENT_SIGNE_ETAT`, `SIGNATURE_DOCUMENT_ETAT` |
| `edi.Annonce` | `ETAT_BODACC`, `ETAT_PUBLICITE`, `TYPE_PUBLICITE` |
| `edi.Bordereau` | `CODE_ETAT_BORDEREAU`, `ETAT` |
| `edi.DepotDemat` | `DEMAT_ARCHIVAGE_ETAT`, `DEMAT_DCA_ETAT`, `DEMAT_ETAT`, `ETAT_DEMAT_NOTIF` |
| `edi.Edition` | `TRANSMISSION` |
| `edi.LiasseDestinataire` | `ETAT_LOT` |
| `edi.Maquette` | `TYPE_MAQUETTE` |
| `edi.ModeleDocument` | `TYPE_MODELE_DOCUMENT` |
| `edi.NotificationGreffe` | `ETAT_NOTIF`, `ETAT_TRAITMENT` |
| `edi.Transmission` | `BODACC_INFOG_ETAT`, `DEMAT_RECEN_ETAT`, `INPI_TRANS_ETAT`, `ETAT_VAX` |
| `pcol.AppelAffaire` | `ETAT_PREPARATION` |
| `pcol.Audience` | `ETAT_AUDIENCE`, `ETAT_CABINET` |
| `pcol.Decision` | `ETAT_DIFFUSION`, `ETAT_REDACTION`, `ETAT_STABILITE`, `RESSORT` |
| `pcol.EffetEtat` | `PC_ETAT_MODALITE` |
| `pcol.InstanceMagistrat` | `QUALIF_JUGE` |
| `pcol.ProcedureCollective` | `ETAT_PC`, `MODALITE_INSOLVABILITE`, `PRINCIPALE` |
| `pcol.Siege` | `TITRE_SIEGEANT` |
| `rcs.Action` | `ETAT_ACTION` |
| `rcs.BeneficiaireEffectif` | `TYPE_MODIF_BE` |
| `rcs.Demande` | `ETAT_DEMANDE` |
| `rcs.DemandeCasier` | `ETAT_CJN` |
| `rcs.Diligence` | `ETAT_DILIGENCE`, `ETAT_RELANCE` |
| `rcs.Dirigeant` | `ENGAGE_STE`, `MODIF_DIRIGEANT_CFE`, `TYPE_CONJOINT` |
| `rcs.Dossier` | `ETAT_DOSSIER` |
| `rcs.DossierMorale` | `FUSION_SCISSION_CFE`, `LIEU_LIQUIDATION_CFE` |
| `rcs.Exercice` | `ETAT_DCA` |
| `rcs.FonctionDirigeant` | `ENGAGE_STE_AFF` |
| `rcs.ImmatriculationExterieure` | `ETAT_HR`, `MAINTENU_SUPPRIME` |
| `rcs.Insaisissabilite` | `CODE_INSAISISSABILITE` |
| `rcs.Navire` | `TYPE_DOMAINE_COMMERCE_NAVIRE` |
| `rcs.Paraphe` | `CODE_PARAPHE`, `ETAT_CERTIFICAT`, `ETAT_PARAPHE` |
| `rcs.Reclamation` | `ETAT_ATTENDU` |
| `rcs.SaisineJuge` | `ETAT_JUGE_RCS` |
| `ref.FormeJuridique` | `DCA_OBLIGATOIRE` |
| `ref.PieceParForme` | `COMPATIBLE_DCA` |

## 6. Ce qui reste dans la base V2

239 tables, 24 914 423 lignes. Une table n'est pas reprise quand rien dans la V3 ne la lit et que son contenu n'a plus d'usage ; la raison de chacune est dans le `.tsv`.

| Raison | Tables | Lignes | Lesquelles |
|---|---:|---:|---|
| Moteur des écrans V2 (étapes, champs, conditions, aides) | 25 | 455 985 | `ADAPTATEUR_ETAPE`, `ADAPTATEUR_OPERATION`, `ADAPTATEUR_ULT`, `AIDE_TABLE_RIG`, `CHANTIER`, `CONDITION`, `ETAPE_OBLIGATOIRE`, `EXPRESSO_ONGLET`, `MODELE_ETAPE`, `MODELE_ETAPE_XML`, `MODELE_OPERATION`, `MODELE_OPERATION_XML`, `MODELE_PROCESSUS`, `MODELE_ULT`, `MODELE_ULT_XML`, `M_ETAPE`, `M_OPERATION`, `M_ULT`, `NATURE_ETAPE`, `PARAMETRAGE_PROCESSUS`, `PC_ETAT_SAISIE`, `PC_ETAT_ZONE`, `PROC_ETAPE`, `ULT_OP_ET_EVENEMENT_RCS`, `ULT_RECHERCHE` |
| Déjà rangées « non reprise » par l’inventaire (mortes, temporaires, techniques) | 40 | 3 487 483 | `AIRM_SYNTHESE_RNE`, `BATCH`, `CNG_REQUETES_OLD`, `CODE_ARTICLES`, `DICO_CHEMIN`, `DICO_NOM_TABLE_RIG`, `DICO_RIG`, `DICO_VAX`, `DICO_XML`, `DROIT_TMP`, `EXEC_SCRIPT_LIVRAISON`, `GESTIONNAIRE_TRS`, `GTPE_RIGDEV_BAK_20260824_163853`, `GTPF_RIGDEV_BAK_20260824_163853`, `INFORMATIQUE`, `INSEE_RADIATION_AE_JUILLET`, `INSEE_RADIATION_AE_JUIN_2026`, `NAF2003`, `PROCESSUS_ID`, `REF_ARRIVEE_MODE`, `REF_CASE_COURRIER`, `REF_HF_ETAT`, `REF_HF_TYPE`, `REF_PROFESSION_CODE`, `REF_RETOUR_MODE`, `REF_RETOUR_MOTIF`, `REGASSOCIES`, `RETRO_GJMOD`, `RETRO_GJMOTPC`, `RETRO_GJPARTI`, `RETRO_GJPC`, `RETRO_GJROLE`, `TEST_WI256_ANNONCES_INVALIDES`, `TMP_REFONTE_ADRESSE`, `ZZ_CLAUDE_TPG_DEM_BACKUP`, `ZZ_CLAUDE_TPG_ECR_BACKUP`, `ZZ_CLAUDE_TPG_FREE_BACKUP`, `ZZ_CLAUDE_TPG_PC_BACKUP`, `situer_autre_x`, `sysdiagrams` |
| Requêtes et réglages écrits en SQL sur les tables V2 | 25 | 5 121 | `CFE_CASE_LIASSE`, `CFE_CHAMP_LIASSE`, `CFE_COMPATIBILITE_EVT`, `CFE_ENTITE`, `CFE_EVENEMENT`, `CFE_EVT_GPMDL_MDL`, `CFE_GPMDL_MDL`, `CFE_GROUPE_MODULE`, `CFE_MODULE`, `CFE_NORME`, `CFE_ORDRE_GPMDL_MDL`, `CFE_REGEX`, `CFE_RUBRIQUE`, `CFE_SOUS_RUBRIQUE`, `CNG_PARAMETRAGE_REQUETES`, `PARAMETRAGE_LISTE`, `PARAMETRAGE_LISTE_XLS`, `PARAMETRAGE_LISTE_XLS_COMPOSITION`, `PARAMETRAGE_LISTE_XLS_DETAIL`, `PARAMETRAGE_LISTE_XLS_LISTE`, `PARAMETRAGE_LISTE_XLS_TYPE_LISTE`, `PILOTAGE_REQUETES`, `RECH_LOT2_AVANCE`, `STFORMA_REQ`, `TDB_REQUETES` |
| Échanges, campagnes et statistiques arrêtés | 38 | 695 746 | `ACCRE_SITUATION_DEMANDEUR`, `ACTIVITE_ORIGINE_CFE`, `ACTIVITE_SPECIALE_CFE`, `AFFILIATION_REGIME_LIASSE_CFE`, `ASSURANCE_MALADIE_CFE`, `AUTRE_ACTIVITE_DEC_CFE`, `CFE_DESTINATAIRE`, `CMD_MINITEL`, `CODE_CRITERE`, `CODE_ELECTEUR`, `CODE_STAT_CHANCELLERIE`, `COMPOSITION_HISTO`, `CORRES_SUPER`, `DEMAT_RPJC`, `EDI_INFOLEGALE`, `JOUR_NON_TRAVAILLE`, `JUSTIFICATIF_RCS`, `LIEN_PARENTE_CFE`, `LOT_INPI`, `LOT_INPI_ETAT`, `LOT_INPI_NUMEROS`, `MODELE_PREVENTIONS`, `MODELE_PREVENTIONS_CRITERES`, `MODELE_STAT_MIN`, `NATURE_EQUI_EDI`, `PREVENTION_DOS`, `PREVENTION_DOS_CRITERE`, `PREVENTION_DOS_GEN`, `PROFIL_ELECTORAL`, `STAT_MINISTERE`, `SURVEILLANCE_DEPOSITAIRE`, `SURVEILLANCE_DUREE`, `SURVEILLANCE_SOCIETE`, `TNS`, `TYPE_ELECTEUR`, `TYPE_SITUATION_DEMANDEUR`, `XML_EQUI_EDI`, `XML_REF_EDI` |
| Index et sélections recalculables | 9 | 13 260 731 | `COLLECTION`, `COLLEC_NONINSCRIT`, `ELEMENT_ID`, `LIEN_DEBITEUR`, `RIG_MOTS_DIRECTEURS_ENTRP`, `RIG_MOTS_DIRECTEUR_DATE_AUDIENCE`, `RIG_MOTS_DIRECTEUR_PCINST`, `SELECTION`, `TYPE_MOT` |
| Journaux et chaînes signées de la V2, archives VAX | 15 | 1 774 566 | `ARCHIVE_FISCALE_EXERCICE`, `AUDIT`, `FACTURE_DUPLICATA`, `GRAND_TOTAUX_PERIODIQUES_ENCAISSEMENT`, `GRAND_TOTAUX_PERIODIQUES_FACTURE`, `GRAND_TOTAUX_PERIODIQUES_TVA_FACTURE`, `JET_NP`, `JET_P`, `JET_STAGING`, `VAX_GJPARTI`, `VAX_GJROLE`, `VAX_GOORD`, `VAX_GOPARTI`, `VAX_GPREVENTION`, `VAX_IJBASEMINUTE` |
| Tables vides, sans lecteur | 33 | 0 | `ACTE_PROCEDURE`, `ACTION_EDI`, `ALERTE_UTILISATEUR`, `ARTICLE_CORRESP_INCOHERENCE_JUSTIF`, `AUDIENCE_CABINET_INVITATION_MAIL`, `BIEN_CONCERNE_PC`, `BORNE_FACTURE`, `CAUSE_CREANCE`, `CAUSE_JONCTION`, `CODE_ACTE_PROC_TGI`, `CODE_DECISION_TGI`, `DOMICILE_ELU_PC`, `EDITION_RAC`, `ELECTEUR`, `ELECTION_DOMICILE`, `GED_DOCUMENT`, `INSTANCE_TGI`, `JOURNAL_ANNONCES_AGORA`, `MIGRATION_CHAMP`, `MIGRATION_REFERENCE`, `MIGRATION_TABLE`, `NATURE_AFFAIRE_TGI`, `NAT_AFF_PART_TGI`, `NOM_COMMERCIAL`, `NOTIFICATION`, `OFFRE`, `PARAMETRAGE_XML`, `PROCEDURE_TGI`, `RAPPROCHER`, `SITE_LOCAL_RETOUR_AUDIENCE`, `SMS`, `TYPE_INFO`, `TYPE_MD` |
| Autres : doublons, listes sans emploi, données sans usage V3 | 58 | 6 140 052 | `ACTEUR_SUPP`, `ADAPTAT_LIGNE_EDIT`, `ARTICLE_CORRESP_REPLAY`, `CFE_LOT_XML`, `CNG_RUBRIQUE_NON_PARAMETRABLE`, `CNG_RUBRIQUE_NON_PARAMETRABLE_DETAIL`, `CODE_ADRESSE_BODACC`, `CODE_POSTAL`, `CODE_PRECISION_EVENEMENT`, `CODE_TARIF_INPI`, `CODE_ZONE_BODACC`, `DESTINATAIRE_INSTITUTIONNEL_HISTO`, `DIRECTION`, `EQUIV_NAF`, `ETAT_INFO`, `ETAT_PIECE`, `EVENEMENT_INTERGREFFE`, `EXPERIAN_HISTO_CENTRALISATION`, `FISCAL_DECLARATION_CFE`, `FISCAL_FRANCHISE_TVA_CFE`, `FISCAL_OPTION_TVA_CFE`, `FORME_COURRIER`, `FORME_JURIDIQUE_LIASSE`, `GED_ARCHIVE`, `GED_REFERENCE`, `GLOSSAIRE`, `INFO_DISPATCHER`, `INSEE_CAT_JUR`, `INSEE_COORDONNEES`, `INSEE_TRANCHE_EFFECTIF`, `LIASSE`, `LIEN_DATES_JAL`, `LOCALISATION`, `MAIL_TAG`, `MODELE_TABLEAU`, `MODELISER_TABLEAU`, `NUMERO_EVENEMENT`, `PARAM_AIDE_MOF`, `PARAM_REFERENCE`, `PARTENAIRE`, `PRENOMS`, `REGIME_ASSURANCE_CFE`, `REGLE_DESTINATAIRE`, `SECTION_MAQUETTE_DOC`, `SESSION_VALIDATION`, `SOUS_RUBRIQUE_NAF`, `SYNONYME_AVISIR`, `TAUX_RECOMMANDATION`, `TNS_BENEFICIAIRE`, `TYPE_AFFILIATION_REGIME`, `TYPE_ARRIVEE`, `TYPE_COMPLEMENT_VOIE`, `TYPE_DOCUMENTS_SURVEILLANCE`, `TYPE_FACTURATION`, `TYPE_HF`, `TYPE_LIAISON_2EMEADR`, `DESTINATAIRES_EDITIONS_LOT2`, `JOURNAL_EVENEMENT` |

Cinq d'entre elles sont encore lues par la V3 aujourd'hui, et leurs lecteurs changent de source : l'index de recherche des procédures
(`RIG_MOTS_DIRECTEUR_PCINST`, `RIG_MOTS_DIRECTEUR_DATE_AUDIENCE` : 4 fichiers, lot 20) et les chaînes signées de la V2 (`JET_P`, `JET_NP`,
`ARCHIVE_FISCALE_EXERCICE` : `SignatureNf525V2.cs`, lot 7).

**L'archive doit rester consultable.** L'écran V2 des anciennes affaires (PROC_VAX) et l'audit de la facturation lisent des tables qui ne sont pas reprises : si le greffe en
a besoin après la bascule, un écran V3 de lecture sur la base V2 gardée est à prévoir. Ce n'est dans aucun lot aujourd'hui.

### Les 17 référentiels sans lecteur (`pilote.md` § 1)

| Table | Décision | Pourquoi |
|---|---|---|
| `AIDE_TABLE_RIG` | archive | Textes d'aide de l'outil VB6 qui éditait les listes de codes de la V2 (73 lignes) ; la V3 n'a pas cet outil. |
| `ALERTE_UTILISATEUR` | archive | Vide dans RIG_DEV et sans écran V3 : les alertes de la V3 sont calculées, pas rangées. |
| `CODE_POSTAL` | archive | 60 371 lignes, aucun lecteur V3. ref.Commune porte déjà le code postal que lisent les écrans ; les CEDEX que cette table a en plus se rechargent du fichier public de La Poste si un écran en a besoin. |
| `DIRECTION` | archive | Une seule ligne, qui redit l'identité du greffe déjà tenue par ref.InformationGreffe et soc.Greffe. |
| `EQUIV_NAF` | archive | Niveaux de la nomenclature NAF de 2003 (codes du type 011A), remplacée ; seules les statistiques VB6 les lisaient. |
| `EXPRESSO_ONGLET` | archive | Onglets du menu de l'ancien logiciel de facturation (14 lignes) ; la V3 a son propre menu. |
| `GLOSSAIRE` | archive | 132 textes types de jugements saisis vers 2003 dans l'outil VB6 ; la rédaction V3 emploie soc.GabaritReda. |
| `INSEE_CAT_JUR` | archive | Liste publique de l'INSEE lue par un seul composant VB6 ; ref.CategorieJuridique et ref.FormeJuridique suffisent aux écrans. |
| `INSEE_COORDONNEES` | archive | Adresse de la direction régionale de l'INSEE (1 ligne), employée par un ancien imprimé. |
| `JOUR_NON_TRAVAILLE` | archive | 72 jours fériés arrêtés au 01/01/2006 ; la V3 calcule les jours fériés (LrarEnvoi.cs). |
| `NUMERO_EVENEMENT` | archive | Libellés des erreurs techniques de la V2 (54 lignes) ; la V3 a soc.CodeEvenement. |
| `PARAMETRAGE_LISTE` | archive | Requêtes SQL en noms V2 d'un ancien outil d'export Excel (dossier _OLD). |
| `PARAMETRAGE_PROCESSUS` | archive | 60 réglages des écrans judiciaires VB6 ; les écrans V3 qui les remplacent n'en lisent aucun. |
| `PARAMETRAGE_XML` | archive | Vide, aucun lecteur V2 ni V3. |
| `PRENOMS` | archive | 8 221 prénoms d'un outil de migration (deviner la civilité) ; aucun écran. |
| `SOUS_ADRESSE_X` | réunie dans `rcs.Adresse` | Complément d'adresse (suite, BP, CEDEX) sorti de l'adresse avant 2010. Déjà recopié dans l'adresse pour 94 % des établissements, mais 1 611 établissements, dirigeants et entreprises n'ont leur suite d'adresse qu'ici : l'import la remet dans leur adresse. |
| `SOUS_RUBRIQUE_NAF` | archive | Libellés de la NAF 2003, avec EQUIV_NAF : statistiques VB6 seulement. |

### Ce que le lot 16 change à ce que les lots 4, 5 et 6 ont posé

| Table posée | Venue de | Sort |
|---|---|---|
| `ref.ParametreUtilisateur` | `PARAMETRE_UTILISATEUR` | remplacée par `soc.Preference` |
| `ref.EtatInformation` | `ETAT_INFO` | retirée |
| `ref.TrancheEffectifInsee` | `INSEE_TRANCHE_EFFECTIF` | retirée |
| `ref.Localisation` | `LOCALISATION` | retirée |
| `ref.ParametreReference` | `PARAM_REFERENCE` | retirée |
| `ref.Partenaire` | `PARTENAIRE` | retirée |
| `ref.TitreSiegeant` | `TITRE_SIEGEANT` | remplacée par `pcol.Siege` |
| `ref.TypeComplementVoie` | `TYPE_COMPLEMENT_VOIE` | retirée |
| `ref.TypeLiaisonSecondeAdresse` | `TYPE_LIAISON_2EMEADR` | retirée |
| `ref.TypeMot` | `TYPE_MOT` | retirée |
| `rcs.ParametreGestionDiligence` | `NATURE_DILIGENCE_GESTION_PARAM` | remplacée par `rcs.ReglageDiligence` |
| `rcs.ParametreGroupeDiligence` | `NATURE_DILIGENCE_GROUPE_PARAM` | remplacée par `rcs.ReglageDiligence` |
| `rcs.ParametreNatureDiligence` | `NATURE_DILIGENCE_PARAM` | remplacée par `rcs.ReglageDiligence` |
| `rcs.EtatDiligence` | `ETAT_DILIGENCE` | remplacée par `rcs.Diligence` |
| `rcs.EtatRelance` | `ETAT_RELANCE` | remplacée par `rcs.Diligence` |
| `pcol.AudienceSupprimee` | `AUDIENCE_CABINET_SUPPRIMEE` | remplacée par `soc.LigneSupprimee` |

Les 46 autres gardent leur nom et leur objet ; elles perdent leurs colonnes que rien ne lit, prennent la forme unique si ce sont des listes, et reçoivent les clés étrangères des tables arrivées depuis.

## 7. Notes au chef : règles à préciser

`regles.md` et `pilote.md` ne sont pas modifiés par ce lot. Six points s'y opposent au modèle ou lui manquent ; le lot 15 les porte.

1. **`regles.md` § 8 (`IdV2`).** La règle suppose une ligne V2 pour une ligne V3. Une personne, une édition ou une transmission en réunit plusieurs : il faut
   `imp.Correspondance` (§ 2.7), et `IdV2` + `TableV2` ne restent que pour la ligne d'origine principale.
2. **Tables alimentées par plusieurs lots.** `rcs.Personne`, `rcs.Identite` et `rcs.Adresse` naissent au lot 17 et reçoivent les personnes de chaque domaine aux lots 18 à 24.
   Le moteur n'importe aujourd'hui que des tables nouvelles (« déjà importé » sinon) : il doit accepter une source de plus pour une table déjà là. Même besoin pour
   `soc.LigneSupprimee`, `doc.Document`, `doc.Piece`, `edi.Transmission`, `edi.EquivalenceCode`.
3. **Liens sur soi et liens en boucle.** Le moteur les refuse. 7 tables se visent elles-mêmes (`doc.Document`, `edi.Annonce`, `pcol.Instance`, `pcol.OperationMesure`, `pcol.ProcedureCollective`, `rcs.Surete`, `rcs.TypeDemande`), et 4 tables forment des boucles (`rcs.Action`, `rcs.Depot`, `rcs.Diligence`, `rcs.Exercice`) : poser ces liens en second
   passage, une fois les lignes écrites.
4. **`pilote.md` § 5, points 1, 5 et 6.** « Une table V2 → un nom V3, une colonne → un nom » et la traduction `ColonnesSousNomsV2` / `TableCommuneV2` ne savent pas dire une
   réunion ni un découpage. À partir du lot 17, la carte d'une table V3 est une requête par source, et le SQL rangé en noms V2 se réécrit au lieu d'être traduit.
5. **Listes de codes.** Clé primaire `Code`, sans `Id` ni `IdV2` (le code V2 *est* l'identifiant V2) : à inscrire comme exception aux § 2 et § 8 de `regles.md` et à la décision « Id
   IDENTITY » pour toutes les tables. Les listes déjà posées par le lot 4 perdent ces deux colonnes au lot 16.
6. **Réunion par SIREN.** La décision « fusion seulement par lien V2 explicite ou SIREN » doit devenir « lien V2 explicite, ou SIREN valide **et** identité compatible » (§ 2.1) : sur
   le SIREN seul, 7 174 lignes prendraient le nom d'un autre.

S'y ajoutent deux contrôles d'import : lignes lues = reprises + réunies + écartées ; et l'arrêt sur une colonne écartée qui porte une valeur dans un greffe (§ 2.7).

## Annexe A. Les requêtes

Toutes commencent par `SET NOCOUNT ON; SET ANSI_WARNINGS OFF; SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;`.

**Q1.** Remplissage des colonnes. Une requête par table, fabriquée du catalogue (`sys.columns`) : pour chaque colonne, le nombre de valeurs non vides (`DATALENGTH > 0` pour les textes longs et les fichiers), puis 1 si toutes les valeurs sont égales. Exemple, `CAPITAL` :

```sql
SELECT CAST('CAPITAL|' AS varchar(max))+CAST(COUNT_BIG(*) AS varchar(20))+'|'+ISNULL(CAST(COUNT_BIG([CPTL_ID_INSPM]) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN([CPTL_ID_INSPM])=MAX([CPTL_ID_INSPM]) THEN 1 ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(SUM(CASE WHEN [CPTL_MONNAIE]<>'' THEN CAST(1 AS bigint) ELSE 0 END) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN([CPTL_MONNAIE])=MAX([CPTL_MONNAIE]) THEN 1 ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(COUNT_BIG([CPTL_MONTANT]) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN([CPTL_MONTANT])=MAX([CPTL_MONTANT]) THEN 1 ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(COUNT_BIG([CPTL_VARIABLE]) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN(CAST([CPTL_VARIABLE] AS tinyint))=MAX(CAST([CPTL_VARIABLE] AS tinyint)) THEN 1+MIN(CAST([CPTL_VARIABLE] AS tinyint)) ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(COUNT_BIG([CPTL_MINIMUM_STATUTAIRE]) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN([CPTL_MINIMUM_STATUTAIRE])=MAX([CPTL_MINIMUM_STATUTAIRE]) THEN 1 ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(COUNT_BIG([CPTL_MAXIMUM_STATUTAIRE]) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN([CPTL_MAXIMUM_STATUTAIRE])=MAX([CPTL_MAXIMUM_STATUTAIRE]) THEN 1 ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(SUM(CASE WHEN [CPTL_TEXTE_CAPITAL]<>'' THEN CAST(1 AS bigint) ELSE 0 END) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN([CPTL_TEXTE_CAPITAL])=MAX([CPTL_TEXTE_CAPITAL]) THEN 1 ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(COUNT_BIG([CPTL_PARTIEL_LIBERE]) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN(CAST([CPTL_PARTIEL_LIBERE] AS tinyint))=MAX(CAST([CPTL_PARTIEL_LIBERE] AS tinyint)) THEN 1+MIN(CAST([CPTL_PARTIEL_LIBERE] AS tinyint)) ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(COUNT_BIG([CPTL_TAUX_LIBERATION]) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN([CPTL_TAUX_LIBERATION])=MAX([CPTL_TAUX_LIBERATION]) THEN 1 ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(COUNT_BIG([CPTL_APPORTS_NATURE]) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN(CAST([CPTL_APPORTS_NATURE] AS tinyint))=MAX(CAST([CPTL_APPORTS_NATURE] AS tinyint)) THEN 1+MIN(CAST([CPTL_APPORTS_NATURE] AS tinyint)) ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(COUNT_BIG([CPTL_MONTANT_NATURE]) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN([CPTL_MONTANT_NATURE])=MAX([CPTL_MONTANT_NATURE]) THEN 1 ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(COUNT_BIG([CPTL_APPORT_INDUSTRIE]) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN(CAST([CPTL_APPORT_INDUSTRIE] AS tinyint))=MAX(CAST([CPTL_APPORT_INDUSTRIE] AS tinyint)) THEN 1+MIN(CAST([CPTL_APPORT_INDUSTRIE] AS tinyint)) ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(SUM(CASE WHEN [CPTL_TEXTE_INDUSTRIE]<>'' THEN CAST(1 AS bigint) ELSE 0 END) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN([CPTL_TEXTE_INDUSTRIE])=MAX([CPTL_TEXTE_INDUSTRIE]) THEN 1 ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(COUNT_BIG([CPTL_DATE_EFFET]) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN([CPTL_DATE_EFFET])=MAX([CPTL_DATE_EFFET]) THEN 1 ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(SUM(CASE WHEN [CPTL_ETAT_INFO]<>'' THEN CAST(1 AS bigint) ELSE 0 END) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN([CPTL_ETAT_INFO])=MAX([CPTL_ETAT_INFO]) THEN 1 ELSE 0 END AS varchar(20)),'0')+','+ISNULL(CAST(COUNT_BIG([CPTL_ID_CPTL]) AS varchar(20)),'0')+','+ISNULL(CAST(CASE WHEN MIN([CPTL_ID_CPTL])=MAX([CPTL_ID_CPTL]) THEN 1 ELSE 0 END AS varchar(20)),'0') FROM dbo.[CAPITAL] WITH (NOLOCK) OPTION (MAXDOP 3);
```

**Q2.** SIREN de `ENTREPRISE` et des autres tables.

```sql
-- P1 : SIREN de ENTREPRISE
SELECT 'P1 entreprises', COUNT(*) lignes, SUM(CASE WHEN ENTRP_SIREN<>'' THEN 1 ELSE 0 END) avec_siren, COUNT(DISTINCT NULLIF(ENTRP_SIREN,'')) siren_distincts FROM ENTREPRISE;
SELECT 'P1b siren mal formes', COUNT(*) FROM ENTREPRISE WHERE ENTRP_SIREN<>'' AND (LEN(ENTRP_SIREN)<>9 OR ENTRP_SIREN LIKE '%[^0-9]%' OR ENTRP_SIREN='000000000');
SELECT 'P2 siren portes par plusieurs entreprises', COUNT(*) siren, SUM(n) lignes, SUM(n-1) en_trop, MAX(n) maxi FROM (SELECT ENTRP_SIREN, COUNT(*) n FROM ENTREPRISE WHERE ENTRP_SIREN LIKE '[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]' AND ENTRP_SIREN<>'000000000' GROUP BY ENTRP_SIREN HAVING COUNT(*)>1) x;
SELECT 'P2b dont meme nom / meme naissance', SUM(CASE WHEN dn=1 THEN 1 ELSE 0 END) meme_designation, SUM(CASE WHEN dn>1 THEN 1 ELSE 0 END) designations_differentes FROM (SELECT ENTRP_SIREN, COUNT(DISTINCT ISNULL(ENTRP_DESIGNATION,'')) dn FROM ENTREPRISE WHERE ENTRP_SIREN LIKE '[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]' AND ENTRP_SIREN<>'000000000' GROUP BY ENTRP_SIREN HAVING COUNT(*)>1) x;
-- P3 : le meme SIREN a travers les tables
WITH s AS (
 SELECT 'ENTREPRISE' t, ENTRP_SIREN s FROM ENTREPRISE UNION ALL SELECT 'DOSSIER_RCS', DSSRC_SIREN FROM DOSSIER_RCS UNION ALL SELECT 'NON_INSCRIT', NINSC_NUM_SIREN FROM NON_INSCRIT
 UNION ALL SELECT 'DIRIGEANT_PM', DRGPM_NUM_SIREN FROM DIRIGEANT_PM UNION ALL SELECT 'DIRIGEANT_PP', DRGPP_NUM_SIREN FROM DIRIGEANT_PP UNION ALL SELECT 'DIRIGEANT', DRGNT_NUM_SIREN FROM DIRIGEANT
 UNION ALL SELECT 'REPRESENTANT_PM', RPPM_NUM_SIREN FROM REPRESENTANT_PM UNION ALL SELECT 'ENTOURAGE', ENTRG_NUM_SIREN FROM ENTOURAGE UNION ALL SELECT 'ENTOURAGE_PC', ERGPC_NUM_SIREN FROM ENTOURAGE_PC
 UNION ALL SELECT 'BENEFICIAIRE_EFFECTIF', BENEF_NUM_SIREN FROM BENEFICIAIRE_EFFECTIF UNION ALL SELECT 'BEN_EFFEC_MODAL_CTRL', BENMC_NUM_SIREN FROM BEN_EFFEC_MODAL_CTRL
 UNION ALL SELECT 'DIRIGEANT_PC', DRGPC_NUM_SIREN FROM DIRIGEANT_PC UNION ALL SELECT 'INTERVENANT_PC', INTRP_SIREN FROM INTERVENANT_PC UNION ALL SELECT 'PARTIE', PRT_SIREN FROM PARTIE
 UNION ALL SELECT 'MANDATAIRE', MNDTR_SIREN FROM MANDATAIRE UNION ALL SELECT 'MANDATAIRE_PC', MNDPC_SIREN FROM MANDATAIRE_PC UNION ALL SELECT 'REPERTORIE', PRTRP_SIREN FROM REPERTORIE
 UNION ALL SELECT 'CREANCIER', CREND_NUM_SIREN FROM CREANCIER UNION ALL SELECT 'CREANCIER_REPERTO', CRRPR_NUM_SIREN FROM CREANCIER_REPERTO UNION ALL SELECT 'CREANCIER_PC', CREPC_SIREN FROM CREANCIER_PC
 UNION ALL SELECT 'DEBITEUR_END', DBEND_NUM_SIREN FROM DEBITEUR_END UNION ALL SELECT 'EMETTRICE', EMTTC_SIREN FROM EMETTRICE UNION ALL SELECT 'CLIENT', CLIEN_SIREN FROM CLIENT)
SELECT 'P3 '+t t, COUNT(*) lignes, SUM(CASE WHEN ok=1 THEN 1 ELSE 0 END) avec_siren_valide, COUNT(DISTINCT CASE WHEN ok=1 THEN s END) distincts, COUNT(CASE WHEN ok=1 THEN e.ENTRP_SIREN END) connus_de_entreprise
FROM (SELECT t, LEFT(REPLACE(s,' ',''),9) s, CASE WHEN REPLACE(s,' ','') LIKE '[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]' AND REPLACE(s,' ','')<>'000000000' THEN 1 ELSE 0 END ok FROM s) x LEFT JOIN (SELECT DISTINCT ENTRP_SIREN FROM ENTREPRISE) e ON e.ENTRP_SIREN=x.s GROUP BY t ORDER BY 1;
```

**Q3.** Groupes de même SIREN : clé, nature, naissance ; liens explicites ; nom du rôle et nom de la personne ; un dossier = un inscrit ; dirigeants.

```sql
-- M1 : SIREN valides (9 chiffres, cle de Luhn) dans ENTREPRISE, nature deduite de l'etat civil
SELECT ENTRP_ID_RPRTR id, ENTRP_SIREN s, ENTRP_DESIGNATION des, ENTRP_PATRONYME pat, ENTRP_PRENOM pre, CAST(ENTRP_DATE_NAISSANCE AS date) dn,
       CASE WHEN ENTRP_PATRONYME<>'' OR ENTRP_DATE_NAISSANCE IS NOT NULL THEN 'P' ELSE 'M' END nat, l.luhn
INTO #e FROM ENTREPRISE CROSS APPLY (SELECT CASE WHEN ENTRP_SIREN LIKE '[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]' AND ENTRP_SIREN<>'000000000' THEN
   (SELECT SUM(CASE WHEN p%2=0 THEN (2*d)/10+(2*d)%10 ELSE d END)%10 FROM (VALUES(1),(2),(3),(4),(5),(6),(7),(8),(9)) v(p) CROSS APPLY (SELECT CAST(SUBSTRING(ENTRP_SIREN,p,1) AS int) d) q) END luhn) l;
SELECT 'M1 entreprises' m, COUNT(*) n, SUM(CASE WHEN nat='P' THEN 1 ELSE 0 END) physiques, SUM(CASE WHEN luhn=0 THEN 1 ELSE 0 END) siren_cle_juste, SUM(CASE WHEN luhn<>0 THEN 1 ELSE 0 END) siren_cle_fausse FROM #e;
SELECT s, COUNT(*) n, COUNT(DISTINCT nat) nats, COUNT(DISTINCT CASE WHEN nat='P' THEN dn END) dns, COUNT(DISTINCT CASE WHEN nat='P' THEN UPPER(LTRIM(RTRIM(pat))) END) pats, COUNT(DISTINCT UPPER(LTRIM(RTRIM(ISNULL(des,''))))) dess, MIN(luhn) luhn INTO #g FROM #e WHERE luhn IS NOT NULL GROUP BY s HAVING COUNT(*)>1;
SELECT 'M2 groupes meme SIREN' m, COUNT(*) sirens, SUM(n) lignes, SUM(n-1) en_trop,
  SUM(CASE WHEN luhn<>0 THEN 1 ELSE 0 END) cle_fausse, SUM(CASE WHEN nats>1 THEN 1 ELSE 0 END) morale_et_physique, SUM(CASE WHEN dns>1 THEN 1 ELSE 0 END) naissances_differentes, SUM(CASE WHEN pats>1 THEN 1 ELSE 0 END) noms_differents_pp,
  SUM(CASE WHEN luhn=0 AND nats=1 AND dns<=1 THEN 1 ELSE 0 END) surs, SUM(CASE WHEN luhn=0 AND nats=1 AND dns<=1 THEN n-1 ELSE 0 END) surs_en_trop FROM #g;
SELECT 'M3 taille des groupes' m, CASE WHEN n=2 THEN '2' WHEN n<=5 THEN '3-5' WHEN n<=20 THEN '6-20' ELSE '21+' END taille, COUNT(*) sirens, SUM(n) lignes FROM #g GROUP BY CASE WHEN n=2 THEN '2' WHEN n<=5 THEN '3-5' WHEN n<=20 THEN '6-20' ELSE '21+' END ORDER BY 2;
-- M4 : entreprises par usage (liens explicites)
SELECT 'M4 '+t m, n lignes, liees, entreprises FROM (
 SELECT 'DOSSIER_RCS' t, COUNT(*) n, COUNT(DSSRC_ID_RPRTR) liees, COUNT(DISTINCT DSSRC_ID_RPRTR) entreprises FROM DOSSIER_RCS UNION ALL
 SELECT 'NON_INSCRIT', COUNT(*), COUNT(NINSC_ID_RPRTR), COUNT(DISTINCT NINSC_ID_RPRTR) FROM NON_INSCRIT UNION ALL
 SELECT 'PROCEDURE_COLLECTIVE', COUNT(*), COUNT(PRCLL_ID_RPRTR), COUNT(DISTINCT PRCLL_ID_RPRTR) FROM PROCEDURE_COLLECTIVE UNION ALL
 SELECT 'PARTIE', COUNT(*), COUNT(PRT_ID_RPRTR), COUNT(DISTINCT PRT_ID_RPRTR) FROM PARTIE UNION ALL
 SELECT 'PARTIE par repertoire', COUNT(*), COUNT(PRT_ID_PRTRP), COUNT(DISTINCT PRT_ID_PRTRP) FROM PARTIE UNION ALL
 SELECT 'PARTIE par client', COUNT(*), COUNT(PRT_ID_CLIEN), COUNT(DISTINCT PRT_ID_CLIEN) FROM PARTIE UNION ALL
 SELECT 'PARTIE par dossier', COUNT(*), COUNT(PRT_ID_DSRCS), COUNT(DISTINCT PRT_ID_DSRCS) FROM PARTIE UNION ALL
 SELECT 'DEBITEUR_END', COUNT(*), COUNT(DBEND_ID_RPRTR), COUNT(DISTINCT DBEND_ID_RPRTR) FROM DEBITEUR_END UNION ALL
 SELECT 'PREVENTION', COUNT(*), COUNT(PREVE_ID_RPRTR), COUNT(DISTINCT PREVE_ID_RPRTR) FROM PREVENTION UNION ALL
 SELECT 'DIRIGEANT PP', COUNT(*), COUNT(BENEF_ID_DRGNT), COUNT(DISTINCT BENEF_ID_DRGNT) FROM BENEFICIAIRE_EFFECTIF UNION ALL
 SELECT 'MANDATAIRE par client', COUNT(*), COUNT(MNDTR_ID_CLIEN), COUNT(DISTINCT MNDTR_ID_CLIEN) FROM MANDATAIRE UNION ALL
 SELECT 'CREANCIER par repertoire', COUNT(*), COUNT(CREND_ID_CRRPR), COUNT(DISTINCT CREND_ID_CRRPR) FROM CREANCIER UNION ALL
 SELECT 'CREANCIER_PC par repertoire', COUNT(*), COUNT(CREPC_ID_PRTRP), COUNT(DISTINCT CREPC_ID_PRTRP) FROM CREANCIER_PC UNION ALL
 SELECT 'INTERVENANT_PC par repertoire', COUNT(*), COUNT(INTRP_ID_INTRPR), COUNT(DISTINCT INTRP_ID_INTRPR) FROM INTERVENANT_PC UNION ALL
 SELECT 'PARTICIPANT par expert', COUNT(*), COUNT(PRTCP_ID_EXPRT), COUNT(DISTINCT PRTCP_ID_EXPRT) FROM PARTICIPANT) x;
-- M5 : entreprises que rien ne vise
SELECT 'M5 entreprises sans aucun lien' m, COUNT(*) n FROM ENTREPRISE e WHERE NOT EXISTS(SELECT 1 FROM DOSSIER_RCS WHERE DSSRC_ID_RPRTR=ENTRP_ID_RPRTR) AND NOT EXISTS(SELECT 1 FROM NON_INSCRIT WHERE NINSC_ID_RPRTR=ENTRP_ID_RPRTR)
 AND NOT EXISTS(SELECT 1 FROM PROCEDURE_COLLECTIVE WHERE PRCLL_ID_RPRTR=ENTRP_ID_RPRTR) AND NOT EXISTS(SELECT 1 FROM PARTIE WHERE PRT_ID_RPRTR=ENTRP_ID_RPRTR) AND NOT EXISTS(SELECT 1 FROM DEBITEUR_END WHERE DBEND_ID_RPRTR=ENTRP_ID_RPRTR)
 AND NOT EXISTS(SELECT 1 FROM PREVENTION WHERE PREVE_ID_RPRTR=ENTRP_ID_RPRTR) AND NOT EXISTS(SELECT 1 FROM AVOIR_INSCRIPTION WHERE X_AVINS_ID_RPRTR=ENTRP_ID_RPRTR) AND NOT EXISTS(SELECT 1 FROM COMMANDE_ETAT_ENDETTEMENT WHERE CMDEND_ID_ENTRP=ENTRP_ID_RPRTR)
 AND NOT EXISTS(SELECT 1 FROM EDI_IS_DEBITEUR WHERE ISDEB_ID_RPRTR=ENTRP_ID_RPRTR);
-- M6 : le nom porte par le role differe-t-il de celui de la personne liee ? (ce qui doit rester fige)
SELECT 'M6 nom different du nom de la personne' m, 'DEBITEUR_END' t, COUNT(*) liees, SUM(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(NULLIF(DBEND_DENOMINATION,''),ISNULL(DBEND_PATRONYME,''))))) NOT IN (UPPER(LTRIM(RTRIM(ISNULL(ENTRP_DESIGNATION,'')))),UPPER(LTRIM(RTRIM(ISNULL(ENTRP_PATRONYME,''))))) THEN 1 ELSE 0 END) differents FROM DEBITEUR_END JOIN ENTREPRISE ON ENTRP_ID_RPRTR=DBEND_ID_RPRTR
UNION ALL SELECT 'M6', 'PARTIE', COUNT(*), SUM(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(PRT_NOM,'')))) NOT IN (UPPER(LTRIM(RTRIM(ISNULL(ENTRP_DESIGNATION,'')))),UPPER(LTRIM(RTRIM(ISNULL(ENTRP_PATRONYME,''))))) THEN 1 ELSE 0 END) FROM PARTIE JOIN ENTREPRISE ON ENTRP_ID_RPRTR=PRT_ID_RPRTR
UNION ALL SELECT 'M6', 'NON_INSCRIT', COUNT(*), SUM(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(NULLIF(NINSC_DENOMINATION,''),ISNULL(NINSC_PATRONYME,''))))) NOT IN (UPPER(LTRIM(RTRIM(ISNULL(ENTRP_DESIGNATION,'')))),UPPER(LTRIM(RTRIM(ISNULL(ENTRP_PATRONYME,''))))) THEN 1 ELSE 0 END) FROM NON_INSCRIT JOIN ENTREPRISE ON ENTRP_ID_RPRTR=NINSC_ID_RPRTR
UNION ALL SELECT 'M6', 'INSCRIT_PM', COUNT(*), SUM(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(INSPM_DENOMINATION_STATUT,''))))<>UPPER(LTRIM(RTRIM(ISNULL(ENTRP_DESIGNATION,'')))) AND UPPER(LTRIM(RTRIM(ISNULL(INSPM_DENOMINATION_USAGE,''))))<>UPPER(LTRIM(RTRIM(ISNULL(ENTRP_DESIGNATION,'')))) THEN 1 ELSE 0 END) FROM INSCRIT_PM JOIN DOSSIER_RCS ON DSSRC_ID_DSRCS=INSPM_ID_DSRCS JOIN ENTREPRISE ON ENTRP_ID_RPRTR=DSSRC_ID_RPRTR
UNION ALL SELECT 'M6', 'INSCRIT_PP', COUNT(*), SUM(CASE WHEN UPPER(LTRIM(RTRIM(ISNULL(INSPP_PATRONYME,''))))<>UPPER(LTRIM(RTRIM(ISNULL(ENTRP_PATRONYME,'')))) THEN 1 ELSE 0 END) FROM INSCRIT_PP JOIN DOSSIER_RCS ON DSSRC_ID_DSRCS=INSPP_ID_DSRCS JOIN ENTREPRISE ON ENTRP_ID_RPRTR=DSSRC_ID_RPRTR;
-- M7 : un dossier = un inscrit et un seul
SELECT 'M7 dossiers par nombre d inscrits' m, k inscrits, COUNT(*) dossiers FROM (SELECT DSSRC_ID_DSRCS, (SELECT COUNT(*) FROM INSCRIT_PM WHERE INSPM_ID_DSRCS=DSSRC_ID_DSRCS)+(SELECT COUNT(*) FROM INSCRIT_PP WHERE INSPP_ID_DSRCS=DSSRC_ID_DSRCS) k FROM DOSSIER_RCS) x GROUP BY k;
SELECT 'M7b dossiers par SIREN' m, SUM(CASE WHEN n=1 THEN 1 ELSE 0 END) un, SUM(CASE WHEN n=2 THEN 1 ELSE 0 END) deux, SUM(CASE WHEN n>2 THEN 1 ELSE 0 END) plus, MAX(n) maxi FROM (SELECT DSSRC_SIREN, COUNT(*) n FROM DOSSIER_RCS WHERE DSSRC_SIREN<>'' GROUP BY DSSRC_SIREN) x;
-- M8 : homonymes apparents (nom + prenoms + date de naissance identiques) : jamais fusionnes, comptes pour information
SELECT 'M8 dirigeants PP' m, COUNT(*) lignes, COUNT(DISTINCT CONCAT(UPPER(DRGPP_PATRONYME),'|',UPPER(DRGPP_PRENOMS_ETAT_CIVIL),'|',CONVERT(varchar(10),DRGPP_DATE_NAISSANCE,120))) identites, SUM(CASE WHEN DRGPP_DATE_NAISSANCE IS NULL THEN 1 ELSE 0 END) sans_naissance FROM DIRIGEANT_PP;
SELECT 'M8b dirigeants PM' m, COUNT(*) lignes, COUNT(DISTINCT NULLIF(DRGPM_NUM_SIREN,'')) sirens, SUM(CASE WHEN DRGPM_NUM_SIREN<>'' THEN 1 ELSE 0 END) avec FROM DIRIGEANT_PM;
SELECT 'M8c dirigeants = un PP ou un PM' m, SUM(CASE WHEN p=1 AND q=0 THEN 1 ELSE 0 END) pp, SUM(CASE WHEN p=0 AND q=1 THEN 1 ELSE 0 END) pm, SUM(CASE WHEN p+q<>1 THEN 1 ELSE 0 END) autres FROM (SELECT DRGNT_ID_DRGNT, (SELECT COUNT(*) FROM DIRIGEANT_PP WHERE DRGPP_ID_DRGNT=DRGNT_ID_DRGNT) p, (SELECT COUNT(*) FROM DIRIGEANT_PM WHERE DRGPM_ID_DRGNT=DRGNT_ID_DRGNT) q FROM DIRIGEANT) x;
SELECT 'M8d parties sans aucun lien de personne' m, COUNT(*) n, SUM(CASE WHEN PRT_ID_RPRTR IS NULL AND PRT_ID_PRTRP IS NULL AND PRT_ID_DSRCS IS NULL AND PRT_ID_NINSC IS NULL AND PRT_ID_CLIEN IS NULL THEN 1 ELSE 0 END) sans_lien, SUM(CASE WHEN PRT_ID_RPRTR IS NULL AND PRT_SIREN<>'' THEN 1 ELSE 0 END) siren_sans_lien FROM PARTIE;
```

**Q4.** Les lignes en trop comparées à la ligne de référence de leur SIREN.

```sql
SELECT ENTRP_ID_RPRTR id, ENTRP_SIREN s, UPPER(LTRIM(RTRIM(ISNULL(ENTRP_DESIGNATION,'')))) des, UPPER(LTRIM(RTRIM(ISNULL(ENTRP_PATRONYME,'')))) pat, CAST(ENTRP_DATE_NAISSANCE AS date) dn, ISNULL(ENTRP_FORME_JURIDIQUE_UTI,'') fj
INTO #e FROM ENTREPRISE WHERE ENTRP_SIREN LIKE '[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]' AND ENTRP_SIREN<>'000000000';
CREATE INDEX i ON #e(s);
SELECT e.*, d.dos, n.nins, p.par, b.deb, q.pc INTO #r FROM #e e
 OUTER APPLY (SELECT COUNT(*) dos FROM DOSSIER_RCS WHERE DSSRC_ID_RPRTR=e.id) d
 OUTER APPLY (SELECT COUNT(*) nins FROM NON_INSCRIT WHERE NINSC_ID_RPRTR=e.id) n
 OUTER APPLY (SELECT COUNT(*) par FROM PARTIE WHERE PRT_ID_RPRTR=e.id) p
 OUTER APPLY (SELECT COUNT(*) deb FROM DEBITEUR_END WHERE DBEND_ID_RPRTR=e.id) b
 OUTER APPLY (SELECT COUNT(*) pc FROM PROCEDURE_COLLECTIVE WHERE PRCLL_ID_RPRTR=e.id) q
 WHERE e.s IN (SELECT s FROM #e GROUP BY s HAVING COUNT(*)>1);
SELECT 'G1 groupes de 21+ : origine des lignes' m, COUNT(*) lignes, SUM(CASE WHEN dos>0 THEN 1 ELSE 0 END) dossier, SUM(CASE WHEN nins>0 THEN 1 ELSE 0 END) non_inscrit, SUM(CASE WHEN par>0 THEN 1 ELSE 0 END) partie, SUM(CASE WHEN deb>0 THEN 1 ELSE 0 END) debiteur, SUM(CASE WHEN pc>0 THEN 1 ELSE 0 END) pc, SUM(CASE WHEN dn IS NOT NULL THEN 1 ELSE 0 END) avec_naissance, SUM(CASE WHEN fj<>'' THEN 1 ELSE 0 END) avec_forme, COUNT(DISTINCT fj) formes FROM #r WHERE s IN (SELECT s FROM #r GROUP BY s HAVING COUNT(*)>20);
SELECT 'G2 groupes de 2 a 20 : origine' m, COUNT(*) lignes, SUM(CASE WHEN dos>0 THEN 1 ELSE 0 END) dossier, SUM(CASE WHEN nins>0 THEN 1 ELSE 0 END) non_inscrit, SUM(CASE WHEN par>0 THEN 1 ELSE 0 END) partie, SUM(CASE WHEN deb>0 THEN 1 ELSE 0 END) debiteur, SUM(CASE WHEN pc>0 THEN 1 ELSE 0 END) pc FROM #r WHERE s IN (SELECT s FROM #r GROUP BY s HAVING COUNT(*)<=20);
-- la reference d'un SIREN : la ligne qui porte un dossier RCS ; les autres lui ressemblent-elles ?
SELECT s, id, des, pat, dn, fj, ROW_NUMBER() OVER (PARTITION BY s ORDER BY CASE WHEN dos>0 THEN 0 ELSE 1 END, id) rg, dos INTO #o FROM #r;
SELECT 'G3 lignes comparees a la reference' m, CASE WHEN r.dos>0 THEN 'reference = dossier RCS' ELSE 'sans dossier' END ref,
  COUNT(*) lignes,
  SUM(CASE WHEN x.nom=1 THEN 1 ELSE 0 END) meme_nom,
  SUM(CASE WHEN x.nom=0 AND x.nais=1 THEN 1 ELSE 0 END) meme_naissance_autre_nom,
  SUM(CASE WHEN x.nom=0 AND x.nais=0 THEN 1 ELSE 0 END) naissance_contraire,
  SUM(CASE WHEN x.nom=0 AND x.nais IS NULL THEN 1 ELSE 0 END) nom_different_sans_naissance
FROM #o a JOIN #o r ON r.s=a.s AND r.rg=1 CROSS APPLY (SELECT CASE WHEN (a.des<>'' AND a.des=r.des) OR (a.pat<>'' AND (a.pat=r.pat OR CHARINDEX(a.pat,r.des)>0)) OR (r.pat<>'' AND CHARINDEX(r.pat,a.des)>0) OR (LEN(r.des)>3 AND CHARINDEX(r.des,a.des)>0) OR (LEN(a.des)>3 AND CHARINDEX(a.des,r.des)>0) THEN 1 ELSE 0 END nom, CASE WHEN a.dn IS NULL OR r.dn IS NULL THEN NULL WHEN a.dn=r.dn THEN 1 ELSE 0 END nais) x
WHERE a.rg>1 GROUP BY CASE WHEN r.dos>0 THEN 'reference = dossier RCS' ELSE 'sans dossier' END;
SELECT 'G4 dossiers du meme SIREN' m, COUNT(*) lignes, SUM(CASE WHEN a.dos>0 AND r.dos>0 THEN 1 ELSE 0 END) deux_dossiers FROM #o a JOIN #o r ON r.s=a.s AND r.rg=1 WHERE a.rg>1;
```

**Q5.** Parties : lignes et combinaisons distinctes.

```sql
SELECT COUNT(*) lignes, (SELECT COUNT(*) FROM (SELECT DISTINCT PRT_NOM, PRT_SIREN, PRT_ID_ADRBS, PRT_CIVILITE FROM PARTIE) y) distinctes FROM PARTIE;
```

**Q6.** Adresses. `#u` reçoit les identifiants des 84 colonnes qui visent une adresse, une insertion par colonne sur le modèle ci-dessous ; puis les sous-adresses.

```sql
CREATE TABLE #u(id int, t sysname);
INSERT INTO #u SELECT [ACTINS_ID_ADRBS],'ACTEUR_INSCRIPTION.ACTINS_ID_ADRBS' FROM [ACTEUR_INSCRIPTION] WHERE [ACTINS_ID_ADRBS] IS NOT NULL;
-- … une par colonne
SELECT 'A1 adresses' m, COUNT(*) n, SUM(CASE WHEN u.id IS NULL THEN 1 ELSE 0 END) jamais_visees FROM ADRESSE_BASE LEFT JOIN (SELECT DISTINCT id FROM #u) u ON u.id=ADRBS_ID_ADRBS;
SELECT 'A2 adresses visees par' m, CASE WHEN k=1 THEN '1' WHEN k<=5 THEN '2-5' WHEN k<=50 THEN '6-50' ELSE '51+' END usages, COUNT(*) adresses, SUM(k) liens FROM (SELECT id, COUNT(*) k FROM #u GROUP BY id) x GROUP BY CASE WHEN k=1 THEN '1' WHEN k<=5 THEN '2-5' WHEN k<=50 THEN '6-50' ELSE '51+' END;
SELECT 'A3 liens casses vers ADRESSE_BASE' m, t, COUNT(*) n FROM #u WHERE id NOT IN (SELECT ADRBS_ID_ADRBS FROM ADRESSE_BASE) GROUP BY t ORDER BY 3 DESC;
SELECT 'A4 adresses au contenu identique' m, COUNT(*) contenus, SUM(n) lignes, SUM(n-1) en_trop, MAX(n) maxi FROM (SELECT COUNT(*) n FROM ADRESSE_BASE GROUP BY CHECKSUM(ADRBS_NUM_VOIE,ADRBS_COMPLEMENT_NO,ADRBS_TYPE_VOIE,ADRBS_NOM_VOIE,ADRBS_CODE_POSTAL,ADRBS_LOCALITE_POSTALE,ADRBS_PAYS),ADRBS_NUM_VOIE,ADRBS_COMPLEMENT_NO,ADRBS_TYPE_VOIE,ADRBS_NOM_VOIE,ADRBS_CODE_POSTAL,ADRBS_LOCALITE_POSTALE,ADRBS_PAYS,ADRBS_PRE_ADRESSE,ADRBS_SUITE_ADRESSE,ADRBS_BOITE_POSTALE,ADRBS_CEDEX,ADRBS_LIEU_RATTACHE,ADRBS_DIVISION_TERRIT HAVING COUNT(*)>1) x;
SELECT 'S1 sous-adresses des etablissements' m, COUNT(*) n, SUM(CASE WHEN ISNULL(ADRBS_SUITE_ADRESSE,'')=ISNULL(SSADR_SUITE_ADRESSE,'') AND ISNULL(ADRBS_BOITE_POSTALE,'')=ISNULL(SSADR_BOITE_POSTALE,'') AND ISNULL(ADRBS_CEDEX,'')=ISNULL(SSADR_CEDEX,'') THEN 1 ELSE 0 END) deja_dans_l_adresse, SUM(CASE WHEN ISNULL(ADRBS_SUITE_ADRESSE,'')='' AND ISNULL(SSADR_SUITE_ADRESSE,'')<>'' THEN 1 ELSE 0 END) suite_absente FROM ETABLISSEMENT JOIN SOUS_ADRESSE_X ON SSADR_ID_SSADR=ETBLS_ID_SSADR_X JOIN ADRESSE_BASE ON ADRBS_ID_ADRBS=ETBLS_ID_ADRBS;
SELECT 'S2 sous-adresses des dirigeants' m, COUNT(*) n, SUM(CASE WHEN ISNULL(ADRBS_SUITE_ADRESSE,'')=ISNULL(SSADR_SUITE_ADRESSE,'') AND ISNULL(ADRBS_BOITE_POSTALE,'')=ISNULL(SSADR_BOITE_POSTALE,'') AND ISNULL(ADRBS_CEDEX,'')=ISNULL(SSADR_CEDEX,'') THEN 1 ELSE 0 END) deja, SUM(CASE WHEN ISNULL(ADRBS_SUITE_ADRESSE,'')='' AND ISNULL(SSADR_SUITE_ADRESSE,'')<>'' THEN 1 ELSE 0 END) suite_absente FROM DIRIGEANT JOIN SOUS_ADRESSE_X ON SSADR_ID_SSADR=DRGNT_ID_SSADR_X JOIN ADRESSE_BASE ON ADRBS_ID_ADRBS=DRGNT_ID_ADRBS;
SELECT 'S3 sous-adresses des entreprises' m, COUNT(*) n, SUM(CASE WHEN ISNULL(ADRBS_SUITE_ADRESSE,'')=ISNULL(SSADR_SUITE_ADRESSE,'') AND ISNULL(ADRBS_BOITE_POSTALE,'')=ISNULL(SSADR_BOITE_POSTALE,'') AND ISNULL(ADRBS_CEDEX,'')=ISNULL(SSADR_CEDEX,'') THEN 1 ELSE 0 END) deja, SUM(CASE WHEN ISNULL(ADRBS_SUITE_ADRESSE,'')='' AND ISNULL(SSADR_SUITE_ADRESSE,'')<>'' THEN 1 ELSE 0 END) suite_absente FROM ENTREPRISE JOIN SOUS_ADRESSE_X ON SSADR_ID_SSADR=ENTRP_ID_SSADR_X JOIN ADRESSE_BASE ON ADRBS_ID_ADRBS=ENTRP_ID_ADRBS;
```

**Q7.** Relations une pour une.

```sql
SELECT 'O3b mentions par texte' m, SUM(CASE WHEN MNTOB_ID_OBSRC IS NOT NULL THEN 1 ELSE 0 END) obs, SUM(CASE WHEN MNTOB_ID_OFFPC IS NOT NULL THEN 1 ELSE 0 END) offpc, SUM(CASE WHEN MNTOB_ID_OFFAU IS NOT NULL THEN 1 ELSE 0 END) offau, SUM(CASE WHEN (CASE WHEN MNTOB_ID_OBSRC IS NULL THEN 0 ELSE 1 END)+(CASE WHEN MNTOB_ID_OFFPC IS NULL THEN 0 ELSE 1 END)+(CASE WHEN MNTOB_ID_OFFAU IS NULL THEN 0 ELSE 1 END)>1 THEN 1 ELSE 0 END) plusieurs FROM MENTION_OBSERVATION;
SELECT 'O3c OFFICE_PC visees' m, (SELECT COUNT(*) FROM OFFICE_PC) n, COUNT(DISTINCT MNTOB_ID_OFFPC) visees FROM MENTION_OBSERVATION;
SELECT 'O3d OFFICE_AUTRE visees' m, (SELECT COUNT(*) FROM OFFICE_AUTRE) n, COUNT(DISTINCT MNTOB_ID_OFFAU) visees FROM MENTION_OBSERVATION;
SELECT 'O4 chiffres seuils' m, (SELECT COUNT(*) FROM CHIFFRES_SEUILS) n, COUNT(DISTINCT EXRCC_ID_CHPSL) vises, COUNT(EXRCC_ID_CHPSL) liens FROM EXERCICE;
SELECT 'O5 passage CFE par action' m, COUNT(*) liens, COUNT(DISTINCT ACTRC_ID_PSSCF) passages FROM ACTION_RCS WHERE ACTRC_ID_PSSCF IS NOT NULL;
SELECT 'O6 action par depot / inscription / bodacc' m, COUNT(DISTINCT ACTRC_ID_DPTRC) d, COUNT(ACTRC_ID_DPTRC) dl, COUNT(DISTINCT ACTRC_ID_INSRC) i, COUNT(ACTRC_ID_INSRC) il, COUNT(DISTINCT ACTRC_ID_BDCRC) b, COUNT(ACTRC_ID_BDCRC) bl FROM ACTION_RCS;
SELECT 'O7 creances END' m, COUNT(DISTINCT INEDT_ID_CNEND) c, COUNT(INEDT_ID_CNEND) l FROM INSCRIPTION;
SELECT 'O8 capital par dossier' m, COUNT(*) n, COUNT(DISTINCT CPTL_ID_INSPM) pm FROM CAPITAL;
SELECT 'O9 infos CFE' m, COUNT(DISTINCT PSSGC_ID_INFCF) c, COUNT(PSSGC_ID_INFCF) l FROM PASSAGE_CFE;
SELECT 'R '+a, n, d FROM (
 SELECT 'EVENEMENT_ATTENDU_DETAIL par evenement attendu' a, COUNT(*) n, COUNT(DISTINCT EVATDT_ID_EVNAT) d FROM EVENEMENT_ATTENDU_DETAIL
 UNION ALL SELECT 'EVENEMENT_ATTENDU par demande', COUNT(*), COUNT(DISTINCT EVNAT_ID_DMND) FROM EVENEMENT_ATTENDU
 UNION ALL SELECT 'DIVERGENCE_DETAIL par divergence', COUNT(*), COUNT(DISTINCT DIVDET_ID_DIVER) FROM DIVERGENCE_DETAIL
 UNION ALL SELECT 'NOTIFICATION_RCS_XML_DETAIL visee', COUNT(*), COUNT(DISTINCT NTFXML_ID_NTXDT) FROM NOTIFICATION_RCS_XML WHERE NTFXML_ID_NTXDT IS NOT NULL
 UNION ALL SELECT 'BODACC_RCS_XML par annonce', COUNT(*), COUNT(DISTINCT BDCRCX_ID_BDCRC) FROM BODACC_RCS_XML
 UNION ALL SELECT 'DEPOT_PC par evenement', COUNT(*), COUNT(DISTINCT DPTPC_ID_EVNPR) FROM DEPOT_PC
 UNION ALL SELECT 'PUBLICITE par evenement', COUNT(*), COUNT(DISTINCT PBLCT_ID_EVNPR) FROM PUBLICITE
 UNION ALL SELECT 'CHIFFRES_PC par procedure', COUNT(*), COUNT(DISTINCT CHFPC_ID_PRCLL) FROM CHIFFRES_PC WHERE CHFPC_ID_PRCLL IS NOT NULL
 UNION ALL SELECT 'CREANCIER_PC par creance', COUNT(*), COUNT(DISTINCT CRNPC_ID_CREPC) FROM CREANCE_PC
 UNION ALL SELECT 'RADIATION_TOTALE par inscription', COUNT(*), COUNT(DISTINCT RDTTL_ID_INSCR) FROM RADIATION_TOTALE
 UNION ALL SELECT 'INFO_DESTINATAIRE par ligne edition', COUNT(LGEDT_ID_INFDS), COUNT(DISTINCT LGEDT_ID_INFDS) FROM LIGNE_EDITION
 UNION ALL SELECT 'LIGNE_EDITION par demande', COUNT(LGEDT_ID_DMND), COUNT(DISTINCT LGEDT_ID_DMND) FROM LIGNE_EDITION
 UNION ALL SELECT 'DEMANDE_EDITION par demande', COUNT(DMNED_ID_DMND), COUNT(DISTINCT DMNED_ID_DMND) FROM DEMANDE_EDITION
 UNION ALL SELECT 'DEMANDE_EDITION : document produit', COUNT(DMNED_NUM_DOCUMENT_EDITION), COUNT(DISTINCT DMNED_NUM_DOCUMENT_EDITION) FROM DEMANDE_EDITION
 UNION ALL SELECT 'DEMANDE_EDITION : document de flux', COUNT(DMNED_NUM_DOCUMENT_FLUX), COUNT(DISTINCT DMNED_NUM_DOCUMENT_FLUX) FROM DEMANDE_EDITION
 UNION ALL SELECT 'LRAR_DEMAT par numero LRAR', COUNT(*), COUNT(DISTINCT LRDMT_NUM_LRAR) FROM LRAR_DEMAT
 UNION ALL SELECT 'LRAR visee par une edition', COUNT(DMNED_NUM_LRAR), COUNT(DISTINCT DMNED_NUM_LRAR) FROM DEMANDE_EDITION
 UNION ALL SELECT 'DEMAT_LIASSE_CFE par demande', COUNT(DMTLCF_ID_DMND), COUNT(DISTINCT DMTLCF_ID_DMND) FROM DEMAT_LIASSE_CFE
 UNION ALL SELECT 'KBIS par dossier', COUNT(*), COUNT(DISTINCT KBIS_ID_DSRCS) FROM KBIS_XML
 UNION ALL SELECT 'DOCUMENT_FIGE par dossier', COUNT(DCMFG_ID_DSRCS), COUNT(DISTINCT DCMFG_ID_DSRCS) FROM DOCUMENT_FIGE
 UNION ALL SELECT 'FACTURE par demande', COUNT(*), COUNT(DISTINCT FACTU_NUM_DEMANDE) FROM FACTURE
 UNION ALL SELECT 'ARTICLE_UTILISE factures', COUNT(ARTUT_NUMERO_FACTURE), COUNT(DISTINCT ARTUT_NUMERO_FACTURE) FROM ARTICLE_UTILISE
 UNION ALL SELECT 'CREANCE_PC par instance de contestation', COUNT(INSTN_ID_CRNPC), COUNT(DISTINCT INSTN_ID_CRNPC) FROM INSTANCE
 UNION ALL SELECT 'CREANCE_TRANSITOIRE integree (numero PC)', COUNT(*), COUNT(DISTINCT CRTRA_NUM_PC) FROM CREANCE_TRANSITOIRE
 UNION ALL SELECT 'DEBITEUR_END : inscriptions', COUNT(*), COUNT(DISTINCT DBEND_ID_INSCR) FROM DEBITEUR_END
 UNION ALL SELECT 'FORMALITE_ENDETTEMENT par inscription', COUNT(FMEDT_ID_INSCR), COUNT(DISTINCT FMEDT_ID_INSCR) FROM FORMALITE_ENDETTEMENT) x;
```

**Q8.** Doubles liens, une requête par table sur ce modèle.

```sql
SELECT 'X dossier/non-inscrit' m,'ACTION_RCS' t, COUNT_BIG(*) n, SUM(CASE WHEN [ACTRC_ID_DSRCS] IS NOT NULL AND [ACTRC_ID_NINSC] IS NULL THEN 1 ELSE 0 END) premier, SUM(CASE WHEN [ACTRC_ID_DSRCS] IS NULL AND [ACTRC_ID_NINSC] IS NOT NULL THEN 1 ELSE 0 END) second, SUM(CASE WHEN [ACTRC_ID_DSRCS] IS NOT NULL AND [ACTRC_ID_NINSC] IS NOT NULL THEN 1 ELSE 0 END) les_deux, SUM(CASE WHEN [ACTRC_ID_DSRCS] IS NULL AND [ACTRC_ID_NINSC] IS NULL THEN 1 ELSE 0 END) aucun FROM [ACTION_RCS];
```

**Q9.** Orphelins et tables d’historique.

```sql
-- H : les tables _HISTO et _SUPPRIMEE
SELECT 'H1 BE histo' m, COUNT(*) n, COUNT(DISTINCT BENEFHI_ID_BENEF) be, SUM(CASE WHEN b.BENEF_ID_BENEF IS NULL THEN 1 ELSE 0 END) sans_be FROM BENEFICIAIRE_EFFECTIF_HISTO LEFT JOIN BENEFICIAIRE_EFFECTIF b ON b.BENEF_ID_BENEF=BENEFHI_ID_BENEF;
SELECT 'H2 AVISIR_HISTO presents dans AVISIR' m, COUNT(*) n, SUM(CASE WHEN a.AVSIR_ID_AVSIR IS NOT NULL THEN 1 ELSE 0 END) meme_id, MIN(AVSRH_DATERECU) mini, MAX(AVSRH_DATERECU) maxi FROM AVISIR_HISTO LEFT JOIN AVISIR a ON a.AVSIR_ID_AVSIR=AVSRH_ID_AVSRH;
SELECT 'H2b AVISIR' m, MIN(AVSIR_DATERECU) mini, MAX(AVSIR_DATERECU) maxi FROM AVISIR;
SELECT 'H3 depots supprimes gardes' m, COUNT(*) n, SUM(CASE WHEN d.DPTRC_ID_DPTRC IS NOT NULL THEN 1 ELSE 0 END) encore_la FROM DEPOT_RCS_HISTO LEFT JOIN DEPOT_RCS d ON d.DPTRC_ID_DPTRC=DPTRCH_ID_DPTRC;
SELECT 'H4 actes supprimes gardes' m, COUNT(*) n, SUM(CASE WHEN d.ACTDP_ID_ACDPS IS NOT NULL THEN 1 ELSE 0 END) encore_la FROM ACTE_DEPOSE_HISTO LEFT JOIN ACTE_DEPOSE d ON d.ACTDP_ID_ACDPS=ACTDPH_ID_ACDPS;
SELECT 'H5 inscriptions' m, COUNT(*) n, SUM(CASE WHEN d.INEDT_ID_INSCR IS NOT NULL THEN 1 ELSE 0 END) encore_la FROM INSCRIPTION_HISTO LEFT JOIN INSCRIPTION d ON d.INEDT_ID_INSCR=INEDTH_ID_INSCR;
SELECT 'H6 audiences supprimees' m, COUNT(*) n, SUM(CASE WHEN d.AUDNC_ID_ADNC IS NOT NULL THEN 1 ELSE 0 END) encore_la FROM AUDIENCE_CABINET_SUPPRIMEE LEFT JOIN AUDIENCE_CABINET d ON d.AUDNC_ID_ADNC=AUDNCS_ID_AUDNC;
SELECT 'H7 editions supprimees' m, COUNT(*) n, SUM(CASE WHEN d.DMNED_ID_DMNED IS NOT NULL THEN 1 ELSE 0 END) encore_la FROM DEMANDE_EDITION_SUPPRIMEE LEFT JOIN DEMANDE_EDITION d ON d.DMNED_ID_DMNED=DMNES_ID_DMNED;
SELECT 'H8 composition histo' m, COUNT(*) n, MIN(CMPHT_DATE_AUDIENCE) mini, MAX(CMPHT_DATE_AUDIENCE) maxi FROM COMPOSITION_HISTO;
SELECT 'H9 modalites BE histo' m, COUNT(*) n FROM BEN_EFFEC_MODAL_CTRL_HISTO;
-- O : orphelins (liens sans cle etrangere)
SELECT 'O1 '+t, n, orphelins FROM (
 SELECT 'EDI_BDF_RCS -> dossier (num gestion)' t, COUNT_BIG(*) n, SUM(CASE WHEN d.g IS NULL THEN 1 ELSE 0 END) orphelins FROM EDI_BDF_RCS LEFT JOIN (SELECT DISTINCT DSSRC_NUM_GESTION g FROM DOSSIER_RCS) d ON d.g=DBDRC_NUM_GESTION
 UNION ALL SELECT 'PREVENTION -> dossier', COUNT_BIG(*), SUM(CASE WHEN PREVE_ID_DSRCS IS NOT NULL AND d.DSSRC_ID_DSRCS IS NULL THEN 1 ELSE 0 END) FROM PREVENTION LEFT JOIN DOSSIER_RCS d ON d.DSSRC_ID_DSRCS=PREVE_ID_DSRCS
 UNION ALL SELECT 'INPI_TRANS_DEPOT_IMR -> acte', COUNT_BIG(*), SUM(CASE WHEN ITDI_ID_ACDPS IS NOT NULL AND d.ACTDP_ID_ACDPS IS NULL THEN 1 ELSE 0 END) FROM INPI_TRANS_DEPOT_IMR LEFT JOIN ACTE_DEPOSE d ON d.ACTDP_ID_ACDPS=ITDI_ID_ACDPS
 UNION ALL SELECT 'INPI_TRANS_DEPOT_IMR -> inscription RCS', COUNT_BIG(*), SUM(CASE WHEN ITDI_ID_INSRC IS NOT NULL AND d.INSRC_ID_INSRC IS NULL THEN 1 ELSE 0 END) FROM INPI_TRANS_DEPOT_IMR LEFT JOIN INSCRIPTION_RCS d ON d.INSRC_ID_INSRC=ITDI_ID_INSRC
 UNION ALL SELECT 'FACTURE -> client', COUNT_BIG(*), SUM(CASE WHEN FACTU_ID_CLIEN IS NOT NULL AND d.CLIEN_ID_CLIEN IS NULL THEN 1 ELSE 0 END) FROM FACTURE LEFT JOIN CLIENT d ON d.CLIEN_ID_CLIEN=FACTU_ID_CLIEN
 UNION ALL SELECT 'FACTURE -> demande (numero)', COUNT_BIG(*), SUM(CASE WHEN FACTU_NUM_DEMANDE IS NOT NULL AND d.n IS NULL THEN 1 ELSE 0 END) FROM FACTURE LEFT JOIN (SELECT DISTINCT DMND_NUM_DEMANDE n FROM DEMANDE) d ON d.n=FACTU_NUM_DEMANDE
 UNION ALL SELECT 'CREANCIER -> adresse', COUNT_BIG(*), SUM(CASE WHEN CREND_ID_ADRBS IS NOT NULL AND d.ADRBS_ID_ADRBS IS NULL THEN 1 ELSE 0 END) FROM CREANCIER LEFT JOIN ADRESSE_BASE d ON d.ADRBS_ID_ADRBS=CREND_ID_ADRBS
 UNION ALL SELECT 'COMMANDE -> demande', COUNT_BIG(*), SUM(CASE WHEN CMMDE_ID_DMND IS NOT NULL AND d.DMND_ID_DMND IS NULL THEN 1 ELSE 0 END) FROM COMMANDE LEFT JOIN DEMANDE d ON d.DMND_ID_DMND=CMMDE_ID_DMND
 UNION ALL SELECT 'INSCRIPTION_RCS -> registre authentique', COUNT_BIG(*), SUM(CASE WHEN INSRC_ID_RGAUT IS NOT NULL AND d.RGAUT_ID_RGAUT IS NULL THEN 1 ELSE 0 END) FROM INSCRIPTION_RCS LEFT JOIN REGISTRE_AUTHENTIQUE d ON d.RGAUT_ID_RGAUT=INSRC_ID_RGAUT
 UNION ALL SELECT 'DEMANDE_EDITION -> document GED', COUNT_BIG(*), SUM(CASE WHEN DMNED_NUM_DOCUMENT_EDITION IS NOT NULL AND d.GDRG_NUM_DOCUMENT IS NULL THEN 1 ELSE 0 END) FROM DEMANDE_EDITION LEFT JOIN GED_RIG d ON d.GDRG_NUM_DOCUMENT=DMNED_NUM_DOCUMENT_EDITION
 UNION ALL SELECT 'ACTE_DEPOSE sans document (ni GUID ni GED)', COUNT_BIG(*), SUM(CASE WHEN ISNULL(ACTDP_GUID_VIDIGED,'')='' AND ACTDP_ID_GED IS NULL THEN 1 ELSE 0 END) FROM ACTE_DEPOSE
 UNION ALL SELECT 'ENTREPRISE -> dossier en radiation', COUNT_BIG(*), 0 FROM ENTREPRISE) x;
-- V : objets sans dossier
SELECT 'O2 activites sans dossier ni non-inscrit' m, COUNT(*) n, SUM(CASE WHEN e.ETBLS_ID_ACTVT IS NOT NULL THEN 1 ELSE 0 END) visees_par_etablissement FROM ACTIVITE LEFT JOIN (SELECT DISTINCT ETBLS_ID_ACTVT FROM ETABLISSEMENT WHERE ETBLS_ID_ACTVT IS NOT NULL) e ON e.ETBLS_ID_ACTVT=ACTVT_ID_ACTVT WHERE ACTVT_ID_DSRCS IS NULL AND ACTVT_ID_NINSC IS NULL;
SELECT 'O3 observations sans mention' m, COUNT(*) n FROM OBSERVATION_RCS WHERE NOT EXISTS(SELECT 1 FROM MENTION_OBSERVATION WHERE MNTOB_ID_OBSRC=OBSRC_ID_OBSRC);
```

**Q10.** Codes hors liste : une requête par lien (605), sur ce modèle.

```sql
SELECT 'K ETAT_DCA|EXERCICE.EXRCC_ETAT_DCA|'+CAST(COUNT_BIG(*) AS varchar(20))+'|'+CAST(COUNT(DISTINCT x.v) AS varchar(20)) FROM (SELECT [EXRCC_ETAT_DCA] v FROM [EXERCICE] WITH(NOLOCK) WHERE [EXRCC_ETAT_DCA]<>'') x WHERE NOT EXISTS (SELECT 1 FROM [ETAT_DCA] l WHERE l.[R_ETATDCA_VALEUR]=x.v) OPTION(MAXDOP 3);
```

**Q11.** Guichet.

```sql
-- guichet : pour combien de demandes les etapes existent-elles ?
SELECT 'D1 demandes' m, COUNT(*) n, SUM(CASE WHEN DMND_ETAT_DEMANDE='6' THEN 1 ELSE 0 END) e6, MIN(DMND_DATE_CREATION) mini, MAX(DMND_DATE_CREATION) maxi FROM DEMANDE;
SELECT 'D2 etat des demandes' m, DMND_ETAT_DEMANDE, COUNT(*) n FROM DEMANDE GROUP BY DMND_ETAT_DEMANDE ORDER BY 3 DESC;
SELECT 'D3 demandes avec etapes' m, COUNT(DISTINCT ETP_IDDMD) demandes, COUNT(*) etapes, COUNT(DISTINCT ETP_CODE) codes FROM ETAPE;
SELECT 'D3b etat de ces demandes' m, DMND_ETAT_DEMANDE, COUNT(*) FROM DEMANDE WHERE DMND_ID_DMND IN (SELECT ETP_IDDMD FROM ETAPE) GROUP BY DMND_ETAT_DEMANDE;
SELECT 'D4 ult' m, COUNT(*) n, SUM(CASE WHEN ULT_VALEUR<>'' THEN 1 ELSE 0 END) avec_valeur, COUNT(DISTINCT ULT_IDDMD) demandes, COUNT(DISTINCT ULT_CODE) codes FROM ULT;
SELECT 'D5 etapes orphelines' m, SUM(CASE WHEN d.DMND_ID_DMND IS NULL THEN 1 ELSE 0 END) sans_demande, COUNT(*) n FROM ETAPE LEFT JOIN DEMANDE d ON d.DMND_ID_DMND=ETP_IDDMD;
SELECT 'D6 arrivees' m, COUNT(*) n, SUM(CASE WHEN d.a IS NULL THEN 1 ELSE 0 END) sans_demande, SUM(CASE WHEN d.k=1 THEN 1 ELSE 0 END) une_demande FROM ARRIVEE LEFT JOIN (SELECT DMND_ID_ARRV a, COUNT(*) k FROM DEMANDE WHERE DMND_ID_ARRV IS NOT NULL GROUP BY DMND_ID_ARRV) d ON d.a=ARRV_ID_ARRV;
SELECT 'D7 affaires' m, COUNT(*) n, SUM(CASE WHEN d.k=1 THEN 1 ELSE 0 END) une_demande, SUM(CASE WHEN d.k>1 THEN 1 ELSE 0 END) plusieurs, SUM(CASE WHEN d.k IS NULL THEN 1 ELSE 0 END) aucune FROM AFFAIRE LEFT JOIN (SELECT DMND_ID_AFFRE a, COUNT(*) k FROM DEMANDE WHERE DMND_ID_AFFRE IS NOT NULL GROUP BY DMND_ID_AFFRE) d ON d.a=AFFRE_ID_AFFRE;
SELECT TOP 12 'D8 dossier_demande' m, DSSDM_CODE_SEQUENCEUR, COUNT(*) n FROM DOSSIER_DEMANDE GROUP BY DSSDM_CODE_SEQUENCEUR ORDER BY 3 DESC;
SELECT 'D9 DEMANDE nb par SEQ' m, k, COUNT(*) FROM (SELECT DSSDM_ID_DMND, COUNT(*) k FROM DOSSIER_DEMANDE GROUP BY DSSDM_ID_DMND) x GROUP BY k ORDER BY k;
SELECT 'D10 exprimer par demande' m, SUM(CASE WHEN k=1 THEN 1 ELSE 0 END) un, SUM(CASE WHEN k>1 THEN 1 ELSE 0 END) plus FROM (SELECT X_EXPRM_ID_DMND, COUNT(*) k FROM EXPRIMER GROUP BY X_EXPRM_ID_DMND) x;
SELECT 'D11 commandes' m, MIN(CMMDE_DATE) mini, MAX(CMMDE_DATE) maxi, SUM(CASE WHEN CMMDE_ID_DMND IS NOT NULL THEN 1 ELSE 0 END) avec_demande FROM COMMANDE;
SELECT 'D12 cmd_minitel' m, MIN(CMDMN_DATE_CMD), MAX(CMDMN_DATE_CMD) FROM CMD_MINITEL;
```

**Q12.** Factures et adresse actuelle du client.

```sql
SELECT 'T facture ecart adresse facture / adresse client' m, COUNT(*) n, SUM(CASE WHEN ISNULL(FACTU_LIGNE_ADRESSE_FACTURATION,'')<>ISNULL(CLIAD_LIGNE_ADRESSE,'') THEN 1 ELSE 0 END) adresse_differente, SUM(CASE WHEN CHARINDEX(CLIEN_NOM,FACTU_DESIGNATION_FACTURATION)=0 THEN 1 ELSE 0 END) nom_different FROM FACTURE JOIN CLIENT ON CLIEN_ID_CLIEN=FACTU_ID_CLIEN JOIN CLIENT_ADRESSE ON CLIAD_ID_CLIEN=CLIEN_ID_CLIEN AND CLIAD_ADRESSE_PAR_DEFAUT=1;
```

**Q13.** Dernière activité : `MIN` et `MAX` de la date propre à chaque table (extrait).

```sql
SELECT MIN(LTINPI_DATE_TRANSMISSION), MAX(LTINPI_DATE_TRANSMISSION) FROM LOT_INPI;
SELECT MIN(DNFLG_date_heure), MAX(DNFLG_date_heure) FROM EDI_INFOLEGALE;
SELECT MIN(LOTAC_DATE_CREATION), MAX(LOTAC_DATE_CREATION) FROM CFE_LOT_ACTION;
SELECT MIN(PRDOS_DATE_PREVENTION), MAX(PRDOS_DATE_PREVENTION) FROM PREVENTION_DOS;
SELECT MIN(SVSCT_DATE_DEBUT_SURVEILLANCE), MAX(SVSCT_DATE_DEBUT_SURVEILLANCE) FROM SURVEILLANCE_SOCIETE;
SELECT MIN(CMDMN_DATE_CMD), MAX(CMDMN_DATE_CMD) FROM CMD_MINITEL;
SELECT RIGHT(STMNS_MOIS_STAT, 4) annee, COUNT(*) n FROM STAT_MINISTERE GROUP BY RIGHT(STMNS_MOIS_STAT, 4) ORDER BY 1; -- mois rangé en texte « MM/AAAA »
```

## Annexe B. Les fichiers touchés par chaque réunion ou découpage

Fichiers C# de `Serveur`, `Pont`, `Metier` et `Contrats` qui nomment aujourd'hui une des tables V2 concernées (sous `v2.`, ou sous son nom `rec.`, `ref.`, `rcs.` ou `soc.` quand
elle y est déjà), hors `Serveur/Recopie` et `Serveur/Import`, commentaires retirés. Relevé du commit `93396e37`. Les reprises simples ne sont pas listées : leurs lecteurs
sont dans `inventaire.md`, colonne « Lue par ».

- `rcs.Personne` (75) : BodaccV2.cs, BordereauNumerisation.cs, CreationNonInscritCommandesWeb.cs, CreationPcV2.cs, DecisionsCommandesWeb.cs, DematComptesAnnuels.cs, DepotsPcV2.cs, DepotsRcsV2.cs, DestinataireDossierV2.cs, DossierDca.cs, EcritureCloture.cs, EcritureCommandesWeb.cs, EcritureRequisitions.cs, EcrivainBeneficiairesDossier.cs, EcrivainChangementJuge.cs, EcrivainComptabiliteGenerale.cs, EcrivainComptesAnnuels.cs, EcrivainGestionComptesPc.cs, EcrivainImmatriculation.Commercant.cs, EcrivainImmatriculation.Secondaire.cs, EcrivainImmatriculation.cs, EcrivainInjonctionsBeneficiaires.cs, EcrivainInjonctionsComptesAnnuels.cs, EcrivainInjonctionsDePayer.cs, EcrivainInscriptionsEndettement.cs, EcrivainKbisInterne.cs, EcrivainModificationRcs.cs, EcrivainNotificationsLc.cs, EcrivainOrdonnancesASigner.cs, EcrivainRappelsRbe.cs, EcrivainRelancesBeneficiaires.cs, EcrivainRelancesComptesAnnuels.cs, EcrivainReprisePm.cs, EnveloppesCommandesWeb.cs, EnvoisCommandesWeb.cs, FacturationV2.cs, FluxDepotPc.cs, FluxEtapesJudiciaires.cs, FormaliteOfficeV2.cs, GuichetCommandesWeb.cs, InjonctionsIsurv.cs, LecteurActesRejetes.cs, LecteurActesWebNonTransmis.cs, LecteurBeneficiairesDossier.cs, LecteurBilansRejetes.cs, LecteurChiffresDossier.cs, LecteurComptabiliteGenerale.cs, LecteurComptesAnnuels.cs, LecteurComptesPc.cs, LecteurDiligencesRcs.cs, LecteurDivergencesBen.cs, LecteurDossierRcs.cs, LecteurImmatriculation.cs, LecteurInjonctionsBeneficiaires.cs, LecteurInjonctionsComptesAnnuels.cs, LecteurKbisInterne.cs, LecteurModificationRcs.cs, LecteurNotifications.cs, LecteurRappelsRbe.cs, LecteurRelancesBeneficiaires.cs, LecteurRelancesComptesAnnuels.cs, LecteurReprisePm.cs, LecteurRetentionActes.cs, LecteurRetourNotificationDemat.cs, LectureActes.cs, LectureArchivage.cs, LectureCommandesWeb.cs, LectureDossier.cs, LectureDossierJudiciaire.cs, LectureDossiersOuverts.cs, LectureEntreprisesRequi.cs, MentionsOfficeV2.cs, MotsDirecteursPcV2.cs, PropositionsCommandesWeb.cs, RelancesRsurv.cs
- `rcs.Adresse` (45) : AdressesCommandesWeb.cs, BodaccBordereau.cs, BodaccV2.cs, BordereauNumerisation.cs, CreationPcV2.cs, DecisionsCommandesWeb.cs, DestinataireDossierV2.cs, DirigeantsPcV2.cs, DirigeantsV2.cs, EcrivainClientsExpresso.cs, EcrivainImmatriculation.cs, EcrivainInscriptionsEndettement.cs, EcrivainModificationRcs.cs, EcrivainNotificationsLc.cs, EditionsEvenement.cs, EditionsEvenementV2.cs, EditionsRcsV2.cs, EtablissementsPcV2.cs, FacturationV2.cs, Facture.cs, FluxEditionsRcs.cs, FluxEtapesJudiciaires.cs, FluxModelesHtml.cs, FormaliteOfficeV2.cs, GestesGestionCommerciale.cs, GuichetCommandesWeb.cs, ImportFichierCreances.cs, InpiImr.cs, LecteurBeneficiairesDossier.cs, LecteurClientsExpresso.cs, LecteurDestinatairesRedaction.cs, LecteurDossierRcs.cs, LecteurEditionsDifferees.cs, LecteurInjonctionsBeneficiaires.cs, LecteurKbisInterne.cs, LecteurRelancesBeneficiaires.cs, LectureActeurs.cs, LectureCommandesWeb.cs, LectureDossier.cs, LectureEntreprisesRequi.cs, LectureExtraitKbis.cs, MentionsOfficeV2.cs, MotsDirecteursV2.cs, PropositionsCommandesWeb.cs, ReleveComptePc.cs
- `rcs.Repertoire` (9) : EcritureActeurs.cs, EcritureCloture.cs, EcrivainClientsExpresso.cs, EcrivainConvocations.cs, EditionsEvenementV2.cs, EtapesInstanceV2.cs, IntervenantsPcV2.cs, LectureActeurs.cs, LectureCloture.cs
- `rcs.Dossier` (103) : AvisRcsBanqueDeFrance.cs, BodaccAnnonces.cs, BodaccBordereau.cs, BodaccV2.cs, BordereauNumerisation.cs, CasierEvenementPcV2.cs, ChampsPcV2.cs, CreationNonInscritCommandesWeb.cs, CreationPcV2.cs, CreationV2.cs, DecisionsCommandesWeb.cs, DematComptesAnnuels.cs, DepotsPcV2.cs, DepotsRcsV2.cs, DestinataireDossierV2.cs, DossierDca.cs, EcritureArchivage.cs, EcritureCloture.cs, EcritureCommandesWeb.cs, EcritureInformationsDossier.cs, EcritureRequisitions.cs, EcrivainActesRejetes.cs, EcrivainActesWebNonTransmis.cs, EcrivainBeneficiairesDossier.cs, EcrivainBilansRejetes.cs, EcrivainComptesAnnuels.cs, EcrivainConsoleSurveillances.cs, EcrivainConvocations.cs, EcrivainDivergencesBen.cs, EcrivainEncaissementsExpresso.cs, EcrivainImmatriculation.Commercant.cs, EcrivainImmatriculation.Secondaire.cs, EcrivainImmatriculation.cs, EcrivainInjonctionsBeneficiaires.cs, EcrivainInjonctionsComptesAnnuels.cs, EcrivainInjonctionsDePayer.cs, EcrivainInscriptionsEndettement.cs, EcrivainKbisInterne.cs, EcrivainModificationRcs.cs, EcrivainNotificationsLc.cs, EcrivainOrdonnancesASigner.cs, EcrivainRappelsRbe.cs, EcrivainRelancesBeneficiaires.cs, EcrivainRelancesComptesAnnuels.cs, EcrivainReprisePm.cs, EnveloppesCommandesWeb.cs, FacturationV2.cs, FluxDepotPc.cs, FluxDesDossiers.cs, FluxEditionsRcs.cs, FluxEtapesJudiciaires.cs, FormaliteOfficeV2.cs, GuichetCommandesWeb.cs, InjonctionsIsurv.cs, InpiFormalites.cs, InpiImr.cs, Kbis.cs, LecteurActesRejetes.cs, LecteurActesWebNonTransmis.cs, LecteurBeneficiairesDossier.cs, LecteurBilansRejetes.cs, LecteurChequesEmis.cs, LecteurChiffresDossier.cs, LecteurComptesAnnuels.cs, LecteurConvocations.cs, LecteurDiligencesRcs.cs, LecteurDivergencesBen.cs, LecteurDossierRcs.cs, LecteurEditionsAttente.cs, LecteurImmatriculation.cs, LecteurInjonctionsBeneficiaires.cs, LecteurInjonctionsComptesAnnuels.cs, LecteurKbisInterne.cs, LecteurModificationRcs.cs, LecteurNotifications.cs, LecteurRappelsRbe.cs, LecteurRechercheBeneficiaires.cs, LecteurRelancesBeneficiaires.cs, LecteurRelancesComptesAnnuels.cs, LecteurReprisePm.cs, LecteurRetentionActes.cs, LecteurRetourNotificationDemat.cs, LectureActes.cs, LectureAlertes.cs, LectureArchivage.cs, LectureBodacc.cs, LectureCloture.cs, LectureCommandesWeb.cs, LectureDemandes.cs, LectureDossier.cs, LectureDossierJudiciaire.cs, LectureDossiersOuverts.cs, LectureEncaissements.cs, LectureEntreprisesRequi.cs, LectureFactures.cs, LecturePiecesDossier.cs, LrarRetours.cs, MentionsOfficeV2.cs, PropositionsCommandesWeb.cs, RechercheSurveillancesV2.cs, ReglesDca.cs, RelancesRsurv.cs, SuitesSuppressionPcV2.cs
- `rcs.DossierMorale` (30) : BodaccBordereau.cs, BodaccV2.cs, BordereauNumerisation.cs, DecisionsCommandesWeb.cs, DematComptesAnnuels.cs, DestinataireDossierV2.cs, DossierDca.cs, EcrivainComptesAnnuels.cs, EcrivainImmatriculation.Secondaire.cs, EcrivainImmatriculation.cs, EcrivainModificationRcs.cs, FluxDepotPc.cs, FluxEditionsRcs.cs, FormaliteOfficeV2.cs, InjonctionsIsurv.cs, InpiImr.cs, LecteurBeneficiairesDossier.cs, LecteurDossierRcs.cs, LecteurInjonctionsBeneficiaires.cs, LecteurKbisInterne.cs, LecteurRelancesBeneficiaires.cs, LecteurRelancesComptesAnnuels.cs, LectureAlertes.cs, LectureDossier.cs, LecturesParLeCode.cs, MentionsOfficeV2.cs, MotsDirecteursPcV2.cs, QuestionsDca.cs, ReglesDca.cs, SuitesSuppressionPcV2.cs
- `rcs.DossierPhysique` (13) : BordereauNumerisation.cs, CasierEvenementPcV2.cs, ChampsPcV2.cs, CreationPcV2.cs, EcrivainImmatriculation.Commercant.cs, FluxDepotPc.cs, FluxEditionsRcs.cs, InpiImr.cs, LecteurKbisInterne.cs, LectureAlertes.cs, LectureDossier.cs, MentionsOfficeV2.cs, SuitesSuppressionPcV2.cs
- `rcs.Dirigeant` (17) : CreationPcV2.cs, DestinataireDossierV2.cs, DirigeantsV2.cs, DossierDca.cs, EcrivainConvocations.cs, EcrivainImmatriculation.cs, EcrivainModificationRcs.cs, FacturationV2.cs, GuichetCommandesWeb.cs, InjonctionsIsurv.cs, LecteurKbisInterne.cs, LecteurRelancesComptesAnnuels.cs, LectureExtraitKbis.cs, LecturesParLeCode.cs, PassageCfeV2.cs, QuestionsDca.cs, RelancesRsurv.cs
- `rcs.RepresentantPermanent` (2) : DirigeantsV2.cs, LectureExtraitKbis.cs
- `rcs.SituationMatrimoniale` (1) : LectureExtraitKbis.cs
- `rcs.BeneficiaireEffectif` (5) : EcrivainBeneficiairesDossier.cs, EcrivainImmatriculation.cs, LecteurBeneficiairesDossier.cs, LecteurDossierRcs.cs, LecteurRechercheBeneficiaires.cs
- `rcs.BeneficiaireEffectifVersion` (1) : EcrivainBeneficiairesDossier.cs
- `rcs.DivergenceDetail` (3) : EcrivainBeneficiairesDossier.cs, LecteurDivergencesBen.cs, LecteurRechercheBeneficiaires.cs
- `rcs.Etablissement` (20) : BodaccV2.cs, BordereauNumerisation.cs, CreationNonInscritCommandesWeb.cs, CreationPcV2.cs, CreationV2.cs, DecisionsCommandesWeb.cs, DestinataireDossierV2.cs, DossierDca.cs, EcrivainImmatriculation.Commercant.cs, EcrivainImmatriculation.Secondaire.cs, EcrivainImmatriculation.cs, EcrivainModificationRcs.cs, FluxEditionsRcs.cs, FormaliteOfficeV2.cs, InpiImr.cs, LecteurInjonctionsBeneficiaires.cs, LecteurKbisInterne.cs, LecteurRelancesBeneficiaires.cs, LectureExtraitKbis.cs, ReglesDca.cs
- `rcs.Activite` (10) : CreationPcV2.cs, DossierDca.cs, EcrivainImmatriculation.Commercant.cs, EcrivainImmatriculation.Secondaire.cs, EcrivainImmatriculation.cs, EcrivainModificationRcs.cs, LecteurKbisInterne.cs, LectureDossier.cs, LectureExtraitKbis.cs, ReglesDca.cs
- `rcs.OrigineFonds` (1) : LectureExtraitKbis.cs
- `rcs.Entourage` (1) : LectureExtraitKbis.cs
- `rcs.NomDomaine` (1) : LectureExtraitKbis.cs
- `rcs.EvenementRegistre` (16) : BordereauNumerisation.cs, DecisionsCommandesWeb.cs, DepotsRcsV2.cs, DossierDca.cs, EcrivainComptesAnnuels.cs, EcrivainDiligencesRcs.cs, EcrivainImmatriculation.Commercant.cs, EcrivainImmatriculation.Secondaire.cs, EcrivainImmatriculation.cs, EcrivainModificationRcs.cs, EcrivainOrdonnancesASigner.cs, FormaliteOfficeV2.cs, InpiImr.cs, LecteurInjonctionsBeneficiaires.cs, LecteurRelancesBeneficiaires.cs, LectureExtraitKbis.cs
- `rcs.Mention` (12) : DecisionsCommandesWeb.cs, EcrivainDiligencesRcs.cs, EcrivainImmatriculation.Commercant.cs, EcrivainImmatriculation.Secondaire.cs, EcrivainImmatriculation.cs, EcrivainInscriptionsEndettement.cs, EcrivainModificationRcs.cs, FormaliteOfficeV2.cs, LecteurRelancesBeneficiaires.cs, LecteurRelancesComptesAnnuels.cs, LectureAlertes.cs, LectureExtraitKbis.cs
- `rcs.Note` (2) : EcrivainDiligencesRcs.cs, EcrivainInscriptionsEndettement.cs
- `rcs.Depot` (30) : BodaccBordereau.cs, BordereauNumerisation.cs, CreationV2.cs, DecisionsCommandesWeb.cs, DepotsRcsV2.cs, DossierDca.cs, EcritureActes.cs, EcrivainActesRejetes.cs, EcrivainActesWebNonTransmis.cs, EcrivainBilansRejetes.cs, EcrivainComptesAnnuels.cs, EcrivainDepotsActes.cs, EcrivainDepotsBeneficiaires.cs, EcrivainImmatriculation.cs, EcrivainModificationRcs.cs, FluxEditionsRcs.cs, InpiImr.cs, LecteurActesRejetes.cs, LecteurActesWebNonTransmis.cs, LecteurBilansRejetes.cs, LecteurChiffresDossier.cs, LecteurComptesAnnuels.cs, LecteurDossierRcs.cs, LecteurInjonctionsBeneficiaires.cs, LecteurRelancesBeneficiaires.cs, LecteurRetentionActes.cs, LectureActes.cs, LectureAlertes.cs, LecturePiecesDossier.cs, ReglesDca.cs
- `rcs.ActeDepose` (23) : BordereauNumerisation.cs, CreationV2.cs, DepotsRcsV2.cs, EcritureActes.cs, EcrivainActesRejetes.cs, EcrivainActesWebNonTransmis.cs, EcrivainBilansRejetes.cs, EcrivainDepotsBeneficiaires.cs, EcrivainImmatriculation.cs, EcrivainModificationRcs.cs, EcrivainOrdonnancesASigner.cs, InpiImr.cs, LecteurActesRejetes.cs, LecteurActesWebNonTransmis.cs, LecteurBilansRejetes.cs, LecteurChiffresDossier.cs, LecteurDossierRcs.cs, LecteurInjonctionsBeneficiaires.cs, LecteurRelancesBeneficiaires.cs, LecteurRetentionActes.cs, LectureActes.cs, LectureAlertes.cs, LecturePiecesDossier.cs
- `rcs.Exercice` (28) : BordereauNumerisation.cs, DossierDca.cs, EcrivainBilansRejetes.cs, EcrivainComptesAnnuels.cs, EcrivainConsoleSurveillances.cs, EcrivainDepotsActes.cs, EcrivainDiligencesRcs.cs, EcrivainImmatriculation.cs, EcrivainInjonctionsComptesAnnuels.cs, EcrivainOrdonnancesASigner.cs, EcrivainRelancesComptesAnnuels.cs, FluxEditionsRcs.cs, InjonctionsIsurv.cs, InpiImr.cs, LecteurBilansRejetes.cs, LecteurChiffresDossier.cs, LecteurComptesAnnuels.cs, LecteurConvocations.cs, LecteurDiligencesRcs.cs, LecteurDossierRcs.cs, LecteurInjonctionsComptesAnnuels.cs, LecteurRelancesComptesAnnuels.cs, LecteurRetourNotificationDemat.cs, LectureAlertes.cs, LectureExtraitKbis.cs, LecturePiecesDossier.cs, RechercheSurveillancesV2.cs, ReglesDca.cs
- `rcs.PassageCfe` (8) : DecisionsCommandesWeb.cs, EcritureArchivage.cs, EcrivainNotificationsLc.cs, FluxEditionsRcs.cs, FormaliteOfficeV2.cs, LectureAlertes.cs, LecturePiecesDossier.cs, PassageCfeV2.cs
- `rcs.DemandeCasier` (9) : CasierEvenementPcV2.cs, EcrivainCorrectionCasier.cs, EcrivainDiligencesRcs.cs, EcrivainImmatriculation.Commercant.cs, EcrivainImmatriculation.cs, EcrivainModificationRcs.cs, EditionsEvenementV2.cs, EvenementsSaisisPcV2.cs, LecteurCorrectionCasier.cs
- `rcs.InterdictionGerer` (2) : EcrivainDemandesFnig.cs, LecteurDemandesFnig.cs
- `rcs.ReglageDiligence` (12) : EcrivainInjonctionsBeneficiaires.cs, EcrivainOrdonnancesASigner.cs, EcrivainRelancesBeneficiaires.cs, InjonctionsIsurv.cs, LecteurConsoleSurveillances.cs, LecteurInjonctionsBeneficiaires.cs, LecteurOrdonnancesASigner.cs, LecteurRetourNotificationDemat.cs, LrarPreuves.cs, RechercheSurveillancesV2.cs, RegularisationInjonctionV2.cs, RelancesRsurv.cs
- `rcs.Surete` (10) : EcrivainInscriptionsEndettement.cs, EcrivainMentionsEnMarge.cs, EnvoisCommandesWeb.cs, FluxEditionsRcs.cs, LecteurDossierRcs.cs, LecteurInscriptionsEndettement.cs, LecteurMentionsEnMarge.cs, LectureDossierJudiciaire.cs, LectureEntreprisesRequi.cs, LecturePiecesDossier.cs
- `rcs.PartieSurete` (9) : EcrivainInscriptionsEndettement.cs, EcrivainMentionsEnMarge.cs, EnvoisCommandesWeb.cs, LecteurDossierRcs.cs, LecteurInscriptionsEndettement.cs, LecteurMentionsEnMarge.cs, LectureDossierJudiciaire.cs, LectureEntreprisesRequi.cs, LecturePiecesDossier.cs
- `rcs.FormaliteSurete` (7) : EcrivainInscriptionsEndettement.cs, EcrivainMentionsEnMarge.cs, EnvoisCommandesWeb.cs, LecteurMentionsEnMarge.cs, LectureDossierJudiciaire.cs, LectureEntreprisesRequi.cs, LecturePiecesDossier.cs
- `rcs.Demande` (140) : ArbreGestionCommerciale.cs, BordereauNumerisation.cs, ContestationsCreancesV2.cs, CourrierLrar.cs, CreancesPcV2.cs, CreationNonInscritCommandesWeb.cs, CreationV2.cs, DemandeClotureeV2.cs, DematComptesAnnuels.cs, DematControlePieces.cs, DepotsPcV2.cs, DepotsRcsV2.cs, DossierDca.cs, EcritureArchivage.cs, EcritureCommandesWeb.cs, EcritureConsultationJud.cs, EcritureDemandes.cs, EcritureDepotsJud.cs, EcritureFactures.cs, EcritureInformationsDossier.cs, EcritureRequisitions.cs, EcrivainBeneficiairesDossier.cs, EcrivainBilansRejetes.cs, EcrivainChequesEmis.cs, EcrivainClientsExpresso.cs, EcrivainComptabiliteGenerale.cs, EcrivainComptesAnnuels.cs, EcrivainComptesPc.cs, EcrivainConvocations.cs, EcrivainCorrectionCasier.cs, EcrivainCreancesControle.cs, EcrivainDepotsActes.cs, EcrivainDepotsBeneficiaires.cs, EcrivainDepotsPcEnMasse.cs, EcrivainDiligencesRcs.cs, EcrivainDivergencesBen.cs, EcrivainEditionsAttente.cs, EcrivainEncaissementsExpresso.cs, EcrivainFibenExpresso.cs, EcrivainImmatriculation.Commercant.cs, EcrivainImmatriculation.Secondaire.cs, EcrivainImmatriculation.cs, EcrivainInjonctionsBeneficiaires.cs, EcrivainInjonctionsDePayer.cs, EcrivainInscriptionsEndettement.cs, EcrivainInstanceJudiciaire.cs, EcrivainIntegrationCreances.cs, EcrivainKbisInterne.cs, EcrivainLettresCheques.cs, EcrivainMentionsEnMarge.cs, EcrivainModificationRcs.cs, EcrivainNotificationsLc.cs, EcrivainNouvellesProcedures.cs, EcrivainOrdonnancesASigner.cs, EcrivainProceduresCollectives.cs, EcrivainPublicitesEnAttente.cs, EcrivainRappelsRbe.cs, EcrivainRedactionEnMasse.cs, EcrivainRelancesFactures.cs, EcrivainReprisePm.cs, EcrivainRetourNotificationDemat.cs, EcrivainSuiviDematerialisation.cs, EcrivainSuiviIp.cs, EcrivainSurveillanceIp.cs, EcrivainTvaExpresso.cs, EditionsV2.cs, EnveloppesCommandesWeb.cs, EtapesMjudV2.cs, FacturationV2.cs, Facture.cs, FichesAudienceV2.cs, FluxDepotPc.cs, FluxDesDossiers.cs, FluxEditionsRcs.cs, FluxEtapesJudiciaires.cs, FluxLrar.cs, FormaliteOfficeV2.cs, GestesGestionCommerciale.cs, GuichetCommandesWeb.cs, InjonctionsIsurv.cs, InpiFormalites.cs, LecteurBilansRejetes.cs, LecteurChequesEmis.cs, LecteurClientsExpresso.cs, LecteurComptabiliteGenerale.cs, LecteurComptesAnnuels.cs, LecteurComptesPc.cs, LecteurCorrectionCasier.cs, LecteurDossierRcs.cs, LecteurEditionsAttente.cs, LecteurEditionsDifferees.cs, LecteurEncaissementsExpresso.cs, LecteurEtatAffaire.cs, LecteurImmatriculation.cs, LecteurInjonctionsBeneficiaires.cs, LecteurInjonctionsComptesAnnuels.cs, LecteurInjonctionsDePayer.cs, LecteurInscriptionsEndettement.cs, LecteurInstanceJudiciaire.cs, LecteurKbisInterne.cs, LecteurLettresCheques.cs, LecteurMentionsEnMarge.cs, LecteurMesuresProvisoires.cs, LecteurModificationCreance.cs, LecteurModificationRcs.cs, LecteurNotifications.cs, LecteurNouvelleInstance.cs, LecteurOrdonnancesASigner.cs, LecteurProceduresCollectives.cs, LecteurRappelsRbe.cs, LecteurRelancesBeneficiaires.cs, LecteurRelancesComptesAnnuels.cs, LecteurRelancesFactures.cs, LecteurReprisePm.cs, LecteurRetourNotificationDemat.cs, LecteurTransmissionDocuments.cs, LectureActes.cs, LectureAlertes.cs, LectureArrivees.cs, LectureCommandesRequi.cs, LectureCommandesWeb.cs, LectureConsultationJud.cs, LectureDemandes.cs, LectureDepotsJud.cs, LectureDocDemat.cs, LectureEncaissements.cs, LectureFactures.cs, LecturePiecesDossier.cs, LectureTaches.cs, LectureVerrous.cs, LrarEnvoi.cs, LrarRetours.cs, MoteurModelesHtml.cs, PassageCfeV2.cs, ReglesDca.cs, RegularisationInjonctionV2.cs, RejetCommandesWeb.cs, SauvegardeInstanceV2.cs, TracesCourriels.cs, VerrouDemandeV2.cs
- `rcs.DemandeObjet` (18) : CreationV2.cs, DepotsPcV2.cs, EcritureCloture.cs, EcrivainSuiviIp.cs, EcrivainSurveillanceIp.cs, EditionsV2.cs, EtapesMjudV2.cs, FluxModelesHtml.cs, LecteurInstanceJudiciaire.cs, LecteurMesuresProvisoires.cs, LecteurModificationCreance.cs, LecteurNouvelleInstance.cs, LecteurOrdonnancesASigner.cs, LecteurProceduresCollectives.cs, LectureDepotsJud.cs, LectureVerrous.cs, SauvegardeInstanceV2.cs, VerrouDemandeV2.cs
- `rcs.SaisieDemande` (4) : EcrivainClientsExpresso.cs, EcrivainImmatriculation.cs, LecteurClientsExpresso.cs, MessagesBatchV2.cs
- `pcol.ActeurProcedure` (12) : CreationPcV2.cs, DepotsPcV2.cs, DirigeantsPcV2.cs, EcritureCloture.cs, EditionsEvenementV2.cs, FluxEtapesJudiciaires.cs, IntervenantsPcV2.cs, LecteurDestinatairesRedaction.cs, LectureCloture.cs, ListePreparatoireXmlV2.cs, MentionsOfficeV2.cs, MotsDirecteursPcV2.cs
- `pcol.OrganeProcedure` (19) : AvisAdmissionCreance.cs, ContestationsCreancesV2.cs, CreancesPcV2.cs, DepotsPcV2.cs, EcritureCloture.cs, EcrivainChangementJuge.cs, EcrivainNouvellesProcedures.cs, EcrivainOrdonnancesASigner.cs, EcrivainProceduresCollectives.cs, EditionsEvenementV2.cs, FichesAudienceV2.cs, FluxEtapesJudiciaires.cs, LecteurChangementJuge.cs, LectureDossierJudiciaire.cs, ListePreparatoireXmlV2.cs, MentionsOfficeV2.cs, MotsDirecteursPcV2.cs, OrganesEtapePcV2.cs, OrganesPc.cs
- `pcol.Magistrat` (29) : AudiencesV2.cs, ContestationsCreancesV2.cs, DepotsPcV2.cs, EcritureActeurs.cs, EcrivainChangementJuge.cs, EcrivainComposition.cs, EcrivainInjonctionsDePayer.cs, EcrivainOrdonnancesASigner.cs, EcrivainSignatureElectronique.cs, EcrivainSuiviIp.cs, EcrivainSurveillanceIp.cs, EditionsEvenementV2.cs, EtapesInstanceV2.cs, FichesAudienceV2.cs, FluxEtapesJudiciaires.cs, InjonctionsIsurv.cs, LecteurChangementJuge.cs, LecteurListeDeliberes.cs, LecteurSignatureElectronique.cs, LectureActeurs.cs, LectureDossierJudiciaire.cs, LectureGestionAudiences.cs, ListePreparatoireXmlV2.cs, MentionsOfficeV2.cs, MinutesAudience.cs, MotsDirecteursPcV2.cs, MotsDirecteursV2.cs, OrganesEtapePcV2.cs, OrganesPc.cs
- `pcol.MandataireJudiciaire` (23) : AutresChiffresPcV2.cs, AvisAdmissionCreance.cs, CreancesPcV2.cs, DepotsPcV2.cs, EcritureActeurs.cs, EcritureCloture.cs, EcritureCoffreFort.cs, EcrivainProceduresCollectives.cs, EcrivainTiersPayeursExpresso.cs, EditionsEvenementV2.cs, EtapesInstanceV2.cs, FichesAudienceV2.cs, FluxEtapesJudiciaires.cs, LecteurChangementJuge.cs, LecteurEditionsAttente.cs, LecteurTiersPayeursExpresso.cs, LectureActeurs.cs, LectureCoffreFort.cs, LectureDossierJudiciaire.cs, ListePreparatoireXmlV2.cs, MentionsOfficeV2.cs, OrganesEtapePcV2.cs, OrganesPc.cs
- `pcol.ChiffresProcedure` (5) : AutresChiffresPcV2.cs, DepotsPcV2.cs, EcrivainNouvellesProcedures.cs, EcrivainProceduresCollectives.cs, LecteurProceduresCollectives.cs
- `pcol.Evenement` (52) : BodaccBordereau.cs, ContestationsCreancesV2.cs, CreationV2.cs, DepotsPcV2.cs, EcritureCloture.cs, EcritureCoffreFort.cs, EcritureCommandesWeb.cs, EcrivainConvocations.cs, EcrivainCreancesControle.cs, EcrivainDepotsPcEnMasse.cs, EcrivainExpertises.cs, EcrivainInjonctionsDePayer.cs, EcrivainMesuresProvisoires.cs, EcrivainOrdonnancesASigner.cs, EcrivainOrdonnancesTresor.cs, EcrivainProceduresCollectives.cs, EcrivainPublicitesEnAttente.cs, EcrivainRedactionEnMasse.cs, EcrivainRetourNotificationDemat.cs, EcrivainRetoursLrar.cs, EcrivainSuiviDematerialisation.cs, EcrivainSuiviIp.cs, EcrivainSurveillanceIp.cs, EditionsEvenement.cs, EtapesInstanceV2.cs, EtapesMjudV2.cs, EvenementsProcedureV2.cs, EvenementsSaisisPcV2.cs, FichesAudienceV2.cs, FluxDepotPc.cs, FluxEpi.cs, FluxEtapesJudiciaires.cs, FluxLrar.cs, LecteurConvocations.cs, LecteurDossierJudiciaire.cs, LecteurInstanceJudiciaire.cs, LecteurMesuresProvisoires.cs, LecteurRetourNotificationDemat.cs, LecteurSuiviDematerialisation.cs, LecteurSuiviIp.cs, LecteurSurveillanceIp.cs, LectureBodacc.cs, LectureCloture.cs, LectureDepotsJud.cs, LectureDossierJudiciaire.cs, ListePreparatoireXmlV2.cs, LrarEnvoi.cs, LrarRetours.cs, MentionsOfficeV2.cs, RegularisationInjonctionV2.cs, SuitesSuppressionPcV2.cs, TitreExecutoireV2.cs
- `pcol.Creance` (8) : AvisAdmissionCreance.cs, CreancesPcV2.cs, DepotsPcV2.cs, EcrivainCreancesControle.cs, EcrivainModificationCreance.cs, EditionsEvenementV2.cs, FluxEtapesJudiciaires.cs, LecteurModificationCreance.cs
- `pcol.TypeActeProcedure` (2) : EcritureCloture.cs, EcrivainChangementJuge.cs
- `pcol.Partie` (33) : ContestationsCreancesV2.cs, CreationV2.cs, EcritureCloture.cs, EcrivainChangementJuge.cs, EcrivainCreancesControle.cs, EcrivainDestinatairesRedaction.cs, EcrivainExpertises.cs, EcrivainInjonctionsDePayer.cs, EcrivainOrdonnancesASigner.cs, EcrivainOrdonnancesTresor.cs, EcrivainSuiviIp.cs, EcrivainSurveillanceIp.cs, EditionsEvenementV2.cs, EtapesInstanceV2.cs, EtapesMjudV2.cs, FacturationV2.cs, FluxEtapesJudiciaires.cs, InjonctionsIsurv.cs, LecteurDestinatairesRedaction.cs, LecteurDossierJudiciaire.cs, LecteurExpertises.cs, LecteurInjonctionsBeneficiaires.cs, LecteurInjonctionsDePayer.cs, LecteurInstanceJudiciaire.cs, LecteurMesuresProvisoires.cs, LecteurRelancesBeneficiaires.cs, LecteurSuiviIp.cs, LecteurSurveillanceIp.cs, LectureCloture.cs, LectureDossierJudiciaire.cs, ListePreparatoireXmlV2.cs, MotsDirecteursV2.cs, SauvegardeInstanceV2.cs
- `pcol.Mandataire` (11) : AnomaliesEnrolement.cs, CreancesPcV2.cs, EcrivainClientsExpresso.cs, EcrivainOrdonnancesASigner.cs, EditionsEvenementV2.cs, EtapesInstanceV2.cs, FacturationV2.cs, FluxEtapesJudiciaires.cs, ImportFichierCreances.cs, LecteurDestinatairesRedaction.cs, MotsDirecteursV2.cs
- `pcol.Decision` (43) : ContestationsCreancesV2.cs, CreationV2.cs, EcritureCloture.cs, EcritureCoffreFort.cs, EcritureRedaction.cs, EcrivainChangementJuge.cs, EcrivainCreancesControle.cs, EcrivainDestinatairesRedaction.cs, EcrivainImpressionLegale.cs, EcrivainInjonctionsDePayer.cs, EcrivainMiseAuPointChambres.cs, EcrivainOrdonnancesASigner.cs, EcrivainOrdonnancesTresor.cs, EcrivainPublicitesEnAttente.cs, EcrivainRedactionEnMasse.cs, EcrivainRetourAudience.cs, EcrivainSurveillanceIp.cs, EditionsEvenement.cs, EditionsEvenementV2.cs, EtapesInstanceV2.cs, FichesAudienceV2.cs, FluxEtapesJudiciaires.cs, InjonctionsIsurv.cs, LecteurChangementJuge.cs, LecteurDestinatairesRedaction.cs, LecteurDossierJudiciaire.cs, LecteurImpressionLegale.cs, LecteurInjonctionsDePayer.cs, LecteurInstanceJudiciaire.cs, LecteurListeDeliberes.cs, LecteurOrdonnancesASigner.cs, LecteurRedactionEnMasse.cs, LecteurSignatureElectronique.cs, LecteurSuiviIp.cs, LecteurSurveillanceIp.cs, LectureCloture.cs, LectureDossierJudiciaire.cs, LectureGedJud.cs, LectureRedaction.cs, MinutesAudience.cs, MotsDirecteursV2.cs, RegularisationInjonctionV2.cs, TitreExecutoireV2.cs
- `pcol.ParticipantMesure` (3) : EcrivainExpertises.cs, LecteurDestinatairesRedaction.cs, LecteurExpertises.cs
- `pcol.Expert` (2) : EcritureActeurs.cs, LectureActeurs.cs
- `pcol.TypeOperationMesure` (1) : EcrivainMesuresProvisoires.cs
- `fac.Client` (55) : ArbreGestionCommerciale.cs, CreationPcV2.cs, EcritureClients.cs, EcritureDepotsJud.cs, EcritureEncaissements.cs, EcritureFactures.cs, EcrivainChequesEmis.cs, EcrivainClientsExpresso.cs, EcrivainComptabiliteGenerale.cs, EcrivainComptesPc.cs, EcrivainDepotsActes.cs, EcrivainEncaissementsExpresso.cs, EcrivainFibenExpresso.cs, EcrivainGestionComptesPc.cs, EcrivainInjonctionsDePayer.cs, EcrivainInscriptionsEndettement.cs, EcrivainLettresCheques.cs, EcrivainNotificationsLc.cs, EcrivainOrdonnancesASigner.cs, EcrivainOrdonnancesTresor.cs, EcrivainRelancesFactures.cs, EcrivainRelevesClients.cs, EcrivainRemisesBanque.cs, EcrivainRetourAudience.cs, EcrivainTvaExpresso.cs, EditionsRcsV2.cs, FacturationV2.cs, Facture.cs, FichesAudienceV2.cs, FluxEditionsRcs.cs, FluxEtapesJudiciaires.cs, GestesGestionCommerciale.cs, GuichetCommandesWeb.cs, LecteurBalanceClients.cs, LecteurChangementJuge.cs, LecteurChequesEmis.cs, LecteurClientsExpresso.cs, LecteurComptabiliteGenerale.cs, LecteurComptesPc.cs, LecteurEncaissements.cs, LecteurEncaissementsExpresso.cs, LecteurEtatAffaire.cs, LecteurLettresCheques.cs, LecteurProceduresCollectives.cs, LecteurRelancesFactures.cs, LecteurRelevesClients.cs, LecteurRemisesBanque.cs, LecteurStatistiquesExpresso.cs, LectureClients.cs, LectureDemandes.cs, LectureDepotsJud.cs, LectureEncaissements.cs, LectureFactures.cs, PassageCfeV2.cs, ReleveComptePc.cs
- `fac.ClientAdresse` (22) : CreationPcV2.cs, EcritureClients.cs, EcritureFactures.cs, EcrivainClientsExpresso.cs, EcrivainComptesPc.cs, EcrivainEncaissementsExpresso.cs, EcrivainNotificationsLc.cs, EcrivainOrdonnancesTresor.cs, EcrivainRelancesFactures.cs, EcrivainRetourAudience.cs, EditionsRcsV2.cs, FacturationV2.cs, GestesGestionCommerciale.cs, GuichetCommandesWeb.cs, LecteurChangementJuge.cs, LecteurClientsExpresso.cs, LecteurEtatAffaire.cs, LecteurLettresCheques.cs, LectureClients.cs, LectureFactures.cs, PassageCfeV2.cs, ReleveComptePc.cs
- `fac.Payeur` (15) : CreationV2.cs, EcritureFactures.cs, EcrivainClientsExpresso.cs, EcrivainComptesPc.cs, EcrivainEncaissementsExpresso.cs, EcrivainGestionComptesPc.cs, EcrivainOrdonnancesTresor.cs, EcrivainProceduresCollectives.cs, EcrivainTiersPayeursExpresso.cs, LecteurClientsExpresso.cs, LecteurComptesPc.cs, LecteurEncaissements.cs, LecteurLettresCheques.cs, LecteurTiersPayeursExpresso.cs, ReleveComptePc.cs
- `fac.LigneFacture` (30) : ArbreGestionCommerciale.cs, DossierDca.cs, EcritureFactures.cs, EcrivainClientsExpresso.cs, EcrivainComptabiliteGenerale.cs, EcrivainGestionComptesPc.cs, EcrivainInscriptionsEndettement.cs, EcrivainNotificationsLc.cs, EcrivainOrdonnancesASigner.cs, EcrivainOrdonnancesTresor.cs, EcrivainRelancesFactures.cs, EcrivainTvaExpresso.cs, FacturationV2.cs, Facture.cs, FichesAudienceV2.cs, GestesGestionCommerciale.cs, GuichetCommandesWeb.cs, LecteurArticles.cs, LecteurBalanceClients.cs, LecteurClientsExpresso.cs, LecteurEncaissementsExpresso.cs, LecteurEtatAffaire.cs, LecteurLettresCheques.cs, LecteurRemisesBanque.cs, LecteurStatistiquesExpresso.cs, LectureEncaissements.cs, LectureFactures.cs, RegularisationInjonctionV2.cs, ReleveComptePc.cs, SignatureNf525V2.cs
- `fac.EncaissementRejete` (6) : EcrivainClientsExpresso.cs, EcrivainEncaissementsExpresso.cs, EcrivainLettresCheques.cs, LecteurClientsExpresso.cs, LecteurEncaissementsExpresso.cs, LecteurLettresCheques.cs
- `fac.Banque` (14) : EcrivainClientsExpresso.cs, EcrivainComptabiliteGenerale.cs, EcrivainExpertises.cs, EcrivainFacturationExpresso.cs, EcrivainLettresCheques.cs, EcrivainModesPaiement.cs, EcrivainNotificationsLc.cs, EcrivainRemisesBanque.cs, LecteurComptabiliteGenerale.cs, LecteurExpertises.cs, LecteurFacturationExpresso.cs, LecteurLettresCheques.cs, LecteurModesPaiement.cs, LecteurRemisesBanque.cs
- `fac.ModePaiement` (7) : EcrivainFacturationExpresso.cs, EcrivainLettresCheques.cs, EcrivainModesPaiement.cs, EcrivainRemisesBanque.cs, LecteurFacturationExpresso.cs, LecteurModesPaiement.cs, LecteurRemisesBanque.cs
- `fac.LigneDemandeTresor` (1) : EcrivainOrdonnancesTresor.cs
- `edi.Edition` (65) : ApercuEtatV2.cs, BordereauLrar.cs, BordereauNumerisation.cs, CourrierLrar.cs, CreationV2.cs, DecisionsCommandesWeb.cs, EcritureCloture.cs, EcritureCoffreFort.cs, EcritureCommandesWeb.cs, EcritureRequisitions.cs, EcrivainChangementJuge.cs, EcrivainClientsExpresso.cs, EcrivainConsoleSurveillances.cs, EcrivainConvocations.cs, EcrivainDepotsPcEnMasse.cs, EcrivainEditionsAttente.cs, EcrivainEditionsDifferees.cs, EcrivainFibenExpresso.cs, EcrivainImmatriculation.cs, EcrivainPublicitesEnAttente.cs, EcrivainRelancesBeneficiaires.cs, EcrivainRetourNotificationDemat.cs, EcrivainRetoursLrar.cs, EcrivainSuiviDematerialisation.cs, EcrivainSurveillanceIp.cs, EditionsEtatsV2.cs, EditionsEvenement.cs, EditionsEvenementV2.cs, EditionsV2.cs, EnveloppesCommandesWeb.cs, EnvoisCommandesWeb.cs, FacturationV2.cs, Facture.cs, FichesAudienceV2.cs, FluxEditionsRcs.cs, FluxEtapesJudiciaires.cs, FluxLrar.cs, FusionAspose.cs, GestesGestionCommerciale.cs, Kbis.cs, LecteurConvocations.cs, LecteurEditionsAttente.cs, LecteurEditionsDifferees.cs, LecteurRetourNotificationDemat.cs, LecteurRetoursLrar.cs, LecteurSignatureElectronique.cs, LecteurTribunalDigital.cs, LectureAlertes.cs, LectureArrivees.cs, LectureCloture.cs, LectureCommandesRequi.cs, LectureCommandesWeb.cs, LecturePiecesDossier.cs, LignesEditionV2.cs, LrarEnvoi.cs, LrarPreuves.cs, LrarRetours.cs, MessagesBatchV2.cs, MinutesAudience.cs, MoteurModelesHtml.cs, PiecesCommandesWeb.cs, ProductionV3.cs, RelancesRsurv.cs, TitreExecutoireV2.cs, TracesCourriels.cs
- `edi.DestinataireEdition` (11) : EcritureCommandesWeb.cs, EcrivainClientsExpresso.cs, EcrivainConvocations.cs, EditionsRcsV2.cs, FacturationV2.cs, GestesGestionCommerciale.cs, GuichetCommandesWeb.cs, LecteurClientsExpresso.cs, LecteurEditionsDifferees.cs, LecturePiecesDossier.cs, LrarEnvoi.cs
- `edi.EditionCourriel` (1) : TracesCourriels.cs
- `edi.Impression` (8) : CourrierLrar.cs, EcrivainEditionsAttente.cs, EcrivainEditionsDifferees.cs, EnvoisCommandesWeb.cs, LecteurEditionsAttente.cs, LecteurEditionsDifferees.cs, LrarEnvoi.cs, LrarPreuves.cs
- `edi.FileImpression` (6) : EcrivainEditionsAttente.cs, EditionsEvenementV2.cs, EnvoisCommandesWeb.cs, EtapesMjudV2.cs, LecteurEditionsDifferees.cs, LrarEnvoi.cs
- `edi.Imprimante` (4) : EcritureDeclarationImprimante.cs, EcrivainEditionsDifferees.cs, EnvoisCommandesWeb.cs, LecteurEditionsAttente.cs
- `edi.ModeleEdition` (15) : DecisionsCommandesWeb.cs, DepotsPcV2.cs, EcritureCloture.cs, EcritureCommandesWeb.cs, EcrivainOrdonnancesASigner.cs, EcrivainRappelsRbe.cs, EditionsEvenement.cs, EditionsEvenementV2.cs, EditionsRcsV2.cs, EditionsV2.cs, EtapesMjudV2.cs, LecteurEditionsAttente.cs, LecturePiecesDossier.cs, MinutesAudience.cs, RelancesRsurv.cs
- `edi.LettreRecommandee` (20) : BordereauLrar.cs, EcrivainComptesAnnuels.cs, EcrivainConvocations.cs, EcrivainDepotsActes.cs, EcrivainDiligencesRcs.cs, EcrivainImmatriculation.cs, EcrivainInscriptionsEndettement.cs, EcrivainMentionsEnMarge.cs, EcrivainModificationRcs.cs, EcrivainRetourNotificationDemat.cs, EcrivainRetoursLrar.cs, EditionsRcsV2.cs, FichesAudienceV2.cs, LecteurConvocations.cs, LecteurEditionsAttente.cs, LecteurRetourNotificationDemat.cs, LecteurRetoursLrar.cs, LrarEnvoi.cs, LrarPreuves.cs, LrarRetours.cs
- `edi.EnvoiTribunalDigital` (3) : EcrivainEditionsAttente.cs, LecteurEditionsAttente.cs, LecteurTribunalDigital.cs
- `edi.Annonce` (15) : BodaccAnnonces.cs, BodaccBordereau.cs, BodaccV2.cs, DecisionsCommandesWeb.cs, DepotsPcV2.cs, EcrivainBodaccExpresso.cs, EcrivainPublicitesEnAttente.cs, EcrivainSuiviDematerialisation.cs, EditionsEvenementV2.cs, EvenementsSaisisPcV2.cs, LecteurBodaccExpresso.cs, LecteurSuiviDematerialisation.cs, LectureAlertes.cs, LectureBodacc.cs, LecturePiecesDossier.cs
- `edi.AnnonceContenu` (3) : BodaccBordereau.cs, BodaccV2.cs, DecisionsCommandesWeb.cs
- `edi.AnnoncePersonne` (2) : BodaccBordereau.cs, BodaccV2.cs
- `edi.TypeAnnonce` (2) : DepotsPcV2.cs, EvenementsSaisisPcV2.cs
- `edi.Bordereau` (4) : BodaccAnnonces.cs, BodaccBordereau.cs, LecteurSuiviDematerialisation.cs, LectureBodacc.cs
- `edi.Transmission` (2) : InpiImr.cs, LecteurEditionsAttente.cs
- `edi.DepotDemat` (33) : BordereauNumerisation.cs, ClassementPieces.cs, DematComptesAnnuels.cs, DematControlePieces.cs, DossierDca.cs, EcritureConsultationJud.cs, EcrivainComptesAnnuels.cs, EcrivainDepotsActes.cs, EcrivainDepotsBeneficiaires.cs, EcrivainDivergencesBen.cs, EcrivainInjonctionsDePayer.cs, EcrivainInscriptionsEndettement.cs, EcrivainNouvellesProcedures.cs, EcrivainTransmissionDocuments.cs, EtapesMjudV2.cs, FacturationV2.cs, FluxDesDossiers.cs, InpiFormalites.cs, LecteurComptesAnnuels.cs, LecteurInscriptionsEndettement.cs, LecteurNotifications.cs, LecteurTransmissionDocuments.cs, LecteurTribunalDigital.cs, LectureActes.cs, LectureAlertes.cs, LectureArrivees.cs, LectureConsultationJud.cs, LectureDocDemat.cs, LecturePdf.cs, ModuleAnalyseDepots.cs, MoteurAnalyse.cs, OutilsJarvitelAnalyseDca.cs, StockageAnalyses.cs
- `edi.EchangeDepot` (3) : EcrivainInscriptionsEndettement.cs, InpiFormalites.cs, LectureAlertes.cs
- `edi.PieceDepot` (7) : DematControlePieces.cs, EcritureDocDemat.cs, EcrivainInscriptionsEndettement.cs, EvenementsSaisisPcV2.cs, InpiFormalites.cs, LectureAlertes.cs, LectureDocDemat.cs
- `edi.LiasseEnvoyee` (1) : EcrivainDiligencesRcs.cs
- `edi.AvisInsee` (2) : InpiFormalites.cs, LectureAlertes.cs
- `edi.AvisBanqueFrance` (4) : AvisRcsBanqueDeFrance.cs, EcrivainFibenExpresso.cs, MentionsOfficeV2.cs, SuitesSuppressionPcV2.cs
- `edi.NotificationGreffe` (7) : EcrivainDiligencesRcs.cs, EcrivainImmatriculation.cs, EcrivainNotificationsLc.cs, EcrivainTvaExpresso.cs, LecteurNotifications.cs, LectureAlertes.cs, SuitesSuppressionPcV2.cs
- `edi.EquivalenceCode` (3) : AnomaliesEnrolement.cs, DepotsPcV2.cs, EvenementsSaisisPcV2.cs
- `edi.FluxEntrant` (1) : LectureDemandes.cs
- `doc.Document` (19) : AnnexesMinuteReda.cs, BordereauNumerisation.cs, CourrierLrar.cs, CreationV2.cs, EcritureCloture.cs, EcrivainListeDeliberes.cs, EcrivainOrdonnancesASigner.cs, EcrivainSuiviDematerialisation.cs, EcrivainSuiviIp.cs, EditionsV2.cs, FusionAspose.cs, LecturePiecesDossier.cs, MinutesAudience.cs, MoteurModelesHtml.cs, PiecesCommandesWeb.cs, PiecesNumerisees.cs, Plieuse.cs, ProductionV3.cs, TitreExecutoireV2.cs
- `doc.Piece` (20) : AnnexesMinuteReda.cs, CourrierLrar.cs, EcritureArchivage.cs, EcritureCloture.cs, EcritureCoffreFort.cs, EcritureGedJud.cs, EcrivainDiligencesRcs.cs, EcrivainOrdonnancesASigner.cs, EcrivainSuiviDematerialisation.cs, EcrivainSurveillanceIp.cs, EvenementsSaisisPcV2.cs, LecteurOrdonnancesASigner.cs, LecteurSignatureElectronique.cs, LecteurSuiviDematerialisation.cs, LectureArchivage.cs, LectureDossierJudiciaire.cs, LectureGedJud.cs, LecturePiecesDossier.cs, LectureRedaction.cs, TitreExecutoireV2.cs
- `doc.Signature` (2) : EcrivainSignatureElectronique.cs, LecteurSignatureElectronique.cs
- `ref.InformationGreffe` (26) : BodaccV2.cs, BordereauNumerisation.cs, ChampsPcV2.cs, CourrierJudiciairePcV2.cs, DecisionsCommandesWeb.cs, DepotsPcV2.cs, DestinataireDossierV2.cs, DossierDca.cs, EcrivainConsoleSurveillances.cs, EcrivainFibenExpresso.cs, EcrivainInscriptionsEndettement.cs, EcrivainLettresCheques.cs, EcrivainNotificationsLc.cs, EcrivainOrdonnancesASigner.cs, EcrivainTvaExpresso.cs, Facture.cs, FluxEtapesJudiciaires.cs, GreffeEditions.cs, InpiImr.cs, LectureExtraitKbis.cs, MentionsOfficeV2.cs, MinutesAudience.cs, MoteurModelesHtml.cs, ReglesDca.cs, RelancesRsurv.cs, ValeursGreffe.cs
- `soc.LigneSupprimee` (2) : EcrivainEditionsAttente.cs, LectureGestionAudiences.cs
- `fac.CompteurPiece` (1) : EcrivainComptabiliteGenerale.cs
- `soc.CodeEvenement` (1) : SignatureNf525V2.cs
- `soc.Compte` (59) : AdressesCommandesWeb.cs, ArbreGestionCommerciale.cs, AuteurReglage.cs, AutomateCommandesWeb.cs, CreancesPcV2.cs, CreationV2.cs, DemandeClotureeV2.cs, DematComptesAnnuels.cs, DocumentsAgents.cs, EcritureClients.cs, EcritureCommandesWeb.cs, EcritureDemandes.cs, EcritureInformationsDossier.cs, EcritureRequisitions.cs, EcrivainBilansRejetes.cs, EcrivainChangementJuge.cs, EcrivainCharges.cs, EcrivainClientsExpresso.cs, EcrivainDemandesFnig.cs, EcrivainDroitsExpresso.cs, EcrivainEcran.cs, EcrivainEncaissementsExpresso.cs, EcrivainInscriptionsEndettement.cs, EcrivainNotificationsLc.cs, EcrivainOrdonnancesASigner.cs, EcrivainPublicitesEnAttente.cs, EcrivainRelancesFactures.cs, EcrivainRelevesClients.cs, EcrivainRemisesBanque.cs, EcrivainRequetesMetier.cs, EcrivainRetourNotificationDemat.cs, EcrivainSignatureElectronique.cs, EcrivainTauxTva.cs, Facture.cs, FluxEditionsRcs.cs, FluxLrar.cs, GuichetCommandesWeb.cs, ImportFichierCreances.cs, InpiFormalites.cs, LecteurClientsExpresso.cs, LecteurComptabiliteGenerale.cs, LecteurDroitsExpresso.cs, LecteurEncaissements.cs, LecteurEncaissementsExpresso.cs, LecteurRelancesFactures.cs, LecteurRemisesBanque.cs, LecteurRequetesMetier.cs, LectureArrivees.cs, LectureDemandes.cs, LectureTaches.cs, ListePreparatoireXmlV2.cs, LrarEnvoi.cs, RepriseDroits.cs, ReprisePreferences.cs, SauvegardeInstanceV2.cs, ServiceComptes.cs, ServiceDroits.cs, ServiceIdentite.cs, SuitesSuppressionPcV2.cs
- `soc.CourrielEnvoye` (6) : EcrivainEditionsAttente.cs, EcrivainRelevesClients.cs, EnvoisCommandesWeb.cs, LectureAlertes.cs, LectureCommandesWeb.cs, TracesCourriels.cs
- `soc.ErreurTechnique` (2) : EcrivainEditionsAttente.cs, EcrivainRedactionEnMasse.cs
- `soc.FileTraitement` (1) : SignatureNf525V2.cs
- `soc.ModeleMessage` (4) : EcrivainEditionsAttente.cs, EcrivainRelevesClients.cs, EditionsEvenementV2.cs, LecteurEditionsAttente.cs
- `soc.Preference` (2) : EcrivainRequetesMetier.cs, LecteurRequetesMetier.cs
- `soc.Reglage` (1) : EcrivainOrdonnancesASigner.cs
- `soc.TraceEnvoi` (1) : LectureAlertes.cs

## Choix tranchés

Les dix décisions les plus lourdes, telles que je les ai prises. Chacune peut encore changer sans rien casser : aucune table n'est créée.

**1. Une personne n'est écrite qu'une fois ; son nom est à part.**
Aujourd'hui, 46 tables portent un prénom, et 65 un SIREN. En V3 : une fiche par personne, une fiche par nom qu'elle a porté, et ses rôles (dirigeant, partie, client…) qui
visent le nom porté ce jour-là. *Écarté* : garder le nom dans chaque table, comme la V2. *Pourquoi* : chercher « tout ce qui concerne cette société » demande aujourd'hui des dizaines
de recherches ; demain, une seule. *Ce que ça coûte* : c'est le chantier le plus long, presque tous les écrans affichent un nom.

**2. Deux fiches au même SIREN ne sont pas réunies d'office.**
Le nom ou la date de naissance doit aussi concorder. *Écarté* : réunir dès que le SIREN est le même. *Pourquoi* : dans la base de Grenoble, un SIREN est porté par 165 fiches aux
165 noms différents ; plus de 7 000 fiches auraient pris le nom d'un autre. Ces cas restent séparés et sont listés pour le greffe.

**3. Un nom ou une adresse ne se corrige plus sur place : on en ajoute un nouveau.**
*Écarté* : modifier la ligne, comme la V2. *Pourquoi* : une adresse sur deux sert à plusieurs actes ; en corriger une modifie aussi les anciens. Une facture et un Kbis délivré gardent, eux, leur
texte écrit dessus : près d'une facture sur trois porte une adresse que le client n'a plus.

**4. Un seul dossier, que la personne soit immatriculée ou non.**
*Écarté* : deux tables, « dossier RCS » et « non-inscrit ». *Pourquoi* : 14 tables portent un lien vers l'un et un lien vers l'autre, jamais remplis ensemble. *Le risque* : qu'un
non-inscrit sorte dans une liste d'immatriculés ; le genre du dossier est donc obligatoire, et l'écran du Kbis le vérifie.

**5. La prévention garde sa propre table.**
Elle a pourtant 45 colonnes sur 53 en commun avec la procédure collective. *Écarté* : les réunir. *Pourquoi* : la conciliation et le mandat ad hoc sont confidentiels (article L. 611-15 du code de commerce,
[rappel de CMS](https://cms.law/en/fra/legal-updates/prevention-des-difficultes-des-entreprises-la-confidentialite-au-service-de-la-transparence)). Dans une table commune, un seul oubli de
filtre publierait qu'une entreprise est en difficulté.

**6. Ce que la V2 a coupé en deux est recollé.**
Le dirigeant et son état civil, l'exercice et ses chiffres, la sûreté et sa créance, la mention et son texte : à chaque fois, une ligne d'un côté pour une ligne de l'autre. *Écarté* : reprendre les
tables une pour une. *Pourquoi* : moins de tables à lire pour afficher une fiche, et jamais une moitié de fiche sans l'autre.

**7. Les listes de codes ont toutes la même forme, une table chacune.**
Un code, un libellé, ses formes pour les courriers, actif ou non. *Écarté* : une seule grande table pour toutes les listes (la base laisserait mettre une nationalité à la place d'une forme juridique), et
la reprise de leurs 24 à 108 colonnes, presque toutes inutilisées. Les listes d'états connues du programme deviennent une simple règle sur la colonne.

**8. Ce qu'on supprime va dans une seule table des suppressions.**
La ligne entière, qui l'a retirée et quand. *Écarté* : une case « supprimé » dans chaque table. *Pourquoi* : il suffit qu'un écran oublie la case pour qu'une ligne supprimée réapparaisse. *Ce que ça
coûte* : chercher dans les suppressions est moins commode ; il y en a peu (environ 16 000).

**9. Les deux générations d'éditions deviennent une seule.**
RIG v2 écrit encore les courriers dans deux systèmes à la fois (6,6 et 4,3 millions de lignes). *Écarté* : garder les deux côte à côte. *Pourquoi* : c'est un document pour un destinataire dans les deux cas.
*C'est la réunion la plus risquée* : les deux tables n'ont que 8 colonnes de même nom, le rapprochement se fait sur le sens. Le lot 8 commence par écrire cette correspondance, colonne par colonne, et la fait relire.

**10. 239 tables ne sont pas importées.**
Le moteur des écrans V2, les requêtes écrites pour les tables V2, les échanges arrêtés depuis des années, les journaux signés par le logiciel V2. *Écarté* : tout importer « au cas où ». *Pourquoi* : la base V2 du
greffe est gardée en lecture seule, rien n'est perdu ; importer ce que personne ne lit, c'est entretenir l'ancienne organisation. *À savoir* : le journal d'audit de la facturation et les
affaires de l'ancien système VAX se consultent là-bas, tant qu'aucun écran V3 ne les montre.
