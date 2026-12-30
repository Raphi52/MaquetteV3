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
| Formalités | Mentions en marge | porter une mention sur une inscription | `PROC_MMA` | a venir |
| Formalités | Édition interne d'un Kbis | extrait Kbis à usage interne | `PROC_XEX` | a venir |
| Dossiers RCS | Dossier RCS | voir un dossier du registre | `PROC_VDOSSIER` | a venir |
| Dossiers RCS | Diligences RCS | les diligences d'un dossier | `PROC_MDIL` | a venir |
| DCA | Comptes annuels | déposer les comptes de l'exercice | `PROC_DCA` | a venir |
| DCA | Relances comptes annuels | DCA en retard | `PROC_DCA_RELANCE` | a venir |
| DCA | Injonctions comptes annuels | passer à l'injonction | `PROC_DCA_INJ` | a venir |
| DCA | Bilans en rejet | comptes annuels refusés | `PROC_REJETS_BILANS` | a venir |
| DCA | Chiffres d'un dossier | données financières RCS | `PROC_VCHIFFRES` | a venir |
| DBE | Dépôts bénéficiaires | actes BEN | `PROC_DASBEN` | a venir |
| DBE | Relances bénéficiaires | DBE en retard | `PROC_DBE_RELANCE` | a venir |
| DBE | Injonctions bénéficiaires | injonction DBE | `PROC_DBE_INJ` | a venir |
| DBE | Rappels RBE | registre des bénéficiaires | `PROC_SRBE_RAPPEL` | a venir |
| DBE | Divergences BEN | alertes de cohérence | `PROC_DBEN_ALERT` | a venir |
| DBE | Bénéficiaires d'un dossier | les BE d'une société | `PROC_BE` | a venir |
| DBE | Rechercher un bénéficiaire | consultation BEN | `PROC_BEN` | a venir |
| DAS | Dépôts d'actes RCS | actes déposés au registre | `PROC_DAS` | a venir |
| DAS | Rétention d'actes | actes retenus au dépôt | `PROC_ACTRET` | a venir |
| DAS | Actes rejetés | rejets Infogreffe | `PROC_ACTREJ` | a venir |
| DAS | Actes web non transmis | commandes web bloquées avant la GED | `PROC_ACTREJ_CMD_WEB` | a venir |
| Suivis | Requêtes métier | exécuter une requête préparée | `PROC_REQUETES` | a venir |
| Recherche (Ctrl K) | Messagerie | les envois automatiques | `PROC_GESTEMAIL` | dans la V3 |

