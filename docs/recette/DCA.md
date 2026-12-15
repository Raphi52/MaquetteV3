# Recette DCA — la journée d'un agent de greffe, RIG V3 posé à côté de RIG v2

Lot 64 du plan « RIG V3 : tout ce que les greffes faisaient dans leurs procs » (plan-0b5d53ce), joué le 12/12/2026 entre 01 h 45 et
02 h 30 sur le `main` local fb95e49e (lot 47 compris). Captures : `docs/recette/DCA/` ; paires RIG v2 / V3 : `docs/recette/DCA/paires/`.

## En bref

| # | Étape de la journée | Verdict | Ce qui manque pour « tenu » |
|---|---|---|---|
| 1 | Réclamation sur un dépôt | **tenu** | destinataire de la lettre à confirmer sur RIG_DEV (R1) |
| 2 | Dépôt papier facturé avec ses frais de réclamation | **tenu** | écran : frais postaux, date et n° d'encaissement, listes de clients (gêne) |
| 3 | Refus avec sa lettre, puis le dépôt qui reprend ses frais | **tenu** | frais du refus à confirmer sur RIG_DEV (R3) |
| 4 | Dépôt dématérialisé (DCADEMAT) | **sous le but** | client facturé (payeur du flux) ; pièces du flux non visibles |
| 5 | Lot de 3 dépôts dont 1 refusé en rouge | **tenu** | — (RIG v2 n'a pas de mode par lot) |
| 6 | Relance des comptes non déposés | **tenu** (geste) | critères « types de courrier », « délai suppl. », « forcer des dossiers » absents ; écriture à confirmer (R4) |
| 7 | Injonction | **tenu** (geste) | récapitulatif déposé dans Téléchargements au lieu de Word |
| 8 | Aperçu de la facture et des courriers | **sous le but** sur la copie de dev | les documents d'un dépôt fait par la V3 restent « à générer » (pas de service d'édition) |
| 9 | Tableau des éditions et ses destinataires | **sous le but** | imprimante, exemplaires, recto-verso, agrafage, papier, courriel, plusieurs destinataires |

Corrigé dans ce lot : (a) la date d'arrivée proposée d'un DCADEMAT (date du flux, comme RIG v2) ; (b) la date de validation, de
modification et l'agent des demandes de dépôt validées (socle `DepotsRcsV2`, vaut pour DCA, DAS, DBE). Preuve : banc rouge sans les
correctifs (4 échecs), vert avec ; `compiler.ps1` = 0 ; `EcransGeneresBaseCheck` et `EcransGeneresCheck` verts.

## Comment la journée a été jouée

- **L'appli** : l'exe construit dans la copie du lot (`bin\Debug\net10.0-windows\RigV3Desktop.exe`), sur le bureau caché
  `run-run-3122e7289c15-1`, réglages de l'accueil copiés (`RIGV3_ETAT`), agent **VALLIN** (un autre agent que celui de l'utilisateur),
  navigateur intégré dans son propre dossier. Chaque geste est fait dans l'écran (champs remplis, boutons cliqués), chaque écran capturé
  sur le bureau caché puis lu.
- **Le serveur** : un serveur V3 lancé pour la recette sur le port 5164 (pid 28500, puis 19696 avec le correctif 1, puis 15504 avec les
  deux), branché sur la copie de dev du 04/12/2026 (`rigv3_rep_RIGDEV_v3_20261204_110028` sur 127.0.0.1,14330) ; arrêté en fin de journée.
- **RIG v2 ne tourne pas sur ce poste** : pas de `C:\RIG`, et ses clés de registre pointent vers des bases de dev et de prod. Chaque
  écran RIG v2 est donc une **reconstitution** dessinée depuis ses formulaires (`*.Designer.cs` : positions, tailles, libellés), étiquetée
  comme telle sur l'image, avec le code qui fait foi cité. **La capture RIG v2 manque.**
