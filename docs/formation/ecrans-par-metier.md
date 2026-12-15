<!-- FICHIER GENERE par tests/SoclePassageCheck (SupportsFormation.cs) a partir des ecrans de la V3 : ne pas modifier a la main. Regenerer : RIGV3_ECRIRE_FORMATION=1 .\tests.ps1 SoclePassage -->

# Les écrans de la V3, métier par métier (SOC-026)

Ce que l'agent trouve dans la V3 pour son métier : les écrans de ses opérations (le menu de gauche), puis ceux
qu'aucune opération ne range, qu'il ouvre par la recherche (Ctrl K).
« dans la V3 » : l'écran est construit ; « a venir » : son écran arrive avec son domaine.
Le code entre guillemets inversés est celui de la procédure de RIG V2 : c'est le même écran, l'agent le reconnaît.

## RCS — 24 entrée(s) propres au métier

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
| Formalités | Commandes web | traiter les commandes recues | `PROC_COMMANDES_WEB` | dans la V3 |
| Formalités | Ouvrir un dossier | une societe arrive au registre | `OUVERTURE_DOSSIER` | dans la V3 |
| Formalités | Mentions en marge | MMA du registre | `PROC_MMA` | a venir |
| Formalités | Édition interne d'un Kbis | extrait Kbis a usage interne | `PROC_XEX` | a venir |
| Dossiers RCS | Dossier RCS | voir un dossier du registre | `PROC_VDOSSIER` | a venir |
| Dossiers RCS | Diligences RCS | les diligences d'un dossier | `PROC_MDIL` | a venir |
| DCA | Comptes annuels | deposer les comptes de l'exercice | `PROC_DCA` | a venir |
| DCA | Relances comptes annuels | DCA en retard | `PROC_DCA_RELANCE` | a venir |
| DCA | Injonctions comptes annuels | passer a l'injonction | `PROC_DCA_INJ` | a venir |
| DCA | Bilans en rejet | comptes annuels refuses | `PROC_REJETS_BILANS` | a venir |
| DCA | Chiffres d'un dossier | donnees financieres RCS | `PROC_VCHIFFRES` | a venir |
| DBE | Depots beneficiaires | actes BEN | `PROC_DASBEN` | a venir |
| DBE | Relances beneficiaires | DBE en retard | `PROC_DBE_RELANCE` | a venir |
| DBE | Injonctions beneficiaires | injonction DBE | `PROC_DBE_INJ` | a venir |
| DBE | Rappels RBE | registre des beneficiaires | `PROC_SRBE_RAPPEL` | a venir |
| DBE | Divergences BEN | alertes de coherence | `PROC_DBEN_ALERT` | a venir |
| DBE | Beneficiaires d'un dossier | les BE d'une societe | `PROC_BE` | a venir |
| DBE | Rechercher un beneficiaire | consultation BEN | `PROC_BEN` | a venir |
| DAS | Depots d'actes RCS | actes deposes au registre | `PROC_DAS` | a venir |
| DAS | Retention d'actes | actes retenus au depot | `PROC_ACTRET` | a venir |
| DAS | Actes rejetes | rejets Infogreffe | `PROC_ACTREJ` | a venir |
| DAS | Actes web non transmis | commandes web bloquees avant la GED | `PROC_ACTREJ_CMD_WEB` | a venir |
| Suivis | Requetes metier | executer une requete preparee | `PROC_REQUETES` | a venir |
| Recherche (Ctrl K) | Messagerie | les envois automatiques | `PROC_GESTEMAIL` | dans la V3 |

