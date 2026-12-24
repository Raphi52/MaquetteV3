# Les cinq écrans les plus lourds, tirés au sort (lot 33 du plan-9ec7f16d, 24/12/2026)

PROC_DCA, PROC_ORDOSIGN, PROC_MJUD, PROC_INTEGCREANCE et PROC_MPC étaient « couverts » par un parcours vert, jamais comparés à de vraies demandes.
Ici : 20 demandes validées depuis 2025 tirées au sort par code (40 pour PROC_DCA : 20 DCA, 20 DCADEMAT), rejouées **par la route de l'écran** de la V3, puis
comparées ligne à ligne : demande et ses liens, dossier, évènements, dépôts, décisions, facture et articles, éditions. **Mesure seulement : aucun écran n'est corrigé par ce lot.**

« Identique » se compte **par demande** : aucun écart, sur aucune ligne. Un écart n'est excusé que s'il vient d'un choix de l'agent, ou d'une donnée ou d'un réglage changé depuis.

## Résultat

| Écran | Codes | Tirées | Identiques | Entièrement excusées | Taux | Statut | Refusées par la V3 |
|---|---|---:|---:|---:|---:|---|---:|
| PROC_DCA | DCA, DCADEMAT | 40 | 0 | 0 | 0 % | partiel | 0 |
| PROC_ORDOSIGN | ORDOSIGN | 20 | 0 | 0 | 0 % | partiel | 0 |
| PROC_MJUD | MJUD | 20 | 14 | 2 | 80 % | partiel | 0 |
| PROC_INTEGCREANCE | INTCREA | 20 | 0 | 0 | 0 % | partiel | 0 |
| PROC_MPC | MPC | 20 | 0 | 0 | 0 % | partiel | 2 |

Un 0 % ne dit pas que l'écran ne marche pas : l'acte s'enregistre (118 sur 120, dont 3 contestations après que l'outil a posé la date que l'écran ne laisse pas saisir), mais il manque à **chaque** demande au moins une valeur que RIG v2 écrit, souvent la même.
INTCREA le montre : sur 15 des 20, le seul écart est la date de validation de la demande.
Pour MJUD, 8 des 20 demandes ne disent pas ce que l'agent a modifié : l'outil y ressaisit une valeur neutre (note ou date de saisine), ces 8-là prouvent la demande créée, pas le geste d'origine.

## Rejouer

`RigV3.Repetition` = `Outils/Repetition`. Même graine, même base : mêmes demandes.

```
RigV3.Repetition tirer-demandes --codes DCA,DCADEMAT,ORDOSIGN,MJUD,INTCREA,MPC --nombre 20 --avant 2026-03-25 --graine lot33 --exclure docs/reconstruction/couverture-v2/ecrans.md,docs/reconstruction/couverture-v2/tirages-lot23.md
```

