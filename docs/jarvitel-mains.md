# Les mains de Jarvitel

Jarvitel (la barre de chat de RIG V3) ne fait pas que répondre : il **agit dans l'application de l'agent**, avec
l'identité, les droits et le greffe de cet agent. Autowin n'atteint jamais le poste de l'agent : il demande au serveur
RIG V3 de faire exécuter un **outil** déclaré par l'application qui a ouvert son échange, et rien d'autre.

Plan « Jarvitel agit dans RIG » (plan-a1f4ec4b, 18/12/2026) ; par le serveur depuis plan-9741df71, lot 4 (19/12/2026).
Code : `Pont/PorteJarvitel.cs` (le cœur des mains), `Pont/AbonnementJarvitel.cs` (l'abonnement de l'application au
serveur), `Serveur/Socle/Jarvitel/ModuleMainsJarvitel.cs` (le serveur), `Contrats/Jarvitel/MainsJarvitel.cs` (les adresses),
`Pont/OutilJarvitel.cs` (l'attribut et le catalogue), `Pont/OutilsJarvitelBase.cs` (les premiers outils),
`Outils/Jarvitel/rig.mjs` (le client). Bancs : `tests/JarvitelPorteCheck` (`.\tests.ps1 JarvitelPorte`) et
`Outils/Jarvitel/rig.test.mjs` (`.\tests.ps1 Node`).

## Le schéma d'ensemble

Plan « Jarvitel chez les greffiers » (plan-9741df71, 19/12/2026). Le serveur RIG V3 est le seul point de rencontre :
l'application et le relais s'y connectent, chacun de son côté ; **personne n'appelle le poste de l'agent, ni Autowin**.

```
 Poste du greffier (RDS)                Serveur RIG V3 (Amitel)              Machine d'Autowin (Amitel, change parfois)
 ───────────────────────                ───────────────────────              ──────────────────────────────────────────
 RigV3Desktop                           base commune (SOC-027)               relais.mjs ──(autowin-client.mjs)──> Autowin
  barre Jarvitel ── dépose le message ─> boîte Jarvitel <── prend, répond ── (clé de relais)            │ tour de Jarvitel
                 <─ lit la réponse ────                                                                    ▼
  mains (abonnement) <─ appel d'outil ── mains Jarvitel <── lire / agir ──── rig.mjs (à côté du relais, clé de relais)
                     ── résultat ──────>                ── résultat ──────>
  carte Confirmer / Refuser, journal « (par Jarvitel) », écran relu
```

- **Sens des connexions** : toutes sortantes, vers le serveur (session Windows de l'agent pour l'application ; clé de
  relais `X-RigV3-Jarvitel-Cle` pour le relais et `rig.mjs`). Rien n'écoute sur le poste de l'agent ni chez Autowin.
- **Un échange** = un fil Autowin, rattaché à l'agent, au greffe et à la session de l'application qui l'a ouvert : un
  appel d'outil ne va qu'à cette application.
- **Déplacer Autowin** = relancer Autowin et le relais ailleurs (section « Déplacer Autowin ») : l'application et le
  serveur ne changent pas.

Sections du détail : « L'application : le chat passe par le serveur » (barre), « Le serveur, point de rencontre »
(boîte), « Le relais, à côté d'Autowin », « Les mains passent par le serveur » (outils).

## Ce qu'il faut sur un poste de greffier

**RigV3Desktop, et rien d'autre** : la version posée (dossier de l'application, hors de tout dépôt), avec l'adresse du
serveur RIG V3 qu'elle a déjà, et la session Windows de l'agent.

- Ni Autowin, ni Node.js, ni dépôt de RIG, ni clé de relais, ni port ouvert, ni fichier de porte. L'application ne lance
  aucun programme pour Jarvitel et ne lit rien d'Autowin.
- `RIGV3_AUTOWIN` ne sert qu'au carnet (`Pont/CarnetJarvitel.cs`, démo interne d'Amitel) : absent du poste, la barre est
  la même, sans le bouton « Carnet ».
- Sans relais vivant, la barre dit « Jarvitel n'est pas joignable pour le moment. Votre message est gardé : il partira dès
  son retour. » ; le message part au retour du relais, sans rien faire sur le poste.
- En démonstration (sans serveur), la barre dit que Jarvitel n'y est pas disponible.

**Essai réel du 19/12/2026 (lot 5, plan-9741df71)**, comme chez un greffier : l'application copiée de sa sortie de
compilation dans `%TEMP%` (aucun dépôt git), branchée au serveur d'une copie de travail (clé de relais tirée au hasard),
au nom d'arthur.lepley, sur un bureau caché, `RIGV3_AUTOWIN` vers un dossier vide ; le relais lancé par
`lancer-relais.ps1 -EnFond` à côté de l'Autowin du poste, ses réglages dans les variables de l'utilisateur Windows.
- « traite les commandes web du jour », tapé dans la barre : « Jarvitel réfléchit… », puis la carte « Valider 2
  commande(s) web au nom de Arthur LEPLEY ; 151 à voir » (JRV1218R-03 et -04, commandes de la copie de dev). Confirmer :
  les deux validées (base : 98 → 100 validées), le journal lit « Arthur LEPLEY (par Jarvitel) a modifié la commande web
  JRV1218R-03 » (colonne `Jarvitel` = le fil conv-2876), l'écran Commandes web ouvert passe seul de 154 à 152 à traiter
  et de 96 à 98 validées, et la réponse dit ce qui est fait et ce qui reste.
- Second essai (JRV1218R-05), Refuser : « Refusé : rien n'a été écrit. » ; comptes, commande et journal inchangés.
- Relais arrêté (`-Arreter`), puis 60 s : un message tapé → « pas joignable… gardé ». Relais relancé depuis une copie
  d'`Outils/Jarvitel` hors de tout dépôt : le message part, la réponse s'affiche ; l'application n'a pas été touchée
  (même processus) et son seul enfant est son moteur d'affichage (WebView2).
- Deux défauts trouvés et corrigés : le tour de Jarvitel n'avait ni l'adresse du serveur ni la clé (`rig.mjs`, section
  « Pour Autowin »), et rien ne lui disait où était `rig.mjs` (le relais le lui dit, section « Le relais »).

**Rejoué sur le code corrigé** (même jour, 12:41–12:51, même montage ; Autowin lancé bien avant la pose des réglages) :
carte « Valider 2 commande(s) » pour JRV1218R-05 et -06, Confirmer → base 100 → 102 validées, journal « Arthur LEPLEY
(par Jarvitel) a modifié la commande web JRV1218R-05 » (fil conv-2879), écran 154 → 152 à traiter ; le message reçu par
Autowin nommait le `rig.mjs` du relais par son chemin entier. JRV1218R-07 refusée : comptes et journal identiques.
Relais arrêté → `joignable : false`, « pas joignable… gardé » ; relancé depuis une copie hors dépôt → le message gardé
part aussitôt, la réponse s'affiche, et le message relayé nomme le `rig.mjs` de cette copie. Même processus
d'application du début à la fin. La clé ne figure ni dans les fils d'Autowin, ni dans les journaux du relais et du serveur.

## Pour Autowin

```
node Outils/Jarvitel/rig.mjs outils                           # le catalogue : nom, description, écriture, paramètres
node Outils/Jarvitel/rig.mjs lire contexte                    # l'agent, le greffe, l'écran ouvert, la date du jour
node Outils/Jarvitel/rig.mjs lire ecrans '{"metier":"RCS"}'   # un outil de lecture, paramètres en JSON
node Outils/Jarvitel/rig.mjs agir <outil> '{"...":"..."}'     # un outil d'écriture : attend l'accord de l'agent
node Outils/Jarvitel/rig.mjs attendre <id>                    # reprend l'attente d'une demande d'écriture
```

`rig.mjs` tourne sur la machine d'Autowin, dans le dépôt RigV3Desktop (Node 18 ou plus, sans dépendance). Il appelle le
serveur RIG V3, jamais le poste de l'agent : le serveur remet chaque appel à **l'application qui a ouvert l'échange**, et à
elle seule (section « Les mains passent par le serveur »).

| Variable | Rôle |
|---|---|
| `RIGV3_SERVEUR` | l'adresse du serveur RIG V3 (`http://…` ou `https://…`), la même que celle du relais |
| `RIGV3_JARVITEL_CLE` | la clé du relais (`Jarvitel:CleRelais` du serveur). Elle ne sort jamais : ni sur stdout, ni sur stderr |

- **Où `rig.mjs` lit ces deux réglages** : dans son environnement s'il en porte au moins un, sinon dans les **variables
  de l'utilisateur Windows** (`HKCU\Environment`, relues à chaque appel), là où « Déplacer Autowin » les pose et où
  `lancer-relais.ps1` les relit aussi. Jamais l'un de chaque côté : une clé n'ouvre que son serveur. Pourquoi : Autowin
  lance `rig.mjs` dans l'environnement de SON démarrage ; au parcours du lot 5 (plan-9741df71), Autowin tournait déjà
  quand les réglages ont été posés, son tour n'avait ni l'un ni l'autre, et toute tâche s'arrêtait là (code 1,
  « RIGV3_SERVEUR manque »). Après un changement de clé ou d'adresse, relancer le relais ; relancer aussi Autowin s'il
  avait été lancé avec l'ancienne valeur dans son environnement (elle passe avant celle de l'utilisateur).
  Sans l'un ni l'autre : le fichier que `donnees-dev.ps1` pose sur un poste de développement (section « Sur un poste de
  développement »).
  Banc : `Outils/Jarvitel/rig.test.mjs` (`.\tests.ps1 Node`) : le tour l'emporte, sinon l'utilisateur, jamais un de
  chaque, codes 1 et 3 ; la lecture par `reg.exe` y est jouée sur une clé de test sous `HKCU\Software`, effacée ensuite,
  jamais sur `HKCU\Environment`.
- **Quel `rig.mjs`** : celui qui est à côté du relais. Le relais remplace la commande `node Outils/Jarvitel/rig.mjs` du
  message de l'application par son chemin entier (section « Le relais »), car le tour de Jarvitel tourne dans le dossier
  d'Autowin, pas dans un dépôt de RIG.
