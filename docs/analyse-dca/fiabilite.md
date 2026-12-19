# Fiabilité de l'analyse des DCA dématérialisés — contrôle par contrôle

Produit le 19/12/2026 à 06:54 par le banc `tests\AnalyseDcaFiabiliteCheck` (mesure sur base). Fichier régénéré à chaque mesure : ne pas l'éditer à la main.

| | |
|---|---|
| Décisions des greffiers lues dans | SQL-DEV\DEV / RIG_DEV (lecture seule, tables dbo.*) |
| Période | demandes DCADEMAT créées du 01/01/2025 au 19/12/2026 |
| Moteur V3 | version `dca-2.0.0`, lu sur 127.0.0.1,14330 / rigv3_rep_RIGDEV_v3_20261201_195429 (copie de dev de SQL-DEV\DEV / RIG_DEV préparée le 01/12/2026) quand elle a le flux, sinon SQL-DEV\DEV / RIG_DEV (tables dbo.*, lecture seule) |
| Pièces des flux | `\\ged2.intranet.com\INTEGRATION_BILANS_DEMAT$\9995` (554 dossiers de flux) |
| Lecture IA du moteur V3 (étage 2) | non branchée (porte fermée par défaut : aucune pièce n'est envoyée) — un contrôle de lecture que le code n'a pas tenté est « non jugé » ; une lecture tentée par le code sans conclusion est un « je ne sais pas » (dca-1.9.0) |
| Signature vue sur l'image de la page | détecteur local réglé (`DetecteurSignature.cs`, seuil calibré 0,90, sur le processeur : aucune pièce ne sort), comme le serveur avec la section `AnalyseDepots:Signature` |
| Table motifs → contrôles | `motifs-2` (`tests\AnalyseDcaFiabiliteCheck\correspondances.json`) |

## En tête : ce que le moteur V3 laisse passer, et ce qu'il envoie au greffier

| | |
|---|---|
| Dépôts analysés par le moteur V3 | 167 (validés : 150 · réclamés : 17 · refusés : 0) |
| **Prêt à valider** | 0 — validés par le greffier : 0 · réclamés : 0 · refusés : 0 |
| **Partent au greffier** | 167 — à revoir : 123 · à réclamer : 3 · impossible (pièces introuvables ou analyse en échec) : 41 |
| **Défauts laissés passer** (garde sans marge : 0 exigé) | **0** |

**Sur quoi ce zéro est prouvé.**

- **Dépôts réclamés ou refusés** : 1 440 tranchés dans la période ; 17 dans le périmètre du moteur V3 ; **leurs pièces lues pour 3** (flux 87449 réclamé → à réclamer, 88819 réclamé → à revoir, 88820 réclamé → à revoir). Le point (a) — aucun réclamé ou refusé « prêt à valider » — n'est **prouvé que sur ces 3** : les 14 autres sont « impossible » (pièces introuvables), ils partent au greffier sans avoir été lus.
- **Défauts relevés par le greffier sur des dépôts aux pièces lues** (contrôle × dépôt, motif rattaché ou avis) : 1 — jugés par le moteur V3 : 1 (bloqués (non conforme) 1 · signalés (je ne sais pas) 0 · laissés passer 0). Le point (b) — aucun défaut rendu conforme ou sans objet — est prouvé sur les 1 jugés.
- **Pourquoi si peu de réclamés avec leurs pièces** : le partage ne garde que les pièces de 147 des 22 724 dépôts tranchés de la période. Les pièces des dépôts validés plus anciens sont archivées dans Vidiged (base DEPOT), qui n'est pas déclarée en dev ; celles des dépôts réclamés ou refusés ne sont pas archivées (information du plan, non mesurée par ce banc). Les dépôts validés après une réclamation entrent dans le point (b) quand leurs pièces sont lues.

### Pourquoi ils partent au greffier

**« Impossible » : 41 dépôts**, sans synthèse : pièces introuvables (…) : dossier vide : aucune pièce ×21 ; pièces introuvables (…) : dossier absent ×20.

**« À revoir » ou « à réclamer » : 126 dépôts.** Chaque contrôle qui empêche « prêt à valider » (il ne rend ni conforme ni sans objet avec sa raison) ; « lui seul » : les dépôts qu'il est seul à retenir — ils seraient « prêt à valider » s'il tranchait conforme.

| Contrôle | id | Dépôts qu'il retient | dont lui seul | Ce qu'il rend le plus souvent |
|---|---|---:|---:|---|
| Signature du procès-verbal d'approbation | `presence_signature` | 123 | 0 | je ne sais pas : signature non détectée : « … », page # (…) : aucune signature au-dessus du seuil de # % (…) ; « … », page # (…) : aucune signature au… (×50) |
| Date et lieu du procès-verbal | `verification_date_lieu_signature` | 118 | 0 | je ne sais pas : lecture par le code : aucune formule « … » dans le procès-verbal : la date et le lieu ne sont pas lus (…) ; lecture IA non branchée (×117) |
| Résultat du bilan et de l'affectation | `valeur_bilan_vs_pvag` | 114 | 0 | je ne sais pas : lecture par le code : procès-verbal : # #,# € ; aucune ligne « … » ni « … » chiffrée lue sur le bilan ni le compte de résultat ; résu… (×40) |
| Capital social du bilan et du registre | `capital_social_bilan_vs_kbis` | 79 | 0 | je ne sais pas : lecture par le code : aucune ligne « … » chiffrée lue au passif du bilan (…) : le capital inscrit (…) n'est pas comparé ; capital au … (×68) |
| Signature de la déclaration de confidentialité | `signature_declaration_confidentialite` | 73 | 0 | je ne sais pas : signature non détectée : « … », page # (…) : aucune signature au-dessus du seuil de # % (…) ; « … », page # (…) : aucune signature au… (×54) |
| Taille de l'entreprise et confidentialité demandée | `taille_entreprise` | 72 | 0 | je ne sais pas : lecture par le code : taille pour « … » (…) : total du bilan : aucune ligne chiffrée lue (…) ; chiffre d'affaires : aucune ligne chif… (×20) |
| Qualité du signataire | `verification_qualite_signataire` | 70 | 0 | je ne sais pas : lecture par le code : aucun dirigeant inscrit n'est nommé mot à mot dans le bloc de signature du procès-verbal : la qualité n'est rat… (×44) |
| Signataire inscrit au registre | `verification_signataire_kbis` | 58 | 0 | je ne sais pas : lecture par le code : aucun dirigeant inscrit (…) n'est nommé mot à mot là où signe le procès-verbal (…) : nom d'usage, initiale, sig… (×44) |
| Pièces lisibles | `bilan_lisible` | 21 | 0 | je ne sais pas : pièce illisible (…) (×21) |
| Forme juridique imprimée et registre | `coherence_forme_juridique` | 19 | 0 | je ne sais pas : pièce illisible (…) : la forme juridique y est peut-être imprimée (×13) |
| Présence du bilan actif | `presence_bilan_actif` | 17 | 0 | je ne sais pas : le bilan actif : classement incertain, pièce « … » (…) (×12) |
| Résolution d'affectation du résultat votée | `presence_resolution_approuvee` | 15 | 0 | je ne sais pas : lecture par le code : la phrase d'affectation est lue, mais ni un vote (…), ni une décision de l'associé unique, ni un titre « … » ne… (×7) |
| Date de clôture imprimée sur les comptes | `verification_date_piece` | 12 | 0 | je ne sais pas : sur la page # de « … », du texte est recouvert par une annotation (…) : ce qui est lu n'est peut-être pas ce que montre la page (…), … (×6) |
| Présence de l'affectation du résultat | `presence_affectation_resultat` | 9 | 0 | je ne sais pas : la proposition et la résolution d'affectation du résultat : classement incertain, pièce « … » (…) (×7) |
| Décision de l'associé unique | `mention_associe_unique` | 6 | 0 | je ne sais pas : lecture par le code : le procès-verbal ne nomme pas l'associé unique (…) : assemblée d'associés, ou formulation inconnue -- à vérifie… (×5) |
| Niveau de confidentialité (flux / INPI) | `coherence_niveau_confidentialite` | 5 | 0 | je ne sais pas : le niveau concorde avec les cases du mode expert ; la ligne du flux porte ce que RIG v# recopie de compteBilan et compteResultat (…) … (×4) |
| Signataire de la déclaration de confidentialité | `verification_identite_signataire` | 5 | 0 | je ne sais pas : lecture par le code : aucun dirigeant inscrit (…) n'est nommé mot à mot là où signe la déclaration de confidentialité (…) : nom d'usa… (×3) |
| Holding et confidentialité | `coherence_holding` | 4 | 0 | je ne sais pas : l'activité mentionne des participations ou des valeurs mobilières : holding à vérifier (…) (×4) |
| Frais de relance et d'injonction à régler | `verification_frais_dca` | 4 | 0 | non conforme avec motif : # frais de la procédure de non-dépôt dus à l'arrivée du flux, absents du paiement du guichet unique ; leur montant est au ta… (×3) |
| Présence des annexes | `presence_annexes` | 2 | 0 | je ne sais pas : l'annexe : classement incertain, pièce « … » (…) (×2) |
| Présence du compte de résultat | `presence_compte_de_resultat` | 2 | 0 | je ne sais pas : le compte de résultat : classement incertain, pièce « … » (…) (×2) |
| Continuité des exercices | `verification_continuite_exercices` | 2 | 0 | je ne sais pas : l'exercice commence le #/#/# au lieu du #/#/# : le début déclaré contredit la clôture précédente du registre, la période imprimée sur… (×2) |
| Catégorie d'entreprise nommée par la déclaration | `coherence_type_entreprise` | 1 | 0 | je ne sais pas : la déclaration nomme plusieurs catégories (…) : celle de la société se lit sur la pièce (×1) |
| Présence du bilan passif | `presence_bilan_passif` | 1 | 0 | je ne sais pas : le bilan passif : classement incertain, pièce « … » (…) (×1) |
| Dénomination | `verification_denomination` | 1 | 0 | je ne sais pas : la dénomination déclarée n'est ni la dénomination, ni l'ancienne, ni le sigle, ni le nom commercial du registre, mais même SIREN que … (×1) |

Nombre de contrôles qui retiennent chaque dépôt : 3 : 9 · 4 : 16 · 5 : 15 · 6 ou plus : 86.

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

**Tranchée : oui pour l'état, en partie pour le motif.** L'état de la demande (`DMND_ETAT_DEMANDE` V / N / O) dit toujours si le dépôt est passé. Le motif de l'événement attendu se lit, mais c'est un texte libre (code `9LIB`) dans 51,5 % des cas : la table de mots-clés en rattache **39,3 % à un contrôle de contenu**, 48 % à des frais à régler (contrôle `verification_frais_dca`, dans le moteur V3 depuis `dca-1.3.0`), 8,1 % sont une demande du déposant ou un motif général (aucun contrôle), et **4,6 % restent non rattachés**. La référence prend donc l'état pour tout dépôt et le motif seulement quand il vise un contrôle ; les avis contrôle par contrôle de l'écran la remplacent dès qu'ils existent.

- Motifs lus : 11 015 (sur 6 826 dépôts) ; texte libre `9LIB` : 5 678.
- Rattachés à un contrôle de contenu : 4 333 ; frais seulement : 5 282 ; demande du déposant ou motif général : 896 ; non rattachés : 504.
- Dépôts réclamés ou refusés : 1 440 — pour un défaut de contenu rattaché : 1 022 ; pour des frais seulement : 304 ; sans motif rattaché : 114.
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
| Compte de résultat dans une pièce publiée | 84 |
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
| Veuillez | 15 |
| Nous avons bien reçu la régularisation, mais celle-ci étant partielle le dossier est rejet… | 9 |
| Nous sommes contraint de refuser votre dossier pour incohérence, en effet votre bilan se c… | 8 |
| Etant donné que la régularisation est partielle nous sommes contraint de rejeter le dossie… | 8 |
| La régularisation étant partielle, le dossier est rejeté. | 8 |
| Veuillez joindre le rapport sur la gestion du groupe. | 6 |
| Rectifier la confidentialité qui est erronnée. | 5 |
| Merci de supprimer le doublon de la liasse comptable. | 3 |
| Vous avez indiqué dans la synthèse qu'il s'agit d'un dépôt de comptes consolidés, or c'est… | 3 |
| Veuillez régulariser avant que le dépôt ne soit refusé. | 3 |
| Veuillez d'abord déposer les comptes sociaux avant les comptes consolidés. | 3 |

## En tout — sur les mêmes jugements

Un **jugement** = un contrôle sur un dépôt dont le greffier a tranché ce contrôle. **Accord** : l'analyse rend ce que le greffier a décidé. **Ne bloque pas à tort** : parmi les contrôles que le greffier a laissé passer, la part que l'analyse ne dit pas non conformes. **Défauts bloqués** : parmi les défauts que le greffier a relevés, la part que l'analyse dit non conformes. **Laissé passer à tort** : le greffier l'a réclamé, l'analyse le dit conforme. **Bloqué à tort** : le greffier l'a laissé passer, l'analyse le dit non conforme. **Non jugé** : l'analyse n'a pas ce contrôle, ou il n'a pas tourné (lecture IA fermée sans que le code ait rien tenté, pièces introuvables) ; il n'entre pas dans les taux. Une lecture **tentée par le code** qui ne conclut pas est un vrai « je ne sais pas » du moteur : elle compte. **Sans objet** (le moteur V3 n'a rien lu, le contrôle ne s'applique pas) : ni accord ni jugement, hors de tout taux et de tout compte de jugements — il s'affiche à côté (« et N sans objet, hors jugements »).

Les deux analyses ne jugent pas les mêmes contrôles : leurs taux ne se comparent que sur les **mêmes jugements** — les mêmes couples (dépôt, contrôle) des deux côtés : les 127 dépôts que toutes deux ont analysés, et seulement les contrôles que toutes deux y ont jugés (conforme, non conforme ou je ne sais pas). Un contrôle que le moteur V3 rend « sans objet » sort des **deux** lignes (308 couples ici) : il n'est jugé ni d'un côté ni de l'autre. Les deux lignes portent donc le même nombre de jugements. « Dépôts » : ceux qui ont au moins un de ces jugements (un dépôt réclamé ne tranche que les contrôles visés par ses motifs).

| Analyse | Dépôts | Contrôles | Jugements | Accord | Ne bloque pas à tort | Défauts bloqués | Laissés passer à tort | Bloqués à tort | Je ne sais pas |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| IA de RIG v2 | 123 | 29 | 2 591 | 97,7 % | 98,6 % (2 554/2 591) | — | 0 | 37 | 23 |
| Moteur V3 | 123 | 29 | 2 591 | 81,7 % | 99,9 % (2 589/2 591) | — | 0 | 2 | 472 |

Sur ces 2 591 mêmes jugements, 2 591 (100 %) n'ont pour vérité que « dépôt validé, donc tout conforme » et 0 seulement sont un défaut relevé par le greffier : l'accord mesure ici surtout « ne bloque pas à tort ». Ce que chaque analyse trouve des défauts se lit dans « Défauts trouvés », plus bas.

### À part : ce que l'une juge et l'autre non (mêmes dépôts)

**Le moteur V3 ne fait pas 205 jugements de RIG v2, sur 4 contrôles** : contrôle absent du moteur V3 — 205 jugements, 4 contrôle(s) (`coherence_titre_intitule`, `coherence_type_document`, `piece_multiple_fusionnee`, `verification_rapport_complet`). Ces jugements ne sont pas dans le tableau ci-dessus : le moteur V3 n'y est ni bon ni mauvais, il ne les fait pas.

**L'IA de RIG v2 ne rend pas 1 105 jugements du moteur V3 (et 795 sans objet, hors jugements)**, sur 39 contrôles — dont 7 qu'elle ne rend sur aucun de ces dépôts (`cloture_statutaire`, `fichiers_declares`, `mention_associe_unique`, `presence_bilan_simplifie`, `signature_declaration_confidentialite`, `verification_date_lieu_signature`, `verification_denomination`) ; les autres, elle ne les rend que sur une partie des dépôts. Ils ne sont pas non plus dans le tableau ci-dessus (colonne de droite).

| Contrôle | id | Jugés par RIG v2 seule | Pourquoi le moteur V3 ne les juge pas | Jugés par le moteur V3 seul |
|---|---|---:|---|---:|
| Cohérence titre / intitulé (RIG v2) | `coherence_titre_intitule` | 77 | contrôle absent du moteur V3 ×77 | 0 |
| Cohérence du contenu de la pièce (RIG v2) | `coherence_type_document` | 121 | contrôle absent du moteur V3 ×121 | 0 |
| Pièces jointes fusionnées (RIG v2) | `piece_multiple_fusionnee` | 2 | contrôle absent du moteur V3 ×2 | 0 |
| Vérification du rapport complet (RIG v2) | `verification_rapport_complet` | 5 | contrôle absent du moteur V3 ×5 | 0 |
| **Total** (tous contrôles) | | **205** | | **1 105 (et 795 sans objet, hors jugements)** |

### Chacune sur tous ses jugements — ne se comparent pas

Chaque ligne compte les contrôles que CETTE analyse juge : un taux plus haut d'une ligne à l'autre ne dit pas qu'une analyse est meilleure, seulement qu'elle juge d'autres contrôles. Ces totaux servent à suivre une même analyse d'une version à l'autre (garde de non-régression).

| Analyse | Dépôts | Jugements | Accord | Laissés passer à tort | Bloqués à tort | Je ne sais pas | Non jugés |
|---|---:|---:|---:|---:|---:|---:|---:|
| IA de RIG v2 — dépôts communs | 127 | 3 104 | 97,5 % | 0 | 43 | 34 | 2 187 |
| Moteur V3 — dépôts communs | 127 | 3 696 | 78 % (et 1 103 sans objet, hors jugements) | 0 | 2 | 810 | 492 |
| IA de RIG v2 — tous ses dépôts | 127 | 3 104 | 97,5 % | 0 | 43 | 34 | 2 187 |
| Moteur V3 — tous ses dépôts | 167 | 3 961 | 79,2 % (et 1 313 sans objet, hors jugements) | 0 | 4 | 818 | 1 189 |

### Défauts trouvés

Le pendant de « ne bloque pas à tort » : sur les dépôts que le greffier a **réclamés ou refusés pour un défaut rattaché à un contrôle** (motif pris par la table des motifs), combien chaque analyse en bloque. Un dépôt compte une fois : **en bloque** si l'analyse dit non conforme au moins un contrôle visé par le greffier ; sinon **le signale** si elle rend « je ne sais pas » sur l'un d'eux ; sinon **le laisse passer** si elle en dit un conforme ; sinon **ne le juge pas**. « Ne bloque pas à tort » est pris sur les mêmes dépôts que la ligne, tous contrôles jugés. Un « sans objet » du moteur V3 n'est pas un jugement : il n'entre dans aucune colonne (un « sans objet » sur un défaut relevé est un défaut laissé passer : la garde sans marge le refuse, en tête du rapport).

| Analyse | Dépôts | Réclamés ou refusés | dont pour un défaut rattaché | En bloque au moins un | Le signale (je ne sais pas) | Le laisse passer | Ne le juge pas | Défauts bloqués (contrôle × dépôt) | Ne bloque pas à tort |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| IA de RIG v2 — ses dépôts | 127 | 4 | 2 | 0 | 0 | 0 | 2 | 0 % (0/2) | 98,6 % (3 061/3 104) |
| Moteur V3 — les mêmes dépôts | 127 | 4 | 2 | 2 | 0 | 0 | 0 | 100 % (2/2) | 99,9 % (3 692/3 694) |
| Moteur V3 — tous ses dépôts | 167 | 17 | 11 | 8 | 0 | 0 | 3 | 61,5 % (8/13) | 99,9 % (3 945/3 949) |

Les dépôts validés après une réclamation (7 parmi les dépôts mesurés, 12 défauts) n'entrent pas ici : le greffier a fini par les valider. Leurs défauts entrent dans « Défauts bloqués » du tableau de tête quand les deux analyses les jugent (0 ici). Un défaut que le moteur V3 « ne juge pas » est un contrôle qu'il n'a pas ou qu'il ne lit pas porte IA fermée, ou un dépôt aux pièces introuvables ; le détail par motif est sous la synthèse par dépôt.

## Les contrôles de RIG v2 ajoutés au moteur V3 depuis `dca-1.2.0` : frais à régler (dca-1.3.0), greffe compétent (dca-1.3.0), date de clôture imprimée (dca-1.3.0), forme juridique imprimée (dca-1.4.0), catégorie nommée par la déclaration (dca-1.4.0), article l.232-25 cité (dca-1.4.0), compte de résultat hors des pièces publiées (dca-1.4.0), signataire de la déclaration (lecture ia) (dca-1.4.0)

8 des 13 contrôles de l'IA de RIG v2 que le moteur V3 n'avait pas en `dca-1.2.0` : décidés par le code, sans IA, sauf la question fermée de lecture marquée « lecture IA » (non jugée tant que la porte est fermée). **Rendus** : ce que le moteur V3 dit sur tous les dépôts qu'il a analysés. **Jugements** : ceux dont le greffier a tranché le contrôle (référence en bas de page). **Mêmes dépôts** : les jugements que les DEUX analyses rendent (conforme, non conforme ou je ne sais pas) — seul endroit où l'accord de RIG v2 et celui du moteur V3 se comparent. Ceux qui restent absents, et pourquoi : « Les contrôles de RIG v2 que le moteur V3 ne fait pas », plus bas.

| Contrôle | Ajouté en | Rendus par le moteur V3 | Jugements V3 | Accord avec le greffier | Bloqués à tort | Laissés passer à tort | Je ne sais pas | Mêmes dépôts | Accord V3 | Accord RIG v2 | RIG v2 : bloqués à tort |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Frais à régler `verification_frais_dca` | `dca-1.3.0` | conforme 150 · non conforme 12 · je ne sais pas 5 | 158 | 94,3 % (149/158) | 4 | 0 | 5 | 123 | 97,6 % (120/123) | 77,2 % (95/123) | 28 |
| Greffe compétent `verification_greffe` | `dca-1.3.0` | conforme 167 | 150 | 100 % (150/150) | 0 | 0 | 0 | 118 | 100 % (118/118) | 100 % (118/118) | 0 |
| Date de clôture imprimée `verification_date_piece` | `dca-1.3.0` | conforme 114 · je ne sais pas 12 · non joué 41 (pièces introuvables) | 123 | 90,2 % (111/123) | 0 | 0 | 12 | 122 | 91 % (111/122) | 100 % (122/122) | 0 |
| Forme juridique imprimée `coherence_forme_juridique` | `dca-1.4.0` | conforme 49 · je ne sais pas 19 · sans objet 58 · non joué 41 (pièces introuvables) | 66 (et 57 sans objet, hors jugements) | 72,7 % (48/66) | 0 | 0 | 18 | 27 (et 30 sans objet, hors jugements) | 74,1 % (20/27) | 100 % (27/27) | 0 |
| Catégorie nommée par la déclaration `coherence_type_entreprise` | `dca-1.4.0` | conforme 73 · je ne sais pas 1 · sans objet 62 · non joué 31 (pièces introuvables) | 72 (et 60 sans objet, hors jugements) | 100 % (72/72) | 0 | 0 | 0 | 72 | 100 % (72/72) | 100 % (72/72) | 0 |
| Article L.232-25 cité `presence_articles_legaux` | `dca-1.4.0` | conforme 74 · sans objet 62 · non joué 31 (pièces introuvables) | 72 (et 60 sans objet, hors jugements) | 100 % (72/72) | 0 | 0 | 0 | 72 | 100 % (72/72) | 100 % (72/72) | 0 |
| Compte de résultat hors des pièces publiées `presence_donnees_chiffrees_compte_resultat` | `dca-1.4.0` | conforme 74 · sans objet 62 · non joué 31 (pièces introuvables) | 72 (et 60 sans objet, hors jugements) | 100 % (72/72) | 0 | 0 | 0 | 1 | 100 % (1/1) | 100 % (1/1) | 0 |
| Signataire de la déclaration (lecture IA) `verification_identite_signataire` | `dca-1.4.0` | conforme 69 · je ne sais pas 5 · sans objet 62 · non joué 31 (lecture IA fermée) | 72 (et 60 sans objet, hors jugements) | 93,1 % (67/72) | 0 | 0 | 5 | 3 | 100 % (3/3) | 100 % (3/3) | 0 |

- **Frais à régler** (`verification_frais_dca`) — source : relances et injonction de déposer de l'exercice (`v2.EXERCICE` → `DILIGENCE_RCS` → `RELANCE_RCS`, `INSTANCE`), non facturées à l'arrivée du flux, contre le panier payé au guichet unique (JSON INPI, `annualAccount.carts`). **Le montant n'est pas dans la base** : RIG v2 le calcule au tarif du jour par sa facturation (l'article `RCSDCA1` est facturé 0 € et ses composants à part, `ARTICLE_UTILISE` de RIG_DEV) — le motif nomme les frais et leur date, le greffier en porte le montant.
  « Je ne sais pas » : la diligence # dit une relance faite (…) mais la base n'en garde aucune (…) ×4 ; frais de la relance n° # du #/#/# pour non-dépôt des comptes : facturés, mais pas par la demande de ce flux, et la diligence est close le #/#/#, après son arriv… ×1.
