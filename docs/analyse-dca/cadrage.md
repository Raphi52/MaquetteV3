session: conv-2738 (Autowin, 18/12/2026)
regime: critical

# Analyse des dépôts de comptes annuels (DCA) — cadrage

Demande de Raphaël Vilain (conv-2738) : « tout le monde se plaint que l'IA de la DCA n'est pas fiable, elle n'analyse pas
tout […] faudrait le refaire en mode parfait », puis « /frame le truc parfait et mets-le dans RigV3Desktop ».

Je lis « le truc parfait » comme la refonte recommandée dans ce fil : **des règles simples pour tout ce qui se vérifie sans
IA, l'IA seulement pour lire, chaque réponse prouvée par sa page et sa phrase, une fiabilité mesurée en continu contre les
décisions des greffiers, et le greffier qui ne regarde que les cas douteux.** Corrige-moi si ce n'est pas ça.

## Besoin

### Le vrai problème
Les greffiers ne font pas confiance à l'analyse IA des DCA de RIG v2 : elle laisse passer ou bloque à tort, elle ne voit
pas toutes les pièces, elle échoue parfois sans rien dire, et **personne ne peut dire si elle a raison** — l'avis du
greffier part dans un formulaire Tally relié à aucune décision (`RIG\DLL\Processus\PROC_DCA\ETP_ANALYSE_IA\OPE_AVIS_USER.cs:24`).
Le problème n'est donc pas « l'IA », c'est l'absence de preuve : une analyse que personne ne peut vérifier, ni dossier par
dossier, ni en moyenne.

### Ce que le greffier doit obtenir dans RigV3Desktop
1. Pour un DCA dématérialisé (demande DCADEMAT et sa ligne `v2.DEMAT_DCA`), une **analyse complète** : chaque contrôle
   rend **Conforme**, **Non conforme**, **Je ne sais pas** ou **Sans objet**, jamais un silence.
2. **Chaque verdict porte sa preuve** : la valeur trouvée, la valeur attendue et d'où elles viennent (champ de la base,
   ou pièce + page + phrase recopiée). Une affirmation de l'IA dont la phrase ne se retrouve pas sur la page citée est
   écartée et devient « Je ne sais pas ».
3. **Toutes les pièces du flux** sont lues (pas seulement les `PJ*.pdf`), et une pièce illisible ou absente le dit.
4. Une **synthèse** : « Prêt à valider », « À revoir » (au moins un « Je ne sais pas ») ou « À réclamer » (au moins un
   « Non conforme »), avec **le texte de réclamation proposé** (motif précis, pièce et page).
5. Le greffier donne son avis **contrôle par contrôle** (d'accord / pas d'accord) **dans l'écran**, et cet avis est
   enregistré avec la décision prise sur le dépôt.
6. Une **fiabilité mesurée** : un banc compare l'analyse aux décisions des greffiers, contrôle par contrôle (laissés
   passer à tort, bloqués à tort, « je ne sais pas »), et une nouvelle version qui fait moins bien que la précédente est
   refusée par ce banc.
7. Un échec (pièces introuvables, service de lecture indisponible, délai dépassé) est **enregistré et visible** : le
   dossier montre « analyse impossible : <raison> », jamais rien.

### Périmètre
- **Dedans** : le moteur d'analyse côté serveur V3 (`Serveur\`), la lecture du texte des PDF, les règles sans IA, la
  lecture par IA derrière une porte unique (désactivée tant qu'aucun service n'est choisi), le stockage des analyses et
  des avis, les routes, le panneau d'analyse dans l'écran DCA, le banc de mesure.
- **Dehors** (et intact) : RIG v2 et son service IA (on ne le modifie pas, on s'en sert comme score de départ via
  `DMTDCA_JSON_IA`) ; la validation automatique sans greffier (le greffier reste responsable du contrôle, avis juridique
  nécessaire) ; la lecture des chiffres pour des alertes de difficulté des entreprises (cadre légal à vérifier) ; le
  contrôle avant dépôt chez l'expert-comptable (dépend de l'INPI) ; les autres dépôts (actes, bénéficiaires effectifs) —
  le moteur est écrit pour pouvoir les accueillir, seul le DCA est construit ; le geste « Valider le dépôt » existant
  (`EcrivainComptesAnnuels.cs`), dont la logique ne change pas — sauf le point ci-dessous.
