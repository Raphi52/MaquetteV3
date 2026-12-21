# Répétition du jour J sans la base V2

Quatre répétitions, la plus récente d'abord. Le résumé et la liste de ce qui casse sont dans `README.md` ; ici, le déroulé, les commandes et
les chiffres lus.

# Passe 4 — 21/12/2026, 12:07 → 12:55 (lot 6 du plan-e7d4ca9f, fil conv-3040) : la V3 coupée de la V2, catalogue compris

Pour la première fois, **les trois gestes de la coupure** sur une copie à part : base V2 de la copie **hors ligne**, `Base/v2/coupure.sql`
joué, **`soc.Greffe.BaseV2` du greffe 3801 vidé** dans la base commune de la copie, **comparaison de nuit arrêtée**. Puis le serveur et
l'application de la copie (`verifier-copie.ps1`, agent ADMINISTRATEUR, port 5102), un balayage, le parcours complet et le banc SansV2.
Code de `main` au départ (`ab86a810`, lots 1 et 2 de la passe 4 compris). Le SQL partagé (14330) n'a été que lu (source du transfert).

## En bref

| Étape | Commande | Code | Résultat lu |
|---|---|---|---|
| Compilation | `.\compiler.ps1` | **0** | application, serveur, écrans React |
| SQL jetable | `docker run … -e MSSQL_COLLATION=French_CI_AS -e TZ=Europe/Paris -p 127.0.0.1:14346:1433 --name rigv3-sql-lot6-e7d4 …2022-latest` | 0 | relu avant chaque geste : `@@SERVERNAME = 0ef890043dc6`, French_CI_AS, SQL 2022 CU28, heure de Paris ; le script d'accès refuse tout autre serveur |
| Transfert | `RigV3.Repetition donnees-dev --source "…14330;Database=rigv3_rep_RIGDEV_20261201_195429;…ApplicationIntent=ReadOnly" --max-lignes 100000000 --fichier … --rapport …` (12:07 → 12:22) | **0** | copie 359,7 s, 860 tables, 0 anomalie ; transfert 516,9 s, 859 tables dont 367 provisoires ; contrôle : 286 967 lignes, **0 écart, 0 orphelin** ; `soc.Greffe.Serveur = 127.0.0.1,14346` (pas 14330) |
| Témoin, base V2 **en ligne** | `verifier-copie.ps1 -Compte ADMINISTRATEUR` puis balayage | 0 | 277 appels : 195 × 200, 6 × 400, 4 × 403, 1 × 404, 69 × 405, 2 × 409, **0 × 500** |
| `coupure.sql`, base V2 encore en ligne | `coupure.sql -v BaseV2=… BaseV3=… CodeGreffe=3801` | **1** | refus **51024** « la base V2 … est encore en ligne » : le garde-fou du lot 2 tient |
| Base V2 hors ligne (12:28:31) | `ALTER DATABASE … SET OFFLINE WITH ROLLBACK IMMEDIATE` | 0 | relu `OFFLINE` ; base V3 et commune `ONLINE` |
| `coupure.sql` | même commande | **0** | « n'a pas (ou plus) de pont vers la V2 ; rien à faire » : la copie n'est pas en bêta, aucun déclencheur de `pont-v3.sql` (0 objet avant, 0 après) |
| Catalogue (12:28:38) | `UPDATE soc.Greffe SET BaseV2 = '' … WHERE CodeGreffe = '3801'` (base commune de la copie) | 0 | fiche relue `3801 \| 127.0.0.1,14346 \| [] \| …_v3_…` ; `soc.GreffeHistorique` : ligne « M repetition-lot6 [] » |
| Comparaison de nuit arrêtée | `Recopie:ComparaisonHeure = Recopie:OuvertureHeure = 06:00` au démarrage du serveur | — | aucune heure due : rien déposé (aucun interrupteur par greffe n'existe, ci-dessous) |
| Serveur et application, **V2 coupée** | `verifier-copie.ps1 -Compte ADMINISTRATEUR -Fil conv-3040 -Capture …` | **0** | serveur `http://127.0.0.1:5102` ; capture lue (ci-dessous) |
| Balayage, V2 coupée | 149 écrans générés + 128 routes (liste de la passe 3) | — | **277 appels, mêmes 277 statuts que le témoin**, **0 × 500** ; sondes : scanners 200, recherche nationale (greffes, « SARL ») 200, historique 400, retour 409, supervision 403 — identiques au témoin |
| Journal d'erreurs (`soc.ErreurTechnique`) | lu après chaque passage | — | 4 lignes, les mêmes deux fois : version non contrôlée (dev) et une route mal formée du balayage (`/clients/enregistrer`) ; **aucune ne cite la base V2** |
| Banc SansV2 | `.\tests.ps1 SansV2`, `RIGV3_SQL` = le conteneur | **0** | VERT, 45 s |
| Parcours complet | `.\tests.ps1 ParcoursComplet -Detail`, `RIGV3_SQL` = le conteneur (12:38 → 12:43) | 1 | **165 / 193** ; les 27 rouges de la passe 3, plus **PROC_SURVIP** (500, cause ci-dessous, **pas la V2**) |
| Fin | `verifier-copie.ps1 -Fermer` (× 2), `donnees-dev.ps1 -Arreter -Port 5103`, `docker rm -f rigv3-sql-lot6-e7d4` | 0 | aucun serveur du lot sur 5102 ni 5103 ; conteneur supprimé |

**Capture, V2 coupée** (`%TEMP%\lot6e7d4\capture-coupe.png`, lue) : l'accueil du greffe 3801, rempli depuis la base V3 — « 35 dossiers
attendent », Délais à tenir 6, Ordonnances à signer 33 (COSTA ALBANO, La SAS EASY PREST…), Actualités 1, Audiences « Contentieux général,
18 févr. » ; barre des modules complète (Formalités 2, DCA 21, DAS 10).

## Ce qui casse sans la V2

Aucun écran ni aucune route du balayage ne rend 500. Le parcours complet a un seul nouveau 500, sans lien avec la V2. Mais vider le
nom de la base V2 dans le catalogue fait apparaître **deux défauts de la coupure** et un outil de dev qui bute :

1. **Vider `soc.Greffe.BaseV2` ne marche que pour un greffe par instance SQL.** La colonne est `NOT NULL` et unique par serveur
   (`UQ_Greffe_BaseV2 UNIQUE (Serveur, BaseV2)`, `Base/migrations/SOC-007_catalogue.sql:22` et `:39`). Mesuré sur la commune de la copie,
   dans une transaction annulée : un second greffe sur la même instance, vidé à son tour, lève **2627 « Violation of UNIQUE KEY constraint
   'UQ_Greffe_BaseV2' … (127.0.0.1,14346, ) »**. Au jour J, SQL-PROD\PROD porte plusieurs greffes : la coupure du deuxième échouerait.
   Il faut une autre marque de « V2 coupée » : `BaseV2` nullable avec un index unique filtré, ou un état à part. C'est une migration
   neuve, hors des fichiers de ce lot.
2. **La comparaison de nuit n'a pas d'arrêt par greffe.** `ComparaisonNocturne.ChargesDuesAsync` (`Serveur/Recopie/ComparaisonNocturne.cs:51-63`)
   ne regarde que la base V3 créée et un transfert fini, jamais la base V2. Seul arrêt possible : les heures, qui valent pour **tout** le
   serveur (`Recopie:ComparaisonHeure`, `Recopie:OuvertureHeure`). Mesuré en ne l'arrêtant pas (serveur 5103, fenêtre 00:00 → 23:59,
   dernier contrôle reculé d'un jour) : la charge est déposée, le contrôle 2 finit « **arrete** : La chaine de la base V2 ne nomme pas sa
   base (Database=...) » (`Serveur/Recopie/Instantane.cs:43`), une erreur va au journal technique (`ComparaisonNocturne`,
   `InvalidOperationException`). Comme un contrôle arrêté déclenche une alerte d'exploitation (`Serveur/Recopie/AlertesRecopie.cs:102-104`),
   il y aurait **une fausse alerte chaque nuit** pour chaque greffe coupé. Il faut que `ChargesDuesAsync` saute le greffe dont la base V2
   est vide ou absente.
3. **`donnees-dev.ps1` ne met plus à jour un jeu en place.** Avec la copie V2 hors ligne, `DonneesDev.MettreAJourAsync` lit la V2 pour
   compléter les fonctions (`Outils/Repetition/DonneesDev.cs:235`, `RepriseDroits.CompleterFonctionsAsync`). Il échoue « Cannot open
   database … », et l'étape suivante, les index des lectures (`:238`), est sautée. Le serveur démarre quand même, sur le jeu tel quel. Les
   migrations, jouées avant, passent. Cela touche l'outillage de dev, pas le serveur.

Lus dans le code, sans effet sur cette copie :

- **Recherche nationale** : le nom du greffe dans l'index est `BaseV2` sans « RIG_ » (`Serveur/Socle/RechercheNationale/VisibiliteNationale.cs:38`).
  S'il est vide, le greffe se cherche sous le nom « » et ne trouve rien, **sans erreur**. En dev, `appsettings.Development.json:9`
  (`NomDansIndex: { "3801": "DEV" }`) le masque, d'où le 200 mesuré. En production, il faut poser `RechercheNationale:NomDansIndex:<code>`
  pour chaque greffe coupé.
- **Reprise du catalogue** : `RepriseCatalogue.ReprendreAsync` (`Serveur/Socle/Greffes/RepriseCatalogue.cs:44-46`) réécrit `BaseV2`
  depuis `COMMUN_RIG.dbo.GREFFE`. Si on la rejoue après la coupure, le nom de la V2 revient.
- **Aiguillage d'un greffe en bêta** (`Serveur/Socle/Aiguillage/ModuleAiguillage.cs:54`) : avec `BaseV2` vide, `RetourBeta.RevenuDepuisAsync`
  ne retrouve plus un retour à RIG v2. C'est sans objet après la fin de bêta.
- Scanners (`ModuleParametres.cs:45`, `:90`) : base V2 introuvable, la fiche V2 n'est pas lue, 200 mesuré. Supervision des échecs
  d'écriture V2 (`Surveillant.cs:528`) : 0 échec. Droits recopiés (`DroitsRecopies.cs`) : recopie seulement, inactive après la coupure.

## Le 500 du parcours complet : PROC_SURVIP, pas la V2

« Injonctions de payer › Appliquer les traitements » rend « Le serveur de RIG n'a pas rendu les lignes (500) » (2 passages sur 2).
Cause : la lecture des pièces numérisées du lot 1 (`Serveur/Socle/EcransGeneres/PiecesNumerisees.cs:29-34`, commit `d00eac77`) lit
`v2.GED_RIG.GDRG_DATE_FICHIER_PDF`. La GED réduite des jeux (`tests/EcransGeneresBaseCheck/Jeux/PROC_DCA_RELANCE.sql:162-168`) n'a pas
cette colonne. Le banc des écrans l'ajoute à `tests/EcransGeneresBaseCheck/Program.cs:710`, mais **après** le point où le parcours garde
ses bases (`:619-625`, `RIGV3_BANC_GARDER`, sortie 3). Rejouée sur la forme de la table du jeu, la requête lève **207 « Invalid column
name 'GDRG_DATE_FICHIER_PDF' »**. La copie transférée a la colonne (`COL_LENGTH` = 8), ce qui explique que le balayage n'y voit rien.
Correctif attendu : déplacer l'`ALTER` de `Program.cs:710` dans le jeu SQL, près de `PROC_DCA_RELANCE.sql:168`. C'est un fichier du
banc du lot 1, hors de ce lot : **non corrigé, signalé**.

## Où

Fichiers de travail hors dépôt : `%TEMP%\lot6e7d4\` (scripts `sql.ps1` et `sqlscript.ps1`, qui refusent tout autre serveur que le
conteneur ; `phase.sh`, `couper.sh` ; balayages `balayage-temoin.tsv` et `balayage-coupe.tsv` ; `parcours-complet.md` ; journaux dans
`logs\`). Le terminal d'Autowin refuse `sqlcmd` vers une base non déclarée : `coupure.sql` a donc été joué par `sqlscript.ps1`
(lots `GO`, variables `$(…)`, lecture UTF-8, arrêt au premier lot en erreur).

# Passe 3 — 20/12/2026, 20:57 → 22:25 (lot 9 du plan-5c192605, fil conv-3021)

La répétition de la passe 2 (plus bas), rejouée sur le **code réuni de la passe 3** (`a217d3f1`, égal à `main` au départ ; lots 1 à 8 et
10 à 17 compris), avec la demande du chef : minutes REDA, lettre LRAR, plieuse de test, preuves et AR, annonce BODACC neuve, liasse INPI et PDF
d'un dépôt, base V2 coupée ; puis les contrôles de la passe 2.

## En bref

| Étape | Commande | Code | Résultat lu |
|---|---|---|---|
| Compilation | `.\compiler.ps1` | **0** | application, serveur et écrans React |
| SQL jetable | `docker run … -e MSSQL_COLLATION=French_CI_AS -e TZ=Europe/Paris -p 127.0.0.1:14319:1433 --name rigv3-sql-lot9p3 mcr.microsoft.com/mssql/server:2022-latest` | 0 | identité relue avant chaque bascule : `@@SERVERNAME = 84c4102db944`, port 14319, SQL 2022 CU28, French_CI_AS, heure de Paris ; le script de bascule refuse tout autre serveur |
| Transfert **avec** les paramètres d'échange (REC-016) | `RigV3.Repetition donnees-dev --greffe 3801 --echanges …` | **1** | « REC-016 : RepriseCommune__CommunV2 doit designer une copie commune locale autorisee en lecture ». **Aucune copie de COMMUN_RIG** n'existe sur ce poste (sur 14330, seules des bases communes de banc ; RIG_DEV n'a pas `RIG_PARAMETRE`) : **référence manquante, rien d'injecté** |
| Transfert sans `--echanges` | `RigV3.Repetition donnees-dev --greffe 3801 …` (20:58 → 21:07) | **0** | copie 219,2 s, 860 tables, 0 anomalie ; transfert 288,3 s, 859 tables dont **367 par une règle provisoire**, **999 157 lignes, 0 rejet** ; contrôle 24,4 s : 286 967 lignes comparées, **0 écart, 0 lien orphelin**, 0 ligne sans correspondance ; 41 modèles de courriel repris. `soc.Greffe.Serveur` de la commune = `127.0.0.1,14319` (le piège du lot 16, une copie qui vise 14330, est absent) |
| Feu vert | `RigV3.Repetition feu --rapports` | **4 (ROUGE)** | mêmes 4 rouges qu'aux passes 1 et 2 : 1 base sur 40, copie réduite, **367 tables provisoires**, retard de recopie non mesuré ; tenus : fenêtre de nuit (**4 min 48 s**), chaque rejet a sa règle, contrôle sans écart. Aucune condition assouplie |
| Gabarits REDA | `gabarits-reda --greffe 3801` | **1** | `C:\RIG\Reda\3801\Editions` absent de ce poste |
| | `gabarits-reda --greffe 3801 --dossier C:\RIG\Reda\3899\Editions` | 0 | 10 lus, 10 ajoutés dans `soc.GabaritReda` : l'étape manuelle documentée du jour J, faite avec les gabarits de test 3899 (ceux des bancs) |
| Bancs, base V2 en ligne | `.\tests.ps1 SansV2` | **0** | |
| | `.\tests.ps1 Echanges` (`RIGV3_BODACC_REFERENCE` et `RIGV3_FORMALITES_REFERENCE` = RIG_DEV) | **0** | 350 contrôles OK, 195 s (détail plus bas) |
| | `.\tests.ps1 Editions` (avant les gabarits) | 1 | 8 échecs sur 1 279 : 7 « Gabarit REDA absent pour ce greffe » (le transfert ne reprend pas les gabarits), 1 Kbis (ci-dessous) |
| Base V2 de la copie **hors ligne** (21:29:31) | `ALTER DATABASE … SET OFFLINE` par le script qui vérifie l'identité | 0 | état relu `OFFLINE` ; base V3 et commune `ONLINE` |
| | `.\tests.ps1 Editions` (21:29 → 21:46) | **1** → **0, 0** | **1 414 OK, 1 échec** : le Kbis (ci-dessous). Les 7 REDA passent. **Repris par le lot 18** (fil conv-3022) : sur une copie neuve à part (SQL 2022 jetable, port 14318, French_CI_AS, même transfert sans `--echanges`, 0 demande KBISXML_1_PDF non produite sur 232), avant correction **1** (1 415 contrôles, seul échec « aucune edition KBISXML_1_PDF non produite ») ; le cas C de `tests/EditionsCheck/Kbis.cs` pose alors sa demande par la V3 (`EditionsV2.DemandeEditionAsync`, réglage LOT1_KBISXML_1_PDF, sans impression, « Document interne », dossier 1994B01022), joue « Visualiser » (Kbis de 170 619 octets) et la retire ; après, **0** puis **0** (1 417 contrôles, 0 échec, 709 s et 692 s), base revenue à 0 non produite |
| Serveur de la copie, base V2 hors ligne | `.\verifier-copie.ps1 -Compte ADMINISTRATEUR -Capture …` (passes c et d, 21:58 → 22:05) | **0** | serveur `http://127.0.0.1:5102` ; « copie V2 injoignable : le jeu en place sert tel quel » ; capture lue : « Correction d'instance » de la base 3801, 200 lignes sur 49 847 |
| | balayage des lectures (277 appels) | — | **0 × 500** ; 195 × 200, 6 × 400, 4 × 403, 1 × 404, 69 × 405, 2 × 409 |
| | route du « Visualiser » sur 3 demandes réelles | — | minute REDA 4432476, lettre LRAR 4427122, formulaire LRAR 4435276 : HTTP 200, documents fabriqués (ci-dessous) |
| Base V2 remise en ligne | `ALTER DATABASE … SET ONLINE`, après chaque phase (sortie du script, même sur erreur) | 0 | état relu `ONLINE` à 21:58:25 puis à 22:04:55 |
| Parcours complet | `.\tests.ps1 ParcoursComplet -Detail`, `RIGV3_SQL` = le conteneur (22:05 → 22:08) | 1 | **166 / 193** ; PROC_DCA « Creer fait, relu » ; **une ligne nouvellement rouge** (ci-dessous) |
| Reprise, deux passages | `.\tests.ps1 RepriseCommune` puis `RecopieTransfert`, deux fois (22:09 → 22:22) | **0, 0, 0, 0** | |
| Critères des lots 1 et 5 | `.\tests.ps1 EcransGeneresBase` puis `ApercuEdition` (22:23 → 22:27) | **0, 0** | 193 s et 50 s |
| Inventaire | `.\tests.ps1 CouvertureV2 -Detail` | **0** | 1 rouge trouvé et corrigé (PROC_EPENATTENTE sans priorité, ci-dessous) |

## Bout en bout, base V2 coupée

- **Minutes REDA, sans pièces** : `EditionsCheck`, base V2 hors ligne, refait les 5 minutes de l'audience du 24/03/2026 (décisions 449665,
  449917, 449920, 449921, 449922) et les compare à RIG v2 : corps caractère pour caractère, mots, 10 champs, DataMatrix module par module,
  en-têtes, **sans écart**. Sur le serveur de la copie, la minute jamais produite 4432476 (décision 448842) rend son paquet par la route du
  « Visualiser » : jugement, en-tête et fin Word (OLE), texte d'en-tête de page « 2025R00457 - 2609000015 / %PAGE% », 2 DataMatrix PNG,
  `Annexes = null` — juste : la décision est « avec pièce numérisée » mais n'a **aucun lien** dans `v2.VIDIGED_DJ` (relu en SQL), et
  `REDA_PRINT_PIECES_NUM = 1`. L'assemblage par le Word du poste est joué par `.\tests.ps1 ApercuEdition` (code 0), pas sur cette minute.