- **Greffe compétent** (`verification_greffe`) — source : le dossier RCS du dépôt et le ressort du greffe de la base (`v2.INFO_GREFFE`) : son siège (`ETABLISSEMENT` SPM / HRM), sinon son établissement principal. Non conforme seulement sans aucun dossier ; un siège dans un autre ressort (inscription secondaire) reste « je ne sais pas » : RIG_DEV en a refusé 12 pour incompétence et validé 15 depuis 2025.
- **Date de clôture imprimée** (`verification_date_piece`) — source : le texte des pages classées bilan ou compte de résultat (couche texte ou reconnaissance de texte), lu par expressions régulières (« exercice clos le … », « du … au … », « bilan au … », « Exercice N … ») contre la clôture déposée ; une date lue par reconnaissance de texte, ou celle d'un autre exercice seule, rend « je ne sais pas ».
  « Je ne sais pas » : sur la page # de « … », du texte est recouvert par une annotation (…) : ce qui est lu n'est peut-être pas ce que montre la page (…), rien n'est conclu -- à véri… ×6 ; aucune date de clôture lue sur le bilan ni le compte de résultat (…) ×3 ; aucune date de clôture lue sur le bilan ni le compte de résultat (…) ; pièce illisible (…) ×3.
- **Forme juridique imprimée** (`coherence_forme_juridique`) — source : la mention « forme + au capital » liée à la société (sur la ligne de sa dénomination, ou en tête de la suivante : « X, SAS au capital de … ») contre `INSPM_FORME_JURIDIQUE_UTI` ; aucune mention : sans objet, comme RIG v2 (« si présente ») ; une autre forme : non conforme sans motif (à revoir), « je ne sais pas » si elle est lue par reconnaissance de texte.
  « Je ne sais pas » : pièce illisible (…) : la forme juridique y est peut-être imprimée ×13 ; sur la page # de « … », du texte est recouvert par une annotation (…) : ce qui est lu n'est peut-être pas ce que montre la page (…), rien n'est conclu -- à véri… ×5 ; forme imprimée « … », mais la forme juridique du registre n'est pas reconnue (…) : rien à quoi la comparer ×1.
- **Catégorie nommée par la déclaration** (`coherence_type_entreprise`) — source : la catégorie que nomme la déclaration de confidentialité (micro-entreprise, petite ou moyenne entreprise) contre le niveau demandé — la définition de RIG v2 relue dans ses réponses (« Le corps du document mentionne explicitement « microentreprises » et le niveau de confidentialité de référence est NC 1 »). La taille calculée sur les chiffres est `taille_entreprise` : le JSON INPI ne porte que le nombre de salariés (`InpiDca.Json.cs:40`).
  « Je ne sais pas » : la déclaration nomme plusieurs catégories (…) : celle de la société se lit sur la pièce ×1.
