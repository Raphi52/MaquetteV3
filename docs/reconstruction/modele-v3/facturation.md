# La facturation : tarifs, clients, banques et comptabilité

Lot 23 du plan-ed72ac5b (31/12/2026). La première moitié de la facturation est dans le schéma `fac`. Les factures, les encaissements et
les ventilations restent en `v2` : c'est la seconde moitié (lot 7).

## 1. Ce qui est en place

| Pièce | Fichier |
|---|---|
| Migrations : 27 tables et 3 vues | `Base/migrations/FAC-002_tarifs.sql`, `FAC-003_banques-du-greffe.sql`, `FAC-004_comptabilite.sql`, `FAC-005_clients-et-payeurs.sql` |
| Règles d'import et de contrôle | `Serveur/Import/ReglesTarifs.cs`, `ReglesBanques.cs`, `ReglesCompta.cs`, `ReglesClients.cs` : chaque colonne V2, sa colonne V3, ou la raison de son abandon |
| Le seul endroit qui écrit un client ou un payeur | `Serveur/Socle/EcransGeneres/ClientsFac.cs` ; le nom passe par `PersonnesRcs`, comme pour toute personne |
| Les jeux d'essai | `tests/Communs/LiensDuJeu.Clients.cs` : `jeu.Client`, `jeu.ClientAdresse`, `jeu.Payeur` posent la personne et l'adresse avec le client |

| Table de RIG v2 | Table V3 |
|---|---|
| `ARTICLE`, ses listes | `fac.Article`, `GroupeArticle`, `CategorieArticle`, `ArticleComposant`, `ArticleVentilation`, `PeriodeTarif`, `CorrespondanceArticle`, `ArticleParEvenement` |
| `TVA` | `fac.TauxTva` |
| `CODE_TARIF_BODACC`, `PARAMETRE_FACTURATION` | `fac.TarifBodacc`, `fac.ReglageFacturation` |
| `BANQUE` | `fac.Banque`, `Usage = 'Greffe'` (les banques des consignations d'expertise y étaient déjà) |
| `MODE_PAIEMENT`, `MODE_PAIEMENT_BANQUE` | `fac.ModePaiement` |
| `COMPTA_*` | `fac.Compte`, `JournalComptable`, `ExerciceComptable`, `CompteurPiece`, `Fournisseur`, `LigneEcriture`, `ModeleEcriture`, `LigneModeleEcriture` |
| `CLIENT`, `CLIENT_ADRESSE`, contacts, `CLIENT_SOLDE` | `fac.Client`, `ClientAdresse`, `ClientContact`, `SoldeClient`, `GroupeClient` |
| `PAYEUR` | `fac.Payeur` |

Lire un nom ou une adresse : `fac.ClientNomme`, `fac.AdresseDeClient`, `fac.PayeurNomme`.

## 2. Un prix et un taux sont datés

- Un article a **une ligne par prix et par date d'application** ; un taux de TVA aussi. Changer un tarif ajoute une ligne, l'ancienne reste.
- Une ligne de facture vise la ligne d'article de son jour et porte son montant et sa TVA : un nouveau tarif ne la touche pas.
- Pas d'unicité sur l'article et la date : deux articles de RIG_DEV ont deux fois le même jour.

## 3. Décisions

1. **Les numéros de RIG v2 sont gardés** : factures et encaissements, encore en `v2`, visent l'article, le client et le payeur par eux.
   Les banques d'expertise prennent un numéro neuf, pour ne pas heurter celles du greffe ; l'ancien est dans `IdV2`. Tout lecteur de `fac.Banque` filtre sur `Usage`.
2. **Un client est une personne.** Il rejoint une personne déjà connue seulement si son SIREN est valide et que le nom est le même ; jamais
   sur une ressemblance. Il vise son identité (`IdIdentite`), qui dit sa personne : `IdPersonne` n'est pas répété.
3. **L'adresse d'un client** est l'adresse partagée quand le texte est identique, la sienne sinon : le texte du client fait foi. Les vues rendent
   « BP » après la voie et « CEDEX » après la ville, comme RIG v2.
4. **Un payeur a sa propre identité et sa propre adresse.**
5. **Le mot de passe d'un client n'est pas repris.**
6. **Un lien vers un client, un payeur ou un agent disparu devient vide.** Supprimer un client vide les liens qui le citaient.
7. **Un code absent de sa liste entre inactif.** Un client dont le groupe n'existait plus était caché par RIG v2 ; il apparaît maintenant.
8. **Les numéros de compte des réglages de facturation et le journal d'une banque restent du texte** : certains ne sont pas dans le plan comptable.
   Un compte cité par une écriture et absent du plan entre inactif.
9. **`fac.CompteurPiece`** remplace `COMPTA_COMPTEUR` : un compteur remis à zéro à chaque exercice n'a pas sa place dans `num.Compteur`.
10. **Le jour de clôture d'un exercice est compris** dans l'exercice.
11. **Le créateur et la date de création d'un mode de paiement ne sont pas gardés** : aucun écran ne les lit. Le texte de validation de la TVA d'une écriture non plus.
12. **Les requêtes des éditions Crystal gardent leurs noms V2** : elles sont dans les documents.
13. **Non importées** : `ARTICLE_CORRESP_INCOHERENCE_JUSTIF`, `ARTICLE_CORRESP_REPLAY`, `CODE_TARIF_INPI`, `TYPE_FACTURATION`, `TYPE_HF`. Elles restent dans l'archive.
14. **`rec.Client` existe encore** : la recopie, qui part au lot 10, y écrit. Plus aucun écran ne le lit.
15. **Un client dont l'adresse n'était qu'un texte** dans RIG v2 a maintenant une adresse : il compte dans les statistiques « Créateurs ».
16. **La voie d'une adresse** accepte 255 caractères au lieu de 70.
17. **Le groupe « DS »** (clients divers spéciaux) manque dans la liste de RIG v2, qui l'écrit pourtant : il entre dans `fac.GroupeClient` avec le premier client qui le porte.
18. **L'auteur** d'un article, d'une charge, d'un solde ou d'une écriture est le compte de l'agent (`soc.Compte.Id`), jamais son numéro de RIG v2 : un agent né dans la V3 n'est plus refusé.
19. **Supprimer un taux de TVA** laisse au plan le compte créé avec lui, sans taux.
