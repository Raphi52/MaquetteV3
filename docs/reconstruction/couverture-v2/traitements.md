# Traitements, échanges et tâches de nuit de RIG v2 : couverture par la V3

Relevé du 19/12/2026 (lot 1 du plan-72560f4a, fil conv-2849). Famille reprise par le lot 3.

> **Ne pas renommer les colonnes ni les statuts** : le banc `tests/CouvertureV2Check` (`.\tests.ps1 CouvertureV2`) relit ce fichier. Statuts permis : `couvert`, `partiel`, `absent`, `sans objet`. Une ligne `couvert` doit citer entre accents graves au moins un fichier V3 qui existe. Une ligne se met à jour en place (statut, preuve) ; on ne retire jamais une ligne d'un élément des sources V2.

## Comment ce fichier est fait

- **Éléments** (section 1) : chaque projet (`.csproj`, `.vbproj`, `.vbp`, hors `bin` et `obj`) des dossiers `Edi\Exe`, `Edi\DLL`,
  `Exploit\Exe`, `Exploit\DLL`, `VB6\Exe\batch`, `VB6\Exe\Services` et `VB6\Web`, et, depuis le lot 22 du plan-30d57fd7, de `Outils\Exe`
  (`Batch`, `BatchOneShot`, `OutilExploit`, `Plieuse`, `RIG`, `SERVICES`), dans la version livrée aux greffes (2026.6.6) : **281 programmes** (123 avant).
  Le banc refait ce relevé : un projet absent d'ici le rend rouge. Les tâches planifiées de RIG v2 sont des tâches Windows que `EdiAdmin`
  crée par flux (`PlanificateurTaches`) ; elles ne sont dans aucune table de RIG_DEV : elles sont comptées par leurs programmes.
