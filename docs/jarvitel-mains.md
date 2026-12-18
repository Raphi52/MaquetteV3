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

`ecrans` lit les mêmes sources que `docs/formation/ecrans-par-metier.md` (le menu, le métier de chaque écran, ce qui
est construit) : le banc vérifie que chaque écran RCS du document est rendu par l'outil.

<!-- Chaque lot du plan ajoute ici la ligne de ses outils, et sa section plus bas si elle a des règles propres. -->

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

## Essayer à la main

```
.\verifier-copie.ps1 -Compte arthur.lepley       # l'application de la copie, sur le bureau caché
node Outils\Jarvitel\rig.mjs outils
node Outils\Jarvitel\rig.mjs lire contexte
.\verifier-copie.ps1 -Fermer
```