- **Les données posées sur la copie de dev** (ce que les services de RIG v2 posent, que la V3 n'appelle pas), toutes dites ici :
  - un flux INPI en attente pour LET'S CO WORK (2024B00161) : demande DCADEMAT 7084304 (D2634699901) et flux 89221, recopiés du vrai
    flux 89220 de BELLOPTIQUE (le service INPI de RIG v2, `DematDCA`) ;
  - deux exercices non déposés, limite passée : 661297 (MLC Rénovation, clos le 31/03/2025) et 661298 (FUNBODYFIT GYM, clos le
    31/12/2024), comme le service de création des exercices de RIG v2 (`ServiceCreationExercicesActif`) ;
  - la relance 1 de FUNBODYFIT GYM (255357) rendue échue (limite avancée au 01/12/2026) pour simuler le délai passé ;
  - un président fictif « RECETTE Lot64 » (dirigeant 413932) sur FUNBODYFIT GYM, dont la copie ne garde aucun dirigeant.
- **RIG_DEV** : six requêtes en lecture seule envoyées au chef (conv-687) le 12/12, fichier
  `C:\Users\arthur.lepley\AppData\Local\Temp\lot64\requetes-rigdev-lot64.sql` (R1 à R6). En attendant ses lignes, la comparaison
  s'appuie sur les lignes RIG v2 déjà copiées dans la copie de dev (dépôts faits par RIG v2 avant le 04/12) et sur les lignes RIG_DEV
  lues par le chef pour le lot 47.
- **Tarifs** : la copie de dev a les tarifs DCA (43,84 € pour un dépôt simple, comme RIG v2) ; aucun 0 € n'est compté conforme.

---

## 1. Réclamation sur un dépôt — tenu

**Joué** : Comptes annuels › Un dossier › PLS-INFO (2023B02828), origine Guichet, clôture 31/12/2024, arrivée 12/12/2026 ; étape
Réclamation ou refus : Décision « Réclamer », code 9LIB, motif « Annexe des comptes annuels absente… » ; Vérifier puis Créer.

**V3** : `v3-01a-reclamation-saisie.png` (saisie), `v3-01b-reclamation-verifier.png`, `v3-01c-reclamation-editions-avant.png`
(tableau des éditions proposé : « Lettre de réclamation DCA · PLS-INFO · immédiate · non »), `v3-01d-reclamation-recap.png`
(« Réclamation … enregistrée pour PLS-INFO (2023 B 02828), demande D2634600003, motif 9LIB … ; frais à facturer avec le dépôt qui y
répondra »). La liste passe PLS-INFO en « Réclamation du 12/12/2026 ».

**RIG v2** : `v2-dca-saisie.png`, étape « Réclamation / Refus » (`OPE_EVT_ATTENDU.Designer.cs` : Évènement attendu, frais de
réclamation, montant ; `OPE_EVT_ATTENDU_DETAIL.Designer.cs` : traitement, état, réception) ; la décision vient du bouton RECLAMER de la
barre (`FORM_DCA.cs:32-58`). Lettre : `PROC_DCA.cs:1008-1037` (`LOT1_ARECLAREJ_6_IMP`, immédiate si `DCA_COURRIER_REFUS_DIFFERE` = 0,
adressée au client d'expédition). Paire : `paires/cote-a-cote-1.png`.

**Base** (demande 7084305) : état N, événement attendu PDCA 280226, motif 9LIB, réclamation à facturer 211 (N, LS), lettre
`ARECLAREJ_6_IMP` (impression 0). « Imprimer non » est conforme : RIG v2 recopie `PRMED_IMPRESSION` du paramètre d'édition
(`PROC_DCA.cs:1283-1285`), qui vaut 0 pour `LOT1_ARECLAREJ_6_IMP` sur la copie.

**Écarts** : le code du motif se tape (RIG v2 : liste des motifs) ; la lettre va à une adresse « libre » au nom de la société, quand la
seule lettre de réclamation faite par RIG v2 dans la copie (2016, 1419408) va à un client (2557410) — à confirmer par R1 ; message du
récapitulatif répété dans l'annonce dessous, « parvenir. ; » (double ponctuation).

## 2. Dépôt papier facturé avec ses frais de réclamation — tenu

**Joué** : la réponse à la réclamation : PLS-INFO, même exercice, « Date de réception » 12/12/2026 ; encaissement chèque (CH, titre
0001234, BNP, payeur PLS-INFO), « Éditer un reçu » coché ; Vérifier puis Créer.

**V3** : `v3-02a-depot-facturation.png`, `v3-02b-depot-encaissement.png` (9 articles proposés, « Ajout frais réclamation » coché
d'office), `v3-02c-depot-editions.png` (lettre d'envoi, facture, certificat à PLS-INFO en file AMIDCA ; bordereaux de numérisation et du
mandataire, documents internes), `v3-02d-depot-recap.png` (« Dépôt des comptes annuels B2026/004624 … facture n°V3-26-000087 de 45,10 €
TTC (dont TVA 2,44 €) … encaissement de 45,10 € (CH), son reçu dans la file des éditions … annonce BODACC C0331 à envoyer »).

**RIG v2** : `v2-dca-saisie.png`, étape Facturation (`OPE_FACTU_GESTCOM`, `OPE_FACTU_CLIEXPE`, `OPE_FACTU_ENCAISS` de
`Rig_Etape_Facture`) ; frais : `PROC_DCA.cs:1927-1936`, `FacturationDca.cs:444-477`. Paires : `paires/cote-a-cote-2.png`,
`paires/cote-a-cote-3.png`.

**Données comparées** (facture V3-26-000087 / facture RIG_DEV 26-019326 du 28/04/2026, réponse à réclamation, lue par le chef) :

| Article | V3 (HT / TTC) | RIG v2 26-019326 (HT / TTC) |
|---|---|---|
| 26-DCA (titre) | 0 / 0, « PLS-INFO - 31/12/2024 » | 0 / 0, « ATLAS VOIRON - 31/12/2025 » |
| 26-50 | 5,05 / 6,06 | 5,05 / 6,06 |
| 26-2 | 1,03 / 1,24 | 1,03 / 1,24 |
| 26-141 | 4,03 / 4,84 | 4,03 / 4,84 |
| 821 taxe INPI | 0 / 5,45 | 0 / 5,45 |
| 835 taxe BODACC | 0 / 25,00 | 0 / 25,00 |
| 801 lettre | 1,05 / 1,26 | 1,30 / 1,56 |
| 26-RCDCAREC (titre) | 0 / 0, « le 12/12/2026 » | 0 / 0, « le 28/04/2026 » |
| ↳ 26-1 | — | 1,03 / 1,24 |
| ↳ 801 | 1,05 / 1,26 | 1,30 / 1,56 |
| **Total** | **45,10 dont 2,44 TVA** | **46,94 dont 2,75 TVA** |

L'écart de 1,84 € vient des **tarifs, pas du code** (établi au lot 47) : la table des articles de RIG_DEV n'a plus la composition 26-1
sous 26-RCDCAREC ni le 801 à 1,30 €. Réclamation à facturer 211 marquée de la facture, état N, comme RIG v2 (26-019326 : N, LS ;
`ETP_EXERCICES.cs:684-697`). Éditions : reçu `LOT2_RECU`, lettre d'envoi, facture `FACT_3_IMP`, certificat `LOT2_CDCA_CERTIF_DEP` (file
AMIDCA), deux `CDCA_2_IMP`, Kbis `KBISXML_1_PDF` sans impression — l'ordre et les fichiers de RIG v2 (note du Brain « éditions et BODACC
posés par un DCA »). BODACC 746047 : C0331, annonce C, état 1, 25 EUR, catégorie DCA, clôture 31/12/2024 — l'en-tête des annonces RIG v2
de la copie (NVO RH 743937, BELLOPTIQUE 743989) à l'identique ; le détail XML a été comparé à RIG_DEV au lot 47 (44 colonnes sur 49
identiques, les 5 autres propres au dossier).

