# Le guichet : la demande, ce qu'elle concerne, les moyens d'arrivée

Lot 19 du plan-ed72ac5b, 25 et 26/12/2026 (conv-3194). Migration `Base/migrations/RCS-014_demandes.sql`, import
`Serveur/Import/ReglesDemandes.cs`, écriture commune `Serveur/Socle/EcransGeneres/DemandesRcs.cs`.
Règles communes : `regles.md` ; modèle : `modele-cible.md` § 4.6.

Lot 29 du même plan, 28 et 29/12/2026 (conv-3255) : l'affaire, l'arrivée et les passages (`RCS-015_affaires.sql`, `ReglesAffaires.cs`,
`ReglesPassages.cs`), les réclamations (`RCS-016_reclamations.sql`, `ReglesReclamations.cs`), les types de demande, les commandes et le
demandeur (`RCS-017_types-commandes.sql`, `ReglesCommandes.cs`), la saisie en cours, les traitements et le dépôt d'une ordonnance
(`RCS-018_saisies-traitements.sql`, `ReglesSaisies.cs`).

**Périmètre** : le lot 19 a repris `DEMANDE`, `DOSSIER_DEMANDE`, `ETAT_DEMANDE` et `MODE_ARRIVEE` ; le lot 29, le reste du guichet.

## 1. Ce qui change, en clair

