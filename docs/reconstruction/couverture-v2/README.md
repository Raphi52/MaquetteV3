# Couverture de RIG v2 par la V3 — inventaire rejouable

Relevé du 19/12/2026 (lot 1 du plan-72560f4a « Finir la V3 pour couper la base V2 — première passe mesurée », fil conv-2849).
But : savoir, élément par élément, ce que la V3 doit encore faire pour qu'on puisse couper la base V2 d'un greffe au jour J.

## Les chiffres par famille

| Famille | Fichier | Éléments | couvert | partiel | absent | sans objet | % couvert (hors sans objet) |
|---|---|---|---|---|---|---|---|
| Écrans — codes PROC_ des sources | `ecrans.md` | 437 | 87 | 106 | 200 | 44 | **22,1 %** |
| Écrans — processus du catalogue sans code source | `ecrans.md` | 502 | 39 | 60 | 403 | 0 | **7,8 %** |
| Traitements — programmes des sources | `traitements.md` | 123 | 1 | 4 | 100 | 18 | **1,0 %** |
| Traitements — échanges par partenaire | `traitements.md` | 12 | 0 | 0 | 12 | 0 | **0,0 %** |
| Éditions — maquettes Crystal des sources | `editions.md` | 548 | 0 | 76 | 472 | 0 | **0,0 %** |
| Éditions — modèles MAQUETTE | `editions.md` | 1096 | 0 | 61 | 1035 | 0 | **0,0 %** |
| Éditions — codes lot 1 demandés depuis 2025 | `editions.md` | 58 | 0 | 9 | 49 | 0 | **0,0 %** |
| Reprise — tables de RIG_DEV | `reprise.md` | 863 | 47 | 815 | 0 | 1 | **5,5 %** |
| Dépendances à la base V2 | `dependances-v2.md` | 86 | 50 | 11 | 7 | 18 | **73,5 %** |

**3 725 éléments** au total. « couvert » est **mesuré, pas déclaré** : un écran l'est s'il est VERT au parcours complet de la V3
(`.\tests.ps1 ParcoursComplet`, tableau du 19/12/2026 03:41) ; un traitement ou une édition s'il est fait par la V3 elle-même ; une table si
sa règle de transfert est déclarée dans le code ; une dépendance si l'endroit vit sans la base V2. Chaque fichier de famille écrit sa
règle en tête. Les pourcentages sont donc des **planchers** : un écran porté sous un autre code est compté `partiel` (« à confirmer »)
tant qu'une preuve ne le dit pas couvert.

Lecture rapide : les **écrans** sont la famille la plus avancée (le cœur du greffe — formalités, DCA, judiciaire, procédures
collectives — est porté) ; **traitements, éditions et reprise** sont presque entièrement à faire : la V3 prépare les données au format
de RIG v2 et compte sur les programmes de RIG v2 pour fabriquer les documents et parler à l'extérieur.

## Les 10 trous les plus graves au jour J

