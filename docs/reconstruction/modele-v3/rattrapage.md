# Les tables des lots 4, 5 et 6 au modèle cible

Lot 16 du plan-ed72ac5b (22/12/2026). Les lots 4 à 6 (`pilote.md`, `dossiers-rcs.md`, `audiences.md`) avaient repris 62 tables V2 une
pour une. Ce lot les met au modèle de `modele-cible.md` par quatre migrations **nouvelles** : `REF-002`, `RCS-002`, `PCOL-002`
(`…_modele-cible.sql`) et `SOC-029_lignes-supprimees.sql`. Ce document prime sur les § 1 et 2 des trois autres.

## 1. Avant, après

| Schéma | Tables avant | Colonnes avant | Tables après | Colonnes après |
|---|---:|---:|---:|---:|
| `ref` | 40 | 1 116 | 30 | 294 |
| `rcs` | 15 | 228 | 11 | 105 |
| `pcol` | 7 | 295 | 6 | 74 |
| **Total** | **62** | **1 639** | **47** | **473** |

`soc.LigneSupprimee` (8 colonnes) reçoit les audiences supprimées. Compté par `tests/ModeleV3Check` (« Colonnes par schema »).

- **32 listes de codes** ont la forme unique (`regles.md` R17) : clé `Code`, plus d'`Id` ni d'`IdV2`. Leurs colonnes en plus sont
  celles qu'un écran, une édition ou un échange lit.
- **Les autres clés sont automatiques** (`IDENTITY`) et gardent l'identifiant V2. Le compteur repart après le dernier numéro que la V2
  a donné ; la fiche du greffier assermenté se désigne maintenant par `Id` partout (`IdV2` était vide pour un greffier créé en V3).
- **Chaque colonne laissée de côté a sa raison** dans sa carte (`Serveur/Import/Regles*.cs`, familles de raisons dans
  `EcartsDeListe.cs`) : ancien logiciel, partenaire (repris au lot 24), suivi de la tenue de la liste, aide de saisie, forme de libellé
  sans document, horaire type. Une colonne vide ici et pleine dans un autre greffe arrête son import en se nommant.

| Table retirée | Où sont ses valeurs |
|---|---|
| `ref.ParametreUtilisateur` | requêtes favorites : `soc.Preference` (`FavorisRequetes`) ; le reste n'avait pas de lecteur |
| `ref.EtatInformation`, `TrancheEffectifInsee`, `Localisation`, `ParametreReference`, `Partenaire`, `TypeLiaisonSecondeAdresse`, `TypeMot` | aucun lecteur ; sort écrit à `modele-cible.md` |
| `ref.TypeComplementVoie` | les lettres A à Z, dans le code (`AnomaliesEnrolement.cs`) |
| `ref.TitreSiegeant` | deux codes ; attend `pcol.Siege` (§ 4) |
| `rcs.ParametreGestionDiligence`, `ParametreGroupeDiligence`, `ParametreNatureDiligence` | `rcs.ReglageDiligence`, colonne `Niveau` (`Gestion`, `Groupe`, `Nature`) |
| `rcs.EtatDiligence`, `rcs.EtatRelance` | deux `CHECK` ; libellés dans `LecteurDiligencesRcs.cs` |
| `pcol.AudienceSupprimee` | `soc.LigneSupprimee` : une ligne par audience, son contenu en JSON |

## 2. Codes : clés étrangères et `CHECK`

Compté dans RIG_DEV le 22/12/2026 (lecture seule), 156 699 diligences, 213 827 relances, 27 664 audiences :

| Colonne | Borne posée | Hors liste | Sort |
|---|---|---:|---|
| `rcs.Diligence.NatureDiligence`, `MotifDiligence` | clé étrangère | 0 | |
| `rcs.Diligence.EtatDiligence`, `EtatRelance` | `CHECK` (1, 8, 9, N) et (0 à 6, 8, N) | 1 (« N ») | « N » admis par le `CHECK`, sans libellé, comme en V2 |
| `rcs.Relance.TypeRelance` | clé étrangère | 456 (« IDBE ») | ajouté : la V2 et la V3 l'écrivent pour l'injonction des bénéficiaires |
| `pcol.Audience.TypeAudience`, `Cabinet`, greffier | clé étrangère | 0 | |
| `pcol.Audience.Chambre` | clé étrangère | 49 (3 codes) | ajoutés, inactifs |
| `pcol.Audience.Section` | clé étrangère | 47 (1 code) | ajouté, inactif |
| `pcol.Audience` et `pcol.AppelAffaire`, états | `CHECK` | 0 | |

Un autre greffe peut avoir d'autres codes hors liste : l'import les relève et les ajoute (`regles.md` § 5). La commune 40007 vise
toujours un greffe absent : `ref.Commune.CodeGreffe` reste sans clé (`pilote.md` § 3, point 3).

**Deux changements visibles, voulus :**

1. « Diligences RCS » refuse à l'enregistrement une nature, un motif ou un état absent de sa liste, et le dit. RIG v2 l'acceptait ; la
   base l'interdit maintenant (`EcrivainDiligencesRcs.HorsListeAsync`). L'injonction refuse de même un type de relance inconnu.
2. Une audience dont la section manquait dans la liste montre « Section … » au lieu d'un vide (écarts inscrits à `temoins.md`).

## 3. Défauts trouvés en chemin, corrigés

- **Une lecture à travers le fragment SQL d'un autre fichier** échappait au tri des colonnes : `EcrivainPreparationAudience` lit deux
  réglages des chambres et des sections par `AudiencesV2.Jointures`. Ils avaient été retirés ; l'écran tombait en erreur. Rendus.
- **Le greffier signataire** était encore lu par `IdV2` : un greffier créé dans la V3 aurait donné « Pas de greffier ».
- `tests/EcransMainBaseCheck`, commande manuelle `dossier-copie` : elle lisait des tables V2 sous des noms V3 depuis le lot 4.

## 4. Ce qui reste

- **Cinq tables neuves que `modele-cible.tsv` met au lot 16 sans qu'un lot les ait livrées** : `rcs.IntervenantRelance` (INTERVENANT,
  AUTEUR), `pcol.TypePlumitif` (CODE_PLUMITIF), `pcol.TypeClassement` (TYPE_CLASSEMENT), `pcol.Composition` (COMPOSITION), `pcol.Siege`
  (SIEGER). Ce sont des tables encore lues en `v2.` : elles vont avec les instances et les décisions (lot 21).
- **Le SQL de RIG v2 rangé en donnée** dans `rcs.ReglageDiligence.Valeur` (34 recherches de surveillances) garde ses noms V2, servis par
  `ModeleNeuf`. Les tables qu'il lit changent aux lots 17 et 18 : c'est là qu'il se réécrit.
- **Pour le lot 10** : `Serveur/Import` emploie `Serveur/Recopie/Instantane.cs`, avec `Sql.Q` et `Sql.Texte` de `Recopie/Catalogue.cs` (noté au
  lot 3). À déplacer dans `Serveur/Import` en retirant la recopie, pas à supprimer.
- **Une base de dev déjà en place** reçoit ces migrations au prochain `donnees-dev.ps1`, avec le serveur de cette version : l'ancien
  serveur lit des colonnes qui partent.
