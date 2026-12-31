# Les procédures collectives et leurs événements

Lot 20 du plan-ed72ac5b (29/12/2026). Une procédure, ce qui lui arrive, ses états et leurs codes sont dans le schéma `pcol`. Les personnes
autour d'elle (juges, mandataires, dirigeants, intervenants), ses établissements et ses dépôts y sont depuis le lot 30 (§ 5).

## 1. Ce qui est en place

| Pièce | Fichier |
|---|---|
| Migration : 17 tables | `Base/migrations/PCOL-003_procedures.sql` |
| Règles d'import et de contrôle | `Serveur/Import/ReglesProcedures.cs` : chaque colonne V2, sa colonne V3, ou la raison de son abandon |
| Le débiteur d'une procédure | `DebiteurPc` : `Dossier("p")` rend le numéro d'un dossier inscrit, `NonInscrit("p")` celui d'un non-inscrit |
| Une colonne nommée par morceaux | `Import.Procedures.ColonneV3("PRCLL_" + nom)` : une colonne non reprise lève une erreur, au lieu d'être lue vide |
| Les jeux d'essai | `tests/Communs/LiensDuJeu.Procedures.cs` : un jeu écrit et relit ces tables sous leurs noms de RIG v2, dans `jeu.<table V3>V2` |

| Table de RIG v2 | Table V3 |
|---|---|
| `PROCEDURE_COLLECTIVE` | `pcol.ProcedureCollective` |
| `EVENEMENT_PROCEDURE`, `EVENEMENT_PROCEDURE_EN_ATTENTE` | `pcol.Evenement`, `pcol.EvenementEnAttente` |
| `PC_ETAT_HISTO`, `PC_ETAT_SUIVANT`, `PC_ETAT_DJ_EP` | `pcol.HistoriqueEtat`, `pcol.SuiteEtat`, `pcol.EffetEtat` |
| `CODE_EVE_PRO`, `TYPE_EVE_PRO`, `PC_ETAT` | `pcol.TypeEvenement`, `pcol.FamilleEvenement`, `pcol.EtatProcedure` |
| `CODE_SOLUTION`, `CODE_CLOTURE`, `TYPE_PC`, `REGIME_PC` | `pcol.Solution`, `pcol.MotifCloture`, `pcol.TypeProcedure`, `pcol.RegimeProcedure` |
| `CODE_ACTE_PROCE`, `LIEN_CODEACTEPROCE_ENTITEPC`, `LIEN_PRINCIPALE`, `CATEGORIE_TAE` | `pcol.TypeActeProcedure`, `pcol.RoleProcedure`, `pcol.LienProcedure`, `pcol.CategorieTae` |
| `ETAT_PC`, `MODALITE_INSOLVABILITE`, `PC_ETAT_MODALITE` | listes fermées : un CHECK, les libellés dans `ListeDeCodes.Fermees` |
| `PC_ETAT_SAISIE`, `PC_ETAT_ZONE` | archive : un écran de la V3 porte sa saisie dans son code |

## 2. Ce que RIG_DEV contient (lecture seule, 29/12/2026)

- 28 423 procédures : 24 546 d'un inscrit, 3 876 d'un non-inscrit, une sans dossier. Aucune des deux à la fois.
- 1 678 758 événements, chacun à une procédure, une prévention, une instance ou une mesure, jamais à deux.
- 9 536 événements en attente, 61 943 états passés, aucun orphelin.
- Aucun jour de jugement ni d'événement ne porte d'heure : ce sont des dates.
- `PRCLL_DATE_CREATION` est vide partout : la fiche d'une procédure n'a jamais eu de date de création à montrer.

## 3. Décisions

1. **Le débiteur est son dossier.** `IdDossier` vise `rcs.Dossier`, inscrit ou non : `PRCLL_ID_DSRCS` et `PRCLL_ID_NINSC` n'y sont plus qu'une
   colonne. `IdIdentite` est son nom au jour de l'ouverture, obligatoire ; sa personne est celle de cette identité, non recopiée.
2. **Un code qu'aucune liste n'a** entre inactif, son code pour seul nom (`regles.md` § 5). Un code vide est une absence de code.
3. **`Famille`** (`PC` ou `PR`), sur les solutions et les motifs de clôture : RIG v2 range dans une seule liste les codes d'une procédure et ceux
   d'une prévention, et les écrans ne montrent que les leurs.
4. **Le libellé exhaustif d'un type d'événement est gardé** (`LibelleExhaustif`) : 369 des 649 codes en ont un, que les éditions impriment.
5. **Le synonyme d'un code n'est pas repris.** RIG v2 l'acceptait à la saisie à la place du code ; pour 31 types d'événement il diffère du code.
   La V3 demande le code.
