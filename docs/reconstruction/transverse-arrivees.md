<!-- fix-ok: notice écrite en plusieurs temps (preuves ajoutées après la suite complète des bancs et la vérification à l'écran) -->
# Le courrier arrivé : enregistrer un pli et créer ses demandes (TRA-004), rechercher une arrivée et éditer le registre (TRA-005)

Lot 6 du plan-78e3a1ea (« Reconstruction de RIG — phase 3 », fil chef conv-892), 20/12/2026. Stories TRA-004 et TRA-005 de
`R\carnet\socle-transverse.json`.

> **Le carnet n'est pas sur ce poste** (décision du chef du plan). Les critères cités par les bancs (`TRA-004 CA01` à `CA08`,
> `TRA-005 CA01` à `CA06`) sont numérotés d'après le comportement de RIG v2 décrit ici : **à recaler sur les CAxx du carnet**. La mesure
> `avancement_carnet.py --fichier socle-transverse.json --reste` reste à jouer sur un poste qui a le carnet.

## Ce que l'agent fait

Écran « Arrivée du courrier » (`web\src\ecrans\EcranArrivee.tsx`) :

- **Enregistrer un pli** : le mode (Courrier par défaut), la date (vide : aujourd'hui) et les demandes du pli (1 à 99) : type de
  demande, nom, n° de dossier (gestion), « Numérisation » et son utilisateur désigné, « Attestation de dépôt ». « Ajouter une demande »,
  « Retirer ». La case « Numérisation » est grisée pour un type qui ne l'ouvre pas. Fait : la liste se relit sur le numéro du pli et les
  éditions mises dans la file s'affichent. Refusé : le motif de RIG v2, la saisie reste ouverte.
- **Éditer le registre** : le registre des arrivées que les filtres de la liste trouvent (mêmes filtres, même ordre, même « nombre
  maxi. »), en PDF, ouvert par « Visualiser ».
- **Ouvrir la demande d'une arrivée** (lot 48) : le clic sur la ligne, son action « Ouvrir la demande », ou Entrée sur la seule arrivée
  restante ouvrent l'écran « Demandes » sur SA demande, sa ligne dépliée sur sa fiche (« Modifier la demande », TRA-001). Sans serveur,
  le dossier de la démonstration, comme avant. Une arrivée sans demande reste sans action.

## Pour les autres lots

| Besoin | Point d'entrée |
| --- | --- |
| Enregistrer un pli et ses demandes | `POST /socle/greffes/{greffe}/arrivees/plis` (`RoutesArrivees.Plis`, corps `PliArrivee`) ; serveur `Serveur\Socle\Arrivees\PlisArrivee.JouerAsync(geste, pli, ct)` |
| Créer une arrivée (mode, date, numéro ARRD du jour) dans votre geste | `PlisArrivee.ModeAsync`, `PlisArrivee.Instant`, `PlisArrivee.CreerArriveeAsync` (aussi employés par l'ancien geste « Enregistrer une arrivée », `EcritureArrivee.cs`) |
| Ce que la saisie propose | `GET /socle/greffes/{greffe}/arrivees/choix` (`ChoixPli` : types saisis à l'arrivée, agents à désigner) |
| Le registre des arrivées | `POST /socle/greffes/{greffe}/arrivees/registre` (corps `RechercheArrivees`) : une édition produite par `MoteurEditions.ProduireUneAsync`, à ouvrir par `RoutesEcransGeneres.DocumentEdition` |

Toutes les routes : agent admis, fonction RIG v2 **`ARRIVEE`** (« Saisie des arrivées », type DLL ; 403 « Vous n'êtes pas autorisé à
exécuter le processus 'ARRIVEE'. »), geste au journal dans sa transaction, refus = 422 avec le motif de RIG v2, rien d'écrit.

## Ce que le pli écrit (RIG v2 → V3)

Mesuré sur RIG_DEV (pli A2616200061 du 11/06/2026, demandes D2616200073 et D2616200074, lus en lecture seule le 20/12/2026) :

1. **La demande du processus ARRIVEE** (`Processus(createDemande)`, catégorie ARRIVEE : `PROC_ARRIVEE.cs:68-71`) — par
   `DemandesDuGreffe.CreerAsync` (lot 2), validée « V », avec **sa propre arrivée et sa propre affaire**, sa ligne 1 du rapport close à
   V. Son arrivée prend le mode et la date du pli (`OPE_ARRIVEE.cs:58-75`) ; `DMND_ID_AUTRE` = l'affaire du pli ; son nom vient de ses
   demandes (`_GetNomDemande`, `PROC_ARRIVEE.cs:142-166` : une seule → son nom ; plusieurs → numéro de gestion, sinon nom tronqué à 10 et
   « ... », séparés par « / »).
2. **Le pli** (`OPE_ARRIVEE.cs:54-57`, `Arrivee.CreateArrivee`) : numéro de la série **ARRD du jour de la saisie** (NUM-016, `Arrivee.cs:34`),
   mode, date (une autre date que le jour : à minuit ; le jour : l'instant), case « A », et son affaire.
3. **Chaque demande saisie** (`OPE_DEMANDE.cs:120-158`, `Demande.CreateDemandeSeule`) : numéro DMD, l'arrivée et l'affaire du pli, fille
   de la demande d'arrivée, `ARRIVEE_SAISIE`, `EDITION`, `ETAT_PROSS` à 1 ; le type donne catégorie (numéro RIG v2 par
   `rec.Correspondance`), code processus, libellés, état (niveau 4 : « Q », sinon « A ») ; le dossier donne `DMND_ID_DSRCS`, le numéro
   indicatif, l'adresse et le nom par défaut ; sa ligne 1 du rapport **reste ouverte** (`CreateLigneRappGene(false)`).
4. **Numérisation** (FDDA 16402) : l'utilisateur désigné devient l'agent de la demande ; une ligne `DEMAT_DAS` (type DAS) ou
   `DEMAT_LIASSE_CFE` d'origine ARRIVEE, en attente d'archivage, et `DMND_TEXTE_PARAMETRE` « TypeDemat=…;IdDemat=… ».
5. **Éditions** (`PROC_ARRIVEE.DoGenererLesDemandesEditions`, `:77-130`) : l'attestation provisoire de dépôt (`LOT2_ATTES_PROV`) et le
   bordereau de numérisation (`LOT2_ARRIVEE_1_IMP`, `ARRIVEE_NB_EX_BDXNUM` exemplaires), sur la demande d'arrivée, destinataire = la demande
   saisie. Mises dans la file, comme RIG v2 (pas produites : le bordereau est un état Crystal).

Un pli porte donc **deux arrivées** (le pli et celle de sa demande d'arrivée), comme dans RIG v2 (A2616200061 et A2616200060) : la liste
de l'écran et le registre montrent les deux.

## Le registre des arrivées (TRA-005)

RIG v2 n'a pas d'état « registre des arrivées » : seul le titre de la fenêtre de saisie porte ce nom (`FORM_ARRIVEE.Designer.cs:55`), et
aucune maquette ARRIVEE n'existe hors le bordereau de numérisation. La V3 en fabrique un **par le moteur commun des documents du lot 1** :

- une édition « Registre des arrivées » (`v2.DEMANDE_EDITION`, document interne, sans demande), son flux de données dans la GED (une
  étape « Registre », puis une étape « Arrivee » par ligne de la liste), produite par `MoteurEditions.ProduireUneAsync` dans le geste :
  PDF dans `GED_RIG`, édition émise (E) ;
- sa **maquette Word** `RIGV3_REGISTRE_ARRIVEES` (`Serveur\Socle\Arrivees\MaquetteRegistre.cs`, paysage A4 : titre, greffe, période,
  filtres, nombre, date d'édition et agent, puis N° arrivée, date et heure, mode, N° demande, type de demande, nom, numérisation ; pied
  « page X / Y ») est **déposée dans la base du greffe** (`v2.MAQUETTE` + `v2.GED_RIG`) à la première production. Un greffe qui la remplace
  par la sienne (même code) garde la sienne.
- la colonne « Nom » imprime **le nom de la demande** : la saisie de RIG v2 n'écrit jamais l'expéditeur (`ARRV_NOM` vide sur les 37 096 plis
  PTT de RIG_DEV depuis 2025) ; la lecture des arrivées rapporte donc aussi `DMND_NOM` (`ArriveeLue.NomDemande`).

## Défauts corrigés en chemin

**Recherche (TRA-005).** 

`LectureArrivees.cs` cherchait l'attestation provisoire sur la **demande saisie** (`DMNED_VALEUR_ID_SOURCE` = son id). RIG v2 la pose sur
la **demande d'arrivée** (`DMNED_ID_DMND` et `DMNED_VALEUR_ID_SOURCE` = la mère, `DMNED_REFERENCE_DESTINATAIRE` = la demande saisie ;
RIG_DEV, éditions des demandes 7029154 et 7029139) : aucun pli de RIG v2 ne montrait donc son attestation. La lecture accepte maintenant
aussi ce cas. Contre-épreuve : ce second cas retiré, `TRA-005 CA02` rougit (code 1). Les colonnes lues en plus (`DMNED_ID_DMND`,
`DMNED_REFERENCE_DESTINATAIRE`, `DMND_NOM`) sont présentes dans toute base de greffe ; la lecture ne les demande que si la table les porte,
car les jeux partiels d'`EcransMainBaseCheck` et de la sonde PROC_ARRIVEE ne les ont pas (mesuré : `EcransMainBaseCheck` plantait
« Invalid column name 'DMNED_ID_DMND' », vert après).

**Maquette du registre, trouvé à l'écran.** Sur une copie des bases de dev, « Éditer le registre » rendait 500 : la `v2.MAQUETTE` réelle de
RIG_DEV a quatre `bit` obligatoires sans défaut (`MQTT_ENTETE_FORMAT_PLIEUSE`, `MQTT_USE_DOCX`, `MQTT_IS_ENVOI_MAIL_FORMAT_ORIGINE`,
`MQTT_AFFICHER_VDOSSIER`) que le schéma du dépôt V2 n'a pas. Reproduit dans le banc (jeu aligné sur les colonnes réelles : rouge, même
exception), corrigé (valeurs des maquettes Word publiées de RIG_DEV : type RIG, `USE_DOCX` 1, les trois autres à 0), banc vert.

## Critères (à recaler sur le carnet)

| Critère | Ce qui est vérifié | Banc |
| --- | --- | --- |
| TRA-004 CA01 | numéro ARRD du jour, mode (PTT par défaut, « acc » → ACC), date à minuit un autre jour, case « A », deux numéros ARRD par pli | TransverseArriveesCheck |
| TRA-004 CA02 | demande ARRIVEE validée, sa propre arrivée au mode et à la date du pli, sa propre affaire, AUTRE = l'affaire du pli, nom (une et plusieurs demandes), rapport clos à V, retrouvée par l'écran Demandes | TransverseArriveesCheck |
| TRA-004 CA03 | chaque demande saisie : arrivée et affaire du pli (partagée), mère, type → catégorie, processus, libellé, état Q/A, dossier, adresse, nom par défaut, agent, rapport ouvert | TransverseArriveesCheck (contre-épreuve) |
| TRA-004 CA04 | refus au mot près, rien d'écrit, aucun numéro consommé : mode, 0 ou 100 demandes, type vide / hors liste / sans abrégé, nom, dossier inconnu, dossier inadapté, numérisation fermée, utilisateur désigné inactif ; jumeau accepté | TransverseArriveesCheck |
| TRA-004 CA05 | numérisation : utilisateur désigné, liasse CFE ou DAS en attente d'archivage, texte paramètre ; jumeau sans numérisation | TransverseArriveesCheck |
| TRA-004 CA06 | attestation et bordereaux sur la demande d'arrivée, exemplaires du réglage ; sans paramètre d'édition, rien et le message le dit | TransverseArriveesCheck |
| TRA-004 CA07 | fonction ARRIVEE exigée (403, rien d'écrit) et jumeau ; le geste au journal (pli, demande d'arrivée, demandes) | TransverseArriveesCheck |
| TRA-004 CA08 | l'écran : la saisie va au pont telle quelle, liste relue, éditions affichées ; numérisation grisée ; refus affiché, saisie ouverte ; pont contre le serveur (pli créé, relu) et sans serveur | EcranArrivee.test.tsx (contre-épreuve), TransverseArriveesCheck |
| TRA-005 CA01 | recherche : tout, n° de demande → son pli, période, mode, plafond (total intact), ordre | TransverseArriveesCheck |
| TRA-005 CA02 | « Reste à numériser », « Paiement joint », première demande saisie, utilisateur désigné, attestation | TransverseArriveesCheck (contre-épreuve) |
| TRA-005 CA03 | registre produit par le moteur commun, maquette déposée une fois, journal ; PDF relu (titre, greffe, période, chaque arrivée dans l'ordre, demandes et noms, aucun champ non fusionné) | TransverseArriveesCheck (contre-épreuve) |
| TRA-005 CA04 | aucun registre vide (rien d'écrit), 403 sans la fonction, jumeaux | TransverseArriveesCheck |
| TRA-005 CA05 | l'écran : filtres de la liste au pont, « Visualiser » ouvre le PDF ; bouton grisé sans arrivée, refus affiché | EcranArrivee.test.tsx |
| TRA-005 CA06 | une arrivée ouvre SA demande (lot 48) : le clic et « Ouvrir la demande » remontent son n° (« ouvrirDemande »), jamais l'ouverture d'un dossier ; avec le serveur, l'écran Demandes sur elle, sa fiche lue par la route du lot 2 ; rouvert par le menu, la liste entière ; sans serveur, le dossier de la démonstration ; sans demande, rien. La palette, sur un n° de demande, l'ouvre au même endroit | EcranArrivee.test.tsx, Aiguillage.test.tsx, EcranDemandes.test.tsx, TransverseArriveesCheck, PaletteCheck (contre-épreuves) |

## Écarts nommés (code comme RIG v2, à valider)

| Écart | Pourquoi |
| --- | --- |
| La facturation (`ETP_FACTU_ARRIVEE`, EXPRIMER du client) n'est pas saisie avec le pli | hors de TRA-004 ; le client se règle dans le traitement de la demande |
| L'action RCS des types RCS (`_CreateActionRcs`) n'est pas créée | le socle n'a pas encore d'écrivain d'ACTION_RCS commun |
| Le dossier se donne par son numéro de gestion | RIG v2 cherche aussi par SIREN ou par liasse EDI (FDDA 17330) |
| Le réglage `ArriveeNumerisationAllowed` du greffe (`RigGreffe.ParamTest`) n'est pas lu | il n'a pas d'équivalent dans la base V3 ; la case suit les types de RIG v2 |
| « Valider et relancer » (validation en masse) n'est pas repris | après un pli enregistré, la saisie se ferme et la liste montre le pli ; l'agent rouvre « Enregistrer un pli » pour le suivant |
| L'ancien geste « Enregistrer une arrivée » (arrivée seule, `RoutesArrivee.Enregistrer`) reste | il sert encore aux bancs EcransMainBaseCheck (lot 7) et à la sonde PROC_ARRIVEE du parcours complet ; l'écran ne l'emploie plus. Le retirer = changer ces deux bancs (lot 18) |
| L'heure du pli et du registre est l'heure du greffe (`HorlogeGreffe.MaintenantAsync` : `TimeProvider` du serveur lu au fuseau de sa fiche du catalogue ; SED-015 CA05, lot 35), plus celle du serveur | un greffe sans fuseau au catalogue est refusé (409, `HorlogeGreffe.SansHeure`) ; preuve : `TransverseArriveesCheck` « SED-015 CA05 » (Mayotte, horloge à 21:30 UTC : pli, demande d'arrivée et demande datés du lendemain 00:30 ; rouge si la route relit `DateTime.Now`) |
| Les deux arrivées d'un pli sont listées | comme RIG v2 les écrit ; masquer celle de la demande d'arrivée est une décision métier à prendre |

## Greffe en coexistence avec RIG v2

`ARRIVEE`, `AFFAIRE` et `DEMANDE` sont des tables recopiées (`Serveur\Recopie\Regles.cs`) : le pli et ses demandes atteignent RIG v2.
Les lignes de dématérialisation, les éditions (attestation, bordereau, registre), les lignes du rapport général, la maquette du registre et
les documents de `GED_RIG` ne sont que **lus** par la V3 (`ReglesLuesParLaV3.cs`) : ils restent dans la base V3.

## Preuves (20/12/2026)

- `.\tests.ps1 TransverseArrivees` : **code 0**, 54 contrôles (`tests\TransverseArriveesCheck`, base jetable, vrai serveur en mémoire, pont
  de l'écran), dont un PDF du registre relu par PdfPig.
- `npx vitest run src/ecrans/EcranArrivee.test.tsx` : **15 tests verts** (4 nouveaux : TRA-004 CA08, TRA-005 CA05 et leurs jumeaux).
- Contre-épreuves (fichiers restaurés à l'identique, `cmp`) : demande saisie non rattachée au pli + champ de maquette renommé + attestation sur
  la seule demande saisie → **code 1, 7 échecs** ; l'attestation seule → **code 1, 1 échec** (TRA-005 CA02) ; la case « Numérisation » non
  grisée → **vitest 1 échec** (TRA-004 CA08 jumeau).
- `.\compiler.ps1` : **code 0** (application, serveur, TypeScript).
- **À l'écran**, application et serveur de la copie du lot sur le bureau caché, branchés sur une **copie jetable** des deux bases de dev
  (sauvegarde `COPY_ONLY`, restauration, catalogue pointé dessus, supprimées ensuite), agent `arthur.lepley` (fonction ARRIVEE) :
  « Enregistrer un pli », mode Poste, « Dépôt des comptes annuels » sur le dossier 2026B00914, attestation cochée → « Pli n°A2635400002
  enregistré (Poste, 20/12/2026) : demande D2635400002 créée, demande d'arrivée D2635400001. 1 édition mise dans la file. » ; en base : la
  demande D2635400002 (DCA, Q, catégorie 892 comme dans RIG_DEV) à l'arrivée du pli, fille de D2635400001 (ARRIVEE, V, catégorie 829), trois
  gestes au journal. « Éditer le registre » → « Registre des arrivées produit : 50 arrivées (sur 9236 : nombre maxi. atteint), 3 pages. »,
  « Visualiser » montre le PDF (titre, greffe de Grenoble, le pli en tête avec sa demande, son type et son nom).
- `.\tests.ps1` complet sur la copie du lot (partie d'`origin/main` 62ea5d25, comme Autowin l'a créée) : 19 bancs rouges. Rejoués :
  `EcransMainBaseCheck` (cassé par la lecture, corrigé, vert), `AnalyseDcaJarvitelCheck` et `BaseJetableCheck` (verts à la relance : état
  passager de la base de dev partagée et des bases jetables d'autres travaux). Les **16 autres sont rouges à l'identique** (mêmes nombres
  d'échecs, même liste pour `ParcoursCompletCheck`) sur une copie propre du même commit : `ActualitesCheck` 1, `CharteCheck` 1,
  `CouvertureV2Check` 3, `EchangesCheck` (arrêt), `EditionsCheck` 338, `NumerotationSeriesCheck` 3, `ParcoursCompletCheck` 27,
  `RecopieDroitsCheck` (arrêt), `RecopieFichesCheck` 1, `SocleAiguillageCheck` 1, `SocleCourrielsCheck` 1, `SocleIdentiteCheck` 2,
  `SoclePassageCheck` (arrêt), `SoclePreferencesCheck` 2, `SocleSupervisionCheck` 1, `ValiditeCheck` 2. Plusieurs sont corrigés dans `main`
  par le lot 19, que cette copie n'a pas (le lot 22 réunit `main` et `origin/main`).

## Captures sur les données de dev au modèle neuf (lot 31, 22/12/2026)

Le pli est le premier geste du parcours rejoué par le lot 31 (`phase-3-bilan.md` § 2.3). `.\verifier-copie.ps1 -Compte adminjouguet`
(copie du lot 31, `main` f7d285ab), base de dev **après l'import du modèle neuf**, bureau caché, `RIGV3_ETAT` copié ; images relues :

- [lot31-parcours-01-pli-saisi](captures/lot31-parcours-01-pli-saisi.png) : « Enregistrer un pli », mode Poste, « Dépôt des comptes
  annuels », dossier 2026B00914. Photo d'une saisie identique refaite après coup puis « Annuler » (rien d'écrit) : la première image de la
  saisie n'avait pas été rendue à temps ; le pli déjà enregistré se voit dans la liste.
- [lot31-parcours-02-pli-enregistre](captures/lot31-parcours-02-pli-enregistre.png) : « Pli n°A2635600002 enregistré (Poste,
  22/12/2026) : demande D2635600002 créée, demande d'arrivée D2635600001. », la liste relue sur ce pli.
- [lot06-1-registre-produit](captures/lot06-1-registre-produit.png) : « Éditer le registre » → « Registre des arrivées produit : 50
  arrivées (sur 8753 : nombre maxi. atteint), 3 pages. », document interne, file immédiate, émise.
- [lot06-2-registre-pdf](captures/lot06-2-registre-pdf.png) : « Visualiser » : « Registre des arrivées — Greffe du Tribunal de Commerce de
  Grenoble », « édité le 22/12/2026 04:43 par philippe adminjouguet », A2635600002 en tête (Poste, DCA dépôt des comptes annuels, LOT56D
  GRILLE CONSEIL), puis les plis des lots 18 et 24.

Base relue en lecture seule : D2635600001 (ARRIVEE) et D2635600002 (DCA, dossier 215737) ; journal des gestes 31485 à 31490 (arrivée,
deux demandes, maquette et édition du registre).

## Une arrivée ouvre sa demande (lot 48, 22/12/2026)

Le juge du plan l'a relevé au premier pas du parcours (lot 47, `phase-3-bilan.md` § 4.0) : serveur branché, le clic sur une arrivée
affichait « Dossier introuvable — Aucun dossier RCS… ne porte le numéro D2635600005 ». Cause : `ouvrir` passait le n° de la DEMANDE à
`ouvrirDossier` (geste « ouvrirNumero »), qui cherche un dossier, une procédure collective, une instance ou une inscription
(`Pont\DossierDuGreffe.cs`, `VientDuGreffe`), jamais une demande.

- **L'écran** (`web\src\ecrans\EcranArrivee.tsx`) remonte le n° de la demande par `ouvrirDemande` ; l'aiguillage
  (`web\src\plan\Aiguillage.tsx`) en fait le geste « ouvrirDemande ».
- **La page** (`Pont\PlanTravailVue.cs`, `OuvrirDemande`) : avec le serveur, elle ouvre l'écran « Demandes » sur cette demande (son
  ouverture, comme un écran généré ouvert sur une fiche) ; sans serveur, `OuvrirParNumero` comme avant (une demande du jeu porte le
  numéro de son dossier). Rouvert par le menu, la palette ou une affaire, l'écran redevient la liste entière (`OuvrirProc`).
- **L'écran Demandes** (`web\src\ecrans\EcranDemandes.tsx`) : ouvert sur une demande, son critère « Demande » la cherche, et sa ligne se
  déplie une fois sur sa fiche (`PanneauModifier`, lue par `EcranDemandes.Fiche` → `RoutesSocleDemandes.Fiche`, TRA-001). Aucun écran ni
  moteur neuf.
- **La palette** (`Pont\PlanTravailPalette.cs`, `Metier\RecherchePalette.cs`) : avec le serveur, un n° de demande tapé en entier
  (« D » et dix chiffres, série DMD, NUM-016) est cherché par la même route ; trouvé, c'est une ligne « dem » (« Ouvrir la demande »,
  Entrée), sans « M'attribuer » (aucune route n'attribue une demande) ; inconnu (404), « Aucun resultat » ; en panne, rien, et le
  retaper relance la recherche. Sans serveur, rien ne part : la démonstration ne revient pas (décision du lot 46).

Preuves : `TransverseArriveesCheck` vert (4 contrôles TRA-005 CA06 sur le vrai serveur en mémoire : la ligne lue par le pont de l'écran,
le geste, l'écran Demandes sur la demande sans dossier, sa fiche par la route du lot 2, le menu, le jumeau sans serveur) ; contre-épreuve
`OuvrirDemande` rendu à `OuvrirParNumero` : code 1, « dossier « D2635600002 » Dossier non lu ». `PaletteCheck` vert (8 contrôles) ;
même contre-épreuve : code 1, 5 échecs. Vitest `EcranArrivee.test.tsx` (le clic, monté par l'aiguillage réel) : contre-épreuve avec
l'ancien `ouvrir` et l'ancien aiguillage, « expected [ [ 'ouvrirNumero', 'D2635600005' ] ] to deeply equal [ [ 'ouvrirDemande', … ] ] ».
`SaisieCheck` figeait l'ancien câblage dans le texte du code (`ouvrirDossier(a.numDemande)`) : mis au nouveau.

À l'écran (`.\verifier-copie.ps1 -Compte adminjouguet`, copie du lot 48 sur `main` 671b1409, port 5101, bureau caché, `RIGV3_ETAT`
copié, 21:38-21:43, rien d'écrit) :
[la liste, A2635600005 → D2635600005](captures/lot48-01-arrivee-a-cliquer.png) ;
[le clic : l'écran Demandes sur D2635600005, sa fiche dépliée](captures/lot48-02-demande-ouverte.png) ;
[la palette sur D2635600005](captures/lot48-03-palette-numero-demande.png) ;
[Entrée : la même demande, au même endroit](captures/lot48-04-palette-entree-ouvre-la-demande.png) ;
[un n° inconnu : « Aucun resultat »](captures/lot48-05-palette-demande-inconnue.png).

## Ce qui ne se fait pas depuis ce poste

- La mesure `avancement_carnet.py` (carnet absent) : chaque critère numéroté ici est cité par un banc (TRA-004 CA01 à CA08, TRA-005 CA01
  à CA06).
