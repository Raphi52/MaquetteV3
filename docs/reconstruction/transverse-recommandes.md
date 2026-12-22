<!-- fix-ok: notice écrite en plusieurs temps (compte des contrôles du banc, captures de l'écran, écarts relevés en relisant les PDF, suite complète) : aucune correction de code n'y est cachée -->
# Lettres recommandées : saisie et imprimé, bordereau, retour, NPAI (TRA-009 à TRA-012)

Lot 8 du plan « Reconstruction de RIG — phase 3 » (plan-78e3a1ea, 20/12/2026, fil chef conv-892). Stories TRA-009 (saisir une lettre
recommandée et l'éditer sur l'imprimé de La Poste), TRA-010 (éditer le bordereau des lettres recommandées à remettre à La Poste), TRA-011
(enregistrer le retour d'une lettre recommandée) et TRA-012 (traiter un courrier revenu parce que le destinataire n'habite plus à l'adresse)
de `R\carnet\socle-transverse.json`.

> **Le carnet n'est pas sur ce poste** (décision du chef : ne plus le chercher). Les critères cités par le banc (`TRA-009 CA01` à `CA07`,
> `TRA-010 CA01` à `CA05`, `TRA-011 CA01` à `CA04`, `TRA-012 CA01` à `CA06`) sont numérotés par ce lot d'après le comportement de RIG v2
> décrit ici : **à recaler sur les CAxx du carnet**. La mesure `avancement_carnet.py --fichier socle-transverse.json --reste` reste à jouer
> sur un poste qui a le carnet.

## Ce qui existait, ce qui est fait

| Story | Avant ce lot | Ce lot |
|---|---|---|
| TRA-009 | Les règles de PROC_JLR avaient été reprises par un écran de la V3 (lot 13 du plan « RIG v3 100 % fonctionnel »), **retiré le 03/12/2026 avec son code** (4beff5fb). Aucun imprimé n'était produit. Le numéro NUM-017 existait (`NumerosSpeciaux`, `EditionsRcsV2.NumeroLrarAsync`) | Règles récupérées par `git show 4beff5fb^:…EcrivainLettresRecommandees.cs` dans le socle (`Serveur\Socle\Recommandes\LettresRecommandees.cs`), numéro NUM-017 par exemplaire, **imprimé La Poste produit par le moteur commun du lot 1** |
| TRA-010 | Le document existait côté origin : `Serveur\Socle\Editions\BordereauLrar.cs` (maquette BordLRAR.rpt refaite en PDF, `GET /editions/{greffe}/bordereau-lrar/{groupe}`) | Repris **tel quel** (décision du chef du 20/12) : ce lot ajoute le choix des plis du jour, les contrôles de RIG v2 et le geste qui range le bordereau (`BordereauxRecommandes.cs`) |
| TRA-011 | `EcrivainRetoursLrar.cs` (écran « Retours LRAR », PROC_RETOURLRAR) et, côté origin, les statuts La Poste des LRAR Premium (`Serveur\Socle\Echanges\LrarRetours.cs`) | Aucune règle recopiée : la route du socle joue **le même écrivain** ; prouvé par CAxx |
| TRA-012 | L'écran PROC_TRAITEMENTNPAI de la V3 (lot 16) ne savait qu'annuler une action restée en cours ; retiré le 03/12 | Le **traitement** : retrouver le courrier revenu, « Enregistrement du NPAI », « LRAR au siège » (`CourriersRevenus.cs`) |

Écran « à maquetter » : aucun écran généré proche n'existait dans `Pont\EcransGeneres` (PROC_JLR, PROC_BORDLR et PROC_TRAITEMENTNPAI sont dans
les `Retires` de `Pont\MenuAccueil.cs` ; « Retours LRAR » ne fait que le retour). L'écran NEUF **« Lettres recommandées »** (`PROC_RECOMMANDES`,
menu « Suivis », à côté de « Retours LRAR ») réunit les quatre gestes sans ressusciter les écrans retirés.

## Où est le code