(`ecrans.md` tel qu'au commit a00574f3.) Sur un jeu à soi (`demandes-a-soi`, avec `--judiciaires` pour les codes autres que DCA et DCADEMAT ; `RIGV3_SQL` et `soc.Greffe.Serveur` vers son propre SQL),
un jeu neuf avant chaque passe, `--demandes <liste> --serveur <url> --fichier <jeu>` : `rejouer-comptes-annuels`, `rejouer-signature`, `rejouer-affaire` (MJUD), `rejouer-creances`, `rejouer-procedure` (MPC).

- **DCA** : 6571901, 6665038, 6781973, 6948405, 6770435, 6569755, 6781049, 6979762, 6816833, 6824953, 6943938, 6724941, 6763784, 6765488, 6815993, 6672962, 6763397, 6710060, 6702134, 6575796.
- **DCADEMAT** : 6577375, 6762681, 6741480, 6589949, 6731457, 6790862, 6883225, 6934123, 6963374, 6978344, 6724573, 6840668, 6554442, 6903536, 6987021, 6717745, 6958884, 6781529, 6798804, 6762320.
- **ORDOSIGN** : 6753725, 6834307, 6764032, 6800631, 6587334, 6734334, 6546660, 6837560, 6886619, 6709766, 6998922, 6803421, 6944045, 6635033, 6734376, 6760621, 6782341, 6908354, 6538850, 7020556.
- **MJUD** : 6983484, 6970777, 6576662, 6704638, 6636255, 6947302, 6810129, 6682625, 6851267, 6830331, 6790987, 6805306, 6814768, 6640695, 6633873, 6670574, 6868956, 6869945, 6895992, 6674167.
- **INTCREA** : 6836227, 6810500, 6540329, 6938385, 6810632, 6579035, 6801678, 6540448, 6938379, 6801707, 6801705, 6715409, 6788646, 6915091, 6678960, 6803556, 6935337, 6766899, 6580769, 6938282.
- **MPC** : 6750477, 6687585, 6882427, 6782896, 6937304, 6984175, 6642685, 6808589, 6758150, 6984697, 6620385, 6924687, 6986905, 6809700, 6764065, 6698807, 6939217, 6817694, 6606738, 6815233.

## Lot 36 : PROC_ORDOSIGN repris (plan-9ec7f16d, 24/12/2026, conv-3165)

Tirage **neuf** de 20 demandes, mesuré le **24/12/2026 à 19 h 23, avant toute retouche tirée de lui** : **12 identiques, 6 entièrement excusées = 18 sur 20, 90 %**.

```
RigV3.Repetition tirer-demandes --codes ORDOSIGN --nombre 20 --avant 2026-03-25 --graine lot36 --exclure docs/reconstruction/couverture-v2/ecrans.md,docs/reconstruction/couverture-v2/tirages-lot33.md
```

- **ORDOSIGN** : 6538275, 6676596, 6587341, 6720971, 6971335, 6599176, 6890688, 6782764, 6898487, 6607580, 6919718, 6577786, 6710688, 6944099, 6884014, 6573822, 6909442, 6574009, 6990545, 6829046.

| Tirage | Avant le lot | Premier passage | Après la dernière retouche |
|---|---:|---:|---:|
| lot 33 (20) | 0 | 16 identiques | 17 identiques + 3 excusées = 20 |
| lot 36, neuf (20) | | **12 identiques + 6 excusées = 18 (90 %)** | 14 identiques + 6 excusées = 20 |

Les excuses du tirage neuf, une par une, chacune lue dans RIG_DEV :

| Demande | Ce qui diffère | Preuve |
|---|---|---|
| 6676596 | courriers de l'astreinte à 1 500 EUR | réédition faite après la signature (`Rééditer`) ; maquette retirée et avis à la préfecture changé en notification en octobre 2025 |
| 6587341 | destinataires de la procédure | procédure convertie en liquidation le 01/04/2025, après la signature du 20/02/2025 : les organes d'alors ne sont plus en mission |
| 6971335 | quatre éditions de plus en V3 | réédition d'une partie des courriers ; la signature d'origine, 6951302, a tous les destinataires |
| 6599176 | un organe de plus, une lettre de plus | commissaire nommé par le plan du 04/08/2025, après la signature ; lettre retirée par l'agent (numéro d'ordre 142 absent) |
| 6782764 | courrier au second dirigeant ; une adresse | courrier retiré par l'agent (numéros d'ordre 143, 144 et 146 absents) ; adresse du dirigeant changée depuis |
| 6829046 | un imprimé de recommandé | réédition du même jour que 6828259 ; imprimé ajouté à la main (type LIBRE) |

Celles du tirage du lot 33 : 6734334 (22 des 43 affaires de la demande et 2 relances n'existent plus dans RIG_DEV), 6803421 (même réglage d'octobre 2025 que 6676596, à 3 000 EUR),
6944045 (le mandataire est à la fois mandataire et commissaire au plan : RIG v2 a préparé les deux courriers, l'agent en a retiré un, trou dans les numéros d'ordre).

