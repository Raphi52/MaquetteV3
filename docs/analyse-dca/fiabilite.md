# Fiabilité de l'analyse des DCA dématérialisés — contrôle par contrôle

Produit le 18/12/2026 à 11:07 par le banc `tests\AnalyseDcaFiabiliteCheck` (mesure sur base). Fichier régénéré à chaque mesure : ne pas l'éditer à la main.

| | |
|---|---|
| Décisions des greffiers lues dans | SQL-DEV\DEV / RIG_DEV (lecture seule, tables dbo.*) |
| Période | demandes DCADEMAT créées du 01/01/2025 au 18/12/2026 |
| Moteur V3 | version `dca-1.3.0`, lu sur 127.0.0.1,14330 / rigv3_rep_RIGDEV_v3_20261201_195429 (copie de dev de SQL-DEV\DEV / RIG_DEV préparée le 01/12/2026) quand elle a le flux, sinon SQL-DEV\DEV / RIG_DEV (tables dbo.*, lecture seule) |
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
- Périmètre du moteur V3 : les dépôts dont les pièces sont joignables, ceux qu'a jugés l'IA de RIG v2 et ceux de la copie V3 — 167 dépôts ; dossiers lus dans la copie V3 : 19, dans SQL-DEV\DEV / RIG_DEV (tables dbo.*) : 148.
- **Copie V3 de dev incomplète** : relue contre SQL-DEV\DEV / RIG_DEV sur ses 29 dépôts, il lui manque pour 10 d'entre eux ce que la source a — détail, et ce que la mesure en fait, dans « Pourquoi le moteur V3 ne sait pas ».

## La décision du greffier se lit-elle par motif ? (hypothèse du cadrage, tranchée ici)

**Tranchée : oui pour l'état, en partie pour le motif.** L'état de la demande (`DMND_ETAT_DEMANDE` V / N / O) dit toujours si le dépôt est passé. Le motif de l'événement attendu se lit, mais c'est un texte libre (code `9LIB`) dans 51,5 % des cas : la table de mots-clés en rattache **38,7 % à un contrôle de contenu**, 48 % à des frais à régler (contrôle `verification_frais_dca`, dans le moteur V3 depuis `dca-1.3.0`), 8,1 % sont une demande du déposant ou un motif général (aucun contrôle), et **5,2 % restent non rattachés**. La référence prend donc l'état pour tout dépôt et le motif seulement quand il vise un contrôle ; les avis contrôle par contrôle de l'écran la remplacent dès qu'ils existent.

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

## En tout — sur les mêmes jugements

Un **jugement** = un contrôle sur un dépôt dont le greffier a tranché ce contrôle. **Accord** : l'analyse rend ce que le greffier a décidé. **Ne bloque pas à tort** : parmi les contrôles que le greffier a laissé passer, la part que l'analyse ne dit pas non conformes. **Défauts bloqués** : parmi les défauts que le greffier a relevés, la part que l'analyse dit non conformes. **Laissé passer à tort** : le greffier l'a réclamé, l'analyse le dit conforme. **Bloqué à tort** : le greffier l'a laissé passer, l'analyse le dit non conforme. **Non jugé** : l'analyse n'a pas ce contrôle, ou il n'a pas tourné (lecture IA fermée, pièces introuvables) ; il n'entre pas dans les taux.

Les deux analyses ne jugent pas les mêmes contrôles : leurs taux ne se comparent que sur les **mêmes jugements** — les 127 dépôts que toutes deux ont analysés, et seulement les contrôles que toutes deux y ont jugés (conforme, non conforme ou je ne sais pas). « Dépôts » : ceux qui ont au moins un de ces jugements (un dépôt réclamé ne tranche que les contrôles visés par ses motifs).

| Analyse | Dépôts | Contrôles | Jugements | Accord | Ne bloque pas à tort | Défauts bloqués | Laissés passer à tort | Bloqués à tort | Je ne sais pas |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| IA de RIG v2 | 123 | 20 | 2 081 | 96,6 % | 97,9 % (2 038/2 081) | — | 0 | 43 | 28 |
| Moteur V3 | 123 | 20 | 2 081 | 97,4 % | 99,9 % (2 079/2 081) | — | 0 | 2 | 52 |

Sur ces 2 081 mêmes jugements, 2 081 (100 %) n'ont pour vérité que « dépôt validé, donc tout conforme » et 0 seulement sont un défaut relevé par le greffier : l'accord mesure ici surtout « ne bloque pas à tort ». Ce que chaque analyse trouve des défauts se lit dans « Défauts trouvés », plus bas.

### À part : ce que l'une juge et l'autre non (mêmes dépôts)

**Le moteur V3 ne fait pas 1 023 jugements de RIG v2, sur 17 contrôles** : contrôles de lecture, **lecture IA fermée** — 613 jugements, 7 contrôle(s) (`capital_social_bilan_vs_kbis`, `presence_resolution_approuvee`, `presence_signature`, `taille_entreprise`, `valeur_bilan_vs_pvag`, `verification_qualite_signataire`, `verification_signataire_kbis`) ; contrôle absent du moteur V3 — 410 jugements, 10 contrôle(s) (`coherence_forme_juridique`, `coherence_titre_intitule`, `coherence_type_document`, `coherence_type_entreprise`, `piece_multiple_fusionnee`, `presence_articles_legaux`, `presence_donnees_chiffrees_compte_resultat`, `presence_texte_legal`, `verification_identite_signataire`, `verification_rapport_complet`). Ces jugements ne sont pas dans le tableau ci-dessus : le moteur V3 n'y est ni bon ni mauvais, il ne les fait pas.

**L'IA de RIG v2 ne fait pas 1 028 jugements du moteur V3**, sur 28 contrôles — dont 6 qu'elle ne rend sur aucun de ces dépôts (`cloture_statutaire`, `fichiers_declares`, `mention_associe_unique`, `presence_bilan_simplifie`, `signature_declaration_confidentialite`, `verification_denomination`) ; les autres, elle ne les rend que sur une partie des dépôts. Ils ne sont pas non plus dans le tableau ci-dessus (colonne de droite).