- **Article L.232-25 cité** (`presence_articles_legaux`) — source : « 232-25 » dans le texte de la déclaration de confidentialité ; non lu avec le corps de la déclaration lisible en couche texte : non conforme sans motif ; texte partiel ou reconnaissance de texte : « je ne sais pas ». `presence_texte_legal` de RIG v2 (déclaration du compte de résultat) y mène.
- **Compte de résultat hors des pièces publiées** (`presence_donnees_chiffrees_compte_resultat`) — source : aux niveaux 1, 2 et 4, une page titrée « compte de résultat » avec au moins quatre postes chiffrés dans une pièce publiée (la déclaration ; aux niveaux 2 et 4, le bilan ou l'annexe que leur code INPI annonce sans compte de résultat : PJ_102, 104, 154, 233, 234) : non conforme, motif « retirer le compte de résultat » (règle de motif ajoutée en `motifs-2`).
- **Signataire de la déclaration (lecture IA)** (`verification_identite_signataire`) — source : question fermée de lecture (`QuestionsDca.cs`) : le nom du signataire de la déclaration de confidentialité, cité, que le code compare aux dirigeants inscrits. **Porte de lecture IA fermée** : non jugé tant que le service n'est pas choisi.
  « Je ne sais pas » : lecture par le code : aucun dirigeant inscrit (…) n'est nommé mot à mot là où signe la déclaration de confidentialité (…) : nom d'usage, initiale, signature san… ×3 ; lecture par le code : aucune ligne du signataire lue dans la déclaration de confidentialité (…) ; lecture IA non branchée ×2.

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

## Les contrôles de RIG v2 que le moteur V3 ne fait pas

En `dca-1.2.0`, **13 contrôles** de l'IA de RIG v2 n'avaient pas d'équivalent dans le moteur V3. Depuis, **décidés par le code** : 3 en `dca-1.3.0` (`verification_frais_dca`, `verification_greffe`, `verification_date_piece`), 4 en `dca-1.4.0` (`coherence_forme_juridique`, `coherence_type_entreprise`, `presence_articles_legaux`, `presence_donnees_chiffrees_compte_resultat`) ; **question fermée de lecture IA** (non jugée tant que la porte est fermée) : `verification_identite_signataire` (dca-1.4.0) ; **même contrôle qu'un ajouté** : `presence_texte_legal` → `presence_articles_legaux`. **6 restent absents** en `dca-2.0.0` (dont 2 relevé(s) seulement dans des réponses de dépôts pas encore traités, donc **non mesurable : aucun dépôt tranché** : `fichier_trop_volumineux`, `presence_grand_livre`) : **lecture IA requise** — 4 (`coherence_titre_intitule`, `coherence_type_document`, `presence_grand_livre`, `verification_rapport_complet`) ; **décision par le code non sûre** — 2 (`fichier_trop_volumineux`, `piece_multiple_fusionnee`). « Lecture IA requise » : il faut comprendre le contenu d'une page, ce que la porte de lecture IA (fermée, aucune pièce envoyée) fera par une question fermée. « Décision par le code non sûre » : le code pourrait le tenter, mais il bloquerait à tort ou ne trancherait presque jamais (la colonne dit pourquoi).

Ce que RIG v2 vérifie est lu dans ses propres réponses (`DMTDCA_JSON_IA` : `libelle`, `explication`, `valeurAttendue`, `valeurTrouvee`) : le code de son service IA n'est pas dans RigApplication (`IADca.cs` n'en garde que les noms). **Rendus** : chaque pièce où RIG v2 rend ce contrôle (un dépôt peut en compter plusieurs).

| Contrôle (libellé RIG v2) | id | Rendus par RIG v2 | Ce que RIG v2 vérifie (explication la plus fréquente) | Pourquoi le moteur V3 ne le fait pas |
|---|---|---|---|---|
| Cohérence titre / intitulé | `coherence_titre_intitule` | 282 sur 277 dépôts : CORRESPOND ×258, PAS DE CORRESPONDANCE ×22, PROCHE ×2 — dont 77 tranché(s) | Le titre observé est « Déclaration de confidentialité des comptes annuels PETITE ENTREPRISE ». La pièce jointe ne contient pas le bon document : elle contient une déclaration de confidentialité des comptes annuels, alors… (×9) | **lecture IA** : RIG v2 le rend sur CHAQUE pièce (son titre est-il celui de la pièce attendue pour son code PJ : déclaration PJ_146, rapport PJ_235…) ; une question fermée du moteur V3 porte sur UNE pièce d'une nature, pas sur toutes. La part sûre est déjà faite par le code : le classement compare le titre lu au nom annoncé (doute « nom contraire » → « je ne sais pas » des contrôles de présence). |
| Cohérence du contenu de la pièce | `coherence_type_document` | 375 sur 375 dépôts : CORRESPOND ×372, PAS DE CORRESPONDANCE ×3 — dont 123 tranché(s) | Document principal identifié: PV / décisions de l'associée unique contenant une décision d'affectation du résultat. Aucun document joint bloquant n'est détecté. Le contenu correspond bien à un PV ou une décision d'organe… (×4) | **lecture IA** : RIG v2 juge le CONTENU de la pièce (« PV d'AG ou décision d'organe compétent contenant l'affectation du résultat », « aucun document joint bloquant ») : il faut comprendre la page. Sur le procès-verbal, il redoublerait presence_affectation_resultat (classement) et presence_resolution_approuvee (question fermée), qui le font déjà. |
| Fichier trop volumineux | `fichier_trop_volumineux` | 1 sur 1 dépôts : PROCHE ×1 — **non mesurable : aucun dépôt tranché** | Le fichier original contient 84 pages. Pour limiter le coût et la stabilité OCR, seules les 80 premières pages ont été transmises à l'OCR. (×1) | **code non sûr** : RIG v2 signale (PROCHE) qu'un fichier de 84 pages n'a été lu que sur ses 8 premières, « pour limiter le coût et la stabilité OCR » : une limite de son service IA, pas une règle de contenu. Le moteur V3 lit les pages par lui-même (AnalyseDepots:Pieces:PagesMax) et marque « non lues » les pages au-delà de sa limite (LecturePdf.cs) ; il n'y a pas de verdict de RIG v2 à reprendre. Relevé sur un seul dépôt pas encore traité (aucun dépôt tranché), donc rien à mesurer. |
| Présence de plusieurs Pièces jointes fusionnées | `piece_multiple_fusionnee` | 8 sur 8 dépôts : PROCHE ×8 — dont 2 tranché(s) | Plusieurs fichiers PJ_236 ont été fusionnés avant analyse: PJ_236-366484901-pv_dassemblee_proposition_et_resolution_daffectation_du_resultat_votee.pdf, PJ_236-366485108-pv_dassemblee_proposition_et_resolution_daffectatio… (×7) | **code non sûr** : RIG v2 signale (PROCHE, attendu NON / trouvé OUI) qu'il a FUSIONNÉ avant analyse plusieurs fichiers d'un même code PJ (un PJ_236 en trois fichiers) : un artefact de son traitement ; le moteur V3 lit chaque fichier à part. Le sens du motif « séparer » (117 motifs : un PDF qui porte plusieurs pièces) n'est pas sûr par le code : un PJ_232 porte normalement bilan, compte de résultat et annexes, et une annexe cite l'affectation du résultat ou la confidentialité ; des natures différentes dans un fichier bloqueraient à tort. |
| Présence grand livre | `presence_grand_livre` | 2 sur 2 dépôts : PROCHE ×2 — **non mesurable : aucun dépôt tranché** | Les pages 9 et 10 contiennent des « Ecritures d'inventaires », avec comptes individualisés (par exemple 48600000, 40980000 et 40800000), dates, libellés et montants au débit ou au crédit. Ces écritures comptables détaill… (×1) | **lecture IA** : RIG v2 le rend sur la pièce PJ_233 (attendu NON) : il dit si la pièce contient un GRAND LIVRE (comptes individualisés, dates, libellés, montants au débit ou au crédit : « Ecritures d'inventaires » pages 9 et 10 du flux 89086), détail comptable qui n'a pas à figurer dans un dépôt de comptes. Il faut comprendre le contenu des pages ; le code ne reconnaît pas un grand livre d'un tableau d'annexe. Relevé dans les réponses de dépôts pas encore traités (flux 89086 et 89102, DMTDCA_DATE_TRAITEMENT_RIG vide) : aucun dépôt tranché, donc rien à mesurer. |
| Vérification du rapport complet | `verification_rapport_complet` | 21 sur 21 dépôts : CORRESPOND ×20, PAS DE CORRESPONDANCE ×1 — dont 5 tranché(s) | Les éléments obligatoires du rapport CAC sont présents : opinion, fondement de l'opinion, observation, vérifications spécifiques, identification du CAC, date et lieu du rapport. (×6) | **lecture IA** : RIG v2 vérifie que le rapport du commissaire a toutes ses parties (opinion, fondement de l'opinion, vérifications spécifiques, identification, date et lieu). Une question fermée « toutes les parties sont-elles là ? » ferait juger l'IA : une citation ne prouve pas cinq parties, contraire au modèle (le code juge, l'IA cite). Piste : le code sur les titres normalisés du rapport (NEP 700), à mesurer d'abord (5 jugements RIG v2 seulement, rapports souvent scannés). |

- `coherence_titre_intitule` — ce que RIG v2 a écrit (les formes les plus fréquentes, chiffres masqués pour les regrouper ; un exemple chacune) :
  - CORRESPOND ×5 (flux 88907, PJ_146) : « Intitulé lu: "DÉCLARATION DE CONFIDENTIALITÉ DES COMPTES ANNUELS - MICRO-ENTREPRISE". Le document correspond bien à une déclaration de confidentialité des comptes annuels attendue pour la PJ_146. » — attendu « Déclaration de confidentialité des comptes annuels », trouvé « DÉCLARATION DE CONFIDENTIALITÉ DES COMPTES ANNUELS - MICRO-ENTREPRISE »
  - CORRESPOND ×3 (flux 88846, PJ_149) : « Titre observé: "DÉCLARATION DE CONFIDENTIALITÉ DU COMPTE DE RÉSULTAT - PETITE ENTREPRISE". Le titre mentionne explicitement la confidentialité du compte de résultat attendue pour la PJ_149. » — attendu « Déclaration de confidentialité du compte de résultat », trouvé « DÉCLARATION DE CONFIDENTIALITÉ DU COMPTE DE RÉSULTAT - PETITE ENTREPRISE »
  - CORRESPOND ×3 (flux 88883, PJ_146) : « Intitulé lu: "DÉCLARATION DE CONFIDENTIALITÉ DES COMPTES ANNUELS - MICRO-ENTREPRISE". Cet intitulé correspond bien à une déclaration de confidentialité des comptes annuels attendue pour la PJ_146. » — attendu « Déclaration de confidentialité des comptes annuels », trouvé « DÉCLARATION DE CONFIDENTIALITÉ DES COMPTES ANNUELS - MICRO-ENTREPRISE »
  - CORRESPOND ×3 (flux 88918, PJ_146) : « Intitulé lu: "DÉCLARATION DE CONFIDENTIALITÉ DES COMPTES ANNUELS". Le document correspond explicitement à la déclaration attendue pour la PJ_146. » — attendu « Déclaration de confidentialité des comptes annuels », trouvé « DÉCLARATION DE CONFIDENTIALITÉ DES COMPTES ANNUELS »
- `coherence_type_document` — ce que RIG v2 a écrit (les formes les plus fréquentes, chiffres masqués pour les regrouper ; un exemple chacune) :
  - CORRESPOND ×3 (flux 88931, PJ_236) : « Document principal identifié: PV d'Assemblée Générale Ordinaire Annuelle contenant une résolution d'affectation du résultat. Aucun document joint bloquant n'est détecté ; la pièce correspond bien à un PV d'AG avec affectation du résultat. » — attendu « PV d'AG ou décision d'organe compétent contenant l'affectation du résultat », trouvé « PV d'Assemblée Générale Ordinaire Annuelle avec résolution d'affectation du résultat »
  - CORRESPOND ×2 (flux 88831, PJ_236) : « Document principal identifié: PV / décisions de l'associée unique contenant une décision d'affectation du résultat. Aucun document joint bloquant n'est détecté. Le contenu correspond bien à un PV ou une décision d'organe compétent portant sur l'affectation du résultat. » — attendu « PV d'AG ou décision d'organe compétent contenant l'affectation du résultat », trouvé « Décisions de l'associée unique / décision d'affectation du résultat »
  - CORRESPOND ×2 (flux 88850, PJ_236) : « Document principal identifié: PV d'Assemblée Générale Ordinaire Annuelle contenant une proposition et une résolution d'affectation du résultat. Aucun document joint bloquant n'est détecté. Le contenu correspond bien à un PV d'AG avec affectation du résultat. » — attendu « PV d'AG ou décision d'organe compétent contenant l'affectation du résultat », trouvé « PV d'Assemblée Générale Ordinaire Annuelle avec résolution d'affectation du résultat »
  - CORRESPOND ×2 (flux 88883, PJ_236) : « Le document principal est un PV / procès-verbal d'assemblée générale ordinaire annuelle contenant une résolution d'affectation du résultat. Aucun document joint bloquant n'est identifié ; la pièce est cohérente avec un PV d'AG contenant l'affectation du résultat. » — attendu « PV d'AG ou décision d'organe compétent contenant l'affectation du résultat », trouvé « PV d'Assemblée Générale Ordinaire Annuelle avec résolution d'affectation du résultat »
- `fichier_trop_volumineux` — ce que RIG v2 a écrit (les formes les plus fréquentes, chiffres masqués pour les regrouper ; un exemple chacune) :
  - PROCHE ×1 (flux 88830, PJ_232) : « Le fichier original contient 84 pages. Pour limiter le coût et la stabilité OCR, seules les 80 premières pages ont été transmises à l'OCR. » — attendu « NON », trouvé « OUI »
- `piece_multiple_fusionnee` — ce que RIG v2 a écrit (les formes les plus fréquentes, chiffres masqués pour les regrouper ; un exemple chacune) :
  - PROCHE ×7 (flux 88812, PJ_236) : « Plusieurs fichiers PJ_236 ont été fusionnés avant analyse: PJ_236-366484901-pv_dassemblee_proposition_et_resolution_daffectation_du_resultat_votee.pdf, PJ_236-366485108-pv_dassemblee_proposition_et_resolution_daffectation_du_resultat_votee.pdf. Mapping pages du PDF fusionné: PJ_236-366484901-pv_dass… » — attendu « NON », trouvé « OUI »
  - PROCHE ×1 (flux 89216, PJ_233) : « Plusieurs fichiers PJ_233 ont été fusionnés avant analyse: PJ_233-419620294-bilan_et_annexes.pdf, PJ_233-419620295-bilan_et_annexes.pdf, PJ_233-419620297-bilan_et_annexes.pdf. Mapping pages du PDF fusionné: PJ_233-419620294-bilan_et_annexes.pdf: pages 1-3; PJ_233-419620295-bilan_et_annexes.pdf: page… » — attendu « NON », trouvé « OUI »
- `presence_grand_livre` — ce que RIG v2 a écrit (les formes les plus fréquentes, chiffres masqués pour les regrouper ; un exemple chacune) :
  - PROCHE ×1 (flux 89086, PJ_233) : « Les pages 9 et 10 contiennent des « Ecritures d'inventaires », avec comptes individualisés (par exemple 48600000, 40980000 et 40800000), dates, libellés et montants au débit ou au crédit. Ces écritures comptables détaillées par compte et mouvement sont présentes dans la pièce. » — attendu « NON », trouvé « OUI »
  - PROCHE ×1 (flux 89102, PJ_233) : « La page 15 contient des écritures d'inventaire détaillées par compte et par mouvement, notamment les comptes 48600000, 42860000, 43860000 et 44810000, avec dates, libellés et montants au débit/crédit. Ces écritures détaillées constituent du contenu de grand livre réellement présent. » — attendu « NON », trouvé « OUI »