- **Rôle** : déduit du nom et du dossier du projet (et de sa description d'assemblage quand elle existe), pas d'une relecture de son
  code : le lot 3 le précise en reprenant un programme.
- **Section 2** : les échanges extérieurs regroupés par partenaire (Infogreffe, INPI, BODACC, Banque de France…), 12 lignes de synthèse.
- **Statut** : `couvert` = la V3 fait ce traitement elle-même ; `partiel` = la V3 en fait une part (citée) et RIG v2 garde le reste ;
  `absent` = rien dans la V3 (recherche du nom du programme dans `Serveur`, `Pont`, `Contrats`, `Metier`, `web/src`) ; `sans objet` =
  bibliothèque d'un autre programme, test, migration ou dossier « Obsolete ».
- **Usage réel** : volume et dernière date de la table que le programme alimente dans RIG_DEV (relevé du 19/12/2026), quand elle existe ;
  sinon « non mesuré » (usage compté 1).
- **Gravité** : 3 = obligation légale ou flux quotidien (BODACC, INPI, Infogreffe, Banque de France, RPVA, éditions, facturation), 2 = utile
  au greffe, 1 = outil ou bibliothèque. **Priorité** = usage (0 à 3) × gravité si absent au jour J (1 à 3) : P1 ≥ 6, P2 3 à 5, P3 1 à 2, P4 0. « — » : rien à faire (couvert ou sans objet).

**Constat** (premier relevé) : la V3 n'envoie et ne reçoit aucun flux extérieur. Elle prépare des données au format de RIG v2 (annonce BODACC, demandes
FNIG, demandes d'édition, message Kbis) que les programmes de RIG v2 envoient ou fabriquent. Couper la base V2 arrête donc tous ces
envois tant que la V3 n'a pas ses propres programmes.

**Recalé au lot 13 du plan-e9308773 (20/12/2026), d'après les lignes de la section 2** : la V3 **construit depuis sa base et dépose**,
sans les transmettre, les fichiers de trois échanges sortants -- avis RCS pour la Banque de France (lot 3 de la passe 1), annonces BODACC
vers la DILA (lot 6), transmission des dépôts à l'INPI (lot 7) -- et elle **intègre dans la base du greffe** trois flux reçus -- statuts
La Poste des LRAR Premium (lot 5, écritures par `Serveur/Socle/Echanges/FluxEntrants.cs` depuis le lot 12), comptes annuels déposés à
l'INPI et réponses du contrôle des pièces (lot 8). Rien ne part : aucun envoi CFT ni appel à un service extérieur, et chaque échange n'est
en service que pour les greffes de `Echanges:<Partenaire>:Greffes`, vide par défaut. Aucun partenaire n'est `couvert` : le reste de chaque
échange (envoi LRAR vers la plieuse, XML des annonces BODACC, liasses CFE, récupération sur l'API de l'INPI…) est fait par RIG v2, écart
nommé sur sa ligne.

**Lot 3 (19/12/2026, fil conv-2860)** : premier échange refait par la V3 elle-même, les **avis RCS pour la Banque de France**
(EDI « BDF_RCS ») : la V3 les extrait de sa base et construit le fichier de la V2 à l'octet près ; elle le **dépose** dans un
dossier, elle ne l'envoie pas encore (envoi CFT : reste à faire). Détail, preuve et mise en service : section 3.

## Bilan

| | Éléments | couvert | partiel | absent | sans objet | % couvert (hors sans objet) |
|---|---|---|---|---|---|---|
| Programmes des sources | 123 | 1 | 12 | 92 | 18 | 1,0 % |
| Échanges par partenaire | 12 | 0 | 5 | 7 | 0 | 0,0 % |

Re-mesuré le 31/12/2026 (lot 22 du plan-30d57fd7, contre RIG v2 2026.6.6) : programmes = 47 / 50 / 62 / 122 sur 281 ; échanges = 14 / 2 / 0 / 0 sur 16. Ce que RIG v2 a changé depuis le 31/08 repasse « partiel » : `docs/reconstruction/couverture-v2/changements-v2.md`.

Re-mesuré le 20/12/2026 sur le code réuni de la passe 3 (lot 9 du plan-5c192605, commit `a217d3f1`, `.\tests.ps1 CouvertureV2 -Detail`, code 0) : mêmes chiffres ; reste 104 programmes (38 / 14 / 49 / 3) et 12 échanges (11 / 1 / 0 / 0). Les lots 2 à 8 de la passe 3 ont enrichi les lignes BODACC, INPI / RNE et LRAR électroniques sans en couvrir aucune : envoi extérieur, retours et autres formalités restent à faire.

Re-mesuré à la fin de la passe 2 (lot 9 du plan-e9308773, `.\tests.ps1 CouvertureV2 -Detail`, code 0), puis relancé au lot 13 le 20/12/2026 sur le commit `5cedd37f` (lots 11 et 12 compris) : mêmes chiffres, bloc « MESURE » ; bloc « RESTE PAR PRIORITÉ » (P1 / P2 / P3 / P4) : programmes 104 (38 / 14 / 49 / 3), partenaires 12 (11 / 1 / 0 / 0). Fin de la passe 1 : programmes 1 / 7 / 97 / 18, partenaires 0 / 1 / 11 / 0. Passés « partiel » à la passe 2 : EdiPlieuse et « LRAR électroniques » (lot 5), EdiBodacc et « BODACC » (lot 6), EdiINPISupDoubleOrig et « INPI / RNE » (lot 7), EdiFluxGenerique, EdiDematPjControle et « Dépôts dématérialisés » (lot 8).

## 1. Programmes de RIG v2

| Programme | Rôle | Source V2 | Statut | Preuve V3 | Usage réel (RIG_DEV) | Priorité |
|---|---|---|---|---|---|---|
| AchivageBordereauxInscription | Inscriptions — archivage des bordereaux | Outils/Exe/Batch/AchivageBordereauxInscription/AchivageBordereauxInscription.csproj | absent | recherche : « AchivageBordereauxInscription » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| AdminEdition | Éditions — administration des files d'édition | Outils/Exe/RIG/AdminEdition/AdminEdition/AdminEdition.csproj | absent | recherche : « AdminEdition » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| AideReintegrationPli_DI | Plieuse — aide à la réintégration d'un pli | Outils/Exe/Plieuse/AideReintegrationPli_DI/AideReintegrationPli_DI.csproj | absent | recherche : « AideReintegrationPli_DI » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| AlerteRetardPlieuse | Plieuse — alerte sur un retard | Outils/Exe/Plieuse/AlerteRetardPlieuse/AlerteRetardPlieuse.csproj | absent | recherche : « AlerteRetardPlieuse » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| AmiDatamatrix | Exploitation — datamatrix des documents | Exploit/Exe/AmiDatamatrix/AmiDatamatrix.csproj | absent | recherche : « AmiDatamatrix » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| ArchivageGed | GED — archivage de la GED | Edi/Exe/EdiBatch/ArchivageGed/ArchivageGed.csproj | couvert | même travail que EdiArchivageGedDemat, qui a pris sa suite (actes et liasses reçus rangés en GED) : `Serveur/Socle/Echanges/ArchivageDepotsRecus.cs`, `tests/EchangesCheck/ArchivageDepotsRecus.cs` (lot 6 du plan-30d57fd7) | DEMAT_DAS : 1 748 et liasses : 30 938 archivés depuis 2025, derniers 24/03/2026 | — |
| ArchiveEdiBase | EDI — archivage de la base EDI | Edi/Exe/ArchiveEdiBase/ArchiveEdiBase.csproj | sans objet | déplace les vieux flux de la base EDI_GREFFE de RIG v2 vers des bases annuelles ; la V3 n'a pas cette base, ses flux sont dans la base du greffe | aucune table du greffe | — |
| ArchiveRepertoire | Exploitation — archive un dossier de fichiers | Outils/Exe/Batch/ArchiveRepertoire/ArchiveRepertoire.csproj | absent | recherche : « ArchiveRepertoire » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| ArchiveRig | Exploitation — archive les données anciennes de RIG | Outils/Exe/Batch/ArchiveRig/ArchiveRig.csproj | absent | recherche : « ArchiveRig » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| BatchAzureServiceBus | Échanges — transport des messages Azure Service Bus (registre des sûretés mobilières) | Outils/Exe/Batch/BatchAzureServiceBus/BatchAzureServiceBus.csproj | absent | recherche : « BatchAzureServiceBus » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| BatchClientAlertes | Alertes — client du service en ligne de commande | Outils/Exe/SERVICES/BatchClientAlertes/BatchClientAlertes.csproj | sans objet | essai du service d'alertes | non mesuré dans RIG_DEV (aucune table propre) | — |
| BatchIA | Comptes annuels — analyse d'un dépôt par l'IA | Outils/Exe/Batch/BatchIA/BatchIA.csproj | absent | recherche : « BatchIA » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| BatchIAssistJUD | Judiciaire — assistance de l'IA sur un document | Outils/Exe/Batch/BatchIAssistJUD/BatchIAssistJUD.csproj | absent | recherche : « BatchIAssistJUD » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| BatchOCR | GED — reconnaissance du texte d'un document | Outils/Exe/Batch/BatchOCR/BatchOCR.csproj | absent | recherche : « BatchOCR » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| BC_EdiEntrantTraiterFichier | Dématérialisation — traitement des fichiers entrants des notifications | Edi/DLL/EdiMetier/EdiNotification/Exe/BC_EdiEntrantTraiterFichier/BC_EdiEntrantTraiterFichier.csproj | partiel | lot 15 du plan-9ec7f16d : les zips reçus des autres greffes sont lus et intégrés par `Serveur/Socle/Echanges/NotificationsGreffes.cs` et `Serveur/Socle/Echanges/NotificationsReponses.cs` (`tests/EchangesCheck/Notifications.cs`), voir EdiNotification | DEMAT_NOTIF : 11 449 lignes, dernière 25/03/2026, 1 810 depuis 2025 | 6 (P1) |
| BC_EdiSortantEnvoyerFichier | Dématérialisation — envoi des fichiers sortants des notifications | Edi/DLL/EdiMetier/EdiNotification/Exe/BC_EdiSortantEnvoyerFichier/BC_EdiSortantEnvoyerFichier.csproj | partiel | lot 15 du plan-9ec7f16d : le zip est préparé par `Serveur/Socle/Echanges/NotificationsEmises.cs` ; reste l'envoi réel, voir EdiNotification | DEMAT_NOTIF : 11 449 lignes, dernière 25/03/2026, 1 810 depuis 2025 | 6 (P1) |
| CftDispatch | Transport CFT — répartition des fichiers reçus par CFT | Edi/Exe/EdiBatch/CftDispatch/CftDispatch.csproj | sans objet | dépile la file MSMQ de la machine CFT de RIG v2 et y lance un programme ; la V3 relève elle-même les fichiers reçus (`Serveur/Socle/Echanges/TransportFichiers.cs`) | file MSMQ de la machine, aucune table | — |
| CFTmail | Transport CFT — envoi de courriels du transport CFT | Edi/Exe/EdiBatch/CFTmail/CFTmail.csproj | sans objet | courriel de panne lancé par CFT, réglé dans le registre Windows de la machine de RIG v2 ; un envoi en erreur est dit par la V3 (`Serveur/Socle/Echanges/TransportFichiers.cs`) et par la supervision | registre de la machine, aucune table | — |
| CftReceive | Transport CFT — réception CFT | Edi/Exe/EdiBatch/CftReceive/CftReceive.csproj | sans objet | empile dans la file MSMQ de la machine CFT de RIG v2 ; la V3 relève elle-même les fichiers reçus (`Serveur/Socle/Echanges/TransportFichiers.cs`) | file MSMQ de la machine, aucune table | — |
| ClientAlertes | Alertes — client du service | Outils/Exe/SERVICES/ClientAlertes/ClientAlertes.csproj | sans objet | essai du service d'alertes | non mesuré dans RIG_DEV (aucune table propre) | — |
| ClientCV | Technique — Client CV | Outils/Exe/SERVICES/ServiceModele/ClientCV/ClientCV.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| ClientHttpsCertsign | Signature — appel du service Certsign | Outils/Exe/Batch/ClientHttpsCertsign/ClientHttpsCertsign/ClientHttpsCertsign.csproj | absent | recherche : « ClientHttpsCertsign » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| ClotureDiligenceSDBE | Reprise ponctuelle — Cloture Diligence SDBE | Outils/Exe/BatchOneShot/ClotureDiligenceSDBE/ClotureDiligenceSDBE.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| CnxDistante | Outil d'Amitel — Cnx Distante | Outils/Exe/OutilExploit/CnxDistante/CnxDistante.csproj | sans objet | outil de développement, de livraison ou de réparation de RIG v2, jamais lancé par un greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| CommandeBilansEtActes | Commandes web — bilans et actes commandés | Outils/Exe/Batch/CommandeBilansEtActes/CommandeBilansEtActes.csproj | partiel | les commandes web et leurs pièces sont servies par la V3 (`Serveur/Socle/Echanges/InfogreffeCommandes.cs`, `Serveur/Socle/EcransMain/EnvoisCommandesWeb.cs`) ; ce programme n'a pas été comparé | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| CommandeBorneLyon | Commandes — borne d'accueil de Lyon | Outils/Exe/Batch/CommandeBorneLyon/CommandeBorneLyon.csproj | absent | seul son contrôle du mot de passe d'un client est cité (Serveur/Socle/EcransMain/EcritureClients.cs) ; la borne n'est pas servie | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| ComparaisonXml | Outil — compare deux fichiers XML | Outils/Exe/Batch/ComparaisonXml/ComparaisonXml.csproj | sans objet | outil de développement | non mesuré dans RIG_DEV (aucune table propre) | — |
| ComptageEditions | Outil d'Amitel — Comptage Editions | Outils/Exe/OutilExploit/ComptageEditions/ComptageEditions.csproj | sans objet | outil de développement, de livraison ou de réparation de RIG v2, jamais lancé par un greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| ConcatPDF | Éditions — réunit des PDF | Outils/Exe/Batch/ConcatPDF/ConcatPDF.csproj | partiel | la V3 réunit ses PDF elle-même (`Serveur/Socle/Editions/DocumentPdf.cs`), sans ce programme | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| ConsoleExploit | Exploitation — console d'exploitation d'Amitel | Exploit/Exe/ConsoleExploit/ConsoleExploit.csproj | sans objet | programme d'essai : il ouvre un message et s'arrête | aucun usage | — |
| ControlImpression | Plieuse — contrôle des plis imprimés, affranchissement, adresses douteuses | Outils/Exe/Plieuse/ControlImpression/ControlImpression.csproj | absent | recherche : « ControlImpression » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| CoquilleVide | Technique — Coquille Vide | Outils/Exe/SERVICES/ServiceModele/CoquilleVide/CoquilleVide.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| CorrectifDemandeLinkInscriptions | Reprise ponctuelle — Correctif Demande Link Inscriptions | Outils/Exe/BatchOneShot/CorrectifDemandeLinkInscriptions/CorrectifDemandeLinkInscriptions.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| CorrectifDemandesDCARetraitDuRole | Reprise ponctuelle — Correctif Demandes DCARetrait Du Role | Outils/Exe/BatchOneShot/CorrectifDemandesDCARetraitDuRole/CorrectifDemandesDCARetraitDuRole.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| CorrectifDomicileEluIdAdresseNull | Reprise ponctuelle — Correctif Domicile Elu Id Adresse Null | Outils/Exe/BatchOneShot/CorrectifDomicileEluIdAdresseNull/CorrectifDomicileEluIdAdresseNull.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| CorrectifINJOKHD | Reprise ponctuelle — Correctif INJOKHD | Outils/Exe/BatchOneShot/CorrectifINJOKHD/CorrectifINJOKHD.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| CorrectifOldInjDcaPvNonDepot | Reprise ponctuelle — Correctif Old Inj Dca Pv Non Depot | Outils/Exe/BatchOneShot/CorrectifOldInjDcaPvNonDepot/CorrectifOldInjDcaPvNonDepot.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| CreateDiligenceRcsParametre | Reprise ponctuelle — Create Diligence Rcs Parametre | Outils/Exe/BatchOneShot/CreateDiligenceRcsParametre/CreateDiligenceRcsParametre.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| CreateMessageQueue | Outil d'Amitel — Create Message Queue | Outils/Exe/OutilExploit/CreateMessageQueue/CreateMessageQueue.csproj | sans objet | outil de développement, de livraison ou de réparation de RIG v2, jamais lancé par un greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| CreationExercicesClos | Comptes annuels — crée les exercices clos manquants | Outils/Exe/Batch/CreationExercicesClos/CreationExercicesClos.csproj | partiel | la V3 crée les exercices manquants dans ses traitements de nuit (`Serveur/Socle/Exploitation/ExercicesManquants.cs`) ; pas comparé à ce programme | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| CreationFileEdition | Outil d'Amitel — Creation File Edition | Outils/Exe/OutilExploit/CreationFileEdition/CreationFileEdition.csproj | sans objet | outil de développement, de livraison ou de réparation de RIG v2, jamais lancé par un greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| CreerDiligenceRcsSurDossier | Reprise ponctuelle — Creer Diligence Rcs Sur Dossier | Outils/Exe/BatchOneShot/CreerDiligenceRcsSurDossier/CreerDiligenceRcsSurDossier.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| CreerDiligenceRcsSurInstanceSuiteMigration | Reprise ponctuelle — Creer Diligence Rcs Sur Instance Suite Migration | Outils/Exe/BatchOneShot/CreerDiligenceRcsSurInstanceSuiteMigration/CreerDiligenceRcsSurInstanceSuiteMigration.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| CreerSurveillancesSDIVBE47Et47_1 | Reprise ponctuelle — Creer Surveillances SDIVBE47Et47_1 | Outils/Exe/BatchOneShot/CreerSurveillancesSDIVBE47Et47_1/CreerSurveillancesSDIVBE47Et47_1.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| DebloquerFileDiffereeLot1 | Éditions — débloque la file d'édition différée du RCS | Outils/Exe/Batch/DebloquerFileDiffereeLot1/DebloquerFileDiffereeLot1.csproj | partiel | la V3 a ses files différées (`Serveur/Socle/Impression/FilesDifferees.cs`) ; pas ce déblocage | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| DeleteColonneEnX | Outil d'Amitel — Delete Colonne En X | Outils/Exe/OutilExploit/DeleteColonneEnX/DeleteColonneEnX.csproj | sans objet | outil de développement, de livraison ou de réparation de RIG v2, jamais lancé par un greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| DeleteWordHTML | Outil d'Amitel — Delete Word HTML | Outils/Exe/OutilExploit/DeleteWordHTML/DeleteWordHTML.csproj | sans objet | outil de développement, de livraison ou de réparation de RIG v2, jamais lancé par un greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| DetectionCabJud | Judiciaire — lit les codes-barres des documents numérisés | Outils/Exe/Batch/DetectionCabJud/DetectionCabJud.csproj | absent | citée comme non faite dans Serveur/Socle/EcransGeneres/EcrivainSignatureElectronique.cs | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| DispatchMsgAutreCommon | Technique — Dispatch Msg Autre Common | Outils/Exe/SERVICES/ServiceBatch/DispatchMsgAutreCommon/DispatchMsgAutreCommon.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| DivergenceEnMasse | Reprise ponctuelle — Divergence En Masse | Outils/Exe/BatchOneShot/DivergenceEnMasse/DivergenceEnMasse.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| DocToPDFCridon | Exploitation — conversion de documents en PDF (Cridon) | Exploit/Exe/DocToPDF/DocToPDFCridon.csproj | absent | recherche : « DocToPDFCridon » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| EdiAdmin | EDI — administration des flux EDI (paramétrage, tâches planifiées) | Edi/Exe/EdiAdmin/EdiAdmin.csproj | partiel | lot 7 du plan-30d57fd7 : l'horaire, les greffes et le dernier passage de chaque traitement et échange sont publiés par la supervision (`Serveur/Socle/Supervision/Surveillant.cs`, route /socle/supervision/etat). Reste : aucun écran ne les montre (celui de la supervision a été retiré le 03/12/2026) ni ne relance un flux | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| EdiAdminResources | EDI — ressources de l'administration des flux EDI | Edi/DLL/EdiAdminResources/EdiAdminResources.csproj | sans objet | bibliothèque de EdiAdmin | non mesuré dans RIG_DEV (aucune table propre) | — |
| EdiAJMJ | Dématérialisation — dépôts dématérialisés des administrateurs et mandataires judiciaires | Edi/DLL/EdiMetier/EdiAJMJ/EdiAJMJ.csproj | couvert | lot 15 du plan-9ec7f16d : le dépôt d'un mandataire est reçu et intégré (`Serveur/Socle/Echanges/DematMandataires.cs`) ; `tests/EchangesCheck/DematMandataires.cs` rejoue tous ceux encore gardés pour le greffe 3801 : 52 sur 53 comme RIG v2. Lot 31 : la V3 va lire elle-même le coffre-fort du greffe chez Infogreffe (`Serveur/Socle/Echanges/CoffreMandataires.cs`, `tests/EchangesCheck/CoffreMandataires.cs`), 42 appels sur 42 et 20 zips sur 20 identiques au code de RIG v2 contre un faux service local ; voir « Notifications judiciaires, demandes de contrôle, coffre-fort des mandataires » plus bas. Reste : l'appel réel | DEMAT_CFEC_AJMJ : 2 949 lignes | — |
| EdiArchivageGedDemat | Dématérialisation — archivage en GED des dépôts dématérialisés | Edi/DLL/EdiMetier/EdiArchivageGedDemat/EdiArchivageGedDemat.csproj | couvert | lot 6 du plan-30d57fd7 (25/12/2026) : comptes annuels, actes, liasses, bordereaux d'inscription, notifications des autres greffes et leurs réponses rangés en GED, purge hebdomadaire des dossiers refusés (`Serveur/Socle/Echanges/ArchivageDepotsRecus.cs`). Banc `tests/EchangesCheck/ArchivageDepotsRecus.cs` contre RIG_DEV : 103/103, 75/75 et 49/49 actes, 56/56 passages, 30/30 bordereaux, 50/50 notifications, 50/50 réponses ; rejoués sans doublon. Éteint : `Echanges:Archivage:Greffes` ; purge si `Echanges:Archivage:Purger` = oui. Non reprises : les occultations d'adresse « B… » (1 archivée sur 150 depuis 2025) ; page de garde sans sceau ni code-barres | DEMAT_DCA : 88 148 lignes, dernière 02/12/2026, 23 804 depuis 2025 | — |
| EdiBanqueFrance | Banque de France — flux Banque de France (jugements, FIBEN) | Edi/DLL/EdiMetier/EdiBanqueFrance/EdiBanqueFrance.csproj | partiel | avis RCS et avis judiciaires faits depuis la base V3 (`Serveur/Socle/Echanges/AvisRcsBanqueDeFrance.cs`, `Serveur/Socle/Echanges/AvisJudiciairesBanqueDeFrance.cs`), comparés au code V2 compilé tel quel sur 328 et 34 vrais avis tirés au sort, 0 écart ; éteints par défaut. Reste : l'envoi réel ; voir « BODACC et Banque de France, jusqu'à la porte d'envoi » plus bas ; repassé partiel au lot 22 (31/12/2026) : RIG v2 a changé, à porter : un avis mal formé est écarté et signalé, les autres partent (`changements-v2.md`) | EDI_BDF : 42 360 lignes, dernière 08/09/2026, 2 698 depuis 2025 ; EDI_BDF_RCS : 271 546 lignes, dernière 24/03/2026, 23 970 depuis 2025 | 9 (P1) |
| EdiBase | EDI — socle commun des flux EDI (base EDI_GREFFE, fichiers entrants et sortants) | Edi/DLL/EdiBase/EdiBase.csproj | sans objet | bibliothèque des programmes EDI ci-dessous | non mesuré dans RIG_DEV (aucune table propre) | — |
| EdiBeDivergence | INPI / RBE — réception des divergences de bénéficiaires effectifs | Edi/DLL/EdiMetier/EdiBeDivergence/EdiBeDivergence.csproj | couvert | lot 15 du plan-9ec7f16d : la réception est refaite (`Serveur/Socle/Echanges/DivergencesBeneficiaires.cs`), éteinte par défaut : affaire, demande DBEN, divergence, point contesté, rapport de contrôle, pièces et synthèse ; 275 signalements sur les 288 gardés par RIG v2 sont identiques (`tests/EchangesCheck/Divergences.cs`). Le portail est lu, accusé et répondu (`Serveur/Socle/Echanges/DivergencesPortail.cs`, `tests/EchangesCheck/DivergencesPortail.cs`), éteint par défaut : 192 réponses sur les 204 de RIG v2 identiques. L'agent accepte, refuse, rattache ou remet en vigueur (`Serveur/Socle/EcransGeneres/DecisionsSignalementV2.cs`, écran « Divergences BEN ») : 226 décisions sur 237 identiques (`tests/EchangesCheck/DivergencesDecisions.cs`). La déclaration d'Infogreffe (codes 7 et 9) est demandée par `Serveur/Socle/Echanges/DeclarationsDibe.cs`, éteinte par défaut. Reste : l'appel réel | DIVERGENCE_DEMAT : 288 lignes | — |
| EdiBodacc | BODACC — construction et envoi des annonces BODACC | Edi/DLL/EdiMetier/EdiBodacc/EdiBodacc.csproj | couvert | tout avis rédigé par la V3 depuis les données de l'annonce (`Serveur/Socle/Echanges/BodaccRedaction.cs`, `Serveur/Socle/Echanges/BodaccBordereau.cs`) : 56 024 annonces refaites, aucune refusée, 55 492 identiques à l'avis gardé par RIG v2, 532 écarts nommés ; fichiers, retours de la DILA et Polynésie (`Serveur/Socle/Echanges/BodaccAnnonces.cs`, `Serveur/Socle/Echanges/BodaccRetours.cs`) comparés au code V2 compilé tel quel : 510 annonces tirées au sort, 340 retours, 0 écart ; éteints par défaut. Reste : l'envoi réel ; voir « Avis BODACC rédigés par la V3 » plus bas | BODACC : 738 894 lignes, dernière 06/11/2026, 55 988 depuis 2025 | — |
| EdiBris | Europe (BRIS) — interconnexion des registres européens | Edi/DLL/EdiMetier/EdiBris/EdiBris.csproj | couvert | lot 19 du plan-30d57fd7 : notifications reçues (documents et demande au nom du dossier), accusé, réponse préparée d'après la décision de l'agent (`Serveur/Socle/Echanges/RegistresEuropeens.cs`, `Serveur/Socle/Echanges/SyntheseBris.cs`), éteintes par défaut : 512 documents de synthèse et 30 fichiers sur 30 égaux à RIG v2 compilé, 11 réponses du greffe 3801 sur 11 (`tests/EchangesCheck/RegistresEuropeens.cs`). Reste : l'envoi réel ; voir « Notifications européennes (BRIS) » en fin de page | 106 reçus et 51 réponses depuis 09/2024, dernier 17/02/2026 | — |
| EdiCasierJudiciaire | Casier judiciaire — envois au casier judiciaire national | Edi/DLL/EdiMetier/EdiCasierJudiciaire/EdiCasierJudiciaire.csproj | couvert | `Serveur/Socle/Echanges/CasierJudiciaireNational.cs` ; 181/181 demandes : la ligne de 403 caractères que RIG v2 a envoyée et son flux ; 165/165 retours (`tests/EchangesCheck/JudiciaireInterdits.cs`). Les trois listes papier du retour sont faites (TRCJNRET, lot 24, 20 sur 20 : `ecrans.md`). Écart : un fichier par greffe au lieu d’un pour tous. Version livrée 2026.6.5 suivie (lot 40) : la réponse de chaque casier est classée en annexe de la formalité, au dossier numérique (`Serveur/Socle/Echanges/CasierDossierNumerique.cs`) ; un document par agent commercial, un groupé par formalité pour les dirigeants, reporté tant que la formalité n’est pas inscrite, aucun si elle est close ; 12 795/12 795 retours et 10 510/10 510 documents comme le code de RIG v2 compilé (`tests/EchangesCheck/CasierDossierNumerique.cs`). Reste : l’envoi réel | CASIER_JUDICIAIRE : 12 805 demandes envoyées depuis 2025 | — |
| EdiCfe | INPI / CFE — ÉMISSION des liasses CFE au format REGENT vers les organismes (LiasseCfeEdiSortant, LiasseCfeCompleteEdiSortant : la liasse XML que RIG v2 génère à l'étape d'émission ; relu le 19/12/2026, lot 7 de la passe 2) | Edi/DLL/EdiMetier/EdiCfe/EdiCfe/EdiCfe.csproj | couvert | lot 15 du plan-9ec7f16d : la liasse REGENT est rédigée depuis les données de la V3 (`Serveur/Socle/Echanges/LiassesRegent.cs`, `Serveur/Socle/Echanges/LiassesRegentNorme.cs`), puis réunie le soir en un fichier par organisme (`Serveur/Socle/Echanges/LiassesRegentEnvoi.cs`), éteint par défaut. `tests/EchangesCheck/LiassesRegent.cs` : 4 056 liasses sur 4 226 identiques au caractère près à LIAFILE_XML (toutes celles du 01/07/2025 au 01/04/2026), les 14 flux et les 3 fichiers gardés par RIG v2 identiques à l'octet. Reste : l'envoi réel ; 14 liasses refusées en le disant : voir « Liasses REGENT » plus bas | CFE_LIASSE_XML_FILE : 7 370 liasses émises depuis 2025, dernière envoyée le 24/03/2026 | 9 (P1) |
| EdiChiffresCles | Infogreffe — chiffres clés des comptes annuels | Edi/DLL/EdiMetier/EdiChiffresCles/EdiChiffresCles.csproj | couvert | lot 6 du plan-30d57fd7 : fichier BILINTERGRF reçu et rangé (`Serveur/Socle/Echanges/ChiffresClesRecus.cs`). Banc `tests/EchangesCheck/ChiffresClesRecus.cs` : un fichier réel entier, 2 006 bilans, 529 états, 504 chiffres et 514 actes identiques. Éteint : `Echanges:ChiffresCles:Greffes` | non mesuré dans RIG_DEV (aucune table propre) | — |
| EdiClassXSD | EDI — classes des schémas XSD des flux | Edi/DLL/EdiClassXSD/EdiClassXSD.csproj | sans objet | bibliothèque des programmes EDI | non mesuré dans RIG_DEV (aucune table propre) | — |
| EdiCmdWeb | Commandes web — réception et intégration des commandes web Infogreffe | Edi/DLL/EdiMetier/EdiCmdWeb/EdiCmdWeb.csproj | couvert | réception, intégration et réponse par la V3 seule : `Serveur/Socle/Echanges/InfogreffeCommandes.cs`, `Serveur/Socle/Echanges/InfogreffeXsd.cs`, `Serveur/Socle/Echanges/InfogreffeAdresse.cs`, `Serveur/Socle/Echanges/InfogreffePlis.cs` ; verdicts par `Serveur/Socle/EcransMain/AutomateCommandesWeb.cs`. Comparaison et écarts : ligne CMD_WEB d'`ecrans.md`. Mise en service, greffe par greffe, le jour où sa base RIG v2 est coupée : `Echanges:Infogreffe:CommandesGreffes` (vide = éteint), `:DossierReception`, `Echanges:DossierSortie`, et, repris de la base EDI de RIG v2, `Echanges:Infogreffe:CodeNumTransmission`, `:TypeFichier`, `:Plateforme`, `:Version`, `:CodeDestinataire`, `Echanges:Infogreffe:<greffe>:CodeClient`, `:CodeAbonne`, `:CodeGreffeExtelia` ; le dernier numéro de transmission de RIG v2 est à reprendre avant le premier fichier. Courriels d'alerte d'une pièce non numérisée, au greffe et à Amitel : `Serveur/Socle/Echanges/InfogreffeAlertes.cs` (lot 30), éteints par défaut. L'envoi passe par le connecteur commun (`Serveur/Socle/Echanges/TransportFichiers.cs`). Reste : l'échange réel | COMMANDE_WEB : 3 513 lignes, dernière 17/12/2026, 3 513 depuis 2025 | — |
| EdiCmdWebLocal | Commandes web — commandes du site web local du greffe | Edi/DLL/EdiMetier/EdiCmdWebLocal/EdiCmdWebLocal.csproj | couvert | la V3 lit la base du site, compose le même fichier et reçoit la commande : `Serveur/Socle/Echanges/SiteWebCommandes.cs`, éteint par défaut. 73 fichiers sur 73 refaits à l'identique (60 tirés au sort sur 380, et tous ceux qui demandent un état d'endettement) ; voir « Infogreffe et site web du greffe » plus bas | WEB_DEMANDE : 14 468 lignes, dernière 17/03/2026, 420 depuis 2025 | 4 (P2) |
| EdiCoffreFort | Coffre-fort — transmission des dépôts au coffre-fort électronique | Edi/DLL/EdiMetier/EdiCoffreFort/EdiCoffreFort.csproj | couvert | lot 20 du plan-30d57fd7 (31/12/2026) : dépôts créés, fichier et pièces, trois retours et suivi à l'écran (`Serveur/Socle/Echanges/CoffreFortDepots.cs`, `Serveur/Socle/Echanges/CoffreFortRetours.cs`, `Serveur/Socle/EcransMain/LectureCoffreFort.cs`) ; `tests/EchangesCheck/CoffreFort.cs` : 74 dépôts sur 75 tirés au sort égaux au fichier parti, 264 flux sur 267 gardés égaux à l'octet, circuit joué deux fois sans doublon ; éteint par défaut, voir « Coffre-fort électronique » plus bas | DEMAT_CFEC : 63 601 depuis 2025, dernier envoi 24/03/2026 | — |
| EdiCorrEvnEdiBdfRcs | Banque de France — correctif à la demande des événements RCS envoyés à la Banque de France | Edi/DLL/EdiMetier/EDICorrectifALaDemande/EdiCorrectifEvenementEdiBdfRcs/EdiCorrEvnEdiBdfRcs.csproj | couvert | `Serveur/Socle/Echanges/CorrectifsBanqueDeFrance.cs`, comparé au code V2 compilé tel quel sur 28 vrais avis (18 « libellé inconnu », 10 sans SIREN), 0 écart ; éteint par défaut ; voir « BODACC et Banque de France, jusqu'à la porte d'envoi » plus bas | EDI_BDF_RCS : 271 546 lignes, dernière 24/03/2026, 23 970 depuis 2025 | — |
| EdiCorrSirenBdfRcs | Banque de France — correctif à la demande des SIREN envoyés à la Banque de France | Edi/DLL/EdiMetier/EDICorrectifALaDemande/EdiCorrectifNumSirenEdiBdfRcs/EdiCorrSirenBdfRcs.csproj | couvert | `Serveur/Socle/Echanges/CorrectifsBanqueDeFrance.cs`, comparé au code V2 compilé tel quel sur 28 vrais avis (18 « libellé inconnu », 10 sans SIREN), 0 écart ; éteint par défaut ; voir « BODACC et Banque de France, jusqu'à la porte d'envoi » plus bas | EDI_BDF_RCS : 271 546 lignes, dernière 24/03/2026, 23 970 depuis 2025 | — |
| EdiCpteClient | Facturation — comptes clients (échange de soldes) | Edi/DLL/EdiMetier/EdiCpteClient/EdiCpteClient.csproj | couvert | lot 6 du plan-30d57fd7 : comptes clients extraits et zippés pour Infogreffe (`Serveur/Socle/Echanges/InfogreffeComptesClients.cs`). Banc `tests/EchangesCheck/InfogreffeComptesClients.cs` : 3 zips sur 3 (52 comptes) identiques. Éteint : `Echanges:Infogreffe:TransmissionsGreffes` | non mesuré dans RIG_DEV (aucune table propre) | — |
| EdiDemandeKbis | Infogreffe — demandes de Kbis | Edi/Exe/EdiBatch/EdiDemandeKbis/EdiDemandeKbis.csproj | absent | programme d'essai : `isTest = true` écrit en dur dans son Program.cs, il rejoue 10 000 vieilles commandes de TransInfogreffe et saute les Kbis ; les vraies demandes de Kbis arrivent par EdiCmdWeb (ligne plus haut). Recherche : « EdiDemandeKbis » cité nulle part dans le code V3 | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| EdiDemandeSaisieDCA | Dématérialisation — demandes de saisie des comptes annuels d'Infogreffe (EDI « DPCA_DEMANDE_SAISIE » : le zip reçu est recopié dans un dossier, DemandeSaisieDCAEdiEntrant.cs ; relu le 19/12/2026, lot 8 de la passe 2) | Edi/DLL/EdiMetier/EdiDemandeSaisieDCA/EdiDemandeSaisieDCA.csproj | absent | recherche : « EdiDemandeSaisieDCA » cité nulle part dans le code V3 ; plus aucun fichier reçu : les comptes annuels arrivent de l'INPI (EDI INPI_DCA, ligne EdiFluxGenerique) | EDI_GREFFE_2025 : 0 fichier DPCA_DEMANDE_SAISIE (lu le 19/12/2026) | 0 (P4) |
| EdiDematDCA | Dématérialisation — réception des comptes annuels dématérialisés par l'ancienne plateforme Infogreffe (EDI « DEMAT_DCA » et ses retours DEMAT_DCA_AR / _CT / _CINPI : DematDCAEdiEntrant.cs ; relu le 19/12/2026, lot 8 de la passe 2) | Edi/DLL/EdiMetier/EdiDematDCA/EdiDematDCA.csproj | absent | plus aucun dépôt par ce chemin : les 23 804 lignes DEMAT_DCA de RIG_DEV depuis 2025 sont toutes d'origine INPI_DCA, que la V3 reçoit et intègre (`Serveur/Socle/Echanges/DematComptesAnnuels.cs`, ligne EdiFluxGenerique) ; la V3 lit aussi les demandes DCADEMAT (`Serveur/Socle/EcransGeneres/LecteurComptesAnnuels.cs`) | EDI_GREFFE_2025 : 0 fichier DEMAT_DCA ; DEMAT_DCA d'origine DEMAT_DCA depuis 2025 : 0 (lu le 19/12/2026) | 0 (P4) |
| EdiDematIP | Dématérialisation — injonctions de payer dématérialisées | Edi/DLL/EdiMetier/EdiDematIP/EdiDematIP.csproj | sans objet | ne sert plus : `select FICENT_CODE_EDI, count(*) from FICHIER_ENTRANT where FICENT_DATE_CREATION >= '20250101' and FICENT_CODE_EDI in ('DEMAT_IP') group by FICENT_CODE_EDI` sur EDI_GREFFE_2025 (25/12/2026) : aucune ligne. Les injonctions de payer en ligne arrivent par le Tribunal Digital, déjà reçu (`Serveur/Socle/Echanges/TribunalDigital.cs`, code CREFO_JUD_REQ_IP) | 0 depuis 2025 | — |
| EdiDematPjControle | Dématérialisation — contrôle des pièces jointes : réception et intégration des réponses JSON de l'océriseur d'Amitel (EDI « DEMAT_PJ_CONTROLE », EdiDematPjControleEdiEntrant.cs) | Edi/DLL/EdiMetier/EdiDematPjControle/EdiDematPjControle.csproj | couvert | lot 8 de la passe 2 : la V3 prend les réponses déposées, les intègre dans DEMAT_PJ_CONTROLE et écrit la référence du flux (`Serveur/Socle/Echanges/DematControlePieces.cs`, `Serveur/Socle/Echanges/DematReception.cs`) ; `tests/EchangesCheck/Demat.cs` rejoue 26 réponses réelles de la copie de dev : état, code et message d'erreur, réponse gardée et référence du flux (16, lue dans EDI_GREFFE_2024) égaux à RIG v2, 0 écart. Lot 31 du plan-9ec7f16d : la DEMANDE de contrôle est préparée (`Serveur/Socle/Echanges/DemandesControlePieces.cs`, `tests/EchangesCheck/DemandesControle.cs`), 2 979 sur 3 000 tirées au sort comme RIG v2 et 3 000 fichiers sur 3 000 identiques à l'octet à son code ; voir « Notifications judiciaires, demandes de contrôle, coffre-fort des mandataires » plus bas. Le texte d'une réponse gardée est remis en forme comme la V2 actuelle, sans comparaison à l'octet (les fichiers reçus d'origine ne sont plus conservés). Reste : l'envoi réel au lecteur | DEMAT_PJ_CONTROLE : 117 094 lignes, dernière 20/07/2026, 80 671 depuis 2025 ; EDI_GREFFE_2025 : 1 345 778 flux intégrés | — |
| EdiDocaPost | Correctif à la demande — intègre les dates de première immatriculation d'un fichier envoyé par DocaPost (EdiDocaPostDateImmat.cs:11-14 de la V2, relu le 19/12/2026, lot 5 de la passe 2) ; ce n'est pas un échange LRAR : les LRAR électroniques passent par EdiPlieuse | Edi/DLL/EdiMetier/EDICorrectifALaDemande/EdiDocaPost/EdiDocaPost.csproj | absent | recherche : « EdiDocaPost » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre ; le volume LRAR_DEMAT inscrit ici avant le 19/12/2026 est celui d'EdiPlieuse) | 1 (P3) |
| EdiDocVerif | Dématérialisation — vérification des documents reçus | Edi/DLL/EdiMetier/EdiDocVerif/EdiDocVerif.csproj | sans objet | ne sert plus : `select FICENT_CODE_EDI, count(*) from FICHIER_ENTRANT where FICENT_DATE_CREATION >= '20250101' and FICENT_CODE_EDI in ('DOCVERIF_PASSWORD') group by FICENT_CODE_EDI` sur EDI_GREFFE_2025 (25/12/2026) : aucune ligne, ni en sortie | 0 depuis 2025 | — |
| EdiEntrantIntegrerRig | EDI automate — intégration dans RIG des fichiers reçus | Edi/Exe/EdiAutomate/EdiEntrantIntegrerRig/EdiEntrantIntegrerRig.csproj | absent | recherche : « EdiEntrantIntegrerRig » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | EDI_FICHIER : 21 277 lignes, dernière 24/03/2026, 3 409 depuis 2025 | 9 (P1) |
| EdiEntrantRecevoirFichier | EDI automate — réception des fichiers entrants | Edi/Exe/EdiAutomate/EdiEntrantRecevoirFichier/EdiEntrantRecevoirFichier.csproj | absent | recherche : « EdiEntrantRecevoirFichier » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | EDI_FICHIER : 21 277 lignes, dernière 24/03/2026, 3 409 depuis 2025 | 9 (P1) |
| EdiEntrantTraiterFichier | EDI automate — traitement des fichiers entrants | Edi/Exe/EdiAutomate/EdiEntrantTraiterFichier/EdiEntrantTraiterFichier.csproj | absent | recherche : « EdiEntrantTraiterFichier » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | EDI_FICHIER : 21 277 lignes, dernière 24/03/2026, 3 409 depuis 2025 | 9 (P1) |
| EdiFeuillet1Cerfa | INPI / CFE — feuillet 1 du cerfa | Edi/DLL/EdiMetier/EdiFeuillet1Cerfa/EdiFeuillet1Cerfa.csproj | sans objet | ne sert plus : `select FICENT_CODE_EDI, count(*) from FICHIER_ENTRANT where FICENT_DATE_CREATION >= '20250101' and FICENT_CODE_EDI in ('FEUILLET1_CERFA') group by FICENT_CODE_EDI` sur EDI_GREFFE_2025 (25/12/2026) : aucune ligne, ni en sortie | 0 depuis 2025 | — |
| EdiFluxGenerique | EDI — flux génériques RCS | Edi/DLL/EdiMetier/EdiFluxGenerique/EdiFluxGenerique.csproj | partiel | lot 8 de la passe 2, lot 6 de la passe 3 et lot 15 du plan-9ec7f16d : tout l'échange avec le guichet unique est refait sauf l'appel réel. Réception des formalités de tous types (`Serveur/Socle/Echanges/InpiFormalites.cs`, `Serveur/Socle/Echanges/InpiLiasses.cs`), des actes et de leurs régularisations (`Serveur/Socle/Echanges/DematActes.cs`), des comptes et de leurs régularisations (`Serveur/Socle/Echanges/DematComptesAnnuels.cs`) ; récupération sur l'API et accusé (`Serveur/Socle/Echanges/InpiConnecteur.cs`) ; validations, refus et réclamations (`Serveur/Socle/Echanges/InpiReponses.cs`). Preuves dans « Échanges avec l'INPI et entre greffes » plus bas. Inscriptions d'office envoyées à l'INPI (`Serveur/Socle/Echanges/InpiOffice.cs`, `tests/EchangesCheck/InpiOffice.cs`) : 2 263 envois sur les 2 332 de RIG v2 identiques. Reste : l'appel réel à l'INPI. INPI_PJ_DEPOT (deux greffes d'outre-mer, arrêté le 24/11/2025) et INPI_RSM (jamais un échange de RIG v2) sont sans objet, requêtes dans « Notifications judiciaires, demandes de contrôle, coffre-fort des mandataires » plus bas. CREFO et MAJFO sont annulés dans la base EDI de RIG v2 (EDISOR_ANNULE = 1) ; repassé partiel au lot 22 (31/12/2026) : RIG v2 a changé, à porter : rapports d'office MORNR et MORBI vers l'INPI, mention non diffusable passée (`changements-v2.md`) | EDI_FICHIER : 21 277 lignes, dernière 24/03/2026, 3 409 depuis 2025 | 6 (P1) |
| EdiFluxGeneriqueJud | EDI — flux génériques judiciaires | Edi/DLL/EdiMetier/EdiFluxGeneriqueJud/EdiFluxGeneriqueJud.csproj | couvert | flux CREFO_JUD reçus par `Serveur/Socle/Echanges/TribunalDigital.cs` (lot 15 du plan-9ec7f16d), comparés à RIG v2 par `tests/EchangesCheck/JudiciaireTribunal.cs` ; relevé corrigé au lot 6 du plan-30d57fd7 | EDI_FICHIER : 21 277 lignes, dernière 24/03/2026, 3 409 depuis 2025 | — |
| EdiFluxTRID | Tribunal digital — échanges avec le tribunal digital | Edi/DLL/EdiMetier/EdiFluxTRID/EdiFluxTRID.csproj | couvert | les saisines arrivent par un autre programme, EdiFluxGeneriqueJud (EDI CREFO_JUD et MAJFO_JUD), refait : `Serveur/Socle/Echanges/TribunalDigital.cs` ; 20/20 saisines tirées au sort intégrées comme RIG v2, 27/27 réponses aux octets que RIG v2 a envoyés, 11/11 retours du portail (`tests/EchangesCheck/JudiciaireTribunal.cs`). Documents du greffe vers le portail (EdiFluxTRID lui-même, 3 621 envois de cinq greffes) : `Serveur/Socle/Echanges/TribunalDigitalDocuments.cs`, 307/307 envois et 65/65 fichiers aux octets de RIG v2 (`tests/EchangesCheck/JudiciaireDocuments.cs`). Une édition en attente se destine au portail depuis le panneau « Éditions », après l'annuaire IDENUM (`Serveur/Socle/Echanges/AnnuaireIdenum.cs`, `Serveur/Socle/EcransGeneres/EditionTribunalDigital.cs`, `tests/EchangesCheck/JudiciaireAnnuaire.cs`, 60/60 requêtes et 8/8 lignes). Un document Word sans PDF est converti par le moteur de RIG v2 (40/40 au nombre de pages de RIG v2). L'annuaire des avocats par CNBF est interrogé avant IDENUM, comme RIG v2 depuis novembre 2026 (`Serveur/Socle/Echanges/AnnuaireCnbf.cs`, `tests/EchangesCheck/JudiciaireCnbf.cs`, 10 517/10 517 appels identiques et dans le même ordre). Reste : l'envoi réel. Voir « Avocats, Tribunal digital, annonces légales, interdits de gérer » plus bas | DEMAT_TRIBUNAL_DIGITAL_CREFO : 1 726 lignes, dernière 03/12/2026, 644 depuis 2025 | — |
| EdiFnig | FNIG — demandes au fichier national des interdits de gérer | Edi/DLL/EdiMetier/EdiFnig/EdiFnig.csproj | couvert | `Serveur/Socle/Echanges/InterditsDeGerer.cs`, `Serveur/Socle/Fnig/ConnecteurFnig.cs` ; 32/32 demandes depuis 2025 : la même requête que le client de RIG v2 compilé, reçue par un faux service local ; modification, désactivation, refus (`tests/EchangesCheck/JudiciaireInterdits.cs`). Sans objet : la demande tirée d’un casier judiciaire (`SELECT COUNT(*) FROM CASIER_JUDICIAIRE_FNIG WHERE CFNIG_ID_CSRJD IS NOT NULL AND CFNIG_DATE_CREATION >= '2023'` = 0). Reste : l’envoi réel | CASIER_JUDICIAIRE_FNIG : 583 lignes, dernière 16/03/2026, 32 depuis 2025 | — |
| EdiFraisRelanceDca | Facturation — frais de relance des comptes annuels | Edi/DLL/EdiMetier/EdiFraisRelanceDca/EdiFraisRelanceDca/EdiFraisRelanceDca.csproj | sans objet | échange annulé dans RIG v2 (EDISOR_ANNULE = 1 dans EDI_GREFFE_2025) : il n'envoie plus rien | DILIGENCE_RCS.DLGRC_DATE_EDI : 10 855 depuis 2025, la dernière le 17/01/2026, plus aucune ensuite | — |
| EdiFraude | Signalements — signalements de fraude | Edi/DLL/EdiMetier/EdiFraude/EdiFraude.csproj | sans objet | extraction ponctuelle : `select FLUSOR_CODE_EDI, count(*), min(FLUSOR_DATE_CREATION), max(FLUSOR_DATE_CREATION) from FLUX_SORTANT where FLUSOR_CODE_EDI like 'CCRF%' and FLUSOR_DATE_CREATION >= '20250101' group by FLUSOR_CODE_EDI` (EDI_GREFFE_2025) : CCRF_DCA 412, CCRF_IMMAT_PP 122, CCRF_IMMAT_RAD_AC 31, toutes le 07/07/2025 de 14:04 à 14:11, annulées, aucun fichier | une extraction le 07/07/2025 | — |
| EdiGEIDEDeCIx | Infogreffe GEIDE — demandes d'édition GEIDE / DeCIx | Edi/DLL/EdiMetier/EdiGEIDEDeCIx/EdiGEIDEDeCIx.csproj | couvert | partie commune des trois envois ci-dessous : `Serveur/Socle/Echanges/InfogreffeTransmissions.cs`, `Serveur/Socle/Echanges/InfogreffeRetours.cs`. Fichiers, accusés et retours comparés octet pour octet ; voir « Infogreffe et site web du greffe » plus bas | DEMAT_GEIDE_DDE_EDITION : 40 860 lignes, dernière 24/03/2026, 3 876 depuis 2025 | 6 (P1) |
| EdiGEIDEDeCIxJudDE | Infogreffe GEIDE — GEIDE / DeCIx judiciaire (demandes) | Edi/DLL/EdiMetier/EdiGEIDEDeCIxJudDE/EdiGEIDEDeCIxJudDE.csproj | couvert | décisions rédigées : `Serveur/Socle/Echanges/InfogreffeTransmissions.cs`. 139 index sur 139 refaits (5 greffes) ; voir « Infogreffe et site web du greffe » plus bas | DEMAT_GEIDE_DDE_EDITION : 40 860 lignes, dernière 24/03/2026, 3 876 depuis 2025 | 6 (P1) |
| EdiGEIDEDeCIxJudVI | Infogreffe GEIDE — GEIDE / DeCIx judiciaire (visualisation) | Edi/DLL/EdiMetier/EdiGEIDEDeCIxJudVI/EdiGEIDEDeCIxJudVI.csproj | couvert | pièces judiciaires : `Serveur/Socle/Echanges/InfogreffeTransmissions.cs`. 201 index sur 204 identiques ; les 3 autres nomment une autre partie du même avocat, que RIG v2 prend au hasard ; voir « Infogreffe et site web du greffe » plus bas | DEMAT_GEIDE_DDE_EDITION : 40 860 lignes, dernière 24/03/2026, 3 876 depuis 2025 | 6 (P1) |
| EdiGEIDEDeCIxJudVI_Exploit | Infogreffe GEIDE — variante d'exploitation de EdiGEIDEDeCIxJudVI | Edi/DLL/EdiMetier/EdiGEIDEDeCIxJudVI/EdiGEIDEDeCIxJudVI_Exploit.csproj | absent | recherche : « EdiGEIDEDeCIxJudVI_Exploit » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| EdiGEIDEDeCIxRCS | Infogreffe GEIDE — GEIDE / DeCIx RCS | Edi/DLL/EdiMetier/EdiGEIDEDeCIxRCS/EdiGEIDEDeCIxRCS.csproj | couvert | actes et bilans déposés : `Serveur/Socle/Echanges/InfogreffeTransmissions.cs`. 127 index sur 127 identiques ; voir « Infogreffe et site web du greffe » plus bas | DEMAT_GEIDE_DDE_EDITION : 40 860 lignes, dernière 24/03/2026, 3 876 depuis 2025 | 6 (P1) |
| EdiGEIDEDeCIxSupp | Infogreffe GEIDE — suppressions GEIDE / DeCIx | Edi/DLL/EdiMetier/EdiGEIDEDeCIxSupp/EdiGEIDEDeCIxSupp.csproj | absent | aucun envoi depuis 09/2024 dans EDI_GREFFE_2025 (aucun code de suppression parmi les fichiers envoyés, lu le 24/12/2026) ; « EdiGEIDEDeCIxSupp » cité nulle part dans le code V3 | non mesuré dans RIG_DEV (aucune table propre) | 0 (P4) |
| EdiGelAvoirs | Signalements — gel des avoirs | Edi/DLL/EdiMetier/EdiGelAvoirs/EdiGelAvoirs.csproj | partiel | lot 6 du plan-30d57fd7 : le registre national des gels est téléchargé et gardé avec sa date (`Serveur/Socle/Echanges/GelAvoirsRecu.cs`), essayé contre une doublure locale ; écart : pas comparé à un registre reçu par RIG v2. Éteint : `Echanges:GelAvoirs:Greffes` | 3 flux depuis 2025 (02/02 au 14/02/2026) | 2 (P3) |
| EdiGererExercices | Comptes annuels — gestion des exercices | Edi/DLL/EdiMetier/EdiGererExercices/EdiGererExercices/EdiGererExercices.csproj | couvert | lot 7 du plan-30d57fd7 : `Serveur/Socle/Exploitation/ExercicesManquants.cs`, éteint par défaut ; `tests/SocleSupervisionCheck/TraitementsDeNuit.cs` : la requête de RIG v2 jouée telle quelle sort les mêmes sociétés (73 sur 73 parmi 12 017), 21 sociétés sur 21 complétées par lui le sont pareil, 1 826 exercices effacés puis refaits à l'identique ; voir « Traitements de nuit et outils d'exploitation » plus bas | EDI CREER_EXERCICES actif : le 15 et le dernier jour du mois, dernier passage le 15/02/2026 | — |
| EdiHypothequesMaritimes | Inscriptions — hypothèques maritimes | Edi/DLL/EdiMetier/EdiHypothequesMaritimes/EdiHypothequesMaritimes.csproj | couvert | lot 19 du plan-30d57fd7 : l'inscription se saisit avec son navire, sa correction et sa radiation la remettent à envoyer ; créations, modifications et radiations préparées et envoyées par la V3 (`Serveur/Socle/Echanges/HypothequesMaritimes.cs`), éteintes par défaut : 227 radiations gardées sur 227 refaites, fichiers égaux à RIG v2 compilé (`tests/EchangesCheck/HypothequesMaritimes.cs`). Reste : l'envoi réel ; voir « Hypothèques maritimes » en fin de page | 314 créations, 1 012 modifications, 227 radiations, dernière 17/02/2026 | — |
| EdiImrINPI | INPI — fichiers CSV « IMR » des inscriptions et des dépôts pour le RNCS (EDI INPI_IMR, INPI_DEPOT, INPI_STOCK ; relu le 19/12/2026, lot 7 de la passe 2) | Edi/DLL/EdiMetier/EdiImrINPI/EdiImrINPI.csproj | sans objet | non repris : ce programme ne transmet rien. Il marque ce qu'il envoie dans ACTDP_INPI_ETAT_DATA et INSRC_INPI_ETAT_DATA ; dans la copie de dev de RIG_DEV, aucun dépôt n'y est à 2 (envoyé), toutes années confondues, 1 205 restent à 1 (à envoyer) depuis 2019 et aucune inscription n'y a d'état (constat de `tests/EchangesCheck/Inpi.cs`). INPI_TRANS_DEPOT_IMR, que le relevé du lot 1 lui attribuait, est écrite par EdiINPISupDoubleOrig (ligne plus bas), la transmission des dépôts qui part vraiment | ACTDP_INPI_ETAT_DATA = 2 : 0 ligne (copie de dev, lu le 19/12/2026) | — |
| EdiIndicateursSurveillances | Surveillances — indicateurs des surveillances | Edi/DLL/EdiMetier/EdiIndicateursSurveillances/EdiIndicateursSurveillances.csproj | couvert | lot 7 du plan-30d57fd7 : les comptes tirés du greffe (`Serveur/Socle/Exploitation/IndicateursSurveillances.cs`) ; lot 20 (31/12/2026) : les jeux d'Infogreffe téléchargés, les diligences closes et les exclusions retirées (`Serveur/Socle/Exploitation/IndicateursInfogreffe.cs`), contre le résultat de RIG v2 dans `tests/SocleSupervisionCheck/TraitementsDeNuit.cs` : 54 diligences closes sur 54, 532 laissées sur 532, 5 surveillances sur 5 ; éteint par défaut | NATURE_DILIGENCE_INDICATEURS : chaque jour à 12:35, dernier 24/03/2026 | — |
| EdiInfogBodacc | BODACC — annonces BODACC transmises par Infogreffe | Edi/DLL/EdiMetier/EdiInfogBodacc/EdiInfogBodacc.csproj | sans objet | échange arrêté dans RIG v2 : dernier envoi le 08/03/2022, dernier compte rendu le 09/03/2022, aucun usage depuis 2025 (BODACC.BDCCR_INFOG_DATE_ENVOI, RIG_DEV lue le 24/12/2026). 163 301 annonces y restent « à envoyer » (BDCCR_INFOG_ETAT = 1) : elles ne doivent JAMAIS partir. La V3 n'a aucun code qui les envoie | BODACC : 738 894 lignes, dernière 06/11/2026, 55 988 depuis 2025 | — |
| EdiINPILot | INPI — lots de transmission à l'INPI | Edi/DLL/EdiMetier/EdiINPILot/EdiINPILot.csproj | sans objet | sans objet : aucun lot depuis le 05/02/2013 (LOT_INPI) | LOT_INPI : 782 lignes, dernière 05/02/2013, 0 depuis 2025 | — |
| EdiINPISupDoubleOrig | INPI — transmission des actes et bilans déposés à l'INPI (« suppression des doubles originaux » : le PDF de VidiGED, un bordereau XML et une demande d'archivage, en zip Extelia ; EDI INPI_SUPDOUBLE_DEPOT, et INPI_SUPDOUBLE_IMR, INPI_SUPDOUBLE_HISTO, RCSI, retours AR / CT) | Edi/DLL/EdiMetier/EdiINPISupDoubleOrig/EdiINPISupDoubleOrig.csproj | couvert | dépôts d'un dossier, personnes physiques comprises (`Serveur/Socle/Echanges/InpiImr.cs`, `tests/EchangesCheck/Inpi.cs`) ; inscriptions avec le PDF de leur liasse (`Serveur/Socle/Echanges/InpiInscriptions.cs`, `tests/EchangesCheck/InpiInscriptions.cs` : 226 vrais envois sur 227, lot 15 du plan-9ec7f16d) ; leurs trois retours (`Serveur/Socle/Echanges/InpiRetours.cs`, `tests/EchangesCheck/InpiRetours.cs`). Éteints par défaut. Reste : l'envoi réel. L'historique (INPI_SUPDOUBLE_HISTO) et le RCSI sont sans objet : aucun des deux n'est déclaré dans EDI_SORTANT (EDI_GREFFE_2025), requête plus bas | INPI_TRANS_DEPOT_IMR : 874 917 lignes, dernière 25/03/2026, 25 879 depuis 2025 ; copie de dev : 40 dépôts transmis en 2025-2026 (ACTDP_INPI_ETAT 2, 4, 5, 7 ou 9) | 9 (P1) |
| EdiInscription | Inscriptions — inscriptions de privilèges et sûretés dématérialisées | Edi/DLL/EdiMetier/EdiInscription/EdiInscription.csproj | partiel | lot 6 du plan-30d57fd7 (25/12/2026) : lots INS_M et INS_S reçus par fichier, contrôlés, inscrits, facturés, bordereaux et réponse INS_M préparés sans RIG v2 (`Serveur/Socle/Echanges/InscriptionsRecues.cs`, `Serveur/Socle/EcransGeneres/SurveillancesRecues.cs`). Banc `tests/EchangesCheck/InscriptionsRecues.cs` : 1 226 flux sur 1 226, 89 inscriptions sur 89, 40 réponses sur 40 à l'octet ; `rejouer-lots --reception` : 28 lots reçus par fichier, 44 inscriptions, 27 validations et 5 factures identiques, 4 rejetées ; `rejouer-ins-s` : 225 surveillances sur 225. Éteint : `Echanges:Inscriptions:Greffes`. Tirage du chef (graine chefnoel6) : 64 lots, 182 inscriptions sur 183 (« LES DEUX-ALPES » rangé sans trait d'union), 62 validations et 10 factures identiques. Réponse à l'organisme de surveillance (INS_S) écrite par la V3, lot passé à « Émis » (`Serveur/Socle/Echanges/ReponseSurveillances.cs`, éteint : `Echanges:ReponseSurveillances:Greffes`) ; banc `tests/EchangesCheck/ReponseSurveillances.cs` : fichiers égaux à l'octet au code de RIG v2 compilé, 1 527 lots tirés au hasard (7 347 surveillances), second passage sans doublon ; voir « Réponse aux surveillances et observatoire » ; repassé partiel au lot 22 (31/12/2026) : RIG v2 a changé, à porter : un caractère interdit devient un espace au lieu de faire refuser le fichier (`changements-v2.md`) | EDI_IM_LOT : 38 492 lignes, dernière 24/03/2026, 2 698 depuis 2025 ; EDI_IS_LOT : 6 691 lignes, dernière 20/03/2026, 277 depuis 2025 | 9 (P1) |
| EdiInseeAvisir | INSEE — avis de situation INSEE (AVISIR) | Edi/DLL/EdiMetier/EdiInseeAvisir/EdiInseeAvisir.csproj | sans objet | le flux quotidien ne sert plus : dernier avis reçu le 22/03/2024 ; après, `AVISIR` ne porte que la liste annuelle 90P (`SELECT COUNT(*) FROM AVISIR WHERE AVSIR_DATERECU > '20240323' AND ISNULL(AVSIR_EVENEMENT, '') NOT LIKE '%90P%'` = 0). La liste annuelle, elle, est refaite : `Serveur/Socle/Echanges/InseeListeAnnuelle.cs` ; voir « INSEE, site web du greffe et Infogreffe, derniers restes » plus bas | AVISIR_HISTO : 219 850 lignes, dernière 20/10/2016, 0 depuis 2025 | — |
| EdiInseeRejetLiasse | INSEE — rejets de liasses par l'INSEE | Edi/DLL/EdiMetier/EdiInseeRejetLiasse/EdiInseeRejetLiasse.csproj | couvert | reçus, découpés par greffe, listés et envoyés par courriel comme RIG v2 : `Serveur/Socle/Echanges/InseeRejetsLiasses.cs`, éteint par défaut. 38 messages sur 38 octet pour octet, 21 892 rejets (`tests/EchangesCheck/Insee.cs`). Reste : la réception réelle ; voir « INSEE, site web du greffe et Infogreffe, derniers restes » plus bas | 72 fichiers, 2 486 flux du 03/09/2024 au 17/02/2026, 38 greffes (EDI_GREFFE_2025) | — |
| EdiInterdictionGerer | FNIG — interdictions de gérer | Edi/DLL/EdiMetier/EdiInterdictionGerer/EdiInterdictionGerer.csproj | couvert | `Serveur/Socle/Echanges/InterditsDeGerer.cs` ; 41/41 interdictions échues closes comme RIG v2 : mention, demande, Kbis à refaire ; une interdiction en cours reste diffusée (`tests/EchangesCheck/JudiciaireInterdits.cs`) | INTERDICTION_GERER : 41 interdictions closes dans l’archive des échanges | — |
| EdiINTERJCT | Judiciaire — interconnexion des juridictions | Edi/DLL/EdiMetier/EdiINTERJCT/EdiINTERJCT.csproj | couvert | lot 18 du plan-30d57fd7 : les six envois du soir refaits (`Serveur/Socle/Echanges/InterJuridictions.cs` et ses voisins), éteints par défaut : 60 cas sur 60 par extraction et 138 codes sur 138, identiques à RIG v2 lancé sur les mêmes données (`tests/EchangesCheck/InterJuridictions.cs`). Reste : l'envoi réel ; voir « Interconnexion des juridictions » en fin de page | 5,5 millions de flux depuis 2025, dernier 17/02/2026 | — |
| EdiJalJud | JAL — annonces judiciaires aux journaux d'annonces légales | Edi/DLL/EdiMetier/EdiJalJud/EdiJalJud.csproj | couvert | `Serveur/Socle/Echanges/AnnoncesLegales.cs` ; 20/20 bordereaux tirés au sort octet pour octet le fichier de RIG v2 (code compilé), 56/56 retours de parution et leurs 112 pièces (`tests/EchangesCheck/JudiciaireAnnonces.cs`). Courriels d’information aux mots de RIG v2 : `Serveur/Socle/Echanges/CourrielsEchanges.cs`, éteints par défaut. Reste : l’envoi réel. Voir « Avocats, Tribunal digital, annonces légales, interdits de gérer » plus bas | BORDEREAU_JAL : 727 lignes, dernière 24/03/2026, 67 depuis 2025 | — |
| EdiJudiciaire | Judiciaire — flux judiciaires | Edi/DLL/EdiMetier/EdiJudiciaire/EdiJudiciaire.csproj | sans objet | bibliothèque d'un autre programme : sa classe GEIDEDeCIxJudXmlSortant ne sert qu'à EdiGEIDEDeCIxJudDE (code DEMAT_GEIDE_JUDDE), dont l'envoi est fait par `Serveur/Socle/Echanges/InfogreffeTransmissions.cs` | aucun code EDI propre | — |
| EdiKbisXml | Infogreffe — Kbis XML | Edi/DLL/EdiMetier/EdiKbisXml/EdiKbisXml.csproj | couvert | composé, gardé en base et envoyé par la V3 : `Serveur/Socle/Echanges/KbisXml.cs`, `Serveur/Socle/Echanges/KbisNonInscrit.cs`, `Serveur/Socle/Echanges/InfogreffeKbis.cs`. Kbis : 96 dossiers sur 100 tirés au sort identiques (456 sur les 475 disponibles) ; non-inscrits : 31 sur 32 ; zips : 68 sur 68. EUID d'une société déjà connue d'un autre greffe : demandé à Infogreffe par `Serveur/Socle/Echanges/InfogreffeEuid.cs`, 68 sur 68 (lot 30). Reste : l'échange réel ; voir « Infogreffe et site web du greffe » plus bas | KBISXML : 14 206 fichiers et KBIS_XML_NI : 10 308 depuis 09/2024, 40 greffes (EDI_GREFFE_2025) | — |
| EdiLiasseCfe | INPI / CFE — RÉCEPTION des liasses des CFE au format REGENT, de leurs accusés (ARORG, AVOUV) et du circuit CFENET (relu le 19/12/2026, lot 7 de la passe 2) | Edi/DLL/EdiMetier/EdiLiasseCfe/EdiLiasseCfe.csproj | sans objet | Ancien circuit REGENT, ARORG, AVOUV et CFENET. Les 37 358 liasses relevées depuis 2025 correspondent au guichet unique traité par EdiFluxGenerique, voir « Formalités reçues » et `Serveur/Socle/Echanges/InpiFormalites.cs` | DEMAT_LIASSE_CFE : 185 567 lignes, dernière 20/07/2026, 37 358 depuis 2025 (origine INPI_FORMA : guichet unique) | — |
| EdiLot2ToLot3 | EDI — migration des flux du lot 2 au lot 3 | Edi/Exe/EdiLot2ToLot3/EdiLot2ToLot3.csproj | sans objet | outil de migration ponctuel | non mesuré dans RIG_DEV (aucune table propre) | — |
| EdiMofRofPc | Banque de France — MOF / ROF des procédures collectives | Edi/DLL/EdiMetier/EdiMofRofPc/EdiMofRofPc.csproj | partiel | le passage automatique de 16 h inscrit les mentions et radiations d'office (`Serveur/Socle/Echanges/MentionsOfficeAutomatiques.cs`, `Serveur/Socle/EcransGeneres/EcrivainMentionsOfficeTribunal.cs`) : 126 formalités champ par champ comme le fichier de la V2, et 20 vraies formalités tirées au sort inscrites par lui, 20 identiques ; éteint par défaut ; voir « BODACC et Banque de France, jusqu'à la porte d'envoi » plus bas. La liasse du centre de formalités qui suit relève d'EdiCfe ; repassé partiel au lot 22 (31/12/2026) : RIG v2 a changé, à porter : date de radiation = date de la mention ; option du Kbis intermédiaire (`changements-v2.md`) | EDI_MOF : 41 066 lignes, dernière 24/03/2026, 2 989 depuis 2025 | 9 (P1) |
| EdiNotification | Dématérialisation — notifications entre greffes (RCS, judiciaires, répertoire) par le service SES / blockchain, dans les deux sens (NotificationSESEdiEntrant*.cs, RigServiceWeb\EdiNotification*.cs ; relu le 19/12/2026, lot 8 de la passe 2) | Edi/DLL/EdiMetier/EdiNotification/EdiNotification.csproj | couvert | lot 15 du plan-9ec7f16d, dans les deux sens : réception et intégration (`Serveur/Socle/Echanges/NotificationsGreffes.cs`), réponses reçues (`Serveur/Socle/Echanges/NotificationsReponses.cs`), notifications et réponses préparées en zip (`Serveur/Socle/Echanges/NotificationsEmises.cs`) ; `tests/EchangesCheck/Notifications.cs` et `tests/EchangesCheck/NotificationsEmises.cs` : chiffres dans « Échanges avec l'INPI et entre greffes » plus bas. Lot 31 : les notifications judiciaires ÉMISES et nos réponses (`Serveur/Socle/Echanges/NotificationsEmisesJudiciaires.cs`, `tests/EchangesCheck/NotificationsJudiciairesEmises.cs`), 746 flux sur 747 comme RIG v2 et tous identiques à l'octet à son code ; voir « Notifications judiciaires, demandes de contrôle, coffre-fort des mandataires » plus bas. Reste : l'envoi réel | DEMAT_NOTIF : 11 449 lignes, dernière 25/03/2026, 1 810 depuis 2025 ; EDI_GREFFE_2025 : NOTIFICATIONS_RCS 36 262 flux reçus et 35 796 envoyés, NOTIFICATIONS_JUD 4 612 / 4 136, réponses NOTIFICATIONS_REP* 39 367 reçues (lu le 19/12/2026) | — |
| EdiObsCng | Statistiques — observatoire CNG | Edi/DLL/EdiMetier/EdiObsCng/EdiObsCng.csproj | couvert | extraction, fichier et accusé depuis la base V3 (`Serveur/Socle/Echanges/ObservatoireActivite.cs`), éteint : `Echanges:ObservatoireActivite:Greffes`. Banc `tests/EchangesCheck/ObservatoireActivite.cs`, deux tirages : 10 mois sur 10 à chaque fois égaux à l'octet au code de RIG v2 compilé (6 du greffe 3801, 2 de Lyon, 2 de Saint-Étienne), valides au schéma ; voir « Réponse aux surveillances et observatoire » | OBS_CNG, base EDI de SQL-DEV : 54 flux par greffe depuis 09/2024 | 1 (P3) |
| EdiPlieuse | LRAR électroniques et mise sous pli — échanges du centre d'impression d'Amitel avec La Poste : statuts des plis intégrés dans LRAR_DEMAT et LRAR_INFOS du greffe (EDI entrant POSTE_STATUTS, CmdPlieuseRetourLaPosteEdiEntrant.cs), preuves de dépôt et AR numériques (POSTE_PREUVE_DEPOT), demandes de mise sous pli et suivi des greffes GAGI (PLIEUSE, PLIEUSE_SUIVI) ; relu le 19/12/2026, lot 5 de la passe 2 | Edi/DLL/EdiMetier/EdiPlieuse/EdiPlieuse.csproj | partiel | Au 24/12/2026, seul l'envoi réel manque : voir « Recommandés électroniques, lot 3 du plan-30d57fd7 », qui remplace les « non joués » de cette ligne. retours La Poste (EDI POSTE_STATUTS : tri des statuts du centre d'impression puis intégration dans LRAR_INFOS et LRAR_DEMAT du greffe) refaits par `Serveur/Socle/Echanges/LrarRetours.cs` et comparés au code V2 compilé tel quel (CmdPlieuseRetourLaPosteEdiEntrant.cs, LrarInfo.cs, LrarDemat.cs, SuiviEnveloppe.cs, RemboursementEnveloppe.cs) sur un jeu fabriqué depuis le code V2 : 0 écart (`tests/EchangesCheck/Lrar.cs`, .\tests.ps1 Echanges = 0, 19/12/2026, lot 5 de la passe 2). Le centre local importe les éditions Premium avec `Serveur/Socle/Echanges/LrarEnvoi.cs` et `Serveur/Socle/Echanges/Plieuse.cs` (20/12/2026, lot 2, `tests/EchangesCheck/LrarEnvoi.cs`). L’annonce à La Poste reste à la plieuse. Lot 12 du 20/12/2026, `Serveur/Socle/Echanges/LrarPreuves.cs` classe les PDF dans `edi.PieceLrar` et garde le remboursement et le renvoi dans `edi.DemandeLrar`, sans payer ni expédier. `tests/EchangesCheck/OracleV2/OracleLrar.proj` compile la réception V2 avec une archive simulée. `tests/EchangesCheck/LrarPreuves.cs` prépare 9 flux `POSTE_PREUVE_DEPOT` communs, 4 pièces attendues et 5 passages (enveloppe, dates, octets, états, fichier différé, incident, doublons, reprise). Deux refus V3 attendus là où la V2 acquitte le dépôt, pour un autre greffe et pour un contenu contradictoire. `tests/EchangesCheck/Lrar.cs` compare les décisions, le détail des demandes locales, les refus et les reprises, centre V3 en lecture seule. Aucune nouvelle comparaison SQL achevée, serveur jetable indisponible. Tri V2 transcrit, GAGI et services externes non joués. | LRAR_DEMAT : 210 206 lignes, dernière 07/04/2026, 181 298 depuis 2025 ; EDI_GREFFE_2025 : 1 135 200 flux entrants POSTE_STATUTS, 224 677 POSTE_PREUVE_DEPOT, 764 707 PLIEUSE, derniers le 17/02/2026 | 6 (P1) |
| EdiPvNonDepot | Comptes annuels — procès-verbaux de non-dépôt | Edi/DLL/EdiMetier/EdiPvNonDepot/EdiPvNonDepot/EdiPvNonDepot.csproj | couvert | lot 7 du plan-30d57fd7 : `Serveur/Socle/Exploitation/PvNonDepot.cs`, éteint par défaut ; `tests/SocleSupervisionCheck/TraitementsDeNuit.cs` : le matin du 12/03/2026 refait, 50 procès-verbaux sur 50 parmi 3 907 injonctions, évènement, note, demande et éditions sans écart ; tirage du chef : 26/02/2026 (39 sur 39), 11/12/2025 (72 sur 72) et, pour les bénéficiaires effectifs que le 12/03 n'avait pas, 20/11/2025 (76 sur 76) ; voir « Traitements de nuit et outils d'exploitation » plus bas | DEMANDE PV_NON_DEPOT : 4 063, dont 2 176 depuis 2025, chaque matin à 07:15, dernière 12/03/2026 ; aucune facture | — |
| EdiRbeHisto | INPI / RBE — historique du registre des bénéficiaires effectifs | Edi/DLL/EdiMetier/EdiRbeHisto/EdiRbeHisto.csproj | sans objet | reprise d'historique ponctuelle (EDI RBE_HISTO, entrant) : sa réception est désarmée dans RIG v2 (RBE_HISTOEdiEntrant.TraiterFichier rend toujours faux) ; les déclarations du jour passent par le guichet unique (EdiFluxGenerique) | EDI_GREFFE_2025 : 0 fichier (lu le 24/12/2026) | 2 (P3) |
| EdiResultatEnvoi | EDI automate — état d'un fichier sortant après envoi CFT | Edi/Exe/EdiAutomate/EdiResultatEnvoi/EdiResultatEnvoi.csproj | partiel | l'accusé du transport est lu dans un fichier au lieu d'un programme lancé par CFT (`Serveur/Socle/Echanges/TransportFichiers.cs`) : envoyé, en erreur, inconnu ; essayé contre une doublure locale. Reste : la procédure CFT du greffe à faire écrire ce fichier ; voir « BODACC et Banque de France, jusqu'à la porte d'envoi » plus bas | EDI_FICHIER : 21 277 lignes, dernière 24/03/2026, 3 409 depuis 2025 | 6 (P1) |
| EdiRPJC | RPVA / RPJC — échanges avec les avocats (RPJC) | Edi/DLL/EdiMetier/EdiRPJC/EdiRPJC.csproj | couvert | accusés de la plateforme : accepté (état 4), rejeté (état 9 et son motif), fichier inconnu dit au journal : `Serveur/Socle/Echanges/AvocatsRpva.cs`, `tests/EchangesCheck/Judiciaire.cs`. Courriels d’information aux mots de RIG v2 : `Serveur/Socle/Echanges/CourrielsEchanges.cs`, éteints par défaut. Reste : l’envoi réel. Voir « Avocats, Tribunal digital, annonces légales, interdits de gérer » plus bas | DEMAT_RPJC_ENR : 3 263 lignes, dernière 24/03/2026, 521 depuis 2025 | — |
| EdiRPJCEnr | RPVA / RPJC — enrôlements des avocats | Edi/DLL/EdiMetier/EdiRPJCEnr/EdiRPJCEnr.csproj | couvert | `Serveur/Socle/Echanges/AvocatsRpva.cs`, banc `tests/EchangesCheck/Judiciaire.cs` : 20 demandes tirées au sort intégrées comme RIG v2 (20/20), 30 réponses sur 30 octet pour octet celles du code de RIG v2 compilé ; l’acceptation est à la ligne PROC_CJUDINFOG d’`ecrans.md`. Courriels d’information aux mots de RIG v2 : `Serveur/Socle/Echanges/CourrielsEchanges.cs`, éteints par défaut. Reste : l’envoi réel. Voir « Avocats, Tribunal digital, annonces légales, interdits de gérer » plus bas | DEMAT_RPJC_ENR : 3 263 lignes, dernière 24/03/2026, 521 depuis 2025 | — |
| EdiRPJCIns | RPVA / RPJC — inscriptions des avocats | Edi/DLL/EdiMetier/EdiRPJCIns/EdiRPJCIns.csproj | couvert | `Serveur/Socle/Echanges/AvocatsRpva.cs`, banc `tests/EchangesCheck/Judiciaire.cs` : 20 demandes tirées au sort intégrées comme RIG v2 (20/20), 28 réponses sur 28 octet pour octet. Courriels d’information aux mots de RIG v2 : `Serveur/Socle/Echanges/CourrielsEchanges.cs`, éteints par défaut. Reste : l’envoi réel. Voir « Avocats, Tribunal digital, annonces légales, interdits de gérer » plus bas | DEMAT_RPJC_INS : 3 028 lignes, dernière 24/03/2026, 302 depuis 2025 | — |
| EdiRPJCRen | RPVA / RPJC — renvois | Edi/DLL/EdiMetier/EdiRPJCRen/EdiRPJCRen.csproj | couvert | `Serveur/Socle/Echanges/AvocatsRpva.cs`, banc `tests/EchangesCheck/Judiciaire.cs` : 20 demandes tirées au sort intégrées comme RIG v2 (20/20), 30 réponses sur 30 octet pour octet. Courriels d’information aux mots de RIG v2 : `Serveur/Socle/Echanges/CourrielsEchanges.cs`, éteints par défaut. Reste : l’envoi réel. Voir « Avocats, Tribunal digital, annonces légales, interdits de gérer » plus bas | DEMAT_RPJC_REN : 194 depuis 2025 | — |
| EdiRPJCTrCnc | RPVA / RPJC — transmissions de conclusions | Edi/DLL/EdiMetier/EdiRPJCTrCnc/EdiRPJCTrCnc.csproj | couvert | `Serveur/Socle/Echanges/AvocatsRpva.cs`, banc `tests/EchangesCheck/Judiciaire.cs` : 20 demandes tirées au sort intégrées comme RIG v2 (20/20), 20 réponses sur 20 octet pour octet. Courriels d’information aux mots de RIG v2 : `Serveur/Socle/Echanges/CourrielsEchanges.cs`, éteints par défaut. Reste : l’envoi réel. Voir « Avocats, Tribunal digital, annonces légales, interdits de gérer » plus bas | DEMAT_RPJC_TRCNC : 349 depuis 2025 | — |
| EdiRsm | Registre des sûretés mobilières — demandes reçues par Azure | Edi/DLL/EdiMetier/EdiRsm/EdiRsm.csproj | absent | recherche : « EdiRsm » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| EdiSerpent | Inscriptions — nantissements et surveillances envoyés à Experian (Serpent) | Edi/DLL/EdiMetier/EdiSerpent/EdiSerpent.csproj | couvert | lot 28 du plan-30d57fd7 (01/01/2027) : envoi du soir (`Serveur/Socle/Echanges/EnvoiExperian.cs`, `SegmentsExperian.cs`), réponse aux surveillances (`Serveur/Socle/Echanges/ReponseSurveillances.cs`), compte rendu et rejets (`Serveur/Socle/Echanges/RejetsExperian.cs`, écran PROC_RSERP). Banc `tests/EchangesCheck/EnvoiExperian.cs` : fichier égal à l'octet au code de RIG v2 2026.6.6, à l'ordre des surveillances d'un lot près (RIG v2 ne les trie pas), pour deux greffes : 3801 (261 débiteurs tirés au sort, 322 inscriptions, 24 lots, 745 200 octets) et 6901 (277 débiteurs, 273 inscriptions, 24 lots, 399 492 octets) ; flux, états F, G, MZ et numéros égaux, second passage égal, coupure puis reprise sans doublon, compte rendu de 55 et 52 rejets lu pareil | mesuré dans RIG_DEV : 78 011 numéros de débiteurs | 3 (P2) |
| EdiSortantConstruireFichier | EDI automate — construction des fichiers sortants | Edi/Exe/EdiAutomate/EdiSortantConstruireFichier/EdiSortantConstruireFichier.csproj | partiel | lot 3 : la V3 construit le fichier d'UN échange, les avis RCS de la Banque de France (`Serveur/Socle/Echanges/AvisRcsBanqueDeFrance.cs`, flux et fichiers dans edi.FluxSortant / edi.FichierSortant de la base commune : `Base/migrations/EDI-001_flux-sortants.sql`) ; les autres EDI restent à cet automate | EDI_FICHIER : 21 277 lignes, dernière 24/03/2026, 3 409 depuis 2025 | 9 (P1) |
| EdiSortantEnvoyerFichier | EDI automate — envoi des fichiers sortants | Edi/Exe/EdiAutomate/EdiSortantEnvoyerFichier/EdiSortantEnvoyerFichier.csproj | partiel | le dépôt dans le dossier que surveille le transport est fait (`Serveur/Socle/Echanges/TransportFichiers.cs`), éteint par défaut, essayé contre une doublure locale : reprise après coupure, jamais deux envois. Reste : l'envoi réel ; voir « BODACC et Banque de France, jusqu'à la porte d'envoi » plus bas | EDI_FICHIER : 21 277 lignes, dernière 24/03/2026, 3 409 depuis 2025 | 9 (P1) |
| EdiSortantExtraireRig | EDI automate — extraction depuis RIG des données à envoyer | Edi/Exe/EdiAutomate/EdiSortantExtraireRig/EdiSortantExtraireRig.csproj | partiel | lot 3 : la V3 extrait de la base V3 du greffe les données d'UN échange, les avis RCS de la Banque de France (`Serveur/Socle/Echanges/AvisRcsBanqueDeFrance.cs`, `Serveur/Socle/Echanges/FluxSortants.cs`) ; les autres EDI restent à cet automate | EDI_FICHIER : 21 277 lignes, dernière 24/03/2026, 3 409 depuis 2025 | 9 (P1) |
| EdiSuretes | Inscriptions — registre des sûretés mobilières | Edi/DLL/EdiMetier/EdiSuretes/EdiSuretes.csproj | sans objet | aucun code EDI de ce programme dans la base des échanges : `select distinct FLUSOR_CODE_EDI from FLUX_SORTANT where FLUSOR_CODE_EDI like '%SURET%'` et la même sur FICHIER_ENTRANT (EDI_GREFFE_2025, 25/12/2026) : aucune ligne | 0 depuis 2025 | — |
| EdiTest | EDI — console de test des EDI lot 3 | Edi/Exe/EdiTest/EdiTest.csproj | sans objet | programme de test | non mesuré dans RIG_DEV (aucune table propre) | — |
| EditionLot2EmettreMails | Éditions — envoie les courriels d'une édition | Outils/Exe/Batch/EditionLot2EmettreMails/EditionLot2EmettreMails.csproj | partiel | courriels préparés par la V3 (`Serveur/Socle/Courriels/ServiceCourriels.cs`, `Serveur/Socle/EnvoiDocuments/EnvoiDesDocuments.cs`) ; envoi réel éteint | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| EditionLot2EnvoiCoffreFort | Éditions — dépose au coffre-fort | Outils/Exe/Batch/EditionLot2EnvoiCoffreFort/EditionLot2EnvoiCoffreFort.csproj | partiel | dépôt refait (`Serveur/Socle/Echanges/CoffreFortDepots.cs`), éteint par défaut ; détail : « Coffre-fort électronique » plus bas | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| EditionLot2EnvoieMail | Éditions — envoie un document par courriel | Outils/Exe/Batch/EditionLot2EnvoieMail/EditionLot2EnvoieMail.csproj | partiel | la V3 porte l'adresse, le modèle et le document (`Serveur/Socle/Courriers/CourriersDuDossier.cs`, `Serveur/Socle/EcransGeneres/EcrivainEditionsAttente.cs`) ; envoi réel éteint | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| EditionLot2ExtractionXML | Éditions — extrait les données d'une édition | Outils/Exe/Batch/EditionLot2ExtractionXML/EditionLot2ExtractionXML.csproj | partiel | la V3 extrait depuis sa base (`Serveur/Socle/Editions/ProductionV3.cs`, `Serveur/Socle/Editions/ExtracteursEdition.cs`) ; couverture par modèle : `docs/reconstruction/couverture-v2/editions.md` | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| EditionLot2GenererDoc | Éditions — fabrique le document Word | Outils/Exe/Batch/EditionLot2GenererDoc/EditionLot2GenererDoc.csproj | partiel | la V3 fusionne elle-même (`Serveur/Socle/Editions/MoteurEditions.cs`, `Serveur/Socle/Editions/FusionDocx.cs`) ; couverture par modèle : `docs/reconstruction/couverture-v2/editions.md` | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| EditionLot2ImpressionGroupe | Éditions — imprime un groupe | Outils/Exe/Batch/EditionLot2ImpressionGroupe/EditionLot2ImpressionGroupe.csproj | partiel | `Serveur/Socle/Impression/ImprimeurGroupes.cs`, `Serveur/Socle/Impression/LotsEtGroupes.cs` ; imprimante réelle non essayée | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| EditionLot2ImpressionSupplementaire | Éditions — imprime un exemplaire de plus | Outils/Exe/Batch/EditionLot2ImpressionSupplementaire/EditionLot2ImpressionSupplementaire.csproj | absent | recherche : « EditionLot2ImpressionSupplementaire » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| EdiTools | EDI — outils communs des flux EDI | Edi/DLL/EdiTools/EdiTools.csproj | sans objet | bibliothèque des programmes EDI | non mesuré dans RIG_DEV (aucune table propre) | — |
| EdiTransInfogreffe | Infogreffe — transmissions vers Infogreffe | Edi/DLL/TransInfogreffe/EdiTransInfogreffe.csproj | sans objet | bibliothèque de 21 classes de lecture d'une ancienne base TransInfogreffe, sans programme ni envoi (relu le 24/12/2026) ; les vraies transmissions sont EdiKbisXml et EdiGEIDEDeCIx* | les 3 409 lignes d'EDI_FICHIER reçues en 2025 et après ne sont pas à elle : MOF 2 324 et ROF 665 (Banque de France), enrôlement web 420 | — |
| EnvoiMailPliPerduEdiLaPoste | LRAR — courriel sur un pli perdu par La Poste | Outils/Exe/Batch/EnvoiMailPliPerduEdiLaPoste/EnvoiMailPliPerduEdiLaPoste.csproj | absent | recherche : « EnvoiMailPliPerduEdiLaPoste » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| ExeAmiScan | Numérisation — pilote du scanner | Outils/Exe/Batch/ExeAmiScan/ExeAmiScan.csproj | partiel | la V3 pilote les scanners du poste (`Pont/ScannersDuPoste.cs`) ; pas les pilotes TWAIN que ce programme 32 bits charge | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| ExeClientXML | EDI — client XML | Edi/Exe/ExeClientXML/ExeClientXML.csproj | absent | recherche : « ExeClientXML » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| EXECUTE_EXCEL | Éditions — met le résultat d'une requête dans Excel | Outils/Exe/RIG/EXECUTE_EXCEL/EXECUTE_EXCEL.csproj | partiel | la V3 écrit ses classeurs (`Serveur/Socle/EcransGeneres/ClasseurExcel.cs`, `Serveur/Socle/EcransGeneres/EcrivainListeDeliberes.cs`) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| ExePrixArticle | Facturation — recalcule le prix des articles | Outils/Exe/Batch/ExePrixArticle/ExePrixArticle.csproj | absent | recherche : « ExePrixArticle » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| ExeRigOcerisation | GED — lit et découpe un lot numérisé | Outils/Exe/Batch/RigOcerisation/ExeRigOcerisation.csproj | absent | recherche : « ExeRigOcerisation » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| ExtraireVidiged | Exploitation — extraction de documents VidiGED | Exploit/Exe/ExtraireVidiged/ExtraireVidiged.csproj | absent | recherche : « ExtraireVidiged » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| FACT_MAINTENANCE | Facturation — recherche les anomalies de facturation et de comptabilité | Outils/Exe/RIG/FACT_MAINTENANCE/FACT_MAINTENANCE.csproj | absent | recherche : « FACT_MAINTENANCE » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| FactureXML | Facturation — extrait une facture en XML | Outils/Exe/Batch/FactureXML/FactureXML.csproj | partiel | la V3 fabrique la facture depuis sa base (`Serveur/Socle/Editions/Facture.cs`) ; ce format XML n'est pas repris | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| FichierToPSorPDF | Éditions — convertit un fichier en PostScript ou PDF | Outils/Exe/Batch/FichierToPSorPDF/FichierToPSorPDF.csproj | sans objet | outil de rendu de RIG v2 ; la V3 rend ses documents elle-même (Serveur/Socle/Editions/RenduPdf.cs) | non mesuré dans RIG_DEV (aucune table propre) | — |
| FOtoPDFnfop10 | Éditions — rend un XSL-FO en PDF (nfop 1.0) | Outils/Exe/Batch/FOtoPDFnfop10/FOtoPDFnfop10.csproj | sans objet | outil de rendu de RIG v2 ; la V3 rend ses documents elle-même (Serveur/Socle/Editions/RenduPdf.cs) | non mesuré dans RIG_DEV (aucune table propre) | — |
| FOtoPDFnfop11_0.46.0.2 | Éditions — rend un XSL-FO en PDF (nfop 1.1) | Outils/Exe/Batch/FOtoPDFnfop11/FOtoPDFnfop11_0.46.0.2.csproj | sans objet | outil de rendu de RIG v2 ; la V3 rend ses documents elle-même (Serveur/Socle/Editions/RenduPdf.cs) | non mesuré dans RIG_DEV (aucune table propre) | — |
| FOtoPDFnfop11_7.2.4630.5 | Éditions — rend un XSL-FO en PDF (nfop 1.1) | Outils/Exe/Batch/FOtoPDFnfop11/FOtoPDFnfop11_7.2.4630.5.csproj | sans objet | outil de rendu de RIG v2 ; la V3 rend ses documents elle-même (Serveur/Socle/Editions/RenduPdf.cs) | non mesuré dans RIG_DEV (aucune table propre) | — |
| FusionMotDocx | Éditions — fusionne un modèle Word | Outils/Exe/Batch/FusionMotDocx/FusionMotDocx.csproj | sans objet | outil de rendu de RIG v2 ; la V3 rend ses documents elle-même (Serveur/Socle/Editions/RenduPdf.cs) | non mesuré dans RIG_DEV (aucune table propre) | — |
| GBS | Exploitation — outil GBS (fichiers texte) | Exploit/Exe/GBS/GBS.csproj | absent | recherche : « GBS » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| GedJudiciaireToRcs | GED — copie une décision judiciaire au dossier RCS | Outils/Exe/Batch/GedJudiciaireToRcs/GedJudiciaireToRcs.csproj | partiel | la V3 pose la demande de copie (`Serveur/Socle/EcransGeneres/EcrivainOrdonnancesASigner.cs`) ; la copie n'est pas faite | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| GenerationKBisXml | Kbis — régénère des K-bis XML en série | Outils/Exe/OutilExploit/GenerationKBisXml/GenerationKBisXml.csproj | absent | recherche : « GenerationKBisXml » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| GenerationSchemaLot2XML | Technique — Generation Schema Lot2XML | Outils/Exe/Batch/GenerationSchemaLot2XML/GenerationSchemaLot2XML/GenerationSchemaLot2XML.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| genererFichierDoc | Éditions — fabrique les lettres RCS en Word | Outils/Exe/Batch/genererFichierDoc/genererFichierDoc.csproj | partiel | `Serveur/Socle/Editions/ModelesLotUn.cs` ; couverture par modèle : `docs/reconstruction/couverture-v2/editions.md` | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| GenererKBiX | Kbis — fabrique le K-bis XML | Outils/Exe/Batch/GenererKBiX/GenererKBiX.csproj | partiel | la V3 fabrique son K-bis (`Serveur/Socle/Editions/Kbis.cs`, `Serveur/Socle/Echanges/InfogreffeKbis.cs`) ; ce programme n'a pas été comparé | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| GetGedRigPdf | GED — rend le PDF d'un document | Outils/Exe/Batch/GetGedRigPdf/GetGedRigPdf.csproj | partiel | la V3 lit sa GED (`Serveur/Socle/EcransGeneres/FichierGed.cs`) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| GetPDFExtelia | Éditions — va chercher un PDF chez Extelia | Outils/Exe/Batch/GetPDFExtelia/GetPDFExtelia.csproj | absent | recherche : « GetPDFExtelia » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| ImportDonneesToDev | Commandes web — import de données vers le développement | Edi/DLL/EdiMetier/EdiCmdWeb/ImportDonneesToDev/ImportDonneesToDev.csproj | sans objet | outil de développement | non mesuré dans RIG_DEV (aucune table propre) | — |
| ImpressionImprimerGroupe | Plieuse — imprime un groupe de plis | Outils/Exe/Plieuse/ImpressionImprimerGroupe/ImpressionImprimerGroupe.csproj | absent | la V3 n'imprime que ses propres groupes (Serveur/Socle/Impression/ImprimeurGroupes.cs) | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| ImpressionPreparerGroupe | Plieuse — prépare un groupe de plis | Outils/Exe/Plieuse/ImpressionPreparerGroupe/ImpressionPreparerGroupe.csproj | absent | recherche : « ImpressionPreparerGroupe » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| JCTConcat | EDI — concaténation de fichiers JCT | Edi/Exe/JCTConcat/JCTConcat.csproj | absent | recherche : « JCTConcat » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| KbisManquantSurFormalite | Kbis — retrouve les formalités sans K-bis | Outils/Exe/OutilExploit/KbisManquantSurFormalite/KbisManquantSurFormalite.csproj | absent | recherche : « KbisManquantSurFormalite » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| KBisXML2PDF | Kbis — recompose et imprime le K-bis en PDF | Outils/Exe/Batch/KBisXML2PDF/KBisXML2PDF.csproj | partiel | `Serveur/Socle/Editions/Kbis.cs`, demandé par `Serveur/Socle/EcransGeneres/MessagesBatchV2.cs` ; le registre des bénéficiaires effectifs n'est pas comparé | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| LancementArchivesEnBatch | Exploitation — lance les archivages | Outils/Exe/Batch/LancementArchivesEnBatch/LancementArchivesEnBatch.csproj | absent | recherche : « LancementArchivesEnBatch » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| LinkDebiteurCoProprietaire | Reprise ponctuelle — Link Debiteur Co Proprietaire | Outils/Exe/BatchOneShot/LinkDebiteurCoProprietaire/LinkDebiteurCoProprietaire.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| LIVRAISON_XML | Outil d'Amitel — LIVRAISON_XML | Outils/Exe/OutilExploit/LIVRAISON_XML/LIVRAISON_XML.csproj | sans objet | outil de développement, de livraison ou de réparation de RIG v2, jamais lancé par un greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| MailingListeCmd | Commandes web — envoi des listes de commandes par courriel | Edi/Exe/EdiBatch/MailingListeCmd/MailingListeCmd.csproj | absent | courriel quotidien au greffe du nombre de commandes web reçues la veille ; rien dans la V3. Ses réglages (GREFFE.GRF_MAIL_COMMANDE_EMAIL) sont dans une base que le poste de dev n'a pas : on ne sait pas si un greffe le reçoit encore | colonnes introuvables dans COMMUN_RIG de dev : non mesurable | 1 (P3) |
| MaintenanceServices | Exploitation — démarre et arrête les services | Outils/Exe/SERVICES/MaintenanceServices/MaintenanceServices/MaintenanceServices.csproj | partiel | la V3 supervise ses traitements (`Serveur/Socle/Supervision/Traitements.cs`) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| MakeArchiveLot1 | Éditions — archive les éditions du RCS | Outils/Exe/Batch/MakeArchiveLot1/MakeArchiveLot1.csproj | absent | recherche : « MakeArchiveLot1 » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| MakePSFromPDF | Éditions — convertit un PDF en PostScript | Outils/Exe/Batch/MakePSFromPDF/MakePSFromPDF.csproj | sans objet | outil de rendu de RIG v2 ; la V3 rend ses documents elle-même (Serveur/Socle/Editions/RenduPdf.cs) | non mesuré dans RIG_DEV (aucune table propre) | — |
| MenageBD | Exploitation — ménage de nuit de la base | Outils/Exe/OutilExploit/MenageBD/MenageBD/MenageBD.csproj | partiel | demandes abandonnées et leurs éditions (`Serveur/Socle/Exploitation/PurgeDemandes.cs`, `Serveur/Socle/Exploitation/PurgeNocturne.cs`) ; les autres tables de ce ménage ne sont pas reprises | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| MenageDBGedrig | Exploitation — ménage de la base de la GED | Outils/Exe/OutilExploit/MenageDBGedrig/MenageDBGedrig.csproj | absent | recherche : « MenageDBGedrig » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| MenageEdiArchive | EDI — ménage des archives EDI | Edi/Exe/EdiBatch/MenageEdiArchive/MenageEdiArchive.csproj | sans objet | efface les vieux fichiers des bases EDI annuelles de RIG v2, que la V3 n'a pas | aucune table du greffe | — |
| MenageVidigedEdiGreffe | GED — ménage VidiGED de la base EDI | Edi/Exe/MenageVidigedEdiGreffe/MenageVidigedEdiGreffe.csproj | sans objet | efface les documents VidiGED de la base EDI_GREFFE de RIG v2, que la V3 n'a pas | aucune table du greffe | — |
| MenageWord | Exploitation — ferme les Word restés ouverts | Outils/Exe/Batch/MenageWord/MenageWord.csproj | sans objet | la V3 fabrique ses documents sans Word | non mesuré dans RIG_DEV (aucune table propre) | — |
| MiseAJourGUIDEdition | Éditions — corrige le numéro de document des éditions | Outils/Exe/Batch/MiseAJourGUIDEdition/MiseAJourGUIDEdition.csproj | sans objet | correction ponctuelle des données de RIG v2, sa cause est dans son service d'archivage | non mesuré dans RIG_DEV (aucune table propre) | — |
| NormeCfeFactory | INPI / CFE — choix de la norme d'une liasse CFE | Edi/DLL/EdiMetier/EdiCfe/NormeCfeFactory/NormeCfeFactory.csproj | sans objet | bibliothèque de EdiCfe | non mesuré dans RIG_DEV (aucune table propre) | — |
| NormeCfeV2008-11 | INPI / CFE — norme CFE 2008-11 | Edi/DLL/EdiMetier/EdiCfe/NormesCfe/NormeCfeV2008-11/NormeCfeV2008-11.csproj | sans objet | bibliothèque de EdiCfe | non mesuré dans RIG_DEV (aucune table propre) | — |
| NormeCfeV2016-02 | INPI / CFE — norme CFE 2016-02 | Edi/DLL/EdiMetier/EdiCfe/NormesCfe/NormeCfeV2016-02/NormeCfeV2016-02.csproj | sans objet | bibliothèque de EdiCfe | non mesuré dans RIG_DEV (aucune table propre) | — |
| PassageEnDoc | Éditions — convertit une édition en .doc | Outils/Exe/Batch/PassageEnDoc/PassageEnDoc.csproj | sans objet | outil de rendu de RIG v2 ; la V3 rend ses documents elle-même (Serveur/Socle/Editions/RenduPdf.cs) | non mesuré dans RIG_DEV (aucune table propre) | — |
| PhysicalFilesFromDematToDelete | Dématérialisation — efface les fichiers déjà traités | Outils/Exe/Batch/PhysicalFilesFromDematToDelete/PhysicalFilesFromDematToDelete/PhysicalFilesFromDematToDelete.csproj | absent | recherche : « PhysicalFilesFromDematToDelete » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| PlanificateurTaches | Tâches planifiées — planification des flux EDI en tâches Windows (réglée dans EdiAdmin) | Edi/DLL/PlanificateurTaches/PlanificateurTaches.csproj | sans objet | bibliothèque qui crée des tâches Windows sur la machine de RIG v2 ; chaque traitement et chaque échange de la V3 porte son heure (`Serveur/Socle/Supervision/PlanificateurNocturne.cs`, `Serveur/Socle/Echanges/EchangePlanifie.cs`), publiée avec son dernier passage par la supervision | tâches Windows, dans aucune table de RIG_DEV | — |
| PlieuseImportRig | Plieuse — importe les plis de RIG | Outils/Exe/Plieuse/PlieuseImportRig/PlieuseImportRig.csproj | partiel | la V3 prépare les plis pour la plieuse (`Serveur/Socle/Echanges/Plieuse.cs`) ; ce programme, de l'autre côté, n'est pas repris | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| PlieuseTraitement1ImportFichier | Plieuse — importe les fichiers | Outils/Exe/Plieuse/PlieuseTraitement1ImportFichier/PlieuseTraitement1ImportFichier.csproj | absent | recherche : « PlieuseTraitement1ImportFichier » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| PlieuseTraitement2ImportAdresse | Plieuse — importe les adresses | Outils/Exe/Plieuse/PlieuseTraitement2ImportAdresse/PlieuseTraitement2ImportAdresse.csproj | absent | recherche : « PlieuseTraitement2ImportAdresse » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| PlieuseTraitement3VerificationAdresse | Plieuse — vérifie les adresses | Outils/Exe/Plieuse/PlieuseTraitement3VerificationAdresse/PlieuseTraitement3VerificationAdresse.csproj | absent | recherche : « PlieuseTraitement3VerificationAdresse » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| PlieuseTraitement4DemandeSmartData | Plieuse — demande les données SmartData de La Poste | Outils/Exe/Plieuse/PlieuseTraitement4DemandeSmartData/PlieuseTraitement4DemandeSmartData.csproj | absent | recherche : « PlieuseTraitement4DemandeSmartData » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| PlieuseTraitement5EchangeCIP | Plieuse — échange avec La Poste (CIP) | Outils/Exe/Plieuse/PlieuseTraitement5EchangeCIP/PlieuseTraitement5EchangeCIP.csproj | partiel | la V3 lit les statuts de La Poste (`Serveur/Socle/Echanges/FluxEntrants.cs`) ; ÉCART : l'échange direct avec La Poste, voir « LRAR électroniques » plus bas | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| PoolEdition | Éditions de nuit — pool d'éditions (impression en lot) | VB6/Exe/batch/RIG_PoolEdition/PoolEdition.vbp | sans objet | l'exécutable ouvre seulement l'écran « Pool d'éditions » (clsPoolEditions, frmListeEditions), retiré le 03/12/2026 à la demande de l'utilisateur ; la fermeture des files et des lots est dans `Serveur/Socle/Exploitation/EditionsEnLot.cs` | aucun traitement propre | — |
| PrintEnveloppe | Impression — enveloppes | Outils/Exe/SERVICES/ServiceImpression/PrintEnveloppe/PrintEnveloppe.csproj | absent | recherche : « PrintEnveloppe » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| PROC_GESTION_SCANNER | Exploitation — gestion des scanners | Outils/Exe/OutilExploit/PROC_GESTION_SCANNER/PROC_GESTION_SCANNER.csproj | partiel | écran suivi dans `docs/reconstruction/couverture-v2/ecrans.md` ; `Serveur/Socle/Comptes/ScannersGreffe.cs` | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| PROC_GESTION_SCANNER_EXE | Exploitation — lanceur de la gestion des scanners | Outils/Exe/OutilExploit/PROC_GESTION_SCANNER/PROC_GESTION_SCANNER_EXE/PROC_GESTION_SCANNER_EXE.csproj | sans objet | lanceur de PROC_GESTION_SCANNER | non mesuré dans RIG_DEV (aucune table propre) | — |
| PROC_LIVRAISON_MAQUETTE | Outil d'Amitel — PROC_LIVRAISON_MAQUETTE | Outils/Exe/OutilExploit/PROC_LIVRAISON_MAQUETTE/PROC_LIVRAISON_MAQUETTE.csproj | sans objet | outil de développement, de livraison ou de réparation de RIG v2, jamais lancé par un greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| ProcessusRigPdf | Éditions — ouvre un PDF de RIG | Outils/Exe/Batch/ProcessusRigPdf/ProcessusRigPdf.csproj | sans objet | lanceur de RIG v2, la V3 montre le document dans l'application | non mesuré dans RIG_DEV (aucune table propre) | — |
| RattrapageFJPapeete | Reprise ponctuelle — Rattrapage FJPapeete | Outils/Exe/BatchOneShot/RattrapageFJPapeete/RattrapageFJPapeete.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| RattrapageLienEmettriceInsNP | Reprise ponctuelle — Rattrapage Lien Emettrice Ins NP | Outils/Exe/BatchOneShot/RattrapageLienEmettriceInsNP/RattrapageLienEmettriceInsNP.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| RechercheEntreprise | RCS — recherche d'une entreprise en ligne de commande | Outils/Exe/Batch/RechercheEntreprise/RechercheEntreprise.csproj | sans objet | lanceur de RIG v2, la recherche est un écran | non mesuré dans RIG_DEV (aucune table propre) | — |
| Reclamation_LR_CIP | LRAR — réclame à La Poste une lettre sans retour | Outils/Exe/Plieuse/Reclamation_LR_CIP/Reclamation_LR_CIP.csproj | absent | recherche : « Reclamation_LR_CIP » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| RecuperationInfosNaissance | Reprise ponctuelle — Recuperation Infos Naissance | Outils/Exe/BatchOneShot/RecuperationInfosNaissance/RecuperationInfosNaissance.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| RecupLigneEdition | Outil d'Amitel — Recup Ligne Edition | Outils/Exe/OutilExploit/RecupLigneEdition/RecupLigneEdition.csproj | sans objet | outil de développement, de livraison ou de réparation de RIG v2, jamais lancé par un greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| RecupMot | Éditions — ramasse les fichiers .mot | Outils/Exe/Batch/RecupMot/RecupMot.csproj | sans objet | son propre commentaire dit qu'il n'y a rien à récupérer | non mesuré dans RIG_DEV (aucune table propre) | — |
| REDA_GenererDoc | Rédaction — fabrique le document d'une décision | Outils/Exe/Batch/REDA_GenererDoc/REDA_GenererDoc.csproj | partiel | la V3 pose le message (`Serveur/Socle/EcransGeneres/EcrivainRedactionEnMasse.cs`, `Serveur/Socle/EcransGeneres/MessagesBatchV2.cs`) et fabrique la lettre d'envoi (`Serveur/Socle/Editions/LettreEnvoiReda.cs`) | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| RegenererLiassesCfeManquantes | Reprise ponctuelle — Regenerer Liasses Cfe Manquantes | Outils/Exe/BatchOneShot/RegenererLiassesCfeManquantes/RegenererLiassesCfeManquantes.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| RelanceGedJudiciaireToRCS | GED — relance la copie des décisions au dossier RCS | Outils/Exe/Batch/RelanceGedJudiciaireToRCS/RelanceGedJudiciaireToRCS.csproj | absent | recherche : « RelanceGedJudiciaireToRCS » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| RemoveBlankPages | Éditions — retire les pages blanches d'un PDF | Outils/Exe/Batch/RemoveBlankPages/RemoveBlankPages.csproj | sans objet | outil de rendu de RIG v2 ; la V3 rend ses documents elle-même (Serveur/Socle/Editions/RenduPdf.cs) | non mesuré dans RIG_DEV (aucune table propre) | — |
| RenommeFichiersAPA | Exploitation — renommage de fichiers APA | Exploit/Exe/RenommeFichiersAPA/RenommeFichiersAPA.csproj | absent | recherche : « RenommeFichiersAPA » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| ReplicationVidiged | GED — recopie l'ancienne GED VidiGED | Outils/Exe/Batch/ReplicationVidiged/ReplicationVidiged.csproj | sans objet | la V3 garde ses documents dans sa base | non mesuré dans RIG_DEV (aucune table propre) | — |
| RetourNotificationManquemantRETOURNOT | Reprise ponctuelle — Retour Notification Manquemant RETOURNOT | Outils/Exe/BatchOneShot/RetourNotificationManquemantRETOURNOT/RetourNotificationManquemantRETOURNOT/RetourNotificationManquemantRETOURNOT.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| RIG_Client_ImpressionLot1 | Éditions — imprime en lot les éditions du RCS | Outils/Exe/Batch/RIG_Client_ImpressionLot1/RIG_Client_ImpressionLot1.csproj | partiel | `Serveur/Socle/Exploitation/EditionsEnLot.cs`, ordre d'impression comparé (`tests/SocleSupervisionCheck/TraitementsDeNuit.cs`) ; imprimante réelle non essayée | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| RIG_Factu_Epuration_Clt_Divers | Facturation — épure les clients divers | Outils/Exe/RIG/RIG_Factu_Epuration_Clt_Divers/RIG_Factu_Epuration_Clt_Divers.vbp | absent | recherche : « RIG_Factu_Epuration_Clt_Divers » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| RIG_Print_Demande | Éditions — imprime les éditions d'une demande | Outils/Exe/Batch/RIG_Print_Demande/RIG_Print_Demande.csproj | partiel | la V3 fabrique et imprime les éditions d'une demande (`Serveur/Socle/Editions/ProductionV3.cs`, `Serveur/Socle/Impression/ImprimeurGroupes.cs`) ; envoi par courriel de ce programme non comparé | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| RIG_Send_Email | Courriels — envoi | Outils/Exe/RIG/RIG_Send_Email/RIG_Send_Email.csproj | partiel | `Serveur/Socle/Courriels/ServiceCourriels.cs`, `Serveur/Socle/Courriels/MenageCourriels.cs` ; envoi réel éteint | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| RIG_Service_Edition | Éditions — service d'édition : fabrique les documents des demandes d'édition | VB6/Exe/Services/RIG_Service_Edition/RIG_Service_Edition.vbp | absent | la V3 pose les demandes d'édition (`Serveur/Socle/EcransGeneres/EditionsV2.cs`) et montre le document fabriqué (`Pont/ApercuEditionPlan.cs`) ; la fabrication reste à ce service ; recherche : « RIG_Service_Edition » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | DEMANDE_EDITION : 4 304 159 lignes | 3 (P2) |
| RIG_TMS_CreationExercices | Traitements de nuit — création des exercices comptables | VB6/Exe/batch/RIG_TMS_CREATIONEXERCICES/RIG_TMS_CreationExercices.vbp | couvert | mêmes effets que EdiGererExercices, qui l'a remplacé dans RIG v2 (ExManquants.cls) : `Serveur/Socle/Exploitation/ExercicesManquants.cs`, `tests/SocleSupervisionCheck/TraitementsDeNuit.cs` ; voir « Traitements de nuit et outils d'exploitation » plus bas | remplacé dans RIG v2 par l'EDI CREER_EXERCICES | — |
| RIG_TMS_FACTURATION | Traitements de nuit — facturation de nuit | VB6/Exe/batch/RIG_TMS_Facturation/RIG_TMS_FACTURATION.vbp | couvert | lot 7 du plan-30d57fd7 : `Serveur/Socle/Exploitation/FacturationDeNuit.cs`, éteint par défaut ; `tests/SocleSupervisionCheck/TraitementsDeNuit.cs` : la nuit du 19/03/2026 refaite, 266 factures, 90 encaissements, 56 lignes de comptabilité, 0 écart ; tirage du chef : passages du 20/03/2026 (370 factures, 64 encaissements) et du 26/02/2026 (303 et 125), 0 écart ; 40 journées passées par COMPTABILISATION.cls, 39 au mot près, la 40e suit une facture retouchée depuis ; voir « Traitements de nuit et outils d'exploitation » plus bas | le passage en comptabilité a lieu chaque jour ; dans RIG_DEV il est réglé « MANUEL » : un agent le lance le matin | — |
| RigAdminProgram | Outil d'Amitel — Rig Admin Program | Outils/Exe/OutilExploit/RigAdminProgram/RigAdminProgram.csproj | sans objet | outil de développement, de livraison ou de réparation de RIG v2, jamais lancé par un greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| RigAffichageDoc | Éditions — affiche un document avant impression | Outils/Exe/RIG/RigAffichageDoc/RigAffichageDoc.csproj | partiel | la V3 montre le PDF dans l'application et ouvre Word pour un .doc (`Serveur/Socle/EcransGeneres/EditionsRcsV2.cs`, `Pont/ApercuEditionPlan.cs`) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| RigCompilationProcessus | Outil d'Amitel — Rig Compilation Processus | Outils/Exe/OutilExploit/RigCompilationProcessus/RigCompilationProcessus.csproj | sans objet | outil de développement, de livraison ou de réparation de RIG v2, jamais lancé par un greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| RigExploit | Exploitation — service d'exploitation par RPC et tâches planifiées (RigTachePlanifiee.cs) | Exploit/DLL/RigExploit/RigExploit.csproj | sans objet | classe marquée [Obsolete(…, true)], interdite le 13/03/2018 dans RIG v2 : plus rien ne peut l'appeler | aucun appel possible | — |
| RigExploitInterface | Exploitation — contrat du service d'exploitation (RPC) | Exploit/DLL/RigExploitInterface/RigExploitInterface.csproj | sans objet | bibliothèque de RigExploit | non mesuré dans RIG_DEV (aucune table propre) | — |
| RigLivraison | Outil d'Amitel — Rig Livraison | Outils/Exe/OutilExploit/RigLivraison/RigLivraison.csproj | sans objet | outil de développement, de livraison ou de réparation de RIG v2, jamais lancé par un greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| ServiceAlertes | Alertes de l'accueil — compteurs par greffe | Outils/Exe/SERVICES/ServiceAlertes/ServiceAlertes.csproj | partiel | `Serveur/Socle/Accueil/CalculAlertesGreffes.cs`, `Serveur/Socle/EcransMain/LectureAlertes.cs` | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| ServiceBatch | Technique — Service Batch | Outils/Exe/SERVICES/ServiceBatch/ServiceBatch.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| ServiceBatchRPC | Technique — Service Batch RPC | Outils/Exe/SERVICES/ServiceBatchRPC/ServiceBatchRPC.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| ServiceCommandeRig | Technique — Service Commande Rig | Outils/Exe/SERVICES/ServiceCommandeRig/ServiceCommandeRig.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| ServiceEdition | Éditions — service qui fabrique les éditions en attente | Outils/Exe/SERVICES/ServiceEdition/ServiceEdition.csproj | partiel | la V3 fabrique les siennes (`Serveur/Socle/Editions/ProductionV3.cs`, `Serveur/Socle/Editions/ModuleEditions.cs`) ; couverture par modèle : `docs/reconstruction/couverture-v2/editions.md` | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| ServiceEditionInfogreffeVax | Éditions — service d'édition Infogreffe (SG2) | VB6/Exe/Services/AMITEL - Service Edition - SG2/ServiceEditionInfogreffeVax.vbp | absent | recherche : « ServiceEditionInfogreffeVax » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| ServiceEmail | Courriels — service d'envoi | Outils/Exe/SERVICES/ServiceEmail/ServiceEmail.csproj | partiel | `Serveur/Socle/Courriels/ServiceCourriels.cs` ; envoi réel éteint | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| ServiceExploit | Technique — Service Exploit | Outils/Exe/SERVICES/ServiceExploit/ServiceExploit.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| ServiceFichiers | GED — service des fichiers et des copies conformes | Outils/Exe/SERVICES/ServiceFichiers/ServiceFichiers.csproj | partiel | `Serveur/Socle/EcransGeneres/FichierGed.cs`, `Serveur/Socle/EcransGeneres/TamponCopieConforme.cs` | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| ServiceFichierSimple | Technique — Service Fichier Simple | Outils/Exe/SERVICES/ServiceFichierSimple/ServiceFichierSimple.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| ServiceFichierWCF | Technique — Service Fichier WCF | Outils/Exe/SERVICES/ServiceFichierWCF/ServiceFichierWCF.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| ServiceGED | GED — service de la GED | Outils/Exe/SERVICES/ServiceGED/ServiceGED.csproj | partiel | la V3 tient sa GED (`Serveur/Socle/Ged/ModuleGed.cs`) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| ServiceIA | IA — file des analyses | Outils/Exe/SERVICES/ServiceIA/ServiceIA.csproj | absent | recherche : « ServiceIA » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| ServiceImageWCF | Technique — Service Image WCF | Outils/Exe/SERVICES/ServiceImageWCF/ServiceImageWCF.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| ServiceImpression | Impression — service | Outils/Exe/SERVICES/ServiceImpression/ServiceImpression.csproj | partiel | `Serveur/Socle/Impression/ImprimanteWindows.cs`, `Serveur/Socle/Impression/ImprimeurGroupes.cs` ; imprimante réelle non essayée | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| ServiceImpressionDiffere | Éditions — impression différée | VB6/Exe/Services/RIG_Service_ImpressionDiffere/ServiceImpressionDiffere.vbp | couvert | lot 7 du plan-30d57fd7 : `Serveur/Socle/Exploitation/EditionsEnLot.cs`, éteint par défaut ; `tests/SocleSupervisionCheck/TraitementsDeNuit.cs` : la journée du 19/03/2026 refaite, 10 files fermées à la même minute, 14 documents, 3 lots et 32 éditions, 0 écart. Reste : l'imprimante réelle (lot 8 du plan-9ec7f16d) ; voir « Traitements de nuit et outils d'exploitation » plus bas | FILE_EDITION / TRAITEMENT_EDITION : 5 354 fermetures depuis 2025, dernière 25/03/2026 ; 447 fermetures de chacun des trois lots de commandes | — |
| ServiceLanceurImpression | Impression — lanceur du service | Outils/Exe/SERVICES/ServiceLanceurImpression/ServiceLanceurImpression.csproj | sans objet | lanceur du service d'impression de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| ServiceOCR | GED — service de reconnaissance du texte | Outils/Exe/SERVICES/ServiceOCR/ServiceOCR.csproj | absent | recherche : « ServiceOCR » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| ServicePagesBlanches | Numérisation — retire les pages blanches | Outils/Exe/SERVICES/ServicePagesBlanches/ServicePagesBlanches.csproj | absent | recherche : « ServicePagesBlanches » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| ServicePDF | Éditions — service de rendu PDF | Outils/Exe/SERVICES/ServicePDF/ServicePDF.csproj | sans objet | outil de rendu de RIG v2 ; la V3 rend ses documents elle-même (Serveur/Socle/Editions/RenduPdf.cs) | non mesuré dans RIG_DEV (aucune table propre) | — |
| ServicePdfToPS | Service abandonné | Outils/Exe/SERVICES/_Obsolete/ServicePdfToPs/ServicePdfToPS.csproj | sans objet | dossier « _Obsolete » | non mesuré dans RIG_DEV (aucune table propre) | — |
| ServiceSignatureOODRIVE | Signature — envoi au juge par Oodrive | Outils/Exe/SERVICES/ServiceSignatureOODRIVE/ServiceSignatureOODRIVE.csproj | absent | citée comme non faite dans Serveur/Socle/EcransGeneres/EcrivainSignatureElectronique.cs | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| ServiceTcpExemple | Technique — Service Tcp Exemple | Outils/Exe/SERVICES/ServiceTcpExemple/ServiceTcpExemple.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| ServiceVidiged | Technique — Service Vidiged | Outils/Exe/SERVICES/ServiceVidiged/ServiceVidiged.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| ServiceWebWcf | Technique — Service Web Wcf | Outils/Exe/SERVICES/ServiceWebWcf/ServiceWebWcf.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| ServiceWord | Éditions — Word en service | Outils/Exe/SERVICES/ServiceWord/ServiceWord.csproj | partiel | la V3 fabrique sans Word (`Serveur/Socle/Editions/MoteurModelesHtml.cs`, `Serveur/Socle/Editions/ModelesWord.cs`) | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| ServiceWordRPC | Éditions — appel distant de Word | Outils/Exe/SERVICES/ServiceWordRPC/ServiceWordRPC.csproj | sans objet | accès distant au service Word de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| SignatureOodriveCallback | Signature — retour d'Oodrive | Outils/Exe/SERVICES/SignatureOodriveCallback/SignatureOodriveCallback.csproj | absent | recherche : « SignatureOodriveCallback » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 3 (P2) |
| SuiviCommandeWeb | Commandes web — suivi des commandes web (fenêtre vide dans les sources) | Edi/Exe/SuiviCommandeWeb/SuiviCommandeWeb.csproj | couvert | l'écran Commandes web de la V3 fait le suivi (parcours VERT) : `Pont/EcranCommandesWeb.cs`, `Serveur/Socle/EcransMain/LectureCommandesWeb.cs` | COMMANDE_WEB : 3 513 lignes, dernière 17/12/2026, 3 513 depuis 2025 | — |
| Superviseur | Supervision — surveillance des automates EDI | Edi/Exe/Superviseur/Superviseur.csproj | sans objet | malgré son nom, il ne surveille rien : il lance, sur la machine de RIG v2, les ordres XML déposés dans un dossier par greffe (PathSuperViseurReception). Chaque échange de la V3 lit lui-même ses fichiers ; la surveillance est `Serveur/Socle/Supervision/Surveillant.cs` | aucune table du greffe | — |
| TariferLiquidationAstreinte | Reprise ponctuelle — Tarifer Liquidation Astreinte | Outils/Exe/BatchOneShot/TariferLiquidationAstreinte/TariferLiquidationAstreinte.csproj | sans objet | correction jouée une fois sur les données de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| TcpClient | Technique — Tcp Client | Outils/Exe/SERVICES/ServiceTcpExemple/TcpClientExemple/TcpClient.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| TestBatch | Technique — Test Batch | Outils/Exe/Batch/BatchAzureServiceBus/TestBatch/TestBatch.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| TestDataMatrix | Plieuse — essai des codes imprimés | Outils/Exe/Plieuse/TestDataMatrix/TestDataMatrix.csproj | sans objet | programme d'essai | non mesuré dans RIG_DEV (aucune table propre) | — |
| TestEdition | Outil d'Amitel — Test Edition | Outils/Exe/OutilExploit/TestEdition/TestEdition.csproj | sans objet | outil de développement, de livraison ou de réparation de RIG v2, jamais lancé par un greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| testService | Technique — test Service | Outils/Exe/SERVICES/ServiceExploit/testService/testService/testService.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| testWebservice | Technique — test Webservice | Outils/Exe/SERVICES/testWebservice/testWebservice.csproj | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| TMS_CMAG | Site web (obsolète) — ancien site web (dossier « Obsolete RA et ancien site Web ») | VB6/Web/Obsolete RA et ancien site Web/TMS_CMAG/TMS_CMAG.vbp | sans objet | rangé « Obsolete » dans les sources V2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| TMS_EUREVAL | Site web (obsolète) — ancien site web (dossier « Obsolete RA et ancien site Web ») | VB6/Web/Obsolete RA et ancien site Web/TMS_EUREVAL/TMS_EUREVAL.vbp | sans objet | rangé « Obsolete » dans les sources V2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| TMS_MER | Site web (obsolète) — ancien site web (dossier « Obsolete RA et ancien site Web ») | VB6/Web/Obsolete RA et ancien site Web/TMS_MER/TMS_MER.vbp | sans objet | rangé « Obsolete » dans les sources V2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| TMS_MER_SELLIGENT | Site web (obsolète) — ancien site web (dossier « Obsolete RA et ancien site Web ») | VB6/Web/Obsolete RA et ancien site Web/TMS_MER_SELLIGENT/TMS_MER_SELLIGENT.vbp | sans objet | rangé « Obsolete » dans les sources V2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| TMS_RA | Site web (obsolète) — ancien site web (dossier « Obsolete RA et ancien site Web ») | VB6/Web/Obsolete RA et ancien site Web/TMS_RA/TMS_RA.vbp | sans objet | rangé « Obsolete » dans les sources V2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| TMS_SWLG_ENROLEMENT | Site web local — enrôlement par le site web du greffe | VB6/Web/Site Local/TMS_SWLG_ENROLEMENT/TMS_SWLG_ENROLEMENT.vbp | couvert | la V3 prend l'assignation sur le site, ouvre la demande, et l'agent l'accepte ou la refuse dans « Enrôlement judiciaire » : `Serveur/Socle/Echanges/SiteWebEnrolements.cs`, éteint par défaut. 20 affaires tirées au sort sur 420 comme RIG v2, 1 460 champs sur 1 460 (`tests/EchangesCheck/SiteWebEnrolements.cs`). Reste : un premier passage sur le vrai site ; voir « INSEE, site web du greffe et Infogreffe, derniers restes » plus bas | WEB_DEMANDE : 14 468 lignes, dernière 17/03/2026, 420 depuis 2025 | — |
| TMS_SWLG_LISTE_ENTRP | Site web local — liste des entreprises du site web du greffe | VB6/Web/Site Local/TMS_SWLG_LISTE_ENTRP/TMS_SWLG_LISTE_ENTRP.vbp | couvert | les six listes, sur les cinq délais du greffe, sont faites et mises en vente par `Serveur/Socle/Echanges/SiteWebListes.cs`, éteint par défaut. 30 listes sur 30 (16 710 lignes) comme les requêtes de RIG v2 (`tests/EchangesCheck/SiteWebEnrolements.cs`). Reste : un premier dépôt sur le vrai site ; voir « INSEE, site web du greffe et Infogreffe, derniers restes » plus bas | non mesuré : la base du site n'est pas sur le serveur de développement | — |
| ToPDF | Éditions — convertit un fichier en PDF | Outils/Exe/Batch/ToPDF/ToPDF.csproj | sans objet | outil de rendu de RIG v2 ; la V3 rend ses documents elle-même (Serveur/Socle/Editions/RenduPdf.cs) | non mesuré dans RIG_DEV (aucune table propre) | — |
| ToPS | Éditions — convertit un fichier en PostScript | Outils/Exe/Batch/ToPS/ToPS.csproj | sans objet | outil de rendu de RIG v2 ; la V3 rend ses documents elle-même (Serveur/Socle/Editions/RenduPdf.cs) | non mesuré dans RIG_DEV (aucune table propre) | — |
| TraitementDiffereProcNUM | Numérisation — archive la file numérisée | Outils/Exe/Batch/TraitementDiffereProcNUM/TraitementDiffereProcNUM/TraitementDiffereProcNUM.csproj | partiel | la V3 pose dans la file (`Serveur/Socle/EcransGeneres/EcrivainSuiviIp.cs`) ; l'archivage différé n'est pas fait | non mesuré dans RIG_DEV (aucune table propre) | 2 (P3) |
| TranfertMessagebatch | Exploitation — transfère les messages en attente entre serveurs | Outils/Exe/Batch/TranfertMessagebatch/TranfertMessagebatch/TranfertMessagebatch.csproj | sans objet | file de messages propre aux serveurs de RIG v2 | non mesuré dans RIG_DEV (aucune table propre) | — |
| TransfertDROM | Outre-mer — transferts des greffes d'outre-mer | Edi/Exe/EdiBatch/TransfertDROM/TransfertDROM.csproj | absent | recherche : « TransfertDROM » cité nulle part dans le code V3 (Serveur, Pont, Contrats, Metier, web/src) | non mesuré dans RIG_DEV (aucune table propre) | 1 (P3) |
| TransInfogreffeMetier | Infogreffe — règles métier des transmissions Infogreffe | Edi/DLL/TransInfogreffeMetier/TransInfogreffeMetier.csproj | sans objet | bibliothèque de EdiTransInfogreffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| tstINTERJCT | Judiciaire — test de EdiINTERJCT | Edi/DLL/EdiMetier/EdiINTERJCT/tstINTERJCT/tstINTERJCT.csproj | sans objet | programme de test | non mesuré dans RIG_DEV (aucune table propre) | — |
| tstVidigedVb6 | Technique — tst Vidiged Vb6 | Outils/Exe/SERVICES/ServiceVidiged/Tstvb6/tstVidigedVb6.vbp | sans objet | essai, exemple ou plomberie des serveurs de RIG v2 (file de messages, accès distant) ; aucun travail de greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| VerifFrameWork | Outil d'Amitel — Verif Frame Work | Outils/Exe/OutilExploit/VerifFrameWork/VerifFrameWork.csproj | sans objet | outil de développement, de livraison ou de réparation de RIG v2, jamais lancé par un greffe | non mesuré dans RIG_DEV (aucune table propre) | — |
| WebserviceKbisRPCInterface | Service abandonné | Outils/Exe/SERVICES/_Obsolete/WebserviceKbisInterfaceRPC/WebserviceKbisRPCInterface.csproj | sans objet | dossier « _Obsolete » | non mesuré dans RIG_DEV (aucune table propre) | — |
| WWWBase | Site web clients — base du site web des clients du greffe | Edi/DLL/WWWBase/WWWBase.csproj | couvert | la V3 lit et écrit elle-même la base du site, sans cette bibliothèque : commandes (`Serveur/Socle/Echanges/SiteWebCommandes.cs`), enrôlements (`Serveur/Socle/Echanges/SiteWebEnrolements.cs`), listes vendues et dates de départ (`Serveur/Socle/Echanges/SiteWebListes.cs`) | WEB_DEMANDE : 14 468 lignes, dernière 17/03/2026, 420 depuis 2025 | — |
| XmlToPdf | Éditions — rend un XML en PDF | Outils/Exe/Batch/XmlToPdf/XmlToPdf.csproj | sans objet | outil de rendu de RIG v2 ; la V3 rend ses documents elle-même (Serveur/Socle/Editions/RenduPdf.cs) | non mesuré dans RIG_DEV (aucune table propre) | — |

