# Montrer l'endettement à des greffiers (15 minutes)

Rejoué à l'écran le 31/12/2026, sur les données de développement. La date de travail y est le **20/10/2026**.

**Avant de commencer** : lancer l'application par `.\dev.ps1`, fermer les onglets ouverts, fermer Word. Rien ne part chez un tiers.

**Le débiteur** : HOME ADEQUATION, SIREN 889 330 395, Fontaine. **Le créancier** : SOGELEASE FRANCE, au répertoire.

| | Ce qu'on fait | Ce qu'on montre |
|---|---|---|
| 1 | Barre du bas : **Endettement**. | Les huit gestes dans l'ordre du travail. Taper « gage » ou « crédit-bail » dans la recherche mène au bon écran. |
| 2 | **Saisir une inscription**. Type : *Crédit-bail*. Débiteur : taper `ADEQUATION`, choisir HOME ADEQUATION. Créancier : taper `SOGELEASE`, choisir SOGELEASE FRANCE. Montant : `48000`. Bien : `Un véhicule utilitaire Renault Master, immatriculé GA-123-BC`. **Valider l'inscription**. | Le débiteur et le créancier se remplissent seuls. La péremption est calculée : cinq ans. Le message donne le numéro de l'inscription, la demande et la facture. **Noter le numéro.** |
| 3 | **Rechercher une inscription** : taper `HOME ADEQUATION`, double-clic sur la ligne au numéro noté. | Toute l'inscription sur une page. Les boutons Radier, Renouveler, Corriger et Ajouter une mention sont en haut. |
| 4 | **Ajouter une mention**. Type : *Mention transfert du siège social*. Texte : `Transfert du siège social au 12 rue des Alpes, 38600 FONTAINE.` Décision : *Valider*. **Enregistrer**. | L'article et la facture sont calculés. La mention prend son numéro au registre. |
| 5 | **Renouveler une inscription** : taper le numéro noté, double-clic. Décision : *Renouveler*. **Vérifier**, puis **Enregistrer**. | « Vérifier » contrôle tout sans rien écrire. L'ancienne inscription est radiée par caducité, la nouvelle vaut jusqu'au 20/10/2031. **Noter le nouveau numéro.** |
| 6 | Barre du bas : **États et registres**, **État d'endettement**. Taper `HOME ADEQUATION`, cocher la ligne, **Éditer l'état**, puis **Visualiser**. | L'état certifié s'ouvre dans Word : le crédit-bail, son bien, la mention et l'inscription qu'il renouvelle. Fermer Word. |
| 7 | **Radier une inscription** : taper le nouveau numéro, double-clic. Code de l'acte : *Bordereau de radiation*. Date de l'acte : `20/10/2026`. Décision : *Radier*. **Enregistrer**. | Sans texte saisi, celui de la radiation se compose seul depuis l'acte. |
| 8 | **Rechercher une inscription** : taper `HOME ADEQUATION`, ouvrir le nouveau numéro. | Les mentions, la radiation, la chaîne des renouvellements, les pièces et l'historique de chaque geste. |

**S'il reste du temps**

- **Saisir une inscription**, puis **Par lot** : les inscriptions reçues d'un créancier, déjà remplies. Lot fictif `E9990001`, cinq inscriptions : les deux premières sur HOME ADEQUATION, la troisième sans montant (*Rejeter*, motif *Défaut de montant*), les deux dernières au nom d'entreprises inventées (*Nouvelle entreprise*). Une fois le lot validé, `Outils\Repetition\lot-recu-fictif.sql` en pose un autre, à jouer sur la base « baseV3 » des données de développement (`%LOCALAPPDATA%\RigV3\donnees-dev.json`).
- **Registre des réquisitions**, novembre 2026 : les états délivrés dans le mois. Ne pas prendre décembre : des états d'essai y sont sans débiteur connu.
- **Statistiques des nantissements** : inscriptions, radiations et états, par type.

**À savoir avant qu'on pose la question**

- *Surveillances reçues* est vide : aucun fichier de créancier n'est dans la base de développement. L'écran le dit.
- Sur l'état, « RCS (Ville) » est suivi d'un point : la base de développement porte le greffe fictif 9995, sans ville. Un vrai greffe y lit la sienne.
- HOME ADEQUATION porte déjà sept inscriptions d'essai, toutes radiées (2026C000816 à 2026C000822). La vôtre s'affiche **en haut de la liste**, « En vigueur » : prendre toujours le numéro noté. Chaque répétition en ajoute deux, radiées.
- Le renouvellement des inscriptions du Trésor et la suppression (réservée aux erreurs de saisie) sont à part, dans **États et registres**.
