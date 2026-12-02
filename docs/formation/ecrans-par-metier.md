<!-- FICHIER GENERE par tests/SoclePassageCheck (SupportsFormation.cs) a partir des ecrans de la V3 : ne pas modifier a la main. Regenerer : RIGV3_ECRIRE_FORMATION=1 .\tests.ps1 SoclePassage -->

# Les écrans de la V3, métier par métier (SOC-026)

Ce que l'agent trouve dans la V3 pour son métier : les écrans de ses opérations (le menu de gauche), puis ceux
qu'aucune opération ne range, qu'il ouvre par la recherche (Ctrl K).
« dans la V3 » : l'écran est construit ; « a venir » : son écran arrive avec son domaine.
Le code entre guillemets inversés est celui de la procédure de RIG V2 : c'est le même écran, l'agent le reconnaît.

## RCS — 41 entrée(s) propres au métier

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
| Formalités | Ouvrir un dossier | une societe arrive au registre | `OUVERTURE_DOSSIER` | dans la V3 |
| Formalités | Dossier RCS | voir un dossier du registre | `PROC_VDOSSIER` | a venir |
| Formalités | Mentions en marge | MMA du registre | `PROC_MMA` | a venir |
| Formalités | Diligences RCS | les diligences d'un dossier | `PROC_MDIL` | a venir |
| Formalités | Édition interne d'un Kbis | extrait Kbis a usage interne | `PROC_XEX` | a venir |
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
| Recherche (Ctrl K) | Nouvelle formalite | ouvrir une procedure collective | `PROC_NF` | a venir |
| Recherche (Ctrl K) | Ordonnance d'enrolement | ordonnance RCS | `PROC_CORDJRCS` | a venir |
| Recherche (Ctrl K) | Commandes web | traiter les commandes recues | `PROC_COMMANDES_WEB` | dans la V3 |
| Recherche (Ctrl K) | Tarifs | articles tarifaires RCS | `PROC_TARIFS` | a venir |
| Recherche (Ctrl K) | Radiations d'office | relances expirees, lettre au procureur | `PROC_ROFSURVEILLANCES` | a venir |
| Recherche (Ctrl K) | Kbis XML rejetes | erreurs bloquantes et avertissements | `PROC_REJETSKBISXML` | a venir |
| Recherche (Ctrl K) | Reversements INPI | ce qui part a l'INPI | `PROC_INPIPAY` | a venir |
| Recherche (Ctrl K) | Formalites INPI | paiements en attente | `PROC_GINPI` | a venir |
| Recherche (Ctrl K) | Non-inscrits | creer une personne hors registre | `PROC_CNI` | a venir |
| Recherche (Ctrl K) | Tables de reference | les codes du greffe | `PROC_GTABREF` | a venir |
| Recherche (Ctrl K) | Natures de document | typologie de la GED | `PROC_GED_NATURE_DOC` | a venir |
| Recherche (Ctrl K) | Messagerie | les envois automatiques | `PROC_GESTEMAIL` | dans la V3 |
| Recherche (Ctrl K) | Banques | les comptes du greffe | `PROC_GESTBANQ` | dans la V3 |
| Recherche (Ctrl K) | Facturation Expresso | parametrage de la facturation | `PROC_PARAMEXPRESSO` | a venir |
| Recherche (Ctrl K) | Listes Excel | parametrage des exports | `PROC_PARAM_LISTEEXCEL` | a venir |
| Recherche (Ctrl K) | Analyse IA | controle des formalites INPI | `PROC_IA` | a venir |
| Recherche (Ctrl K) | Retours CFE-NET | traitement des retours XML | `PROC_CFENET_RET` | a venir |
| Recherche (Ctrl K) | Bornes d'accueil | les kiosques KBIS | `PROC_BORNE` | a venir |
| Recherche (Ctrl K) | Imprimantes du greffe | lots, bacs et pilotes | `PROC_IMP_WIN` | a venir |

