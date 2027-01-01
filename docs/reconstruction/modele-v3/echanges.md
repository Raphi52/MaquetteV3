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