Classés par gravité si la base V2 est coupée × usage mesuré sur RIG_DEV (copie de dev d'un greffe : ordre de grandeur).

1. **Aucun document n'est fabriqué par la V3** — `RIG_Service_Edition` (traitements.md, absent) ; éditions : 0 % couvert sur
   1 702 éléments (editions.md). La V3 pose les demandes d'édition, RIG v2 fabrique le document. Depuis 2025 sur RIG_DEV :
   factures `FACT_3_IMP` 72 117, Kbis `KBISXML_1_PDF` 38 905, lettres d'envoi RCS `LOT2_ENVOI_FORMA_RCS`
   33 957, certificats de dépôt des comptes `LOT2_CDCA_CERTIF_DEP` 32 168. Sans la V2 : plus
   de facture, de Kbis, de certificat ni de courrier.
2. **La numérotation de la V3 écrit dans la base V2** — `Base/v2/pont-v3.sql` (dependances-v2.md, partiel) : chaque numéro attribué
   ou rendu par la V3 est recopié dans `NUMERO_METIER` de la base V2 par déclencheur, dans la même transaction. Base V2 coupée sans
   retirer ce pont (`Base/v2/fin-de-beta.sql`) = plus aucun numéro (dossier, demande, facture) dans la V3.
3. **BODACC** — `EdiBodacc`, `EdiInfogBodacc` (traitements.md, absents) : 55 988 annonces envoyées depuis 2025 (table BODACC).
   La V3 pose l'annonce (`Serveur/Socle/EcransGeneres/BodaccV2.cs`), personne ne l'envoie sans RIG v2.
4. **INPI / RNE** — `EdiImrINPI` (transmission des actes au RNCS : 25 879 depuis 2025), `EdiCfe` et
   `EdiLiasseCfe` (liasses du guichet unique : 37 358 depuis 2025), absents (traitements.md).
5. **LRAR électroniques** — échange « LRAR électroniques » (traitements.md, absent) : 181 298 envois depuis 2025
   (LRAR_DEMAT) ; convocations, notifications et relances partent par là.
6. **Réception des dépôts dématérialisés** — `EdiDematDCA` (23 804 comptes annuels depuis 2025), `EdiNotification`,
   `EdiAJMJ`, `EdiDematPjControle` (traitements.md, absents) : la V3 lit les demandes DCADEMAT déjà intégrées, elle ne les reçoit pas.
7. **Commandes web Infogreffe** — `EdiCmdWeb` (traitements.md, partiel) et `CMD_WEB` (ecrans.md, partiel) : 27 557 commandes
   depuis 2025 ; la V3 les traite et les valide, la réception du flux reste à RIG v2.
8. **Reprise : 815 tables sur 863 sans règle définitive** (reprise.md, partiel) — le feu vert du jour J les refuse ; dont
   `ARTICLE_UTILISE` (7 356 656 lignes), `GED_RIG` (6 814 427), `LIGNE_EDITION` (6 648 640),
   `DEMANDE_EDITION` (4 304 159).
9. **Écrans de saisie encore absents** (ecrans.md) — `INS_M` inscriptions en masse (8 557 demandes depuis 2025), `MD1`
   modification d'une société civile (5 646), `PROC_MDEMANDE` modifier une demande (5 289), `D1` immatriculation
   d'une société civile (1 626, relevé terrain), `ROF` radiation d'office (2 123).
10. **La V3 ouvre la base V2 ou la base commune de RIG v2 à l'exécution** (dependances-v2.md, absents) —
   `Serveur/Socle/Courriels/ValeursGreffe.cs` lit `INFO_GREFFE` dans la base V2 pour les courriels ; `Serveur/Socle/EcransGeneres/MessagesBatchV2.cs`
   écrit `COMMUN_RIG.dbo.AMIMESSAGE` pour faire régénérer les Kbis ; les scanners et imprimantes de l'écran Paramètres
   (`Serveur/Socle/EcransMain/EcritureScannerDefaut.cs` et voisins) s'écrivent dans la base V2.

## Rejouer

- `.\tests.ps1 CouvertureV2` : refait le relevé des sources V2 (`D:\RigApplication\Source`, ou `RIGV2_SOURCES`) et des endroits de
  la V3 qui touchent la V2, relit les règles de transfert déclarées, et rougit (code 1) si un élément manque à l'inventaire ou si une
  ligne `couvert` cite un fichier V3 qui n'existe pas. Il imprime la **mesure** par famille (re-mesure du lot 7).
  Contre-épreuve du 19/12/2026 : une ligne retirée de `ecrans.md` → rouge (code 1) ; remise → vert (code 0).
- Un lot qui comble un trou met à jour **sa** ligne dans **son** fichier de famille (statut, preuve), jamais ce README : le lot 7
  reprend les chiffres de la mesure du banc.
- Les volumes d'usage viennent de RIG_DEV (SQL-DEV\DEV, lecture seule, 19/12/2026) : `DEMANDE` groupée par `DMND_CODE_PROSS` ;
  `DEMANDE_EDITION` par `DMND_CODE_MAQUETTE` ; `PROCESSUS_ET_FONCTIONALITE` et `MENU_SOUSMENU_PROCESSUS` ; `MAQUETTE` ; `sys.tables` et
  `sys.partitions` pour les volumes ; tables d'échange (BODACC, INPI_TRANS_DEPOT_IMR, DEMAT_*, LRAR_DEMAT, EDI_*…) pour la dernière date et
  le compte depuis le 01/01/2025. Le relevé terrain est `docs/reconstruction/operations-terrain.md` (02/12/2026).