- **Élargi en cours de plan, à la demande de l'utilisateur (19/12/2026)** :
  - la recherche du flux d'un DCA dématérialisé par sa date de clôture, commune à « Valider le dépôt » et à la
    réclamation, lit la colonne `DMTDCA_DATE_CLOTURE`, sinon la date de clôture du JSON INPI, comme RIG v2
    (`PROC_DCA.cs:1687-1688`) : sans elle, un dépôt venu de l'INPI n'était ni validable ni réclamable (lot 19) ;
  - l'analyse devient un outil de Jarvitel (lot 21) : lister les dépôts à traiter, analyser, examiner les preuves,
    préparer une réclamation ou une validation. Toute écriture passe par le « Confirmer » de l'agent ; une validation
    n'est proposée que pour un dépôt « Prêt à valider ».

### Critère de succès
- [ ] `.\compiler.ps1` rend 0 (application, serveur et écrans React) — code de sortie.
- [ ] `.\tests.ps1 AnalyseDca` rend 0 : sur les dossiers d'essai, chaque contrôle rend le verdict attendu, avec sa preuve —
      code de sortie et sortie du banc.
- [ ] Le banc refuse une version qui fait moins bien : une règle volontairement cassée le fait passer au rouge — sortie
      rouge puis verte, montrée.
- [ ] Une phrase inventée par la lecture IA (absente de la page citée) donne « Je ne sais pas », jamais « Conforme » —
      test dédié rouge puis vert.
- [ ] Un dossier sans pièces, une pièce sans texte et un service de lecture indisponible donnent chacun « analyse
      impossible » ou « Je ne sais pas » avec la raison, enregistrés — tests dédiés.
- [ ] Le panneau d'analyse s'affiche dans l'écran DCA d'un dépôt dématérialisé de la copie de dev, avec verdicts, preuves,
      avis du greffier et texte de réclamation proposé — capture sur bureau caché lue (`verifier-copie.ps1`).
- [ ] Le rapport de fiabilité sur RIG_DEV est produit : par contrôle, accord avec la décision du greffier, pour l'analyse
      V3 et pour l'IA de RIG v2 (`DMTDCA_JSON_IA`) — fichier de rapport et commande.

### Cas limites d'entree
Entrées : l'identifiant du flux à analyser (route), le dossier de pièces du flux, la réponse de la lecture IA, l'avis du
greffier, la configuration du service de lecture.
- **Identifiant absent, non numérique ou négatif** → refus 400 avec le message, aucune analyse créée.
- **Identifiant inconnu** (aucune ligne `v2.DEMAT_DCA`) → 404 « flux introuvable », rien d'enregistré.
- **Dossier de pièces absent ou vide** → analyse enregistrée « analyse impossible : pièces introuvables (<chemin>) ».
- **Pièce PDF sans texte** (scan) ou corrompue → chaque contrôle qui en dépend rend « Je ne sais pas : pièce illisible
  (<nom>, page n) » ; les autres contrôles tournent.
- **Pièce énorme** (plus de 200 pages ou 50 Mo) → lue jusqu'à la limite, contrôles dépendants en « Je ne sais pas » avec
  la limite nommée ; pas de plantage.
- **Analyse demandée deux fois** (double clic, relance) → une seule analyse en cours par flux ; la seconde demande rend
  l'analyse en cours ou la dernière, sans doublon.
- **Lecture IA non configurée** → les contrôles de lecture rendent « Je ne sais pas : lecture IA non branchée », les
  règles sans IA tournent ; synthèse « À revoir ».
