# Les règles du modèle neuf de la base V3

Lot 2 du plan « RIG V3 : modèle de données neuf, import à sens unique, plus rien de la V2 » (`plan-ed72ac5b`, fil chef
`conv-3033`), 21/12/2026. Décision de départ (utilisateur, 21/12/2026) : un modèle neuf par domaine, rempli par un import à
sens unique de chaque base V2, greffe par greffe ; plus de recopie, plus de bêta V2+V3, plus de retour vers la V2.

Ces règles valent pour **toute table neuve** (schémas du modèle neuf, § 7) et pour les schémas déjà construits `soc`, `num`,
`edi`, `commun`, mis aux règles par ce lot (§ 12). Les schémas `v2` (copie telle quelle des tables V2) et `rec` (recopie)
n'y sont pas soumis : ils disparaissent domaine par domaine, puis au lot 10.

| Règle | Tenue par |
|---|---|
| R1 — types : `nvarchar`, `datetime2`/`date`, `decimal`, `bit` ; jamais `varchar`, `char`, `text`, `ntext`, `datetime`, `smalldatetime`, `money`, `smallmoney`, `float`, `real`, `image` | banc `tests/ModeleV3Check` |
| R2 — une clé primaire sur chaque table | banc `tests/ModeleV3Check` |
| R3 — clés étrangères fiables (ni `NOCHECK`, ni désactivées) | banc `tests/ModeleV3Check` |
| R4 — chaque clé étrangère a son index | banc `tests/ModeleV3Check` |
| R5 — des clés étrangères partout où une colonne désigne une ligne d'une autre table | relecture (un banc ne devine pas qu'`IdDossier` vise `rcs.Dossier`) |
| R6 — statuts bornés par `CHECK` (ou par une table de référence) | relecture |
| R7 — nommage français, PascalCase, singulier ; contraintes nommées | relecture ; noms inventés par SQL Server refusés par `tests/ServeurCheck` |
| R8 — un schéma SQL par domaine | `Base/Migrateur.cs` (le schéma est le préfixe de la migration) |
| R9 — colonne `IdV2` sur chaque table importée | relecture ; contrôle de l'import (lot 3) |
| R10 — numéros légaux inchangés | contrôle de l'import (lot 3) |
| R11 — migrations écrites à la main, jamais modifiées une fois jouées | `Base/Migrateur.cs` (empreinte SHA-256 au journal `rigv3.Migration`) |
| R12 — documents dans la base | relecture (§ 11) |

## 1. Types (R1)

### Texte : `nvarchar(n)`

