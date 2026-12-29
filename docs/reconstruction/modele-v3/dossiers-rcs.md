# Domaine « dossiers RCS » : premier sous-domaine, les diligences et relances

Lot 5 du plan-ed72ac5b (21/12/2026). Le domaine « dossiers RCS » de `inventaire.md` compte 231 tables, 787 lectures dans 198
fichiers (guichet AFFAIRE/DEMANDE compris : 253 lectures dans 156 fichiers à lui seul). C'est plus qu'un fil ne tient : il passe au
modèle neuf **par sous-domaines**, tous les lecteurs d'une table ensemble (méthode de `pilote.md` § 5). Ce lot fait le premier,
**les diligences et relances** (15 tables), et prépare les suivants (import par table, carte commune). Le reste : § 5.

**Ces tables ont été refondues au lot 16 : `rattrapage.md` prime sur les § 1 et 2 ci-dessous.**

## 1. Ce qui est en place

| Pièce | Fichier |
|---|---|
| Migration : 15 tables `rcs.*` | `Base/migrations/RCS-001_diligences.sql` (après `IMP-001_journal-import`) |
| Règles d'import et de contrôle | `Serveur/Import/ReglesDiligencesRcs.cs` (`IReglesImport`, domaine `rcs`) |
| Carte V2 → V3 commune à tous les domaines | `Serveur/Import/CarteTable.cs` : `CarteTable` (le `Table` du pilote, devenu commun) et `ModeleNeuf` (les tables de tous les domaines migrés : `DeV2`, `DeV3`, `AvecTablesCommunes`) |
| Import par table | `Serveur/Import/MoteurImport.cs`, `JournalImport.TablesImporteesAsync` : un domaine déjà importé qui déclare des tables nouvelles importe celles-là seules ; banc `tests/ImportCheck`, section G |
| Garde d'écriture des écrans | `EcrivainEcran.SchemasEcrits` = `v2`, `rec`, `commun`, `ref`, `rcs` |
| Plafond | `tests/LecturesV2Check/Program.cs` : `["dossiers RCS"] = 706` (était 787) |

Plus aucune des 15 tables n'est lue ni écrite en `v2.` dans `Serveur`, `Pont` et `Metier` : 27 fichiers réécrits (écrans des
diligences, relances et injonctions des comptes annuels et des bénéficiaires, console et retours des surveillances, convocations,
ordonnances à signer, LRAR, analyse des DCA).

| V2 | V3 | lignes (copie RIG_DEV) | Clé, liens |
|---|---|---:|---|
| DILIGENCE_RCS | rcs.Diligence | 619 | Id = DLGRC_ID_DLGRC ; IdParametreDiligence → ParametreDiligence |
| RELANCE_RCS | rcs.Relance | 297 | Id = RLCRC_ID_RLCRC ; IdDiligence → Diligence |
| DILIGENCE_RCS_PARAMETRE | rcs.ParametreDiligence | 303 | Id = DLGPA_ID_DLGPA |
| DILIGENCE_RCS_EXCLUE | rcs.DiligenceExclue | 2 | Id = DLGEX_ID_DLGEX |
| NATURE_DILIGENCE | rcs.NatureDiligence | 43 | Code unique ; IdGroupeDiligence, IdGestionDiligence |
| NATURE_DILIGENCE_PARAM | rcs.ParametreNatureDiligence | 200 | NatureDiligence → NatureDiligence (Code) |
| NATURE_DILIGENCE_INDICATEURS | rcs.IndicateurNatureDiligence | 14 | NatureDiligence → NatureDiligence (Code) |
| NATURE_DILIGENCE_GROUPE | rcs.GroupeDiligence | 3 | IdGestionDiligence → GestionDiligence |
| NATURE_DILIGENCE_GROUPE_PARAM | rcs.ParametreGroupeDiligence | 22 | IdGroupeDiligence → GroupeDiligence |
| NATURE_DILIGENCE_GESTION | rcs.GestionDiligence | 2 | |
| NATURE_DILIGENCE_GESTION_PARAM | rcs.ParametreGestionDiligence | 6 | IdGestionDiligence → GestionDiligence |
| ETAT_DILIGENCE | rcs.EtatDiligence | 3 | Code unique |
| ETAT_RELANCE | rcs.EtatRelance | 8 | Code unique |
| TYPE_RELANCE | rcs.TypeRelance | 38 | Code unique |
| MOTIF_DILIGENCE | rcs.MotifDiligence | 6 | Code unique |