| Contrôle | id | Jugés par RIG v2 seule | Pourquoi le moteur V3 ne les juge pas | Jugés par le moteur V3 seul |
|---|---|---:|---|---:|
| Taille de l'entreprise et confidentialité demandée | `taille_entreprise` | 72 | lecture IA fermée ×72 | 51 |
| Capital social du bilan et du registre | `capital_social_bilan_vs_kbis` | 34 | lecture IA fermée ×34 | 1 |
| Résultat du bilan et de l'affectation | `valeur_bilan_vs_pvag` | 120 | lecture IA fermée ×120 | 0 |
| Signature du procès-verbal d'approbation | `presence_signature` | 122 | lecture IA fermée ×122 | 0 |
| Signataire inscrit au registre | `verification_signataire_kbis` | 122 | lecture IA fermée ×122 | 0 |
| Qualité du signataire | `verification_qualite_signataire` | 21 | lecture IA fermée ×21 | 0 |
| Résolution d'affectation du résultat votée | `presence_resolution_approuvee` | 122 | lecture IA fermée ×122 | 0 |
| Coherence de la forme juridique de l'entreprise (RIG v2) | `coherence_forme_juridique` | 57 | contrôle absent du moteur V3 ×57 | 0 |
| Cohérence titre / intitulé (RIG v2) | `coherence_titre_intitule` | 77 | contrôle absent du moteur V3 ×77 | 0 |
| Cohérence du contenu de la pièce (RIG v2) | `coherence_type_document` | 121 | contrôle absent du moteur V3 ×121 | 0 |
| Cohérence taille / niveau de confidentialité (RIG v2) | `coherence_type_entreprise` | 72 | contrôle absent du moteur V3 ×72 | 0 |
| Pièces jointes fusionnées (RIG v2) | `piece_multiple_fusionnee` | 2 | contrôle absent du moteur V3 ×2 | 0 |
| Présence du texte légal (RIG v2) | `presence_articles_legaux` | 66 | contrôle absent du moteur V3 ×66 | 0 |
| Présence de données chiffrées du compte de résultat (RIG v2) | `presence_donnees_chiffrees_compte_resultat` | 1 | contrôle absent du moteur V3 ×1 | 0 |
| Présence du texte légal (RIG v2) | `presence_texte_legal` | 6 | contrôle absent du moteur V3 ×6 | 0 |
| Vérification de l'identité du signataire (RIG v2) | `verification_identite_signataire` | 3 | contrôle absent du moteur V3 ×3 | 0 |
| Vérification du rapport complet (RIG v2) | `verification_rapport_complet` | 5 | contrôle absent du moteur V3 ×5 | 0 |
| **Total** (tous contrôles) | | **1 023** | | **1 028** |

### Chacune sur tous ses jugements — ne se comparent pas

Chaque ligne compte les contrôles que CETTE analyse juge : un taux plus haut d'une ligne à l'autre ne dit pas qu'une analyse est meilleure, seulement qu'elle juge d'autres contrôles. Ces totaux servent à suivre une même analyse d'une version à l'autre (garde de non-régression).

| Analyse | Dépôts | Jugements | Accord | Laissés passer à tort | Bloqués à tort | Je ne sais pas | Non jugés |
|---|---:|---:|---:|---:|---:|---:|---:|
| IA de RIG v2 — dépôts communs | 127 | 3 104 | 97,5 % | 0 | 43 | 34 | 2 310 |
| Moteur V3 — dépôts communs | 127 | 3 109 | 98 % | 0 | 2 | 59 | 2 305 |
| IA de RIG v2 — tous ses dépôts | 127 | 3 104 | 97,5 % | 0 | 43 | 34 | 2 310 |
| Moteur V3 — tous ses dépôts | 167 | 3 584 | 98 % | 2 | 4 | 67 | 3 029 |

### Défauts trouvés

Le pendant de « ne bloque pas à tort » : sur les dépôts que le greffier a **réclamés ou refusés pour un défaut rattaché à un contrôle** (motif pris par la table des motifs), combien chaque analyse en bloque. Un dépôt compte une fois : **en bloque** si l'analyse dit non conforme au moins un contrôle visé par le greffier ; sinon **le signale** si elle rend « je ne sais pas » sur l'un d'eux ; sinon **le laisse passer** si elle en dit un conforme ; sinon **ne le juge pas**. « Ne bloque pas à tort » est pris sur les mêmes dépôts que la ligne, tous contrôles jugés.

| Analyse | Dépôts | Réclamés ou refusés | dont pour un défaut rattaché | En bloque au moins un | Le signale (je ne sais pas) | Le laisse passer | Ne le juge pas | Défauts bloqués (contrôle × dépôt) | Ne bloque pas à tort |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| IA de RIG v2 — ses dépôts | 127 | 4 | 2 | 0 | 0 | 0 | 2 | 0 % (0/2) | 98,6 % (3 061/3 104) |
| Moteur V3 — les mêmes dépôts | 127 | 4 | 2 | 2 | 0 | 0 | 0 | 100 % (2/2) | 99,9 % (3 105/3 107) |
| Moteur V3 — tous ses dépôts | 167 | 17 | 11 | 8 | 0 | 0 | 3 | 61,5 % (8/13) | 99,9 % (3 566/3 570) |

Les dépôts validés après une réclamation (7 parmi les dépôts mesurés, 12 défauts) n'entrent pas ici : le greffier a fini par les valider. Leurs défauts entrent dans « Défauts bloqués » du tableau de tête quand les deux analyses les jugent (0 ici). Un défaut que le moteur V3 « ne juge pas » est un contrôle qu'il n'a pas ou qu'il ne lit pas porte IA fermée, ou un dépôt aux pièces introuvables ; le détail par motif est sous la synthèse par dépôt.

## Les contrôles ajoutés en `dca-1.3.0` : frais à régler, greffe compétent, date de clôture imprimée

Trois contrôles de l'IA de RIG v2 que le moteur V3 n'avait pas, décidés par le code, sans IA. **Rendus** : ce que le moteur V3 dit sur tous les dépôts qu'il a analysés. **Jugements** : ceux dont le greffier a tranché le contrôle (référence en bas de page). **Mêmes dépôts** : les jugements que les DEUX analyses rendent (conforme, non conforme ou je ne sais pas) — seul endroit où l'accord de RIG v2 et celui du moteur V3 se comparent.

| Contrôle | Rendus par le moteur V3 | Jugements V3 | Accord avec le greffier | Bloqués à tort | Laissés passer à tort | Je ne sais pas | Mêmes dépôts | Accord V3 | Accord RIG v2 | RIG v2 : bloqués à tort |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Frais à régler `verification_frais_dca` | conforme 150 · non conforme 12 · je ne sais pas 5 | 158 | 94,3 % (149/158) | 4 | 0 | 5 | 123 | 97,6 % (120/123) | 77,2 % (95/123) | 28 |
| Greffe compétent `verification_greffe` | conforme 167 | 150 | 100 % (150/150) | 0 | 0 | 0 | 118 | 100 % (118/118) | 100 % (118/118) | 0 |
| Date de clôture imprimée `verification_date_piece` | conforme 120 · je ne sais pas 6 · non joué 41 (pièces introuvables) | 123 | 95,1 % (117/123) | 0 | 0 | 6 | 122 | 95,9 % (117/122) | 100 % (122/122) | 0 |