Les deux défauts vus au tirage neuf, corrigés ensuite : l'exemplaire du greffe sans « Document interne » (6710688), la facture marquée pour le coffre-fort (6884014).

| Défaut | Suite |
|---|---|
| O1 | corrigé : colonne « Date de décision » par ligne, préremplie par la date prévue, modifiable ; décision, minute, mesure, coffre et arrivée du dépôt la suivent, l'évènement reste au jour comme dans RIG v2 ; la lettre imprimée la cite |
| O2 | corrigé : lien `2V` de la demande à l'évènement |
| O3 | corrigé dans l'écran : la facture est verrouillée (posée par `EcrivainOrdonnancesASigner.cs`, pas par `EditionsV2.cs:151`). Le recto verso marchait déjà : les relances manquaient au jeu du lot 33 |
| O4 | corrigé : mandataires et intervenants dont le coffre était ouvert à la date de la décision ; dépôt préparé, rien n'est envoyé |
| O5 | corrigé : numéro de la procédure sur les éditions de l'évènement |
| de plus | IP européenne refusée, case LRAR par ligne, comme dans RIG v2 |

6998922 et 6803421, **le nombre d'exemplaires** : la V3 a raison. Le réglage vaut 2 et RIG v2 le garde presque toujours (1 617 fois sur la même maquette) ; ici l'agent a mis 1 au tableau (le lot 6676578 porte 1 et 2 pour la même maquette).

Reste différent de RIG v2, à l'écran : RIG v2 coche seul les lignes suivantes de même date (ici, « Tout cocher »), et ses colonnes Intervenant, Modif DJ et Modifier facture ouvrent d'autres écrans.
**À vérifier avant la bascule** : `SURV_NO_FACT_BY_TYPE_DEC` vaut 1 dans RIG_DEV depuis le 18/04/2025, alors que les 3 691 injonctions de juin 2025 à mars 2026 ont leur facture ; avec 1, la V3 n'en met pas.

## Défauts des écrans

Taille : P = petite (une ligne ou une valeur), M = moyenne, G = grosse. « Touchées » = parmi les demandes tirées ; la fréquence dans RIG_DEV est dite quand elle a été mesurée.
Chemins V3 : `EG/` = `Serveur/Socle/EcransGeneres/`, `EM/` = `Serveur/Socle/EcransMain/`. Chemins RIG v2 : sous `D:\RigApplication\Source`.

### PROC_DCA

| # | Ce que l'agent verrait | V3 | RIG v2 | Touchées | Taille |
|---|---|---|---|---:|---|
| D1 | rien ; l'évènement est marqué « objet du dépôt » à tort | `EG/DepotsRcsV2.cs:214` (`EstObjetDepot` = true) | `DossierRCS.cs` (~:266, AddEvenementRcs) ; 0 sur environ 30 000 dépôts depuis 2025 | 40/40 | P |
| D2 | la facture en file reste modifiable, RIG v2 la verrouille | `EG/EditionsV2.cs:151` (`DMNED_READ_ONLY` = false) | `DemandeEdition.cs:1297` | 40/40 | P |
| D3 | nom de la demande sans la date de clôture (« SOCIÉTÉ (31/12/2024) ») | `EG/EcrivainComptesAnnuels.cs` | `ETP_EXERCICES.cs:114`, `:127` ; règle en service depuis fin juillet 2025 | 26/40 | P |
| D4 | **le déposant dématérialisé ne reçoit plus son courriel** : ni objet, ni corps, ni pièces jointes, ni envoi à la validation | `EG/EcrivainComptesAnnuels.cs` ne lit pas les réglages `INPI_MODELE_EMAIL_DCA` et `_RECLA`, pourtant repris dans `soc.Reglage` | `PROC_DCA.cs:1167-1200` | 20/20 DCADEMAT | M |
| D5 | dépôt reçu de l'INPI non marqué « déjà à l'INPI » : il risque de lui être renvoyé | `EG/DepotsRcsV2.cs:199` (`EstEnvoyeInpi` = `s.EnvoiInpi`, non posé par `EcrivainComptesAnnuels.cs`) | `ActionRcs.cs:240-241` | 20/20 DCADEMAT | P |
| D6 | « . » imprimé dans l'adresse de la facture quand la voie est dans le complément | `EM/EcritureFactures.cs:185` | `Facture.cs:839-848` (un blanc) | ~18/40 | P |
| D7 | références du client absentes de la facture | `EM/EcritureFactures.cs:177-180` (colonne `FACTU_REFERENCES_CLIENT` non écrite) | `Facture.cs:178` | 12/40 | P |
| D8 | **une demande déjà en attente au guichet reste en attente, la V3 en crée une seconde** | `EG/EcrivainComptesAnnuels.cs` (toujours une demande neuve) | la demande ouverte est reprise ; 48 % des 8 838 DCA depuis 2025 naissent d'une demande mère | 7/20 DCA | M |
| D9 | l'édition part à l'adresse mail du client, pas à celle du dépôt reçu | `EG/EcrivainComptesAnnuels.cs` | le courriel du flux (`DMTDCA_XML`) | 6/20 DCADEMAT | P |
| D10 | frais de réclamation non notés sur l'évènement attendu | `EG/EcrivainComptesAnnuels.cs` | `PROC_DCA.cs:620-630`, `:768-780` | 4/4 réclamations INPI | P |
| D11 | réclamation facturée deux fois (6672962), à confirmer | `EG/EcrivainComptesAnnuels.cs` | une seule facture dans RIG_DEV | 1/40 | P |

