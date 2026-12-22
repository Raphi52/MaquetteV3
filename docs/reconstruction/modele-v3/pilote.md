# Domaine pilote : les référentiels

Lot 4 du plan-ed72ac5b (21/12/2026). Premier domaine de `inventaire.md` passé au modèle neuf de `regles.md`, de bout en
bout : migration, règles d'import et de contrôle, lecteurs et écrivains du code, bancs. Ce document dit ce qui a été fait,
ce qui a été mesuré, et la **méthode** que les domaines suivants (lots 5 à 9) reprennent.

**Ces tables ont été refondues au lot 16 : `rattrapage.md` prime sur les § 1 et 2 ci-dessous.**

## 1. Ce qui est en place

| Pièce | Fichier |
|---|---|
| Migration : 40 tables `ref.*` | `Base/migrations/REF-001_referentiels.sql` (après `IMP-001_journal-import`) |
| Règles d'import et de contrôle | `Serveur/Import/ReglesReferentiels.cs` (`IReglesImport`, domaine `ref`) |
| Correspondance V2 → V3, pour le code | `Referentiels` (même fichier) : `DeV2`, `DeV3`, `ColonneV3`, `ColonnesSousNomsV2`, `TableCommuneV2`, `AvecTablesCommunes` |
| Garde d'écriture des écrans | `EcrivainEcran.SchemasEcrits` = `v2`, `rec`, `commun`, `ref` |
| Plafond | `tests/LecturesV2Check/Program.cs` : `["référentiels"] = 0` (était 206) ; lectures dynamiques 37 → 35 |

Plus aucune table `v2.` du domaine n'est lue ni écrite dans `Serveur`, `Pont` et `Metier` (hors `Serveur/Recopie` et
`Outils`) : ≈ 80 fichiers de `Serveur/Socle` réécrits.

### Les 40 tables

Clé métier unique `Code` (sauf mention), `IdV2` = la clé V2 (index unique filtré `UX_<Table>_IdV2`).

| V2 | V3 | lignes RIG_DEV | Clés étrangères |
|---|---|---:|---|
| CIVILITE | ref.Civilite | 6 | |
| CODE_GREFFE | ref.Greffe | 275 | TypeGreffe → TypeGreffe |
| FORME_JURIDIQUE_UTI | ref.FormeJuridique | 510 | |
| TYPE_VOIE | ref.TypeVoie | 183 | |
| PAYS | ref.Pays | 212 | |
| NATIONALITE | ref.Nationalite | 209 | |
| CATEGORIE_JURIDIQUE | ref.CategorieJuridique | 35 | |
| TYPE_ADRESSE | ref.TypeAdresse | 31 | |
| MONNAIE | ref.Monnaie | 180 | |
| CALENDRIER | ref.Calendrier | 3 | |
| CODE_NAF | ref.CodeNaf | 1 479 | |
| DEPARTEMENT | ref.Departement | 107 | |
| TYPE_GREFFE | ref.TypeGreffe | 6 | |
| STATUT | ref.Statut | 20 | |
| QUALIF_PROFESSION | ref.QualificationProfession | 29 | |
| COMMUNE | ref.Commune (sans clé métier ; IdV2 int) | 39 817 | Departement → Departement |
| INFO_GREFFE | ref.InformationGreffe (clé CodeGreffe) | 1 | CodeGreffe → Greffe |
| GREFFIER_ASSERMENTE | ref.GreffierAssermente (IdV2 int) | 22 | Civilite → Civilite |
| DATE_TRAVAIL | ref.DateTravail | 12 | |
| ANCIEN_CODE_GREFFE | ref.AncienCodeGreffe (clé AncienCode) | 118 | NouveauCode → Greffe |
| ENTITE | ref.Entite | 124 | |
| PARAMETRE_UTILISATEUR | ref.ParametreUtilisateur (IdV2 int) | 200 | |
| MENU_ONGLET | ref.MenuOnglet | 6 | |
| MENU_SOUSMENU | ref.MenuSousMenu | 60 | |
| MENU_ONGLET_SOUSMENU | ref.MenuOngletSousMenu (IdV2 int) | 56 | CodeOnglet → MenuOnglet, CodeSousMenu → MenuSousMenu |
| MENU_SOUSMENU_PROCESSUS | ref.MenuSousMenuProcessus (IdV2 int) | 200 | CodeSousMenu → MenuSousMenu |
| CODE_APE | ref.CodeApe | 592 | |
| CODE_SITUATION | ref.CodeSituation | 6 | |
| ETAT_INFO | ref.EtatInformation | 9 | |
| INSEE_TRANCHE_EFFECTIF | ref.TrancheEffectifInsee | 14 | |
| LOCALISATION | ref.Localisation | 10 | |
| PARAM_REFERENCE | ref.ParametreReference | 206 | |
| PARTENAIRE | ref.Partenaire | 240 | |
| PIECE_IDENTITE | ref.PieceIdentite | 5 | |
| SENS_DATE_ENTOURAGE | ref.SensDateEntourage | 6 | |
| STATUT_LOCAL | ref.StatutLocal | 6 | |
| TITRE_SIEGEANT | ref.TitreSiegeant | 2 | |
| TYPE_COMPLEMENT_VOIE | ref.TypeComplementVoie | 26 | |
| TYPE_LIAISON_2EMEADR | ref.TypeLiaisonSecondeAdresse | 3 | |
| TYPE_MOT | ref.TypeMot | 10 | |