- **Réponse IA illisible, hors délai ou citation introuvable** → « Je ne sais pas » avec la raison, jamais « Conforme ».
- **Avis du greffier sur un contrôle inconnu ou une analyse périmée** → refus 400 ; un second avis sur le même contrôle
  remplace le premier (le dernier fait foi, l'historique est gardé).

### Décisions délibérées
- Le moteur vit dans le **serveur V3** (`Serveur\Socle\AnalyseDepots\`) : il lit les mêmes tables `v2.*` que le geste DCA
  existant (`EcrivainComptesAnnuels.cs:1062-1065`), et un module serveur est découvert sans liste à compléter
  (`Serveur\IModuleServeur.cs:4-9`).
- **Deux étages** : règles sans IA d'abord (concordances base / flux INPI / Kbis / texte des pièces) ; l'IA ne fait que
  **répondre à des questions fermées sur une pièce** (« la page porte-t-elle une signature ? qui signe, en quelle
  qualité ? ») et doit citer page et phrase ; les comparaisons de montants (bilan contre procès-verbal) sont faites par
  le code sur les valeurs citées.
- **Aucun envoi de pièce vers un service extérieur sans décision de l'utilisateur** : la lecture IA passe par une porte
  unique, désactivée par défaut ; les tests utilisent une lecture simulée.
- L'**IA de RIG v2 sert de score de départ** à battre : ses verdicts sont relus depuis `DMTDCA_JSON_IA`.
- Les **avis des greffiers** et les **décisions sur le dépôt** (validé / réclamé / refusé) alimentent le banc : c'est la
  boucle de fiabilité.

### Hypothèses énoncées
- Je suppose que la copie de dev (`127.0.0.1,14330`) et RIG_DEV portent les mêmes tables `v2.DEMAT_DCA` / `DEMANDE` que
  la production — d'après `EcrivainComptesAnnuels.cs:1065` qui les lit déjà.
- Je suppose que les PDF des flux ne sont pas joignables depuis les postes de dev (partage
  `\\<serveur de fichiers>\INTEGRATION_BILANS_DEMAT$\<id sur 10 chiffres>`, chemin lu dans le registre,
  `RigTools\TOOLS\RigGreffe.cs:1712-1735`) : le dossier racine est donc un réglage, et le banc s'appuie sur des dossiers
  d'essai. À vérifier au lot 2.
- Je suppose que la décision du greffier se lit dans l'état de la demande (`DMND_ETAT_DEMANDE` V validé, N réclamé) et
  dans le motif de l'événement attendu (`v2.EVENEMENT_ATTENDU`, `v2.MOTIF_EVENEMENT`, écrits par
  `ReclamationRefusV2.cs:125-182`).

### Surface d'impact
- Lu, pas modifié : `Serveur\Socle\EcransGeneres\EcrivainComptesAnnuels.cs` (flux DCADEMAT, `DematLu`, lignes 199-201 et
  1055-1070), `ReclamationRefusV2.cs` (motifs), `v2.DEMAT_DCA`, `v2.DEMANDE`, `v2.EVENEMENT_ATTENDU`.
- Ajouté : `Serveur\Socle\AnalyseDepots\` (moteur, règles, lecture PDF, porte IA, module de routes), une migration
  `Base\migrations\SOC-026_analyse_depots.sql` (tables `soc.*` des analyses et des avis), le panneau React dans
  `web\src\ecrans\`, un banc `tests\AnalyseDcaCheck\` lancé par `tests.ps1` (qui prend tout `tests\*.csproj`,
  `tests.ps1:23-24`).
- Paquet ajouté au serveur : une bibliothèque de lecture du texte des PDF (PdfPig). `PDFsharp 6.2.4`, déjà là
  (`Serveur\RigV3.Serveur.csproj:37`), écrit des PDF mais ne sait pas en extraire le texte.
- Risque de contact : l'écran DCA généré (`PROC_DCA`) et ses bancs `tests\EcransGeneresBaseCheck\Jeux\PROC_DCA.*` doivent
  rester verts.

### Risques
| Risque | Gravité | Parade |
|---|---|---|
| Aucun service d'IA autorisé pour les comptes des greffes (confidentialité, RGPD) | haute (probable, bloque l'étage 2 en vrai) | porte désactivée par défaut, lecture simulée pour les tests ; choix du service remonté à l'utilisateur ; l'étage 1 apporte déjà une valeur seul |
| PDF des flux injoignables depuis le dev : le banc ne mesure pas la lecture réelle | haute | dossiers d'essai versionnés ; outil de mesure qui prend un dossier de pièces en paramètre, à jouer là où le partage est joignable |
| Décisions des greffiers trop grossières (validé / réclamé + motif libre) pour noter chaque contrôle | moyenne | rapprochement par motif (mots-clés), puis avis contrôle par contrôle saisis dans l'écran, qui deviennent la référence |
| Scans sans texte : l'étage 1 ne lit rien | moyenne | « Je ne sais pas : pièce illisible » explicite ; la lecture IA des images viendra avec le service choisi |
| L'écran généré DCA casse | moyenne | panneau à part, bancs `EcransGeneresBaseCheck` et `EcransGeneresCheck` rejoués |
| Écriture dans `v2.*` par erreur | haute (base partagée) | le moteur ne lit que `v2.*` ; il n'écrit que dans ses tables `soc.*` ; banc qui le vérifie |

### Angles morts (non demandés, nommés)
- **Version du moteur** : chaque analyse garde la version des règles qui l'a produite, sinon le banc compare des choses
  différentes.
- **Données personnelles** dans les extraits cités (noms des signataires) : ils restent dans la base du greffe, jamais
  dans les journaux du serveur.
- **Coût et délai** de la lecture IA : une limite de pages et un délai par dossier, réglables.
- **Une analyse ancienne après une correction du flux** : l'analyse est marquée périmée si le flux a changé depuis.

### Questions ouvertes laissées à la construction
- La forme exacte du panneau dans l'écran généré (onglet de l'étape « Pièces jointes » ou panneau latéral).
- La liste définitive des contrôles de l'étage 1 : partir des ~45 contrôles de RIG v2 (`RigServiceWeb\IADca.cs:36-134`) et
  de ceux de la réponse actuelle du service (`capital_social_bilan_vs_kbis`, `verification_date_fin_societe`,
  `verification_continuite_exercices_kbis`…, lus dans `DMTDCA_JSON_IA` du flux 89220).

## Contraintes
- **HARD** — Compiler avec `.\compiler.ps1`, jamais `dotnet build` ; ne jamais fermer l'application de l'utilisateur
  (`CLAUDE.md`). Violation : la fenêtre de l'utilisateur disparaît.
- **HARD** — Aucune pièce ni donnée d'un greffe envoyée à un service extérieur sans accord de l'utilisateur (constitution,
  « Qui autorise quoi »). Violation : fuite de comptes confidentiels.
- **HARD** — Le moteur n'écrit jamais dans `v2.*`. Violation : il modifie les données de RIG v2 partagées.
- **HARD** — Lecture SQL : RIG_DEV et les copies de dev seulement ; une base de greffe en production seulement si un greffe
  est nommé (mémoire d'équipe, accès SQL des agents). Violation : lecture de production non autorisée.
- **SOFT** — Écrans en React dans `web\src\`, appels par `web\src\pont.ts` (`CLAUDE.md`). Violation : écran hors du pont.
- **SOFT** — Vérification visuelle sur bureau caché avec `verifier-copie.ps1`, au nom d'un autre agent que celui de
  l'utilisateur (`CLAUDE.md`). Violation : onglets ouverts chez l'utilisateur.

## Options
Lecture du code faite avant de choisir : le geste DCA lit déjà le flux (`EcrivainComptesAnnuels.cs:1055-1070`) ; RIG v2
délègue tout à un service externe (`BatchIA\CommunicationIA.cs:216-300`, seuls `PJ*.pdf`, ligne 234) ; la réponse actuelle
du service donne déjà valeur trouvée / attendue et une explication, mais sans phrase vérifiable ni « je ne sais pas ».

| Option | Idée | Impact | Effort |
|---|---|---|---|
| A. Réparer RIG v2 | envoyer toutes les pièces, ne plus échouer en silence, corriger les pires contrôles | moyen : invérifiable | faible |
| **B. Deux étages dans la V3 + mesure continue** | règles sans IA, IA qui cite et peut dire « je ne sais pas », avis greffier enregistrés, banc qui refuse une régression | **haut** | élevé |
| C. Un modèle récent lit tout | un appel par dossier, tout le PDF | moyen : aussi invérifiable qu'aujourd'hui | moyen |
| D. Brancher la V3 sur le service actuel | rapatrier `DMTDCA_JSON_IA` et l'afficher | faible : reprend le défaut | faible |

Cas non couvert par A, C et D : la preuve vérifiable d'un verdict. Seule B le couvre.

Décision: **B**, recommandée dans ce fil et demandée comme « le truc parfait ». La sortie de D (relire `DMTDCA_JSON_IA`)
est gardée comme score de départ du banc.

## Limites connues à la clôture du plan
Relevées par le chef du plan (mesure `dca-1.9.0` du 19/12/2026 sur RIG_DEV, `docs/analyse-dca/fiabilite.md`), acceptées par
l'utilisateur comme limites de données : le plan se clôt avec elles, sans les masquer.

- **Aucun dépôt « Prêt à valider »** sur les 167 dépôts mesurés. Le premier frein est la signature : le détecteur local est
  réglé au seuil 0,90 pour ne faire AUCUNE fausse détection sur les pages de bilan, et ne trouve alors la signature que sur
  3 procès-verbaux sur 122 (`docs/analyse-dca/signature-calibrage.md`). Le régler plus finement demande 43 pages marquées à
  la main (signée ou non).
- **Le « zéro défaut laissé passer » n'est prouvé que sur 3 dépôts réclamés** dont les pièces sont lues (1 défaut
  vérifiable). Les pièces des dépôts validés plus anciens sont archivées dans Vidiged, base DEPOT du greffe (35 521 dépôts
  depuis 2024 sur RIG_DEV), qui n'est pas déclarée pour le dev ; les dépôts réclamés ou refusés ne sont pas archivés et
  manquent au partage de dev. Élargir le banc demande un accès en lecture à ces pièces.
- **Lecture par IA fermée** : aucune pièce ne sort du poste ; les contrôles que le code ne tranche pas restent « je ne sais
  pas » et partent au greffier.
- **6 contrôles de RIG v2 absents** (`fiabilite.md`, section « Les contrôles de RIG v2 que le moteur V3 ne fait pas ») :
  cohérence titre / intitulé, type de document, pièces fusionnées, rapport du commissaire aux comptes complet — lecture
  de la pièce nécessaire — ; fichier trop volumineux et présence d'un grand livre — rendus par RIG v2 sur 1 et 2 dépôts
  seulement, aucun tranché par un greffier : non mesurables.
- **41 dépôts « impossibles »** sur la copie de dev : leurs pièces ne sont pas sur le partage.
- **Le banc `AnalyseDcaStockageCheck` est instable quand d'autres travaux tournent** — cause trouvée le 19/12/2026 : son
  contrôle « aucune table v2.* n'a bougé » compare les 827 tables v2 ENTIÈRES de la copie de dev partagée
  (127.0.0.1,14330) avant et après l'analyse, pendant que d'autres agents y écrivent (passage de 12 h 47 : AFFAIRE,
  ARRIVEE, COMMANDE_WEB, DEMANDE, DEMANDE_EDITION… changées, aucune lue par l'analyse) ; et, serveur chargé, la création
  de sa base jetable dépasse son délai (`Base/BaseJetable.cs:100`). Seul, sur un serveur calme, il est vert. Pour le
  rendre sûr : comparer les seules lignes que l'analyse lit (le flux, sa demande, le dossier et ses exercices), ou jouer
  l'analyse sur une copie jetable.
- Hors du travail DCA : `SocleSupervisionCheck` reste rouge pour 2 sites hors plan (`EcrivainEcran.cs:561`,
  `AutomateCommandesWeb.cs:225`).

## Confiance
| Affirmation | Statut | Reçu |
|---|---|---|
| RIG v2 envoie seulement les `PJ*.pdf`, le JSON INPI et le Kbis à un service externe | VÉRIFIÉE | `CommunicationIA.cs:216-300` lu ce jour |
| L'avis du greffier part vers Tally | VÉRIFIÉE | `OPE_AVIS_USER.cs:24`, lu dans ce fil |
| 422 analyses sur RIG_DEV, 13 en erreur dont 10 « aucune pièce PJ » | VÉRIFIÉE | requêtes `sql_query` RIG_DEV, ce fil |
| 21 161 DCADEMAT validés et 259 réclamés depuis 2025 sur RIG_DEV | VÉRIFIÉE | `sql_query` RIG_DEV, 18/12/2026 |
| Colonnes `DMTDCA_JSON_IA`, `DMTDCA_ETAT_TRAITEMENT_IA`, `DMTDCA_XMLT` existent | VÉRIFIÉE | `sys.columns` de `DEMAT_DCA` sur RIG_DEV |
| Forme de `DMTDCA_JSON_IA` (validations id / resultat / explication / valeurs) | VÉRIFIÉE | flux 89220 lu sur RIG_DEV |
| Le serveur V3 lit `v2.DEMAT_DCA` | VÉRIFIÉE | `EcrivainComptesAnnuels.cs:1062-1065` |
| Un module serveur est découvert sans liste | VÉRIFIÉE | `Serveur\IModuleServeur.cs:4-9`, `ServeurRig.cs:65-70` |
| Migrations `SOC-0xx` en schéma `soc` | VÉRIFIÉE | `Base\migrations\SOC-025_categorie_ged_fonction.sql` |
| `tests.ps1` lance tout `tests\*.csproj` | VÉRIFIÉE | `tests.ps1:23-24` |
| PDFsharp présent, aucune bibliothèque de lecture de texte PDF | VÉRIFIÉE | `RigV3.Serveur.csproj:37`, grep du dépôt |
| Chemin des pièces = registre, défaut `INTEGRATION_BILANS_DEMAT$` | VÉRIFIÉE | `RigGreffe.cs:1712-1735` |
| PDF joignables depuis le dev | NON VÉRIFIÉE | hypothèse + risque, tranchée au lot 2 |
| Décision greffier lisible par motif d'événement | NON VÉRIFIÉE | hypothèse + risque, tranchée au lot 6 |
| Version de PdfPig | NON VÉRIFIÉE | prise sur nuget.org au lot 2 |
