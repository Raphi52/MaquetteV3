# Dépendances de la V3 à la base V2 à l'exécution

Relevé du 19/12/2026 (lot 1 du plan-72560f4a, fil conv-2849). Famille reprise par le lot 6 (fil conv-2874, même jour) : chaque endroit
est rangé a / b / c (colonne « Rangement »), les (a) rebranchés sur la base V3, et le banc `tests/SansV2Check` (`.\tests.ps1 SansV2`) joue
les écrans touchés avec la base V2 du greffe absente.

> **Ne pas renommer les colonnes ni les statuts** : le banc `tests/CouvertureV2Check` (`.\tests.ps1 CouvertureV2`) relit ce fichier. Statuts permis : `couvert`, `partiel`, `absent`, `sans objet`. Une ligne `couvert` doit citer entre accents graves au moins un fichier V3 qui existe. Une ligne se met à jour en place (statut, preuve) ; on ne retire jamais une ligne d'un élément des sources V2.

## Comment ce fichier est fait

- **Éléments** : (1) chaque fichier `*V2.cs` de `Serveur`, `Pont`, `Metier`, `Contrats`, `Lanceur` ; (2) chaque fichier `.cs` de ces
  dossiers dont une ligne de code (hors commentaire) nomme `BaseV2` (casse ignorée), `OuvrirBaseV2Async`, `COMMUN_RIG` ou un programme de
  numérotation de la V2 (`GENERER_NUMERO`, `CHERCHER_NUMERO`, `RESTITUER_NUMERO`) ; (3) chaque script `Base\v2\*.sql`. **Hors recopie** :
  `Serveur/Recopie/` et `Outils/` ne sont pas relevés (la recopie, la bêta et le retour arrière restent, décision du plan). **86 fichiers.**
  Le banc refait ce relevé : un fichier absent d'ici le rend rouge.
- **Ce qu'il faut savoir avant de lire** : la base V3 d'un greffe porte un schéma `v2` (les tables de RIG v2 recopiées telles quelles). Un
  fichier qui lit ou écrit `v2.X` **dans la base V3** ne dépend pas de la base V2 : il vit sans elle. La dépendance vraie est l'ouverture de
  la base V2 du greffe, de la base commune de RIG v2 (`COMMUN_RIG`), ou un travail laissé à un programme de RIG v2.
- **Statut** : `couvert` = la V3 n'a pas besoin de la base V2 ici ; `partiel` = elle vit sans la base V2 mais laisse la suite à un
  programme de RIG v2 (édition, envoi), ou se dégrade sans elle ; `absent` = cet endroit s'arrête ou perd sa fonction sans la base V2 ;
  `sans objet` = reprise au passage, bêta, retour arrière ou simple nom de base (gardés par le plan).
- **Rangement (lot 6)** : `a` = la donnée est dans la base V3 et l'endroit l'y lit ou l'y écrit (déjà, ou rebranché par le lot 6) ; tant
  que la base V2 existe, la recopie y descend ce qu'il écrit dans une table partagée ; `b` = la donnée n'était que dans la base V2, ajoutée à
  la V3 (migration, transfert) puis lue comme un `a` -- aucun endroit n'en a eu besoin au lot 6 ; `c` = la suite est une fonction d'un
  programme de RIG v2 (édition, envoi, numérisation, GED) : trou de traitements, relevé plus bas, que le lot 6 ne refait pas ; `—` = hors
  champ : recopie, bêta, retour arrière, reprise au passage, simple nom de base, ou aucune donnée. Le banc `tests/SansV2Check` refuse
  qu'une ligne de code d'un endroit `a` ou `b` nomme encore la base V2 (`BaseV2`, `baseV2`, `OuvrirBaseV2Async`).
- **Priorité** : usage 3 pour le code appelé à l'exécution (écran, route, service), 1 sinon ; gravité 3 = un document, un envoi ou un
  courriel ne part plus, 2 = un réglage du poste ne s'enregistre plus, 1 = aucun effet. **Priorité** = usage (0 à 3) × gravité si absent au jour J (1 à 3) : P1 ≥ 6, P2 3 à 5, P3 1 à 2, P4 0. « — » : rien à faire (couvert ou sans objet).