- **Minutes REDA, avec pièces** : la copie n'a **aucune minute à produire qui ait des pièces** (1 seule minute à produire, ci-dessus).
  Preuve par le banc seul : réglage 0 ou 1 respecté, pièce sans PDF refusée, et pour les décisions RIG v2 4427784 et 4428022 : 6 pages de
  jugement puis 26 pages de pièces, **26 / 26 numéros identiques** à la V2 (le contenu des scans n'est pas comparé).
- **Lettre LRAR depuis les données V3** : 4427122 — 16 champs sans écart, 19 / 19 paragraphes, 1 724 / 1 724 glyphes, 2 / 2 images ; lettre
  seule, un pli EDT, un PDF identique (EditionsCheck) ; rouverte par la route du « Visualiser » du serveur coupé de la V2 : Word de 119 808
  octets. Formulaire 4435276 : 6 champs, 701 / 701 glyphes, Word de 31 232 octets. **Code-barres non lisible des deux côtés** (0 / 3, police
  Code 128 amitel absente du poste) : limite, pas un écart.
- **PDF reçu une fois par la plieuse de test, puis preuve et AR** : `EchangesCheck` LRAR, 94 contrôles OK — plis importés dans la base
  jetable de la plieuse de test, aucune remise réelle ; preuve de dépôt EDT0000001010 comparée au flux V2 ; pli perdu 1601 ; remise en file
  sans second pli. **Joué sur les bases jetables du banc, pas sur la copie de répétition** (le serveur de la copie a ses échanges inactifs :
  les activer demanderait une plieuse et des réglages fabriqués).
- **Annonce BODACC neuve** : `EchangesCheck` BODACC, 146 contrôles OK — ITRCI, ITRCM, ITPCL et ITDPC : chacun un ZIP local, un avis neuf,
  XSD DILA, 0 erreur ; A_PCL en saisie indépendante ; bordereau PCL à 2 après le dépôt local et à 3 après la seule confirmation ; reprise ;
  second passage sans écart. Les 2 277 avis de la copie partagée ne sont pas touchés. Même réserve : bases du banc.
- **Liasse INPI reçue, PDF d'un dépôt** : `EchangesCheck` INPI, 37 contrôles OK, dont « base V2 du témoin hors ligne, dossier de reprise
  retiré et catalogue VidiGED vide » et « 24 mêmes actes, 1 zip » ; INPI_FORMA création 15 / 15 pièces, modification 12 / 12, 0 écart, PDF
  fabriqués. Aucun export authentique de PDF de dépôt n'existe : la comparaison porte sur le PDF refait.
- **Aucune sortie réelle** : aucun envoi, aucune impression, aucun paiement, aucune remise de courrier ; aucun accès à un greffe.

## Contrôles de la passe 2 rejoués

- **Parcours complet : 166 / 193, comme à la passe 2, mais pas les mêmes 27 rouges.** `PROC_FCLIENT` est devenu vert. **La ligne
  « Formalités › Commandes web » (PROC_COMMANDES_WEB, `Pont/EcranCommandesWeb*.cs`) est nouvellement rouge** : « Valider 3700001 sur le
  dossier 2001B00002 : « Commande inaccessible pour cet agent ou ce greffe. » » (`AdressesCommandesWeb.AccesRefuse`, contrôle d'accès de
  `Serveur/Socle/EcransMain/EcritureCommandesWeb.cs:156-159` ou `:202`). La ligne Jarvitel, déjà rouge, reçoit le même refus (403). Ce
  contrôle vient des commits « commandes web » du 20/12 (conv-2960 à conv-2999 : `e54a0c09`, `1f385ff7`, `d7b5d72c`, `b9521396`, `c58a036c`),
  **hors de la passe 3** et hors des fichiers de ce lot : **non corrigé, signalé** à conv-2999 (message msg-24bd3666). Les 26 autres
  rouges sont ceux des passes 1 et 2 (22 Expresso, OUVERTURE_DOSSIER, PROC_PREMIERS_PAS, PROC_TOUCHES, Jarvitel). Aucun ne vient de la base V2.
- **PROC_DCA « Créer »** : vert, « Creer fait, relu ».
- **Balayage** : comparé ligne à ligne à la passe 2 : 273 statuts identiques, **4 passent de 200 à 403** (`/recopie/{greffe}/ecarts`,
  `/recopie/{greffe}/ecarts/alerte`, `/socle/{greffe}/comptes`, `/socle/{greffe}/droits/journal`). Cause : le compte. La passe 2 jouait
  l'agent de l'utilisateur ; `verifier-copie.ps1` le refuse désormais, la passe 3 joue ADMINISTRATEUR, qui n'a ni la gestion des comptes
  (`Serveur/Socle/Comptes/ModuleComptes.cs:71-75`, `RequireAuthorization(gestion)`) ni la désignation pour les écarts
  (`Serveur/Recopie/ModuleConflits.cs:45-48`). Pas une régression.
- **133 documents de la passe 2** : non refaits un par un sur la copie ; leurs modèles sont rejoués par `EditionsCheck` (1 414 contrôles OK,
  base V2 coupée).

## Contrôles impossibles à rejouer, et pourquoi

1. **Kbis « Visualiser » d'une demande non produite** — **repris par le lot 18** (fil conv-3022), plus impossible : à la répétition
   (`EditionsCheck`, 1 échec), la demande cherchée n'existait que dans la base V3 de la copie partagée, une copie **neuve** de la V2 n'en a
   aucune (`0 non produites`), et rien n'a été ajouté à la main. Depuis, le cas C de `tests/EditionsCheck/Kbis.cs` pose lui-même sa demande
   par la V3 (`EditionsV2.DemandeEditionAsync`, sans impression), joue « Visualiser » puis la retire : sur une copie neuve, **1** avant,
   **0** puis **0** après (1 417 contrôles). Les 14 Kbis comparés à RIG v2 passent.
2. **REC-016** (`--echanges`) : pas de copie de COMMUN_RIG sur ce poste. Les paramètres d'échange ne sont donc pas repris dans cette copie ;
   les bancs Echanges posent les leurs.
3. **Plieuse, preuves et AR, BODACC, INPI sur la copie de répétition** : seulement sur les bases jetables des bancs (ci-dessus).
4. **Gabarits REDA du greffe 3801** : absents du poste ; ceux de 3899 ont servi.
5. **Lecture du code-barres de 3801_JLRAR** : police absente, 0 / 3 des deux côtés.
6. **PDF authentique d'un dépôt INPI** : aucun export n'existe.
7. **Minute REDA avec pièces sur une demande réelle** : aucune dans une copie neuve.

## Ce que la répétition a trouvé

1. **Une ligne « partiel » sans priorité sortait du reste** : PROC_EPENATTENTE, passée de « couvert » à « partiel » au lot 17, gardait la
   priorité « — ». Le banc ne le voyait pas. Corrigé : priorité 9 (P1) (usage 3 : 3 070 demandes depuis 2025 × gravité 3) dans
   `ecrans.md:183`, et contrôle ajouté à `tests/CouvertureV2Check/Program.cs` : rouge avant (code 1, « PROC_EPENATTENTE »), vert après (code 0).
2. **Une copie neuve n'emporte pas tout ce que les bancs supposent** : les gabarits REDA (commande manuelle `gabarits-reda`, à faire au jour
   J), la demande Kbis créée par la V3 (point 1 ci-dessus), les paramètres de COMMUN_RIG (REC-016).
