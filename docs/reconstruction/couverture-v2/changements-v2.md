# Ce que RIG v2 a changé du 31/08/2026 à la version 2026.6.6

RIG v2 a continué d'avancer pendant que la V3 le recopiait. Ce fichier dit, élément par élément, ce qui a changé et ce qu'il reste à reprendre. Lot 22 du plan-30d57fd7, 31/12/2026.

- **D'où à où** : commit `4a58b08a6` (31/08/2026, l'ancienne référence) jusqu'au tag `Release/2026.6.6` (29/12/2026, `db8d8a8a0`) ; 731 commits hors réunions de branches.
- **Lignes changées** : lignes de code ajoutées et retirées, espaces ignorés, dans le dossier de l'écran (`git diff -w`). Les commits du passage à .NET 4.8 (840334dcb, 135830fdd, 3fbc5f7d7) ne sont pas cités.
- **Tri** : « à porter » = la V3 suit encore l'ancienne règle, ou le contrôle est à faire ; « déjà dans la V3 » = le fichier cité le fait ; « sans effet » = l'agent ne voit rien.
- **Conséquence** : un élément « couvert » qui a un « à porter » est repassé « partiel » dans `ecrans.md`, `editions.md` ou `traitements.md`.
- **Tous les commits d'un élément** : `git -C D:\Temp\rig-v2.git log --no-merges 4a58b08a6..Release/2026.6.6 -- <dossier>` (copie sans dossier de travail, tirée du tag ; `D:\RigApplication` n'est jamais touché).
- **Refaire à la prochaine version** : `CouvertureV2Check` imprime la version lue et signale un tag `Release/` plus récent.

## Avant et après

Greffe 3801, demandes et éditions de RIG_DEV depuis 2025, `avancement.py --usage` (31/12/2026). « Terminé » pèse chaque ligne « couvert » par son usage.

| | Avant le lot | Lignes manquantes ajoutées | Après le tri de ce fichier |
|---|---|---|---|
| Écrans terminés | 92,8 % | 90,3 % | **47,8 %** (51,2 % commencés, 1,0 % pas faits) |
| Documents terminés | 98,4 % | 98,4 % | **84,5 %** (15,3 % commencés, 0,2 % pas faits) |
| Échanges terminés | 100 % | 100 % | **87,5 %** (12,5 % commencés) |
| Demandes sans ligne d'inventaire | 3,4 % (43 codes) | 0,02 % (85 demandes sans code) | 0,02 % |

