# Les opérations du terrain : état des lieux et V1 du menu et des vues par opération

Relevé du 02/12/2026 (conv-2292). Raphaël Vilain a observé les agents de greffe à leur poste et noté
les codes PROCESSUS qu'ils utilisent vraiment (`brouillons-taches-par-PROC.md`). Constat : ils
travaillent par **opération** (« je fais des DCA »), pas par geste (« Ouvrir », « Modifier ») ; ils
veulent **une opération = un menu**, et une vue « DCA » où tout ce qu'il faut est rangé.

La V1 :
- **Le menu** n'a plus que les opérations, sous « Mes opérations » : `Pont/MenuAccueil.cs`. Le catalogue par gestes (« Ouvrir », « Trouver », « Modifier »…) et ses
  écrans réunis par geste (« Corriger une affaire judiciaire », « Relances et injonctions »…) sont retirés
  le même jour : « on n'utilisera pas cette approche ». Les 120 écrans qu'aucune opération ne range
  (facturation, réglages, documents…) ne sont plus au menu ; la recherche (Ctrl K) les ouvre encore
  (`MenuAccueil.HorsOperations`), en attendant que le greffe dise s'il s'en sert.
- **Le menu se déplie en accordéon** (03/12/2026, conv-2312) : un clic sur une opération montre ses écrans,
  dans l'ordre du tableau ci-dessous, limités au métier de l'agent (l'endettement ne voit dans « DCA » que
  les relances et les injonctions, et ne voit pas « Audiences ») ; un clic sur un écran l'ouvre.
- **Chaque écran est un onglet à part entière** de la barre du haut, d'où qu'on l'ouvre (menu, palette,
  favori, onglet retenu, barre d'actions d'une affaire). La vue « DCA » qui réunissait ses écrans en
  sous-onglets (02/12/2026) est retirée à la demande de l'utilisateur.
- Vérifié par `tests/EcransGeneresCheck` (section des opérations et parcours de session), `PlanTravailCheck`,
  `PaletteCheck`, `OngletsCheck`, les tests React du menu (`web/src/composants/Accueil.test.tsx`) et à l'écran.

Libellés RIG v2 : table `PROCESSUS_ET_FONCTIONALITE` de RIG_DEV (SQL-DEV\DEV), colonne
`PROCF_CODE_PROC` (le code y est **sans** le préfixe `PROC_`).

Lecture de la colonne « Écran V3 » :
- **lit + écrit** : écran générique (`Pont/EcransGeneres`) branché sur la base par un lecteur ET un
  écrivain (`Serveur/Socle/EcransGeneres`) ;
- **lit** : lecteur seul (consultation) ;
- **fait main** : écran React dédié (`web/src/ecrans`) ;
- **aucun** : rien dans la V3.

## Les 10 opérations de la V1