- **Frais à régler** (`verification_frais_dca`) — source : relances et injonction de déposer de l'exercice (`v2.EXERCICE` → `DILIGENCE_RCS` → `RELANCE_RCS`, `INSTANCE`), non facturées à l'arrivée du flux, contre le panier payé au guichet unique (JSON INPI, `annualAccount.carts`). **Le montant n'est pas dans la base** : RIG v2 le calcule au tarif du jour par sa facturation (l'article `RCSDCA1` est facturé 0 € et ses composants à part, `ARTICLE_UTILISE` de RIG_DEV) — le motif nomme les frais et leur date, le greffier en porte le montant.
  « Je ne sais pas » : la diligence # dit une relance faite (…) mais la base n'en garde aucune (…) ×4 ; frais de la relance n° # du #/#/# pour non-dépôt des comptes : facturés, mais pas par la demande de ce flux, et la diligence est close le #/#/#, après son arriv… ×1.
- **Greffe compétent** (`verification_greffe`) — source : le dossier RCS du dépôt et le ressort du greffe de la base (`v2.INFO_GREFFE`) : son siège (`ETABLISSEMENT` SPM / HRM), sinon son établissement principal. Non conforme seulement sans aucun dossier ; un siège dans un autre ressort (inscription secondaire) reste « je ne sais pas » : RIG_DEV en a refusé 12 pour incompétence et validé 15 depuis 2025.
- **Date de clôture imprimée** (`verification_date_piece`) — source : le texte des pages classées bilan ou compte de résultat (couche texte ou reconnaissance de texte), lu par expressions régulières (« exercice clos le … », « du … au … », « bilan au … », « Exercice N … ») contre la clôture déposée ; une date lue par reconnaissance de texte, ou celle d'un autre exercice seule, rend « je ne sais pas ».
  « Je ne sais pas » : aucune date de clôture lue sur le bilan ni le compte de résultat (…) ×3 ; aucune date de clôture lue sur le bilan ni le compte de résultat (…) ; pièce illisible (…) ×3.