## Judiciaire — 33 entrée(s) propres au métier

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
| Affaires | Dossier judiciaire | instance, PC ou prevention | `PROC_VJUD` | a venir |
| Affaires | Correction d'instance | corriger une instance existante | `PROC_XAFF` | a venir |
| Affaires | Enrolement judiciaire | mettre l'affaire au role | `PROC_CJUD` | dans la V3 |
| Affaires | Instance judiciaire | corriger une instance | `PROC_MJUD` | a venir |
| Affaires | Mesure provisoire | inscrire une mesure en instance | `PROC_MESIN` | a venir |
| Affaires | Documents judiciaires | la GED du judiciaire | `PROC_GEDJUD` | dans la V3 |
| Audiences | Roles et cabinets | organiser les audiences a venir | `PROC_GESTAUDS` | dans la V3 |
| Audiences | Composition | qui siege ce jour-la | `PROC_COMPO` | a venir |
| Audiences | Preparation d'audience | plumitif avant l'audience | `PROC_PREAUD` | a venir |
| Audiences | Convocations | convoquer les parties | `PROC_GCONV` | a venir |
| Audiences | Mise au point chambres | audiences de cabinet | `PROC_MPCS` | a venir |
| Audiences | Retour d'audience | saisir ce qui a ete dit | `PROC_RETAUD` | a venir |
| Audiences | Deliberes | ce qui reste a rendre | `PROC_LISTE_DELIBERES` | a venir |
| Audiences | Audiences | les dates qui approchent | `PROC_AUDIENCE` | dans la V3 |
| Décisions | Redaction | ecrire une decision | `PROC_REDA` | dans la V3 |
| Décisions | Rédaction en masse | rédiger un lot de décisions | `PROC_REDA_MASSE` | a venir |
| Décisions | Destinataires | a qui part la decision | `PROC_DEST_REDA` | a venir |
| Décisions | Signature électronique | signer les décisions | `PROC_SIGNJUD` | a venir |
| Décisions | Ordonnances à signer | la pile à signer | `PROC_ORDOSIGN` | a venir |
| Procédures collectives | Nouvelle proc. collective | PC ou prevention | `PROC_NPC` | a venir |
| Procédures collectives | Depots d'evenement PC | evenement de PC ou prevention | `PROC_DEP` | a venir |
| Procédures collectives | Depots PC en masse | traiter un lot de depots | `PROC_DEPPCM` | a venir |
| Procédures collectives | Procedure collective | corriger une PC ou prevention | `PROC_MPC` | a venir |
| Procédures collectives | Integrer des creances | reprise en lot | `PROC_INTEGCREANCE` | a venir |
| Injonctions de payer | Injonction de payer | creer une IP | `PROC_IPE` | a venir |
| Injonctions de payer | Injonctions de payer | les IP en attente | `PROC_SURVIP` | a venir |
| Injonctions de payer | Suivi des injonctions de payer | signification, opposition, provision | `PROC_IPSUIVI` | a venir |
| Suivis | Suivi dematerialisation | ce qui est parti au JAL/BODACC | `PROC_SDEMATJUD` | a venir |
| Suivis | Requetes metier | executer une requete preparee | `PROC_REQUETES` | a venir |
| Recherche (Ctrl K) | Depots au tribunal | les depots judiciaires | `PROC_DEPOTJUD` | dans la V3 |
| Recherche (Ctrl K) | Modifier une creance | corriger une declaration | `PROC_MODCREANCE` | a venir |
| Recherche (Ctrl K) | Acteurs judiciaires | juges, parquet, intervenants | `PROC_ACTEUR_JUD` | dans la V3 |
| Recherche (Ctrl K) | Messagerie | les envois automatiques | `PROC_GESTEMAIL` | dans la V3 |

## Endettement (injonctions, creances) — 14 entrée(s) propres au métier

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
| Formalités | Commandes web | traiter les commandes recues | `PROC_COMMANDES_WEB` | dans la V3 |
| DCA | Relances comptes annuels | DCA en retard | `PROC_DCA_RELANCE` | a venir |
| DCA | Injonctions comptes annuels | passer a l'injonction | `PROC_DCA_INJ` | a venir |
| DBE | Relances beneficiaires | DBE en retard | `PROC_DBE_RELANCE` | a venir |
| DBE | Injonctions beneficiaires | injonction DBE | `PROC_DBE_INJ` | a venir |
| DBE | Rappels RBE | registre des beneficiaires | `PROC_SRBE_RAPPEL` | a venir |
| DAS | Retention d'actes | actes retenus au depot | `PROC_ACTRET` | a venir |
| DAS | Actes rejetes | rejets Infogreffe | `PROC_ACTREJ` | a venir |
| DAS | Actes web non transmis | commandes web bloquees avant la GED | `PROC_ACTREJ_CMD_WEB` | a venir |
| Procédures collectives | Integrer des creances | reprise en lot | `PROC_INTEGCREANCE` | a venir |
| Injonctions de payer | Injonction de payer | creer une IP | `PROC_IPE` | a venir |
| Injonctions de payer | Injonctions de payer | les IP en attente | `PROC_SURVIP` | a venir |
| Injonctions de payer | Suivi des injonctions de payer | signification, opposition, provision | `PROC_IPSUIVI` | a venir |
| Recherche (Ctrl K) | Modifier une creance | corriger une declaration | `PROC_MODCREANCE` | a venir |

