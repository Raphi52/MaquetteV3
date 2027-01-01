# Tirages au sort du lot 25 du plan-30d57fd7 : relances, demandes au Trésor, comptes des procédures (01/01/2027)

Demandes tirées au sort dans RIG_DEV, rejouées par les écrivains de la V3 sur une copie de RIG_DEV, comparées table par table à ce que RIG v2 2026.6.6 avait écrit.
Deux passages mesurés par écran ; les chiffres sont ceux du second. Aucun envoi réel : les courriels restent dans la file, le service est éteint.

## Résultats

| Écran | Rejouées | Sans écart, excuses admises | Sans aucun écart ni excuse | Statut | Écarts qui restent |
|---|---:|---:|---:|---|---|
| PROC_ORDOTPG (OTPG) | 20 | 18 (90 %) | 1 | couvert | 7042749, 7081892 |
| PROC_GPCCP (GPC, GPR) | 17 | 5 (29 %) | 5 | partiel | 12, ci-dessous |
| PROC_FIMP | 20 | 0 (0 %) | 0 | partiel | une cause commune aux 20, une autre sur 15 |

Aucune demande refusée par la V3.

## Écarts, un par un

- **OTPG** — 7042749 : date de l'ordonnance et numéro de répertoire vides dans RIG v2, et cinq notifications en plus dans la V3 ; cause non trouvée. 7081892 : ordre des PC dans le nom de la demande.
- **FIMP** — les 20 : RIG v2 facture l'article 26-IF avec les frais de relance, pas la V3. Le greffe l'a retiré de la composition de 26-TFREL1 après ces relances (présent sur toutes celles de premier niveau jusqu'au 17/11/2026), et la copie porte le réglage d'aujourd'hui. 15 sur 20 : sauts de ligne du courriel ; corrigé depuis dans `Serveur/Socle/EcransGeneres/RelancesParCourriel.cs`, **non remesuré**. Un passage avec le réglage du jour de la relance reste à faire.
- **GPC** — 7074881, 7075889, 7076002, 7076038, 7076039, 7076072, 7078854, 7078855 : une affaire liée, que RIG v2 ne crée plus depuis le 29/11/2026 ; les quatre premières n'ont que cet écart, et leur document n'est pas dans les archives de RIG v2. 7078854, 7078855, 7078886, 7078982 : sous-titre « arrêté au » (relevé rejoué après son jour) et total « Crédit » nul imprimé « 0,00 » au lieu de rien ; ce second point est corrigé depuis, **non remesuré**. 7078982 : montant « A payer » laissé vide par RIG v2, défaut que la 2026.6.6 corrige (RequeteReleveGpcCp.cs:70). 7076039 et 7076072 : 10 et 9 pages contre 12 et 11, pied de page et coupon répétés d'autant. 7078981 : RIG v2 imprime deux fois le même compte. 7078983 : deux avoirs créés après le document.

## Excuses admises (nombre de fois, sur les 20 demandes ou les 17)

- **OTPG** — code d'affaire JCTRES devenu JCTRESPC : 24. Jour de la demande : 10. Identifiant d'une ligne neuve : 9. Numéro suivant : 6. Signature dématérialisée : 3. Civilité du demandeur : 2. Adresse d'une partie depuis le 08/09/2026 : 1. Ligne de RIG_DEV réécrite depuis : 1.
- **FIMP** — colonnes que RIG v2 remplit à l'impression (LGEDT_*) : 100. État de la relance et avoir, annulée depuis : 20 chacun.
- **GPC** — « arrêté au JOUR » en plus dans le relevé partiel : 1.

La phase de l'édition n'est pas comparée : RIG v2 est relu après l'impression, la V3 juste avant.

## Courriel ou papier

Les 20 relances sont parties par courriel dans RIG v2, et la V3 choisit le courriel pour les 20. La relance sur papier n'est prouvée que par le jeu d'essai (`tests/EcransGeneresBaseCheck/Jeux/Apres/PROC_FIMP.gestes`, blocs 13 à 16). Hors exploitation, seule une adresse d'Amitel est servie.

## Documents, texte comparé

| Document | Égaux | Écarts |
|---|---:|---|
| Répartition CHORUS | 8 sur 10 | 7037083 (avoirs non déduits avant la 2026.6.6), 7036900 |
| Récapitulatif des demandes | 8 sur 10 | titre ou coupure de page |
| État des frais | 2 sur 10 | greffier de l'essai, montants sur certains |
| Détail des comptes PC | 5 sur 6 | 7078983 |
| Lettre de relance, facture jointe | 0 | montant (26-IF), numéro et jour ; la facture de la V3 n'imprime pas le SIREN et le SIRET du greffe |

Partout, Garamond est remplacée par Times.

## Ce que ces rejeux ont corrigé

- Nom du greffe imprimé deux fois au pied des états ; taux de TVA des frais de relance ; frais non facturés quand la fréquence est « jamais » ; référence du relevé dès la deuxième facture ; total « Crédit » nul laissé vide ; sauts de ligne du courriel.

## Écarts assumés

- Le paiement d'une demande au Trésor ne s'annule pas : la facturation de la V3 est certifiée, rien ne s'y efface.
- Non repris : maquettes du Trésor propres à un greffe, état récapitulatif et destinataire de remplacement des relances, relevés par courriel, plusieurs types de PC à la fois.

## Demandes tirées

Ordre : `ORDER BY HASHBYTES('MD5', CONCAT('lot25', CONVERT(varchar(12), DMND_ID_DMND)))`.

- **OTPG** (validées, créées depuis le 01/09/2026, avec un nom ; 46 ouvertures vides écartées) : 7042749, 7037076, 7037508, 7040000, 7040019, 7037083, 7036822, 7037068, 7037509, 7040016, 7054184, 7036851, 7037504, 7081892, 7037082, 7036935, 7052167, 7037477, 7039978, 7036900.
- **FIMP** (validées depuis le 09/11/2026, règle actuelle : 142 demandes) : 7066513, 7063106, 7066472, 7063113, 7066506, 7063115, 7066467, 7066533, 7066551, 7066563, 7066541, 7063097, 7063108, 7066512, 7066553, 7066483, 7066495, 7066519, 7066480, 7066559.
- **GPC** (toutes celles de la version actuelle avec un document ; 7078896 et 7079163, 4 455 PC chacune, écartées) : 7074881, 7075889, 7076002, 7076038, 7076039, 7076072, 7078854, 7078855, 7078884, 7078885, 7078886, 7078893, 7078894, 7078895, 7078981, 7078982, 7078983.

Outils : `RejouerDemandeTresor`, `RejouerRelance`, `RejouerRelevesComptes` (`Outils/Repetition`).