Choix de types (règles de `regles.md`) : `varchar` → `nvarchar` de même longueur ; `datetime` → `datetime2(3)` ;
`real` → `decimal(9,4)` (`Greffe.TauxTva`) ; `float` → `decimal(38,12)` (`InformationGreffe.NiveauRompu`) ;
`varchar(8000)` → `nvarchar(max)` + `CHECK (DATALENGTH(...) <= 16000)` ; drapeaux en `bit NOT NULL` avec défaut ;
`Etat` en `nvarchar(1)` + `CHECK (Etat LIKE N'[0-9A-Z]')`. `NOT NULL` seulement là où RIG_DEV n'a aucun NULL et
où la V2 l'exige (clé métier, drapeaux, `CreeLe`, `ParametreUtilisateur.Nom`, `DateTravail.DateTravail`).

### Les 42 autres tables du domaine de l'inventaire

| Sort | Tables |
|---|---|
| Déjà dans `soc` (comptes, droits, réglages) | UTILISATEUR, UTILISATEUR_A_POUR_ROLE, UTILISATEUR_ROLE, HABILIT_ROLE_USER, HABILIT_ROLE_USER_PROCESSUS, HABILIT_UTILISATEUR_ROLE_USER, COMPOSER_HABILITATION, EXPRESSO_DROITS, EXPRESSO_MENU, PROCESSUS_ET_FONCTIONALITE, SERVICE ; PARAMETRAGE → `soc.Reglage` ; GREFFE_PARAMETRE → `soc.ParametreGreffe` |
| Déjà dans `num` (NUM-005) | NUMERO_METIER, NUMERO_METIER_SAVE_CDU, NUMERO_CHRONO_MANQUANT, GREFFE_NUMERO_LIAISON |
| Déjà dans `rec` | ADRESSE_BASE → `rec.Adresse` (REC-012) ; CORRESP_GAGI_RIG, CORRESP_MIGRATION_RIG, CORRESP_ORACLE_RIG, MIGRATION_CHAMP, MIGRATION_ID, MIGRATION_REFERENCE, MIGRATION_TABLE → `rec.AncienNumero` (REC-009), vides dans RIG_DEV |
| **Aucun lecteur dans la V3, laissées en `v2`** — décision à prendre (§ 5) | AIDE_TABLE_RIG, ALERTE_UTILISATEUR, CODE_POSTAL (60 371 lignes), DIRECTION, EQUIV_NAF, EXPRESSO_ONGLET, GLOSSAIRE, INSEE_CAT_JUR, INSEE_COORDONNEES, JOUR_NON_TRAVAILLE, NUMERO_EVENEMENT, PARAMETRAGE_LISTE, PARAMETRAGE_PROCESSUS, PARAMETRAGE_XML, PRENOMS (8 221), SOUS_ADRESSE_X (32 885), SOUS_RUBRIQUE_NAF |