3. **La ligne `BodaccV2.cs` de `dependances-v2.md` était périmée** (« XML et bordereau faits par le VB6 ») : réécrite, elle reste « partiel ».
4. **Le serveur de la copie a d'abord refusé de démarrer** (passe b, 21:50) : `FileNotFoundException` sur `RigV3.Contrats` ; le dossier de
   sortie de ce démarrage n'avait que 62 fichiers, contre 78 pour celui bâti au même moment par un autre fil. Relancé tel quel à 21:58, il
   a démarré (passes c et d). Cause non établie ; pas liée à la V2.

## Fin et état du SQL isolé

- Base V2 de la copie : `ONLINE`, relue à 22:04:55 (les trois bases de la copie `ONLINE`).
- `.\verifier-copie.ps1 -Fermer` joué à la sortie de chaque phase.
- Le conteneur `rigv3-sql-lot9p3` est arrêté en fin de lot (`docker stop`), ses bases gardées : `docker start rigv3-sql-lot9p3` le reprend,
  `docker rm -f rigv3-sql-lot9p3` le supprime. Le SQL partagé (14330) n'a été que lu, en SELECT ; RIG_DEV n'a été que lu.
- Rapports du transfert : `%TEMP%\lot9p3\rapports\repetition-20261220-205828.md` (et l'échec REC-016 `-205822`), hors du dépôt.

# Passe 2 — 19/12/2026, 22:57 → 23:35 (lot 9 du plan-e9308773, fil conv-2910)

La répétition de la passe 1 (plus bas), rejouée sur la copie de dev complétée par les lots de la passe 2, avec deux ajouts : **une demande
d'édition de chaque modèle passé « couvert » produit son document**, et **un flux de chaque partenaire refait est déposé**, base V2 hors ligne.

## En bref

| Étape | Résultat lu |
|---|---|
| Transfert de la copie de dev | **fini** — copie 192,8 s (860 tables, 0 anomalie) ; transfert 198,2 s, 859 tables dont **367 par une règle provisoire**, 998 625 lignes, 0 rejet ; contrôle 14,9 s : 286 852 lignes comparées, **0 écart, 0 lien orphelin, 0 sans correspondance** |
| Feu vert (`RigV3.Repetition feu`) | **ROUGE, code 4** — mêmes 4 rouges qu'à la passe 1 ; 3 tenus (fenêtre de nuit : 3 min 18 s) |
| Base V2 de la copie mise hors ligne (23:09:34) | `SET OFFLINE`, état relu : `OFFLINE` |
| Serveur de la copie, base V2 hors ligne | démarré (`donnees-dev.ps1 -Port 5157`, 44 migrations, code `4092afe`) ; l'outil dit « copie V2 injoignable : le jeu en place sert tel quel » |
| **Éditions : une demande par modèle passé « couvert » à la passe 2** | **133 documents sur 133**, tous fabriqués par la V3 (route du « Visualiser », HTTP 200, contenu non vide) : 130 archives web des modèles HTML (62 à 685 mots, **0 balise de fusion restante**), 2 PDF (`FACT_3_IMP`, `KBISXML_1_PDF`), 1 `.docx` (`CDCA_2_IMP`) ; 18 s |
| **Échanges : un flux par partenaire refait** | **5 partenaires sur 5 déposent** : Banque de France 1 flux → 1 fichier ; BODACC 3 flux → 2 fichiers ; INPI 1 flux → 1 fichier **en erreur** (PDF dans VidiGED) ; dépôts dématérialisés 1 comptes annuels + 1 contrôle des pièces **intégrés** ; retours La Poste 2 statuts **intégrés** (au 2e passage) |
| Journal d'erreurs du serveur | 9 lignes : 2 démarrages (version non contrôlée, dev), 4 La Poste et 1 INPI au 1er passage (paramètres communs absents), 2 INPI au 2e (VidiGED) ; **aucune ne cite la base V2** |
| Balayage des lectures du serveur (277 appels) | sans la base V2 : 199 × 200, 69 × 405, 6 × 400, 1 × 404, 2 × 409, **0 × 500** ; avec la base V2 remise en ligne : **0 écart de statut** |
| Capture de l'application, base V2 hors ligne | lue : l'accueil, 36 dossiers attendent ; le dépôt de comptes annuels reçu pendant la répétition y est (« SARL LANA 9000002 … DCA dématérialisé », « Arrivées du jour : 1 ») |
| `.\tests.ps1 ParcoursComplet` (sur le SQL du lot) | **165 lignes vertes sur 193**, code 1 ; les 27 rouges de la passe 1, plus **PROC_DCA** (cause mesurée : `Invalid column name 'PRMED_VILLE_MAJ'`, README, « Ce que la répétition a trouvé », point 4). **Corrigé au lot 11, rejoué au lot 13 : 166 / 193** (« Après la répétition » ci-dessous) |
| Base V2 remise en ligne (23:34) | `SET ONLINE`, état relu : les trois bases `ONLINE` |

## Où

Tout s'écrit sur un SQL Server Docker créé pour ce lot : `rigv3-sql-lot9p2`, `127.0.0.1,14309` (SQL Server 2022 CU28, collation du serveur
`French_CI_AS`, 4 Go). Le SQL partagé (`127.0.0.1,14330`) n'est que **lu** : la copie de dev `rigv3_rep_RIGDEV_20261201_195429` est la source
du transfert (SELECT seul), et deux demandes d'édition y ont été cherchées en SELECT. Fichiers de travail hors dépôt : `%TEMP%\lot9p2\`
(scripts, rapports, documents produits, fichiers déposés).

