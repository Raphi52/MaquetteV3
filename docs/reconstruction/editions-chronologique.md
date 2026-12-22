# Le registre chronologique certifié sans trou (SED-018) et les lettres à facturer gardées jusqu'à leur facture (SED-017)

Lot 16 du plan-78e3a1ea (« Reconstruction de RIG — phase 3 », fil chef conv-892), 21/12/2026. Stories SED-017 (garder les lettres de
réclamation et de refus à facturer jusqu'à leur facture) et SED-018 (certifier le registre chronologique sans laisser de trou entre deux
éditions) de `R\carnet\socle-editions.json`.

> **Le carnet n'est pas sur ce poste** (décision du chef : ne plus le chercher ; `C:\Users\raphael.vilain\Documents\Autowin\refonte-rig`
> absent, vérifié le 21/12/2026). Les critères cités par le banc (`SED-017 CA01` à `CA03`, `SED-018 CA01` à `CA07`) sont numérotés d'après le
> comportement de RIG v2 décrit ici : **à recaler sur les CAxx du carnet**, et la mesure `avancement_carnet.py --fichier socle-editions.json
> --reste` reste à jouer sur un poste qui a le carnet. Ce qui en tient lieu ici : chaque critère est cité par un contrôle de
> `tests\EditionsChronologiqueCheck` (`grep -rhoE "SED-01[78] CA[0-9]{2}" tests` : SED-017 CA01 à CA03, SED-018 CA01 à CA07).

## SED-018 — le registre chronologique certifié

### Ce que fait RIG v2

Le processus **REGR** (« Edition - Registres du RCS », `PROCESSUS_ET_FONCTIONALITE` de RIG_DEV : 878 demandes depuis 2025) édite le
registre chronologique certifié par ses ULT VB6 (`D:\RigApplication\Source\VB6\Bin Ult\ULT_EHEURTIER\ULT_EHEURTIER_SURV`) :

| Source | Règle |
| --- | --- |
| `ULT_1CCREGCHRO.cls` | la période proposée : de la plus ancienne formalité non certifiée à aujourd'hui, jours ouvrés |
| `ULT_GCREG_OK.cls` | le nombre de formalités de la période, les heures de la première et de la dernière |
| `ULT_R9CREG.cls` | **la certification** : le registre part de `MAX(RGAUT_DATE_MAX)` (« PJO ne pas mettre de trou dans le registreAuthentique, sinon il va manquer des Corrections Internes dans le CORRINT ») et va jusqu'à la dernière formalité non certifiée du jour choisi ; formalités des dossiers hors `I1`, `I2`, `AC`, par numéro chronologique ; numéro de registre **RGCH** (`5NUM_CREG`) ; ligne `REGISTRE_AUTHENTIQUE` (min/max des numéros et des dates) ; `INSCRIPTION_RCS.INSRC_ID_RGAUT` posé sur chaque formalité ; édition `LCHRORC_3_IMP` ; « brouillon » : registre non certifié, sans numéro ni rattachement |
| `ULT_TITCERTREG.cls` | le titre : numéro, date de début, date de fin |
| `RCS\Exe\Signature` (`FrmSignature.cs`, `CertSign.cs`) | le PDF signé par Oodrive CertSign, métadonnées « registrechrono », numéro, début, fin ; `RGAUT_DATE_CERTIFICAT` |

Deux trous restent possibles dans RIG v2 et se voient dans RIG_DEV (lu le 21/12/2026) :
- une formalité **saisie après coup avec une date déjà couverte** n'entre dans aucun registre : la sélection part de la fin du précédent
  (`INSRC_DATE_FORMALITE >= DateDebut`) ;
- les **numéros chronologiques ne suivent pas les dates** : le registre 2026/0055 couvre F26/008925 à F26/009051, le suivant 2026/0056
  commence à F26/008842. Un numéro donné sans formalité ne se voit dans aucun registre.