| Dans RIG v2 | Dans la V3 |
|---|---|
| Une demande vise son dossier, son action, sa sûreté… par six colonnes, plus une colonne « autre » qui désigne une table différente selon le traitement, plus une liste de couples « code, valeur en texte » (« 2J », « 158204 ») | Une ligne de `rcs.DemandeObjet` par chose concernée, avec sa vraie clé étrangère : la base refuse un dossier ou une action qui n'existe pas |
| L'agent est un numéro de RIG v2 | `IdCompte` est le compte V3 de l'agent (`soc.Compte.Id`) |
| La demande mère et la demande bloquante sont deux colonnes | Une ligne de `rcs.LienDemande` par lien : `Fille` (née de l'origine), `Bloquante` (l'origine la bloque, ou l'a bloquée) |
| Les dix états sont une table que rien ne vérifie : deux demandes sur 5 084 090 portent un état qui n'y est pas | La base refuse tout autre état ; les libellés sont dans le code (`DemandesRcs.Etats`) |
| La date de validation est posée par un déclencheur de la base | `DemandesRcs.CreerAsync` et `CreationV2.DaterValidationAsync` la posent ; un banc refuse ce qui les contourne |

## 2. Les tables

| Table | Une ligne = | À savoir |
|---|---|---|
| `rcs.Demande` | une demande faite au greffe | le demandeur y est (`IdClient`, `ReferenceClient`, `AttentionClient`) ; son `Id` est celui de RIG v2 ; `NumeroDemande` n'est pas unique (584 numéros en double dans RIG_DEV) ; `IdV2` vide = née dans la V3 |
| `rcs.DemandeObjet` | une chose que la demande concerne | `Nature` dit laquelle, **une seule** colonne est remplie (contrôle de la base) ; `Role` : `Principal`, `Secondaire` (la seconde action), `Cite` (un objet que seules ses éditions nomment) |
| `rcs.LienDemande` | un lien entre deux demandes | une demande a au plus une mère et une bloquante ; `Induite` (`INDUIRE`, 140 716 lignes) : l'origine l'a entraînée, et elles peuvent être plusieurs |
| `rcs.TypeDemande` | ce que l'on peut demander au greffe, rangé par domaine, famille et activité | `Reference` (« IMMAT ») n'est pas unique : trois références sont portées par deux ou trois types, le plus ancien fait foi |
| `rcs.TypeCommande`, `rcs.Commande` | un document que l'on peut commander ; un document commandé | `IdDossier` vise un dossier du registre **ou** un non-inscrit : les deux sont dans `rcs.Dossier`, `Genre` dit lequel. `IdDemande` vide = RIG v2 a effacé la demande (1 389) |
| `rcs.ModeArrivee` | un moyen d'arrivée | huit codes |
| `rcs.Affaire` | des demandes facturées ensemble à un client | `MontantInpi` rempli = elle vient du guichet unique ; `IdCompteEnCours` = l'agent qui la tient ouverte |
| `rcs.Arrivee` | un pli reçu, numéroté | `NumeroArrivee` n'est pas unique (8 453 lignes portent un numéro déjà pris) |
| `rcs.DemandePassage` | un passage d'un agent sur une demande (le rapport général de RIG v2) | `Ordre` n'est pas unique dans la demande ; `FiniLe` vide = la demande est encore ouverte |
| `rcs.Reclamation` | une demande mise en attente, réclamée ou refusée, avec ses frais | `TypeReclamation` dit ce qui manque ; `EstSurvenue` à 0 = une mise en attente, rien n'est parti |
| `rcs.ReclamationMotif` | un motif de la réclamation, avec son texte | `EstLeve` = la réponse est venue, il ne s'imprime plus ; `Ordre` n'est pas unique (96 doublons) |
| `rcs.ReclamationSuite` | un jour où la demande a été réclamée, mise en attente ou refusée | `RecueLe` = la réponse du demandeur ; vide : on l'attend encore |
| `ref.Motif`, `rcs.TypeReclamation` | un motif proposé à l'agent ; une sorte de réclamation | les colonnes `EstReclamation…`, `EstRefus…` disent dans quel écran le motif se choisit |
| `rcs.SaisieDemande` | une valeur tapée dans une demande pas encore validée | `Rang` = l'ordre des champs à l'écran ; `TableVisee`, `ColonneVisee` disent ce que la valeur remplit, sous les noms de RIG v2. Un champ vide n'a pas de ligne |
| `rcs.Traitement` | un traitement de RIG v2 | le nom d'une demande dont la fonction n'existe plus dans la V3 ; `CodesArticles` = les articles qu'il ajoute, séparés par « \| » : l'édition des tarifs les lit |
| `rcs.DepotOrdonnance` | le dépôt qu'une ordonnance signée entraîne | deux codes, que l'évènement du registre vise (`rcs.TypeEvenementRegistre.ParametreOperation`) |
| `rcs.DemandeLiee` (vue) | la demande avec ses liens courants en colonnes | pour **lire** : `IdDossier`, `IdAction`, `IdActionSecondaire`, `IdSurete`, `IdFormaliteSurete`, `IdNonInscrit`, `IdEntreprise`, `IdDemandeVisee`, `IdDemandeCasier`, `IdDemandeMere`, `IdDemandeBloquante` |

Les liens qui attendaient la demande sont posés : `rcs.DeclarationRbe`, `rcs.Divergence`, `rcs.CommandeEtatSurete`,
`rcs.Exercice.IdDemandeReclamation`, `tra.Interruption`.

**Sans clé étrangère pour l'instant**, parce que la table visée est encore dans `v2` : de `rcs.DemandeObjet`, `IdProcedure`,
`IdEvenement`, `IdDepotProcedure` (lot 20), `IdDecision` (lot 31), `IdPrevention`, `IdMesure` (lot 22), `IdAnnonceBodacc`,
`IdAnnonceJournal`, `IdEnrolement` (lot 24), `IdInscriptionRecue` (lot 8), `IdEncaissement` (facturation) ;
`IdClient` et `IdClientExpedition` (lot 23) de `rcs.Demande` ; `IdClient` de `rcs.Affaire` (lot 23). Le lot qui migre la table pose la clé ; celle d'`IdInstance` l'est depuis le lot 21.

## 3. Lire et écrire

- **Lire** une demande et ses liens : `rcs.DemandeLiee`. Sans ses liens : `rcs.Demande`, plus rapide. Une demande par sa chose :
  `rcs.DemandeObjet WHERE IdInstance = @i`. Jamais écrire dans la vue.
- **Créer** : `DemandesRcs.CreerAsync(geste, valeurs, ct)`, aux noms de la vue ; elle range chaque lien à sa place, pose l'agent du geste
  et la date de validation.
- **Relier** : `DemandesRcs.LierAsync` (dossier, action, sûreté…), `DemandesRcs.AjouterObjetAsync` (instance, procédure, évènement…).
  Une nature inconnue est refusée.
- **Un nom non qualifié dans une sous-requête** (`Id`, `Nom`) est pris par la table intérieure, sans erreur : l'alerte 223 comptait faux.
  Toujours préfixer.
- **Le SQL de RIG v2 rangé en donnée** (requêtes métier, surveillances) garde ses noms : la carte (`Demandes.Tables`) rend la demande sous
  ses noms V2, l'agent compris.

**Pour un banc** (`tests/Communs/LiensDuJeu.cs`) : `jeu.Demande` et `jeu.DemandeObjet` s'écrivent d'un coup, liens compris ;
`jeu.DemandeV2` et `jeu.DossierDemandeV2` sont les mêmes sous les noms de RIG v2, pour recopier des lignes de RIG_DEV ou comparer colonne
par colonne. `LiensDuJeu.DemandesDUnExtraitAsync` suspend les clés, pour un extrait qui n'a pas tous les dossiers visés.

## 4. Ce que la mesure de RIG_DEV entier a décidé

Lecture seule, 25/12/2026.

| Mesure | Décision |
|---|---|
| 5 084 090 demandes, 584 numéros portés par plusieurs | pas d'unicité sur `NumeroDemande` ; l'identifiant fait foi |
| 2 états hors liste (« C » en 2002, « D » en 2024) | validée si elle a sa date de validation, sinon supprimée |
| 3 128 000 lignes de `DOSSIER_DEMANDE`, 36 codes | les codes qu'un écran ou une édition de la V3 lit deviennent une nature ; les autres (collections, sélections, mandataire, juge…) sont écartés, chacun avec sa raison dans `ReglesDemandes.cs` |
| `DECISION_JUD` : 306 valeurs sur 306 sont l'**instance** de l'affaire, aucune une décision | nature `Instance`, malgré son nom |
| « autre » : non-inscrit, entreprise, demande corrigée ou casier selon le traitement | tranché traitement par traitement ; ce que rien n'identifie et qu'aucun écran ne lit est écarté |
| 163 264 demandes mères, 14 188 bloquantes dont 9 369 déjà levées | `Bloquante` garde l'histoire ; ce qui bloque aujourd'hui se lit dans `EstBloquee` |
| 2 165 instances, 4 682 évènements, 114 procédures, 366 formalités, 38 secondes actions visés mais effacés de RIG v2 | lien écarté, la demande entre |
| `FOCUS`, `ETAT_PROSS`, `ID_ADRBS`, `CODE_PARTENAIRE` | non reprises : la V3 les écrivait sans les relire |

Lot 29, 28 et 29/12/2026 :

| Mesure | Décision |
|---|---|
| 273 605 réclamations, toutes avec leur demande ; 7 d'un type « zRETz » que la liste n'a pas | le type entre désactivé |
| la date attendue, le traitement attendu, la date de réponse et le numéro d'arrivée d'une réclamation : vides partout | non repris |
| la fiche « dossier attendu », « demande attendue » d'une réclamation : du texte tapé | gardé en texte, sans lien |
| 132 motifs ; le plus long texte proposé fait 963 caractères | `LibelleDeveloppe` à 1 000 ; le texte écrit par l'agent (5 734 au plus) n'a pas de limite |
| `EXPRIMER` : une ligne par demande, 1 513 145 | le demandeur est sur la demande ; son nom et son adresse tapés (58 738 lignes, aucune depuis 2002, aucun lecteur) restent dans l'archive |
| la V3 et RIG v2 écrivent onze codes de commande que la liste n'a pas (`CNRAC`, `DJCOPIE`, `SF`…) | déclarés dans `ReglesCommandes.cs` : ils entrent désactivés, même dans un greffe qui ne les a jamais utilisés |
| 492 demandes ouvertes gardent leur écran : 1 431 636 champs, dont 412 697 remplis, sur trois étages (`ETAPE`, `OPERATION`, `ULT`) | une seule table, les valeurs remplies ; les étages sont trois colonnes |
| l'ordre des identifiants n'est pas celui de l'écran pour 25 703 champs | `Rang` est calculé à l'import dans l'ordre de l'écran |
| 819 traitements, dont 436 absents de `soc.Fonction` et portés par 155 710 demandes | `MODELE_PROCESSUS` est reprise (elle était classée « archive ») : sans elle, ces demandes n'ont plus de nom |
| l'édition des tarifs lisait six tables du moteur de RIG v2 pour un seul fait : quel traitement ajoute quel article (130 traitements, 382 couples) | `rcs.Traitement.CodesArticles` |

## 5. Ce qui change pour l'agent

Deux choses, inscrites dans `temoins.md` : la demande `D200400212`, à l'état « C » que RIG v2 ne connaît pas, s'affiche « Supprimé » et
quitte la liste des modifications en cours ; dans la liste des modes d'arrivée, « Edi » passe avant « e-Mail ».

Et une réparation : dans la base de dev V3, 12 demandes avaient perdu le lien vers leur action au registre. L'import le rend : la liste des
comptes annuels, des actes déposés et des inscriptions montre de nouveau l'exercice, le dépôt ou le montant, comme RIG v2.

Un certificat d'opposition dont la demande ne nommait pas son dossier (7 éditions sur 59 dans RIG_DEV, dont RIG v2 n'a gardé aucun
document) porte maintenant le nom et le numéro de la société ; la V3 les laissait vides.