## Le déroulé

1. **Conteneur** : `docker run -d --name rigv3-sql-lot9p2 -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e MSSQL_SA_PASSWORD=… -e
   MSSQL_COLLATION=French_CI_AS -e MSSQL_MEMORY_LIMIT_MB=4096 -p 127.0.0.1:14309:1433 mcr.microsoft.com/mssql/server:2022-latest`.
2. **Transfert** (22:57 → 23:04), `RIGV3_SQL` = le conteneur : `dotnet run --project Outils\Repetition\RigV3.Repetition.csproj --
   donnees-dev --source "Server=127.0.0.1,14330;Database=rigv3_rep_RIGDEV_20261201_195429;…;ApplicationIntent=ReadOnly" --max-lignes
   100000000 --fichier %TEMP%\lot9p2\donnees-dev.json --rapport %TEMP%\lot9p2\rapports` → code 0 (chiffres en tête). Rapport :
   `%TEMP%\lot9p2\rapports\repetition-20261219-225720.md`.
3. **Feu vert** : `RigV3.Repetition feu --rapports %TEMP%\lot9p2\rapports` → code 4 : ROUGE 1 base sur 40 ; ROUGE copie réduite
   (`--max-lignes` posé) ; ROUGE 367 tables provisoires ; ROUGE retard de recopie non mesuré ; tenus : fenêtre de nuit (3 min 18 s), rejets,
   contrôle sans écart.