### Ce que fait la V3

`POST /socle/greffes/{greffe}/registre-chronologique/editions` `{ "au": "aaaa-mm-jj", "brouillon": false }` (fonction `REGR`), dans **un**
geste et sous un verrou applicatif (`Serveur\Socle\Chronologique\RegistreChronologique.cs`) :

1. **Le début n'est pas choisi** : c'est la fin exacte du registre précédent (au millième), celui de la V3, sinon le dernier de RIG v2
   (`v2.REGISTRE_AUTHENTIQUE`, `MAX(RGAUT_DATE_MAX)`) ; sans aucun registre, la plus ancienne formalité.
2. **Toutes** les formalités non certifiées (ni par RIG v2 : `INSRC_ID_RGAUT`, ni par la V3 : `sed.FormaliteRegistre`) jusqu'à la fin du
   jour choisi, **y compris celles datées avant le début** : la V3 les **rattrape** et les nomme (« rattrapée ») au lieu de les perdre.
3. **Les numéros (NUM-013)** : de la suite du registre précédent (son dernier numéro + 1, ou le début de l'année) au plus grand numéro du
   registre, chaque numéro RC1 est porté par une formalité, **déclaré manquant** avec son motif (`num.NumeroManquant`, `num.DeclarerManquant`)
   ou **rendu** en attente d'être redonné (`num.NumeroRendu`). Un numéro qui n'est rien de cela est un **trou** : la certification est
   refusée au mot près, rien n'est écrit, aucun numéro RGCH consommé. Le brouillon s'imprime avec le trou nommé.
4. **Le document** passe par le seul moteur commun (`MoteurEditions.ProduireUneAsync`, lot 1) : une édition « Registre chronologique
   certifié » (document interne, sans demande), son flux, la maquette V3 `RIGV3_REGISTRE_CHRONOLOGIQUE` posée si le greffe ne l'a pas
   (`MaquetteRegistreChronologique.cs`, écrite avec les aides de la maquette du registre des arrivées du lot 6, rendues `internal`) ; le PDF
   est rangé dans la GED du greffe (lot 15).
5. **La certification** : le numéro RGCH, puis un **maillon signé** (`sed.RegistreChronologique`) avec la clé ECDSA P-256 du greffe des
   chaînes signées (SOC-018 : `ServiceChaines.ContexteAsync`, clé publique dans `soc.CleSignature`). Sa pré-image (« longueur:valeur; »
   comme `Preimages` des chaînes) porte la **signature du registre précédent**, ses bornes, ses numéros, l'**empreinte SHA-256 du PDF** et
   celle de la **liste de ses formalités** ; les formalités sont rattachées (`sed.FormaliteRegistre`, clé = l'inscription : une formalité
   n'est certifiée qu'une fois). Le geste va au journal (« a validé », famille `registre-chronologique`, écran « Registres du RCS »).
6. **Le contrôle** (`GET …/registre-chronologique/controle`, fonction `REGR`) refait chaque signature avec la clé publique en base et vérifie
   la suite : rangs sans manque et chaînage (`RUPTURE`), signature (`ALTERE`), début de chaque registre = fin du précédent (`TROU`),
   formalités toujours là avec le même numéro et la même date (`FORMALITE`), PDF intact dans la GED (`DOCUMENT`).
7. Les tables `sed.RegistreChronologique` et `sed.FormaliteRegistre` refusent toute modification et tout effacement (déclencheurs, erreur
   51018) ; une altération faite malgré eux (accès direct à la base) est vue par le contrôle.

`GET /socle/greffes/{greffe}/registre-chronologique` (lecture, agent admis) : le dernier registre certifié, la suite de RIG v2, le début
exact du prochain, les formalités qui l'attendent.

### Pour les autres lots

| Besoin | Point d'entrée |
| --- | --- |
| Éditer / certifier le registre | route `RoutesRegistreChronologique.Editions` (`Contrats\Socle\Chronologique.cs`) |
| Savoir si une formalité est certifiée par la V3 | `sed.FormaliteRegistre` (clé `IdInscription` = `INSRC_ID_INSRC`) ; par RIG v2 : `INSRC_ID_RGAUT` |
| Vérifier la suite des registres | route `RoutesRegistreChronologique.Controle` |
| Déclarer un numéro chrono manquant | `num.DeclarerManquant` (NUM-013), écran « Numéros chrono manquants » (`PROC_NUMEROS_MANQUANTS`) |

## SED-017 — les lettres de réclamation et de refus à facturer

**RIG v2** : une réclamation, ou un refus non facturé, d'un dépôt laisse une ligne `RECLAMATION_REFUS_A_FACTURER`
(`RigMetier\_Dossier\DossierRCS.cs:327-345`, appelée par `PROC_DCA\ETP_EXERCICES.cs:437,473`, `PROC_DAS\ETP_DEPOT.cs:380-398`,
`PROC_DASBEN\ETP_DEPOT.cs:60-70`) ; la facture du dépôt suivant la reprend (ses articles : `ReclamationRefusAFacturer.cs:145-281`) et lui
donne son numéro (`ETP_DEPOT.cs:324-338`, `ETP_EXERCICES.cs:687-697`). **La V3 le faisait déjà** : les dépôts écrivent la ligne
(`ReclamationRefusV2.AFacturerAsync`) et leur facture la reprend (`FacturationV2.RefusNonFacturesAsync`, `ReclamationsNonFactureesAsync` ;
prouvé par `EcransGeneresBaseCheck`, jeu `PROC_DCA` : « V3-26-000021 »).

**Ce qui perdait la lettre** : le ménage de nuit de RIG v2 l'efface avec sa demande abandonnée, facturée ou non
(`RigArchivage\Menage\Demande.cs:135-137`, `DeleteDependance`), et la purge de la V3 (SED-016, lot 17, `PurgeDemandes.cs`) l'avait reprise
telle quelle. Une lettre pas encore facturée disparaissait avec ses frais.

**Ce que fait ce lot** :
- la purge **garde** (état T, motif « lettre de réclamation ou de refus à facturer », au compte rendu `sed.PurgeDemande` et au journal) toute
  demande abandonnée qui porte une lettre **encore à facturer** — sans numéro de facture ou avec un numéro vide, comme la facture les lit
  (`NULLIF`) ; **facturée**, la lettre ne retient plus sa demande et part avec elle (`LettresAFacturer.Garde`, une ligne dans
  `PurgeDemandes.SqlDuLot`) ;
- `GET /socle/greffes/{greffe}/lettres-a-facturer?dossier=<numéro de gestion>&toutes=true` (lecture, agent admis) : les lettres qui attendent
  leur facture, les plus anciennes d'abord (`toutes` : aussi les facturées, avec leur numéro).

## Critères et preuves

| Critère | Ce qui est vérifié | Source RIG v2 |
| --- | --- | --- |
| SED-018 CA01 | le registre certifié prend le numéro RGCH suivant, commence à la fin exacte du précédent, finit à sa dernière formalité, rattache ses formalités une fois (ni celles de RIG v2, ni AC, ni après la fin), est signé ; le PDF relu : titre, numéro, suite, période, numéros, formalités, numéro manquant et motif ; journal « a validé » | `ULT_R9CREG.cls`, `ULT_TITCERTREG.cls` |
| SED-018 CA02 | **deux éditions successives sans trou** : le second commence à la fin exacte du premier (au millième), rattrape la formalité saisie après coup, explique le numéro rendu ; plus aucune formalité hors registre jusqu'à sa fin ; le second PDF relu ; rejouer ne certifie rien deux fois ni ne consomme de numéro ; la fin ne dépasse pas aujourd'hui (heure du greffe) | `ULT_R9CREG.cls` (« ne pas mettre de trou ») |
| SED-018 CA03 | un numéro chrono donné sans formalité ni motif : certification refusée au mot près, rien d'écrit (registre, formalités, édition, journal, numéro RGCH) — **contre-épreuve** | NUM-013 (`NUMERO_CHRONO_MANQUANT`, `LNUMCM`) |
| SED-018 CA04 | contrôle de la suite signée : intacte ; la base refuse de modifier un registre (51018) ; une borne changée en base → `ALTERE` et `TROU` ; numéro d'une formalité changé → `FORMALITE` ; PDF remplacé → `DOCUMENT` ; remis → intact | `CertSign` (signature du PDF) ; SOC-018 |
| SED-018 CA05 | le brouillon : produit par le moteur, son trou nommé, sans numéro RGCH, sans rattacher ni signer | `ULT_R9CREG.cls` (`#BROUILLON`) |
| SED-018 CA06 | sans la fonction `REGR` : éditer et contrôler → 403 ; lire l'état reste ouvert | `PROCESSUS_ET_FONCTIONALITE` REGR |
| SED-018 CA07 | le premier registre de la V3 prend la suite du dernier de RIG v2 (`REGISTRE_AUTHENTIQUE`) ; les formalités certifiées par RIG v2 et celles d'un dossier AC n'attendent pas | `ULT_R9CREG.cls` (`MAX(RGAUT_DATE_MAX)`, `DSSRC_TYPE_RCS not in ('I1','I2','AC')`) |
| SED-017 CA01 | la purge (et « Simuler », sans rien écrire) **garde** les demandes abandonnées qui portent une lettre encore à facturer (sans numéro ou numéro vide), et la lettre — **contre-épreuve** | `Menage\Demande.cs:135-137` (qui l'effaçait) |
| SED-017 CA02 | une lettre facturée ne retient pas sa demande (purgée avec elle) ; facturée plus tard, la lettre sort de la liste et sa demande part à la purge suivante | `ETP_DEPOT.cs:324-338` |
| SED-017 CA03 | la liste des lettres encore à facturer (numéro vide = non facturée), « toutes » avec la facturée et son numéro, filtre par dossier | `ExerciceDca.cs:125-131` (« non facturée » / « facture n° ») |

## Preuves (21/12/2026)

- `.\tests.ps1 EditionsChronologique` : **24 contrôles, 0 échec, code 0** (bases jetables, vrai serveur en mémoire, documents produits par le
  moteur commun, clé du greffe en mémoire du banc, purge du lot 17 par sa route). Durée ≈ 21 s.
- **Deux éditions successives relues** (PDF du banc, `%TEMP%\EditionsChronologiqueCheck\`) : `registre-1-2026-0057.pdf` — « Suite du
  registre n° 2026/0056, clos le 14/12/2026 16:59:16.000 », période du 14/12/2026 16:59:16.000 au 16/12/2026 11:00:00.000, F26/000011,
  F26/000012, F26/000014, « F26/000013 manquant : formalité abandonnée après numérotation » ; `registre-2-2026-0058.pdf` — « Suite du
  registre n° 2026/0057, clos le 16/12/2026 11:00:00.000 », période **du 16/12/2026 11:00:00.000** (la fin exacte du premier) au
  17/12/2026 15:00:00.000, F26/000016, F26/000017, F26/000018 « rattrapée », « F26/000015 rendu, en attente d'être redonné ». Un troisième
  registre de 250 formalités : 7 pages en 0,9 s, les 250 numéros relus, « Numéros sans formalité : aucun. ».
- **Contre-épreuves rouges**, chaque fichier restauré à l'identique (`cmp`) :
  | Défaut réinjecté | Résultat |
  | --- | --- |
  | le contrôle des numéros retiré (`if (false && …trous…)`, `RegistreChronologique.cs`) : un registre se certifie avec son trou | **code 1, 4 échecs** (SED-018 CA03, CA05, CA01 ×2) |
  | la sélection de RIG v2 réinjectée (formalités datées avant la fin du précédent écartées) : **le trou entre deux éditions** | **code 1, 5 échecs** (SED-018 CA02 ×4 : « 1 hors registre, 1 en attente » ; CA04) |
  | la garde « lettre à facturer » retirée de `PurgeDemandes.SqlDuLot` | **code 1, 4 échecs** (SED-017 CA01 ×2, CA02 ×2 : les lettres non facturées purgées avec leur demande) |
- Bancs voisins rejoués verts : `EditionsExploitationCheck` (la purge du lot 17, dont le jeu porte maintenant une lettre **facturée** : non
  facturée, elle garderait sa demande), `TransverseArriveesCheck` (la maquette du lot 6, aides rendues `internal` sans autre changement).
- `.\compiler.ps1` → **code 0** (application, serveur, écrans React).
- `.\tests.ps1` complet (110 bancs, 5 703 s, sur la copie du lot) : **15 rouges**. `CommandesWebCheck` venait du lot (sa construction est tombée
  entre deux éditions de la maquette, erreur CS1739 transitoire) : rejoué **vert** (98 s). Les **14 autres** sont ceux que les lots 14 et 15 ont
  nommés, avec les mêmes nombres d'échecs, et se reproduisent sur une **copie propre du même commit sans ce lot** (`63a9e621`) :
  `ActualitesCheck` 1, `CouvertureV2Check` 3, `EchangesCheck`, `EcransMainBaseCheck` 9, `EditionsCheck`, `GedCheck`, `NumerotationSeriesCheck` 1,
  `OngletsCheck` 27, `ParcoursCompletCheck` 27, `SaisieCheck`, `SimuEdiCheck`, `SocleIdentiteCheck` 2, `SoclePassageCheck` 1,
  `SocleSupervisionCheck` 1 (ses avalements d'exception sont dans `BodaccAnnonces.cs`, `EcrivainEcran.cs`, `AutomateCommandesWeb.cs`).
- **À savoir** : la suite complète a joué `SED-018_registre-chronologique` sur la copie de dev **partagée** (`rigv3_rep_RIGDEV_v3_20261204_110028`,
  `rigv3.Migration`, 21/12/2026 08:30:34 ; tables vides) : la migration est **figée**, la corriger demande une migration nouvelle.
- **Mesure sur RIG_DEV** (lecture seule, 21/12/2026) : dernier registre 2026/0056, clos le 17/03/2026 16:59:16 ; **788 formalités** du registre
  attendent depuis (18/03 → 28/10/2026), **aucune** datée avant cette fin, **aucun** numéro F26 sans formalité de F26/009150 à F26/009935 :
  le premier registre de la V3 sur ces données ne serait pas bloqué. Non joué à l'écran : aucun écran REGR dans la V3 (voir écarts).

## Écarts nommés (codé comme RIG v2, à valider)

| Écart | Pourquoi |
| --- | --- |
| La certification est une **signature ECDSA chaînée** de la V3 (clé du greffe des chaînes SOC-018), pas la signature Oodrive CertSign du PDF | ni Oodrive ni CertSign dans la V3 ; la signature V3 couvre en plus la suite des registres, l'empreinte du PDF et la liste des formalités. **À valider** : faut-il aussi un cachet visible ou une signature PAdES dans le PDF ? |
| La V3 n'écrit ni `REGISTRE_AUTHENTIQUE` ni `INSRC_ID_RGAUT` | la recopie V3 → V2 porterait `INSRC_ID_RGAUT` vers un registre que RIG v2 n'a pas (`FichesV3.cs`, REC-015) ; la V3 tient le rattachement dans `sed.FormaliteRegistre`. **Coexistence** : RIG v2 ne voit pas les registres de la V3 ; un greffe ne certifie son registre que dans un seul logiciel |
| Une formalité **datée avant le début** est rattrapée par le registre suivant (« rattrapée ») | RIG v2 la laissait hors de tout registre (sa sélection part de la fin du précédent) : c'est le trou que la story interdit |
| Un **numéro chrono sans formalité ni motif** bloque la certification | RIG v2 ne le voit pas ; la V3 demande qu'il soit déclaré manquant (NUM-013) : sur une base réelle, les trous anciens de RIG v2 seront à déclarer avant le premier registre de la V3 |
| Le registre porte la date de début **au millième** (la fin du précédent), pas la date choisie | c'est ce qu'écrit RIG v2 dans `RGAUT_DATE_MIN` ; la période proposée à l'écran par `ULT_1CCREGCHRO.cls` n'est que la sélection |
| Le registre n'a **pas de demande** REGR | comme le registre des arrivées (lot 6) et les registres judiciaires : la trace est le journal des gestes |
| La maquette est **celle de la V3** (`RIGV3_REGISTRE_CHRONOLOGIQUE`) | celle de RIG v2 (`LCHRORC_3_IMP`) est un état VB6 que le moteur commun ne lit pas ; un greffe peut la remplacer (même code) |
| **Pas d'écran** : le processus REGR est absent de la V3 (`couverture-v2/ecrans.md:863`) | les routes sont prêtes ; l'écran « Registres du RCS » reste à faire (« à maquetter » ou non : carnet absent) |
| La garde des lettres **à facturer** dans la purge | RIG v2 les effaçait ; c'est la story elle-même. Une demande gardée passe à T comme les autres gardes de RIG v2 (écart 1 de `editions-exploitation.md`) |
| Ce qui ne se fait pas depuis ce poste | la mesure `avancement_carnet.py` (carnet absent) ; une signature Oodrive |

## Au modèle neuf (lot 33, 22/12/2026)

`SED-018_registre-chronologique.sql` est jouée, donc figée : `Base\migrations\SED-900_regles-modele.sql` passe
`sed.RegistreChronologique` (10 colonnes) et `sed.FormaliteRegistre` (2) aux règles du modèle neuf
(`docs\reconstruction\modele-v3\regles.md`, R1 et R4) : `varchar(n)` → `nvarchar(n)`, `datetime` → `datetime2(3)`, et la clé étrangère
vers `soc.CleSignature` reçoit son index (`IX_RegistreChronologique_IdCle`). `UQ_RegistreChronologique_Numero` et
`CK_RegistreChronologique_Periode` sont refaits sous le même nom ; les déclencheurs d'inaltérabilité ne jouent pas (un `ALTER COLUMN`
n'écrit pas de ligne). **Un registre déjà certifié reste vérifiable** : `datetime2(3)` garde la valeur que .NET lit d'un `datetime`
(au millième), donc les bornes, les dates des formalités, la pré-image et sa signature sont inchangées. Mesuré sur une base jetable
remplie avant la conversion (dates à .003, .007, .997, textes accentués, 25 statistiques automatiques) : relevé .NET de chaque valeur des
tables `sed` et `tra` identique avant et après ; catalogue identique hormis les types et les deux index. Le code suit : `@du`, `@au`,
`@le`, `@d` de `RegistreChronologique.InsererAsync` passent de `SqlDbType.DateTime` à `DateTime2`. La clé `sed.FormaliteRegistre.IdInscription`
(le numéro de l'inscription dans RIG v2, sans clé étrangère possible tant qu'elle est en `v2`) est inscrite avec sa raison dans
`Refonte.ClesSansIdentite` de `tests\ModeleV3Check`. Preuves : `.\tests.ps1 ModeleV3Check` vert ; `.\tests.ps1 EditionsChronologiqueCheck`
vert (SED-018 CA02 : le registre suivant commence à la fin exacte du précédent, au millième).
