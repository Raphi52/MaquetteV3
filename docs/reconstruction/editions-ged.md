<!-- fix-ok: notice écrite en plusieurs temps (preuves de la suite complète .\tests.ps1, longue d'environ 1 h 30, puis l'effet constaté de cette suite sur les bases de dev partagées, ajoutés après coup) ; pas un correctif -->
# La GED du greffe : ranger, retrouver, classer, lier, diffuser, contrôler (SED-009, SED-010, SED-011)

Lot 15 du plan-78e3a1ea (« Reconstruction de RIG — phase 3 », fil chef conv-892), 21/12/2026. Stories SED-009 (ranger chaque document produit
ou reçu dans la GED du greffe et le retrouver), SED-010 (classer, lier et diffuser les documents d'une affaire judiciaire) et SED-011
(contrôler que les documents rangés dans le stockage documentaire sont présents et lisibles) de `R\carnet\socle-editions.json`.

> **Le carnet n'est pas sur ce poste** (décision du chef : ne plus le chercher). Les critères cités par le banc (`SED-009 CA01` à `CA05`,
> `SED-010 CA01` à `CA05`, `SED-011 CA01` à `CA04`) sont numérotés d'après le comportement de RIG v2 décrit ici : **à recaler sur les CAxx du
> carnet**, et la mesure `avancement_carnet.py --fichier socle-editions.json --reste` reste à jouer sur un poste qui a le carnet.

## Où vit la GED maintenant

**Avant ce lot**, les écrans GED de la V3 lisaient l'index de la GED judiciaire de RIG v2 (`v2.VIDIGED_INDEX`), mais le **fichier** de chaque
document était dans VidiGED, les bases à part de RIG v2 (`commun.VIDIGED_BASE`), absentes de la V3 : rien ne s'ouvrait, rien ne se liait, le
« Contrôle des scans » ne pouvait rien contrôler. Les documents que le moteur commun du lot 1 produit allaient dans `v2.GED_RIG` sans être
rattachés à une affaire.

**La GED vit maintenant dans la base V3 du greffe** :

| Quoi | Où | Pourquoi là |
| --- | --- | --- |
| Le **fichier** | `v2.GED_RIG` (l'archive ZIP de RIG v2) | le moteur commun y écrit déjà chaque PDF ; toutes les lectures de la V3 l'y prennent (`FichierGed`) ; c'est la table que la reprise de RIG v2 apporte |
| Le **rangement** | `sed.DocumentGed` (`Base\migrations\SED-009_ged-greffe.sql`) | l'affaire (quel que soit son domaine : instance, PC, prévention, mesure, audience, dossier RCS), l'origine (produit, reçu, repris), la colonne et la ligne qui le référencent, l'**empreinte SHA-256** de l'archive rangée — sans elle, « lisible » ne veut pas dire « intact » |
| Le **classement judiciaire** | `v2.VIDIGED_INDEX`, `VIDIGED_DJ`, `VIDIGED_HISTO` | les tables de RIG v2, reprises telles quelles : nature, état, liens aux décisions, historique |
| Le **contrôle** | `sed.ControleGed`, `sed.AnomalieGed` | chaque contrôle, sa tranche et ses anomalies nommées |

**Chaque document du moteur commun s'y range**, dans la transaction qui le produit (`MoteurEditions.ProduireUneAsync` appelle
`GedGreffe.RangerProduitAsync`) : son affaire est l'entité source de l'édition ; une affaire judiciaire le classe aussi dans la GED judiciaire
(nature par défaut du greffe, « Validé », historique « Insertion »).

## Ce qui existe maintenant