Types : `varchar` → `nvarchar` de même longueur, `varchar(max)` → `nvarchar(max)`, `datetime` → `datetime2(3)`,
`DLGPA_TAUX_ASTREINTE` (`float`) → `decimal(38,12)` (l'écran le relit en `float` : « 12.5 », comme la V2). `RELANCE_RCS` a dans
RIG_DEV deux colonnes que le DDL de `D:\RigApplication` n'a pas (`RLCRC_LOGIN_FORCAGE`, `RLCRC_DATE_FORCAGE` → `LoginForcage`,
`ForceeLe`). Aucun montant `decimal(19,4)` ni numéro légal (RCS, gestion) dans ce sous-domaine : le contrôle y est le nombre de
lignes et les liens.

## 2. Décisions

1. **La clé d'une table à identifiant est l'identifiant V2** (`Id` = `DLGRC_ID_DLGRC`, sans `IDENTITY`, et la même valeur sous
   `IdV2`). Pendant le chantier, des tables encore en `v2` visent ces lignes par leur identifiant V2 (`EXERCICE.EXRCC_ID_DLGRC`,
   `DOCUMENT_FIGE.DCMFG_ID_RLCRC`) : une diligence créée après l'import doit y être désignée comme une diligence importée. Avec un
   `IDENTITY` neuf et la jointure par `IdV2`, une ligne neuve (IdV2 NULL) serait introuvable des tables `v2`. Une ligne neuve reçoit
   MAX + 1 sous verrou (`EcrivainEcran.InsererAsync`, déjà fait pour les tables sans IDENTITY). Les clés étrangères vers les tables
   pas encore migrées (`IdActionRcs`, `IdInstance`, `IdDossier`, `IdExercice`, `IdUtilisateur`) se poseront sans recopie quand ces
   tables passeront au modèle neuf avec la même règle.
2. **Les tables de codes** (natures, états, types, motifs) suivent le pilote : `Id IDENTITY`, `Code` unique, visé par les autres.
3. **Clés étrangères** : celles que RIG v2 tenait. Les codes sans clé en V2 (nature et motif de la diligence, ses deux états, type
   de la relance) n'en ont pas : mesuré sur une base jetable avec ces 7 clés en plus, **0 orphelin** dans la copie (31 contrôles,
   0 rejet), mais les écrans écrivent des codes que RIG v2 n'a jamais bornés (état « 8 » d'une diligence écartée, état de relance
   = 2 × le nombre de relances, type de relance pris dans les réglages du greffe) : une clé changerait le comportement d'un greffe
   dont la liste diffère. **Fait au lot 16** : les clés et les `CHECK` sont posés, un code hors liste y entre (`rattrapage.md` § 2).
4. **Contrats de données gardés en noms V2** : le SQL de RIG v2 que `RechercheSurveillancesV2` joue (recherches des surveillances)
   lit les tables neuves par leurs tables communes à noms V2 (`ModeleNeuf.Tables` dans `EnNomsV3`) ; les requêtes métier rangées
   (`EcrivainRequetesMetier`) passent par `ModeleNeuf.AvecTablesCommunes` ; l'analyse des DCA partie dans une base RIG v2 traduit
   `rcs.*` en sa table V2 (`DossierDca.Sql`). Les valeurs `'RELANCE_RCS'` d'une donnée (entité source d'une édition) restent.

## 3. Mesures