| Quoi | Fichier |
|---|---|
| Contrat (routes, fonctions V2, saisies, vues) | `Contrats\Socle\Recommandes.cs` |
| Routes | `Serveur\Socle\Recommandes\ModuleRecommandes.cs` |
| TRA-009 saisie, numéro, imprimé ; liste du jour | `Serveur\Socle\Recommandes\LettresRecommandees.cs` |
| TRA-010 plis du jour, bordereau rangé | `Serveur\Socle\Recommandes\BordereauxRecommandes.cs` (document : `Serveur\Socle\Editions\BordereauLrar.cs`, origin, inchangé) |
| TRA-011 retour | `Serveur\Socle\EcransGeneres\EcrivainRetoursLrar.cs` (inchangé), joué par `ModuleRecommandes` |
| TRA-012 courriers revenus | `Serveur\Socle\Recommandes\CourriersRevenus.cs` |
| Écran | `Pont\EcranRecommandes.cs`, `web\src\ecrans\EcranRecommandes.tsx` (+ `.test.tsx`) ; `Pont\MenuAccueil.cs`, `Pont\CatalogueEcrans.cs`, `web\src\plan\Aiguillage.tsx` |
| Banc | `tests\TransverseRecommandesCheck` (vraies maquettes La Poste de RIG_DEV dans `Maquettes\`) ; sonde `tests\ParcoursCompletCheck\Sondes\Recommandes.cs` |

Deux retouches hors du dossier du lot, nécessaires : `EditionsRcsV2.NumeroLrarAsync` prend `avecAccuse` (la lettre simple : série LRN, ligne
LRAR_INFOS « LR » ; défaut inchangé pour ses appelants) ; `ModuleEcransGeneres.Courriels` passe de `private` à `internal` (la route du retour
envoie le courriel à la hotline comme l'écran « Retours LRAR », sans copier l'envoi). `tests\MenuGestesCheck` range `PROC_RECOMMANDES` parmi les
écrans neufs sans fiche V2 ; `web\src\accueil\IconeMenu.tsx` lui donne son icône de menu (« enveloppe », exigée pour chaque écran du menu) ;
`web\src\plan\PanneauxVues.test.tsx` déclare sa lecture au faux pont qui monte chaque écran dans chaque thème.

## Routes (base V3 du greffe, agent admis, fonction de RIG v2)

| Route | Fonction V2 | Ce qu'elle fait |
|---|---|---|
| `GET /socle/greffes/{greffe}/recommandes?jour=` | — (lecture) | Les lettres recommandées créées ce jour-là (LRAR_INFOS LRAR ou LR), toutes origines : numéro, demande, imprimé, retour |
| `POST /socle/greffes/{greffe}/recommandes` | `JLR` « Éditer un LR ou LRAR » | TRA-009 : la saisie, les numéros, les imprimés |
| `POST …/recommandes/bordereau` | `BORDLR` « Edition bordereau LR » | TRA-010 : le bordereau du jour (ou des plis cochés) |
| `POST …/recommandes/retour` | `RETOURLRAR` « Retour LRAR » | TRA-011 : le retour, par `EcrivainRetoursLrar` |
| `GET …/recommandes/npai/{courrier}` | `NPAI` « NPAI : Traitement des courriers NPAI » | TRA-012 : le courrier revenu, par n° de demande ou de recommandé |
| `POST …/recommandes/npai` | `NPAI` | TRA-012 : l'action menée |

Les codes de fonction sont ceux de la copie de dev (`soc.Fonction`, lus le 20/12/2026). Chaque geste s'écrit dans une transaction et va au
journal des gestes (écrans `PROC_JLR`, `PROC_BORDLRAR`, `Retours LRAR`, `PROC_TRAITEMENTNPAI`) ; un refus n'écrit rien et ne consomme aucun numéro.
Décision du lot 20 (gestes génériques) : ce lot n'ajoute aucun `IEcrivainEcran` ; ses routes vérifient chacune leur fonction.

## Règles de RIG v2 reprises, et leurs critères

### TRA-009 — saisir une lettre recommandée et l'éditer sur l'imprimé de La Poste (PROC_JLR, `proc_jlr.md`, Détail OPE)

| Critère | Règle | Source V2 |
|---|---|---|
| CA01 | La saisie crée la demande du processus JLR, validée ; par exemplaire, une édition du paramètre JLRAR (ou JLR), source `DEMANDE` = la demande, destinataire, bloc adresse (« \| » entre les lignes), libellé source « désignation n-i », mode d'envoi 8 (0 pour la lettre simple) ; le numéro de NUM-017 (LRARN, année 2000, « 2C », clé de La Poste) et sa ligne LRAR_INFOS | `OPE_LRAR.cs:36-56`, `OPE_LR.cs:47-67`, `DemandeEdition.cs:1163-1199` ; RIG_DEV : 6 057 éditions JLR (3801_JLRAR mode 8, 3801_JLR mode 0) |
| CA02 | L'imprimé est produit par le moteur commun (document dans la GED, flux EDIT_LRAR rangé, phase « prête à imprimer ») ; le PDF de la vraie maquette 3801_JLRAR porte le numéro, le destinataire, son adresse, l'expéditeur | `PlugIn_G_FUSION_RIG` ; maquettes 3801_JLRAR / 3801_JLR de RIG_DEV (champs `LRAR-LRAR-num LRAR`, `-code barre`, `-reference 1..4`, `DesignationDestinataire`, `AdresseDestinataire`, `AdresseMin`) |
| CA03 | « Vous devez saisir au moins un recommandé » ; « Saisie désignation » / « Saisie adresse » sur le champ du destinataire ; 3 lignes d'adresse au plus ; 20 destinataires au plus ; rien d'écrit | `PROC_JLR.cs:50-63`, `OPE_LR.cs:68-79`, `OPE_LR.Designer.cs:85,116` |
| CA04 | Plusieurs destinataires et exemplaires (vide ou 0 → 1) : un numéro et un imprimé par exemplaire ; un destinataire vide ne compte pas | `OPE_LR.cs:26-30, 48-62` |
| CA05 | La lettre simple : série LRN (« 2D »), LRAR_INFOS « LR », maquette 3801_JLR ; plage de LR non commandée (compteur LRN qui commence à 1) : « Impossible vous n'avez pas commandé de plage de LR », la LRAR reste saisissable | `PROC_JLR.cs:31-44`, `OPE_LR.Designer.cs:106` |
| CA06 | Sans la fonction JLR : 403 ; paramètre JLRAR absent : refus dit (RIG v2 n'éditait rien sans le dire) | `proc_jlr.md:293-297` |
| CA07 | Un imprimé qui ne se produit pas refuse la saisie entière (ni demande, ni numéro) ; la saisie va au journal (créée, puis produite) | moteur commun |

### TRA-010 — le bordereau des lettres recommandées à remettre à La Poste (PROC_BORDLRAR, PROC_BORDLR)

| Critère | Règle | Source V2 |
|---|---|---|
| CA01 | Les plis du jour avec accusé de réception (LRARI_TYPE « LRAR », pas résumés) : émis ce jour-là par RIG v2 (DMNED_DATE_PRE_EMISSION) et, écart ci-dessous, produits ce jour-là par la V3 ; ni lettre simple, ni pli d'un autre jour. Le PDF : l'en-tête de La Poste, l'expéditeur (INFO_GREFFE.LRAR_*), chaque pli, le nombre de lettres déclarées | `MetierProcBordlrar.cs:226-250`, `BordereauLrar.cs` |
| CA02 | Les plis cochés seulement (la grille de PROC_BORDLRAR, tout coché par défaut) | `OPE_BORDLRAR_RESULTAT.cs:48, 112-125` |
| CA03 | « Validation inutile vous n'avez rien a éditer. Cliquez sur le bouton Quitter. » ; 1 000 plis : « Impossible  de lancer l'édition nombre de recommandé supérieur à 1000. » ; 999 plis passent (67 pages de 15) | `PROC_BORDLR.cs:60-65` |
| CA04 | L'édition BORD_LRAR (maquette BORDLRAR_LOT2) porte le PDF rangé dans la GED, phase « prête à imprimer » ; le journal garde la liste des plis | `CreateDemandeEditionByParametreGeneration` |
| CA05 | Sans la fonction BORDLR : 403 ; paramètre BORD_LRAR absent : refus, rien d'écrit | `DemandeEdition.cs:2580-2584` |

### TRA-011 — le retour d'une lettre recommandée (PROC_RETOURLRAR)

| Critère | Règle | Source V2 |
|---|---|---|
| CA01 | Le numéro scanné (espaces compris) reçoit sa modalité et sa date ; la liste du jour dit « Reçu le … » | `OPE_RETOURLRAR_RECEPTION.cs:105-157, 790-842` |
| CA02 | Retour NPAI ; « Pli non envoyé » (modalité pas à gérer) : l'édition repart en file d'émission | `:825-835` ; PARAM_LRAR_INFOS de RIG_DEV |
| CA03 | « Veuillez saisir le numéro du recommandé » ; « Si vous n'avez pas de date renseignée, il faut cocher la case 'Date non renseignée'. » ; « Ce code à barre n'est pas reconnu dans base de données du greffe. » ; rien d'écrit | `:107-110, 133, 155` |
| CA04 | Un retour déjà saisi se corrige (« date réception mise à jour ») ; sans la fonction RETOURLRAR : 403 | `:899-984` |

Les autres règles du retour (futur lié d'une IP, AR d'opposition, surveillance RNSURV, courriel à la hotline) sont celles de
`EcrivainRetoursLrar.cs`, déjà prouvées par `EcransGeneresBaseCheck` (jeu PROC_RETOURLRAR) ; la route du socle les joue telles quelles.

### TRA-012 — le courrier revenu « n'habite pas à l'adresse indiquée » (PROC_TraitementNpai)

| Critère | Règle | Source V2 |
|---|---|---|
| CA01 | Le courrier se retrouve par sa demande ou par son recommandé ; la formalité (« Demande n°X (date) nom », « Processus CODE - libellé »), le dossier, le siège, les actions | `FrmProcTraitementNpai.cs:349-457` |
| CA02 | « Enregistrement du NPAI » : la demande NPAI validée du dossier (« NPAI de la demande n°: X - désignation », n° de gestion, `typeNPAI=Enreg`, l'action RCS reprise), la demande flashée notée « Enreg=id » | `:976-1001, 1507-1526, 2152-2181` |
| CA03 | Déjà traité : « Traitement NPAI déja effectué : <action> - demande n° X (date) », aucune action | `:426-452` |
| CA04 | « LRAR au siège » : la demande NPAI « NPAI - LRAR - désignation », une lettre avec AR au siège (NUM-017), son imprimé produit et relu | `:1255-1268, 1528-1637` |
| CA05 | Aucune action sans dossier RCS, sur un dossier radié ou cessé ; pas de renvoi au siège sans adresse ; action non reprise refusée ; sans la fonction NPAI : 403 | `:570-692` |
| CA06 | De bout en bout : saisie, bordereau, retour NPAI de la lettre, traitement du courrier revenu, chaque geste au journal à son écran | — |

## Écarts code ↔ métier (à valider)

- **Le bordereau prend aussi les plis dont la V3 a produit l'imprimé ce jour-là** sans qu'ils aient été émis (DMNED_DATE_PRE_EMISSION vide) :
  RIG v2 ne prend que les plis émis. La V3 n'imprime pas encore (lot 13) : sans cela, un recommandé saisi dans la V3 n'irait sur aucun bordereau.
- **Le bordereau ne sort pas du moteur du lot 1** (règle 8 du plan) : BORD_LRAR est un état Crystal, que le moteur commun ne produit pas, et le
  chef a décidé de reprendre `BordereauLrar.cs` d'origin sans le refaire (décision du 20/12 ; lot 22 : « n'en retirez ni ne raccordez aucun »).
  L'imprimé du recommandé, lui, sort du moteur commun.
- Le bordereau des lettres **simples** (BORD_LR) n'est pas repris : le document d'origin n'imprime que l'avec-AR (12 lettres simples PROC_JLR
  dans RIG_DEV contre 6 045 avec AR).
- L'imprimé : les références 2 à 5 sont vides (le flux EDIT_LRAR de RIG v2 les tire de l'affaire d'un événement de procédure, `FluxLrar.cs` ;
  une lettre de PROC_JLR n'en a pas). Le **code-barre** est écrit en caractères Code 128 comme RIG v2 ; le rendu PDF n'a pas la police code-barre
  du poste : la page le montre en lettres (« Ñ2CÌ#OG} CÍ0mÓ »), le numéro en clair reste lisible au-dessus. Le rendu du moteur commun
  place la fin de la maquette (l'adresse du greffe de l'avis de réception et la référence 1, les initiales de l'agent) sur une **deuxième page** :
  l'imprimé La Poste est un formulaire pré-imprimé d'une page, sa mise en page exacte reste à régler dans le moteur du lot 1 (`RenduPdf.cs`),
  hors de ce lot.
- NPAI : la V3 propose « Enregistrement » et « LRAR au siège » à tout dossier vivant ; RIG v2 les filtre selon la surveillance du courrier
  (TYPE_DOCUMENTS_SURVEILLANCE, NPAI_R1_* / NPAI_R2_* selon l'état de la relance). Le renvoi en LRAR produit l'imprimé LRAR La Poste ; RIG v2
  éditait l'imprimé RCS du lot 1 (ILRAR_2_IMP), un courrier d'accompagnement (CNPAI_2_IMP) et une copie de la relance, non produits ici.
  Non repris : la lettre simple aux dirigeants (DiriLS), la mention et la radiation d'office (SiegeMof, SiegeRof), le flash du code DataMatrix.
- La demande NPAI créée par le socle (`DemandesDuGreffe.CreerAsync` → `CreationV2.CreerDemandeAsync`, `CreationV2.cs:411-416`) ne porte pas de
  date de validation même validée ; `CourriersRevenus` la pose (comme `Cloturer("V")` de RIG v2), sans quoi « déjà traité » s'affiche sans date.
  **Défaut signalé** du socle commun (tous ses appelants à l'état « V » sont concernés), non corrigé ici : hors du périmètre du lot.
- `BordereauLrar.cs` (origin) : une raison sociale de plus de ~35 caractères déborde sur la case « Client » (celle de RIG_DEV, 30 caractères,
  tient). Signalé, non corrigé.
- Recopie V3 → V2 : les demandes, éditions et LRAR_INFOS écrites par ces gestes sont des tables v2.* que la recopie ne porte pas (décision du
  lot 10) : dans un greffe en coexistence, RIG v2 ne les voit pas.

## Preuves

- `.\tests.ps1 TransverseRecommandes` : vert (code 0), 35 contrôles sur une base jetable du SQL de dev (vraies maquettes La Poste de RIG_DEV).
- Contre-épreuves (20/12/2026), défaut réinjecté puis retiré :
  - la lettre simple numérotée dans la série des LRAR (`NumeroLrarAsync(geste, ct)` sans `avecAccuse`) : **rouge** TRA-009 CA05 (et TRA-010
    CA01 : la lettre passée en LRAR monte sur le bordereau) ;
  - le bordereau sans les plis produits par la V3 (`OR (1 = 0 …)`) : **rouge** TRA-010 CA01, CA02, CA04.
- PDF relus : `TransverseRecommandesCheck.exe --pdf <dossier>` écrit l'imprimé LRAR, l'imprimé LR, le bordereau et la lettre du renvoi NPAI.
- `web\src\ecrans\EcranRecommandes.test.tsx` : la liste, l'envoi de la saisie, le refus sous son champ, la démonstration.
- Sonde du parcours complet `Sondes\Recommandes.cs` : un retour de pli par le pont, relu dans la liste du jour ; jumeau refusé sans date.
- L'écran dans l'application de la copie, sur les données de dev (bureau caché, `verifier-copie.ps1 -Compte arthur.lepley -Theme clair|sombre`),
  ouvert par le menu « Suivis » › « Lettres recommandées », jour du 23/12/2025 (2 LRAR de la copie de dev, « Reçu le 26/01/2026 ») :
  `captures\tra-009-012-recommandes-clair.png` (panneau « Saisir une lettre ») et `captures\tra-009-012-recommandes-sombre.png` (« Retour d'un
  pli »). À la largeur de la fenêtre cachée, le panneau de gauche se replie dans « Filtres » (comportement commun des listes).
- `.\compiler.ps1` : 0. `.\tests.ps1` complet (20/12/2026, 102 bancs) : 16 rouges, **aucun de ce lot** après les corrections de la sonde et des
  deux tests web — ActualitesCheck, CommandesWebCheck (rejoué rouge à l'identique sur une copie propre du commit de départ `843e4daa`),
  CopieCheck (SQL-DEV injoignable), CouvertureV2Check (inventaire V2), EchangesCheck (l'oracle V2 ne compile plus : sources de RigApplication),
  EcransMainBaseCheck (commandes web), EditionsCheck (banc d'origin), GedCheck, SaisieCheck, SimuEdiCheck (ne compilent plus, connu),
  NumerotationSeriesCheck, ParcoursCompletCheck (27 écrans hors lot ; la sonde `PROC_RECOMMANDES` est verte), SocleIdentiteCheck,
  SoclePassageCheck, SocleSupervisionCheck — tous déjà nommés au plan. WebVitest, rouge au premier passage (icône et faux pont de l'écran neuf),
  rejoué vert (2 130 tests).

## Ce qui ne se fait pas depuis ce poste

- La mesure `avancement_carnet.py` (carnet absent).
- L'impression réelle des imprimés et du bordereau, et la remise à La Poste.

## Lot 30 (22/12/2026) : TRA-010 CA01 rouge depuis REF-001 — cause et correction

- **Symptôme.** TRA-010 CA01 (« le PDF relu : l'en-tête de La Poste, l'expéditeur et le n° Coclico du greffe… ») est rouge sur main depuis la
  fusion `3d530dcb` (lot 29 : REF-001, commit d'origin `114904f0`), vert sur `e67b938f`. Rejoué dans la copie du lot 30 : seul échec du banc.
- **Cause** (diff `e67b938f..3d530dcb`, `Serveur\Socle\Editions\GreffeEditions.cs`) : `CodeGreffeAsync` et `ExpediteurAsync` lisent désormais
  `ref.InformationGreffe` (raison sociale, site de dépôt, n° Coclico, compte de suivi), `ref.Greffe` et `ref.TypeVoie` (adresse), et plus
  `v2.INFO_GREFFE`, `v2.CODE_GREFFE`, `v2.TYPE_VOIE`. Le code suit le changement voulu de REF-001 ; c'est le jeu du banc qui le précédait : il ne
  remplissait que les tables `v2.*`, `ref.*` restait vide, l'expéditeur sortait vide sur le bordereau.
- **Correction (banc seul, critère inchangé).** Le jeu garde ses lignes V2 et les fait passer par le **vrai import** :
  `tests\Communs\ImportReferentiels.cs` (nouveau, partagé avec TransverseAccueilCheck) pose sous `dbo` de la base jetable, qui sert de base
  RIG v2, les tables `TYPE_GREFFE`, `TYPE_VOIE`, `CODE_GREFFE`, `INFO_GREFFE` avec toutes les colonnes de leur règle, puis lance
  `MoteurImport.ImporterAsync` avec les règles de `ReglesReferentiels.cs` limitées à ces quatre tables (contrôle des écarts compris). Le banc
  prouve ainsi la chaîne v2 → import → `ref` → bordereau. Ensuite `v2.INFO_GREFFE` et `v2.TYPE_VOIE` sont retirées : la V3 ne les lit plus,
  un code qui y reviendrait perdrait l'expéditeur. `v2.CODE_GREFFE` et `v2.TYPE_GREFFE` restent, car `DonneesEdition.cs:127` les lit encore.
- **Preuves** (copie partie d'origin/main `e84b2072`, main `babaf401` fusionné) : `.\tests.ps1 TransverseRecommandesCheck` rouge avant (1 échec,
  TRA-010 CA01), vert après (code 0). Contre-épreuves, défaut réinjecté puis retiré (fichier revenu sans différence) :
  - n° Coclico lu vide dans `ExpediteurAsync` : **rouge** TRA-010 CA01 ;
  - règle d'import qui verse `LRAR_NUM_COCLICO` dans `LrNumeroCompteSuivi` : **rouge** TRA-010 CA01 (la chaîne passe bien par l'import) ;
  - `ExpediteurAsync` revenu à `v2.INFO_GREFFE` : **rouge** TRA-010 CA01 à CA05 et TRA-012 CA06.
  `.\compiler.ps1` : 0 ; `.\tests.ps1 TransverseAccueilCheck` et `TransverseReglagesCheck` : 0.
- **Limite mesurée du contrôle.** Échanger le n° Coclico et le n° de compte de suivi dans `ExpediteurAsync` ne le fait **pas** rougir : les deux
  numéros sont imprimés sur le bordereau, et le contrôle cherche « 0000123456 » dans toute la page. Le resserrer demande de lire la case
  « Coclico » par sa position (comme le nombre de lettres déclarées).
- **À signaler, hors de ce lot.** `Serveur\Socle\Editions\DonneesEdition.cs:127-132` (les champs du greffe dans les documents) et
  `Serveur\Socle\Reglages\DescriptionGreffe.cs:85-105` (TRA-025) lisent encore `v2.CODE_GREFFE`, `v2.TYPE_GREFFE`, `v2.INFO_GREFFE` : sans ces
  copies, ils rendront vide sans erreur (garde `TableAsync`).
- **Les 12 commits d'origin du 21-22/12** (modèle cible, `Outils\Reecriture`, procédures collectives, import durci), présents dans la copie : les
  trois bancs ci-dessus sont verts avec eux. Rouge vu en route : `CouvertureV2Check` (3 échecs : `ecrans.md` 33 codes PROC_, `traitements.md`
  EdiRsm et EdiSerpent, `editions.md` 77 maquettes absents de l'inventaire). Il ne vient pas d'eux : ils ne touchent que `dependances-v2.md`,
  dont tous les contrôles sont verts ; les manques viennent des sources V2 (`D:\RigApplication` sur `Development` `4a5836d42`, et non sur
  Release/2026.6.2). Le reste de la suite n'a pas été rejoué (plus de 2 h).