## 2. Échanges extérieurs par partenaire

| Partenaire | Échanges | Programmes V2 | Statut | Preuve V3 | Usage réel (RIG_DEV) | Priorité |
|---|---|---|---|---|---|---|
| Infogreffe | transmissions, Kbis XML, GEIDE, commandes web | EdiTransInfogreffe, EdiKbisXml, EdiGEIDEDeCIx*, EdiCmdWeb | couvert | les quatre échanges sont faits par la V3 et comparés à RIG v2, éteints par défaut : commandes de documents (`Serveur/Socle/Echanges/InfogreffeCommandes.cs`), actes, pièces et décisions (`Serveur/Socle/Echanges/InfogreffeTransmissions.cs`), Kbis et non-inscrits (`Serveur/Socle/Echanges/InfogreffeKbis.cs`) ; voir « Infogreffe et site web du greffe » plus bas. EUID demandé pour une société venue d'un autre greffe (`Serveur/Socle/Echanges/InfogreffeEuid.cs`) et courriels d'alerte (`Serveur/Socle/Echanges/InfogreffeAlertes.cs`) : lot 30, voir « INSEE, site web du greffe et Infogreffe, derniers restes » plus bas. Reste : un premier échange réel avec Infogreffe | depuis 09/2024, 40 greffes (EDI_GREFFE_2025) : Kbis 14 206 fichiers, non-inscrits 10 308, actes 16 031, pièces judiciaires 34 596, décisions 1 712 ; COMMANDE_WEB : 3 513 depuis 2025 | — |
| INPI / RNE | actes et bilans déposés transmis à l'INPI (INPI_TRANS_DEPOT_IMR), IMR CSV, lots, liasses CFE / guichet unique, RBE | EdiINPISupDoubleOrig, EdiImrINPI, EdiINPILot, EdiCfe, EdiLiasseCfe, EdiFluxGenerique (INPI_FORMA), EdiRbeHisto, EdiBeDivergence | partiel | refaits, comparés à RIG v2 et éteints par défaut : dépôts et inscriptions transmis et leurs retours (`Serveur/Socle/Echanges/InpiImr.cs`, `Serveur/Socle/Echanges/InpiInscriptions.cs`, `Serveur/Socle/Echanges/InpiRetours.cs`), formalités, actes et comptes reçus (`Serveur/Socle/Echanges/InpiFormalites.cs`), connecteur et accusé (`Serveur/Socle/Echanges/InpiConnecteur.cs`), validations, refus et réclamations (`Serveur/Socle/Echanges/InpiReponses.cs`), liasses REGENT émises (`Serveur/Socle/Echanges/LiassesRegentEnvoi.cs`), divergences reçues (`Serveur/Socle/Echanges/DivergencesBeneficiaires.cs`), portail lu et répondu (`Serveur/Socle/Echanges/DivergencesPortail.cs`), inscriptions d'office envoyées (`Serveur/Socle/Echanges/InpiOffice.cs`) ; voir « Échanges avec l'INPI et entre greffes » plus bas. L'agent décide des signalements reçus (`Serveur/Socle/EcransGeneres/DecisionsSignalementV2.cs`) et la déclaration d'Infogreffe est demandée (`Serveur/Socle/Echanges/DeclarationsDibe.cs`). Reste : l'envoi réel ; repassé partiel au lot 22 (31/12/2026) : RIG v2 a changé, à porter : rapports d'office MORNR et MORBI, mention non diffusable passée (`changements-v2.md`) | INPI_TRANS_DEPOT_IMR : 874 917 lignes, dernière 25/03/2026, 25 879 depuis 2025 ; DEMAT_LIASSE_CFE : 185 567 lignes, dernière 20/07/2026, 37 358 depuis 2025 | 9 (P1) |
| BODACC | annonces légales (directes et par Infogreffe) | EdiBodacc, EdiInfogBodacc | couvert | avis rédigés, fichiers, retours DILA et Polynésie faits et comparés à RIG v2 (`Serveur/Socle/Echanges/BodaccRedaction.cs`, `Serveur/Socle/Echanges/BodaccAnnonces.cs`, `Serveur/Socle/Echanges/BodaccRetours.cs`) : 0 annonce refusée sur 56 024 ; l'échange par Infogreffe est sans objet (arrêté en 2022) ; éteint par défaut. Reste : l'envoi réel ; voir « Avis BODACC rédigés par la V3 » plus bas | BODACC : 738 894 lignes, dernière 06/11/2026, 55 988 depuis 2025 | — |
| Banque de France | jugements, FIBEN, MOF/ROF | EdiBanqueFrance, EdiMofRofPc, EdiCorr*BdfRcs | partiel | avis RCS, avis judiciaires, mentions et radiations d'office, correctifs : `Serveur/Socle/Echanges/AvisRcsBanqueDeFrance.cs`, `Serveur/Socle/Echanges/AvisJudiciairesBanqueDeFrance.cs`, `Serveur/Socle/Echanges/MentionsOfficeAutomatiques.cs`, `Serveur/Socle/Echanges/CorrectifsBanqueDeFrance.cs`, comparés à la V2 sur des lignes réelles tirées au sort, 0 écart ; éteints par défaut. Reste : l'envoi réel ; voir « BODACC et Banque de France, jusqu'à la porte d'envoi » plus bas ; repassé partiel au lot 22 (31/12/2026) : RIG v2 a changé, à porter : un avis mal formé est écarté et signalé, les autres partent (`changements-v2.md`) | EDI_BDF : 42 360 lignes, dernière 08/09/2026, 2 698 depuis 2025 ; EDI_BDF_RCS : 271 546 lignes, dernière 24/03/2026, 23 970 depuis 2025 ; EDI_MOF : 41 066 lignes, dernière 24/03/2026, 2 989 depuis 2025 | 9 (P1) |
| Avocats (RPVA / RPJC) | enrôlements, inscriptions, renvois, conclusions | EdiRPJC* | couvert | demandes reçues, réponses, accusés dans les deux sens et courriels d'information (`Serveur/Socle/Echanges/AvocatsRpva.cs`, `Serveur/Socle/Echanges/CourrielsEchanges.cs`) ; à l'acceptation, la facture, le placet et l'assignation classée (`Serveur/Socle/Echanges/AvocatsAcceptation.cs`, 502 des 509 acceptations depuis 2025 sans écart, 0 refus) ; éteints par défaut. Reste : l'envoi réel ; voir « Avocats, Tribunal digital, annonces légales, interdits de gérer » plus bas | DEMAT_RPJC_ENR : 521 depuis 2025 ; DEMAT_RPJC_INS : 302 ; DEMAT_RPJC_REN : 194 ; DEMAT_RPJC_TRCNC : 349 | — |
| Tribunal digital | saisines et pièces | EdiFluxTRID | couvert | saisines, réponses, retours, accusés, courriels et documents du greffe vers le portail refaits par la V3 et comparés à RIG v2, éteints par défaut (`Serveur/Socle/Echanges/TribunalDigital.cs`, `Serveur/Socle/Echanges/TribunalDigitalDocuments.cs`) ; voir « Avocats, Tribunal digital, annonces légales, interdits de gérer » plus bas. Une édition en attente se destine au portail (case et nature du panneau « Éditions »), si l'annuaire des avocats (CNBF) ou, à défaut, celui des comptes IDENUM y connaît le destinataire (`Serveur/Socle/Echanges/AnnuaireCnbf.cs`, `Serveur/Socle/Echanges/AnnuaireIdenum.cs`, `Serveur/Socle/EcransGeneres/EditionTribunalDigital.cs`, éteint par défaut). Reste : l'envoi réel | DEMAT_TRIBUNAL_DIGITAL_CREFO : 1 726 lignes, dernière 03/12/2026, 644 depuis 2025 | — |
| FNIG / casier judiciaire | interdictions de gérer, casier | EdiFnig, EdiInterdictionGerer, EdiCasierJudiciaire | couvert | demandes FNIG, interdictions échues et casier refaits par la V3 et comparés à RIG v2, éteints par défaut (`Serveur/Socle/Echanges/InterditsDeGerer.cs`, `Serveur/Socle/Echanges/CasierJudiciaireNational.cs`) ; voir « Avocats, Tribunal digital, annonces légales, interdits de gérer » plus bas. Les listes papier du casier sont faites (TRCJNRET, 20 sur 20, lot 24). Sans objet : la demande FNIG tirée d’un casier (aucune depuis 2022, requête sur la ligne EdiFnig). La réponse de chaque casier est classée au dossier numérique de la formalité, comme la version livrée 2026.6.5 (`Serveur/Socle/Echanges/CasierDossierNumerique.cs`, lot 40). Reste : l’envoi réel | CASIER_JUDICIAIRE_FNIG : 583 lignes, dernière 16/03/2026, 32 depuis 2025 ; CASIER_JUDICIAIRE : 12 805 envoyés depuis 2025 | — |
| Journaux d'annonces légales | annonces judiciaires | EdiJalJud | couvert | bordereaux, retours de parution et courriels (au journal, au greffe, à l'assistance) refaits par la V3 et comparés à RIG v2, éteints par défaut (`Serveur/Socle/Echanges/AnnoncesLegales.cs`, `Serveur/Socle/Echanges/CourrielsEchanges.cs`). Reste : l'envoi réel ; voir « Avocats, Tribunal digital, annonces légales, interdits de gérer » plus bas | BORDEREAU_JAL : 727 lignes, dernière 24/03/2026, 67 depuis 2025 | — |
| LRAR électroniques | lettres « LRAR Premium » du centre d'impression d'Amitel (LRARI_TYPE = CIPREMIUM_LRAR) : les éditions du greffe mises sous pli, annoncées à La Poste, puis leurs retours (statuts, preuves de dépôt, AR numériques) | EdiPlieuse ; hors inventaire : RigPlieuse (Outils/DLL/RigPlieuse/MetierRig/Importation.cs : éditions du greffe regroupées en plis, numéro LRAR « EDT » ou « IFD ») et PlieuseTraitement5EchangeCIP (Outils/Exe/Plieuse : annonces et retours La Poste ; le fichier d'annonce est écrit par le logiciel de la plieuse, pas par RIG). EdiDocaPost n'en fait pas partie (dates d'immatriculation) | couvert | Seul l'envoi réel au centre d'impression manque (relu le 25/12/2026, lot 30 : les trois modèles rares qui restaient sont « couvert » dans `editions.md` ; la version 2026.6.5 y ajoute le découpage d’une demande mère en plusieurs plis, inactif tant que IMPORT_LOT2_DECOUPAGE_MERE_ACTIF n’est pas posé pour le greffe : non repris) : voir « Recommandés électroniques, lot 3 du plan-30d57fd7 », qui remplace les « non joués » de cette ligne. RETOURS de statuts : la V3 intègre les statuts La Poste des plis dans la base du greffe (`Serveur/Socle/Echanges/LrarRetours.cs` ; mise en service par Echanges:Lrar:Greffes, vide par défaut ; centre d'impression lu en lecture seule par Echanges:Lrar:BasePlieuse), identiques au code V2 sur les mêmes flux (`tests/EchangesCheck/Lrar.cs`, 0 écart). ENVOI simulé localement (20/12/2026, passe 3, lot 2). `Serveur/Socle/Echanges/LrarEnvoi.cs` et `Serveur/Socle/Echanges/Plieuse.cs` importent les files MISE_SOUS_PLI2 de la base jetable, inactives par défaut (Echanges:LrarEnvoi:Greffe et Echanges:LrarEnvoi:BaseTest). IMP_ENVELOPPE et IMP_FICHIER relus avec les PDF avant émission et lien LRAR_INFOS dans la même transaction. `tests/EchangesCheck/LrarEnvoi.cs` et `tests/EchangesCheck/OracleV2/OraclePlieuse.proj` exécutent ImportEnveloppe V2 sur les mêmes demandes avec périphériques simulés. Sur le jeu de 4 plis (3 EDT et 1 IFD, 6 pièces), mêmes numéros, références, adresses, gardes, ordre et états. Reprise après panne, deux passages concurrents, puis 4 retours sans doublon. `EchangesCheck.exe --plieuse` (code 0) compare aussi les 7 PDF AMIJUD de RIG_DEV rejoués séparément dans la copie enrichie (804 223 octets identiques à la réception). Aucun pli historique complet disponible. Initiales calculées depuis le compte V3, identiques sur ces 7 cas. Le service de fichiers V2 et l’annonce ne sont pas exécutés. Lot 12 du 20/12/2026, `PROC_RNSURVDEMAT` propose les deux documents du pli par `Serveur/Socle/EcransGeneres/LecteurRetourNotificationDemat.cs` et `Pont/PreuvesLrar.cs`. V2, `TreeViewInstancesInjonction.cs:90,155` ouvre l’index sous « Preuve de dépôt ». `CmdPlieuseRetourLaPostePreuveDepotEtAREntrant.cs:701-704,1125-1148` acquitte le dépôt sans le classer et indexe l’AR. V3, deux PDF fictifs ouverts à l’écran avec un compte simulé, aucun sur le pli voisin. `tests/EcransGeneresBaseCheck/Program.cs` reste à exécuter sur SQL dédié pour les droits et la relecture. RIG_DEV en lecture seule, 29 075 des 29 195 plis Premium liés à une enveloppe, 24 452 index LRAR libellés avis de réception sur 24 221 numéros, aucune paire originale dépôt et AR vérifiée. Voir « LRAR électroniques : le circuit de RIG v2 » plus bas | LRAR_INFOS en CIPREMIUM_LRAR : 29 195 lettres, 25 177 depuis 2025 ; LRAR_DEMAT (statuts des plis, pas des envois) : 210 206 lignes, dernière 07/04/2026, 181 298 depuis 2025 ; LETTRE_RECOMMANDEE : 56 489 lignes, dernière 21/08/2026, 8 709 depuis 2025 | — |
| INSEE | AVISIR, rejets de liasses | EdiInseeAvisir, EdiInseeRejetLiasse | couvert | liasses rejetées reçues et signalées au greffe (`Serveur/Socle/Echanges/InseeRejetsLiasses.cs`) ; liste annuelle des micro-entrepreneurs entrée (`Serveur/Socle/Echanges/InseeListeAnnuelle.cs`) et traitée dans « Radiation d'office » ; comparées à RIG v2, éteintes par défaut. Sans objet : le flux quotidien, arrêté le 22/03/2024. Reste : la réception réelle ; voir « INSEE, site web du greffe et Infogreffe, derniers restes » plus bas | rejets : 72 fichiers du 03/09/2024 au 17/02/2026 (EDI_GREFFE_2025) ; AVISIR : 940 avis le 23/01/2025, 505 le 19/02/2026 (greffe 3801) | — |
| Dépôts dématérialisés | comptes annuels, actes, pièces, notifications | EdiFluxGenerique (INPI_DCA), EdiDematDCA, EdiAJMJ, EdiDematPjControle, EdiNotification | couvert | comptes annuels et régularisations (`Serveur/Socle/Echanges/DematComptesAnnuels.cs`), actes et régularisations (`Serveur/Socle/Echanges/DematActes.cs`), dépôts des mandataires (`Serveur/Socle/Echanges/DematMandataires.cs`), contrôle des pièces (`Serveur/Socle/Echanges/DematControlePieces.cs`), notifications entre greffes dans les deux sens (`Serveur/Socle/Echanges/NotificationsGreffes.cs`, `Serveur/Socle/Echanges/NotificationsEmises.cs`), notifications judiciaires et réponses émises (`Serveur/Socle/Echanges/NotificationsEmisesJudiciaires.cs`), demande de contrôle d'une pièce (`Serveur/Socle/Echanges/DemandesControlePieces.cs`), récupération et accusé (`Serveur/Socle/Echanges/InpiConnecteur.cs`), lecture du coffre-fort des mandataires (`Serveur/Socle/Echanges/CoffreMandataires.cs`) : refaits et comparés à RIG v2, éteints par défaut ; voir « Échanges avec l'INPI et entre greffes » plus bas. Les écarts avec RIG v2 sont tous une donnée changée depuis, preuve dans la même section. Reste : l'envoi réel | DEMAT_DCA : 88 148 lignes, dernière 02/12/2026, 23 804 depuis 2025 ; DEMAT_DAS : 16 557 lignes, dernière 29/10/2026, 2 240 depuis 2025 ; DEMAT_CREFO_PJ : 1 233 193 lignes, dernière 10/12/2026, 400 114 depuis 2025 ; DEMAT_NOTIF : 11 449 lignes, dernière 25/03/2026, 1 810 depuis 2025 | — |
| Site web clients et commandes web | commandes et demandes du site | WWWBase, EdiCmdWebLocal, TMS_SWLG_* | couvert | les commandes de documents du site sont prises par la V3 et suivent le chemin de celles d'Infogreffe (`Serveur/Socle/Echanges/SiteWebCommandes.cs`), éteint par défaut ; voir « Infogreffe et site web du greffe » plus bas. Enrôlement par le site (`Serveur/Socle/Echanges/SiteWebEnrolements.cs`), listes d'entreprises en vente et dates de départ rendues aux clients (`Serveur/Socle/Echanges/SiteWebListes.cs`) : lot 30, voir « INSEE, site web du greffe et Infogreffe, derniers restes » plus bas. Reste : un premier passage sur le vrai site | WEB_DEMANDE : 14 468 lignes, dernière 17/03/2026, 420 depuis 2025 ; COMMANDE : 864 175 lignes, dernière 17/12/2026, 94 751 depuis 2025 | — |
| Coffre-fort électronique (mandataires, procureur, Trésor) | jugements, ordonnances, courriers et certificats remis aux mandataires, au procureur et au Trésor | EdiCoffreFort | couvert | lot 20 du plan-30d57fd7 (31/12/2026) : dépôts créés, fichier et pièces, trois retours et suivi à l'écran (`Serveur/Socle/Echanges/CoffreFortDepots.cs`, `Serveur/Socle/Echanges/CoffreFortRetours.cs`, `Serveur/Socle/EcransMain/LectureCoffreFort.cs`) ; `tests/EchangesCheck/CoffreFort.cs` : 74 dépôts sur 75 tirés au sort égaux au fichier parti, 264 flux sur 267 gardés égaux à l'octet, circuit joué deux fois sans doublon ; éteint par défaut, voir « Coffre-fort électronique » plus bas | DEMAT_CFEC : 63 601 depuis 2025, dernier 24/03/2026 | — |
| Interconnexion des juridictions | affaires, audiences, procédures et dépôts du tribunal, envoyés chaque soir | EdiINTERJCT | couvert | les six envois du soir refaits (`Serveur/Socle/Echanges/InterJuridictions.cs` et ses voisins), éteints par défaut : 60 cas sur 60 par extraction et 138 codes sur 138, identiques à RIG v2 lancé sur les mêmes données (`tests/EchangesCheck/InterJuridictions.cs`). Reste : l'envoi réel ; voir « Interconnexion des juridictions » en fin de page | EDI_GREFFE_2025 : 5,5 millions de flux depuis 2025, dernier 17/02/2026 | — |
| Registres européens (BRIS) | notifications sur les sociétés et leurs succursales, et la réponse du greffe | EdiBris | couvert | lot 19 du plan-30d57fd7 : notifications reçues (documents et demande au nom du dossier), accusé, réponse préparée d'après la décision de l'agent (`Serveur/Socle/Echanges/RegistresEuropeens.cs`, `Serveur/Socle/Echanges/SyntheseBris.cs`), éteintes par défaut : 512 documents de synthèse et 30 fichiers sur 30 égaux à RIG v2 compilé, 11 réponses du greffe 3801 sur 11 (`tests/EchangesCheck/RegistresEuropeens.cs`). Reste : l'envoi réel ; voir « Notifications européennes (BRIS) » en fin de page | 106 reçus et 51 réponses depuis 09/2024, dernier 17/02/2026 | — |
| Portail des sûretés mobilières (hypothèques maritimes) | inscriptions, modifications et radiations des greffes côtiers | EdiHypothequesMaritimes | couvert | lot 19 du plan-30d57fd7 : l'inscription se saisit avec son navire, sa correction et sa radiation la remettent à envoyer ; créations, modifications et radiations préparées et envoyées par la V3 (`Serveur/Socle/Echanges/HypothequesMaritimes.cs`), éteintes par défaut : 227 radiations gardées sur 227 refaites, fichiers égaux à RIG v2 compilé (`tests/EchangesCheck/HypothequesMaritimes.cs`). Reste : l'envoi réel ; voir « Hypothèques maritimes » en fin de page | 314 créations, 1 012 modifications, 227 radiations, dernière 17/02/2026 | — |

## 3. Refait par le lot 3 : les avis RCS pour la Banque de France

**Ce que fait la V2** (`EdiBanqueFranceAvisRCSEdiSortant.cs`, 306 lignes ; joué par l'automate EDI chaque soir vers 20 h : 378 des
388 fichiers BDF_RCS de 2025 construits entre 20 h et 21 h, 528 201 flux de 39 greffes, base EDI_GREFFE_2025 de SQL-DEV\DEV lue le
19/12/2026) : chaque avis d'EDI_BDF_RCS « à envoyer » (état 2) d'un dossier au SIREN définitif devient un flux (« #NUSIREN# »
remplacé par le SIREN), l'avis passe « envoyé » (3) ; puis les flux de tous les greffes forment UN fichier
`BDF_RCS_<n° sur 10 chiffres>1.txt` (lignes « 01 », « 05 » + greffe + « 04 », avis, « 95 » + nombre, « 99 » + greffes + avis,
entêtes de 350 caractères, Windows-1252), et chaque avis reçoit le n° et la date du fichier ; l'envoi CFT au partenaire FB29 suit.

**Ce que fait la V3** : la même chose, en lisant la base V3 du greffe (v2.EDI_BDF_RCS, rec.DossierRcs) et en écrivant la base
commune (edi.FluxSortant, edi.FichierSortant : `Base/migrations/EDI-001_flux-sortants.sql`) :
- `Serveur/Socle/Echanges/AvisRcsBanqueDeFrance.cs` : extraction et construction, règles de la V2 citées ligne à ligne ;
- `Serveur/Socle/Echanges/FluxSortants.cs` : flux et fichiers sortants communs à tous les échanges (reprise d'un flux en erreur,
  ordre du fichier, numérotation qui continue celle de la V2) ;
- `Serveur/Socle/Echanges/EnvoiAvisRcsBanqueDeFrance.cs` : planifié comme `Serveur/Recopie/ModuleRecopieNuit.cs` (tâche planifiée
  + traitement de fond, `Serveur/Socle/Echanges/ModuleEchanges.cs`) : « extraire » dû à 20:00 heure du greffe, « construire » à
  20:05, rattrapage jusqu'à 06:00 ; une erreur va au journal technique (la V2 envoyait un courriel à l'administrateur de l'EDI).

**Preuve** : `.\tests.ps1 Echanges` (`tests/EchangesCheck/Program.cs`), vert le 19/12/2026. Le code V2 (les deux fichiers sources,
non modifiés, compilés en .NET Framework 4.8 comme en production, sur un socle qui ne remplace que les connexions :
`tests/EchangesCheck/OracleV2/SocleV2.cs`) et la V3 jouent les mêmes avis (2 greffes, accents de Windows-1252, refus et jumeaux,
flux d'un essai en erreur repris) sur des bases jetables : 1 fichier, 6 flux et 9 avis comparés colonne à colonne et octet à
octet, **0 écart** ; le fichier est aussi contrôlé sans la V2 (ligne à ligne). Contre-épreuves : retirer le TrimEnd de la V2, ou
écrire en UTF-8, rend le banc rouge. Aucun envoi : la V3 dépose le fichier, le témoin V2 s'arrête avant l'envoi CFT.

**Mise en service au jour J d'un greffe** (rien ne part tant que ce n'est pas fait) :
- `Echanges:BanqueDeFrance:Greffes` = les codes des greffes dont la base V2 est coupée (« * » : tous) ; tant que la V2 d'un greffe
  envoie, la V3 ne doit pas prendre ses avis (elle les marquerait envoyés et la recopie le dirait à la V2) ;
- `Echanges:DossierSortie` = le dossier où déposer les fichiers (obligatoire dès qu'un greffe est actif : sinon le serveur refuse
  de démarrer, en le disant) ;
- reprendre la numérotation des fichiers une fois, avant le premier soir : `FluxSortants.ReprendreNumerotationAsync` avec le
  plus grand FICSOR_ID_FICSOR de la base EDI de la V2 (13 405 718 dans EDI_GREFFE_2025 le 19/12/2026).

**Depuis (lot 14 du plan-9ec7f16d)** : l'envoi du fichier, son résultat, les avis judiciaires, les correctifs et les MOF / ROF sont faits ; voir
« BODACC et Banque de France, jusqu'à la porte d'envoi » plus bas.

## LRAR électroniques : le circuit de RIG v2 (lot 5 de la passe 2, 19/12/2026)

Relu dans D:\RigApplication\Source et mesuré dans RIG_DEV et EDI_GREFFE_2025 (SQL-DEV\DEV) le 19/12/2026. La V3 en refait les
RETOURS (statut « partiel » des lignes EdiPlieuse et « LRAR électroniques ») ; l'ENVOI reste à faire (passe 3).

- **Ce n'est pas EdiDocaPost.** EdiDocaPostDateImmat.cs (seul fichier du projet) intègre des dates de première immatriculation
  envoyées par DocaPost. Les « LRAR électroniques » de RIG v2 sont les **LRAR Premium du centre d'impression d'Amitel**
  (LRAR_INFOS.LRARI_TYPE = CIPREMIUM_LRAR, LrarInfo.cs:34) : 29 195 lettres dans RIG_DEV, 25 177 depuis 2025.
- **Envoi.** La plieuse importe les éditions du greffe (Outils/DLL/RigPlieuse/MetierRig/Importation.cs, ImportEnveloppe) :
  DEMANDE_EDITION de la file (phase P, délai DELAI_<processus> écoulé en jours ouvrés), regroupées en plis
  (EnveloppeAImprimer.cs, trois façons de regrouper) ; chaque pli devient une IMP_ENVELOPPE de COMMUN_RIG avec les PDF des
  lettres ; la lettre reçoit son numéro LRAR (« EDT » + identifiant de l'édition sur 10 chiffres, « IFD » pour le lot 1) et son
  pli (LRAR_INFOS.LRARI_ID_ENVELOPPE). Le fichier d'annonce des plis à La Poste (AP_*.json dans un zip WS*) est écrit par le
  logiciel de la plieuse ; PlieuseTraitement5EchangeCIP (TraitementEnvoiAnnonce.cs) ne fait que le reprendre, noter l'annonce
  sur l'enveloppe et le déposer pour l'envoi CFT à La Poste.
- **Retours.** La Poste renvoie les statuts des plis dans SUIVI_ENVELOPPE (COMMUN_RIG). EdiPlieuse les passe en flux
  POSTE_STATUTS (CmdPlieuseRetourLaPosteEdiSortant.cs) puis les intègre dans la base du greffe (CmdPlieuseRetourLaPosteEdiEntrant.cs) :
  une ligne LRAR_DEMAT par statut nouveau, la date et le type de réception sur LRAR_INFOS (attente de DELAI_VALIDATION_48_H_LRAR_PREMIUM
  heures sans statut contradictoire), le renvoi d'un pli perdu des surveillances (LrarInfo.RenvoyerPliPerdu), le remboursement
  La Poste. Preuves de dépôt et AR numériques : EDI POSTE_PREUVE_DEPOT (CmdPlieuseRetourLaPostePreuveDepotEtAREntrant.cs).
  **Les 181 298 lignes LRAR_DEMAT depuis 2025 sont ces statuts, pas des envois.**
- **Ce que la V3 fait (chemin A, décidé par le fil chef conv-2846, lot 5 de la passe 2)** : les RETOURS, dans
  `Serveur/Socle/Echanges/LrarRetours.cs` (tâche planifiée « echanges-lrar-retours », une passe par demi-heure et par greffe actif).
  Elle LIT le centre d'impression (Echanges:Lrar:BasePlieuse, connexion en lecture seule : SUIVI_ENVELOPPE, IMP_ENVELOPPE,
  SUIVI_ENVELOPPE_CODE_STATUT) et n'écrit ni dans COMMUN_RIG ni dans la base EDI : ses flux POSTE_STATUTS vont dans
  edi.FluxEntrant (EDI-068, lot 8), qui lui sert aussi de mémoire des statuts vus à la place de SVE_IS_NEW (index EDI-065) ;
  les statuts repris sont ceux enregistrés depuis Echanges:Lrar:Depuis (le jour de la coupure, moins le délai de validation).
  Mêmes règles que la V2 : délai DELAI_VALIDATION_48_H_LRAR_PREMIUM et statut postérieur (PODDSP, AMI* et LIVREO exclus),
  IGNORER_STATUT_LRAR_PREMIUM, filtre CODE_STATUT_CONSERVE_LA_POSTE_RIG, mode SURV par les trois requêtes de LrarInfo.cs:202-255
  (sur v2.*, rec.ActionRegistre et rec.DossierRcs), doublons LRAR_DEMAT, messages d'erreur des flux mot pour mot.
- **Preuve** : `tests/EchangesCheck/Lrar.cs` (section 6 du banc Echanges) joue le code V2 compilé tel quel
  (CmdPlieuseRetourLaPosteEdiEntrant.cs, LrarInfo.cs, LrarDemat.cs, SuiviEnveloppe.cs, RemboursementEnveloppe.cs ; témoin
  tests/EchangesCheck/OracleV2/OracleLrar.proj) et la V3 sur les mêmes bases jetables : 0 écart sur chaque flux, chaque
  LRAR_INFOS et chaque LRAR_DEMAT, en passage principal et en quatre passages de paramètres ; chaque branche et chaque cas limite
  du cadrage a son cas. Le JEU EST FABRIQUÉ depuis le code V2 : la COMMUN_RIG de SQL-DEV\DEV n'a pas ces tables et
  EDI_GREFFE_2025 n'est pas lisible par le banc. Le TRI V2 (CmdPlieuseRetourLaPosteEdiSortant.cs) n'est pas joué -- il écrit
  SVE_IS_NEW dans COMMUN_RIG et transmet aux sites GAGI : celui de la V3 est comparé à une liste écrite depuis son code.
- **Écarts nommés** : remboursement La Poste (AMIREC_LR_PLI_A_REMBOURSER : la V2 écrit REMBOURSEMENT_ENVELOPPE dans COMMUN_RIG,
  la V3 le compte au bilan) ; renvoi automatique d'un pli perdu de surveillance (FT 926, jamais produit dans RIG_DEV : la V3
  l'écrit au journal pour un renvoi à la main) ; gardes d'environnement « Greffe GAGI / prod, interdit ici » (la V3 ne traite
  que les greffes nommés) ; le XML du flux n'est pas écrit (jamais relu) ; le tri V2 s'arrête au premier statut écarté d'une
  enveloppe et reprend au passage suivant, la V3 traite tout en un passage (même résultat).
- **Reste (passe 3)** : l'ENVOI vers la plieuse (il faut les PDF des éditions, lots 1 à 4 de la passe 2, et un lien V3 →
  centre d'impression) ; les preuves de dépôt et AR numériques (POSTE_PREUVE_DEPOT, CmdPlieuseRetourLaPostePreuveDepotEtAREntrant.cs).
  **Au jour J** : retirer le greffe des greffes actifs de POSTE_STATUTS côté V2 avant de l'ajouter à Echanges:Lrar:Greffes.
- **Passe 4, lot 3 (21/12/2026, plan-e7d4ca9f) — ce qui lit encore COMMUN_RIG, et pourquoi REC-016 n'est pas répété** :
  - les PARAMÈTRES (DELAI_VALIDATION_48_H_LRAR_PREMIUM, IGNORER_STATUT_LRAR_PREMIUM, CODE_STATUT_CONSERVE_LA_POSTE_RIG) se lisent
    déjà dans commun.RIG_PARAMETRE de la base V3 (`Serveur/Socle/Echanges/LrarRetours.cs`, ParametreAsync et CodesConservesAsync) :
    aucun changement à faire là ;
  - ce que `LrarRetours.cs` lit encore dans COMMUN_RIG n'est pas un paramètre : ce sont les STATUTS que La Poste renvoie au centre
    d'impression d'Amitel (SUIVI_ENVELOPPE, IMP_ENVELOPPE, SUIVI_ENVELOPPE_CODE_STATUT, par Echanges:Lrar:BasePlieuse). Aucune
    base V3 ne les reçoit : une reprise ne les remplace pas, il faut que le centre d'impression écrive ailleurs (décision à prendre,
    hors de ce lot). Les autres lectures de COMMUN_RIG du serveur sont des reprises ponctuelles (`Serveur/Socle/Greffes/
    RepriseCatalogue.cs`, `Serveur/Recopie/RepriseCommune.cs`) et l'acheminement des messages batch (`MessagesBatchV2.cs`, lot 2) ;
  - REC-016 non répété : `sqlcmd -S "SQL-DEV\DEV" -E -d COMMUN_RIG -K ReadOnly` est refusé au terminal des agents (« base
    commun_rig refusé : elle n'est pas déclarée non-prod »). Il faut que l'utilisateur déclare COMMUN_RIG de SQL-DEV\DEV hors
    production pour en faire une copie. Aucune donnée n'a été fabriquée. Mesures plus anciennes : cette base n'a ni
    SUIVI_ENVELOPPE ni ETAT_SERVICE (19/12 et 21/11/2026) ; la présence de RIG_PARAMETRE n'y a jamais été mesurée.

### Recommandés électroniques, lot 3 du plan-30d57fd7 (23/12/2026)

Référence RIG v2 : commit `ae2c2f5fe`, pris dans l'historique git (les fichiers du poste sont arrêtés au 31/08/2026). Le statut des lignes reste
« partiel » pour le seul envoi réel : voir « Ce qui reste ».

**Fait et prouvé**
- **Vrais plis** (`tests/EchangesCheck/LrarReel.cs`, `EchangesCheck.exe --lrar-reel [graine]`, code 0). Tirage au hasard parmi les 29 075 lettres mises sous pli de
  RIG_DEV, `ORDER BY HASHBYTES('SHA2_256', CONCAT(@graine, LRARI_NUM_LRAR))` : 60 lettres, plus 10 de divergence (69 distinctes).
  - Code de RIG v2 compilé, mêmes lettres : 562 lignes LRAR_INFOS et LRAR_DEMAT, 553 flux, **0 écart**.
  - Ce que RIG v2 a écrit en production : **57 identiques sur 69**. 11 datées autrement : règle changée par RIG v2 le 02/04/2026 (b15f67ba9), après ces données ;
    1 statut doublé que RIG v2 n'écrit plus. Classement en GED (50) et en divergence (9) compris.
  - Le centre d'impression est reconstruit depuis LRAR_DEMAT et LRAR_INFOS ; le PDF des accusés antérieurs au 16/02/2026 est fictif.
- **Fichiers de La Poste** : 18 vrais ZIP d'EDI_GREFFE_2025, 627 pièces (211 du greffe 3801), référence, JSON et PDF identiques.
- **Suivi du centre** (PLIEUSE_SUIVI) : 123 éditions et 20 lignes du lot 1, 0 écart avec `ExtraireRigRig` de RIG v2.
- **Greffes GAGI** (`tests/EchangesCheck/LrarGagi.cs`, `--gagi`, code 0) : 25 vrais ZIP PLIEUSE et leurs accusés, 8 fichiers PLIEUSE_SUIVI, 8 POSTE_STATUTS, 15
  POSTE_PREUVE_DEPOT, mêmes octets. La création des plis au centre suit le code de RIG v2 mais n'y est pas comparée (centre de production inaccessible).
- **Règles rattrapées sur RIG v2** : AARCFM tardif ignoré, date saisie par un agent conservée, trois renvois au plus puis alerte, poids, prix et feuilles du pli,
  mode de la lettre posé dès le suivi, enveloppe GAGI refaite.
- **Lettres datées autrement qu'en production** : toujours une règle que RIG v2 a changée depuis. 23/03/2026 (`fadf3e1ef`, attendre 48 h sans statut suivant) et 02/04/2026
  (`b15f67ba9`, l'accusé). Le contrôle exige zéro lettre inexpliquée ; vrai sur trois tirages (`lot3`, `autre-tirage`, `chef-3115`).
- **Quelles lettres partent** : `CourrierLrar.PreparerAsync` prend toute lettre fusionnée d'une file « AMI… », quels que soient son modèle, son processus et sa file. 19 des
  22 modèles envoyés depuis 2025 sont repris, soit **25 141 lettres sur 25 243 (99,6 %)**. Requête (RIG_DEV) : `SELECT DMNED_CODE_MAQUETTE, COUNT(*) FROM DEMANDE_EDITION WHERE
  DMNED_DATE_CREATION >= '20250101' AND DMNED_MODE_ENVOI = 64 AND DMNED_LOT LIKE 'AMI%' AND DMNED_IMPRESSION = 1 AND DMNED_TYPE_GENERATION = 'FUSION_RIG' GROUP BY DMNED_CODE_MAQUETTE`.
- **32 vraies lettres tirées au hasard, avec toutes leurs pièces** (24/12/2026, `tests/EchangesCheck/LrarLettres.cs`, `--lrar-circuit lettres`, tirage `refus-chef-1`, code 0) : quatre
  de chacun des huit premiers modèles, `ORDER BY HASHBYTES('SHA2_256', CONCAT('refus-chef-1', DMNED_ID_DMNED))`, passées ensemble. Numéro, pièces, ordre, adresse, mode, référence, feuille de garde
  comparés à l'importeur de RIG v2 compilé et à la production : **32 sur 32 sans écart**, et les 105 autres plis des mêmes demandes aussi ; pages de production 279 sur 279.
- **Leur texte, mot à mot** (`EditionsCheck --tirage=<modèles> --par-modele=8 --plieuse`, code 0) : **44 lettres sur 44 identiques**, neuf modèles. Tirées parmi celles dont RIG_DEV garde encore le document :
  la plupart des vraies lettres Premium n'y ont plus le leur (archivé hors de RIG_DEV). LOT2_JC_NOTIFCC_DR, 3801_NOT_DEB_ACC, G38DBEINJFNOTIF et LOT2_JCRPGELSOM n'en ont qu'une chacun.
- **Défauts que ces tirages ont trouvés, corrigés** :
  - la convocation du créancier (LOT2_CCREAN_CONV_CRE, 4 296 lettres) sortait sans les montants déclaré et contesté ;
  - deux ordonnances validées le même jour pour la même personne partaient dans une seule enveloppe. Le numéro se pose maintenant avant la mise sous pli, un par demande et par
    destinataire (`CourrierLrar.NumeroterAsync`, `OPE_TABLOT2.cs:718-760`). En production, 181 ordonnances du 10/02/2026 au même destinataire ont fait 181 plis ;
  - la référence du pli prend les initiales de la fiche de l'agent (« PBO »), plus celles qu'on calculait (« PB ») ;
  - une lettre simple dans la même demande (54 demandes depuis 2025) retenait le recommandé voisin.
- **Imprimé « JLRAR »** : il n'est plus créé quand la lettre part dans une file « AMI… » (`EditionsEvenementV2.ImprimeInutile`), comme RIG v2 (`OPE_TABLOT2.cs:422`,
  `DemandeEdition.cs:1875-1884,2979`). RIG_DEV depuis 2024 : 23 060 imprimés, aucun dans une file « AMI… ».
- **Circuit complet depuis l'écran** (24/12/2026, `tests/EchangesCheck/LrarCircuit.cs`, mode d'emploi en tête) : ordonnance 2026JC00697 signée dans « Ordonnances à signer »,
  2 plis de 3 et 2 pièces sans aucune retouche, statuts, preuves et accusés rangés dans l'affaire, avis de réception ouvert et lu dans le dossier. Tout renvoyé une seconde fois : aucun doublon.