- `verification_rapport_complet` — ce que RIG v2 a écrit (les formes les plus fréquentes, chiffres masqués pour les regrouper ; un exemple chacune) :
  - CORRESPOND ×6 (flux 88830, PJ_235) : « Les éléments obligatoires du rapport CAC sont présents : opinion, fondement de l'opinion, observation, vérifications spécifiques, identification du CAC, date et lieu du rapport. » — attendu « Rapport complet », trouvé « OUI »
  - CORRESPOND ×3 (flux 88940, PJ_235) : « Les éléments obligatoires du rapport CAC sont présents : opinion, fondement de l'opinion, observations, vérifications spécifiques, identification du CAC, date et lieu du rapport. » — attendu « Rapport complet », trouvé « OUI »
  - CORRESPOND ×1 (flux 88810, PJ_235) : « Le rapport contient les sections obligatoires suivantes : Opinion du CAC (page 2, section 1), Fondement de l'opinion (page 2, section 2), Observations (mention d'une observation sur changement de règlement comptable), Justification des appréciations (page 2-3, section 3), Vérifications spécifiques (… » — attendu « Rapport complet », trouvé « OUI »
  - CORRESPOND ×1 (flux 88906, PJ_235) : « Les sections obligatoires du rapport CAC sont présentes: opinion, fondement de l'opinion, observation, vérifications spécifiques, identification du CAC, date et lieu du rapport. Les comptes annexés transmis comprennent aussi bilan actif, bilan passif, compte de résultat et annexes/comptes complément… » — attendu « Rapport complet », trouvé « OUI »

## Avant / après : `dca-1.9.0`, `dca-2.0.0` et l'IA de RIG v2

`dca-1.9.0` : mesure du 2026-12-19 05:13 sur 167 dépôts (SQL-DEV\DEV / RIG_DEV (lecture seule, tables dbo.*)). `dca-2.0.0` : cette mesure, sur tous ses dépôts (167) et sur les 127 dépôts que l'IA de RIG v2 a aussi analysés, où elle se compare à RIG v2. Chaque case : accord (jugements) · **B** bloqués à tort · **P** laissés passer à tort ; « — » : pas jugé. La dernière colonne dit, pour chaque contrôle où le moteur V3 reste sous RIG v2 sur les dépôts communs, pourquoi : **lecture IA fermée** (la porte de lecture des pièces par une IA attend le choix du service par l'utilisateur, et le code n'a rien tenté), **lecture par le code** (le code a lu la pièce sans conclure : un vrai « je ne sais pas »), **pièce** (introuvable, illisible ou classée sans certitude) ou **règle**. La ligne « Tous les contrôles » additionne, dans chaque colonne, les contrôles que CETTE analyse juge : d'une version du moteur à l'autre elle se compare, mais pas entre le moteur V3 et RIG v2, qui ne jugent pas les mêmes contrôles — leur comparaison est dans « En tout — sur les mêmes jugements ».

| Contrôle | `dca-1.9.0` | `dca-2.0.0` — tous | `dca-2.0.0` — communs | IA de RIG v2 — communs | Pourquoi le moteur V3 reste sous RIG v2 |
|---|---:|---:|---:|---:|---|
| **Tous les contrôles** (chacune les siens) | 79,6 % (3 960) (et 1 314 sans objet, hors jugements) · B 4 · P 0 | 79,2 % (3 961) (et 1 313 sans objet, hors jugements) · B 4 · P 0 | 78 % (3 696) (et 1 103 sans objet, hors jugements) · B 2 · P 0 | 97,5 % (3 104) · B 43 · P 0 | |
| SIREN `verification_siren` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 99,2 % (122) · B 1 · P 0 |  |
| Dénomination `verification_denomination` | 99,3 % (150) · B 0 · P 0 | 99,3 % (150) · B 0 · P 0 | 99,2 % (123) · B 0 · P 0 | — |  |
| Forme juridique imprimée et registre `coherence_forme_juridique` | 80 % (65) (et 58 sans objet, hors jugements) · B 0 · P 0 | 72,7 % (66) (et 57 sans objet, hors jugements) · B 0 · P 0 | 72,7 % (66) (et 57 sans objet, hors jugements) · B 0 · P 0 | 100 % (57) · B 0 · P 0 | **pièce** — 17 sur 18 écart(s) : pièce illisible (…) : la forme juridique y est peut-être imprimée (autres causes : 1) |
| Date de clôture `verification_date_cloture` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 98,4 % (122) · B 2 · P 0 |  |
| Clôture à la date statutaire `cloture_statutaire` | 100 % (133) (et 17 sans objet, hors jugements) · B 0 · P 0 | 100 % (133) (et 17 sans objet, hors jugements) · B 0 · P 0 | 100 % (109) (et 14 sans objet, hors jugements) · B 0 · P 0 | — |  |
| Date de fin de la société `verification_date_fin_societe` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 |  |
| Greffe compétent `verification_greffe` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (118) · B 0 · P 0 |  |
| Frais de relance et d'injonction à régler `verification_frais_dca` | 94,3 % (158) · B 4 · P 0 | 94,3 % (158) · B 4 · P 0 | 97,6 % (125) · B 2 · P 0 | 77,2 % (123) · B 28 · P 0 |  |
| Continuité des exercices `verification_continuite_exercices` | 98,5 % (134) (et 16 sans objet, hors jugements) · B 0 · P 0 | 98,5 % (134) (et 16 sans objet, hors jugements) · B 0 · P 0 | 98,2 % (109) (et 14 sans objet, hors jugements) · B 0 · P 0 | 81,1 % (122) · B 4 · P 0 |  |
| Exercice déjà déposé `verification_exercice_deja_depose` | 100 % (150) · B 0 · P 0 | 100 % (150) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 |  |
| Niveau de confidentialité (flux / INPI) `coherence_niveau_confidentialite` | 96,7 % (123) · B 0 · P 0 | 96,7 % (123) · B 0 · P 0 | 96,7 % (123) · B 0 · P 0 | 100 % (34) · B 0 · P 0 | **règle** — 4 sur 4 écart(s) : le niveau concorde avec les cases du mode expert ; la ligne du flux porte ce que RIG v# recopie de compteBilan… |
| Holding et confidentialité `coherence_holding` | 94,4 % (90) (et 60 sans objet, hors jugements) · B 0 · P 0 | 94,4 % (90) (et 60 sans objet, hors jugements) · B 0 · P 0 | 94,4 % (72) (et 51 sans objet, hors jugements) · B 0 · P 0 | 99,2 % (122) · B 1 · P 0 | **règle** — 4 sur 4 écart(s) : l'activité mentionne des participations ou des valeurs mobilières : holding à vérifier (…) |
| Catégorie d'entreprise nommée par la déclaration `coherence_type_entreprise` | 100 % (72) (et 60 sans objet, hors jugements) · B 0 · P 0 | 100 % (72) (et 60 sans objet, hors jugements) · B 0 · P 0 | 100 % (72) (et 51 sans objet, hors jugements) · B 0 · P 0 | 100 % (72) · B 0 · P 0 |  |
| Article L.232-25 cité par la déclaration `presence_articles_legaux` | 100 % (72) (et 60 sans objet, hors jugements) · B 0 · P 0 | 100 % (72) (et 60 sans objet, hors jugements) · B 0 · P 0 | 100 % (72) (et 51 sans objet, hors jugements) · B 0 · P 0 | 100 % (72) · B 0 · P 0 |  |
| Compte de résultat hors des pièces publiées `presence_donnees_chiffrees_compte_resultat` | 100 % (72) (et 60 sans objet, hors jugements) · B 0 · P 0 | 100 % (72) (et 60 sans objet, hors jugements) · B 0 · P 0 | 100 % (72) (et 51 sans objet, hors jugements) · B 0 · P 0 | 100 % (1) · B 0 · P 0 |  |
| Fichiers déclarés par le flux `fichiers_declares` | 100 % (123) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | 100 % (123) · B 0 · P 0 | — |  |
| Pièces lisibles `bilan_lisible` | 83,7 % (123) · B 0 · P 0 | 83,7 % (123) · B 0 · P 0 | 83,7 % (123) · B 0 · P 0 | 99,2 % (122) · B 1 · P 0 | **pièce** — 20 sur 20 écart(s) : pièce illisible (…) |
| Présence du bilan actif `presence_bilan_actif` | 91,1 % (123) · B 0 · P 0 | 87 % (123) · B 0 · P 0 | 87 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **pièce** — 16 sur 16 écart(s) : le bilan actif : classement incertain, pièce « … » (…) |
| Présence du bilan passif `presence_bilan_passif` | 99,2 % (123) · B 0 · P 0 | 99,2 % (123) · B 0 · P 0 | 99,2 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **pièce** — 1 sur 1 écart(s) : le bilan passif : classement incertain, pièce « … » (…) |
| Présence du compte de résultat `presence_compte_de_resultat` | 98,4 % (123) · B 0 · P 0 | 98,4 % (123) · B 0 · P 0 | 98,4 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **pièce** — 2 sur 2 écart(s) : le compte de résultat : classement incertain, pièce « … » (…) |
| Présence des annexes `presence_annexes` | 96,5 % (57) (et 80 sans objet, hors jugements) · B 0 · P 0 | 96,5 % (57) (et 80 sans objet, hors jugements) · B 0 · P 0 | 96,5 % (57) (et 66 sans objet, hors jugements) · B 0 · P 0 | 87,7 % (122) · B 6 · P 0 |  |
| Présence de la déclaration de confidentialité `presence_declaration_confidentialite` | 100 % (72) (et 51 sans objet, hors jugements) · B 0 · P 0 | 100 % (72) (et 51 sans objet, hors jugements) · B 0 · P 0 | 100 % (72) (et 51 sans objet, hors jugements) · B 0 · P 0 | 100 % (122) · B 0 · P 0 |  |
| Présence du bilan simplifié `presence_bilan_simplifie` | — (150 sans objet, rien lu) · B 0 · P 0 | — (150 sans objet, rien lu) · B 0 · P 0 | — (123 sans objet, rien lu) · B 0 · P 0 | — |  |
| Présence du rapport du commissaire aux comptes `presence_rapport_cac` | — (150 sans objet, rien lu) · B 0 · P 0 | — (150 sans objet, rien lu) · B 0 · P 0 | — (123 sans objet, rien lu) · B 0 · P 0 | 100 % (88) · B 0 · P 0 |  |
| Présence de l'affectation du résultat `presence_affectation_resultat` | 92,7 % (123) · B 0 · P 0 | 92,7 % (123) · B 0 · P 0 | 92,7 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **pièce** — 8 sur 9 écart(s) : la proposition et la résolution d'affectation du résultat : classement incertain, pièce « … » (…) (autres causes : 1) |
| Date de clôture imprimée sur les comptes `verification_date_piece` | 95,1 % (123) · B 0 · P 0 | 90,2 % (123) · B 0 · P 0 | 90,2 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **pièce** — 9 sur 12 écart(s) : sur la page # de « … », du texte est recouvert par une annotation (…) : ce qui est lu n'est peut-être pas ce q… (autres causes : 3) |
| Taille de l'entreprise et confidentialité demandée `taille_entreprise` | 2,8 % (72) (et 60 sans objet, hors jugements) · B 0 · P 0 | 2,8 % (72) (et 60 sans objet, hors jugements) · B 0 · P 0 | 2,8 % (72) (et 51 sans objet, hors jugements) · B 0 · P 0 | 100 % (72) · B 0 · P 0 | **lecture par le code** — 70 sur 70 écart(s) : lecture par le code : taille pour « … » (…) : total du bilan : aucune ligne chiffrée lue (…) ; chiffre d'affai… |
| Capital social du bilan et du registre `capital_social_bilan_vs_kbis` | 35,7 % (126) · B 0 · P 0 | 35,7 % (126) · B 0 · P 0 | 36,6 % (123) · B 0 · P 0 | 100 % (34) · B 0 · P 0 | **lecture par le code** — 77 sur 78 écart(s) : lecture par le code : aucune ligne « … » chiffrée lue au passif du bilan (…) : le capital inscrit (…) n'est pa… (autres causes : 1) |
| Résultat du bilan et de l'affectation `valeur_bilan_vs_pvag` | 8,9 % (123) · B 0 · P 0 | 8,9 % (123) · B 0 · P 0 | 8,9 % (123) · B 0 · P 0 | 98,3 % (120) · B 0 · P 0 | **lecture par le code** — 112 sur 112 écart(s) : lecture par le code : procès-verbal : # #,# € ; aucune ligne « … » ni « … » chiffrée lue sur le bilan ni le co… |
| Signature du procès-verbal d'approbation `presence_signature` | 2,4 % (123) · B 0 · P 0 | 2,4 % (123) · B 0 · P 0 | 2,4 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **pièce** — 120 sur 120 écart(s) : signature non détectée : « … », page # (…) : aucune signature au-dessus du seuil de # % (…) ; « … », page # (…… |
| Date et lieu du procès-verbal `verification_date_lieu_signature` | 6,5 % (123) · B 0 · P 0 | 6,5 % (123) · B 0 · P 0 | 6,5 % (123) · B 0 · P 0 | — |  |
| Signataire inscrit au registre `verification_signataire_kbis` | 53,7 % (123) · B 0 · P 0 | 53,7 % (123) · B 0 · P 0 | 53,7 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **lecture par le code** — 57 sur 57 écart(s) : lecture par le code : aucun dirigeant inscrit (…) n'est nommé mot à mot là où signe le procès-verbal (…) : nom… |
| Qualité du signataire `verification_qualite_signataire` | 43,9 % (123) · B 0 · P 0 | 43,9 % (123) · B 0 · P 0 | 43,9 % (123) · B 0 · P 0 | 90,5 % (21) · B 0 · P 0 | **lecture par le code** — 69 sur 69 écart(s) : lecture par le code : aucun dirigeant inscrit n'est nommé mot à mot dans le bloc de signature du procès-verbal… |
| Résolution d'affectation du résultat votée `presence_resolution_approuvee` | 87,8 % (123) · B 0 · P 0 | 87,8 % (123) · B 0 · P 0 | 87,8 % (123) · B 0 · P 0 | 100 % (122) · B 0 · P 0 | **lecture par le code** — 15 sur 15 écart(s) : lecture par le code : la phrase d'affectation est lue, mais ni un vote (…), ni une décision de l'associé uniqu… |
| Décision de l'associé unique `mention_associe_unique` | 91,5 % (71) (et 72 sans objet, hors jugements) · B 0 · P 0 | 91,5 % (71) (et 72 sans objet, hors jugements) · B 0 · P 0 | 91,5 % (71) (et 52 sans objet, hors jugements) · B 0 · P 0 | — |  |
| Signature de la déclaration de confidentialité `signature_declaration_confidentialite` | 1,4 % (72) (et 60 sans objet, hors jugements) · B 0 · P 0 | 1,4 % (72) (et 60 sans objet, hors jugements) · B 0 · P 0 | 1,4 % (72) (et 51 sans objet, hors jugements) · B 0 · P 0 | — |  |
| Signataire de la déclaration de confidentialité `verification_identite_signataire` | 93,1 % (72) (et 60 sans objet, hors jugements) · B 0 · P 0 | 93,1 % (72) (et 60 sans objet, hors jugements) · B 0 · P 0 | 93,1 % (72) (et 51 sans objet, hors jugements) · B 0 · P 0 | 100 % (3) · B 0 · P 0 | **lecture par le code** — 5 sur 5 écart(s) : lecture par le code : aucun dirigeant inscrit (…) n'est nommé mot à mot là où signe la déclaration de confiden… |
| Rapport du commissaire aux comptes sur les comptes annuels `verification_type_rapport` | — (150 sans objet, rien lu) · B 0 · P 0 | — (150 sans objet, rien lu) · B 0 · P 0 | — (123 sans objet, rien lu) · B 0 · P 0 | 100 % (5) · B 0 · P 0 |  |
| Signature du commissaire aux comptes `presence_signature_cac` | — (150 sans objet, rien lu) · B 0 · P 0 | — (150 sans objet, rien lu) · B 0 · P 0 | — (123 sans objet, rien lu) · B 0 · P 0 | 100 % (5) · B 0 · P 0 |  |
| Cohérence titre / intitulé (RIG v2) `coherence_titre_intitule` | — | — | — | 100 % (77) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Cohérence du contenu de la pièce (RIG v2) `coherence_type_document` | — | — | — | 100 % (121) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Pièces jointes fusionnées (RIG v2) `piece_multiple_fusionnee` | — | — | — | — (2 je ne sais pas, rien lu) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |
| Vérification du rapport complet (RIG v2) `verification_rapport_complet` | — | — | — | 100 % (5) · B 0 · P 0 | **règle** — contrôle de RIG v2 sans équivalent dans le moteur V3 |

## Par contrôle — IA de RIG v2 contre moteur V3, sur les dépôts communs

Chaque case : accord = accords / jugements (conforme, non conforme, je ne sais pas — « sans objet » n'est pas un jugement : il s'affiche à côté) ; **P** = laissés passer à tort ; **B** = bloqués à tort ; **?** = je ne sais pas ; **NJ** = non jugés.

| Contrôle | id | Vérité connue (v2 / V3) | RIG v2 : accord | P | B | ? | NJ | V3 : accord | P | B | ? | NJ |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| SIREN | `verification_siren` | 123 / 123 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Dénomination | `verification_denomination` | 123 / 123 | — | — | — | — | 123 | 122/123 = 99,2 % | 0 | 0 | 1 | 0 |
| Forme juridique imprimée et registre | `coherence_forme_juridique` | 123 / 123 | 57/57 = 100 % | 0 | 0 | 0 | 66 | 48/66 = 72,7 % (et 57 sans objet, hors jugements) | 0 | 0 | 18 | 0 |
| Date de clôture | `verification_date_cloture` | 123 / 123 | 120/122 = 98,4 % | 0 | 2 | 0 | 1 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Clôture à la date statutaire | `cloture_statutaire` | 123 / 123 | — | — | — | — | 123 | 109/109 = 100 % (et 14 sans objet, hors jugements) | 0 | 0 | 0 | 0 |
| Date de fin de la société | `verification_date_fin_societe` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Greffe compétent | `verification_greffe` | 123 / 123 | 118/118 = 100 % | 0 | 0 | 0 | 5 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Frais de relance et d'injonction à régler | `verification_frais_dca` | 125 / 125 | 95/123 = 77,2 % | 0 | 28 | 0 | 2 | 122/125 = 97,6 % | 0 | 2 | 1 | 0 |
| Continuité des exercices | `verification_continuite_exercices` | 123 / 123 | 99/122 = 81,1 % | 0 | 4 | 19 | 1 | 107/109 = 98,2 % (et 14 sans objet, hors jugements) | 0 | 0 | 2 | 0 |
| Exercice déjà déposé | `verification_exercice_deja_depose` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Niveau de confidentialité (flux / INPI) | `coherence_niveau_confidentialite` | 123 / 123 | 34/34 = 100 % | 0 | 0 | 0 | 89 | 119/123 = 96,7 % | 0 | 0 | 4 | 0 |
| Holding et confidentialité | `coherence_holding` | 123 / 123 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 68/72 = 94,4 % (et 51 sans objet, hors jugements) | 0 | 0 | 4 | 0 |
| Catégorie d'entreprise nommée par la déclaration | `coherence_type_entreprise` | 123 / 123 | 72/72 = 100 % | 0 | 0 | 0 | 51 | 72/72 = 100 % (et 51 sans objet, hors jugements) | 0 | 0 | 0 | 0 |
| Article L.232-25 cité par la déclaration | `presence_articles_legaux` | 123 / 123 | 72/72 = 100 % | 0 | 0 | 0 | 51 | 72/72 = 100 % (et 51 sans objet, hors jugements) | 0 | 0 | 0 | 0 |
| Compte de résultat hors des pièces publiées | `presence_donnees_chiffrees_compte_resultat` | 123 / 123 | 1/1 = 100 % | 0 | 0 | 0 | 122 | 72/72 = 100 % (et 51 sans objet, hors jugements) | 0 | 0 | 0 | 0 |
| Fichiers déclarés par le flux | `fichiers_declares` | 123 / 123 | — | — | — | — | 123 | 123/123 = 100 % | 0 | 0 | 0 | 0 |
| Pièces lisibles | `bilan_lisible` | 123 / 123 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 103/123 = 83,7 % | 0 | 0 | 20 | 0 |
| Présence du bilan actif | `presence_bilan_actif` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 107/123 = 87 % | 0 | 0 | 16 | 0 |
| Présence du bilan passif | `presence_bilan_passif` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 122/123 = 99,2 % | 0 | 0 | 1 | 0 |
| Présence du compte de résultat | `presence_compte_de_resultat` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 121/123 = 98,4 % | 0 | 0 | 2 | 0 |
| Présence des annexes | `presence_annexes` | 123 / 123 | 107/122 = 87,7 % | 0 | 6 | 9 | 1 | 55/57 = 96,5 % (et 66 sans objet, hors jugements) | 0 | 0 | 2 | 0 |
| Présence de la déclaration de confidentialité | `presence_declaration_confidentialite` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 72/72 = 100 % (et 51 sans objet, hors jugements) | 0 | 0 | 0 | 0 |
| Présence du bilan simplifié | `presence_bilan_simplifie` | 123 / 123 | — | — | — | — | 123 | — (123 sans objet, rien lu) | — | — | — | 0 |
| Présence du rapport du commissaire aux comptes | `presence_rapport_cac` | 123 / 123 | 88/88 = 100 % | 0 | 0 | 0 | 35 | — (123 sans objet, rien lu) | — | — | — | 0 |
| Présence de l'affectation du résultat | `presence_affectation_resultat` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 114/123 = 92,7 % | 0 | 0 | 9 | 0 |
| Date de clôture imprimée sur les comptes | `verification_date_piece` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 111/123 = 90,2 % | 0 | 0 | 12 | 0 |
| Taille de l'entreprise et confidentialité demandée | `taille_entreprise` | 123 / 123 | 72/72 = 100 % | 0 | 0 | 0 | 51 | 2/72 = 2,8 % (et 51 sans objet, hors jugements) | 0 | 0 | 70 | 0 |
| Capital social du bilan et du registre | `capital_social_bilan_vs_kbis` | 123 / 123 | 34/34 = 100 % | 0 | 0 | 0 | 89 | 45/123 = 36,6 % | 0 | 0 | 78 | 0 |
| Résultat du bilan et de l'affectation | `valeur_bilan_vs_pvag` | 123 / 123 | 118/120 = 98,3 % | 0 | 0 | 2 | 3 | 11/123 = 8,9 % | 0 | 0 | 112 | 0 |
| Signature du procès-verbal d'approbation | `presence_signature` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 3/123 = 2,4 % | 0 | 0 | 120 | 0 |
| Date et lieu du procès-verbal | `verification_date_lieu_signature` | 123 / 123 | — | — | — | — | 123 | 8/123 = 6,5 % | 0 | 0 | 115 | 0 |
| Signataire inscrit au registre | `verification_signataire_kbis` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 66/123 = 53,7 % | 0 | 0 | 57 | 0 |
| Qualité du signataire | `verification_qualite_signataire` | 123 / 123 | 19/21 = 90,5 % | 0 | 0 | 2 | 102 | 54/123 = 43,9 % | 0 | 0 | 69 | 0 |
| Résolution d'affectation du résultat votée | `presence_resolution_approuvee` | 123 / 123 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 108/123 = 87,8 % | 0 | 0 | 15 | 0 |
| Décision de l'associé unique | `mention_associe_unique` | 123 / 123 | — | — | — | — | 123 | 65/71 = 91,5 % (et 52 sans objet, hors jugements) | 0 | 0 | 6 | 0 |
| Signature de la déclaration de confidentialité | `signature_declaration_confidentialite` | 123 / 123 | — | — | — | — | 123 | 1/72 = 1,4 % (et 51 sans objet, hors jugements) | 0 | 0 | 71 | 0 |
| Signataire de la déclaration de confidentialité | `verification_identite_signataire` | 123 / 123 | 3/3 = 100 % | 0 | 0 | 0 | 120 | 67/72 = 93,1 % (et 51 sans objet, hors jugements) | 0 | 0 | 5 | 0 |
| Rapport du commissaire aux comptes sur les comptes annuels | `verification_type_rapport` | 123 / 123 | 5/5 = 100 % | 0 | 0 | 0 | 118 | — (123 sans objet, rien lu) | — | — | — | 0 |
| Signature du commissaire aux comptes | `presence_signature_cac` | 123 / 123 | 5/5 = 100 % | 0 | 0 | 0 | 118 | — (123 sans objet, rien lu) | — | — | — | 0 |
| Cohérence titre / intitulé (RIG v2) | `coherence_titre_intitule` | 123 / 123 | 77/77 = 100 % | 0 | 0 | 0 | 46 | — | — | — | — | 123 |
| Cohérence du contenu de la pièce (RIG v2) | `coherence_type_document` | 123 / 123 | 121/121 = 100 % | 0 | 0 | 0 | 2 | — | — | — | — | 123 |
| Pièces jointes fusionnées (RIG v2) | `piece_multiple_fusionnee` | 123 / 123 | — (2 je ne sais pas, rien lu) | 0 | 0 | 2 | 121 | — | — | — | — | 123 |
| Vérification du rapport complet (RIG v2) | `verification_rapport_complet` | 123 / 123 | 5/5 = 100 % | 0 | 0 | 0 | 118 | — | — | — | — | 123 |

## Par contrôle — tous les dépôts de chaque analyse

Chaque case : accord = accords / jugements (conforme, non conforme, je ne sais pas — « sans objet » n'est pas un jugement : il s'affiche à côté) ; **P** = laissés passer à tort ; **B** = bloqués à tort ; **?** = je ne sais pas ; **NJ** = non jugés.

| Contrôle | id | Vérité connue (v2 / V3) | RIG v2 : accord | P | B | ? | NJ | V3 : accord | P | B | ? | NJ |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| SIREN | `verification_siren` | 123 / 150 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Dénomination | `verification_denomination` | 123 / 150 | — | — | — | — | 123 | 149/150 = 99,3 % | 0 | 0 | 1 | 0 |
| Forme juridique imprimée et registre | `coherence_forme_juridique` | 123 / 150 | 57/57 = 100 % | 0 | 0 | 0 | 66 | 48/66 = 72,7 % (et 57 sans objet, hors jugements) | 0 | 0 | 18 | 27 |
| Date de clôture | `verification_date_cloture` | 123 / 150 | 120/122 = 98,4 % | 0 | 2 | 0 | 1 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Clôture à la date statutaire | `cloture_statutaire` | 123 / 150 | — | — | — | — | 123 | 133/133 = 100 % (et 17 sans objet, hors jugements) | 0 | 0 | 0 | 0 |
| Date de fin de la société | `verification_date_fin_societe` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Greffe compétent | `verification_greffe` | 123 / 150 | 118/118 = 100 % | 0 | 0 | 0 | 5 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Frais de relance et d'injonction à régler | `verification_frais_dca` | 125 / 158 | 95/123 = 77,2 % | 0 | 28 | 0 | 2 | 149/158 = 94,3 % | 0 | 4 | 5 | 0 |
| Continuité des exercices | `verification_continuite_exercices` | 123 / 150 | 99/122 = 81,1 % | 0 | 4 | 19 | 1 | 132/134 = 98,5 % (et 16 sans objet, hors jugements) | 0 | 0 | 2 | 0 |
| Exercice déjà déposé | `verification_exercice_deja_depose` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 150/150 = 100 % | 0 | 0 | 0 | 0 |
| Niveau de confidentialité (flux / INPI) | `coherence_niveau_confidentialite` | 123 / 150 | 34/34 = 100 % | 0 | 0 | 0 | 89 | 119/123 = 96,7 % | 0 | 0 | 4 | 27 |
| Holding et confidentialité | `coherence_holding` | 123 / 150 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 85/90 = 94,4 % (et 60 sans objet, hors jugements) | 0 | 0 | 5 | 0 |
| Catégorie d'entreprise nommée par la déclaration | `coherence_type_entreprise` | 123 / 150 | 72/72 = 100 % | 0 | 0 | 0 | 51 | 72/72 = 100 % (et 60 sans objet, hors jugements) | 0 | 0 | 0 | 18 |
| Article L.232-25 cité par la déclaration | `presence_articles_legaux` | 123 / 150 | 72/72 = 100 % | 0 | 0 | 0 | 51 | 72/72 = 100 % (et 60 sans objet, hors jugements) | 0 | 0 | 0 | 18 |
| Compte de résultat hors des pièces publiées | `presence_donnees_chiffrees_compte_resultat` | 123 / 150 | 1/1 = 100 % | 0 | 0 | 0 | 122 | 72/72 = 100 % (et 60 sans objet, hors jugements) | 0 | 0 | 0 | 18 |
| Fichiers déclarés par le flux | `fichiers_declares` | 123 / 150 | — | — | — | — | 123 | 123/123 = 100 % | 0 | 0 | 0 | 27 |
| Pièces lisibles | `bilan_lisible` | 123 / 150 | 121/122 = 99,2 % | 0 | 1 | 0 | 1 | 103/123 = 83,7 % | 0 | 0 | 20 | 27 |
| Présence du bilan actif | `presence_bilan_actif` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 107/123 = 87 % | 0 | 0 | 16 | 27 |
| Présence du bilan passif | `presence_bilan_passif` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 122/123 = 99,2 % | 0 | 0 | 1 | 27 |
| Présence du compte de résultat | `presence_compte_de_resultat` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 121/123 = 98,4 % | 0 | 0 | 2 | 27 |
| Présence des annexes | `presence_annexes` | 123 / 150 | 107/122 = 87,7 % | 0 | 6 | 9 | 1 | 55/57 = 96,5 % (et 80 sans objet, hors jugements) | 0 | 0 | 2 | 13 |
| Présence de la déclaration de confidentialité | `presence_declaration_confidentialite` | 123 / 151 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 72/72 = 100 % (et 51 sans objet, hors jugements) | 0 | 0 | 0 | 28 |
| Présence du bilan simplifié | `presence_bilan_simplifie` | 123 / 150 | — | — | — | — | 123 | — (150 sans objet, rien lu) | — | — | — | 0 |
| Présence du rapport du commissaire aux comptes | `presence_rapport_cac` | 123 / 150 | 88/88 = 100 % | 0 | 0 | 0 | 35 | — (150 sans objet, rien lu) | — | — | — | 0 |
| Présence de l'affectation du résultat | `presence_affectation_resultat` | 123 / 151 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 114/123 = 92,7 % | 0 | 0 | 9 | 28 |
| Date de clôture imprimée sur les comptes | `verification_date_piece` | 123 / 151 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 111/123 = 90,2 % | 0 | 0 | 12 | 28 |
| Taille de l'entreprise et confidentialité demandée | `taille_entreprise` | 123 / 150 | 72/72 = 100 % | 0 | 0 | 0 | 51 | 2/72 = 2,8 % (et 60 sans objet, hors jugements) | 0 | 0 | 70 | 18 |
| Capital social du bilan et du registre | `capital_social_bilan_vs_kbis` | 123 / 150 | 34/34 = 100 % | 0 | 0 | 0 | 89 | 45/126 = 35,7 % | 0 | 0 | 81 | 24 |
| Résultat du bilan et de l'affectation | `valeur_bilan_vs_pvag` | 123 / 150 | 118/120 = 98,3 % | 0 | 0 | 2 | 3 | 11/123 = 8,9 % | 0 | 0 | 112 | 27 |
| Signature du procès-verbal d'approbation | `presence_signature` | 123 / 152 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 3/123 = 2,4 % | 0 | 0 | 120 | 29 |
| Date et lieu du procès-verbal | `verification_date_lieu_signature` | 123 / 150 | — | — | — | — | 123 | 8/123 = 6,5 % | 0 | 0 | 115 | 27 |
| Signataire inscrit au registre | `verification_signataire_kbis` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 66/123 = 53,7 % | 0 | 0 | 57 | 27 |
| Qualité du signataire | `verification_qualite_signataire` | 123 / 150 | 19/21 = 90,5 % | 0 | 0 | 2 | 102 | 54/123 = 43,9 % | 0 | 0 | 69 | 27 |
| Résolution d'affectation du résultat votée | `presence_resolution_approuvee` | 123 / 150 | 122/122 = 100 % | 0 | 0 | 0 | 1 | 108/123 = 87,8 % | 0 | 0 | 15 | 27 |
| Décision de l'associé unique | `mention_associe_unique` | 123 / 150 | — | — | — | — | 123 | 65/71 = 91,5 % (et 72 sans objet, hors jugements) | 0 | 0 | 6 | 7 |
| Signature de la déclaration de confidentialité | `signature_declaration_confidentialite` | 123 / 150 | — | — | — | — | 123 | 1/72 = 1,4 % (et 60 sans objet, hors jugements) | 0 | 0 | 71 | 18 |
| Signataire de la déclaration de confidentialité | `verification_identite_signataire` | 123 / 150 | 3/3 = 100 % | 0 | 0 | 0 | 120 | 67/72 = 93,1 % (et 60 sans objet, hors jugements) | 0 | 0 | 5 | 18 |
| Rapport du commissaire aux comptes sur les comptes annuels | `verification_type_rapport` | 123 / 150 | 5/5 = 100 % | 0 | 0 | 0 | 118 | — (150 sans objet, rien lu) | — | — | — | 0 |
| Signature du commissaire aux comptes | `presence_signature_cac` | 123 / 150 | 5/5 = 100 % | 0 | 0 | 0 | 118 | — (150 sans objet, rien lu) | — | — | — | 0 |
| Cohérence titre / intitulé (RIG v2) | `coherence_titre_intitule` | 123 / 150 | 77/77 = 100 % | 0 | 0 | 0 | 46 | — | — | — | — | 150 |
| Cohérence du contenu de la pièce (RIG v2) | `coherence_type_document` | 123 / 150 | 121/121 = 100 % | 0 | 0 | 0 | 2 | — | — | — | — | 150 |
| Pièces jointes fusionnées (RIG v2) | `piece_multiple_fusionnee` | 123 / 150 | — (2 je ne sais pas, rien lu) | 0 | 0 | 2 | 121 | — | — | — | — | 150 |
| Vérification du rapport complet (RIG v2) | `verification_rapport_complet` | 123 / 150 | 5/5 = 100 % | 0 | 0 | 0 | 118 | — | — | — | — | 150 |

## Les blocages à tort du moteur V3, un par un

Chaque contrôle que le moteur V3 d'aujourd'hui (`dca-2.0.0`) dit **non conforme** alors que le greffier l'a laissé passer, et chaque blocage à tort examiné dans une version précédente (`tests\AnalyseDcaFiabiliteCheck\blocages-a-tort.json`). **Cause** : « règle » = la règle avait tort, elle est corrigée ; « greffier » = la règle a raison, le greffier a laissé passer un défaut (la règle n'est pas touchée) ; « donnée » = la base lue est fausse ou incomplète ; « pièce » = le défaut est dans une pièce que ce contrôle ne lit pas. La colonne « aujourd'hui » est mesurée, pas déclarée.