## Judiciaire — 39 entrée(s) propres au métier

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
| DCA | Ordonnances présidentielles | ordonnances du président, une à une | `PROC_MJUD` | a venir |
| DBE | Ordonnances présidentielles | ordonnances du président, une à une | `PROC_MJUD` | a venir |
| Affaires | Dossier judiciaire | instance, PC ou prévention | `PROC_VJUD` | a venir |
| Affaires | Correction d'instance | code affaire, nature, acte | `PROC_XAFF` | a venir |
| Affaires | Enrôlement judiciaire | mettre l'affaire au rôle | `PROC_CJUD` | dans la V3 |
| Affaires | Modifier une instance | parties, dates, événements, décision | `PROC_MJUD` | a venir |
| Affaires | Mesure provisoire | inscrire une mesure en instance | `PROC_MESIN` | a venir |
| Affaires | Nouvelle ordonnance présidentielle | une requête au président | `PROC_OPE` | a venir |
| Affaires | Documents judiciaires | la GED du judiciaire | `PROC_GEDJUD` | dans la V3 |
| Audiences | Rôles et cabinets | organiser les audiences à venir | `PROC_GESTAUDS` | dans la V3 |
| Audiences | Composition | qui siège ce jour-là | `PROC_COMPO` | a venir |
| Audiences | Préparation d'audience | plumitif avant l'audience | `PROC_PREAUD` | a venir |
| Audiences | Convocations | convoquer les parties | `PROC_GCONV` | a venir |
| Audiences | Mise au point chambres | audiences de cabinet | `PROC_MPCS` | a venir |
| Audiences | Retour d'audience | saisir ce qui a été dit | `PROC_RETAUD` | a venir |
| Audiences | Délibérés | ce qui reste à rendre | `PROC_LISTE_DELIBERES` | a venir |
| Audiences | Audiences | les dates qui approchent | `PROC_AUDIENCE` | dans la V3 |
| Décisions | Rédaction | écrire une décision | `PROC_REDA` | dans la V3 |
| Décisions | Rédaction en masse | rédiger un lot de décisions | `PROC_REDA_MASSE` | a venir |
| Décisions | Destinataires | à qui part la décision | `PROC_DEST_REDA` | a venir |
| Décisions | Signature électronique | signer les décisions | `PROC_SIGNJUD` | a venir |
| Décisions | Ordonnances à signer | la pile à signer | `PROC_ORDOSIGN` | a venir |
| Décisions | Impression légale | les décisions d'une audience | `PROC_IMPLEG` | a venir |
| Procédures collectives | Nouvelle proc. collective | PC ou prévention | `PROC_NPC` | a venir |
| Procédures collectives | Dépôts d'événement PC | événement de PC ou prévention | `PROC_DEP` | a venir |
| Procédures collectives | Dépôts PC en masse | traiter un lot de dépôts | `PROC_DEPPCM` | a venir |
| Procédures collectives | Procédure collective | corriger une PC ou prévention | `PROC_MPC` | a venir |
| Procédures collectives | Changer le juge-commissaire | en masse, dans toutes ses PC | `PROC_CHM` | a venir |
| Procédures collectives | Intégrer des créances | reprise en lot | `PROC_INTEGCREANCE` | a venir |
| Injonctions de payer | Injonction de payer | créer une IP | `PROC_IPE` | a venir |
| Injonctions de payer | Injonctions de payer | les IP en attente | `PROC_SURVIP` | a venir |
| Injonctions de payer | Suivi des injonctions de payer | signification, opposition, provision | `PROC_IPSUIVI` | a venir |
| Injonctions de payer | Ordonnances d'injonction de payer | les instances d'IP, une à une | `PROC_MJUD` | a venir |
| Suivis | Suivi dématérialisation | ce qui est parti au JAL/BODACC | `PROC_SDEMATJUD` | a venir |
| Suivis | Requêtes métier | exécuter une requête préparée | `PROC_REQUETES` | a venir |
| Recherche (Ctrl K) | Dépôts au tribunal | les dépôts judiciaires | `PROC_DEPOTJUD` | dans la V3 |
| Recherche (Ctrl K) | Modifier une créance | corriger une déclaration | `PROC_MODCREANCE` | a venir |
| Recherche (Ctrl K) | Acteurs judiciaires | juges, parquet, intervenants | `PROC_ACTEUR_JUD` | dans la V3 |
| Recherche (Ctrl K) | Messagerie | les envois automatiques | `PROC_GESTEMAIL` | dans la V3 |

## Endettement (injonctions, creances) — 14 entrée(s) propres au métier

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
| Formalités | Commandes web | traiter les commandes reçues | `PROC_COMMANDES_WEB` | dans la V3 |
| DCA | Relances comptes annuels | DCA en retard | `PROC_DCA_RELANCE` | a venir |
| DCA | Injonctions comptes annuels | passer à l'injonction | `PROC_DCA_INJ` | a venir |
| DBE | Relances bénéficiaires | DBE en retard | `PROC_DBE_RELANCE` | a venir |
| DBE | Injonctions bénéficiaires | injonction DBE | `PROC_DBE_INJ` | a venir |
| DBE | Rappels RBE | registre des bénéficiaires | `PROC_SRBE_RAPPEL` | a venir |
| DAS | Rétention d'actes | actes retenus au dépôt | `PROC_ACTRET` | a venir |
| DAS | Actes rejetés | rejets Infogreffe | `PROC_ACTREJ` | a venir |
| DAS | Actes web non transmis | commandes web bloquées avant la GED | `PROC_ACTREJ_CMD_WEB` | a venir |
| Procédures collectives | Intégrer des créances | reprise en lot | `PROC_INTEGCREANCE` | a venir |
| Injonctions de payer | Injonction de payer | créer une IP | `PROC_IPE` | a venir |
| Injonctions de payer | Injonctions de payer | les IP en attente | `PROC_SURVIP` | a venir |
| Injonctions de payer | Suivi des injonctions de payer | signification, opposition, provision | `PROC_IPSUIVI` | a venir |
| Recherche (Ctrl K) | Modifier une créance | corriger une déclaration | `PROC_MODCREANCE` | a venir |

## Tous les métiers — 154 entrée(s) communes (courrier, documents, comptabilité, réglages)