- **L'échange visé** : `--fil <conv-N>`, sinon le fil qu'Autowin pose dans le tour : `AUTOWIN_CONVERSATION_ID` dans un run,
  sinon `AUTOWIN_FIL_DU_CHAT` dans un tour de chat (c'est là que Jarvitel répond à l'agent : Autowin n'y pose que celui-là).
  Le premier lisible (`conv-N`) l'emporte. Sans fil lisible, rien ne part (code 1). C'est aussi ce qui fait écrire « par
  Jarvitel » au journal (section « La trace des écritures »).
- `--app` n'existe plus (code 1) : on ne choisit pas une application, on vise un échange.
- Les paramètres : un objet JSON, ou `@fichier.json`. Une clé inconnue ou un paramètre obligatoire absent est refusé
  (code 1) : relire `outils`.
- Sortie : un objet JSON sur stdout (`echange`, puis le résultat ; ou `{ erreur, motif, code }`), une phrase sur stderr.
- **Commencer par `lire contexte`** : il dit qui est l'agent, sur quel greffe, et ce qu'il regarde.
- **Écrire** : `agir` prépare (rien n'est écrit), la carte Confirmer / Refuser apparaît dans la barre de l'agent, et la
  commande attend sa décision. Confirmé : l'écriture a lieu, le résultat sort (code 0). Refusé, ou 10 min sans réponse :
  rien n'est écrit, `refusé par l'agent` (code 5). Ne jamais réessayer une écriture refusée sans que l'agent le demande.
  Si la commande est coupée pendant l'attente, `attendre <id>` la reprend (l'id est dans le message de stderr), depuis
  le même échange : une demande d'un autre échange n'existe pas pour lui.

| Code | Sens |
|---|---|
| 0 | fait |
| 1 | mauvais usage : arguments, paramètres refusés, lecture passée par `agir` ou écriture par `lire`, aucun échange visé, `--app` |
| 2 | application absente : aucun échange n'a ce fil, l'application qui l'a ouvert est fermée ou n'a pas répondu à temps, ou le serveur RIG ne répond pas |
| 3 | clé absente (`RIGV3_JARVITEL_CLE`), refusée par le serveur, ou serveur sans clé (routes fermées) |
| 4 | outil inconnu |
| 5 | refusé par l'agent (ou sans réponse dans les 10 min) : rien n'est écrit |
| 6 | erreur de l'outil (son message dit pourquoi) |

## Les outils

| Outil | Écrit ? | Ce qu'il fait |
|---|---|---|
| `contexte` | non | l'agent (compte, nom, service), le greffe, l'écran montré, les onglets ouverts, l'affaire ouverte, la date du jour |
| `ecrans` | non | les écrans de RIG : code, titre, opérations du menu, métier (RCS, Judiciaire, Endettement, Tous), construit ou à venir. Paramètres : `metier`, `seulementConstruits` |
| `ouvrir-ecran` | non | ouvre un écran dans l'application de l'agent, par le geste du menu. Paramètre : `code` (donné par `ecrans`). Rien n'est écrit en base |
| `commandes-web-du-jour` | non | les commandes web du jour : tout le stock à traiter reçu jusqu'au jour dit (dont combien reçues ce jour-là, combien plus anciennes) et les comptes des autres tuiles. Voir [Commandes web](#commandes-web) |
| `commandes-web-examiner` | non | une commande : son détail, les dossiers qu'on peut lui rattacher (avec leur clé) et ce qui ferme Valider |
| `commandes-web-traiter` | oui | traite des commandes comme l'automate : la carte dit « je valide » et « à voir » ; confirmé, Valider est joué au nom de l'agent |
| `commandes-web-mettre-en-attente` | oui | met une commande à traiter en attente (motif facultatif) |
| `commandes-web-rejeter` | oui | rejette une commande à traiter ou en attente (motif obligatoire) ; Infogreffe reçoit le même courriel qu'à l'écran |
| `ecrans-main` et les outils des écrans faits main | lecture et écriture | Réquisitions, Arrivée du courrier, Demandes, Clôture, Factures, Encaissements, Dépôts judiciaires, Audiences, Gestion des audiences, Rédaction : voir [Écrans faits main](#écrans-faits-main) |
| `ecran-decrire`, `ecran-chercher`, `ecran-fiche` | non | un écran généré (descripteur de `Pont/EcransGeneres/`) : sa description et ses gestes, ses lignes, la fiche d'une ligne. Voir [Écrans générés](#écrans-générés) |
| `ecran-geste`, `ecran-lot` | oui | un geste d'un écran généré sur des lignes (ou une création) ; le même geste par lot, une ligne par objet |
| `dca-a-traiter`, `dca-analyser`, `dca-examiner`, `dca-reclamer`, `dca-valider` | les deux derniers | les dépôts de comptes dématérialisés qui attendent le greffier, leur analyse prouvée, puis la réclamation ou la validation préparées, que le greffier confirme. Voir [Analyse des dépôts de comptes](#analyse-des-dépôts-de-comptes) |

`ecrans` lit les mêmes sources que `docs/formation/ecrans-par-metier.md` (le menu, le métier de chaque écran, ce qui
est construit) : le banc vérifie que chaque écran RCS du document est rendu par l'outil.

<!-- Chaque lot du plan ajoute ici la ligne de ses outils, et sa section plus bas si elle a des règles propres. -->

## Commandes web

Code : `Pont/OutilsJarvitelCommandesWeb.cs` (lot 2 du plan). Les outils jouent les routes de l'écran « Commandes web »
(`PROC_COMMANDES_WEB`), au nom de l'agent, et rien d'autre. Les noms ont des tirets (`commandes-web-du-jour`) : le
catalogue n'accepte pas les points. Banc : `tests/CommandesWebCheck`, section 12 (`BaseJarvitel.cs`).

<!-- fix-ok: parcours du lot 4 (18/12/2026) : six essais sur six (conv-2822 à conv-2828) ne traitaient que les commandes reçues le
     jour même ; les paramètres renommés (seulementRecuesCeJour, seulementRecuesAujourdhui, recuesCeJour) et la carte repliée sont
     documentés ici tels que le code les porte. -->
**« Traite les commandes web du jour »**, pas à pas. Pour un greffier, « les commandes du jour » sont **tout le stock à
traiter reçu jusqu'à aujourd'hui inclus** (décision du plan, 18/12/2026) : `seulementRecuesAujourdhui` seulement si
l'agent dit « reçues aujourd'hui ». Les sorties ne disent jamais « N du jour » pour les seules reçues aujourd'hui, mais
« reçue(s) ce jour-là » (champ `recuesCeJour`) : au parcours du lot 4, Jarvitel prenait sinon ces seules commandes pour
« les commandes du jour » de l'agent. Quand la demande ne couvre pas tout le stock, la carte le dit (« Hors de cette
demande, N autre(s) commande(s) du jour restent à traiter : … reçue(s) aujourd'hui, … plus ancienne(s). »). La réponse
à l'agent dit combien étaient reçues aujourd'hui et combien plus anciennes, ce qui est validé et ce qui reste à voir.

```
node Outils/Jarvitel/rig.mjs lire commandes-web-du-jour                        # les commandes du jour (le stock) : reçues ce jour-là, plus anciennes
node Outils/Jarvitel/rig.mjs agir commandes-web-traiter                        # tout le stock, comme l'automate : la carte je valide / à voir
node Outils/Jarvitel/rig.mjs lire commandes-web-examiner '{"commande":3195403}'  # une « à voir » : ses propositions
node Outils/Jarvitel/rig.mjs agir commandes-web-traiter '{"commandes":[3195403],"rattachements":[{"commande":3195403,"dossier":"D3195004"}]}'
```

- **`commandes-web-du-jour`** — paramètres `date` (AAAA-MM-JJ, défaut aujourd'hui) et `seulementRecuesCeJour`. Le stock =
  les commandes à traiter (état A) du tableau « À traiter », reçues jusqu'à ce jour inclus, la plus ancienne d'abord
  (au plus les 500 de l'écran ; le résumé le dit au-delà). Chaque commande : `id` (ce que les autres outils
  attendent : une référence peut porter plusieurs commandes), référence, date, origine, famille, dénomination, SIREN,
  et ce que le **dernier passage de l'automate** a trouvé (`rapprochement`, `raison` mot pour mot) — « pas encore
  examinée » quand il n'est jamais passé. Les comptes « Mise en attente », « Validée », « Commandes manuelles ».
- **`commandes-web-examiner`** — `commande` (l'id), `dossier` facultatif (une clé `D…`/`N…` : Valider s'ouvrirait-il
  en l'y rattachant ?), `recherche` facultative (les mots du champ du dossier de l'écran). Rend la commande, ses
  `propositions` (dossiers RCS `D…` et non-inscrits `N…`, le plus vraisemblable d'abord) et `valider` : `seValide`,
  `manque` (mot pour mot, `Metier/EscalierCommande.cs`), les `marches`, le dossier retenu, les documents, l'envoi.
- **`commandes-web-traiter`** (écriture) — `commandes` (des id ; absent = tout le stock à traiter jusqu'à aujourd'hui,
  comme l'automate), `seulementRecuesAujourdhui`, `rattachements` (`[{"commande": id, "dossier": "D…"}]`, tirés d'`examiner` :
  ils remplacent le rapprochement direct ; une commande nommée là est préparée même absente de `commandes`).
  - **Préparer** = la préparation de l'automate, la même fonction (`AutomateCommandesWeb.PreparerAsync`, par la route
    `RoutesTraitementCommandesWeb.Preparer`) : rapprochement direct à un seul dossier, choix par défaut de l'écran,
    règle qui ferme Valider. Rien n'est écrit, ni au journal ; le réglage allumé/éteint de l'automate n'est pas lu.
  - **La carte** : le résumé (« Valider 2 commande(s) web au nom de … ; 1 à voir, rien n'y est écrit. ») puis une ligne
    par commande, d'abord `Je valide <référence> (<dénomination>, commande <id>) sur le dossier <gestion> <nom>[ (choisi)]
    : <documents> ; envoi <courrier, et mail d'office>.`, ensuite `À voir <référence> (…) : <ce qui manque, mot pour mot>`.
    Rien à valider : aucune carte, la porte répond `rien-a-ecrire` et le résumé porte les lignes « À voir ».
  - **Exécuter** (après « Confirmer ») : le geste Valider de l'écran (`RoutesTraitementCommandesWeb.Valider`), une
    commande après l'autre, au nom de l'agent (son nom en demande, son identifiant RIG v2 sur la commande, le journal
    à son nom) ; jamais au nom de l'automate. Rend `validees` (message du serveur, `avertissement` quand les documents
    n'ont pas été édités ou le mail pas demandé), `refusees` (motif du serveur, les suivantes continuent) et `resume`.
- **`commandes-web-mettre-en-attente`** (écriture) — `commande`, `motif` facultatif (500 caractères au plus). Une
  commande à traiter seulement ; ni une saisie au guichet ni une commande déjà en attente (refus avant toute carte).
- **`commandes-web-rejeter`** (écriture) — `commande`, `motif` **obligatoire**. À traiter ou en attente. Le serveur
  envoie le même courriel à Infogreffe qu'à l'écran (`RejetCommandesWeb.cs`) ; son message dit s'il est parti.

Mise en attente et rejet se préparent comme les écrans faits main (lot 8) : les contrôles locaux d'abord (leur message
nomme la commande et son état), puis **le même geste envoyé au serveur avec « Vérifier »** (`GesteEcran.Verifier`) : il
relit la commande sur la base du moment, joue les contrôles de RIG v2 et annule avant d'écrire (rien en base, rien au
journal, aucun courriel : celui du rejet ne part qu'après un rejet écrit). Refusé — par exemple la commande traitée
entre-temps sur un autre poste — : erreur de l'outil (code 6) avec le message du serveur, **aucune carte**. Passé : la
carte se termine par « Contrôles de RIG v2 vérifiés par le serveur : rien n'est écrit avant votre accord. ».
**Exécuter** rejoue ce geste tel quel, sans « Vérifier » ; un refus du serveur à ce moment sort aussi en erreur (code 6),
rien n'est écrit. Banc : `tests/CommandesWebCheck/BaseJarvitel.cs` (section G, un « autre poste » qui traite la
commande juste avant le geste : seul le serveur peut refuser).