**Ce qui reste**
1. L'envoi réel au centre : `EnvoiLrar` n'accepte que la base jetable du poste, par construction.

Trois modèles rares (102 lettres depuis 2025, 0,4 %) : 3801_PRMA_PRORO_DEB, 3801_PRMA_OUV_AVD, 3801_PRCON_PRORO_DEB, faits par le lot 5 du même plan. L'envoi ne choisit pas ses modèles dans une liste
à lui : il lit celle du moteur d'éditions, elles partiront dès que ce lot sera réuni. D'ici là leur lettre reste en attente et le journal du serveur nomme le modèle.

**Réglages** (tous vides, donc éteints, par défaut) : `Echanges:Lrar:Greffes`, `:BasePlieuse`, `:Depuis`, `:DossierPreuves` ; `Echanges:LrarEnvoi:Greffe`, `:BaseTest` ;
`Echanges:Gagi:Greffes`, `:DossierReception`, `:DossierSortie`. Les chaînes de connexion se posent hors du dépôt.

**À demander au greffe** : la date de bascule ; ses valeurs dans RIG_PARAMETRE (MISE_SOUS_PLI2, MODE_ENVOI_LRAR_ACTIF, CI_PREMIUM_DESACTIVATION, IGNORER_STATUT_LRAR_PREMIUM) ;
ses délais DELAI_*. **À demander au centre d'impression** : un compte en lecture seule sur COMMUN_RIG (IMP_ENVELOPPE, IMP_FICHIER, SUIVI_ENVELOPPE,
SUIVI_ENVELOPPE_CODE_STATUT, REMBOURSEMENT_ENVELOPPE) ; les valeurs communes DELAI_VALIDATION_48_H_LRAR_PREMIUM, CODE_STATUT_CONSERVE_LA_POSTE_RIG et
TYPE_ATTESTATION_PLIEUSE ; une copie des ZIP de La Poste dans un dossier lisible ; pour l'envoi réel, la façon dont il veut recevoir les plis de la V3. Au jour J, retirer
le greffe de POSTE_STATUTS, POSTE_PREUVE_DEPOT et PLIEUSE_SUIVI côté RIG v2.

