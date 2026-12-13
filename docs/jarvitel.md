# Jarvitel en local

Windows, .NET 10, Node, WebView2, lanceur Debug de RIG déjà installé et Docker Desktop local avec l’image SQL Server 2022 déjà présente. Employer un **nom neuf** par séance. Aucun serveur partagé. Seuls les comptes fictifs du banc et les greffes 9901 et 9902 sont admis. Le poste et le compte Windows doivent être de confiance. Les identités du banc sont simulées par en-tête HTTP.

## Démarrer depuis la racine de RigV3Desktop

```powershell
$p = '.\Outils\Jarvitel\pilote.ps1'
& $p demarrer -Nom demo -Tests
& $p etat -Nom demo
& $p rig -Nom demo
& $p amitel -Nom demo
```

`-Tests` joue les bancs Jarvitel sur le SQL jetable. Les commandes `rig` et `amitel` ouvrent les deux fenêtres avec des réglages séparés. Les agents les ouvrent sur leur bureau caché. Le dossier de séance est `$env:TEMP\jarvitel-pilote-demo`. Il contient l’adresse locale dans `instance.json` et la règle **désactivée** dans `regle.json`.

## Brancher Autowin pour l’essai uniquement

1. Lire `task_list`. Dans une instance Autowin isolée libre, prendre comme dossier `destination.category` du JSON, avec `AUTOWIN_WATCHDOG_MAILS=0`. Relire aussi les tâches de cette instance. Ne jamais réutiliser une règle étrangère.
2. Créer la seule règle de cet essai avec `task_create({task})` puis vérifier son identifiant, sa destination et le chemin exact de `reveils.log`. Activer avec `task_update({id,patch:{enabled:true}})`. Dans l’instance isolée, les appels natifs correspondants sont `window.api.taskManagerSnapshot()`, `taskManagerCreate(task)` et `taskManagerUpdate(id,patch)`. Ne jamais éditer le stockage du Task Manager.
3. Lancer `& $p veiller -Nom demo`. Seul l’export CSV de la copie est autorisé. Le fichier reçoit des identifiants opaques. Déduplication de 12 minutes, 6 départs par heure, 12 par jour, seuils de 30 USD connus et 12 appels sans tarif par jour. Un rappel peut arriver après une minute. Ne pas relancer à la main.

## Jouer et vérifier

Dans RIG, **Ctrl Maj D**, signaler un export CSV étrange dans le tableur. Actualiser. Si Jarvitel questionne, préciser que le saut de ligne dans une cellule crée une ligne en trop et que les guillemets manquent. Dans Amitel, ouvrir le même numéro et **Contrôles et reçu**. `& $p export -Nom demo` sert la page active pendant deux minutes à l’adresse affichée.

Pour le second cas, attendre la fin de l’exécution. Désactiver la même règle puis lancer les commandes suivantes.

```powershell
& $p pause -Nom demo
& $p seconde -Nom demo
$c = "$env:TEMP\jarvitel-pilote-demo\tests\JarvitelParcoursCheck\bin\Debug\net10.0\JarvitelParcoursCheck.dll"
dotnet $c --incident demo
dotnet $c --lier demo
```

Deux erreurs d’écran ouvrent un travail sans message. Deux reçus privés le rejoignent. Mettre à jour ensemble `destination` et `prompt` avec ceux de `regle-2.json` sur la même règle désactivée. Relire le chemin, la consigne et les limites. Vérifier que la destination ne conserve pas l’ancien `conversationId`. Après contrôle du budget sur 24 h, réactiver la règle et lancer `& $p veiller -Deuxieme -Nom demo`. Dans **Décisions en attente**, demander une précision. Compléter dans RIG puis **Trancher** chez Amitel sur la conservation du saut de ligne.

## Mettre en pause ou arrêter

Désactiver uniquement la règle de la séance et attendre la fin du traitement. Enregistrer la réponse native de `taskManagerSnapshot()` en JSON UTF-8 dans `autowin.json` à côté de `instance.json`. Fermer l’instance Autowin de test. Lancer `& $p pause -Nom demo` pour laisser RIG consultable sans réveil.

Lancer `& $p verifier -Nom demo` avec le script de **la copie Git compilée de l’essai**. Il lance le banc de cette copie depuis sa racine et laisse tourner le serveur de séance. Garder la même révision Git et le vérificateur d’origine pour les deux livraisons. Une exécution directe de `--verifier` depuis le dossier temporaire peut provoquer un refus du vérificateur (code 2). Le banc affiche le motif et rend 1. Le code 0 exige deux reçus rejoués, deux cibles distinctes, la même version servie et les exécutions correspondantes.

Après un refus de la proposition, conserver dans `avant-reprise/` de la séance le premier `autowin.json` et les fichiers `suivis.json` et `reveils.log` du dossier indiqué par `instance.json`. Garder la même seconde cible. Si le client change, régénérer `regle-2.json` avec `regle PILOTE` et mettre à jour les deux champs comme ci-dessus. Vérifier le client avec `node jarvitel.cjs controler` sur le retour refusé, sans envoi.

Tant que le budget est épuisé, laisser la règle et l’adaptateur arrêtés. Après libération vérifiée, reprendre avec **Répondre** sur le même suivi, en rappelant le choix métier. Une seule nouvelle prise en charge est attendue. Remettre en pause et enregistrer le nouveau relevé. Le contrôle compare l’historique à l’archive et conserve l’échec initial dans son bilan.

Si le serveur a été interrompu et que le conteneur SQL de la séance tourne encore, utiliser `& $p reprendre -Nom demo` après la pause. La commande vérifie les trois bases et les deux greffes, puis rouvre la même adresse avec le même carnet. Elle laisse Autowin arrêté.

`& $p arreter -Nom demo` arrête aussi le serveur et supprime ses bases SQL jetables. Le dossier de séance, les suivis, les copies et les preuves locales sont conservés. Après cet arrêt, utiliser un nom neuf.
