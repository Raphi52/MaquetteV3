<!-- Compte rendu du lot 15 du plan-d1e0a60a : le seuil du detecteur local de signatures (Serveur/Socle/AnalyseDepots/DetecteurSignature.cs).
     La partie « Calibrage » est la sortie, recopiee telle quelle, de :
       tests\AnalyseDcaSignatureCheck\binverif\Debug\net10.0-windows\AnalyseDcaSignatureCheck.exe --calibrer --paralleles 8 --rapport <fichier>
     (lecture seule sur SQL-DEV\DEV / RIG_DEV et le partage du greffe 9995 ; 49 min, 8 depots en parallele, le 2026-12-18 a 22:44).
     Une premiere mesure du meme lot, plus tot le meme jour, avait rendu les memes seuil et taux (830 pages au lieu de 831 : la
     reconnaissance de texte d'une page scannee varie d'une lecture a l'autre). -->

# Signature des pièces DCA : modèle local et seuil

## En bref

- **Modèle** : tech4humans/conditional-detr-50-signature-detector, **poids sous licence Apache-2.0** (fiche Hugging Face, section
  « License » : « Model Weights, Code and Training Materials – Apache 2.0 »), exporté en ONNX et quantifié en int8 sur le poste
  (51 Mo). Provenance, licence et modifications : `Serveur\Socle\AnalyseDepots\signature\NOTICE.md`. Écarté :
  tech4humans/yolov8s-signature-detector, poids **AGPL-3.0**.
- **Exécution** : sur le serveur, processeur seul (ONNX Runtime 1.32.0, MIT), pages rendues par PDFium. Aucune pièce ne sort.
- **Règle** : détecteur réglé (section `AnalyseDepots:Signature`), il est **seul** juge de `presence_signature` et de
  `signature_declaration_confidentialite` : « Conforme » seulement pour une signature détectée au-dessus du seuil sur la page qui porte
  la formule de clôture ; tout le reste est « Je ne sais pas » avec sa raison, jamais « Non conforme ». La lecture IA n'est pas
  interrogée pour ces deux contrôles (une mention « signé » dans le texte ne prouve pas la signature). Détecteur éteint : rien ne change.
- **Seuil retenu : 0,90** — zéro détection sur les **831 pages de bilan et de compte de résultat** de **126 dépôts** du banc,
  soit 462 pages distinctes (les autres sont recopiées par RIG v2 dans « 1-Bilan Complet.pdf ») ; plus haute confiance mesurée : 0,895.
  Dépôts lus : les demandes DCADEMAT tranchées de RIG_DEV depuis le 01/01/2025 dont les pièces sont sur le partage (147).
  C'est la requête et le partage du banc de fiabilité (`tests\AnalyseDcaFiabiliteCheck\MesureBase.cs`, 167 dépôts dans
  `fiabilite.md`) : ses 41 dépôts sans pièces (étage 1 seul) n'ont aucune page à mesurer ; ceux dont les pièces se lisent sont
  tous mesurés ici.
- **Ce qui est trouvé** à ce seuil : la signature est vue sur la page de clôture du procès-verbal de **3 des 122 dépôts validés
  (2,5 %)** — flux 88816, 88964 et 89154, trois vraies signatures (89154 revu à l'œil le 2026-12-18 : signature sous « Certifié
  conforme — Le Président »). Les 119 autres restent « Je ne sais pas » : jamais « Non conforme ».

## Ce que la mesure a montré (et qui limite ce seuil)