## Bilan

| | Fichiers | couvert | partiel | absent | sans objet | % couvert (hors sans objet) |
|---|---|---|---|---|---|---|
| Endroits relevés | 86 | 54 | 13 | 0 | 19 | 80,6 % |

Avant le lot 6 : 50 couvert, 11 partiel, 7 absent, 18 sans objet (73,5 %). Rangement : 52 `a`, 0 `b`, 12 `c`, 22 `—`.

## Fichiers

| Fichier V3 | Pourquoi il est relevé | Statut | Ce qu'il fait de la V2 | Usage | Priorité | Rangement (lot 6) |
|---|---|---|---|---|---|---|
| Base/v2/bascule.sql | script de la base V2 | sans objet | `Base/v2/bascule.sql` : bascule de la numérotation d'un greffe vers la V3 (bêta) | au passage ou pendant la bêta | — | — |
| Base/v2/CHERCHER_NUMERO.sql | script de la base V2 | sans objet | `Base/v2/CHERCHER_NUMERO.sql` : corps posé dans la base V2 (bêta) | au passage ou pendant la bêta | — | — |
| Base/v2/echecs.sql | script de la base V2 | sans objet | `Base/v2/echecs.sql` : relevé des échecs de numérotation (lecture seule) | au passage ou pendant la bêta | — | — |
| Base/v2/fin-de-beta.sql | script de la base V2 | sans objet | `Base/v2/fin-de-beta.sql` : fin de la bêta : rend ses programmes à la V2 | au passage ou pendant la bêta | — | — |
| Base/v2/GENERER_NUMERO.sql | script de la base V2 | sans objet | `Base/v2/GENERER_NUMERO.sql` : corps posé dans la base V2 : la V2 demande ses numéros à la V3 (bêta) | au passage ou pendant la bêta | — | — |
| Base/v2/pont-v2.sql | script de la base V2 | sans objet | `Base/v2/pont-v2.sql` : pont côté V2 (schéma rigv3 de la base V2, bêta) | au passage ou pendant la bêta | — | — |
| Base/v2/pont-v3.sql | script de la base V2 | partiel | `Base/v2/pont-v3.sql` : pont côté V3 : chaque numéro attribué par la V3 est recopié dans la base V2, même transaction (NUM-006) ; à retirer (fin-de-beta.sql) avant de couper la base V2 | à chaque numéro attribué par la V3 | 9 (P1) | — |
| Base/v2/recopie-v2.sql | script de la base V2 | sans objet | `Base/v2/recopie-v2.sql` : préparation de la base V2 pour la recopie continue (gardée par le plan) | au passage ou pendant la bêta | — | — |
| Base/v2/releve-appelants.sql | script de la base V2 | sans objet | `Base/v2/releve-appelants.sql` : relevé des appelants de CHERCHER_NUMERO (lecture seule) | au passage ou pendant la bêta | — | — |
| Base/v2/RESTITUER_NUMERO.sql | script de la base V2 | sans objet | `Base/v2/RESTITUER_NUMERO.sql` : corps posé dans la base V2 (bêta) | au passage ou pendant la bêta | — | — |
| Base/v2/retour.sql | script de la base V2 | sans objet | `Base/v2/retour.sql` : retour arrière pendant la bêta (gardé par le plan) | au passage ou pendant la bêta | — | — |
| Contrats/Recopie/Historique.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | sans objet | `Contrats/Recopie/Historique.cs` : nom de la base V2 dans le contrat du retour arrière (coexistence gardée) | au passage ou pendant la bêta | — | — |
| Contrats/Socle/Greffes.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | sans objet | `Contrats/Socle/Greffes.cs` : nom de la base V2 dans la fiche greffe | au passage ou pendant la bêta | — | — |
| Pont/EcranActualites.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | couvert | `Pont/EcranActualites.cs` : COMMUN_RIG cité dans un texte : les actualités sont reprises dans la base du greffe | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Pont/EcransGeneres/Configurer.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | couvert | `Pont/EcransGeneres/Configurer.cs` : COMMUN_RIG cité dans les libellés d'exemple ; le catalogue des requêtes est repris au schéma commun | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Pont/InventaireTouchesV2.cs | nom *V2.cs | couvert | `Pont/InventaireTouchesV2.cs` : inventaire généré des raccourcis clavier de RIG v2 ; aucune base | à chaque geste ou lecture de l'écran qui l'appelle | — | — |
| Serveur/Numerotation/Series/FinitionV2.cs | nom *V2.cs | couvert | `Serveur/Numerotation/Series/FinitionV2.cs` : refait en V3 la finition des numéros que la DLL V2 faisait après GENERER_NUMERO ; n'ouvre pas la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Numerotation/Series/RepriseNumerotation.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | sans objet | `Serveur/Numerotation/Series/RepriseNumerotation.cs` : reprise des compteurs de la V2 (passage) | à chaque geste ou lecture de l'écran qui l'appelle | — | — |
| Serveur/Socle/Aiguillage/ModuleAiguillage.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | sans objet | `Serveur/Socle/Aiguillage/ModuleAiguillage.cs` : aiguillage V2/V3 des affaires pendant la bêta (RetourBeta) : coexistence gardée par le plan | à chaque geste ou lecture de l'écran qui l'appelle | — | — |
| Serveur/Socle/Comptes/RepriseDroits.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | sans objet | `Serveur/Socle/Comptes/RepriseDroits.cs` : reprise des comptes et droits depuis la base V2 (passage) | à chaque geste ou lecture de l'écran qui l'appelle | — | — |
| Serveur/Socle/Courriels/ValeursGreffe.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | couvert | `Serveur/Socle/Courriels/ValeursGreffe.cs` : lit INFO_GREFFE (adresses des courriels) et PARAM_EDITIONS (ville du tribunal) dans leur copie v2.* de la base V3 du greffe (lot 6) ; n'ouvre plus la base V2 ; joué sans elle par `tests/SansV2Check/Program.cs` | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/ApercuEtatV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/ApercuEtatV2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/ArticlesInscriptionV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/ArticlesInscriptionV2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/AudiencesV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/AudiencesV2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/AutresChiffresPcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/AutresChiffresPcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/BodaccV2.cs | nom *V2.cs | partiel | `Serveur/Socle/EcransGeneres/BodaccV2.cs` : pose l'annonce dans v2.BODACC de la base V3 ; l'envoi est le flux BODACC de RIG v2 (EdiBodacc, traitements.md) ; n'ouvre pas la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | 9 (P1) | c |
| Serveur/Socle/EcransGeneres/CasierEvenementPcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/CasierEvenementPcV2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/ChampsPcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/ChampsPcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/ContestationsCreancesV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/ContestationsCreancesV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/CourrierJudiciairePcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/CourrierJudiciairePcV2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/CreancesPcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/CreancesPcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/CreationPcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/CreationPcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/CreationV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/CreationV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/DepotsPcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/DepotsPcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/DepotsRcsV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/DepotsRcsV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/DestinataireDossierV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/DestinataireDossierV2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/DiffusionPcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/DiffusionPcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/DirigeantsPcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/DirigeantsPcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/DirigeantsV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/DirigeantsV2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/EcrivainRedactionEnMasse.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | couvert | `Serveur/Socle/EcransGeneres/EcrivainRedactionEnMasse.cs` : rend le numéro par num.Restituer de la V3 ; RESTITUER_NUMERO n'est cité que dans un message | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/EditionsEtatsV2.cs | nom *V2.cs | partiel | `Serveur/Socle/EcransGeneres/EditionsEtatsV2.cs` : pose les états Crystal ; la V3 les rend en tableau (ApercuEtatV2.cs), pas à la maquette ; n'ouvre pas la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | 9 (P1) | c |
| Serveur/Socle/EcransGeneres/EditionsEvenementV2.cs | nom *V2.cs | partiel | `Serveur/Socle/EcransGeneres/EditionsEvenementV2.cs` : pose les éditions d'événement ; fabriquées par le service d'édition de RIG v2 ; n'ouvre pas la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | 9 (P1) | c |
| Serveur/Socle/EcransGeneres/EditionsRcsV2.cs | nom *V2.cs | partiel | `Serveur/Socle/EcransGeneres/EditionsRcsV2.cs` : pose les éditions RCS ; fabriquées par le service d'édition de RIG v2, sauf la lettre d'envoi (LOT2_ENVOI_FORMA_RCS) et le certificat de dépôt des comptes (LOT2_CDCA_CERTIF_DEP) que la V3 fabrique depuis sa base (`Serveur/Socle/Editions/MoteurModelesHtml.cs`, `Serveur/Socle/Editions/FluxEditionsRcs.cs` ; lot 1 du plan-e9308773, banc `tests/EditionsCheck/ModelesHtml.cs` vert) ; reste à RIG v2 : le Kbis, la facture et les autres modèles posés ; n'ouvre pas la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | 9 (P1) | c |
| Serveur/Socle/EcransGeneres/EditionsV2.cs | nom *V2.cs | partiel | `Serveur/Socle/EcransGeneres/EditionsV2.cs` : pose les demandes d'édition (v2.DEMANDE_EDITION) ; le document est fabriqué par le service d'édition de RIG v2 (editions.md), sauf quatre modèles « RIG .html » (LOT2_ENVOI_FORMA_RCS, LOT2_CDCA_CERTIF_DEP, 3801_CODE_BARRE, 3801_DEPOT_PC) dont « Visualiser » rend le document fabriqué par la V3 depuis sa base quand RIG v2 ne l'a pas produit (`Serveur/Socle/Editions/MaquettesV3.cs`, lot 1 du plan-e9308773) ; reste à RIG v2 : l'extraction des données des 686 autres modèles HTML P1 (la fusion de 247 est prouvée identique au banc en série, editions.md), le passage en Word 97, la GED, l'impression et l'envoi ; n'ouvre pas la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | 9 (P1) | c |
| Serveur/Socle/EcransGeneres/ElementsActifsPcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/ElementsActifsPcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/EtablissementsPcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/EtablissementsPcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/EtapesInstanceV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/EtapesInstanceV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/EtapesMjudV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/EtapesMjudV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/EvenementsProcedureV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/EvenementsProcedureV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/EvenementsSaisisPcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/EvenementsSaisisPcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/FacturationV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/FacturationV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/FichesAudienceV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/FichesAudienceV2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/FichiersCreancesV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/FichiersCreancesV2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/FormaliteOfficeV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/FormaliteOfficeV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/IntervenantsPcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/IntervenantsPcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/MentionsOfficeV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/MentionsOfficeV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/MessagesBatchV2.cs | nom *V2.cs | partiel | `Serveur/Socle/EcransGeneres/MessagesBatchV2.cs` : le geste pose son message dans rec.FileMessageBatch de la base V3 (il ne s'arrête pas sans la V2) ; l'acheminement (réglage MessagesBatch:Acheminer, éteint par défaut) le range dans COMMUN_RIG.dbo.AMIMESSAGE pour KBisXML2PDF, le programme de RIG v2 qui recompose le Kbis XML : trou de traitements (c) | à chaque geste ou lecture de l'écran qui l'appelle | 9 (P1) | c |
| Serveur/Socle/EcransGeneres/MotsDirecteursPcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/MotsDirecteursPcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/MotsDirecteursV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/MotsDirecteursV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/OrganesEtapePcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/OrganesEtapePcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/PassageCfeV2.cs | nom *V2.cs | partiel | `Serveur/Socle/EcransGeneres/PassageCfeV2.cs` : pose le passage CFE d'une formalité ; l'envoi au guichet est un flux de RIG v2 ; n'ouvre pas la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | 9 (P1) | c |
| Serveur/Socle/EcransGeneres/RechercheSurveillancesV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/RechercheSurveillancesV2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/ReclamationRefusV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/ReclamationRefusV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/RegularisationInjonctionV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/RegularisationInjonctionV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/SauvegardeInstanceV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/SauvegardeInstanceV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/SignatureNf525V2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/SignatureNf525V2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/SuitePcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/SuitePcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/SuitesSuppressionPcV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/SuitesSuppressionPcV2.cs` : écrit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransGeneres/TitreExecutoireV2.cs | nom *V2.cs | partiel | `Serveur/Socle/EcransGeneres/TitreExecutoireV2.cs` : lit le PDF dans la base VidiGED du greffe (GED de RIG v2, catalogue commun.VIDIGED_BASE) | à chaque geste ou lecture de l'écran qui l'appelle | 6 (P1) | c |
| Serveur/Socle/EcransGeneres/VerrouDemandeV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransGeneres/VerrouDemandeV2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransMain/ControlesSaisieV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransMain/ControlesSaisieV2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransMain/DemandeClotureeV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransMain/DemandeClotureeV2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransMain/EcritureActivationScanner.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | couvert | `Serveur/Socle/EcransMain/EcritureActivationScanner.cs` : écrit SCANR_ENABLED dans v2.SCANNER de la base V3 seule (lot 6) ; la recopie (règle `Serveur/Recopie/ReglesParametresGreffe.cs`) le porte dans la base V2 tant qu'elle existe ; joué sans elle par `tests/SansV2Check/Program.cs` | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransMain/EcritureDeclarationImprimante.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | couvert | `Serveur/Socle/EcransMain/EcritureDeclarationImprimante.cs` : écrit la ligne dans v2.IMPRIMANTE_EDITION de la base V3 seule (lot 6) ; la recopie (règle `Serveur/Recopie/ReglesParametresGreffe.cs`) la crée dans la base V2 tant qu'elle existe ; joué sans elle par `tests/SansV2Check/Program.cs` | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransMain/EcritureDeclarationScanner.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | couvert | `Serveur/Socle/EcransMain/EcritureDeclarationScanner.cs` : écrit la ligne dans v2.SCANNER de la base V3 seule (lot 6) ; la recopie (règle `Serveur/Recopie/ReglesParametresGreffe.cs`) la crée dans la base V2, et y fait remonter les scanners que la numérisation de RIG v2 insère ; joué sans elle par `tests/SansV2Check/Program.cs` | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransMain/EcritureScannerDefaut.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | partiel | `Serveur/Socle/EcransMain/EcritureScannerDefaut.cs` : écrit le scanner choisi dans la fiche UTILISATEUR de la base V2, que seule la numérisation de RIG v2 lit (PROC_NUM, OPE_SCANNER.cs:178-183) : trou de traitements (c). Sans base V2 : 200, rien à écrire, le choix reste la préférence « Scanner » de l'agent dans la V3 (`tests/SansV2Check/Program.cs`) | à chaque geste ou lecture de l'écran qui l'appelle | 3 (P2) | c |
| Serveur/Socle/EcransMain/LectureScanners.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | partiel | `Serveur/Socle/EcransMain/LectureScanners.cs` : la liste des scanners se lit dans v2.SCANNER de la base V3 ; le scanner de la fiche UTILISATEUR (celui de la numérisation de RIG v2, c) se lit dans la base V2 : sans elle, aucun, la liste reste (`tests/SansV2Check/Program.cs`) | à chaque geste ou lecture de l'écran qui l'appelle | 3 (P2) | c |
| Serveur/Socle/EcransMain/LignesEditionV2.cs | nom *V2.cs | partiel | `Serveur/Socle/EcransMain/LignesEditionV2.cs` : pose les lignes d'édition lot 1 (v2.LIGNE_EDITION) ; imprimées par RIG v2 ; n'ouvre pas la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | 9 (P1) | c |
| Serveur/Socle/EcransMain/ListePreparatoireXmlV2.cs | nom *V2.cs | couvert | `Serveur/Socle/EcransMain/ListePreparatoireXmlV2.cs` : lit le schéma v2 de la base V3 (format de RIG v2 repris), sans ouvrir la base V2 | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/EcransMain/ModuleParametres.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | partiel | `Serveur/Socle/EcransMain/ModuleParametres.cs` : routes de l'écran Paramètres ; activer et déclarer n'écrivent plus que la base V3 (lot 6) ; seul le scanner de la fiche RIG v2 (lu et écrit pour la numérisation de RIG v2, c) nomme encore la base V2 ; l'écran marche sans elle (`tests/SansV2Check/Program.cs`) | à chaque geste ou lecture de l'écran qui l'appelle | 3 (P2) | c |
| Serveur/Socle/Greffes/BaseGreffe.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | sans objet | `Serveur/Socle/Greffes/BaseGreffe.cs` : création de la base V3 d'un greffe à partir de sa base V2 (passage) | à chaque geste ou lecture de l'écran qui l'appelle | — | — |
| Serveur/Socle/Greffes/CatalogueGreffes.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | sans objet | `Serveur/Socle/Greffes/CatalogueGreffes.cs` : porte d'ouverture de la base V2 en lecture seule (OuvrirBaseV2Async) ; depuis le lot 6, aucun appel à l'exécution (vérifié par `tests/SansV2Check/Program.cs`) : seule la reprise au passage (Outils/Passage/MoteurPassage.cs) s'en sert | à chaque geste ou lecture de l'écran qui l'appelle | — | — |
| Serveur/Socle/Greffes/LectureV2.cs | nom *V2.cs | couvert | `Serveur/Socle/Greffes/LectureV2.cs` : porte de lecture seule ; à l'exécution, les écrans ne lui passent que la base V3 (schéma v2 recopié) | à chaque geste ou lecture de l'écran qui l'appelle | — | a |
| Serveur/Socle/Greffes/RepriseCatalogue.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | sans objet | `Serveur/Socle/Greffes/RepriseCatalogue.cs` : reprise du catalogue des greffes depuis COMMUN_RIG.dbo.GREFFE (passage) | à chaque geste ou lecture de l'écran qui l'appelle | — | — |
| Serveur/Socle/RechercheNationale/VisibiliteNationale.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | couvert | `Serveur/Socle/RechercheNationale/VisibiliteNationale.cs` : se sert du NOM de la base V2 pour nommer le greffe dans l'index ; n'ouvre pas la base | à chaque geste ou lecture de l'écran qui l'appelle | — | — |
| Serveur/Socle/Supervision/Surveillant.cs | accès nommé à la V2 (BaseV2, COMMUN_RIG ou programme de numérotation V2) | sans objet | `Serveur/Socle/Supervision/Surveillant.cs` : compte les échecs de numérotation par base V2 (coexistence gardée) | à chaque geste ou lecture de l'écran qui l'appelle | — | — |

## Lot 6 — la V3 sans la base V2 du greffe (19/12/2026)

**Ce qui a changé.** Les sept endroits `absent` ne s'arrêtent plus sans la base V2 :

- **Courriels** (`Serveur/Socle/Courriels/ValeursGreffe.cs`) : les adresses (INFO_GREFFE) et la ville du tribunal (PARAM_EDITIONS) se lisent
  dans leur copie `v2.*` de la base V3, comme les autres écrans de la V3 les lisent déjà ; la base V2 n'est plus ouverte. Une base V3 pas
  encore transférée n'a pas ces tables : le manque le dit, le courriel part sans ces valeurs (comme la V2).
- **Paramètres** (`Serveur/Socle/EcransMain/EcritureActivationScanner.cs`, `EcritureDeclarationScanner.cs`,
  `EcritureDeclarationImprimante.cs`, `ModuleParametres.cs`) : activer un scanner, déclarer un scanner ou une imprimante n'écrivent plus
  que la base V3 ; ils écrivaient les deux bases et refusaient sans la V2. Tant que la base V2 existe, la **recopie** y porte ces lignes
  (règles de SCANNER et d'IMPRIMANTE_EDITION, `Serveur/Recopie/ReglesParametresGreffe.cs`) et fait remonter dans la V3 les scanners
  que la numérisation de RIG v2 insère d'elle-même.
- **Le scanner de la fiche UTILISATEUR** (`EcritureScannerDefaut.cs`, `LectureScanners.cs`) reste écrit et lu dans la base V2 : seule la
  numérisation de RIG v2 s'en sert (c). Sans base V2, la route rend 200, rien à écrire ; le choix de l'agent est sa préférence « Scanner »
  dans la V3.
- **Kbis XML** (`MessagesBatchV2.cs`) : le geste ne s'arrête pas sans la V2 (le message attend dans `rec.FileMessageBatch` de la base V3) ;
  c'est la recomposition par KBisXML2PDF, programme de RIG v2, qui manque (c).
- `CatalogueGreffes.OuvrirBaseV2Async` n'a plus d'appel à l'exécution : seule la reprise au passage (`Outils/Passage/MoteurPassage.cs`)
  l'utilise.

**La preuve.** `.	ests.ps1 SansV2` : le serveur en mémoire démarre avec la base V2 du greffe absente de l'instance (le catalogue la
nomme) ; Paramètres (liste, activer, déclarer scanner et imprimante, scanner de l'agent) et Messagerie (boîtes du greffe, aperçu d'un
modèle avec ville et greffier) marchent par leurs routes et par le pont de l'écran ; chaque refus a son jumeau accepté ; la base V2
n'existe toujours pas à la fin. Puis, une base V2 jetable à côté : la recopie porte dans la V2 ce que l'écran écrit dans la V3, et fait
remonter un scanner inséré par RIG v2. Enfin le banc confronte le code à la colonne « Rangement ». Les bancs des écrans touchés
(`EcransMainBaseCheck`, `SocleCourrielsCheck`) jouent le nouveau contrat ; `RecopieFichesCheck` et `RecopieRetourCheck` ne mettent en
service que les règles des tables qu'ils transfèrent.

**Trous de traitements relevés (c), pour le lot traitements et la re-mesure (lot 7).** Rien n'y est refait ici :

| Endroit | Programme de RIG v2 qui fait la suite | Ce qui manque sans RIG v2 |
|---|---|---|
| `EditionsV2.cs`, `EditionsEtatsV2.cs`, `EditionsEvenementV2.cs`, `EditionsRcsV2.cs`, `LignesEditionV2.cs` | service d'édition (éditions.md, lot 4) | le document n'est pas fabriqué -- sauf, depuis le lot 1 du plan-e9308773, quatre modèles HTML que la V3 fabrique de sa base et montre à « Visualiser » ; ces dépendances restent ouvertes : l'extraction des données des autres processus (EDIT_EPI hors 3801_CODE_BARRE, EDIT_DJ, EDIT_INS, EDIT_EP…), les DataMatrix, la mise en GED, l'impression et l'envoi des documents de la V3 |
| `BodaccV2.cs` | flux BODACC (EdiBodacc, traitements.md) | l'annonce ne part pas |
| `PassageCfeV2.cs` | flux du guichet des formalités | le passage CFE ne part pas |
| `MessagesBatchV2.cs` | KBisXML2PDF (file COMMUN_RIG.dbo.AMIMESSAGE) | le Kbis XML n'est pas recomposé |
| `TitreExecutoireV2.cs` | GED VidiGED (base à part, catalogue commun.VIDIGED_BASE) | l'ordonnance numérisée n'est lue que là |
| `EcritureScannerDefaut.cs`, `LectureScanners.cs`, `ModuleParametres.cs` | numérisation PROC_NUM (OPE_SCANNER.cs:178-183, fiche UTILISATEUR) | la V3 n'a pas de numérisation ; quand elle l'aura, elle prendra la préférence « Scanner » |

**Ce qui reste (hors de ce fichier).** (1) La règle de transfert définitive de SCANNER, IMPRIMANTE_EDITION et INFO_GREFFE est celle du
lot 5 (`ReglesLuesParLaV3`) ; PARAM_EDITIONS n'a pas de clé primaire dans RIG_DEV : il passe encore par une règle provisoire, que le feu
vert refuse -- sa règle est à écrire (reprise.md). (2) Les deux nouvelles règles de recopie n'entrent dans la recopie d'un greffe déjà en
service qu'à sa prochaine mise en service (`PontRecopie`), qui exige leurs deux tables suivies dans la base V2 (`Base\v2\recopie-v2.sql`).
(3) La reprise des préférences (`ReprisePreferences`) prend l'imprimante de la fiche UTILISATEUR mais pas son scanner (UTLST_SCANNER_DEFAUT) :
au jour J, un agent rechoisit son scanner une fois.