6. **Le compteur d'enregistrements et l'état de saisie** (`PRCLL_COMPTEUR_MAJ`, `PRCLL_ETAT_INFO`) ne sont plus tenus : aucun écran ne les lit.
7. **Un numéro de procédure n'est pas unique** : un numéro de RIG_DEV sert deux fois.
8. **`IdClient` reste facultatif** : une procédure sans compte ouvert existe, l'écran « Correction d'erreur » en fait la liste.
9. **La rubrique statistique d'un code** (`RubriqueCng`) est gardée sur les motifs de clôture et les types d'événement : aucun écran ne la lit, mais
   les requêtes de l'observatoire que le greffe a enregistrées (`CNG_REQUETES`) la nomment. À vérifier avant d'écarter une colonne « jamais lue ».
10. **Le texte d'un événement d'instance** se compose des dates de l'événement lui-même (`EvenementsProcedureV2.InsererAsync`).
11. **Un événement qu'une demande nomme** (`rcs.DemandeObjet`) se supprime par `DemandesRcs.SupprimerEvenementsAsync` : le lien d'abord, l'événement ensuite.

## 4. Ce qui le garde

- `EcransGeneresBaseCheck` essaie chaque texte et chaque critère de chaque écran qui cherche : une colonne renommée dans une liste mais pas dans son
  filtre se voit tout de suite. « Gestion des comptes PC » et « Récapitulatif PC par payeur » en étaient tombés.
- `TemoinsCheck` compare la procédure 2023RJ0021 (`Outils/Temoins/cles.json`), avant et après, avec quatorze autres.
- `EchangesCheck --interjct` : les procédures et leurs dépôts envoyés à l'interconnexion des juridictions sortent comme chez RIG v2 (60 cas tirés au sort de chaque
  extraction). `EstEnvoyeeExperian` et `EstEnvoyeeInfogreffe` reprennent PRCLL_TOP_EXPERIAN et PRCLL_TOP_CENTRA_INFOG : 1 = déjà envoyée.

## 5. Les personnes autour de la procédure (lot 30, 30/12/2026)

| Table de RIG v2 | Table V3 |
|---|---|
| `JURIDICTION_EXTERIEURE` | `ref.Juridiction` (`Base/migrations/REF-132_juridictions.sql`) |
| `FONCTION_PC`, `CODE_MISSION` | `pcol.FonctionOrgane`, `pcol.TypeMission` (`Base/migrations/PCOL-004_listes-organes.sql`) |
| `JUGE`, `PARQUETIER` | `pcol.Magistrat` (`Base/migrations/PCOL-005_organes.sql`) ; lus par `pcol.Juge` et `pcol.Parquetier` |
| `MANDATAIRE_PC` | `pcol.MandataireJudiciaire` ; lu par `pcol.MandataireNomme` |
| `ETRE_JUGE_COMM`, `GERER_PC` | `pcol.OrganeProcedure` ; lus par `pcol.JugeDesigne` et `pcol.MandataireDesigne` |
| `ETRE_JUGE_COMM_EN_ATTENTE` | `pcol.ChangementJuge` |
| `DEBITEUR_AUTRE`, `ETABLISSEMENT_PC`, `DEPOT_PC` | `pcol.DebiteurEtendu`, `pcol.EtablissementProcedure`, `pcol.DepotProcedure` (`Base/migrations/PCOL-006_debiteurs-etablissements-depots.sql`) |
| `DIRIGEANT_PC`, `ENTOURAGE_PC`, `INTERVENANT_PC` | `pcol.ActeurProcedure` (`Base/migrations/PCOL-007_acteurs.sql`), sa colonne `Qualite` dit laquelle ; lus par `pcol.DirigeantProcedure`, `pcol.EntourageProcedure`, `pcol.IntervenantProcedure` |
| `INTERVENANT_PC_REPER` | `rcs.Repertoire` (créée par `RCS-218` pour les créanciers), usage « Intervenant » (`Base/migrations/RCS-219_intervenants-habituels.sql`) ; lu par `rcs.IntervenantHabituel`. Les parties habituelles y auront leur usage (lot 21) |
| `RIG_MOTS_DIRECTEUR_*`, `ACTEUR_SUPP` | archive : plus rien ne les écrit |

Règles d'import : `Serveur/Import/ReglesOrganes.cs`. Décisions :

1. **Les mots directeurs ne sont pas repris.** C'est l'index de recherche de RIG v2 (les mots des noms et des numéros, refaits à chaque geste). La V3 cherche dans les
   données elles-mêmes : elle écrivait encore ces tables et personne ne les relisait. Les écritures sont retirées.