1. **Les pages de bilan ne sont pas sans signature.** Les plus hautes confiances sur ces pages sont des signatures **réelles** de
   copies certifiées conformes : flux 89148 (« Certifiés conformes par le Gérant » + signature, 0,895) et 89061 (« Certifiés
   conformes » manuscrit + signature, 0,873), revus à l'œil dans les deux mesures ; vus dans la première mesure : 88820 (signature
   sur un tampon « … conforme », 0,879), 88841 (tampon « Copie certifiée conforme — Le Gérant » + signature, 0,867), 88979 (tampon
   « Certifié conforme à l'original » + signature, 0,856), 89031 (signature sur un tampon « Certifié conforme à l'original », 0,853),
   89129 (signature sur le cachet de la société, 0,782), 88954 et 88953 (signatures DocuSign « Signé par », 0,818 et 0,671). La règle
   « zéro détection sur ces pages » place donc le seuil au-dessus de vraies signatures : il est **prudent**, au prix de presque tout
   ce qui serait trouvable.
2. **Une vraie fausse détection vue** (première mesure) : flux 89104, un tampon « CONFORME » imprimé en biais sur le passif, confiance 0,652.
3. **Le modèle plafonne vers 0,90** : la meilleure confiance mesurée sur un procès-verbal est 0,906 (flux 88816). Sur les 122
   procès-verbaux validés, la meilleure confiance de la page de clôture dépasse 0,70 pour 37 dépôts et 0,80 pour 32 (répartition ci-dessous).
4. **50 procès-verbaux validés sur 122 n'ont pas de page de clôture lue** (scan sans texte reconnu, ou formule de clôture absente
   du texte) : la règle ne peut pas y conclure, quel que soit le seuil.
5. **Écarter les pages dont le texte parle de signature ne suffit pas** : ce texte vient souvent de la reconnaissance d'un tampon
   scanné, qui varie d'une lecture à l'autre (seuil sans ces pages : 0,895 → 0,90 à la première mesure, 0,873 → 0,88 à la seconde).

Abaisser le seuil demande de savoir, page par page, si la détection est une vraie signature : c'est un étiquetage à la main que
ce lot exclut. Une étiquette « signature réelle / fausse » posée sur les 43 pages distinctes de bilan au-dessus de 0,65 permettrait
de calibrer sur les seules fausses détections (la plus haute vue à ce jour : 0,652) ; estimation, non mesurée : un seuil vers 0,70
trouverait la signature de 37 procès-verbaux validés sur 122 (30 %) si ces détections sont de vraies signatures — décision du chef
du plan.

## Calibrage (sortie du banc, 2026-12-18 22:44)

Modèle : `signature-detr-int8.onnx` (SHA-256 `ed7359d0eae5cdfa9d14ac5aa9af29b2ca86762dc6d4d0a6310459dc3af94583`). Lecture seule : SQL-DEV\DEV / RIG_DEV, pièces `\\ged2.intranet.com\INTEGRATION_BILANS_DEMAT$\9995`.
Dépôts : 22724 demandes DCADEMAT tranchées (V, N, O) créées depuis le 01/01/2025 ; pièces joignables pour 147. Pages non examinées (rendu ou modèle) : 0.

### Fausses détections : pages de bilan et de compte de résultat (aucune signature attendue)

- Pages mesurées : 831 (126 dépôts), soit 462 pages distinctes (une page recopiée par RIG v2 dans « 1-Bilan Complet.pdf » compte une fois) ; 91 dont le texte parle de signature ou de copie certifiée.
- Plus haute confiance : 0.895 → seuil sans aucune fausse détection : **0.900**.
- Sans les pages qui parlent de signature : plus haute confiance 0.873 → seuil 0.880.
- Au seuil du code (`OptionsSignature.SeuilCalibre` = 0.900) : **0 fausse(s) détection(s)** sur 831 pages.

Les plus hautes confiances sur ces pages :