## Dépôts dématérialisés : refait par le lot 8 de la passe 2 (19/12/2026)

**Ce qui arrive vraiment** (SQL-DEV\DEV, lu le 19/12/2026) : les 23 804 lignes DEMAT_DCA de RIG_DEV depuis 2025 sont toutes d'origine
**INPI_DCA** (guichet unique de l'INPI) ; l'ancien chemin Infogreffe (EdiDematDCA, EDI « DEMAT_DCA ») et les demandes de saisie
(EdiDemandeSaisieDCA) n'ont plus reçu aucun fichier en 2025. Le code V2 de ce chemin est dans EdiFluxGenerique (InpiDca\EdiInpiDca.cs,
Dca\FluxGeneriqueDca.cs).

**Ce que fait la V2** : l'automate lit l'API de l'INPI, télécharge le dépôt et ses pièces dans un zip `<greffe>_DCA_<id>.zip` et
**acquitte** le dépôt auprès de l'INPI ; le zip devient un flux et ses pièces (référence « IdRequest=…;NumLiasse=…;Siren=… ») ;
l'intégration crée dans la base du greffe une affaire « DCA Demat » (montant INPI du panier), une demande DCADEMAT qualifiée (nom
« <dossier> <id> <liasse> (<clôture>) », arrivée EDI, agent AMISERVICE), une ligne DEMAT_DCA (XML fonctionnel et de paiement) et
dépose les pièces (bilan, déclaration de confidentialité, compte de résultat, rapport du commissaire et document de synthèse
assemblés selon le niveau de confidentialité, puis chaque PDF reçu). Le contrôle des pièces (EDI DEMAT_PJ_CONTROLE) intègre de
même les réponses JSON de l'océriseur dans DEMAT_PJ_CONTROLE.

