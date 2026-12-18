# Fiabilité de l'analyse des DCA dématérialisés — contrôle par contrôle

Produit le 18/12/2026 à 07:22 par le banc `tests\AnalyseDcaFiabiliteCheck` (mesure sur base). Fichier régénéré à chaque mesure : ne pas l'éditer à la main.

| | |
|---|---|
| Décisions des greffiers lues dans | SQL-DEV\DEV / RIG_DEV (lecture seule, tables dbo.*) |
| Période | demandes DCADEMAT créées du 01/01/2025 au 18/12/2026 |
| Moteur V3 | version `dca-1.2.0`, lu sur 127.0.0.1,14330 / rigv3_rep_RIGDEV_v3_20261201_195429 (copie de dev de SQL-DEV\DEV / RIG_DEV préparée le 01/12/2026) quand elle a le flux, sinon SQL-DEV\DEV / RIG_DEV (tables dbo.*, lecture seule) |
| Pièces des flux | `\\ged2.intranet.com\INTEGRATION_BILANS_DEMAT$\9995` (554 dossiers de flux) |
| Lecture IA du moteur V3 (étage 2) | non branchée (porte fermée par défaut : aucune pièce n'est envoyée) — les contrôles de lecture sont « non jugés » |
| Table motifs → contrôles | `motifs-1` (`tests\AnalyseDcaFiabiliteCheck\correspondances.json`) |

## Les dépôts mesurés

- **22 724 dépôts tranchés par un greffier** : 21 284 validés (V), 263 réclamés (N), 1 177 refusés (O).
- **Analysés par l'IA de RIG v2** (`DMTDCA_JSON_IA`) : 127 (123 validés, 4 réclamés, 0 refusés), dont 0 où le service n'a rendu qu'un message d'échec.
- **Analysés par le moteur V3** : 167 — pièces lues pour 126 ; **étage 1 seul** (règles sur la base, pièces introuvables) pour 41 ; non analysés dans ce périmètre (absents des bases lues, ou en erreur) : 0.
- **Pièces joignables** (dossier du flux présent) : 147 dépôts.
- **Dépôts communs** aux deux analyses (base du tableau V2 contre V3) : 127.
- **Avis du greffier contrôle par contrôle** (`soc.AvisAnalyseDepot`, ils priment sur le motif) : 0.
- La copie V3 lue ne connaît que 29 des 22 724 dépôts tranchés de la période (492 flux DEMAT_DCA en tout) : le moteur lit les autres dossiers dans SQL-DEV\DEV / RIG_DEV (tables dbo.*, lecture seule).
- Avis écarté de la référence : analyse n° 70, contrôle `presence_affectation_resultat`, agent arthur.lepley — avis d'essai du lot 5 (écran DCA) pour prouver qu'un avis cliqué est relu, donné le 18/12/2026 à 04:25 dans la copie de dev (message de conv-2748) : pas un avis de greffier.
- Périmètre du moteur V3 : les dépôts dont les pièces sont joignables, ceux qu'a jugés l'IA de RIG v2 et ceux de la copie V3 — 167 dépôts ; dossiers lus dans la copie V3 : 29, dans SQL-DEV\DEV / RIG_DEV (tables dbo.*) : 138.

## La décision du greffier se lit-elle par motif ? (hypothèse du cadrage, tranchée ici)

**Tranchée : oui pour l'état, en partie pour le motif.** L'état de la demande (`DMND_ETAT_DEMANDE` V / N / O) dit toujours si le dépôt est passé. Le motif de l'événement attendu se lit, mais c'est un texte libre (code `9LIB`) dans 51,5 % des cas : la table de mots-clés en rattache **38,7 % à un contrôle de contenu**, 48 % à des frais à régler (contrôle `verification_frais_dca` de RIG v2, hors du moteur V3), 8,1 % sont une demande du déposant ou un motif général (aucun contrôle), et **5,2 % restent non rattachés**. La référence prend donc l'état pour tout dépôt et le motif seulement quand il vise un contrôle ; les avis contrôle par contrôle de l'écran la remplacent dès qu'ils existent.

- Motifs lus : 11 015 (sur 6 826 dépôts) ; texte libre `9LIB` : 5 678.
- Rattachés à un contrôle de contenu : 4 262 ; frais seulement : 5 282 ; demande du déposant ou motif général : 896 ; non rattachés : 575.
- Dépôts réclamés ou refusés : 1 440 — pour un défaut de contenu rattaché : 1 010 ; pour des frais seulement : 304 ; sans motif rattaché : 126.
- Dépôts validés après une réclamation (motifs présents, état V) : 5 386.

| Règle de la table | Motifs pris |
|---|---:|
| Frais à régler | 5 401 |
| Signature ou certification « conforme à l'original » | 1 643 |
| Demande du déposant ou motif général | 896 |
| Déclaration de confidentialité | 578 |
| Niveau de confidentialité déclaré | 427 |
| Date de clôture | 426 |
| Compte de résultat absent | 401 |
| Pièce mal nommée | 371 |
| Exercice déjà déposé | 320 |
| Bilan absent | 291 |
| Confidentialité hors des seuils de taille | 248 |
| Présentation simplifiée | 240 |
| Rapport du commissaire aux comptes | 161 |
| Clôture et date statutaire | 139 |
| Pièces fusionnées à séparer | 117 |
| Annexes absentes | 113 |
| Holding et confidentialité | 81 |
| Affectation du résultat absente | 71 |
| Pièce illisible | 52 |
| Société radiée ou expirée | 31 |
| Greffe incompétent | 28 |
| Date portée sur une pièce | 8 |
| Résolution non approuvée | 4 |
| SIREN | 1 |

Motifs non rattachés les plus fréquents (3 fois au moins) — candidats pour la prochaine version de la table :

| Texte du motif | Fois |
|---|---:|
| Demande directement refusée depuis l'onglet des demandes. | 24 |
| MErci de retirer le compte de résultat de la pièce du bilan, cela pourrait nuire à la conf… | 19 |
| Veuillez | 15 |
| Nous avons bien reçu la régularisation, mais celle-ci étant partielle le dossier est rejet… | 9 |
| Nous sommes contraint de refuser votre dossier pour incohérence, en effet votre bilan se c… | 8 |
| Etant donné que la régularisation est partielle nous sommes contraint de rejeter le dossie… | 8 |
| La régularisation étant partielle, le dossier est rejeté. | 8 |
| Merci de retirer le compte de résultat de la pièce du bilan. | 7 |
| Veuillez joindre le rapport sur la gestion du groupe. | 6 |
| Rectifier la confidentialité qui est erronnée. | 5 |
| Retirer le compte de résultat de la pièce du bilan, cela pourrait nuire à la confidentiali… | 5 |
| Nous sommes contraint de refuser votre dossier pour incohérence. En effet, nous voyons tou… | 3 |

## En tout

Un **jugement** = un contrôle sur un dépôt dont le greffier a tranché ce contrôle. **Accord** : l'analyse rend ce que le greffier a décidé. **Laissé passer à tort** : le greffier l'a réclamé, l'analyse le dit conforme. **Bloqué à tort** : le greffier l'a laissé passer, l'analyse le dit non conforme. **Non jugé** : l'analyse n'a pas ce contrôle, ou il n'a pas tourné (lecture IA non branchée, pièces introuvables) ; il n'entre pas dans les taux.

| Analyse | Dépôts | Jugements | Accord | Laissés passer à tort | Bloqués à tort | Je ne sais pas | Non jugés |
|---|---:|---:|---:|---:|---:|---:|---:|
| IA de RIG v2 — dépôts communs | 127 | 3 104 | 97,5 % | 0 | 43 | 34 | 2 310 |
| Moteur V3 — dépôts communs | 127 | 2 753 | 97,8 % | 0 | 0 | 60 | 2 661 |
| IA de RIG v2 — tous ses dépôts | 127 | 3 104 | 97,5 % | 0 | 43 | 34 | 2 310 |
| Moteur V3 — tous ses dépôts | 167 | 3 169 | 97,9 % | 2 | 0 | 65 | 3 444 |

Un **laissé passer à tort** ne se mesure que sur un dépôt où le greffier a relevé un défaut rattaché à un contrôle (réclamé, refusé, ou validé après une réclamation) : 2 parmi les 127 de RIG v2, 18 parmi les 167 du moteur V3. Peu de tels dépôts = un taux de laissés passer peu sûr.

## Avant / après : `dca-1.0.0`, `dca-1.2.0` et l'IA de RIG v2

`dca-1.0.0` : mesure du 2026-12-18 06:34 sur 167 dépôts (SQL-DEV\DEV / RIG_DEV (lecture seule, tables dbo.*)) — les règles de dca-1.0.0 rejouées par ce même banc sur les mêmes dépôts, dans une copie du dépôt au commit f4210c6f (avant les lots 7 et 8). `dca-1.2.0` : cette mesure, sur tous ses dépôts (167) et sur les 127 dépôts que l'IA de RIG v2 a aussi analysés, où elle se compare à RIG v2. Chaque case : accord (jugements) · **B** bloqués à tort · **P** laissés passer à tort ; « — » : pas jugé. La dernière colonne dit, pour chaque contrôle où le moteur V3 reste sous RIG v2 sur les dépôts communs, pourquoi : **lecture IA fermée** (la porte de lecture des pièces par une IA attend le choix du service par l'utilisateur), **pièce** (introuvable, illisible ou classée sans certitude) ou **règle**.