À prévoir le jour de la bascule : RIG v2 ne remplit pas `DMTDCA_CONFIDENTIALITE` et relit la confidentialité dans le flux (`FluxGeneriqueDca.cs:201-206`) ; la V3 l'écrit à la réception (`DematComptesAnnuels.cs:395`).
Un dépôt reçu par RIG v2 et traité dans la V3 paraîtrait **non confidentiel**. L'outil pose la valeur pour comparer le reste.

### PROC_ORDOSIGN

| # | Ce que l'agent verrait | V3 | RIG v2 | Touchées | Taille |
|---|---|---|---|---:|---|
| O1 | **l'ordonnance est datée du jour de la signature, pas de la date prévue**, et aucun champ ne permet de la changer ; le numéro de minute suit | `EG/EcrivainOrdonnancesASigner.cs:234`, `Pont/EcransGeneres/ModifierEnvois.cs:165-197` | `OPE_LISTE_ORDONNANCES.cs:1000-1002` (préremplie par `DCJDC_DATE_PREVUE`), `:2705` ; date prévue gardée sur 1 086 des 1 087 de février 2026, 833 des 847 de mars | 19/20 | M |
| O2 | rien ; la demande n'est pas reliée à l'évènement de la notification | `EG/EcrivainOrdonnancesASigner.cs:465` (LierAsync ne pose que la procédure) | lien `2V` sur 99 % des ORDOSIGN | 19/20 | P |
| O3 | facture modifiable (12), et pas en recto verso (6) | `EG/EditionsV2.cs:151` | `OPE_LISTE_ORDONNANCES.cs:2814` | 12/20 | P |
| O4 | **le courrier du mandataire est imprimé au lieu d'être déposé à son coffre-fort** | `EG/EcrivainOrdonnancesASigner.cs:1076` (ne connaît que les destinataires `INST_`) | `DecisionJudiciaire.cs:1840-1872` (ADeposerCoffre) | ~9/20 (procédures collectives) | M |
| O5 | numéro de la procédure collective absent des éditions | `EG/EcrivainOrdonnancesASigner.cs:465` | rôle, RJ et répertoire dans RIG_DEV | ~9/20 | P |

### PROC_INTEGCREANCE