| Opération | Écran | Ce qu'on y trouve | Procédure V2 | Écran |
|---|---|---|---|---|
| Formalités | Demandes reçues | ce qu'on attend de moi | `PROC_DEMANDE` | dans la V3 |
| Formalités | Documents produits | suivre, rééditer, voir, pivoter | `PROC_DOCUMENTS_PRODUITS` | dans la V3 |
| Formalités | Immatriculation d'une société | une société naît au registre | `PROC_IMMAT` | a venir |
| Formalités | Immatriculation d'un commerçant | un commerçant naît au registre | `PROC_IMMATPP` | a venir |
| Dossiers RCS | Modification d'une société | dirigeants, siège, capital | `PROC_MB1` | a venir |
| Dossiers RCS | Modification d'un commerçant | domicile, activité, établissement | `PROC_MA1` | a venir |
| Dossiers RCS | Reprise d'un ancien dossier | personne morale ou physique | `PROC_REPRIPM` | a venir |
| Dossiers RCS | Immatriculation secondaire d'une société | l'établissement d'une société d'un autre greffe | `PROC_IMMATSEC` | a venir |
| Dossiers RCS | Immatriculation d'un agent commercial | le registre des agents commerciaux | `PROC_IMMATAC` | a venir |
| Dossiers RCS | Rapprocher des entreprises | doublons à fusionner, dossiers à séparer | `PROC_RCS_RAPP` | a venir |
| DCA | Relances des surveillances | choisir les dossiers à relancer | `PROC_RSURV` | a venir |
| DCA | Injonctions des surveillances | choisir les dossiers à enjoindre | `PROC_ISURV` | a venir |
| DAS | Actes numérisés | ce que le scanner a produit | `PROC_ACTES_NUM` | dans la V3 |
| DAS | Paraphe des livres | registres cotés et numérotés | `PROC_PARAPH` | a venir |
| DAS | Dépôts reçus au coffre-fort | documents des mandataires | `PROC_DCOFFRE` | a venir |
| DAS | Correction d'un dépôt d'actes | actes, évènements, date, INPI | `PROC_XDAS` | a venir |
| Surveillances | Console des surveillances | relancer et enjoindre par lot | `PROC_SURV` | a venir |
| Surveillances | Retour de notification démat | LRAR électroniques revenus | `PROC_RNSURVDEMAT` | a venir |
| Surveillances | Correction du casier judiciaire | rejets du casier national | `PROC_CJRECT` | a venir |
| Surveillances | Radiation d'une entreprise | commerçant, société, agent commercial | `PROC_RADIATION` | a venir |
| Surveillances | Radiation d'office | d'office, ou sur notification | `PROC_ROF` | a venir |
| Surveillances | Mention d'office | cessation, terme, régularisation | `PROC_MOF` | a venir |
| Surveillances | Mentions d'office du tribunal | ce que les jugements demandent | `PROC_EDI_MOF` | a venir |
| Surveillances | Correction d'une formalité | annonce, évènements, mentions, dépôt | `PROC_XACTION` | a venir |
| Registres et parutions | Registres du RCS | chronologique, dépôts, certifié | `PROC_REGR` | a venir |
| Registres et parutions | Avis préalable au BODACC | annoncer la vente d'un fonds | `PROC_BOAP` | a venir |
| Registres et parutions | Parutions au BODACC | certificats de parution des ventes | `PROC_BODCP` | a venir |
| Registres et parutions | Registre des procédures collectives | ouvertes, jugées ou closes entre deux dates | `PROC_LISTEPC` | a venir |
| Registres et parutions | Retours du casier judiciaire | les listes des bulletins revenus | `PROC_TRCJNRET` | a venir |
| Registres et parutions | Correction d'un dépôt de comptes | exercice, chiffres, confidentialité | `PROC_XDCA` | a venir |
| Registres et parutions | Étiquettes des déclarations | une étiquette par inscription du jour | `PROC_RETIQ1` | dans la V3 |
| Affaires | Tribunal digital | ce qui vient du portail | `PROC_VTRID` | a venir |
| Décisions | Publicités en attente | publier ce que le délibéré a rendu | `PROC_EPENATTENTE` | a venir |
| Décisions | Éditions différées | ce qui partira plus tard | `PROC_EDT_DIFF` | a venir |
| Procédures collectives | Clôture | fermer une affaire terminée | `PROC_CLOT` | dans la V3 |
| Procédures collectives | Ordonnances du juge-commissaire | contestations de créances, en série | `PROC_ORDOJC` | a venir |
| Endettement | Inscriptions d'endettement | saisir une inscription ou un lot | `PROC_CINS` | a venir |
| Endettement | Rechercher une inscription | retrouver une inscription et lire sa fiche | `PROC_RECHERCHE_INSCRIPTIONS` | a venir |
| Endettement | Inscriptions en masse | contrôler et valider les lots reçus | `PROC_INS_M` | a venir |
| Endettement | Surveillances reçues | accepter ou rejeter les demandes de surveillance | `PROC_INS_S` | a venir |
| Endettement | Radier une inscription | radiation totale sur un acte | `PROC_RADINS` | a venir |
| Endettement | Renouveler une inscription | avant sa péremption | `PROC_REN` | a venir |
| Endettement | Corriger une inscription | tout son contenu, sa radiation | `PROC_XINS` | a venir |
| Endettement, cas particuliers | Supprimer une inscription | saisie par erreur | `PROC_XXINS` | a venir |
| Endettement, cas particuliers | Transférer des inscriptions | d'un débiteur à un autre | `PROC_TRA_INS` | a venir |
| Endettement, cas particuliers | Renouveler le privilège du Trésor | les inscriptions d'un débiteur | `PROC_RENTP` | a venir |
| Suivis | Notifications | échanges entre greffes | `PROC_VNOTIF` | a venir |
| Suivis | Demandes FNIG | alimenter le fichier des interdits | `PROC_FNIG` | a venir |
| Suivis | Retours LRAR | accusés de réception | `PROC_RETOURLRAR` | a venir |
| Suivis | Lettres recommandées | saisir, bordereau, retours, NPAI | `PROC_RECOMMANDES` | dans la V3 |
| Suivis | Coffre-fort | les pièces mises à l'abri | `PROC_COFFRE_FORT` | dans la V3 |
| Suivis | Documents à transmettre | tribunal digital et coffre-fort | `PROC_TRANSDOC` | a venir |
| Tarifs | Articles tarifaires | prix et TVA de chaque article | `PROC_ARTICLE` | a venir |
| Tarifs | Catégories d'articles | les catégories des articles | `PROC_ARTCAT` | a venir |
| Tarifs | Groupes d'articles | TVA et compte de vente des articles | `PROC_ARTGROUPE` | a venir |
| Tarifs | Charges | BODACC, INPI et débours | `PROC_ARTGESTION2` | a venir |
| Tarifs | Taux de TVA | les taux et leurs comptes | `PROC_ARTTVA` | a venir |
| Tarifs | Édition des tarifs | le tarif en vigueur, prix TTC | `PROC_ARTEDITTARIF` | a venir |
| Expresso | Modes de paiement | codes, types et banques | `PROC_GESTMODEPAIEMENT` | a venir |
| Expresso | Paramètres du greffe | rompus, Trésor, RIB, lettres-chèques | `PROC_PARAM` | a venir |
| Expresso | Facturation Expresso | les paramètres de facturation | `PROC_PARAMEXPRESSO` | a venir |
| Expresso | Droits Expresso | les menus d'Expresso de chaque compte | `PROC_GESTDROITSEXP` | a venir |
| Clients | Clients en compte | la liste et la fiche des clients | `PROC_GCLIENT` | a venir |
| Clients | Balance des clients | le solde de chaque client en compte | `PROC_CLIBALANCE` | a venir |
| Clients | Relevé de compte | les relevés des clients en compte | `PROC_RELCLI` | a venir |
| Clients | Factures impayées | relancer les factures par lot | `PROC_FIMP` | a venir |
| Clients | Créances clients | état des créances hors comptes | `PROC_CREANCESCLI` | a venir |
| Clients | Tiers payeurs | les payeurs principaux | `PROC_GESTTIERSPAYEURS` | a venir |
| Clients | Clients divers | rechercher, corriger, fusionner | `PROC_CLIDIVERS` | a venir |
| Clients | Provisionner un compte | l'encaissement d'une provision | `PROC_CLIPROVI` | a venir |
| Éditions des clients | Liste des clients | la liste imprimée des clients | `PROC_CLILISTE` | a venir |
| Éditions des clients | Étiquettes des clients | les étiquettes des clients cochés | `PROC_CLIETIQUETTE` | a venir |
| Éditions des clients | Évolution du CA | le CA de chaque client, mois par mois | `PROC_CLIEVOLSOLDE` | a venir |
| Encaissements | Gestion commerciale | rejeter, annuler, commenter un encaissement | `PROC_GCOM` | a venir |
| Encaissements | Recherche d'encaissements | retrouver un règlement, l'exporter | `PROC_RECHENC` | a venir |
| Encaissements | Chèques rejetés | les rejets et leurs lettres | `PROC_REJET` | a venir |
| Encaissements | Journal de caisse | les encaissements d'une période | `PROC_JCAISSE` | a venir |
| Encaissements | Journal des ventes | les articles vendus d'une période | `PROC_JVENTE` | a venir |
| Encaissements | Encaissements non utilisés | les trop-perçus à rembourser | `PROC_NONUTIL` | a venir |
| Encaissements | État d'une affaire | factures, versements et tarifs d'une affaire | `PROC_ETATAFFAIRE` | a venir |
| Encaissements | Libérer une affaire | les affaires restées ouvertes | `PROC_LIBAFFAIRE` | a venir |
| Comptes de tiers | Trop-perçus | rembourser ou passer en profit | `PROC_TROPPERCU` | a venir |
| Comptes de tiers | Comptes des mandataires | les comptes PC de chaque tiers payeur | `PROC_CPTEMANDATAIRE` | a venir |
| Comptes de tiers | Centralisation des avocats | valider le mois, imprimer le compte | `PROC_CENTRAVOC` | a venir |
| Comptes de tiers | Statistiques des clients divers | doublons, inutilisés, export excel | `PROC_CLIDIVSTATS` | a venir |
| Banque | Remise en banque | le bordereau des encaissements | `PROC_REMBANQ` | a venir |
| Banque | Suivi des encaissements | les soldes des comptes bancaires | `PROC_SUIVIENCAISS` | a venir |
| Banque | Lettres-chèques groupées | rembourser les trop-perçus | `PROC_LCGROUPEES` | a venir |
| Banque | LC des clients en compte | rembourser les comptes créditeurs | `PROC_LCCLTCPTE` | a venir |
| Banque | Lettres-chèques des notifications | payer les notifications aux greffes | `PROC_EDNOTIF` | a venir |
| Banque | Chèques émis | les remboursements d'une période | `PROC_EDCHQEMIS` | a venir |
| Banque | Chèques émis perdus | les lettres-chèques ratées ou perdues | `PROC_ENCPERDUS` | a venir |
| Banque | Banques | comptes, modes et lettres-chèques | `PROC_GESTBANQ` | a venir |
| Expertises | Comptes d'expertises | approvisionner, visualiser un compte | `PROC_EXPERTCOMPTES` | a venir |
| Expertises | Écritures des comptes d'expertises | réceptionner, modifier, supprimer | `PROC_EXPERTECRITURES` | a venir |
| Expertises | Rapprochement des expertises | pointer les écritures d'une banque | `PROC_EXPERTERB` | a venir |
| Expertises | Éditions des expertises | balance, journal, grand livre | `PROC_EXPERTBALANCE` | a venir |
| Expertises | Banques d'expertises | les comptes des consignations | `PROC_GESTBANQEXP` | a venir |
| Expertises | Transfert compte à compte | d'une banque d'expertise à l'autre | `PROC_EXPERTTRANSFERT` | a venir |
| BODACC et statistiques | Gestion du BODACC | payer et suivre les factures BODACC | `PROC_BODACCGESTION` | a venir |
| BODACC et statistiques | Relevé BODACC | les annonces du trimestre | `PROC_RELVEBOD` | a venir |
| BODACC et statistiques | Rapport FIBEN | la transmission FIBEN du mois | `PROC_EDIFIBEN` | a venir |
| BODACC et statistiques | Statistiques | encaissements et ventes d'une période | `PROC_STATS` | a venir |
| BODACC et statistiques | Statistiques internes | judiciaires, procédures, web, activités | `PROC_STATINTERNES` | a venir |
| BODACC et statistiques | Régénération d'une ligne d'édition | la ligne d'édition d'une facture | `PROC_REGENLIGNE` | a venir |
| BODACC et statistiques | Vérification de la base | numérotation et cohérence des factures | `PROC_VERIFBASE` | a venir |
| Comptes PC | Provision multi-compte PC | un encaissement sur plusieurs comptes | `PROC_PCENCAISS` | a venir |
| Comptes PC | Saisie rapide de factures PC | une facture par ligne | `PROC_FACTPCMASSE` | a venir |
| Comptes PC | Saisie rapide d'actes d'huissiers | les actes, débours seuls | `PROC_FACTPCMASSEACTE` | a venir |
| Comptes PC | Tiers payeur par défaut | le compte et le payeur d'une PC | `PROC_PAYEURAFFECT` | a venir |
| Comptes PC | Gestion des comptes PC | relevé, sommeil, perte et profit, avoir | `PROC_RELCPTEPC` | a venir |
| Comptes PC | Affectation des écritures PC | le tiers payeur de chaque écriture | `PROC_PCCHANGEPYEUR` | a venir |
| Créances PC | Créances d'une PC | ajouter une créance admise ou contestée | `PROC_CREANCEPC` | a venir |
| Créances PC | Contrôle des créances en attente | contrôler puis intégrer les créances | `PROC_CREANCECTRL` | a venir |
| Créances PC | Créances intégrées d'une PC | rééditer ou supprimer une créance | `PROC_CREANCESREEDIT` | a venir |
| Trésor et états PC | Ordonnances au Trésor | demander au Trésor les comptes dus | `PROC_PCORDTRESOR` | a venir |
| Trésor et états PC | PC demandées au Trésor | refaire une demande au Trésor | `PROC_PCTPG` | a venir |
| Trésor et états PC | État des comptes PC | facturé et encaissé par tiers payeur | `PROC_PCETAT` | a venir |
| Trésor et états PC | Liste des encaissements PC | les provisions des comptes PC | `PROC_PCLENCAISS` | a venir |
| Trésor et états PC | Écritures par tiers payeur | les tiers payeurs en dû et leur relevé | `PROC_RECAPPCPYEUR` | a venir |
| Trésor et états PC | Ventilation du coût des PC | huissiers, journal, notifications… | `PROC_PCREPART` | a venir |
| Comptabilité | Saisie des écritures | une pièce, ou des pièces par lot | `PROC_COMPTA_ECRITURES` | a venir |
| Comptabilité | Pièces comptables | reprendre, copier, contrepasser | `PROC_COMPTA_PIECES` | a venir |
| Comptabilité | Recherche d'écritures | retrouver une écriture, l'exporter | `PROC_COMPTA_RECHERCHE` | a venir |
| Comptabilité | Modèles d'écritures | les pièces types et leur échéance | `PROC_COMPTA_MODELES` | a venir |
| Comptabilité | Import d'écritures | intégrer le fichier d'un cabinet | `PROC_COMPTA_IMPORT` | a venir |
| Comptabilité | Clôture des journaux | figer les écritures d'un mois | `PROC_CLOTJOURNAUX` | a venir |
| Plan et exercices | Plan comptable | les comptes et leur nature | `PROC_CPTPLAN` | a venir |
| Plan et exercices | Journaux comptables | contrepartie, compteur, favoris | `PROC_COMPTA_JOURNAUX` | a venir |
| Plan et exercices | Exercices comptables | ouvrir, pré-clôturer, clôturer | `PROC_COMPTA_EXERCICE` | a venir |
| Plan et exercices | Fournisseurs | payés par lettre-chèque | `PROC_COMPTAFOURN` | a venir |
| Plan et exercices | LC des fournisseurs | éditer les lettres-chèques | `PROC_COMPTA_LCFOURN` | a venir |
| Plan et exercices | Correction d'erreur | PC sans client, factures sans demande | `PROC_MOULINETTEPC` | a venir |
| Trésorerie et TVA | Comptabilisation des journées | figer factures et encaissements | `PROC_FIGER_EXP` | a venir |
| Trésorerie et TVA | Passage en comptabilité | transférer les remis en banque | `PROC_PASSAGE_COMPTA` | a venir |
| Trésorerie et TVA | Rapprochement bancaire | pointer les relevés de banque | `PROC_ETAT_RAPPROCHEMENT` | a venir |
| Trésorerie et TVA | Éditions comptables | journal, grand livre, balance | `PROC_COMPTA_EDIT` | a venir |
| Trésorerie et TVA | Édition de TVA | l'état mensuel de TVA | `PROC_JTVA` | a venir |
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
| Recherche (Ctrl K) | Dates de travail | la date du greffe | `PROC_GESTDATE` | a venir |
| Recherche (Ctrl K) | Paramètres | le scanner de l'agent | `PROC_PARAMETRES` | dans la V3 |
| Recherche (Ctrl K) | Impressions | files, lots, imprimantes, en attente | `PROC_IMPRESSIONS` | dans la V3 |
| Recherche (Ctrl K) | Qui voit quoi | la recherche dans les autres greffes | `PROC_VISIBILITE_RECHERCHE` | dans la V3 |