**L'écran Commandes web ouvert se relit** après chaque écriture confirmée et faite par Jarvitel (lot 8) : la porte lève
`Ecrit` (jamais pour un refus, une expiration ou un échec), la fenêtre principale poste `jarvitel-ecriture` à sa page et
à celle de chaque onglet sorti (`MainWindow.xaml.cs`), et l'écran demande à sa session le geste `Relire`
(`web/src/ecrans/EcranCommandesWeb.tsx`, `Pont/EcranCommandesWebBase.cs`) : la base est relue pour son onglet, ses
filtres et sa commande ouverte, qui restent les siens. Bancs : vitest `EcranCommandesWeb.test.tsx`
(« une ecriture de Jarvitel… »), `tests/CommandesWebCheck` (l'écran ouvert relu après « traiter »),
`tests/JarvitelPorteCheck` (`Ecrit` une seule fois, pour l'exécution réussie).

**Pour un banc** : `ClientServeur.Actif` se lit une seule fois par processus. Un banc qui l'a déjà lu nul (section 5
de `CommandesWebCheck`, en démonstration) pose son client par `OutilsJarvitelCommandesWeb.Serveur` ; l'agent et le
greffe s'ouvrent comme au lancement (`SessionAgent.PreparerAsync(() => client, ["/g<greffe>"], "<greffe>")`).

## Écrans faits main

Code : `Pont/OutilsJarvitelEcransMain.cs` (lot 6 du plan). Les écrans du pont qui ne sont pas générés (`Pont/Ecran*.cs`), hors
Commandes web (section précédente) et écrans générés. Banc : `tests/EcransMainBaseCheck`, section 33 (`Jarvitel.cs`), sur sa base
jetable. `lire ecrans-main` rend ce tableau à Autowin ; le banc vérifie que chaque écran et chaque outil de l'inventaire du code est
nommé ici.

**Lecture** : la vue de l'écran, résumée — les lignes utiles (au plus `max`, 50 par défaut, 500 au plus), les listes de choix, le
message, un `resume` en une phrase ; jamais le JSON brut de la vue. `mode` : `serveur` (base du greffe), `demonstration` (aucun
serveur : ce sont les exemples de l'écran, et le résumé le dit), `sans-greffe`, `refuse`, `erreur` (le motif, aucune ligne).

**Écriture**, en deux temps :

- **Préparer** = la vue après sélection et les contrôles de l'écran (ce que ses listes proposent, ce qu'il grise : un mode d'arrivée
  hors de la liste, un certificat de non-faillite sur un dossier radié, une demande qui n'est pas en cours…), puis le **même geste
  envoyé avec « Vérifier »** : le serveur joue les contrôles de RIG v2 et s'arrête avant sa première écriture (transaction annulée,
  aucun numéro consommé). Un refus sort en erreur de l'outil (code 6), avec le motif du serveur et ses champs : aucune carte. Sinon la
  carte dit ligne à ligne ce qui sera écrit ; sa dernière ligne dit que les contrôles de RIG v2 sont passés.
- **Exécuter** (après « Confirmer ») = ce geste tel que vérifié, sans « Vérifier » : ce qui a été contrôlé est ce qui est écrit. Rend
  `message` (celui de l'écran), `ids` (le numéro créé), `avertissement`, `editions` et `relu` (Réquisitions relit la commande comme
  l'écran).
- **Sans serveur** (démonstration) : l'outil d'écriture le dit (« démonstration — RIG n'est branché sur la base d'aucun greffe ») et
  ne prépare rien.

| Écran | Code | Gestes de lecture | Gestes d'écriture | Outils de Jarvitel | Ce qui manque |
|---|---|---|---|---|---|
| Réquisitions | `PROC_REQUI` | Rechercher, ajouter au panier, sélectionner, articles, Guichet | Terminer (la commande de documents) | `requisitions-chercher`, `requisitions-commander` | cases d'inscription par type, DJ, navire, BE, opposition, nom de la demande ; choix d'un client (RIG v3 : guichet seul) |
| Arrivée du courrier | `PROC_ARRIVEE` | Trouver (filtres), Exporter | Enregistrer une arrivée | `arrivee-lire`, `arrivee-enregistrer` | l'export (un fichier sur le poste) |
| Demandes | `PROC_DEMANDE` | Trouver (filtres) | Supprimer l'état en cours | `demandes-lire`, `demandes-supprimer-etat-en-cours` | — |
| Clôture | `PROC_CLOT` | Affaires (dates), Enrôlements, Convocations à imprimer | Enrôlement sur saisine d'office, Enrôlement sur requête, Courrier aux débiteurs, Convocations à imprimer, Liste préparatoire | `cloture-lire`, `cloture-enrolements`, `cloture-enroler`, `cloture-courrier-debiteurs`, `cloture-convoquer`, `cloture-liste-preparatoire` | l'enrôlement sur requête (une saisie d'instance par PC, puis le récapitulatif) |
| Factures | `PROC_FACTURE` | Demande du dossier | Valider la facture | `facture-lire`, `facture-valider` | — |
| Encaissements | `PROC_ENCAISS` | Départ du dossier | Valider l'encaissement | `encaissement-lire`, `encaissement-enregistrer` | — |
| Dépôts judiciaires | `PROC_DEPOTJUD` | Instances, codes d'une instance | Nouvel événement survenu (dépôt) | `depots-jud-lire`, `depots-jud-deposer` | — |
| Audiences | `PROC_AUDIENCE` | Listes, audiences à venir | Créer l'audience | `audiences-lire`, `audiences-creer` | — |
| Gestion des audiences | `PROC_GESTAUDS` | Audiences supprimées, Rechercher | aucun (l'écran n'écrit rien) | `gestion-audiences-lire` | — |
| Rédaction d'une décision | `PROC_REDA` | Décisions, listes de la fiche | Valider une décision | `redaction-lire`, `redaction-valider` | la rédaction du document et ses états (pas repris par l'écran) |
| Ancienne touche, nouvelle touche | `PROC_TOUCHES` | Ouvrir, lignes d'un écran | aucun : fiche calculée dans l'application, sans base | aucun | rien d'utile au travail du greffe |
| Actes numérisés | `PROC_ACTES_NUM` | Trouver | Modifier « sans document » | aucun | tout |
| Acteurs | `PROC_ACTEUR_JUD` | Acteurs | Enregistrer les coordonnées | aucun | tout |
| Actualités | `PROC_ACTUALITES` | Ouvrir | gestes des actualités | aucun | tout |
| Archivage / radiation | `PROC_ARCHIRAD` | Dossiers | Bordereau | aucun | tout |
| BODACC | `BODACC` | Annonces, Chercher | aucun | aucun | la lecture |
| Coffre-fort | `PROC_COFFRE_FORT` | Dépôts | Relancer la transmission | aucun | tout |
| Consultation judiciaire | `PROC_CJUD` | Vue, XML d'un flux | Traiter | aucun | tout |
| Contrôle VidiGED | `PROC_CONTROLE_VIDIGED` | Contrôles | Reprendre de zéro | aucun | tout |
| Documents dématérialisés | `PROC_DOC_DEMAT` | Pièces | Modifier l'état | aucun | tout |
| Fiches clients | `PROC_FCLIENT` | Clients, fiche | Enregistrer la fiche | aucun | tout |
| GED judiciaire | `PROC_GEDJUD` | Documents, états | Modifier un document | aucun | tout |
| Messagerie | `PROC_GESTEMAIL` | Ouvrir, modèle | Enregistrer / activer un modèle, une liste | aucun | tout |
| Paramètres | `PROC_PARAMETRES` | Scanners, recherche sur le réseau | Choisir / activer un scanner, déclarer une imprimante ou un scanner (poste de l'agent) | aucun | tout (réglages du poste) |
| Ouverture d'un dossier RCS | `OUVERTURE_DOSSIER` | Derniers dossiers | Ouvrir — refusé en base, rien n'est écrit | aucun | rien à écrire : un dossier naît d'une formalité d'immatriculation (écran généré) |
| Télétransmissions (EDI) | `PROC_TELETRANS` | Flux | aucun | aucun | la lecture |
| Dossiers verrouillés | `PROC_VERROUS` | Verrouillés | aucun | aucun | la lecture |
| Fiches en conflit | `PROC_FICHES_CONFLIT` | Écarts, alerte | Marquer traité | aucun | tout |
| Qui voit quoi | `PROC_VISIBILITE_RECHERCHE` | Règles | Modifier les règles | aucun | tout |
| Tâches en lot | `PROC_TACHES_LOT` | Vue | gestes du lot, dans l'état local de l'accueil (démonstration), pas en base | aucun | tout : l'écran n'écrit pas en base |

**Les paramètres des outils d'écriture** (les objets imbriqués, que `outils` ne détaille pas) :

- `requisitions-commander` — `guichet` (obligatoire : RIG v3 ne reprend pas encore le choix d'un client, sans la case le serveur
  refuse au « Vérifier ») et `commandes` : `[{"siren":"516430001","kbis":2,"certifNonFaillite":1,"dateCertifNonFaillite":"2026-11-02"}]`.
  Champs d'une commande : `siren` (obligatoire), `dossier` (l'id de `requisitions-chercher`, seulement si le SIREN a plusieurs
  dossiers), `kbis`, `historique`, `das`, `certifNonFaillite`, `dateCertifNonFaillite`, `certifNonRcs`, `certifNonRsac`,
  `dateCertifNonRsac` (dates absentes = aujourd'hui, pas la date de démonstration que l'écran pré-remplit). Un dossier par commande.
- `arrivee-enregistrer` — `mode` (code de la liste de l'écran, `PTT` par défaut), `date` (absente = maintenant).
- `demandes-supprimer-etat-en-cours` — `numero`.
- `cloture-courrier-debiteurs`, `cloture-liste-preparatoire` — `pcs` (les `id` de `cloture-lire`), `facturer`, et `du` / `au` s'ils ont
  servi à la lecture (une PC hors de la grille de ces dates est refusée). `cloture-enroler` — en plus, `audiences` : une ligne par
  liquidateur des PC choisies, `[{"liquidateur":"…","dateAudience":"AAAA-MM-JJ","heureAudience":"HH:MM","classement":…,"heureAppel":…,"huissier":…}]`.
  `cloture-convoquer` — `instances` (les `id` de `cloture-enrolements` avec `convocationsAImprimer`).
- `facture-valider` — `dossier` : la facture de sa demande, avec les articles de la base.
- `encaissement-enregistrer` — `payeur`, `mode` (CH, VI…), `montant` (euros), `ventilations` `[{"affaire":…,"client":…,"montant":…}]`,
  et `dossier` (nomme les ventilations sur la carte ; l'affaire de sa première ventilation est l'affaire de départ, comme à l'écran),
  `date`, `banque`, `titre`, `commentaire`.
- `depots-jud-deposer` — `role`, `code` (un code que `depots-jud-lire` avec ce `role` propose), `date`, `certificat`.
- `audiences-creer` — `date`, `heure`, `type`, `chambre`, `section`, `classements` (des codes des `options` d'`audiences-lire`),
  `publique`, `nonDisponibleWeb`.
- `redaction-valider` — `decision` (l'`id` de `redaction-lire`) et `champs` : `{"Ressort":"<code>", "Date":"AAAA-MM-JJ", …}` ; une
  liste de la fiche n'accepte que ses codes.

## Écrans générés

Code : `Pont/OutilsJarvitelEcrans.cs` (lot 5 du plan). Les écrans décrits en données (`Pont/EcransGeneres/`, un descripteur par
procédure : files, fiches, saisies, référentiels, états, audiences, opérations), par leur pont `Pont/EcranGenere.cs` (lignes, recherche,
fiche, « Vérifier », geste, lot), au nom de l'agent. Les codes viennent de `lire ecrans` (`PROC_…`). Banc : `tests/EcransGeneresBaseCheck`,
section 10 (`Jarvitel.cs`), sur sa base jetable.

```
node Outils/Jarvitel/rig.mjs lire ecran-decrire '{"code":"PROC_GESTMODEPAIEMENT"}'          # forme, champs, gestes
node Outils/Jarvitel/rig.mjs lire ecran-chercher '{"code":"PROC_GESTMODEPAIEMENT","criteres":{"Type":"REG"}}'
node Outils/Jarvitel/rig.mjs agir ecran-geste '{"code":"PROC_GESTMODEPAIEMENT","geste":"Modifier","ids":["VI"],"valeurs":{"Libellé":"Virement bancaire"}}'
```

- **`ecran-decrire`** — `code`. La forme (`File`, `Consultation`, `Fiche`, `Saisie`, `Referentiel`, `Etat`, `Audience`, `Operation`),
  les groupes, les états (code et libellé), les `criteres` de recherche, les `colonnes` et `parametres`, les `parties` (étapes d'une
  saisie ou sections) et leurs champs : `cle` (ce que `valeurs` attend : `Section › Libellé` pour un champ de partie, le libellé pour
  une colonne, un paramètre ou un critère), `type`, `format` (date `AAAA-MM-JJ`, période `du|au`, montant `180.00`, case `oui`…),
  `options` d'une liste, `obligatoire`. Puis les **`gestes`** que l'écran offre, tels que sa forme les envoie : `geste` (le bouton),
  `type` (`Enregistrer`, `Creer`, `Ajouter`, `Modifier`, `Supprimer`, `Agir`, `Confirmer`, `Decider`), `nom` (le geste RIG v2 nommé),
  `vise` (aucune ligne, une, plusieurs cochées, ou la ligne à copier), `etats` (les états des lignes qu'il vise), `question` (celle que
  RIG v2 pose avant), `parLot` (vrai : `ecran-lot` le joue aussi).
- **`ecran-chercher`** — `code`, `texte`, `criteres` (par libellé de `criteres` ou de `parametres` ; un critère inconnu est refusé),
  `groupe`, `debut`, `max` (**50 par appel au plus**). Rend `lignes` (`id`, nom, précisions, groupe, état, cellules par colonne,
  `erreur` = la ligne rouge à corriger), `lues` (le total trouvé), `suite` (le `debut` de l'appel suivant ; vide : plus rien) et `mode` :
  `base` (la base du greffe), **`demonstration`** (aucun serveur, aucun greffe, ou un écran **sans lecteur** : ce sont les EXEMPLES du
  descripteur, noms fictifs, sans `id` — le résumé le dit, rien n'y est écrit) ou `erreur` (le motif du serveur). Comme l'écran : la
  base cherche pour les groupes qu'elle sait chercher, les autres lignes sont filtrées sur leur texte.
- **`ecran-fiche`** — `code`, `id`. Les champs de la fiche lue dans la base, clé `Section › Libellé`, `modifiable`, les sous-listes ;
  `demonstration` quand rien n'est lu (sans serveur, écran sans lecteur de fiche).
- **`ecran-geste`** (écriture) — `code`, `geste` (un `geste` d'`ecran-decrire`, sans casse), `ids` (les `id` d'`ecran-chercher` ;
  aucun pour une création, un seul pour un geste sur une ligne), `valeurs` (par `cle` ; une clé inconnue est refusée : l'écrivain
  l'ignorerait alors que la carte la montrerait).
- **`ecran-lot`** (écriture) — une saisie ou une audience `parLot` : `code`, `geste`, `lignes` (`[{"ids":[…],"valeurs":{…}}]`, une
  par objet, 100 au plus), `communes` (saisies une fois pour tout le lot). Ex. « Comptes annuels » : `{"code":"PROC_DCA","geste":"Créer",
  "communes":{"Exercices › Date de clôture":"2025-12-31"},"lignes":[{"valeurs":{"Dossier RCS › Numéro de gestion":"2001B26001"}}]}`.

**Écriture**, en deux temps (décision du lot 6, la même pour tout geste généré) :

- **Préparer** = les règles de l'écran d'abord (le geste existe, le nombre de lignes qu'il vise, une ligne rouge ou dans un état que
  le geste ne vise pas, les clés), puis le **même geste envoyé avec « Vérifier »** (`GesteEcran.Verifier`, `LotGestes.Verifier`) :
  l'écrivain du serveur joue les contrôles de RIG v2 et s'arrête avant sa première écriture (transaction annulée, aucun numéro
  consommé, rien au journal). Un refus sort en erreur de l'outil (code 6) avec le message de RIG v2 et ses champs en rouge ; aucune
  carte. Un lot dont une ligne est refusée est refusé entier, chaque ligne refusée nommée. Sinon la carte : `<geste> sur <n> lignes —
  <écran>, au nom de <agent>`, puis une ligne par objet (son nom et son `id`, tels que l'écran les montre), les valeurs saisies, la
  question de RIG v2 s'il en pose une, ce que RIG v2 a calculé, et « Contrôles de RIG v2 vérifiés par le serveur, sans rien écrire ».
- **Exécuter** (après « Confirmer ») = ce geste tel que vérifié, sans « Vérifier » : ce qui a été contrôlé est ce qui est écrit. Rend
  `message` (celui de l'écran), `ids` (un objet créé porte son numéro), `avertissement`, `editions`, l'écran que le geste ouvrirait, le
  fichier que l'écran enregistrerait (Jarvitel ne l'enregistre pas). Un lot rend chaque ligne (`fait`, `message`) : une ligne refusée
  à l'exécution n'annule pas les autres, chacune dans sa transaction.
- **Démonstration, jamais présentée comme écrite** : sans serveur ou sans greffe, l'outil d'écriture le dit (« démonstration — RIG
  n'est branché sur la base d'aucun greffe ») ; un écran **sans écrivain** pour ce geste aussi (« démonstration — aucun écrivain ne
  joue … sur cet écran ») ; aucune carte n'est montrée.

**Pour un banc** : `OutilsJarvitelEcrans.Serveur` (comme `OutilsJarvitelCommandesWeb.Serveur`) pose le client du banc ; l'agent et
le greffe s'ouvrent par `SessionAgent.PreparerAsync`.

## Analyse des dépôts de comptes

Code : `Pont/OutilsJarvitelAnalyseDca.cs` (lot 21 du plan-d1e0a60a ; l'analyse : `docs/analyse-dca/cadrage.md`). Pour « traite les
dépôts des comptes en attente » ou « traite le dépôt de X » : les outils passent par les routes du panneau « Analyse du dépôt »
(`Pont/AnalyseDca.cs`) et par la liste et le geste de l'écran « Comptes annuels » (`PROC_DCA`), au nom de l'agent, rien d'autre.
Banc : `tests/AnalyseDcaJarvitelCheck`.

| Outil | Écrit ? | Ce qu'il fait |
|---|---|---|
| `dca-a-traiter` | non | les dépôts dématérialisés (INPI, CREFO) qui attendent le greffier (`dossier` absent), ou tous les flux d'un dossier (`dossier` = numéro de gestion ou SIREN) ; chacun : `flux`, `demande`, `dossier`, état de la demande, synthèse de la dernière analyse (prêt à valider, à revoir, à réclamer, impossible, pas encore analysé), version du moteur, `suite` (l'outil à appeler ensuite). `debut`, `max` (20, 50 au plus) |
| `dca-analyser` | non | lance l'analyse du `flux` (ou la refait avec `relancer`) et rend sa synthèse ; après 20 s, « en cours » : `dca-examiner` la relit. Une analyse finie et à jour est rendue sans être refaite |
| `dca-examiner` | non | l'analyse du `flux` : synthèse, chaque contrôle avec son verdict et sa preuve (valeur trouvée, attendue, et d'où : champ de base, ou pièce, page et phrase citée), `resteAuGreffier` (non conformes et « je ne sais pas », avec la raison), le texte de réclamation proposé |
| `dca-reclamer` | oui | « Réclamer » de l'étape « Réclamation ou refus » sur le dépôt analysé : `dossier`, `flux`, `codeMotif` (choisi par le greffier ; `9LIB`, motif à saisie libre, dans RIG_DEV), `montantManquant` pour un `9PAY…` ; le motif est le texte proposé par l'analyse |
| `dca-valider` | oui | « Valider le dépôt » du dépôt analysé (`dossier`, `flux`), seulement si sa dernière analyse, à jour, est « Prêt à valider » ; sinon refus avec la raison |

- **`dca-analyser` est une lecture** : le moteur n'écrit que dans ses propres tables (`soc.AnalyseDepot`, la trace d'une lecture et
  sa version), jamais dans le dossier ni dans `v2.*` ; le bouton « Lancer l'analyse » du panneau ne demande pas de confirmation non
  plus. La lecture IA suit le réglage du serveur (`AnalyseDepots:LectureIa`, fermée par défaut : aucune pièce envoyée).
- **Sur le dépôt analysé seulement** (règle du lot 20) : le geste de l'écran retrouve la demande par la date de clôture ; l'outil
  saisit celle du flux analysé et **refuse** si le geste porterait sur un autre dépôt (flux plus récent du même exercice, demande
  validée ou refusée, flux sans clôture), ou si le flux n'est pas un flux du `dossier`. Aucune carte.
- **Deux temps**, comme les autres gestes : Préparer = le geste en « Vérifier » (contrôles de RIG v2, rien d'écrit) puis la carte
  (dépôt visé : flux, demande, dossier, exercice ; l'analyse ; le motif ; la date d'arrivée = réception du flux, sauf `dateArrivee`).
  Exécuter, après le « Confirmer » de l'agent, **relit** le flux et l'analyse : changés depuis la carte, rien n'est écrit. C'est le
  greffier qui valide ; Jarvitel prépare. Des avertissements de RIG v2 (dossier radié, exercice voisin non déposé…) refusent la
  préparation et le disent : `malgreAvertissements: true` seulement si le greffier les accepte (la case de l'écran).
- Chaque écriture se lit « par Jarvitel » au journal des gestes (`ClientServeur.AuNomDeJarvitel`, comme les autres outils).

```
node Outils/Jarvitel/rig.mjs lire dca-a-traiter                                  # les dépôts qui attendent le greffier
node Outils/Jarvitel/rig.mjs lire dca-a-traiter '{"dossier":"2024B01668"}'       # « traite le dépôt de X »
node Outils/Jarvitel/rig.mjs lire dca-analyser '{"flux":89220}'
node Outils/Jarvitel/rig.mjs lire dca-examiner '{"flux":89220}'
node Outils/Jarvitel/rig.mjs agir dca-reclamer '{"dossier":"2024B01668","flux":89220,"codeMotif":"9LIB"}'
node Outils/Jarvitel/rig.mjs agir dca-valider '{"dossier":"2024B01668","flux":89220}'
```

## Pour l'équipe : ajouter un outil

Un outil est une méthode **statique publique** marquée `[OutilJarvitel]`, trouvée par réflexion comme `[JSInvokable]`.
Chaque sujet a son fichier (`Pont/OutilsJarvitel<Sujet>.cs`) : aucune liste centrale à éditer. Ses paramètres sont
**un record** ; le catalogue décrit chaque propriété (nom JSON, type, `[Description]`, obligatoire si elle n'a ni
valeur par défaut ni `?`). L'outil appelle les méthodes du pont qui existent déjà (`ClientServeur.Actif`,
`SessionAgent.CodeGreffe`) : jamais de route ni d'en-tête à lui.

```csharp
public sealed record ParametresDossier([Description("le numéro du dossier, ex. 2026B00490")] string Numero);

[OutilJarvitel("dossier", Description = "Lit la fiche d'un dossier RCS du greffe ouvert.")]
public static Task<FicheDossier> Dossier(ParametresDossier p) => ...;   // lecture : rend ce qu'il lit
```

Un outil qui **écrit** se déclare en deux temps ; la porte impose l'ordre :

```csharp
[OutilJarvitel("valider-commande", Description = "...", Ecriture = true, Executer = nameof(ValiderCommande))]
public static async Task<PlanEcriture> PreparerValidation(ParametresCommande p)
{
    // Contrôles (les « Vérifier » de l'écran quand il en a). RIEN n'est écrit ici.
    // Un contrôle bloquant lève une exception : son message va à Autowin (code 6), aucune carte n'est montrée.
    return new PlanEcriture("Valider la commande 1234", ["Facture 56 € à M. Dupont", "Kbis envoyé par mail"], donnees);
}

private static async Task<object?> ValiderCommande(PlanEcriture plan) { /* écrit, avec plan.Donnees */ }
```

- `Resume` et chaque ligne de `Lignes` sont ce que l'agent lit sur la carte : des phrases de greffier, pas du code.
- `Donnees` reste dans l'application (jamais envoyé à Autowin ni à la page) : c'est ce que l'exécution relit.
- Aucune ligne = rien à écrire : la porte répond `rien-a-ecrire` sans rien demander à l'agent.
- Une déclaration fautive (nom hors `[a-z0-9-]`, doublon, description vide, écriture sans `Executer`) est refusée au
  premier appel de la porte, avec le nom de la méthode.
- Prouver un outil d'écriture : un banc sur base jetable (`tests/CommandesWebCheck`, `tests/EcransMainBaseCheck`,
  `tests/EcransGeneresBaseCheck`) ou la copie de dev, jamais la base d'un greffe.

## Les mains passent par le serveur

Plan-9741df71, lot 4 (19/12/2026), décisions 3, 4 et 5. Les greffiers n'ont que RigV3Desktop, sur les serveurs RDS ; Autowin
reste chez Amitel. **Rien n'écoute sur le poste de l'agent** : ni port, ni fichier de porte, ni jeton (la porte TCP 127.0.0.1
et `porte-jarvitel-<pid>.json` sont retirés). Un seul chemin, en dev comme chez le greffe :

```
rig.mjs (machine d'Autowin) --clé + fil--> serveur RIG V3 --appel--> application de l'échange (abonnée, connexion sortante)
                            <--résultat--                <--résultat--
```

**L'application** (`Pont/AbonnementJarvitel.cs`, branché par `MainWindow` quand l'agent est admis sur un greffe) s'abonne
aux appels d'outils de **ses** échanges : `GET /socle/{greffe}/mains-jarvitel/appels?session=…&attente=25` (attente longue,
session `ChatJarvitel.Session`, la même que celle de ses dépôts dans la boîte). Elle joue chaque appel avec le cœur de ses
mains (`PorteJarvitel.TraiterAsync`, sur le fil de la fenêtre) et rend le résultat :
`POST /socle/{greffe}/mains-jarvitel/appels/{appel}/resultat` `{session, code, corps}`. À la fermeture :
`POST /socle/{greffe}/mains-jarvitel/fin` `{session}`.
- Tant que le serveur tient l'abonnement, `ChatJarvitel.AvecSesMains` est vrai (dès la première prise, faite sans
  attente) : Jarvitel fait une tâche au lieu de l'expliquer. Serveur muet : faux, et l'abonnement reprend seul (1 s, 2 s…
  30 s). Un refus du serveur (route absente, agent refusé) part une fois au journal technique (SOC-017).
- En démonstration (sans serveur), sur l'écran de choix du greffe ou sur l'écran de refus : pas de mains.

**Le serveur** (`Serveur/Socle/Jarvitel/ModuleMainsJarvitel.cs`, adresses dans `Contrats/Jarvitel/MainsJarvitel.cs`) :

| Route (clé du relais, en-tête `X-RigV3-Jarvitel-Cle`) | Ce que rig.mjs demande |
|---|---|
| `GET /jarvitel/mains/{fil}/outils` | le catalogue |
| `POST /jarvitel/mains/{fil}/lire/{outil}` | un outil de lecture ; corps = ses paramètres (1 Mo au plus) |
| `POST /jarvitel/mains/{fil}/agir/{outil}` | un outil d'écriture : préparé, mis en attente de l'agent (202) |
| `GET /jarvitel/mains/{fil}/demandes/{id}` | l'état d'une demande d'écriture de cet échange |

- **L'application de l'échange, et elle seule.** Le serveur lit l'échange du fil (`BoiteJarvitel.EchangeDuFilAsync`) et ne
  remet l'appel qu'à l'abonnement de **même agent, même greffe, même session** que l'échange (`CleMains`). L'échange d'un
  autre agent, même ouvert sous la même session, ou un échange de l'agent ouvert par une autre session de l'application,
  ne la joint jamais. Un autre agent abonné sous la même session ne reçoit rien ; un résultat n'est accepté que de
  l'application à qui l'appel a été remis (404 sinon).
- **La clé d'abord** (`ExigerCleRelaisJarvitel`, comme les routes du relais) : sans elle ou fausse, 401 ; serveur sans clé,
  503 ; aucun corps n'est lu avant elle. Les routes de l'application restent à la session Windows de l'agent (`AgentAdmis`).
- **Les refus du serveur** (`{ motif, erreur }`) : `fil` (400, fil illisible), `echange-inconnu` (404), `application-fermee`
  (503 : l'application n'est pas abonnée, ou est partie sans prendre l'appel, ou s'est fermée), `delai` (504 : elle a pris
  l'appel sans le rendre dans le délai). Les réponses de l'application passent telles quelles (statut et corps).
- **En mémoire, délai borné** (décision 6) : les appels ne sont pas en base, l'application doit être ouverte. Une
  application qui n'est pas revenue chercher ses appels depuis 30 s est fermée. Délai d'un appel : `Jarvitel:DelaiMains`
  (secondes, 120 par défaut) ; la décision de l'agent, elle, se lit par des appels `demandes/{id}` successifs (une seconde
  d'écart), sans délai propre.
- Limite connue : un seul serveur RIG (ou un aiguillage qui garde l'application et `rig.mjs` sur le même), les appels
  étant en mémoire.

**Le cœur des mains** (`Pont/PorteJarvitel.cs`) : le catalogue (`[OutilJarvitel]`), les demandes d'écriture en deux temps,
la carte, le délai de 10 min, la trace « par Jarvitel » (`ClientServeur.AuNomDeJarvitel`), les conversations
(`HistoriqueJarvitel`) et la relecture de l'écran (`Ecrit`).
- **Aucune commande ne décide** : seul le clic Confirmer de l'agent (`PorteJarvitel.Decider`, appelé par la page) fait
  exécuter un plan. Refus, 10 minutes sans réponse ou fermeture de l'application : rien n'est écrit.
- Les outils jouent sur le fil de la fenêtre, comme les appels de la page.

Banc : `tests/JarvitelPorteCheck` (le vrai serveur sur un port de 127.0.0.1, ses bases jetables, l'application abonnée et le
vrai `rig.mjs`) : clé, outil inconnu, lectures, agir → carte → confirmer, refuser ou délai, trace, tour de chat, l'échange
d'un autre agent ou d'une autre session (rouge si l'agent est retiré du contrôle), un résultat d'un autre refusé,
application muette (`delai`) ou fermée. Les bancs des outils (`CommandesWebCheck`, `EcransMainBaseCheck`,
`EcransGeneresBaseCheck`, `AnalyseDcaJarvitelCheck`) remettent leurs appels au cœur comme le serveur les remet.

## La trace des écritures (lot 7)

Chaque écriture faite par Jarvitel se voit comme telle, au journal de RIG et dans les conversations de l'agent.

- **Le fil de l'échange.** `rig.mjs` vise l'échange par son fil Autowin (`--fil`, sinon `AUTOWIN_CONVERSATION_ID` d'un run,
  sinon `AUTOWIN_FIL_DU_CHAT` d'un tour de chat : le premier lisible, dans l'ordre de `filDeLAgent`,
  `D:\AutoWinOS\scripts\bureau-cache-registre.mjs`) ; le serveur le remet avec l'appel. La porte le relit par
  `RoutesIdentite.FilJarvitel` (`Contrats/Socle/IdentiteAgent.cs`) : « conv- » et 1 à 12 chiffres. Il est gardé avec la
  demande d'écriture.
- **Vers le serveur, par requête.** La lecture, la préparation et l'exécution de l'outil se jouent dans
  `ClientServeur.AuNomDeJarvitel(fil)` (`Pont/ClientServeur.cs`, un `AsyncLocal`) : chaque appel au serveur qu'elles font
  porte le même en-tête. Jamais dans les en-têtes communs du client : un geste que l'agent fait à l'écran pendant ce temps
  n'est pas marqué.
- **Au journal des gestes.** Le serveur lit l'en-tête avec l'agent (`Appelant.Jarvitel`,
  `Serveur/Socle/Comptes/ServiceDroits.cs`) ; `JournalGestes.EcrireAsync` l'écrit dans `soc.Journal.Jarvitel`
  (migration `Base/migrations/SOC-016_journal-jarvitel.sql`). L'auteur reste l'agent (`IdAgent`, `Agent`) ; la ligne se
  lit « Prénom Nom (par Jarvitel) a modifié … ». Un geste fait à la main laisse la colonne vide. Tous les gestes passent
  par là : écrans faits main (`GesteFaitMain`), écrans générés (`EcrivainsEcrans.JouerAsync`), commandes web.
- **Dans la conversation de l'agent.** À la fin de l'exécution d'une écriture confirmée, la porte la note dans la
  conversation de son fil (`HistoriqueJarvitel.NoterEcriture`, message `de: "ecriture"` : heure, résumé de la carte,
  `resultat`). Une écriture refusée n'y entre pas. L'échange rouvert depuis « Conversations » la montre à sa place :
  « Écriture confirmée · 19/12/2026 09:03 », le résumé, « Résultat : … » ; la liste compte « 1 écriture confirmée ».
  Seule l'application note (`OptionsPorteJarvitel.Conversations`, posé par `MainWindow`) : un banc n'écrit jamais
  dans les conversations de l'utilisateur du poste.
- **Sans fil, rien ne part** : depuis le lot 4 (plan-9741df71), `rig.mjs` hors d'Autowin sans `--fil` sort en code 1 ; seul
  un banc qui appelle le cœur à la main peut jouer un outil sans marque. Sous Autowin, un fil est posé dans les deux cas : `AUTOWIN_CONVERSATION_ID` dans un run,
  `AUTOWIN_FIL_DU_CHAT` SEUL dans un tour de chat (`D:\AutoWinOS\src\main\providers\claude.ts`, `codex.ts` ; `agy.ts` y efface
  même `AUTOWIN_CONVERSATION_ID`). Avant le lot 8, `rig.mjs` ne lisait que le premier : les écritures confirmées depuis le chat
  partaient sans « (par Jarvitel) » ni entrée dans « Conversations ». Banc : `tests/JarvitelPorteCheck` (cas « tour de chat »).
- Banc : `tests/CommandesWebCheck/BaseJarvitel.cs` (une validation par la porte = l'agent ET le fil ; la même à la
  main, et avec un en-tête illisible = sans mention ; les écritures confirmées dans la conversation). Vitest :
  `BarreJarvitel.test.tsx` (« une ecriture confirmee se relit dans la conversation »).

## Pour la carte Confirmer / Refuser (barre Jarvitel)

- La page reçoit `ecouter('jarvitel-demandes', ...)` à chaque changement : la liste des demandes en attente
  (`id`, `outil`, `description`, `resume`, `lignes`, `depuis`, `expire`).
- `appeler('PorteJarvitel.EnAttente')` relit cette liste (au montage de la barre).
- `appeler('PorteJarvitel.Decider', id, true | false)` : vrai si la demande attendait encore. Le résultat de
  l'exécution part à Autowin ; la liste qui suit ne contient plus la demande.

La carte (lot 3) : `web/src/composants/ConfirmationJarvitel.tsx`, dans l'échange de la barre (`ChatJarvitel.tsx`),
tenue par `BarreJarvitel.tsx`. Une demande neuve ouvre la barre si elle est repliée. La carte montre `resume`, puis les
lignes ; les lignes qui commencent par `À voir ` sont rangées à part, sous « À voir : N » (rien n'y est écrit), APRÈS
les boutons, et repliées au-delà de 5 (le stock de la copie de dev en donne 151 : Confirmer passait sous la barre). Après
la décision, la carte reste dans l'échange : « Confirmé à 10:42 », « Refusé : rien n'a été écrit. », ou « Sans
réponse à temps » quand la porte la retire sans décision (délai, fermeture). Une demande encore en attente revient
dans l'échange suivant. Vitest : `ConfirmationJarvitel.test.tsx`, `BarreJarvitel.test.tsx`.

## Le chat : une tâche

`Pont/ChatJarvitel.cs` (lot 3). Autowin classe chaque message en question, bug, envie ou **tache**
(`JARVITEL_NATURE`). Autowin tourne sur une autre machine que l'agent : le message ne donne ni chemin du poste de
l'agent, ni pid, ni dépôt. Pour une tâche, quand l'application a ses mains (`ChatJarvitel.AvecSesMains`, posé par son
abonnement aux appels d'outils du serveur, lot 4), il donne une seule commande, lancée dans le dépôt RigV3Desktop de la
machine d'Autowin : `node Outils/Jarvitel/rig.mjs <commande>` (le relais la récrit avec le chemin entier du `rig.mjs`
posé à côté de lui), qui vise **cet échange** par le fil du tour (jamais
`--app`) : `outils` d'abord, `lire` ce qu'il faut, chaque écriture par `agir` ; il n'édite aucun fichier et ne lance ni
orchestrate ni plan. Sans mains, la tâche est seulement expliquée à l'agent. Une tâche n'entre pas au carnet Jarvitel.
La barre attend la réponse tant que le tour tourne (« Jarvitel travaille… » passé 170 s), sans délai maximal. Banc :
`tests/ChatJarvitelCheck`.

## L'application : le chat passe par le serveur

Plan-9741df71, lot 3 (19/12/2026). `Pont/ChatJarvitel.cs` ne lance plus rien sur le poste de l'agent : il parle au
serveur RIG V3 de la session (`ClientServeur.Actif`, greffe ouvert `SessionAgent.CodeGreffe`), par les **routes de
l'agent** de la boîte (section « Le serveur, point de rencontre ») :

| Geste de la page | Ce que fait l'application |
|---|---|
| `ChatJarvitel.Disponible()` | vrai si RIG est relié à son serveur ; faux en démonstration : le champ de la barre dit « Jarvitel n’est pas disponible dans la démonstration. » et ne prend rien |
| `ChatJarvitel.Envoyer({fil, echange, texte, ecran, codeEcran, capture})` | compose le message (`Composer`), le **dépose** (`POST …/boite-jarvitel/messages`, session `ChatJarvitel.Session`), puis lit la réponse (attente de 25 s). Sans `echange`, ouvre un échange, **capture PNG jointe** (2 Mo au plus) ; ensuite, le même échange, sans capture |
| `ChatJarvitel.Attendre(message)` | relit `…/joignable`, puis la réponse au même message : attente de 25 s, 5 s sans relais, aucune au retour du relais (la barre passe aussitôt à « Jarvitel réfléchit… »). Rien n'est redéposé |

`ReponseChat` : `fil` (la conversation de l'agent), `echange`, `message`, `texte` ou `erreur`, `enCours`, `numero`,
`joignable`. La page reprend `Attendre(message)` tant que `enCours`.

- **Sans relais vivant** (`joignable: false` au dépôt ou à la relecture) : la fenêtre dit « Jarvitel n'est pas
  joignable pour le moment. Votre message est gardé : il partira dès son retour. » Le message attend au serveur ; au
  retour du relais, il part tel quel et sa réponse arrive dans la même attente.
- **Serveur muet** : au dépôt, « …le serveur de RIG ne répond pas. Votre message n'est pas parti, réessayez. » ; pendant
  une attente, « pas joignable » et une pause de 5 s avant de relire (le message est déjà au serveur).
- **La réponse** : le relais poste toute la sortie d'Autowin ; l'agent lit le bloc `[RIG]` (`Lire`, `Extraire`). Une
  ligne `JARVITEL_ECHEC: <code>` est un échec : l'agent lit la phrase de ce code (`PhraseDEchec`), jamais le mot Autowin.
- **La session** (`ChatJarvitel.Session`, « rigv3-<pid>-<hasard> ») : un échange appartient à l'application qui l'a
  ouvert. Relancée, l'application reçoit 409 sur son ancien échange : elle en ouvre un neuf, et la **conversation de
  l'agent** (son numéro, ses messages dans « Conversations ») continue. Une conversation rouverte d'une session passée
  repart ainsi dans un échange neuf : le nouveau fil Autowin ne connaît pas les messages d'avant.
- **Les conversations** (`Pont/HistoriqueJarvitel.cs`) : la phrase de l'agent est notée dès que l'échange a son fil
  (posé par le relais), la réponse quand elle est lue. Le bouton « Conversations » est là dès que Jarvitel peut répondre,
  greffier compris.
- **Le carnet** (`Pont/CarnetJarvitel.cs`) reste une démo interne d'Amitel (décision du chef) : il garde son lien avec
  l'Autowin du poste (`RIGV3_AUTOWIN`, sinon `D:\AutoWinOS`) pour l'ordre de correction, et n'existe que là où Autowin et
  le dépôt de RIG sont installés. Ailleurs, la barre est la même, sans « Carnet », et rien ne s'y inscrit.
- La clé du relais n'est jamais dans l'application : ses requêtes n'ont que la session Windows de l'agent.

Bancs : `tests/ChatJarvitelCheck` (faux serveur RIG en mémoire, relais joué à la main : dépôt, échange suivant, 409,
sans relais puis relais revenu, échec, serveur muet, mains) ; vitest `web/src/composants/BarreJarvitel.test.tsx`
(démonstration, « pas joignable » puis réponse sans renvoi).

Essai réel du 19/12/2026 (lot 3) : `verifier-copie.ps1` avec une clé tirée au hasard (`Jarvitel__CleRelais`), sans relais.
Un message tapé dans la barre → « Jarvitel n'est pas joignable pour le moment… » ; le relais joué à la main (`GET
/jarvitel/relais/messages`, `PUT …/fil`) prend le message n° 9 tel quel (phrase, capture PNG de 224 Ko, session
`rigv3-<pid de l'app>-…`, aucun chemin du poste) → « Jarvitel réfléchit… » en moins de 8 s ; la réponse postée
(`POST …/reponse`) s'affiche, conversation n° 1 notée, et la prise suivante est vide : le message n'est parti qu'une fois.

## Le serveur, point de rencontre

Plan « Jarvitel chez les greffiers » (plan-9741df71, lot 1, 19/12/2026). Les greffiers n'ont que RigV3Desktop, sur les
serveurs RDS ; Autowin reste chez Amitel, sur une machine qui change. **Personne n'appelle Autowin** : l'application dépose
le message de l'agent sur le serveur RIG V3 (adresse stable, agent reconnu par sa session Windows) ; un **relais** posé à
côté d'Autowin (`Outils/Jarvitel/relais.mjs`, lot 2) se connecte AU serveur, prend le message, le porte dans un fil Autowin
et poste la réponse ; l'application la lit. Déplacer Autowin = relancer Autowin et le relais ailleurs, avec l'adresse du
serveur et la clé ; rien ne change sur les RDS ni dans l'application.

Code : `Serveur/Socle/Jarvitel/ModuleJarvitel.cs` (les routes), `BoiteJarvitel.cs` (la base), `CleRelaisJarvitel.cs` (la
clé) ; adresses et échanges : `Contrats/Jarvitel/BoiteJarvitel.cs` (`RoutesBoiteJarvitel`). Banc :
`tests/JarvitelServeurCheck` (`.\tests.ps1 JarvitelServeur`).

**Les routes de l'agent** — politique `AgentAdmis`, comme les autres (401 sans session, 403 compte refusé dans ce greffe,
404 greffe hors catalogue, 503 base du greffe muette) :

| Route | Rôle |
|---|---|
| `POST /socle/{greffe}/boite-jarvitel/messages` | dépose `{echange?, session, texte, capture?}` ; sans `echange`, ouvre un échange. Rend `{echange, message, joignable}` |
| `GET /socle/{greffe}/boite-jarvitel/messages/{message}/reponse?attente=s` | la réponse, attendue jusqu'à 25 s (défaut) ; sinon `pasEncore: true` avec `etat` (`Attente`, `Pris`). Rend aussi `fil` dès que le relais l'a posé |
| `GET /socle/{greffe}/boite-jarvitel/joignable` | `{joignable, vuLe}` : le relais s'est montré à ce serveur il y a moins de 60 s |

- Un agent ne lit et ne vise que **ses** échanges : ceux de son compte, dans le greffe de l'adresse. Le message ou l'échange
  d'un autre agent, ou le sien vu depuis un autre greffe, n'existe pas pour lui : **404**, comme un numéro inconnu.
- Un échange appartient à la **session de l'application** qui l'a ouvert (`session` : 1 à 64 lettres, chiffres, `. _ : -`) ;
  une autre session n'y dépose pas (**409** : ouvrir un nouvel échange). C'est à cette application qu'iront les appels d'outils.
- `texte` : le message composé par l'application (`ChatJarvitel.Composer`), 20 000 signes au plus. `capture` : un PNG
  (signature vérifiée, sinon 400), **2 Mo au plus** (sinon 413). `attente` hors de 0 à 25 : 400.
- `joignable: false` au dépôt : le message attend quand même, la barre dit « Jarvitel n'est pas joignable ».

**Les routes du relais** — sans session d'agent, la **clé de service** dans l'en-tête `X-RigV3-Jarvitel-Cle` :

| Route | Rôle |
|---|---|
| `GET /jarvitel/relais/messages?attente=s` | prend les messages en attente (5 au plus, capture comprise : `message, echange, fil, agent, greffe, session, texte, capture, deposeLe, prises`), attente jusqu'à 25 s, sinon `[]` |
| `PUT /jarvitel/relais/echanges/{echange}/fil` | `{fil}` : le fil Autowin (`conv-N`) de l'échange, quand `fil` était vide. 409 s'il en a déjà un autre, ou si ce fil est celui d'un autre échange |
| `POST /jarvitel/relais/messages/{message}/reponse` | `{texte}` : la réponse (200 000 signes au plus : la sortie d'Autowin, lignes `JARVITEL_*` comprises). 409 si le message a déjà la sienne |
| `POST /jarvitel/relais/vie` | signe de vie (204) |

- **Un seul message en cours par échange** : le relais ne reçoit que le plus ancien message non répondu de chaque échange ;
  le suivant vient après la réponse. Deux relais ne prennent jamais le même message.
- **Relais mort** : un message pris, resté **15 min** sans réponse, redevient à prendre (`prises` le compte). Le délai se juge
  sur l'horloge de la base, à chaque prise ; aucune tâche de fond.
- **Signe de vie** : tout appel admis du relais en vaut un. Le relais en pose un toutes les 20 s au plus, **même pendant
  qu'Autowin travaille** sur un message : sinon la barre dit « pas joignable » au bout de 60 s. Il est gardé en mémoire du
  serveur : un serveur qui redémarre dit « pas joignable » jusqu'au prochain appel du relais (25 s au plus, son attente longue).

**La clé** (décision 3). Le serveur la lit dans sa configuration, `Jarvitel:CleRelais`, et elle n'a qu'**une seule place** :
la variable `Jarvitel__CleRelais` de **l'environnement du service** `RigV3Serveur` (valeur `Environment`, de type
REG_MULTI_SZ, sous `HKLM\SYSTEM\CurrentControlSet\Services\RigV3Serveur` ; le serveur lit les variables d'environnement,
`WebApplication.CreateBuilder` de `Serveur/ServeurRig.cs`). Le relais et `rig.mjs` la lisent dans `RIGV3_JARVITEL_CLE`.
**Jamais** dans l'application, un message, un journal ni un commit. La tirer une fois, au hasard :

```
$o = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($o); [Convert]::ToBase64String($o)   # 44 signes
```

(Windows PowerShell 5.1 comme PowerShell 7 ; `RandomNumberGenerator]::GetBytes(32)` n'existe que sous PowerShell 7.)

La poser sur le serveur, dans un PowerShell **en administrateur** (la clé est demandée sans écho : elle ne reste ni à l'écran
ni dans l'historique). Les autres entrées de l'environnement du service sont gardées ; une ancienne clé est remplacée :

```
$cle = (New-Object Net.NetworkCredential('', (Read-Host 'Clé du relais' -AsSecureString))).Password
$service = 'HKLM:\SYSTEM\CurrentControlSet\Services\RigV3Serveur'
$autres = @((Get-ItemProperty -LiteralPath $service -Name Environment -ErrorAction SilentlyContinue).Environment |
            Where-Object { $_ -and $_ -notmatch '^Jarvitel__CleRelais=' })
New-ItemProperty -LiteralPath $service -Name Environment -PropertyType MultiString -Value ([string[]]($autres + "Jarvitel__CleRelais=$cle")) -Force | Out-Null
Remove-Variable cle
Restart-Service RigV3Serveur
```

Le service ne lit son environnement qu'à son démarrage : sans `Restart-Service`, la clé ne compte pas. (La valeur
`Environment` d'un service, des entrées `NOM=valeur` ajoutées à l'environnement de son processus, puis un redémarrage :
voir par exemple le [guide Elastic APM pour les services Windows](https://www.elastic.co/guide/en/apm/agent/dotnet/1.x/configuration-for-windows-services.html).)

<!-- fix-ok: la clé était proposée dans appsettings.json d'un dossier de version, qu'installer-serveur.ps1 (lignes 38-44) remplace à chaque mise à jour en gardant le service (sc.exe config binPath, lignes 51-56) ; commande jouée le 19/12/2026 sur une clé de test HKCU\Software (plan-9741df71, lot 6). -->
**Pourquoi pas un fichier `appsettings`** : `Outils/Livraison/installer-serveur.ps1` pose chaque version dans un dossier
neuf (`<Racine>\versions\<version>`), avec l'`appsettings.Production.json` du paquet (`paquet-serveur.ps1`) : une clé écrite
dans le dossier d'une version disparaîtrait à la mise à jour suivante, et les routes du relais se refermeraient sans bruit.
Le service, lui, reste le même : la mise à jour ne change que son exécutable (`sc.exe config … binPath=`), son
environnement est gardé. Une clé dans le paquet, elle, entrerait dans un commit.

**L'installeur le vérifie** : après la pose, `installer-serveur.ps1` relit l'environnement du service (lecture seule,
fonction `Test-CleRelaisJarvitel`) et, sans `Jarvitel__CleRelais`, affiche « Jarvitel : clé du relais absente, les routes du
relais restent fermées (503) » (« trop courte » sous 32 signes). Il ne bloque pas l'installation et n'affiche jamais la clé.
Banc : `Outils/Livraison/installer-serveur.test.mjs` (la fonction du vrai script, sur une clé de test sous `HKCU\Software`,
effacée ensuite ; jamais HKLM ni un service), dans `.\tests.ps1 Node`.

- Absente, blanche ou de moins de 32 signes : les routes du relais sont **fermées (503)**, jamais ouvertes faute de clé.
- Absente de la requête, ou une autre : **401**, avant toute autre règle (le corps n'est pas lu). Les deux clés sont comparées
  par leurs empreintes SHA-256, à temps constant. La configuration est relue à chaque requête.
- La clé n'ouvre que les routes du relais ; les routes de l'agent restent à la session Windows.
- Mains de Jarvitel (lot 4, section « Les mains passent par le serveur ») : leurs routes `rig.mjs` portent le même filtre
  (`.ExigerCleRelaisJarvitel()`) et lisent leur corps après lui ; `BoiteJarvitel.EchangeDuFilAsync(fil)` dit à quel agent,
  greffe et session d'application appartient un fil.

**La base commune** (décision 6) : migration `Base/migrations/SOC-027_boite-jarvitel.sql`. `soc.EchangeJarvitel` (agent,
greffe, session de l'application, fil Autowin unique, ouvert le, dernier message le) et `soc.MessageJarvitel` (sens `agent`
ou `jarvitel`, texte, capture, état `attente` → `pris` → `repondu` pour l'agent, `nouveau` → `lu` pour la réponse, dates en
heure universelle). Messages et réponses survivent au redémarrage du serveur comme du relais : un serveur neuf sur la même
base relit l'échange et rend le message en attente au relais (banc, section 8).

Limite connue : rien ne purge encore les vieux échanges ni leurs captures (2 Mo au plus chacune).

## Le relais, à côté d'Autowin

Plan-9741df71, lot 2 (19/12/2026). `Outils/Jarvitel/relais.mjs` (Node 20.3 ou plus, sans dépendance) tourne sur la machine
d'Autowin, sous le compte Windows qui fait tourner Autowin. Il se connecte au serveur RIG V3 ; personne ne l'appelle.
Lancement : `Outils/Jarvitel/lancer-relais.ps1`. Banc : `node --test Outils/Jarvitel/relais.test.mjs` (faux serveur RIG,
faux client d'Autowin) ; il tourne aussi dans `.\tests.ps1`, groupe `NodeOutils` (`.\tests.ps1 Node` : tous les
`Outils/**/*.test.mjs`, un fichier après l'autre ; rouge si un fichier ne lance aucun test).

| Variable | Rôle |
|---|---|
| `RIGV3_SERVEUR` | l'adresse du serveur RIG V3 (`http://…` ou `https://…`) |
| `RIGV3_JARVITEL_CLE` | la clé de relais, la même que `Jarvitel:CleRelais` du serveur (32 signes au moins) |
| `RIGV3_SERVEURS_JUMEAUX` | facultatif : d'autres serveurs sur la même base et la même clé, séparés par des virgules |
| `AUTOWIN_DEPOT` | le dossier d'Autowin, pour `scripts/autowin-client.mjs` (défaut `D:\AutoWinOS`) |

**La boucle** : un signe de vie toutes les 15 s (même pendant un tour), la prise des messages (attente longue de 25 s), et
pour chaque message, les **mêmes appels** que `Pont/ChatJarvitel.cs` faisait sur le poste de l'agent :

| Cas | Appel à `scripts/autowin-client.mjs` |
|---|---|
| premier message d'un échange (Envoyer) | `--nouveau --titre "Jarvitel · <écran> · <début de la phrase>" --message <texte> [--image <capture>] --attendre --delai 170` |
| message suivant (Envoyer) | `--fil conv-N --message <texte> --attendre --delai 170` |
| tour encore en cours, code 6 (Attendre) | `--fil conv-N --attendre --delai 170` |

- **La commande des mains** (`messagePourAutowin`) : dans le message de l'application, `node Outils/Jarvitel/rig.mjs`
  devient `node "<dossier du relais>\rig.mjs"`, le `rig.mjs` posé à côté de `relais.mjs` (absent : le message part tel
  quel). La phrase de l'agent, entre ses bornes, n'est jamais touchée. Le tour de Jarvitel tourne dans le dossier
  d'Autowin : sans ce chemin, il devait deviner où était le dépôt de RIG, et un relais lancé depuis un autre dossier en
  aurait fait jouer un autre `rig.mjs` (parcours du lot 5).
- Le fil créé (« Fil conv-N créé. » dans le journal du client) est **posé sur le serveur aussitôt**, pendant le tour.
- La capture du message (PNG) s'écrit dans `%TEMP%\rigv3-jarvitel-relais\`, part avec le premier message de l'échange
  (comme avant), et s'efface quand la réponse est postée.
- Codes du client, lus comme `ChatJarvitel.Lire` :

| Code | Ce que fait le relais |
|---|---|
| 0, 10 | poste **toute** la sortie d'Autowin (bloc `[RIG]` et lignes `JARVITEL_*` : l'application en tire ce que l'agent lit). Plus de 200 000 signes : la fin |
| 6 | Attendre, jusqu'à la fin du tour |
| 3, 4 | Autowin n'est pas lancé : le message est **gardé** et réessayé (5 s, puis le double, 60 s au plus) ; entre-temps le relais ne prend plus rien et ne se dit plus joignable (la barre le dit, les messages attendent au serveur) |
| 5 | le fil a déjà un tour en cours, rien n'est parti : réessayé de même |
| 1, 2, 7, 8, 9 | échec définitif, posté comme réponse : `[RIG]` + la phrase que la barre montrait (« Jarvitel n'a pas pu répondre. Réessayez. »…) + `[/RIG]` + `JARVITEL_ECHEC: <code>` |

**Rien ne se perd, rien ne se double.**
- Serveur ou réseau coupé : chaque appel se reprend seul, attente croissante (1 s, 2 s, 4 s… 60 s au plus). Un message en
  main le reste pendant la coupure : son tour Autowin n'est pas rejoué, sa réponse part au retour du serveur.
- Un message que le serveur rend de nouveau (15 min après sa prise) alors qu'il est en main ici est ignoré ; le serveur
  refuse une seconde réponse (409), que le relais compte comme faite.
- Une prise partie du serveur avant la réponse mais lue ici après (course vue en lançant six bancs à la fois : le message
  repartait dans Autowin) : le relais garde les 1 000 derniers messages répondus et l'ignore (« déjà répondu ici »).
- Ctrl+C n'atteint pas les clients d'Autowin que le relais a lancés (hors de sa console) : un client tué avant que le relais
  sache qu'il s'arrête aurait fait partir un faux échec à l'agent. C'est le relais qui les arrête.
- **Le carnet du relais** (`%LOCALAPPDATA%\RigV3\jarvitel-relais\carnet-<serveur>.json`) note, pour chaque message en main,
  son fil et s'il est parti dans Autowin ; il se vide à chaque réponse postée. Relancé, le relais reprend aussitôt
  l'attente des messages déjà partis (Attendre, sans les renvoyer) et poste leur réponse. Un message qui n'était pas
  parti revient du serveur 15 min après sa prise.
- Limite : un relais tué net (pas Ctrl+C) au moment même d'un envoi peut laisser le message parti sans le savoir ; repris,
  il repart : deux fois le même message dans le fil Autowin, jamais deux réponses à l'agent.

**Plusieurs échanges à la fois** : chaque message a sa propre attente (un long tour ne retient pas les autres), un seul à
la fois par échange, 8 en cours au plus (au-delà, le relais ne prend plus : les messages attendent au serveur).

**Arrêt** : Ctrl+C (un second Ctrl+C sort tout de suite). Les tours en cours continuent dans Autowin ; le carnet les
reprend au prochain lancement. Codes de sortie : 0 arrêté, 2 réglage manquant ou faux (le message dit lequel), 4 clé
refusée par le serveur (401 : « Clé refusée par le serveur RIG (HTTP 401) : RIGV3_JARVITEL_CLE n'est pas la clé
Jarvitel:CleRelais de ce serveur. Relais arrêté… »). Routes fermées (503, serveur sans clé) : réessayé, et dit.

**Journal** : une ligne par événement, sur la sortie standard (fichier `relais-*.log` sous la tâche). Jamais la clé ni le
texte d'un message ou d'une réponse. Essai réel du 19/12/2026 (serveur de la copie avec une clé tirée au hasard, relais
lancé par `lancer-relais.ps1 -EnFond`, Autowin de ce poste ; un « bonjour » déposé par la route de l'agent, relu par elle
avec son bloc `[RIG]` et son fil ; fil Autowin « Jarvitel · Accueil · bonjour » ; la clé et le mot « bonjour » : 0 fois
au journal, carnet vide après la réponse) :

```
09:49:51 Relais Jarvitel démarré : serveur http://127.0.0.1:5157, Autowin D:\AutoWinOS.
09:50:06 Message n° 5 (échange 3, premier message) : vers Autowin.
09:50:06 Échange 3 : fil conv-2866 posé sur le serveur.
09:50:34 Message n° 5 : réponse postée (conv-2866, code 0, 27.8 s).
```

**Le banc** (`node --test Outils/Jarvitel/relais.test.mjs`, 9 cas) : message → réponse avec les appels exacts ; coupure du
serveur pendant un tour ; prise lue après la réponse ; deux échanges en parallèle ; clé refusée (code 4) ; relais arrêté
puis relancé ; codes du client ; titre du fil ; la commande des mains récrite avec le `rig.mjs` du relais, la phrase de
l'agent intacte (rouge si le relais envoie le message tel quel). Les tours longs du faux Autowin ne finissent que quand le banc les libère
(`[bloque]`) : aucune course contre l'horloge, vert aussi à six bancs lancés en même temps.

**Lancer** (`Outils/Jarvitel/lancer-relais.ps1`, réglages lus dans les variables de l'utilisateur Windows) :

```
.\Outils\Jarvitel\lancer-relais.ps1                # dans cette fenêtre, Ctrl+C l'arrête
.\Outils\Jarvitel\lancer-relais.ps1 -Installer     # à chaque ouverture de session (tâche « RigV3 Relais Jarvitel »), et tout de suite
.\Outils\Jarvitel\lancer-relais.ps1 -Arreter       # arrête le relais de ce dossier
.\Outils\Jarvitel\lancer-relais.ps1 -Desinstaller  # l'arrête et retire la tâche
```

Une tâche à l'ouverture de session, pas un service : Autowin est une application de bureau, son point d'entrée local est
dans le dossier de l'utilisateur qui la lance. Un seul relais par Autowin (le script refuse d'en lancer un second).

## Sur un poste de développement

`donnees-dev.ps1` (donc `dev.ps1` et `lancer.ps1`), du dossier principal et sur le port 5080, s'occupe de tout (30/12/2026,
conv-3320) : il tire la clé une fois, la donne à ses serveurs, écrit `%LOCALAPPDATA%\RigV3\jarvitel-relais\reglages.json`
(`serveur`, `jumeaux`, `cle`), que `rig.mjs` lit, et lance le relais. `-Arreter` l'arrête. Une machine où
`RIGV3_JARVITEL_CLE` est posée pour l'utilisateur sert un autre serveur : il n'y touche pas.

**Les collègues** (`-Partager`, port 5081) sont sur un **serveur jumeau** : même base, donc leurs messages arrivent au même
relais, et l'Autowin de ce poste les traite, sous son compte Windows. Le signe de vie et les abonnements des applications, eux,
sont dans la mémoire de chaque serveur : le relais signe aussi aux jumeaux, et `rig.mjs` y cherche l'application quand le
premier serveur la dit fermée.

## Déplacer Autowin

Rien ne change sur les RDS, dans l'application ni sur le serveur RIG : seuls Autowin et son relais changent de machine.
Les messages déposés pendant le déplacement attendent au serveur (la barre dit « Jarvitel n'est pas joignable »).

Sur l'**ancienne** machine :

1. `.\Outils\Jarvitel\lancer-relais.ps1 -Desinstaller` (dans le dépôt RigV3Desktop) : le relais s'arrête, la tâche part.
2. Fermer Autowin.

Sur la **nouvelle** machine, sous le compte Windows qui fera tourner Autowin :

3. Installer Node.js (20.3 ou plus) et Git.
4. Installer Autowin dans `D:\AutoWinOS` (ou ailleurs : voir 7), comme le dit son `README.md` (« Démarrage rapide ») :
   `git clone https://github.com/Raphi52/Autowin-OS.git D:\AutoWinOS`, puis dans ce dossier `npm install` et
   `npm run bootstrap:deps` (détail : son `ONBOARDING.md`). Y recopier le dossier de données de l'ancienne
   (`D:\AutoWinOS\.autowin-data`), Autowin fermé des deux côtés. Sans ce dossier, les échanges ouverts avant le
   déplacement ne continuent pas (leur fil n'existe pas dans le nouvel Autowin) : l'agent ouvre une nouvelle conversation.
5. Lancer Autowin et le connecter, comme d'habitude.
6. Cloner RigV3Desktop (Jarvitel y lit le code de RIG, le relais y est) :
   `git clone https://github.com/Raphi52/MaquetteV3.git D:\RigV3Desktop` (sans accès à GitHub, le dépôt partagé d'Amitel :
   `git clone "//ged2/rig/Projets IA/depots-git/RigV3Desktop.git" D:\RigV3Desktop`).
7. Poser les réglages, une fois, dans un PowerShell de ce compte. La clé est celle de `Jarvitel:CleRelais` du serveur,
   reprise de l'ancienne machine (`[Environment]::GetEnvironmentVariable('RIGV3_JARVITEL_CLE', 'User')`) ; elle ne passe ni
   par un courriel, ni par un message, ni par un commit :

   ```
   [Environment]::SetEnvironmentVariable('RIGV3_SERVEUR', '<adresse du serveur RIG V3>', 'User')
   [Environment]::SetEnvironmentVariable('RIGV3_JARVITEL_CLE', '<clé>', 'User')
   [Environment]::SetEnvironmentVariable('AUTOWIN_DEPOT', '<dossier d''Autowin>', 'User')   # seulement s'il n'est pas D:\AutoWinOS
   ```

   Autowin, déjà lancé à l'étape 5, n'a pas ces variables dans son environnement : `rig.mjs` les relit dans celles de
   l'utilisateur (section « Pour Autowin »), il n'est pas besoin de le relancer.
8. Essayer dans une fenêtre : `D:\RigV3Desktop\Outils\Jarvitel\lancer-relais.ps1`. Attendu : « Relais Jarvitel démarré »,
   sans « Clé refusée » ni « injoignable ». Ctrl+C.
9. `D:\RigV3Desktop\Outils\Jarvitel\lancer-relais.ps1 -Installer`.
10. Vérifier depuis un poste d'Amitel, avec sa session Windows :
    `Invoke-RestMethod "<adresse du serveur>/socle/<greffe>/boite-jarvitel/joignable" -UseDefaultCredentials` → `joignable : True`.
    Puis un message dans la barre Jarvitel.

Le relais n'a pas besoin du dépôt pour tourner : une copie du dossier `Outils/Jarvitel` suffit (essai du lot 5 : relais
arrêté, puis relancé depuis une copie hors de tout dépôt ; la barre est passée par « pas joignable », le message gardé
est parti à son retour, et Jarvitel a joué le `rig.mjs` de cette copie). Jarvitel lit toutefois le code et les écrans de
RIG dans le dépôt RigV3Desktop de la machine : gardez-le à l'étape 6.

Un message que l'ancien relais avait en main revient du serveur 15 min après sa prise et part au nouvel Autowin : aucun
n'est perdu. Changer la clé : sur le serveur, la commande de « La clé » (section « Le serveur, point de rencontre » :
environnement du service, puis `Restart-Service RigV3Serveur`), et `RIGV3_JARVITEL_CLE` sur la machine d'Autowin, puis
relancer le relais (l'ancien, refusé, s'arrête de lui-même avec « Clé refusée »).

## Essayer à la main

```
.\verifier-copie.ps1 -Compte arthur.lepley       # l'application de la copie, sur le bureau caché, abonnée à son serveur
# un message dans la barre Jarvitel ouvre un échange ; le relais (ou PUT …/fil à la main) lui pose son fil conv-N
$env:RIGV3_SERVEUR = '<adresse du serveur de la copie>'; $env:RIGV3_JARVITEL_CLE = '<sa clé Jarvitel:CleRelais>'
node Outils\Jarvitel\rig.mjs outils --fil conv-N
node Outils\Jarvitel\rig.mjs lire contexte --fil conv-N
.\verifier-copie.ps1 -Fermer
```