**Dépôts réclamés ou refusés pour des frais** (parmi ceux qu'a analysés le moteur V3) : 8 — **repérés par le moteur V3 : 8** (non conforme (frais réclamés) ×8) ; flux : 87127, 87295, 87449, 87735, 87887, 88002, 88054, 88251.

| Flux | Décision | Motif du greffier | Moteur V3 | Ce qu'il dit |
|---:|---|---|---|---|
| 87127 | réclamé | Un règlement de : 36,01 euros (frais de convocation à l'audience + frais de retrait du rôl… | non conforme (frais réclamés) | en plus : frais de la relance n° 1 du 16/10/2025 pour non-dépôt des comptes ; frais de retrait du rôle de l'injonction de déposer les comptes n° 2025OP08195 du … |
| 87295 | réclamé | Un règlement de : 2,86 euros pour la relance | non conforme (frais réclamés) | en plus : frais de la relance n° 1 du 04/03/2025 pour non-dépôt des comptes ; frais de retrait du rôle de l'injonction de déposer les comptes n° 2026OP00671 du … |
| 87449 | réclamé | Un règlement de : 9,19 euros pour les frais de retrait du rôle | non conforme (frais réclamés) | en plus : frais de retrait du rôle de l'injonction de déposer les comptes n° 2025OP04087 du 23/05/2025 |
| 87735 | réclamé | Un règlement de : 9,19 euros pour les frais de retrait du rôle | non conforme (frais réclamés) | en plus : frais de la relance n° 1 du 13/10/2023 pour non-dépôt des comptes ; frais de retrait du rôle de l'injonction de déposer les comptes n° 2025OP05284 du … |
| 87887 | réclamé | Un règlement de : 2.80 € au titre des frais de relance du 16/01/2026. | non conforme (frais réclamés) | en plus : frais de la relance n° 1 du 16/01/2026 pour non-dépôt des comptes |
| 88002 | réclamé | Un règlement de : 2.80 € au titre des frais de relance du 25/11/2025 | non conforme (frais réclamés) | en plus : frais de la relance n° 1 du 25/11/2025 pour non-dépôt des comptes |
| 88054 | réclamé | Un règlement de : 27.28 € de frais de convocation à l'audience à régler par chèque ou vire… | non conforme (frais réclamés) | en plus : frais de retrait du rôle de l'injonction de déposer les comptes n° 2026OP00593 du 19/02/2026 |
| 88251 | réclamé | Un règlement de : 2.80 € au titre des frais de relance. | non conforme (frais réclamés) | en plus : frais de la relance n° 1 du 04/10/2024 pour non-dépôt des comptes ; frais de retrait du rôle de l'injonction de déposer les comptes n° 2026OP00098 du … |

**Dépôts validés après une réclamation de frais** (parmi ceux qu'a analysés le moteur V3) : 4 — **repérés par le moteur V3 : 4** (je ne sais pas (signalé) ×4) ; flux : 66279, 68058, 83882, 86362.

| Flux | Décision | Motif du greffier | Moteur V3 | Ce qu'il dit |
|---:|---|---|---|---|
| 66279 | validé | Un règlement de : 2,71 € pour la relance du 04/10/2024 | je ne sais pas (signalé) | la diligence 161297 dit une relance faite (état de relance 2) mais la base n'en garde aucune (v2.RELANCE_RCS) |
| 68058 | validé | Un règlement de : 2,71 € pour la relance du 13/10/2023 | je ne sais pas (signalé) | la diligence 146465 dit une relance faite (état de relance 2) mais la base n'en garde aucune (v2.RELANCE_RCS) |
| 83882 | validé | Un règlement de : 2,71 € pour la relance du 25/11/2025 | je ne sais pas (signalé) | la diligence 172931 dit une relance faite (état de relance 2) mais la base n'en garde aucune (v2.RELANCE_RCS) |
| 86362 | validé | Un règlement de : 2,86 € pour la relance du 16/10/2025 | je ne sais pas (signalé) | la diligence 170108 dit une relance faite (état de relance 2) mais la base n'en garde aucune (v2.RELANCE_RCS) |

## Avant / après : `dca-1.2.0`, `dca-1.3.0` et l'IA de RIG v2

`dca-1.2.0` : mesure du 2026-12-18 09:13 sur 167 dépôts (SQL-DEV\DEV / RIG_DEV (lecture seule, tables dbo.*)). `dca-1.3.0` : cette mesure, sur tous ses dépôts (167) et sur les 127 dépôts que l'IA de RIG v2 a aussi analysés, où elle se compare à RIG v2. Chaque case : accord (jugements) · **B** bloqués à tort · **P** laissés passer à tort ; « — » : pas jugé. La dernière colonne dit, pour chaque contrôle où le moteur V3 reste sous RIG v2 sur les dépôts communs, pourquoi : **lecture IA fermée** (la porte de lecture des pièces par une IA attend le choix du service par l'utilisateur), **pièce** (introuvable, illisible ou classée sans certitude) ou **règle**. La ligne « Tous les contrôles » additionne, dans chaque colonne, les contrôles que CETTE analyse juge : d'une version du moteur à l'autre elle se compare, mais pas entre le moteur V3 et RIG v2, qui ne jugent pas les mêmes contrôles — leur comparaison est dans « En tout — sur les mêmes jugements ».

| Contrôle | `dca-1.2.0` | `dca-1.3.0` — tous | `dca-1.3.0` — communs | IA de RIG v2 — communs | Pourquoi le moteur V3 reste sous RIG v2 |
|---|---:|---:|---:|---:|---|
| **Tous les contrôles** (chacune les siens) | 98,2 % (3 153) · B 0 · P 2 | 98 % (3 584) · B 4 · P 2 | 98 % (3 109) · B 2 · P 0 | 97,5 % (3 104) · B 43 · P 0 | |
| SIREN `verification_siren` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 99,2 % (122) · B 1 · P 0 |  |
| Dénomination `verification_denomination` | 99,3 % (150) · B 0 · P 0 | 99,3 % (150) · B 0 · P 0 | 99,2 % (123) · B 0 · P 0 | — |  |
| Date de clôture `verification_date_cloture` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 98,4 % (122) · B 2 · P 0 |  |
| Clôture à la date statutaire `cloture_statutaire` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | — |  |
| Date de fin de la société `verification_date_fin_societe` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 |  |
| Greffe compétent `verification_greffe` | — | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (118) · B 0 · P 0 |  |
| Frais de relance et d'injonction à régler `verification_frais_dca` | — | 94,3 % (158) · B 4 · P 0 | 97,6 % (125) · B 2 · P 0 | 77,2 % (123) · B 28 · P 0 |  |
| Continuité des exercices `verification_continuite_exercices` | 98,7 % (150) · B 0 · P 0 | 98,7 % (150) · B 0 · P 0 | 98,4 % (123) · B 0 · P 0 | 81,1 % (122) · B 4 · P 0 |  |
| Exercice déjà déposé `verification_exercice_deja_depose` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 |  |
| Niveau de confidentialité (flux / INPI) `coherence_niveau_confidentialite` | 99,3 % (150) · B 0 · P 1 | 99,3 % (150) · B 0 · P 1 | 100 % (123) · B 0 · P 0 | 100 % (34) · B 0 · P 0 |  |
| Holding et confidentialité `coherence_holding` | 96,7 % (150) · B 0 · P 0 | 96,7 % (150) · B 0 · P 0 | 96,7 % (123) · B 0 · P 0 | 99,2 % (122) · B 1 · P 0 | **règle** — 4 sur 4 écart(s) : l'activité mentionne des participations ou des valeurs mobilières : holding à vérifier (…) |
| Fichiers déclarés par le flux `fichiers_declares` | 100 % (123) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | — |  |
| Pièces lisibles `bilan_lisible` | 83,7 % (123) · B 0 · P 0 | 83,7 % (123) · B 0 · P 0 | 83,7 % (123) · B 0 · P 0 | 99,2 % (122) · B 1 · P 0 | **pièce** — 20 sur 20 écart(s) : pièce illisible (…) |
| Présence du bilan actif `presence_bilan_actif` | 91,1 % (123) · B 0 · P 0 | 91,1 % (123) · B 0 · P 0 | 91,1 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **pièce** — 11 sur 11 écart(s) : le bilan actif : classement incertain, pièce « … » (…) |
| Présence du bilan passif `presence_bilan_passif` | 99,2 % (123) · B 0 · P 0 | 99,2 % (123) · B 0 · P 0 | 99,2 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **pièce** — 1 sur 1 écart(s) : le bilan passif : classement incertain, pièce « … » (…) |
| Présence du compte de résultat `presence_compte_de_resultat` | 98,4 % (123) · B 0 · P 0 | 98,4 % (123) · B 0 · P 0 | 98,4 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **pièce** — 2 sur 2 écart(s) : le compte de résultat : classement incertain, pièce « … » (…) |
| Présence des annexes `presence_annexes` | 98,5 % (137) · B 0 · P 0 | 98,5 % (137) · B 0 · P 0 | 98,4 % (123) · B 0 · P 0 | 87,7 % (122) · B 6 · P 0 |  |
| Présence de la déclaration de confidentialité `presence_declaration_confidentialite` | 99,2 % (132) · B 0 · P 1 | 99,2 % (132) · B 0 · P 1 | 100 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 |  |
| Présence du bilan simplifié `presence_bilan_simplifie` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | — |  |
| Présence du rapport du commissaire aux comptes `presence_rapport_cac` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (88) · B 0 · P 0 |  |
| Présence de l'affectation du résultat `presence_affectation_resultat` | 93,5 % (123) · B 0 · P 0 | 93,5 % (123) · B 0 · P 0 | 93,5 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **pièce** — 8 sur 8 écart(s) : la proposition et la résolution d'affectation du résultat : classement incertain, pièce « … » (…) |
| Date de clôture imprimée sur les comptes `verification_date_piece` | — | 95,1 % (123) · B 0 · P 0 | 95,1 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **règle** — 3 sur 6 écart(s) : aucune date de clôture lue sur le bilan ni le compte de résultat (…) (autres causes : 3) |
| Taille de l'entreprise et confidentialité demandée `taille_entreprise` | 100 % (60) · B 0 · P 0 | 100 % (60) · B 0 · P 0 | 100 % (51) · B 0 · P 0 | 100 % (72) · B 0 · P 0 |  |
| Capital social du bilan et du registre `capital_social_bilan_vs_kbis` | 0 % (4) · B 0 · P 0 | 0 % (4) · B 0 · P 0 | 0 % (1) · B 0 · P 0 | 100 % (34) · B 0 · P 0 | **lecture IA fermée** — 122 sur 123 écart(s) : capital au bilan : lecture IA non branchée (autres causes : 1) |
| Résultat du bilan et de l'affectation `valeur_bilan_vs_pvag` | — | — | — | 98,3 % (120) · B 0 · P 0 | **lecture IA fermée** — 123 sur 123 écart(s) : résultat au bilan : lecture IA non branchée |
| Signature du procès-verbal d'approbation `presence_signature` | — | — | — | 100 % (122) · B 0 · P 0 | **lecture IA fermée** — 123 sur 123 écart(s) : lecture IA non branchée |
| Signataire inscrit au registre `verification_signataire_kbis` | — | — | — | 100 % (122) · B 0 · P 0 | **lecture IA fermée** — 123 sur 123 écart(s) : lecture IA non branchée |
| Qualité du signataire `verification_qualite_signataire` | — | — | — | 90,5 % (21) · B 0 · P 0 | **lecture IA fermée** — 123 sur 123 écart(s) : lecture IA non branchée |
| Résolution d'affectation du résultat votée `presence_resolution_approuvee` | — | — | — | 100 % (122) · B 0 · P 0 | **lecture IA fermée** — 123 sur 123 écart(s) : lecture IA non branchée |
| Décision de l'associé unique `mention_associe_unique` | 100 % (72) · B 0 · P 0 | 100 % (72) · B 0 · P 0 | 100 % (52) · B 0 · P 0 | — |  |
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
| Greffe compétent | `verification_greffe` | 123 / 123 | 118/118 = 100 % | 0 | 0 | 0 | 5 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Frais de relance et d'injonction à régler | `verification_frais_dca` | 125 / 125 | 95/123 = 77,2 % | 0 | 28 | 0 | 2 | 122/125 = 97,6 % | 0 | 2 | 1 | 0 |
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
| Date de clôture imprimée sur les comptes | `verification_date_piece` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 117/123 = 95,1 % | 0 | 0 | 6 | 0 |
| Taille de l'entreprise et confidentialité demandée | `taille_entreprise` | 123 / 123 | 72/72 = 100 % | 0 | 0 | 0 | 51 | 51/51 = 100 % | 0 | 0 | 0 | 72 |
| Capital social du bilan et du registre | `capital_social_bilan_vs_kbis` | 123 / 123 | 34/34 = 100 % | 0 | 0 | 0 | 89 | 0/1 = 0 % | 0 | 0 | 1 | 122 |
| Résultat du bilan et de l'affectation | `valeur_bilan_vs_pvag` | 123 / 123 | 118/120 = 98,3 % | 0 | 0 | 2 | 3 | — | — | — | — | 123 |
| Signature du procès-verbal d'approbation | `presence_signature` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 123 |
| Date et lieu du procès-verbal | `verification_date_lieu_signature` | 123 / 123 | — | — | — | — | 123 | — | — | — | — | 123 |
| Signataire inscrit au registre | `verification_signataire_kbis` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 123 |
| Qualité du signataire | `verification_qualite_signataire` | 123 / 123 | 19/21 = 90,5 % | 0 | 0 | 2 | 102 | — | — | — | — | 123 |
| Résolution d'affectation du résultat votée | `presence_resolution_approuvee` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 123 |
| Décision de l'associé unique | `mention_associe_unique` | 123 / 123 | — | — | — | — | 123 | 52/52 = 100 % | 0 | 0 | 0 | 71 |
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
| Greffe compétent | `verification_greffe` | 123 / 150 | 118/118 = 100 % | 0 | 0 | 0 | 5 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Frais de relance et d'injonction à régler | `verification_frais_dca` | 125 / 158 | 95/123 = 77,2 % | 0 | 28 | 0 | 2 | 149/158 = 94,3 % | 0 | 4 | 5 | 0 |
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
| Date de clôture imprimée sur les comptes | `verification_date_piece` | 123 / 151 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 117/123 = 95,1 % | 0 | 0 | 6 | 28 |
| Taille de l'entreprise et confidentialité demandée | `taille_entreprise` | 123 / 150 | 72/72 = 100 % | 0 | 0 | 0 | 51 | 60/60 = 100 % | 0 | 0 | 0 | 90 |
| Capital social du bilan et du registre | `capital_social_bilan_vs_kbis` | 123 / 150 | 34/34 = 100 % | 0 | 0 | 0 | 89 | 0/4 = 0 % | 0 | 0 | 4 | 146 |
| Résultat du bilan et de l'affectation | `valeur_bilan_vs_pvag` | 123 / 150 | 118/120 = 98,3 % | 0 | 0 | 2 | 3 | — | — | — | — | 150 |
| Signature du procès-verbal d'approbation | `presence_signature` | 123 / 152 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 152 |
| Date et lieu du procès-verbal | `verification_date_lieu_signature` | 123 / 150 | — | — | — | — | 123 | — | — | — | — | 150 |
| Signataire inscrit au registre | `verification_signataire_kbis` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 150 |
| Qualité du signataire | `verification_qualite_signataire` | 123 / 150 | 19/21 = 90,5 % | 0 | 0 | 2 | 102 | — | — | — | — | 150 |
| Résolution d'affectation du résultat votée | `presence_resolution_approuvee` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | — | — | — | — | 150 |
| Décision de l'associé unique | `mention_associe_unique` | 123 / 150 | — | — | — | — | 123 | 72/72 = 100 % | 0 | 0 | 0 | 78 |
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
| Vérification de l'identité du signataire (RIG v2) | `verification_identite_signataire` | 123 / 150 | 3/3 = 100 % | 0 | 0 | 0 | 120 | — | — | — | — | 150 |
| Vérification du rapport complet (RIG v2) | `verification_rapport_complet` | 123 / 150 | 5/5 = 100 % | 0 | 0 | 0 | 118 | — | — | — | — | 150 |

## Les blocages à tort du moteur V3, un par un

Chaque contrôle que le moteur V3 d'aujourd'hui (`dca-1.3.0`) dit **non conforme** alors que le greffier l'a laissé passer, et chaque blocage à tort examiné dans une version précédente (`tests\AnalyseDcaFiabiliteCheck\blocages-a-tort.json`). **Cause** : « règle » = la règle avait tort, elle est corrigée ; « greffier » = la règle a raison, le greffier a laissé passer un défaut (la règle n'est pas touchée) ; « donnée » = la base lue est fausse ou incomplète ; « pièce » = le défaut est dans une pièce que ce contrôle ne lit pas. La colonne « aujourd'hui » est mesurée, pas déclarée.

| Contrôle | Dépôts (flux) | Constaté en | Aujourd'hui (`dca-1.3.0`) | Cause | Explication | Preuve |
|---|---|---|---|---|---|---|
| `cloture_statutaire` | 72849 | `dca-1.0.0, dca-1.1.0` | conforme ×1 : date statutaire changée après cette clôture : le registre clôt les exercices le #/# jusqu'à celui-ci, puis le #/# à partir du #/#/# | règle | La date statutaire inscrite aujourd'hui (31/10) vient d'une modification du 30/10/2025, postérieure au dépôt du 16/06/2025 de cet exercice clos le 31/12/2024 : la clôture était à la date statutaire alors en vigueur. La règle comparait à la date d'aujourd'hui. Corrigée : exercice précédent clos au même jour et mois, exercice suivant à la date statutaire = changement postérieur, conforme. | RIG_DEV, dossier 158331 : exercices clos le 31/12 jusqu'au 31/12/2024, puis le 31/10/2025 ; action MB1, événement EXER, du 30/10/2025. Exercice.ErreurDateCloture de RIG v2 (Outils/DLL/RigMetier/Depot/Exercice.cs) lit la date statutaire du jour du contrôle. Dossier d'essai 7-date-statutaire-changee : rouge en dca-1.1.0, vert en dca-1.2.0. |
| `coherence_niveau_confidentialite` | 87 dépôts : 66279, 68808, 68940, 70142, 72849… (liste complète dans blocages-a-tort.json) | `dca-1.0.0, dca-1.1.0` | conforme ×87 | règle | Dépôt INPI en mode expert : le niveau (1 : comptes confidentiels, 78 dépôts ; 2 : compte de résultat confidentiel, 9 dépôts) est déclaré par modeExpert.confidentialityStatement / confidentialityIncomeStatement, et l'INPI n'envoie ni compteBilan ni compteResultat. RIG v2 ne recopie que ces deux-là dans la ligne du flux, donc « non ». La règle comparait ces « non » au niveau. Corrigée : le niveau est comparé aux cases du JSON INPI, mode expert compris, et la ligne du flux à ce que RIG v2 y recopie. | FluxGeneriqueDca.cs:700-710 (DMTDCA_CONFIDENTIALITE = compteBilan.confidentiel, « non » s'il est absent). RIG_DEV, 22 724 dépôts DCADEMAT tranchés depuis 2025 : 22 588 sans compteBilan ni compteResultat ; la règle de dca-1.1.0 en aurait bloqué 17 217 (niveaux 1, 2 et 4). Dossier d'essai tests/AnalyseDcaCheck/Dossiers/5-niveau-mode-expert : rouge en dca-1.1.0, vert en dca-1.2.0. |
| `verification_continuite_exercices` | 88925, 89050 | `dca-1.0.0, dca-1.1.0` | je ne sais pas ×2 | règle | Le début d'exercice du formulaire INPI contredit la clôture précédente du registre (88925 : début au 01/04/2024 pour une clôture au 31/03/2026, alors que l'exercice clos le 31/03/2025 est déposé ; 89050 : début au 01/07/2022, clôture précédente au 30/04/2022). La base seule ne dit pas qui se trompe, et l'IA de RIG v2 rend « PROCHE ». La règle proposait une réclamation. Corrigée : « Je ne sais pas », la période imprimée sur le bilan tranche. | RIG_DEV : dateDebutExerciceComptable du JSON INPI, dbo.EXERCICE des dossiers 97994 et 101461 ; DMTDCA_JSON_IA, verification_continuite_exercices_kbis = « PROCHE » sur les deux flux. Dossier d'essai 10-debut-inpi-contredit-registre : rouge en dca-1.1.0, vert en dca-1.2.0. |
| `verification_denomination` | 66279, 68058, 70142, 71466 | `dca-1.0.0, dca-1.1.0` | conforme ×4 | règle | L'INPI déclare l'ancienne dénomination de la société, inscrite au registre (INSPM_DENOMINATION_USAGE_ANC) ; la règle ne lisait que la dénomination actuelle. Corrigée : l'ancienne dénomination, le sigle et le nom commercial du registre sont acceptés. | RIG_DEV, dbo.INSCRIT_PM.INSPM_DENOMINATION_USAGE_ANC = la dénomination déclarée à l'INPI, dossiers 125181 (flux 66279, 68058, 70142) et 178876 (flux 71466). Dossier d'essai 8-denomination-ancienne : rouge en dca-1.1.0, vert en dca-1.2.0. |
| `verification_denomination` | 67473, 89171, 89172 | `dca-1.0.0, dca-1.1.0` | conforme ×3 | règle | Même nom écrit autrement : « société coopérative » en toutes lettres (67473), forme abrégée aux mots tronqués (89171), nom sans son sigle (89172). La règle exigeait les mêmes mots. Corrigée (ReglesDca.MemeNom) : sans les mots qui ne nomment pas (« société », articles, formes en toutes lettres), les mots de l'un sont, dans l'ordre, ceux de l'autre ou leurs débuts d'au moins trois lettres. | RIG_DEV : annualAccount.companyName du JSON INPI contre INSPM_DENOMINATION_USAGE / ENTRP_DESIGNATION des dossiers 80050, 191127 et 60757. ReglesDca.MemeNom vérifiée sur ces trois noms, et ses jumeaux refusés (un seul mot, autre nom, début de moins de trois lettres) : tests/AnalyseDcaCheck/Program.cs, Denominations. |
| `verification_denomination` | 89133 | `dca-1.0.0, dca-1.1.0` | je ne sais pas ×1 : la dénomination déclarée n'est ni la dénomination, ni l'ancienne, ni le sigle, ni le nom commercial du registre, mais même SIREN que le doss… | règle | Nom inconnu du registre (ni la dénomination, ni l'ancienne, ni le sigle, ni le nom commercial), mais même SIREN que le dossier : la société est identifiée, c'est son nom qui est à vérifier. La règle proposait une réclamation que RIG v2 ne fait pas (il ne contrôle pas la dénomination) et qu'aucun greffier n'a faite. Corrigée : « Je ne sais pas » (à revoir) ; un SIREN différent reste non conforme. | RIG_DEV : SIREN identique dans le flux et le dossier 141234 ; aucun des 11 015 motifs lus ne vise la dénomination (section « La décision du greffier se lit-elle par motif ? »). Dossier d'essai 9-denomination-inconnue-meme-siren ; jumeau refusé (SIREN différent, non conforme avec motif) dans tests/AnalyseDcaCheck/Program.cs. |
| `verification_exercice_deja_depose` | 88867 | `dca-1.0.0, dca-1.1.0` | conforme ×1 : l'INPI déclare un dépôt « … » : il remplace le dépôt B#/# (…) | règle | Second dépôt de l'exercice clos le 31/08/2025, déclaré « annule et remplace » à l'INPI (comptesAnnuels.nouveauDepot et modeExpert.depotRectificatif) : RIG v2 sélectionne alors l'exercice déjà déposé sans alerte, et le greffier l'a validé. La règle ne lisait pas nouveauDepot. Corrigée : un « annule et remplace » déclaré rend conforme. | RIG_DEV, exercice 626690 du dossier 96138 : dépôt B2025/024270 du 18/11/2025 (flux 82806), puis B2026/004566 du 26/11/2026 (ce flux, arrivé le 12/10/2026). FluxGeneriqueDca.cs:989-990 (redepose = nouveauDepot), PROC_DCA.cs:1690-1707. Dossier d'essai 6-annule-et-remplace : rouge en dca-1.1.0, vert en dca-1.2.0 ; jumeau refusé : 2-a-reclamer. |
| `verification_exercice_deja_depose` | 89201 | `dca-1.0.0, dca-1.1.0` | conforme ×1 : aucun dépôt antérieur de cet exercice | donnée | La copie V3 de dev porte, sur cet exercice, un dépôt B2026/004593 du 03/12/2026 absent de RIG_DEV : écrit dans la copie après sa préparation (01/12/2026), un mois après l'arrivée du flux (04/11/2026). Le propre dépôt du flux était déjà écarté. Corrigé à la lecture : un dépôt daté après l'arrivée du flux n'en fait plus un doublon (DossierDca, requête des exercices). | RIG_DEV : dernier dépôt B2026/004592 du 02/12/2026, aucun B2026/004593 ; B2026/004517 du 04/11/2026 porte DPTRC_ID_DMTDCA = 89201 (le dépôt du flux). Le rejeu dca-1.0.0, qui lit ce dossier dans la copie V3 sans ce filtre, le bloque ; dca-1.2.0, même lecture, non. |
| `verification_frais_dca` | 88784 | `dca-1.3.0` | **bloque encore à tort** ×1 : # frais de la procédure de non-dépôt dus à l'arrivée du flux, absents du paiement du guichet unique ; leur montant est au tarif du greffe (…… | non examiné | — | — |
| `verification_frais_dca` | 88806 | `dca-1.3.0` | **bloque encore à tort** ×1 : # frais de la procédure de non-dépôt dus à l'arrivée du flux, absents du paiement du guichet unique ; leur montant est au tarif du greffe (…… | non examiné | — | — |
| `verification_frais_dca` | 89050 | `dca-1.3.0` | **bloque encore à tort** ×1 : # frais de la procédure de non-dépôt dus à l'arrivée du flux, absents du paiement du guichet unique ; leur montant est au tarif du greffe (…… | non examiné | — | — |
| `verification_frais_dca` | 89066 | `dca-1.3.0` | **bloque encore à tort** ×1 : # frais de la procédure de non-dépôt dus à l'arrivée du flux, absents du paiement du guichet unique ; leur montant est au tarif du greffe (…… | non examiné | — | — |

### Et les laissés passer à tort

Chaque contrôle que le moteur V3 d'aujourd'hui laisse passer (conforme ou sans objet) alors que le greffier l'a réclamé, avec la même lecture.

| Contrôle | Dépôts (flux) | Constaté en | Aujourd'hui (`dca-1.3.0`) | Cause | Explication | Preuve |
|---|---|---|---|---|---|---|
| `coherence_niveau_confidentialite` | 71466 | `dca-1.2.0` | **passe encore à tort** ×1 : le niveau concorde avec les cases du mode expert ; la ligne du flux porte ce que RIG v# recopie de compteBilan et compteResultat (…) | pièce | Le JSON INPI est cohérent (niveau 2, compte de résultat confidentiel, déclaré en mode expert), mais la déclaration jointe est une déclaration de confidentialité TOTALE : le défaut est dans la pièce, que ce contrôle de la base ne lit pas (RIG v2 le voit par la lecture des pièces de son IA, coherenceNiveauxConfi). dca-1.0.0 et dca-1.1.0 « bloquaient » ce dépôt par l'erreur du mode expert : un accord de hasard, perdu avec la correction. À trancher par la lecture des pièces (étage 2, porte IA fermée) ou par une règle sur le classement de la déclaration. | RIG_DEV, motif 9LIB de l'événement 249855 : « Vous avez indiqué opter pour une confidentialité du compte de résultat, or vous avez joint une déclaration de confidentialité totale… » ; JSON INPI : niveauConfidentialite 2, modeExpert.confidentialityIncomeStatement true ; dépôt validé après régularisation. |
| `presence_declaration_confidentialite` | 67473 | `dca-1.0.0, dca-1.1.0, dca-1.2.0` | **passe encore à tort** ×1 : aucune confidentialité demandée | règle | Dépôt public (niveau 0) qui joint quand même une déclaration de confidentialité : le greffier demande de la retirer. Le contrôle ne cherche la déclaration que si une confidentialité est demandée et rend « sans objet » sinon ; il ne signale pas une déclaration en trop. Non corrigé dans ce lot (il porte sur les blocages à tort) : règle à ajouter — déclaration reconnue alors qu'aucune confidentialité n'est demandée — et à mesurer avant de l'activer. | RIG_DEV, motif 9LIB de l'événement 243813 : « Merci de supprimer le document "déclaration de confidentialité", vous avez opté pour un dépôt entièrement public. » ; JSON INPI : niveauConfidentialite 0 ; dépôt validé après régularisation. |

## Pourquoi le moteur V3 ne sait pas

**Cause « copie de dev incomplète »** — mesurée : le dossier de chacun des 29 dépôts que la copie V3 de dev connaît est relu dans la copie ET dans la base source. Il manque à la copie, pour 10 d'entre eux, ce que la source a :

- aucune fiche société : 10 dossier(s) — 21246, 101731, 136442, 142455, 152790, 163602, 181425, 187723, 201218, 207956.
- dirigeants en moins : 10 dossier(s) — 21246, 101731, 136442, 142455, 152790, 163602, 181425, 187723, 201218, 207956.
- exercices en moins : 9 dossier(s) — 21246, 101731, 136442, 142455, 152790, 163602, 181425, 187723, 201218.

Ici (mode auto), ces 10 dossiers sont lus dans SQL-DEV\DEV / RIG_DEV, base d'origine de la copie (lecture seule, comme les 22 695 dépôts que la copie n'a pas) ; les 19 autres, complets, dans la copie. Flux relus dans la source : 84969, 89197, 89199, 89200, 89201, 89207, 89210, 89213, 89216, 89220.

Absent des DEUX bases (une vraie absence du registre de dev, pas un défaut de la copie) : capital variable inscrit sans montant (CAPITAL.CPTL_VARIABLE = 1, CPTL_MONTANT nul), dossier(s) 13105, 80050, 178876 ; aucun montant de capital inscrit (pas de ligne CAPITAL, ou montant nul), dossier(s) 142455.

Les raisons de ses « je ne sais pas » les plus fréquentes (contrôles qui ont tourné ; le détail propre à un dépôt est masqué par « … ») :

| Contrôle | Raison | Fois |
|---|---|---:|
| `bilan_lisible` | pièce illisible (…) | 21 |
| `presence_bilan_actif` | le bilan actif : classement incertain, pièce « … » (…) | 12 |
| `coherence_holding` | l'activité mentionne des participations ou des valeurs mobilières : holding à vérifier (…) | 7 |
| `presence_affectation_resultat` | la proposition et la résolution d'affectation du résultat : classement incertain, pièce « … » (…) | 7 |
| `capital_social_bilan_vs_kbis` | aucun capital inscrit au registre (…) | 5 |
| `verification_frais_dca` | la diligence # dit une relance faite (…) mais la base n'en garde aucune (…) | 4 |
| `verification_date_piece` | aucune date de clôture lue sur le bilan ni le compte de résultat (…) | 3 |
| `verification_date_piece` | aucune date de clôture lue sur le bilan ni le compte de résultat (…) ; pièce illisible (…) | 3 |
| `presence_annexes` | l'annexe : classement incertain, pièce « … » (…) | 2 |
| `presence_compte_de_resultat` | le compte de résultat : classement incertain, pièce « … » (…) | 2 |
| `verification_continuite_exercices` | l'exercice commence le #/#/# au lieu du #/#/# : le début déclaré contredit la clôture précédente du registre, la période imprimée sur le bilan tranche (…) | 2 |
| `presence_affectation_resultat` | pièce illisible (…) : la proposition et la résolution d'affectation du résultat y est peut-être | 1 |
| `presence_bilan_passif` | le bilan passif : classement incertain, pièce « … » (…) | 1 |
| `verification_denomination` | la dénomination déclarée n'est ni la dénomination, ni l'ancienne, ni le sigle, ni le nom commercial du registre, mais même SIREN que le dossier (…) : la société… | 1 |
| `verification_frais_dca` | frais de la relance n° # du #/#/# pour non-dépôt des comptes : facturés, mais pas par la demande de ce flux, et la diligence est close le #/#/#, après son arriv… | 1 |

**« Aucun capital inscrit au registre » (5 dépôts), par cause lue dans le dossier qu'a lu le moteur :** capital variable inscrit sans montant (CAPITAL.CPTL_VARIABLE = 1, CPTL_MONTANT nul) ×4 (flux 67473, 71466, 74838, 87295) ; aucun montant de capital inscrit (pas de ligne CAPITAL, ou montant nul) ×1 (flux 89213). Un capital variable inscrit sans montant n'a rien à comparer : la règle du capital (`ReglesDca.RegleCapital`) rend « je ne sais pas » sur le montant absent avant de regarder la variabilité, qui rend « sans objet » quand un montant existe — à trancher dans la règle, pas par la mesure.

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
| à revoir | 121 | 2 | 0 |
| à réclamer | 2 | 1 | 0 |
| impossible | 27 | 14 | 0 |

### Pourquoi le moteur V3 rend 0 « prêt à valider » et 3 « à réclamer » (calculé par le banc)

La synthèse du moteur (`MoteurAnalyse.Synthetiser`) rend **« à revoir » dès qu'un seul contrôle rend « je ne sais pas »** (ou un non conforme sans motif de réclamation), **« à réclamer » seulement pour un non conforme qui porte un motif**, et rien pour une analyse impossible.

**« À revoir » : 123 dépôts.** La porte de lecture IA est fermée (aucune pièce n'est envoyée) : les contrôles de lecture rendent « je ne sais pas, lecture IA non branchée » — de 6 à 10 par dépôt (médiane 9), parmi 10 contrôles (`capital_social_bilan_vs_kbis`, `mention_associe_unique`, `presence_resolution_approuvee`, `presence_signature`, `signature_declaration_confidentialite`, `taille_entreprise`, `valeur_bilan_vs_pvag`, `verification_date_lieu_signature`, `verification_qualite_signataire`, `verification_signataire_kbis`).

- **77** n'ont pour « je ne sais pas » que ces contrôles de lecture : ils seraient « prêts à valider » si la lecture des pièces confirmait chacun d'eux (76 ont été validés par le greffier).
- **46** ont aussi un autre « je ne sais pas » (règle sur la base, pièce illisible ou mal classée, lecture sans réponse) ; contrôles en cause (dépôts) : `bilan_lisible` 21, `presence_bilan_actif` 12, `presence_affectation_resultat` 8, `verification_date_piece` 6, `coherence_holding` 4, `presence_annexes` 2, `presence_compte_de_resultat` 2, `capital_social_bilan_vs_kbis` 1, `presence_bilan_passif` 1, `verification_continuite_exercices` 1, `verification_denomination` 1, `verification_frais_dca` 1.
- **0** n'ont, hors lecture, qu'un non conforme sans motif de réclamation (à revoir par le greffier).

**« Impossible » : 41 dépôts**, sans synthèse : pièces introuvables (…) : dossier vide : aucune pièce ×21 ; pièces introuvables (…) : dossier absent ×20. Leurs contrôles sur la base restent rendus (« étage 1 seul ») ; ceux qui lisent une pièce ne sont pas jugés. Dont réclamés ou refusés par le greffier : 14.

**« À réclamer » : il faudrait un non conforme avec motif.** Sur les 17 dépôts réclamés ou refusés par le greffier (14 « impossible », 2 « à revoir », 1 « à réclamer »), voici chaque motif du greffier et ce que le moteur V3 rend sur les contrôles qu'il vise :

| Motif du greffier (règle de la table) | Dépôts | Contrôles visés | Ce que rend le moteur V3 |
|---|---:|---|---|
| Frais à régler | 8 | `verification_frais_dca` | non conforme avec motif ×8 |
| (motif non rattaché par la table) | 5 | aucun | rien à juger |
| Demande du déposant ou motif général | 2 | aucun | rien à juger |
| Signature ou certification « conforme à l'original » | 2 | `presence_signature` | lecture IA fermée ×2 |
| Affectation du résultat absente | 1 | `presence_affectation_resultat` | pièces non lues (introuvables) ×1 |
| Date portée sur une pièce | 1 | `verification_date_piece` | pièces non lues (introuvables) ×1 |
| Déclaration de confidentialité | 1 | `presence_declaration_confidentialite` | pièces non lues (introuvables) ×1 |

Le moteur V3 dit non conforme, avec un motif, au moins un contrôle de 8 de ces 17 dépôts ; un tel dépôt n'est « à réclamer » que si l'analyse est finie (pièces lues).

## Garde de non-régression

Le moteur V3 ne fait moins bien que le score de référence sur aucun contrôle (marge 5 %).

## Comment la référence est construite

1. Un **avis du greffier** sur un contrôle (écran DCA, `soc.AvisAnalyseDepot`) fait foi pour ce contrôle.
2. Sinon, un **motif** de réclamation ou de refus (`v2.EVENEMENT_ATTENDU` → `v2.MOTIF_EVENEMENT`) rattaché à un contrôle par la table de correspondance rend ce contrôle **non conforme**, même si le dépôt a été validé ensuite (il a été reçu avec ce défaut).
3. Sinon, un dépôt **validé** rend chaque contrôle **conforme** : le greffier l'a laissé passer.
4. Un dépôt réclamé ou refusé ne tranche que les contrôles visés par ses motifs ; les autres ne comptent pas.
5. IA de RIG v2 : `CORRESPOND` = passe, `PAS DE CORRESPONDANCE` = bloque, `PROCHE` = je ne sais pas ; un contrôle jugé sur plusieurs pièces garde le plus sévère ; ses ids sont ramenés à ceux du moteur V3 par la table (`aliasV2`). Moteur V3 : Conforme et Sans objet = passe, Non conforme = bloque.