| Mesure | Résultat |
|---|---|
| Essais sur bases jetables (`rigv3_lot5_essai1` à `3`) | 15 tables, 1 566 lignes lues = écrites, 0 rejet, 24 contrôles, 0 écart ; avec les 7 clés de codes en plus : 31 contrôles, 0 rejet |
| Migration RCS-001 sur la base de dev partagée (`rigv3_rep_RIGDEV_v3_20261201_195429`) | jouée par `AnalyseDcaStockageCheck` (ce banc joue les migrations nouvelles sur les bases de dev), version finale, empreinte conforme |
| Import `RigV3.Import --domaines rcs` sur la base partagée | imp.Import n° 4 : 15 tables, 1 566 lignes, 24 contrôles, **0 écart**, 3,1 s, code 0 |
| Contrôle seul `--domaines rcs,ref --controle-seul` | imp.Import n° 5 : rcs 24 contrôles, ref 48, **0 écart**, code 0 |
| `LecturesV2Check` | dossiers RCS : 706 lectures (787 au relevé), 0 lecture des 15 tables |

## 4. Même écran, avant et après

Avant = le serveur partagé du port 5080 (code d'avant le lot, tables `v2`) ; après = le serveur de la copie du lot (`.\verifier-copie.ps1`,
port 5102, tables `rcs`), même base de dev, même application.

