# Les maquettes, les éditions prévues et les imprimantes

Lot 35 du plan-ed72ac5b (01/01/2027), schémas `edi`, `ref`, `soc` et `rcs`. C'est le reste du lot 8 : ce que les lots 33 (échanges dématérialisés) et 34 (demandes d'édition) ne prennent pas.

| Pièce | Fichier |
|---|---|
| Migrations | `Base/migrations/EDI-050_maquettes.sql`, `EDI-051_editions-prevues.sql`, `EDI-052_imprimantes-institutions.sql` |
| Règles d'import et de contrôle | `Serveur/Import/ReglesMaquettes.cs` |
| Jeux d'essai | `tests/Communs/LiensDuJeu.Maquettes.cs` : une vue `jeu.*` par table, aux colonnes de RIG v2 |

## 1. Où va chaque table

| Table de RIG v2 | Table V3 |
|---|---|
| `MAQUETTE` | `edi.Maquette` |
| `SECTION_MAQUETTE` | `edi.SectionMaquette` |
| `MODELE_DOCUMENT` | `edi.ModeleDocument` |
| `COMPOSITION_MODELE` | `edi.CompositionModele` |
| `ELEMENT_FUSION` | `edi.ElementFusion` |
| `MODE_ENVOI` | `edi.ModeEnvoi` |
| `CEP_EDITION` | `edi.EditionParEvenement` |
| `PARAMETRE_LIGNE_EDITION` | `edi.EditionParEcran` |
| `PSEUDO_VARIABLE` | `edi.VariableEdition` |
| `CODE_MODELE_DOC` | `edi.ModeleEdition` (`Genre` Ligne) |
| `PRECISER_SELECTION` | `edi.LigneEdition.Selection` |
| `EDI_DOSSIER` | `rcs.Demande.EstRecueParEchange` |
| `IMPRIMANTE_EDITION`, `IMPRIMANTE_PS` | `edi.Imprimante` (`Genre` Edition ou Ligne) |
| `TAG_POSTSCRIPT` | `edi.PapierImprimante` : ses lignes « BAC_ » |
| `DESTINATAIRE_INSTITUTIONNEL` | `ref.Institution` |
| `PARAM_EDITIONS` | `ref.InformationGreffe` : le nom du greffe tel que ses documents l'écrivent |
| `CNG_REQUETES` | `edi.RequeteStatistique` |
| `CODE_DOCUMENT` | `edi.TypeCopie` |
| `EMAIL_MODEL` | `soc.ModeleMessage` |
| `EXPERIAN_CORRESP_EDI`, `WEB_PARAMETRAGE`, `TYPE_CFEC` | `edi.EquivalenceCode` |
| `COLLECTION`, `DESTINATAIRES_EDITIONS_LOT2`, `JOURNAL_EVENEMENT` | aucune : rien ne les montrait, elles restent dans la base de RIG v2 |

Déjà passées par d'autres lots : `COURRIER_JUDICIAIRE`, `EMAIL_ENVOI_TRACE`, `EMAIL_MODEL_LISTE_DISTRIB_DEFAUT`, `LISTE_DISTRIBUTION_MAIL`, `MAIL_TEMPLATE`, `EDI_IS_CATALOGUE`.

Sans lecteur, non touchées : `MODELE_LI_EDITION`, `INFOGREFFE_J22`, `INFOGREFFE_J29`, `INFOGREFFE_J32`, `CODE_MOTIF_IFG`, `TYPE_MENTION_BDF`, `CODE_EVENEMENT_EXPERIAN`, `CODE_DOC_JUD`, `EXPERIAN_PARAM_IP`, `TYPE_NOTIF_EVENEMENT`, `EDI_FICHIER`.

## 2. Ce qu'il faut savoir

1. **Une maquette et un type d'édition se désignent par leur code**, jusque dans les données. RIG v2 nomme dans `CEP_EDITION` des types que le greffe n'a plus : pas de clé sur `CodeModele`.
2. **Le fichier d'une maquette reste désigné par son numéro** (`NumeroDocument`, `NumeroDocumentWord`, `NumeroDocumentHtml`) : les documents sont au lot 9.
3. **La requête d'une section n'est jamais jouée** (`RequeteOrigine`). La V3 a la sienne, et refuse la minute si celle du greffe diffère de celle qu'elle a reprise.
4. **Les requêtes de l'observatoire sont jouées**, sur les tables neuves mises sous leurs noms d'origine (`ModeleNeuf.AvecTablesCommunes`) : elles sont propres à chaque greffe.
5. **Un type de la première génération n'est pas au catalogue** : il se lit avec `Genre = 'Ligne'`. Un code n'existe qu'une fois, toutes générations confondues.
6. **Les noms du greffe sont sur la ligne de `ref.InformationGreffe`**, pas dans une table à part. Sans ligne ou sans nom, le serveur le dit en anomalie.
7. **Une base déjà importée** reçoit ses colonnes neuves par les migrations `EDI-051` et `EDI-052`, depuis sa copie des tables de RIG v2 ; ses tables neuves, par l'import.