## Tous les métiers — 43 entrée(s) communes (courrier, documents, comptabilité, réglages)

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
| Formalités | Demandes recues | ce qu'on attend de moi | `PROC_DEMANDE` | dans la V3 |
| Formalités | Immatriculation d'une société | une société naît au registre | `PROC_IMMAT` | a venir |
| Dossiers RCS | Modification d'une société | dirigeants, siège, capital | `PROC_MB1` | a venir |
| DAS | Actes numerises | ce que le scanner a produit | `PROC_ACTES_NUM` | dans la V3 |
| Surveillances | Console des surveillances | relancer et enjoindre par lot | `PROC_SURV` | a venir |
| Surveillances | Retour de notification démat | LRAR électroniques revenus | `PROC_RNSURVDEMAT` | a venir |
| Surveillances | Correction du casier judiciaire | rejets du casier national | `PROC_CJRECT` | a venir |
| Affaires | Tribunal digital | ce qui vient du portail | `PROC_VTRID` | a venir |
| Décisions | Éditions différées | ce qui partira plus tard | `PROC_EDT_DIFF` | a venir |
| Procédures collectives | Cloture | fermer une affaire terminee | `PROC_CLOT` | dans la V3 |
| Injonctions de payer | Inscriptions d'endettement | saisir une inscription ou un lot | `PROC_CINS` | a venir |
| Suivis | Notifications | echanges entre greffes | `PROC_VNOTIF` | a venir |
| Suivis | Demandes FNIG | alimenter le fichier des interdits | `PROC_FNIG` | a venir |
| Suivis | Retours LRAR | accuses de reception | `PROC_RETOURLRAR` | a venir |
| Suivis | Coffre-fort | les pieces mises a l'abri | `PROC_COFFRE_FORT` | dans la V3 |
| Tarifs | Articles tarifaires | prix et TVA de chaque article | `PROC_ARTICLE` | a venir |
| Tarifs | Catégories d'articles | les categories des articles | `PROC_ARTCAT` | a venir |
| Tarifs | Groupes d'articles | TVA et compte de vente des articles | `PROC_ARTGROUPE` | a venir |
| Tarifs | Charges | BODACC, INPI et debours | `PROC_ARTGESTION2` | a venir |
| Tarifs | Taux de TVA | les taux et leurs comptes | `PROC_ARTTVA` | a venir |
| Tarifs | Édition des tarifs | le tarif en vigueur, prix TTC | `PROC_ARTEDITTARIF` | a venir |
| Expresso | Modes de paiement | codes, types et banques | `PROC_GESTMODEPAIEMENT` | a venir |
| Expresso | Paramètres du greffe | rompus, Trésor, RIB, lettres-chèques | `PROC_PARAM` | a venir |
| Expresso | Facturation Expresso | les parametres de facturation | `PROC_PARAMEXPRESSO` | a venir |
| Expresso | Droits Expresso | les menus d'Expresso de chaque compte | `PROC_GESTDROITSEXP` | a venir |
| Clients | Clients en compte | la liste et la fiche des clients | `PROC_GCLIENT` | a venir |
| Clients | Balance des clients | le solde de chaque client en compte | `PROC_CLIBALANCE` | a venir |
| Clients | Relevé de compte | les relevés des clients en compte | `PROC_RELCLI` | a venir |
| Clients | Factures impayées | relancer les factures par lot | `PROC_FIMP` | a venir |
| Clients | Tiers payeurs | les payeurs principaux | `PROC_GESTTIERSPAYEURS` | a venir |
| Recherche (Ctrl K) | Courrier du jour | le papier entre ce matin | `PROC_ARRIVEE` | dans la V3 |
| Recherche (Ctrl K) | Requisitions | commander des documents | `PROC_REQUI` | dans la V3 |
| Recherche (Ctrl K) | Documents de l'affaire | la GED de l'affaire | `PROC_DOC_DEMAT` | dans la V3 |
| Recherche (Ctrl K) | Controle des scans | verifier avant de valider | `PROC_CONTROLE_VIDIGED` | dans la V3 |
| Recherche (Ctrl K) | Fiches en conflit | modifiees dans les deux RIG | `PROC_FICHES_CONFLIT` | dans la V3 |
| Recherche (Ctrl K) | Archivage | archiver ou radier | `PROC_ARCHIRAD` | dans la V3 |
| Recherche (Ctrl K) | Factures | ce qui est du | `PROC_FACTURE` | dans la V3 |
| Recherche (Ctrl K) | Encaissements | ce qui est rentre | `PROC_ENCAISS` | dans la V3 |
| Recherche (Ctrl K) | Fiche client | le detail d'un client | `PROC_FCLIENT` | dans la V3 |
| Recherche (Ctrl K) | Actualites | les messages de l'accueil | `PROC_ACTUALITES` | dans la V3 |
| Recherche (Ctrl K) | Premiers pas | les gestes principaux de la V3 | `PROC_PREMIERS_PAS` | dans la V3 |
| Recherche (Ctrl K) | Ancienne touche, nouvelle touche | les raccourcis de l'ancien RIG | `PROC_TOUCHES` | dans la V3 |
| Recherche (Ctrl K) | Paramètres | le scanner de l'agent | `PROC_PARAMETRES` | dans la V3 |