**Ce que fait la V3**, depuis sa base (flux entrants dans la base commune, `Base/migrations/EDI-068_flux-entrants.sql`, écritures
communes `Serveur/Socle/Echanges/FluxEntrants.cs`) :
- `Serveur/Socle/Echanges/DematComptesAnnuels.cs` : réception du zip (un flux et ses pièces) et intégration (affaire, demande par
  l'écrivain commun des demandes, DEMAT_DCA, pièces assemblées avec PDFsharp), refus de la V2 compris (doublon du numéro national,
  mise à jour sur une demande validée annulée) ;
- `Serveur/Socle/Echanges/DematControlePieces.cs` : réception et intégration des réponses du contrôle des pièces (taux d'exactitude
  et « Non numérique » de la V2 compris) ;
- `Serveur/Socle/Echanges/DematReception.cs` : planifié comme l'envoi des avis RCS ; à chaque passage, « recevoir » si le dossier
  de réception a un fichier du greffe, puis « intégrer » ; un fichier traité va dans « Traités », un refusé dans « Rejetés ».
La V3 **ne va pas chercher** les dépôts chez l'INPI et ne lui **acquitte** rien : aucun envoi.

**Preuve** : `.\tests.ps1 Echanges` (section `tests/EchangesCheck/Demat.cs`), vert le 19/12/2026. 14 dépôts réels du greffe 3801 de
la copie de dev, ceux dont la base EDI de la V2 garde le flux (`tests/EchangesCheck/Demat/recus-3801.json` : état, référence et
pièces reçues lus dans EDI_GREFFE_2025) ; le zip est refabriqué depuis ce que RIG v2 a gardé (le XML technique DMTDCA_XMLT, les noms
et types des pièces ; le contenu des PDF est fabriqué, les vrais sont archivés). La V3 les reçoit et les intègre par son
planificateur sur des bases jetables ; comparés à RIG v2 : le flux (état, référence), l'affaire, la demande et 20 colonnes de
DEMAT_DCA dont les 6 noms de pièces et les deux XML, et les pièces déposées : **0 écart**, niveaux de confidentialité 0, 1 et 2.
Ce que la copie montre changé APRÈS l'intégration est dit et comparé autrement : la demande validée par un agent (comparée à
l'état que le code V2 pose : qualifiée, close) ; le nom de la demande de 8 dépôts (code V2 d'avant la fiche 17488 de septembre 2025,
ou inscrit PM absent de la copie réduite) ; le montant INPI de 3 affaires (41,89 / 43,19 / 43,48 dans la copie, 39,18 / 39,18 / 39,32
au panier reçu, que l'intégration V2 écrit). Contrôle des pièces : 26 réponses réelles, 0 écart (16 avec la référence du flux lue dans
EDI_GREFFE_2024). Contre-épreuve : écrire « NaN » au lieu de « Non numérique » rend le banc rouge.

**Mise en service au jour J d'un greffe** (rien n'est pris tant que ce n'est pas fait) :
- `Echanges:Demat:Greffes` = les greffes dont la base V2 est coupée (« * » : tous ; vide par défaut) ;
- `Echanges:Demat:DossierReception` = le dossier où déposer les fichiers reçus : `INPI_DCA\<greffe>_DCA_<id>.zip`,
  `DEMAT_PJ_CONTROLE\<greffe>_….json` ; `Echanges:Demat:DossierPieces` = le dossier des pièces des dépôts (`<greffe>\<id sur 10
  chiffres>`, le partage INTEGRATION_BILANS_DEMAT$ de la V2) ; obligatoires dès qu'un greffe est actif (sinon le serveur refuse de
  démarrer, en le disant).

**Reste à faire** : la récupération sur l'API de l'INPI et l'acquittement (aujourd'hui, un zip doit être déposé) ; les
régularisations INPI_DCA_MAJ (118 579 fichiers en 2025 ; la V3 les met en erreur nommée, ou les annule sur une demande validée
comme la V2) ; le dépôt asynchrone des pièces des greffes délocalisés (INPI_PJ_DEPOT) ; l'analyse IA lancée à l'intégration (la V3
a sa propre analyse, `Serveur/Socle/AnalyseDepots`) ; la désignation « née … » d'une personne physique ; les actes dématérialisés
(DAS, AJMJ) ; **les notifications entre greffes** (EdiNotification : NOTIFICATIONS_RCS 36 262 flux reçus et 35 796 envoyés en 2025,
JUD, réponses) : un échange dans les deux sens avec les autres greffes, non traité par ce lot.

## Annonces BODACC (passe 3, lot 5, 20/12/2026)

**De la saisie au dépôt local.** Les trois écritures du registre dans `Serveur/Socle/EcransGeneres/BodaccV2.cs` créent une annonce et son détail sans XML.
Pour les procédures collectives, `Serveur/Socle/EcransGeneres/DepotsPcV2.cs` écrit le jugement de la saisie. Celui-ci ne contient ni le dossier ni le bordereau.
`Serveur/Socle/Echanges/BodaccBordereau.cs` assemble les créations, rectificatifs et annulations à échéance et contrôle chaque avis avec le schéma DILA avant de numéroter.
Il crée la demande et le bordereau par type de parution dans la même transaction. Le registre conserve les fragments concaténés du VB6
(`modFctBodaccXML.bas`, lignes 1548 à 1720). Le judiciaire conserve une seule liste, comme `PROC_ENV_BOD` (`OPE_A_ENVOYER.cs`, lignes 109 à 152 et 382 à 420).
`Serveur/Socle/Echanges/BodaccAnnonces.cs` construit un ZIP par famille. `Echanges:Bodacc:Greffes` est vide par défaut.
Le dossier local se règle par `Echanges:DossierSortie`, les schémas par `Echanges:Bodacc:Schemas`.

**Comparaisons.** `tests/EchangesCheck/Bodacc.cs` rejoue les écritures V3 avec les données de quatre cas réels. Seul le nouvel identifiant client
remplace celui de la référence. Le contrôle porte sur l'avis isolé dans chaque bordereau V2 et un nouveau bordereau d'un avis par type,
sans prétendre reproduire le regroupement historique. Le témoin `tests/EchangesCheck/OracleV2/OracleBodacc.proj` exécute l'extraction et la construction V2,
sans transport. Les dates d'exécution sont neutralisées dans la comparaison des enveloppes et des flux.
Le 20/12/2026, avec `RIGV3_BODACC_REFERENCE=RIG_DEV` en lecture seule, les quatre saisies (RCI – ANU, RCM – B, DPC – C et PCL – A_PCL)
donnent chacune un avis conforme au témoin, un bordereau numéroté et un ZIP local à un avis valide selon le XSD.
Aucun écart sur les quatre enveloppes et flux. Au second passage, toujours quatre bordereaux et quatre fichiers.
Une cinquième saisie DPC entièrement nouvelle vérifie le parcours sans aucune annonce de référence.
Sur les avis déjà préparés, quatre fichiers et 25 flux comparés sans écart. Sans la variable de référence, les quatre comparaisons réelles ne sont pas jouées.

- **États.** La V2 clôt dès l'extraction. La V3 garde le bordereau à 2 après dépôt local, l'avis XML du registre à 1 et celui du judiciaire à 2.
  Seule la confirmation positive du fichier exact passe le bordereau à 3. Le test simule ce retour et contrôle le numéro de flux.
- **Historique.** Les 2 277 annonces de l'archive à 1 sur un bordereau à 3 restent intactes. L'extraction exige un bordereau à 2 sans numéro de transmission.
- **Défaut PCL de la V2.** Le bordereau réel de 57 avis dans RIG_DEV contient des fragments. Le format complet de `PROC_ENV_BOD` contient déjà
  `listeAvis`. En ajoutant une seconde liste, `BodaccPcl.AddAnnonce` ignore les avis et clôt le bordereau avec un fichier vide.
  La V3 accepte les fragments et la liste complète. Une liste vide ou un avis incomplet ne produit aucun ZIP et reste sans confirmation.
- **Adresses (lot 13).** Le registre suit `modFctBodaccXML.bas` : type de voie développé et nom de voie avec majuscule initiale
  (« Route », « Des … »). Corrigé au lot 28 : le nom de voie du registre part tel que saisi, seule sa première lettre passe en majuscule. Le judiciaire suit `GenerationXml.GenererAdresse` : libellé du type en minuscules, nom de voie sans majuscule
  au premier mot (« rue », « de la … »). Ramener le type RCS au libellé brut et forcer la majuscule du nom PCL redonne les 6 écarts
  du dernier essai du lot 5 (typeVoie DPC et RCI, nomVoie PCL, code 1). Le code intégré n'en a plus.
- **Limites.** Voir « BODACC et Banque de France, jusqu'à la porte d'envoi » plus bas.
- **Erreurs de schéma.** Le texte d'une erreur de validation est celui du runtime : .NET Framework en français dans la V2, .NET 10 en
  anglais dans la V3 (même ligne, même état du flux). Aucune annonce de la copie retenue n'en a.