## Judiciaire — 71 entrée(s) propres au métier

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
| Affaires | Dossier judiciaire | instance, PC ou prevention | `PROC_VJUD` | a venir |
| Affaires | Nouvelle instance | saisir une affaire judiciaire | `PROC_XAFF` | a venir |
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
| Décisions | Redaction en masse | rediger un lot de decisions | `PROC_REDA_MASSE` | a venir |
| Décisions | Destinataires | a qui part la decision | `PROC_DEST_REDA` | a venir |
| Décisions | Signature electronique | signer les decisions | `PROC_SIGNJUD` | a venir |
| Décisions | Ordonnances a signer | la pile a signer | `PROC_ORDOSIGN` | a venir |
| Procédures collectives | Nouvelle proc. collective | PC ou prevention | `PROC_NPC` | a venir |
| Procédures collectives | Depots d'evenement PC | evenement de PC ou prevention | `PROC_DEP` | a venir |
| Procédures collectives | Depots PC en masse | traiter un lot de depots | `PROC_DEPPCM` | a venir |
| Procédures collectives | Procedure collective | corriger une PC ou prevention | `PROC_MPC` | a venir |
| Procédures collectives | Integrer des creances | reprise en lot | `PROC_INTEGCREANCE` | a venir |
| Injonctions de payer | Injonction de payer | creer une IP | `PROC_IPE` | a venir |
| Injonctions de payer | Injonctions de payer | les IP en attente | `PROC_SURVIP` | a venir |
| Injonctions de payer | Suivi des preventions | les IP de prevention | `PROC_IPSUIVI` | a venir |
| Suivis | Suivi dematerialisation | ce qui est parti au JAL/BODACC | `PROC_SDEMATJUD` | a venir |
| Suivis | Requetes metier | executer une requete preparee | `PROC_REQUETES` | a venir |
| Recherche (Ctrl K) | Jonction d'instances | joindre deux affaires | `PROC_JOIN` | a venir |
| Recherche (Ctrl K) | Depots au tribunal | les depots judiciaires | `PROC_DEPOTJUD` | dans la V3 |
| Recherche (Ctrl K) | Registres judiciaires | les registres du greffe | `PROC_REGJUD` | a venir |
| Recherche (Ctrl K) | Navires | recherche de bateaux | `PROC_RECHERCHE_BATEAU` | a venir |
| Recherche (Ctrl K) | Mots directeurs | qualification judiciaire | `PROC_MDJUD` | a venir |
| Recherche (Ctrl K) | Repertoire | corriger le repertoire | `PROC_MODIF_REPER` | a venir |
| Recherche (Ctrl K) | Parties d'une instance | qui s'oppose a qui | `PROC_PARTIES` | a venir |
| Recherche (Ctrl K) | Liens entre PC | rattacher ou detacher | `PROC_XLIEN` | a venir |
| Recherche (Ctrl K) | Supprimer une instance | et rendre les numeros | `PROC_XXAFF` | a venir |
| Recherche (Ctrl K) | Liberer une affaire | rendre la main sur un dossier | `PROC_LIBAFFAIRE` | a venir |
| Recherche (Ctrl K) | Changer le juge-commissaire | sur plusieurs PC | `PROC_CHM` | a venir |
| Recherche (Ctrl K) | Changer les organes | mandataires sur un lot de PC | `PROC_CHORGANESENMASSE` | a venir |
| Recherche (Ctrl K) | Debiteurs multiples | plusieurs debiteurs sur une PC | `PROC_DEBITEURS_MULTIPLES` | a venir |
| Recherche (Ctrl K) | Occultations | masquer avant diffusion | `PROC_DJ_OCCULTATIONS` | a venir |
| Recherche (Ctrl K) | Impression legale | jugements en masse | `PROC_IMPLEG` | a venir |
| Recherche (Ctrl K) | Taxes et tours de role | editions PC d'audience | `PROC_TAXESETTOURS` | a venir |
| Recherche (Ctrl K) | Mesures | surveillance des mesures | `PROC_SURVMES` | a venir |
| Recherche (Ctrl K) | Statistiques cour d'appel | ce qui remonte a la CA | `PROC_STATCA` | a venir |
| Recherche (Ctrl K) | Ajouter une creance | declarer une creance | `PROC_ADDCREANCE` | a venir |
| Recherche (Ctrl K) | Modifier une creance | corriger une declaration | `PROC_MODCREANCE` | a venir |
| Recherche (Ctrl K) | Representation | qui represente le creancier | `PROC_CREANREP` | a venir |
| Recherche (Ctrl K) | Acteurs judiciaires | juges, parquet, intervenants | `PROC_ACTEUR_JUD` | dans la V3 |
| Recherche (Ctrl K) | Experts | qui designer, qui a deja siege | `PROC_EXPERT` | dans la V3 |
| Recherche (Ctrl K) | Mandataires | mandataires et praticiens | `PROC_MANDATAIRE` | a venir |
| Recherche (Ctrl K) | Destinataires institutionnels | parquet, administrations, coffre-fort | `PROC_GDEST_INST` | a venir |
| Recherche (Ctrl K) | Rapprocher des acteurs | fusionner deux fiches | `PROC_RAPPACTEUR` | a venir |
| Recherche (Ctrl K) | Remplacer un acteur | substituer dans les instances | `PROC_SUPP_ACTEUR_JUD` | a venir |
| Recherche (Ctrl K) | Tables de reference | les codes du greffe | `PROC_GTABREF` | a venir |
| Recherche (Ctrl K) | Natures de document | typologie de la GED | `PROC_GED_NATURE_DOC` | a venir |
| Recherche (Ctrl K) | Cabinets | les salles d'audience | `PROC_CABINET` | a venir |
| Recherche (Ctrl K) | Codes chefs IP | parametrage des injonctions | `PROC_PARAM_IP` | a venir |
| Recherche (Ctrl K) | Modeles de redaction | maquettes des decisions | `PROC_REDAA` | a venir |
| Recherche (Ctrl K) | Messagerie | les envois automatiques | `PROC_GESTEMAIL` | dans la V3 |
| Recherche (Ctrl K) | Banques | les comptes du greffe | `PROC_GESTBANQ` | dans la V3 |
| Recherche (Ctrl K) | Facturation Expresso | parametrage de la facturation | `PROC_PARAMEXPRESSO` | a venir |
| Recherche (Ctrl K) | Listes Excel | parametrage des exports | `PROC_PARAM_LISTEEXCEL` | a venir |
| Recherche (Ctrl K) | EDI RPVA | inscriptions mandataires | `PROC_EDI_RPVAINS` | a venir |
| Recherche (Ctrl K) | EDI RPJC | traitement / conciliation | `PROC_EDI_RPJC_TRCNC` | a venir |
| Recherche (Ctrl K) | EDI RPJC inscriptions | demandes d'inscription des avocats | `PROC_EDI_RPJC_INS` | a venir |
| Recherche (Ctrl K) | EDI RPJC renvois | demandes de renvoi d'audience | `PROC_EDI_RPJC_REN` | a venir |
| Recherche (Ctrl K) | Bornes d'accueil | les kiosques KBIS | `PROC_BORNE` | a venir |
| Recherche (Ctrl K) | Imprimantes du greffe | lots, bacs et pilotes | `PROC_IMP_WIN` | a venir |