| Confiance | Flux | Pièce | Page | Texte parle de signature | Cadre |
|---:|---:|---|---:|---|---|
| 0.895 | 89148 | 1-Bilan Complet.pdf | 1 | oui | cadre de 35 à 66 % de la largeur, de 74 à 79 % de la hauteur |
| 0.895 | 89148 | PJ_232-406429558-bilan_compte_de_resultat_et_annexes.pdf | 1 | oui | cadre de 35 à 66 % de la largeur, de 74 à 79 % de la hauteur |
| 0.879 | 88820 | 1-Bilan Complet.pdf | 1 | oui | cadre de 48 à 77 % de la largeur, de 46 à 55 % de la hauteur |
| 0.879 | 88820 | PJ_232-367330980-bilan_compte_de_resultat_et_annexes.pdf | 1 | oui | cadre de 48 à 77 % de la largeur, de 46 à 55 % de la hauteur |
| 0.873 | 89061 | 1-Bilan Complet.pdf | 1 | non | cadre de 40 à 64 % de la largeur, de 45 à 49 % de la hauteur |
| 0.873 | 89061 | PJ_231-385390245-bilan_et_compte_de_resultat.pdf | 1 | non | cadre de 40 à 64 % de la largeur, de 45 à 49 % de la hauteur |
| 0.872 | 88880 | 1-Bilan Complet.pdf | 1 | oui | cadre de 41 à 64 % de la largeur, de 48 à 53 % de la hauteur |
| 0.872 | 88880 | PJ_232-402567402-bilan_compte_de_resultat_et_annexes.pdf | 1 | oui | cadre de 41 à 64 % de la largeur, de 48 à 53 % de la hauteur |
| 0.867 | 89125 | PJ_231-406261150-bilan_et_compte_de_resultat.pdf | 1 | oui | cadre de 12 à 40 % de la largeur, de 10 à 17 % de la hauteur |
| 0.867 | 88841 | 1-Bilan Complet.pdf | 1 | non | cadre de 64 à 79 % de la largeur, de 58 à 63 % de la hauteur |
| 0.867 | 88841 | PJ_232-401908876-bilan_compte_de_resultat_et_annexes.pdf | 1 | non | cadre de 64 à 79 % de la largeur, de 58 à 63 % de la hauteur |
| 0.856 | 88979 | 1-Bilan Complet.pdf | 1 | non | cadre de 64 à 81 % de la largeur, de 32 à 39 % de la hauteur |
| 0.856 | 88979 | PJ_232-397159938-bilan_compte_de_resultat_et_annexes.pdf | 1 | non | cadre de 64 à 81 % de la largeur, de 32 à 39 % de la hauteur |
| 0.853 | 89031 | 1-Bilan Complet.pdf | 2 | non | cadre de 45 à 73 % de la largeur, de 90 à 98 % de la hauteur |
| 0.853 | 89031 | PJ_231-385386692-bilan_et_compte_de_resultat.pdf | 2 | non | cadre de 45 à 73 % de la largeur, de 90 à 98 % de la hauteur |

Répartition des confiances (pages de comptes) :

- ≥ 0.100 : 236 page(s)
- ≥ 0.300 : 177 page(s)
- ≥ 0.500 : 127 page(s)
- ≥ 0.700 : 54 page(s)
- ≥ 0.800 : 33 page(s)
- ≥ 0.850 : 15 page(s)
- ≥ 0.900 : 0 page(s)
- ≥ 0.950 : 0 page(s)

### Ce qui est trouvé : procès-verbaux des dépôts validés

- Dépôts validés (V) avec un procès-verbal reconnu dans leurs pièces : 122 ; avec une page de clôture lue (formule de clôture) : 72.
- Au seuil 0.900 : signature détectée sur la DERNIÈRE page du procès-verbal : 3,3 % (4/122) ; **règle du lot (page de clôture, rend « Conforme ») : 2,5 % (3/122)**.

Répartition (meilleure confiance sur les pages de clôture, par dépôt validé) :

- sans page de clôture lue : 50
- ≥ 0.100 : 48
- ≥ 0.300 : 45
- ≥ 0.500 : 41
- ≥ 0.700 : 37
- ≥ 0.800 : 32
- ≥ 0.850 : 18
- ≥ 0.900 : 3
- ≥ 0.950 : 0