**Écarts** : RIG v2 a en plus « Ajout frais postaux », « Encaissé le », « N° encaissement », l'adresse du payeur, les références et
« À l'attention de » du client d'expédition, des listes avec « Rechercher » (client, payeur, mode de paiement), « Visualiser l'affaire
en cours » et « Visualiser le compte PC » ; la V3 tape des abrégés et des codes, et montre les articles en zone de texte. « Montant
encaissé » affiche « 0,00 € » quand il est vide (il vaut alors le total). Le récapitulatif colle les articles en un seul paragraphe et
écrit les dates en 2024-12-31 (lot 63).

## 3. Refus avec sa lettre, puis le dépôt qui reprend ses frais — tenu

**Joué** : Alfa Solutions (2023B02795), clôture 31/12/2024, « Refuser », motif 9LIB « Comptes non approuvés… » ; puis le dépôt des
mêmes comptes.

**V3** : `v3-03a-refus-editions.png` (« Courrier retour DCA · Alfa Solutions · immédiate · oui »), `v3-03b-refus-recap.png` (« Refus …
demande D2634600004 … non facturé (frais à facturer avec le dépôt suivant) ; éditions mises dans la file : Courrier retour DCA » ; la
ligne passe « Refusé » en rouge), `v3-03c-depot-apres-refus-facturation.png` (`26-RCDCARET` + `804` repris, « Ajout frais refus » coché
d'office), `v3-03d-depot-apres-refus-recap.png` (B2026/004625, facture V3-26-000088 de 50,02 € dont 3,26 €).

**RIG v2** : `v2-dca-saisie.png` ; lettre de refus `GetCodeEditionRefusDca` (`PROC_DCA.cs:949`, `PROC_DCA.cs:1198`) ; refus non facturé
quand `DCA_GENERE_FACTURE_REFUS` = 0 (réglage de la copie) ; pas de recommandé quand `DCA_LRAR_REFUS` = 0 ; frais repris au dépôt
suivant : 26-RCDCARET et la lettre `804` (`Outils\DLL\RigMetier\ActionRcs\ReclamationRefusAFacturer.cs:201`, `FacturationDca.cs:363`).
Paire : `paires/cote-a-cote-4.png`.

**Base** : demande 7084306 état O, refus à facturer 212 (O, LS) puis marqué V3-26-000088 ; lettre `ARECLARET_8_IMP` (impression 1).

**Écarts** : les factures RIG_DEV lues au lot 47 (26-015985, 26-018187) portent `26-1` + `801` sous `26-RCDCARET`, pas `804` : la V3
suit le code actuel de RIG v2 ; à confirmer sur une facture récente par R3.

## 4. Dépôt dématérialisé (DCADEMAT) — sous le but

**Joué** : LET'S CO WORK (2024B00161), origine « Dématérialisé (INPI, CREFO) » ; l'exercice est pré-rempli du flux ; Vérifier puis
Créer.

**V3** : `v3-00-liste-dca.png` (le flux « À enregistrer » en tête de liste), `v3-04a-dcademat-exercices.png` (clôture 31/12/2025 et
arrivée 11/12/2026 venues du flux — **après correctif** : avant, l'arrivée proposée était le 12/12, date du dernier dépôt du jour de
l'agent), `v3-04b-dcademat-pieces.png` (Bilan, Déclaration de confidentialité… en champs vides, « rien ne s'y saisit »),
`v3-04c-dcademat-facturation.png`, `v3-04d-dcademat-editions.png` (lettre d'envoi, facture, certificat, « Imprimer » non),
`v3-04e-dcademat-recap.png` (B2026/004626, « flux INPI_DCA validé », facture V3-26-000089 de 38,39 € dont 2,23 €).

**RIG v2** : `v2-dca-saisie.png` ; arrivée = date de création du flux (`OPE_ACTES.cs:74-77`) ; pièces : bouton VOIR « Visualiser les
pièces » (`FORM_DCA.cs:52-57`), contrôles `ETP_EXERCICES.cs:200-268` ; « Prochaine démat » (`FORM_DCA.cs:81-126`). Paire :
`paires/cote-a-cote-5.png`.

**Données comparées** au vrai DCADEMAT validé par RIG v2 le 02/12 (BELLOPTIQUE, demande 7080016, facture 26-022841, copiés de RIG_DEV) :
mêmes 6 articles (26-DCADEMAT, 26-50, 26-2, 26-141, 835, 801), **38,39 € dont 2,23 €, à l'identique** ; pas de taxe INPI 821 (demande
venue de l'INPI). Flux archivé (état 1), BODACC 746049 C0331 comme RIG v2.

**Écarts** :
- **Client facturé** : RIG v2 facture le payeur posé sur la demande à la réception du flux (`Edi\DLL\EdiMetier\EdiFluxGenerique\Dca\
  TraitementDepotDca.cs:177` : `DMND_ID_CLIENT_EXPEDITION` ; contrôle « Client d'expédition = client facturé »,
  `ControleValidationDca.cs:241`) avec la référence « BELLOPTIQUE - DDC 31122025 » ; la V3 facture la société (client divers créé du
  siège), sans référence (`Serveur\Socle\EcransGeneres\FacturationV2.cs:733-747` ne lit que le client du dernier dépôt facturé). Mon flux
  posé n'avait pas ce client ; la règle exacte de la validation est à confirmer par R6. L'agent peut saisir l'abrégé du payeur à la main.
- **Pièces du flux** : la V3 ne montre ni les fichiers du flux ni un moyen de les ouvrir ; l'étape « Pièces jointes » affiche quatre
  champs vides. RIG v2 les ouvre (VOIR) : l'agent ne peut pas vérifier le bilan avant de valider.
- Pas d'enchaînement « Prochaine démat » ; demande validée sans date de validation ni agent (**corrigé**, voir plus bas).

## 5. Lot de 3 dépôts dont 1 refusé en rouge — tenu

**Joué** : Par lot, exercice commun clos le 31/12/2024, arrivée 12/12/2026 ; trois lignes collées : 2023B02659 (UNIKTELECOM),
2023B02599 (numéro qui n'existe pas), 2023B02511 (CDS HABITAT) ; Vérifier, puis Valider le lot.

**V3** : `v3-05a-lot-vide.png`, `v3-05b-lot-verifier.png` (ligne 2 : le champ « Numéro de gestion » en rouge, « Aucun dossier RCS ne
porte le numéro « 2023B02599 » dans la base du greffe. » ; lignes 1 et 3 « Contrôles passés », 43,84 € dont 2,23 €),
`v3-05c-lot-valide.png` (« Valider le lot : 2 lignes écrites ; 1 ligne refusée, en rouge » ; B2026/004627 facture V3-26-000090,
B2026/004628 facture V3-26-000091).

**RIG v2** : pas de mode par lot dans PROC_DCA (un dépôt par validation) ; paire `paires/cote-a-cote-6.png`. Montants = facture RIG_DEV
26-022773 (dépôt simple de NVO RH : 43,84 € dont 2,23 €).

**Écarts** : l'annonce porte l'étiquette « Refus » alors que 2 lignes sur 3 sont écrites (cosmétique).

## 6. Relance des comptes non déposés — tenu (geste)

**Joué** : Relances comptes annuels ; « Saisies de l'action » : clôture du 01/01/2024 au 31/12/2025 ; les deux dossiers « À relancer »
cochés ; « Valider » dans la barre de sélection.

**V3** : `v3-06a-relances-liste.png` (avant les exercices posés : 0 à relancer sur 200), `v3-06b-relances-criteres.png`,
`v3-06c-relances-recherche.png`, `v3-06d-relances-a-relancer.png` (FUNBODYFIT GYM et MLC Rénovation « Relance 1 due »),
`v3-06e-relances-cochees.png` (« 2 sélectionnées · Valider »), `v3-06f-relances-faites.png` (« Relance 1 faite pour 2 dossiers : 2
courriers « Relance Greffe RG DCA SDCA » en file d'édition. Liste des dossiers relancés : « Liste dossiers 1ere relance DCA » (2
exercices) » ; limite au 12/01/2027).

**RIG v2** : `v2-relances.png` (PROC_RSURV : critères `OPE_CRITERES_RELANCES`, `OPE_EXERCICES` « Date de clôture du / Au »,
« Relancer les exercices précédant un exercice déposé », « Délai suppl. (jours) », `OPE_ENTREPRISE`, `OPE_TYPE_RELANCE` « Types de
courrier », `OPE_DOSSIER` « Nb. max. dossiers par surveillance », « Immat. du / au », « Forcer des dossiers hors sélection »). Pas de
question avant VALIDER dans RIG v2 non plus. Paire : `paires/cote-a-cote-8.png`.

**Base** : diligences SDCA 183735 et 183736 (état 1, relance 2), relances 255357 et 255358 (ordre 1, type S, limite 12/01/2027, non
facturées), exercices à l'état DCA 22 ; demande RSURV D2634600008 « Relance des DCA - 2 occurence(s) » ; deux courriers « Relance
Greffe RG DCA SDCA » (file AMIRCSRBE, code maquette vide) et la liste `LOT2_SDCA_1_LST_DOSS`. Aucune relance faite par RIG v2 dans la
copie pour comparer : R4.

**Écarts** : sans exercices non déposés (le service de création des exercices de RIG v2 ne tourne pas sur la copie), l'écran n'a rien
à relancer ; les 11 critères apparaissent deux fois (filtres texte « Critères », même pour les cases, et « Saisies de l'action ») ; la
clôture choisie ne filtre pas les 198 lignes déjà relancées ; critères RIG v2 absents : délai supplémentaire, types de courrier, nombre
maximal de dossiers, forcer des dossiers ; aucun tableau des courriers après le geste.

## 7. Injonction — tenu (geste)

**Joué** : Injonctions comptes annuels ; FUNBODYFIT GYM « 1 exercice à enjoindre · relance 1 échue » coché ; « Générer les injonctions »
sans saisie, puis avec cabinet 14/01/2027 CJDIV 09:30, CJ, NARDI, BERGER, date prévue 14/01/2027, type de cabinet à créer CX.

**V3** : `v3-07a-injonctions-liste.png`, `v3-07b-injonction-rouges.png` (« Date du cabinet » en rouge, « « Date du cabinet » est
obligatoire. »), `v3-07c-injonction-refus-dirigeant.png` (refus nommé : « aucun dirigeant représentant légal en fonction ; RIG v2 ne peut
pas créer l'intervenant de l'injonction »), `v3-07d-injonction-faite.png` (« 1 injonction pour 1 dossier, rôle 2026OP01725 · cabinet CX
du 14/01/2027 à 09:30 (créé) · ordonnance « Ord. injonction DCA V2 » en file d'édition. Récapitulatif des injonctions enregistré sur le
poste. »).

**RIG v2** : `v2-injonctions.png` (PROC_ISURV, `OPE_CABINET_INJONCTION`, `OPE_DECISION_JUDICIAIRE` : Juge, Greffier, Date prévue,
« Date limite pour déposer » — montrée seulement si `DelaiInjonction` vaut DTLIMIT ; CLASSI sur RIG_DEV, donc absente à bon droit,
`InjonctionsIsurv.cs:23-24`). Après VALIDER : « Traitements effectués » (`PROC_ISURV.cs:781`) et le récapitulatif ouvert dans Word
(`PROC_ISURV.cs:838-839`). Paire : `paires/cote-a-cote-9.png`.

**Base** : demande ISURV D2634600011, demande OPE D2634600012 (catégorie 1424, « Le PRESIDENT DU TRIBUNAL DE COMMERCE DE GRENOBLE # la SAS
FUNBODYFIT GYM »), ordonnance `G38DCAINJFORD`, relance IDCA d'ordre 2, exercice à l'état DCA 44. À comparer à RIG_DEV : R5.

**Écarts** : le récapitulatif (RTF) est téléchargé en silence dans le dossier Téléchargements du poste, avec la bulle de téléchargement
du navigateur intégré par-dessus l'appli (RIG v2 l'ouvre dans Word) — `Serveur\Socle\EcransGeneres\EcrivainInjonctionsComptesAnnuels.cs:112` ;
cabinet, juge, greffier, type de classement se tapent (RIG v2 : listes) ; le badge « Critères 8 » compte les saisies de l'action.

## 8. Aperçu de la facture et des courriers — sous le but sur la copie de dev

**Joué** : une ligne de la liste rouvre le tableau des éditions de sa demande ; « Visualiser ».

**V3** : `v3-02d-depot-recap.png` et les récapitulatifs des étapes 1 à 5 : les documents des dépôts faits par la V3 restent « à générer —
pas encore produit » ; `v3-08a-editions-belloptique.png` puis `v3-08b-apercu-facture-v2.png` : la facture 26-022841 produite par RIG v2
s'ouvre en PDF dans l'appli (« ND KANEDANIAN Jean-Christophe », « BELLOPTIQUE - DDC 31122025 ») ; `v3-08c-editions-cpm.png`,
`v3-08d-apercu-certificat-message.png`, `v3-08d-apercu-certificat-word.png` : le certificat de dépôt (.doc) de CPM - CARRIERE DU PONT
MASSETTE s'ouvre dans Word (« CERTIFICAT DE DEPOT DES COMPTES ANNUELS … Fait à Grenoble, le 21/09/2026 »).

**RIG v2** : `Outils\DLL\RigTools\DOCUMENT\Document.cs:555-565` (PDF ou Word). Paire : `paires/cote-a-cote-10.png`.

**Écarts** : sur la copie de dev, aucun service d'édition de RIG v2 ne produit les documents posés par la V3 : l'aperçu d'un document
V3 n'est pas démontrable ici (environnement) ; le Word s'ouvre en mode modifiable ; sous le tableau rouvert reste le message du dépôt
précédent (`web\src\ecrans\formes\FormeSaisie.tsx:207` ne remet pas l'annonce à zéro) ; la liste « Saisies du greffe » n'a pas de
recherche (200 lignes sur 853) : un dépôt plus ancien ne s'y rouvre pas.

## 9. Tableau des éditions et ses destinataires — sous le but

**V3** : `v3-01c`, `v3-02c`, `v3-03a`, `v3-04d` (colonnes Document, Destinataire, Envoi, Imprimer ; « Retirer », « Ajouter une ligne »).

**RIG v2** : `v2-dca-tableau-editions.png` — `Outils\DLL\RigTableauEditionLot2\TableauEditionLot2.cs:26-47, 292-317` : arbre demande →
document → destinataire, réglages par ligne (imprimante, exemplaires, imprimer, afficher avant impression, recto-verso, agrafage, type de
papier, file différée, par courriel), menu « Ajouter un destinataire », « Créer un destinataire », « Répercuter le paramétrage sur tous
les documents », pièces numérisées. Paire : `paires/cote-a-cote-7.png`.

**Écarts** : un seul destinataire par document ; ni imprimante, ni exemplaires, ni afficher avant impression, ni recto-verso, agrafage,
type de papier, ni envoi par courriel ; cellules en zones de texte et boutons gris d'origine (`web\src\ecrans\formes\ListeEditable.tsx:30-75`).

---

## Corrigé dans ce lot

1. **Date d'arrivée d'un DCADEMAT** — `Serveur\Socle\EcransGeneres\EcrivainComptesAnnuels.cs` (PropositionsAsync, et le message du champ
   rouge) : en dématérialisé, la V3 propose la date de création du flux qui attend (`DMTDCA_DATE_CREATION`), comme RIG v2
   (`OPE_ACTES.cs:74-77`) ; au guichet, rien ne change. Vu dans l'appli : 12/12 avant, 11/12 après (`v3-04a`).
2. **Date de validation des demandes de dépôt** — `Serveur\Socle\EcransGeneres\DepotsRcsV2.cs` (EcrireAsync) : la demande validée reçoit
   `DMND_DATE_VALIDATION`, `DMND_DATE_MODIFICATION` (si la colonne existe) et, pour une demande de flux, l'agent. Avant : D2634600003 et
   D2634699901 sans date de validation, et la liste affichait « déposé le 11/12/2026 » pour un dépôt du 12/12. Les 723 DCA validés de la
   copie de RIG_DEV ont tous cette date ; les refusés et réclamés n'en ont pas, comme la V3. Vu après relance du serveur sur ce code :
   dépôt B2026/004629 de MXB Motocycles (D2634600013, facture V3-26-000092 de 43,84 €, `v3-09-depot-date-validation.png`), validation et
   modification au 12/12/2026 02:35:00, agent « Eric VALLIN ». Les dépôts joués plus tôt dans la journée, avant ce correctif, restent sans
   date de validation sur la copie.
3. **Banc** — `tests\EcransGeneresBaseCheck\Jeux\PROC_DCA.gestes` (bloc 46b et contrôle du bloc 47) et `PROC_DCA.sql` (date de création
   du flux de KAPPA). Sans les correctifs : ROUGE, 4 échecs sur ces lignes (proposition « 2026-11-20 » au lieu de « 2026-11-05 »,
   « sans validation|sans agent ») ; avec : VERT.

## Écarts classés par gravité

**Bloque l'agent**
1. DCADEMAT : les pièces du flux (bilan, déclaration de confidentialité) ne se voient pas dans la V3 ; RIG v2 les ouvre (VOIR,
   `FORM_DCA.cs:52-57`). `Pont\EcransGeneres\FonctionsRetrouvees.cs:53`, `EcrivainComptesAnnuels.cs` (PiecesLues).
2. Tableau des éditions : un seul destinataire par document, ni imprimante ni exemplaires ; RIG v2 ajoute ou crée des destinataires et
   règle l'impression (`TableauEditionLot2.cs:292-317`). `Pont\EcransGeneres\FonctionsRetrouvees.cs:66-67`, `web\src\ecrans\formes\ListeEditable.tsx`.
3. Aperçu des documents posés par la V3 impossible sans le service d'édition de RIG v2 (environnement de la copie de dev ; à prouver
   sur un poste où ce service tourne).

**Gêne**
4. DCADEMAT facturé à la société au lieu du payeur du flux, sans référence « … - DDC … » (`FacturationV2.cs:733-747` ; RIG v2
   `TraitementDepotDca.cs:177`, facture 26-022841) — à confirmer par R6.
5. Aucun exercice existant n'est montré (RIG v2 : grilles des exercices non déposés et déposés, `ultDataGridViewExercices.cs:206-234`) ;
   dérogation, non-approbation, date de relance, montant facturé invisibles. `FonctionsRetrouvees.cs:50`.
6. Facturation : « Ajout frais postaux », « Encaissé le », « N° encaissement », adresse du payeur, références du client d'expédition
   absents ; client, payeur et mode de paiement tapés sans liste ni recherche ; articles en zone de texte. `FonctionsRetrouvees.cs:57-61`.
7. Relances : critères « Délai suppl. », « Types de courrier », « Nb max. dossiers », « Forcer des dossiers » absents ; critères en double ;
   la clôture ne filtre pas les lignes relancées. `Pont\EcransGeneres\Surveiller.cs:345-352`.
8. Injonction : récapitulatif téléchargé dans Téléchargements, bulle du navigateur par-dessus l'appli (`EcrivainInjonctionsComptesAnnuels.cs:112`) ;
   cabinet, juge, greffier tapés. `Surveiller.cs:404-405`.
9. Liste « Saisies du greffe » sans recherche (200 premières lignes) : un dépôt ancien ne se rouvre pas. `web\src\ecrans\formes\FormeSaisie.tsx:197-209`.
10. Code du motif de réclamation ou de refus tapé (RIG v2 : liste). `FonctionsRetrouvees.cs:72` (lot 63).
11. Échap ferme l'onglet : une saisie DCA en cours se perd sans question. `web\src\plan\clavier.ts:31-39`.
12. Relance et injonction : aucun tableau des courriers produits sous le message (décision du lot 8 : une File montre `ResultatGeste.Editions`).
13. Lettre de réclamation adressée en « libre » à la société et non à un client (à confirmer par R1).

**Cosmétique**
14. Chaque étape porte un long paragraphe de développeur (« comme RIG v2 », codes 21-RCDCARET…) que l'agent n'a pas dans RIG v2.
   `FonctionsRetrouvees.cs:48-71`.
15. Récapitulatif : articles collés en un paragraphe, dates en 2024-12-31, message répété dessous, « . ; » (lot 63).
16. « Montant encaissé » affiche 0,00 € vide.
17. Lot : étiquette « Refus » sur un lot à moitié écrit.
18. Badge « Critères 8 » des injonctions qui compte les saisies de l'action.
19. `DMND_NOM_UTILISATEUR` écrit « Eric VALLIN » ; RIG v2 écrit « PCALASSEUR/alasseur » (`Serveur\Socle\EcransGeneres\CreationV2.cs:411`,
   convention de tout le socle).

## À confirmer sur RIG_DEV (requêtes envoyées au chef le 12/12)

R1 destinataire des lettres de réclamation ; R2 lettres de refus ; R3 frais d'un refus repris au dépôt suivant (804 ou 26-1 + 801) ;
R4 courriers de relance SDCA (code maquette, file) ; R5 ordonnance d'injonction ; R6 client et références d'un DCADEMAT validé.
Fichier : `C:\Users\arthur.lepley\AppData\Local\Temp\lot64\requetes-rigdev-lot64.sql`.

## Numéros créés sur la copie de dev par cette journée

Demandes D2634600003 (PLS-INFO, réclamation puis dépôt B2026/004624, facture V3-26-000087), D2634600004 (Alfa Solutions, refus),
D2634600005 (Alfa Solutions, dépôt B2026/004625, V3-26-000088), D2634699901 (LET'S CO WORK, DCADEMAT B2026/004626, V3-26-000089),
D2634600006 et D2634600007 (lot : B2026/004627 V3-26-000090, B2026/004628 V3-26-000091), D2634600008 (RSURV) et ses courriers,
D2634600011 (ISURV) et D2634600012 (OPE, rôle 2026OP01725), D2634600013 (MXB Motocycles, dépôt B2026/004629, V3-26-000092).