| Contrôle | `dca-1.0.0` | `dca-1.2.0` — tous | `dca-1.2.0` — communs | IA de RIG v2 — communs | Pourquoi le moteur V3 reste sous RIG v2 |
|---|---:|---:|---:|---:|---|
| **Tous les contrôles** | 84,3 % (3 169) · B 100 · P 1 | 97,9 % (3 169) · B 0 · P 2 | 97,8 % (2 753) · B 0 · P 0 | 97,5 % (3 104) · B 43 · P 0 | |
| SIREN `verification_siren` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 99,2 % (122) · B 1 · P 0 |  |
| Dénomination `verification_denomination` | 94,7 % (150) · B 8 · P 0 | 99,3 % (150) · B 0 · P 0 | 99,2 % (123) · B 0 · P 0 | — |  |
| Date de clôture `verification_date_cloture` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 98,4 % (122) · B 2 · P 0 |  |
| Clôture à la date statutaire `cloture_statutaire` | 99,3 % (150) · B 1 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | — |  |
| Date de fin de la société `verification_date_fin_societe` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 |  |
| Continuité des exercices `verification_continuite_exercices` | 98,7 % (150) · B 2 · P 0 | 98,7 % (150) · B 0 · P 0 | 98,4 % (123) · B 0 · P 0 | 81,1 % (122) · B 4 · P 0 |  |
| Exercice déjà déposé `verification_exercice_deja_depose` | 98,7 % (150) · B 2 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 |  |
| Niveau de confidentialité (flux / INPI) `coherence_niveau_confidentialite` | 42 % (150) · B 87 · P 0 | 99,3 % (150) · B 0 · P 1 | 100 % (123) · B 0 · P 0 | 100 % (34) · B 0 · P 0 |  |
| Holding et confidentialité `coherence_holding` | 96,7 % (150) · B 0 · P 0 | 96,7 % (150) · B 0 · P 0 | 96,7 % (123) · B 0 · P 0 | 99,2 % (122) · B 1 · P 0 | **règle** — 4 sur 4 écart(s) : l'activité mentionne des participations ou des valeurs mobilières : holding à vérifier (…) |
| Fichiers déclarés par le flux `fichiers_declares` | 100 % (123) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | — |  |
| Pièces lisibles `bilan_lisible` | 5,7 % (123) · B 0 · P 0 | 83,7 % (123) · B 0 · P 0 | 83,7 % (123) · B 0 · P 0 | 99,2 % (122) · B 1 · P 0 | **pièce** — 20 sur 20 écart(s) : pièce illisible (…) |
| Présence du bilan actif `presence_bilan_actif` | 52,8 % (123) · B 0 · P 0 | 91,1 % (123) · B 0 · P 0 | 91,1 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **pièce** — 11 sur 11 écart(s) : le bilan actif : classement incertain, pièce « … » (…) |
| Présence du bilan passif `presence_bilan_passif` | 56,1 % (123) · B 0 · P 0 | 99,2 % (123) · B 0 · P 0 | 99,2 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **pièce** — 1 sur 1 écart(s) : le bilan passif : classement incertain, pièce « … » (…) |
| Présence du compte de résultat `presence_compte_de_resultat` | 54,5 % (123) · B 0 · P 0 | 98,4 % (123) · B 0 · P 0 | 98,4 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **pièce** — 2 sur 2 écart(s) : le compte de résultat : classement incertain, pièce « … » (…) |
| Présence des annexes `presence_annexes` | 83,2 % (137) · B 0 · P 0 | 98,5 % (137) · B 0 · P 0 | 98,4 % (123) · B 0 · P 0 | 87,7 % (122) · B 6 · P 0 |  |
| Présence de la déclaration de confidentialité `presence_declaration_confidentialite` | 80,3 % (132) · B 0 · P 1 | 99,2 % (132) · B 0 · P 1 | 100 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 |  |
| Présence du bilan simplifié `presence_bilan_simplifie` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | — |  |
| Présence du rapport du commissaire aux comptes `presence_rapport_cac` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (88) · B 0 · P 0 |  |
| Présence de l'affectation du résultat `presence_affectation_resultat` | 62,6 % (123) · B 0 · P 0 | 93,5 % (123) · B 0 · P 0 | 93,5 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **pièce** — 8 sur 8 écart(s) : la proposition et la résolution d'affectation du résultat : classement incertain, pièce « … » (…) |
| Taille de l'entreprise et confidentialité demandée `taille_entreprise` | 100 % (60) · B 0 · P 0 | 100 % (60) · B 0 · P 0 | 100 % (51) · B 0 · P 0 | 100 % (72) · B 0 · P 0 |  |
| Capital social du bilan et du registre `capital_social_bilan_vs_kbis` | 0 % (13) · B 0 · P 0 | 0 % (13) · B 0 · P 0 | 0 % (9) · B 0 · P 0 | 100 % (34) · B 0 · P 0 | **lecture IA fermée** — 114 sur 123 écart(s) : capital au bilan : lecture IA non branchée (autres causes : 9) |
| Résultat du bilan et de l'affectation `valeur_bilan_vs_pvag` | — | — | — | 98,3 % (120) · B 0 · P 0 | **lecture IA fermée** — 123 sur 123 écart(s) : résultat au bilan : lecture IA non branchée |
| Signature du procès-verbal d'approbation `presence_signature` | — | — | — | 100 % (122) · B 0 · P 0 | **lecture IA fermée** — 123 sur 123 écart(s) : lecture IA non branchée |
| Signataire inscrit au registre `verification_signataire_kbis` | — | — | — | 100 % (122) · B 0 · P 0 | **lecture IA fermée** — 123 sur 123 écart(s) : lecture IA non branchée |
| Qualité du signataire `verification_qualite_signataire` | — | — | — | 90,5 % (21) · B 0 · P 0 | **lecture IA fermée** — 123 sur 123 écart(s) : lecture IA non branchée |
| Résolution d'affectation du résultat votée `presence_resolution_approuvee` | — | — | — | 100 % (122) · B 0 · P 0 | **lecture IA fermée** — 123 sur 123 écart(s) : lecture IA non branchée |
| Décision de l'associé unique `mention_associe_unique` | 100 % (79) · B 0 · P 0 | 100 % (79) · B 0 · P 0 | 100 % (59) · B 0 · P 0 | — |  |
| Signature de la déclaration de confidentialité `signature_declaration_confidentialite` | 100 % (60) · B 0 · P 0 | 100 % (60) · B 0 · P 0 | 100 % (51) · B 0 · P 0 | — |  |
| Rapport du commissaire aux comptes sur les comptes annuels `verification_type_rapport` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (5) · B 0 · P 0 |  |
| Signature du commissaire aux comptes `presence_signature_cac` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (5) · B 0 · P 0 |  |
| Coherence de la forme juridique de l'entreprise (RIG v2) `coherence_forme_juridique` | — | — | — | 100 % (57) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Cohérence titre / intitulé (RIG v2) `coherence_titre_intitule` | — | — | — | 100 % (77) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Cohérence du contenu de la pièce (RIG v2) `coherence_type_document` | — | — | — | 100 % (121) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Cohérence taille / niveau de confidentialité (RIG v2) `coherence_type_entreprise` | — | — | — | 100 % (72) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Pièces jointes fusionnées (RIG v2) `piece_multiple_fusionnee` | — | — | — | 0 % (2) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Présence du texte légal (RIG v2) `presence_articles_legaux` | — | — | — | 100 % (66) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Présence de données chiffrées du compte de résultat (RIG v2) `presence_donnees_chiffrees_compte_resultat` | — | — | — | 100 % (1) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Présence du texte légal (RIG v2) `presence_texte_legal` | — | — | — | 100 % (6) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Vérification de la date de la pièce (RIG v2) `verification_date_piece` | — | — | — | 100 % (122) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Vérification frais DCA (RIG v2) `verification_frais_dca` | — | — | — | 77,2 % (123) · B 28 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Vérification du greffe relevé (RIG v2) `verification_greffe` | — | — | — | 100 % (118) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Vérification de l'identité du signataire (RIG v2) `verification_identite_signataire` | — | — | — | 100 % (3) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Vérification du rapport complet (RIG v2) `verification_rapport_complet` | — | — | — | 100 % (5) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |

## Par contrôle — IA de RIG v2 contre moteur V3, sur les dépôts communs

Chaque case : accord = accords / jugements ; **P** = laissés passer à tort ; **B** = bloqués à tort ; **?** = je ne sais pas ; **NJ** = non jugés.

| Contrôle | id | Vérité connue (v2 / V3) | RIG v2 : accord | P | B | ? | NJ | V3 : accord | P | B | ? | NJ |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| SIREN | `verification_siren` | 123 / 123 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Dénomination | `verification_denomination` | 123 / 123 | — | — | — | — | 123 | 122/123 = 99,2 % | 0 | 0 | 1 | 0 |
| Date de clôture | `verification_date_cloture` | 123 / 123 | 120/122 = 98,4 % | 0 | 2 | 0 | 1 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Clôture à la date statutaire | `cloture_statutaire` | 123 / 123 | — | — | — | — | 123 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Date de fin de la société | `verification_date_fin_societe` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Continuité des exercices | `verification_continuite_exercices` | 123 / 123 | 99/122 = 81,1 % | 0 | 4 | 19 | 1 | 121/123 = 98,4 % | 0 | 0 | 2 | 0 |
| Exercice déjà déposé | `verification_exercice_deja_depose` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Niveau de confidentialité (flux / INPI) | `coherence_niveau_confidentialite` | 123 / 123 | 34/34 = 100 % | 0 | 0 | 0 | 89 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Holding et confidentialité | `coherence_holding` | 123 / 123 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 119/123 = 96,7 % | 0 | 0 | 4 | 0 |
| Fichiers déclarés par le flux | `fichiers_declares` | 123 / 123 | — | — | — | — | 123 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Pièces lisibles | `bilan_lisible` | 123 / 123 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 103/123 = 83,7 % | 0 | 0 | 20 | 0 |
| Présence du bilan actif | `presence_bilan_actif` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 112/123 = 91,1 % | 0 | 0 | 11 | 0 |
| Présence du bilan passif | `presence_bilan_passif` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 122/123 = 99,2 % | 0 | 0 | 1 | 0 |
| Présence du compte de résultat | `presence_compte_de_resultat` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 121/123 = 98,4 % | 0 | 0 | 2 | 0 |
| Présence des annexes | `presence_annexes` | 123 / 123 | 107/122 = 87,7 % | 0 | 6 | 9 | 1 | 121/123 = 98,4 % | 0 | 0 | 2 | 0 |
| Présence de la déclaration de confidentialité | `presence_declaration_confidentialite` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Présence du bilan simplifié | `presence_bilan_simplifie` | 123 / 123 | — | — | — | — | 123 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Présence du rapport du commissaire aux comptes | `presence_rapport_cac` | 123 / 123 | 88/88 = 100 % | 0 | 0 | 0 | 35 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Présence de l'affectation du résultat | `presence_affectation_resultat` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 115/123 = 93,5 % | 0 | 0 | 8 | 0 |
| Taille de l'entreprise et confidentialité demandée | `taille_entreprise` | 123 / 123 | 72/72 = 100 % | 0 | 0 | 0 | 51 | 51/51 = 100 % | 0 | 0 | 0 | 72 |
| Capital social du bilan et du registre | `capital_social_bilan_vs_kbis` | 123 / 123 | 34/34 = 100 % | 0 | 0 | 0 | 89 | 0/9 = 0 % | 0 | 0 | 9 | 114 |
| Résultat du bilan et de l'affectation | `valeur_bilan_vs_pvag` | 123 / 123 | 118/120 = 98,3 % | 0 | 0 | 2 | 3 | — | — | — | — | 123 |
| Signature du procès-verbal d'approbation | `presence_signature` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 123 |
| Date et lieu du procès-verbal | `verification_date_lieu_signature` | 123 / 123 | — | — | — | — | 123 | — | — | — | — | 123 |
| Signataire inscrit au registre | `verification_signataire_kbis` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 123 |
| Qualité du signataire | `verification_qualite_signataire` | 123 / 123 | 19/21 = 90,5 % | 0 | 0 | 2 | 102 | — | — | — | — | 123 |
| Résolution d'affectation du résultat votée | `presence_resolution_approuvee` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 123 |
| Décision de l'associé unique | `mention_associe_unique` | 123 / 123 | — | — | — | — | 123 | 59/59 = 100 % | 0 | 0 | 0 | 64 |
| Signature de la déclaration de confidentialité | `signature_declaration_confidentialite` | 123 / 123 | — | — | — | — | 123 | 51/51 = 100 % | 0 | 0 | 0 | 72 |
| Rapport du commissaire aux comptes sur les comptes annuels | `verification_type_rapport` | 123 / 123 | 5/5 = 100 % | 0 | 0 | 0 | 118 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Signature du commissaire aux comptes | `presence_signature_cac` | 123 / 123 | 5/5 = 100 % | 0 | 0 | 0 | 118 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Coherence de la forme juridique de l'entreprise (RIG v2) | `coherence_forme_juridique` | 123 / 123 | 57/57 = 100 % | 0 | 0 | 0 | 66 | — | — | — | — | 123 |
| Cohérence titre / intitulé (RIG v2) | `coherence_titre_intitule` | 123 / 123 | 77/77 = 100 % | 0 | 0 | 0 | 46 | — | — | — | — | 123 |
| Cohérence du contenu de la pièce (RIG v2) | `coherence_type_document` | 123 / 123 | 121/121 = 100 % | 0 | 0 | 0 | 2 | — | — | — | — | 123 |
| Cohérence taille / niveau de confidentialité (RIG v2) | `coherence_type_entreprise` | 123 / 123 | 72/72 = 100 % | 0 | 0 | 0 | 51 | — | — | — | — | 123 |
| Pièces jointes fusionnées (RIG v2) | `piece_multiple_fusionnee` | 123 / 123 | 0/2 = 0 % | 0 | 0 | 2 | 121 | — | — | — | — | 123 |
| Présence du texte légal (RIG v2) | `presence_articles_legaux` | 123 / 123 | 66/66 = 100 % | 0 | 0 | 0 | 57 | — | — | — | — | 123 |
| Présence de données chiffrées du compte de résultat (RIG v2) | `presence_donnees_chiffrees_compte_resultat` | 123 / 123 | 1/1 = 100 % | 0 | 0 | 0 | 122 | — | — | — | — | 123 |
| Présence du texte légal (RIG v2) | `presence_texte_legal` | 123 / 123 | 6/6 = 100 % | 0 | 0 | 0 | 117 | — | — | — | — | 123 |
| Vérification de la date de la pièce (RIG v2) | `verification_date_piece` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 123 |
| Vérification frais DCA (RIG v2) | `verification_frais_dca` | 125 / 125 | 95/123 = 77,2 % | 0 | 28 | 0 | 2 | — | — | — | — | 125 |
| Vérification du greffe relevé (RIG v2) | `verification_greffe` | 123 / 123 | 118/118 = 100 % | 0 | 0 | 0 | 5 | — | — | — | — | 123 |
| Vérification de l'identité du signataire (RIG v2) | `verification_identite_signataire` | 123 / 123 | 3/3 = 100 % | 0 | 0 | 0 | 120 | — | — | — | — | 123 |
| Vérification du rapport complet (RIG v2) | `verification_rapport_complet` | 123 / 123 | 5/5 = 100 % | 0 | 0 | 0 | 118 | — | — | — | — | 123 |