| Opération | Codes du terrain | Écrans rangés (code V3) |
|---|---|---|
| Formalités | B1_T, B2, D1, MB1, MB2B1, REPRIPM | Demandes reçues (PROC_DEMANDE, fait main), Commandes web (PROC_COMMANDES_WEB, fait main, écran propre à NéoRIG), Ouvrir un dossier (OUVERTURE_DOSSIER, fait main), Dossier RCS (lit), Mentions en marge, Diligences RCS, Édition interne d'un Kbis (lit + écrit), Reprise d'une personne morale (REPRIPM, lit + écrit, ajoutée le 08/12/2026 et rangée au menu « Dossiers RCS » du lot 32, « Formalités » étant plein ; pas de facture, comme RIG v2 ; alerte 223 au compte réel, une reprise validée n'y compte plus ; historique RBE non chargé, le flux RBE_HISTO n'existe pas dans la V3 : une demande qui porte des bénéficiaires RBE est refusée, son numéro en rouge, et l'agent la valide encore dans RIG v2 — reste à faire, hors lot 35), Immatriculation secondaire d'une société (PROC_IMMATSEC, code B2, lit + écrit, ajoutée le 10/12/2026 par le lot 34 et rangée au menu « Dossiers RCS » : établissement secondaire créé pour une société immatriculée dans un autre greffe, facture, éditions dont la notification au greffe principal, sans annonce BODACC comme RIG v2 pour une création ; une B2 par achat ou location-gérance du fonds, ou d'un établissement principal, est refusée en rouge à « Origine du fonds » et l'agent la valide encore dans RIG v2 — reste à faire, hors lot 34), Immatriculation d'une société, case « Transformation » (MB2B1, lot 34 : le dossier B2 devient principal avec son numéro de gestion, l'ancien siège hors ressort est fermé, annonce BODACC « Nouveau siège. », facture d'une modification ; les modifications faites dans la même formalité ne sont pas reprises) |
| DCA | DCA, DCADEMAT | Comptes annuels, Relances, Injonctions, Bilans en rejet (lit + écrit), Chiffres d'un dossier (lit) |
| DBE | DBE | Dépôts bénéficiaires, Relances, Injonctions, Rappels RBE, Bénéficiaires d'un dossier (lit + écrit), Divergences BEN, Rechercher un bénéficiaire (lit) |
| DAS | DAS | Dépôts d'actes RCS, Actes rejetés, Actes web non transmis (lit + écrit), Rétention d'actes (lit), Actes numérisés (fait main) |
| Affaires | VJUD, MJUD, MESIN, EF, TRIDIG, GEDJUD | Dossier judiciaire, Tribunal digital (lit), Correction d'instance, Instance judiciaire, Mesure provisoire (lit + écrit), Enrôlement judiciaire, Documents judiciaires (fait main) |
| Audiences | PREAUD, PLUMITIF, PRECAB, GCONV, RETAUD, RETCAB | Rôles et cabinets, Audiences (fait main), Composition, Préparation d'audience, Convocations, Mise au point chambres, Retour d'audience, Délibérés (lit + écrit) |
| Décisions | REDA, SIGNJUD, ORDOSIGN, EDT_DIFF | Rédaction (fait main), Rédaction en masse, Destinataires, Signature électronique, Ordonnances à signer, Éditions différées (lit + écrit) |
| Procédures collectives | DEPPC, MPC, MODPC, CLOT, INTCREA | Nouvelle proc. collective, Dépôts d'événement PC, Dépôts PC en masse, Procédure collective (lit + écrit), Intégrer des créances (écrit), Clôture (fait main) |
| Injonctions de payer | IPE | Injonction de payer, Injonctions en attente, Suivi des préventions (lit + écrit) |
| Suivis | SDEMATJUD, VNOTIF, FNIG, SUIVI_LRAR_DEMAT, COFFRE_FORT, REQUETES | Suivi dématérialisation, Demandes FNIG, Retours LRAR, Requêtes métier (lit + écrit), Notifications (lit), Coffre-fort (fait main) |

61 écrans, tous déjà présents dans la V3 : 50 génériques branchés sur la base, 11 faits main.
DCADEMAT n'a pas besoin d'écran à lui : « Comptes annuels » (PROC_DCA) lit les demandes `DCA` et `DCADEMAT`,
les secondes dans le groupe « Dématérialisé (INPI, CREFO) » (`Serveur/Socle/EcransGeneres/LecteurComptesAnnuels.cs`).
PRECAB et RETCAB n'ont pas d'écran propre dans RIG v2 : le cabinet du juge passe par
`PROC_PREAUD` et `PROC_RETAUD` (sources v2, `DLL/Processus/PROC_PREAUD`, `PROC_RETAUD`).

## Les codes sans écran V3 (à porter pour une V2)

| Code | Libellé RIG v2 | Constat |
|---|---|---|
| CINS, CINSM | Saisie d'une inscription d'endettement ; saisie en masse | Sources v2 `Processus/Inscriptions/PROC_CINS(M)`, aucun écran V3 |
| CJRECT | Correction du Casier Judiciaire | Ticket Azure #215 ; seule l'action `XRCASIE` existe (`Metier/ActionsXaction.cs`) |
| SURV, RNSURVDEMAT | Console des surveillances ; retour de notification démat | Sources v2 `SURVEILLANCES/PROC_SURV` ; la V3 n'a que des surveillances séparées (relances DCA, DBE, IP) |
| EXPRESSO, GESTCOMM | Comptabilité et gestion commerciale Expresso ; Gestion commerciale | La V3 n'a que le paramétrage (Configurer › Facturation Expresso) |
| AMIJUD | — | Absent du catalogue des processus ; dans RIG v2, seulement l'impression sous pli (`RigPlieuse`) |
| GO | — | Absent du catalogue des processus ; « GO » n'apparaît dans RIG v2 que comme séparateur SQL |

## Les codes notés mais douteux

| Code | Constat |
|---|---|
| A1_C, B1_C, MB2B1 | Introuvables dans le code mais **présents** dans le catalogue des processus (immatriculation commerçant, immatriculation société, transformation B2 en B1) : rangés avec les Formalités, comme B1_T et B2. **A1_C et B1_C ne sont pas douteux** : RIG v2 les traite par son moteur de formalités (étapes du catalogue et unités de traitement ULT, pas une classe PROC_), et ce sont les immatriculations les plus fréquentes : 5 648 A1_C et 3 582 B1_C dans RIG_DEV depuis 2025, contre 315 B1_T (`DEMANDE.DMND_CODE_PROSS`, lu le 08/12/2026). **MB2B1 non plus** : même moteur (modèle de processus 1189), 35 MB2B1 validées dans RIG_DEV depuis 2025, pour 371 B2 (lu le 10/12/2026) ; faite dans la V3 par la case « Transformation » de « Immatriculation d'une société » (lot 34). |
| MBE, MSTA, PLEG | Ni dans le code, ni dans le catalogue des processus de RIG_DEV : à faire préciser au greffe |
| MESIN, REDA, VJUD | Cités en retour positif, sans tâche : gardés dans leur opération |

## Sujets sans code PROC

- Liquidations d'astreinte (« MIKAB ») : nouveau processus, rien dans la V3.
- Écrans « Demandes » et « Alertes » : existent (PROC_DEMANDE, tuile « À traiter » de l'accueil).
- Transverse (socle, ergonomie) : hors de ce relevé.

## Affaires, Audiences, Suivis : les gestes de RIG v2 et ce que fait la V3 (lot 16, 04/12/2026)

Recensement du lot 16 du plan-0b5d53ce contre les sources de RIG v2 (`D:\RigApplication\Source`), écran par écran, y compris les
écrivains qui n'avaient pas de paragraphe « non repris » (retour d'audience, convocations, préparation d'audience) : chacun a été relu.
Les trois exigences du greffe : **tout faire**, **par lot**, **contrôlé en rouge**. « Fait » est prouvé par le banc
`tests/EcransGeneresBaseCheck` (jeux `PROC_*.gestes`, lignes `erreur:` pour le rouge) et, sur la copie de dev, par les gestes joués le
04/12/2026 (agent `adminjouguet`, serveur de la copie de travail).

**Par lot (exigence 2), pour toute la forme Audience** (`web/src/ecrans/formes/FormeAudience.tsx`, `Pont/EcranGenere.cs`) : plusieurs
affaires cochées partent une par ligne, chacune dans sa transaction (route des lots du lot 2). Les contrôles de la sélection entière
(une instance cochée deux fois aux convocations, OPE_CITATIONS.cs:306-318) se jouent d'abord, sans rien écrire ; une affaire qu'ils
refusent reste en rouge, hors du lot ; un refus qui ne nomme pas d'affaire (paramètre faux, maquette sans huissier) arrête tout, comme
RIG v2. Vaut pour le retour d'audience, les convocations, la mise au point des chambres, la préparation d'audience et la composition
(qui refuse plusieurs audiences, comme RIG v2 : ParamMultiSelect = false).
**En rouge (exigence 3)** : formes Audience et Opération (elles n'en avaient pas) ; chaque refus qui vise une affaire la nomme
(`IssueGeste.Ligne`), chaque paramètre fautif est nommé (`ChampEnErreur`) ; la synthèse compte « À corriger : N ».

| Écran (code V3) | Gestes de RIG v2 | Fait dans la V3 | Reste, et pourquoi |
|---|---|---|---|
| Dossier judiciaire (PROC_VJUD) | consultation (aucun `Sauve` dans PROC_VJUD) | lecture | — |
| Correction d'instance (PROC_XAFF) | corriger l'instance (OPE_CORRECT_INSTANCE) : dates, nom courant, délivrance, texte, **code affaire, nature, nature particulière, acte** revalidés contre les listes du code affaire (:46-93) ; instance.Sauve puis **la demande XAFF validée** (:95-98) | la correction de l'instance et sa demande, **lot 16** : code affaire du type de l'instance, nature et acte dans les listes OUI/NON ou par défaut du code (TableRef\CODE_AFFAIRE.cs:89-157), nature particulière de NAT_AFF_PART, obligatoires ; chaque champ en rouge avec le message de RIG v2 ; **la demande XAFF** (objection du juge, 04/12/2026) : état V, affaire et nom courant de l'instance, rôle en indicatif, numéros d'Instance.Demande_LesNumeros (rôle, répertoire, n° de PC), dossiers 2J puis 2P ou 2R, date de validation, arrivée, catégorie et ligne du rapport général (`SauvegardeInstanceV2.cs`) ; ce qu'Instance.Sauve ajoute : date Infogreffe, puis l'effet du déclencheur T_INSTANCE_MAJ_TOP_EXPERIAN de RIG_DEV (instance et audiences « à diffuser »), nom courant vide refait des parties (MAJNomInstance) ; **les sous-listes que PROC_XAFF.SetPhase charge** (PROC_XAFF.cs:69-162), **lot 42** (09-10/12/2026, `EtapesInstanceV2.cs`, commun avec MJUD) : **les parties** modifiées ou supprimées (XAFF n'en ajoute pas, OPE_PARTIE.cs:460-466 : le n° en rouge), **les appels d'affaire**, **la décision judiciaire**, **le chef de demande**, **le calendrier de procédure**, **les événements survenus et futurs** et leurs éditions, avec les zones de MJUD (avocats, adresse, répertorié, naissance et aide juridictionnelle d'une partie ; heure d'appel et commentaire ; juge, greffier, relance des éditions et voie de recours d'une décision ; auteur et texte d'un événement) ; XAFF n'ouvre le prochain appel, la décision, le chef de demande d'une RP et le calendrier que s'ils existent déjà (il n'en crée pas le premier) ; le message du geste n'a plus de « Non repris » (banc `PROC_XAFF.gestes` bloc 7, `Apres\PROC_XAFF.gestes` bloc 1) | — : les 17 étapes de PROC_XAFF (PROC_XAFF.Designer.cs:26-42) sont faites ou sans objet ; **sans objet**, la note sur l'instance et la réponse du défendeur, que RIG v2 ne charge pas en XAFF (PROC_XAFF.cs:141-143, :158-162) : elles se saisissent par « Instance judiciaire » (`EcrivainNouvelleInstance.cs`, en-tête) |
| Instance judiciaire (PROC_MJUD) | corriger l'instance (OPE_INSTANCE) ; **la demande MJUD validée** à chaque modification (Instance.Lock, PROC_MJUD.cs:125-133) ; MAJNomInstance et le déclencheur Experian d'Instance.Sauve (Instance.cs:3895-3910) ; **la facture** quand MJUD est lancé « Facturer=1 » d'une surveillance ou d'un DCA (PROC_MJUD.cs:66-85) | tout l'écran, **lot 16** : dates en rouge ; **la demande MJUD** (objection du juge, 04/12/2026 ; RIG_DEV : 15 964 validées depuis 2025, toutes avec 2J, arrivée et catégorie) : état V, rôle en indicatif, « rôle répertoire », **le nom des parties** (« 1er demandeur # 1er défendeur », Instance.NomDemande donné par ETP_INFO_DEMANDE.cs:42 et :61, pas le nom courant : RIG_DEV, 6 638 contre 11 sur une instance à PC ; XAFF, renvoi et mise au point gardent le nom courant, 27, 126 et 2 contre 0), 2J puis 2P ou 2R, date de validation, arrivée AUT, catégorie, ligne du rapport général ; date Infogreffe, instance et audiences remises « à diffuser » (déclencheur T_INSTANCE_MAJ_TOP_EXPERIAN), nom courant vide refait des parties ; **l'étape Facturation** (RIG_DEV : 2 305 demandes MJUD facturées depuis 2025) : articles saisis tarifés à la saisine, client saisi ou tiré des parties, encaissement, rôle en références, « rôle nom courant » sur le premier article et la facture sans commentaire, l'édition « Facture » FACT_3_IMP (lot 5 du plan-2e5c5f29), demande cochée facturée ; articles et client en rouge ; **la note sur l'instance** (ETP_NOTE_INSTANCE, PROC_MJUD.Designer.cs:81-88 ; NOTE_PROCEDURE, Instance.cs:4063-4070 ; RIG_DEV : 188 811 notes d'instance) : ajoutée à la suite, modifiée ou supprimée avec renumérotation, n° inconnu, date illisible, origine de plus de 100 caractères et note vide en rouge ; **la réponse du défendeur** (ETP_REPONSE_DEFENDEUR, :128-134 ; REPONSE_DEFENDEUR, Instance.cs:4091-4098 ; RIG_DEV : 43 825) : ajoutée, modifiée ou supprimée, le code choisi donne ses arguments (OPE_REPONSE_DEFENDEUR.cs:109-113), code non proposé à la saisie et arguments manquants en rouge (banc `Apres\PROC_MJUD.gestes` blocs 4 à 14, rouges avant l'ajout) ; **lot 42** (09-10/12/2026, le « MJUD complet » des lots 16 et 30 ; `EtapesInstanceV2.cs`, `EtapesMjudV2.cs`, sources en en-tête) : **les parties** (demandeur, défendeur, intervenant : zones d'OPE_PARTIE, avocats postulant et plaidant, adresse, répertorié choisi ou créé, naissance contrôlée, aide juridictionnelle, assistants), **les appels d'affaire** (nouvel appel, heure et commentaire ; un appel passé reste en lecture, OPE_APP_AFFAIRE_AUDIENCE.cs:152-158), **la décision judiciaire** (créée ou préparée, juge, greffier, relance des éditions, voie de recours avec les contrôles CNG de son type et l'événement qu'il crée), **le chef de demande**, **le calendrier de procédure**, **les événements survenus et futurs** (auteur, texte) et leurs éditions (`EditionsEvenementV2`, lot 20), **le coffre-fort** en lecture (la liste des dépôts ; RIG v2 n'y écrit rien), **le courrier divers** (modèle de l'instance, de sa PC ou de sa prévention ; document interne, destinataire de l'instance, ou « autre » avec adresse et courriel), **la réclamation** (« Réclamer » seul : RIG v2 n'offre pas « Refuser » sur une instance existante, ETP_RECLAM_REFUS.cs:104-108 ; demande N, événement attendu JURECLAM, son détail et son motif, lettre MJUD_RECL, ou MJUD_RECL_LRAR et JLRAR en recommandé ; la demande réclamée se reprend par la date de réception ou une nouvelle réclamation) ; chaque refus nomme son champ (banc `Apres\PROC_MJUD.gestes` blocs 42-1 à 42-41, chaque refus avec son jumeau accepté) | **le client de l'affaire et le dernier client facturé** proposés avant les parties (OPE_FACTU_GESTCOM.cs:700-719) et **les références, « à l'attention de » et courriel** saisis : manque du socle de facturation (`FacturationV2.cs`, en-tête), commun à toutes les factures de la V3 ; le code affaire et la nature ne se corrigent pas dans MJUD (RIG v2 les grise, OPE_INSTANCE.cs:1683-1687) : c'est XAFF ; les 23 étapes de PROC_MJUD (PROC_MJUD.Designer.cs:26-48) sont faites depuis le **lot 60** (15/12/2026) -- **le Tribunal digital** (l'opposition à IP posée par le flux, DEMAT_TRIBUNAL_DIGITAL_CREFO et sa demande MJUD_TRIDIG qualifiée, lue dans la fiche avec les retours du flux, acceptée ou refusée comme OPE_TRIBUNAL_DIGITAL : formalité traitée pour le flux, demande V ou O sur l'affaire de l'instance avec son arrivée AUT, opposition survenue ; `EtapesMjudV2.cs`, partie 3), **la pièce scannée d'une décision neuve** (n° d'un document numérisé, file VIDIGED_INDEX_TMP_OCR comme OPE_SCAN, `EtapesInstanceV2.PieceDecisionAsync`), **les articles d'un événement rendu survenu** (CEP_ARTICLE « I », proposés à la facture de la demande, OPE_EVENEMENT.cs:1780-1793) ; banc `Apres\PROC_MJUD.gestes` blocs 60-1 à 60-12, chaque refus avec son jumeau accepté -- sauf, **hors de la base V3**, signalés au chef du plan (lots 42 et 60), deux colonnes du coffre-fort : la preuve de dépôt, téléchargée à la demande par le service web Infogreffe (CoffreFortExtensions.GetSuiviDepot, aucune table ne la garde), et la date d'envoi, lue dans la base EDI du greffe (DematCFEC.cs:54-71) — l'écrivain les nomme dans son NON REPRIS, que le message de chaque correction enregistrée répète (`EcrivainInstanceJudiciaire.NonRepris`) |
| Mesure provisoire (PROC_MESIN) | modifier la mesure ; dates de rapport et de diligences → événements de la mesure (OPE_MESURE.cs:95-212) ; demande MESIN validée ; étape Facturation (PROC_MESIN.cs:143) | tout, **lot 16** : les quatre dates posent l'événement à venir (EXDEPOTRAP, EXDEPOTDIL, code de TYPE_OPERATION ou TYPE_OPERATION_MESURE), l'avancent, le font survenir au dépôt, et une limite du rapport déjà posée qui change ajoute la prorogation EXPROROMIS du jour, texte de RIG v2 compris ; la demande MESIN (2F, 2J, numéros de RIG v2) ; la facture saisie par l'agent (RIG_DEV : EXORD et sa composition, 121 demandes depuis 2023), tarifée à la saisine de l'instance, n° de mesure en références client ; le mode « Facturer » ou « Tarifer » du tableau de facturation (OPE_FACTU_GESTCOM.Designer.cs:157) : vide, le réglage MESIN du type de client décide, et à « R » (RIG_DEV) le choix est exigé en rouge (DoVerifier, :947-957) ; « Tarifer » écrit les articles sans facture et ventile l'encaissement sur l'affaire (FacturationV2.TarifierAsync, PROC_FACTURE.cs:120 et :133-143), la facture suivante du client les emporte ; la demande tarifée est cochée facturée comme dans RIG v2, et de même pour la citation et le renvoi tarifés (Demande.SetFacture, Demande.cs:2609-2611 ; RIG_DEV depuis 2025 : OPE 284/285, MJUDS 114/117, GCONV 22/23 demandes tarifées cochées : EcritureFactures.MarquerFactureeAsync) ; dates, type, coût, mode et facture en rouge | le compte de la mesure (programme VB6) ; **les références, « à l'attention de » et le courriel** saisis par l'agent (le n° de la mesure les remplace) et **le client de l'affaire et le dernier client facturé** que RIG v2 propose avant les parties (OPE_FACTU_GESTCOM.cs:700-719 ; l'agent saisit l'abrégé) : manque du socle de facturation (`FacturationV2.cs`, en-tête), commun à toutes les factures de la V3 ; les parties et les événements de la sous-liste, lus seulement ; sur la copie de dev, la facture est refusée en rouge faute d'article EXORD dans ses tarifs : prouvée au banc |
| Enrôlement judiciaire (PROC_CJUD, fait main) | traiter un enrôlement RPVA : accepter, refuser | refuser (`EcritureConsultationJud.cs`) | accepter : l'instance naît du XML et de la pièce de la base EDI, absente de la base V3 |
| Documents judiciaires (PROC_GEDJUD, fait main) | GED : modifier, lier, natures, modèles de courriel… | modifier (`EcritureGedJud.cs`) | ce que son en-tête nomme (liaison, nature, ajout d'un document : Vidiged, service externe) |
| Tribunal digital (PROC_VTRID) | consultation (aucun `Sauve`) | lecture | — |
| Rôles et cabinets (PROC_GESTAUDS, fait main) | consultation des audiences et cabinets supprimés : Valider et Vérifier cachés (FORM_GESTAUDS.cs:17-18), « Supprimer » inatteignable (PROC_GESTAUDS.cs:272-280) | lecture (`LectureGestionAudiences.cs`) | — |
| Composition (PROC_COMPO) | composer l'audience | tout ; juges, greffier, parquetier en rouge (lot 16) | plusieurs compositions sur une audience ; invitations calendrier (courriel externe) |
| Préparation d'audience (PROC_PREAUD) | numéros d'appel ; plumitif (état Crystal) | numéros, **par lot** (une audience par ligne), audience refusée en rouge (lot 16) | le plumitif : RIG v2 ne le met en file qu'avec le PDF Crystal, que la V3 ne produit pas |
| Convocations (PROC_GCONV) | citer par huissier : demande, événement, éditions, Kbis, copie conforme, facture | demande, événement, éditions, Kbis ; **par lot** ; doublons, LRAR revenue, huissier en rouge (lot 16) ; **la facture de la citation**, lot 16 (objection du juge, 04/12/2026) : articles de l'événement (CITATION → 21-INJCIT de RIG_DEV, tarifé à la saisine en 24-INJCIT et sa composition), facture ou tarification selon la diligence, au client des parties quand il est à créer (OPE_CITATIONS.cs:214-238), édition « Facture » au 1er dirigeant (:461-489), dossier et 1er dirigeant exigés en rouge (:286-304) | copie conforme (GED) ; courriel à la hotline quand la facture échoue (envoi direct, décision de l'utilisateur attendue) ; **sur une copie de dev** : la copie du 01/12 n'en avait aucune ; l'élargissement de la copie (`Outils\Repetition\DonneesDev.cs`) prend maintenant les 20 instances à citer les plus récentes de RIG_DEV et le paramétrage des éditions en entier (CEP_EDITION, PARAMETRE_EDITION, MAQUETTE, DESTINATAIRE_INSTITUTIONNEL, LOT) — prouvé le 04/12/2026 sur une copie refaite à part (voir ci-dessous) ; celle de l'application de l'utilisateur prendra ces cas à sa prochaine préparation |
| Mise au point chambres (PROC_MPCS) | valider la décision en lot | tout sauf l'en-tête ; **par lot** ; instance tenue en rouge (lot 16) | calendrier (sous-liste), REDA (lot 18), RPVA ; **les publicités BODACC et JAL de la « validation avec pub » ne sont pas dues en lot** : RIG v2 ne les écrit que pour une affaire seule (OPE_PC_LIVAUD.cs:2135-2136 : événement PC ni enregistré ni édité en mode multiple ; PROC_MPCS.cs:1188-1189) — le suivi de la PC d'une affaire seule (état, événement, BODACC, JAL, facture MPC) est la modification d'une PC, confiée au lot 30 |
| Retour d'audience (PROC_RETAUD) | marquer rendues, renvoyer (PROC_MJUDS) | tout sauf l'en-tête ; **par lot** ; instance tenue, affaire déjà traitée, paramètres en rouge (lot 16) ; **la facture du renvoi**, lot 16 : comme RIG v2, aucune par défaut (MetierFacture faux, PROC_MJUDS.cs:201) — le renvoi d'un événement à article n'est plus refusé — et, sur demande, « Facturer » ou « Tarifer » une affaire seule (bouton masqué en lot, :202, :239 ; plusieurs : en rouge), au client saisi ou tiré des parties ; **tout se contrôle avant d'écrire** (objection du juge, 04/12) : les événements à écrire sont prévus, leurs éditions calculées et leurs articles tarifés d'abord, donc « Vérifier » voit l'article non facturable (« Facturation » en rouge), l'édition non reprise (l'affaire en rouge) et annonce la facture prévue | calendrier (sous-liste), choix d'une maquette sans réglage, RPVA ; l'encaissement au renvoi ; courriel hotline des délibérés repoussés ; les éditions d'un événement vers les parties et avocats (lot 20) |
| Délibérés (PROC_LISTE_DELIBERES) | éditer la liste en Word (titre, juge, enrôlement, colonnes choisies, tableau) ; Excel des repoussés | la demande d'édition au titre de RIG v2 | **le document Word lui-même** (tableau, colonnes cochées, sous-titres « Juge de l'affaire », « Affaires enrôlées après le ») : RIG v2 le fabrique sur le poste (frmListeDelibere.cs:263-327), la V3 n'écrit pas encore de document — socle « Word des listes » du lot 18 ; l'Excel |
| Audiences (PROC_AUDIENCE, fait main) | créer une audience | `EcritureAudiences.cs` | invitations de calendrier (courriel externe) |
| Suivi dématérialisation (PROC_SDEMATJUD) | rééditer, retransmettre JAL et BODACC | tout sauf l'en-tête | paramètres XML de l'édition (en-tête de l'écrivain) |
| Notifications (PROC_VNOTIF) | « Traiter » une notification reçue : affaire et demande, puis lancement d'un autre processus (OPE_NOTIFS_RECUES.cs:394-415) | lecture | **non fait** : le traitement ouvre un autre écran depuis la ligne — socle du lot 19 |
| Demandes FNIG (PROC_FNIG) | désactiver, renvoyer à l'identique | tout ; **la confirmation** « Êtes vous sur de vouloir envoyer la demande au FNIG? » (OPE_EDITION_JUGEMENT.cs:119) et **la durée d'interdiction** d'une demande d'une autre juridiction (:211-212, recalculée :276-280), lot 16 ; demande refusée en rouge | **« Modifier », « Valider » une demande saisie et la nouvelle demande FNIG** (une interdiction d'une autre juridiction saisie à la main : personne, entreprises, jugement, durée — OPE_EDITION_JUGEMENT, ETP_FNIG\EDITION) : un écran de saisie à faire, pas un geste de la liste (`EcrivainDemandesFnig.cs`, en-tête) ; les champs obligatoires des sous-formulaires (personne, entreprises), vérifiés à l'enregistrement de la demande |
| Retours LRAR (PROC_RETOURLRAR) | enregistrer le retour ; futur lié ; AR d'opposition ; courriel hotline | tout ; **les dates d'un AR d'opposition** (OPE_RETOURLRAR_RECEPTION.cs:240-258), lot 16 ; date et pli en rouge | **le courriel à la hotline** quand une modalité « pas à gérer » change (:914-933) : RIG v2 l'envoie en SMTP direct (RigGreffe.SendMail), sans rien écrire en base ; l'envoi de courriels par la V3 attend une décision de l'utilisateur (chef, 04/12/2026) — destinataire, expéditeur, objet et texte de RIG v2 relevés en tête de `EcrivainRetoursLrar.cs` |
| Coffre-fort (PROC_COFFRE_FORT, fait main) | transmettre, retransmettre, destinataires | `EcritureCoffreFort.cs` | l'envoi lui-même (service du coffre-fort, externe) |
| Requêtes métier (PROC_REQUETES) | exécuter ; favoris ; vue d'Amitel ; gestion du catalogue (Amitel) | exécuter ; **les favoris**, lot 16 : « Ajouter aux favoris » / « Retirer des favoris » après la question de RIG v2 (OPE_REQUETE.cs:187, :196), `ProcRequetes_Fav_NN` = « id;libellé » dans v2.PARAMETRE_UTILISATEUR comme _SauveFavoris (:141-159), « (★) » dans la liste, case « Favoris » = les seuls favoris ; **la vue d'un agent d'Amitel** (requêtes désactivées, tous greffes, :299-303) — la liste lit l'agent (socle `ILectureDeLAgent`) | la gestion du catalogue commun (réservée à Amitel) ; sur la base de dev, aucun favori à jouer : la copie n'a pas de catalogue (`commun.REQUETE` vide, reprise par `RigV3.Transfert commun` jamais lancée, RepriseCommune.cs:17-19) — prouvé au banc |

Sur la copie de dev (04/12/2026) : un **renvoi par lot** de trois affaires (2026J00098, 2025F02360 du 16/12/2025, 2025J00521 déjà
traitée) — la troisième refusée seule, en rouge (« a déjà le résultat J »), les deux autres renvoyées au 18/12/2026, relues à l'écran
comme le renvoi que RIG v2 a écrit sur la même instance le 10/12/2025 (résultat, prochain appel, nouvel appel « à saisir ») ; une
**correction d'affaire** XAFF (2026OP01716 : nature DIVOP, incompatible avec OPTRESPC, corrigée en OPTRESORPC, la combinaison des
instances créées par RIG v2) ; à l'écran, le **champ « Résultat » en rouge** (« Le code plumitif « RA » n'est pas un renvoi. »). Puis une **mesure** (1100, 2003E00011) : la date « 2027-13-45 » refusée, le champ « Dépôt du rapport » en rouge ; la limite du rapport posée au 31/03/2027 (EXDEPOTRAP à venir), repoussée au 30/06/2027 (prorogation EXPROROMIS du jour), le dépôt au 15/06/2027 (EXDEPOTRAP survenu) — relus à l'écran comme les mesures 2432 et 2373 que RIG v2 a écrites dans RIG_DEV ; la facture EXORD refusée en rouge (« Facturation › Articles »), l'article manquant aux tarifs de la copie.

**Toute demande validée d'une instance** (MJUD, XAFF, MJUDS du renvoi, MPCS de la mise au point des chambres, GCONV de la citation,
MESIN de la mesure) s'écrit d'un seul endroit (`Serveur/Socle/EcransGeneres/SauvegardeInstanceV2.cs`, lot 16, 04/12/2026) : date de
validation (posée par le déclencheur T_DEMANDE_VALIDATION_INS de RIG_DEV, absent de la base V3), arrivée AUT, catégorie et ligne du
rapport général — RIG_DEV, demandes validées de 2026 : MJUD 3 030, MJUDS 1 647, MPCS 753, GCONV 188, MESIN 49, toutes avec arrivée,
date de validation et ligne du rapport. Les numéros sans blanc final, comme DEMANDE.Sauve (RigBaseGreffe\GREFFE\DEMANDE.cs:674 ;
RIG_DEV : 0 sur 26 450). Prouvé au banc (`PROC_MJUD.gestes` blocs 8, 9, 11 ; `PROC_XAFF.gestes` blocs 4, 7, 11, 12 ;
`Apres\PROC_MJUD.gestes` pour la facture) ; avec les anciens écrivains réinjectés, 23 contrôles du banc rouges.

**Le nom de la demande** suit RIG_DEV (objection du juge, 04/12/2026 ; demandes validées depuis 2025, nom comparé au nom courant et à « 1er demandeur # 1er défendeur ») : **MJUD prend le nom des parties** (Instance.NomDemande, donné par ETP_INFO_DEMANDE.cs:42 et :61 ; sur une instance à PC, 6 638 demandes au nom des parties seul contre 11 au nom courant seul), **XAFF, MJUDS et MPCS gardent le nom courant** (27, 126 et 2 contre 0 ; le chemin de PROC_XAFF qui le garde n'est pas localisé dans la source). Banc : `PROC_MJUD.gestes` bloc 8 rouge avec l'ancien code (lu « ALPHA BANC c/ BETA BANC », le nom courant), vert après ; jumeau `PROC_XAFF.gestes` bloc 11, rouge si XAFF prend les parties. Sur la copie de dev (port 5117, agent `adminjouguet`), l'instance 2023JC01664 (nom courant « LOCAM ») : la correction MJUD écrit D2633800280 « LOCAM # SERRURERIE GENERALE BRUNO ET CIE », le nom de la demande MJUD D2325700580 que RIG v2 a écrite sur la même instance le 14/09/2023 ; la correction XAFF écrit D2633800281 « LOCAM ». Écart restant : D2325700580 porte aussi un dossier 2W (une décision touchée dans MJUD), que la V3 n'écrit pas puisqu'elle n'y saisit pas de décision.

Facture de la citation et du renvoi (lot 16, 04/12/2026, objection du juge) : mesuré sur RIG_DEV — la citation porte toujours un article (CEP_ARTICLE CITATION/I/21-INJCIT, sans condition ; 788 citations depuis 2024, 786 demandes GCONV avec articles, 763 factures, 747 éditions « Facture » ; D2615200067 : 24-INJCIT + 24-35, 24-12, 24-902, références = le rôle, commentaire « rôle nom courant », édition à « M. BOUZRIBA Driss ») ; 21 des 250 codes de renvoi en saisie portent un article, et les 242 demandes MJUDS avec articles depuis 2024 sont toutes d'une affaire seule (95 factures, 277 articles tarifés). Prouvé au banc avec les formes de RIG_DEV (`tests\EcransGeneresBaseCheck\Jeux\Apres\PROC_GCONV.gestes`, joué après les autres jeux pour ne décaler aucun numéro ; `PROC_RETAUD.gestes`, blocs 28 et 32 à 36). Sur la copie de dev, la facture ne se joue pas : ses tarifs n'ont ni INJCIT ni la composition (16 articles, décision du chef).

Sur une copie de dev refaite à part le 04/12/2026 (RIG_DEV lu en lecture seule, serveur SQL du poste 127.0.0.1,14366, base `rigv3_rep_RIGDEV_v3_20261204_020223`, agent `adminjouguet`), **des convocations par lot** à l'audience de cabinet du 09/04/2026 : 6 citées par la route des lots (une transaction chacune, huissier H_LAPORTE comme les 299 citations de RIG v2 en 2026, 4 éditions en file chacune), puis 4 depuis l'écran (capture : « Citer par huissier : 4 affaires traitées », les 10 passées « Citées ») ; une convocation dont la LRAR est revenue refusée seule, **en rouge** (« La LRAR de l'instance 2025OP06701 est revenue (RECEPTION) : sa ligne est grisée, elle ne se cite pas. ») ; l'événement écrit, « CITATION · Citation d'injonction » du jour, est celui que RIG v2 écrit (RIG_DEV : « Le 01/06/2026, Citation d'injonction »).

## Ordonnances présidentielles (JROP) : ce que la V3 écrit déjà sans MJUD (lot 4 du plan-2e5c5f29, 21/12/2026)

Mesure sur RIG_DEV en lecture seule (`sqlcmd -S SQL-DEV\DEV -d RIG_DEV -E -C`, copie arrêtée au 23/07/2026). La base des requêtes, « m » :
les MJUD validées depuis 2025 sur une instance de type de rôle JROP.

```sql
SELECT d.DMND_ID_DMND id, d.DMND_NUM_DEMANDE num, d.DMND_DATE_CREATION cre, d.DMND_FACTURE fact, d.DMND_ID_UTLST ag,
       i.INSTN_ID_INSTN instn, i.INSTN_CODE_AFFAIRE caff INTO #m
FROM DEMANDE d JOIN DOSSIER_DEMANDE j ON j.DSSDM_ID_DMND = d.DMND_ID_DMND AND j.DSSDM_CODE_SEQUENCEUR = '2J'
JOIN INSTANCE i ON i.INSTN_ID_INSTN = TRY_CONVERT(int, j.DSSDM_VALEUR_SEQUENCEUR)
JOIN CODE_AFFAIRE ca ON ca.R_CODEAFFAIR_VALEUR = i.INSTN_CODE_AFFAIRE AND ca.R_CODEAFFAIR_TYPE_NUM_ROLE = 'JROP'
WHERE d.DMND_CODE_PROSS = 'MJUD' AND d.DMND_ETAT_DEMANDE = 'V' AND d.DMND_DATE_VALIDATION >= '20250101'
-- 4 171 demandes, 2 236 facturées (DMND_FACTURE = 1)
```

**Ce qu'elles sont.**
- Par code affaire (`GROUP BY caff`) : POP5 « saisine du Président » (injonction DCA) 2 995, dont 1 786 facturées ; INJRBE (injonction DBE) 891 (447) ;
  POP4 « requête au Président » 107 (0) ; OPRAG 49, OPINJFEP 19, puis moins de 20 chacun.
- Par modèle d'édition (`DEMANDE_EDITION.DMNED_CODE_MAQUETTE` des demandes de m, nombre de demandes) : FACT_3_IMP 1 625, G38DCAORDRETDEP 944,
  G38DBEORDRETNPAI 208, G38DBEINJREQUETE 182, G38DCAORDRET 121, G38DCAORDRETNPAI 118, G38DBEORDRETDEP 105, puis moins de 30 chacun ;
  1 230 demandes n'ont aucune édition.
- Par décision (dossier 2W de la demande, `DCJDC_TYPE_DECISION`) : RETROLEOP 783, OPNPAIDBE 213, OPRETDCA 208, RETROLELIQ 122, OPRETDBE 111,
  OPMAND 106, RETROLNPAI 99, OPRBEINJAA 51… ; 2 372 demandes sans décision.
- **Leur écran d'origine.** Rien en base ne garde le lancement : `DMND_TEXTE_PARAMETRE` et `DMND_ID_DMND_MERE` sont vides sur les 4 171. Par le temps :
  3 760 (90 %) suivent une autre MJUD du même agent dans les 30 minutes (`TOP 1` des demandes de `DMND_ID_UTLST` créées dans la demi-heure
  avant) ; un dépôt DCA ou DCADEMAT du même dossier RCS (instance → `RELANCE_RCS` → `DILIGENCE_RCS` → `ACTION_RCS.ACTRC_ID_DSRCS`) dans le jour
  qui précède ou suit n'en touche que 47 (28 DCA, 19 DCADEMAT ; tous agents, donc un majorant) ; une formalité (MOF 42, MB1 8, MD1 7…) moins de 70.
  Le lancement « Facturer=1 » depuis un dépôt (PROC_DCA.cs:1945, `ExecuterProcessusMjud`) ou depuis le bouton d'une formalité (ULT_1BTMJUD.cs:40,
  étape E_RCS_FENT, pas la console des surveillances) est donc marginal : **la MJUD JROP est ouverte seule, en série** — 3 841 (92 %) dans une
  série de 10 et plus d'un agent un même jour, 59,5 en moyenne.
- **Qui écrit l'ordonnance dans RIG v2** (décisions JROP prévues depuis 2025, processus de la demande qui porte leur 2W) : le retrait après dépôt
  par la régularisation automatique (SURV_REGUL : OPRETDCA 431, RETROLEOP 393, OPRETDBE 68) ou par la MJUD (RETROLEOP 741, OPRETDCA 201, OPRETDBE 105) ;
  le retrait NPAI par le retour LRAR (RETOURLRAR : OPNPAIDBE 154, RETROLNPAI 45, OPNPAIDCA 22) ou la MJUD ; l'astreinte liquidée par le retour de
  cabinet (MJUDS : OPDCAASTRE 357, DCAASTR15 295, RETROLELIQ 145, RETROLNPAI 131, OPLIQDBE10 29) ; l'injonction elle-même par ISURV (OPE :
  OPDCAINJF 3 485, OPRBEINJAA 420). Mais la demande automatique ne fait pas tout : sur les 703 MJUD qui reprennent une ordonnance de SURV_REGUL,
  la régularisation ne l'avait éditée que 69 fois et facturée 17 fois ; sur les 216 qui reprennent celle d'un retour LRAR, 0 et 0.