- **Une fois par soirée.** Une annonce refusée (type d'annonce vide : 6 des 26) reste « à envoyer » et revient le soir suivant, comme
  dans la V2 ; le planificateur ne la reprend pas toutes les 30 minutes.

## BODACC et Banque de France, jusqu'à la porte d'envoi (lot 14 du plan-9ec7f16d, 24/12/2026)

**Preuves**, contre le code de RIG v2 compilé tel quel (`tests/EchangesCheck/OracleV2`), sur des lignes tirées au sort (tirage rejouable : ordre MD5 de l'identifiant) :

| Quoi | Cas réels | Résultat | Banc |
|---|---|---|---|
| Annonces BODACC (4 familles) | 450 annonces et 60 bordereaux | identiques, fichiers compris ; 481 acceptés, 29 refusés des deux côtés ; joué deux fois de suite | `EchangesCheck --tirage` |
| Retours de la DILA | 340 annonces, 22 colonnes | identiques ; 313 sur 313 retrouvent leur vraie parution | `EchangesCheck --retours` |
| Polynésie | 8 vrais retours, 4 vrais envois du 02/02/2026 | identiques à l'octet | `EchangesCheck --retours` |
| Avis RCS | 328 avis | octets et états identiques ; l'ordre des avis dans le fichier est libre dans la V2 | `EchangesCheck --bdf` |
| Avis judiciaires | 34 avis, dont 5 vrais envois | identiques à l'octet | `EchangesCheck --bdf` |
| Mentions et radiations d'office, contenu | 126 formalités, dont 4 vrais fichiers | identiques champ par champ | `EchangesCheck --bdf` |
| Mentions et radiations d'office, inscription par le robot de 16 h | 20 formalités depuis 2025 | 20 demandes sur 20 sans écart | `RigV3.Repetition rejouer-formalite --serveur automatique` |
| Correctifs | 28 avis | identiques | `EchangesCheck --bdf` |
| Transport | doublure locale | dépôt, reprise à trois instants de coupure, quatre serveurs ensemble, accusé positif, négatif, inconnu | `EchangesCheck --transport` |

La base de référence se nomme par `RIGV3_BODACC_REFERENCE=RIG_DEV` (lecture seule) ; les vrais envois, par `RIGV3_BDF_REELS` (fichier hors Git : il porte des noms).

**Ce que les 20 mentions d'office n'ont pas pu comparer.** L'état d'envoi à l'INPI : RIG v2 ne l'écrit que depuis le 21/10/2025, et sur une mention sa règle a changé le
04/02/2026 (la V3 suit la règle actuelle). Huit dossiers ont vécu depuis : leur fiche n'est pas comparée. Une mention a été corrigée par un agent le lendemain : son texte est
comparé à celui que le robot de RIG v2 avait lu.

**Schéma illisible.** Une coupure de `\\ged2` faisait refuser toutes les annonces du soir, comme dans RIG v2. La V3 écrit maintenant une seule erreur par famille au journal,
ne refuse rien, et reprend au passage suivant. Un retour reçu attend de même au lieu d'être rangé parmi les rejetés.

**Ce que la V3 ne rédigeait pas** (1 035 annonces) : fait au lot 28, section suivante.

**À ne jamais envoyer** : les 163 301 annonces « à envoyer à Infogreffe » (`EdiInfogBodacc`, plus haut), et les annonces encore à 1 sur un bordereau déjà parti (3) : la V3 ne prend
que les bordereaux à 2 jamais transmis.

**Réglages du greffe** (tout est éteint tant qu'ils sont vides ; aucun mot de passe : les droits sont ceux du compte Windows du service sur les dossiers) :

| Réglage | À remplir |
|---|---|
| `Echanges:DossierSortie` | le dossier où la V3 pose les fichiers construits |
| `Echanges:Bodacc:Greffes`, `Echanges:BanqueDeFrance:Greffes`, `Echanges:MentionsOffice:Greffes`, `Echanges:BanqueDeFrance:Correctifs:Greffes` | les greffes dont RIG v2 est coupé |
| `Echanges:Bodacc:Schemas`, `Echanges:Bodacc:SchemasPolynesie` | les schémas, si ce n'est pas `\\ged2\Schema_RIG_XSD$` |
| `Echanges:Bodacc:Retours:DossierReception` | le dossier où arrivent les retours (un sous-dossier `BODACC_RETOUR`, un `BOPF_RETOUR`) |
| `Echanges:Transport:Actif` | `1` pour allumer l'envoi |
| `Echanges:Transport:Depots:<échange>` | le dossier que CFT surveille pour ce partenaire (`BDF_RCS`, `BDF_JUD`, `BODACC_A`…) |
| `Echanges:Transport:DossierAccuses` | le dossier où la procédure CFT écrit ses accusés |
| `Echanges:Transport:MiseEnService` | le premier jour (aaaa-mm-jj) : aucun fichier construit avant ne part |
| `Echanges:Transport:Essais`, `Echanges:Transport:DelaiAccuseHeures` | facultatifs : 1 essai, 24 heures |

**Avant le premier soir** : reprendre la numérotation des fichiers de RIG v2 (`FluxSortants.ReprendreNumerotationAsync`, voir la section 3).

## Avis BODACC rédigés par la V3 (lot 28 du plan-9ec7f16d, 24/12/2026)

La V3 refusait 1 035 annonces depuis 2025 : elles restaient « à envoyer ». Elle les rédige toutes. Règles : `modFctBodaccXML.bas` (registre), `GenerationXml.cs` et `LignePersonne.cs` (judiciaire).

**La preuve part des données, pas de l'avis de RIG v2.** Les annonces envoyées depuis 2025 (RIG_DEV, lecture seule) sont copiées sans leur avis, remises « à envoyer », préparées par le vrai
traitement du soir (schéma de la DILA compris), puis comparées à l'avis que RIG v2 a gardé (`BDCCR_FLUX_XML` ; en judiciaire `BRDRC_DONNEES_XML`). Tirage rejouable : ordre MD5 de l'identifiant.
Commande : `EchangesCheck --redaction` (toutes, 30 min) ou `--redaction 25` (par famille), avec `RIGV3_BODACC_REFERENCE=RIG_DEV`.

| Annonces envoyées depuis 2025 | Nombre | Refusées avant | Refusées | Identiques | Tirage |
|---|---:|---:|---:|---:|---:|
| Ventes et modifications qui citent un vendeur, un précédent exploitant ou un second acquéreur | 479 | 479 | 0 | 473 | 25 sur 25 |
| Procédures d'un débiteur autre qu'une société immatriculée | 449 | 449 | 0 | 446 | 24 sur 25 |
| Rectificatifs et annulations | 107 | 107 | 0 | 105 | 25 sur 25 |
| Rapports sur l'impôt sur les bénéfices (« CBC », nouveau dans RIG v2 le 13/11/2026) | 7 | 7 | 0 | 7 | 7 sur 7 |
| Autres procédures | 2 399 | 0 | 0 | 2 377 | 24 sur 25 |
| Autres annonces du registre | 52 583 | 0 | 0 | 52 084 | 25 sur 25 |
| **Total** | **56 024** | **1 042** | **0** | **55 492** (99,05 %) | |

Hors du compte : un jugement supprimé depuis, dont l'annonce n'a plus d'évènement. 141 annonces écrites par la base de dev sous son greffe d'essai 9995 sont comparées sans l'en-tête du greffe.

**Les 11 écarts des trois familles, un par un** (la donnée de RIG_DEV est celle d'aujourd'hui, l'avis celui du jour de l'envoi) :

| Annonces | Écart | Cause |
|---|---|---|
| 693718, 690194, 731981, 724721, 728953 | accent de la commune « Autrans-Méaudre-en-Vercors » | la liste COMMUNE a changé le 18/09/2026 : la ligne accentuée est périmée, sa remplaçante n'a pas l'accent |
| 716504 | mêmes dirigeants, autre ordre | la requête de RIG v2 n'a pas d'ordre ; la V3 prend celui de la saisie |
| 698117 | une lettre dans le nom du mandataire | la donnée d'aujourd'hui n'a plus la faute de frappe de l'avis envoyé |
| 711108 | SIREN | dossier modifié le 30/09/2025, annonce du 03/07/2025 |
| 739865, 733455 | « non inscrit » dans RIG v2, RCS d'un autre greffe dans la V3 | fiches du non-inscrit modifiées les 24/03/2026 et 23/03/2026, annonces des 17/02/2026 et 23/12/2025 |
| 705530 | activité absente dans RIG v2 | fiche modifiée le 28/05/2025, annonce du 21/05/2025 |

**Les 521 autres écarts** (annonces que la V3 rédigeait déjà), classés par balise et non expliqués un par un : commune ou code postal (190, surtout l'accent ci-dessus) ; mêmes dirigeants dans un
autre ordre (184) ; voie ou complément d'adresse (113) ; micro-entrepreneur (18) ; divers (16). Les annonces du judiciaire regardées ont toutes une formalité postérieure à l'annonce : la donnée a
changé depuis. Aucun de ces écarts n'est une règle manquante connue : la même règle donne des milliers d'avis identiques.

**Ce que la V3 fait de plus qu'avant :**
- le greffe où un non-inscrit est immatriculé est repris (`NINSC_CODE_GREFFE`, migration `RCS-128`, `rcs.Dossier.CodeGreffe`). **Une base déjà importée le garde vide jusqu'à son prochain import** :
  ces débiteurs seraient publiés « non inscrits » ;
- une annonce rejetée par la DILA puis renvoyée par l'agent repart, une seule fois, dans un autre bordereau (`EDI-128`), quand l'envoi précédent est confirmé ;
- un rectificatif attend la parution de l'annonce qu'il corrige ; un artisan sans SIREN, un débiteur sans établissement sont refusés, comme dans RIG v2, et nommés au journal.

**Avant d'allumer** : la V3 prend désormais les annonces à l'état 8, comme RIG v2. RIG_DEV en a 35 jamais envoyées, dont des anciennes : à trier par le greffe avant le premier soir.

## Formalités reçues du guichet unique (lot 6 de la passe 3, 20/12/2026)

Les 37 358 liasses relevées depuis 2025 donnent le volume de référence. Deux formalités de personne morale sont rejouées à partir de leurs XML dans RIG_DEV. La création (`C`, `B1_C`) et la modification d'entreprise (`M`, `MB1`) arrivent sous `INPI_FORMA`, statut `VALIDATION_PENDING`. Elles créent chacune une demande. La modification retrouve le dossier actif par SIREN. La régularisation (`INPI_FORMA_MAJ`, `AMENDED`) retrouve la demande par identifiant INPI. Seul un exemple fabriqué de régularisation est testé.

En V2, `InpiFormaEdiEntrant.TraiterFichier` sélectionne les demandes et appelle `EdiInpiFormalite` (contrôles et découpage). `LiasseCfeEdiV2.IntegrerRigInpiForma` crée ou rapproche la demande et `FluxGenerique.DeposerPiecesInpi` classe les pièces. L'émission CFE de `Serveur/Socle/EcransGeneres/PassageCfeV2.cs` et la réception historique d'EdiLiasseCfe sont distinctes.

En V3, la réception est inactive par défaut. Activer le greffe dans `Echanges:Demat:Greffes` et `Echanges:InpiFormalites:Greffes` après arrêt de sa réception V2. Dans `Echanges:Demat:DossierReception`, déposer `INPI_FORMA/<greffe>_<id>.zip` ou `INPI_FORMA_MAJ/<greffe>_MAJ_<id>.zip`. Les ZIP contiennent `formalite_inpi.xml`, `formality.xml`, `liasse_norme_fonctionnelle.xml`, `pieces_jointes.xml` et les PDF annoncés, dont la synthèse PJ_99 et le reçu PJ_95. `Serveur/Socle/Echanges/DematReception.cs` range les fichiers et journalise les refus. « Traités » indique une extraction réussie. L'état de l'intégration et son motif se lisent dans `edi.FluxEntrant`. En cas d'erreur, représenter le ZIP corrigé sous le même nom. Les PDF sont sous `Echanges:Demat:DossierPieces/<greffe>/INPI_FORMA/<identifiant de liasse sur 10 chiffres>`.

**Preuve partielle.** `tests/EchangesCheck/OracleV2/ReceptionFormalites.cs` compile les blocs originaux de vérification des références, des pièces obligatoires, du nom et du doublon de fichier, du découpage des PDF, du nom et de l'état de la demande. Les services distants ne sont pas chargés. `tests/EchangesCheck/InpiFormalites.cs` rejoue les mêmes ZIP et lit les résultats de « Demandes » et « Documents dématérialisés » sur la base V3. Les contrôles portent aussi sur le rejet d'un numéro national déjà pris, d'une pièce manquante et d'une mauvaise destination, puis sur la reprise après erreur et après interruption entre les deux bases. La V3 vérifie le destinataire du XML en plus du préfixe du fichier utilisé en V2.

Le 20/12/2026, `EchangesCheck --formalites` avec `RIGV3_FORMALITES_REFERENCE=RIG_DEV` en lecture seule a réussi ses 29 contrôles. Les deux cas concordent sur le traitement, le nom de la demande, le montant, le numéro national, l'émetteur et la liaison. La création retrouve 15 pièces sur 15 et la modification 12 sur 12, sans écart sur les identifiants, rangs et types. L'état initial est comparé au code de création V2. Le test lit les données des écrans et vérifie sur disque les octets de deux PDF fictifs. Il ne teste pas leur ouverture dans une fenêtre.

**Limites.** Dans `RIG_DEV`, les 37 358 liasses d'origine `INPI_FORMA` créées depuis le 01/01/2025 ont leurs deux XML. Sur les 380 879 pièces hors ajouts manuels (`DMCOPJ_INDICE <> -1`), aucune ne renseigne `DMCOPJ_GUID_GED_RIG`. Les deux seuls liens GED concernent des ajouts manuels sans identifiant INPI. Pour les deux essais, la demande technique et le catalogue sont reconstitués, les PDF fabriqués. La V2 autorise plusieurs régularisations de même nom. La V3 écarte en plus la copie à l'octet près d'un ZIP déjà pris en charge. Le code V2 d'intégration SQL complet et le schéma validateur XSD ne sont pas joués. Restent à prouver les personnes physiques, transferts et transformations, les radiations, les migrations et reversements, les autres régularisations, le complément des bénéficiaires effectifs, le contrôle et le dépôt asynchrone des pièces. Aucun appel au guichet, acquittement ni réponse.

## Échanges avec l'INPI et entre greffes (lot 15 du plan-9ec7f16d, 24/12/2026)

Cette section remplace les « Reste à faire » des trois sections ci-dessous et ci-dessus sur l'INPI et les dépôts dématérialisés.

**Ce que la V3 fait, et la preuve.** Les cas sont tirés au sort dans RIG_DEV (greffe 3801), en lecture seule, par `ORDER BY HASHBYTES('MD5', 'lot15' + numéro)` : la même requête rend les mêmes
cas. Les commandes sont celles de `tests/EchangesCheck/Program.cs`, avec `RIGV3_FORMALITES_REFERENCE=RIG_DEV`.

| Échange | Depuis 2025 dans RIG_DEV | Identiques à RIG v2 | Commande |
|---|---|---|---|
| Formalités reçues, les 43 types | 37 358 liasses | 332 sur 332 (10 par type, tous s'il y en a moins) | `--liasses 10` |
| Actes déposés (INPI_DAS) | 2 240 actes | 19 sur 20 (16035 : numéro changé depuis, voir plus bas) | `--actes 20` |
| Régularisations des comptes (INPI_DCA_MAJ) | 6 579 lignes | 40 sur 40 | `--demat` |
| Réponses de l'API converties en XML | formalités, actes, comptes | 140 sur 140 | `--connecteur` |
| Nos validations, refus et réclamations | 102 484 envois | 220 sur 225 (25 par sorte, neuf sortes) | `--reponses 25` |
| Retours de l'INPI : accusés et comptes rendus | 25 879 transmissions | 818 dépôts sur 818, dont 21 rejets | `--inpi-retours` |
| Retours de l'INPI : état des documents | (les mêmes) | 457 sur 457 | `--inpi-retours` |
| Notifications reçues d'un autre greffe | 1 810 lignes | 39 sur 42 ; le processus : 1 531 sur 1 531 | `--notifications` |
| Notifications judiciaires émises (lot 31) | 747 flux gardés | 478 références sur 479, réponses 268 sur 268 ; fichiers à l'octet : tous | `--notifications-judiciaires 0` |
| Demandes de contrôle d'une pièce (lot 31) | 80 671 contrôles | 2 979 sur 3 000 ; fichiers à l'octet : 3 000 sur 3 000 | `--demandes-controle 3000` |
| Coffre-fort des mandataires (lot 31) | 16 160 fichiers, tous greffes | 42 appels et 20 zips identiques au code de RIG v2 | `--coffre` |
| Notifications judiciaires reçues | (comprises) | 8 sur 8 | `--notifications` |
| Réponses reçues à nos notifications | | 20 sur 20 | `--notifications` |
| Notifications et réponses émises | | 15 sur 16 XML | `--notifications` |
| Dépôts des mandataires (AJMJ) | 2 949 lignes en tout | 52 sur 53 | `--mandataires` |
| Liasses REGENT émises | 7 370 liasses | 4 043 sur 4 226 (toutes depuis le 01/07/2025) ; 14 flux et 3 fichiers sur 14 et 3 | `--regent-refus`, `--regent 20` |
| Inscriptions transmises avec leur PDF | 3 565 envois | 226 sur 227 (tous ceux qui gardent leur contenu, et 20 par nature) | `--inscriptions 20` |
| Divergences reçues | 288 signalements | 269 sur 288 | `--divergences 1000` |
| Réponses au portail des divergences | 204 réponses | 192 sur 204 | `--portail` |
| Mentions d'office envoyées à l'INPI (INPI_IO_MOF) | 1 603 envois | 1 558 sur 1 603 (tous ; JSON à l'octet pour 444 des 453 gardés) | `--office` |
| Radiations d'office envoyées (INPI_IO_ROF) | 722 envois | 698 sur 722 (tous ; à l'octet pour 43 des 44 gardés) | `--office` |
| Levées de radiation envoyées (INPI_IO_LROF) | 7 envois | 7 sur 7, à l'octet | `--office` |

**Nos réponses à l'INPI** (`Serveur/Socle/Echanges/InpiReponses.cs`). La V3 part des données de la demande (motifs, frais, facture, éditions), jamais du fichier de RIG v2. Le JSON d'une validation
est comparé octet par octet. RIG v2 efface celui d'un refus ou d'une réclamation mais garde sa longueur : on compare cette longueur, les noms des documents joints, la référence, le nom du fichier et
la ligne DEMAT_MAJFO. Deux textes de mêmes longueurs ne se distinguent donc pas. Trois constats :
- RIG v2 écrit un retour à la ligne `\u000d\u000a`, .NET 10 écrit `\r\n` : la V3 garde l'écriture de RIG v2 ;
- jusqu'au 08/04/2025 à 13 h 50, RIG v2 finissait ses lignes par `\r\n`, par `\n` depuis ;
- deux réclamations (DEMAT_MAJFO 236600 et 208047) ont un caractère de moins dans la V3 : le blanc final du motif, ôté en base depuis (voir plus bas).

Une lettre de la première génération (LIGNE_EDITION) est un fichier de RIG v2, absent de la base : la V3 refuse la réponse en le disant.

**Une seule fois.** L'accusé et la réponse notent leur intention avant l'appel. Si l'INPI ne répond pas, le passage suivant lui demande d'abord où en est le dépôt, et ne renvoie que s'il n'a rien reçu.
Joué contre une doublure locale (`tests/EchangesCheck/InpiConnecteur.cs`) : pages, pannes 503, jeton périmé, réponse perdue et son jumeau, coupure entre la réception et la note.

**Réglages à remplir** (tous vides : rien ne part, rien n'est appelé). Les adresses sont dans RIG_PARAMETRE de RIG v2 (RigParametreInpiForma, RigParametreInpiDca, RigParametreInpiDas) :
- lire chez l'INPI : `Echanges:InpiApi:Greffes`, `:Flux` (INPI_FORMA, INPI_FORMA_MAJ, INPI_DAS, INPI_DAS_MAJ, INPI_DCA, INPI_DCA_MAJ), `:Adresse` (https), `:CheminConnexion`, `:Identifiant`,
  `:MotDePasse` (**secret** : coffre de configuration, jamais le dépôt), et pour les actes et les comptes `:<flux>:CheminPieces`, `:<flux>:CheminAccuse` ;
- accuser réception : `Echanges:InpiApi:Accuser` = oui ;
- préparer nos réponses : `Echanges:InpiReponses:Greffes`, `:DelaiHeures` (1 par défaut) ; les envoyer : `Echanges:InpiReponses:Envoyer` = oui (`:CheminReclamations`, `/api/regularization_requests` par défaut) ;
- retours de nos dépôts : `Echanges:InpiRetours:Greffes`, `:DossierReception` ;
- inscriptions d'office : `Echanges:InpiOffice:Greffes`, `:Heure` (18:00), `:Fin` (06:00) les préparent ; `:Envoyer` = oui les envoie (`:Chemin`, `/api/simplified_formalities` par défaut), à l'adresse et avec le compte de `Echanges:InpiApi` ;
- portail des divergences : `Echanges:DivergencesPortail:Greffes`, `:Lire` = oui, `:Repondre` = oui, `:Adresse` (https), `:CheminSignalements`, `:CheminAccuse`, `:Suffixe`, `:Minutes` (30) et `:<greffe>:Jeton` (**secret** : coffre de
  configuration). Les valeurs sont dans RIG_PARAMETRE de RIG v2 (BEDIV_API_URL, BEDIV_API_ENDPOINT_REPORTINGS, BEDIV_API_ENDPOINT_ACQUITTEMENT, BEDIV_API_DATA_FORMAT, BEDIV_API_TOKEN) ;
- notifications : `Echanges:Notifications:Emission:Greffes`, `Echanges:Notifications:<greffe>:CodeClient`, `:CodeAbonne`, `Echanges:DossierSortie`.

Tant que RIG v2 travaille pour un greffe, ne pas l'ouvrir ici : le premier qui accuse prend le dépôt à l'autre.

### Notifications judiciaires, demandes de contrôle, coffre-fort des mandataires (lot 31, 25/12/2026)

**Notifications judiciaires émises** (`Serveur/Socle/Echanges/NotificationsEmisesJudiciaires.cs`). Même zip, même numérotation et même réglage que les notifications RCS (`Echanges:Notifications:Emission:Greffes`). Nos réponses
aux notifications judiciaires (NOTIFICATIONS_REPJUD) manquaient aussi : faites. Commande `--notifications-judiciaires 0`, tous les flux que RIG v2 garde pour 3801 (02/09/2024 au 10/02/2026) : 478 références sur 479 et
268 sur 268 ; les 747 fichiers sont identiques à l'octet à ceux du code de RIG v2 compilé tel quel (une refusée par les deux). L'écart, 1724 : l'évènement 4CMANDMOP ne se notifie plus à un autre greffe depuis un réglage du
04/08/2025. RIG v2 écrit le prénom d'usage dans « nomUsage » : reproduit.

**Demande de contrôle d'une pièce** (`Serveur/Socle/Echanges/DemandesControlePieces.cs`). Pour chaque statuts ou pièce d'identité d'une formalité reçue ou régularisée : la ligne DEMAT_PJ_CONTROLE, puis la pièce et son fichier JSON
dans le dossier du lecteur. Sur 3 000 contrôles tirés au sort (`HASHBYTES('MD5', 'lot31' + numéro)`), 2 979 demandent la même chose que RIG v2 ; les 21 autres ne diffèrent que par l'orthographe postale du siège (« LES DEUX-ALPES »,
« LES DEUX ALPES »), que RIG v2 et la V3 prennent au fichier postal, dont RIG_DEV n'a que l'état actuel. **Réglages** : `Echanges:DemandesControle:Greffes`, `:Depuis` (« aaaa-mm-jj », obligatoire), `:DossierEnvoi`
(obligatoire), `:SansPiecesIdentite` (greffes), et `Echanges:Demat:DossierPieces`. Une base déjà importée reçoit deux colonnes neuves (`Base/migrations/REF-131_codes-recus-des-liasses.sql`) par `RigV3.Import --domaines ref`.

**Coffre-fort des mandataires** (`Serveur/Socle/Echanges/CoffreMandataires.cs`). Toutes les heures, les documents non lus des sept derniers jours ; chaque matin, une vérification qui rattrape ce qu'une coupure aurait perdu. Sans les
courriels d'alerte de RIG v2 : les erreurs vont au journal. **Réglages** : `Echanges:CoffreMandataires:Greffes`, `:Adresse` (https ; RIG_PARAMETRE URL_ACCES_COFFRE_WS), `:<greffe>:Coffre` (GREFFE_NOM_COFFRE_WS), `:Heure` (07:00),
`:Minutes` (60). Ne pas l'ouvrir tant que RIG v2 lit le coffre du greffe : lire un document le retire des non lus.

**Les écarts du lot 15, un par un** (RIG_DEV et EDI_GREFFE_2025, lecture seule) : aucun n'est un défaut de la V3, la donnée a changé après l'échange.

| Écart | Ce qui a changé | Preuve |
|---|---|---|
| Acte 16035, numéro de liasse | reçu B00199432154 ; RIG v2 le remplace au traitement par B3801 et ses 7 derniers chiffres | 11 dépôts « B » non traités sur 11 gardent le numéro reçu, 136 traités sur 139 ont le nouveau ; `FluxGeneriqueDas.cs:590` écrit bien le numéro reçu |
| Notifications reçues 11301, 11311, 11323 | l'agent a renommé la demande, « Notification X » devenu « X » | la référence du flux de RIG v2 est identique ; dossiers modifiés les 04/03, 19/03 et 19/02/2026 ; environ 55 demandes sur 1 560 depuis 2025 sont dans ce cas |
| Notification émise 181829509 | la voie du siège a été corrigée d'une lettre | envoyée le 17/02/2026, dossier modifié le 11/03/2026 ; les anciens établissements portent encore l'ancienne |
| Dépôt de mandataire 2796 | l'agent a corrigé le numéro d'affaire, 2019F02070 devenu 2019RJ0524 | flux et nom de la demande portent encore le premier ; demande modifiée le 09/03/2026 ; `OPE_LISTE_FLUX_DOC.cs:608` |
| Réclamations 236600 et 208047 | le blanc final du motif est ôté à chaque réenregistrement (`MOTIF_EVENEMENT.cs:213`) | sur les 92 flux gardés, 11 textes sont partis avec un blanc que la base n'a plus |

**INPI_PJ_DEPOT : sans objet.** `SELECT FLUENT_CODE_GREFFE, FLUENT_ETAT, COUNT(*), MIN(FLUENT_DATE_CREATION), MAX(FLUENT_DATE_CREATION) FROM FLUX_ENTRANT WHERE FLUENT_CODE_EDI = 'INPI_PJ_DEPOT' GROUP BY FLUENT_CODE_GREFFE, FLUENT_ETAT`
(EDI_GREFFE_2025) rend 53 870 flux, pour les seuls greffes 9741 (45 252) et 9761 (8 618), du 07/03/2025 au 24/11/2025. L'échange est annulé (EDIENT_ANNULE = 1) et ces deux greffes reçoivent leurs formalités sans lui depuis.
Il ne servait qu'à recopier plus tard, vers un serveur de fichiers distant, des pièces que la V3 range tout de suite.

**INPI_RSM : sans objet.** `SELECT COUNT(*) FROM EDI_ENTRANT WHERE EDIENT_CODE_EDI LIKE '%RSM%'` et `SELECT COUNT(*) FROM EDI_SORTANT WHERE EDISOR_CODE_EDI LIKE '%RSM%'` rendent 0, et rien ne porte ce nom dans les sources de RIG v2. La
table DEMAT_RSM (56 lignes, du 29/07/2026 au 10/12/2026) vient d'essais de développement d'un échange avec Infogreffe, pas encore dans RIG v2.

### Liasses REGENT : ce que le greffe dit à l'INSEE, à l'URSSAF et au RSI

**Rédiger** (`Serveur/Socle/Echanges/LiassesRegent.cs`). La V3 part des données du dossier : 24 évènements, des mentions et radiations d'office aux transferts de siège. Commande `--regent-refus` : les 4 226 liasses
émises du 01/07/2025 au 01/04/2026, 4 056 identiques au caractère près (96,0 %).

| Évènement | Identiques | | Évènement | Identiques |
|---|---|---|---|---|
| 29M | 1 543 sur 1 602 | | 96M | 81 sur 83 |
| 94M | 1 085 sur 1 128 | | 29P | 70 sur 73 |
| 40M | 570 sur 583 | | 21P | 17 sur 19 |
| 94P | 394 sur 400 | | 96P | 9 sur 11 |
| 51M | 144 sur 165 | | 52M | 4 sur 6 |
| 40P | 123 sur 128 | | 41P, 61M | toutes |
| 60M | 3 sur 4 | | groupés, 01M, 05P | 1 sur 12 |

Les écarts viennent de données changées après l'envoi (lot 32, regardés sur RIG_DEV en lecture seule) :
- 63 liasses : la commune a été renumérotée (38931 devenu 38253 : 39 ; 38021 devenu 38225 : 24) ;
- 16 : le NIC écrit par RIG v2 n'est plus sur aucun établissement du dossier ; 16 autres : la catégorie de l'établissement a changé, par une inscription postérieure sauf pour les formalités 1524498 et 1530456, corrigées sur place ;
- 13 : le libellé de l'évènement a changé dans la liste ; 7 : l'établissement n'est plus lié à la formalité ;
- une vingtaine : orthographe de l'adresse ; le reste : un nom, un évènement ou une activité corrigés, dont les liasses 48726 (E86) et 68380 (U16).

Refusées, et dites au journal, 14 liasses :
- 11 à un évènement que la V3 ne rédige pas (35M, 34M, 13M, 22M, 62M, 01M, 01P). Ce sont des formalités de 2022 au début de 2025, réémises à la main ; aucune n'est datée d'après le 01/07/2025 ;
- 3 dont l'établissement a été rattaché depuis à une autre formalité ou a changé de ressort (1502316, 1521321, 1533570).

L'établissement secondaire permanent (E08) n'est pas écrit : 3 839 lieux sur 509 184 le disent, le dernier le 23/05/2025.
**Liasses correctives (PASSAGE_CFE_COR) : sans objet.** `SELECT MAX(l.LIAFILE_DATE_CREATION) FROM PASSAGE_CFE_COR c JOIN CFE_LIASSE_XML_FILE l ON l.LIAFILE_ID_LIAFILE = c.PSFCO_ID_LIAFILE` rend le 25/09/2024 : aucune depuis.

**Envoyer** (`Serveur/Socle/Echanges/LiassesRegentEnvoi.cs`). Le soir : rédiger ce qui manque, un flux par organisme (hors chambres M, X et C, que RIG v2 exclut), un fichier par organisme dans `Echanges:DossierSortie`.
Les 14 flux et les 3 fichiers que RIG v2 a gardés sont identiques à l'octet. Une liasse ne part qu'une fois, coupure comprise.

**Codes d'émission** : une seule table, `edi.EquivalenceCode` (`Base/migrations/EDI-115_equivalence-code.sql`, modele-cible.md § 2.3), pour onze listes ; les organismes de chaque commune dans
`ref.CommuneOrganisme` (`Base/migrations/REF-115_organismes-de-la-commune.sql`). Import : `Serveur/Import/ReglesEquivalences.cs`. Une base déjà importée les reçoit par `RigV3.Import --domaines ref,edi` ; sans elles, la rédaction
refuse en le disant. Deux cases que le modèle neuf ne garde pas ne s'écrivent plus : l'activité principale de l'entreprise (E78 : 4 activités sur 449 248) et le premier salarié (E83.1 : 18 établissements sur 509 184) ; aucune des
4 226 liasses n'en change.

**Réglages** : `Echanges:LiassesRegent:Greffes`, `:Depuis` (« aaaa-mm-jj », obligatoire : avant, RIG v2 les a envoyées), `:Heure` (20:00), `:Fin` (06:00), `:<greffe>:CodeClient`, `:<greffe>:CodeAbonne`
(9031 pour 3801, 9013 pour 0101), `Echanges:DossierSortie`.

### Inscriptions transmises à l'INPI avec le PDF de leur liasse

3 565 envois de RIG v2 dans EDI_GREFFE_2025 depuis le 01/01/2025, seize natures. Commande `--inscriptions 20` : le contenu n'est gardé que pour 14 envois, tous identiques à l'octet (bordereau et demande
d'archivage, la clé signée reprise de l'original) ; pour 213 autres il reste les références, 212 identiques (écart : le numéro de liasse de l'inscription 535196, changé depuis).
**Réglages** : `Echanges:InpiInscriptions:Greffes`, `:Heure`, `:Fin` ; le reste vient de `Echanges:Inpi` (dont `:<greffe>:CleCryptage`, **secret** : coffre de configuration). Le paramètre
INPI_SUPDOUBLE_ID_VERSEMENT_LIASSES est repris avec les autres (`Serveur/Recopie/LectureCommune.cs`).

**INPI_SUPDOUBLE_HISTO et RCSI : sans objet.** `SELECT EDISOR_CODE_EDI FROM EDI_SORTANT WHERE EDISOR_CODE_EDI LIKE '%SUPDOUBLE%' OR EDISOR_CODE_EDI LIKE '%RCSI%'` (EDI_GREFFE_2025) rend INPI_SUPDOUBLE_AR, INPI_SUPDOUBLE_DEPOT
et INPI_SUPDOUBLE_IMR, tous trois refaits : RIG v2 a le code des deux autres, mais pas l'échange.

### Inscriptions d'office : mentions, radiations et levées dites à l'INPI

`Serveur/Socle/Echanges/InpiOffice.cs`. Les écrans et le passage de 16 h marquaient déjà « à envoyer » le dossier et l'inscription ; rien ne les lisait. Le soir, la V3 prépare un fichier JSON par dossier (toutes ses mentions d'office
diffusables) ou par inscription. Un second interrupteur les envoie.

Commande `--office` : tous les envois de RIG v2 pour 3801 (du 21/10/2025 au 17/02/2026), le dossier remis dans son état du jour. 2 263 sur 2 332 identiques, dont 138 après avoir rendu diffusables les mentions masquées depuis l'envoi
(une radiation rapportée, une procédure close). Les 69 écarts viennent de la copie, pas de la rédaction :
- 20 radiations du 30/12/2025 dont la mention a été effacée ensuite, et 28 dossiers qui la comptaient ; 2 dont la date de radiation a été refaite le 27/01/2026 ;
- 3 inscriptions ou dossiers effacés depuis ; 3 textes corrigés à la main ;
- 13 dossiers où le second essai rend diffusables aussi des mentions déjà masquées le jour de l'envoi.

L'INPI n'a aucun moyen de dire s'il a reçu une inscription d'office. Une demande partie sans réponse n'est donc jamais renvoyée seule : son fichier passe en erreur et dit de vérifier.

### Divergences signalées au portail des bénéficiaires effectifs

`Serveur/Socle/Echanges/DivergencesBeneficiaires.cs`, commande `--divergences 1000` : les 288 signalements que RIG v2 a gardés, refaits depuis leur message, sur le dossier remis dans son état du jour.
275 sont identiques (divergence, point contesté, rapport de contrôle, demande, noms des pièces), 216 références de flux sur 217. Les 13 écarts : 5 demandes renommées depuis par un
agent (« (DAS)… ») ; 8 où le dossier, le bénéficiaire ou un signalement antérieur a changé depuis.

**La déclaration d'Infogreffe** (`Serveur/Socle/Echanges/DeclarationsDibe.cs`, codes 7 et 9 du rapport) : éteinte par défaut, elle est demandée en https avec authentification Digest seulement. RIG v2 n'a pas gardé les réponses :
le banc les rejoue avec une doublure qui rend ce que son rapport dit avoir trouvé. **Réglages** : `Echanges:Dibe:Adresse`, `:Identifiant`, `:MotDePasse` (**secrets** : coffre de configuration).

**La décision de l'agent** (`Serveur/Socle/EcransGeneres/DecisionsSignalementV2.cs`, écran « Divergences BEN »). Accepter, refuser avec un motif, rattacher au bénéficiaire du dossier, remettre en vigueur tant que la réponse n'est pas partie.
Accepter prépare la lettre à la société et redemande le Kbis. Commande `--decisions` : les 237 décisions prises dans RIG v2, refaites sur le signalement remis dans son état du jour (divergence, demande, session, lettre) :
154 acceptations sur 165, 72 refus sur 72. Les 11 écarts : 9 adresses ou noms de société changés depuis, une lettre choisie par l'ancienne règle de RIG v2 (7539), une impression coupée à la main par l'agent (7777).
Un signalement saisi à la main, sans le portail, n'existe pas dans la V3 : 180 en 2025, 9 depuis l'ouverture du portail (31/10/2025), aucun depuis le 12/12/2025.

Deux phrases du rapport ont changé dans RIG v2 le 09/02/2026 : la V3 écrit la nouvelle, le banc traduit l'ancienne. RIG v2 écrit « caril » dans la phrase d'acceptation d'office : la V3 écrit « car il ».
La synthèse PDF a le même contenu, pas la même mise en page.
**Le portail** (`Serveur/Socle/Echanges/DivergencesPortail.cs`, commande `--portail`). Contre une doublure locale : pages, documents, pannes, accusé perdu, réponse perdue, refus, chacun avec son jumeau. Les 204 réponses que RIG v2 a gardées
sont refaites depuis la divergence : 192 identiques (JSON à l'octet, référence, diligence et relance ouvertes). Les 12 écarts : 7 relances ouvertes sur un signalement déjà terminé, avant que RIG v2 l'interdise (commit 9539c0ef2 de
RigApplication, 15/01/2026) ; 3 réponses du 31/10/2025, sans relance ; un bénéficiaire ajouté et une société renommée depuis. La date limite de la relance n'est pas comparée : son réglage a changé (« Mois=3 », aujourd'hui « Jour=0 »).

**Réglages** : `Echanges:DivergencesBeneficiaires:Greffes`, en plus de `Echanges:Demat:Greffes` et `Echanges:Demat:DossierReception` (sous-dossier BE_DIVERGENCE, fichiers « BEDIV_3801_1234.zip »).

## INPI : la transmission des dépôts (lot 7 de la passe 2, 19/12/2026)

**Ce qui part vraiment.** La table INPI_TRANS_DEPOT_IMR (25 879 transmissions depuis 2025 dans RIG_DEV) est écrite par
**EdiINPISupDoubleOrig**, EDI « INPI_SUPDOUBLE_DEPOT » (RigMetier\_Dossier\InpiTransDepotImr.cs:52-66, appelé par
InpiSupdoubleDepot\INPISupDoubleOrigDepotEdiSortant.cs:101), et non par EdiImrINPI : dans la copie de dev, EdiImrINPI n'a marqué aucun
dépôt envoyé (ACTDP_INPI_ETAT_DATA = 2 : 0 ligne, toutes années ; 1 205 restent « à envoyer » depuis 2019), alors qu'EdiINPISupDoubleOrig
a transmis 40 dépôts de 2025-2026 (ACTDP_INPI_ETAT envoyé, reçu ou validé). Constat rejoué à chaque passage du banc.

**Le circuit de RIG v2.** Le soir, chaque acte ou bilan « à envoyer » (ACTDP_INPI_ETAT = 1) d'un dossier inscrit, commandable, dont le PDF
est dans VidiGED, d'un dépôt ni remplacé ni exclu de l'envoi (DPTRC_ENVOI_INPI), déposé depuis le 01/09/2012 -- 5 jours d'attente pour un
acte, aucune pour un bilan -- devient un flux : la demande d'archivage (XML technique Extelia), un bordereau XML validé par
dbor_bordereau.xsd et la RÉFÉRENCE du PDF dans VidiGED ; une ligne INPI_TRANS_DEPOT_IMR est écrite et l'acte passe « envoyé » (2). Puis
les flux d'un greffe forment des zips Extelia de 100 flux au plus (XML technique, bordereaux et PDF renommés par séquence, page de garde
ôtée), envoyés par CFT ; l'INPI répond ensuite (AR, CT, ETDOC : états 4 à 9 de l'acte).

**Refait par la V3** (depuis la base V3 du greffe et la base commune, aucun envoi) :
- `Serveur/Socle/Echanges/InpiImr.cs` : la sélection, le bordereau, la demande d'archivage et sa clé (SHA-256 de l'identifiant du greffe, du
  numéro du flux et de la clé de cryptage), la transmission et l'état de l'acte, le zip Extelia (noms, séquences, page de garde ôtée par
  PDFsharp), déposé dans Echanges:DossierSortie ; la planification de nuit (« extraire » à 20:00, « construire » à 20:05, jusqu'à 06:00) ;
- `Serveur/Socle/Echanges/InpiXsd.cs` : les classes des deux schémas, recopiées de la V2 (retouchées à la main dans la V2 : choix nommés) ;
- `Base/migrations/EDI-067_inpi-depots.sql` : edi.PieceJointeSortant, le XML technique d'edi.FichierSortant, edi.NumTransmission.

**Preuve.** `.\tests.ps1 Echanges` (section INPI, `tests/EchangesCheck/Inpi.cs`), vert le 19/12/2026 : le code V2
(INPISupDoubleOrigDepotEdiSortant, bordereau, demande d'archivage, ExteliaFichier, CodesGreffes, NumTransmission, AmiSerialisation, RigXml)
compilé tel quel en .NET Framework 4.8 (`tests/EchangesCheck/OracleV2/OracleInpi.proj`) et la V3 jouent les MÊMES 14 dépôts réels de la
copie de dev (8 actes, 5 bilans dont un de 2 jours, une ordonnance de prorogation ; 11 avec page de garde) et 6 jumeaux refusés : **0 écart** sur 115 lignes
(zip, flux, pièces, numéros de transmission, état de chaque acte, INPI_TRANS_DEPOT_IMR, contenu du zip : XML octet pour octet, pages des
PDF). Contre-épreuve : avant d'écrire la déclaration XML et l'ordre des espaces de noms de .NET Framework (`<?xml version="1.0"?>`, xsd
puis xsi), le banc était rouge sur chaque bordereau et chaque demande.

**Écarts nommés** (la ligne reste « partiel ») :
- le témoin V2 tourne sur un socle (`tests/EchangesCheck/OracleV2/SocleInpi.cs`) qui RELIT les objets métier comme la V3 (acte, dépôt,
  action, dossier, inscrit, établissement référent, adresse, forme juridique) : leurs règles y sont recopiées de RigMetier et citées, une
  erreur de lecture commune aux deux ne se verrait pas ;
- le PDF sans page de garde est refait par PDFsharp (Aspose dans la V2) : mêmes pages, autres octets ; le zip est comprimé autrement
  (contenu identique) ; le texte d'une erreur de schéma est celui de .NET 10 (anglais) ;
- un dépôt d'une PERSONNE PHYSIQUE (2 des 40 de 2025-2026 dans la copie) est mis en erreur nommée par la V3 : sa dénomination « avec
  civilité » (InscritPP) n'est pas reprise ; il doit partir par RIG v2 ;
- défaut de la V2 reproduit : un PDF absent de VidiGED SANS page de garde ne lève rien, le flux part sans lui ; la V3 l'écrit au journal ;
- les réglages Extelia du banc sont fabriqués (codes client et abonné, type de fichier, plateforme, version, clé) : les vrais sont dans la
  base EDI de la V2, jamais lue par ce lot (sqlcmd refusé vers SQL-DEV, pas d'accès à EDI_GREFFE_2025).

**Mise en service au jour J d'un greffe** (rien ne part tant que ce n'est pas fait ; tant que RIG v2 envoie pour ce greffe, ne pas
l'activer : les deux prendraient les mêmes actes « à envoyer ») :
- `Echanges:Inpi:Greffes` = les greffes dont la base V2 est coupée ; `Echanges:DossierSortie` = le dossier de dépôt des zips ;
- recopier de la base EDI de la V2 : EDI_SORTANT « INPI_SUPDOUBLE_DEPOT » (EDISOR_CODE_NUMTRA → `Echanges:Inpi:CodeNumTransmission`,
  EDISOR_EXTELIA_TYPE_FICHIER → `:TypeFichier`, EDISOR_EXTELIA_PLATEFORME → `:Plateforme`, EDISOR_CFT_IDF → `:IdfCft`), le paramètre
  SchemaValidateurBordereau (`:SchemaBordereau`), EXTELIA_FICHIER_TYPE (EXFITY_VERSION → `:Version`), EXTELIA_PLATEFORME_TYPE
  (EXPLTY_CODE_DESTINATAIRE → `:CodeDestinataire`), et pour chaque greffe CODE_GREFFE (CodeClientExperian, CodeAbonneExperian,
  CodeGreffeExtelia → `Echanges:Inpi:<greffe>:CodeClient`, `:CodeAbonne`, `:CodeGreffeExtelia`) et EDI_SORTANT_GREFFE (EDSOGR_IDENTIFIANT →
  `:Identifiant` ; EDSOGR_CLE_CRYPTAGE → `:CleCryptage`, un SECRET : coffre de configuration, jamais le dépôt) ;
- reprendre les numéros de transmission une fois : `DepotsInpi.ReprendreNumeroTransmissionAsync` avec NUM_TRANSMISSION de la base EDI ;
- le paramètre INPI_SUPDOUBLE_ID_VERSEMENT_ACTES_DEPOSES dans commun.RIG_PARAMETRE (absent de la copie de dev : le banc le fabrique) et la
  base VidiGED « DEPOT » du greffe dans commun.VIDIGED_BASE.

**Reste à faire.** La récupération et l'acquittement des formalités auprès du guichet unique (voir « Formalités reçues » ci-dessus),
les dépôts des personnes physiques ; les inscriptions (INPI_SUPDOUBLE_IMR), l'historique et le RCSI ; les retours de l'INPI (AR, CT,
ETDOC) ; l'envoi CFT ; l'émission des liasses CFE (EdiCfe, voir dependances-v2.md, PassageCfeV2.cs) ; une lecture VidiGED commune à
`Serveur/Socle/EcransGeneres/TitreExecutoireV2.cs` (base JUDICIAIRE) et à `InpiImr.cs` (base DEPOT), aujourd'hui écrite deux fois.

## Avocats, Tribunal digital, annonces légales, interdits de gérer (lot 17 du plan-9ec7f16d, 24/12/2026)

**Ce que la V3 fait, sans RIG v2** : elle prend les fichiers reçus dans un dossier, les intègre dans la base du greffe, construit les réponses et les
dépose. Les résultats se lisent dans les écrans existants : « Consultation judiciaire » (enrôlements), « Tribunal digital », « Demandes »,
« Demandes FNIG ». Les écrans retirés le 03/12 n'ont pas été refaits.

| Échange | Depuis 2025 (RIG_DEV) | Comparé à RIG v2 | Résultat |
|---|---|---|---|
| Avocats : enrôlements, inscriptions, renvois, conclusions | 521, 302, 194, 349 | 20 demandes de chaque tirées au sort ; 108 réponses | 80/80 intégrées ; 108/108 octet pour octet |
| Tribunal digital | 644 saisines | 20 tirées au sort ; 27 réponses ; 11 retours | 20/20 ; 27/27 ; 11/11 |
| Annonces légales | 67 bordereaux | 20 tirés au sort ; 56 retours | 20/20 octet pour octet ; 56/56 |
| FNIG | 32 demandes | toutes | 32/32 requêtes identiques |
| Interdictions échues | — | 41 de l'archive | 41/41 |
| Casier judiciaire | 12 805 demandes | 181 demandes, 165 retours de l'archive | 181/181 ; 165/165 |
| Casier : réponses classées (lot 40) | 12 795 retours | tous (`--judiciaire casier 0`), contre le code 2026.6.5 compilé | 12 795/12 795 retours ; 10 510/10 510 documents, 12 542 bulletins |
| Annuaire des avocats, CNBF puis IDENUM (lot 40) | 4 915 avocats de RIG_DEV, 6 cas ajoutés | tous (`--judiciaire cnbf`), contre le code 2026.6.5 compilé | 10 517/10 517 appels, même ordre ; 4 921/4 921 conclusions ; 17/17 lignes réelles ; 36/36 envois |

**En conditions réelles, le 24/12/2026** (serveur et application de la copie, base V3 à part, dossiers locaux) : un fichier de dix vraies saisines posé
dans le dossier de réception, dix saisines entrées et ouvertes dans « Tribunal digital » ; l'enrôlement 681498 accepté dans « Consultation judiciaire »,
l'affaire 2025J00526 créée et ouverte, sa réponse à l'avocat construite et déposée, non envoyée.

**À l'acceptation d'un enrôlement** (lot 29, 25/12/2026) : l'événement et le placet, la facture ou les frais tarifés, la demande de provision, l'assignation
au dossier numérique. L'écran « Consultation judiciaire » les montre avant de valider ; code, nature, client, mode et articles se changent.

| Comparé à RIG v2 | Résultat |
|---|---|
| **Les 509 acceptations depuis 2025** (`EchangesCheck --judiciaire suites 0`) : articles, facture, événement, éditions et leur destinataire, pièce, demande | **502/509 sans écart (98,6 %)**, 4 225/4 231 lignes, 0 refus |
| Enrôlements à plusieurs pièces | 88/88 : toutes les pages dans un seul document |
| 20 au sort (`suites 20`, joué à chaque passage du banc) | 20/20, 152/152 lignes |
| Ce que la V3 propose d'elle-même | articles 501/509, client 474/509 : l'agent avait choisi un autre article ou un autre client divers |
| Destiner une édition au Tribunal digital : la requête à l'annuaire, 60 destinataires contre le code de RIG v2 | 60/60 octet pour octet ; 8/8 lignes de RIG_DEV refaites |
| Documents Word destinés au portail : 20 d'une page et 20 de plusieurs, au sort, convertis en PDF par `C:\RIG\Bin Dot Net Gac` (AmiAspose, le moteur de RIG v2 ; absent du serveur : le document ne part pas et se dit) | 40/40 au nombre de pages compté par RIG v2 |
| Documents du greffe vers le Tribunal digital, cinq greffes | 307/307 envois, 65/65 fichiers octet pour octet |
| L'affaire d'une édition, 20 au sort par origine | 120/120 |
| Accusés renvoyés aux plateformes (avocats, Tribunal digital) | 228/228 octet pour octet |

**Lire ce 98,6 %.** Le premier passage sur les 509 en donnait 80 % (405, 2 refus). Il y manquait : les pièces après la première, l'avocat comme destinataire de la facture (la V3 l'adressait
à son cabinet), le postulant quand l'avocat en transmet deux du même rôle, la hauteur de page (842, constante d'Aspose), la date de l'acte et le déposant, que l'agent corrige désormais à l'écran.
Le banc compte à part, sans les cacher : 28 fiches de client ou d'avocat renommées depuis l'acceptation (même identifiant) et 10 fichiers que RIG v2 a réécrits (mêmes pages, autre taille) ; en les
comptant toutes comme des écarts, il resterait au moins 464/509 (91 %). Les choix de l'agent qui ne sont pas dans le flux sont saisis de même (déposant 5 fois, date de l'acte 1 fois, provision, mode). Ce qu'un autre geste a
ajouté après la validation (facture faite plus tard, courrier réédité, pièce ajoutée) n'est pas comparé. L'enrôlement 2900 (JGTRAD) en est un : l'article date du 12/06/2025, un mois après.

Les 7 écarts : 2789 et 3097, l'avocat a changé de nom au greffe, la V3 ne le reconnaît plus sous son ancien client et met l'identifiant du client ; 2793, l'agent a retiré les composants de l'article ;
2860, il a retiré le placet ; 3151, il a facturé le cabinet en son nom ; 3179, une ligne d'article réenregistrée après la validation ; 3254, édition et demande modifiées depuis dans RIG_DEV.

**Courriels d'information.** Volume depuis 2025 des échanges dont le greffe a une adresse (EDI_GREFFE_2025, `FLUX_ENTRANT` jointe à `EDI_ENTRANT_GREFFE.EDENGR_MAIL_INFO`) :
enrôlements 4 694, inscriptions 6 195, renvois 10 979, conclusions 10 823, saisines du Tribunal digital 2 069, retours d'annonces 2 888. Ils partent donc
encore : la V3 les écrit aux mots de RIG v2, après l'intégration, éteints par défaut. Essayés contre une messagerie jetable du poste.

**Sans objet**, 0 cas depuis 2025 (RIG_DEV) :
- une audience que la V3 ne trouverait pas à l'acceptation, donc sans saisie à ouvrir : sur 509 acceptations, `<numeroAudience>` du flux (RPJCE_FLUX) est toujours l'audience
  retenue (APPAF_ID_ADNC). Un code que l'agent veut changer (30 cas) se saisit ;
- le courriel « mandataire inconnu » et les rejets automatiques :
  `SELECT COUNT(*) FROM DEMAT_RPJC_ENR WHERE RPJCE_MOTIF_REJET_RIG LIKE 'Rejet automatique%' AND RPJCE_DATE_CREATION >= '2025'` (et de même INS, TRCNC) = 0. Le journal technique les dirait.

**Non repris** :
- la reconnaissance de texte que RIG v2 applique la nuit aux assignations : la V3 les garde telles que reçues, réunies en un document ;
- la demande FNIG tirée d'un casier : sans objet, aucune depuis 2022 (les listes papier du retour du casier, TRCJNRET, sont faites par le lot 24).

**Réponse du casier au dossier numérique** (lot 40, 25/12/2026, d'après la version livrée 2026.6.5). Comparé aussi aux annexes que RIG v2 a vraiment classées : RIG_RECETTE 112/112, RIG_DEV 30/30, et 40 PDF au
même nombre de pages (leur texte ne se compare pas : le PDF de RIG v2 est une image).
- Un agent commercial : un document par casier. Des dirigeants : un document groupé par formalité, une page chacun. « Néant » ou « à communiquer au juge », les deux textes de RIG v2.
- Formalité pas encore inscrite et demande ouverte : rien n'est classé, l'intégration réessaie. Demande close : aucun document. Dépôt raté : rien n'est écrit, nouvel essai. Réponse inconnue : dite au journal, sans perdre les autres lignes.
- **La liste des rejets n'est plus éditée** par la 2026.6.5, ni celle des réponses ni celle des agents sans casier. Le code et le libellé du rejet restent sur la demande (`rcs.DemandeCasier.LibelleRejet`). La V3 garde TRCJNRET à la
  demande de l'agent ; plus rien ne le lance seul.
- Vu dans l'application le 25/12/2026, réponse déposée dans le dossier de réception de la copie : 2026AC0095 (un document), 2026D00293 (trois dirigeants, un document de 3 pages), 2026D00272 (rien, puis classé une fois la formalité inscrite).
- Écarts : l'auteur de l'annexe est l'agent des échanges ; une date de naissance inconnue reste vide (0 cas) ; l'outil « redéposer » d'EdiAdmin, réservé à Amitel, n'est pas repris.

**Annuaire des avocats (CNBF)** (lot 40). Interrogé avant IDENUM ; `DETD_CNBF` et `DETD_IS_TD_CNBF` sont remplis. Écarts : la réponse n'est pas gardée un jour en base ; un avocat sans SIREN ni identifiant IDENUM est refusé, comme dans RIG v2.

**Mise en service au jour J d'un greffe** (tout est éteint tant que la clé `Greffes` est vide ; ne pas l'allumer tant que RIG v2 échange pour ce greffe) :
- avocats : `Echanges:Rpva:Greffes`, `:DossierReception`, `:DossierSchemas` (les `rpjc_*.xsd`), `:Destinataire`, `:IdfCft`, `:<greffe>:CodeClient`,
  `:<greffe>:CodeAbonne` ;
- Tribunal digital : `Echanges:TribunalDigital:` avec les mêmes clés, plus `:<greffe>:CodeGreffeExtelia` et `:<greffe>:Nom` ; pour les documents vers
  le portail, `:DestinataireDocuments` (la plateforme TRID ; vide : aucun ne part) ; pour cocher la case d'une édition, `:Annuaire:Url`, `:Annuaire:Service`, `:Annuaire:Version` et
  `:Annuaire:Cle` (base commune de RIG v2, GRF_WS_IDNUM_* ; la clé est un SECRET : dans la configuration du serveur, jamais dans Git ; `Url` vide : la case reste figée) ;
  annuaire des avocats, `:AnnuaireAvocats:Url`, `:UrlJeton`, `:Identifiant`, `:Secret`, `:IdentifiantJeton`, `:SecretJeton` (des SECRETS ; `Url` vide : IDENUM seul) ;
- annonces légales : `Echanges:AnnoncesLegales:Greffes`, `:DossierReception`, `:DossierSchemas`, `:VersionSchema` (V02 par défaut) ;
- courriels, dans chacune des sections `Rpva`, `TribunalDigital`, `AnnoncesLegales` : `:CourrielExpediteur` (vide : aucun courriel), `:<greffe>:CourrielInfo`,
  `:CourrielAssistance` ; annonces légales, en plus : `:<greffe>:CourrielPrestataire` et `:CourrielJournauxForces` (les journaux toujours prévenus) ;
- FNIG : `Echanges:Fnig:Greffes`, `:Url` (GRF_URL_FNIG de la base commune de RIG v2) ; interdictions échues : `Echanges:InterdictionsEchues:Greffes` ;
- casier : `Echanges:CasierJudiciaire:Greffes`, `:DossierReception`, `:IdfCft` ; le code du greffe au casier vient de l'import (`ref.Greffe.CodeCasierJudiciaire`,
  migration REF-117) : une base importée avant le 24/12/2026 l'a vide jusqu'à son prochain import, et aucune demande ne part ;
  classer la réponse demande Word et le convertisseur Aspose sur le serveur : sans eux rien n'est classé, le journal le dit et l'intégration réessaie ;
- dossier de dépôt commun : `Echanges:DossierSortie`. Aucun de ces réglages n'est un secret ; les codes Extelia se recopient de la base EDI de RIG v2.

**L'envoi** passe par le connecteur commun (`Serveur/Socle/Echanges/TransportFichiers.cs`, éteint par défaut) : `Echanges:Transport:Actif` = 1 et
`Echanges:Transport:Depots:<code>` = le dossier du partenaire, pour les codes DEMAT_RPJC_ENR, DEMAT_RPJC_INS, DEMAT_RPJC_REN, DEMAT_RPJC_CNC, MAJFO_JUD, FLUX_TRID,
leurs accusés (DEMAT_RPJC_AR, CREFO_JUD_AR, MAJFO_JUD_AR, FLUX_TRID_AR),
JAL_JUD et CASIER_JUD. Essayé contre un dossier local qui tient lieu de partenaire : 129 fichiers, octets intacts, aucun second envoi, accusé noté (tous ces codes sauf CASIER_JUD, que le banc ne confie pas au transport). Les annonces de tous
les journaux arrivent dans un seul dossier : le nom du fichier porte le code du journal, et c'est au transport de les répartir. Le FNIG est un service web, appelé directement.

## Infogreffe et site web du greffe (lots 16, 20 et 26 du plan-9ec7f16d, 24/12/2026)

**Ce que la V3 fait, sans RIG v2.** Les commandes de documents arrivent dans un dossier, sont servies ou montrées dans « Commandes web », et leur réponse
est construite. La nuit (3 h), les actes et bilans déposés ; à toute heure, les pièces judiciaires et les décisions ; le soir (20 h), le Kbis de
chaque dossier dont une demande a été validée, et l'extrait de chaque non-inscrit dont une procédure a changé. Les accusés, comptes rendus et refus
d'Infogreffe sont lus et notés sur la pièce ou le Kbis concerné. Un Kbis inchangé n'en crée pas un second ; un Kbis que le schéma d'Infogreffe
refuse est gardé, dit au journal, et ne part pas.

| Échange | Témoin (RIG v2) | Résultat |
|---|---|---|
| Actes et bilans déposés | index envoyés les 16 et 17/02/2026 | 127/127 |
| Pièces judiciaires | les mêmes jours | 201/204 ; les 3 écarts : une autre partie du même avocat, dans la même affaire |
| Décisions rédigées | 5 greffes | 139/139 |
| Kbis | derniers Kbis gardés, dossiers non modifiés depuis | 96/100 au sort ; 456/475 en tout |
| Non-inscrits | les 32 extraits de Grenoble du 17/02/2026 | 31/32 ; le dernier a changé d'adresse le 24/02 |
| Zips de Kbis | les 68 envois du 17/02/2026, tous greffes | 68/68, 5 091 pièces octet pour octet |
| Retours d'Infogreffe | 65 fichiers, 2 601 réponses | 65/65, mêmes états |
| Site web du greffe | 73 fichiers sur 380 | 73/73 |

**Les 19 Kbis différents sur 475**, chacun relu dans la donnée :
- 8 : deux lignes de même rang (établissements fermés, mentions) que RIG v2 rend dans un ordre laissé au hasard ; la V3 garde toujours le même ;
- 7 : la liste a changé après le Kbis (la commune d'Autrans-Méaudre le 18/09/2026, les évènements ROBE et ROBED le 07/09, l'évènement RIMPO créé le 29/10) ;
- 2 : l'EUID, écrit dans la base après le Kbis, ou qu'Infogreffe n'avait pas donné ce jour-là ;
- 2 : une date de clôture que la base dit autrement aujourd'hui, un poste d'essai qui n'écrivait pas une ligne vide.

Sur les 456, 141 viennent d'une version de RIG v2 d'avant le 25/05/2026, qui disait « diffusable » un dépôt confidentiel ; la V3 suit la règle actuelle, et
le banc ne neutralise que ce mot.

**En conditions réelles, le 24/12/2026** (serveur et application de la copie) : un fichier de commande inventé posé dans le dossier de réception, le Kbis servi
sans agent, l'état d'endettement ouvert dans « Commandes web » avec ses trois étapes.

**Mise en service au jour J d'un greffe** (tout est éteint tant que les clés de greffes sont vides ; ne pas allumer tant que RIG v2 échange pour ce greffe) :
- `Echanges:Infogreffe:TransmissionsGreffes` = les greffes qui envoient ; `Echanges:Infogreffe:CommandesGreffes` = ceux qui reçoivent des commandes ;
- pour chaque greffe, recopiés de la base EDI de RIG v2 : `Echanges:Infogreffe:<greffe>:CodeClient`, `:CodeAbonne`, `:CodeGreffeExtelia` ;
- `Echanges:Infogreffe:DossierRetours` (accusés et réponses), `Echanges:Infogreffe:DossierReception` (commandes), `Echanges:DossierSortie` (fichiers à envoyer) ;
- facultatifs : `Echanges:Infogreffe:Schemas` (le partage des schémas par défaut), `:HeureActes` (3:00), `:HeureKbis` (20:00), `:KbisVersionSchema` (V2024.03) et
  `:KbisSchema` (Centralisation_0.34.xsd), les valeurs de RIG v2 (KBISXML_VERSION_SCHEMA, KBISXML_SCHEMA_XSD) : les changer le jour où Infogreffe change de version ;
- site web : `Echanges:SiteWeb:Greffes` et `Echanges:SiteWeb:<greffe>:Connexion` (la base du site : un secret, à donner par la configuration du serveur, jamais dans le dépôt) ;
- **une fois, avant le premier envoi** : `FluxSortants.ReprendreNumerotationAsync` avec le dernier numéro de fichier ET le dernier numéro de flux de RIG v2
  (FICSOR_ID_FICSOR, FLUSOR_ID_FLUSOR), et les compteurs d'edi.NumTransmission (DECIXGEID, DECDGCDGF, ARFICGEID, ARFICCOWE, ARFICCDGF) : Infogreffe reconnaît un envoi à
  son numéro ;
- une base importée avant le 24/12/2026 n'a pas les colonnes de RCS-116 remplies (numéros d'Infogreffe des mentions et des actes) : la réimporter d'abord,
  sinon ces numéros seraient redonnés.