| # | Ce que l'agent verrait | V3 | RIG v2 | Touchées | Taille |
|---|---|---|---|---:|---|
| C1 | demande validée **sans date de validation** : absente des listes par date | `EG/EcrivainIntegrationCreances.cs:125`, `:138` (l'état seul) | `OPE_CREANCES_BASE.cs:373-380` ; 0 sans date sur environ 13 860 | 19/20, seul écart de 15 | P |
| C2 | contestation refusée : « date de l'acte introductif » exigée, **aucun champ pour la saisir** | `EG/ContestationsCreancesV2.cs:190`, `Pont/EcransGeneres/Facturer.cs:78` (le champ n'existe que dans `ExpressoPc.cs:493`) | `OPE_INFOS_PC_CREANCES.cs:163` ; 3 372 créances contestées sur 4 147 arrivent sans date (81 %) | 3/5 contestations | M |
| C3 | la demande de contestation n'a ni numéro, ni lien vers son affaire et sa procédure : introuvable par le numéro de rôle | `EG/ContestationsCreancesV2.cs:315-321` (`RattacherAsync`, `CreationV2.cs:457`, n'est pas appelée) | 5 163 sur 5 163 ont leur numéro et leur procédure, 4 235 l'instance | 4/4 | P |
| C4 | la demande du lot (« Contestations de 15 créances pour… ») n'existe pas | `EG/EcrivainIntegrationCreances.cs` | `OPE_CREANCES_CONTESTATION.cs:327-337` ; 589 depuis 2025 | 1/1 | P |
| C5 | nom de l'affaire « CRÉANCIER # DÉBITEUR » au lieu du créancier seul ; mode de présentation du débiteur, texte de l'acte et première audience vides | `EG/ContestationsCreancesV2.cs:327-353` | `IntegrationCreances.cs:232`, `:278`, `:302`, `:313` | 4/4 | P |

### PROC_MPC

| # | Ce que l'agent verrait | V3 | RIG v2 | Touchées | Taille |
|---|---|---|---|---:|---|
| P1 | une modification faite depuis la procédure sur une de ses affaires sort en demande **MJUD**, sans le numéro de la procédure | `EG/LecteurProceduresCollectives.cs:88` (choix écrit : l'affaire s'ouvre dans la fiche MJUD) | `PROC_MPC.cs:194-306` | 13/20 (9 283 demandes MPC sur 14 318 depuis 2025) | M |
| P2 | **un évènement « avec dépôt » saisi sur une affaire ne crée ni le dépôt ni son certificat**, sans le dire | `EG/EtapesInstanceV2.cs:1856` | `OPE_DEPOT.cs:174-276` ; 2 433 demandes depuis 2025 | 7/20 | G |
| P3 | l'auteur et le texte de l'évènement ne se saisissent pas : le texte standard remplace celui de l'agent | `Pont/EcransGeneres/ModifierAffaire.cs:203-218` (aucun champ) | étape « Événements » de PROC_MPC | 3/20 | P |
| P4 | demande MPC sans date de validation ni numéro d'arrivée | `EG/EcrivainProceduresCollectives.cs:970` (`CreerDemandeAsync`, sans l'arrivée) | `Demande.cs:476-517` | 3/3 (sur la procédure, avec demande) | P |
| P5 | aucune demande quand rien n'est facturé ni édité | `EG/EcrivainProceduresCollectives.cs:71` (décision du chef déjà écrite) | RIG v2 en pose toujours une | 2/20 | P |
| P6 | **modification refusée : « Aucun article facturé »**, sans moyen de dire « rien à facturer » | `EG/EcrivainProceduresCollectives.cs:881` | 1 675 des 2 481 demandes sur une procédure hors forfait n'ont aucun article (68 %) | 1/20 | P |
| P7 | évènement à publier au journal d'annonces légales (3PLSAUV) refusé | `EG/EcrivainProceduresCollectives.cs`, refus écrit « ne la pose pas encore » | RIG v2 pose l'annonce | 1/20 | M |
| P8 | facture modifiable et imprimée d'office | `EG/EditionsV2.cs:151` | `DemandeEdition.cs:1297` | 3/3 factures | P |

