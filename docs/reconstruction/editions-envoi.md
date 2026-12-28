<!-- fix-ok: notice écrite en plusieurs temps (résultats de la suite complète .\tests.ps1, longue d'environ 1 h 20, ajoutés après coup ; renommage EnvoiDocument -> EnvoiParCourriel, cause mesurée : CS0104 dans CommandesWebCheck) -->
# Envoyer un document produit par courriel, relancer les envois en échec (SED-008)

Lot 14 du plan-78e3a1ea (« Reconstruction de RIG — phase 3 », fil chef conv-892), 21/12/2026. Story SED-008 de
`R\carnet\socle-editions.json` : envoyer un document produit par courriel et relancer les envois en échec, sur le moteur commun du lot 1 et les
courriels du greffe de SOC-006 (`Serveur\Socle\Courriels`, canal simulé hors production).

> **Le carnet n'est pas sur ce poste** (décision du chef : ne plus le chercher). Les critères cités par les bancs (`SED-008 CA01` à `CA11`)
> sont numérotés d'après le comportement de RIG v2 décrit ici : **à recaler sur les CAxx du carnet**, et la mesure
> `avancement_carnet.py --fichier socle-editions.json --reste` reste à jouer sur un poste qui a le carnet.

**Avant ce lot**, la V3 préparait les courriels des documents (la file `v2.DEMANDE_EDITION_EMAIL`, écrite par les Commandes web,
`EnvoisCommandesWeb.DemanderAsync`) et attendait que RIG v2 les envoie (`EditionLot2EmettreMails`). **La V3 les envoie maintenant elle-même**,
relance ceux qui ont échoué, et l'écran « Documents produits » montre où en est le courriel de chaque document.

## Le canal simulé (développement)

Hors production (`Courriels:Production` faux, le défaut), **aucun courriel ne quitte le poste** : la règle de SOC-006
(`OptionsCourriels.Decider`) range chaque courriel dans la **boîte de dépôt** (`Courriels:Depot`, un fichier `.eml` par envoi, qu'on ouvre avec
n'importe quel logiciel de messagerie). Le **document** suit la même règle : RIG v2 ne joint pas le PDF, il le publie et met son **lien** dans le
courriel (`EmailEnvoye._getLienHttp`) ; hors production, la V3 le publie dans un dossier du poste (`EnvoiDocuments:Liens`, par défaut
`%TEMP%\RigV3\liens`) et le lien est l'adresse de ce fichier (`file:///…`), qu'on ouvre depuis le `.eml`. En production, la règle de RIG v2 : le
paramètre `LIEN_PIECE_JOINTE_MAIL_GREFFE` (le partage et l'adresse web, `commun.RIG_PARAMETRE`) ; absent, l'envoi échoue avec le message de
RIG v2. **Tout le reste est réel** : la file, les règles, le document produit par le moteur commun, la trace, le journal.

## Ce qui existe maintenant

| Couche | Fichier | Rôle |
| --- | --- | --- |
| Contrat | `Contrats\Socle\EnvoiDocuments.cs` | `RoutesEnvoiDocuments` (envoyer, relancer, annuler, passer la file ; fonction V2 `POOL_EDIT`), `EnvoiParCourriel`, `PassageEnvoi`, `EtatsCourrielDocument`, `CourrielDuDocument`, `MessagesEnvoiDocuments` (ceux de RIG v2 au mot près) |
| | `Contrats\Socle\EditionsSuivi.cs` | `DocumentProduit.Courriel` : l'état du courriel de chaque document et le motif de ses trois gestes |
| Base | `Base\migrations\SED-008_envois-documents.sql` | `sed.CourrielDocument` : chaque envoi d'un document, le courriel parti (`soc.CourrielEnvoye`) et l'édition (voir « Écarts ») |
| Serveur | `Serveur\Socle\EnvoiDocuments\ModuleEnvoiDocuments.cs` | les quatre routes (`{greffe}`, agent admis, base du catalogue, `ServiceDroits.VerifierAsync(POOL_EDIT)`) ; `PassageEnvoiDocuments`, le passage de la file à intervalle |
| | `EnvoiDesDocuments.cs` | **le service** : les trois gestes, le passage de la file, l'envoi d'un groupe et son enregistrement, au journal (`JournalGestes.EcrireAsync`, famille `demande`) dans la transaction du geste |
| | `FileCourriels.cs` | la file : lectures et écritures de `v2.DEMANDE_EDITION_EMAIL` (une colonne absente vaut null), la file à envoyer, la relance automatique, « même message » |
| | `ReglesEnvoi.cs` | les règles, une seule fois : motifs des trois gestes (l'écran grise un bouton pour le motif même du geste), listes de diffusion, adresses, signature ; `CourrielsDesDocuments` pour la liste |
| | `PublicationDocuments.cs` | le lien du document (simulé hors production) et `OptionsEnvoiDocuments` |
| | `Serveur\Socle\Courriels\ServiceCourriels.cs` | `EnvoyerDocumentsAsync` : le courriel d'une ligne de la file (objet, texte, adresses déjà fixés), habillage du greffe, liens, remise ou boîte de dépôt, trace, `soc.CourrielEnvoye` — les étapes 3 et 4 de SOC-006, sans copie |
| | `Serveur\Socle\Courriels\GestionCourriels.cs` | `ReglesCourriels.EstAdresse` : l'expression d'adresse de RIG v2, déjà là, rendue lisible à l'envoi |
| | `Serveur\Socle\Editions\Suivi\LectureDocumentsProduits.cs` | la liste « Documents produits » porte le courriel de chaque document |
| Pont | `Pont\EcranDocumentsProduits.cs` | trois actions de plus : `courriel-envoyer`, `courriel-relancer` (avec l'adresse saisie), `courriel-annuler` |
| Écran | `web\src\ecrans\EcranDocumentsProduits.tsx` | colonne « Courriel » (envoyé le…, en erreur et pourquoi, en file, annulé) ; sous le document choisi : l'état, l'adresse du destinataire, « Envoyer par courriel », « Relancer l'envoi », « Annuler l'envoi » (avec la question de RIG v2), chacun grisé avec le motif du serveur |
| Bancs | `tests\EditionsEnvoiCheck` (`.\tests.ps1 EditionsEnvoi`), `web\src\ecrans\EcranDocumentsProduits.test.tsx` | un contrôle par critère |

**Rien n'est dupliqué** : le courriel part par le socle de SOC-006 (`ServiceCourriels`, même remise, même trace, même `soc.CourrielEnvoye`) ;
le document est celui que le **moteur commun du lot 1** a produit et rangé dans `v2.GED_RIG` (règle 8 du plan), lu comme partout
(`FichierGed`) ; la file est celle de RIG v2 que la V3 écrit déjà ; les modèles et listes de diffusion sont ceux de la Messagerie
(`soc.ModeleMessage`, `soc.ListeDiffusion`) ; l'écran est « Documents produits » du lot 12 (la reprise de la File des éditions de RIG v2, où
ces trois gestes vivaient : `OPE_POOL`).

### Pour les autres lots

| Besoin | Point d'entrée |
| --- | --- |
| Préparer le courriel d'un document que votre geste pose | une ligne `v2.DEMANDE_EDITION_EMAIL` dans votre transaction (comme `EnvoisCommandesWeb.DemanderAsync`) : le passage de la file l'enverra |
| Envoyer maintenant le document d'une édition produite | `EnvoiDesDocuments.EnvoyerAsync(cn, greffe, agent, new EnvoiParCourriel(id, adresse), maintenant, ct)` ou la route `RoutesEnvoiDocuments.Envoyer` |
| Envoyer les pièces d'un dossier depuis sa page | `SortiePieces.PreparerAsync` puis `PartirAsync`, route `RoutesSortiePieces.Envoyer` : un courriel par destinataire (`EnvoiDesDocuments.EnvoyerEnsembleAsync`) ; les variables du modèle (« $$NomAffaireJud ») remplies ou retirées, `VariablesCourriel` |
| Passer la file d'un greffe | `EnvoiDesDocuments.PasserAsync(greffe, maintenant, ct)` ou la route `RoutesEnvoiDocuments.Passage` ; à intervalle : `EnvoiDocuments:IntervalleMinutes` (5 par défaut en production, 0 ailleurs) |
| Savoir où en est le courriel d'un document | `DocumentProduit.Courriel` (liste « Documents produits ») |

## Les règles de RIG v2 reprises

Sources (`D:\RigApplication\Source`) : `Outils\Exe\Batch\EditionLot2EmettreMails\Mail.cs` (le passage de la file), `Outils\DLL\RigMetier\Edition\
DemandeEditionEmail.cs` (la file, la relance, l'envoi, l'annulation), `Outils\DLL\RigMetier\Mail\EmailEnvoye.cs` (le lien), `Outils\DLL\RigMetier\
Mail\EmailModel.cs` (la signature), `RIG\EXE\Accueil\PROC_PoolEdition\OPE_POOL.cs` (les gestes de la File des éditions),
`Outils\Exe\Batch\EditionLot2EnvoieMail\EditionLot2EnvoieMail.cs` (l'ancien envoi édition par édition, pour la phase EZ).

| Critère | Ce qui est vérifié | Source RIG v2 | Banc |
| --- | --- | --- | --- |
| SED-008 CA01 | « Envoyer par courriel » : le courriel part par le canal simulé (un `.eml`), au modèle de l'édition — objet et texte de l'édition sinon du modèle, signature active du modèle, expéditeur et copie cachée du modèle — au destinataire de l'édition ; son lien mène au PDF produit par le moteur commun | `CreateDemandeEditionEmail` :242-269, `EnvoyerMail` :629-647, `CorpsAvecSignature` :131-147 | `EditionsEnvoiCheck` |
| SED-008 CA02 | après l'envoi : ligne datée sans erreur, l'édition n'attend plus d'envoi (`DMNED_ENVOI_PAR_MAIL = 0`), lien édition ↔ courriel (`sed.CourrielDocument`), la trace cite l'édition à chaque étape, geste au journal | `ValiderEnvoiMail` :659-673, `Mail.cs` :147-185 | `EditionsEnvoiCheck` |
| SED-008 CA03 | refus au mot près, rien d'écrit ni d'envoyé : document non produit, sans modèle, modèle inconnu (« Le modèle d'email X n'existe pas »), sans adresse, édition inconnue | `EditionLot2EnvoieMail.EnvoyerMail` :103-108 | `EditionsEnvoiCheck` |
| SED-008 CA04 | un code de liste de diffusion est remplacé par ses adresses si la liste est active et judiciaire, retiré sinon ; une adresse mal formée ensuite : « Adresse(s) mail invalide(s) : … », rien ne part | `RemplacerListesDiffusions` :675-718, `EnvoyerMail` :595-617 | `EditionsEnvoiCheck` |
| SED-008 CA05 | le canal en panne : rien ne part, la ligne garde l'erreur (« Envoie Mail : … »), pas datée, l'édition garde sa phase, la trace dit l'erreur, l'accueil compte l'envoi en erreur (alerte 252) — **contre-épreuve** | `Mail.cs` :226-262, `EnvoyerMail` :643-646 | `EditionsEnvoiCheck` |
| SED-008 CA06 | « Relancer l'envoi » : seulement un courriel en erreur, non annulé, au document produit ; l'adresse corrigée, contrôlée avant toute écriture, remplace celle de la ligne et de l'édition ; l'édition sort de l'erreur (EZ → E) ; le courriel repart **maintenant** ; au journal ; l'alerte d'accueil retombe | `OPE_POOL` :281-305, :721-811, `_RetirerPhaseErreur` :944-952 | `EditionsEnvoiCheck` |
| SED-008 CA07 | la relance automatique : un envoi en erreur de moins de `NB_JOUR_RETRY_ENVOI_MAIL` jours, jamais parti, non annulé, remis en file au plus `NB_RETRY_ENVOI_MAIL` + 1 fois par jour, une heure au moins entre deux, compteur remis à zéro un jour après ; sans les paramètres, éteinte | `NouvelEnvoiMailEnErreur` :483-510, `Mail.cs` :17-34, :75 | `EditionsEnvoiCheck` |
| SED-008 CA08 | la file n'envoie que les courriels jamais partis, sans erreur, non annulés, préparés depuis plus de 5 minutes, dont l'édition est en P ou E ; 500 au plus par passage | `GetListeEmailsNonEnvoyes` :293-320, `Mail.cs` :95 | `EditionsEnvoiCheck` |
| SED-008 CA09 | un courriel par groupe (destinataires, copie, objet, texte identiques), ses documents réunis, un document identique joint une fois ; chaque ligne datée | `Mail.cs` :96-133 | `EditionsEnvoiCheck` |
| SED-008 CA10 | « Annuler l'envoi » tant qu'il n'est pas parti (en file ou en erreur), après la question de RIG v2 ; date et auteur ; refus « déjà parti », « déjà annulé », « aucun courriel » ; l'autre édition du même courriel est signalée ; un annulé ne repart plus (ni relance de l'agent, ni relance automatique, ni file) | `AnnulerEnvoi` :394-415, `GetListeMemeMessage` :355-374, `OPE_POOL` :681-719 | `EditionsEnvoiCheck` ; vitest |
| SED-008 CA11 | sans `POOL_EDIT`, les quatre routes rendent 403, rien n'est écrit ni envoyé ; l'écran lit par son pont l'état du courriel de chaque document et le motif de chaque geste grisé, et un geste du pont part au serveur | `RigConsoleAccueil.cs` :35, `OPE_POOL.GetItem` :195-252 | `EditionsEnvoiCheck` ; vitest |

## Preuves (21/12/2026)

- `.\tests.ps1 EditionsEnvoi` : **14 contrôles, 0 échec, code 0** (bases jetables, vrai serveur en mémoire, documents produits par le moteur
  commun depuis une maquette du banc, courriels rangés par le canal simulé dans un dossier jetable, `.eml` relus, PDF du lien relus par PdfPig).
- **Contre-épreuve rouge** : l'échec enregistré comme un succès (`EnregistrerAsync` qui date la ligne même quand rien n'est parti) →
  **code 1, 5 échecs** (SED-008 CA04, CA05, CA06 ×2, CA11). Fichier restauré (comparé à sa sauvegarde : identique).
- `web\src\ecrans\EcranDocumentsProduits.test.tsx` : **10 tests verts** (dont SED-008 CA10 et CA11) ; `.\tests.ps1 EditionsSuivi` (lot 12,
  dont la liste porte maintenant le courriel) **25/25, code 0** ; `.\tests.ps1 SocleCourriels` **code 0**.
- `.\compiler.ps1` → **code 0** (application, serveur, écrans React), rejoué après les dernières retouches.
- `.\tests.ps1` complet (107 bancs, 4 916 s, sur la copie du lot) : **15 rouges**. 14 sont ceux que le lot 13 a nommés sur ce même commit
  (`ActualitesCheck`, `CouvertureV2Check` 3, `EchangesCheck`, `EcransMainBaseCheck` 9, `EditionsCheck`, `GedCheck`, `NumerotationSeriesCheck`,
  `OngletsCheck`, `ParcoursCompletCheck` 27 — sa ligne `PROC_DOCUMENTS_PRODUITS` verte, les 27 rouges hors du lot : écrans Expresso, commandes
  web, ouverture de dossier, aide, touches, SOC-001 CA08 —, `SaisieCheck`, `SimuEdiCheck`, `SocleIdentiteCheck`, `SoclePassageCheck`,
  `SocleSupervisionCheck`) ; `AnalyseDcaJarvitelCheck`, instable chez le lot 13, est vert ici. Le 15e, **`CommandesWebCheck`, venait de ce
  lot** : le corps des gestes s'appelait `EnvoiDocument`, nom déjà pris par `RigV3.Contrats.EcransMain.EnvoiDocument` (error CS0104 à la
  compilation du banc, que `compiler.ps1` ne compile pas) ; renommé `EnvoiParCourriel`, puis **`CommandesWebCheck` vert, `EditionsEnvoiCheck`
  14/14 et `compiler.ps1` code 0**, rejoués. `EditionsEnvoiCheck`, `EditionsSuiviCheck`, `EditionsImpressionCheck`, `EditionsMoteurCheck`,
  `SocleCourrielsCheck`, `WebVitest`, `EcransGeneresBaseCheck` verts dans la suite complète.
- **À l'écran**, application et serveur construits depuis la copie du lot (`verifier-copie.ps1`), bureau caché, agent `adminjouguet` (porteur de
  `POOL_EDIT`, pas l'agent de l'utilisateur), branchés sur une **copie jetable** des trois bases de dev (sauvegarde `COPY_ONLY` puis restauration,
  catalogue de la copie pointé sur elle, supprimées ensuite ; la base partagée n'a rien reçu : 0 ligne de courriel, 0 geste « Documents
  produits », 0 adresse changée). Écran « Documents produits » :
  - la facture n° 4451126 (AACE, PDF produit) : « Envoyer par courriel » → « Le courriel de « Facture » est parti à
    comptable.lot14@etude.example (hors production : rangé dans la boîte de dépôt, …\depot\809d26ff….eml). », colonne Courriel « Envoyé le
    21/12/2026 04:33 à comptable.lot14@etude.example » ; le `.eml` : expéditeur et copie cachée du modèle « CA » résolus par `INFO_GREFFE`, le
    lien du PDF publié dans `liens\20261221\` ;
  - la facture n° 4451176 (SELAS ABAD&VILLEMAGNE), le canal en panne : « n'est pas parti : Envoie Mail : Cannot create '…\depot' because a file
    or directory with the same name already exists. », colonne « En erreur : … », « Relancer » et « Annuler » actifs, « Envoyer » grisé ; une
    adresse corrigée mal saisie → « Refus : Adresse(s) mail invalide(s) : … », rien d'écrit ; le canal réparé et l'adresse corrigée,
    « Relancer l'envoi » → « Le courriel de « Facture » est parti à cabinet.corrige@etude.example (…ab9179e4….eml). », « Envoyé le 21/12/2026
    04:34 » ; en base, l'adresse reportée sur l'édition, `sed.CourrielDocument` et le journal (« a créé », puis « a modifié ») ;
  - le même parcours **en sombre** (thème Abysses) sur la facture n° 4450989 : échec puis relance réussie (« Envoyé le 21/12/2026 04:38 à
    greffe.sombre@etude.example ») ;
  - un défaut réel des données vu en chemin : l'ordonnance n° 4454788 n'a que sa référence dans la GED de la copie (ni archive ni PDF) →
    « En erreur : Le fichier n'a pas été trouvé. Edition : 4454788 », le message de RIG v2 (`GetPieceJointe`) ; c'est la règle, pas un défaut.
  - Deux retouches faites après ce parcours : le double point final du message d'échec, l'ancien compte rendu qui restait sous un autre document
    choisi (prouvées par la capture en sombre et par vitest).
  Captures (copiées de `%TEMP%\lot14\` au lot 27) : [`lot14-facture-envoyee-clair.png`](captures/lot14-facture-envoyee-clair.png),
  [`lot14-echec-clair.png`](captures/lot14-echec-clair.png), [`lot14-relance-refusee.png`](captures/lot14-relance-refusee.png),
  [`lot14-relance-reussie-clair.png`](captures/lot14-relance-reussie-clair.png), [`lot14-echec-sombre.png`](captures/lot14-echec-sombre.png),
  [`lot14-relance-reussie-sombre.png`](captures/lot14-relance-reussie-sombre.png), [`lot14-envoye-clair.png`](captures/lot14-envoye-clair.png) (le fichier absent).

## Écarts nommés (codé comme RIG v2, à valider)

| Écart | Pourquoi |
| --- | --- |
| Le courriel et le document sont **simulés** hors production (boîte de dépôt, lien vers un fichier du poste) | règle de SOC-006 : aucun vrai courriel hors production ; le partage web de `LIEN_PIECE_JOINTE_MAIL_GREFFE` n'est pas joignable depuis ce poste |
| « Relancer l'envoi » **envoie aussitôt** | RIG v2 corrige la ligne et la laisse au passage suivant de son traitement ; l'agent voit ici le résultat de son geste |
| « Envoyer par courriel » existe pour **tout document produit** qui a un modèle de courriel (une nouvelle ligne si le dernier courriel est parti ou annulé) | la File des éditions de RIG v2 ne renvoie qu'un courriel en erreur ; « Renvoyer par mail » des demandes (`OPE_RESULTATS`) renvoie, lui, à volonté ; un courriel en file part maintenant, sans attendre son groupe |
| Les renvois **par destinataire** (`DEMANDE_EDITION_EMAIL_RETRY`) ne sont ni écrits ni lus ; la correction d'un courriel ne se propage pas aux autres éditions du même groupe | la V3 envoie un courriel à tous ses destinataires d'un coup ; l'annulation signale les autres éditions du même message, comme RIG v2 |
| La relance automatique compte l'heure en **durée** (une heure écoulée) | RIG v2 lit `TimeSpan.Hours` (la composante, 0 à 23) : une relance à 25 h d'écart serait refusée la première heure de chaque jour ; et `RETRY > nbRetry` laisse `nbRetry + 1` essais par jour (gardé tel quel) |
| Sans `NB_RETRY_ENVOI_MAIL` ou `NB_JOUR_RETRY_ENVOI_MAIL`, la relance automatique est **éteinte**, la file passe quand même | RIG v2 lève une exception et n'envoie rien pour ce greffe ; la base V3 de dev n'a aucun `RIG_PARAMETRE` |
| Le courriel **trop ancien** (`DELAI_ENVOI_MAIL_HOTLINE`, envoyé à la hotline au lieu du destinataire) n'est pas repris par ce lot | choix du lot, à valider : le paramètre n'est pas dans la base V3 de dev, et RIG v2 ne l'applique que s'il existe |
| Le lien porte « Lien n°1 », pas le libellé du document (`LIBELLE_LIEN_MAIL_ACTIF`) | le rendu de SOC-006 nomme ses liens ainsi ; à reprendre avec le réglage |
| Un document qui n'est pas un PDF ne part pas (« … seul un PDF part par courriel ») | RIG v2 demande le PDF au service de fichiers, qui convertit un Word ; la V3 n'a pas de conversion (le moteur commun produit des PDF) |
| Les `$$tags` d'une signature ne sont pas remplis | la V3 n'a pas le moteur de tags de RIG v2 sur la racine de l'édition ; la signature part telle qu'écrite |
| Le lien édition ↔ courriel est dans **`sed.CourrielDocument`**, pas dans `DMNED_ID_EMAIL_ENVOYE` ni `DEMANDE_EDITION_EMAIL_HISTO` | ces colonnes désignent une ligne d'`EMAIL_ENVOYE` de RIG v2 ; y écrire un identifiant de `soc.CourrielEnvoye` ferait lire à « Courriels envoyés » le courriel d'un autre |
| Un échec ne passe pas l'édition en **EZ** et n'écrit pas à la hotline | comme `EditionLot2EmettreMails` (la phase EZ et la hotline sont de l'ancien `EditionLot2EnvoieMail`) ; l'alerte d'accueil 252 compte l'envoi en erreur |
| Le passage automatique est **éteint hors production** (`EnvoiDocuments:IntervalleMinutes` = 0) | un poste de développement n'envoie un document que si un agent le demande ou si l'on lance un passage (route `Passage`) |
| Coexistence | la recopie V3 → V2 ne porte pas `v2.DEMANDE_EDITION_EMAIL` (décision du lot 10) : en coexistence, RIG v2 et la V3 envoient chacun la file de leur propre base ; à trancher au passage d'un greffe |
| Heure des gestes (envoyer, relancer, annuler, passer la file) : l'heure du greffe (`HorlogeGreffe.MaintenantAsync` : `TimeProvider` du serveur lu au fuseau de sa fiche du catalogue ; SED-015 CA05, lot 35), plus `DateTime.Now` du serveur | un greffe sans fuseau au catalogue est refusé (409, `HorlogeGreffe.SansHeure`) ; le passage à intervalle (`PassageEnvoiDocuments`) date chaque greffe à son heure et saute, avec une ligne au journal du serveur, un greffe sans fuseau |
| Ce qui ne se fait pas depuis ce poste | la mesure `avancement_carnet.py` (carnet absent) ; un envoi réel par le serveur de messagerie et la publication sur le partage web d'Amitel |

## Au modèle neuf (lot 33, 22/12/2026)

`SED-008_envois-documents.sql` est jouée, donc figée : `Base\migrations\SED-900_regles-modele.sql` passe `sed.CourrielDocument` aux règles
du modèle neuf (`docs\reconstruction\modele-v3\regles.md`, R1 et R4), lignes en place gardées : `EnvoyeLe` `datetime` → `datetime2(3)`,
`Agent` `varchar(80)` → `nvarchar(80)`, et la clé étrangère vers `soc.CourrielEnvoye` reçoit son index (`IX_CourrielDocument_IdCourriel`).
Code inchangé : `EnvoiDesDocuments` écrit ce lien par `AddWithValue` (texte en `nvarchar` ; l'instant au 1/300 s comme avant, aucune
requête ne compare `EnvoyeLe`). Preuves : `.\tests.ps1 ModeleV3Check` vert, plus aucun écart `sed`/`tra` (rouge sans la migration :
38 types, 2 index) ; `.\tests.ps1 EditionsEnvoiCheck` vert.