## Par contrôle — tous les dépôts de chaque analyse

Chaque case : accord = accords / jugements ; **P** = laissés passer à tort ; **B** = bloqués à tort ; **?** = je ne sais pas ; **NJ** = non jugés.

| Contrôle | id | Vérité connue (v2 / V3) | RIG v2 : accord | P | B | ? | NJ | V3 : accord | P | B | ? | NJ |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| SIREN | `verification_siren` | 123 / 150 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Dénomination | `verification_denomination` | 123 / 150 | — | — | — | — | 123 | 149/150 = 99,3 % | 0 | 0 | 1 | 0 |
| Date de clôture | `verification_date_cloture` | 123 / 150 | 120/122 = 98,4 % | 0 | 2 | 0 | 1 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Clôture à la date statutaire | `cloture_statutaire` | 123 / 150 | — | — | — | — | 123 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Date de fin de la société | `verification_date_fin_societe` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Continuité des exercices | `verification_continuite_exercices` | 123 / 150 | 99/122 = 81,1 % | 0 | 4 | 19 | 1 | 148/150 = 98,7 % | 0 | 0 | 2 | 0 |
| Exercice déjà déposé | `verification_exercice_deja_depose` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Niveau de confidentialité (flux / INPI) | `coherence_niveau_confidentialite` | 123 / 150 | 34/34 = 100 % | 0 | 0 | 0 | 89 | 149/150 = 99,3 % | 1 | 0 | 0 | 0 |
| Holding et confidentialité | `coherence_holding` | 123 / 150 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 145/150 = 96,7 % | 0 | 0 | 5 | 0 |
| Fichiers déclarés par le flux | `fichiers_declares` | 123 / 150 | — | — | — | — | 123 | 123/123 = 100 % | 0 | 0 | 0 | 27 |
| Pièces lisibles | `bilan_lisible` | 123 / 150 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 103/123 = 83,7 % | 0 | 0 | 20 | 27 |
| Présence du bilan actif | `presence_bilan_actif` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 112/123 = 91,1 % | 0 | 0 | 11 | 27 |
| Présence du bilan passif | `presence_bilan_passif` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 122/123 = 99,2 % | 0 | 0 | 1 | 27 |
| Présence du compte de résultat | `presence_compte_de_resultat` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 121/123 = 98,4 % | 0 | 0 | 2 | 27 |
| Présence des annexes | `presence_annexes` | 123 / 150 | 107/122 = 87,7 % | 0 | 6 | 9 | 1 | 135/137 = 98,5 % | 0 | 0 | 2 | 13 |
| Présence de la déclaration de confidentialité | `presence_declaration_confidentialite` | 123 / 151 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 131/132 = 99,2 % | 1 | 0 | 0 | 19 |
| Présence du bilan simplifié | `presence_bilan_simplifie` | 123 / 150 | — | — | — | — | 123 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Présence du rapport du commissaire aux comptes | `presence_rapport_cac` | 123 / 150 | 88/88 = 100 % | 0 | 0 | 0 | 35 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Présence de l'affectation du résultat | `presence_affectation_resultat` | 123 / 151 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 115/123 = 93,5 % | 0 | 0 | 8 | 28 |
| Taille de l'entreprise et confidentialité demandée | `taille_entreprise` | 123 / 150 | 72/72 = 100 % | 0 | 0 | 0 | 51 | 60/60 = 100 % | 0 | 0 | 0 | 90 |
| Capital social du bilan et du registre | `capital_social_bilan_vs_kbis` | 123 / 150 | 34/34 = 100 % | 0 | 0 | 0 | 89 | 0/13 = 0 % | 0 | 0 | 13 | 137 |
| Résultat du bilan et de l'affectation | `valeur_bilan_vs_pvag` | 123 / 150 | 118/120 = 98,3 % | 0 | 0 | 2 | 3 | — | — | — | — | 150 |
| Signature du procès-verbal d'approbation | `presence_signature` | 123 / 152 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 152 |
| Date et lieu du procès-verbal | `verification_date_lieu_signature` | 123 / 150 | — | — | — | — | 123 | — | — | — | — | 150 |
| Signataire inscrit au registre | `verification_signataire_kbis` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 150 |
| Qualité du signataire | `verification_qualite_signataire` | 123 / 150 | 19/21 = 90,5 % | 0 | 0 | 2 | 102 | — | — | — | — | 150 |
| Résolution d'affectation du résultat votée | `presence_resolution_approuvee` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 150 |
| Décision de l'associé unique | `mention_associe_unique` | 123 / 150 | — | — | — | — | 123 | 79/79 = 100 % | 0 | 0 | 0 | 71 |
| Signature de la déclaration de confidentialité | `signature_declaration_confidentialite` | 123 / 150 | — | — | — | — | 123 | 60/60 = 100 % | 0 | 0 | 0 | 90 |
| Rapport du commissaire aux comptes sur les comptes annuels | `verification_type_rapport` | 123 / 150 | 5/5 = 100 % | 0 | 0 | 0 | 118 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Signature du commissaire aux comptes | `presence_signature_cac` | 123 / 150 | 5/5 = 100 % | 0 | 0 | 0 | 118 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Coherence de la forme juridique de l'entreprise (RIG v2) | `coherence_forme_juridique` | 123 / 150 | 57/57 = 100 % | 0 | 0 | 0 | 66 | — | — | — | — | 150 |
| Cohérence titre / intitulé (RIG v2) | `coherence_titre_intitule` | 123 / 150 | 77/77 = 100 % | 0 | 0 | 0 | 46 | — | — | — | — | 150 |
| Cohérence du contenu de la pièce (RIG v2) | `coherence_type_document` | 123 / 150 | 121/121 = 100 % | 0 | 0 | 0 | 2 | — | — | — | — | 150 |
| Cohérence taille / niveau de confidentialité (RIG v2) | `coherence_type_entreprise` | 123 / 150 | 72/72 = 100 % | 0 | 0 | 0 | 51 | — | — | — | — | 150 |
| Pièces jointes fusionnées (RIG v2) | `piece_multiple_fusionnee` | 123 / 150 | 0/2 = 0 % | 0 | 0 | 2 | 121 | — | — | — | — | 150 |
| Présence du texte légal (RIG v2) | `presence_articles_legaux` | 123 / 150 | 66/66 = 100 % | 0 | 0 | 0 | 57 | — | — | — | — | 150 |
| Présence de données chiffrées du compte de résultat (RIG v2) | `presence_donnees_chiffrees_compte_resultat` | 123 / 150 | 1/1 = 100 % | 0 | 0 | 0 | 122 | — | — | — | — | 150 |
| Présence du texte légal (RIG v2) | `presence_texte_legal` | 123 / 150 | 6/6 = 100 % | 0 | 0 | 0 | 117 | — | — | — | — | 150 |
| Vérification de la date de la pièce (RIG v2) | `verification_date_piece` | 123 / 151 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 151 |
| Vérification frais DCA (RIG v2) | `verification_frais_dca` | 125 / 158 | 95/123 = 77,2 % | 0 | 28 | 0 | 2 | — | — | — | — | 158 |
| Vérification du greffe relevé (RIG v2) | `verification_greffe` | 123 / 150 | 118/118 = 100 % | 0 | 0 | 0 | 5 | — | — | — | — | 150 |
| Vérification de l'identité du signataire (RIG v2) | `verification_identite_signataire` | 123 / 150 | 3/3 = 100 % | 0 | 0 | 0 | 120 | — | — | — | — | 150 |
| Vérification du rapport complet (RIG v2) | `verification_rapport_complet` | 123 / 150 | 5/5 = 100 % | 0 | 0 | 0 | 118 | — | — | — | — | 150 |

