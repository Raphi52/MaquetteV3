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
- **Bateaux et navires** : voir ci-dessous (lot 7).
- **Article facturé** : la V3 le lit dans `RIG_PARAMETRE` comme RIG v2. Quand la base commune n'est pas reprise (base de développement), une inscription ou un renouvellement prend l'article que `TYPE_INSCRIPTION` et `TYPE_CATEGORIE_BIEN` portent, aux bornes d'origine 7 800, 20 800 et 41 600 € (`Inscription.cs:2187-2191`). Une mention en marge, un renouvellement ou une radiation prend l'article qui en dérive, s'il est au catalogue (« 16-PNCB » donne « 16-PNCBMM » pour les deux premiers et « 16-PNCB » pour la radiation) ; les parts de société et l'hypothèque maritime n'ont pas ce repli.
- **Hors du ressort** : jugé sur `CodeGreffePourAdresse` (`DataEntreprise.cs:880`), pas sur le code du greffe : 3801 pour la base de développement 9995.
- **Récapitulatif** : une ligne d'article montre son montant hors taxes, composants compris. La TVA s'arrondit sur toute la facture, des lignes TTC n'en feraient pas toujours le total.

## Bateaux et navires (lot 7, 30/12/2026)

| Type | Ce qu'il grève | Numéro cherché |
|---|---|---|
| Hypothèque maritime (Q), saisie de navire (SM) | un navire, en copropriété | numéro d'enregistrement |
| Hypothèque fluviale (H), saisie (SF), jugement de propriété (JF) | un bateau fluvial | numéro d'immatriculation |

Repris de RIG v2 : l'étape suit les réglages `EtatBateau` et `EtatBateauHF` (`OPEG_INSCRIPTION`), les champs et leurs longueurs (`OPEG_BATEAU`, `OPE_BATEAU_HF`), les parts à 100 % (`OPE_COPROPRIETE`), une nouvelle fiche à chaque correction d'un navire (`Bateau.cs:265`), l'inscription sur la dernière fiche et le débiteur relié à sa part (`Inscription.cs:1691-1830`), la commande de l'état du navire (`PROC_CINS.cs:217-256`). Mention en marge, radiation, renouvellement, correction et suppression sont ouverts.

Écarts, avec leur raison :

- **L'envoi à la blockchain des hypothèques maritimes est ÉTEINT** : rien ne part vers un tiers depuis ces écrans. Dans RIG_DEV, `IsBlockchain` vaut 0 pour tous les types. Dans un greffe où il vaut 1, la saisie, la mention, la correction et la radiation notent l'inscription « à envoyer » (`EtatMaritimeV2.cs`) ; l'envoi est un traitement à part, sans aucun greffe d'office (`HypothequesMaritimes.cs`, `traitements.md`).
- **La fiche du bateau** se tient dans « Bateaux et navires », l'inscription la choisit : RIG v2 la saisissait dans l'inscription.
- **« Interroger la DAM »** : service externe, non repris, ni le contrôle de compétence du port qui en venait.
- **Le débiteur copropriétaire** est reconnu par son SIREN, sinon par son nom ; RIG v2 le faisait cliquer. Une part inférieure à 100 % est dite avant d'inscrire.
- **L'état par bateau** n'existe que pour un navire (`Bateau.cs:354-385`) : un bateau fluvial sort dans l'état de son débiteur.
- **Le numéro d'enregistrement dans le détail de l'état** : le modèle `LOT2_ETAT_END_BATEAU_HM` demande `BTEAU_NUM_ENREGISTREMENT`, que `OPE_BATEAU.cs` ne fournit pas ; RIG v2 y laisse un blanc, la V3 l'écrit.
- **Article de l'hypothèque maritime** : paliers de 100 000 € et 10 000 000 € (`Inscription.cs:2187-2224`), au lieu de ceux des autres inscriptions. L'article d'une mention, d'un renouvellement ou d'une radiation d'hypothèque maritime se choisit à la main : seule la base commune le porte.
- **Données fabriquées** : la base de développement n'a ni bateau ni inscription sur bateau. Le jeu `tests/EcransGeneresBaseCheck/Jeux/PROC_BATEAU.sql` est inventé ; aucune comparaison avec une vraie inscription de RIG v2 n'a été possible.

## Parcours joués à l'écran (30/12/2026, copie de RIG_DEV)

| Type | Inscription | Registre | Péremption | Facture | Documents |
|---|---|---|---|---|---|
| Crédit-bail, 48 500,75 € à 4,25 % | 2026C000816 | 26e0002012 | 20/10/2031 (5 ans) | 16,91 € TTC | lettre d'envoi, récépissé, facture, bordereau |
| Nantissement de fonds, 120 000 € à 3,85 %, acte notarié | 2026N000223 | 26e0002014 | 20/10/2036 (10 ans) | 114,88 € TTC | les mêmes |
| Sécurité sociale, 15 230,40 € | 2026S000017 | 26e0002013 | 20/04/2029 (2 ans et 6 mois) | 8,46 € TTC | les mêmes |

La nature de l'acte d'un nantissement n'avait aucun choix sur la copie de développement : sa table de correspondance (`COMPATIBILITE_TYPEINS_ACTEEND`, 877 lignes) y était coupée à 200. Elle y est maintenant entière (`Outils/Repetition/DonneesDev.cs`).