2. **`ACTEUR_SUPP` n'est pas repris.** RIG v2 y notait le nom d'un juge ou d'un mandataire supprimé. Le journal de la V3 garde la fiche entière.
3. **`TypeFonction` dit qui peut tenir une fonction** (juge ou mandataire, d'une procédure ou d'une prévention ; 0 : un intervenant) et `EstOrgane` si c'est un organe :
   les listes proposées à l'écran en viennent, aucun code n'est écrit dans le programme.
4. **Les formules de politesse et le vocatif d'une juridiction** sont vides partout dans RIG_DEV : non repris.
5. **Un juge, un parquetier et un mandataire ont chacun leur identité** (`rcs.Identite`), écrite par `PersonnesRcs` seul ; les vues rendent le nom à côté du rôle. Rien
   dans RIG v2 ne dit que deux fiches sont la même personne : aucune n'est réunie sur son nom. Un mandataire rejoint une société connue s'il a le même SIREN valide ET
   le même nom (28 mandataires sur 852 ont un SIREN).
6. **Un numéro de RIG v2 ne sert qu'à une table.** Le juge et le juge nommé gardent le leur ; le parquetier et le mandataire nommé, dont les numéros sont aussi ceux de
   l'autre table (50 571 sur 51 125), en reçoivent un neuf, l'ancien reste dans `IdV2`. `pcol.Parquetier.Numero` rend l'ancien, que `v2.COMPOSITION` vise encore.
7. **Une procédure ou une prévention, jamais les deux ; un juge ou un mandataire, jamais les deux** : deux contraintes de `pcol.OrganeProcedure`.
8. **La marque « à diffuser à Experian » de la fiche n'existe plus** : l'envoi aux juridictions compare lui-même chaque fiche à son dernier envoi (`edi.EnvoiListe`).
9. **Non repris de la fiche du mandataire** : les cases de ce qu'il peut tenir (`MDJ_LIQ`, `COP`, `ADJ`, `CEP`, `MAH_CON`), qu'aucun écran de la V3 ne lit ; sa fonction se
   lit là où il est nommé.
10. **Un acte garde le nom et l'adresse de sa date.** Chaque dirigeant, proche, intervenant ou débiteur étendu a sa propre identité (`rcs.Identite`) et son adresse, telles
    que saisies à l'ouverture. Il ne rejoint une personne connue que sur un SIREN valide et le même nom. Une procédure créée dans la V3 vise, elle, l'identité du
    dirigeant du registre : c'est la même personne, prise au même instant.
11. **`DRGPC_ID_ADRESSE_BASE` n'est pas repris** : l'adresse d'origine du dirigeant, jamais lue ; 1 080 des 7 145 remplies diffèrent de l'adresse de l'acte, la seule affichée.
12. **Le dirigeant garde son numéro de RIG v2** ; l'entourage et l'intervenant, dont les numéros recouvrent les siens, en reçoivent un neuf (`TableV2`, `IdV2` gardent l'ancien).
13. **Un établissement de procédure est figé** : tel que déclaré à l'ouverture, jamais réuni avec `rcs.Etablissement`.
14. **Un dirigeant personne morale recopié du registre reçoit la civilité « PM »** : le registre ne l'écrit pas, et sans elle les listes et les textes de la procédure
    l'écartent. C'est une identité de plus de la même société (`PersonnesRcs.AvecCiviliteAsync`), jamais son nom courant.
15. **Un seul répertoire** : `rcs.Repertoire` est née le même jour pour les créanciers habituels (`RCS-218`). Les intervenants y ajoutent leurs colonnes (`RCS-219`), sans
    seconde table. Une entrée porte toujours un abrégé.
16. **Une ligne posée à la main dans la base de développement n'est pas reprise** : l'import part de RIG v2, qui ne l'a jamais reçue (même règle qu'aux créanciers, `registre.md`).
    Du 03 au 04/12/2026 : 3 mandataires nommés, 23 dépôts, 1 établissement et 1 changement de juge. `v2` les garde.