## 2. Mesures

| Mesure | Résultat |
|---|---|
| Migration REF-001 sur la base de dev partagée (`rigv3_rep_RIGDEV_v3_20261201_195429`) | jouée en 204 ms, code 0 |
| Import `RigV3.Import --domaines ref` (copie V2 `rigv3_rep_RIGDEV_20261201_195429`) | imp.Import n° 2 : 40 tables, 45 036 lignes lues = écrites, 0 rejet, 48 contrôles, **0 écart**, **5,5 s** (dont Commune 1,6 s), code 0 |
| Contrôle seul (`--controle-seul`) | imp.Import n° 3 : 48 contrôles, 0 écart, 2,0 s, code 0 |
| Essais sur bases jetables avant de toucher la base partagée | 8 essais ; les 3 premiers ont trouvé les écarts du § 3 |
| `ModeleV3Check` (clés étrangères fiables et indexées, noms, types) | vert |
| `LecturesV2Check` | référentiels : 0 lecture, 0 fichier |

Les 48 contrôles : le nombre de lignes des 40 tables et les 8 liens (chaque clé étrangère retrouve le parent qu'avait
la ligne V2). Aucune somme : le domaine n'a pas de montant.

Les autres postes n'ont rien à faire : `donnees-dev.ps1` (`Outils/Repetition/DonneesDev.cs`, étape 6) importe les
domaines déclarés que leur base V3 n'a pas encore reçus.

## 3. Écarts trouvés et corrigés