Après le lot 23 (31/12/2026) : écrans terminés **50,5 %** (48,5 % commencés, 1,0 % pas faits), contre 47,7 % juste avant. Repassent « couvert » les six écrans déjà tirés au sort à 90 % et dont le changement n'est qu'un chemin de plus (radiation, renouvellement et correction d'inscription, immatriculations A1_C et B1_C, INS_S). Dépôts d'actes, de comptes, de procédure en masse, saisie d'inscription et relances restent « partiel » : leur tirage est sous 90 % ou à refaire (lot 37).

Après le lot 24 (01/01/2027) : aucune ligne « à porter » ne reste au numéro 24. Écrans terminés **55,8 %** contre 50,5 % au départ du lot (43,4 % commencés, 0,8 % pas faits). Repassent « couvert » PROC_INTEGCREANCE et PROC_MJUDS (18 demandes sur 20 sans écart), et le document SURV_REGUL_123100 (10 sur 10). PROC_ORDOSIGN, PROC_FACTURE et PROC_RETOURLRAR restent « partiel » : sous 90 %, leurs écarts sont nommés dans `tirages-lot24.md`. Les autres écrans du lot ont leurs règles reprises et jouées au banc, mais aucune comparaison neuve à RIG v2 : ils restent « partiel » aussi.

Après le lot 25 (01/01/2027) : écrans terminés **56,1 %** contre 55,8 % au départ du lot (43,1 % commencés, 0,8 % pas faits) ; documents pas faits 0,7 % contre 1,6 %. PROC_ORDOTPG passe « couvert » (18 demandes sur 20). PROC_FIMP (0 sur 20, un réglage du greffe changé depuis) et PROC_GPCCP (5 sur 17) sont portés mais restent « partiel » : `tirages-lot25.md`. Restent « à porter » au numéro 25 : fiche client, solde du compte dans la procédure, maquettes du Trésor propres à un greffe.

La baisse ne dit pas que ces écrans ne marchent plus : elle dit que RIG v2 en fait désormais plus qu'eux. Dépôts de comptes, ordonnances à signer, modification d'affaire, contestations de créances et factures en font l'essentiel. Côté documents, c'est la seule facture (FACT_3_IMP).

## 1. Écrans « couvert » qui ont changé d'au moins 20 lignes (36 ; à porter : 18)

| Élément | Statut avant | Lignes changées | Commits et tickets | Ce qui change pour l'agent | Tri | Preuve ou raison | Lot |
|---|---|---|---|---|---|---|---|
| PROC_DCA | couvert | 3763 | #1020 #1177 #1630 #2439 #2593 #2616 #2694 #2782 #2783 — 12571700a, 81b72bcb9, 003f11a33 et 15 autres | Valide un dépôt sans défaut en un geste (« validation rapide »), passe au dépôt suivant par « Prochaine démat », voit l'avis de l'analyse automatique ; l'encaissement et le client d'une injonction vont sur l'affaire de l'injonction. | déjà dans la V3 | La validation rapide passe par `Serveur/Socle/EcransGeneres/ValidationRapideDca.cs`, l'injonction garde son client et son affaire par `Serveur/Socle/EcransGeneres/ClientInjonctionDca.cs`, le courriel de refus par `Serveur/Socle/EcransGeneres/EcrivainComptesAnnuels.cs`. L'avis de l'analyse automatique est suivi à part (BatchIA et ETP_IA_DCA, plus bas). | 23 |
| PROC_RELCLI | couvert | 2963 | #1752 #2663 #2700 #2951 — 091c503d4, 619298229, 20c4774b4 et 5 autres | Un client « Divers » a son type et sa maquette de relevé ; le commentaire d'un encaissement s'imprime sur le relevé. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/LecteurRelevesClients.cs`, `Pont/EcransGeneres/ExpressoClients.cs` : type « Divers » cherché et relevé. Écarté : le commentaire d'encaissement et la maquette propre aux clients divers ne s'impriment que si le greffe a posé leur réglage ou leur modèle, qu'aucun n'a dans RIG_DEV. | 24 |
| PROC_GCOM | couvert | 2722 | #1278 #1288 #1294 #1419 #1420 #1447 #1541 #1668 #1669 #1863 #1902 #1982 #2303 #2493 #2555 #2557 #2680 #2685 #2740 #2946 #2962 #3042 #3043 #3044 #3058 #3059 #3065 #3102 — efb849cf9, 3d29fb552, 5712ae609 et 24 autres | Ouvre le document PDF d'une facture depuis la gestion commerciale ; une catégorie d'article inconnue est refusée. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/GestesGestionCommerciale.cs` : ouvre le document de la facture, refacture à un autre client ou sur d'autres articles ; `Serveur/Socle/EcransGeneres/LecteurEncaissementsExpresso.cs` : une catégorie inconnue est refusée ; `Serveur/Socle/EcransGeneres/NumeroInstanceSaisi.cs` : recherche par numéro d'instance. Écart nommé : une demande à plusieurs factures ouvre le document de la demande. Les corrections de vitesse et de plantage de la fenêtre (#2946 #2740 #2557 #2555) sont sans effet. | 24 |
| PROC_VDOSSIER | couvert | 2614 | #694 #1038 — 26bec17aa, 099f695fb, 0180173c5 et 40 autres | Les formalités refusées se voient dans l'arbre du dossier, les pièces ajoutées à un dépôt ou une inscription aussi, avec « Pièce non diffusable » ; les éditions sont regroupées. | déjà dans la V3 | `Serveur/Socle/EcransMain/LecturePiecesDossier.cs` : formalités refusées, pièces ajoutées et « Pièce non diffusable ». | 23 |
| PROC_RETOURLRAR | couvert | 2434 | #2397 #2404 #2986 — 576fcab12, 42e4e6bbe, 0f5aebfec et 7 autres | Un seul écran pour les recommandés papier et électroniques, avec saisie à la main d'un retour. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainRetoursLrar.cs:48`, `Serveur/Socle/EcransGeneres/EcrivainRetourNotificationDemat.cs:248` et `:386`. | — |
| PROC_FACTURE | couvert | 1699 | #1294 #1405 #1408 #1625 #2074 #2450 #2680 #2878 #2961 #3017 — 18a110b93, 5f2ca81c7, 466d6541d et 17 autres | L'article saisi prend tout seul le tarif de l'année ; le payeur est verrouillé si une ordonnance au Trésor est en cours ; le client reste modifiable tant que la facture n'a pas de numéro ; le trop-perçu d'un encaissement est repris. | déjà dans la V3 | `Serveur/Socle/EcransMain/EcritureFactures.cs` : tarif de l'année de l'affaire, payeur verrouillé par une ordonnance au Trésor en cours, facture dans une nouvelle affaire, édition demandée. `Serveur/Socle/EcransGeneres/RepriseEncaissementV2.cs` : trop-perçu repris. Le client restait déjà modifiable tant que la facture n'a pas de numéro. | 24 |
| PROC_GESTEMAIL | couvert | 1236 | #1288 #3053 — 66dacee95, ebf0aff03, 4dedbda73 et 22 autres | Rédige un courriel avec mise en forme, signature, logo du greffe et aperçu. | déjà dans la V3 | `Serveur/Socle/Courriels/GestionCourriels.cs:19`, `Pont/EcranMessagerie.cs`. | — |
| PROC_COURRIER | couvert | 1205 | #2397 #2561 #2564 — 0f5aebfec, 323771ba8, 2caee92a8 et 2 autres | Coche plusieurs courriers d'un coup, choisit la lettre recommandée électronique, facture par un bouton ; une adresse à l'étranger est refusée pour ce mode. | déjà dans la V3 | `Serveur/Socle/Courriers/CourriersDuDossier.cs`, `Pont/PlanTravailActions.cs` : plusieurs courriers cochés, recommandé électronique si MODE_ENVOI_LRAR_ACTIF le permet, adresse à l'étranger refusée pour ce mode. Écarté : le bouton de facturation, 0 facture sur 10 870 demandes de courrier depuis 2020. Écart nommé : le représentant légal n'est pas proposé comme destinataire. | 24 |
| PROC_MJUDS | couvert | 1042 | #439 — 09dd0fd74, 58318923e, f24a32c6d et 3 autres | Une case met la copie exécutoire au premier demandeur dès la mise au point ; les décisions se facturent en masse. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EtapesInstanceV2.cs`, `Serveur/Import/ReglesInstances.cs`, `Base/migrations/PCOL-224_copie-executoire-par-type-de-decision.sql` : copie exécutoire au premier demandeur. Facturation en masse déjà là : `Serveur/Socle/EcransGeneres/EcrivainRetourAudience.cs`. | 24 |
| PROC_ORDOSIGN | couvert | 776 | #1288 #1294 #1849 #2950 #2987 — 5c5ae8b3f, 7547dc236, 2f7d6c023 et 4 autres | Une ordonnance au Trésor signée donne aussi sa copie certifiée conforme ; le titre du signataire s'accorde. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainOrdonnancesASigner.cs` : la copie certifiée conforme suit l'ordonnance au Trésor signée. Le titre du signataire (#1849) est l'affaire du document. Écart nommé : les totaux de la taxe ne sont pas recalculés à la signature. | 24 |
| PROC_CINS | couvert | 682 | #694 #892 — 3fdc1e5aa, 6a7e4b141 | Reprend la demande d'inscription arrivée d'Infogreffe (registre des sûretés mobilières) avec ses pièces, la valide ou la refuse avec un motif. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/DemandeInscriptionV2.cs`, `Serveur/Socle/EcransGeneres/DemandeRsmV2.cs`, `Serveur/Socle/EcransGeneres/EcrivainInscriptionsEndettement.cs` : la demande reçue s'ouvre avec ses pièces, se valide, se réclame ou se refuse avec un motif. Son arrivée depuis Infogreffe est suivie à part (EdiRsm). | 23 |
| PROC_RADINS | couvert | 667 | #694 #892 — 26fd694da, 972510cda, c1135e89c et 3 autres | Radie une inscription à partir de la demande arrivée d'Infogreffe ; dit si le numéro d'inscription est introuvable. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainRadiationInscription.cs` : reprend la demande reçue et nomme un numéro d'inscription introuvable. | 23 |
| PROC_REN | couvert | 598 | #694 #892 — 9d64bf360, ee7b38609, 26fd694da et 4 autres | Renouvelle une inscription à partir de la demande arrivée d'Infogreffe. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainRenouvellementInscription.cs` : reprend la demande reçue. | 23 |
| PROC_MMA | couvert | 595 | #694 #892 #2957 — 9d64bf360, ee7b38609, 26fd694da et 5 autres | Inscrit une mention à partir de la demande arrivée d'Infogreffe ; un acte ajouté est rattaché à la mention, plus à l'inscription. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainMentionsEnMarge.cs` : reprend la demande reçue ; l'acte ajouté est rattaché à la mention. | 23 |
| PROC_ARTICLE | couvert | 414 | 02b17f586, d064ab2e8, 92f09be3a et 1 autre | Crée aussi les charges (Bodacc, INPI, débours) et leurs versions de tarif ; les titres peuvent porter un prix. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainArticles.Charges.cs`, `Serveur/Socle/EcransGeneres/LecteurArticles.cs`, `Pont/EcransGeneres/Expresso.cs` : charges Bodacc, INPI et débours, leurs versions de tarif, titres avec prix. | 24 |
| PROC_GESTMODEPAIEMENT | couvert | 402 | #2638 — 66a55d5c4, 51a18dcad | Filtre par état et par type, voit combien de fois un mode de paiement a servi et entre quelles dates. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/LecteurModesPaiement.cs` : filtres par état et par type, nombre d'utilisations, première et dernière date. | 24 |
| PROC_RSURV | couvert | 402 | #1020 — cb85a5b47, 42a71fe7f, dab70e8d7 et 9 autres | Peut écarter d'une relance les dossiers en redressement ou en plan ; les éditions suivent le réglage du groupe. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/RechercheSurveillancesV2.cs` : réglage ExclureDossierEnRjOuPlan lu dans la base du greffe. | 23 |
| PROC_REMBANQ | couvert | 384 | #2585 #2848 — 6f195aa8f, 324f39471, 7b2dfda08 et 4 autres | Choisit une remise dans la liste de la période ; les encaissements ignorés sont signalés ; montant et banque sont figés une fois remis. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/LecteurRemisesBanque.cs`, `Serveur/Socle/EcransGeneres/EcrivainRemisesBanque.cs` : remises de la période en liste, encaissements ignorés nommés. Le verrou est sans objet : la V3 ne modifie pas une remise faite. | 24 |
| PROC_ENCAISS | couvert | 187 | #1992 #2589 #2680 #3042 #3043 #3044 #3058 #3059 #3065 #3102 — efb849cf9, 992aedaa8, 664a3f120 et 3 autres | Le payeur proposé est le tiers payeur de la procédure ; un reçu peut être porté par une demande. | déjà dans la V3 | `Serveur/Socle/EcransMain/EcritureEncaissements.cs`, `Serveur/Socle/EcransMain/LectureEncaissements.cs` : tiers payeur de la procédure proposé, client de procédure accepté. La V3 créait déjà une demande par encaissement. | 24 |
| PROC_DAS | couvert | 168 | #1452 #2375 #2439 #3204 — a5d9b739c, 9f9c85d53, 263530c2d et 7 autres | Un dépôt annoncé confidentiel pays par pays sans sa pièce est refusé ; les annonces payées à l'INPI ne coûtent rien au greffe. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainDepotsActes.cs` : l'absence de la pièce PJ_253 est signalée comme dans RIG v2 ; plusieurs motifs, frais et courriel d'une réclamation de l'INPI, réclamation d'un flux facturée sans affranchissement. | 23 |
| PROC_DEMANDE | couvert | 151 | #694 #892 #1177 #1294 #1902 #2303 — 51869b976, a714071a0, c1135e89c et 6 autres | Les dépôts en attente d'analyse sont masqués, « Validée (auto) » et « Validée (en masse) » se distinguent, la facture s'ouvre depuis la demande. | à porter | Aucun de ces états ni ce geste dans l'écran des demandes V3. | 42 |
| PROC_RECHENC | couvert | 145 | #1570 #2680 — 992aedaa8, e1174465b, 51a18dcad et 2 autres | Une colonne « Instance », un total général, des montants calculables dans Excel ; un encaissement rattaché ou certifié ne se supprime plus. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/LecteurEncaissements.cs` : colonne « Instance », total général, montants en nombres dans Excel. Le refus de suppression est sans objet : la V3 ne supprime aucun encaissement. | 24 |
| PROC_GCONV | couvert | 138 | 258e454af, 7507b9575, 42a71fe7f et 2 autres | Les affaires retirées du rôle sont masquées par défaut et signalées ; la copie conforme part au coffre-fort. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/LecteurConvocations.cs`, `Serveur/Socle/EcransGeneres/EcrivainConvocations.cs`, `Pont/EcransGeneres/Surveiller.cs` : affaires retirées du rôle masquées et signalées, copie conforme au coffre-fort. | 24 |
| PROC_CLOT | couvert | 119 | #315 #316 — 3341b79a3, 7bea7f135 | Une colonne donne le juge-commissaire de chaque procédure à clôturer. | déjà dans la V3 | `Serveur/Socle/EcransMain/LectureCloture.cs` : le juge-commissaire de chaque procédure est en colonne. Choix par liquidateur déjà là : `Pont/EcranClotureBase.cs:33`. | 24 |
| PROC_INTEGCREANCE | couvert | 86 | #1666 #1840 #1841 #1892 #2019 — 85fd7fad9, ee675253d, e67f1898c et 3 autres | Est averti d'une civilité inconnue ; le client de la procédure est posé sur l'affaire ; le nom s'écrit « demandeur # défendeur ». | déjà dans la V3 | `Serveur/Socle/EcransGeneres/ContestationsCreancesV2.cs`, `Serveur/Socle/EcransGeneres/EcrivainIntegrationCreances.cs` : civilité inconnue annoncée, client de la procédure sur l'affaire, nom « demandeur # défendeur ». | 24 |
| PROC_DEPPCM | couvert | 84 | #1893 — 3d0464768, 51a18dcad, c84fd73bb | Est arrêté si « facturer » est coché alors que le client de la procédure est en sommeil, bloqué ou introuvable. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainDepotsPcEnMasse.cs` : le client en sommeil, bloqué ou introuvable arrête le lot. | 24 |
| PROC_SURV | couvert | 79 | #2404 — 42e4e6bbe, 42a71fe7f, c0834c64c et 4 autres | Lance les radiations et mentions d'office depuis la console, avec les réglages de radiation et la procédure sans relance. | déjà dans la V3 | `Pont/EcransGeneres/Surveillances.cs`, `Serveur/Socle/EcransGeneres/MotifsSurveillances.cs`, `Serveur/Socle/EcransGeneres/ReglagesSurveillances.cs`, `Serveur/Socle/EcransGeneres/LecteurSurveillancesDossiers.cs` : radiations et mentions d'office depuis la console. | 23 |
| PROC_DOC_DEMAT | couvert | 67 | #694 #892 — 3fdc1e5aa, 6a7e4b141 | Les pièces des demandes d'inscription reçues d'Infogreffe s'ouvrent ici aussi. | déjà dans la V3 | `Serveur/Socle/EcransMain/LectureDocDemat.cs`. | 23 |
| PROC_XXINS | couvert | 66 | c9211a685 | Supprimer une inscription rend son numéro à l'année du numéro, avec un avertissement. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainSuppressionInscription.cs` : le numéro est rendu à l'année qu'il porte, avec un avertissement. | 23 |
| PROC_ISURV | couvert | 56 | af680e6dd, fe9cfaa97, 75d88dd9c et 3 autres | Un dossier bloqué est écarté ; l'ordonnance n'est pas imprimée si le juge signe à l'écran ; la facture ne se fait que si « Facturer » est coché. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/InjonctionsIsurv.cs`. | 23 |
| PROC_PARAMEXPRESSO | couvert | 50 | #1288 #1849 — b059871fe, 51a18dcad, 9ad513147 | Le signataire des ordonnances au Trésor et « signer » pour le juge-commissaire ne se règlent plus ici. | à porter | `Serveur/Socle/EcransGeneres/LecteurFacturationExpresso.cs:71` et `:94` les gardent. | 25 |
| PROC_PARAM | couvert | 42 | #1457 #1899 — 20f31e8c2, b0bdcbb99, 50114af5b et 2 autres | Règle ici le lien du procès-verbal d'audience et la facturation en masse ; l'onglet des ordonnances au Trésor se lit seulement. | à porter | Réglages PVAUD_LIEN_GED et MJUDS_FACTURATION_MASSE absents de l'écran. | 42 |
| PROC_IPSUIVI | couvert | 35 | #1278 — a183b0352, 943bc5de5 | Un chèque annulé à 0 € ne repart plus en double, sans numéro d'affaire, dans la remise en banque. | sans effet | La V3 n'écrit aucun encaissement depuis cet écran (`Serveur/Socle/EcransGeneres/EcrivainSuiviIp.cs`). | — |
| PROC_EDT_DIFF | couvert | 31 | 51a18dcad, fc8d24348, 772f80f8c | La file réservée à Amitel ne se clôture que par Amitel et ne sort jamais sur l'imprimante du greffe. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainEditionsDifferees.cs`, RefusFileAmitelAsync (lot 26). | — |
| PROC_ACTREJ_CMD_WEB | couvert | 28 | e3b78b4da, 51a18dcad | Le refus d'une pièce part à Infogreffe. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainActesWebNonTransmis.cs`, `Serveur/Socle/Echanges/InfogreffeAnnulation.cs` : l'annulation est préparée et part par l'échange Infogreffe, éteint par défaut. | 23 |
| PROC_IPE | couvert | 20 | 3c1e92d2d | Rien de visible. | sans effet | Noms internes de deux types changés (suffixe `_ip`), même contenu. | — |

## 2. Écrans « couvert » qui ont changé de moins de 20 lignes (11 ; à porter : 1)

| Élément | Statut avant | Lignes changées | Commits et tickets | Ce qui change pour l'agent | Tri | Preuve ou raison | Lot |
|---|---|---|---|---|---|---|---|
| PROC_COFFRE_FORT | couvert | 10 | 38f9c94a3 | La recherche ne mêle plus les dépôts d'un évènement et d'une décision qui portent le même numéro. | déjà dans la V3 | La V3 part du dépôt lui-même et affiche son type : `Serveur/Socle/EcransMain/LectureCoffreFort.cs:41`. | — |
| PROC_MPCS | couvert | 8 | #1904 — e3f6c5f68 | L'extrait de jugement porte le numéro de l'évènement quand le greffe l'édite depuis l'évènement. | à porter | Réglage EXTR_JGT_MPCS non lu : il ne sert qu'à l'évènement d'une seule affaire (OPE_PC_LIVAUD.cs:2014-2031), que la V3 ouvre par l'écran du lot 30. | 30 |
| PROC_GEDJUD | couvert | 7 | #2180 — e96ec1bd7 | Rien de visible. | sans effet | Ordre d'affichage d'un composant de la fenêtre de RIG v2. | — |
| PROC_GCLIENT | couvert | 5 | #1288 — 51a18dcad, 9ad513147 | Rien de visible sur un numéro de rôle bien écrit. | sans effet | Seule la lecture interne du nombre change ; même recherche. | — |
| PROC_CONTROLE_VIDIGED | couvert | 3 | 41482b467 | Les pièces ajoutées aux dépôts et aux inscriptions ne sont plus signalées à tort comme orphelines. | sans effet | La V3 affiche les anomalies que le contrôle de RIG v2 a déjà écrites (`Serveur/Socle/EcransMain/LectureControleVidiged.cs`) : corrigé dans RIG v2, le résultat l'est aussi dans la V3. | 23 |
| PROC_VINS | couvert | 1 | #2956 — 71f29eed2 | Un bouton rouvre une consultation sans quitter l'écran. | sans effet | La recherche de la V3 se relance sur place, sans rouvrir l'écran. | — |
| PROC_XINS | couvert | 3 | 51a18dcad, b890f97a7 | La date de la mention s'affiche ; un acte ajouté à une mention lui est rattaché. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainMentionsEnMarge.cs` : même rattachement de l'acte à la mention que PROC_MMA. | 23 |
| PROC_DBEN | couvert | 3 | c0834c64c, 51a18dcad | Rien de visible. | sans effet | Enregistrement rendu explicite dans le code ; mêmes données écrites. | — |
| PROC_MDIL | couvert | 1 | e37a763be | Supprimer une diligence ne tente plus de supprimer deux fois sa formalité. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainDiligencesRcs.cs:242` ne la supprime qu'une fois, et la garde si elle porte d'autres diligences. | — |
| PROC_RETAUD | couvert | 2 | #439 #1904 #2370 — fdacb2020, 09dd0fd74, 58318923e et 5 autres | Rien de visible. | sans effet | Une entrée de menu retirée, que la V3 n'a jamais eue. | — |
| PROC_MODCREANCE | couvert | 0 | #1841 — e67f1898c | La liste se recharge après une correction. | déjà dans la V3 | La V3 relit sa liste après chaque geste. | — |

## 3. Écrans « partiel » qui ont changé (28 ; à porter : 20)

| Élément | Statut avant | Lignes changées | Commits et tickets | Ce qui change pour l'agent | Tri | Preuve ou raison | Lot |
|---|---|---|---|---|---|---|---|
| PROC_ORDOTPG | partiel | 14826 | #1288 #1609 #1625 #1667 #1849 #2014 #2427 #2680 #2877 #2892 #2949 #2950 #2984 — 1a6dd2056, 7547dc236, 92572d9d5 et 24 autres | Nouvel écran des ordonnances au Trésor : totaux, Excel, annulation qui garde la procédure, signataire choisi, état Chorus, courriers par la file d'Amitel. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainDemandesTresor.cs` ; 18 demandes sur 20 (`tirages-lot25.md`). | 25 |
| PROC_FIMP | partiel | 14080 | #1668 #2686 #2853 #2888 #2934 #2945 #2949 #2958 #3103 — 16d8d8eaa, 3c2415224, 536d69f3c et 8 autres | Relance des impayés refaite : colonne « Abrégé client », mode Créances, logo dans le courriel, format de la plieuse. | à porter | Campagne, frais, courriel, perte et historique portés (lot 25) ; restent l'état récapitulatif, le destinataire de remplacement et la mesure (`tirages-lot25.md`). | 25 |
| PROC_GPCCP | partiel | 12412 | #1669 #2685 #2853 #2888 #2959 #2991 #3017 #3042 #3043 #3044 #3058 #3059 #3065 #3102 — efb849cf9, 2e0ea505b, 5f2ca81c7 et 5 autres | Comptes des procédures refaits : provisions, fiches regroupées, relevés. | à porter | Provisions, pertes et profits, relevés et détail portés (lot 25) ; restent le courriel, et 5 demandes sur 17 seulement (`tirages-lot25.md`). | 25 |
| PROC_CERTIF | partiel | 3976 | #1294 — 3ea0e5656, eb334c5e3, 2f7d6c023 | Écran de la certification des encaissements (NF525). | à porter | Règles déjà dans `Serveur/Socle/Certification` ; l'écran a été retiré de la V3 à la demande de l'utilisateur. | 42 |
| PROC_FSTAT | partiel | 3745 | #2252 #2253 #2286 — e4f8a0659, 4a2673777 | Tableau de bord des factures, avec sa tuile à l'accueil. | à porter | Le tableau de bord n'existe pas dans la V3. | 42 |
| PROC_SURVBOD | partiel | 1980 | #256 — 71d7c45e8, 15a8f8506, feb9a9723 et 3 autres | Les annonces suspendues ont leur vue ; les annonces payées à l'INPI sont reconnues. | à porter | Vue des suspendues absente. | 42 |
| PROC_CJNREJ | partiel | 1464 | #252 #1038 — f903fdeb8, 340f7cd74 | Un rejet du casier se corrige et repart depuis l'écran. | déjà dans la V3 | `Serveur/Socle/Echanges/CasierDossierNumerique.cs`, `Serveur/Socle/Echanges/CasierJudiciaireNational.cs`. | — |
| PROC_ACCUEIL | partiel | 1275 | #1294 #2252 #2286 — 5764de890, ff442eb71, 4a2673777 et 2 autres | Tuile « Facturation », bandeau si la version installée est ancienne. | à porter | Tuile absente ; le bandeau est propre à l'installation de RIG v2. | 42 |
| PROC_BORDLRAR | partiel | 1271 | #2397 #2404 #2561 #2564 #2583 — 42e4e6bbe, 0f5aebfec, 7118cbb01 et 4 autres | Bordereau et recommandés électroniques dans le même écran. | déjà dans la V3 | `Serveur/Socle/Recommandes/BordereauxRecommandes.cs`, `Serveur/Socle/Recommandes/LettreDossier.cs` : papier et électronique dans le même écran. | 24 |
| PROC_GCOURRIER | partiel | 521 | #2397 #2404 #2561 #2564 — 42e4e6bbe, 0f5aebfec, 7118cbb01 et 3 autres | Plusieurs courriers cochés, retour « n'habite pas à l'adresse », recommandé électronique. | déjà dans la V3 | `Serveur/Socle/Courriers/CourriersDuDossier.cs` : plusieurs courriers cochés, recommandé électronique ; `Serveur/Socle/Recommandes/LettreDossier.cs` : « n'habite pas à l'adresse ». Écarté : « Retour DCA INPI », 0 demande depuis 2025 et réglage absent de RIG_DEV. | 24 |
| PROC_BORENV | partiel | 828 | #256 #3306 — 48706cf8d, 7d6b35572, 7bb42b607 et 5 autres | Le bordereau du Bodacc se fait tout seul ; les annonces de rapports pays par pays ont le leur. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainEnvoisBodacc.cs` (préparation automatique par type d'annonces, rapports pays par pays compris). | — |
| PROC_BORCOR | partiel | 263 | #3306 — 48706cf8d, dc8bc54a1 | Même refonte que PROC_BORENV pour les corrections. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainEnvoisBodacc.cs`, « Régénérer ». | — |
| PROC_TRANSBOD | partiel | 335 | #256 — f86445c5e, df33255ff, dc8bc54a1 | Le rapport d'envoi montre aussi les bordereaux de rapports pays par pays. | déjà dans la V3 | `Serveur/Socle/Echanges/DocumentsBodacc.cs`, rapport d'envoi. | — |
| PROC_ARTCAT | partiel | 791 | bea0de645 | Nouvel écran des catégories d'articles. | déjà dans la V3 | `Pont/EcransGeneres/Expresso.cs:221`. | — |
| PROC_TABLEAU_LOT_2 | partiel | 747 | #1278 — 0b7652a45, 3c1e92d2d, 3a4e80a0e et 12 autres | Envoi par courriel depuis le tableau, avocat du tribunal digital, réédition vers la plieuse. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainEditionsAttente.cs` : courriel depuis le tableau ; `Serveur/Socle/EcransGeneres/EditionTribunalDigital.cs` : avocat du tribunal digital ; `Serveur/Socle/Editions/Suivi/GestesDocumentsProduits.cs` : une réédition s'imprime au greffe, jamais à la plieuse. Écart nommé : l'annulation groupée d'un fichier bloqué. | 24 |
| PROC_ROFSURV | partiel | 486 | 258e454af, 42a71fe7f, dab70e8d7 et 10 autres | Rapports d'office des nouvelles mentions (absence de régularisation, injonction). | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainModificationRcs.RapportsOffice.cs` : codes MORNR, MORBI et MOSNR. | 23 |
| PROC_ROFSURVEILLANCES | partiel | 20 | #1458 — 51a18dcad, c9e195b90 | Liste des dossiers signalés par l'INSEE à rapporter. | sans effet | Ancien processus : aucune demande dans RIG_DEV, hors menu ; la console des surveillances le remplace. | 23 |
| PROC_INSCRIPTION_GENERIQUE | partiel | 402 | #694 #892 #2590 #2957 — 26fd694da, 972510cda, a0e9e4b84 et 5 autres | Base commune des demandes d'inscription reçues d'Infogreffe. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/DemandeInscriptionV2.cs`, `Serveur/Socle/EcransGeneres/DemandeRsmV2.cs` : base commune de PROC_CINS, PROC_RADINS, PROC_REN et PROC_MMA. | 23 |
| PROC_FCLIENT | partiel | 357 | #1288 #1294 #1669 #2686 — 57debb991, dd898d954, 2f7d6c023 et 3 autres | Fiche client : abrégé, compte de procédure, relances. | à porter | Suit PROC_FIMP et PROC_GPCCP. | 25 |
| PROC_SUIVI_IMPRESSION | partiel | 318 | 51a18dcad, 812b51887, 050f23b1b et 1 autre | Suit les impressions de plusieurs greffes à la fois. | à porter | La V3 ne montre qu'un greffe. | 42 |
| PROC_FACTREEDIT | partiel | 165 | 6c714899a, 1e74869b3 | Retrouve les factures qui manquaient à la réédition ; recherche par numéro d'instance. | à porter | Recherche par instance absente. | 25 |
| PROC_POOLEDITION | partiel | 122 | 7213e4f8b, 8cca4907c, 3a4e80a0e et 1 autre | Annule un envoi de courriels encore en attente. | à porter | Geste absent. | 42 |
| PROC_SURV_PARAM | partiel | 89 | 51a18dcad, 13779f792, 2cc80532d | Réglages des mentions et radiations d'office par nature. | déjà dans la V3 | `Pont/EcransGeneres/ReglagesSurveillances.cs`, `Serveur/Socle/EcransGeneres/ReglagesSurveillances.cs`. | 23 |
| PROC_SUIVI_SURV | partiel | 41 | #1020 #2593 — 003f11a33, 42a71fe7f, 80e8effca et 1 autre | Suit les surveillances sans relance. | sans effet | Aucune demande dans RIG_DEV, hors menu ; la règle sans relance est dans la console (PROC_SURV). | 23 |
| PROC_NF | partiel | 48 | 51a18dcad, 0f07ceae1 | Boutons « Relancer » et « Rédaction » après une notification. | à porter | Écran retiré le 03/12/2026, refait aux lots 30 et 31 du plan-30d57fd7 : les deux boutons viendront avec lui. | 30 |
| PROC_PDF | partiel | 30 | #2306 — 7b03177f4, 51a18dcad | Les pièces du tribunal digital sortent dans l'ordre du dossier. | à porter | La V3 n'a pas la liste des pièces reçues du tribunal digital : elle garde l'archive (`Serveur/Socle/Echanges/TribunalDigital.cs`) et accepte ou refuse la requête. Suite : une liste des pièces à ranger, visualiser et imprimer, dans un lot à ouvrir par conv-3115. | à ouvrir |
| PROC_RELANCELOT | partiel | 19 | 51a18dcad, 772f80f8c | Un lot de la file d'Amitel ne se relance que par Amitel. | à porter | Suit PROC_EDT_DIFF. | 42 |
| PROC_RECH_LET | partiel | 8 | a71439d5f, dad6e1305, 51a18dcad et 1 autre | Plusieurs commandes à la fois : chaque état d'endettement prend l'adresse de sa commande, plus celle de la dernière affichée. | déjà dans la V3 | `Serveur/Socle/EcransMain/EcritureRequisitions.cs:72` et `Serveur/Socle/EcransMain/EcritureDocumentsRequi.cs:369` : l'adresse suit chaque commande. | — |

## 4. Écrans seulement recompilés (58, tous « sans effet »)

Les seules lignes changées sont celles du fichier de projet : passage de .NET 4.0 (parfois 2.0) à 4.8. Aucun fichier de code ne change.

| Élément | Statut | Lignes changées | Tri |
|---|---|---|---|
| PROC_ACCUEIL_PARAM | partiel | 2 | sans effet |
| PROC_ACTREJ | couvert | 4 | sans effet |
| PROC_ARCHIRAD | couvert | 2 | sans effet |
| PROC_ARRIVEE | couvert | 2 | sans effet |
| PROC_BATCH | partiel | 4 | sans effet |
| PROC_BATEAU | couvert | 4 | sans effet |
| PROC_BE | couvert | 4 | sans effet |
| PROC_BEN | couvert | 4 | sans effet |
| PROC_BORNE | partiel | 4 | sans effet |
| PROC_CNI | partiel | 2 | sans effet |
| PROC_COMPO | couvert | 2 | sans effet |
| PROC_DBEN_ALERT | couvert | 4 | sans effet |
| PROC_DEP | couvert | 4 | sans effet |
| PROC_DEST_REDA | couvert | 2 | sans effet |
| PROC_EDCHQEMIS | couvert | 4 | sans effet |
| PROC_FIBEN | partiel | 4 | sans effet |
| PROC_GESTBANQ | couvert | 4 | sans effet |
| PROC_GESTBOD | partiel | 4 | sans effet |
| PROC_GESTDATE | couvert | 4 | sans effet |
| PROC_GESTIONHABILITATION | partiel | 2 | sans effet |
| PROC_GESTIONMENU | partiel | 2 | sans effet |
| PROC_GESTTIERSPAYEURS | couvert | 2 | sans effet |
| PROC_GEXPERT | partiel | 2 | sans effet |
| PROC_GJUGE | couvert | 2 | sans effet |
| PROC_IA | partiel | 2 | sans effet |
| PROC_IMAGE | partiel | 2 | sans effet |
| PROC_IMPLEG | couvert | 2 | sans effet |
| PROC_IMPRIMANTEWINDOWS | partiel | 4 | sans effet |
| PROC_IMP_WIN | partiel | 4 | sans effet |
| PROC_JCAISSE | couvert | 2 | sans effet |
| PROC_JVENTE | couvert | 2 | sans effet |
| PROC_LIBAFFAIRE | couvert | 4 | sans effet |
| PROC_LISTE_DELIBERES | couvert | 2 | sans effet |
| PROC_MPC | couvert | 4 | sans effet |
| PROC_NPC | couvert | 4 | sans effet |
| PROC_OPE | couvert | 2 | sans effet |
| PROC_PAPERCUT | partiel | 2 | sans effet |
| PROC_PARAM_LISTEEXCEL | partiel | 4 | sans effet |
| PROC_RAPPRO_ACTEURS | partiel | 2 | sans effet |
| PROC_RECHAFF | partiel | 4 | sans effet |
| PROC_RECHERCHE_BATEAU | partiel | 2 | sans effet |
| PROC_RECHERCHE_GED | partiel | 4 | sans effet |
| PROC_RECHERCHE_INSCRIPTIONS | couvert | 2 | sans effet |
| PROC_REDAA | partiel | 4 | sans effet |
| PROC_REJETS_BILANS | couvert | 2 | sans effet |
| PROC_REQUETES | couvert | 2 | sans effet |
| PROC_REQUI | couvert | 2 | sans effet |
| PROC_SDCA | partiel | 2 | sans effet |
| PROC_SRBE | partiel | 4 | sans effet |
| PROC_STATCA | partiel | 4 | sans effet |
| PROC_TRANSDOC | couvert | 4 | sans effet |
| PROC_VCHIFFRES | couvert | 2 | sans effet |
| PROC_VGED | couvert | 2 | sans effet |
| PROC_VJUD | couvert | 4 | sans effet |
| PROC_WIKI | partiel | 2 | sans effet |
| PROC_XAFF | couvert | 2 | sans effet |
| PROC_XEX | couvert | 2 | sans effet |
| PROC_XPILOTAGE | partiel | 4 | sans effet |

Rien n'a changé dans le dossier de : PROC_ACTES_NUM, PROC_ACTEUR_JUD, PROC_ACTRET, PROC_ADDCREANCE, PROC_AUDIENCE, PROC_CABINET, PROC_CHJCM, PROC_CHM, PROC_CHORGANESENMASSE, PROC_CINSM, PROC_CJUD, PROC_CJUDINFOG, PROC_CORDJRCS, PROC_CREANCE, PROC_CREANREP, PROC_DASBEN, PROC_DEPOTJUD, PROC_ENV_BOD, PROC_EXPERT, PROC_FNIG, PROC_GESTAUDS, PROC_GTABREF, PROC_MDJUD, PROC_MENU, PROC_MESIN, PROC_MJUD, PROC_NEWS, PROC_PARAM_IP, PROC_PARAM_VIDIGED, PROC_PARTIES, PROC_PREAUD, PROC_RAPPACTEUR, PROC_REDA, PROC_REDA_MASSE, PROC_REGJUD, PROC_REJET, PROC_RIGPARAMACCUEIL, PROC_ROLE, PROC_SDEMATJUD, PROC_SIGNJUD, PROC_SRBE_RAPPEL, PROC_SURVIP, PROC_TABLEAU_LOT3, PROC_UTILISATEUR, PROC_VNOTIF, PROC_VTRID, PROC_XXAFF.

Sans dossier à eux, ils suivent l'écran ou la bibliothèque qui les porte (injonctions : PROC_ISURV ; relances : PROC_RSURV ; dépôt sur procédure : PROC_DEPPCM ; le reste : partie 5) : PROC_CALCUL_ORDRE, PROC_CHEF_DEMANDE, PROC_COLL, PROC_DBE_INJ, PROC_DBE_RELANCE, PROC_DCA_INJ, PROC_DCA_RELANCE, PROC_DCOFFRE, PROC_DCOFFRE_GED, PROC_DEPPC, PROC_DEPPR, PROC_DEPPRV, PROC_EN_MASSE, PROC_EPENATTENTE, PROC_GEDJUD_EDITION, PROC_GED_HISTORIQUE, PROC_GED_LIER_DJ, PROC_GED_MODIF, PROC_GED_NATURE_DOC, PROC_GESTION_SCANNER, PROC_IDBE, PROC_INJDCA, PROC_MDEMANDE, PROC_NUM, PROC_OPE_SCAN, PROC_ORDOCOPIE, PROC_POOL_EDIT, PROC_RDBE, PROC_RDCA, PROC_RECHERCHE_AUDCAB, PROC_RECHERCHE_DOSSIERJUDICIAIRE, PROC_RECHERCHE_ENTREPRISE_INFOGREFFE, PROC_RECHERCHE_INSTANCE, PROC_RECHERCHE_MESURE, PROC_RECHERCHE_PREVENTION, PROC_RECHERCHE_PROCEDURECOLLECTIVE, PROC_RECHRECHE_JUGE, PROC_RECHRECHE_MANDATAIRE_PC, PROC_RIGCLIENTNEWSRIG, PROC_SAISIE_NEWS, PROC_SIGNALEMENT, PROC_SURVEILLANCE_INJ, PROC_SURVEILLANCE_REL, PROC_VNOTIF_PARAM, PROC_XDEMANDE.

## 5. Hors des écrans : bibliothèques, échanges, base et VB6 (71 ; à porter : 31)

| Source V2 | Élément | Commits et tickets | Ce qui change pour l'agent | Tri | Preuve ou raison | Lot | Ligne d'inventaire |
|---|---|---|---|---|---|---|---|
| Outils/DLL/RigMetier | Facture | #2439 | La phrase de remboursement de l'INPI ne s'imprime plus quand elle est sans objet. | déjà dans la V3 | `Serveur/Socle/Editions/Facture.cs` : la phrase ne s'imprime plus, comme RIG v2 au tag 2026.6.6. | 24 | editions.md, FACT_3_IMP |
| Outils/DLL/RigMetier | Facture | #2677 | La facture porte le SIREN, le SIRET et la TVA du client. | déjà dans la V3 | `Serveur/Socle/EcransMain/EcritureFactures.cs` les enregistre avec la facture. RIG v2 ne les imprime pas non plus. | 24 | editions.md, FACT_3_IMP |
| Outils/DLL/RigMetier | Facture, Encaissement | #2945 #2074 #3058 #1479 #1918 | Solde courant sans la part de l'INPI, reprise d'un trop-perçu, comptes des remises. | déjà dans la V3 | Trop-perçu repris : `Serveur/Socle/EcransGeneres/RepriseEncaissementV2.cs`. Payeur par défaut : `Serveur/Socle/EcransMain/LectureEncaissements.cs`. Solde initial d'un client neuf : `Serveur/Socle/EcransMain/EcritureClients.cs:294`. Journal par défaut des remises : `Serveur/Socle/EcransGeneres/EcrivainComptabiliteGenerale.cs:47`. Le solde sans la part de l'INPI (#2945) s'affiche dans la relance des impayés : lot 25, ligne PROC_FIMP. | 24 | ecrans.md, PROC_FACTURE |
| Outils/DLL/RigMetier | Encaissement | a71439d5f | Une date antérieure à la dernière déclaration de TVA est refusée. | déjà dans la V3 | `Serveur/Socle/EcransMain/EcritureEncaissements.cs` : date refusée avant la dernière déclaration de TVA. | 24 | ecrans.md, PROC_ENCAISS |
| Outils/DLL/RigMetier | Evènements d'instance | #2301 | L'article CR25 suit aussi un évènement d'instance. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/FacturationV2.cs`, `Serveur/Socle/EcransGeneres/EcrivainSuiviIp.cs` : CR25 compté sur l'évènement d'instance. | 24 | ecrans.md, PROC_FACTURE |
| Outils/DLL/RigMetier | Codes évènement | #1507 #1860 #1958 #1895 | Les rapports de radiation reçus du guichet unique (96M) posent le bon code (MORNR, MORBI, MOSNR). | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainModificationRcs.RapportsOffice.cs` : codes MORNR, MORBI et MOSNR. | 23 | ecrans.md, ROF et EDI_ROF |
| Outils/DLL/RigMetier | Mentions | #2440 #1843 | Les mentions se rangent par numéro d'ordre ; un motif long n'est plus coupé. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainModificationRcs.Mentions.cs`, `Serveur/Socle/EcransGeneres/EcrivainRadiationRcs.cs`, `Serveur/Socle/EcransGeneres/FormaliteOfficeV2.cs` : rangées par numéro d'ordre, motif entier. | 23 | ecrans.md, ROF |
| Outils/DLL/RigMetier | Parties et dirigeants | d6f61b919 | Lieu, département et pays de naissance d'une partie se saisissent. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EtapesInstanceV2.cs`, `Serveur/Socle/EcransGeneres/DepotsPcV2.cs`, `Serveur/Socle/EcransGeneres/DirigeantsPcV2.cs` : lieu, département et pays de naissance. | 24 | ecrans.md, PROC_RETAUD (sans déclassement : zones facultatives, lignes de la famille instance) |
| Outils/DLL/RigMetier | Surveillances | 6fc41555f #1020 | Écarte les dossiers en redressement ou en plan ; nouvelles mentions sans relance. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/RechercheSurveillancesV2.cs`, `Serveur/Socle/EcransGeneres/MotifsSurveillances.cs`. | 23 | ecrans.md, PROC_RSURV |
| Outils/DLL/RigMetier | Kbis | #2425 | Un dépôt de bénéficiaires effectifs n'est plus dit diffusable au Kbis Infogreffe. | déjà dans la V3 | `Serveur/Socle/Echanges/KbisXml.cs:495` compare au Kbis produit par RIG v2. | — | — |
| Outils/DLL/RigMetier | Kbis | #1186 | L'identifiant européen figure au Kbis. | déjà dans la V3 | `Serveur/Socle/Echanges/InfogreffeEuid.cs`. | — | — |
| Outils/DLL/RigMetier | Recommandés | ddc54e7cd | La référence du recommandé est plus précise. | déjà dans la V3 | `Serveur/Socle/Echanges/LrarEnvoi.cs:221`. | — | — |
| Outils/DLL/RigMetier | Certification/ | #1294 | Chaque encaissement et facture est scellé (NF525). | déjà dans la V3 | `Serveur/Socle/Certification`, `Serveur/Socle/EcransGeneres/SignatureNf525V2.cs`. | — | — |
| Outils/DLL/RigMetier | Accès à la base | #1583 #1413 | Rien de visible. | sans effet | Compteurs de lignes et mémoire de travail, sans changement de résultat. | — | — |
| Edi/DLL/EdiMetier | EdiRsm (28 fichiers) | #694 #892 #2590 | Les demandes d'inscription, mention, renouvellement et radiation arrivent d'Infogreffe et reçoivent leur réponse. | à porter | Traiter une demande déjà reçue est fait (PROC_CINS, PROC_RADINS, PROC_REN, PROC_MMA). Reste à la recevoir d'Infogreffe et à lui répondre : 6 500 lignes et la file Azure de RIG v2, 56 demandes dans RIG_DEV. | 38 | traitements.md, EdiRsm (déjà absent) |
| Edi/DLL/EdiMetier | InpiIaDca, Dca | #1177 | Un dépôt de comptes est analysé puis validé tout seul s'il est sans défaut. | à porter | La validation rapide de l'agent est faite (PROC_DCA). Reste l'analyse automatique du dépôt, avec ETP_IA_DCA. | 38 | traitements.md, BatchIA (déjà absent) |
| Edi/DLL/EdiMetier | EdiBanqueFrance, avis RCS | #2062 | Un retour à la ligne saisi dans un nom ne casse plus le fichier ; un avis mal formé est écarté et signalé, les autres partent. | déjà dans la V3 | `Serveur/Socle/Echanges/AvisRcsBanqueDeFrance.cs`, Nettoyer et Anomalie (lot 26). | — | traitements.md, EdiBanqueFrance |
| Edi/DLL/EdiMetier | EdiInscription, surveillances | #2432 | Un caractère interdit dans une demande reçue devient un espace ; le fichier entier n'est plus refusé. | déjà dans la V3 | `Serveur/Socle/Echanges/InscriptionsRecues.cs` : le caractère interdit devient un espace. | 23 | traitements.md, EdiInscription |
| Edi/DLL/EdiMetier | EdiInscription, lots | #1760 | L'année de fin de contrat à deux chiffres prend le bon siècle. | déjà dans la V3 | Lots reçus comparés à RIG v2 sur la version 2026.6.5, qui contient ce changement (lot 6). | — | — |
| Edi/DLL/EdiMetier | EdiFluxGenerique, inscriptions d'office | #1280 #1281 #1860 | Les rapports MORNR et MORBI partent à l'INPI ; une mention non diffusable n'arrête plus l'envoi. | à porter | `Serveur/Socle/Echanges/InpiOffice.cs:82` ne connaît que cinq codes. | 43 | traitements.md, EdiFluxGenerique |
| Edi/DLL/EdiMetier | EdiMofRofPc | #1256 #2617 | La date de radiation est celle de la mention ; sur option, le Kbis intermédiaire ne s'édite plus. | à porter | Réglage EDIMOFROF_KBIS_MOF_BROUILLON_SI_ROF absent de la V3. | 43 | traitements.md, EdiMofRofPc |
| Edi/DLL/EdiMetier | EdiPlieuse | 42d2482e1 1e3f39e7c | Le greffe est prévenu quand un pli perdu a épuisé ses renvois ; le poids et le format du pli remontent. | à porter | Alerte absente de `Serveur/Socle/Echanges/LrarPreuves.cs`. Statut tardif de La Poste déjà ignoré (`Serveur/Socle/Echanges/LrarRetours.cs`). | 43 | traitements.md, EdiPlieuse (déjà partiel) |
| Edi/DLL/EdiMetier | EdiBodacc | #1651 | Le certificat de parution part à l'adresse de la formalité d'origine. | déjà dans la V3 | Porté dans ce lot : `Serveur/Socle/Echanges/BodaccRetours.cs:296`. | — | — |
| Edi/DLL/EdiMetier | EdiBodacc, rapports pays par pays | #1156 | Une nouvelle annonce pour les rapports pays par pays. | déjà dans la V3 | `Serveur/Socle/Echanges/BodaccAnnonces.cs:85`, `Serveur/Socle/Echanges/BodaccXsdCbc.cs`. | — | — |
| Edi/DLL/EdiMetier | EdiObsCng | #2040 | Nouveau format des statistiques mensuelles. | déjà dans la V3 | `Serveur/Socle/Echanges/ObservatoireActivite.cs`, comparé sur la 2026.6.5. | — | — |
| Edi/DLL/EdiMetier | EdiSerpent | #2031 | Nouveau format des nantissements et surveillances d'Experian. | déjà dans la V3 | Envoi du soir, réponse et rejets refaits (`Serveur/Socle/Echanges/EnvoiExperian.cs`, `RejetsExperian.cs`, `ReponseSurveillances.cs`), égaux au code 2026.6.6. | 28 | traitements.md, EdiSerpent (déjà partiel) |
| Edi/DLL/EdiMetier | EdiCasierJudiciaire | #1038 #253 | Le dossier numérique du casier et ses rejets. | déjà dans la V3 | `Serveur/Socle/Echanges/CasierDossierNumerique.cs`, `Serveur/Socle/Echanges/CasierJudiciaireNational.cs`. | — | — |
| Edi/DLL/EdiMetier | EdiKbisXml | #2372 | Le Kbis d'un non-inscrit débiteur part aussi. | déjà dans la V3 | `Serveur/Socle/Echanges/InfogreffeKbis.cs:31`. | — | — |
| Edi/DLL/EdiMetier | EdiCmdWeb | 59a0b13e9 2fcbfd907 2f94dc04d | Le refus d'une commande part après trois jours ; l'arrondissement est compris dans l'adresse. | déjà dans la V3 | `Serveur/Socle/Echanges/InfogreffeCommandes.cs:69`, `Serveur/Socle/Echanges/InfogreffeAdresse.cs:86`. | — | — |
| Edi/DLL/EdiMetier | EdiInseeRejetLiasse, hypothèques maritimes | #2323 #2369 | Reprise des données de Brest. | sans effet | Outil de migration d'un greffe, passé une fois. | — | — |
| RIG/DLL/EtapeRCS | ETP_IA_DCA (46 fichiers) | #1177 #1630 | L'agent lit l'avis de l'analyse, pièce par pièce, et la corrige. | à porter | Suit InpiIaDca : sans analyse, il n'y a pas d'avis à lire. | 38 | ecrans.md, PROC_DCA |
| RIG/DLL/EtapeRCS | Rig_Etape_Surveillance | #1020 #1277 | Réglages de radiation et import d'une liste de dossiers. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/ReglagesSurveillances.cs`, `Serveur/Socle/EcransGeneres/LecteurSurveillancesDossiers.cs` : réglages de radiation et liste de dossiers. | 23 | ecrans.md, PROC_SURV |
| RIG/DLL/EtapeRCS | Rig_Etape_Endettement | #892 #2957 #2590 | Actes rattachés à la mention, pièces reçues d'Infogreffe. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/DemandeInscriptionV2.cs`, `Serveur/Socle/EcransGeneres/EcrivainMentionsEnMarge.cs`. | 23 | ecrans.md, PROC_CINS |
| RIG/DLL/EtapeJudiciaire | OPE_TRIBUNAL_DIGITAL | #2306 #1409 #1986 | Pièces du tribunal digital dans l'ordre, recto verso, au tableau d'édition ; avocat reconnu. | à porter | Même manque et même suite que PROC_PDF. L'avocat est déjà reconnu par son numéro CNBF (`Serveur/Socle/EcransGeneres/EditionTribunalDigital.cs`). | à ouvrir | ecrans.md, PROC_PDF (déjà partiel) |
| RIG/DLL/EtapeJudiciaire | OPE_DCOFFRE | #1213 #1403 | Les pièces du coffre-fort s'impriment depuis le tableau d'édition. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainDepotsCoffre.cs`, `Serveur/Socle/EcransGeneres/EcrivainDepotsEvenementPc.cs` : la pièce part au tableau d'édition. | 24 | ecrans.md, PROC_DCOFFRE |
| RIG/DLL/EtapeJudiciaire | OPE_PARTIE, OPE_DIRIGEANTS_PC | #1652 d6f61b919 | Alerte sur une civilité inconnue ; lieu de naissance. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EtapesInstanceV2.cs` : civilité inconnue annoncée ; lieu de naissance déjà saisi. | 24 | ecrans.md, PROC_INTEGCREANCE |
| RIG/DLL/EtapeJudiciaire | ETP_PREP_DECISION | #2242 | Une décision qui porte une ordonnance au Trésor ne se supprime plus. | à porter | `Serveur/Socle/EcransGeneres/EtapesInstanceV2.cs:1262` ne refuse que pour une mesure ou un numéro de minute. | 25 | ecrans.md, PROC_MJUD |
| RIG/DLL/EtapeJudiciaire | OPE_PROCEDURE_COLLECTIVE | #1449 | Le solde du compte de la procédure s'affiche. | à porter | Zone absente. | 25 | ecrans.md, PROC_GPCCP (déjà partiel) |
| BaseDeDonnées/RigDatabase | SP_Hash*, SP_INSERT_*, SP_MAJ_*, SP_TotalPeriodique*, SP_VERIF_RUPTURE_SEQUENCE, fn_CertifNF525Active | #1294 | Scellement des encaissements. | déjà dans la V3 | `Serveur/Socle/Certification`, `Serveur/Socle/EcransGeneres/SignatureNf525V2.cs`. | — | — |
| BaseDeDonnées/RigDatabase | GENERER_NUMERO, NouvelleSessionDeValidation | #1583 | Rien de visible. | sans effet | Une option de comptage des lignes ; mêmes numéros (banc NumerotationSeries vert contre 2026.6.6). | — | — |
| BaseDeDonnées/RigDatabase | CFE_CodeDestinataire, CFE_CodeGeographique, CFE_IdAdresseFormalite | #2587 | Le bon organisme est choisi pour un CEDEX de La Réunion. | déjà dans la V3 | `Serveur/Socle/Echanges/LiassesRegent.cs:365`. | — | — |
| BaseDeDonnées/RigDatabase | fn_AdresseGreffeTitre, tables TPG | #1288 #2984 | En-têtes des ordonnances au Trésor. | à porter | Suit PROC_ORDOTPG. | 25 | ecrans.md, PROC_ORDOTPG (déjà partiel) |
| BaseDeDonnées/RigDatabase | DEPOT_RCS_GED_ANNEXE | 83ae0e5f3 | Plusieurs pièces par dépôt. | déjà dans la V3 | `Serveur/Socle/EcransMain/LecturePiecesDossier.cs` lit la table des pièces ajoutées. | 23 | ecrans.md, PROC_VDOSSIER |
| VB6 | Bin Ult Dot Net, ULT_ART_MOF | #1251 #1260 #1895 | Un rapport d'office se facture sans acte de greffe ni recommandé. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainModificationRcs.cs`, `Serveur/Socle/EcransGeneres/EcrivainModificationRcs.Commercant.cs` : un rapport d'office n'ajoute plus ni acte de greffe ni recommandé. | 23 | ecrans.md, MA1, MAC, MB2, ROF |
| VB6 | ULT_10TAXINPI, ULT_MTVINPI | #1602 #1860 | Un micro-entrepreneur ne paie plus la taxe INPI au rapport d'office. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainModificationRcs.Commercant.cs`. | 23 | ecrans.md, MA1, MAC, MB2, ROF |
| VB6 | ULT_CMPMNTOBS | #1375 | L'adresse masquée d'un dirigeant s'écrit avec son nom de naissance, et le nom d'usage à la suite. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainImmatriculation.cs`, `Serveur/Socle/EcransGeneres/EcrivainModificationRcs.Societe.cs` : nom de naissance, puis nom d'usage. | 23 | ecrans.md, A1_C, B1_C, MB2 |
| VB6 | Bin Ult Dot Net, FNIG et pièce d'identité | #1215 | « Vérifier » contrôle aussi l'interdiction de gérer ; un titre changé après contrôle redemande le contrôle. | déjà dans la V3 | `Serveur/Socle/Fnig/ConsultationFnig.cs` : contrôlé à « Vérifier », éteint par défaut (le service est extérieur). | 23 | ecrans.md, A1_C, B1_C, MB2 |
| VB6 | Bin Ult Dot Net, ULT_ADD_FACTBE, ULT_AVBECODEEV | #2588 | Les droits de vote d'un bénéficiaire ne se recopient plus à tort ; alerte si une SARL n'en a pas. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainImmatriculation.cs` : alerte d'une SARL sans droits de vote. | 23 | ecrans.md, B1_C |
| VB6 | ULT_LIASCFE_1 | #1655 #2597 | L'adresse du client d'une formalité INPI est retrouvée malgré une commune fusionnée. | sans effet | La V3 ne crée pas le client à partir de l'adresse envoyée par l'INPI : l'agent le choisit ou le saisit. | 23 | ecrans.md, A1_C, B1_C |
| VB6 | ULT_0INFO_OCR, ULT_2CNCFEVERI | #1987 | Rien de visible. | sans effet | Chargement plus rapide des dossiers à beaucoup de dirigeants, mêmes contrôles. | — | — |
| VB6 | ULT_GERBODIMR, ULT_GERBODDCA, ULT_GERBODAP | #2439 | L'annonce d'une formalité INPI ne coûte rien au greffe. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/BodaccV2.cs:68` lit DATE_DEBUT_BODACC_INPI. | — | — |
| VB6 | ULT_KNOTSUPPXX | #2242 | Une affaire qui porte une ordonnance au Trésor ne se supprime pas. | à porter | Refus absent. | 25 | ecrans.md, PROC_XXAFF (déjà partiel) |
| VB6 | ULT_EV_LIBN* | #2619 | Une demande facturée garde son état quand son affaire est supprimée. | à porter | Règle absente. | 25 | ecrans.md, PROC_XXAFF (déjà partiel) |
| VB6 | ULT_DMDCRN_1 | #309 | Un transfert du siège crée l'étape de l'ancien établissement. | déjà dans la V3 | `Serveur/Socle/EcransGeneres/EcrivainModificationRcs.Societe.cs` traite TEPMH. | — | — |
| VB6 | ULT_CTRETADMD | #2244 | Une demande reçue par voie électronique ne passe plus en « supprimée ». | déjà dans la V3 | `Serveur/Socle/Demandes/LectureDemande.cs:156` : les cinq mêmes tables. | — | — |
| VB6 | RIG_Factu_Expresso, clients divers | #3105 #2484 #1294 | La mise en sommeil suit le dernier mouvement ; alerte si les noms diffèrent à la fusion. | à porter | Le dernier mouvement s'affiche (`Serveur/Socle/EcransGeneres/LecteurClientsExpresso.cs`) mais ni proposition ni alerte. | 42 | ecrans.md, CLIDIVERS |
| VB6 | RIG_Factu_Expresso, trop-perçus | #2600 #1977 | Le solde global du client s'affiche ; la banque dont le nom a des parenthèses passe. | à porter | Solde global absent de l'écran des trop-perçus. | 25 | ecrans.md, TROPPERCU |
| VB6 | RIG_Factu_Expresso, écritures | #2875 a71439d5f | Un fichier d'écritures à largeur fixe est accepté. | à porter | Format absent de l'intégration V3. | 42 | ecrans.md, COMPTA_ECRITURES |
| VB6 | RIG_Factu_Expresso, exports | #3067 | Les listes s'exportent dans Excel au lieu de Word. | déjà dans la V3 | Tous les tableaux V3 s'exportent dans Excel : `Serveur/Socle/EcransGeneres/ClasseurExcel.cs`. | — | — |
| VB6 | CLI_FACTURATION, saisie d'encaissements | #3010 | Le bordereau Excel importé est lu jusqu'à son dernier numéro de rôle, même si la colonne suivante est vide. | à porter | Lecture du bordereau à vérifier dans l'écran V3 des encaissements groupés. | 25 | ecrans.md, PCENCAISS |
| VB6 | RIG_Factu_Expresso, vitesse | #1190 #1429 #2227 | Rien de visible. | sans effet | Requêtes plus rapides, mêmes lignes. | — | — |
| VB6 | RIG_TMS_FACTURATION | #2639 | La nuit ne marque plus une journée comptabilisée sans écrire sa pièce ; les écritures automatiques se font aussi en mode manuel. | déjà dans la V3 | `Serveur/Socle/Exploitation/FacturationDeNuit.cs:21` : la pièce et sa marque dans une seule écriture ; les modèles d'écritures ne dépendent pas du mode. | — | — |
| VB6 | VHISTO | #2610 | L'historique montre la demande en cours. | à porter | Ligne absente de l'historique V3. | 42 | ecrans.md (écran absent) |
| RCS/Exe | Alerte des réclamations | #1231 | Le délai part de la première réclamation, plus de la dernière. | à porter | L'alerte de l'accueil suit le texte que RIG v2 garde en base, inchangé (`Serveur/Socle/EcransMain/LectureAlertes.cs`, n° 33). #1231 touche la liste « Demandes en réclamation » (25 jours), que la V3 n'a pas. | 42 | ecrans.md, PROC_ACCUEIL (déjà partiel) |
| RCS/Exe | PreventionRcs | #1842 #1548 | Aide et choix d'activité dans l'écran de prévention. | à porter | La V3 n'a pas cet écran. | 42 | traitements.md (déjà absent) |
| Outils/Exe | WebServiceFichier, WSTarifs, WebserviceKbisClientRPC, WebserviceKbisServeurRPC | 6b94c9d31 b8c2f8a38 f86a2d27e 1922f8367 | Rien. | sans effet | Quatre services supprimés des sources : plus rien ne les appelle. | — | — |
| Outils/Exe | ServiceImageWCF, ServiceBatch | 6ca35ab54 93ccf1186 | Rien de visible. | sans effet | Mémoire et files d'attente des serveurs de RIG v2. | — | — |
| Outils/Exe | RIG/FACT_MAINTENANCE | #3064 #2781 | Outil de contrôle des encaissements incohérents. | sans effet | Outil du support Amitel, pas un écran de greffe. | — | — |
| DllRapportCrystal | Journal de vente | #2802 | Un client dont le nom a une apostrophe se filtre. | déjà dans la V3 | La V3 passe le nom en paramètre de requête. | — | — |
| Maquette Crystal | Expresso_EtatTresor, Expresso_OrdonnTresor, Expresso_Recap*Tresor | #2984 | États du Trésor alignés sur Chorus. | à porter | Maquettes absentes de la V3 (editions.md). | 25 | editions.md (déjà absent) |
| Maquette Crystal | ETCREA_Avis_0101 | #1666 | Adresse du liquidateur sur l'avis d'admission de Bourg. | sans effet | Mise en page d'un seul greffe (Bourg) : aucune édition de ce nom dans RIG_DEV, la V3 compose celle de 3801 (`Serveur/Socle/Editions/AvisAdmissionCreance.cs`). À faire quand ce greffe passera à la V3. | 24 | editions.md (déjà absent) |

## 6. Éléments « absent »

Un écran, une édition ou un traitement que la V3 n'a pas se portera d'après la version 2026.6.6 : ses changements sont alors compris. Nouveaux depuis le 31/08, donc absents : analyse automatique des dépôts de comptes (PROC_IA_DCA, PROC_IA_DCA_RESULTS), suivi des demandes d'inscription d'Infogreffe (PROC_VDRSM), échanges INPI (PROC_INPI, PROC_INPIPAY), tarifs (PROC_TARIFS), réglages de radiation (PROC_PARAM_RADIATION), PROC_DIAG_SDCA, PROC_RSERP, PROC_COMPTABILISATION, et les maquettes `Expresso_*_NET`, `FIMP_*_NET`, `GPC_*_NET`.

## 7. Dix « sans effet » relus dans le code

Tirés au hasard parmi les 74 lignes « sans effet » (graine 20261231) puis relus dans `git diff -w`, le 31/12/2026.

| Élément | Lu dans le code | Verdict |
|---|---|---|
| PROC_IMPLEG, PROC_STATCA, PROC_IMAGE, PROC_LIBAFFAIRE, PROC_GESTBANQ, PROC_BORNE, PROC_BEN | seule la version de .NET change (4.0 à 4.8) dans les fichiers de projet et de configuration | confirmés |
| PROC_IPE | trois types renommés avec le suffixe `_ip`, mêmes champs lus | confirmé |
| Outils/Exe, RIG/FACT_MAINTENANCE | 25 fichiers nouveaux d'un outil de contrôle du support, aucun écran de greffe | confirmé |
| PROC_RECH_LET | la raison écrite était fausse : l'adresse d'une commande était prise à la dernière affichée | **corrigé** : « déjà dans la V3 » |

Après cette erreur, toutes les autres lignes « sans effet » des parties 1 à 3 ont été relues de la même façon, et la partie 4 contrôlée par un programme : aucun de ses dossiers n'a de fichier de code changé.