## Les blocages à tort du moteur V3, un par un

Chaque contrôle que le moteur V3 d'aujourd'hui (`dca-1.2.0`) dit **non conforme** alors que le greffier l'a laissé passer, et chaque blocage à tort examiné dans une version précédente (`tests\AnalyseDcaFiabiliteCheck\blocages-a-tort.json`). **Cause** : « règle » = la règle avait tort, elle est corrigée ; « greffier » = la règle a raison, le greffier a laissé passer un défaut (la règle n'est pas touchée) ; « donnée » = la base lue est fausse ou incomplète ; « pièce » = le défaut est dans une pièce que ce contrôle ne lit pas. La colonne « aujourd'hui » est mesurée, pas déclarée.

| Contrôle | Dépôts (flux) | Constaté en | Aujourd'hui (`dca-1.2.0`) | Cause | Explication | Preuve |
|---|---|---|---|---|---|---|
| `cloture_statutaire` | 72849 | `dca-1.0.0, dca-1.1.0` | conforme ×1 : date statutaire changée après cette clôture : le registre clôt les exercices le #/# jusqu'à celui-ci, puis le #/# à partir du #/#/# | règle | La date statutaire inscrite aujourd'hui (31/10) vient d'une modification du 30/10/2025, postérieure au dépôt du 16/06/2025 de cet exercice clos le 31/12/2024 : la clôture était à la date statutaire alors en vigueur. La règle comparait à la date d'aujourd'hui. Corrigée : exercice précédent clos au même jour et mois, exercice suivant à la date statutaire = changement postérieur, conforme. | RIG_DEV, dossier 158331 : exercices clos le 31/12 jusqu'au 31/12/2024, puis le 31/10/2025 ; action MB1, événement EXER, du 30/10/2025. Exercice.ErreurDateCloture de RIG v2 (Outils/DLL/RigMetier/Depot/Exercice.cs) lit la date statutaire du jour du contrôle. Dossier d'essai 7-date-statutaire-changee : rouge en dca-1.1.0, vert en dca-1.2.0. |
| `coherence_niveau_confidentialite` | 87 dépôts : 66279, 68808, 68940, 70142, 72849… (liste complète dans blocages-a-tort.json) | `dca-1.0.0, dca-1.1.0` | conforme ×87 | règle | Dépôt INPI en mode expert : le niveau (1 : comptes confidentiels, 78 dépôts ; 2 : compte de résultat confidentiel, 9 dépôts) est déclaré par modeExpert.confidentialityStatement / confidentialityIncomeStatement, et l'INPI n'envoie ni compteBilan ni compteResultat. RIG v2 ne recopie que ces deux-là dans la ligne du flux, donc « non ». La règle comparait ces « non » au niveau. Corrigée : le niveau est comparé aux cases du JSON INPI, mode expert compris, et la ligne du flux à ce que RIG v2 y recopie. | FluxGeneriqueDca.cs:700-710 (DMTDCA_CONFIDENTIALITE = compteBilan.confidentiel, « non » s'il est absent). RIG_DEV, 22 724 dépôts DCADEMAT tranchés depuis 2025 : 22 588 sans compteBilan ni compteResultat ; la règle de dca-1.1.0 en aurait bloqué 17 217 (niveaux 1, 2 et 4). Dossier d'essai tests/AnalyseDcaCheck/Dossiers/5-niveau-mode-expert : rouge en dca-1.1.0, vert en dca-1.2.0. |
| `verification_continuite_exercices` | 88925, 89050 | `dca-1.0.0, dca-1.1.0` | je ne sais pas ×2 | règle | Le début d'exercice du formulaire INPI contredit la clôture précédente du registre (88925 : début au 01/04/2024 pour une clôture au 31/03/2026, alors que l'exercice clos le 31/03/2025 est déposé ; 89050 : début au 01/07/2022, clôture précédente au 30/04/2022). La base seule ne dit pas qui se trompe, et l'IA de RIG v2 rend « PROCHE ». La règle proposait une réclamation. Corrigée : « Je ne sais pas », la période imprimée sur le bilan tranche. | RIG_DEV : dateDebutExerciceComptable du JSON INPI, dbo.EXERCICE des dossiers 97994 et 101461 ; DMTDCA_JSON_IA, verification_continuite_exercices_kbis = « PROCHE » sur les deux flux. Dossier d'essai 10-debut-inpi-contredit-registre : rouge en dca-1.1.0, vert en dca-1.2.0. |
| `verification_denomination` | 66279, 68058, 70142, 71466 | `dca-1.0.0, dca-1.1.0` | conforme ×4 | règle | L'INPI déclare l'ancienne dénomination de la société, inscrite au registre (INSPM_DENOMINATION_USAGE_ANC) ; la règle ne lisait que la dénomination actuelle. Corrigée : l'ancienne dénomination, le sigle et le nom commercial du registre sont acceptés. | RIG_DEV, dbo.INSCRIT_PM.INSPM_DENOMINATION_USAGE_ANC = la dénomination déclarée à l'INPI, dossiers 125181 (flux 66279, 68058, 70142) et 178876 (flux 71466). Dossier d'essai 8-denomination-ancienne : rouge en dca-1.1.0, vert en dca-1.2.0. |
| `verification_denomination` | 67473, 89171, 89172 | `dca-1.0.0, dca-1.1.0` | conforme ×3 | règle | Même nom écrit autrement : « société coopérative » en toutes lettres (67473), forme abrégée aux mots tronqués (89171), nom sans son sigle (89172). La règle exigeait les mêmes mots. Corrigée (ReglesDca.MemeNom) : sans les mots qui ne nomment pas (« société », articles, formes en toutes lettres), les mots de l'un sont, dans l'ordre, ceux de l'autre ou leurs débuts d'au moins trois lettres. | RIG_DEV : annualAccount.companyName du JSON INPI contre INSPM_DENOMINATION_USAGE / ENTRP_DESIGNATION des dossiers 80050, 191127 et 60757. ReglesDca.MemeNom vérifiée sur ces trois noms, et ses jumeaux refusés (un seul mot, autre nom, début de moins de trois lettres) : tests/AnalyseDcaCheck/Program.cs, Denominations. |
| `verification_denomination` | 89133 | `dca-1.0.0, dca-1.1.0` | je ne sais pas ×1 : la dénomination déclarée n'est ni la dénomination, ni l'ancienne, ni le sigle, ni le nom commercial du registre, mais même SIREN que le doss… | règle | Nom inconnu du registre (ni la dénomination, ni l'ancienne, ni le sigle, ni le nom commercial), mais même SIREN que le dossier : la société est identifiée, c'est son nom qui est à vérifier. La règle proposait une réclamation que RIG v2 ne fait pas (il ne contrôle pas la dénomination) et qu'aucun greffier n'a faite. Corrigée : « Je ne sais pas » (à revoir) ; un SIREN différent reste non conforme. | RIG_DEV : SIREN identique dans le flux et le dossier 141234 ; aucun des 11 015 motifs lus ne vise la dénomination (section « La décision du greffier se lit-elle par motif ? »). Dossier d'essai 9-denomination-inconnue-meme-siren ; jumeau refusé (SIREN différent, non conforme avec motif) dans tests/AnalyseDcaCheck/Program.cs. |
| `verification_exercice_deja_depose` | 88867 | `dca-1.0.0, dca-1.1.0` | conforme ×1 : l'INPI déclare un dépôt « … » : il remplace le dépôt B#/# (…) | règle | Second dépôt de l'exercice clos le 31/08/2025, déclaré « annule et remplace » à l'INPI (comptesAnnuels.nouveauDepot et modeExpert.depotRectificatif) : RIG v2 sélectionne alors l'exercice déjà déposé sans alerte, et le greffier l'a validé. La règle ne lisait pas nouveauDepot. Corrigée : un « annule et remplace » déclaré rend conforme. | RIG_DEV, exercice 626690 du dossier 96138 : dépôt B2025/024270 du 18/11/2025 (flux 82806), puis B2026/004566 du 26/11/2026 (ce flux, arrivé le 12/10/2026). FluxGeneriqueDca.cs:989-990 (redepose = nouveauDepot), PROC_DCA.cs:1690-1707. Dossier d'essai 6-annule-et-remplace : rouge en dca-1.1.0, vert en dca-1.2.0 ; jumeau refusé : 2-a-reclamer. |
| `verification_exercice_deja_depose` | 89201 | `dca-1.0.0, dca-1.1.0` | conforme ×1 : aucun dépôt antérieur de cet exercice | donnée | La copie V3 de dev porte, sur cet exercice, un dépôt B2026/004593 du 03/12/2026 absent de RIG_DEV : écrit dans la copie après sa préparation (01/12/2026), un mois après l'arrivée du flux (04/11/2026). Le propre dépôt du flux était déjà écarté. Corrigé à la lecture : un dépôt daté après l'arrivée du flux n'en fait plus un doublon (DossierDca, requête des exercices). | RIG_DEV : dernier dépôt B2026/004592 du 02/12/2026, aucun B2026/004593 ; B2026/004517 du 04/11/2026 porte DPTRC_ID_DMTDCA = 89201 (le dépôt du flux). Le rejeu dca-1.0.0, qui lit ce dossier dans la copie V3 sans ce filtre, le bloque ; dca-1.2.0, même lecture, non. |

### Et les laissés passer à tort

Chaque contrôle que le moteur V3 d'aujourd'hui laisse passer (conforme ou sans objet) alors que le greffier l'a réclamé, avec la même lecture.

| Contrôle | Dépôts (flux) | Constaté en | Aujourd'hui (`dca-1.2.0`) | Cause | Explication | Preuve |
|---|---|---|---|---|---|---|
| `coherence_niveau_confidentialite` | 71466 | `dca-1.2.0` | **passe encore à tort** ×1 : le niveau concorde avec les cases du mode expert ; la ligne du flux porte ce que RIG v# recopie de compteBilan et compteResultat (…) | pièce | Le JSON INPI est cohérent (niveau 2, compte de résultat confidentiel, déclaré en mode expert), mais la déclaration jointe est une déclaration de confidentialité TOTALE : le défaut est dans la pièce, que ce contrôle de la base ne lit pas (RIG v2 le voit par la lecture des pièces de son IA, coherenceNiveauxConfi). dca-1.0.0 et dca-1.1.0 « bloquaient » ce dépôt par l'erreur du mode expert : un accord de hasard, perdu avec la correction. À trancher par la lecture des pièces (étage 2, porte IA fermée) ou par une règle sur le classement de la déclaration. | RIG_DEV, motif 9LIB de l'événement 249855 : « Vous avez indiqué opter pour une confidentialité du compte de résultat, or vous avez joint une déclaration de confidentialité totale… » ; JSON INPI : niveauConfidentialite 2, modeExpert.confidentialityIncomeStatement true ; dépôt validé après régularisation. |
| `presence_declaration_confidentialite` | 67473 | `dca-1.0.0, dca-1.1.0, dca-1.2.0` | **passe encore à tort** ×1 : aucune confidentialité demandée | règle | Dépôt public (niveau 0) qui joint quand même une déclaration de confidentialité : le greffier demande de la retirer. Le contrôle ne cherche la déclaration que si une confidentialité est demandée et rend « sans objet » sinon ; il ne signale pas une déclaration en trop. Non corrigé dans ce lot (il porte sur les blocages à tort) : règle à ajouter — déclaration reconnue alors qu'aucune confidentialité n'est demandée — et à mesurer avant de l'activer. | RIG_DEV, motif 9LIB de l'événement 243813 : « Merci de supprimer le document "déclaration de confidentialité", vous avez opté pour un dépôt entièrement public. » ; JSON INPI : niveauConfidentialite 0 ; dépôt validé après régularisation. |

## Pourquoi le moteur V3 ne sait pas

Les raisons de ses « je ne sais pas » les plus fréquentes (contrôles qui ont tourné ; le détail propre à un dépôt est masqué par « … ») :

| Contrôle | Raison | Fois |
|---|---|---:|
| `bilan_lisible` | pièce illisible (…) | 21 |
| `capital_social_bilan_vs_kbis` | aucun capital inscrit au registre (…) | 14 |
| `presence_bilan_actif` | le bilan actif : classement incertain, pièce « … » (…) | 12 |
| `coherence_holding` | l'activité mentionne des participations ou des valeurs mobilières : holding à vérifier (…) | 7 |
| `presence_affectation_resultat` | la proposition et la résolution d'affectation du résultat : classement incertain, pièce « … » (…) | 7 |
| `presence_annexes` | l'annexe : classement incertain, pièce « … » (…) | 2 |
| `presence_compte_de_resultat` | le compte de résultat : classement incertain, pièce « … » (…) | 2 |
| `verification_continuite_exercices` | l'exercice commence le #/#/# au lieu du #/#/# : le début déclaré contredit la clôture précédente du registre, la période imprimée sur le bilan tranche (…) | 2 |
| `presence_affectation_resultat` | pièce illisible (…) : la proposition et la résolution d'affectation du résultat y est peut-être | 1 |
| `presence_bilan_passif` | le bilan passif : classement incertain, pièce « … » (…) | 1 |
| `verification_denomination` | la dénomination déclarée n'est ni la dénomination, ni l'ancienne, ni le sigle, ni le nom commercial du registre, mais même SIREN que le dossier (…) : la société… | 1 |

## Synthèse par dépôt contre la décision du greffier

**IA de RIG v2** (127 dépôts) :

| Synthèse \ décision | validé | réclamé | refusé |
|---|---:|---:|---:|
| prêt à valider | 66 | 3 | 0 |
| à revoir | 17 | 1 | 0 |
| à réclamer | 40 | 0 | 0 |
| impossible | 0 | 0 | 0 |

**Moteur V3** (167 dépôts) :

| Synthèse \ décision | validé | réclamé | refusé |
|---|---:|---:|---:|
| prêt à valider | 0 | 0 | 0 |
| à revoir | 123 | 3 | 0 |
| à réclamer | 0 | 0 | 0 |
| impossible | 27 | 14 | 0 |

## Garde de non-régression

Le moteur V3 ne fait moins bien que le score de référence sur aucun contrôle (marge 5 %).

## Comment la référence est construite

1. Un **avis du greffier** sur un contrôle (écran DCA, `soc.AvisAnalyseDepot`) fait foi pour ce contrôle.
2. Sinon, un **motif** de réclamation ou de refus (`v2.EVENEMENT_ATTENDU` → `v2.MOTIF_EVENEMENT`) rattaché à un contrôle par la table de correspondance rend ce contrôle **non conforme**, même si le dépôt a été validé ensuite (il a été reçu avec ce défaut).
3. Sinon, un dépôt **validé** rend chaque contrôle **conforme** : le greffier l'a laissé passer.
4. Un dépôt réclamé ou refusé ne tranche que les contrôles visés par ses motifs ; les autres ne comptent pas.
5. IA de RIG v2 : `CORRESPOND` = passe, `PAS DE CORRESPONDANCE` = bloque, `PROCHE` = je ne sais pas ; un contrôle jugé sur plusieurs pièces garde le plus sévère ; ses ids sont ramenés à ceux du moteur V3 par la table (`aliasV2`). Moteur V3 : Conforme et Sans objet = passe, Non conforme = bloque.