**Dans les données (trouvés par l'import, sur base jetable, avant la base partagée) :**

1. `STATUT.R_STATUT_PRESIDENT_OU_VICE` lu comme du texte au premier jet : c'est un `bit` en V2. Corrigé dans la carte.
2. `TYPE_GREFFE` : le libellé du TPI fait 54 caractères pour 50 annoncés → `LibelleEcran` et `EditionDeveloppee` en
   `nvarchar(100)`.
3. La commune 40007 renvoie au greffe 7862, absent de CODE_GREFFE : pas de clé étrangère `Commune.CodeGreffe` (la
   donnée V2 est gardée telle quelle, le lien n'est pas contrôlé).
4. INFO_GREFFE portait des secrets (`USER_SQL`, `PWD_SQL`, `ADMIN_GREFFE`, `PWD_GREFFE`) et des noms de serveur et de
   base : **non repris**. `ValeursGreffe` ne les cherche plus.

**Trouvé après coup, par le contrôle des valeurs (lot 15, 22/12/2026 ; le contrôle d'origine disait 0 écart) :**
`INFO_GREFFE.CERTIF_NF525` est un `bit` en V2 et un texte en V3 : la V3 portait `True` au lieu de `1`. Conversion déclarée dans
`ReglesReferentiels.cs`, puis colonne retirée au lot 16 (aucun code ne la lit). Les six colonnes
de connexion du point 4 sont maintenant déclarées écartées : pleines dans un vrai greffe, elles auraient arrêté l'import.

**Dans le code (trouvés par les bancs) :**

5. Les champs de fusion des modèles d'édition (`[R_CIVILITE_DEVELOPPE_EDIT]`, `[R_CIVILITE_POLITESSE_SIMPLE]`) avaient été
   renommés avec les colonnes : 19 échecs d'`EditionsCheck`. Ce sont des **contrats de données** (le modèle Word les
   nomme) : restaurés dans `FluxEditionsRcs`. Même règle pour les étiquettes `[ADRESSE_MAIL_…]` des courriels, les
   requêtes métier rangées (SQL en noms V2, `Referentiels.AvecTablesCommunes`) et les requêtes de surveillance.
6. Les lectures dynamiques par nom V2 (fiche du dossier, anomalies d'enrôlement, développés des modèles HTML) passent par
   `Referentiels.DeV2(...)` au lieu de deviner la table.
7. Des lecteurs se repliaient sur `v2.PARAMETRAGE` / `v2.NUMERO_METIER` quand `soc.Reglage` / `num.Compteur` ne répondait
   pas (un seul jeu de banc créait ces tables) : seule la table neuve reste.
8. **Des noms de colonne construits par morceaux** (`{prefixe}_VALEUR`, `"R_CODEGREFFE_" + col`) échappent à un renommage
   par nom complet. Quatre contrôles de saisie (nationalité des bénéficiaires, catégorie juridique de la PC, civilité, pays
   et nationalité des dirigeants de PC) : deux tombaient en erreur 500, deux **ne refusaient plus rien en silence** (« table
   sans la colonne : ne refuse rien »). Ils passent par `ListeDeCodes` (`Serveur/Socle/EcransGeneres/ListeDeCodes.cs`),
   qui prend les colonnes dans la correspondance de l'import. La fiche du greffe des éditions (`FluxEditionsRcs`) lisait
   `ref.Greffe` sous les anciens noms : la ville du RCS sortait vide (4 échecs d'`EditionsCheck`) ; elle lit maintenant la
   table sous ses noms V2 (`ColonnesSousNomsV2`).

**Dans les jeux d'essai des bancs :**

9. Des jeux créaient des tables V2 aux tailles inventées (`CODE_GREFFE.R_CODEGREFFE_TYPE_VOIE` en 4 au lieu de 3,
   `STATUT` en 10 au lieu de 3) : le modèle neuf, aux vraies tailles, les refuse. Valeurs ramenées aux tailles V2.
10. Des jeux inséraient un enfant sans son parent (commune sans département, information du greffe sans greffe, greffier
    sans civilité, ancien code sans greffe) : les clés étrangères les refusent. Parents ajoutés.
11. Le renommage automatique des jeux avait aussi touché le SQL de RIG v2 **rangé en donnée** (la requête de la surveillance
    SPERT, `NATURE_DILIGENCE_PARAM`) : rendu à ses noms V2, que `RechercheSurveillancesV2.EnNomsV3` sert par les tables neuves.
12. Les bancs des échanges (Bodacc, INPI, formalités INPI) recopiaient les anciennes tables de la copie de dev : ils
    recopient les tables `ref` (que `donnees-dev.ps1` a remplies).

## 4. Même écran, avant et après

Fiche du dossier ZEIT (2022B00004, greffe 3801), Kbis à jour, sur la copie de travail lancée par
`.\verifier-copie.ps1 -Compte arthur.lepley -Capture …`. Avant = code d'avant le lot (tables `v2`), après = code du lot
(tables `ref`). Les valeurs qui viennent des référentiels : en-tête du greffe (Greffe, TypeGreffe), « R.C.S. Grenoble »
(Greffe.Ville), forme juridique (FormeJuridique, libellé court dans l'en-tête et développé dans le Kbis), nationalité
(Nationalite), département de naissance. Le bloc du dirigeant est masqué (données de personne).

| Avant (tables `v2`) | Après (tables `ref`) |
|---|---|
| ![avant](pilote/avant-kbis.png) | ![après](pilote/apres-kbis.png) |

Mesuré :

- **Zone du Kbis : 0 pixel différent** entre les deux captures (1920 × 1080, comparaison pixel à pixel). Les seuls écarts
  (≈ 1 000 pixels) sont dans la barre du haut, autour du bouton « Conversations » (état de survol), hors données.
- Les réponses du serveur pour 4 dossiers (`/ecrans-main/3801/dossiers/{n}` et `/informations` : 2022B00004, 2022B00078,
  2026B00490, 2019B00100) sont **identiques octet pour octet** avant et après (8 réponses sur 8). Elles portent des
  valeurs des référentiels : « Sté par actions simplifiée », « Société par actions simplifiée (Société à associé unique) »,
  « Française ».


## 5. Méthode pour les domaines suivants

Réécrite au lot 15 (22/12/2026). Le pilote a renommé des tables V2 une pour une ; **à partir du lot 16, on refond** : le modèle
part de l'objet métier. `modele-cible.md` dit quelles tables et ce qu'est une ligne ; il prime sur les § 1 à 4 de ce document.

1. **Partir de la table neuve, pas de la table V2.** `modele-cible.tsv` donne, pour chaque table V2 du lot, son sort et ses
   tables d'arrivée ; `modele-cible.md` donne la clé métier, les liens et les statuts. Le DDL V2
   (`D:\RigApplication\Source\BaseDeDonnées\RigDatabase\dbo\Tables\<TABLE>.sql`) donne les types et les tailles. Compter les
   `NULL`, les orphelins et les codes hors liste dans la copie de RIG_DEV avant de poser `NOT NULL`, une clé étrangère ou un
   `CHECK`.
2. **Trier les colonnes.** Une colonne V2 sans lecteur ni valeur : on ne la reprend pas, sans rien écrire. Sans lecteur mais avec
   des valeurs : on tranche, et `ColonnesEcartees` porte la raison. Une colonne neuve que rien ne nomme est refusée
   (`regles.md` R14).
3. **La migration, à la main** (`regles.md` § 10) : `Id int IDENTITY(1,1)`, sauf une liste de codes (clé `Code`, sans `Id` ni
   `IdV2`) ; `TableV2` dès la première migration d'une table que plusieurs sources rempliront, même un lot plus tard ; une
   colonne prise dans une boucle de liens accepte `NULL`.
4. **Une règle par source** (`Serveur/Import/Regles<Domaine>.cs`) : la requête, et la carte à côté (`Origine`, `regles.md` § 14).
   - Une table V2 va dans plusieurs tables : une règle par table, avec son `Filtre`, ou `EstComplement` si elle prend d'autres
     colonnes des mêmes lignes.
   - Plusieurs tables V2 vont dans une : une règle par source, avec `TableV2`. Une seule garde son identifiant V2 dans `Id`.
   - Deux lignes V2 sont la même chose : `Reunions`. Une ligne ne se reprend pas : `Ecartees`. Chacune avec sa raison.
   - Une valeur change : `Conversion`. Sinon le contrôle en fait un écart, et il a raison.
   - `CarteTable` reste commode pour une table V2 reprise telle quelle ; elle ne sait dire ni une réunion ni un découpage.
5. **Essai sur base jetable jusqu'à 0 écart**, et seulement ensuite la base de dev partagée : une migration jouée ne se modifie
   plus. L'écart cite dix lignes et les deux valeurs : corriger la requête ou la carte, jamais le contrôle.
   ```
   RigV3.Import --v2 <copie de RIG_DEV> --v3 <base jetable> --domaines <d>      # importe, puis contrôle chaque valeur
   RigV3.Import --v2 <copie de RIG_DEV> --v3 <base> --controle-seul             # n'écrit rien, liste les écarts
   ```
6. **Lecteurs et écrivains** : la carte et la migration d'abord, puis `Outils/Reecriture` (lot 14 : `--tables T1,T2` à l'essai,
   `--ecrire` applique), puis à la main ce que son rapport liste. Ensuite chercher les noms V2 restés seuls (ils ne contiennent
   pas `v2.`), les noms construits par morceaux (`"R_<PREFIXE>_" + colonne`, `{prefixe}_VALEUR`) et les lectures par nom de
   table. Qualifier par l'alias quand deux tables neuves ont une colonne de même nom.
7. **Pendant la transition**, une table `v2` encore là vise une table neuve par `IdV2`, jamais par `Id` : une table qui réunit
   plusieurs sources n'y garde pas les identifiants V2 de toutes. Quand deux sources peuvent porter le même `IdV2`, joindre aussi
   sur `TableV2` ; quand une ligne V2 a été réunie, passer par `imp.Correspondance`.
8. **Une ligne neuve** d'un écran passe par `EcrivainEcran.InsererAsync`, qui lit le numéro donné par la base. Ajouter le schéma du
   domaine à ses **deux** listes, `SchemasEcrits` et l'expression `TableEcrite` : sans la seconde, l'insertion rend une erreur 500.
9. **Plus de noms V2 dans le SQL.** `ColonnesSousNomsV2` et `TableCommuneV2` servent encore les tables des lots 4 à 6 ; ils
   partent au lot 10, et une table refondue n'a plus un nom V2 par colonne à leur donner : le SQL rangé en base se réécrit. Les
   **contrats de données** gardent leur nom : champs de fusion des modèles Word, étiquettes de courriel (`AS [R_CIVILITE_…]` dans
   la requête qui les sert).
10. **Jeux d'essai** : retirer les `CREATE TABLE v2.<TABLE>` du domaine, poser les parents des clés étrangères, respecter les
    tailles V2. Une apostrophe dans un commentaire à l'intérieur d'un `sp_executesql N'…'` ferme la chaîne, et tout le jeu tombe.
    Un contrôle qui « ne refuse rien quand la colonne manque » devient muet sans erreur : le faire échouer exprès (une valeur
    inconnue) avant de le croire.
11. **Les gardes, avant de rendre le lot** : `ModeleV3Check` (types, clés, identifiants, colonnes mortes, table d'arrivée),
    `ImportCheck`, `LecturesV2Check` avec le plafond du domaine baissé. On ne relève jamais un plafond : une lecture légitime
    arrivée d'un autre plan s'inscrit nommément, avec son commit (`Inscrites`). Une exception s'inscrit avec sa raison ; périmée,
    elle est refusée.
12. **Garder les fins de ligne CRLF** des fichiers réécrits par script.

### Décisions laissées au chef

- Les 17 tables sans lecteur V3 (§ 1) : les importer par une `REF-00x` le jour où un écran en a besoin, ou les déclarer
  « non reprises ». Rien ne les lit aujourd'hui.
- Les requêtes des états FUSION_CRYSTAL déjà rangées en base (exécutées par `ApercuEtatV2`) nomment encore des tables V2 :
  domaine des éditions (lot 8).

## 6. Bancs

Passés le 21/12/2026 sur la copie de travail du lot (`.\tests.ps1 <Nom>`, code de sortie lu) :

| Banc | Résultat | Remarque |
|---|---|---|
| `compiler.ps1` | 0 | application, serveur, écrans React |
| ModeleV3Check | vert | clés étrangères fiables et indexées |
| ImportCheck | vert | |
| EcransGeneresBaseCheck | vert (235 s) | + garde d'écriture `ref.*` acceptée / `imp.*` refusée ; + civilité inconnue refusée dans un lot de dirigeants de PC (rouge défaut réinjecté, vert corrigé) |
| EcransMainBaseCheck | vert | |
| CommandesWebCheck | vert | |
| AnalyseDca (8 bancs) | verts | |
| EchangesCheck | vert | Bodacc, INPI, formalités INPI sur les tables `ref` |
| EditionsCheck | vert (1 168 s) | |
| ServeurCheck | vert | |
| LecturesV2Check | référentiels **0** ; rouge sur 2 autres domaines | éditions 365 > 364 (DEMANDE_EDITION, `ProductionV3.cs`) et documents 83 > 81 (GED_RIG, `PiecesNumerisees.cs`, `ProductionV3.cs`) : présents avant le lot (commit `58059fb3`), signalés au chef |
| SansV2Check | rouge, 1 échec sans lien | `Serveur/Import/JournalImport.cs`, `MoteurImport.cs`, `RapportImport.cs` (lot 3) absents de `dependances-v2.md` |
| SocleCourrielsCheck | rouge, 1 échec sans lien | le modèle RELFACT de RIG_DEV n'a pas d'expéditeur (`GestionCourriels.cs:86-87`, texte du modèle seul) |
| ParcoursCompletCheck | 165 / 193 verts | les 28 rouges ne viennent pas du lot : 27 identiques à un autre passage du jour ; PROC_SURVIP tombe sur `GDRG_DATE_FICHIER_PDF` (GED, commit `d00eac77`). Les 4 écrans dont les jeux ont changé : Acteurs, Rôles et cabinets, Réquisitions verts ; « Ouvrir un dossier » rouge par construction |