4. **Les entrées du jour J**, dans la base V3 transférée (conteneur du lot ; état d'origine gardé dans sa base `lot9_travail`) :
   - **éditions** : pour chacun des 133 modèles passés « couvert » à la passe 2, la demande d'édition que sa ligne d'`editions.md` nomme
     (130), sinon une autre du même modèle : `3801_CODE_BARRE` 4436119 et `3801_DEPOT_PC` 2869290 (leurs références 4435248 et 4433365
     manquent à la copie de dev), `CDCA_2_IMP` 4436009 (sa ligne n'en nomme pas). 132 avaient un document de RIG v2 : leur
     `DMNED_NUM_DOCUMENT_EDITION` est vidé, la demande redevient « à produire » ; `FACT_3_IMP` 4449186 n'en avait pas ;
   - **BODACC** : l'étape du jour J écrite par le lot 6 — les annonces dont le bordereau est déjà envoyé et qui sont encore « à envoyer »
     passent à 2 : **2 277 trouvées** (le lot 6 en relevait 2 235), 2 274 closes, **3 gardées à envoyer** (bordereaux 28078 et 28013) ;
   - **Banque de France** : aucun avis RCS à envoyer dans la copie ; l'avis 198 (dossier à SIREN définitif) est remis « à envoyer » ;
   - **INPI** : rien à poser, la copie a 1 acte dû par la règle de RIG v2 (1956558) ; réglages Extelia **fabriqués** (ceux du banc du lot 7,
     identifiant « GRENOBLE-REPETITION ») ;
   - **dépôts dématérialisés** : le zip `3801_DCA_9000002.zip`, refait comme le jumeau « neuf » du banc du lot 8 (XML technique du dépôt
     réel 1615738 de la copie, identifiant et numéro national neufs, 8 PDF fabriqués) ; le contrôle des pièces 201 remis « à traiter » et
     sa réponse de RIG v2 posée en `3801_DEMAT_PJ_CONTROLE_201.json` ;
   - **retours La Poste** : une base de plieuse fabriquée (`lot9_plieuse`, tables du banc du lot 5), l'enveloppe 10109587 de la lettre réelle
     `EDT0004426897` et deux statuts (pris en charge il y a 96 h, distribué il y a 72 h).
5. **Base V2 hors ligne** : `ALTER DATABASE [rigv3_rep_rigv3repRIGDEV20261201195429_20261219_215720] SET OFFLINE WITH ROLLBACK IMMEDIATE`
   (conteneur du lot seulement) ; état relu : `OFFLINE`.
6. **Serveur**, base V2 hors ligne : `donnees-dev.ps1 -Port 5157` avec `RIGV3_SQL`, `RIGV3_DONNEES_DEV` et, pour le greffe 3801,
   `Echanges:BanqueDeFrance|Bodacc|Inpi|Demat|Lrar:Greffes`, le dossier de dépôt, les dossiers de réception et de pièces, la base de plieuse ;
   le planificateur garde ses heures (21:00 → 06:00 pour le BODACC). Second démarrage (23:14) avec `Planificateur:PauseMinutes = 1`, pour ne
   pas attendre 30 min le passage suivant.
7. **Éditions** : `node %TEMP%\lot9p2\scripts\editions.mjs 5157 …` appelle `GET /ecrans-generes/3801/editions/{id}/document` (agent
   arthur.lepley) pour les 133 demandes → **133 × 200, 133 documents non vides** (41 382 octets, `CDCA_2_IMP`, à 239 237, `G38DCANOTIFRETROLE`).
   Chaque archive web lue (`lire-docs.mjs`) : **0** balise `{~`, `{¤`, `{#` ou `%%LOGO%%` restante. Ce passage prouve que le document est
   produit sans la V2 ; la comparaison mot à mot avec RIG v2 reste celle des bancs des lots 1 à 4 et 10.
8. **Échanges**, premier passage (23:10) :

   | Partenaire | Flux (base commune) | Ce qui est déposé ou écrit |
   |---|---|---|
   | Banque de France | 1 `BDF_RCS`, état 2 (dans un fichier) | `BDF_RCS_00000000011.txt` (2 816 octets) ; l'avis passe « envoyé » (3) |
   | BODACC | 3 : `BODACC_B` 1, `BODACC_C` 2, état 2 | `ITRCM202612190002.XML.zip` (XML de 1 796 octets), `ITDPC202612190003.XML.zip` (3 410) ; les 3 annonces passent à 2 |
   | INPI | 1 `INPI_SUPDOUBLE_DEPOT`, état 6 | « Erreur de création du bordereau XML : L'identifant de versement n'a pas pu être déterminé » |
   | Comptes annuels | 1 `INPI_DCA`, état 2 (intégré) | DEMAT_DCA 89221, demande DCADEMAT 7088263, 3 pièces assemblées dans le dossier des pièces ; zip rangé dans « Traités » |
   | Contrôle des pièces | 1 `DEMAT_PJ_CONTROLE`, état 2 (intégré) | le contrôle 201 repasse « traité » avec son résultat |
   | Retours La Poste | 2 `POSTE_STATUTS`, état 7 | « Le parametre (DELAI_VALIDATION_48_H_LRAR_PREMIUM) n'existe pas » |

   Cause commune des deux refus : `commun.RIG_PARAMETRE` de la base V3 est **vide** (0 ligne) : la copie de RIG_DEV n'emporte pas COMMUN_RIG,
   d'où la reprise REC-016 tire cette table. Posés comme les bancs des lots 5 et 7 (valeurs **fabriquées**) :
   `DELAI_VALIDATION_48_H_LRAR_PREMIUM` = 48, `IGNORER_STATUT_LRAR_PREMIUM` (3801) = faux, `INPI_SUPDOUBLE_ID_VERSEMENT_ACTES_DEPOSES` = 38 ;
   les 2 flux La Poste remis « à intégrer ».
9. **Second passage** (23:15) : retours La Poste **2 flux intégrés** (2 lignes LRAR_DEMAT, date de réception posée sur la lettre) ; INPI :
   l'acte est extrait, le fichier `C0038A0001L000003D20261219H231542TDACDCPINPI.zip` est déposé (bordereau et demande d'archivage,
   2 039 octets) **sans le PDF de l'acte** : « La base VidiGED DEPOT du greffe 3801 n'est pas au catalogue commun.VIDIGED_BASE » — flux
   état 7, fichier état 6, et la demande d'archivage ne passe plus son schéma (« has incomplete content »).
10. **Balayage** (`%TEMP%\lot9p2\scripts\balayage.sh`, la liste de la passe 1 : 149 écrans générés et 128 routes) : sans la base V2,
    277 appels, aucun 500 ; rejoué base V2 remise en ligne : les 277 au même statut.
11. **Capture** : `.\verifier-copie.ps1 -Compte arthur.lepley -Fil conv-2910 -Id run-run-0ee587d07cce-1 -Capture …` (même jeu, base V2 hors
    ligne, serveur 5101) → code 0 ; capture lue (en tête) ; refermée par `-Fermer`.
12. **Parcours complet** : `.\tests.ps1 ParcoursComplet -Detail`, `RIGV3_SQL` = le conteneur → 165 / 193. Ses bases n'ont jamais de base V2.
    Rouges : 22 écrans Expresso, OUVERTURE_DOSSIER, PROC_FCLIENT, PROC_PREMIERS_PAS, PROC_TOUCHES, PROC_COMMANDES_WEB (les mêmes qu'à la
    passe 1), et PROC_DCA : rejoué seul (`RIGV3_PARCOURS=PROC_DCA`) avec l'exception du serveur affichée par une ligne temporaire du banc,
    retirée ensuite → `SqlException : Invalid column name 'PRMED_VILLE_MAJ'` (chaîne et correctif attendu : README).

## Après la répétition : PROC_DCA rejoué (lot 13, 20/12/2026)

Le lot 11 (conv-2911, commit `9a9420e9`) a corrigé PROC_DCA « Créer » (présence du bordereau testée en une requête, erreur après
validation journalisée sans annuler le geste, `v2.PARAM_EDITIONS` complet dans les jeux) ; son compte rendu donne 166 / 193. Rejoué au
lot 13 sur le commit `5cedd37f`, seul le parcours complet (pas la répétition entière) :

1. SQL Server à soi : `docker run … -e MSSQL_COLLATION=French_CI_AS -e TZ=Europe/Paris -p 127.0.0.1:14313:1433
   mcr.microsoft.com/mssql/server:2022-latest` (conteneur `rigv3-sql-lot13p2`), `GETDATE()` relu = heure de Paris.
2. `RIGV3_SQL` = ce conteneur, `.\tests.ps1 ParcoursComplet` (00:51 → 00:54) → **166 / 193**, code 1 ; PROC_DCA « Creer fait, relu » ;
   les 27 rouges sont ceux de la passe 1 (22 écrans Expresso, OUVERTURE_DOSSIER, PROC_FCLIENT, PROC_PREMIERS_PAS, PROC_TOUCHES,
   PROC_COMMANDES_WEB).
3. **Piège d'horloge** : un premier passage (00:46), sur le même conteneur sans `TZ`, donnait 165 / 193 : `PROC_ARTEDITTARIF` compare
   le titre « Edition du tarif en vigueur le <date> » à `GETDATE()` du serveur SQL, qui en heure universelle était encore au 19/12
   (`docker exec … date` : 23:50 UTC pour 00:50 à Paris). Entre minuit et 1 h (2 h l'été), un parcours sur un conteneur à l'heure
   universelle rougit cette ligne sans défaut du code.

## Fin

- Base V2 de la copie : `SET ONLINE` à 23:34, état relu : les trois bases `ONLINE`.
- Serveur 5157 arrêté (`donnees-dev.ps1 -Arreter -Port 5157`) ; aucun serveur sur 5101 ni 5157.
- Conteneur `rigv3-sql-lot9p2` arrêté (`docker stop`), ses bases gardées : `docker start rigv3-sql-lot9p2` le reprend,
  `docker rm -f rigv3-sql-lot9p2` le supprime. Le SQL partagé et la copie de dev de l'utilisateur n'ont rien reçu.

## Ce que cette répétition ne voit pas

- Les **644 éditions P1 restantes** : leurs demandes restent « à produire » sans RIG v2 ; et même pour les 133 modèles, la V3 fabrique au
  « Visualiser » mais ne range pas en GED, n'imprime pas et n'envoie pas.
- Les **échanges non refaits** (Infogreffe, avocats RPVA, tribunal digital, site web, JAL, FNIG ; envoi des LRAR ; retours DILA ; liasses CFE)
  et les parties « partiel » des cinq partenaires : rien ne part ni n'arrive pour eux.
- Les **vrais réglages** : Extelia (clé par greffe), paramètres communs de COMMUN_RIG, catalogue VidiGED, entrées des centres d'impression.
  Ils ont été fabriqués ou manquaient ; une répétition qui emporte COMMUN_RIG et VidiGED est à faire.
- La numérotation d'un greffe en bêta (`Base/v2/pont-v3.sql`) : ce jeu n'est pas en bêta.

# Passe 1 — 19/12/2026 (lot 7 du plan-72560f4a, fil conv-2884)

## En bref

| Étape | Résultat lu |
|---|---|
| Transfert de la copie de dev | **fini** — 859 tables, dont **367 par une règle provisoire**, 980 510 lignes, 0 rejet, 304,6 s ; contrôle des deux bases : 283 341 lignes comparées, **0 écart, 0 lien orphelin, 0 ligne sans correspondance** |
| Feu vert du jour J (`RigV3.Repetition feu`) | **ROUGE, code 4** — 4 rouges, 3 tenus (liste plus bas) |
| Base V2 de la copie mise hors ligne | `ALTER DATABASE … SET OFFLINE`, état relu : `OFFLINE` |
| Serveur et app par `.\verifier-copie.ps1`, base V2 hors ligne | d'abord **refusés** (outil de dev, code 1) → corrigé → **démarrés**, code 0 ; 4 captures lues |
| Balayage des lectures du serveur (277 appels), avec puis sans la base V2 | **276 identiques**, **1 cassée** : la liste des scanners (500) → corrigée, banc `SansV2Check` rouge puis vert ; rejoué après correction : **277 identiques, 0 écart** |
| `tests/ParcoursCompletCheck` (`.\tests.ps1 ParcoursComplet`), base V2 hors ligne | **166 lignes vertes sur 193**, code 1 ; aucun des 27 rouges ne vient de la base V2 (détail plus bas) |
| Base V2 remise en ligne | `SET ONLINE`, état relu à 14:20 : les trois bases du jeu `ONLINE` ; même dossier relu à l'écran, identique |

## Où, et pourquoi pas le SQL partagé

Tout s'écrit sur un **SQL Server Docker à part**, créé pour ce lot : conteneur `rigv3-lot7-run0f01`, `127.0.0.1,14338` (SQL Server
2022, collation du serveur `French_CI_AS`, 4 Go, comme `docker-compose.yml`). Le SQL partagé du poste (`127.0.0.1,14330`, conteneur
`rigv3-sql`) n'est que **lu** (SELECT) : sa copie de dev `rigv3_rep_RIGDEV_20261201_195429` sert l'application de l'utilisateur et les
autres fils ; la mettre hors ligne les aurait coupés. Aucune écriture hors de ce poste ; RIG_DEV n'est pas lu.

Pour que `verifier-copie.ps1` et `donnees-dev.ps1` servent ce jeu sans toucher celui de l'utilisateur, ils lisent désormais
`RIGV3_DONNEES_DEV` (le fichier du jeu, défaut `%LOCALAPPDATA%\RigV3\donnees-dev.json`) avec `RIGV3_SQL` (son serveur).

## Le déroulé

1. **Conteneur** : `docker run -d --name rigv3-lot7-run0f01 -e ACCEPT_EULA=Y -e MSSQL_PID=Developer -e MSSQL_SA_PASSWORD=… -e
   MSSQL_COLLATION=French_CI_AS -e MSSQL_MEMORY_LIMIT_MB=4096 -p 127.0.0.1:14338:1433 mcr.microsoft.com/mssql/server:2022-latest`.
2. **Transfert de la copie de dev** (13:37 → 13:49), `RIGV3_SQL` = le conteneur :
   `dotnet run --project Outils\Repetition\RigV3.Repetition.csproj -- donnees-dev --source "Server=127.0.0.1,14330;Database=rigv3_rep_RIGDEV_20261201_195429;…"
   --max-lignes 100000000 --fichier %TEMP%\lot7\donnees-dev.json --rapport %TEMP%\lot7\rapports`. Le même chemin que `donnees-dev.ps1`,
   avec pour source la copie de dev : **copie** 405,5 s, 860 tables, 0 anomalie, clone exact (0 ligne ajoutée par la fermeture et
   l'élargissement) ; **transfert** dans une base V3 neuve avec les règles du jour (lots 5 et 6 compris) : 304,6 s, 859 tables,
   367 provisoires, 0 rejet ; **contrôle** 26,0 s, 0 écart ; base commune et catalogue ; agent ADMINSINTES. Rapport :
   `%TEMP%\lot7\rapports\repetition-20261219-133703.md` (hors dépôt).
3. **Feu vert** : `RigV3.Repetition feu --rapports %TEMP%\lot7\rapports` → code 4 :
   - ROUGE : 1 base répétée jusqu'au bout sur 40 attendues ;
   - ROUGE : copie réduite (la durée mesurée n'est pas celle d'une base entière) — c'est la copie de dev, réduite à 200 lignes par
     table et leurs liens ; le feu la reconnaît ici parce que `--max-lignes` est posé (le défaut « `--copie` ne dit pas qu'elle est
     réduite », relevé par le lot 5, reste) ;
   - ROUGE : 367 tables transférées par une règle provisoire, sans règle de reprise écrite ;
   - ROUGE : retard de recopie non mesuré (la recopie continue et le simulateur d'une journée d'écritures manquent, REC-008 T04) ;
   - tenu : fenêtre de nuit (5 min 04 s pour 10 h) ; tenu : chaque rejet a sa règle ; tenu : le contrôle des deux bases sans écart.
4. **Référence, base V2 en ligne** : `.\verifier-copie.ps1 -Compte arthur.lepley -Capture …` (avec `RIGV3_DONNEES_DEV`, `RIGV3_SQL`) →
   code 0, serveur `http://127.0.0.1:5102`, 41 migrations ; capture lue : Commandes web, 183 à traiter, 58 validées. Balayage
   (`%TEMP%\lot7\scripts\balayage.sh`, en-tête `X-RigV3-Compte: arthur.lepley`) : les lignes de 149 écrans générés
   (`/ecrans-generes/3801/<procédure>/lignes`) et les 128 routes de lecture à seul paramètre de greffe → 199 × 200, 69 × 405
   (routes d'écriture appelées en GET), 6 × 400, 1 × 404, 2 × 409 (paramètre manquant, recopie hors service), **0 × 500**.
5. **Base V2 hors ligne** : `ALTER DATABASE [rigv3_rep_rigv3repRIGDEV20261201195429_20261219_123703] SET OFFLINE WITH ROLLBACK
   IMMEDIATE`, sur le conteneur du lot seulement (`%TEMP%\lot7\scripts\etat-v2.ps1`, qui refuse tout autre serveur et toute autre base) ;
   état relu dans `sys.databases` : `OFFLINE`.
6. **Serveur et app sans la base V2** : `.\verifier-copie.ps1` → **code 1** : « Cannot open database … Login failed », levé par
   l'outil des données de dev, qui relisait la copie V2 (modèles de courriel, complément) avant de lancer le serveur. **Corrigé** :
   `Outils/Repetition/DonneesDev.cs` saute ces deux lectures, le dit, et sert le jeu en place quand la copie est injoignable. Relancé :
   **code 0**, même serveur, même app. Captures lues :
   - accueil sur Commandes web : identique à la référence (183 à traiter, 58 validées, 14 manuelles) ;
   - Demandes : 50 affichées sur 9 525, toutes validées, colonnes Traitement et Création remplies ;
   - dossier `2026B00490` ADDAD GROUP : en-tête, 523 champs (15 renseignés), fil, historique de 7 pièces, extrait Kbis à jour fabriqué par
     la V3. La fiche affiche « Lecture seule — RIG V3 lit ce dossier dans la base du greffe sans le modifier : une modification se fait
     dans RIG v2 » (`web/src/composants/FicheInformationsDossier.tsx:248`) : sans RIG v2, la fiche d'un dossier ne se modifie plus.
   Balayage : **276 appels sur 277 au même statut** qu'avec la base V2 ; **1 cassé** : `GET /ecrans-main/3801/scanners` 200 → **500**
   « Database … cannot be opened because it is offline » (`Serveur/Socle/EcransMain/LectureScanners.cs:58` →
   `EcritureScannerDefaut.EtatBaseV2Async`). Cause : l'état de la base V2 se testait par `DB_ID` seul ; une base supprimée rend NULL, une
   base **hors ligne** garde son identifiant, et le `OBJECT_ID` qui suit lève l'erreur 942. Le banc du lot 6 ne jouait que la base
   supprimée. **Corrigé** : `IF DB_ID(@base) IS NULL OR DATABASEPROPERTYEX(@base, 'Status') <> N'ONLINE' SELECT 0; ELSE …`. Preuve :
   `tests/SansV2Check`, section 5 ajoutée (base V2 de la recopie mise hors ligne : liste des scanners et choix du scanner en 200) —
   **rouge avant** la correction (« la liste des scanners -> 500 ; le scanner choisi -> 500 », code 1), **vert après** (code 0,
   29 contrôles). Le jumeau, base V2 en ligne et fiche écrite, reste celui de `tests/EcransMainBaseCheck/Scanners.cs` (section E).

7. **Rejoué après correction**, base V2 toujours hors ligne : `.\verifier-copie.ps1` (code 0, serveur `http://127.0.0.1:5101`) ;
   `GET /ecrans-main/3801/scanners` → 200 ; balayage : les 277 appels au même statut qu'avec la base V2, **0 écart**.

## Parcours complet

`.\tests.ps1 ParcoursComplet -Detail`, `RIGV3_SQL` = le conteneur du lot, base V2 de la copie hors ligne (14:01 → 14:05, 218 s) :
**166 lignes vertes sur 193**, code 1. Les bases du parcours sont celles de ses jeux (`tests/EcransGeneresBaseCheck`, mode garde) et leur
catalogue nomme une base V2 qui n'existe pas (`RIG_BANC_<greffe>`, `tests/EcransGeneresBaseCheck/Program.cs:149`) : **le parcours tourne
toujours sans base V2**, et aucun de ses rouges n'en vient. Les 27 rouges, lus un par un :

- 22 écrans Expresso (`Pont/EcransGeneres/ExpressoExpertises.cs` 7, `ExpressoPc.cs` 7, `ExpressoComptabilite.cs` 5, `ExpressoClients.cs` 3) :
  leurs jeux n'ont pas de ligne, le geste joue la démonstration, ou il est fait sans rien déclarer à relire ;
- `OUVERTURE_DOSSIER` : l'écran renvoie, comme RIG v2, à la formalité d'immatriculation (aucun geste à reproduire) ;
- `PROC_FCLIENT` : « Valider la fiche client » fait, mais relu faux ;
- `PROC_PREMIERS_PAS`, `PROC_TOUCHES` : écrans d'aide sans lecture au serveur ni sonde ;
- `PROC_COMMANDES_WEB` par la porte de Jarvitel : la demande est refusée par l'agent.

## Fin

- Base V2 de la copie : `ALTER DATABASE … SET ONLINE` (`%TEMP%\lot7\scripts\etat-v2.ps1 -Etat ONLINE`), état relu à 14:20 :
  `rigv3_rep_rigv3repRIGDEV20261201195429_20261219_123703 = ONLINE` (et la base V3, la base commune). Le dossier 2026B00490 relu à
  l'écran : identique à sa lecture sans la base V2. L'extrait Kbis à jour n'y montre que son en-tête et sa fin, **dans les deux cas** :
  ce n'est pas un effet de la coupure ; sa cause n'est pas cherchée ici (à voir sur RIG_DEV avant d'accuser l'extrait).
- `.\verifier-copie.ps1 -Fermer` : application, bureau caché et serveur du lot refermés ; aucun serveur sur 5101-5109.
- Le conteneur `rigv3-lot7-run0f01` est arrêté (`docker stop`), ses bases gardées : `docker start rigv3-lot7-run0f01` le reprend,
  `docker rm -f rigv3-lot7-run0f01` le supprime. Le SQL partagé (14330) et la copie de dev de l'utilisateur n'ont rien reçu.
- Bancs après les deux corrections : `.\compiler.ps1` = 0 ; `.\tests.ps1 SansV2` = 0 (1 rouge avant la correction) ;
  `.\tests.ps1 EcransMainBase` = 0 (le jumeau : base V2 en ligne, la fiche est écrite).

## Ce que cette répétition ne voit pas

Le balayage prouve que les **lectures** de la V3 tiennent sans la base V2. Il ne voit pas le travail que RIG v2 fait **après** la V3
(aucune lecture n'échoue, le travail n'est simplement plus fait) : documents, échanges, numérotation de bêta. Ces trous sont chiffrés
dans `README.md`, « Ce qui reste pour 100 % ». Le pont de numérotation (`Base/v2/pont-v3.sql`) n'est posé que sur un greffe en bêta :
ce jeu de dev ne l'est pas, sa coupure (`Base/v2/fin-de-beta.sql`, `docs/reconstruction/numerotation-v2.md`) n'est donc pas répétée ici.