### PROC_MJUD

| # | Ce que l'agent verrait | V3 | RIG v2 | Touchées | Taille |
|---|---|---|---|---:|---|
| J1 | facture modifiable | `EG/EditionsV2.cs:151` | `DemandeEdition.cs:1297` | 2/3 factures | P |
| J2 | **articles facturés tout de suite** ; RIG v2 sait les noter et les facturer plus tard, avec la facture finale : le client recevrait deux factures | `EG/EcrivainInstanceJudiciaire.cs:40` (une facture à chaque fois) | étape Facturation, réglages `MJUD_TYPE_FACTURATION_…` (`OPE_FACTU_JUD.cs:372-374`) ; 326 des 1 956 demandes avec articles n'ont pas de facture à elles (17 %) | 1/20 | M |
| J3 | rien ; la demande n'est pas reliée à l'évènement, et un placet est édité en plus | `EG/EcrivainInstanceJudiciaire.cs` | lien `2V` | 1/20 | P |

## Écarts excusés, un par un

- **MJUD 6814768** : l'agent a coché l'impression de l'ordonnance (case de l'édition). **MJUD 6869945** (et une ligne de 6947302) : « ressort » choisi par l'agent ; pour ce type RIG_DEV en compte 375 à « 0 » et 396 à « 2 », aucune règle ; l'étape Décision de la V3 a la valeur, l'outil ne la ressaisit pas.
- **Affranchissement 801 manquant** (relances DCA, MJUD 6970777 et 6947302, MPC 6817694) : la composition de ces titres dans RIG_DEV n'a pas le 801, alors que les demandes l'ont (858 sur 866 pour 24-DCAINJF_DEPO). La V3 suit la composition ; **la source du 801 n'a pas été trouvée**, l'écart ne compte pour aucune demande devenue identique.
- **DCA** : agrafage (réglage de l'imprimante, à 0 aujourd'hui) ; impression des éditions INPI de 7 demandes (réglage passé à 0 fin juillet 2025) ; lettre de réclamation, exemplaires et impression (réglage changé) ; pièce de résultat « commandable » sur 5 (`DepotRcs.cs:105` la crée non commandable) ; bordereau du mandataire décoché par l'agent (3) ; lettre d'avertissement de 6577375 (case de l'agent) ; adresse, client ou dossier changés depuis : 6569755, 6762681, 6731457, 6717745.
- **ORDOSIGN** : titre exécutoire des 3 injonctions de payer (le PDF n'est pas dans le jeu) et sa nature au Tribunal digital ; mandataires ou procureur renommés, adresses mail complétées depuis ; 6734334 (43 décisions, 21 présentes dans le jeu) ; 6734376 (rejouée après sa demande mère). À confirmer : 2 exemplaires au lieu d'un sur 6998922 et 6803421.
- **INTCREA** : convocations du débiteur et liste des contestations en plus : les contestations tirées appartiennent à un lot dont RIG v2 ne convoque le débiteur qu'une fois ; rejouée seule, chacune est la première. Adresse mail d'un mandataire complétée depuis (6803556). L'audience est celle notée sur la créance.
- **MPC** : indicateur et date EXPERIAN (un service les pose après) ; adresses mail de mandataires complétées ; pièces numérisées jointes par l'agent (6882427, 6782896, 6984175) ; montant libre des débours de 6606738 et 6815233 (tapé par l'agent, non ressaisi par l'outil).
- Aucune de ces excuses ne rend identique une demande de DCA, ORDOSIGN, INTCREA ou MPC : chacune garde au moins un défaut du tableau de son écran.

## Limites

- Une valeur que seul l'agent connaissait (texte libre, case cochée puis décochée) est ressaisie depuis ce que RIG v2 a enregistré, quand l'écran a le champ.
- Dates : la V3 enregistre au jour du rejeu ; les dates du jour de la demande sont comparées entre elles.
- Rien n'est parti vers l'extérieur ; ni nom ni adresse ne figure ici.
