<!-- FICHIER GENERE par tests/SoclePassageCheck (SupportsFormation.cs) a partir des ecrans de la V3 : ne pas modifier a la main. Regenerer : RIGV3_ECRIRE_FORMATION=1 .\tests.ps1 SoclePassage -->

# Les écrans de la V3, métier par métier (SOC-026)

Ce que l'agent trouve dans la V3 pour son métier : les écrans de ses opérations (le menu de gauche), puis ceux
qu'aucune opération ne range, qu'il ouvre par la recherche (Ctrl K).
« dans la V3 » : l'écran est construit ; « a venir » : son écran arrive avec son domaine.
Le code entre guillemets inversés est celui de la procédure de RIG V2 : c'est le même écran, l'agent le reconnaît.

## RCS — 24 entrée(s) propres au métier

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
| Formalités | Commandes web | traiter les commandes reçues | `PROC_COMMANDES_WEB` | dans la V3 |
| Formalités | Ouvrir un dossier | une société arrive au registre | `OUVERTURE_DOSSIER` | dans la V3 |
| Formalités | Édition interne d'un Kbis | extrait Kbis à usage interne | `PROC_XEX` | dans la V3 |
| Dossiers RCS | Dossier RCS | voir un dossier du registre | `PROC_VDOSSIER` | dans la V3 |
| Dossiers RCS | Diligences RCS | les diligences d'un dossier | `PROC_MDIL` | dans la V3 |
| DCA | Comptes annuels | déposer les comptes de l'exercice | `PROC_DCA` | dans la V3 |
| DCA | Relances comptes annuels | DCA en retard | `PROC_DCA_RELANCE` | dans la V3 |
| DCA | Injonctions comptes annuels | passer à l'injonction | `PROC_DCA_INJ` | dans la V3 |
| DCA | Bilans en rejet | comptes annuels refusés | `PROC_REJETS_BILANS` | dans la V3 |
| DCA | Chiffres d'un dossier | données financières RCS | `PROC_VCHIFFRES` | dans la V3 |
| DBE | Dépôts bénéficiaires | actes BEN | `PROC_DASBEN` | dans la V3 |
| DBE | Relances bénéficiaires | DBE en retard | `PROC_DBE_RELANCE` | dans la V3 |
| DBE | Injonctions bénéficiaires | injonction DBE | `PROC_DBE_INJ` | dans la V3 |
| DBE | Rappels RBE | registre des bénéficiaires | `PROC_SRBE_RAPPEL` | dans la V3 |
| DBE | Divergences BEN | alertes de cohérence | `PROC_DBEN_ALERT` | dans la V3 |
| DBE | Bénéficiaires d'un dossier | les BE d'une société | `PROC_BE` | dans la V3 |
| DBE | Rechercher un bénéficiaire | consultation BEN | `PROC_BEN` | dans la V3 |
| DAS | Dépôts d'actes RCS | actes déposés au registre | `PROC_DAS` | dans la V3 |
| DAS | Rétention d'actes | actes retenus au dépôt | `PROC_ACTRET` | dans la V3 |
| DAS | Actes rejetés | rejets Infogreffe | `PROC_ACTREJ` | dans la V3 |
| DAS | Actes web non transmis | commandes web bloquées avant la GED | `PROC_ACTREJ_CMD_WEB` | dans la V3 |
| Endettement | Mentions en marge | porter une mention sur une inscription | `PROC_MMA` | dans la V3 |
| Suivis | Requêtes métier | exécuter une requête préparée | `PROC_REQUETES` | dans la V3 |
| Recherche (Ctrl K) | Messagerie | les envois automatiques | `PROC_GESTEMAIL` | dans la V3 |