**Les familles, et ce que la V3 écrit déjà sans MJUD.** Chaque MJUD de m est classée par ce qu'elle écrit (2W, 2V, facture `FACTURE.FACTU_NUM_DEMANDE`,
édition hors FACT_3_IMP et codes-barres) et, sans 2W, par la décision de l'instance que la demande précédente a écrite (2W des autres demandes,
la plus récente avant la MJUD). « Séries » : la MJUD est dans une série de 10 et plus (agent, jour).

| Famille (ce que la MJUD fait) | MJUD | facturées | en séries | Ce que la V3 écrit sans MJUD | Couverte / restante |
|---|---|---|---|---|---|
| A. Reprend le retrait du rôle écrit par le dépôt (SURV_REGUL, 703) ou le retour NPAI (RETOURLRAR, 216) pour l'éditer (869) et le facturer | 905 | 670 (679 factures) | 901 | Le dépôt DCA et DCADEMAT (`EcrivainComptesAnnuels` → `RegularisationInjonctionV2`) et le retour NPAI (`EcrivainRetourNotificationDemat`) écrivent l'ordonnance **et son édition** dans le même geste ; sa facture reste tarifée, comme RIG v2 (une ordonnance se tarife, `GenererFacture`) | Édition **couverte** (869) ; facture **restante** : 477 DCA et 202 DBE → **« Facturer les ordonnances »** |
| A2. Reprend le retrait écrit au retour de cabinet, pour l'éditer | 33 | 2 | 31 | « Renvoyer » du retour d'audience (`EcrivainRetourAudience`) écrit la décision et son édition, par lot | **Couverte** |
| A3. Facture un retrait du dépôt ou du NPAI sans le reprendre | 80 | 19 | 80 | — | Facture **restante** : 19 DCA et 1 DBE → **« Facturer les ordonnances »** |
| B. Rend l'ordonnance de retrait dans la MJUD (décision neuve, édition 592, facture 489) : la régularisation ne l'a pas rendue (mention, hors délai, liquidation RETROLELIQ 99) | 618 | 487 | 618 | — (« Modifier une instance », une à une : décision, édition, facture) | **Restante** (511 DCA, 107 DBE) |
| C. Facture l'ordonnance que le retour de cabinet vient de rendre (astreinte OPDCAASTRE 365, DCAASTR15 261, retrait NPAI 110, divers 91…), sans rien d'autre | 954 | 914 (917 factures) | 942 | Le retour de cabinet écrit la décision et son édition par lot, **sans facture en lot** (RIG v2 : `MetierFacture` faux, PROC_MJUDS.cs:324) | Facture **restante** : 886 DCA et 31 DBE → **« Facturer les ordonnances »** |
| D. Après un retrait déjà rendu dans une MJUD | 196 | 18 | 69 | — | 13 factures DCA → **« Facturer les ordonnances »** ; le reste n'écrit ni décision ni facture |
| E. Requête en injonction DBE (événement INJREQDBE, édition G38DBEINJREQUETE) | 183 | 60 | 182 | L'injonction DBE (`InjonctionsIsurv`, PROC_DBE_INJ) écrit l'événement et son édition à la création | Événement et édition **couverts** ; aucune depuis juillet 2025 |
| F. Remplacement du mandataire (OPMAND, POP4 ; ni édition ni facture) | 106 | 0 | 99 | — | **Restante**, hors des injonctions : « Modifier une instance » |
| G. Autres décisions (report d'AG RAGSARL, astreintes rendues en MJUD…) | 120 | 55 | 74 | — | Restante, une à une |
| H. Autres événements | 66 | 1 | 22 | — | Restante, une à une |
| I. Injonction pas encore jugée : ni décision, ni événement, ni facture (consultation, retouche de parties, d'appels, de notes) | 910 | 10 | 823 | — | Pas un geste JROP : « Modifier une instance » |
| **Total** | **4 171** | **2 236** | **3 841** | | |

**La part restante faite en séries est la facture** des ordonnances qui closent une injonction : 1 634 factures (familles A, A3, C, D), dont
1 395 sur des injonctions DCA et 234 sur des injonctions DBE (A, A3, C). Elle est faite **dans les écrans existants qui portent ces injonctions**,
« Injonctions comptes annuels » (PROC_DCA_INJ) et « Injonctions bénéficiaires » (PROC_DBE_INJ), par le même geste **« Facturer les
ordonnances »** (`Serveur/Socle/EcransGeneres/OrdonnancesPresidentV2.cs`, nature SDCA ou SDBE) sur un groupe neuf de chaque liste,
« Ordonnance à facturer » (`LecteurInjonctionsComptesAnnuels`, `LecteurInjonctionsBeneficiaires`) : une injonction dont la dernière décision n'est plus l'injonction (le type du
réglage ISURV `TypeDecision`) et que rien n'a facturée : aucune demande facturée, hors celle de l'injonction (OPE), ni liée à l'instance (2J),
ni dans son affaire (le dépôt qui régularise y passe et y paie la surveillance, FT 18040 ; un avoir aussi). Mesuré sur les instances POP5 et
INJRBE enrôlées depuis 2024 : ces ordonnances finissent facturées (DCAASTR15 435 sur 440, OPDCAASTRE 388/397, RETROLNPAI 331/351, OPNPAIDBE
220/221) ; par le seul lien 2J, 507 resteraient à facturer, dont 102 payées au dépôt DCA et 131 soldées par un avoir ; par les deux, 280 au
23/07/2026 (OPRETDCA 103, RETROLEOP 129…). L'agent coche les instances, saisit une fois les articles (le titre que l'ordonnance appelle,
24-DCAINJF_ASTR, _NPAI, _RET ou _DEPO — un titre par type dans RIG_DEV, aucun réglage ne les lie —, et 801 ; en DBE 24-DBEINJF_NPAI,
_DEPO ou _ASTR) ; chacune reçoit ce qu'une MJUD
facturée écrit, à la forme de RIG_DEV (les 2 255 factures de m lues colonne à colonne) : la demande MJUD validée au nom des parties, cochée
facturée ; la facture au client de la société, références = le rôle, sans commentaire ; le titre, sa composition et 801, le premier article portant
« rôle nom courant » ; l'édition FACT_3_IMP « Facture » au client facturé, imprimée (`GenererEditionFacture`, OPE_FACTU_GESTCOM.cs:1555-1577).
Une instance refusée (verrouillée par une autre demande, encore à l'injonction, déjà facturée, sans partie à facturer) passe seule en rouge ; un
article refusé pour toutes est le champ « Articles à facturer » en rouge. Banc : `tests\EcransGeneresBaseCheck\Jeux\Apres\PROC_DCA_INJ.gestes`,
blocs 2 à 7 (la série de trois instances, deux facturées et une refusée, comparée à la forme de RIG_DEV ; chaque refus avec son jumeau, dont
le retrait payé au dépôt, bloc 5 bis).

**Les injonctions DBE et le droit MJUD** (reprise du lot 4, 22/12/2026). Mesuré sur RIG_DEV (lecture seule) : les 455 factures des MJUD validées
depuis 2025 sur une instance INJRBE ont la forme des factures DCA — références = le rôle (455/455), sans commentaire ni « à l'attention de »
(455/455), le premier article porte « rôle nom courant » (453), tous les articles dans l'affaire de l'instance (2 520/2 520) ; titres
24-DBEINJF_NPAI (OPNPAIDBE, 203), 24-DBEINJF_DEPO (OPRETDBE, 96), 24-DBEINJF_ASTR (OPLIQDBE10, 24) ; D2534501962 (2025OP06130) :
24-DBEINJF_NPAI « rôle nom courant », 24-23, 24-9, 24-902. Requête : la base « m » ci-dessus restreinte à `i.INSTN_CODE_AFFAIRE = 'INJRBE'`,
jointe à `FACTURE` par `FACTU_NUM_DEMANDE` et à `ARTICLE_UTILISE` par `ARTUT_NUMERO_FACTURE`. Le geste est branché dans « Injonctions
bénéficiaires » (ses lignes « Ordonnance à facturer » ont l'état « À facturer », celui qu'aucune injonction n'avait). **Le droit** : RIG v2 facture
dans la MJUD, que l'accueil n'ouvre qu'avec la fonction MJUD (FormRigClientAccueil.cs:1925-1947) ; le geste l'exige en plus de celle de l'écran
(IDCA, IDBE), avant toute lecture. Banc : `Jeux\Apres\PROC_DBE_INJ.gestes`, blocs 2 à 4 — un agent qui a IDBE sans MJUD est refusé au mot
près, rien n'est écrit (jumeau : l'agent du banc) ; la série de trois retraits NPAI, deux facturés à la forme de RIG_DEV et un, tenu par la MJUD
d'un collègue, refusé seul en rouge ; la ligne facturée recochée, refusée. Sans le contrôle du droit, le bloc 2 passe au rouge (« obtenu fait »).

**Objections du contrôle final, corrigées (lot 6, 22/12/2026).**
- **La facture : NULL, pas une chaîne vide.** `FacturationV2.FacturerInstanceAsync` (ses 7 appelants) écrivait `''` dans `FACTU_ALATTENTION`
  et le commentaire vide tel quel. RIG_DEV (lecture seule), factures des demandes validées depuis 2025 : **aucune** chaîne vide dans
  `FACTU_REFERENCES_CLIENT`, `FACTU_COMMENTAIRE` ni `FACTU_ALATTENTION` (DCADEMAT 22 122, DCA 9 227, OPE 3 795, MJUD 2 305, GCONV 484, MJUDS 7) ;
  « à l'attention de » NULL partout, commentaire NULL sauf GCONV (rempli). Une valeur vide s'écrit donc NULL. Les contrôles des factures de
  `Apres\PROC_DCA_INJ.gestes` (bloc 7 du banc) et `Apres\PROC_DBE_INJ.gestes` (bloc 3) n'ont plus de `NULLIF` : rouges sur l'ancien code (lu
  « references = role|||client de la societe »), verts après.
- **La lecture des deux écrans d'injonctions part des relances** (`OrdonnancesPresidentV2.AFacturerSql`) : relance ⋈ diligence ⋈ action,
  la dernière relance par instance (`ROW_NUMBER`), puis l'instance et sa dernière décision — au lieu de toutes les instances. RIG_DEV, la
  requête traduite en tables RIG v2, quatre passages : SDCA 604 lignes en 10,4 / 9,6 / 7,6 s avant, 1,8 s puis 0,11 à 0,22 s après ; SDBE
  7 lignes en 6,2 à 7,0 s avant, 0,33 s puis 0,04 s après ; résultats identiques (différences vides dans les deux sens).
- **Le filtre « Juge-commissaire du cabinet » vide** n'était pas dû au lecteur : sur RIG_DEV, sa règle trouve le juge du dernier cabinet pour
  495 des 538 contestations sans décision. Dans la base V3 de dev, les 15 contestations sans décision n'avaient **aucun appel** dans
  `pcol.AppelAffaire` : 10 de 2005, dont les appels (juges AUGIER, FOURNIER, BARUT dans RIG_DEV) n'étaient pas dans la copie ; 5 créées dans la
  V3 avant le passage des audiences au modèle neuf, dont les appels sont restés dans `v2.APPEL_AFFAIRE`. L'élargissement des données de dev
  (`Outils\Repetition\DonneesDev.cs`, `ContestationsJugeCommissaireACabinet`) demande les 5 contestations les plus récentes de chacun des 4 juges
  les plus chargés (LECROQ, GONON, SIVERA, ROZAND), leurs appels et leur créance (RIG_DEV : 20 appels, 20 créances).
- **De vraies lignes « Ordonnance à facturer »** : l'élargissement (`OrdonnancesPresidentAFacturer`) demande 487764 (2025OP06268, OPDCAASTRE)
  et 487548 (2025OP06209, OPLIQDBE10), deux instances que la règle trouve sur RIG_DEV, leurs décisions, relances et appels. Lot 7 : 487548 est
  en fait **déjà facturée** (voir « Captures sur de vraies données », plus bas) ; la ligne DBE est désormais 487557 (2025OP06218, OPRETDBE).
- **Ces lignes n'atteignent pas encore les écrans de la base de dev en place** (constaté le 22/12/2026) : le complément (`CompleterCopie`) écrit
  les lignes ajoutées par les règles du transfert, donc dans `v2.APPEL_AFFAIRE` et `v2.RELANCE_RCS` (`Serveur\Recopie\ReglesLuesParLaV3.cs`),
  et l'import du modèle neuf ne reprend pas un domaine déjà importé (`DonneesDev.ImporterAsync`, `SeulementNouveaux` ; `MoteurImport`) :
  `pcol.AppelAffaire` et `rcs.Relance`, que lisent les écrans, ne les reçoivent pas. Une base préparée à neuf les aurait (copie élargie puis
  import), mais la préparation et le complément d'un jeu à part se sont arrêtés sur le serveur SQL du poste : 4 096 Mo utilisés sur 4 096, une
  insertion en lot qui demande 375 Mo pour une réserve de 308 Mo (attente `RESOURCE_SEMAPHORE`), qui faisait aussi attendre les bancs des autres
  fils. Les captures et le geste joué à l'écran sont faits au lot 7, sur un jeu préparé à part (paragraphe suivant).
- **Captures sur de vraies données (lot 7, 22/12/2026).** Jeu à part préparé de zéro (`RIGV3_DONNEES_DEV` = un fichier à lui ; bases
  `rigv3_rep_RIGDEVdae37186_*` et `rigv3_rep_dev_commun_20261222_075124`, supprimées après les captures) : copie de RIG_DEV en 1 419 s, transfert
  247 s, import 2 min, **aucune attente mémoire** (réserve des requêtes 1,6 à 2,2 Go, SQL à 6 144 Mo). Application de la copie, agent
  `adminjouguet` (droits MJUD, IDCA, IDBE), première ouverture mesurée au journal du serveur :
  - « Ordonnances du juge-commissaire » (lecture 0,47 s) : 28 contestations, chacune avec son cabinet et son juge ; le filtre
    « Juge-commissaire du cabinet » liste GONON 5, LECROQ 5, ROZAND 5, SIVERA 5 et « sans cabinet » 8 —
    `captures\mjud-ordojc-filtre-juge-cabinet.png` ;
  - « Injonctions comptes annuels » (lecture 5,2 s à la première ouverture) : 56 lignes de la base du greffe, aucune d'exemple —
    `captures\mjud-dca-lignes-reelles.png` ; la ligne HALIO INVEST « Ordonnance OPDCAASTRE · rôle 2025OP06268 · à facturer » cochée, la barre met
    en avant « Facturer les ordonnances » (« Générer les injonctions » grisé), articles 24-DCAINJF_ASTR et 801 saisis —
    `captures\mjud-dca-a-facturer-avant.png` ; geste joué (0,35 s) : facture V3-26-000002, la ligne quitte le groupe —
    `captures\mjud-dca-facturee-apres.png` ;
  - « Injonctions bénéficiaires » (lecture 0,50 s) : la ligne GROUPEMENT FONCIER AGRICOLE DU MAY « Ordonnance OPRETDBE · rôle 2025OP06218 · à
    facturer » cochée, même barre, articles 24-DBEINJF_DEPO et 801 — `captures\mjud-dbe-a-facturer-avant.png` ; geste joué (0,37 s) : facture
    V3-26-000003 — `captures\mjud-dbe-facturee-apres.png`.

  Les factures écrites, relues dans la base V3 du jeu (requête : facture de la MJUD liée 2J à l'instance, articles par numéro de facture) :

  | Instance | Demande | Facture | TTC | Références | Commentaire | À l'attention | Articles | Édition |
  |---|---|---|---|---|---|---|---|---|
  | 487764 (DCA) | D2635600201 MJUD V, facturée | V3-26-000002 | 24,23 € | = le rôle | NULL | NULL | 24-DCAINJF_ASTR, 24-53, 24-23, 24-35, 24-12 x 2, 24-9, 801 | FACT_3_IMP |
  | 487557 (DBE) | D2635600202 MJUD V, facturée | V3-26-000003 | 8,89 € | = le rôle | NULL | NULL | 24-DBEINJF_DEPO, 24-23, 801 | FACT_3_IMP |

  RIG_DEV (lecture seule), les 3 dernières factures MJUD des mêmes ordonnances : références = le rôle, commentaire et « à l'attention de »
  NULL, client divers (DI00…) comme ici ; OPRETDBE : 24-DBEINJF_DEPO, 24-23, 801 (identique). Le premier article porte « rôle nom courant »,
  comme RIG_DEV.

  **24-12 x 2 sur la facture DCA : c'est ce que RIG v2 écrit depuis le 19/03/2026** (tranché après l'objection du juge du plan-2e5c5f29,
  22/12/2026, RIG_DEV en lecture seule). La composition de 24-DCAINJF_ASTR est passée à 24-12 x 2 par la demande ARTICLE D2607801279
  « Modification de la composition de l'article 24-DCAINJF_ASTR (id 6171) », le 19/03/2026 à 15:33 (21- et 26- dans la même minute,
  D2607801278 et D2607801280). Les 815 factures du titre jusqu'au 06/03/2026 portent 24-12 x 1 : elles ont été faites **avant** ce changement.
  Les 18 factures MJUD qui le suivent (26-018367 à 26-018387, le 19/03/2026, série d'un même agent, 23,42 € chacune) portent 26-12 x 2 —
  18 sur 18, jusqu'à la fin de la copie de production (24/03/2026). RIG v2 lit la composition du jour (Facture.cs:1031-1034,
  Article.LitComposition) ; la V3 aussi (FacturationV2.TarifierLignesAsync). La « date d'application » 01/01/2023 du titre n'est pas la date
  de sa composition. Le banc pose donc la composition de RIG_DEV, x 2 (`Jeux\Apres\PROC_DCA_INJ.sql`), et contrôle 24-12 x 2 (bloc 6).

  **Trois défauts vus en jouant le geste, corrigés :**
  - **La règle lisait une table supprimée.** RCS-002 (main d224b6df, après ef1888e8) remplace `rcs.ParametreNatureDiligence` par
    `rcs.ReglageDiligence` ; `OrdonnancesPresidentV2.AFacturerSql` la lisait encore : les deux écrans d'injonctions et EcransGeneresBaseCheck
    s'arrêtaient sur « Invalid object name ». Le réglage TypeDecision se lit comme `InjonctionsIsurv.PreparerAsync` (niveau Nature). Les jeux
    `Apres\PROC_DCA_INJ.sql`, `PROC_DBE_INJ.sql` et `PROC_ORDOJC.sql` posent leurs numéros par `IDENTITY_INSERT` (clés IDENTITY de RCS-002 et
    PCOL-002), le type CJ et le cabinet CJDIV que la clé étrangère de `pcol.Audience` exige, et le greffier assermenté avec Id = IdV2 (REF-002).
  - **« Déjà facturée » ne lisait que `DMND_FACTURE`.** RIG_DEV : 45 des 2 305 MJUD validées depuis 2025 qui ont une facture (type F) gardent
    l'indicateur à 0 — ainsi D2534501988 (facture 25-087435 du 11/12/2025) de 487548 ; par l'indicateur seul, **47 des 611** lignes de la règle
    (SDCA 46 sur 604, SDBE 1 sur 7) étaient déjà facturées et le geste les aurait facturées une seconde fois. Facturée = l'indicateur **ou** une
    facture écrite pour la demande (`OrdonnancesPresidentV2.Facturee`, liste et contrôle du geste). Banc : `Apres\PROC_DCA_INJ.gestes` bloc 5 ter
    (1296047), rouge sur l'ancienne règle (« obtenu fait 200 · 1 ordonnance facturée »), vert après. Sur le jeu, 487548 (sa MJUD et sa facture
    copiées) n'est plus « à facturer » : `captures\mjud-dbe-a-facturer-avant.png` la montre en « Injonction émise ».
  - **Toute facture de la V3 levait sur une copie récente.** RIG_DEV porte depuis peu `FACTURE.FACTU_TYPE_PIECE` NOT NULL DEFAULT ('F')
    (1 680 856 factures, toutes F ; absente de la copie de dev du 04/12) ; la base V3 la reçoit sans son DEFAULT (aucun DEFAULT sur `v2.*`) et
    l'unique écriture de facture de la V3 (`EcritureFactures.FacturerDemandeAsync`) ne la donnait pas : « Cannot insert the value NULL into
    column 'FACTU_TYPE_PIECE' », erreur 500, rien d'écrit — `captures\mjud-dca-geste-erreur-type-piece.png`. Elle écrit maintenant 'F' quand la
    table porte la colonne. Seule colonne obligatoire neuve d'une table existante depuis le 04/12 (comparaison des deux bases V3).

  **Artefact du jeu, pas du code :** RIG_DEV vit pendant les 24 min de la copie. Sa demande CIJUD D2635600052 (08:25:48) est entrée dans la copie
  avec ses articles, mais le compteur des demandes du jour avait été copié avant elle : la première facturation DCA a reçu ce même numéro et a
  facturé les articles de la CIJUD (26-2, 26-14). Annulée dans la base du jeu (11 écritures), compteurs du jour portés au-delà de RIG_DEV
  (num.Compteur DMD et ARRD 2026/356 à 200), puis geste rejoué : c'est la facture V3-26-000002 du tableau.