| Contrôle | Dépôts (flux) | Constaté en | Aujourd'hui (`dca-2.0.0`) | Cause | Explication | Preuve |
|---|---|---|---|---|---|---|
| `cloture_statutaire` | 72849 | `dca-1.0.0, dca-1.1.0` | conforme ×1 : date statutaire changée après cette clôture : le registre clôt les exercices le #/# jusqu'à celui-ci, puis le #/# à partir du #/#/# | règle | La date statutaire inscrite aujourd'hui (31/10) vient d'une modification du 30/10/2025, postérieure au dépôt du 16/06/2025 de cet exercice clos le 31/12/2024 : la clôture était à la date statutaire alors en vigueur. La règle comparait à la date d'aujourd'hui. Corrigée : exercice précédent clos au même jour et mois, exercice suivant à la date statutaire = changement postérieur, conforme. | RIG_DEV, dossier 158331 : exercices clos le 31/12 jusqu'au 31/12/2024, puis le 31/10/2025 ; action MB1, événement EXER, du 30/10/2025. Exercice.ErreurDateCloture de RIG v2 (Outils/DLL/RigMetier/Depot/Exercice.cs) lit la date statutaire du jour du contrôle. Dossier d'essai 7-date-statutaire-changee : rouge en dca-1.1.0, vert en dca-1.2.0. |
| `coherence_niveau_confidentialite` | 87 dépôts : 66279, 68808, 68940, 70142, 72849… (liste complète dans blocages-a-tort.json) | `dca-1.0.0, dca-1.1.0` | conforme ×66 ; je ne sais pas ×21 | règle | Dépôt INPI en mode expert : le niveau (1 : comptes confidentiels, 78 dépôts ; 2 : compte de résultat confidentiel, 9 dépôts) est déclaré par modeExpert.confidentialityStatement / confidentialityIncomeStatement, et l'INPI n'envoie ni compteBilan ni compteResultat. RIG v2 ne recopie que ces deux-là dans la ligne du flux, donc « non ». La règle comparait ces « non » au niveau. Corrigée : le niveau est comparé aux cases du JSON INPI, mode expert compris, et la ligne du flux à ce que RIG v2 y recopie. | FluxGeneriqueDca.cs:700-710 (DMTDCA_CONFIDENTIALITE = compteBilan.confidentiel, « non » s'il est absent). RIG_DEV, 22 724 dépôts DCADEMAT tranchés depuis 2025 : 22 588 sans compteBilan ni compteResultat ; la règle de dca-1.1.0 en aurait bloqué 17 217 (niveaux 1, 2 et 4). Dossier d'essai tests/AnalyseDcaCheck/Dossiers/5-niveau-mode-expert : rouge en dca-1.1.0, vert en dca-1.2.0. |
| `verification_continuite_exercices` | 88925, 89050 | `dca-1.0.0, dca-1.1.0` | je ne sais pas ×2 | règle | Le début d'exercice du formulaire INPI contredit la clôture précédente du registre (88925 : début au 01/04/2024 pour une clôture au 31/03/2026, alors que l'exercice clos le 31/03/2025 est déposé ; 89050 : début au 01/07/2022, clôture précédente au 30/04/2022). La base seule ne dit pas qui se trompe, et l'IA de RIG v2 rend « PROCHE ». La règle proposait une réclamation. Corrigée : « Je ne sais pas », la période imprimée sur le bilan tranche. | RIG_DEV : dateDebutExerciceComptable du JSON INPI, dbo.EXERCICE des dossiers 97994 et 101461 ; DMTDCA_JSON_IA, verification_continuite_exercices_kbis = « PROCHE » sur les deux flux. Dossier d'essai 10-debut-inpi-contredit-registre : rouge en dca-1.1.0, vert en dca-1.2.0. |
| `verification_date_lieu_signature` | 88973 | `dca-1.8.0` | je ne sais pas ×1 : lecture par le code : sur la page # de « … », du texte est recouvert par une annotation (…) : ce qui est lu n'est peut-être pas ce que montr… | règle | Le procès-verbal joint (PJ_236, repris page 30 de « 1-Bilan Complet.pdf ») a été corrigé après coup dans un lecteur PDF (Aperçu de macOS, modifié le 26/08/2026) : le texte de la page est celui du PV de l'exercice 2024 (« Exercice clos le 30 septembre 2024 », « L'an deux mille vingt-quatre », « Fait à Villard-Bonnot, le 30 septembre 2024 ») ; neuf annotations posées dessus -- cinq caches blancs (Square au fond rempli) et quatre textes libres (FreeText « 30 », « 2025 », « 30 septembre 2025 » ×2) -- montrent un PV de l'exercice clos le 30/09/2025, fait le 30/09/2025. Le greffier a vu la page corrigée et l'a validée. Le moteur ne lisait que le texte de la page, sans les annotations : « fait le 30/09/2024 », avant la clôture, donc non conforme. Ce n'est pas un PV de l'exercice précédent laissé passer par le greffier : c'est une lecture fausse du moteur. Corrigée en dca-1.9.0 : la lecture du PDF repère le texte recouvert par une annotation (LecturePdf.Recouvrements, PagePiece.Recouvert) et la lecture par le code ne tranche plus sur une telle page -- « je ne sais pas », à vérifier sur la pièce. La règle de date n'est pas desserrée : un PV daté avant la clôture, sans texte recouvert, reste non conforme. Le défaut que la correction cache peut être réel (le PV a été maquillé) : il part au greffier, il n'est jamais rendu conforme. | Partage \\ged2.intranet.com\INTEGRATION_BILANS_DEMAT$\9995\0000088973, PJ_236-398581283-pv_dassemblee_proposition_et_resolution_daffectation_du_resultat_votee.pdf, lu en local (rien n'est sorti) : PdfPig, la bibliothèque du moteur, n'y lit que « 30 septembre 2024 » (police DejaVuSans, 1 040 lettres) ; page.GetAnnotations() : Square ×5 (/IC, fond blanc) et FreeText ×4 (« 30 », « 2025 », « 30 septembre 2025 » ×2), auteur « Alexis Sabatino » ; image de la page (rendue par PyMuPDF) : « Exercice clos le 30 septembre 2025 », « Fait à Villard-Bonnot, le 30 septembre 2025 ». Bancs : tests/AnalyseDcaPiecesCheck (RecouvrementAsync : un PDF corrigé par des annotations, et trois jumeaux non recouverts) et tests/AnalyseDcaCheck (ProcesVerbalAsync : la même date, page recouverte = je ne sais pas ; non recouverte = non conforme), chacun rouge défaut réinjecté. AnalyseDcaPiecesCheck --mesure 9995 : 64 pages sur 22 652 portent du texte recouvert par une annotation, dans 12 flux, dont les deux pages de 88973. |
| `verification_denomination` | 66279, 68058, 70142, 71466 | `dca-1.0.0, dca-1.1.0` | conforme ×4 | règle | L'INPI déclare l'ancienne dénomination de la société, inscrite au registre (INSPM_DENOMINATION_USAGE_ANC) ; la règle ne lisait que la dénomination actuelle. Corrigée : l'ancienne dénomination, le sigle et le nom commercial du registre sont acceptés. | RIG_DEV, dbo.INSCRIT_PM.INSPM_DENOMINATION_USAGE_ANC = la dénomination déclarée à l'INPI, dossiers 125181 (flux 66279, 68058, 70142) et 178876 (flux 71466). Dossier d'essai 8-denomination-ancienne : rouge en dca-1.1.0, vert en dca-1.2.0. |
| `verification_denomination` | 67473, 89171, 89172 | `dca-1.0.0, dca-1.1.0` | conforme ×3 | règle | Même nom écrit autrement : « société coopérative » en toutes lettres (67473), forme abrégée aux mots tronqués (89171), nom sans son sigle (89172). La règle exigeait les mêmes mots. Corrigée (ReglesDca.MemeNom) : sans les mots qui ne nomment pas (« société », articles, formes en toutes lettres), les mots de l'un sont, dans l'ordre, ceux de l'autre ou leurs débuts d'au moins trois lettres. | RIG_DEV : annualAccount.companyName du JSON INPI contre INSPM_DENOMINATION_USAGE / ENTRP_DESIGNATION des dossiers 80050, 191127 et 60757. ReglesDca.MemeNom vérifiée sur ces trois noms, et ses jumeaux refusés (un seul mot, autre nom, début de moins de trois lettres) : tests/AnalyseDcaCheck/Program.cs, Denominations. |
| `verification_denomination` | 89133 | `dca-1.0.0, dca-1.1.0` | je ne sais pas ×1 : la dénomination déclarée n'est ni la dénomination, ni l'ancienne, ni le sigle, ni le nom commercial du registre, mais même SIREN que le doss… | règle | Nom inconnu du registre (ni la dénomination, ni l'ancienne, ni le sigle, ni le nom commercial), mais même SIREN que le dossier : la société est identifiée, c'est son nom qui est à vérifier. La règle proposait une réclamation que RIG v2 ne fait pas (il ne contrôle pas la dénomination) et qu'aucun greffier n'a faite. Corrigée : « Je ne sais pas » (à revoir) ; un SIREN différent reste non conforme. | RIG_DEV : SIREN identique dans le flux et le dossier 141234 ; aucun des 11 015 motifs lus ne vise la dénomination (section « La décision du greffier se lit-elle par motif ? »). Dossier d'essai 9-denomination-inconnue-meme-siren ; jumeau refusé (SIREN différent, non conforme avec motif) dans tests/AnalyseDcaCheck/Program.cs. |
| `verification_exercice_deja_depose` | 88867 | `dca-1.0.0, dca-1.1.0` | conforme ×1 : l'INPI déclare un dépôt « … » : il remplace le dépôt B#/# (…) | règle | Second dépôt de l'exercice clos le 31/08/2025, déclaré « annule et remplace » à l'INPI (comptesAnnuels.nouveauDepot et modeExpert.depotRectificatif) : RIG v2 sélectionne alors l'exercice déjà déposé sans alerte, et le greffier l'a validé. La règle ne lisait pas nouveauDepot. Corrigée : un « annule et remplace » déclaré rend conforme. | RIG_DEV, exercice 626690 du dossier 96138 : dépôt B2025/024270 du 18/11/2025 (flux 82806), puis B2026/004566 du 26/11/2026 (ce flux, arrivé le 12/10/2026). FluxGeneriqueDca.cs:989-990 (redepose = nouveauDepot), PROC_DCA.cs:1690-1707. Dossier d'essai 6-annule-et-remplace : rouge en dca-1.1.0, vert en dca-1.2.0 ; jumeau refusé : 2-a-reclamer. |
| `verification_exercice_deja_depose` | 89201 | `dca-1.0.0, dca-1.1.0` | conforme ×1 : aucun dépôt antérieur de cet exercice | donnée | La copie V3 de dev porte, sur cet exercice, un dépôt B2026/004593 du 03/12/2026 absent de RIG_DEV : écrit dans la copie après sa préparation (01/12/2026), un mois après l'arrivée du flux (04/11/2026). Le propre dépôt du flux était déjà écarté. Corrigé à la lecture : un dépôt daté après l'arrivée du flux n'en fait plus un doublon (DossierDca, requête des exercices). | RIG_DEV : dernier dépôt B2026/004592 du 02/12/2026, aucun B2026/004593 ; B2026/004517 du 04/11/2026 porte DPTRC_ID_DMTDCA = 89201 (le dépôt du flux). Le rejeu dca-1.0.0, qui lit ce dossier dans la copie V3 sans ce filtre, le bloque ; dca-1.2.0, même lecture, non. |
| `verification_frais_dca` | 88784, 88806 | `dca-1.3.0` | **bloque encore à tort** ×2 (flux 88784, 88806) | greffier | Une relance pour non-dépôt de l'exercice déposé (et, pour 88806, l'injonction de déposer n° 2025OP08158) n'était pas facturée à l'arrivée du flux, et RIG v2 l'a facturée ensuite SUR LA FACTURE DE CE DÉPÔT (article RCSDCA1 de sa demande, Exercice.GetArticlesFacturationSDCA, Exercice.cs:334-347) : le frais était dû et ne figurait pas dans le paiement du guichet unique. Le greffier a validé sans la réclamation 9PAYINPI qu'il fait dans 99 % de ces cas. La règle a raison ; elle n'est pas touchée. | RIG_DEV, lu par le moteur (DossierDca, lecture seule) : ARTICLE_UTILISE de la demande du flux porte l'article RCSDCA1 (relance du 16/01/2026 pour 88784, du 04/10/2024 pour 88806) ; injonction 2025OP08158 du 12/12/2025 facturée à la clôture de la diligence le 28/04/2026, après l'arrivée du flux (88806) ; aucun motif 9PAYINPI. RIG_DEV, demandes DCADEMAT validées depuis 2025 dont la demande a facturé une relance, diligence close après l'arrivée du flux : 3 431 réclamées pour frais (9PAYINPI), 31 non (mesure du 18/12/2026, lot 10). |
| `verification_frais_dca` | 89050, 89066 | `dca-1.3.0` | **bloque encore à tort** ×2 (flux 89050, 89066) | greffier | Relances pour non-dépôt de l'exercice déposé faites avant l'arrivée du flux et toujours non facturées dans RIG_DEV (89050 : relance du 10/06/2024 et injonction de déposer n° 2025OP08085 du 09/12/2025 ; 89066 : relance du 16/01/2026) : les frais étaient dus et absents du paiement du guichet unique ; le dépôt a été validé sans réclamation 9PAYINPI. La règle lit juste et n'est pas touchée. Non élucidé : pourquoi la validation n'a pas clos la diligence de cet exercice (DiligenceRcs.CloreDiligence facture alors ces relances) — la lecture SQL directe de RIG_DEV était refusée au terminal au moment de l'examen. | RIG_DEV, lu par le moteur (DossierDca, schéma RigV2 ; ces flux ne sont pas dans la copie V3 de dev : « AnalyseDcaCheck.exe --exemple 89050 » y rend « flux introuvable ») : RELANCE_RCS.RLCRC_FACTURE = 0 sur ces relances, diligence de l'exercice de même clôture ; dépôts validés (DMND_ETAT_DEMANDE V) sans motif 9PAYINPI. |

