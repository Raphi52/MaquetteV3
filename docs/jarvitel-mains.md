# Les mains de Jarvitel

Jarvitel (la barre de chat de RIG V3) ne fait pas que répondre : il **agit dans l'application de l'agent**, avec
l'identité, les droits et le greffe de cet agent. Autowin n'appelle jamais le serveur de RIG lui-même : il demande à
l'application ouverte d'exécuter un **outil** déclaré, et rien d'autre.

Plan « Jarvitel agit dans RIG » (plan-a1f4ec4b, 18/12/2026). Code : `Pont/PorteJarvitel.cs` (la porte),
`Pont/OutilJarvitel.cs` (l'attribut et le catalogue), `Pont/OutilsJarvitelBase.cs` (les premiers outils),
`Outils/Jarvitel/rig.mjs` (le client). Banc : `tests/JarvitelPorteCheck` (`.\tests.ps1 JarvitelPorte`).

## Pour Autowin

```
node Outils/Jarvitel/rig.mjs outils                           # le catalogue : nom, description, écriture, paramètres
node Outils/Jarvitel/rig.mjs lire contexte                    # l'agent, le greffe, l'écran ouvert, la date du jour
node Outils/Jarvitel/rig.mjs lire ecrans '{"metier":"RCS"}'   # un outil de lecture, paramètres en JSON
node Outils/Jarvitel/rig.mjs agir <outil> '{"...":"..."}'     # un outil d'écriture : attend l'accord de l'agent
node Outils/Jarvitel/rig.mjs attendre <id>                    # reprend l'attente d'une demande d'écriture
```

- `--app <pid>` vise l'application de l'agent : le message de Jarvitel donne ce pid. Sans lui, l'application RIG
  vivante la plus récente du poste.
- Les paramètres : un objet JSON, ou `@fichier.json`. Une clé inconnue ou un paramètre obligatoire absent est refusé
  (code 1) : relire `outils`.
- Sortie : un objet JSON sur stdout (le résultat, ou `{ erreur, motif, code }`), une phrase sur stderr.
- **Commencer par `lire contexte`** : il dit qui est l'agent, sur quel greffe, et ce qu'il regarde.
- **Écrire** : `agir` prépare (rien n'est écrit), la carte Confirmer / Refuser apparaît dans la barre de l'agent, et la
  commande attend sa décision. Confirmé : l'écriture a lieu, le résultat sort (code 0). Refusé, ou 10 min sans réponse :
  rien n'est écrit, `refusé par l'agent` (code 5). Ne jamais réessayer une écriture refusée sans que l'agent le demande.
  Si la commande est coupée pendant l'attente, `attendre <id>` la reprend (l'id est dans le message de stderr).

| Code | Sens |
|---|---|
| 0 | fait |
| 1 | mauvais usage : arguments, paramètres refusés, lecture passée par `agir` ou écriture par `lire` |
| 2 | porte absente : aucune application RIG ouverte (ou elle vient de se fermer) |
| 3 | jeton refusé |
| 4 | outil inconnu |
| 5 | refusé par l'agent (ou sans réponse dans les 10 min) : rien n'est écrit |
| 6 | erreur de l'outil (son message dit pourquoi) |

## Les outils

| Outil | Écrit ? | Ce qu'il fait |
|---|---|---|
| `contexte` | non | l'agent (compte, nom, service), le greffe, l'écran montré, les onglets ouverts, l'affaire ouverte, la date du jour |
| `ecrans` | non | les écrans de RIG : code, titre, opérations du menu, métier (RCS, Judiciaire, Endettement, Tous), construit ou à venir. Paramètres : `metier`, `seulementConstruits` |
| `ouvrir-ecran` | non | ouvre un écran dans l'application de l'agent, par le geste du menu. Paramètre : `code` (donné par `ecrans`). Rien n'est écrit en base |
| `commandes-web-du-jour` | non | les commandes web à traiter reçues jusqu'au jour dit (combien du jour, combien plus anciennes) et les comptes des autres tuiles. Voir [Commandes web](#commandes-web) |
| `commandes-web-examiner` | non | une commande : son détail, les dossiers qu'on peut lui rattacher (avec leur clé) et ce qui ferme Valider |
| `commandes-web-traiter` | oui | traite des commandes comme l'automate : la carte dit « je valide » et « à voir » ; confirmé, Valider est joué au nom de l'agent |
| `commandes-web-mettre-en-attente` | oui | met une commande à traiter en attente (motif facultatif) |
| `commandes-web-rejeter` | oui | rejette une commande à traiter ou en attente (motif obligatoire) ; Infogreffe reçoit le même courriel qu'à l'écran |

`ecrans` lit les mêmes sources que `docs/formation/ecrans-par-metier.md` (le menu, le métier de chaque écran, ce qui
est construit) : le banc vérifie que chaque écran RCS du document est rendu par l'outil.

<!-- Chaque lot du plan ajoute ici la ligne de ses outils, et sa section plus bas si elle a des règles propres. -->

## Commandes web

Code : `Pont/OutilsJarvitelCommandesWeb.cs` (lot 2 du plan). Les outils jouent les routes de l'écran « Commandes web »
(`PROC_COMMANDES_WEB`), au nom de l'agent, et rien d'autre. Les noms ont des tirets (`commandes-web-du-jour`) : le
catalogue n'accepte pas les points. Banc : `tests/CommandesWebCheck`, section 12 (`BaseJarvitel.cs`).

**« Traite les commandes web du jour »**, pas à pas :

```
node Outils/Jarvitel/rig.mjs lire commandes-web-du-jour                        # le stock à traiter, combien du jour
node Outils/Jarvitel/rig.mjs agir commandes-web-traiter '{"seulementDuJour":true}'   # la carte : je valide / à voir
node Outils/Jarvitel/rig.mjs lire commandes-web-examiner '{"commande":3195403}'  # une « à voir » : ses propositions
node Outils/Jarvitel/rig.mjs agir commandes-web-traiter '{"commandes":[3195403],"rattachements":[{"commande":3195403,"dossier":"D3195004"}]}'
```

- **`commandes-web-du-jour`** — paramètres `date` (AAAA-MM-JJ, défaut aujourd'hui) et `seulementDuJour`. Le stock =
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
  comme l'automate), `seulementDuJour`, `rattachements` (`[{"commande": id, "dossier": "D…"}]`, tirés d'`examiner` :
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

Un refus du serveur sur une mise en attente ou un rejet sort en erreur de l'outil (code 6), avec son message ; rien
n'est écrit.

**Pour un banc** : `ClientServeur.Actif` se lit une seule fois par processus. Un banc qui l'a déjà lu nul (section 5
de `CommandesWebCheck`, en démonstration) pose son client par `OutilsJarvitelCommandesWeb.Serveur` ; l'agent et le
greffe s'ouvrent comme au lancement (`SessionAgent.PreparerAsync(() => client, ["/g<greffe>"], "<greffe>")`).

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

## Comment la porte se protège

- Elle n'écoute que sur 127.0.0.1, sur un port choisi par Windows, et seulement quand l'application de l'agent est
  ouverte (pas sur l'écran de choix du greffe ni sur l'écran de refus).
- Son fichier `%LOCALAPPDATA%\RigV3\porte-jarvitel-<pid>.json` ({port, jeton, pid, greffe, agent, depuis}) est écrit à
  l'ouverture et effacé à la fermeture. `%LOCALAPPDATA%` n'est lisible que par l'agent : sur un serveur RDS, un autre
  utilisateur joint le port mais n'a pas le jeton. `RIGV3_PORTES` remplace ce dossier (banc, copie de travail).
- Le jeton est tiré au hasard à chaque lancement. Tout appel sans lui reçoit 401, avant toute autre règle. Il ne sort
  jamais du fichier : ni dans la sortie de `rig.mjs`, ni dans un message à Autowin, ni dans la page.
- **Aucune route ne décide** : seul le clic Confirmer de l'agent (`PorteJarvitel.Decider`, appelé par la page) fait
  exécuter un plan. Refus, 10 minutes sans réponse ou fermeture de l'application : rien n'est écrit.
- Les outils jouent sur le fil de la fenêtre, comme les appels de la page.

## Pour la carte Confirmer / Refuser (barre Jarvitel)

- La page reçoit `ecouter('jarvitel-demandes', ...)` à chaque changement : la liste des demandes en attente
  (`id`, `outil`, `description`, `resume`, `lignes`, `depuis`, `expire`).
- `appeler('PorteJarvitel.EnAttente')` relit cette liste (au montage de la barre).
- `appeler('PorteJarvitel.Decider', id, true | false)` : vrai si la demande attendait encore. Le résultat de
  l'exécution part à Autowin ; la liste qui suit ne contient plus la demande.

La carte (lot 3) : `web/src/composants/ConfirmationJarvitel.tsx`, dans l'échange de la barre (`ChatJarvitel.tsx`),
tenue par `BarreJarvitel.tsx`. Une demande neuve ouvre la barre si elle est repliée. La carte montre `resume`, puis les
lignes ; les lignes qui commencent par `À voir ` sont rangées à part, sous « À voir : N » (rien n'y est écrit). Après
la décision, la carte reste dans l'échange : « Confirmé à 10:42 », « Refusé : rien n'a été écrit. », ou « Sans
réponse à temps » quand la porte la retire sans décision (délai, fermeture). Une demande encore en attente revient
dans l'échange suivant. Vitest : `ConfirmationJarvitel.test.tsx`, `BarreJarvitel.test.tsx`.

## Le chat : une tâche

`Pont/ChatJarvitel.cs` (lot 3). Autowin classe chaque message en question, bug, envie ou **tache**
(`JARVITEL_NATURE`). Pour une tâche, le message lui donne une seule commande, `node "<dépôt>\Outils\Jarvitel\rig.mjs"
--app <pid de l'application>` : `outils` d'abord, `lire` ce qu'il faut, chaque écriture par `agir` ; il n'édite aucun
fichier et ne lance ni orchestrate ni plan. Le jeton n'est jamais dans le message. Sans porte ouverte ou sans
`rig.mjs` dans le dépôt, la tâche est seulement expliquée à l'agent. Une tâche n'entre pas au carnet Jarvitel. La barre
attend la réponse tant que le tour tourne (« Jarvitel travaille… »), sans délai maximal. Banc : `tests/ChatJarvitelCheck`.

## Essayer à la main

```
.\verifier-copie.ps1 -Compte arthur.lepley       # l'application de la copie, sur le bureau caché
node Outils\Jarvitel\rig.mjs outils
node Outils\Jarvitel\rig.mjs lire contexte
.\verifier-copie.ps1 -Fermer
```