**Réponses du serveur, octet pour octet** : 15 sur 17 identiques — la liste « Diligences RCS » filtrée sur trois dossiers
(2020B00354, 2019B01952, 2021B03141), les fiches de cinq diligences (159424, 168734, 175091, 175092, 182705), et les listes des
relances DCA, injonctions DCA, injonctions bénéficiaires, console des surveillances, convocations, ordonnances à signer, retours
de notification démat. Les deux autres (liste complète des diligences, relances des bénéficiaires) diffèrent par les **données** :
la base de dev porte en `v2.DILIGENCE_RCS` 234 diligences créées en dev après la copie du 01/12 (853 lignes contre 619), que
l'import, parti de la copie RIG_DEV, n'a pas ; toute ligne présente des deux côtés est identique (85 sur 85 dans la première page),
et les dossiers « à relancer » qui n'apparaissent qu'après (LIONISA, SCI GRAND LARGE, MYLPAT) ont une diligence SDBE qui n'existe
que dans cette copie `v2` (164779, 164780, 164783). Ces diligences de dev ne sont plus visibles après le lot (dev seul : en
production, l'import est fait une fois, depuis la base V2 du greffe).

**Captures** (dossier InfraS 2020 B 00354, écran « Diligences RCS », fiche de la diligence SDCA) : 0 pixel différent dans l'écran ;
les 48 065 pixels différents sont tous dans le bandeau du haut (lignes 66 à 151 : barre de Jarvitel et onglets, fond animé).

| Avant (tables `v2`) | Après (tables `rcs`) |
|---|---|
| ![avant](dossiers-rcs/avant-diligences.png) | ![après](dossiers-rcs/apres-diligences.png) |

## 5. Ce qui reste du domaine

216 tables, 100 lues, 706 lectures dans 194 fichiers (relevé de `LecturesV2Check` du 21/12/2026). Découpage proposé, un lot par
ligne, tous les lecteurs d'une table ensemble (lectures et fichiers comptés par le même relevé) :

| Sous-domaine | Tables principales | Lectures | Fichiers |
|---|---|---:|---:|
| Codes du RCS | CODE_EVENEMENT_RCS, CODE_MENTION, FONCTION_DIRIGEANT, ABREGE_PIECE, CATEGORIE_DEPOT, ETAT_DEMANDE… (22) | 84 | 59 |
| Dossier, inscrits, établissements | DOSSIER_RCS (déjà en partie dans `rec.DossierRcs`), INSCRIT_PM, INSCRIT_PP, NON_INSCRIT, ETABLISSEMENT, ACTIVITE, CAPITAL… (9) | 111 | 52 |
| Dirigeants et entourage | DIRIGEANT, DIRIGEANT_PP, DIRIGEANT_PM, REPRESENTANT_PM, ENTOURAGE, DOMICILE_ELU | 46 | 18 |
| Dépôts et actes | DEPOT_RCS, ACTE_DEPOSE | 53 | 31 |
| Exercices et comptes | EXERCICE, CHIFFRES_SEUILS | 33 | 31 |
| Bénéficiaires effectifs | BENEFICIAIRE_EFFECTIF, BEN_EFFEC_MODAL_CTRL, RBE_DATA, DIVERGENCE… (8) | 21 | 11 |
| Événements, mentions, casier | EVENEMENT_RCS, MENTION_OBSERVATION, OBSERVATION_RCS, ACTION_RCS (déjà en partie dans `rec.ActionRegistre`), CASIER_JUDICIAIRE… (10) | 52 | 31 |
| Inscriptions et sûretés | INSCRIPTION_RCS, DEBITEUR_END, FORMALITE_ENDETTEMENT, CREANCIER, BIEN_CONCERNE… (14) | 53 | 31 |
| Guichet des demandes | AFFAIRE, DEMANDE, DOSSIER_DEMANDE, ARRIVEE, ETAPE, OPERATION, ULT, LIGNE_RAPP_GENE… (12) : **fait**, lots 19 et 29 (`guichet.md`) | 253 | 156 |

Pour chacun : la méthode de `pilote.md` § 5, et en plus ce que ce lot a appris :

- **Jeux d'essai** : retirer les `CREATE TABLE`/`ALTER TABLE v2.<TABLE>` du sous-domaine, poser les parents des clés étrangères
  avant les enfants (une nature avant ses réglages, une gestion avant ses groupes), remplir les colonnes que la V2 déclare
  `NOT NULL` (date et agent d'une exclusion, type d'une relance). 25 jeux de `EcransGeneresBaseCheck` et le banc LRAR
  d'`EchangesCheck` (le monde V2 garde ses tables `dbo.*`, le monde V3 remplit `rcs.*`) l'ont été ici.
- **Renommer seulement dans les chaînes du code**, jamais dans les commentaires (ils citent le code de RIG v2), puis relire chaque
  requête : deux tables neuves aux colonnes de même nom (`Id`, `LibelleEcran`, `NatureDiligence`) dans une même liste de sortie
  donnent deux colonnes du même nom — un `r["LibelleEcran"]` lit alors la première, sans erreur (trois cas corrigés ici par un
  alias : liste des diligences, relances de l'analyse DCA, convocations). Un `SELECT DISTINCT(Id)` non qualifié devient ambigu.
- **Le SQL écrit en noms V2 dans le code** (recherches des surveillances jouées par `EnNomsV3`) garde ses noms : la table commune
  rend la table neuve sous les noms V2.
- **Bancs qui jouent les migrations sur les bases de dev** (`AnalyseDcaStockageCheck`) : ne les lancer qu'une fois la migration
  finale.
- **La base de dev diverge de la copie** : ses tables `v2` portent ce que la V3 y a écrit depuis le 01/12. Comparer avant/après sur
  les lignes présentes des deux côtés.

## 6. Bancs

Passés le 21/12/2026 sur la copie du lot (`.\tests.ps1 <Nom>`, code de sortie lu) :

| Banc | Résultat |
|---|---|
| `compiler.ps1` | 0 (application, serveur, écrans React) |
| ModeleV3Check | vert |
| ImportCheck | vert, 34 contrôles ; section G rouge (3 échecs) quand le moteur juge « déjà importé » au domaine entier, vert corrigé |
| EcransGeneresBaseCheck | vert (267 s) |
| EchangesCheck | vert (202 s) |
| AnalyseDcaCheck, AnalyseDcaFiabiliteCheck, AnalyseDcaIaCheck, AnalyseDcaJarvitelCheck, AnalyseDcaPiecesCheck, AnalyseDcaSignatureCheck, AnalyseDcaStockageCheck | verts |
| ServeurCheck, JarvitelServeurCheck | verts |
| LecturesV2Check | dossiers RCS 706 = plafond ; rouge sur 2 autres domaines, déjà rouges avant le lot (éditions 365 > 364, `ProductionV3.cs` ; documents 83 > 81, `PiecesNumerisees.cs`, `ProductionV3.cs` : `pilote.md` § 6) |
| SansV2Check | rouge, même échec qu'avant le lot (`JournalImport.cs`, `MoteurImport.cs`, `RapportImport.cs` absents de `dependances-v2.md`) |
