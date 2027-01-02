# Les demandes d'édition

Lot 34 du plan-ed72ac5b (01/01/2027), schémas `edi` et `soc`.

| Pièce | Fichier |
|---|---|
| Migrations | `Base/migrations/EDI-040_files-impression.sql`, `EDI-041_modeles-edition.sql`, `EDI-042_editions.sql`, `EDI-043_courriels-editions.sql`, `EDI-044_liens-editions.sql` |
| Règles d'import et de contrôle | `Serveur/Import/ReglesEditions.cs` (les courriels y sont rangés à part, domaine `soc`) |
| Requêtes rangées dans les données | `Serveur/Import/RequetesRangees.cs` |
| Jeux d'essai | `tests/Communs/LiensDuJeu.*.cs` : une vue `jeu.*` par table, aux colonnes de RIG v2 |

## 1. Où va chaque table

| Table de RIG v2 | Table V3 |
|---|---|
| `DEMANDE_EDITION` | `edi.Edition` : le document produit |
| `LIGNE_EDITION` | `edi.LigneEdition` : ce qui est commandé |
| `INFO_DESTINATAIRE` | `edi.DestinataireEdition` |
| `DEMANDE_EDITION_IMPRESSION_DIFFEREE` | `edi.Edition.ImpressionPrevueLe` |
| `DEMANDE_EDITION_HISTO`, `DEMANDE_EDITION_IMPRESSION_SUPPLEMENTAIRE` | `edi.EditionSuivi` (`Nature` : Evenement ou Reimpression) |
| `DEMANDE_EDITION_EMAIL_HISTO`, `LIGNE_EDITION_EMAIL_HISTO`, et `sed.CourrielDocument` de la V3 | `edi.EditionCourriel` |
| `DEMANDE_EDITION_EMAIL`, `DEMANDE_EMAIL`, `EMAIL_ENVOYE` | `soc.CourrielEnvoye` |
| `DEMANDE_EDITION_EMAIL_RETRY`, `EMAIL_ENVOI_TRACE` | `soc.TraceEnvoi` |
| `DEMANDE_EDITION_SUPPRIMEE` | `soc.LigneSupprimee` |
| `GROUPE_IMPRESSION`, `TRAITEMENT_EDITION` | `edi.Impression` (`NumeroGroupe` renseigné : un groupe d'un lot ; vide : un passage d'une file) |
| `LOT`, `FILE_EDITION` | `edi.FileImpression` (`Genre` : Lot ou File) |
| `PARAMETRE_EDITION` | `edi.ModeleEdition` |

## 2. Ce qu'il faut savoir

1. **L'édition et la ligne commandée sont deux objets.** `LIGNE_EDITION` n'est pas l'ancienne génération de `DEMANDE_EDITION` : elle dit ce qui est commandé, l'édition est le document qui en sort. `edi.Edition.IdLigneEdition` les relie.
2. **Leur numéro est celui de RIG v2.** Une clé visée dans une valeur (`ValeurSource`, journal, champ de fusion) reste donc juste.
3. **Un type d'édition se désigne par son `Code`**, partout, y compris dans les données : pas de colonne `IdModeleEdition`.
4. **Le groupe d'une édition est un numéro, sans clé** (`NumeroGroupe`) : RIG v2 purge ses groupes, le numéro reste écrit sur l'édition.
5. **Une file d'un type peut être `USER` ou `LRAR_USER`**, celle de l'agent : son nom est gardé, il ne désigne pas toujours une ligne d'`edi.FileImpression`.
6. **`soc.CourrielEnvoye` est aussi la file des courriels.** `Etat` se calcule des dates (AEnvoyer, Envoye, Echec, Annule) : il ne se contredit pas.
7. **Une édition supprimée laisse sa lettre, son envoi, son document du Trésor et son registre**, sans elle (`ON DELETE SET NULL`).

## 3. Les requêtes rangées dans les données

RIG v2 écrit du SQL dans les paramètres de ses éditions (`SQL`, `REQUETE_SQL`, `REQUETE`). Aucune ne doit nommer une table que la V3 a quittée.

**À l'import**, `RequetesRangees.EnForme` remplace une requête reconnue par une forme, que la V3 exécute dans son propre code. Une autre requête est vidée : la V3 ne fabrique pas ces états.

| Forme | Ce qu'elle désigne |
|---|---|
| `BORDEREAU_COMMANDE:<demande>` | le bordereau d'une commande |
| `BORDEREAU_NON_OPPOSITION:<demande>` | le bordereau des certificats de non-opposition |
| `EDITIONS_DU_LOT`, `RECOMMANDES_DU_LOT` | le récapitulatif d'un groupe d'impression |
| `DEPOTS_PC:'<guid>', …` | la liste de dépôts de procédures collectives |
| `REGISTRE_PC:<type>\|<du>\|<au>\|<fonction>\|<abrégé>` | le registre des procédures collectives |

Vérifié sur les 10 033 éditions de RIG_DEV qui portent une requête, au-delà du numéro 3 600 000 : 6 401, 2, 1 941, 817, 638 et 133 reconnues. Les vidées : 7 retouchées à la main, que la V3 ne reconnaissait déjà pas, 52 listes de surveillance et 37 relevés que la V3 ne fabrique pas.

**À la production**, les états que la V3 pose elle-même (`REQUETE`, exécuté par `Serveur/Socle/EcransGeneres/ApercuEtatV2.cs`) gardent leur écriture, mais chaque nom de RIG v2 y est défini par la requête elle-même, sur les tables neuves (`ModeleNeuf.AvecTablesCommunes`). Restent `SOUS_RUBRIQUE_NAF` et `EQUIV_NAF`, archives non migrées (`LecteurStatistiquesInternesExpresso.cs`).

**Les 30 recherches de surveillances** (`rcs.ReglageDiligence`, réglages `SqlSelect`) gardent elles aussi les noms de RIG v2 et ne sont pas traduites : la V3 les joue par `RechercheSurveillancesV2.EnNomsV3`, qui définit dans la requête chaque nom migré sur sa table neuve (`DEMANDE_EDITION` est `edi.Edition`). Joué le 01/01/2027 sur la copie V2 et sur la base V3 importée : 48 recherches (22 natures), 46 comptes égaux ; les deux dernières (`S123-171`) tombent en erreur des deux côtés, leur critère nomme une colonne qui n'existe pas dans RIG v2. Seule table v2 encore lue : `DCA_OBLIGATOIRE`, qui n'est pas de ce lot.

## 4. Ce qui n'a pas de clé étrangère, et pourquoi

| Colonne | Pourquoi |
|---|---|
| `fac.RelanceFacture.IdEdition`, `.IdDestinataire` | RIG v2 a purgé ce qu'elles citent : 200 sur 200 et 5 sur 5 dans RIG_DEV |
| `rec.AnnexeOrdonnance.IdEdition` | l'annexe survit à l'édition (REC-018) |
| `sed.RegistreChronologique.IdEdition` | registre signé : il garde son numéro même si l'édition part |
| `edi.Edition.CodeMaquette`, `edi.ModeleEdition.CodeMaquette`, les `NomImprimante` | la maquette et l'imprimante arrivent au lot 35, qui pose la clé |
