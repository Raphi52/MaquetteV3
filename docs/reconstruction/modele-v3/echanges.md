# Les échanges avec l'extérieur

Lot 24 du plan-ed72ac5b (01/01/2027), schéma `edi`. Le format des fichiers envoyés et reçus est fixé par des tiers : seul change l'endroit où la V3 range ce qu'elle sait.

## 1. Les lettres recommandées

| Pièce | Fichier |
|---|---|
| Migration | `Base/migrations/EDI-024_recommandes.sql` |
| Règles d'import et de contrôle | `Serveur/Import/ReglesRecommandes.cs` |
| Jeux d'essai | `tests/Communs/LiensDuJeu.Recommandes.cs` : `jeu.LettreSuivieV2`, `jeu.EnvoiRecommandeV2`, `jeu.StatutRecommandeV2` |

| Table de RIG v2 | Table V3 |
|---|---|
| `LETTRE_RECOMMANDEE` (l'envoi), `LRAR_INFOS` (le suivi) | `edi.LettreRecommandee`, une seule ligne par lettre |
| `LRAR_DEMAT` | `edi.StatutRecommande` |
| `PARAM_LRAR_INFOS` | `edi.TypeRetourRecommande` |
| `SUIVI_ENVELOPPE_CODE_STATUT` | `edi.CodeStatutPoste` |

1. **Une lettre est suivie quand `TypeLettre` est renseigné.** Tout lecteur du suivi filtre dessus : c'est ce que disait la présence d'une ligne dans `LRAR_INFOS`.
2. **Le numéro n'est unique que parmi les lettres suivies** : La Poste a redonné en 2008 des numéros de 2003, tapés à la main dans les anciens envois.
3. **Un numéro tapé avec des espaces ne rejoint pas le suivi du même numéro.** 271 envois de RIG_DEV portent un numéro d'essai, et leur édition est d'un autre mois.
4. **Le destinataire reste écrit sur la lettre** : il est celui de l'enveloppe, ce jour-là.
5. **Le non-inscrit d'une lettre est son dossier** (`IdDossier`), comme partout.
6. **Un statut inconnu de la liste y entre inactif**, son code pour seul nom.
7. **Non repris** : les quatre dates d'avant le type de retour, que RIG v2 avait déjà traduites ; l'état de traitement d'un statut, qui valait 1 partout.

## 2. Les commandes web (EDI-025)

`edi.CommandeWeb` est `COMMANDE_WEB` : une commande reçue d'Infogreffe (`IG`), du site du greffe (`SL`) ou saisie au guichet (`MAN`). Une commande est unique par greffe, référence et numéro de suivi.

- **Ce qui se lit** : la demande (`rcs.Demande`), l'adresse reçue et l'adresse corrigée (`rcs.Adresse`), l'agent qui l'a traitée (`soc.Compte`).
- **Ce qui ne se reprend pas** : `CMDWB_SITE_LOCAL`, qui redit l'origine (vérifié sur toutes les lignes de RIG_DEV).
- **Ce que la table refuse** : une famille hors de 2, 5, 11, 12 et 13, un état hors de S, A, T, V et R. RIG_DEV n'en porte aucune.
- **Le flux reçu** (`Flux`) est gardé à l'octet près : c'est lui que l'on relit pour la livraison et pour la réponse à Infogreffe.
- **Dans un jeu d'essai** : `jeu.CommandeWebV2`, aux colonnes de RIG v2 (`tests/Communs/LiensDuJeu.CommandesWeb.cs`).

## 3. Infogreffe, l'INPI, l'INSEE et le Tribunal digital (EDI-026)

Règles d'import : `Serveur/Import/ReglesPartenaires.cs`. Jeux d'essai : une vue par table V3, aux colonnes de RIG v2 (`jeu.KbisTransmisV2`, `jeu.AvisInseeV2`…).

| Table de RIG v2 | Table V3 |
|---|---|
| `KBIS_XML` | `edi.KbisTransmis` |
| `CFE_LIASSE_XML_FILE`, `CFE_LOT_ACTION` | `edi.LiasseEnvoyee` (`NumeroOrdre` renseigné : l'ancien format) |
| `CFE_LIASSE_XML`, `CFE_LOT_DESTINATAIRE` | `edi.LiasseDestinataire` (`CreeLe` vide : l'ancien format) |
| `AVISIR`, `AVISIR_HISTO` | `edi.AvisInsee` |
| `SIREN_EN_LIGNE` | `edi.DemandeSiren` |
| `DEMANDE_EDITION_TRIBUNAL_DIGITAL`, `TRIBUNAL_DIGITAL_ENVOI` | `edi.EnvoiTribunalDigital` : une édition et son départ, une seule ligne |
| `TRIBUNAL_DIGITAL_NATURE_DOC`, `CFE`, `TYPE_LIASSE_CFE`, `CHAMBRE_METIER` | `edi.NatureDocumentTribunal`, `rcs.CentreFormalites`, `rcs.TypeLiasse`, `ref.ChambreMetier` |

- **Un Kbis dont la demande n'existe plus** perd ce lien : aucune clé ne le tenait dans RIG v2.
- **Un envoi au Tribunal digital** se fait en remplissant `Etat` : vide, l'édition est destinée mais pas encore partie.
- **L'historique des avis et des retours d'organismes** est gardé, même quand aucun écran ne le montre (`tests/ModeleV3Check/Program.cs`, `ColonnesInscrites`).

## 4. Les annonces légales (EDI-027)

Règles d'import : `Serveur/Import/ReglesAnnonces.cs`. Jeux d'essai : `tests/Communs/LiensDuJeu.Annonces.cs` (`jeu.AnnonceV2`, `jeu.AnnonceJalV2`, `jeu.BordereauV2`…).

| Table de RIG v2 | Table V3 |
|---|---|
| `BODACC`, `PUBLICITE` | `edi.Annonce` ; `Support` dit laquelle : `Bodacc` ou `Journal` |
| `BORDEREAU`, `BORDEREAU_JAL` | `edi.Bordereau`, même colonne `Support` |
| `TYPE_BODACC`, `TYPE_JAL` | `edi.TypeAnnonce`, même colonne `Support` |
| `BODACC_RCS_XML`, `BODACC_RCS_XML_DET` | `edi.AnnonceContenu`, `edi.AnnoncePersonne` |
| `BODACC_MODIF`, `BODACC_PAIEMENT` | `edi.RectificatifAnnonce`, `edi.PaiementAnnonce` |
| `INPI_TRANS_DEPOT_IMR`, l'état d'une annonce chez Infogreffe (`BDCCR_INFOG_*`) | `edi.Transmission`, une ligne par envoi à un partenaire |
| `JOURNAL_ANNONCES`, `BODACC_CATEGORIE`, `MOTIF_REJET_BODACC`, `SYNONYME_BODACC` | `edi.JournalAnnonces`, `edi.CategorieAnnonce`, `edi.MotifRejetAnnonce`, `edi.ZoneRectifiee` |
| `CODE_EDI_*`, `CODE_MOTIF_INPI` | `edi.EquivalenceCode` |

1. **Une annonce du BODACC garde son numéro ; celle d'un journal en prend un neuf**, parce que les deux suites se croisaient. L'ancien reste dans `IdV2`.
2. **Le numéro d'annonce n'est pas une clé.** Il recommence à chaque parution, et un rejet n'en a pas.
3. **L'identité dans `edi.AnnonceContenu` est figée** : c'est le texte publié, il ne suit pas le dossier. Seules les adresses pointent vers `rcs.Adresse`.
4. **Ce que l'INPI admet comme motif** (réclamation, refus) est écrit dans `InpiReponses.Admis`, relevé sur les 13 lignes de `CODE_MOTIF_INPI` : c'est la règle du guichet unique, la même pour tous les greffes.
5. **Un rectificatif et les blocs d'avant le XML** sont gardés sans qu'un écran les montre.

## 5. La Banque de France, les mentions d'office et les registres européens (EDI-028)

Règles d'import : `Serveur/Import/ReglesBanqueDeFrance.cs`. Jeux d'essai : `tests/Communs/LiensDuJeu.BanqueDeFrance.cs`.

| Table de RIG v2 | Table V3 |
|---|---|
| `EDI_BDF_RCS`, `EDI_BDF` | `edi.AvisBanqueFrance` ; `Nature` dit laquelle : avis du registre ou avis d'un jugement |
| `EDI_MOF` | `edi.MentionTransmise` |
| `BRIS_NOTIF` | `edi.NotificationBris` |

1. **Un avis garde le numéro du fichier parti**, pas un lien vers ce fichier : il est dans la base commune, et les fichiers d'avant la reprise n'y sont pas.
2. **Le jour de la bascule**, un avis extrait dont le fichier n'est pas encore parti se réextrait : le flux en attente porte l'ancien numéro.

## 6. Les inscriptions et les surveillances reçues des créanciers (EDI-029)

Règles d'import : `Serveur/Import/ReglesInscriptionsRecues.cs`. Jeux d'essai : `tests/Communs/LiensDuJeu.InscriptionsRecues.cs` (`jeu.LotInscriptionV2`, `jeu.InscriptionRecueV2`…).

| Table de RIG v2 | Table V3 |
|---|---|
| `EDI_IM_CREANCIER`, `EDI_IM_LOT`, `EDI_IM_DEBITEUR` | `edi.CreancierEmetteur`, `edi.LotInscription`, `edi.DebiteurRecu` |
| `EDI_IM_INSCRIPTION`, `EDI_IM_ORIGINE` | `edi.InscriptionRecue` : une seule ligne ; les colonnes « Recu » et « Recue » gardent ce que le créancier a envoyé |
| `EDI_IM_TARIF`, `EDI_IM_MOTIF_REJET`, `EDI_IS_MOTIF_REJET` | `edi.TarifInscription`, `edi.MotifRejetInscription`, `edi.MotifRejetSurveillance` |
| `EDI_IS_LOT`, `EDI_IS_DEBITEUR` | `edi.LotSurveillance`, `edi.DebiteurSurveille` |
| `EDI_IS_CATALOGUE` | `edi.EquivalenceCode`, partenaire `Surveillances` |
| `DEBITEUR_TRANSCOD_NUMDEB` | `edi.SocieteSurveillee` ; `edi.DebiteurExperian` dit quel débiteur d'inscription porte quel numéro (EDI-228) |
| `REJET_SERPENT` | `edi.RejetExperian` (EDI-228) |
| `EXPERIAN_HISTO_CENTRALISATION` | `edi.EvenementTransmis` |

1. **Le numéro d'une société surveillée est celui que les partenaires connaissent** : il ne change jamais. L'entreprise disparue laisse son numéro, sans lien : il ne se redonne pas.
2. **Une entreprise disparue laisse un lien vide**, sur un débiteur reçu comme ailleurs. L'écran dit alors qu'aucune entreprise n'est choisie ; RIG v2 disait qu'elle n'existait plus.
3. **Les noms restent écrits sur la ligne reçue** : c'est ce que le créancier a envoyé, pas une fiche du greffe.
4. **`edi.EvenementTransmis` est repris, pas archivé** : l'envoi suivant d'une instance reprend le rang du dernier événement. Ceux d'une instance disparue (987) ne sont pas repris.

## 7. Les notifications aux autres greffes (EDI-030)

Règles d'import : `Serveur/Import/ReglesNotificationsGreffes.cs`. Jeux d'essai : `tests/Communs/LiensDuJeu.NotificationsGreffes.cs`.

| Table de RIG v2 | Table V3 |
|---|---|
| `NOTIFICATION_RCS_XML`, `NOTIFICATION_JUD_XML`, `NOTIFICATION_RCS` | `edi.NotificationGreffe` ; `Domaine` dit laquelle : registre, tribunal, ou papier d'avant les flux |
| `NOTIFICATION_RCS_XML_MANDATAIRE`, la description de `NOTIFICATION_RCS_XML_DETAIL` | sur la ligne de la notification |
| `TYPE_NOTIFICATION_RCS_XML` | `edi.NotificationObjet` |
| `TYPE_NOTIFICATION` | `edi.TypeNotification` |

1. **L'autre greffe connaît une notification par son `Identifiant`**, pas par son `Id` : deux notifications de domaines différents peuvent avoir le même. Une notification neuve le prend dans une suite.
2. **`Reglement` dit ce que le greffe doit** : à régler, rejetée, supprimée, réglée. RIG v2 l'écrivait avec des numéros d'encaissement 0, 1 et -1.
3. **Le débiteur est un dossier**, inscrit ici ou non : un seul lien au lieu de deux.
4. **La suppression d'un évènement garde son numéro** (`NumeroEvenementSupprime`) : la ligne n'existe plus, mais le flux la nomme.

## 8. Les dépôts dématérialisés (EDI-060, EDI-061)

Règles d'import : `Serveur/Import/ReglesDepotsDemat.cs`. Jeux d'essai : `tests/Communs/LiensDuJeu.DepotsDemat.cs` (`jeu.ComptesRecusV2`, `jeu.LiasseRecueV2`…), tirés de ces règles.

| Table de RIG v2 | Table V3 | Vue de sa nature |
|---|---|---|
| `DEMAT_DCA` | `edi.DepotDemat`, `edi.DepotComptes` | `edi.ComptesRecus` |
| `DEMAT_LIASSE_CFE`, `DEMAT_DAS`, `DEMAT_RSM` | `edi.DepotDemat` | `edi.LiasseRecue`, `edi.ActesRecus`, `edi.SureteRecue` |
| `DEMAT_NOTIF`, `DEMAT_NOTIF_CT` | `edi.DepotDemat` | `edi.NotificationRecue`, `edi.ReponseNotificationRecue` |
| `DEMAT_CFEC_AJMJ` | `edi.DepotDemat` | `edi.DepotMandataire` |
| `DEMAT_RPJC_ENR`, `DEMAT_RPJC_TRCNC` | `edi.DepotDemat` | `edi.EnrolementRecu`, `edi.ConclusionsRecues` |
| `DEMAT_RPJC_INS` | `edi.DepotDemat`, `edi.MiseAJourAvocat` | `edi.AvocatRecu` |
| `DEMAT_RPJC_REN`, `DEMAT_TRIBUNAL_DIGITAL_REN` | `edi.DepotDemat`, `edi.DemandeRenvoi` | `edi.RenvoiRecu` |
| `DEMAT_TRIBUNAL_DIGITAL_CREFO`, `WEB_DEMANDE`, `DIVERGENCE_DEMAT`, `DEMAT_RAPTURE` | `edi.DepotDemat` | `edi.DepotTribunalDigital`, `edi.DemandeSiteWeb`, `edi.DivergenceRecue` ; le retour d'audience n'en a pas |
| `DEMAT_MAJFO`, `DEMAT_MAJFO_DCA`, `DEMAT_RPJC_REN_HISTO`, `DEMAT_RSM_LOG` | `edi.EchangeDepot` | `edi.MessageFormalite`, `edi.MessageComptes` ; les deux autres n'en ont pas |
| les XML, JSON et fichiers de toutes ces tables | `edi.DepotContenu` | une colonne par nature de contenu |
| `DEMAT_CREFO_PJ`, `DEMAT_CFEC_AJMJ_VIDIGED`, `DEMAT_NOTIF_FICHIERS`, `DEMAT_NOTIF_CT_FICHIERS` | `edi.PieceDepot` | |
| `DEMAT_PJ_CONTROLE`, `DEMAT_TARIF`, `DEMAT_PAIEMENT`, `CNBF_CORRESP_STRUCTURE` | `edi.ControlePiece`, `edi.TarifDepot`, `edi.PaiementDepot`, `edi.StructureAvocat` | |
| `EMETTEUR_CREFO_MAJFO`, `TYPE_PJ_CREFO`, `DEMAT_CFEC_AJMJ_TYPE_DEPOT`, `DEMAT_RPJC_REN_MOTIF_RENVOI` | `edi.Emetteur`, `edi.TypePieceDepot`, `edi.TypeDepotMandataire`, `edi.MotifRenvoi` | |
| `DEMAT_ETAT`, `DEMAT_DCA_ETAT`, `DEMAT_ARCHIVAGE_ETAT`, `DEMAT_RECEN_ETAT`, `ETAT_DEMAT_NOTIF` | libellés dans le code (`ListeDeCodes.Fermees`) | |
| `AUDIT_IMPORT_RAPTURE`, `BODACC_AUTO_ERREUR` | `soc.Journal`, `soc.ErreurTechnique` | |

1. **Un écran lit et corrige la vue de la nature, et ajoute dans la table** (`GesteEnCours.InsererAsync`) : quinze tables de RIG v2 avaient le même tronc, mais pas les mêmes colonnes.
2. **`NumeroDossier` est le nom du dossier des pièces sur le partage** : le numéro de RIG v2 d'un dépôt repris, le sien sinon. Un dépôt né dans la V3 a un numéro à partir de 10 000 000 : aucun ne peut tomber sur le dossier d'un autre.
3. **Un dépôt de comptes garde son numéro de RIG v2** (les analyses le citent) ; les autres en prennent un neuf, l'ancien reste en `IdV2`.
4. **Un nom déclaré reste écrit sur la ligne reçue** (payeur, avocat, déposant) : c'est ce que le portail a envoyé, pas une fiche du greffe. Aucune personne n'est créée à l'import.
5. **`Emetteur` n'a pas de clé étrangère** : les portails envoient des codes que la liste de RIG v2 n'a pas.
6. **Un contenu se garde tel que reçu**, dans sa ligne de `edi.DepotContenu` : lire la liste des dépôts ne lit plus leurs fichiers.
7. **L'empreinte d'une analyse de comptes change une fois** : elle porte le nom des colonnes. Une analyse gardée d'avant est dite périmée, et se relance.
8. **Une ligne de RIG v2 qui n'est d'aucun dépôt** (une pièce que rien ne rattache) n'est pas reprise ; l'import la compte à part.