- **Le geste mis en avant vaut pour la sélection.** Chaque geste de ces deux écrans vise un seul genre de ligne : le descripteur le déclare
  (`GroupesGestes`, `Pont\EcransGeneres\Surveiller.cs`), l'autre geste est grisé avec sa raison, et la barre met en avant le premier geste qui
  vaut pour les lignes cochées (`web\src\ecrans\formes\FormeFile.tsx`). Les écrans sans cette déclaration gardent leur règle (le premier
  geste) ; test `web\src\ecrans\formes\GestesParGroupe.test.tsx`, rouge avant (2 sur 4), et contrôle du descripteur dans `EcransGeneresCheck`.

**Reste, nommé :**
- l'ordonnance **rendue dans la MJUD** (famille B, 618) : décision, édition et facture, dans « Modifier une instance », une à une ;
- ~~l'édition de la facture DBE~~ **expliquée (lot 5, 22/12/2026)** : ni la date ni l'agent (le même jour, le même agent ont les deux). RIG_DEV,
  MJUD facturées depuis 2025 : la facture dont la demande porte SES articles a toujours FACT_3_IMP (DBE 155/155, DCA 1 465/1 465) ; celle qui
  ne reprend que des articles tarifés par une autre demande ne l'a presque jamais (DBE 2/300, DCA 2/332). Le geste et la fiche écrivent leurs
  articles sur la MJUD : l'édition qu'ils posent est la forme de RIG_DEV ;
- ~~un écart de la MJUD de la V3~~ **corrigé (lot 5)** : la fiche « Modifier une instance » (`EcrivainInstanceJudiciaire.cs`) écrivait « rôle nom
  courant » dans `FACTU_COMMENTAIRE` et ne posait pas l'édition. Elle met ce commentaire sur le premier article, laisse la facture sans commentaire
  (NULL, comme les 2 260 factures MJUD de RIG_DEV depuis 2025, tous types de rôle) et pose FACT_3_IMP par le code du geste par lot
  (`FacturationV2.EditionFactureInstanceAsync`) ; banc `Apres\PROC_MJUD.gestes` bloc 3, rouge avant ;
- le réglage d'édition LOT2_FACTURE de la base du banc n'avait pas sa liste (`PRMED_LISTE`, posé en colonnes par `PROC_CINS.sql`) : le jeu
  Apres/PROC_DCA_INJ la complète à la valeur de RIG_DEV ; `PROC_CINS.sql` reste à aligner.