### Et les laissés passer à tort

Chaque contrôle que le moteur V3 d'aujourd'hui laisse passer (conforme ou sans objet) alors que le greffier l'a réclamé, avec la même lecture.

| Contrôle | Dépôts (flux) | Constaté en | Aujourd'hui (`dca-2.0.0`) | Cause | Explication | Preuve |
|---|---|---|---|---|---|---|
| `coherence_niveau_confidentialite` | 71466 | `dca-1.2.0` | je ne sais pas ×1 : le niveau concorde avec les cases du mode expert ; la ligne du flux porte ce que RIG v# recopie de compteBilan et compteResultat (…) ; le ni… | pièce | Le JSON INPI est cohérent (niveau 2, compte de résultat confidentiel, déclaré en mode expert), mais la déclaration jointe est une déclaration de confidentialité TOTALE : le défaut est dans la pièce, que ce contrôle de la base ne lit pas (RIG v2 le voit par la lecture des pièces de son IA, coherenceNiveauxConfi). dca-1.0.0 et dca-1.1.0 « bloquaient » ce dépôt par l'erreur du mode expert : un accord de hasard, perdu avec la correction. À trancher par la lecture des pièces (étage 2, porte IA fermée) ou par une règle sur le classement de la déclaration. | RIG_DEV, motif 9LIB de l'événement 249855 : « Vous avez indiqué opter pour une confidentialité du compte de résultat, or vous avez joint une déclaration de confidentialité totale… » ; JSON INPI : niveauConfidentialite 2, modeExpert.confidentialityIncomeStatement true ; dépôt validé après régularisation. |
| `presence_declaration_confidentialite` | 67473 | `dca-1.0.0, dca-1.1.0, dca-1.2.0` | je ne sais pas ×1 : aucune confidentialité demandée ; une déclaration jointe à tort ne peut pas être exclue : pièces introuvables (…) : dossier absent | règle | Dépôt public (niveau 0) qui joint quand même une déclaration de confidentialité : le greffier demande de la retirer. Le contrôle ne cherche la déclaration que si une confidentialité est demandée et rend « sans objet » sinon ; il ne signale pas une déclaration en trop. Non corrigé dans ce lot (il porte sur les blocages à tort) : règle à ajouter — déclaration reconnue alors qu'aucune confidentialité n'est demandée — et à mesurer avant de l'activer. | RIG_DEV, motif 9LIB de l'événement 243813 : « Merci de supprimer le document "déclaration de confidentialité", vous avez opté pour un dépôt entièrement public. » ; JSON INPI : niveauConfidentialite 0 ; dépôt validé après régularisation. |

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
| `verification_date_lieu_signature` | lecture par le code : aucune formule « … » dans le procès-verbal : la date et le lieu ne sont pas lus (…) ; lecture IA non branchée | 117 |
| `capital_social_bilan_vs_kbis` | lecture par le code : aucune ligne « … » chiffrée lue au passif du bilan (…) : le capital inscrit (…) n'est pas comparé ; capital au bilan : lecture IA non bran… | 68 |
| `signature_declaration_confidentialite` | signature non détectée : « … », page # (…) : aucune signature au-dessus du seuil de # % (…) ; « … », page # (…) : aucune signature au-dessus du seuil de # % (…) | 54 |
| `presence_signature` | signature non détectée : « … », page # (…) : aucune signature au-dessus du seuil de # % (…) ; « … », page # (…) : aucune signature au-dessus du seuil de # % (…) | 50 |
| `verification_qualite_signataire` | lecture par le code : aucun dirigeant inscrit n'est nommé mot à mot dans le bloc de signature du procès-verbal : la qualité n'est rattachée à personne ; lecture… | 44 |
| `verification_signataire_kbis` | lecture par le code : aucun dirigeant inscrit (…) n'est nommé mot à mot là où signe le procès-verbal (…) : nom d'usage, initiale, signature sans nom ou représen… | 44 |
| `presence_signature` | signature non détectée : « … » : aucune page ne porte de formule de clôture (…) ; « … » : aucune page ne porte de formule de clôture (…) | 43 |
| `valeur_bilan_vs_pvag` | lecture par le code : procès-verbal : # #,# € ; aucune ligne « … » ni « … » chiffrée lue sur le bilan ni le compte de résultat ; résultat au bilan : lecture IA … | 40 |
| `bilan_lisible` | pièce illisible (…) | 21 |
| `taille_entreprise` | lecture par le code : taille pour « … » (…) : total du bilan : aucune ligne chiffrée lue (…) ; chiffre d'affaires : aucune ligne chiffrée lue (…) ; salariés : n… | 20 |
| `presence_signature` | signature non détectée : « … », page # (…) : aucune signature au-dessus du seuil de # % (…) | 17 |
| `valeur_bilan_vs_pvag` | lecture par le code : aucun montant du résultat lu dans le procès-verbal (…) : formulation inconnue ou page mal lue ; résultat au bilan : lecture IA non branché… | 17 |
| `taille_entreprise` | lecture par le code : taille pour « … » (…) : total du bilan : lu seulement par reconnaissance de texte d'une page scannée (…) ; chiffre d'affaires : aucune lig… | 16 |
| `valeur_bilan_vs_pvag` | lecture par le code : procès-verbal # #,# €, bilan # # € : écart d'un euro au plus (…) : au centime, ils ne concordent pas ; résultat au bilan : lecture IA non … | 16 |
| `coherence_forme_juridique` | pièce illisible (…) : la forme juridique y est peut-être imprimée | 13 |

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