Deux réparations du lot 29 : le choix « par service » des lettres-chèques, des remboursements et des notifications agit enfin (la V3 n'avait
jamais recopié les types de demande, il ne filtrait rien) ; une réquisition retrouve les actes d'un non-inscrit.

Dans la liste des motifs d'une réclamation, huit motifs changent de place : le tri par libellé, dans une table au format Unicode, passe « Copie de la… »
avant « Copie de l'acte… ». Les motifs et leurs textes sont les mêmes.

## 6. Pour les lots suivants

- **Lire un lien de la demande** dans une édition : `x.Tete(DemandesRcs.…)`, jamais un code de RIG v2 (« 5E », « J ») : une sorte
  inconnue est une erreur. Le reçu et le casier sortaient vides pour cette raison ; seul `EditionsCheck` l'a vu.
- **Lots 8, 20 à 24** : la table que vous migrez est peut-être visée par `rcs.DemandeObjet` (§ 2) : posez la clé étrangère.
- **Lot 10** (recopie vers RIG v2) : `Serveur/Recopie` lit et écrit encore `v2.DEMANDE` ; il est le seul.
- **Lot 31** : `v2.DEMANDE`, `v2.DOSSIER_DEMANDE`, `v2.ETAT_DEMANDE` et `v2.MODE_ARRIVEE` n'ont plus d'autre lecteur.
- **Une recherche** ne s'écrit pas « colonne LIKE @x OR EXISTS (SELECT 1 FROM rcs.Demande … LIKE @x) » : SQL Server relit alors l'index des
  numéros à chaque ligne. La recherche d'un pli par son numéro expirait ainsi (15 ms par pli, 14 678 plis) ; en un seul ensemble
  (`IN (SELECT … UNION SELECT …)`), 40 ms. Contrôle : `TransverseArriveesCheck`, « parmi 14 000 plis ».
