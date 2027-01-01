# Tirages au sort du lot 24 du plan-30d57fd7 : facturation, procédures et surveillances à la version 2026.6.6 (01/01/2027)

Vingt demandes par écran, tirées au sort dans RIG_DEV parmi celles validées depuis 2025, rejouées dans la V3 et comparées table par table à ce que RIG v2 avait écrit.
Un écart n'est excusé que s'il vient d'un texte tapé par l'agent, d'une règle que RIG v2 n'avait pas encore à cette date, ou d'une donnée changée depuis et prouvée comme telle.

Ces taux sont ceux de la **dernière passe, après corrections**, sur des demandes devenues connues. Une mesure sur des demandes neuves reste à faire pour les écrans « partiel ».

## Résultats

| Écran | Tirées | Sans écart | Taux | Statut | Écarts qui restent |
|---|---:|---:|---:|---|---|
| PROC_INTEGCREANCE (INTCREA) | 20 | 18 | 90 % | couvert | 6955863, 6671784 |
| PROC_MJUDS | 20 | 18 | 90 % | couvert | 6768533, 6891669 |
| PROC_RETOURLRAR | 20 | 17 | 85 % (17 sur 19 rejouables) | partiel | 6635788, 6674914 ; 6597148 non rejouable |
| PROC_FACTURE (FACT) | 20 | 16 | 80 % (16 sur 19 rejouables) | partiel | 6891990, 6864077, 6805214 ; 6642701 non rejouable |
| PROC_ORDOSIGN | 20 | 13 | 65 % | partiel | 6576067, 6871732, 6977797, 6600464, 6648694, 6597880 ; 6991149 non rejouable |

## Écarts, un par un

- **INTCREA** — 6955863 : adresse de courriel changée depuis, et une édition de plus pour une partie. 6671784 : adresse changée depuis.
- **MJUDS** — 6768533 : l'agent avait décoché l'impression. 6891669 : la V3 ajoute le numéro de la procédure dans la liste des numéros de la demande.
- **RETOURLRAR** — 6635788 et 6674914 : pli revenu « n'habite pas à l'adresse indiquée » ; le retrait du rôle est déjà dans la copie, la V3 ne le refait pas (facturation de la demande, dossier lié). 6597148 : la demande ne nomme aucun pli.
- **FACT** — 6891990 : client renommé le 04/02/2026. 6864077 et 6805214 : adresse du client changée depuis. 6642701 : la facture d'origine n'est pas dans la copie.
- **ORDOSIGN** — 6576067 : modèle de la notification changé en février 2025. 6871732 : deux espaces de suite dans un nom. 6977797 : impression et destinataires choisis par l'agent, coffre-fort changé, édition « Facture » en plus. 6600464 : nature du document vide dans la V3, « NOTIF » dans RIG v2. 6648694 : maquette absente aujourd'hui, éditions en plus. 6597880 : trois éditions en plus. 6991149 : aucune décision retrouvée.

## Ce que ces rejeux ont corrigé

- Retour de recommandé : le rang de l'évènement suit les dates, comme RIG v2 (`Serveur/Socle/EcransGeneres/EcrivainRetourNotificationDemat.cs`).
- Facture : un débours seul reste à 0 % de TVA (`Serveur/Socle/EcransGeneres/FacturationV2.cs` ; 556 lignes sur 556 dans RIG_DEV).

## Règles datées de RIG v2, qui excusent un écart

- Nom « LRAR Reçu le … » puis « LRAR <modalité> <n°> », avec le numéro de gestion : 2026. Dossier lié à la demande de retour : mars 2026.
- Numéro du flux XML sur la facture : mars 2026. SIREN et TVA du client sur la facture : 26/11/2026. Type de destinataire d'une édition : 26/12/2025.
- Référence du mandataire recopiée au seul créancier : octobre 2025.

## Rejouer

`RigV3.Repetition` = `Outils/Repetition`. Même graine, même base : mêmes demandes.

```
RigV3.Repetition tirer-demandes --codes ORDOSIGN,INTCREA,MJUDS,RETOURLRAR --nombre 20 --depuis 2025-01-01 --graine lot24 --exclure docs/reconstruction/couverture-v2/ecrans.md
```

`ecrans.md` est celui d'avant ce lot (commit c50ebe0c9). Les factures à la main et les refacturations se tirent par requête, hors avoirs et factures groupées :

```sql
SELECT TOP (20) d.DMND_ID_DMND FROM dbo.DEMANDE AS d JOIN dbo.FACTURE AS f ON f.FACTU_NUM_DEMANDE = d.DMND_NUM_DEMANDE
WHERE d.DMND_CODE_PROSS = 'FACT' AND d.DMND_ETAT_DEMANDE = 'V' AND d.DMND_DATE_CREATION >= '20250101'
  AND d.DMND_NOM NOT LIKE '%du Cmpt%' AND d.DMND_NOM NOT LIKE 'Avoir%'
ORDER BY HASHBYTES('SHA2_256', CONCAT('lot24fact', d.DMND_ID_DMND))
```

Outils : `RejouerOrdonnance`, `RejouerCreances`, `RejouerAudience`, `RejouerRetourLrar`, `RejouerFacture`.

## Demandes tirées

- **ORDOSIGN** : 6771643, 6991149, 6880416, 6576067, 6694425, 6871732, 7009610, 6966594, 6878423, 6977797, 6600464, 6543148, 6967062, 6764048, 6651577, 6997429, 6648694, 6538718, 6810874, 6597880.
- **INTCREA** : 7010202, 6745877, 6848669, 6548765, 6993654, 6673105, 6855301, 6715585, 6715473, 6995940, 6993941, 6955863, 6540012, 6937601, 6620923, 6788623, 6671784, 6653206, 6594938, 6595819.
- **MJUDS** : 6915559, 6659996, 7008572, 6641596, 6768533, 6891669, 6767708, 6915344, 6950444, 7012736, 6984093, 6768164, 6697613, 7003138, 6830075, 6694329, 6571499, 6975633, 6932440, 6539709.
- **RETOURLRAR** : 6666056, 6597148, 6597022, 6635788, 6752680, 6752671, 6931000, 6888114, 6666151, 6606221, 6864438, 6637950, 6752707, 6821593, 6772685, 6864301, 6674914, 6930966, 6621626, 6772645.
- **FACT** : 6705048, 6642701, 6742875, 6851087, 6766202, 6891990, 7023207, 6673411, 7007598, 6929611, 6922097, 6980572, 6579833, 6864077, 6829003, 6805511, 6945481, 6805214, 6612424, 6892219.

## Documents du lot 21, dix éditions chacun (graine lot24)

`EditionsCheck --tirage=<modèle> --graine=lot24`

| Modèle | Égales | Statut | Écarts |
|---|---:|---|---|
| SURV_REGUL_123100 | 10 sur 10 | couvert | aucun |
| LOT2_ETAT_END_RSM | 7 sur 10 | partiel | 4439294 (date de fraîcheur) ; 4427252, 4427333 (« du » et « siège » en trop) |
| 3801_CONVOC_CX_LRAR | 5 sur 10 | partiel | 4435818, 4435270, 4435806, 4435810, 4435814 : une seule affaire, dont les parties diffèrent |
| LOT2_RECLAM_INS | 4 sur 10 | partiel | 4431807, 4450577, 4423466, 4430070 : texte du motif absent de la V3 ; noms en trop, libellés |
