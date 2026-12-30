# Saisie d'une inscription d'endettement : champ par champ face à RIG v2

Plan-502d009e, lot 2 (30/12/2026). Trois types : crédit-bail (C), nantissement de fonds de commerce (N), privilège de la Sécurité sociale (S).
RIG v2 : `RIG\DLL\EtapeRCS\Rig_Etape_Endettement` (OPEG_*, OPE_*), réglages de `INSCRIPTION_PARAMETRE` lus dans RIG_DEV
(`tests/EcransGeneresCheck/ParametresInscription.rigdev.txt`). V3 : `Pont/EcransGeneres/Inscriptions.cs`, règle par type `Serveur/Socle/EcransGeneres/ReglesInscription.cs`.

O = obligatoire, F = facultatif, — = absent pour ce type, dans RIG v2 **et** dans la V3. La comparaison des 32 types est rejouée par `.\tests.ps1 EcransGeneresCheck`
(`ReglesParType.cs`) : un réglage de RIG v2 ni comparé ni expliqué la met au rouge.

| Étape | Champ | C | N | S | V3 |
|---|---|---|---|---|---|
| Inscription | Type | O | O | O | en premier, par son nom |
| Inscription | Date d'inscription (vide : jour de travail) | F | F | F | repris |
| Inscription | Date d'effet | F | F | F | repris |
| Inscription | Date de péremption | calculée : 5 ans | calculée : 10 ans | calculée : 2 ans 6 mois | montrée au récapitulatif, jamais saisie |
| Inscription | Demande reçue d'Infogreffe | F | F | F | repris |
| Débiteur | Dossier du registre (nom, SIREN, numéro de gestion) | O | O | O | une seule recherche |
| Débiteur | Hors registre : société ou personne, nom, prénoms, naissance, forme, SIREN, adresse | F | F | F | repris |
| Débiteur | Matricule employeur | — | — | O | repris, un par débiteur |
| Débiteur | Débiteurs suivants | F | F | F | même recherche |
| Débiteur | État d'endettement, Kbis, certificat de non-faillite, types de l'état | F | F | F | « Commande d'état » et par débiteur suivant |
| Créancier | Nom | O | O | O | recherche au répertoire, ou saisie libre |
| Créancier | Adresse, code postal, ville | O | O | O | repris |
| Créancier | Civilité, prénoms, nom d'usage, forme juridique, SIREN, ville du RCS | F | F | F | repris |
| Créancier | Domicile élu et son adresse | F | F | F | repris |
| Créancier | Créanciers suivants | F | F | — | repris |
| Créance | Montant, monnaie | F | F | F | repris |
| Créance | Date d'exigibilité | F | F | F | repris |
| Créance | Taux d'intérêt | F | F | F | repris |
| Créance | Créances futures | F | F | F | repris |
| Créance | Dispositions particulières | F | F | — | repris |
| Créance | Marque, brevet, dessin ou modèle | — | F | — | repris |
| Bien | Désignation | O | O | — | repris |
| Bien | Type de bien | F | F (« un fonds de commerce » d'office) | — | repris |
| Bien | Autres éléments | F | F | — | repris |
| Bien | Désignation du contrat, immatriculation | F | — | — | repris |
| Bien | Adresse du bien | — | F | — | repris |
| Bien | Biens suivants | — | F | — | repris, à l'adresse du premier si rien n'est saisi |
| Acte | Nature, date, auteur, actes suivants | — | O | — | repris, nature choisie dans la liste du type |
| Mention | Nantissement judiciaire (péremption provisoire à 3 ans) | — | F | — | repris |
| Mention | Mention en marge, commentaire, commentaire publiable | F | F | F | repris |
| Éditions | Lettre d'envoi, récépissé, facture, bordereau de numérisation | d'office | d'office | d'office | se décochent |
| Éditions | Certificat INPI | — | F | — | repris |
| Éditions | Certificat de dépôt, réquisition de mention en marge | F | F | F | repris |
| Facturation | Client, articles, frais postaux, encaissement | F | F | F | repris, articles calculés |
| Décision | Réclamer, mettre en attente, refuser, motif, recommandé | F | F | F | repris |

## Écarts, avec leur raison

- **Texte type du bien** : RIG v2 proposait un texte tout fait selon le type de bien (`TEXTE_PAR_DEFAUT`). Cette table n'est pas dans la base de la V3 : l'agent recopie le bordereau.
- **Avec résolution (créancier)** : `GererCreancierResolution` vaut 0 pour tous les types de RIG v2, aucun greffe ne voyait ce champ.
- **Date de péremption** : calculée dans les deux logiciels et en lecture seule dans RIG v2 pour ces types (`OPE_INSCRIPTION.cs:99-116`). Une péremption provisoire se demande par « Nantissement judiciaire ».
- **Faculté de déplacer les choses fongibles** : le réglage existe dans RIG v2 sans champ derrière ; la V3 l'offre aux types qui l'activent (gage).
- **Choses fongibles, parts sociales, action résolutoire, pacte commissoire, échéance, convention de l'article 244, prix, matériel déplacé, facture annexée** : absents de C, N et S dans RIG v2 comme ici ; la V3 les montre aux types que RIG v2 désigne.
- **Bateaux et navires** : autre lot du même plan.