## Endettement (injonctions, creances) — 18 entrée(s) propres au métier

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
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
| Injonctions de payer | Suivi des preventions | les IP de prevention | `PROC_IPSUIVI` | a venir |
| Recherche (Ctrl K) | Commandes web | traiter les commandes recues | `PROC_COMMANDES_WEB` | dans la V3 |
| Recherche (Ctrl K) | Radiations d'office | relances expirees, lettre au procureur | `PROC_ROFSURVEILLANCES` | a venir |
| Recherche (Ctrl K) | Kbis XML rejetes | erreurs bloquantes et avertissements | `PROC_REJETSKBISXML` | a venir |
| Recherche (Ctrl K) | Ajouter une creance | declarer une creance | `PROC_ADDCREANCE` | a venir |
| Recherche (Ctrl K) | Modifier une creance | corriger une declaration | `PROC_MODCREANCE` | a venir |
| Recherche (Ctrl K) | Representation | qui represente le creancier | `PROC_CREANREP` | a venir |

## Tous les métiers — 76 entrée(s) communes (courrier, documents, comptabilité, réglages)

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
| Formalités | Demandes recues | ce qu'on attend de moi | `PROC_DEMANDE` | dans la V3 |
| DAS | Actes numerises | ce que le scanner a produit | `PROC_ACTES_NUM` | dans la V3 |
| Affaires | Tribunal digital | ce qui vient du portail | `PROC_VTRID` | a venir |
| Décisions | Editions differees | ce qui partira plus tard | `PROC_EDT_DIFF` | a venir |
| Procédures collectives | Cloture | fermer une affaire terminee | `PROC_CLOT` | dans la V3 |
| Suivis | Notifications | echanges entre greffes | `PROC_VNOTIF` | a venir |
| Suivis | Demandes FNIG | alimenter le fichier des interdits | `PROC_FNIG` | a venir |
| Suivis | Retours LRAR | accuses de reception | `PROC_RETOURLRAR` | a venir |
| Suivis | Coffre-fort | les pieces mises a l'abri | `PROC_COFFRE_FORT` | dans la V3 |
| Recherche (Ctrl K) | Courrier du jour | le papier entre ce matin | `PROC_ARRIVEE` | dans la V3 |
| Recherche (Ctrl K) | Requisitions | commander des documents | `PROC_REQUI` | dans la V3 |
| Recherche (Ctrl K) | Mes affaires | tout ce qui m'est confie | `PROC_RECHAFF` | dans la V3 |
| Recherche (Ctrl K) | Documents | chercher dans la GED | `PROC_RECHERCHE_GED` | a venir |
| Recherche (Ctrl K) | Voir un PDF | lire une piece | `PROC_PDF` | a venir |
| Recherche (Ctrl K) | Voir une image | image ou PDF multi-pages | `PROC_IMAGE` | a venir |
| Recherche (Ctrl K) | Documents de l'affaire | la GED de l'affaire | `PROC_DOC_DEMAT` | dans la V3 |
| Recherche (Ctrl K) | Controle des scans | verifier avant de valider | `PROC_CONTROLE_VIDIGED` | dans la V3 |
| Recherche (Ctrl K) | Encaissements | retrouver un reglement | `PROC_RECHENC` | a venir |
| Recherche (Ctrl K) | Interdits de gerer | consultation FNIG | `PROC_VFNIG` | a venir |
| Recherche (Ctrl K) | FIBEN | fichier bancaire des entreprises | `PROC_FIBEN` | a venir |
| Recherche (Ctrl K) | Courriers divers | les lettres types du greffe | `PROC_COURRIER_DIVERS` | dans la V3 |
| Recherche (Ctrl K) | Courriers en masse | un courrier pour un lot | `PROC_COURRIERM` | a venir |
| Recherche (Ctrl K) | Pivoter des pages | redresser un scan | `PROC_PDF_WRITER` | a venir |
| Recherche (Ctrl K) | Documents ocerises | numerotation des pages | `PROC_NUM` | a venir |
| Recherche (Ctrl K) | Transmission | envoyer un document dematerialise | `PROC_TRANSDOC` | a venir |
| Recherche (Ctrl K) | Bordereaux LR | recommandes du jour | `PROC_BORDLR` | a venir |
| Recherche (Ctrl K) | Courriers revenus NPAI | n'habite pas a l'adresse indiquee | `PROC_TRAITEMENTNPAI` | a venir |
| Recherche (Ctrl K) | Envoi JAL / BODACC | ce qui part en publication | `PROC_ENV_JAL` | a venir |
| Recherche (Ctrl K) | Publications BODACC | gerer les annonces | `PROC_GESTBOD` | a venir |
| Recherche (Ctrl K) | Surveillance BODACC | rejets et annonces en attente | `PROC_SURVBOD` | a venir |
| Recherche (Ctrl K) | File d'impression | ce qui attend l'imprimante | `PROC_PAPERCUT` | a venir |
| Recherche (Ctrl K) | File des editions | ce qui attend d'etre emis | `PROC_POOLEDITION` | a venir |
| Recherche (Ctrl K) | Suivi d'impression | ce qui est sorti | `PROC_SUIVI_IMPRESSION` | a venir |
| Recherche (Ctrl K) | Relancer un fichier | edition bloquee | `PROC_RELANCEFILE` | a venir |
| Recherche (Ctrl K) | Relancer un lot | lot d'impression bloque | `PROC_RELANCELOT` | a venir |
| Recherche (Ctrl K) | Export Excel | sortir une liste | `PROC_LISTEEXCEL` | a venir |
| Recherche (Ctrl K) | Lots | les lots en cours | `PROC_GESTLOT` | a venir |
| Recherche (Ctrl K) | Fiches en conflit | modifiees dans les deux RIG | `PROC_FICHES_CONFLIT` | dans la V3 |
| Recherche (Ctrl K) | Historique de l'ancien RIG | affaires des deux RIG, anciens numeros | `PROC_HISTORIQUE_ANCIEN_RIG` | dans la V3 |
| Recherche (Ctrl K) | Statistiques | les chiffres du greffe | `PROC_STAT` | dans la V3 |
| Recherche (Ctrl K) | Pilotage | tableaux de bord | `PROC_XPILOTAGE` | a venir |
| Recherche (Ctrl K) | Numeros manquants | le registre chronologique | `PROC_NUMEROS_MANQUANTS` | dans la V3 |
| Recherche (Ctrl K) | Archivage | archiver ou radier | `PROC_ARCHIRAD` | dans la V3 |
| Recherche (Ctrl K) | Factures | ce qui est du | `PROC_FACTURE` | dans la V3 |
| Recherche (Ctrl K) | Refacturation | reediter une facture | `PROC_FACTREEDIT` | a venir |
| Recherche (Ctrl K) | Releve de compte | le compte d'un client | `PROC_RELCLI` | a venir |
| Recherche (Ctrl K) | Articles tarifaires | ce qu'on facture | `PROC_ARTICLE` | a venir |
| Recherche (Ctrl K) | Encaissements | ce qui est rentre | `PROC_ENCAISS` | dans la V3 |
| Recherche (Ctrl K) | Remise en banque | porter les reglements en banque | `PROC_REMBANQ` | a venir |
| Recherche (Ctrl K) | Rejets d'encaissement | un reglement revenu | `PROC_REJET` | a venir |
| Recherche (Ctrl K) | Cheques emis | ce que le greffe a paye | `PROC_EDCHQEMIS` | a venir |
| Recherche (Ctrl K) | Journal de caisse | la caisse du jour | `PROC_JCAISSE` | a venir |
| Recherche (Ctrl K) | Journal de vente | les ventes du greffe | `PROC_JVENTE` | a venir |
| Recherche (Ctrl K) | Livre de repertoire | le journal du repertoire | `PROC_JLR` | a venir |
| Recherche (Ctrl K) | Lettrage | solder les mouvements | `PROC_VLETTRAGE` | a venir |
| Recherche (Ctrl K) | Figer les ecritures | comptabiliser la journee | `PROC_COMPTABILISATION` | dans la V3 |
| Recherche (Ctrl K) | Certification NF525 | journal et grands totaux signes | `PROC_CERTIF` | dans la V3 |
| Recherche (Ctrl K) | Clients | comptes et fiches | `PROC_GCLIENT` | dans la V3 |
| Recherche (Ctrl K) | Fiche client | le detail d'un client | `PROC_FCLIENT` | dans la V3 |
| Recherche (Ctrl K) | Mon accueil | tuiles et alertes | `PROC_ACCUEIL_PARAM` | dans la V3 |
| Recherche (Ctrl K) | Actualites | les messages de l'accueil | `PROC_ACTUALITES` | dans la V3 |
| Recherche (Ctrl K) | Dates de travail | la date du greffe | `PROC_GESTDATE` | a venir |
| Recherche (Ctrl K) | Comptes des agents | qui ouvre RIG, et avec quels droits | `PROC_UTILISATEUR` | dans la V3 |
| Recherche (Ctrl K) | Aide du greffe | le wiki interne | `PROC_WIKI` | a venir |
| Recherche (Ctrl K) | Page web interne | ouvrir un site dans RIG | `PROC_WEB_BROWSER` | a venir |
| Recherche (Ctrl K) | Premiers pas | les gestes principaux de la V3 | `PROC_PREMIERS_PAS` | dans la V3 |
| Recherche (Ctrl K) | Ancienne touche, nouvelle touche | les raccourcis de l'ancien RIG | `PROC_TOUCHES` | dans la V3 |
| Recherche (Ctrl K) | Certificat NF525 de la V3 | organisme, numero, validite | `PROC_CERTIFICAT` | dans la V3 |
| Recherche (Ctrl K) | Compteurs de numeros | rendre un numero donne par erreur | `PROC_COMPTEURS_NUM` | dans la V3 |
| Recherche (Ctrl K) | Reglages du greffe | les parametres propres au greffe | `PROC_REGLAGES_GREFFE` | dans la V3 |
| Recherche (Ctrl K) | Modeles d'edition | la forme des courriers | `PROC_EDIT_MAQUETTE` | dans la V3 |
| Recherche (Ctrl K) | Sceaux | elements de fusion | `PROC_SCEAU` | a venir |
| Recherche (Ctrl K) | Courriels envoyes | la trace de chaque envoi | `PROC_MAIL_LOT1` | dans la V3 |
| Recherche (Ctrl K) | Modes de paiement | les moyens acceptes | `PROC_GESTMODEPAIEMENT` | a venir |
| Recherche (Ctrl K) | Tiers payeurs | qui regle a la place du client | `PROC_GESTTIERSPAYEURS` | a venir |
| Recherche (Ctrl K) | Supervision | greffes, traitements, erreurs (Amitel) | `PROC_SUPERVISION` | dans la V3 |