## Judiciaire — 39 entrée(s) propres au métier

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
| DCA | Ordonnances présidentielles | ordonnances du président, une à une | `PROC_MJUD` | dans la V3 |
| DBE | Ordonnances présidentielles | ordonnances du président, une à une | `PROC_MJUD` | dans la V3 |
| Affaires | Dossier judiciaire | instance, PC ou prévention | `PROC_VJUD` | dans la V3 |
| Affaires | Correction d'instance | code affaire, nature, acte | `PROC_XAFF` | dans la V3 |
| Affaires | Enrôlement judiciaire | mettre l'affaire au rôle | `PROC_CJUD` | dans la V3 |
| Affaires | Modifier une instance | parties, dates, événements, décision | `PROC_MJUD` | dans la V3 |
| Affaires | Mesure provisoire | inscrire une mesure en instance | `PROC_MESIN` | dans la V3 |
| Affaires | Nouvelle ordonnance présidentielle | une requête au président | `PROC_OPE` | dans la V3 |
| Affaires | Documents judiciaires | la GED du judiciaire | `PROC_GEDJUD` | dans la V3 |
| Audiences | Rôles et cabinets | organiser les audiences à venir | `PROC_GESTAUDS` | dans la V3 |
| Audiences | Composition | qui siège ce jour-là | `PROC_COMPO` | dans la V3 |
| Audiences | Préparation d'audience | plumitif avant l'audience | `PROC_PREAUD` | dans la V3 |
| Audiences | Convocations | convoquer les parties | `PROC_GCONV` | dans la V3 |
| Audiences | Mise au point chambres | audiences de cabinet | `PROC_MPCS` | dans la V3 |
| Audiences | Retour d'audience | saisir ce qui a été dit | `PROC_RETAUD` | dans la V3 |
| Audiences | Délibérés | ce qui reste à rendre | `PROC_LISTE_DELIBERES` | dans la V3 |
| Audiences | Audiences | les dates qui approchent | `PROC_AUDIENCE` | dans la V3 |
| Décisions | Rédaction | écrire une décision | `PROC_REDA` | dans la V3 |
| Décisions | Rédaction en masse | rédiger un lot de décisions | `PROC_REDA_MASSE` | dans la V3 |
| Décisions | Destinataires | à qui part la décision | `PROC_DEST_REDA` | dans la V3 |
| Décisions | Signature électronique | signer les décisions | `PROC_SIGNJUD` | dans la V3 |
| Décisions | Ordonnances à signer | la pile à signer | `PROC_ORDOSIGN` | dans la V3 |
| Décisions | Impression légale | les décisions d'une audience | `PROC_IMPLEG` | dans la V3 |
| Procédures collectives | Nouvelle proc. collective | PC ou prévention | `PROC_NPC` | dans la V3 |
| Procédures collectives | Dépôts d'événement PC | événement de PC ou prévention | `PROC_DEP` | dans la V3 |
| Procédures collectives | Dépôts PC en masse | traiter un lot de dépôts | `PROC_DEPPCM` | dans la V3 |
| Procédures collectives | Procédure collective | corriger une PC ou prévention | `PROC_MPC` | dans la V3 |
| Procédures collectives | Changer le juge-commissaire | en masse, dans toutes ses PC | `PROC_CHM` | dans la V3 |
| Procédures collectives | Intégrer des créances | reprise en lot | `PROC_INTEGCREANCE` | dans la V3 |
| Injonctions de payer | Injonction de payer | créer une IP | `PROC_IPE` | dans la V3 |
| Injonctions de payer | Injonctions de payer | les IP en attente | `PROC_SURVIP` | dans la V3 |
| Injonctions de payer | Suivi des injonctions de payer | signification, opposition, provision | `PROC_IPSUIVI` | dans la V3 |
| Injonctions de payer | Ordonnances d'injonction de payer | les instances d'IP, une à une | `PROC_MJUD` | dans la V3 |
| Suivis | Suivi dématérialisation | ce qui est parti au JAL/BODACC | `PROC_SDEMATJUD` | dans la V3 |
| Suivis | Requêtes métier | exécuter une requête préparée | `PROC_REQUETES` | dans la V3 |
| Recherche (Ctrl K) | Dépôts au tribunal | les dépôts judiciaires | `PROC_DEPOTJUD` | dans la V3 |
| Recherche (Ctrl K) | Modifier une créance | corriger une déclaration | `PROC_MODCREANCE` | dans la V3 |
| Recherche (Ctrl K) | Acteurs judiciaires | juges, parquet, intervenants | `PROC_ACTEUR_JUD` | dans la V3 |
| Recherche (Ctrl K) | Messagerie | les envois automatiques | `PROC_GESTEMAIL` | dans la V3 |