| Couche | Fichier | Rôle |
| --- | --- | --- |
| Contrat | `Contrats\Socle\Ged.cs` | `RoutesGed` (documents, fichier, dépôt, décisions, liens, diffusions, modèles, contrôle, reprise ; fonctions V2 `GEDMOD`, `GED_LIER_DJ`, `GEDJUD_EDITION`, `PROC_CONTROLE_VIDIGED`), `EntitesGed`, `OriginesGed`, `DocumentGed`, `FichierGedLu`, `DepotDocumentGed`, `DecisionGed`, `LiensDocumentGed`, `DiffusionGed`, `ModeleCourrielGed`, `AnomaliesGed`, `ControleGedLu` |
| | `Contrats\EcransMain\LectureGedJud.cs` | `DocumentGedLu` porte son numéro dans la GED (`Document`), s'il est encore dans VidiGED, le code de son entité et de sa nature ; « Modifier le document » a la nature (`SectionNature`, `Nature`, route `Natures`) |
| Base | `Base\migrations\SED-009_ged-greffe.sql` | `sed.DocumentGed`, `sed.ControleGed`, `sed.AnomalieGed`, famille du journal `document-ged` |
| Serveur | `Serveur\Socle\Ged\GedGreffe.cs` | **ranger** (produit, reçu), **retrouver** (par affaire, numéro d'affaire, source, numéro), **ouvrir** un fichier, **reprendre** la GED de RIG v2 |
| | `Serveur\Socle\Ged\ClasseurJudiciaire.cs` | **lier** un document aux décisions de son affaire, **diffuser** par courriel, les modèles de courriel |
| | `Serveur\Socle\Ged\ControleStockage.cs` | **la règle** présent / intact / lisible (`Examiner`, suivie aussi à l'ouverture d'un document), le contrôle par tranches, le dernier contrôle |
| | `Serveur\Socle\Ged\ModuleGed.cs` | les routes (`{greffe}`, agent admis, base du catalogue, `ServiceDroits.VerifierAsync` de la fonction V2 de chaque geste, une transaction et le journal par geste) |
| | `Serveur\Socle\EcransMain\EcritureGedJud.cs`, `LectureGedJud.cs`, `ModuleGedJud.cs` | « Modifier le document » classe aussi la **nature** ; la liste porte le rangement de chaque document |
| | `Serveur\Socle\Editions\MoteurEditions.cs` | une ligne : le document produit est rangé |
| Pont | `Pont\EcranGedJud.cs` | `Ouvrir`, `Natures`, `Decisions`, `Lier`, `Diffuser`, `Modeles`, `Deposer` ; `Modifier` prend la nature |
| | `Pont\EcranControleVidiged.cs` | `Stockage`, `Controler` (Poursuivre / Reprendre de zéro), `ReprendreGed` |
| Écrans | `web\src\ecrans\EcranGedJud.tsx` | « Afficher le document » l'ouvre dans la visionneuse des documents produits ; « Lier à une décision » (cases des décisions de l'affaire) ; « Envoyer par e-mail » (modèle, destinataires, objet, texte) ; « Insérer un document » (un fichier reçu dans la GED de l'affaire) ; la nature dans « Modifier le document » |
| | `web\src\ecrans\EcranControleVidiged.tsx` | bloc « Stockage des documents de RIG v3 » : le dernier contrôle, « Poursuivre le contrôle », « Reprendre le contrôle de zéro », « Reprendre la GED de RIG v2 », les anomalies |
| Banc | `tests\EditionsGedCheck` (`.\tests.ps1 EditionsGed`) | un contrôle par critère |

### Pour les autres lots

| Besoin | Point d'entrée |
| --- | --- |
| Un document produit par le moteur commun | rien à faire : il est rangé avec l'affaire de l'édition |
| Ranger un document reçu pour une affaire | `GedGreffe.DeposerAsync(geste, new DepotDocumentGed(type, id, nom, contenu, libellé, nature), ct)` ou la route `RoutesGed.Deposer` |
| Ranger un fichier qu'un geste vient d'écrire dans `v2.GED_RIG` | `GedGreffe.RangerAsync(geste, numéro, libellé, pages, origine, référence, idSource, type, idEntité, date, ct)` |
| Les documents d'une affaire | `GedGreffe.DocumentsAsync(cn, new Criteres(type, id, numéroAffaire, référence, source, numéro), plafond, ct)` ou `RoutesGed.Documents` |
| Lire un fichier de la GED | `GedGreffe.FichierAsync(cn, numéro, ct)` : présent, intact et lisible, ou son motif |

## Les règles de RIG v2 reprises

Sources (`D:\RigApplication\Source`) : `RIG\DLL\Processus\PROC_GEDJUD\PROC_GED_MODIF\ETP_GED_MODIF\ETP_GED_MODIF.cs` (ajout et modification d'un
document), `PROC_GED_LIER_DJ\PROC_GED_LIER_DJ.cs` et `ETP_DJ_LINK_DOC\OPE_DJ_LINK_DOC.cs` (lier), `PROC_GEDJUD_EDITION\OPE_GED_EDITION.cs`
(envoyer par e-mail), `Outils\DLL\RigMetier\Edition\DemandeEditionEmail.cs` (le courriel d'une édition), `RIG\DLL\Processus\PROC_CONTROLE_VIDIGED\PROC`
(contrôle des scans), `Outils\DLL\RigMetier\JUDICIAIRE\ProcedureCollective.cs` et `Prevention.cs` (entités jointes).

| Critère | Ce qui est vérifié | Source RIG v2 | Banc |
| --- | --- | --- | --- |
| SED-009 CA01 | un document produit par le moteur commun est rangé dans la même transaction : origine, édition qui le référence, affaire (entité source), pages, taille et empreinte SHA-256 de l'archive, agent ; un document d'un dossier RCS hors GED judiciaire ; une production refusée ne range rien | `GedRig.CreateGedRig`, `PlugIn_G_FUSION_RIG` (moteur du lot 1) | `EditionsGedCheck` |
| SED-009 CA02 | retrouver par affaire (type et id, ou numéro de rôle, de PC, de gestion), par la ligne qui le référence ; les plus récents d'abord ; le fichier relu octet pour octet ; numéro inconnu : 404 | `OPE_RECHERCHE_DOC` (entités, `:417-487`) | `EditionsGedCheck` |
| SED-009 CA03 | ranger un document reçu (archive ZIP dans `GED_RIG`, rangement « RECU », index judiciaire avec la nature choisie ou celle du greffe, origine `GEDJUDInsertionManuelle`, historique « Insertion », journal) ; refus au mot près, rien d'écrit : vide, type non accepté, contenu qui n'est pas du type annoncé, affaire ou type d'affaire inconnus, nature hors liste | `ETP_GED_MODIF.cs:168`, `:452-463`, `:535-536`, `:592` | `EditionsGedCheck` |
| SED-009 CA04 | reprendre la GED de RIG v2 : le document de chaque édition (avec son affaire et son empreinte ; une archive partie dans VidiGED garde sa base et son GUID), chaque index judiciaire (sa copie dans la base s'il en a une, sinon « dans VidiGED »), une fois, un GUID indexé deux fois rangé une fois ; rejouée, rien | `GedRig.CreateGedRigFromVidiged` | `EditionsGedCheck` |
| SED-009 CA05 | sans `GEDMOD`, ranger un document reçu rend 403, rien d'écrit ; lire reste ouvert à l'agent admis | `PROC_GED_MODIF.Designer.cs:45` | `EditionsGedCheck` |
| SED-010 CA01 | un document produit pour une PC entre dans la GED judiciaire (entité, nature par défaut, « Validé », origine, pages, taille, dossier VidiGED du greffe, historique « Insertion ») ; l'écran le liste dans l'affaire et l'ouvre (le PDF produit, octet pour octet) | `ETP_GED_MODIF.cs:168`, `:592` | `EditionsGedCheck` |
| SED-010 CA02 | classer : la nature (« Nature doc GED ») de la liste `NATURE_DOC`, refusée hors liste ; historique « Modification(s) - Nature » | `ETP_GED_MODIF.cs:457-460`, `OPE_GESTION_DOC_GED.Designer.cs:101` | `EditionsGedCheck` |
| SED-010 CA03 | lier : les décisions de l'instance, de la PC (ses instances, celles de sa PC principale et de ses PC jointes), des préventions jointes, de l'instance d'une mesure ; le document lié prend le rang suivant parmi les documents de la décision ; délier renumérote ; refus : décision hors affaire, aucun changement, « Il n'y a aucune décision judicaire pour lier le document. » | `PROC_GED_LIER_DJ.cs:24-75`, `OPE_DJ_LINK_DOC.cs:129-196`, `:236-271` | `EditionsGedCheck` |
| SED-010 CA04 | diffuser : une copie du fichier (même empreinte, son numéro), une édition d'émission simple par destinataire (sans impression, par courriel, émise, entité source, modèle), son courriel préparé (objet et texte saisis, type et copie du modèle) ; le passage de la file (lot 14) les envoie ; refus au mot près : « Un mail est requis », « Ce destinataire ne dispose pas d'adresse mail », « Le mail : 'x' est incorrect », liste de plus de 2 000 caractères, sans modèle (pas d'expéditeur), modèle inconnu, document resté dans VidiGED | `OPE_GED_EDITION.cs:64-67`, `:312-397`, `:399-432`, `:482-581` ; `DemandeEditionEmail.cs:242-269` | `EditionsGedCheck` |
| SED-010 CA05 | sans `GED_LIER_DJ` ni `GEDJUD_EDITION`, lier et diffuser rendent 403, rien d'écrit | `PROC_GED_LIER_DJ.Designer.cs:41`, `PROC_GEDJUD_EDITION.Designer.cs:46` | `EditionsGedCheck` |
| SED-011 CA01 | le contrôle relit chaque document rangé : présents, présents et lisibles, enregistré (`sed.ControleGed`) et au journal ; un document lisible n'est jamais signalé | `ControleVidigedTraitement.cs` | `EditionsGedCheck` |
| SED-011 CA02 | les anomalies nommées : **altéré** (archive changée depuis son rangement, empreinte différente — **contre-épreuve**), absent (la référence seule), illisible (un « PDF » qui n'en est pas un), encore dans VidiGED (sa base, son GUID) ; la même règle à l'ouverture d'un document | `CONTROLE_VIDIGED` (une ligne par document en défaut) | `EditionsGedCheck` |
| SED-011 CA03 | par tranches : « Poursuivre » reprend après le dernier document contrôlé, plus rien de neuf : refusé ; « Reprendre de zéro » repart du premier | `InitialiserTraitement :146-200`, `OPE_CRITERES.cs:194-203` | `EditionsGedCheck` |
| SED-011 CA04 | l'écran lit par son pont le dernier contrôle et ses anomalies, et le lance ; sans `PROC_CONTROLE_VIDIGED`, contrôler, reprendre et lire rendent 403 | `PROC_CONTROLE_VIDIGED_PROC.Designer.cs:42` | `EditionsGedCheck` |

## Preuves (21/12/2026)

- `.\tests.ps1 EditionsGed` : **31 contrôles, 0 échec, code 0** (bases jetables, vrai serveur en mémoire, documents produits par le moteur commun
  depuis une maquette du banc, ponts des deux écrans joués contre le même serveur, courriels de la diffusion envoyés par le passage de la file du
  lot 14 dans une boîte de dépôt jetable : 2 `.eml`, expéditeur du modèle). Rejoué vert dans la suite complète.
- **Contre-épreuve rouge** : la comparaison d'empreinte retirée de `ControleStockage.Examiner` → **code 1, 4 échecs** (SED-011 CA01, CA02 ×2,
  CA04 : l'archive changée n'est plus « altérée », ni au contrôle ni à l'ouverture). Fichier restauré (comparé à sa sauvegarde : identique).
- Garde du doublon : un GUID indexé deux fois dans la GED judiciaire est rangé une fois (SED-009 CA04) ; sans le dédoublonnage, la reprise
  échouerait sur `UQ_DocumentGed_Numero`. RIG_DEV n'en a aucun (lu le 21/12/2026).
- `web\src\ecrans\EcranGedJud.test.tsx`, `EcranControleVidiged.test.tsx`, `regles.test.ts`, `plan\PanneauxVues.test.tsx` : **43 tests verts** ;
  `.\tests.ps1 WebVitest` : **2 169 tests verts, code 0**.
- `.\compiler.ps1` → **code 0** (application, serveur, écrans React).
- `.\tests.ps1` complet (108 bancs, 5 281 s, sur la copie du lot) : **15 rouges**, dont **2 venaient de ce lot et sont corrigés puis rejoués** :
  `CouvertureV2Check` (4e échec : `dependances-v2.md` n'inventoriait pas `Contrats/Socle/Ged.cs`, `Serveur/Socle/Ged/ControleStockage.cs`,
  `Serveur/Socle/Ged/GedGreffe.cs`, qui nomment VidiGED dans un message ; inventoriés « couvert », le banc revient à ses 3 échecs d'avant ce plan)
  et `WebVitest` (le tableau des anomalies sans cases, règle `regles.test.ts` ; deux appels nouveaux du pont absents du faux pont de
  `PanneauxVues.test.tsx` ; corrigés, 2 169 verts). Les **13 autres** sont ceux que le lot 14 a nommés sur ce même commit, avec les mêmes nombres
  d'échecs : `ActualitesCheck`, `CouvertureV2Check` 3, `EchangesCheck`, `EcransMainBaseCheck` 9 (commandes web), `EditionsCheck`, `GedCheck`,
  `NumerotationSeriesCheck`, `OngletsCheck`, `ParcoursCompletCheck` 27 (ses lignes `PROC_GEDJUD` et `PROC_CONTROLE_VIDIGED` vertes), `SaisieCheck`,
  `SimuEdiCheck`, `SocleIdentiteCheck`, `SoclePassageCheck`, `SocleSupervisionCheck`. Les bancs qui produisent par le moteur commun
  (`EditionsMoteurCheck`, `EditionsSuiviCheck`, `EditionsEnvoiCheck`, `EditionsImpressionCheck`, `TransverseCourriersCheck`,
  `TransverseRecommandesCheck`, `TransverseArriveesCheck`, `PlanTravailCheck`, `EcransGeneresBaseCheck`) restent verts.
- **À l'écran**, application et serveur construits depuis la copie du lot (`verifier-copie.ps1`), bureau caché, agent `adminjouguet` (pas
  l'agent de l'utilisateur), branchés sur une **copie jetable** des trois bases de dev (sauvegarde `COPY_ONLY` puis restauration `lot15_*`,
  catalogue de la copie pointé sur elle ; dans cette copie, le rôle `ADMJUD` reçoit les fonctions de la GED et une édition « Certificat de
  faillite » est copiée d'une édition PROC_COLL existante ; bases supprimées ensuite, aucune ligne écrite dans les bases partagées). **À savoir** :
  la suite complète `.\tests.ps1`, elle, joue toute migration nouvelle sur les bases de dev **partagées** : le banc `AnalyseDcaStockageCheck`
  applique tout le dossier des migrations à la copie de dev du poste, base V3 et base commune (`tests\AnalyseDcaStockageCheck\Program.cs:198-202`) ;
  SED-008 y est passée de même pendant la suite du lot 14. SED-009 y est jouée depuis le 21/12/2026 à 07:07 (journal `rigv3.Migration`,
  empreinte `befe53e2…`, tables vides). Elle est donc figée : la corriger demande une migration nouvelle. Le parcours à l'écran :
  - le moteur commun produit le certificat de faillite de la PC **2025RJ0445** (SARL Bellevision, maquette réelle `3801_CERT_FAILLITE`) :
    « 1 document produit. » ; il est **rangé** (`sed.DocumentGed` : PRODUIT, PROCEDURE_COLLECTIVE 27791, 1 page) et classé dans la GED judiciaire
    (nature par défaut du greffe « Assignation », « Validé », origine `RIGv3Edition`) ;
  - écran « GED judiciaire » filtré sur 2025RJ0445 : les **deux documents de l'affaire** (le certificat produit et un compte rendu de fin de
    mission numérisé de RIG v2) ; « Afficher le document » ouvre le **PDF produit** dans la visionneuse (une page, logo du greffe de Grenoble) ;
  - écran « Contrôle des scans », bloc « Stockage des documents de RIG v3 » : « 1 document(s) rangé(s) dans la GED du greffe, jamais
    contrôlés. » ; « Reprendre la GED de RIG v2 » → « 4663 document(s) de RIG v2 rangé(s) dans la GED de RIG v3 (2903 d'éditions, 1760 de la GED
    judiciaire). » ; « Poursuivre le contrôle » → « 2000 document(s) contrôlé(s) : 26 présent(s) et lisible(s), 1974 anomalie(s). D'autres
    documents restent à contrôler » ; les anomalies listées (« Dans VidiGED ») ; en base, le certificat produit sans anomalie, le contrôle au journal
    (« a créé le contrôle du stockage des documents », famille `document-ged`).
  - Un fait des données vu en chemin : dans la copie de RIG_DEV, 2 592 des 2 827 documents d'éditions de `GED_RIG` n'ont plus que leur GUID
    VidiGED, **sans nom de base** (`GDRG_BASE_VIDIGED` vide) : le contrôle les nomme « base inconnue ». C'est la donnée, pas un défaut.
  Captures (copiées de `%TEMP%\lot15\captures\` au lot 27) : [`lot15-gedjud1.png`](captures/lot15-gedjud1.png) (la liste, le certificat
  en tête), [`lot15-gedjud2.png`](captures/lot15-gedjud2.png) (l'affaire 2025RJ0445), [`lot15-gedjud3-ouvert.png`](captures/lot15-gedjud3-ouvert.png)
  (le PDF ouvert), [`lot15-controle1.png`](captures/lot15-controle1.png), [`lot15-controle2-reprise.png`](captures/lot15-controle2-reprise.png),
  [`lot15-controle3-anomalies.png`](captures/lot15-controle3-anomalies.png). Non fait : les
  captures en sombre (les deux écrans existaient déjà ; le thème n'est pas touché).

## Écarts nommés (codé comme RIG v2, à valider)

| Écart | Pourquoi |
| --- | --- |
| Le fichier d'un document reçu va dans `v2.GED_RIG`, pas dans VidiGED (`RigVidiged.ArchiverDocument`, `ETP_GED_MODIF.cs:540-545`) | VidiGED n'existe pas dans la V3 : la GED est dans la base du greffe |
| Un document **produit** pour une affaire judiciaire entre dans la GED judiciaire dès sa production (origine `RIGv3Edition`, valeur de la V3) | RIG v2 ne l'y met qu'une fois archivé ou numérisé ; la V3 garde le fichier dans sa base, il n'y a pas d'étape d'archivage |
| L'état d'un document classé par la V3 est « Validé » | tous les documents de la GED judiciaire de RIG_DEV le sont (1 747 sur 1 761, les 14 autres rejetés, lu le 21/12/2026) ; RIG v2 le fait choisir à l'ajout |
| Le libellé d'un document reçu est celui que l'agent donne (le nom du fichier sinon) | RIG v2 le reconstruit : numéro - nature - déposant - date (`ETP_GED_MODIF.cs:465-473`) ; le déposant n'est pas repris |
| L'empreinte couvre l'**archive** rangée (`GDRG_FICHIER`), pas le fichier décompressé | elle se calcule en SQL pour la reprise de millions de lignes (`HASHBYTES`) comme en C# ; c'est l'octet stocké qu'on veut savoir intact |
| La diffusion ne crée pas la demande par entité que RIG v2 crée puis clôture (`OPE_GED_EDITION.cs:487-506`) | la trace est le journal des gestes, comme les registres judiciaires (`EditionsV2.DemandeEditionAsync` sans demande) |
| L'édition diffusée est **émise** (E) et son courriel préparé dans `v2.DEMANDE_EDITION_EMAIL` | RIG v2 la pose en G et son tableau des éditions l'émet ; la file des courriels du lot 14 n'envoie que P ou E |
| La diffusion exige un **modèle de courriel** | sans modèle, le courriel n'a pas d'expéditeur et son envoi échouerait (« Certains champs nécessaires à l'envoi du mail ne sont pas renseignés. », mesuré par le banc) : la V3 le dit avant d'écrire ; RIG v2 l'aurait dit à l'envoi |
| Les destinataires de la diffusion sont **saisis** | RIG v2 propose aussi juges, mandataires, parties, experts, institutionnels, listes de distribution de l'affaire et le destinataire par défaut du modèle ; la copie conforme (`MAIL_TYPE_COPIE`) n'est pas reprise |
| Une **prévention** ne lie ses documents qu'aux décisions des instances de ses préventions **jointes** | c'est ce que fait RIG v2 (`ListePreventionsJointes`, `Prevention.cs:1748-1756`) : les instances de la prévention elle-même ne sont pas proposées — **à valider avec le métier** (probable oubli de RIG v2) |
| Lier ne gère pas les liens vers un document **supprimé ou renumérisé** (`VIDIGED_INDEX_SUPPR`, `OPE_DJ_LINK_DOC.cs:76-96`) | la V3 n'écrit pas encore `VIDIGED_INDEX_SUPPR` ; un lien vers un document disparu n'est pas proposé |
| Le contrôle porte sur **chaque document rangé** (présent, intact, lisible) | RIG v2 cherche les documents de VidiGED qu'aucune ligne de RIG ne référence (orphelins) ; sans VidiGED, la V3 contrôle ce que la story demande |
| Une page ne pivote pas depuis la GED | la visionneuse le dit ; la rotation écrit dans le PDF (lot 12, « Documents produits ») et la GED garde le document tel qu'il a été rangé |
| Coexistence | la recopie V3 → V2 ne porte ni `sed.*` ni `v2.VIDIGED_*` ni `v2.GED_RIG` (décision du lot 10) : en coexistence, un document rangé, classé ou lié par la V3 n'atteint pas RIG v2 |
| Heure des gestes : l'heure du greffe (`HorlogeGreffe.MaintenantAsync` : `TimeProvider` du serveur lu au fuseau de sa fiche du catalogue ; SED-015 CA05, lot 35), plus `DateTime.Now` du serveur | comme les autres routes du plan ; un greffe sans fuseau au catalogue est refusé (409, `HorlogeGreffe.SansHeure`) |
| Ce qui ne se fait pas depuis ce poste | la mesure `avancement_carnet.py` (carnet absent) ; la reprise des **fichiers** encore dans VidiGED (ses bases et ses supports ne sont pas joignables d'ici : la reprise les range « dans VidiGED » et le contrôle les nomme) |

## Au modèle neuf (lot 33, 22/12/2026)

`SED-009_ged-greffe.sql` est jouée, donc figée : `Base\migrations\SED-900_regles-modele.sql` passe `sed.DocumentGed` (9 colonnes),
`sed.ControleGed` (2) et `sed.AnomalieGed` (2) aux règles du modèle neuf (`docs\reconstruction\modele-v3\regles.md`, R1) : `varchar(n)` →
`nvarchar(n)`, `datetime` → `datetime2(3)`, lignes en place gardées. `UQ_DocumentGed_Numero`, `IX_DocumentGed_Entite`,
`IX_DocumentGed_Source`, `CK_DocumentGed_Origine` et `CK_AnomalieGed_Nature` sont défaits puis refaits sous le même nom.
Code suivi : le contrôle du stockage (`Serveur\Socle\Ged\ControleStockage.cs`) cherche le fichier par `CONVERT(varchar(50), d.Numero)`.
Mesuré sur le SQL de dev : comparé tel quel, le numéro `nvarchar` fait convertir `GDRG_NUM_DOCUMENT` (`varchar`) et parcourir toute
`v2.GED_RIG` pour chaque document (« Clustered Index Scan ») ; converti, il se cherche par la clé (« Seek »). Les autres jointures
cherchent dans `sed.DocumentGed` et gardent son index. Preuves : `.\tests.ps1 ModeleV3Check` vert ; `.\tests.ps1 EditionsGedCheck` vert
(SED-011 CA01 : 8 documents présents retrouvés dans `v2.GED_RIG`).