- `nvarchar(n)` pour tout texte ; `nvarchar(max)` seulement pour un texte libre sans borne (corps de courriel, message
  d'erreur, XML) ; `nchar(n)` toléré pour un code de longueur réellement fixe (empreinte hexadécimale de 64 caractères).
- **Raison.** La V2 est en `varchar` sur la page de codes 1252 : un caractère hors de cette page est altéré à l'écriture,
  sans erreur. Mesuré le 21/12/2026 sur le SQL Server du poste (classement `SQL_Latin1_General_CP1_CI_AS`, celui de
  RIG_DEV) : `CAST(N'Ștefan Łukasz é €' AS varchar(40))` rend `?tefan Lukasz é €`. `nvarchar` garde tout Unicode. Et .NET
  envoie une chaîne en `nvarchar` : comparée à une colonne `varchar`, c'est la colonne qui est convertie (le type
  `nvarchar` passe avant `varchar`, [Data type precedence](https://learn.microsoft.com/en-us/sql/t-sql/data-types/data-type-precedence-transact-sql)).
  Mesuré le même jour, 50 000 lignes, colonne `varchar(20)` indexée : un paramètre `nvarchar` donne un « Index Scan »
  (avertissement `ConvertIssue="Seek Plan"`), un paramètre `varchar` un « Index Seek ». C'est pourquoi le code devait
  jusqu'ici typer ses paramètres `SqlDbType.VarChar` (commentaire de `Serveur/Socle/EcransGeneres/TitreExecutoireV2.cs`).
- **Exemple.** `Nom nvarchar(120) NOT NULL`, paramètre `new SqlParameter("@nom", SqlDbType.NVarChar, 120)`.
- Un `varchar(n)` de plus de 4 000 caractères devient `nvarchar(max)` ; sa borne d'origine reste tenue par un `CHECK`
  (`CK_ListeDiffusion_Adresses CHECK (DATALENGTH([Adresses]) <= 14000)`, 7 000 caractères).
- **Piège mesuré.** `DATALENGTH` compte des **octets** : deux par caractère en `nvarchar`. Les procédures `num.Restituer`,
  `num.DeclarerManquant`, `num.Reprendre` et `num.ReleverHeritage` mesuraient la longueur du code greffe par
  `DATALENGTH(CodeGreffe)` : passée en `nvarchar`, elle aurait doublé et plus aucun numéro ne se serait relu. `NUM-900`
  les refait avec `DATALENGTH(...) / 2`. Pour une longueur en caractères qui garde les blancs de fin, c'est la bonne forme.
- **Piège mesuré.** Une comparaison **octet par octet** (`CAST(... AS varbinary)`) entre un texte V2 (`varchar`, un octet
  par caractère) et un texte V3 (`nvarchar`, deux octets) diffère toujours. `num.Reprendre` rapprochait ainsi les
  compteurs : `SoclePassageCheck` a vu 25 242 écarts entre des valeurs identiques à l'œil. `NUM-900` passe les deux côtés
  en `nvarchar` avant `varbinary`. Toute comparaison binaire entre une source V2 et le modèle neuf fait de même.

### Dates : `date`, `datetime2(3)`, `datetime2(0)`

- `date` pour un jour sans heure (date d'immatriculation, d'audience) ; `datetime2(3)` pour un instant à la milliseconde
  (horodatage d'un geste, d'un envoi) ; `datetime2(0)` pour un instant à la seconde.
- **Raison.** Microsoft : « Avoid using **datetime** for new work. Instead, use the **time**, **date**, **datetime2**, and
  **datetimeoffset** data types » ([datetime](https://learn.microsoft.com/en-us/sql/t-sql/data-types/datetime-transact-sql)).
  `datetime` arrondit au 1/300 s (« Rounded to increments of .000, .003, or .007 seconds ») et ne descend pas sous 1753 :
  l'écran des courriels a rendu une erreur 500 sur une année saisie « 0202 » (`SqlDateTime overflow`, 01/12/2026,
  `Serveur/Socle/Courriels/TracesCourriels.cs`). `date` tient en 3 octets.
- **Exemple.** `DateImmatriculation date NOT NULL`, `CreeLe datetime2(3) NOT NULL CONSTRAINT DF_Flux_CreeLe DEFAULT SYSDATETIME()`,
  paramètre `SqlDbType.Date` ou `SqlDbType.DateTime2`.
- **Pourquoi `datetime2(3)` pour un `datetime` converti, et pas `(7)`.** Mesuré le 21/12/2026 : .NET lit le `datetime`
  `00:00:00.003` comme `.0030000` ; converti en `datetime2(3)` il reste `.0030000`, en `datetime2(7)` il devient `.0033333`
  et la valeur lue changerait. Les comparaisons de la reprise commune (`Serveur/Recopie/RepriseCommune.cs`) restent donc
  exactes.
- **Piège mesuré.** Un paramètre `datetime` (ce que fait `AddWithValue` avec un `DateTime`) comparé par `=` à une colonne
  `datetime2(3)` où il a lui-même été inscrit ne la retrouve pas (0 ligne, mesuré le 21/12/2026) : il est lu au 1/300 s.
  Comparer à la précision de la colonne : `DatePiece = CONVERT(datetime2(3), @date)` rend la ligne
  (`Serveur/Socle/Echanges/LrarPreuves.cs`), ou typer le paramètre `SqlDbType.DateTime2`.
- **Piège mesuré (transition).** Un même instant écrit dans une colonne `datetime2` et dans une colonne encore en `v2`
  (`datetime`) doit l'être à la même précision, sinon les deux ne se relisent plus égaux : la date de génération d'un
  fichier Banque de France va dans `edi.FluxSortant.FichierLe` et dans `v2.EDI_BDF_RCS.DBDRC_DATE_ENVOI` ; typée
  `DateTime2` d'un côté, `EchangesCheck` (« V3 = V2 sur les mêmes données ») a vu 4 avis dont la date n'était plus celle de
  leur fichier. `FluxSortants.FinirFichierAsync` garde donc un paramètre `datetime` jusqu'au départ de ces avis (lot 8).

### Montants : `decimal(19,4)`

- `decimal(19,4)` pour tout montant ; un taux ou une quantité non monétaire : `decimal(p,s)` choisi pour la grandeur
  (taux de TVA `decimal(5,2)`).
- **Raison.** Microsoft, sur `float` et `real` : « Floating point data is approximate; therefore, not all values in the data
  type range can be represented exactly », et : ne pas les utiliser « when exact numeric behavior is required. Examples
  that require precise numeric values are financial or business data, operations involving rounding, or equality checks »
  ([float and real](https://learn.microsoft.com/en-us/sql/t-sql/data-types/float-and-real-transact-sql)). `money` ramène
  chaque résultat intermédiaire à 4 décimales : mesuré le 21/12/2026, `CAST(1 AS money) / 3 * 3` rend `0.9999` là où
  `decimal(19,4)` rend `1.000000`.
- **Exemple.** `MontantHt decimal(19,4) NOT NULL`, paramètre `new SqlParameter("@ht", SqlDbType.Decimal) { Precision = 19, Scale = 4 }`.
- Un `float` V2 sans usage connu devient `decimal(38,12)` (`commun.RIG_PARAMETRE.PARAM_VALEUR_FLOAT`, aucune valeur dans la
  copie de dev) ; une comparaison V2 ↔ V3 se fait à l'échelle de la colonne V3 (`RepriseCommune.Egales`).

### Booléens : `bit`

- `bit NOT NULL` avec un défaut nommé ; jamais `'O'`/`'N'`, `char(1)` ni un entier 0/1.
- **Raison.** La V2 écrit ses « oui/non » en texte et ne les lit pas tous pareil : dans PARAMETRAGE, 33 réglages sur 966
  sont écrits autrement que 0/1 (« OUI », « Vrai ») et lus selon trois règles différentes (note du Brain « RIG V2 — lecture
  des réglages oui/non de PARAMETRAGE : trois règles différentes », relevé du 20/11/2026). `bit` n'a qu'une lecture.
- **Exemple.** `EstRadie bit NOT NULL CONSTRAINT DF_Dossier_EstRadie DEFAULT 0`.
- **Limite.** Une valeur V2 dont la lecture dépend de la fonction qui la lit (les réglages de PARAMETRAGE, repris dans
  `soc.Reglage`) garde son texte d'origine et sa règle de lecture : l'import ne la normalise pas en `bit`.

### Binaire et identifiants

- `varbinary(max)` pour un contenu binaire (jamais `image`) ; `binary(32)` pour une empreinte SHA-256.
- `int IDENTITY(1,1)` pour une clé de substitution ; `bigint` pour un journal à fort volume.

## 2. Une clé primaire sur chaque table (R2)

- **Raison.** 100 des 827 tables V2 recopiées n'en ont pas : rien n'y empêche deux lignes identiques, et l'import ne peut
  pas comparer la V2 et la V3 ligne à ligne (lot 3). Une clé primaire est aussi ce qui permet de corriger une ligne sans
  toucher sa jumelle.
- **Exemple.** `Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Dossier PRIMARY KEY`, la clé métier à côté :
  `CONSTRAINT UQ_Dossier_NumeroGestion UNIQUE (NumeroGestion)`.

## 3. Des clés étrangères partout, et fiables (R3, R5)

- Toute colonne qui désigne une ligne d'une autre table porte une clé étrangère, posée `WITH CHECK` (le défaut), jamais
  `WITH NOCHECK` ni désactivée par `NOCHECK CONSTRAINT`.
- **Raison.** La V2 n'a **aucune** clé étrangère dans ses tables recopiées : une demande peut viser un dossier supprimé, et
  personne ne le voit avant l'écran qui plante. Une clé posée `WITH NOCHECK` n'a pas vérifié les lignes en place : SQL
  Server la marque non fiable (`is_not_trusted = 1`) et ne s'en sert plus pour simplifier les requêtes.
- **Exemple.** `IdDossier int NOT NULL CONSTRAINT FK_Acte_Dossier REFERENCES rcs.Dossier (Id)`.

## 4. Chaque clé étrangère a son index (R4)

- Un index dont les **premières** colonnes de clé sont celles de la clé étrangère (dans n'importe quel ordre). Une clé
  primaire ou un index unique qui commence par elles compte ; un index où elles n'arrivent qu'en deuxième position, ou
  désactivé, ne compte pas.
- **Raison.** Supprimer ou modifier la clé d'un parent fait chercher ses enfants : sans index, c'est une lecture complète de
  la table enfant, sous verrou. Les jointures parent → enfants, les plus fréquentes des écrans, en ont besoin aussi.
- **Exemple.** `CREATE INDEX IX_Acte_IdDossier ON rcs.Acte (IdDossier);`
- Ce lot en a ajouté 19 (`SOC-900`, `EDI-900`) : `edi.BodaccEnvoi(IdFichier)`, `edi.FluxEntrant(IdFichier)`,
  `soc.ArchiveFiscale(IdCle)`, `soc.ArchiveFiscale(IdEvenement)`, `soc.Compte(IdService)`, `soc.CompteFonction(Fonction)`,
  `soc.CompteRole(Role)`, `soc.DuplicataSigne(IdCle)`, `soc.EncaissementSigne(IdCle)`, `soc.EvenementTechnique(Code)`,
  `soc.EvenementTechnique(IdCle)`, `soc.FactureSignee(IdCle)`, `soc.GrandTotalEncaissements(IdCle)`,
  `soc.GrandTotalFactures(IdCle)`, `soc.Journal(Famille)`, `soc.ModeleMessageListe(IdListe)`,
  `soc.ModeleMessageListe(TypeModele)`, `soc.ModificationDossier(Auteur)`, `soc.RoleFonction(Fonction)`.

## 5. Statuts bornés (R6)

- Une liste de valeurs fixée par le code : `CHECK (Etat IN (...))`. Une liste que le greffe tient lui-même (natures
  d'actes, formes juridiques) : une table de référence du schéma `ref` et une clé étrangère.
- **Raison.** En V2, un état est un texte libre (`'EN_COURS'`, `'O'`, `'1'`…) : une faute de frappe crée un état que
  personne ne traite. Le `CHECK` refuse la valeur à l'écriture, au lieu de la découvrir à la relecture.
- **Exemple.** `Etat nvarchar(10) NOT NULL CONSTRAINT CK_AnalyseDepot_Etat CHECK (Etat IN (N'EnCours', N'Finie', N'Impossible'))`.

## 6. Nommage (R7)

- Français, **sans accents**, PascalCase, **au singulier**, sans préfixe de table : `rcs.Dossier` et non `DOSSIER_RCS`,
  `DateImmatriculation` et non `DSRCS_DATE_IMMAT`. Une clé étrangère s'appelle `Id` + la table visée (`IdDossier`) ; un
  booléen commence par `Est` ou `A` (`EstRadie`, `ABodacc`). Pas de mot réservé de SQL Server comme nom (`Procedure`,
  `User`, `Order`) : `pcol.ProcedureCollective`.
- Chaque contrainte porte un nom choisi : `PK_<Table>`, `FK_<Table>_<Visée>`, `UQ_<Table>_<Colonnes>`, `CK_<Table>_<Sujet>`,
  `DF_<Table>_<Colonne>`, `IX_<Table>_<Colonnes>`, `UX_<Table>_<Sujet>` (index unique filtré).
- **Raison.** Un nom laissé à SQL Server (`PK__BodaccAn__013960F1DB4E5BA8`) change d'une base de greffe à l'autre : une
  migration qui doit le modifier ne le retrouve plus (`SOC-008_noms-contraintes`). Le singulier et le français : c'est la
  langue du métier et du carnet ; un nom de table désigne ce qu'est **une** ligne.
- **Exemple.** `CREATE TABLE rcs.Dossier (Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_Dossier PRIMARY KEY, ...)`.
- Exception connue : `commun` garde les noms de COMMUN_RIG (`commun.NEWS_RIG`) jusqu'à la reprise de son domaine.

## 7. Un schéma SQL par domaine (R8)

`Base/Migrateur.cs` crée le schéma d'une migration d'après son préfixe en minuscules (`REF-001_…` → `ref`) : un nom de
schéma fait donc **2 à 5 lettres**. Les noms du modèle neuf, fixés ici :

| Domaine | Schéma | Ce qu'il porte | Lot |
|---|---|---|---|
| Référentiels | `ref` | codes et listes tenus par le greffe : formes juridiques, natures d'actes, juridictions, activités, tarifs de référence | 4 (pilote) |
| Dossiers RCS | `rcs` | personnes, dossiers, établissements, inscriptions, actes déposés, mentions | 5 |
| Procédures collectives et audiences | `pcol` | procédures, jugements, mandataires, audiences, rôles | 6 |
| Facturation | `fac` | factures, lignes, encaissements, clients, comptes | 7 |
| Éditions et échanges | `edi` | éditions à produire, flux EDI (Infogreffe, INPI, BODACC, Banque de France), LRAR — le schéma existe déjà pour les échanges | 8 |
| Documents | `doc` | pièces et PDF des dossiers (§ 11) | 9 |

Schémas déjà là et qui restent : `soc` (socle : comptes, droits, réglages, journal, supervision, certification), `num`
(numérotation), `commun` (base commune, recopie de COMMUN_RIG), `rigv3` (journal des migrations, hors règles). Schémas
qui partent : `v2` (domaine par domaine, lots 4 à 9) et `rec` (lot 10).

## 8. La colonne `IdV2` (R9)

- Chaque table remplie par l'import porte `IdV2` : l'identifiant de la ligne V2 d'où elle vient. Type : celui de la clé V2
  quand elle est un seul entier (`int`, `bigint`) ; sinon `nvarchar(n)`, les valeurs de la clé V2 dans son ordre, séparées
  par `|`. `NULL` pour une ligne créée en V3 après la bascule. Un index unique filtré la tient.
- Une table V3 qui réunit plusieurs tables V2 ajoute `TableV2 nvarchar(128)` : `IdV2` n'est unique qu'avec elle.
- **Raison.** L'import est rejouable et contrôlable (lot 3 : chaque ligne V3 retrouve sa ligne V2) ; il traduit les liens
  V2 en clés étrangères V3 par `IdV2` ; après la bascule, un écart signalé se remonte jusqu'à la ligne V2 d'origine.
- **Exemple.** `IdV2 int NULL` (depuis `DOSSIER_RCS.DSRCS_ID_DSRCS`) et
  `CREATE UNIQUE INDEX UX_Dossier_IdV2 ON rcs.Dossier (IdV2) WHERE IdV2 IS NOT NULL;`

## 9. Numéros légaux inchangés (R10)

- Numéro RCS, numéro de gestion, numéros de facture, d'acte, de dépôt, de dossier de procédure : recopiés **tels quels**
  (`nvarchar`, ni espace retiré ni zéro ajouté), jamais recalculés. Les compteurs reprennent à la dernière valeur donnée
  par la V2 (`num.Reprendre`, NUM-005) : la suite continue sans trou ni doublon.
- **Raison.** Ces numéros sont publiés (Kbis, BODACC, INPI, factures) : un numéro qui change est une erreur juridique, et
  un numéro redonné en fait deux pour la même chose.
- **Exemple.** `NumeroGestion nvarchar(10) NOT NULL` qui garde `2001B00123` ; `UQ_Dossier_NumeroGestion` le rend unique.

## 10. Migrations à la main (R11)

Recette 1 de `docs/reconstruction/architecture.md` (« Ajouter une table ») : un fichier par story dans `Base/migrations`,
l'ordre par l'en-tête `-- apres:`, une migration jouée ne se modifie jamais (son empreinte est au journal ; on en écrit
une nouvelle). Toute migration neuve passe `.\tests.ps1 ModeleV3Check`.

## 11. La place des documents : dans la base (R12)

**Mesure** (21/12/2026, copie de dev du poste `rigv3_rep_RIGDEV_v3_20261201_195429`, faite de RIG_DEV le 01/12/2026 par
`donnees-dev.ps1`, SQL Server du poste) :

| | |
|---|---|
| `v2.GED_RIG` | 8 126 lignes, 604 Mo (`sp_spaceused` : 619 000 Ko de données), 36 % de la base (1 677 Mo) |
| lignes avec un fichier (`GDRG_FICHIER`, `image`) | 3 713, 582 Mo ; `GDRG_FICHIER_PDF` et `GDRG_FICHIER_PS` vides |
| le plus gros fichier | 510 Mo (un `.doc`) |
| les 8 125 autres lignes | 72 Mo en tout : médiane 0 (pas de fichier), 90 % sous 24 Ko ; moyenne par fichier ≈ 20 Ko |
| par extension | `.doc` 3 244 lignes / 529 Mo, `.xml` 2 184 / 2 Mo, `.html` 888 / 22 Mo, `.docx` 866 / 12 Mo, `.pdf` 759 / 11 Mo, `.zip` 146 / 4 Mo |

La demande citait « 604 Mo pour 24 378 lignes » : le volume est le même, le nombre de lignes mesuré ici est 8 126 (les
autres copies du poste : 7 620 et 4 061 lignes). Le vrai volume d'un greffe se mesure au lot 11.

**Ce que dit Microsoft** ([FILESTREAM](https://learn.microsoft.com/en-us/sql/relational-databases/blob/filestream-sql-server)) :

- « you should consider using FILESTREAM » si « Objects that are being stored are, on average, larger than 1 MB », et :
  « For smaller objects, storing varbinary(max) BLOBs in the database often provides better streaming performance. »
- « you can use all backup and recovery models with FILESTREAM data, and the FILESTREAM data is backed up with the
  structured data in the database. »
- FILESTREAM s'applique à « SQL Server on Windows » ; il figure parmi les fonctions **non disponibles** de SQL Server sur
  Linux (« FileTable, FILESTREAM », [SQL Server 2022 on Linux, Unsupported features and services](https://learn.microsoft.com/en-us/sql/linux/sql-server-linux-editions-and-components-2022)),
  donc sur le SQL Server Docker des bancs et des copies de dev.

**Décision : les documents restent dans la base**, en `varbinary(max)`, dans le schéma `doc`, le contenu dans une table à
part de ses métadonnées (`doc.Document` : dossier, nature, nom, date, taille, empreinte `binary(32)` ; `doc.ContenuDocument` :
`IdDocument` clé primaire et étrangère, `Contenu varbinary(max)`) — une liste de pièces ne lit jamais les octets.

- La moyenne mesurée est de ≈ 157 Ko par fichier (582 Mo pour 3 713 fichiers), ≈ 20 Ko sans le seul fichier de 510 Mo :
  six à cinquante fois sous le seuil de 1 Mo où Microsoft conseille FILESTREAM. Le plus gros (510 Mo) reste sous la
  limite de 2 Go d'un `varbinary(max)`.
- Dans la base, un document est **dans la même sauvegarde et la même transaction** que son dossier : une restauration ne
  rend jamais un acte sans son fichier, ni un fichier sans son acte. Des fichiers posés à côté, sans FILESTREAM, sortent
  de la sauvegarde SQL et de la transaction : il faudrait une seconde sauvegarde, synchronisée à la main.
- FILESTREAM rendrait impossibles les bancs et les copies de dev (SQL Server Linux).
- À revoir seulement si la mesure du lot 11 sur un vrai greffe donne une moyenne au-dessus de 1 Mo par fichier.

## 12. Ce que ce lot a mis aux règles

Mesuré sur une base où toutes les migrations sont jouées (21/12/2026) : 404 colonnes de type interdit et 19 clés
étrangères sans index dans `soc`, `num`, `edi`, `commun` ; aucune table sans clé primaire, aucune clé non fiable.

| Migration | Schéma | Colonnes changées | Autre |
|---|---|---|---|
| `SOC-900_regles-modele` | `soc` | 212 (193 `varchar`, 11 `char`, 8 `datetime`), 51 tables | 17 index de clés étrangères ; `DF_TraceEnvoi_Date` en `SYSDATETIME()` |
| `NUM-900_regles-modele` | `num` | 41 (38 `varchar`, 2 `char`, 1 `smalldatetime`) + 2 colonnes calculées de `num.CodeLiaison`, 9 tables | 4 procédures corrigées (5 `DATALENGTH`, 1 comparaison binaire), 3 vues relues |
| `EDI-900_regles-modele` | `edi` | 57 (44 `varchar`, 13 `datetime`), 12 tables | 2 index de clés étrangères |
| `SOC-901_regles-modele-commun` | `commun` | 92 (72 `varchar`, 19 `datetime`, 1 `float`), 17 tables | `DF_commun_BORNE_LOG_PARAMETRE_DATE` en `SYSDATETIME()` |

Chaque migration défait les index, contraintes (clé primaire, unique, `CHECK`, défaut), clés étrangères et colonnes
calculées qui tiennent une colonne changée, change les types, puis **dans un second lot** (`GO` : dans le lot des
`ALTER COLUMN`, SQL Server lit encore l'ancien type et refuse un index filtré sur `[Etat]=N'EnCours'`) les refait sous le
même nom. Contrôle fait : le catalogue relevé avant et après (colonnes, index, contraintes, clés étrangères, colonnes
calculées, déclencheurs, droits, modules) ne diffère que par les types, les 19 index ajoutés, les deux défauts
`SYSDATETIME()`, les deux `CHECK` de longueur, et dans les procédures `num` les cinq lignes `DATALENGTH` et la
comparaison binaire de `num.Reprendre`.

Code serveur adapté : les paramètres qui visent ces colonnes passent de `SqlDbType.VarChar`/`Char`/`DateTime` à
`NVarChar`/`NChar`/`DateTime2` (53 fichiers de `Serveur/` et `Outils/`). Restent volontairement en `varchar`/`datetime` :
les paramètres des procédures `num.*` (leurs paramètres sont `varchar`), et ceux qui visent encore une table `v2.*` ou une
base V2 (un paramètre `nvarchar` y ferait convertir la colonne). Ils suivront leur domaine.

La recopie (jusqu'au lot 10) compare les types V2 et V3 par une seule règle, `FichesRecopiees.MemeType` : le même type,
ou celui que le § 1 donne au type V2 (`varchar(n)` → `nvarchar(n)`, `char(n)` → `nchar(n)`, `datetime` → `datetime2(3)`,
`smalldatetime` → `datetime2(0)`). `tests/RecopieFichesCheck` l'emploie aussi ; `tests/RepriseCommuneCheck` compare le
schéma `commun` aux classes V2 passées par la même conversion.

## 13. Le banc `tests/ModeleV3Check`

`.\tests.ps1 ModeleV3Check` joue toutes les migrations de `Base/migrations` sur une base jetable, puis refuse, dans tous
les schémas sauf `v2`, `rec` et `rigv3` (une liste d'exclusion : un schéma de domaine neuf est contrôlé dès sa première
migration) : R1 (par le type d'origine, un type alias sur `varchar` est refusé), R2, R3 et R4. Il fait ensuite sa
contre-épreuve sur une seconde base jetable : une migration d'essai viole chaque règle une fois, à côté de son jumeau
conforme et de tables `v2`/`rec` ; le banc doit trouver exactement les 18 violations posées, ni plus ni moins.

Mesuré le 21/12/2026 : vert sur les 60 migrations (code 0) ; rouge sans les quatre migrations de ce lot (423 écarts :
404 types interdits — `commun` 92, `edi` 57, `num` 43, `soc` 212 — et 19 clés étrangères sans index, code 1) ; rouge avec
une migration d'essai `SOC-999` qui crée `soc.EssaiVarchar (Libelle varchar(20))` (`R1-type soc.EssaiVarchar.Libelle :
varchar`, code 1), retirée ensuite.
