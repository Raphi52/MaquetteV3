# Le menu Endettement de RIG v2, entrée par entrée

Plan-502d009e, lot 9 (31/12/2026). Les 49 entrées lues dans `MENU_SOUSMENU_PROCESSUS` de RIG_DEV (`ADMI_END`, `CIV_END`, `INS_ACTI`, `MARGIN`, `RADINS`), et l'écran de la V3 qui fait la même chose.
Sauf mention contraire, l'écran est au menu « Endettement » ou « États et registres ». La recherche du menu connaît aussi les mots du greffier : nantissement, crédit-bail, gage, privilège, warrant…

## Administration

| Code V2 | Entrée de RIG v2 | Dans la V3 | Constat |
|---|---|---|---|
| CNAV | Création d'un navire | « Bateaux et navires » | reprise |
| CREANREP | Création de créancier répertorié | « Créanciers répertoriés » | reprise |
| XCREANREP | Modification d'un créancier répertorié | « Créanciers répertoriés », en ouvrant sa fiche | reprise |
| REGE | Tenir les registres et répertoires de l'endettement | « Registres du RCS », menu « Registres et parutions » | reprise, avec les autres registres du greffe : une seule édition pour tous |
| STATNANTI | Statistique nantissement | « Statistiques des nantissements » | reprise |
| TRA_INS | Transfert d'inscriptions d'un débiteur à un autre | « Transférer des inscriptions » | reprise ; l'entreprise d'arrivée doit déjà être connue du greffe, RIG v2 savait la créer en chemin (1 demande depuis 2025) |
| XINSH | Inscription d'endettement Historique | aucune | écart voulu : ancienne saisie de reprise d'inscriptions passées, sans objet une fois la base reprise (1 demande depuis 2025). L'historique d'une inscription se lit dans sa fiche, « Rechercher une inscription » |
| XXINS | Suppression d'une inscription | « Supprimer une inscription » | reprise ; RIG v2 refusait de supprimer une hypothèque déjà transmise à la blockchain, la V3 ne transmet rien |

## Consultations

| Code V2 | Entrée de RIG v2 | Dans la V3 | Constat |
|---|---|---|---|
| LET_BAT | Commander un état d'inscription par bateau | « Bateaux et navires », état depuis la fiche du navire | reprise ; un bateau fluvial sort dans l'état de son débiteur, comme dans RIG v2 |
| RECH_NAV | Recherche de navires | « Bateaux et navires » | reprise |
| RRME | Éditer le registre des réquisitions en matière d'endettement | « Registre des réquisitions » | reprise |
| VINS | Consulter une inscription d'endettement | « Rechercher une inscription » | reprise |

## Inscriptions

| Code V2 | Entrée de RIG v2 | Dans la V3 | Constat |
|---|---|---|---|
| CINS | Saisie d'une inscription d'endettement | « Saisir une inscription » | reprise |
| CINSM | Saisie en masse des inscriptions | « Saisir une inscription », « Par lot » | reprise |
| INS_AN | Privilège de l'ANAEM | « Saisir une inscription », type « Privilège de l'ANAEM » | reprise |
| INS_CB | Crédit-bail | « Saisir une inscription », type « Crédit-bail » | reprise |
| INS_CN | Certificat de non paiement | « Saisir une inscription », type « Certificat de non-paiement » | reprise |
| INS_DC | Déclaration de créance | « Saisir une inscription », type « Déclaration de créance » | reprise |
| INS_FA | Nantissement de fonds artisanal | « Saisir une inscription », type « Nantissement de fonds artisanal » | reprise |
| INS_FAG | Nantissement de fonds agricole | « Saisir une inscription », type « Nantissement de fonds agricole » | reprise |
| INS_FC | Nantissement de fonds de commerce | « Saisir une inscription », type « Nantissement de fonds de commerce » | reprise |
| INS_GD | Gage sans dépossession | « Saisir une inscription », type « Gage sans dépossession » | reprise |
| INS_GS | Gage des stocks | « Saisir une inscription », type « Gage de stocks » | reprise |
| INS_HF | Hypothèque fluviale | « Saisir une inscription », type « Hypothèque fluviale » | reprise |
| INS_LM | Convention de location mobilière | « Saisir une inscription », type « Location » | reprise |
| INS_M | Inscriptions en masse | « Inscriptions en masse » | reprise |
| INS_MI | Mesure d'inaliénabilité | « Saisir une inscription », type « Inaliénabilité » | reprise |
| INS_MO | Nantissement d'outillage et de matériel d'équipement | « Saisir une inscription », type « Nantissement d'outillage » | reprise |
| INS_NJ | Nantissement judiciaire | « Saisir une inscription », type « Nantissement judiciaire du fonds » | reprise |
| INS_NJSC | Nantissement judiciaire de parts d'une société civile | « Saisir une inscription », type « Nantissement judiciaire de parts de SCI » | reprise |
| INS_PD | Prêts autorisés et délais de paiement | « Saisir une inscription », type « Prêt et délai » | reprise |
| INS_PE | Protêt d'effet de commerce | « Saisir une inscription », type « Protêt » | reprise |
| INS_PROX | Proxénétisme | « Saisir une inscription », type « Proxénétisme » | reprise |
| INS_PT | Privilège du Trésor public | « Saisir une inscription », type « Privilège du Trésor » | reprise |
| INS_RP | Clause de réserve de propriété | « Saisir une inscription », type « Réserve de propriété » | reprise |
| INS_S | Validation des mises sous surveillance Infogreffe | « Surveillances reçues » | reprise |
| INS_SC | Nantissement de parts d'une société civile | « Saisir une inscription », type « Nantissement de parts de SCI » | reprise |
| INS_SS | Privilège de la sécurité sociale | « Saisir une inscription », type « Privilège de la Sécurité sociale » | reprise |
| INS_VF | Privilège de vendeur de fonds de commerce | « Saisir une inscription », type « Privilège du vendeur » | reprise |
| INS_WW | Warrant | « Saisir une inscription », type « Warrant » | reprise |
| INSBAT | Immatriculation d'un bateau (déclaration de propriété) | « Bateaux et navires » | reprise sans demande ni facture propres à la déclaration : aucune demande depuis 2025 |
| REN | Renouvellement d'une inscription | « Renouveler une inscription » | reprise |
| RENTP | Renouvellement du privilège du Trésor | « Renouveler le privilège du Trésor » | reprise |
| XINS | Corriger une inscription | « Corriger une inscription » | reprise |

## Mentions marginales

| Code V2 | Entrée de RIG v2 | Dans la V3 | Constat |
|---|---|---|---|
| INS_NJD | Inscription définitive de nantissement judiciaire | « Mentions en marge », « Nantissement judiciaire définitif » | reprise |
| INS_NJSCD | Inscription définitive de nantissement judiciaire de parts | « Mentions en marge », « Nantissement judiciaire de parts définitif » | reprise |
| MMA | Porter une mention en marge | « Mentions en marge » | reprise |
| MMABAT | Porter modification sur un bateau | « Bateaux et navires » | reprise sans demande propre au bateau : aucune n'a jamais été créée ; la mention sur l'inscription passe par « Mentions en marge » |

## Radiations

| Code V2 | Entrée de RIG v2 | Dans la V3 | Constat |
|---|---|---|---|
| RAD_INS | Radiation d'une inscription | « Radier une inscription » | reprise |

## Ce que la V3 ajoute

- « État d'endettement » : l'état d'un débiteur, néant compris, sans passer par une réquisition.
- Une seule recherche d'inscription, par numéro, débiteur, SIREN ou créancier, avec l'historique dans la fiche.