## Endettement (injonctions, creances) — 15 entrée(s) propres au métier

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
| Formalités | Commandes web | traiter les commandes reçues | `PROC_COMMANDES_WEB` | dans la V3 |
| DCA | Relances comptes annuels | DCA en retard | `PROC_DCA_RELANCE` | dans la V3 |
| DCA | Injonctions comptes annuels | passer à l'injonction | `PROC_DCA_INJ` | dans la V3 |
| DBE | Relances bénéficiaires | DBE en retard | `PROC_DBE_RELANCE` | dans la V3 |
| DBE | Injonctions bénéficiaires | injonction DBE | `PROC_DBE_INJ` | dans la V3 |
| DBE | Rappels RBE | registre des bénéficiaires | `PROC_SRBE_RAPPEL` | dans la V3 |
| DAS | Rétention d'actes | actes retenus au dépôt | `PROC_ACTRET` | dans la V3 |
| DAS | Actes rejetés | rejets Infogreffe | `PROC_ACTREJ` | dans la V3 |
| DAS | Actes web non transmis | commandes web bloquées avant la GED | `PROC_ACTREJ_CMD_WEB` | dans la V3 |
| Procédures collectives | Intégrer des créances | reprise en lot | `PROC_INTEGCREANCE` | dans la V3 |
| Injonctions de payer | Injonction de payer | créer une IP | `PROC_IPE` | dans la V3 |
| Injonctions de payer | Injonctions de payer | les IP en attente | `PROC_SURVIP` | dans la V3 |
| Injonctions de payer | Suivi des injonctions de payer | signification, opposition, provision | `PROC_IPSUIVI` | dans la V3 |
| Endettement | Mentions en marge | porter une mention sur une inscription | `PROC_MMA` | dans la V3 |
| Recherche (Ctrl K) | Modifier une créance | corriger une déclaration | `PROC_MODCREANCE` | dans la V3 |