**L'envoi** passe par le connecteur commun (`Serveur/Socle/Echanges/TransportFichiers.cs`, éteint par défaut) : `Echanges:Transport:Actif` = 1 et
`Echanges:Transport:Depots:<code>` pour DEMAT_GEIDE_RCS, DEMAT_GEIDE_JUDVI, DEMAT_GEIDE_JUDDE, KBISXML, KBIS_XML_NI, CMD_WEB, CMD_WEB_AR, DEMAT_GEIDE_AR et KBISXML_CI_AR.
Ces codes n'ont pas été essayés à travers le connecteur : le banc s'arrête au fichier déposé.

## INSEE, site web du greffe et Infogreffe, derniers restes (lot 30 du plan-9ec7f16d, 25/12/2026)

| Échange | Témoin (RIG v2) | Résultat |
|---|---|---|
| Liasses rejetées par l'INSEE | 38 messages composés par RIG v2, 21 892 rejets | 38/38 octet pour octet |
| Liste annuelle des micro-entrepreneurs | listes du 23/01/2025 et du 19/02/2026, greffe 3801 | 917/940 et 505/505 ; les 23 autres n'ont pas de dossier vivant à la date de la liste |
| Enrôlement par le site | les 420 affaires depuis 2025 | 363/420 sans écart, 36 excusées, soit 399/420 (95 %) ; 30 524 champs sur 30 660 |
| Listes d'entreprises en vente | requêtes de TMS_SWLG_LISTE_ENTRP jouées au 24/03/2026 | 30/30, 16 710 lignes |
| Dates de départ rendues au client | commandes du site parties en trois semaines | 49/49 |
| EUID demandé à Infogreffe | 48 repris d'un autre greffe (tous), 20 calculés (au sort) | 68/68 ; requêtes au caractère près |
| Alertes d'une pièce non numérisée | les 13 encore ouvertes depuis 2025 | 13/13, relance à 7 jours, annonce quand la pièce est servie |

**INSEE.** Le premier relevé disait « 0 depuis 2025 » : il lisait AVISIR_HISTO, l'archive de 2016. Ce qui vit : les liasses que l'INSEE rejette, et une fois par an la liste des
micro-entrepreneurs qu'il a radiés (avis « 90P »). Aucun programme de RIG v2 n'entre cette liste : le classeur de l'INSEE était chargé à la main dans une table, puis copié d'un bloc dans AVISIR (toutes les lignes
à la même milliseconde). L'agent radie ensuite d'office (environ 824 dossiers en janvier 2025, 305 en février et mars 2026) ou retire de la liste. La V3 lit le classeur ou le fichier déposé, garde les SIREN qui ont un
dossier vivant au greffe, et les montre dans « Radiation d'office », groupe « Micro-entrepreneurs (INSEE) ». Un entrepreneur réimmatriculé depuis la date de la liste n'y est pas.

**Enrôlement par le site.** La base du site n'est pas sur le serveur de développement : chaque affaire de RIG v2 est défaite en lignes du site, que la V3 reprend. Le nom que l'avocat a tapé sans donner de SIREN n'est
pas gardé par RIG v2 : le banc le relit dans l'affaire, sans l'article (« La », « L' ») que la V3 remet. L'agent travaille dans « Enrôlement judiciaire », avec les enrôlements des avocats. Écarts voulus : l'assignation est
classée au dossier numérique (RIG v2 la laissait dans le dossier du site) ; « La société SARL X » devient « La SARL X », comme les agents le corrigeaient. Une jonction demandée par l'avocat est dite, l'agent la fait
(aucune depuis 2025).
Joué en entier par le chef le 25/12/2026 (`EchangesCheck --judiciaire site 1000`) : le tirage de 20 donnait 20/20, les 420 donnaient 361. Corrigé : une entreprise que le greffe connaît sans dossier au registre
(3 cas) est reliée par son SIREN. Excusées : date d'acte que RIG v2 pose au premier enregistrement suivant (30), tarif changé depuis (15, dont la date d'acte aussi), « SOCIETE » sans accent (7), avocat constitué après (2).
Restent 21 affaires : 14 adresses (celle que l'avocat a choisie sur le site n'est pas dans RIG_DEV, le banc ne peut pas la donner) et 8 noms retouchés par l'agent (une affaire a les deux).

**Listes en vente.** Écart voulu : la liste des plans annonce « N plans », RIG v2 y écrivait « N sauvegardes ». Gardé tel quel : une société dont l'adresse n'a pas de type de voie n'est pas dans la liste des créations.

**Alertes.** RIG v2 efface la date de l'alerte quand la pièce est servie et ne garde pas ces courriels : le nombre envoyé depuis 2025 n'est pas connu. La date de la dernière alerte est reprise à l'import
(migration RCS-130) ; une base importée avant l'a vide, l'alerte repart une fois.

**Version de référence.** `D:\RigApplication\Source` est figé au 31/08/2026 ; la version livrée était la 2026.6.5 (15/12), puis la 2026.6.6 (29/12) : la suite est dans `changements-v2.md`. Comparé le 25/12/2026, programme par programme :
- site web (enrôlement, listes, commandes), WWWBase, EUID : aucune différence avec ce que la V3 suit ; FNIG : seul son fichier de projet change ;
- commandes d'Infogreffe : déjà suivies dans leur version du 17/11 ;
- extraits des non-inscrits : la 2026.6.5 envoie aussi celui qui n'est que « débiteur autre » d'une procédure (fiche 2372) ; repris (`Serveur/Socle/Echanges/InfogreffeKbis.cs`), 0 cas au greffe 3801 ;
- rejets de l'INSEE : une date d'arrivée de plus, celle de Brest (07/12/2026), qui ne sert qu'à taire un courriel d'erreur interne ;
- casier judiciaire : la réponse est classée au dossier numérique au lieu d'être imprimée ; repris (lot 40) ;
- Tribunal digital : l'annuaire des avocats par CNBF, interrogé avant IDENUM ; repris (lot 40) ;
- recommandés : découpage d'une demande mère en plusieurs plis, inactif par défaut ; NON repris.

**En conditions réelles, le 25/12/2026** (serveur et application de la copie, une fausse base du site) : la liste INSEE déposée, ses 15 entrepreneurs « À traiter » dans « Radiation d'office » ; une assignation prise
sur le site, en attente dans « Enrôlement judiciaire » et dans « Délais à tenir » ; les 30 listes mises en vente. Ce passage a corrigé deux défauts que les bancs ne voyaient pas.

**Mise en service au jour J d'un greffe** (tout est éteint tant que ces clés sont vides) :
- INSEE : `Echanges:Insee:Greffes`, `:DossierRejets`, `:DossierListesAnnuelles`, `:Filtres` (CritNicSiret par défaut), `:<greffe>:CodeInsee` (CODE_GREFFE.CodeGreffeInsee de la base EDI) ; courriel : `:CourrielExpediteur`, `:<greffe>:CourrielInfo` ;
- site web : `Echanges:SiteWeb:EnrolementsGreffes`, `:DossierAssignations` (le partage des PDF du site), `:<greffe>:Connexion` (un secret, déjà celui des commandes) ; listes : `:<greffe>:DossierListes` (vide : aucune),
  `:HeureListes` (5:00) ; confirmation à l'avocat : `:CourrielExpediteur` ;
- Infogreffe, EUID : `Echanges:Infogreffe:Euid:UrlFiche`, `:Utilisateur`, `:MotDePasse` (WS_FICHE_IDENTITE_* de la base commune ; un secret), et l'extrait, `Infogreffe:Url`, `:CodeAbonne`, `:MotDePasse` ;
- Infogreffe, alertes : `Echanges:Infogreffe:CourrielExpediteur`, `:CourrielAlerteAmitel`, `:<greffe>:CourrielAlerte` (MiseAlerteEmail* de la base EDI).

## Traitements de nuit et outils d'exploitation (lot 7 du plan-30d57fd7, 25/12/2026)

Cinq traitements de RIG v2 sont refaits dans `Serveur/Socle/Exploitation/`. **Aucun ne s'allume seul** : chacun attend la liste de ses greffes.

| Traitement V3 | Réglage | Heure (greffe) | Ce qu'il fait |
|---|---|---|---|
| `FacturationDeNuit.cs` | `Exploitation:FacturationDeNuit` | 1:00 | libère les affaires restées ouvertes, passe en comptabilité les factures et les remises de la veille quand le greffe est en « DECALE », passe les modèles d'écritures dus |
| `EditionsEnLot.cs` | `Exploitation:EditionsEnLot` | celle de chaque file et lot | ferme la file ou le lot, pose ses documents à imprimer, en ouvre un neuf ; **rien n'est imprimé** |
| `ExercicesManquants.cs` | `Exploitation:ExercicesManquants` | 2:00, le 15 et le dernier jour du mois | crée l'exercice que chaque société vient de clore |
| `PvNonDepot.cs` | `Exploitation:PvNonDepot` | 7:15 | dresse le procès-verbal des injonctions échues sans dépôt |
| `IndicateursSurveillances.cs` | `Exploitation:IndicateursSurveillances` | 12:35 | compte les dossiers à relancer et à enjoindre |
| `IndicateursInfogreffe.cs` | `Exploitation:IndicateursInfogreffe` | 8:45 | télécharge les jeux d'Infogreffe (décès, personnes morales pas à jour), clôt les diligences que la société a régularisées et retire ses exclusions |

- `<réglage>:Greffes` : les codes des greffes, ou `*` ; vide (par défaut) = éteint. `<réglage>:Heure` change l'heure. `Exploitation:FacturationDeNuit:RattrapageJours` (7) : les nuits manquées reprises. `Exploitation:IndicateursInfogreffe:Adresse` et `:<greffe>:Cle` (**secret**) : le service d'Infogreffe.
- **Reprise** : chaque passage est noté dans `soc.PassageTraitement` (SOC-207) ; chaque pièce, file, société ou injonction est une transaction. Un passage coupé reprend là où il s'est arrêté, cinq essais au plus.
- **Trace** : horaire, greffes et dernier passage dans `/socle/supervision/etat` (`Planifies`). L'écran de la supervision a été retiré le 03/12/2026 à la demande de l'utilisateur : il n'a pas été recréé.
- **Rejouer la preuve** : `.\tests.ps1 SocleSupervision` ; une section seule : `SocleSupervisionCheck.exe --nuit facturation|journees|editions|exercices|pv|indicateurs|infogreffe`.

Écarts nommés : le libellé d'un remboursement suit l'écran actuel de RIG v2 (`RigMetier\Facture\Comptabilisation.cs`) et non l'ancien VB6, qui collait nom et prénom ; la demande « LOT2_FACTURE » du
procès-verbal, que RIG v2 fabrique sans l'enregistrer, n'est pas refaite. Surveillances d'Infogreffe : une diligence qui porte une injonction n'est pas close, le journal le dit ; un jeu vide ne clôt rien ; RIG v2 clôt « la première diligence » même déjà close, la V3 la diligence en cours.

## Réponse aux surveillances et observatoire (lot 17 du plan-30d57fd7, 29/12/2026)

Deux envois que RIG v2 fait seul. **Éteints par défaut**, déposés dans un dossier ; aucun envoi réel n'a été fait.

- **Réponse aux surveillances (INS_S)** : le soir (20:30), chaque lot « Validé » devient un fichier (lignes 0601, 0602, 0642, 0697, 0698 de 80 caractères) et passe à « Émis » dans « Surveillances reçues ». Un lot « Émis » ne repart pas.
- **Observatoire statistique (OBS_CNG)** : le 7 du mois (22:35, fichier à 23:30), les trois derniers mois. Les chiffres viennent des requêtes de RIG v2, propres à chaque greffe (`v2.CNG_REQUETES`), jouées telles quelles sur les tables neuves.
  Une requête en échec laisse sa balise vide, comme chez RIG v2 ; la V3 le dit en plus au journal.

**Rejouer la preuve** : `EchangesCheck.exe --reponse-surveillances` et `--observatoire` (`RIGV2_SOURCES` = les sources de RIG v2 ; `RIGV3_GRAINE` choisit le tirage).

Dans la version 2026.6.6, la réponse part dans le fichier du soir à Experian, avec les nantissements : section « L'envoi du soir à Experian » plus bas. Là où cet envoi est allumé, laisser `Echanges:ReponseSurveillances` éteint. Écart nommé : L'annulation d'une transmission n'est pas reprise : seule la console d'administration
de RIG v2 l'offre, jamais l'écran de l'agent, et son lien est vide sur les 6 691 lots. Écart voulu : un accusé qui rejette plusieurs greffes les signale tous (RIG v2 ne lit que le premier). Repris tel quel : `radiation_office_2` reçoit la valeur de `ro_b_123_130`.

**Mise en service** : `Echanges:ReponseSurveillances` et `Echanges:ObservatoireActivite`, chacun avec `:Greffes` (vide = éteint) et `:Heure` ; l'observatoire a aussi `:Jour`, `:HeureFichier`, le schéma du partenaire et le dossier des accusés.

## Interconnexion des juridictions (lot 18 du plan-30d57fd7, 30/12/2026)

Chaque soir à 19 h (heure du greffe), les affaires, les procédures collectives, les dépôts, les audiences, les audiences supprimées et les listes « à envoyer » partent au partenaire : un flux XML par ligne, gardé dans
`edi.FluxSortant`, puis un fichier texte par code, relu des flux gardés. **Éteint par défaut** ; aucun envoi réel n'a été fait.

**Mise en service** : `Exploitation:InterconnexionJuridictions:Greffes` (vide = éteint), `:Heure` (19:00) ; la remise au partenaire suit les réglages communs du transport de fichiers. Un passage est noté dans `soc.PassageTraitement` et reprend s'il est coupé.

**La preuve** (greffe 3801, tirage au sort, graine « lot18 » ; la requête du tirage est écrite par le banc) : RIG v2 2026.6.5 compilé tel quel contre la V3, sur les mêmes lignes ; XML, référence, marques laissées en base, fichier et rejeu.

| Extraction | Cas sans écart | RIG v2 déclare |
|---|---|---|
| INTERJCT_AFFAIRE | 60 sur 60 | rien |
| INTERJCT_AUDIENCE | 60 sur 60 | 98 codes sales de RIG_DEV (« Audie », « audience i ») |
| INTERJCT_AFFAIRE_PC | 60 sur 60 | 16 courriels d'anomalie de saisie, sans destinataire |
| INTERJCT_AFFAIRE_DEP | 60 sur 60 | rien |
| INTERJCT_PARAJUD | 138 codes sur 138 | rien |
| INTERJCT_AUDIENC_SUP | 60 sur 60 | rien |
| INTERJCT_AFFAIRE_PRV, _DPR (préventions) | 60 sur 60 chacune | rien |

Un soir complet : 1 304 flux, six fichiers, 56 s ; rejoué, rien ne repart. Rejouer : `EchangesCheck.exe --interjct <AFFAIRE, AUDIENCE…> 60` et `--interjct SOIR 300` (`RIGV2_SOURCES` = les sources 2026.6.5, `RIGV3_GRAINE` choisit le tirage).

Cas préparés dans la copie d'essai, faute de lignes à envoyer dans RIG_DEV : la procédure (ou la prévention) d'un dépôt y est dite déjà partie (2 dépôts seulement sur 486 remplissaient la condition) ; les audiences supprimées, les dépôts de prévention et huit codes par liste y sont remis à envoyer.

Les sources du commit de référence ae2c2f5fe et de la version livrée 2026.6.5 ont le même code : seuls trois fichiers de projet diffèrent.

Écarts nommés :
- les préventions et leurs dépôts sont extraits mais ne partent pas le soir : RIG v2 n'en a jamais envoyé ;
- RIG v2 renvoie une ligne remise à envoyer même si son contenu n'a pas changé ; la V3 ne prépare pas deux fois un contenu identique ;
- un contenu identique ne repart pas une seconde fois le même soir ;
- la V3 n'écrit que ses marques d'envoi, RIG v2 réenregistre toute la ligne ; à égalité de tri, l'identifiant départage ;
- un dossier dont le numéro n'a pas d'année fait échouer RIG v2 ; la V3 laisse le champ vide ;
- la liste J32 et les libellés du site, vides au greffe 3801, ne sont pas repris.

### Ce qu'un agent modifie après l'envoi (lot 29 du plan-30d57fd7, 02/01/2027)

Une audience, une affaire ou une procédure modifiée dans la V3 repart le soir, comme par les déclencheurs et les Sauve() de RIG v2 2026.6.6. Une prévention ou un dépôt modifié ne repart pas : RIG v2 ne les envoie
qu'à leur création. La règle est à un seul endroit (`Serveur/Socle/EcransGeneres/RemiseAEnvoyer.cs`), appelée par la porte d'écriture des écrans. Chaque écriture, avec sa règle : [ecritures-renvoyees.md](ecritures-renvoyees.md).

**La preuve** : `EchangesCheck --interjct SOIR` modifie par les vrais gestes des écrans des lignes déjà parties, puis rejoue le soir ; `EchangesCheck --renvoi`, sans base, confronte la liste au code.

**Les listes de codes, juges, parquetiers et greffiers** : RIG v2 les remet à envoyer par des déclencheurs ; la V3 compare le libellé à celui du dernier envoi (`edi.EnvoiListe`), ce qui suffit : rien d'autre ne part.

**Les autres envois du soir** :
- inscriptions (T_INSCRIPTION_MAJ_ETAT_TRANSMISSION) : refait par le lot 28 (`SuretesRcs.AEnvoyerAsync`) ;
- Kbis des inscrits : refait dès qu'une demande est validée, sans déclencheur dans RIG v2 non plus ; non-inscrits : par la marque Infogreffe de la procédure, remise par la même porte ;
- registre, dépôts, actes et exercices (T_DOSSIER_RCS_, T_DEPOT_RCS_, T_ACTE_DEPOSE_, T_EXERCICE_ et T_PROCEDURE_COLLECTIVE_MAJ_ETAT_TRANSMISSION) : **non repris**. Ils ne servent qu'à l'ancien fichier Serpent des dossiers, produit par un programme VB6
  (`VB6/Amitransgreffe/ProducteurSerpent`) que la V3 n'a pas refait ;
- mentions (T_MENTION_OBSERVATION_ARTICLE60_A_ENVOYER) : **non repris** ; dans les sources de RIG v2, aucun programme ne lit cette marque.

## Hypothèques maritimes (lot 19 du plan-30d57fd7, 31/12/2026)

**Ce que l'agent voit.** « Inscriptions d'endettement », type Q : une étape « Navire » (nom, numéro d'enregistrement, port, registre, jauge, copropriétaires dont les parts font 100). Saisir, corriger ou radier
remet l'inscription à envoyer (`rcs.EnvoiHypothequeMaritime`, l'INEDT_ETAT_TRAITEMENT de RIG v2). Elle ne se radie pas tant que le portail ne lui a pas donné son numéro.

**La preuve.** Contre le code de RIG v2 compilé tel quel (`tests/EchangesCheck/OracleV2/OracleMaritime.proj`) : `EchangesCheck --maritime` refait les 227 radiations gardées, les créations et la modification encore gardées, et des
inscriptions fabriquées ; `tests/EcransGeneresBaseCheck/ChaineMaritime.cs` saisit, corrige et radie la même inscription par l'écran et compare ses trois envois à l'octet.

**Réglages** : `Echanges:HypothequesMaritimes:Greffes` (vide = éteint), puis `:Envoyer` = « oui » pour appeler le portail, `:Adresse`, les quatre `:Chemin…`, et `:<greffe>:Identifiant` et `:MotDePasse` (**secrets** : coffre de configuration).

Écarts nommés :
- la suppression ne part pas : RIG v2 n'a jamais écrit la requête qui choisit les inscriptions à supprimer, et aucun envoi n'existe ;
- HypothequesMaritimesMig n'est pas repris : c'est la reprise du stock d'un greffe, jouée une fois ;
- après une réponse perdue, la V3 cherche l'hypothèque au portail avant de la renvoyer ; RIG v2 la renvoyait.

## Notifications européennes (BRIS) (lot 19 du plan-30d57fd7, 31/12/2026)

**Ce que l'agent voit.** Une demande « Notification BRIS - … », rangée au dossier que l'EUID désigne, avec la notification et son document. Il la valide ou la refuse avec un motif, comme toute demande : la réponse se prépare au passage suivant.

**La preuve** (`EchangesCheck --bris`), contre le code de RIG v2 compilé tel quel (`tests/EchangesCheck/OracleV2/OracleBris.proj`) :

| Ce qui est comparé | Résultat |
|---|---|
| messages dont la base des échanges garde encore le contenu | 2 sur 2 reçus et intégrés |
| messages reçus depuis 09/2024 (type et référence seuls gardés) | 107 sur 107 d'un type connu |
| document de synthèse, notifications fabriquées et variantes | 512 sur 512 |
| enveloppes et réponses, à l'octet | 30 sur 30 |
| accusé de réception gardé | 1 sur 1, à l'octet et au nom près |
| demandes du greffe 3801 | 10 sur 11 |
| réponses du greffe 3801 | 11 sur 11 |

**Réglages** : `Echanges:Bris:Greffes` (vide = éteint), `:DossierReception`, `:DossierSchemas`, `:Destinataire`, `:IdfCft`, et `:<greffe>:CodeClient` et `:CodeAbonne`.

Écarts nommés :
- la onzième demande de 3801 ne se compare pas : le dossier était radié depuis 2020, ni RIG v2 ni la V3 ne le retrouvent par l'EUID ; son titre portait le nom lu dans le message, qui n'est plus gardé, et son numéro a été posé ensuite par l'agent ;
- le nom d'une société demandé au service SearchLed pour un changement d'identifiant n'est pas repris (3 messages en deux ans) : la demande porte l'EUID ;
- un dossier dont deux établissements portent le même EUID est retrouvé ; RIG v2 le comptait deux fois et ne le retenait pas.

## Coffre-fort électronique (lot 20 du plan-30d57fd7, 31/12/2026)

**Ce que l'agent voit.** L'écran « Coffre-fort » donne pour chaque dépôt son état, ses dates d'envoi et de réception et le motif d'un refus du portail ; « À transmettre » montre les ordonnances, jugements et courriers qui
n'ont pas de dépôt, « Transmettre » en crée. Partout ailleurs, l'édition d'un destinataire qui a un coffre y part au lieu de s'imprimer.

**Ce qui crée un dépôt.** RIG v2 n'écrit DEMAT_CFEC qu'à deux endroits : l'envoi, pour chaque édition cochée « envoi au coffre », et le bouton « Transmettre ». Les gestes qui cochent, et ce qu'ils ont créé dans RIG_DEV depuis 2024 :

| Geste de RIG v2 | Dépôts | Dans la V3 | Preuve |
|---|---|---|---|
| ORDOSIGN, ordonnances signées en masse | 37 945 | `Serveur/Socle/EcransGeneres/EcrivainOrdonnancesASigner.cs` | tirage au sort (`tirages-lot33.md`) |
| EPENATTENTE, publicités en attente | 27 337 | `Serveur/Socle/EcransGeneres/EditionsLegalesV2.cs` | demandes tirées, rejouées sans écart |
| DEPPCM, EJC, DEPPR, EPR : certificats de dépôt | 13 833 | `Serveur/Socle/EcransGeneres/EcrivainDepotsPcEnMasse.cs`, `Serveur/Socle/EcransGeneres/DepotsPcV2.cs`, `Serveur/Socle/EcransGeneres/DepotsInstanceV2.cs` | bancs EcransGeneresBase |
| MPC, MPCS, MODPR, MODIPR : procédure collective | 14 245 | `Serveur/Socle/EcransGeneres/EditionsEvenementV2.cs`, `Serveur/Socle/EcransGeneres/CourrierJudiciairePcV2.cs` | tirage au sort (MPC) |
| EF, EMC, MJUD, MJUDS, OTPG, CJUD : événements et audiences | 5 360 | `Serveur/Socle/EcransGeneres/EditionsEvenementV2.cs` | tirage au sort (MJUDS) |
| DCOFFRE, dépôts reçus au coffre | 1 826 | `Serveur/Socle/EcransGeneres/EcrivainDepotsCoffre.cs` | tirage au sort |
| « Transmettre » de l'écran Coffre-fort | 1 650 | `Serveur/Socle/EcransMain/TransmissionCoffreFort.cs` | 59 sur 59, colonne à colonne |
| INTCREA, créances reçues | 1 404 | `Serveur/Socle/EcransGeneres/CreancesPcV2.cs` | tirage au sort |
| REDA, REDAPR : expédition, copie, grosse, impression légale | 1 178 | `Serveur/Socle/EcransMain/MinuteRedaction.cs` | **manquait** ; **fait** le 31/12 : 20 demandes tirées au sort (graine `lot20-`, HASHBYTES), 50 éditions au coffre ; 7 destinataires ne sont plus dans l'affaire, 43 rejouées, 25 identiques colonne à colonne. Les 18 autres : 14 ne diffèrent que par la fiche du destinataire, modifiée depuis dans RIG v2 (nom du procureur, adresse, courriel) ; 4 ont la nature « COURRIER » au lieu de celle de la décision, parce que l'agent avait ajouté le destinataire lui-même au tableau (`TreeViewDestinataire.cs:1876`) ou que le type de décision n'en a pas (`EnvoiCoffreFort.cs:68`, repris à la création du dépôt). `rejouer-redaction`, `Outils/Repetition/RejouerRedaction.cs` |
| GCONV, convocations | 778 | `Serveur/Socle/EcransGeneres/EcrivainConvocations.cs` | bancs EcransGeneresBase |
| IMPLEG, impression légale d'une audience | 29 | `Serveur/Socle/EcransGeneres/EcrivainImpressionLegale.cs` | tirage au sort |

Le code de RIG v2 coche aussi dans le plumitif (PREAUD), GESTBOD, RECH_LET, ROFSURV et la livraison d'audience : aucun dépôt depuis 2024, pas repris.

**La preuve** (`EchangesCheck --cfec`) ; le tirage se rejoue (SHA-256 de « lot20 » et de l'identifiant) :

| Ce qui est comparé à RIG v2 | Résultat |
|---|---|
| dépôts du 3801 tirés au sort : jugements, ordonnances, courriers, certificats, pièces numérisées | 74 sur 75 |
| tous les flux gardés, à l'octet | 264 sur 267 |
| dépôts créés depuis les éditions, colonne à colonne, second passage sans doublon | 64 sur 64 |
| circuit complet, deux fois : compte rendu, avis d'envoi, avis de réception | états et dates égaux |
| liste « À transmettre » | 60 sur 62, aucune de trop |
| « Transmettre » | 59 sur 59 |

**Réglages** : `Echanges:CoffreFort:Greffes` (vide = éteint), `:DossierReception`, `:DossierSchemas`, `:Destinataire`, `:IdfCft`, et `:<greffe>:CodeClient`, `:CodeAbonne`, `:CodeGreffeExtelia`. Le fichier est posé dans le dossier
de sortie ; il ne part que si le transport de fichiers est allumé.

Écarts nommés :
- quatre fichiers (194250, 194254, 194407, 194510) diffèrent par une donnée de l'affaire corrigée depuis l'envoi ;
- deux décisions (117530, 117535) manquent à « À transmettre » : la mission de l'adjoint est finie depuis ;
- une base déjà importée n'a rien dans « À transmettre » avant son prochain import, qui remplit les destinataires ;
- Rédaction : l'agent coche les destinataires avant l'édition, RIG v2 les choisissait après, dans le tableau des éditions.

## L'envoi du soir à Experian et ses rejets (lot 28 du plan-30d57fd7, 01/01/2027)

Chaque soir (21 h), un fichier par greffe, dans cet ordre (RIG v2 2026.6.6, `Edi/DLL/EdiMetier/EdiSerpent`) :

1. **Les débiteurs orphelins** : un numéro que plus aucune inscription ne porte part une fois, « DEBITEUR RAPPROCHE ».
2. **La préparation** : les inscriptions en erreur (MZ, MT) repassent à transmettre (M) ; un nouveau débiteur reçoit son numéro.
3. **Les dossiers** : un par débiteur qui a une inscription à transmettre, avec toutes ses inscriptions. Elles passent « transmise » (G), ou en erreur (MZ) quand leurs mentions débordent comme dans RIG v2.
4. **La clôture** : radiée ou périmée, l'inscription passe F.
5. **Les surveillances** validées : les lignes de la réponse déjà portée, reprises telles quelles.
6. **Le fichier** : enveloppe, compteurs, numéro d'envoi.

**Ce qui fait partir une inscription** : l'inscrire, la corriger, la mentionner, la renouveler ou la radier dans la V3 pose M (`SuretesRcs.AEnvoyerAsync`).

**Le retour** : chaque erreur du compte rendu d'Experian devient un rejet, rattaché à son débiteur et, si la ligne refusée la désigne, à son inscription. L'agent le traite dans « Rejets Serpent » (PROC_RSERP).

**Preuve** : `EchangesCheck.exe --envoi-experian` (le code de RIG v2 compilé tel quel ; `RIGV3_GRAINE` rejoue un tirage) : fichier égal à l'octet au code de RIG v2 2026.6.6, à l'ordre des surveillances d'un lot près (RIG v2 ne les trie pas), pour deux greffes : 3801 (261 débiteurs tirés au sort, 322 inscriptions, 24 lots, 745 200 octets) et 6901 (277 débiteurs, 273 inscriptions, 24 lots, 399 492 octets) ; flux, états F, G, MZ et numéros égaux, second passage égal, coupure puis reprise sans doublon, compte rendu de 55 et 52 rejets lu pareil.

**Écarts voulus** : le mot de passe de transmission est un réglage (RIG v2 l'a dans son code) ; un compte rendu déposé deux fois n'est lu qu'une fois ; l'envoi est refusé si aucun débiteur n'est relié à son numéro, car tous partiraient comme disparus ; un type de voie part écrit comme dans sa liste (« AV » pour « Av », environ 160 adresses de RIG_DEV), car l'import l'écrit ainsi.
**Écart nommé** : l'alerte « Rejets Serpent à traiter » de la page Endettement de RIG v2 n'est pas reprise ; l'écran s'ouvre par le menu.

**Mise en service** (éteint par défaut), greffe par greffe :

- refaire l'import des domaines `rcs` et `edi` : il relie les débiteurs à leur numéro et reprend l'état d'envoi ;
- `Echanges:EnvoiExperian:Greffes`, `:Heure`, `:Mode` (GR0 production, GR1 essai), `:MotDePasse` (jamais dans Git) et `:DernierNumero`, le dernier numéro d'envoi de RIG v2 ;
- `Echanges:RejetsExperian:Greffes` et `:DossierReception` ;
- arrêter l'envoi de RIG v2 pour ce greffe le même jour, et laisser `Echanges:ReponseSurveillances` éteint : ses lots partent ici.