**« À revoir » : 123 dépôts.** La porte de lecture IA est fermée (aucune pièce n'est envoyée) : les contrôles de lecture rendent « je ne sais pas, lecture IA non branchée » — de 1 à 7 par dépôt (médiane 4), parmi 9 contrôles (`capital_social_bilan_vs_kbis`, `mention_associe_unique`, `presence_resolution_approuvee`, `taille_entreprise`, `valeur_bilan_vs_pvag`, `verification_date_lieu_signature`, `verification_identite_signataire`, `verification_qualite_signataire`, `verification_signataire_kbis`).

- **1** n'ont pour « je ne sais pas » que ces contrôles de lecture : ils seraient « prêts à valider » si la lecture des pièces confirmait chacun d'eux (1 ont été validés par le greffier).
- **122** ont aussi un autre « je ne sais pas » (règle sur la base, pièce illisible ou mal classée, lecture sans réponse) ; contrôles en cause (dépôts) : `presence_signature` 120, `signature_declaration_confidentialite` 70, `bilan_lisible` 21, `coherence_forme_juridique` 19, `presence_bilan_actif` 17, `verification_date_piece` 12, `presence_affectation_resultat` 9, `coherence_holding` 4, `coherence_niveau_confidentialite` 4, `presence_annexes` 2, `presence_compte_de_resultat` 2, `capital_social_bilan_vs_kbis` 1, `presence_bilan_passif` 1, `verification_continuite_exercices` 1, `verification_denomination` 1, `verification_frais_dca` 1.
- **0** n'ont, hors lecture, qu'un non conforme sans motif de réclamation (à revoir par le greffier).

**« Impossible » : 41 dépôts**, sans synthèse : pièces introuvables (…) : dossier vide : aucune pièce ×21 ; pièces introuvables (…) : dossier absent ×20. Leurs contrôles sur la base restent rendus (« étage 1 seul ») ; ceux qui lisent une pièce ne sont pas jugés. Dont réclamés ou refusés par le greffier : 14.

**« À réclamer » : il faudrait un non conforme avec motif.** Sur les 17 dépôts réclamés ou refusés par le greffier (14 « impossible », 2 « à revoir », 1 « à réclamer »), voici chaque motif du greffier et ce que le moteur V3 rend sur les contrôles qu'il vise :

| Motif du greffier (règle de la table) | Dépôts | Contrôles visés | Ce que rend le moteur V3 |
|---|---:|---|---|
| Frais à régler | 8 | `verification_frais_dca` | non conforme avec motif ×8 |
| (motif non rattaché par la table) | 5 | aucun | rien à juger |
| Demande du déposant ou motif général | 2 | aucun | rien à juger |
| Signature ou certification « conforme à l'original » | 2 | `presence_signature` | pièces non lues (introuvables) ×2 |
| Affectation du résultat absente | 1 | `presence_affectation_resultat` | pièces non lues (introuvables) ×1 |
| Date portée sur une pièce | 1 | `verification_date_piece` | pièces non lues (introuvables) ×1 |
| Déclaration de confidentialité | 1 | `presence_declaration_confidentialite` | pièces non lues (introuvables) ×1 |

Le moteur V3 dit non conforme, avec un motif, au moins un contrôle de 8 de ces 17 dépôts ; un tel dépôt n'est « à réclamer » que si l'analyse est finie (pièces lues).

## Garde de non-régression

**Zéro défaut laissé passer** (sans marge) : aucun dépôt réclamé ou refusé ne sort « prêt à valider », aucun contrôle ne rend conforme ou sans objet un défaut relevé par le greffier.

**1 contrôle(s) font moins bien que le score de référence** (marge 5 %) — chaque écart est décomposé, contrôle par contrôle, juste en dessous :
- coherence_forme_juridique : accord 72,7 % (48/66) contre 80 % (52/65) dans la référence

### D'une référence à l'autre : chaque écart décomposé, contrôle par contrôle

Une référence remplacée reste dans `docs\analyse-dca\score-reference.json` (section « historique ») : chaque passage d'une référence à la suivante, puis à cette mesure, est décomposé ici. Le taux d'accord est 1 − E/N : N = jugements retenus (hors « sans objet »), E = ceux sans accord (je ne sais pas, bloqués à tort, laissés passer à tort). **Part d'un contrôle** = ce que ses erreurs pesaient sur le total avant, moins ce qu'elles pèsent après, en points : la somme des parts est exactement l'écart du total. Une part positive : le contrôle juge davantage sans se tromper davantage (il dilue les erreurs des autres).

#### `dca-1.4.0` (2026-12-18 16:03) → `dca-1.8.0` (2026-12-19 03:26)

Accord, tous les contrôles : **97 %** (2 755/2 840) → **91,8 %** (3 154/3 435), soit **-5,2 pt**.

| | `dca-1.4.0` | `dca-1.8.0` | Effet sur l'accord |
|---|---:|---:|---:|
| Jugements retenus (hors sans objet) | 2 840 | 3 435 | |
| dont non jugés avant, jugés après (jugements tentés en plus) | | 586 | |
| Je ne sais pas | 80 | 276 | -5,2 pt |
| Bloqués à tort | 4 | 5 | 0,0 pt |
| Laissés passer à tort (hors sans objet) | 1 | 0 | 0,0 pt |
| Non jugés | 2 300 | 1 714 | |
| **Écart du total** | | | **-5,2 pt** |

| Contrôle | Jugements retenus | Accord | Part (points) | Ce qui a changé | Ce que rend le moteur d'aujourd'hui (`dca-2.0.0`) |
|---|---:|---:|---:|---|---|
| Signature du procès-verbal d'approbation `presence_signature` | 0 → 123 | — → 2,4 % | -3,5 pt | 123 jugement(s) tenté(s) en plus (non jugés 152 → 29) ; je ne sais pas 0 → 120 | je ne sais pas ×120, le plus souvent : signature non détectée : « … », page # (…) : aucune signature au-dessus du seuil de # % (…) ; « … », page # (…) : aucune… (×47) |
| Signature de la déclaration de confidentialité `signature_declaration_confidentialite` | 0 → 72 | — → 1,4 % | -2,1 pt | 72 jugement(s) tenté(s) en plus (non jugés 90 → 18) ; je ne sais pas 0 → 71 | je ne sais pas ×71, le plus souvent : signature non détectée : « … », page # (…) : aucune signature au-dessus du seuil de # % (…) ; « … », page # (…) : aucune… (×52) |
| Niveau de confidentialité (flux / INPI) `coherence_niveau_confidentialite` | 150 → 123 | 99,3 % → 96,7 % | -0,1 pt | 27 jugement(s) de moins (non jugés 0 → 27) ; je ne sais pas 0 → 4 ; laissés passer à tort 1 → 0 | je ne sais pas ×4, le plus souvent : le niveau concorde avec les cases du mode expert ; la ligne du flux porte ce que RIG v# recopie de compteBilan et compte… (×4) |
| Date et lieu du procès-verbal `verification_date_lieu_signature` | 0 → 9 | — → 88,9 % | 0,0 pt | 9 jugement(s) tenté(s) en plus (non jugés 150 → 141) ; bloqués à tort 0 → 1 | je ne sais pas ×115, le plus souvent : lecture par le code : aucune formule « … » dans le procès-verbal : la date et le lieu ne sont pas lus (…) ; lecture IA n… (×114) |
| Décision de l'associé unique `mention_associe_unique` | 0 → 65 | — → 100 % | 0,0 pt | 65 jugement(s) tenté(s) en plus (non jugés 78 → 13) | je ne sais pas ×6, le plus souvent : lecture par le code : le procès-verbal ne nomme pas l'associé unique (…) : assemblée d'associés, ou formulation inconnue… (×5) |
| Présence de la déclaration de confidentialité `presence_declaration_confidentialite` | 72 → 72 | 100 % → 100 % | 0,0 pt | 9 jugement(s) de moins (non jugés 19 → 28) ; sans objet 60 → 51 | — |
| Résolution d'affectation du résultat votée `presence_resolution_approuvee` | 0 → 108 | — → 100 % | 0,0 pt | 108 jugement(s) tenté(s) en plus (non jugés 150 → 42) | je ne sais pas ×15, le plus souvent : lecture par le code : la phrase d'affectation est lue, mais ni un vote (…), ni une décision de l'associé unique, ni un t… (×7) |
| Taille de l'entreprise et confidentialité demandée `taille_entreprise` | 0 → 2 | — → 100 % | 0,0 pt | 2 jugement(s) tenté(s) en plus (non jugés 90 → 88) | je ne sais pas ×70, le plus souvent : lecture par le code : taille pour « … » (…) : total du bilan : aucune ligne chiffrée lue (…) ; chiffre d'affaires : aucu… (×20) |
| Résultat du bilan et de l'affectation `valeur_bilan_vs_pvag` | 0 → 11 | — → 100 % | 0,0 pt | 11 jugement(s) tenté(s) en plus (non jugés 150 → 139) | je ne sais pas ×112, le plus souvent : lecture par le code : procès-verbal : # #,# € ; aucune ligne « … » ni « … » chiffrée lue sur le bilan ni le compte de ré… (×40) |
| Signataire de la déclaration de confidentialité `verification_identite_signataire` | 0 → 67 | — → 100 % | 0,0 pt | 67 jugement(s) tenté(s) en plus (non jugés 90 → 23) | je ne sais pas ×5, le plus souvent : lecture par le code : aucun dirigeant inscrit (…) n'est nommé mot à mot là où signe la déclaration de confidentialité (…… (×3) |
| Qualité du signataire `verification_qualite_signataire` | 0 → 54 | — → 100 % | 0,0 pt | 54 jugement(s) tenté(s) en plus (non jugés 150 → 96) | je ne sais pas ×69, le plus souvent : lecture par le code : aucun dirigeant inscrit n'est nommé mot à mot dans le bloc de signature du procès-verbal : la qual… (×43) |
| Signataire inscrit au registre `verification_signataire_kbis` | 0 → 66 | — → 100 % | 0,0 pt | 66 jugement(s) tenté(s) en plus (non jugés 150 → 84) | je ne sais pas ×57, le plus souvent : lecture par le code : aucun dirigeant inscrit (…) n'est nommé mot à mot là où signe le procès-verbal (…) : nom d'usage, … (×43) |
| Présence de l'affectation du résultat `presence_affectation_resultat` | 123 → 123 | 93,5 % → 92,7 % | 0,0 pt | je ne sais pas 8 → 9 | je ne sais pas ×9, le plus souvent : la proposition et la résolution d'affectation du résultat : classement incertain, pièce « … » (…) (×7) |
| Capital social du bilan et du registre `capital_social_bilan_vs_kbis` | 4 → 49 | — → 91,8 % | 0,0 pt | 45 jugement(s) tenté(s) en plus (non jugés 146 → 101) | je ne sais pas ×81, le plus souvent : lecture par le code : aucune ligne « … » chiffrée lue au passif du bilan (…) : le capital inscrit (…) n'est pas comparé … (×67) |
| Contrôles inchangés (11) | | | +0,4 pt | mêmes comptes : leurs 72 erreurs pèsent sur 3 435 jugements au lieu de 2 840 | |
| **Somme des parts** | | | **-5,2 pt** | = écart du total | |

#### `dca-1.8.0` (2026-12-19 03:26) → `dca-1.9.0` (2026-12-19 05:13)

Accord, tous les contrôles : **91,8 %** (3 154/3 435) → **79,6 %** (3 154/3 960), soit **-12,2 pt**.

**Le comptage a changé entre les deux** : jusqu'à `dca-1.8.0`, une lecture **tentée par le code** qui ne concluait pas, suivie de la porte IA fermée, était comptée « non jugée » ; depuis `dca-1.9.0` c'est un « je ne sais pas » du moteur, qui compte dans les jugements et le taux (relecture finale, objection 3). Mesuré sur ces mêmes analyses : au comptage d'avant, `dca-1.9.0` ferait **91,8 %** (3 154/3 434) — **le moteur explique 0,0 pt, le comptage -12,2 pt** (526 lectures tentées passent de « non jugé » à « je ne sais pas »).

| | `dca-1.8.0` | `dca-1.9.0` | Effet sur l'accord |
|---|---:|---:|---:|
| Jugements retenus (hors sans objet) | 3 435 | 3 960 | |
| dont non jugés avant, jugés après (jugements tentés en plus) | | 525 | |
| Je ne sais pas | 276 | 802 | -12,2 pt |
| Bloqués à tort | 5 | 4 | 0,0 pt |
| Laissés passer à tort (hors sans objet) | 0 | 0 | 0,0 pt |
| Non jugés | 1 714 | 1 189 | |
| **Écart du total** | | | **-12,2 pt** |

| Contrôle | Jugements retenus | Accord | Part (points) | Ce qui a changé | Ce que rend le moteur d'aujourd'hui (`dca-2.0.0`) |
|---|---:|---:|---:|---|---|
| Date et lieu du procès-verbal `verification_date_lieu_signature` | 9 → 123 | 88,9 % → 6,5 % | -2,9 pt | 114 jugement(s) tenté(s) en plus (non jugés 141 → 27) ; je ne sais pas 0 → 115 ; bloqués à tort 1 → 0 | je ne sais pas ×115, le plus souvent : lecture par le code : aucune formule « … » dans le procès-verbal : la date et le lieu ne sont pas lus (…) ; lecture IA n… (×114) |
| Résultat du bilan et de l'affectation `valeur_bilan_vs_pvag` | 11 → 123 | 100 % → 8,9 % | -2,8 pt | 112 jugement(s) tenté(s) en plus (non jugés 139 → 27) ; je ne sais pas 0 → 112 | je ne sais pas ×112, le plus souvent : lecture par le code : procès-verbal : # #,# € ; aucune ligne « … » ni « … » chiffrée lue sur le bilan ni le compte de ré… (×40) |
| Capital social du bilan et du registre `capital_social_bilan_vs_kbis` | 49 → 126 | 91,8 % → 35,7 % | -1,9 pt | 77 jugement(s) tenté(s) en plus (non jugés 101 → 24) ; je ne sais pas 4 → 81 | je ne sais pas ×81, le plus souvent : lecture par le code : aucune ligne « … » chiffrée lue au passif du bilan (…) : le capital inscrit (…) n'est pas comparé … (×67) |
| Taille de l'entreprise et confidentialité demandée `taille_entreprise` | 2 → 72 | 100 % → 2,8 % | -1,8 pt | 70 jugement(s) tenté(s) en plus (non jugés 88 → 18) ; je ne sais pas 0 → 70 | je ne sais pas ×70, le plus souvent : lecture par le code : taille pour « … » (…) : total du bilan : aucune ligne chiffrée lue (…) ; chiffre d'affaires : aucu… (×20) |
| Qualité du signataire `verification_qualite_signataire` | 54 → 123 | 100 % → 43,9 % | -1,7 pt | 69 jugement(s) tenté(s) en plus (non jugés 96 → 27) ; je ne sais pas 0 → 69 | je ne sais pas ×69, le plus souvent : lecture par le code : aucun dirigeant inscrit n'est nommé mot à mot dans le bloc de signature du procès-verbal : la qual… (×43) |
| Signataire inscrit au registre `verification_signataire_kbis` | 66 → 123 | 100 % → 53,7 % | -1,4 pt | 57 jugement(s) tenté(s) en plus (non jugés 84 → 27) ; je ne sais pas 0 → 57 | je ne sais pas ×57, le plus souvent : lecture par le code : aucun dirigeant inscrit (…) n'est nommé mot à mot là où signe le procès-verbal (…) : nom d'usage, … (×43) |
| Résolution d'affectation du résultat votée `presence_resolution_approuvee` | 108 → 123 | 100 % → 87,8 % | -0,4 pt | 15 jugement(s) tenté(s) en plus (non jugés 42 → 27) ; je ne sais pas 0 → 15 | je ne sais pas ×15, le plus souvent : lecture par le code : la phrase d'affectation est lue, mais ni un vote (…), ni une décision de l'associé unique, ni un t… (×7) |
| Décision de l'associé unique `mention_associe_unique` | 65 → 71 | 100 % → 91,5 % | -0,2 pt | 6 jugement(s) tenté(s) en plus (non jugés 13 → 7) ; je ne sais pas 0 → 6 | je ne sais pas ×6, le plus souvent : lecture par le code : le procès-verbal ne nomme pas l'associé unique (…) : assemblée d'associés, ou formulation inconnue… (×5) |
| Signataire de la déclaration de confidentialité `verification_identite_signataire` | 67 → 72 | 100 % → 93,1 % | -0,1 pt | 5 jugement(s) tenté(s) en plus (non jugés 23 → 18) ; je ne sais pas 0 → 5 | je ne sais pas ×5, le plus souvent : lecture par le code : aucun dirigeant inscrit (…) n'est nommé mot à mot là où signe la déclaration de confidentialité (…… (×3) |
| Contrôles inchangés (15) | | | +1,1 pt | mêmes comptes : leurs 276 erreurs pèsent sur 3 960 jugements au lieu de 3 435 | |
| **Somme des parts** | | | **-12,2 pt** | = écart du total | |

#### `dca-1.9.0` (2026-12-19 05:13) → `dca-2.0.0` (2026-12-19 06:54) — cette mesure

Accord, tous les contrôles : **79,6 %** (3 154/3 960) → **79,2 %** (3 139/3 961), soit **-0,4 pt**.

| | `dca-1.9.0` | `dca-2.0.0` | Effet sur l'accord |
|---|---:|---:|---:|
| Jugements retenus (hors sans objet) | 3 960 | 3 961 | |
| dont non jugés avant, jugés après (jugements tentés en plus) | | 0 | |
| Je ne sais pas | 802 | 818 | -0,4 pt |
| Bloqués à tort | 4 | 4 | 0,0 pt |
| Laissés passer à tort (hors sans objet) | 0 | 0 | 0,0 pt |
| Non jugés | 1 189 | 1 189 | |
| **Écart du total** | | | **-0,4 pt** |

| Contrôle | Jugements retenus | Accord | Part (points) | Ce qui a changé | Ce que rend le moteur d'aujourd'hui (`dca-2.0.0`) |
|---|---:|---:|---:|---|---|
| Date de clôture imprimée sur les comptes `verification_date_piece` | 123 → 123 | 95,1 % → 90,2 % | -0,2 pt | je ne sais pas 6 → 12 | je ne sais pas ×12, le plus souvent : sur la page # de « … », du texte est recouvert par une annotation (…) : ce qui est lu n'est peut-être pas ce que montre … (×6) |
| Présence du bilan actif `presence_bilan_actif` | 123 → 123 | 91,1 % → 87 % | -0,1 pt | je ne sais pas 11 → 16 | je ne sais pas ×16, le plus souvent : le bilan actif : classement incertain, pièce « … » (…) (×11) |
| Forme juridique imprimée et registre `coherence_forme_juridique` | 65 → 66 | 80 % → 72,7 % | -0,1 pt | je ne sais pas 13 → 18 ; sans objet 58 → 57 | je ne sais pas ×18, le plus souvent : pièce illisible (…) : la forme juridique y est peut-être imprimée (×12) |
| Contrôles inchangés (21) | | | 0,0 pt | mêmes comptes : leurs 776 erreurs pèsent sur 3 961 jugements au lieu de 3 960 | |
| **Somme des parts** | | | **-0,4 pt** | = écart du total | |

## Comment la référence est construite

1. Un **avis du greffier** sur un contrôle (écran DCA, `soc.AvisAnalyseDepot`) fait foi pour ce contrôle.
2. Sinon, un **motif** de réclamation ou de refus (`v2.EVENEMENT_ATTENDU` → `v2.MOTIF_EVENEMENT`) rattaché à un contrôle par la table de correspondance rend ce contrôle **non conforme**, même si le dépôt a été validé ensuite (il a été reçu avec ce défaut).
3. Sinon, un dépôt **validé** rend chaque contrôle **conforme** : le greffier l'a laissé passer.
4. Un dépôt réclamé ou refusé ne tranche que les contrôles visés par ses motifs ; les autres ne comptent pas.
5. IA de RIG v2 : `CORRESPOND` = passe, `PAS DE CORRESPONDANCE` = bloque, `PROCHE` = je ne sais pas ; un contrôle jugé sur plusieurs pièces garde le plus sévère ; ses ids sont ramenés à ceux du moteur V3 par la table (`aliasV2`). Moteur V3 : Conforme et Sans objet = passe, Non conforme = bloque.