**Captures** (procédure 2023RJ0021, `P-25511`, code d'avant puis code du lot, même base, 30/12/2026) : l'arbre des 598 pièces a 0 pixel différent ; la fiche dépliée (juges-commissaires,
administrateurs, liquidateurs, chargés d'inventaire) porte les mêmes textes, au plus 2 niveaux de teinte sur 255 d'écart dans l'ombre du bandeau. Le liquidateur ajouté à la main
dans la V3 le 03/12 manquait d'abord (décision 16) : il a été reposé avant la capture.

**Contrôles du lot 30** (30/12/2026, code réuni avec main) :

| Contrôle | Résultat |
|---|---|
| ImportCheck, EcransMainBaseCheck, ParcoursCompletCheck (226 sur 226), ModeleV3Check, ReecritureCheck, EchangesCheck (avant la dernière réunion de main) | verts |
| LecturesV2Check | 0 lecture des tables du lot ; plafond du domaine 567 → 398. Deux rouges de main : l'état d'endettement (`FluxEtatEndettement.cs`) lit six tables non inscrites |
| TemoinsCheck | 2 214 réponses, une seule non inscrite : `GET /recherche/visibilite` (503 → 200), le moteur de recherche du poste était éteint à l'enregistrement |
| EditionsCheck, sections des modèles et des éditions à la demande | 5 rouges sur 1 107, les mêmes sur main : `LOT2_ENVOI_FORMA_RCS`, `LOT2_CDCA_CERTIF_DEP`, `3801_DEPOT_INS` (deux), le compte des lignes « couvert » d'`editions.md`. Les autres sections sont vertes (passage entier de 2 660 contrôles) |

## 6. Les préventions, les créances, les mesures et les chiffres (lot 22, 31/12/2026)

Le domaine « procédures collectives et audiences » ne lit plus rien en `v2` : `LecturesV2Check` 101 → 0, plafond 0.

| Tables | D'où | Migration |
|---|---|---|
| les listes de codes (`EtatCreance`, `TypeMesure`, `TypeOperationMesure`, `TypeEtapeCalendrier`…) | dix listes de RIG v2, forme unique | `PCOL-014` |
| `pcol.Prevention`, le calendrier, les magistrats d'une instance, le dossier judiciaire, les occultations | `PREVENTION`, `ETAPE_CALENDRIER`, `INSTANCE_JUGE`, `DOSSIER_JUDICIAIRE`… | `PCOL-015` |
| `pcol.Creance`, `pcol.CreanceRecue`, `pcol.ChiffresProcedure`, `pcol.AutreChiffre`, `pcol.ElementActif` | `CREANCE_PC` + `CREANCIER_PC`, `CREANCE_TRANSITOIRE`, `CHIFFRES_PC`, `AUTRE_CHIFFRE`, `ELEMENT_ACTIF` | `PCOL-016` |
| `pcol.Mesure`, `pcol.OperationMesure`, `pcol.Expert`, `pcol.ParticipantMesure` | `MESURE`, `COMPTE_MESURE`, `EXPERT`, `PARTICIPANT` | `PCOL-017` |
| `fac.Banque`, `fac.DemandeTresor`, `fac.LigneDemandeTresor` | `BANQUE_EXPERTISE`, `TPG_DEMANDE`, `TPG_ORDONNANCE` | `FAC-001` |
| `edi.CourrierJudiciaire` | `COURRIER_JUDICIAIRE` | `EDI-220` |

1. **Une créance et son créancier sont une seule ligne** : 155 107 créances, un créancier chacune, jamais partagé. Le créancier a sa propre identité, à la date de la
   déclaration ; il ne rejoint une société connue que sur un SIREN valide et le même nom. Les 16 créanciers sans créance ne sont pas repris.
2. **Une ligne du fichier d'un mandataire reste telle qu'il l'envoie** (`pcol.CreanceRecue`) : ses noms ne sont pas ceux d'une personne connue. 13 lignes visent une audience
   supprimée : le lien est vide.
3. **Les montants sont en `decimal(19,4)`**, et l'import compare leur somme, colonne par colonne.
4. **La prévention est confidentielle ; ses droits n'ont pas changé.** `DroitsDesGestes.cs` et les politiques des routes ne sont pas modifiés. La lire demande un agent admis dans le
   greffe ; la modifier demande `MPC`, `MODPR` ou `MPR`. `SocleDroitsGestesCheck` (CA07) le prouve : un compte étranger au greffe reçoit 403, sans nom ni numéro ; un agent
   sans la fonction est refusé et rien n'est écrit ; l'agent admis lit la fiche et la liste.
5. **Des colonnes vides de RIG_DEV et sans lecteur n'ont pas de place** (la catégorie TAE d'une prévention, les prix et les cessions d'un actif…). Un greffe où elles sont
   remplies arrête l'import, qui nomme la colonne.
6. **Une prévention n'a pas de seconde clôture** : la suite de sa fiche se lit sans elle.
7. **`TPG_ECRITURE`, `TPG_EDITION` et `TPG_PAIEMENT` attendent la facturation (lot 7)** : ils visent ses tables, et aucun écran ne les lit. `TYPE_OPERATION_MESURE` est vide, non reprise.