- 476 demandes nées dans la base de dev V3 avant ce lot n'ont pas d'équivalent dans la copie V2 : elles restent dans `v2.DEMANDE`.

## 7. Le contrôle

**Une demande suivie de l'arrivée à la clôture, avant et après.** Deux copies de la base de dev du même instant : l'une servie par le code
d'avant le lot, l'autre migrée, importée et servie par le code du lot. Les mêmes 40 appels, réponses comparées valeur par valeur (36 765) :
le pli et ses deux demandes, la liste et la fiche, la correction et la qualification, un état refusé, la prise en main, l'interruption
avec sa saisie, la reprise à la même étape, le contrôle puis la validation du dépôt de comptes (dépôt, facture, éditions), la seconde
demande terminée, le rapport de traitement, l'activité des agents, le registre des arrivées. Mêmes numéros, mêmes états, mêmes montants,
mêmes messages. Seuls écarts : l'heure du passage, les identifiants internes, l'ordre de deux agents homonymes, et les deux changements du § 5.
Ce parcours a montré la recherche de pli trop lente (§ 6), qu'aucun banc ne voyait.

**Toutes les listes et recherches**, sur les deux serveurs : 785 lectures sans critère ou par texte, 1 558 par critère. Mêmes codes,
aucune lenteur nouvelle, mêmes contenus, aux changements du § 5 près.

**Lot 29, 29/12/2026** : le code d'avant sur la base de dev partagée, celui du lot sur une copie migrée et importée. 476 demandes (trois par traitement, celles qui
ont le plus de passages), cinq lectures chacune (fiche, rapport, liasses, affaire, liste) : 1 179 712 valeurs. Seuls écarts : l'ordre des huit motifs (§ 5), et huit demandes que
le jeu de dev n'avait pas (il s'est élargi aux saisies en cours, `DonneesDev.cs`). La fiche d'une demande et son rapport de 34 passages : la même image avant et après.
