# Fiabilité de l'analyse des DCA dématérialisés — contrôle par contrôle

Produit le 18/12/2026 à 04:33 par le banc `tests\AnalyseDcaFiabiliteCheck` (mesure sur base). Fichier régénéré à chaque mesure : ne pas l'éditer à la main.

| | |
|---|---|
| Décisions des greffiers lues dans | SQL-DEV\DEV / RIG_DEV (lecture seule, tables dbo.*) |
| Période | demandes DCADEMAT créées du 01/01/2025 au 18/12/2026 |
| Moteur V3 | version `dca-1.0.0`, lu sur 127.0.0.1,14330 / rigv3_rep_RIGDEV_v3_20261201_195429 (copie de dev de SQL-DEV\DEV / RIG_DEV préparée le 01/12/2026) |
| Pièces des flux | `\\ged2.intranet.com\INTEGRATION_BILANS_DEMAT$\9995` (554 dossiers de flux) |
| Lecture IA du moteur V3 (étage 2) | non branchée (porte fermée par défaut : aucune pièce n'est envoyée) — les contrôles de lecture sont « non jugés » |
| Table motifs → contrôles | `motifs-1` (`tests\AnalyseDcaFiabiliteCheck\correspondances.json`) |

## Les dépôts mesurés

- **22 724 dépôts tranchés par un greffier** : 21 284 validés (V), 263 réclamés (N), 1 177 refusés (O).
- **Analysés par l'IA de RIG v2** (`DMTDCA_JSON_IA`) : 127 (123 validés, 4 réclamés, 0 refusés), dont 0 où le service n'a rendu qu'un message d'échec.
- **Analysés par le moteur V3** : 29 — pièces lues pour 9 ; **étage 1 seul** (règles sur la base, pièces introuvables) pour 20 ; non analysés (absents de la base V3 lue) : 22 695.
- **Pièces joignables** (dossier du flux présent) : 147 dépôts.
- **Dépôts communs** aux deux analyses (base du tableau V2 contre V3) : 9.
- **Avis du greffier contrôle par contrôle** (`soc.AvisAnalyseDepot`, ils priment sur le motif) : 0.
- La base V3 lue ne connaît que 29 des 22 724 dépôts tranchés de la période (492 flux DEMAT_DCA en tout) : le moteur V3 n'est mesuré que sur ceux-là.
- Avis écarté de la référence : analyse n° 70, contrôle `presence_affectation_resultat`, agent arthur.lepley — avis d'essai du lot 5 (écran DCA) pour prouver qu'un avis cliqué est relu, donné le 18/12/2026 à 04:25 dans la copie de dev (message de conv-2748) : pas un avis de greffier.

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
| IA de RIG v2 — dépôts communs | 9 | 195 | 94,9 % | 0 | 3 | 7 | 201 |
| Moteur V3 — dépôts communs | 9 | 221 | 78,3 % | 0 | 3 | 45 | 175 |
| IA de RIG v2 — tous ses dépôts | 127 | 3 104 | 97,5 % | 0 | 43 | 34 | 2 310 |
| Moteur V3 — tous ses dépôts | 29 | 535 | 86,7 % | 1 | 20 | 50 | 741 |

Un **laissé passer à tort** ne se mesure que sur un dépôt où le greffier a relevé un défaut rattaché à un contrôle (réclamé, refusé, ou validé après une réclamation) : 2 parmi les 127 de RIG v2, 6 parmi les 29 du moteur V3. Peu de tels dépôts = un taux de laissés passer peu sûr.

## Par contrôle — IA de RIG v2 contre moteur V3, sur les dépôts communs

Chaque case : accord = accords / jugements ; **P** = laissés passer à tort ; **B** = bloqués à tort ; **?** = je ne sais pas ; **NJ** = non jugés.

| Contrôle | id | Vérité connue (v2 / V3) | RIG v2 : accord | P | B | ? | NJ | V3 : accord | P | B | ? | NJ |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| SIREN | `verification_siren` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | 9/9 = 100 % | 0 | 0 | 0 | 0 |
| Dénomination | `verification_denomination` | 9 / 9 | — | — | — | — | 9 | 9/9 = 100 % | 0 | 0 | 0 | 0 |
| Date de clôture | `verification_date_cloture` | 9 / 9 | 7/8 = 87,5 % | 0 | 1 | 0 | 1 | 9/9 = 100 % | 0 | 0 | 0 | 0 |
| Clôture à la date statutaire | `cloture_statutaire` | 9 / 9 | — | — | — | — | 9 | 9/9 = 100 % | 0 | 0 | 0 | 0 |
| Date de fin de la société | `verification_date_fin_societe` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | 9/9 = 100 % | 0 | 0 | 0 | 0 |
| Continuité des exercices | `verification_continuite_exercices` | 9 / 9 | 6/8 = 75 % | 0 | 2 | 0 | 1 | 9/9 = 100 % | 0 | 0 | 0 | 0 |
| Exercice déjà déposé | `verification_exercice_deja_depose` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | 8/9 = 88,9 % | 0 | 1 | 0 | 0 |
| Niveau de confidentialité (flux / INPI) | `coherence_niveau_confidentialite` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | 7/9 = 77,8 % | 0 | 2 | 0 | 0 |
| Holding et confidentialité | `coherence_holding` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | 9/9 = 100 % | 0 | 0 | 0 | 0 |
| Fichiers déclarés par le flux | `fichiers_declares` | 9 / 9 | — | — | — | — | 9 | 9/9 = 100 % | 0 | 0 | 0 | 0 |
| Pièces lisibles | `bilan_lisible` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | 0/9 = 0 % | 0 | 0 | 9 | 0 |
| Présence du bilan actif | `presence_bilan_actif` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | 2/9 = 22,2 % | 0 | 0 | 7 | 0 |
| Présence du bilan passif | `presence_bilan_passif` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | 2/9 = 22,2 % | 0 | 0 | 7 | 0 |
| Présence du compte de résultat | `presence_compte_de_resultat` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | 2/9 = 22,2 % | 0 | 0 | 7 | 0 |
| Présence des annexes | `presence_annexes` | 9 / 9 | 4/8 = 50 % | 0 | 0 | 4 | 1 | 6/9 = 66,7 % | 0 | 0 | 3 | 0 |
| Présence de la déclaration de confidentialité | `presence_declaration_confidentialite` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | 8/9 = 88,9 % | 0 | 0 | 1 | 0 |
| Présence du bilan simplifié | `presence_bilan_simplifie` | 9 / 9 | — | — | — | — | 9 | 9/9 = 100 % | 0 | 0 | 0 | 0 |
| Présence du rapport du commissaire aux comptes | `presence_rapport_cac` | 9 / 9 | — | — | — | — | 9 | 9/9 = 100 % | 0 | 0 | 0 | 0 |
| Présence de l'affectation du résultat | `presence_affectation_resultat` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | 7/9 = 77,8 % | 0 | 0 | 2 | 0 |
| Taille de l'entreprise et confidentialité demandée | `taille_entreprise` | 9 / 9 | 2/2 = 100 % | 0 | 0 | 0 | 7 | 7/7 = 100 % | 0 | 0 | 0 | 2 |
| Capital social du bilan et du registre | `capital_social_bilan_vs_kbis` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | 0/9 = 0 % | 0 | 0 | 9 | 0 |
| Résultat du bilan et de l'affectation | `valeur_bilan_vs_pvag` | 9 / 9 | 7/8 = 87,5 % | 0 | 0 | 1 | 1 | — | — | — | — | 9 |
| Signature du procès-verbal d'approbation | `presence_signature` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 9 |
| Date et lieu du procès-verbal | `verification_date_lieu_signature` | 9 / 9 | — | — | — | — | 9 | — | — | — | — | 9 |
| Signataire inscrit au registre | `verification_signataire_kbis` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 9 |
| Qualité du signataire | `verification_qualite_signataire` | 9 / 9 | 2/2 = 100 % | 0 | 0 | 0 | 7 | — | — | — | — | 9 |
| Résolution d'affectation du résultat votée | `presence_resolution_approuvee` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 9 |
| Décision de l'associé unique | `mention_associe_unique` | 9 / 9 | — | — | — | — | 9 | 9/9 = 100 % | 0 | 0 | 0 | 0 |
| Signature de la déclaration de confidentialité | `signature_declaration_confidentialite` | 9 / 9 | — | — | — | — | 9 | 7/7 = 100 % | 0 | 0 | 0 | 2 |
| Rapport du commissaire aux comptes sur les comptes annuels | `verification_type_rapport` | 9 / 9 | — | — | — | — | 9 | 9/9 = 100 % | 0 | 0 | 0 | 0 |
| Signature du commissaire aux comptes | `presence_signature_cac` | 9 / 9 | — | — | — | — | 9 | 9/9 = 100 % | 0 | 0 | 0 | 0 |
| Coherence de la forme juridique de l'entreprise (RIG v2) | `coherence_forme_juridique` | 9 / 9 | 1/1 = 100 % | 0 | 0 | 0 | 8 | — | — | — | — | 9 |
| Cohérence titre / intitulé (RIG v2) | `coherence_titre_intitule` | 9 / 9 | 2/2 = 100 % | 0 | 0 | 0 | 7 | — | — | — | — | 9 |
| Cohérence du contenu de la pièce (RIG v2) | `coherence_type_document` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 9 |
| Cohérence taille / niveau de confidentialité (RIG v2) | `coherence_type_entreprise` | 9 / 9 | 2/2 = 100 % | 0 | 0 | 0 | 7 | — | — | — | — | 9 |
| Pièces jointes fusionnées (RIG v2) | `piece_multiple_fusionnee` | 9 / 9 | 0/2 = 0 % | 0 | 0 | 2 | 7 | — | — | — | — | 9 |
| Présence du texte légal (RIG v2) | `presence_articles_legaux` | 9 / 9 | — | — | — | — | 9 | — | — | — | — | 9 |
| Présence de données chiffrées du compte de résultat (RIG v2) | `presence_donnees_chiffrees_compte_resultat` | 9 / 9 | 1/1 = 100 % | 0 | 0 | 0 | 8 | — | — | — | — | 9 |
| Présence du texte légal (RIG v2) | `presence_texte_legal` | 9 / 9 | 2/2 = 100 % | 0 | 0 | 0 | 7 | — | — | — | — | 9 |
| Vérification de la date de la pièce (RIG v2) | `verification_date_piece` | 9 / 9 | 8/8 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 9 |
| Vérification frais DCA (RIG v2) | `verification_frais_dca` | 9 / 9 | 9/9 = 100 % | 0 | 0 | 0 | 0 | — | — | — | — | 9 |
| Vérification du greffe relevé (RIG v2) | `verification_greffe` | 9 / 9 | 4/4 = 100 % | 0 | 0 | 0 | 5 | — | — | — | — | 9 |
| Vérification de l'identité du signataire (RIG v2) | `verification_identite_signataire` | 9 / 9 | — | — | — | — | 9 | — | — | — | — | 9 |
| Vérification du rapport complet (RIG v2) | `verification_rapport_complet` | 9 / 9 | — | — | — | — | 9 | — | — | — | — | 9 |

## Par contrôle — tous les dépôts de chaque analyse

Chaque case : accord = accords / jugements ; **P** = laissés passer à tort ; **B** = bloqués à tort ; **?** = je ne sais pas ; **NJ** = non jugés.

| Contrôle | id | Vérité connue (v2 / V3) | RIG v2 : accord | P | B | ? | NJ | V3 : accord | P | B | ? | NJ |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| SIREN | `verification_siren` | 123 / 29 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 29/29 = 100 % | 0 | 0 | 0 | 0 |
| Dénomination | `verification_denomination` | 123 / 29 | — | — | — | — | 123 | 24/29 = 82,8 % | 0 | 5 | 0 | 0 |
| Date de clôture | `verification_date_cloture` | 123 / 29 | 120/122 = 98,4 % | 0 | 2 | 0 | 1 | 29/29 = 100 % | 0 | 0 | 0 | 0 |
| Clôture à la date statutaire | `cloture_statutaire` | 123 / 29 | — | — | — | — | 123 | 28/29 = 96,6 % | 0 | 1 | 0 | 0 |
| Date de fin de la société | `verification_date_fin_societe` | 123 / 29 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 29/29 = 100 % | 0 | 0 | 0 | 0 |
| Continuité des exercices | `verification_continuite_exercices` | 123 / 29 | 99/122 = 81,1 % | 0 | 4 | 19 | 1 | 29/29 = 100 % | 0 | 0 | 0 | 0 |
| Exercice déjà déposé | `verification_exercice_deja_depose` | 123 / 29 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 28/29 = 96,6 % | 0 | 1 | 0 | 0 |
| Niveau de confidentialité (flux / INPI) | `coherence_niveau_confidentialite` | 123 / 29 | 34/34 = 100 % | 0 | 0 | 0 | 89 | 16/29 = 55,2 % | 0 | 13 | 0 | 0 |
| Holding et confidentialité | `coherence_holding` | 123 / 29 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 28/29 = 96,6 % | 0 | 0 | 1 | 0 |
| Fichiers déclarés par le flux | `fichiers_declares` | 123 / 29 | — | — | — | — | 123 | 9/9 = 100 % | 0 | 0 | 0 | 20 |
| Pièces lisibles | `bilan_lisible` | 123 / 29 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 0/9 = 0 % | 0 | 0 | 9 | 20 |
| Présence du bilan actif | `presence_bilan_actif` | 123 / 29 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 2/9 = 22,2 % | 0 | 0 | 7 | 20 |
| Présence du bilan passif | `presence_bilan_passif` | 123 / 29 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 2/9 = 22,2 % | 0 | 0 | 7 | 20 |
| Présence du compte de résultat | `presence_compte_de_resultat` | 123 / 29 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 2/9 = 22,2 % | 0 | 0 | 7 | 20 |
| Présence des annexes | `presence_annexes` | 123 / 29 | 107/122 = 87,7 % | 0 | 6 | 9 | 1 | 16/19 = 84,2 % | 0 | 0 | 3 | 10 |
| Présence de la déclaration de confidentialité | `presence_declaration_confidentialite` | 123 / 29 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 15/17 = 88,2 % | 1 | 0 | 1 | 12 |
| Présence du bilan simplifié | `presence_bilan_simplifie` | 123 / 29 | — | — | — | — | 123 | 29/29 = 100 % | 0 | 0 | 0 | 0 |
| Présence du rapport du commissaire aux comptes | `presence_rapport_cac` | 123 / 29 | 88/88 = 100 % | 0 | 0 | 0 | 35 | 29/29 = 100 % | 0 | 0 | 0 | 0 |
| Présence de l'affectation du résultat | `presence_affectation_resultat` | 123 / 29 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 7/9 = 77,8 % | 0 | 0 | 2 | 20 |
| Taille de l'entreprise et confidentialité demandée | `taille_entreprise` | 123 / 29 | 72/72 = 100 % | 0 | 0 | 0 | 51 | 15/15 = 100 % | 0 | 0 | 0 | 14 |
| Capital social du bilan et du registre | `capital_social_bilan_vs_kbis` | 123 / 29 | 34/34 = 100 % | 0 | 0 | 0 | 89 | 0/13 = 0 % | 0 | 0 | 13 | 16 |
| Résultat du bilan et de l'affectation | `valeur_bilan_vs_pvag` | 123 / 29 | 118/120 = 98,3 % | 0 | 0 | 2 | 3 | — | — | — | — | 29 |
| Signature du procès-verbal d'approbation | `presence_signature` | 123 / 29 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 29 |
| Date et lieu du procès-verbal | `verification_date_lieu_signature` | 123 / 29 | — | — | — | — | 123 | — | — | — | — | 29 |
| Signataire inscrit au registre | `verification_signataire_kbis` | 123 / 29 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 29 |
| Qualité du signataire | `verification_qualite_signataire` | 123 / 29 | 19/21 = 90,5 % | 0 | 0 | 2 | 102 | — | — | — | — | 29 |
| Résolution d'affectation du résultat votée | `presence_resolution_approuvee` | 123 / 29 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 29 |
| Décision de l'associé unique | `mention_associe_unique` | 123 / 29 | — | — | — | — | 123 | 25/25 = 100 % | 0 | 0 | 0 | 4 |
| Signature de la déclaration de confidentialité | `signature_declaration_confidentialite` | 123 / 29 | — | — | — | — | 123 | 15/15 = 100 % | 0 | 0 | 0 | 14 |
| Rapport du commissaire aux comptes sur les comptes annuels | `verification_type_rapport` | 123 / 29 | 5/5 = 100 % | 0 | 0 | 0 | 118 | 29/29 = 100 % | 0 | 0 | 0 | 0 |
| Signature du commissaire aux comptes | `presence_signature_cac` | 123 / 29 | 5/5 = 100 % | 0 | 0 | 0 | 118 | 29/29 = 100 % | 0 | 0 | 0 | 0 |
| Coherence de la forme juridique de l'entreprise (RIG v2) | `coherence_forme_juridique` | 123 / 29 | 57/57 = 100 % | 0 | 0 | 0 | 66 | — | — | — | — | 29 |
| Cohérence titre / intitulé (RIG v2) | `coherence_titre_intitule` | 123 / 29 | 77/77 = 100 % | 0 | 0 | 0 | 46 | — | — | — | — | 29 |
| Cohérence du contenu de la pièce (RIG v2) | `coherence_type_document` | 123 / 29 | 121/121 = 100 % | 0 | 0 | 0 | 2 | — | — | — | — | 29 |
| Cohérence taille / niveau de confidentialité (RIG v2) | `coherence_type_entreprise` | 123 / 29 | 72/72 = 100 % | 0 | 0 | 0 | 51 | — | — | — | — | 29 |
| Pièces jointes fusionnées (RIG v2) | `piece_multiple_fusionnee` | 123 / 29 | 0/2 = 0 % | 0 | 0 | 2 | 121 | — | — | — | — | 29 |
| Présence du texte légal (RIG v2) | `presence_articles_legaux` | 123 / 29 | 66/66 = 100 % | 0 | 0 | 0 | 57 | — | — | — | — | 29 |
| Présence de données chiffrées du compte de résultat (RIG v2) | `presence_donnees_chiffrees_compte_resultat` | 123 / 29 | 1/1 = 100 % | 0 | 0 | 0 | 122 | — | — | — | — | 29 |
| Présence du texte légal (RIG v2) | `presence_texte_legal` | 123 / 29 | 6/6 = 100 % | 0 | 0 | 0 | 117 | — | — | — | — | 29 |
| Vérification de la date de la pièce (RIG v2) | `verification_date_piece` | 123 / 29 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 29 |
| Vérification frais DCA (RIG v2) | `verification_frais_dca` | 125 / 29 | 95/123 = 77,2 % | 0 | 28 | 0 | 2 | — | — | — | — | 29 |
| Vérification du greffe relevé (RIG v2) | `verification_greffe` | 123 / 29 | 118/118 = 100 % | 0 | 0 | 0 | 5 | — | — | — | — | 29 |
| Vérification de l'identité du signataire (RIG v2) | `verification_identite_signataire` | 123 / 29 | 3/3 = 100 % | 0 | 0 | 0 | 120 | — | — | — | — | 29 |
| Vérification du rapport complet (RIG v2) | `verification_rapport_complet` | 123 / 29 | 5/5 = 100 % | 0 | 0 | 0 | 118 | — | — | — | — | 29 |

## Pourquoi le moteur V3 ne sait pas

Les raisons de ses « je ne sais pas » les plus fréquentes (contrôles qui ont tourné ; le détail propre à un dépôt est masqué par « … ») :

| Contrôle | Raison | Fois |
|---|---|---:|
| `capital_social_bilan_vs_kbis` | aucun capital inscrit au registre (…) | 13 |
| `bilan_lisible` | pièce illisible (…) | 9 |
| `presence_bilan_actif` | le bilan actif : classement incertain, pièce « … » (…) | 7 |
| `presence_bilan_passif` | le bilan passif : classement incertain, pièce « … » (…) | 7 |
| `presence_compte_de_resultat` | le compte de résultat : classement incertain, pièce « … » (…) | 7 |
| `presence_annexes` | l'annexe : classement incertain, pièce « … » (…) | 3 |
| `coherence_holding` | l'activité mentionne des participations ou des valeurs mobilières : holding à vérifier (…) | 1 |
| `presence_affectation_resultat` | pièce illisible (…) : la proposition et la résolution d'affectation du résultat y est peut-être | 1 |
| `presence_affectation_resultat` | la proposition et la résolution d'affectation du résultat : classement incertain, pièce « … » (…) | 1 |
| `presence_declaration_confidentialite` | la déclaration de confidentialité : classement incertain, pièce « … » (…) | 1 |

## Synthèse par dépôt contre la décision du greffier

**IA de RIG v2** (127 dépôts) :

| Synthèse \ décision | validé | réclamé | refusé |
|---|---:|---:|---:|
| prêt à valider | 66 | 3 | 0 |
| à revoir | 17 | 1 | 0 |
| à réclamer | 40 | 0 | 0 |
| impossible | 0 | 0 | 0 |

**Moteur V3** (29 dépôts) :

| Synthèse \ décision | validé | réclamé | refusé |
|---|---:|---:|---:|
| prêt à valider | 0 | 0 | 0 |
| à revoir | 8 | 0 | 0 |
| à réclamer | 1 | 0 | 0 |
| impossible | 20 | 0 | 0 |

## Garde de non-régression

Le moteur V3 ne fait moins bien que le score de référence sur aucun contrôle (marge 5 %).

## Comment la référence est construite

1. Un **avis du greffier** sur un contrôle (écran DCA, `soc.AvisAnalyseDepot`) fait foi pour ce contrôle.
2. Sinon, un **motif** de réclamation ou de refus (`v2.EVENEMENT_ATTENDU` → `v2.MOTIF_EVENEMENT`) rattaché à un contrôle par la table de correspondance rend ce contrôle **non conforme**, même si le dépôt a été validé ensuite (il a été reçu avec ce défaut).
3. Sinon, un dépôt **validé** rend chaque contrôle **conforme** : le greffier l'a laissé passer.
4. Un dépôt réclamé ou refusé ne tranche que les contrôles visés par ses motifs ; les autres ne comptent pas.
5. IA de RIG v2 : `CORRESPOND` = passe, `PAS DE CORRESPONDANCE` = bloque, `PROCHE` = je ne sais pas ; un contrôle jugé sur plusieurs pièces garde le plus sévère ; ses ids sont ramenés à ceux du moteur V3 par la table (`aliasV2`). Moteur V3 : Conforme et Sans objet = passe, Non conforme = bloque.