## Tous les métiers — 160 entrée(s) communes (courrier, documents, comptabilité, réglages)

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
| Formalités | Demandes reçues | ce qu'on attend de moi | `PROC_DEMANDE` | dans la V3 |
| Formalités | Documents produits | suivre, rééditer, voir, pivoter | `PROC_DOCUMENTS_PRODUITS` | dans la V3 |
| Formalités | Immatriculation d'une société | une société naît au registre | `PROC_IMMAT` | dans la V3 |
| Formalités | Immatriculation d'un commerçant | un commerçant naît au registre | `PROC_IMMATPP` | dans la V3 |
| Dossiers RCS | Modification d'une société | dirigeants, siège, capital | `PROC_MB1` | dans la V3 |
| Dossiers RCS | Modification d'un commerçant | domicile, activité, établissement | `PROC_MA1` | dans la V3 |
| Dossiers RCS | Reprise d'un ancien dossier | personne morale ou physique | `PROC_REPRIPM` | dans la V3 |
| Dossiers RCS | Immatriculation secondaire d'une société | l'établissement d'une société d'un autre greffe | `PROC_IMMATSEC` | dans la V3 |
| Dossiers RCS | Immatriculation d'un agent commercial | le registre des agents commerciaux | `PROC_IMMATAC` | dans la V3 |
| Dossiers RCS | Rapprocher des entreprises | doublons à fusionner, dossiers à séparer | `PROC_RCS_RAPP` | dans la V3 |
| DCA | Relances des surveillances | choisir les dossiers à relancer | `PROC_RSURV` | dans la V3 |
| DCA | Injonctions des surveillances | choisir les dossiers à enjoindre | `PROC_ISURV` | dans la V3 |
| DAS | Actes numérisés | ce que le scanner a produit | `PROC_ACTES_NUM` | dans la V3 |
| DAS | Paraphe des livres | registres cotés et numérotés | `PROC_PARAPH` | dans la V3 |
| DAS | Dépôts reçus au coffre-fort | documents des mandataires | `PROC_DCOFFRE` | dans la V3 |
| DAS | Correction d'un dépôt d'actes | actes, évènements, date, INPI | `PROC_XDAS` | dans la V3 |
| Surveillances | Console des surveillances | relancer et enjoindre par lot | `PROC_SURV` | dans la V3 |
| Surveillances | Retour de notification démat | LRAR électroniques revenus | `PROC_RNSURVDEMAT` | dans la V3 |
| Surveillances | Correction du casier judiciaire | rejets du casier national | `PROC_CJRECT` | dans la V3 |
| Surveillances | Radiation d'une entreprise | commerçant, société, agent commercial | `PROC_RADIATION` | dans la V3 |
| Surveillances | Radiation d'office | d'office, ou sur notification | `PROC_ROF` | dans la V3 |
| Surveillances | Mention d'office | cessation, terme, régularisation | `PROC_MOF` | dans la V3 |
| Surveillances | Mentions d'office du tribunal | ce que les jugements demandent | `PROC_EDI_MOF` | dans la V3 |
| Surveillances | Correction d'une formalité | annonce, évènements, mentions, dépôt | `PROC_XACTION` | dans la V3 |
| Registres et parutions | Registres du RCS | chronologique, dépôts, certifié | `PROC_REGR` | dans la V3 |
| Registres et parutions | Avis préalable au BODACC | annoncer la vente d'un fonds | `PROC_BOAP` | dans la V3 |
| Registres et parutions | Parutions au BODACC | certificats de parution des ventes | `PROC_BODCP` | dans la V3 |
| Registres et parutions | Registre des procédures collectives | ouvertes, jugées ou closes entre deux dates | `PROC_LISTEPC` | dans la V3 |
| Registres et parutions | Retours du casier judiciaire | les listes des bulletins revenus | `PROC_TRCJNRET` | dans la V3 |
| Registres et parutions | Correction d'un dépôt de comptes | exercice, chiffres, confidentialité | `PROC_XDCA` | dans la V3 |
| Registres et parutions | Étiquettes des déclarations | une étiquette par inscription du jour | `PROC_RETIQ1` | dans la V3 |
| Affaires | Tribunal digital | ce qui vient du portail | `PROC_VTRID` | dans la V3 |
| Décisions | Publicités en attente | publier ce que le délibéré a rendu | `PROC_EPENATTENTE` | dans la V3 |
| Décisions | Éditions différées | ce qui partira plus tard | `PROC_EDT_DIFF` | dans la V3 |
| Procédures collectives | Clôture | fermer une affaire terminée | `PROC_CLOT` | dans la V3 |
| Procédures collectives | Ordonnances du juge-commissaire | contestations de créances, en série | `PROC_ORDOJC` | dans la V3 |
| Endettement | Saisir une inscription | nantissement, crédit-bail, gage, privilège… | `PROC_CINS` | dans la V3 |
| Endettement | Rechercher une inscription | sa fiche et son historique | `PROC_RECHERCHE_INSCRIPTIONS` | dans la V3 |
| Endettement | Renouveler une inscription | avant sa péremption | `PROC_REN` | dans la V3 |
| Endettement | Radier une inscription | radiation totale sur un acte | `PROC_RADINS` | dans la V3 |
| Endettement | Corriger une inscription | tout son contenu, sa radiation | `PROC_XINS` | dans la V3 |
| Endettement | Inscriptions en masse | contrôler et valider les lots reçus | `PROC_INS_M` | dans la V3 |
| Endettement | Surveillances reçues | accepter ou rejeter les demandes de surveillance | `PROC_INS_S` | dans la V3 |
| États et registres | État d'endettement | l'état d'un débiteur, néant compris | `PROC_ETATEND` | dans la V3 |
| États et registres | Registre des réquisitions | les états délivrés sur une période | `PROC_RRME` | dans la V3 |
| États et registres | Statistiques des nantissements | inscriptions, radiations, états, par type | `PROC_STATNANTI` | dans la V3 |
| États et registres | Créanciers répertoriés | créer, corriger, désactiver un créancier habituel | `PROC_CREANREP` | dans la V3 |
| États et registres | Bateaux et navires | leur fiche, leurs copropriétaires, leur état | `PROC_BATEAU` | dans la V3 |
| États et registres | Renouveler le privilège du Trésor | les inscriptions d'un débiteur | `PROC_RENTP` | dans la V3 |
| États et registres | Transférer des inscriptions | d'un débiteur à un autre | `PROC_TRA_INS` | dans la V3 |
| États et registres | Rejets Serpent | ce qu'Experian a refusé | `PROC_RSERP` | dans la V3 |
| États et registres | Supprimer une inscription | saisie par erreur | `PROC_XXINS` | dans la V3 |
| Suivis | Notifications | échanges entre greffes | `PROC_VNOTIF` | dans la V3 |
| Suivis | Demandes FNIG | alimenter le fichier des interdits | `PROC_FNIG` | dans la V3 |
| Suivis | Retours LRAR | accusés de réception | `PROC_RETOURLRAR` | dans la V3 |
| Suivis | Lettres recommandées | saisir, bordereau, retours, NPAI | `PROC_RECOMMANDES` | dans la V3 |
| Suivis | Coffre-fort | les pièces mises à l'abri | `PROC_COFFRE_FORT` | dans la V3 |
| Suivis | Documents à transmettre | tribunal digital et coffre-fort | `PROC_TRANSDOC` | dans la V3 |
| Tarifs | Articles tarifaires | prix et TVA de chaque article | `PROC_ARTICLE` | dans la V3 |
| Tarifs | Catégories d'articles | les catégories des articles | `PROC_ARTCAT` | dans la V3 |
| Tarifs | Groupes d'articles | TVA et compte de vente des articles | `PROC_ARTGROUPE` | dans la V3 |
| Tarifs | Charges | BODACC, INPI et débours | `PROC_ARTGESTION2` | dans la V3 |
| Tarifs | Taux de TVA | les taux et leurs comptes | `PROC_ARTTVA` | dans la V3 |
| Tarifs | Édition des tarifs | le tarif en vigueur, prix TTC | `PROC_ARTEDITTARIF` | dans la V3 |
| Expresso | Modes de paiement | codes, types et banques | `PROC_GESTMODEPAIEMENT` | dans la V3 |
| Expresso | Paramètres du greffe | rompus, Trésor, RIB, lettres-chèques | `PROC_PARAM` | dans la V3 |
| Expresso | Facturation Expresso | les paramètres de facturation | `PROC_PARAMEXPRESSO` | dans la V3 |
| Expresso | Droits Expresso | les menus d'Expresso de chaque compte | `PROC_GESTDROITSEXP` | dans la V3 |
| Clients | Clients en compte | la liste et la fiche des clients | `PROC_GCLIENT` | dans la V3 |
| Clients | Balance des clients | le solde de chaque client en compte | `PROC_CLIBALANCE` | dans la V3 |
| Clients | Relevé de compte | les relevés des clients en compte | `PROC_RELCLI` | dans la V3 |
| Clients | Factures impayées | relancer les factures par lot | `PROC_FIMP` | dans la V3 |
| Clients | Créances clients | état des créances hors comptes | `PROC_CREANCESCLI` | dans la V3 |
| Clients | Tiers payeurs | les payeurs principaux | `PROC_GESTTIERSPAYEURS` | dans la V3 |
| Clients | Clients divers | rechercher, corriger, fusionner | `PROC_CLIDIVERS` | dans la V3 |
| Clients | Provisionner un compte | l'encaissement d'une provision | `PROC_CLIPROVI` | dans la V3 |
| Éditions des clients | Liste des clients | la liste imprimée des clients | `PROC_CLILISTE` | dans la V3 |
| Éditions des clients | Étiquettes des clients | les étiquettes des clients cochés | `PROC_CLIETIQUETTE` | dans la V3 |
| Éditions des clients | Évolution du CA | le CA de chaque client, mois par mois | `PROC_CLIEVOLSOLDE` | dans la V3 |
| Encaissements | Gestion commerciale | rejeter, annuler, commenter un encaissement | `PROC_GCOM` | dans la V3 |
| Encaissements | Recherche d'encaissements | retrouver un règlement, l'exporter | `PROC_RECHENC` | dans la V3 |
| Encaissements | Chèques rejetés | les rejets et leurs lettres | `PROC_REJET` | dans la V3 |
| Encaissements | Journal de caisse | les encaissements d'une période | `PROC_JCAISSE` | dans la V3 |
| Encaissements | Journal des ventes | les articles vendus d'une période | `PROC_JVENTE` | dans la V3 |
| Encaissements | Encaissements non utilisés | les trop-perçus à rembourser | `PROC_NONUTIL` | dans la V3 |
| Encaissements | État d'une affaire | factures, versements et tarifs d'une affaire | `PROC_ETATAFFAIRE` | dans la V3 |
| Encaissements | Libérer une affaire | les affaires restées ouvertes | `PROC_LIBAFFAIRE` | dans la V3 |
| Comptes de tiers | Trop-perçus | rembourser ou passer en profit | `PROC_TROPPERCU` | dans la V3 |
| Comptes de tiers | Comptes des mandataires | les comptes PC de chaque tiers payeur | `PROC_CPTEMANDATAIRE` | dans la V3 |
| Comptes de tiers | Centralisation des avocats | valider le mois, imprimer le compte | `PROC_CENTRAVOC` | dans la V3 |
| Comptes de tiers | Statistiques des clients divers | doublons, inutilisés, export excel | `PROC_CLIDIVSTATS` | dans la V3 |
| Banque | Remise en banque | le bordereau des encaissements | `PROC_REMBANQ` | dans la V3 |
| Banque | Suivi des encaissements | les soldes des comptes bancaires | `PROC_SUIVIENCAISS` | dans la V3 |
| Banque | Lettres-chèques groupées | rembourser les trop-perçus | `PROC_LCGROUPEES` | dans la V3 |
| Banque | LC des clients en compte | rembourser les comptes créditeurs | `PROC_LCCLTCPTE` | dans la V3 |
| Banque | Lettres-chèques des notifications | payer les notifications aux greffes | `PROC_EDNOTIF` | dans la V3 |
| Banque | Chèques émis | les remboursements d'une période | `PROC_EDCHQEMIS` | dans la V3 |
| Banque | Chèques émis perdus | les lettres-chèques ratées ou perdues | `PROC_ENCPERDUS` | dans la V3 |
| Banque | Banques | comptes, modes et lettres-chèques | `PROC_GESTBANQ` | dans la V3 |
| Expertises | Comptes d'expertises | approvisionner, visualiser un compte | `PROC_EXPERTCOMPTES` | dans la V3 |
| Expertises | Écritures des comptes d'expertises | réceptionner, modifier, supprimer | `PROC_EXPERTECRITURES` | dans la V3 |
| Expertises | Rapprochement des expertises | pointer les écritures d'une banque | `PROC_EXPERTERB` | dans la V3 |
| Expertises | Éditions des expertises | balance, journal, grand livre | `PROC_EXPERTBALANCE` | dans la V3 |
| Expertises | Banques d'expertises | les comptes des consignations | `PROC_GESTBANQEXP` | dans la V3 |
| Expertises | Transfert compte à compte | d'une banque d'expertise à l'autre | `PROC_EXPERTTRANSFERT` | dans la V3 |
| BODACC et statistiques | Gestion du BODACC | payer et suivre les factures BODACC | `PROC_BODACCGESTION` | dans la V3 |
| BODACC et statistiques | Relevé BODACC | les annonces du trimestre | `PROC_RELVEBOD` | dans la V3 |
| BODACC et statistiques | Rapport FIBEN | la transmission FIBEN du mois | `PROC_EDIFIBEN` | dans la V3 |
| BODACC et statistiques | Statistiques | encaissements et ventes d'une période | `PROC_STATS` | dans la V3 |
| BODACC et statistiques | Statistiques internes | judiciaires, procédures, web, activités | `PROC_STATINTERNES` | dans la V3 |
| BODACC et statistiques | Régénération d'une ligne d'édition | la ligne d'édition d'une facture | `PROC_REGENLIGNE` | dans la V3 |
| BODACC et statistiques | Vérification de la base | numérotation et cohérence des factures | `PROC_VERIFBASE` | dans la V3 |
| Comptes PC | Provision multi-compte PC | un encaissement sur plusieurs comptes | `PROC_PCENCAISS` | dans la V3 |
| Comptes PC | Saisie rapide de factures PC | une facture par ligne | `PROC_FACTPCMASSE` | dans la V3 |
| Comptes PC | Saisie rapide d'actes d'huissiers | les actes, débours seuls | `PROC_FACTPCMASSEACTE` | dans la V3 |
| Comptes PC | Tiers payeur par défaut | le compte et le payeur d'une PC | `PROC_PAYEURAFFECT` | dans la V3 |
| Comptes PC | Gestion des comptes PC | relevé, sommeil, perte et profit, avoir | `PROC_RELCPTEPC` | dans la V3 |
| Comptes PC | Affectation des écritures PC | le tiers payeur de chaque écriture | `PROC_PCCHANGEPYEUR` | dans la V3 |
| Créances PC | Créances d'une PC | ajouter une créance admise ou contestée | `PROC_CREANCEPC` | dans la V3 |
| Créances PC | Contrôle des créances en attente | contrôler puis intégrer les créances | `PROC_CREANCECTRL` | dans la V3 |
| Créances PC | Créances intégrées d'une PC | rééditer ou supprimer une créance | `PROC_CREANCESREEDIT` | dans la V3 |
| Trésor et états PC | Ordonnances au Trésor | demander au Trésor les comptes dus | `PROC_PCORDTRESOR` | dans la V3 |
| Trésor et états PC | PC demandées au Trésor | refaire une demande au Trésor | `PROC_PCTPG` | dans la V3 |
| Trésor et états PC | État des comptes PC | facturé et encaissé par tiers payeur | `PROC_PCETAT` | dans la V3 |
| Trésor et états PC | Liste des encaissements PC | les provisions des comptes PC | `PROC_PCLENCAISS` | dans la V3 |
| Trésor et états PC | Écritures par tiers payeur | les tiers payeurs en dû et leur relevé | `PROC_RECAPPCPYEUR` | dans la V3 |
| Trésor et états PC | Ventilation du coût des PC | huissiers, journal, notifications… | `PROC_PCREPART` | dans la V3 |
| Comptabilité | Saisie des écritures | une pièce, ou des pièces par lot | `PROC_COMPTA_ECRITURES` | dans la V3 |
| Comptabilité | Pièces comptables | reprendre, copier, contrepasser | `PROC_COMPTA_PIECES` | dans la V3 |
| Comptabilité | Recherche d'écritures | retrouver une écriture, l'exporter | `PROC_COMPTA_RECHERCHE` | dans la V3 |
| Comptabilité | Modèles d'écritures | les pièces types et leur échéance | `PROC_COMPTA_MODELES` | dans la V3 |
| Comptabilité | Import d'écritures | intégrer le fichier d'un cabinet | `PROC_COMPTA_IMPORT` | dans la V3 |
| Comptabilité | Clôture des journaux | figer les écritures d'un mois | `PROC_CLOTJOURNAUX` | dans la V3 |
| Plan et exercices | Plan comptable | les comptes et leur nature | `PROC_CPTPLAN` | dans la V3 |
| Plan et exercices | Journaux comptables | contrepartie, compteur, favoris | `PROC_COMPTA_JOURNAUX` | dans la V3 |
| Plan et exercices | Exercices comptables | ouvrir, pré-clôturer, clôturer | `PROC_COMPTA_EXERCICE` | dans la V3 |
| Plan et exercices | Fournisseurs | payés par lettre-chèque | `PROC_COMPTAFOURN` | dans la V3 |
| Plan et exercices | LC des fournisseurs | éditer les lettres-chèques | `PROC_COMPTA_LCFOURN` | dans la V3 |
| Plan et exercices | Correction d'erreur | PC sans client, factures sans demande | `PROC_MOULINETTEPC` | dans la V3 |
| Trésorerie et TVA | Comptabilisation des journées | figer factures et encaissements | `PROC_FIGER_EXP` | dans la V3 |
| Trésorerie et TVA | Passage en comptabilité | transférer les remis en banque | `PROC_PASSAGE_COMPTA` | dans la V3 |
| Trésorerie et TVA | Rapprochement bancaire | pointer les relevés de banque | `PROC_ETAT_RAPPROCHEMENT` | dans la V3 |
| Trésorerie et TVA | Éditions comptables | journal, grand livre, balance | `PROC_COMPTA_EDIT` | dans la V3 |
| Trésorerie et TVA | Édition de TVA | l'état mensuel de TVA | `PROC_JTVA` | dans la V3 |
| Recherche (Ctrl K) | Courrier du jour | le papier entré ce matin | `PROC_ARRIVEE` | dans la V3 |
| Recherche (Ctrl K) | Réquisitions | commander des documents | `PROC_REQUI` | dans la V3 |
| Recherche (Ctrl K) | Documents de l'affaire | la GED de l'affaire | `PROC_DOC_DEMAT` | dans la V3 |
| Recherche (Ctrl K) | Contrôle des scans | vérifier avant de valider | `PROC_CONTROLE_VIDIGED` | dans la V3 |
| Recherche (Ctrl K) | Fiches en conflit | modifiées dans les deux RIG | `PROC_FICHES_CONFLIT` | dans la V3 |
| Recherche (Ctrl K) | Archivage | archiver ou radier | `PROC_ARCHIRAD` | dans la V3 |
| Recherche (Ctrl K) | Factures | ce qui est dû | `PROC_FACTURE` | dans la V3 |
| Recherche (Ctrl K) | Encaissements | ce qui est rentré | `PROC_ENCAISS` | dans la V3 |
| Recherche (Ctrl K) | Fiche client | le détail d'un client | `PROC_FCLIENT` | dans la V3 |
| Recherche (Ctrl K) | Actualités | les messages de l'accueil | `PROC_ACTUALITES` | dans la V3 |
| Recherche (Ctrl K) | Premiers pas | les gestes principaux de la V3 | `PROC_PREMIERS_PAS` | dans la V3 |
| Recherche (Ctrl K) | Ancienne touche, nouvelle touche | les raccourcis de l'ancien RIG | `PROC_TOUCHES` | dans la V3 |
| Recherche (Ctrl K) | Modèles de courriers | modifier un courrier sans Word | `PROC_MODELES_COURRIERS` | dans la V3 |
| Recherche (Ctrl K) | Dates de travail | la date du greffe | `PROC_GESTDATE` | dans la V3 |
| Recherche (Ctrl K) | Paramètres | le scanner de l'agent | `PROC_PARAMETRES` | dans la V3 |
| Recherche (Ctrl K) | Impressions | files, lots, imprimantes, en attente | `PROC_IMPRESSIONS` | dans la V3 |
| Recherche (Ctrl K) | Qui voit quoi | la recherche dans les autres greffes | `PROC_VISIBILITE_RECHERCHE` | dans la V3 |
